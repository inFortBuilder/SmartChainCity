import { AppError, forwardRequestId } from '@scc/shared';

import { type LotProject, type ProjectPayments, outorgaWei } from '../domain/lot-projects.js';

/**
 * Obra do projeto paramétrico no ledger do economy (ADR-0018): THALER do jogador para a queima
 * (`burn/construction`), como a obra do imóvel. A chave é o projeto: repetir nunca cobra duas vezes.
 */
export class LedgerProjectPayments implements ProjectPayments {
  constructor(
    private readonly baseUrl: string,
    private readonly token: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {}

  async chargeBuild(p: LotProject, requestId?: string) {
    if (p.chargedCents <= 0) return;
    const amount = String(p.chargedCents);
    let response: Response;
    try {
      response = await this.fetchFn(`${this.baseUrl.replace(/\/$/, '')}/internal/v1/ledger/transactions`, {
        method: 'POST',
        headers: {
          'content-type': 'application/json',
          'x-service-token': this.token,
          'idempotency-key': `project-build:${p.id}`,
          ...forwardRequestId(requestId),
        },
        body: JSON.stringify({
          kind: 'project_build',
          ref_type: 'lot_project',
          ref_id: p.id,
          legs: [
            { owner_type: 'player', owner_id: p.accountId, currency: 'THALER', amount: `-${amount}` },
            { owner_type: 'burn', owner_id: 'construction', currency: 'THALER', amount },
          ],
        }),
        signal: AbortSignal.timeout(10_000),
      });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
    if (response.ok) return;
    const body = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    if (body?.error?.code === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para a obra.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou o lançamento.', 502);
  }

  /** Outorga onerosa da obra (fase 2): SCITY do jogador para a Prefeitura (`pool/treasury`), como a do E2.10. */
  async chargeOutorga(p: LotProject, requestId?: string) {
    if (p.outorgaCentiScity <= 0) return;
    const amount = outorgaWei(p.outorgaCentiScity).toString();
    let response: Response;
    try {
      response = await this.fetchFn(`${this.baseUrl.replace(/\/$/, '')}/internal/v1/ledger/transactions`, {
        method: 'POST',
        headers: {
          'content-type': 'application/json',
          'x-service-token': this.token,
          'idempotency-key': `project-outorga:${p.id}`,
          ...forwardRequestId(requestId),
        },
        body: JSON.stringify({
          kind: 'project_outorga',
          ref_type: 'lot_project',
          ref_id: p.id,
          legs: [
            { owner_type: 'player', owner_id: p.accountId, currency: 'SCITY', amount: `-${amount}` },
            { owner_type: 'pool', owner_id: 'treasury', currency: 'SCITY', amount },
          ],
        }),
        signal: AbortSignal.timeout(10_000),
      });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
    if (response.ok) return;
    const body = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    if (body?.error?.code === 'insufficient_funds') throw new AppError('insufficient_scity', 'SCITY insuficiente para a outorga onerosa.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou o lançamento.', 502);
  }
}
