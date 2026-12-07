import { describe, expect, it } from 'vitest';

import { contours, inPolygon, lineLength, polygonPoints, resampleLine } from '../bin/lib/rural.js';

describe('curvas de nível', () => {
  it('a distância a um ponto vira um anel fechado no raio pedido', () => {
    const w = 41,
      h = 41,
      cell = 10;
    const f = new Float32Array(w * h);
    for (let j = 0; j < h; j++)
      for (let i = 0; i < w; i++) f[j * w + i] = Math.hypot(i * cell - 200, j * cell - 200);
    const linhas = contours(f, w, h, cell, 0, 0, 120);
    expect(linhas).toHaveLength(1);
    const anel = linhas[0];
    expect(anel[0]).toEqual(anel[anel.length - 1]);
    for (const [x, z] of anel) expect(Math.abs(Math.hypot(x - 200, z - 200) - 120)).toBeLessThan(3);
    expect(Math.abs(lineLength(anel) - 2 * Math.PI * 120)).toBeLessThan(10);
  });

  it('as células com NaN cortam a curva', () => {
    const w = 21,
      h = 21;
    const f = new Float32Array(w * h);
    for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) f[j * w + i] = i < 10 ? i : Number.NaN;
    const linhas = contours(f, w, h, 1, 0, 0, 4.5);
    expect(linhas).toHaveLength(1);
    for (const [x] of linhas[0]) expect(x).toBeCloseTo(4.5);
  });
});

describe('linhas e polígonos', () => {
  it('a reamostragem mantém as pontas e o passo', () => {
    const l = resampleLine(
      [
        [0, 0],
        [100, 0],
      ],
      25
    );
    expect(l).toHaveLength(5);
    expect(l[4]).toEqual([100, 0]);
  });

  it('o polígono do sítio sai com n pontos sobre o perímetro', () => {
    const q = [
      [0, 0],
      [200, 0],
      [200, 150],
      [0, 150],
    ];
    const p = polygonPoints(q, 16);
    expect(p).toHaveLength(16);
    expect(p[0]).toEqual([0, 0]);
    for (const [x, z] of p) expect(x === 0 || x === 200 || z === 0 || z === 150).toBe(true);
    expect(inPolygon(100, 75, p)).toBe(true);
    expect(inPolygon(250, 75, p)).toBe(false);
  });
});
