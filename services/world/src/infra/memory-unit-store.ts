import { AppError } from '@scc/shared';

import type { Unit, UnitBuilding, UnitLease, UnitSale, UnitStore } from '../domain/units.js';

/** Para testes e desenvolvimento. Uma thread só: cada operação é atômica. */
export class MemoryUnitStore implements UnitStore {
  private readonly units = new Map<string, Unit>();
  private readonly sales = new Map<string, UnitSale>();
  private readonly leases = new Map<string, UnitLease>();

  /** Prédios removidos (E3.12): as unidades deles somem das consultas. */
  private readonly retired = new Set<string>();

  private live = () => [...this.units.values()].filter((u) => !this.retired.has(u.buildingId));

  /** O que a remoção do prédio precisa ver (memory-removal-store.ts). */
  removalView(buildingId: string, now: Date) {
    const units = [...this.units.values()].filter((u) => u.buildingId === buildingId).sort((a, b) => a.floor - b.floor || a.number - b.number);
    const ids = new Set(units.map((u) => u.id));
    const sales = [...this.sales.values()].filter((s) => ids.has(s.unitId));
    const leases = [...this.leases.values()].filter((l) => ids.has(l.unitId));
    return {
      units: units.map((u) => ({ ...u })),
      sales: sales.filter((s) => s.status === 'paid').map((s) => ({ ...s })),
      leases: leases.filter((l) => l.status === 'paid' && l.endsAt > now).map((l) => ({ ...l })),
      pending: [...sales, ...leases].filter((x) => x.status === 'pending').length,
    };
  }

  retireBuilding(buildingId: string, now: Date) {
    this.retired.add(buildingId);
    for (const l of this.leases.values()) {
      if (l.endsAt > now && this.units.get(l.unitId)?.buildingId === buildingId) l.endsAt = l.startsAt > now ? l.startsAt : now;
    }
    for (const u of this.units.values()) if (u.buildingId === buildingId) Object.assign(u, { priceCents: null, rentCentsPerDay: null });
  }

  async createUnits(units: Unit[]) {
    if (!units.length) return;
    if ([...this.units.values()].some((u) => u.buildingId === units[0]!.buildingId)) {
      throw new AppError('units_exist', 'Este prédio já tem unidades.', 409);
    }
    for (const u of units) this.units.set(u.id, { ...u });
  }

  async getUnit(id: string) {
    const u = this.units.get(id);
    return u && !this.retired.has(u.buildingId) ? { ...u } : null;
  }

  async unitsOfBuilding(buildingId: string) {
    return this.live()
      .filter((u) => u.buildingId === buildingId)
      .sort((a, b) => a.floor - b.floor || a.number - b.number)
      .map((u) => ({ ...u }));
  }

  async allUnits() {
    return this.live().map((u) => ({ ...u }));
  }

  async unitsOwnedBy(accountId: string) {
    return this.live().filter((u) => u.ownerAccountId === accountId).map((u) => ({ ...u }));
  }

  async unitsForRent(city: string, limit: number) {
    return [...this.units.values()]
      .filter((u) => u.city === city && u.kind === 'residencial' && u.rentCentsPerDay !== null)
      .sort((a, b) => a.rentCentsPerDay! - b.rentCentsPerDay!)
      .slice(0, limit)
      .map((u) => ({ ...u }));
  }

  async buildingsWithUnitsForSale(city: string, limit: number) {
    const out = new Map<string, UnitBuilding>();
    const least = (a: number | null, b: number) => (a === null ? b : Math.min(a, b));
    for (const u of this.units.values()) {
      if (u.city !== city) continue;
      const b = out.get(u.buildingId) ?? {
        buildingId: u.buildingId, lotId: u.lotId, builderAccountId: u.builderAccountId,
        units: 0, forSale: 0, minPriceCents: null, forRent: 0, minRentCentsPerDay: null,
      };
      b.units++;
      if (u.priceCents !== null && !u.pendingSaleId) {
        b.forSale++;
        b.minPriceCents = least(b.minPriceCents, u.priceCents);
      }
      if (u.rentCentsPerDay !== null) {
        b.forRent++;
        b.minRentCentsPerDay = least(b.minRentCentsPerDay, u.rentCentsPerDay);
      }
      out.set(u.buildingId, b);
    }
    return [...out.values()].filter((b) => b.forSale > 0).sort((a, b) => a.minPriceCents! - b.minPriceCents! || a.lotId - b.lotId).slice(0, limit);
  }

  async setOffer(id: string, offer: { priceCents: number | null; rentCentsPerDay: number | null }) {
    const u = this.units.get(id);
    if (u) Object.assign(u, offer);
  }

  async beginSale(sale: UnitSale) {
    const u = this.units.get(sale.unitId);
    if (!u || u.pendingSaleId || u.priceCents !== sale.priceCents) return null;
    u.pendingSaleId = sale.id;
    this.sales.set(sale.id, { ...sale });
    return { ...sale };
  }

  async finishSale(id: string) {
    const s = this.sales.get(id);
    if (!s || s.status !== 'pending') return;
    s.status = 'paid';
    const u = this.units.get(s.unitId)!;
    Object.assign(u, { ownerAccountId: s.buyerAccountId, priceCents: null, rentCentsPerDay: null, pendingSaleId: null });
  }

  async failSale(id: string) {
    const s = this.sales.get(id);
    if (!s || s.status !== 'pending') return;
    s.status = 'failed';
    const u = this.units.get(s.unitId);
    if (u?.pendingSaleId === id) u.pendingSaleId = null;
  }

  async pendingSales(olderThan: Date) {
    return [...this.sales.values()].filter((s) => s.status === 'pending' && s.createdAt < olderThan).map((s) => ({ ...s }));
  }

  async beginLease(lease: UnitLease, now: Date) {
    if (!(await this.getUnit(lease.unitId))) throw new AppError('not_found', 'Unidade não encontrada.', 404);
    const current = [...this.leases.values()]
      .filter((l) => l.unitId === lease.unitId && l.status !== 'failed' && l.endsAt > now)
      .sort((a, b) => b.endsAt.getTime() - a.endsAt.getTime());
    if (current.some((l) => l.avatarId !== lease.avatarId || l.status === 'pending')) {
      throw new AppError('unit_rented', 'A unidade está alugada para outro morador.', 409);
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

  async activeLeasesOfBuilding(buildingId: string, now: Date) {
    return [...this.leases.values()]
      .filter((l) => this.units.get(l.unitId)?.buildingId === buildingId && l.status === 'paid' && l.startsAt <= now && l.endsAt > now)
      .map((l) => ({ ...l }));
  }

  async activeLeaseOfUnit(unitId: string, now: Date) {
    const l = [...this.leases.values()]
      .filter((x) => x.unitId === unitId && x.status === 'paid' && x.endsAt > now)
      .sort((a, b) => b.endsAt.getTime() - a.endsAt.getTime())[0];
    return l ? { ...l } : null;
  }
}
