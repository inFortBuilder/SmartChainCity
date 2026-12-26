import { AppError } from '@scc/shared';
import { and, asc, desc, eq, inArray, isNotNull, lt, max, ne, sum } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import type { LotProject, LotProjectStatus, ProjectStore } from '../../domain/lot-projects.js';
import type { Project } from '../../domain/projects.js';
import { lot as lotT, lotProject as t } from './schema.js';

const toProject = (r: typeof t.$inferSelect): LotProject => ({
  ...r,
  status: r.status as LotProjectStatus,
  data: r.data as Project,
  totalCents: Number(r.totalCents),
  chargedCents: Number(r.chargedCents),
  outorgaM2: Number(r.outorgaM2),
  outorgaCentiScity: Number(r.outorgaCentiScity),
});
const toRow = (p: LotProject) => ({
  ...p,
  totalCents: String(p.totalCents),
  chargedCents: String(p.chargedCents),
  outorgaM2: String(p.outorgaM2),
  outorgaCentiScity: String(p.outorgaCentiScity),
});

/** Violação de índice único do Postgres. */
const isUnique = (e: unknown) => (e as { code?: string; cause?: { code?: string } }).code === '23505' || (e as { cause?: { code?: string } }).cause?.code === '23505';

/** Projetos paramétricos no Postgres (esquema `world`, tabela `lot_project`). */
export class PostgresProjectStore implements ProjectStore {
  private readonly db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async getDraft(city: string, lotId: number) {
    const [r] = await this.db.select().from(t).where(and(eq(t.city, city), eq(t.lotId, lotId), eq(t.status, 'draft'))).limit(1);
    return r ? toProject(r) : null;
  }

  async saveDraft(p: LotProject) {
    await this.db.transaction(async (tx) => {
      await tx.delete(t).where(and(eq(t.city, p.city), eq(t.lotId, p.lotId), eq(t.status, 'draft')));
      await tx.insert(t).values(toRow(p));
    });
  }

  async activeOf(city: string, lotId: number) {
    const [r] = await this.db.select().from(t).where(and(eq(t.city, city), eq(t.lotId, lotId), eq(t.status, 'active'))).limit(1);
    return r ? toProject(r) : null;
  }

  async activeIn(city: string, lotIds: number[]) {
    if (!lotIds.length) return [];
    const rows = await this.db.select().from(t).where(and(eq(t.city, city), inArray(t.lotId, lotIds), eq(t.status, 'active')));
    return rows.map(toProject);
  }

  async listActive(city: string, limit: number, before?: Date, exceptKit?: string) {
    const rows = await this.db
      .select()
      .from(t)
      .where(and(eq(t.city, city), eq(t.status, 'active'), isNotNull(t.activatedAt), before ? lt(t.activatedAt, before) : undefined, exceptKit ? ne(t.kit, exceptKit) : undefined))
      .orderBy(desc(t.activatedAt), desc(t.id))
      .limit(limit);
    return rows.map(toProject);
  }

  async beginBuild(p: Omit<LotProject, 'version'>) {
    try {
      return await this.db.transaction(async (tx) => {
        // O lote travado: duas obras ao mesmo tempo não pegam a mesma versão.
        await tx.select({ id: lotT.id }).from(lotT).where(and(eq(lotT.city, p.city), eq(lotT.id, p.lotId))).for('update');
        const [last] = await tx
          .select({ v: max(t.version) })
          .from(t)
          .where(and(eq(t.city, p.city), eq(t.lotId, p.lotId), ne(t.status, 'draft')));
        const row = { ...p, version: (last?.v ?? 0) + 1 };
        await tx.insert(t).values(toRow(row));
        return row;
      });
    } catch (error) {
      if (isUnique(error)) throw new AppError('work_in_progress', 'Este lote já tem uma obra em andamento.', 409);
      throw error;
    }
  }

  async dropDraft(city: string, lotId: number) {
    await this.db.delete(t).where(and(eq(t.city, city), eq(t.lotId, lotId), eq(t.status, 'draft')));
  }

  async dropPending(id: string) {
    await this.db.delete(t).where(and(eq(t.id, id), eq(t.status, 'pending')));
  }

  async activate(id: string, at: Date) {
    await this.db.transaction(async (tx) => {
      const [p] = await tx.select().from(t).where(and(eq(t.id, id), eq(t.status, 'pending'))).for('update');
      if (!p) return;
      await tx
        .update(t)
        .set({ status: 'superseded' })
        .where(and(eq(t.city, p.city), eq(t.lotId, p.lotId), eq(t.status, 'active')));
      await tx.update(t).set({ status: 'active', activatedAt: at }).where(eq(t.id, id));
    });
  }

  async markOutorgaPaid(id: string, at: Date) {
    await this.db.update(t).set({ outorgaPaidAt: at }).where(and(eq(t.id, id), eq(t.status, 'pending')));
  }

  async failPending(id: string) {
    await this.db.update(t).set({ status: 'failed' }).where(and(eq(t.id, id), eq(t.status, 'pending')));
  }

  async outorgaCreditM2(city: string, lotId: number) {
    const [r] = await this.db
      .select({ m2: sum(t.outorgaM2) })
      .from(t)
      .where(and(eq(t.city, city), eq(t.lotId, lotId), isNotNull(t.outorgaPaidAt)));
    return Number(r?.m2 ?? 0);
  }

  async stalePending(before: Date, limit: number) {
    const rows = await this.db
      .select()
      .from(t)
      .where(and(eq(t.status, 'pending'), lt(t.createdAt, before)))
      .orderBy(asc(t.createdAt))
      .limit(limit);
    return rows.map(toProject);
  }
}
