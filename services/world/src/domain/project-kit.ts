/**
 * SCC Kit do editor paramétrico (ADR-0018): as peças e os materiais que um projeto `scc.projeto/v1` pode usar.
 *
 * O catálogo é o contrato entre o world e o cliente Unity. O cliente desenha cada peça pelo id (as malhas são geradas
 * em C#); o world usa só o que está aqui para medir, contar triângulos e cobrar. Uma peça não muda de medida, de
 * triângulos nem de custo dentro de uma versão: para mudar, publique uma versão nova e mantenha as antigas, porque o
 * projeto guarda a versão com que foi feito.
 *
 * PREMISSAS (sem fonte no GDD; marcadas `provisional` na API): o módulo de 3 m; o térreo de 3,5 m (4,5 m comercial) e
 * os andares de 3 m; o preço por m² de cada zona (50 THALER no residencial, porque a Casa T1 de ~80 m² custa 4.000);
 * o custo e os triângulos de cada peça; o teto de triângulos por zona.
 */

export type MaterialSlot = 'parede' | 'esquadria' | 'cobertura' | 'lona';
/** Onde a peça entra: numa célula da fachada (qualquer andar ou só o térreo), como extra de uma célula, ou na cobertura. */
export type PieceSlot = 'fachada' | 'terreo' | 'extra' | 'cobertura';

export interface KitMaterial {
  id: string;
  label: string;
  slot: MaterialSlot;
}

export interface KitPiece {
  id: string;
  label: string;
  slot: PieceSlot;
  /** Material que a peça aceita (null: a peça não troca de material). */
  material: MaterialSlot | null;
  /** Zonas em que a peça pode entrar. */
  zones: string[];
  /** Triângulos da peça (na cobertura, por vão da planta). */
  triangles: number;
  /** Custo à parte, em centavos de THALER (0: já está no preço por m²). */
  costCents: number;
  /** Andar mínimo (a sacada não vai no térreo). */
  minFloor?: number;
  /** Altura acima do último andar, só nas coberturas. */
  heightM?: number;
}

export interface Kit {
  version: string;
  /** Largura de um vão, em metros. */
  bayM: number;
  groundFloorM: { residencial: number; comercial: number };
  floorM: number;
  /** Centavos de THALER por m² construído, por zona. */
  centsPerM2: Record<string, number>;
  /** Teto de triângulos do prédio inteiro, por zona. */
  maxTriangles: Record<string, number>;
  /** Triângulos de cada laje (por vão da planta, por andar). */
  slabTrianglesPerBay: number;
  /** Recuo nos lados e nos fundos da casa (m), limitado ao recuo da zona. Na frente vale o recuo da zona. */
  sideSetbackM: number;
  /** Zonas em que o térreo pode ser comercial. */
  commercialGroundZones: string[];
  /** Peça usada nas células que o projeto não lista. */
  defaultFacade: string;
  materials: KitMaterial[];
  pieces: KitPiece[];
}

const ALL = ['residential', 'mixed', 'commercial', 'rural'];
const CITY = ['mixed', 'commercial'];

