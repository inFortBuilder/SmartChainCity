import { AppError } from '@scc/shared';

import type { LotProject, ProjectStore } from '../domain/lot-projects.js';

/** Projetos paramétricos em memória (testes e desenvolvimento sem Postgres). */
export class MemoryProjectStore implements ProjectStore {
  private readonly rows = new Map<string, LotProject>();

  private ofLot = (city: string, lotId: number) => [...this.rows.values()].filter((p) => p.city === city && p.lotId === lotId);

  async getDraft(city: string, lotId: number) {
    const d = this.ofLot(city, lotId).find((p) => p.status === 'draft');
    return d ? { ...d } : null;
  }

  async saveDraft(p: LotProject) {
    for (const d of this.ofLot(p.city, p.lotId)) if (d.status === 'draft') this.rows.delete(d.id);
    this.rows.set(p.id, { ...p });
  }

  async activeOf(city: string, lotId: number) {
    const a = this.ofLot(city, lotId).find((p) => p.status === 'active');
    return a ? { ...a } : null;
  }

  async activeIn(city: string, lotIds: number[]) {
    const ids = new Set(lotIds);
    return [...this.rows.values()].filter((p) => p.city === city && ids.has(p.lotId) && p.status === 'active').map((p) => ({ ...p }));
  }

  async listActive(city: string, limit: number, before?: Date, exceptKit?: string) {
    return [...this.rows.values()]
      .filter((p) => p.city === city && p.status === 'active' && p.kit !== exceptKit && p.activatedAt && (!before || p.activatedAt < before))
      .sort((a, b) => b.activatedAt!.getTime() - a.activatedAt!.getTime() || b.id.localeCompare(a.id))
      .slice(0, limit)
      .map((p) => ({ ...p }));
  }

  async beginBuild(p: Omit<LotProject, 'version'>) {
    const lot = this.ofLot(p.city, p.lotId);
    if (lot.some((q) => q.status === 'pending')) throw new AppError('work_in_progress', 'Este lote já tem uma obra em andamento.', 409);
    const version = Math.max(0, ...lot.filter((q) => q.status !== 'draft').map((q) => q.version)) + 1;
    const row = { ...p, version };
    this.rows.set(row.id, row);
    return { ...row };
  }

  async dropDraft(city: string, lotId: number) {
    for (const d of this.ofLot(city, lotId)) if (d.status === 'draft') this.rows.delete(d.id);
  }

  async dropPending(id: string) {
    if (this.rows.get(id)?.status === 'pending') this.rows.delete(id);
  }

  async activate(id: string, at: Date) {
    const p = this.rows.get(id);
    if (!p || p.status !== 'pending') return;
    for (const q of this.ofLot(p.city, p.lotId)) if (q.status === 'active') q.status = 'superseded';
    p.status = 'active';
    p.activatedAt = at;
  }

  async markOutorgaPaid(id: string, at: Date) {
    const p = this.rows.get(id);
    if (p?.status === 'pending') p.outorgaPaidAt = at;
  }

  async failPending(id: string) {
    const p = this.rows.get(id);
    if (p?.status === 'pending') p.status = 'failed';
  }

  async outorgaCreditM2(city: string, lotId: number) {
    return this.ofLot(city, lotId)
      .filter((p) => p.outorgaPaidAt)
      .reduce((s, p) => s + p.outorgaM2, 0);
  }

  async stalePending(before: Date, limit: number) {
    return [...this.rows.values()]
      .filter((p) => p.status === 'pending' && p.createdAt < before)
      .slice(0, limit)
      .map((p) => ({ ...p }));
  }
}
