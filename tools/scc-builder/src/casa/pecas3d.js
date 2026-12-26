/**
 * O desenho das peças da casa modular, por código (caixas, cilindros e prismas) e com as texturas CC0 do kit. As plantas
 * são de folhagem.js: recortes de folhas, com a luz da copa e o vento.
 *
 * Cada peça é desenhada em volta da origem, no piso do andar (y = 0), com a frente para +z; a parede corre no eixo x.
 * Uma geometria por peça, dividida em grupos de material, serve para todas as cópias dela; montarCasa junta tudo por
 * material. Só o telhado muda com a
 * vizinhança: a ponta que não encosta em outro telhado ganha beiral.
 *
 * PREMISSAS: as medidas dos móveis; a inclinação do telhado (50%); o beiral de 35 cm nas pontas e na calha.
 */
import * as THREE from 'three';

import { MalhaObra } from '../projeto/montador.js';
import { ACABAMENTOS, ANDAR, GRADE, LAJE, PECAS } from './catalogo.js';
import { aplicarVento, FOLHAGEM, MalhaFolhagem, METROS_DO_ATLAS, PLANTAS } from './folhagem.js';

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const M = GRADE / 2;
const ESP = 0.2; // parede externa
const ESPI = 0.12; // parede interna
const BASE = -LAJE; // a parede cobre a borda do piso
const TOPO = ANDAR - LAJE;
const BEIRAL = 0.35;
const TELHA = 0.14;

// ------------------------------------------------------------------ materiais

const CORES = {
  interior: 0xf4f0e8,
  piso: 0xcfa577,
  deck: 0xc9a27a,
  concreto: 0xb9b7b0,
  pedra: 0xa8a297,
  forro: 0xfbfaf6,
  vidro: 0x9fc4d8,
  madeira: 0x8b5e3c,
  madeira_clara: 0xc79a68,
  branco: 0xf6f6f4,
  metal: 0xaeb4ba,
  preto: 0x23262b,
  tecido: 0x6f8299,
  tecido_claro: 0xe9e4da,
  manta: 0x9c4f4a,
  tapete: 0xb98f73,
  livros: 0x7a4b3a,
  folha_escura: 0x3a5f2e,
  folhagem: 0xffffff,
  grama: 0xffffff,
  terra: 0xffffff,
  barro: 0xa4603f,
  tronco: 0x6b4c34,
  agua: 0x3aa6c9,
  brasa: 0xe07b32,
  luz: 0xffe7b0,
  tijolo: 0xffffff,
};
const TEXTURAS = {
  piso: { desenho: 'tabua' },
  concreto: { textura: 'concreto', metros: 3 },
  pedra: { textura: 'concreto', metros: 1.5 },
  tijolo: { textura: 'tijolo', metros: 1.5 },
  grama: { textura: 'grama', metros: 1.5 },
  terra: { textura: 'terra', metros: 1 },
  [FOLHAGEM]: { textura: 'folhagem', metros: METROS_DO_ATLAS },
};

const imagens = new Map();
const esperas = [];

/** A textura do kit, repetida por metro. Fora do navegador (testes) ou sem o arquivo, fica a cor lisa. */
function textura(arquivo, metros) {
  const chave = `${arquivo}/${metros}`;
  if (!imagens.has(chave)) {
    let tx = null;
    if (typeof document !== 'undefined') {
      const url = `${import.meta.env.BASE_URL}kit/texturas/${arquivo}.${arquivo === FOLHAGEM ? 'webp' : 'jpg'}`;
      esperas.push(
        new Promise(
          (pronto) => (tx = new THREE.TextureLoader().load(url, pronto, undefined, pronto))
        )
      );
      tx.wrapS = tx.wrapT = THREE.RepeatWrapping;
      tx.colorSpace = THREE.SRGBColorSpace;
      tx.anisotropy = 4;
      tx.repeat.set(1 / metros, 1 / metros);
    }
    imagens.set(chave, tx);
  }
  return imagens.get(chave);
}

/** As tábuas da parede e do piso: uma linha de sombra a cada 20 cm. */
let tabuas = null;
function desenhoTabua() {
  if (tabuas) return tabuas;
  const n = 32;
  const px = new Uint8Array(n * 4);
  for (let i = 0; i < n; i++) {
    const v = i < 3 ? 150 + i * 25 : 238 + Math.round((i / n) * 17);
    px.set([v, v, v, 255], i * 4);
  }
  tabuas = new THREE.DataTexture(px, 1, n);
  tabuas.wrapS = tabuas.wrapT = THREE.RepeatWrapping;
  tabuas.colorSpace = THREE.SRGBColorSpace;
  tabuas.magFilter = THREE.LinearFilter;
  tabuas.minFilter = THREE.LinearMipmapLinearFilter;
  tabuas.generateMipmaps = true;
  tabuas.anisotropy = 8;
  tabuas.repeat.set(1, 1 / 0.2);
  tabuas.needsUpdate = true;
  return tabuas;
}

const materiais = new Map();

/** O material de um grupo da peça. Os quatro acabamentos (parede, telha, moldura, porta) vêm da casa. */
function materialDe(nome, cores) {
  const acabamento = ACABAMENTOS[nome]?.find((o) => o.id === cores[nome]);
  const chave = acabamento ? `${nome}:${acabamento.id}` : nome;
  if (!materiais.has(chave)) {
    const o = acabamento ?? TEXTURAS[nome] ?? {};
    const vidro = nome === 'vidro';
    const planta = nome === FOLHAGEM;
    const m = new THREE.MeshStandardMaterial({
      name: chave,
      color: acabamento?.cor ?? CORES[nome] ?? 0xff00ff,
      map: o.desenho ? desenhoTabua() : o.textura ? textura(o.textura, o.metros) : null,
      roughness: vidro || nome === 'agua' ? 0.1 : nome === 'metal' ? 0.4 : 0.85,
      metalness: nome === 'metal' ? 0.6 : 0,
      transparent: vidro,
      opacity: vidro ? 0.45 : 1,
      emissive: nome === 'luz' || nome === 'brasa' ? CORES[nome] : 0x000000,
      emissiveIntensity: 0.5,
      // O recorte da folha: o que é transparente na imagem não se desenha nem faz sombra.
      alphaTest: planta ? 0.4 : 0,
      side: planta ? THREE.DoubleSide : THREE.FrontSide,
      vertexColors: planta,
    });
    materiais.set(chave, planta ? aplicarVento(m) : m);
  }
  return materiais.get(chave);
}

