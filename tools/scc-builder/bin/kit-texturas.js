#!/usr/bin/env node
/**
 * Texturas do SCC Kit (ADR-0018, fase 4): reduz as texturas CC0 baixadas do Poly Haven para 512 px e grava uma
 * cópia para o editor de projetos (public/kit/texturas) e outra para o jogo (Assets/Resources/Obra/Texturas).
 * Os originais ficam em .local/texturas-kit (fora do git); as fontes estão em public/kit/texturas/LICENCAS.md.
 *
 *   node bin/kit-texturas.js [pasta dos originais]
 *
 * Uma textura por material, e não um atlas: as peças repetem a textura por metro (UV em metros), o que um atlas
 * não faz sem shader próprio; e a casa já é uma malha por material, então o número de chamadas de desenho não muda.
 */
import { mkdirSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';

const aqui = dirname(fileURLToPath(import.meta.url));
const raiz = resolve(aqui, '../../..');
const origem = resolve(process.argv[2] ?? join(raiz, '.local/texturas-kit'));
const destinos = [
  join(aqui, '../public/kit/texturas'),
  join(raiz, 'client-unity/SmartChainCity/Assets/Resources/Obra/Texturas'),
];

// Nome no kit ← textura do Poly Haven (o mesmo em src/projeto/kit.js e em Obra/KitObra.cs). As em cinza são
// tingidas pela cor do material (o concreto original é bege e manchado demais para a cor do kit).
const CINZA = new Set(['concreto']);
const TEXTURAS = {
  reboco: 'painted_plaster_wall',
  tijolo: 'red_brick',
  concreto: 'concrete_wall_003',
  madeira: 'wood_table_001',
  telha_ceramica: 'clay_roof_tiles_02',
  telha_cinza: 'grey_roof_tiles_02',
};

for (const d of destinos) mkdirSync(d, { recursive: true });
for (const [nome, ph] of Object.entries(TEXTURAS)) {
  const arquivo = join(origem, `${ph}_diff_1k.jpg`);
  if (!existsSync(arquivo)) throw new Error(`falta ${arquivo}`);
  let img = sharp(arquivo).resize(512, 512);
  if (CINZA.has(nome)) img = img.grayscale().linear(0.4, 150); // manchas suaves, claro (a cor tinge)
  const jpg = await img.jpeg({ quality: 82, mozjpeg: true }).toBuffer();
  // O .meta da textura nova é o Unity que gera, com o formato e a repetição: um .meta mínimo, feito à mão, era
  // importado como cubemap.
  for (const d of destinos) writeFileSync(join(d, `${nome}.jpg`), jpg);
  console.log(`${nome}.jpg ← ${ph} (${Math.round(jpg.length / 1024)} KB)`);
}
