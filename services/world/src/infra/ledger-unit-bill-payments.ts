import { AppError, forwardRequestId } from '@scc/shared';

import { type UnitBill, type UnitBillPayments, unitBillTotal } from '../domain/unit-fees.js';

/**
 * IPTU e condomínio das unidades no ledger do economy: THALER de quem controla a unidade para a queima
 * (`burn/tax` no IPTU, `burn/condo` no condomínio). A chave leva a conta e o total, como nos impostos dos lotes.
 */
export class LedgerUnitBillPayments implements UnitBillPayments {
  constructor(
    private readonly baseUrl: string,
    private readonly token: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {}

  async pay(bill: UnitBill, requestId?: string) {
    const amount = String(unitBillTotal(bill));
    const iptu = bill.kind === 'iptu';
    let response: Response;
    try {
      response = await this.fetchFn(`${this.baseUrl.replace(/\/$/, '')}/internal/v1/ledger/transactions`, {
        method: 'POST',
        headers: {
          'content-type': 'application/json',
          'x-service-token': this.token,
          'idempotency-key': `unit-bill:${bill.id}:${amount}`,
          ...forwardRequestId(requestId),
        },
        body: JSON.stringify({
          kind: iptu ? 'tax_iptu_unit' : 'condo_fee',
          ref_type: 'unit_bill',
          ref_id: bill.id,
          legs: [
            { owner_type: 'player', owner_id: bill.accountId, currency: 'THALER', amount: `-${amount}` },
            { owner_type: 'burn', owner_id: iptu ? 'tax' : 'condo', currency: 'THALER', amount },
          ],
        }),
        signal: AbortSignal.timeout(10_000),
      });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
    if (response.ok) return;
    const body = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    if (body?.error?.code === 'insufficient_funds') {
      throw new AppError('insufficient_thaler', `THALER insuficiente para o ${iptu ? 'IPTU' : 'condomínio'} da unidade.`, 409);
    }
    throw new AppError('ledger_unavailable', 'O ledger recusou o lançamento.', 502);
  }
}
