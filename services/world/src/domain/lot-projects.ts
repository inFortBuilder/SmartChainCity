import { createHash, randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

import type { Building, BuildingStore } from './buildings.js';
import type { City, WorldStore } from './lots.js';
import { ZONE_PRESETS, presetOf } from './project-presets.js';
import { KITS } from './project-kit.js';
import {
  type Project,
  type ProjectCheck,
  type ProjectQuote,
  ProjectInvalidError,
  kitIssues,
  measureProject,
  OUTORGA_CENTI_SCITY_PER_M2,
  ownLotProject,
  projectCost,
} from './projects.js';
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
 *
 * Fase 2 (comércio e prédios):
 * - **Prédio do projeto.** Nas zonas mista e comercial, o lote sem casa recebe o projeto como prédio: a primeira obra
 *   cobra o projeto inteiro (sem taxa de reforma) e grava um `Building` já aprovado (as peças são do kit, nada a
 *   moderar). Com ele valem as unidades (E3.11) e o voucher do `BuildingNFT`, com o SHA-256 do JSON canônico do
 *   projeto no lugar do hash do GLB. Depois que há unidades, a reforma não muda a planta, os andares nem o térreo.
 * - **Outorga onerosa.** Acima do coeficiente, a obra cobra primeiro a outorga em SCITY (chave
 *   `project-outorga:<projeto>`) e depois o THALER. A área paga fica no lote para sempre: se o THALER faltar
 *   depois, a obra fica `failed` e a outorga paga vale na próxima.
 */

export const REFORM_FEE_CENTS = 100_00;

export type LotProjectStatus = 'draft' | 'pending' | 'active' | 'superseded' | 'failed';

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
  /** Área acima do coeficiente que esta obra paga de outorga (m²) e o valor, em centésimos de SCITY. */
  outorgaM2: number;
  outorgaCentiScity: number;
  /** Quando a outorga foi paga (null: não há, ou ainda não). */
  outorgaPaidAt: Date | null;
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
  /** Galeria (fase 4): os projetos vigentes da cidade, do mais recente; `before` pagina pela data da obra. */
  listActive(city: string, limit: number, before?: Date, exceptKit?: string): Promise<LotProject[]>;
  /** Abre a obra com a próxima versão; `work_in_progress` (409) se o lote já tem uma pendente. */
  beginBuild(p: Omit<LotProject, 'version'>): Promise<LotProject>;
  dropPending(id: string): Promise<void>;
  /** A obra paga vira a vigente; a anterior fica `superseded`. Repetir não faz nada. */
  activate(id: string, at: Date): Promise<void>;
  stalePending(before: Date, limit: number): Promise<LotProject[]>;
  /** A outorga da obra foi paga. */
  markOutorgaPaid(id: string, at: Date): Promise<void>;
  /** A obra pendente não sai (THALER insuficiente), mas a outorga já paga fica valendo no lote. */
  failPending(id: string): Promise<void>;
  /** Área de outorga já paga no lote (m²), somando todas as obras. */
  outorgaCreditM2(city: string, lotId: number): Promise<number>;
}

export interface ProjectPayments {
  chargeBuild(p: LotProject, requestId?: string): Promise<void>;
  /** SCITY do jogador para a Prefeitura, chave `project-outorga:<projeto>`. */
  chargeOutorga(p: LotProject, requestId?: string): Promise<void>;
}

/** O prédio do projeto (fase 2): o `Building` do lote e as unidades dele. */
export interface ProjectBuildings {
  store: Pick<BuildingStore, 'buildingOnLot' | 'createBuilding' | 'updateProjectBuilding'>;
  /** Quantas unidades o prédio já tem (0 sem unidades). */
  unitCount(buildingId: string): Promise<number>;
}

/** Zonas em que o lote sem casa recebe o projeto como prédio. */
export const BUILDING_ZONES = Object.keys(ZONE_PRESETS);

