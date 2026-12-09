import { randomUUID } from 'node:crypto';

import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import { newAvatar } from '../src/domain/avatar.js';
import { type BankPayer, type BankStore, type LedgerLeg, type Loan, newAccount, reputation } from '../src/domain/bank.js';
import { PostgresBankStore } from '../src/infra/db/postgres-bank-store.js';
import { MemoryBankStore } from '../src/infra/memory-bank-store.js';
import { MemoryAvatarStore } from '../src/infra/memory-store.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const INTERNAL = 'chave-interna-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const config = loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL });
const t0 = new Date('2026-12-09T10:00:00Z');
const DAY = 24 * 60 * 60_000;

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 10 }) : null;
afterAll(() => pool?.end());

/** Ledger falso: saldos por conta (jogador, pool e escrow), as chaves e os tipos lançados. */
class FakeLedger implements BankPayer {
  balances = new Map<string, bigint>();
  keys = new Map<string, string>();
  kinds: string[] = [];
  down = false;
  async bankPost(key: string, body: { kind: string; legs: LedgerLeg[] }) {
    if (this.down) return 'ledger_error';
    const print = JSON.stringify(body.legs);
    if (this.keys.has(key)) return this.keys.get(key) === print ? null : 'idempotency_conflict';
    const next = new Map(this.balances);
    for (const l of body.legs) {
      const k = `${l.owner_type}:${l.owner_id}`;
      const v = (next.get(k) ?? 0n) + BigInt(l.amount);
      if (v < 0n) return 'insufficient_funds';
      next.set(k, v);
    }
    this.balances = next;
    this.keys.set(key, print);
    this.kinds.push(body.kind);
    return null;
  }
  of = (k: string) => this.balances.get(k) ?? 0n;
}

describe('reputação do New Bank', () => {
  const loan = (patch: Partial<Loan>): Loan => ({
    id: randomUUID(),
    accountId: 'a',
    principalCents: 100_00n,
    rateBps: 800,
    interestCents: 8_00n,
    status: 'paid',
    takenAt: t0,
    dueAt: new Date(t0.getTime() + 7 * DAY),
    paidAt: new Date(t0.getTime() + 3 * DAY),
    paidCents: 108_00n,
    ...patch,
  });

  it('conta nova começa em 500 (B); sobe com tempo, turnos e empréstimos em dia; cai com atraso e calote', () => {
    const now = new Date(t0.getTime() + 60 * DAY);
    expect(reputation({ accountDays: 0, shifts30d: 0, loans: [], now })).toMatchObject({ score: 500, grade: 'B', limitCents: 100_00n, rateBps: 800 });
    expect(reputation({ accountDays: 50, shifts30d: 30, loans: [loan({}), loan({})], now })).toMatchObject({ score: 850, grade: 'AA' });
    const late = loan({ paidAt: new Date(t0.getTime() + 9 * DAY) });
    expect(reputation({ accountDays: 0, shifts30d: 0, loans: [late], now }).score).toBe(450);
    const unpaid = loan({ status: 'open', paidAt: null });
    // 60 dias depois do vencimento: calote.
    expect(reputation({ accountDays: 0, shifts30d: 0, loans: [unpaid], now })).toMatchObject({ score: 300, grade: 'C', limitCents: 0n });
    // 2 dias de atraso: só o desconto do atraso.
    expect(reputation({ accountDays: 0, shifts30d: 0, loans: [unpaid], now: new Date(t0.getTime() + 9 * DAY) }).score).toBe(400);
  });
});

