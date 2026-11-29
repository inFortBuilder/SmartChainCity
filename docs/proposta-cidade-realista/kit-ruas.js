// Ruas do street view com as peças do kit de ruas (docs/desenvolvimento/street-view.md, "Kit de ruas").
//
// O kit ("modular kit city build v2", licença não confirmada) só existe em .local/rouds/kit-ruas.glb, gerado
// por tools/scc-builder/bin/road-kit.js. Sem ele, nada muda: ficam as ruas de hoje.
//
// Com o kit, a cada grafo novo (ruas-grafo.js, refeito a cada 60 m em volta do avatar):
// - cruzamento de 4 braços em ângulo reto (até 20° fora): a peça de cruzamento de 2 faixas, ou a de 4 se a
//   rua mais larga passar de 12 m, girada pelo 1º braço. A peça vem com a calçada nos cantos: ela sai (fica só o
//   asfalto, com as faixas de pedestre e o PARE), e cada eixo da peça tem a escala da sua rua: o braço de asfalto
//   (4,5 m na de 2 faixas, 12,2 m na de 4, medidos no GLB) fica com a largura da rua que chega. A calçada e a guia
//   do street view contornam o asfalto da peça (`junctions`, ruas-grafo.js);
// - T em ângulo reto: a mesma peça; o braço que falta fica embaixo da calçada do street view;
// - trechos: uma faixa contínua (fita) ao longo da linha do meio, na largura da rua, com a textura da reta de 2
//   faixas (ou 4, acima de 12 m) recortada do atlas e repetida a cada 5,70 m. Nas dobras, a fita vira em
//   chanfro (as duas bordas se encontram), sem quebrar a linha amarela. Ela começa e acaba fora da peça de
//   cruzamento;
// - o que não é ângulo reto (X agudo, 5 braços) fica com o asfalto do OSM, que continua por baixo. Esse
//   asfalto ganha a textura do asfalto liso do kit (recortada do atlas, repetida a cada 7,71 m pelo mundo),
//   para não destoar das peças. Vale também para o mapa visto de cima.
// As peças ficam 3 cm acima do asfalto do OSM. As listras das faixas de pedestre de hoje (faixas.js) saem só
// dentro das peças de cruzamento, que já trazem as delas; no cruzamento torto (sem peça), elas continuam.
//
// PREMISSAS: ângulo reto até 20° fora; 4 faixas acima de 12 m de largura; escala de cada eixo entre 0,6 e 3; o
// asfalto da peça é o que fica até 3 cm de altura (a calçada dela fica a 8–17 cm); os braços da peça são
// cortados a 3,2 m do quadrado do meio (sobram as faixas de pedestre): com a escala de cada eixo, o braço
// inteiro esticava até ~14 m em linha reta, e a rua de verdade já tinha dobrado.

export const KIT = { url: '../../.local/rouds/kit-ruas.glb', square: (20 * Math.PI) / 180, wide: 12, minScale: 0.6, maxScale: 3, lift: 0.03, max: 2000, asphaltY: 0.03, armKeep: 3.2, overlap: 1.2 };

const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));

/** Os braços em ângulo reto? Devolve o rumo do 1º braço e quais dos 4 rumos (0°, 90°, 180°, 270°) existem. */
export function squareArms(arms, tol = KIT.square) {
  if (!arms.length) return null;
  const base = arms[0];
  const slots = [false, false, false, false];
  for (const a of arms) {
    const rel = wrap(a - base);
    const q = Math.round(rel / (Math.PI / 2));
    if (Math.abs(rel - q * (Math.PI / 2)) > tol) return null;
    const k = ((q % 4) + 4) % 4;
    if (slots[k]) return null;
    slots[k] = true;
  }
  return { base, slots };
}

/** Comprimento de uma linha de pontos {x, z}. */
const lengthOf = (pts) => pts.reduce((sum, p, i) => (i ? sum + Math.hypot(p.x - pts[i - 1].x, p.z - pts[i - 1].z) : 0), 0);

