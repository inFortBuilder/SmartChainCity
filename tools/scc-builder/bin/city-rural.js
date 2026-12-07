#!/usr/bin/env node
/**
 * A área rural em volta da cidade: as estradas de terra e os sítios à venda (doc 03, região A3). Os sítios entram no
 * lotes.bin como lotes da zona `rural` (no fim, depois dos lotes da cidade: os números deles não mudam), em bairros
 * rurais próprios; o services/world os vende como os lotes, com a regra da área rural (abertos desde o início, fora da
 * regra de um bairro por jogador, no máximo 2 por jogador).
 *
 *   node bin/city-rural.js <pasta-da-cidade>
 *   node bin/city-chunks.js <pasta-da-cidade>     (depois: os blocos dos lotes por bairro)
 *
 * Lê o regiao.json e o regiao-cidade.png (bin/city-region.js) e o lotes.json / lotes.bin. Grava o rural.json (as
 * estradas e os sítios, para o cliente Unity) e regrava o lotes.json e o lotes.bin com os sítios. Rodar de novo troca
 * os sítios anteriores pelos novos (o lotes.json guarda onde eles começam).
 *
 * Como:
 * 1. A distância de cada ponto da região ao que é construído na cidade (lote, rua, parque) e à água (a da cidade e os
 *    canais que continuam a baía para fora da base, com a mesma conta do RegiaoCidade.cs), numa grade de 100 m.
 * 2. As estradas de terra: dois anéis em volta da cidade, nas curvas de 900 m e de 2,1 km do construído (cortados perto
 *    da água); as saídas da cidade, do asfalto mais perto ao anel de dentro, a cada ~2,5 km; e ligações retas entre os
 *    dois anéis, a cada ~3,5 km.
 * 3. Os sítios dos dois lados das estradas: frente de 150 a 220 m na estrada, fundo de 160 a 280 m, só onde o chão é
 *    livre, longe da água e de outro sítio; dos que cabem, 300 a passo igual (espalhados em volta da cidade toda).
 * 4. Os bairros rurais: um por setor de 45° em volta do centro da cidade.
 *
 * PREMISSAS: estrada de 6 m (o sítio começa 9 m depois do meio dela); sítio de 2 a 6,5 ha; 220 m ou mais do
 * construído e 150 m ou mais da água; preço da zona rural de US$ 0,06/m² (bin/lib/lots.js).
 */
import fs from 'node:fs';
import path from 'node:path';

import sharp from 'sharp';

import { LOT_POINTS, ZONES, polygonArea } from './lib/lots.js';
import { chaikin } from './lib/park.js';
import { contours, lineLength, polygonPoints, resampleLine } from './lib/rural.js';

const cityDir = process.argv[2];
if (!cityDir) {
  console.error('Uso: node bin/city-rural.js <pasta-da-cidade>');
  process.exit(1);
}
const t0 = Date.now();
const read = (f) => JSON.parse(fs.readFileSync(path.join(cityDir, f), 'utf8'));
const regiaoJson = read('regiao.json');
const lado = regiaoJson.lado;
const { data: mapa, info } = await sharp(path.join(cityDir, regiaoJson.mapa))
  .extractChannel(0)
  .raw()
  .toBuffer({ resolveWithObject: true });
const nM = info.width;
const LIVRE = 0,
  RUA = 170,
  AGUA = 255;
const classe = (x, z) => {
  const i = Math.floor(((x + lado / 2) / lado) * nM),
    j = Math.floor(((z + lado / 2) / lado) * nM);
  return i < 0 || j < 0 || i >= nM || j >= nM ? -1 : mapa[j * nM + i];
};

// ---------------------------------------------------------------- 1. as distâncias
const G = 100;
const regiao = lado * 3;
const nG = Math.ceil(regiao / G);
const gx = (i) => -regiao / 2 + (i + 0.5) * G;
const cel = (x, z) => {
  const i = Math.floor((x + regiao / 2) / G),
    j = Math.floor((z + regiao / 2) / G);
  return i < 0 || j < 0 || i >= nG || j >= nG ? -1 : j * nG + i;
};
const construido = new Uint8Array(nG * nG);
const agua = new Uint8Array(nG * nG);
for (let j = 0; j < nM; j++)
  for (let i = 0; i < nM; i++) {
    const v = mapa[j * nM + i];
    if (v === LIVRE) continue;
    const k = cel(-lado / 2 + ((i + 0.5) * lado) / nM, -lado / 2 + ((j + 0.5) * lado) / nM);
    if (v === AGUA) agua[k] = 1;
    else construido[k] = 1;
  }
