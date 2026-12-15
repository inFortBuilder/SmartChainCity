/**
 * Monta a casa de um projeto `scc.projeto/v1` (ADR-0018) em Three.js: paredes, aberturas, molduras, extras e
 * telhado, gerados por código a partir das peças do SCC Kit. É a tradução do Obra/MontadorProjeto.cs do jogo, com os
 * mesmos números, para o SCC Builder desenhar a mesma casa que o jogo desenha.
 *
 * Sistema local da casa (o mesmo do jogo): o centro da planta na origem, o chão em y = 0; o eixo u da largura vira o
 * −x local e o v da profundidade o +z local; a frente fica em z = −profundidade/2, virada para −z. O jogo é de mão
 * esquerda e a web espelha o x (ParaUnity); a cena do editor (editor.js) desfaz isso com um grupo de escala z = −1,
 * e os números daqui ficam iguais aos do C#.
 *
 * PREMISSAS: as medidas das aberturas de cada peça; o recuo do vidro (12 cm); o beiral (40 cm); a altura dos
 * telhados (as do kit: duas águas 2,5 m, quatro águas 2 m, platibanda 1 m); ~45% das janelas acesas à noite.
 */
import * as THREE from 'three';

import { CORES, kit, TEXTURAS } from './kit.js';
import { celulaEm, LADOS, vaosDo } from './projeto.js';
import {
  copia,
  LUMINARIA,
  MODELO_DA_PECA,
  MODELO_DO_EXTRA,
  noiteModelos,
  tamanhoDe,
} from './modelos.js';

const RECESSO = 0.12;
const BEIRAL = 0.4;
const MOLDURA = 0.07;
const FRACAO_ACESA = 0.45;

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const UP = V(0, 1, 0);

// ------------------------------------------------------------------ medidas

export const meia = (vaos) => (vaos * kit.vao) / 2;
export const alturaTerreo = (p) => (p.terreo === 'comercial' ? kit.terreoComercial : kit.terreo);
export const baseDoAndar = (p, andar) =>
  andar === 0 ? 0 : alturaTerreo(p) + (andar - 1) * kit.andar;
export const alturaDoAndar = (p, andar) => (andar === 0 ? alturaTerreo(p) : kit.andar);
export const alturaCorpo = (p) => baseDoAndar(p, p.andares - 1) + alturaDoAndar(p, p.andares - 1);
export const alturaTelhado = (tipo) =>
  ({ duas_aguas: 2.5, quatro_aguas: 2, laje_platibanda: 1 })[tipo] ?? 0;

/** Uma face da casa: a origem do vão 0 no chão, o eixo em que os vãos crescem e a normal para fora. */
export function faceDo(p, lado) {
  const w = meia(p.vaosLargura);
  const d = meia(p.vaosProfundidade);
  switch (lado) {
    case 'frente':
      return { origem: V(w, 0, -d), eixo: V(-1, 0, 0), normal: V(0, 0, -1) };
    case 'fundos':
      return { origem: V(w, 0, d), eixo: V(-1, 0, 0), normal: V(0, 0, 1) };
    case 'esquerda':
      return { origem: V(w, 0, -d), eixo: V(0, 0, 1), normal: V(1, 0, 0) };
    default:
      return { origem: V(-w, 0, -d), eixo: V(0, 0, 1), normal: V(-1, 0, 0) };
  }
}

