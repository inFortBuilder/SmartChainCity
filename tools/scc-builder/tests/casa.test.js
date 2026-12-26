import { describe, expect, it } from 'vitest';

import { ACABAMENTOS, GRADE, PECAS } from '../src/casa/catalogo.js';
import {
  contagem,
  copiarCasa,
  encaixar,
  encaixarParede,
  escreverCasa,
  lerCasa,
  MAX_PECAS,
  mover,
  novaCasa,
  por,
  resumo,
} from '../src/casa/casa.js';
import { MODELOS } from '../src/casa/modelos.js';
import { girar, montarCasa, pecaDoTriangulo, pecaSolta, quinas } from '../src/casa/pecas3d.js';

const peca = (p, x, z, g = 0, a = 0) => ({ p, x, z, g, a });

describe('encaixe na grade', () => {
  it('o piso vai para o meio da célula, a parede para a linha, o móvel de 10 em 10 cm', () => {
    expect(encaixar('piso', 1, 2.9)).toEqual({ x: 1.5, z: 1.5 });
    expect(encaixar('parede', 1, 2.9, 0)).toEqual({ x: 1.5, z: 3 });
    expect(encaixar('parede', 2.9, 1, 1)).toEqual({ x: 3, z: 1.5 });
    expect(encaixar('sofa', 0.31, -0.02)).toEqual({ x: 0.3, z: 0 });
  });

  it('a peça de duas células encosta nas linhas, também de lado', () => {
    expect(encaixar('piscina', 0.4, 1)).toEqual({ x: 0, z: 1.5 });
    expect(encaixar('piscina', 1, 0.4, 1)).toEqual({ x: 1.5, z: 0 });
  });

  it('a parede vai para a linha mais perto, com a face de fora para o lado sem piso', () => {
    const casa = novaCasa();
    por(casa, peca('piso', 1.5, 1.5));
    expect(encaixarParede(casa, 'parede', 1.4, 2.8, 0)).toEqual({ x: 1.5, z: 3, g: 0 });
    expect(encaixarParede(casa, 'parede', 1.4, 0.2, 0)).toEqual({ x: 1.5, z: 0, g: 2 });
    expect(encaixarParede(casa, 'parede', 2.8, 1.4, 0)).toEqual({ x: 3, z: 1.5, g: 1 });
    expect(encaixarParede(casa, 'parede', 0.2, 1.4, 0)).toEqual({ x: 0, z: 1.5, g: 3 });
  });
});

describe('a casa', () => {
  it('a parede nova troca a que estava na mesma linha, e as duas do canto convivem', () => {
    const casa = novaCasa();
    por(casa, peca('parede', 1.5, 0));
    por(casa, peca('parede_porta', 1.5, 0, 2));
    por(casa, peca('parede', 0, 1.5, 1));
    expect(casa.pecas.map((o) => o.p)).toEqual(['parede_porta', 'parede']);
  });

  it('mover para fora do terreno não muda nada', () => {
    const casa = novaCasa();
    const sofa = por(casa, peca('sofa', 0, 0));
    expect(mover(casa, sofa, { x: 99 })).toBeNull();
    expect(casa.pecas).toEqual([sofa]);
    expect(mover(casa, sofa, { x: 2, g: 1 })).toMatchObject({ x: 2, g: 1 });
    expect(casa.pecas).toHaveLength(1);
  });

  it('soma o valor por grupo, a área e o aluguel de 0,3% por dia', () => {
    const casa = novaCasa();
    por(casa, peca('piso', 1.5, 1.5));
    por(casa, peca('parede', 1.5, 0));
    por(casa, peca('cama_casal', 1, 1));
    por(casa, peca('arvore', 9, 9));
    const r = resumo(casa);
    expect(r).toMatchObject({ estrutura: 171, moveis: 250, externo: 80, total: 501, area: 9 });
    expect(r).toMatchObject({ camas: 1, andares: 1, aluguelDia: 2, donoEm30Dias: 54 });
    expect(contagem(casa)[0]).toMatchObject({ quantas: 1, total: 250 });
    expect(resumo(novaCasa()).aluguelDia).toBe(0);
  });

  it('vai e volta pelo arquivo, e o que não serve fica de fora', () => {
    const casa = MODELOS[0].casa;
    expect(copiarCasa(casa)).toEqual(casa);
    expect(lerCasa({ formato: 'scc.projeto/v1', pecas: [] })).toBeNull();
    const j = escreverCasa(novaCasa());
    j.cores.parede = 'nenhuma';
    j.pecas = [
      null,
      peca('nada', 0, 0),
      peca('sofa', 'x', 0),
      peca('sofa', 0, 0, 0, 9),
      peca('sofa', 1, 1),
    ];
    const lida = lerCasa(j);
    expect(lida.pecas).toEqual([peca('sofa', 1, 1)]);
    expect(lida.cores.parede).toBe(ACABAMENTOS.parede[0].id);
  });

  it('para no limite de peças', () => {
    const casa = novaCasa();
    casa.pecas = Array.from({ length: MAX_PECAS }, (_, i) => peca('sofa', i, 0));
    expect(por(casa, peca('tv', 0, 5))).toBeNull();
  });
});

