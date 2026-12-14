import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

import type { City, WorldStore } from './lots.js';
import { presetOf } from './project-presets.js';
import { KITS } from './project-kit.js';
import { type Project, type ProjectQuote, ProjectInvalidError, kitIssues, measureProject, ownLotProject, projectCost } from './projects.js';
import { type PropertyStore, phaseOf } from './properties.js';

/**
 * O projeto paramétrico da casa no lote (ADR-0018, fase 1): rascunho, obra e a versão vigente.
 *
 * No MVP o projeto é a aparência e o tamanho da casa do catálogo (T1, T2, T3) já pronta no lote. A renda, o desgaste,
 * o aluguel e o NFT continuam os do tipo. A obra:
 * 1. confere o projeto no lote (o mesmo do orçamento) e exige que ele passe em todas as checagens;
 * 2. cobra em THALER a diferença positiva entre o preço do projeto novo e o do vigente (ou o do projeto pronto do
 *    tipo, se é a primeira), mais a taxa de reforma, com a chave `project-build:<projeto>`;
 * 3. só então troca a versão vigente.
 * Sem THALER, a obra não existe; com o ledger fora, fica pendente e o job `properties.settle` termina.
 *
 * PREMISSAS: a taxa de reforma de 100 THALER; a reforma é imediata (sem prazo de obra); a diferença não é devolvida
 * quando o projeto novo é mais barato.
 */

export const REFORM_FEE_CENTS = 100_00;

export type LotProjectStatus = 'draft' | 'pending' | 'active' | 'superseded';

export interface LotProject {
  id: string;
  city: string;
  lotId: number;
  /** A casa do catálogo que o projeto veste (null no rascunho de lote sem casa). */
  propertyId: string | null;
  accountId: string;
  /** 0 no rascunho; 1, 2… nas obras. */
  version: number;
  status: LotProjectStatus;
  kit: string;
  data: Project;
  /** Preço do projeto inteiro (área + peças). */
  totalCents: number;
  /** O que a obra cobrou (diferença + taxa). 0 no rascunho. */
  chargedCents: number;
  heightM: number;
  gfaM2: number;
  triangles: number;
  createdAt: Date;
  activatedAt: Date | null;
}

export interface ProjectStore {
  getDraft(city: string, lotId: number): Promise<LotProject | null>;
  /** Grava ou troca o rascunho do lote (um por lote). */
  saveDraft(p: LotProject): Promise<void>;
  /** Apaga o rascunho do lote (a obra feita o substitui). */
  dropDraft(city: string, lotId: number): Promise<void>;
  activeOf(city: string, lotId: number): Promise<LotProject | null>;
  /** Projetos vigentes nestes lotes (o mapa desenha as casas de um bairro). */
  activeIn(city: string, lotIds: number[]): Promise<LotProject[]>;
  /** Abre a obra com a próxima versão; `work_in_progress` (409) se o lote já tem uma pendente. */
  beginBuild(p: Omit<LotProject, 'version'>): Promise<LotProject>;
  dropPending(id: string): Promise<void>;
  /** A obra paga vira a vigente; a anterior fica `superseded`. Repetir não faz nada. */
  activate(id: string, at: Date): Promise<void>;
  stalePending(before: Date, limit: number): Promise<LotProject[]>;
}

export interface ProjectPayments {
  chargeBuild(p: LotProject, requestId?: string): Promise<void>;
}

/** A casa pronta do dono no lote, de um tipo que o editor sabe vestir. */
async function houseOf(properties: Pick<PropertyStore, 'propertyOnLot'>, city: string, lotId: number, accountId: string, now: Date) {
  const house = await properties.propertyOnLot(city, lotId);
  if (!house || house.ownerAccountId !== accountId || !presetOf(house.type)) {
    throw new AppError('no_house', 'O editor veste a casa do catálogo (T1, T2 ou T3) do lote: construa a casa primeiro.', 409);
  }
  if (phaseOf(house, now) !== 'ready') throw new AppError('property_not_ready', 'A casa ainda está em obra.', 409);
  return house;
}

