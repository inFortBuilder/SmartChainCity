#!/usr/bin/env node
/**
 * Refaz as ruas e os lotes da cidade inteira a partir do grafo das ruas (docs/proposta-cidade-realista/ruas-grafo.js):
 *
 * - **Ruas:** o asfalto do modelo da cidade (OSM) vem em polígonos com quinas e chanfros. O grafo, rodado em
 *   quadrados de 300 m a cada 200 m (50 m de folga: um trecho curto entre a borda do quadrado e um cruzamento
 *   sairia como "espinho" e abriria um buraco na costura), dá a linha do meio de cada rua (retas exatas, dobras em curva longa) e a
 *   largura. Cada pedaço da linha (cortado no miolo de 200 m do quadrado, com 1,5 m de sobra) vira uma fita com a
 *   largura da rua, e cada cruzamento, um disco com as esquinas arredondadas (curbFillets, raio de 4 m, o mesmo do
 *   street view). Essa malha entra no lugar da camada `roads` do cidade.glb. O
 *   original fica em cidade-osm.glb e é sempre ele que a ferramenta lê.
 * - **Lotes:** em vez das "bolhas" de 16 raios, lotes retangulares em fila ao longo de cada lado de cada rua: a
 *   frente na borda da calçada (meia largura da rua mais 3 m), testada de ~16 m (dividida por igual no trecho) e
 *   fundo até 32 m (ou metade da distância até a calçada da rua de trás). Sem lote perto de cruzamento (a esquina
 *   fica livre), nem no anel das rotatórias dos fins de rua, nem na água, nem por cima de outro lote. Só onde a
 *   cidade antiga já tinha lotes (a mancha urbana). A zona vem do lote antigo mais perto, e o bairro é refeito
 *   (assignDistricts). O original fica em lotes-osm.bin e lotes-osm.json.
 *
 *   node tools/scc-builder/bin/city-streets-lots.js <pasta-da-cidade>
 *
 * Depois, rode city-chunks.js, city-civic.js e city-roundabouts.js de novo, e importe no world (import-city).
 *
 * PREMISSAS: calçada de 3 m; testada de 16 m (12 a 20); fundo de 12 a 32 m; esquina livre até meia largura da rua
 * mais larga do cruzamento mais 6 m; fita com 1,5 m de sobra entre quadrados; disco do cruzamento com 0,55 × a rua
 * mais larga; esquina com raio de 4 m (até 10 m por rua); lote com até 2% de área sobre outro e só convexo; largura
 * da rua padrão por classe (lib/road-width.js): 10 m até 12 m medidos, 14 m até 16 m e 20 m acima.
 */
