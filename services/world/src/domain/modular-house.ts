import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { z } from 'zod';

import type { BuildingStore } from './buildings.js';
import { type LotProject, type ProjectPayments, type ProjectStore, REFORM_FEE_CENTS, buildCharge } from './lot-projects.js';
import type { City, Lot, Polygon, WorldStore, Zone } from './lots.js';
import {
  MODULAR_FINISHES,
  MODULAR_FLOOR_M,
  MODULAR_MAX_FLOOR,
  MODULAR_MAX_PIECES,
  MODULAR_PIECES,
  MODULAR_SLAB_M,
  type ModularPiece,
} from './modular-kit.js';
import type { Project } from './projects.js';
import { insidePolygon, segmentDistance } from './projects.js';
import { MODULAR_TYPE, type Property, type PropertyStore } from './properties.js';

/**
 * A casa modular, `scc.casa/v1`: montada peça por peça no SCC Builder (tools/scc-builder/src/casa/) e comprada para um
 * lote do jogador. O editor desenha; quem confere as peças no lote, dá o preço e cobra é o world (ADR-0002).
 *
 * Onde fica guardada: nada de tabela nova.
 * - A casa é um `Property` do tipo `modular`: visita, moradia, IPTU, água e energia, aluguel por dia (house-rent.ts:
 *   1 a 30 dias, 90% ao dono, as mesmas regras do Bairro de Férias) e troca de dono valem como nas outras casas.
 * - A lista de peças é um `LotProject` com o kit `MODULAR_KIT`, com as versões, a obra pendente e o job do projeto.
 *
 * A compra: cobra o valor de todas as peças (THALER para a queima, `project-build:<projeto>`), e só então a casa vale. A
 * reforma cobra a diferença positiva mais a taxa, como no projeto paramétrico. Sem THALER, nada fica; com o ledger
 * fora, os dois registros ficam pendentes e o job termina.
 *
 * PREMISSAS: fica pronta na hora; não rende do pool P2E (a renda dela é o aluguel); zonas residencial e mista, sem
 * outorga; o recuo da frente é o da zona e o dos outros lados é de 1,5 m; deck, degraus, móveis, jardim e cercas podem
 * ficar no recuo; a cerca pode ficar em cima da divisa.
 */
export const HOUSE_FORMAT = 'scc.casa/v1';
export const MODULAR_KIT = 'casa-modular-1';
export const MODULAR_ZONES = ['residential', 'mixed'];
export const HOUSE_SIDE_SETBACK_M = 1.5;
/** A folga da conta de "dentro do lote" (o editor usa a mesma, em lote.js). */
const SLACK_M = 0.05;
/** No recuo, o eixo da parede é que conta: a meia espessura dela (10 cm) pode passar. */
const SETBACK_SLACK_M = 0.15;
const MAX_HOUSE_BYTES = 200 * 1024;

const num = z.number().finite();
const finish = (k: keyof typeof MODULAR_FINISHES) => z.enum(MODULAR_FINISHES[k] as readonly [string, ...string[]]);
export const houseSchema = z
  .object({
    formato: z.literal(HOUSE_FORMAT),
    nome: z.string().max(40),
    cores: z.object({ parede: finish('parede'), telha: finish('telha'), moldura: finish('moldura'), porta: finish('porta') }).strict(),
    /** O ponto do lote em que fica a origem da casa, e a rotação em graus. A frente é o +z da casa. */
    planta: z.object({ lote: z.number().int().optional(), x: num, z: num, rotacao: z.number().min(-360).max(360) }).strict(),
    pecas: z
      .array(
        z
          .object({
            p: z.string().refine((id) => Object.hasOwn(MODULAR_PIECES, id), 'peça fora do kit'),
            x: num,
            z: num,
            a: z.number().int().min(0).max(MODULAR_MAX_FLOOR),
            g: z.number().int().min(0).max(3),
            /** Só a cerca da divisa: o rumo em graus e o comprimento em metros. */
            r: z.number().min(-360).max(360).optional(),
            l: z.number().min(0.1).max(3).optional(),
          })
          .strict()
          .refine((o) => (o.r === undefined && o.l === undefined) || MODULAR_PIECES[o.p]?.fence === true, 'só a cerca sai da grade'),
      )
      .min(1)
      .max(MODULAR_MAX_PIECES),
  })
  .strict();

export type ModularHouse = z.infer<typeof houseSchema>;
type Piece = ModularHouse['pecas'][number];