// ------------------------------------------------------------------ ferramentas de desenho

class Desenho {
  constructor() {
    this.por = new Map();
  }

  em(material) {
    if (!this.por.has(material)) this.por.set(material, new MalhaObra());
    return this.por.get(material);
  }

  /** Caixa com a base em y, centrada em (x, z), com largura, altura e fundo. */
  caixa(mat, x, y, z, l, a, f, rumo = 0) {
    this.em(mat).caixa(V(x, y + a / 2, z), V(l / 2, a / 2, f / 2), rumo);
    return this;
  }

  /** Cilindro (ou cone, com `r2` no topo) em pé, com a base em y. */
  cilindro(mat, x, y, z, r, a, r2 = r, lados = 12) {
    const m = this.em(mat);
    const P = (i, raio, h) => {
      const t = (i / lados) * Math.PI * 2;
      return V(x + Math.cos(t) * raio, y + h, z + Math.sin(t) * raio);
    };
    for (let i = 0; i < lados; i++) {
      const [a0, a1, b0, b1] = [P(i, r, 0), P(i + 1, r, 0), P(i, r2, a), P(i + 1, r2, a)];
      if (r > 0) m.tri(a0, b1, a1);
      if (r2 > 0) m.tri(a0, b0, b1);
      if (r > 0) m.tri(V(x, y, z), a0, a1);
      if (r2 > 0) m.tri(V(x, y + a, z), b1, b0);
    }
    return this;
  }

  /** A folhagem da peça (folhagem.js). */
  planta(id) {
    const m = new MalhaFolhagem();
    PLANTAS[id](m);
    this.por.set(FOLHAGEM, m);
    return this;
  }

  /** Sólido com o perfil no plano (z, y), esticado de x0 a x1. O perfil dá a volta no sentido z+ → y+. */
  perfil(mat, x0, x1, pontos) {
    const m = this.em(mat);
    const n = pontos.length;
    const P = (x, [z, y]) => V(x, y, z);
    for (let i = 0; i < n; i++) {
      const [a, b] = [pontos[i], pontos[(i + 1) % n]];
      m.quad(P(x0, a), P(x1, a), P(x1, b), P(x0, b));
    }
    for (let i = 1; i < n - 1; i++) {
      m.tri(P(x0, pontos[0]), P(x0, pontos[i]), P(x0, pontos[i + 1]));
      m.tri(P(x1, pontos[0]), P(x1, pontos[i + 1]), P(x1, pontos[i]));
    }
    return this;
  }
}

/** Parede no eixo x com um vão opcional: { l: largura, y: peitoril, a: altura }. */
function paredeCom(d, { fora, dentro, esp, vao = null }) {
  // Meia espessura para cada lado: por fora o acabamento da casa, por dentro a pintura.
  const placa = (x, y, l, a) => {
    if (l <= 0 || a <= 0) return;
    d.caixa(fora, x, y, esp / 4, l, a, esp / 2);
    d.caixa(dentro, x, y, -esp / 4, l, a, esp / 2);
  };
  if (!vao) return placa(0, BASE, GRADE, ANDAR);
  const lado = (GRADE - vao.l) / 2;
  placa(-(vao.l + lado) / 2, BASE, lado, ANDAR);
  placa((vao.l + lado) / 2, BASE, lado, ANDAR);
  placa(0, BASE, vao.l, vao.y - BASE);
  placa(0, vao.y + vao.a, vao.l, TOPO - vao.y - vao.a);
  const g = 0.09;
  const f = esp + 0.06;
  if (vao.semMoldura) return;
  d.caixa('moldura', -vao.l / 2, vao.y, 0, g, vao.a, f);
  d.caixa('moldura', vao.l / 2, vao.y, 0, g, vao.a, f);
  d.caixa('moldura', 0, vao.y + vao.a - g / 2, 0, vao.l + g * 2, g, f);
  if (vao.y > 0) d.caixa('moldura', 0, vao.y - g / 2, 0, vao.l + g * 2, g, f + 0.08);
}

function janela(d, l, y, a, folhas) {
  paredeCom(d, { fora: 'parede', dentro: 'interior', esp: ESP, vao: { l, y, a } });
  d.caixa('vidro', 0, y, 0, l, a, 0.02);
  for (let i = 1; i < folhas; i++)
    d.caixa('moldura', -l / 2 + (l * i) / folhas, y, 0, 0.06, a, 0.06);
  d.caixa('moldura', 0, y + a / 2, 0, l, 0.05, 0.05);
}

function porta(d, material, esp, fora, dentro, l = 0.95) {
  paredeCom(d, { fora, dentro, esp, vao: { l, y: 0, a: 2.15 } });
  d.caixa(material, 0, 0, 0, l, 2.12, 0.05);
  for (const y of [0.25, 1.15]) d.caixa(material, 0, y, 0, l * 0.62, 0.7, 0.08);
  d.caixa('metal', l * 0.38, 1, 0, 0.05, 0.05, 0.16);
}

/** Uma água de telhado: a calha em z = +fundo/2 e a cumeeira em z = −fundo/2, com meia altura do fundo. */
function agua(d, fundo, { esq, dir }) {
  const alto = fundo / 2;
  const x0 = -M - (esq ? BEIRAL : 0);
  const x1 = M + (dir ? BEIRAL : 0);
  const z0 = fundo / 2 + BEIRAL;
  const y0 = BASE + 0.06 - BEIRAL / 2;
  const topo = BASE + 0.06 + alto;
  const zc = -fundo / 2;
  d.perfil('telha', x0, x1, [
    [z0, y0 + 0.04],
    [z0, y0 + TELHA],
    [zc, topo + TELHA],
    [zc, topo + 0.04],
  ]);
  // O forro do beiral e as tábuas das pontas.
  d.perfil('moldura', x0, x1, [
    [z0, y0],
    [z0, y0 + 0.04],
    [zc, topo + 0.04],
    [zc, topo],
  ]);
  d.caixa('moldura', (x0 + x1) / 2, y0 - 0.02, z0 + 0.02, x1 - x0, TELHA + 0.04, 0.05);
  const ponta = (x) =>
    d.perfil('moldura', x - 0.025, x + 0.025, [
      [z0, y0 - 0.05],
      [z0, y0 + TELHA + 0.01],
      [zc, topo + TELHA + 0.01],
      [zc, topo - 0.05],
    ]);
  if (esq) ponta(x0);
  if (dir) ponta(x1);
}