// Os canais de fora da base: a mesma conta do RegiaoCidade.Campos (as corridas de água nas colunas da borda oeste e
// leste seguem para fora, estreitando e serpenteando).
for (const lado0 of [-1, 1]) {
  const col = lado0 < 0 ? 1 : nM - 2;
  let j = 0;
  while (j < nM) {
    if (mapa[j * nM + col] !== AGUA) {
      j++;
      continue;
    }
    const ini = j;
    while (j < nM && mapa[j * nM + col] === AGUA) j++;
    const z1 = -lado / 2 + (ini * lado) / nM,
      z2 = -lado / 2 + (j * lado) / nM;
    if (z2 - z1 < 300) continue;
    const zc = (z1 + z2) / 2,
      meia = (z2 - z1) / 2;
    for (let gi = 0; gi < nG; gi++) {
      const x = gx(gi);
      const alem = lado0 < 0 ? -lado / 2 - x : x - lado / 2;
      if (alem <= 0) continue;
      const m = meia * (1 + (0.45 - 1) * Math.min(1, alem / 30000));
      const c = zc + Math.sin(alem / 4500) * 900;
      for (let gj = 0; gj < nG; gj++) if (Math.abs(gx(gj) - c) < m) agua[gj * nG + gi] = 1;
    }
  }
}
/** Distância (m) de cada célula à mais perto marcada (chamfer em dois passes). */
const distancia = (marca) => {
  const d = new Float32Array(nG * nG);
  for (let k = 0; k < d.length; k++) d[k] = marca[k] ? 0 : 1e9;
  const d1 = G,
    d2 = G * Math.SQRT2;
  for (let j = 0; j < nG; j++)
    for (let i = 0; i < nG; i++) {
      const k = j * nG + i;
      let v = d[k];
      if (i > 0) v = Math.min(v, d[k - 1] + d1);
      if (j > 0) v = Math.min(v, d[k - nG] + d1);
      if (i > 0 && j > 0) v = Math.min(v, d[k - nG - 1] + d2);
      if (i < nG - 1 && j > 0) v = Math.min(v, d[k - nG + 1] + d2);
      d[k] = v;
    }
  for (let j = nG - 1; j >= 0; j--)
    for (let i = nG - 1; i >= 0; i--) {
      const k = j * nG + i;
      let v = d[k];
      if (i < nG - 1) v = Math.min(v, d[k + 1] + d1);
      if (j < nG - 1) v = Math.min(v, d[k + nG] + d1);
      if (i < nG - 1 && j < nG - 1) v = Math.min(v, d[k + nG + 1] + d2);
      if (i > 0 && j < nG - 1) v = Math.min(v, d[k + nG - 1] + d2);
      d[k] = v;
    }
  return d;
};
const dCidade = distancia(construido);
const dAgua = distancia(agua);
const amostra = (campo, x, z) => {
  const k = cel(x, z);
  return k < 0 ? 0 : campo[k];
};