/** A abertura de uma peça: largura, peitoril e altura (sem abertura: null); `vidro` ou painel. */
function aberturaDe(peca, alturaAndar) {
  switch (peca) {
    case 'janela_simples':
      return { largura: 1.2, peitoril: 0.9, altura: 1.4, vidro: true };
    case 'janela_dupla':
      return { largura: 2.2, peitoril: 0.9, altura: 1.4, vidro: true, divisoria: true };
    case 'janela_alta':
      return { largura: 1.2, peitoril: 0.4, altura: 2.2, vidro: true };
    case 'sacada':
      return { largura: 1.6, peitoril: 0, altura: 2.3, vidro: true, divisoria: true };
    case 'porta_madeira':
      return { largura: 1.1, peitoril: 0, altura: 2.2 };
    case 'porta_vidro':
      return { largura: 1.4, peitoril: 0, altura: 2.4, vidro: true };
    case 'garagem':
      return { largura: 2.6, peitoril: 0, altura: 2.5 };
    case 'vitrine':
      return {
        largura: 2.6,
        peitoril: 0.4,
        altura: Math.max(1.5, alturaAndar - 1),
        vidro: true,
        divisoria: true,
      };
    case 'entrada_comercial':
      return {
        largura: 2.2,
        peitoril: 0,
        altura: Math.min(3, alturaAndar - 0.5),
        vidro: true,
        divisoria: true,
      };
    default:
      return null;
  }
}

export const ehPorta = (peca) =>
  peca === 'porta_madeira' || peca === 'porta_vidro' || peca === 'entrada_comercial';

// ------------------------------------------------------------------ malha

/** Acumula triângulos com normais duras e o UV pelo plano dominante de cada face (em metros). */
export class MalhaObra {
  constructor() {
    this.pos = [];
    this.uv = [];
  }

  tri(a, b, c) {
    const n = new THREE.Vector3().subVectors(b, a).cross(new THREE.Vector3().subVectors(c, a));
    for (const p of [a, b, c]) {
      this.pos.push(p.x, p.y, p.z);
      if (Math.abs(n.y) >= Math.max(Math.abs(n.x), Math.abs(n.z))) this.uv.push(p.x, p.z);
      else if (Math.abs(n.x) > Math.abs(n.z)) this.uv.push(p.z, p.y);
      else this.uv.push(p.x, p.y);
    }
  }

  quad(a, b, c, d) {
    this.tri(a, b, c);
    this.tri(a, c, d);
  }

  /** Caixa centrada em `c`, com meio tamanho `h`, girada `rumo` (rad) no plano: ux = (cos r, 0, −sin r). */
  caixa(c, h, rumo = 0) {
    const ux = V(Math.cos(rumo), 0, -Math.sin(rumo)).multiplyScalar(h.x);
    const uy = V(0, h.y, 0);
    const uz = V(Math.sin(rumo), 0, Math.cos(rumo)).multiplyScalar(h.z);
    const P = (x, y, z) =>
      c.clone().addScaledVector(ux, x).addScaledVector(uy, y).addScaledVector(uz, z);
    this.quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
    this.quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
    this.quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
    this.quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1));
    this.quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1));
    this.quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
  }

  get triangulos() {
    return this.pos.length / 9;
  }

  geometria() {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(this.pos, 3));
    g.setAttribute('uv', new THREE.Float32BufferAttribute(this.uv, 2));
    g.computeVertexNormals();
    g.computeBoundingBox();
    g.computeBoundingSphere();
    return g;
  }
}

class Malhas {
  constructor() {
    this.por = new Map();
    this.modelos = []; // as cópias dos modelos realistas (modelos.js), com os triângulos de cada uma
  }

  usar(copiaDoModelo) {
    if (copiaDoModelo) this.modelos.push(copiaDoModelo);
  }

  em(material) {
    if (!this.por.has(material)) this.por.set(material, new MalhaObra());
    return this.por.get(material);
  }
}

/** Quadrilátero com a face virada para `n` (a ordem dos vértices é acertada aqui). */
function quad(m, a, b, c, d, n) {
  const x = new THREE.Vector3().subVectors(b, a).cross(new THREE.Vector3().subVectors(c, a));
  if (x.dot(n) < 0) m.quad(d, c, b, a);
  else m.quad(a, b, c, d);
}

function tri(m, a, b, c, n) {
  const x = new THREE.Vector3().subVectors(b, a).cross(new THREE.Vector3().subVectors(c, a));
  if (x.dot(n) < 0) m.tri(c, b, a);
  else m.tri(a, b, c);
}

