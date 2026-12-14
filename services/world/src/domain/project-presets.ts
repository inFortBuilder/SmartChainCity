import { KIT_2026_12_1 } from './project-kit.js';
import { type Project, projectSchema } from './projects.js';

/**
 * Projetos prontos das casas do catálogo (ADR-0018, fase 1): a aparência de cada tipo, feita com o SCC Kit, de onde
 * o jogador parte no modo obra. A planta fica no centro (0, 0); o cliente põe na frente do lote, como o ImoveisRua.
 *
 * O preço do projeto pronto é a base da primeira reforma: o jogador paga só o que o projeto dele passa do pronto.
 * PREMISSAS: as medidas (T1 com 81 m², T2 com 108 m², T3 com 216 m²), as peças e os materiais.
 */
const base = (over: Partial<Project>): Project =>
  projectSchema.parse({
    formato: 'scc.projeto/v1',
    kit: KIT_2026_12_1.version,
    planta: { vaos_largura: 3, vaos_profundidade: 3, x: 0, z: 0, rotacao: 0 },
    andares: 1,
    estilo: { parede: 'reboco_creme', moldura: 'esquadria_branca', cobertura: 'telha_ceramica' },
    terreo: { tipo: 'residencial' },
    cobertura: { tipo: 'duas_aguas' },
    fachadas: { frente: [], fundos: [], esquerda: [], direita: [] },
    ...over,
  });

export const PROJECT_PRESETS: Record<string, Project> = {
  t1: base({
    fachadas: {
      frente: [
        { andar: 0, vao: 0, peca: 'janela_simples' },
        { andar: 0, vao: 1, peca: 'porta_madeira' },
        { andar: 0, vao: 2, peca: 'janela_simples' },
      ],
      fundos: [{ andar: 0, vao: 1, peca: 'janela_simples' }],
      esquerda: [{ andar: 0, vao: 1, peca: 'janela_simples' }],
      direita: [{ andar: 0, vao: 1, peca: 'janela_simples' }],
    },
  }),
  t2: base({
    planta: { vaos_largura: 4, vaos_profundidade: 3, x: 0, z: 0, rotacao: 0 },
    estilo: { parede: 'reboco_branco', moldura: 'madeira_clara', cobertura: 'telha_ceramica' },
    fachadas: {
      frente: [
        { andar: 0, vao: 0, peca: 'garagem' },
        { andar: 0, vao: 1, peca: 'porta_madeira', extra: 'toldo_lona', material_extra: 'lona_verde' },
        { andar: 0, vao: 2, peca: 'janela_dupla' },
        { andar: 0, vao: 3, peca: 'janela_dupla', extra: 'floreira' },
      ],
      fundos: [
        { andar: 0, vao: 1, peca: 'janela_simples' },
        { andar: 0, vao: 2, peca: 'janela_simples' },
      ],
      esquerda: [{ andar: 0, vao: 1, peca: 'janela_simples' }],
      direita: [{ andar: 0, vao: 1, peca: 'janela_simples' }],
    },
  }),
  t3: base({
    planta: { vaos_largura: 4, vaos_profundidade: 3, x: 0, z: 0, rotacao: 0 },
    andares: 2,
    estilo: { parede: 'tijolo_aparente', moldura: 'esquadria_preta', cobertura: 'telha_cinza' },
    cobertura: { tipo: 'quatro_aguas' },
    fachadas: {
      frente: [
        { andar: 0, vao: 0, peca: 'garagem' },
        { andar: 0, vao: 1, peca: 'porta_vidro' },
        { andar: 0, vao: 2, peca: 'janela_alta' },
        { andar: 0, vao: 3, peca: 'janela_alta' },
        { andar: 1, vao: 0, peca: 'janela_dupla' },
        { andar: 1, vao: 1, peca: 'sacada' },
        { andar: 1, vao: 2, peca: 'sacada' },
        { andar: 1, vao: 3, peca: 'janela_dupla' },
      ],
      fundos: [
        { andar: 0, vao: 1, peca: 'janela_dupla' },
        { andar: 1, vao: 1, peca: 'janela_dupla' },
        { andar: 1, vao: 2, peca: 'janela_dupla' },
      ],
      esquerda: [
        { andar: 0, vao: 1, peca: 'janela_simples' },
        { andar: 1, vao: 1, peca: 'janela_simples' },
      ],
      direita: [
        { andar: 0, vao: 1, peca: 'janela_simples' },
        { andar: 1, vao: 1, peca: 'janela_simples' },
      ],
    },
  }),
};

/** O projeto pronto do tipo, ou null se o tipo não é casa do editor. */
export const presetOf = (type: string): Project | null => PROJECT_PRESETS[type] ?? null;
