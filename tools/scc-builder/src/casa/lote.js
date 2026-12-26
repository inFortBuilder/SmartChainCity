/**
 * O terreno da casa: o lote da cidade em volta da casa montada, com as divisas, o recuo e as cercas em cima delas.
 * Sem Three.js nem tela: o editor e os testes usam as mesmas funções, e o world confere outra vez na compra
 * (services/world/src/domain/modular-house.ts, com as mesmas contas).
 *
 * O lote vem do world em metros da cidade, [x, z]. A casa tem o próprio sistema (casa.js): a frente em +z. A `planta`
 * liga os dois: o ponto do lote em que fica a origem da casa e a rotação dela em graus, a mesma do rotation.y.
 *
 * PREMISSAS: um lado que muda de rumo menos de 6° segue o mesmo lado; a grade da casa encosta no recuo da frente e fica
 * no meio do lote, com o maior número de quadrados de 3 m que cabe entre os recuos dos lados.
 */
import { GRADE, PECAS } from './catalogo.js';
import { por } from './casa.js';

/** A folga da conta de "dentro do lote": os números do lote vêm em ponto flutuante de 32 bits. */
const FOLGA = 0.05;
/** No recuo, o eixo da parede é que conta: a meia espessura dela (10 cm) pode passar. */
const FOLGA_RECUO = 0.15;
/** A que distância da divisa a cerca encaixa nela. */
export const IMA_DIVISA = 1.5;

const cm = (v) => Math.round(v * 100) / 100 + 0;
const rad = (g) => (g * Math.PI) / 180;
const area = (p) =>
  p.reduce((s, [x, z], i) => {
    const [x2, z2] = p[(i + 1) % p.length];
    return s + (x * z2 - x2 * z) / 2;
  }, 0);

/** Da casa para o lote. */
export function paraLote(planta, [x, z]) {
  const [s, c] = [Math.sin(rad(planta.rotacao)), Math.cos(rad(planta.rotacao))];
  return [planta.x + x * c + z * s, planta.z - x * s + z * c];
}

/** Do lote para a casa. */
export function paraCasa(planta, [x, z]) {
  const [s, c] = [Math.sin(rad(planta.rotacao)), Math.cos(rad(planta.rotacao))];
  const [dx, dz] = [x - planta.x, z - planta.z];
  return [dx * c - dz * s, dx * s + dz * c];
}

/** Os cantos de verdade do polígono: sem pontos repetidos nem no meio de um lado reto. */
export function cantos(poligono) {
  let p = poligono.filter((a, i) => {
    const b = poligono[(i + 1) % poligono.length];
    return Math.hypot(b[0] - a[0], b[1] - a[1]) > 0.05;
  });
  for (let mudou = true; mudou && p.length > 3;) {
    mudou = false;
    for (let i = 0; i < p.length && p.length > 3; i++) {
      const [a, b, c] = [p.at(i - 1), p[i], p[(i + 1) % p.length]];
      const v = Math.atan2(c[1] - b[1], c[0] - b[0]) - Math.atan2(b[1] - a[1], b[0] - a[0]);
      if (Math.abs(Math.atan2(Math.sin(v), Math.cos(v))) > rad(6)) continue;
      p = p.filter((_, k) => k !== i);
      mudou = true;
      i--;
    }
  }
  return p;
}

/** Os lados do lote, com o comprimento e a normal para fora. */
export function lados(poligono) {
  const p = cantos(poligono);
  const s = area(p) > 0 ? 1 : -1;
  return p.map((a, i) => {
    const b = p[(i + 1) % p.length];
    const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
    return { a, b, l, n: [(s * (b[1] - a[1])) / l, (-s * (b[0] - a[0])) / l] };
  });
}

/** O lado da frente: o que olha para a rua (a direção vem do world) ou, sem ela, o mais comprido. */
export function ladoDaRua(ls, rua) {
  const nota = (l) => (rua ? l.n[0] * rua[0] + l.n[1] * rua[1] : l.l);
  return ls.reduce((m, l, i) => (nota(l) > nota(ls[m]) ? i : m), 0);
}

