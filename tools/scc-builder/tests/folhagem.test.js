import { describe, expect, it } from 'vitest';

import { LAJE, PECAS } from '../src/casa/catalogo.js';
import {
  aplicarVento,
  CORPOS,
  FOLHAGEM,
  LADO_DO_ATLAS,
  MalhaFolhagem,
  METROS_DO_ATLAS,
  PLANTAS,
  RECORTES,
} from '../src/casa/folhagem.js';
import { desenhosParaExportar, montarCasa } from '../src/casa/pecas3d.js';

const plantar = (id) => {
  const m = new MalhaFolhagem();
  PLANTAS[id](m);
  return m;
};

describe('as plantas das casas', () => {
  it('os recortes cabem na imagem e não se encostam uns nos outros', () => {
    const l = Object.entries(RECORTES);
    for (const [nome, [x, y, w, h]] of l) {
      expect(x + w, nome).toBeLessThanOrEqual(LADO_DO_ATLAS);
      expect(y + h, nome).toBeLessThanOrEqual(LADO_DO_ATLAS);
      for (const [outro, [u, v, a, b]] of l)
        if (outro !== nome)
          expect(x < u + a && u < x + w && y < v + b && v < y + h, `${nome} × ${outro}`).toBe(
            false
          );
    }
  });

  it.each(Object.keys(PLANTAS))('%s: peça do catálogo, leve e sempre igual', (id) => {
    expect(PECAS.has(id)).toBe(true);
    const m = plantar(id);
    const n = m.pos.length / 3;
    expect(m.triangulos).toBeGreaterThan(50);
    expect(m.triangulos).toBeLessThan(1500); // um jardim tem dezenas delas
    expect([m.nor.length, m.cor.length, m.vento.length, m.uv.length]).toEqual([
      n * 3,
      n * 3,
      n * 3,
      n * 2,
    ]);
    expect(plantar(id).pos).toEqual(m.pos);
    expect(m.uv.every((x) => x >= 0 && x <= METROS_DO_ATLAS)).toBe(true);
    for (let i = 0; i < n; i++)
      expect(Math.hypot(m.nor[i * 3], m.nor[i * 3 + 1], m.nor[i * 3 + 2])).toBeCloseTo(1, 3);
  });

  it('o pé fica parado e o topo balança; dentro de casa não venta', () => {
    const m = plantar('arvore');
    let topo = 0;
    for (let i = 0; i < m.pos.length; i += 3) {
      if (m.pos[i + 1] < -LAJE + 0.05) expect(m.vento[i]).toBeLessThan(0.01);
      if (m.pos[i + 1] > 4) topo = Math.max(topo, m.vento[i]);
    }
    expect(topo).toBeGreaterThan(0.6);
    // Na mesma altura, a mesma força: a copa não se solta do galho.
    const p = plantar('planta');
    expect(p.vento.every((v, i) => i % 3 === 2 || v === 0)).toBe(true);
  });

  it('só o tronco e a cerca seguram o avatar', () => {
    for (const [id, corpo] of Object.entries(CORPOS)) {
      expect(PLANTAS[id], id).toBeDefined();
      expect(corpo.every((x) => x > 0)).toBe(true);
    }
    expect(CORPOS.gramado).toBeUndefined();
  });

  it('a casa montada junta as plantas numa malha só, com a cor e o vento de cada folha', () => {
    const peca = (p, x, g = 0) => ({ p, x, z: 0, a: 0, g });
    const casa = {
      cores: {},
      pecas: [peca('arbusto', 0), peca('canteiro', 5, 1), peca('cerca_viva', 9)],
    };
    const malhas = montarCasa(casa).children.filter((m) => m.name === FOLHAGEM);
    expect(malhas).toHaveLength(1);
    const g = malhas[0].geometry;
    const n = ['arbusto', 'canteiro', 'cerca_viva'].reduce(
      (s, id) => s + plantar(id).pos.length,
      0
    );
    for (const k of ['position', 'normal', 'color', 'vento'])
      expect(g.getAttribute(k).array.length, k).toBe(n);
    const [a, b] = ['arbusto', 'canteiro'].map((id) => plantar(id).vento);
    expect([...g.getAttribute('vento').array.slice(a.length, a.length + 9)]).toEqual([
      ...Float32Array.from(b.slice(0, 9)),
    ]);
    expect(malhas[0].material.alphaTest).toBeGreaterThan(0);
  });

  it('o vento entra no shader do Three.js', () => {
    const s = {
      uniforms: {},
      vertexShader: '#include <common>\n#include <begin_vertex>',
      fragmentShader: '#include <normal_fragment_begin>',
    };
    aplicarVento({}).onBeforeCompile(s);
    expect(s.vertexShader).toContain('attribute vec3 vento');
    expect(s.vertexShader).toContain('rajada');
    expect(s.fragmentShader).toContain('normal = normalize(vNormal)');
    expect(s.uniforms.tempo).toBeDefined();
  });

  it('a folhagem que vai para o jogo leva a normal, a cor e o vento', () => {
    const d = desenhosParaExportar().find((x) => x.id === 'palmeira');
    expect(d.nor.length).toBe(d.pos.length);
    expect(d.cor.length).toBe(d.pos.length);
    expect(d.vento.length).toBe(d.pos.length);
  });
});