/** O triângulo da parede debaixo do telhado: sobe para +x. Os dois lados têm a cor de fora: por dentro é o sótão. */
function empena(d, l) {
  const m = d.em('parede');
  const [z0, z1] = [-ESP / 2, ESP / 2];
  const a = [-l / 2, BASE];
  const b = [l / 2, BASE];
  const c = [l / 2, BASE + l / 2 + 0.05];
  const P = ([x, y], z) => V(x, y, z);
  m.tri(P(a, z1), P(b, z1), P(c, z1));
  m.tri(P(a, z0), P(c, z0), P(b, z0));
  m.quad(P(b, z0), P(c, z0), P(c, z1), P(b, z1));
  m.quad(P(a, z0), P(a, z1), P(c, z1), P(c, z0));
}

const perna = (d, mat, x, z, a, e = 0.06) => d.caixa(mat, x, 0, z, e, a, e);
function pernas(d, mat, l, f, a, e) {
  for (const sx of [-1, 1])
    for (const sz of [-1, 1]) perna(d, mat, (sx * l) / 2, (sz * f) / 2, a, e);
}

function cadeira(d, x, z, rumo) {
  const c = Math.cos(rumo);
  const s = Math.sin(rumo);
  const em = (u, v) => [x + u * c + v * s, z - u * s + v * c];
  for (const u of [-0.18, 0.18])
    for (const v of [-0.18, 0.18]) {
      const [px, pz] = em(u, v);
      d.caixa('madeira', px, 0, pz, 0.05, 0.45, 0.05, rumo);
    }
  d.caixa('madeira', x, 0.43, z, 0.44, 0.05, 0.44, rumo);
  const [ex, ez] = em(0, -0.2);
  d.caixa('madeira', ex, 0.48, ez, 0.42, 0.45, 0.04, rumo);
}

function balcao(d, l = 1, f = 0.6) {
  d.caixa('preto', 0, 0, -0.03, l, 0.1, f - 0.08);
  d.caixa('branco', 0, 0.1, -0.01, l, 0.76, f - 0.04);
  for (const x of [-l / 4, l / 4]) {
    d.caixa('branco', x, 0.14, f / 2 - 0.03, l / 2 - 0.03, 0.68, 0.03);
    d.caixa('metal', x, 0.72, f / 2, l / 5, 0.02, 0.02);
  }
  d.caixa('pedra', 0, 0.86, 0, l, 0.04, f);
}

function cama(d, l) {
  const f = 2.05;
  d.caixa('madeira', 0, 0, 0, l, 0.3, f);
  d.caixa('madeira', 0, 0, -f / 2, l + 0.06, 1.05, 0.06);
  d.caixa('tecido_claro', 0, 0.3, 0.02, l - 0.06, 0.22, f - 0.08);
  d.caixa('manta', 0, 0.33, 0.3, l + 0.02, 0.21, f - 0.65);
  const n = l > 1.3 ? 2 : 1;
  for (let i = 0; i < n; i++)
    d.caixa(
      'branco',
      n === 1 ? 0 : (i - 0.5) * l * 0.48,
      0.52,
      -0.72,
      l > 1.3 ? 0.68 : 0.7,
      0.12,
      0.4
    );
}

function assento(d, l, lugares) {
  d.caixa('tecido', 0, 0.08, 0, l, 0.32, 0.9);
  d.caixa('tecido', 0, 0.4, -0.36, l, 0.42, 0.2);
  for (const s of [-1, 1]) d.caixa('tecido', s * (l / 2 - 0.1), 0.4, 0, 0.2, 0.2, 0.9);
  const w = (l - 0.4) / lugares;
  for (let i = 0; i < lugares; i++) {
    const x = -((l - 0.4) / 2) + w * (i + 0.5);
    d.caixa('tecido_claro', x, 0.4, 0.08, w - 0.03, 0.12, 0.7);
    d.caixa('tecido_claro', x, 0.52, -0.2, w - 0.06, 0.32, 0.14);
  }
  pernas(d, 'madeira', l - 0.15, 0.75, 0.08);
}

// ------------------------------------------------------------------ as peças

