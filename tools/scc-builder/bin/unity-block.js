#!/usr/bin/env node
/**
 * Recorta um quarteirão da cidade importada para o cliente Unity (ADR-0017): as ruas, o chão, a água, os
 * prédios do modelo da cidade, os lotes e o grafo das ruas (linha do meio com as curvas, larguras e
 * cruzamentos, o mesmo do street view em docs/proposta-cidade-realista/ruas-grafo.js), num JSON só.
 *
 *   node tools/scc-builder/bin/unity-block.js <pasta-da-cidade> <saída.json> [--x=-241.6] [--z=4462.6] [--radius=160]
 *
 * Coordenadas: metros, com a origem no centro do recorte, já no sistema do Unity (y para cima; o z do Three.js
 * vira -z, e os triângulos trocam de ordem para continuarem virados para cima). As malhas vão como listas
 * planas (posições x, y, z; índices; cores por vértice em 0–1), porque o JsonUtility do Unity não lê listas de
 * listas. Os lotes vão com os 16 pontos (x, z) em sequência.
 *
 * Os dados da cidade (`.local/cidades/<cidade>`) ficam fora do git, e o JSON gerado também (vai para
 * Assets/StreamingAssets/Quarteirao, ignorado no .gitignore do projeto Unity).
 */
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';

const [cityDir, outFile, ...flags] = process.argv.slice(2);
if (!cityDir || !outFile) {
  console.error('uso: unity-block.js <pasta-da-cidade> <saída.json> [--x=] [--z=] [--radius=]');
  process.exit(2);
}
const flag = (name, dflt) => {
  const f = flags.find((a) => a.startsWith(`--${name}=`));
  return f ? Number(f.split('=')[1]) : dflt;
};
const CX = flag('x', -241.6),
  CZ = flag('z', 4462.6),
  R = flag('radius', 160);

// ---------------------------------------------------------------- malhas da cidade
await MeshoptDecoder.ready;
const io = new NodeIO()
  .registerExtensions(ALL_EXTENSIONS)
  .registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
const doc = await io.read(join(cityDir, 'cidade.glb'));

/** As malhas de cada camada, no mundo (com a matriz do nó), cortadas pelo quadrado do recorte. */
function layer(name, margin = 0) {
  const node = doc
    .getRoot()
    .listNodes()
    .find((n) => n.getName() === name);
  if (!node?.getMesh()) return null;
  const m = node.getWorldMatrix();
  const tx = (x, y, z) => [
    m[0] * x + m[4] * y + m[8] * z + m[12],
    m[1] * x + m[5] * y + m[9] * z + m[13],
    m[2] * x + m[6] * y + m[10] * z + m[14],
  ];
  const pos = [],
    col = [],
    idx = [];
  const remap = new Map();
  let triangles = 0;
  for (const prim of node.getMesh().listPrimitives()) {
    const P = prim.getAttribute('POSITION'),
      C = prim.getAttribute('COLOR_0'),
      I = prim.getIndices();
    const count = I ? I.getCount() : P.getCount();
    const vert = (i) => {
      const key = `${prim.getName()}:${i}`;
      if (remap.has(key)) return remap.get(key);
      const p = P.getElement(i, []);
      const [x, y, z] = tx(p[0], p[1], p[2]);
      pos.push(+(x - CX).toFixed(3), +y.toFixed(3), +(-(z - CZ)).toFixed(3));
      if (C) {
        const c = C.getElement(i, []);
        // O gltf-transform já devolve a cor normalizada em 0–1; inteira sem normalização vai pela escala do tipo.
        const k =
          C.getNormalized() || C.getComponentType() === 5126
            ? 1
            : C.getComponentType() === 5121
              ? 1 / 255
              : 1 / 65535;
        col.push(+(c[0] * k).toFixed(3), +(c[1] * k).toFixed(3), +(c[2] * k).toFixed(3));
      }
      remap.set(key, pos.length / 3 - 1);
      return pos.length / 3 - 1;
    };
    for (let t = 0; t < count; t += 3) {
      const ia = I ? I.getScalar(t) : t,
        ib = I ? I.getScalar(t + 1) : t + 1,
        ic = I ? I.getScalar(t + 2) : t + 2;
      const pa = P.getElement(ia, []),
        pb = P.getElement(ib, []),
        pc = P.getElement(ic, []);
      const wa = tx(...pa),
        wb = tx(...pb),
        wc = tx(...pc);
      const inside = (w) => Math.abs(w[0] - CX) <= R + margin && Math.abs(w[2] - CZ) <= R + margin;
      if (!inside(wa) && !inside(wb) && !inside(wc)) continue;
      // Ordem trocada: com o z invertido, o triângulo continua virado para cima.
      idx.push(vert(ia), vert(ic), vert(ib));
      triangles++;
    }
  }
  return { pos, col, idx, triangles };
}

const roads = layer('roads', 20);
const buildings = layer('buildings', 0);
const land = layer('land', 20);
const water = layer('water', 20);

