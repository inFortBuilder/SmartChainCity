/**
 * Marcas de seleção do editor de projetos: o contorno da célula sob o mouse, o da célula escolhida e o da fachada
 * inteira em que ela está.
 *
 * A orientação não usa lookAt: a casa vive dentro do grupo espelhado do jogo (scale.z = -1), e o lookAt decompõe a
 * matriz do pai, que com escala negativa vira a marca de lado (ela aparecia como uma barra fina). Aqui a marca é
 * girada no sistema local, da normal da face: as normais são horizontais, então o "para cima" da marca fica em y.
 */
import * as THREE from 'three';

const Z = new THREE.Vector3(0, 0, 1);

/**
 * Uma marca: preenchimento translúcido e moldura de barras finas (linhas do WebGL têm 1 px em qualquer distância).
 * @param {{ cor: number, preenchimento: number, espessura: number }} o
 */
export function criarMarca({ cor, preenchimento, espessura }) {
  const grupo = new THREE.Group();
  const material = (opacity) =>
    new THREE.MeshBasicMaterial({
      color: cor,
      transparent: true,
      opacity,
      side: THREE.DoubleSide,
      depthWrite: false,
      depthTest: false,
    });
  const fundo = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), material(preenchimento));
  const barra = material(0.95);
  const barras = [0, 1, 2, 3].map(() => new THREE.Mesh(new THREE.PlaneGeometry(1, 1), barra));
  grupo.add(fundo, ...barras);
  grupo.traverse((o) => (o.renderOrder = 3));
  grupo.visible = false;
  grupo.userData = { fundo, barras, espessura };
  return grupo;
}

/** Põe a marca num retângulo de face ({ centro, normal, largura, altura }, como o montador devolve). */
export function posicionar(marca, r) {
  const { fundo, barras, espessura: e } = marca.userData;
  marca.visible = true;
  marca.position.copy(r.centro).addScaledVector(r.normal, 0.03);
  marca.quaternion.setFromUnitVectors(Z, r.normal.clone().normalize());
  const w = r.largura;
  const h = r.altura;
  fundo.scale.set(w, h, 1);
  const [cima, baixo, esq, dir] = barras;
  cima.scale.set(w + e, e, 1);
  cima.position.set(0, h / 2, 0);
  baixo.scale.set(w + e, e, 1);
  baixo.position.set(0, -h / 2, 0);
  esq.scale.set(e, h + e, 1);
  esq.position.set(-w / 2, 0, 0);
  dir.scale.set(e, h + e, 1);
  dir.position.set(w / 2, 0, 0);
}

/**
 * O retângulo da fachada inteira de um lado, a partir das células da ponta: da primeira à última célula e do térreo
 * ao último andar.
 */
export function retanguloDaFachada(primeira, ultima, baixo, alto) {
  const centro = primeira.centro.clone().add(ultima.centro).multiplyScalar(0.5);
  const base = baixo.centro.y - baixo.altura / 2;
  const topo = alto.centro.y + alto.altura / 2;
  centro.y = (base + topo) / 2;
  return {
    centro,
    normal: primeira.normal,
    largura: primeira.centro.distanceTo(ultima.centro) + primeira.largura,
    altura: topo - base,
  };
}

/** A próxima célula andando com as setas: ← → trocam o vão (e viram a esquina), ↑ ↓ trocam o andar. */
export function andarCelula(sel, tecla, { andares, vaosDo }) {
  const ORDEM = ['frente', 'direita', 'fundos', 'esquerda'];
  const c = { ...sel };
  if (tecla === 'ArrowUp') c.andar = Math.min(andares - 1, c.andar + 1);
  else if (tecla === 'ArrowDown') c.andar = Math.max(0, c.andar - 1);
  else if (tecla === 'ArrowRight' || tecla === 'ArrowLeft') {
    const passo = tecla === 'ArrowRight' ? 1 : -1;
    c.vao += passo;
    if (c.vao >= vaosDo(c.lado)) {
      c.lado = ORDEM[(ORDEM.indexOf(c.lado) + 1) % 4];
      c.vao = 0;
    } else if (c.vao < 0) {
      c.lado = ORDEM[(ORDEM.indexOf(c.lado) + 3) % 4];
      c.vao = vaosDo(c.lado) - 1;
    }
  }
  return c;
}
