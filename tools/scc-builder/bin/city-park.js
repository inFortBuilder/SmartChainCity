#!/usr/bin/env node
/**
 * O parque ecológico no vão em volta do Centro Administrativo: área, relevo, trilhas, equipamentos, árvores, bancos
 * e postes. Grava parque.json (o desenho) e parque.bin (a máscara e o relevo) na pasta da cidade; o Unity monta o
 * parque a partir deles (client-unity, ParqueCidade.cs).
 *
 *   node bin/city-park.js <pasta-da-cidade> [--raio 700] [--celula 4]
 *
 * Como:
 * 1. A área é o vão livre ligado à Prefeitura: células fora de lote e a 6 m ou mais do asfalto, até `--raio` m do
 *    prédio, sem as tiras finas (menos de 20 m) e sem a praça do prédio (a base com 12 m de folga).
 * 2. Os equipamentos vão, um por vez, onde cabem: o anfiteatro perto da Prefeitura (o encontro dos jogadores) e o
 *    lago, a pista de skate, o cachorródromo e a academia ao ar livre espalhados.
 * 3. As entradas ficam na borda, de frente para a rua: a da Prefeitura e mais quatro, espalhadas.
 * 4. As trilhas ligam entradas e equipamentos (árvore geradora mínima mais laços curtos, para dar voltas): o caminho
 *    mais barato na grade, longe da borda e dos equipamentos, alisado em curvas.
 * 5. O relevo: morros de até ~7 m (ruído de valor), zero na borda; as trilhas passam por um relevo alisado (rampas
 *    suaves); os equipamentos ficam em platôs. O lago fica no nível do chão, com um barranco de 0,7 m em volta (o
 *    chão da cidade fica um pouco abaixo das ruas: um fundo rebaixado ficaria escondido embaixo dele).
 * 6. As árvores formam bosques (mais densas onde o ruído é alto), longe das trilhas e dos equipamentos; os bancos
 *    e os postes acompanham as trilhas.
 *
 * Formato do parque.bin (little-endian): máscara Uint8 × (largura × altura), depois o relevo Int16 em cm × (largura ×
 * altura), linha a linha (z), da origem para +x.
 *
 * PREMISSAS: célula de 4 m; trilha de 3,5 m; morros de até 7 m; bosques onde o ruído passa de 0,55 (uma árvore a
 * cada ~60 m²), fora deles uma a cada ~400 m²; banco a cada ~45 m e poste a cada ~30 m de trilha.
 */
import fs from 'node:fs';
import path from 'node:path';

import { lotIndex } from './lib/civic.js';
import {
  chaikin,
  cleanMask,
  distanceField,
  floodRegion,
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
  console.error('Uso: node bin/city-park.js <pasta-da-cidade> [--raio 700] [--celula 4]');
  process.exit(1);
}
const RAIO = flag('raio', 700);
const C = flag('celula', 4);
const t0 = Date.now();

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

// ---------------------------------------------------------------- 1. a área
const [cx, cz] = civ.centro;
const [bw, , bd] = civ.modelo.tamanho_m;
const x0 = cx - RAIO,
  z0 = cz - RAIO;
const W = Math.ceil((2 * RAIO) / C),
  H = W;
const wx = (i) => x0 + (i + 0.5) * C,
  wz = (j) => z0 + (j + 0.5) * C;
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
const seed = [Math.floor((cx - x0) / C), Math.floor((cz - z0) / C)];
const bruto = floodRegion(W, H, livre, seed, RAIO / C);
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++) if (naPraca(wx(i), wz(j))) bruto[j * W + i] = 0;
const mask = cleanMask(bruto, W, H, 2);
const dist = distanceField(mask, W, H, C);
let celulas = 0;
for (const m of mask) celulas += m;
const grid = { w: W, h: H, cell: C, x0, z0 };

// ---------------------------------------------------------------- 2. os equipamentos
const suave = (e0, e1, v) => {
  const t = Math.min(1, Math.max(0, (v - e0) / (e1 - e0)));
  return t * t * (3 - 2 * t);
};
/** Os morros (até 7 m), zero na borda: o relevo antes das trilhas e dos platôs. */
const morro = (x, z, d) => {
  const ruido = valueNoise(x, z, 140, 11) * 0.65 + valueNoise(x, z, 55, 23) * 0.35;
  return (Math.max(0, ruido - 0.35) / 0.65) * 7 * suave(0, 45, d);
};
const recursos = placeFeatures(
  grid,
  dist,
  [
    // O anfiteatro perto da Prefeitura: o lugar de encontro.
    { tipo: 'anfiteatro', raio: 18, score: (x, z) => Math.hypot(x - cx, z - cz) },
    { tipo: 'lago', raio: 30 },
    { tipo: 'skate', raio: 22 },
    { tipo: 'pets', raio: 24 },
    { tipo: 'academia', raio: 14 },
    // O mirante no topo do morro mais alto: uma pracinha com bancos e a vista do parque.
    { tipo: 'mirante', raio: 8, score: (x, z, d) => -morro(x, z, d) },
  ],
  { margin: 10, gap: 30 }
);