// ---------------------------------------------------------------- o asfalto como predicado (para o grafo)
function roadIndex() {
  const node = doc
    .getRoot()
    .listNodes()
    .find((n) => n.getName() === 'roads');
  const m = node.getWorldMatrix();
  const tris = [];
  for (const prim of node.getMesh().listPrimitives()) {
    const P = prim.getAttribute('POSITION'),
      I = prim.getIndices();
    const count = I ? I.getCount() : P.getCount();
    for (let t = 0; t < count; t += 3) {
      const v = [0, 1, 2].map((k) => {
        const p = P.getElement(I ? I.getScalar(t + k) : t + k, []);
        return [
          m[0] * p[0] + m[4] * p[1] + m[8] * p[2] + m[12],
          m[2] * p[0] + m[6] * p[1] + m[10] * p[2] + m[14],
        ];
      });
      if (v.every(([x, z]) => Math.abs(x - CX) > R + 150 || Math.abs(z - CZ) > R + 150)) continue;
      tris.push(v);
    }
  }
  const CELL = 8,
    cells = new Map();
  tris.forEach((t, i) => {
    const xs = t.map((p) => p[0]),
      zs = t.map((p) => p[1]);
    for (
      let cz = Math.floor(Math.min(...zs) / CELL);
      cz <= Math.floor(Math.max(...zs) / CELL);
      cz++
    )
      for (
        let cx = Math.floor(Math.min(...xs) / CELL);
        cx <= Math.floor(Math.max(...xs) / CELL);
        cx++
      ) {
        const k = `${cx},${cz}`;
        (cells.get(k) ?? cells.set(k, []).get(k)).push(i);
      }
  });
  const inside = ([a, b, c], x, z) => {
    const d1 = (x - b[0]) * (a[1] - b[1]) - (a[0] - b[0]) * (z - b[1]);
    const d2 = (x - c[0]) * (b[1] - c[1]) - (b[0] - c[0]) * (z - c[1]);
    const d3 = (x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (z - a[1]);
    return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
  };
  return (x, z) =>
    (cells.get(`${Math.floor(x / CELL)},${Math.floor(z / CELL)}`) ?? []).some((i) =>
      inside(tris[i], x, z)
    );
}
const here = dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'));
const grafoUrl = pathToFileURL(
  resolve(here, '../../../docs/proposta-cidade-realista/ruas-grafo.js')
).href;
const { roadGraph } = await import(grafoUrl);
const isRoad = roadIndex();
// O grafo de 240 m em volta do centro (o mesmo tamanho do street view).
const graph = roadGraph(isRoad, CX, CZ);
const toU = (p) => ({ x: +(p.x - CX).toFixed(2), z: +(-(p.z - CZ)).toFixed(2) });
const edges = graph.edges.map((e) => ({
  id: e.id,
  a: e.a,
  b: e.b,
  width: e.width,
  points: e.points.flatMap((p) => {
    const q = toU(p);
    return [q.x, q.z];
  }),
}));
const nodes = graph.nodes.map((n) => ({ id: n.id, kind: n.kind, ...toU(n) }));

// ---------------------------------------------------------------- lotes
const meta = JSON.parse(readFileSync(join(cityDir, 'lotes.json'), 'utf8'));
const N = meta.pontos,
  COUNT = meta.resumo.total;
const bin = readFileSync(join(cityDir, 'lotes.bin'));
const buf = bin.buffer.slice(bin.byteOffset, bin.byteOffset + bin.byteLength);
const polygons = new Float32Array(buf, 0, COUNT * N * 2);
const areas = new Float32Array(buf, COUNT * N * 2 * 4, COUNT);
const zones = new Uint8Array(buf, COUNT * N * 2 * 4 + COUNT * 4, COUNT);
const lots = [];
for (let i = 0; i < COUNT; i++) {
  let sx = 0,
    sz = 0;
  for (let k = 0; k < N; k++) {
    sx += polygons[(i * N + k) * 2];
    sz += polygons[(i * N + k) * 2 + 1];
  }
  sx /= N;
  sz /= N;
  if (Math.abs(sx - CX) > R || Math.abs(sz - CZ) > R) continue;
  const pts = [];
  for (let k = 0; k < N; k++)
    pts.push(
      +(polygons[(i * N + k) * 2] - CX).toFixed(2),
      +(-(polygons[(i * N + k) * 2 + 1] - CZ)).toFixed(2)
    );
  lots.push({ id: i, area: +areas[i].toFixed(1), zone: zones[i], points: pts });
}

// ---------------------------------------------------------------- saída
const groundY = roads.pos.length ? Math.min(...roads.pos.filter((_, i) => i % 3 === 1)) : 0;
const out = {
  formato: 1,
  cidade: 'pittsburg',
  centro: [CX, CZ],
  raio: R,
  chao: +groundY.toFixed(3),
  fonte:
    'Modelo da cidade importado (tools/scc-builder/bin/city-import.js) e lotes da cidade; ruas pelo grafo de ruas-grafo.js',
  ruas: roads,
  predios: buildings,
  terreno: land,
  agua: water,
  lotes: lots,
  grafo: { nos: nodes, trechos: edges },
};
mkdirSync(dirname(outFile), { recursive: true });
writeFileSync(outFile, JSON.stringify(out));
const kb = Math.round(JSON.stringify(out).length / 1024);
console.log(
  JSON.stringify({
    arquivo: outFile,
    kb,
    ruas: roads.triangles,
    predios: buildings?.triangles ?? 0,
    terreno: land?.triangles ?? 0,
    agua: water?.triangles ?? 0,
    lotes: lots.length,
    nos: nodes.length,
    trechos: edges.length,
    chao: out.chao,
  })
);
