import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';

import { AppError } from '@scc/shared';
import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import {
  VACATION_HOUSES,
  VACATION_MODELS,
  type VacationHouse,
  type VacationLease,
  type VacationPayments,
  type VacationStore,
  buyVacationHouse,
  leaseVacationHouse,
  referenceRent,
  setVacationRent,
  settleVacation,
  vacationLeaseSplit,
  vacationPrice,
  vacationSpecs,
} from '../src/domain/vacation.js';
import { PostgresVacationStore } from '../src/infra/db/postgres-vacation-store.js';
import { LedgerVacationPayments } from '../src/infra/ledger-vacation-payments.js';
import { MemoryPropertyStore } from '../src/infra/memory-property-store.js';
import { MemoryVacationStore } from '../src/infra/memory-vacation-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, testLots } from './fixtures.js';

/** Bairro de férias (E2.5): compra, aluguel por dia, moradia e o que o dono recebe. */
const T0 = new Date('2026-12-25T12:00:00Z');
const at = (days: number) => new Date(T0.getTime() + days * 24 * 3_600_000);
const city = 'pittsburg';

/** Ledger de mentira: `broke` recusa por saldo; `down` não responde. */
class FakePayments implements VacationPayments {
  bought: VacationHouse[] = [];
  leased: VacationLease[] = [];
  broke = new Set<string>();
  down = false;
  private check(account: string) {
    if (this.down) throw new AppError('ledger_unavailable', 'fora', 502);
    if (this.broke.has(account)) throw new AppError('insufficient_thaler', 'sem saldo', 409);
  }
  async chargePurchase(h: VacationHouse) {
    this.check(h.ownerAccountId);
    if (!this.bought.some((x) => x.id === h.id)) this.bought.push(h);
  }
  async chargeLease(l: VacationLease) {
    this.check(l.tenantAccountId);
    if (!this.leased.some((x) => x.id === l.id)) this.leased.push(l);
  }
}

describe('catálogo do bairro de férias', () => {
  it('tem 20 casas, só com modelos que existem, e o valor é estrutura mais móveis', () => {
    const specs = vacationSpecs(city);
    expect(specs).toHaveLength(20);
    expect(specs.map((s) => s.number)).toEqual(Array.from({ length: 20 }, (_, i) => i + 1));
    expect(specs.map((s) => s.model.code)).toEqual(VACATION_HOUSES[city]!.models);
    expect(VACATION_MODELS.map((m) => [m.code, vacationPrice(m), referenceRent(m)])).toEqual([
      ['casarao', 35_768_00, 107_00],
      ['sobrado', 14_978_00, 45_00],
      ['mansardas', 14_520_00, 44_00],
      ['tijolinho', 13_706_00, 41_00],
      ['azul', 13_428_00, 40_00],
    ]);
    expect(vacationSpecs('constructor')).toEqual([]);
  });
});