// ---------------------------------------------------------------- 3. as entradas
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
  // A da Prefeitura (a mais perto do prédio) e mais quatro, as mais longe das já escolhidas.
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

// ---------------------------------------------------------------- 4. as trilhas
const cellOf = (x, z) => [Math.floor((x - x0) / C), Math.floor((z - z0) / C)];
const nos = [
  ...entradas.map((e) => ({ cel: e, recurso: null })),
  ...recursos.map((r) => ({ cel: cellOf(r.x, r.z), recurso: r })),
];
// As clareiras: três pontos no miolo (a 35 m ou mais da borda), os mais longe dos nós que já existem. Sem elas, as
// trilhas ligavam só as entradas (todas de frente para a rua) e corriam pela borda, longe dos bosques e dos morros.
const clareiras = [];
for (let c = 0; c < 3; c++) {
  let melhor = null,
    md = -1;
  for (let j = 0; j < H; j += 2)
    for (let i = 0; i < W; i += 2) {
      if (dist[j * W + i] < 35) continue;
      const d = Math.min(...nos.map((no) => Math.hypot(no.cel[0] - i, no.cel[1] - j)));
      if (d > md) {
        md = d;
        melhor = [i, j];
      }
    }
  if (!melhor || md * C < 110) break;
  nos.push({ cel: melhor, recurso: null });
  clareiras.push([Math.round(wx(melhor[0]) * 10) / 10, Math.round(wz(melhor[1]) * 10) / 10]);
}
const arestas = pathGraph(nos.map((no) => [wx(no.cel[0]), wz(no.cel[1])]));
const trilhas = [];
const usada = new Uint8Array(W * H);
// As ligações mais curtas primeiro: as longas aproveitam os trechos já feitos.
const dno = (a, b) => Math.hypot(nos[a].cel[0] - nos[b].cel[0], nos[a].cel[1] - nos[b].cel[1]);
arestas.sort((p, q) => dno(p[0], p[1]) - dno(q[0], q[1]));
for (const [a, b] of arestas) {
  const ra = nos[a].recurso,
    rb = nos[b].recurso;
  // Dentro dos outros equipamentos não passa; no próprio (as pontas), passa.
  const bloqueio = (i, j) => {
    const x = wx(i),
      z = wz(j);
    for (const r of recursos) {
      if (r === ra || r === rb) continue;
      if (Math.hypot(r.x - x, r.z - z) < r.raio + 6) return Infinity;
    }
    // Junto de uma trilha que já existe (mas não em cima, para não duplicar), custa menos: as trilhas se juntam.
    return usada[j * W + i] ? -0.65 : 0;
  };
  const cels = routeCells(mask, W, H, dist, nos[a].cel, nos[b].cel, bloqueio);
  if (!cels) continue;
  for (const [i, j] of cels) usada[j * W + i] = 1;
  let pts = cels.map(([i, j]) => [wx(i), wz(j)]);
  // A trilha para na beira do equipamento (o platô tem o próprio piso).
  const fora = (p, r) => !r || Math.hypot(p[0] - r.x, p[1] - r.z) > r.raio + 1;
  pts = pts.filter((p) => fora(p, ra) && fora(p, rb));
  if (pts.length < 2) continue;
  pts = chaikin(simplify(pts, 8), 3).map(([x, z]) => [
    Math.round(x * 10) / 10,
    Math.round(z * 10) / 10,
  ]);
  trilhas.push(pts);
}

// ---------------------------------------------------------------- 5. o relevo
const altura = new Float32Array(W * H);
for (let j = 0; j < H; j++)
  for (let i = 0; i < W; i++) {
    const k = j * W + i;
    if (!mask[k]) continue;
    altura[k] = morro(wx(i), wz(j), dist[k]);
  }
