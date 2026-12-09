// New Bank: o banco da cidade. A conta é da conta do jogador (não do avatar). O jogador abre a conta, ganha uma
// reputação pelo que faz no jogo, toma empréstimo em THALER com juros e aplica THALER com prazo.
//
// Dinheiro no ledger:
// - empréstimo: do pool `new_bank` para o jogador; a quitação (principal + juros + multa) volta ao pool;
// - aplicação: o principal fica no escrow `bank_deposits` (o banco não empresta o dinheiro de quem aplicou); no
//   resgate, o principal volta do escrow e o rendimento sai do pool `new_bank`, que se paga com os juros.
//
// Só THALER, a moeda do jogo: o rendimento é uma mecânica do jogo, não promessa de retorno financeiro. Antes do
// lançamento, o parecer jurídico (E0.8) precisa olhar a aplicação, porque o THALER vira SCITY no câmbio.
//
// PREMISSAS (o game designer calibra no simulador): faixas da reputação, limites e juros por faixa, prazo de 7 dias,
// multa de 2% ao dia até 30%, calote depois de 14 dias de atraso, planos de 7 dias (1%) e 30 dias (5%), aplicação
// de 10 a 1.000 THALER por conta.
import { createHash } from 'node:crypto';

import { AppError } from '@scc/shared';

export const BANK_NAME = 'New Bank';
export const BANK_POOL = 'new_bank';
export const BANK_ESCROW = 'bank_deposits';

const DAY_MS = 24 * 60 * 60_000;
export const LOAN_TERM_DAYS = 7;
export const LOAN_MIN_CENTS = 10_00n;
export const LATE_FEE_BPS_PER_DAY = 200;
export const LATE_FEE_CAP_BPS = 3_000;
export const DEFAULT_AFTER_DAYS = 14;
export const INVEST_MIN_CENTS = 10_00n;
export const INVEST_MAX_TOTAL_CENTS = 1_000_00n;

/** Faixas da reputação, da melhor para a pior: limite do empréstimo e juros do prazo (em pontos-base). */
export const GRADES = [
  { grade: 'AA', min: 800, limitCents: 800_00n, rateBps: 300 },
  { grade: 'A', min: 600, limitCents: 300_00n, rateBps: 500 },
  { grade: 'B', min: 400, limitCents: 100_00n, rateBps: 800 },
  { grade: 'C', min: 0, limitCents: 0n, rateBps: 0 },
] as const;

export const PLANS = {
  cdb7: { label: 'Aplicação de 7 dias', days: 7, rateBps: 100 },
  cdb30: { label: 'Aplicação de 30 dias', days: 30, rateBps: 500 },
} as const;
export type Plan = keyof typeof PLANS;
export const PLAN_CODES = Object.keys(PLANS) as Plan[];

export interface BankAccount {
  accountId: string;
  /** Número da conta para a tela: 6 dígitos e o dígito, derivados do id. */
  number: string;
  openedAt: Date;
}

/** pending: gravado, ledger ainda não lançou (repetir o pedido termina); open: o dinheiro saiu; paid: quitado. */
export type LoanStatus = 'pending' | 'open' | 'paid';

export interface Loan {
  id: string;
  accountId: string;
  principalCents: bigint;
  rateBps: number;
  interestCents: bigint;
  status: LoanStatus;
  takenAt: Date;
  dueAt: Date;
  paidAt: Date | null;
  paidCents: bigint;
}

export type InvestmentStatus = 'pending' | 'active' | 'redeemed';

export interface Investment {
  id: string;
  accountId: string;
  plan: Plan;
  principalCents: bigint;
  rateBps: number;
  status: InvestmentStatus;
  startedAt: Date;
  maturesAt: Date;
  redeemedAt: Date | null;
  yieldCents: bigint;
}

