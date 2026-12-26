import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { copiarCena } from '../src/projeto/render.js';

/** Um cartão de folha com a normal da copa (para cima) e a cor de três números, como o montarCasa entrega. */
function folha() {
  const g = new THREE.BufferGeometry();
  const por = (nome, v) =>
    g.setAttribute(nome, new THREE.BufferAttribute(new Float32Array(v), v.length / 3));
  por('position', [0, 0, 0, 1, 0, 0, 0, 1, 0]);
  por('normal', [0, 1, 0, 0, 1, 0, 0, 1, 0]);
  por('color', [0.5, 0.6, 0.7, 0.5, 0.6, 0.7, 0.5, 0.6, 0.7]);
  por('vento', [0, 0, 0, 0, 0, 0, 0, 0, 0]);
  return new THREE.Mesh(g, new THREE.MeshStandardMaterial());
}

describe('a folhagem na cena do render', () => {
  it('leva a normal da folha e a cor com opacidade, sem mexer na do editor', () => {
    const original = folha();
    const { geometry } = copiarCena([original]).children[0];
    expect([...geometry.getAttribute('normal').array].slice(0, 3)).toEqual([0, 0, 1]);
    const cor = geometry.getAttribute('color');
    expect(cor.itemSize).toBe(4);
    for (let i = 0; i < 3; i++) expect(cor.getW(i)).toBe(1);
    expect(cor.getX(2)).toBeCloseTo(0.5);
    expect(original.geometry.getAttribute('color').itemSize).toBe(3);
    expect(original.geometry.getAttribute('normal').getY(0)).toBe(1);
  });
});
