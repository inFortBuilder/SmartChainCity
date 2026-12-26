/**
 * As casas prontas da biblioteca: montadas com as mesmas peças do catálogo, servem de compra, de aluguel ou de ponto
 * de partida. A frente de todas fica no +z (a rua).
 *
 * Dois miolos mobiliados, de 12 × 6 m, dão as seis casas: `terrea` (sala e cozinha no meio, quartos dos lados) e
 * `sobrado` (dois andares). Cada casa muda a fachada, as alas, o telhado e o jardim.
 * tests/casa.test.js confere que nenhum móvel atravessa outro móvel ou parede, nem tapa uma porta.
 */
import { t } from '../i18n/index.js';
import { encaixar, novaCasa, por } from './casa.js';

/** Monta uma casa com uma função que recebe `P(peça, x, z, giro, andar)`. */
function montar(nome, cores, desenhar) {
  const casa = novaCasa();
  casa.nome = nome;
  Object.assign(casa.cores, cores);
  desenhar((p, x, z, g = 0, a = 0) => {
    if (!por(casa, { p, a, g, ...encaixar(p, x, z, g) })) throw new Error(`${nome}: ${p}`);
  });
  return casa;
}

const COLUNAS = [-4.5, -1.5, 1.5, 4.5];

/** Uma fileira de peças, uma por coluna. */
const fila = (P, pecas, xs, z, g, a) => pecas.forEach((p, i) => p && P(p, xs[i], z, g, a));

function pisos(P, xs, a, { forro = true, sem = [], semForro = [] } = {}) {
  for (const x of xs)
    for (const z of [-1.5, 1.5]) {
      if (!sem.includes(`${x}/${z}`)) P('piso', x, z, 0, a);
      if (forro && !semForro.includes(`${x}/${z}`)) P('forro', x, z, 0, a);
    }
}

/** Duas águas com a cumeeira no meio da casa de 6 m, e o triângulo de parede em cada ponta. */
function telhado(P, xs, a, pontas) {
  for (const x of xs) {
    P('telhado', x, 1.5, 0, a);
    P('telhado', x, -1.5, 2, a);
  }
  for (const x of pontas) {
    P('empena', x, 1.5, 1, a);
    P('empena', x, -1.5, 3, a);
  }
}

function lajeComMureta(P, xs, a, pontas) {
  for (const x of xs) {
    P('laje', x, 1.5, 0, a);
    P('laje', x, -1.5, 0, a);
    P('platibanda', x, 3, 0, a);
    P('platibanda', x, -3, 2, a);
  }
  for (const [x, g] of pontas) for (const z of [-1.5, 1.5]) P('platibanda', x, z, g, a);
}

function terrea(P, { frente, fundos, direita = ['parede', 'parede'] }) {
  pisos(P, COLUNAS, 0);
  fila(P, frente, COLUNAS, 3, 0);
  fila(P, fundos, COLUNAS, -3, 2);
  P('parede_janela', -6, 1.5, 3);
  P('parede', -6, -1.5, 3);
  P(direita[0], 6, 1.5, 1);
  P(direita[1], 6, -1.5, 1);
  for (const z of [-1.5, 1.5]) P('interna_porta', -3, z, 1);
  P('interna', -4.5, 0);
  P('interna', 3, 1.5, 1);
  P('interna_porta', 3, -1.5, 1);
  // Cozinha e jantar.
  P('geladeira', -2.5, -2.5);
  P('pia_cozinha', -1.6, -2.6);
  P('fogao', -0.8, -2.6);
  P('mesa_jantar', -0.6, -1.2);
  // Sala.
  P('tv', 2.6, 1.4, 3);
  P('sofa', -0.4, 1.5, 1);
  P('tapete', 1, 1.5, 1);
  P('mesa_centro', 1, 1.5, 1);
  P('planta', 2.6, -0.2);
  // Quarto de solteiro.
  P('cama_solteiro', -4.8, 2.3, 1);
  P('escrivaninha', -5, 0.7);
  // Banheiro.
  P('vaso', -3.7, -2.5);
  P('banheira', -5.4, -1.9, 1);
  P('pia_banheiro', -4.6, -0.4, 2);
  P('lavadora', -4.5, -2.5);
  // Quarto de casal.
  P('cama_casal', 4.8, 1.5, 3);
  P('criado_mudo', 5.6, 0.3, 3);
  P('criado_mudo', 5.6, 2.6, 3);
  P('guarda_roupa', 4.9, -2.6);
  P('comoda', 5.6, -1.2, 3);
}

