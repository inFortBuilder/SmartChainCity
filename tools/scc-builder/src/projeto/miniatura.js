/**
 * Miniaturas dos projetos da galeria (ADR-0018, fase 4): cada projeto montado pelas mesmas peças do editor
 * (montador.js) e fotografado num renderizador fora da tela, de frente e um pouco de lado, com o mesmo espelho do
 * jogo (scale.z = -1). Um só renderizador para todas: o navegador limita os contextos WebGL abertos.
 */
import * as THREE from 'three';

import { montar, texturasProntas } from './montador.js';

export function criarMiniaturista(largura = 240, altura = 180) {
  let renderer = null;
  const cena = new THREE.Scene();
  cena.background = new THREE.Color(0xdde8f0);
  const sol = new THREE.DirectionalLight(0xffffff, 2.2);
  sol.position.set(-30, 45, -20);
  cena.add(new THREE.HemisphereLight(0xdfefff, 0x4a5a3a, 1.1), sol);
  const espelho = new THREE.Group();
  espelho.scale.z = -1;
  cena.add(espelho);
  const camera = new THREE.PerspectiveCamera(35, largura / altura, 0.1, 1000);

  /**
   * A miniatura do projeto, como data URL PNG (ou null sem WebGL). A biblioteca pede `lado` e `folga` menores: a
   * amostra de uma peça é uma casinha de um vão, que precisa ser vista de perto e quase de frente.
   */
  function foto(p, { lado = 0.45, folga = 2 } = {}) {
    if (!renderer) {
      try {
        renderer = new THREE.WebGLRenderer({ antialias: true, preserveDrawingBuffer: true });
        renderer.setSize(largura, altura, false);
        renderer.outputColorSpace = THREE.SRGBColorSpace;
      } catch {
        return null;
      }
    }
    // A planta no centro e sem giro: a miniatura mostra a casa, não o lote.
    const r = montar({ ...p, x: 0, z: 0, rotacao: 0 });
    espelho.add(r.grupo);
    const raio = Math.max(r.largura, r.profundidade, r.altura) * 0.75 + folga;
    const dist = raio / Math.tan(THREE.MathUtils.degToRad(camera.fov / 2));
    // A frente da casa fica em -z no jogo, que o espelho leva para +z.
    camera.position.set(-dist * lado, r.altura * 0.55 + dist * 0.35, dist * 0.85);
    camera.lookAt(0, r.altura * 0.45, 0);
    renderer.render(cena, camera);
    const url = renderer.domElement.toDataURL('image/png');
    espelho.remove(r.grupo);
    r.grupo.traverse((o) => !o.userData.doKit && o.geometry?.dispose());
    return url;
  }

  return { foto, prontas: texturasProntas, descartar: () => renderer?.dispose() };
}
