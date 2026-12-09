// Rotas do New Bank (domain/bank.ts): a conta, a reputação, o empréstimo e a aplicação. Tudo é da conta do jogador.
import { AppError } from '@scc/shared';
import type { FastifyInstance, FastifyRequest } from 'fastify';
import { z } from 'zod';

import {
  type BankPayer,
  type BankStore,
  INVEST_MAX_TOTAL_CENTS,
  PLAN_CODES,
  accountDto,
  bankRules,
  investmentDto,
  keyedId,
  loanDto,
  newAccount,
  planInvestment,
  planLoan,
  redeemInvestment,
  repayLoan,
  reputation,
  reputationDto,
  settleInvestment,
  settleLoan,
} from './domain/bank.js';

const DAY_MS = 24 * 60 * 60_000;
const uuid = z.uuid();
/** Valor em centavos de THALER (texto ou número inteiro). */
const cents = z.union([z.string().regex(/^\d{1,12}$/), z.number().int().nonnegative()]).transform((v) => BigInt(v));

export interface BankDeps {
  store: BankStore;
  payer: BankPayer;
  /** Turnos concluídos da conta desde `since` (todos os avatares). */
  shiftsSince(accountId: string, since: Date): Promise<number>;
}

export function registerBank(app: FastifyInstance, deps: BankDeps | null, player: (r: FastifyRequest) => Promise<string>, now: () => Date) {
  const on = () => {
    if (!deps) throw new AppError('bank_disabled', 'O New Bank está fechado.', 503);
    return deps;
  };
  const clientKey = (request: FastifyRequest) => {
    const k = request.headers['idempotency-key'];
    if (typeof k !== 'string' || !/^[\w.:-]{8,128}$/.test(k)) throw new AppError('idempotency_key_required', 'Envie a Idempotency-Key (8 a 128 caracteres).', 400);
    return k;
  };

  /** A reputação de agora: tempo de conta, turnos dos últimos 30 dias e o histórico de empréstimos. */
  const reputationOf = async (b: BankDeps, accountId: string, at: Date) => {
    const account = await b.store.getAccount(accountId);
    const loans = await b.store.listLoans(accountId);
    const shifts30d = await b.shiftsSince(accountId, new Date(at.getTime() - 30 * DAY_MS));
    const accountDays = account ? (at.getTime() - account.openedAt.getTime()) / DAY_MS : 0;
    return { account, loans, rep: reputation({ accountDays, shifts30d, loans, now: at }) };
  };

  app.get('/v1/bank/rules', async () => bankRules());

  // O resumo do app: a conta, a reputação, o empréstimo em aberto, os últimos empréstimos e as aplicações.
  app.get('/v1/bank', async (request) => {
    const b = on();
    const accountId = await player(request);
    const at = now();
    const { account, loans, rep } = await reputationOf(b, accountId, at);
    const investments = await b.store.listInvestments(accountId);
    const open = loans.find((l) => l.status !== 'paid');
    return {
      bank: { name: bankRules().name },
      account: account ? accountDto(account) : null,
      reputation: reputationDto(rep),
      loan: open ? loanDto(open, at) : null,
      loans: loans.slice(0, 10).map((l) => loanDto(l, at)),
      investments: investments.filter((i) => i.status !== 'pending').slice(0, 20).map((i) => investmentDto(i, at)),
    };
  });

  // Abre a conta (repetir devolve a mesma).
  app.post('/v1/bank/account', async (request, reply) => {
    const b = on();
    const accountId = await player(request);
    const account = await b.store.openAccount(newAccount(accountId, now()));
    return reply.status(201).send({ account: accountDto(account) });
  });

  // Pede o empréstimo {amount} (centavos de THALER), até o limite da reputação. Idempotency-Key obrigatória.
  app.post('/v1/bank/loans', async (request, reply) => {
    const b = on();
    const accountId = await player(request);
    const { amount } = z.object({ amount: cents }).parse(request.body);
    const id = keyedId('bank-loan', accountId, clientKey(request));
    const at = now();
    let loan = await b.store.getLoan(id);
    if (!loan) {
      const { account, loans, rep } = await reputationOf(b, accountId, at);
      const planned = planLoan({ id, account, rep, amountCents: amount, hasOpen: loans.some((l) => l.status !== 'paid') }, at);
      if (!(await b.store.createLoan(planned))) {
        loan = await b.store.getLoan(id);
        if (!loan) throw new AppError('loan_open', 'Quite o empréstimo em aberto antes de pedir outro.', 409);
      } else loan = planned;
    }
    loan = await settleLoan(b, loan, request.id);
    return reply.status(201).send({ loan: loanDto(loan, now()) });
  });

  // Quita o empréstimo inteiro (principal, juros e a multa do atraso).
  app.post('/v1/bank/loans/:id/repay', async (request) => {
    const b = on();
    const accountId = await player(request);
    const { id } = z.object({ id: uuid }).parse(request.params);
    const loan = await b.store.getLoan(id);
    if (!loan || loan.accountId !== accountId) throw new AppError('not_found', 'Empréstimo não encontrado.', 404);
    const at = now();
    const paid = await repayLoan(b, loan, at, request.id);
    return { loan: loanDto(paid, at) };
  });

  // Aplica {plan, amount}: o principal fica guardado até o resgate. Idempotency-Key obrigatória.
  app.post('/v1/bank/investments', async (request, reply) => {
    const b = on();
    const accountId = await player(request);
    const body = z.object({ plan: z.enum(PLAN_CODES as [string, ...string[]]), amount: cents }).parse(request.body);
    const id = keyedId('bank-invest', accountId, clientKey(request));
    const at = now();
    let inv = await b.store.getInvestment(id);
    if (!inv) {
      const planned = planInvestment({ id, account: await b.store.getAccount(accountId), plan: body.plan, amountCents: body.amount }, at);
      if (!(await b.store.createInvestment(planned, INVEST_MAX_TOTAL_CENTS))) {
        inv = await b.store.getInvestment(id);
        if (!inv) throw new AppError('investment_limit', 'Passa do teto de 1.000 THALER aplicados por conta.', 409);
      } else inv = planned;
    }
    inv = await settleInvestment(b, inv, request.id);
    return reply.status(201).send({ investment: investmentDto(inv, now()) });
  });

  // Resgata: no vencimento, com o rendimento; antes, só o principal.
  app.post('/v1/bank/investments/:id/redeem', async (request) => {
    const b = on();
    const accountId = await player(request);
    const { id } = z.object({ id: uuid }).parse(request.params);
    const inv = await b.store.getInvestment(id);
    if (!inv || inv.accountId !== accountId) throw new AppError('not_found', 'Aplicação não encontrada.', 404);
    const at = now();
    const done = await redeemInvestment(b, inv, at, request.id);
    return { investment: investmentDto(done, at) };
  });
}
