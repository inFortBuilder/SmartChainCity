#!/usr/bin/env node
/**
 * Põe o Centro de Convenções e o Centro Aquático (a arena de competição de natação e saltos) num vão livre da cidade.
 *
 *   node bin/city-convention.js <pasta-da-cidade> <ccg.obj> --centro x,z --angulo rad --aquatico x,z[,rad]
 *     [--aquatico-tamanho 90,120] [--escala 0.01] [--nome "Centro de Convenções"]
 *
 * 1. Lê o OBJ do projeto (3ds Max, em cm), fica só com o prédio e a praça (camadas `Layer_`, a testeira e as
 *    bandeiras; saem os carros de demonstração, as placas do terreno e o muro) e pinta cada camada pelo nome
 *    (lib/convention.js). O chão do complexo (vias internas e estacionamento) vira uma placa de asfalto.
 * 2. Monta o GLB (o centro do núcleo na origem, o chão em y = 0, metros) e passa pelo pipeline com o preset scc:
 *    otimização balanced, LOD1/LOD2 com Meshopt e o .meta.json, em <pasta-da-cidade>/convencoes/.
 * 3. Confere os dois lugares (o prédio com a praça e a arena): nenhum lote embaixo e a 4 m ou mais do asfalto. Sem
 *    lugar livre, para com erro.
 * 4. Grava convencoes.json na pasta da cidade: o modelo, o centro e o giro de cada um. O Unity (CentroConvencoes.cs)
 *    carrega os LODs, monta a arena e aplaina o terreno embaixo dos dois (RegiaoCidade.cs).
 *
 * O modelo é de terceiros: fica fora do git (a pasta da cidade é .local/).
 */
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

import { findCivicSite, lotIndex } from './lib/civic.js';
import { MATERIAIS, lerObj, separarPorMaterial, tracarAcesso } from './lib/convention.js';
import { importOptional } from './lib/errors.js';
import { buildDocument } from './lib/gltf-build.js';
import { fromGeometry } from './lib/mesh-import.js';
import { convert } from './lib/pipeline.js';
import { readCity, roadIndex } from './lib/road-index.js';

const args = process.argv.slice(2);
const flag = (name, fallback) => {
  const k = args.indexOf(`--${name}`);
  return k >= 0 ? args[k + 1] : fallback;
};
const numeros = (v) => (v == null ? null : v.split(',').map(Number));
const [cityDir, objFile] = args.filter(
  (a, k) => !a.startsWith('--') && !args[k - 1]?.startsWith('--')
);
const centro = numeros(flag('centro', null));
const angulo = Number(flag('angulo', 0));
const aquatico = numeros(flag('aquatico', null));
const tamanhoAquatico = numeros(flag('aquatico-tamanho', '90,120'));
// A pista de acesso ao estacionamento (opcional): da rua lateral (x1,z1, no asfalto) até a entrada (x2,z2).
const acesso = numeros(flag('acesso', null));
const larguraAcesso = Number(flag('acesso-largura', 24));
const escala = Number(flag('escala', 0.01));
const nome = flag('nome', 'Centro de Convenções');
if (!cityDir || !objFile || !centro || !aquatico) {
  console.error(
    'Uso: node bin/city-convention.js <pasta-da-cidade> <ccg.obj> --centro x,z --angulo rad --aquatico x,z[,rad] ' +
      '[--acesso x1,z1,x2,z2] [--acesso-largura 24]'
  );
  process.exit(1);
}
const t0 = Date.now();
const log = (m) => console.log(`[convencoes] ${m}`);

// 1) O OBJ, separado por material.
const obj = lerObj(fs.readFileSync(objFile, 'utf8'));
const { materiais, tamanho, fora } = separarPorMaterial(obj, { escala });
log(
  `${path.basename(objFile)}: ${tamanho[0]} × ${tamanho[2]} m, ${tamanho[1]} m de altura, ` +
    `${materiais.size} materiais (${fora} triângulos fora do núcleo saíram)`
);

// 2) O GLB e o pipeline (preset scc).
const THREE = await importOptional('three', 'montar a geometria');
const utils = await importOptional(
  'three/examples/jsm/utils/BufferGeometryUtils.js',
  'normalizar a topologia da malha'
);
const meshes = [];
for (const [material, posicoes] of materiais) {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.BufferAttribute(posicoes, 3));
  meshes.push(fromGeometry(g, utils, material, MATERIAIS[material].cor));
}
const doc = await buildDocument(meshes, { generator: 'SCC Builder — city-convention.js' });
for (const mesh of doc.getRoot().listMeshes()) {
  const m = MATERIAIS[mesh.getName()];
  for (const prim of mesh.listPrimitives()) {
    const mat = prim.getMaterial();
    mat.setName(mesh.getName());
    mat.setBaseColorFactor([...m.cor, m.alfa ?? 1]);
    mat.setMetallicFactor(m.metal ?? 0);
    mat.setRoughnessFactor(m.rugosidade ?? 0.8);
    if (m.alfa != null && m.alfa < 1) mat.setAlphaMode('BLEND');
  }
}
const { NodeIO } = await importOptional('@gltf-transform/core', 'gravar o GLB');
const bruto = path.join(os.tmpdir(), `scc-convencoes-${process.pid}.glb`);
fs.writeFileSync(bruto, await new NodeIO().writeBinary(doc));
const pasta = path.join(cityDir, 'convencoes');
const saida = path.join(pasta, 'centro-convencoes.glb');
let result;
try {
  result = await convert({
    input: bruto,
    output: saida,
    format: 'glb',
    optimize: 'balanced',
    scale: 1,
    flipAxis: false,
    preset: 'scc',
    log,
  });
} finally {
  fs.rmSync(bruto, { force: true });
}
const meta = JSON.parse(fs.readFileSync(path.join(pasta, result.meta_file), 'utf8'));
const [w, , d] = meta.bbox.max.map((v, k) => Math.round((v - meta.bbox.min[k]) * 100) / 100);

