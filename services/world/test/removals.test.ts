import { randomUUID } from 'node:crypto';

import { buildApp as buildEconomy } from '@scc/economy/src/app.js';
import { loadConfig as economyConfig } from '@scc/economy/src/config.js';
import { MemoryLedgerStore } from '@scc/economy/src/infra/memory-store.js';
import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, afterEach, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import type { Building, BuildingStore } from '../src/domain/buildings.js';
import { type RemovalStore, leaseDaysLeft, planRefunds, settleRefunds } from '../src/domain/removals.js';
import { type BuildingReport, type ReportStore } from '../src/domain/reports.js';
import { billsDue } from '../src/domain/taxes.js';
import type { Unit, UnitLease, UnitSale, UnitStore } from '../src/domain/units.js';
import { PostgresBuildingStore } from '../src/infra/db/postgres-building-store.js';
import { PostgresRemovalStore } from '../src/infra/db/postgres-removal-store.js';
import { PostgresReportStore } from '../src/infra/db/postgres-report-store.js';
import { PostgresUnitStore } from '../src/infra/db/postgres-unit-store.js';
import { LedgerRefundPayments } from '../src/infra/ledger-refund-payments.js';
import { MemoryBuildingStore } from '../src/infra/memory-building-store.js';
import { MemoryRemovalStore } from '../src/infra/memory-removal-store.js';
import { MemoryReportStore } from '../src/infra/memory-report-store.js';
import { MemoryUnitStore } from '../src/infra/memory-unit-store.js';
import { MemoryWorldStore } from '../src/infra/memory-store.js';
import { testCity, testLots, uniqueCode } from './fixtures.js';

/** Remoção de prédio com devolução (E3.12). */
const T0 = new Date('2026-12-25T12:00:00Z');
const DAY = 24 * 3_600_000;
const at = (days: number) => new Date(T0.getTime() + days * DAY);
const WEI = 10n ** 18n;
const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const LEDGER_TOKEN = 'token-interno-do-economy-com-mais-de-32'; // gitleaks:allow (só no teste)
const INTERNAL = 'token-interno-do-world-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)

const building = (over: Partial<Building> = {}): Building => ({
  id: randomUUID(), city: uniqueCode(), lotId: 4, ownerAccountId: randomUUID(), jobId: 'job_abc', modelId: 'mdl_1', modelVersion: 1,
  rotationDeg: 0, position: [85, 5], heightM: 12, footprintM2: 400, floors: 3, gfaM2: 1200, outorgaWei: 5n * WEI, checks: [], artifacts: {},
  modelSha256: 'a'.repeat(64), status: 'approved', reviewNote: null, createdAt: T0, reviewedAt: T0, ...over,
});
const unit = (b: Building, number: number, over: Partial<Unit> = {}): Unit => ({
  id: randomUUID(), buildingId: b.id, city: b.city, lotId: b.lotId, builderAccountId: b.ownerAccountId, floor: 1, number, areaM2: 50,
  kind: 'residencial', ownerAccountId: null, priceCents: 10_000, rentCentsPerDay: null, pendingSaleId: null, createdAt: T0, ...over,
});
const saleOf = (u: Unit, buyer: string, over: Partial<UnitSale> = {}): UnitSale => ({
  id: randomUUID(), unitId: u.id, buyerAccountId: buyer, sellerAccountId: u.builderAccountId, builderAccountId: u.builderAccountId, primary: true,
  priceCents: 10_000, status: 'pending', createdAt: T0, ...over,
});
const leaseOf = (u: Unit, tenant: string, over: Partial<UnitLease> = {}): UnitLease => ({
  id: randomUUID(), unitId: u.id, ownerAccountId: u.builderAccountId, tenantAccountId: tenant, avatarId: randomUUID(), centsPerDay: 1000, days: 10,
  startsAt: T0, endsAt: at(10), status: 'pending', createdAt: T0, ...over,
});

