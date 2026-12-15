/**
 * O ambiente 3D em que o editor de projetos roda: o do conversor (StudioViewer, index.html), um só para os dois
 * editores. O main.js preenche antes de carregar o editor (import dinâmico), e o editor monta a cena dele em `raiz`,
 * um grupo que o viewer põe e tira da cena ao trocar de modo.
 */
export const ambiente = {
  /** @type {import('three').WebGLRenderer|null} */
  renderer: null,
  /** @type {import('three').Scene|null} A cena do viewer: o editor só troca o fundo dela. */
  cena: null,
  /** @type {import('three').PerspectiveCamera|null} */
  camera: null,
  /** @type {import('three/examples/jsm/controls/OrbitControls.js').OrbitControls|null} */
  orbita: null,
  /** @type {import('three').Group|null} */
  raiz: null,
  /** Se o modo Projeto está na tela (os eventos do editor só valem nele). */
  ativo: () => false,
  /** Avisa o ambiente que o prédio mudou (o HUD de triângulos e medidas). */
  aoMudar: () => {},
};

/** O que o editor devolve ao ambiente: o prédio montado e a célula escolhida, para enquadrar e medir. */
export const editorProjeto = {
  /** @type {() => import('three').Object3D|null} */
  predio: () => null,
  enquadrar: () => {},
  enquadrarSelecao: () => {},
  aCadaQuadro: () => {},
};
