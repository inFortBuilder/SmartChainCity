// O app Carro no celular (a outra parte do Celular): os carros da conta, a agência e as corridas (E3.5). Os dados vêm da
// Garagem (Garagem.cs); o carro na rua, do CarroJogador.
// - Meus carros: o carro na rua (dirigindo ou estacionado) e "Chamar meu carro"; cada carro da conta com a situação, os
//   atributos de agora (caem com a idade), o valor e a recompra, e as ações que valem para ele: correr, revisão, IPVA,
//   oficina e vender para a agência.
// - Agência: a autoescola (sem habilitação, ninguém dirige nem corre) e os modelos, para comprar ou alugar por 3 dias.
// - Corridas: as regras (até 3 por dia, gasolina, prêmios dos 3 primeiros) e as últimas corridas da conta.
// Tudo que cobra ou não volta atrás pede dois toques: o primeiro mostra o valor, o segundo confirma.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS, como os apps Fazenda e Eventos). Os valores (revisão e
// oficina) são os do catálogo do game-core; o servidor cobra o que ele calcula.
using System.Collections;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Garagem garagem = new Garagem();
        /// <summary>O estado do app Carro.</summary>
        public Garagem Garagem => garagem;
        string abaCarro = "meus", confirmaCarro;
        Vector2 rolagemCarro;
        float alturaCarro = 600;

        static readonly Color VerdeCarro = Hex(0x30D158), AmareloCarro = Hex(0xFFD60A), VermelhoCarro = Hex(0xFF453A);

        void AbrirCarro()
        {
            garagem.Mensagem = null;
            confirmaCarro = null;
            rolagemCarro = Vector2.zero;
            if (carroJogador) carroJogador.Atualizar();
            StartCoroutine(garagem.Atualizar(sessao));
        }

        void CarroApp(Rect a)
        {
            var y = Cabecalho(a, "Carro");
            if (!Logado(a, ref y)) return;
            var g = garagem;
            if (!g.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return;
            }
            var abas = new[] { ("meus", "Meus carros"), ("agencia", "Agência"), ("corridas", "Corridas") };
            var la = a.width / abas.Length;
            for (var i = 0; i < abas.Length; i++)
            {
                var (id, nome) = abas[i];
                var cor = GUI.color;
                GUI.color = abaCarro == id ? Color.white : new Color(1, 1, 1, 0.55f);
                if (GUI.Button(new Rect(a.x + i * la, y, la, 24), nome, new GUIStyle(texto) { alignment = TextAnchor.MiddleCenter, fontStyle = abaCarro == id ? FontStyle.Bold : FontStyle.Normal }))
                {
                    abaCarro = id;
                    rolagemCarro = Vector2.zero;
                    g.Mensagem = null;
                    confirmaCarro = null;
                }
                GUI.color = cor;
            }
            var ia = System.Array.FindIndex(abas, x => x.Item1 == abaCarro);
            GUI.Box(new Rect(a.x + ia * la + 8, y + 24, la - 16, 2), GUIContent.none, barraCheia);
            y += 32;

            var mensagem = !string.IsNullOrEmpty(g.Mensagem) ? g.Mensagem : abaCarro == "meus" && carroJogador && g.Carros.Count > 0 ? carroJogador.Mensagem : null;
            var msgA = string.IsNullOrEmpty(mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemCarro = GUI.BeginScrollView(caixa, rolagemCarro, new Rect(0, 0, largura, alturaCarro));
            var r = new Rect(0, 0, largura, 10000);
            var fim = abaCarro == "agencia" ? Agencia(r) : abaCarro == "corridas" ? Corridas(r) : MeusCarros(r);
            alturaCarro = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), mensagem, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        /// <summary>O botão de uma ação: com `preco` (ou `confirmar`), o primeiro toque arma e mostra o valor; o segundo faz.</summary>
        bool BotaoCarro(Rect r, string chave, string rotulo, decimal? preco, bool pode, bool confirmar = false, bool curto = false)
        {
            var antes = GUI.enabled;
            var saldo = !preco.HasValue || preco.Value <= sessao.Thaler;
            var ok = pode && saldo && !garagem.Ocupado;
            GUI.enabled = ok;
            var armado = confirmaCarro == chave;
            var precisa = preco.HasValue || confirmar;
            var nome = !pode || !preco.HasValue ? (armado ? (curto ? "Confirmar" : $"Confirmar: {rotulo.ToLowerInvariant()}") : rotulo)
                : !saldo ? (curto ? "Sem saldo" : $"Sem saldo · {Fazenda.Br(preco.Value)}")
                : armado ? (curto ? "Confirmar" : $"Confirmar · {Fazenda.Br(preco.Value)}")
                : curto ? rotulo : $"{rotulo} · {Fazenda.Br(preco.Value)}";
            var clicou = GUI.Button(r, nome, new GUIStyle(ok ? botao : botaoCinza) { fontSize = 12 });
            GUI.enabled = antes;
            if (!clicou) return false;
            if (precisa && !armado)
            {
                confirmaCarro = chave;
                garagem.Mensagem = null;
                return false;
            }
            confirmaCarro = null;
            return true;
        }

        /// <summary>Faz o pedido e, no fim, relê os carros do CarroJogador (o "Chamar" usa a lista dele).</summary>
        void FazerCarro(IEnumerator pedido) => StartCoroutine(DepoisDoCarro(pedido));

        IEnumerator DepoisDoCarro(IEnumerator pedido)
        {
            yield return pedido;
            if (carroJogador) carroJogador.Atualizar();
        }

        float MeusCarros(Rect a)
        {
            var g = garagem;
            var y = a.y;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold };
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };

            // O carro na rua.
            var c = carroJogador;
            if (c && (c.Dirigindo || c.Estacionado))
            {
                var rr = new Rect(a.x, y, a.width, 52);
                GUI.Box(rr, GUIContent.none, cartao);
                GUI.Label(new Rect(rr.x + 14, rr.y + 6, rr.width - 28, 20), c.Atual?.rotulo ?? "Meu carro", negrito);
                GUI.Label(new Rect(rr.x + 14, rr.y + 27, rr.width - 28, 20), c.Dirigindo ? $"Dirigindo · {Mathf.Abs(c.Velocidade) * 3.6f:0} km/h" : "Estacionado: chegue perto e aperte E", mudo);
                y += 58;
            }
            if (c && g.Carros.Count > 0)
            {
                GUI.enabled = !c.Ocupado && !c.Dirigindo;
                if (GUI.Button(new Rect(a.x, y, a.width, 34), c.Estacionado ? "Chamar de novo" : "Chamar meu carro", botao)) c.Chamar();
                GUI.enabled = true;
                y += 42;
            }

            if (g.Carros.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "A conta não tem carro. Compre ou alugue na aba Agência (antes, a autoescola).", pequeno);
                return y + 44;
            }

            foreach (var v in g.Carros)
            {
                var acoes = 0;
                var podeCorrer = v.estado == "ok";
                var podeRevisao = v.estado == "ok" && !v.Alugado && v.revisaoAte == null;
                var podeIpva = v.ipvaPagavel || v.estado == "suspended";
                var podeOficina = v.estado == "broken";
                var podeVender = !v.Alugado && v.recompra.HasValue && v.estado != "suspended";
                acoes += podeCorrer ? 1 : 0;
                acoes += podeRevisao ? 1 : 0;
                acoes += podeIpva ? 1 : 0;
                acoes += podeOficina ? 1 : 0;
                acoes += podeVender ? 1 : 0;
                var altura = 98 + acoes * 36;
                var cartaoR = new Rect(a.x, y, a.width, altura);
                GUI.Box(cartaoR, GUIContent.none, cartao);
                var x = cartaoR.x + 14;
                var w = cartaoR.width - 28;
                GUI.Label(new Rect(x, cartaoR.y + 8, w, 20), v.rotulo + (v.Alugado ? " (alugado)" : ""), new GUIStyle(negrito) { fontSize = 15 });
                var antes = GUI.color;
                GUI.color = v.estado == "ok" ? VerdeCarro : v.estado == "repairing" || v.estado == "pending" ? AmareloCarro : VermelhoCarro;
                GUI.Label(new Rect(x, cartaoR.y + 30, w, 18), Garagem.Situacao(v), new GUIStyle(texto) { fontSize = 12 });
                GUI.color = antes;
                GUI.Label(new Rect(x, cartaoR.y + 48, w, 18), $"Vel. {v.velocidade} · força {v.forca} · estado {v.conservacao * 100:0}%", pequeno);
                var linha3 = v.Alugado ? "Carro da agência: devolve sozinho no fim do aluguel."
                    : $"Vale {Fazenda.Br(v.valor ?? 0)} · a agência paga {Fazenda.Br(v.recompra ?? 0)}"
                      + (v.ipvaAte is System.DateTime ipva ? $" · IPVA até {ipva.ToLocalTime():dd/MM/yyyy}" : "");
                if (v.revisaoAte is System.DateTime rev) linha3 += $" · revisão até {rev.ToLocalTime():dd/MM}";
                GUI.Label(new Rect(x, cartaoR.y + 64, w, 30), linha3, pequeno);

                var i = 0;
                Rect Proximo() => new Rect(x, cartaoR.y + 98 + i++ * 36, w, 30);
                var precoModelo = g.Modelos.Find(m => m.codigo == v.modelo)?.preco ?? 0;
                if (podeCorrer)
                {
                    var hoje = g.CorridasHoje(sessao);
                    var pode = sessao.TemAvatar && sessao.Habilitado && hoje < g.CorridasPorDia;
                    var rotulo = !sessao.Habilitado ? "Correr: sem habilitação" : hoje >= g.CorridasPorDia ? "Correr: limite de hoje" : "Correr";
                    if (BotaoCarro(Proximo(), "correr:" + v.id, rotulo, pode ? g.Gasolina : (decimal?)null, pode)) FazerCarro(g.Correr(sessao, v));
                }
                if (podeRevisao && BotaoCarro(Proximo(), "revisao:" + v.id, "Revisão", decimal.Round(precoModelo * (decimal)g.ParteRevisao, 2), true)) FazerCarro(g.Revisao(sessao, v));
                if (podeIpva && BotaoCarro(Proximo(), "ipva:" + v.id, "IPVA", v.ipva, true)) FazerCarro(g.PagarIpva(sessao, v));
                if (podeOficina)
                {
                    var parte = v.pane == "grave" ? 0.10m : v.pane == "moderado" ? 0.05m : 0.02m;
                    if (BotaoCarro(Proximo(), "oficina:" + v.id, $"Oficina ({Garagem.DiasPane(v.pane)} dias)", decimal.Round(precoModelo * parte, 2), true)) FazerCarro(g.Oficina(sessao, v));
                }
                if (podeVender && BotaoCarro(Proximo(), "vender:" + v.id, "Vender para a agência", null, true, confirmar: true)) FazerCarro(g.Vender(sessao, v));
                y += altura + 8;
            }
            return y;
        }

        float Agencia(Rect a)
        {
            var g = garagem;
            var y = a.y;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 };
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };

            // A autoescola.
            var semCurso = sessao.TemAvatar && !sessao.Habilitado && sessao.HabilitacaoEm == null;
            var auto = new Rect(a.x, y, a.width, semCurso ? 104 : 70);
            GUI.Box(auto, GUIContent.none, cartao);
            GUI.Label(new Rect(auto.x + 14, auto.y + 8, auto.width - 28, 20), "Autoescola", negrito);
            string situacao;
            var antes = GUI.color;
            if (!sessao.TemAvatar) situacao = "Sem avatar: pegue um na aba Jogo, no mapa.";
            else if (sessao.Habilitado)
            {
                GUI.color = VerdeCarro;
                situacao = "Habilitado: pode dirigir e correr.";
            }
            else if (sessao.HabilitacaoEm is System.DateTime em)
            {
                GUI.color = AmareloCarro;
                situacao = $"Na autoescola até {em.ToLocalTime():dd/MM HH:mm} (sem trabalhar nem lazer).";
            }
            else situacao = $"Sem habilitação. O curso leva {g.HorasAutoescola:0} h, com o avatar parado.";
            GUI.Label(new Rect(auto.x + 14, auto.y + 30, auto.width - 28, 34), situacao, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
            GUI.color = antes;
            if (semCurso && BotaoCarro(new Rect(auto.x + 14, auto.y + 66, auto.width - 28, 30), "autoescola", "Fazer a autoescola", g.PrecoAutoescola, true))
                FazerCarro(g.Autoescola(sessao));
            y += auto.height + 10;

            GUI.Label(new Rect(a.x, y, a.width, 18), $"Agência · aluguel de {g.DiasAluguel:0} dias por {g.ParteAluguel * 100:0}% do preço", mudo);
            y += 22;
            foreach (var m in g.Modelos)
            {
                var c = new Rect(a.x, y, a.width, 108);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 20), m.rotulo, negrito);
                GUI.Label(new Rect(c.x + 14, c.y + 30, c.width - 28, 18), $"Velocidade {m.velocidade} · força {m.forca} · {Raridade(m.raridade)}", pequeno);
                GUI.Label(new Rect(c.x + 14, c.y + 46, c.width - 28, 18), $"Compra {Fazenda.Br(m.preco)} · aluguel {Fazenda.Br(m.aluguel)} THALER", new GUIStyle(texto) { fontSize = 12 });
                var bw = (c.width - 36) / 2;
                if (BotaoCarro(new Rect(c.x + 14, c.y + 70, bw, 30), "comprar:" + m.codigo, "Comprar", m.preco, true, curto: true)) FazerCarro(g.Comprar(sessao, m, false));
                if (BotaoCarro(new Rect(c.x + 22 + bw, c.y + 70, bw, 30), "alugar:" + m.codigo, $"Alugar {g.DiasAluguel:0} dias", m.aluguel, true, curto: true)) FazerCarro(g.Comprar(sessao, m, true));
                y += c.height + 8;
            }
            var rodape = $"O carro comprado vale o preço cheio por 90 dias e perde valor até os 180 (vida útil). IPVA de {g.ParteIpva * 100:0}% a cada 6 meses; atrasado, o carro fica suspenso.";
            var alturaRodape = pequeno.CalcHeight(new GUIContent(rodape), a.width);
            GUI.Label(new Rect(a.x, y, a.width, alturaRodape), rodape, pequeno);
            return y + alturaRodape + 6;
        }

        static string Raridade(string r) => r switch { "common" => "comum", "rare" => "raro", "epic" => "épico", _ => r };

        float Corridas(Rect a)
        {
            var g = garagem;
            var y = a.y;
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            var premios = g.Premios.Count >= 3 ? $"1º {Fazenda.Br(g.Premios[0])}, 2º {Fazenda.Br(g.Premios[1])}, 3º {Fazenda.Br(g.Premios[2])}" : "";
            var textoRegras = $"Até {g.CorridasPorDia} por dia contra 7 rivais. Gasolina de {Fazenda.Br(g.Gasolina)} THALER antes; prêmio para os 3 primeiros ({premios}). Contam a velocidade e a força do carro, a educação do piloto e a sorte. Hoje: {g.CorridasHoje(sessao)} de {g.CorridasPorDia}. Corra pela aba Meus carros.";
            var alturaTexto = pequeno.CalcHeight(new GUIContent(textoRegras), a.width - 28);
            var regras = new Rect(a.x, y, a.width, 38 + alturaTexto);
            GUI.Box(regras, GUIContent.none, cartao);
            GUI.Label(new Rect(regras.x + 14, regras.y + 8, regras.width - 28, 20), "Corridas diárias", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(regras.x + 14, regras.y + 30, regras.width - 28, alturaTexto), textoRegras, pequeno);
            y += regras.height + 10;
            if (g.Corridas.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Nenhuma corrida ainda.", mudo);
                return y + 24;
            }
            foreach (var c in g.Corridas)
            {
                var r = new Rect(a.x, y, a.width, 46);
                GUI.Box(r, GUIContent.none, cartao);
                var carro = g.Carros.Find(v => v.id == c.veiculo)?.rotulo ?? "Carro vendido";
                var antes = GUI.color;
                GUI.color = c.posicao >= 1 && c.posicao <= 3 ? AmareloCarro : Color.white;
                GUI.Label(new Rect(r.x + 14, r.y + 5, 60, 36), c.posicao > 0 ? $"{c.posicao}º" : "–", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 20, alignment = TextAnchor.MiddleLeft });
                GUI.color = antes;
                GUI.Label(new Rect(r.x + 64, r.y + 5, r.width - 78, 18), $"{carro} · {c.quando?.ToLocalTime():dd/MM HH:mm}", new GUIStyle(texto) { fontSize = 12 });
                GUI.Label(new Rect(r.x + 64, r.y + 24, r.width - 78, 18),
                    (c.premio > 0 ? $"+{Fazenda.Br(c.premio)} THALER" : "Sem prêmio") + $" · gasolina {Fazenda.Br(c.gasolina)}" + (string.IsNullOrEmpty(c.pane) ? "" : $" · pane {c.pane}"), pequeno);
                y += r.height + 6;
            }
            return y;
        }
    }
}
