// O app Eventos no celular (a outra parte do Celular): os eventos da cidade e o GamePass (E3.10); o campeonato de
// futebol de botão (E3.3) é a aba Futebol (CelularCampeonato.cs). Os dados vêm do
// Eventos (Eventos.cs).
// - Eventos: o evento da semana (o grupo de profissões com ×1,2 no turno), se a profissão do avatar está nele, o fator
//   que vale no turno, o evento de data marcada (em curso ou o próximo) e o calendário das próximas semanas.
// - GamePass: a temporada, o nível com o corte de dano e o ganho a mais, os itens de cada nível (liberados ou não),
//   subir de nível e a loja da temporada, em SCITY.
// - Dois toques no que cobra: o primeiro mostra o valor, o segundo confirma.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS): título grande, abas, cartões e botões azuis.
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Eventos eventos = new Eventos();
        /// <summary>O estado do app Eventos.</summary>
        public Eventos Eventos => eventos;
        string abaEventos = "eventos", confirmaEventos;
        Vector2 rolagemEventos;
        float alturaEventos = 600;

        static readonly Color RosaEventos = Hex(0xFF375F), VerdeEventos = Hex(0x30D158), AmareloEventos = Hex(0xFFD60A);

        void AbrirEventos()
        {
            eventos.Mensagem = null;
            confirmaEventos = null;
            rolagemEventos = Vector2.zero;
            StartCoroutine(eventos.Atualizar(sessao));
            campeonato.Mensagem = null;
            StartCoroutine(campeonato.Atualizar(sessao));
        }

        void EventosApp(Rect a)
        {
            var y = Cabecalho(a, "Eventos");
            var e = eventos;
            if (!e.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return;
            }
            var abas = new[] { ("eventos", "Eventos"), ("gamepass", "GamePass"), ("futebol", "Futebol") };
            var la = a.width / abas.Length;
            for (var i = 0; i < abas.Length; i++)
            {
                var (id, nome) = abas[i];
                var cor = GUI.color;
                GUI.color = abaEventos == id ? Color.white : new Color(1, 1, 1, 0.55f);
                if (GUI.Button(new Rect(a.x + i * la, y, la, 24), nome, new GUIStyle(texto) { alignment = TextAnchor.MiddleCenter, fontStyle = abaEventos == id ? FontStyle.Bold : FontStyle.Normal }))
                {
                    abaEventos = id;
                    rolagemEventos = Vector2.zero;
                    e.Mensagem = null;
                    campeonato.Mensagem = null;
                    confirmaEventos = null;
                }
                GUI.color = cor;
            }
            GUI.Box(new Rect(a.x + System.Array.FindIndex(abas, t => t.Item1 == abaEventos) * la + 8, y + 24, la - 16, 2), GUIContent.none, barraCheia);
            y += 32;

            var futebol = abaEventos == "futebol";
            var mensagem = futebol ? campeonato.Mensagem : e.Mensagem;
            var msgA = string.IsNullOrEmpty(mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemEventos = GUI.BeginScrollView(caixa, rolagemEventos, new Rect(0, 0, largura, alturaEventos));
            var r = new Rect(0, 0, largura, 10000);
            var fim = futebol ? EventosFutebol(r) : abaEventos == "gamepass" ? EventosPasse(r) : EventosCalendario(r);
            alturaEventos = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0)
                GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), mensagem,
                    new GUIStyle(texto) { fontSize = 12, wordWrap = true, normal = { textColor = (futebol ? campeonato.UltimoOk : e.UltimoOk) ? Color.white : Hex(0xFF9F0A) } });
        }

        static string Fator(double f) => "×" + f.ToString("0.##", Formato.Br);

        /// <summary>O dia (dd/MM): a semana do evento é UTC (segunda a domingo); as datas da cidade, na hora local.</summary>
        static string Dia(System.DateTime? d, bool utc = false) => d.HasValue ? (utc ? d.Value.ToUniversalTime() : d.Value.ToLocalTime()).ToString("dd/MM") : "—";

        /// <summary>O último dia do evento (o fim é exclusivo: meia-noite do dia seguinte).</summary>
        static string Ultimo(System.DateTime? d, bool utc = false) => d.HasValue ? Dia(d.Value.AddSeconds(-1), utc) : "—";

        float EventosCalendario(Rect a)
        {
            var e = eventos;
            var y = a.y;
            var mudoP = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            // O evento da semana.
            var s = e.Atual;
            if (s != null)
            {
                var minha = e.MinhaProfissao(s, sessao);
                var c = new Rect(a.x, y, a.width, 112);
                GUI.Box(c, GUIContent.none, minha ? cartaoDestaque : cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 16), $"Evento da semana · {s.grupo}", new GUIStyle(mudo) { fontSize = 11, normal = { textColor = minha ? Color.white : mudo.normal.textColor } });
                GUI.Label(new Rect(c.x + 14, c.y + 24, c.width - 28, 24), s.nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 17 });
                GUI.Label(new Rect(c.x + 14, c.y + 50, c.width - 28, 18), $"{Fator(s.fator)} no turno de {Dia(s.inicio, true)} a {Ultimo(s.fim, true)}", new GUIStyle(texto) { fontSize = 12 });
                var nota = !sessao || !sessao.TemAvatar ? "Pegue um avatar na aba Jogo para ver se a sua profissão está no evento."
                    : minha ? $"Sua profissão está no evento: o turno rende {Fator(e.FatorMeu)}."
                    : $"Sua profissão não está nesta semana ({s.profissoes.Count} profissões de {s.grupo}).";
                GUI.Label(new Rect(c.x + 14, c.y + 72, c.width - 28, 34), nota, new GUIStyle(texto) { fontSize = 11, wordWrap = true, normal = { textColor = minha ? Color.white : mudo.normal.textColor } });
                y += c.height + 10;
            }

            // O evento de data marcada: o em curso, senão o próximo.
            var d = e.DataAtual;
            var proxima = d == null && e.ProximasDatas.Count > 0 ? e.ProximasDatas[0] : null;
            var data = d ?? proxima;
            if (data != null)
            {
                var minha = e.MinhaProfissao(data, sessao);
                var c = new Rect(a.x, y, a.width, 140);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 16), d != null ? "Evento da cidade, agora" : "Próximo evento da cidade", new GUIStyle(mudo) { fontSize = 11 });
                GUI.Label(new Rect(c.x + 14, c.y + 24, c.width - 28, 24), data.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 17, normal = { textColor = d != null ? AmareloEventos : Color.white } });
                var quem = data.todas ? "todas as profissões" : data.grupos.Count > 0 ? $"as profissões de {string.Join(" e ", data.grupos.ConvertAll(NomeGrupoEvento))}" : "algumas profissões";
                GUI.Label(new Rect(c.x + 14, c.y + 50, c.width - 28, 34), $"{Fator(data.fator)} para {quem}, de {Dia(data.inicio)} a {Ultimo(data.fim)}", new GUIStyle(texto) { fontSize = 12, wordWrap = true });
                var nota = data.descricao;
                if (d != null && sessao && sessao.TemAvatar && minha)
                    nota = e.FatorSemanaMeu > 1 ? $"Sua profissão ganha {Fator(d.fator)}; com a semana, {Fator(e.FatorMeu)} no turno (até ×1,5)." : $"Sua profissão ganha {Fator(d.fator)} no turno.";
                GUI.Label(new Rect(c.x + 14, c.y + 86, c.width - 28, 48), nota, mudoP);
                y += c.height + 10;
            }

            // O calendário das próximas semanas.
            if (e.Proximas.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Próximas semanas", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
                y += 24;
                foreach (var p in e.Proximas)
                {
                    if (p == null) continue;
                    var minha = e.MinhaProfissao(p, sessao);
                    var c = new Rect(a.x, y, a.width, 46);
                    GUI.Box(c, GUIContent.none, cartao);
                    GUI.Label(new Rect(c.x + 14, c.y + 6, c.width - 90, 18), p.nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                    GUI.Label(new Rect(c.x + 14, c.y + 24, c.width - 90, 16), $"{p.grupo} · {Dia(p.inicio, true)} a {Ultimo(p.fim, true)}", new GUIStyle(mudo) { fontSize = 10 });
                    GUI.Label(new Rect(c.xMax - 80, c.y + 6, 66, 18), Fator(p.fator), new GUIStyle(valor) { fontSize = 13 });
                    if (minha) GUI.Label(new Rect(c.xMax - 100, c.y + 24, 86, 16), "sua profissão", new GUIStyle(mudo) { fontSize = 10, alignment = TextAnchor.UpperRight, normal = { textColor = VerdeEventos } });
                    y += c.height + 6;
                }
            }
            GUI.Label(new Rect(a.x, y + 4, a.width, 44), "O evento da semana troca toda segunda-feira (UTC) e os grupos se revezam: Comida, Saúde, Lazer e Cidade.", mudoP);
            return y + 52;
        }

        static string NomeGrupoEvento(string g) => g switch
        {
            "comida" => "Comida",
            "saude" => "Saúde",
            "lazer" => "Lazer",
            "cidade" => "Cidade",
            _ => g,
        };

        float EventosPasse(Rect a)
        {
            var e = eventos;
            var y = a.y;
            var mudoP = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            if (!e.TemTemporada)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "Nenhuma temporada agora.", mudoP);
                return y + 44;
            }
            var logado = sessao && sessao.Logado;
            // A temporada e o nível.
            var c = new Rect(a.x, y, a.width, 104);
            GUI.Box(c, GUIContent.none, cartaoDestaque);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 16), $"GamePass · até {Dia(e.FimTemporada)}", new GUIStyle(mudo) { fontSize = 11, normal = { textColor = Color.white } });
            GUI.Label(new Rect(c.x + 14, c.y + 24, c.width - 120, 24), e.Temporada, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 17 });
            GUI.Label(new Rect(c.xMax - 110, c.y + 24, 96, 24), $"Nível {e.Nivel}/{e.NivelMaximo}", new GUIStyle(valor) { fontSize = 15, normal = { textColor = Color.white } });
            var passo = (c.width - 28) / Mathf.Max(1, e.NivelMaximo);
            for (var n = 1; n <= e.NivelMaximo; n++)
                GUI.Box(new Rect(c.x + 14 + (n - 1) * passo, c.y + 54, passo - 4, 5), GUIContent.none, n <= e.Nivel ? barraCheia : barraFundo);
            var vantagens = e.CorteDano > 0 || e.GanhoAMais > 0
                ? $"Dano no turno −{Mathf.RoundToInt((float)e.CorteDano * 100)}%{(e.GanhoAMais > 0 ? $" · ganho +{Mathf.RoundToInt((float)e.GanhoAMais * 100)}%" : "")}"
                : $"Cada nível corta {Mathf.RoundToInt((float)e.CortePorNivel * 100)}% da chance de dano no turno.";
            GUI.Label(new Rect(c.x + 14, c.y + 66, c.width - 28, 32), vantagens, new GUIStyle(texto) { fontSize = 11, wordWrap = true });
            y += c.height + 10;

            // Subir de nível: o próximo e o máximo, com dois toques.
            if (!logado)
            {
                GUI.Label(new Rect(a.x, y, a.width, 36), "Entre no jogo pela aba Jogo, no mapa, para subir de nível.", mudoP);
                y += 40;
            }
            else if (e.Nivel < e.NivelMaximo)
            {
                var alvos = e.Nivel + 1 == e.NivelMaximo ? new[] { e.NivelMaximo } : new[] { e.Nivel + 1, e.NivelMaximo };
                // Um botão por linha: o próximo nível e o máximo.
                for (var i = 0; i < alvos.Length; i++)
                {
                    var alvo = alvos[i];
                    var preco = e.PrecoAte(alvo);
                    var chave = "nivel:" + alvo;
                    var pode = !e.Ocupado && preco <= sessao.Scity;
                    var rotulo = preco > sessao.Scity ? $"Nível {alvo} · sem saldo" : confirmaEventos == chave ? $"Confirmar · {preco.ToString("N0", Formato.Br)} SCITY" : $"Nível {alvo} · {preco.ToString("N0", Formato.Br)} SCITY";
                    if (BotaoEvento(new Rect(a.x, y + i * 36, a.width, 30), rotulo, pode, confirmaEventos == chave))
                    {
                        if (confirmaEventos == chave)
                        {
                            confirmaEventos = null;
                            StartCoroutine(e.Subir(sessao, alvo));
                        }
                        else confirmaEventos = chave;
                    }
                }
                y += alvos.Length * 36;
                GUI.Label(new Rect(a.x, y, a.width, 30), $"Subir paga só a diferença: {e.PrecoNivel.ToString("N0", Formato.Br)} SCITY por nível. Seu saldo: {sessao.Scity.ToString("N2", Formato.Br)} SCITY.", mudoP);
                y += 34;
            }

            // Os itens dos níveis.
            GUI.Label(new Rect(a.x, y, a.width, 20), "Itens da temporada", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
            y += 24;
            foreach (var i in e.Itens)
            {
                var r = new Rect(a.x, y, a.width, 40);
                GUI.Box(r, GUIContent.none, cartao);
                GUI.Label(new Rect(r.x + 14, r.y + 4, r.width - 74, 18), i.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 11, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = i.liberado ? Color.white : new Color(1, 1, 1, 0.5f) } });
                GUI.Label(new Rect(r.x + 14, r.y + 21, r.width - 90, 16), Eventos.Efeito(i), new GUIStyle(mudo) { fontSize = 10 });
                GUI.Label(new Rect(r.xMax - 64, r.y + 11, 52, 18), i.liberado ? "liberado" : $"nível {i.nivel}", new GUIStyle(mudo) { fontSize = 11, alignment = TextAnchor.UpperRight, normal = { textColor = i.liberado ? VerdeEventos : mudo.normal.textColor } });
                y += r.height + 6;
            }

            // A loja da temporada.
            if (e.Loja.Count > 0)
            {
                y += 6;
                GUI.Label(new Rect(a.x, y, a.width, 20), "Loja da temporada", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
                y += 24;
                foreach (var i in e.Loja)
                {
                    var r = new Rect(a.x, y, a.width, 76);
                    GUI.Box(r, GUIContent.none, cartao);
                    GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 28, 18), i.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 11 });
                    GUI.Label(new Rect(r.x + 14, r.y + 23, r.width - 28, 16), Eventos.Efeito(i), new GUIStyle(mudo) { fontSize = 10 });
                    var chave = "loja:" + i.codigo;
                    var bot = new Rect(r.x + 10, r.y + 42, r.width - 20, 26);
                    if (i.meu) GUI.Label(bot, "É seu: vale até o fim da temporada", new GUIStyle(texto) { fontSize = 11, alignment = TextAnchor.MiddleCenter, normal = { textColor = VerdeEventos } });
                    else if (!i.aVenda) GUI.Label(bot, "Só à venda no evento", new GUIStyle(mudo) { fontSize = 11, alignment = TextAnchor.MiddleCenter });
                    else if (!logado) GUI.Label(bot, $"{i.preco.ToString("N0", Formato.Br)} SCITY (entre no jogo para comprar)", new GUIStyle(mudo) { fontSize = 11, alignment = TextAnchor.MiddleCenter });
                    else
                    {
                        var pode = !e.Ocupado && i.preco <= sessao.Scity;
                        var rotulo = i.preco > sessao.Scity ? $"{i.preco.ToString("N0", Formato.Br)} SCITY · sem saldo" : confirmaEventos == chave ? $"Confirmar · {i.preco.ToString("N0", Formato.Br)} SCITY" : $"Comprar · {i.preco.ToString("N0", Formato.Br)} SCITY";
                        if (BotaoEvento(bot, rotulo, pode, confirmaEventos == chave))
                        {
                            if (confirmaEventos == chave)
                            {
                                confirmaEventos = null;
                                StartCoroutine(e.Comprar(sessao, i));
                            }
                            else confirmaEventos = chave;
                        }
                    }
                    y += r.height + 6;
                }
                GUI.Label(new Rect(a.x, y, a.width, 44), "Valem até o fim da temporada, somados aos do GamePass (até −60% de dano e +15% de ganho).", mudoP);
                y += 48;
            }
            return y + 6;
        }

        GUIStyle eventoNeutro, eventoApagado, eventoConfirma;

        /// <summary>O botão do app: cinza; rosa no segundo toque (confirmar); apagado quando não dá.</summary>
        bool BotaoEvento(Rect r, string rotulo, bool pode, bool confirmando)
        {
            eventoNeutro ??= Botao(Hex(0x2C2C2E), Color.white);
            eventoApagado ??= Botao(Hex(0x1C1C1E), new Color(1, 1, 1, 0.35f));
            eventoConfirma ??= Botao(RosaEventos, Color.white);
            var antes = GUI.enabled;
            GUI.enabled = pode;
            var clicou = GUI.Button(r, rotulo, new GUIStyle(!pode ? eventoApagado : confirmando ? eventoConfirma : eventoNeutro) { fontSize = 12 });
            GUI.enabled = antes;
            return clicou;
        }
    }
}
