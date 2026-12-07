// Cidade real convertida pelo tools/scc-builder/bin/city-import.js. O modelo
// fica em .local/, fora do repositório, até a licença ser confirmada.
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { Sky } from 'three/addons/objects/Sky.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { MeshoptDecoder } from 'three/addons/libs/meshopt_decoder.module.js';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';

import { readChunk } from '../../tools/scc-builder/bin/lib/lot-chunks.js';

import { createGestao } from './gestao.js';
import { createServidor } from './servidor.js';
import { createCortinas } from './cortinas.js';
import { createMultiplayer } from './multiplayer.js';
import { createStreetView } from './streetview.js';
import { createStreetMarket } from './mercado-rua.js';
import { createStreetStores } from './lojas-rua.js';
import { createWorkplaces } from './trabalho.js';
import { createPedestrians } from './pedestres.js';
import { createTraffic } from './carros.js';
import { createSignals } from './semaforos.js';
import { createSounds } from './sons.js';
import { createBusRide } from './viagem.js';
import { createMinimap } from './minimapa.js';
import { createPlayerCar } from './carro-jogo.js';
import { createPhone } from './celular.js';
import { createRoadGraph } from './ruas-grafo.js';
import { createRoadKit } from './kit-ruas.js';
import { applyLight, cityHour } from './ceu.js';
import { createWeather } from './clima.js';
import { createPlazas } from './pracas.js';
import { createRoundabouts } from './rotatorias.js';
import { createRideApp } from './ewgo.js';
import { createHouses } from './imoveis.js';
import { createCasaJogo } from './casa-jogo.js';
import { createCC0 } from './texturas-cc0.js';
import { createMercado } from './mercado.js';

const BASE = '../../.local/cidades/pittsburg';
const $ = (s) => document.querySelector(s);
const fmt = new Intl.NumberFormat('pt-BR');

const canvas = $('#scene');
const PARAMS = new URLSearchParams(location.search);
// A cidade tem 34 km: com depth comum e plano próximo fixo, as camadas planas
// piscam de longe. O depth logarítmico resolvia, mas escreve a profundidade por
// pixel e desliga o descarte antecipado, o que custa caro em placa integrada
// (spike E0.9). O padrão agora é o depth comum com o plano próximo acompanhando
// a distância da câmera (ver updateNearPlane). ?profundidade=log volta ao
// antigo; ?profundidade=reversa testa o depth reverso do three, que no r170
// ainda não desenha esta cena.
const DEPTH = ['log', 'reversa'].includes(PARAMS.get('profundidade')) ? PARAMS.get('profundidade') : 'normal';
const renderer = new THREE.WebGLRenderer({
  canvas,
  antialias: true,
  logarithmicDepthBuffer: DEPTH === 'log',
  reverseDepthBuffer: DEPTH === 'reversa',
});
// Resolução adaptativa: se o quadro passa de 22 ms, a resolução cai aos poucos
// (até 0,6×) e volta a subir quando sobra folga. ?resolucao=fixa desliga.
const QUALITY = {
  max: Math.min(devicePixelRatio, 2),
  // Em tela 3× (celular), cair abaixo da metade deixa a imagem borrada demais.
  min: Math.min(Math.min(devicePixelRatio, 2), Math.max(0.6, devicePixelRatio * 0.5)),
  capped: false,
  adaptive: PARAMS.get('resolucao') !== 'fixa',
  scale: Math.min(devicePixelRatio, 2),
  depth: DEPTH,
};
renderer.setPixelRatio(QUALITY.scale);
renderer.setSize(innerWidth, innerHeight);
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 0.85;

const scene = new THREE.Scene();
scene.fog = new THREE.Fog(0xcfe0ef, 9000, 42000);
const camera = new THREE.PerspectiveCamera(42, innerWidth / innerHeight, 2, 120000);

const controls = new OrbitControls(camera, canvas);
controls.enableDamping = true;
controls.maxPolarAngle = Math.PI * 0.48;
controls.minDistance = 60;
controls.maxDistance = 40000;

const sky = new Sky();
sky.scale.setScalar(100000);
sky.material.uniforms.turbidity.value = 2.2;
sky.material.uniforms.rayleigh.value = 2.4;
const sunDir = new THREE.Vector3().setFromSphericalCoords(1, THREE.MathUtils.degToRad(58), THREE.MathUtils.degToRad(215));
sky.material.uniforms.sunPosition.value.copy(sunDir);
// O shader do céu se põe no fundo com z = w; no depth reverso isso é a frente.
// Desenhado primeiro e sem teste de profundidade, ele fica atrás nos dois modos.
sky.material.depthTest = false;
sky.renderOrder = -1;
scene.add(sky);

const sun = new THREE.DirectionalLight(0xfff4e6, 2.6);
sun.position.copy(sunDir).multiplyScalar(1000);
const hemi = new THREE.HemisphereLight(0xffffff, 0xa89f8c, 2.2);
scene.add(sun, hemi);
// O céu de sempre (visão de mapa): volta ao sair do street view.
const MAP_LIGHT = { sunPos: sky.material.uniforms.sunPosition.value.clone(), sun: sun.intensity, sunColor: sun.color.clone(), hemi: hemi.intensity, exposure: renderer.toneMappingExposure, fog: scene.fog.color.clone() };
let streetLight = null; // a hora aplicada no street view (null: céu do mapa)
/** Clima no street view, por cima da hora (clima.js). ?clima= força um. */
let weather = null;
let streetLightAt = 0;
/** Se a camada de lotes estava ligada no mapa antes de entrar na rua (volta assim ao sair). */
let lotLayerBefore = false;
/** No street view, o céu e a luz seguem a hora da cidade (ceu.js); no mapa, o céu fixo de sempre. */
function updateLight(now) {
  const on = !!streetView?.active();
  if (on && (!streetLight || now - streetLightAt > 5000)) {
    // Ao entrar na rua: a camada de lotes do mapa (o preenchimento translúcido amarelo da Prefeitura e verde
    // dos vagos, a 3 m de altura, cerca de 1,75 m acima da rua) sai, senão a câmera vê a cena através dela e
    // tudo fica amarelado ou esverdeado. Volta ao sair.
    if (!streetLight) {
      lotLayerBefore = lotLayer.visible;
      lotLayer.visible = false;
    }
    streetLightAt = now;
    const hour = cityHour();
    const l = applyLight(THREE, { sky, sun, hemi, renderer, scene }, hour);
    weather?.apply({ sun, hemi, renderer }, l);
    // A luz de ambiente do HDRI acompanha o céu (a hora e o clima).
    cc0?.setEnv(true, hemi.intensity / 2.2);
    if (streetLight?.night !== l.night) streetView.setNight(l.night);
    streetLight = { ...l, hour };
  } else if (!on && streetLight) {
    streetLight = null;
    lotLayer.visible = lotLayerBefore;
    weather?.clear();
    cc0?.setEnv(false);
    sky.material.uniforms.sunPosition.value.copy(MAP_LIGHT.sunPos);
    sun.position.copy(MAP_LIGHT.sunPos).multiplyScalar(1000);
    sun.intensity = MAP_LIGHT.sun;
    sun.color.copy(MAP_LIGHT.sunColor);
    hemi.intensity = MAP_LIGHT.hemi;
    renderer.toneMappingExposure = MAP_LIGHT.exposure;
    scene.fog.color.copy(MAP_LIGHT.fog);
  }
}

// predios.json vira uma grade de 200 m para achar o prédio do clique sem varrer 75 mil.
const CELL = 200;
const grid = new Map();
const cellKey = (x, z) => `${Math.floor(x / CELL)},${Math.floor(z / CELL)}`;
function indexBuildings(list) {
  list.forEach((b, i) => {
    const [x0, x1] = [b.x - b.w / 2, b.x + b.w / 2];
    const [z0, z1] = [b.z - b.d / 2, b.z + b.d / 2];
    for (let x = x0; x < x1 + CELL; x += CELL) {
      for (let z = z0; z < z1 + CELL; z += CELL) {
        const k = cellKey(Math.min(x, x1), Math.min(z, z1));
        if (!grid.has(k)) grid.set(k, new Set());
        grid.get(k).add(i);
      }
    }
  });
}

