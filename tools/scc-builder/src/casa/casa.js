/**
 * A casa modular, `scc.casa/v1`: a lista de peças do catálogo com o lugar de cada uma, e as contas em cima dela
 * (encaixe, valor, área). Sem Three.js nem tela: o editor, os cards e os testes usam as mesmas funções.
 *
 * Coordenadas em metros, com a origem no meio do terreno: x para a direita, z para a frente (a rua fica no +z).
 * `a` é o andar (0: térreo; o telhado de uma casa térrea fica no 1) e `g` são os quartos de volta (0 a 3).
 *
 * A cerca em cima da divisa de um lote (lote.js) sai da grade: `r` é o rumo dela em graus e `l` o comprimento. A
 * `planta` diz em que lote e em que ponto dele a casa está.
 */
import { ACABAMENTOS, GRADE, PECAS } from './catalogo.js';

export const FORMATO = 'scc.casa/v1';
export const MAX_PECAS = 1000;
export const MAX_ANDAR = 4;
/** Até onde a casa e o jardim vão, a partir do meio do terreno. */
export const LIMITE = 30;
/** A cerca da divisa vai até o fim do lote; os da área rural passam de 200 m. */
const LIMITE_DIVISA = 400;
export const PASSO_LIVRE = 0.1;
const MAX_NOME = 40;

/** Por dia de aluguel, em milésimos do valor da casa, e a parte do dono: as regras do Bairro de Férias. */
const ALUGUEL_POR_MIL = 3;
const PARTE_DO_DONO = 0.9;

export const novaCasa = () => ({
  nome: '',
  cores: Object.fromEntries(Object.entries(ACABAMENTOS).map(([k, v]) => [k, v[0].id])),
  pecas: [],
  planta: null,
});

const multiplo = (v, passo, desvio = 0) => Math.round((v - desvio) / passo) * passo + desvio;
/** Sem o -0 e sem as sobras da conta em ponto flutuante (0,1 × 3), que fariam dois lugares iguais parecerem diferentes. */
const semMenosZero = (v) => Math.round(v * 100) / 100 + 0;

/** O lugar certo da peça na grade, perto de (x, z). */
export function encaixar(id, x, z, giro = 0) {
  const p = PECAS.get(id);
  const deLado = giro % 2 === 1;
  if (p.encaixe === 'livre') {
    return { x: semMenosZero(multiplo(x, PASSO_LIVRE)), z: semMenosZero(multiplo(z, PASSO_LIVRE)) };
  }
  // Quantas células a peça ocupa em cada eixo; a parede ocupa 0 no eixo da espessura (fica na linha).
  const [nx, nz] = p.encaixe === 'parede' ? [p.medida / GRADE, 0] : p.medida;
  const [cx, cz] = deLado ? [nz, nx] : [nx, nz];
  const desvio = (n) => (n % 2 === 1 ? GRADE / 2 : 0);
  return {
    x: semMenosZero(multiplo(x, GRADE, desvio(cx))),
    z: semMenosZero(multiplo(z, GRADE, desvio(cz))),
  };
}

/**
 * O lugar e o giro da parede perto de (x, z): vai para a linha da grade mais próxima e, se só um dos lados dela tem piso,
 * vira a face de fora para o lado sem piso.
 */
export function encaixarParede(casa, id, x, z, andar) {
  const longeX = Math.abs(x - multiplo(x, GRADE));
  const longeZ = Math.abs(z - multiplo(z, GRADE));
  const deLado = longeX < longeZ;
  const lugar = encaixar(id, x, z, deLado ? 1 : 0);
  const m = GRADE / 2;
  const temPiso = (dx, dz) =>
    casa.pecas.some(
      (o) => o.p === 'piso' && o.a === andar && o.x === lugar.x + dx && o.z === lugar.z + dz
    );
  const [aFrente, atras] = deLado
    ? [temPiso(m, 0), temPiso(-m, 0)]
    : [temPiso(0, m), temPiso(0, -m)];
  return { ...lugar, g: (deLado ? 1 : 0) + (aFrente && !atras ? 2 : 0) };
}

const naDivisa = (o) => o.r !== undefined;
const dentro = (v, limite) => Math.abs(v) <= limite;

/** Duas peças que não podem dividir o lugar: a mesma camada, no mesmo ponto e no mesmo sentido. */
function mesmoLugar(a, b) {
  const pa = PECAS.get(a.p);
  const pb = PECAS.get(b.p);
  if (a.a !== b.a || a.x !== b.x || a.z !== b.z) return false;
  if (!pa.camada || pa.camada !== pb.camada) return a.p === b.p && a.g === b.g;
  return pa.encaixe !== 'parede' || naDivisa(a) || naDivisa(b) || a.g % 2 === b.g % 2;
}

/**
 * Põe a peça, no lugar da que já ocupava o mesmo ponto. Devolve a peça posta, ou null se ela não cabe (fora do
 * terreno, andar demais ou casa cheia).
 */
