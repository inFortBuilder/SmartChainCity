/**
 * O Centro de Convenções: lê o OBJ do projeto (3ds Max, em cm, Y para cima), fica só com o prédio e a praça e pinta
 * cada camada pelo nome. O OBJ vem com as cores de arame do 3ds Max (wire_…: roxo, laranja, verde) e com o que não é
 * do prédio: carros de demonstração (~200 mil dos 295 mil triângulos), as placas do terreno (1,5 km) e um muro de
 * 1,2 km. O OBJLoader do conversor ignora o .mtl, por isso a cor sai daqui.
 */

/**
 * Os materiais do prédio (cor linear 0–1). `alfa` < 1 é vidro (mistura); metal e rugosidade no PBR do glTF.
 * @type {Record<string, {cor: [number, number, number], alfa?: number, metal?: number, rugosidade?: number}>}
 */
export const MATERIAIS = {
  vidro: { cor: [0.5, 0.66, 0.74], alfa: 0.42, metal: 0.2, rugosidade: 0.06 },
  esquadria: { cor: [0.3, 0.32, 0.35], metal: 0.65, rugosidade: 0.35 },
  concreto: { cor: [0.86, 0.85, 0.82], rugosidade: 0.8 },
  estrutura: { cor: [0.72, 0.71, 0.68], rugosidade: 0.75 },
  cobertura: { cor: [0.92, 0.92, 0.9], metal: 0.3, rugosidade: 0.45 },
  destaque: { cor: [0.1, 0.32, 0.56], rugosidade: 0.5 },
  jardim: { cor: [0.29, 0.44, 0.19], rugosidade: 0.95 },
  calcada: { cor: [0.64, 0.62, 0.58], rugosidade: 0.9 },
  praca: { cor: [0.73, 0.65, 0.55], rugosidade: 0.85 },
  meiofio: { cor: [0.79, 0.79, 0.77], rugosidade: 0.85 },
  pedra: { cor: [0.45, 0.43, 0.4], rugosidade: 0.7 },
  placa: { cor: [0.14, 0.17, 0.21], metal: 0.4, rugosidade: 0.4 },
  asfalto: { cor: [0.21, 0.21, 0.22], rugosidade: 0.95 },
  bandeira_verde: { cor: [0.05, 0.55, 0.22], rugosidade: 0.9 },
  bandeira_amarela: { cor: [0.98, 0.8, 0.08], rugosidade: 0.9 },
  bandeira_azul: { cor: [0.08, 0.25, 0.66], rugosidade: 0.9 },
  bandeira_branca: { cor: [0.95, 0.95, 0.95], rugosidade: 0.9 },
  bandeira_vermelha: { cor: [0.78, 0.1, 0.12], rugosidade: 0.9 },
  bandeira_laranja: { cor: [0.95, 0.45, 0.08], rugosidade: 0.9 },
};

const BANDEIRAS = {
  Plane09: 'bandeira_verde',
  Plane10: 'bandeira_amarela',
  Plane11: 'bandeira_azul',
  Plane12: 'bandeira_branca',
  Plane13: 'bandeira_vermelha',
  Plane14: 'bandeira_laranja',
};

// A ordem importa: "ESQUADRIA_PORTA" é esquadria, não piso; "PILAR" é estrutura, "PAREDE" é concreto.
const REGRAS = [
  [/VIDRO/i, 'vidro'],
  [/ESQUADRIA|PORTA_SERV|ACO_|^Cylinder\d+$/i, 'esquadria'],
  [/JARDIM|CANTEIRO|PLANTA/i, 'jardim'],
  [/PRACA/i, 'praca'],
  [/CALCADA|PISO|ESCADARIA|MARGEM_LOTES|CENTRO_LOTES/i, 'calcada'],
  [/MEIOFIO/i, 'meiofio'],
  [/PEDRA/i, 'pedra'],
  [/PLACA/i, 'placa'],
  [/TELHADAO|TETO|MARQUISE|RODATETO/i, 'cobertura'],
  [/^testeira/i, 'destaque'],
  [/ESTRUT|PILAR/i, 'estrutura'],
  [/^Layer_|^Box01$/i, 'concreto'],
];