/** Uma água do telhado (de cima, para fora) e o forro do beiral (de baixo). */
function lados2(m, a, b, c, d) {
  const n = new THREE.Vector3().subVectors(b, a).cross(new THREE.Vector3().subVectors(d, a));
  if (n.y < 0) n.negate();
  quad(m, a, b, c, d, n);
  quad(m, a, b, c, d, n.clone().negate());
}

function tri2(m, a, b, c) {
  const n = new THREE.Vector3().subVectors(b, a).cross(new THREE.Vector3().subVectors(c, a));
  if (n.y < 0) n.negate();
  tri(m, a, b, c, n);
  tri(m, a, b, c, n.clone().negate());
}

/** Caixa alinhada com a face: `h.x` no eixo da face, `h.y` na altura, `h.z` na normal. */
function caixaNa(m, f, c, h) {
  const rumo = Math.atan2(f.eixo.z, f.eixo.x);
  m.caixa(c, h, -rumo);
}

/** Sorteio fixo por célula (as mesmas janelas acesas a cada montagem). */
function sorteio(lado, andar, vao) {
  let k = 0;
  for (const ch of lado) k = (Math.imul(k, 31) + ch.charCodeAt(0)) | 0;
  k = (k + andar * 977 + vao * 7919) | 0;
  k ^= k >>> 13;
  k = Math.imul(k, 0x5bd1e995);
  return (k & 0xffff) / 65535;
}

// ------------------------------------------------------------------ montagem

/**
 * A casa do projeto: um grupo com uma malha por material (o nome da malha é o id do material).
 * @returns {{grupo: THREE.Group, portaLocal: THREE.Vector3, largura: number, profundidade: number, altura: number, triangulos: number}}
 */
export function montar(p, materiais = materiaisPadrao()) {
  const m = new Malhas();
  const w = meia(p.vaosLargura);
  const d = meia(p.vaosProfundidade);
  const h = alturaCorpo(p);
  const res = {
    largura: w * 2,
    profundidade: d * 2,
    altura: h + alturaTelhado(p.cobertura),
    portaLocal: V(0, 0, -d),
    triangulos: 0,
  };
  let portaAchada = false;

  // Embasamento e cintas entre os andares.
  m.em('concreto').caixa(V(0, 0.15, 0), V(w + 0.04, 0.15, d + 0.04));
  for (let a = 1; a < p.andares; a++)
    m.em(p.moldura).caixa(V(0, baseDoAndar(p, a), 0), V(w + 0.06, 0.09, d + 0.06));

  for (const lado of LADOS) {
    const f = faceDo(p, lado);
    for (let a = 0; a < p.andares; a++)
      for (let v = 0; v < vaosDo(p, lado); v++) {
        const c = celulaEm(p, lado, a, v);
        celula(m, p, f, lado, a, v, c);
        if (!portaAchada && lado === 'frente' && a === 0 && c && ehPorta(c.peca)) {
          portaAchada = true;
          res.portaLocal = f.origem.clone().addScaledVector(f.eixo, (v + 0.5) * kit.vao);
        }
      }
  }

  telhado(m, p, w, d, h);

  const grupo = new THREE.Group();
  grupo.name = 'Projeto';
  for (const [id, malha] of m.por) {
    const mesh = new THREE.Mesh(malha.geometria(), materiais(id));
    mesh.name = id;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    res.triangulos += malha.triangulos;
    grupo.add(mesh);
  }
  for (const c of m.modelos) {
    grupo.add(c.objeto);
    res.triangulos += c.triangulos;
  }
  res.grupo = grupo;
  return res;
}

