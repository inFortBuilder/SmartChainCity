import { randomUUID } from 'node:crypto';

import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import type { Building } from '../src/domain/buildings.js';
import { DAY_MS, type Property } from '../src/domain/properties.js';
import { type UnitLease, generateUnits } from '../src/domain/units.js';
import { type GuestStore, MAX_GUESTS } from '../src/domain/visits.js';
import { PostgresGuestStore } from '../src/infra/db/postgres-guest-store.js';
import { MemoryBuildingStore } from '../src/infra/memory-building-store.js';
import { MemoryGuestStore } from '../src/infra/memory-guest-store.js';
import { MemoryPropertyStore } from '../src/infra/memory-property-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { MemoryUnitStore } from '../src/infra/memory-unit-store.js';
import { testCity, testLots } from './fixtures.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const T0 = new Date('2026-11-21T12:00:00Z');
const at = (days: number) => new Date(T0.getTime() + days * DAY_MS);
const WALLET = '0x90f79bf6eb2c4f870365e785982e1f101e93b906';

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 3 }) : null;
afterAll(async () => {
  await pool?.end();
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

const house = (owner: string, lotId: number, over: Partial<Property> = {}): Property => ({
  id: randomUUID(),
  city: 'teste',
  lotId,
  ownerAccountId: owner,
  type: 't1',
  level: 1,
  status: 'active',
  priceCents: 4000_00,
  createdAt: at(-2),
  readyAt: at(-1),
  wearBase: 100,
  wearSince: at(-1),
  lastClaimAt: at(-1),
  ...over,
});

const office = (owner: string, lotId: number, over: Partial<Building> = {}): Building => ({
  id: randomUUID(),
  city: 'teste',
  lotId,
  ownerAccountId: owner,
  jobId: 'job_abc',
  modelId: 'mdl_1',
  modelVersion: 1,
  rotationDeg: 0,
  position: [85, 5],
  heightM: 80,
  footprintM2: 400,
  floors: 25,
  gfaM2: 8500,
  outorgaWei: 0n,
  checks: [],
  artifacts: {},
  modelSha256: 'a'.repeat(64),
  status: 'approved',
  reviewNote: null,
  createdAt: T0,
  reviewedAt: T0,
  ...over,
});

describe('visitas pelo street view (API)', () => {
  const owner = randomUUID();
  const friend = randomUUID();
  const stranger = randomUUID();
  let properties: MemoryPropertyStore;
  let buildings: MemoryBuildingStore;
  let units: MemoryUnitStore;
  let world: Awaited<ReturnType<typeof buildApp>>;
  let home: Property;

  beforeEach(async () => {
    const lots = new MemoryWorldStore();
    await lots.importCity(testCity('teste'), testLots());
    properties = new MemoryPropertyStore();
    buildings = new MemoryBuildingStore();
    units = new MemoryUnitStore();
    home = house(owner, 4);
    await properties.createProperty(home);
    world = await buildApp(
      loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }),
      lots,
      () => T0,
      null,
      null,
      { store: properties, payments: null },
      null,
      { store: buildings, builder: null, payments: null, units: { store: units, payments: null } },
      undefined,
      null,
      { store: new MemoryGuestStore(), owners: { ownerOf: async (w: string) => (w === WALLET ? friend : null) } },
    );
  });

  const visit = async (who: string, lot = 4) =>
    world.inject({ method: 'GET', url: `/v1/world/cities/teste/lots/${lot}/visit`, headers: await auth(who) });

  it('o dono entra; o convidado entra depois do convite pela carteira; outro não', async () => {
    expect((await visit(owner)).json()).toMatchObject({ role: 'owner', place: { kind: 'property', id: home.id, interior: 'home' } });
    expect((await visit(friend)).json().error.code).toBe('not_invited');

    const invite = await world.inject({
      method: 'POST',
      url: `/v1/world/places/property/${home.id}/guests`,
      headers: await auth(owner),
      payload: { wallet: WALLET.toUpperCase().replace('0X', '0x') },
    });
    expect(invite.statusCode).toBe(201);
    expect((await visit(friend)).json()).toMatchObject({ role: 'guest', place: { interior: 'home' } });
    expect((await visit(stranger)).statusCode).toBe(403);

    // Só o dono vê e mexe nos convidados.
    const list = await world.inject({ method: 'GET', url: `/v1/world/places/property/${home.id}/guests`, headers: await auth(owner) });
    expect(list.json().guests.map((g: { account_id: string }) => g.account_id)).toEqual([friend]);
    expect((await world.inject({ method: 'GET', url: `/v1/world/places/property/${home.id}/guests`, headers: await auth(friend) })).statusCode).toBe(404);

    const mine = await world.inject({ method: 'GET', url: '/v1/world/me/invitations', headers: await auth(friend) });
    expect(mine.json().invitations).toMatchObject([{ place: { id: home.id, lot_id: 4 } }]);

    await world.inject({ method: 'DELETE', url: `/v1/world/places/property/${home.id}/guests/${friend}`, headers: await auth(owner) });
    expect((await visit(friend)).statusCode).toBe(403);
  });

  it('o convite para de valer quando o imóvel muda de dono', async () => {
    await world.inject({ method: 'POST', url: `/v1/world/places/property/${home.id}/guests`, headers: await auth(owner), payload: { account_id: friend } });
    expect((await visit(friend)).statusCode).toBe(200);
    await properties.transferProperty(home.id, owner, stranger);
    expect((await visit(friend)).json().error.code).toBe('not_invited');
    expect((await visit(stranger)).json().role).toBe('owner');
    expect((await world.inject({ method: 'GET', url: '/v1/world/me/invitations', headers: await auth(friend) })).json().invitations).toEqual([]);
  });

  it('prédio aprovado é escritório; prédio em análise, obra e lote vazio não', async () => {
    const b = office(owner, 5);
    await buildings.createBuilding(b);
    expect((await visit(owner, 5)).json()).toMatchObject({ role: 'owner', place: { kind: 'building', interior: 'office', id: b.id } });
    await buildings.createBuilding(office(owner, 6, { status: 'pending_review' }));
    expect((await visit(owner, 6)).json().error.code).toBe('nothing_to_visit');
    await properties.createProperty(house(owner, 7, { readyAt: at(1) }));
    expect((await visit(owner, 7)).json().error.code).toBe('under_construction');
    expect((await visit(owner, 8)).statusCode).toBe(404);
  });

  it('prédio dividido: o morador entra e cada um só abre as portas que pode', async () => {
    const b = office(owner, 5, { floors: 2 });
    await buildings.createBuilding(b);
    const [comprada, alugada, livre] = await generateUnits(buildings, units, { buildingId: b.id, accountId: owner, unitsPerFloor: 2, groundCommercial: true, priceCentsPerM2: 100 }, T0);
    const portas = async (who: string) => {
      const r = (await visit(who, 5)).json();
      return { role: r.role, floors: r.building?.floors, access: r.building?.units.map((u: { access: string | null }) => u.access) };
    };
    expect(await portas(owner)).toEqual({ role: 'owner', floors: 2, access: ['owner', 'owner', 'owner', 'owner'] });
    expect((await visit(owner, 5)).json().building.units[0]).toEqual({ code: '0001', floor: 0, number: 1, kind: 'comercial', access: 'owner' });
    expect((await visit(friend, 5)).json().error.code).toBe('not_invited');

    // Quem comprou entra no prédio e na sua unidade; o construtor perde essa porta.
    const sale = { id: randomUUID(), unitId: comprada!.id, buyerAccountId: friend, sellerAccountId: owner, builderAccountId: owner, primary: true, priceCents: comprada!.priceCents!, status: 'pending' as const, createdAt: T0 };
    await units.beginSale(sale);
    await units.finishSale(sale.id);
    expect(await portas(friend)).toEqual({ role: 'tenant', floors: 2, access: ['owner', null, null, null] });
    expect((await portas(owner)).access).toEqual([null, 'owner', 'owner', 'owner']);

    // Quem aluga entra na sua; durante o aluguel, nem o dono abre. Antes de começar e depois do fim, não vale.
    const lease = (over: Partial<UnitLease>): UnitLease => ({ id: randomUUID(), unitId: alugada!.id, ownerAccountId: owner, tenantAccountId: stranger, avatarId: randomUUID(), centsPerDay: 100, days: 1, startsAt: at(-1), endsAt: at(1), status: 'pending', createdAt: T0, ...over });
    await units.setOffer(alugada!.id, { priceCents: null, rentCentsPerDay: 100 });
    await units.setOffer(livre!.id, { priceCents: null, rentCentsPerDay: 100 });
    const vencido = lease({ unitId: livre!.id, startsAt: at(-3), endsAt: at(-2) });
    await units.beginLease(vencido, at(-3));
    await units.finishLease(vencido.id);
    expect((await visit(stranger, 5)).statusCode).toBe(403);
    const atual = lease({});
    await units.beginLease(atual, at(-1));
    expect((await visit(stranger, 5)).statusCode).toBe(403); // ainda não pagou
    await units.finishLease(atual.id);
    expect(await portas(stranger)).toEqual({ role: 'tenant', floors: 2, access: [null, 'tenant', null, null] });
    expect((await portas(owner)).access).toEqual([null, null, 'owner', 'owner']);

    // O convidado do dono do prédio abre só as unidades livres que ainda são dele.
    const guest = randomUUID();
    await world.inject({ method: 'POST', url: `/v1/world/places/building/${b.id}/guests`, headers: await auth(owner), payload: { account_id: guest } });
    expect(await portas(guest)).toEqual({ role: 'guest', floors: 2, access: [null, null, 'guest', 'guest'] });
  });

  it('prédio sem unidades: os andares, sem portas; a casa não traz `building`', async () => {
    await buildings.createBuilding(office(owner, 5, { floors: 0 }));
    expect((await visit(owner, 5)).json().building).toEqual({ floors: 1, units: [] });
    expect((await visit(owner)).json().building).toBeUndefined();
  });

  it('erros do convite: carteira sem conta, a si mesmo, imóvel alheio, corpo inválido', async () => {
    const post = async (who: string, payload: object) =>
      world.inject({ method: 'POST', url: `/v1/world/places/property/${home.id}/guests`, headers: await auth(who), payload });
    expect((await post(owner, { wallet: '0x0000000000000000000000000000000000000001' })).json().error.code).toBe('wallet_unknown');
    expect((await post(owner, { account_id: owner })).json().error.code).toBe('self_invite');
    expect((await post(stranger, { account_id: friend })).statusCode).toBe(404);
    expect((await post(owner, {})).statusCode).toBe(400);
    expect((await world.inject({ method: 'GET', url: '/v1/world/cities/teste/lots/4/visit' })).statusCode).toBe(401);
  });
});

