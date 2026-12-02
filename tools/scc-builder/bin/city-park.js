#!/usr/bin/env node
/**
 * O parque ecológico no vão em volta do Centro Administrativo, no desenho dos parques urbanos das fotos de referência:
 * um eixo formal (praça de entrada, escadaria, praça do chafariz e espelhos d'água descendo até o lago), um lago
 * orgânico com ilha, gazebo e ponte, o calçadão em volta do lago, pracinhas com gazebo, os equipamentos de lazer
 * (anfiteatro, pista de skate, cachorródromo, academia, mirante), trilhas em curva, bosques, canteiros, pedras,
 * bancos, mesas e postes, sobre um relevo de morros. Grava parque.json (o desenho) e parque.bin (a máscara e o relevo)
 * na pasta da cidade; o Unity monta o parque a partir deles (client-unity, ParqueCidade.cs).
 *
 *   node bin/city-park.js <pasta-da-cidade> [--raio 700] [--celula 2]
 *
 * Como:
 * 1. A área é o vão livre ligado à Prefeitura: células fora de lote e a 6 m ou mais do asfalto, até `--raio` m do
 *    prédio, sem as tiras finas (menos de 16 m) e sem a praça do prédio (a base com 12 m de folga).
 * 2. As entradas ficam na borda, de frente para a rua: a principal (a mais perto da Prefeitura) e mais quatro.
 * 3. O eixo: a praça do chafariz a ~60 m da entrada principal; o lago adiante, na direção do eixo, o maior que couber;
 *    entre a praça e o lago, os espelhos d'água em degraus. Depois, os equipamentos e duas pracinhas com gazebo perto
 *    do lago.
 * 4. O lago: o contorno orgânico (lakeOutline), a ilha com o gazebo e a ponte até o calçadão (6 m em volta da água).
 * 5. As trilhas ligam entradas, praças e equipamentos (árvore geradora mínima mais laços curtos): o caminho mais barato
 *    na grade, longe da borda, do lago e dos equipamentos, alisado em curvas; elas se juntam ao calçadão e ao eixo.
 * 6. O relevo: morros de até ~9 m (ruído em três escalas), baixando até o lago (o lago fica no fundo do vale) e até a
 *    borda; rampas suaves sob as trilhas; platôs nos equipamentos; o eixo plano até a escadaria da praça, que fica
 *    1,2 m acima; e o micro-relevo (ondulações de até ~30 cm) fora do que é pavimentado.
 * 7. As árvores formam bosques (plátanos verdes, uns poucos alaranjados), com coqueiros no eixo, na praça e na beira do
 *    lago; as plantas (arbustos, flores, samambaias) nos canteiros da praça, na beira das trilhas e sob os bosques; as
 *    pedras na orla do lago.
 *
 * Formato do parque.bin (little-endian): máscara Uint8 × (largura × altura), depois o relevo Int16 em cm × (largura ×
 * altura), linha a linha (z), da origem para +x. A grade sai recortada na caixa do parque.
 *
 * PREMISSAS: célula de 2 m; trilha de 3,5 m, calçadão de 5 m, eixo de 7 m; praça do chafariz com 24 m de raio, 1,2 m
 * acima da entrada; lago de até 84 m de raio (com o calçadão), a até 110 m da praça, água 12 cm acima do fundo; morros de até 9 m; bosques
 * onde o ruído passa de 0,55; até 1.100 árvores e 7.000 plantas (em touceiras de 2 ou 3 na beira dos caminhos); banco a cada ~24 m no calçadão e ~45 m nas trilhas;
 * poste a cada ~25 m no calçadão e ~30 m nas trilhas.
 */
import fs from 'node:fs';
import path from 'node:path';

import { lotIndex } from './lib/civic.js';
import {
  chaikin,
  chaikinClosed,
  cleanMask,
  distanceField,
  distanceToLine,
  floodRegion,
  insidePolygon,
  lakeOutline,
  offsetFromCenter,
  pathGraph,
  placeFeatures,
  routeCells,
  simplify,
  valueNoise,
} from './lib/park.js';
import { readCity, roadIndex } from './lib/road-index.js';

const args = process.argv.slice(2);
const flag = (name, fallback) => {
  const k = args.indexOf(`--${name}`);
  return k >= 0 ? Number(args[k + 1]) : fallback;
};
const cityDir = args.find((a, k) => !a.startsWith('--') && !args[k - 1]?.startsWith('--'));
if (!cityDir) {
  console.error('Uso: node bin/city-park.js <pasta-da-cidade> [--raio 700] [--celula 2]');
  process.exit(1);
}
const RAIO = flag('raio', 700);
const C = flag('celula', 2);
const t0 = Date.now();

/** As plantas e as pedras, na ordem dos índices do parque.json (os nomes dos modelos do Poly Haven). */
const PLANTAS = [
  'shrub_02',
  'shrub_03',
  'fern_02',
  'shrub_sorrel_01',
  'flower_gazania',
  'calathea_orbifolia_01',
];
const PEDRAS = ['rock_07', 'rock_09'];
const P = Object.fromEntries(PLANTAS.map((n, k) => [n, k]));

const read = (f) => JSON.parse(fs.readFileSync(path.join(cityDir, f), 'utf8'));
const civ = read('civico.json');
const meta = read('lotes.json');
const bin = fs.readFileSync(path.join(cityDir, 'lotes.bin'));
const n = meta.pontos,
  count = meta.resumo.total;
const polys = new Float32Array(bin.buffer, bin.byteOffset, count * n * 2);
const rings = Array.from({ length: count }, (_, i) =>
  Array.from({ length: n }, (_, k) => [polys[(i * n + k) * 2], polys[(i * n + k) * 2 + 1]])
);
const lots = lotIndex(rings);
const { isRoad } = roadIndex(await readCity(path.join(cityDir, 'cidade.glb')));

const r1 = (v) => Math.round(v * 10) / 10;
const r2 = (v) => Math.round(v * 100) / 100;
const suave = (e0, e1, v) => {
  const t = Math.min(1, Math.max(0, (v - e0) / (e1 - e0)));
  return t * t * (3 - 2 * t);
};
let semente = 1234567;
const rnd = () => {
  semente = (Math.imul(semente, 1664525) + 1013904223) >>> 0;
  return semente / 4294967296;
};

// ---------------------------------------------------------------- 1. a área
const [cx, cz] = civ.centro;
const [bw, , bd] = civ.modelo.tamanho_m;
const x0 = cx - RAIO,
  z0 = cz - RAIO;
const W = Math.ceil((2 * RAIO) / C),
  H = W;
const wx = (i) => x0 + (i + 0.5) * C,
  wz = (j) => z0 + (j + 0.5) * C;