let buildings = [];
const highlight = new THREE.Box3Helper(new THREE.Box3(), 0x22d3ee);
highlight.visible = false;
scene.add(highlight);

// Desce pelo raio até a altura dos prédios: testar a malha de 500 mil faces travaria o clique.
function pick(event) {
  const ndc = new THREE.Vector2((event.clientX / innerWidth) * 2 - 1, -(event.clientY / innerHeight) * 2 + 1);
  const ray = new THREE.Raycaster();
  ray.setFromCamera(ndc, camera);
  const { origin, direction } = ray.ray;
  if (direction.y >= 0) return null;
  const top = Math.min(origin.y, 95);
  const steps = 240;
  for (let s = 0; s <= steps; s++) {
    const y = top * (1 - s / steps);
    const t = (y - origin.y) / direction.y;
    const x = origin.x + direction.x * t;
    const z = origin.z + direction.z * t;
    for (const i of grid.get(cellKey(x, z)) ?? []) {
      const b = buildings[i];
      if (y <= b.h && Math.abs(x - b.x) <= b.w / 2 && Math.abs(z - b.z) <= b.d / 2) return b;
    }
  }
  return null;
}

/** Cabeçalho da ficha (cortina à direita): o título e o botão de fechar. */
const fichaCab = (title) =>
  `<div class="cortina-cab"><h2>${title}</h2><button class="btn btn--ghost" type="button" data-ficha-fechar aria-label="Fechar a ficha">✕</button></div>`;

/** Fecha a ficha: pelo ✕ ou pelo Esc (fora de um campo). */
function closeFicha() {
  showLot(null);
  showBuilding(null);
}
document.querySelector('[data-ficha]')?.addEventListener('click', (e) => {
  if (e.target.closest('[data-ficha-fechar]')) closeFicha();
});
// No celular, a ficha ocupa a largura: ao abrir, fecha as cortinas da esquerda.
{
  const ficha = document.querySelector('[data-ficha]');
  if (ficha) {
    new MutationObserver(() => {
      if (!ficha.hidden && window.innerWidth <= 640) document.dispatchEvent(new CustomEvent('cortina', { detail: {} }));
    }).observe(ficha, { attributes: true, attributeFilter: ['hidden'] });
  }
}
document.addEventListener('keydown', (e) => {
  if (e.key === 'Escape' && !document.querySelector('[data-ficha]')?.hidden && !e.target.closest('input, textarea, select')) closeFicha();
});

function showBuilding(b) {
  const ficha = $('[data-ficha]');
  if (!b) {
    ficha.hidden = true;
    highlight.visible = false;
    return;
  }
  highlight.box.min.set(b.x - b.w / 2, 0, b.z - b.d / 2);
  highlight.box.max.set(b.x + b.w / 2, b.h, b.z + b.d / 2);
  highlight.visible = true;
  ficha.hidden = false;
  ficha.innerHTML = `${fichaCab('Prédio')}<dl>
    <dt>Altura</dt><dd>${fmt.format(b.h)} m</dd>
    <dt>Andares sugeridos</dt><dd>${b.floors}</dd>
    <dt>Base</dt><dd>${fmt.format(b.w)} × ${fmt.format(b.d)} m</dd>
    <dt>Área da caixa</dt><dd>${fmt.format(Math.round(b.w * b.d))} m²</dd>
    <dt>Posição</dt><dd>${fmt.format(b.x)}, ${fmt.format(b.z)}</dd></dl>`;
}

let down = null;
canvas.addEventListener('pointerdown', (e) => { down = [e.clientX, e.clientY]; });
canvas.addEventListener('pointerup', (e) => {
  if (streetView?.active()) return; // no chão, o clique é para caminhar
  if (!down || Math.hypot(e.clientX - down[0], e.clientY - down[1]) >= 5) return;
  if (lotLayer.visible) showLot(pickLot(e));
  else showBuilding(pick(e));
});

// ---------- Lotes ----------
// Polígonos fixos de N pontos num binário: 100 mil lotes em JSON pesariam 40 MB.
const ZONE_COLORS = [0x60a5fa, 0xf59e0b, 0xf472b6, 0x65a30d];
const VACANT_COLOR = 0x8ddc0e;
// Sítio da área rural à venda: amarelo-palha, o mesmo do Unity.
const RURAL_COLOR = 0xd9a441;
const CIVIC_COLOR = 0xfacc15;
// Lote de bairro que ainda não abriu: existe no mapa, mas não está à venda.
const LOCKED_COLOR = 0xaab2bd;
const LOT_CELL = 150;
let lots = null;
let lotToggle = null;
let lotsPromise = null;
let gestao = null;
let streetView = null;
/** Mercado na rua (mercado-rua.js), criado junto com o street view. */
let streetMarket = null;
/** Loja do jogo e farmácia na rua (lojas-rua.js). */
let streetStores = null;
/** Locais de trabalho na rua, um por setor de profissão (trabalho.js, fase 4). */
let workplaces = null;
let plazas = null;
/** EWgo: carro por aplicativo (ewgo.js), chamado pelo celular. */
let rides = null;
/** Biblioteca de imóveis: as casas dos jogadores nos lotes (imoveis.js). ?imoveis=0 desliga. */
let houses = null;
/** Texturas e luz de ambiente CC0 de .local/cc0 (texturas-cc0.js). ?cc0=0 desliga. */
let cc0 = null;
/** Pedestres nas calçadas do street view (pedestres.js, fase 3). */
let pedestrians = null;
/** Carros nas ruas do street view (carros.js, fase 3). */
let traffic = null;
/** Semáforos nos cruzamentos do street view (semaforos.js, fase 3). */
let signals = null;
/** Sons da cidade no street view (sons.js, fase 3). */
let sounds = null;
/** O avatar anda de ônibus (viagem.js, fase 3). */
let busRide = null;
/** Minimapa e GPS do street view (minimapa.js, fase 4). */
let minimap = null;
/** O carro do jogador no street view (carro-jogo.js, fase 4). */
let playerCar = null;
/** O celular do personagem no street view (celular.js). */
let phone = null;
/** Grafo das ruas em volta do avatar, para o kit de ruas (ruas-grafo.js). ?grafo=1 desenha. */
let roadGraph = null;
let roundabouts = null;
/** As ruas com as peças do kit, se ele estiver em .local/rouds (kit-ruas.js). ?kit=0 desliga. */
let roadKit = null;
let mercado = null;

// ---------- Visitas: entrar nos imóveis pelo street view ----------
const VISIT_REACH = 45; // m: o avatar precisa estar perto do imóvel
const VISIT_ERRORS = {
  no_session: 'Entre no jogo (painel "Jogo no servidor") para visitar imóveis.',
  not_invited: 'Este imóvel é de outra pessoa: só entra quem ela convidou.',
  nothing_to_visit: 'Não há imóvel pronto neste lote.',
  under_construction: 'Este imóvel ainda está em obra.',
  offline: 'O serviço world está fora do ar.',
};

/** Clique fora da rua no street view: se for um lote perto do avatar, tenta entrar. */
function clickPlace(p) {
  // Dentro da casa, o clique fora do chão (parede, móvel) não abre visita: só não anda.
  if (houses?.inside()) {
    streetView.say('Não dá para ir até aí.');
    return true;
  }
  const i = lotNear(p.x, p.z);
  if (i === null) return false;
  const a = streetView.position();
  if (Math.hypot(a.x - p.x, a.z - p.z) > VISIT_REACH) {
    streetView.say('Chegue mais perto do imóvel para entrar.');
    return true;
  }
  visitLot(i);
  return true;
}

/** O lote no ponto ou, no recuo entre a rua e o lote, o mais perto até 8 m. */
function lotNear(x, z) {
  const here = lotAt(x, z);
  if (here !== null) return here;
  for (const r of [2, 4, 6, 8]) {
    for (let k = 0; k < 16; k++) {
      const i = lotAt(x + Math.cos((k / 16) * Math.PI * 2) * r, z + Math.sin((k / 16) * Math.PI * 2) * r);
      if (i !== null) return i;
    }
  }
  return null;
}

/** Centro aproximado do lote (média dos vértices). */
function lotCenter(i) {
  const ring = lotRing(i);
  return ring.reduce((acc, [x, z]) => [acc[0] + x / ring.length, acc[1] + z / ring.length], [0, 0]);
}

