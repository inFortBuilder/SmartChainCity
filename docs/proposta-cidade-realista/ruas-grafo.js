// Grafo das ruas em volta do avatar, para o kit de ruas (docs/desenvolvimento/street-view.md, "Kit de ruas").
//
// O OSM de Pittsburg só traz o polígono das ruas. Para encaixar as peças do kit, é preciso a linha do meio de
// cada rua, a largura dela e os cruzamentos. Em volta do avatar:
// 1. Grade de 1 m, alinhada ao mundo, num quadrado de 240 m: cada célula é rua ou não (`isRoad`).
// 2. Distância de cada célula de rua até a borda (transformada de distância, chamfer 1/√2): a meia largura.
// 3. Esqueleto (afinamento de Zhang-Suen): a rua vira uma linha de uma célula, no meio dela.
// 4. Nós: células do esqueleto com 3 ou mais vizinhos (cruzamento, juntadas num nó só) ou com 1 (fim da rua).
//    Trechos: o caminho do esqueleto entre dois nós, simplificado (Douglas-Peucker a 1 m), com a largura
//    mediana dele.
// 5. Limpeza: espinho (trecho que sai de um nó e acaba solto, mais curto que a largura da rua) sai; dois
//    cruzamentos ligados por um trecho mais curto que a rua mais larga deles viram um só (o afinamento parte o
//    cruzamento em ângulo agudo em dois T); e os nós que ficam com 2 trechos se juntam.
//
// 6. Retas e cruzamentos: o esqueleto ondula onde a rua entra num cruzamento (o afinamento puxa a linha para o
//    miolo). Então, em cada cruzamento, o nó vai para onde os eixos das ruas se cruzam (a reta entre os pontos a
//    15 m de cada braço oposto), os pontos a menos de 0,8 largura do nó saem e o trecho é simplificado de novo
//    com a tolerância de 30% da largura: a rua reta fica reta, e o rumo de cada braço é medido a 12 m do nó.
// 7. Curvas: cada dobra de um trecho vira um arco (concordância), no lugar do canto vivo que o Douglas-Peucker
//    deixa. O raio é o maior possível com o arco usando até 45% de cada lado da dobra e passando a no máximo
//    35% da largura da rua (ou 0,5 m) do canto: a curva fica longa e suave e não sai do asfalto. A fita do kit,
//    os carros e a guia da calçada seguem essas curvas (`shape`, abaixo).
//
// Cada nó diz o tipo: "cruz" (4 braços), "T" (3), "fim" (1), "borda" (1, na borda da grade: a rua segue)
// ou "outro" (5 ou mais), e os rumos dos braços.
// A grade é alinhada ao mundo: o mesmo trecho dá o mesmo grafo, vindo de qualquer lado.
//
// PREMISSAS: grade de 1 m num quadrado de 240 m; Douglas-Peucker a 1 m; espinho mais curto que 1,5 vez a
// largura sai; cruzamentos a menos de 1,2 vez a rua mais larga viram um, ou a menos de 2 vezes se os 4 braços
// juntos formam duas ruas retas (braços opostos a menos de 25°: o X em ângulo agudo).

/** Raio da guia nas esquinas dos cruzamentos (m) e o máximo que a curva avança por cada rua (m). */
export const CURB_RADIUS = 4;
export const CURB_REACH = 10;

/**
 * As esquinas de um cruzamento em (x, z) com os braços `arms` ({h: rumo, half: meia largura da rua}). Entre dois
 * braços vizinhos, as guias (a meia largura de cada rua) se encontram num canto `c`; o canto vira um arco de raio
 * `R` (até `radius`), tangente às duas guias em `t1` e `t2`, com centro `o`. O pedaço entre o canto e o arco passa
 * a ser rua. Braços quase em linha reta (160° ou mais) ou quase juntos (menos de 20°) não têm esquina. Usada pelo
 * street view (roadShape) e pela malha das ruas do mapa (tools/scc-builder/bin/city-streets-lots.js).
 */
