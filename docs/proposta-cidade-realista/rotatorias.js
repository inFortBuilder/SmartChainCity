// Rotatórias nos finais de rua sem saída (docs/desenvolvimento/street-view.md, "Rotatórias").
//
// A lista vem de `rotatorias.json` (tools/scc-builder/bin/city-roundabouts.js), ao lado do cidade.glb: o grafo das
// ruas rodado na cidade inteira acha cada fim de rua de 6 m ou mais e põe ali uma rotatória, com o centro um
// pouco além do fim da rua. Cada uma é:
// - um disco de asfalto (o anel por onde os carros dão a volta), 4 cm acima da rua, por cima da fita do kit;
// - a ilha do meio: um canteiro de 17 cm com guia de concreto e grama em cima;
// - coqueiros na ilha (1 a 3, pelo tamanho dela), com o tronco curvo, as folhas caídas e os cocos.
// Tudo instanciado: os discos e as ilhas da cidade inteira de uma vez; os coqueiros só perto da câmera (os
// 600 mais perto, a até 700 m), refeitos quando a câmera anda 40 m.
//
// No street view, a forma das ruas (ruas-grafo.js, `roadShape`) inclui o anel e tira a ilha: a calçada e a
// guia contornam os dois. Os carros dão a volta na ilha (vias.js, `connector` com o anel).
//
// PREMISSAS: coqueiro de 6 a 9 m, tronco curvo até 0,6 m para o lado; ilha com 1 coqueiro até 3,5 m de raio,
// 2 até 5 m e 3 acima disso.

export const ROUNDABOUT = { disc: 0.04, island: 0.17, palmsMax: 600, palmsRadius: 700, refreshAt: 40, mapLift: 1.8 };

/** Sorteio fixo de 0 a 1 por número inteiro (a mesma rotatória sempre dá os mesmos coqueiros). */
const hash = (n) => {
  let h = Math.imul(n | 0, 2654435761) >>> 0;
  h = Math.imul(h ^ (h >>> 15), 2246822507) >>> 0;
  return ((h ^ (h >>> 13)) >>> 0) / 4294967296;
};

/** Onde vão os coqueiros de uma rotatória (no mundo): {x, z, height, yaw, lean}. */
export function palmsOf(rb, i) {
  const n = rb.r >= 5 ? 3 : rb.r >= 3.5 ? 2 : 1;
  const out = [];
  for (let k = 0; k < n; k++) {
    const a = hash(i * 7 + k) * Math.PI * 2 + (k * Math.PI * 2) / n;
    const d = n === 1 ? 0 : rb.r * 0.45;
    out.push({ x: rb.x + Math.sin(a) * d, z: rb.z + Math.cos(a) * d, height: 6 + hash(i * 13 + k) * 3, yaw: hash(i * 31 + k) * Math.PI * 2 });
  }
  return out;
}

/** O anel da rotatória perto de (x, z), ou null: {x, z, R, r}. */
export function roundaboutAt(list, x, z, slack = 0) {
  for (const rb of list) if (Math.hypot(x - rb.x, z - rb.z) <= rb.R + slack) return rb;
  return null;
}

