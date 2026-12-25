import { createHash, randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

import type { Building } from './buildings.js';
import { isProjectBuilding } from './lot-projects.js';
import type { Unit, UnitLease, UnitSale } from './units.js';

/**
 * Remoção de um prédio de construtor pela Prefeitura (E3.12), depois de uma denúncia. O prédio sai da cidade, o
 * lote fica livre e o dinheiro volta:
 *
 * - construtor: metade da outorga paga em SCITY, da Prefeitura (`pool/treasury`);
 * - dono de unidade: o preço que ele pagou por ela;
 * - inquilino: os dias que faltam do aluguel.
 *
 * As unidades e os aluguéis saem primeiro do saldo do construtor; o que faltar, da Prefeitura.
 *
 * As devoluções são gravadas na mesma transação da remoção e pagas em seguida; as que não passarem (ledger fora,
 * Prefeitura sem saldo) ficam pendentes e o job tenta de novo. Cada uma tem uma chave só no ledger, com qualquer
 * divisão entre construtor e Prefeitura: repetir nunca paga duas vezes.
 *
 * PREMISSAS: o dia do aluguel já começado também volta; o que o construtor pagaria a ele mesmo não é lançado; as
 * taxas queimadas não voltam da queima; contas de IPTU e condomínio vencidas antes continuam devidas; prédio de
 * projeto (ADR-0018) não é removido, porque só usa peças do kit; o BuildingNFT já emitido fica na carteira e só o
 * dono o demole no contrato.
 */
const DAY_MS = 24 * 3_600_000;
/** Quantas devoluções a própria remoção paga; o resto fica para o job. */
const PAY_NOW = 50;

export type RefundKind = 'outorga' | 'unit' | 'lease';

export interface BuildingRefund {
  id: string;
  buildingId: string;
  kind: RefundKind;
  /** A venda ou o aluguel devolvido; na outorga, o prédio. */
  refId: string;
  unitId: string | null;
  payeeAccountId: string;
  builderAccountId: string;
  currency: 'THALER' | 'SCITY';
  /** Em centavos (THALER) ou wei (SCITY). */
  amount: bigint;
  /** A parte que sai do construtor, na última tentativa; o resto é da Prefeitura. */
  fromBuilder: bigint;
  status: 'pending' | 'paid';
  createdAt: Date;
  triedAt: Date | null;
  paidAt: Date | null;
}

export interface RemovalSnapshot {
  building: Building;
  units: Unit[];
  /** As vendas pagas das unidades. */
  sales: UnitSale[];
  /** Os aluguéis pagos que ainda não acabaram. */
  leases: UnitLease[];
  /** Vendas e aluguéis com o pagamento em andamento. */
  pending: number;
}

/** Uma devolução para quem recebe: de que prédio e unidade, e o motivo da remoção. */
export interface AccountRefund {
  refund: BuildingRefund;
  building: Building;
  unit: Unit | null;
}

export interface RemovalStore {
  snapshot(buildingId: string, now: Date): Promise<RemovalSnapshot | null>;
  /**
   * Remove numa transação, com o prédio e as unidades travados: `plan` recebe a situação do momento e devolve as
   * devoluções (ou recusa). Tira as ofertas, encerra os aluguéis e fecha as denúncias.
   */
  remove(buildingId: string, note: string, now: Date, plan: (s: RemovalSnapshot) => BuildingRefund[]): Promise<BuildingRefund[] | null>;
  removedBuildings(limit: number): Promise<Building[]>;
  refundsOf(buildingId: string): Promise<BuildingRefund[]>;
  refundsTo(accountId: string, limit: number): Promise<AccountRefund[]>;
  /** As pendentes, primeiro as que esperam há mais tempo por uma tentativa. */
  pendingRefunds(limit: number): Promise<BuildingRefund[]>;
  setTry(id: string, fromBuilder: bigint, at: Date): Promise<void>;
  markPaid(id: string, fromBuilder: bigint, at: Date): Promise<void>;
}

export interface RefundPayments {
  thalerOf(owner: { type: 'player' | 'pool'; id: string }): Promise<bigint>;
  /**
   * Paga com a divisão pedida. `already_paid` se a chave já foi usada com outra divisão: o dinheiro já chegou.
   * Erros: `refund_no_funds` (409) e `ledger_unavailable` (502).
   */
  payRefund(r: BuildingRefund, fromBuilder: bigint, requestId?: string): Promise<'paid' | 'already_paid'>;
}

/** Os dias que voltam: do aluguel em curso, os que faltam, com o de hoje; do que ainda não começou, todos. */
export function leaseDaysLeft(l: Pick<UnitLease, 'startsAt' | 'endsAt' | 'days'>, now: Date) {
  const from = Math.max(now.getTime(), l.startsAt.getTime());
  return Math.min(l.days, Math.max(0, Math.ceil((l.endsAt.getTime() - from) / DAY_MS)));
}

/** As devoluções de um prédio, na ordem em que são pagas: outorga, unidades e aluguéis. */
export function planRefunds(s: RemovalSnapshot, now: Date): BuildingRefund[] {
  const b = s.building;
  const out: BuildingRefund[] = [];
  const add = (kind: RefundKind, refId: string, unitId: string | null, payee: string, amount: bigint) => {
    // O construtor não paga a ele mesmo.
    if (amount <= 0n || (kind !== 'outorga' && payee === b.ownerAccountId)) return;
    out.push({
      id: randomUUID(), buildingId: b.id, kind, refId, unitId, payeeAccountId: payee, builderAccountId: b.ownerAccountId,
      currency: kind === 'outorga' ? 'SCITY' : 'THALER', amount, fromBuilder: 0n, status: 'pending', createdAt: now, triedAt: null, paidAt: null,
    });
  };
  add('outorga', b.id, null, b.ownerAccountId, b.outorgaWei / 2n);
  for (const u of s.units) {
    if (!u.ownerAccountId) continue;
    // A compra que fez dele o dono: a última paga da unidade.
    const sale = s.sales
      .filter((x) => x.unitId === u.id && x.buyerAccountId === u.ownerAccountId)
      .sort((x, y) => y.createdAt.getTime() - x.createdAt.getTime())[0];
    if (sale) add('unit', sale.id, u.id, u.ownerAccountId, BigInt(sale.priceCents));
  }
  for (const l of s.leases) add('lease', l.id, l.unitId, l.tenantAccountId, BigInt(l.centsPerDay * leaseDaysLeft(l, now)));
  return out;
}

/** Impressão digital da simulação: a remoção só vale para o que o moderador viu. */
export const quoteId = (refunds: BuildingRefund[]) =>
  createHash('sha256')
    .update(refunds.map((r) => `${r.kind}:${r.refId}:${r.payeeAccountId}:${r.amount}`).sort().join('|'))
    .digest('hex')
    .slice(0, 32);

export const sumThaler = (refunds: BuildingRefund[]) => refunds.reduce((s, r) => (r.currency === 'THALER' ? s + r.amount : s), 0n);

function assertRemovable(s: RemovalSnapshot | null): asserts s is RemovalSnapshot {
  if (!s || s.building.status !== 'approved') throw new AppError('not_found', 'Prédio não encontrado.', 404);
  if (isProjectBuilding(s.building)) {
    throw new AppError('project_building', 'Este prédio é um projeto do jogador, feito só com peças do jogo: não há o que remover.', 409);
  }
}

export interface RemovalQuote {
  quoteId: string;
  building: Building;
  units: Unit[];
  refunds: BuildingRefund[];
  pending: number;
  /** Quanto do THALER sai de cada um agora, e o saldo da Prefeitura; `null` se o ledger não respondeu. */
  funding: { fromBuilder: bigint; fromTreasury: bigint; treasury: bigint } | null;
}

/** Simula: mostra quem recebe e quanto, sem mudar nada. */
export async function quoteRemoval(store: RemovalStore, payments: RefundPayments, buildingId: string, now: Date): Promise<RemovalQuote> {
  const s = await store.snapshot(buildingId, now);
  assertRemovable(s);
  const refunds = planRefunds(s, now);
  const due = sumThaler(refunds);
  let funding: RemovalQuote['funding'] = null;
  try {
    const [builder, treasury] = await Promise.all([
      payments.thalerOf({ type: 'player', id: s.building.ownerAccountId }),
      payments.thalerOf({ type: 'pool', id: 'treasury' }),
    ]);
    const fromBuilder = builder < due ? builder : due;
    funding = { fromBuilder, fromTreasury: due - fromBuilder, treasury };
  } catch (error) {
    if (!(error instanceof AppError)) throw error;
  }
  return { quoteId: quoteId(refunds), building: s.building, units: s.units, refunds, pending: s.pending, funding };
}

async function payOne(store: RemovalStore, payments: RefundPayments, r: BuildingRefund, now: Date, requestId?: string) {
  let part = 0n;
  if (r.currency === 'THALER') {
    const balance = await payments.thalerOf({ type: 'player', id: r.builderAccountId });
    part = balance < r.amount ? balance : r.amount;
  }
  await store.setTry(r.id, part, now);
  const result = await payments.payRefund(r, part, requestId);
  // Já paga com outra divisão: a que valeu é a da tentativa anterior.
  await store.markPaid(r.id, result === 'already_paid' ? r.fromBuilder : part, now);
}

/** Paga as devoluções; as que não passarem ficam pendentes para a próxima rodada. */
export async function payRefunds(store: RemovalStore, payments: RefundPayments, refunds: BuildingRefund[], now: Date, requestId?: string) {
  let paid = 0;
  for (const r of refunds) {
    try {
      await payOne(store, payments, r, now, requestId);
      paid++;
    } catch (error) {
      if (!(error instanceof AppError)) throw error;
      // Sem ledger, as outras também não passam.
      if (error.code === 'ledger_unavailable') break;
      await store.setTry(r.id, r.fromBuilder, now);
    }
  }
  return paid;
}

/** Job: tenta de novo as devoluções pendentes. */
export const settleRefunds = async (store: RemovalStore, payments: RefundPayments, now: Date) =>
  payRefunds(store, payments, await store.pendingRefunds(100), now);

export async function removeBuilding(
  store: RemovalStore,
  payments: RefundPayments,
  input: { buildingId: string; note: string; quoteId: string },
  now: Date,
  requestId?: string,
): Promise<{ building: Building; refunds: BuildingRefund[] }> {
  const refunds = await store.remove(input.buildingId, input.note, now, (s) => {
    assertRemovable(s);
    if (s.pending) throw new AppError('units_busy', 'Há uma compra ou um aluguel sendo pago neste prédio. Tente de novo em um minuto.', 409);
    const plan = planRefunds(s, now);
    if (quoteId(plan) !== input.quoteId) throw new AppError('quote_changed', 'As devoluções mudaram desde a simulação. Simule de novo.', 409);
    return plan;
  });
  if (!refunds) throw new AppError('not_found', 'Prédio não encontrado.', 404);
  await payRefunds(store, payments, refunds.slice(0, PAY_NOW), now, requestId);
  const s = (await store.snapshot(input.buildingId, now))!;
  return { building: s.building, refunds: await store.refundsOf(input.buildingId) };
}
