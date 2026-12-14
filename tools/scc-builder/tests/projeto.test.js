import * as THREE from 'three';
import { describe, expect, it } from 'vitest';

import { aplicarKit, opcoes } from '../src/projeto/kit.js';
import { acertar, montar, retangulo } from '../src/projeto/montador.js';
import {
  aparar,
  cantosDaPlanta,
  copiarDaGaleria,
  escreverProjeto,
  LADOS,
  lerProjeto,
  novoProjeto,
  porCelula,
  vaosDo,
} from '../src/projeto/projeto.js';

/** O projeto pronto T2 do world (kit 2026.12.1), como vem em building-kit.presets. */
const t2 = {
  formato: 'scc.projeto/v1',
  kit: '2026.12.1',
  planta: { vaos_largura: 4, vaos_profundidade: 3, x: 0, z: 0, rotacao: 0 },
  andares: 1,
  estilo: { parede: 'reboco_branco', moldura: 'esquadria_preta', cobertura: 'telha_cinza' },
  terreo: { tipo: 'residencial' },
  cobertura: { tipo: 'duas_aguas' },
  fachadas: {
    frente: [
      { andar: 0, vao: 0, peca: 'garagem' },
      {
        andar: 0,
        vao: 1,
        peca: 'porta_madeira',
        extra: 'toldo_lona',
        material_extra: 'lona_verde',
      },
      { andar: 0, vao: 2, peca: 'janela_dupla', extra: 'floreira' },
    ],
    fundos: [{ andar: 0, vao: 1, peca: 'janela_simples' }],
    esquerda: [],
    direita: [],
  },
};

describe('editor de projetos: o JSON', () => {
  it('lê e escreve o mesmo projeto que o world', () => {
    expect(escreverProjeto(lerProjeto(t2))).toEqual(t2);
  });

  it('apara as células fora do prédio e troca célula vazia pela parede padrão', () => {
    const p = lerProjeto(t2);
    p.vaosLargura = 2;
    aparar(p);
    expect(p.fachadas.frente.map((c) => c.vao)).toEqual([0, 1]);
    porCelula(p, 'frente', { andar: 0, vao: 0, peca: null, extra: null });
    expect(p.fachadas.frente.map((c) => c.vao)).toEqual([1]);
  });

  it('os cantos da planta são os do world (footprintCorners)', () => {
    const p = lerProjeto({
      ...t2,
      planta: { vaos_largura: 2, vaos_profundidade: 1, x: 0, z: 0, rotacao: 90 },
    });
    const [a, b] = cantosDaPlanta(p);
    expect(a[0]).toBeCloseTo(1.5);
    expect(a[1]).toBeCloseTo(-3);
    expect(b[0]).toBeCloseTo(1.5);
    expect(b[1]).toBeCloseTo(3);
  });
});

describe('editor de projetos: a galeria', () => {
  it('copiar da galeria leva a forma e as peças, e fica na posição do projeto atual', () => {
    const atual = { ...novoProjeto(), x: 12.5, z: -3, rotacao: 30 };
    const outro = escreverProjeto({
      ...novoProjeto(),
      x: 900,
      z: 400,
      rotacao: 90,
      andares: 3,
      vaosLargura: 5,
      parede: 'tijolo',
    });
    const p = copiarDaGaleria(atual, outro);
    expect(p).toMatchObject({
      x: 12.5,
      z: -3,
      rotacao: 30,
      andares: 3,
      vaosLargura: 5,
      parede: 'tijolo',
    });
    expect(copiarDaGaleria(atual, { formato: 'outro' })).toBeNull();
  });
});

describe('editor de projetos: o montador', () => {
  it('monta a casa com uma malha por material', () => {
    const r = montar(lerProjeto(t2));
    expect(r.largura).toBe(12);
    expect(r.profundidade).toBe(9);
    expect(r.altura).toBeCloseTo(6);
    expect(r.triangulos).toBeGreaterThan(300);
    expect(r.grupo.children.map((m) => m.name)).toEqual(
      expect.arrayContaining(['reboco_branco', 'telha_cinza', 'esquadria_preta'])
    );
    // A porta da frente (vão 1) fica na fachada da frente.
    expect(r.portaLocal.z).toBeCloseTo(-4.5);
  });

  it('na cena do editor, a planta cai onde o world confere', () => {
    // A cena: o grupo do jogo espelha o z; a casa fica em (−(x − cx), 0, z − cz) e gira `rotacao` graus em y.
    for (const rotacao of [0, 30, 90, 217.5]) {
      const p = lerProjeto({ ...t2, planta: { ...t2.planta, x: 105, z: -42, rotacao } });
      const centro = [100, -40];
      const jogo = new THREE.Group();
      jogo.scale.z = -1;
      const raiz = new THREE.Group();
      jogo.add(raiz);
      raiz.position.set(-(p.x - centro[0]), 0, p.z - centro[1]);
      raiz.rotation.y = (p.rotacao * Math.PI) / 180;
      jogo.updateMatrixWorld(true);
      const w = 6;
      const d = 4.5;
      const locais = [
        [w, -d],
        [-w, -d],
        [-w, d],
        [w, d],
      ]; // local x = −a: os cantos u−v−, u+v−, u+v+, u−v+
      const esperado = cantosDaPlanta(p);
      locais.forEach(([lx, lz], i) => {
        const q = raiz.localToWorld(new THREE.Vector3(lx, 0, lz));
        // Da cena de volta à web: x = cx − X; z = cz − Z (o grupo espelhou o z).
        expect(centro[0] - q.x).toBeCloseTo(esperado[i][0], 4);
        expect(centro[1] - q.z).toBeCloseTo(esperado[i][1], 4);
      });
    }
  });

  it('o clique acerta a célula certa em todas as fachadas', () => {
    const p = lerProjeto({ ...t2, andares: 2 });
    for (const lado of LADOS)
      for (let andar = 0; andar < 2; andar++)
        for (let vao = 0; vao < vaosDo(p, lado); vao++) {
          const r = retangulo(p, lado, andar, vao);
          const origem = r.centro
            .clone()
            .addScaledVector(r.normal, 10)
            .add(new THREE.Vector3(0, 0.3, 0));
          expect(acertar(p, new THREE.Ray(origem, r.normal.clone().negate()))).toEqual({
            lado,
            andar,
            vao,
          });
        }
  });
});

describe('editor de projetos: o kit', () => {
  it('filtra as peças pela zona e pelo andar', () => {
    aplicarKit({
      kit: {
        pieces: [
          { id: 'parede_lisa', slot: 'fachada', zones: ['residential', 'commercial'] },
          { id: 'sacada', slot: 'fachada', zones: ['residential'], min_floor: 1 },
          { id: 'vitrine', slot: 'terreo', zones: ['commercial'] },
        ],
      },
    });
    expect(opcoes('fachada', 'residential', 0).map((p) => p.id)).toEqual(['parede_lisa']);
    expect(opcoes('fachada', 'residential', 1).map((p) => p.id)).toEqual(['parede_lisa', 'sacada']);
    expect(opcoes('fachada', 'commercial', 0).map((p) => p.id)).toEqual(['parede_lisa', 'vitrine']);
    expect(opcoes('fachada', 'commercial', 1).map((p) => p.id)).toEqual(['parede_lisa']);
  });
});
