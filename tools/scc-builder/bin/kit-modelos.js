#!/usr/bin/env node
/**
 * Modelos realistas do SCC Kit (ADR-0018, fase 4, piloto no editor): prepara os modelos CC0 baixados do Poly Haven
 * para o editor de projetos e grava um GLB por peça em public/kit/modelos.
 *
 *   node bin/kit-modelos.js [pasta dos originais]
 *
 * Os originais ficam em .local/polyhaven/<asset>/ (fora do git), como o Poly Haven entrega (glTF 1k + texturas).
 * O que o script faz em cada um:
 * - fica só o nó do modelo limpo (a janela e a porta vêm ao lado de uma cópia pichada);
 * - a base do modelo vai para y = 0, centrado em x, com o fundo (o lado da parede) em z = 0;
 * - a malha é simplificada até o teto de triângulos da peça (a floreira tem 8 mil; a casa inteira, 300 mil);
 * - as texturas caem para 512 px em JPEG.
 * As fontes estão em public/kit/modelos/LICENCAS.md.
 *
 * Piloto: o modelo é só a aparência da peça que já existe no catálogo do world. O preço, os triângulos que o world
 * conta e o jogo não mudam; peça nova no catálogo pede uma versão nova do kit.
 */
import { mkdirSync, existsSync, statSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptSimplifier } from 'meshoptimizer';

const aqui = dirname(fileURLToPath(import.meta.url));
const raiz = resolve(aqui, '../../..');
const origem = resolve(process.argv[2] ?? join(raiz, '.local/polyhaven'));
const destino = join(aqui, '../public/kit/modelos');

/** Nome no kit ← asset do Poly Haven, com o teto de triângulos (o mesmo nome em src/projeto/modelos.js). */
export const MODELOS = {
  janela_persiana: { asset: 'rollershutter_window_01', triangulos: 600 },
  porta_enrolar: { asset: 'rollershutter_door', triangulos: 600 },
  floreira_real: { asset: 'planter_box_01', triangulos: 1500 },
  luminaria: { asset: 'industrial_wall_lamp', triangulos: 1200 },
};

const contar = (doc) => {
  let n = 0;
  for (const m of doc.getRoot().listMeshes())
    for (const p of m.listPrimitives())
      n += (p.getIndices()?.getCount() ?? p.getAttribute('POSITION').getCount()) / 3;
  return n;
};

mkdirSync(destino, { recursive: true });
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS);

// As texturas a 512 px em JPEG pelo textureCompress sem encoder (ndarray-pixels). Não pelo sharp deste pacote:
// o @gltf-transform/functions traz outro sharp (0.35), e as duas bibliotecas nativas não convivem no mesmo
// processo ("colourspace: parameter space not set" ou "procedure could not be found").
const { dedup, getBounds, prune, simplify, textureCompress, weld } =
  await import('@gltf-transform/functions');
await MeshoptSimplifier.ready;
for (const [nome, { asset, triangulos }] of Object.entries(MODELOS)) {
  const arquivo = join(origem, asset, `${asset}_1k.gltf`);
  if (!existsSync(arquivo)) throw new Error(`falta ${arquivo}`);
  const doc = await io.read(arquivo);
  const cena = doc.getRoot().getDefaultScene() ?? doc.getRoot().listScenes()[0];

  // Só o nó limpo; a cópia pichada sai, e o prune leva a malha, o material e as texturas dela.
  for (const n of cena.listChildren()) if (n.getName() !== asset) n.dispose();
  const [no] = cena.listChildren();
  no.setTranslation([0, 0, 0]);
  const b = getBounds(cena);
  no.setTranslation([-(b.min[0] + b.max[0]) / 2, -b.min[1], -b.min[2]]);

  await doc.transform(prune(), dedup(), weld());
  const antes = contar(doc);
  if (antes > triangulos)
    await doc.transform(
      simplify({ simplifier: MeshoptSimplifier, ratio: triangulos / antes, error: 0.01 }),
      prune()
    );
  await doc.transform(textureCompress({ targetFormat: 'jpeg', resize: [512, 512], quality: 0.82 }));

  const saida = join(destino, `${nome}.glb`);
  await io.write(saida, doc);
  const c = getBounds(cena);
  console.log(
    `${nome} ← ${asset}: ${antes} → ${contar(doc)} triângulos, ${(statSync(saida).size / 1024).toFixed(0)} KB, ` +
      `${(c.max[0] - c.min[0]).toFixed(2)} × ${(c.max[1] - c.min[1]).toFixed(2)} × ${(c.max[2] - c.min[2]).toFixed(2)} m`
  );
}
