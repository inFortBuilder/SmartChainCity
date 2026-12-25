import { createHash, randomUUID } from 'node:crypto';

import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import type { Building, BuildingStore } from '../src/domain/buildings.js';
import { lotCode } from '../src/domain/lots.js';
import type { BuildingReport, ReportStore } from '../src/domain/reports.js';
import { PostgresBuildingStore } from '../src/infra/db/postgres-building-store.js';
import { PostgresReportStore } from '../src/infra/db/postgres-report-store.js';
import { MemoryBuildingStore } from '../src/infra/memory-building-store.js';
import { MemoryReportStore } from '../src/infra/memory-report-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, testLots, uniqueCode } from './fixtures.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const INTERNAL = 'token-interno-do-world-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const T0 = new Date('2026-12-25T12:00:00Z');
const HOUR = 3_600_000;
const GLB = Buffer.from('glTF de mentira');

const building = (over: Partial<Building> = {}): Building => ({
  id: randomUUID(), city: uniqueCode(), lotId: 4, ownerAccountId: randomUUID(), jobId: 'job_abc', modelId: 'mdl_1', modelVersion: 1,
  rotationDeg: 0, position: [85, 5], heightM: 9.6, footprintM2: 16, floors: 3, gfaM2: 41, outorgaWei: 0n, checks: [], artifacts: {},
  modelSha256: createHash('sha256').update(GLB).digest('hex'), status: 'approved', reviewNote: null, createdAt: T0, reviewedAt: T0, ...over,
});
const report = (buildingId: string, over: Partial<BuildingReport> = {}): BuildingReport => ({
  id: randomUUID(), buildingId, reporterAccountId: randomUUID(), reason: 'offensive', details: null, status: 'open', note: null, createdAt: T0, resolvedAt: null, ...over,
});

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 5 }) : null;
afterAll(async () => {
  await pool?.end();
});

describe.each([
  ['memória', () => ({ buildings: new MemoryBuildingStore() as BuildingStore, reports: new MemoryReportStore() as ReportStore }), true],
  ['postgres', () => ({ buildings: new PostgresBuildingStore(pool!) as BuildingStore, reports: new PostgresReportStore(pool!) as ReportStore }), pool !== null],
] as const)('ReportStore (%s)', (_name, make, enabled) => {
  it.skipIf(!enabled)('uma denúncia por conta e prédio, com limite por dia; a decisão fecha só as que o moderador viu', async () => {
    const { buildings, reports } = make();
    const [a, b, c] = [building(), building(), building()];
    for (const x of [a, b, c]) await buildings.createBuilding(x);
    const since = new Date(T0.getTime() - 24 * HOUR);
    const me = randomUUID();
    await reports.addReport(report(a.id, { reporterAccountId: me, details: 'tem um palavrão' }), 2, since);
    await expect(reports.addReport(report(a.id, { reporterAccountId: me }), 2, since)).rejects.toMatchObject({ code: 'already_reported' });
    await reports.addReport(report(b.id, { reporterAccountId: me }), 2, since);
    await expect(reports.addReport(report(c.id, { reporterAccountId: me }), 2, since)).rejects.toMatchObject({ code: 'report_limit' });
    // No dia seguinte pode de novo.
    await reports.addReport(report(c.id, { reporterAccountId: me, createdAt: new Date(T0.getTime() + 25 * HOUR) }), 2, new Date(T0.getTime() + HOUR));
    expect(await reports.hasReported(a.id, me)).toBe(true);
    expect(await reports.hasReported(a.id, randomUUID())).toBe(false);

    const late = report(a.id, { createdAt: new Date(T0.getTime() + 2 * HOUR) });
    await reports.addReport(late, 2, since);
    const open = async () => (await reports.openReports(10_000)).filter((r) => r.buildingId === a.id);
    expect((await open()).map((r) => r.details)).toEqual(['tem um palavrão', null]);
    expect(await reports.resolveReports(a.id, 'dismissed', 'nada demais', new Date(T0.getTime() + HOUR))).toBe(1);
    expect((await open()).map((r) => r.id)).toEqual([late.id]);
    expect(await reports.hasReported(a.id, me)).toBe(true);
  });

  it.skipIf(!enabled)('o modelo escondido fica no prédio, com a observação, e volta', async () => {
    const { buildings } = make();
    const b = building();
    await buildings.createBuilding(b);
    await buildings.setModelHidden(b.id, T0, 'marca de terceiros');
    expect(await buildings.getBuilding(b.id)).toMatchObject({ modelHiddenAt: T0, modelHiddenNote: 'marca de terceiros', status: 'approved' });
    expect((await buildings.hiddenModels(10_000)).some((x) => x.id === b.id)).toBe(true);
    await buildings.setModelHidden(b.id, null, null);
    expect((await buildings.hiddenModels(10_000)).some((x) => x.id === b.id)).toBe(false);
  });
});

