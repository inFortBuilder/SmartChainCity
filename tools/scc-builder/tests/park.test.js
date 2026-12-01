import { describe, expect, it } from 'vitest';

import {
  chaikin,
  cleanMask,
  distanceField,
  floodRegion,
  pathGraph,
  placeFeatures,
  routeCells,
  valueNoise,
} from '../bin/lib/park.js';

// Grade 40 × 40: um quadrado livre de 30 × 30 (de 5 a 34) e uma tira fina de 1 célula saindo dele.
const W = 40,
  H = 40;
const livre = (i, j) => (i >= 5 && i < 35 && j >= 5 && j < 35) || (j === 20 && i >= 35);

describe('área do parque', () => {
  it('enche a partir da semente e para no que não é livre', () => {
    const m = floodRegion(W, H, livre, [20, 20]);
    expect(m[20 * W + 20]).toBe(1);
    expect(m[2 * W + 2]).toBe(0);
    expect(m[20 * W + 38]).toBe(1); // a tira está ligada
  });

  it('tira as tiras finas e fica com a maior mancha', () => {
    const m = cleanMask(floodRegion(W, H, livre, [20, 20]), W, H, 2);
    expect(m[20 * W + 20]).toBe(1);
    expect(m[20 * W + 38]).toBe(0);
  });

  it('a distância à borda cresce para dentro', () => {
    const m = cleanMask(floodRegion(W, H, livre, [20, 20]), W, H, 2);
    const d = distanceField(m, W, H, 4);
    expect(d[5 * W + 5]).toBeLessThan(d[10 * W + 10]);
    expect(d[20 * W + 20]).toBeGreaterThan(50);
  });
});

describe('equipamentos', () => {
  it('cabem longe da borda e longe uns dos outros', () => {
    const m = cleanMask(floodRegion(W, H, livre, [20, 20]), W, H, 2);
    const d = distanceField(m, W, H, 4);
    const grid = { w: W, h: H, cell: 4, x0: 0, z0: 0 };
    const p = placeFeatures(
      grid,
      d,
      [
        { tipo: 'a', raio: 10 },
        { tipo: 'b', raio: 10 },
      ],
      { margin: 4, gap: 10 }
    );
    expect(p).toHaveLength(2);
    expect(Math.hypot(p[0].x - p[1].x, p[0].z - p[1].z)).toBeGreaterThanOrEqual(30);
  });
});

describe('trilhas', () => {
  it('o caminho fica dentro da máscara e liga as pontas', () => {
    const m = cleanMask(floodRegion(W, H, livre, [20, 20]), W, H, 2);
    const d = distanceField(m, W, H, 4);
    const c = routeCells(m, W, H, d, [8, 8], [30, 30]);
    expect(c[0]).toEqual([8, 8]);
    expect(c[c.length - 1]).toEqual([30, 30]);
    for (const [i, j] of c) expect(m[j * W + i]).toBe(1);
  });

  it('a árvore geradora liga todos os pontos', () => {
    const pts = [
      [0, 0],
      [10, 0],
      [20, 0],
      [0, 10],
    ];
    const e = pathGraph(pts);
    const ligados = new Set([0]);
    for (let k = 0; k < 4; k++)
      for (const [a, b] of e) if (ligados.has(a) || ligados.has(b)) ligados.add(a).add(b);
    expect(ligados.size).toBe(4);
  });

  it('o alisamento mantém as pontas e arredonda a quina', () => {
    const p = chaikin(
      [
        [0, 0],
        [10, 0],
        [10, 10],
      ],
      2
    );
    expect(p[0]).toEqual([0, 0]);
    expect(p[p.length - 1]).toEqual([10, 10]);
    expect(p.some(([x, z]) => x === 10 && z === 0)).toBe(false);
  });
});

describe('ruído', () => {
  it('fica entre 0 e 1 e é o mesmo para a mesma semente', () => {
    for (let k = 0; k < 50; k++) {
      const v = valueNoise(k * 7.3, k * 3.1, 20, 5);
      expect(v).toBeGreaterThanOrEqual(0);
      expect(v).toBeLessThanOrEqual(1);
    }
    expect(valueNoise(12, 34, 20, 5)).toBe(valueNoise(12, 34, 20, 5));
  });
});
