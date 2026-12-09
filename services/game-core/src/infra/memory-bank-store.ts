import type { BankAccount, BankStore, Investment, InvestmentStatus, Loan, LoanStatus } from '../domain/bank.js';

/** Para testes e desenvolvimento. Uma thread só: cada operação é atômica. */
export class MemoryBankStore implements BankStore {
  private readonly accounts = new Map<string, BankAccount>();
  private readonly loans = new Map<string, Loan>();
  private readonly investments = new Map<string, Investment>();

  async getAccount(accountId: string) {
    const a = this.accounts.get(accountId);
    return a ? { ...a } : null;
  }

  async openAccount(account: BankAccount) {
    if (!this.accounts.has(account.accountId)) this.accounts.set(account.accountId, { ...account });
    return { ...this.accounts.get(account.accountId)! };
  }

  async getLoan(id: string) {
    const l = this.loans.get(id);
    return l ? { ...l } : null;
  }

  async listLoans(accountId: string) {
    return [...this.loans.values()]
      .filter((l) => l.accountId === accountId)
      .sort((a, b) => b.takenAt.getTime() - a.takenAt.getTime())
      .map((l) => ({ ...l }));
  }

  async createLoan(loan: Loan) {
    if (this.loans.has(loan.id)) return false;
    if ([...this.loans.values()].some((l) => l.accountId === loan.accountId && l.status !== 'paid')) return false;
    this.loans.set(loan.id, { ...loan });
    return true;
  }

  async updateLoan(id: string, from: LoanStatus, patch: Partial<Pick<Loan, 'status' | 'paidAt' | 'paidCents'>>) {
    const l = this.loans.get(id);
    if (!l || l.status !== from) return false;
    Object.assign(l, patch);
    return true;
  }

  async dropLoan(id: string) {
    if (this.loans.get(id)?.status === 'pending') this.loans.delete(id);
  }

  async getInvestment(id: string) {
    const i = this.investments.get(id);
    return i ? { ...i } : null;
  }

  async listInvestments(accountId: string) {
    return [...this.investments.values()]
      .filter((i) => i.accountId === accountId)
      .sort((a, b) => b.startedAt.getTime() - a.startedAt.getTime())
      .map((i) => ({ ...i }));
  }

  async createInvestment(investment: Investment, maxTotalCents: bigint) {
    if (this.investments.has(investment.id)) return false;
    const total = [...this.investments.values()]
      .filter((i) => i.accountId === investment.accountId && i.status !== 'redeemed')
      .reduce((s, i) => s + i.principalCents, 0n);
    if (total + investment.principalCents > maxTotalCents) return false;
    this.investments.set(investment.id, { ...investment });
    return true;
  }

  async updateInvestment(id: string, from: InvestmentStatus, patch: Partial<Pick<Investment, 'status' | 'redeemedAt' | 'yieldCents'>>) {
    const i = this.investments.get(id);
    if (!i || i.status !== from) return false;
    Object.assign(i, patch);
    return true;
  }

  async dropInvestment(id: string) {
    if (this.investments.get(id)?.status === 'pending') this.investments.delete(id);
  }
}
