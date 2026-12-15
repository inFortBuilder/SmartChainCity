import { beforeEach, describe, expect, it } from 'vitest';

import { amostraDo, CAMPO_PREDIO, GRUPOS, itensDo } from '../src/projeto/biblioteca.js';
import { aplicarKit } from '../src/projeto/kit.js';
import { celulaEm } from '../src/projeto/projeto.js';

const pronto = (vaos, terreo = 'residencial') => ({
  formato: 'scc.projeto/v1',
  kit: '2026.12.1',
  planta: { vaos_largura: vaos, vaos_profundidade: vaos, x: 0, z: 0, rotacao: 0 },
  andares: 1,
  estilo: { parede: 'reboco_creme', moldura: 'esquadria_branca', cobertura: 'telha_ceramica' },
  terreo: { tipo: terreo },
  cobertura: { tipo: 'duas_aguas' },
  fachadas: { frente: [], fundos: [], esquerda: [], direita: [] },
});

beforeEach(() =>
  aplicarKit({
    kit: {
      pieces: [
        { id: 'parede_lisa', slot: 'fachada', zones: ['residential', 'mixed'] },
        { id: 'janela_dupla', slot: 'fachada', zones: ['residential', 'mixed'], cost_cents: 6000 },
        { id: 'sacada', slot: 'fachada', zones: ['residential', 'mixed'], min_floor: 1 },
        { id: 'porta_madeira', slot: 'terreo', zones: ['residential', 'mixed'] },
        { id: 'vitrine', slot: 'terreo', zones: ['mixed'] },
        { id: 'floreira', slot: 'extra', zones: ['residential', 'mixed'] },
        { id: 'quatro_aguas', slot: 'cobertura', zones: ['residential', 'mixed'] },
      ],
      materials: [
        { id: 'tijolo_aparente', slot: 'parede' },
        { id: 'esquadria_preta', slot: 'esquadria' },
        { id: 'telha_cinza', slot: 'cobertura' },
      ],
    },
    presets: { t1: pronto(3), loja: pronto(4, 'comercial') },
  })
);

describe('editor de projetos: a biblioteca', () => {
  it('cada aba tem um alvo, e as do prédio sabem o campo que trocam', () => {
    for (const g of GRUPOS) expect(['celula', 'predio', 'projeto']).toContain(g.alvo);
    for (const g of GRUPOS.filter((x) => x.alvo === 'predio'))
      expect(CAMPO_PREDIO[g.id]).toBeTruthy();
  });

  it('bloqueia pela zona, pelo térreo e pelo andar mínimo, com o motivo', () => {
    const terreoNoAndar1 = itensDo('terreo', { zona: 'mixed', andar: 1 });
    expect(terreoNoAndar1.every((i) => !i.permitido && i.motivo === 'terreo')).toBe(true);
    const vitrineNaCasa = itensDo('terreo', { zona: 'residential', andar: 0 }).find(
      (i) => i.id === 'vitrine'
    );
    expect(vitrineNaCasa).toMatchObject({ permitido: false, motivo: 'zona' });
    const sacada = (andar) =>
      itensDo('fachada', { zona: 'residential', andar }).find((i) => i.id === 'sacada');
    expect(sacada(0)).toMatchObject({ permitido: false, motivo: 'andar' });
    expect(sacada(1).permitido).toBe(true);
    expect(itensDo('fachada', { zona: 'residential', andar: 0 })[1].custoCentavos).toBe(6000);
  });

  it('os materiais vão no prédio; a loja pronta só nas zonas de comércio', () => {
    expect(itensDo('esquadria', { zona: 'residential', andar: 0 }).map((i) => i.id)).toEqual([
      'esquadria_preta',
    ]);
    expect(itensDo('telha', { zona: 'residential', andar: 0 }).map((i) => i.id)).toEqual([
      'telha_cinza',
    ]);
    const prontos = (zona) =>
      Object.fromEntries(itensDo('pronto', { zona, andar: 0 }).map((i) => [i.id, i.permitido]));
    expect(prontos('residential')).toEqual({ t1: true, loja: false });
    expect(prontos('mixed')).toEqual({ t1: true, loja: true });
  });

  it('a amostra mostra o item: a peça na frente, a sacada no 1º andar, o material no prédio', () => {
    const janela = amostraDo({ grupo: 'fachada', id: 'janela_dupla' });
    expect(janela.vaosLargura).toBe(1);
    expect(celulaEm(janela, 'frente', 0, 0).peca).toBe('janela_dupla');
    const sacada = amostraDo({ grupo: 'fachada', id: 'sacada' });
    expect(sacada.andares).toBe(2);
    expect(celulaEm(sacada, 'frente', 1, 0).peca).toBe('sacada');
    expect(amostraDo({ grupo: 'terreo', id: 'vitrine' }).terreo).toBe('comercial');
    expect(celulaEm(amostraDo({ grupo: 'extra', id: 'floreira' }), 'frente', 0, 0).extra).toBe(
      'floreira'
    );
    expect(amostraDo({ grupo: 'parede', id: 'tijolo_aparente' }).parede).toBe('tijolo_aparente');
    expect(amostraDo({ grupo: 'esquadria', id: 'esquadria_preta' }).moldura).toBe(
      'esquadria_preta'
    );
    expect(amostraDo({ grupo: 'cobertura', id: 'quatro_aguas' }).cobertura).toBe('quatro_aguas');
    expect(amostraDo({ grupo: 'pronto', id: 'loja' }).vaosLargura).toBe(4);
  });
});
