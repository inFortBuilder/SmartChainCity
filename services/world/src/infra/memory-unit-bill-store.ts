import { UNIT_DEFAULT_AFTER_DAYS, type UnitBill, type UnitBillStore } from '../domain/unit-fees.js';

const DAY_MS = 24 * 3_600_000;

/** IPTU e condomínio das unidades em memória (testes e o modo sem banco). */
export class MemoryUnitBillStore implements UnitBillStore {
  private readonly bills = new Map<string, UnitBill>();
  private readonly byKey = new Map<string, string>();

  async upsertBills(bills: UnitBill[]) {
    let n = 0;
    for (const b of bills) {
      const key = `${b.unitId}:${b.kind}:${b.period}`;
      if (this.byKey.has(key)) continue;
      this.byKey.set(key, b.id);
      this.bills.set(b.id, { ...b });
      n++;
    }
    return n;
  }

  async pendingBills(accountId?: string) {
    return [...this.bills.values()]
      .filter((b) => b.status === 'pending' && (!accountId || b.accountId === accountId))
      .sort((a, b) => a.dueAt.getTime() - b.dueAt.getTime())
      .map((b) => ({ ...b }));
  }

  async billsOf(accountId: string, limit: number) {
    return [...this.bills.values()]
      .filter((b) => b.accountId === accountId)
      .sort((a, b) => b.dueAt.getTime() - a.dueAt.getTime())
      .slice(0, limit)
      .map((b) => ({ ...b }));
  }

  async setFine(id: string, fineCents: number) {
    const b = this.bills.get(id);
    if (b && b.fineCents === 0) b.fineCents = fineCents;
  }

  async markPaid(id: string, at: Date) {
    const b = this.bills.get(id);
    if (b?.status === 'pending') Object.assign(b, { status: 'paid', paidAt: at });
  }

  async inDefault(unitId: string, now: Date) {
    const limit = now.getTime() - UNIT_DEFAULT_AFTER_DAYS * DAY_MS;
    return [...this.bills.values()].some((b) => b.unitId === unitId && b.status === 'pending' && b.dueAt.getTime() < limit);
  }
}
