import { type BusTrip, type BusTripStatus, type BusTripStore, busDay } from '../domain/bus.js';

/** Para testes e desenvolvimento. Uma thread só: cada operação é atômica. */
export class MemoryBusTripStore implements BusTripStore {
  private readonly trips = new Map<string, BusTrip>();

  async create(trip: BusTrip) {
    this.trips.set(trip.id, { ...trip });
  }

  async get(id: string) {
    const t = this.trips.get(id);
    return t ? { ...t } : null;
  }

  async arrive(id: string, now: Date, bonusCents: bigint, limit: number) {
    // Sem await entre contar e gravar: atômico na memória.
    const t = this.trips.get(id);
    if (!t || t.status !== 'riding') return null;
    const day = busDay(now);
    const bonus = this.count(t.accountId, day) < limit ? bonusCents : 0n;
    Object.assign(t, { status: 'arrived', arrivedAt: now, day, bonusCents: bonus });
    return { ...t };
  }

  async bonusesToday(accountId: string, day: string) {
    return this.count(accountId, day);
  }

  private count(accountId: string, day: string) {
    return [...this.trips.values()].filter((t) => t.accountId === accountId && t.day === day && t.bonusCents > 0n).length;
  }

  async transition(id: string, from: BusTripStatus, to: BusTripStatus) {
    const t = this.trips.get(id);
    if (!t || t.status !== from) return false;
    t.status = to;
    return true;
  }
}
