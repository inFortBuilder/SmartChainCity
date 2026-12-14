import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { buildApp as buildEconomy } from '@scc/economy/src/app.js';
import { loadConfig as economyConfig } from '@scc/economy/src/config.js';
import { MemoryLedgerStore } from '@scc/economy/src/infra/memory-store.js';
import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, afterEach, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import {
  type LotProject,
  type ProjectStore,
  REFORM_FEE_CENTS,
  buildCharge,
  canonicalJson,
  projectSha256,
  settleProjects,
} from '../src/domain/lot-projects.js';
import type { Polygon } from '../src/domain/lots.js';
import { KIT_2026_12_1 } from '../src/domain/project-kit.js';
import { PROJECT_PRESETS, ZONE_PRESETS } from '../src/domain/project-presets.js';
import { type Project, kitIssues, projectCost, projectSchema } from '../src/domain/projects.js';
import { DAY_MS, type Property } from '../src/domain/properties.js';
import { LedgerProjectPayments } from '../src/infra/ledger-project-payments.js';
import { PostgresProjectStore } from '../src/infra/db/postgres-project-store.js';
import { MemoryBuildingStore } from '../src/infra/memory-building-store.js';
import { MemoryProjectStore } from '../src/infra/memory-project-store.js';
import { MemoryUnitStore } from '../src/infra/memory-unit-store.js';
import { MemoryPropertyStore } from '../src/infra/memory-property-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, uniqueCode } from './fixtures.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const LEDGER_TOKEN = 'chave-interna-do-economy-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const T0 = new Date('2026-12-14T12:00:00Z');
const polygon: Polygon = [[0, 0], [20, 0], [20, 30], [0, 30]];

/** Casa de 4 × 3 vãos e 2 andares no meio do lote de 20 × 30 m: 216 m² e 380 THALER de peças. */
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

describe('projetos prontos', () => {
  it('seguem o kit nas zonas das casas', () => {
    for (const type of ['t1', 't2', 't3']) {
      for (const zone of ['residential', 'mixed']) expect(kitIssues(PROJECT_PRESETS[type]!, KIT_2026_12_1, zone), `${type} em ${zone}`).toEqual([]);
    }
    // Fase 2: o pronto de cada zona de prédio segue o kit dessa zona.
    for (const [zone, type] of Object.entries(ZONE_PRESETS)) expect(kitIssues(PROJECT_PRESETS[type]!, KIT_2026_12_1, zone), `${type} em ${zone}`).toEqual([]);
  });

  it('a T1 pronta custa perto do preço da casa', () => {
    // 81 m² a 50 THALER e as peças: 5 janelas simples (40) e a porta (80).
    const c = projectCost(PROJECT_PRESETS.t1!, KIT_2026_12_1, 'residential');
    expect(c.areaCents + c.piecesCents).toBe(81 * 50_00 + (5 * 40 + 80) * 100);
  });

  it('a obra cobra a diferença positiva e a taxa', () => {
    expect(buildCharge(10_000_00, 4_000_00)).toBe(6_000_00 + REFORM_FEE_CENTS);
    expect(buildCharge(3_000_00, 4_000_00)).toBe(REFORM_FEE_CENTS);
    expect(buildCharge(3_000_00, 0, 0)).toBe(3_000_00);
  });

  it('o hash do projeto não depende da ordem das chaves (o Postgres reordena o jsonb)', () => {
    const p = casa();
    const inverter = (v: unknown): unknown =>
      Array.isArray(v) ? v.map(inverter) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).reverse().map(([k, x]) => [k, inverter(x)])) : v;
    const invertido = inverter(p) as Project;
    expect(JSON.stringify(invertido)).not.toBe(JSON.stringify(p));
    expect(canonicalJson(invertido)).toBe(canonicalJson(p));
    expect(projectSha256(invertido)).toMatch(/^[0-9a-f]{64}$/);
    expect(projectSha256(invertido)).toBe(projectSha256(p));
  });
});

