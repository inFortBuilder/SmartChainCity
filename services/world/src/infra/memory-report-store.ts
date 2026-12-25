import { AppError } from '@scc/shared';

import type { BuildingReport, ReportStatus, ReportStore } from '../domain/reports.js';

/** Para testes e desenvolvimento. */
export class MemoryReportStore implements ReportStore {
  private readonly rows: BuildingReport[] = [];

  async addReport(r: BuildingReport, max: number, since: Date) {
    if (await this.hasReported(r.buildingId, r.reporterAccountId)) throw new AppError('already_reported', 'Você já denunciou este prédio.', 409);
    if (this.rows.filter((x) => x.reporterAccountId === r.reporterAccountId && x.createdAt > since).length >= max) {
      throw new AppError('report_limit', `Até ${max} denúncias por dia.`, 429);
    }
    this.rows.push({ ...r });
  }

  async hasReported(buildingId: string, accountId: string) {
    return this.rows.some((r) => r.buildingId === buildingId && r.reporterAccountId === accountId);
  }

  async openReports(limit: number) {
    return this.rows
      .filter((r) => r.status === 'open')
      .sort((a, b) => a.createdAt.getTime() - b.createdAt.getTime())
      .slice(0, limit)
      .map((r) => ({ ...r }));
  }

  async resolveReports(buildingId: string, status: Exclude<ReportStatus, 'open'>, note: string | null, until: Date) {
    const open = this.rows.filter((r) => r.buildingId === buildingId && r.status === 'open' && r.createdAt <= until);
    for (const r of open) Object.assign(r, { status, note, resolvedAt: until });
    return open.length;
  }
}
