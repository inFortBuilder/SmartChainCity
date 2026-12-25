import { AppError } from '@scc/shared';
import { and, asc, desc, eq, inArray, isNotNull, lt, notInArray } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import type { BuilderCheck, Building, BuildingStatus, BuildingStore, ProjectBuildingFields } from '../../domain/buildings.js';
import { building as buildingT } from './schema.js';

type Db = ReturnType<typeof drizzle>;

export const toBuilding = (r: typeof buildingT.$inferSelect): Building => ({
  ...r,
  position: r.position as [number, number],
  outorgaWei: BigInt(r.outorgaWei),
  checks: r.checks as BuilderCheck[],
  artifacts: r.artifacts as Record<string, string | null>,
  status: r.status as BuildingStatus,
});

const isUniqueViolation = (error: unknown) => {
  const e = error as { code?: string; cause?: { code?: string } };
  return e?.code === '23505' || e?.cause?.code === '23505';
};

export class PostgresBuildingStore implements BuildingStore {
  private readonly db: Db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async createBuilding(b: Building) {
    try {
      await this.db.insert(buildingT).values({ ...b, outorgaWei: b.outorgaWei.toString() });
    } catch (error) {
      if (isUniqueViolation(error)) throw new AppError('lot_has_building', 'Este lote já tem um prédio.', 409);
      throw error;
    }
  }

  async getBuilding(id: string) {
    const [r] = await this.db.select().from(buildingT).where(eq(buildingT.id, id));
    return r ? toBuilding(r) : null;
  }

  async buildingOnLot(city: string, lotId: number) {
    const [r] = await this.db
      .select()
      .from(buildingT)
      .where(and(eq(buildingT.city, city), eq(buildingT.lotId, lotId), notInArray(buildingT.status, ['rejected', 'removed'])))
      .orderBy(desc(buildingT.createdAt))
      .limit(1);
    return r ? toBuilding(r) : null;
  }

  async buildingsOf(accountId: string) {
    const rows = await this.db
      .select()
      .from(buildingT)
      .where(eq(buildingT.ownerAccountId, accountId))
      .orderBy(asc(buildingT.createdAt));
    return rows.map(toBuilding);
  }

  async approvedIn(city: string, lotIds: number[]) {
    if (!lotIds.length) return [];
    const rows = await this.db
      .select()
      .from(buildingT)
      .where(and(eq(buildingT.city, city), inArray(buildingT.lotId, lotIds), eq(buildingT.status, 'approved')));
    return rows.map(toBuilding);
  }

  async moveBuilding(id: string, from: BuildingStatus, to: BuildingStatus, note: string | null, at: Date) {
    const review = to === 'approved' || to === 'rejected' ? { reviewNote: note, reviewedAt: at } : {};
    const rows = await this.db
      .update(buildingT)
      .set({ status: to, ...review })
      .where(and(eq(buildingT.id, id), eq(buildingT.status, from)))
      .returning({ id: buildingT.id });
    return rows.length > 0;
  }

  async updateProjectBuilding(id: string, f: ProjectBuildingFields) {
    await this.db
      .update(buildingT)
      .set({
        modelVersion: f.modelVersion,
        rotationDeg: f.rotationDeg,
        position: f.position,
        heightM: f.heightM,
        footprintM2: f.footprintM2,
        floors: f.floors,
        gfaM2: f.gfaM2,
        outorgaWei: f.outorgaWei.toString(),
        checks: f.checks,
        modelSha256: f.modelSha256,
      })
      .where(eq(buildingT.id, id));
  }

  async setModelHidden(id: string, at: Date | null, note: string | null) {
    await this.db.update(buildingT).set({ modelHiddenAt: at, modelHiddenNote: note }).where(eq(buildingT.id, id));
  }

  async hiddenModels(limit: number) {
    const rows = await this.db.select().from(buildingT).where(and(isNotNull(buildingT.modelHiddenAt), eq(buildingT.status, 'approved'))).orderBy(desc(buildingT.modelHiddenAt)).limit(limit);
    return rows.map(toBuilding);
  }

  async removedBuildings(limit?: number) {
    const q = this.db.select().from(buildingT).where(eq(buildingT.status, 'removed')).orderBy(desc(buildingT.reviewedAt));
    return (limit === undefined ? await q : await q.limit(limit)).map(toBuilding);
  }

  async dropPendingBuilding(id: string) {
    await this.db.delete(buildingT).where(and(eq(buildingT.id, id), eq(buildingT.status, 'pending_payment')));
  }

  async pendingPaymentBuildings(olderThan: Date) {
    const rows = await this.db
      .select()
      .from(buildingT)
      .where(and(eq(buildingT.status, 'pending_payment'), lt(buildingT.createdAt, olderThan)))
      .limit(100);
    return rows.map(toBuilding);
  }
}