function sobrado(
  P,
  { esquerdaFundos = 'parede_janela', esquerdaFrente = 'parede', mesa = -4.9 } = {}
) {
  // Térreo: jantar, escada e cozinha nos fundos; sala na frente; quarto de hóspedes e banheiro à direita.
  pisos(P, COLUNAS, 0, { semForro: ['-1.5/-1.5'] }); // a escada passa por ali
  fila(
    P,
    ['parede_janela_dupla', 'parede_porta', 'parede_janela_dupla', 'parede_janela'],
    COLUNAS,
    3,
    0
  );
  fila(P, ['parede_porta_vidro', 'parede', 'parede_janela', 'parede_janela_alta'], COLUNAS, -3, 2);
  P(esquerdaFrente, -6, 1.5, 3);
  P(esquerdaFundos, -6, -1.5, 3);
  P('parede', 6, 1.5, 1);
  P('parede', 6, -1.5, 1);
  P('interna_porta', 3, 1.5, 1);
  P('interna_porta', 3, -1.5, 1);
  P('interna', 4.5, 0);
  P('mesa_jantar', mesa, -0.9, 1); // encostada à esquerda, deixa a passagem para a escada
  P('escada', -1.5, -2.4, 3);
  P('geladeira', 0.6, -2.5);
  P('pia_cozinha', 1.5, -2.6);
  P('fogao', 2.3, -2.6);
  P('ilha', 1.2, -0.9);
  P('tv', -5.6, 1.5, 1);
  P('tapete', -4.3, 1.5, 1);
  P('mesa_centro', -4.2, 1.5, 1);
  P('sofa', -2.9, 1.5, 3);
  P('estante', 2.7, 0.3, 3);
  P('poltrona', 1.2, 2.3, 2);
  P('luminaria', 2.1, 2.6);
  P('cama_casal', 4.8, 1.9, 3);
  P('guarda_roupa', 4.9, 0.4);
  P('vaso', 4.1, -2.5);
  P('chuveiro', 5.3, -2.3);
  P('pia_banheiro', 4.4, -0.4, 2);
  P('lavadora', 5.4, -0.5, 2);

  // Andar de cima: suíte à esquerda, sala de leitura na chegada da escada, quarto e banheiro à direita.
  pisos(P, COLUNAS, 1, { sem: ['-1.5/-1.5'] });
  fila(
    P,
    ['parede_janela_dupla', 'parede_janela', 'parede_janela_dupla', 'parede_janela'],
    COLUNAS,
    3,
    0,
    1
  );
  fila(
    P,
    ['parede_janela_alta', 'parede_janela', 'parede', 'parede_janela_alta'],
    COLUNAS,
    -3,
    2,
    1
  );
  for (const z of [-1.5, 1.5]) {
    P('parede', -6, z, 3, 1);
    P('parede', 6, z, 1, 1);
  }
  P('interna', -3, -1.5, 1, 1);
  P('interna', -1.5, 0, 0, 1);
  P('interna_porta', -4.5, 0, 0, 1);
  P('interna_porta', 0, 1.5, 1, 1);
  P('interna_vao', 1.5, 0, 0, 1);
  P('interna_porta', 3, -1.5, 1, 1);
  P('interna_porta', 3, 1.5, 1, 1);
  P('interna', 4.5, 0, 0, 1);
  P('cama_casal', -4.8, 1.5, 1, 1);
  P('criado_mudo', -5.6, 2.6, 1, 1);
  P('guarda_roupa', -1.6, 0.4, 0, 1);
  P('comoda', -2.2, 2.6, 2, 1);
  P('banheira', -5.4, -1.9, 1, 1);
  P('vaso', -3.6, -2.5, 0, 1);
  P('pia_banheiro', -3.4, -1.2, 3, 1);
  P('estante', 1.5, -2.7, 0, 1);
  P('poltrona', 1.5, 2.3, 2, 1);
  P('luminaria', 2.4, 2.6, 0, 1);
  P('planta', 0.5, 2.6, 0, 1);
  P('cama_solteiro', 4.8, 2.3, 3, 1);
  P('escrivaninha', 4.9, 0.7, 0, 1);
  P('vaso', 4.1, -2.5, 0, 1);
  P('chuveiro', 5.3, -2.3, 0, 1);
  P('pia_banheiro', 4.6, -0.4, 2, 1);
}