describe.each([
  ['memória', () => new MemoryGuestStore() as GuestStore, true],
  ['postgres', () => new PostgresGuestStore(pool!) as GuestStore, pool !== null],
] as const)('GuestStore (%s)', (_name, make, enabled) => {
  it.skipIf(!enabled)('limite por imóvel, renovação sem contar duas vezes e convite do dono atual', async () => {
    const store = make();
    const place = randomUUID();
    const owner = randomUUID();
    const g = (guest: string, invitedBy = owner) => ({ kind: 'property' as const, placeId: place, guestAccountId: guest, invitedBy, createdAt: T0 });
    const first = randomUUID();
    await store.addGuest(g(first), 2);
    await store.addGuest(g(first), 2); // renovar não conta de novo
    await store.addGuest(g(randomUUID()), 2);
    await expect(store.addGuest(g(randomUUID()), 2)).rejects.toMatchObject({ code: 'guest_limit' });
    expect(await store.isGuest('property', place, first, owner)).toBe(true);
    expect(await store.isGuest('property', place, first, randomUUID())).toBe(false);
    expect((await store.invitationsOf(first)).map((x) => x.placeId)).toEqual([place]);
    expect(await store.removeGuest('property', place, first)).toBe(true);
    expect(await store.removeGuest('property', place, first)).toBe(false);
    expect(await store.guestsOf('property', place, owner)).toHaveLength(1);
    expect(MAX_GUESTS).toBe(20);
  });
});
