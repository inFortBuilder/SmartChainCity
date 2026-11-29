import { AppError } from '@scc/shared';

import type { HouseLease, HouseRentOffer, HouseRentStore } from '../domain/house-rent.js';

/** Aluguel das casas em memória (testes e o modo sem banco). */
export class MemoryHouseRentStore implements HouseRentStore {
  private readonly offers = new Map<string, HouseRentOffer>();
  private readonly leases = new Map<string, HouseLease>();

  async setOffer(offer: HouseRentOffer) {
    this.offers.set(offer.propertyId, { ...offer });
  }

  async dropOffer(propertyId: string) {
    this.offers.delete(propertyId);
  }

  async getOffer(propertyId: string) {
    const o = this.offers.get(propertyId);
    return o ? { ...o } : null;
  }

  async offersIn(city: string, limit: number) {
    return [...this.offers.values()]
      .filter((o) => o.city === city)
      .sort((a, b) => a.centsPerDay - b.centsPerDay)
      .slice(0, limit)
      .map((o) => ({ ...o }));
  }

  async beginLease(lease: HouseLease, now: Date) {
    const current = [...this.leases.values()]
      .filter((l) => l.propertyId === lease.propertyId && l.status !== 'failed' && l.endsAt > now)
      .sort((a, b) => b.endsAt.getTime() - a.endsAt.getTime());
    if (current.some((l) => l.avatarId !== lease.avatarId || l.status === 'pending')) {
      throw new AppError('house_rented', 'A casa está alugada para outro morador.', 409);
    }
    // O mesmo avatar estende do fim do aluguel atual.
    const from = current[0]?.endsAt ?? lease.startsAt;
    const next = { ...lease, startsAt: from, endsAt: new Date(from.getTime() + (lease.endsAt.getTime() - lease.startsAt.getTime())) };
    this.leases.set(next.id, next);
    return { ...next };
  }

  async finishLease(id: string) {
    const l = this.leases.get(id);
    if (l?.status === 'pending') l.status = 'paid';
  }

  async failLease(id: string) {
    const l = this.leases.get(id);
    if (l?.status === 'pending') l.status = 'failed';
  }

  async pendingLeases(olderThan: Date) {
    return [...this.leases.values()].filter((l) => l.status === 'pending' && l.createdAt < olderThan).map((l) => ({ ...l }));
  }

  async activeLeasesOf(accountId: string, now: Date) {
    return [...this.leases.values()]
      .filter((l) => l.tenantAccountId === accountId && l.status === 'paid' && l.startsAt <= now && l.endsAt > now)
      .map((l) => ({ ...l }));
  }

  async activeLeaseOf(propertyId: string, now: Date) {
    const l = [...this.leases.values()]
      .filter((x) => x.propertyId === propertyId && x.status === 'paid' && x.endsAt > now)
      .sort((a, b) => b.endsAt.getTime() - a.endsAt.getTime())[0];
    return l ? { ...l } : null;
  }
}
