/**
 * Editor de projetos de casa do SCC Builder (ADR-0018): o mesmo JSON `scc.projeto/v1` que o modo obra do jogo edita,
 * desenhado pelas mesmas peças (montador.js) em cima do lote. O world mede, confere e cobra (ADR-0002); o editor só
 * mostra o que o world responde.
 *
 * - Abre pelo número do lote (?lote=57044, ou a lista "Meus lotes"): o rascunho do dono, senão o projeto vigente,
 *   senão o projeto pronto do tipo da casa, no meio do lote.
 * - Largura, profundidade e andares nos controles deslizantes; estilo, telhado e térreo nas listas; a posição e a
 *   rotação nos campos ou no teclado (setas: 0,5 m; Q/E: 15°).
 * - Peça por célula: o clique na fachada escolhe; as listas do painel trocam a forma, o material e o extra. Como no
 *   jogo: Shift + botão direito troca a forma, Ctrl + botão direito o material, Alt + botão direito o extra.
 *   Ctrl+Z / Ctrl+Y desfazem e refazem; L troca dia e noite.
 * - A cada mudança, meio segundo depois, o world orça (precisa do token do dono: o jogo abre com #token=).
 *   "Salvar rascunho" grava sem cobrar; "Construir…" cobra em THALER, com confirmação.
 * - Exporta o GLB da casa (para ver em outro programa) e o JSON do projeto; abre um JSON salvo.
 * - Galeria (fase 4): os projetos construídos na cidade, com miniatura; "Copiar" traz um deles para o lote, sem cobrar.
 * - Biblioteca (fase 4): o catálogo do kit em cartões com miniatura; o clique põe a peça na célula escolhida, troca o
 *   estilo do prédio ou começa de um projeto pronto. Nada é cobrado até construir.
 */
import * as THREE from 'three';

import { aplicarNoDom, locale, t } from '../i18n/index.js';
import { aplicarKit, kit, materiaisDo, opcoes, pecaDe } from './kit.js';
import { acertar, alturaCorpo, montar, noite, retangulo } from './montador.js';
import { carregarModelos, realistas } from './modelos.js';
import { ambiente, editorProjeto } from './ambiente.js';
import { amostraDo, CAMPO_PREDIO, GRUPOS, itensDo } from './biblioteca.js';
import { criarMiniaturista } from './miniatura.js';
import { renderizar } from './render.js';
import { andarCelula, criarMarca, posicionar, retanguloDaFachada } from './selecao.js';
import { criarMundo } from './mundo.js';
import {
  aparar,
  cantosDaPlanta,
  celulaEm,
  copiarDaGaleria,
  copiarProjeto,
  escreverProjeto,
  LADOS,
  lerProjeto,
  novoProjeto,
  porCelula,
  vaosDo,
} from './projeto.js';

const MAX_VAOS = 8;
const MAX_ANDARES = 12;
const PASSO = 0.5;
const GIRO = 15;

const estado = {
  mundo: criarMundo(),
  loteId: null,
  lote: null, // { id, zone, polygon, setback_m, max_height_m, far, mine }
  centro: [0, 0], // o centro do lote (a cena fica em volta dele)
  projeto: null,
  vigente: null,
  baseCentavos: -1,
  // Fase 2: taxa de reforma (0 na primeira obra do prédio do projeto), o prédio do lote e as unidades dele.
  taxaCentavos: 0,
  predio: null,
  unidades: null,
  desfazer: [],
  refazer: [],
  sel: { lado: 'frente', andar: 0, vao: 0 },
  orcamento: null,
  orcando: false,
  orcarTimer: 0,
  noite: false,
};

// ------------------------------------------------------------------ cena

// O renderizador, a câmera e a órbita são os do ambiente 3D do conversor (ambiente.js); a cena do editor é um grupo
// dentro da dele, que o viewer põe e tira ao trocar de modo. O loop de desenho também é o do viewer.
const { renderer, camera, orbita } = ambiente;
const tela = renderer.domElement;
const cena = ambiente.raiz;

const ceu = new THREE.HemisphereLight(0xdfefff, 0x4a5a3a, 1.1);
const sol = new THREE.DirectionalLight(0xffffff, 2.2);
sol.position.set(-30, 45, -20);
sol.castShadow = true;
sol.shadow.mapSize.set(2048, 2048);
Object.assign(sol.shadow.camera, { left: -40, right: 40, top: 40, bottom: -40, far: 150 });
cena.add(ceu, sol);

const chao = new THREE.Mesh(
  new THREE.PlaneGeometry(400, 400),
  new THREE.MeshStandardMaterial({ color: 0x5f7f3e, roughness: 1 })
);
chao.rotation.x = -Math.PI / 2;
chao.receiveShadow = true;
cena.add(chao);

// O jogo é de mão esquerda e espelha o x da web; este grupo desfaz isso, e o resto usa os números do jogo.
const mundoJogo = new THREE.Group();
mundoJogo.scale.z = -1;
cena.add(mundoJogo);
const raizCasa = new THREE.Group();
mundoJogo.add(raizCasa);
let casa = null;
let linhaLote = null;
const linhaPlanta = new THREE.LineLoop(
  new THREE.BufferGeometry(),
  new THREE.LineBasicMaterial({ color: 0x22dd55 })
);
mundoJogo.add(linhaPlanta);

// A fachada da célula escolhida (contorno fraco), a célula sob o mouse (branca) e a escolhida (ciano forte).
const marcaFachada = criarMarca({ cor: 0x19d9ff, preenchimento: 0.05, espessura: 0.06 });
const marcaSob = criarMarca({ cor: 0xffffff, preenchimento: 0.12, espessura: 0.08 });
const marcaSel = criarMarca({ cor: 0x19d9ff, preenchimento: 0.22, espessura: 0.16 });
raizCasa.add(marcaFachada, marcaSob, marcaSel);
for (const m of [marcaFachada, marcaSob, marcaSel, linhaPlanta]) m.userData.semRender = true;

/** Um ponto da web (x, z) na cena do jogo (em volta do centro do lote). */
const naCena = (x, z, y = 0) => new THREE.Vector3(-(x - estado.centro[0]), y, z - estado.centro[1]);

function diaNoite(acesa) {
  estado.noite = acesa;
  noite(acesa);
  ambiente.cena.background = new THREE.Color(acesa ? 0x0b1020 : 0x9ec9ef);
  ceu.intensity = acesa ? 0.15 : 1.1;
  sol.intensity = acesa ? 0.05 : 2.2;
  el('btn-noite').textContent = acesa ? t('Ver de dia') : t('Ver à noite');
}

// ------------------------------------------------------------------ desenho

