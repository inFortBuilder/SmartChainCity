/**
 * O catálogo das casas modulares: as peças próprias do SCC Builder, com a medida, o encaixe e o preço em THALER.
 *
 * As peças são desenhadas por código (pecas3d.js) e as texturas são CC0. Nada vem do pacote comprado na Unity Asset
 * Store, que só pode ser usado dentro do jogo. Os preços seguem a mesma tabela das casas do Bairro de Férias
 * (services/world/src/domain/vacation.ts): por metro quadrado na estrutura e por item nos móveis.
 *
 * Encaixes, numa grade de 3 m:
 * - `celula`: ocupa quadrados inteiros da grade (piso, forro, telhado, varanda);
 * - `parede`: fica em cima de uma linha da grade;
 * - `livre`: anda de 10 em 10 cm (móveis e jardim).
 *
 * PREMISSAS: todos os preços e a grade de 3 m; o aluguel sugerido é 0,3% do valor por dia, como no bairro.
 */
import { t } from '../i18n/index.js';

export const GRADE = 3;
export const ANDAR = 3;
/** A espessura do piso: o andar 0 fica esta altura acima do chão. */
export const LAJE = 0.2;

const m2 = GRADE * GRADE;
const PISO = 14 * m2;
const FORRO = 4 * m2;
const PAREDE = 5 * GRADE * ANDAR;
const INTERNA = Math.round(3 * GRADE * 2.8);
const telha = (fundo) => Math.round(Math.hypot(fundo, fundo / 2) * GRADE * 8);

/** As abas da biblioteca, na ordem da tela, e o grupo de valor de cada uma. */
export const ABAS = [
  { id: 'base', nome: t('Pisos e escadas'), valor: 'estrutura' },
  { id: 'parede', nome: t('Paredes'), valor: 'estrutura' },
  { id: 'telhado', nome: t('Telhados'), valor: 'estrutura' },
  { id: 'sala', nome: t('Sala'), valor: 'moveis' },
  { id: 'cozinha', nome: t('Cozinha'), valor: 'moveis' },
  { id: 'quarto', nome: t('Quarto'), valor: 'moveis' },
  { id: 'banheiro', nome: t('Banheiro'), valor: 'moveis' },
  { id: 'fora', nome: t('Área externa'), valor: 'externo' },
];

/**
 * [id, nome, aba, preço, encaixe, medidas]. As medidas: em células para `celula`, o comprimento em metros para
 * `parede` e [largura, fundo] em metros para `livre`. `camada`: peças da mesma camada não dividem o lugar.
 */