export interface HouseCheck {
  code: 'house' | 'fits_lot' | 'setback' | 'height' | 'far';
  ok: boolean;
  [k: string]: unknown;
}

export interface HouseQuote {
  valid: boolean;
  checks: HouseCheck[];
  totalCents: number;
  structureCents: number;
  furnitureCents: number;
  outdoorCents: number;
  pieces: number;
  areaM2: number;
  heightM: number;
}

type P = [number, number];
const round2 = (n: number) => Math.round(n * 100) / 100;

/** Da casa para o lote: a mesma conta do rotation.y do Three.js. */
export function toLot(planta: ModularHouse['planta'], [x, z]: P): P {
  const r = (planta.rotacao * Math.PI) / 180;
  return [planta.x + x * Math.cos(r) + z * Math.sin(r), planta.z - x * Math.sin(r) + z * Math.cos(r)];
}

/** O chão que a peça ocupa, [x0, z0, x1, z1], no sistema da casa. */
function rectOf(o: Piece, k: ModularPiece): [number, number, number, number] {
  const [w, d] = o.g % 2 ? [k.size[1], k.size[0]] : k.size;
  return [o.x - w / 2, o.z - d / 2, o.x + w / 2, o.z + d / 2];
}

function checkPiece(o: Piece, house: ModularHouse, polygon: Polygon, frontM: number, sideM: number): 'ok' | 'out' | 'setback' {
  const k = MODULAR_PIECES[o.p]!;
  const inside = ([x0, z0, x1, z1]: [number, number, number, number]) =>
    insidePolygon(([[x0, z0], [x1, z0], [x1, z1], [x0, z1]] as P[]).map((p) => toLot(house.planta, p)), polygon);
  if (k.fence) {
    const c = toLot(house.planta, [o.x, o.z]);
    const near = polygon.some((a, i) => segmentDistance(c, c, a as P, polygon[(i + 1) % polygon.length] as P) <= FENCE_SLACK_M);
    return near || insidePolygon([c], polygon) ? 'ok' : 'out';
  }
  const [x0, z0, x1, z1] = rectOf(o, k);
  if (!inside([x0 + SLACK_M, z0 + SLACK_M, x1 - SLACK_M, z1 - SLACK_M])) return 'out';
  if (!k.setback) return 'ok';
  const d = sideM - SETBACK_SLACK_M;
  return inside([x0 - d, z0 - d, x1 + d, z1 + frontM - SETBACK_SLACK_M]) ? 'ok' : 'setback';
}
/** O editor junta os pontos de um lado quase reto: a cerca pode ficar um pouco fora da curva do polígono. */
const FENCE_SLACK_M = 0.6;

/** Lê o corpo da requisição como casa. */
export function parseHouse(body: unknown): ModularHouse {
  if (Buffer.byteLength(JSON.stringify(body ?? null)) > MAX_HOUSE_BYTES) {
    throw new AppError('house_too_large', `A casa passa de ${MAX_HOUSE_BYTES / 1024} KB.`, 413);
  }
  const r = houseSchema.safeParse(body);
  if (!r.success) {
    const i = r.error.issues[0];
    throw new AppError('house_invalid', `A casa não segue o kit: ${i ? `${i.path.join('.')}: ${i.message}` : 'formato'}.`, 422);
  }
  return r.data;
}

export const isOutsideDoor = (p: string) => p === 'parede_porta' || p === 'parede_porta_vidro';

