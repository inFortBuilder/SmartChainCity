// O app Lazer no celular (a outra parte do Celular), com os dados do Lazer (Lazer.cs, E3.3):
// - como o avatar está (felicidade e energia) e por que não pode, quando não pode;
// - No parque: skate e basquete, de graça;
// - Academias e galerias: os negócios de jogadores, com a entrada, "Como chegar" (o GPS do app Mapas) e o botão de
//   treinar ou visitar. A entrada pede dois toques; no próprio negócio e no parque, um só.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS). O avatar não precisa estar no lugar, como no mapa web.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Lazer lazer = new Lazer();
        /// <summary>O estado do app Lazer (para o teste).</summary>
        public Lazer Lazer => lazer;
        string confirmaLazer;
        Vector2 rolagemLazer;
        float alturaLazer = 600;

        void AbrirLazer()
        {
            lazer.Mensagem = null;
            confirmaLazer = null;
            rolagemLazer = Vector2.zero;
            StartCoroutine(lazer.Atualizar(sessao));
        }

        void LazerApp(Rect a)
        {
            var y = Cabecalho(a, "Lazer");
            if (!Logado(a, ref y)) return;
            if (!lazer.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), sessao.TemAvatar ? "Lendo..." : "Crie o seu avatar para se divertir na cidade.", mudo);
                return;
            }
            var msgA = string.IsNullOrEmpty(lazer.Mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemLazer = GUI.BeginScrollView(caixa, rolagemLazer, new Rect(0, 0, largura, alturaLazer));
            alturaLazer = Mathf.Max(DesenharLazer(new Rect(0, 0, largura, 10000)), caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), lazer.Mensagem, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        float DesenharLazer(Rect a)
        {
            var g = lazer;
            var y = a.y;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 };
            var secao = new GUIStyle(negrito) { fontSize = 15 };
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };

            // Como o avatar está.
            var c = new Rect(a.x, y, a.width, g.Pode ? 74 : 108);
            GUI.Box(c, GUIContent.none, cartao);
            var w = (c.width - 40) / 2;
            void Medida(float x, string nome, int v, Color cor)
            {
                GUI.Label(new Rect(x, c.y + 10, w, 16), nome, new GUIStyle(mudo) { fontSize = 11 });
                GUI.Label(new Rect(x, c.y + 24, w, 24), $"{v}/10", new GUIStyle(negrito) { fontSize = 17 });
                Barra(new Rect(x, c.y + 54, w, 6), v / 10f, cor);
            }
            Medida(c.x + 14, "Felicidade", g.Felicidade, VerdeImposto);
            Medida(c.x + 26 + w, "Energia", g.Energia, g.Energia < 2 ? VermelhoImposto : AzulImposto);
            if (!g.Pode)
            {
                var porque = g.Energia < 2 ? "Lazer precisa de 2 de energia: durma ou coma antes." : "O avatar não pode agora: está trabalhando, na escola, dormindo, com sono ou internado.";
                GUI.Label(new Rect(c.x + 14, c.y + 68, c.width - 28, 34), porque, new GUIStyle(pequeno) { normal = { textColor = LaranjaImposto } });
            }
            y = c.yMax + 10;

            GUI.Label(new Rect(a.x, y, a.width, 20), "No parque", secao);
            y += 24;
            foreach (var at in g.Atividades)
                if (at.lugar == "parque") y = CartaoLazer(a, y, at, null, negrito, pequeno);

            y += 4;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Academias e galerias", secao);
            y += 24;
            var mostrados = 0;
            if (g.NegociosLigados)
                foreach (var n in g.Negocios)
                {
                    var at = g.Achar(n.atividade);
                    if (at == null) continue;
                    if (++mostrados > 20) break;
                    y = CartaoLazer(a, y, at, n, negrito, pequeno);
                }
            if (mostrados == 0)
            {
                var vazio = g.NegociosLigados ? "Nenhuma ainda. Num lote comercial ou misto seu, construa uma no app Casa, aba Imóveis." : "As academias e galerias estão fora do ar agora.";
                var h = pequeno.CalcHeight(new GUIContent(vazio), a.width - 28) + 20;
                GUI.Box(new Rect(a.x, y, a.width, h), GUIContent.none, cartao);
                GUI.Label(new Rect(a.x + 14, y + 10, a.width - 28, h - 20), vazio, pequeno);
                y += h + 8;
            }

            var regras = $"• Cada atividade, uma vez a cada {g.IntervaloHoras} h.\n" +
                         $"• A entrada vai {g.ParteDoDono}% para o dono do negócio; o resto vai para a queima.\n" +
                         "• No seu próprio negócio, a entrada é de graça.";
            var hr = pequeno.CalcHeight(new GUIContent(regras), a.width - 28) + 18;
            GUI.Box(new Rect(a.x, y, a.width, hr), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 9, a.width - 28, hr - 18), regras, pequeno);
            return y + hr + 10;
        }

        /// <summary>Uma atividade: no parque (n null) ou num negócio, com o lugar, o efeito e o botão.</summary>
        float CartaoLazer(Rect a, float y, Lazer.Atividade at, Lazer.Negocio n, GUIStyle negrito, GUIStyle pequeno)
        {
            var g = lazer;
            var c = new Rect(a.x, y, a.width, n == null ? 82 : 102);
            GUI.Box(c, GUIContent.none, cartao);
            var x = c.x + 14;
            var w = c.width - 28;
            var cy = c.y + 8;
            GUI.Label(new Rect(x, cy, w - 74, 18), n == null ? at.rotulo : n.rotulo, negrito);
            var preco = n == null ? "Grátis" : n.meu ? "Seu" : Fazenda.Br(n.entrada);
            GUI.Label(new Rect(c.xMax - 88, cy, 74, 18), preco, new GUIStyle(valor) { fontSize = 12 });
            cy += 20;
            if (n != null)
            {
                GUI.Label(new Rect(x, cy, w - 90, 16), n.codigoLote, pequeno);
                if (cidade && n.lote >= 0 && GUI.Button(new Rect(c.xMax - 104, cy - 2, 90, 20), "Como chegar", new GUIStyle(azul) { fontSize = 11, alignment = TextAnchor.MiddleRight })) IrAoLote(n.lote, n.rotulo);
                cy += 20;
            }
            GUI.Label(new Rect(x, cy, w, 16), Efeito(at), new GUIStyle(pequeno) { normal = { textColor = VerdeImposto } });
            cy += 20;

            var chave = n == null ? at.codigo : n.id;
            var paga = n?.Paga ?? 0;
            var saldo = paga <= sessao.Thaler;
            var aberto = n == null || n.aberto;
            var pode = g.Pode && at.Livre && aberto && saldo && !g.Ocupado;
            var fazer = at.codigo switch { "academia" => "Treinar", "galeria" => "Visitar", _ => "Praticar" };
            var rotulo = !aberto ? (n.fase == "building" ? "Em obra" : "Fechado para reforma")
                : !at.Livre ? $"De novo em {Impostos.Falta(at.liberaEm)}"
                : !saldo ? "Saldo de THALER insuficiente"
                : confirmaLazer == chave ? $"Confirmar · {Fazenda.Br(paga)}"
                : paga > 0 ? $"{fazer} · {Fazenda.Br(paga)}" : fazer;
            var antes = GUI.enabled;
            GUI.enabled = antes && pode;
            if (GUI.Button(new Rect(x, cy, w, 26), rotulo, new GUIStyle(pode ? botao : botaoCinza) { fontSize = 12 }))
            {
                if (paga > 0 && confirmaLazer != chave) confirmaLazer = chave;
                else
                {
                    confirmaLazer = null;
                    StartCoroutine(g.Fazer(sessao, at, n));
                }
            }
            GUI.enabled = antes;
            return c.yMax + 8;
        }

        /// <summary>O efeito em palavras: "+ felicidade, + saúde · − energia" (o servidor só mostra a direção).</summary>
        static string Efeito(Lazer.Atividade a)
        {
            var sobe = new List<string>();
            if (a.felicidade > 0) sobe.Add("felicidade");
            if (a.saude > 0) sobe.Add("saúde");
            if (a.educacao > 0) sobe.Add("educação");
            return (sobe.Count > 0 ? "+ " + string.Join(" e ", sobe) : "") + (a.energia < 0 ? " · − energia" : "");
        }

        /// <summary>Marca o lote como destino do GPS e abre o app Mapas.</summary>
        void IrAoLote(int lote, string nome)
        {
            var p = CidadePittsburg.ParaWeb(cidade.CentroDoLote(lote));
            destino = new Lugares.Lugar { id = "lote-" + lote, rotulo = nome, x = p.x, z = p.y };
            rota = null;
            seguindo = false;
            proximoCalculo = 0;
            Abrir("mapas");
        }
    }
}
