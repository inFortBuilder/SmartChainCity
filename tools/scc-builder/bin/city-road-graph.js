#!/usr/bin/env node
/**
 * O grafo das ruas da cidade inteira, para o GPS e o trânsito do cliente Unity (client-unity/README.md): nós
 * (cruzamentos e fins de rua) e trechos (a linha do meio, com as curvas, e a largura). Grava ruas-grafo.bin e
 * ruas-grafo.json ao lado do cidade.glb.
 *
 *   node --max-old-space-size=8000 tools/scc-builder/bin/city-road-graph.js <pasta-da-cidade>
 *
 * Como: o mesmo grafo do street view (docs/proposta-cidade-realista/ruas-grafo.js), nos mesmos quadrados do
 * city-streets-lots.js (300 m, a cada 200 m) e sobre o mesmo asfalto (cidade-osm.glb). Assim, as ruas do grafo são
 * as mesmas da malha de ruas do cidade.glb.
 * 1. Cada trecho é cortado no miolo de 200 m do seu quadrado (Liang-Barsky): os vizinhos se encontram na mesma linha.
 * 2. As pontas dos pedaços viram nós, juntando as que ficam a até 2,5 m (a costura entre quadrados).
 * 3. Os nós com só dois trechos (a costura, a ponta de um corte) somem: os dois trechos viram um, de cruzamento a
 *    cruzamento (ou fim de rua).
 *
 * Formato do .bin (little-endian), com as contagens no .json:
 *   nós: Float32 [x, z] × nos
 *   trechos: Uint32 a × trechos, Uint32 b × trechos, Uint32 inicio × (trechos + 1) (índice do 1º ponto)
 *   pontos: Float32 [x, z] × pontos (a linha do meio de cada trecho, de a para b)
 *   larguras: Uint8 × trechos (m)
 *
 * PREMISSAS: largura padrão por classe (lib/road-width.js: 10, 14 ou 20 m, a mesma da malha); costura de até 2,5 m; as coordenadas são as do
 * Three.js (o Unity troca o sinal do x).
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { readCity, roadIndex } from './lib/road-index.js';
import { ROAD_CLASSES, roadWidth } from './lib/road-width.js';

const [cityDir] = process.argv.slice(2);
if (!cityDir) {
  console.error('uso: city-road-graph.js <pasta-da-cidade>');
  process.exit(2);
}
const OPT = { tile: 300, step: 200, snap: 2.5, widths: ROAD_CLASSES.map((c) => c.width) };
const t0 = Date.now();
const here = dirname(fileURLToPath(import.meta.url));
const { roadGraph, GRAPH } = await import(
  pathToFileURL(resolve(here, '../../../docs/proposta-cidade-realista/ruas-grafo.js')).href
);
const doc = await readCity(join(cityDir, 'cidade-osm.glb'));
const { isRoad, nearRoad, bbox } = roadIndex(doc);

/** O pedaço do segmento a–b dentro do retângulo (Liang-Barsky), ou null. */
function clipSegment(a, b, x0, z0, x1, z1) {
  const dx = b.x - a.x,
    dz = b.z - a.z;
  let t0 = 0,
    t1 = 1;
  for (const [p, q] of [
    [-dx, a.x - x0],
    [dx, x1 - a.x],
    [-dz, a.z - z0],
    [dz, z1 - a.z],
  ]) {
    if (p === 0) {
      if (q < 0) return null;
      continue;
    }
    const r = q / p;
    if (p < 0) t0 = Math.max(t0, r);
    else t1 = Math.min(t1, r);
    if (t0 > t1) return null;
  }
  return [
    { x: a.x + dx * t0, z: a.z + dz * t0 },
    { x: a.x + dx * t1, z: a.z + dz * t1 },
  ];
}