/** O prédio GLB (E2.10) tem o job do SCC Builder; o do projeto, `projeto:<lote>`. */
export const isProjectBuilding = (b: Pick<Building, 'jobId'>) => b.jobId.startsWith('projeto:');

/** JSON canônico (chaves em ordem): o mesmo texto em qualquer cliente, para o hash do `BuildingNFT`. */
export function canonicalJson(v: unknown): string {
  if (Array.isArray(v)) return `[${v.map(canonicalJson).join(',')}]`;
  if (v && typeof v === 'object') {
    const o = v as Record<string, unknown>;
    return `{${Object.keys(o)
      .filter((k) => o[k] !== undefined)
      .sort()
      .map((k) => `${JSON.stringify(k)}:${canonicalJson(o[k])}`)
      .join(',')}}`;
  }
  return JSON.stringify(v);
}

export const projectSha256 = (p: Project) => createHash('sha256').update(canonicalJson(p)).digest('hex');

const WEI_PER_CENTI = 10n ** 16n;
const OUTORGA_CENTI = OUTORGA_CENTI_SCITY_PER_M2;
export const outorgaWei = (centiScity: number) => BigInt(centiScity) * WEI_PER_CENTI;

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
  const quote = measureProject(project, kit, lot, zone, await store.outorgaCreditM2(lot.city, lot.id));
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
    outorgaM2: quote.outorgaM2,
    outorgaCentiScity: quote.outorgaCentiScity,
    outorgaPaidAt: null,
    createdAt: now(),
    activatedAt: null,
  };
  await store.saveDraft(draft);
  return { draft, quote };
}

/** O que a obra deste projeto cobra: a diferença para o vigente (ou o pronto do tipo) e a taxa. */
export function buildCharge(total: number, baseline: number, fee = REFORM_FEE_CENTS) {
  return Math.max(0, total - baseline) + fee;
}

/** A reforma de um prédio que já tem unidades não muda a área de cada uma: planta, andares e térreo ficam. */
function sameSize(a: Project, b: Project) {
  return (
    a.planta.vaos_largura === b.planta.vaos_largura &&
    a.planta.vaos_profundidade === b.planta.vaos_profundidade &&
    a.andares === b.andares &&
    a.terreo.tipo === b.terreo.tipo
  );
}

