import { type BusTrip, type BusTripStatus, type BusTripStore, busDay, fitsCommute } from '../domain/bus.js';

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

  async commuteReady(avatarId: string, since: Date) {
    const t = this.latest(avatarId, since);
    return t ? { ...t } : null;
  }

  async claimForCommute(avatarId: string, since: Date, shiftId: string) {
    const t = this.latest(avatarId, since);
    if (!t) return null;
    t.commuteShiftId = shiftId;
    return { ...t };
  }

  async releaseCommute(shiftId: string) {
    for (const t of this.trips.values()) if (t.commuteShiftId === shiftId) t.commuteShiftId = null;
  }

  /** A viagem mais recente que ainda vale como deslocamento. */
  private latest(avatarId: string, since: Date) {
    return [...this.trips.values()]
      .filter((t) => fitsCommute(t, avatarId, since))
      .sort((a, b) => b.arrivedAt!.getTime() - a.arrivedAt!.getTime())[0];
  }
}