export interface BankStore {
  getAccount(accountId: string): Promise<BankAccount | null>;
  /** Abre (ou devolve a que já existe). */
  openAccount(account: BankAccount): Promise<BankAccount>;
  getLoan(id: string): Promise<Loan | null>;
  /** Todos os empréstimos da conta, do mais novo ao mais velho. */
  listLoans(accountId: string): Promise<Loan[]>;
  /** Grava o empréstimo `pending`; false se a conta já tem um pendente ou em aberto. */
  createLoan(loan: Loan): Promise<boolean>;
  /** Muda a situação se ainda for `from`, com os campos de `patch`. */
  updateLoan(id: string, from: LoanStatus, patch: Partial<Pick<Loan, 'status' | 'paidAt' | 'paidCents'>>): Promise<boolean>;
  /** Apaga o empréstimo pendente que o ledger recusou. */
  dropLoan(id: string): Promise<void>;
  getInvestment(id: string): Promise<Investment | null>;
  listInvestments(accountId: string): Promise<Investment[]>;
  /** Grava a aplicação `pending`; false se passaria do teto de aplicações da conta. */
  createInvestment(investment: Investment, maxTotalCents: bigint): Promise<boolean>;
  updateInvestment(id: string, from: InvestmentStatus, patch: Partial<Pick<Investment, 'status' | 'redeemedAt' | 'yieldCents'>>): Promise<boolean>;
  dropInvestment(id: string): Promise<void>;
}

export interface LedgerLeg {
  owner_type: 'player' | 'pool' | 'escrow';
  owner_id: string;
  currency: 'THALER';
  amount: string;
}

/** Lança no ledger do economy; devolve o código de erro do ledger, ou null se entrou (ou já tinha entrado). */
export interface BankPayer {
  bankPost(key: string, body: { kind: string; ref_type: string; ref_id: string; legs: LedgerLeg[] }, requestId?: string): Promise<string | null>;
}

// ---------------------------------------------------------------- conta

export function accountNumber(accountId: string) {
  const n = parseInt(createHash('sha256').update(`new-bank:${accountId}`).digest('hex').slice(0, 8), 16) % 1_000_000;
  const digits = n.toString().padStart(6, '0');
  const dv = [...digits].reduce((s, d, i) => s + Number(d) * (i + 2), 0) % 10;
  return `${digits}-${dv}`;
}

export const newAccount = (accountId: string, now: Date): BankAccount => ({ accountId, number: accountNumber(accountId), openedAt: now });

// ---------------------------------------------------------------- reputação

export interface ReputationInput {
  /** Dias desde a abertura da conta. */
  accountDays: number;
  /** Turnos concluídos nos últimos 30 dias, em todos os avatares da conta. */
  shifts30d: number;
  loans: Loan[];
  now: Date;
}

export interface Reputation {
  score: number;
  grade: (typeof GRADES)[number]['grade'];
  limitCents: bigint;
  rateBps: number;
  factors: { label: string; points: number }[];
}

export const isLate = (l: Loan) => !!l.paidAt && l.paidAt > l.dueAt;
export const daysLate = (l: Loan, now: Date) => Math.max(0, Math.ceil(((l.paidAt ?? now).getTime() - l.dueAt.getTime()) / DAY_MS));
export const isDefaulted = (l: Loan, now: Date) => l.status === 'open' && daysLate(l, now) > DEFAULT_AFTER_DAYS;

/** De 0 a 1.000: parte de 500, sobe com o tempo de conta, os turnos e os empréstimos pagos em dia. */
export function reputation(input: ReputationInput): Reputation {
  const { loans, now } = input;
  const onTime = loans.filter((l) => l.status === 'paid' && !isLate(l)).length;
  const late = loans.filter((l) => l.status === 'paid' && isLate(l)).length;
  const defaulted = loans.filter((l) => isDefaulted(l, now)).length;
  const overdue = loans.some((l) => l.status === 'open' && now > l.dueAt && !isDefaulted(l, now));
  const factors = [
    { label: 'Base', points: 500 },
    { label: 'Tempo de conta', points: Math.min(100, Math.floor(input.accountDays) * 2) },
    { label: 'Turnos nos últimos 30 dias', points: Math.min(150, input.shifts30d * 5) },
    { label: 'Empréstimos pagos em dia', points: Math.min(200, onTime * 50) },
    { label: 'Empréstimos pagos com atraso', points: -50 * late },
    { label: 'Empréstimo em atraso', points: overdue ? -100 : 0 },
    { label: 'Calote (mais de 14 dias de atraso)', points: -200 * defaulted },
  ].filter((f) => f.points !== 0 || f.label === 'Base');
  const score = Math.max(0, Math.min(1_000, factors.reduce((s, f) => s + f.points, 0)));
  const g = GRADES.find((x) => score >= x.min)!;
  return { score, grade: g.grade, limitCents: g.limitCents, rateBps: g.rateBps, factors };
}