/** A cerca da frente, com a passagem do caminho, a caixa de correio, uma árvore na frente e outra nos fundos. */
function jardim(
  P,
  { xs, entrada, z = 10.5, cerca = 'cerca', passagens = [entrada], arvores = ['arvore', 'arvore'] }
) {
  const linha = z - 1.5 + 3;
  for (const x of xs) if (!passagens.includes(x)) P(cerca, x, linha);
  P('correio', entrada + 1.3, linha - 0.6);
  P(arvores[0], xs[0] + 0.5, linha - 3);
  P(arvores[1], xs.at(-1) - 0.5, -6);
}

function compacta(P) {
  // 9 × 6 m, de −4,5 a 4,5; a grade pede linhas em múltiplos de 3, então a casa inteira anda 1,5 m.
  const Q = (p, x, z, g, a) => P(p, x + 1.5, z, g, a);
  const xs = [-3, 0, 3];
  pisos(Q, xs, 0);
  fila(Q, ['parede_janela_dupla', 'parede_porta', 'parede_janela'], xs, 3, 0);
  fila(Q, ['parede_janela', 'parede_janela', 'parede_janela_alta'], xs, -3, 2);
  Q('parede', -4.5, 1.5, 3);
  Q('parede_janela', -4.5, -1.5, 3);
  Q('parede', 4.5, 1.5, 1);
  Q('parede', 4.5, -1.5, 1);
  Q('interna_porta', 1.5, 1.5, 1);
  Q('interna_porta', 1.5, -1.5, 1);
  Q('interna', 3, 0);
  telhado(Q, xs, 1, [-4.5, 4.5]);
  Q('geladeira', -4, -2.5);
  Q('bancada', -3.1, -2.6);
  Q('pia_cozinha', -2.1, -2.6);
  Q('fogao', -1.3, -2.6);
  Q('mesa_jantar', -0.2, -1.3);
  Q('tv', -4.1, 1.5, 1);
  Q('tapete', -2.7, 1.5, 1);
  Q('mesa_centro', -2.6, 1.5, 1);
  Q('sofa', -1.3, 1.5, 3);
  Q('planta', 1.1, 2.6);
  Q('cama_casal', 3.3, 2, 3);
  Q('guarda_roupa', 3.4, 0.4);
  Q('vaso', 2.2, -2.5);
  Q('banheira', 3.5, -2.4);
  Q('pia_banheiro', 3.6, -0.4, 2);
  Q('lavadora', 2, -0.5, 2);
  Q('degraus', 0, 3.4);
  for (const z of [4.5, 7.5]) Q('caminho', 0, z);
  Q('canteiro', -3, 3.5);
  Q('canteiro', 3, 3.5);
  jardim(P, { xs: [-7.5, -4.5, -1.5, 1.5, 4.5, 7.5], entrada: 1.5, z: 7.5 });
}

function comVaranda(P) {
  terrea(P, {
    frente: ['parede_janela', 'parede_porta', 'parede_janela_dupla', 'parede_janela_dupla'],
    fundos: ['parede_janela_alta', 'parede_janela', 'parede_porta_vidro', 'parede'],
  });
  telhado(P, COLUNAS, 1, [-6, 6]);
  for (const x of COLUNAS) {
    P('varanda', x, 4.5);
    if (x !== -1.5) P('guarda_corpo', x, 6);
  }
  for (const x of [-6, 6]) P('guarda_corpo', x, 4.5, 1);
  P('chamine', 2.1, -0.9, 0, 1);
  P('degraus', -1.5, 6.3);
  P('caminho', -1.5, 7.5);
  P('caminho', -1.5, 10.5);
  P('deck', 1.5, -4.5);
  P('guarda_sol', 1.5, -7.5);
  P('churrasqueira', 5, -7);
  for (const x of [-4.5, 1.5, 4.5]) P('arbusto_florido', x, 6.8);
  jardim(P, {
    xs: [-7.5, -4.5, -1.5, 1.5, 4.5, 7.5],
    entrada: -1.5,
    arvores: ['arvore_florida', 'arvore'],
  });
}