function celula(m, p, f, lado, andar, vao, c) {
  const y0 = baseDoAndar(p, andar);
  const alt = alturaDoAndar(p, andar);
  const s0 = vao * kit.vao;
  const peca = c?.peca ?? 'parede_lisa';
  const parede =
    peca === 'parede_lisa' || peca === 'parede_pilastra' ? (c?.material ?? p.parede) : p.parede;
  const esquadria = c?.material ?? p.moldura;
  const ab = aberturaDe(peca, alt);
  const P = (s, y, prof = 0) =>
    f.origem
      .clone()
      .addScaledVector(f.eixo, s)
      .add(V(0, y, 0))
      .addScaledVector(f.normal, prof);

  if (!ab) {
    quad(
      m.em(parede),
      P(s0, y0),
      P(s0 + kit.vao, y0),
      P(s0 + kit.vao, y0 + alt),
      P(s0, y0 + alt),
      f.normal
    );
    if (peca === 'parede_pilastra')
      for (const s of [s0 + 0.15, s0 + kit.vao - 0.15])
        caixaNa(m.em(parede), f, P(s, y0 + alt / 2, 0.08), V(0.15, alt / 2, 0.08));
    extra(
      m,
      p,
      f,
      c,
      s0 + 0.4,
      s0 + kit.vao - 0.4,
      y0 + 0.9,
      y0 + Math.min(alt - 0.4, 2.4),
      y0,
      alt
    );
    return;
  }

  const sA = s0 + (kit.vao - ab.largura) / 2;
  const sB = sA + ab.largura;
  const yA = y0 + ab.peitoril;
  const yB = Math.min(y0 + alt - 0.15, yA + ab.altura);
  const mp = m.em(parede);
  const ex = f.eixo.clone().negate();
  // Com modelo realista, o vão fica mais fundo (o modelo entra na parede) e a moldura é a do modelo.
  const nomeModelo = MODELO_DA_PECA[peca];
  const tam = nomeModelo ? tamanhoDe(nomeModelo) : null;
  const rec = tam ? 0.32 : RECESSO;
  quad(mp, P(s0, y0), P(sA, y0), P(sA, y0 + alt), P(s0, y0 + alt), f.normal);
  quad(mp, P(sB, y0), P(s0 + kit.vao, y0), P(s0 + kit.vao, y0 + alt), P(sB, y0 + alt), f.normal);
  if (yA > y0) quad(mp, P(sA, y0), P(sB, y0), P(sB, yA), P(sA, yA), f.normal);
  quad(mp, P(sA, yB), P(sB, yB), P(sB, y0 + alt), P(sA, y0 + alt), f.normal);
  // O vão da abertura (as faces de dentro da parede).
  quad(mp, P(sA, yA), P(sA, yA, -rec), P(sA, yB, -rec), P(sA, yB), f.eixo);
  quad(mp, P(sB, yA), P(sB, yA, -rec), P(sB, yB, -rec), P(sB, yB), ex);
  quad(mp, P(sA, yB), P(sB, yB), P(sB, yB, -rec), P(sA, yB, -rec), V(0, -1, 0));
  if (yA > y0) quad(mp, P(sA, yA), P(sB, yA), P(sB, yA, -rec), P(sA, yA, -rec), UP);

  // O vidro (parte acesa à noite) ou o painel da porta.
  const acesa = ab.vidro && sorteio(lado, andar, vao) < FRACAO_ACESA;
  const fundo = ab.vidro ? (acesa ? 'vidro_aceso' : 'vidro') : esquadria;
  quad(m.em(fundo), P(sA, yA, -rec), P(sB, yA, -rec), P(sB, yB, -rec), P(sA, yB, -rec), f.normal);

  if (tam) {
    // A janela mantém a proporção (escala pela largura); a porta de enrolar estica para a abertura da garagem.
    const largura = sB - sA + 2 * MOLDURA;
    const kx = largura / tam.x;
    const ky = peca === 'garagem' ? (yB - y0 + 0.05) / tam.y : kx;
    const base = peca === 'garagem' ? y0 : yA - 0.05;
    m.usar(copia(nomeModelo, P((sA + sB) / 2, base), f.normal, V(kx, ky, 1), 0.2));
    if (peca === 'garagem') luminaria(m, f, P, sB, yB, s0);
    extra(m, p, f, c, sA, sB, yA, yB, y0, alt);
    return;
  }

  // A moldura em volta e a divisória do meio.
  const me = m.em(esquadria);
  const mh = MOLDURA / 2;
  caixaNa(me, f, P(sA - mh, (yA + yB) / 2, 0.02), V(mh, (yB - yA) / 2 + MOLDURA, 0.04));
  caixaNa(me, f, P(sB + mh, (yA + yB) / 2, 0.02), V(mh, (yB - yA) / 2 + MOLDURA, 0.04));
  caixaNa(me, f, P((sA + sB) / 2, yB + mh, 0.02), V((sB - sA) / 2, mh, 0.04));
  if (yA > y0) caixaNa(me, f, P((sA + sB) / 2, yA - mh, 0.06), V((sB - sA) / 2 + 0.05, mh, 0.08));
  if (ab.divisoria)
    caixaNa(me, f, P((sA + sB) / 2, (yA + yB) / 2, -RECESSO + 0.03), V(0.03, (yB - yA) / 2, 0.03));

  // A sacada: a laje para fora e o guarda-corpo.
  if (peca === 'sacada') {
    caixaNa(mp, f, P((sA + sB) / 2, y0 + 0.08, 0.5), V((sB - sA) / 2 + 0.3, 0.08, 0.5));
    caixaNa(me, f, P((sA + sB) / 2, y0 + 1, 0.97), V((sB - sA) / 2 + 0.3, 0.03, 0.03));
    for (let k = 0; k <= 6; k++)
      caixaNa(me, f, P(sA - 0.3 + (k * (sB - sA + 0.6)) / 6, y0 + 0.58, 0.97), V(0.02, 0.42, 0.02));
  }
  if (ehPorta(peca)) luminaria(m, f, P, sB, yB, s0);
  extra(m, p, f, c, sA, sB, yA, yB, y0, alt);
}