/** A planta com a frente da casa virada para o lado `frente`. */
export function plantaDe(ls, frente, regras) {
  const { n } = ls[frente];
  const rotacao = cm((Math.atan2(n[0], n[1]) * 180) / Math.PI);
  const girada = { x: 0, z: 0, rotacao };
  const pontos = ls.map((l) => paraCasa(girada, l.a));
  const xs = pontos.map((p) => p[0]);
  const zs = pontos.map((p) => p[1]);
  const [x0, x1] = [Math.min(...xs), Math.max(...xs)];
  // O lado da frente pode ser torto: a linha do recuo conta do ponto dele mais perto da casa.
  const zFrente = Math.min(...[ls[frente].a, ls[frente].b].map((p) => paraCasa(girada, p)[1]));
  const linha = zFrente - regras.frente;
  const colunas = Math.floor((x1 - x0 - 2 * regras.lado) / GRADE + 1e-6);
  const x = (x0 + x1) / 2 + (colunas % 2 ? GRADE / 2 : 0);
  const meio = (Math.min(...zs) + zFrente) / 2;
  const z = linha - Math.round((linha - meio) / GRADE) * GRADE;
  const o = paraLote(girada, [x, z]);
  return { x: cm(o[0]), z: cm(o[1]), rotacao };
}

/** O lote no sistema da casa: o que o editor desenha e confere. */
export function lotePara(planta, ls) {
  return ls.map((l) => {
    const [a, b] = [paraCasa(planta, l.a), paraCasa(planta, l.b)];
    const f = rad(planta.rotacao);
    const [nx, nz] = l.n;
    return {
      a,
      b,
      l: l.l,
      n: [nx * Math.cos(f) - nz * Math.sin(f), nx * Math.sin(f) + nz * Math.cos(f)],
    };
  });
}

// ------------------------------------------------------------------ cercas na divisa

export const ehCerca = (id) => PECAS.get(id)?.camada === 'cerca';

/** Em quantos pedaços a cerca de um lado se divide. */
const quantos = (l) => Math.max(1, Math.ceil(l.l / GRADE - 1e-6));

/** O pedaço `i` da cerca de um lado: o lado inteiro dividido em partes iguais de até 3 m. */
function pedaco(l, i) {
  const n = quantos(l);
  const t = (i + 0.5) / n;
  return {
    x: cm(l.a[0] + (l.b[0] - l.a[0]) * t),
    z: cm(l.a[1] + (l.b[1] - l.a[1]) * t),
    g: 0,
    r: Math.round((Math.atan2(l.n[0], l.n[1]) * 1800) / Math.PI) / 10 + 0,
    l: cm(Math.min(GRADE, l.l / n)),
  };
}

/** O lugar da cerca na divisa mais perto de (x, z), ou null se nenhuma está perto. */
export function encaixarDivisa(ls, x, z) {
  let melhor = null;
  for (const l of ls) {
    const [ux, uz] = [(l.b[0] - l.a[0]) / l.l, (l.b[1] - l.a[1]) / l.l];
    const t = Math.min(l.l, Math.max(0, (x - l.a[0]) * ux + (z - l.a[1]) * uz));
    const d = Math.hypot(x - l.a[0] - ux * t, z - l.a[1] - uz * t);
    if (d <= IMA_DIVISA && (!melhor || d < melhor.d)) melhor = { d, t, l };
  }
  if (!melhor) return null;
  const n = quantos(melhor.l);
  const i = Math.min(n - 1, Math.floor((melhor.t / melhor.l.l) * n));
  return pedaco(melhor.l, i);
}

export const semDivisas = (pecas) => pecas.filter((o) => !(ehCerca(o.p) && o.r !== undefined));

/** A distância de um ponto até o lado `l`. */
function ateOLado(x, z, l) {
  const t = ((x - l.a[0]) * (l.b[0] - l.a[0]) + (z - l.a[1]) * (l.b[1] - l.a[1])) / l.l ** 2;
  const k = Math.min(1, Math.max(0, t));
  return Math.hypot(x - l.a[0] - (l.b[0] - l.a[0]) * k, z - l.a[1] - (l.b[1] - l.a[1]) * k);
}

/**
 * Cerca o lote inteiro, com uma passagem na frente, no pedaço mais perto da porta da casa. A cerca da grade que corre
 * junto da divisa (a das casas prontas) sai: ficariam duas, uma atrás da outra.
 */