const cellOf = (x, z) => [Math.floor((x - x0) / C), Math.floor((z - z0) / C)];
const anel = Array.from({ length: 12 }, (_, k) => [
  Math.cos((k * Math.PI) / 6) * 6,
  Math.sin((k * Math.PI) / 6) * 6,
]);
const cos = Math.cos(civ.angulo),
  sin = Math.sin(civ.angulo);
/** Dentro da praça do prédio (a base com 12 m de folga): fica com a Prefeitura. */
const naPraca = (x, z) => {
  const dx = x - cx,
    dz = z - cz;
  const lx = dx * cos + dz * sin,
    lz = -dx * sin + dz * cos;
  return Math.abs(lx) <= bw / 2 + 12 && Math.abs(lz) <= bd / 2 + 12;
};
const livre = (i, j) => {
  const x = wx(i),
    z = wz(j);
  if (lots.lotAt(x, z) >= 0 || isRoad(x, z)) return false;
  return anel.every(([a, b]) => !isRoad(x + a, z + b));
};
const seed = cellOf(cx, cz);
const bruto = floodRegion(W, H, livre, seed, RAIO / C);
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++) if (naPraca(wx(i), wz(j))) bruto[j * W + i] = 0;
const mask = cleanMask(bruto, W, H, Math.max(1, Math.round(8 / C)));
const dist = distanceField(mask, W, H, C);
let celulas = 0;
for (const m of mask) celulas += m;
const grid = { w: W, h: H, cell: C, x0, z0 };
const distEm = (x, z) => {
  const [i, j] = cellOf(x, z);
  return i < 0 || j < 0 || i >= W || j >= H ? 0 : dist[j * W + i];
};

// ---------------------------------------------------------------- 2. as entradas
const borda = [];
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++) {
    if (!mask[j * W + i]) continue;
    const fora = [
      [i + 1, j],
      [i - 1, j],
      [i, j + 1],
      [i, j - 1],
    ].some(([a, b]) => a < 0 || b < 0 || a >= W || b >= H || !mask[b * W + a]);
    if (!fora) continue;
    // De frente para a rua: há asfalto a até 14 m.
    const x = wx(i),
      z = wz(j);
    let rua = false;
    for (let k = 0; k < 16 && !rua; k++) {
      const a = (k / 16) * Math.PI * 2;
      if (isRoad(x + Math.cos(a) * 14, z + Math.sin(a) * 14)) rua = true;
    }
    if (rua) borda.push([i, j]);
  }
const entradas = [];
if (borda.length) {
  // A principal (a mais perto do prédio, onde chega quem vem da Prefeitura) e mais quatro, as mais longe das escolhidas.
  let k0 = 0;
  for (let k = 1; k < borda.length; k++)
    if (
      Math.hypot(wx(borda[k][0]) - cx, wz(borda[k][1]) - cz) <
      Math.hypot(wx(borda[k0][0]) - cx, wz(borda[k0][1]) - cz)
    )
      k0 = k;
  entradas.push(borda[k0]);
  while (entradas.length < 5) {
    let melhor = null,
      md = -1;
    for (const b of borda) {
      const d = Math.min(...entradas.map((e) => Math.hypot(e[0] - b[0], e[1] - b[1])));
      if (d > md) {
        md = d;
        melhor = b;
      }
    }
    if (!melhor || md * C < 80) break;
    entradas.push(melhor);
  }
}
if (!entradas.length) {
  console.error('O parque não tem borda de frente para a rua: confira o civico.json e o --raio.');
  process.exit(1);
}
const E0 = [wx(entradas[0][0]), wz(entradas[0][1])];

// ---------------------------------------------------------------- 3. o eixo, o lago e os equipamentos
/** Os morros (até ~9 m), zero na borda: o relevo antes do lago, das trilhas e dos platôs. */
const morro = (x, z, d) => {
  const ruido =
    valueNoise(x, z, 150, 11) * 0.5 +
    valueNoise(x, z, 60, 23) * 0.32 +
    valueNoise(x, z, 24, 41) * 0.18;
  return (Math.max(0, ruido - 0.32) / 0.68) * 9 * suave(0, 45, d);
};
const RAIO_PRACA = 24;
const [praca] = placeFeatures(
  grid,
  dist,
  [
    {
      tipo: 'praca',
      raio: RAIO_PRACA,
      score: (x, z) => Math.abs(Math.hypot(x - E0[0], z - E0[1]) - 60),
    },
  ],
  { margin: 6 }
);
if (!praca) {
  console.error('A praça do chafariz não coube no vão: aumente o --raio.');
  process.exit(1);
}
// A direção do eixo: da entrada principal para a praça.
const eixoDir = (() => {
  const dx = praca.x - E0[0],
    dz = praca.z - E0[1];
  const l = Math.hypot(dx, dz) || 1;
  return [dx / l, dz / l];
})();
// O lago adiante, na direção do eixo: o maior que couber (o raio conta o calçadão).
let lagoR = null;
for (let raio = 84; raio >= 30 && !lagoR; raio -= 4) {
  [lagoR] = placeFeatures(
    grid,
    dist,
    [
      {
        tipo: 'lago',
        raio,
        score: (x, z) => {
          const dx = x - praca.x,
            dz = z - praca.z;
          const d = Math.hypot(dx, dz) || 1;
          const alinhado = (dx * eixoDir[0] + dz * eixoDir[1]) / d;
          // Até ~110 m de eixo das águas entre a praça e o calçadão.
          if (d > RAIO_PRACA + raio + 110) return Infinity;
          return Math.abs(d - (RAIO_PRACA + raio + 40)) + 90 * (1 - alinhado);
        },
      },
    ],
    { margin: 4, gap: 10, placed: [praca] }
  );
}
const postos = [praca, ...(lagoR ? [lagoR] : [])];
const distA = (r) => (x, z) => Math.hypot(x - r.x, z - r.z);
const outros = placeFeatures(
  grid,
  dist,
  [
    { tipo: 'anfiteatro', raio: 18, score: (x, z) => Math.abs(distA(praca)(x, z) - 80) },
    // O mirante no topo do morro mais alto: uma pracinha com bancos e a vista do parque.
    { tipo: 'mirante', raio: 8, score: (x, z, d) => -morro(x, z, d) },
    { tipo: 'skate', raio: 22 },
    { tipo: 'pets', raio: 24 },
    { tipo: 'academia', raio: 14 },
    // As pracinhas com gazebo, a ~25 m da beira do lago (ou espalhadas, sem lago).
    ...[0, 1].map(() => ({
      tipo: 'gazebo',
      raio: 10,
      score: lagoR ? (x, z) => Math.abs(distA(lagoR)(x, z) - (lagoR.raio + 22)) : undefined,
    })),
  ],
  { margin: 8, gap: 26, placed: postos }
);
const recursos = [...postos, ...outros];