describe('as peças em 3D', () => {
  it('toda peça do catálogo tem preço inteiro e desenho, dentro da medida dela', () => {
    for (const p of PECAS.values()) {
      expect(Number.isInteger(p.preco) && p.preco > 0, p.id).toBe(true);
      const g = pecaSolta(p.id, novaCasa().cores).geometry;
      expect(g.getAttribute('position').count, p.id).toBeGreaterThan(0);
      expect(g.getAttribute('position').array.every(Number.isFinite), p.id).toBe(true);
      if (p.encaixe !== 'livre' || /^(arvore|palmeira)/.test(p.id)) continue; // a copa passa do lugar do tronco
      const { min, max } = g.boundingBox;
      expect(max.x - min.x, `${p.id} largura`).toBeLessThanOrEqual(p.medida[0] + 0.21);
      expect(max.z - min.z, `${p.id} fundo`).toBeLessThanOrEqual(p.medida[1] + 0.21);
    }
  });

  it('a casa junta as peças por material, e o triângulo diz de qual peça ele é', () => {
    const casa = novaCasa();
    por(casa, peca('piso', 1.5, 1.5));
    const outro = por(casa, peca('piso', 4.5, 1.5));
    const g = montarCasa(casa);
    expect(g.children).toHaveLength(2);
    const malha = g.children[0];
    expect(pecaDoTriangulo(malha, 12)).toBe(outro);
  });

  it('duas paredes em ângulo ganham um montante, duas em linha não', () => {
    const canto = quinas([
      peca('parede', 1.5, 0),
      peca('parede', 0, 1.5, 3),
      peca('parede', 4.5, 0),
    ]);
    expect(canto).toHaveLength(1);
    expect(canto[0]).toMatchObject({ x: 0, z: 0 });
  });
});

// ------------------------------------------------------------------ os modelos prontos

/** O retângulo no chão, encolhido 2 cm para encostar não contar como atravessar. */
function planta({ x, z, g }, [l, f], [dx, dz] = [0, 0]) {
  const [cx, cz] = girar([dx, dz], g);
  const [w, h] = g % 2 ? [f, l] : [l, f];
  const s = 0.02;
  return [x + cx - w / 2 + s, x + cx + w / 2 - s, z + cz - h / 2 + s, z + cz + h / 2 - s];
}
const cruza = (a, b) => a[0] < b[1] && b[0] < a[1] && a[2] < b[3] && b[2] < a[3];

/** O que ocupa o chão sem atrapalhar: tapete, armário de parede. */
const SEM_VOLUME = new Set(['tapete', 'armario_alto', 'chamine', 'degraus']);
const LARGURA_DO_VAO = {
  parede_porta: 0.95,
  parede_porta_vidro: 1.8,
  interna_porta: 0.85,
  interna_vao: 1.8,
};

describe.each(MODELOS.map((m) => [m.id, m]))('modelo %s', (_, { casa }) => {
  const moveis = casa.pecas.filter(
    (o) => PECAS.get(o.p).encaixe === 'livre' && !SEM_VOLUME.has(o.p)
  );
  const nome = (o) => `${o.p} (${o.x}, ${o.z}, andar ${o.a})`;

  it('nenhum móvel atravessa outro', () => {
    const ruins = [];
    moveis.forEach((a, i) => {
      for (const b of moveis.slice(i + 1))
        if (
          a.a === b.a &&
          cruza(planta(a, PECAS.get(a.p).medida), planta(b, PECAS.get(b.p).medida)) &&
          !(a.p === 'mesa_centro' || b.p === 'mesa_centro')
        )
          ruins.push(`${nome(a)} × ${nome(b)}`);
    });
    expect(ruins).toEqual([]);
  });

  it('nenhum móvel atravessa parede nem tapa porta', () => {
    const ruins = [];
    for (const o of casa.pecas.filter((x) => /^(parede|interna)/.test(x.p))) {
      const parede = planta(o, [GRADE, o.p.startsWith('interna') ? 0.12 : 0.2]);
      const vao = LARGURA_DO_VAO[o.p];
      const passagem = vao && planta(o, [vao, 1.2]);
      for (const m of moveis) {
        if (m.a !== o.a) continue;
        const r = planta(m, PECAS.get(m.p).medida);
        if (cruza(r, parede)) ruins.push(`${nome(m)} atravessa ${nome(o)}`);
        else if (passagem && cruza(r, passagem)) ruins.push(`${nome(m)} tapa ${nome(o)}`);
      }
    }
    expect(ruins).toEqual([]);
  });

  it('tem cama, banheiro, porta de entrada e teto em cima de cada piso', () => {
    const r = resumo(casa);
    expect(r.camas).toBeGreaterThan(0);
    expect(r.banheiros).toBeGreaterThan(0);
    expect(casa.pecas.some((o) => o.p === 'parede_porta')).toBe(true);
    const cobertura = new Set(
      casa.pecas
        .filter((o) => ['telhado', 'laje', 'piso'].includes(o.p))
        .map((o) => `${o.x}/${o.z}/${o.a}`)
    );
    const abertos = casa.pecas
      .filter((o) => o.p === 'piso' && !cobertura.has(`${o.x}/${o.z}/${o.a + 1}`))
      .map(nome);
    // No sobrado, a escada passa pelo vão do piso de cima, que o telhado cobre um andar acima.
    const escadas = casa.pecas.filter((o) => o.p === 'escada').length;
    expect(abertos).toHaveLength(escadas);
  });

  it('a escada não atravessa forro nem piso', () => {
    const escadas = casa.pecas.filter((o) => o.p === 'escada');
    const tampas = casa.pecas.filter((o) => o.p === 'forro' || o.p === 'piso');
    const ruins = escadas.flatMap((e) =>
      tampas
        .filter((o) => o.a === (o.p === 'piso' ? e.a + 1 : e.a))
        .filter((o) => cruza(planta(e, PECAS.get('escada').medida), planta(o, [GRADE, GRADE])))
        .map(nome)
    );
    expect(ruins).toEqual([]);
  });
});

it('os modelos vão do menor valor ao maior', () => {
  const valores = MODELOS.map((m) => resumo(m.casa).total);
  expect(valores).toEqual([...valores].sort((a, b) => a - b));
});
