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
// - Dentro da casa (interior-casa.js): o E na porta entra na própria casa, no lugar. A casca some, o interior de
//   três andares aparece, e o avatar anda por ele (escada, cômodos, móveis); a câmera fica mais perto e não sai
//   das paredes. Os pontos de uso (geladeira, fogão, cama, banho, pia) chamam `onUse`; "Sair da casa" volta à
//   porta, do lado de fora. O E também abre e fecha as portas, as janelas e o portão, senta nos sofás, poltronas e
//   cadeiras e deita nas camas (andar levanta).
//
// PREMISSAS: casas a até 250 m do avatar; a lista do bairro é refeita a cada 60 s; recuo de 4 m; a porta fica 1,2 m
// à frente da fachada; caminho de 2,4 m.

export const HOUSES = { radius: 250, refreshS: 60, fill: 0.8, door: 1.2, reach: 3.5, curb: 0.15, setback: 4, path: 2.4, camIndoor: 2.6, pitchIndoor: 0.5 };

/**
 * Tipo do imóvel → modelo da biblioteca. T2 e T3 usam o da T1 até terem o próprio. `scale`: o modelo (7,7 × 12 m,
 * andares de 2,3 m) cresce 30% para o pé-direito ficar com ~3 m e o avatar caber dentro. `interior`: a planta
 * gerada em código (interior-casa.js).
 */