export function createRoundabouts({ THREE, scene, groundY, list, mergeGeometries, opt = ROUNDABOUT }) {
  const group = new THREE.Group();
  group.name = 'rotatorias';
  scene.add(group);
  const m4 = new THREE.Matrix4(), q = new THREE.Quaternion(), p = new THREE.Vector3(), s = new THREE.Vector3(), up = new THREE.Vector3(0, 1, 0);

  // ---- Disco de asfalto e ilha (todas as rotatórias da cidade).
  const asfalto = new THREE.MeshStandardMaterial({ color: 0x3a3b3e, roughness: 0.92, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 });
  const discGeo = new THREE.CircleGeometry(1, 48).rotateX(-Math.PI / 2);
  const discs = new THREE.InstancedMesh(discGeo, asfalto, list.length);
  discs.name = 'rotatorias-asfalto';
  discs.receiveShadow = true;
  // A ilha: cilindro de altura 1 (escalado para 17 cm); grupo 0 = lado (guia), 1 = tampa (grama), 2 = fundo.
  const guia = new THREE.MeshStandardMaterial({ color: 0xc4c5c2, roughness: 0.8 });
  const grama = new THREE.MeshStandardMaterial({ color: 0x4f8a3a, roughness: 1 });
  const islandGeo = new THREE.CylinderGeometry(1, 1, 1, 40).translate(0, 0.5, 0);
  const islands = new THREE.InstancedMesh(islandGeo, [guia, grama, guia], list.length);
  islands.name = 'rotatorias-ilha';
  islands.castShadow = true;
  islands.receiveShadow = true;
  list.forEach((rb, i) => {
    m4.compose(p.set(rb.x, groundY + opt.disc, rb.z), q.identity(), s.set(rb.R, 1, rb.R));
    discs.setMatrixAt(i, m4);
    m4.compose(p.set(rb.x, groundY, rb.z), q.identity(), s.set(rb.r, opt.island, rb.r));
    islands.setMatrixAt(i, m4);
  });
  discs.instanceMatrix.needsUpdate = true;
  islands.instanceMatrix.needsUpdate = true;
  discs.computeBoundingSphere();
  islands.computeBoundingSphere();
  group.add(discs, islands);

  // ---- Coqueiro: tronco curvo (altura 1, escalado), copa (folhas e cocos) no alto.
  const LEAN = 0.6;
  const trunkGeo = new THREE.CylinderGeometry(0.11, 0.19, 1, 8, 6).translate(0, 0.5, 0);
  {
    const pos = trunkGeo.attributes.position;
    for (let i = 0; i < pos.count; i++) {
      const y = pos.getY(i);
      pos.setX(i, pos.getX(i) + LEAN * y * y); // curva: inclina mais em cima
    }
    trunkGeo.computeVertexNormals();
  }
  const trunkMat = new THREE.MeshStandardMaterial({ color: 0x8a6a48, roughness: 0.95 });
  const leafMat = new THREE.MeshStandardMaterial({ color: 0x3f7f2e, roughness: 0.85, side: THREE.DoubleSide });
  const nutMat = new THREE.MeshStandardMaterial({ color: 0x5b3a1e, roughness: 0.7 });
  /** Uma folha de coqueiro: tira que sai do centro, sobe um pouco e cai, larga no meio e fina nas pontas. */
  const frond = (yaw) => {
    const n = 10, L = 2.8;
    const verts = [], idx = [];
    for (let k = 0; k <= n; k++) {
      const t = k / n;
      const along = L * t, y = 0.45 * t - 1.25 * t * t, w = 0.42 * Math.sin(Math.PI * Math.min(1, t * 1.1));
      verts.push(along, y, -w, along, y - 0.05, w);
      if (k) idx.push((k - 1) * 2, k * 2, (k - 1) * 2 + 1, (k - 1) * 2 + 1, k * 2, k * 2 + 1);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(verts, 3));
    g.setIndex(idx);
    g.rotateZ(0.15).rotateY(yaw);
    g.computeVertexNormals();
    return g;
  };
  const leaves = [];
  for (let k = 0; k < 9; k++) leaves.push(frond((k / 9) * Math.PI * 2 + (k % 2) * 0.2));
  const crownGeo = mergeGeometries(leaves);
  const nutGeo = mergeGeometries([0, 1, 2].map((k) => new THREE.SphereGeometry(0.13, 8, 6).translate(Math.sin((k * 2 * Math.PI) / 3) * 0.16, -0.2, Math.cos((k * 2 * Math.PI) / 3) * 0.16)));
  const all = list.flatMap((rb, i) => palmsOf(rb, i));
  const max = Math.min(opt.palmsMax, all.length);
  const trunks = new THREE.InstancedMesh(trunkGeo, trunkMat, max);
  const crowns = new THREE.InstancedMesh(crownGeo, leafMat, max);
  const nuts = new THREE.InstancedMesh(nutGeo, nutMat, max);
  for (const m of [trunks, crowns, nuts]) {
    m.castShadow = true;
    m.frustumCulled = false;
    m.count = 0;
    group.add(m);
  }
  trunks.name = 'coqueiros';
  let center = null;
  const stats = { rotatorias: list.length, coqueiros: all.length, perto: 0 };

  function placePalms(cx, cz) {
    center = { x: cx, z: cz };
    const near = all
      .map((pl) => ({ pl, d: Math.hypot(pl.x - cx, pl.z - cz) }))
      .filter((o) => o.d <= opt.palmsRadius)
      .sort((a, b) => a.d - b.d)
      .slice(0, max);
    near.forEach(({ pl }, k) => {
      const base = groundY + opt.island;
      q.setFromAxisAngle(up, pl.yaw);
      m4.compose(p.set(pl.x, base, pl.z), q, s.set(1, pl.height, 1));
      trunks.setMatrixAt(k, m4);
      // O alto do tronco: a curva leva LEAN para o lado (x do tronco, girado pelo yaw).
      const tx = pl.x + Math.cos(pl.yaw) * LEAN, tz = pl.z - Math.sin(pl.yaw) * LEAN;
      m4.compose(p.set(tx, base + pl.height, tz), q, s.set(1, 1, 1));
      crowns.setMatrixAt(k, m4);
      nuts.setMatrixAt(k, m4);
    });
    for (const m of [trunks, crowns, nuts]) {
      m.count = near.length;
      m.instanceMatrix.needsUpdate = true;
    }
    stats.perto = near.length;
  }

  // Índice das ilhas em baldes de 50 m: a calçada pergunta por milhares de pontos a cada montagem.
  const CELL = 50;
  const buckets = new Map();
  for (const rb of list) {
    for (let cz = Math.floor((rb.z - rb.r) / CELL); cz <= Math.floor((rb.z + rb.r) / CELL); cz++)
      for (let cx = Math.floor((rb.x - rb.r) / CELL); cx <= Math.floor((rb.x + rb.r) / CELL); cx++) {
        const k = cz * 1e5 + cx;
        (buckets.get(k) ?? buckets.set(k, []).get(k)).push(rb);
      }
  }

  return {
    group,
    list,
    /** O ponto cai na ilha de uma rotatória? (a calçada não cobre a ilha: ela tem a guia e a grama dela) */
    isIsland(x, z) {
      const b = buckets.get(Math.floor(z / CELL) * 1e5 + Math.floor(x / CELL));
      return !!b && b.some((rb) => Math.hypot(x - rb.x, z - rb.z) <= rb.r);
    },
    /**
     * A cada quadro: os coqueiros perto do ponto que a câmera olha (ou do avatar). No mapa visto de cima
     * (`overLots`), a rotatória sobe acima da camada de lotes (que fica a 3 m, translúcida, por cima da rua).
     */
    update(target, overLots = false) {
      group.position.y = overLots ? opt.mapLift : 0;
      if (!target) return;
      if (!center || Math.hypot(target.x - center.x, target.z - center.z) > opt.refreshAt) placePalms(target.x, target.z);
    },
    debug: () => ({ ...stats }),
  };
}
