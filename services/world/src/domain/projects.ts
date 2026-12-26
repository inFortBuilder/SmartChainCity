import { AppError } from '@scc/shared';
import { z } from 'zod';

import type { City, Lot, Polygon, WorldStore, Zone } from './lots.js';
import { CURRENT_KIT, KITS, type Kit, type KitPiece } from './project-kit.js';

/**
 * Projeto paramétrico de casa ou prédio, `scc.projeto/v1` (ADR-0018, fase 0).
 *
 * O projeto guarda medidas em vãos, o número de andares e ids de peças e materiais do SCC Kit. Quem mede, confere
 * as regras do lote e dá o preço é o world (ADR-0002); o cliente só desenha. Nesta fase só há o orçamento (`quote`):
 * nada é gravado nem cobrado.
 *
 * Geometria, no mesmo sistema do `lot.polygon` (metros, [x, z]):
 * - `planta.x`/`planta.z` é o centro da planta; a largura corre no eixo local u = (cos r, sin r) e a profundidade no
 *   eixo v = (−sin r, cos r), com r = `planta.rotacao` em graus;
 * - a `frente` é a face em v = −profundidade/2, e os vãos dela contam de u negativo para u positivo; os `fundos` a face
 *   oposta; a `esquerda` a face em u = −largura/2 e a `direita` a de u = +largura/2, com os vãos contados de v negativo
 *   para v positivo.
 */

export const PROJECT_FORMAT = 'scc.projeto/v1';
/** Tamanho máximo do projeto em JSON. */
export const MAX_PROJECT_BYTES = 16 * 1024;
const MAX_BAYS = 20;
const MAX_FLOORS = 60;

const id = z.string().regex(/^[a-z0-9_]{1,40}$/);
const cell = z
  .object({
    andar: z.number().int().min(0).max(MAX_FLOORS - 1),
    vao: z.number().int().min(0).max(MAX_BAYS - 1),
    peca: id.optional(),
    material: id.nullable().optional(),
    extra: id.optional(),
    material_extra: id.nullable().optional(),
  })
  .strict();
const side = z.array(cell).max(MAX_BAYS * MAX_FLOORS);

export const projectSchema = z
  .object({
    formato: z.literal(PROJECT_FORMAT),
    kit: z.string().min(1).max(20),
    planta: z
      .object({
        vaos_largura: z.number().int().min(1).max(MAX_BAYS),
        vaos_profundidade: z.number().int().min(1).max(MAX_BAYS),
        x: z.number().finite(),
        z: z.number().finite(),
        rotacao: z.number().min(-360).max(360),
      })
      .strict(),
    andares: z.number().int().min(1).max(MAX_FLOORS),
    estilo: z.object({ parede: id, moldura: id, cobertura: id }).strict(),
    terreo: z.object({ tipo: z.enum(['residencial', 'comercial']) }).strict(),
    cobertura: z.object({ tipo: id }).strict(),
    fachadas: z.object({ frente: side, fundos: side, esquerda: side, direita: side }).strict(),
  })
  .strict();

export type Project = z.infer<typeof projectSchema>;
export type SideName = keyof Project['fachadas'];
const SIDES: SideName[] = ['frente', 'fundos', 'esquerda', 'direita'];

/** O projeto usa peças ou materiais que não cabem no kit ou na zona: nada é medido. */
export class ProjectInvalidError extends AppError {
  constructor(readonly issues: string[]) {
    super('project_invalid', `O projeto não segue o kit: ${issues.slice(0, 3).join('; ')}${issues.length > 3 ? '…' : ''}`, 422);
  }
}

export interface ProjectCheck {
  code: 'fits_setback' | 'height' | 'far' | 'triangles';
  ok: boolean;
  [k: string]: unknown;
}

export interface ProjectQuote {
  /** Passa no lote. Acima do coeficiente continua válido: a obra cobra a outorga (`outorgaM2`). */
  valid: boolean;
  kit: string;
  checks: ProjectCheck[];
  widthM: number;
  depthM: number;
  heightM: number;
  floors: number;
  footprintM2: number;
  gfaM2: number;
  triangles: number;
  areaCents: number;
  piecesCents: number;
  costCents: number;
  /** Área acima do coeficiente que ainda não foi paga no lote (m²); 0 se coube. */
  outorgaM2: number;
  /** Outorga onerosa dessa área, em centésimos de SCITY. */
  outorgaCentiScity: number;
  /** Outorga já paga no lote (m²), por obras anteriores: vale para sempre. */
  outorgaCreditM2: number;
}