import { copyFileSync, existsSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { prune } from '@gltf-transform/functions';
import { MeshoptDecoder, MeshoptEncoder } from 'meshoptimizer';
import { roadIndex } from './lib/road-index.js';
import { roadWidth } from './lib/road-width.js';
import {
  LOT_POINTS,
  RELEASE_THRESHOLD,
  ZONES,
  assignDistricts,
  lotPrice,
  polygonArea,
} from './lib/lots.js';

const [cityDir] = process.argv.slice(2);
if (!cityDir) {
  console.error('uso: city-streets-lots.js <pasta-da-cidade>');
  process.exit(2);
}
const OPT = {
  tile: 300,
  step: 200,
  overlap: 1.5,
  sidewalk: 3,
  frontage: 16,
  frontageMin: 12,
  frontageMax: 20,
  depthMax: 32,
  depthMin: 12,
  cornerExtra: 6,
  discK: 0.55,
  maxOverlap: 0.02,
  curbRadius: 4,
  curbReach: 10,
};
const t0 = Date.now();
const here = dirname(fileURLToPath(import.meta.url));
const { roadGraph, GRAPH, curbFillets } = await import(
  pathToFileURL(resolve(here, '../../../docs/proposta-cidade-realista/ruas-grafo.js')).href
);

// ---------------------------------------------------------------- entradas (sempre as originais)
const glb = join(cityDir, 'cidade.glb'),
  glbOsm = join(cityDir, 'cidade-osm.glb');
const lotsBin = join(cityDir, 'lotes.bin'),
  lotsBinOsm = join(cityDir, 'lotes-osm.bin');
const lotsJson = join(cityDir, 'lotes.json'),
  lotsJsonOsm = join(cityDir, 'lotes-osm.json');
if (!existsSync(glbOsm)) copyFileSync(glb, glbOsm);
if (!existsSync(lotsBinOsm)) copyFileSync(lotsBin, lotsBinOsm);
if (!existsSync(lotsJsonOsm)) copyFileSync(lotsJson, lotsJsonOsm);

await MeshoptDecoder.ready;
await MeshoptEncoder.ready;
const io = new NodeIO()
  .registerExtensions(ALL_EXTENSIONS)
  .registerDependencies({ 'meshopt.decoder': MeshoptDecoder, 'meshopt.encoder': MeshoptEncoder });
const doc = await io.read(glbOsm);
const { isRoad, nearRoad, bbox } = roadIndex(doc);

/** A água como predicado (camada `water`), para não pôr lote no rio. */
function layerIndex(name) {
  try {
    const node = doc
      .getRoot()
      .listNodes()
      .find((n) => n.getName() === name);
    if (!node?.getMesh()) return () => false;
    const tmp = {
      getRoot: () => ({
        listNodes: () => [
          {
            getName: () => 'roads',
            getMesh: () => node.getMesh(),
            getWorldMatrix: () => node.getWorldMatrix(),
          },
        ],
      }),
    };
    return roadIndex(tmp).isRoad;
  } catch {
    return () => false;
  }
}
const isWater = layerIndex('water');

// ---------------------------------------------------------------- lotes antigos: mancha urbana e zonas
const oldMeta = JSON.parse(readFileSync(lotsJsonOsm, 'utf8'));
const OLD_N = oldMeta.pontos,
  OLD_COUNT = oldMeta.resumo.total;
const oldBuf = readFileSync(lotsBinOsm);
const ob = oldBuf.buffer.slice(oldBuf.byteOffset, oldBuf.byteOffset + oldBuf.byteLength);
const oldPts = new Float32Array(ob, 0, OLD_COUNT * OLD_N * 2);
const oldZones = new Uint8Array(ob, OLD_COUNT * OLD_N * 2 * 4 + OLD_COUNT * 4, OLD_COUNT);
const URBAN = 50;
const urban = new Map(); // célula de 50 m → zona do lote antigo com centro nela
for (let i = 0; i < OLD_COUNT; i++) {
  let sx = 0,
    sz = 0;
  for (let k = 0; k < OLD_N; k++) {
    sx += oldPts[(i * OLD_N + k) * 2];
    sz += oldPts[(i * OLD_N + k) * 2 + 1];
  }
  const key = Math.floor(sz / OLD_N / URBAN) * 1e6 + Math.floor(sx / OLD_N / URBAN);
  if (!urban.has(key)) urban.set(key, oldZones[i]);
}
/** A zona do lote antigo perto do ponto (até 100 m), ou null fora da mancha urbana. */
const zoneNear = (x, z) => {
  const cx = Math.floor(x / URBAN),
    cz = Math.floor(z / URBAN);
  for (let r = 0; r <= 2; r++)
    for (let dz = -r; dz <= r; dz++)
      for (let dx = -r; dx <= r; dx++) {
        if (Math.max(Math.abs(dx), Math.abs(dz)) !== r) continue;
        const v = urban.get((cz + dz) * 1e6 + cx + dx);
        if (v !== undefined) return v;
      }
  return null;
};

// ---------------------------------------------------------------- o grafo da cidade inteira
const pieces = []; // {pts: [{x,z}], w}
const junctions = []; // {x, z, r}
const deadEnds = []; // {x, z, R}
const half = OPT.step / 2;
/**
 * Corta a linha no quadrado [cx ± h] (com sobra): devolve os trechos que ficam dentro. Cada segmento é cortado pelo
 * método de Liang-Barsky, então um segmento longo que atravessa o quadrado com as duas pontas fora também entra
 * (antes ele sumia, e a rua reta que cruzava o quadrado na diagonal ficava com um buraco).
 */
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
  return out.filter((c) => c.length > 1);
}
/** O pedaço do segmento a–b dentro do retângulo [x0, z0, x1, z1] (Liang-Barsky), ou null. */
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
let tiles = 0;
for (let cz = bbox[1] + half; cz < bbox[3] + half; cz += OPT.step) {
  for (let cx = bbox[0] + half; cx < bbox[2] + half; cx += OPT.step) {
    if (!nearRoad(cx, cz, half)) continue;
    tiles++;
    const g = roadGraph(isRoad, cx, cz, { ...GRAPH, size: OPT.tile });
    // Largura padrão por classe (lib/road-width.js): medida no asfalto, a mesma rua saía com 5 m num pedaço e 9 m no
    // outro, e a guia fazia um dente; o grafo dos carros usa a mesma largura.
    for (const e of g.edges)
      for (const piece of clip(e.points, cx, cz, half + OPT.overlap))
        pieces.push({ pts: piece, w: roadWidth(e.width) });
    for (const n of g.nodes) {
      if (Math.abs(n.x - cx) > half || Math.abs(n.z - cz) > half) continue;
      const w = Math.max(...n.edges.map((id) => roadWidth(g.edges[id].width)));
      if (n.edges.length >= 3)
        junctions.push({
          x: n.x,
          z: n.z,
          r: w / 2,
          w,
          // Os braços (rumo e meia largura), para arredondar as esquinas.
          arms: n.edges.map((id, i) => ({
            h: n.arms[i],
            half: roadWidth(g.edges[id].width) / 2,
          })),
        });
      else if (n.kind === 'fim') {
        const e = g.edges[n.edges[0]];
        const pts = e.a === n.id ? e.points.slice().reverse() : e.points;
        const back = pts[Math.max(0, pts.length - 3)];
        const h = Math.atan2(n.x - back.x, n.z - back.z);
        const R = Math.max(9, 1.15 * w);
        deadEnds.push({ x: n.x + Math.sin(h) * R * 0.35, z: n.z + Math.cos(h) * R * 0.35, R });
      }
    }
  }
}