const rules = (name: string, make: () => VacationStore, place: () => string) =>
  describe(name, () => {
    let store: VacationStore;
    let pay: FakePayments;
    let me: string;

    beforeEach(() => {
      store = make();
      pay = new FakePayments();
      me = randomUUID();
      VACATION_HOUSES_TEST(place());
    });
    const lease = (number: number, accountId: string, days: number, when = T0, avatarId = accountId, max?: number) =>
      leaseVacationHouse(store, pay, { city: place(), number, accountId, avatarId, days, ...(max === undefined ? {} : { maxCentsPerDay: max }) }, when);
    const buy = (number: number, accountId = me) => buyVacationHouse(store, pay, { city: place(), number, accountId }, T0);

    it('compra: paga o valor, uma vez só, até 3 por conta; já entra no aluguel pela referência', async () => {
      const h = await buy(2);
      expect(h).toMatchObject({ status: 'owned', priceCents: 13_428_00, centsPerDay: 40_00 });
      expect(pay.bought).toHaveLength(1);
      await expect(buy(2, randomUUID())).rejects.toMatchObject({ code: 'house_taken' });
      await expect(buy(99)).rejects.toMatchObject({ code: 'not_found' });
      await buy(4);
      await buy(6);
      await expect(buy(8)).rejects.toMatchObject({ code: 'vacation_limit' });
      expect(await store.getHouse(place(), 8)).toBeNull();
      expect(await store.housesOf(me)).toHaveLength(3);
    });

    it('sem saldo, a casa volta para a Prefeitura; ledger fora, fica pendente e o job termina', async () => {
      pay.broke.add(me);
      await expect(buy(1)).rejects.toMatchObject({ code: 'insufficient_thaler' });
      expect(await store.getHouse(place(), 1)).toBeNull();
      pay.broke.clear();
      pay.down = true;
      await expect(buy(1)).rejects.toMatchObject({ code: 'ledger_unavailable' });
      expect(await store.housesOf(me)).toEqual([]);
      await expect(buy(1, randomUUID())).rejects.toMatchObject({ code: 'house_taken' });
      await expect(lease(1, randomUUID(), 2)).rejects.toMatchObject({ code: 'house_taken' });
      const tenant = randomUUID();
      await expect(lease(3, tenant, 2)).rejects.toMatchObject({ code: 'ledger_unavailable' });
      expect(await store.activeLeasesOf(tenant, T0)).toEqual([]);
      pay.down = false;
      const later = new Date(T0.getTime() + 60_000);
      expect(await settleVacation(store, pay, later)).toBeGreaterThanOrEqual(2);
      expect(await store.housesOf(me)).toHaveLength(1);
      expect(await store.activeLeasesOf(tenant, later)).toHaveLength(1);
    });

    it('aluguel: o dono escolhe o preço; 90% dele; um avatar por vez, que pode estender até 30 dias', async () => {
      await buy(5);
      const rent = (accountId: string, centsPerDay: number | null) => setVacationRent(store, { city: place(), number: 5, accountId, centsPerDay });
      await expect(rent(randomUUID(), 50_00)).rejects.toMatchObject({ code: 'not_owner' });
      await expect(rent(me, 501_00)).rejects.toMatchObject({ code: 'invalid_rent' });
      await rent(me, null);
      const tenant = randomUUID();
      await expect(lease(5, tenant, 2)).rejects.toMatchObject({ code: 'house_not_for_rent' });
      await rent(me, 60_00);
      await expect(lease(5, me, 2)).rejects.toMatchObject({ code: 'own_house' });
      await expect(lease(5, tenant, 31)).rejects.toMatchObject({ code: 'invalid_lease' });
      await expect(lease(5, tenant, 2, T0, tenant, 40_00)).rejects.toMatchObject({ code: 'rent_changed' });
      const l = await lease(5, tenant, 3, T0, tenant, 60_00);
      expect(l).toMatchObject({ status: 'paid', ownerAccountId: me, endsAt: at(3) });
      expect(vacationLeaseSplit(l)).toEqual({ owner: 162_00, fee: 18_00 });
      await expect(lease(5, randomUUID(), 1, at(1))).rejects.toMatchObject({ code: 'house_rented' });
      expect(await lease(5, tenant, 2, at(1))).toMatchObject({ startsAt: at(3), endsAt: at(5) });
      await expect(lease(5, tenant, 30, at(1))).rejects.toMatchObject({ code: 'lease_prepaid' });
      expect(await store.incomeOf(me)).toEqual([{ city: place(), number: 5, grossCents: 300_00, ownerCents: 270_00, days: 5 }]);
      expect(await lease(5, randomUUID(), 1, at(6))).toMatchObject({ status: 'paid' });
    });

    it('a casa da Prefeitura aluga pela referência; quem compra depois respeita o aluguel em curso', async () => {
      const tenant = randomUUID();
      const l = await lease(1, tenant, 4);
      expect(l).toMatchObject({ ownerAccountId: null, centsPerDay: 45_00 });
      expect(vacationLeaseSplit(l)).toEqual({ owner: 0, fee: 180_00 });
      await buy(1);
      await expect(lease(1, randomUUID(), 1, at(1))).rejects.toMatchObject({ code: 'house_rented' });
      expect(await store.incomeOf(me)).toEqual([]);
      expect(await store.leasesIn(place(), at(1))).toHaveLength(1);
    });
  });

/** Uma cidade de teste com as mesmas casas (no Postgres, cada rodada usa a sua). */
function VACATION_HOUSES_TEST(code: string) {
  (VACATION_HOUSES as Record<string, unknown>)[code] ??= VACATION_HOUSES[city];
}