const DESENHOS = {
  /** O montante das quinas: não está no catálogo, a casa põe sozinha. */
  quina: (d) => d.caixa('moldura', 0, BASE, 0, ESP + 0.05, ANDAR, ESP + 0.05),
  piso(d) {
    d.caixa('piso', 0, -0.03, 0, GRADE, 0.03, GRADE);
    d.caixa('concreto', 0, BASE, 0, GRADE, LAJE - 0.03, GRADE);
  },
  forro: (d) => d.caixa('forro', 0, TOPO - 0.04, 0, GRADE, 0.03, GRADE),
  escada(d) {
    const n = 15;
    const h = ANDAR / n;
    const f = GRADE / n;
    // Sobe da frente (+z) para o fundo.
    for (let i = 0; i < n; i++) {
      const z = GRADE / 2 - f * (i + 0.5);
      d.caixa('madeira_clara', 0, h * (i + 1) - 0.05, z, 1, 0.05, f + 0.03);
      d.caixa('branco', 0, h * i, z - f / 2 + 0.01, 0.94, h - 0.05, 0.02);
      if (i % 2 === 0)
        for (const s of [-1, 1]) d.caixa('branco', s * 0.47, h * (i + 1), z, 0.04, 0.9, 0.04);
    }
    for (const s of [-1, 1])
      d.perfil('madeira', s * 0.47 - 0.035, s * 0.47 + 0.035, [
        [GRADE / 2, h + 0.85],
        [GRADE / 2, h + 0.93],
        [-GRADE / 2, ANDAR + 0.93],
        [-GRADE / 2, ANDAR + 0.85],
      ]);
    for (const s of [-1, 1])
      d.perfil('branco', s * 0.49 - 0.02, s * 0.49 + 0.02, [
        [GRADE / 2, 0],
        [GRADE / 2, h],
        [-GRADE / 2, ANDAR],
        [-GRADE / 2, ANDAR - 0.35],
        [GRADE / 2 - 0.35, 0],
      ]);
  },
  guarda_corpo(d) {
    d.caixa('moldura', 0, 0.92, 0, GRADE, 0.06, 0.09);
    d.caixa('moldura', 0, 0.1, 0, GRADE, 0.05, 0.06);
    for (let x = -M + 0.1; x < M; x += 0.2) d.caixa('moldura', x, 0.15, 0, 0.035, 0.78, 0.035);
    for (const s of [-1, 1]) d.caixa('moldura', s * (M - 0.05), 0, 0, 0.1, 1.04, 0.1);
  },
  deck(d) {
    d.caixa('concreto', 0, BASE, 0, GRADE - 0.1, LAJE - 0.05, GRADE - 0.1);
    for (let i = 0; i < 15; i++) d.caixa('deck', 0, -0.05, -M + 0.1 + i * 0.2, GRADE, 0.05, 0.185);
  },
  varanda(d) {
    DESENHOS.deck(d);
    for (const s of [-1, 1]) {
      d.caixa('moldura', s * (M - 0.12), 0, M - 0.15, 0.15, 2.2, 0.15);
      d.caixa('moldura', s * (M - 0.12), 2.02, M - 0.15, 0.24, 0.08, 0.24);
    }
    d.caixa('moldura', 0, 2.1, M - 0.15, GRADE, 0.18, 0.12);
    d.perfil('telha', -M, M, [
      [M + 0.3, 2.2],
      [M + 0.3, 2.3],
      [-M + 0.1, 2.76],
      [-M + 0.1, 2.66],
    ]);
    d.perfil('moldura', -M, M, [
      [M + 0.3, 2.14],
      [M + 0.3, 2.2],
      [-M + 0.1, 2.66],
      [-M + 0.1, 2.6],
    ]);
  },
  degraus: (d) => d.caixa('concreto', 0, BASE, 0, 1.5, 0.1, 0.5),

  parede: (d) => paredeCom(d, { fora: 'parede', dentro: 'interior', esp: ESP }),
  parede_janela: (d) => janela(d, 1.1, 0.85, 1.35, 1),
  parede_janela_dupla: (d) => janela(d, 2, 0.75, 1.45, 2),
  parede_janela_alta: (d) => janela(d, 0.8, 1.55, 0.65, 1),
  parede_porta(d) {
    porta(d, 'porta', ESP, 'parede', 'interior');
    d.caixa('preto', 0.85, 1.75, ESP / 2 + 0.05, 0.12, 0.28, 0.1);
    d.caixa('luz', 0.85, 1.79, ESP / 2 + 0.05, 0.08, 0.18, 0.12);
  },
  parede_porta_vidro(d) {
    paredeCom(d, { fora: 'parede', dentro: 'interior', esp: ESP, vao: { l: 1.8, y: 0, a: 2.2 } });
    d.caixa('vidro', 0, 0, 0, 1.8, 2.2, 0.02);
    for (const x of [-0.86, 0, 0.86]) d.caixa('moldura', x, 0, 0, 0.08, 2.2, 0.06);
    d.caixa('moldura', 0, 0, 0, 1.8, 0.12, 0.06);
  },
  parede_garagem(d) {
    paredeCom(d, { fora: 'parede', dentro: 'interior', esp: ESP, vao: { l: 2.6, y: 0, a: 2.3 } });
    for (let i = 0; i < 4; i++) {
      d.caixa('branco', 0, i * 0.57, 0, 2.6, 0.55, 0.06);
      for (const x of [-0.95, -0.32, 0.32, 0.95])
        d.caixa(i === 3 ? 'vidro' : 'branco', x, i * 0.57 + 0.1, 0.02, 0.5, 0.34, 0.07);
    }
  },
  interna: (d) => paredeCom(d, { fora: 'interior', dentro: 'interior', esp: ESPI }),
  interna_porta: (d) => porta(d, 'branco', ESPI, 'interior', 'interior', 0.85),
  interna_vao: (d) =>
    paredeCom(d, {
      fora: 'interior',
      dentro: 'interior',
      esp: ESPI,
      vao: { l: 1.8, y: 0, a: 2.3 },
    }),

  empena: (d) => empena(d, 3),
  empena_grande: (d) => empena(d, 6),
  laje(d) {
    d.caixa('concreto', 0, BASE, 0, GRADE, LAJE, GRADE);
  },
  platibanda(d) {
    d.caixa('parede', 0, BASE, 0, GRADE, 0.75, ESP);
    d.caixa('moldura', 0, BASE + 0.75, 0, GRADE, 0.06, ESP + 0.08);
  },
  chamine(d) {
    d.caixa('tijolo', 0, BASE, 0, 0.75, 3.4, 0.75);
    d.caixa('concreto', 0, BASE + 3.4, 0, 0.9, 0.1, 0.9);
    d.caixa('preto', 0, BASE + 3.5, 0, 0.35, 0.2, 0.35);
  },

  sofa: (d) => assento(d, 2.2, 3),
  poltrona: (d) => assento(d, 1, 1),
  mesa_centro(d) {
    d.caixa('madeira', 0, 0.38, 0, 1.1, 0.05, 0.6);
    d.caixa('madeira', 0, 0.14, 0, 0.98, 0.03, 0.48);
    pernas(d, 'madeira', 1, 0.5, 0.38);
    d.caixa('livros', 0.25, 0.43, 0.05, 0.25, 0.05, 0.18, 0.3);
  },
  tv(d) {
    d.caixa('madeira', 0, 0.08, 0, 1.8, 0.42, 0.42);
    for (const x of [-0.6, 0, 0.6]) d.caixa('madeira_clara', x, 0.13, 0.2, 0.55, 0.32, 0.03);
    d.caixa('preto', 0, 0.5, -0.05, 0.5, 0.03, 0.2);
    d.caixa('preto', 0, 0.58, -0.06, 1.35, 0.78, 0.05);
  },
  estante(d) {
    for (const s of [-1, 1]) d.caixa('madeira', s * 0.58, 0, 0, 0.04, 2, 0.32);
    d.caixa('madeira', 0, 0, -0.15, 1.2, 2, 0.02);
    for (let i = 0; i <= 5; i++) d.caixa('madeira', 0, i * 0.39, 0, 1.16, 0.04, 0.32);
    const cores = ['livros', 'tecido', 'manta', 'folha_escura', 'tecido_claro'];
    for (let i = 0; i < 5; i++)
      for (let k = 0; k < 4; k++)
        d.caixa(
          cores[(i + k) % 5],
          -0.42 + k * 0.27,
          i * 0.39 + 0.04,
          0.02,
          0.2,
          0.22 + 0.03 * ((i * k) % 3),
          0.2
        );
  },
  lareira(d) {
    d.caixa('tijolo', -0.6, 0, 0, 0.4, 1.1, 0.5);
    d.caixa('tijolo', 0.6, 0, 0, 0.4, 1.1, 0.5);
    d.caixa('tijolo', 0, 0.75, 0, 0.8, 0.35, 0.5);
    d.caixa('preto', 0, 0, -0.2, 0.8, 0.75, 0.08);
    d.caixa('madeira', 0, 1.1, 0.03, 1.8, 0.08, 0.6);
    for (const x of [-0.12, 0.12]) d.caixa('tronco', x, 0.02, 0, 0.5, 0.1, 0.1, x * 3);
    d.cilindro('brasa', 0, 0.1, 0, 0.16, 0.35, 0, 6);
  },
  tapete(d) {
    d.caixa('tapete', 0, 0, 0, 2.6, 0.02, 1.8);
    d.caixa('tecido_claro', 0, 0.005, 0, 2.3, 0.02, 1.5);
    d.caixa('tapete', 0, 0.01, 0, 2.15, 0.02, 1.35);
  },
  luminaria(d) {
    d.cilindro('preto', 0, 0, 0, 0.15, 0.03);
    d.cilindro('preto', 0, 0.03, 0, 0.015, 1.4);
    d.cilindro('luz', 0, 1.35, 0, 0.2, 0.28, 0.13);
  },
  planta(d) {
    d.cilindro('manta', 0, 0, 0, 0.16, 0.35, 0.21);
    d.cilindro('terra', 0, 0.33, 0, 0.18, 0.03);
    d.planta('planta');
  },
  escrivaninha(d) {
    d.caixa('madeira', 0, 0.72, -0.22, 1.4, 0.05, 0.62);
    d.caixa('madeira', -0.55, 0, -0.22, 0.28, 0.72, 0.56);
    d.caixa('madeira', 0.66, 0, -0.22, 0.05, 0.72, 0.56);
    d.caixa('preto', 0, 0.77, -0.35, 0.18, 0.12, 0.12);
    d.caixa('preto', 0, 0.88, -0.35, 0.62, 0.38, 0.03);
    d.caixa('branco', 0, 0.77, -0.08, 0.42, 0.02, 0.14);
    cadeira(d, 0.05, 0.3, Math.PI);
  },

  mesa_jantar(d) {
    d.caixa('madeira', 0, 0.72, 0, 1.6, 0.05, 0.9);
    pernas(d, 'madeira', 1.45, 0.75, 0.72, 0.08);
    for (const x of [-0.42, 0.42]) {
      cadeira(d, x, 0.68, Math.PI);
      cadeira(d, x, -0.68, 0);
    }
    d.cilindro('branco', 0, 0.77, 0, 0.12, 0.08, 0.17);
  },
  bancada: (d) => balcao(d),
  pia_cozinha(d) {
    balcao(d);
    d.caixa('metal', 0, 0.895, 0.02, 0.6, 0.01, 0.4);
    d.caixa('preto', 0, 0.9, 0.02, 0.5, 0.006, 0.3);
    d.cilindro('metal', 0, 0.9, -0.2, 0.02, 0.28, 0.02, 8);
    d.caixa('metal', 0, 1.16, -0.11, 0.03, 0.03, 0.2);
  },
  fogao(d) {
    d.caixa('metal', 0, 0, 0, 0.6, 0.88, 0.58);
    d.caixa('preto', 0, 0.2, 0.29, 0.48, 0.42, 0.02);
    d.caixa('metal', 0, 0.68, 0.31, 0.46, 0.03, 0.04);
    d.caixa('preto', 0, 0.88, 0, 0.58, 0.02, 0.56);
    for (const x of [-0.14, 0.14])
      for (const z of [-0.13, 0.13]) d.cilindro('metal', x, 0.9, z, 0.08, 0.015);
    // O exaustor, na parede.
    d.caixa('metal', 0, 1.6, -0.1, 0.6, 0.12, 0.4);
    d.caixa('metal', 0, 1.72, -0.18, 0.25, 0.7, 0.22);
  },
  geladeira(d) {
    d.caixa('metal', 0, 0, 0, 0.78, 1.8, 0.66);
    d.caixa('metal', 0, 0.04, 0.34, 0.75, 0.62, 0.04);
    d.caixa('metal', 0, 0.7, 0.34, 0.75, 1.07, 0.04);
    for (const [y, a] of [
      [0.4, 0.22],
      [0.8, 0.5],
    ])
      d.caixa('preto', -0.31, y, 0.38, 0.03, a, 0.04);
  },
  armario_alto(d) {
    d.caixa('branco', 0, 1.5, 0, 1, 0.72, 0.33);
    for (const s of [-1, 1]) {
      d.caixa('branco', s * 0.25, 1.52, 0.17, 0.47, 0.68, 0.03);
      d.caixa('metal', s * 0.06, 1.56, 0.2, 0.02, 0.14, 0.02);
    }
  },
  ilha(d) {
    d.caixa('branco', 0, 0, -0.2, 1.7, 0.88, 0.65);
    d.caixa('pedra', 0, 0.88, -0.1, 1.8, 0.05, 1);
    for (const x of [-0.55, 0, 0.55]) {
      d.cilindro('madeira', x, 0.62, 0.5, 0.17, 0.05);
      d.cilindro('preto', x, 0, 0.5, 0.025, 0.62, 0.025, 8);
      d.cilindro('preto', x, 0, 0.5, 0.17, 0.02);
    }
  },

  cama_casal: (d) => cama(d, 1.6),
  cama_solteiro: (d) => cama(d, 0.95),
  criado_mudo(d) {
    d.caixa('madeira', 0, 0, 0, 0.48, 0.5, 0.4);
    d.caixa('madeira_clara', 0, 0.28, 0.2, 0.42, 0.16, 0.02);
    d.caixa('madeira_clara', 0, 0.08, 0.2, 0.42, 0.16, 0.02);
    d.cilindro('metal', 0, 0.5, 0, 0.05, 0.18, 0.03);
    d.cilindro('luz', 0, 0.66, 0, 0.13, 0.2, 0.09);
  },
  guarda_roupa(d) {
    d.caixa('madeira', 0, 0, 0, 1.8, 2.15, 0.58);
    for (const x of [-0.6, 0, 0.6]) {
      d.caixa('madeira_clara', x, 0.1, 0.29, 0.57, 1.98, 0.03);
      d.caixa('metal', x + 0.22, 1, 0.32, 0.02, 0.2, 0.02);
    }
  },
  comoda(d) {
    d.caixa('madeira', 0, 0, 0, 1.2, 0.85, 0.46);
    for (let i = 0; i < 3; i++)
      for (const s of [-1, 1])
        d.caixa('madeira_clara', s * 0.29, 0.08 + i * 0.25, 0.23, 0.55, 0.22, 0.02);
    d.caixa('madeira', 0, 0.95, -0.2, 0.8, 0.95, 0.04);
    d.caixa('vidro', 0, 1, -0.17, 0.7, 0.85, 0.01);
  },

  vaso(d) {
    d.caixa('branco', 0, 0.35, -0.24, 0.42, 0.42, 0.18);
    d.cilindro('branco', 0, 0, 0.08, 0.13, 0.38, 0.2);
    d.cilindro('branco', 0, 0.38, 0.08, 0.22, 0.04);
  },
  pia_banheiro(d) {
    d.caixa('madeira_clara', 0, 0.1, 0, 0.86, 0.7, 0.45);
    d.caixa('branco', 0, 0.8, 0, 0.9, 0.06, 0.5);
    d.cilindro('metal', 0, 0.86, 0.02, 0.17, 0.008);
    d.cilindro('metal', 0, 0.86, -0.17, 0.02, 0.16, 0.02, 8);
    d.caixa('moldura', 0, 1.1, -0.23, 0.76, 0.9, 0.03);
    d.caixa('vidro', 0, 1.14, -0.21, 0.68, 0.82, 0.01);
  },
  banheira(d) {
    d.caixa('branco', 0, 0, 0, 1.7, 0.5, 0.78);
    d.caixa('agua', 0, 0.49, 0, 1.45, 0.015, 0.55);
    d.caixa('metal', -0.75, 0.5, 0, 0.05, 0.16, 0.05);
    d.caixa('metal', -0.68, 0.64, 0, 0.18, 0.03, 0.04);
  },
  chuveiro(d) {
    d.caixa('branco', 0, 0, 0, 1, 0.08, 1);
    d.caixa('vidro', 0, 0.08, 0.48, 1, 1.9, 0.015);
    d.caixa('vidro', 0.48, 0.08, 0, 0.015, 1.9, 0.96);
    d.caixa('metal', 0, 1.98, 0.48, 1, 0.03, 0.03);
    d.caixa('metal', 0.48, 1.98, 0, 0.03, 0.03, 1);
    d.caixa('metal', 0, 0.9, -0.46, 0.03, 1.15, 0.03);
    d.cilindro('metal', 0, 2, -0.3, 0.12, 0.03);
    d.caixa('metal', 0, 2.03, -0.38, 0.03, 0.03, 0.18);
  },
  lavadora(d) {
    d.caixa('branco', 0, 0, 0, 0.62, 0.86, 0.6);
    d.caixa('preto', 0, 0.74, 0.3, 0.56, 0.08, 0.02);
    d.caixa('metal', 0, 0.2, 0.3, 0.42, 0.42, 0.03);
    d.caixa('preto', 0, 0.25, 0.31, 0.32, 0.32, 0.03);
  },

  cerca(d) {
    for (let x = -M + 0.1; x < M; x += 0.2) d.caixa('branco', x, BASE, 0, 0.1, 0.9, 0.03);
    for (const y of [0, 0.45]) d.caixa('branco', 0, y, -0.03, GRADE, 0.08, 0.04);
    for (const s of [-1, 1]) d.caixa('branco', s * M, BASE, 0, 0.1, 1.05, 0.1);
  },
  cerca_viva(d) {
    d.planta('cerca_viva');
  },
  caminho(d) {
    for (let i = 0; i < 4; i++)
      for (let k = 0; k < 2; k++)
        d.caixa(
          'pedra',
          (k - 0.5) * 0.78 + (i % 2) * 0.08,
          BASE,
          -M + 0.375 + i * 0.75,
          0.7,
          0.05,
          0.66
        );
  },
  arvore(d) {
    d.planta('arvore');
  },
  arvore_florida(d) {
    d.planta('arvore_florida');
  },
  palmeira(d) {
    d.planta('palmeira');
  },
  cipreste(d) {
    d.planta('cipreste');
  },
  arbusto(d) {
    d.planta('arbusto');
  },
  arbusto_florido(d) {
    d.planta('arbusto_florido');
  },
  capim(d) {
    d.planta('capim');
  },
  folhagens(d) {
    d.planta('folhagens');
  },
  gramado(d) {
    d.caixa('grama', 0, BASE, 0, GRADE, 0.03, GRADE);
    d.planta('gramado');
  },
  vaso_jardim(d) {
    d.cilindro('barro', 0, BASE, 0, 0.19, 0.46, 0.27, 16);
    d.cilindro('barro', 0, BASE + 0.46, 0, 0.3, 0.07, 0.3, 16);
    d.cilindro('terra', 0, BASE + 0.5, 0, 0.26, 0.035, 0.26, 16);
    d.planta('vaso_jardim');
  },
  canteiro(d) {
    d.caixa('madeira', 0, BASE, 0, 2, 0.25, 0.6);
    d.caixa('terra', 0, 0.05, 0, 1.9, 0.02, 0.5);
    d.planta('canteiro');
  },
  correio(d) {
    d.caixa('madeira', 0, BASE, 0, 0.09, 1.1, 0.09);
    d.caixa('branco', 0, BASE + 1.1, 0.05, 0.22, 0.24, 0.45);
    d.caixa('manta', 0.13, BASE + 1.2, 0.05, 0.02, 0.18, 0.05);
  },
  piscina(d) {
    d.caixa('agua', 0, BASE, 0, 5.4, 0.12, 2.4);
    for (const s of [-1, 1]) {
      d.caixa('pedra', 0, BASE, s * 1.35, 6, 0.18, 0.3);
      d.caixa('pedra', s * 2.85, BASE, 0, 0.3, 0.18, 2.4);
    }
    for (const z of [-0.3, 0.3]) {
      d.caixa('metal', 2.6, BASE, z, 0.04, 0.9, 0.04);
      d.caixa('metal', 2.75, BASE + 0.87, z, 0.34, 0.04, 0.04);
    }
  },
  guarda_sol(d) {
    d.cilindro('branco', 0, BASE + 0.68, 0, 0.55, 0.04, 0.55, 16);
    d.cilindro('metal', 0, BASE, 0, 0.03, 2.4, 0.03, 8);
    d.cilindro('manta', 0, BASE + 2.05, 0, 1.4, 0.45, 0, 8);
    d.cilindro('concreto', 0, BASE, 0, 0.25, 0.08);
    for (const s of [-1, 1]) {
      d.caixa('branco', s * 0.9, BASE + 0.4, 0, 0.45, 0.05, 0.45);
      d.caixa('branco', s * 1.1, BASE + 0.45, 0, 0.04, 0.45, 0.45);
      for (const u of [-0.18, 0.18])
        for (const v of [-0.18, 0.18]) d.caixa('branco', s * 0.9 + u, BASE, v, 0.04, 0.4, 0.04);
    }
  },
  churrasqueira(d) {
    d.caixa('tijolo', 0, BASE, 0, 1.2, 0.9, 0.75);
    d.caixa('preto', 0, BASE + 0.45, 0.36, 0.7, 0.3, 0.04);
    d.caixa('concreto', 0, BASE + 0.9, 0, 1.3, 0.08, 0.85);
    d.caixa('metal', 0, BASE + 0.98, 0.05, 0.7, 0.02, 0.5);
    d.caixa('tijolo', 0, BASE + 0.98, -0.26, 0.6, 1.2, 0.3);
  },
};

