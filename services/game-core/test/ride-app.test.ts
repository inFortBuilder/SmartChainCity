import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { SignJWT } from 'jose';
import { beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import { type Avatar, newAvatar } from '../src/domain/avatar.js';
import { catchCondition } from '../src/domain/conditions.js';
import { type Meal, type MealPayer, planRideApp, rideAppFareCents } from '../src/domain/meal.js';
import { EconomyPayer } from '../src/infra/economy-payer.js';
import { MemoryAvatarStore } from '../src/infra/memory-store.js';

/** Corrida do EWgo (carro por aplicativo) na rua. */
const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const INTERNAL = 'chave-interna-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const config = loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL });
const t0 = new Date('2026-11-29T10:00:00Z');

const make = (over: Partial<Avatar> = {}): Avatar => {
  const a = newAvatar({ id: randomUUID(), accountId: randomUUID(), rarity: 'common', jobCode: 'padeiro' }, t0);
  return { ...a, awakeSince: null, ...over };
};
const code = (fn: () => unknown) => {
  try {
    fn();
  } catch (error) {
    return (error as { code?: string }).code;
  }
  return null;
};
const ride = (a: Avatar, meters = 1500, resting = false) => planRideApp(a, { id: randomUUID(), clientKey: null, meters, resting }, t0);

describe('tarifa do EWgo', () => {
  it('bandeirada de 5 THALER + 2 por km, de 300 m a 5 km', () => {
    expect(rideAppFareCents(1500)).toBe(800n); // 5 + 3
    expect(rideAppFareCents(100)).toBe(560n); // mínimo de 300 m: 5 + 0,60
    expect(rideAppFareCents(5000)).toBe(1500n); // 5 + 10
    expect(rideAppFareCents(9000)).toBe(1500n); // o teto
    expect(code(() => rideAppFareCents(0))).toBe('invalid_ride');
    expect(code(() => rideAppFareCents(Number.NaN))).toBe('invalid_ride');
  });

  it('não muda o avatar; internado, dormindo, de cama ou mais de 5 km não vai', () => {
    expect(ride(make())).toMatchObject({ foodCode: 'ewgo', priceCents: 800n, effects: { food: 0, energy: 0, health: 0 }, status: 'pending' });
    expect(code(() => ride(make({ hospitalUntil: new Date(t0.getTime() + 3_600_000) })))).toBe('in_hospital');
    expect(code(() => ride(make(), 1500, true))).toBe('resting');
    expect(code(() => ride(make({ conditions: catchCondition([], 'gripe', t0) })))).toBe('sick');
    expect(code(() => ride(make(), 6000))).toBe('ride_too_long');
  });

  it('o ledger manda a corrida para a queima do EWgo', async () => {
    const bodies: { kind: string; legs: { owner_type: string; owner_id: string; amount: string }[] }[] = [];
    const fetchFn = (async (_url: string, init: RequestInit) => {
      bodies.push(JSON.parse(String(init.body)));
      return new Response('{}', { status: 201 });
    }) as typeof fetch;
    const a = make();
    await new EconomyPayer('http://economy', 'token', fetchFn).chargeMeal(ride(a));
    expect(bodies[0]).toMatchObject({
      kind: 'ride_app',
      legs: [
        { owner_type: 'player', owner_id: a.accountId, amount: '-800' },
        { owner_type: 'burn', owner_id: 'ride_app', amount: '800' },
      ],
    });
  });
});

/** Ledger falso com saldo por conta. */
class FakeLedger implements MealPayer {
  balances = new Map<string, bigint>();
  async chargeMeal(meal: Meal) {
    const balance = this.balances.get(meal.accountId) ?? 0n;
    if (balance < meal.priceCents) throw new AppError('insufficient_thaler', 'THALER insuficiente.', 409);
    this.balances.set(meal.accountId, balance - meal.priceCents);
  }
}

describe('API do EWgo', () => {
  let ledger: FakeLedger;
  let store: MemoryAvatarStore;
  let app: Awaited<ReturnType<typeof buildApp>>;

  beforeEach(async () => {
    ledger = new FakeLedger();
    store = new MemoryAvatarStore();
    app = await buildApp(config, store, () => t0, null, ledger, null, () => 0.5);
  });

  const auth = async (accountId: string) => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: 'HS256' })
      .setSubject(accountId)
      .setIssuer('scc-gateway')
      .setAudience('scc-api')
      .setIssuedAt()
      .setExpirationTime('5m')
      .sign(new TextEncoder().encode(SECRET))}`,
  });

  it('cobra pela distância, recusa sem saldo e o catálogo traz a tarifa', async () => {
    const a = await store.create(make());
    const h = await auth(a.accountId);
    ledger.balances.set(a.accountId, 1000n);
    const r = await app.inject({ method: 'POST', url: `/v1/avatars/${a.id}/ride-app`, headers: h, payload: { meters: 1500 } });
    expect(r.statusCode).toBe(201);
    expect(r.json().ride).toMatchObject({ price: '800' });
    expect(ledger.balances.get(a.accountId)).toBe(200n);
    const poor = await app.inject({ method: 'POST', url: `/v1/avatars/${a.id}/ride-app`, headers: h, payload: { meters: 1500 } });
    expect(poor.json().error.code).toBe('insufficient_thaler');
    const bad = await app.inject({ method: 'POST', url: `/v1/avatars/${a.id}/ride-app`, headers: h, payload: { meters: -5 } });
    expect(bad.statusCode).toBe(400);
    const cat = (await app.inject({ url: '/v1/catalog/routine' })).json();
    expect(cat.ride_app).toEqual({ base_cents: '500', per_km_cents: '200', min_meters: 300, max_meters: 5000 });
  });
});