/**
 * Outorga onerosa (doc 13 §4.1, como o E2.10): SCITY por m² construído acima do coeficiente. É o mesmo valor do
 * `lot_outorga_scity_m2` do SCC Builder. PREMISSA: 2,5 SCITY por m².
 */
export const OUTORGA_CENTI_SCITY_PER_M2 = 250;

// ------------------------------------------------------------------------------------------------ geometria

type P = [number, number];

/** Os 4 cantos da planta, no sentido u−v−, u+v−, u+v+, u−v+. */
export function footprintCorners(planta: Project['planta'], bayM: number): P[] {
  const w = (planta.vaos_largura * bayM) / 2;
  const d = (planta.vaos_profundidade * bayM) / 2;
  const r = (planta.rotacao * Math.PI) / 180;
  const u: P = [Math.cos(r), Math.sin(r)];
  const v: P = [-Math.sin(r), Math.cos(r)];
  return [
    [-w, -d],
    [w, -d],
    [w, d],
    [-w, d],
  ].map(([a, b]) => [planta.x + a! * u[0] + b! * v[0], planta.z + a! * u[1] + b! * v[1]] as P);
}

function pointInPolygon([x, z]: P, poly: Polygon): boolean {
  let inside = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
    const [xi, zi] = poly[i]!;
    const [xj, zj] = poly[j]!;
    if (zi > z !== zj > z && x < ((xj - xi) * (z - zi)) / (zj - zi) + xi) inside = !inside;
  }
  return inside;
}

function pointSegment([px, pz]: P, [ax, az]: P, [bx, bz]: P): number {
  const dx = bx - ax;
  const dz = bz - az;
  const len = dx * dx + dz * dz;
  const t = len === 0 ? 0 : Math.max(0, Math.min(1, ((px - ax) * dx + (pz - az) * dz) / len));
  return Math.hypot(px - (ax + t * dx), pz - (az + t * dz));
}

const cross = (o: P, a: P, b: P) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);

function segmentsCross(a: P, b: P, c: P, d: P): boolean {
  const d1 = cross(c, d, a);
  const d2 = cross(c, d, b);
  const d3 = cross(a, b, c);
  const d4 = cross(a, b, d);
  return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
}

export function segmentDistance(a: P, b: P, c: P, d: P): number {
  if (segmentsCross(a, b, c, d)) return 0;
  return Math.min(pointSegment(a, c, d), pointSegment(b, c, d), pointSegment(c, a, b), pointSegment(d, a, b));
}

/** Os cantos ficam dentro do polígono e nenhuma divisa cruza a borda? Vale para lote côncavo. */
export function insidePolygon(corners: P[], polygon: Polygon): boolean {
  for (let i = 0; i < corners.length; i++)
    for (let j = 0; j < polygon.length; j++)
      if (segmentsCross(corners[i]!, corners[(i + 1) % corners.length]!, polygon[j] as P, polygon[(j + 1) % polygon.length] as P))
        return false;
  return corners.every((c) => pointInPolygon(c, polygon));
}

/**
 * Quanto cabe de jardim na frente da fachada (m, até 50): o retângulo da largura da fachada que sai dela para fora
 * (−v) fica dentro do lote até essa profundidade. Os cantos vêm de footprintCorners (os dois primeiros são a fachada).
 */
export function frontYard(corners: P[], polygon: Polygon): number {
  const [a, b, , d] = corners as [P, P, P, P];
  // −v: da fachada para fora (do canto u−v+ para o u−v−), unitário.
  const len = Math.hypot(a[0] - d[0], a[1] - d[1]);
  const out: P = [(a[0] - d[0]) / len, (a[1] - d[1]) / len];
  const yard = (m: number): P[] => [a, b, [b[0] + out[0] * m, b[1] + out[1] * m], [a[0] + out[0] * m, a[1] + out[1] * m]];
  let lo = 0;
  let hi = 50;
  if (insidePolygon(yard(hi), polygon)) return hi;
  for (let i = 0; i < 30; i++) {
    const mid = (lo + hi) / 2;
    if (insidePolygon(yard(mid), polygon)) lo = mid;
    else hi = mid;
  }
  return lo;
}

