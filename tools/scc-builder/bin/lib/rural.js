/**
 * Funções puras da área rural (bin/city-rural.js): as curvas de nível de um campo em grade (marching squares), que
 * viram os anéis das estradas de terra; o polígono de N pontos de um sítio; e a reamostragem de uma linha.
 */

/**
 * As curvas do campo `f` (grade w × h, célula `cell`, canto em x0, z0) no nível `nivel`, como linhas (cada uma uma
 * lista de [x, z]). As pontas que se encontram são emendadas; uma curva fechada repete o primeiro ponto no fim.
 * Células com algum valor NaN ficam de fora (a curva para ali).
 */
export function contours(f, w, h, cell, x0, z0, nivelPedido) {
  // Um décimo de milímetro acima: um valor exatamente no nível (num vértice) partiria a curva em pedaços.
  const nivel = nivelPedido + 1e-4;
  const segs = [];
  const P = (i, j) => [x0 + i * cell, z0 + j * cell];
  // A aresta é a mesma nas duas células vizinhas, percorrida ao contrário: com as pontas sempre na mesma ordem, o
  // ponto sai igual nas duas (senão a emenda falha por um arredondamento).
  const lerp = (a0, b0, va0, vb0) => {
    const troca = a0[0] > b0[0] || (a0[0] === b0[0] && a0[1] > b0[1]);
    const [a, b, va, vb] = troca ? [b0, a0, vb0, va0] : [a0, b0, va0, vb0];
    const t = (nivel - va) / (vb - va);
    return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
  };
  for (let j = 0; j < h - 1; j++)
    for (let i = 0; i < w - 1; i++) {
      const v = [f[j * w + i], f[j * w + i + 1], f[(j + 1) * w + i + 1], f[(j + 1) * w + i]];
      if (v.some(Number.isNaN)) continue;
      const c = [P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)];
      let caso = 0;
      for (let k = 0; k < 4; k++) if (v[k] > nivel) caso |= 1 << k;
      if (caso === 0 || caso === 15) continue;
      // Os pontos nas arestas (0: baixo, 1: direita, 2: cima, 3: esquerda) onde o campo cruza o nível.
      const e = (k) => lerp(c[k], c[(k + 1) % 4], v[k], v[(k + 1) % 4]);
      const cruza = [];
      for (let k = 0; k < 4; k++) if (v[k] > nivel !== v[(k + 1) % 4] > nivel) cruza.push(e(k));
      if (cruza.length === 2) segs.push([cruza[0], cruza[1]]);
      else if (cruza.length === 4) {
        segs.push([cruza[0], cruza[1]]);
        segs.push([cruza[2], cruza[3]]);
      }
    }
  // Emenda pelas pontas: o ponto da aresta sai idêntico nas duas células (lerp canônico), então a chave é exata (um
  // arredondamento juntaria as duas pontas dos trechos de milímetros perto dos vértices).
  const chave = ([x, z]) => `${x.toFixed(6)},${z.toFixed(6)}`;
  const porPonta = new Map();
  segs.forEach((s, k) => {
    for (const p of s) {
      const ch = chave(p);
      if (!porPonta.has(ch)) porPonta.set(ch, []);
      porPonta.get(ch).push(k);
    }
  });
  const usado = new Uint8Array(segs.length);
  const linhas = [];
  const proximo = (p) => (porPonta.get(chave(p)) ?? []).find((k) => !usado[k]);
  for (let k = 0; k < segs.length; k++) {
    if (usado[k]) continue;
    usado[k] = 1;
    const linha = [...segs[k]];
    for (const fim of [true, false]) {
      for (;;) {
        const ponta = fim ? linha[linha.length - 1] : linha[0];
        const s = proximo(ponta);
        if (s === undefined) break;
        usado[s] = 1;
        const [a, b] = segs[s];
        const outro = chave(a) === chave(ponta) ? b : a;
        if (fim) linha.push(outro);
        else linha.unshift(outro);
      }
    }
    linhas.push(linha);
  }
  return linhas;
}

/** O comprimento da linha (m). */
export function lineLength(pts) {
  let s = 0;
  for (let k = 1; k < pts.length; k++)
    s += Math.hypot(pts[k][0] - pts[k - 1][0], pts[k][1] - pts[k - 1][1]);
  return s;
}

/** A linha reamostrada a cada `passo` m (a primeira e a última ponta ficam). */
export function resampleLine(pts, passo) {
  const out = [pts[0]];
  let sobra = 0;
  for (let k = 1; k < pts.length; k++) {
    const [ax, az] = pts[k - 1],
      [bx, bz] = pts[k];
    const seg = Math.hypot(bx - ax, bz - az);
    let t = passo - sobra;
    while (t <= seg) {
      out.push([ax + ((bx - ax) * t) / seg, az + ((bz - az) * t) / seg]);
      t += passo;
    }
    sobra = seg - (t - passo);
  }
  const ult = pts[pts.length - 1];
  if (Math.hypot(ult[0] - out[out.length - 1][0], ult[1] - out[out.length - 1][1]) > passo * 0.3)
    out.push(ult);
  return out;
}

/** O polígono (cantos em ordem) reamostrado em `n` pontos pelo perímetro, começando no primeiro canto. */
export function polygonPoints(cantos, n) {
  const fechado = [...cantos, cantos[0]];
  const total = lineLength(fechado);
  const out = [];
  for (let k = 0; k < n; k++) {
    let alvo = (k / n) * total;
    for (let s = 1; s < fechado.length; s++) {
      const [ax, az] = fechado[s - 1],
        [bx, bz] = fechado[s];
      const seg = Math.hypot(bx - ax, bz - az);
      if (alvo <= seg || s === fechado.length - 1) {
        const t = seg ? Math.min(1, alvo / seg) : 0;
        out.push([ax + (bx - ax) * t, az + (bz - az) * t]);
        break;
      }
      alvo -= seg;
    }
  }
  return out;
}

/** Ponto dentro do polígono (par-ímpar). */
export function inPolygon(x, z, poly) {
  let dentro = false;
  for (let a = 0, b = poly.length - 1; a < poly.length; b = a++) {
    const [xa, za] = poly[a],
      [xb, zb] = poly[b];
    if (za > z !== zb > z && x < ((xb - xa) * (z - za)) / (zb - za) + xa) dentro = !dentro;
  }
  return dentro;
}
