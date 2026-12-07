#!/usr/bin/env node
/**
 * O chão da cidade para o terreno da região (client-unity, RegiaoCidade.cs): o mapa do que é água, rua, lote e área
 * livre dentro da base da cidade, as árvores das áreas verdes (onde não tem lote nem rua) e de que lado fica a água
 * (a baía). O relevo de fora (a faixa rural, os morros e as serras) é calculado no Unity, pela mesma semente.
 *
 *   node bin/city-region.js <pasta-da-cidade> [--mapa 4096]
 *
 * Grava, na pasta da cidade:
 * - regiao-cidade.png: um pixel por célula (base / (mapa / 2) m) da base da cidade, em cinza: 0 área livre, 40 Parque
 *   Ecológico (o terreno da região fica plano embaixo dele: o parque tem o relevo dele), 85 lote, 170 rua, 255 água. A linha 0 é a borda de z menor; a coluna 0, a de x menor (coordenadas do Three.js).
 * - regiao.json: o lado da base, a resolução do mapa, a fração de água em cada borda (a baía), a fração verde e as
 *   árvores das áreas verdes ([x, z, escala, tipo], tipo 0 plátano verde, 1 alaranjado).
 *
 * PREMISSAS: área livre é o que não é lote, rua nem água; as árvores ficam a 12 m ou mais de lote e rua, em bosques
 * (onde o ruído passa de 0,5) e soltas fora deles, a 9 m ou mais umas das outras, até 25.000; fora do Parque Ecológico
 * (que tem as dele); uma borda é da baía quando a faixa de 1,5 km junto dela tem 30% ou mais de água.
 */
import fs from 'node:fs';
import path from 'node:path';

import sharp from 'sharp';

import { lotIndex } from './lib/civic.js';
import { valueNoise } from './lib/park.js';
import { readCity, roadIndex } from './lib/road-index.js';

const args = process.argv.slice(2);
const flag = (name, fallback) => {
  const k = args.indexOf(`--${name}`);
  return k >= 0 ? Number(args[k + 1]) : fallback;
};
const cityDir = args.find((a, k) => !a.startsWith('--') && !args[k - 1]?.startsWith('--'));
if (!cityDir) {
  console.error('Uso: node bin/city-region.js <pasta-da-cidade> [--mapa 4096]');
  process.exit(1);
}
const N = flag('mapa', 4096);
const t0 = Date.now();

const read = (f) => JSON.parse(fs.readFileSync(path.join(cityDir, f), 'utf8'));
const lado = read('predios.json').resumo?.base_m ?? 34600;
const meta = read('lotes.json');
const bin = fs.readFileSync(path.join(cityDir, 'lotes.bin'));
const n = meta.pontos,
  count = meta.resumo.total;
const polys = new Float32Array(bin.buffer, bin.byteOffset, count * n * 2);
const lots = lotIndex(
  Array.from({ length: count }, (_, i) =>
    Array.from({ length: n }, (_, k) => [polys[(i * n + k) * 2], polys[(i * n + k) * 2 + 1]])
  )
);
const cidade = await readCity(path.join(cityDir, 'cidade.glb'));
const { isRoad } = roadIndex(cidade);
const { isRoad: isWater } = roadIndex(cidade, { layer: 'water', cell: 32 });

// O Parque Ecológico (parque.json e parque.bin): as árvores de lá são as dele.
let noParque = () => false;
if (fs.existsSync(path.join(cityDir, 'parque.json'))) {
  const pq = read('parque.json');
  const pbin = fs.readFileSync(path.join(cityDir, 'parque.bin'));
  noParque = (x, z) => {
    const i = Math.floor((x - pq.origem[0]) / pq.celula),
      j = Math.floor((z - pq.origem[1]) / pq.celula);
    return i >= 0 && j >= 0 && i < pq.largura && j < pq.altura && pbin[j * pq.largura + i] === 1;
  };
}

// ---------------------------------------------------------------- o mapa
const C = lado / N;
const x0 = -lado / 2,
  z0 = -lado / 2;
const LIVRE = 0,
  PARQUE = 40,
  LOTE = 85,
  RUA = 170,
  AGUA = 255;
const mapa = new Uint8Array(N * N);
for (let j = 0; j < N; j++) {
  const z = z0 + (j + 0.5) * C;
  for (let i = 0; i < N; i++) {
    const x = x0 + (i + 0.5) * C;
    mapa[j * N + i] = isWater(x, z)
      ? AGUA
      : isRoad(x, z)
        ? RUA
        : lots.lotAt(x, z) >= 0
          ? LOTE
          : noParque(x, z)
            ? PARQUE
            : LIVRE;
  }
}
let livres = 0;
for (const v of mapa) if (v === LIVRE) livres++;

// A baía: a fração de água na faixa de 1,5 km junto de cada borda.
const faixa = Math.round(1500 / C);
const agua = (i0, i1, j0, j1) => {
  let a = 0,
    t = 0;
  for (let j = j0; j < j1; j += 4)
    for (let i = i0; i < i1; i += 4) {
      t++;
      if (mapa[j * N + i] === AGUA) a++;
    }
  return Math.round((a / t) * 100) / 100;
};
const bordas = {
  zMenor: agua(0, N, 0, faixa),
  zMaior: agua(0, N, N - faixa, N),
  xMenor: agua(0, faixa, 0, N),
  xMaior: agua(N - faixa, N, 0, N),
};

