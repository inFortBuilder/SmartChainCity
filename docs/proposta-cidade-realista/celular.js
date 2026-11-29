// Celular do personagem no street view (mundo aberto, docs/desenvolvimento/mundo-aberto-terceira-pessoa.md).
//
// Os painéis do mapa ficam escondidos no street view. O celular traz o essencial deles para a rua, sem sair
// dela: abre no botão "Celular" da barra ou na tecla C, e fecha no Esc ou na barra de início.
// - Carteira: THALER e SCITY (do economy, como no painel).
// - Status: os atributos do avatar (0 a 10), a profissão, a moradia (regular ou não), o que ele pode fazer agora e
//   o tempo (clima.js).
// - Carro: chama o próprio carro (carro-jogo.js).
// - Cidade: volta para o mapa visto de cima (sai do street view).
// - Conversas (no dock): app de mensagens no estilo dos mensageiros de celular. A lista de conversas (o grupo do
//   bairro e os avisos da Prefeitura) com a última mensagem, a hora e as não lidas; na conversa, balões (os seus
//   à direita, em verde; os dos outros à esquerda, em branco, com o nome), a hora em cada um e o campo com o botão
//   redondo de enviar. As mensagens são as do chat do bairro (multiplayer.js).
// - Mapas (no dock): o GPS no estilo dos apps de mapa. Sem destino, "Para onde?" com os lugares do jogo; com
//   destino, o mapa claro que gira com quem anda (ou com o carro), a rota em azul, a seta, a próxima manobra numa
//   faixa verde no alto ("Em 80 m, vire à direita") e, embaixo, o tempo, a distância e a hora de chegada. A rota é
//   a do minimapa (minimapa.js). Quando o próprio carro começa a andar, o celular abre sozinho no Mapas; fechado
//   durante a viagem, fica fechado até a próxima.
// - EWgo (na grade): carro por aplicativo (ewgo.js). "Para onde?" com os lugares; escolhido o destino, o orçamento
//   (distância pelas ruas e tarifa do game-core) e "Chamar EWgo"; depois, o motorista a caminho (com Cancelar,
//   sem cobrança), a corrida paga no embarque e a viagem até o destino. Ao lado, o Coletivo: o ponto de ônibus mais
//   perto, a passagem e "Ir até o ponto" (liga o GPS até ele).
// Fora a corrida do EWgo (cobrada pelo game-core no embarque), o celular só mostra e atalha.
//
// Visual de smartphone grande e moderno (proporção de 19,5:9, moldura de metal): ilha preta no alto, barra de
// status (hora, sinal, Wi-Fi, bateria), papel de parede em gradiente, widget com data, hora e tempo, ícones
// quadrados de cantos arredondados com gradiente e símbolo branco (desenhados aqui, em SVG, sem marca de
// ninguém), dock de vidro fosco e a barra de início embaixo (num app, volta ao início; no início, fecha).
// Nas telas dos apps: fundo preto, "‹ Início" em azul, título grande e listas agrupadas em cartões.
//
// PREMISSAS: manobra quando a rota vira mais de 30°; chegada estimada a pé a 1,5 m/s e de carro pela velocidade
// (mínimo de 8 m/s); o mapa redesenha 10 vezes por segundo, só com o Mapas aberto.

const SCITY_DECIMALS = 18n;

const thaler = (cents) => (Number(cents ?? 0) / 100).toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
/** SCITY tem 18 casas: mostra com 2. */
export function scityText(wei) {
  try {
    const v = BigInt(wei ?? 0);
    const whole = v / 10n ** SCITY_DECIMALS;
    const frac = Number((v % 10n ** SCITY_DECIMALS) / 10n ** (SCITY_DECIMALS - 2n));
    return `${whole.toLocaleString('pt-BR')},${String(frac).padStart(2, '0')}`;
  } catch {
    return '0,00';
  }
}

export const NAV = { turnDeg: 30, walk: 1.5, minCar: 8, fps: 10 };

const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));
const headingOf = (a, b) => Math.atan2(b.x - a.x, b.z - a.z);

/**
 * A próxima manobra da rota a partir de `pos` (rumo como o do street view: 0 = +z): a distância até a primeira
 * curva de mais de 30° e o lado, ou a chegada. `points` começa no próximo ponto da rota.
 */
export function nextTurn(pos, points, o = NAV) {
  if (!points?.length) return null;
  const pts = [pos, ...points];
  let run = 0;
  for (let i = 1; i < pts.length - 1; i++) {
    run += Math.hypot(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z);
    const d = wrap(headingOf(pts[i], pts[i + 1]) - headingOf(pts[i - 1], pts[i]));
    if (Math.abs(d) > (o.turnDeg * Math.PI) / 180) return { kind: d < 0 ? 'direita' : 'esquerda', dist: run };
  }
  const total = run + Math.hypot(pts.at(-1).x - pts.at(-2).x, pts.at(-1).z - pts.at(-2).z);
  return { kind: 'chegada', dist: total };
}

/** Distância em texto curto: "80 m", "1,2 km". */
export const distText = (m) => (m < 950 ? `${Math.max(10, Math.round(m / 10) * 10)} m` : `${(m / 1000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} km`);

const ATTRS = [
  ['food', 'Alimentação'],
  ['energy', 'Energia'],
  ['health', 'Saúde'],
  ['hygiene', 'Higiene'],
  ['happiness', 'Felicidade'],
];

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