/** A garagem de 3 × 6 m, encostada à direita da casa. */
function garagem(P) {
  pisos(P, [7.5], 0, { forro: false });
  P('parede_garagem', 7.5, 3);
  P('parede_janela_alta', 7.5, -3, 2);
  P('parede', 9, 1.5, 1);
  P('parede', 9, -1.5, 1);
  P('bancada', 7.1, -2.6);
  P('bancada', 8.1, -2.6);
  for (const z of [4.5, 7.5, 10.5]) P('caminho', 7.5, z);
}

function comGaragem(P) {
  terrea(P, {
    frente: ['parede_janela_dupla', 'parede_porta', 'parede_janela_dupla', 'parede_janela'],
    fundos: ['parede_janela_alta', 'parede_janela', 'parede_porta_vidro', 'parede'],
  });
  garagem(P);
  telhado(P, [...COLUNAS, 7.5], 1, [-6, 9]);
  P('varanda', -1.5, 4.5);
  P('degraus', -1.5, 6.3);
  P('caminho', -1.5, 7.5);
  P('caminho', -1.5, 10.5);
  P('canteiro', 1.5, 3.5);
  P('canteiro', 4.5, 3.5);
  P('canteiro', -4.5, 3.5);
  P('deck', 1.5, -4.5);
  P('piscina', 0, -7.5);
  P('guarda_sol', 5.5, -7.5);
  P('folhagens', -4.2, -7.5);
  jardim(P, {
    xs: [-7.5, -4.5, -1.5, 1.5, 4.5, 7.5, 10.5],
    entrada: -1.5,
    passagens: [-1.5, 7.5],
    cerca: 'cerca_viva',
  });
}

function moderna(P) {
  terrea(P, {
    frente: ['parede_janela', 'parede_porta', 'parede_porta_vidro', 'parede_janela_dupla'],
    fundos: ['parede_janela_alta', 'parede_janela', 'parede_porta_vidro', 'parede'],
  });
  lajeComMureta(P, COLUNAS, 1, [
    [-6, 3],
    [6, 1],
  ]);
  for (const x of COLUNAS) P('deck', x, 4.5);
  P('deck', 1.5, -4.5);
  P('deck', -1.5, -4.5);
  P('piscina', 3, 7.5);
  P('caminho', -1.5, 7.5);
  P('caminho', -1.5, 10.5);
  P('guarda_sol', -4.5, 7.4);
  P('churrasqueira', 4.5, -5);
  P('vaso_jardim', 5.5, 5.5);
  P('vaso_jardim', -5.5, 5.5);
  for (const x of [1.2, 2.6, 4]) P('capim', x, 10.6);
  jardim(P, {
    xs: [-7.5, -4.5, -1.5, 1.5, 4.5, 7.5],
    entrada: -1.5,
    cerca: 'cerca_viva',
    arvores: ['palmeira', 'palmeira'],
  });
}

function sobradoFamilia(P) {
  sobrado(P);
  telhado(P, COLUNAS, 2, [-6, 6]);
  P('varanda', -1.5, 4.5);
  P('varanda', 1.5, 4.5);
  P('guarda_corpo', 1.5, 6);
  P('degraus', -1.5, 6.3);
  P('caminho', -1.5, 7.5);
  P('caminho', -1.5, 10.5);
  P('deck', -4.5, -4.5);
  P('guarda_sol', -4.5, -7.5);
  for (const x of [-5.4, 5.4]) P('arbusto', x, 3.8);
  for (const x of [-3.9, 3.9]) P('arbusto_florido', x, 3.8);
  jardim(P, {
    xs: [-7.5, -4.5, -1.5, 1.5, 4.5, 7.5],
    entrada: -1.5,
    arvores: ['arvore', 'arvore_florida'],
  });
}