export function curbFillets(x, z, arms, { radius = CURB_RADIUS, reach = CURB_REACH, step = 0.2 } = {}) {
  const sorted = [...arms].sort((a, b) => a.h - b.h);
  const out = [];
  for (let i = 0; i < sorted.length && sorted.length > 1; i++) {
    const A = sorted[i], B = sorted[(i + 1) % sorted.length];
    let alpha = B.h - A.h;
    if (i === sorted.length - 1) alpha += Math.PI * 2;
    if (alpha < (20 * Math.PI) / 180 || alpha > (160 * Math.PI) / 180) continue;
    const u1 = { x: Math.sin(A.h), z: Math.cos(A.h) }, u2 = { x: Math.sin(B.h), z: Math.cos(B.h) };
    // A guia de A do lado de B (rumo + 90°) e a de B do lado de A (rumo - 90°).
    const p1 = { x: x + Math.cos(A.h) * A.half, z: z - Math.sin(A.h) * A.half };
    const p2 = { x: x - Math.cos(B.h) * B.half, z: z + Math.sin(B.h) * B.half };
    const den = u1.x * u2.z - u1.z * u2.x;
    if (Math.abs(den) < 1e-6) continue;
    const k = ((p2.x - p1.x) * u2.z - (p2.z - p1.z) * u2.x) / den;
    const c = { x: p1.x + u1.x * k, z: p1.z + u1.z * k };
    let R = radius, d = R / Math.tan(alpha / 2);
    if (d > reach) { d = reach; R = d * Math.tan(alpha / 2); }
    const t1 = { x: c.x + u1.x * d, z: c.z + u1.z * d }, t2 = { x: c.x + u2.x * d, z: c.z + u2.z * d };
    const bl = Math.hypot(u1.x + u2.x, u1.z + u2.z), ob = R / Math.sin(alpha / 2);
    const o = { x: c.x + ((u1.x + u2.x) / bl) * ob, z: c.z + ((u1.z + u2.z) / bl) * ob };
    const a1 = Math.atan2(t1.z - o.z, t1.x - o.x);
    let da = Math.atan2(t2.z - o.z, t2.x - o.x) - a1;
    da = Math.atan2(Math.sin(da), Math.cos(da));
    const steps = Math.max(4, Math.ceil(Math.abs(da) / step));
    const arc = [];
    for (let s = 0; s <= steps; s++) arc.push({ x: o.x + Math.cos(a1 + (da * s) / steps) * R, z: o.z + Math.sin(a1 + (da * s) / steps) * R });
    out.push({ c, o, R, t1, t2, arc });
  }
  return out;
}

/** O ponto (x, z) cai no pedaço de uma esquina que vira rua (entre o canto e o arco)? */
export function inFillet(f, x, z) {
  const quad = [f.c, f.t1, f.o, f.t2];
  let sign = 0;
  for (let i = 0; i < 4; i++) {
    const a = quad[i], b = quad[(i + 1) % 4];
    const cr = (b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x);
    if (Math.abs(cr) < 1e-9) continue;
    if (sign && Math.sign(cr) !== sign) return false;
    sign = Math.sign(cr);
  }
  return Math.hypot(x - f.o.x, z - f.o.z) > f.R;
}

export const GRAPH = { cell: 1, size: 240, simplify: 1, spur: 1.5, joinJunctions: 1.2, joinCross: 2, straight: (25 * Math.PI) / 180, smooth: true, axisFar: 15, clearNode: 0.8, simplifyWidth: 0.3, armAt: 12 };

/** Ponto a `d` metros do começo da linha ({x, z}). */
function along(pts, d) {
  let run = 0;
  for (let i = 1; i < pts.length; i++) {
    const seg = Math.hypot(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z);
    if (run + seg >= d) {
      const k = seg ? (d - run) / seg : 0;
      return { x: pts[i - 1].x + (pts[i].x - pts[i - 1].x) * k, z: pts[i - 1].z + (pts[i].z - pts[i - 1].z) * k };
    }
    run += seg;
  }
  return { ...pts[pts.length - 1] };
}
const polyLength = (pts) => pts.reduce((s, p, i) => (i ? s + Math.hypot(p.x - pts[i - 1].x, p.z - pts[i - 1].z) : 0), 0);

/**
 * Endireita os cruzamentos: o nó vai para o cruzamento dos eixos das ruas que passam por ele (cada eixo: a reta
 * entre os pontos a `axisFar` m de dois braços opostos, a até 25° de 180°), se ficar a menos de meia largura
 * de onde estava; os pontos dos trechos a menos de `clearNode` × largura do nó saem. Muda `nodes` e `edges`.
 */