// ---------------------------------------------------------------- 4. o lago
let lago = null;
if (lagoR) {
  // O contorno da água: o raio do recurso menos o calçadão (6 m + 2,5 m) e a ondulação máxima (×1,37).
  let base = (lagoR.raio - 9) / 1.37;
  let contorno;
  for (let t = 0; t < 8; t++) {
    contorno = chaikinClosed(lakeOutline(lagoR.x, lagoR.z, base, 7), 1);
    const orla = offsetFromCenter(contorno, 9);
    if (orla.every(([x, z]) => distEm(x, z) >= 3)) break;
    base *= 0.92;
  }
  const calcadao = offsetFromCenter(contorno, 6);
  // A ilha: do lado oposto ao eixo (girado 60°), a 35% do raio, com 6 m de água ou mais em volta.
  const ang = Math.atan2(-eixoDir[0], -eixoDir[1]) + Math.PI / 3;
  let ilha = null;
  for (let f = 0.4; f >= 0; f -= 0.05) {
    const x = lagoR.x + Math.sin(ang) * base * f,
      z = lagoR.z + Math.cos(ang) * base * f;
    if (distanceToLine(x, z, contorno, true) >= 7.5 + 6) {
      ilha = { x: r1(x), z: r1(z), raio: 7.5, altura: 0.9 };
      break;
    }
  }
  // A ponte: da beira da ilha ao ponto do calçadão mais perto dela.
  let ponte = null;
  if (ilha) {
    let melhor = calcadao[0],
      md = Infinity;
    for (const p of calcadao) {
      const d = Math.hypot(p[0] - ilha.x, p[1] - ilha.z);
      if (d < md) {
        md = d;
        melhor = p;
      }
    }
    const ux = (melhor[0] - ilha.x) / md,
      uz = (melhor[1] - ilha.z) / md;
    ponte = [
      [r1(ilha.x + ux * (ilha.raio - 1)), r1(ilha.z + uz * (ilha.raio - 1))],
      [r1(melhor[0] - ux * 2), r1(melhor[1] - uz * 2)],
    ];
  }
  lagoR.altura = 0;
  lago = {
    nivel: 0.12,
    contorno: contorno.map(([x, z]) => [r1(x), r1(z)]),
    calcadao: calcadao.map(([x, z]) => [r1(x), r1(z)]),
    ilha,
    ponte,
  };
}
const naAgua = (x, z) => lago && insidePolygon(x, z, lago.contorno);
const dAgua = (x, z) => (lago ? distanceToLine(x, z, lago.contorno, true) : Infinity);

// ---------------------------------------------------------------- 5. o eixo formal
const noParqueReta = (x, z) => {
  const [i, j] = cellOf(x, z);
  return i >= 0 && j >= 0 && i < W && j < H && mask[j * W + i] === 1;
};
/** A linha reta de `a` a `b` fica dentro do parque, com `folga` m de borda, e fora dos equipamentos. */
const retaLivre = (a, b, folga, ignorar = []) => {
  const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
  for (let s = 0; s <= l; s += C) {
    const x = a[0] + ((b[0] - a[0]) * s) / l,
      z = a[1] + ((b[1] - a[1]) * s) / l;
    // Os primeiros 8 m saem da borda (a entrada fica nela).
    if (s > 8 && distEm(x, z) < folga) return false;
    if (s <= 8 && !noParqueReta(x, z)) return false;
    for (const r of recursos)
      if (!ignorar.includes(r) && r.tipo !== 'lago' && Math.hypot(r.x - x, r.z - z) < r.raio + 2)
        return false;
  }
  return true;
};
const passeios = [];
// Da entrada principal à escadaria da praça: o eixo reto de 7 m, se couber; senão, uma trilha larga.
const bocaPraca = [praca.x - eixoDir[0] * RAIO_PRACA, praca.z - eixoDir[1] * RAIO_PRACA];
const eixoReto = retaLivre(E0, bocaPraca, 4, [praca]);
if (eixoReto) passeios.push({ l: 7, p: [E0.map(r1), bocaPraca.map(r1)], eixo: 1 });
// Da praça ao lago: os espelhos d'água em degraus, entre duas faixas de passeio (o eixo das águas).
const espelhos = [];
let eixoAguas = null;
if (lago) {
  const dx = lagoR.x - praca.x,
    dz = lagoR.z - praca.z;
  const l = Math.hypot(dx, dz);
  const u = [dx / l, dz / l];
  const de = [praca.x + u[0] * RAIO_PRACA, praca.z + u[1] * RAIO_PRACA];
  // Até o calçadão: o primeiro ponto da reta que entra nele.
  let ate = null;
  for (let s = RAIO_PRACA; s < l; s += 1) {
    const x = praca.x + u[0] * s,
      z = praca.z + u[1] * s;
    if (insidePolygon(x, z, lago.calcadao)) {
      ate = [x, z];
      break;
    }
  }
  if (
    ate &&
    Math.hypot(ate[0] - de[0], ate[1] - de[1]) >= 18 &&
    retaLivre(de, ate, 7, [praca, lagoR])
  ) {
    eixoAguas = { de: de.map(r1), ate: ate.map(r1), largura: 12 };
    passeios.push({ l: 12, p: [de.map(r1), ate.map(r1)], eixo: 2 });
    const comp = Math.hypot(ate[0] - de[0], ate[1] - de[1]);
    const rumo = Math.atan2(u[0], u[1]);
    // Espelhos de 8 m × 3,5 m, com 3 m entre eles, a partir de 5 m da praça e até 5 m do calçadão.
    const nEsp = Math.max(1, Math.floor((comp - 10 + 3) / 11));
    const sobra = comp - 10 - (nEsp * 11 - 3);
    for (let k = 0; k < nEsp; k++) {
      const s = 5 + sobra / 2 + k * 11 + 4;
      espelhos.push([r1(de[0] + u[0] * s), r1(de[1] + u[1] * s), 8, 3.5, r2(rumo), k]);
    }
  }
}
if (lago) passeios.push({ l: 5, p: [...lago.calcadao, lago.calcadao[0]], anel: 1 });

