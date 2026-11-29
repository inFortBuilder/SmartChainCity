import { randomUUID } from 'node:crypto';

import { describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import type { Property } from '../src/domain/properties.js';
import { MemoryPropertyStore } from '../src/infra/memory-property-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, testLots } from './fixtures.js';

/** Imóveis de um bairro para o mapa desenhar as casas (biblioteca de imóveis). */
const T0 = new Date('2026-11-29T12:00:00Z');
const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const DAY = 24 * 3_600_000;

const house = (lotId: number, over: Partial<Property> = {}): Property => ({
  id: randomUUID(),
  city: 'teste',
  lotId,
  ownerAccountId: randomUUID(),
  type: 't1',
  level: 1,
  status: 'active',
  priceCents: 4000_00,
  createdAt: new Date(T0.getTime() - 2 * DAY),
  readyAt: new Date(T0.getTime() - DAY),
  wearBase: 100,
  wearSince: T0,
  lastClaimAt: T0,
  ...over,
});

describe('imóveis do bairro', () => {
  it('lista os imóveis ativos dos lotes do bairro, com o tipo e a fase, sem o dono', async () => {
    const store = new MemoryWorldStore();
    await store.importCity(testCity('teste'), testLots());
    const props = new MemoryPropertyStore();
    const pronta = house(3);
    const obra = house(5, { type: 't2', readyAt: new Date(T0.getTime() + DAY) });
    await props.createProperty(pronta);
    await props.createProperty(obra);
    await props.createProperty(house(12)); // bairro 1
    await props.createProperty(house(7, { status: 'pending' })); // não pago: não aparece
    const app = await buildApp(loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }), store, () => T0, null, null, { store: props, payments: null });
    const r = await app.inject({ url: '/v1/world/cities/teste/districts/0/properties' });
    expect(r.statusCode).toBe(200);
    const list = r.json().properties.sort((a: { lot_id: number }, b: { lot_id: number }) => a.lot_id - b.lot_id);
    expect(list).toEqual([
      expect.objectContaining({ id: pronta.id, lot_id: 3, type: 't1', label: 'Casa T1', phase: 'ready' }),
      expect.objectContaining({ id: obra.id, lot_id: 5, type: 't2', label: 'Casa T2', phase: 'building' }),
    ]);
    expect(list[0]).not.toHaveProperty('owner_account_id');
    expect((await app.inject({ url: '/v1/world/cities/teste/districts/1/properties' })).json().properties).toHaveLength(1);
    expect((await app.inject({ url: '/v1/world/cities/nada/districts/0/properties' })).statusCode).toBe(404);
  });
});
