import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { buildApp as buildEconomy } from '@scc/economy/src/app.js';
import { loadConfig as economyConfig } from '@scc/economy/src/config.js';
import { MemoryLedgerStore } from '@scc/economy/src/infra/memory-store.js';
import { SignJWT } from 'jose';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import { REFORM_FEE_CENTS, settleProjects } from '../src/domain/lot-projects.js';
import type { Polygon } from '../src/domain/lots.js';
import { type ModularHouse, afterSettledHouse, dropOrphanHouses, measureHouse, parseHouse, streetSide } from '../src/domain/modular-house.js';
import { settleProperties } from '../src/domain/properties.js';
import { LedgerProjectPayments } from '../src/infra/ledger-project-payments.js';
import { MemoryProjectStore } from '../src/infra/memory-project-store.js';
import { MemoryPropertyStore } from '../src/infra/memory-property-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity } from './fixtures.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const LEDGER_TOKEN = 'chave-interna-do-economy-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const T0 = new Date('2026-12-25T12:00:00Z');
const lotAt = (x: number, w = 24, d = 30): Polygon => [[x, 0], [x + w, 0], [x + w, d], [x, d]];
const zone = { setbackM: 4, maxHeightM: 15, far: 1.4 };

/** Um quarto só, de 3 × 3 m, no meio do lote 1 (24 × 30 m), com a frente para o +z. */
const casa = (over: Partial<ModularHouse> = {}, mais: ModularHouse['pecas'] = []): ModularHouse => ({
  formato: 'scc.casa/v1',
  nome: 'Teste',
  cores: { parede: 'tabua_branca', telha: 'cinza', moldura: 'branca', porta: 'vermelha' },
  planta: { x: 12, z: 15, rotacao: 0 },
  pecas: [
    { p: 'piso', x: 1.5, z: 1.5, a: 0, g: 0 },
    { p: 'parede_porta', x: 1.5, z: 3, a: 0, g: 0 },
    { p: 'cama_solteiro', x: 1, z: 1, a: 0, g: 0 },
    ...mais,
  ],
  ...over,
});
const VALOR = (126 + 125 + 140) * 100;
const ok = (h: ModularHouse) => Object.fromEntries(measureHouse(h, { polygon: lotAt(0), areaM2: 720 }, zone).checks.map((c) => [c.code, c.ok]));