describe('quanto volta', () => {
  it('os dias que faltam, com o de hoje; o aluguel que não começou volta inteiro', () => {
    const l = { startsAt: T0, endsAt: at(10), days: 10 };
    expect(leaseDaysLeft(l, T0)).toBe(10);
    expect(leaseDaysLeft(l, at(2.5))).toBe(8);
    expect(leaseDaysLeft(l, at(9.9))).toBe(1);
    expect(leaseDaysLeft(l, at(10))).toBe(0);
    expect(leaseDaysLeft({ startsAt: at(10), endsAt: at(13), days: 3 }, at(2))).toBe(3);
  });

  it('metade da outorga, o último preço pago por cada dono e nada do construtor para ele mesmo', () => {
    const b = building();
    const [x, y, z, w] = [1, 2, 3, 4].map((n) => unit(b, n)) as [Unit, Unit, Unit, Unit];
    const [ana, bia, caio] = [randomUUID(), randomUUID(), randomUUID()];
    x.ownerAccountId = bia; // comprou de Ana
    y.ownerAccountId = b.ownerAccountId; // o construtor recomprou
    z.ownerAccountId = ana;
    const paid = { status: 'paid' as const };
    const sales = [
      saleOf(x, ana, paid),
      saleOf(x, bia, { ...paid, priceCents: 15_000, primary: false, sellerAccountId: ana, createdAt: at(1) }),
      saleOf(y, b.ownerAccountId, { ...paid, primary: false }),
      saleOf(z, ana, { ...paid, priceCents: 12_000 }),
      saleOf(z, ana, { ...paid, priceCents: 13_000, createdAt: at(2) }),
    ];
    const leases = [leaseOf(w, caio, paid), leaseOf(y, b.ownerAccountId, paid)];
    const plan = planRefunds({ building: b, units: [x, y, z, w], sales, leases, pending: 0 }, at(4));
    expect(plan.map((r) => [r.kind, r.payeeAccountId, r.amount, r.currency])).toEqual([
      ['outorga', b.ownerAccountId, (5n * WEI) / 2n, 'SCITY'],
      ['unit', bia, 15_000n, 'THALER'],
      ['unit', ana, 13_000n, 'THALER'],
      ['lease', caio, 6_000n, 'THALER'],
    ]);
    expect(planRefunds({ building: building({ outorgaWei: 0n }), units: [w], sales: [], leases: [], pending: 0 }, T0)).toEqual([]);
  });

  it('o imposto de terreno parado não cobra os meses em que o prédio esteve lá', () => {
    const lot = { ...testLots()[4]!, city: 'teste', status: 'sold', ownerAccountId: randomUUID(), soldAt: T0 } as unknown as Parameters<typeof billsDue>[0];
    const bills = billsDue(lot, null, at(215), [{ from: at(40), to: at(130) }]);
    // Parado de 0 a 30 e de 150 em diante: a conta segue de onde estava.
    expect(bills.map((b) => b.period)).toEqual([1, 6, 7]);
    const first = bills[0]!.amountCents;
    expect(bills.map((b) => b.amountCents)).toEqual([first, first * 2, first * 3]);
  });
});

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 5 }) : null;
afterAll(async () => {
  await pool?.end();
});

interface Stores {
  buildings: BuildingStore;
  units: UnitStore;
  reports: ReportStore;
  removals: RemovalStore;
}
const memory = (): Stores => {
  const [buildings, units, reports] = [new MemoryBuildingStore(), new MemoryUnitStore(), new MemoryReportStore()];
  return { buildings, units, reports, removals: new MemoryRemovalStore(buildings, units, reports) };
};
const postgres = (): Stores => ({
  buildings: new PostgresBuildingStore(pool!), units: new PostgresUnitStore(pool!), reports: new PostgresReportStore(pool!), removals: new PostgresRemovalStore(pool!),
});