// ------------------------------------------------------------------ geometrias e casa

const geometrias = new Map();

/** A geometria da peça, com um grupo por material, e o nome do material de cada grupo. */
function geometriaDe(id, pontas = null) {
  const chave = pontas ? `${id}:${+pontas.esq}${+pontas.dir}` : id;
  if (!geometrias.has(chave)) {
    const d = new Desenho();
    if (pontas) agua(d, PECAS.get(id).medida[1] * GRADE, pontas);
    else DESENHOS[id](d);
    const junta = new MalhaObra();
    const grupos = [];
    let planta = null;
    for (const [material, m] of d.por) {
      const inicio = junta.pos.length / 3;
      grupos.push({ material, inicio, quantos: m.pos.length / 3 });
      if (material === FOLHAGEM) planta = { m, inicio };
      junta.pos = junta.pos.concat(m.pos);
      junta.uv = junta.uv.concat(m.uv);
    }
    const g = junta.geometria();
    if (planta) {
      // A normal, a cor e o vento da folhagem no lugar dela; nas outras partes da peça, branco e parado.
      const n = junta.pos.length;
      const nor = g.getAttribute('normal');
      nor.array.set(planta.m.nor, planta.inicio * 3);
      const cor = new Float32Array(n).fill(1);
      cor.set(planta.m.cor, planta.inicio * 3);
      const vento = new Float32Array(n);
      vento.set(planta.m.vento, planta.inicio * 3);
      g.setAttribute('color', new THREE.BufferAttribute(cor, 3));
      g.setAttribute('vento', new THREE.BufferAttribute(vento, 3));
    }
    grupos.forEach((x, i) => g.addGroup(x.inicio, x.quantos, i));
    geometrias.set(chave, { g, grupos });
  }
  return geometrias.get(chave);
}