// Relevo alisado (média de 5 células para cada lado), para as rampas das trilhas.
const alisado = new Float32Array(W * H);
{
  const R = 5;
  for (let j = 0; j < H; j++)
    for (let i = 0; i < W; i++) {
      let s = 0,
        c = 0;
      for (let dj = -R; dj <= R; dj++)
        for (let di = -R; di <= R; di++) {
          const a = i + di,
            b = j + dj;
          if (a < 0 || b < 0 || a >= W || b >= H) continue;
          s += altura[b * W + a];
          c++;
        }
      alisado[j * W + i] = s / c;
    }
}
// Distância de cada célula à trilha mais perto (até 12 m).
const dTrilha = new Float32Array(W * H).fill(Infinity);
for (const t of trilhas)
  for (let k = 0; k < t.length - 1; k++) {
    const [ax, az] = t[k],
      [bx, bz] = t[k + 1];
    const passos = Math.max(1, Math.ceil(Math.hypot(bx - ax, bz - az) / 1.5));
    for (let s = 0; s <= passos; s++) {
      const px = ax + ((bx - ax) * s) / passos,
        pz = az + ((bz - az) * s) / passos;
      const [ci, cj] = cellOf(px, pz);
      for (let dj = -3; dj <= 3; dj++)
        for (let di = -3; di <= 3; di++) {
          const a = ci + di,
            b = cj + dj;
          if (a < 0 || b < 0 || a >= W || b >= H) continue;
          const d = Math.hypot(wx(a) - px, wz(b) - pz);
          if (d < dTrilha[b * W + a]) dTrilha[b * W + a] = d;
        }
    }
  }
for (let k = 0; k < altura.length; k++) {
  if (!mask[k]) continue;
  // Junto da trilha (até 4 m) o relevo alisado; até 10 m, a mistura.
  const t = 1 - suave(4, 10, dTrilha[k]);
  altura[k] = altura[k] + (alisado[k] - altura[k]) * t;
}
// Os platôs dos equipamentos (e o fundo do lago), com rampa de 12 m em volta.
for (const r of recursos) {
  const [ci, cj] = cellOf(r.x, r.z);
  // O mirante fica no topo do morro (a altura de lá); os outros, em platôs baixos (até 1,5 m); o lago, no chão.
  const nivel =
    r.tipo === 'lago'
      ? 0
      : r.tipo === 'mirante'
        ? Math.max(altura[cj * W + ci], alisado[cj * W + ci])
        : Math.min(1.5, alisado[cj * W + ci] ?? 0);
  r.altura = Math.round(nivel * 100) / 100;
  const alcance = Math.ceil((r.raio + 12) / C);
  for (let dj = -alcance; dj <= alcance; dj++)
    for (let di = -alcance; di <= alcance; di++) {
      const a = ci + di,
        b = cj + dj;
      if (a < 0 || b < 0 || a >= W || b >= H || !mask[b * W + a]) continue;
      const d = Math.hypot(wx(a) - r.x, wz(b) - r.z);
      const t = 1 - suave(r.raio, r.raio + 12, d);
      if (r.tipo === 'lago') {
        // O lago: o fundo no nível 0 até a margem e o barranco de 0,7 m logo depois (o espelho d'água fica a 12 cm).
        const barranco = 0.7 * Math.exp(-(((d - r.raio * 0.98) / 3.5) ** 2));
        const fundo = d < r.raio * 0.95 ? 0 : barranco;
        altura[b * W + a] = altura[b * W + a] + (fundo - altura[b * W + a]) * t;
      } else altura[b * W + a] = altura[b * W + a] + (nivel - altura[b * W + a]) * t;
    }
}

