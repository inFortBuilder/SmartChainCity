/**
 * As plantas das casas modulares: copas, cercas vivas, flores, capim e palmas, feitas de recortes de folhas fotografadas
 * (CC0, bin/folhagem.js) em vez de volumes de cor lisa. Todas saem de uma imagem só, então a vegetação de uma casa
 * inteira é uma chamada de desenho.
 *
 * Cada vértice leva, além da posição e da uv:
 * - a normal da copa (não a do recorte): a luz corre pela planta como por um volume, sem mostrar os cartões;
 * - a cor: a sombra de dentro da copa e a variação de folha para folha;
 * - o vento: quanto balança com a planta toda, quanto treme com a folha e a fase, para as folhas não irem juntas.
 *
 * O vento é o mesmo no editor (aplicarVento) e no jogo (client-unity/.../Assets/Shaders/FolhagemVento.shader): quem mudar
 * a conta em um muda no outro.
 *
 * PREMISSAS: as espécies, os tamanhos e a força do vento (uma brisa).
 */
import * as THREE from 'three';

import { LAJE } from './catalogo.js';

/** O nome do material (e da textura) das plantas. */
export const FOLHAGEM = 'folhagem';
/** A imagem cobre 100 "metros" de uv: em centímetros inteiros (bin/casa-kit.js), dá um décimo de pixel de precisão. */
export const METROS_DO_ATLAS = 100;
export const LADO_DO_ATLAS = 1024;

/** Os recortes na imagem, em pixels: x, y (do alto), largura e altura. A planta nasce na borda de baixo do recorte. */
export const RECORTES = {
  ramo: [0, 0, 256, 256],
  ramo_miudo: [256, 0, 256, 256],
  ramo_fino: [512, 0, 256, 256],
  cerca: [768, 0, 256, 256],
  florada: [0, 256, 256, 256],
  buque: [256, 256, 256, 256],
  cipreste: [512, 256, 256, 256],
  calateia: [768, 256, 256, 256],
  capim: [0, 512, 256, 256],
  plumas: [256, 512, 256, 256],
  palma: [512, 512, 128, 512],
  samambaia: [640, 512, 128, 512],
  casca: [768, 512, 256, 256],
  gazania: [0, 768, 128, 128],
  margarida: [128, 768, 128, 128],
  rosada: [256, 768, 128, 128],
  dente_de_leao: [384, 768, 128, 128],
};

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const CHAO = -LAJE;
const limitar = (x) => Math.min(1, Math.max(0, x));

/** Sorteio com semente: a planta é sempre a mesma, no editor, nos testes e no arquivo do jogo. */
function sorteio(semente) {
  let s = semente >>> 0;
  return (de = 0, ate = 1) => {
    s = (s + 0x6d2b79f5) >>> 0;
    let r = Math.imul(s ^ (s >>> 15), 1 | s);
    r = (r + Math.imul(r ^ (r >>> 7), 61 | r)) ^ r;
    return de + (((r ^ (r >>> 14)) >>> 0) / 4294967296) * (ate - de);
  };
}

/** A malha das plantas de uma peça. */
export class MalhaFolhagem {
  constructor() {
    this.pos = [];
    this.uv = [];
    this.nor = [];
    this.cor = [];
    this.vento = [];
  }

  get triangulos() {
    return this.pos.length / 9;
  }

  /** @param {{p: THREE.Vector3, n: THREE.Vector3, uv: number[], cor: number[], vento: number[]}} v */
  vertice(v) {
    this.pos.push(v.p.x, v.p.y, v.p.z);
    this.nor.push(v.n.x, v.n.y, v.n.z);
    this.uv.push(...v.uv);
    this.cor.push(...v.cor.map(limitar));
    this.vento.push(...v.vento.map(limitar));
  }

  quad(a, b, c, d) {
    for (const v of [a, b, c, a, c, d]) this.vertice(v);
  }
}