/** Ponto a `d` metros do começo da linha. */
function pointAt(pts, d) {
  let run = 0;
  for (let i = 1; i < pts.length; i++) {
    const seg = Math.hypot(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z);
    if (run + seg >= d) {
      const t = seg ? (d - run) / seg : 0;
      return { x: pts[i - 1].x + (pts[i].x - pts[i - 1].x) * t, z: pts[i - 1].z + (pts[i].z - pts[i - 1].z) * t, i };
    }
    run += seg;
  }
  const last = pts[pts.length - 1];
  return { x: last.x, z: last.z, i: pts.length - 1 };
}

/** Corta `a` metros do começo e `b` do fim da linha (nada sobra se a linha for mais curta). */
export function trimPolyline(pts, a, b) {
  const total = lengthOf(pts);
  if (total - a - b < 0.5) return [];
  const p = pointAt(pts, a), q = pointAt(pts, total - b);
  // p fica no segmento que termina em pts[p.i] e q no que termina em pts[q.i]: no meio, pts[p.i .. q.i − 1].
  const line = [p, ...pts.slice(p.i, q.i), q].map(({ x, z }) => ({ x, z }));
  return line.filter((pt, k) => k === 0 || Math.hypot(pt.x - line[k - 1].x, pt.z - line[k - 1].z) > 0.05);
}

/**
 * A fita de uma rua: dois vértices por ponto da linha do meio, um de cada lado a meia largura, com chanfro nas
 * dobras (a normal é a média dos dois segmentos, esticada para a largura não afinar, até 2 vezes). UV: u de 0
 * (esquerda) a 1 (direita), v = distância / `repeat` (a peça se repete ao longo da rua). Devolve as posições,
 * as UVs e os índices, para juntar várias fitas numa malha só.
 */
export function ribbon(points, width, repeat, y = 0) {
  const n = points.length;
  const pos = [], uv = [], idx = [];
  let run = 0;
  for (let i = 0; i < n; i++) {
    const p = points[i];
    const a = points[Math.max(0, i - 1)], b = points[Math.min(n - 1, i + 1)];
    // Rumo antes e depois do ponto; a normal (para a esquerda) é a média.
    const d1 = i > 0 ? norm(p.x - a.x, p.z - a.z) : norm(b.x - p.x, b.z - p.z);
    const d2 = i < n - 1 ? norm(b.x - p.x, b.z - p.z) : d1;
    let nx = -(d1.z + d2.z), nz = d1.x + d2.x;
    const nl = Math.hypot(nx, nz) || 1;
    nx /= nl;
    nz /= nl;
    // Chanfro: no canto, a borda se afasta 1/cos(meio ângulo) para a largura não afinar.
    const cosHalf = Math.max(0.5, nx * -d1.z + nz * d1.x);
    const h = width / 2 / cosHalf;
    if (i > 0) run += Math.hypot(p.x - points[i - 1].x, p.z - points[i - 1].z);
    pos.push(p.x + nx * h, y, p.z + nz * h, p.x - nx * h, y, p.z - nz * h);
    uv.push(0, run / repeat, 1, run / repeat);
    if (i > 0) {
      const k = i * 2;
      idx.push(k - 2, k, k - 1, k - 1, k, k + 1);
    }
  }
  return { pos, uv, idx };
}

const norm = (x, z) => {
  const l = Math.hypot(x, z) || 1;
  return { x: x / l, z: z / l };
};

/**
 * As peças para o grafo: lista de {code, x, z, yaw, sx, sz} (os cruzamentos); em `.streets`, as fitas dos
 * trechos: {code, width, points}; em `.junctions`, o asfalto de cada peça no mundo (para a calçada contornar):
 * {node, x, z, yaw, hx, hz, ax, bz, slots}. `size(code)` dá {w, l, arm: {ax, bz}} da peça (`arm`: a meia
 * largura do braço de asfalto ao longo de z e ao longo de x, medida no GLB sem a calçada). Puro, para os testes.
 */
