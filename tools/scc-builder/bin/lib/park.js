/**
 * O parque ecológico em volta do Centro Administrativo (city-park.js): funções puras sobre uma grade de células
 * quadradas, para testar sem a cidade.
 *
 * - **Área:** as células livres (fora de lote e longe do asfalto) ligadas ao ponto de partida, sem as tiras finas
 *   (abertura morfológica) e só a maior mancha.
 * - **Distância à borda:** quanto cada célula está para dentro do parque (chanfro 3-4, em metros).
 * - **Equipamentos:** cada um num círculo plano, dentro do parque (longe da borda) e longe dos outros.
 * - **Trilhas:** o caminho mais barato na grade (A*), que foge da borda e dos equipamentos, alisado em curvas longas
 *   (Chaikin), como as trilhas sinuosas de um parque.
 * - **Relevo:** morros suaves (ruído de valor, duas escalas), zero na borda, aplainados sob as trilhas e os
 *   equipamentos (o lago afunda).
 */

/** Ruído de valor determinístico (hash inteiro), em [0, 1], suave entre os nós de uma grade de lado `escala`. */
export function valueNoise(x, z, escala, semente = 1) {
  const hash = (i, j) => {
    let h = (i * 374761393 + j * 668265263 + semente * 1442695041) | 0;
    h = Math.imul(h ^ (h >>> 13), 1274126177);
    return ((h ^ (h >>> 16)) >>> 0) / 4294967295;
  };
  const fx = x / escala,
    fz = z / escala;
  const i = Math.floor(fx),
    j = Math.floor(fz);
  let u = fx - i,
    v = fz - j;
  u = u * u * (3 - 2 * u);
  v = v * v * (3 - 2 * v);
  const a = hash(i, j) + (hash(i + 1, j) - hash(i, j)) * u;
  const b = hash(i, j + 1) + (hash(i + 1, j + 1) - hash(i, j + 1)) * u;
  return a + (b - a) * v;
}

/**
 * Enche a partir de `seed` ([i, j]) as células onde `free(i, j)` é verdade, até `maxCells` de distância (em células).
 * Devolve a máscara (1 = parque).
 */
export function floodRegion(w, h, free, seed, maxCells = Infinity) {
  const mask = new Uint8Array(w * h);
  const seen = new Uint8Array(w * h);
  const stack = [seed];
  while (stack.length) {
    const [i, j] = stack.pop();
    if (i < 0 || j < 0 || i >= w || j >= h) continue;
    const k = j * w + i;
    if (seen[k]) continue;
    seen[k] = 1;
    if (Math.hypot(i - seed[0], j - seed[1]) > maxCells || !free(i, j)) continue;
    mask[k] = 1;
    stack.push([i + 1, j], [i - 1, j], [i, j + 1], [i, j - 1]);
  }
  return mask;
}

/** Erode ou dilata a máscara em `r` células (vizinhança quadrada). */
function morph(mask, w, h, r, erode) {
  const out = new Uint8Array(w * h);
  for (let j = 0; j < h; j++)
    for (let i = 0; i < w; i++) {
      let v = erode ? 1 : 0;
      for (let dj = -r; dj <= r && v === (erode ? 1 : 0); dj++)
        for (let di = -r; di <= r; di++) {
          const a = i + di,
            b = j + dj;
          const m = a >= 0 && b >= 0 && a < w && b < h ? mask[b * w + a] : 0;
          if (erode && !m) {
            v = 0;
            break;
          }
          if (!erode && m) {
            v = 1;
            break;
          }
        }
      out[j * w + i] = v;
    }
  return out;
}

/** Tira as tiras mais finas que 2r + 1 células (abertura) e fica só com a maior mancha. */
export function cleanMask(mask, w, h, r = 2) {
  const opened = morph(morph(mask, w, h, r, true), w, h, r, false);
  for (let k = 0; k < opened.length; k++) opened[k] &= mask[k];
  // Maior componente (4-vizinhança).
  const label = new Int32Array(w * h).fill(-1);
  let best = -1,
    bestSize = 0;
  for (let k = 0; k < opened.length; k++) {
    if (!opened[k] || label[k] >= 0) continue;
    const id = k;
    let size = 0;
    const stack = [k];
    label[k] = id;
    while (stack.length) {
      const c = stack.pop();
      size++;
      const i = c % w,
        j = (c - i) / w;
      for (const [a, b] of [
        [i + 1, j],
        [i - 1, j],
        [i, j + 1],
        [i, j - 1],
      ]) {
        if (a < 0 || b < 0 || a >= w || b >= h) continue;
        const n = b * w + a;
        if (opened[n] && label[n] < 0) {
          label[n] = id;
          stack.push(n);
        }
      }
    }
    if (size > bestSize) {
      bestSize = size;
      best = id;
    }
  }
  const out = new Uint8Array(w * h);
  for (let k = 0; k < out.length; k++) out[k] = label[k] === best && best >= 0 ? 1 : 0;
  return out;
}