// ---------------------------------------------------------------- 6. as trilhas
const nos = [
  ...entradas.map((e) => ({ cel: e, recurso: null })),
  ...recursos.filter((r) => r.tipo !== 'lago').map((r) => ({ cel: cellOf(r.x, r.z), recurso: r })),
];
if (lago) nos.push({ cel: cellOf(lagoR.x, lagoR.z), recurso: lagoR });
// As clareiras: três pontos no miolo (a 35 m ou mais da borda, fora do lago), os mais longe dos nós que já existem.
const clareiras = [];
for (let c = 0; c < 3; c++) {
  let melhor = null,
    md = -1;
  const passo = Math.max(1, Math.round(8 / C));
  for (let j = 0; j < H; j += passo)
    for (let i = 0; i < W; i += passo) {
      if (dist[j * W + i] < 35 || (lago && dAgua(wx(i), wz(j)) < 25) || naAgua(wx(i), wz(j)))
        continue;
      const d = Math.min(...nos.map((no) => Math.hypot(no.cel[0] - i, no.cel[1] - j)));
      if (d > md) {
        md = d;
        melhor = [i, j];
      }
    }
  if (!melhor || md * C < 110) break;
  nos.push({ cel: melhor, recurso: null });
  clareiras.push([r1(wx(melhor[0])), r1(wz(melhor[1]))]);
}
// Os passeios (calçadão, eixo) já contam como trilha: as outras se juntam a eles.
const usada = new Uint8Array(W * H);
const marcar = (pts, meia) => {
  for (let k = 0; k < pts.length - 1; k++) {
    const [ax, az] = pts[k],
      [bx, bz] = pts[k + 1];
    const passos = Math.max(1, Math.ceil(Math.hypot(bx - ax, bz - az) / (C / 2)));
    for (let s = 0; s <= passos; s++) {
      const [ci, cj] = cellOf(ax + ((bx - ax) * s) / passos, az + ((bz - az) * s) / passos);
      const r = Math.ceil(meia / C);
      for (let dj = -r; dj <= r; dj++)
        for (let di = -r; di <= r; di++) {
          const a = ci + di,
            b = cj + dj;
          if (a >= 0 && b >= 0 && a < W && b < H) usada[b * W + a] = 1;
        }
    }
  }
};
for (const p of passeios) marcar(p.p, p.l / 2);
const arestas = pathGraph(nos.map((no) => [wx(no.cel[0]), wz(no.cel[1])]));
const dno = (a, b) => Math.hypot(nos[a].cel[0] - nos[b].cel[0], nos[a].cel[1] - nos[b].cel[1]);
arestas.sort((p, q) => dno(p[0], p[1]) - dno(q[0], q[1]));
/** Para o lago, a ponta da trilha é o ponto do calçadão mais perto da outra ponta. */
const pontaNoLago = (outro) => {
  const [ox, oz] = [wx(outro[0]), wz(outro[1])];
  let melhor = lago.calcadao[0],
    md = Infinity;
  for (const p of lago.calcadao) {
    const d = Math.hypot(p[0] - ox, p[1] - oz);
    if (d < md) {
      md = d;
      melhor = p;
    }
  }
  return cellOf(melhor[0], melhor[1]);
};
const trilhas = [];
for (const [a, b] of arestas) {
  const ra = nos[a].recurso,
    rb = nos[b].recurso;
  let ca = nos[a].cel,
    cb = nos[b].cel;
  if (ra?.tipo === 'lago') ca = pontaNoLago(cb);
  if (rb?.tipo === 'lago') cb = pontaNoLago(ca);
  // Dentro dos outros equipamentos e da água não passa; no próprio (as pontas), passa.
  const bloqueio = (i, j) => {
    const x = wx(i),
      z = wz(j);
    for (const r of recursos) {
      if (r === ra || r === rb || r.tipo === 'lago') continue;
      if (Math.hypot(r.x - x, r.z - z) < r.raio + 6) return Infinity;
    }
    if (lago && (naAgua(x, z) || dAgua(x, z) < 4)) return Infinity;
    // Junto de um caminho que já existe, custa menos: as trilhas se juntam em vez de correr em paralelo.
    return usada[j * W + i] ? -0.65 : 0;
  };
  const cels = routeCells(mask, W, H, dist, ca, cb, bloqueio);
  if (!cels) continue;
  // O trecho que corre em cima de um caminho já feito não vira outra faixa: corta nas pontas.
  let ini = 0,
    fim = cels.length - 1;
  while (ini < fim && usada[cels[ini][1] * W + cels[ini][0]]) ini++;
  while (fim > ini && usada[cels[fim][1] * W + cels[fim][0]]) fim--;
  const trecho = cels.slice(Math.max(0, ini - 1), Math.min(cels.length, fim + 2));
  let pts = trecho.map(([i, j]) => [wx(i), wz(j)]);
  // A trilha para na beira do equipamento (o platô tem o próprio piso).
  const fora = (p, r) => !r || r.tipo === 'lago' || Math.hypot(p[0] - r.x, p[1] - r.z) > r.raio + 1;
  pts = pts.filter((p) => fora(p, ra) && fora(p, rb));
  if (pts.length < 2 || (ini >= fim && cels.length > 2)) continue;
  pts = chaikin(simplify(pts, 8), 3).map(([x, z]) => [r1(x), r1(z)]);
  trilhas.push(pts);
  marcar(pts, 1.75);
}
// Sem o eixo reto, a entrada principal chega à praça por uma trilha comum (a árvore geradora já liga as duas).

// ---------------------------------------------------------------- 7. o relevo
/** Cada célula: a distância ao pavimento mais perto (trilhas e passeios, até a borda deles), até 14 m. */
const dPav = new Float32Array(W * H).fill(Infinity);
const carimbar = (pts, meia) => {
  for (let k = 0; k < pts.length - 1; k++) {
    const [ax, az] = pts[k],
      [bx, bz] = pts[k + 1];
    const passos = Math.max(1, Math.ceil(Math.hypot(bx - ax, bz - az) / (C / 2)));
    for (let s = 0; s <= passos; s++) {
      const px = ax + ((bx - ax) * s) / passos,
        pz = az + ((bz - az) * s) / passos;
      const [ci, cj] = cellOf(px, pz);
      const r = Math.ceil((meia + 14) / C);
      for (let dj = -r; dj <= r; dj++)
        for (let di = -r; di <= r; di++) {
          const a = ci + di,
            b = cj + dj;
          if (a < 0 || b < 0 || a >= W || b >= H) continue;
          const d = Math.max(0, Math.hypot(wx(a) - px, wz(b) - pz) - meia);
          if (d < dPav[b * W + a]) dPav[b * W + a] = d;
        }
    }
  }
};
for (const t of trilhas) carimbar(t, 1.75);
for (const p of passeios) carimbar(p.p, p.l / 2);

const altura = new Float32Array(W * H);
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++) {
    const k = j * W + i;
    if (!mask[k]) continue;
    const x = wx(i),
      z = wz(j);
    // O vale do lago: os morros somem até ~90 m da água; o calçadão fica a 0,5 m.
    const vale = lago ? suave(10, 90, naAgua(x, z) ? 0 : dAgua(x, z)) : 1;
    altura[k] = morro(x, z, dist[k]) * vale + (lago ? 0.5 * (1 - vale) : 0);
  }