describe('a conta da casa modular', () => {
  it('soma as peças por grupo e mede a casa', () => {
    const q = measureHouse(parseHouse(casa()), { polygon: lotAt(0), areaM2: 720 }, zone);
    expect(q).toMatchObject({ valid: true, totalCents: VALOR, structureCents: 251_00, furnitureCents: 140_00, areaM2: 9, heightM: 3 });
  });

  it('recusa o que não é do kit', () => {
    expect(() => parseHouse(casa({}, [{ p: 'castelo', x: 0, z: 0, a: 0, g: 0 }]))).toThrow(AppError);
    expect(() => parseHouse(casa({}, [{ p: 'constructor', x: 0, z: 0, a: 0, g: 0 }]))).toThrow(AppError);
    // Só a cerca sai da grade: uma parede com rumo próprio não existe no editor.
    expect(() => parseHouse(casa({}, [{ p: 'parede', x: 0, z: 0, a: 0, g: 0, r: 12, l: 2 }]))).toThrow(AppError);
    expect(() => parseHouse({ ...casa(), preco: 1 })).toThrow(AppError);
  });

  it('a casa respeita o recuo; o jardim e a cerca da divisa, não', () => {
    // A frente do lote é z = 30: a casa pode ir até z = 26 (recuo de 4 m).
    expect(ok(casa({ planta: { x: 12, z: 23, rotacao: 0 } }))).toMatchObject({ setback: true, fits_lot: true });
    expect(ok(casa({ planta: { x: 12, z: 24, rotacao: 0 } }))).toMatchObject({ setback: false, fits_lot: true });
    expect(ok(casa({ planta: { x: 12, z: 28, rotacao: 0 } }))).toMatchObject({ fits_lot: false });
    expect(ok(casa({}, [{ p: 'arbusto', x: 11, z: 14, a: 0, g: 0 }]))).toMatchObject({ setback: true, fits_lot: true });
    expect(ok(casa({}, [{ p: 'cerca', x: 12, z: 0, a: 0, g: 0, r: 90, l: 3 }]))).toMatchObject({ fits_lot: true });
    expect(ok(casa({}, [{ p: 'cerca', x: 14, z: 0, a: 0, g: 0, r: 90, l: 3 }]))).toMatchObject({ fits_lot: false });
  });

  it('exige piso e porta para fora, e confere a altura e o coeficiente', () => {
    expect(ok(casa({ pecas: [{ p: 'piso', x: 1.5, z: 1.5, a: 0, g: 0 }] }))).toMatchObject({ house: false });
    expect(ok(casa({}, [{ p: 'telhado_grande', x: 1.5, z: 0, a: 4, g: 0 }]))).toMatchObject({ height: false });
    const pisos = [1, 2, 3, 4].map((a) => ({ p: 'piso', x: 1.5, z: 1.5, a, g: 0 }));
    expect(measureHouse(casa({}, pisos), { polygon: lotAt(0), areaM2: 20 }, zone).checks.find((c) => c.code === 'far')).toMatchObject({ ok: false, gfa_m2: 45, max_m2: 28 });
  });

  it('a rua é o lado sem vizinho', () => {
    const lote = (id: number, polygon: Polygon) => ({ id, polygon });
    const eu = lote(1, lotAt(24));
    const vizinhos = [eu, lote(0, lotAt(0)), lote(2, lotAt(48)), lote(3, lotAt(24).map(([x, z]) => [x, z - 30]) as Polygon)];
    expect(streetSide(eu, vizinhos)!.map(Math.round)).toEqual([0, 1]);
    expect(streetSide(eu, [...vizinhos, lote(4, lotAt(24).map(([x, z]) => [x, z + 30]) as Polygon)])).toBeNull();
  });

  it('as casas prontas do editor passam no lote, com o mesmo valor nos dois lados', async () => {
    // Os módulos do editor não têm tipos: o caminho em variável deixa o TypeScript de fora.
    const editor = new URL('../../../tools/scc-builder/src/casa/', import.meta.url).href;
    const { MODELOS } = await import(`${editor}modelos.js`);
    const { copiarCasa, escreverCasa, resumo } = await import(`${editor}casa.js`);
    const l = await import(`${editor}lote.js`);
    // Um lote torto, longe da origem, como os da cidade.
    const polygon: Polygon = [[1000, 500], [1031, 512], [1016, 549], [985, 537]];
    const regras = { frente: 4, lado: 1.5 };
    for (const m of MODELOS) {
      const casaDele = copiarCasa(m.casa);
      const ls = l.lados(polygon);
      const frente = l.ladoDaRua(ls, [0.36, 0.93]);
      casaDele.planta = { lote: 7, ...l.plantaDe(ls, frente, regras) };
      const daqui = l.lotePara(casaDele.planta, ls);
      l.acomodar(casaDele, daqui, regras);
      l.cercar(casaDele, daqui, 'cerca', frente);
      expect(l.conferir(casaDele, daqui, regras), m.id).toEqual({ fora: [], recuo: [] });
      const q = measureHouse(parseHouse(JSON.parse(JSON.stringify(escreverCasa(casaDele)))), { polygon, areaM2: 1318 }, zone);
      expect(q.checks.filter((c) => !c.ok), m.id).toEqual([]);
      expect(q.totalCents, m.id).toBe(resumo(casaDele).total * 100);
    }
  });
});

