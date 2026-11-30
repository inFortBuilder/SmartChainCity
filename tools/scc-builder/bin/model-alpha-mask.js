#!/usr/bin/env node
/**
 * Marca como recorte pelo alfa (alphaMode MASK) os materiais com textura de cor que tem alfa, nos GLB dados. Serve
 * para folhas e grades exportadas sem o recorte: o glTFast exporta o URP/Lit com "Alpha Clipping" como OPAQUE, e a
 * folha vira um quadrado. Mantém a compressão Meshopt.
 *
 *   node tools/scc-builder/bin/model-alpha-mask.js <a.glb> [b.glb ...] [--cutoff=0.5]
 *
 * PREMISSAS: textura PNG (o JPEG não tem alfa) e corte em 0,5.
 */
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder, MeshoptEncoder } from 'meshoptimizer';

const args = process.argv.slice(2);
const files = args.filter((a) => !a.startsWith('--'));
const cutoff = Number(args.find((a) => a.startsWith('--cutoff='))?.split('=')[1] ?? 0.5);
if (!files.length) {
  console.error('uso: model-alpha-mask.js <a.glb> [b.glb ...] [--cutoff=0.5]');
  process.exit(2);
}

await MeshoptDecoder.ready;
await MeshoptEncoder.ready;
const io = new NodeIO()
  .registerExtensions(ALL_EXTENSIONS)
  .registerDependencies({ 'meshopt.decoder': MeshoptDecoder, 'meshopt.encoder': MeshoptEncoder });

for (const file of files) {
  const doc = await io.read(file);
  const changed = [];
  for (const m of doc.getRoot().listMaterials()) {
    const tex = m.getBaseColorTexture();
    if (!tex || tex.getMimeType() !== 'image/png' || m.getAlphaMode() !== 'OPAQUE') continue;
    m.setAlphaMode('MASK').setAlphaCutoff(cutoff);
    changed.push(m.getName());
  }
  if (changed.length) await io.write(file, doc);
  console.log(`${file}: ${changed.length ? changed.join(', ') : 'nada a mudar'}`);
}