// Relevo alisado (média de ~20 m para cada lado), para as rampas das trilhas.
const alisado = new Float32Array(W * H);
{
  const R = Math.max(1, Math.round(20 / C));
  // Soma acumulada 2D: a média de cada janela em tempo constante.
  const S = new Float64Array((W + 1) * (H + 1));
  for (let j = 0; j < H; j++)
    for (let i = 0; i < W; i++)
      S[(j + 1) * (W + 1) + i + 1] =
        altura[j * W + i] + S[j * (W + 1) + i + 1] + S[(j + 1) * (W + 1) + i] - S[j * (W + 1) + i];
  for (let j = 0; j < H; j++)
    for (let i = 0; i < W; i++) {
      const a0 = Math.max(0, i - R),
        a1 = Math.min(W, i + R + 1),
        b0 = Math.max(0, j - R),
        b1 = Math.min(H, j + R + 1);
      const s =
        S[b1 * (W + 1) + a1] - S[b0 * (W + 1) + a1] - S[b1 * (W + 1) + a0] + S[b0 * (W + 1) + a0];
      alisado[j * W + i] = s / ((a1 - a0) * (b1 - b0));
    }
}
for (let k = 0; k < altura.length; k++) {
  if (!mask[k]) continue;
  // Junto do pavimento o relevo alisado; até 8 m dele, a mistura.
  const t = 1 - suave(1, 8, dPav[k]);
  altura[k] = altura[k] + (alisado[k] - altura[k]) * t;
}
/** Leva o relevo em volta do ponto até `nivel` dentro de `raio`, com a rampa de `rampa` m. */
const plato = (x, z, raio, nivel, rampa = 12) => {
  const [ci, cj] = cellOf(x, z);
  const alcance = Math.ceil((raio + rampa) / C);
  for (let dj = -alcance; dj <= alcance; dj++)
    for (let di = -alcance; di <= alcance; di++) {
      const a = ci + di,
        b = cj + dj;
      if (a < 0 || b < 0 || a >= W || b >= H || !mask[b * W + a]) continue;
      const t = 1 - suave(raio, raio + rampa, Math.hypot(wx(a) - x, wz(b) - z));
      altura[b * W + a] += (nivel - altura[b * W + a]) * t;
    }
};
const alturaEm = (x, z, campo = altura) => {
  const [i, j] = cellOf(x, z);
  return i < 0 || j < 0 || i >= W || j >= H ? 0 : campo[j * W + i];
};
// A praça do chafariz 1,2 m acima da entrada (a escadaria sobe para ela).
praca.altura = 1.2;
for (const r of recursos) {
  if (r.tipo === 'lago' || r.tipo === 'praca') continue;
  // O mirante fica no topo do morro (a altura de lá); os outros, em platôs baixos (até 1,5 m; os gazebos até 2,5 m).
  r.altura = r2(
    r.tipo === 'mirante'
      ? Math.max(alturaEm(r.x, r.z), alturaEm(r.x, r.z, alisado))
      : Math.min(r.tipo === 'gazebo' ? 2.5 : 1.5, alturaEm(r.x, r.z, alisado))
  );
  plato(r.x, r.z, r.raio, r.altura);
}
plato(praca.x, praca.z, RAIO_PRACA + 6, praca.altura, 14);
/** O corredor de uma reta (meia largura + rampa) vai para a altura dada pela função do avanço (0 a 1). */
const corredor = (a, b, meia, nivel, rampa = 6) => {
  const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
  const u = [(b[0] - a[0]) / l, (b[1] - a[1]) / l];
  const [i0, j0] = cellOf(Math.min(a[0], b[0]) - meia - rampa, Math.min(a[1], b[1]) - meia - rampa);
  const [i1, j1] = cellOf(Math.max(a[0], b[0]) + meia + rampa, Math.max(a[1], b[1]) + meia + rampa);
  for (let j = Math.max(0, j0); j <= Math.min(H - 1, j1); j++)
    for (let i = Math.max(0, i0); i <= Math.min(W - 1, i1); i++) {
      if (!mask[j * W + i]) continue;
      const px = wx(i) - a[0],
        pz = wz(j) - a[1];
      const s = px * u[0] + pz * u[1];
      if (s < -rampa || s > l + rampa) continue;
      const lado = Math.abs(px * -u[1] + pz * u[0]);
      const t =
        (1 - suave(meia, meia + rampa, lado)) *
        (1 - suave(0, rampa, -s)) *
        (1 - suave(l, l + rampa, s));
      altura[j * W + i] += (nivel(Math.min(1, Math.max(0, s / l))) - altura[j * W + i]) * t;
    }
};
// O eixo da entrada é plano (no nível da rua) até o pé da escadaria; o das águas desce da praça até o calçadão.
if (eixoReto) corredor(E0, bocaPraca, 3.5, () => 0);
if (eixoAguas)
  corredor(eixoAguas.de, eixoAguas.ate, 6, (s) => praca.altura + (0.5 - praca.altura) * s);
for (const e of espelhos) {
  const s =
    Math.hypot(e[0] - eixoAguas.de[0], e[1] - eixoAguas.de[1]) /
    Math.hypot(eixoAguas.ate[0] - eixoAguas.de[0], eixoAguas.ate[1] - eixoAguas.de[1]);
  e.push(r2(praca.altura + (0.5 - praca.altura) * s));
}
// O lago: o fundo no nível 0, a orla subindo até o calçadão (0,5 m); a ilha 0,9 m acima.
if (lago) {
  const [i0, j0] = cellOf(lagoR.x - lagoR.raio - 4, lagoR.z - lagoR.raio - 4);
  const [i1, j1] = cellOf(lagoR.x + lagoR.raio + 4, lagoR.z + lagoR.raio + 4);
  for (let j = Math.max(0, j0); j <= Math.min(H - 1, j1); j++)
    for (let i = Math.max(0, i0); i <= Math.min(W - 1, i1); i++) {
      const k = j * W + i;
      if (!mask[k]) continue;
      const x = wx(i),
        z = wz(j);
      const d = dAgua(x, z);
      if (naAgua(x, z)) altura[k] = -0.3 * suave(0, 8, d);
      else if (d < 9) altura[k] = 0.05 + 0.45 * suave(0, 6, d) + (altura[k] - 0.5) * suave(6, 9, d);
      if (lago.ilha) {
        const di = Math.hypot(x - lago.ilha.x, z - lago.ilha.z);
        if (di < lago.ilha.raio + 4)
          altura[k] = Math.max(
            altura[k],
            lago.ilha.altura * (1 - suave(lago.ilha.raio, lago.ilha.raio + 4, di)) -
              0.3 * suave(lago.ilha.raio, lago.ilha.raio + 4, di)
          );
      }
    }
}
// O micro-relevo: ondulações de até ~30 cm, fora do pavimento, dos equipamentos e da água.
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++) {
    const k = j * W + i;
    if (!mask[k]) continue;
    const x = wx(i),
      z = wz(j);
    let longe = suave(2, 7, dPav[k]) * suave(1, 8, dist[k]);
    if (lago) longe *= suave(9, 14, naAgua(x, z) ? 0 : dAgua(x, z));
    for (const r of recursos)
      if (r.tipo !== 'lago') longe *= suave(r.raio, r.raio + 8, Math.hypot(x - r.x, z - r.z));
    if (longe <= 0) continue;
    altura[k] +=
      ((valueNoise(x, z, 9, 51) - 0.5) * 0.5 + (valueNoise(x, z, 3.7, 52) - 0.5) * 0.18) * longe;
  }