export function cercar(casa, ls, id, frente) {
  casa.pecas = semDivisas(casa.pecas).filter(
    (o) => !ehCerca(o.p) || ls.every((l) => ateOLado(o.x, o.z, l) > GRADE)
  );
  const porta = casa.pecas
    .filter((o) => o.a === 0 && o.p.startsWith('parede_porta'))
    .sort((a, b) => b.z - a.z)[0];
  ls.forEach((l, k) => {
    const n = quantos(l);
    const todos = Array.from({ length: n }, (_, i) => pedaco(l, i));
    const longe = (o) => Math.hypot(o.x - (porta?.x ?? 0), o.z - (porta?.z ?? 0));
    const vao =
      k === frente && n > 1 ? todos.reduce((m, o) => (longe(o) < longe(m) ? o : m)) : null;
    for (const lugar of todos) if (lugar !== vao) por(casa, { p: id, a: 0, ...lugar });
  });
}

/** Leva as cercas da divisa de uma planta para outra: elas ficam no lote quando a casa muda de frente. */
export function levarDivisas(pecas, de, para) {
  const gira = para.rotacao - de.rotacao;
  return pecas.map((o) => {
    if (!ehCerca(o.p) || o.r === undefined) return o;
    const [x, z] = paraCasa(para, paraLote(de, [o.x, o.z]));
    const r = ((((o.r - gira) % 360) + 540) % 360) - 180;
    return { ...o, x: cm(x), z: cm(z), r: Math.round(r * 10) / 10 + 0 };
  });
}

// ------------------------------------------------------------------ a casa cabe?

const cruz = (o, a, b) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);
function cruzam(a, b, c, d) {
  const [d1, d2, d3, d4] = [cruz(c, d, a), cruz(c, d, b), cruz(a, b, c), cruz(a, b, d)];
  return d1 * d2 < 0 && d3 * d4 < 0;
}
function pontoDentro([x, z], ls) {
  let dentro = false;
  for (const { a, b } of ls)
    if (a[1] > z !== b[1] > z && x < ((b[0] - a[0]) * (z - a[1])) / (b[1] - a[1]) + a[0])
      dentro = !dentro;
  return dentro;
}
/** O retângulo [x0, z0, x1, z1] está todo dentro do lote? Vale para lote côncavo. */
function dentroDoLote([x0, z0, x1, z1], ls) {
  const q = [
    [x0, z0],
    [x1, z0],
    [x1, z1],
    [x0, z1],
  ];
  return (
    q.every((p) => pontoDentro(p, ls)) &&
    !q.some((p, i) => ls.some((l) => cruzam(p, q[(i + 1) % 4], l.a, l.b)))
  );
}

/** O que a peça ocupa no chão, [x0, z0, x1, z1], com o giro dela. */
export function ocupa(o) {
  const p = PECAS.get(o.p);
  let [l, f] =
    p.encaixe === 'parede'
      ? [p.medida, 0.2]
      : p.encaixe === 'celula'
        ? p.medida.map((n) => n * GRADE)
        : p.medida;
  if (o.g % 2) [l, f] = [f, l];
  return [o.x - l / 2, o.z - f / 2, o.x + l / 2, o.z + f / 2];
}

/** A peça da casa que respeita o recuo. O deck, os degraus, os móveis e o jardim podem passar dele. */
const PODE_NO_RECUO = new Set(['deck', 'degraus', 'guarda_corpo']);
export const recua = (id) => PECAS.get(id).valor === 'estrutura' && !PODE_NO_RECUO.has(id);

function situacao(o, ls, regras) {
  // A cerca fica em cima da divisa: conta só o meio dela, com folga.
  if (ehCerca(o.p)) {
    const perto = ls.some((l) => ateOLado(o.x, o.z, l) <= FOLGA);
    return perto || pontoDentro([o.x, o.z], ls) ? 'ok' : 'fora';
  }
  const [x0, z0, x1, z1] = ocupa(o);
  if (!dentroDoLote([x0 + FOLGA, z0 + FOLGA, x1 - FOLGA, z1 - FOLGA], ls)) return 'fora';
  if (!recua(o.p)) return 'ok';
  const d = regras.lado - FOLGA_RECUO;
  // O recuo da frente conta na direção da frente da casa (+z).
  return dentroDoLote([x0 - d, z0 - d, x1 + d, z1 + regras.frente - FOLGA_RECUO], ls)
    ? 'ok'
    : 'recuo';
}

/** As peças fora do lote e as que passam do recuo. */
export function conferir(casa, ls, regras) {
  const r = { fora: [], recuo: [] };
  for (const o of casa.pecas) {
    const s = situacao(o, ls, regras);
    if (s !== 'ok') r[s].push(o);
  }
  return r;
}

/** Leva a casa toda (menos as cercas da divisa) um tanto para o lado. */
export function deslocar(casa, dx, dz) {
  return casa.pecas.map((o) =>
    ehCerca(o.p) && o.r !== undefined ? o : { ...o, x: cm(o.x + dx), z: cm(o.z + dz) }
  );
}

