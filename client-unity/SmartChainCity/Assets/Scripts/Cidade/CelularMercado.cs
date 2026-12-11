// O app Mercado no celular (a outra parte do Celular): comer e a despensa. Os dados vêm do Mercado.
// - Comprar: os alimentos por grupo (grãos e legumes, frutas, proteínas e lanches), com a energia e a saúde de cada um;
//   o primeiro toque escolhe, o segundo come na hora (uma unidade) ou leva o pacote para a despensa.
// - Despensa: o que está guardado, com comer (cru, de graça) e cozinhar (fogão ou micro-ondas e moradia regular).
// Em cima, a alimentação, a energia e a saúde do avatar e, durante a compra, até quando ele fica no mercado.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS, como o app Casa): título grande, abas, cartões e botões azuis.
using System.Linq;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Mercado mercado = new Mercado();
        /// <summary>O estado do app Mercado (o mercado na cidade pode usar o mesmo).</summary>
        public Mercado Mercado => mercado;
        string abaMercado = "comprar", escolhaMercado;
        Vector2 rolagemMercado;
        float alturaMercado = 600;

        static readonly Color VerdeMercado = Hex(0x30D158), LaranjaMercado = Hex(0xFF9F0A), VermelhoMercado = Hex(0xFF453A);

        void AbrirMercado()
        {
            mercado.Mensagem = null;
            escolhaMercado = null;
            rolagemMercado = Vector2.zero;
            StartCoroutine(mercado.Atualizar(sessao));
        }

        void MercadoApp(Rect a)
        {
            var y = Cabecalho(a, "Mercado");
            if (!Logado(a, ref y)) return;
            var m = mercado;
            if (!m.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return;
            }

            var abas = new[] { ("comprar", "Comprar"), ("despensa", $"Despensa ({m.NaDespensa})") };
            var la = a.width / abas.Length;
            for (var i = 0; i < abas.Length; i++)
            {
                var (id, nome) = abas[i];
                var cor = GUI.color;
                GUI.color = abaMercado == id ? Color.white : new Color(1, 1, 1, 0.55f);
                if (GUI.Button(new Rect(a.x + i * la, y, la, 24), nome, new GUIStyle(texto) { alignment = TextAnchor.MiddleCenter, fontStyle = abaMercado == id ? FontStyle.Bold : FontStyle.Normal }))
                {
                    abaMercado = id;
                    rolagemMercado = Vector2.zero;
                    m.Mensagem = null;
                    escolhaMercado = null;
                }
                GUI.color = cor;
            }
            GUI.Box(new Rect(a.x + (abaMercado == "despensa" ? 1 : 0) * la + 8, y + 24, la - 16, 2), GUIContent.none, barraCheia);
            y += 32;

            var msgA = string.IsNullOrEmpty(m.Mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemMercado = GUI.BeginScrollView(caixa, rolagemMercado, new Rect(0, 0, largura, alturaMercado));
            var r = new Rect(0, 0, largura, 10000);
            var fim = MercadoSituacao(r);
            fim = abaMercado == "despensa" ? MercadoDespensa(new Rect(0, fim, largura, 10000)) : MercadoComprar(new Rect(0, fim, largura, 10000));
            alturaMercado = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), m.Mensagem, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        /// <summary>A alimentação, a energia e a saúde, com o aviso de fome e o "no mercado até".</summary>
        float MercadoSituacao(Rect a)
        {
            var m = mercado;
            var c = new Rect(a.x, a.y, a.width, m.NoMercado ? 104 : 86);
            GUI.Box(c, GUIContent.none, cartao);
            var col = (c.width - 28) / 3;
            var itens = new[] { ("Alimentação", m.Alimentacao), ("Energia", m.Energia), ("Saúde", m.Saude) };
            for (var i = 0; i < itens.Length; i++)
            {
                var (nome, v) = itens[i];
                var x = c.x + 14 + i * col;
                GUI.Label(new Rect(x, c.y + 8, col - 6, 16), nome, new GUIStyle(mudo) { fontSize = 11 });
                GUI.Label(new Rect(x, c.y + 24, col - 6, 22), $"{v}/{Mercado.Maximo}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 16,
                    normal = { textColor = v <= 3 ? VermelhoMercado : v <= 6 ? LaranjaMercado : Color.white } });
                GUI.Box(new Rect(x, c.y + 48, col - 10, 4), GUIContent.none, barraFundo);
                GUI.Box(new Rect(x, c.y + 48, (col - 10) * Mathf.Clamp01(v / (float)Mercado.Maximo), 4), GUIContent.none, barraCheia);
            }
            var aviso = m.Internado ? "Internado: sem mercado por enquanto."
                : m.Satisfeito ? "Satisfeito: só dá para abastecer a despensa."
                : m.Alimentacao <= 3 ? "Com fome: assim o turno não rende."
                : $"Cada refeição dá +{m.PontosPorRefeicao} de alimentação.";
            GUI.Label(new Rect(c.x + 14, c.y + 60, c.width - 28, 18), aviso, new GUIStyle(mudo) { fontSize = 11, normal = { textColor = m.Alimentacao <= 3 && !m.Satisfeito ? LaranjaMercado : mudo.normal.textColor } });
            if (m.NoMercado)
                GUI.Label(new Rect(c.x + 14, c.y + 80, c.width - 28, 18), $"No mercado até {m.NoMercadoAte?.ToLocalTime():HH:mm} (sem turno até lá)", new GUIStyle(texto) { fontSize = 11, normal = { textColor = LaranjaMercado } });
            return a.y + c.height + 10;
        }

        float MercadoComprar(Rect a)
        {
            var m = mercado;
            var y = a.y;
            GUI.Label(new Rect(a.x, y, a.width, 32), $"A compra leva {m.MinutosBase:0} min mais {m.SegundosPorUnidade:0} s por unidade. Despensa: {m.NaDespensa}/{m.Capacidade}.",
                new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
            y += 34;
            foreach (var grupo in m.Alimentos.GroupBy(f => f.grupo))
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), Mercado.NomeGrupo(grupo.Key), new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                y += 24;
                foreach (var f in grupo) y = CartaoAlimento(a, y, f);
            }
            if (m.Alimentos.Any(f => f.provisorio))
            {
                GUI.Label(new Rect(a.x, y, a.width, 30), "Preços provisórios, à espera do game designer.", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
                y += 30;
            }
            return y + 8;
        }

        /// <summary>Um alimento: o primeiro toque escolhe; depois, comer agora ou levar o pacote.</summary>
        float CartaoAlimento(Rect a, float y, Mercado.Alimento f)
        {
            var m = mercado;
            var sel = escolhaMercado == f.codigo;
            var c = new Rect(a.x, y, a.width, sel ? 92 : 52);
            GUI.Box(c, GUIContent.none, cartao);
            if (GUI.Button(new Rect(c.x, c.y, c.width, 52), GUIContent.none, GUIStyle.none)) escolhaMercado = sel ? null : f.codigo;
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 110, 20), f.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 110, 18), Efeito(f), new GUIStyle(mudo) { fontSize = 10 });
            GUI.Label(new Rect(c.xMax - 100, c.y + 10, 86, 18), $"{f.preco.ToString("N2", Formato.Br)}/un.", new GUIStyle(valor) { fontSize = 12 });
            if (m.NaDespensa > 0 && m.Despensa.TryGetValue(f.codigo, out var tem))
                GUI.Label(new Rect(c.xMax - 100, c.y + 28, 86, 16), $"{tem} guardado(s)", new GUIStyle(mudo) { fontSize = 10, alignment = TextAnchor.UpperRight });
            if (sel)
            {
                var antes = GUI.enabled;
                var lb = (c.width - 28) / 2;
                var podeComer = !m.Ocupado && !m.Satisfeito && !m.Internado && f.preco <= sessao.Thaler;
                GUI.enabled = podeComer;
                if (GUI.Button(new Rect(c.x + 10, c.y + 56, lb, 28), m.Satisfeito ? "Satisfeito" : $"Comer · {f.preco.ToString("N2", Formato.Br)}", podeComer ? botao : botaoCinza))
                {
                    escolhaMercado = null;
                    StartCoroutine(m.Comer(sessao, f));
                }
                var cabe = m.NaDespensa + f.pacote <= m.Capacidade;
                var podeLevar = !m.Ocupado && !m.Internado && cabe && f.precoPacote <= sessao.Thaler;
                GUI.enabled = podeLevar;
                if (GUI.Button(new Rect(c.x + 18 + lb, c.y + 56, lb, 28), cabe ? $"{f.pacote} un. · {f.precoPacote.ToString("N2", Formato.Br)}" : "Despensa cheia", podeLevar ? botao : botaoCinza))
                {
                    escolhaMercado = null;
                    StartCoroutine(m.Abastecer(sessao, f));
                }
                GUI.enabled = antes;
            }
            return y + c.height + 8;
        }

        float MercadoDespensa(Rect a)
        {
            var m = mercado;
            var y = a.y;
            var onde = !m.ComMoradia ? "sem moradia regular" : m.Geladeira ? "com moradia e geladeira" : "com moradia regular";
            GUI.Label(new Rect(a.x, y, a.width, 32), $"{m.NaDespensa} de {m.Capacidade} unidades ({onde}). Comer da despensa não cobra de novo.",
                new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
            y += 34;
            if (m.NaDespensa == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "A despensa está vazia: compre um pacote na aba Comprar.", new GUIStyle(texto) { fontSize = 12, wordWrap = true });
                return y + 48;
            }
            var cozinha = m.Cozinha == "fogao" ? "fogão" : m.Cozinha == "micro_ondas" ? "micro-ondas" : null;
            foreach (var (codigo, unidades) in m.Despensa.OrderBy(p => m.Achar(p.Key)?.rotulo ?? p.Key))
            {
                var f = m.Achar(codigo) ?? new Mercado.Alimento { codigo = codigo, rotulo = codigo };
                var c = new Rect(a.x, y, a.width, 88);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 100, 20), f.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 100, 18), Efeito(f), new GUIStyle(mudo) { fontSize = 10 });
                GUI.Label(new Rect(c.xMax - 90, c.y + 10, 76, 18), $"{unidades} un.", new GUIStyle(valor) { fontSize = 13 });
                var lb = (c.width - 28) / 2;
                var antes = GUI.enabled;
                var podeComer = !m.Ocupado && !m.Satisfeito && !m.Internado;
                GUI.enabled = podeComer;
                if (GUI.Button(new Rect(c.x + 10, c.y + 52, lb, 28), m.Satisfeito ? "Satisfeito" : "Comer", podeComer ? botao : botaoCinza)) StartCoroutine(m.ComerDaDespensa(sessao, f));
                var podeCozinhar = podeComer && cozinha != null && m.ComMoradia;
                GUI.enabled = podeCozinhar;
                if (GUI.Button(new Rect(c.x + 18 + lb, c.y + 52, lb, 28), cozinha == null ? "Sem fogão" : !m.ComMoradia ? "Sem moradia" : $"Cozinhar ({cozinha})", podeCozinhar ? botao : botaoCinza))
                    StartCoroutine(m.Cozinhar(sessao, f));
                GUI.enabled = antes;
                y += c.height + 8;
            }
            if (cozinha == null)
            {
                GUI.Label(new Rect(a.x, y, a.width, 30), "Cozinhar rende mais e não dá dor de barriga: fogão ou micro-ondas na Loja.", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
                y += 30;
            }
            return y + 8;
        }

        static string Efeito(Mercado.Alimento f)
        {
            string S(int n) => n > 0 ? $"+{n}" : n.ToString();
            return $"Energia {S(f.energia)} · saúde {S(f.saude)}";
        }
    }
}