// ---------------------------------------------------------------- índice das ruas (para a calçada e os lotes)
const SEG = 25;
const segIndex = new Map();
const addSeg = (s) => {
  const r = s.h + OPT.sidewalk + 1;
  for (
    let cz = Math.floor((Math.min(s.az, s.bz) - r) / SEG);
    cz <= Math.floor((Math.max(s.az, s.bz) + r) / SEG);
    cz++
  )
    for (
      let cx = Math.floor((Math.min(s.ax, s.bx) - r) / SEG);
      cx <= Math.floor((Math.max(s.ax, s.bx) + r) / SEG);
      cx++
    ) {
      const k = cz * 1e6 + cx;
      (segIndex.get(k) ?? segIndex.set(k, []).get(k)).push(s);
    }
};
for (const p of pieces)
  for (let i = 1; i < p.pts.length; i++)
    addSeg({ ax: p.pts[i - 1].x, az: p.pts[i - 1].z, bx: p.pts[i].x, bz: p.pts[i].z, h: p.w / 2 });
for (const j of junctions) addSeg({ ax: j.x, az: j.z, bx: j.x, bz: j.z, h: j.r * 1.1 });
for (const d of deadEnds) addSeg({ ax: d.x, az: d.z, bx: d.x, bz: d.z, h: d.R });
const segDist = (x, z, s) => {
  const dx = s.bx - s.ax,
    dz = s.bz - s.az,
    l2 = dx * dx + dz * dz;
  const t = l2 ? Math.max(0, Math.min(1, ((x - s.ax) * dx + (z - s.az) * dz) / l2)) : 0;
  return Math.hypot(x - (s.ax + dx * t), z - (s.az + dz * t));
};
/** O ponto cai na rua mais a calçada (`extra` m além da borda do asfalto)? */
const onStreet = (x, z, extra = OPT.sidewalk) => {
  const list = segIndex.get(Math.floor(z / SEG) * 1e6 + Math.floor(x / SEG));
  return !!list && list.some((s) => segDist(x, z, s) < s.h + extra - 0.05);
};

