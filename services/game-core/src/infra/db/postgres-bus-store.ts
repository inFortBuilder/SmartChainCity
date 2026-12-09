import { and, desc, eq, gt, gte, isNull, ne, sql } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import { type BusTrip, type BusTripStatus, type BusTripStore, busDay } from '../../domain/bus.js';
import { busTrip } from './schema.js';

const toTrip = (r: typeof busTrip.$inferSelect): BusTrip => ({
  ...r,
  fareCents: BigInt(r.fareCents),
  bonusCents: BigInt(r.bonusCents),
  status: r.status as BusTripStatus,
});

export class PostgresBusTripStore implements BusTripStore {
  private readonly db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async create(trip: BusTrip) {
    await this.db.insert(busTrip).values({ ...trip, fareCents: trip.fareCents.toString(), bonusCents: trip.bonusCents.toString() });
  }

  async get(id: string) {
    const [r] = await this.db.select().from(busTrip).where(eq(busTrip.id, id));
    return r ? toTrip(r) : null;
  }

  async arrive(id: string, now: Date, bonusCents: bigint, limit: number) {
    const [t] = await this.db.select({ accountId: busTrip.accountId }).from(busTrip).where(eq(busTrip.id, id));
    if (!t) return null;
    return this.db.transaction(async (tx) => {
      // Trava a conta: duas chegadas juntas não passam do limite do dia.
      await tx.execute(sql`select pg_advisory_xact_lock(hashtext(${`bus:${t.accountId}`}))`);
      const day = busDay(now);
      const [{ n } = { n: 0 }] = await tx
        .select({ n: sql<number>`count(*)::int` })
        .from(busTrip)
        .where(and(eq(busTrip.accountId, t.accountId), eq(busTrip.day, day), gt(busTrip.bonusCents, '0')));
      const bonus = n < limit ? bonusCents : 0n;
      const rows = await tx
        .update(busTrip)
        .set({ status: 'arrived', arrivedAt: now, day, bonusCents: bonus.toString() })
        .where(and(eq(busTrip.id, id), eq(busTrip.status, 'riding')))
        .returning();
      return rows[0] ? toTrip(rows[0]) : null;
    });
  }

  async bonusesToday(accountId: string, day: string) {
    const [{ n } = { n: 0 }] = await this.db
      .select({ n: sql<number>`count(*)::int` })
      .from(busTrip)
      .where(and(eq(busTrip.accountId, accountId), eq(busTrip.day, day), gt(busTrip.bonusCents, '0')));
    return n;
  }

  async transition(id: string, from: BusTripStatus, to: BusTripStatus) {
    const rows = await this.db
      .update(busTrip)
      .set({ status: to })
      .where(and(eq(busTrip.id, id), eq(busTrip.status, from)))
      .returning({ id: busTrip.id });
    return rows.length > 0;
  }

  async commuteReady(avatarId: string, since: Date) {
    const [r] = await this.db.select().from(busTrip).where(this.fits(avatarId, since)).orderBy(desc(busTrip.arrivedAt)).limit(1);
    return r ? toTrip(r) : null;
  }

  async claimForCommute(avatarId: string, since: Date, shiftId: string) {
    return this.db.transaction(async (tx) => {
      // `for update skip locked`: dois turnos juntos não ficam com a mesma viagem.
      const [r] = await tx
        .select({ id: busTrip.id })
        .from(busTrip)
        .where(this.fits(avatarId, since))
        .orderBy(desc(busTrip.arrivedAt))
        .limit(1)
        .for('update', { skipLocked: true });
      if (!r) return null;
      const rows = await tx.update(busTrip).set({ commuteShiftId: shiftId }).where(eq(busTrip.id, r.id)).returning();
      return rows[0] ? toTrip(rows[0]) : null;
    });
  }

  async releaseCommute(shiftId: string) {
    await this.db.update(busTrip).set({ commuteShiftId: null }).where(eq(busTrip.commuteShiftId, shiftId));
  }

  /** Desceu desde `since`, é do avatar e ainda não serviu a um turno. */
  private fits(avatarId: string, since: Date) {
    return and(eq(busTrip.avatarId, avatarId), ne(busTrip.status, 'riding'), isNull(busTrip.commuteShiftId), gte(busTrip.arrivedAt, since));
  }
}
