// EWgo: carro por aplicativo no street view (mundo aberto, docs/desenvolvimento/mundo-aberto-terceira-pessoa.md).
//
// Quem não tem carro (ou não quer dirigir) chama um EWgo pelo celular (celular.js, app EWgo):
// 1. Escolhe o destino (os lugares do jogo). A rota sai do mesmo A* do GPS (minimapa.js), pelas ruas, da rua mais
//    perto do avatar até a rua mais perto do destino. A tarifa é a do game-core (GET /v1/catalog/routine,
//    `ride_app`): bandeirada mais o preço por km do caminho.
// 2. "Chamar": um carro preto do EWgo nasce numa rua a uns 70 m e vem buscar, pela faixa da direita (laneLine: o
//    meio da rua medido pelo meio-fio, mais 1/4 da largura). Até ele chegar, dá para cancelar sem pagar.
// 3. Na chegada, a corrida é paga (POST /v1/avatars/:id/ride-app, pelo ledger); sem a cobrança aceita, o carro
//    vai embora e ninguém embarca. Pago, o avatar entra (a câmera vai para trás do carro) e o carro leva até o
//    destino.
// 4. No destino, o avatar desce na calçada ao lado, e o carro some depois de alguns segundos.
// O carro do EWgo entra no trânsito como obstáculo (carros.js freia atrás dele).
//
// PREMISSAS: 9 m/s (32 km/h); nasce a 50–90 m; chegada a 3 m do ponto; o carro sai depois de 4 s; faixa a 1/4 da
// largura (mín. 1,6 m), e rua com mais de 14 m é cruzamento.

import { carMesh } from './carro-jogo.js';
import { GPS, roadRoute, routeLength } from './minimapa.js';
import { reach, rightOf } from './carros.js';
import { along } from './vias.js';

/**
 * A rota do GPS na faixa da direita: o A* não segue o meio da rua, então a cada 2 m mede o meio-fio dos dois lados
 * e põe o carro no meio da rua mais 1/4 da largura para a direita (mín. 1,6 m). No cruzamento (rua larga demais),
 * mantém o deslocamento de antes; no fim, suaviza a linha.
 */
export function laneLine(isRoad, pts, o = { step: 2, share: 0.25, min: 1.6, maxWidth: 14, probe: 12 }) {
  if (!pts || pts.length < 2) return pts ?? [];
  // Pontos a cada `step` metros.
  const dense = [];
  for (let i = 1; i < pts.length; i++) {
    const a = pts[i - 1], b = pts[i];
    const n = Math.max(1, Math.ceil(Math.hypot(b.x - a.x, b.z - a.z) / o.step));
    for (let k = 0; k < n; k++) dense.push({ x: a.x + ((b.x - a.x) * k) / n, z: a.z + ((b.z - a.z) * k) / n });
  }
  dense.push({ ...pts.at(-1) });
  let last = null; // {center, lane} do último trecho de rua normal
  const out = dense.map((p, i) => {
    const a = dense[Math.max(0, i - 1)], b = dense[Math.min(dense.length - 1, i + 1)];
    const h = Math.atan2(b.x - a.x, b.z - a.z);
    const r = rightOf(h);
    const dR = reach(isRoad, p.x, p.z, r, o.probe), dL = reach(isRoad, p.x, p.z, r + Math.PI, o.probe);
    const width = dR + dL;
    if (width <= o.maxWidth && width > 2) last = { center: (dR - dL) / 2, lane: Math.max(o.min, width * o.share) };
    const shift = last ? Math.min(last.center + last.lane, dR - 0.8) : o.min;
    return { x: p.x + Math.sin(r) * shift, z: p.z + Math.cos(r) * shift };
  });
  // Suaviza (média de 5).
  return out.map((p, i) => {
    if (i === 0 || i === out.length - 1) return p;
    const w = out.slice(Math.max(0, i - 2), i + 3);
    return { x: w.reduce((s, q) => s + q.x, 0) / w.length, z: w.reduce((s, q) => s + q.z, 0) / w.length };
  });
}