export async function buildProject(
  lots: Pick<WorldStore, 'getLot'>,
  properties: Pick<PropertyStore, 'propertyOnLot'>,
  store: ProjectStore,
  payments: ProjectPayments,
  input: { city: City; lotId: number; accountId: string; body: unknown; requestId?: string },
  now: () => Date,
  buildings: ProjectBuildings | null = null,
): Promise<{ project: LotProject; quote: ProjectQuote }> {
  const { lot, zone, project, kit } = await ownLotProject(lots, input);
  const t = now();
  const current = await store.activeOf(lot.city, lot.id);

  // Onde o projeto entra: a casa do catálogo (fase 1) ou, sem casa, o prédio do projeto (fase 2).
  const onLot = await properties.propertyOnLot(lot.city, lot.id);
  const house = onLot || !BUILDING_ZONES.includes(zone.key) ? await houseOf(properties, lot.city, lot.id, input.accountId, t) : null;
  if (!house) {
    if (!buildings) throw new AppError('buildings_disabled', 'Os prédios estão desligados.', 503);
    const b = await buildings.store.buildingOnLot(lot.city, lot.id);
    if (b && !isProjectBuilding(b)) throw new AppError('lot_has_building', 'Este lote já tem um prédio de construtor.', 409);
    if (b && current && !sameSize(current.data, project) && (await buildings.unitCount(b.id)) > 0) {
      throw new AppError('units_lock_size', 'O prédio já tem unidades: a reforma não muda a planta, os andares nem o térreo.', 409);
    }
  }

  const quote = measureProject(project, kit, lot, zone, await store.outorgaCreditM2(lot.city, lot.id));
  if (!quote.valid) {
    const failed = quote.checks.filter((c) => !c.ok && c.severity !== 'fee').map((c) => c.code);
    throw new AppError('project_rejected', `O projeto não passa no lote: ${failed.join(', ')}.`, 422);
  }

  let baseline = 0;
  let fee = REFORM_FEE_CENTS;
  if (current) baseline = current.totalCents;
  else if (house) {
    const preset = presetOf(house.type)!;
    const presetKit = KITS[preset.kit]!;
    if (kitIssues(preset, presetKit, zone.key).length) throw new ProjectInvalidError(['projeto pronto fora do kit']);
    const c = projectCost(preset, presetKit, zone.key);
    baseline = c.areaCents + c.piecesCents;
  } else fee = 0; // Prédio novo: paga o projeto inteiro, sem taxa de reforma.

  const pending = await store.beginBuild({
    id: randomUUID(),
    city: lot.city,
    lotId: lot.id,
    propertyId: house?.id ?? null,
    accountId: input.accountId,
    status: 'pending',
    kit: kit.version,
    data: project,
    totalCents: quote.costCents,
    chargedCents: buildCharge(quote.costCents, baseline, fee),
    heightM: quote.heightM,
    gfaM2: quote.gfaM2,
    triangles: quote.triangles,
    outorgaM2: quote.outorgaM2,
    outorgaCentiScity: quote.outorgaCentiScity,
    outorgaPaidAt: null,
    createdAt: t,
    activatedAt: null,
  });

  const done = await payAndActivate(store, payments, pending, t, input.requestId);
  if (!done.ok) throw done.error;
  if (buildings && !house) await syncProjectBuilding(buildings.store, store, done.project, quote.checks, t);
  // A obra feita substitui o rascunho: na próxima vez o modo obra abre a casa vigente.
  await store.dropDraft(lot.city, lot.id);
  return { project: done.project, quote };
}

/**
 * Cobra a obra pendente e a ativa: a outorga (SCITY) primeiro, depois o THALER, cada um com a sua chave.
 * Sem SCITY, a obra não existe; sem THALER depois da outorga paga, a obra fica `failed` e a outorga vale no lote.
 * Ledger fora: a obra fica pendente e o job tenta de novo com as mesmas chaves.
 */
async function payAndActivate(
  store: ProjectStore,
  payments: ProjectPayments,
  p: LotProject,
  at: Date,
  requestId?: string,
): Promise<{ ok: true; project: LotProject } | { ok: false; error: unknown; settled: boolean }> {
  let outorgaPaidAt = p.outorgaPaidAt;
  try {
    if (p.outorgaCentiScity > 0 && !outorgaPaidAt) {
      await payments.chargeOutorga(p, requestId);
      outorgaPaidAt = at;
      await store.markOutorgaPaid(p.id, at);
    }
    await payments.chargeBuild(p, requestId);
  } catch (error) {
    if (error instanceof AppError && (error.code === 'insufficient_scity' || error.code === 'insufficient_thaler')) {
      if (outorgaPaidAt) await store.failPending(p.id);
      else await store.dropPending(p.id);
      return { ok: false, error, settled: true };
    }
    return { ok: false, error, settled: false };
  }
  await store.activate(p.id, at);
  return { ok: true, project: { ...p, outorgaPaidAt, status: 'active', activatedAt: at } };
}

/**
 * O `Building` do prédio do projeto: criado na primeira obra, já aprovado; atualizado nas reformas. O `modelSha256` é
 * o hash do JSON canônico do projeto vigente; a outorga é a soma paga no lote.
 */
