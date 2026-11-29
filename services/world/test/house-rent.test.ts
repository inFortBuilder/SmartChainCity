import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import {
  type HouseLease,
  type HouseRentPayments,
  type HouseRentStore,
  houseLeaseSplit,
  leaseHouse,
  offerHouse,
  settleHouseLeases,
} from '../src/domain/house-rent.js';
import { DAY_MS, type Property } from '../src/domain/properties.js';
import { PostgresHouseRentStore } from '../src/infra/db/postgres-house-rent-store.js';
import { PostgresPropertyStore } from '../src/infra/db/postgres-property-store.js';
import { MemoryGuestStore } from '../src/infra/memory-guest-store.js';
import { MemoryHouseRentStore } from '../src/infra/memory-house-rent-store.js';
import { MemoryPropertyStore } from '../src/infra/memory-property-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, testLots } from './fixtures.js';

/** Aluguel das casas do catálogo (E2.5): oferta, aluguel, moradia do inquilino e a visita como morador. */
const T0 = new Date('2026-11-20T12:00:00Z');
const at = (days: number) => new Date(T0.getTime() + days * DAY_MS);

/** Casa T1 pronta, regularizada e com água e energia por 30 dias a partir de T0. */
const house = (over: Partial<Property> = {}): Property => ({
  id: randomUUID(),
  city: 'teste',
  lotId: 4,
  ownerAccountId: randomUUID(),
  type: 't1',
  level: 1,
  status: 'active',
  priceCents: 4000_00,
  createdAt: at(-2),
  readyAt: at(-1),
  wearBase: 100,
  wearSince: at(-1),
  lastClaimAt: at(-1),
  regularizedAt: T0,
  waterFrom: T0,
  waterUntil: at(30),
  powerFrom: T0,
  powerUntil: at(30),
  ...over,
});

/** Ledger de mentira: guarda as cobranças; `broke` recusa por saldo. */
class FakePayments implements HouseRentPayments {
  charged: HouseLease[] = [];
  broke = new Set<string>();
  down = false;
  async chargeLease(l: HouseLease) {
    if (this.down) throw new AppError('ledger_unavailable', 'fora', 502);
    if (this.broke.has(l.tenantAccountId)) throw new AppError('insufficient_thaler', 'sem saldo', 409);
    if (!this.charged.some((c) => c.id === l.id)) this.charged.push(l);
  }
}