/** O canto (s, t) de um recorte, com t = 0 embaixo. */
function uvDe(recorte, s, t) {
  const [x, y, l, a] = RECORTES[recorte];
  const e = METROS_DO_ATLAS / LADO_DO_ATLAS;
  return [(x + s * l) * e, (LADO_DO_ATLAS - y - (1 - t) * a) * e];
}

/**
 * Uma planta: o sorteio dela, a altura e quanto o topo balança (0 a 1). Tudo o que está na mesma altura balança junto, e
 * por isso a copa não se solta do tronco.
 */
class Planta {
  constructor(malha, semente, { alto, balanco }) {
    this.m = malha;
    this.r = sorteio(semente);
    this.alto = alto;
    this.balanco = balanco;
  }

  balancoEm(y) {
    return this.balanco * limitar((y - CHAO) / this.alto) ** 1.7;
  }

  /**
   * Um cartão com o recorte: nasce em `p`, cresce para `cima` e olha para `frente`. `cai` curva a ponta para baixo, em
   * `partes` pedaços (a palma e o capim).
   */
  cartao(p, cima, frente, { rec, l, a, n, cor, treme = 1, cai = 0, partes = 1, base = 0 }) {
    const u = cima.clone().normalize();
    const lado = V(0, 0, 0).crossVectors(u, frente);
    if (lado.lengthSq() < 1e-6) lado.set(1, 0, 0);
    lado.normalize().multiplyScalar(l / 2);
    const fase = this.r();
    const giro = this.r() < 0.5 ? 1 : 0; // metade espelhada, para o mesmo recorte não se repetir
    const linha = (t) => {
      const c = p
        .clone()
        .addScaledVector(u, a * t)
        .add(V(0, -cai * a * t * t, 0));
      const claro = cor.map((x) => x * (base ? base + (1 - base) * t : 1));
      return [-1, 1].map((s) => {
        const q = c.clone().addScaledVector(lado, s);
        return {
          p: q,
          n,
          uv: uvDe(rec, (s > 0) ^ giro ? 1 : 0, t),
          cor: claro,
          vento: [this.balancoEm(c.y), treme * t, fase],
        };
      });
    };
    for (let i = 0; i < partes; i++) {
      const [a0, a1] = linha(i / partes);
      const [b0, b1] = linha((i + 1) / partes);
      this.m.quad(a0, a1, b1, b0);
    }
  }

  /**
   * Um tufo de folhas no volume de um elipsoide. A folha de dentro e a de baixo são mais escuras: é a sombra que a copa
   * faz nela mesma, que o mapa de sombras do sol não dá.
   */
  tufo(c, raio, { recs, quantos, tam, cor, copa = null, treme = 1, dentro = 0.45 }) {
    for (let i = 0; i < quantos; i++) {
      // Espalhados por igual na esfera (a espiral de Fibonacci), com a distância do meio sorteada.
      const y = 1 - (2 * (i + 0.5)) / quantos;
      const t = i * 2.399963 + this.r(-0.3, 0.3);
      const s = Math.sqrt(1 - y * y);
      const d = V(Math.cos(t) * s, y, Math.sin(t) * s);
      // Um em seis passa da borda: é o que desmancha o contorno de bola.
      const longe = this.r() < 0.17 ? this.r(1, 1.28) : 1 - (1 - dentro) * this.r() ** 1.6;
      const p = c.clone().add(V(d.x * raio[0], d.y * raio[1], d.z * raio[2]).multiplyScalar(longe));
      const naCopa = copa
        ? p
            .clone()
            .sub(copa.c)
            .divide(V(...copa.r))
        : d.clone().multiplyScalar(longe);
      const fora = limitar(naCopa.length());
      const n = naCopa
        .clone()
        .normalize()
        .add(V(0, 0.35, 0))
        .normalize();
      const luz = (0.38 + 0.62 * fora ** 1.8) * (0.8 + 0.2 * n.y) * this.r(0.86, 1);
      const frente = d.clone().add(V(this.r(-0.7, 0.7), this.r(-0.5, 0.7), this.r(-0.7, 0.7)));
      const cima = V(this.r(-0.8, 0.8), this.r(0.1, 1), this.r(-0.8, 0.8)).addScaledVector(d, 0.7);
      const a = tam * this.r(0.8, 1.2);
      const u = cima.clone().normalize();
      this.cartao(p.addScaledVector(u, -a / 2), cima, frente, {
        rec: recs[Math.floor(this.r() * recs.length)],
        l: a,
        a,
        n,
        cor: this.tom(cor, luz),
        treme,
      });
    }
  }

