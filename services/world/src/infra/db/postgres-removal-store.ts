import { and, asc, desc, eq, gt, inArray, sql } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import type { BuildingRefund, RefundKind, RemovalSnapshot, RemovalStore } from '../../domain/removals.js';
import { toBuilding } from './postgres-building-store.js';
import { toLease, toSale, toUnit } from './postgres-unit-store.js';
import {
  building as buildingT,
  buildingRefund as refundT,
  buildingReport as reportT,
  buildingUnit as unitT,
  unitLease as leaseT,
  unitSale as saleT,
} from './schema.js';

type Db = ReturnType<typeof drizzle>;
type Tx = Pick<Db, 'select'>;

const toRefund = (r: typeof refundT.$inferSelect): BuildingRefund => ({
  ...r,
  kind: r.kind as RefundKind,
  currency: r.currency as BuildingRefund['currency'],
  status: r.status as BuildingRefund['status'],
  amount: BigInt(r.amount),
  fromBuilder: BigInt(r.fromBuilder),
});

export class PostgresRemovalStore implements RemovalStore {
  private readonly db: Db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  private async read(db: Tx, buildingId: string, now: Date, lock: boolean): Promise<RemovalSnapshot | null> {
    const b = db.select().from(buildingT).where(eq(buildingT.id, buildingId));
    const [row] = lock ? await b.for('update') : await b;
    if (!row) return null;
    // As unidades travadas: nenhuma venda ou aluguel começa até o fim da remoção.
    const u = db.select().from(unitT).where(eq(unitT.buildingId, buildingId)).orderBy(asc(unitT.floor), asc(unitT.number));
    const units = (lock ? await u.for('update') : await u).map(toUnit);
    const ofBuilding = db.select({ id: unitT.id }).from(unitT).where(eq(unitT.buildingId, buildingId));
    const sales = await db.select().from(saleT).where(and(inArray(saleT.unitId, ofBuilding), inArray(saleT.status, ['paid', 'pending'])));
    const leases = await db.select().from(leaseT).where(and(inArray(leaseT.unitId, ofBuilding), inArray(leaseT.status, ['paid', 'pending'])));
    return {
      building: toBuilding(row),
      units,
      sales: sales.filter((s) => s.status === 'paid').map(toSale),
      leases: leases.filter((l) => l.status === 'paid' && l.endsAt > now).map(toLease),
      pending: [...sales, ...leases].filter((x) => x.status === 'pending').length,
    };
  }

  snapshot(buildingId: string, now: Date) {
    return this.read(this.db, buildingId, now, false);
  }

  async remove(buildingId: string, note: string, now: Date, plan: (s: RemovalSnapshot) => BuildingRefund[]) {
    return this.db.transaction(async (tx) => {
      const s = await this.read(tx, buildingId, now, true);
      if (!s) return null;
      const refunds = plan(s);
      await tx.update(buildingT).set({ status: 'removed', reviewNote: note, reviewedAt: now }).where(eq(buildingT.id, buildingId));
      await tx.update(unitT).set({ priceCents: null, rentCentsPerDay: null }).where(eq(unitT.buildingId, buildingId));
      if (s.leases.length) {
        // O aluguel em curso acaba agora; o que ainda não começou, no começo dele.
        await tx
          .update(leaseT)
          .set({ endsAt: sql`greatest(${leaseT.startsAt}, ${now.toISOString()}::timestamptz)` })
          .where(and(inArray(leaseT.id, s.leases.map((l) => l.id)), gt(leaseT.endsAt, now)));
      }
      await tx
        .update(reportT)
        .set({ status: 'upheld', note, resolvedAt: now })
        .where(and(eq(reportT.buildingId, buildingId), eq(reportT.status, 'open')));
      for (let i = 0; i < refunds.length; i += 200) {
        await tx
          .insert(refundT)
          .values(refunds.slice(i, i + 200).map((r) => ({ ...r, amount: r.amount.toString(), fromBuilder: r.fromBuilder.toString() })));
      }
      return refunds;
    });
  }

  async removedBuildings(limit: number) {
    const rows = await this.db.select().from(buildingT).where(eq(buildingT.status, 'removed')).orderBy(desc(buildingT.reviewedAt)).limit(limit);
    return rows.map(toBuilding);
  }

  async refundsOf(buildingId: string) {
    return (await this.db.select().from(refundT).where(eq(refundT.buildingId, buildingId))).map(toRefund);
  }

  async refundsTo(accountId: string, limit: number) {
    const rows = await this.db
      .select({ refund: refundT, building: buildingT, unit: unitT })
      .from(refundT)
      .innerJoin(buildingT, eq(buildingT.id, refundT.buildingId))
      .leftJoin(unitT, eq(unitT.id, refundT.unitId))
      .where(eq(refundT.payeeAccountId, accountId))
      .orderBy(desc(refundT.createdAt))
      .limit(limit);
    return rows.map((r) => ({ refund: toRefund(r.refund), building: toBuilding(r.building), unit: r.unit ? toUnit(r.unit) : null }));
  }

  async pendingRefunds(limit: number) {
    const rows = await this.db
      .select()
      .from(refundT)
      .where(eq(refundT.status, 'pending'))
      .orderBy(sql`${refundT.triedAt} asc nulls first`, asc(refundT.createdAt))
      .limit(limit);
    return rows.map(toRefund);
  }

  async setTry(id: string, fromBuilder: bigint, at: Date) {
    await this.db
      .update(refundT)
      .set({ fromBuilder: fromBuilder.toString(), triedAt: at })
      .where(and(eq(refundT.id, id), eq(refundT.status, 'pending')));
  }

  async markPaid(id: string, fromBuilder: bigint, at: Date) {
    await this.db
      .update(refundT)
      .set({ fromBuilder: fromBuilder.toString(), status: 'paid', paidAt: at })
      .where(and(eq(refundT.id, id), eq(refundT.status, 'pending')));
  }
}