// ---------------------------------------------------------------- malha nova das ruas
const pos = [],
  idx = [];
const vert = (x, z) => {
  pos.push(x, 0, z);
  return pos.length / 3 - 1;
};
/** Triângulo no mesmo sentido dos discos (horário no plano x, z). */
const tri = (a, b, c) => {
  const area =
    (pos[b * 3] - pos[a * 3]) * (pos[c * 3 + 2] - pos[a * 3 + 2]) -
    (pos[b * 3 + 2] - pos[a * 3 + 2]) * (pos[c * 3] - pos[a * 3]);
  if (area > 0) idx.push(a, c, b);
  else idx.push(a, b, c);
};
for (const p of pieces) {
  const n = p.pts.length;
  const L = [],
    Rr = [];
  for (let i = 0; i < n; i++) {
    const a = p.pts[Math.max(0, i - 1)],
      b = p.pts[Math.min(n - 1, i + 1)];
    let dx = b.x - a.x,
      dz = b.z - a.z;
    const l = Math.hypot(dx, dz) || 1;
    dx /= l;
    dz /= l;
    // Normal à esquerda; nas dobras, a média (as curvas já são arcos de passo curto, o chanfro é mínimo).
    const nx = -dz,
      nz = dx,
      h = p.w / 2;
    L.push(vert(p.pts[i].x + nx * h, p.pts[i].z + nz * h));
    Rr.push(vert(p.pts[i].x - nx * h, p.pts[i].z - nz * h));
  }
  for (let i = 1; i < n; i++) idx.push(L[i - 1], Rr[i - 1], L[i], L[i], Rr[i - 1], Rr[i]);
}
for (const j of junctions) {
  const c = vert(j.x, j.z),
    seg = 32,
    r = j.w * OPT.discK;
  const ring = [];
  for (let k = 0; k < seg; k++)
    ring.push(
      vert(j.x + Math.cos((k / seg) * Math.PI * 2) * r, j.z + Math.sin((k / seg) * Math.PI * 2) * r)
    );
  for (let k = 0; k < seg; k++) idx.push(c, ring[(k + 1) % seg], ring[k]);
  for (const fill of curbFillets(j.x, j.z, j.arms, {
    radius: OPT.curbRadius,
    reach: OPT.curbReach,
  })) {
    const ci = vert(fill.c.x, fill.c.z);
    const arc = fill.arc.map((p) => vert(p.x, p.z));
    for (let k = 0; k + 1 < arc.length; k++) tri(ci, arc[k], arc[k + 1]);
  }
}