describe.each([
  ['memória', memory, true],
  ['postgres', postgres, pool !== null],
] as const)('RemovalStore (%s)', (_name, make, enabled) => {
  it.skipIf(!enabled)('remove tudo de uma vez: lote livre, unidades fora, aluguel encerrado, denúncia fechada', async () => {
    const s = make();
    const b = building();
    await s.buildings.createBuilding(b);
    const [sold, rented, free] = [unit(b, 1), unit(b, 2, { rentCentsPerDay: 1000 }), unit(b, 3)];
    await s.units.createUnits([sold, rented, free]);
    const [buyer, tenant] = [randomUUID(), randomUUID()];
    const sale = saleOf(sold, buyer);
    await s.units.beginSale(sale);
    expect((await s.removals.snapshot(b.id, T0))!.pending).toBe(1);
    await s.units.finishSale(sale.id);
    const lease = leaseOf(rented, tenant);
    await s.units.beginLease(lease, T0);
    expect((await s.removals.snapshot(b.id, T0))!.pending).toBe(1);
    await s.units.finishLease(lease.id);
    const next = await s.units.beginLease({ ...lease, id: randomUUID(), days: 2, endsAt: at(2) }, T0);
    await s.units.finishLease(next.id);
    const report: BuildingReport = { id: randomUUID(), buildingId: b.id, reporterAccountId: randomUUID(), reason: 'offensive', details: null, status: 'open', note: null, createdAt: T0, resolvedAt: null };
    await s.reports.addReport(report, 5, at(-1));

    // Recusar no plano não muda nada.
    await expect(s.removals.remove(b.id, 'x', at(3), () => { throw new Error('não'); })).rejects.toThrow('não');
    expect((await s.buildings.buildingOnLot(b.city, b.lotId))?.status).toBe('approved');
    expect((await s.units.getUnit(free.id))?.priceCents).toBe(10_000);

    const now = at(3);
    const refunds = (await s.removals.remove(b.id, 'marca de terceiros', now, (x) => planRefunds(x, now)))!;
    expect(refunds.map((r) => [r.kind, r.amount])).toEqual(
      expect.arrayContaining([['outorga', (5n * WEI) / 2n], ['unit', 10_000n], ['lease', 7_000n], ['lease', 2_000n]]),
    );
    expect(refunds).toHaveLength(4);

    expect(await s.buildings.getBuilding(b.id)).toMatchObject({ status: 'removed', reviewNote: 'marca de terceiros', reviewedAt: now });
    expect(await s.buildings.buildingOnLot(b.city, b.lotId)).toBeNull();
    expect((await s.buildings.removedBuildings()).some((x) => x.id === b.id)).toBe(true);
    expect((await s.removals.removedBuildings(10_000)).some((x) => x.id === b.id)).toBe(true);
    await s.buildings.createBuilding(building({ city: b.city, lotId: b.lotId })); // o lote aceita outro

    expect(await s.units.getUnit(free.id)).toBeNull();
    expect(await s.units.unitsOfBuilding(b.id)).toEqual([]);
    expect(await s.units.unitsOwnedBy(buyer)).toEqual([]);
    expect((await s.units.allUnits()).some((u) => u.buildingId === b.id)).toBe(false);
    expect(await s.units.unitsForRent(b.city, 10)).toEqual([]);
    expect(await s.units.buildingsWithUnitsForSale(b.city, 10)).toEqual([]);
    expect(await s.units.beginSale(saleOf(free, buyer))).toBeNull();
    await expect(s.units.beginLease(leaseOf(free, tenant), now)).rejects.toMatchObject({ code: 'not_found' });
    for (const t of [now, at(4), at(11)]) expect(await s.units.activeLeasesOf(tenant, t)).toEqual([]);
    expect((await s.reports.openReports(10_000)).some((r) => r.buildingId === b.id)).toBe(false);

    // As devoluções ficam guardadas para quem recebe, com a unidade e o motivo.
    const mine = await s.removals.refundsTo(buyer, 10);
    expect(mine).toMatchObject([{ refund: { kind: 'unit', amount: 10_000n, status: 'pending' }, building: { reviewNote: 'marca de terceiros' }, unit: { id: sold.id } }]);
    const id = mine[0]!.refund.id;
    await s.removals.setTry(id, 4_000n, now);
    const pending = (await s.removals.pendingRefunds(10_000)).filter((r) => r.buildingId === b.id);
    expect(pending).toHaveLength(4);
    expect(pending.at(-1)).toMatchObject({ id, fromBuilder: 4_000n, triedAt: now });
    await s.removals.markPaid(id, 4_000n, now);
    await s.removals.setTry(id, 0n, at(4)); // paga, não muda mais
    expect((await s.removals.refundsOf(b.id)).find((r) => r.id === id)).toMatchObject({ status: 'paid', fromBuilder: 4_000n, paidAt: now });
    expect((await s.removals.pendingRefunds(10_000)).filter((r) => r.buildingId === b.id)).toHaveLength(3);
  });

  it.skipIf(!enabled)('duas remoções ao mesmo tempo: só uma vale', async () => {
    const s = make();
    const b = building();
    await s.buildings.createBuilding(b);
    const plan = (x: Parameters<Parameters<RemovalStore['remove']>[3]>[0]) => {
      if (x.building.status !== 'approved') throw new Error('já foi');
      return planRefunds(x, T0);
    };
    const r = await Promise.allSettled([s.removals.remove(b.id, 'um', T0, plan), s.removals.remove(b.id, 'dois', T0, plan)]);
    expect(r.filter((x) => x.status === 'fulfilled' && x.value !== null)).toHaveLength(1);
    expect(await s.removals.refundsOf(b.id)).toHaveLength(1);
  });
});