/** O valor, as medidas e as checagens da casa no lote. */
export function measureHouse(house: ModularHouse, lot: { polygon: Polygon; areaM2: number }, zone: Pick<Zone, 'setbackM' | 'maxHeightM' | 'far'>): HouseQuote {
  const sum = { estrutura: 0, moveis: 0, externo: 0 };
  let areaM2 = 0;
  let heightM = 0;
  let out = 0;
  let setback = 0;
  const side = Math.min(HOUSE_SIDE_SETBACK_M, zone.setbackM);
  for (const o of house.pecas) {
    const k = MODULAR_PIECES[o.p]!;
    sum[k.group] += k.cents;
    if (o.p === 'piso') areaM2 += k.size[0] * k.size[1];
    if (k.setback) heightM = Math.max(heightM, MODULAR_SLAB_M + o.a * MODULAR_FLOOR_M + k.heightM);
    const c = checkPiece(o, house, lot.polygon, zone.setbackM, side);
    if (c === 'out') out++;
    else if (c === 'setback') setback++;
  }
  const maxGfa = round2(zone.far * lot.areaM2);
  const hasDoor = house.pecas.some((o) => o.a === 0 && isOutsideDoor(o.p));
  const hasFloor = house.pecas.some((o) => o.a === 0 && o.p === 'piso');
  const checks: HouseCheck[] = [
    { code: 'house', ok: hasDoor && hasFloor, door: hasDoor, floor: hasFloor },
    { code: 'fits_lot', ok: out === 0, pieces_out: out },
    { code: 'setback', ok: setback === 0, pieces: setback, front_m: zone.setbackM, side_m: side },
    { code: 'height', ok: heightM <= zone.maxHeightM + 1e-6, value_m: round2(heightM), max_m: zone.maxHeightM },
    { code: 'far', ok: areaM2 <= maxGfa + 1e-6, gfa_m2: areaM2, max_m2: maxGfa },
  ];
  return {
    valid: checks.every((c) => c.ok),
    checks,
    totalCents: sum.estrutura + sum.moveis + sum.externo,
    structureCents: sum.estrutura,
    furnitureCents: sum.moveis,
    outdoorCents: sum.externo,
    pieces: house.pecas.length,
    areaM2,
    heightM: round2(heightM),
  };
}

// ------------------------------------------------------------------------------------------------ o lote

interface Deps {
  lots: Pick<WorldStore, 'getLot' | 'lotsOfDistrict'>;
  properties: Pick<PropertyStore, 'propertyOnLot' | 'createProperty' | 'activateProperty' | 'dropPendingProperty'>;
  buildings: Pick<BuildingStore, 'buildingOnLot'> | null;
  projects: ProjectStore;
}

export const isModularProject = (p: Pick<LotProject, 'kit'>) => p.kit === MODULAR_KIT;
export const houseOfProject = (p: LotProject) => p.data as unknown as ModularHouse;

/** O que já está no lote: a casa modular do jogador (reforma) ou o motivo de não poder construir. */
async function occupancy(deps: Deps, lot: Lot, accountId: string | null): Promise<{ property: Property | null; reason: string | null }> {
  const p = await deps.properties.propertyOnLot(lot.city, lot.id);
  if (p && p.type !== MODULAR_TYPE) return { property: null, reason: 'lot_has_property' };
  if (p && p.status === 'pending') return { property: null, reason: 'work_in_progress' };
  if (p && p.ownerAccountId !== accountId) return { property: null, reason: 'not_owner' };
  if (await deps.buildings?.buildingOnLot(lot.city, lot.id)) return { property: null, reason: 'lot_has_building' };
  return { property: p, reason: MODULAR_ZONES.includes(lot.zone) ? null : 'zone_not_allowed' };
}

/**
 * A direção da rua: o lado do lote que não encosta em outro lote do bairro (o mais comprido, na esquina). Null se
 * todos encostam. Os lotes não guardam a rua; o jogo usa a malha viária dele, que o world não tem.
 */
export function streetSide(lot: { id: number; polygon: Polygon }, neighbours: { id: number; polygon: Polygon | null }[]): P | null {
  const poly = lot.polygon;
  const area = poly.reduce((s, [x, z], i) => s + x * poly[(i + 1) % poly.length]![1] - poly[(i + 1) % poly.length]![0] * z, 0);
  const sign = area > 0 ? 1 : -1;
  const xs = poly.map((p) => p[0]);
  const zs = poly.map((p) => p[1]);
  const PROBE = 2.5;
  const box = [Math.min(...xs) - PROBE, Math.min(...zs) - PROBE, Math.max(...xs) + PROBE, Math.max(...zs) + PROBE] as const;
  const near = neighbours.filter(
    (n) => n.id !== lot.id && n.polygon?.some(([x, z]) => x > box[0] - 60 && x < box[2] + 60 && z > box[1] - 60 && z < box[3] + 60),
  );
  // Soma a frente livre por direção (de 10 em 10 graus): o lado pode vir em vários pedaços.
  const free = new Map<number, { len: number; n: P }>();
  poly.forEach(([ax, az], i) => {
    const [bx, bz] = poly[(i + 1) % poly.length]!;
    const len = Math.hypot(bx - ax, bz - az);
    if (len < 0.5) return;
    const n: P = [(sign * (bz - az)) / len, (-sign * (bx - ax)) / len];
    const probe: P = [(ax + bx) / 2 + n[0] * PROBE, (az + bz) / 2 + n[1] * PROBE];
    if (near.some((o) => insidePolygon([probe], o.polygon!))) return;
    const key = Math.round((Math.atan2(n[0], n[1]) * 18) / Math.PI);
    const f = free.get(key) ?? { len: 0, n };
    f.len += len;
    free.set(key, f);
  });
  const best = [...free.values()].sort((a, b) => b.len - a.len)[0];
  return best ? best.n : null;
}