/** Leva o avatar para a rua mais perto do lote (street view). */
async function walkToLot(i) {
  await loadLotsFor([i]);
  const [x, z] = lotCenter(i);
  const p = streetView?.nearestRoad(x, z);
  if (!p) return false;
  if (streetView.active()) streetView.exit();
  streetView.enterAt(p.x, p.z);
  streetView.look(Math.atan2(x - p.x, z - p.z));
  return true;
}

/** Pergunta ao world se pode entrar e abre o interior; a volta traz o avatar à mesma rua. */
async function enterLot(i) {
  if (!streetView?.active()) await walkToLot(i);
  if (!streetView?.active()) return;
  streetView.say('Batendo na porta…', 0);
  try {
    const { place, role } = await servidor.visit(i);
    const a = streetView.position();
    const voltar = `pittsburg.html?rua=${a.x.toFixed(1)},${a.z.toFixed(1)},${streetView.heading().toFixed(2)}`;
    const titulo = `${place.label} · lote ${i}${role === 'guest' ? ' · convidado' : role === 'tenant' ? ' · morador' : ''}`;
    const job = servidor.getData().avatar?.job?.label ?? 'Jogador';
    const addr = servidor.getSession()?.address;
    const nome = addr ? `${job} ${addr.slice(-4)}` : job;
    // dono=1: a casa é do jogador, e a geladeira, o fogão, a cama e o banheiro valem no jogo (casa-jogo.js).
    // O morador (casa alugada, E2.5) usa a casa como o dono: geladeira, fogão, cama e banheiro valem para ele.
    const dono = role === 'guest' ? {} : { dono: '1' };
    location.assign(`escritorio.html?${new URLSearchParams({ tipo: place.interior, titulo, voltar, lote: String(i), nome, ...dono })}`);
  } catch (error) {
    streetView.say(VISIT_ERRORS[error.code] ?? error.message, 3500);
  }
}
/**
 * Visita ao lote: a casa da biblioteca (imoveis.js) tem o interior no próprio mapa; os outros imóveis abrem o
 * interior genérico (escritorio.html). ?casa=escritorio usa o genérico para todos.
 */
function visitLot(i) {
  return PARAMS.get('casa') === 'escritorio' || !houses ? enterLot(i) : enterHouse(i);
}
/** Entra na casa do lote no próprio mapa (imoveis.js + interior-casa.js), depois de o servidor liberar a visita. */
let houseGame = null;
async function enterHouse(i) {
  if (!streetView?.active()) await walkToLot(i);
  if (!streetView?.active()) return;
  if (houses.inside()) return;
  streetView.say('Batendo na porta…', 0);
  try {
    const { role } = await servidor.visit(i);
    const ok = await houses.goInside(i, { role });
    if (!ok) return void enterLot(i);
    streetView.say(role === 'guest' ? 'Você entrou como convidado.' : role === 'tenant' ? 'Em casa (morador).' : 'Em casa.', 2200);
  } catch (error) {
    streetView.say(VISIT_ERRORS[error.code] ?? error.message, 3500);
  }
}
/** Os pontos de uso da casa: valem no jogo para o dono e o morador (casa-jogo.js); o convidado só olha. */
async function useHouse(act, info) {
  if (info?.role === 'guest') return { ok: false, msg: 'Você é convidado: só o dono e o morador usam a casa.' };
  if (!houseGame) {
    houseGame = createCasaJogo();
    await houseGame.load();
  }
  if (!houseGame.ready()) return { ok: false, msg: 'Entre na sua conta para usar a casa.' };
  const run = {
    eat: () => houseGame.eat(),
    cook: () => houseGame.cook(),
    sleep8: () => houseGame.sleep(8),
    sleep4: () => houseGame.sleep(4),
    banho: () => houseGame.chore('banho', 'Banho tomado'),
    dentes: () => houseGame.chore('dentes', 'Dentes escovados'),
    maos: () => houseGame.chore('maos', 'Mãos lavadas'),
  }[act];
  return run ? run() : null;
}
let shownLot = null;
let servidor = null;

function lotPoint(i, k) {
  const at = (i * lots.n + k) * 2;
  return [lots.polygons[at], lots.polygons[at + 1]];
}

function lotRing(i) {
  return Array.from({ length: lots.n }, (_, k) => lotPoint(i, k));
}

function insidePolygon(x, z, ring) {
  let inside = false;
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const [ax, az] = ring[i];
    const [bx, bz] = ring[j];
    if (az > z !== bz > z && x < ((bx - ax) * (z - az)) / (bz - az) + ax) inside = !inside;
  }
  return inside;
}

// Lotes por bairro (spike E0.9, ADR-0009): o mapa baixa só os bairros perto da
// câmera. Os arrays têm o tamanho da cidade e cada bloco preenche os seus ids,
// então o número do lote (PIT-000001…) não muda para a ficha nem para a gestão.
const STREAM_RADIUS = 1800;
const STREAM_PARALLEL = 4;

async function loadLots() {
  const [meta, districtBuffer, civic] = await Promise.all([
    fetch(`${BASE}/lotes.json`).then((r) => r.json()),
    fetch(`${BASE}/lotes-bairros.bin`).then((r) => (r.ok ? r.arrayBuffer() : null)),
    // Prédio público no centro (tools/scc-builder/bin/city-civic.js); opcional.
    fetch(`${BASE}/civico.json`).then((r) => (r.ok ? r.json() : null)).catch(() => null),
  ]);
  if (meta.blocos?.formato !== 1 || !districtBuffer) {
    throw new Error('Lotes sem blocos por bairro: rode node tools/scc-builder/bin/city-chunks.js .local/cidades/pittsburg');
  }
  const n = meta.pontos;
  const count = meta.resumo.total;
  const district = new Uint16Array(districtBuffer);
  // Venda por bairro (doc 03 §5): só os primeiros abrem; o resto espera a vez.
  const openCount = meta.liberacao?.abertos_no_inicio ?? Infinity;
  // Área rural (tools/scc-builder/bin/city-rural.js): os sítios vêm no fim e estão à venda desde já, à parte dos bairros.
  const rural = meta.rural ?? null;
  const isRural = (i) => rural !== null && i >= rural.inicio;
  const isOpen = (i) => isRural(i) || district[i] < openCount;
  const openBlock = (b) => b.bairro < openCount || (rural !== null && b.bairro >= rural.bairros_inicio);
  const civicLots = new Set(civic?.lotes ?? []);
  lots = {
    n, count, district, isOpen, openCount, rural, isRural,
    polygons: new Float32Array(count * n * 2),
    areas: new Float32Array(count),
    zones: new Uint8Array(count),
    vacant: new Uint8Array(count),
    bairros: meta.bairros ?? [], liberacao: meta.liberacao,
    zonas: meta.zonas, resumo: meta.resumo, grid: new Map(),
    civic, civicLots,
    blocos: meta.blocos.bairros, arquivo: meta.blocos.arquivo,
    loaded: new Map(), pending: 0, bytes: districtBuffer.byteLength,
  };
  // À venda: vagos dos bairros abertos e da área rural, menos os da Prefeitura.
  lots.forSale =
    lots.blocos.filter(openBlock).reduce((s, b) => s + b.vagos, 0) -
    [...civicLots].filter((i) => isOpen(i)).length;
  // Os bairros abertos e os setores rurais vêm primeiro: é onde o jogador compra.
  await Promise.all(lots.blocos.filter(openBlock).map((b) => loadBairro(b.bairro)));
}

function loadBairro(order) {
  if (!lots.loaded.has(order)) {
    lots.pending++;
    const url = `${BASE}/${lots.arquivo.replace('{bairro}', order)}`;
    lots.loaded.set(
      order,
      fetch(url)
        .then((r) => {
          if (!r.ok) throw new Error(`${url}: ${r.status}`);
          return r.arrayBuffer();
        })
        .then((buffer) => {
          lots.bytes += buffer.byteLength;
          addChunk(readChunk(buffer, lots.n));
        })
        .finally(() => {
          lots.pending--;
        }),
    );
  }
  return lots.loaded.get(order);
}

