// Biblioteca de imóveis: as casas dos jogadores desenhadas nos lotes, no street view (mundo aberto,
// docs/desenvolvimento/mundo-aberto-terceira-pessoa.md).
//
// - O modelo de cada tipo vem de `.local/imoveis/<código>/<código>.glb`, preparado pelo SCC Builder
//   (tools/scc-builder/bin/house-pack.js: malha simplificada, texturas em WebP, metros, chão em y = 0, frente em +z,
//   meshopt). Os modelos ficam fora do git (licença não confirmada); sem o arquivo, a casa não aparece.
// - A lista dos imóveis vem do world, por bairro (GET /v1/world/cities/:code/districts/:order/properties): o tipo, o
//   nível e se está pronto. O bairro é o do lote mais perto do avatar; troca quando o avatar muda de bairro.
// - Cada casa fica na frente do lote (a 4 m da divisa da frente, o recuo da zona residencial), com a frente virada
//   para a rua mais perto, na altura do meio-fio. Se o lote é pequeno, a casa encolhe para caber (até 80% do lote).
//   Em obra: um tapume laranja no lugar.
// - A casa segura o avatar e a câmera (entra nos `blockers` do street view).
// - Navegação: um caminho de entrada (2,4 m de largura, de concreto) vai da rua até a porta, e dá para andar nele
//   (o clique para andar também usa). Perto da porta (3,5 m), aparece "E Entrar"; o E (ou o botão) chama a visita
//   do jogo (quem entra é o dono, o morador e os convidados; o servidor decide).
//
// PREMISSAS: casas a até 250 m do avatar; a lista do bairro é refeita a cada 60 s; recuo de 4 m; a porta fica 1,2 m
// à frente da fachada; caminho de 2,4 m.

export const HOUSES = { radius: 250, refreshS: 60, fill: 0.8, door: 1.2, reach: 3.5, curb: 0.15, setback: 4, path: 2.4 };

/** Tipo do imóvel → modelo da biblioteca. T2 e T3 usam o da T1 até terem o próprio. */
export const LIBRARY = {
  t1: { model: 'house-t1', label: 'Casa T1' },
  t2: { model: 'house-t1', label: 'Casa T2', provisional: 'modelo da T1 até a T2 ter o próprio' },
  t3: { model: 'house-t1', label: 'Casa T3', provisional: 'modelo da T1 até a T3 ter o próprio' },
};
export const modelUrl = (code) => `../../.local/imoveis/${code}/${code}.glb`;

/**
 * Onde e como a casa fica no lote: o centro, o rumo (a frente, +z do modelo, virada para `road`) e a escala para
 * caber (`size` = {width (x), depth (z)} do modelo). `ring` são os vértices do lote ([x, z]).
 */
export function placeOnLot(ring, road, size, o = HOUSES) {
  const c = ring.reduce((a, [x, z]) => [a[0] + x / ring.length, a[1] + z / ring.length], [0, 0]);
  const h = road ? Math.atan2(road.x - c[0], road.z - c[1]) : 0;
  // Medidas do lote nos eixos da casa: frente (f) e lado (p).
  const f = [Math.sin(h), Math.cos(h)], p = [Math.cos(h), -Math.sin(h)];
  const along = (v) => ring.map(([x, z]) => (x - c[0]) * v[0] + (z - c[1]) * v[1]);
  const span = (v) => Math.max(...along(v)) - Math.min(...along(v));
  const scale = Math.min(1, (o.fill * span(p)) / size.width, (o.fill * span(f)) / size.depth);
  // Na frente do lote: a fachada a `setback` m da divisa da frente (o ponto do lote mais para o lado da rua).
  const half = (size.depth / 2) * scale;
  const shift = Math.max(0, Math.max(...along(f)) - o.setback - half);
  const x = c[0] + f[0] * shift, z = c[1] + f[1] * shift;
  const front = half + o.door;
  return { x, z, heading: h, scale, door: { x: x + f[0] * front, z: z + f[1] * front } };
}

/** Distância do ponto ao segmento a–b. */
export function distToSegment(px, pz, a, b) {
  const dx = b.x - a.x, dz = b.z - a.z, l2 = dx * dx + dz * dz;
  const t = l2 ? Math.max(0, Math.min(1, ((px - a.x) * dx + (pz - a.z) * dz) / l2)) : 0;
  return Math.hypot(px - (a.x + dx * t), pz - (a.z + dz * t));
}