// ---------------------------------------------------------------- empréstimo

const bps = (cents: bigint, b: number) => (cents * BigInt(b)) / 10_000n;

/** Quanto falta pagar agora: principal + juros + a multa do atraso (2% ao dia sobre o total, até 30%). */
export function loanDue(l: Loan, now: Date) {
  const base = l.principalCents + l.interestCents;
  const fee = bps(base, Math.min(LATE_FEE_CAP_BPS, daysLate(l, now) * LATE_FEE_BPS_PER_DAY));
  return { base, fee, total: base + fee };
}

/** Id determinístico pela chave do cliente: repetir o pedido é o mesmo empréstimo (ou a mesma aplicação). */
export const keyedId = (what: string, accountId: string, clientKey: string) => {
  const h = createHash('sha256').update(`${what}:${accountId}:${clientKey}`).digest('hex');
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-4${h.slice(13, 16)}-8${h.slice(17, 20)}-${h.slice(20, 32)}`;
};

export function planLoan(input: { id: string; account: BankAccount | null; rep: Reputation; amountCents: bigint; hasOpen: boolean }, now: Date): Loan {
  if (!input.account) throw new AppError('no_bank_account', 'Abra a conta no New Bank primeiro.', 409);
  if (input.hasOpen) throw new AppError('loan_open', 'Quite o empréstimo em aberto antes de pedir outro.', 409);
  if (input.rep.limitCents <= 0n) throw new AppError('low_reputation', 'Sua reputação ainda não libera empréstimo: trabalhe e pague em dia para subir.', 409);
  if (input.amountCents < LOAN_MIN_CENTS) throw new AppError('loan_too_small', 'O empréstimo mínimo é de 10 THALER.', 400);
  if (input.amountCents > input.rep.limitCents) throw new AppError('over_limit', 'O valor passa do seu limite de crédito.', 409);
  return {
    id: input.id,
    accountId: input.account.accountId,
    principalCents: input.amountCents,
    rateBps: input.rep.rateBps,
    interestCents: bps(input.amountCents, input.rep.rateBps),
    status: 'pending',
    takenAt: now,
    dueAt: new Date(now.getTime() + LOAN_TERM_DAYS * DAY_MS),
    paidAt: null,
    paidCents: 0n,
  };
}

// ---------------------------------------------------------------- aplicação

export function planInvestment(input: { id: string; account: BankAccount | null; plan: string; amountCents: bigint }, now: Date): Investment {
  if (!input.account) throw new AppError('no_bank_account', 'Abra a conta no New Bank primeiro.', 409);
  if (!(input.plan in PLANS)) throw new AppError('invalid_plan', 'Plano de aplicação desconhecido.', 400);
  if (input.amountCents < INVEST_MIN_CENTS) throw new AppError('investment_too_small', 'A aplicação mínima é de 10 THALER.', 400);
  const p = PLANS[input.plan as Plan];
  return {
    id: input.id,
    accountId: input.account.accountId,
    plan: input.plan as Plan,
    principalCents: input.amountCents,
    rateBps: p.rateBps,
    status: 'pending',
    startedAt: now,
    maturesAt: new Date(now.getTime() + p.days * DAY_MS),
    redeemedAt: null,
    yieldCents: 0n,
  };
}

/** O rendimento do resgate: o do plano no vencimento; antes dele, só o principal volta. */
export const investmentYield = (i: Investment, now: Date) => (now >= i.maturesAt ? bps(i.principalCents, i.rateBps) : 0n);

// ---------------------------------------------------------------- ledger

const player = (accountId: string, cents: bigint): LedgerLeg => ({ owner_type: 'player', owner_id: accountId, currency: 'THALER', amount: cents.toString() });
const pool = (cents: bigint): LedgerLeg => ({ owner_type: 'pool', owner_id: BANK_POOL, currency: 'THALER', amount: cents.toString() });
const escrow = (cents: bigint): LedgerLeg => ({ owner_type: 'escrow', owner_id: BANK_ESCROW, currency: 'THALER', amount: cents.toString() });

const ledgerDown = () => new AppError('ledger_unavailable', 'O ledger não respondeu: tente de novo.', 502);

/** Libera o empréstimo pendente: pool → jogador. Sem dinheiro no pool, desfaz e responde 503. */
export async function settleLoan(deps: { store: BankStore; payer: BankPayer }, l: Loan, requestId?: string): Promise<Loan> {
  if (l.status !== 'pending') return l;
  const error = await deps.payer.bankPost(
    `bank-loan:${l.id}`,
    { kind: 'bank_loan', ref_type: 'bank_loan', ref_id: l.id, legs: [pool(-l.principalCents), player(l.accountId, l.principalCents)] },
    requestId,
  );
  if (error === 'insufficient_funds') {
    await deps.store.dropLoan(l.id);
    throw new AppError('bank_no_funds', 'O New Bank está sem dinheiro para emprestar agora.', 503);
  }
  if (error) throw ledgerDown();
  await deps.store.updateLoan(l.id, 'pending', { status: 'open' });
  return { ...l, status: 'open' };
}

/** Quita o empréstimo inteiro: jogador → pool (principal, juros e multa). */
export async function repayLoan(deps: { store: BankStore; payer: BankPayer }, l: Loan, now: Date, requestId?: string): Promise<Loan> {
  if (l.status === 'paid') return l;
  if (l.status !== 'open') throw new AppError('loan_not_open', 'Este empréstimo ainda não foi liberado.', 409);
  const { total } = loanDue(l, now);
  const error = await deps.payer.bankPost(
    `bank-repay:${l.id}`,
    { kind: 'bank_repay', ref_type: 'bank_loan', ref_id: l.id, legs: [player(l.accountId, -total), pool(total)] },
    requestId,
  );
  if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para quitar o empréstimo.', 409);
  if (error === 'idempotency_conflict') {
    // A quitação já entrou com outro valor (a multa mudou de um dia para o outro): vale a que entrou.
    await deps.store.updateLoan(l.id, 'open', { status: 'paid', paidAt: now, paidCents: total });
    return { ...l, status: 'paid', paidAt: now, paidCents: total };
  }
  if (error) throw ledgerDown();
  await deps.store.updateLoan(l.id, 'open', { status: 'paid', paidAt: now, paidCents: total });
  return { ...l, status: 'paid', paidAt: now, paidCents: total };
}

/** Aplica: jogador → escrow. Sem THALER, desfaz. */
export async function settleInvestment(deps: { store: BankStore; payer: BankPayer }, i: Investment, requestId?: string): Promise<Investment> {
  if (i.status !== 'pending') return i;
  const error = await deps.payer.bankPost(
    `bank-invest:${i.id}`,
    { kind: 'bank_invest', ref_type: 'bank_investment', ref_id: i.id, legs: [player(i.accountId, -i.principalCents), escrow(i.principalCents)] },
    requestId,
  );
  if (error === 'insufficient_funds') {
    await deps.store.dropInvestment(i.id);
    throw new AppError('insufficient_thaler', 'THALER insuficiente para a aplicação.', 409);
  }
  if (error) throw ledgerDown();
  await deps.store.updateInvestment(i.id, 'pending', { status: 'active' });
  return { ...i, status: 'active' };
}

/** Resgata: o principal volta do escrow e, no vencimento, o rendimento sai do pool do banco. */
export async function redeemInvestment(deps: { store: BankStore; payer: BankPayer }, i: Investment, now: Date, requestId?: string): Promise<Investment> {
  if (i.status === 'redeemed') return i;
  if (i.status !== 'active') throw new AppError('investment_not_active', 'Esta aplicação ainda não foi confirmada.', 409);
  const y = investmentYield(i, now);
  const legs = [escrow(-i.principalCents), player(i.accountId, i.principalCents + y)];
  if (y > 0n) legs.push(pool(-y));
  // A chave inclui o rendimento: o resgate antecipado e o do vencimento são lançamentos diferentes.
  const error = await deps.payer.bankPost(`bank-redeem:${i.id}:${y}`, { kind: 'bank_redeem', ref_type: 'bank_investment', ref_id: i.id, legs }, requestId);
  if (error === 'insufficient_funds') throw new AppError('bank_no_funds', 'O New Bank está sem dinheiro para o rendimento agora: tente mais tarde.', 503);
  if (error) throw ledgerDown();
  await deps.store.updateInvestment(i.id, 'active', { status: 'redeemed', redeemedAt: now, yieldCents: y });
  return { ...i, status: 'redeemed', redeemedAt: now, yieldCents: y };
}

// ---------------------------------------------------------------- DTOs

export const accountDto = (a: BankAccount) => ({ number: a.number, opened_at: a.openedAt.toISOString() });

export const reputationDto = (r: Reputation) => ({
  score: r.score,
  grade: r.grade,
  loan_limit: r.limitCents.toString(),
  loan_rate_bps: r.rateBps,
  factors: r.factors,
});

export function loanDto(l: Loan, now: Date) {
  const due = loanDue(l, now);
  return {
    id: l.id,
    status: l.status,
    principal: l.principalCents.toString(),
    rate_bps: l.rateBps,
    interest: l.interestCents.toString(),
    late_fee: l.status === 'paid' ? '0' : due.fee.toString(),
    due_now: l.status === 'paid' ? '0' : due.total.toString(),
    taken_at: l.takenAt.toISOString(),
    due_at: l.dueAt.toISOString(),
    paid_at: l.paidAt?.toISOString() ?? null,
    paid: l.paidCents.toString(),
    late: l.status === 'paid' ? isLate(l) : now > l.dueAt,
    defaulted: isDefaulted(l, now),
    decimals: 2,
  };
}

export const investmentDto = (i: Investment, now: Date) => ({
  id: i.id,
  plan: i.plan,
  label: PLANS[i.plan].label,
  status: i.status,
  principal: i.principalCents.toString(),
  rate_bps: i.rateBps,
  started_at: i.startedAt.toISOString(),
  matures_at: i.maturesAt.toISOString(),
  matured: now >= i.maturesAt,
  yield_now: i.status === 'redeemed' ? i.yieldCents.toString() : investmentYield(i, now).toString(),
  redeemed_at: i.redeemedAt?.toISOString() ?? null,
  decimals: 2,
});

export const bankRules = () => ({
  name: BANK_NAME,
  loan: {
    term_days: LOAN_TERM_DAYS,
    min: LOAN_MIN_CENTS.toString(),
    late_fee_bps_per_day: LATE_FEE_BPS_PER_DAY,
    late_fee_cap_bps: LATE_FEE_CAP_BPS,
    default_after_days: DEFAULT_AFTER_DAYS,
    grades: GRADES.map((g) => ({ grade: g.grade, min_score: g.min, limit: g.limitCents.toString(), rate_bps: g.rateBps })),
  },
  investment: {
    min: INVEST_MIN_CENTS.toString(),
    max_total: INVEST_MAX_TOTAL_CENTS.toString(),
    plans: PLAN_CODES.map((c) => ({ plan: c, label: PLANS[c].label, days: PLANS[c].days, rate_bps: PLANS[c].rateBps })),
  },
  decimals: 2,
});