function desenharLote() {
  if (linhaLote) mundoJogo.remove(linhaLote);
  linhaLote = null;
  const poly = estado.lote?.polygon;
  if (!poly?.length) return;
  const g = new THREE.BufferGeometry().setFromPoints(poly.map(([x, z]) => naCena(x, z, 0.06)));
  linhaLote = new THREE.LineLoop(g, new THREE.LineBasicMaterial({ color: 0xffffff }));
  mundoJogo.add(linhaLote);
}

function remontar(orcar = true) {
  const p = estado.projeto;
  if (casa) {
    raizCasa.remove(casa.grupo);
    casa.grupo.traverse((o) => !o.userData.doKit && o.geometry?.dispose());
  }
  casa = montar(p);
  raizCasa.add(casa.grupo);
  raizCasa.position.copy(naCena(p.x, p.z));
  raizCasa.rotation.set(0, (p.rotacao * Math.PI) / 180, 0);
  raizCasa.updateMatrixWorld(true);
  linhaPlanta.geometry.dispose();
  linhaPlanta.geometry = new THREE.BufferGeometry().setFromPoints(
    cantosDaPlanta(p, kit.vao).map(([x, z]) => naCena(x, z, 0.08))
  );
  marcar(marcaSel, estado.sel);
  painelProjeto();
  ambiente.aoMudar();
  if (orcar) agendarOrcamento();
}

function marcar(q, c) {
  const p = estado.projeto;
  if (!c || !p || c.andar >= p.andares || c.vao >= vaosDo(p, c.lado)) {
    q.visible = false;
    return;
  }
  posicionar(q, retangulo(p, c.lado, c.andar, c.vao));
  if (q !== marcaSel) return;
  const n = vaosDo(p, c.lado);
  posicionar(
    marcaFachada,
    retanguloDaFachada(
      retangulo(p, c.lado, 0, 0),
      retangulo(p, c.lado, 0, n - 1),
      retangulo(p, c.lado, 0, 0),
      retangulo(p, c.lado, p.andares - 1, 0)
    )
  );
}

const nomeAndar = (a) => (a === 0 ? t('térreo') : t('^1º andar', a));

/** O rótulo da célula escolhida, preso ao topo dela na tela; some quando a face fica de costas para a câmera. */
const ondeRotulo = new THREE.Vector3();
function rotularSelecao() {
  const r = el('rotulo-sel');
  if (!r) return;
  if (!marcaSel.visible) return void (r.hidden = true);
  const s = estado.sel;
  const normal = new THREE.Vector3(0, 0, 1).applyQuaternion(
    marcaSel.getWorldQuaternion(new THREE.Quaternion())
  );
  const centro = marcaSel.getWorldPosition(new THREE.Vector3());
  const deFrente = normal.dot(camera.position.clone().sub(centro)) > 0;
  const topo = marcaSel.userData.barras[0].getWorldPosition(ondeRotulo).project(camera);
  if (!deFrente || topo.z > 1) return void (r.hidden = true);
  r.hidden = false;
  r.textContent = `${nomeLado(s.lado)} · ${nomeAndar(s.andar)} · ${t('vão ^1', s.vao + 1)}`;
  // O rótulo mora no contêiner da vista, e o canvas pode não começar no canto dele.
  const c = tela.getBoundingClientRect();
  const pai = r.offsetParent?.getBoundingClientRect() ?? { left: 0, top: 0 };
  r.style.left = `${c.left - pai.left + ((topo.x + 1) / 2) * c.width}px`;
  r.style.top = `${c.top - pai.top + ((1 - topo.y) / 2) * c.height}px`;
}

function escolher(c) {
  estado.sel = c;
  marcar(marcaSel, c);
  painelProjeto();
}

// ------------------------------------------------------------------ edição

function mudar(fn) {
  estado.desfazer.push(escreverProjeto(estado.projeto));
  if (estado.desfazer.length > 100) estado.desfazer.shift();
  estado.refazer = [];
  fn(estado.projeto);
  aparar(estado.projeto);
  remontar();
}

function voltar(de, para) {
  if (!de.length) return;
  para.push(escreverProjeto(estado.projeto));
  estado.projeto = lerProjeto(de.pop());
  remontar();
}

const zona = () => estado.lote?.zone ?? 'residential';

/** Troca a forma, o material ou o extra da célula, na ordem do kit. */
function trocar(c, o) {
  if (!c) return;
  estado.sel = { ...c };
  const atual = celulaEm(estado.projeto, c.lado, c.andar, c.vao);
  const nova = atual
    ? { ...atual }
    : { andar: c.andar, vao: c.vao, peca: null, material: null, extra: null, materialExtra: null };
  if (o === 'forma') {
    const ops = opcoes('fachada', zona(), c.andar);
    const i = ops.findIndex((p) => p.id === (nova.peca ?? 'parede_lisa'));
    const prox = ops.length ? ops[(i + 1) % ops.length] : null;
    nova.peca = !prox || prox.id === 'parede_lisa' ? null : prox.id;
    nova.material = null;
  } else if (o === 'material') {
    const peca = pecaDe(nova.peca ?? 'parede_lisa');
    if (!peca?.material) return avisar(t('Esta peça não troca de material.'));
    const ops = materiaisDo(peca.material);
    const i = ops.findIndex((m) => m.id === nova.material);
    const prox = i + 1 >= ops.length ? null : ops[i + 1].id;
    if (!nova.peca && prox) nova.peca = 'parede_lisa';
    nova.material = prox;
    if (nova.peca === 'parede_lisa' && !prox) nova.peca = null;
  } else {
    const ops = opcoes('extra', zona());
    const i = ops.findIndex((p) => p.id === nova.extra);
    nova.extra = i + 1 >= ops.length ? null : ops[i + 1].id;
    nova.materialExtra = null;
  }
  mudar((p) => porCelula(p, c.lado, nova));
}

function porNaCelula(campo, valor) {
  const c = estado.sel;
  const atual = celulaEm(estado.projeto, c.lado, c.andar, c.vao);
  const nova = atual
    ? { ...atual }
    : { andar: c.andar, vao: c.vao, peca: null, material: null, extra: null, materialExtra: null };
  nova[campo] = valor || null;
  if (campo === 'peca') nova.material = null;
  if (campo === 'extra') nova.materialExtra = null;
  if (campo === 'material' && valor && !nova.peca) nova.peca = 'parede_lisa';
  if (nova.peca === 'parede_lisa' && !nova.material) nova.peca = null;
  mudar((p) => porCelula(p, c.lado, nova));
}

// ------------------------------------------------------------------ world

function agendarOrcamento() {
  clearTimeout(estado.orcarTimer);
  if (!estado.mundo.logado || !estado.loteId) return painelOrcamento();
  estado.orcarTimer = setTimeout(orcar, 500);
  painelOrcamento();
}

