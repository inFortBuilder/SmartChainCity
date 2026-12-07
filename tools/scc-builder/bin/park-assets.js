#!/usr/bin/env node
/**
 * Prepara os modelos baixados do Poly Haven (CC0) para o cliente Unity: lê o .gltf de cada pasta, reduz os triângulos
 * (meshoptimizer) e grava um .glb por modelo. Dois conjuntos: o do parque (plantas, pedras e mobiliário) e o do prédio
 * do Centro Administrativo (os móveis dos escritórios e do saguão).
 *
 *   node bin/park-assets.js <pasta-dos-originais> <pasta-de-saida> [--conjunto parque|predio|regiao]
 *
 * A pasta dos originais tem uma subpasta por modelo (o nome do Poly Haven), com o .gltf, o .bin e as texturas, como
 * o Poly Haven entrega. As texturas ficam como estão (1k), menos a cor das folhas: o Poly Haven entrega a cor em JPG e o
 * recorte num mapa à parte (`<nome>_alpha_1k.jpg`, baixado ao lado das texturas); aqui os dois viram um PNG RGBA,
 * como o glTF espera no modo MASK.
 *
 * As texturas de cada material também saem soltas, em <saida>/texturas/<modelo>/<material>_cor e _normal: o Unity
 * comprime as imagens soltas, e a textura de dentro do .glb entra crua no build Web.
 *
 * PREMISSAS: o alvo de triângulos de cada modelo (ALVO) foi escolhido para o navegador: centenas de plantas na tela no
 * street view. As folhas usam recorte pelo alfa, então a simplificação não pode fechar os buracos: o erro máximo é
 * de 1% do tamanho do modelo (4% nos modelos sem folhas), e nos modelos com folhas a borda de cada cartão fica presa (só o miolo e os galhos
 * perdem triângulos).
 */
import fs from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';

import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dedup, prune, simplify, weld } from '@gltf-transform/functions';
import { MeshoptSimplifier } from 'meshoptimizer';

// O sharp que o gltf-transform já carrega (pelo ndarray-pixels): um segundo sharp no mesmo processo traz outra libvips,
// e as duas brigam ("colourspace: parameter space not set").
const exigir = createRequire(import.meta.url);
const pixels = exigir.resolve('ndarray-pixels', {
  paths: [exigir.resolve('@gltf-transform/functions')],
});
const sharp = createRequire(pixels)('sharp');

/** Triângulos que sobram de cada modelo, por conjunto. */
export const CONJUNTOS = {
  parque: {
    shrub_02: 5000,
    shrub_03: 4000,
    fern_02: 3000,
    shrub_sorrel_01: 3000,
    flower_gazania: 4000,
    calathea_orbifolia_01: 4000,
    rock_07: 1500,
    rock_09: 1500,
    modular_street_seating: 6000,
    wooden_picnic_table: 3000,
    street_lamp_02: 3000,
  },
  // Os escritórios: dezenas de cópias de cada móvel por andar, então os alvos são baixos.
  // A região em volta da cidade: pedras, flores e arbustos do campo, o tronco caído (perto da câmera, por instância).
  regiao: {
    rock_moss_set_01: 2000,
    flower_heliophila: 3000,
    wild_rooibos_bush: 3000,
    dandelion_01: 2000,
    dead_tree_trunk_02: 2500,
  },
  predio: {
    metal_office_desk: 2500,
    modern_arm_chair_01: 2500,
    classic_laptop: 1500,
    sofa_02: 2728,
    sofa_03: 3000,
    modern_coffee_table_01: 1500,
    drawer_cabinet: 3000,
    modern_wooden_cabinet: 3000,
    Shelf_01: 182,
    mounted_fluorescent_lights: 2000,
    modern_ceiling_lamp_01: 2000,
    potted_plant_02: 6000,
    potted_plant_04: 3000,
    wall_clock: 1500,
    clipboard: 1000,
    stationery_supplies: 1500,
    binder_notebook: 2000,
    hanging_picture_frame_01: 2586,
    fire_alarm: 1000,
    WetFloorSign_01: 228,
  },
};

const [entrada, saida] = process.argv
  .slice(2)
  .filter((a, k, l) => !a.startsWith('--') && l[k - 1] !== '--conjunto');