/** Distância (em metros) de cada célula do parque até a célula de fora mais perto (chanfro 3-4). */
export function distanceField(mask, w, h, cell) {
  const INF = 1e9;
  const d = new Float32Array(w * h);
  for (let k = 0; k < d.length; k++) d[k] = mask[k] ? INF : 0;
  const at = (i, j) => (i < 0 || j < 0 || i >= w || j >= h ? 0 : d[j * w + i]);
  for (let j = 0; j < h; j++)
    for (let i = 0; i < w; i++) {
      const k = j * w + i;
      if (!d[k]) continue;
      d[k] = Math.min(
        d[k],
        at(i - 1, j) + 3,
        at(i, j - 1) + 3,
        at(i - 1, j - 1) + 4,
        at(i + 1, j - 1) + 4
      );
    }
  for (let j = h - 1; j >= 0; j--)
    for (let i = w - 1; i >= 0; i--) {
      const k = j * w + i;
      if (!d[k]) continue;
      d[k] = Math.min(
        d[k],
        at(i + 1, j) + 3,
        at(i, j + 1) + 3,
        at(i + 1, j + 1) + 4,
        at(i - 1, j + 1) + 4
      );
    }
  for (let k = 0; k < d.length; k++) d[k] = (d[k] / 3) * cell;
  return d;
}

/**
 * Põe os equipamentos, um por vez, na ordem dada: cada um num centro de célula com distância à borda ≥ raio + folga
 * e longe dos já postos (soma dos raios + `gap`). Entre os lugares possíveis, o de menor `score(x, z)` (sem score,
 * o mais longe dos já postos). Devolve os que couberam.
 */
export function placeFeatures(grid, dist, specs, opts = {}) {
  const { w, h, cell, x0, z0 } = grid;
  const folga = opts.margin ?? 8;
  const gap = opts.gap ?? 20;
  const placed = [];
  for (const spec of specs) {
    let best = null;
    let bestScore = Infinity;
    for (let j = 0; j < h; j++)
      for (let i = 0; i < w; i++) {
        if (dist[j * w + i] < spec.raio + folga) continue;
        const x = x0 + (i + 0.5) * cell,
          z = z0 + (j + 0.5) * cell;
        let perto = Infinity;
        let cabe = true;
        for (const p of placed) {
          const d = Math.hypot(p.x - x, p.z - z);
          if (d < p.raio + spec.raio + gap) {
            cabe = false;
            break;
          }
          perto = Math.min(perto, d);
        }
        if (!cabe) continue;
        const s = spec.score ? spec.score(x, z, dist[j * w + i]) : -perto;
        if (s < bestScore) {
          bestScore = s;
          best = { tipo: spec.tipo, x, z, raio: spec.raio };
        }
      }
    if (best) placed.push(best);
  }
  return placed;
}

/**
 * Caminho mais barato (A*, 8 vizinhos) de `a` a `b` ([i, j]) dentro da máscara. O custo de cada passo cresce perto
 * da borda e dentro dos equipamentos (`blocked(i, j)` diz quanto custa a mais, ou Infinity). Devolve as células.
 */