export function straightenJunctions(nodes, edges, opt = GRAPH) {
  const byId = new Map(nodes.map((n) => [n.id, n]));
  for (const nd of nodes) {
    const mine = edges.filter((e) => e.a === nd.id || e.b === nd.id);
    if (mine.length < 3) continue;
    const arms = mine.map((e) => {
      const pts = e.a === nd.id ? e.points : e.points.slice().reverse();
      const far = along(pts, Math.min(opt.axisFar, polyLength(pts) * 0.6));
      return { e, far, h: Math.atan2(far.x - nd.x, far.z - nd.z) };
    });
    // Eixos: pares de braços opostos.
    const used = new Set();
    const axes = [];
    for (let i = 0; i < arms.length; i++) {
      if (used.has(i)) continue;
      let best = -1, bestOff = opt.straight;
      for (let j = i + 1; j < arms.length; j++) {
        if (used.has(j)) continue;
        const off = Math.abs(Math.atan2(Math.sin(arms[i].h - arms[j].h - Math.PI), Math.cos(arms[i].h - arms[j].h - Math.PI)));
        if (off < bestOff) { bestOff = off; best = j; }
      }
      if (best < 0) continue;
      used.add(i); used.add(best);
      axes.push([arms[i].far, arms[best].far]);
    }
    // T: o braço sem par vira um eixo também (do ponto dele, perpendicular ao eixo que passa).
    if (axes.length === 1) {
      const k = arms.findIndex((_, i) => !used.has(i));
      if (k >= 0) {
        const [p, q] = axes[0];
        const dx = q.x - p.x, dz = q.z - p.z;
        axes.push([arms[k].far, { x: arms[k].far.x - dz, z: arms[k].far.z + dx }]);
      }
    }
    if (axes.length < 2) continue;
    const [[a1, a2], [b1, b2]] = axes;
    const d1x = a2.x - a1.x, d1z = a2.z - a1.z, d2x = b2.x - b1.x, d2z = b2.z - b1.z;
    const den = d1x * d2z - d1z * d2x;
    if (Math.abs(den) < 1e-6 * Math.hypot(d1x, d1z) * Math.hypot(d2x, d2z) * 1e3) continue;
    const s = ((b1.x - a1.x) * d2z - (b1.z - a1.z) * d2x) / den;
    const cx = a1.x + d1x * s, cz = a1.z + d1z * s;
    const w = Math.max(...mine.map((e) => e.width));
    if (Math.hypot(cx - nd.x, cz - nd.z) > w / 2) continue;
    nd.x = cx;
    nd.z = cz;
  }
  // Pontas dos trechos no nó (movido) e sem os pontos colados nele.
  for (const e of edges) {
    for (const end of ['a', 'b']) {
      const nd = byId.get(e[end]);
      if (!nd) continue;
      const deg = edges.filter((o) => o.a === nd.id || o.b === nd.id).length;
      const r = deg >= 3 ? opt.clearNode * Math.max(...edges.filter((o) => o.a === nd.id || o.b === nd.id).map((o) => o.width)) : 0;
      const pts = end === 'a' ? e.points : e.points.slice().reverse();
      let k = 1;
      while (k < pts.length - 1 && Math.hypot(pts[k].x - nd.x, pts[k].z - nd.z) < r) k++;
      const fixed = [{ x: nd.x, z: nd.z }, ...pts.slice(k)];
      e.points = end === 'a' ? fixed : fixed.reverse();
    }
  }
}

/** As curvas: desvio máximo do canto (fração da largura), parte de cada lado da dobra, passo do arco (m). */
export const CURVES = { maxDev: 0.35, minDev: 0.5, legShare: 0.45, step: 1.5, minTurn: 0.02 };

/**
 * Troca cada dobra da linha por um arco tangente aos dois lados (as pontas ficam). O raio é o maior que cabe:
 * o arco usa até `legShare` de cada lado e passa a no máximo `maxDev` × largura (ou `minDev`) do canto.
 */
export function smoothLine(pts, width, o = CURVES) {
  if (pts.length < 3) return pts.slice();
  const out = [pts[0]];
  for (let i = 1; i < pts.length - 1; i++) {
    const p0 = pts[i - 1], p1 = pts[i], p2 = pts[i + 1];
    const ax = p0.x - p1.x, az = p0.z - p1.z, bx = p2.x - p1.x, bz = p2.z - p1.z;
    const la = Math.hypot(ax, az), lb = Math.hypot(bx, bz);
    if (la < 1e-6 || lb < 1e-6) continue;
    // Ângulo entre os dois lados, no canto (π = reta).
    const inner = Math.acos(Math.max(-1, Math.min(1, (ax * bx + az * bz) / (la * lb))));
    if (Math.PI - inner < o.minTurn) { out.push(p1); continue; }
    const half = inner / 2;
    const dev = Math.max(o.minDev, o.maxDev * width);
    const R = Math.min(dev / (1 / Math.sin(half) - 1), o.legShare * Math.min(la, lb) * Math.tan(half));
    const d = R / Math.tan(half);
    const ua = { x: ax / la, z: az / la }, ub = { x: bx / lb, z: bz / lb };
    const t1 = { x: p1.x + ua.x * d, z: p1.z + ua.z * d }, t2 = { x: p1.x + ub.x * d, z: p1.z + ub.z * d };
    const bl = Math.hypot(ua.x + ub.x, ua.z + ub.z);
    const cd = R / Math.sin(half);
    const c = { x: p1.x + ((ua.x + ub.x) / bl) * cd, z: p1.z + ((ua.z + ub.z) / bl) * cd };
    const a1 = Math.atan2(t1.z - c.z, t1.x - c.x);
    let da = Math.atan2(t2.z - c.z, t2.x - c.x) - a1;
    da = Math.atan2(Math.sin(da), Math.cos(da));
    const n = Math.max(2, Math.ceil((Math.abs(da) * R) / o.step));
    for (let k = 0; k <= n; k++) {
      const a = a1 + (da * k) / n;
      out.push({ x: c.x + R * Math.cos(a), z: c.z + R * Math.sin(a) });
    }
  }
  out.push(pts[pts.length - 1]);
  return out;
}