/** Garante que os bairros destes lotes já chegaram (lotes da gestão, da Prefeitura). */
function loadLotsFor(ids) {
  const orders = new Set([...ids].map((i) => lots.district[i]));
  return Promise.all([...orders].map(loadBairro));
}

function addChunk(c) {
  const { n } = lots;
  const k = c.ids.length;
  const vertices = new Float32Array(k * n * 3);
  const colors = new Float32Array(k * n * 3);
  const index = new Uint32Array(k * n * 2);
  const fill = [];
  const civicFill = [];
  const color = new THREE.Color();
  c.ids.forEach((i, j) => {
    lots.polygons.set(c.polygons.subarray(j * n * 2, (j + 1) * n * 2), i * n * 2);
    lots.areas[i] = c.areas[j];
    lots.zones[i] = c.zones[j];
    const isCivic = lots.civicLots.has(i);
    // Os lotes do Centro Administrativo são da Prefeitura: saem da venda.
    lots.vacant[i] = isCivic ? 0 : c.vacant[j];
    const open = lots.isOpen(i);
    const vacant = lots.vacant[i];
    const livre = lots.isRural(i) ? RURAL_COLOR : VACANT_COLOR;
    color.set(isCivic ? CIVIC_COLOR : vacant ? (open ? livre : LOCKED_COLOR) : ZONE_COLORS[lots.zones[i]]);
    let cx = 0;
    let cz = 0;
    for (let p = 0; p < n; p++) {
      const x = c.polygons[(j * n + p) * 2];
      const z = c.polygons[(j * n + p) * 2 + 1];
      const v = j * n + p;
      vertices.set([x, 3, z], v * 3);
      colors.set([color.r, color.g, color.b], v * 3);
      index[v * 2] = v;
      index[v * 2 + 1] = j * n + ((p + 1) % n);
      cx += x / n;
      cz += z / n;
      if (vacant && open && p >= 2) fill.push(j * n, v - 1, v);
      if (isCivic && p >= 2) civicFill.push(j * n, v - 1, v);
    }
    for (let a = -1; a <= 1; a++) {
      for (let b = -1; b <= 1; b++) {
        const near = `${Math.floor(cx / LOT_CELL) + a},${Math.floor(cz / LOT_CELL) + b}`;
        if (!lots.grid.has(near)) lots.grid.set(near, []);
        lots.grid.get(near).push(i);
      }
    }
  });

  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(vertices, 3));
  geometry.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  geometry.setIndex(new THREE.BufferAttribute(index, 1));
  geometry.computeBoundingSphere();
  const lines = new THREE.LineSegments(geometry, LINE_MATERIAL);
  const parts = [lines];
  for (const [list, material] of [[fill, VACANT_MATERIAL], [civicFill, CIVIC_MATERIAL]]) {
    if (!list.length) continue;
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', geometry.getAttribute('position'));
    g.setIndex(list);
    g.boundingSphere = geometry.boundingSphere;
    parts.push(new THREE.Mesh(g, material));
  }
  lotLayer.add(...parts);
}

const LINE_MATERIAL = new THREE.LineBasicMaterial({ vertexColors: true });
const VACANT_MATERIAL = new THREE.MeshBasicMaterial({ color: VACANT_COLOR, transparent: true, opacity: 0.45, side: THREE.DoubleSide, depthWrite: false });
const CIVIC_MATERIAL = new THREE.MeshBasicMaterial({ color: CIVIC_COLOR, transparent: true, opacity: 0.5, side: THREE.DoubleSide, depthWrite: false });

/** Pede os bairros cuja caixa está perto do alvo da câmera; de longe, o raio cresce. */
function streamLots() {
  if (!lots) return;
  const t = controls.target;
  const radius = Math.min(6000, Math.max(STREAM_RADIUS, camera.position.distanceTo(t) * 1.2));
  const wanted = lots.blocos
    .filter((b) => !lots.loaded.has(b.bairro))
    .map((b) => {
      const [x0, z0, x1, z1] = b.bbox;
      const dx = Math.max(x0 - t.x, 0, t.x - x1);
      const dz = Math.max(z0 - t.z, 0, t.z - z1);
      return { order: b.bairro, d: Math.hypot(dx, dz) };
    })
    .filter((b) => b.d <= radius)
    .sort((a, b) => a.d - b.d);
  for (const b of wanted.slice(0, Math.max(0, STREAM_PARALLEL - lots.pending))) loadBairro(b.order);
}

const lotLayer = new THREE.Group();
lotLayer.visible = false;
scene.add(lotLayer);
const lotOutline = new THREE.LineLoop(
  new THREE.BufferGeometry(),
  new THREE.LineBasicMaterial({ color: 0xffffff }),
);
lotOutline.frustumCulled = false;
lotOutline.visible = false;
scene.add(lotOutline);

function pickLot(event) {
  if (!lots) return null;
  const ndc = new THREE.Vector2((event.clientX / innerWidth) * 2 - 1, -(event.clientY / innerHeight) * 2 + 1);
  const ray = new THREE.Raycaster();
  ray.setFromCamera(ndc, camera);
  const { origin, direction } = ray.ray;
  if (direction.y >= 0) return null;
  const t = -origin.y / direction.y;
  const x = origin.x + direction.x * t;
  const z = origin.z + direction.z * t;
  const key = `${Math.floor(x / LOT_CELL)},${Math.floor(z / LOT_CELL)}`;
  return (lots.grid.get(key) ?? []).find((i) => insidePolygon(x, z, lotRing(i))) ?? null;
}

function lotAt(x, z) {
  if (!lots) return null;
  const key = `${Math.floor(x / LOT_CELL)},${Math.floor(z / LOT_CELL)}`;
  return (lots.grid.get(key) ?? []).find((i) => insidePolygon(x, z, lotRing(i))) ?? null;
}

/** A ficha do sítio da área rural: "Venda de área rural", com o setor e a área em hectares. */
function showRural(i, zone, area, free) {
  const ficha = $('[data-ficha]');
  const r = lots.rural;
  const setor = lots.district[i] - r.bairros_inicio + 1;
  ficha.hidden = false;
  ficha.innerHTML = `${fichaCab(r.nome ?? 'Venda de área rural')}<dl>
    <dt>Situação</dt><dd>${free ? 'À venda' : 'Ocupado'}</dd>
    <dt>Sítio</dt><dd>PIT-${String(i + 1).padStart(6, '0')}</dd>
    <dt>Setor rural</dt><dd>${setor} de ${r.bairros}</dd>
    <dt>Zona</dt><dd>${zone.label}</dd>
    <dt>Área</dt><dd>${fmt.format(Math.round(area / 1000) / 10)} ha (${fmt.format(Math.round(area))} m²)</dd>
    <dt>Uso</dt><dd>Lavoura e criação</dd>
    <dt>Gabarito</dt><dd>${zone.max_height_m} m</dd>
    <dt>Preço</dt><dd>${fmt.format(Math.round(area * zone.price))} SCITY</dd></dl>
    <p class="muted" style="font-size:12px;margin:10px 0 0">À venda desde já, à parte dos bairros da cidade: cada jogador pode ter até 2 áreas rurais, além dos lotes. Chega-se pela estrada de terra.</p>`;
  const servidorAtivo = servidor?.decorateLot(i, ficha) ?? false;
  gestao?.decorateLot(i, ficha, servidorAtivo);
  mercado?.decorateLot(i, ficha);
}

