/**
 * O SCC Kit do lado do SCC Builder (ADR-0018): o catálogo vem do world (GET /v1/world/building-kit: peças,
 * materiais, módulo e os projetos prontos); as malhas são geradas aqui por código (montador.js), como no jogo.
 * Nada de modelo de terceiros: as peças e as cores são próprias.
 *
 * PREMISSAS: as cores de cada material (as mesmas do jogo, Obra/KitObra.cs) e o módulo do kit 2026.12.1, usados
 * enquanto o world não responde.
 */

export const kit = {
  versao: null,
  vao: 3,
  terreo: 3.5,
  terreoComercial: 4.5,
  andar: 3,
  recuoLados: 1.5,
  taxaReformaCentavos: 100_00,
  pecas: [],
  materiais: [],
  prontos: {},
  /** Fase 2: o projeto pronto do lote sem casa em cada zona de prédio (misto: loja; comercial: prédio). */
  prontosZona: {},
  outorgaScityM2: 2.5,
};

/** Guarda a resposta do world (GET /v1/world/building-kit). */
export function aplicarKit(resposta) {
  const k = resposta?.kit ?? {};
  kit.vao = k.bay_m ?? 3;
  kit.terreo = k.ground_floor_m?.residencial ?? 3.5;
  kit.terreoComercial = k.ground_floor_m?.comercial ?? 4.5;
  kit.andar = k.floor_m ?? 3;
  kit.recuoLados = k.side_setback_m ?? 1.5;
  kit.pecas = (k.pieces ?? []).map((p) => ({
    id: p.id,
    rotulo: p.label,
    encaixe: p.slot,
    material: p.material ?? null,
    zonas: p.zones ?? [],
    andarMinimo: p.min_floor ?? 0,
    custoCentavos: p.cost_cents ?? 0,
    triangulos: p.triangles ?? 0,
  }));
  kit.materiais = (k.materials ?? []).map((m) => ({ id: m.id, rotulo: m.label, encaixe: m.slot }));
  kit.prontos = resposta?.presets ?? {};
  kit.prontosZona = resposta?.zone_presets ?? {};
  kit.outorgaScityM2 = resposta?.outorga_scity_per_m2 ?? 2.5;
  kit.taxaReformaCentavos = resposta?.reform_fee_cents ?? 100_00;
  kit.versao = k.version ?? null;
}

export const pecaDe = (id) => kit.pecas.find((p) => p.id === id) ?? null;
export const materialDe = (id) => kit.materiais.find((m) => m.id === id) ?? null;

/** As peças de um encaixe que a zona aceita (e o andar, para as de fachada: as de térreo só no andar 0). */
export function opcoes(encaixe, zona, andar = 0) {
  return kit.pecas.filter((p) => {
    const ok =
      encaixe === 'fachada'
        ? p.encaixe === 'fachada' || (p.encaixe === 'terreo' && andar === 0)
        : p.encaixe === encaixe;
    return ok && p.zonas.includes(zona) && p.andarMinimo <= andar;
  });
}

export const materiaisDo = (encaixe) => kit.materiais.filter((m) => m.encaixe === encaixe);

/**
 * A textura CC0 de cada material (fase 4; public/kit/texturas, fontes no LICENCAS.md): o arquivo, quantos metros a
 * imagem cobre e se a cor do material tinge a textura (o reboco é um só, creme ou branco). A mesma tabela está em
 * Obra/KitObra.cs. Sem textura (esquadrias, vidro, lona), fica a cor lisa.
 */
export const TEXTURAS = {
  reboco_creme: { arquivo: 'reboco', metros: 2, tingir: true },
  reboco_branco: { arquivo: 'reboco', metros: 2, tingir: true },
  tijolo_aparente: { arquivo: 'tijolo', metros: 1.4 },
  concreto: { arquivo: 'concreto', metros: 3, tingir: true },
  madeira_clara: { arquivo: 'madeira', metros: 1.5 },
  telha_ceramica: { arquivo: 'telha_ceramica', metros: 2.5 },
  telha_cinza: { arquivo: 'telha_cinza', metros: 1.5 },
};

/** A cor de cada material (a cor lisa, ou a que tinge a textura). */
export const CORES = {
  reboco_creme: 0xe6d6b5,
  reboco_branco: 0xedede8,
  tijolo_aparente: 0x994f3b,
  concreto: 0xa3a39e,
  esquadria_branca: 0xf2f2f2,
  esquadria_preta: 0x1a1a1c,
  madeira_clara: 0xb38554,
  telha_ceramica: 0x9e4730,
  telha_cinza: 0x54575e,
  lona_verde: 0x246e4a,
  lona_listrada: 0xbd3333,
  floreira: 0x386b2b,
  vidro: 0x475c70,
  vidro_aceso: 0x475c70,
};