/** Guarda o rascunho: precisa seguir o kit, mas pode ainda não caber no lote. Não cobra nada. */
export async function saveDraft(
  lots: Pick<WorldStore, 'getLot'>,
  properties: Pick<PropertyStore, 'propertyOnLot'>,
  store: ProjectStore,
  input: { city: City; lotId: number; accountId: string; body: unknown },
  now: () => Date,
): Promise<{ draft: LotProject; quote: ProjectQuote }> {
  const { lot, zone, project, kit } = await ownLotProject(lots, input);
  const quote = measureProject(project, kit, lot, zone);
  const house = await properties.propertyOnLot(lot.city, lot.id);
  const old = await store.getDraft(lot.city, lot.id);
  const draft: LotProject = {
    id: old?.id ?? randomUUID(),
    city: lot.city,
    lotId: lot.id,
    propertyId: house && house.ownerAccountId === input.accountId && house.status !== 'pending' ? house.id : null,
    accountId: input.accountId,
    version: 0,
    status: 'draft',
    kit: kit.version,
    data: project,
    totalCents: quote.costCents,
    chargedCents: 0,
    heightM: quote.heightM,
    gfaM2: quote.gfaM2,
    triangles: quote.triangles,
    createdAt: now(),
    activatedAt: null,
  };
  await store.saveDraft(draft);
  return { draft, quote };
}

/** O que a obra deste projeto cobra: a diferença para o vigente (ou o pronto do tipo) e a taxa. */
export function buildCharge(total: number, baseline: number) {
  return Math.max(0, total - baseline) + REFORM_FEE_CENTS;
}

export async function buildProject(
  lots: Pick<WorldStore, 'getLot'>,
  properties: Pick<PropertyStore, 'propertyOnLot'>,
  store: ProjectStore,
  payments: ProjectPayments,
  input: { city: City; lotId: number; accountId: string; body: unknown; requestId?: string },
  now: () => Date,
): Promise<{ project: LotProject; quote: ProjectQuote }> {
  const { lot, zone, project, kit } = await ownLotProject(lots, input);
  const t = now();
  const house = await houseOf(properties, lot.city, lot.id, input.accountId, t);
  const quote = measureProject(project, kit, lot, zone);
  if (!quote.valid) {
    const failed = quote.checks.filter((c) => !c.ok).map((c) => c.code);
    throw new AppError('project_rejected', `O projeto não passa no lote: ${failed.join(', ')}.`, 422);
  }

  const current = await store.activeOf(lot.city, lot.id);
  let baseline: number;
  if (current) baseline = current.totalCents;
  else {
    const preset = presetOf(house.type)!;
    const presetKit = KITS[preset.kit]!;
    if (kitIssues(preset, presetKit, zone.key).length) throw new ProjectInvalidError(['projeto pronto fora do kit']);
    const c = projectCost(preset, presetKit, zone.key);
    baseline = c.areaCents + c.piecesCents;
  }

  const pending = await store.beginBuild({
    id: randomUUID(),
    city: lot.city,
    lotId: lot.id,
    propertyId: house.id,
    accountId: input.accountId,
    status: 'pending',
    kit: kit.version,
    data: project,
    totalCents: quote.costCents,
    chargedCents: buildCharge(quote.costCents, baseline),
    heightM: quote.heightM,
    gfaM2: quote.gfaM2,
    triangles: quote.triangles,
    createdAt: t,
    activatedAt: null,
  });

  try {
    await payments.chargeBuild(pending, input.requestId);
  } catch (error) {
    // Sem saldo: a obra não existe. Ledger fora: fica pendente e o job tenta de novo com a mesma chave.
    if (error instanceof AppError && error.code === 'insufficient_thaler') await store.dropPending(pending.id);
    throw error;
  }
  await store.activate(pending.id, t);
  // A obra feita substitui o rascunho: na próxima vez o modo obra abre a casa vigente.
  await store.dropDraft(lot.city, lot.id);
  return { project: { ...pending, status: 'active', activatedAt: t }, quote };
}

/** Obras pendentes há mais de 1 minuto: cobra de novo (mesma chave) e ativa. Devolve quantas resolveu. */
export async function settleProjects(store: ProjectStore, payments: ProjectPayments, now: Date): Promise<number> {
  let n = 0;
  for (const p of await store.stalePending(new Date(now.getTime() - 60_000), 50)) {
    try {
      await payments.chargeBuild(p);
    } catch (error) {
      if (error instanceof AppError && error.code === 'insufficient_thaler') {
        await store.dropPending(p.id);
        n++;
      }
      continue;
    }
    await store.activate(p.id, now);
    n++;
  }
  return n;
}

/** O projeto como a API devolve. */
export const lotProjectDto = (p: LotProject) => ({
  id: p.id,
  lot_id: p.lotId,
  property_id: p.propertyId,
  version: p.version,
  status: p.status,
  kit: p.kit,
  project: p.data,
  total_cents: p.totalCents,
  charged_cents: p.chargedCents,
  height_m: p.heightM,
  gfa_m2: p.gfaM2,
  triangles: p.triangles,
  created_at: p.createdAt.toISOString(),
  activated_at: p.activatedAt?.toISOString() ?? null,
});
