import * as THREE from 'three';
import { describe, expect, it } from 'vitest';

import { andarCelula, criarMarca, posicionar } from '../src/projeto/selecao.js';

const casa = { andares: 3, vaosDo: (l) => (l === 'frente' || l === 'fundos' ? 4 : 3) };

describe('editor de projetos: seleção', () => {
  it('a marca fica de frente para a normal da face, mesmo dentro do grupo espelhado do jogo', () => {
    const espelho = new THREE.Group();
    espelho.scale.z = -1;
    const marca = criarMarca({ cor: 0x19d9ff, preenchimento: 0.2, espessura: 0.1 });
    espelho.add(marca);
    for (const normal of [
      new THREE.Vector3(0, 0, -1),
      new THREE.Vector3(1, 0, 0),
      new THREE.Vector3(-1, 0, 0),
    ]) {
      posicionar(marca, { centro: new THREE.Vector3(1, 2, 3), normal, largura: 3, altura: 3 });
      const z = new THREE.Vector3(0, 0, 1).applyQuaternion(marca.quaternion);
      const y = new THREE.Vector3(0, 1, 0).applyQuaternion(marca.quaternion);
      expect(z.distanceTo(normal)).toBeLessThan(1e-6);
      expect(y.y).toBeCloseTo(1);
      expect(marca.userData.fundo.scale.x).toBe(3);
    }
  });

  it('as setas andam no andar e no vão, e viram a esquina', () => {
    expect(andarCelula({ lado: 'frente', andar: 0, vao: 1 }, 'ArrowUp', casa)).toEqual({
      lado: 'frente',
      andar: 1,
      vao: 1,
    });
    expect(andarCelula({ lado: 'frente', andar: 2, vao: 1 }, 'ArrowUp', casa).andar).toBe(2);
    expect(andarCelula({ lado: 'frente', andar: 0, vao: 0 }, 'ArrowDown', casa).andar).toBe(0);
    expect(andarCelula({ lado: 'frente', andar: 1, vao: 3 }, 'ArrowRight', casa)).toEqual({
      lado: 'direita',
      andar: 1,
      vao: 0,
    });
    expect(andarCelula({ lado: 'frente', andar: 1, vao: 0 }, 'ArrowLeft', casa)).toEqual({
      lado: 'esquerda',
      andar: 1,
      vao: 2,
    });
  });
});