/**
 * A planta cabe no lote com o recuo? Os cantos ficam dentro do polígono, nenhuma divisa cruza a planta, a menor
 * distância entre a borda da planta e as divisas é pelo menos o recuo dos lados (`sideM`), e na frente da fachada
 * cabe um jardim de `frontM` (o recuo da zona). Vale para lote côncavo.
 */
export function setbackCheck(corners: P[], polygon: Polygon, frontM: number, sideM: number = frontM): ProjectCheck {
  let crossed = false;
  let min = Infinity;
  for (let i = 0; i < corners.length; i++) {
    const a = corners[i]!;
    const b = corners[(i + 1) % corners.length]!;
    for (let j = 0; j < polygon.length; j++) {
      const c = polygon[j] as P;
      const d = polygon[(j + 1) % polygon.length] as P;
      if (segmentsCross(a, b, c, d)) crossed = true;
      min = Math.min(min, segmentDistance(a, b, c, d));
    }
  }
  const inside = !crossed && corners.every((c) => pointInPolygon(c, polygon));
  const distance = inside ? min : 0;
  const front = inside ? frontYard(corners, polygon) : 0;
  return {
    code: 'fits_setback',
    ok: inside && distance >= sideM - 1e-6 && front >= frontM - 1e-6,
    inside,
    min_distance_m: Math.round(distance * 100) / 100,
    required_m: sideM,
    front_m: Math.round(front * 100) / 100,
    required_front_m: frontM,
  };
}

// ------------------------------------------------------------------------------------------------ kit

const baysOf = (p: Project, s: SideName) => (s === 'frente' || s === 'fundos' ? p.planta.vaos_largura : p.planta.vaos_profundidade);

/** Confere o projeto contra o kit e a zona. Devolve os problemas (vazio: segue o kit). */
export function kitIssues(p: Project, kit: Kit, zone: string): string[] {
  const issues: string[] = [];
  const pieces = new Map(kit.pieces.map((x) => [x.id, x]));
  const materials = new Map(kit.materials.map((m) => [m.id, m]));
  const material = (where: string, matId: string | null | undefined, piece: KitPiece) => {
    if (matId == null) return;
    const m = materials.get(matId);
    if (!m) issues.push(`${where}: material ${matId} não existe`);
    else if (piece.material !== m.slot) issues.push(`${where}: ${piece.id} não aceita o material ${matId}`);
  };
  const inZone = (where: string, piece: KitPiece) => {
    if (!piece.zones.includes(zone)) issues.push(`${where}: ${piece.id} não é permitida nesta zona`);
  };

  const style = (key: keyof Project['estilo'], slot: string) => {
    const m = materials.get(p.estilo[key]);
    if (!m || m.slot !== slot) issues.push(`estilo.${key}: ${p.estilo[key]} não é material de ${slot}`);
  };
  style('parede', 'parede');
  style('moldura', 'esquadria');
  style('cobertura', 'cobertura');

  const roof = pieces.get(p.cobertura.tipo);
  if (!roof || roof.slot !== 'cobertura') issues.push(`cobertura: ${p.cobertura.tipo} não é uma cobertura do kit`);
  else inZone('cobertura', roof);

  if (p.terreo.tipo === 'comercial' && !kit.commercialGroundZones.includes(zone)) {
    issues.push('terreo: térreo comercial não é permitido nesta zona');
  }

  for (const s of SIDES) {
    const seen = new Set<string>();
    for (const c of p.fachadas[s]) {
      const where = `${s}[andar ${c.andar}, vão ${c.vao}]`;
      if (c.andar >= p.andares || c.vao >= baysOf(p, s)) {
        issues.push(`${where}: fora do prédio`);
        continue;
      }
      const k = `${c.andar}:${c.vao}`;
      if (seen.has(k)) issues.push(`${where}: célula repetida`);
      seen.add(k);
      if (c.peca === undefined && c.extra === undefined) issues.push(`${where}: sem peça nem extra`);
      if (c.peca !== undefined) {
        const piece = pieces.get(c.peca);
        if (!piece || (piece.slot !== 'fachada' && piece.slot !== 'terreo')) issues.push(`${where}: ${c.peca} não é peça de fachada`);
        else {
          if (piece.slot === 'terreo' && c.andar !== 0) issues.push(`${where}: ${piece.id} só vai no térreo`);
          if ((piece.minFloor ?? 0) > c.andar) issues.push(`${where}: ${piece.id} não vai neste andar`);
          inZone(where, piece);
          material(where, c.material, piece);
        }
      } else if (c.material != null) issues.push(`${where}: material sem peça`);
      if (c.extra !== undefined) {
        const extra = pieces.get(c.extra);
        if (!extra || extra.slot !== 'extra') issues.push(`${where}: ${c.extra} não é um extra do kit`);
        else {
          inZone(where, extra);
          material(where, c.material_extra, extra);
        }
      } else if (c.material_extra != null) issues.push(`${where}: material de extra sem extra`);
    }
  }
  return issues;
}