export const LIBRARY = {
  t1: { model: 'house-t1', label: 'Casa T1', scale: 1.3, interior: true },
  t2: { model: 'house-t1', label: 'Casa T2', scale: 1.3, interior: true, provisional: 'modelo da T1 até a T2 ter o próprio' },
  t3: { model: 'house-t1', label: 'Casa T3', scale: 1.3, interior: true, provisional: 'modelo da T1 até a T3 ter o próprio' },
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

export function createHouses({ THREE, scene, streetView, loadGltf, lotRing, lotNear, districtOf, fetchDistrict, onEnter, onUse = null, opt = HOUSES }) {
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
  const stats = { fetched: 0, made: 0, missing: [], enters: 0, entered: 0 };
  // Dentro de uma casa: { h, s (escala), y0, level, root, grids, walls, spots, cam }.
  let inside = null;
  let interior = null; // a planta montada (uma só, reaproveitada)
  let spot = null; // o ponto de uso mais perto, dentro da casa
  const lamp = new THREE.PointLight(0xfff1d8, 0, 9, 1.4); // a luz de dentro (fica no grupo; acesa só dentro)
  group.add(lamp);
  const camRay = new THREE.Raycaster();
  const v1 = new THREE.Vector3();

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
      const k = lib.scale ?? 1;
      place = placeOnLot(ring, road, { width: m.size.width * k, depth: m.size.depth * k, height: m.size.height * k }, opt);
      obj = m.scene.clone(true);
      obj.scale.setScalar(place.scale * k);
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
        // Saiu do raio, sumiu ou mudou (ficou pronto, trocou de tipo): tira para refazer. A casa em que o
        // avatar está fica.
        if (inside?.h === h) continue;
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

  // ---------- Dentro da casa ----------
  /** Mundo → espaço do modelo da casa (sem a altura). */
  const toLocal = (x, z) => {
    const { place } = inside.h, c = Math.cos(place.heading), s = Math.sin(place.heading);
    const dx = x - place.x, dz = z - place.z;
    return { x: (dx * c - dz * s) / inside.s, z: (dx * s + dz * c) / inside.s };
  };
  const toWorld = (lx, lz) => {
    const { place } = inside.h, c = Math.cos(place.heading), s = Math.sin(place.heading);
    return { x: place.x + (lx * c + lz * s) * inside.s, z: place.z + (-lx * s + lz * c) * inside.s };
  };
  const localY = (y) => (y - inside.y0) / inside.s;

  /** Entra na casa do lote, no lugar (sem trocar de página). Devolve false se a casa não tem interior aqui. */
  async function goInside(lotId, info = {}) {
    const h = [...built.values()].find((b) => b.prop.lot_id === lotId && b.prop.phase === 'ready');
    const lib = h && LIBRARY[h.prop.type];
    if (!h || !lib?.interior) return false;
    if (!interior) {
      const mod = await import('./interior-casa.js');
      interior = { mod, ...mod.buildHouseInterior(THREE) };
    }
    const s = h.obj.scale.x;
    const y0 = h.obj.position.y;
    interior.root.position.copy(h.obj.position);
    interior.root.rotation.y = h.place.heading;
    interior.root.scale.setScalar(s);
    group.add(interior.root);
    h.obj.visible = false;
    inside = { h, s, y0, level: 0, info, cam: streetView.cameraDist(opt.camIndoor) };
    const e = interior.mod.INTERIOR.entry;
    const p = toWorld(e.x, e.z);
    // Para dentro da casa é o -z do modelo.
    streetView.placeAt(p.x, p.z, h.place.heading + Math.PI);
    // A câmera de cima e de trás, para ver o cômodo por cima do avatar.
    streetView.look(h.place.heading + Math.PI, opt.pitchIndoor);
    stats.entered++;
    return true;
  }

  function leave() {
    if (!inside) return;
    const { h, cam } = inside;
    streetView.standUp?.();
    group.remove(interior.root);
    h.obj.visible = true;
    streetView.cameraDist(cam);
    lamp.intensity = 0;
    inside = null;
    spot = null;
    // Do lado de fora, na porta, de frente para a rua.
    streetView.placeAt(h.place.door.x, h.place.door.z, h.place.heading);
    streetView.look(h.place.heading, 0.12);
  }

  /** Ponto do modelo (com a altura acima do chão do andar) → mundo; rumo do modelo → rumo no mundo. */
  const worldAt = (lx, lz, ly) => ({ ...toWorld(lx, lz), y: inside.y0 + ly * inside.s });
  const worldYaw = (fx, fz) => inside.h.place.heading + Math.atan2(fx, fz);

  async function use(s) {
    if (streetView.pose?.()) return streetView.standUp();
    if (s.act === 'sair') return leave();
    const { mod } = interior, L = mod.INTERIOR.levels[s.level];
    if (s.act === 'door' || s.act === 'window' || s.act === 'garage') {
      // A porta não fecha com o avatar no vão.
      if (s.act === 'door' && s.ref.open) {
        const a = streetView.position(), p = toLocal(a.x, a.z);
        if (interior.doors[s.level][interior.grids[s.level].doorAt(p.x, p.z)] === s.ref) return streetView.say('Saia do vão para fechar a porta.');
      }
      s.ref.open = !s.ref.open;
      return;
    }
    const here = streetView.position();
    const back = { x: here.x, z: here.z };
    if (s.act === 'sit') {
      // O clipe de sentar põe o quadril a ~0,45 m; o assento do sofá fica um pouco acima (0,42 do modelo × 1,3).
      const p = worldAt(s.seat.x, s.seat.z, L + 0.08);
      streetView.setPose('sit', { ...p, yaw: worldYaw(...s.seat.face), back });
      return;
    }
    if (s.lie) {
      // Deita (a cabeça para a cabeceira) e, para o dono e o morador, o descanso vale no jogo.
      const p = worldAt(s.lie.x, s.lie.z, L + s.lie.y + 0.08);
      streetView.setPose('lie', { ...p, yaw: worldYaw(-s.lie.head[0], -s.lie.head[1]), back });
    }
    if (!onUse) return;
    const r = await onUse(s.act, inside?.info);
    if (r?.msg) streetView.say(r.msg, 3500);
  }

  addEventListener('keydown', (e) => {
    if (!streetView.active() || e.target.closest?.('input, textarea, select')) return;
    if (e.key.toLowerCase() !== 'e' || e.repeat) return;
    if (inside) {
      if (spot) void use(spot);
    } else if (near) enter();
  });
  prompt.addEventListener('click', (e) => {
    if (!e.target.closest('button')) return;
    if (inside) {
      if (spot) void use(spot);
    } else enter();
  });

  /** A cada quadro, dentro: o andar, a luz, o ponto de uso mais perto e o aviso. */
  function updateInside(a) {
    const { mod } = interior;
    inside.level = mod.levelOf(localY(a.y));
    const p = toLocal(a.x, a.z);
    lamp.position.set(a.x, inside.y0 + (mod.INTERIOR.ceil[inside.level] - 0.35) * inside.s, a.z);
    lamp.intensity = 7;
    // Portas, janelas e portão andam até o estado pedido.
    const now = performance.now();
    interior.animate(Math.min(0.1, (now - (inside.t ?? now)) / 1000));
    inside.t = now;
    // Sentado ou deitado: o aviso é para levantar.
    if (streetView.pose?.()) {
      spot = null;
      prompt.hidden = false;
      const html = `<kbd>E</kbd><span>${streetView.pose() === 'lie' ? 'Deitado' : 'Sentado'}</span><button type="button">Levantar</button>`;
      if (prompt.innerHTML !== html) prompt.innerHTML = html;
      return;
    }
    spot = null;
    let best = mod.INTERIOR.reach;
    for (const s of interior.spots) {
      if (s.level !== inside.level) continue;
      const d = Math.hypot(s.x - p.x, s.z - p.z);
      if (d < best) {
        best = d;
        spot = s;
      }
    }
    prompt.hidden = !spot;
    if (spot) {
      const label = typeof spot.label === 'function' ? spot.label() : spot.label;
      const verb = { sair: 'Sair', sit: 'Sentar', door: 'Porta', window: 'Janela', garage: 'Portão' }[spot.act] ?? (spot.lie ? 'Deitar' : 'Usar');
      const html = `<kbd>E</kbd><span>${label}</span><button type="button">${verb}</button>`;
      if (prompt.innerHTML !== html) prompt.innerHTML = html;
    }
  }

  let tick = 0;
  return {
    group,
    /** Os objetos que seguram o avatar e a câmera (street view). */
    blockers: () => [...built.values()].map((h) => h.obj),
    /** Dá para andar no caminho de entrada (street view, `extraWalkable`) e, dentro da casa, só nela. */
    walkable: (x, z) => {
      if (inside) {
        const p = toLocal(x, z);
        return interior.grids[inside.level].at(p.x, p.z) === 1;
      }
      for (const h of built.values()) if (h.path && distToSegment(x, z, h.path.a, h.path.b) <= opt.path / 2) return true;
      return false;
    },
    /** O caminho fica na altura do meio-fio. */
    floorAt: (x, z) => {
      if (inside) {
        const p = toLocal(x, z);
        return inside.y0 + interior.mod.floorLocal(inside.level, p.x, p.z) * inside.s;
      }
      for (const h of built.values()) if (h.path && distToSegment(x, z, h.path.a, h.path.b) <= opt.path / 2) return streetView.groundY() + opt.curb;
      return null;
    },
    update() {
      const on = streetView.active();
      group.visible = on;
      if (!on) {
        if (inside) leave();
        prompt.hidden = true;
        near = null;
        return;
      }
      const a = streetView.position();
      if (inside) {
        updateInside(a);
        return;
      }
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
    goInside,
    leave,
    inside: () => !!inside,
    /** Dentro da casa: a câmera fica no andar do avatar, entre as paredes (street view, `cameraClamp`). */
    cameraClamp(pos, head) {
      if (!inside) return;
      const I = interior.mod.INTERIOR;
      const l = inside.level;
      // Não passa das paredes do andar: o raio da cabeça até a câmera para antes da primeira.
      const dir = v1.copy(pos).sub(head);
      const want = dir.length();
      camRay.set(head, dir.normalize());
      camRay.far = want;
      const hit = camRay.intersectObjects(interior.walls[l], false)[0];
      if (hit) pos.copy(head).addScaledVector(dir, Math.max(0.25, hit.distance - 0.2 * inside.s));
      // Entre o chão e o forro do andar.
      const lo = inside.y0 + (I.levels[l] + 0.4) * inside.s, hi = inside.y0 + (I.ceil[l] - 0.12) * inside.s;
      pos.y = Math.min(hi, Math.max(lo, pos.y));
    },
    /** Dentro da casa, o caminho do clique sai da grade do andar (alinhada com as paredes da casa). */
    findPath(from, to) {
      if (!inside) return undefined;
      const { mod } = interior, l = inside.level, b = toLocal(to.x, to.z);
      // A chegada fica na altura do ponto clicado: o clique num móvel não leva para o vão da escada.
      const y = mod.floorLocal(l, b.x, b.z);
      const a = toLocal(from.x, from.z), grid = interior.grids[l];
      const pts = mod.pathLocal(grid, a, b, (x, z) => Math.abs(mod.floorLocal(l, x, z) - y) < 0.01);
      if (!pts) return [{ x: to.x, z: to.z }];
      // O caminho passa pelas portas fechadas: abre as que estão nele.
      let p0 = a;
      for (const p of pts) {
        const n = Math.ceil(Math.hypot(p.x - p0.x, p.z - p0.z) / 0.02);
        for (let j = 1; j <= n; j++) {
          const id = grid.doorAt(p0.x + ((p.x - p0.x) * j) / n, p0.z + ((p.z - p0.z) * j) / n);
          if (id >= 0) interior.doors[l][id].open = true;
        }
        p0 = p;
      }
      return pts.map((p) => toWorld(p.x, p.z));
    },
    /** O clique para andar cai no chão do andar em que o avatar está. */
    clickY: () => (inside ? inside.y0 + interior.mod.INTERIOR.levels[inside.level] * inside.s : null),
    debug: () => ({
      inside: inside ? { lot: inside.h.prop.lot_id, level: inside.level, scale: +inside.s.toFixed(2), spot: (typeof spot?.label === 'function' ? spot.label() : spot?.label) ?? null, pose: streetView.pose?.() ?? null } : null,
      district,
      list: list.length,
      houses: [...built.values()].map((h) => ({ id: h.prop.id, path: h.path ? Math.round(Math.hypot(h.path.b.x - h.path.a.x, h.path.b.z - h.path.a.z)) : null, lot: h.prop.lot_id, type: h.prop.type, phase: h.prop.phase, x: +h.place.x.toFixed(1), z: +h.place.z.toFixed(1), heading: +h.place.heading.toFixed(2), scale: +h.place.scale.toFixed(2), door: h.place.door })),
      near: near?.prop.lot_id ?? null,
      ...stats,
    }),
  };
}
