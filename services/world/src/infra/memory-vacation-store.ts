import { AppError } from '@scc/shared';

import { type VacationHouse, type VacationLease, type VacationStore, vacationLeaseAmount, vacationLeaseSplit } from '../domain/vacation.js';

/** Bairro de férias em memória (testes e o modo sem banco). */
export class MemoryVacationStore implements VacationStore {
  private readonly houses = new Map<string, VacationHouse>();
  private readonly leases = new Map<string, VacationLease>();

  async beginPurchase(house: VacationHouse, limit: number) {
    const all = [...this.houses.values()];
    if (all.some((h) => h.city === house.city && h.number === house.number)) {
      throw new AppError('house_taken', 'Outro jogador já comprou esta casa.', 409);
    }
    if (all.filter((h) => h.ownerAccountId === house.ownerAccountId).length >= limit) {
      throw new AppError('vacation_limit', `Cada conta pode ter até ${limit} casas de férias.`, 409);
    }
    this.houses.set(house.id, { ...house });
  }

  async finishPurchase(id: string) {
    const h = this.houses.get(id);
    if (h) h.status = 'owned';
  }

  async dropPurchase(id: string) {
    if (this.houses.get(id)?.status === 'pending') this.houses.delete(id);
  }

  async pendingPurchases(olderThan: Date) {
    return [...this.houses.values()].filter((h) => h.status === 'pending' && h.createdAt < olderThan).map((h) => ({ ...h }));
  }

  async getHouse(city: string, number: number) {
    const h = [...this.houses.values()].find((x) => x.city === city && x.number === number);
    return h ? { ...h } : null;
  }

  async housesIn(city: string) {
    return [...this.houses.values()].filter((h) => h.city === city).map((h) => ({ ...h }));
  }

  async housesOf(accountId: string) {
    return [...this.houses.values()].filter((h) => h.ownerAccountId === accountId && h.status === 'owned').map((h) => ({ ...h }));
  }

  async setRent(id: string, centsPerDay: number | null) {
    const h = this.houses.get(id);
    if (h) h.centsPerDay = centsPerDay;
  }

  async beginLease(lease: VacationLease, now: Date) {
    const current = [...this.leases.values()]
      .filter((l) => l.city === lease.city && l.number === lease.number && l.status !== 'failed' && l.endsAt > now)
      .sort((a, b) => b.endsAt.getTime() - a.endsAt.getTime());
    if (current.some((l) => l.avatarId !== lease.avatarId || l.status === 'pending')) {
      throw new AppError('house_rented', 'A casa está alugada para outro avatar.', 409);
    }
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

  async leasesIn(city: string, now: Date) {
    return [...this.leases.values()].filter((l) => l.city === city && l.status === 'paid' && l.endsAt > now).map((l) => ({ ...l }));
  }

  async activeLeasesOf(accountId: string, now: Date) {
    return [...this.leases.values()]
      .filter((l) => l.tenantAccountId === accountId && l.status === 'paid' && l.startsAt <= now && l.endsAt > now)
      .map((l) => ({ ...l }));
  }

  async incomeOf(accountId: string) {
    const by = new Map<string, { city: string; number: number; grossCents: number; ownerCents: number; days: number }>();
    for (const l of this.leases.values()) {
      if (l.ownerAccountId !== accountId || l.status !== 'paid') continue;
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
