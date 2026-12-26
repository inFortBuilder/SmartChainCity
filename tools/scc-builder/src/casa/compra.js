/**
 * O painel "Terreno e compra" do editor de casas: escolher o lote, ver as divisas, cercar e comprar a casa montada.
 *
 * O lote, as regras e o preço que vale vêm do world (ADR-0002): o editor mostra a conta dele, mas quem confere as
 * peças e cobra é o servidor. Ver as divisas de um lote não pede login; comprar pede o do jogo, que abre esta página.
 */
import { locale, t } from '../i18n/index.js';
import { criarMundo } from '../projeto/mundo.js';
import { escreverCasa, lerCasa } from './casa.js';
import {
  acomodar,
  cercar,
  codigoDoLote,
  conferir,
  deslocar,
  encaixarDivisa,
  ladoDaRua,
  lados,
  levarDivisas,
  lotePara,
  numeroDoLote,
  plantaDe,
  semDivisas,
  virarCasa,
} from './lote.js';
import { descartar, desenharErros, desenharLote } from './terreno3d.js';

const el = (id) => document.getElementById(id);
const numero = (v) => v.toLocaleString(locale, { maximumFractionDigits: 1 });
const thaler = (centavos) => t('^1 THALER', numero(centavos / 100));
const ZONAS = {
  residential: t('residencial'),
  mixed: t('uso misto'),
  commercial: t('comercial'),
  rural: t('área rural'),
};

/**
 * @param {{ raiz: object, casa: () => object, mudar: (acao: (casa: object) => void) => void,
 *   trocar: (casa: object, aviso: string) => void, enquadrar: () => void, avisar: (texto: string) => void,
 *   aoTrocarLote: (id: number|null) => void }} editor
 */