function showLot(i) {
  const ficha = $('[data-ficha]');
  shownLot = i;
  if (i === null) {
    ficha.hidden = true;
    lotOutline.visible = false;
    return;
  }
  const ring = lotRing(i);
  lotOutline.geometry.setFromPoints(ring.map(([x, z]) => new THREE.Vector3(x, 4, z)));
  lotOutline.visible = true;
  highlight.visible = false;

  if (lots.civicLots.has(i)) {
    showCivic(i);
    return;
  }
  const zone = lots.zonas[lots.zones[i]];
  const area = lots.areas[i];
  const free = lots.vacant[i] === 1;
  const open = lots.isOpen(i);
  if (lots.isRural(i)) {
    showRural(i, zone, area, free);
    return;
  }
  const order = lots.district ? lots.district[i] : null;
  const total = lots.bairros.length;
  const status = !free ? 'Ocupado' : open ? 'À venda' : 'Bairro ainda fechado';
  const limiar = Math.round((lots.liberacao?.limiar ?? 0.7) * 100);
  const bairro =
    order === null
      ? ''
      : `<dt>Bairro</dt><dd>${order + 1} de ${total}</dd>` +
        (open ? '' : `<dt>Abre em</dt><dd>${order + 1 - lots.openCount}ª fase</dd>`);
  ficha.hidden = false;
  ficha.innerHTML = `${fichaCab(`Lote PIT-${String(i + 1).padStart(6, '0')}`)}<dl>
    <dt>Situação</dt><dd>${status}</dd>${bairro}
    <dt>Zona</dt><dd>${zone.label}</dd>
    <dt>Área</dt><dd>${fmt.format(Math.round(area))} m²</dd>
    <dt>Gabarito</dt><dd>${zone.max_height_m} m</dd>
    <dt>Coeficiente</dt><dd>${fmt.format(zone.far)}</dd>
    <dt>Recuo</dt><dd>${zone.setback_m} m</dd>
    <dt>Área construível</dt><dd>${fmt.format(Math.round(area * zone.far))} m²</dd>
    <dt>Preço</dt><dd>${fmt.format(Math.round(area * zone.price))} SCITY</dd></dl>
    ${free && !open ? `<p class="muted" style="font-size:12px;margin:10px 0 0">Cada bairro abre quando os já abertos passam de ${limiar}% vendidos, do centro para fora.</p>` : ''}`;
  // Com login, a situação real vem do world; a compra simulada da gestão sai de cena.
  const servidorAtivo = servidor?.decorateLot(i, ficha) ?? false;
  gestao?.decorateLot(i, ficha, servidorAtivo);
  // Mercado (E3.6): vender o lote que já está na carteira.
  mercado?.decorateLot(i, ficha);
}

/**
 * A ficha do Centro Administrativo. Ele fica num vão livre (sem lote embaixo, tools/scc-builder/bin/city-civic.js) ou,
 * numa cidade sem vão, sobre lotes que saíram da venda; `i` é o lote clicado, quando houver.
 */
function showCivic(i = null) {
  const ficha = $('[data-ficha]');
  const c = lots.civic;
  const [w, h, d] = c.modelo.tamanho_m;
  const terreno = c.lotes.length ? `${c.lotes.length} lotes unidos` : 'vão livre entre as quadras, sem lote';
  const nota = c.lotes.length
    ? 'Sede do governo da cidade, no centro. Os lotes dele saíram da venda.'
    : 'Sede do governo da cidade. Fica num vão entre as quadras: nenhum lote saiu da venda.';
  ficha.hidden = false;
  ficha.innerHTML = `${fichaCab(`🏛️ ${c.nome}`)}<dl>
    <dt>Situação</dt><dd>Prefeitura · não está à venda</dd>
    ${i != null ? `<dt>Lote</dt><dd>PIT-${String(i + 1).padStart(6, '0')}</dd>` : ''}
    <dt>Terreno</dt><dd>${terreno}</dd>
    <dt>Prédio</dt><dd>${fmt.format(Math.round(w))} × ${fmt.format(Math.round(d))} m, ${fmt.format(Math.round(h))} m</dd>
    <dt>Do centro</dt><dd>${fmt.format(c.distancia_do_centro_m)} m</dd></dl>
    <p class="muted" style="font-size:12px;margin:10px 0 0">${nota}</p>`;
}

async function loadCivic() {
  const c = lots?.civic;
  if (!c) return;
  await loadLotsFor(c.lotes);
  const lod = progressiveBuilding(c.modelo.lods.map((f) => `${BASE}/${f}`), c.centro, c.angulo, civicFacade);
  await lod.ready;

  const go = document.createElement('button');
  go.type = 'button';
  go.className = 'btn btn--ghost';
  go.style.cssText = 'width:100%;margin-top:10px';
  go.textContent = `🏛️ Ir ao ${c.nome}`;
  go.addEventListener('click', () => {
    controls.target.set(c.centro[0], 110, c.centro[1]);
    camera.position.set(c.centro[0] + 520, 330, c.centro[1] + 520);
    if (c.lotes.length) showLot(c.lotes[0]);
    else showCivic();
  });
  $('[data-layers]').after(go);
  return lod;
}

// ---------- Prédio com LOD progressivo ----------
// Chega primeiro o LOD mais leve (o último da lista); os mais detalhados só são
// baixados quando a câmera se aproxima. Vale para o Centro Administrativo e
// para os prédios de jogadores (teste dos 20 prédios do spike).
const LOD_DISTANCES = [0, 600, 1800];
const LOD_FETCH_AT = 2500;
const progressive = [];
const gltfLoader = new GLTFLoader().setMeshoptDecoder(MeshoptDecoder);
const gltfCache = new Map();
const MERGE = PARAMS.get('juntar') !== 'nao';
const loadScene = (url) => {
  if (!gltfCache.has(url)) gltfCache.set(url, gltfLoader.loadAsync(url).then((g) => (MERGE ? mergeByMaterial(g.scene) : g.scene)));
  return gltfCache.get(url).then((root) => root.clone());
};

/** Atributos quantizados (meshopt) viram Float32: a matriz do nó entra no vértice ao juntar. */
function toFloatAttributes(geometry) {
  const out = new THREE.BufferGeometry();
  for (const [name, attr] of Object.entries(geometry.attributes)) {
    const n = attr.count;
    const size = attr.itemSize;
    const array = new Float32Array(n * size);
    const get = [attr.getX, attr.getY, attr.getZ, attr.getW];
    for (let i = 0; i < n; i++) for (let c = 0; c < size; c++) array[i * size + c] = get[c].call(attr, i);
    out.setAttribute(name, new THREE.BufferAttribute(array, size));
  }
  if (geometry.index) out.setIndex(Array.from(geometry.index.array));
  return out;
}

/**
 * Junta as malhas de um prédio por material: o prédio de teste tem ~34 malhas,
 * e cada uma é uma chamada de desenho. Malha instanciada fica como está.
 * ?juntar=nao desliga, para comparar no spike.
 */
function mergeByMaterial(root) {
  root.updateMatrixWorld(true);
  const groups = new Map();
  const keep = [];
  root.traverse((o) => {
    if (!o.isMesh) return;
    if (o.isInstancedMesh || o.isSkinnedMesh || Array.isArray(o.material) || o.morphTargetInfluences) {
      keep.push(o);
      return;
    }
    const g = o.geometry;
    const key = `${o.material.uuid}|${Object.keys(g.attributes).sort().join(',')}|${g.index ? 'i' : 'n'}`;
    if (!groups.has(key)) groups.set(key, { material: o.material, meshes: [] });
    groups.get(key).meshes.push(o);
  });
  const out = new THREE.Group();
  for (const { material, meshes } of groups.values()) {
    const merged = mergeGeometries(meshes.map((m) => toFloatAttributes(m.geometry).applyMatrix4(m.matrixWorld)), false);
    if (merged) out.add(new THREE.Mesh(merged, material));
    else meshes.forEach((m) => keep.push(m));
  }
  for (const o of keep) {
    o.matrixWorld.decompose(o.position, o.quaternion, o.scale);
    out.add(o);
  }
  return out;
}

// A fachada do Centro Administrativo (a mesma do Unity, CidadePittsburg.Fachada): vidro azul espelhado, concreto e
// paredes em branco e o alumínio em grafite, pelo nome do material do glTF. O modelo não tem UV: o concreto fica liso
// aqui (no Unity, ganha a textura de concreto pela projeção da face).
const FACADE = {
  vidro: new THREE.MeshStandardMaterial({ name: 'Vidro azul espelhado', color: 0x5c99eb, metalness: 0.35, roughness: 0.08, envMapIntensity: 1.3 }),
  concreto: new THREE.MeshStandardMaterial({ name: 'Concreto branco', color: 0xf3f1ec, metalness: 0, roughness: 0.85 }),
  aluminio: new THREE.MeshStandardMaterial({ name: 'Alumínio grafite', color: 0x383d45, metalness: 0.85, roughness: 0.4 }),
};
function civicFacade(material) {
  const nome = (material?.name ?? '').toLowerCase();
  if (nome.includes('vidro') || nome.includes('glass')) return FACADE.vidro;
  if (['concreto', 'walls', 'default', 'paint'].some((k) => nome.includes(k))) return FACADE.concreto;
  if (nome.startsWith('alu')) return FACADE.aluminio;
  return material;
}