/**
 * A forma das ruas pelo grafo (com as curvas): rua é o que fica a meia largura da linha do meio de um trecho.
 * Perto de um cruzamento (ou fim de rua) e fora do quadrado do grafo (com 10 m de folga), vale o asfalto do OSM
 * (`raw`). Índice dos trechos em baldes de 10 m. `junctions` (kit-ruas.js): no quadrado de uma peça de
 * cruzamento, rua é o asfalto dela (a cruz: o centro e os braços que existem); o braço que falta num T fica
 * calçada.
 */
export function roadShape(graph, raw, { bucket = 10, margin = 10, junctions = [], roundabouts = [] } = {}) {
  const kitNodes = new Set(junctions.map((j) => j.node));
  // Rotatórias perto deste grafo (rotatorias.js): o anel é rua, a ilha não.
  const { n: gn, x0: gx0, z0: gz0, cell: gcell } = graph.raster;
  const rings = roundabouts.filter((rb) => rb.x > gx0 - rb.R && rb.z > gz0 - rb.R && rb.x < gx0 + gn * gcell + rb.R && rb.z < gz0 + gn * gcell + rb.R);
  const inRing = (x, z) => {
    for (const rb of rings) {
      const d = Math.hypot(x - rb.x, z - rb.z);
      if (d <= rb.R) return d > rb.r;
    }
    return null;
  };
  // As esquinas de cada peça, pelas guias das próprias ruas (rumo e largura de cada braço do nó).
  const nodeById = new Map(graph.nodes.map((nd) => [nd.id, nd]));
  const fillets = new Map(junctions.map((j) => {
    const nd = nodeById.get(j.node);
    return [j, nd ? curbFillets(nd.x, nd.z, nd.edges.map((id, i) => ({ h: nd.arms[i], half: graph.edges[id].width / 2 }))) : []];
  }));
  /**
   * Dentro do quadrado de uma peça: true na esquina arredondada; 'arm' no resto (vale a própria rua, pela linha do
   * meio, para a guia seguir reta mesmo quando a rua chega torta à peça); fora de todas: null.
   */
  const inJunction = (x, z) => {
    for (const j of junctions) {
      const dx = x - j.x, dz = z - j.z, c = Math.cos(j.yaw), s = Math.sin(j.yaw);
      const lx = dx * c - dz * s, lz = dx * s + dz * c;
      if (Math.abs(lx) > j.hx || Math.abs(lz) > j.hz) continue;
      return fillets.get(j).some((f) => inFillet(f, x, z)) || 'arm';
    }
    return null;
  };
  const { n, x0, z0, cell } = graph.raster;
  const minX = x0 + margin, minZ = z0 + margin, maxX = x0 + n * cell - margin, maxZ = z0 + n * cell - margin;
  const cols = Math.ceil((maxX - minX) / bucket) + 1;
  const buckets = new Map();
  const add = (k, item) => (buckets.get(k) ?? buckets.set(k, []).get(k)).push(item);
  const span = (ax, az, bx, bz, r, item) => {
    const c0 = Math.floor((Math.min(ax, bx) - r - minX) / bucket), c1 = Math.floor((Math.max(ax, bx) + r - minX) / bucket);
    const r0 = Math.floor((Math.min(az, bz) - r - minZ) / bucket), r1 = Math.floor((Math.max(az, bz) + r - minZ) / bucket);
    for (let rr = r0; rr <= r1; rr++) for (let cc = c0; cc <= c1; cc++) add(rr * cols + cc, item);
  };
  for (const e of graph.edges) {
    for (let i = 1; i < e.points.length; i++) {
      const a = e.points[i - 1], b = e.points[i];
      span(a.x, a.z, b.x, b.z, e.width / 2, { seg: true, a, b, h: e.width / 2 });
    }
  }
  for (const nd of graph.nodes) {
    if (nd.kind === 'borda' || kitNodes.has(nd.id) || nd.rotatoria) continue;
    const w = Math.max(...nd.edges.map((id) => graph.edges[id].width));
    const r = nd.kind === 'fim' ? w * 0.6 + 1 : w * 0.75 + 1.5;
    span(nd.x, nd.z, nd.x, nd.z, r, { seg: false, x: nd.x, z: nd.z, r });
  }
  const segDist = (px, pz, a, b) => {
    const dx = b.x - a.x, dz = b.z - a.z, l2 = dx * dx + dz * dz;
    const t = l2 ? Math.max(0, Math.min(1, ((px - a.x) * dx + (pz - a.z) * dz) / l2)) : 0;
    return Math.hypot(px - (a.x + dx * t), pz - (a.z + dz * t));
  };
  return (x, z) => {
    const ring = rings.length ? inRing(x, z) : null;
    if (ring !== null) return ring;
    const kit = junctions.length ? inJunction(x, z) : null;
    if (kit === true) return true;
    if (!kit && (x < minX || z < minZ || x > maxX || z > maxZ)) return raw(x, z);
    const list = buckets.get(Math.floor((z - minZ) / bucket) * cols + Math.floor((x - minX) / bucket));
    if (!list) return kit ? false : raw(x, z);
    let road = false;
    for (const it of list) {
      if (!it.seg) {
        if (kit) continue;
        if (Math.hypot(x - it.x, z - it.z) <= it.r) return raw(x, z);
      } else if (!road && segDist(x, z, it.a, it.b) <= it.h) road = true;
    }
    return road;
  };
}

