import { AppError, forwardRequestId } from '@scc/shared';

import type { BuildingRefund, RefundPayments } from '../domain/removals.js';

type Leg = { owner_type: string; owner_id: string; currency: string; amount: string };

/**
 * Devoluções da remoção de um prédio no ledger do economy. A chave é a devolução, sem a divisão: se ela já foi
 * paga com outra divisão, o ledger recusa com `idempotency_conflict`, e isso quer dizer "já paga".
 */
export class LedgerRefundPayments implements RefundPayments {
  private readonly base: string;

  constructor(
    baseUrl: string,
    private readonly token: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {
    this.base = baseUrl.replace(/\/$/, '');
  }

  private async send(path: string, init: RequestInit) {
    try {
      return await this.fetchFn(`${this.base}${path}`, { ...init, signal: AbortSignal.timeout(10_000) });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
  }

  async thalerOf(owner: { type: 'player' | 'pool'; id: string }) {
    const r = await this.send(`/internal/v1/ledger/balances/${owner.type}/${owner.id}`, { headers: { 'x-service-token': this.token } });
    const body = (await r.json().catch(() => null)) as { balances?: { currency: string; amount: string }[] } | null;
    if (!r.ok || !body?.balances) throw new AppError('ledger_unavailable', 'O ledger não informou o saldo.', 502);
    return BigInt(body.balances.find((b) => b.currency === 'THALER')?.amount ?? '0');
  }

  async payRefund(r: BuildingRefund, fromBuilder: bigint, requestId?: string) {
    const leg = (owner_type: string, owner_id: string, amount: bigint): Leg => ({ owner_type, owner_id, currency: r.currency, amount: `${amount}` });
    const legs = [leg('player', r.payeeAccountId, r.amount)];
    if (fromBuilder > 0n) legs.push(leg('player', r.builderAccountId, -fromBuilder));
    if (r.amount > fromBuilder) legs.push(leg('pool', 'treasury', fromBuilder - r.amount));
    const response = await this.send('/internal/v1/ledger/transactions', {
      method: 'POST',
      headers: {
        'content-type': 'application/json',
        'x-service-token': this.token,
        'idempotency-key': `building-refund:${r.id}`,
        ...forwardRequestId(requestId),
      },
      body: JSON.stringify({ kind: `building_refund_${r.kind}`, ref_type: 'building', ref_id: r.buildingId, legs }),
    });
    if (response.ok) return 'paid' as const;
    const body = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    if (body?.error?.code === 'idempotency_conflict') return 'already_paid' as const;
    if (body?.error?.code === 'insufficient_funds') throw new AppError('refund_no_funds', 'A Prefeitura está sem saldo para esta devolução.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou o lançamento.', 502);
  }
}