/**
 * O material de uma camada (grupo `g` do OBJ), ou null para o que não é do prédio (carros, terreno, muro).
 * @param {string} nome
 * @returns {string|null}
 */
export function classificar(nome) {
  if (BANDEIRAS[nome]) return BANDEIRAS[nome];
  for (const [re, material] of REGRAS) if (re.test(nome)) return material;
  return null;
}

/**
 * Lê o OBJ: as posições e, por grupo, os triângulos (o polígono vira leque). Normais e UV são ignorados: o prédio
 * não tem textura e as normais saem refeitas com o ângulo de quebra.
 * @param {string} texto
 * @returns {{posicoes: Float64Array, grupos: Map<string, number[]>}} índices base 0, de 3 em 3
 */
export function lerObj(texto) {
  const pos = [];
  const grupos = new Map();
  let atual = [];
  grupos.set('', atual);
  let inicio = 0;
  while (inicio < texto.length) {
    let fim = texto.indexOf('\n', inicio);
    if (fim < 0) fim = texto.length;
    const linha = texto.slice(inicio, fim).trim();
    inicio = fim + 1;
    if (linha.startsWith('v ')) {
      const p = linha.split(/\s+/);
      pos.push(Number(p[1]), Number(p[2]), Number(p[3]));
    } else if (linha.startsWith('g ')) {
      const nome = linha.slice(2).trim();
      if (!grupos.has(nome)) grupos.set(nome, []);
      atual = grupos.get(nome);
    } else if (linha.startsWith('f ')) {
      const n = pos.length / 3;
      const vs = linha
        .split(/\s+/)
        .slice(1)
        .map((t) => {
          const k = parseInt(t, 10);
          return k < 0 ? n + k : k - 1;
        });
      for (let k = 1; k + 1 < vs.length; k++) atual.push(vs[0], vs[k], vs[k + 1]);
    }
  }
  return { posicoes: Float64Array.from(pos), grupos };
}

/**
 * A caixa (x, z) das camadas do prédio (as `Layer_`): o núcleo do complexo. O que passa dela (os pedaços de terreno
 * que vieram no mesmo grupo de uma bandeira, por exemplo) sai.
 * @param {Float64Array} posicoes
 * @param {Map<string, number[]>} grupos
 */
export function caixaDoNucleo(posicoes, grupos) {
  const c = { x0: Infinity, x1: -Infinity, z0: Infinity, z1: -Infinity, y0: Infinity };
  for (const [nome, tris] of grupos) {
    if (!/^Layer_/i.test(nome) || !classificar(nome)) continue;
    for (const i of tris) {
      const x = posicoes[i * 3],
        y = posicoes[i * 3 + 1],
        z = posicoes[i * 3 + 2];
      if (x < c.x0) c.x0 = x;
      if (x > c.x1) c.x1 = x;
      if (z < c.z0) c.z0 = z;
      if (z > c.z1) c.z1 = z;
      if (y < c.y0) c.y0 = y;
    }
  }
  return c;
}

/**
 * Os triângulos de cada material, em metros, com o centro do núcleo na origem e o chão em y = 0. Triângulo com um
 * vértice fora do núcleo (mais a folga) sai.
 * @param {{posicoes: Float64Array, grupos: Map<string, number[]>}} obj
 * @param {{escala?: number, folga?: number}} [opcoes] escala: do arquivo para metros (cm → 0,01); folga em metros
 * @returns {{materiais: Map<string, Float32Array>, tamanho: [number, number, number], fora: number}}
 */