/** Os símbolos dos ícones (SVG 24×24, branco). */
const GLYPH = {
  carteira: '<rect x="3" y="7" width="18" height="12" rx="3"/><path d="M3 11h18"/><circle cx="16.5" cy="15" r="1.3" fill="#fff" stroke="none"/><path d="M6 7l9-3 1.4 3"/>',
  status: '<path d="M12 20s-7-4.4-7-10a4 4 0 0 1 7-2.6A4 4 0 0 1 19 10c0 5.6-7 10-7 10z" fill="#fff" stroke="none"/>',
  carro: '<path d="M5 13l1.6-5h10.8L19 13"/><rect x="3" y="13" width="18" height="4.5" rx="1.5" fill="#fff" stroke="none"/><circle cx="7" cy="19" r="1.6" fill="#fff" stroke="none"/><circle cx="17" cy="19" r="1.6" fill="#fff" stroke="none"/>',
  conversas: '<path d="M12 3.5a8.5 8.5 0 0 0-7.4 12.7L3.5 20.5l4.4-1.1A8.5 8.5 0 1 0 12 3.5z" fill="#fff" stroke="none"/><path d="M9 9.2c.3 2.2 2.6 4.6 5 5.2l1.2-1.3" stroke="#16a34a" stroke-width="1.6"/>',
  mapas: '<path d="M12 21s-6.5-6.1-6.5-11a6.5 6.5 0 0 1 13 0c0 4.9-6.5 11-6.5 11z" fill="#fff" stroke="none"/><circle cx="12" cy="10" r="2.4" fill="#2563eb" stroke="none"/>',
  ewgo: '<path d="M5 14l1.8-5.2A2 2 0 0 1 8.7 7.5h6.6a2 2 0 0 1 1.9 1.3L19 14"/><rect x="3.5" y="13.5" width="17" height="4.5" rx="1.6" fill="#fff" stroke="none"/><circle cx="7.5" cy="19.2" r="1.5" fill="#fff" stroke="none"/><circle cx="16.5" cy="19.2" r="1.5" fill="#fff" stroke="none"/><path d="M9.5 4.5h5"/>',
  cidade: '<path d="M3 20h18"/><rect x="5" y="9" width="5" height="11"/><rect x="12" y="4" width="6" height="16"/><path d="M14 8h2M14 11h2M14 14h2M7 12h1M7 15h1"/>',
};
/** Rótulo e as duas cores do gradiente de cada app. */
const APPS = {
  carteira: ['Carteira', '#5ee07a', '#1f9d45'],
  status: ['Status', '#ff7a96', '#e11d48'],
  carro: ['Carro', '#ffb340', '#f06a00'],
  cidade: ['Cidade', '#7dd3fc', '#0e9f8f'],
  ewgo: ['EWgo', '#4b5563', '#0b0f19'],
  conversas: ['Conversas', '#4ade80', '#15803d'],
  mapas: ['Mapas', '#93c5fd', '#1d4ed8'],
};
const icon = (id, badge = 0) => {
  const [label, a, b] = APPS[id];
  return `<button class="cel-app" type="button" data-app="${id}" aria-label="${label}${badge ? `, ${badge} não lidas` : ''}"><span class="cel-ico" style="background:linear-gradient(160deg,${a},${b})"><svg viewBox="0 0 24 24" fill="none" stroke="#fff" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${GLYPH[id]}</svg>${badge ? `<em class="cel-badge" data-badge>${badge > 99 ? '99+' : badge}</em>` : ''}</span><span class="cel-rot">${label}</span></button>`;
};
/** Sinal, Wi-Fi e bateria, na barra de status. */
const STATUS_ICONS =
  '<svg viewBox="0 0 18 12" width="17" height="11" fill="currentColor"><rect x="0" y="8" width="3" height="4" rx="1"/><rect x="5" y="5.5" width="3" height="6.5" rx="1"/><rect x="10" y="3" width="3" height="9" rx="1"/><rect x="15" y="0" width="3" height="12" rx="1"/></svg>' +
  '<svg viewBox="0 0 16 12" width="15" height="11" fill="currentColor"><path d="M8 11.5 5.6 9a3.4 3.4 0 0 1 4.8 0z"/><path d="M3.4 6.8a6.5 6.5 0 0 1 9.2 0l-1.4 1.4a4.5 4.5 0 0 0-6.4 0z"/><path d="M1.2 4.6a9.6 9.6 0 0 1 13.6 0l-1.4 1.4a7.6 7.6 0 0 0-10.8 0z"/></svg>' +
  '<svg viewBox="0 0 27 13" width="25" height="12"><rect x=".5" y=".5" width="23" height="12" rx="3.5" fill="none" stroke="currentColor" stroke-opacity=".45"/><rect x="2" y="2" width="17" height="9" rx="2" fill="currentColor"/><rect x="24.5" y="4.5" width="1.6" height="4" rx=".8" fill="currentColor" fill-opacity=".45"/></svg>';

const ARROW = {
  direita: '<svg viewBox="0 0 24 24" width="34" height="34" fill="none" stroke="#fff" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M7 21v-8a4 4 0 0 1 4-4h8"/><path d="M15 5l4 4-4 4"/></svg>',
  esquerda: '<svg viewBox="0 0 24 24" width="34" height="34" fill="none" stroke="#fff" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M17 21v-8a4 4 0 0 0-4-4H5"/><path d="M9 5 5 9l4 4"/></svg>',
  chegada: '<svg viewBox="0 0 24 24" width="34" height="34" fill="#fff"><path d="M12 22s-7-6.6-7-12a7 7 0 0 1 14 0c0 5.4-7 12-7 12z"/><circle cx="12" cy="10" r="2.6" fill="#0f7b45"/></svg>',
  reto: '<svg viewBox="0 0 24 24" width="34" height="34" fill="none" stroke="#fff" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M12 21V4"/><path d="M7 9l5-5 5 5"/></svg>',
};