// ---------------------------------------------------------------- lotes em fila ao longo das ruas
const LOTB = 50;
const lotIndex = new Map();
const lots = [];
const polyBox = (poly) => {
  let x0 = Infinity,
    z0 = Infinity,
    x1 = -Infinity,
    z1 = -Infinity;
  for (const [x, z] of poly) {
    x0 = Math.min(x0, x);
    x1 = Math.max(x1, x);
    z0 = Math.min(z0, z);
    z1 = Math.max(z1, z);
  }
  return [x0, z0, x1, z1];
};
const pip = (x, z, poly) => {
  let inside = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
    const [ax, az] = poly[i],
      [bx, bz] = poly[j];
    if (az > z !== bz > z && x < ((bx - ax) * (z - az)) / (bz - az) + ax) inside = !inside;
  }
  return inside;
};
/** Fração da área do lote (amostrada a cada 1,5 m) que cai na rua, na água ou em outro lote. */
function conflict(poly) {
  const [x0, z0, x1, z1] = polyBox(poly);
  const near = new Set();
  for (let cz = Math.floor(z0 / LOTB); cz <= Math.floor(z1 / LOTB); cz++)
    for (let cx = Math.floor(x0 / LOTB); cx <= Math.floor(x1 / LOTB); cx++)
      for (const l of lotIndex.get(cz * 1e6 + cx) ?? []) near.add(l);
  const others = [...near].filter(
    (l) => !(l.box[2] < x0 || l.box[0] > x1 || l.box[3] < z0 || l.box[1] > z1)
  );
  let total = 0,
    bad = 0,
    street = 0;
  for (let z = z0 + 0.75; z < z1; z += 1.5)
    for (let x = x0 + 0.75; x < x1; x += 1.5) {
      if (!pip(x, z, poly)) continue;
      total++;
      if (onStreet(x, z)) street++;
      else if (isWater(x, z) || others.some((o) => pip(x, z, o.poly))) bad++;
    }
  return total ? { street: street / total, other: bad / total } : { street: 1, other: 1 };
}
const along = (pts, d) => {
  let run = 0;
  for (let i = 1; i < pts.length; i++) {
    const seg = Math.hypot(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z);
    if (run + seg >= d) {
      const k = seg ? (d - run) / seg : 0;
      return {
        x: pts[i - 1].x + (pts[i].x - pts[i - 1].x) * k,
        z: pts[i - 1].z + (pts[i].z - pts[i - 1].z) * k,
        dx: (pts[i].x - pts[i - 1].x) / (seg || 1),
        dz: (pts[i].z - pts[i - 1].z) / (seg || 1),
      };
    }
    run += seg;
  }
  const a = pts[pts.length - 2],
    b = pts[pts.length - 1];
  const seg = Math.hypot(b.x - a.x, b.z - a.z) || 1;
  return { x: b.x, z: b.z, dx: (b.x - a.x) / seg, dz: (b.z - a.z) / seg };
};
const lengthOf = (pts) =>
  pts.reduce((s, p, i) => (i ? s + Math.hypot(p.x - pts[i - 1].x, p.z - pts[i - 1].z) : 0), 0);
/** Fundo livre a partir de (x, z) na direção (nx, nz): até a calçada da rua de trás (metade, se for perto). */
function freeDepth(x, z, nx, nz) {
  for (let d = 1; d <= OPT.depthMax * 2; d += 1) {
    if (onStreet(x + nx * d, z + nz * d) || isWater(x + nx * d, z + nz * d))
      return d <= OPT.depthMax * 2 ? Math.min(OPT.depthMax, (d - 1) / 2) : OPT.depthMax;
  }
  return OPT.depthMax;
}
/** Quadrilátero convexo (todas as viradas para o mesmo lado, nenhuma reta)? */
const convex = (q) => {
  let sign = 0;
  for (let i = 0; i < 4; i++) {
    const a = q[i],
      b = q[(i + 1) % 4],
      c = q[(i + 2) % 4];
    const cr = (b[0] - a[0]) * (c[1] - b[1]) - (b[1] - a[1]) * (c[0] - b[0]);
    if (Math.abs(cr) < 1e-6) return false;
    if (!sign) sign = Math.sign(cr);
    else if (Math.sign(cr) !== sign) return false;
  }
  return true;
};
/** Os 16 pontos do lote: 4 por lado do quadrilátero (frente, lado, fundo, lado). */
const sixteen = (q) => {
  const out = [];
  for (let s = 0; s < 4; s++) {
    const a = q[s],
      b = q[(s + 1) % 4];
    for (let k = 0; k < LOT_POINTS / 4; k++) {
      const t = k / (LOT_POINTS / 4);
      out.push([+(a[0] + (b[0] - a[0]) * t).toFixed(2), +(a[1] + (b[1] - a[1]) * t).toFixed(2)]);
    }
  }
  return out;
};
const nearJunction = (x, z) =>
  junctions.some((j) => Math.hypot(x - j.x, z - j.z) < j.w / 2 + OPT.sidewalk + OPT.cornerExtra);
