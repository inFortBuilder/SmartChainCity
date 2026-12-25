import { AppError, forwardRequestId } from '@scc/shared';

import { type BuildingModelSource, type ModelJob, modelAccount } from '../domain/building-model.js';

/**
 * `GET /api/download.php` do SCC Builder com a chave de servidor (`api_keys.world`
 * no Builder), em nome da conta que enviou o modelo (`X-Account-Id`).
 */
export class HttpBuilderModels implements BuildingModelSource {
  constructor(
    private readonly baseUrl: string,
    private readonly apiKey: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {}

  async fetchModel(b: ModelJob, maxBytes: number, requestId?: string): Promise<Buffer> {
    const url = `${this.baseUrl.replace(/\/$/, '')}/api/download.php?job_id=${encodeURIComponent(b.jobId)}`;
    try {
      const response = await this.fetchFn(url, {
        headers: { 'x-api-key': this.apiKey, 'x-account-id': modelAccount(b), ...forwardRequestId(requestId) },
        signal: AbortSignal.timeout(30_000),
      });
      if (!response.ok || !response.body) {
        await response.body?.cancel();
        throw new AppError('model_unavailable', `O SCC Builder não entregou o modelo (${response.status}).`, 503);
      }
      // Conta enquanto lê: o tamanho anunciado pode faltar.
      const parts: Uint8Array[] = [];
      let size = 0;
      for await (const part of response.body as unknown as AsyncIterable<Uint8Array>) {
        size += part.length;
        if (size > maxBytes) throw new AppError('model_too_large', 'O modelo passa do tamanho permitido.', 502);
        parts.push(part);
      }
      return Buffer.concat(parts, size);
    } catch (error) {
      if (error instanceof AppError) throw error;
      throw new AppError('model_unavailable', 'O SCC Builder não respondeu.', 503);
    }
  }
}