export function layout(graph, size, opt = KIT) {
  const out = [];
  const junctions = [];
  const clamp = (v) => Math.max(opt.minScale, Math.min(opt.maxScale, v));
  // Quanto cada nó ocupa a partir do centro, por trecho (meia peça no eixo do braço), para a fita começar fora.
  const reserve = new Map();
  for (const n of graph.nodes) {
    if (n.kind !== 'cruz' && n.kind !== 'T') continue;
    const sq = squareArms(n.arms, opt.square);
    if (!sq || (n.kind === 'cruz' && sq.slots.some((s) => !s))) continue;
    const widths = n.edges.map((id) => graph.edges[id].width);
    const code = Math.max(...widths) > opt.wide ? 'cruz4' : 'cruz2';
    const piece = size(code);
    const arm = piece.arm ?? { ax: piece.w / 4, bz: piece.l / 4 };
    // O braço de cada trecho: 0 e 2 ao longo de z da peça, 1 e 3 ao longo de x.
    const slotOf = n.arms.map((a) => {
      const rel = Math.atan2(Math.sin(a - sq.base), Math.cos(a - sq.base));
      return ((Math.round(rel / (Math.PI / 2)) % 4) + 4) % 4;
    });
    const along = (ks) => {
      const w = n.edges.filter((_, i) => ks.includes(slotOf[i])).map((id) => graph.edges[id].width);
      return w.length ? Math.max(...w) : null;
    };
    const wz = along([0, 2]), wx = along([1, 3]);
    // A rua ao longo de z da peça ocupa o x dela (e vice-versa): cada eixo com a escala da sua rua.
    const sx = clamp((wz ?? wx) / (2 * arm.ax)), sz = clamp((wx ?? wz) / (2 * arm.bz));
    out.push({ code, x: n.x, z: n.z, yaw: sq.base, sx, sz });
    const hx = (piece.w * sx) / 2, hz = (piece.l * sz) / 2;
    junctions.push({ node: n.id, x: n.x, z: n.z, yaw: sq.base, hx, hz, ax: arm.ax * sx, bz: arm.bz * sz, slots: sq.slots });
    // A fita começa 1,2 m dentro do braço (por baixo da peça): cobre a fresta quando a rua chega torta.
    n.edges.forEach((id, i) => reserve.set(`${n.id}:${id}`, Math.max(0, (slotOf[i] % 2 === 0 ? hz : hx) - opt.overlap)));
  }
  // Trechos: a linha do meio cortada fora dos cruzamentos, para a fita.
  const streets = [];
  for (const e of graph.edges) {
    const pts = trimPolyline(e.points, reserve.get(`${e.a}:${e.id}`) ?? 0, reserve.get(`${e.b}:${e.id}`) ?? 0);
    if (pts.length < 2) continue;
    streets.push({ code: e.width > opt.wide ? 'reta4' : 'reta2', width: e.width, points: pts });
  }
  out.streets = streets;
  out.junctions = junctions;
  return out;
}

/**
 * Tira da peça de cruzamento a calçada que vem nos cantos: só ficam os triângulos do asfalto (até `maxY`), com
 * as faixas de pedestre e o PARE. Devolve a geometria nova, a meia largura dos braços de asfalto (`ax`: o
 * braço ao longo de z, medido em x na ponta da peça; `bz`: o braço ao longo de x, medido em z) e, com
 * `keep`, os braços cortados a `keep` do quadrado do meio (`size`: a peça cortada).
 */