function casarao(P) {
  sobrado(P, { mesa: -4.4, esquerdaFundos: 'interna_vao', esquerdaFrente: 'interna' });
  telhado(P, COLUNAS, 2, [-6, 6]);
  garagem(P);
  lajeComMureta(P, [7.5], 1, [[9, 1]]);
  // A ala da lareira, à esquerda, aberta para a sala de jantar.
  const ala = [-10.5, -7.5];
  pisos(P, ala, 0);
  fila(P, ['parede_janela_dupla', 'parede_janela_dupla'], ala, 3, 0);
  fila(P, ['parede_porta_vidro', 'parede_janela'], ala, -3, 2);
  P('parede', -12, 1.5, 3);
  P('parede', -12, -1.5, 3);
  telhado(P, ala, 1, [-12]);
  P('chamine', -11.6, 1.1, 0, 1);
  P('lareira', -11.6, 1.1, 1);
  P('tapete', -9.8, 1.1, 1);
  P('mesa_centro', -9.8, 1.1, 1);
  P('sofa', -8.3, 1.1, 3);
  P('poltrona', -10, 2.4, 2);
  P('estante', -6.3, 2.2, 3);
  P('escrivaninha', -7.7, -2.2);
  P('planta', -11.6, -0.9);
  for (const x of COLUNAS) {
    P('varanda', x, 4.5);
    if (x !== -1.5) P('guarda_corpo', x, 6);
  }
  for (const x of [-6, 6]) P('guarda_corpo', x, 4.5, 1);
  P('degraus', -1.5, 6.3);
  P('caminho', -1.5, 7.5);
  P('caminho', -1.5, 10.5);
  for (const x of [-10.5, -7.5]) P('canteiro', x, 3.5);
  for (const x of [-10.5, -7.5, -4.5]) P('deck', x, -4.5);
  P('piscina', -9, -7.5);
  P('guarda_sol', -3.8, -7.5);
  P('churrasqueira', 0, -5);
  P('arvore_florida', 10.5, 8);
  for (const x of [-3.6, 0.6]) P('cipreste', x, 10.6);
  P('folhagens', -11.4, -5.4);
  jardim(P, {
    xs: [-13.5, -10.5, -7.5, -4.5, -1.5, 1.5, 4.5, 7.5, 10.5],
    entrada: -1.5,
    passagens: [-1.5, 7.5],
  });
}

/** Os modelos, do menor valor ao maior. */
export const MODELOS = [
  {
    id: 'compacta',
    descricao: t('Um quarto, com sala e cozinha juntas.'),
    casa: montar(t('Casa Compacta'), { parede: 'tabua_azul' }, compacta),
  },
  {
    id: 'varanda',
    descricao: t('Varanda na frente toda e deck nos fundos.'),
    casa: montar(t('Casa com Varanda'), { porta: 'azul' }, comVaranda),
  },
  {
    id: 'moderna',
    descricao: t('Laje reta, muito vidro e piscina na frente.'),
    casa: montar(
      t('Casa Moderna'),
      { parede: 'reboco', moldura: 'preta', porta: 'natural' },
      moderna
    ),
  },
  {
    id: 'garagem',
    descricao: t('Garagem, piscina e telhado de cerâmica.'),
    casa: montar(
      t('Casa com Garagem'),
      { parede: 'reboco', telha: 'ceramica', porta: 'natural' },
      comGaragem
    ),
  },
  {
    id: 'sobrado',
    descricao: t('Dois andares, com suíte e quarto de hóspedes.'),
    casa: montar(t('Sobrado Família'), { parede: 'tabua_creme', porta: 'verde' }, sobradoFamilia),
  },
  {
    id: 'casarao',
    descricao: t('Dois andares, sala com lareira, garagem e piscina.'),
    casa: montar(t('Casarão'), { parede: 'tijolo', telha: 'grafite' }, casarao),
  },
];