// ---------------------------------------------------------------- 8. árvores, plantas e pedras
const arvores = [];
const hash = new Map();
const pertoDeArvore = (x, z, d) => {
  const [a, b] = [Math.floor(x / 8), Math.floor(z / 8)];
  for (let dj = -1; dj <= 1; dj++)
    for (let di = -1; di <= 1; di++)
      for (const [tx, tz] of hash.get(`${a + di},${b + dj}`) ?? [])
        if (Math.hypot(tx - x, tz - z) < d) return true;
  return false;
};
const porArvore = (x, z, s, tipo) => {
  arvores.push([r1(x), r1(z), r2(s), tipo]);
  const ch = `${Math.floor(x / 8)},${Math.floor(z / 8)}`;
  if (!hash.has(ch)) hash.set(ch, []);
  hash.get(ch).push([x, z]);
};
const dPavEm = (x, z) => {
  const [i, j] = cellOf(x, z);
  return i < 0 || j < 0 || i >= W || j >= H ? 0 : dPav[j * W + i];
};
const noParque = (x, z) => {
  const [i, j] = cellOf(x, z);
  return i >= 0 && j >= 0 && i < W && j < H && mask[j * W + i] === 1;
};
/** Fora da água, do pavimento (`folgaPav`) e dos equipamentos (raio + `folgaRec`). */
const terraLivre = (x, z, folgaPav, folgaRec) => {
  if (!noParque(x, z) || naAgua(x, z) || dPavEm(x, z) < folgaPav) return false;
  if (lago && dAgua(x, z) < 9) return false;
  return !recursos.some(
    (r) => r.tipo !== 'lago' && Math.hypot(r.x - x, r.z - z) < r.raio + folgaRec
  );
};
// Os coqueiros: nos dois lados do eixo, em volta da praça e na beira do lago (como as fotos).
const COQUEIRO = 2;
if (eixoReto) {
  const l = Math.hypot(bocaPraca[0] - E0[0], bocaPraca[1] - E0[1]);
  for (let s = 6; s < l - 4; s += 9)
    for (const lado of [-1, 1]) {
      const x = E0[0] + eixoDir[0] * s - eixoDir[1] * 6 * lado,
        z = E0[1] + eixoDir[1] * s + eixoDir[0] * 6 * lado;
      if (noParque(x, z)) porArvore(x, z, 0.9 + rnd() * 0.3, COQUEIRO);
    }
}
for (let k = 0; k < 12; k++) {
  const a = (k / 12) * Math.PI * 2 + Math.PI / 12;
  const x = praca.x + Math.sin(a) * (RAIO_PRACA + 8),
    z = praca.z + Math.cos(a) * (RAIO_PRACA + 8);
  if (terraLivre(x, z, 2, -RAIO_PRACA) && !pertoDeArvore(x, z, 6))
    porArvore(x, z, 0.9 + rnd() * 0.3, COQUEIRO);
}
if (lago) {
  for (let k = 0; k < lago.calcadao.length; k += 9) {
    if (rnd() < 0.45) continue;
    const [px, pz] = lago.calcadao[k];
    const [qx, qz] = offsetFromCenter([lago.calcadao[k], [lagoR.x, lagoR.z]], 0)[0];
    const r = Math.hypot(qx - lagoR.x, qz - lagoR.z) || 1;
    const x = px + ((px - lagoR.x) / r) * 5,
      z = pz + ((pz - lagoR.z) / r) * 5;
    if (terraLivre(x, z, 2, 4) && !pertoDeArvore(x, z, 8))
      porArvore(x, z, 0.9 + rnd() * 0.35, COQUEIRO);
  }
}
// Os bosques: plátanos (92% verdes, 8% alaranjados).
const ordem = [];
for (let j = 0; j < H; j++) for (let i = 0; i < W; i++) if (mask[j * W + i]) ordem.push([i, j]);
for (let k = ordem.length - 1; k > 0; k--) {
  const r = Math.floor(rnd() * (k + 1));
  [ordem[k], ordem[r]] = [ordem[r], ordem[k]];
}
for (const [i, j] of ordem) {
  if (arvores.length >= 1100) break;
  const k = j * W + i;
  if (dist[k] < 4) continue;
  const x = wx(i) + (rnd() - 0.5) * C,
    z = wz(j) + (rnd() - 0.5) * C;
  if (!terraLivre(x, z, 5, 6)) continue;
  const bosque = valueNoise(x, z, 90, 37) > 0.55;
  if (!bosque && rnd() > 0.12) continue;
  if (pertoDeArvore(x, z, bosque ? 8 : 14)) continue;
  porArvore(x, z, 0.75 + rnd() * 0.45, rnd() < 0.08 ? 1 : 0);
}

const plantas = [];
const pedras = [];
const porPlanta = (x, z, tipo, s) =>
  plantas.push([r1(x), r1(z), tipo, r2(s), r2(rnd() * Math.PI * 2)]);
