/**
 * O world, para o editor de projetos (ADR-0018): o kit, o lote, o projeto vigente, o rascunho, o orçamento e a obra.
 * Quem decide preço e regras é o world (ADR-0002); o editor só mostra.
 *
 * A URL vem de VITE_SCC_WORLD_URL. Vazia, o editor chama o mesmo endereço (/v1/world/...), e o servidor de
 * desenvolvimento do Vite repassa ao world local (vite.config.js), sem CORS. O token é o mesmo do resto do
 * SCC Builder: o JWT do gateway que o jogo manda em #token= (readSessionToken).
 */
import { readSessionToken } from '../api/client.js';

const base = String(import.meta.env?.VITE_SCC_WORLD_URL ?? '').replace(/\/$/, '');

export class ErroWorld extends Error {
  constructor(status, codigo, mensagem, dados) {
    super(mensagem);
    this.status = status;
    this.codigo = codigo;
    this.dados = dados;
  }
}

export function criarMundo({
  token = readSessionToken(),
  fetcher = globalThis.fetch?.bind(globalThis),
  cidade = 'pittsburg',
} = {}) {
  async function chamar(caminho, metodo = 'GET', corpo) {
    const headers = { Accept: 'application/json' };
    if (corpo !== undefined) headers['Content-Type'] = 'application/json';
    if (token) headers.Authorization = `Bearer ${token}`;
    let r;
    try {
      r = await fetcher(`${base}${caminho}`, {
        method: metodo,
        headers,
        body: corpo === undefined ? undefined : JSON.stringify(corpo),
      });
    } catch (e) {
      throw new ErroWorld(0, 'offline', e?.message ?? 'offline');
    }
    const dados = await r.json().catch(() => ({}));
    if (!r.ok)
      throw new ErroWorld(
        r.status,
        dados?.error?.code ?? 'erro',
        dados?.error?.message ?? `HTTP ${r.status}`,
        dados
      );
    return dados;
  }
  const lote = (id) => `/v1/world/cities/${cidade}/lots/${id}`;
  return {
    cidade,
    logado: Boolean(token),
    kit: () => chamar('/v1/world/building-kit'),
    lote: (id) => chamar(lote(id)),
    meusLotes: () => chamar('/v1/world/me/lots'),
    minhasCasas: () => chamar('/v1/world/me/properties'),
    projeto: (id) => chamar(`${lote(id)}/project`),
    rascunho: (id) => chamar(`${lote(id)}/project/draft`),
    salvarRascunho: (id, projeto) => chamar(`${lote(id)}/project/draft`, 'PUT', projeto),
    orcar: (id, projeto) => chamar(`${lote(id)}/project/quote`, 'POST', projeto),
    construir: (id, projeto) => chamar(`${lote(id)}/project/build`, 'POST', projeto),
    // A casa modular (modo Casa): o terreno com as divisas, o orçamento e a compra.
    terreno: (id) => chamar(`${lote(id)}/house/site`),
    orcarCasa: (id, casa) => chamar(`${lote(id)}/house/quote`, 'POST', casa),
    comprarCasa: (id, casa) => chamar(`${lote(id)}/house/buy`, 'POST', casa),
    // Fase 4: a galeria pública, os projetos vigentes da cidade (do mais recente; `antes` pagina).
    galeria: (antes) =>
      chamar(
        `/v1/world/cities/${cidade}/projects?limit=12${antes ? `&before=${encodeURIComponent(antes)}` : ''}`
      ),
    // Fase 2: o prédio do projeto e as unidades dele (E3.11).
    predio: (id) => chamar(`${lote(id)}/building`),
    unidades: (predioId) => chamar(`/v1/world/buildings/${predioId}/units`),
    gerarUnidades: (predioId, pedido) =>
      chamar(`/v1/world/buildings/${predioId}/units`, 'POST', pedido),
  };
}