export const EWGO = { speed: 9, near: 50, far: 90, lane: 1.8, arrive: 3, leaveAfterS: 4, color: 0x111827, camDist: 9 };
const FALLBACK = { base_cents: '500', per_km_cents: '200', min_meters: 300, max_meters: 5000 };

/** A tarifa (centavos) pelo comprimento do caminho, com os limites do catálogo. */
export function fareCents(meters, cat = FALLBACK) {
  const m = Math.min(cat.max_meters, Math.max(cat.min_meters, Math.round(meters)));
  return Number(cat.base_cents) + Math.floor((Number(cat.per_km_cents) * m) / 1000);
}

/** Comprimento de uma linha. */
const lengthOf = (pts) => pts.reduce((s, p, i) => (i ? s + Math.hypot(p.x - pts[i - 1].x, p.z - pts[i - 1].z) : 0), 0);

export function createRideApp({ THREE, scene, streetView, servidor, opt = EWGO, rand = Math.random }) {
  let state = 'idle'; // idle | coming | paying | riding | leaving
  let trip = null; // { dest: {id, label, x, z}, meters, fare, pickup: {x, z}, route: pts }
  let car = null; // { obj, path, s, len }
  let message = '';
  let leaveAt = 0;
  let catalog = null;
  const stats = { quotes: 0, calls: 0, cancels: 0, rides: 0, refused: 0, arrived: 0 };

  const isRoad = (x, z) => streetView.isRoad(x, z);
  const loadCatalog = async () => (catalog ??= (await servidor.routineCatalog?.().catch?.(() => null))?.ride_app ?? FALLBACK);

  /** Rota pelas ruas, de ponta a ponta (com o começo), ou null. */
  function routeBetween(a, b) {
    const pts = roadRoute(isRoad, { x: a.x, z: a.z }, { x: b.x, z: b.z }, GPS);
    return pts?.length ? [{ x: a.x, z: a.z }, ...pts] : null;
  }

  /** Orçamento até `dest` ({id, label, x, z}): a distância pelas ruas e a tarifa. */
  async function quote(dest) {
    const cat = await loadCatalog();
    const a = streetView.position();
    const pickup = streetView.nearestRoad(a.x, a.z, 30);
    const drop = streetView.nearestRoad(dest.x, dest.z, 30);
    if (!pickup || !drop) return { error: 'Sem rua por perto.' };
    const route = routeBetween(pickup, drop);
    if (!route) return { error: `Sem rota daqui até ${dest.label}.` };
    const meters = Math.max(1, Math.round(lengthOf(route)));
    if (meters > cat.max_meters) return { error: 'O EWgo vai até 5 km por corrida.' };
    stats.quotes++;
    return { dest, meters, fare: fareCents(meters, cat), pickup, drop, route, etaS: Math.round(meters / opt.speed) };
  }

  function spawnCar(path) {
    const obj = carMesh(THREE, 'sedan');
    obj.traverse((o) => {
      if (o.isMesh && o.material?.color && o.material.metalness === 0.6 && o.material.roughness === 0.3) {
        o.material = o.material.clone();
        o.material.color.set(opt.color);
      }
    });
    obj.name = 'ewgo';
    scene.add(obj);
    car = { obj, path, s: 0, len: lengthOf(path) };
    place();
  }
  function place() {
    const p = along(car.path, Math.min(car.s, car.len));
    car.obj.position.set(p.x, streetView.groundY(), p.z);
    car.obj.rotation.y = p.h;
    car.x = p.x;
    car.z = p.z;
    car.heading = p.h;
  }
  function removeCar() {
    if (car) scene.remove(car.obj);
    car = null;
  }

  /** Chama o carro para a corrida orçada. Devolve false se não achou de onde ele vem. */
  function call(q) {
    if (state !== 'idle' || !q?.route) return false;
    // De onde o carro vem: uma rua a 50–90 m com caminho até o embarque.
    for (let t = 0; t < 16; t++) {
      const ang = rand() * Math.PI * 2, r = opt.near + rand() * (opt.far - opt.near);
      const from = streetView.nearestRoad(q.pickup.x + Math.sin(ang) * r, q.pickup.z + Math.cos(ang) * r, 25);
      if (!from) continue;
      const path = routeBetween(from, q.pickup);
      if (!path || path.length < 2) continue;
      trip = q;
      spawnCar(laneLine(isRoad, path));
      state = 'coming';
      message = 'Motorista a caminho';
      stats.calls++;
      return true;
    }
    message = 'Nenhum EWgo por perto agora.';
    return false;
  }

  function cancel() {
    if (state !== 'coming') return false;
    removeCar();
    state = 'idle';
    trip = null;
    message = 'Corrida cancelada (sem cobrança).';
    stats.cancels++;
    return true;
  }

  async function board() {
    state = 'paying';
    message = 'Pagando a corrida…';
    try {
      await servidor.avatarPost('ride-app', { meters: trip.meters });
      servidor.refresh?.();
    } catch (e) {
      stats.refused++;
      message = e.code === 'insufficient_thaler' ? 'THALER insuficiente para a corrida: o carro foi embora.' : e.message;
      state = 'leaving';
      leaveAt = performance.now();
      trip = null;
      return;
    }
    // Pago: entra e vai até o destino pela faixa da direita.
    car.path = laneLine(isRoad, trip.route);
    car.len = lengthOf(car.path);
    car.s = 0;
    place();
    streetView.startRide(() => ({ x: car.x, z: car.z, heading: car.heading }), opt.camDist);
    state = 'riding';
    message = `A caminho de ${trip.dest.label}`;
    stats.rides++;
  }

  function arrive() {
    // Desce na calçada à direita do carro.
    const r = car.heading - Math.PI / 2;
    const x = car.x + Math.sin(r) * 3.2, z = car.z + Math.cos(r) * 3.2;
    streetView.endRide(x, z);
    message = `Chegou: ${trip.dest.label}`;
    stats.arrived++;
    state = 'leaving';
    leaveAt = performance.now();
    trip = null;
  }

  return {
    quote,
    call,
    cancel,
    update(dt) {
      if (!car) return;
      if (state === 'leaving') {
        // Sai andando e some.
        car.s += opt.speed * dt;
        if (car.s <= car.len) place();
        if (performance.now() - leaveAt > opt.leaveAfterS * 1000) {
          removeCar();
          state = 'idle';
        }
        return;
      }
      if (state !== 'coming' && state !== 'riding') return;
      car.s = Math.min(car.len, car.s + opt.speed * dt);
      place();
      if (car.len - car.s < opt.arrive) {
        if (state === 'coming') void board();
        else arrive();
      }
    },
    /** Para a tela do celular. */
    status: () => ({
      state,
      message,
      dest: trip?.dest ?? null,
      fare: trip?.fare ?? null,
      meters: trip?.meters ?? null,
      etaS: car && (state === 'coming' || state === 'riding') ? Math.round((car.len - car.s) / opt.speed) : null,
    }),
    /** O carro do EWgo para o trânsito frear atrás dele. */
    obstacles: () => (car ? [{ x: car.x, z: car.z, heading: car.heading, speed: state === 'coming' || state === 'riding' ? opt.speed : 0, bus: false }] : []),
    debug: () => ({ state, message, ...stats, car: car && { x: +car.x.toFixed(1), z: +car.z.toFixed(1), left: Math.round(car.len - car.s) }, riding: streetView.riding?.() ?? false }),
  };
}

/** Distância em linha reta (para a lista de destinos). */
export const straight = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);
export { routeLength };
