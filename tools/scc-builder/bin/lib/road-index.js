/**
 * O asfalto do modelo da cidade (camada `roads` do cidade.glb) como predicado: `isRoad(x, z)` diz se o ponto
 * (coordenadas do Three.js, em metros) cai num triângulo de rua. Índice em grade de `cell` m, para as
 * ferramentas que rodam o grafo das ruas (docs/proposta-cidade-realista/ruas-grafo.js) fora do navegador.
 */
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';

/** Lê o cidade.glb (com meshopt). */
export async function readCity(glbPath) {
  await MeshoptDecoder.ready;
  const io = new NodeIO()
    .registerExtensions(ALL_EXTENSIONS)
    .registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
  return io.read(glbPath);
}

/**
 * Os triângulos de rua no plano XZ (com a matriz do nó) e o predicado. `keep(tri)` filtra os triângulos
 * (por exemplo, só os de uma região). Devolve {isRoad, bbox: [x0, z0, x1, z1], triangles}. `layer` troca a camada (por
 * exemplo, `water`: o predicado diz se o ponto cai na água).
 */
export function roadIndex(doc, { cell = 8, keep = () => true, layer = 'roads' } = {}) {
  const node = doc
    .getRoot()
    .listNodes()
    .find((n) => n.getName() === layer);
  if (!node?.getMesh()) throw new Error(`cidade.glb sem a camada ${layer}`);
  const m = node.getWorldMatrix();
  const tris = [];
  for (const prim of node.getMesh().listPrimitives()) {
    const P = prim.getAttribute('POSITION'),
      I = prim.getIndices();
    const count = I ? I.getCount() : P.getCount();
    const p = [];
    for (let t = 0; t < count; t += 3) {
      const v = [0, 1, 2].map((k) => {
        P.getElement(I ? I.getScalar(t + k) : t + k, p);
        return [
          m[0] * p[0] + m[4] * p[1] + m[8] * p[2] + m[12],
          m[2] * p[0] + m[6] * p[1] + m[10] * p[2] + m[14],
        ];
      });
      if (keep(v)) tris.push(v);
    }
  }
  let x0 = Infinity,
    z0 = Infinity,
    x1 = -Infinity,
    z1 = -Infinity;
  const cells = new Map();
  tris.forEach((t, i) => {
    const xs = t.map((q) => q[0]),
      zs = t.map((q) => q[1]);
    x0 = Math.min(x0, ...xs);
    x1 = Math.max(x1, ...xs);
    z0 = Math.min(z0, ...zs);
    z1 = Math.max(z1, ...zs);
    for (
      let cz = Math.floor(Math.min(...zs) / cell);
      cz <= Math.floor(Math.max(...zs) / cell);
      cz++
    )
      for (
        let cx = Math.floor(Math.min(...xs) / cell);
        cx <= Math.floor(Math.max(...xs) / cell);
        cx++
      ) {
        const k = cz * 1e6 + cx;
        (cells.get(k) ?? cells.set(k, []).get(k)).push(i);
      }
  });
  const inside = ([a, b, c], x, z) => {
    const d1 = (x - b[0]) * (a[1] - b[1]) - (a[0] - b[0]) * (z - b[1]);
    const d2 = (x - c[0]) * (b[1] - c[1]) - (b[0] - c[0]) * (z - c[1]);
    const d3 = (x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (z - a[1]);
    return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
  };
  const isRoad = (x, z) => {
    const list = cells.get(Math.floor(z / cell) * 1e6 + Math.floor(x / cell));
    return !!list && list.some((i) => inside(tris[i], x, z));
  };
  /** Tem rua na célula da grade em volta de (x, z)? (barato: só o índice). */
  const nearRoad = (x, z, r) => {
    for (let cz = Math.floor((z - r) / cell); cz <= Math.floor((z + r) / cell); cz++)
      for (let cx = Math.floor((x - r) / cell); cx <= Math.floor((x + r) / cell); cx++)
        if (cells.has(cz * 1e6 + cx)) return true;
    return false;
  };
  return { isRoad, nearRoad, bbox: [x0, z0, x1, z1], triangles: tris.length };
}
