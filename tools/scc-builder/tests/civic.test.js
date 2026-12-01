import { describe, expect, it } from 'vitest';

import { findCivicSite, footprintSamples, lotIndex } from '../bin/lib/civic.js';

const square = (x, z, s) => [
  [x, z],
  [x + s, z],
  [x + s, z + s],
  [x, z + s],
];

// Duas quadras de 3 × 3 lotes de 40 m, separadas por uma rua de 20 m em x = 120..140.
const lots = [];
for (const ox of [0, 140]) {
  for (let a = 0; a < 3; a++)
    for (let b = 0; b < 3; b++) lots.push(square(ox + a * 40, b * 40, 40));
}

describe('footprintSamples', () => {
  it('cobre os cantos do retângulo girado', () => {
    const pts = footprintSamples(0, 0, 20, 10, 0, 5);
    expect(pts).toContainEqual([-10, -5]);
    expect(pts).toContainEqual([10, 5]);
  });
});

describe('lotIndex', () => {
  it('acha o lote, perdoa fresta pequena e recusa a rua', () => {
    const idx = lotIndex(lots);
    expect(idx.lotAt(20, 20)).toBe(0);
    expect(idx.lotAt(121, 60)).toBeGreaterThanOrEqual(0); // fresta de 1 m
    expect(idx.lotAt(130, 60)).toBe(-1); // meio da rua
  });
});

describe('findCivicSite', () => {
  it('põe o prédio na quadra, sem cruzar a rua, o mais perto possível do centro', () => {
    // Centro em cima da rua: o prédio tem de ir para uma das quadras.
    const site = findCivicSite(lots, { w: 60, d: 60 }, [130, 60], { margin: 4, step: 5 });
    expect(site).not.toBeNull();
    const [cx] = site.center;
    expect(cx + 34 <= 122.5 || cx - 34 >= 137.5).toBe(true);
    expect(site.lots.length).toBeGreaterThanOrEqual(4);
  });

  it('devolve null quando nada cabe', () => {
    expect(findCivicSite(lots, { w: 200, d: 200 }, [60, 60], { radius: 100 })).toBeNull();
  });

  it('com onlyFree, só aceita o vão inteiro fora dos lotes, sem tirar lote da venda', () => {
    const big = { w: 40, d: 40 };
    // Vão livre só à direita da rua (x > 137,5), longe dos lotes das duas quadras.
    const free = (x) => x > 137.5;
    const site = findCivicSite(lots, big, [60, 60], {
      margin: 2,
      step: 5,
      free,
      onlyFree: true,
      radius: 400,
    });
    expect(site).not.toBeNull();
    expect(site.lots).toEqual([]);
    const [cx, cz] = site.center;
    for (const [x, z] of footprintSamples(cx, cz, 44, 44, site.angle)) {
      expect(lotIndex(lots).lotAt(x, z)).toBe(-1);
      expect(free(x, z)).toBe(true);
    }
    // Sem vão nenhum, onlyFree não acha lugar (não cai para cima dos lotes).
    expect(
      findCivicSite(lots, big, [60, 60], {
        margin: 2,
        step: 5,
        free: () => false,
        onlyFree: true,
        radius: 200,
      })
    ).toBeNull();
  });

  it('com angle e radius 0, confere só o lugar e o giro escolhidos', () => {
    const big = { w: 40, d: 40 };
    const free = (x) => x > 137.5;
    const opts = { margin: 2, free, onlyFree: true, radius: 0, angle: 0.3 };
    // Longe dos lotes (à direita das quadras): cabe, com o giro pedido.
    const ok = findCivicSite(lots, big, [320, 60], opts);
    expect(ok).not.toBeNull();
    expect(ok.angle).toBe(0.3);
    expect(ok.center).toEqual([320, 60]);
    // Em cima da quadra da direita: não cabe livre.
    expect(findCivicSite(lots, big, [200, 60], opts)).toBeNull();
  });

  it('aceita o vão fora dos lotes quando free() libera, e nunca a rua', () => {
    // 100 × 140 m: mais fundo que a quadra (120 m), só cabe passando para o vão além dela.
    const big = { w: 100, d: 140 };
    const opts = { margin: 0, step: 5, radius: 80, angles: 1 };
    expect(findCivicSite(lots, big, [60, 60], opts)).toBeNull();
    const free = (x) => x < 122.5 || x > 137.5;
    const site = findCivicSite(lots, big, [60, 60], { ...opts, free });
    expect(site).not.toBeNull();
    const [cx] = site.center;
    expect(cx + 50 <= 122.5 || cx - 50 >= 137.5).toBe(true);
  });
});
