/**
 * Modelos realistas do kit (ADR-0018, fase 4, piloto no editor): modelos CC0 do Poly Haven, preparados por
 * bin/kit-modelos.js, no lugar do desenho por código de algumas peças.
 *
 * Piloto: o modelo é só a aparência da peça que já existe no catálogo do world. O preço, os triângulos que o world
 * conta e o jogo não mudam. Enquanto os modelos não chegam (e nos testes, sem navegador), o montador desenha a
 * peça por código, como antes.
 *
 * Cada modelo vem com a base em y = 0, centrado em x e com o fundo (o lado da parede) em z = 0; o montador o
 * gira para a normal da fachada e o escala para a abertura da peça.
 */
import * as THREE from 'three';

/** A peça da fachada (ou do térreo) que ganha modelo: id da peça → nome do modelo em public/kit/modelos. */
export const MODELO_DA_PECA = { janela_dupla: 'janela_persiana', garagem: 'porta_enrolar' };
/** O extra que ganha modelo. */
export const MODELO_DO_EXTRA = { floreira: 'floreira_real' };
/** A luminária ao lado das portas, acesa no modo noite (só aparência: não é peça do catálogo). */
export const LUMINARIA = 'luminaria';

const NOMES = [...Object.values(MODELO_DA_PECA), ...Object.values(MODELO_DO_EXTRA), LUMINARIA];

/** Ligado pelo editor; desligado, o montador volta ao desenho por código (para comparar). */
export const realistas = { ligado: true };

const prontos = new Map(); // nome → { cena, triangulos }
const emissivos = []; // os materiais da luminária, acesos só à noite (a lâmpada e o vidro em volta)
let carga = null;
let acesa = false;

/** O modelo carregado (ou null: o montador desenha por código). */
export const modelo = (nome) => (realistas.ligado ? (prontos.get(nome) ?? null) : null);

/** O tamanho do modelo em metros (largura, altura, profundidade), ou null se ele não estiver em uso. */
export const tamanhoDe = (nome) => modelo(nome)?.tamanho ?? null;

/** Carrega os modelos uma vez. Sem navegador (testes), resolve na hora sem nada. */
export function carregarModelos() {
  if (typeof document === 'undefined') return Promise.resolve();
  carga ??= import('three/examples/jsm/loaders/GLTFLoader.js').then(({ GLTFLoader }) => {
    const loader = new GLTFLoader();
    const pasta = `${import.meta.env?.BASE_URL ?? '/'}kit/modelos/`;
    return Promise.all(
      NOMES.map((nome) =>
        loader.loadAsync(`${pasta}${nome}.glb`).then(
          (g) => {
            let triangulos = 0;
            g.scene.traverse((o) => {
              if (!o.isMesh) return;
              o.castShadow = true;
              o.receiveShadow = true;
              // A geometria e o material são de todas as cópias: o editor não os descarta ao remontar.
              o.userData.doKit = true;
              const g2 = o.geometry;
              triangulos += (g2.index ? g2.index.count : g2.attributes.position.count) / 3;
              if (nome === LUMINARIA) emissivos.push(o.material);
            });
            const tamanho = new THREE.Box3().setFromObject(g.scene).getSize(new THREE.Vector3());
            prontos.set(nome, { cena: g.scene, triangulos, tamanho });
          },
          () => null
        )
      )
    ).then(() => noiteModelos(acesa));
  });
  return carga;
}

/** Acende (ou apaga) a luminária: de dia, o material emissivo do modelo ficaria aceso. */
export function noiteModelos(noite) {
  acesa = noite;
  for (const m of emissivos) {
    // A lâmpada tem mapa emissivo; o vidro não, e ganha a cor da luz (senão a lâmpada some atrás dele).
    if (!m.emissiveMap) m.emissive.setHex(0xffc780);
    m.emissiveIntensity = noite ? (m.emissiveMap ? 4 : 1.5) : 0;
  }
}

const _m = new THREE.Matrix4();
const _x = new THREE.Vector3();
const UP = new THREE.Vector3(0, 1, 0);

/**
 * Uma cópia do modelo na fachada: `base` é o meio da base, na face da parede (sistema local da casa); `normal`, a
 * normal da fachada; `escala`, por eixo do modelo (largura, altura, profundidade); `recuo`, quanto o fundo do
 * modelo entra na parede.
 * @returns {{objeto: THREE.Object3D, triangulos: number} | null}
 */
export function copia(nome, base, normal, escala, recuo = 0) {
  const t = modelo(nome);
  if (!t) return null;
  const o = t.cena.clone(true);
  _x.crossVectors(UP, normal);
  o.quaternion.setFromRotationMatrix(_m.makeBasis(_x, UP, normal));
  o.position.copy(base).addScaledVector(normal, -recuo);
  o.scale.copy(escala);
  o.name = `modelo_${nome}`;
  return { objeto: o, triangulos: t.triangulos };
}