// Os canteiros da praça: quatro arcos em volta, com as aberturas do eixo e dos lados.
const canteiros = [];
{
  const rumoEixo = Math.atan2(eixoDir[0], eixoDir[1]);
  const abertura = 0.3;
  for (let q = 0; q < 4; q++) {
    const a0 = rumoEixo + (q * Math.PI) / 2 + abertura,
      a1 = rumoEixo + ((q + 1) * Math.PI) / 2 - abertura;
    canteiros.push([r2(RAIO_PRACA - 6), r2(RAIO_PRACA - 2), r2(a0), r2(a1)]);
    for (let r = RAIO_PRACA - 5.4; r <= RAIO_PRACA - 2.6; r += 1.3)
      for (let a = a0 + 0.04; a < a1 - 0.04; a += 1.4 / r) {
        const x = praca.x + Math.sin(a) * r,
          z = praca.z + Math.cos(a) * r;
        // Por dentro, as flores; por fora, as moitas.
        const tipo =
          r < RAIO_PRACA - 4.2
            ? rnd() < 0.6
              ? P.flower_gazania
              : P.shrub_sorrel_01
            : rnd() < 0.5
              ? P.shrub_03
              : P.calathea_orbifolia_01;
        porPlanta(x + (rnd() - 0.5) * 0.4, z + (rnd() - 0.5) * 0.4, tipo, 0.8 + rnd() * 0.4);
      }
  }
}
// Na beira das trilhas e dos passeios: trechos de canteiro e trechos de gramado, alternados.
const beira = (pts, meia) => {
  let andou = 0;
  for (let k = 0; k < pts.length - 1 && plantas.length < 6200; k++) {
    const [ax, az] = pts[k],
      [bx, bz] = pts[k + 1];
    const seg = Math.hypot(bx - ax, bz - az);
    if (seg < 0.01) continue;
    const nx = -(bz - az) / seg,
      nz = (bx - ax) / seg;
    for (let s = 0; s < seg; s += 2.2) {
      const px = ax + ((bx - ax) * s) / seg,
        pz = az + ((bz - az) * s) / seg;
      andou += 2.2;
      if (valueNoise(px, pz, 25, 61) < 0.5) continue;
      for (const lado of [-1, 1]) {
        if (rnd() < 0.3) continue;
        const off = meia + 1 + rnd() * 2.2;
        const x = px + nx * off * lado,
          z = pz + nz * off * lado;
        if (!noParque(x, z) || naAgua(x, z) || dPavEm(x, z) < 0.8) continue;
        if (recursos.some((r) => r.tipo !== 'lago' && Math.hypot(r.x - x, r.z - z) < r.raio + 1))
          continue;
        // Moitas cheias (o shrub_02 é ralo: fica só na mata), em touceiras de duas ou três da mesma planta.
        const v = rnd();
        const tipo =
          v < 0.35
            ? P.shrub_03
            : v < 0.65
              ? P.calathea_orbifolia_01
              : v < 0.85
                ? P.flower_gazania
                : P.fern_02;
        const n = 2 + (rnd() < 0.5 ? 1 : 0);
        for (let t = 0; t < n; t++) {
          const a = rnd() * Math.PI * 2,
            d = t ? 0.6 + rnd() * 0.5 : 0;
          const qx = x + Math.sin(a) * d,
            qz = z + Math.cos(a) * d;
          if (dPavEm(qx, qz) >= 0.6 && !naAgua(qx, qz)) porPlanta(qx, qz, tipo, 0.7 + rnd() * 0.6);
        }
      }
    }
  }
  return andou;
};
for (const p of passeios) if (!p.eixo) beira(p.p, p.l / 2);
for (const t of trilhas) beira(t, 1.75);
// A orla do lago: pedras e samambaias entre a água e o calçadão; a ilha com a sua orla.
if (lago) {
  const orla = lago.contorno;
  for (let k = 0; k < orla.length; k++) {
    const [ax, az] = orla[k],
      [bx, bz] = orla[(k + 1) % orla.length];
    const seg = Math.hypot(bx - ax, bz - az);
    for (let s = 0; s < seg; s += 2.4) {
      const px = ax + ((bx - ax) * s) / seg,
        pz = az + ((bz - az) * s) / seg;
      const r = Math.hypot(px - lagoR.x, pz - lagoR.z) || 1;
      const ux = (px - lagoR.x) / r,
        uz = (pz - lagoR.z) / r;
      const v = rnd();
      if (v < 0.45)
        pedras.push([
          r1(px + ux * (rnd() * 1.2 - 0.3)),
          r1(pz + uz * (rnd() * 1.2 - 0.3)),
          rnd() < 0.5 ? 0 : 1,
          r2(0.5 + rnd() * 0.9),
          r2(rnd() * Math.PI * 2),
        ]);
      else if (v < 0.75)
        porPlanta(
          px + ux * (1.5 + rnd() * 2),
          pz + uz * (1.5 + rnd() * 2),
          rnd() < 0.6 ? P.fern_02 : P.calathea_orbifolia_01,
          0.8 + rnd() * 0.5
        );
    }
  }
  if (lago.ilha) {
    const il = lago.ilha;
    for (let k = 0; k < 22; k++) {
      const a = (k / 22) * Math.PI * 2;
      const x = il.x + Math.sin(a) * (il.raio + 0.6),
        z = il.z + Math.cos(a) * (il.raio + 0.6);
      if (k % 2)
        pedras.push([r1(x), r1(z), k % 4 === 1 ? 0 : 1, r2(0.6 + rnd() * 0.6), r2(rnd() * 6.28)]);
      else
        porPlanta(
          il.x + Math.sin(a) * (il.raio - 1.2),
          il.z + Math.cos(a) * (il.raio - 1.2),
          rnd() < 0.5 ? P.shrub_03 : P.flower_gazania,
          0.8 + rnd() * 0.3
        );
    }
  }
}
// Sob os bosques: samambaias e, aqui e ali, o arbusto ralo (shrub_02).
for (const [x, z] of arvores) {
  if (plantas.length >= 7000) break;
  if (rnd() < 0.55) continue;
  const a = rnd() * Math.PI * 2,
    d = 2 + rnd() * 3;
  const px = x + Math.sin(a) * d,
    pz = z + Math.cos(a) * d;
  if (terraLivre(px, pz, 1.5, 3))
    porPlanta(px, pz, rnd() < 0.75 ? P.fern_02 : P.shrub_02, 0.8 + rnd() * 0.6);
}

