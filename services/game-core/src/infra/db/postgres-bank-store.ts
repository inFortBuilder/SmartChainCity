import { and, desc, eq, ne, sql } from 'drizzle-orm';
import { drizzle } from 'drizzle-orm/node-postgres';
import type { Pool } from 'pg';

import type { BankAccount, BankStore, Investment, InvestmentStatus, Loan, LoanStatus, Plan } from '../../domain/bank.js';
import { bankAccount, bankInvestment, bankLoan } from './schema.js';

const toLoan = (r: typeof bankLoan.$inferSelect): Loan => ({
  ...r,
  principalCents: BigInt(r.principalCents),
  interestCents: BigInt(r.interestCents),
  paidCents: BigInt(r.paidCents),
  status: r.status as LoanStatus,
});

const toInvestment = (r: typeof bankInvestment.$inferSelect): Investment => ({
  ...r,
  plan: r.plan as Plan,
  principalCents: BigInt(r.principalCents),
  yieldCents: BigInt(r.yieldCents),
  status: r.status as InvestmentStatus,
});

const uniqueViolation = (e: unknown) => {
  const err = e as { code?: string; cause?: { code?: string } };
  return err.code === '23505' || err.cause?.code === '23505';
};

export class PostgresBankStore implements BankStore {
  private readonly db;

  constructor(pool: Pool) {
    this.db = drizzle(pool);
  }

  async getAccount(accountId: string) {
    const [r] = await this.db.select().from(bankAccount).where(eq(bankAccount.accountId, accountId));
    return r ?? null;
  }

  async openAccount(account: BankAccount) {
    await this.db.insert(bankAccount).values(account).onConflictDoNothing();
    return (await this.getAccount(account.accountId))!;
  }

  async getLoan(id: string) {
    const [r] = await this.db.select().from(bankLoan).where(eq(bankLoan.id, id));
    return r ? toLoan(r) : null;
  }

  async listLoans(accountId: string) {
    const rows = await this.db.select().from(bankLoan).where(eq(bankLoan.accountId, accountId)).orderBy(desc(bankLoan.takenAt));
    return rows.map(toLoan);
  }

  async createLoan(loan: Loan) {
    try {
      // O índice único parcial (um pendente ou em aberto por conta) segura dois pedidos juntos.
      const rows = await this.db
        .insert(bankLoan)
        .values({
          ...loan,
          principalCents: loan.principalCents.toString(),
          interestCents: loan.interestCents.toString(),
          paidCents: loan.paidCents.toString(),
        })
        .onConflictDoNothing({ target: bankLoan.id })
        .returning({ id: bankLoan.id });
      return rows.length > 0;
    } catch (e) {
      if (uniqueViolation(e)) return false;
      throw e;
    }
  }

  async updateLoan(id: string, from: LoanStatus, patch: Partial<Pick<Loan, 'status' | 'paidAt' | 'paidCents'>>) {
    const rows = await this.db
      .update(bankLoan)
      .set({ ...patch, paidCents: patch.paidCents?.toString() })
      .where(and(eq(bankLoan.id, id), eq(bankLoan.status, from)))
      .returning({ id: bankLoan.id });
    return rows.length > 0;
  }

  async dropLoan(id: string) {
    await this.db.delete(bankLoan).where(and(eq(bankLoan.id, id), eq(bankLoan.status, 'pending')));
  }

  async getInvestment(id: string) {
    const [r] = await this.db.select().from(bankInvestment).where(eq(bankInvestment.id, id));
    return r ? toInvestment(r) : null;
  }

  async listInvestments(accountId: string) {
    const rows = await this.db.select().from(bankInvestment).where(eq(bankInvestment.accountId, accountId)).orderBy(desc(bankInvestment.startedAt));
    return rows.map(toInvestment);
  }

  async createInvestment(investment: Investment, maxTotalCents: bigint) {
    return this.db.transaction(async (tx) => {
      // Trava a conta: duas aplicações juntas não passam do teto.
      await tx.execute(sql`select pg_advisory_xact_lock(hashtext(${`bank-invest:${investment.accountId}`}))`);
      const [{ total } = { total: '0' }] = await tx
        .select({ total: sql<string>`coalesce(sum(${bankInvestment.principalCents}), 0)::text` })
        .from(bankInvestment)
        .where(and(eq(bankInvestment.accountId, investment.accountId), ne(bankInvestment.status, 'redeemed')));
      if (BigInt(total) + investment.principalCents > maxTotalCents) return false;
      const rows = await tx
        .insert(bankInvestment)
        .values({ ...investment, principalCents: investment.principalCents.toString(), yieldCents: investment.yieldCents.toString() })
        .onConflictDoNothing()
        .returning({ id: bankInvestment.id });
      return rows.length > 0;
    });
  }

  async updateInvestment(id: string, from: InvestmentStatus, patch: Partial<Pick<Investment, 'status' | 'redeemedAt' | 'yieldCents'>>) {
    const rows = await this.db
      .update(bankInvestment)
      .set({ ...patch, yieldCents: patch.yieldCents?.toString() })
      .where(and(eq(bankInvestment.id, id), eq(bankInvestment.status, from)))
      .returning({ id: bankInvestment.id });
    return rows.length > 0;
  }

  async dropInvestment(id: string) {
    await this.db.delete(bankInvestment).where(and(eq(bankInvestment.id, id), eq(bankInvestment.status, 'pending')));
  }
}