const CSS = `
  .cel { position: fixed; left: 16px; bottom: 16px; z-index: 9; width: 300px; height: 650px; max-height: calc(100vh - 32px);
    border-radius: 54px; padding: 11px; box-sizing: border-box; background: linear-gradient(145deg, #5a5f67, #1d2024 40%, #44484f);
    box-shadow: 0 0 0 1.5px #767b83, 0 18px 40px rgba(0,0,0,.55), inset 0 0 0 2px #0b0c0e; color: #fff;
    font: 14px -apple-system, BlinkMacSystemFont, "Segoe UI", system-ui, sans-serif; }
  .cel[hidden] { display: none; }
  .cel-scr { position: relative; height: 100%; border-radius: 44px; overflow: hidden; display: flex; flex-direction: column;
    background: radial-gradient(120% 70% at 15% 0%, #ff8a5c 0%, transparent 55%), radial-gradient(110% 70% at 100% 40%, #7c4dff 0%, transparent 60%),
      radial-gradient(120% 80% at 0% 100%, #00a6ff 0%, transparent 60%), #1b1440; }
  .cel-scr.app { background: #000; }
  .cel-scr.claro { background: #fff; color: #111; }
  .cel-scr.claro .cel-barra-inicio i { background: #111; }
  .cel-top { position: relative; height: 48px; flex: none; display: flex; justify-content: space-between; align-items: center;
    padding: 4px 24px 0 32px; font: 600 15px -apple-system, system-ui, sans-serif; color: #fff; }
  .cel-scr.claro .cel-top { color: #111; }
  .cel-scr.verde .cel-top { color: #fff; background: #0f5e55; }
  .cel-ilha { position: absolute; left: 50%; top: 11px; transform: translateX(-50%); width: 94px; height: 27px; border-radius: 20px; background: #000; }
  .cel-sinais { display: flex; gap: 5px; align-items: center; }
  .cel-tela { flex: 1; overflow: auto; padding: 0 16px 6px; scrollbar-width: none; display: flex; flex-direction: column; }
  .cel-tela::-webkit-scrollbar { display: none; }
  .cel-tela.cheia { padding: 0; }
  .cel-home { display: flex; flex-direction: column; min-height: 100%; }
  .cel-widget { margin: 6px 2px 20px; padding: 12px 14px; border-radius: 22px; background: rgba(255,255,255,.17);
    backdrop-filter: blur(18px); -webkit-backdrop-filter: blur(18px); display: flex; justify-content: space-between; align-items: flex-end; }
  .cel-widget b { display: block; font-size: 36px; font-weight: 300; letter-spacing: -.5px; line-height: 1.05; }
  .cel-widget small { opacity: .9; font-size: 12px; }
  .cel-grade { display: grid; grid-template-columns: repeat(4, 1fr); gap: 16px 4px; }
  .cel-app { border: 0; background: none; color: #fff; cursor: pointer; padding: 0; display: flex; flex-direction: column; align-items: center; gap: 5px; }
  .cel-ico { position: relative; width: 56px; height: 56px; border-radius: 14px; display: grid; place-items: center;
    box-shadow: 0 2px 6px rgba(0,0,0,.25), inset 0 1px 0 rgba(255,255,255,.35); }
  .cel-ico svg { width: 32px; height: 32px; }
  .cel-badge { position: absolute; top: -5px; right: -6px; min-width: 20px; height: 20px; padding: 0 5px; box-sizing: border-box; border-radius: 10px;
    background: #ff3b30; color: #fff; font: 700 12px/20px system-ui, sans-serif; font-style: normal; text-align: center; border: 1.5px solid rgba(0,0,0,.2); }
  .cel-app:active .cel-ico { filter: brightness(.8); }
  .cel-rot { font-size: 11px; text-shadow: 0 1px 2px rgba(0,0,0,.5); }
  .cel-dica { text-align: center; font-size: 11px; opacity: .75; margin: 16px 0 12px; }
  .cel-dock { margin-top: auto; padding: 12px 10px; border-radius: 30px; background: rgba(255,255,255,.2);
    backdrop-filter: blur(20px); -webkit-backdrop-filter: blur(20px); display: flex; justify-content: space-evenly; }
  .cel-dock .cel-rot { display: none; }
  .cel-barra-inicio { flex: none; height: 22px; display: grid; place-items: center; cursor: pointer; border: 0; background: none; padding: 0; }
  .cel-barra-inicio i { display: block; width: 128px; height: 5px; border-radius: 3px; background: #fff; }
  .cel-nav { display: flex; align-items: center; height: 30px; flex: none; }
  .cel-nav button { border: 0; background: none; color: #0a84ff; font: 17px -apple-system, system-ui, sans-serif; cursor: pointer; padding: 0; }
  .cel h4 { margin: 2px 0 12px; font-size: 28px; font-weight: 700; letter-spacing: -.3px; }
  .cel .grupo { background: #1c1c1e; border-radius: 12px; padding: 2px 14px; margin-bottom: 14px; }
  .cel .linha-v { display: flex; justify-content: space-between; gap: 10px; padding: 11px 0; border-bottom: .5px solid #38383a; }
  .cel .grupo > .linha-v:last-child { border-bottom: 0; }
  .cel .linha-v > :last-child { text-align: right; color: #ebebf5a0; }
  .cel .linha-v b { color: #fff; }
  .cel .barra { height: 6px; border-radius: 3px; background: #38383a; overflow: hidden; margin: 0 0 10px; }
  .cel .barra i { display: block; height: 100%; background: #30d158; }
  .cel .barra i.baixo { background: #ff453a; }
  .cel .barra i.medio { background: #ff9f0a; }
  .cel .lista { background: #1c1c1e; border-radius: 12px; overflow: hidden; margin-bottom: 14px; }
  .cel .lista button { display: flex; justify-content: space-between; align-items: center; width: 100%; text-align: left; border: 0;
    border-bottom: .5px solid #38383a; padding: 13px 14px; background: none; color: #fff; cursor: pointer; font: 16px -apple-system, system-ui, sans-serif; }
  .cel .lista button::after { content: '›'; color: #ebebf54d; font-size: 22px; line-height: 16px; }
  .cel .lista button:last-child { border-bottom: 0; }
  .cel .muted { color: #ebebf5a0; font-size: 13px; }

  /* Conversas: lista e conversa no estilo dos mensageiros */
  .cv-cab { flex: none; display: flex; align-items: center; gap: 10px; padding: 6px 12px 10px; background: #0f5e55; color: #fff; }
  .cv-cab h5 { margin: 0; font-size: 22px; font-weight: 700; }
  .cv-cab button { border: 0; background: none; color: #fff; font: 600 26px/1 system-ui; cursor: pointer; padding: 0 2px; }
  .cv-cab .cv-quem { display: flex; flex-direction: column; line-height: 1.15; }
  .cv-cab .cv-quem small { opacity: .8; font-size: 11px; }
  .cv-lista { flex: 1; overflow: auto; background: #fff; }
  .cv-item { display: flex; gap: 12px; align-items: center; width: 100%; border: 0; background: #fff; text-align: left; padding: 10px 14px; cursor: pointer; color: #111; }
  .cv-item + .cv-item { border-top: .5px solid #e5e7eb; }
  .cv-foto { flex: none; width: 46px; height: 46px; border-radius: 50%; display: grid; place-items: center; font-size: 22px; background: #dfe5e7; }
  .cv-meio { flex: 1; min-width: 0; }
  .cv-meio b { display: block; font-size: 15px; }
  .cv-meio span { display: block; color: #667781; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .cv-lado { flex: none; display: flex; flex-direction: column; align-items: flex-end; gap: 4px; font-size: 11px; color: #667781; }
  .cv-lado.novo { color: #16a34a; }
  .cv-lado em { font-style: normal; background: #22c55e; color: #fff; border-radius: 10px; min-width: 20px; height: 20px; font: 700 11px/20px system-ui; text-align: center; padding: 0 5px; box-sizing: border-box; }
  .cv-fundo { flex: 1; overflow: auto; padding: 10px 10px 6px; background: #efeae2; display: flex; flex-direction: column; gap: 4px;
    background-image: radial-gradient(rgba(0,0,0,.045) 1px, transparent 1px); background-size: 14px 14px; }
  .cv-msg { max-width: 82%; padding: 6px 8px 4px; border-radius: 9px; font-size: 14px; line-height: 1.3; color: #111; box-shadow: 0 1px .5px rgba(0,0,0,.13); word-wrap: break-word; }
  .cv-msg.deles { align-self: flex-start; background: #fff; border-top-left-radius: 2px; }
  .cv-msg.meu { align-self: flex-end; background: #d9fdd3; border-top-right-radius: 2px; }
  .cv-msg.cv-evento { align-self: center; background: #fff8c5; color: #54480c; font-size: 12px; text-align: center; max-width: 90%; }
  .cv-msg.sistema { align-self: center; background: #e1f2fb; color: #2a5f7a; font-size: 11.5px; box-shadow: none; }
  .cv-msg b { display: block; font-size: 12.5px; color: #0f766e; margin-bottom: 1px; }
  .cv-msg small { display: block; text-align: right; font-size: 10.5px; color: #667781; margin-top: 1px; }
  .cv-msg.meu small::after { content: ' ✓✓'; color: #53bdeb; }
  .cv-envio { flex: none; display: flex; gap: 6px; align-items: center; padding: 6px 8px 4px; background: #efeae2; }
  .cv-envio input { flex: 1; min-width: 0; border: 0; border-radius: 22px; padding: 10px 14px; font: 15px system-ui; background: #fff; color: #111; outline: none; }
  .cv-envio button { flex: none; width: 42px; height: 42px; border: 0; border-radius: 50%; background: #16a34a; color: #fff; cursor: pointer; display: grid; place-items: center; }
  .cv-envio button:disabled { background: #94a3b8; }
  .cv-aviso { flex: none; background: #fff; color: #667781; font-size: 12px; text-align: center; padding: 6px; }

  /* Mapas: GPS no estilo dos apps de mapa */
  .mp-cab { flex: none; display: flex; align-items: center; gap: 6px; padding: 0 12px 4px; }
  .mp-cab button { border: 0; background: none; color: #1a73e8; font: 600 17px system-ui; cursor: pointer; padding: 4px 2px; }
  .mp-cab b { font-size: 20px; color: #111; }
  .mp-mini { flex: none; display: flex; flex-direction: column; align-items: center; gap: 4px; margin: 0 12px 8px; }
  .mp-mini canvas { width: 176px; height: 176px; border-radius: 50%; box-shadow: 0 3px 10px rgba(0,0,0,.25); border: 3px solid #fff; }
  .mp-mini small { color: #5f6368; font-size: 12px; }
  .cv-agenda { flex: none; background: #fff8c5; color: #54480c; font-size: 12.5px; padding: 8px 14px; border-bottom: .5px solid #e5e7eb; }
  .mp-busca { flex: none; margin: 4px 12px 10px; display: flex; align-items: center; gap: 8px; background: #f1f3f4; border-radius: 24px; padding: 10px 14px; color: #5f6368; }
  .mp-busca input { flex: 1; border: 0; background: none; font: 15px system-ui; color: #111; outline: none; min-width: 0; }
  .mp-lugares { flex: 1; overflow: auto; scrollbar-width: none; }
  .mp-lugares::-webkit-scrollbar { display: none; }
  .mp-lugar { display: flex; gap: 12px; align-items: center; width: 100%; border: 0; background: none; text-align: left; padding: 11px 16px; cursor: pointer; color: #111; font: 15px system-ui; }
  .mp-lugar + .mp-lugar { border-top: .5px solid #e5e7eb; }
  .mp-lugar i { flex: none; width: 34px; height: 34px; border-radius: 50%; background: #e8f0fe; display: grid; place-items: center; font-style: normal; }
  .mp-lugar small { display: block; color: #5f6368; font-size: 12px; }
  .mp-nav { position: relative; flex: 1; overflow: hidden; background: #ece9e2; }
  .mp-nav canvas { position: absolute; inset: 0; width: 100%; height: 100%; }
  .mp-faixa { position: absolute; left: 8px; right: 8px; top: 4px; display: flex; align-items: center; gap: 10px; background: #0f7b45; color: #fff;
    border-radius: 14px; padding: 10px 12px; box-shadow: 0 2px 8px rgba(0,0,0,.25); }
  .mp-faixa b { display: block; font-size: 22px; line-height: 1.05; }
  .mp-faixa span { font-size: 13px; opacity: .95; }
  .mp-vel { position: absolute; left: 10px; bottom: 96px; width: 52px; height: 52px; border-radius: 50%; background: #fff; color: #111;
    display: grid; place-items: center; text-align: center; box-shadow: 0 2px 6px rgba(0,0,0,.3); font: 700 17px/1 system-ui; }
  .mp-vel small { display: block; font: 600 9px system-ui; color: #5f6368; }
  .mp-vel[hidden] { display: none; }
  /* EWgo: carro por aplicativo */
  .ew-cab { flex: none; background: #000; color: #fff; padding: 4px 16px 14px; }
  .ew-cab h5 { margin: 0; font-size: 26px; font-weight: 800; letter-spacing: -.5px; }
  .ew-cab small { opacity: .75; }
  .ew-corpo { flex: 1; overflow: auto; background: #fff; color: #111; padding: 10px 12px; display: flex; flex-direction: column; gap: 10px; }
  .ew-card { border-radius: 14px; background: #f3f4f6; padding: 12px; }
  .ew-card h6 { margin: 0 0 4px; font-size: 15px; }
  .ew-card p { margin: 2px 0; font-size: 13px; color: #4b5563; }
  .ew-preco { font-size: 24px; font-weight: 800; color: #111; }
  .ew-btn { width: 100%; border: 0; border-radius: 12px; padding: 12px; font: 700 15px system-ui; cursor: pointer; background: #000; color: #fff; margin-top: 8px; }
  .ew-btn.claro { background: #e5e7eb; color: #111; }
  .ew-btn:disabled { opacity: .5; }
  .ew-dest { display: flex; align-items: center; gap: 10px; width: 100%; border: 0; background: none; text-align: left; padding: 10px 4px; cursor: pointer; color: #111; font: 15px system-ui; border-bottom: .5px solid #e5e7eb; }
  .ew-dest i { flex: none; width: 32px; height: 32px; border-radius: 50%; background: #e5e7eb; display: grid; place-items: center; font-style: normal; }
  .ew-dest small { display: block; color: #6b7280; font-size: 12px; }
  .ew-carro { display: flex; align-items: center; gap: 12px; }
  .ew-carro span { font-size: 34px; }
  .ew-msg { font-size: 13px; color: #b91c1c; }
  .mp-sem { margin: 0 16px 10px; padding: 10px 12px; border-radius: 12px; background: #fce8e6; color: #a50e0e; font-size: 13px; }
  .mp-rodape { position: absolute; left: 0; right: 0; bottom: 0; background: #fff; color: #111; border-radius: 16px 16px 0 0; padding: 10px 16px 8px;
    box-shadow: 0 -2px 10px rgba(0,0,0,.18); display: flex; align-items: center; justify-content: space-between; gap: 8px; }
  .mp-rodape b { display: block; color: #188038; font-size: 22px; }
  .mp-rodape span { color: #5f6368; font-size: 13px; }
  .mp-rodape button { border: 0; border-radius: 20px; background: #d93025; color: #fff; font: 600 14px system-ui; padding: 9px 14px; cursor: pointer; }
  @media (max-width: 640px) { .cel { left: 50%; transform: translateX(-50%); width: min(300px, calc(100vw - 32px)); height: min(650px, calc(100vh - 32px)); } }
`;