/** Gira a casa toda (menos as cercas da divisa) um quarto de volta em torno da origem dela. */
export function virarCasa(casa) {
  return casa.pecas.map((o) =>
    ehCerca(o.p) && o.r !== undefined ? o : { ...o, x: o.z + 0, z: -o.x + 0, g: (o.g + 1) % 4 }
  );
}

/** O que é do quintal, e não da casa: se não cabe no lote, muda de lugar ou sai. */
const doJardim = (o) => PECAS.get(o.p).valor === 'externo';

const batem = (a, b) => a[0] < b[2] && b[0] < a[2] && a[1] < b[3] && b[1] < a[3];

/**
 * O jardim que ficou fora do lote: a árvore, o arbusto e a mesa vão para o lugar livre mais perto; o que não acha lugar, e
 * o que segue a grade (caminho, piscina, cerca), sai. Devolve quantas peças saíram.
 */
function ajeitarJardim(casa, ls, regras) {
  const foraDele = (o) => doJardim(o) && situacao(o, ls, regras) === 'fora';
  const errados = casa.pecas.filter(foraDele);
  const ficam = casa.pecas.filter((o) => !errados.includes(o));
  const caixas = ficam.filter((o) => o.a === 0 && o.p !== 'caminho').map(ocupa);
  let sairam = 0;
  for (const o of errados) {
    let melhor = null;
    const ate = PECAS.get(o.p).encaixe === 'livre' ? 16 : -1;
    for (let i = -ate; i <= ate; i++)
      for (let k = -ate; k <= ate; k++) {
        const longe = Math.hypot(i, k);
        if (melhor && longe >= melhor.longe) continue;
        const nova = { ...o, x: cm(o.x + i / 2), z: cm(o.z + k / 2) };
        if (situacao(nova, ls, regras) !== 'ok') continue;
        const caixa = ocupa(nova);
        if (!caixas.some((c) => batem(c, caixa))) melhor = { longe, nova, caixa };
      }
    if (melhor) {
      ficam.push(melhor.nova);
      caixas.push(melhor.caixa);
    } else sairam++;
  }
  casa.pecas = ficam;
  return sairam;
}

/**
 * Põe a casa no lugar do lote em que menos peças ficam fora, o mais perto possível do recuo da frente. De frente para a
 * rua; só no lote estreito, em que ela não cabe assim, fica de lado. O jardim se ajeita em volta dela. Devolve quantas
 * peças do jardim não couberam e saíram.
 */
export function acomodar(casa, ls, regras) {
  let melhor = melhorLugar(casa, ls, regras);
  const virada = { ...casa };
  for (let g = 1; g < 4 && melhor.nota >= 1; g++) {
    virada.pecas = virarCasa(virada);
    const outro = melhorLugar(virada, ls, regras);
    if (outro.nota + 0.5 < melhor.nota) melhor = outro;
  }
  casa.pecas = melhor.pecas;
  return ajeitarJardim(casa, ls, regras);
}

function melhorLugar(casa, ls, regras) {
  let melhor = null;
  const alcance = 8;
  for (let i = -alcance; i <= alcance; i++)
    for (let k = -alcance; k <= alcance; k++) {
      const pecas = deslocar(casa, i * GRADE, k * GRADE);
      const teto = melhor?.nota ?? Infinity;
      let nota = Math.abs(i) * 0.02 - k * 0.01;
      for (const o of pecas) {
        const s = situacao(o, ls, regras);
        // O lugar é o da casa; o jardim só desempata.
        if (s !== 'ok') nota += doJardim(o) ? 0.005 : s === 'fora' ? 3 : 1;
        if (nota >= teto) break;
      }
      if (nota < teto) melhor = { nota, pecas };
    }
  return melhor;
}

/** O lote como o jogo o mostra: PIT-005001 é o de número 5000 (a mesma conta do lotCode do world). */
export const codigoDoLote = (id) => `PIT-${String(id + 1).padStart(6, '0')}`;

/** O número do lote a partir do que o jogador digitou: o código do jogo ou o número. NaN se não é nenhum dos dois. */
export function numeroDoLote(texto) {
  const [, codigo, numero] = /^(?:[a-z]{3}-0*(\d+)|(\d+))$/i.exec(texto.trim()) ?? [];
  return codigo ? Number(codigo) - 1 : numero ? Number(numero) : NaN;
}