/** Grade de rua (1) ou não (0), alinhada a múltiplos da célula, centrada em (cx, cz). */
export function roadRaster(isRoad, cx, cz, opt = GRAPH) {
  const n = Math.round(opt.size / opt.cell);
  const x0 = Math.floor((cx - opt.size / 2) / opt.cell) * opt.cell;
  const z0 = Math.floor((cz - opt.size / 2) / opt.cell) * opt.cell;
  const m = new Uint8Array(n * n);
  for (let r = 0; r < n; r++) for (let c = 0; c < n; c++) m[r * n + c] = isRoad(x0 + (c + 0.5) * opt.cell, z0 + (r + 0.5) * opt.cell) ? 1 : 0;
  return { n, x0, z0, cell: opt.cell, m };
}

/** Distância (em células) de cada célula de rua até a primeira que não é rua (chamfer 1/√2, duas passadas). */
export function distanceToEdge({ n, m }) {
  const d = new Float32Array(n * n);
  for (let k = 0; k < n * n; k++) d[k] = m[k] ? Infinity : 0;
  const D = Math.SQRT2;
  for (let r = 0; r < n; r++) {
    for (let c = 0; c < n; c++) {
      const k = r * n + c;
      if (!m[k]) continue;
      let v = d[k];
      v = Math.min(v, c > 0 ? d[k - 1] + 1 : 1, r > 0 ? d[k - n] + 1 : 1);
      if (r > 0) v = Math.min(v, c > 0 ? d[k - n - 1] + D : D, c < n - 1 ? d[k - n + 1] + D : D);
      d[k] = v;
    }
  }
  for (let r = n - 1; r >= 0; r--) {
    for (let c = n - 1; c >= 0; c--) {
      const k = r * n + c;
      if (!m[k]) continue;
      let v = d[k];
      v = Math.min(v, c < n - 1 ? d[k + 1] + 1 : 1, r < n - 1 ? d[k + n] + 1 : 1);
      if (r < n - 1) v = Math.min(v, c < n - 1 ? d[k + n + 1] + D : D, c > 0 ? d[k + n - 1] + D : D);
      d[k] = v;
    }
  }
  return d;
}

// Vizinhos de Zhang-Suen, no sentido horário a partir de cima: P2..P9.
const RING = [[-1, 0], [-1, 1], [0, 1], [1, 1], [1, 0], [1, -1], [0, -1], [-1, -1]];

/**
 * Esqueleto de uma célula de largura (Zhang-Suen). Devolve a máscara nova. Sem alocar nada por célula: os 8
 * vizinhos saem de deslocamentos fixos, e cada passada só revisita as células que ainda são rua (a lista
 * encolhe a cada passada). Na cidade, de cerca de 60 ms para poucos ms.
 */
export function thin({ n, m }) {
  const s = Uint8Array.from(m);
  // A borda da grade não entra (o afinamento olha os 8 vizinhos).
  for (let i = 0; i < n; i++) s[i] = s[(n - 1) * n + i] = s[i * n] = s[i * n + n - 1] = 0;
  // P2..P9 no sentido horário a partir de cima, como deslocamentos no vetor.
  const o = RING.map(([dr, dc]) => dr * n + dc);
  let live = [];
  for (let k = 0; k < n * n; k++) if (s[k]) live.push(k);
  const del = [];
  for (let changed = true; changed; ) {
    changed = false;
    for (let step = 0; step < 2; step++) {
      del.length = 0;
      for (let i = 0; i < live.length; i++) {
        const k = live[i];
        if (!s[k]) continue;
        const p2 = s[k + o[0]], p3 = s[k + o[1]], p4 = s[k + o[2]], p5 = s[k + o[3]];
        const p6 = s[k + o[4]], p7 = s[k + o[5]], p8 = s[k + o[6]], p9 = s[k + o[7]];
        const b = p2 + p3 + p4 + p5 + p6 + p7 + p8 + p9;
        if (b < 2 || b > 6) continue;
        const a = (!p2 && p3) + (!p3 && p4) + (!p4 && p5) + (!p5 && p6) + (!p6 && p7) + (!p7 && p8) + (!p8 && p9) + (!p9 && p2);
        if (a !== 1) continue;
        // P2·P4·P6 e P4·P6·P8 (1º passo); P2·P4·P8 e P2·P6·P8 (2º).
        if (step === 0 ? (p2 && p4 && p6) || (p4 && p6 && p8) : (p2 && p4 && p8) || (p2 && p6 && p8)) continue;
        del.push(k);
      }
      for (let i = 0; i < del.length; i++) s[del[i]] = 0;
      if (del.length) changed = true;
    }
    if (changed) live = live.filter((k) => s[k]);
  }
  return s;
}