export function separarPorMaterial(obj, opcoes = {}) {
  const escala = opcoes.escala ?? 0.01;
  const folga = (opcoes.folga ?? 2) / escala;
  const { posicoes, grupos } = obj;
  const c = caixaDoNucleo(posicoes, grupos);
  if (!Number.isFinite(c.x0)) throw new Error('O OBJ não tem camadas Layer_ do prédio.');
  const cx = (c.x0 + c.x1) / 2,
    cz = (c.z0 + c.z1) / 2;
  const dentro = (i) => {
    const x = posicoes[i * 3],
      z = posicoes[i * 3 + 2];
    return x >= c.x0 - folga && x <= c.x1 + folga && z >= c.z0 - folga && z <= c.z1 + folga;
  };
  const listas = new Map();
  let fora = 0,
    alto = 0;
  for (const [nome, tris] of grupos) {
    const material = classificar(nome);
    if (!material) continue;
    if (!listas.has(material)) listas.set(material, []);
    const lista = listas.get(material);
    for (let t = 0; t < tris.length; t += 3) {
      const a = tris[t],
        b = tris[t + 1],
        d = tris[t + 2];
      if (!dentro(a) || !dentro(b) || !dentro(d)) {
        fora++;
        continue;
      }
      for (const i of [a, b, d]) {
        const y = (posicoes[i * 3 + 1] - c.y0) * escala;
        if (y > alto) alto = y;
        lista.push((posicoes[i * 3] - cx) * escala, y, (posicoes[i * 3 + 2] - cz) * escala);
      }
    }
  }
  const materiais = new Map();
  for (const [k, v] of listas) if (v.length) materiais.set(k, Float32Array.from(v));
  const w = (c.x1 - c.x0) * escala,
    d = (c.z1 - c.z0) * escala;
  // O chão do complexo (as vias internas e o estacionamento): o OBJ só tem o meio-fio, a calçada e o jardim.
  const hx = w / 2 + 2,
    hz = d / 2 + 2,
    y = -0.03;
  materiais.set(
    'asfalto',
    Float32Array.from([-hx, y, -hz, -hx, y, hz, hx, y, hz, -hx, y, -hz, hx, y, hz, hx, y, -hz])
  );
  const r = (v) => Math.round(v * 100) / 100;
  return { materiais, tamanho: [r(w), r(alto), r(d)], fora };
}

/**
 * A pista de acesso ao estacionamento: da rua lateral (`de`, um ponto no asfalto da rua) até a entrada (`ate`). Anda
 * de `de` para `ate` até sair do asfalto; a pista começa 1 m antes (encosta na rua). Depois de 6 m (as curvas da
 * esquina), a faixa da pista com a folga de cada lado não pode ter lote nem outra rua.
 *
 * @param {[number, number]} de ponto no asfalto da rua lateral
 * @param {[number, number]} ate a entrada do estacionamento
 * @param {number} largura largura total da pista (calçadas, pistas e canteiro), em metros
 * @param {{isRoad: (x: number, z: number) => boolean, lotAt?: (x: number, z: number) => number, folga?: number, passo?: number}} o
 * @returns {{de: [number, number], ate: [number, number], comprimento: number} | {erro: string}}
 */
export function tracarAcesso(de, ate, largura, { isRoad, lotAt = () => -1, folga = 3, passo = 2 }) {
  const dx = ate[0] - de[0];
  const dz = ate[1] - de[1];
  const total = Math.hypot(dx, dz);
  if (total < 20) return { erro: 'A pista de acesso precisa de pelo menos 20 m.' };
  const ux = dx / total;
  const uz = dz / total;
  if (!isRoad(de[0], de[1]))
    return { erro: 'O início da pista precisa estar no asfalto da rua lateral.' };
  let s = 0;
  while (s < total && isRoad(de[0] + ux * s, de[1] + uz * s)) s += 0.5;
  if (s >= total) return { erro: 'A pista não sai do asfalto da rua até a entrada.' };
  const meia = largura / 2 + folga;
  for (let t = s + 6; t <= total; t += passo) {
    for (let o = -meia; o <= meia + 1e-6; o += passo) {
      const x = de[0] + ux * t - uz * o;
      const z = de[1] + uz * t + ux * o;
      const onde = `${x.toFixed(0)}, ${z.toFixed(0)}`;
      if (isRoad(x, z)) return { erro: `A pista cruza outra rua em ${onde}.` };
      if (lotAt(x, z) >= 0) return { erro: `A pista passa por um lote em ${onde}.` };
    }
  }
  const s0 = Math.max(0, s - 1);
  const r1 = (v) => Math.round(v * 10) / 10;
  return {
    de: [r1(de[0] + ux * s0), r1(de[1] + uz * s0)],
    ate: [r1(ate[0]), r1(ate[1])],
    comprimento: r1(total - s0),
  };
}