// As ruas mais largas primeiro: a frente boa fica com elas.
const order = pieces.map((p, i) => i).sort((a, b) => pieces[b].w - pieces[a].w);
let tried = 0;
for (const pi of order) {
  const p = pieces[pi];
  const total = lengthOf(p.pts);
  if (total < OPT.frontageMin) continue;
  for (const side of [1, -1]) {
    const off = p.w / 2 + OPT.sidewalk;
    const count = Math.max(1, Math.round(total / OPT.frontage));
    const F = total / count;
    if (F < OPT.frontageMin) continue;
    for (let k = 0; k < count; k++) {
      tried++;
      const a = along(p.pts, k * F + 0.15),
        b = along(p.pts, (k + 1) * F - 0.15);
      // Normal para o lado `side` (esquerda = +1).
      const na = { x: -a.dz * side, z: a.dx * side },
        nb = { x: -b.dz * side, z: b.dx * side };
      const fa = [a.x + na.x * off, a.z + na.z * off],
        fb = [b.x + nb.x * off, b.z + nb.z * off];
      const mx = (fa[0] + fb[0]) / 2,
        mz = (fa[1] + fb[1]) / 2;
      if (zoneNear(mx, mz) === null) continue;
      if (nearJunction(fa[0], fa[1]) || nearJunction(fb[0], fb[1])) continue;
      const depth = Math.min(
        freeDepth(fa[0], fa[1], na.x, na.z),
        freeDepth(fb[0], fb[1], nb.x, nb.z),
        freeDepth(mx, mz, (na.x + nb.x) / 2, (na.z + nb.z) / 2)
      );
      let ok = null;
      for (let d = depth; d >= OPT.depthMin; d -= 4) {
        const q = [
          fa,
          fb,
          [fb[0] + nb.x * d, fb[1] + nb.z * d],
          [fa[0] + na.x * d, fa[1] + na.z * d],
        ];
        // Quadrilátero torcido (curva fechada demais por dentro): fora.
        const area = polygonArea(q);
        if (area < OPT.frontageMin * OPT.depthMin * 0.8) break;
        // Só quadrilátero convexo: no lado de dentro de uma curva fechada, o fundo mais fundo que o raio cruza
        // os lados (o lote "torcido" saía em leque, por cima dos vizinhos).
        if (!convex(q)) continue;
        const c = conflict(q);
        if (c.street <= 0.01 && c.other <= OPT.maxOverlap) {
          ok = q;
          break;
        }
      }
      if (!ok) continue;
      const poly = sixteen(ok);
      const box = polyBox(ok);
      const lot = { poly: ok, polygon: poly, box, area: polygonArea(ok), zone: zoneNear(mx, mz) };
      lots.push(lot);
      for (let cz = Math.floor(box[1] / LOTB); cz <= Math.floor(box[3] / LOTB); cz++)
        for (let cx = Math.floor(box[0] / LOTB); cx <= Math.floor(box[2] / LOTB); cx++) {
          const key = cz * 1e6 + cx;
          (lotIndex.get(key) ?? lotIndex.set(key, []).get(key)).push(lot);
        }
    }
  }
}

// ---------------------------------------------------------------- saída: cidade.glb com as ruas novas
const roadsNode = doc
  .getRoot()
  .listNodes()
  .find((n) => n.getName() === 'roads');
const oldPrim = roadsNode.getMesh().listPrimitives()[0];
const oldColor = oldPrim.getAttribute('COLOR_0');
const roadY = (() => {
  const P = oldPrim.getAttribute('POSITION'),
    m = roadsNode.getWorldMatrix(),
    p = P.getElement(0, []);
  return m[1] * p[0] + m[5] * p[1] + m[9] * p[2] + m[13];
})();
for (let i = 1; i < pos.length; i += 3) pos[i] = roadY;
const buffer = doc.getRoot().listBuffers()[0];
const prim = doc
  .createPrimitive()
  .setAttribute(
    'POSITION',
    doc.createAccessor().setType('VEC3').setArray(new Float32Array(pos)).setBuffer(buffer)
  )
  .setIndices(
    doc.createAccessor().setType('SCALAR').setArray(new Uint32Array(idx)).setBuffer(buffer)
  )
  .setMaterial(oldPrim.getMaterial());