// ---------------------------------------------------------------- 2. as estradas
const margem = regiao / 2 - 1500;
/** Os anéis: a curva de nível da distância à cidade, cortada perto da água e da beira da região. */
const anel = (nivel) => {
  const f = new Float32Array(nG * nG);
  for (let j = 0; j < nG; j++)
    for (let i = 0; i < nG; i++) {
      const k = j * nG + i;
      const fora = Math.abs(gx(i)) > margem || Math.abs(gx(j)) > margem;
      f[k] = dAgua[k] < 500 || fora ? Number.NaN : dCidade[k];
    }
  return contours(f, nG, nG, G, gx(0), gx(0), nivel)
    .filter((l) => lineLength(l) >= 1500)
    .map((l) => resampleLine(chaikin(resampleLine(l, 60), 2), 25));
};
const aneisA = anel(900);
const aneisB = anel(2100);
const estradas = [
  ...aneisA.map((p) => ({ tipo: 'anel', pts: p })),
  ...aneisB.map((p) => ({ tipo: 'anel', pts: p })),
];
/** A reta de `a` a `b` passa só por chão livre (ou rua da cidade), longe da água. */
const retaLivre = (a, b, comecoRua) => {
  const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
  for (let s = 0; s <= l; s += 10) {
    const x = a[0] + ((b[0] - a[0]) * s) / l,
      z = a[1] + ((b[1] - a[1]) * s) / l;
    const c = classe(x, z);
    if (c > 0 && !(c === RUA && s < comecoRua)) return false;
    if (amostra(dAgua, x, z) < 100) return false;
  }
  return true;
};
// As saídas da cidade: do asfalto mais perto (até 1,5 km) ao anel de dentro, a cada ~2,5 km.
const saidas = [];
const pxM = lado / nM;
for (const l of aneisA) {
  for (let k = 0; k < l.length; k += Math.round(2500 / 25)) {
    const [x, z] = l[k];
    if (Math.abs(x) > lado / 2 || Math.abs(z) > lado / 2) continue;
    let melhor = null,
      md = 1500;
    const r = Math.ceil(1500 / pxM);
    const ci = Math.floor(((x + lado / 2) / lado) * nM),
      cj = Math.floor(((z + lado / 2) / lado) * nM);
    for (let dj = -r; dj <= r; dj++)
      for (let di = -r; di <= r; di++) {
        const i = ci + di,
          j = cj + dj;
        if (i < 0 || j < 0 || i >= nM || j >= nM || mapa[j * nM + i] !== RUA) continue;
        const d = Math.hypot(di, dj) * pxM;
        if (d < md) {
          md = d;
          melhor = [-lado / 2 + (i + 0.5) * pxM, -lado / 2 + (j + 0.5) * pxM];
        }
      }
    if (!melhor || !retaLivre(melhor, [x, z], 40)) continue;
    const pts = resampleLine([melhor, [x, z]], 25);
    saidas.push(pts);
    estradas.push({ tipo: 'saida', pts });
  }
}
// As ligações entre os anéis, a cada ~3,5 km.
for (const l of aneisA)
  for (let k = 0; k < l.length; k += Math.round(3500 / 25)) {
    const a = l[k];
    let melhor = null,
      md = 1800;
    for (const lb of aneisB)
      for (const p of lb) {
        const d = Math.hypot(p[0] - a[0], p[1] - a[1]);
        if (d < md) {
          md = d;
          melhor = p;
        }
      }
    if (melhor && retaLivre(a, melhor, 0))
      estradas.push({ tipo: 'ligacao', pts: resampleLine([a, melhor], 25) });
  }

// ---------------------------------------------------------------- 3. os sítios
const O = 20;
const nO = Math.ceil(regiao / O);
const ocupado = new Uint8Array(nO * nO);
const oc = (x, z) => {
  const i = Math.floor((x + regiao / 2) / O),
    j = Math.floor((z + regiao / 2) / O);
  return i < 0 || j < 0 || i >= nO || j >= nO ? -1 : j * nO + i;
};
// As estradas ocupam a faixa delas (o sítio não entra na estrada de outro).
for (const e of estradas)
  for (const [x, z] of resampleLine(e.pts, 8)) {
    const k = oc(x, z);
    if (k >= 0) ocupado[k] = 2;
  }
