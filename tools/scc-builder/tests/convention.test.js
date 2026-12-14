import { describe, expect, it } from 'vitest';

import {
  MATERIAIS,
  classificar,
  lerObj,
  separarPorMaterial,
  tracarAcesso,
} from '../bin/lib/convention.js';

describe('classificar', () => {
  it('pinta cada camada do prédio pelo nome', () => {
    expect(classificar('Layer_VIDRO_PORTA_CONVIVENCIA')).toBe('vidro');
    expect(classificar('Layer_ESQUADRIA_PORTA_CONVIVENCIA')).toBe('esquadria');
    expect(classificar('Layer_PISO1_RESTAURANTE')).toBe('calcada');
    expect(classificar('Layer_PILARES_RESTAURANTE')).toBe('estrutura');
    expect(classificar('Layer_PAREDE_GUARITA')).toBe('concreto');
    expect(classificar('Layer_JARDIM_GERAL')).toBe('jardim');
    expect(classificar('Layer_PRACA_CIRCULAR_EVENTOS')).toBe('praca');
    expect(classificar('Layer_TELHADAO_RESTAURANTE')).toBe('cobertura');
    expect(classificar('Plane12')).toBe('bandeira_branca');
    expect(classificar('Cylinder03')).toBe('esquadria');
  });

  it('deixa de fora os carros, o terreno e o muro', () => {
    for (const nome of [
      'body',
      'tyre01',
      'Beetle',
      'Plane01',
      'Line02',
      'Plane02',
      'muro',
      'Box02',
    ]) {
      expect(classificar(nome)).toBeNull();
    }
  });

  it('todo material das regras existe na tabela', () => {
    for (const nome of ['Layer_X', 'Layer_VIDRO', 'testeira_auditorio', 'Plane09', 'Plane14']) {
      expect(MATERIAIS[classificar(nome)]).toBeDefined();
    }
  });
});

describe('lerObj e separarPorMaterial', () => {
  // Um prédio de 10 m × 4 m (em cm), um carro e um pedaço de bandeira longe do núcleo.
  const obj = [
    'v 0 0 0',
    'v 1000 0 0',
    'v 1000 300 400',
    'v 0 300 400',
    'v 500000 0 0',
    'v 500100 0 0',
    'v 500100 0 100',
    'g Layer_PAREDE',
    'f 1/1/1 2/2/2 3/3/3 4/4/4',
    'g body',
    'f 1 2 3',
    'g Plane10',
    'f 5 6 7',
  ].join('\n');

  it('lê os grupos e faz leque dos polígonos', () => {
    const { posicoes, grupos } = lerObj(obj);
    expect(posicoes.length).toBe(21);
    expect(grupos.get('Layer_PAREDE')).toEqual([0, 1, 2, 0, 2, 3]);
    expect(grupos.get('body')).toEqual([0, 1, 2]);
  });

  it('centra o núcleo, passa para metros e corta o que está fora', () => {
    const { materiais, tamanho, fora } = separarPorMaterial(lerObj(obj), {
      escala: 0.01,
      folga: 2,
    });
    expect(tamanho).toEqual([10, 3, 4]);
    expect(fora).toBe(1); // o pedaço de bandeira a 5 km
    expect(materiais.has('bandeira_amarela')).toBe(false);
    const parede = materiais.get('concreto');
    expect(parede.length).toBe(18);
    // O primeiro vértice (0, 0, 0) vai para (−5, 0, −2): o centro da caixa na origem.
    expect([...parede.slice(0, 3)]).toEqual([-5, 0, -2]);
    // A placa de asfalto do chão, 2 m além do núcleo, logo abaixo de y = 0.
    const asfalto = materiais.get('asfalto');
    expect(asfalto.length).toBe(18);
    expect(asfalto[0]).toBeCloseTo(-7);
    expect(asfalto[1]).toBeCloseTo(-0.03);
  });
});

describe('tracarAcesso', () => {
  // Uma rua norte-sul de 10 m (x de -5 a 5) e um lote em x 60..80, z 30..50.
  const isRoad = (x) => x >= -5 && x <= 5;
  const lotAt = (x, z) => (x >= 60 && x <= 80 && z >= 30 && z <= 50 ? 0 : -1);

  it('começa 1 m antes da borda da rua e vai até a entrada', () => {
    const p = tracarAcesso([0, 0], [100, 0], 24, { isRoad, lotAt });
    expect(p.erro).toBeUndefined();
    expect(p.de[0]).toBeCloseTo(4.5, 1);
    expect(p.de[1]).toBe(0);
    expect(p.ate).toEqual([100, 0]);
    expect(p.comprimento).toBeCloseTo(95.5, 1);
  });

  it('recusa o início fora da rua, a pista curta e a que passa por lote', () => {
    expect(tracarAcesso([20, 0], [100, 0], 24, { isRoad }).erro).toMatch(/asfalto da rua/);
    expect(tracarAcesso([0, 0], [10, 0], 24, { isRoad }).erro).toMatch(/20 m/);
    expect(tracarAcesso([0, 40], [100, 40], 24, { isRoad, lotAt }).erro).toMatch(/lote/);
  });

  it('recusa a pista que cruza outra rua', () => {
    const duas = (x) => (x >= -5 && x <= 5) || (x >= 50 && x <= 58);
    expect(tracarAcesso([0, 0], [100, 0], 24, { isRoad: duas }).erro).toMatch(/outra rua/);
  });
});