/** A luminária ao lado da porta, quando cabe na célula e o modelo está em uso. */
function luminaria(m, f, P, sB, yB, s0) {
  const tam = tamanhoDe(LUMINARIA);
  if (!tam || sB + 0.25 + tam.x / 2 > s0 + kit.vao) return;
  m.usar(copia(LUMINARIA, P(sB + 0.25, yB - 0.5), f.normal, V(1, 1, 1)));
}

function extra(m, p, f, c, sA, sB, yA, yB, y0, alt) {
  if (!c?.extra) return;
  const P = (s, y, prof = 0) =>
    f.origem
      .clone()
      .addScaledVector(f.eixo, s)
      .add(V(0, y, 0))
      .addScaledVector(f.normal, prof);
  if (c.extra === 'toldo_lona') {
    const ml = m.em(c.materialExtra ?? 'lona_verde');
    const a = sA - 0.2;
    const b = sB + 0.2;
    const alto = Math.min(y0 + alt - 0.05, yB + 0.35);
    const baixo = alto - 0.6;
    const a0 = P(a, alto);
    const b0 = P(b, alto);
    const b1 = P(b, baixo, 1.1);
    const a1 = P(a, baixo, 1.1);
    const n = new THREE.Vector3().subVectors(b0, a0).cross(new THREE.Vector3().subVectors(a1, a0));
    if (n.dot(UP) < 0) n.negate();
    quad(ml, a0, b0, b1, a1, n);
    quad(ml, a0, b0, b1, a1, n.clone().negate());
    for (const [o, i, e] of [
      [a0, a1, f.eixo.clone().negate()],
      [b0, b1, f.eixo.clone()],
    ]) {
      const parede = o.clone().add(V(0, -0.6, 0));
      tri(ml, o, i, parede, e);
      tri(ml, o, i, parede, e.clone().negate());
    }
    quad(ml, a1, b1, P(b, baixo - 0.2, 1.1), P(a, baixo - 0.2, 1.1), f.normal);
  } else if (c.extra === 'floreira') {
    const largura = Math.max(0.8, sB - sA);
    const y = yA > y0 + 0.3 ? yA - 0.35 : y0;
    const tam = tamanhoDe(MODELO_DO_EXTRA.floreira);
    if (tam) {
      // Floreiras inteiras lado a lado, na escala que completa a largura (sem esticar o modelo).
      const n = Math.max(1, Math.round(largura / tam.x));
      const k = largura / n / tam.x;
      const inicio = (sA + sB) / 2 - largura / 2;
      for (let i = 0; i < n; i++)
        m.usar(
          copia(
            MODELO_DO_EXTRA.floreira,
            P(inicio + ((i + 0.5) * largura) / n, y),
            f.normal,
            V(k, k, k)
          )
        );
      return;
    }
    caixaNa(m.em('concreto'), f, P((sA + sB) / 2, y + 0.15, 0.22), V(largura / 2, 0.15, 0.2));
    caixaNa(
      m.em('floreira'),
      f,
      P((sA + sB) / 2, y + 0.38, 0.22),
      V(largura / 2 - 0.04, 0.1, 0.17)
    );
  } else if (c.extra === 'marquise') {
    const y = y0 + Math.min(alt - 0.3, 3.2);
    const s0 = Math.floor(sA / kit.vao) * kit.vao;
    caixaNa(
      m.em(c.materialExtra ?? p.parede),
      f,
      P(s0 + kit.vao / 2, y, 0.8),
      V(kit.vao / 2, 0.08, 0.8)
    );
  }
}