  /** A cor de uma folha: a da espécie, com a luz dela e um desvio pequeno para o amarelo. */
  tom([r, g, b], luz = 1) {
    const q = this.r(-0.06, 0.06);
    return [r * luz * (1 + q), g * luz, b * luz * (1 - q)];
  }

  /** Um galho: um tubo que passa por `pontos`, com o raio de cada um, vestido com a casca. */
  galho(pontos, raios, lados = 7, cor = [1, 1, 1]) {
    const anel = (i) => {
      const eixo = pontos[Math.min(i + 1, pontos.length - 1)]
        .clone()
        .sub(pontos[Math.max(i - 1, 0)])
        .normalize();
      const x = V(1, 0, 0).addScaledVector(eixo, -eixo.x).normalize();
      const z = V(0, 0, 0).crossVectors(x, eixo);
      return Array.from({ length: lados + 1 }, (_, k) => {
        const t = (k / lados) * Math.PI * 2;
        const n = V(0, 0, 0).addScaledVector(x, Math.cos(t)).addScaledVector(z, Math.sin(t));
        return {
          p: pontos[i].clone().addScaledVector(n, raios[i]),
          n,
          // A casca vai e volta (0, 1, 0…): a emenda dos pedaços não aparece.
          uv: uvDe('casca', 0.02 + (0.96 * k) / lados, i % 2 ? 0.98 : 0.02),
          cor,
          vento: [this.balancoEm(pontos[i].y), 0, 0],
        };
      });
    };
    for (let i = 0; i < pontos.length - 1; i++) {
      const [a, b] = [anel(i), anel(i + 1)];
      for (let k = 0; k < lados; k++) this.m.quad(a[k], b[k], b[k + 1], a[k + 1]);
    }
  }

  /** Flores soltas, viradas para o céu e um pouco para fora. */
  flor(p, rec, tam, cor = [1, 1, 1]) {
    const n = V(this.r(-0.6, 0.6), 1, this.r(-0.6, 0.6)).normalize();
    const cima = V(this.r(-1, 1), 0, this.r(-1, 1)).cross(n);
    this.cartao(p.clone().addScaledVector(cima.clone().normalize(), -tam / 2), cima, n, {
      rec,
      l: tam,
      a: tam,
      n,
      cor,
      treme: 0.25,
    });
  }

  /** Folhas que saem de um ponto e se abrem em roda: a palmeira, a samambaia, o capim. */
  roda(c, { rec, quantas, l, a, ergue, cai, partes, cor, treme = 1, base = 0.55, volta = 0 }) {
    for (let i = 0; i < quantas; i++) {
      const t = volta + ((i + this.r(-0.25, 0.25)) / quantas) * Math.PI * 2;
      const e = this.r(...ergue);
      const fora = V(Math.cos(t), 0, Math.sin(t));
      const cima = fora
        .clone()
        .multiplyScalar(Math.cos(e))
        .add(V(0, Math.sin(e), 0));
      const n = V(0, 1, 0).addScaledVector(fora, 0.5).normalize();
      this.cartao(c.clone(), cima, n, {
        rec,
        l: l * this.r(0.85, 1.1),
        a: a * this.r(0.82, 1.1),
        n,
        cor: this.tom(cor, this.r(0.85, 1)),
        cai: this.r(...cai),
        partes,
        treme,
        base,
      });
    }
  }
}

