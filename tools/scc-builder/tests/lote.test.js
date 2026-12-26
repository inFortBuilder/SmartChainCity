import { describe, expect, it } from 'vitest';

import { escreverCasa, lerCasa } from '../src/casa/casa.js';
import {
  acomodar,
  cercar,
  codigoDoLote,
  conferir,
  deslocar,
  encaixarDivisa,
  ladoDaRua,
  lados,
  levarDivisas,
  lotePara,
  numeroDoLote,
  paraCasa,
  paraLote,
  plantaDe,
  semDivisas,
  virarCasa,
} from '../src/casa/lote.js';
import { MODELOS } from '../src/casa/modelos.js';
import { copiarCasa } from '../src/casa/casa.js';

const regras = { frente: 4, lado: 1.5 };
/** O lote comum da cidade: 16 × 32 m, com os pontos do meio de cada lado, como no lotes.bin, e girado 30°. */
const comum = (() => {
  const [s, c] = [Math.sin(Math.PI / 6), Math.cos(Math.PI / 6)];
  const cantos = [
    [-8, -16],
    [0, -16],
    [8, -16],
    [8, 0],
    [8, 16],
    [0, 16],
    [-8, 16],
    [-8, 0],
  ];
  return cantos.map(([x, z]) => [5000 + x * c + z * s, -900 + z * c - x * s]);
})();
const rua = [Math.sin(Math.PI / 6), Math.cos(Math.PI / 6)];

function noLote(id, poligono = comum) {
  const casa = copiarCasa(MODELOS.find((m) => m.id === id).casa);
  const cidade = lados(poligono);
  const frente = ladoDaRua(cidade, rua);
  casa.planta = { lote: 7, ...plantaDe(cidade, frente, regras) };
  const ls = lotePara(casa.planta, cidade);
  const sairam = acomodar(casa, ls, regras);
  return { casa, ls, frente, cidade, sairam };
}

describe('o lote e a casa', () => {
  it('junta os pontos do mesmo lado e acha o da rua', () => {
    const ls = lados(comum);
    expect(ls.map((l) => Math.round(l.l)).sort((a, b) => a - b)).toEqual([16, 16, 32, 32]);
    expect(Math.round(ls[ladoDaRua(ls, rua)].l)).toBe(16);
  });

  it('vai do lote para a casa e volta', () => {
    const planta = { x: 120, z: -40, rotacao: 33 };
    const [x, z] = paraLote(planta, paraCasa(planta, [100, -20]));
    expect(x).toBeCloseTo(100, 6);
    expect(z).toBeCloseTo(-20, 6);
  });

  it('o código do jogo e o número levam ao mesmo lote', () => {
    expect(codigoDoLote(5000)).toBe('PIT-005001');
    expect(numeroDoLote(' pit-005001 ')).toBe(5000);
    expect(numeroDoLote('5000')).toBe(5000);
    expect(numeroDoLote('')).toBeNaN();
    expect(numeroDoLote('casa')).toBeNaN();
  });

  it('as casas que cabem no lote comum entram sem erro, de frente para a rua', () => {
    for (const id of ['compacta', 'varanda', 'moderna', 'sobrado']) {
      const { casa, ls } = noLote(id);
      expect(conferir(casa, ls, regras), id).toEqual({ fora: [], recuo: [] });
      expect(
        casa.pecas.some((o) => o.p === 'parede_porta' && o.g === 0),
        id
      ).toBe(true);
    }
  });

  it('o jardim que não cabe sai, e a casa fica inteira', () => {
    const { casa, sairam } = noLote('garagem');
    const daCasa = (c) => c.pecas.filter((o) => o.p.startsWith('parede') || o.p === 'piso').length;
    expect(sairam).toBeGreaterThan(0);
    expect(daCasa(casa)).toBe(daCasa(MODELOS.find((m) => m.id === 'garagem').casa));
  });

  it('avisa o que ficou fora do lote e o que passou do recuo', () => {
    const { casa, ls } = noLote('compacta');
    // Metro a metro para a frente: a casa entra no recuo antes de sair do lote.
    let recuo = 0;
    for (let i = 0; i < 12; i++) {
      casa.pecas = deslocar(casa, 0, 1);
      recuo = Math.max(recuo, conferir(casa, ls, regras).recuo.length);
    }
    expect(recuo).toBeGreaterThan(0);
    casa.pecas = deslocar(casa, 30, 0);
    expect(conferir(casa, ls, regras).fora.length).toBeGreaterThan(0);
  });

  it('quatro quartos de volta trazem a casa de volta', () => {
    const casa = copiarCasa(MODELOS[0].casa);
    const antes = structuredClone(casa.pecas);
    for (let i = 0; i < 4; i++) casa.pecas = virarCasa(casa);
    expect(casa.pecas).toEqual(antes);
  });
});

describe('cercas da divisa', () => {
  it('cerca o lote inteiro, com uma passagem na frente', () => {
    const { casa, ls, frente } = noLote('compacta');
    cercar(casa, ls, 'cerca_viva', frente);
    const cercas = casa.pecas.filter((o) => o.r !== undefined);
    const total = cercas.reduce((s, o) => s + o.l, 0);
    const volta = ls.reduce((s, l) => s + l.l, 0);
    expect(total).toBeLessThan(volta);
    expect(total).toBeGreaterThan(volta - 6);
    expect(cercas.every((o) => o.l > 0 && o.l <= 3)).toBe(true);
    expect(conferir(casa, ls, regras).fora).toEqual([]);
    // De novo, com outra cerca: troca, não soma.
    cercar(casa, ls, 'cerca', frente);
    expect(casa.pecas.filter((o) => o.r !== undefined)).toHaveLength(cercas.length);
    expect(semDivisas(casa.pecas).some((o) => o.r !== undefined)).toBe(false);
  });

  it('a cerca perto da divisa encosta nela; longe, segue a grade', () => {
    const { ls } = noLote('compacta');
    const l = ls[0];
    const meio = [(l.a[0] + l.b[0]) / 2, (l.a[1] + l.b[1]) / 2];
    const c = encaixarDivisa(ls, meio[0] + 0.3, meio[1] + 0.3);
    expect(c.l).toBeLessThanOrEqual(3);
    expect(c.r).toBeTypeOf('number');
    expect(encaixarDivisa(ls, 0, 0)).toBeNull();
  });

  it('a cerca fica na divisa quando a casa muda de frente, e sobrevive ao JSON', () => {
    const { casa, ls, frente, cidade } = noLote('compacta');
    cercar(casa, ls, 'cerca', frente);
    const antes = casa.planta;
    const depois = { lote: 7, ...plantaDe(cidade, (frente + 1) % cidade.length, regras) };
    const pecas = levarDivisas(casa.pecas, antes, depois);
    const i = casa.pecas.findIndex((o) => o.r !== undefined);
    const lugar = (planta, o) => paraLote(planta, [o.x, o.z]);
    expect(lugar(depois, pecas[i])[0]).toBeCloseTo(lugar(antes, casa.pecas[i])[0], 1);
    expect(lugar(depois, pecas[i])[1]).toBeCloseTo(lugar(antes, casa.pecas[i])[1], 1);
    expect(lerCasa(JSON.parse(JSON.stringify(escreverCasa(casa))))).toEqual(casa);
  });
});