it('a ordem das casas é a mesma da rua do jogo (BairroFerias.cs)', () => {
  const cs = readFileSync(new URL('../../../client-unity/SmartChainCity/Assets/Scripts/Cidade/BairroFerias.cs', import.meta.url), 'utf8');
  const list = /string\[\] Modelos =\s*\{([^}]*)\}/.exec(cs)![1]!;
  expect([...list.matchAll(/"(\w+)"/g)].map((m) => m[1])).toEqual([...VACATION_HOUSES.pittsburg!.models]);
});

rules('regras em memória', () => new MemoryVacationStore(), () => city);

const url = process.env.TEST_DATABASE_URL;
if (url) {
  const pool = new Pool({ connectionString: url });
  let code = '';
  rules(
    'regras no Postgres',
    () => {
      code = `t-${randomUUID().slice(0, 8)}`;
      return new PostgresVacationStore(pool);
    },
    () => code,
  );
  describe('corrida no Postgres', () => {
    afterAll(() => pool.end());
    it('duas compras da mesma casa e dois aluguéis ao mesmo tempo: só um passa; o limite vale em paralelo', async () => {
      const place = `t-${randomUUID().slice(0, 8)}`;
      VACATION_HOUSES_TEST(place);
      const store = new PostgresVacationStore(pool);
      const pay = new FakePayments();
      const ok = (r: PromiseSettledResult<unknown>[]) => r.filter((x) => x.status === 'fulfilled').length;
      const buy = (number: number, accountId: string) => buyVacationHouse(store, pay, { city: place, number, accountId }, T0);
      const rent = (accountId: string) => leaseVacationHouse(store, pay, { city: place, number: 9, accountId, avatarId: accountId, days: 1 }, T0);
      expect(ok(await Promise.allSettled([buy(1, randomUUID()), buy(1, randomUUID())]))).toBe(1);
      expect(ok(await Promise.allSettled([rent(randomUUID()), rent(randomUUID())]))).toBe(1);
      const greedy = randomUUID();
      expect(ok(await Promise.allSettled([2, 3, 4, 5, 6].map((n) => buy(n, greedy))))).toBe(3);
    });
  });
}

describe('cobrança no ledger', () => {
  it('compra vai para a queima; aluguel, 90% ao dono; na casa da Prefeitura, tudo para a queima; a soma dá zero', async () => {
    const calls: { key: string; body: { kind: string; ref_id: string; legs: { owner_type: string; owner_id: string; amount: string }[] } }[] = [];
    const pay = new LedgerVacationPayments('http://eco', 'chave', async (_u, init) => {
      const h = init!.headers as Record<string, string>;
      calls.push({ key: h['idempotency-key']!, body: JSON.parse(String(init!.body)) });
      return new Response('{}', { status: 201 });
    });
    const base = { id: 'x', city, number: 7, createdAt: T0 };
    const l = { ...base, tenantAccountId: 'inq', avatarId: 'av', centsPerDay: 41_00, days: 3, startsAt: T0, endsAt: at(3), status: 'pending' as const };
    await pay.chargePurchase({ ...base, ownerAccountId: 'dono', priceCents: 14_520_00, status: 'pending', centsPerDay: null });
    await pay.chargeLease({ ...l, ownerAccountId: 'dono' });
    await pay.chargeLease({ ...l, ownerAccountId: null });
    expect(calls.map((c) => c.key)).toEqual(['vacation-house:x', 'vacation-lease:x', 'vacation-lease:x']);
    for (const c of calls) {
      expect(c.body.ref_id).toBe('ferias:pittsburg:7');
      expect(c.body.legs.reduce((s, g) => s + Number(g.amount), 0)).toBe(0);
    }
    expect(calls[1]!.body.legs.map((g) => [g.owner_type, g.amount])).toEqual([['player', '-12300'], ['player', '11070'], ['burn', '1230']]);
    expect(calls[2]!.body.legs.map((g) => [g.owner_type, g.amount])).toEqual([['player', '-12300'], ['burn', '12300']]);
  });
});

// ---------------------------------------------------------------- rotas

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const WORLD_TOKEN = 'chave-interna-do-world-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)

