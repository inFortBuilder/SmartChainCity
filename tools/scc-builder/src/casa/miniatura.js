/**
 * As fotos dos cards: uma peça ou uma casa inteira, num renderizador fora da tela. Um só para todas, porque o navegador
 * limita os contextos WebGL abertos. A foto da peça tem o fundo transparente; a da casa tem céu e grama.
 */
import * as THREE from 'three';

export function criarFotografo(largura = 400, altura = 280) {
  let renderer = null;
  const cena = new THREE.Scene();
  const sol = new THREE.DirectionalLight(0xffffff, 2.4);
  sol.position.set(-14, 26, 22);
  sol.castShadow = true;
  sol.shadow.mapSize.set(1024, 1024);
  sol.shadow.normalBias = 0.05;
  Object.assign(sol.shadow.camera, { left: -20, right: 20, top: 20, bottom: -20, far: 80 });
  const grama = new THREE.Mesh(
    new THREE.CircleGeometry(200, 32).rotateX(-Math.PI / 2),
    new THREE.MeshStandardMaterial({ color: 0x6f9150, roughness: 1 })
  );
  grama.receiveShadow = true;
  cena.add(new THREE.HemisphereLight(0xe6f1ff, 0x6b7a58, 1.3), sol, grama);
  const ceu = new THREE.Color(0xbfdcee);
  const camera = new THREE.PerspectiveCamera(30, largura / altura, 0.1, 500);

  /**
   * @param {THREE.Object3D} objeto
   * @param {{ casa?: boolean }} [o] `casa`: com céu e grama, vista da rua
   * @returns {string|null} data URL, ou null sem WebGL
   */
  function foto(objeto, { casa = false } = {}) {
    if (!renderer) {
      try {
        renderer = new THREE.WebGLRenderer({
          antialias: true,
          alpha: true,
          preserveDrawingBuffer: true,
        });
        renderer.setSize(largura, altura, false);
        renderer.shadowMap.enabled = true;
      } catch {
        return null;
      }
    }
    grama.visible = casa;
    cena.background = casa ? ceu : null;
    cena.add(objeto);
    const caixa = new THREE.Box3().setFromObject(objeto);
    const meio = caixa.getCenter(new THREE.Vector3());
    const t = caixa.getSize(new THREE.Vector3());
    // Na casa, o jardim pode sair do quadro: quem enche a foto é a construção.
    const raio = casa ? Math.max(t.x * 0.36, t.y * 0.7) : t.length() / 2;
    const longe = (raio / Math.sin(THREE.MathUtils.degToRad(camera.fov / 2))) * 1.02;
    if (casa) meio.set(meio.x, t.y * 0.4, 1);
    camera.position
      .set(casa ? 0.42 : 0.55, casa ? 0.27 : 0.55, 1)
      .normalize()
      .multiplyScalar(longe)
      .add(meio);
    camera.lookAt(meio);
    renderer.render(cena, camera);
    cena.remove(objeto);
    return renderer.domElement.toDataURL(casa ? 'image/jpeg' : 'image/png', 0.85);
  }

  return { foto };
}