let semente = 424242;
const rnd = () => {
  semente = (Math.imul(semente, 1664525) + 1013904223) >>> 0;
  return semente / 4294967296;
};
const candidatos = [];
const ponto = (pts, s) => {
  for (let k = 1; k < pts.length; k++) {
    const seg = Math.hypot(pts[k][0] - pts[k - 1][0], pts[k][1] - pts[k - 1][1]);
    if (s <= seg) {
      const t = s / seg;
      return [
        pts[k - 1][0] + (pts[k][0] - pts[k - 1][0]) * t,
        pts[k - 1][1] + (pts[k][1] - pts[k - 1][1]) * t,
      ];
    }
    s -= seg;
  }
  return null;
};
for (const e of estradas) {
  const total = lineLength(e.pts);
  for (let s = 30; s < total - 160;) {
    const F = 150 + rnd() * 70;
    const p0 = ponto(e.pts, s),
      p1 = ponto(e.pts, s + F);
    s += F + 12;
    if (!p0 || !p1) break;
    const ux = (p1[0] - p0[0]) / Math.hypot(p1[0] - p0[0], p1[1] - p0[1]),
      uz = (p1[1] - p0[1]) / Math.hypot(p1[0] - p0[0], p1[1] - p0[1]);
    for (const lado1 of [-1, 1]) {
      const nx = -uz * lado1,
        nz = ux * lado1;
      const D = 160 + rnd() * 120;
      const a = [p0[0] + nx * 9, p0[1] + nz * 9],
        b = [p1[0] + nx * 9, p1[1] + nz * 9];
      const c = [b[0] + nx * D, b[1] + nz * D],
        d = [a[0] + nx * D, a[1] + nz * D];
      const cantos = [a, b, c, d];
      const area = Math.abs(polygonArea(cantos));
      if (area < 20000 || area > 65000) continue;
      // O chão do sítio: 7 × 7 amostras, todas livres, longe da cidade e da água, sem outro sítio.
      let ok = true;
      for (let iu = 0; iu <= 6 && ok; iu++)
        for (let iv = 0; iv <= 6 && ok; iv++) {
          const fu = 0.03 + (iu / 6) * 0.94,
            fv = 0.03 + (iv / 6) * 0.94;
          const x = a[0] + (b[0] - a[0]) * fu + nx * D * fv,
            z = a[1] + (b[1] - a[1]) * fu + nz * D * fv;
          if (Math.abs(x) > margem || Math.abs(z) > margem) ok = false;
          else if (classe(x, z) > 0) ok = false;
          else if (amostra(dCidade, x, z) < 220 || amostra(dAgua, x, z) < 150) ok = false;
          else {
            const k = oc(x, z);
            // A faixa da estrada (2) só barra no fundo: a frente do sítio fica a 9 m do meio da estrada.
            if (k < 0 || ocupado[k] === 1 || (ocupado[k] === 2 && fv * D > 25)) ok = false;
          }
        }
      if (!ok) continue;
      // Marca o sítio inteiro (a cada 10 m) como ocupado.
      for (let fu = 0; fu <= 1; fu += 10 / F)
        for (let fv = 0; fv <= 1; fv += 10 / D) {
          const k = oc(
            a[0] + (b[0] - a[0]) * fu + nx * D * fv,
            a[1] + (b[1] - a[1]) * fu + nz * D * fv
          );
          if (k >= 0) ocupado[k] = 1;
        }
      candidatos.push({
        cantos: cantos.map(([x, z]) => [Math.round(x * 10) / 10, Math.round(z * 10) / 10]),
        portao: [
          Math.round(((a[0] + b[0]) / 2) * 10) / 10,
          Math.round(((a[1] + b[1]) / 2) * 10) / 10,
        ],
        // O portão olha para a estrada (rumo da web: 0 = +z).
        rumo: Math.round(Math.atan2(-nx, -nz) * 1000) / 1000,
        area_m2: Math.round(area),
      });
    }
  }
}

// Até 300, escolhidos a passo igual na ordem das estradas: ficam espalhados em volta da cidade toda (o resto da
// beira das estradas fica livre para as próximas vendas).
const passoSitio = Math.max(1, candidatos.length / 300);
const sitios = [];
for (let k = 0; k < candidatos.length && sitios.length < 300; k += passoSitio)
  sitios.push(candidatos[Math.floor(k)]);

// ---------------------------------------------------------------- 4. os lotes rurais
const meta = read('lotes.json');
const bin = fs.readFileSync(path.join(cityDir, 'lotes.bin'));
const n = meta.pontos;
if (n !== LOT_POINTS)
  throw new Error(`lotes.json com ${n} pontos por lote; o builder usa ${LOT_POINTS}`);