export function por(casa, peca) {
  const limite = naDivisa(peca) ? LIMITE_DIVISA : LIMITE;
  if (!PECAS.has(peca.p) || !dentro(peca.x, limite) || !dentro(peca.z, limite)) return null;
  if (!Number.isInteger(peca.a) || peca.a < 0 || peca.a > MAX_ANDAR) return null;
  const nova = { p: peca.p, x: peca.x, z: peca.z, a: peca.a, g: ((peca.g % 4) + 4) % 4 };
  if (naDivisa(peca)) Object.assign(nova, { r: peca.r, l: peca.l });
  const resto = casa.pecas.filter((o) => !mesmoLugar(o, nova));
  if (resto.length >= MAX_PECAS) return null;
  casa.pecas = [...resto, nova];
  return nova;
}

export function tirar(casa, peca) {
  casa.pecas = casa.pecas.filter((o) => o !== peca);
}

/** Muda uma peça de lugar ou de giro. Devolve a peça nova, ou null se ela não cabe ali (e aí nada muda). */
export function mover(casa, peca, mudanca) {
  const antes = casa.pecas;
  casa.pecas = antes.filter((o) => o !== peca);
  const alvo = { ...peca, ...mudanca };
  const lugar = naDivisa(alvo) ? {} : encaixar(peca.p, alvo.x, alvo.z, alvo.g);
  const nova = por(casa, { ...alvo, ...lugar });
  if (!nova) casa.pecas = antes;
  return nova;
}

/** O valor em THALER por grupo, a área, os cômodos que contam no card e o aluguel sugerido. */
export function resumo(casa) {
  const r = {
    estrutura: 0,
    moveis: 0,
    externo: 0,
    total: 0,
    area: 0,
    camas: 0,
    banheiros: 0,
    andares: 0,
  };
  const pisos = new Set();
  for (const o of casa.pecas) {
    const p = PECAS.get(o.p);
    r[p.valor] += p.preco;
    if (o.p === 'piso') {
      r.area += GRADE * GRADE;
      pisos.add(o.a);
    }
    if (o.p.startsWith('cama_')) r.camas += 1;
    if (o.p === 'vaso') r.banheiros += 1;
  }
  r.total = r.estrutura + r.moveis + r.externo;
  r.andares = pisos.size;
  r.aluguelDia = r.total ? Math.max(1, Math.round((r.total * ALUGUEL_POR_MIL) / 1000)) : 0;
  r.donoEm30Dias = Math.floor(r.aluguelDia * 30 * PARTE_DO_DONO);
  return r;
}

/** Quantas de cada peça, da que mais pesa no valor para a que menos pesa. */
export function contagem(casa) {
  const n = new Map();
  for (const o of casa.pecas) n.set(o.p, (n.get(o.p) ?? 0) + 1);
  return [...n]
    .map(([id, quantas]) => ({
      peca: PECAS.get(id),
      quantas,
      total: quantas * PECAS.get(id).preco,
    }))
    .sort((a, b) => b.total - a.total);
}

export const escreverCasa = (casa) => ({
  formato: FORMATO,
  nome: casa.nome,
  cores: { ...casa.cores },
  ...(casa.planta ? { planta: { ...casa.planta } } : {}),
  pecas: casa.pecas.map(({ p, x, z, a, g, r, l }) =>
    r === undefined ? { p, x, z, a, g } : { p, x, z, a, g, r, l }
  ),
});

/** Lê um arquivo. Devolve null se não for uma casa; a peça que não existe ou não cabe fica de fora. */
export function lerCasa(j) {
  if (j?.formato !== FORMATO || !Array.isArray(j.pecas)) return null;
  const casa = novaCasa();
  if (typeof j.nome === 'string') casa.nome = j.nome.slice(0, MAX_NOME);
  for (const [k, opcoes] of Object.entries(ACABAMENTOS))
    if (opcoes.some((o) => o.id === j.cores?.[k])) casa.cores[k] = j.cores[k];
  const { lote, x, z, rotacao } = j.planta ?? {};
  if ([lote, x, z, rotacao].every(Number.isFinite)) casa.planta = { lote, x, z, rotacao };
  for (const o of j.pecas.slice(0, MAX_PECAS)) {
    if (!PECAS.has(o?.p) || ![o.x, o.z, o.a, o.g].every(Number.isFinite)) continue;
    if (PECAS.get(o.p).camada === 'cerca' && Number.isFinite(o.r) && o.l > 0 && o.l <= GRADE) {
      por(casa, { p: o.p, a: o.a, g: 0, x: o.x, z: o.z, r: o.r, l: o.l });
      continue;
    }
    const g = Math.round(o.g) & 3;
    por(casa, { p: o.p, a: o.a, g, ...encaixar(o.p, o.x, o.z, g) });
  }
  return casa;
}

export const copiarCasa = (casa) => lerCasa(escreverCasa(casa));