describe('regras do aluguel das casas', () => {
  let props: MemoryPropertyStore;
  let rents: MemoryHouseRentStore;
  let pay: FakePayments;
  let p: Property;
  const lotOwner = async () => p.ownerAccountId;

  beforeEach(async () => {
    props = new MemoryPropertyStore();
    rents = new MemoryHouseRentStore();
    pay = new FakePayments();
    p = house();
    await props.createProperty(p);
  });

  it('divide 90% ao dono e 10% de taxa', () => {
    expect(houseLeaseSplit(4500)).toEqual({ owner: 4050, fee: 450 });
  });

  it('só o dono oferece, só casa pronta e de 1 a 500 THALER por dia; null tira', async () => {
    await expect(offerHouse(props, rents, { propertyId: p.id, accountId: randomUUID(), centsPerDay: 20_00 }, T0)).rejects.toMatchObject({ code: 'not_owner' });
    await expect(offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 50 }, T0)).rejects.toMatchObject({ code: 'invalid_rent' });
    await expect(offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 501_00 }, T0)).rejects.toMatchObject({ code: 'invalid_rent' });
    const obra = house({ readyAt: at(1) });
    await props.createProperty({ ...obra, lotId: 5 });
    await expect(offerHouse(props, rents, { propertyId: obra.id, accountId: obra.ownerAccountId, centsPerDay: 20_00 }, T0)).rejects.toMatchObject({ code: 'not_rentable' });
    expect(await offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 20_00 }, T0)).toMatchObject({ centsPerDay: 20_00 });
    expect(await offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: null }, T0)).toBeNull();
    expect(await rents.getOffer(p.id)).toBeNull();
  });

  it('aluga de 1 a 30 dias, cobra e vale; um morador por vez; o mesmo avatar estende', async () => {
    await offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 20_00 }, T0);
    const tenant = randomUUID(), avatar = randomUUID();
    await expect(leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: avatar, days: 31 }, T0, lotOwner)).rejects.toMatchObject({ code: 'invalid_lease' });
    await expect(leaseHouse(props, rents, pay, { propertyId: p.id, accountId: p.ownerAccountId, avatarId: avatar, days: 2 }, T0, lotOwner)).rejects.toMatchObject({ code: 'own_house' });
    const l = await leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: avatar, days: 3 }, T0, lotOwner);
    expect(l).toMatchObject({ status: 'paid', centsPerDay: 20_00, days: 3, endsAt: at(3), ownerAccountId: p.ownerAccountId });
    expect(pay.charged).toHaveLength(1);
    // Outro avatar não entra enquanto vale.
    await expect(
      leaseHouse(props, rents, pay, { propertyId: p.id, accountId: randomUUID(), avatarId: randomUUID(), days: 1 }, at(1), lotOwner),
    ).rejects.toMatchObject({ code: 'house_rented' });
    // O mesmo avatar estende do fim do atual; mais de 30 dias pagos adiantado, não.
    const more = await leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: avatar, days: 2 }, at(1), lotOwner);
    expect(more).toMatchObject({ startsAt: at(3), endsAt: at(5) });
    await expect(leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: avatar, days: 30 }, at(1), lotOwner)).rejects.toMatchObject({ code: 'lease_prepaid' });
    expect((await rents.activeLeasesOf(tenant, at(4)))[0]).toMatchObject({ id: more.id });
    // Depois do fim, outro pode alugar.
    expect(await leaseHouse(props, rents, pay, { propertyId: p.id, accountId: randomUUID(), avatarId: randomUUID(), days: 1 }, at(6), lotOwner)).toMatchObject({ status: 'paid' });
  });

  it('casa sem água ou energia, ou com o lote de outro, não aluga; a oferta cai quando a casa muda de dono', async () => {
    await offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 20_00 }, T0);
    await expect(
      leaseHouse(props, rents, pay, { propertyId: p.id, accountId: randomUUID(), avatarId: randomUUID(), days: 1 }, at(31), lotOwner),
    ).rejects.toMatchObject({ code: 'house_not_regular' });
    await expect(
      leaseHouse(props, rents, pay, { propertyId: p.id, accountId: randomUUID(), avatarId: randomUUID(), days: 1 }, T0, async () => randomUUID()),
    ).rejects.toMatchObject({ code: 'house_not_regular' });
    await props.transferProperty(p.id, p.ownerAccountId, randomUUID());
    await expect(
      leaseHouse(props, rents, pay, { propertyId: p.id, accountId: randomUUID(), avatarId: randomUUID(), days: 1 }, T0, lotOwner),
    ).rejects.toMatchObject({ code: 'house_not_for_rent' });
  });

  it('sem saldo, o aluguel falha e a casa fica livre; ledger fora, fica pendente e o job termina', async () => {
    await offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 20_00 }, T0);
    const poor = randomUUID();
    pay.broke.add(poor);
    await expect(leaseHouse(props, rents, pay, { propertyId: p.id, accountId: poor, avatarId: randomUUID(), days: 1 }, T0, lotOwner)).rejects.toMatchObject({
      code: 'insufficient_thaler',
    });
    pay.down = true;
    const tenant = randomUUID();
    await expect(leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: randomUUID(), days: 1 }, T0, lotOwner)).rejects.toMatchObject({
      code: 'ledger_unavailable',
    });
    expect(await rents.activeLeasesOf(tenant, T0)).toEqual([]);
    pay.down = false;
    expect(await settleHouseLeases(rents, pay, new Date(T0.getTime() + 60_000))).toBe(1);
    expect(await rents.activeLeasesOf(tenant, new Date(T0.getTime() + 60_000))).toHaveLength(1);
  });
});

// ---------------------------------------------------------------- rotas

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const WORLD_TOKEN = 'chave-interna-do-world-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)

/** O lote 4 com dono, para a casa valer (o dono da casa também tem o lote). */
class OwnedLots extends MemoryWorldStore {
  owners = new Map<number, string>();
  override async getLot(code: string, id: number) {
    const l = await super.getLot(code, id);
    return l && this.owners.has(id) ? { ...l, status: 'sold' as const, ownerAccountId: this.owners.get(id)! } : l;
  }
}