// Rodando de novo: os sítios anteriores saem (eles ficam no fim).
const N0 = meta.rural?.inicio ?? meta.resumo.total;
const B0 = meta.rural?.bairros_inicio ?? meta.bairros.length;
const total0 = meta.resumo.total;
const buf = bin.buffer.slice(bin.byteOffset, bin.byteOffset + bin.byteLength);
const polys0 = new Float32Array(buf, 0, total0 * n * 2);
const areas0 = new Float32Array(buf, polys0.byteLength, total0);
const zonas0 = new Uint8Array(buf, polys0.byteLength + areas0.byteLength, total0);
const vagos0 = new Uint8Array(buf, polys0.byteLength + areas0.byteLength + total0, total0);
const bairro0 = new Uint16Array(buf, polys0.byteLength + areas0.byteLength + 2 * total0, total0);
const ZR = ZONES.findIndex((z) => z.key === 'rural');
const [cx, cz] = read('predios.json').resumo?.centro ?? [0, 0];
// O bairro rural: o setor de 45° em volta do centro da cidade (só os setores que têm sítio, em ordem).
const setor = (s) => {
  const a = Math.atan2(s.portao[0] - cx, s.portao[1] - cz);
  return ((Math.floor(((a + Math.PI) / (2 * Math.PI)) * 8) % 8) + 8) % 8;
};
const setores = [...new Set(sitios.map(setor))].sort((p, q) => p - q);
const N = N0 + sitios.length;
const polys = new Float32Array(N * n * 2);
const areas = new Float32Array(N);
const zonas = new Uint8Array(N);
const vagos = new Uint8Array(N);
const bairros = new Uint16Array(N);
polys.set(polys0.subarray(0, N0 * n * 2));
areas.set(areas0.subarray(0, N0));
zonas.set(zonas0.subarray(0, N0));
vagos.set(vagos0.subarray(0, N0));
bairros.set(bairro0.subarray(0, N0));
sitios.forEach((s, k) => {
  const id = N0 + k;
  s.lote = id;
  const pts = polygonPoints(s.cantos, n);
  pts.forEach(([x, z], p) => {
    polys[(id * n + p) * 2] = x;
    polys[(id * n + p) * 2 + 1] = z;
  });
  areas[id] = s.area_m2;
  zonas[id] = ZR;
  vagos[id] = 1;
  bairros[id] = B0 + setores.indexOf(setor(s));
});
const saida = Buffer.alloc(polys.byteLength + areas.byteLength + 2 * N + 2 * N);
Buffer.from(polys.buffer).copy(saida, 0);
Buffer.from(areas.buffer).copy(saida, polys.byteLength);
Buffer.from(zonas.buffer).copy(saida, polys.byteLength + areas.byteLength);
Buffer.from(vagos.buffer).copy(saida, polys.byteLength + areas.byteLength + N);
Buffer.from(bairros.buffer).copy(saida, polys.byteLength + areas.byteLength + 2 * N);
fs.writeFileSync(path.join(cityDir, 'lotes.bin'), saida);

meta.zonas = ZONES;
meta.bairros = meta.bairros.slice(0, B0);
setores.forEach((sec, k) => {
  const doSetor = sitios.filter((s) => setor(s) === sec);
  const mx = doSetor.reduce((v, s) => v + s.portao[0], 0) / doSetor.length,
    mz = doSetor.reduce((v, s) => v + s.portao[1], 0) / doSetor.length;
  meta.bairros.push({
    order: B0 + k,
    lots: doSetor.length,
    center: [Math.round(mx), Math.round(mz)],
    rural: true,
  });
});
meta.resumo.total = N;
meta.resumo.vazios = Array.from(vagos).filter(Boolean).length;
meta.resumo.ocupados = N - meta.resumo.vazios;
meta.resumo.bairros = meta.bairros.length;
meta.resumo.por_zona = Object.fromEntries(
  ZONES.map((z, i) => [z.key, zonas.filter((v) => v === i).length])
);
meta.rural = {
  nome: 'Venda de área rural',
  inicio: N0,
  total: sitios.length,
  bairros_inicio: B0,
  bairros: setores.length,
  arquivo: 'rural.json',
};
fs.writeFileSync(path.join(cityDir, 'lotes.json'), JSON.stringify(meta));
fs.writeFileSync(
  path.join(cityDir, 'rural.json'),
  JSON.stringify({
    formato: 1,
    gerado_por: 'city-rural.js',
    gerado: new Date().toISOString(),
    nome: 'Venda de área rural',
    estradas: estradas.map((e) => ({
      tipo: e.tipo,
      pts: e.pts.map(([x, z]) => [Math.round(x * 10) / 10, Math.round(z * 10) / 10]),
    })),
    sitios,
  })
);
const km = estradas.reduce((v, e) => v + lineLength(e.pts), 0) / 1000;
const ha = sitios.map((s) => s.area_m2 / 10000);
console.log(
  JSON.stringify({
    estradas: estradas.length,
    estradas_km: Math.round(km * 10) / 10,
    aneis: [aneisA.length, aneisB.length],
    saidas: saidas.length,
    sitios: sitios.length,
    ha_min: Math.round(Math.min(...ha) * 10) / 10,
    ha_max: Math.round(Math.max(...ha) * 10) / 10,
    bairros_rurais: setores.length,
    lotes: N,
    s: Math.round((Date.now() - t0) / 100) / 10,
  })
);