/** Douglas-Peucker em pontos {x, z}. */
export function simplify(pts, eps) {
  if (pts.length < 3) return pts.slice();
  const [a, b] = [pts[0], pts[pts.length - 1]];
  const dx = b.x - a.x, dz = b.z - a.z, len = Math.hypot(dx, dz) || 1;
  let worst = 0, at = 0;
  for (let i = 1; i < pts.length - 1; i++) {
    const d = Math.abs((pts[i].x - a.x) * dz - (pts[i].z - a.z) * dx) / len;
    if (d > worst) { worst = d; at = i; }
  }
  if (worst <= eps) return [a, b];
  return [...simplify(pts.slice(0, at + 1), eps).slice(0, -1), ...simplify(pts.slice(at), eps)];
}

const median = (v) => {
  const s = [...v].sort((a, b) => a - b);
  return s.length ? s[Math.floor(s.length / 2)] : 0;
};

/**
 * O grafo das ruas em volta de (cx, cz): {nodes, edges, raster}. Nó: {id, x, z, kind, arms (rumos em rad,
 * no sentido de `heading` do street view: 0 = +z), edges}. Trecho: {id, a, b, points [{x, z}], width, length}.
 */
export function roadGraph(isRoad, cx, cz, opt = GRAPH) {
  const raster = roadRaster(isRoad, cx, cz, opt);
  const { n, x0, z0, cell } = raster;
  const dist = distanceToEdge(raster);
  const sk = thin(raster);
  const at = (k) => ({ x: x0 + ((k % n) + 0.5) * cell, z: z0 + (((k / n) | 0) + 0.5) * cell });
  const nbrs = (k) => {
    const out = [];
    const r = (k / n) | 0, c = k % n;
    for (const [dr, dc] of RING) {
      const rr = r + dr, cc = c + dc;
      if (rr >= 0 && cc >= 0 && rr < n && cc < n && sk[rr * n + cc]) out.push(rr * n + cc);
    }
    return out;
  };
  // Nós: células com 1 vizinho ou com 3+; as de cruzamento vizinhas viram um nó só.
  const nodeOf = new Int32Array(n * n).fill(-1);
  const nodes = [];
  for (let k = 0; k < n * n; k++) {
    if (!sk[k] || nodeOf[k] !== -1) continue;
    const deg = nbrs(k).length;
    if (deg === 2) continue;
    const id = nodes.length;
    const cells = [k];
    nodeOf[k] = id;
    if (deg >= 3) {
      for (let i = 0; i < cells.length; i++) {
        for (const q of nbrs(cells[i])) if (nodeOf[q] === -1 && nbrs(q).length >= 3) { nodeOf[q] = id; cells.push(q); }
      }
    }
    const ps = cells.map(at);
    nodes.push({ id, x: ps.reduce((s, p) => s + p.x, 0) / ps.length, z: ps.reduce((s, p) => s + p.z, 0) / ps.length, cells, edges: [] });
  }
  // Trechos: de cada nó, segue o esqueleto até o próximo nó.
  const edges = [];
  const used = new Set();
  for (const node of nodes) {
    for (const start of node.cells) {
      for (const first of nbrs(start)) {
        if (nodeOf[first] === node.id) continue;
        const key = start < first ? `${start}:${first}` : `${first}:${start}`;
        if (used.has(key)) continue;
        used.add(key);
        const path = [start, first];
        let prev = start, cur = first;
        while (nodeOf[cur] === -1) {
          const next = nbrs(cur).find((q) => q !== prev && !path.includes(q));
          if (next === undefined) break;
          used.add(cur < next ? `${cur}:${next}` : `${next}:${cur}`);
          path.push(next);
          prev = cur;
          cur = next;
        }
        const end = nodeOf[cur];
        if (end === -1 || (end === node.id && path.length < 4)) continue;
        const pts = path.map(at);
        const width = 2 * median(path.map((k) => dist[k])) * cell;
        const simple = simplify(pts, opt.simplify);
        simple[0] = { x: node.x, z: node.z };
        simple[simple.length - 1] = { x: nodes[end].x, z: nodes[end].z };
        const length = simple.reduce((s, p, i) => (i ? s + Math.hypot(p.x - simple[i - 1].x, p.z - simple[i - 1].z) : 0), 0);
        const e = { id: edges.length, a: node.id, b: end, points: simple, width: +width.toFixed(1), length: +length.toFixed(1) };
        edges.push(e);
      }
    }
  }
  // Espinhos: trecho até um fim de rua mais curto que 1,5 vez a largura sai (a sobra do afinamento nas quinas).
  let alive = edges.map(() => true);
  const degree = (id) => edges.filter((e, i) => alive[i] && (e.a === id || e.b === id)).length;
  for (let again = true; again; ) {
    again = false;
    edges.forEach((e, i) => {
      if (!alive[i]) return;
      const loose = degree(e.a) === 1 ? e.a : degree(e.b) === 1 ? e.b : null;
      const other = loose === e.a ? e.b : e.a;
      if (loose !== null && degree(other) >= 3 && e.length < opt.spur * e.width) {
        alive[i] = false;
        again = true;
      }
    });
  }
  let live = edges.filter((_, i) => alive[i]);
  /** Os braços dos dois nós de `e` (sem `e`), vistos do meio dele, formam duas ruas retas? */
  const crossesStraight = (e, near) => {
    if (near.length !== 4) return false;
    const mx = (nodes[e.a].x + nodes[e.b].x) / 2, mz = (nodes[e.a].z + nodes[e.b].z) / 2;
    const arms = near.map((o) => {
      const fromA = o.a === e.a || o.a === e.b;
      const pts = fromA ? o.points : o.points.slice().reverse();
      const p = pts[Math.min(2, pts.length - 1)];
      return Math.atan2(p.x - mx, p.z - mz);
    });
    const opposite = (h1, h2) => Math.abs(Math.atan2(Math.sin(h1 - h2 - Math.PI), Math.cos(h1 - h2 - Math.PI))) < opt.straight;
    return arms.every((h, i) => arms.some((g, j) => j !== i && opposite(h, g)));
  };
  // Dois cruzamentos colados (ângulo agudo): o trecho curto entre eles some e os dois nós viram um.
  const degLive = (id) => live.filter((e) => e.a === id || e.b === id).length;
  for (let again = true; again; ) {
    again = false;
    for (const e of live) {
      if (e.a === e.b || degLive(e.a) < 3 || degLive(e.b) < 3) continue;
      const near = live.filter((o) => o !== e && [e.a, e.b].some((id) => o.a === id || o.b === id));
      const widest = Math.max(e.width, ...near.map((o) => o.width));
      if (e.length >= opt.joinCross * widest) continue;
      if (e.length >= opt.joinJunctions * widest && !crossesStraight(e, near)) continue;
      const A = nodes[e.a], B = nodes[e.b];
      A.x = (A.x + B.x) / 2;
      A.z = (A.z + B.z) / 2;
      live = live.filter((o) => o !== e).map((o) => ({ ...o, a: o.a === B.id ? A.id : o.a, b: o.b === B.id ? A.id : o.b }));
      for (const o of live) {
        if (o.a === A.id) o.points[0] = { x: A.x, z: A.z };
        if (o.b === A.id) o.points[o.points.length - 1] = { x: A.x, z: A.z };
      }
      again = true;
      break;
    }
  }
  // Nó que ficou com 2 trechos: junta os dois num só.
  const merged = [];
  const gone = new Set();
  for (const e of live) merged.push({ ...e, points: e.points.slice() });
  for (const node of nodes) {
    const mine = merged.filter((e) => !gone.has(e) && (e.a === node.id || e.b === node.id));
    if (mine.length !== 2 || mine[0] === mine[1]) continue;
    const [e1, e2] = mine;
    const p1 = e1.b === node.id ? e1.points : e1.points.slice().reverse();
    const p2 = e2.a === node.id ? e2.points : e2.points.slice().reverse();
    const from = e1.b === node.id ? e1.a : e1.b;
    const to = e2.a === node.id ? e2.b : e2.a;
    if (from === node.id || to === node.id) continue;
    const points = simplify([...p1, ...p2.slice(1)], opt.simplify);
    const len = (e1.length + e2.length);
    const comb = { id: e1.id, a: from, b: to, points, width: +(((e1.width * e1.length + e2.width * e2.length) / (len || 1))).toFixed(1), length: +len.toFixed(1) };
    gone.add(e1);
    gone.add(e2);
    merged.push(comb);
    node.merged = true;
  }
  const finalEdges = merged.filter((e) => !gone.has(e)).map((e, i) => ({ ...e, id: i }));
  // Cruzamentos no cruzamento dos eixos, e a rua reta fica reta (a ondulação do esqueleto, menor que 30% da
  // largura, sai); depois, curvas longas e suaves no lugar dos cantos vivos (as pontas, nos nós, ficam).
  if (opt.smooth) {
    straightenJunctions(nodes, finalEdges, opt);
    for (const e of finalEdges) {
      e.points = simplify(e.points, Math.max(opt.simplify, opt.simplifyWidth * e.width));
      e.points = smoothLine(e.points, e.width);
    }
  }
  const keep = nodes.filter((nd) => !nd.merged && finalEdges.some((e) => e.a === nd.id || e.b === nd.id));
  for (const nd of keep) {
    nd.edges = finalEdges.filter((e) => e.a === nd.id || e.b === nd.id).map((e) => e.id);
    // Rumo de cada braço: do nó para o ponto do trecho a `armAt` m (o 2º ponto ficava na ondulação do esqueleto).
    nd.arms = nd.edges.map((id) => {
      const e = finalEdges[id];
      const pts = e.a === nd.id ? e.points : e.points.slice().reverse();
      const p = opt.smooth ? along(pts, Math.min(opt.armAt, polyLength(pts) * 0.5)) : pts[Math.min(1, pts.length - 1)];
      return Math.atan2(p.x - nd.x, p.z - nd.z);
    });
    const deg = nd.edges.length;
    // Na borda da grade, o trecho só foi cortado: a rua segue.
    // O afinamento come a ponta cortada: a borda vale até meia largura da rua (mais 3 células) para dentro.
    const w = finalEdges[nd.edges[0]]?.width ?? 0;
    const border = Math.min(nd.x - x0, nd.z - z0, x0 + n * cell - nd.x, z0 + n * cell - nd.z) < w / 2 + 3 * cell;
    nd.kind = deg === 1 ? (border ? 'borda' : 'fim') : deg === 3 ? 'T' : deg === 4 ? 'cruz' : 'outro';
    delete nd.cells;
  }
  return { nodes: keep, edges: finalEdges, raster: { n, x0, z0, cell } };
}

