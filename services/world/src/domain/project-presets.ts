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
  // Fase 2 (comércio e prédios): o ponto de partida dos lotes sem casa nas zonas mista e comercial. Térreo comercial
  // com vitrines e a entrada; andares de janelas. PREMISSAS: as medidas e as peças.
  loja: base({
    planta: { vaos_largura: 4, vaos_profundidade: 4, x: 0, z: 0, rotacao: 0 },
    andares: 3,
    estilo: { parede: 'reboco_creme', moldura: 'esquadria_preta', cobertura: 'telha_cinza' },
    terreo: { tipo: 'comercial' },
    cobertura: { tipo: 'laje_platibanda' },
    fachadas: {
      frente: [
        { andar: 0, vao: 0, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 0, vao: 1, peca: 'entrada_comercial', extra: 'marquise' },
        { andar: 0, vao: 2, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 0, vao: 3, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 1, vao: 0, peca: 'janela_dupla' },
        { andar: 1, vao: 1, peca: 'janela_dupla' },
        { andar: 1, vao: 2, peca: 'janela_dupla' },
        { andar: 1, vao: 3, peca: 'janela_dupla' },
        { andar: 2, vao: 0, peca: 'janela_dupla' },
        { andar: 2, vao: 1, peca: 'janela_dupla' },
        { andar: 2, vao: 2, peca: 'janela_dupla' },
        { andar: 2, vao: 3, peca: 'janela_dupla' }
      ],
      fundos: [{ andar: 1, vao: 1, peca: 'janela_simples' }, { andar: 2, vao: 1, peca: 'janela_simples' }],
      esquerda: [],
      direita: [],
    },
  }),
  predio: base({
    planta: { vaos_largura: 5, vaos_profundidade: 4, x: 0, z: 0, rotacao: 0 },
    andares: 8,
    estilo: { parede: 'concreto', moldura: 'esquadria_preta', cobertura: 'telha_cinza' },
    terreo: { tipo: 'comercial' },
    cobertura: { tipo: 'laje_platibanda' },
    fachadas: {
      frente: [
        { andar: 0, vao: 0, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 0, vao: 1, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 0, vao: 2, peca: 'entrada_comercial', extra: 'marquise' },
        { andar: 0, vao: 3, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 0, vao: 4, peca: 'vitrine', extra: 'toldo_lona', material_extra: 'lona_listrada' },
        { andar: 1, vao: 0, peca: 'janela_alta' },
        { andar: 1, vao: 1, peca: 'janela_alta' },
        { andar: 1, vao: 2, peca: 'janela_alta' },
        { andar: 1, vao: 3, peca: 'janela_alta' },
        { andar: 1, vao: 4, peca: 'janela_alta' },
        { andar: 2, vao: 0, peca: 'janela_alta' },
        { andar: 2, vao: 1, peca: 'janela_alta' },
        { andar: 2, vao: 2, peca: 'janela_alta' },
        { andar: 2, vao: 3, peca: 'janela_alta' },
        { andar: 2, vao: 4, peca: 'janela_alta' },
        { andar: 3, vao: 0, peca: 'janela_alta' },
        { andar: 3, vao: 1, peca: 'janela_alta' },
        { andar: 3, vao: 2, peca: 'janela_alta' },
        { andar: 3, vao: 3, peca: 'janela_alta' },
        { andar: 3, vao: 4, peca: 'janela_alta' },
        { andar: 4, vao: 0, peca: 'janela_alta' },
        { andar: 4, vao: 1, peca: 'janela_alta' },
        { andar: 4, vao: 2, peca: 'janela_alta' },
        { andar: 4, vao: 3, peca: 'janela_alta' },
        { andar: 4, vao: 4, peca: 'janela_alta' },
        { andar: 5, vao: 0, peca: 'janela_alta' },
        { andar: 5, vao: 1, peca: 'janela_alta' },
        { andar: 5, vao: 2, peca: 'janela_alta' },
        { andar: 5, vao: 3, peca: 'janela_alta' },
        { andar: 5, vao: 4, peca: 'janela_alta' },
        { andar: 6, vao: 0, peca: 'janela_alta' },
        { andar: 6, vao: 1, peca: 'janela_alta' },
        { andar: 6, vao: 2, peca: 'janela_alta' },
        { andar: 6, vao: 3, peca: 'janela_alta' },
        { andar: 6, vao: 4, peca: 'janela_alta' },
        { andar: 7, vao: 0, peca: 'janela_alta' },
        { andar: 7, vao: 1, peca: 'janela_alta' },
        { andar: 7, vao: 2, peca: 'janela_alta' },
        { andar: 7, vao: 3, peca: 'janela_alta' },
        { andar: 7, vao: 4, peca: 'janela_alta' }
      ],
      fundos: [
        { andar: 1, vao: 0, peca: 'janela_simples' },
        { andar: 1, vao: 1, peca: 'janela_simples' },
        { andar: 1, vao: 2, peca: 'janela_simples' },
        { andar: 1, vao: 3, peca: 'janela_simples' },
        { andar: 1, vao: 4, peca: 'janela_simples' },
        { andar: 2, vao: 0, peca: 'janela_simples' },
        { andar: 2, vao: 1, peca: 'janela_simples' },
        { andar: 2, vao: 2, peca: 'janela_simples' },
        { andar: 2, vao: 3, peca: 'janela_simples' },
        { andar: 2, vao: 4, peca: 'janela_simples' },
        { andar: 3, vao: 0, peca: 'janela_simples' },
        { andar: 3, vao: 1, peca: 'janela_simples' },
        { andar: 3, vao: 2, peca: 'janela_simples' },
        { andar: 3, vao: 3, peca: 'janela_simples' },
        { andar: 3, vao: 4, peca: 'janela_simples' },
        { andar: 4, vao: 0, peca: 'janela_simples' },
        { andar: 4, vao: 1, peca: 'janela_simples' },
        { andar: 4, vao: 2, peca: 'janela_simples' },
        { andar: 4, vao: 3, peca: 'janela_simples' },
        { andar: 4, vao: 4, peca: 'janela_simples' },
        { andar: 5, vao: 0, peca: 'janela_simples' },
        { andar: 5, vao: 1, peca: 'janela_simples' },
        { andar: 5, vao: 2, peca: 'janela_simples' },
        { andar: 5, vao: 3, peca: 'janela_simples' },
        { andar: 5, vao: 4, peca: 'janela_simples' },
        { andar: 6, vao: 0, peca: 'janela_simples' },
        { andar: 6, vao: 1, peca: 'janela_simples' },
        { andar: 6, vao: 2, peca: 'janela_simples' },
        { andar: 6, vao: 3, peca: 'janela_simples' },
        { andar: 6, vao: 4, peca: 'janela_simples' },
        { andar: 7, vao: 0, peca: 'janela_simples' },
        { andar: 7, vao: 1, peca: 'janela_simples' },
        { andar: 7, vao: 2, peca: 'janela_simples' },
        { andar: 7, vao: 3, peca: 'janela_simples' },
        { andar: 7, vao: 4, peca: 'janela_simples' }
      ],
      esquerda: [],
      direita: [],
    },
  }),
};

/** O projeto pronto de cada zona para o lote sem casa (o prédio do projeto, fase 2). */
export const ZONE_PRESETS: Record<string, string> = { mixed: 'loja', commercial: 'predio' };

/** O projeto pronto do tipo, ou null se o tipo não é casa do editor. */
export const presetOf = (type: string): Project | null => (['t1', 't2', 't3'].includes(type) ? PROJECT_PRESETS[type]! : null);