export function asphaltOnly(THREE, geometry, maxY = KIT.asphaltY, armKeep = null) {
  const g = geometry.index ? geometry.toNonIndexed() : geometry.clone();
  const p = g.attributes.position;
  const keep = [];
  for (let t = 0; t < p.count; t += 3) if (Math.max(p.getY(t), p.getY(t + 1), p.getY(t + 2)) <= maxY) keep.push(t);
  const out = new THREE.BufferGeometry();
  for (const [name, attr] of Object.entries(g.attributes)) {
    const n = attr.itemSize, arr = new Float32Array(keep.length * 3 * n);
    keep.forEach((t, j) => {
      for (let v = 0; v < 3; v++) for (let c = 0; c < n; c++) arr[(j * 3 + v) * n + c] = attr.getComponent(t + v, c);
    });
    out.setAttribute(name, new THREE.BufferAttribute(arr, n));
  }
  // Meia largura dos braços: os pontos de asfalto numa linha perto da ponta da peça.
  const pos = out.attributes.position;
  let x0 = Infinity, x1 = -Infinity, z0 = Infinity, z1 = -Infinity;
  for (let i = 0; i < pos.count; i++) {
    x0 = Math.min(x0, pos.getX(i)); x1 = Math.max(x1, pos.getX(i));
    z0 = Math.min(z0, pos.getZ(i)); z1 = Math.max(z1, pos.getZ(i));
  }
  const inside = (x, z) => {
    for (let t = 0; t < pos.count; t += 3) {
      const ax = pos.getX(t), az = pos.getZ(t), bx = pos.getX(t + 1), bz = pos.getZ(t + 1), cx = pos.getX(t + 2), cz = pos.getZ(t + 2);
      const d1 = (x - bx) * (az - bz) - (ax - bx) * (z - bz), d2 = (x - cx) * (bz - cz) - (bx - cx) * (z - cz), d3 = (x - ax) * (cz - az) - (cx - ax) * (z - az);
      if (!((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0))) return true;
    }
    return false;
  };
  const halfSpan = (fixed, lo, hi, alongX) => {
    let a = null, b = null;
    for (let v = lo; v <= hi; v += 0.02) {
      if (alongX ? inside(v, fixed) : inside(fixed, v)) { a ??= v; b = v; }
    }
    return a === null ? null : (b - a) / 2;
  };
  const ax = halfSpan(z1 - 0.3, x0, x1, true), bz = halfSpan(x1 - 0.3, z0, z1, false);
  if (!armKeep || !ax || !bz) return { geometry: out, arm: ax && bz ? { ax, bz } : null, size: { w: x1 - x0, l: z1 - z0 } };
  const cx = ax + armKeep, cz = bz + armKeep;
  return { geometry: clipBox(THREE, out, cx, cz), arm: { ax, bz }, size: { w: 2 * cx, l: 2 * cz } };
}

/** Corta a malha (sem índice) na caixa |x| ≤ cx, |z| ≤ cz (Sutherland-Hodgman, com todos os atributos interpolados). */
export function clipBox(THREE, geometry, cx, cz) {
  const names = Object.keys(geometry.attributes);
  const attrs = names.map((n) => geometry.attributes[n]);
  const pos = geometry.attributes.position;
  const vert = (i) => attrs.map((a) => Array.from({ length: a.itemSize }, (_, c) => a.getComponent(i, c)));
  const P = names.indexOf('position');
  const planes = [[0, 1, cx], [0, -1, cx], [2, 1, cz], [2, -1, cz]]; // (eixo, sinal, limite): sinal·v ≤ limite
  const out = names.map(() => []);
  for (let t = 0; t < pos.count; t += 3) {
    let poly = [vert(t), vert(t + 1), vert(t + 2)];
    for (const [axis, sign, lim] of planes) {
      const next = [];
      const val = (v) => sign * v[P][axis] - lim;
      for (let i = 0; i < poly.length; i++) {
        const a = poly[i], b = poly[(i + 1) % poly.length];
        const va = val(a), vb = val(b);
        if (va <= 0) next.push(a);
        if ((va < 0 && vb > 0) || (va > 0 && vb < 0)) {
          const k = va / (va - vb);
          next.push(a.map((arr, j) => arr.map((x, c) => x + (b[j][c] - x) * k)));
        }
      }
      poly = next;
      if (poly.length < 3) break;
    }
    for (let i = 1; i < poly.length - 1; i++) for (const v of [poly[0], poly[i], poly[i + 1]]) v.forEach((arr, j) => out[j].push(...arr));
  }
  const g = new THREE.BufferGeometry();
  names.forEach((n, j) => g.setAttribute(n, new THREE.BufferAttribute(new Float32Array(out[j]), attrs[j].itemSize)));
  return g;
}