/** As peças desenhadas, para o bin/casa-kit.js levar ao world e ao jogo. O telhado sai com as quatro combinações de pontas. */
export function desenhosParaExportar() {
  const com = (id, pontas) => {
    const { g, grupos } = geometriaDe(id, pontas);
    const chave = pontas ? `${id}:${+pontas.esq}${+pontas.dir}` : id;
    return {
      id: chave,
      grupos,
      pos: [...g.getAttribute('position').array],
      uv: [...g.getAttribute('uv').array],
      nor: [...g.getAttribute('normal').array],
      cor: [...(g.getAttribute('color')?.array ?? [])],
      vento: [...(g.getAttribute('vento')?.array ?? [])],
    };
  };
  const pontas = [false, true].flatMap((esq) => [false, true].map((dir) => ({ esq, dir })));
  return [
    ...[...PECAS.keys()].flatMap((id) =>
      ehTelhado(id) ? pontas.map((p) => com(id, p)) : [com(id, null)]
    ),
    com('quina', null),
  ];
}

/** A cor e a textura de cada material, e as opções dos quatro acabamentos. */
export function materiaisParaExportar() {
  const de = (o) => ({
    cor: o.cor,
    textura: o.textura ?? o.desenho ?? null,
    metros: o.metros ?? 1,
  });
  return {
    ...Object.fromEntries(
      Object.entries(CORES).map(([k, cor]) => [k, de({ cor, ...TEXTURAS[k] })])
    ),
    ...Object.fromEntries(
      Object.entries(ACABAMENTOS).flatMap(([k, v]) => v.map((o) => [`${k}:${o.id}`, de(o)]))
    ),
  };
}