if (oldColor) {
  const c = oldColor.getElement(0, []);
  const col = new Float32Array((pos.length / 3) * 3);
  for (let i = 0; i < col.length; i += 3) col.set([c[0], c[1], c[2]], i);
  prim.setAttribute(
    'COLOR_0',
    doc.createAccessor().setType('VEC3').setArray(col).setBuffer(buffer)
  );
}
const mesh = doc.createMesh('roads').addPrimitive(prim);
const oldMesh = roadsNode.getMesh();
roadsNode.setMesh(mesh).setMatrix([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
oldMesh.listPrimitives().forEach((pr) => pr.dispose());
oldMesh.dispose();
// Sem os dados da malha antiga (que ficaram soltos).
await doc.transform(prune());
await io.write(glb, doc);

// ---------------------------------------------------------------- saída: lotes
const centroids = lots.map((l) => [
  l.polygon.reduce((s, p) => s + p[0], 0) / LOT_POINTS,
  l.polygon.reduce((s, p) => s + p[1], 0) / LOT_POINTS,
]);
let center = [0, 0];
try {
  center = JSON.parse(readFileSync(join(cityDir, 'predios.json'), 'utf8')).resumo.centro ?? center;
} catch {
  /* sem predios.json: centro 0, 0 */
}
const { district, districts } = assignDistricts(centroids, center);
const count = lots.length;
const polygons = new Float32Array(count * LOT_POINTS * 2);
const areas = new Float32Array(count),
  zones = new Uint8Array(count),
  vacancy = new Uint8Array(count).fill(1);
lots.forEach((l, i) => {
  l.polygon.forEach(([x, z], k) => {
    polygons[(i * LOT_POINTS + k) * 2] = x;
    polygons[(i * LOT_POINTS + k) * 2 + 1] = z;
  });
  areas[i] = l.area;
  zones[i] = l.zone;
});
writeFileSync(
  lotsBin,
  Buffer.concat([polygons, areas, zones, vacancy, district].map((a) => Buffer.from(a.buffer)))
);
const median = (list) => [...list].sort((a, b) => a - b)[list.length >> 1] ?? 0;
const resumo = {
  total: count,
  ocupados: 0,
  vazios: count,
  area_mediana_m2: Math.round(median(lots.map((l) => l.area))),
  preco_mediano_scity: median(lots.map((l) => lotPrice(l.area, l.zone))),
  valor_total_vazios_scity: lots.reduce((s, l) => s + lotPrice(l.area, l.zone), 0),
  por_zona: Object.fromEntries(
    ZONES.map((z, i) => [z.key, lots.filter((l) => l.zone === i).length])
  ),
  acima_do_gabarito: 0,
  bairros: districts.length,
};
writeFileSync(
  lotsJson,
  JSON.stringify({
    pontos: LOT_POINTS,
    zonas: ZONES,
    resumo,
    liberacao: {
      limiar: RELEASE_THRESHOLD,
      abertos_no_inicio: oldMeta.liberacao?.abertos_no_inicio ?? 1,
    },
    bairros: districts,
    gerado_por: 'city-streets-lots.js',
  })
);
// O resumo da cidade (predios.json) acompanha os lotes novos.
try {
  const pj = join(cityDir, 'predios.json');
  const pred = JSON.parse(readFileSync(pj, 'utf8'));
  pred.resumo.lotes = resumo;
  pred.resumo.glb_mb = +(statSync(glb).size / 1e6).toFixed(1);
  if (pred.resumo.camadas) pred.resumo.camadas.roads = idx.length / 3;
  writeFileSync(pj, JSON.stringify(pred));
} catch {
  /* sem predios.json */
}
console.log(
  JSON.stringify({
    quadrados: tiles,
    pedacosDeRua: pieces.length,
    cruzamentos: junctions.length,
    finaisDeRua: deadEnds.length,
    triangulosDeRua: idx.length / 3,
    frentesTentadas: tried,
    lotes: count,
    lotesAntes: OLD_COUNT,
    areaMediana: resumo.area_mediana_m2,
    bairros: districts.length,
    s: +((Date.now() - t0) / 1000).toFixed(1),
  })
);
