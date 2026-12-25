// O app Escola no celular (a outra parte do Celular), com os dados da Escola (Escola.cs, E3.2):
// - a educação do avatar: de 0 a 100, com os marcos dos graus, e o quanto ela multiplica o turno;
// - a aula do dia;
// - a troca de profissão: as da mesma raridade, com o THALER por dia. Durante a troca, só o tempo que falta.
// As duas pedem dois toques, porque custam THALER.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS). O avatar não precisa estar na escola, como no mapa web.
using System;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Escola escola = new Escola();
        /// <summary>O estado do app Escola (para o teste).</summary>
        public Escola Escola => escola;
        string confirmaEscola; // "aula" ou o código da profissão
        Vector2 rolagemEscola;
        float alturaEscola = 600;

        void AbrirEscola()
        {
            escola.Mensagem = null;
            confirmaEscola = null;
            rolagemEscola = Vector2.zero;
            StartCoroutine(escola.Atualizar(sessao));
        }

        void EscolaApp(Rect a)
        {
            var y = Cabecalho(a, "Escola");
            if (!Logado(a, ref y)) return;
            if (!escola.Lido || !escola.TemCatalogo)
            {
                var aviso = !sessao.TemAvatar ? "Crie o seu avatar para ir à escola." : !escola.Lido ? "Lendo..." : escola.Mensagem ?? "A escola não respondeu agora.";
                GUI.Label(new Rect(a.x, y, a.width, 60), aviso, new GUIStyle(mudo) { wordWrap = true });
                return;
            }
            var msgA = string.IsNullOrEmpty(escola.Mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemEscola = GUI.BeginScrollView(caixa, rolagemEscola, new Rect(0, 0, largura, alturaEscola));
            alturaEscola = Mathf.Max(DesenharEscola(new Rect(0, 0, largura, 10000)), caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), escola.Mensagem, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        float DesenharEscola(Rect a)
        {
            var e = escola;
            var y = a.y;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 };
            var secao = new GUIStyle(negrito) { fontSize = 15 };
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            var w = a.width - 28;

            // A educação, com um risco em cada marco de grau.
            var c = new Rect(a.x, y, a.width, 98);
            var x = c.x + 14;
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(x, c.y + 8, w, 16), "Educação", new GUIStyle(mudo) { fontSize = 11 });
            GUI.Label(new Rect(x, c.y + 22, w, 26), $"{e.Educacao}/100", new GUIStyle(negrito) { fontSize = 19 });
            GUI.Label(new Rect(x, c.y + 24, w, 22), $"Grau {e.Grau}", new GUIStyle(valor) { fontSize = 14 });
            var barra = new Rect(x, c.y + 54, w, 6);
            Barra(barra, e.Educacao / 100f, AzulImposto);
            foreach (var m in e.Marcos)
                if (m < 100) GUI.DrawTexture(new Rect(barra.x + barra.width * m / 100f - 1, barra.y - 2, 2, 10), Texture2D.whiteTexture);
            GUI.Label(new Rect(x, c.y + 66, w, 16), $"Turno ×{e.Multiplicador.ToString("0.##", Servicos.Formato.Br)}" +
                (e.ProximoGrau is int pg ? $" · grau {e.Grau + 1} com {pg}" : " · no máximo"), pequeno);
            y = c.yMax + 12;

            if (e.Trocando)
            {
                var t = $"Estudando para ser {e.TrocaRotulo}";
                var quebra = new GUIStyle(negrito) { wordWrap = true };
                var ht = quebra.CalcHeight(new GUIContent(t), w);
                const string nota = "Até lá, o avatar não trabalha nem assiste aula. A nova profissão vale no fim.";
                var hn = pequeno.CalcHeight(new GUIContent(nota), w);
                c = new Rect(a.x, y, a.width, ht + hn + 60);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(x, c.y + 10, w, ht), t, quebra);
                GUI.Label(new Rect(x, c.y + 14 + ht, w, 26), "Falta " + Impostos.Falta(e.TrocaAte), new GUIStyle(negrito) { fontSize = 17, normal = { textColor = LaranjaImposto } });
                GUI.Label(new Rect(x, c.y + 46 + ht, w, hn), nota, pequeno);
                return c.yMax + 10;
            }

            // A aula do dia.
            GUI.Label(new Rect(a.x, y, a.width, 20), "Aula do dia", secao);
            y += 24;
            c = new Rect(a.x, y, a.width, 68);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(x, c.y + 8, w, 16), $"+{e.GanhoAula} de educação · −{e.EnergiaAula} de energia", new GUIStyle(pequeno) { normal = { textColor = VerdeImposto } });
            var porque = e.Internado ? "Internado no hospital"
                : e.Educacao >= 100 ? "Educação no máximo"
                : e.AulaFeita ? $"Feita. Próxima em {Impostos.Falta(DateTime.UtcNow.Date.AddDays(1))}"
                : e.Energia < e.EnergiaAula ? $"Precisa de {e.EnergiaAula} de energia"
                : e.PrecoAula > sessao.Thaler ? "Saldo de THALER insuficiente" : null;
            if (BotaoEscola(new Rect(x, c.y + 32, w, 26), "aula", "Assistir", e.PrecoAula, porque)) StartCoroutine(e.Aula(sessao));
            y = c.yMax + 12;

            // A troca de profissão.
            var opcoes = e.Opcoes();
            if (opcoes.Count == 0) return y;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Trocar de profissão", secao);
            y += 24;
            var regras = $"Hoje: {e.EmpregoRotulo}.\nSão {e.DiasTroca} dias de escola sem trabalhar, por {Fazenda.Br(e.PrecoTroca)} THALER, com mais felicidade nos 2 primeiros. A educação continua. Só profissões da mesma raridade.";
            var hr = pequeno.CalcHeight(new GUIContent(regras), w) + 18;
            GUI.Box(new Rect(a.x, y, a.width, hr), GUIContent.none, cartao);
            GUI.Label(new Rect(x, y + 9, w, hr - 18), regras, pequeno);
            y += hr + 8;
            var semTroca = e.Internado ? "Internado no hospital" : e.PrecoTroca > sessao.Thaler ? "Saldo de THALER insuficiente" : null;
            foreach (var p in opcoes)
            {
                var nome = new GUIStyle(negrito) { wordWrap = true };
                var hp = nome.CalcHeight(new GUIContent(p.rotulo), w);
                c = new Rect(a.x, y, a.width, hp + 66);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(x, c.y + 8, w, hp), p.rotulo, nome);
                GUI.Label(new Rect(x, c.y + 9 + hp, w, 16), $"{p.porDia.ToString("0.##", Servicos.Formato.Br)} THALER por dia", pequeno);
                if (BotaoEscola(new Rect(x, c.y + 30 + hp, w, 26), p.codigo, "Matricular", e.PrecoTroca, semTroca)) StartCoroutine(e.Trocar(sessao, p));
                y = c.yMax + 8;
            }
            return y + 4;
        }

        /// <summary>O botão de dois toques da escola. `porque`: o motivo de estar desligado, ou null. True no segundo toque.</summary>
        bool BotaoEscola(Rect r, string chave, string acao, decimal preco, string porque)
        {
            var pode = porque == null && !escola.Ocupado;
            var rotulo = porque ?? (confirmaEscola == chave ? $"Confirmar · {Fazenda.Br(preco)}" : $"{acao} · {Fazenda.Br(preco)}");
            var antes = GUI.enabled;
            GUI.enabled = antes && pode;
            var tocou = GUI.Button(r, rotulo, new GUIStyle(pode ? botao : botaoCinza) { fontSize = 12 });
            GUI.enabled = antes;
            if (!tocou) return false;
            var confirmado = confirmaEscola == chave;
            confirmaEscola = confirmado ? null : chave;
            return confirmado;
        }
    }
}