describe('rotas do bairro de férias', () => {
  let world: Awaited<ReturnType<typeof buildApp>>;
  let clock: Date;

  beforeEach(async () => {
    const store = new MemoryWorldStore();
    await store.importCity(testCity('teste'), testLots());
    clock = T0;
    world = await buildApp(loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: WORLD_TOKEN }), store, () => clock, null, null, {
      store: new MemoryPropertyStore(),
      payments: null,
      vacation: { store: new MemoryVacationStore(), payments: new FakePayments() },
    });
  });

  const call = async (method: 'GET' | 'POST' | 'PUT', path: string, accountId: string | null, payload?: object) =>
    world.inject({
      method,
      url: `/v1/world${path}`,
      ...(payload ? { payload } : {}),
      headers: accountId
        ? {
            authorization: `Bearer ${await new SignJWT({}).setProtectedHeader({ alg: 'HS256' }).setSubject(accountId).setIssuer('scc-gateway').setAudience('scc-api').setExpirationTime('1h').sign(new TextEncoder().encode(SECRET))}`,
          }
        : {},
    });
  const homes = async (accountId: string) =>
    (await world.inject({ method: 'GET', url: `/internal/v1/accounts/${accountId}/homes`, headers: { 'x-service-token': WORLD_TOKEN } })).json().homes;

  it('mostra os cards, compra, muda o preço, aluga; a moradia muda de mão e o dono vê o que rendeu', async () => {
    const owner = randomUUID(), tenant = randomUUID(), avatar = randomUUID(), base = '/cities/pittsburg/vacation';
    const cards = (await call('GET', base, null)).json();
    expect(cards.houses).toHaveLength(20);
    expect(cards.houses[1]).toEqual({
      number: 2, model: 'azul', label: 'Casa Azul, nº 2', price_cents: 13_428_00, for_sale: true, city_owned: true, mine: false,
      rent_cents_per_day: 40_00, for_rent: true, rented_until: null, rented_by_me: false,
    });
    expect((await call('GET', '/cities/teste/vacation', null)).json()).toMatchObject({ name: null, houses: [] });
    expect((await call('POST', `${base}/2/buy`, null)).statusCode).toBe(401);

    const bought = await call('POST', `${base}/2/buy`, owner);
    expect(bought.statusCode).toBe(201);
    expect(bought.json().house).toMatchObject({ mine: true, for_sale: false, for_rent: false, rent_cents_per_day: 40_00 });
    expect(await homes(owner)).toEqual([expect.objectContaining({ id: 'ferias:pittsburg:2', regular: true, regular_until: null })]);
    expect((await call('PUT', `${base}/2/rent`, tenant, { cents_per_day: 1_00 })).statusCode).toBe(403);
    expect((await call('PUT', `${base}/2/rent`, owner, { cents_per_day: 70_00 })).json().house.rent_cents_per_day).toBe(70_00);

    const lease = await call('POST', `${base}/2/lease`, tenant, { avatar_id: avatar, days: 2, max_cents_per_day: 70_00 });
    expect(lease.statusCode).toBe(201);
    expect(lease.json()).toMatchObject({ lease: { amount_cents: 140_00, ends_at: at(2).toISOString() }, house: { rented_by_me: true, avatar_id: avatar } });
    expect(await homes(owner)).toEqual([]);
    expect(await homes(tenant)).toEqual([expect.objectContaining({ id: 'ferias:pittsburg:2', avatar_id: avatar, lease: true, regular_until: at(2).toISOString() })]);
    const seen = (await call('GET', base, randomUUID())).json().houses[1];
    expect(seen).toMatchObject({ for_rent: false, rented_by_me: false, rented_until: at(2).toISOString() });
    // O avatar e as contas dos outros não aparecem.
    expect(JSON.stringify(seen)).not.toContain(avatar);
    expect((await call('GET', '/me/vacation', owner)).json()).toMatchObject({ earned_cents: 126_00, houses: [{ number: 2, earned_cents: 126_00, rented_days: 2 }] });

    clock = at(3);
    expect(await homes(tenant)).toEqual([]);
    expect(await homes(owner)).toHaveLength(1);
  });
});