const k = process.argv.indexOf('--conjunto');
const ALVO = CONJUNTOS[k > 0 ? process.argv[k + 1] : 'parque'];
if (!entrada || !saida || !ALVO) {
  console.error(
    'Uso: node bin/park-assets.js <pasta-dos-originais> <pasta-de-saida> [--conjunto parque|predio|regiao]'
  );
  process.exit(1);
}
fs.mkdirSync(saida, { recursive: true });
await MeshoptSimplifier.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS);

const triangulos = (doc) => {
  let t = 0;
  for (const m of doc.getRoot().listMeshes())
    for (const p of m.listPrimitives()) {
      const idx = p.getIndices();
      t += (idx ? idx.getCount() : p.getAttribute('POSITION').getCount()) / 3;
    }
  return Math.round(t);
};

const resumo = [];
for (const [nome, alvo] of Object.entries(ALVO)) {
  const pasta = path.join(entrada, nome);
  const gltf = fs.existsSync(pasta) && fs.readdirSync(pasta).find((f) => f.endsWith('.gltf'));
  if (!gltf) {
    console.warn(`sem ${nome}: pulei`);
    continue;
  }
  const doc = await io.read(path.join(pasta, gltf));
  // A cor com o recorte: junta o mapa alfa (se houver) no canal A da textura de cor.
  const alfa = path.join(pasta, 'textures', `${nome}_alpha_1k.jpg`);
  if (fs.existsSync(alfa))
    for (const mat of doc.getRoot().listMaterials()) {
      const tex = mat.getBaseColorTexture();
      if (!tex || mat.getAlphaMode() !== 'MASK') continue;
      // Os dois em bytes crus (RGB e o cinza do alfa), juntos à mão num RGBA do tamanho da cor.
      const cor = await sharp(Buffer.from(tex.getImage()))
        .raw()
        .toBuffer({ resolveWithObject: true });
      const { width: w, height: h } = cor.info;
      const a = await sharp(alfa).resize(w, h).raw().toBuffer({ resolveWithObject: true });
      const px = Buffer.alloc(w * h * 4);
      for (let k = 0; k < w * h; k++) {
        px[k * 4] = cor.data[k * cor.info.channels];
        px[k * 4 + 1] = cor.data[k * cor.info.channels + 1];
        px[k * 4 + 2] = cor.data[k * cor.info.channels + 2];
        px[k * 4 + 3] = a.data[k * a.info.channels];
      }
      const rgba = await sharp(px, { raw: { width: w, height: h, channels: 4 } })
        .png()
        .toBuffer();
      tex.setImage(new Uint8Array(rgba)).setMimeType('image/png').setURI(`${nome}_cor_alfa.png`);
    }
  const antes = triangulos(doc);
  // As folhas são cartões soltos (alfa MASK): a borda deles fica presa, senão a simplificação apaga cartões inteiros e
  // a moita vira um galho seco.
  const folhas = doc
    .getRoot()
    .listMaterials()
    .some((m) => m.getAlphaMode() === 'MASK');
  await doc.transform(dedup(), weld());
  if (antes > alvo) {
    await doc.transform(
      simplify({
        simplifier: MeshoptSimplifier,
        ratio: alvo / antes,
        // Sem folhas, um erro maior: as pedras escaneadas não descem do teto com 1%.
        error: folhas ? 0.01 : 0.04,
        lockBorder: folhas,
      })
    );
  }
  await doc.transform(prune());
  const arquivo = path.join(saida, `${nome}.glb`);
  await io.write(arquivo, doc);
  // As texturas também soltas (texturas/<modelo>/<material>_cor e _normal): o Unity importa arquivo de imagem
  // comprimido; a textura de dentro do .glb entra crua (RGBA32) no build Web.
  const pastaTex = path.join(saida, 'texturas', nome);
  fs.mkdirSync(pastaTex, { recursive: true });
  for (const mat of doc.getRoot().listMaterials()) {
    for (const [sufixo, tex] of [
      ['cor', mat.getBaseColorTexture()],
      ['normal', mat.getNormalTexture()],
    ]) {
      if (!tex) continue;
      const ext = tex.getMimeType() === 'image/png' ? 'png' : 'jpg';
      fs.writeFileSync(path.join(pastaTex, `${mat.getName()}_${sufixo}.${ext}`), tex.getImage());
    }
  }
  resumo.push({
    nome,
    antes,
    depois: triangulos(doc),
    kb: Math.round(fs.statSync(arquivo).size / 1024),
  });
}
console.table(resumo);