export function createHouses({ THREE, scene, streetView, loadGltf, lotRing, lotNear, districtOf, fetchDistrict, onEnter, opt = HOUSES }) {
  const group = new THREE.Group();
  group.name = 'imoveis';
  scene.add(group);
  const models = new Map(); // código → Promise<{scene, size}>
  const built = new Map(); // id do imóvel → { obj, place, prop }
  let district = null;
  let list = [];
  let listAt = 0;
  let loading = false;
  let near = null;
  const stats = { fetched: 0, made: 0, missing: [], enters: 0 };

  // Aviso "E Entrar" perto da porta.
  const prompt = document.createElement('div');
  prompt.className = 'im-prompt';
  prompt.hidden = true;
  const style = document.createElement('style');
  style.textContent = `.im-prompt { position: fixed; left: 50%; bottom: 150px; transform: translateX(-50%); z-index: 8; padding: 9px 16px; border-radius: 999px;
    background: rgba(15,23,42,.9); color: #fff; font: 600 14px system-ui, sans-serif; display: flex; gap: 10px; align-items: center; }
    .im-prompt[hidden] { display: none; }
    .im-prompt kbd { background: #fff; color: #111; border-radius: 6px; padding: 1px 7px; font: 700 13px system-ui; }
    .im-prompt button { border: 0; border-radius: 999px; background: #2563eb; color: #fff; font: 600 13px system-ui; padding: 5px 12px; cursor: pointer; }`;
  document.head.append(style);
  document.body.append(prompt);

  function model(code) {
    if (!models.has(code)) {
      models.set(
        code,
        loadGltf(modelUrl(code)).then((g) => {
          g.scene.traverse((o) => {
            if (o.isMesh) {
              o.castShadow = true;
              o.receiveShadow = true;
            }
          });
          const b = new THREE.Box3().setFromObject(g.scene);
          return { scene: g.scene, size: { width: b.max.x - b.min.x, depth: b.max.z - b.min.z, height: b.max.y - b.min.y } };
        }).catch(() => {
          stats.missing.push(code);
          return null;
        }),
      );
    }
    return models.get(code);
  }

  const tapume = new THREE.MeshStandardMaterial({ color: 0xf97316, roughness: 0.8 });
  const concreto = new THREE.MeshStandardMaterial({ color: 0xcfcac2, roughness: 0.9 });

  /** O caminho de entrada: da frente da fachada até a rua mais perto da porta. */
  function entryPath(place) {
    const f = [Math.sin(place.heading), Math.cos(place.heading)];
    const a = { x: place.door.x - f[0] * opt.door, z: place.door.z - f[1] * opt.door };
    const b = streetView.nearestRoad(place.door.x, place.door.z, 60);
    if (!b) return null;
    const len = Math.hypot(b.x - a.x, b.z - a.z);
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(opt.path, 0.04, len), concreto);
    mesh.position.set((a.x + b.x) / 2, streetView.groundY() + opt.curb + 0.01, (a.z + b.z) / 2);
    mesh.rotation.y = Math.atan2(b.x - a.x, b.z - a.z);
    mesh.receiveShadow = true;
    mesh.name = 'caminho-entrada';
    return { a, b, mesh };
  }

  async function build(prop) {
    const ring = lotRing(prop.lot_id);
    const lib = LIBRARY[prop.type];
    const c = ring.reduce((a, [x, z]) => [a[0] + x / ring.length, a[1] + z / ring.length], [0, 0]);
    const road = streetView.nearestRoad(c[0], c[1], 80);
    const y = streetView.groundY() + opt.curb;
    let obj;
    let place;
    if (prop.phase !== 'ready' || !lib) {
      // Em obra (ou tipo sem modelo): o tapume.
      place = placeOnLot(ring, road, { width: 10, depth: 10 }, opt);
      obj = new THREE.Mesh(new THREE.BoxGeometry(10 * place.scale, 2.2, 10 * place.scale).translate(0, 1.1, 0), tapume);
    } else {
      const m = await model(lib.model);
      if (!m) return null;
      place = placeOnLot(ring, road, m.size, opt);
      obj = m.scene.clone(true);
      obj.scale.setScalar(place.scale);
    }
    obj.position.set(place.x, y, place.z);
    obj.rotation.y = place.heading;
    obj.name = `imovel-${prop.id}`;
    obj.userData = { lotId: prop.lot_id, type: prop.type };
    group.add(obj);
    stats.made++;
    // O caminho da rua até a porta (só na casa pronta).
    const path = prop.phase === 'ready' && lib ? entryPath(place) : null;
    if (path) group.add(path.mesh);
    return { obj, place, prop, path };
  }

  async function refresh(a) {
    const lot = lotNear(a.x, a.z);
    const d = lot === null ? district : districtOf(lot);
    const now = performance.now();
    if (d == null || loading) return;
    if (d === district && now - listAt < opt.refreshS * 1000) return;
    loading = true;
    try {
      list = await fetchDistrict(d);
      district = d;
      listAt = now;
      stats.fetched++;
    } catch {
      listAt = now; // tenta de novo no próximo intervalo
    } finally {
      loading = false;
    }
  }

  let syncing = false;
  async function sync(a) {
    if (syncing) return;
    syncing = true;
    try {
      const want = new Map();
      for (const p of list) {
        const ring = lotRing(p.lot_id);
        // O lote ainda sem geometria (ela vem por bairro): fica para a próxima rodada.
        if (!ring?.length || ring.every(([x, z]) => x === 0 && z === 0)) continue;
        const c = ring.reduce((s, [x, z]) => [s[0] + x / ring.length, s[1] + z / ring.length], [0, 0]);
        if (Math.hypot(c[0] - a.x, c[1] - a.z) <= opt.radius) want.set(p.id, p);
      }
      for (const [id, h] of built) {
        const p = want.get(id);
        // Saiu do raio, sumiu ou mudou (ficou pronto, trocou de tipo): tira para refazer.
        if (!p || p.phase !== h.prop.phase || p.type !== h.prop.type) {
          group.remove(h.obj);
          if (h.path) group.remove(h.path.mesh);
          built.delete(id);
        }
      }
      for (const [id, p] of want) {
        if (built.has(id)) continue;
        const h = await build(p);
        if (h) built.set(id, h);
      }
    } finally {
      syncing = false;
    }
  }

  function enter() {
    if (!near) return;
    stats.enters++;
    onEnter(near.prop.lot_id);
  }

  addEventListener('keydown', (e) => {
    if (!streetView.active() || e.target.closest?.('input, textarea, select')) return;
    if (e.key.toLowerCase() === 'e' && near && !e.repeat) enter();
  });
  prompt.addEventListener('click', (e) => {
    if (e.target.closest('button')) enter();
  });

  let tick = 0;
  return {
    group,
    /** Os objetos que seguram o avatar e a câmera (street view). */
    blockers: () => [...built.values()].map((h) => h.obj),
    /** Dá para andar no caminho de entrada (street view, `extraWalkable`). */
    walkable: (x, z) => {
      for (const h of built.values()) if (h.path && distToSegment(x, z, h.path.a, h.path.b) <= opt.path / 2) return true;
      return false;
    },
    /** O caminho fica na altura do meio-fio. */
    floorAt: (x, z) => {
      for (const h of built.values()) if (h.path && distToSegment(x, z, h.path.a, h.path.b) <= opt.path / 2) return streetView.groundY() + opt.curb;
      return null;
    },
    update() {
      const on = streetView.active();
      group.visible = on;
      if (!on) {
        prompt.hidden = true;
        near = null;
        return;
      }
      const a = streetView.position();
      if (++tick % 30 === 0) {
        void refresh(a).then(() => sync(a));
      }
      // A porta mais perto, a pé (no carro ou no ônibus, não).
      near = null;
      if (!streetView.riding?.()) {
        let best = opt.reach;
        for (const h of built.values()) {
          if (h.prop.phase !== 'ready') continue;
          const d = Math.hypot(h.place.door.x - a.x, h.place.door.z - a.z);
          if (d < best) {
            best = d;
            near = h;
          }
        }
      }
      prompt.hidden = !near;
      if (near) {
        const label = LIBRARY[near.prop.type]?.label ?? near.prop.label;
        const html = `<kbd>E</kbd><span>${label} · lote ${near.prop.lot_id + 1}</span><button type="button">Entrar</button>`;
        if (prompt.innerHTML !== html) prompt.innerHTML = html;
      }
    },
    debug: () => ({
      district,
      list: list.length,
      houses: [...built.values()].map((h) => ({ id: h.prop.id, path: h.path ? Math.round(Math.hypot(h.path.b.x - h.path.a.x, h.path.b.z - h.path.a.z)) : null, lot: h.prop.lot_id, type: h.prop.type, phase: h.prop.phase, x: +h.place.x.toFixed(1), z: +h.place.z.toFixed(1), heading: +h.place.heading.toFixed(2), scale: +h.place.scale.toFixed(2), door: h.place.door })),
      near: near?.prop.lot_id ?? null,
      ...stats,
    }),
  };
}