describe('compra da casa modular (world + economy)', () => {
  const me = randomUUID();
  let economy: Awaited<ReturnType<typeof buildEconomy>>;
  let world: Awaited<ReturnType<typeof buildApp>>;
  let properties: MemoryPropertyStore;
  let projects: MemoryProjectStore;
  let payments: LedgerProjectPayments;
  let down = false;

  beforeEach(async () => {
    down = false;
    economy = await buildEconomy(economyConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: LEDGER_TOKEN }), new MemoryLedgerStore());
    const url = await economy.listen({ port: 0, host: '127.0.0.1' });
    // Os lotes 1 e 2 são do jogador; o 3 é de outra conta.
    const lots = new (class extends MemoryWorldStore {
      override async getLot(code: string, id: number) {
        const l = await super.getLot(code, id);
        return l ? { ...l, status: 'sold' as const, ownerAccountId: id === 3 ? randomUUID() : me } : l;
      }
    })();
    await lots.importCity(
      testCity('teste'),
      [1, 2, 3].map((id) => ({ id, district: 0, zone: 'residential', areaM2: 720, status: 'vacant' as const, polygon: lotAt((id - 1) * 24) })),
    );
    properties = new MemoryPropertyStore();
    projects = new MemoryProjectStore();
    payments = new LedgerProjectPayments(url, LEDGER_TOKEN, (...a: Parameters<typeof fetch>) => (down ? Promise.reject(new Error('fora')) : fetch(...a)));
    world = await buildApp(
      loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }), lots, () => T0, null, null, { store: properties, payments: null },
      null, null, undefined, null, null, null, { store: projects, payments },
    );
  });
  afterEach(async () => {
    await economy.close();
  });

  const auth = async (accountId = me) => ({
    authorization: `Bearer ${await new SignJWT({}).setProtectedHeader({ alg: 'HS256' }).setSubject(accountId).setIssuer('scc-gateway').setAudience('scc-api').setExpirationTime('1h').sign(new TextEncoder().encode(SECRET))}`,
  });
  const credit = (cents: number) =>
    economy.inject({
      method: 'POST',
      url: '/internal/v1/ledger/transactions',
      headers: { 'x-service-token': LEDGER_TOKEN, 'idempotency-key': `credito-${randomUUID()}` },
      payload: { kind: 'test_credit', legs: [
        { owner_type: 'system', owner_id: 'bridge', currency: 'THALER', amount: `-${cents}` },
        { owner_type: 'player', owner_id: me, currency: 'THALER', amount: `${cents}` },
      ] },
    });
  const thaler = async () =>
    Number((await economy.inject({ method: 'GET', url: '/v1/economy/balances', headers: await auth() })).json().balances.find((b: { currency: string }) => b.currency === 'THALER')?.amount ?? 0);
  const post = async (lot: number, what: 'quote' | 'buy', payload: object) =>
    world.inject({ method: 'POST', url: `/v1/world/cities/teste/lots/${lot}/house/${what}`, headers: await auth(), payload });
  const get = async (url: string, logado = false) => world.inject({ method: 'GET', url: `/v1/world/cities/teste/${url}`, headers: logado ? await auth() : {} });

  it('orça sem cobrar, compra, aparece no bairro e vira moradia', async () => {
    await credit(1000_00);
    expect((await get('lots/1/house/site')).json()).toMatchObject({ lot: { mine: false }, can_build: false, house: null, rules: { front_m: expect.any(Number), side_m: 1.5 } });
    expect((await get('lots/1/house/site', true)).json()).toMatchObject({ can_build: true, reason: null, street: expect.any(Array) });

    expect((await post(1, 'quote', casa())).json()).toMatchObject({ valid: true, reform: false, total_cents: VALOR, charge_cents: VALOR, fee_cents: 0 });
    expect(await thaler()).toBe(1000_00);

    const r = await post(1, 'buy', casa());
    expect(r.statusCode).toBe(201);
    expect(r.json().house).toMatchObject({ lot_id: 1, version: 1, total_cents: VALOR });
    expect(await thaler()).toBe(1000_00 - VALOR);

    const [p] = (await get('districts/0/properties')).json().properties;
    expect(p).toMatchObject({ lot_id: 1, type: 'modular', label: 'Casa modular', phase: 'ready', project: null, house_version: 1 });
    expect((await get('lots/1/house')).json().house.data.pecas).toHaveLength(3);
    // O editor paramétrico e a galeria dele não veem a casa modular.
    expect((await get('lots/1/project')).statusCode).toBe(404);
    expect((await get('projects')).json().projects).toEqual([]);
    const [minha] = (await world.inject({ method: 'GET', url: '/v1/world/me/properties', headers: await auth() })).json().properties;
    expect(minha).toMatchObject({ type: 'modular', income_cents_per_day: 0, regularization_cost_cents: Math.ceil(VALOR * 0.02) });
  });

  it('a reforma cobra a diferença e a taxa', async () => {
    await credit(2000_00);
    await post(1, 'buy', casa());
    const maior = casa({}, [{ p: 'sofa', x: 0, z: -3, a: 0, g: 0 }]);
    expect((await post(1, 'quote', maior)).json()).toMatchObject({ reform: true, charge_cents: 200_00 + REFORM_FEE_CENTS });
    expect((await post(1, 'buy', maior)).json().house.version).toBe(2);
    expect(await thaler()).toBe(2000_00 - VALOR - 200_00 - REFORM_FEE_CENTS);
    expect((await get('lots/1/house/site', true)).json().house).toMatchObject({ version: 2, data: { nome: 'Teste' } });
  });

  it('não vende para lote dos outros, nem casa que não cabe, nem sem saldo', async () => {
    expect((await post(3, 'buy', casa())).json().error.code).toBe('not_lot_owner');
    expect((await post(1, 'buy', casa({ planta: { x: 12, z: 28, rotacao: 0 } }))).json().error.code).toBe('house_rejected');
    expect((await post(1, 'buy', casa({ planta: { lote: 2, x: 12, z: 15, rotacao: 0 } }))).json().error.code).toBe('house_invalid');
    expect((await post(1, 'buy', casa())).json().error.code).toBe('insufficient_thaler');
    // Sem saldo não fica nada no lote: dá para comprar depois.
    expect(await properties.propertyOnLot('teste', 1)).toBeNull();
    await credit(1000_00);
    expect((await post(1, 'buy', casa())).statusCode).toBe(201);
  });

  it('não entra em lote com casa do catálogo', async () => {
    await properties.createProperty({
      id: randomUUID(), city: 'teste', lotId: 2, ownerAccountId: me, type: 't1', level: 1, status: 'active', priceCents: 4000_00,
      createdAt: T0, readyAt: T0, wearBase: 100, wearSince: T0, lastClaimAt: T0,
    });
    expect((await get('lots/2/house/site', true)).json()).toMatchObject({ can_build: false, reason: 'lot_has_property' });
    expect((await post(2, 'buy', casa({ planta: { x: 36, z: 15, rotacao: 0 } }))).json().error.code).toBe('lot_has_property');
  });

  it('com o ledger fora, a casa fica pendente e o job cobra uma vez só', async () => {
    await credit(1000_00);
    down = true;
    expect((await post(1, 'buy', casa())).json().error.code).toBe('ledger_unavailable');
    expect((await post(1, 'buy', casa())).json().error.code).toBe('work_in_progress');
    expect((await get('districts/0/properties')).json().properties).toEqual([]);
    down = false;
    const later = new Date(T0.getTime() + 10 * 60_000);
    // O job dos imóveis não toca na casa modular: a cobrança é a do projeto.
    const never = async () => { throw new Error('não devia cobrar'); };
    expect(await settleProperties(properties, { chargeBuild: never, payIncome: never, chargeWork: never }, later)).toBe(0);
    const run = () => settleProjects(projects, payments, later, (p) => afterSettledHouse(properties, p, true), (p) => afterSettledHouse(properties, p, false));
    expect(await run()).toBe(1);
    expect(await run()).toBe(0);
    expect(await dropOrphanHouses(properties, projects, later)).toBe(0);
    expect(await thaler()).toBe(1000_00 - VALOR);
    expect((await get('districts/0/properties')).json().properties).toHaveLength(1);
  });

  it('o job tira do lote a casa que ficou sem saldo e a que ficou sem obra', async () => {
    down = true;
    await post(1, 'buy', casa());
    down = false;
    const later = new Date(T0.getTime() + 10 * 60_000);
    await settleProjects(projects, payments, later, async () => {}, (p) => afterSettledHouse(properties, p, false));
    expect(await properties.propertyOnLot('teste', 1)).toBeNull();

    down = true;
    await post(2, 'buy', casa({ planta: { x: 36, z: 15, rotacao: 0 } }));
    const [obra] = await projects.stalePending(later, 10);
    await projects.dropPending(obra!.id);
    expect(await dropOrphanHouses(properties, projects, later)).toBe(1);
    expect(await properties.propertyOnLot('teste', 2)).toBeNull();
  });
});