function clip(pts, cx, cz, h) {
  const out = [];
  let cur = null;
  for (let i = 1; i < pts.length; i++) {
    const seg = clipSegment(pts[i - 1], pts[i], cx - h, cz - h, cx + h, cz + h);
    if (!seg) {
      if (cur) out.push(cur);
      cur = null;
      continue;
    }
    const [a, b] = seg;
    if (cur && Math.hypot(cur.at(-1).x - a.x, cur.at(-1).z - a.z) < 1e-6) cur.push(b);
    else {
      if (cur) out.push(cur);
      cur = [a, b];
    }
  }
  if (cur) out.push(cur);
  return out.filter((c) => c.length > 1 && length(c) > 0.05);
}

const length = (pts) => {
  let s = 0;
  for (let i = 1; i < pts.length; i++)
    s += Math.hypot(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z);
  return s;
};

// ---------------------------------------------------------------- 1. os pedaços, quadrado a quadrado
const pieces = []; // {pts, w}
const half = OPT.step / 2;
let tiles = 0;
for (let cz = bbox[1] + half; cz < bbox[3] + half; cz += OPT.step) {
  for (let cx = bbox[0] + half; cx < bbox[2] + half; cx += OPT.step) {
    if (!nearRoad(cx, cz, half)) continue;
    tiles++;
    const g = roadGraph(isRoad, cx, cz, { ...GRAPH, size: OPT.tile });
    for (const e of g.edges)
      for (const p of clip(e.points, cx, cz, half)) pieces.push({ pts: p, w: roadWidth(e.width) });
  }
}

// ---------------------------------------------------------------- 2. as pontas viram nós (costura de 2,5 m)
const nodes = []; // {x, z, edges: []}
const CELL = OPT.snap;
const grid = new Map();
const key = (gx, gz) => gz * 1e6 + gx;
function nodeAt(p) {
  const gx = Math.floor(p.x / CELL),
    gz = Math.floor(p.z / CELL);
  let best = -1,
    bestD = OPT.snap;
  for (let dz = -1; dz <= 1; dz++)
    for (let dx = -1; dx <= 1; dx++)
      for (const i of grid.get(key(gx + dx, gz + dz)) ?? []) {
        const d = Math.hypot(nodes[i].x - p.x, nodes[i].z - p.z);
        if (d < bestD) {
          bestD = d;
          best = i;
        }
      }
  if (best >= 0) return best;
  nodes.push({ x: p.x, z: p.z, edges: [] });
  const k = key(gx, gz);
  (grid.get(k) ?? grid.set(k, []).get(k)).push(nodes.length - 1);
  return nodes.length - 1;
}
let edges = []; // {a, b, pts, w, dead}
for (const p of pieces) {
  const a = nodeAt(p.pts[0]),
    b = nodeAt(p.pts.at(-1));
  if (a === b && length(p.pts) < 2 * OPT.snap) continue; // sobra da costura
  const pts = p.pts.slice();
  pts[0] = { x: nodes[a].x, z: nodes[a].z };
  pts[pts.length - 1] = { x: nodes[b].x, z: nodes[b].z };
  const id = edges.length;
  edges.push({ a, b, pts, w: p.w, dead: false });
  nodes[a].edges.push(id);
  if (b !== a) nodes[b].edges.push(id);
}

