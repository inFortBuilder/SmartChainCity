import { randomUUID } from 'node:crypto';

import { SignJWT } from 'jose';
import { beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import type { Polygon } from '../src/domain/lots.js';
import { KIT_2026_12_1 } from '../src/domain/project-kit.js';
import {
  type Project,
  footprintCorners,
  kitIssues,
  measureProject,
  projectSchema,
  setbackCheck,
} from '../src/domain/projects.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity } from './fixtures.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const kit = KIT_2026_12_1;
const residential = { key: 'residential', setbackM: 4, maxHeightM: 15, far: 1.4 };
/** Lote residencial de 20 × 30 m com o canto em (0, 0): a área de construir é 12 × 22 m. */
const lot20x30: { polygon: Polygon; areaM2: number } = { polygon: [[0, 0], [20, 0], [20, 30], [0, 30]], areaM2: 600 };

/** Casa de 4 × 3 vãos (12 × 9 m) e 2 andares, no meio do lote, com porta, janelas e toldo na frente. */
const casa = (over: Partial<Project> = {}): Project =>
  projectSchema.parse({
    formato: 'scc.projeto/v1',
    kit: '2026.12.1',
    planta: { vaos_largura: 4, vaos_profundidade: 3, x: 10, z: 15, rotacao: 0 },
    andares: 2,
    estilo: { parede: 'reboco_creme', moldura: 'esquadria_branca', cobertura: 'telha_ceramica' },
    terreo: { tipo: 'residencial' },
    cobertura: { tipo: 'duas_aguas' },
    fachadas: {
      frente: [
        { andar: 0, vao: 1, peca: 'porta_madeira' },
        { andar: 0, vao: 2, peca: 'janela_dupla', material: 'esquadria_preta', extra: 'toldo_lona', material_extra: 'lona_verde' },
        { andar: 1, vao: 1, peca: 'sacada' },
      ],
      fundos: [],
      esquerda: [],
      direita: [{ andar: 1, vao: 0, peca: 'janela_simples' }],
    },
    ...over,
  });

describe('projeto paramétrico: geometria', () => {
  it('gira a planta em torno do centro', () => {
    const [a, b] = footprintCorners({ vaos_largura: 2, vaos_profundidade: 1, x: 0, z: 0, rotacao: 90 }, 3);
    expect(a![0]).toBeCloseTo(1.5);
    expect(a![1]).toBeCloseTo(-3);
    expect(b![0]).toBeCloseTo(1.5);
    expect(b![1]).toBeCloseTo(3);
  });

  it('confere o recuo pela distância às divisas', () => {
    const corners = footprintCorners({ vaos_largura: 4, vaos_profundidade: 3, x: 10, z: 15, rotacao: 0 }, 3);
    expect(setbackCheck(corners, lot20x30.polygon, 4)).toMatchObject({ ok: true, inside: true, min_distance_m: 4 });
    expect(setbackCheck(corners, lot20x30.polygon, 4.5)).toMatchObject({ ok: false, min_distance_m: 4 });
    const fora = footprintCorners({ vaos_largura: 4, vaos_profundidade: 3, x: 1, z: 15, rotacao: 0 }, 3);
    expect(setbackCheck(fora, lot20x30.polygon, 0)).toMatchObject({ ok: false, inside: false });
  });

  it('pede o recuo da zona só na frente da fachada e 1,5 m nos lados e fundos', () => {
    // Lote estreito de 15 × 33 m, a rua em z = 0. Casa de 9 m de largura: sobram 3 m de cada lado.
    const estreito: Polygon = [[0, 0], [15, 0], [15, 33], [0, 33]];
    const planta = (z: number, rotacao = 0) => footprintCorners({ vaos_largura: 3, vaos_profundidade: 3, x: 7.5, z, rotacao }, 3);
    // Fachada em z = 4 (centro 8,5): 4 m de jardim, 3 m nos lados.
    expect(setbackCheck(planta(8.5), estreito, 4, 1.5)).toMatchObject({ ok: true, min_distance_m: 3, required_m: 1.5, front_m: 4, required_front_m: 4 });
    // A regra antiga (4 m em volta) não deixava a casa caber.
    expect(setbackCheck(planta(8.5), estreito, 4).ok).toBe(false);
    // Fachada a 3 m da rua: falta jardim, embora os lados passem.
    expect(setbackCheck(planta(7.5), estreito, 4, 1.5)).toMatchObject({ ok: false, front_m: 3, min_distance_m: 3 });
    // Fundos a 1 m da divisa de trás: reprova pelos lados e fundos.
    expect(setbackCheck(planta(27.5), estreito, 4, 1.5)).toMatchObject({ ok: false, min_distance_m: 1 });
    // A frente é a da fachada: virada para os fundos (180°), o jardim conta até a divisa de trás.
    expect(setbackCheck(planta(24.5, 180), estreito, 4, 1.5)).toMatchObject({ ok: true, front_m: 4 });
  });

  it('mede o jardim da frente até a divisa torta', () => {
    // A divisa da frente sobe 1 m a cada 10 m: a ponta da fachada mais perto dela decide.
    const torto: Polygon = [[0, 0], [20, 2], [20, 40], [0, 40]];
    const corners = footprintCorners({ vaos_largura: 2, vaos_profundidade: 2, x: 10, z: 10, rotacao: 0 }, 3);
    // Fachada em z = 7, de x = 7 a 13: a divisa passa em z = 0,7 e 1,3 ali.
    expect(setbackCheck(corners, torto, 4, 1.5).front_m).toBeCloseTo(5.7, 1);
  });

  it('reprova a planta que uma ponta do lote côncavo atravessa', () => {
    // Lote em U: a ponta do meio (de z = 0 a z = 20, entre x = 9 e x = 11) corta a planta, que tem os 4 cantos dentro.
    const u: Polygon = [[0, 0], [9, 0], [9, 20], [11, 20], [11, 0], [20, 0], [20, 30], [0, 30]];
    const corners = footprintCorners({ vaos_largura: 6, vaos_profundidade: 2, x: 10, z: 22, rotacao: 0 }, 3);
    expect(setbackCheck(corners, u, 0)).toMatchObject({ ok: false });
  });
});

describe('projeto paramétrico: kit e medidas', () => {
  it('mede, conta triângulos e dá o preço', () => {
    const q = measureProject(casa(), kit, lot20x30, residential);
    expect(q.valid).toBe(true);
    expect(q).toMatchObject({ widthM: 12, depthM: 9, footprintM2: 108, gfaM2: 216, floors: 2 });
    // Térreo 3,5 + 1 andar de 3 + telhado de 2,5.
    expect(q.heightM).toBe(9);
    // 28 células de parede (12 tri), 24 de laje (4) e 12 de telhado (8), mais as peças e o toldo.
    expect(q.triangles).toBe(28 * 12 + 24 * 4 + 12 * 8 + (150 - 12) + (180 - 12) + (400 - 12) + (120 - 12) + 80);
    // 216 m² a 50 THALER e as peças: porta 80, janela dupla 60, toldo 50, sacada 150, janela simples 40.
    expect(q.areaCents).toBe(216 * 50_00);
    expect(q.piecesCents).toBe((80 + 60 + 50 + 150 + 40) * 100);
    expect(q.costCents).toBe(q.areaCents + q.piecesCents);
  });

  it('reprova acima do gabarito e do coeficiente', () => {
    const alto = measureProject(casa({ andares: 5 }), kit, lot20x30, residential);
    expect(alto.valid).toBe(false);
    // 3,5 + 4 × 3 + 2,5 = 18 m, acima dos 15. Os 540 m² cabem no coeficiente (1,4 × 600 = 840).
    expect(alto.checks.find((c) => c.code === 'height')).toMatchObject({ ok: false, value_m: 18, max_m: 15 });
    expect(alto.checks.find((c) => c.code === 'far')).toMatchObject({ ok: true });
    const pequeno = measureProject(casa(), kit, { ...lot20x30, areaM2: 150 }, residential);
    expect(pequeno.checks.find((c) => c.code === 'far')).toMatchObject({ ok: false, gfa_m2: 216, max_m2: 210 });
  });

  it('aponta peças fora do kit, do andar, da zona e do material', () => {
    const p = casa({
      terreo: { tipo: 'comercial' },
      fachadas: {
        frente: [
          { andar: 0, vao: 0, peca: 'sacada' },
          { andar: 1, vao: 1, peca: 'porta_vidro' },
          { andar: 0, vao: 2, peca: 'vitrine' },
          { andar: 0, vao: 3, peca: 'janela_simples', material: 'lona_verde' },
          { andar: 0, vao: 3, peca: 'janela_dupla' },
          { andar: 0, vao: 9, peca: 'janela_dupla' },
          { andar: 0, vao: 0, extra: 'janela_dupla' },
        ],
        fundos: [{ andar: 0, vao: 0, peca: 'nave_espacial' }],
        esquerda: [],
        direita: [],
      },
    });
    const issues = kitIssues(p, kit, 'residential');
    expect(issues).toEqual(
      expect.arrayContaining([
        'terreo: térreo comercial não é permitido nesta zona',
        'frente[andar 0, vão 0]: sacada não vai neste andar',
        'frente[andar 1, vão 1]: porta_vidro só vai no térreo',
        'frente[andar 0, vão 2]: vitrine não é permitida nesta zona',
        'frente[andar 0, vão 3]: janela_simples não aceita o material lona_verde',
        'frente[andar 0, vão 3]: célula repetida',
        'frente[andar 0, vão 9]: fora do prédio',
        'frente[andar 0, vão 0]: janela_dupla não é um extra do kit',
        'fundos[andar 0, vão 0]: nave_espacial não é peça de fachada',
      ]),
    );
    expect(kitIssues(casa(), kit, 'residential')).toEqual([]);
  });
});

describe('projeto paramétrico: API', () => {
  const owner = randomUUID();
  let world: Awaited<ReturnType<typeof buildApp>>;

  const auth = async (accountId: string) => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: 'HS256' })
      .setSubject(accountId)
      .setIssuer('scc-gateway')
      .setAudience('scc-api')
      .setExpirationTime('1h')
      .sign(new TextEncoder().encode(SECRET))}`,
  });

  beforeEach(async () => {
    // O lote 1 é do jogador (residencial, 20 × 30 m); o 2 é de outro; o 3 não tem polígono.
    const lots = new (class extends MemoryWorldStore {
      override async getLot(code: string, id: number) {
        const l = await super.getLot(code, id);
        if (!l) return l;
        return id === 1 || id === 3 ? { ...l, status: 'sold' as const, ownerAccountId: owner } : { ...l, status: 'sold' as const, ownerAccountId: randomUUID() };
      }
    })();
    await lots.importCity(testCity('teste'), [
      { id: 1, district: 0, zone: 'residential', areaM2: 600, status: 'vacant', polygon: lot20x30.polygon },
      { id: 2, district: 0, zone: 'residential', areaM2: 600, status: 'vacant', polygon: lot20x30.polygon },
      { id: 3, district: 0, zone: 'residential', areaM2: 600, status: 'vacant', polygon: null },
    ]);
    world = await buildApp(loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }), lots, () => new Date('2026-12-14T12:00:00Z'));
  });

  const quote = async (lot: number, payload: unknown, who = owner) =>
    world.inject({ method: 'POST', url: `/v1/world/cities/teste/lots/${lot}/project/quote`, headers: await auth(who), payload: payload as object });

  it('publica o kit vigente', async () => {
    const r = await world.inject({ method: 'GET', url: '/v1/world/building-kit' });
    expect(r.statusCode).toBe(200);
    const k = r.json().kit;
    expect(k).toMatchObject({ version: '2026.12.1', provisional: true, bay_m: 3, default_facade: 'parede_lisa' });
    expect(k.pieces.find((p: { id: string }) => p.id === 'sacada')).toMatchObject({ slot: 'fachada', min_floor: 1, cost_cents: 150_00 });
    expect(r.json()).toMatchObject({ reform_fee_cents: 100_00, presets: { t1: { formato: 'scc.projeto/v1' } } });
  });

  it('orça o projeto no lote do dono, sem gravar', async () => {
    const r = await quote(1, casa());
    expect(r.statusCode).toBe(200);
    expect(r.json()).toMatchObject({
      valid: true,
      kit: '2026.12.1',
      size: { width_m: 12, depth_m: 9, height_m: 9, floors: 2, gfa_m2: 216 },
      cost: { area_cents: 216 * 50_00, pieces_cents: 380_00, total_cents: 216 * 50_00 + 380_00, currency: 'THALER', provisional: true },
    });
    // Encostado na divisa: o orçamento sai, mas reprovado no recuo.
    const encostado = await quote(1, casa({ planta: { vaos_largura: 4, vaos_profundidade: 3, x: 6, z: 15, rotacao: 0 } }));
    expect(encostado.json().valid).toBe(false);
    expect(encostado.json().checks[0]).toMatchObject({ code: 'fits_setback', ok: false, min_distance_m: 0 });
  });

  it('recusa o lote de outro, o lote sem polígono, o projeto fora do kit e o grande demais', async () => {
    expect((await quote(2, casa())).json().error.code).toBe('not_lot_owner');
    expect((await quote(3, casa())).json().error.code).toBe('lot_without_polygon');
    const semToken = await world.inject({ method: 'POST', url: '/v1/world/cities/teste/lots/1/project/quote', payload: casa() });
    expect(semToken.statusCode).toBe(401);

    const fora = await quote(1, casa({ cobertura: { tipo: 'cupula' } }));
    expect(fora.statusCode).toBe(422);
    expect(fora.json()).toMatchObject({ error: { code: 'project_invalid' }, issues: ['cobertura: cupula não é uma cobertura do kit'] });

    expect((await quote(1, { ...casa(), kit: '1999.1' })).json().error.code).toBe('unknown_kit');
    expect((await quote(1, { ...casa(), sobra: 1 })).json().error.code).toBe('invalid_request');
    const enorme = { ...casa(), fachadas: { ...casa().fachadas, fundos: Array.from({ length: 400 }, (_, i) => ({ andar: i % 60, vao: i % 20, peca: 'janela_dupla' })) } };
    expect((await quote(1, enorme)).statusCode).toBe(413);
  });
});