async function orcar() {
  estado.orcando = true;
  painelOrcamento();
  try {
    estado.orcamento = await estado.mundo.orcar(estado.loteId, escreverProjeto(estado.projeto));
  } catch (e) {
    estado.orcamento = null;
    avisar(e.message);
  }
  estado.orcando = false;
  const recuo = checagem('fits_setback');
  linhaPlanta.material.color.setHex(!recuo || recuo.ok ? 0x22dd55 : 0xff3b3b);
  painelOrcamento();
}

const checagem = (codigo) => estado.orcamento?.checks?.find((c) => c.code === codigo) ?? null;
const total = () => estado.orcamento?.cost?.total_cents ?? -1;
const cobranca = () =>
  total() < 0 || estado.baseCentavos < 0
    ? -1
    : Math.max(0, total() - estado.baseCentavos) + estado.taxaCentavos;
const outorga = () => estado.orcamento?.outorga ?? null;

async function abrirLote(id) {
  const m = estado.mundo;
  avisar(t('Abrindo o lote ^1…', id), 10);
  try {
    if (!kit.versao) aplicarKit(await m.kit());
    const { lot } = await m.lote(id);
    estado.loteId = id;
    estado.lote = lot;
    const poly = lot.polygon ?? [];
    estado.centro = poly.length ? centroide(poly) : [0, 0];

    let ativo = null;
    let rascunho = null;
    let tipo = 't1';
    let casa = false;
    estado.baseCentavos = -1;
    estado.predio = null;
    estado.unidades = null;
    try {
      const r = await m.projeto(id);
      ativo = lerProjeto(r.project.project);
      estado.baseCentavos = r.project.total_cents;
    } catch {
      /* sem projeto vigente */
    }
    if (m.logado && lot.mine) {
      try {
        rascunho = lerProjeto((await m.rascunho(id)).draft.project);
      } catch {
        /* sem rascunho */
      }
      try {
        const casas = (await m.minhasCasas()).properties ?? [];
        const minha = casas.find((c) => c.lot_id === id);
        if (minha) {
          tipo = minha.type;
          casa = true;
        }
      } catch {
        /* sem casa */
      }
    }
    // Fase 2: o lote sem casa nas zonas de prédio parte do pronto da zona (loja, prédio) e vira o prédio do projeto.
    const daZona = !casa && kit.prontosZona[lot.zone];
    if (daZona) tipo = daZona;
    const pronto = lerProjeto(kit.prontos[tipo]) ?? novoProjeto();
    estado.taxaCentavos = ativo || !daZona ? kit.taxaReformaCentavos : 0;
    if (!ativo && daZona) estado.baseCentavos = 0;
    if (!ativo) noMeio(pronto, poly);
    estado.vigente = ativo ?? pronto;
    estado.projeto = copiarProjeto(rascunho ?? estado.vigente);
    estado.desfazer = [];
    estado.refazer = [];
    estado.orcamento = null;
    if (estado.baseCentavos < 0 && m.logado && lot.mine) {
      try {
        estado.baseCentavos = (await m.orcar(id, escreverProjeto(pronto))).cost.total_cents;
      } catch {
        /* sem base */
      }
    }
    if (ativo && daZona) await carregarPredio();
    else painelUnidades();
    history.replaceState(null, '', `?modo=projeto&lote=${id}${location.hash}`);
    desenharLote();
    remontar();
    enquadrar();
    painelLote();
    avisar(
      rascunho
        ? t('Rascunho aberto.')
        : ativo
          ? t('Projeto vigente aberto.')
          : t('Projeto pronto no meio do lote.')
    );
  } catch (e) {
    avisar(t('O lote não abriu: ^1', e.message), 6);
  }
}

function centroide(poly) {
  const s = poly.reduce((a, [x, z]) => [a[0] + x, a[1] + z], [0, 0]);
  return [s[0] / poly.length, s[1] / poly.length];
}

/** Sem projeto vigente: o pronto no meio do lote, com a largura ao longo da divisa mais comprida. */
function noMeio(p, poly) {
  if (!poly.length) return;
  const [cx, cz] = centroide(poly);
  let melhor = 0;
  let r = 0;
  for (let i = 0; i < poly.length; i++) {
    const [ax, az] = poly[i];
    const [bx, bz] = poly[(i + 1) % poly.length];
    const l = Math.hypot(bx - ax, bz - az);
    if (l > melhor) {
      melhor = l;
      r = (Math.atan2(bz - az, bx - ax) * 180) / Math.PI;
    }
  }
  p.x = Math.round(cx * 100) / 100;
  p.z = Math.round(cz * 100) / 100;
  p.rotacao = Math.round(((r % 360) + 360) % 360);
}

function enquadrar() {
  // De frente para a casa (a frente fica em −z local), um pouco de lado e de cima.
  const p = estado.projeto;
  // O ambiente pede para enquadrar ao entrar no modo, e o kit pode ainda não ter chegado do world.
  if (!p) return;
  raizCasa.updateMatrixWorld(true);
  const d = (p.vaosProfundidade * kit.vao) / 2;
  const h = alturaCorpo(p);
  // O prédio alto pede a câmera mais longe e mais alta: cabe inteiro na tela.
  const longe = d + 20 + Math.max(0, h - 8) * 1.3;
  orbita.target.copy(raizCasa.localToWorld(new THREE.Vector3(0, h * 0.45, 0)));
  camera.position.copy(
    raizCasa.localToWorld(new THREE.Vector3(-7 - h * 0.2, 10 + h * 0.35, -longe))
  );
}

/** O prédio do projeto no lote e as unidades dele (fase 2). */
async function carregarPredio() {
  try {
    estado.predio = (await estado.mundo.predio(estado.loteId)).building;
    estado.unidades = (await estado.mundo.unidades(estado.predio.id)).units ?? [];
  } catch {
    estado.predio = null;
    estado.unidades = null;
  }
  painelUnidades();
}

async function gerarUnidades() {
  fecharConfirmacao();
  try {
    const r = await estado.mundo.gerarUnidades(estado.predio.id, pedidoUnidades());
    estado.unidades = r.units;
    avisar(t('^1 unidades geradas.', r.units.length), 6);
  } catch (e) {
    avisar(e.message, 8);
  }
  painelUnidades();
}

const pedidoUnidades = () => ({
  units_per_floor: Number(el('uni-por-andar').value),
  ground_commercial: el('uni-terreo').checked,
  price_cents_per_m2: Math.round(Number(el('uni-preco').value) * 100),
});

function painelUnidades() {
  const caixa = el('unidades');
  caixa.hidden = !estado.predio || !estado.mundo.logado || !estado.lote?.mine;
  if (caixa.hidden) return;
  const n = estado.unidades?.length ?? 0;
  el('unidades-info').textContent = n
    ? t('O prédio tem ^1 unidades. A reforma não muda mais a planta, os andares nem o térreo.', n)
    : t('O prédio ainda não tem unidades.');
  el('unidades-form').hidden = n > 0;
}