/** O terreno para o editor: o polígono, os recuos, o lado da rua e a casa que já está lá. */
export async function houseSite(deps: Deps, input: { city: City; lotId: number; accountId: string | null }) {
  const lot = await deps.lots.getLot(input.city.code, input.lotId);
  if (!lot) throw new AppError('not_found', 'Lote não encontrado.', 404);
  const zone = input.city.zones.find((x) => x.key === lot.zone);
  if (!lot.polygon || !zone) throw new AppError('lot_without_polygon', 'Este lote ainda não tem o desenho no servidor.', 409);
  const mine = input.accountId !== null && lot.status === 'sold' && lot.ownerAccountId === input.accountId;
  const { property, reason } = await occupancy(deps, lot, input.accountId);
  const current = property ? await deps.projects.activeOf(lot.city, lot.id) : null;
  return {
    lot: { id: lot.id, zone: lot.zone, area_m2: Math.round(lot.areaM2), polygon: lot.polygon, mine },
    rules: {
      front_m: zone.setbackM,
      side_m: Math.min(HOUSE_SIDE_SETBACK_M, zone.setbackM),
      max_height_m: zone.maxHeightM,
      far: zone.far,
    },
    street: streetSide({ id: lot.id, polygon: lot.polygon }, await deps.lots.lotsOfDistrict(lot.city, lot.district)),
    can_build: mine && reason === null,
    reason: mine ? reason : 'not_lot_owner',
    house: mine && current && isModularProject(current) ? houseDto(current) : null,
  };
}

export const houseDto = (p: LotProject) => ({
  lot_id: p.lotId,
  property_id: p.propertyId,
  version: p.version,
  total_cents: p.totalCents,
  data: houseOfProject(p),
});

interface Prepared {
  lot: Lot;
  house: ModularHouse;
  property: Property | null;
  quote: HouseQuote;
  chargeCents: number;
}

/** O mesmo caminho no orçamento e na compra: o lote é seu, está livre (ou com a sua casa modular), e a casa é do kit. */
async function prepare(deps: Deps, input: { city: City; lotId: number; accountId: string; body: unknown }): Promise<Prepared> {
  const lot = await deps.lots.getLot(input.city.code, input.lotId);
  if (!lot) throw new AppError('not_found', 'Lote não encontrado.', 404);
  if (lot.status !== 'sold' || lot.ownerAccountId !== input.accountId) {
    throw new AppError('not_lot_owner', 'Só o dono do lote pode construir nele.', 403);
  }
  const zone = input.city.zones.find((x) => x.key === lot.zone);
  if (!lot.polygon || !zone) throw new AppError('lot_without_polygon', 'Este lote ainda não tem o desenho no servidor.', 409);
  const { property, reason } = await occupancy(deps, lot, input.accountId);
  if (reason) {
    const texts: Record<string, string> = {
      lot_has_property: 'Este lote já tem uma casa do catálogo.',
      lot_has_building: 'Este lote já tem um prédio.',
      work_in_progress: 'A compra da casa deste lote ainda está sendo paga.',
      not_owner: 'A casa deste lote é de outra pessoa.',
      zone_not_allowed: 'A casa modular só vai em zona residencial ou de uso misto.',
    };
    throw new AppError(reason, texts[reason] ?? 'O lote não está livre.', 409);
  }
  const house = parseHouse(input.body);
  if (house.planta.lote !== undefined && house.planta.lote !== lot.id) throw new AppError('house_invalid', 'A casa foi montada para outro lote.', 422);
  const quote = measureHouse(house, { polygon: lot.polygon, areaM2: lot.areaM2 }, zone);
  const current = property ? await deps.projects.activeOf(lot.city, lot.id) : null;
  return { lot, house, property, quote, chargeCents: property ? buildCharge(quote.totalCents, current?.totalCents ?? 0) : quote.totalCents };
}