function telhado(m, p, w, d, h) {
  const hr = alturaTelhado(p.cobertura);
  if (p.cobertura === 'laje_platibanda') {
    const mp = m.em(p.parede);
    quad(m.em('concreto'), V(w, h, -d), V(-w, h, -d), V(-w, h, d), V(w, h, d), UP);
    mp.caixa(V(0, h + hr / 2, -d + 0.1), V(w, hr / 2, 0.1));
    mp.caixa(V(0, h + hr / 2, d - 0.1), V(w, hr / 2, 0.1));
    mp.caixa(V(w - 0.1, h + hr / 2, 0), V(0.1, hr / 2, d - 0.2));
    mp.caixa(V(-w + 0.1, h + hr / 2, 0), V(0.1, hr / 2, d - 0.2));
    return;
  }
  const mt = m.em(p.telha);
  const mpar = m.em(p.parede);
  const W = w + BEIRAL;
  const D = d + BEIRAL;
  const y1 = h + hr;
  const A = V(W, h, -D);
  const B = V(-W, h, -D);
  const C = V(-W, h, D);
  const E = V(W, h, D);
  if (p.cobertura === 'duas_aguas') {
    // A cumeeira corre na largura (x); as empenas nas laterais.
    const r0 = V(W, y1, 0);
    const r1 = V(-W, y1, 0);
    lados2(mt, A, B, r1, r0);
    lados2(mt, C, E, r0, r1);
    tri(mpar, V(w, h, -d), V(w, h, d), V(w, h + hr, 0), V(1, 0, 0));
    tri(mpar, V(-w, h, d), V(-w, h, -d), V(-w, h + hr, 0), V(-1, 0, 0));
    return;
  }
  // Quatro águas: a cumeeira no lado maior (ou um ponto, na planta quadrada).
  if (W >= D) {
    const r0 = V(W - D, y1, 0);
    const r1 = V(-(W - D), y1, 0);
    lados2(mt, A, B, r1, r0);
    lados2(mt, C, E, r0, r1);
    tri2(mt, E, A, r0);
    tri2(mt, B, C, r1);
  } else {
    const r0 = V(0, y1, -(D - W));
    const r1 = V(0, y1, D - W);
    tri2(mt, A, B, r0);
    tri2(mt, C, E, r1);
    lados2(mt, E, A, r0, r1);
    lados2(mt, B, C, r1, r0);
  }
}

// ------------------------------------------------------------------ materiais

const cache = new Map();

/** O material de cada id (um por id, compartilhado). `noite` acende o vidro das janelas sorteadas. */
// As texturas do kit, carregadas uma vez (só no navegador: nos testes não há imagem).
const imagens = new Map();
const carregadas = new Map(); // as que já chegaram: o material novo as usa na hora (a miniatura não espera)
const pasta = `${import.meta.env?.BASE_URL ?? '/'}kit/texturas/`;
function textura(arquivo) {
  if (typeof document === 'undefined') return null;
  if (!imagens.has(arquivo)) {
    const promessa = new THREE.TextureLoader().loadAsync(`${pasta}${arquivo}.jpg`).then(
      (t) => {
        t.wrapS = t.wrapT = THREE.RepeatWrapping;
        t.colorSpace = THREE.SRGBColorSpace;
        t.anisotropy = 4;
        carregadas.set(arquivo, t);
        return t;
      },
      () => null
    );
    imagens.set(arquivo, promessa);
  }
  return imagens.get(arquivo);
}