async function salvar() {
  try {
    await estado.mundo.salvarRascunho(estado.loteId, escreverProjeto(estado.projeto));
    avisar(t('Rascunho salvo (nada foi cobrado).'));
  } catch (e) {
    avisar(e.message, 6);
  }
}

async function construir() {
  fecharConfirmacao();
  try {
    const r = await estado.mundo.construir(estado.loteId, escreverProjeto(estado.projeto));
    estado.baseCentavos = r.project.total_cents;
    estado.taxaCentavos = kit.taxaReformaCentavos;
    estado.vigente = copiarProjeto(estado.projeto);
    avisar(
      r.project.outorga_scity > 0
        ? t(
            'Obra feita (versão ^1): ^2 THALER e ^3 SCITY de outorga.',
            r.project.version,
            thaler(r.project.charged_cents),
            fmt(r.project.outorga_scity)
          )
        : t(
            'Obra feita (versão ^1): ^2 THALER.',
            r.project.version,
            thaler(r.project.charged_cents)
          ),
      8
    );
    if (r.building_id) await carregarPredio();
    agendarOrcamento();
  } catch (e) {
    const msg = {
      insufficient_thaler: t('THALER insuficiente para a obra.'),
      insufficient_scity: t('SCITY insuficiente para a outorga onerosa.'),
      units_lock_size: t(
        'O prédio já tem unidades: a reforma não muda a planta, os andares nem o térreo.'
      ),
      work_in_progress: t('Já há uma obra em andamento neste lote.'),
    }[e.codigo];
    avisar(msg ?? e.message, 8);
  }
}

// ------------------------------------------------------------------ arquivos

function baixar(nome, blob) {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = nome;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 1000);
}

async function exportarGlb() {
  const { GLTFExporter } = await import('three/examples/jsm/exporters/GLTFExporter.js');
  // O GLB sai no sistema da web de mão direita, em metros, com o chão em y = 0 e a frente em −z.
  const copia = montar(estado.projeto).grupo;
  copia.scale.z = -1;
  const raiz = new THREE.Group();
  raiz.add(copia);
  raiz.updateMatrixWorld(true);
  const glb = await new GLTFExporter().parseAsync(raiz, { binary: true });
  baixar(
    `projeto-lote-${estado.loteId ?? 'novo'}.glb`,
    new Blob([glb], { type: 'model/gltf-binary' })
  );
}

function exportarJson() {
  const texto = JSON.stringify(escreverProjeto(estado.projeto), null, 2);
  baixar(
    `projeto-lote-${estado.loteId ?? 'novo'}.json`,
    new Blob([texto], { type: 'application/json' })
  );
}

async function importarJson(arquivo) {
  try {
    const p = lerProjeto(JSON.parse(await arquivo.text()));
    if (!p) throw new Error('formato');
    if (estado.lote?.polygon?.length && !p.x && !p.z) noMeio(p, estado.lote.polygon);
    mudar((atual) => Object.assign(atual, p));
    avisar(t('Projeto aberto do arquivo.'));
  } catch {
    avisar(t('O arquivo não é um projeto scc.projeto/v1.'), 6);
  }
}

// ------------------------------------------------------------------ galeria (fase 4)

const galeria = { antes: null, carregando: false, miniaturas: null };

async function abrirGaleria() {
  el('galeria').hidden = false;
  el('galeria-lista').replaceChildren();
  galeria.antes = null;
  await maisGaleria();
}

async function maisGaleria() {
  if (galeria.carregando) return;
  galeria.carregando = true;
  el('galeria-info').textContent = t('Carregando…');
  el('btn-galeria-mais').hidden = true;
  try {
    const r = await estado.mundo.galeria(galeria.antes);
    galeria.miniaturas ??= criarMiniaturista();
    await galeria.miniaturas.prontas();
    for (const g of r.projects ?? []) el('galeria-lista').append(cartaoGaleria(g));
    galeria.antes = r.next_before ?? null;
    el('btn-galeria-mais').hidden = !galeria.antes;
    el('galeria-info').textContent = el('galeria-lista').children.length
      ? ''
      : t('Nenhum projeto construído na cidade ainda.');
  } catch (e) {
    el('galeria-info').textContent = t('A galeria não veio do world: ^1', e.message);
  } finally {
    galeria.carregando = false;
  }
}

function cartaoGaleria(g) {
  const p = lerProjeto(g.project);
  const cartao = document.createElement('div');
  cartao.className = 'cartao';
  const img = document.createElement('img');
  img.alt = t('Lote ^1', g.lot_id);
  const url = p && galeria.miniaturas.foto(p);
  if (url) img.src = url;
  const titulo = document.createElement('p');
  titulo.textContent = t('Lote ^1 · versão ^2', g.lot_id, g.version);
  const info = document.createElement('p');
  info.className = 'fraco';
  info.textContent = p
    ? `${t('^1 × ^2 vãos, ^3 andares, ^4 m', p.vaosLargura, p.vaosProfundidade, p.andares, fmt(g.height_m))} · ${thaler(g.total_cents)} THALER`
    : t('Projeto de outra versão do kit.');
  const botao = document.createElement('button');
  botao.className = 'btn';
  botao.textContent = t('Copiar para o meu lote');
  botao.disabled = !p;
  botao.addEventListener('click', () => {
    const novo = copiarDaGaleria(estado.projeto, g.project);
    if (!novo) return;
    mudar((atual) => Object.assign(atual, novo));
    enquadrar();
    el('galeria').hidden = true;
    avisar(t('Projeto do lote ^1 copiado. Nada foi cobrado.', g.lot_id), 5);
  });
  cartao.append(img, titulo, info, botao);
  return cartao;
}

// ------------------------------------------------------------------ biblioteca (fase 4)

const biblioteca = { aba: 'fachada', miniaturas: null, fotos: new Map() };

const nomeAba = (id) =>
  ({
    fachada: t('Janelas e paredes'),
    terreo: t('Portas e vitrines'),
    extra: t('Toldos e floreiras'),
    cobertura: t('Telhados'),
    parede: t('Paredes'),
    esquadria: t('Esquadrias'),
    telha: t('Telhas'),
    pronto: t('Projetos prontos'),
  })[id];

const nomePronto = (id) =>
  ({ t1: t('Casa T1'), t2: t('Casa T2'), t3: t('Casa T3'), loja: t('Loja'), predio: t('Prédio') })[
    id
  ] ?? id;

const motivoBloqueio = (m) =>
  ({
    zona: t('Não vale na zona deste lote.'),
    terreo: t('Só no térreo: escolha uma célula do andar 0.'),
    andar: t('Só a partir do 1º andar.'),
    comercio: t('Só nas zonas mista e comercial.'),
  })[m] ?? '';