export async function syncProjectBuilding(
  buildings: ProjectBuildings['store'],
  projects: Pick<ProjectStore, 'outorgaCreditM2'>,
  p: LotProject,
  checks: ProjectCheck[],
  at: Date,
): Promise<void> {
  const fields = {
    modelVersion: p.version,
    rotationDeg: p.data.planta.rotacao,
    position: [p.data.planta.x, p.data.planta.z] as [number, number],
    heightM: p.heightM,
    footprintM2: Math.round(p.gfaM2 / p.data.andares),
    floors: p.data.andares,
    gfaM2: Math.round(p.gfaM2),
    outorgaWei: outorgaWei(Math.round((await projects.outorgaCreditM2(p.city, p.lotId)) * OUTORGA_CENTI)),
    checks,
    modelSha256: projectSha256(p.data),
  };
  const b = await buildings.buildingOnLot(p.city, p.lotId);
  if (b) {
    if (isProjectBuilding(b)) await buildings.updateProjectBuilding(b.id, fields);
    return;
  }
  await buildings.createBuilding({
    id: randomUUID(),
    city: p.city,
    lotId: p.lotId,
    ownerAccountId: p.accountId,
    jobId: `projeto:${p.lotId}`,
    modelId: 'scc.projeto/v1',
    ...fields,
    artifacts: { projeto: `/v1/world/cities/${p.city}/lots/${p.lotId}/project` },
    status: 'approved',
    reviewNote: 'Projeto do SCC Kit: sem moderação.',
    createdAt: at,
    reviewedAt: at,
  });
}

/** Depois da obra que o job terminou: o prédio do projeto (lote sem casa) com as checagens refeitas no lote. */
export async function afterSettledProject(
  lots: Pick<WorldStore, 'getLot' | 'getCity'>,
  buildings: ProjectBuildings['store'] | null,
  projects: Pick<ProjectStore, 'outorgaCreditM2'>,
  p: LotProject,
  at: Date,
): Promise<void> {
  if (!buildings || p.propertyId !== null) return;
  const lot = await lots.getLot(p.city, p.lotId);
  const zone = (await lots.getCity(p.city))?.zones.find((z) => z.key === lot?.zone);
  const kit = KITS[p.kit];
  const checks = lot?.polygon && zone && kit ? measureProject(p.data, kit, { polygon: lot.polygon, areaM2: lot.areaM2 }, zone).checks : [];
  await syncProjectBuilding(buildings, projects, p, checks, at);
}

/**
 * Obras pendentes há mais de 1 minuto: cobra de novo (mesmas chaves) e ativa. Devolve quantas resolveu.
 * `onActivated` termina o que vem depois (o prédio do projeto, a casa modular); `onDropped` desfaz a obra sem THALER.
 */
export async function settleProjects(
  store: ProjectStore,
  payments: ProjectPayments,
  now: Date,
  onActivated: (p: LotProject) => Promise<void> = async () => {},
  onDropped: (p: LotProject) => Promise<void> = async () => {},
): Promise<number> {
  let n = 0;
  for (const p of await store.stalePending(new Date(now.getTime() - 60_000), 50)) {
    const r = await payAndActivate(store, payments, p, now);
    if (r.ok) {
      await onActivated(r.project);
      n++;
    } else if (r.settled) {
      await onDropped(p);
      n++;
    }
  }
  return n;
}

/** O projeto como a API devolve. */
/** O projeto na galeria: o que qualquer um vê na rua, sem a conta do dono nem o que ele pagou. */
export const galleryDto = (p: LotProject) => ({
  lot_id: p.lotId,
  version: p.version,
  kit: p.kit,
  project: p.data,
  total_cents: p.totalCents,
  height_m: p.heightM,
  gfa_m2: p.gfaM2,
  triangles: p.triangles,
  activated_at: p.activatedAt?.toISOString() ?? null,
});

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
  outorga_m2: p.outorgaM2,
  outorga_scity: p.outorgaCentiScity / 100,
  outorga_paid_at: p.outorgaPaidAt?.toISOString() ?? null,
  created_at: p.createdAt.toISOString(),
  activated_at: p.activatedAt?.toISOString() ?? null,
});