/** Espera as texturas do kit (para a miniatura não sair sem elas). Sem navegador, resolve na hora. */
export const texturasProntas = () =>
  Promise.all([...new Set(Object.values(TEXTURAS).map((x) => x.arquivo))].map((a) => textura(a)));

export function materiaisPadrao() {
  return (id) => {
    if (!cache.has(id)) {
      const vidro = id.startsWith('vidro');
      const tx = TEXTURAS[id];
      const mat = new THREE.MeshStandardMaterial({
        color: tx && !tx.tingir ? 0xffffff : (CORES[id] ?? 0xcccccc),
        roughness: vidro ? 0.1 : id.startsWith('esquadria') ? 0.5 : 0.85,
        metalness: vidro ? 0.2 : 0,
        side: THREE.FrontSide,
      });
      mat.name = `obra_${id}`;
      // A textura chega depois: cada material tem a sua cópia, com a repetição pelos metros que a imagem cobre.
      const usar = (t) => {
        if (!t) return;
        mat.map = t.clone();
        mat.map.repeat.set(1 / tx.metros, 1 / tx.metros);
        mat.needsUpdate = true;
      };
      if (tx && carregadas.has(tx.arquivo)) usar(carregadas.get(tx.arquivo));
      else if (tx) textura(tx.arquivo)?.then(usar);
      cache.set(id, mat);
    }
    return cache.get(id);
  };
}

/** Acende (ou apaga) as janelas sorteadas, como o JanelasNoite do jogo. */
export function noite(acesa) {
  const m = materiaisPadrao()('vidro_aceso');
  m.emissive.setHex(acesa ? 0xffc780 : 0x000000);
  m.emissiveIntensity = acesa ? 1.6 : 0;
  noiteModelos(acesa);
}

// ------------------------------------------------------------------ escolha da célula

/** A célula da fachada que o raio (no sistema local da casa) acerta primeiro. */
export function acertar(p, raio) {
  let melhor = Infinity;
  let achada = null;
  const h = alturaCorpo(p);
  for (const l of LADOS) {
    const f = faceDo(p, l);
    const dn = raio.direction.dot(f.normal);
    if (dn >= -1e-4) continue;
    const t = new THREE.Vector3().subVectors(f.origem, raio.origin).dot(f.normal) / dn;
    if (t <= 0 || t >= melhor) continue;
    const q = raio.origin.clone().addScaledVector(raio.direction, t);
    const s = new THREE.Vector3().subVectors(q, f.origem).dot(f.eixo);
    if (s < 0 || s > vaosDo(p, l) * kit.vao || q.y < 0 || q.y > h) continue;
    melhor = t;
    let andar = 0;
    for (let a = p.andares - 1; a >= 0; a--)
      if (q.y >= baseDoAndar(p, a)) {
        andar = a;
        break;
      }
    achada = { lado: l, andar, vao: Math.min(vaosDo(p, l) - 1, Math.floor(s / kit.vao)) };
  }
  return achada;
}

/** O retângulo da célula (no sistema local): centro, normal, eixo, largura e altura. */
export function retangulo(p, lado, andar, vao) {
  const f = faceDo(p, lado);
  const alt = alturaDoAndar(p, andar);
  const centro = f.origem
    .clone()
    .addScaledVector(f.eixo, (vao + 0.5) * kit.vao)
    .add(V(0, baseDoAndar(p, andar) + alt / 2, 0))
    .addScaledVector(f.normal, 0.05);
  return { centro, normal: f.normal, eixo: f.eixo, largura: kit.vao, altura: alt };
}