/**
 * Preço do projeto na zona: área construída × preço por m² + as peças especiais. Não depende da posição, então serve
 * também para os projetos prontos (project-presets.ts). Supõe o projeto já conferido por `kitIssues`.
 */
export function projectCost(p: Project, kit: Kit, zoneKey: string): { areaCents: number; piecesCents: number } {
  const pieces = new Map(kit.pieces.map((x) => [x.id, x]));
  const gfaM2 = p.planta.vaos_largura * kit.bayM * p.planta.vaos_profundidade * kit.bayM * p.andares;
  let piecesCents = pieces.get(p.cobertura.tipo)?.costCents ?? 0;
  for (const s of SIDES) {
    for (const c of p.fachadas[s]) {
      if (c.peca !== undefined) piecesCents += pieces.get(c.peca)?.costCents ?? 0;
      if (c.extra !== undefined) piecesCents += pieces.get(c.extra)?.costCents ?? 0;
    }
  }
  return { areaCents: Math.round(gfaM2 * (kit.centsPerM2[zoneKey] ?? 0)), piecesCents };
}

/** Medidas, triângulos, preço e as checagens do lote. Supõe o projeto já conferido por `kitIssues`. */
export function measureProject(
  p: Project,
  kit: Kit,
  lot: { polygon: Polygon; areaM2: number },
  zone: Pick<Zone, 'key' | 'setbackM' | 'maxHeightM' | 'far'>,
  outorgaCreditM2 = 0,
): ProjectQuote {
  const pieces = new Map(kit.pieces.map((x) => [x.id, x]));
  const L = p.planta.vaos_largura;
  const D = p.planta.vaos_profundidade;
  const widthM = L * kit.bayM;
  const depthM = D * kit.bayM;
  const roof = pieces.get(p.cobertura.tipo)!;
  const ground = kit.groundFloorM[p.terreo.tipo];
  const heightM = round2(ground + (p.andares - 1) * kit.floorM + (roof.heightM ?? 0));
  const footprintM2 = widthM * depthM;
  const gfaM2 = footprintM2 * p.andares;

  // Triângulos: cada célula da fachada (a padrão, se não listada), os extras, as lajes e a cobertura.
  const cells = 2 * (L + D) * p.andares;
  const facadeDefault = pieces.get(kit.defaultFacade)!.triangles;
  let triangles = cells * facadeDefault + L * D * p.andares * kit.slabTrianglesPerBay + L * D * roof.triangles;
  for (const s of SIDES) {
    for (const c of p.fachadas[s]) {
      if (c.peca !== undefined) triangles += pieces.get(c.peca)!.triangles - facadeDefault;
      if (c.extra !== undefined) triangles += pieces.get(c.extra)!.triangles;
    }
  }
  const maxTriangles = kit.maxTriangles[zone.key] ?? 0;
  const { areaCents, piecesCents } = projectCost(p, kit, zone.key);
  const maxGfa = round2(zone.far * lot.areaM2);
  // Acima do coeficiente: a outorga já paga no lote vale primeiro; o resto a obra cobra em SCITY (fase 2).
  const outorgaM2 = round2(Math.max(0, gfaM2 - maxGfa - outorgaCreditM2));
  const outorgaCentiScity = Math.round(outorgaM2 * OUTORGA_CENTI_SCITY_PER_M2);

  const checks: ProjectCheck[] = [
    setbackCheck(footprintCorners(p.planta, kit.bayM), lot.polygon, zone.setbackM, Math.min(kit.sideSetbackM, zone.setbackM)),
    { code: 'height', ok: heightM <= zone.maxHeightM + 1e-6, value_m: heightM, max_m: zone.maxHeightM },
    // Passar do coeficiente não reprova: exige outorga onerosa (severity fee), como no E2.10.
    outorgaM2 > 0
      ? { code: 'far', ok: false, severity: 'fee', gfa_m2: gfaM2, max_m2: maxGfa, credit_m2: outorgaCreditM2, outorga_m2: outorgaM2, outorga_scity: outorgaCentiScity / 100 }
      : { code: 'far', ok: true, gfa_m2: gfaM2, max_m2: maxGfa, credit_m2: outorgaCreditM2 },
    { code: 'triangles', ok: triangles <= maxTriangles, value: triangles, max: maxTriangles },
  ];
  return {
    valid: checks.every((c) => c.ok || c.severity === 'fee'),
    kit: kit.version,
    checks,
    widthM,
    depthM,
    heightM,
    floors: p.andares,
    footprintM2,
    gfaM2,
    triangles,
    areaCents,
    piecesCents,
    costCents: areaCents + piecesCents,
    outorgaM2,
    outorgaCentiScity,
    outorgaCreditM2,
  };
}