function progressiveBuilding(files, [x, z], angle, facade = null) {
  const lod = new THREE.LOD();
  lod.position.set(x, 3, z);
  lod.rotation.y = -angle;
  scene.add(lod);
  const levels = files.map((url, k) => ({ url, distance: LOD_DISTANCES[k] ?? LOD_DISTANCES.at(-1), object: null }));
  const coarsest = levels.at(-1);
  const show = () => {
    const have = levels.filter((l) => l.object);
    lod.levels.splice(0).forEach((l) => lod.remove(l.object));
    // O mais leve que já chegou cobre de 0 até o próximo nível que ainda falta.
    have.forEach((l, k) => lod.addLevel(l.object, k === 0 ? 0 : l.distance));
  };
  const load = (level) =>
    (level.loading ??= loadScene(level.url).then((obj) => {
      obj.traverse((o) => {
        if (!o.isMesh) return;
        o.castShadow = o.receiveShadow = true;
        // LOD simplificado sem normal (o tools/scc-optimize as tira nos níveis leves): sem ela, o material com luz fica
        // preto. Calcula aqui.
        if (!o.geometry.attributes.normal) o.geometry.computeVertexNormals();
        if (facade) o.material = Array.isArray(o.material) ? o.material.map(facade) : facade(o.material);
      });
      level.object = obj;
      show();
    }));
  lod.ready = load(coarsest);
  lod.upgrade = () => Promise.all(levels.map(load));
  lod.levelsLoaded = () => levels.filter((l) => l.object).length;
  progressive.push(lod);
  return lod;
}

function streamBuildings() {
  for (const lod of progressive) {
    if (lod.upgraded) continue;
    if (camera.position.distanceTo(lod.position) < LOD_FETCH_AT) {
      lod.upgraded = true;
      lod.upgrade();
    }
  }
}

function setupLotToggle() {
  const label = document.createElement('label');
  label.innerHTML = '<input type="checkbox" data-lotes> Lotes';
  lotToggle = label.querySelector('input');
  label.querySelector('input').addEventListener('change', async (e) => {
    const on = e.target.checked;
    if (on) await ensureLots(label);
    lotLayer.visible = on;
    if (!on) showLot(null);
  });
  $('[data-layers]').append(label);
}

// Uma carga só, compartilhada pela camada e pela gestão.
function ensureLots(label) {
  lotsPromise ??= (async () => {
    if (label) label.style.opacity = 0.5;
    await loadLots();
    if (label) label.style.opacity = 1;
    {
      const abertos = Math.min(lots.openCount, lots.bairros.length || 1);
      $('[data-resumo]').textContent += lots.bairros.length
        ? ` · ${fmt.format(lots.resumo.total)} lotes em ${lots.bairros.length} bairros · ${abertos} aberto${lots.rural ? ` e a área rural (${lots.rural.total} sítios)` : ''}, ${fmt.format(lots.forSale)} à venda`
        : ` · ${fmt.format(lots.resumo.total)} lotes, ${fmt.format(lots.resumo.vazios)} à venda`;
    }
  })();
  return lotsPromise;
}

const LABELS = { buildings: 'Prédios', roads: 'Ruas', water: 'Água', land: 'Uso do solo', rail: 'Ferrovias', ground: 'Terreno' };
const TUNE = {
  buildings: { roughness: 0.75, color: 0xdfe5ee },
  water: { roughness: 0.25, metalness: 0.1, color: 0x8fc7ea },
  roads: { roughness: 0.95, color: 0xffffff },
  land: { roughness: 1, color: 0xffffff },
  ground: { roughness: 1, color: 0xffffff },
  rail: { roughness: 0.8, color: 0xffffff },
};

function setupLayers(root) {
  const box = $('[data-layers]');
  root.traverse((o) => {
    if (!o.isMesh) return;
    o.frustumCulled = false;
    const key = o.parent?.name in TUNE ? o.parent.name : o.name.replace(/_\d+$/, '');
    const t = TUNE[key];
    if (t) { o.material.roughness = t.roughness; o.material.metalness = t.metalness ?? 0; o.material.color.set(t.color); }
    o.material.flatShading = true;
    o.material.side = THREE.DoubleSide;
  });
  for (const key of Object.keys(LABELS)) {
    const node = root.getObjectByName(key);
    if (!node) continue;
    const label = document.createElement('label');
    label.innerHTML = `<input type="checkbox" checked> ${LABELS[key]}`;
    label.querySelector('input').addEventListener('change', (e) => { node.visible = e.target.checked; });
    box.append(label);
  }
}

// O centro da mancha urbana vem do conversor; a base de 34 km é quase toda vazia.
function frameCity([cx, cz]) {
  controls.target.set(cx, 0, cz);
  camera.position.set(cx - 2200, 2000, cz + 2600);
  controls.update();
}

