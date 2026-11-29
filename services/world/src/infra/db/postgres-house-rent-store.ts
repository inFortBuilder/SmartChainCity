import { AppError } from '@scc/shared';
import { and, asc, desc, eq, gt, lt, lte, ne } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import type { HouseLease, HouseLeaseStatus, HouseRentOffer, HouseRentStore } from '../../domain/house-rent.js';
import { houseLease as leaseT, houseRentOffer as offerT, property as propertyT } from './schema.js';

const toOffer = (r: typeof offerT.$inferSelect): HouseRentOffer => ({ ...r, centsPerDay: Number(r.centsPerDay) });
const toLease = (r: typeof leaseT.$inferSelect): HouseLease => ({ ...r, status: r.status as HouseLeaseStatus, centsPerDay: Number(r.centsPerDay) });

/** Aluguel das casas no Postgres (esquema `world`). */
export class PostgresHouseRentStore implements HouseRentStore {
  private readonly db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async setOffer(offer: HouseRentOffer) {
    const row = { ...offer, centsPerDay: String(offer.centsPerDay) };
    await this.db
      .insert(offerT)
      .values(row)
      .onConflictDoUpdate({ target: offerT.propertyId, set: { ownerAccountId: row.ownerAccountId, city: row.city, centsPerDay: row.centsPerDay, updatedAt: row.updatedAt } });
  }

  async dropOffer(propertyId: string) {
    await this.db.delete(offerT).where(eq(offerT.propertyId, propertyId));
  }

  async getOffer(propertyId: string) {
    const [r] = await this.db.select().from(offerT).where(eq(offerT.propertyId, propertyId)).limit(1);
    return r ? toOffer(r) : null;
  }

  async offersIn(city: string, limit: number) {
    const rows = await this.db.select().from(offerT).where(eq(offerT.city, city)).orderBy(asc(offerT.centsPerDay)).limit(limit);
    return rows.map(toOffer);
  }

  async beginLease(lease: HouseLease, now: Date) {
    return this.db.transaction(async (tx) => {
      // A casa travada: dois aluguéis ao mesmo tempo não passam juntos.
      await tx.select({ id: propertyT.id }).from(propertyT).where(eq(propertyT.id, lease.propertyId)).for('update');
      const current = await tx
        .select()
        .from(leaseT)
        .where(and(eq(leaseT.propertyId, lease.propertyId), ne(leaseT.status, 'failed'), gt(leaseT.endsAt, now)))
        .orderBy(desc(leaseT.endsAt));
      if (current.some((l) => l.avatarId !== lease.avatarId || l.status === 'pending')) {
        throw new AppError('house_rented', 'A casa está alugada para outro morador.', 409);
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

  async activeLeasesOf(accountId: string, now: Date) {
    const rows = await this.db
      .select()
      .from(leaseT)
      .where(and(eq(leaseT.tenantAccountId, accountId), eq(leaseT.status, 'paid'), lte(leaseT.startsAt, now), gt(leaseT.endsAt, now)));
    return rows.map(toLease);
  }

  async activeLeaseOf(propertyId: string, now: Date) {
    const [r] = await this.db
      .select()
      .from(leaseT)
      .where(and(eq(leaseT.propertyId, propertyId), eq(leaseT.status, 'paid'), gt(leaseT.endsAt, now)))
      .orderBy(desc(leaseT.endsAt))
      .limit(1);
    return r ? toLease(r) : null;
  }
}