export function abrirCompra(editor) {
  let mundo = criarMundo();
  /** @type {null | { id: number, zona: string, area: number, meu: boolean, lados: object[], ls: object[],
   *   frente: number, regras: { frente: number, lado: number }, atual: object | null }} */
  let lote = null;
  let desenho = null;
  let erros = null;
  let ocupado = false;

  // ---------------------------------------------------------------- o lote na cena

  function desenhar() {
    descartar(desenho);
    desenho = null;
    if (!lote) return;
    lote.ls = lotePara(editor.casa().planta, lote.lados);
    desenho = desenharLote(lote.ls, lote.frente, lote.regras);
    editor.raiz.add(desenho);
  }

  /** Depois de cada mudança na casa: as peças que não cabem e o que falta para comprar. */
  function atualizar() {
    descartar(erros);
    erros = null;
    // Ctrl+Z pode trazer uma casa de antes do lote, ou com outra frente.
    if (lote) {
      const { planta } = editor.casa();
      if (planta?.lote !== lote.id) {
        lote = null;
        editor.aoTrocarLote(null);
      } else lote.frente = ladoDaRua(lote.lados, frenteDe(planta));
      desenhar();
    }
    painel();
    if (!lote) return;
    const c = conferir(editor.casa(), lote.ls, lote.regras);
    lote.erros = c;
    erros = desenharErros(c);
    editor.raiz.add(erros);
    painelErros();
  }

  const frenteDe = ({ rotacao }) => [
    Math.sin((rotacao * Math.PI) / 180),
    Math.cos((rotacao * Math.PI) / 180),
  ];

  /** A entrada do jogo vence em uma hora. Vencida, as divisas continuam abrindo, como para quem não entrou. */
  function vencida(e) {
    if (e.status !== 401 || !mundo.logado) return false;
    mundo = criarMundo({ token: '' });
    if (lote) lote.meu = false;
    editor.avisar(t('Sua entrada venceu. Abra o SCC Builder de novo pelo celular do jogo.'));
    return true;
  }

  /** Abre o lote. Com `manter`, a casa que está na tela vai para ele, mesmo que o lote já tenha outra. */
  async function abrir(id, { manter = false } = {}) {
    if (!Number.isInteger(id) || id < 0) return editor.avisar(t('Digite o número do lote.'));
    let r;
    try {
      r = await mundo.terreno(id);
    } catch (e) {
      if (vencida(e)) return abrir(id, { manter });
      return editor.avisar(t('O lote não abriu: ^1', e.message));
    }
    const ls = lados(r.lot.polygon);
    const guardada = editor.casa().planta?.lote === id;
    const comprada = !guardada && !manter && r.house ? lerCasa({ ...r.house.data }) : null;
    lote = {
      id,
      zona: r.lot.zone,
      area: r.lot.area_m2,
      meu: r.lot.mine,
      pode: r.can_build,
      motivo: r.reason,
      lados: ls,
      frente: ladoDaRua(ls, r.street),
      regras: { frente: r.rules.front_m, lado: r.rules.side_m },
      atual: r.house,
    };
    if (comprada) {
      comprada.planta = { ...r.house.data.planta, lote: id };
      editor.trocar(comprada, t('Esta é a casa que já está no lote. Mude e compre a reforma.'));
    } else if (!guardada) {
      editor.mudar((casa) => {
        // As cercas eram das divisas do outro lote: a casa que tinha cerca ganha a mesma nas divisas deste.
        const cerca = casa.pecas.find((o) => !semDivisas([o]).length)?.p;
        casa.pecas = semDivisas(casa.pecas);
        casa.planta = { lote: id, ...plantaDe(ls, lote.frente, lote.regras) };
        const daqui = lotePara(casa.planta, ls);
        sairam = acomodar(casa, daqui, lote.regras);
        if (cerca) cercar(casa, daqui, cerca, lote.frente);
      });
    } else atualizar();
    editor.aoTrocarLote(id);
    editor.enquadrar();
    const aviso = avisoDoJardim();
    if (aviso) editor.avisar(aviso);
  }

  function fechar() {
    lote = null;
    editor.mudar((casa) => {
      casa.planta = null;
      casa.pecas = semDivisas(casa.pecas);
    });
    editor.aoTrocarLote(null);
    editor.enquadrar();
  }

  /** A casa vira para o próximo lado do lote; as cercas ficam onde estão. */
  function outraFrente() {
    const frente = (lote.frente + 1) % lote.lados.length;
    editor.mudar((casa) => {
      const antes = casa.planta;
      casa.planta = { lote: lote.id, ...plantaDe(lote.lados, frente, lote.regras) };
      casa.pecas = levarDivisas(casa.pecas, antes, casa.planta);
      acomodar(casa, lotePara(casa.planta, lote.lados), lote.regras);
    });
    editor.enquadrar();
  }

  let sairam = 0;

  /** O aviso de quantas peças do jardim não couberam no lote, ou null. */
  function avisoDoJardim() {
    const n = sairam;
    sairam = 0;
    return n
      ? t('^1 peças do jardim não couberam neste lote e saíram. O resto do jardim foi ajeitado.', n)
      : null;
  }

  /** A casa pronta (ou vazia) entra no lote aberto, com as cercas que já estão nas divisas. */
  function adotar(casa) {
    if (!lote || casa.planta) return casa;
    const antes = editor.casa();
    casa.planta = { ...antes.planta };
    sairam = acomodar(casa, lote.ls, lote.regras);
    casa.pecas = [...casa.pecas, ...antes.pecas.filter((o) => !semDivisas([o]).length)];
    return casa;
  }

  const mover = (dx, dz) => editor.mudar((casa) => (casa.pecas = deslocar(casa, dx, dz)));

  // ---------------------------------------------------------------- painel

  function painel() {
    el('casa-lote-aberto').hidden = !lote;
    el('casa-lote-tirar').hidden = !lote;
    el('casa-meus-lotes').hidden = el('casa-meus-lotes').options.length < 2;
    el('casa-lote-entrar').hidden = mundo.logado;
    if (!lote) return;
    const l = lote.ls[lote.frente];
    el('casa-lote-info').textContent = t(
      'Lote ^1 · ^2 · ^3 m² · frente de ^4 m',
      codigoDoLote(lote.id),
      ZONAS[lote.zona] ?? lote.zona,
      numero(lote.area),
      numero(l.l)
    );
    el('casa-meus-lotes').value = String(lote.id);
    el('casa-comprar').textContent = lote.atual
      ? t('Enviar a reforma para a cidade')
      : t('Comprar e enviar para a cidade');
  }

  function painelErros() {
    const { fora, recuo } = lote.erros;
    const avisos = [];
    if (fora.length) avisos.push(t('Peças fora do lote: ^1 (contorno vermelho)', fora.length));
    if (recuo.length)
      avisos.push(
        t(
          'Peças da casa no recuo: ^1 (contorno laranja). O recuo é de ^2 m na frente e ^3 m nos outros lados.',
          recuo.length,
          numero(lote.regras.frente),
          numero(lote.regras.lado)
        )
      );
    if (!lote.meu)
      avisos.push(
        mundo.logado
          ? t('Este lote não é seu: compre o lote no jogo para construir nele.')
          : t('Para comprar a casa, abra o SCC Builder pelo celular do jogo, no lote que é seu.')
      );
    else if (!lote.pode)
      avisos.push(
        lote.motivo === 'lot_has_building'
          ? t('Este lote já tem um prédio.')
          : t('Este lote já tem uma casa do catálogo.')
      );
    el('casa-lote-avisos').replaceChildren(
      ...avisos.map((texto) => Object.assign(document.createElement('li'), { textContent: texto }))
    );
    el('casa-comprar').disabled =
      ocupado || !lote.meu || !lote.pode || fora.length > 0 || recuo.length > 0;
  }

  async function listarLotes() {
    if (!mundo.logado) return;
    try {
      const { lots } = await mundo.meusLotes();
      el('casa-meus-lotes').replaceChildren(
        new Option(t('Meus lotes…'), ''),
        ...lots.map(
          (l) => new Option(t('Lote ^1 (^2)', codigoDoLote(l.id), ZONAS[l.zone] ?? l.zone), l.id)
        )
      );
      painel();
    } catch (e) {
      // Sem a lista, o número do lote continua servindo.
      if (vencida(e)) painel();
    }
  }

  // ---------------------------------------------------------------- compra

  const MOTIVOS = {
    fits_lot: () => t('há peças fora do lote'),
    setback: () => t('a casa passa do recuo'),
    height: (c) =>
      t('a casa tem ^1 m e a zona aceita até ^2 m', numero(c.value_m), numero(c.max_m)),
    far: (c) =>
      t('a área construída é de ^1 m² e o lote aceita ^2 m²', numero(c.gfa_m2), numero(c.max_m2)),
    house: () => t('a casa precisa de piso e de uma porta para fora, no térreo'),
  };

  async function pedir(acao) {
    if (ocupado) return null;
    ocupado = true;
    el('casa-comprar').disabled = true;
    try {
      return await acao(lote.id, escreverCasa(editor.casa()));
    } catch (e) {
      if (vencida(e)) return null;
      editor.avisar(
        {
          insufficient_thaler: t('THALER insuficiente para esta casa.'),
          ledger_unavailable: t('O pagamento está fora do ar. Tente de novo em um minuto.'),
        }[e.codigo] ?? e.message
      );
      return null;
    } finally {
      ocupado = false;
      if (lote) painelErros();
    }
  }

  /** A caixa do meio da tela. Sem `sim`, ela só avisa. */
  let aoConfirmar = null;
  function perguntar({ titulo, texto, sim = null, acao = null, lotes = null }) {
    aoConfirmar = acao;
    el('casa-compra-titulo').textContent = titulo;
    el('casa-compra-texto').textContent = texto;
    el('casa-compra-lote').hidden = !lotes;
    if (lotes) el('casa-compra-lote').replaceChildren(...lotes);
    el('casa-compra-sim').hidden = !sim;
    el('casa-compra-sim').textContent = sim ?? '';
    el('casa-compra-nao').textContent = sim ? t('Cancelar') : t('Entendi');
    el('casa-compra').hidden = false;
    el(sim ? 'casa-compra-sim' : 'casa-compra-nao').focus();
  }

  const TITULO = t('Enviar a casa para a cidade');

  /** O botão do topo: diz o que falta, ou pergunta em qual lote do jogador a casa vai ficar. */
  async function enviar() {
    if (ocupado) return;
    const semEntrada = () =>
      perguntar({
        titulo: TITULO,
        texto: t(
          'Falta a entrada do jogo. No jogo, aperte C, abra o app Casa, aba Imóveis, e clique no botão do SCC Builder no cartão do seu lote. O editor abre com a sua conta, e este botão passa a funcionar.'
        ),
      });
    if (!mundo.logado) return semEntrada();
    let lots, imoveis;
    try {
      [{ lots }, { properties: imoveis }] = await Promise.all([
        mundo.meusLotes(),
        mundo.minhasCasas(),
      ]);
    } catch (e) {
      if (vencida(e)) return semEntrada();
      return editor.avisar(e.message);
    }
    const daCasa = lots.filter((l) => l.zone === 'residential' || l.zone === 'mixed');
    if (!daCasa.length)
      return perguntar({
        titulo: TITULO,
        texto: t(
          'Você ainda não tem um lote residencial ou de uso misto. Compre um no mapa do jogo e volte aqui.'
        ),
      });
    const tipo = new Map(imoveis.map((i) => [i.lot_id, i.type]));
    const opcoes = daCasa.map((l) => {
      const nele = tipo.get(l.id);
      const situacao = !nele
        ? t('vazio')
        : nele === 'modular'
          ? t('já tem a sua casa: reforma')
          : t('já tem uma casa do jogo');
      const o = new Option(`${codigoDoLote(l.id)} · ${numero(l.area_m2)} m² · ${situacao}`, l.id);
      o.disabled = Boolean(nele) && nele !== 'modular';
      return o;
    });
    // O lote que está aberto; sem ele, o primeiro vazio.
    const escolhida =
      opcoes.find((o) => lote && Number(o.value) === lote.id && !o.disabled) ??
      opcoes.find((o) => !tipo.has(Number(o.value))) ??
      opcoes.find((o) => !o.disabled);
    if (escolhida) escolhida.selected = true;
    perguntar({
      titulo: TITULO,
      texto: t('Em qual lote seu esta casa vai ficar? O preço aparece antes de cobrar.'),
      lotes: opcoes,
      sim: t('Continuar'),
      acao: () => enviarPara(Number(el('casa-compra-lote').value)),
    });
  }

  async function enviarPara(id) {
    if (lote?.id !== id) await abrir(id, { manter: true });
    if (lote?.id !== id) return;
    if (el('casa-comprar').disabled)
      return perguntar({
        titulo: t('A casa ainda não pode ir para o lote ^1', codigoDoLote(id)),
        texto: [...el('casa-lote-avisos').children].map((li) => li.textContent).join(' '),
      });
    await orcar();
  }

  async function orcar() {
    const q = await pedir((...a) => mundo.orcarCasa(...a));
    if (!q) return;
    if (!q.valid) {
      const faltam = q.checks.filter((c) => !c.ok).map((c) => MOTIVOS[c.code]?.(c) ?? c.code);
      return editor.avisar(t('Ainda não dá para construir: ^1.', faltam.join('; ')));
    }
    const titulo = q.reform
      ? t('Reformar a casa do lote ^1?', codigoDoLote(lote.id))
      : t('Comprar esta casa para o lote ^1?', codigoDoLote(lote.id));
    const texto = q.reform
      ? t(
          'A casa nova vale ^1. A reforma cobra ^2 agora: a diferença mais a taxa de ^3. Se a casa nova valer menos, a diferença não volta.',
          thaler(q.total_cents),
          thaler(q.charge_cents),
          thaler(q.fee_cents)
        )
      : t(
          'São ^1 peças e ^2 m². O valor sai do seu saldo agora: ^3. A casa fica pronta na hora, com os móveis e as cercas.',
          numero(q.pieces),
          numero(q.area_m2),
          thaler(q.charge_cents)
        );
    perguntar({
      titulo,
      texto,
      sim: q.reform ? t('Reformar e enviar') : t('Comprar e enviar'),
      acao: comprar,
    });
  }

  async function comprar() {
    const r = await pedir((...a) => mundo.comprarCasa(...a));
    if (!r) return;
    lote.atual = r.house;
    painel();
    painelErros();
    perguntar({
      titulo: t('Pronto! A casa está no lote ^1.', codigoDoLote(lote.id)),
      texto: t(
        'No jogo, abra o app Casa, aba Imóveis, e clique em "Ver no mapa" no cartão deste lote. A casa aparece em até 1 minuto. Na porta, aperte E para entrar.'
      ),
    });
  }

  // ---------------------------------------------------------------- ligações

  const aoClicar = {
    'casa-lote-abrir': () => {
      abrir(numeroDoLote(el('casa-lote-numero').value));
    },
    'casa-lote-tirar': fechar,
    'casa-lote-frente': outraFrente,
    'casa-lote-virar': () => editor.mudar((casa) => (casa.pecas = virarCasa(casa))),
    'casa-lote-cercar': () =>
      editor.mudar((casa) => cercar(casa, lote.ls, el('casa-lote-cerca').value, lote.frente)),
    'casa-lote-sem-cerca': () => editor.mudar((casa) => (casa.pecas = semDivisas(casa.pecas))),
    'casa-lote-esquerda': () => mover(-3, 0),
    'casa-lote-direita': () => mover(3, 0),
    'casa-lote-frente-3': () => mover(0, 3),
    'casa-lote-tras-3': () => mover(0, -3),
    'casa-comprar': orcar,
    'casa-enviar': enviar,
    'casa-compra-sim': () => {
      el('casa-compra').hidden = true;
      aoConfirmar?.();
    },
    'casa-compra-nao': () => (el('casa-compra').hidden = true),
  };
  for (const [id, fazer] of Object.entries(aoClicar)) el(id).addEventListener('click', fazer);
  el('casa-lote-numero').addEventListener('keydown', (ev) => {
    if (ev.key === 'Enter') aoClicar['casa-lote-abrir']();
  });
  el('casa-meus-lotes').addEventListener('change', (ev) => {
    if (ev.target.value) abrir(Number(ev.target.value));
  });
  painel();
  listarLotes();

  return {
    abrir,
    adotar,
    avisoDoJardim,
    atualizar,
    mover,
    aberto: () => Boolean(lote),
    /** A caixa do lote, para a câmera; o sítio da área rural não cabe na tela, e fica de fora. */
    contorno: () => (lote && lote.area < 3000 ? desenho : null),
    /** O encaixe da cerca na divisa perto de (x, z), ou null. */
    divisa: (x, z) => (lote ? encaixarDivisa(lote.ls, x, z) : null),
  };
}
