import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

import { kitDoWorld, pecasDoJogo } from '../bin/casa-kit.js';
import { PECAS } from '../src/casa/catalogo.js';

const doRepo = (caminho) =>
  readFileSync(fileURLToPath(new URL(`../../../${caminho}`, import.meta.url)));

/** Quem muda uma peça, um preço ou um acabamento tem de rodar node bin/casa-kit.js: o servidor cobra pelo arquivo dele. */
describe('o catálogo das casas fora do editor', () => {
  it('o world tem os mesmos preços e medidas', () => {
    const texto = doRepo('services/world/src/domain/modular-kit.ts')
      .toString()
      .replace(/\r\n/g, '\n');
    expect(texto).toBe(kitDoWorld());
  });

  it('o jogo tem as mesmas peças', () => {
    const caminho = 'client-unity/SmartChainCity/Assets/Resources/CasaModular/pecas.bytes';
    const dele = doRepo(caminho);
    const daqui = pecasDoJogo();
    // Por tamanho e conteúdo, sem despejar 300 KB na tela quando falha.
    expect(dele.length).toBe(daqui.length);
    expect(dele.equals(daqui)).toBe(true);
    const topo = JSON.parse(dele.subarray(8, 8 + dele.readUInt32LE(4)).toString());
    for (const id of PECAS.keys())
      expect(topo.pecas[id] ?? topo.pecas[`${id}:00`], id).toBeDefined();
  });
});
