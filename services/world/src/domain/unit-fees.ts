import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

import { type Unit, controllerOf } from './units.js';

/**
 * IPTU por unidade e condomínio dos prédios de construtores (doc 13 §4, E3.11). Cobrados em THALER, de quem
 * controla a unidade (o dono, ou o construtor enquanto ela não foi vendida), por débito automático no job
 * `tax.charge`, como os impostos dos lotes (taxes.ts).
 *
 * - IPTU da unidade: pela área, a cada 182 dias desde que as unidades foram geradas (o prédio já tem alvará).
 *   O lote do prédio não paga IPTU de casa: o imposto fica nas unidades. Vai para a queima (`burn/tax`).
 * - Condomínio: pela área, a cada 30 dias, para as áreas comuns que o jogo mantém. Vai para a queima
 *   (`burn/condo`). A unidade alugada continua no nome do dono: o inquilino só paga o aluguel.
 * - Inadimplência, igual à do lote: sem saldo, a conta recebe multa de 10% uma vez; com conta vencida há mais de
 *   90 dias, a unidade não vai à venda nem para alugar, nem é comprada, até pagar.
 *
 * PREMISSAS (sem fonte no GDD; doc 11): IPTU de 0,50 THALER/m² por 182 dias, condomínio de 0,20 THALER/m² por
 * 30 dias, mínimo de 5 THALER cada; multa de 10% e bloqueio depois de 90 dias (os mesmos dos lotes).
 */
export const UNIT_IPTU_PERIOD_DAYS = 182;
export const UNIT_IPTU_CENTS_PER_M2 = 50;
export const CONDO_PERIOD_DAYS = 30;
export const CONDO_CENTS_PER_M2 = 20;
export const UNIT_FEE_MIN_CENTS = 5_00;
export const UNIT_FINE_SHARE = 0.1;
export const UNIT_DEFAULT_AFTER_DAYS = 90;
const DAY_MS = 24 * 3_600_000;

export type UnitBillKind = 'iptu' | 'condominio';
export type UnitBillStatus = 'pending' | 'paid';

export interface UnitBill {
  id: string;
  unitId: string;
  buildingId: string;
  city: string;
  lotId: number;
  accountId: string;
  kind: UnitBillKind;
  /** Número do período (1, 2, 3…), contado da geração das unidades. */
  period: number;
  amountCents: number;
  fineCents: number;
  dueAt: Date;
  status: UnitBillStatus;
  paidAt: Date | null;
  createdAt: Date;
}

export interface UnitBillStore {
  /** Cria as contas que faltam; as que já existem (mesma unidade, tipo e período) ficam como estão. */
  upsertBills(bills: UnitBill[]): Promise<number>;
  pendingBills(accountId?: string): Promise<UnitBill[]>;
  billsOf(accountId: string, limit: number): Promise<UnitBill[]>;
  /** Multa uma vez só (`fineCents` sai de 0). */
  setFine(id: string, fineCents: number): Promise<void>;
  markPaid(id: string, at: Date): Promise<void>;
  /** A unidade tem conta vencida há mais de `UNIT_DEFAULT_AFTER_DAYS`? */
  inDefault(unitId: string, now: Date): Promise<boolean>;
}

export interface UnitBillPayments {
  /** THALER de quem controla a unidade para a queima. Idempotente pela conta e pelo total. */
  pay(bill: UnitBill, requestId?: string): Promise<void>;
}

const addDays = (d: Date, days: number) => new Date(d.getTime() + days * DAY_MS);

/** Valor de um período: a área × o preço por m², com o mínimo. */
export const unitFeeCents = (kind: UnitBillKind, areaM2: number) =>
  Math.max(UNIT_FEE_MIN_CENTS, Math.round(areaM2 * (kind === 'iptu' ? UNIT_IPTU_CENTS_PER_M2 : CONDO_CENTS_PER_M2)));

