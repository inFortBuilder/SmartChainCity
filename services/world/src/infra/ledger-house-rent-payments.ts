import { AppError, forwardRequestId } from '@scc/shared';

import { type HouseLease, type HouseRentPayments, houseLeaseAmount, houseLeaseSplit } from '../domain/house-rent.js';

type Leg = { owner_type: string; owner_id: string; currency: 'THALER'; amount: string };

/** Aluguel das casas no ledger do economy, em THALER (centavos). A chave é o aluguel: repetir nunca cobra duas vezes. */
export class LedgerHouseRentPayments implements HouseRentPayments {
  constructor(
    private readonly baseUrl: string,
    private readonly token: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {}

  async chargeLease(l: HouseLease, requestId?: string) {
    const amount = houseLeaseAmount(l);
    const split = houseLeaseSplit(amount);
    const legs: Leg[] = [
      { owner_type: 'player', owner_id: l.tenantAccountId, currency: 'THALER', amount: `-${amount}` },
      { owner_type: 'player', owner_id: l.ownerAccountId, currency: 'THALER', amount: `${split.owner}` },
    ];
    if (split.fee > 0) legs.push({ owner_type: 'burn', owner_id: 'rent', currency: 'THALER', amount: `${split.fee}` });
    let response: Response;
    try {
      response = await this.fetchFn(`${this.baseUrl.replace(/\/$/, '')}/internal/v1/ledger/transactions`, {
        method: 'POST',
        headers: {
          'content-type': 'application/json',
          'x-service-token': this.token,
          'idempotency-key': `house-lease:${l.id}`,
          ...forwardRequestId(requestId),
        },
        body: JSON.stringify({ kind: 'house_rent', ref_type: 'property', ref_id: l.propertyId, legs }),
        signal: AbortSignal.timeout(10_000),
      });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
    if (response.ok) return;
    const body = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    if (body?.error?.code === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para o aluguel.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou o lançamento.', 502);
  }
}