const round2 = (n: number) => Math.round(n * 100) / 100;

/** Lê o corpo da requisição como projeto: tamanho, esquema e versão do kit. */
export function parseProject(body: unknown): { project: Project; kit: Kit } {
  if (Buffer.byteLength(JSON.stringify(body ?? null)) > MAX_PROJECT_BYTES) {
    throw new AppError('project_too_large', `O projeto passa de ${MAX_PROJECT_BYTES / 1024} KB.`, 413);
  }
  const project = projectSchema.parse(body);
  const kit = KITS[project.kit];
  if (!kit) throw new AppError('unknown_kit', `Versão do kit desconhecida; a vigente é ${CURRENT_KIT.version}.`, 422);
  return { project, kit };
}

/** O lote do dono, com polígono e zona; e o projeto lido e conferido contra o kit da zona. */
export async function ownLotProject(
  lots: Pick<WorldStore, 'getLot'>,
  input: { city: City; lotId: number; accountId: string; body: unknown },
): Promise<{ lot: Lot & { polygon: Polygon }; zone: Zone; project: Project; kit: Kit }> {
  const lot: Lot | null = await lots.getLot(input.city.code, input.lotId);
  if (!lot) throw new AppError('not_found', 'Lote não encontrado.', 404);
  if (lot.status !== 'sold' || lot.ownerAccountId !== input.accountId) {
    throw new AppError('not_lot_owner', 'Só o dono do lote pode projetar nele.', 403);
  }
  if (!lot.polygon) {
    throw new AppError('lot_without_polygon', 'Este lote ainda não tem o polígono no servidor; reimporte a cidade.', 409);
  }
  const zone = input.city.zones.find((z) => z.key === lot.zone);
  if (!zone) throw new AppError('zone_not_allowed', 'Zona do lote sem regras.', 409);
  const { project, kit } = parseProject(input.body);
  const issues = kitIssues(project, kit, zone.key);
  if (issues.length) throw new ProjectInvalidError(issues);
  return { lot: { ...lot, polygon: lot.polygon }, zone, project, kit };
}

/** Orçamento do projeto no lote do jogador: só o dono, com o polígono e a zona do próprio banco. Não grava nada. */
export async function quoteProject(
  lots: Pick<WorldStore, 'getLot'>,
  input: { city: City; lotId: number; accountId: string; body: unknown },
  outorgaCredit: (city: string, lotId: number) => Promise<number> = async () => 0,
): Promise<ProjectQuote> {
  const { lot, zone, project, kit } = await ownLotProject(lots, input);
  return measureProject(project, kit, lot, zone, await outorgaCredit(lot.city, lot.id));
}

/** O orçamento como a API devolve. Os preços são premissas (ADR-0018 §4). */
export const quoteDto = (q: ProjectQuote) => ({
  valid: q.valid,
  kit: q.kit,
  checks: q.checks,
  size: {
    width_m: q.widthM,
    depth_m: q.depthM,
    height_m: q.heightM,
    floors: q.floors,
    footprint_m2: q.footprintM2,
    gfa_m2: q.gfaM2,
    triangles: q.triangles,
  },
  cost: { area_cents: q.areaCents, pieces_cents: q.piecesCents, total_cents: q.costCents, currency: 'THALER', provisional: true },
  outorga: {
    m2: q.outorgaM2,
    scity: q.outorgaCentiScity / 100,
    credit_m2: q.outorgaCreditM2,
    scity_per_m2: OUTORGA_CENTI_SCITY_PER_M2 / 100,
    currency: 'SCITY',
    provisional: true,
  },
});