describe('projeto da casa de ponta a ponta (world + economy)', () => {
  const me = randomUUID();
  let economy: Awaited<ReturnType<typeof buildEconomy>>;
  let world: Awaited<ReturnType<typeof buildApp>>;
  let properties: MemoryPropertyStore;
  let projects: MemoryProjectStore;

  const house = (lotId: number, over: Partial<Property> = {}): Property => ({
    id: randomUUID(),
    city: 'teste',
    lotId,
    ownerAccountId: me,
    type: 't1',
    level: 1,
    status: 'active',
    priceCents: 4000_00,
    createdAt: new Date(T0.getTime() - 2 * DAY_MS),
    readyAt: new Date(T0.getTime() - DAY_MS),
    wearBase: 100,
    wearSince: new Date(T0.getTime() - DAY_MS),
    lastClaimAt: new Date(T0.getTime() - DAY_MS),
    ...over,
  });

  beforeEach(async () => {
    economy = await buildEconomy(economyConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: LEDGER_TOKEN }), new MemoryLedgerStore());
    const ledgerUrl = await economy.listen({ port: 0, host: '127.0.0.1' });
    // Os lotes 1, 2 e 3 são do jogador (residenciais de 20 × 30 m); o 1 tem a T1 pronta, o 2 uma em obra, o 3 nenhuma.
    const lots = new (class extends MemoryWorldStore {
      override async getLot(code: string, id: number) {
        const l = await super.getLot(code, id);
        return l ? { ...l, status: 'sold' as const, ownerAccountId: me } : l;
      }
    })();
    await lots.importCity(
      testCity('teste'),
      [1, 2, 3].map((id) => ({ id, district: 0, zone: 'residential', areaM2: 600, status: 'vacant' as const, polygon })),
    );
    properties = new MemoryPropertyStore();
    await properties.createProperty(house(1));
    await properties.createProperty(house(2, { readyAt: new Date(T0.getTime() + DAY_MS) }));
    projects = new MemoryProjectStore();
    world = await buildApp(
      loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }),
      lots,
      () => T0,
      null,
      null,
      { store: properties, payments: null },
      null,
      null,
      undefined,
      null,
      null,
      null,
      { store: projects, payments: new LedgerProjectPayments(ledgerUrl, LEDGER_TOKEN) },
    );
  });
  afterEach(async () => {
    await economy.close();
  });

  const auth = async (accountId = me) => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: 'HS256' })
      .setSubject(accountId)
      .setIssuer('scc-gateway')
      .setAudience('scc-api')
      .setExpirationTime('1h')
      .sign(new TextEncoder().encode(SECRET))}`,
  });

  const credit = (cents: bigint) =>
    economy.inject({
      method: 'POST',
      url: '/internal/v1/ledger/transactions',
      headers: { 'x-service-token': LEDGER_TOKEN, 'idempotency-key': `credito-${randomUUID()}` },
      payload: {
        kind: 'test_credit',
        legs: [
          { owner_type: 'system', owner_id: 'bridge', currency: 'THALER', amount: `-${cents}` },
          { owner_type: 'player', owner_id: me, currency: 'THALER', amount: `${cents}` },
        ],
      },
    });

  const thaler = async () =>
    BigInt(
      (await economy.inject({ method: 'GET', url: '/v1/economy/balances', headers: await auth() })).json().balances.find(
        (b: { currency: string }) => b.currency === 'THALER',
      )?.amount ?? '0',
    );

  const build = async (lot: number, payload: unknown) =>
    world.inject({ method: 'POST', url: `/v1/world/cities/teste/lots/${lot}/project/build`, headers: await auth(), payload: payload as object });

  it('a obra cobra a diferença para a T1 pronta, e a reforma a diferença para a vigente', async () => {
    await credit(20_000_00n);
    const presetCents = 81 * 50_00 + (5 * 40 + 80) * 100;
    const casaCents = 216 * 50_00 + 380_00;
    const draftUrl = '/v1/world/cities/teste/lots/1/project/draft';
    await world.inject({ method: 'PUT', url: draftUrl, headers: await auth(), payload: casa() });

    const r = await build(1, casa());
    // A obra feita apaga o rascunho do lote.
    expect((await world.inject({ method: 'GET', url: draftUrl, headers: await auth() })).statusCode).toBe(404);
    expect(r.statusCode).toBe(201);
    expect(r.json().project).toMatchObject({ version: 1, status: 'active', total_cents: casaCents, charged_cents: casaCents - presetCents + REFORM_FEE_CENTS });
    expect(await thaler()).toBe(20_000_00n - BigInt(casaCents - presetCents + REFORM_FEE_CENTS));

    // O público vê o projeto vigente, e a lista do bairro traz o projeto de cada casa.
    const pub = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/1/project' })).json().project;
    // O lote público leva o polígono e as regras da zona (o editor do SCC Builder desenha o lote).
    const lote = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/1' })).json().lot;
    expect(lote.polygon.length).toBeGreaterThanOrEqual(3);
    expect(lote.rules).toMatchObject({ setback_m: expect.any(Number), max_height_m: expect.any(Number), far: expect.any(Number) });
    expect(pub).toMatchObject({ version: 1, kit: '2026.12.1', project: { andares: 2 } });
    const bairro = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/districts/0/properties' })).json().properties;
    expect(bairro.find((p: { lot_id: number }) => p.lot_id === 1).project).toMatchObject({ version: 1, data: { andares: 2 } });
    expect(bairro.find((p: { lot_id: number }) => p.lot_id === 2).project).toBeNull();

    // Reforma mais barata (1 andar): só a taxa; a versão 1 deixa de valer.
    const before = await thaler();
    const r2 = await build(1, casa({ andares: 1, fachadas: { frente: [{ andar: 0, vao: 1, peca: 'porta_vidro' }], fundos: [], esquerda: [], direita: [] } }));
    expect(r2.json().project).toMatchObject({ version: 2, charged_cents: REFORM_FEE_CENTS });
    expect(await thaler()).toBe(before - BigInt(REFORM_FEE_CENTS));
    expect((await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/1/project' })).json().project.version).toBe(2);

    // A galeria (fase 4) é pública e mostra a vigente, sem a conta do dono nem o que ele pagou.
    const gal = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/projects?limit=5' })).json();
    expect(gal.projects).toHaveLength(1);
    expect(gal.projects[0]).toMatchObject({ lot_id: 1, version: 2, kit: '2026.12.1', project: { andares: 1 } });
    expect(gal.projects[0]).not.toHaveProperty('account_id');
    expect(gal.projects[0]).not.toHaveProperty('charged_cents');
    expect(gal.next_before).toBeNull();
  });

  it('sem THALER a obra não existe; reprovado no lote, sem casa ou com a casa em obra, não cobra', async () => {
    await credit(100_00n);
    const pobre = await build(1, casa());
    expect(pobre.statusCode).toBe(409);
    expect(pobre.json().error.code).toBe('insufficient_thaler');
    expect((await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/1/project' })).statusCode).toBe(404);

    const encostado = await build(1, casa({ planta: { vaos_largura: 4, vaos_profundidade: 3, x: 6, z: 15, rotacao: 0 } }));
    expect(encostado.statusCode).toBe(422);
    expect(encostado.json().error.code).toBe('project_rejected');
    expect((await build(3, casa())).json().error.code).toBe('no_house');
    expect((await build(2, casa())).json().error.code).toBe('property_not_ready');
    expect(await thaler()).toBe(100_00n);
  });

  it('o rascunho guarda o projeto que segue o kit, mesmo sem caber no lote, e só o dono vê', async () => {
    const url = '/v1/world/cities/teste/lots/3/project/draft';
    expect((await world.inject({ method: 'GET', url, headers: await auth() })).statusCode).toBe(404);
    const grande = casa({ andares: 6 });
    const put = await world.inject({ method: 'PUT', url, headers: await auth(), payload: grande });
    expect(put.statusCode).toBe(200);
    expect(put.json()).toMatchObject({ draft: { version: 0, status: 'draft', property_id: null }, quote: { valid: false } });
    const again = await world.inject({ method: 'PUT', url, headers: await auth(), payload: casa() });
    expect(again.json().draft.id).toBe(put.json().draft.id);
    expect((await world.inject({ method: 'GET', url, headers: await auth() })).json().draft.project.andares).toBe(2);

    const fora = await world.inject({ method: 'PUT', url, headers: await auth(), payload: casa({ cobertura: { tipo: 'cupula' } }) });
    expect(fora.json().error.code).toBe('project_invalid');
    expect((await world.inject({ method: 'GET', url, headers: await auth(randomUUID()) })).json().error.code).toBe('not_lot_owner');
  });
});

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 5 }) : null;
afterAll(async () => {
  await pool?.end();
});

describe.each([
  ['memória', () => new MemoryProjectStore() as ProjectStore, true],
  ['postgres', () => new PostgresProjectStore(pool!) as ProjectStore, pool !== null],
] as const)('ProjectStore (%s)', (_name, make, enabled) => {
  const row = (city: string, over: Partial<LotProject> = {}): Omit<LotProject, 'version'> => ({
    id: randomUUID(), city, lotId: 1, propertyId: null, accountId: randomUUID(), status: 'pending', kit: '2026.12.1',
    data: casa(), totalCents: 1_00, chargedCents: 1_00, heightM: 9, gfaM2: 216, triangles: 1000, outorgaM2: 0, outorgaCentiScity: 0,
    outorgaPaidAt: null, createdAt: T0, activatedAt: null,
    ...over,
  });

  it.skipIf(!enabled)('um rascunho por lote; versões em sequência; uma vigente', async () => {
    const store = make();
    const city = uniqueCode();
    await store.saveDraft({ ...row(city, { status: 'draft' }), version: 0 });
    const d2 = { ...row(city, { status: 'draft', totalCents: 2_00 }), version: 0 };
    await store.saveDraft(d2);
    expect(await store.getDraft(city, 1)).toMatchObject({ id: d2.id, totalCents: 2_00, data: { andares: 2 } });

    const v1 = await store.beginBuild(row(city));
    expect(v1.version).toBe(1);
    await expect(store.beginBuild(row(city))).rejects.toMatchObject({ code: 'work_in_progress' });
    await store.activate(v1.id, T0);
    await store.activate(v1.id, T0);
    const v2 = await store.beginBuild(row(city));
    expect(v2.version).toBe(2);
    await store.activate(v2.id, T0);
    expect(await store.activeOf(city, 1)).toMatchObject({ id: v2.id, status: 'active' });
    expect((await store.activeIn(city, [1, 2])).map((p) => p.id)).toEqual([v2.id]);

    const v3 = await store.beginBuild(row(city));
    await store.dropPending(v3.id);
    expect((await store.beginBuild(row(city))).version).toBe(3);
  });

  it.skipIf(!enabled)('a galeria lista as vigentes da cidade, da obra mais recente, e pagina pela data', async () => {
    const store = make();
    const city = uniqueCode();
    const ids: string[] = [];
    for (const lotId of [1, 2, 3]) {
      const v = await store.beginBuild(row(city, { lotId }));
      await store.activate(v.id, new Date(T0.getTime() + lotId * 60_000));
      ids.push(v.id);
    }
    await store.beginBuild(row(city, { lotId: 4 })); // pendente: fora
    await store.saveDraft({ ...row(city, { lotId: 5, status: 'draft' }), version: 0 }); // rascunho: fora
    await store.activate((await store.beginBuild(row(uniqueCode()))).id, T0); // outra cidade: fora
    const p1 = await store.listActive(city, 2);
    expect(p1.map((p) => p.lotId)).toEqual([3, 2]);
    const p2 = await store.listActive(city, 2, p1[1]!.activatedAt!);
    expect(p2.map((p) => p.id)).toEqual([ids[0]]);
  });
});

describe('obra de projeto pendente', () => {
  it('com o ledger fora fica pendente; o job cobra pela mesma chave e ativa', async () => {
    const store = new MemoryProjectStore();
    const charged: string[] = [];
    let up = false;
    const payments = {
      chargeBuild: async (p: LotProject) => {
        if (!up) throw new AppError('ledger_unavailable', 'fora', 502);
        charged.push(p.id);
      },
      chargeOutorga: async () => {},
    };
    const p = await store.beginBuild({
      id: randomUUID(), city: 'teste', lotId: 1, propertyId: null, accountId: randomUUID(), status: 'pending', kit: '2026.12.1',
      data: casa(), totalCents: 1, chargedCents: 1, heightM: 9, gfaM2: 216, triangles: 1000, outorgaM2: 0, outorgaCentiScity: 0,
      outorgaPaidAt: null, createdAt: T0, activatedAt: null,
    });
    await expect(
      store.beginBuild({ ...p, id: randomUUID() }),
    ).rejects.toMatchObject({ code: 'work_in_progress' });
    const later = new Date(T0.getTime() + 5 * 60_000);
    expect(await settleProjects(store, payments, later)).toBe(0);
    up = true;
    expect(await settleProjects(store, payments, later)).toBe(1);
    expect(charged).toEqual([p.id]);
    expect(await store.activeOf('teste', 1)).toMatchObject({ id: p.id, status: 'active', version: 1 });
  });
});

describe('prédio do projeto nas zonas de comércio (fase 2)', () => {
  const me = randomUUID();
  let economy: Awaited<ReturnType<typeof buildEconomy>>;
  let world: Awaited<ReturnType<typeof buildApp>>;
  let buildings: MemoryBuildingStore;

  beforeEach(async () => {
    economy = await buildEconomy(economyConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: LEDGER_TOKEN }), new MemoryLedgerStore());
    const ledgerUrl = await economy.listen({ port: 0, host: '127.0.0.1' });
    const lots = new (class extends MemoryWorldStore {
      override async getLot(code: string, id: number) {
        const l = await super.getLot(code, id);
        return l ? { ...l, status: 'sold' as const, ownerAccountId: me } : l;
      }
    })();
    // Lote 10: misto de 20 × 30 m com 600 m² (coeficiente 3,5: 2.100 m²). Lote 11: misto pequeno no cadastro, 100 m²
    // (350 m²), para passar do coeficiente.
    await lots.importCity(testCity('teste'), [
      { id: 10, district: 0, zone: 'mixed', areaM2: 600, status: 'vacant' as const, polygon },
      { id: 11, district: 0, zone: 'mixed', areaM2: 100, status: 'vacant' as const, polygon },
    ]);
    buildings = new MemoryBuildingStore();
    world = await buildApp(
      loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }),
      lots,
      () => T0,
      null,
      null,
      { store: new MemoryPropertyStore(), payments: null },
      null,
      { store: buildings, builder: null, payments: null, onchain: null, units: { store: new MemoryUnitStore(), payments: null } },
      undefined,
      null,
      null,
      null,
      { store: new MemoryProjectStore(), payments: new LedgerProjectPayments(ledgerUrl, LEDGER_TOKEN) },
    );
  });
  afterEach(async () => {
    await economy.close();
  });

  const auth = async () => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: 'HS256' })
      .setSubject(me)
      .setIssuer('scc-gateway')
      .setAudience('scc-api')
      .setExpirationTime('1h')
      .sign(new TextEncoder().encode(SECRET))}`,
  });
  const credit = (currency: 'THALER' | 'SCITY', amount: bigint) =>
    economy.inject({
      method: 'POST',
      url: '/internal/v1/ledger/transactions',
      headers: { 'x-service-token': LEDGER_TOKEN, 'idempotency-key': `credito-${randomUUID()}` },
      payload: {
        kind: 'test_credit',
        legs: [
          { owner_type: 'system', owner_id: 'bridge', currency, amount: `-${amount}` },
          { owner_type: 'player', owner_id: me, currency, amount: `${amount}` },
        ],
      },
    });
  const balance = async (currency: string) =>
    BigInt(
      (await economy.inject({ method: 'GET', url: '/v1/economy/balances', headers: await auth() })).json().balances.find(
        (b: { currency: string }) => b.currency === currency,
      )?.amount ?? '0',
    );
  const loja = (over: Partial<Project> = {}) => ({ ...PROJECT_PRESETS.loja!, planta: { ...PROJECT_PRESETS.loja!.planta, x: 10, z: 15 }, ...over });
  const quote = async (lot: number, p: unknown) =>
    (await world.inject({ method: 'POST', url: `/v1/world/cities/teste/lots/${lot}/project/quote`, headers: await auth(), payload: p as object })).json();
  const build = async (lot: number, p: unknown) =>
    world.inject({ method: 'POST', url: `/v1/world/cities/teste/lots/${lot}/project/build`, headers: await auth(), payload: p as object });
  const SCITY = 10n ** 18n;

  it('o lote sem casa vira o prédio do projeto: cobra o projeto inteiro, gera unidades e trava a planta', async () => {
    await credit('THALER', 100_000_00n);
    const kit = (await world.inject({ method: 'GET', url: '/v1/world/building-kit' })).json();
    expect(kit.zone_presets).toEqual({ mixed: 'loja', commercial: 'predio' });

    const q = await quote(10, loja());
    expect(q).toMatchObject({ valid: true, outorga: { m2: 0, scity: 0 } });
    const r = await build(10, loja());
    expect(r.statusCode).toBe(201);
    const total = q.cost.total_cents;
    // Prédio novo: o projeto inteiro, sem a taxa de reforma.
    expect(r.json().project).toMatchObject({ version: 1, property_id: null, charged_cents: total });
    expect(await balance('THALER')).toBe(100_000_00n - BigInt(total));

    // O Building já aprovado, com o hash do JSON canônico do projeto no lugar do hash do GLB.
    const b = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/10/building' })).json().building;
    expect(b).toMatchObject({ id: r.json().building_id, status: 'approved', floors: 3, model_sha256: projectSha256(r.json().project.project) });
    // A lista do bairro traz o prédio do projeto para o mapa desenhar.
    const bairro = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/districts/0/properties' })).json();
    expect(bairro.projects).toEqual([{ lot_id: 10, version: 1, data: expect.objectContaining({ andares: 3 }) }]);

    // Unidades (E3.11) sobre o prédio do projeto.
    const u = await world.inject({
      method: 'POST',
      url: `/v1/world/buildings/${b.id}/units`,
      headers: await auth(),
      payload: { units_per_floor: 2, ground_commercial: true, price_cents_per_m2: 100_00 },
    });
    expect(u.statusCode).toBe(201);
    expect(u.json().units).toHaveLength(6);

    // Com unidades, a reforma muda a aparência mas não a planta.
    const maior = await build(10, loja({ andares: 4 }));
    expect(maior.json().error.code).toBe('units_lock_size');
    const outraCor = await build(10, loja({ estilo: { parede: 'tijolo_aparente', moldura: 'esquadria_preta', cobertura: 'telha_cinza' } }));
    expect(outraCor.json().project).toMatchObject({ version: 2, charged_cents: REFORM_FEE_CENTS });
    const b2 = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/10/building' })).json().building;
    expect(b2.id).toBe(b.id);
    expect(b2.model_sha256).toBe(projectSha256(outraCor.json().project.project));
  });

  it('acima do coeficiente a obra cobra a outorga em SCITY, que fica no lote', async () => {
    // 4 × 4 vãos e 3 andares = 432 m²; o lote 11 permite 350 m²: 82 m² × 2,5 = 205 SCITY.
    const q = await quote(11, loja());
    expect(q.valid).toBe(true);
    expect(q.checks.find((c: { code: string }) => c.code === 'far')).toMatchObject({ ok: false, severity: 'fee', outorga_m2: 82 });
    expect(q.outorga).toMatchObject({ m2: 82, scity: 205, credit_m2: 0 });

    // Sem SCITY: nada é cobrado e a obra não existe.
    await credit('THALER', 100_000_00n);
    const sem = await build(11, loja());
    expect(sem.json().error.code).toBe('insufficient_scity');
    expect(await balance('THALER')).toBe(100_000_00n);

    // Com SCITY e sem THALER: a outorga é paga, a obra falha e a outorga fica no lote.
    await credit('SCITY', 300n * SCITY);
    await economy.inject({
      method: 'POST',
      url: '/internal/v1/ledger/transactions',
      headers: { 'x-service-token': LEDGER_TOKEN, 'idempotency-key': `debito-${randomUUID()}` },
      payload: {
        kind: 'test_debit',
        legs: [
          { owner_type: 'player', owner_id: me, currency: 'THALER', amount: '-10000000' },
          { owner_type: 'system', owner_id: 'bridge', currency: 'THALER', amount: '10000000' },
        ],
      },
    });
    const semThaler = await build(11, loja());
    expect(semThaler.json().error.code).toBe('insufficient_thaler');
    expect(await balance('SCITY')).toBe(95n * SCITY);
    expect((await quote(11, loja())).outorga).toMatchObject({ m2: 0, scity: 0, credit_m2: 82 });

    // A obra seguinte usa a outorga paga: só o THALER.
    await credit('THALER', 100_000_00n);
    const ok = await build(11, loja());
    expect(ok.statusCode).toBe(201);
    expect(ok.json().project).toMatchObject({ outorga_m2: 0 });
    expect(await balance('SCITY')).toBe(95n * SCITY);
    const b = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/11/building' })).json().building;
    expect(b.outorga_scity).toBe('205');
  });
});