const VERDE = [0.82, 0.92, 0.72];
const VERDE_ESCURO = [0.62, 0.78, 0.6];
const VERDE_CLARO = [0.95, 1, 0.72];
const BRANCO = [1, 1, 1];

/** Tronco com galhos e uma copa em cada ponta de galho. */
function arvore(m, semente, { recs, cor, tam, quantos, lobos, tronco, casca = BRANCO }) {
  const alto = 5.3;
  const p = new Planta(m, semente, { alto, balanco: 1 });
  const forca = V(0.06, tronco, -0.04);
  p.galho(
    [V(0, CHAO, 0), V(0.02, CHAO + 0.25, 0), V(-0.03, tronco * 0.5, 0.03), forca],
    [0.24, 0.16, 0.135, 0.12],
    9,
    casca
  );
  const copa = { c: V(0, 3.45, 0), r: [2, 1.7, 2] };
  for (const [x, y, z, r] of lobos) {
    const ponta = V(x, y, z);
    const meio = forca
      .clone()
      .lerp(ponta, 0.5)
      .add(V(x * 0.12, -0.12, z * 0.12));
    p.galho([forca.clone().add(V(0, -0.1, 0)), meio, ponta], [0.085, 0.05, 0.018], 5, casca);
    p.tufo(ponta, [r, r * 0.8, r], {
      recs,
      quantos: Math.round(quantos * r * r),
      tam,
      cor,
      copa,
    });
  }
}