/** As contas devidas de uma unidade até `now`, no nome de quem a controla agora. */
export function unitBillsDue(u: Unit, now: Date): Omit<UnitBill, 'id' | 'createdAt'>[] {
  const out: Omit<UnitBill, 'id' | 'createdAt'>[] = [];
  const base = {
    unitId: u.id,
    buildingId: u.buildingId,
    city: u.city,
    lotId: u.lotId,
    accountId: controllerOf(u),
    fineCents: 0,
    status: 'pending' as const,
    paidAt: null,
  };
  for (const [kind, days] of [['iptu', UNIT_IPTU_PERIOD_DAYS], ['condominio', CONDO_PERIOD_DAYS]] as const) {
    for (let n = 1; ; n++) {
      const dueAt = addDays(u.createdAt, n * days);
      if (dueAt > now) break;
      out.push({ ...base, kind, period: n, amountCents: unitFeeCents(kind, u.areaM2), dueAt });
    }
  }
  return out;
}

export const unitBillTotal = (b: UnitBill) => b.amountCents + b.fineCents;

/** Tenta pagar; sem saldo, aplica a multa (uma vez) e deixa pendente. */
async function tryPay(store: UnitBillStore, payments: UnitBillPayments, bill: UnitBill, now: Date, requestId?: string) {
  try {
    await payments.pay(bill, requestId);
    await store.markPaid(bill.id, now);
    return true;
  } catch (error) {
    if (error instanceof AppError && error.code === 'insufficient_thaler') {
      if (bill.fineCents === 0) await store.setFine(bill.id, Math.ceil(bill.amountCents * UNIT_FINE_SHARE));
      return false;
    }
    throw error;
  }
}

/** Job: gera as contas vencidas de todas as unidades e tenta pagar as pendentes. Repetir não cobra em dobro. */
export async function chargeUnitFees(
  units: { allUnits(): Promise<Unit[]> },
  store: UnitBillStore,
  payments: UnitBillPayments,
  now: Date,
): Promise<{ created: number; paid: number; unpaid: number }> {
  const bills: UnitBill[] = [];
  for (const u of await units.allUnits()) {
    for (const b of unitBillsDue(u, now)) bills.push({ ...b, id: randomUUID(), createdAt: now });
  }
  const created = bills.length ? await store.upsertBills(bills) : 0;
  let paid = 0;
  let unpaid = 0;
  for (const bill of await store.pendingBills()) {
    try {
      if (await tryPay(store, payments, bill, now)) paid++;
      else unpaid++;
    } catch {
      unpaid++; // ledger fora: tenta de novo na próxima rodada
    }
  }
  return { created, paid, unpaid };
}

/** O jogador paga agora o que deve das unidades. */
export async function payMyUnitFees(store: UnitBillStore, payments: UnitBillPayments, accountId: string, now: Date, requestId?: string) {
  const pending = await store.pendingBills(accountId);
  let paid = 0;
  for (const bill of pending) {
    if (await tryPay(store, payments, bill, now, requestId)) paid++;
  }
  return { paid, unpaid: pending.length - paid };
}

/** Unidade com conta vencida há mais de 90 dias não vai à venda nem para alugar. */
export async function assertUnitNotInDefault(store: UnitBillStore | null, unitId: string, now: Date) {
  if (store && (await store.inDefault(unitId, now))) {
    throw new AppError('unit_tax_default', 'Esta unidade tem IPTU ou condomínio vencido há mais de 90 dias. Pague para liberar.', 409);
  }
}

export const unitBillDto = (b: UnitBill, now: Date) => ({
  id: b.id,
  unit_id: b.unitId,
  building_id: b.buildingId,
  city: b.city,
  lot_id: b.lotId,
  kind: b.kind,
  period: b.period,
  amount_cents: b.amountCents,
  fine_cents: b.fineCents,
  total_cents: unitBillTotal(b),
  due_at: b.dueAt.toISOString(),
  status: b.status,
  paid_at: b.paidAt?.toISOString() ?? null,
  overdue_days: b.status === 'pending' ? Math.max(0, Math.floor((now.getTime() - b.dueAt.getTime()) / DAY_MS)) : 0,
});
