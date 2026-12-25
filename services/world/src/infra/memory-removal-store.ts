import type { Building } from '../domain/buildings.js';
import type { BuildingRefund, RemovalSnapshot, RemovalStore } from '../domain/removals.js';
import type { ReportStore } from '../domain/reports.js';
import type { MemoryBuildingStore } from './memory-building-store.js';
import type { MemoryUnitStore } from './memory-unit-store.js';

/** Para testes e desenvolvimento, sobre os outros stores em memória. */
export class MemoryRemovalStore implements RemovalStore {
  private readonly refunds = new Map<string, BuildingRefund>();

  constructor(
    private readonly buildings: MemoryBuildingStore,
    private readonly units: MemoryUnitStore,
    private readonly reports: ReportStore,
  ) {}

  async snapshot(buildingId: string, now: Date): Promise<RemovalSnapshot | null> {
    const building = await this.buildings.getBuilding(buildingId);
    return building ? { building, ...this.units.removalView(buildingId, now) } : null;
  }

  async remove(buildingId: string, note: string, now: Date, plan: (s: RemovalSnapshot) => BuildingRefund[]) {
    const s = await this.snapshot(buildingId, now);
    if (!s) return null;
    const refunds = plan(s);
    if (!(await this.buildings.moveBuilding(buildingId, 'approved', 'removed', note, now))) return null;
    this.units.retireBuilding(buildingId, now);
    await this.reports.resolveReports(buildingId, 'upheld', note, now);
    for (const r of refunds) this.refunds.set(r.id, { ...r });
    return refunds;
  }

  removedBuildings(limit: number): Promise<Building[]> {
    return this.buildings.removedBuildings(limit);
  }

  async refundsOf(buildingId: string) {
    return [...this.refunds.values()].filter((r) => r.buildingId === buildingId).map((r) => ({ ...r }));
  }

  async refundsTo(accountId: string, limit: number) {
    const mine = [...this.refunds.values()].filter((r) => r.payeeAccountId === accountId).sort((a, b) => b.createdAt.getTime() - a.createdAt.getTime());
    return Promise.all(
      mine.slice(0, limit).map(async (r) => ({
        refund: { ...r },
        building: (await this.buildings.getBuilding(r.buildingId))!,
        unit: this.units.removalView(r.buildingId, r.createdAt).units.find((u) => u.id === r.unitId) ?? null,
      })),
    );
  }

  async pendingRefunds(limit: number) {
    return [...this.refunds.values()]
      .filter((r) => r.status === 'pending')
      .sort((a, b) => (a.triedAt?.getTime() ?? 0) - (b.triedAt?.getTime() ?? 0))
      .slice(0, limit)
      .map((r) => ({ ...r }));
  }

  async setTry(id: string, fromBuilder: bigint, at: Date) {
    const r = this.refunds.get(id);
    if (r?.status === 'pending') Object.assign(r, { fromBuilder, triedAt: at });
  }

  async markPaid(id: string, fromBuilder: bigint, at: Date) {
    const r = this.refunds.get(id);
    if (r?.status === 'pending') Object.assign(r, { fromBuilder, status: 'paid', paidAt: at });
  }
}