const quoteOut = (p: Prepared) => ({
  valid: p.quote.valid,
  checks: p.quote.checks,
  total_cents: p.quote.totalCents,
  structure_cents: p.quote.structureCents,
  furniture_cents: p.quote.furnitureCents,
  outdoor_cents: p.quote.outdoorCents,
  charge_cents: p.chargeCents,
  reform: p.property !== null,
  fee_cents: p.property ? REFORM_FEE_CENTS : 0,
  pieces: p.quote.pieces,
  area_m2: p.quote.areaM2,
  height_m: p.quote.heightM,
});

export async function quoteHouse(deps: Deps, input: { city: City; lotId: number; accountId: string; body: unknown }) {
  return quoteOut(await prepare(deps, input));
}

export async function buyHouse(
  deps: Deps,
  payments: ProjectPayments,
  input: { city: City; lotId: number; accountId: string; body: unknown; requestId?: string },
  now: () => Date,
) {
  const ready = await prepare(deps, input);
  const { lot, house, quote, chargeCents } = ready;
  if (!quote.valid) {
    const failed = quote.checks.filter((c) => !c.ok).map((c) => c.code);
    throw new AppError('house_rejected', `A casa não passa no lote: ${failed.join(', ')}.`, 422);
  }
  const t = now();
  const fresh = ready.property === null;
  const property: Property = ready.property ?? {
    id: randomUUID(),
    city: lot.city,
    lotId: lot.id,
    ownerAccountId: input.accountId,
    type: MODULAR_TYPE,
    level: 1,
    status: 'pending',
    priceCents: quote.totalCents,
    createdAt: t,
    readyAt: t,
    wearBase: 100,
    wearSince: t,
    lastClaimAt: t,
  };
  // A casa pendente segura o lote; quem termina (ou desfaz) é esta compra ou o job do projeto, nunca o dos imóveis.
  if (fresh) await deps.properties.createProperty(property);
  let project: LotProject;
  try {
    project = await deps.projects.beginBuild({
      id: randomUUID(),
      city: lot.city,
      lotId: lot.id,
      propertyId: property.id,
      accountId: input.accountId,
      status: 'pending',
      kit: MODULAR_KIT,
      data: house as unknown as Project,
      totalCents: quote.totalCents,
      chargedCents: chargeCents,
      heightM: quote.heightM,
      gfaM2: quote.areaM2,
      triangles: 0,
      outorgaM2: 0,
      outorgaCentiScity: 0,
      outorgaPaidAt: null,
      createdAt: t,
      activatedAt: null,
    });
  } catch (error) {
    if (fresh) await deps.properties.dropPendingProperty(property.id);
    throw error;
  }
  try {
    await payments.chargeBuild(project, input.requestId);
  } catch (error) {
    if (error instanceof AppError && error.code === 'insufficient_thaler') {
      await deps.projects.dropPending(project.id);
      if (fresh) await deps.properties.dropPendingProperty(property.id);
    }
    throw error;
  }
  // Nesta ordem: se o processo cair no meio, a obra continua pendente, e o job termina com a mesma chave.
  if (fresh) await deps.properties.activateProperty(property.id);
  await deps.projects.activate(project.id, t);
  return { house: houseDto({ ...project, status: 'active', activatedAt: t }), quote: quoteOut(ready) };
}

/**
 * A casa pendente sem obra pendente (o processo caiu entre as duas gravações, antes de cobrar): sai do lote. Roda
 * depois do job dos projetos.
 */
export async function dropOrphanHouses(
  properties: Pick<PropertyStore, 'pendingProperties' | 'dropPendingProperty'>,
  projects: Pick<ProjectStore, 'stalePending'>,
  now: Date,
): Promise<number> {
  const stale = (await properties.pendingProperties(new Date(now.getTime() - 5 * 60_000))).filter((p) => p.type === MODULAR_TYPE);
  if (!stale.length) return 0;
  const waiting = new Set((await projects.stalePending(now, 10_000)).map((p) => p.propertyId));
  const orphans = stale.filter((p) => !waiting.has(p.id));
  for (const p of orphans) await properties.dropPendingProperty(p.id);
  return orphans.length;
}

/** Depois que o job resolve a obra pendente: a casa passa a valer (paga) ou sai do lote (sem THALER). */
export async function afterSettledHouse(properties: Pick<PropertyStore, 'activateProperty' | 'dropPendingProperty'>, p: LotProject, paid: boolean) {
  if (!isModularProject(p) || !p.propertyId) return;
  // Numa reforma a casa já está ativa, e nenhuma das duas mexe nela.
  if (paid) await properties.activateProperty(p.propertyId);
  else await properties.dropPendingProperty(p.propertyId);
}
