import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import type { Building } from '../src/domain/buildings.js';
import type { TaxBill, TaxPayments } from '../src/domain/taxes.js';
import {
  CONDO_PERIOD_DAYS,
  UNIT_IPTU_PERIOD_DAYS,
  type UnitBill,
  type UnitBillPayments,
  type UnitBillStore,
  assertUnitNotInDefault,
  chargeUnitFees,
  payMyUnitFees,
  unitBillsDue,
  unitFeeCents,
} from '../src/domain/unit-fees.js';
import { type Unit, generateUnits } from '../src/domain/units.js';
import { PostgresUnitBillStore } from '../src/infra/db/postgres-unit-bill-store.js';
import { MemoryBuildingStore } from '../src/infra/memory-building-store.js';
import { MemoryTaxStore } from '../src/infra/memory-tax-store.js';
import { MemoryUnitBillStore } from '../src/infra/memory-unit-bill-store.js';
import { MemoryUnitStore } from '../src/infra/memory-unit-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, testLots } from './fixtures.js';

/** IPTU por unidade e condomínio dos prédios (E3.11). */
const T0 = new Date('2026-11-20T12:00:00Z');
const DAY = 24 * 3_600_000;
const at = (days: number) => new Date(T0.getTime() + days * DAY);

const approved = (owner: string): Building => ({
  id: randomUUID(),
  city: 'teste',
  lotId: 4,
  ownerAccountId: owner,
  jobId: 'job_abc',
  modelId: 'mdl_1',
  modelVersion: 1,
  rotationDeg: 0,
  position: [85, 5],
  heightM: 12,
  footprintM2: 400,
  floors: 3,
  gfaM2: 1200,
  outorgaWei: 0n,
  checks: [],
  artifacts: {},
  modelSha256: null,
  status: 'approved',
  reviewNote: null,
  createdAt: T0,
  reviewedAt: T0,
});

/** Ledger de mentira: `broke` recusa por saldo; `down` fica fora. */
class FakePay implements UnitBillPayments {
  paid: UnitBill[] = [];
  broke = new Set<string>();
  down = false;
  async pay(b: UnitBill) {
    if (this.down) throw new AppError('ledger_unavailable', 'fora', 502);
    if (this.broke.has(b.accountId)) throw new AppError('insufficient_thaler', 'sem saldo', 409);
    this.paid.push(b);
  }
}

async function setup() {
  const builder = randomUUID();
  const buildings = new MemoryBuildingStore();
  const units = new MemoryUnitStore();
  const b = approved(builder);
  await buildings.createBuilding(b);
  // 3 andares × 2 unidades de 200 m² (1200 ÷ 6).
  const list = await generateUnits(buildings, units, { buildingId: b.id, accountId: builder, unitsPerFloor: 2, groundCommercial: false, priceCentsPerM2: 100 }, T0);
  return { builder, buildings, units, list, building: b };
}

describe('regras do IPTU e do condomínio das unidades', () => {
  it('valor pela área com mínimo; IPTU a cada 182 dias e condomínio a cada 30, no nome de quem controla', async () => {
    expect(unitFeeCents('iptu', 200)).toBe(100_00); // 200 m² × 0,50
    expect(unitFeeCents('condominio', 200)).toBe(40_00); // 200 m² × 0,20
    expect(unitFeeCents('condominio', 10)).toBe(5_00); // o mínimo
    const { builder, list } = await setup();
    const u: Unit = { ...list[0]! };
    expect(u.createdAt).toEqual(T0);
    expect(unitBillsDue(u, at(29))).toEqual([]);
    const d = unitBillsDue(u, at(CONDO_PERIOD_DAYS));
    expect(d).toEqual([expect.objectContaining({ kind: 'condominio', period: 1, amountCents: 40_00, accountId: builder, dueAt: at(30) })]);
    const year = unitBillsDue(u, at(UNIT_IPTU_PERIOD_DAYS));
    expect(year.filter((b) => b.kind === 'iptu')).toHaveLength(1);
    expect(year.filter((b) => b.kind === 'condominio')).toHaveLength(6);
    // Vendida: as próximas contas vão para o dono.
    const owner = randomUUID();
    expect(unitBillsDue({ ...u, ownerAccountId: owner }, at(30))[0]!.accountId).toBe(owner);
  });

  it('o job cria e cobra uma vez; sem saldo, multa de 10% uma vez; vencida há 90 dias, bloqueia a unidade', async () => {
    const { builder, units, list } = await setup();
    const bills = new MemoryUnitBillStore();
    const pay = new FakePay();
    // 30 dias: 6 condomínios de 40, pagos.
    expect(await chargeUnitFees(units, bills, pay, at(30))).toEqual({ created: 6, paid: 6, unpaid: 0 });
    expect(await chargeUnitFees(units, bills, pay, at(31))).toEqual({ created: 0, paid: 0, unpaid: 0 });
    // Sem saldo no 2º mês: multa uma vez.
    pay.broke.add(builder);
    expect(await chargeUnitFees(units, bills, pay, at(60))).toMatchObject({ created: 6, unpaid: 6 });
    await chargeUnitFees(units, bills, pay, at(61));
    const pend = await bills.pendingBills(builder);
    expect(pend).toHaveLength(6);
    expect(pend.every((b) => b.fineCents === 4_00)).toBe(true);
    // 90 dias depois do vencimento: a unidade fica bloqueada.
    expect(await bills.inDefault(list[0]!.id, at(149))).toBe(false);
    expect(await bills.inDefault(list[0]!.id, at(151))).toBe(true);
    await expect(assertUnitNotInDefault(bills, list[0]!.id, at(151))).rejects.toMatchObject({ code: 'unit_tax_default' });
    // Pagou: libera.
    pay.broke.clear();
    const r = await payMyUnitFees(bills, pay, builder, at(151));
    expect(r.paid).toBeGreaterThanOrEqual(6);
    expect(await bills.inDefault(list[0]!.id, at(151))).toBe(false);
  });

  it('ledger fora: fica pendente sem multa e paga na próxima', async () => {
    const { units } = await setup();
    const bills = new MemoryUnitBillStore();
    const pay = new FakePay();
    pay.down = true;
    expect(await chargeUnitFees(units, bills, pay, at(30))).toMatchObject({ created: 6, paid: 0, unpaid: 6 });
    expect((await bills.pendingBills()).every((b) => b.fineCents === 0)).toBe(true);
    pay.down = false;
    expect(await chargeUnitFees(units, bills, pay, at(31))).toMatchObject({ created: 0, paid: 6 });
  });
});

