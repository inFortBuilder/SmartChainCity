import { AppError } from '@scc/shared';
import { and, asc, count, eq, gt, lte, sql } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import type { BuildingReport, ReportReason, ReportStatus, ReportStore } from '../../domain/reports.js';
import { buildingReport as rT } from './schema.js';

const toReport = (r: typeof rT.$inferSelect): BuildingReport => ({ ...r, reason: r.reason as ReportReason, status: r.status as ReportStatus });

export class PostgresReportStore implements ReportStore {
  private readonly db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async addReport(r: BuildingReport, max: number, since: Date) {
    await this.db.transaction(async (tx) => {
      // Uma denúncia por vez da mesma conta, para o limite do dia valer com pedidos simultâneos.
      await tx.execute(sql`select pg_advisory_xact_lock(hashtext(${`world-reports:${r.reporterAccountId}`}))`);
      const mine = eq(rT.reporterAccountId, r.reporterAccountId);
      const [same] = await tx.select({ id: rT.id }).from(rT).where(and(mine, eq(rT.buildingId, r.buildingId)));
      if (same) throw new AppError('already_reported', 'Você já denunciou este prédio.', 409);
      const [today] = await tx.select({ n: count() }).from(rT).where(and(mine, gt(rT.createdAt, since)));
      if ((today?.n ?? 0) >= max) throw new AppError('report_limit', `Até ${max} denúncias por dia.`, 429);
      await tx.insert(rT).values(r);
    });
  }

  async hasReported(buildingId: string, accountId: string) {
    const [r] = await this.db.select({ id: rT.id }).from(rT).where(and(eq(rT.reporterAccountId, accountId), eq(rT.buildingId, buildingId)));
    return r !== undefined;
  }

  async openReports(limit: number) {
    return (await this.db.select().from(rT).where(eq(rT.status, 'open')).orderBy(asc(rT.createdAt)).limit(limit)).map(toReport);
  }

  async resolveReports(buildingId: string, status: Exclude<ReportStatus, 'open'>, note: string | null, until: Date) {
    const rows = await this.db
      .update(rT)
      .set({ status, note, resolvedAt: until })
      .where(and(eq(rT.buildingId, buildingId), eq(rT.status, 'open'), lte(rT.createdAt, until)))
      .returning({ id: rT.id });
    return rows.length;
  }
}
