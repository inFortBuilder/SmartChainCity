#!/usr/bin/env node
/**
 * A imagem das plantas das casas modulares (src/casa/folhagem.js): monta ramos, flores e palmas com folhas fotografadas e
 * grava uma cópia para o editor (public/kit/texturas/folhagem.webp) e outra para o jogo
 * (Assets/Resources/Obra/Texturas/folhagem.png). Faz também a grama e a terra do jardim.
 *
 *   node bin/folhagem.js [pasta das texturas do Poly Haven]
 *
 * As folhas são recortes de texturas CC0 do Poly Haven (fontes em public/kit/texturas/LICENCAS.md), que ficam fora do git,
 * em client-unity/.../Assets/_ThirdParty/PolyHaven/Texturas. Nada vem de pacote comprado. Os ramos são montados aqui, com
 * sorteio de semente fixa: rodar de novo dá a mesma imagem.
 */
import { writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';

import { LADO_DO_ATLAS, RECORTES } from '../src/casa/folhagem.js';

const aqui = dirname(fileURLToPath(import.meta.url));
const raiz = resolve(aqui, '../../..');
const unity = join(raiz, 'client-unity/SmartChainCity/Assets');
const origem = resolve(process.argv[2] ?? join(unity, '_ThirdParty/PolyHaven/Texturas'));
const web = join(aqui, '../public/kit/texturas');
const jogo = join(unity, 'Resources/Obra/Texturas');

let semente = 11;
const r = (de = 0, ate = 1) => {
  semente = (Math.imul(semente, 1664525) + 1013904223) >>> 0;
  return de + (semente / 4294967296) * (ate - de);
};
const um = (l) => l[Math.floor(r() * l.length)];

/**
 * Um recorte da textura, com o fundo transparente. As texturas do Poly Haven têm riscos finos em volta das folhas (a sobra
 * da projeção): a abertura (encolher e crescer) da máscara tira o que tem menos de 5 pixels.
 */
async function recorte(
  asset,
  [x0, y0, x1, y1],
  { preto = false, cor = null, muda = null, gira = 0 } = {}
) {
  const arquivo = join(origem, 'Modelos', asset, `${asset}_cor.${preto ? 'jpg' : 'png'}`);
  const { data, info } = await sharp(arquivo)
    .extract({ left: x0, top: y0, width: x1 - x0, height: y1 - y0 })
    .ensureAlpha()
    .raw()
    .toBuffer({ resolveWithObject: true });
  const { width: l, height: a } = info;
  let m = new Uint8Array(l * a);
  for (let i = 0; i < m.length; i++)
    m[i] = preto
      ? Math.max(data[i * 4], data[i * 4 + 1], data[i * 4 + 2]) > 40
      : data[i * 4 + 3] > 110;
  if (preto) tampar(m, l, a);
  const passo = (dentro) => {
    const n = m.slice();
    for (let y = 0; y < a; y++)
      for (let x = 0; x < l; x++) {
        const i = y * l + x;
        if (Boolean(m[i]) !== dentro) continue;
        for (const [dx, dy] of [
          [1, 0],
          [-1, 0],
          [0, 1],
          [0, -1],
        ]) {
          const [u, v] = [x + dx, y + dy];
          const viz = u < 0 || v < 0 || u >= l || v >= a ? 0 : m[v * l + u];
          if (Boolean(viz) !== dentro) n[i] = dentro ? 0 : 1;
        }
      }
    m = n;
  };
  if (asset !== 'fern_02') {
    const original = m.slice();
    for (let i = 0; i < 2; i++) passo(true);
    for (let i = 0; i < 3; i++) passo(false);
    m = m.map((v, i) => v & original[i]);
  }
  m = grandes(m, l, a, 0.3);
  for (let i = 0; i < m.length; i++) {
    data[i * 4 + 3] = m[i] ? 255 : 0;
    if (cor && m[i]) data.set(cor(data[i * 4], data[i * 4 + 1], data[i * 4 + 2]), i * 4);
  }
  let img = sharp(data, { raw: { width: l, height: a, channels: 4 } });
  if (muda) img = sharp(await img.png().toBuffer()).modulate(muda);
  if (gira) img = sharp(await img.png().toBuffer()).rotate(gira, { background: '#0000' });
  const png = await img.png().toBuffer();
  const t = await sharp(png).metadata();
  return { url: `data:image/png;base64,${png.toString('base64')}`, l: t.width, a: t.height };
}

/** Só os pedaços da máscara com pelo menos `parte` do maior: as sobras da projeção perto da folha saem. */
function grandes(m, l, a, parte) {
  const grupo = new Int32Array(m.length);
  const tamanhos = [0];
  for (let i = 0, g = 0; i < m.length; i++) {
    if (!m[i] || grupo[i]) continue;
    const fila = [i];
    grupo[i] = ++g;
    let n = 0;
    while (fila.length) {
      const j = fila.pop();
      n++;
      const x = j % l;
      for (const k of [x > 0 ? j - 1 : -1, x < l - 1 ? j + 1 : -1, j - l, j + l])
        if (k >= 0 && k < l * a && m[k] && !grupo[k]) {
          grupo[k] = g;
          fila.push(k);
        }
    }
    tamanhos[g] = n;
  }
  const minimo = Math.max(...tamanhos) * parte;
  return m.map((v, i) => (v && tamanhos[grupo[i]] >= minimo ? 1 : 0));
}

/** Fecha os buracos da máscara: o miolo escuro da flor não é fundo. */
function tampar(m, l, a) {
  const fundo = new Uint8Array(m.length);
  const fila = [];
  const entra = (x, y) => {
    const i = y * l + x;
    if (x < 0 || y < 0 || x >= l || y >= a || m[i] || fundo[i]) return;
    fundo[i] = 1;
    fila.push([x, y]);
  };
  for (let x = 0; x < l; x++) (entra(x, 0), entra(x, a - 1));
  for (let y = 0; y < a; y++) (entra(0, y), entra(l - 1, y));
  while (fila.length) {
    const [x, y] = fila.pop();
    (entra(x + 1, y), entra(x - 1, y), entra(x, y + 1), entra(x, y - 1));
  }
  for (let i = 0; i < m.length; i++) m[i] = fundo[i] ? 0 : 1;
}

/** A folha com o pé em (x, y), a ponta para cima girada `g` graus, com `a` de altura. */
const folha = (f, x, y, g, a, aperto = 1) =>
  `<g transform="translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${g.toFixed(1)}) scale(${((a / f.a) * aperto).toFixed(4)} ${(a / f.a).toFixed(4)})">` +
  `<image href="${f.url}" x="${-f.l / 2}" y="${-f.a}" width="${f.l}" height="${f.a}"/></g>`;
/** A flor centrada em (x, y), com `d` de diâmetro. */
const flor = (f, x, y, g, d) =>
  `<g transform="translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${g.toFixed(1)}) scale(${(d / Math.max(f.l, f.a)).toFixed(4)})">` +
  `<image href="${f.url}" x="${-f.l / 2}" y="${-f.a / 2}" width="${f.l}" height="${f.a}"/></g>`;
const risco = (x0, y0, x1, y1, w, cor) =>
  `<line x1="${x0}" y1="${y0}" x2="${x1}" y2="${y1}" stroke="${cor}" stroke-width="${w}" stroke-linecap="round"/>`;

// ------------------------------------------------------------------ as folhas

const verde = { hue: 14, saturation: 1.05, brightness: 0.92 };
const largas = await Promise.all([
  recorte('shrub_03', [31, 316, 319, 662], { muda: verde }),
  recorte('shrub_03', [490, 618, 765, 952], { muda: { ...verde, brightness: 0.8 } }),
  recorte('shrub_03', [324, 123, 522, 358], { muda: { ...verde, brightness: 1.05 } }),
]);
// As folhas finas são acinzentadas no original: mais cor e menos cinza.
const finas = await Promise.all([
  recorte('shrub_02', [530, 325, 640, 875], {
    muda: { hue: 26, saturation: 1.9, brightness: 0.82 },
  }),
  recorte('shrub_02', [695, 415, 812, 845], {
    muda: { hue: 20, saturation: 1.9, brightness: 0.95 },
  }),
]);
const samambaias = await Promise.all([
  recorte('fern_02', [322, 22, 468, 785], { muda: { saturation: 1.1, brightness: 1.1 } }),
  recorte('fern_02', [725, 110, 855, 960], { muda: { saturation: 1.1, brightness: 1.1 } }),
]);
const calateias = await recorte('calathea_orbifolia_01', [470, 12, 902, 450], {
  muda: { hue: 6, saturation: 1.55, brightness: 1.35 },
});
const petalas = (muda) => recorte('shrub_sorrel_01', [478, 435, 830, 790], { muda });
const rosa = await petalas({ saturation: 1.1, brightness: 1.08 });
const rosa_forte = await petalas({ saturation: 1.6, brightness: 0.98 });
const lilas = await petalas({ hue: -45, saturation: 1.2, brightness: 1.02 });
const azul = await petalas({ hue: -72, saturation: 0.85, brightness: 1 });
/** A pétala laranja em outra cor: o canal vermelho dá a luz; o miolo escuro fica. */
const tingir =
  ([cr, cg, cb]) =>
  (x, y, z) =>
    x > 120 && x > z * 1.6 ? [(x * cr) | 0, (x * cg) | 0, (x * cb) | 0] : [x, y, z];
const gazania = (cor) => recorte('flower_gazania', [22, 672, 346, 1004], { preto: true, cor });
const soltas = {
  gazania: await gazania(null),
  margarida: await gazania(tingir([1, 0.99, 0.95])),
  rosada: await gazania(tingir([0.93, 0.42, 0.66])),
  dente_de_leao: await recorte('dandelion_01', [590, 14, 804, 262]),
};

// ------------------------------------------------------------------ os ramos (em 512 × 512; a borda fica livre)

/** Um ramo com galhinhos e folhas dos dois lados, do pé (embaixo, no meio) até a ponta. */
function ramo(folhas, { tam, galhos, porGalho, aperto = 1, talo = '#5d5a35', flores = null }) {
  const atras = [];
  const frente = [];
  const talos = [risco(256, 500, 256, 165, 7, talo)];
  for (let i = 0; i < galhos; i++) {
    const t = i / (galhos - 1);
    const y = 440 - t * 235;
    const s = i % 2 ? 1 : -1;
    const g = s * (68 - 42 * t) + r(-8, 8);
    const l = (1 - 0.45 * t) * r(150, 185);
    const [dx, dy] = [Math.sin((g * Math.PI) / 180), -Math.cos((g * Math.PI) / 180)];
    talos.push(risco(256, y, 256 + dx * l, y + dy * l, 4, talo));
    for (let k = 0; k < porGalho; k++) {
      const u = (k + 0.6) / porGalho;
      const [x, z] = [256 + dx * l * u, y + dy * l * u];
      const gf = g + (k % 2 ? 48 : -48) * (1 - u * 0.6) + r(-14, 14);
      (r() < 0.45 ? atras : frente).push(folha(um(folhas), x, z, gf, tam * r(0.78, 1.12), aperto));
      if (flores && r() < flores.quanto)
        frente.push(
          flor(
            um(flores.quais),
            x + r(-22, 22),
            z + r(-22, 22),
            r(0, 360),
            flores.tam * r(0.8, 1.15)
          )
        );
    }
  }
  frente.push(folha(um(folhas), 256, 175, r(-8, 8), tam, aperto));
  return atras.join('') + talos.join('') + frente.join('');
}

/** Folhas e flores espalhadas num disco, sem ramo que apareça. */
function disco(quantas, raio, desenha) {
  return Array.from({ length: quantas }, (_, i) => {
    const d = raio * Math.sqrt((quantas - i) / quantas); // de fora para dentro: o meio fica por cima
    const t = i * 2.399963;
    return desenha(256 + Math.cos(t) * d, 256 + Math.sin(t) * d, (t * 180) / Math.PI + 90, i);
  }).join('');
}

/** Lâminas de capim que nascem embaixo e se abrem. */
function laminas(quantas, { alto, abre, grossa, cores, pluma = null }) {
  return Array.from({ length: quantas }, () => {
    const x = 256 + r(-1, 1) * 150 * (pluma ? 0.3 : 1);
    const a = alto * r(0.6, 1);
    const cai = ((x - 256) / 150 + r(-0.6, 0.6)) * abre;
    const [px, py] = [Math.min(490, Math.max(22, x + cai)), 508 - a];
    const [mx, my] = [x + cai * 0.25, 508 - a * 0.62];
    const w = grossa * r(0.7, 1.2);
    const lamina = `<path d="M${x - w} 512 Q${mx - w * 0.8} ${my} ${px} ${py} Q${mx + w * 0.8} ${my} ${x + w} 512Z" fill="${um(cores)}"/>`;
    if (!pluma || r() > 0.55) return lamina;
    const g = (Math.atan2(px - mx, my - py) * 180) / Math.PI;
    const pelos = Array.from({ length: 46 }, (_, i) => {
      const t = i / 46;
      const [bx, by] = [px + (mx - px) * t * 0.62, py + (my - py) * t * 0.62];
      const abertura = (i % 2 ? 1 : -1) * r(12, 30) + g;
      const l = 24 * Math.sin(Math.PI * (0.15 + 0.8 * t));
      const [dx, dy] = [
        Math.sin((abertura * Math.PI) / 180) * l,
        -Math.cos((abertura * Math.PI) / 180) * l,
      ];
      return risco(bx, by, bx + dx, by + dy, 3.4, um(pluma));
    });
    return lamina + pelos.join('');
  }).join('');
}

const VERDES_DO_CAPIM = ['#5f8a35', '#4f7a2c', '#76993f', '#6b8f3a', '#40682a', '#8da552'];

/** A palma: a nervura no meio e as folhas finas dos dois lados, viradas para a ponta. 128 × 512, desenhada no dobro. */
function palma() {
  const l = [];
  for (let i = 0; i < 46; i++) {
    const t = i / 45;
    const y = 960 - t * 850;
    const a = 128 * Math.sin(Math.PI * (0.16 + 0.76 * t)) ** 0.7;
    for (const s of [-1, 1])
      l.push(folha(um(finas), 128, y, s * (66 - 34 * t) + r(-5, 5), a, 0.85));
  }
  l.push(folha(finas[1], 128, 130, 0, 110));
  return l.join('') + risco(128, 1020, 128, 100, 7, '#7d8f45');
}

const DESENHOS = {
  ramo: ramo(largas, { tam: 118, galhos: 9, porGalho: 4 }),
  ramo_miudo: ramo(largas, { tam: 74, galhos: 12, porGalho: 6 }),
  ramo_fino: ramo(finas, { tam: 135, galhos: 10, porGalho: 4, aperto: 1.15 }),
  // Sem contorno redondo: um disco repetido na cerca aparece como disco.
  cerca: Array.from({ length: 150 }, () => {
    const [x, y] = [256 + r(-1, 1) ** 3 * 60 + r(-150, 150), 280 + r(-165, 190)];
    return folha(um(largas), x, y, r(-95, 95), r(44, 76));
  }).join(''),
  florada: ramo(finas, {
    tam: 78,
    galhos: 11,
    porGalho: 5,
    talo: '#5a4038',
    flores: { quais: [rosa, rosa, rosa, rosa_forte], tam: 88, quanto: 0.85 },
  }),
  buque:
    disco(12, 175, (x, y, g) =>
      folha(um(largas), 256 + (x - 256) * 0.4, 256 + (y - 256) * 0.4, g, 165)
    ) + disco(75, 172, (x, y) => flor(um([lilas, lilas, azul, rosa]), x, y, r(0, 360), 66)),
  cipreste: Array.from({ length: 120 }, (_, i) => {
    const t = i / 119;
    const y = 505 - (1 - t) * 330;
    const x = 256 + r(-1, 1) * 165 * (0.25 + 0.75 * Math.sin(Math.PI * (0.12 + 0.6 * t)));
    return folha(um(samambaias), x, y, ((x - 256) / 165) * 24 + r(-9, 9), 165 * r(0.7, 1.05), 1.15);
  }).join(''),
  calateia: folha(calateias, 256, 506, 0, 490),
  capim: laminas(120, { alto: 470, abre: 95, grossa: 7, cores: VERDES_DO_CAPIM }),
  plumas: laminas(46, {
    alto: 490,
    abre: 170,
    grossa: 4,
    cores: ['#8d9a55', '#a59f62', '#748a44'],
    pluma: ['#e6d3b0', '#d8bf98', '#f0e2c6', '#cdb38c'],
  }),
  palma: palma(),
  samambaia: folha(samambaias[0], 128, 1020, 0, 1005, 1.2),
  ...Object.fromEntries(Object.entries(soltas).map(([k, f]) => [k, flor(f, 128, 128, 0, 244)])),
};

const imagem = (svg, l, a) =>
  sharp(Buffer.from(svg), { unlimited: true }).resize(l, a).png().toBuffer();
const partes = [];
for (const [nome, svg] of Object.entries(DESENHOS)) {
  const [x, y, l, a] = RECORTES[nome];
  // A borda de 3 pixels livre: sem ela, as reduções da textura misturam um recorte com o vizinho.
  const [L, A] = [l * 2, a * 2];
  const doc = `<svg xmlns="http://www.w3.org/2000/svg" width="${L}" height="${A}" viewBox="0 0 ${L} ${A}"><defs><clipPath id="b"><rect x="6" y="6" width="${L - 12}" height="${A - 6}"/></clipPath></defs><g clip-path="url(#b)">${svg}</g></svg>`;
  partes.push({ input: await imagem(doc, l, a), left: x, top: y });
}
// A casca: uma tira do tronco e o espelho dela, para a volta do tronco fechar sem emenda.
const tira = await sharp(join(origem, 'Modelos/dead_tree_trunk_02/dead_tree_trunk_02_cor.jpg'))
  .extract({ left: 594, top: 184, width: 104, height: 320 })
  .resize(128, 256, { fit: 'fill' })
  .modulate({ saturation: 0.75, brightness: 1.05 })
  .png()
  .toBuffer();
const [cx, cy] = RECORTES.casca;
partes.push(
  { input: tira, left: cx, top: cy },
  { input: await sharp(tira).flop().toBuffer(), left: cx + 128, top: cy }
);

const L = LADO_DO_ATLAS;
const { data } = await sharp({ create: { width: L, height: L, channels: 4, background: '#0000' } })
  .composite(partes)
  .raw()
  .toBuffer({ resolveWithObject: true });

// A cor da folha cresce para dentro do transparente: na redução da textura, a borda não puxa para o preto.
let tem = new Uint8Array(L * L);
for (let i = 0; i < tem.length; i++) tem[i] = data[i * 4 + 3] > 90 ? 1 : 0;
tem = grandes(tem, L, L, 0.0005);
for (let i = 0; i < tem.length; i++) if (!tem[i] && data[i * 4 + 3] > 90) data[i * 4 + 3] = 0;
for (let volta = 0; volta < 24; volta++) {
  const novo = tem.slice();
  for (let y = 0; y < L; y++)
    for (let x = 0; x < L; x++) {
      const i = y * L + x;
      if (tem[i]) continue;
      const soma = [0, 0, 0, 0];
      for (let dy = -1; dy <= 1; dy++)
        for (let dx = -1; dx <= 1; dx++) {
          const [u, v] = [x + dx, y + dy];
          if (u < 0 || v < 0 || u >= L || v >= L || !tem[v * L + u]) continue;
          for (let k = 0; k < 3; k++) soma[k] += data[(v * L + u) * 4 + k];
          soma[3]++;
        }
      if (!soma[3]) continue;
      for (let k = 0; k < 3; k++) data[i * 4 + k] = soma[k] / soma[3];
      novo[i] = 1;
    }
  tem = novo;
}
const atlas = () => sharp(data, { raw: { width: L, height: L, channels: 4 } });
const saidas = {
  [join(web, 'folhagem.webp')]: await atlas()
    .webp({ quality: 84, alphaQuality: 90, exact: true })
    .toBuffer(),
  [join(jogo, 'folhagem.png')]: await atlas().png({ compressionLevel: 9 }).toBuffer(),
};

// ------------------------------------------------------------------ a grama e a terra

/** Grama vista de cima: a lâmina que passa da borda aparece do outro lado, para a textura repetir sem emenda. */
const lados = [-512, 0, 512];
const grama = Array.from({ length: 5200 }, () => {
  const [x, y, g, a] = [r(0, 512), r(0, 512), r(0, Math.PI * 2), r(10, 24)];
  const [dx, dy] = [Math.cos(g) * a, Math.sin(g) * a];
  const cor = um(['#6d8a35', '#5c7a2c', '#80993f', '#4c6726', '#96a552', '#688533', '#547128']);
  return lados
    .flatMap((ox) => lados.map((oy) => [x + ox, y + oy]))
    .filter(([u, v]) => u > -26 && u < 538 && v > -26 && v < 538)
    .map(([u, v]) =>
      risco(u.toFixed(1), v.toFixed(1), (u + dx).toFixed(1), (v + dy).toFixed(1), 2.3, cor)
    )
    .join('');
}).join('');
const chaos = {
  grama: sharp(
    Buffer.from(
      `<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512"><rect width="512" height="512" fill="#4a6124"/>${grama}</svg>`
    ),
    { unlimited: true }
  ),
  terra: sharp(join(origem, 'forest_ground_04/forest_ground_04_diff_1k.jpg'))
    .resize(512, 512)
    .modulate({ brightness: 0.62, saturation: 1.35 }),
};
for (const [nome, img] of Object.entries(chaos)) {
  const jpg = await img
    .flatten({ background: '#000' })
    .jpeg({ quality: 82, mozjpeg: true })
    .toBuffer();
  for (const d of [web, jogo]) saidas[join(d, `${nome}.jpg`)] = jpg;
}
for (const [arquivo, dados] of Object.entries(saidas)) {
  writeFileSync(arquivo, dados);
  console.log(`${arquivo.replace(raiz, '')} (${Math.round(dados.length / 1024)} KB)`);
}
