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
function say(text, bad) { $('msg').textContent = text; $('msg').className = bad ? 'bad' : ''; }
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
  c.append(ul, label, row);
  return c;
}
function hiddenCard(b) {
  const c = el('section');
  c.append(head(b), el('p', 'Escondido em ' + date(b.model_hidden_at) + (b.model_hidden_note ? ': ' + b.model_hidden_note : '')));
  c.append(button('Mostrar o modelo de novo', '', async () => { await call('/internal/v1/buildings/' + b.id + '/moderation', { action: 'restore_model' }); await load(); say('O modelo voltou para a rua.'); }));
  return c;
}
async function load() {
  const d = await call('/internal/v1/reports');
  $('login').hidden = true;
  $('main').hidden = false;
  $('queue').replaceChildren(...(d.queue.length ? d.queue.map((i) => card(i, d.at)) : [el('p', 'Nenhuma denúncia para analisar.', 'soft')]));
  $('hidden').replaceChildren(...(d.hidden.length ? d.hidden.map(hiddenCard) : [el('p', 'Nenhum modelo escondido.', 'soft')]));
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
#msg{min-height:24px;margin:12px 0}#msg.bad{color:#b3261e}
`;

const hash = (s: string) => `'sha256-${createHash('sha256').update(s).digest('base64')}'`;

export const MODERATION_CSP = `default-src 'none'; script-src ${hash(SCRIPT)}; style-src ${hash(STYLE)}; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'`;

export const MODERATION_PAGE = `<!DOCTYPE html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Denúncias de prédios</title><style>${STYLE}</style></head>
<body><h1>Denúncias de prédios</h1><p class="soft">Prefeitura do Smart Chain City</p>
<p id="msg" role="status"></p>
<form id="login"><label>Chave interna do world (INTERNAL_TOKEN)<input id="token" type="password" autocomplete="off" required></label><div class="row"><button>Entrar</button></div></form>
<main id="main" hidden><button id="reload" type="button">Atualizar</button><h2>Para analisar</h2><div id="queue"></div><h2>Modelos escondidos</h2><div id="hidden"></div></main>
<script>${SCRIPT}</script></body></html>
`;