describe('remoção pela API, com o ledger do economy', () => {
  let economy: Awaited<ReturnType<typeof buildEconomy>>;
  let world: Awaited<ReturnType<typeof buildApp>>;
  let s: ReturnType<typeof memory>;
  let payments: LedgerRefundPayments;
  let clock: Date;
  let b: Building;
  let sold: Unit;
  const [builder, buyer, tenant] = [randomUUID(), randomUUID(), randomUUID()];
  const staff = { 'x-service-token': INTERNAL };

  beforeEach(async () => {
    economy = await buildEconomy(economyConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: LEDGER_TOKEN }), new MemoryLedgerStore());
    payments = new LedgerRefundPayments(await economy.listen({ port: 0, host: '127.0.0.1' }), LEDGER_TOKEN);
    clock = at(3);
    s = memory();
    const lots = new MemoryWorldStore();
    await lots.importCity(testCity('teste'), testLots());
    b = building({ city: 'teste', ownerAccountId: builder });
    await s.buildings.createBuilding(b);
    sold = unit(b, 1);
    const rented = unit(b, 2, { rentCentsPerDay: 1000 });
    await s.units.createUnits([sold, rented]);
    const sale = saleOf(sold, buyer);
    await s.units.beginSale(sale);
    await s.units.finishSale(sale.id);
    const lease = leaseOf(rented, tenant);
    await s.units.beginLease(lease, T0);
    await s.units.finishLease(lease.id);
    world = await buildApp(loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL }), lots, () => clock, null, null, null, null, {
      store: s.buildings, builder: null, payments: null, reports: s.reports, units: { store: s.units, payments: null }, removals: { store: s.removals, payments },
    });
  });
  afterEach(async () => {
    await economy.close();
  });

  const credit = (owner_type: string, owner_id: string, currency: string, amount: bigint) =>
    economy.inject({
      method: 'POST',
      url: '/internal/v1/ledger/transactions',
      headers: { 'x-service-token': LEDGER_TOKEN, 'idempotency-key': `credito-${randomUUID()}` },
      payload: {
        kind: 'test_credit',
        legs: [
          { owner_type: 'system', owner_id: 'bridge', currency, amount: `-${amount}` },
          { owner_type, owner_id, currency, amount: `${amount}` },
        ],
      },
    });
  const balance = async (type: string, id: string, currency = 'THALER') =>
    BigInt(
      (await economy.inject({ url: `/internal/v1/ledger/balances/${type}/${id}`, headers: { 'x-service-token': LEDGER_TOKEN } }))
        .json()
        .balances.find((x: { currency: string }) => x.currency === currency)?.amount ?? '0',
    );
  const auth = async (account: string) => ({
    authorization: `Bearer ${await new SignJWT({}).setProtectedHeader({ alg: 'HS256' }).setSubject(account).setIssuer('scc-gateway').setAudience('scc-api').setExpirationTime('1h').sign(new TextEncoder().encode(SECRET))}`,
  });
  const quote = async (id = b.id) => world.inject({ url: `/internal/v1/buildings/${id}/removal`, headers: staff });
  const remove = async (quote_id: string, note = 'marca de terceiros') =>
    world.inject({ method: 'POST', url: `/internal/v1/buildings/${b.id}/removal`, headers: staff, payload: { note, quote_id } });
  const refundsOf = async (account: string) => (await world.inject({ url: '/v1/world/me/refunds', headers: await auth(account) })).json().refunds;

  it('simula sem mudar nada; remove e paga, primeiro do construtor e o resto da Prefeitura', async () => {
    await credit('player', builder, 'THALER', 12_000n);
    await credit('pool', 'treasury', 'THALER', 50_000n);
    await credit('pool', 'treasury', 'SCITY', 10n * WEI);
    const q = (await quote()).json();
    expect(q).toMatchObject({
      units: 2, busy: false, building: { id: b.id },
      refunds: [
        { kind: 'outorga', unit: null, amount_scity: '2.5', amount_cents: null },
        { kind: 'unit', unit: '0101', amount_cents: 10_000 },
        { kind: 'lease', unit: '0102', amount_cents: 7_000 },
      ],
      funding: { from_builder_cents: 12_000, from_treasury_cents: 5_000, treasury_cents: 50_000 },
    });
    expect(JSON.stringify(q)).not.toContain(buyer);
    expect((await s.buildings.getBuilding(b.id))?.status).toBe('approved');

    expect((await remove('0'.repeat(32))).json().error.code).toBe('quote_changed');
    expect((await remove(q.quote_id, ' x ')).statusCode).toBe(400);
    expect((await remove(q.quote_id)).json()).toMatchObject({ refunds: 3, refunds_pending: 0 });

    expect(await balance('player', builder)).toBe(0n);
    expect(await balance('pool', 'treasury')).toBe(45_000n);
    expect(await balance('player', buyer)).toBe(10_000n);
    expect(await balance('player', tenant)).toBe(7_000n);
    expect(await balance('player', builder, 'SCITY')).toBe((5n * WEI) / 2n);

    expect((await remove(q.quote_id)).statusCode).toBe(404);
    expect((await quote()).statusCode).toBe(404);
    expect(await refundsOf(buyer)).toMatchObject([{ kind: 'unit', unit: '0101', lot_id: 4, amount_cents: 10_000, status: 'paid', note: 'marca de terceiros' }]);
    expect(await refundsOf(tenant)).toMatchObject([{ kind: 'lease', amount_cents: 7_000 }]);
    expect(await refundsOf(builder)).toMatchObject([{ kind: 'outorga', amount_scity: '2.5' }]);
    const mine = (await world.inject({ url: '/v1/world/me/buildings', headers: await auth(builder) })).json().buildings;
    expect(mine).toMatchObject([{ status: 'removed', review_note: 'marca de terceiros' }]);
    const list = (await world.inject({ url: '/internal/v1/removals', headers: staff })).json().removals;
    expect(list).toMatchObject([{ note: 'marca de terceiros', refunds: 3, refunds_pending: 0 }]);
  });

  it('Prefeitura sem saldo: o prédio sai, a devolução espera e o job paga uma vez só', async () => {
    const q = (await quote()).json();
    expect(q.funding).toEqual({ from_builder_cents: 0, from_treasury_cents: 17_000, treasury_cents: 0 });
    expect((await remove(q.quote_id)).json()).toMatchObject({ refunds: 3, refunds_pending: 3 });
    expect((await refundsOf(buyer))[0].status).toBe('pending');
    expect(await settleRefunds(s.removals, payments, clock)).toBe(0);

    await credit('pool', 'treasury', 'THALER', 50_000n);
    await credit('pool', 'treasury', 'SCITY', 10n * WEI);
    await Promise.all([settleRefunds(s.removals, payments, clock), settleRefunds(s.removals, payments, clock)]);
    expect(await settleRefunds(s.removals, payments, clock)).toBe(0);
    expect(await balance('pool', 'treasury')).toBe(33_000n);
    expect(await balance('player', buyer)).toBe(10_000n);
  });

  it('resposta perdida e saldo mudado no meio: a chave impede pagar duas vezes', async () => {
    await credit('pool', 'treasury', 'THALER', 50_000n);
    const plan = planRefunds((await s.removals.snapshot(b.id, clock))!, clock);
    const r = plan.find((x) => x.kind === 'unit')!;
    expect(await payments.payRefund(r, 0n)).toBe('paid');
    await credit('player', builder, 'THALER', 4_000n);
    expect(await payments.payRefund(r, 4_000n)).toBe('already_paid');
    expect(await balance('player', buyer)).toBe(10_000n);
    expect(await balance('player', builder)).toBe(4_000n);
  });

  it('ledger fora: a remoção vale e as devoluções esperam', async () => {
    const q = (await quote()).json();
    await economy.close();
    expect((await quote()).json().funding).toBeNull();
    expect((await remove(q.quote_id)).json()).toMatchObject({ refunds: 3, refunds_pending: 3 });
  });

  it('recusa durante um pagamento, em prédio de projeto e sem a chave', async () => {
    const free = (await s.units.unitsOfBuilding(b.id)).find((u) => u.id !== sold.id)!;
    await s.units.beginSale(saleOf(free, buyer));
    const q = (await quote()).json();
    expect(q.busy).toBe(true);
    expect((await remove(q.quote_id)).json().error.code).toBe('units_busy');
    const project = building({ city: 'teste', lotId: 5, jobId: 'projeto:5' });
    await s.buildings.createBuilding(project);
    expect((await quote(project.id)).json().error.code).toBe('project_building');
    for (const path of [`/internal/v1/buildings/${b.id}/removal`, '/internal/v1/removals']) {
      expect((await world.inject({ url: path, headers: await auth(builder) })).statusCode).toBe(403);
    }
    expect((await economy.inject({ url: '/internal/v1/ledger/balances/pool/treasury', headers: await auth(builder) })).statusCode).toBe(403);
  });
});