/** As plantas de cada peça do catálogo. A malha é a do material FOLHAGEM; o vaso e a terra são das outras. */
export const PLANTAS = {
  arvore: (m) =>
    arvore(m, 7, {
      recs: ['ramo', 'ramo', 'ramo_miudo'],
      cor: VERDE,
      tam: 0.66,
      quantos: 92,
      tronco: 2,
      lobos: [
        [0.1, 4.2, -0.1, 0.92],
        [1.2, 3.65, 0.3, 0.8],
        [-1.05, 3.75, 0.5, 0.85],
        [0.3, 3.4, -1.25, 0.8],
        [-0.95, 2.95, -0.85, 0.72],
        [0.5, 2.9, 1.2, 0.75],
        [1.25, 2.75, -0.7, 0.55],
        [-1.4, 2.8, 0.45, 0.5],
      ],
    }),
  arvore_florida: (m) =>
    arvore(m, 19, {
      recs: ['florada', 'florada', 'florada', 'florada', 'ramo_fino'],
      cor: BRANCO,
      tam: 0.75,
      quantos: 66,
      tronco: 1.5,
      casca: [0.75, 0.68, 0.66],
      lobos: [
        [0.05, 3.7, 0, 0.92],
        [1, 3.05, 0.45, 0.85],
        [-1, 3.1, 0.3, 0.85],
        [0.1, 2.95, -1, 0.85],
        [-0.3, 2.65, 1, 0.75],
      ],
    }),
  palmeira(m) {
    const p = new Planta(m, 31, { alto: 5.2, balanco: 0.9 });
    const eixo = Array.from({ length: 9 }, (_, i) => {
      const t = i / 8;
      return V(0.42 * t * t - 0.18 * t, CHAO + 3.9 * t, 0.12 * t);
    });
    // Os anéis do tronco: um raio sim, um não, um pouco mais grosso.
    p.galho(
      eixo,
      eixo.map((_, i) => (i === 0 ? 0.21 : 0.135 - i * 0.006 + (i % 2) * 0.012)),
      9,
      [0.95, 0.9, 0.82]
    );
    const topo = eixo.at(-1);
    const folha = { rec: 'palma', cor: VERDE, partes: 5, treme: 1 };
    p.roda(topo, { ...folha, quantas: 9, l: 0.72, a: 2.1, ergue: [0.1, 0.4], cai: [0.5, 0.75] });
    p.roda(topo, {
      ...folha,
      quantas: 8,
      l: 0.68,
      a: 1.9,
      ergue: [0.65, 1],
      cai: [0.45, 0.65],
      volta: 0.3,
    });
    p.roda(topo, { ...folha, quantas: 4, l: 0.5, a: 1.25, ergue: [1.15, 1.4], cai: [0.15, 0.3] });
  },
  cipreste(m) {
    const alto = 3.6;
    const p = new Planta(m, 43, { alto, balanco: 0.45 });
    p.galho([V(0, CHAO, 0), V(0, 0.5, 0)], [0.07, 0.06], 6);
    const camadas = 15;
    for (let i = 0; i < camadas; i++) {
      const t = i / (camadas - 1);
      const raio = 0.4 * Math.sin(Math.PI * (0.2 + 0.8 * (1 - t))) ** 0.8 * (1 - 0.55 * t) + 0.03;
      const y = CHAO + 0.1 + t * (alto - 0.75);
      const n = t > 0.9 ? 4 : 8;
      for (let k = 0; k < n; k++) {
        const a = ((k + (i % 2) * 0.5 + p.r(-0.2, 0.2)) / n) * Math.PI * 2;
        const fora = V(Math.cos(a), 0, Math.sin(a));
        p.cartao(
          fora
            .clone()
            .multiplyScalar(raio * p.r(0.7, 1))
            .add(V(0, y, 0)),
          V(0, 1, 0).addScaledVector(fora, 0.12 - 0.25 * t),
          fora,
          {
            rec: 'cipreste',
            l: 0.42 * (1 - 0.35 * t),
            a: 0.72,
            n: fora
              .clone()
              .add(V(0, 0.4, 0))
              .normalize(),
            cor: p.tom(VERDE_ESCURO, p.r(0.8, 1)),
            treme: 0.5,
            base: 0.6,
          }
        );
      }
    }
  },
  arbusto(m) {
    const p = new Planta(m, 53, { alto: 1.05, balanco: 0.12 });
    const copa = { c: V(0, 0.15, 0), r: [0.5, 0.55, 0.5] };
    const f = { recs: ['ramo_miudo', 'cerca'], cor: VERDE, copa, treme: 0.8 };
    p.tufo(V(-0.05, 0.2, -0.04), [0.29, 0.36, 0.29], { ...f, quantos: 62, tam: 0.3 });
    p.tufo(V(0.13, 0.03, 0.11), [0.21, 0.24, 0.21], { ...f, quantos: 36, tam: 0.27 });
  },
  arbusto_florido(m) {
    const p = new Planta(m, 61, { alto: 1.1, balanco: 0.12 });
    const c = V(0, 0.18, 0);
    const copa = { c, r: [0.5, 0.52, 0.5] };
    p.tufo(c, [0.36, 0.36, 0.36], {
      recs: ['ramo', 'ramo_miudo'],
      cor: VERDE,
      copa,
      quantos: 60,
      tam: 0.31,
      treme: 0.8,
    });
    // As hortênsias: buquês redondos na superfície, de três tons.
    const tons = [BRANCO, [1, 0.8, 0.95], [0.86, 0.9, 1]];
    for (let i = 0; i < 22; i++) {
      const y = 0.95 - (i / 22) * 1.15;
      const t = i * 2.399963;
      const s = Math.sqrt(Math.max(0, 1 - y * y));
      const d = V(Math.cos(t) * s, y, Math.sin(t) * s);
      const q = c.clone().add(V(d.x * 0.46, d.y * 0.43, d.z * 0.46));
      const cima = Math.abs(d.y) > 0.9 ? V(1, 0, 0) : V(0, 1, 0).addScaledVector(d, -d.y);
      const a = p.r(0.22, 0.29);
      p.cartao(q.addScaledVector(cima.clone().normalize(), -a / 2), cima, d, {
        rec: 'buque',
        l: a,
        a,
        n: d,
        cor: p.tom(tons[i % 3], 0.85 + 0.15 * y),
        treme: 0.3,
      });
    }
  },
  cerca_viva(m) {
    const p = new Planta(m, 71, { alto: 1.35, balanco: 0.05 });
    const [l, y1, f] = [1.5, 0.98, 0.25];
    // O miolo escuro: sem ele, a luz passaria pelos vãos entre as folhas.
    const n = 6;
    for (let i = 0; i < n; i++)
      for (const z of [-0.12, 0.12])
        for (const y of [CHAO, 0.4])
          p.cartao(V(-l + ((i + 0.5) * 2 * l) / n, y, z), V(0, 1, 0), V(0, 0, Math.sign(z)), {
            rec: 'cerca',
            l: 0.62,
            a: 0.62,
            n: V(0, 0.4, Math.sign(z)).normalize(),
            cor: [0.3, 0.36, 0.28],
            treme: 0,
          });
    const folha = (q, fora, luz) => {
      const a = p.r(0.36, 0.5);
      const cima = V(p.r(-1, 1), fora.y > 0.5 ? 0.1 : p.r(-0.4, 1), fora.y > 0.5 ? p.r(-1, 1) : 0);
      const frente = fora.clone().add(V(p.r(-0.35, 0.35), p.r(-0.1, 0.45), p.r(-0.2, 0.2)));
      p.cartao(q.addScaledVector(cima.clone().normalize(), -a / 2), cima, frente, {
        rec: p.r() < 0.75 ? 'cerca' : 'ramo_miudo',
        l: a,
        a,
        n: fora
          .clone()
          .add(V(0, 0.3, 0))
          .normalize(),
        cor: p.tom(VERDE, luz * p.r(0.84, 1)),
        treme: 0.55,
      });
    };
    for (const s of [-1, 1])
      for (let k = 0; k < 5; k++)
        for (let i = 0; i < 11; i++) {
          const y = CHAO + 0.16 + k * 0.255;
          const x = -l + 0.1 + ((i + (k % 2) * 0.5) / 10.5) * (2 * l - 0.2);
          folha(V(x + p.r(-0.05, 0.05), y, s * (f + p.r(-0.03, 0.05))), V(0, 0, s), 0.6 + 0.1 * k);
        }
    for (let i = 0; i < 22; i++)
      folha(
        V(-l + 0.08 + (i / 21) * (2 * l - 0.16), y1 + p.r(-0.03, 0.05), (i % 2 ? 1 : -1) * 0.12),
        V(0, 1, 0),
        1
      );
    for (const s of [-1, 1])
      for (let k = 0; k < 4; k++)
        folha(V(s * (l - 0.04), 0.05 + k * 0.26, 0), V(s, 0, 0), 0.7 + 0.08 * k);
  },
  canteiro(m) {
    const p = new Planta(m, 83, { alto: 0.8, balanco: 0.1 });
    const flores = ['gazania', 'margarida', 'rosada', 'dente_de_leao'];
    for (let i = 0; i < 13; i++) {
      const c = V(-0.87 + i * 0.145, 0.1, (i % 2 ? 0.12 : -0.12) + p.r(-0.03, 0.03));
      p.roda(c, {
        rec: i % 3 ? 'capim' : 'samambaia',
        quantas: 4,
        l: i % 3 ? 0.24 : 0.09,
        a: 0.27,
        ergue: [0.8, 1.3],
        cai: [0, 0.2],
        partes: 1,
        cor: VERDE,
        treme: 0.7,
      });
      p.tufo(c.clone().add(V(0, 0.06, 0)), [0.1, 0.07, 0.1], {
        recs: ['ramo_miudo', 'cerca'],
        cor: VERDE,
        quantos: 6,
        tam: 0.19,
      });
      for (let k = 0; k < 3; k++) {
        const q = c.clone().add(V(p.r(-0.09, 0.09), p.r(0.15, 0.27), p.r(-0.09, 0.09)));
        p.flor(q, flores[(i + (k === 2 ? 1 : 0)) % 4], p.r(0.1, 0.14));
      }
    }
  },
  capim(m) {
    const p = new Planta(m, 97, { alto: 1.4, balanco: 0.32 });
    const c = V(0, CHAO, 0);
    p.roda(c, {
      rec: 'capim',
      quantas: 12,
      l: 0.5,
      a: 0.68,
      ergue: [0.9, 1.3],
      cai: [0.15, 0.4],
      partes: 3,
      cor: VERDE,
      base: 0.4,
    });
    p.roda(c, {
      rec: 'plumas',
      quantas: 5,
      l: 0.6,
      a: 1.25,
      ergue: [1.22, 1.5],
      cai: [0.08, 0.3],
      partes: 3,
      cor: BRANCO,
      base: 0.5,
    });
  },
  folhagens(m) {
    const p = new Planta(m, 101, { alto: 1.1, balanco: 0.14 });
    p.roda(V(-0.05, CHAO, 0), {
      rec: 'samambaia',
      quantas: 18,
      l: 0.24,
      a: 0.78,
      ergue: [0.75, 1.35],
      cai: [0.35, 0.6],
      partes: 4,
      cor: VERDE_CLARO,
      treme: 0.8,
    });
    for (const [x, z, s] of [
      [0.24, 0.2, 0.9],
      [-0.27, 0.2, 0.78],
      [0.12, -0.26, 0.82],
    ])
      calateia(p, V(x, CHAO, z), s);
  },
  gramado(m) {
    const p = new Planta(m, 113, { alto: 0.3, balanco: 0.05 });
    // Tufos baixos em cima da grama desenhada no chão, sem passar da borda da peça.
    for (let i = 0; i < 18; i++)
      for (let k = 0; k < 18; k++) {
        const c = V(
          -1.38 + i * 0.162 + p.r(-0.08, 0.08),
          CHAO + 0.02,
          -1.38 + k * 0.162 + p.r(-0.08, 0.08)
        );
        const t = p.r(0, Math.PI);
        const a = p.r(0.07, 0.13);
        p.cartao(c, V(p.r(-0.2, 0.2), 1, p.r(-0.2, 0.2)), V(Math.cos(t), 0, Math.sin(t)), {
          rec: 'capim',
          l: a * 2.1,
          a,
          n: V(0, 1, 0),
          cor: p.tom(VERDE, p.r(0.8, 1)),
          treme: 0.5,
          base: 0.7,
        });
      }
    for (let i = 0; i < 7; i++)
      p.flor(
        V(p.r(-1.3, 1.3), CHAO + p.r(0.09, 0.13), p.r(-1.3, 1.3)),
        i % 2 ? 'margarida' : 'dente_de_leao',
        0.055
      );
  },
  vaso_jardim(m) {
    const p = new Planta(m, 127, { alto: 1.5, balanco: 0.12 });
    const c = V(0, CHAO + 0.5, 0);
    calateia(p, c, 0.82, 11);
    p.roda(c, {
      rec: 'samambaia',
      quantas: 9,
      l: 0.14,
      a: 0.44,
      ergue: [0.3, 0.7],
      cai: [0.7, 1],
      partes: 4,
      cor: VERDE_CLARO,
      treme: 0.8,
    });
  },
  /** A planta da sala: a mesma folhagem, sem vento. */
  planta(m) {
    const p = new Planta(m, 131, { alto: 1.5, balanco: 0 });
    calateia(p, V(0, 0.34, 0), 0.68, 11, 0);
  },
};