export function routeCells(mask, w, h, dist, a, b, blocked = () => 0) {
  const key = (i, j) => j * w + i;
  const g = new Float32Array(w * h).fill(Infinity);
  const from = new Int32Array(w * h).fill(-1);
  const heap = [];
  const push = (k, f) => {
    heap.push([f, k]);
    let c = heap.length - 1;
    while (c > 0) {
      const p = (c - 1) >> 1;
      if (heap[p][0] <= heap[c][0]) break;
      [heap[p], heap[c]] = [heap[c], heap[p]];
      c = p;
    }
  };
  const pop = () => {
    const top = heap[0];
    const last = heap.pop();
    if (heap.length) {
      heap[0] = last;
      let c = 0;
      for (;;) {
        const l = 2 * c + 1,
          r = l + 1;
        let m = c;
        if (l < heap.length && heap[l][0] < heap[m][0]) m = l;
        if (r < heap.length && heap[r][0] < heap[m][0]) m = r;
        if (m === c) break;
        [heap[m], heap[c]] = [heap[c], heap[m]];
        c = m;
      }
    }
    return top;
  };
  const hcost = (i, j) => Math.hypot(i - b[0], j - b[1]);
  const start = key(a[0], a[1]);
  g[start] = 0;
  push(start, hcost(a[0], a[1]));
  const goal = key(b[0], b[1]);
  while (heap.length) {
    const [, k] = pop();
    if (k === goal) break;
    const i = k % w,
      j = (k - i) / w;
    for (let dj = -1; dj <= 1; dj++)
      for (let di = -1; di <= 1; di++) {
        if (!di && !dj) continue;
        const ni = i + di,
          nj = j + dj;
        if (ni < 0 || nj < 0 || ni >= w || nj >= h) continue;
        const n = key(ni, nj);
        if (!mask[n]) continue;
        const extra = blocked(ni, nj);
        if (!Number.isFinite(extra)) continue;
        // Perto da borda (menos de 10 m) custa mais: a trilha fica por dentro, com a mata em volta.
        const borda = Math.max(0, 10 - dist[n]) * 0.6;
        const passo = (di && dj ? Math.SQRT2 : 1) * (1 + borda + extra);
        const ng = g[k] + passo;
        if (ng < g[n]) {
          g[n] = ng;
          from[n] = k;
          push(n, ng + hcost(ni, nj));
        }
      }
  }
  if (from[goal] < 0 && goal !== start) return null;
  const out = [];
  for (let k = goal; k >= 0; k = from[k]) {
    out.push([k % w, Math.floor(k / w)]);
    if (k === start) break;
  }
  return out.reverse();
}

/** Alisa a linha em curvas (Chaikin), mantendo as pontas. */
export function chaikin(pts, iteracoes = 3) {
  let p = pts;
  for (let it = 0; it < iteracoes; it++) {
    if (p.length < 3) return p;
    const out = [p[0]];
    for (let k = 0; k < p.length - 1; k++) {
      const [ax, az] = p[k],
        [bx, bz] = p[k + 1];
      out.push(
        [0.75 * ax + 0.25 * bx, 0.75 * az + 0.25 * bz],
        [0.25 * ax + 0.75 * bx, 0.25 * az + 0.75 * bz]
      );
    }
    out.push(p[p.length - 1]);
    p = out;
  }
  return p;
}

/** Tira os pontos a menos de `passo` m do anterior (a linha da grade fica com um ponto a cada célula). */
export function simplify(pts, passo) {
  const out = [pts[0]];
  for (let k = 1; k < pts.length - 1; k++) {
    const [x, z] = pts[k],
      [px, pz] = out[out.length - 1];
    if (Math.hypot(x - px, z - pz) >= passo) out.push(pts[k]);
  }
  out.push(pts[pts.length - 1]);
  return out;
}

/** Árvore geradora mínima (Prim) dos pontos, mais as ligações extras que fecham laços curtos (≤ fator × MST). */
export function pathGraph(points, extraFactor = 1.6) {
  const n = points.length;
  const d = (a, b) => Math.hypot(points[a][0] - points[b][0], points[a][1] - points[b][1]);
  const inTree = new Array(n).fill(false);
  const edges = [];
  inTree[0] = true;
  for (let c = 1; c < n; c++) {
    let best = null;
    for (let a = 0; a < n; a++)
      if (inTree[a])
        for (let b = 0; b < n; b++)
          if (!inTree[b] && (!best || d(a, b) < best[2])) best = [a, b, d(a, b)];
    if (!best) break;
    inTree[best[1]] = true;
    edges.push([best[0], best[1]]);
  }
  // Laços: para cada ponto, a 2ª ligação mais curta, se não for longa demais perto das da árvore.
  const media = edges.reduce((s, [a, b]) => s + d(a, b), 0) / Math.max(1, edges.length);
  const tem = new Set(edges.map(([a, b]) => `${Math.min(a, b)}-${Math.max(a, b)}`));
  for (let a = 0; a < n; a++) {
    const viz = [...Array(n).keys()].filter((b) => b !== a).sort((x, y) => d(a, x) - d(a, y));
    for (const b of viz.slice(0, 2)) {
      const k = `${Math.min(a, b)}-${Math.max(a, b)}`;
      if (!tem.has(k) && d(a, b) <= media * extraFactor) {
        tem.add(k);
        edges.push([a, b]);
      }
    }
  }
  return edges;
}