const lista = [
  ['piso', t('Piso'), 'base', PISO, 'celula', [1, 1], 'piso'],
  ['forro', t('Forro'), 'base', FORRO, 'celula', [1, 1], 'forro'],
  ['escada', t('Escada'), 'base', 250, 'livre', [1, 3]],
  ['guarda_corpo', t('Guarda-corpo'), 'base', 36, 'parede', 3, 'corpo'],
  ['varanda', t('Varanda coberta'), 'base', 256, 'celula', [1, 1], 'piso'],
  ['deck', t('Deck de madeira'), 'base', 108, 'celula', [1, 1], 'piso'],
  ['degraus', t('Degraus da entrada'), 'base', 20, 'livre', [1.5, 0.5]],

  ['parede', t('Parede'), 'parede', PAREDE, 'parede', 3, 'parede'],
  ['parede_janela', t('Parede com janela'), 'parede', PAREDE + 40, 'parede', 3, 'parede'],
  [
    'parede_janela_dupla',
    t('Parede com janela dupla'),
    'parede',
    PAREDE + 60,
    'parede',
    3,
    'parede',
  ],
  ['parede_janela_alta', t('Parede com janela alta'), 'parede', PAREDE + 30, 'parede', 3, 'parede'],
  ['parede_porta', t('Parede com porta'), 'parede', PAREDE + 80, 'parede', 3, 'parede'],
  [
    'parede_porta_vidro',
    t('Parede com porta de vidro'),
    'parede',
    PAREDE + 110,
    'parede',
    3,
    'parede',
  ],
  [
    'parede_garagem',
    t('Parede com portão de garagem'),
    'parede',
    PAREDE + 150,
    'parede',
    3,
    'parede',
  ],
  ['interna', t('Parede interna'), 'parede', INTERNA, 'parede', 3, 'parede'],
  ['interna_porta', t('Parede interna com porta'), 'parede', INTERNA + 40, 'parede', 3, 'parede'],
  ['interna_vao', t('Parede interna com passagem'), 'parede', INTERNA, 'parede', 3, 'parede'],

  ['telhado', t('Telhado inclinado (3 m)'), 'telhado', telha(3), 'celula', [1, 1], 'telhado'],
  [
    'telhado_grande',
    t('Telhado inclinado (6 m)'),
    'telhado',
    telha(6),
    'celula',
    [1, 2],
    'telhado',
  ],
  ['empena', t('Parede do telhado (3 m)'), 'telhado', 11, 'parede', 3, 'parede'],
  ['empena_grande', t('Parede do telhado (6 m)'), 'telhado', 45, 'parede', 6, 'parede'],
  ['laje', t('Laje'), 'telhado', 72, 'celula', [1, 1], 'telhado'],
  ['platibanda', t('Mureta da laje'), 'telhado', 15, 'parede', 3, 'parede'],
  ['chamine', t('Chaminé'), 'telhado', 120, 'livre', [0.8, 0.8]],

  ['sofa', t('Sofá'), 'sala', 200, 'livre', [2.2, 0.95]],
  ['poltrona', t('Poltrona'), 'sala', 110, 'livre', [1, 0.95]],
  ['mesa_centro', t('Mesa de centro'), 'sala', 50, 'livre', [1.1, 0.6]],
  ['tv', t('TV com móvel'), 'sala', 275, 'livre', [1.8, 0.45]],
  ['estante', t('Estante de livros'), 'sala', 120, 'livre', [1.2, 0.35]],
  ['lareira', t('Lareira'), 'sala', 250, 'livre', [1.6, 0.5]],
  ['tapete', t('Tapete'), 'sala', 70, 'livre', [2.6, 1.8]],
  ['luminaria', t('Luminária de piso'), 'sala', 45, 'livre', [0.4, 0.4]],
  ['planta', t('Planta em vaso'), 'sala', 20, 'livre', [0.5, 0.5]],
  ['escrivaninha', t('Escrivaninha com cadeira'), 'sala', 170, 'livre', [1.4, 1.1]],

  ['mesa_jantar', t('Mesa de jantar com cadeiras'), 'cozinha', 270, 'livre', [2, 1.9]],
  ['bancada', t('Bancada'), 'cozinha', 80, 'livre', [1, 0.6]],
  ['pia_cozinha', t('Bancada com pia'), 'cozinha', 210, 'livre', [1, 0.6]],
  ['fogao', t('Fogão'), 'cozinha', 300, 'livre', [0.6, 0.6]],
  ['geladeira', t('Geladeira'), 'cozinha', 400, 'livre', [0.8, 0.7]],
  ['armario_alto', t('Armário de parede'), 'cozinha', 55, 'livre', [1, 0.35]],
  ['ilha', t('Ilha com banquetas'), 'cozinha', 280, 'livre', [1.8, 1.4]],

  ['cama_casal', t('Cama de casal'), 'quarto', 250, 'livre', [1.7, 2.1]],
  ['cama_solteiro', t('Cama de solteiro'), 'quarto', 140, 'livre', [1, 2.1]],
  ['criado_mudo', t('Criado-mudo com abajur'), 'quarto', 85, 'livre', [0.5, 0.45]],
  ['guarda_roupa', t('Guarda-roupa'), 'quarto', 180, 'livre', [1.8, 0.6]],
  ['comoda', t('Cômoda com espelho'), 'quarto', 130, 'livre', [1.2, 0.5]],

  ['vaso', t('Vaso sanitário'), 'banheiro', 90, 'livre', [0.45, 0.7]],
  ['pia_banheiro', t('Pia com espelho'), 'banheiro', 165, 'livre', [0.9, 0.5]],
  ['banheira', t('Banheira'), 'banheiro', 220, 'livre', [1.7, 0.8]],
  ['chuveiro', t('Box com chuveiro'), 'banheiro', 180, 'livre', [1, 1]],
  ['lavadora', t('Máquina de lavar'), 'banheiro', 200, 'livre', [0.65, 0.65]],

  ['cerca', t('Cerca branca'), 'fora', 20, 'parede', 3, 'cerca'],
  ['cerca_viva', t('Cerca viva'), 'fora', 20, 'parede', 3, 'cerca'],
  ['caminho', t('Caminho de pedra'), 'fora', 40, 'celula', [1, 1], 'chao'],
  ['arvore', t('Árvore'), 'fora', 80, 'livre', [1, 1]],
  ['arvore_florida', t('Árvore florida'), 'fora', 120, 'livre', [1, 1]],
  ['palmeira', t('Palmeira'), 'fora', 140, 'livre', [1, 1]],
  ['cipreste', t('Cipreste'), 'fora', 60, 'livre', [0.9, 0.9]],
  ['arbusto', t('Arbusto'), 'fora', 10, 'livre', [0.9, 0.9]],
  ['arbusto_florido', t('Hortênsia'), 'fora', 18, 'livre', [1, 1]],
  ['capim', t('Capim ornamental'), 'fora', 12, 'livre', [0.9, 0.9]],
  ['folhagens', t('Folhagens tropicais'), 'fora', 25, 'livre', [1.2, 1.2]],
  ['canteiro', t('Canteiro de flores'), 'fora', 30, 'livre', [2, 0.6]],
  ['vaso_jardim', t('Vaso de jardim'), 'fora', 35, 'livre', [0.7, 0.7]],
  ['gramado', t('Gramado'), 'fora', 25, 'celula', [1, 1], 'chao'],
  ['correio', t('Caixa de correio'), 'fora', 15, 'livre', [0.4, 0.5]],
  ['piscina', t('Piscina (6 × 3 m)'), 'fora', 900, 'celula', [2, 1], 'chao'],
  ['guarda_sol', t('Mesa com guarda-sol'), 'fora', 120, 'livre', [2.8, 2.8]],
  ['churrasqueira', t('Churrasqueira'), 'fora', 150, 'livre', [1.2, 0.8]],
];

