import { createHash } from 'node:crypto';

/**
 * A tela da Prefeitura para analisar as denúncias. É uma página só, sem arquivo de fora. O moderador cola o
 * INTERNAL_TOKEN, que fica na memória da aba e some ao recarregar. Todo texto de jogador entra por `textContent`.
 */
const SCRIPT = `
const $ = (id) => document.getElementById(id);
const REASONS = { offensive: 'Conteúdo ofensivo', trademark: 'Marca de terceiros', copied: 'Cópia de projeto', other: 'Outro' };
let token = '';
const el = (tag, text, cls) => { const e = document.createElement(tag); if (text != null) e.textContent = text; if (cls) e.className = cls; return e; };
const date = (s) => new Date(s).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
async function call(path, body) {
  const r = await fetch(path, { method: body ? 'POST' : 'GET', headers: { 'x-service-token': token, ...(body ? { 'content-type': 'application/json' } : {}) }, body: body && JSON.stringify(body) });
  const d = await r.json().catch(() => ({}));
  if (r.status === 403) throw new Error('Chave errada.');
  if (!r.ok) throw new Error(d.error?.message ?? 'Erro ' + r.status);
  return d;
}
function say(text, bad) { $('msg').textContent = text; $('msg').className = bad ? 'bad' : ''; if (text) $('msg').scrollIntoView({ block: 'nearest' }); }
function button(text, cls, run) {
  const b = el('button', text, cls);
  b.type = 'button';
  b.onclick = async () => { b.disabled = true; try { await run(); } catch (e) { say(e.message, true); } finally { b.disabled = false; } };
  return b;
}
function head(b) {
  const box = el('div');
  box.append(el('h3', 'Prédio ' + b.lot_code), el('p', b.floors + ' andares, ' + Math.round(b.height_m) + ' m de altura', 'soft'));
  return box;
}
function card(item, seen) {
  const c = el('section');
  c.append(head(item.building));
  const ul = el('ul');
  for (const r of item.reports) {
    const li = el('li');
    li.append(el('strong', REASONS[r.reason] ?? r.reason), document.createTextNode(' · ' + date(r.created_at)));
    if (r.details) li.append(el('div', r.details));
    ul.append(li);
  }
  const label = el('label', 'Observação (o dono do prédio lê se o modelo for escondido)');
  const note = el('textarea');
  note.maxLength = 500;
  label.append(note);
  const decide = async (action, done) => {
    await call('/internal/v1/buildings/' + item.building.id + '/moderation', { action, seen_until: seen, ...(note.value.trim() ? { note: note.value.trim() } : {}) });
    await load();
    say(done);
  };
  const row = el('div', null, 'row');
  row.append(button('Arquivar', '', () => decide('dismiss', 'Denúncias arquivadas. O prédio continua como está.')), button('Esconder o modelo', 'danger', () => decide('hide_model', 'Modelo escondido. A rua mostra um volume simples.')));
  const link = el('a', 'Baixar o modelo (GLB)');
  link.href = '/v1/world/buildings/' + item.building.id + '/model';
  link.download = item.building.lot_code + '.glb';
  if (item.building.has_model) row.append(link);
  c.append(ul, label, row, removal(item.building));
  return c;
}
function hiddenCard(b) {
  const c = el('section');
  c.append(head(b), el('p', 'Escondido em ' + date(b.model_hidden_at) + (b.model_hidden_note ? ': ' + b.model_hidden_note : '')));
  c.append(button('Mostrar o modelo de novo', '', async () => { await call('/internal/v1/buildings/' + b.id + '/moderation', { action: 'restore_model' }); await load(); say('O modelo voltou para a rua.'); }), removal(b));
  return c;
}
const thaler = (c) => (c / 100).toLocaleString('pt-BR', { minimumFractionDigits: 2 }) + ' THALER';
const plural = (n, one, many) => n + ' ' + (n === 1 ? one : many);
const KINDS = { outorga: 'Construtor, metade da outorga', unit: 'Dono da unidade ', lease: 'Inquilino da unidade ' };
// Remover: primeiro a simulação, depois a confirmação com o motivo.
function removal(b) {
  const box = el('div');
  const close = () => box.replaceChildren(row([button('Remover o prédio…', '', simulate)]));
  const row = (items) => { const r = el('div', null, 'row'); r.append(...items); return r; };
  async function simulate() {
    const q = await call('/internal/v1/buildings/' + b.id + '/removal');
    const panel = el('div', null, 'remove');
    panel.append(el('h4', 'Remover o prédio ' + b.lot_code + ' da cidade'), el('p', 'O lote fica livre' + (q.units ? ' e ' + plural(q.units, 'unidade deixa', 'unidades deixam') + ' de existir' : '') + '. Não dá para desfazer.'));
    if (q.refunds.length) {
      const ul = el('ul');
      for (const r of q.refunds) ul.append(el('li', KINDS[r.kind] + (r.unit ?? '') + ': ' + (r.amount_scity !== null ? r.amount_scity + ' SCITY' : thaler(r.amount_cents))));
      panel.append(el('p', 'Devoluções:'), ul);
      const f = q.funding;
      if (!f) panel.append(el('p', 'O ledger não respondeu. As devoluções ficam pendentes até ele voltar.', 'bad'));
      else if (f.from_builder_cents + f.from_treasury_cents > 0) {
        panel.append(el('p', 'Saem ' + thaler(f.from_builder_cents) + ' do construtor e ' + thaler(f.from_treasury_cents) + ' da Prefeitura.'));
        if (f.from_treasury_cents > f.treasury_cents) panel.append(el('p', 'A Prefeitura só tem ' + thaler(f.treasury_cents) + '. O que faltar fica pendente até ela ter saldo.', 'bad'));
      }
    } else panel.append(el('p', 'Não há nada a devolver.'));
    if (q.busy) panel.append(el('p', 'Há uma compra ou um aluguel sendo pago neste prédio. Espere um minuto e simule de novo.', 'bad'));
    const label = el('label', 'Motivo (o construtor e quem recebe leem)');
    const why = el('textarea');
    why.maxLength = 500;
    label.append(why);
    const go = button('Remover de vez', 'danger', async () => {
      const note = why.value.trim();
      if (note.length < 3) throw new Error('Escreva o motivo da remoção.');
      const d = await call('/internal/v1/buildings/' + b.id + '/removal', { note, quote_id: q.quote_id });
      await load();
      say('Prédio removido. ' + (d.refunds_pending ? plural(d.refunds_pending, 'devolução ficou pendente', 'devoluções ficaram pendentes') + '; o servidor tenta de novo.' : 'O que havia a devolver foi pago.'));
    });
    panel.append(label, row([go, button('Cancelar', '', async () => { close(); say(''); })]));
    box.replaceChildren(panel);
    say('');
  }
  close();
  return box;
}
function removedCard(r) {
  const c = el('section');
  c.append(head(r.building), el('p', 'Removido em ' + date(r.removed_at) + ': ' + r.note));
  if (r.refunds) c.append(el('p', r.refunds_pending ? (r.refunds - r.refunds_pending) + ' de ' + plural(r.refunds, 'devolução paga', 'devoluções pagas') + '; o resto espera saldo ou o ledger.' : plural(r.refunds, 'devolução paga', 'devoluções pagas') + '.', r.refunds_pending ? 'bad' : 'soft'));
  return c;
}
async function load() {
  const [d, gone] = await Promise.all([call('/internal/v1/reports'), call('/internal/v1/removals').catch(() => ({ removals: [] }))]);
  $('login').hidden = true;
  $('main').hidden = false;
  $('queue').replaceChildren(...(d.queue.length ? d.queue.map((i) => card(i, d.at)) : [el('p', 'Nenhuma denúncia para analisar.', 'soft')]));
  $('hidden').replaceChildren(...(d.hidden.length ? d.hidden.map(hiddenCard) : [el('p', 'Nenhum modelo escondido.', 'soft')]));
  $('removed').replaceChildren(...(gone.removals.length ? gone.removals.map(removedCard) : [el('p', 'Nenhum prédio removido.', 'soft')]));
  say('');
}
$('login').onsubmit = async (e) => { e.preventDefault(); token = $('token').value.trim(); $('token').value = ''; try { await load(); } catch (err) { say(err.message, true); } };
$('reload').onclick = () => load().catch((e) => say(e.message, true));
`;