try {
  const [gltf, data] = await Promise.all([
    new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).loadAsync(`${BASE}/cidade.glb`),
    fetch(`${BASE}/predios.json`).then((r) => { if (!r.ok) throw new Error(r.status); return r.json(); }),
  ]);
  buildings = data.predios;
  indexBuildings(buildings);
  setupLayers(gltf.scene);
  setupLotToggle();
  scene.add(gltf.scene);
  frameCity(data.resumo.centro);
  // Cidade sem prédios: o que há para ver são os lotes.
  if (data.resumo.sem_predios) {
    lotToggle.checked = true;
    lotToggle.dispatchEvent(new Event('change'));
  }
  $('[data-resumo]').textContent = `${data.resumo.sem_predios ? 'Cidade sem prédios' : `${fmt.format(data.resumo.predios)} prédios`} · ${fmt.format(data.resumo.base_m / 1000)} km de base · ${fmt.format(data.resumo.glb_mb)} MB`;
  $('[data-aviso]').remove();
  // A gestão precisa dos lotes, com ou sem a camada ligada.
  await ensureLots(lotToggle.parentElement);
  const civicBuilding = await loadCivic().catch((err) => console.warn('Centro Administrativo não carregou', err));
  gestao = createGestao({
    THREE, scene, camera, controls, fmt,
    getLots: () => lots, lotRing, lotAt, showLot, currentLot: () => shownLot, loadLotsFor,
    loadGlb: (buffer) => new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).parseAsync(buffer, ''),
  });
  // Célula jogável (E1.6): login, avatar, THALER e turno pelos serviços.
  servidor = createServidor({ THREE, scene, lotRing, loadLotsFor, showLot, walkTo: (i) => walkToLot(i), enterLot: (i) => visitLot(i) });
  // Cortinas laterais: o jogo começa aberto; as camadas, fechadas (abrem pela aba na borda).
  createCortinas([
    { name: 'jogo', el: document.querySelector('.servidor'), label: 'Jogo', icon: '🎮', open: true },
    { name: 'camadas', el: document.querySelector('.layers'), label: 'Camadas', icon: '🗺️' },
  ]);
  // Mercado (E3.6): listagens do Marketplace, compra e venda pela carteira.
  mercado = createMercado({
    getSession: () => servidor.getSession(),
    showLot,
    focusLot: async (i) => {
      await loadLotsFor([i]);
      const [x, z] = lotCenter(i);
      controls.target.set(x, 0, z);
      camera.position.set(x - 160, 220, z + 160);
      showLot(i);
    },
  });
  // Multiplayer (E2.7): outros jogadores do bairro e o chat, pelo serviço realtime.
  const multiplayer = createMultiplayer({
    THREE, scene, camera, controls, lotAt, getLots: () => lots,
    getSession: () => servidor.getSession(), getAvatar: () => servidor.getData().avatar,
    getStreetView: () => streetView,
    // Dirigindo o próprio carro: o carro vai para os outros jogadores (modo drive do realtime).
    getPlayerCar: () => playerCar,
  });
  // Street view: arrastar o boneco do canto até uma rua e caminhar só pelas ruas.
  const roadsMesh = gltf.scene.getObjectByName('roads');
  if (roadsMesh?.isMesh) {
    streetView = createStreetView({
      THREE, scene, camera, controls, canvas, roads: roadsMesh,
      loadGltf: (url) => new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).loadAsync(url),
      onPlaceClick: (p) => clickPlace(p),
      // A câmera e a calçada desviam dos prédios: os de LOD (Centro Administrativo, spike) e os da gestão.
      blockers: () => [...progressive, gestao?.group, streetMarket?.group, ...(streetStores?.groups ?? []), ...(workplaces?.groups ?? []), ...(houses?.blockers() ?? [])],
      // O salão do Mercado da Prefeitura (mercado-rua.js): anda-se dentro dele, na altura do meio-fio.
      extraWalkable: (x, z) => !!streetMarket?.walkable(x, z) || !!streetStores?.walkable(x, z) || !!workplaces?.walkable(x, z) || !!plazas?.walkable(x, z) || !!houses?.walkable(x, z),
      // A casa vem primeiro: dentro dela, o chão é o do andar (interior-casa.js).
      extraFloor: (x, z) => houses?.floorAt(x, z) ?? streetMarket?.floorAt(x, z) ?? streetStores?.floorAt(x, z) ?? workplaces?.floorAt(x, z) ?? plazas?.floorAt(x, z) ?? null,
      cameraClamp: (p, h) => houses?.cameraClamp(p, h),
      clickY: () => houses?.clickY() ?? null,
      findPathOverride: (a, b) => houses?.findPath(a, b),
      // As ruas com as curvas do grafo (ruas-grafo.js): a calçada e a guia acompanham a fita do kit.
      roadShape: () => roadGraph?.shape?.() ?? null,
      extraBlocked: (x, z) => !!roundabouts?.isIsland(x, z),
    });
    // A árvore da calçada (plátano comprado, fora do git): sem o arquivo, ficam as árvores procedurais.
    if (PARAMS.get('arvore') !== '0')
      new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).loadAsync('../../.local/modelos/arvore/arvore.glb')
        .then((g) => streetView.treeModel(g.scene))
        .catch(() => {});
    // Mercado na rua (fase 2): entra-se pela porta, pega-se o pacote na gôndola e paga-se no caixa.
    streetView.isRoad(0, 0); // monta o índice das ruas, para saber a altura do chão
    streetMarket = createStreetMarket({ THREE, scene, city: 'pittsburg', groundY: streetView.groundY(), servidor, streetView });
    streetStores = createStreetStores({ THREE, scene, city: 'pittsburg', groundY: streetView.groundY(), servidor, streetView });
    workplaces = createWorkplaces({ THREE, scene, city: 'pittsburg', groundY: streetView.groundY(), servidor, streetView });
    // Praças (mundo aberto): a Praça da Prefeitura nos lotes do Centro Administrativo, que não estão à venda.
    const civicPlaza = lots?.civic && (() => {
      const c = lots.civic;
      const [w, , d] = c.modelo.tamanho_m;
      const def = {
        id: 'praca-prefeitura', name: 'Praça da Prefeitura', center: c.centro,
        rings: c.lotes.map((i) => lotRing(i)),
        hole: { x: c.centro[0], z: c.centro[1], angle: c.angulo, w, d },
        // Os lotes vizinhos (das células da grade de lotes em volta), para o recuo não entrar neles.
        others: () => {
          const near = new Set();
          const xs = c.lotes.flatMap((i) => lotRing(i));
          const [ax, az, bx, bz] = xs.reduce((b, [x, z]) => [Math.min(b[0], x), Math.min(b[1], z), Math.max(b[2], x), Math.max(b[3], z)], [Infinity, Infinity, -Infinity, -Infinity]);
          for (let gx = Math.floor((ax - 10) / LOT_CELL); gx <= Math.floor((bx + 10) / LOT_CELL); gx++) {
            for (let gz = Math.floor((az - 10) / LOT_CELL); gz <= Math.floor((bz + 10) / LOT_CELL); gz++) {
              for (const i of lots.grid.get(`${gx},${gz}`) ?? []) if (!lots.civicLots.has(i)) near.add(i);
            }
          }
          return [...near].map((i) => lotRing(i));
        },
      };
      return () => [def];
    })();
    if (civicPlaza && PARAMS.get('pracas') !== '0') plazas = createPlazas({ THREE, scene, streetView, list: civicPlaza, paving: () => cc0?.set('pedra') });
    // Cidade viva (fase 3): gente nas calçadas, só deste navegador. ?pedestres=0 desliga.
    // Semáforos (fase 3): nos cruzamentos com duas ou mais faixas. ?semaforos=0 desliga.
    if (PARAMS.get('semaforos') !== '0') signals = createSignals({ THREE, scene, streetView });
    if (PARAMS.get('pedestres') !== '0') pedestrians = createPedestrians({ THREE, scene, streetView, cars: () => traffic?.positions() ?? [], buses: () => traffic?.buses() ?? [], signals });
    // Trânsito (fase 3): carros do cliente na mão direita. ?transito=0 desliga.
    // Sons (fase 3): sintetizados, começam no primeiro gesto. ?som=0 tira o botão e o áudio.
    if (PARAMS.get('som') !== '0') sounds = createSounds({ streetView, camera, cars: () => [...(traffic?.positions() ?? []), ...(playerCar?.driving() ? [playerCar.position()] : [])], signals: () => signals });
    if (PARAMS.get('transito') !== '0') traffic = createTraffic({ THREE, scene, streetView, graph: () => roadGraph?.graph(), others: () => multiplayer.obstacles?.() ?? [], walkers: () => pedestrians?.onRoad() ?? [], signals: () => signals?.arms() ?? [], extra: () => [...(playerCar && !playerCar.driving() && playerCar.position() ? [playerCar.position()] : []), ...(rides?.obstacles() ?? [])] });
    // O próprio carro (fase 4): o combustível de cada saída sai pelo game-core (POST /v1/avatars/:id/drive).
    playerCar = createPlayerCar({ THREE, scene, streetView, servidor, cars: () => traffic?.positions() ?? [], walkers: () => pedestrians?.onRoad() ?? [] });
    // Embarcar no ônibus: a passagem sai pelo game-core (POST /v1/avatars/:id/bus-ride).
    if (traffic) busRide = createBusRide({ streetView, traffic, servidor });
    roadGraph = createRoadGraph({ THREE, scene, streetView, show: PARAMS.get('grafo') === '1' });
    // Rotatórias nos finais de rua (tools/scc-builder/bin/city-roundabouts.js); sem o arquivo, nada muda. ?rotatorias=0 desliga.
    if (PARAMS.get('rotatorias') !== '0') {
      fetch(`${BASE}/rotatorias.json`)
        .then((r) => (r.ok ? r.json() : null))
        .then((data) => {
          if (!data?.rotatorias?.length) return;
          roundabouts = createRoundabouts({ THREE, scene, groundY: streetView.groundY(), list: data.rotatorias, mergeGeometries });
          roadGraph.setRoundabouts(data.rotatorias);
          // A planta das ilhas (comprada, fora do git): sem o arquivo, ficam os coqueiros.
          if (PARAMS.get('planta') !== '0')
            new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).loadAsync('../../.local/modelos/monstera/monstera.glb')
              .then((g) => roundabouts.setModel(g.scene))
              .catch(() => {});
        })
        .catch(() => {});
    }
    if (PARAMS.get('kit') !== '0') roadKit = createRoadKit({ THREE, scene, streetView, roadGraph, roads: roadsMesh, loadGltf: (url) => new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).loadAsync(url) });
    if (PARAMS.get('cc0') !== '0') {
      cc0 = createCC0({ THREE, renderer, scene });
      cc0.ready.then(() => {
        cc0.dressRoads(roadsMesh);
        cc0.dress(streetView.sidewalkMaterial(), 'concreto');
        streetLightAt = 0; // reaplica a luz já com o ambiente
      });
    }
    // Minimapa e GPS (fase 4): os lugares do jogo na rua são os destinos. ?minimapa=0 desliga.
    let phonePlaces = () => [];
    if (PARAMS.get('minimapa') !== '0') {
      const places = () => [
        ...(streetStores?.debug().stores ?? []).map((s) => ({ id: s.id, label: s.id === 'loja' ? 'Loja do jogo' : 'Farmácia', x: s.door[0], z: s.door[1] })),
        ...(streetMarket ? [(([x, z]) => ({ id: 'mercado', label: 'Mercado da Prefeitura', x, z }))(streetMarket.debug().toWorld(0, -1.5))] : []),
        // O trabalho: o prédio do setor da profissão do avatar (aparece quando o avatar carrega).
        ...(workplaces?.myPlace() ? [workplaces.myPlace()] : []),
        ...(plazas?.places() ?? []),
      ];
      phonePlaces = places;
      // O minimapa vai para dentro do celular (app Mapas): o canto da tela fica livre. ?minimapa=tela o deixa no canto.
      minimap = createMinimap({ streetView, places, cars: () => traffic?.positions() ?? [], peds: () => pedestrians?.debug().peds ?? [], signals: () => signals, docked: PARAMS.get('minimapa') !== 'tela' });
    }
    weather = createWeather({ THREE, scene, camera, streetView, sky, sounds: () => sounds });
    // EWgo (carro por aplicativo): a corrida é paga no embarque pelo game-core. ?ewgo=0 desliga.
    if (PARAMS.get('ewgo') !== '0') rides = createRideApp({ THREE, scene, streetView, servidor });
    // Biblioteca de imóveis: a casa de cada lote com imóvel, com a frente para a rua; "E Entrar" na porta.
    if (PARAMS.get('imoveis') !== '0') {
      houses = createHouses({
        THREE, scene, streetView,
        loadGltf: (url) => new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).loadAsync(url),
        lotRing, lotNear,
        districtOf: (i) => lots?.district?.[i] ?? null,
        fetchDistrict: (d) => servidor.districtProperties(d),
        // Entra na própria casa, no lugar; ?casa=escritorio volta ao interior genérico (escritorio.html).
        onEnter: (i) => void visitLot(i),
        onUse: useHouse,
      });
    }
    // Celular (C): carteira, status, GPS, carro, chat e mapa, sem sair da rua.
    phone = createPhone({ streetView, servidor, minimap, places: () => phonePlaces(), playerCar, weather: () => weather?.current(), chat: multiplayer.chat, rides });
    // Volta de uma visita: ?rua=x,z,rumo põe o avatar de novo na rua, onde estava.
    const rua = PARAMS.get('rua')?.split(',').map(Number);
    if (rua?.length === 3 && rua.every(Number.isFinite)) {
      // 60 m: a porta de uma casa (imoveis.js) pode ficar longe da rua, no fim do caminho de entrada.
      const p = streetView.nearestRoad(rua[0], rua[1], 60);
      if (p && streetView.enterAt(p.x, p.z)) streetView.look(rua[2]);
      history.replaceState(null, '', location.pathname);
    }
  }
  window.__pittsburg = { scene, camera, controls, renderer, buildings, light: () => streetLight, market: () => streetMarket, stores: () => streetStores, workplaces: () => workplaces, pedestrians: () => pedestrians, traffic: () => traffic, signals: () => signals, sounds: () => sounds, busRide: () => busRide, minimap: () => minimap, phone: () => phone, weather: () => weather, plazas: () => plazas, rides: () => rides, houses: () => houses, cc0: () => cc0, roadGraph: () => roadGraph, roundabouts: () => roundabouts, roadKit: () => roadKit, playerCar: () => playerCar, pick, showBuilding, pickLot, showLot, getLots: () => lots, gestao, civicBuilding, progressiveBuilding, loadLotsFor, servidor, multiplayer, streetView, lotAt, mercado };

  // Spike E0.9: ?spike (ou ?spike=20) mede download, FPS e 20 prédios com LOD.
  const spikeParam = new URLSearchParams(location.search).get('spike');
  if (spikeParam !== null && lots?.civic) {
    const { runSpike, measureFrames } = await import('./spike.js');
    const c = lots.civic;
    runSpike(
      {
        progressiveBuilding,
        center: c.centro,
        measureFrames: (s) => measureFrames(renderer, s),
        quality: () => ({ escala: QUALITY.scale, profundidade: QUALITY.depth, adaptativa: QUALITY.adaptive, juntar: MERGE, limiteDaTela: QUALITY.capped }),
        lookAt: (x, z, dist) => {
          controls.target.set(x, 60, z);
          camera.position.set(x + dist * 0.7, dist * 0.55, z + dist * 0.7);
        },
        gpu: () => {
          const gl = renderer.getContext();
          const ext = gl.getExtension('WEBGL_debug_renderer_info');
          return ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : 'desconhecida';
        },
      },
      { count: Number(spikeParam) || 20, files: c.modelo.lods.map((f) => `${BASE}/${f}`) },
    );
  }
} catch (error) {
  console.error(error);
  $('[data-aviso]').innerHTML = `<div class="glass">Cidade não encontrada. Gere com:<br><code>node tools/scc-builder/bin/city-import.js Pittsburg.obj .local/cidades/pittsburg</code></div>`;
}

