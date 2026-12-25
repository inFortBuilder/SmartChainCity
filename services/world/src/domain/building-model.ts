import { createHash } from 'node:crypto';

import { AppError } from '@scc/shared';

import type { Building, BuildingStore } from './buildings.js';
import { isProjectBuilding } from './lot-projects.js';

/**
 * O modelo 3D (GLB) do prédio de construtor, para o jogo desenhar na cidade.
 *
 * O arquivo mora no SCC Builder, que só o entrega ao dono. O world busca com a
 * própria chave e repassa a todos, mas só o prédio com alvará e só os bytes que
 * passaram pela validação: o SHA-256 precisa ser o gravado no envio (o mesmo
 * `modelHash` do BuildingNFT).
 */
export interface BuildingModelSource {
  /** O GLB convertido do job, em nome da conta que o enviou. */
  fetchModel(b: ModelJob, maxBytes: number, requestId?: string): Promise<Buffer>;
}

export type ModelJob = Pick<Building, 'jobId' | 'ownerAccountId' | 'artifacts'>;

/**
 * A conta dona do job no Builder. É quem enviou o modelo, e não quem tem o
 * prédio hoje (o prédio pode mudar de dono): ela está na chave do arquivo,
 * `<prefixo>/<conta>/<modelo>/v<n>/modelo.glb`.
 */
export const modelAccount = (b: ModelJob) => b.artifacts.glb?.split('/').at(-4) || b.ownerAccountId;

export const MAX_MODEL_BYTES = 64 * 1024 * 1024; // PREMISSA
export const MODEL_CACHE_BYTES = 128 * 1024 * 1024; // PREMISSA

/** Tem um modelo para baixar? (O prédio do projeto é desenhado pelo projeto; os antigos não têm o hash; a Prefeitura pode esconder.) */
export const hasModel = (b: Building) => b.status === 'approved' && !isProjectBuilding(b) && b.modelSha256 !== null && !b.modelHiddenAt;

export class BuildingModels {
  /** Os últimos usados ficam no fim: o primeiro da lista é o que sai quando falta espaço. */
  private readonly cache = new Map<string, Buffer>();
  private readonly pending = new Map<string, Promise<Buffer>>();
  private bytes = 0;

  constructor(
    private readonly source: BuildingModelSource | null,
    private readonly maxCache = MODEL_CACHE_BYTES,
  ) {}

  /** O prédio aprovado e com modelo, ou 404. */
  async approved(store: BuildingStore, id: string): Promise<Building & { modelSha256: string }> {
    const b = await store.getBuilding(id);
    if (!b || !hasModel(b)) throw new AppError('not_found', 'Este prédio não tem modelo para mostrar.', 404);
    return b as Building & { modelSha256: string };
  }

  async read(b: Building & { modelSha256: string }, requestId?: string): Promise<Buffer> {
    const key = b.modelSha256;
    const ready = this.cache.get(key);
    if (ready) {
      this.cache.delete(key);
      this.cache.set(key, ready);
      return ready;
    }
    // Vários jogadores na mesma rua pedem o mesmo prédio: uma busca só.
    let p = this.pending.get(key);
    if (!p) {
      p = this.load(b, requestId).finally(() => this.pending.delete(key));
      this.pending.set(key, p);
    }
    return p;
  }

  private async load(b: Building & { modelSha256: string }, requestId?: string): Promise<Buffer> {
    if (!this.source) throw new AppError('model_unavailable', 'O modelo dos prédios está desligado.', 503);
    const data = await this.source.fetchModel(b, MAX_MODEL_BYTES, requestId);
    if (createHash('sha256').update(data).digest('hex') !== b.modelSha256) {
      throw new AppError('model_mismatch', 'O modelo no SCC Builder não é o que recebeu o alvará.', 502);
    }
    if (data.length <= this.maxCache) {
      this.cache.set(b.modelSha256, data);
      this.bytes += data.length;
      for (const [k, v] of this.cache) {
        if (this.bytes <= this.maxCache) break;
        this.cache.delete(k);
        this.bytes -= v.length;
      }
    }
    return data;
  }
}
