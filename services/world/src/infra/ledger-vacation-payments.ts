import { AppError, forwardRequestId } from '@scc/shared';

import { type VacationHouse, type VacationLease, type VacationPayments, vacationHomeId, vacationLeaseAmount, vacationLeaseSplit } from '../domain/vacation.js';

type Leg = { owner_type: string; owner_id: string; currency: 'THALER'; amount: string };

/** Bairro de férias no ledger do economy, em THALER (centavos). A chave é a compra ou o aluguel: repetir nunca cobra duas vezes. */
export class LedgerVacationPayments implements VacationPayments {
  constructor(
    private readonly baseUrl: string,
    private readonly token: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {}

  async chargePurchase(h: VacationHouse, requestId?: string) {
    await this.post(
      `vacation-house:${h.id}`,
      {
        kind: 'vacation_house',
        ref_type: 'vacation_house',
        ref_id: vacationHomeId(h.city, h.number),
        legs: [
          { owner_type: 'player', owner_id: h.ownerAccountId, currency: 'THALER', amount: `-${h.priceCents}` },
          { owner_type: 'burn', owner_id: 'construction', currency: 'THALER', amount: `${h.priceCents}` },
        ],
      },
      'THALER insuficiente para comprar a casa.',
      requestId,
    );
  }

  async chargeLease(l: VacationLease, requestId?: string) {
    const split = vacationLeaseSplit(l);
    const legs: Leg[] = [{ owner_type: 'player', owner_id: l.tenantAccountId, currency: 'THALER', amount: `-${vacationLeaseAmount(l)}` }];
    if (l.ownerAccountId && split.owner > 0) legs.push({ owner_type: 'player', owner_id: l.ownerAccountId, currency: 'THALER', amount: `${split.owner}` });
    if (split.fee > 0) legs.push({ owner_type: 'burn', owner_id: 'rent', currency: 'THALER', amount: `${split.fee}` });
    await this.post(
      `vacation-lease:${l.id}`,
      { kind: 'vacation_rent', ref_type: 'vacation_house', ref_id: vacationHomeId(l.city, l.number), legs },
      'THALER insuficiente para o aluguel.',
      requestId,
    );
  }

  private async post(key: string, body: { kind: string; ref_type: string; ref_id: string; legs: Leg[] }, broke: string, requestId?: string) {
    let response: Response;
    try {
      response = await this.fetchFn(`${this.baseUrl.replace(/\/$/, '')}/internal/v1/ledger/transactions`, {
        method: 'POST',
        headers: { 'content-type': 'application/json', 'x-service-token': this.token, 'idempotency-key': key, ...forwardRequestId(requestId) },
        body: JSON.stringify(body),
        signal: AbortSignal.timeout(10_000),
      });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
    if (response.ok) return;
    const error = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    if (error?.error?.code === 'insufficient_funds') throw new AppError('insufficient_thaler', broke, 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou o lançamento.', 502);
  }
}
