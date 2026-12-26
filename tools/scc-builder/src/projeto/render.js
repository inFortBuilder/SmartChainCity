/**
 * Render fotorrealista do editor: path tracing na GPU (three-gpu-pathtracer, MIT) com luz global, sombras suaves e
 * reflexos, iluminado por um céu HDRI CC0 do Poly Haven (public/kit/ceu/LICENCAS.md). A imagem melhora a cada
 * amostra; depois de AMOSTRAS ela para e fica pronta para baixar em PNG.
 *
 * A cena é uma cópia da que o editor mostra, sem as marcas de seleção e as linhas do lote (o que tiver
 * userData.semRender), num renderizador próprio: o do editor continua desenhando por baixo. O shader do path tracer
 * é grande: no Windows (ANGLE sobre Direct3D) a primeira compilação leva perto de um minuto, e a tela avisa.
 */
import * as THREE from 'three';
import { RGBELoader } from 'three/examples/jsm/loaders/RGBELoader.js';
import { WebGLPathTracer } from 'three-gpu-pathtracer';

export const AMOSTRAS = 400;
const URL_CEU = `${import.meta.env.BASE_URL}kit/ceu/ceu.hdr`;

let ceuHdr = null;
function carregarCeu() {
  ceuHdr ??= new RGBELoader().loadAsync(URL_CEU).then((t) => {
    t.mapping = THREE.EquirectangularReflectionMapping;
    return t;
  });
  return ceuHdr;
}

/** Copia os objetos da cena do editor, sem o que é só da edição (marcas, linhas, luzes de preenchimento). */
export function copiarCena(objetos) {
  const cena = new THREE.Scene();
  for (const o of objetos) {
    const c = o.clone(true);
    const fora = [];
    c.traverse((x) => {
      if (x.userData.semRender || x.isLine || x.isLineLoop || x.isHemisphereLight) fora.push(x);
      // A folhagem (src/casa/folhagem.js) traz a normal da copa, que o path tracer lê como face de costas e pinta de
      // preto: aqui a luz é calculada de verdade, e vale a normal da folha. A cópia não toca na do editor.
      if (x.geometry?.getAttribute('vento')) {
        x.geometry = x.geometry.clone();
        x.geometry.computeVertexNormals();
        // O path tracer junta as malhas com cor de quatro números; com três, os dados se deslocam e parte das plantas
        // fica com opacidade zero e some.
        const rgb = x.geometry.getAttribute('color');
        const rgba = new Float32Array(rgb.count * 4).fill(1);
        for (let i = 0; i < rgb.count; i++)
          rgba.set([rgb.getX(i), rgb.getY(i), rgb.getZ(i)], i * 4);
        x.geometry.setAttribute('color', new THREE.BufferAttribute(rgba, 4));
      }
    });
    for (const x of fora) x.removeFromParent();
    cena.add(c);
  }
  cena.updateMatrixWorld(true);
  return cena;
}

/**
 * Abre o render num canvas.
 * @param {{ canvas: HTMLCanvasElement, objetos: THREE.Object3D[], camera: THREE.PerspectiveCamera,
 *   noite: boolean, aoAvancar: (amostras: number, total: number, compilando: boolean) => void }} o
 * @returns {Promise<{ parar: () => void, png: () => string }>}
 */
export async function renderizar({ canvas, objetos, camera, noite, aoAvancar }) {
  const renderer = new THREE.WebGLRenderer({
    canvas,
    antialias: false,
    preserveDrawingBuffer: true,
  });
  renderer.setPixelRatio(Math.min(2, window.devicePixelRatio));
  renderer.setSize(canvas.clientWidth, canvas.clientHeight, false);
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = noite ? 1.4 : 1;
  renderer.outputColorSpace = THREE.SRGBColorSpace;

  const cena = copiarCena(objetos);
  const ceu = await carregarCeu();
  cena.environment = ceu;
  cena.background = noite ? new THREE.Color(0x05070d) : ceu;
  cena.environmentIntensity = noite ? 0.03 : 1;
  cena.backgroundBlurriness = 0;

  const cam = camera.clone();
  cam.aspect = canvas.clientWidth / Math.max(1, canvas.clientHeight);
  cam.updateProjectionMatrix();

  const pt = new WebGLPathTracer(renderer);
  pt.bounces = 6;
  pt.transmissiveBounces = 20; // recortes vazios que um raio atravessa numa copa
  pt.filteredGlossyFactor = 0.5;
  pt.minSamples = 2;
  pt.fadeDuration = 300;
  pt.renderDelay = 0;
  pt.tiles.set(2, 2);
  pt.setScene(cena, cam);

  let ativo = true;
  function quadro() {
    if (!ativo) return;
    pt.renderSample();
    aoAvancar(Math.floor(pt.samples), AMOSTRAS, pt.isCompiling);
    if (pt.samples < AMOSTRAS) requestAnimationFrame(quadro);
  }
  requestAnimationFrame(quadro);

  return {
    parar() {
      ativo = false;
      // O dispose() da 0.0.23 usa _renderQuad, que não existe (o campo é _quad) e lança; libera as partes à mão.
      pt._quad?.material?.dispose();
      pt._quad?.dispose();
      pt._pathTracer?.dispose();
      pt._lowResPathTracer?.dispose();
      // As geometrias e os materiais são os do editor (clone raso): só o renderizador e o path tracer saem.
      renderer.dispose();
    },
    png: () => canvas.toDataURL('image/png'),
  };
}
