/**
 * O lote desenhado em volta da casa: o chão do terreno, as linhas das divisas (a da frente em outra cor), a linha do
 * recuo e a marca em volta das peças que não cabem. Tudo em metros, no sistema da casa.
 */
import * as THREE from 'three';

import { ocupa } from './lote.js';
import { alturaDo } from './pecas3d.js';

const CORES = {
  frente: 0x00a8c8,
  divisa: 0xff7a1a,
  recuo: 0xffffff,
  fora: 0xe02424,
  chao: 0x86a863,
};
const material = (cor, mais = {}) => new THREE.MeshBasicMaterial({ color: cor, ...mais });

/** Uma faixa no chão, de `a` a `b`: a linha do WebGL teria sempre 1 pixel, e some de longe. */
function faixa(a, b, largura, y, cor) {
  const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
  const m = new THREE.Mesh(new THREE.BoxGeometry(l + largura, 0.04, largura), material(cor));
  m.position.set((a[0] + b[0]) / 2, y, (a[1] + b[1]) / 2);
  m.rotation.y = -Math.atan2(b[1] - a[1], b[0] - a[0]);
  return m;
}

/** A linha tracejada do recuo: cada lado do lote entra para dentro, até encontrar o vizinho. */
function recuo(ls, frente, regras) {
  const entrou = ls.map((l, i) => {
    const d = i === frente ? regras.frente : regras.lado;
    return { p: [l.a[0] - l.n[0] * d, l.a[1] - l.n[1] * d], u: [l.b[0] - l.a[0], l.b[1] - l.a[1]] };
  });
  const canto = (r, s) => {
    const det = r.u[0] * s.u[1] - r.u[1] * s.u[0];
    if (Math.abs(det) < 1e-6) return s.p;
    const t = ((s.p[0] - r.p[0]) * s.u[1] - (s.p[1] - r.p[1]) * s.u[0]) / det;
    return [r.p[0] + r.u[0] * t, r.p[1] + r.u[1] * t];
  };
  const pontos = entrou.map((r, i) => canto(entrou.at(i - 1), r));
  const g = new THREE.BufferGeometry().setFromPoints(
    [...pontos, pontos[0]].map(([x, z]) => new THREE.Vector3(x, 0.07, z))
  );
  const linha = new THREE.Line(
    g,
    new THREE.LineDashedMaterial({ color: CORES.recuo, dashSize: 0.6, gapSize: 0.4 })
  );
  linha.computeLineDistances();
  return linha;
}

export function desenharLote(ls, frente, regras) {
  const grupo = new THREE.Group();
  grupo.name = 'Lote';
  const forma = new THREE.Shape(ls.map(({ a }) => new THREE.Vector2(a[0], -a[1])));
  const chao = new THREE.Mesh(
    new THREE.ShapeGeometry(forma).rotateX(-Math.PI / 2),
    new THREE.MeshStandardMaterial({ color: CORES.chao, roughness: 1 })
  );
  chao.position.y = 0.01;
  chao.receiveShadow = true;
  grupo.add(chao, recuo(ls, frente, regras));
  ls.forEach((l, i) => {
    grupo.add(faixa(l.a, l.b, 0.16, 0.03, i === frente ? CORES.frente : CORES.divisa));
    const marco = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.5, 0.3), material(CORES.divisa));
    marco.position.set(l.a[0], 0.25, l.a[1]);
    grupo.add(marco);
  });
  return grupo;
}

/** O contorno, no piso de cada andar, das peças que estão fora do lote (vermelho) ou passam do recuo (laranja). */
export function desenharErros({ fora, recuo: noRecuo }) {
  const grupo = new THREE.Group();
  for (const [pecas, cor] of [
    [fora, CORES.fora],
    [noRecuo, CORES.divisa],
  ]) {
    const pontos = pecas.flatMap((o) => {
      const [x0, z0, x1, z1] = ocupa(o);
      const y = alturaDo(o.a) + 0.05;
      const q = [
        [x0, z0],
        [x1, z0],
        [x1, z1],
        [x0, z1],
      ].map(([x, z]) => new THREE.Vector3(x, y, z));
      return q.flatMap((p, i) => [p, q[(i + 1) % 4]]);
    });
    if (!pontos.length) continue;
    const linhas = new THREE.LineSegments(
      new THREE.BufferGeometry().setFromPoints(pontos),
      new THREE.LineBasicMaterial({ color: cor, depthTest: false })
    );
    linhas.renderOrder = 5;
    grupo.add(linhas);
  }
  return grupo;
}

export function descartar(grupo) {
  grupo?.removeFromParent();
  grupo?.traverse((o) => {
    o.geometry?.dispose();
    o.material?.dispose();
  });
}