export function createPhone({ streetView, servidor, minimap = null, places = () => [], playerCar = null, weather = () => null, chat = null, rides = null, opt = NAV }) {
  const style = document.createElement('style');
  style.textContent = CSS;
  document.head.append(style);
  const box = document.createElement('div');
  box.className = 'cel';
  box.hidden = true;
  box.setAttribute('role', 'dialog');
  box.setAttribute('aria-label', 'Celular');
  box.innerHTML = `<div class="cel-scr" data-scr>
    <div class="cel-top"><span data-hora></span><span class="cel-ilha"></span><span class="cel-sinais">${STATUS_ICONS}</span></div>
    <div class="cel-tela" data-tela></div>
    <button class="cel-barra-inicio" type="button" data-inicio aria-label="Início"><i></i></button></div>`;
  document.body.append(box);
  const tela = box.querySelector('[data-tela]');
  const scr = box.querySelector('[data-scr]');

  const btn = document.createElement('button');
  btn.type = 'button';
  btn.dataset.celular = '';
  btn.textContent = 'Celular';
  btn.style.whiteSpace = 'nowrap';
  document.querySelector('.sv-bar')?.append(btn);

  let screen = 'home';
  let thread = null; // conversa aberta: 'bairro' | 'prefeitura'
  let lastRead = 0; // id da última mensagem do bairro já vista
  let lastReadEv = 0;
  let autoClosed = false; // fechou o Mapas durante a viagem de carro
  let drawAt = 0;
  let filter = '';
  let lastRideState = 'idle';
  const stats = { opens: 0, screens: {}, sent: 0, autoOpen: 0, navFrames: 0 };
  const hhmm = (d = new Date()) => new Date(d).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' });

  const msgs = () => chat?.history() ?? [];
  const bairroMsgs = () => msgs().filter((m) => m.kind !== 'evento');
  const avisos = () => msgs().filter((m) => m.kind === 'evento');
  const unread = () =>
    bairroMsgs().filter((m) => m.kind === 'chat' && !m.mine && m.id > lastRead).length + avisos().filter((m) => m.id > lastReadEv).length;

  function home() {
    const dia = new Date().toLocaleDateString('pt-BR', { weekday: 'long', day: 'numeric', month: 'long' });
    const data = dia.charAt(0).toUpperCase() + dia.slice(1);
    const tempo = weather()?.label;
    return `<div class="cel-home">
      <div class="cel-widget"><div><small>${esc(data)}</small><b>${hhmm()}</b></div><small data-v="tempo-widget">${tempo ? esc(tempo) : ''}</small></div>
      <div class="cel-grade">${['carteira', 'status', 'carro', 'ewgo', 'cidade'].filter((id) => id !== 'ewgo' || rides).map((id) => icon(id)).join('')}</div>
      <p class="cel-dica">C abre e fecha · Esc volta</p>
      <div class="cel-dock">${icon('conversas', unread())}${icon('mapas')}</div></div>`;
  }

  function carteira() {
    const d = servidor.getData?.() ?? {};
    if (!servidor.getSession?.()) return '<h4>Carteira</h4><p class="muted">Entre no jogo para ver o saldo.</p>';
    return `<h4>Carteira</h4><div class="grupo">
      <div class="linha-v"><span>THALER</span><b data-v="thaler">${thaler(d.balance)}</b></div>
      <div class="linha-v"><span>SCITY</span><b data-v="scity">${scityText(d.scity)}</b></div></div>
      <p class="muted">Depósitos, saques e câmbio ficam no painel do mapa.</p>`;
  }

  function status() {
    const a = servidor.getData?.()?.avatar;
    if (!a) return '<h4>Status</h4><p class="muted">Entre no jogo e pegue um avatar.</p>';
    const bars = ATTRS.map(([k, label]) => {
      const v = Number(a.attributes?.[k] ?? 0);
      const cls = v <= 3 ? 'baixo' : v <= 6 ? 'medio' : '';
      return `<div class="linha-v" style="border:0;padding:9px 0 5px"><span>${label}</span><span data-attr="${k}">${v}/10</span></div><div class="barra"><i class="${cls}" style="width:${v * 10}%"></i></div>`;
    }).join('');
    const s = a.status ?? {};
    const now = s.inHospital ? 'Internado' : s.resting ? 'Dormindo' : s.mustRest ? 'Precisa dormir' : s.atMarket ? 'No mercado' : s.canWork ? 'Pode trabalhar' : 'Não pode trabalhar agora';
    const h = servidor.housing?.();
    const moradia = h ? (h.factor === 1 ? 'Moradia regular' : 'Sem moradia regular (turno a 50%)') : 'Moradia: veja no painel';
    return `<h4>${esc(a.job?.label ?? 'Avatar')}</h4><div class="grupo">${bars}</div><div class="grupo">
      <div class="linha-v"><span>Agora</span><b data-v="agora">${now}</b></div>
      <div class="linha-v"><span>Casa</span><span data-v="moradia">${moradia}</span></div>
      <div class="linha-v"><span>Tempo</span><span data-v="tempo">${esc(weather()?.label ?? '—')}</span></div></div>`;
  }

  function carro() {
    if (!playerCar) return '<h4>Carro</h4><p class="muted">Sem carro nesta cidade.</p>';
    const ok = (servidor.myCars?.() ?? []).find((v) => v.state === 'ok');
    return `<h4>Carro</h4>${ok ? `<div class="grupo"><div class="linha-v"><span>${esc(ok.label)}</span><span>Em dia</span></div></div><div class="lista"><button type="button" data-chamar>Chamar o carro para cá</button></div>` : '<p class="muted">A conta não tem carro em dia (agência no painel).</p>'}`;
  }

  // ---------------------------------------------------------------- Conversas

  function conversas() {
    const district = chat?.district?.();
    const b = bairroMsgs();
    const lastB = b.filter((m) => m.kind === 'chat').at(-1) ?? b.at(-1);
    const nB = bairroMsgs().filter((m) => m.kind === 'chat' && !m.mine && m.id > lastRead).length;
    const ev = avisos();
    const lastE = ev.at(-1);
    const nE = ev.filter((m) => m.id > lastReadEv).length;
    const item = (id, foto, nome, last, n) => `<button class="cv-item" type="button" data-conversa="${id}">
        <span class="cv-foto">${foto}</span>
        <span class="cv-meio"><b>${esc(nome)}</b><span>${last ? esc(`${last.kind === 'chat' ? (last.mine ? 'Você: ' : `${last.name}: `) : ''}${last.text}`) : 'Sem mensagens ainda'}</span></span>
        <span class="cv-lado${n ? ' novo' : ''}">${last ? hhmm(last.at) : ''}${n ? `<em>${n}</em>` : ''}</span></button>`;
    return `<div class="cv-cab"><button type="button" data-voltar aria-label="Início">‹</button><h5>Conversas</h5></div>
      ${chat?.agenda?.() ? `<p class="cv-agenda" data-cv-agenda>📅 ${esc(chat.agenda())}</p>` : ''}
      <div class="cv-lista" data-cv-lista>
        ${item('bairro', '🏘️', district != null ? `Bairro ${district + 1}` : 'Bairro', lastB, nB)}
        ${item('prefeitura', '🏛️', 'Prefeitura (avisos)', lastE, nE)}
      </div>
      ${chat?.connected?.() ? '' : '<p class="cv-aviso">Sem conexão com o bairro agora: as mensagens chegam quando ela voltar.</p>'}`;
  }

  const bubble = (m) => {
    if (m.kind === 'sistema') return `<div class="cv-msg sistema" data-msg="${m.id}">${esc(m.text)}</div>`;
    if (m.kind === 'evento') return `<div class="cv-msg cv-evento" data-msg="${m.id}">📣 ${m.name ? `<b>${esc(m.name)}</b>` : ''}${esc(m.text)}<small>${hhmm(m.at)}</small></div>`;
    return `<div class="cv-msg ${m.mine ? 'meu' : 'deles'}" data-msg="${m.id}">${m.mine ? '' : `<b>${esc(m.name)}</b>`}${esc(m.text)}<small>${hhmm(m.at)}</small></div>`;
  };

  function conversa() {
    const isB = thread === 'bairro';
    const district = chat?.district?.();
    const list = isB ? bairroMsgs() : avisos();
    const on = chat?.connected?.();
    const sub = isB ? (on ? `${chat.online?.() ?? 1} no bairro agora` : 'sem conexão') : 'só a Prefeitura escreve aqui';
    return `<div class="cv-cab"><button type="button" data-voltar-lista aria-label="Conversas">‹</button><span class="cv-foto" style="width:36px;height:36px;font-size:18px">${isB ? '🏘️' : '🏛️'}</span>
        <span class="cv-quem"><b>${isB ? (district != null ? `Bairro ${district + 1}` : 'Bairro') : 'Prefeitura (avisos)'}</b><small>${sub}</small></span></div>
      <div class="cv-fundo" data-cv-fundo>${list.length ? list.map(bubble).join('') : `<div class="cv-msg sistema">${isB ? 'As mensagens do bairro aparecem aqui.' : 'Os avisos da Prefeitura (eventos da cidade) aparecem aqui.'}</div>`}</div>
      ${isB ? `<form class="cv-envio" data-cv-form><input name="texto" maxlength="200" autocomplete="off" placeholder="Mensagem" aria-label="Mensagem para o bairro" />
        <button type="submit" aria-label="Enviar" ${on ? '' : 'disabled'}><svg viewBox="0 0 24 24" width="20" height="20" fill="#fff"><path d="M3 20.5 21 12 3 3.5l.02 6.6L15 12l-11.98 1.9z"/></svg></button></form>` : ''}`;
  }

  /** Mensagem nova com a conversa aberta: só acrescenta o balão (o campo de texto não perde o foco). */
  chat?.onMessage?.((m) => {
    if (box.hidden) return refreshBadge();
    if (screen === 'conversa') {
      const isB = thread === 'bairro';
      if ((isB && m.kind !== 'evento') || (!isB && m.kind === 'evento')) {
        const fundo = tela.querySelector('[data-cv-fundo]');
        fundo?.insertAdjacentHTML('beforeend', bubble(m));
        if (fundo) fundo.scrollTop = fundo.scrollHeight;
        markRead();
      }
    } else if (screen === 'conversas' || screen === 'home') render();
  });

  function markRead() {
    const b = bairroMsgs().at(-1);
    const e = avisos().at(-1);
    if (thread === 'bairro' && b) lastRead = Math.max(lastRead, b.id);
    if (thread === 'prefeitura' && e) lastReadEv = Math.max(lastReadEv, e.id);
  }
  function refreshBadge() {
    const n = unread();
    btn.textContent = n ? `Celular · ${n}` : 'Celular';
  }

  // ---------------------------------------------------------------- EWgo e Coletivo

  let ewQuote = null; // orçamento escolhido
  let ewBusy = false;
  let ewMsg = '';
  const nearestStop = () => {
    const a = streetView.position();
    let best = null;
    for (const s of streetView.busStops?.() ?? []) {
      const p = s.wait ?? s;
      const d = Math.hypot(p.x - a.x, p.z - a.z);
      if (!best || d < best.d) best = { ...p, d };
    }
    return best;
  };

  function ewgo() {
    const st = rides?.status?.() ?? { state: 'idle' };
    const head = (sub) => `<div class="ew-cab"><button type="button" data-voltar style="border:0;background:none;color:#fff;font:600 24px system-ui;padding:0;cursor:pointer">‹</button>
      <h5>EWgo</h5><small>${esc(sub)}</small></div>`;
    if (st.state === 'coming' || st.state === 'paying') {
      return `${head('Carro por aplicativo')}<div class="ew-corpo">
        <div class="ew-card"><div class="ew-carro"><span>🚘</span><div><h6>${st.state === 'paying' ? 'Chegou: embarcando' : 'Motorista a caminho'}</h6>
          <p>Sedã preto · EWgo</p><p data-ew-eta>${st.etaS != null ? `Chega em ${Math.max(1, st.etaS)} s` : ''}</p></div></div></div>
        <div class="ew-card"><h6>Para ${esc(st.dest?.label ?? '')}</h6><p>${distText(st.meters ?? 0)} · <b>${thaler(st.fare)} THALER</b>, pagos no embarque</p></div>
        ${st.state === 'coming' ? '<button class="ew-btn claro" type="button" data-ew-cancelar>Cancelar (sem cobrança)</button>' : ''}</div>`;
    }
    if (st.state === 'riding') {
      return `${head('Em viagem')}<div class="ew-corpo">
        <div class="ew-card"><div class="ew-carro"><span>🚘</span><div><h6>A caminho de ${esc(st.dest?.label ?? '')}</h6>
          <p data-ew-eta>${st.etaS != null ? `Chegada em ${st.etaS < 60 ? `${Math.max(1, st.etaS)} s` : `${Math.round(st.etaS / 60)} min`}` : ''}</p><p>Corrida paga: ${thaler(st.fare)} THALER</p></div></div></div></div>`;
    }
    const a = streetView.position();
    const stop = nearestStop();
    const ownCar = (servidor.myCars?.() ?? []).find((v) => v.state === 'ok');
    const coletivo = `<div class="ew-card"><h6>🚌 Coletivo</h6>${
      stop ? `<p>Ponto de ônibus a ${distText(stop.d)} daqui · passagem de 3,00 THALER (Linha 1 e Linha 2).</p><button class="ew-btn claro" type="button" data-ew-ponto>Ir até o ponto (GPS)</button>` : '<p>Nenhum ponto de ônibus nesta rua. Ande um pouco e abra de novo.</p>'
    }</div>`;
    if (ewQuote) {
      return `${head('Confirme a corrida')}<div class="ew-corpo">
        <div class="ew-card"><h6>Para ${esc(ewQuote.dest.label)}</h6><p>${distText(ewQuote.meters)} pelas ruas · cerca de ${Math.max(1, Math.round(ewQuote.etaS / 60))} min</p>
          <div class="ew-preco" data-ew-preco>${thaler(ewQuote.fare)} THALER</div><p>Bandeirada de 5,00 + 2,00 por km. Paga no embarque; antes, dá para cancelar.</p>
          <button class="ew-btn" type="button" data-ew-chamar ${ewBusy ? 'disabled' : ''}>Chamar EWgo</button>
          <button class="ew-btn claro" type="button" data-ew-trocar>Outro destino</button></div>
        ${coletivo}</div>`;
    }
    const ic = (id) => ({ loja: '🛍️', farmacia: '💊', mercado: '🛒', trabalho: '💼' })[id] ?? (String(id).startsWith('praca') ? '🌳' : '📍');
    return `${head(ownCar ? 'Você tem carro em dia: o app Carro chama o seu.' : 'Carro por aplicativo')}<div class="ew-corpo">
      ${ewMsg ? `<p class="ew-msg" data-ew-msg>${esc(ewMsg)}</p>` : ''}
      <div class="ew-card"><h6>Para onde?</h6>${places().map((p) => `<button class="ew-dest" type="button" data-ew-dest="${esc(p.id)}" ${ewBusy ? 'disabled' : ''}><i>${ic(p.id)}</i><span>${esc(p.label)}<small>${distText(Math.hypot(p.x - a.x, p.z - a.z))} em linha reta</small></span></button>`).join('')}</div>
      ${coletivo}</div>`;
  }

  // ---------------------------------------------------------------- Mapas

  const route = () => minimap?.nav?.()?.route ?? null;

  function mapas() {
    const r = route();
    if (r?.points.length) {
      return `<div class="mp-nav" data-mp-nav><canvas data-mp-canvas></canvas>
        <div class="mp-faixa" data-mp-faixa></div>
        <div class="mp-vel" data-mp-vel hidden></div>
        <div class="mp-rodape"><div><b data-mp-tempo>—</b><span data-mp-resto></span></div><button type="button" data-mp-fim>Encerrar</button></div></div>`;
    }
    // Destino escolhido, mas o GPS não achou caminho pelas ruas daqui.
    const sem = r && !r.points.length ? `<p class="mp-sem" data-mp-sem>Sem rota daqui até ${esc(r.place.label)}. Ande até outra rua e tente de novo.</p>` : '';
    const list = places().filter((p) => !filter || p.label.toLowerCase().includes(filter.toLowerCase()));
    const ic = (id) => ({ loja: '🛍️', farmacia: '💊', mercado: '🛒', trabalho: '💼' })[id] ?? (String(id).startsWith('praca') ? '🌳' : '📍');
    const a = streetView.position();
    const mini = minimap?.docked?.() ? `<div class="mp-mini" data-mp-mini><small>Ruas em volta · N no anel</small></div>` : '';
    return `<div class="mp-cab"><button type="button" data-voltar aria-label="Voltar ao início">‹ Início</button><b>Mapas</b></div>${mini}<div class="mp-busca"><svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="#5f6368" stroke-width="2.2"><circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/></svg>
        <input data-mp-busca placeholder="Para onde?" value="${esc(filter)}" aria-label="Buscar destino" /></div>${sem}
      <div class="mp-lugares">${list.length ? list.map((p) => `<button class="mp-lugar" type="button" data-ir="${esc(p.id)}"><i>${ic(p.id)}</i><span>${esc(p.label)}<small>${distText(Math.hypot(p.x - a.x, p.z - a.z))} em linha reta</small></span></button>`).join('') : '<p style="color:#5f6368;padding:12px 16px">Nenhum lugar com esse nome por perto.</p>'}</div>`;
  }

  /** Desenha o mapa da navegação: quadro claro das ruas, rota azul, destino e a seta, girando com o rumo. */
  function drawNav() {
    const cv = tela.querySelector('[data-mp-canvas]');
    const nav = minimap?.nav?.();
    if (!cv || !nav?.route?.points.length) return;
    const r = cv.getBoundingClientRect();
    const dpr = 2;
    if (cv.width !== Math.round(r.width * dpr)) {
      cv.width = Math.round(r.width * dpr);
      cv.height = Math.round(r.height * dpr);
    }
    const W = cv.width, H = cv.height;
    const g = cv.getContext('2d');
    const driving = !!playerCar?.driving?.();
    const car = driving ? playerCar.position() : null;
    const a = car ?? streetView.position();
    const h = car ? car.heading : streetView.bodyHeading();
    const s = (driving ? 2.2 : 3) * dpr; // px por metro
    g.save();
    g.fillStyle = '#ece9e2';
    g.fillRect(0, 0, W, H);
    g.translate(W / 2, H * 0.66);
    g.rotate(h - Math.PI);
    const P = (x, z) => [(x - a.x) * s, (z - a.z) * s];
    if (nav.frame) {
      const [rx, rz] = P(nav.frame.x0, nav.frame.z0);
      g.imageSmoothingEnabled = true;
      g.drawImage(nav.light, rx, rz, nav.frame.size * s, nav.frame.size * s);
    }
    const pts = nav.route.points;
    const line = (w, color) => {
      g.strokeStyle = color;
      g.lineWidth = w;
      g.lineJoin = g.lineCap = 'round';
      g.beginPath();
      g.moveTo(0, 0);
      for (const p of pts) g.lineTo(...P(p.x, p.z));
      g.stroke();
    };
    line(13 * dpr / 2, '#1557b0');
    line(9 * dpr / 2, '#4285f4');
    // Destino: alfinete vermelho.
    const end = pts.at(-1);
    const [ex, ez] = P(end.x, end.z);
    g.save();
    g.translate(ex, ez);
    g.rotate(-(h - Math.PI));
    g.fillStyle = '#ea4335';
    g.beginPath();
    g.arc(0, -16, 9, Math.PI, 0);
    g.lineTo(0, 0);
    g.closePath();
    g.fill();
    g.fillStyle = '#a50e0e';
    g.beginPath();
    g.arc(0, -16, 3.5, 0, Math.PI * 2);
    g.fill();
    g.restore();
    g.restore();
    // A seta de quem segue a rota, sempre para cima.
    g.save();
    g.translate(W / 2, H * 0.66);
    g.fillStyle = 'rgba(66,133,244,.18)';
    g.beginPath();
    g.arc(0, 0, 28, 0, Math.PI * 2);
    g.fill();
    g.fillStyle = '#1a73e8';
    g.strokeStyle = '#fff';
    g.lineWidth = 4;
    g.beginPath();
    g.moveTo(0, -18);
    g.lineTo(13, 13);
    g.lineTo(0, 6);
    g.lineTo(-13, 13);
    g.closePath();
    g.stroke();
    g.fill();
    g.restore();
    // Faixa da manobra, tempo e distância.
    const turn = nextTurn({ x: a.x, z: a.z }, pts, opt);
    const total = pts.reduce((sum, p, i) => sum + Math.hypot(p.x - (i ? pts[i - 1].x : a.x), p.z - (i ? pts[i - 1].z : a.z)), 0);
    const speed = driving ? Math.max(opt.minCar, Math.abs(car.speed)) : opt.walk;
    const secs = total / speed;
    const faixa = tela.querySelector('[data-mp-faixa]');
    if (faixa && turn) {
      const txt = turn.kind === 'chegada' ? `chegada: ${nav.route.place.label}` : `vire à ${turn.kind}`;
      faixa.innerHTML = `${ARROW[turn.kind] ?? ARROW.reto}<div><b>${distText(turn.dist)}</b><span>${esc(txt)}</span></div>`;
      faixa.dataset.kind = turn.kind;
    }
    const tempo = tela.querySelector('[data-mp-tempo]');
    if (tempo) tempo.textContent = secs < 60 ? `${Math.max(1, Math.round(secs))} s` : `${Math.round(secs / 60)} min`;
    const resto = tela.querySelector('[data-mp-resto]');
    if (resto) resto.textContent = `${distText(total)} · chegada ${hhmm(Date.now() + secs * 1000)}`;
    const vel = tela.querySelector('[data-mp-vel]');
    if (vel) {
      vel.hidden = !driving;
      if (driving) vel.innerHTML = `<span>${Math.round(Math.abs(car.speed) * 3.6)}<small>km/h</small></span>`;
    }
    stats.navFrames++;
  }

  // ---------------------------------------------------------------- telas

  function render() {
    stats.screens[screen] = (stats.screens[screen] ?? 0) + 1;
    box.querySelector('[data-hora]').textContent = hhmm();
    const claro = screen === 'mapas' || screen === 'conversas' || screen === 'conversa' || screen === 'ewgo';
    scr.classList.toggle('app', screen !== 'home' && !claro);
    scr.classList.toggle('claro', claro);
    scr.classList.toggle('verde', screen === 'conversas' || screen === 'conversa');
    tela.classList.toggle('cheia', claro);
    const nav = screen === 'home' || claro ? '' : '<div class="cel-nav"><button type="button" data-voltar>‹ Início</button></div>';
    const views = { home, carteira, status, carro, mapas, conversas, conversa, ewgo };
    tela.innerHTML = nav + (views[screen]?.() ?? home());
    if (screen === 'conversa') {
      markRead();
      const fundo = tela.querySelector('[data-cv-fundo]');
      if (fundo) fundo.scrollTop = fundo.scrollHeight;
    }
    if (screen === 'mapas') {
      const slot = tela.querySelector('[data-mp-mini]');
      if (slot && minimap?.canvas) slot.prepend(minimap.canvas);
      drawNav();
    }
    refreshBadge();
  }

  function open(to = 'home') {
    if (!streetView.active()) return;
    screen = to;
    box.hidden = false;
    stats.opens++;
    render();
    // Os números do celular vêm do último refresh; pede um novo e redesenha (sem atrapalhar quem digita).
    servidor.refresh?.()?.then?.(() => { if (!box.hidden && screen !== 'conversa' && screen !== 'mapas') render(); }).catch?.(() => {});
  }
  const close = () => {
    if (playerCar?.driving?.()) autoClosed = true;
    box.hidden = true;
  };
  const toggle = () => (box.hidden ? open() : close());
  /** A barra de início e o "‹": numa conversa, volta à lista; num app, ao início; no início, fecha. */
  const back = () => {
    if (screen === 'conversa') {
      screen = 'conversas';
      render();
    } else if (screen === 'home') close();
    else {
      screen = 'home';
      render();
    }
  };

  btn.addEventListener('click', toggle);
  box.querySelector('[data-inicio]').addEventListener('click', back);
  tela.addEventListener('click', (e) => {
    if (e.target.closest('[data-voltar], [data-voltar-lista]')) {
      back();
      return;
    }
    const app = e.target.closest('[data-app]')?.dataset.app;
    if (app === 'cidade') {
      close();
      streetView.exit?.();
      return;
    }
    if (app) {
      screen = app;
      render();
      return;
    }
    const conv = e.target.closest('[data-conversa]')?.dataset.conversa;
    if (conv) {
      thread = conv;
      screen = 'conversa';
      render();
      tela.querySelector('[data-cv-form] input')?.focus();
      return;
    }
    const ir = e.target.closest('[data-ir]')?.dataset.ir;
    if (ir) {
      minimap?.go(ir);
      filter = '';
      render();
      return;
    }
    if (e.target.closest('[data-mp-fim]')) {
      minimap?.stop?.();
      render();
      return;
    }
    const dest = e.target.closest('[data-ew-dest]')?.dataset.ewDest;
    if (dest && rides && !ewBusy) {
      const p = places().find((x) => x.id === dest);
      ewBusy = true;
      ewMsg = '';
      render();
      rides.quote(p).then((q) => {
        ewBusy = false;
        if (q.error) ewMsg = q.error;
        else ewQuote = q;
        if (screen === 'ewgo') render();
      });
      return;
    }
    if (e.target.closest('[data-ew-trocar]')) {
      ewQuote = null;
      render();
      return;
    }
    if (e.target.closest('[data-ew-chamar]') && ewQuote) {
      if (rides.call(ewQuote)) ewQuote = null;
      else ewMsg = rides.status().message;
      render();
      return;
    }
    if (e.target.closest('[data-ew-cancelar]')) {
      rides.cancel();
      ewMsg = rides.status().message;
      render();
      return;
    }
    if (e.target.closest('[data-ew-ponto]')) {
      const s = nearestStop();
      if (s) minimap?.goTo?.({ id: 'ponto-onibus', label: 'Ponto de ônibus', x: s.x, z: s.z });
      screen = 'mapas';
      render();
      return;
    }
    if (e.target.closest('[data-chamar]')) {
      playerCar?.call();
      close();
    }
  });
  tela.addEventListener('submit', (e) => {
    const form = e.target.closest('[data-cv-form]');
    if (!form) return;
    e.preventDefault();
    const input = form.elements.texto;
    if (chat?.send(input.value)) {
      stats.sent++;
      input.value = '';
    }
    input.focus();
  });
  tela.addEventListener('input', (e) => {
    if (!e.target.matches('[data-mp-busca]')) return;
    filter = e.target.value;
    const pos = e.target.selectionStart;
    render();
    const inp = tela.querySelector('[data-mp-busca]');
    inp?.focus();
    inp?.setSelectionRange(pos, pos);
  });
  // As teclas digitadas no celular não andam com o avatar nem dirigem o carro.
  box.addEventListener('keydown', (e) => {
    if (e.target.closest('input, textarea')) e.stopPropagation();
  });
  // Na captura: com o celular aberto, o Esc é dele (volta ou fecha) e não chega ao street view, que sairia da rua.
  addEventListener('keydown', (e) => {
    if (!streetView.active() || e.target.closest?.('input, textarea, select')) return;
    const k = e.key.toLowerCase();
    if (k === 'c' && !e.repeat) toggle();
    else if (k === 'escape' && !box.hidden) {
      e.stopImmediatePropagation();
      back();
    }
  }, true);

  return {
    update() {
      btn.hidden = !streetView.active();
      if (!streetView.active()) {
        if (!box.hidden) box.hidden = true;
        return;
      }
      // O próprio carro andando: abre no Mapas (uma vez por viagem; fechado, fica fechado).
      const driving = !!playerCar?.driving?.();
      if (!driving) autoClosed = false;
      else if (box.hidden && !autoClosed && Math.abs(playerCar.position()?.speed ?? 0) > 2) {
        stats.autoOpen++;
        open('mapas');
      }
      // EWgo: o estado da corrida muda sozinho (motorista chegando, viagem); a mensagem do fim fica na tela.
      if (!box.hidden && screen === 'ewgo') {
        const st = rides?.status?.();
        const now = performance.now();
        if (st && (st.state !== lastRideState || now - drawAt > 1000)) {
          if (st.state === 'idle' && lastRideState && lastRideState !== 'idle') ewMsg = st.message;
          lastRideState = st.state;
          drawAt = now;
          render();
        }
      }
      if (!box.hidden && screen === 'mapas') {
        const now = performance.now();
        if (now - drawAt > 1000 / opt.fps) {
          drawAt = now;
          // A rota pode ter começado ou acabado: troca entre a lista e o mapa.
          const hasRoute = !!route()?.points.length;
          if (hasRoute !== !!tela.querySelector('[data-mp-nav]')) render();
          else drawNav();
        }
      }
    },
    open,
    close,
    debug: () => ({
      open: !box.hidden,
      screen,
      thread,
      unread: unread(),
      ...stats,
      text: box.hidden ? '' : tela.innerText,
      maneuver: tela.querySelector('[data-mp-faixa]')?.dataset.kind ?? null,
    }),
  };
}
