// A aba Futebol do app Eventos (a outra parte do Celular): o campeonato mensal de futebol de botão, com os dados do
// Campeonato (Campeonato.cs, E3.3):
// - o mês, o bolo e quanto falta para a disputa;
// - o meu time, ou criar um e entrar num que tenha vaga (dois toques: a inscrição custa THALER e não dá para sair);
// - o pódio do mês passado e as regras, com o hash da semente do sorteio.
//
// PREMISSAS: o visual do app Eventos. A partida não aparece: quem disputa é o servidor, na virada do mês.
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Campeonato campeonato = new Campeonato();
        /// <summary>O estado do campeonato (para o teste).</summary>
        public Campeonato Campeonato => campeonato;
        string nomeTime = "";

        float EventosFutebol(Rect a)
        {
            var g = campeonato;
            var y = a.y;
            var w = a.width - 28;
            var x = a.x + 14;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 };
            var secao = new GUIStyle(negrito) { fontSize = 14 };
            var mudoP = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            if (!g.Tem)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), g.Lido ? "O campeonato não respondeu agora." : "Lendo...", mudoP);
                return y + 44;
            }

            // O mês, o bolo e a disputa.
            var c = new Rect(a.x, y, a.width, 116);
            GUI.Box(c, GUIContent.none, g.Inscrito ? cartaoDestaque : cartao);
            var claro = new GUIStyle(mudo) { fontSize = 11, normal = { textColor = g.Inscrito ? Color.white : mudo.normal.textColor } };
            GUI.Label(new Rect(x, c.y + 8, w, 16), g.Mes?.ToString("MMMM 'de' yyyy", Formato.Br) ?? "", claro);
            GUI.Label(new Rect(x, c.y + 24, w, 24), "Futebol de botão", new GUIStyle(negrito) { fontSize = 17 });
            GUI.Label(new Rect(x, c.y + 52, w / 2, 16), "Bolo", claro);
            GUI.Label(new Rect(x, c.y + 66, w / 2, 20), Fazenda.Br(g.Bolo), negrito);
            GUI.Label(new Rect(x + w / 2, c.y + 52, w / 2, 16), "Disputa em", claro);
            GUI.Label(new Rect(x + w / 2, c.y + 66, w / 2, 20), Impostos.Falta(g.Fim), negrito);
            GUI.Label(new Rect(x, c.y + 90, w, 18), g.Inscrito ? (g.Processando ? "Inscrição processando" : "Você está inscrito") : $"Inscrição: {Fazenda.Br(g.Inscricao)} THALER", new GUIStyle(claro));
            y = c.yMax + 10;

            var logado = sessao && sessao.Logado && sessao.TemAvatar;
            var saldo = logado && g.Inscricao <= sessao.Thaler;
            if (!g.Inscrito)
            {
                if (!logado)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 36), "Entre no jogo e pegue um avatar na aba Jogo, no mapa, para jogar.", mudoP);
                    y += 40;
                }
                else
                {
                    // Criar um time.
                    c = new Rect(a.x, y, a.width, 104);
                    GUI.Box(c, GUIContent.none, cartao);
                    GUI.Label(new Rect(x, c.y + 8, w, 18), "Criar um time", negrito);
                    GUI.SetNextControlName("nomeTime");
                    var antes = nomeTime;
                    nomeTime = GUI.TextField(new Rect(x, c.y + 32, w, 28), nomeTime ?? "", 30, PetCampo);
                    if (nomeTime != antes && confirmaEventos == "time") confirmaEventos = null;
                    if (nomeTime.Length == 0 && GUI.GetNameOfFocusedControl() != "nomeTime")
                        GUI.Label(new Rect(x + 10, c.y + 32, w - 20, 28), "Nome do time", new GUIStyle(mudo) { fontSize = 12, alignment = TextAnchor.MiddleLeft });
                    if (BotaoInscricao(new Rect(x, c.y + 68, w, 28), "time", "Criar", saldo, Campeonato.NomeValido(nomeTime)))
                    {
                        GUIUtility.keyboardControl = 0;
                        StartCoroutine(g.Criar(sessao, nomeTime));
                    }
                    y = c.yMax + 10;
                }
            }

            // Os times.
            GUI.Label(new Rect(a.x, y, a.width, 20), g.Times.Count == 0 ? "Times" : $"Times ({g.Times.Count})", secao);
            y += 24;
            if (g.Times.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 32), "Nenhum time ainda neste mês.", mudoP);
                y += 24;
            }
            for (var i = 0; i < g.Times.Count && i < 30; i++)
            {
                var t = g.Times[i];
                var entrar = logado && !g.Inscrito && !t.cheio;
                c = new Rect(a.x, y, a.width, entrar ? 84 : 48);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(x, c.y + 8, w - 60, 18), t.nome, new GUIStyle(negrito) { wordWrap = false, clipping = TextClipping.Clip });
                GUI.Label(new Rect(c.xMax - 74, c.y + 8, 60, 18), t.meu ? "seu time" : t.cheio ? "completo" : "", new GUIStyle(mudo) { fontSize = 11, alignment = TextAnchor.UpperRight, normal = { textColor = t.meu ? VerdeEventos : mudo.normal.textColor } });
                // Uma bolinha por jogador: as cheias são os que já entraram.
                for (var n = 0; n < g.PorTime; n++)
                    GUI.Box(new Rect(x + n * 14, c.y + 31, 9, 9), GUIContent.none, n < t.jogadores ? barraCheia : barraFundo);
                GUI.Label(new Rect(x + g.PorTime * 14 + 4, c.y + 27, 60, 16), $"{t.jogadores}/{g.PorTime}", mudoP);
                if (entrar && BotaoInscricao(new Rect(x, c.y + 50, w, 26), "time:" + t.id, "Entrar", saldo, true)) StartCoroutine(g.Entrar(sessao, t));
                y = c.yMax + 6;
            }
            if (g.Times.Count > 30)
            {
                GUI.Label(new Rect(a.x, y, a.width, 18), $"E mais {g.Times.Count - 30} times.", mudoP);
                y += 22;
            }
            y += 6;

            // O mês passado.
            if (g.TemUltimo)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Mês passado", secao);
                y += 24;
                if (!g.UltimoJogado) y = CartaoTexto(a, y, "Sem times suficientes: as inscrições voltaram.", mudoP);
                else
                {
                    c = new Rect(a.x, y, a.width, 16 + g.Podio.Count * 22 + (g.MeuTimeUltimo != null ? 22 : 0));
                    GUI.Box(c, GUIContent.none, cartao);
                    for (var i = 0; i < g.Podio.Count; i++)
                    {
                        GUI.Label(new Rect(x, c.y + 8 + i * 22, 26, 18), $"{i + 1}º", new GUIStyle(negrito) { normal = { textColor = i == 0 ? AmareloEventos : Color.white } });
                        GUI.Label(new Rect(x + 28, c.y + 8 + i * 22, w - 28, 18), g.Podio[i], new GUIStyle(texto) { fontSize = 13, wordWrap = false, clipping = TextClipping.Clip });
                    }
                    if (g.MeuTimeUltimo != null)
                        GUI.Label(new Rect(x, c.y + 8 + g.Podio.Count * 22, w, 18), g.MinhaColocacao > 0 ? $"Seu time ficou em {g.MinhaColocacao}º." : "Seu time ficou incompleto.", new GUIStyle(mudoP) { normal = { textColor = VerdeEventos } });
                    y = c.yMax + 8;
                }
            }

            // As regras.
            var premios = string.Join(", ", g.Premios.ConvertAll(p => p + "%"));
            y = CartaoTexto(a, y,
                $"• Times de {g.PorTime}. Uma inscrição por conta, e não dá para sair do time.\n" +
                $"• {g.ParteDoPremio}% do bolo vai para os 3 primeiros ({premios}), dividido no time. O resto vai para a queima.\n" +
                "• Conta a energia, a saúde e a felicidade dos avatares na hora da disputa, mais a sorte.\n" +
                $"• Time incompleto recebe a inscrição de volta. Com menos de {g.MinimoTimes} times completos, todos recebem.\n" +
                $"• Sorteio auditável: {(g.HashSemente.Length > 12 ? g.HashSemente.Substring(0, 12) + "…" : g.HashSemente)}", mudoP);
            return y + 4;
        }

        float CartaoTexto(Rect a, float y, string t, GUIStyle estilo)
        {
            var h = estilo.CalcHeight(new GUIContent(t), a.width - 28) + 18;
            GUI.Box(new Rect(a.x, y, a.width, h), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 9, a.width - 28, h - 18), t, estilo);
            return y + h + 8;
        }

        /// <summary>O botão de dois toques da inscrição. True no segundo toque.</summary>
        bool BotaoInscricao(Rect r, string chave, string acao, bool saldo, bool valido)
        {
            var armado = confirmaEventos == chave;
            var preco = Fazenda.Br(campeonato.Inscricao);
            if (!BotaoEvento(r, !saldo ? "Saldo de THALER insuficiente" : armado ? $"Confirmar · {preco}" : $"{acao} · {preco}", saldo && valido && !campeonato.Ocupado, armado)) return false;
            confirmaEventos = armado ? null : chave;
            return armado;
        }
    }
}
