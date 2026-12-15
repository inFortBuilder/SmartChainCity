import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import {
  carregarModelos,
  LUMINARIA,
  modelo,
  MODELO_DA_PECA,
  MODELO_DO_EXTRA,
  tamanhoDe,
} from '../src/projeto/modelos.js';
import { montar } from '../src/projeto/montador.js';
import { novoProjeto } from '../src/projeto/projeto.js';

const pasta = join(import.meta.dirname, '../public/kit/modelos');
const nomes = [...Object.values(MODELO_DA_PECA), ...Object.values(MODELO_DO_EXTRA), LUMINARIA];

describe('modelos realistas do kit (piloto)', () => {
  it('cada modelo tem o GLB em public/kit/modelos', () => {
    for (const n of nomes) expect(existsSync(join(pasta, `${n}.glb`)), n).toBe(true);
  });

  it('sem navegador, não carrega nada e o montador desenha por código', async () => {
    await carregarModelos();
    for (const n of nomes) {
      expect(modelo(n)).toBeNull();
      expect(tamanhoDe(n)).toBeNull();
    }
    const casa = montar(novoProjeto());
    expect(casa.grupo.children.every((o) => o.isMesh && !o.name.startsWith('modelo_'))).toBe(true);
  });
});