// ---------------------------------------------------------------- 2b. pontas soltas encostadas numa rua
// Na costura, a ponta de um pedaço pode cair no meio do trecho do vizinho (não na ponta dele): a junção das pontas não
// liga os dois. Cada nó com um trecho só, a até `join` m de outro trecho que não é o dele, ganha a ligação: o outro
// trecho é cortado no ponto mais perto, e os dois se encontram ali.
const SEGC = 10;
const segGrid = new Map();
const segKey = (gx, gz) => gz * 1e6 + gx;
function indexEdge(id) {
  const p = edges[id].pts;
  for (let i = 1; i < p.length; i++) {
    const x0 = Math.floor(Math.min(p[i - 1].x, p[i].x) / SEGC),
      x1 = Math.floor(Math.max(p[i - 1].x, p[i].x) / SEGC);
    const z0 = Math.floor(Math.min(p[i - 1].z, p[i].z) / SEGC),
      z1 = Math.floor(Math.max(p[i - 1].z, p[i].z) / SEGC);
    for (let gz = z0; gz <= z1; gz++)
      for (let gx = x0; gx <= x1; gx++) {
        const k = segKey(gx, gz);
        (segGrid.get(k) ?? segGrid.set(k, []).get(k)).push(id);
      }
  }
}
edges.forEach((_, id) => indexEdge(id));
/** O ponto mais perto de (x, z) nos trechos vivos fora de `skip`: {id, i, t, x, z, d}. */
function nearestOnEdges(x, z, skip, max) {
  let best = null;
  const gx = Math.floor(x / SEGC),
    gz = Math.floor(z / SEGC),
    r = Math.ceil(max / SEGC);
  const vistos = new Set();
  for (let dz = -r; dz <= r; dz++)
    for (let dx = -r; dx <= r; dx++)
      for (const id of segGrid.get(segKey(gx + dx, gz + dz)) ?? []) {
        if (vistos.has(id) || skip.has(id) || edges[id].dead) continue;
        vistos.add(id);
        const p = edges[id].pts;
        for (let i = 1; i < p.length; i++) {
          const vx = p[i].x - p[i - 1].x,
            vz = p[i].z - p[i - 1].z,
            l2 = vx * vx + vz * vz;
          const t = l2
            ? Math.max(0, Math.min(1, ((x - p[i - 1].x) * vx + (z - p[i - 1].z) * vz) / l2))
            : 0;
          const qx = p[i - 1].x + vx * t,
            qz = p[i - 1].z + vz * t;
          const d = Math.hypot(x - qx, z - qz);
          if (d <= max && (!best || d < best.d)) best = { id, i, t, x: qx, z: qz, d };
        }
      }
  return best;
}
const JOIN = 6;
let ligadas = 0;
for (let n = 0; n < nodes.length; n++) {
  const live = nodes[n].edges.filter((id) => !edges[id].dead);
  if (live.length !== 1) continue;
  const hit = nearestOnEdges(nodes[n].x, nodes[n].z, new Set(live), JOIN);
  if (!hit) continue;
  const e = edges[hit.id];
  // Ponto de corte: uma ponta existente (perto dela) ou um nó novo no meio do trecho.
  let corte;
  const pa = e.pts[0],
    pb = e.pts.at(-1);
  if (Math.hypot(hit.x - pa.x, hit.z - pa.z) < 1) corte = e.a;
  else if (Math.hypot(hit.x - pb.x, hit.z - pb.z) < 1) corte = e.b;
  else {
    corte = nodes.length;
    nodes.push({ x: hit.x, z: hit.z, edges: [] });
    const p1 = [...e.pts.slice(0, hit.i), { x: hit.x, z: hit.z }],
      p2 = [{ x: hit.x, z: hit.z }, ...e.pts.slice(hit.i)];
    e.dead = true;
    for (const [a, b, pts] of [
      [e.a, corte, p1],
      [corte, e.b, p2],
    ]) {
      const id = edges.length;
      edges.push({ a, b, pts, w: e.w, dead: false });
      nodes[a].edges.push(id);
      nodes[b].edges.push(id);
      indexEdge(id);
    }
  }
  if (corte === n) continue;
  // A ligação: um trecho curto da ponta solta até o corte, com a largura da rua que chega.
  const id = edges.length;
  edges.push({
    a: n,
    b: corte,
    pts: [
      { x: nodes[n].x, z: nodes[n].z },
      { x: nodes[corte].x, z: nodes[corte].z },
    ],
    w: edges[live[0]].w,
    dead: false,
  });
  nodes[n].edges.push(id);
  nodes[corte].edges.push(id);
  indexEdge(id);
  ligadas++;
}