/** @type {ReadonlyMap<string, {id: string, nome: string, aba: string, valor: string, preco: number, encaixe: 'celula'|'parede'|'livre', medida: number|number[], camada: string|null}>} */
export const PECAS = new Map(
  lista.map(([id, nome, aba, preco, encaixe, medida, camada = null]) => [
    id,
    { id, nome, aba, valor: ABAS.find((a) => a.id === aba).valor, preco, encaixe, medida, camada },
  ])
);

/**
 * Os acabamentos da casa inteira. Trocar não muda o valor. `metros` (quanto a textura cobre) divide a grade de 3 m, para
 * o desenho continuar de uma peça para a outra sem emenda.
 */
export const ACABAMENTOS = {
  parede: [
    { id: 'tabua_branca', nome: t('Tábuas brancas'), cor: 0xf1efe8, desenho: 'tabua' },
    { id: 'tabua_azul', nome: t('Tábuas azuis'), cor: 0x7f9db5, desenho: 'tabua' },
    { id: 'tabua_creme', nome: t('Tábuas creme'), cor: 0xe3d3a8, desenho: 'tabua' },
    { id: 'tabua_verde', nome: t('Tábuas verdes'), cor: 0x93a88b, desenho: 'tabua' },
    { id: 'tijolo', nome: t('Tijolinho'), cor: 0xffffff, textura: 'tijolo', metros: 1.5 },
    { id: 'reboco', nome: t('Reboco claro'), cor: 0xfffaf0, textura: 'reboco', metros: 3 },
  ],
  telha: [
    { id: 'cinza', nome: t('Telha cinza'), cor: 0xffffff, textura: 'telha_cinza', metros: 1.5 },
    {
      id: 'ceramica',
      nome: t('Telha cerâmica'),
      cor: 0xffffff,
      textura: 'telha_ceramica',
      metros: 3,
    },
    { id: 'grafite', nome: t('Telha grafite'), cor: 0x777b84, textura: 'telha_cinza', metros: 1.5 },
  ],
  moldura: [
    { id: 'branca', nome: t('Molduras brancas'), cor: 0xfafafa },
    { id: 'preta', nome: t('Molduras pretas'), cor: 0x24262a },
    { id: 'madeira', nome: t('Molduras de madeira'), cor: 0x9a6b41 },
  ],
  porta: [
    { id: 'vermelha', nome: t('Porta vermelha'), cor: 0x8c2f2b },
    { id: 'azul', nome: t('Porta azul'), cor: 0x2c4a6b },
    { id: 'verde', nome: t('Porta verde'), cor: 0x35543f },
    { id: 'natural', nome: t('Porta de madeira'), cor: 0x8a5a34 },
  ],
};