export function createRoadKit({ THREE, scene, streetView, roadGraph, loadGltf, roads = null, opt = KIT }) {
  const group = new THREE.Group();
  group.name = 'kit-ruas';
  scene.add(group);
  let pieces = null; // code → { geometry, material, size }
  let meshes = {};
  /** As fitas das ruas, uma malha por reta (2 e 4 faixas). */
  const ribbons = {};
  let lastGraph = null;
  const stats = { loaded: false, missing: false, layouts: 0, placed: {}, ms: 0 };

  const url = new URL(opt.url, import.meta.url).href;
  loadGltf(url)
    .then((gltf) => {
      pieces = {};
      gltf.scene.updateMatrixWorld(true);
      for (const node of gltf.scene.children) {
        let mesh = null;
        node.traverse((o) => { if (o.isMesh && !mesh) mesh = o; });
        if (!mesh) continue;
        const box = new THREE.Box3().setFromObject(mesh);
        pieces[node.name] = { geometry: mesh.geometry, material: mesh.material, size: { w: box.max.x - box.min.x, l: box.max.z - box.min.z } };
      }
      // As peças de cruzamento sem a calçada dos cantos (a do street view contorna o asfalto delas).
      for (const code of ['cruz2', 'cruz4']) {
        if (!pieces[code]) continue;
        const { geometry, arm, size } = asphaltOnly(THREE, pieces[code].geometry, opt.asphaltY, opt.armKeep);
        pieces[code].geometry = geometry;
        pieces[code].size = { ...size, arm };
        stats[`braco-${code}`] = arm && +(arm.ax * 2).toFixed(2);
      }
      for (const [code, p] of Object.entries(pieces)) {
        p.material.polygonOffset = true;
        p.material.polygonOffsetFactor = -1;
        const m = new THREE.InstancedMesh(p.geometry, p.material, opt.max);
        m.count = 0;
        m.receiveShadow = true;
        m.frustumCulled = false;
        // A calçada do T vai por cima do asfalto da peça de cruzamento.
        if (code === 'calcada') m.renderOrder = 2;
        group.add(m);
        meshes[code] = m;
      }
      if (roads && pieces.asfalto) dressRoads(pieces.asfalto);
      // As fitas das ruas: a textura de cada reta, recortada do atlas, repetida ao longo da rua.
      for (const code of ['reta2', 'reta4']) {
        if (!pieces[code]) continue;
        const map = cropPiece(pieces[code]);
        const mat = new THREE.MeshStandardMaterial({ map, roughness: 0.85, metalness: 0, polygonOffset: true, polygonOffsetFactor: -1 });
        const mesh = new THREE.Mesh(new THREE.BufferGeometry(), mat);
        mesh.receiveShadow = true;
        mesh.frustumCulled = false;
        group.add(mesh);
        ribbons[code] = mesh;
      }
      stats.loaded = true;
      lastGraph = null;
    })
    .catch(() => {
      // Sem o kit em .local/: ficam as ruas de hoje.
      stats.missing = true;
    });

  /**
   * O asfalto do OSM com a textura do asfalto liso do kit: recorta do atlas o pedaço que a peça usa e repete
   * pelo mundo (UV = x e z do mundo ÷ o tamanho da peça). As cores por vértice saem (a textura manda).
   */
  function dressRoads(asfalto) {
    if (roads.userData.cc0) return;
    const uv = asfalto.geometry.attributes.uv;
    const img = asfalto.material.map?.image;
    if (!uv || !img) return;
    let u0 = 1, v0 = 1, u1 = 0, v1 = 0;
    for (let i = 0; i < uv.count; i++) {
      u0 = Math.min(u0, uv.getX(i)); u1 = Math.max(u1, uv.getX(i));
      v0 = Math.min(v0, uv.getY(i)); v1 = Math.max(v1, uv.getY(i));
    }
    const W = img.width, H = img.height;
    // Um pouco para dentro, para não pegar a borda das peças vizinhas no atlas.
    const pad = 0.08;
    const sx = (u0 + (u1 - u0) * pad) * W, sy = (v0 + (v1 - v0) * pad) * H;
    const sw = (u1 - u0) * (1 - 2 * pad) * W, sh = (v1 - v0) * (1 - 2 * pad) * H;
    const c = document.createElement('canvas');
    c.width = c.height = 512;
    c.getContext('2d').drawImage(img, sx, sy, sw, sh, 0, 0, 512, 512);
    const tex = new THREE.CanvasTexture(c);
    tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
    tex.colorSpace = THREE.SRGBColorSpace;
    tex.anisotropy = 8;
    // UV pelo mundo: a malha das ruas vem quantizada (meshopt), então passa pela matriz dela.
    roads.updateMatrixWorld(true);
    const p = roads.geometry.attributes.position, v = new THREE.Vector3();
    const out = new Float32Array(p.count * 2);
    const tile = asfalto.size.w;
    for (let i = 0; i < p.count; i++) {
      v.fromBufferAttribute(p, i).applyMatrix4(roads.matrixWorld);
      out[i * 2] = v.x / tile;
      out[i * 2 + 1] = v.z / tile;
    }
    roads.geometry.setAttribute('uv', new THREE.BufferAttribute(out, 2));
    roads.material.map = tex;
    roads.material.vertexColors = false;
    roads.material.color.set(0xffffff);
    roads.material.needsUpdate = true;
    stats.dressed = p.count;
  }

  /**
   * A textura de uma peça, recortada do atlas como ela aparece na peça: u ao longo de x (a largura) e v ao
   * longo de z (o sentido da rua), seja qual for a posição dela no atlas (a transformação afim sai de três
   * cantos). Repete em v, para a fita seguir a rua.
   */
  function cropPiece(piece) {
    const g = piece.geometry, p = g.attributes.position, uv = g.attributes.uv, img = piece.material.map.image;
    let x0 = Infinity, x1 = -Infinity, z0 = Infinity, z1 = -Infinity;
    for (let i = 0; i < p.count; i++) {
      x0 = Math.min(x0, p.getX(i)); x1 = Math.max(x1, p.getX(i));
      z0 = Math.min(z0, p.getZ(i)); z1 = Math.max(z1, p.getZ(i));
    }
    const corner = (x, z) => {
      let best = 0, bd = Infinity;
      for (let i = 0; i < p.count; i++) {
        const d = Math.hypot(p.getX(i) - x, p.getZ(i) - z);
        if (d < bd) { bd = d; best = i; }
      }
      return [uv.getX(best) * img.width, uv.getY(best) * img.height];
    };
    const P00 = corner(x0, z0), P10 = corner(x1, z0), P01 = corner(x0, z1);
    const W = 256, H = 256;
    // Canvas → imagem: P00 + cx/W·(P10 − P00) + cy/H·(P01 − P00). O canvas precisa do inverso.
    const ax = (P10[0] - P00[0]) / W, ay = (P10[1] - P00[1]) / W, bx = (P01[0] - P00[0]) / H, by = (P01[1] - P00[1]) / H;
    const det = ax * by - bx * ay;
    const i11 = by / det, i12 = -bx / det, i21 = -ay / det, i22 = ax / det;
    const c = document.createElement('canvas');
    c.width = W;
    c.height = H;
    const ctx = c.getContext('2d');
    ctx.setTransform(i11, i21, i12, i22, -(i11 * P00[0] + i12 * P00[1]), -(i21 * P00[0] + i22 * P00[1]));
    ctx.drawImage(img, 0, 0);
    const tex = new THREE.CanvasTexture(c);
    tex.wrapS = THREE.ClampToEdgeWrapping;
    tex.wrapT = THREE.RepeatWrapping;
    tex.colorSpace = THREE.SRGBColorSpace;
    tex.anisotropy = 8;
    return tex;
  }

  /** Junta as fitas de uma reta numa malha só. */
  function buildRibbons(code, streets, y) {
    const mesh = ribbons[code];
    if (!mesh) return 0;
    const repeat = pieces[code].size.l;
    const pos = [], uvs = [], idx = [];
    for (const st of streets) {
      if (st.code !== code) continue;
      const r = ribbon(st.points, st.width, repeat, y);
      const base = pos.length / 3;
      pos.push(...r.pos);
      uvs.push(...r.uv);
      for (const k of r.idx) idx.push(base + k);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
    g.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
    g.setIndex(idx);
    g.computeVertexNormals();
    mesh.geometry.dispose();
    mesh.geometry = g;
    return idx.length / 3;
  }

  const m4 = new THREE.Matrix4(), q = new THREE.Quaternion(), pos = new THREE.Vector3(), scl = new THREE.Vector3(), up = new THREE.Vector3(0, 1, 0);

  function place(graph) {
    const t0 = performance.now();
    const list = layout(graph, (code) => pieces[code].size, opt);
    const y = streetView.groundY() + opt.lift;
    const counts = {};
    for (const it of list) {
      const m = meshes[it.code];
      if (!m) continue;
      const k = counts[it.code] ?? 0;
      if (k >= opt.max) continue;
      // A calçada do T fica 1 cm acima da peça de cruzamento.
      const lift = it.code === 'calcada' ? 0.17 : it.code === 'asfalto' ? -0.01 : 0;
      q.setFromAxisAngle(up, it.yaw);
      m4.compose(pos.set(it.x, y + lift, it.z), q, scl.set(it.sx, 1, it.sz));
      m.setMatrixAt(k, m4);
      counts[it.code] = k + 1;
    }
    for (const [code, m] of Object.entries(meshes)) {
      m.count = counts[code] ?? 0;
      m.instanceMatrix.needsUpdate = true;
    }
    // As fitas das ruas, por cima do asfalto do OSM e por baixo das peças de cruzamento.
    for (const code of ['reta2', 'reta4']) counts[`fita-${code}`] = buildRibbons(code, list.streets, y - 0.005);
    stats.placed = counts;
    stats.layouts++;
    stats.ms = Math.round(performance.now() - t0);
    // A calçada e a guia do street view contornam o asfalto das peças.
    roadGraph.setJunctions?.(list.junctions);
    stats.junctions = list.junctions.length;
    // Faixas de hoje dentro de uma peça de cruzamento (até a borda dela, mais 2 m) não são desenhadas.
    const covered = list.filter((p) => p.code === 'cruz2' || p.code === 'cruz4').map((p) => ({ x: p.x, z: p.z, r: Math.max(pieces[p.code].size.w * p.sx, pieces[p.code].size.l * p.sz) / 2 + 2 }));
    stats.crosswalksDrawn = streetView.skipCrosswalks?.((f) => covered.some((c) => Math.hypot(f.x - c.x, f.z - c.z) < c.r));
  }

  return {
    update() {
      const on = streetView.active() && stats.loaded;
      group.visible = on;
      if (!on) return;
      const g = roadGraph.graph();
      if (g && g !== lastGraph) {
        lastGraph = g;
        place(g);
      }
    },
    debug: () => ({ ...stats, placed: { ...stats.placed } }),
  };
}