export const KIT_2026_12_1: Kit = {
  version: '2026.12.1',
  bayM: 3,
  groundFloorM: { residencial: 3.5, comercial: 4.5 },
  floorM: 3,
  centsPerM2: { residential: 50_00, rural: 40_00, mixed: 70_00, commercial: 90_00 },
  maxTriangles: { residential: 60_000, rural: 60_000, mixed: 200_000, commercial: 200_000 },
  slabTrianglesPerBay: 4,
  sideSetbackM: 1.5,
  commercialGroundZones: CITY,
  defaultFacade: 'parede_lisa',
  materials: [
    { id: 'reboco_creme', label: 'Reboco creme', slot: 'parede' },
    { id: 'reboco_branco', label: 'Reboco branco', slot: 'parede' },
    { id: 'tijolo_aparente', label: 'Tijolo aparente', slot: 'parede' },
    { id: 'concreto', label: 'Concreto', slot: 'parede' },
    { id: 'esquadria_branca', label: 'Esquadria branca', slot: 'esquadria' },
    { id: 'esquadria_preta', label: 'Esquadria preta', slot: 'esquadria' },
    { id: 'madeira_clara', label: 'Madeira clara', slot: 'esquadria' },
    { id: 'telha_ceramica', label: 'Telha cerâmica', slot: 'cobertura' },
    { id: 'telha_cinza', label: 'Telha cinza', slot: 'cobertura' },
    { id: 'lona_verde', label: 'Lona verde', slot: 'lona' },
    { id: 'lona_listrada', label: 'Lona listrada', slot: 'lona' },
  ],
  pieces: [
    // Fachada, em qualquer andar.
    { id: 'parede_lisa', label: 'Parede lisa', slot: 'fachada', material: 'parede', zones: ALL, triangles: 12, costCents: 0 },
    { id: 'parede_pilastra', label: 'Parede com pilastra', slot: 'fachada', material: 'parede', zones: ALL, triangles: 60, costCents: 30_00 },
    { id: 'janela_simples', label: 'Janela simples', slot: 'fachada', material: 'esquadria', zones: ALL, triangles: 120, costCents: 40_00 },
    { id: 'janela_dupla', label: 'Janela dupla', slot: 'fachada', material: 'esquadria', zones: ALL, triangles: 180, costCents: 60_00 },
    { id: 'janela_alta', label: 'Janela alta', slot: 'fachada', material: 'esquadria', zones: ALL, triangles: 160, costCents: 70_00 },
    { id: 'sacada', label: 'Sacada', slot: 'fachada', material: 'esquadria', zones: ALL, triangles: 400, costCents: 150_00, minFloor: 1 },
    // Só no térreo.
    { id: 'porta_madeira', label: 'Porta de madeira', slot: 'terreo', material: 'esquadria', zones: ALL, triangles: 150, costCents: 80_00 },
    { id: 'porta_vidro', label: 'Porta de vidro', slot: 'terreo', material: 'esquadria', zones: ALL, triangles: 140, costCents: 120_00 },
    { id: 'garagem', label: 'Portão de garagem', slot: 'terreo', material: 'esquadria', zones: ['residential', 'rural', 'mixed'], triangles: 100, costCents: 100_00 },
    { id: 'vitrine', label: 'Vitrine', slot: 'terreo', material: 'esquadria', zones: CITY, triangles: 200, costCents: 150_00 },
    { id: 'entrada_comercial', label: 'Entrada comercial', slot: 'terreo', material: 'esquadria', zones: CITY, triangles: 220, costCents: 180_00 },
    // Extras, por cima da peça da célula.
    { id: 'toldo_lona', label: 'Toldo de lona', slot: 'extra', material: 'lona', zones: ALL, triangles: 80, costCents: 50_00 },
    { id: 'floreira', label: 'Floreira', slot: 'extra', material: null, zones: ALL, triangles: 120, costCents: 20_00 },
    { id: 'marquise', label: 'Marquise', slot: 'extra', material: 'parede', zones: CITY, triangles: 60, costCents: 120_00 },
    // Coberturas (triângulos por vão da planta; o custo já está no m²).
    { id: 'duas_aguas', label: 'Telhado de duas águas', slot: 'cobertura', material: 'cobertura', zones: ALL, triangles: 8, costCents: 0, heightM: 2.5 },
    { id: 'quatro_aguas', label: 'Telhado de quatro águas', slot: 'cobertura', material: 'cobertura', zones: ALL, triangles: 10, costCents: 0, heightM: 2 },
    { id: 'laje_platibanda', label: 'Laje com platibanda', slot: 'cobertura', material: 'parede', zones: ALL, triangles: 12, costCents: 0, heightM: 1 },
  ],
};

/** Versões publicadas. A última é a vigente para projetos novos. */
export const KITS: Record<string, Kit> = { [KIT_2026_12_1.version]: KIT_2026_12_1 };
export const CURRENT_KIT = KIT_2026_12_1;

/** O catálogo como a API devolve (snake_case, centavos). */
export const kitDto = (kit: Kit) => ({
  version: kit.version,
  provisional: true,
  bay_m: kit.bayM,
  ground_floor_m: kit.groundFloorM,
  floor_m: kit.floorM,
  cents_per_m2: kit.centsPerM2,
  max_triangles: kit.maxTriangles,
  slab_triangles_per_bay: kit.slabTrianglesPerBay,
  side_setback_m: kit.sideSetbackM,
  commercial_ground_zones: kit.commercialGroundZones,
  default_facade: kit.defaultFacade,
  materials: kit.materials,
  pieces: kit.pieces.map((p) => ({
    id: p.id,
    label: p.label,
    slot: p.slot,
    material: p.material,
    zones: p.zones,
    triangles: p.triangles,
    cost_cents: p.costCents,
    min_floor: p.minFloor ?? 0,
    height_m: p.heightM ?? null,
  })),
});