async function abrirBiblioteca() {
  const b = el('biblioteca');
  b.hidden = !b.hidden;
  if (b.hidden) return;
  biblioteca.miniaturas ??= criarMiniaturista(200, 150);
  await biblioteca.miniaturas.prontas();
  desenharBiblioteca();
}

function desenharBiblioteca() {
  el('biblioteca-abas').replaceChildren(
    ...GRUPOS.map((g) => {
      const botao = document.createElement('button');
      botao.className = 'btn';
      botao.classList.toggle('ativa', g.id === biblioteca.aba);
      botao.textContent = nomeAba(g.id);
      botao.addEventListener('click', () => {
        biblioteca.aba = g.id;
        desenharBiblioteca();
      });
      return botao;
    })
  );
  const itens = itensDo(biblioteca.aba, { zona: zona(), andar: estado.sel.andar });
  el('biblioteca-lista').replaceChildren(...itens.map(cartaoBiblioteca));
  atualizarBiblioteca();
}

function cartaoBiblioteca(item) {
  const botao = document.createElement('button');
  botao.className = 'item';
  botao.dataset.id = item.id;
  const chave = `${item.grupo}:${item.id}`;
  if (!biblioteca.fotos.has(chave)) {
    const amostra = amostraDo(item);
    const perto = item.grupo === 'pronto' ? {} : { lado: 0.1, folga: 0.6 };
    biblioteca.fotos.set(chave, amostra ? biblioteca.miniaturas.foto(amostra, perto) : null);
  }
  const img = document.createElement('img');
  img.alt = '';
  const url = biblioteca.fotos.get(chave);
  if (url) img.src = url;
  const nome = document.createElement('span');
  nome.textContent = item.grupo === 'pronto' ? nomePronto(item.id) : item.rotulo;
  botao.append(img, nome);
  if (item.custoCentavos) {
    const custo = document.createElement('span');
    custo.className = 'fraco';
    custo.textContent = `${thaler(item.custoCentavos)} THALER`;
    botao.append(custo);
  }
  botao.addEventListener('click', () => usarDaBiblioteca(item));
  return botao;
}

/** Acende o item que o projeto usa agora e apaga o que a célula escolhida não aceita, sem redesenhar os cartões. */
function atualizarBiblioteca() {
  if (el('biblioteca').hidden || !estado.projeto) return;
  const p = estado.projeto;
  const s = estado.sel;
  const grupo = GRUPOS.find((g) => g.id === biblioteca.aba);
  el('biblioteca-alvo').textContent =
    grupo.alvo === 'celula'
      ? t(
          'Vai na célula escolhida: ^1, andar ^2, vão ^3. Clique na casa para escolher outra.',
          nomeLado(s.lado),
          s.andar,
          s.vao + 1
        )
      : grupo.alvo === 'predio'
        ? t('Vale para o prédio inteiro.')
        : t('Troca o projeto inteiro e mantém a posição no lote.');
  const c = celulaEm(p, s.lado, s.andar, s.vao);
  const atual =
    grupo.id === 'extra'
      ? c?.extra
      : grupo.alvo === 'celula'
        ? (c?.peca ?? 'parede_lisa')
        : grupo.alvo === 'predio'
          ? p[CAMPO_PREDIO[grupo.id]]
          : null;
  const itens = itensDo(grupo.id, { zona: zona(), andar: s.andar });
  for (const botao of el('biblioteca-lista').children) {
    const item = itens.find((i) => i.id === botao.dataset.id);
    botao.disabled = !item?.permitido;
    botao.title = item?.permitido ? '' : motivoBloqueio(item?.motivo);
    botao.classList.toggle('atual', botao.dataset.id === atual);
  }
}

function usarDaBiblioteca(item) {
  if (!item.permitido) return;
  const grupo = GRUPOS.find((g) => g.id === item.grupo);
  if (grupo.alvo === 'celula') {
    const c = celulaEm(estado.projeto, estado.sel.lado, estado.sel.andar, estado.sel.vao);
    if (item.grupo === 'extra') porNaCelula('extra', c?.extra === item.id ? '' : item.id);
    else porNaCelula('peca', item.id === 'parede_lisa' ? '' : item.id);
  } else if (grupo.alvo === 'predio') {
    mudar((p) => (p[CAMPO_PREDIO[item.grupo]] = item.id));
  } else {
    const novo = copiarDaGaleria(estado.projeto, kit.prontos[item.id]);
    if (!novo) return;
    mudar((atual) => Object.assign(atual, novo));
    enquadrar();
    avisar(t('Projeto pronto aplicado. Nada foi cobrado.'), 4);
  }
}

// ------------------------------------------------------------------ render (path tracing)

let render = null;

async function abrirRender() {
  const caixa = el('render');
  caixa.hidden = false;
  el('render-info').textContent = t('Preparando a cena…');
  el('btn-render-png').disabled = true;
  try {
    render = await renderizar({
      canvas: el('render-tela'),
      objetos: [chao, mundoJogo, sol],
      camera,
      noite: estado.noite,
      aoAvancar: (n, total, compilando) => {
        el('render-info').textContent = compilando
          ? t('Compilando o render na placa de vídeo (até um minuto na primeira vez)…')
          : n >= total
            ? t('Pronto: ^1 amostras.', n)
            : t('Renderizando: ^1 de ^2 amostras…', n, total);
        el('btn-render-png').disabled = n < 1;
      },
    });
  } catch (e) {
    el('render-info').textContent = t('O render não abriu neste navegador: ^1', e.message);
  }
}

function fecharRender() {
  el('render').hidden = true;
  const r = render;
  render = null;
  r?.parar();
}

function baixarRender() {
  if (!render) return;
  const a = document.createElement('a');
  a.href = render.png();
  a.download = `lote-${estado.lote?.id ?? 'projeto'}-render.png`;
  a.click();
}

// ------------------------------------------------------------------ tela

