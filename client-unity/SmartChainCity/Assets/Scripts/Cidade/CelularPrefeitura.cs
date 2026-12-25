// O app da Prefeitura no celular (a outra parte do Celular): acompanhar os serviços pedidos nos guichês do Centro
// Administrativo e marcar atendimento nos órgãos da prefeitura. Os dados vêm do ServicosPrefeitura.
// - Serviços: os protocolos, do mais novo ao mais velho, com a etapa (recebido, em análise, concluído); tocando, o
//   detalhe com a linha do tempo, o guichê e o atendente.
// - Agendar: o órgão, o serviço, o dia (os próximos dias úteis), o horário (os livres) e a confirmação, com o código e
//   o andar do órgão.
// - Agenda: os agendamentos marcados, com o cancelamento; no dia, o guichê do andar atende na hora (prioridade).
// - Impostos e Leilões: as contas do PT e do IPTU, o pagamento e os leilões de lotes inadimplentes (CelularImpostos.cs).
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS): título grande, abas segmentadas, cartões arredondados, as
// etapas em pílulas coloridas (azul, laranja, verde), botões azuis; os horários em grade de 3 colunas.
using System;
using System.Linq;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        int abaPref;
        ServicosPrefeitura.Protocolo prefDetalhe;
        int agPasso, agAndar;
        string agServico;
        DateTime? agDia, agHora;
        ServicosPrefeitura.Agendamento agFeito;
        GUIStyle segAtivo, segInativo, pilula, cartaoBotao, linhaOrgao;

        static readonly string[] DiaCurto = { "Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb" };
        static readonly Color[] CorEtapa = { Hex(0x0A84FF), Hex(0xFF9F0A), Hex(0x30D158) };

        void EstilosPrefeitura()
        {
            if (segAtivo != null) return;
            segAtivo = Botao(Hex(0x636366), Color.white);
            segAtivo.fontSize = 12;
            segInativo = Botao(Hex(0x1C1C1E), Hex(0xEBEBF5));
            segInativo.fontSize = 12;
            segInativo.fontStyle = FontStyle.Normal;
            pilula = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, border = new RectOffset(9, 9, 9, 9), normal = { textColor = Color.white } };
            cartaoBotao = new GUIStyle(GUI.skin.label)
            {
                border = new RectOffset(12, 12, 12, 12),
                normal = { background = Fatia(12, Hex(0x1C1C1E)).normal.background },
                hover = { background = Fatia(12, Hex(0x2C2C2E)).normal.background },
                active = { background = Fatia(12, Hex(0x3A3A3C)).normal.background },
            };
            linhaOrgao = new GUIStyle(texto) { fontSize = 13, wordWrap = false, clipping = TextClipping.Clip };
        }

        /// <summary>Uma pílula colorida (a etapa, o selo) com o texto branco.</summary>
        void Pilula(Rect r, string s, Color cor)
        {
            EstilosPrefeitura(); // os outros apps também usam a pílula
            var antes = GUI.backgroundColor;
            pilula.normal.background = Fatia(9, cor).normal.background;
            GUI.Label(r, s, pilula);
            GUI.backgroundColor = antes;
        }

        static string Andar(int k) => k == 0 ? "Térreo" : $"{k}º andar";

        void Prefeitura(Rect a)
        {
            EstilosPrefeitura();
            var y = Cabecalho(a, "Prefeitura");
            // As abas, como o controle segmentado do iOS, em duas linhas: os atendimentos e os impostos.
            var abas = new[] { "Serviços", "Agendar", "Agenda", "Impostos", "Leilões" };
            for (var i = 0; i < abas.Length; i++)
            {
                var linha = i < 3 ? 0 : 1;
                var n = linha == 0 ? 3 : 2;
                var k = linha == 0 ? i : i - 3;
                var wAba = (a.width - 4) / n;
                var yl = y + linha * 32;
                if (k == 0) GUI.Box(new Rect(a.x, yl - 2, a.width, 30), GUIContent.none, cartao);
                if (GUI.Button(new Rect(a.x + 2 + k * wAba, yl, wAba, 26), abas[i], i == abaPref ? segAtivo : segInativo))
                {
                    abaPref = i;
                    prefDetalhe = null;
                    rolagem = Vector2.zero;
                    if (i == 1 && agFeito != null) { agPasso = 0; agFeito = null; }
                    if (i >= 3) AbrirImpostos();
                }
            }
            y += 70;
            var resto = new Rect(a.x, y, a.width, a.yMax - y);
            switch (abaPref)
            {
                case 0:
                    if (prefDetalhe != null) Detalhe(resto, prefDetalhe);
                    else MeusServicos(resto);
                    break;
                case 1: Agendar(resto); break;
                case 2: Agenda(resto); break;
                case 3: AbaImpostos(resto); break;
                case 4: AbaLeiloes(resto); break;
            }
        }

        // ------------------------------------------------------------ Serviços

        void MeusServicos(Rect a)
        {
            var lista = ServicosPrefeitura.Protocolos;
            if (lista.Count == 0)
            {
                GUI.Box(new Rect(a.x, a.y, a.width, 96), GUIContent.none, cartao);
                GUI.Label(new Rect(a.x + 14, a.y + 10, a.width - 28, 80), "Nenhum serviço pedido ainda. Peça num guichê do Centro Administrativo ou marque um atendimento na aba Agendar.", mudo);
                return;
            }
            const float h = 84;
            rolagem = GUI.BeginScrollView(a, rolagem, new Rect(0, 0, a.width - 16, lista.Count * (h + 8)), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            for (var i = 0; i < lista.Count; i++)
            {
                var p = lista[i];
                var r = new Rect(0, i * (h + 8), a.width - 16, h);
                if (GUI.Button(r, GUIContent.none, cartaoBotao)) { prefDetalhe = p; rolagem = Vector2.zero; }
                var o = PredioAdministrativo.Andares[Mathf.Clamp(p.andar, 0, PredioAdministrativo.Andares.Length - 1)];
                // O nome do serviço com a largura toda; a etapa na linha do protocolo, à direita.
                GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, 20), p.servico, new GUIStyle(linhaOrgao) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(r.x + 12, r.y + 30, r.width - 24, 18), o.nome, new GUIStyle(mudo) { wordWrap = false, clipping = TextClipping.Clip });
                GUI.Label(new Rect(r.x + 12, r.y + 54, r.width - 110, 18), $"{p.numero} · {ServicosPrefeitura.Local(p.criado):dd/MM}", new GUIStyle(mudo) { fontSize = 11, wordWrap = false, clipping = TextClipping.Clip });
                var e = ServicosPrefeitura.Etapa(p);
                Pilula(new Rect(r.xMax - 90, r.y + 53, 80, 20), ServicosPrefeitura.Etapas[e], CorEtapa[e]);
            }
            GUI.EndScrollView();
        }

        void Detalhe(Rect a, ServicosPrefeitura.Protocolo p)
        {
            if (GUI.Button(new Rect(a.x, a.y - 4, 120, 20), "‹ Serviços", azul)) { prefDetalhe = null; return; }
            var y = a.y + 22;
            var o = PredioAdministrativo.Andares[Mathf.Clamp(p.andar, 0, PredioAdministrativo.Andares.Length - 1)];
            GUI.Label(new Rect(a.x, y, a.width, 40), p.servico, new GUIStyle(texto) { fontSize = 17, fontStyle = FontStyle.Bold });
            y += 42;
            GUI.Box(new Rect(a.x, y, a.width, 92), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 12, y + 8, a.width - 24, 18), o.nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(a.x + 12, y + 28, a.width - 24, 18), $"{Andar(p.andar)} · guichê {p.guiche} · {p.atendente}", mudo);
            GUI.Label(new Rect(a.x + 12, y + 48, a.width - 24, 18), $"Protocolo {p.numero}", mudo);
            GUI.Label(new Rect(a.x + 12, y + 66, a.width - 24, 18), p.agendado ? "Atendimento agendado" : "Atendimento no guichê", mudo);
            y += 104;
            // A linha do tempo: as três etapas, com o horário de cada uma (as que ainda não vieram, apagadas).
            var atual = ServicosPrefeitura.Etapa(p);
            for (var k = 0; k < ServicosPrefeitura.Etapas.Length; k++)
            {
                var feita = k <= atual;
                var bola = new Rect(a.x + 6, y + 4, 14, 14);
                var antes = GUI.color;
                GUI.color = feita ? CorEtapa[k] : new Color(1, 1, 1, 0.2f);
                GUI.DrawTexture(bola, VisualCelular.Pilula(28, 28, Color.white));
                GUI.color = antes;
                if (k < ServicosPrefeitura.Etapas.Length - 1)
                    GUI.Box(new Rect(a.x + 12, y + 20, 2, 26), GUIContent.none, new GUIStyle { normal = { background = Cor(k < atual ? CorEtapa[k] : new Color(1, 1, 1, 0.15f)) } });
                GUI.Label(new Rect(a.x + 30, y + 1, a.width - 30, 20), ServicosPrefeitura.Etapas[k], new GUIStyle(texto) { fontStyle = feita ? FontStyle.Bold : FontStyle.Normal, normal = { textColor = feita ? Color.white : Hex(0x8E8E93) } });
                GUI.Label(new Rect(a.x + 30, y + 20, a.width - 30, 18), feita ? ServicosPrefeitura.Local(ServicosPrefeitura.InicioDaEtapa(p, k)).ToString("dd/MM 'às' HH:mm") : $"previsto para {ServicosPrefeitura.Local(ServicosPrefeitura.InicioDaEtapa(p, k)):HH:mm}", new GUIStyle(mudo) { fontSize = 11 });
                y += 46;
            }
            if (atual == 2) GUI.Label(new Rect(a.x, y + 6, a.width, 40), "Pronto. O documento fica disponível no app e no guichê do órgão.", mudo);
        }

        // ------------------------------------------------------------ Agendar

        void Agendar(Rect a)
        {
            var y = a.y;
            if (agFeito != null)
            {
                // A confirmação: o código, o dia, a hora e onde ir.
                var o = PredioAdministrativo.Andares[agFeito.andar];
                GUI.Box(new Rect(a.x, y, a.width, 178), GUIContent.none, cartao);
                Pilula(new Rect(a.x + 12, y + 12, 96, 20), "AGENDADO", CorEtapa[2]);
                GUI.Label(new Rect(a.x + 12, y + 40, a.width - 24, 22), agFeito.servico, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                GUI.Label(new Rect(a.x + 12, y + 64, a.width - 24, 18), o.nome, mudo);
                var t = ServicosPrefeitura.Local(agFeito.quando);
                GUI.Label(new Rect(a.x + 12, y + 88, a.width - 24, 20), $"{Dias[(int)t.DayOfWeek]}, {t:dd/MM} às {t:HH:mm}", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(a.x + 12, y + 112, a.width - 24, 18), $"Código {agFeito.codigo}", mudo);
                GUI.Label(new Rect(a.x + 12, y + 132, a.width - 24, 40), $"Vá ao Centro Administrativo, {Andar(agFeito.andar)}: o guichê atende na hora.", mudo);
                y += 190;
                if (GUI.Button(new Rect(a.x, y, a.width, 36), "Ver na agenda", botao)) { abaPref = 2; agFeito = null; agPasso = 0; }
                if (GUI.Button(new Rect(a.x, y + 44, a.width, 30), "Marcar outro", azul)) { agFeito = null; agPasso = 0; }
                return;
            }
            // O caminho: ‹ volta um passo; o título diz o que escolher.
            string[] titulos = { "Escolha o órgão", "Escolha o serviço", "Escolha o dia", "Escolha o horário", "Confirme" };
            if (agPasso > 0 && GUI.Button(new Rect(a.x, y - 4, 100, 20), "‹ Voltar", azul)) agPasso--;
            GUI.Label(new Rect(a.x + (agPasso > 0 ? 80 : 0), y - 4, a.width, 20), titulos[agPasso], new GUIStyle(mudo) { fontStyle = FontStyle.Bold });
            y += 24;
            var corpo = new Rect(a.x, y, a.width, a.yMax - y);
            switch (agPasso)
            {
                case 0:
                {
                    var n = PredioAdministrativo.Andares.Length - 1;
                    const float h = 40;
                    rolagem = GUI.BeginScrollView(corpo, rolagem, new Rect(0, 0, corpo.width - 16, n * (h + 6)), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
                    for (var k = 1; k <= n; k++)
                    {
                        var r = new Rect(0, (k - 1) * (h + 6), corpo.width - 16, h);
                        if (GUI.Button(r, GUIContent.none, cartaoBotao)) { agAndar = k; agPasso = 1; rolagem = Vector2.zero; }
                        var o = PredioAdministrativo.Andares[k];
                        GUI.DrawTexture(new Rect(r.x + 10, r.y + 13, 14, 14), VisualCelular.Pilula(28, 28, o.cor));
                        GUI.Label(new Rect(r.x + 30, r.y + 10, r.width - 62, 20), o.nome, new GUIStyle(linhaOrgao) { fontSize = 12 });
                        GUI.Label(new Rect(r.xMax - 34, r.y + 10, 26, 20), $"{k}º", new GUIStyle(mudo) { alignment = TextAnchor.MiddleRight });
                    }
                    GUI.EndScrollView();
                    break;
                }
                case 1:
                {
                    var o = PredioAdministrativo.Andares[agAndar];
                    GUI.Label(new Rect(corpo.x, corpo.y, corpo.width, 20), o.nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                    var yy = corpo.y + 26;
                    foreach (var s in o.servicos)
                    {
                        if (GUI.Button(new Rect(corpo.x, yy, corpo.width, 40), GUIContent.none, cartaoBotao)) { agServico = s; agPasso = 2; }
                        GUI.Label(new Rect(corpo.x + 12, yy + 10, corpo.width - 40, 20), s, linhaOrgao);
                        GUI.Label(new Rect(corpo.xMax - 22, yy + 9, 14, 20), "›", mudo);
                        yy += 46;
                    }
                    break;
                }
                case 2:
                {
                    // Os dias: 3 por linha, com o dia da semana e o dia do mês.
                    var dias = ServicosPrefeitura.Dias();
                    var w = (corpo.width - 12) / 3;
                    for (var i = 0; i < dias.Count; i++)
                    {
                        var d = dias[i];
                        var r = new Rect(corpo.x + (i % 3) * (w + 6), corpo.y + (i / 3) * 60, w, 54);
                        if (GUI.Button(r, GUIContent.none, cartaoBotao)) { agDia = d; agPasso = 3; }
                        GUI.Label(new Rect(r.x, r.y + 6, r.width, 18), d.Date == PonteDia() ? "Hoje" : DiaCurto[(int)d.DayOfWeek], new GUIStyle(mudo) { alignment = TextAnchor.MiddleCenter });
                        GUI.Label(new Rect(r.x, r.y + 24, r.width, 24), $"{d:dd/MM}", new GUIStyle(texto) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter });
                    }
                    break;
                }
                case 3:
                {
                    // Os horários do dia: 3 colunas; os ocupados, apagados.
                    var hs = ServicosPrefeitura.Horarios(agDia.Value);
                    var w = (corpo.width - 12) / 3;
                    GUI.Label(new Rect(corpo.x, corpo.y, corpo.width, 18), $"{Dias[(int)agDia.Value.DayOfWeek]}, {agDia.Value:dd/MM}", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                    for (var i = 0; i < hs.Count; i++)
                    {
                        var t = hs[i];
                        var r = new Rect(corpo.x + (i % 3) * (w + 6), corpo.y + 26 + (i / 3) * 38, w, 32);
                        var livre = !ServicosPrefeitura.Ocupado(agAndar, t);
                        GUI.enabled = livre;
                        if (GUI.Button(r, $"{t:HH:mm}", livre ? segInativo : new GUIStyle(segInativo) { normal = { textColor = Hex(0x48484A), background = segInativo.normal.background } })) { agHora = t; agPasso = 4; }
                        GUI.enabled = true;
                    }
                    break;
                }
                case 4:
                {
                    var o = PredioAdministrativo.Andares[agAndar];
                    var t = agHora.Value;
                    GUI.Box(new Rect(corpo.x, corpo.y, corpo.width, 130), GUIContent.none, cartao);
                    GUI.Label(new Rect(corpo.x + 12, corpo.y + 10, corpo.width - 24, 20), agServico, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                    GUI.Label(new Rect(corpo.x + 12, corpo.y + 34, corpo.width - 24, 18), o.nome, mudo);
                    GUI.Label(new Rect(corpo.x + 12, corpo.y + 54, corpo.width - 24, 18), $"Centro Administrativo, {Andar(agAndar)}", mudo);
                    GUI.Label(new Rect(corpo.x + 12, corpo.y + 82, corpo.width - 24, 22), $"{Dias[(int)t.DayOfWeek]}, {t:dd/MM} às {t:HH:mm}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                    if (GUI.Button(new Rect(corpo.x, corpo.y + 144, corpo.width, 38), "Confirmar agendamento", botao))
                    {
                        agFeito = ServicosPrefeitura.Agendar(agAndar, agServico, t);
                        agPasso = 0;
                    }
                    break;
                }
            }
        }

        // ------------------------------------------------------------ Agenda

        void Agenda(Rect a)
        {
            var lista = ServicosPrefeitura.Proximos().ToList();
            if (lista.Count == 0)
            {
                GUI.Box(new Rect(a.x, a.y, a.width, 76), GUIContent.none, cartao);
                GUI.Label(new Rect(a.x + 14, a.y + 10, a.width - 28, 60), "Nenhum atendimento marcado. Use a aba Agendar para escolher o órgão, o dia e a hora.", mudo);
                return;
            }
            const float h = 112;
            rolagem = GUI.BeginScrollView(a, rolagem, new Rect(0, 0, a.width - 16, lista.Count * (h + 8)), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            for (var i = 0; i < lista.Count; i++)
            {
                var g = lista[i];
                var r = new Rect(0, i * (h + 8), a.width - 16, h);
                GUI.Box(r, GUIContent.none, cartao);
                var o = PredioAdministrativo.Andares[g.andar];
                var t = ServicosPrefeitura.Local(g.quando);
                var hoje = t.Date == PonteDia();
                GUI.DrawTexture(new Rect(r.x + 12, r.y + 12, 10, 10), VisualCelular.Pilula(20, 20, o.cor));
                GUI.Label(new Rect(r.x + 28, r.y + 6, r.width - 110, 20), $"{(hoje ? "Hoje" : DiaCurto[(int)t.DayOfWeek] + " " + t.ToString("dd/MM"))} · {t:HH:mm}", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                if (hoje) Pilula(new Rect(r.xMax - 70, r.y + 7, 60, 18), "HOJE", CorEtapa[1]);
                GUI.Label(new Rect(r.x + 12, r.y + 30, r.width - 24, 18), g.servico, linhaOrgao);
                GUI.Label(new Rect(r.x + 12, r.y + 50, r.width - 24, 18), $"{o.nome} · {Andar(g.andar)}", new GUIStyle(mudo) { wordWrap = false, clipping = TextClipping.Clip });
                GUI.Label(new Rect(r.x + 12, r.y + 70, r.width - 110, 18), $"Código {g.codigo}", new GUIStyle(mudo) { fontSize = 11 });
                if (GUI.Button(new Rect(r.xMax - 96, r.yMax - 34, 86, 26), "Cancelar", botaoCinza)) ServicosPrefeitura.Cancelar(g);
            }
            GUI.EndScrollView();
        }

        static DateTime PonteDia() => Servicos.PonteWebGL.Agora().Date;
    }
}