// ---------------------------------------------------------------- 3. nós de passagem (grau 2) somem
let merged = 0;
for (let n = 0; n < nodes.length; n++) {
  const node = nodes[n];
  const live = node.edges.filter((id) => !edges[id].dead);
  node.edges = live;
  if (live.length !== 2 || live[0] === live[1]) continue;
  const [e1, e2] = live.map((id) => edges[id]);
  // e1 terminando em n, e2 começando em n.
  const p1 = e1.b === n ? e1.pts : e1.pts.slice().reverse();
  const a1 = e1.b === n ? e1.a : e1.b;
  const p2 = e2.a === n ? e2.pts : e2.pts.slice().reverse();
  const b2 = e2.a === n ? e2.b : e2.a;
  if (a1 === n || b2 === n) continue; // laço
  // Onde a rua muda de classe (10 m → 14 m), o nó fica: cada trecho guarda a largura do seu asfalto. A média dos dois
  // dava uma largura que não existe na malha (13 m), e o carro saía da faixa.
  if (e1.w !== e2.w) continue;
  const novo = {
    a: a1,
    b: b2,
    pts: [...p1, ...p2.slice(1)],
    w: e1.w,
    dead: false,
  };
  e1.dead = e2.dead = true;
  const id = edges.length;
  edges.push(novo);
  for (const end of [a1, b2]) {
    const ne = nodes[end];
    ne.edges = ne.edges.filter((x) => x !== live[0] && x !== live[1]);
    ne.edges.push(id);
  }
  node.edges = [];
  merged++;
}

// ---------------------------------------------------------------- compacta (só nós com trecho) e componentes
edges = edges.filter((e) => !e.dead);
const usado = new Int32Array(nodes.length).fill(-1);
const nos = [];
for (const e of edges)
  for (const end of [e.a, e.b])
    if (usado[end] < 0) {
      usado[end] = nos.length;
      nos.push(nodes[end]);
    }
for (const e of edges) {
  e.a = usado[e.a];
  e.b = usado[e.b];
}
// Componentes conexas: quanto da cidade dá para alcançar a partir da maior.
const pai = Int32Array.from({ length: nos.length }, (_, i) => i);
const raiz = (i) => {
  while (pai[i] !== i) i = pai[i] = pai[pai[i]];
  return i;
};
for (const e of edges) pai[raiz(e.a)] = raiz(e.b);
const tamanhos = new Map();
for (let i = 0; i < nos.length; i++) tamanhos.set(raiz(i), (tamanhos.get(raiz(i)) ?? 0) + 1);
const maior = Math.max(...tamanhos.values());

// ---------------------------------------------------------------- grava
const pontos = edges.reduce((s, e) => s + e.pts.length, 0);
const bufNos = new Float32Array(nos.length * 2);
nos.forEach((n, i) => bufNos.set([n.x, n.z], i * 2));
const bufA = new Uint32Array(edges.length),
  bufB = new Uint32Array(edges.length),
  bufIni = new Uint32Array(edges.length + 1),
  bufPts = new Float32Array(pontos * 2),
  bufW = new Uint8Array(edges.length);
let k = 0;
edges.forEach((e, i) => {
  bufA[i] = e.a;
  bufB[i] = e.b;
  bufIni[i] = k;
  bufW[i] = Math.min(255, e.w);
  for (const p of e.pts) {
    bufPts[k * 2] = p.x;
    bufPts[k * 2 + 1] = p.z;
    k++;
  }
});
bufIni[edges.length] = k;
const bin = Buffer.concat(
  [bufNos, bufA, bufB, bufIni, bufPts, bufW].map((a) => Buffer.from(a.buffer))
);
writeFileSync(join(cityDir, 'ruas-grafo.bin'), bin);
const km = edges.reduce((s, e) => s + length(e.pts), 0) / 1000;
const meta = {
  formato: 1,
  gerado_por: 'city-road-graph.js',
  gerado: new Date().toISOString(),
  premissas: OPT,
  nos: nos.length,
  trechos: edges.length,
  pontos,
  km: +km.toFixed(1),
  maior_componente: maior,
};
writeFileSync(join(cityDir, 'ruas-grafo.json'), JSON.stringify(meta, null, 2));
const cidade = JSON.parse(readFileSync(join(cityDir, 'predios.json'), 'utf8')).resumo?.fonte ?? '';
console.log(
  JSON.stringify({
    cidade,
    quadrados: tiles,
    pedacos: pieces.length,
    nosDePassagem: merged,
    pontasLigadas: ligadas,
    ...meta,
    componentes: tamanhos.size,
    mb: +(bin.length / 1e6).toFixed(1),
    s: +((Date.now() - t0) / 1000).toFixed(1),
  })
);