/** Uma touceira de calateia: folhas largas, cada uma num talo que se abre. */
function calateia(p, c, s, quantas = 9, treme = 0.6) {
  for (let i = 0; i < quantas; i++) {
    const t = ((i + p.r(-0.2, 0.2)) / quantas) * Math.PI * 4;
    const dentro = i >= quantas / 2 ? 0.55 : 1;
    const fora = V(Math.cos(t), 0, Math.sin(t));
    const alto = s * (dentro < 1 ? p.r(0.42, 0.55) : p.r(0.22, 0.36));
    const pe = c
      .clone()
      .addScaledVector(fora, 0.16 * s * dentro)
      .add(V(0, alto, 0));
    p.galho(
      [
        c.clone(),
        c
          .clone()
          .lerp(pe, 0.5)
          .add(V(0, 0.04, 0)),
        pe,
      ],
      [0.012, 0.01, 0.008],
      3,
      [0.45, 0.62, 0.3]
    );
    const n = V(0, 1, 0).addScaledVector(fora, 0.35).normalize();
    const a = s * p.r(0.32, 0.42);
    p.cartao(pe, fora.clone().add(V(0, 0.75, 0)), n, {
      rec: 'calateia',
      l: a,
      a: a * 1.05,
      n,
      cor: p.tom(BRANCO, dentro < 1 ? 1 : 0.88),
      cai: 0.35,
      partes: 3,
      treme,
      base: 0.75,
    });
  }
}

