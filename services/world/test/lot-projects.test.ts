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
import { type LotProject, type ProjectStore, REFORM_FEE_CENTS, buildCharge, settleProjects } from '../src/domain/lot-projects.js';
import type { Polygon } from '../src/domain/lots.js';
import { KIT_2026_12_1 } from '../src/domain/project-kit.js';
import { PROJECT_PRESETS } from '../src/domain/project-presets.js';
import { type Project, kitIssues, projectCost, projectSchema } from '../src/domain/projects.js';
import { DAY_MS, type Property } from '../src/domain/properties.js';
import { LedgerProjectPayments } from '../src/infra/ledger-project-payments.js';
import { PostgresProjectStore } from '../src/infra/db/postgres-project-store.js';
import { MemoryProjectStore } from '../src/infra/memory-project-store.js';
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
    for (const [type, preset] of Object.entries(PROJECT_PRESETS)) {
      for (const zone of ['residential', 'mixed']) expect(kitIssues(preset, KIT_2026_12_1, zone), `${type} em ${zone}`).toEqual([]);
    }
  });

  it('a T1 pronta custa perto do preço da casa', () => {
    // 81 m² a 50 THALER e as peças: 5 janelas simples (40) e a porta (80).
    const c = projectCost(PROJECT_PRESETS.t1!, KIT_2026_12_1, 'residential');
    expect(c.areaCents + c.piecesCents).toBe(81 * 50_00 + (5 * 40 + 80) * 100);
  });

  it('a obra cobra a diferença positiva e a taxa', () => {
    expect(buildCharge(10_000_00, 4_000_00)).toBe(6_000_00 + REFORM_FEE_CENTS);
    expect(buildCharge(3_000_00, 4_000_00)).toBe(REFORM_FEE_CENTS);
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
    data: casa(), totalCents: 1_00, chargedCents: 1_00, heightM: 9, gfaM2: 216, triangles: 1000, createdAt: T0, activatedAt: null,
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
    };
    const p = await store.beginBuild({
      id: randomUUID(), city: 'teste', lotId: 1, propertyId: null, accountId: randomUUID(), status: 'pending', kit: '2026.12.1',
      data: casa(), totalCents: 1, chargedCents: 1, heightM: 9, gfaM2: 216, triangles: 1000, createdAt: T0, activatedAt: null,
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
