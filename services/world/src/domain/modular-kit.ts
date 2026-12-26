/**
 * As peças da casa modular. ARQUIVO GERADO por tools/scc-builder/bin/casa-kit.js a partir do catálogo do editor
 * (tools/scc-builder/src/casa/catalogo.js): mude lá e gere de novo.
 */
export interface ModularPiece {
  group: 'estrutura' | 'moveis' | 'externo';
  cents: number;
  fit: 'celula' | 'parede' | 'livre';
  /** Largura e fundo, em metros. */
  size: readonly [number, number];
  /** Altura acima do piso do andar. */
  heightM: number;
  /** Respeita o recuo do lote. */
  setback?: boolean;
  /** Pode ficar em cima da divisa. */
  fence?: boolean;
}

export const MODULAR_FLOOR_M = 3;
export const MODULAR_SLAB_M = 0.2;
export const MODULAR_MAX_PIECES = 1000;
export const MODULAR_MAX_FLOOR = 4;

export const MODULAR_PIECES: Readonly<Record<string, ModularPiece>> = {
  piso: { group: 'estrutura', cents: 12600, fit: 'celula', size: [3, 3], heightM: 0, setback: true },
  forro: { group: 'estrutura', cents: 3600, fit: 'celula', size: [3, 3], heightM: 2.79, setback: true },
  escada: { group: 'estrutura', cents: 25000, fit: 'livre', size: [1, 3], heightM: 3.93, setback: true },
  guarda_corpo: { group: 'estrutura', cents: 3600, fit: 'parede', size: [3, 0.2], heightM: 1.04 },
  varanda: { group: 'estrutura', cents: 25600, fit: 'celula', size: [3, 3], heightM: 2.76, setback: true },
  deck: { group: 'estrutura', cents: 10800, fit: 'celula', size: [3, 3], heightM: 0 },
  degraus: { group: 'estrutura', cents: 2000, fit: 'livre', size: [1.5, 0.5], heightM: -0.1 },
  parede: { group: 'estrutura', cents: 4500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  parede_janela: { group: 'estrutura', cents: 8500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  parede_janela_dupla: { group: 'estrutura', cents: 10500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  parede_janela_alta: { group: 'estrutura', cents: 7500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  parede_porta: { group: 'estrutura', cents: 12500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  parede_porta_vidro: { group: 'estrutura', cents: 15500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  parede_garagem: { group: 'estrutura', cents: 19500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  interna: { group: 'estrutura', cents: 2500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  interna_porta: { group: 'estrutura', cents: 6500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  interna_vao: { group: 'estrutura', cents: 2500, fit: 'parede', size: [3, 0.2], heightM: 2.8, setback: true },
  telhado: { group: 'estrutura', cents: 8000, fit: 'celula', size: [3, 3], heightM: 1.5, setback: true },
  telhado_grande: { group: 'estrutura', cents: 16100, fit: 'celula', size: [3, 6], heightM: 3, setback: true },
  empena: { group: 'estrutura', cents: 1100, fit: 'parede', size: [3, 0.2], heightM: 1.35, setback: true },
  empena_grande: { group: 'estrutura', cents: 4500, fit: 'parede', size: [6, 0.2], heightM: 2.85, setback: true },
  laje: { group: 'estrutura', cents: 7200, fit: 'celula', size: [3, 3], heightM: 0, setback: true },
  platibanda: { group: 'estrutura', cents: 1500, fit: 'parede', size: [3, 0.2], heightM: 0.61, setback: true },
  chamine: { group: 'estrutura', cents: 12000, fit: 'livre', size: [0.8, 0.8], heightM: 3.5, setback: true },
  sofa: { group: 'moveis', cents: 20000, fit: 'livre', size: [2.2, 0.95], heightM: 0.84 },
  poltrona: { group: 'moveis', cents: 11000, fit: 'livre', size: [1, 0.95], heightM: 0.84 },
  mesa_centro: { group: 'moveis', cents: 5000, fit: 'livre', size: [1.1, 0.6], heightM: 0.48 },
  tv: { group: 'moveis', cents: 27500, fit: 'livre', size: [1.8, 0.45], heightM: 1.36 },
  estante: { group: 'moveis', cents: 12000, fit: 'livre', size: [1.2, 0.35], heightM: 2 },
  lareira: { group: 'moveis', cents: 25000, fit: 'livre', size: [1.6, 0.5], heightM: 1.18 },
  tapete: { group: 'moveis', cents: 7000, fit: 'livre', size: [2.6, 1.8], heightM: 0.03 },
  luminaria: { group: 'moveis', cents: 4500, fit: 'livre', size: [0.4, 0.4], heightM: 1.63 },
  planta: { group: 'moveis', cents: 2000, fit: 'livre', size: [0.5, 0.5], heightM: 0.77 },
  escrivaninha: { group: 'moveis', cents: 17000, fit: 'livre', size: [1.4, 1.1], heightM: 1.26 },
  mesa_jantar: { group: 'moveis', cents: 27000, fit: 'livre', size: [2, 1.9], heightM: 0.93 },
  bancada: { group: 'moveis', cents: 8000, fit: 'livre', size: [1, 0.6], heightM: 0.9 },
  pia_cozinha: { group: 'moveis', cents: 21000, fit: 'livre', size: [1, 0.6], heightM: 1.19 },
  fogao: { group: 'moveis', cents: 30000, fit: 'livre', size: [0.6, 0.6], heightM: 2.42 },
  geladeira: { group: 'moveis', cents: 40000, fit: 'livre', size: [0.8, 0.7], heightM: 1.8 },
  armario_alto: { group: 'moveis', cents: 5500, fit: 'livre', size: [1, 0.35], heightM: 2.22 },
  ilha: { group: 'moveis', cents: 28000, fit: 'livre', size: [1.8, 1.4], heightM: 0.93 },
  cama_casal: { group: 'moveis', cents: 25000, fit: 'livre', size: [1.7, 2.1], heightM: 1.05 },
  cama_solteiro: { group: 'moveis', cents: 14000, fit: 'livre', size: [1, 2.1], heightM: 1.05 },
  criado_mudo: { group: 'moveis', cents: 8500, fit: 'livre', size: [0.5, 0.45], heightM: 0.86 },
  guarda_roupa: { group: 'moveis', cents: 18000, fit: 'livre', size: [1.8, 0.6], heightM: 2.15 },
  comoda: { group: 'moveis', cents: 13000, fit: 'livre', size: [1.2, 0.5], heightM: 1.9 },
  vaso: { group: 'moveis', cents: 9000, fit: 'livre', size: [0.45, 0.7], heightM: 0.77 },
  pia_banheiro: { group: 'moveis', cents: 16500, fit: 'livre', size: [0.9, 0.5], heightM: 2 },
  banheira: { group: 'moveis', cents: 22000, fit: 'livre', size: [1.7, 0.8], heightM: 0.67 },
  chuveiro: { group: 'moveis', cents: 18000, fit: 'livre', size: [1, 1], heightM: 2.06 },
  lavadora: { group: 'moveis', cents: 20000, fit: 'livre', size: [0.65, 0.65], heightM: 0.86 },
  cerca: { group: 'externo', cents: 2000, fit: 'parede', size: [3, 0.2], heightM: 0.85, fence: true },
  cerca_viva: { group: 'externo', cents: 2000, fit: 'parede', size: [3, 0.2], heightM: 1.31, fence: true },
  caminho: { group: 'externo', cents: 4000, fit: 'celula', size: [3, 3], heightM: -0.15 },
  arvore: { group: 'externo', cents: 8000, fit: 'livre', size: [1, 1], heightM: 5.42 },
  arvore_florida: { group: 'externo', cents: 12000, fit: 'livre', size: [1, 1], heightM: 4.74 },
  palmeira: { group: 'externo', cents: 14000, fit: 'livre', size: [1, 1], heightM: 4.58 },
  cipreste: { group: 'externo', cents: 6000, fit: 'livre', size: [0.9, 0.9], heightM: 3.46 },
  arbusto: { group: 'externo', cents: 1000, fit: 'livre', size: [0.9, 0.9], heightM: 0.8 },
  arbusto_florido: { group: 'externo', cents: 1800, fit: 'livre', size: [1, 1], heightM: 0.67 },
  capim: { group: 'externo', cents: 1200, fit: 'livre', size: [0.9, 0.9], heightM: 0.89 },
  folhagens: { group: 'externo', cents: 2500, fit: 'livre', size: [1.2, 1.2], heightM: 0.37 },
  canteiro: { group: 'externo', cents: 3000, fit: 'livre', size: [2, 0.6], heightM: 0.39 },
  vaso_jardim: { group: 'externo', cents: 3500, fit: 'livre', size: [0.7, 0.7], heightM: 0.83 },
  gramado: { group: 'externo', cents: 2500, fit: 'celula', size: [3, 3], heightM: -0.02 },
  correio: { group: 'externo', cents: 1500, fit: 'livre', size: [0.4, 0.5], heightM: 1.18 },
  piscina: { group: 'externo', cents: 90000, fit: 'celula', size: [6, 3], heightM: 0.71 },
  guarda_sol: { group: 'externo', cents: 12000, fit: 'livre', size: [2.8, 2.8], heightM: 2.3 },
  churrasqueira: { group: 'externo', cents: 15000, fit: 'livre', size: [1.2, 0.8], heightM: 1.98 },
};

export const MODULAR_FINISHES = {
  parede: ['tabua_branca', 'tabua_azul', 'tabua_creme', 'tabua_verde', 'tijolo', 'reboco'],
  telha: ['cinza', 'ceramica', 'grafite'],
  moldura: ['branca', 'preta', 'madeira'],
  porta: ['vermelha', 'azul', 'verde', 'natural'],
} as const;