addEventListener('resize', () => {
  camera.aspect = innerWidth / innerHeight;
  camera.updateProjectionMatrix();
  renderer.setSize(innerWidth, innerHeight);
});
let lastStream = 0;
let lastFrame = 0;
const frameTimes = [];
let easy = 0;
// Uma vez por segundo, ajusta a resolução pelo tempo de quadro. Quadro cravado
// num valor (ex.: 33,3 ms com pouca variação) é o limite da tela ou do aparelho,
// como o Modo de Pouca Energia do iPhone, que trava em 30 FPS: não é
// sobrecarga, então a resolução não cai por causa dele.
function adaptResolution(now) {
  if (lastFrame) frameTimes.push(now - lastFrame);
  lastFrame = now;
  if (!QUALITY.adaptive || frameTimes.reduce((a, b) => a + b, 0) < 1000) return;
  const sorted = [...frameTimes].sort((a, b) => a - b);
  frameTimes.length = 0;
  const median = sorted[sorted.length >> 1];
  const spread = sorted[Math.floor(sorted.length * 0.9)] - sorted[Math.floor(sorted.length * 0.1)];
  QUALITY.capped = spread < 2.5 && median > 18;
  let next = QUALITY.scale;
  if (!QUALITY.capped && median > 22 && QUALITY.scale > QUALITY.min) {
    next = Math.max(QUALITY.min, QUALITY.scale * 0.85);
    easy = 0;
  } else if ((median < 17.5 || QUALITY.capped) && QUALITY.scale < QUALITY.max && ++easy >= 3) {
    next = Math.min(QUALITY.max, QUALITY.scale * 1.1);
    easy = 0;
  }
  if (next !== QUALITY.scale) {
    QUALITY.scale = next;
    renderer.setPixelRatio(next);
  }
}

// Depth comum: o plano próximo acompanha a distância da câmera ao alvo, para a
// razão longe/perto ficar pequena e as camadas planas não piscarem.
function updateNearPlane() {
  if (DEPTH !== 'normal') return;
  const near = THREE.MathUtils.clamp(camera.position.distanceTo(controls.target) * 0.05, 2, 400);
  if (Math.abs(near - camera.near) / camera.near > 0.1) {
    camera.near = near;
    camera.updateProjectionMatrix();
  }
}

let svLast = 0;
renderer.setAnimationLoop((now) => {
  adaptResolution(now);
  gestao?.tick();
  const dt = svLast ? (now - svLast) / 1000 : 0;
  svLast = now;
  // No street view, a câmera segue o avatar; no mapa, os controles de órbita.
  updateLight(performance.now());
  streetMarket?.update();
  streetStores?.update();
  workplaces?.update();
  signals?.update(dt);
  pedestrians?.update(dt);
  traffic?.update(dt);
  sounds?.update(dt);
  busRide?.update();
  minimap?.update();
  phone?.update();
  weather?.update(dt);
  plazas?.update();
  rides?.update(dt);
  houses?.update();
  playerCar?.update(dt);
  roadGraph?.update();
  // Os coqueiros perto de onde se olha: o avatar no street view, o alvo da câmera no mapa.
  roundabouts?.update(streetView?.active() ? streetView.position() : controls.target, !streetView?.active() && lotLayer.visible);
  roadKit?.update();
  if (!streetView?.tick(dt)) {
    controls.update();
    updateNearPlane();
  }
  if (now - lastStream > 300) {
    lastStream = now;
    streamLots();
    streamBuildings();
  }
  renderer.render(scene, camera);
});