// 3) Os lugares: nenhum lote embaixo e a 4 m ou mais do asfalto.
const lotsMeta = JSON.parse(fs.readFileSync(path.join(cityDir, 'lotes.json'), 'utf8'));
const bin = fs.readFileSync(path.join(cityDir, 'lotes.bin'));
const n = lotsMeta.pontos;
const count = lotsMeta.resumo.total;
const polys = new Float32Array(bin.buffer, bin.byteOffset, count * n * 2);
const rings = Array.from({ length: count }, (_, i) =>
  Array.from({ length: n }, (_, k) => [polys[(i * n + k) * 2], polys[(i * n + k) * 2 + 1]])
);
const { isRoad } = roadIndex(await readCity(path.join(cityDir, 'cidade.glb')));
const anel = Array.from({ length: 8 }, (_, k) => [
  Math.cos((k * Math.PI) / 4) * 4,
  Math.sin((k * Math.PI) / 4) * 4,
]);
const livre = (x, z) => !isRoad(x, z) && anel.every(([ox, oz]) => !isRoad(x + ox, z + oz));
const conferir = (rotulo, c, size, giro) => {
  const site = findCivicSite(rings, size, c, {
    margin: 6,
    free: livre,
    onlyFree: true,
    radius: 0,
    angle: giro,
  });
  if (!site) {
    console.error(
      `${rotulo} não cabe livre em ${c.join(', ')} (giro ${giro}): há lote ou rua embaixo.`
    );
    process.exit(2);
  }
};
conferir(nome, centro, { w, d }, angulo);
const giroAquatico = aquatico[2] ?? 0;
conferir(
  'O Centro Aquático',
  aquatico.slice(0, 2),
  { w: tamanhoAquatico[0], d: tamanhoAquatico[1] },
  giroAquatico
);
let pista = null;
if (acesso) {
  if (acesso.length < 4 || acesso.some((v) => !Number.isFinite(v))) {
    console.error(
      '--acesso pede x1,z1,x2,z2 (o ponto na rua lateral e a entrada do estacionamento).'
    );
    process.exit(1);
  }
  const { lotAt } = lotIndex(rings);
  pista = tracarAcesso(acesso.slice(0, 2), acesso.slice(2, 4), larguraAcesso, { isRoad, lotAt });
  if (pista.erro) {
    console.error(pista.erro);
    process.exit(2);
  }
  // Longe da arena: nenhum ponto da faixa dentro do Centro Aquático (com 6 m de folga).
  const [ax, az] = aquatico;
  const [aw, ad] = tamanhoAquatico;
  const passos = Math.ceil(pista.comprimento / 2);
  for (let k = 0; k <= passos; k++) {
    const t = k / passos;
    const x = pista.de[0] + (pista.ate[0] - pista.de[0]) * t;
    const z = pista.de[1] + (pista.ate[1] - pista.de[1]) * t;
    const lx = Math.abs((x - ax) * Math.cos(giroAquatico) + (z - az) * Math.sin(giroAquatico));
    const lz = Math.abs(-(x - ax) * Math.sin(giroAquatico) + (z - az) * Math.cos(giroAquatico));
    if (lx < aw / 2 + larguraAcesso / 2 + 6 && lz < ad / 2 + larguraAcesso / 2 + 6) {
      console.error('A pista de acesso passa pelo Centro Aquático.');
      process.exit(2);
    }
  }
}

// 4) O convencoes.json.
const rel = (f) => path.relative(cityDir, path.join(pasta, f)).split(path.sep).join('/');
const r1 = (v) => Math.round(v * 10) / 10;
const out = {
  formato: 1,
  gerado_por: 'city-convention.js',
  nome,
  funcao: 'Feiras, congressos, shows e formaturas; não está à venda',
  modelo: {
    origem: path.basename(objFile),
    lods: [path.basename(saida), ...result.lods.map((l) => l.file)].map(rel),
    triangulos: result.triangles_after,
    tamanho_m: [w, meta.height_m, d],
  },
  centro: centro.map(r1),
  angulo,
  aquatico: {
    nome: 'Centro Aquático',
    funcao:
      'Arena de competição: piscina olímpica de 50 m, piscina de saltos com plataformas e arquibancadas',
    centro: aquatico.slice(0, 2).map(r1),
    angulo: giroAquatico,
    tamanho_m: tamanhoAquatico,
  },
  ...(pista && {
    acesso: {
      nome: 'Acesso ao estacionamento',
      de: pista.de,
      ate: pista.ate,
      largura: larguraAcesso,
      comprimento: pista.comprimento,
    },
  }),
};
fs.writeFileSync(path.join(cityDir, 'convencoes.json'), JSON.stringify(out, null, 2));
log(
  `${nome}: ${w} × ${d} m em ${out.centro.join(', ')}, ${result.triangles_after.toLocaleString('pt-BR')} ` +
    `triângulos e ${result.lods.length} LODs; Centro Aquático em ${out.aquatico.centro.join(', ')}; ` +
    (pista ? `acesso de ${pista.comprimento} m; ` : '') +
    `${Date.now() - t0} ms`
);
