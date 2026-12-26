/**
 * O modo "Casas modulares" do SCC Builder: montar uma casa com as peças do catálogo, no mesmo ambiente 3D do conversor
 * e do editor de prédios. O valor em THALER acompanha cada peça posta ou tirada.
 *
 * Mouse: o esquerdo põe, escolhe e arrasta a peça, e gira a câmera quando começa num lugar vazio; o direito e o do meio
 * giram sempre; a roda aproxima. Com o botão "Girar a câmera" da barra (tecla G), o esquerdo só gira. A casa fica guardada
 * neste navegador (localStorage) e vai e volta por arquivo JSON.
 *
 * O terreno e a compra ficam em compra.js: com um lote da cidade aberto, as divisas aparecem e a cerca encaixa nelas.
 */
import * as THREE from 'three';

import { locale, t } from '../i18n/index.js';
import { ABAS, ACABAMENTOS, PECAS } from './catalogo.js';
import {
  contagem,
  copiarCasa,
  encaixar,
  encaixarParede,
  escreverCasa,
  lerCasa,
  MAX_ANDAR,
  mover,
  novaCasa,
  PASSO_LIVRE,
  por,
  resumo,
  tirar,
} from './casa.js';
import { abrirCompra } from './compra.js';
import { ehCerca } from './lote.js';
import { criarFotografo } from './miniatura.js';
import { MODELOS } from './modelos.js';
import {
  alturaDo,
  colocar,
  montarCasa,
  pecaDoTriangulo,
  pecaSolta,
  texturasProntas,
} from './pecas3d.js';

const GUARDADA = 'scc.casa';
const MAX_DESFAZER = 100;

const el = (id) => document.getElementById(id);
const numero = (v) => v.toLocaleString(locale);
const thaler = (v) => t('^1 THALER', numero(v));
const nomeDoAndar = (a) => (a === 0 ? t('Térreo') : t('^1º andar', a));

/**
 * @param {{ renderer: THREE.WebGLRenderer, camera: THREE.PerspectiveCamera, orbita: object, raiz: THREE.Group,
 *   ativo: () => boolean, girando: () => boolean, pararGiro: () => void, aoMudar: () => void, aoTrocarLote: (id: number|null) => void }} ambiente
 *   O ambiente 3D do viewer; a cena do editor fica em `raiz`. `girando`: o botão "Girar a câmera" está ligado;
 *   `pararGiro` o desliga.
 */