const STYLE = `
body{font:16px/1.5 system-ui,sans-serif;max-width:760px;margin:0 auto;padding:24px 16px;color:#1c2330;background:#f5f6f8}
h1{font-size:24px;margin:0 0 4px}h2{font-size:18px;margin:32px 0 8px}h3{font-size:16px;margin:0}
section{background:#fff;border:1px solid #dde1e8;border-radius:8px;padding:16px;margin:0 0 12px}
.soft{color:#5b6474;margin:0}ul{padding-left:20px;overflow-wrap:anywhere}li{margin:0 0 8px}
label{display:block;font-size:14px}textarea,input{box-sizing:border-box;width:100%;font:inherit;padding:8px;border:1px solid #b9c0cc;border-radius:6px;margin-top:4px}
.row{display:flex;flex-wrap:wrap;gap:12px;align-items:center;margin-top:12px}
button{font:inherit;padding:8px 14px;border:1px solid #b9c0cc;border-radius:6px;background:#fff;color:inherit;cursor:pointer}
button.danger{background:#b3261e;border-color:#b3261e;color:#fff}button:disabled{opacity:.5}
#msg{min-height:24px;margin:12px 0}.bad{color:#b3261e}
.remove{border-top:1px solid #dde1e8;margin-top:16px;padding-top:12px}h4{font-size:15px;margin:0}.remove p{margin:8px 0}
`;

const hash = (s: string) => `'sha256-${createHash('sha256').update(s).digest('base64')}'`;

export const MODERATION_CSP = `default-src 'none'; script-src ${hash(SCRIPT)}; style-src ${hash(STYLE)}; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'`;

export const MODERATION_PAGE = `<!DOCTYPE html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Denúncias de prédios</title><style>${STYLE}</style></head>
<body><h1>Denúncias de prédios</h1><p class="soft">Prefeitura do Smart Chain City</p>
<p id="msg" role="status"></p>
<form id="login"><label>Chave interna do world (INTERNAL_TOKEN)<input id="token" type="password" autocomplete="off" required></label><div class="row"><button>Entrar</button></div></form>
<main id="main" hidden><button id="reload" type="button">Atualizar</button><h2>Para analisar</h2><div id="queue"></div><h2>Modelos escondidos</h2><div id="hidden"></div><h2>Prédios removidos</h2><div id="removed"></div></main>
<script>${SCRIPT}</script></body></html>
`;