/** O que segura o avatar em cada planta, no jogo: largura, altura e fundo de uma caixa a partir do chão. As folhas, não. */
export const CORPOS = {
  arvore: [0.35, 2.4, 0.35],
  arvore_florida: [0.35, 1.9, 0.35],
  palmeira: [0.3, 3, 0.3],
  cipreste: [0.6, 2.6, 0.6],
  arbusto: [0.6, 0.7, 0.6],
  arbusto_florido: [0.7, 0.75, 0.7],
  cerca_viva: [3, 1.2, 0.46],
  capim: [0.3, 0.5, 0.3],
};

// ------------------------------------------------------------------ o vento no editor

const relogio = { value: 0 };
const PARADO =
  typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches;

/** A mesma conta do FolhagemVento.shader. `vento`: balanço, tremor e fase. */
const VENTO_GLSL = /* glsl */ `
  float ao = dot(transformed.xz, vec2(0.13, 0.09));
  float rajada = 0.45 + 0.4 * sin(tempo * 0.8 + ao) + 0.15 * sin(tempo * 2.3 + ao * 2.7);
  transformed.xz += vec2(0.8, 0.6) * rajada * vento.x * 0.32;
  float t = tempo * (4.0 + 2.5 * vento.z) + vento.z * 6.2832;
  transformed += (normal * sin(t) + vec3(0.0, 0.6, 0.0) * sin(t * 0.7 + 1.0)) * vento.y * (0.012 + 0.028 * rajada);
`;

/** Põe o vento nas folhas de um material do Three.js, e a luz da copa dos dois lados do recorte. */
export function aplicarVento(material) {
  material.onBeforeCompile = (s) => {
    s.uniforms.tempo = relogio;
    s.vertexShader = s.vertexShader
      .replace(
        '#include <common>',
        '#include <common>\nattribute vec3 vento;\nuniform float tempo;'
      )
      .replace('#include <begin_vertex>', `#include <begin_vertex>\n${VENTO_GLSL}`);
    // O Three.js vira a normal no verso; aqui ela é a da copa, igual dos dois lados.
    s.fragmentShader = s.fragmentShader.replace(
      '#include <normal_fragment_begin>',
      '#include <normal_fragment_begin>\nnormal = normalize(vNormal);'
    );
  };
  material.customProgramCacheKey = () => 'folhagem-com-vento';
  // Quem pediu menos movimento no sistema vê as folhas paradas.
  if (!PARADO) material.onBeforeRender = () => (relogio.value = performance.now() / 1000);
  return material;
}