const ehTelhado = (id) => id.startsWith('telhado');

/** Uma peça sozinha: a amostra do card e o fantasma que segue o mouse. */
export function pecaSolta(id, cores) {
  const { g, grupos } = geometriaDe(id, ehTelhado(id) ? { esq: true, dir: true } : null);
  const o = new THREE.Mesh(
    g,
    grupos.map((x) => materialDe(x.material, cores))
  );
  o.castShadow = o.receiveShadow = true;
  return o;
}

/** O material da grama do terreno, o mesmo da peça de gramado: a uv dele é em metros. */
export const chaoDeGrama = () => materialDe('grama', {});

/** A altura do piso de um andar, no mundo. */
export const alturaDo = (andar) => LAJE + andar * ANDAR;

export function colocar(o, peca) {
  o.position.set(peca.x, alturaDo(peca.a), peca.z);
  o.rotation.y = peca.r === undefined ? (peca.g * Math.PI) / 2 : (peca.r * Math.PI) / 180;
  o.scale.x = peca.l ? peca.l / GRADE : 1;
  return o;
}

/** (x, z) do lado da peça para o mundo, com o giro dela: a mesma conta do rotation.y. */
export function girar([x, z], g) {
  if (g === 1) return [z, -x];
  if (g === 2) return [-x, -z];
  if (g === 3) return [-z, x];
  return [x, z];
}

/** O mesmo giro para a cerca da divisa, que tem rumo em graus e comprimento próprio. */
function girarPeca(ponto, peca, medida = 1) {
  if (peca.r === undefined) return girar(ponto, peca.g);
  const [s, c] = [Math.sin((peca.r * Math.PI) / 180), Math.cos((peca.r * Math.PI) / 180)];
  const x = ponto[0] * medida;
  return [x * c + ponto[1] * s, ponto[1] * c - x * s];
}