// ---------------------------------------------------------------- 9. bancos, mesas e postes
const bancos = [];
const postes = [];
/** Ao longo da linha: bancos a cada `cadaBanco` m (de frente para ela) e postes a cada `cadaPoste` m. */
const mobiliar = (t, meia, cadaBanco, cadaPoste, ladoBanco = 0) => {
  let andou = 0,
    proxBanco = cadaBanco / 2,
    proxPoste = cadaPoste / 3,
    lado = ladoBanco || 1;
  for (let k = 0; k < t.length - 1; k++) {
    const [ax, az] = t[k],
      [bx, bz] = t[k + 1];
    const seg = Math.hypot(bx - ax, bz - az);
    if (seg < 0.01) continue;
    const ux = (bx - ax) / seg,
      uz = (bz - az) / seg;
    const nx = -uz,
      nz = ux;
    while (andou + seg >= Math.min(proxBanco, proxPoste)) {
      const s = Math.min(proxBanco, proxPoste) - andou;
      const px = ax + ux * s,
        pz = az + uz * s;
      if (proxBanco <= proxPoste) {
        const x = px + nx * (meia + 1.1) * lado,
          z = pz + nz * (meia + 1.1) * lado;
        // O banco olha para o caminho (rumo da web: 0 = +z).
        if (noParque(x, z) && !naAgua(x, z))
          bancos.push([r1(x), r1(z), r2(Math.atan2(-nx * lado, -nz * lado))]);
        proxBanco += cadaBanco;
        if (!ladoBanco) lado = -lado;
      } else {
        const x = px - nx * (meia + 0.7) * (ladoBanco || lado),
          z = pz - nz * (meia + 0.7) * (ladoBanco || lado);
        if (noParque(x, z) && !naAgua(x, z)) postes.push([r1(x), r1(z)]);
        proxPoste += cadaPoste;
      }
    }
    andou += seg;
  }
};
for (const p of passeios) {
  // O calçadão: os bancos do lado da água (olhando o lago), os postes do outro lado.
  if (p.anel) {
    const dentro = (() => {
      const [ax, az] = p.p[0],
        [bx, bz] = p.p[1];
      const seg = Math.hypot(bx - ax, bz - az) || 1;
      return insidePolygon(ax + (-(bz - az) / seg) * 3, az + ((bx - ax) / seg) * 3, lago.calcadao)
        ? 1
        : -1;
    })();
    mobiliar(p.p, p.l / 2, 24, 25, dentro);
  } else mobiliar(p.p, p.l / 2, 1e9, 15);
}
for (const t of trilhas) mobiliar(t, 1.75, 45, 30);
// A praça: bancos de frente para o chafariz, entre os canteiros, e postes na volta.
for (let k = 0; k < 8; k++) {
  const a =
    Math.atan2(eixoDir[0], eixoDir[1]) + Math.PI / 4 + (k * Math.PI) / 4 + (k % 2 ? 0.18 : -0.18);
  const x = praca.x + Math.sin(a) * (RAIO_PRACA - 8),
    z = praca.z + Math.cos(a) * (RAIO_PRACA - 8);
  bancos.push([r1(x), r1(z), r2(a + Math.PI)]);
  const xp = praca.x + Math.sin(a) * (RAIO_PRACA - 1),
    zp = praca.z + Math.cos(a) * (RAIO_PRACA - 1);
  postes.push([r1(xp), r1(zp)]);
}
// As mesas de piquenique nas clareiras.
const mesas = [];
for (const [x, z] of clareiras)
  for (let k = 0; k < 3; k++) {
    const a = (k / 3) * Math.PI * 2 + 0.4;
    const px = x + Math.sin(a) * 7,
      pz = z + Math.cos(a) * 7;
    if (terraLivre(px, pz, 2, 4)) mesas.push([r1(px), r1(pz), r2(a)]);
  }

// ---------------------------------------------------------------- gravar (a grade recortada na caixa do parque)
let iMin = W,
  iMax = -1,
  jMin = H,
  jMax = -1;
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++)
    if (mask[j * W + i]) {
      iMin = Math.min(iMin, i);
      iMax = Math.max(iMax, i);
      jMin = Math.min(jMin, j);
      jMax = Math.max(jMax, j);
    }
iMin = Math.max(0, iMin - 2);
jMin = Math.max(0, jMin - 2);
iMax = Math.min(W - 1, iMax + 2);
jMax = Math.min(H - 1, jMax + 2);
const LW = iMax - iMin + 1,
  LH = jMax - jMin + 1;
let alturaMax = 0;
const mascaraOut = new Uint8Array(LW * LH);
const relevo = new Int16Array(LW * LH);
for (let j = 0; j < LH; j++)
  for (let i = 0; i < LW; i++) {
    const k = (j + jMin) * W + i + iMin;
    mascaraOut[j * LW + i] = mask[k];
    relevo[j * LW + i] = mask[k] ? Math.round(altura[k] * 100) : 0;
    if (mask[k]) alturaMax = Math.max(alturaMax, altura[k]);
  }
const binOut = Buffer.alloc(LW * LH * 3);
Buffer.from(mascaraOut.buffer).copy(binOut, 0);
Buffer.from(relevo.buffer).copy(binOut, LW * LH);
fs.writeFileSync(path.join(cityDir, 'parque.bin'), binOut);
const json = {
  formato: 2,
  gerado_por: 'city-park.js',
  gerado: new Date().toISOString(),
  nome: 'Parque Ecológico do Centro Administrativo',
  celula: C,
  origem: [r2(x0 + iMin * C), r2(z0 + jMin * C)],
  largura: LW,
  altura: LH,
  area_ha: Math.round((celulas * C * C) / 1000) / 10,
  altura_max_m: r1(alturaMax),
  plantas_tipos: PLANTAS,
  pedras_tipos: PEDRAS,
  recursos,
  praca: {
    x: praca.x,
    z: praca.z,
    raio: RAIO_PRACA,
    altura: praca.altura,
    chafariz: 8,
    rumo: r2(Math.atan2(eixoDir[0], eixoDir[1])),
    escadaria: eixoReto ? 1 : 0,
    canteiros,
  },
  lago,
  espelhos,
  passeios,
  entradas: entradas.map(([i, j]) => [r1(wx(i)), r1(wz(j))]),
  clareiras,
  trilhas,
  arvores,
  plantas,
  pedras,
  bancos,
  mesas,
  postes,
};
fs.writeFileSync(path.join(cityDir, 'parque.json'), JSON.stringify(json));
const km = (ls) =>
  r2(
    ls.reduce(
      (s, t) =>
        s +
        t.reduce((a, p, k) => (k ? a + Math.hypot(p[0] - t[k - 1][0], p[1] - t[k - 1][1]) : 0), 0),
      0
    ) / 1000
  );
console.log(
  JSON.stringify({
    area_ha: json.area_ha,
    altura_max_m: json.altura_max_m,
    recursos: recursos.map((r) => r.tipo),
    lago_m: lago ? r1((lagoR.raio - 9) / 1.37) : 0,
    ilha: !!lago?.ilha,
    espelhos: espelhos.length,
    eixo: eixoReto,
    entradas: entradas.length,
    trilhas: trilhas.length,
    trilhas_km: km(trilhas),
    passeios_km: km(passeios.map((p) => p.p)),
    arvores: arvores.length,
    coqueiros: arvores.filter((a) => a[3] === COQUEIRO).length,
    plantas: plantas.length,
    pedras: pedras.length,
    bancos: bancos.length,
    mesas: mesas.length,
    postes: postes.length,
    grade: `${LW}×${LH}`,
    s: Math.round((Date.now() - t0) / 100) / 10,
  })
);