// ---------------------------------------------------------------- rotas

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)

class NoTaxes implements TaxPayments {
  async pay(_b: TaxBill) {}
}

describe('rotas do IPTU e do condomínio das unidades', () => {
  let world: Awaited<ReturnType<typeof buildApp>>;
  let ctx: Awaited<ReturnType<typeof setup>>;
  let bills: MemoryUnitBillStore;
  let pay: FakePay;

  beforeEach(async () => {
    ctx = await setup();
    bills = new MemoryUnitBillStore();
    pay = new FakePay();
    const store = new MemoryWorldStore();
    await store.importCity(testCity('teste'), testLots());
    world = await buildApp(
      loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET }),
      store,
      () => at(151),
      null,
      null,
      null,
      { store: new MemoryTaxStore(), payments: new NoTaxes() },
      { store: ctx.buildings, builder: null, payments: null, units: { store: ctx.units, payments: null, fees: { store: bills, payments: pay } } },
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

  it('as contas aparecem em /me/taxes, bloqueiam a oferta e o botão de pagar libera', async () => {
    pay.broke.add(ctx.builder);
    await chargeUnitFees(ctx.units, bills, pay, at(60)); // 12 condomínios (2 meses × 6), sem saldo
    const h = await auth(ctx.builder);
    const mine = (await world.inject({ url: '/v1/world/me/taxes', headers: h })).json();
    expect(mine.unit_bills).toHaveLength(12);
    expect(mine.unit_bills[0]).toMatchObject({ kind: 'condominio', status: 'pending', fine_cents: 4_00, total_cents: 44_00 });
    expect(mine.unit_due_cents).toBe(12 * 44_00);
    expect(mine.due_cents).toBe(12 * 44_00);

    const u = ctx.list[0]!;
    const offer = await world.inject({ method: 'PUT', url: `/v1/world/units/${u.id}/offer`, headers: h, payload: { price_cents: 50_000_00 } });
    expect(offer.json().error.code).toBe('unit_tax_default');
    // Tirar a oferta pode.
    expect((await world.inject({ method: 'PUT', url: `/v1/world/units/${u.id}/offer`, headers: h, payload: { price_cents: null } })).statusCode).toBe(200);

    pay.broke.clear();
    const paid = (await world.inject({ method: 'POST', url: '/v1/world/me/taxes/pay', headers: h })).json();
    expect(paid).toMatchObject({ paid: 12, unpaid: 0, units: { paid: 12 } });
    const ok = await world.inject({ method: 'PUT', url: `/v1/world/units/${u.id}/offer`, headers: h, payload: { price_cents: 50_000_00 } });
    expect(ok.statusCode).toBe(200);
  });
});

// ---------------------------------------------------------------- Postgres

const url = process.env.TEST_DATABASE_URL;
describe.skipIf(!url)('contas das unidades no Postgres', () => {
  const pool = new Pool({ connectionString: url });
  afterAll(async () => {
    await pool.end();
  });

  it('grava uma vez por período, multa uma vez, bloqueia e paga', async () => {
    const { PostgresBuildingStore } = await import('../src/infra/db/postgres-building-store.js');
    const { PostgresUnitStore } = await import('../src/infra/db/postgres-unit-store.js');
    const { PostgresWorldStore } = await import('../src/infra/db/postgres-store.js');
    const code = `t-${randomUUID().slice(0, 8)}`;
    const lots = new PostgresWorldStore(pool);
    await lots.importCity(testCity(code), testLots());
    const builder = randomUUID();
    const buildings = new PostgresBuildingStore(pool);
    const units = new PostgresUnitStore(pool);
    const b = { ...approved(builder), city: code };
    await buildings.createBuilding(b);
    const list = await generateUnits(buildings, units, { buildingId: b.id, accountId: builder, unitsPerFloor: 1, groundCommercial: false, priceCentsPerM2: 100 }, T0);
    const store: UnitBillStore = new PostgresUnitBillStore(pool);
    const pay = new FakePay();
    pay.broke.add(builder);
    const mine = { allUnits: async () => list };
    expect((await chargeUnitFees(mine, store, pay, at(30))).created).toBe(3);
    expect((await chargeUnitFees(mine, store, pay, at(31))).created).toBe(0);
    const pend = await store.pendingBills(builder);
    expect(pend.every((x) => x.fineCents === 8_00)).toBe(true); // 400 m² × 0,20 = 80 THALER; multa de 10% = 8
    expect(await store.inDefault(list[0]!.id, at(121))).toBe(true);
    pay.broke.clear();
    expect((await payMyUnitFees(store, pay, builder, at(121))).paid).toBe(3);
    expect(await store.inDefault(list[0]!.id, at(121))).toBe(false);
  });
});
