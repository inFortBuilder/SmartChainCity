// As abas Impostos e Leilões do app Prefeitura (a outra parte do Celular), com os dados do Impostos (E2.6):
// - Impostos: o total devido (vermelho quando há atraso), o botão de pagar tudo (com confirmação) e os avisos de
//   bloqueio do lote (90 dias de atraso) e de leilão (120 dias). As contas: as pendentes (a mais atrasada no topo, com
//   multa e atraso) e as pagas; tocando "Ver no mapa", o lote. No fim, as regras: PT do lote vazio, IPTU do lote com
//   imóvel, multa de 10% e o débito automático.
// - Leilões: os leilões abertos (o lote de quem não pagou há mais de 120 dias), com a dívida, o maior lance, o lance
//   mínimo, o tempo que falta e os selos "Seu lance lidera" e "Seu lote"; os lances (o mínimo ou 10% acima), com
//   confirmação. O lance só é cobrado de quem vencer, no fim.
//
// PREMISSAS: o visual do app Prefeitura (cartões escuros, pílulas coloridas, botões azuis); o lance "+10%" arredonda
// para cima em THALER inteiros.
using System;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Impostos impostos = new Impostos();
        /// <summary>O estado das abas Impostos e Leilões (para o teste).</summary>
        public Impostos Impostos => impostos;
        string confirmaImposto;
        Vector2 rolagemImpostos;
        float alturaImpostos = 600;

        static readonly Color VermelhoImposto = Hex(0xFF453A), LaranjaImposto = Hex(0xFF9F0A), VerdeImposto = Hex(0x30D158), AzulImposto = Hex(0x0A84FF);

        void AbrirImpostos()
        {
            impostos.Mensagem = null;
            confirmaImposto = null;
            rolagemImpostos = Vector2.zero;
            StartCoroutine(impostos.Atualizar(sessao));
        }

        /// <summary>A área rolável de uma das abas (Impostos ou Leilões), com a mensagem do último pedido embaixo.</summary>
        void RolarImpostos(Rect a, Func<Rect, float> desenhar)
        {
            var msg = impostos.Mensagem;
            var msgA = string.IsNullOrEmpty(msg) ? 0 : 46;
            var caixa = new Rect(a.x, a.y, a.width, a.height - msgA);
            var largura = a.width - 18;
            rolagemImpostos = GUI.BeginScrollView(caixa, rolagemImpostos, new Rect(0, 0, largura, alturaImpostos));
            var fim = desenhar(new Rect(0, 0, largura, 10000));
            alturaImpostos = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), msg, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        /// <summary>O botão de uma ação com valor: o primeiro toque arma e mostra o valor; o segundo faz.</summary>
        bool BotaoImposto(Rect r, string chave, string rotulo, decimal valor, bool pode)
        {
            var antes = GUI.enabled;
            var saldo = valor <= sessao.Thaler;
            var ok = pode && saldo && !impostos.Ocupado;
            GUI.enabled = ok;
            var armado = confirmaImposto == chave;
            var nome = !saldo ? $"Sem saldo · {Fazenda.Br(valor)}" : armado ? $"Confirmar · {Fazenda.Br(valor)}" : $"{rotulo} · {Fazenda.Br(valor)}";
            var clicou = GUI.Button(r, nome, new GUIStyle(ok ? botao : botaoCinza) { fontSize = 12 });
            GUI.enabled = antes;
            if (!clicou) return false;
            if (!armado)
            {
                confirmaImposto = chave;
                impostos.Mensagem = null;
                return false;
            }
            confirmaImposto = null;
            return true;
        }

        /// <summary>Volta ao mapa e mostra o lote, com a ficha aberta (como o "Ver no mapa" do app Fazenda).</summary>
        void VerLoteNoMapa(int lote)
        {
            var hud = FindAnyObjectByType<HudCidade>();
            if (!hud || lote < 0) return;
            Fechar();
            if (streetView) streetView.Sair();
            hud.MostrarLote(lote);
        }

        string CodigoLote(int lote) => cidade && lote >= 0 ? cidade.Codigo(lote) : $"lote {lote}";

        // ------------------------------------------------------------ Impostos

        void AbaImpostos(Rect a)
        {
            if (!(sessao && sessao.Logado))
            {
                GUI.Label(new Rect(a.x, a.y, a.width, 60), "Entre no jogo pela aba Jogo, no mapa, para ver os seus impostos.", mudo);
                return;
            }
            if (!impostos.Lido)
            {
                GUI.Label(new Rect(a.x, a.y, a.width, 20), "Lendo...", mudo);
                return;
            }
            RolarImpostos(a, DesenharImpostos);
        }

        float DesenharImpostos(Rect a)
        {
            var g = impostos;
            var y = a.y;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold };
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };

            // O resumo: o total devido e o botão de pagar tudo.
            var atraso = g.MaiorAtraso;
            var resumo = new Rect(a.x, y, a.width, g.Devido > 0 ? 118 : 70);
            GUI.Box(resumo, GUIContent.none, cartao);
            GUI.Label(new Rect(resumo.x + 12, resumo.y + 10, resumo.width - 24, 16), g.Devido > 0 ? "A PAGAR" : "SITUAÇÃO", new GUIStyle(mudo) { fontSize = 10, fontStyle = FontStyle.Bold });
            if (g.Devido > 0)
            {
                GUI.Label(new Rect(resumo.x + 12, resumo.y + 26, resumo.width - 24, 30), $"{Fazenda.Br(g.Devido)} THALER",
                    new GUIStyle(titulo) { fontSize = 22, normal = { textColor = atraso > 0 ? VermelhoImposto : Color.white } });
                GUI.Label(new Rect(resumo.x + 12, resumo.y + 56, resumo.width - 24, 16),
                    atraso > 0 ? $"A conta mais atrasada venceu há {atraso} dia(s)." : "Débito automático: o saldo paga sozinho.", pequeno);
                if (BotaoImposto(new Rect(resumo.x + 12, resumo.y + 80, resumo.width - 24, 28), "pagar", "Pagar tudo", g.Devido, true))
                    StartCoroutine(g.PagarTudo(sessao));
            }
            else
            {
                GUI.Label(new Rect(resumo.x + 12, resumo.y + 28, resumo.width - 24, 26), "Tudo em dia",
                    new GUIStyle(titulo) { fontSize = 18, normal = { textColor = VerdeImposto } });
            }
            y = resumo.yMax + 8;

            // Os avisos do atraso: o lote travado (90 dias) e o leilão (120 dias).
            if (atraso > 0)
            {
                var (aviso, cor) = atraso > Impostos.DiasLeilao
                    ? ("O lote está em leilão: pague a dívida antes do fim e o leilão é cancelado.", VermelhoImposto)
                    : atraso > Impostos.DiasBloqueio
                        ? ($"Lote travado (obra, reparo e venda parados). Com {Impostos.DiasLeilao} dias de atraso, vai a leilão.", LaranjaImposto)
                        : ($"Sem saldo, a conta ganha 10% de multa. Com {Impostos.DiasBloqueio} dias de atraso, o lote trava.", LaranjaImposto);
                var h = pequeno.CalcHeight(new GUIContent(aviso), a.width - 24) + 16;
                var ra = new Rect(a.x, y, a.width, h);
                GUI.Box(ra, GUIContent.none, cartao);
                GUI.Box(new Rect(ra.x, ra.y, 4, ra.height), GUIContent.none, Fatia(2, cor));
                GUI.Label(new Rect(ra.x + 12, ra.y + 8, ra.width - 24, h - 16), aviso, new GUIStyle(pequeno) { normal = { textColor = cor } });
                y = ra.yMax + 8;
            }

            // As contas.
            GUI.Label(new Rect(a.x, y, a.width, 20), "Contas", new GUIStyle(negrito) { fontSize = 15 });
            y += 24;
            if (g.Contas.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "Nenhuma conta ainda. Os impostos começam com o primeiro lote comprado.", pequeno);
                y += 44;
            }
            var mostradas = 0;
            foreach (var c in g.Contas)
            {
                if (!c.pendente && ++mostradas > 12) break; // das pagas, só as 12 mais novas
                // Três linhas: o nome; o valor e o selo; o lote, a data e o "Ver no mapa".
                var cc = new Rect(a.x, y, a.width, 80);
                GUI.Box(cc, GUIContent.none, cartao);
                GUI.Label(new Rect(cc.x + 12, cc.y + 8, cc.width - 24, 18), Impostos.Nome(c), new GUIStyle(negrito) { fontSize = 13 });
                var (selo, corSelo) = !c.pendente ? ("PAGA", VerdeImposto) : c.atraso > 0 ? ($"{c.atraso} D DE ATRASO", VermelhoImposto) : ("A VENCER", AzulImposto);
                Pilula(new Rect(cc.xMax - 116, cc.y + 30, 104, 18), selo, corSelo);
                var quando = !c.pendente && c.pagaEm is DateTime p ? $"paga em {p.ToLocalTime():dd/MM/yy}" : c.vence is DateTime v ? $"vence em {v.ToLocalTime():dd/MM/yy}" : "";
                var multa = c.multa > 0 ? $" (+{Fazenda.Br(c.multa)} de multa)" : "";
                GUI.Label(new Rect(cc.x + 12, cc.y + 30, cc.width - 140, 18), $"{Fazenda.Br(c.total)} THALER{multa}", new GUIStyle(texto) { fontSize = 12, clipping = TextClipping.Clip });
                GUI.Label(new Rect(cc.x + 12, cc.y + 54, cc.width - 110, 16), $"{CodigoLote(c.lote)}{(c.DeUnidade ? " · unidade" : "")} · {quando}", new GUIStyle(mudo) { fontSize = 10 });
                if (c.lote >= 0 && GUI.Button(new Rect(cc.xMax - 96, cc.y + 52, 84, 20), "Ver no mapa", new GUIStyle(azul) { fontSize = 11, alignment = TextAnchor.MiddleRight }))
                    VerLoteNoMapa(c.lote);
                y = cc.yMax + 6;
            }

            // As regras.
            y += 6;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Como funciona", new GUIStyle(negrito) { fontSize = 15 });
            y += 24;
            var regras = "• PT (lote vazio): 10 THALER × o número do mês, a cada 30 dias desde a compra. Para quando a obra começa.\n" +
                         "• IPTU: 180 THALER a cada 182 dias, no lote com imóvel pronto; nos prédios, por unidade, com o condomínio.\n" +
                         "• Débito automático: o saldo paga na hora. Sem saldo, 10% de multa, uma vez.\n" +
                         $"• {Impostos.DiasBloqueio} dias de atraso travam o lote; com {Impostos.DiasLeilao}, ele vai a leilão (aba Leilões). O imposto vai para a queima.";
            var hr = pequeno.CalcHeight(new GUIContent(regras), a.width - 24) + 18;
            GUI.Box(new Rect(a.x, y, a.width, hr), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 12, y + 9, a.width - 24, hr - 18), regras, pequeno);
            return y + hr + 10;
        }

        // ------------------------------------------------------------ Leilões

        void AbaLeiloes(Rect a)
        {
            if (!impostos.Lido)
            {
                GUI.Label(new Rect(a.x, a.y, a.width, 20), "Lendo...", mudo);
                return;
            }
            RolarImpostos(a, DesenharLeiloes);
        }

        float DesenharLeiloes(Rect a)
        {
            var g = impostos;
            var y = a.y;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold };
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            var logado = sessao && sessao.Logado;

            var intro = "Lotes com imposto vencido há mais de 120 dias vão a leilão, com o imóvel. O lance só é cobrado de quem vencer, no fim: a dívida vai para a queima e o resto para o antigo dono.";
            var hi = pequeno.CalcHeight(new GUIContent(intro), a.width) + 4;
            GUI.Label(new Rect(a.x, y, a.width, hi), intro, pequeno);
            y += hi + 8;
            if (g.Leiloes.Count == 0)
            {
                var vazio = new Rect(a.x, y, a.width, 60);
                GUI.Box(vazio, GUIContent.none, cartao);
                GUI.Label(new Rect(vazio.x + 12, vazio.y + 10, vazio.width - 24, 40), "Nenhum leilão aberto agora. Todo mundo está em dia.", new GUIStyle(texto) { fontSize = 13, wordWrap = true });
                return vazio.yMax + 8;
            }

            foreach (var l in g.Leiloes)
            {
                var cc = new Rect(a.x, y, a.width, logado && !l.seuLote ? 158 : 124);
                GUI.Box(cc, GUIContent.none, cartao);
                GUI.Label(new Rect(cc.x + 12, cc.y + 8, cc.width - 24, 18), CodigoLote(l.lote), new GUIStyle(negrito) { fontSize = 13 });
                if (l.seuLote) Pilula(new Rect(cc.xMax - 98, cc.y + 9, 86, 18), "SEU LOTE", LaranjaImposto);
                else if (l.voceLidera) Pilula(new Rect(cc.xMax - 98, cc.y + 9, 86, 18), "VOCÊ LIDERA", VerdeImposto);
                // Uma informação por linha, para caber na largura do celular.
                var linhas = $"Dívida: {Fazenda.Br(l.divida)} THALER\n" +
                             $"Maior lance: {(l.maior is decimal m ? Fazenda.Br(m) : "nenhum")} ({l.lances} lance{(l.lances == 1 ? "" : "s")})\n" +
                             $"Termina em {Impostos.Falta(l.fim)}{(l.fim is DateTime f ? $" ({f.ToLocalTime():dd/MM HH:mm})" : "")}";
                GUI.Label(new Rect(cc.x + 12, cc.y + 32, cc.width - 24, 56), linhas, new GUIStyle(texto) { fontSize = 12, wordWrap = false, clipping = TextClipping.Clip });
                if (l.lote >= 0 && GUI.Button(new Rect(cc.x + 12, cc.y + 94, 100, 20), "Ver no mapa", new GUIStyle(azul) { fontSize = 11, alignment = TextAnchor.MiddleLeft }))
                    VerLoteNoMapa(l.lote);
                if (l.seuLote)
                    GUI.Label(new Rect(cc.x + 12, cc.y + 112, cc.width - 24, 14), "Pague os impostos e o leilão cancela.", new GUIStyle(pequeno) { fontSize = 10 });
                else if (logado && l.voceLidera)
                    GUI.Label(new Rect(cc.x + 12, cc.y + 120, cc.width - 24, 28), "Seu lance lidera. Se alguém cobrir, você pode dar outro.", new GUIStyle(pequeno) { normal = { textColor = VerdeImposto } });
                else if (logado)
                {
                    // O mínimo ou 10% acima dele (em THALER inteiros), cada um com a sua confirmação.
                    var mais = Math.Ceiling(l.minimo * 1.1m);
                    var w = (cc.width - 30) / 2;
                    if (BotaoImposto(new Rect(cc.x + 12, cc.y + 120, w, 28), "min-" + l.id, "Mínimo", l.minimo, true))
                        StartCoroutine(g.DarLance(sessao, l, l.minimo));
                    if (BotaoImposto(new Rect(cc.x + 18 + w, cc.y + 120, w, 28), "mais-" + l.id, "+10%", mais, true))
                        StartCoroutine(g.DarLance(sessao, l, mais));
                }
                y = cc.yMax + 8;
            }
            if (!logado) GUI.Label(new Rect(a.x, y, a.width, 34), "Entre no jogo pela aba Jogo, no mapa, para dar lances.", pequeno);
            return y + 40;
        }
    }
}