describe('denúncias pela API', () => {
  let world: Awaited<ReturnType<typeof buildApp>>;
  let buildings: MemoryBuildingStore;
  let clock: Date;
  const owner = randomUUID();
  const good = building({ city: 'teste', lotId: 4, ownerAccountId: owner });
  const project = building({ city: 'teste', lotId: 5, jobId: 'projeto:5', ownerAccountId: owner });
  const waiting = building({ city: 'teste', lotId: 6, status: 'pending_review', ownerAccountId: owner });

  beforeEach(async () => {
    clock = T0;
    const lots = new MemoryWorldStore();
    await lots.importCity(testCity('teste'), testLots());
    buildings = new MemoryBuildingStore();
    for (const b of [good, project, waiting]) await buildings.createBuilding(b);
    world = await buildApp(loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL }), lots, () => clock, null, null, null, null, {
      store: buildings, builder: null, models: { fetchModel: async () => GLB }, payments: null, reports: new MemoryReportStore(),
    });
  });

  const token = (account: string) =>
    new SignJWT({}).setProtectedHeader({ alg: 'HS256' }).setSubject(account).setIssuer('scc-gateway').setAudience('scc-api').setExpirationTime('1h').sign(new TextEncoder().encode(SECRET));
  const send = async (account: string, id: string, payload: object = { reason: 'offensive' }) =>
    world.inject({ method: 'POST', url: `/v1/world/buildings/${id}/report`, headers: { authorization: `Bearer ${await token(account)}` }, payload });
  const state = async (account: string, id: string) =>
    (await world.inject({ method: 'GET', url: `/v1/world/buildings/${id}/report`, headers: { authorization: `Bearer ${await token(account)}` } })).json().state;
  const staff = { 'x-service-token': INTERNAL };
  const queue = async () => (await world.inject({ method: 'GET', url: '/internal/v1/reports', headers: staff })).json();
  const decide = (id: string, payload: object) => world.inject({ method: 'POST', url: `/internal/v1/buildings/${id}/moderation`, headers: staff, payload });

  it('denuncia uma vez o prédio com alvará de outra pessoa', async () => {
    const me = randomUUID();
    expect(await state(me, good.id)).toBe('can_report');
    expect((await send(me, good.id, { reason: 'trademark', details: '  logotipo na fachada  ' })).statusCode).toBe(201);
    expect(await state(me, good.id)).toBe('already_reported');
    expect((await send(me, good.id)).json().error.code).toBe('already_reported');

    expect(await state(owner, good.id)).toBe('own_building');
    expect((await send(owner, good.id)).json().error.code).toBe('own_building');
    expect(await state(me, project.id)).toBe('nothing_to_report');
    expect((await send(me, project.id)).json().error.code).toBe('nothing_to_report');
    for (const id of [waiting.id, randomUUID()]) expect((await send(me, id)).statusCode).toBe(404);
    expect((await send(me, good.id, { reason: 'feio' })).statusCode).toBe(400);
    expect((await send(me, good.id, { reason: 'other', details: 'x'.repeat(301) })).statusCode).toBe(400);
    expect((await world.inject({ method: 'POST', url: `/v1/world/buildings/${good.id}/report`, payload: { reason: 'other' } })).statusCode).toBe(401);
  });

  it('a fila junta por prédio, sem dizer quem denunciou; arquivar mantém as que chegaram depois', async () => {
    const [a, b] = [randomUUID(), randomUUID()];
    await send(a, good.id, { reason: 'trademark', details: ' logotipo ' });
    const seen = await queue();
    expect(seen.queue).toHaveLength(1);
    expect(seen.queue[0].building).toMatchObject({ id: good.id, lot_id: 4, lot_code: lotCode('teste', 4), has_model: true });
    expect(seen.queue[0].reports).toMatchObject([{ reason: 'trademark', details: 'logotipo' }]);
    expect(JSON.stringify(seen)).not.toContain(a);

    clock = new Date(T0.getTime() + HOUR);
    await send(b, good.id);
    expect((await decide(good.id, { action: 'dismiss', seen_until: seen.at })).json().resolved).toBe(1);
    expect((await queue()).queue[0].reports).toHaveLength(1);
    expect((await decide(good.id, { action: 'dismiss' })).json().resolved).toBe(1);
    expect((await queue()).queue).toEqual([]);
    expect((await decide(good.id, { action: 'dismiss' })).json().error.code).toBe('no_open_reports');
    expect(await state(a, good.id)).toBe('already_reported');
  });

  it('esconder tira o modelo da lista e da rota, avisa o dono e dá para voltar', async () => {
    const me = randomUUID();
    await send(me, good.id);
    const model = () => world.inject({ method: 'GET', url: `/v1/world/buildings/${good.id}/model` });
    const district = testLots().find((l) => l.id === 4)!.district;
    const listed = async () =>
      (await world.inject({ method: 'GET', url: `/v1/world/cities/teste/districts/${district}/properties` })).json().buildings.find((b: { id: string }) => b.id === good.id);
    expect((await model()).statusCode).toBe(200);

    const r = await decide(good.id, { action: 'hide_model', note: 'marca de terceiros' });
    expect(r.json()).toMatchObject({ resolved: 1, building: { has_model: false, model_hidden_at: T0.toISOString() } });
    expect((await model()).statusCode).toBe(404);
    // O prédio continua na cidade, só sem o desenho.
    expect(await listed()).toMatchObject({ floors: 3, height_m: 9.6, model_sha256: null });
    expect(await state(randomUUID(), good.id)).toBe('nothing_to_report');
    const mine = (await world.inject({ method: 'GET', url: '/v1/world/me/buildings', headers: { authorization: `Bearer ${await token(owner)}` } })).json().buildings;
    expect(mine.find((b: { id: string }) => b.id === good.id)).toMatchObject({ status: 'approved', model_hidden_note: 'marca de terceiros' });
    expect((await queue()).hidden).toMatchObject([{ id: good.id }]);

    expect((await decide(good.id, { action: 'restore_model' })).statusCode).toBe(200);
    expect((await model()).statusCode).toBe(200);
    expect((await decide(good.id, { action: 'restore_model' })).json().error.code).toBe('model_not_hidden');
    expect((await decide(project.id, { action: 'hide_model' })).json().error.code).toBe('nothing_to_hide');
  });

  it('a fila e a decisão exigem a chave interna; a tela não existe em produção', async () => {
    const me = { authorization: `Bearer ${await token(randomUUID())}` };
    expect((await world.inject({ method: 'GET', url: '/internal/v1/reports', headers: me })).statusCode).toBe(403);
    expect((await world.inject({ method: 'POST', url: `/internal/v1/buildings/${good.id}/moderation`, headers: me, payload: { action: 'hide_model' } })).statusCode).toBe(403);
    const page = await world.inject({ method: 'GET', url: '/moderacao' });
    expect(page.statusCode).toBe(200);
    const script = /<script>([\s\S]*)<\/script>/.exec(page.body)![1]!;
    expect(page.headers['content-security-policy']).toContain(createHash('sha256').update(script).digest('base64'));
    const prod = await buildApp(loadConfig({ NODE_ENV: 'production', JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL }), new MemoryWorldStore());
    expect((await prod.inject({ method: 'GET', url: '/moderacao' })).statusCode).toBe(404);
  });
});