// ---------------------------------------------------------------- as árvores das áreas verdes
// A distância (em células) de cada célula livre ao que não é livre, até 3 (chamfer simples, dois passes).
const dist = new Uint8Array(N * N);
for (let k = 0; k < N * N; k++) dist[k] = mapa[k] === LIVRE ? 255 : 0;
for (let j = 0; j < N; j++)
  for (let i = 0; i < N; i++) {
    const k = j * N + i;
    if (!dist[k]) continue;
    let d = dist[k];
    if (i > 0) d = Math.min(d, dist[k - 1] + 1);
    if (j > 0) d = Math.min(d, dist[k - N] + 1);
    dist[k] = d;
  }
for (let j = N - 1; j >= 0; j--)
  for (let i = N - 1; i >= 0; i--) {
    const k = j * N + i;
    if (!dist[k]) continue;
    let d = dist[k];
    if (i < N - 1) d = Math.min(d, dist[k + 1] + 1);
    if (j < N - 1) d = Math.min(d, dist[k + N] + 1);
    dist[k] = d;
  }
const folga = Math.ceil(12 / C);
let semente = 98765;
const rnd = () => {
  semente = (Math.imul(semente, 1664525) + 1013904223) >>> 0;
  return semente / 4294967296;
};
const arvores = [];
const grade = new Map();
const perto = (x, z, d) => {
  const a = Math.floor(x / 16),
    b = Math.floor(z / 16);
  for (let dj = -1; dj <= 1; dj++)
    for (let di = -1; di <= 1; di++)
      for (const [tx, tz] of grade.get(`${a + di},${b + dj}`) ?? [])
        if (Math.hypot(tx - x, tz - z) < d) return true;
  return false;
};
// Um passo de 2 células, em ordem embaralhada por linha (para não encher primeiro um canto e esgotar o teto).
const passo = 2;
const linhas = [];
for (let j = 0; j < N; j += passo) linhas.push(j);
for (let k = linhas.length - 1; k > 0; k--) {
  const r = Math.floor(rnd() * (k + 1));
  [linhas[k], linhas[r]] = [linhas[r], linhas[k]];
}
for (const j of linhas) {
  if (arvores.length >= 25000) break;
  for (let i = 0; i < N; i += passo) {
    if (dist[j * N + i] < folga) continue;
    const x = x0 + (i + rnd()) * C,
      z = z0 + (j + rnd()) * C;
    const bosque = valueNoise(x, z, 220, 71) > 0.5;
    if (rnd() > (bosque ? 0.35 : 0.04)) continue;
    if (noParque(x, z) || perto(x, z, 9)) continue;
    arvores.push([
      Math.round(x * 10) / 10,
      Math.round(z * 10) / 10,
      Math.round((0.75 + rnd() * 0.5) * 100) / 100,
      rnd() < 0.1 ? 1 : 0,
    ]);
    const ch = `${Math.floor(x / 16)},${Math.floor(z / 16)}`;
    if (!grade.has(ch)) grade.set(ch, []);
    grade.get(ch).push([x, z]);
    if (arvores.length >= 25000) break;
  }
}

// ---------------------------------------------------------------- gravar
// O PNG sai com a metade da resolução: cada bloco de 2 × 2 fica com a classe mais "construída" (o maior valor), para
// o terreno nunca subir em cima de rua, lote ou água. O navegador lê 2048² bem; 4096² pesaria na memória.
const M = N / 2;
const metade = new Uint8Array(M * M);
for (let j = 0; j < M; j++)
  for (let i = 0; i < M; i++) {
    const k = 2 * j * N + 2 * i;
    metade[j * M + i] = Math.max(mapa[k], mapa[k + 1], mapa[k + N], mapa[k + N + 1]);
  }
await sharp(Buffer.from(metade.buffer), { raw: { width: M, height: M, channels: 1 } })
  .png({ compressionLevel: 9 })
  .toFile(path.join(cityDir, 'regiao-cidade.png'));
const json = {
  formato: 1,
  gerado_por: 'city-region.js',
  gerado: new Date().toISOString(),
  lado,
  mapa: 'regiao-cidade.png',
  resolucao: M,
  classes: { livre: LIVRE, parque: PARQUE, lote: LOTE, rua: RUA, agua: AGUA },
  agua_nas_bordas: bordas,
  verde_pct: Math.round((livres / (N * N)) * 1000) / 10,
  arvores,
};
fs.writeFileSync(path.join(cityDir, 'regiao.json'), JSON.stringify(json));
console.log(
  JSON.stringify({
    lado,
    celula_m: Math.round(C * 10) / 10,
    verde_pct: json.verde_pct,
    agua_nas_bordas: bordas,
    arvores: arvores.length,
    png_kb: Math.round(fs.statSync(path.join(cityDir, 'regiao-cidade.png')).size / 1024),
    s: Math.round((Date.now() - t0) / 100) / 10,
  })
);
