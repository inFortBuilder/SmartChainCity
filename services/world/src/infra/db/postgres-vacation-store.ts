import { AppError } from '@scc/shared';
import { and, count, desc, eq, gt, lt, lte, ne, sql } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import { type VacationHouse, type VacationLease, type VacationStore, vacationLeaseAmount, vacationLeaseSplit } from '../../domain/vacation.js';
import { vacationHouse as houseT, vacationLease as leaseT } from './schema.js';

const toHouse = (r: typeof houseT.$inferSelect): VacationHouse => ({
  ...r,
  status: r.status as VacationHouse['status'],
  priceCents: Number(r.priceCents),
  centsPerDay: r.centsPerDay === null ? null : Number(r.centsPerDay),
});
const toLease = (r: typeof leaseT.$inferSelect): VacationLease => ({ ...r, status: r.status as VacationLease['status'], centsPerDay: Number(r.centsPerDay) });

/** Bairro de férias no Postgres (esquema `world`). */
export class PostgresVacationStore implements VacationStore {
  private readonly db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async beginPurchase(house: VacationHouse, limit: number) {
    await this.db.transaction(async (tx) => {
      // A conta travada: duas compras ao mesmo tempo não passam juntas do limite.
      await tx.execute(sql`select pg_advisory_xact_lock(hashtextextended(${`vacation:${house.ownerAccountId}`}, 0))`);
      const [mine] = await tx.select({ n: count() }).from(houseT).where(eq(houseT.ownerAccountId, house.ownerAccountId));
      // A cidade e o número são únicos: quem grava primeiro fica com a casa.
      const done = await tx
        .insert(houseT)
        .values({ ...house, priceCents: String(house.priceCents), centsPerDay: house.centsPerDay === null ? null : String(house.centsPerDay) })
        .onConflictDoNothing({ target: [houseT.city, houseT.number] })
        .returning({ id: houseT.id });
      if (done.length === 0) throw new AppError('house_taken', 'Outro jogador já comprou esta casa.', 409);
      if ((mine?.n ?? 0) >= limit) throw new AppError('vacation_limit', `Cada conta pode ter até ${limit} casas de férias.`, 409);
    });
  }

  async finishPurchase(id: string) {
    await this.db.update(houseT).set({ status: 'owned' }).where(eq(houseT.id, id));
  }

  async dropPurchase(id: string) {
    await this.db.delete(houseT).where(and(eq(houseT.id, id), eq(houseT.status, 'pending')));
  }

  async pendingPurchases(olderThan: Date) {
    const rows = await this.db.select().from(houseT).where(and(eq(houseT.status, 'pending'), lt(houseT.createdAt, olderThan))).limit(100);
    return rows.map(toHouse);
  }

  async getHouse(city: string, number: number) {
    const [r] = await this.db.select().from(houseT).where(and(eq(houseT.city, city), eq(houseT.number, number))).limit(1);
    return r ? toHouse(r) : null;
  }

  async housesIn(city: string) {
    return (await this.db.select().from(houseT).where(eq(houseT.city, city))).map(toHouse);
  }

  async housesOf(accountId: string) {
    return (await this.db.select().from(houseT).where(and(eq(houseT.ownerAccountId, accountId), eq(houseT.status, 'owned')))).map(toHouse);
  }

  async setRent(id: string, centsPerDay: number | null) {
    await this.db.update(houseT).set({ centsPerDay: centsPerDay === null ? null : String(centsPerDay) }).where(eq(houseT.id, id));
  }

  async beginLease(lease: VacationLease, now: Date) {
    return this.db.transaction(async (tx) => {
      // A casa travada (ela pode não ter linha, quando é da Prefeitura): dois aluguéis ao mesmo tempo não passam juntos.
      await tx.execute(sql`select pg_advisory_xact_lock(hashtextextended(${`vacation-lease:${lease.city}:${lease.number}`}, 0))`);
      const current = await tx
        .select()
        .from(leaseT)
        .where(and(eq(leaseT.city, lease.city), eq(leaseT.number, lease.number), ne(leaseT.status, 'failed'), gt(leaseT.endsAt, now)))
        .orderBy(desc(leaseT.endsAt));
      if (current.some((l) => l.avatarId !== lease.avatarId || l.status === 'pending')) {
        throw new AppError('house_rented', 'A casa está alugada para outro avatar.', 409);
      }
      const from = current[0]?.endsAt ?? lease.startsAt;
      const next = { ...lease, startsAt: from, endsAt: new Date(from.getTime() + (lease.endsAt.getTime() - lease.startsAt.getTime())) };
      await tx.insert(leaseT).values({ ...next, centsPerDay: String(next.centsPerDay) });
      return next;
    });
  }

  async finishLease(id: string) {
    await this.db.update(leaseT).set({ status: 'paid' }).where(and(eq(leaseT.id, id), eq(leaseT.status, 'pending')));
  }

  async failLease(id: string) {
    await this.db.update(leaseT).set({ status: 'failed' }).where(and(eq(leaseT.id, id), eq(leaseT.status, 'pending')));
  }

  async pendingLeases(olderThan: Date) {
    const rows = await this.db.select().from(leaseT).where(and(eq(leaseT.status, 'pending'), lt(leaseT.createdAt, olderThan))).limit(100);
    return rows.map(toLease);
  }

  async leasesIn(city: string, now: Date) {
    const rows = await this.db.select().from(leaseT).where(and(eq(leaseT.city, city), eq(leaseT.status, 'paid'), gt(leaseT.endsAt, now)));
    return rows.map(toLease);
  }

  async activeLeasesOf(accountId: string, now: Date) {
    const rows = await this.db
      .select()
      .from(leaseT)
      .where(and(eq(leaseT.tenantAccountId, accountId), eq(leaseT.status, 'paid'), lte(leaseT.startsAt, now), gt(leaseT.endsAt, now)));
    return rows.map(toLease);
  }

  async incomeOf(accountId: string) {
    // Somado por aluguel, com a mesma conta da cobrança (a taxa arredonda em cada um).
    const rows = (await this.db.select().from(leaseT).where(and(eq(leaseT.ownerAccountId, accountId), eq(leaseT.status, 'paid')))).map(toLease);
    const by = new Map<string, { city: string; number: number; grossCents: number; ownerCents: number; days: number }>();
    for (const l of rows) {
      const key = `${l.city}:${l.number}`;
      const r = by.get(key) ?? { city: l.city, number: l.number, grossCents: 0, ownerCents: 0, days: 0 };
      r.grossCents += vacationLeaseAmount(l);
      r.ownerCents += vacationLeaseSplit(l).owner;
      r.days += l.days;
      by.set(key, r);
    }
    return [...by.values()];
  }
}