describe('rotas do aluguel das casas', () => {
  let world: Awaited<ReturnType<typeof buildApp>>;
  let p: Property;
  let clock: Date;

  beforeEach(async () => {
    const store = new OwnedLots();
    await store.importCity(testCity('teste'), testLots());
    const props = new MemoryPropertyStore();
    p = house();
    await props.createProperty(p);
    store.owners.set(p.lotId, p.ownerAccountId);
    clock = T0;
    world = await buildApp(
      loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: WORLD_TOKEN }),
      store,
      () => clock,
      null,
      null,
      { store: props, payments: null, rent: { store: new MemoryHouseRentStore(), payments: new FakePayments() } },
      null,
      null,
      undefined,
      null,
      { store: new MemoryGuestStore(), owners: null },
    );
  });

  const auth = async (accountId: string) => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: 'HS256' })
      .setSubject(accountId)
      .setIssuer('scc-gateway')
      .setAudience('scc-api')
      .setExpirationTime('1h')
      .sign(new TextEncoder().encode(SECRET))}`,
  });
  const homes = (accountId: string) =>
    world.inject({ method: 'GET', url: `/internal/v1/accounts/${accountId}/homes`, headers: { 'x-service-token': WORLD_TOKEN } });

  it('oferece, lista, aluga; a casa vira moradia do inquilino e sai da do dono; o inquilino entra como morador', async () => {
    const owner = p.ownerAccountId, tenant = randomUUID(), avatar = randomUUID();
    const off = await world.inject({ method: 'PUT', url: `/v1/world/properties/${p.id}/rent`, headers: await auth(owner), payload: { cents_per_day: 20_00 } });
    expect(off.statusCode).toBe(200);
    expect(off.json().property.rent).toEqual({ rent_cents_per_day: 20_00, rented_until: null, rented_by_me: false });

    const list = (await world.inject({ method: 'GET', url: '/v1/world/cities/teste/houses/for-rent', headers: await auth(tenant) })).json().houses;
    expect(list).toEqual([expect.objectContaining({ property_id: p.id, label: 'Casa T1', rent_cents_per_day: 20_00, regular: true, mine: false })]);

    expect((await homes(owner)).json().homes).toEqual([expect.objectContaining({ id: p.id, regular: true })]);
    const lease = await world.inject({ method: 'POST', url: `/v1/world/properties/${p.id}/lease`, headers: await auth(tenant), payload: { avatar_id: avatar, days: 3 } });
    expect(lease.statusCode).toBe(201);
    expect(lease.json().lease).toMatchObject({ property_id: p.id, avatar_id: avatar, days: 3, amount_cents: 60_00, ends_at: at(3).toISOString() });

    // Moradia: do inquilino (só daquele avatar), não do dono.
    expect((await homes(tenant)).json().homes).toEqual([
      expect.objectContaining({ id: p.id, regular: true, regular_until: at(3).toISOString(), avatar_id: avatar, lease: true }),
    ]);
    expect((await homes(owner)).json().homes).toEqual([]);
    // Alugada: sai da lista para os outros, fica para quem aluga.
    expect((await world.inject({ method: 'GET', url: '/v1/world/cities/teste/houses/for-rent', headers: await auth(randomUUID()) })).json().houses).toEqual([]);
    expect((await world.inject({ method: 'GET', url: '/v1/world/me/houses/rented', headers: await auth(tenant) })).json().leases).toHaveLength(1);

    // Visita: o inquilino entra como morador; um estranho, não.
    const v = await world.inject({ method: 'GET', url: `/v1/world/cities/teste/lots/${p.lotId}/visit`, headers: await auth(tenant) });
    expect(v.json()).toMatchObject({ role: 'tenant', place: { interior: 'home' } });
    expect((await world.inject({ method: 'GET', url: `/v1/world/cities/teste/lots/${p.lotId}/visit`, headers: await auth(randomUUID()) })).statusCode).toBe(403);

    // Acabou o aluguel: a casa volta a ser do dono.
    clock = at(4);
    expect((await homes(tenant)).json().homes).toEqual([]);
    expect((await homes(owner)).json().homes).toEqual([expect.objectContaining({ id: p.id, regular: true })]);
  });

  it('a moradia do inquilino acaba quando a água ou a energia vencem antes do aluguel', async () => {
    const tenant = randomUUID();
    await world.inject({ method: 'PUT', url: `/v1/world/properties/${p.id}/rent`, headers: await auth(p.ownerAccountId), payload: { cents_per_day: 10_00 } });
    clock = at(28);
    await world.inject({ method: 'POST', url: `/v1/world/properties/${p.id}/lease`, headers: await auth(tenant), payload: { avatar_id: randomUUID(), days: 5 } });
    expect((await homes(tenant)).json().homes[0]).toMatchObject({ regular: true, regular_until: at(30).toISOString() });
    clock = at(31);
    expect((await homes(tenant)).json().homes[0]).toMatchObject({ regular: false, regular_until: null });
  });
});

// ---------------------------------------------------------------- Postgres

const url = process.env.TEST_DATABASE_URL;
describe.skipIf(!url)('aluguel das casas no Postgres', () => {
  const pool = new Pool({ connectionString: url });
  afterAll(async () => {
    await pool.end();
  });

  it('oferta, aluguel com trava, extensão e a moradia', async () => {
    const props = new PostgresPropertyStore(pool);
    const rents: HouseRentStore = new PostgresHouseRentStore(pool);
    const p = house({ lotId: Math.floor(Math.random() * 1e6) + 1000, city: `t-${randomUUID().slice(0, 8)}` });
    await props.createProperty(p);
    await offerHouse(props, rents, { propertyId: p.id, accountId: p.ownerAccountId, centsPerDay: 15_00 }, T0);
    expect((await rents.offersIn(p.city, 10))[0]).toMatchObject({ propertyId: p.id, centsPerDay: 15_00 });
    const pay = new FakePayments();
    const tenant = randomUUID(), avatar = randomUUID();
    const l = await leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: avatar, days: 2 }, T0, async () => p.ownerAccountId);
    await expect(
      leaseHouse(props, rents, pay, { propertyId: p.id, accountId: randomUUID(), avatarId: randomUUID(), days: 1 }, at(1), async () => p.ownerAccountId),
    ).rejects.toMatchObject({ code: 'house_rented' });
    const more = await leaseHouse(props, rents, pay, { propertyId: p.id, accountId: tenant, avatarId: avatar, days: 1 }, at(1), async () => p.ownerAccountId);
    expect(more.startsAt).toEqual(l.endsAt);
    expect((await rents.activeLeaseOf(p.id, at(1)))?.id).toBe(more.id);
    expect(await rents.activeLeasesOf(tenant, at(1))).toHaveLength(1);
    await rents.dropOffer(p.id);
    expect(await rents.getOffer(p.id)).toBeNull();
  });
});