export function abrirEditorDeCasas({
  renderer,
  camera,
  orbita,
  raiz,
  ativo,
  girando,
  pararGiro,
  aoMudar,
  aoTrocarLote,
}) {
  const tela = renderer.domElement;

  // ---------------------------------------------------------------- estado

  const estado = {
    casa: lerGuardada() ?? copiarCasa(MODELOS[0].casa),
    andar: 0,
    inteira: true, // a casa toda, ou só até o andar em que se trabalha
    aba: 'base',
    pegando: null, // { p, g, virar }: a peça da biblioteca que segue o mouse
    sel: null, // a peça escolhida na casa
    alugar: false, // os cards mostram o aluguel por dia, ou o valor de compra
    desfazer: [],
    refazer: [],
  };

  function lerGuardada() {
    try {
      return lerCasa(JSON.parse(localStorage.getItem(GUARDADA)));
    } catch {
      return null; // sem armazenamento, ou com um texto estragado: começa do modelo
    }
  }

  function guardar() {
    try {
      localStorage.setItem(GUARDADA, JSON.stringify(escreverCasa(estado.casa)));
    } catch {
      // Sem armazenamento (janela anônima cheia): a casa continua na tela e no arquivo.
    }
  }

  // As peças nunca mudam por dentro (casa.js cria outras): a foto do antes é rasa.
  const retrato = () => ({ ...estado.casa, cores: { ...estado.casa.cores } });
  let compra = null; // o painel do terreno; nasce depois da cena

  function lembrar(antes) {
    estado.desfazer.push(antes);
    if (estado.desfazer.length > MAX_DESFAZER) estado.desfazer.shift();
    estado.refazer = [];
  }

  /** Muda a casa, com volta por Ctrl+Z. */
  function mudar(acao) {
    const antes = retrato();
    estado.casa = { ...estado.casa };
    const r = acao(estado.casa);
    lembrar(antes);
    atualizar();
    return r;
  }

  function voltar(de, para) {
    if (!de.length) return;
    para.push(retrato());
    estado.casa = de.pop();
    estado.sel = null;
    atualizar();
  }

  // ---------------------------------------------------------------- cena

  const sol = new THREE.DirectionalLight(0xffffff, 2.4);
  sol.position.set(-22, 40, 30);
  sol.castShadow = true;
  sol.shadow.mapSize.set(2048, 2048);
  sol.shadow.normalBias = 0.05;
  Object.assign(sol.shadow.camera, { left: -32, right: 32, top: 32, bottom: -32, far: 130 });
  const chao = new THREE.Mesh(
    new THREE.PlaneGeometry(400, 400).rotateX(-Math.PI / 2),
    new THREE.MeshStandardMaterial({ color: 0x6f9150, roughness: 1 })
  );
  chao.receiveShadow = true;
  const grade = new THREE.GridHelper(60, 20, 0xffffff, 0xffffff);
  Object.assign(grade.material, { transparent: true, opacity: 0.22, depthWrite: false });
  grade.userData.semRender = true;
  raiz.add(new THREE.HemisphereLight(0xe6f1ff, 0x6b7a58, 1.3), sol, chao, grade);
  const ceu = new THREE.Color(0xbfdcee);

  let casa3d = new THREE.Group();
  raiz.add(casa3d);
  const marca = new THREE.Box3Helper(new THREE.Box3(), 0x00a8c8);
  marca.visible = false;
  raiz.add(marca);
  let fantasma = null;

  /** Até que andar a casa aparece agora. */
  const ate = () => (estado.inteira ? Infinity : estado.andar);

  function redesenhar() {
    for (const m of casa3d.children) m.geometry.dispose();
    raiz.remove(casa3d);
    casa3d = montarCasa(estado.casa, ate());
    raiz.add(casa3d);
    grade.position.y = alturaDo(estado.andar) - 0.18;
    marcar();
    aoMudar();
  }

  function caixaDa(peca) {
    const o = colocar(pecaSolta(peca.p, estado.casa.cores), peca);
    return new THREE.Box3().setFromObject(o).expandByScalar(0.04);
  }

  function marcar() {
    const visivel = estado.sel && estado.sel.a <= ate();
    marca.visible = Boolean(visivel);
    if (visivel) marca.box.copy(caixaDa(estado.sel));
  }

  function mostrarFantasma(peca) {
    const chave = peca ? `${peca.p}/${JSON.stringify(estado.casa.cores)}` : null;
    if (fantasma && fantasma.userData.chave !== chave) {
      raiz.remove(fantasma);
      fantasma.material.forEach((m) => m.dispose());
      fantasma = null;
    }
    if (!peca) return;
    if (!fantasma) {
      fantasma = pecaSolta(peca.p, estado.casa.cores);
      fantasma.material = fantasma.material.map((m) => {
        const c = m.clone();
        return Object.assign(c, { transparent: true, opacity: 0.65, depthWrite: false });
      });
      fantasma.castShadow = false;
      fantasma.userData = { chave, semRender: true };
      raiz.add(fantasma);
    }
    colocar(fantasma, peca);
  }

  // ---------------------------------------------------------------- mouse

  const raio = new THREE.Raycaster();
  const ponto = new THREE.Vector2();
  function mirar(ev) {
    const r = tela.getBoundingClientRect();
    ponto.set(
      ((ev.clientX - r.left) / r.width) * 2 - 1,
      -((ev.clientY - r.top) / r.height) * 2 + 1
    );
    raio.setFromCamera(ponto, camera);
  }

  /** Onde o mouse aponta no plano do piso de um andar. */
  function noPiso(andar) {
    const plano = new THREE.Plane(new THREE.Vector3(0, 1, 0), -alturaDo(andar));
    return raio.ray.intersectPlane(plano, new THREE.Vector3());
  }

  function pecaSob() {
    const [acerto] = raio.intersectObjects(casa3d.children, false);
    return acerto ? pecaDoTriangulo(acerto.object, acerto.faceIndex) : null;
  }

  /** A peça da biblioteca no lugar em que ela cairia. As paredes viram sozinhas para o lado de fora. */
  function lugarDaPegando() {
    const c = noPiso(estado.andar);
    if (!c) return null;
    const { p, g, virar } = estado.pegando;
    const peca = PECAS.get(p);
    const divisa = ehCerca(p) && compra.divisa(c.x, c.z);
    if (divisa) return { p, a: 0, ...divisa };
    if (peca.encaixe === 'parede' && peca.medida === 3) {
      const l = encaixarParede(estado.casa, p, c.x, c.z, estado.andar);
      return { p, a: estado.andar, ...l, g: (l.g + (virar ? 2 : 0)) % 4 };
    }
    return { p, a: estado.andar, g, ...encaixar(p, c.x, c.z, g) };
  }

  let gesto = null; // { x, y, tipo: 'por' | 'arrastar' | 'clique', antes, peca, desvio, ultimo }
  const mesmoPonto = (a, b) => a && b && a.x === b.x && a.z === b.z && a.g === b.g && a.r === b.r;

  function porNaCasa(lugar) {
    const nova = por(estado.casa, lugar);
    if (!nova) return avisar(t('Não cabe aqui: fora do terreno ou casa cheia.'));
    redesenhar();
    painelValor();
  }

  // Antes da órbita ver o clique (captura): num lugar vazio, ou com o botão "Girar a câmera", o esquerdo é dela.
  tela.addEventListener(
    'pointerdown',
    (ev) => {
      if (!ativo() || ev.button !== 0) return;
      mirar(ev);
      const gira = girando() || (!estado.pegando && !pecaSob());
      orbita.mouseButtons.LEFT = gira ? THREE.MOUSE.ROTATE : null;
    },
    true
  );

  tela.addEventListener('pointerdown', (ev) => {
    if (!ativo() || ev.button !== 0 || girando()) return;
    mirar(ev);
    gesto = { x: ev.clientX, y: ev.clientY, tipo: 'clique', antes: retrato() };
    if (estado.pegando) {
      const lugar = lugarDaPegando();
      if (!lugar) return (gesto = null);
      gesto.tipo = 'por';
      gesto.ultimo = lugar;
      porNaCasa(lugar);
    } else {
      gesto.peca = pecaSob();
      const c = gesto.peca && noPiso(gesto.peca.a);
      if (c) gesto.desvio = { x: gesto.peca.x - c.x, z: gesto.peca.z - c.z };
    }
    tela.setPointerCapture?.(ev.pointerId);
  });

  tela.addEventListener('pointermove', (ev) => {
    if (!ativo()) return;
    if (girando()) {
      tela.style.cursor = ev.buttons ? 'grabbing' : 'grab';
      return mostrarFantasma(null);
    }
    mirar(ev);
    if (estado.pegando) {
      tela.style.cursor = '';
      const lugar = lugarDaPegando();
      mostrarFantasma(lugar);
      // Com o botão apertado, piso, parede e cerca saem em fileira; o móvel é um por clique.
      const emFila = PECAS.get(estado.pegando.p).encaixe !== 'livre';
      if (gesto?.tipo === 'por' && emFila && lugar && !mesmoPonto(lugar, gesto.ultimo)) {
        gesto.ultimo = lugar;
        porNaCasa(lugar);
      }
      return;
    }
    if (!gesto?.peca) {
      if (!ev.buttons) tela.style.cursor = pecaSob() ? 'pointer' : '';
      return;
    }
    if (gesto.tipo === 'clique' && Math.hypot(ev.clientX - gesto.x, ev.clientY - gesto.y) > 5) {
      gesto.tipo = 'arrastar';
      escolher(gesto.peca);
    }
    const c = gesto.tipo === 'arrastar' && gesto.desvio && noPiso(gesto.peca.a);
    if (!c) return;
    const { p, a, g } = gesto.peca;
    const [x, z] = [c.x + gesto.desvio.x, c.z + gesto.desvio.z];
    const divisa = ehCerca(p) && compra.divisa(x, z);
    gesto.ultimo = { p, a, g, ...(divisa || encaixar(p, x, z, g)) };
    mostrarFantasma(gesto.ultimo);
  });

  function soltar(ev) {
    if (!gesto || ev.button !== 0) return;
    const { tipo, antes, peca, ultimo, x: gestoX, y: gestoY } = gesto;
    gesto = null;
    if (tipo === 'por') {
      if (estado.casa.pecas !== antes.pecas) lembrar(antes);
      atualizar();
    } else if (tipo === 'arrastar') {
      mostrarFantasma(null);
      // Sem o r e o l de antes: a cerca que sai da divisa volta para a grade.
      if (ultimo && !mesmoPonto(ultimo, peca))
        moverPeca(peca, { r: undefined, l: undefined, ...ultimo });
    } else if (ativo() && (peca || Math.hypot(ev.clientX - gestoX, ev.clientY - gestoY) < 5)) {
      escolher(peca); // o clique parado num lugar vazio solta a escolha; o arrasto girou a câmera
    }
  }
  tela.addEventListener('pointerup', soltar);
  tela.addEventListener('pointercancel', () => {
    gesto = null;
    mostrarFantasma(null);
  });
  tela.addEventListener('pointerleave', () => !gesto && mostrarFantasma(null));
  tela.addEventListener('contextmenu', (ev) => ativo() && ev.preventDefault());

  // ---------------------------------------------------------------- ações

  function escolher(peca) {
    estado.sel = peca ?? null;
    marcar();
    painelPeca();
  }

  function pegar(id) {
    const mesma = estado.pegando?.p === id;
    estado.pegando = mesma ? null : { p: id, g: 0, virar: false };
    escolher(null);
    if (!mesma) {
      // O telhado e a laje vão em cima do último andar; o resto, no andar da tela, com a casa aberta por cima.
      if (PECAS.get(id).aba === 'telhado') verAndar(andarDoTelhado());
      else if (estado.inteira) verAndar(estado.andar);
    }
    mostrarFantasma(null);
    painelBiblioteca();
    ferramenta();
  }

  /** O botão "Selecionar peças": larga a peça da biblioteca e o giro, e o clique volta a escolher as da casa. */
  function selecionar() {
    if (estado.pegando) pegar(estado.pegando.p);
    pararGiro();
    ferramenta();
    avisar(
      t(
        'Clique numa peça da casa para escolher e arraste para mover. Para os móveis, abra antes o andar deles.'
      )
    );
  }

  /** O botão fica aceso enquanto o clique escolhe peças. */
  function ferramenta() {
    const ligado = !estado.pegando && !girando();
    el('selecionar-peca').classList.toggle('active', ligado);
    el('selecionar-peca').setAttribute('aria-pressed', String(ligado));
  }

  const andarDoTelhado = () =>
    Math.min(
      MAX_ANDAR,
      estado.casa.pecas.reduce((n, o) => (o.p === 'piso' ? Math.max(n, o.a + 1) : n), 1)
    );

  function moverPeca(peca, mudanca) {
    const antes = retrato();
    const nova = mover(estado.casa, peca, mudanca);
    if (!nova) return avisar(t('Não cabe aqui: fora do terreno ou casa cheia.'));
    lembrar(antes);
    estado.sel = nova;
    atualizar();
  }

  function girarTudo() {
    if (estado.pegando) {
      estado.pegando.g = (estado.pegando.g + 1) % 4;
      estado.pegando.virar = !estado.pegando.virar;
      if (fantasma) mostrarFantasma(lugarDaPegando());
    } else if (estado.sel && estado.sel.r === undefined)
      moverPeca(estado.sel, { g: (estado.sel.g + 1) % 4 });
  }

  function apagar() {
    if (!estado.sel) return;
    const peca = estado.sel;
    estado.sel = null;
    mudar((casa) => tirar(casa, peca));
  }

  function duplicar() {
    if (!estado.sel) return;
    const { p, g, a } = estado.sel;
    pegar(p);
    estado.pegando.g = g;
    verAndar(a);
  }

  function verAndar(a, inteira = false) {
    estado.andar = Math.min(MAX_ANDAR, Math.max(0, a));
    estado.inteira = inteira;
    if (estado.sel && estado.sel.a > ate()) estado.sel = null;
    redesenhar();
    painelAndares();
    painelPeca();
  }

  function abrirCasa(casa, aviso) {
    estado.sel = null;
    estado.pegando = null;
    mostrarFantasma(null);
    mudar(() => (estado.casa = compra.adotar(casa)));
    verAndar(0, true);
    painelBiblioteca();
    enquadrar();
    avisar(compra.avisoDoJardim() ?? aviso);
  }

  // ---------------------------------------------------------------- arquivos e render

  function baixar(nome, blob) {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = nome;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  }

  const nomeDeArquivo = () =>
    (estado.casa.nome || 'casa')
      .normalize('NFD')
      .replace(/[^a-zA-Z0-9]+/g, '-')
      .toLowerCase()
      .replace(/^-|-$/g, '') || 'casa';

  function exportarJson() {
    const texto = JSON.stringify(escreverCasa(estado.casa), null, 2);
    baixar(`${nomeDeArquivo()}.json`, new Blob([texto], { type: 'application/json' }));
  }

  async function exportarGlb() {
    const { GLTFExporter } = await import('three/examples/jsm/exporters/GLTFExporter.js');
    const modelo = montarCasa(estado.casa);
    await texturasProntas(); // sem a imagem carregada, o exportador para com erro
    const glb = await new GLTFExporter().parseAsync(modelo, { binary: true });
    baixar(`${nomeDeArquivo()}.glb`, new Blob([glb], { type: 'model/gltf-binary' }));
  }

  async function abrirArquivo(arquivo) {
    let casa = null;
    try {
      casa = lerCasa(JSON.parse(await arquivo.text()));
    } catch {
      // Não é JSON: cai no aviso abaixo.
    }
    if (casa) abrirCasa(casa, t('Casa aberta do arquivo.'));
    else avisar(t('Este arquivo não é uma casa do SCC Builder.'));
  }

  let render = null;
  async function abrirRender() {
    el('render').hidden = false;
    el('render-info').textContent = t('Preparando a cena…');
    el('btn-render-png').disabled = true;
    try {
      const { renderizar } = await import('../projeto/render.js');
      render = await renderizar({
        canvas: el('render-tela'),
        objetos: [chao, casa3d, sol],
        camera,
        noite: false,
        aoAvancar: (n, total, compilando) => {
          el('render-info').textContent = compilando
            ? t('Compilando o render na placa de vídeo (até um minuto na primeira vez)…')
            : n >= total
              ? t('Pronto: ^1 amostras.', n)
              : t('Renderizando: ^1 de ^2 amostras…', n, total);
          el('btn-render-png').disabled = n < 1;
        },
      });
      if (el('render').hidden) fecharRender(); // fechou enquanto a cena era preparada
    } catch (e) {
      el('render-info').textContent = t('O render não abriu neste navegador: ^1', e.message);
    }
  }

  // A tela do render é a mesma do editor de prédios: cada editor só mexe nela no seu modo.
  function fecharRender() {
    if (!ativo()) return;
    el('render').hidden = true;
    render?.parar();
    render = null;
  }

  function baixarRender() {
    if (!render) return;
    const a = document.createElement('a');
    a.href = render.png();
    a.download = `${nomeDeArquivo()}-render.png`;
    a.click();
  }

  // ---------------------------------------------------------------- painéis

  let avisoTimer = 0;
  function avisar(texto) {
    const a = el('casa-aviso');
    a.textContent = texto;
    a.hidden = false;
    clearTimeout(avisoTimer);
    avisoTimer = setTimeout(() => (a.hidden = true), 4000);
  }

  function criar(tag, classe, texto) {
    const e = document.createElement(tag);
    if (classe) e.className = classe;
    if (texto !== undefined) e.textContent = texto;
    return e;
  }

  function linhaDeValor(nome, valor, classe = '') {
    const li = criar('li', classe);
    li.append(criar('span', '', nome), criar('strong', '', valor));
    return li;
  }

  const fotografo = criarFotografo();
  const fotos = new Map();
  /** A foto do card; a primeira de cada peça sai na hora em que a aba abre. */
  function foto(chave, fazer, opcoes) {
    if (!fotos.has(chave)) fotos.set(chave, fotografo.foto(fazer(), opcoes));
    return fotos.get(chave);
  }

  function imagem(url) {
    const img = criar('img');
    img.alt = '';
    if (url) img.src = url;
    return img;
  }

  function painelBiblioteca() {
    el('casa-abas').replaceChildren(
      ...ABAS.map((a) => {
        const b = criar('button', `btn${a.id === estado.aba ? ' ativa' : ''}`, a.nome);
        b.type = 'button';
        b.setAttribute('aria-pressed', String(a.id === estado.aba));
        b.addEventListener('click', () => {
          estado.aba = a.id;
          painelBiblioteca();
        });
        return b;
      })
    );
    const { cores } = estado.casa;
    el('casa-pecas').replaceChildren(
      ...[...PECAS.values()]
        .filter((p) => p.aba === estado.aba)
        .map((p) => {
          const atual = estado.pegando?.p === p.id;
          const b = criar('button', `item${atual ? ' atual' : ''}`);
          b.type = 'button';
          b.dataset.peca = p.id;
          b.setAttribute('aria-pressed', String(atual));
          b.append(
            imagem(foto(`${p.id}/${JSON.stringify(cores)}`, () => pecaSolta(p.id, cores))),
            criar('span', '', p.nome),
            criar('strong', '', thaler(p.preco))
          );
          b.addEventListener('click', () => pegar(p.id));
          return b;
        })
    );
    el('casa-dica').textContent = estado.pegando
      ? t('Clique na casa para pôr. R gira a peça, Esc solta. O botão direito gira a câmera.')
      : t(
          'Escolha uma peça e clique na casa. Clique numa peça da casa para mover, girar ou apagar. Arraste um lugar vazio para girar a câmera.'
        );
  }

  function painelValor() {
    const r = resumo(estado.casa);
    el('casa-total').textContent = thaler(r.total);
    el('casa-valores').replaceChildren(
      linhaDeValor(t('Estrutura'), thaler(r.estrutura)),
      linhaDeValor(t('Móveis'), thaler(r.moveis)),
      linhaDeValor(t('Área externa'), thaler(r.externo)),
      linhaDeValor(t('Área construída'), t('^1 m²', numero(r.area))),
      linhaDeValor(t('Aluguel sugerido por dia'), thaler(r.aluguelDia)),
      linhaDeValor(t('Sua parte em 30 dias alugada (90%)'), thaler(r.donoEm30Dias))
    );
    el('casa-lista').replaceChildren(
      ...contagem(estado.casa).map((x) =>
        linhaDeValor(`${x.quantas} × ${x.peca.nome}`, thaler(x.total))
      )
    );
    el('casa-desfazer').disabled = !estado.desfazer.length;
    el('casa-refazer').disabled = !estado.refazer.length;
  }

  function painelPeca() {
    const peca = estado.sel && PECAS.get(estado.sel.p);
    el('casa-peca').hidden = !peca;
    if (!peca) return;
    el('casa-peca-nome').textContent = `${peca.nome} · ${thaler(peca.preco)}`;
  }

  function painelAndares() {
    const teto = Math.min(MAX_ANDAR, estado.casa.pecas.reduce((n, o) => Math.max(n, o.a), 0) + 1);
    const botao = (texto, ligado, aoClicar) => {
      const b = criar('button', `btn${ligado ? ' ativa' : ''}`, texto);
      b.type = 'button';
      b.setAttribute('aria-pressed', String(ligado));
      b.addEventListener('click', aoClicar);
      return b;
    };
    el('casa-andares').replaceChildren(
      botao(t('Casa inteira'), estado.inteira, () => verAndar(estado.andar, true)),
      ...Array.from({ length: Math.max(teto, estado.andar) + 1 }, (_, a) =>
        botao(nomeDoAndar(a), !estado.inteira && a === estado.andar, () => verAndar(a))
      )
    );
  }

  function painelCores() {
    for (const [k, opcoes] of Object.entries(ACABAMENTOS)) {
      const s = el(`casa-cor-${k}`);
      if (!s.options.length) for (const o of opcoes) s.append(new Option(o.nome, o.id));
      s.value = estado.casa.cores[k];
    }
    if (document.activeElement !== el('casa-nome')) el('casa-nome').value = estado.casa.nome;
  }

  /** Os cards das casas prontas: o mesmo modelo, com o preço de compra ou o aluguel por dia. */
  function painelModelos() {
    for (const [id, ligado] of [
      ['casa-ver-comprar', !estado.alugar],
      ['casa-ver-alugar', estado.alugar],
    ]) {
      el(id).classList.toggle('ativa', ligado);
      el(id).setAttribute('aria-pressed', String(ligado));
    }
    el('casa-cards').replaceChildren(
      ...MODELOS.map((m) => {
        const r = resumo(m.casa);
        const card = criar('article', 'casa-card');
        card.dataset.modelo = m.id;
        const fatos = [
          t('^1 m²', numero(r.area)),
          r.camas === 1 ? t('1 cama') : t('^1 camas', r.camas),
          r.banheiros === 1 ? t('1 banheiro') : t('^1 banheiros', r.banheiros),
        ];
        if (r.andares > 1) fatos.push(t('^1 andares', r.andares));
        const preco = criar(
          'p',
          'casa-card-preco',
          estado.alugar ? t('^1 THALER por dia', numero(r.aluguelDia)) : thaler(r.total)
        );
        const detalhe = criar(
          'p',
          'info fraco',
          estado.alugar
            ? t('O dono recebe ^1 THALER em 30 dias alugada (90%)', numero(r.donoEm30Dias))
            : t('^1 da estrutura · ^2 dos móveis', numero(r.estrutura), numero(r.moveis))
        );
        const usar = criar('button', 'btn btn-primary', t('Montar esta casa'));
        usar.type = 'button';
        usar.addEventListener('click', () => {
          fecharModelos();
          abrirCasa(copiarCasa(m.casa), t('Mude o que quiser. Ctrl+Z traz a casa anterior.'));
        });
        card.append(
          imagem(foto(`modelo/${m.id}`, () => montarCasa(m.casa), { casa: true })),
          criar('h4', '', m.casa.nome),
          criar('p', 'info', m.descricao),
          criar('p', 'info fraco', fatos.join(' · ')),
          preco,
          detalhe,
          usar
        );
        return card;
      })
    );
  }

  function abrirModelos() {
    painelModelos();
    el('casa-modelos').hidden = false;
  }
  function fecharModelos() {
    el('casa-modelos').hidden = true;
  }

  function atualizar() {
    guardar();
    redesenhar();
    painelValor();
    painelPeca();
    painelAndares();
    painelCores();
    compra.atualizar();
  }

  // ---------------------------------------------------------------- câmera

  function enquadrarCaixa(caixa, folga) {
    if (caixa.isEmpty()) caixa.set(new THREE.Vector3(-5, 0, -5), new THREE.Vector3(5, 3, 5));
    const meio = caixa.getCenter(new THREE.Vector3());
    const raioDaCaixa = caixa.getSize(new THREE.Vector3()).length() / 2;
    // Na tela mais alta que larga, quem corta é a largura.
    const abertura =
      Math.tan(THREE.MathUtils.degToRad(camera.fov / 2)) * Math.min(1, camera.aspect);
    const longe = (raioDaCaixa * folga) / abertura;
    orbita.target.copy(meio);
    camera.position.set(0.55, 0.6, 1).normalize().multiplyScalar(longe).add(meio);
    camera.lookAt(meio);
  }

  function enquadrar() {
    const caixa = new THREE.Box3().setFromObject(casa3d);
    const lote = compra.contorno();
    if (lote) caixa.union(new THREE.Box3().setFromObject(lote));
    enquadrarCaixa(caixa, 0.85);
  }

  // ---------------------------------------------------------------- ligações

  const aoClicar = {
    'casa-desfazer': () => voltar(estado.desfazer, estado.refazer),
    'casa-refazer': () => voltar(estado.refazer, estado.desfazer),
    'selecionar-peca': selecionar,
    'casa-girar': girarTudo,
    'casa-duplicar': duplicar,
    'casa-apagar': apagar,
    'casa-btn-modelos': abrirModelos,
    'casa-modelos-fechar': fecharModelos,
    'casa-do-zero': () => {
      fecharModelos();
      abrirCasa(novaCasa(), t('Terreno vazio. Comece pelo piso.'));
    },
    'casa-ver-comprar': () => {
      estado.alugar = false;
      painelModelos();
    },
    'casa-ver-alugar': () => {
      estado.alugar = true;
      painelModelos();
    },
    'casa-render': abrirRender,
    'btn-render-fechar': fecharRender,
    'btn-render-png': baixarRender,
    'casa-glb': exportarGlb,
    'casa-json': exportarJson,
  };
  for (const [id, fazer] of Object.entries(aoClicar)) el(id).addEventListener('click', fazer);

  el('casa-arquivo').addEventListener('change', (ev) => {
    const [arquivo] = ev.target.files;
    ev.target.value = ''; // o mesmo arquivo pode ser aberto de novo
    if (arquivo) abrirArquivo(arquivo);
  });
  el('casa-nome').addEventListener('input', (ev) => {
    estado.casa.nome = ev.target.value;
    guardar();
  });
  for (const k of Object.keys(ACABAMENTOS))
    el(`casa-cor-${k}`).addEventListener('change', (ev) => {
      mudar((casa) => (casa.cores = { ...casa.cores, [k]: ev.target.value }));
      painelBiblioteca();
    });

  const SETAS = {
    ArrowLeft: [-1, 0],
    ArrowRight: [1, 0],
    ArrowUp: [0, -1],
    ArrowDown: [0, 1],
  };

  window.addEventListener('keydown', (ev) => {
    if (!ativo() || /^(INPUT|SELECT|TEXTAREA)$/.test(ev.target.tagName)) return;
    const tecla = ev.key.toLowerCase();
    if (ev.ctrlKey || ev.metaKey) {
      const acao = {
        z: ev.shiftKey ? aoClicar['casa-refazer'] : aoClicar['casa-desfazer'],
        y: aoClicar['casa-refazer'],
        d: duplicar,
      }[tecla];
      if (!acao) return;
      ev.preventDefault();
      return acao();
    }
    if (ev.key === 'Escape') {
      if (!el('render').hidden) return fecharRender();
      if (!el('casa-compra').hidden) return (el('casa-compra').hidden = true);
      if (!el('casa-modelos').hidden) return fecharModelos();
      if (estado.pegando) return pegar(estado.pegando.p);
      return escolher(null);
    }
    if (tecla === 'v') return selecionar();
    if (tecla === 'r') return girarTudo();
    if (ev.key === 'Delete' || ev.key === 'Backspace') return apagar();
    const seta = SETAS[ev.key];
    // Sem peça escolhida, as setas levam a casa inteira pelo lote.
    if (seta && !estado.sel && compra.aberto()) {
      ev.preventDefault();
      return compra.mover(seta[0] * 3, seta[1] * 3);
    }
    if (seta && estado.sel && estado.sel.r === undefined) {
      ev.preventDefault();
      const { encaixe } = PECAS.get(estado.sel.p);
      const passo = encaixe === 'livre' ? PASSO_LIVRE : 3;
      moverPeca(estado.sel, {
        x: estado.sel.x + seta[0] * passo,
        z: estado.sel.z + seta[1] * passo,
      });
    }
  });

  compra = abrirCompra({
    raiz,
    casa: () => estado.casa,
    mudar: (acao) => {
      estado.sel = null;
      mudar(acao);
    },
    trocar: abrirCasa,
    enquadrar,
    avisar,
    aoTrocarLote,
  });
  atualizar();
  painelBiblioteca();
  // As texturas chegam depois da primeira foto: tira as fotos de novo com elas.
  const prontas = texturasProntas().then(() => {
    fotos.clear();
    painelBiblioteca();
    if (!el('casa-modelos').hidden) painelModelos();
  });

  return {
    ceu,
    prontas,
    abrirLote: compra.abrir,
    lote: () => (compra.aberto() ? estado.casa.planta.lote : null),
    abrirModelos,
    ferramenta,
    enquadrar,
    enquadrarSelecao: () => (estado.sel ? enquadrarCaixa(caixaDa(estado.sel), 1.8) : enquadrar()),
    objeto: () => casa3d,
  };
}