const el = (id) => document.getElementById(id);
const thaler = (c) =>
  c < 0
    ? '…'
    : (c / 100).toLocaleString(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const nomeLado = (l) =>
  ({ frente: t('Frente'), fundos: t('Fundos'), esquerda: t('Esquerda'), direita: t('Direita') })[l];

let avisoTimer = 0;
function avisar(texto, segundos = 3.5) {
  const a = el('aviso');
  a.textContent = texto;
  a.hidden = false;
  clearTimeout(avisoTimer);
  avisoTimer = setTimeout(() => (a.hidden = true), segundos * 1000);
}

function opcoesSelect(sel, itens, atual, vazio) {
  sel.replaceChildren();
  if (vazio) sel.append(new Option(vazio, ''));
  for (const [v, texto] of itens) sel.append(new Option(texto, v));
  sel.value = atual ?? '';
}

function painelLote() {
  const l = estado.lote;
  el('lote-info').textContent = l
    ? t('Lote ^1 · zona ^2 · ^3 m²', l.id, l.zone, l.area_m2) + (l.mine ? ` · ${t('seu')}` : '')
    : t('Nenhum lote aberto.');
  el('login').textContent = estado.mundo.logado
    ? t('Entrou pelo jogo: o world orça, guarda e constrói.')
    : t(
        'Sem login: dá para montar e exportar; para orçar e construir, abra pelo jogo (dono do lote).'
      );
}

function painelProjeto() {
  const p = estado.projeto;
  if (!p) return;
  el('largura').value = p.vaosLargura;
  el('largura-v').textContent = `${p.vaosLargura * kit.vao} m`;
  el('profundidade').value = p.vaosProfundidade;
  el('profundidade-v').textContent = `${p.vaosProfundidade * kit.vao} m`;
  el('andares').value = p.andares;
  el('andares-v').textContent = String(p.andares);
  el('pos-x').value = p.x;
  el('pos-z').value = p.z;
  el('rotacao').value = p.rotacao;
  opcoesSelect(
    el('parede'),
    materiaisDo('parede').map((m) => [m.id, m.rotulo]),
    p.parede
  );
  opcoesSelect(
    el('moldura'),
    materiaisDo('esquadria').map((m) => [m.id, m.rotulo]),
    p.moldura
  );
  opcoesSelect(
    el('telha'),
    materiaisDo('cobertura').map((m) => [m.id, m.rotulo]),
    p.telha
  );
  opcoesSelect(
    el('cobertura'),
    opcoes('cobertura', zona()).map((x) => [x.id, x.rotulo]),
    p.cobertura
  );
  const comercio = zona() === 'mixed' || zona() === 'commercial';
  el('terreo-linha').hidden = !comercio;
  opcoesSelect(
    el('terreo'),
    [
      ['residencial', t('Residencial')],
      ['comercial', t('Comercial')],
    ],
    p.terreo
  );

  const s = estado.sel;
  const c = celulaEm(p, s.lado, s.andar, s.vao);
  el('celula').textContent = t('^1, andar ^2, vão ^3', nomeLado(s.lado), s.andar, s.vao + 1);
  opcoesSelect(
    el('peca'),
    opcoes('fachada', zona(), s.andar).map((x) => [x.id === 'parede_lisa' ? '' : x.id, x.rotulo]),
    c?.peca ?? ''
  );
  const pecaAtual = pecaDe(c?.peca ?? 'parede_lisa');
  const mats = pecaAtual?.material ? materiaisDo(pecaAtual.material) : [];
  el('material').disabled = !mats.length;
  opcoesSelect(
    el('material'),
    mats.map((m) => [m.id, m.rotulo]),
    c?.material ?? '',
    t('(o do estilo)')
  );
  opcoesSelect(
    el('extra'),
    opcoes('extra', zona()).map((x) => [x.id, x.rotulo]),
    c?.extra ?? '',
    t('(nenhum)')
  );
  el('btn-desfazer').disabled = !estado.desfazer.length;
  el('btn-refazer').disabled = !estado.refazer.length;
  el('triangulos').textContent = t('^1 triângulos na casa', casa?.triangulos ?? 0);
  atualizarBiblioteca();
  desenharArvore();
}

/**
 * A hierarquia do prédio, no lugar da árvore de malhas do conversor: fachada › andar › vãos. Cada vão é um botão com
 * a peça dele; o clique escolhe a célula, como clicar na parede.
 */
function desenharArvore() {
  const raiz = el('projeto-arvore');
  const p = estado.projeto;
  if (!raiz || !p) return;
  const s = estado.sel;
  const abertos = new Set(
    [...raiz.querySelectorAll('details[open]')].map((d) => d.dataset.lado).concat(s.lado)
  );
  raiz.replaceChildren(
    ...LADOS.map((lado) => {
      const d = document.createElement('details');
      d.dataset.lado = lado;
      d.open = abertos.has(lado);
      const titulo = document.createElement('summary');
      const pecas = p.fachadas[lado].filter((c) => c.peca || c.extra).length;
      titulo.textContent = `${nomeLado(lado)} · ${t('^1 peças', pecas)}`;
      d.append(titulo);
      for (let andar = p.andares - 1; andar >= 0; andar--) {
        const linha = document.createElement('div');
        linha.className = 'arvore-andar';
        const nome = document.createElement('span');
        nome.textContent = nomeAndar(andar);
        linha.append(nome);
        for (let vao = 0; vao < vaosDo(p, lado); vao++) {
          const c = celulaEm(p, lado, andar, vao);
          const b = document.createElement('button');
          b.className = 'arvore-vao';
          const peca = pecaDe(c?.peca ?? 'parede_lisa');
          b.textContent = String(vao + 1);
          b.title = [peca?.rotulo, c?.extra && pecaDe(c.extra)?.rotulo].filter(Boolean).join(' + ');
          b.classList.toggle('com-peca', Boolean(c?.peca || c?.extra));
          b.classList.toggle('escolhida', lado === s.lado && andar === s.andar && vao === s.vao);
          b.addEventListener('click', () => escolher({ lado, andar, vao }));
          linha.append(b);
        }
        d.append(linha);
      }
      return d;
    })
  );
}

function linhaChecagem(c) {
  const marcaOk = c.ok ? '✔' : '✘';
  switch (c.code) {
    case 'fits_setback':
      if (c.inside === false) return `${marcaOk} ${t('Recuo: a casa sai do lote')}`;
      return `${marcaOk} ${t('Recuo: frente ^1 m (mínimo ^2), lados e fundos ^3 m (mínimo ^4)', fmt(c.front_m), fmt(c.required_front_m), fmt(c.min_distance_m), fmt(c.required_m))}`;
    case 'height':
      return `${marcaOk} ${t('Altura: ^1 m (gabarito ^2 m)', fmt(c.value_m), fmt(c.max_m))}`;
    case 'far':
      if (c.severity === 'fee') {
        return `⚠ ${t('Área: ^1 m² (até ^2 m² no lote): ^3 m² pagam outorga', fmt(c.gfa_m2), fmt(c.max_m2), fmt(c.outorga_m2))}`;
      }
      return `${marcaOk} ${t('Área: ^1 m² (até ^2 m² no lote)', fmt(c.gfa_m2), fmt(c.max_m2))}`;
    case 'triangles':
      return `${marcaOk} ${t('Triângulos: ^1 (até ^2)', c.value, c.max)}`;
    default:
      return `${marcaOk} ${c.code}`;
  }
}

const fmt = (n) =>
  typeof n === 'number' ? n.toLocaleString(locale, { maximumFractionDigits: 2 }) : '—';

function painelOrcamento() {
  const lista = el('checagens');
  lista.replaceChildren();
  const o = estado.orcamento;
  if (!estado.mundo.logado || !estado.lote?.mine) {
    el('preco').textContent = t('O orçamento é do world, só para o dono do lote.');
  } else if (!o) {
    el('preco').textContent = estado.orcando ? t('Orçando no world…') : t('Sem orçamento.');
  } else {
    for (const c of o.checks) {
      const li = document.createElement('li');
      li.textContent = linhaChecagem(c);
      li.className = c.ok ? 'ok' : c.severity === 'fee' ? 'taxa' : 'falha';
      lista.append(li);
    }
    const s = o.size;
    el('preco').textContent = [
      t(
        'Medidas: ^1 × ^2 m, ^3 m de altura, ^4 m²',
        fmt(s.width_m),
        fmt(s.depth_m),
        fmt(s.height_m),
        fmt(s.gfa_m2)
      ),
      t('Preço do projeto: ^1 THALER', thaler(total())),
      cobranca() >= 0
        ? estado.taxaCentavos
          ? t('A obra cobra: ^1 THALER (diferença para a casa atual + taxa)', thaler(cobranca()))
          : t('A obra cobra: ^1 THALER (o prédio novo inteiro)', thaler(cobranca()))
        : '',
      outorga()?.scity > 0
        ? t(
            'Outorga onerosa: ^1 SCITY (^2 m² a ^3 SCITY/m²)',
            fmt(outorga().scity),
            fmt(outorga().m2),
            fmt(outorga().scity_per_m2)
          )
        : '',
      outorga()?.credit_m2 > 0 ? t('Outorga já paga no lote: ^1 m²', fmt(outorga().credit_m2)) : '',
      t('Valores provisórios.'),
    ]
      .filter(Boolean)
      .join('\n');
  }
  const podeEditar = estado.mundo.logado && estado.lote?.mine;
  el('btn-salvar').disabled = !podeEditar;
  el('btn-construir').disabled = !podeEditar || !o?.valid || estado.orcando;
}

/** A confirmação diz o que vai acontecer; o botão Confirmar chama `acao` (construir ou gerar as unidades). */
let acaoConfirmada = null;
function abrirConfirmacao() {
  const o = outorga();
  confirmar(
    t('Construir este projeto?'),
    [
      t(
        'Cobra ^1 THALER da sua conta agora. A diferença não volta se você reformar para um projeto mais barato.',
        thaler(cobranca())
      ),
      o?.scity > 0
        ? t('Antes, cobra ^1 SCITY de outorga onerosa. A área paga fica no lote.', fmt(o.scity))
        : '',
    ]
      .filter(Boolean)
      .join(' '),
    t('Construir'),
    construir
  );
}
function confirmar(titulo, texto, botao, acao) {
  el('confirmar-titulo').textContent = titulo;
  el('confirmar-texto').textContent = texto;
  el('btn-confirmar').textContent = botao;
  acaoConfirmada = acao;
  el('confirmar').hidden = false;
}
function fecharConfirmacao() {
  el('confirmar').hidden = true;
}

async function listarMeusLotes() {
  const sel = el('meus-lotes');
  if (!estado.mundo.logado) return;
  try {
    const { lots } = await estado.mundo.meusLotes();
    opcoesSelect(
      sel,
      lots.map((l) => [String(l.id), t('Lote ^1 (^2)', l.id, l.zone)]),
      '',
      t('Meus lotes…')
    );
    sel.hidden = !lots.length;
  } catch {
    sel.hidden = true;
  }
}

// ------------------------------------------------------------------ entrada

const raio = new THREE.Raycaster();
function celulaSob(ev) {
  if (!casa) return null;
  const r = tela.getBoundingClientRect();
  raio.setFromCamera(
    new THREE.Vector2(
      ((ev.clientX - r.left) / r.width) * 2 - 1,
      -((ev.clientY - r.top) / r.height) * 2 + 1
    ),
    camera
  );
  // O raio no sistema local da casa (o grupo do jogo espelha o z: a matriz inversa leva isso junto).
  const inv = new THREE.Matrix4().copy(raizCasa.matrixWorld).invert();
  const o = raio.ray.origin.clone().applyMatrix4(inv);
  const d = raio.ray.origin.clone().add(raio.ray.direction).applyMatrix4(inv).sub(o).normalize();
  return acertar(estado.projeto, new THREE.Ray(o, d));
}

let apertou = null;
tela.addEventListener('pointerdown', (ev) => (apertou = { x: ev.clientX, y: ev.clientY }));
tela.addEventListener('pointermove', (ev) => {
  if (!ambiente.ativo()) return;
  const c = celulaSob(ev);
  const mesma = c && ['lado', 'andar', 'vao'].every((k) => c[k] === estado.sel[k]);
  marcar(marcaSob, mesma ? null : c);
  tela.style.cursor = c ? 'pointer' : '';
});
tela.addEventListener('pointerleave', () => marcar(marcaSob, null));
tela.addEventListener('pointerup', (ev) => {
  const parado = apertou && Math.hypot(ev.clientX - apertou.x, ev.clientY - apertou.y) < 5;
  apertou = null;
  if (!parado || !estado.projeto || !ambiente.ativo()) return;
  const c = celulaSob(ev);
  if (!c) return;
  if (ev.button === 0) escolher(c);
  else if (ev.button === 2) {
    if (ev.shiftKey) trocar(c, 'forma');
    else if (ev.ctrlKey) trocar(c, 'material');
    else if (ev.altKey) trocar(c, 'extra');
  }
});
tela.addEventListener('contextmenu', (ev) => ambiente.ativo() && ev.preventDefault());

window.addEventListener('keydown', (ev) => {
  if (
    ev.target instanceof HTMLInputElement ||
    ev.target instanceof HTMLSelectElement ||
    !estado.projeto ||
    !ambiente.ativo()
  )
    return;
  const ctrl = ev.ctrlKey || ev.metaKey;
  if (ctrl && ev.key.toLowerCase() === 'z')
    return (ev.preventDefault(), voltar(estado.desfazer, estado.refazer));
  if (ctrl && ev.key.toLowerCase() === 'y')
    return (ev.preventDefault(), voltar(estado.refazer, estado.desfazer));
  if (ev.key === 'Escape') return render ? fecharRender() : fecharConfirmacao();
  if (ev.key.toLowerCase() === 'l') return diaNoite(!estado.noite);
  // Shift + setas anda entre as células (← → no vão, virando a esquina; ↑ ↓ no andar); sem Shift, move a planta.
  if (ev.shiftKey && ev.key.startsWith('Arrow')) {
    ev.preventDefault();
    const p = estado.projeto;
    return escolher(
      andarCelula(estado.sel, ev.key, { andares: p.andares, vaosDo: (l) => vaosDo(p, l) })
    );
  }
  const r = (estado.projeto.rotacao * Math.PI) / 180;
  const u = [Math.cos(r), Math.sin(r)];
  const v = [-Math.sin(r), Math.cos(r)];
  const d = { ArrowLeft: [-u[0], -u[1]], ArrowRight: u, ArrowUp: [-v[0], -v[1]], ArrowDown: v }[
    ev.key
  ];
  if (d) {
    ev.preventDefault();
    return mudar((p) => {
      p.x += d[0] * PASSO;
      p.z += d[1] * PASSO;
    });
  }
  if (ev.key.toLowerCase() === 'q')
    return mudar((p) => (p.rotacao = (p.rotacao - GIRO + 360) % 360));
  if (ev.key.toLowerCase() === 'e') return mudar((p) => (p.rotacao = (p.rotacao + GIRO) % 360));
});

function ligar() {
  const num = (id, campo, inteiro = true) =>
    el(id).addEventListener('input', () => {
      const v = Number(el(id).value);
      if (Number.isFinite(v)) mudar((p) => (p[campo] = inteiro ? Math.round(v) : v));
    });
  num('largura', 'vaosLargura');
  num('profundidade', 'vaosProfundidade');
  num('andares', 'andares');
  for (const [id, campo] of [
    ['pos-x', 'x'],
    ['pos-z', 'z'],
    ['rotacao', 'rotacao'],
  ])
    el(id).addEventListener('change', () => {
      const v = Number(el(id).value);
      if (Number.isFinite(v)) mudar((p) => (p[campo] = v));
    });
  for (const campo of ['parede', 'moldura', 'telha', 'cobertura', 'terreo'])
    el(campo).addEventListener('change', () => mudar((p) => (p[campo] = el(campo).value)));
  for (const campo of ['peca', 'material', 'extra'])
    el(campo).addEventListener('change', () => porNaCelula(campo, el(campo).value));
  for (const o of ['forma', 'material', 'extra'])
    el(`btn-${o}`).addEventListener('click', () => trocar(estado.sel, o));
  el('btn-desfazer').addEventListener('click', () => voltar(estado.desfazer, estado.refazer));
  el('btn-refazer').addEventListener('click', () => voltar(estado.refazer, estado.desfazer));
  el('btn-noite').addEventListener('click', () => diaNoite(!estado.noite));
  el('btn-realistas').addEventListener('click', () => {
    realistas.ligado = !realistas.ligado;
    el('btn-realistas').classList.toggle('ativo', realistas.ligado);
    el('btn-realistas').setAttribute('aria-pressed', String(realistas.ligado));
    remontar(false);
  });
  el('btn-vigente').addEventListener(
    'click',
    () => estado.vigente && mudar((p) => Object.assign(p, copiarProjeto(estado.vigente)))
  );
  el('btn-salvar').addEventListener('click', salvar);
  el('btn-construir').addEventListener('click', abrirConfirmacao);
  el('btn-confirmar').addEventListener('click', () => acaoConfirmada?.());
  el('btn-unidades').addEventListener('click', () => {
    const p = pedidoUnidades();
    confirmar(
      t('Gerar as unidades?'),
      t(
        '^1 unidades por andar, a ^2 THALER/m². Depois disso, a reforma não muda mais a planta, os andares nem o térreo. Não cobra nada.',
        p.units_per_floor,
        fmt(p.price_cents_per_m2 / 100)
      ),
      t('Gerar unidades'),
      gerarUnidades
    );
  });
  el('btn-cancelar').addEventListener('click', fecharConfirmacao);
  el('btn-glb').addEventListener('click', exportarGlb);
  el('btn-galeria').addEventListener('click', abrirGaleria);
  el('btn-biblioteca').addEventListener('click', abrirBiblioteca);
  el('btn-render').addEventListener('click', abrirRender);
  el('btn-render-fechar').addEventListener('click', fecharRender);
  el('btn-render-png').addEventListener('click', baixarRender);
  el('btn-biblioteca-fechar').addEventListener('click', () => (el('biblioteca').hidden = true));
  el('btn-galeria-mais').addEventListener('click', maisGaleria);
  el('btn-galeria-fechar').addEventListener('click', () => (el('galeria').hidden = true));
  el('btn-json').addEventListener('click', exportarJson);
  el('arquivo').addEventListener(
    'change',
    (ev) => ev.target.files?.[0] && importarJson(ev.target.files[0])
  );
  el('form-lote').addEventListener('submit', (ev) => {
    ev.preventDefault();
    const id = Number(el('lote-id').value);
    if (Number.isInteger(id) && id >= 0) abrirLote(id);
  });
  el('meus-lotes').addEventListener(
    'change',
    () => el('meus-lotes').value && abrirLote(Number(el('meus-lotes').value))
  );
  for (const id of ['largura', 'profundidade']) el(id).max = String(MAX_VAOS);
  el('andares').max = String(MAX_ANDARES);
}

async function iniciar() {
  aplicarNoDom();
  ligar();
  diaNoite(false);
  painelLote();
  try {
    aplicarKit(await estado.mundo.kit());
  } catch (e) {
    avisar(t('O kit não veio do world: ^1', e.message), 8);
  }
  estado.projeto = lerProjeto(kit.prontos.t1) ?? novoProjeto();
  estado.vigente = copiarProjeto(estado.projeto);
  remontar(false);
  enquadrar();
  // Os modelos realistas chegam depois do kit: até lá, as peças são as desenhadas por código.
  carregarModelos().then(() => estado.projeto && remontar(false));
  listarMeusLotes();
  const lote = Number(new URLSearchParams(location.search).get('lote'));
  if (Number.isInteger(lote) && lote > 0) {
    el('lote-id').value = String(lote);
    abrirLote(lote);
  }
}

// O ambiente enquadra (F, duplo clique, botões da barra) e mede o prédio por aqui.
Object.assign(editorProjeto, {
  predio: () => raizCasa,
  enquadrar,
  enquadrarSelecao: () => {
    const c = estado.sel;
    const r = retangulo(estado.projeto, c.lado, c.andar, c.vao);
    const alvo = raizCasa.localToWorld(r.centro.clone());
    const fora = raizCasa.localToWorld(r.centro.clone().add(r.normal)).sub(alvo).normalize();
    orbita.target.copy(alvo);
    camera.position
      .copy(alvo)
      .addScaledVector(fora, 9)
      .add(new THREE.Vector3(0, 2, 0));
  },
  aCadaQuadro: rotularSelecao,
});

// Exposto só para os testes de ponta a ponta e para depurar no console.
window.sccProjeto = { estado, abrirLote, trocar, mudar, LADOS };

iniciar();