const KIND_COLOR = { cruz: 0x22c55e, T: 0xf59e0b, fim: 0xef4444, borda: 0x64748b, outro: 0xa855f7 };

/**
 * O grafo em volta do avatar, refeito quando ele se afasta `rebuildAt` m do centro do último. Com `show`,
 * desenha o grafo na rua (linha do meio em azul, cruzamento verde, T laranja, fim vermelho), para conferir.
 */
export function createRoadGraph({ THREE, scene, streetView, show = false, rebuildAt = 60, opt = GRAPH }) {
  const group = new THREE.Group();
  group.name = 'grafo-ruas';
  scene.add(group);
  let graph = null;
  let center = null;
  let shape = null; // { id, fn }: a forma das ruas deste grafo (roadShape)
  let shapeIds = 0;
  let rawFn = null;
  let rounds = []; // rotatórias da cidade (rotatorias.js)
  const stats = { builds: 0, ms: 0 };

  function draw() {
    for (const c of [...group.children]) {
      group.remove(c);
      c.geometry.dispose();
      c.material.dispose();
    }
    const y = streetView.groundY() + 0.2;
    const pos = [];
    for (const e of graph.edges) for (let i = 1; i < e.points.length; i++) pos.push(e.points[i - 1].x, y, e.points[i - 1].z, e.points[i].x, y, e.points[i].z);
    const lines = new THREE.BufferGeometry();
    lines.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
    group.add(new THREE.LineSegments(lines, new THREE.LineBasicMaterial({ color: 0x38bdf8, depthTest: false })));
    for (const n of graph.nodes) {
      const dot = new THREE.Mesh(new THREE.CylinderGeometry(n.kind === 'cruz' || n.kind === 'T' ? 2 : 1, 1, 0.1, 16), new THREE.MeshBasicMaterial({ color: KIND_COLOR[n.kind], depthTest: false }));
      dot.position.set(n.x, y, n.z);
      dot.renderOrder = 10;
      group.add(dot);
    }
  }

  function rebuild(x, z) {
    const t0 = performance.now();
    const raw = (px, pz) => streetView.isRoad(px, pz);
    graph = roadGraph(raw, x, z, opt);
    // Fim de rua com rotatória: o nó leva o anel (os carros dão a volta nele, vias.js).
    for (const nd of graph.nodes) {
      if (nd.kind !== 'fim') continue;
      const rb = rounds.find((r) => Math.hypot(r.x - nd.x, r.z - nd.z) <= r.R + 4);
      if (rb) nd.rotatoria = rb;
    }
    shape = { id: ++shapeIds, fn: roadShape(graph, raw, { roundabouts: rounds }) };
    rawFn = raw;
    stats.ms = Math.round(performance.now() - t0);
    stats.builds++;
    center = { x, z };
    if (show) draw();
  }

  return {
    update() {
      const on = streetView.active();
      group.visible = on && show;
      if (!on) return;
      const a = streetView.position();
      if (!center || Math.hypot(a.x - center.x, a.z - center.z) > rebuildAt) rebuild(a.x, a.z);
    },
    /** O grafo de agora (null antes de entrar no street view). */
    graph: () => graph,
    /** A forma das ruas com as curvas ({ id, fn(x, z) }), para a calçada e a guia (street view, `roadShape`). */
    shape: () => shape,
    /** As peças de cruzamento do kit (kit-ruas.js): a forma passa a contornar o asfalto delas. */
    setJunctions(junctions) {
      if (!graph || !rawFn) return;
      shape = { id: ++shapeIds, fn: roadShape(graph, rawFn, { junctions, roundabouts: rounds }) };
    },
    /** As rotatórias da cidade (rotatorias.json): entram na forma das ruas e nos fins de rua do grafo. */
    setRoundabouts(list) {
      rounds = list ?? [];
      // O grafo de agora é refeito no próximo update, já com os anéis.
      center = null;
    },
    debug: () => graph && {
      ...stats,
      nodes: graph.nodes.reduce((acc, n) => ((acc[n.kind] = (acc[n.kind] ?? 0) + 1), acc), {}),
      edges: graph.edges.length,
      widths: graph.edges.map((e) => e.width).sort((a, b) => a - b),
    },
  };
}