describe('New Bank pela API', () => {
  let ledger: FakeLedger;
  let avatars: MemoryAvatarStore;
  let clock: Date;
  let app: Awaited<ReturnType<typeof buildApp>>;

  beforeEach(async () => {
    ledger = new FakeLedger();
    ledger.balances.set('pool:new_bank', 10_000_00n);
    avatars = new MemoryAvatarStore();
    clock = t0;
    app = await buildApp(
      config, avatars, () => clock, null, null, null, () => 0.5, null, null, null, null, null, null, null, null, null,
      { store: new MemoryBankStore(), payer: ledger },
    );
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

  const setup = async (thaler = 1_000_00n) => {
    const me = randomUUID();
    ledger.balances.set(`player:${me}`, thaler);
    await avatars.create({ ...newAvatar({ id: randomUUID(), accountId: me, rarity: 'common', jobCode: 'padeiro' }, t0), awakeSince: null });
    return { me, h: await auth(me) };
  };
  const key = () => ({ 'idempotency-key': randomUUID() });
  const summary = (h: Record<string, string>) => app.inject({ url: '/v1/bank', headers: h });
  const open = (h: Record<string, string>) => app.inject({ method: 'POST', url: '/v1/bank/account', headers: h });
  const borrow = (h: Record<string, string>, amount: number | string, k = key()) =>
    app.inject({ method: 'POST', url: '/v1/bank/loans', headers: { ...h, ...k }, payload: { amount } });
  const repay = (h: Record<string, string>, id: string) => app.inject({ method: 'POST', url: `/v1/bank/loans/${id}/repay`, headers: h });
  const invest = (h: Record<string, string>, plan: string, amount: number, k = key()) =>
    app.inject({ method: 'POST', url: '/v1/bank/investments', headers: { ...h, ...k }, payload: { plan, amount } });
  const redeem = (h: Record<string, string>, id: string) => app.inject({ method: 'POST', url: `/v1/bank/investments/${id}/redeem`, headers: h });

  it('abre a conta, mostra a reputação e as regras; sem conta não empresta', async () => {
    const { h } = await setup();
    let r = await summary(h);
    expect(r.json()).toMatchObject({ bank: { name: 'New Bank' }, account: null, reputation: { score: 500, grade: 'B', loan_limit: '10000' }, loan: null });
    expect((await borrow(h, 50_00)).json().error.code).toBe('no_bank_account');
    r = await open(h);
    expect(r.statusCode).toBe(201);
    expect(r.json().account.number).toMatch(/^\d{6}-\d$/);
    expect((await open(h)).json().account.number).toBe(r.json().account.number);
    expect((await app.inject({ url: '/v1/bank/rules' })).json()).toMatchObject({ name: 'New Bank', loan: { term_days: 7 }, investment: { max_total: '100000' } });
  });

  it('empréstimo: libera do pool, um por vez, até o limite; quitar em dia devolve principal + juros e sobe a reputação', async () => {
    const { me, h } = await setup(0n);
    await open(h);
    expect((await borrow(h, 200_00)).json().error.code).toBe('over_limit');
    expect((await borrow(h, 5_00)).json().error.code).toBe('loan_too_small');
    const k = key();
    let r = await borrow(h, 100_00, k);
    expect(r.statusCode).toBe(201);
    expect(r.json().loan).toMatchObject({ status: 'open', principal: '10000', interest: '800', due_now: '10800', late: false });
    // A mesma chave é o mesmo empréstimo.
    expect((await borrow(h, 100_00, k)).json().loan.id).toBe(r.json().loan.id);
    expect(ledger.of(`player:${me}`)).toBe(100_00n);
    expect((await borrow(h, 50_00)).json().error.code).toBe('loan_open');

    // Sem THALER para os juros: recusa.
    const id = r.json().loan.id;
    expect((await repay(h, id)).json().error.code).toBe('insufficient_thaler');
    ledger.balances.set(`player:${me}`, 108_00n);
    clock = new Date(t0.getTime() + 3 * DAY);
    r = await repay(h, id);
    expect(r.json().loan).toMatchObject({ status: 'paid', paid: '10800', late: false });
    expect(ledger.of(`player:${me}`)).toBe(0n);
    expect(ledger.of('pool:new_bank')).toBe(10_008_00n);
    expect((await summary(h)).json().reputation.score).toBe(556);
    expect(ledger.kinds).toEqual(['bank_loan', 'bank_repay']);
  });

  it('atraso: multa de 2% ao dia sobre o total e a reputação cai; o pool vazio não empresta', async () => {
    const { me, h } = await setup(0n);
    await open(h);
    const id = (await borrow(h, 100_00)).json().loan.id;
    clock = new Date(t0.getTime() + 10 * DAY);
    const s = (await summary(h)).json();
    expect(s.loan).toMatchObject({ late: true, late_fee: '648', due_now: '11448' });
    // 500 + 20 (10 dias de conta) − 100 (em atraso).
    expect(s.reputation.score).toBe(420);
    ledger.balances.set(`player:${me}`, 200_00n);
    expect((await repay(h, id)).json().loan).toMatchObject({ paid: '11448', late: true });

    const other = await setup();
    await open(other.h);
    ledger.balances.set('pool:new_bank', 10_00n);
    const r = await borrow(other.h, 50_00);
    expect(r.statusCode).toBe(503);
    expect(r.json().error.code).toBe('bank_no_funds');
    // O pendente recusado não segura a conta.
    ledger.balances.set('pool:new_bank', 1_000_00n);
    expect((await borrow(other.h, 50_00)).statusCode).toBe(201);
  });

  it('aplicação: o principal vai para o escrow; no vencimento volta com o rendimento do pool; antes, só o principal', async () => {
    const { me, h } = await setup(1_000_00n);
    expect((await invest(h, 'cdb7', 100_00)).json().error.code).toBe('no_bank_account');
    await open(h);
    expect((await invest(h, 'cdb7', 5_00)).json().error.code).toBe('investment_too_small');
    let r = await invest(h, 'cdb7', 200_00);
    expect(r.statusCode).toBe(201);
    expect(r.json().investment).toMatchObject({ status: 'active', principal: '20000', rate_bps: 100, matured: false, yield_now: '0' });
    expect(ledger.of('escrow:bank_deposits')).toBe(200_00n);
    const early = (await invest(h, 'cdb30', 300_00)).json().investment.id;
    // Teto de 1.000 THALER aplicados.
    expect((await invest(h, 'cdb30', 600_00)).json().error.code).toBe('investment_limit');
    // Sem THALER: desfaz.
    ledger.balances.set(`player:${me}`, 0n);
    expect((await invest(h, 'cdb30', 100_00)).json().error.code).toBe('insufficient_thaler');
    ledger.balances.set(`player:${me}`, 500_00n);

    clock = new Date(t0.getTime() + 8 * DAY);
    r = await redeem(h, (await summary(h)).json().investments.find((i: { plan: string }) => i.plan === 'cdb7').id);
    expect(r.json().investment).toMatchObject({ status: 'redeemed', yield_now: '200' });
    r = await redeem(h, early);
    expect(r.json().investment).toMatchObject({ status: 'redeemed', yield_now: '0' });
    expect(ledger.of(`player:${me}`)).toBe(1_002_00n);
    expect(ledger.of('escrow:bank_deposits')).toBe(0n);
    expect(ledger.of('pool:new_bank')).toBe(9_998_00n);
    // Repetir o resgate não paga de novo.
    await redeem(h, early);
    expect(ledger.of(`player:${me}`)).toBe(1_002_00n);
  });

  it('a reputação conta os turnos dos últimos 30 dias; outra conta não vê o empréstimo', async () => {
    const { me, h } = await setup(0n);
    await open(h);
    const [a] = await avatars.listByAccount(me);
    const w = await app.inject({ method: 'POST', url: `/v1/avatars/${a!.id}/work`, headers: h, payload: { shift: 6 } });
    expect(w.statusCode).toBe(201);
    clock = new Date(t0.getTime() + 7 * 60 * 60_000);
    expect((await summary(h)).json().reputation.factors).toContainEqual({ label: 'Turnos nos últimos 30 dias', points: 5 });

    const id = (await borrow(h, 50_00)).json().loan.id;
    const intruder = await setup();
    expect((await repay(intruder.h, id)).statusCode).toBe(404);
  });
});

describe.each([
  ['memória', () => new MemoryBankStore(), true],
  ['postgres', () => new PostgresBankStore(pool!), pool !== null],
] as [string, () => BankStore, boolean][])('store do New Bank (%s)', (_n, make, enabled) => {
  it.skipIf(!enabled)('um empréstimo aberto por conta e o teto das aplicações valem com pedidos juntos', async () => {
    const s = make();
    const accountId = randomUUID();
    await s.openAccount(newAccount(accountId, t0));
    expect((await s.openAccount(newAccount(accountId, new Date(t0.getTime() + DAY)))).openedAt).toEqual(t0);
    const loan = (): Loan => ({
      id: randomUUID(),
      accountId,
      principalCents: 50_00n,
      rateBps: 800,
      interestCents: 4_00n,
      status: 'pending',
      takenAt: t0,
      dueAt: new Date(t0.getTime() + 7 * DAY),
      paidAt: null,
      paidCents: 0n,
    });
    const made = await Promise.all([loan(), loan(), loan()].map((l) => s.createLoan(l)));
    expect(made.filter(Boolean)).toHaveLength(1);
    const [first] = await s.listLoans(accountId);
    expect(await s.updateLoan(first!.id, 'pending', { status: 'open' })).toBe(true);
    expect(await s.updateLoan(first!.id, 'open', { status: 'paid', paidAt: t0, paidCents: 54_00n })).toBe(true);
    expect((await s.getLoan(first!.id))!.paidCents).toBe(54_00n);
    expect(await s.createLoan(loan())).toBe(true);

    const inv = (cents: bigint) => ({
      id: randomUUID(),
      accountId,
      plan: 'cdb7' as const,
      principalCents: cents,
      rateBps: 100,
      status: 'pending' as const,
      startedAt: t0,
      maturesAt: new Date(t0.getTime() + 7 * DAY),
      redeemedAt: null,
      yieldCents: 0n,
    });
    const ok = await Promise.all([inv(400_00n), inv(400_00n), inv(400_00n)].map((i) => s.createInvestment(i, 1_000_00n)));
    expect(ok.filter(Boolean)).toHaveLength(2);
    const list = await s.listInvestments(accountId);
    await s.dropInvestment(list[0]!.id);
    expect(await s.listInvestments(accountId)).toHaveLength(1);
  });
});