// ---------------------------------------------------------------- 6. árvores, bancos e postes
let semente = 1234567;
const rnd = () => {
  semente = (Math.imul(semente, 1664525) + 1013904223) >>> 0;
  return semente / 4294967296;
};
const arvores = [];
const hash = new Map();
const chave = (x, z) => `${Math.floor(x / 8)},${Math.floor(z / 8)}`;
const pertoDeArvore = (x, z, d) => {
  const [a, b] = [Math.floor(x / 8), Math.floor(z / 8)];
  for (let dj = -1; dj <= 1; dj++)
    for (let di = -1; di <= 1; di++)
      for (const [tx, tz] of hash.get(`${a + di},${b + dj}`) ?? [])
        if (Math.hypot(tx - x, tz - z) < d) return true;
  return false;
};
const ordem = [];
for (let j = 0; j < H; j++) for (let i = 0; i < W; i++) if (mask[j * W + i]) ordem.push([i, j]);
for (let k = ordem.length - 1; k > 0; k--) {
  const r = Math.floor(rnd() * (k + 1));
  [ordem[k], ordem[r]] = [ordem[r], ordem[k]];
}
for (const [i, j] of ordem) {
  if (arvores.length >= 1200) break;
  const k = j * W + i;
  if (dist[k] < 4 || dTrilha[k] < 5) continue;
  const x = wx(i) + (rnd() - 0.5) * C,
    z = wz(j) + (rnd() - 0.5) * C;
  if (recursos.some((r) => Math.hypot(r.x - x, r.z - z) < r.raio + (r.tipo === 'lago' ? 4 : 6)))
    continue;
  const bosque = valueNoise(x, z, 90, 37) > 0.55;
  if (!bosque && rnd() > 0.15) continue;
  if (pertoDeArvore(x, z, bosque ? 7 : 12)) continue;
  arvores.push([
    Math.round(x * 10) / 10,
    Math.round(z * 10) / 10,
    Math.round((0.8 + rnd() * 0.5) * 100) / 100,
  ]);
  const ch = chave(x, z);
  if (!hash.has(ch)) hash.set(ch, []);
  hash.get(ch).push([x, z]);
}
const bancos = [];
const postes = [];
for (const t of trilhas) {
  let andou = 0,
    proxBanco = 22,
    proxPoste = 10,
    lado = 1;
  for (let k = 0; k < t.length - 1; k++) {
    const [ax, az] = t[k],
      [bx, bz] = t[k + 1];
    const seg = Math.hypot(bx - ax, bz - az);
    if (seg < 0.01) continue;
    const ux = (bx - ax) / seg,
      uz = (bz - az) / seg;
    // A normal à direita de quem anda.
    const nx = -uz,
      nz = ux;
    while (andou + seg >= Math.min(proxBanco, proxPoste)) {
      const s = Math.min(proxBanco, proxPoste) - andou;
      const px = ax + ux * s,
        pz = az + uz * s;
      if (proxBanco <= proxPoste) {
        const x = px + nx * 2.9 * lado,
          z = pz + nz * 2.9 * lado;
        // O banco olha para a trilha (rumo da web: 0 = +z).
        const rumo = Math.atan2(-nx * lado, -nz * lado);
        bancos.push([
          Math.round(x * 10) / 10,
          Math.round(z * 10) / 10,
          Math.round(rumo * 1000) / 1000,
        ]);
        proxBanco += 45;
        lado = -lado;
      } else {
        postes.push([
          Math.round((px - nx * 2.4 * lado) * 10) / 10,
          Math.round((pz - nz * 2.4 * lado) * 10) / 10,
        ]);
        proxPoste += 30;
      }
    }
    andou += seg;
  }
}

// ---------------------------------------------------------------- gravar
let alturaMax = 0;
const relevo = new Int16Array(W * H);
for (let k = 0; k < relevo.length; k++) {
  relevo[k] = mask[k] ? Math.round(altura[k] * 100) : 0;
  alturaMax = Math.max(alturaMax, altura[k]);
}
const binOut = Buffer.alloc(W * H * 3);
Buffer.from(mask.buffer, mask.byteOffset, mask.byteLength).copy(binOut, 0);
Buffer.from(relevo.buffer, relevo.byteOffset, relevo.byteLength).copy(binOut, W * H);
fs.writeFileSync(path.join(cityDir, 'parque.bin'), binOut);
const json = {
  formato: 1,
  gerado_por: 'city-park.js',
  gerado: new Date().toISOString(),
  nome: 'Parque Ecológico do Centro Administrativo',
  celula: C,
  origem: [x0, z0],
  largura: W,
  altura: H,
  area_ha: Math.round((celulas * C * C) / 1000) / 10,
  altura_max_m: Math.round(alturaMax * 10) / 10,
  recursos,
  entradas: entradas.map(([i, j]) => [Math.round(wx(i) * 10) / 10, Math.round(wz(j) * 10) / 10]),
  clareiras,
  trilhas,
  arvores,
  bancos,
  postes,
};
fs.writeFileSync(path.join(cityDir, 'parque.json'), JSON.stringify(json));
const km =
  trilhas.reduce(
    (s, t) =>
      s +
      t.reduce((a, p, k) => (k ? a + Math.hypot(p[0] - t[k - 1][0], p[1] - t[k - 1][1]) : 0), 0),
    0
  ) / 1000;
console.log(
  JSON.stringify({
    area_ha: json.area_ha,
    altura_max_m: json.altura_max_m,
    recursos: recursos.map((r) => r.tipo),
    entradas: entradas.length,
    trilhas: trilhas.length,
    trilhas_km: Math.round(km * 100) / 100,
    arvores: arvores.length,
    bancos: bancos.length,
    postes: postes.length,
    s: Math.round((Date.now() - t0) / 100) / 10,
  })
);