const lugarDe = (x, z, a) => `${x}/${z}/${a}`;

/** As pontas do telhado que ganham beiral: as que não encostam em outro telhado igual nem em uma parede do andar. */
function pontasDo(peca, telhados, paredes) {
  const livre = (s) => {
    const [vx, vz] = girar([s * GRADE, 0], peca.g);
    if (telhados.has(`${peca.p}/${peca.g}/${lugarDe(peca.x + vx, peca.z + vz, peca.a)}`))
      return false;
    const aoLongo = PECAS.get(peca.p).medida[1] === 2 ? [-M, M] : [0];
    return !aoLongo.some((f) => {
      const [px, pz] = girar([s * M, f], peca.g);
      return paredes.has(lugarDe(peca.x + px, peca.z + pz, peca.a));
    });
  };
  return { esq: livre(-1), dir: livre(1) };
}

/** As quinas da casa: onde duas paredes de fora se encontram em ângulo, um montante cobre o encontro. */
export function quinas(pecas) {
  const pontos = new Map();
  for (const o of pecas) {
    if (!o.p.startsWith('parede')) continue;
    for (const s of [-M, M]) {
      const [dx, dz] = girar([s, 0], o.g);
      const chave = lugarDe(o.x + dx, o.z + dz, o.a);
      const p = pontos.get(chave) ?? { x: o.x + dx, z: o.z + dz, a: o.a, sentidos: new Set() };
      p.sentidos.add(o.g % 2);
      pontos.set(chave, p);
    }
  }
  return [...pontos.values()].filter((p) => p.sentidos.size === 2);
}

/**
 * Monta a casa inteira, com uma malha por material: centenas de peças em uma dúzia de chamadas de desenho. Cada malha
 * guarda em `userData.faixas` até que triângulo vai cada peça (veja pecaDoTriangulo); as quinas não têm peça.
 * @param {{ cores: Record<string, string>, pecas: object[] }} casa
 * @param {number} [ate] O último andar que aparece. Nele, o forro sai, para ver os cômodos por cima.
 */
export function montarCasa(casa, ate = Infinity) {
  const visiveis = casa.pecas.filter((o) => o.a < ate || (o.a === ate && o.p !== 'forro'));
  const telhados = new Set();
  const paredes = new Set();
  for (const o of casa.pecas) {
    if (ehTelhado(o.p)) telhados.add(`${o.p}/${o.g}/${lugarDe(o.x, o.z, o.a)}`);
    if (o.p.startsWith('parede')) paredes.add(lugarDe(o.x, o.z, o.a));
  }
  const partes = new Map(); // material → pedaços { peca, geometria, grupo }
  const juntar = (peca, id, pontas) => {
    const { g, grupos } = geometriaDe(id, pontas);
    for (const grupo of grupos) {
      if (!partes.has(grupo.material)) partes.set(grupo.material, []);
      partes.get(grupo.material).push({ peca, g, grupo });
    }
  };
  for (const o of visiveis) juntar(o, o.p, ehTelhado(o.p) ? pontasDo(o, telhados, paredes) : null);
  for (const q of quinas(visiveis)) juntar({ ...q, g: 0, quina: true }, 'quina', null);

  const casa3d = new THREE.Group();
  for (const [material, pedacos] of partes) {
    const n = pedacos.reduce((s, x) => s + x.grupo.quantos, 0);
    const pos = new Float32Array(n * 3);
    const nor = new Float32Array(n * 3);
    const uv = new Float32Array(n * 2);
    const folhas = material === FOLHAGEM;
    const cor = folhas && new Float32Array(n * 3);
    const vento = folhas && new Float32Array(n * 3);
    const faixas = [];
    let i = 0;
    for (const { peca, g, grupo } of pedacos) {
      const [p0, n0, uv0] = ['position', 'normal', 'uv'].map((k) => g.getAttribute(k).array);
      if (folhas) {
        const [de, ate] = [grupo.inicio * 3, (grupo.inicio + grupo.quantos) * 3];
        cor.set(g.getAttribute('color').array.subarray(de, ate), i * 3);
        vento.set(g.getAttribute('vento').array.subarray(de, ate), i * 3);
      }
      const y = alturaDo(peca.a);
      const medida = peca.l ? peca.l / GRADE : 1;
      for (let v = grupo.inicio; v < grupo.inicio + grupo.quantos; v++, i++) {
        const [px, pz] = girarPeca([p0[v * 3], p0[v * 3 + 2]], peca, medida);
        const [nx, nz] = girarPeca([n0[v * 3], n0[v * 3 + 2]], peca);
        pos.set([px + peca.x, p0[v * 3 + 1] + y, pz + peca.z], i * 3);
        nor.set([nx, n0[v * 3 + 1], nz], i * 3);
        uv.set([uv0[v * 2], uv0[v * 2 + 1]], i * 2);
      }
      faixas.push({ ate: i / 3, peca: peca.quina ? null : peca });
    }
    const geometria = new THREE.BufferGeometry();
    geometria.setAttribute('position', new THREE.BufferAttribute(pos, 3));
    geometria.setAttribute('normal', new THREE.BufferAttribute(nor, 3));
    geometria.setAttribute('uv', new THREE.BufferAttribute(uv, 2));
    if (folhas) {
      geometria.setAttribute('color', new THREE.BufferAttribute(cor, 3));
      geometria.setAttribute('vento', new THREE.BufferAttribute(vento, 3));
    }
    const malha = new THREE.Mesh(geometria, materialDe(material, casa.cores));
    malha.name = material;
    malha.castShadow = material !== 'vidro';
    malha.receiveShadow = true;
    malha.userData.faixas = faixas;
    casa3d.add(malha);
  }
  return casa3d;
}

/** A peça que o raio acertou (o `faceIndex` do Raycaster), ou null na quina. */
export const pecaDoTriangulo = (malha, triangulo) =>
  malha.userData.faixas.find((f) => triangulo < f.ate)?.peca ?? null;

/** Espera as texturas de todos os acabamentos, para a miniatura não sair com a cor lisa. */
export function texturasProntas() {
  for (const o of [...Object.values(TEXTURAS), ...Object.values(ACABAMENTOS).flat()])
    if (o.textura) textura(o.textura, o.metros);
  return Promise.all(esperas);
}
