// A aba Férias do app Casa (a outra parte do Celular), com os dados do Ferias (E2.5): os cards das casas do bairro.
// - Alugar: as casas para alugar por dia, da Prefeitura e de jogadores, as mais baratas primeiro;
// - Comprar: as casas à venda, com o valor (estrutura e móveis) e quanto o aluguel pode render;
// - Minhas: as casas do jogador, com o preço por dia, até quando está alugada e quanto já rendeu; e as que ele aluga.
// Tocar num card abre os detalhes; o que custa THALER pede dois toques. As fotos são as da casa de verdade
// (Resources/FeriasFoto_*, fora do git com o pacote); sem elas, o card fica só com o texto.
//
// PREMISSAS: o visual do app Casa; a estimativa de renda usa a casa alugada metade dos dias.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Ferias ferias = new Ferias();
        /// <summary>O estado do bairro de férias (as placas e as portas da rua usam o mesmo).</summary>
        public Ferias Ferias => ferias;
        string abaFerias = "alugar", confirmaFerias;
        int casaFerias; // o card aberto (0: nenhum)
        int diasFerias = 3;
        readonly Dictionary<int, string> diariaFerias = new Dictionary<int, string>();
        static readonly Dictionary<string, Texture2D> fotosFerias = new Dictionary<string, Texture2D>();

        void AbrirFerias()
        {
            ferias.Mensagem = null;
            confirmaFerias = null;
            diariaFerias.Clear();
            StartCoroutine(ferias.Atualizar(sessao));
        }

        /// <summary>Abre o app Casa no card de uma casa de férias (a placa dela, na rua).</summary>
        public void AbrirCasaDeFerias(int numero)
        {
            AbrirApp("moradia", "ferias");
            var c = ferias.Numero(numero);
            abaFerias = c != null && (c.minha || c.alugadaPorMim) ? "minhas" : c != null && !c.paraAlugar ? "comprar" : "alugar";
            casaFerias = numero;
            rolagemCasa = Vector2.zero;
        }

        static Texture2D FotoFerias(string modelo)
        {
            if (!fotosFerias.TryGetValue(modelo, out var t)) fotosFerias[modelo] = t = Resources.Load<Texture2D>("FeriasFoto_" + modelo);
            return t;
        }

        IEnumerator AgirFerias(IEnumerator acao)
        {
            confirmaFerias = null;
            yield return acao;
            // A casa de férias também é moradia (o fator do turno).
            yield return moradia.Atualizar(sessao);
        }

        float CasaFerias(Rect a)
        {
            var g = ferias;
            var y = a.y;
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            if (!g.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), g.Ocupado || string.IsNullOrEmpty(g.Mensagem) ? "Lendo..." : "Sem as casas agora.", mudo);
                return y + 30;
            }

            // As três listas.
            var abas = new[] { ("alugar", "Alugar"), ("comprar", "Comprar"), ("minhas", "Minhas") };
            var la = (a.width - 12) / 3;
            for (var i = 0; i < 3; i++)
            {
                var (id, nome) = abas[i];
                if (Toque(new Rect(a.x + i * (la + 6), y, la, 26), nome, BotaoDe(abaFerias == id, 12)))
                {
                    abaFerias = id;
                    casaFerias = 0;
                    confirmaFerias = null;
                    g.Mensagem = null;
                    rolagemCasa = Vector2.zero;
                }
            }
            y += 34;

            var lista = (abaFerias switch
            {
                "alugar" => g.Casas.Where(c => c.paraAlugar).OrderBy(c => c.diaria),
                "comprar" => g.Casas.Where(c => c.aVenda).OrderBy(c => c.preco),
                _ => g.Casas.Where(c => c.minha || c.alugadaPorMim).OrderBy(c => c.minha ? 0 : 1),
            }).ThenBy(c => c.numero).ToList();
            var frase = abaFerias switch
            {
                "alugar" => "Casas mobiliadas por dia, em vez de hotel. Contam como moradia, e você entra andando.",
                "comprar" => $"Compre e alugue para outros jogadores: {100 - g.TaxaPorCento}% do aluguel é seu. Até {g.MaxCasas} casas por conta.",
                _ => g.Casas.Any(c => c.minha) ? $"Seus aluguéis já renderam {Ferias.Br(g.RendeuTotal)} THALER." : "Você ainda não tem casa de férias. Veja as listas Alugar e Comprar.",
            };
            var hf = pequeno.CalcHeight(new GUIContent(frase), a.width);
            GUI.Label(new Rect(a.x, y, a.width, hf), frase, pequeno);
            y += hf + 8;
            if (lista.Count == 0 && abaFerias != "minhas")
            {
                GUI.Label(new Rect(a.x, y, a.width, 34), abaFerias == "alugar" ? "Todas as casas estão alugadas agora." : "Todas as casas já foram vendidas.", pequeno);
                return y + 40;
            }
            // O card aberto vem primeiro, para quem chega pela placa da rua não procurar.
            foreach (var c in lista.OrderBy(c => c.numero == casaFerias ? 0 : 1)) y = CardFerias(new Rect(a.x, y, a.width, 0), c, pequeno) + 10;
            return y;
        }

        /// <summary>O card de uma casa: a foto, o nome, os números e, aberto, a compra, o aluguel ou o preço.</summary>
        float CardFerias(Rect a, Ferias.Casa c, GUIStyle pequeno)
        {
            var g = ferias;
            var m = g.ModeloDe(c);
            var aberto = casaFerias == c.numero;
            var chave = $"ferias:{c.numero}:{aberto}:{abaFerias}";
            alturaCartao.TryGetValue(chave, out var alto);
            GUI.Box(new Rect(a.x, a.y, a.width, alto), GUIContent.none, cartao);
            float x = a.x + 12, w = a.width - 24, y = a.y + 12;

            var foto = FotoFerias(c.modelo);
            var topo = y;
            if (foto)
            {
                var hf = w * foto.height / foto.width;
                GUI.DrawTexture(new Rect(x, y, w, hf), foto, ScaleMode.ScaleAndCrop, true, 0, Color.white, 0, 10);
                y += hf + 8;
            }
            var (selo, cor) = c.minha ? (c.alugadaAte != null ? "Sua · alugada" : c.diaria == null ? "Sua · fora do aluguel" : "Sua · para alugar", VerdeCasa)
                : c.alugadaPorMim ? ("Com você", VerdeCasa) : c.daPrefeitura ? ("Da Prefeitura", AzulIos) : ("De jogador", LaranjaCasa);
            GUI.Label(new Rect(x, y, w, 20), c.nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
            y += 19;
            GUI.Label(new Rect(x, y, w, 16), selo, new GUIStyle(pequeno) { normal = { textColor = cor }, fontStyle = FontStyle.Bold });
            y += 17;
            if (m != null)
            {
                GUI.Label(new Rect(x, y, w, 16), $"{m.area} m² · {(m.andares == 1 ? "1 andar" : $"{m.andares} andares")} · {(m.camas == 1 ? "1 cama" : $"{m.camas} camas")} · {(m.banheiros == 1 ? "1 banheiro" : $"{m.banheiros} banheiros")}", pequeno);
                y += 18;
            }
            var destaque = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 };
            if (abaFerias == "comprar") GUI.Label(new Rect(x, y, w, 20), $"{Ferias.Br(c.preco)} THALER", destaque);
            else if (c.diaria is decimal dia) GUI.Label(new Rect(x, y, w, 20), $"{Ferias.Br(dia)} THALER por dia", destaque);
            else GUI.Label(new Rect(x, y, w, 20), "Sem preço de aluguel", destaque);
            y += 24;
            if (Toque(new Rect(a.x, topo, a.width, y - topo), GUIContent.none, GUIStyle.none))
            {
                casaFerias = aberto ? 0 : c.numero;
                confirmaFerias = null;
                g.Mensagem = null;
            }
            if (aberto || abaFerias == "minhas")
            {
                if (abaFerias == "comprar") y = CompraFerias(x, y, w, c, m, pequeno);
                else if (c.minha) y = MinhaFerias(x, y, w, c, pequeno);
                else y = AluguelFerias(x, y, w, c, pequeno);
                if (Toque(new Rect(x, y, w, 24), "Ver no mapa", new GUIStyle(azul) { fontSize = 12, alignment = TextAnchor.MiddleCenter }))
                {
                    var hud = FindAnyObjectByType<HudCidade>();
                    Fechar();
                    if (hud) hud.IrAoBairroDeFerias(c.numero);
                }
                y += 28;
            }
            else
            {
                GUI.Label(new Rect(x, y - 6, w, 16), abaFerias == "comprar" ? "Toque para comprar" : "Toque para alugar", new GUIStyle(pequeno) { normal = { textColor = AzulIos } });
                y += 14;
            }
            if (Event.current.type == EventType.Repaint) alturaCartao[chave] = y + 6 - a.y;
            return y + 6;
        }

        float CompraFerias(float x, float y, float w, Ferias.Casa c, Ferias.Modelo m, GUIStyle pequeno)
        {
            if (m != null)
            {
                var liquido = m.referencia * (100 - ferias.TaxaPorCento) / 100m;
                var conta = $"Estrutura: {Ferias.Br(m.estrutura)}\nMóveis: {Ferias.Br(m.moveis)}\nAluguel sugerido: {Ferias.Br(m.referencia)} por dia\nRende até {Ferias.Br(liquido * 30)} em 30 dias, com a casa sempre alugada; metade disso com ela alugada metade dos dias.";
                if (c.alugadaAte is DateTime ate) conta += $"\nHá um hóspede até {ate.ToLocalTime():dd/MM HH:mm}: ele fica até o fim, e esse aluguel é da Prefeitura.";
                var h = pequeno.CalcHeight(new GUIContent(conta), w);
                GUI.Label(new Rect(x, y, w, h), conta, pequeno);
                y += h + 8;
            }
            var cheio = ferias.Casas.Count(k => k.minha) >= ferias.MaxCasas;
            if (BotaoFerias(new Rect(x, y, w, 32), $"compra:{c.numero}", cheio ? $"Você já tem {ferias.MaxCasas} casas" : "Comprar", c.preco, !cheio))
                StartCoroutine(AgirFerias(ferias.Comprar(sessao, c)));
            return y + 38;
        }

        float AluguelFerias(float x, float y, float w, Ferias.Casa c, GUIStyle pequeno)
        {
            if (c.alugadaPorMim)
            {
                GUI.Label(new Rect(x, y, w, 18), $"Com você até {c.alugadaAte?.ToLocalTime():dd/MM HH:mm}", new GUIStyle(pequeno) { normal = { textColor = VerdeCasa } });
                y += 20;
            }
            if (c.diaria == null)
            {
                GUI.Label(new Rect(x, y, w, 18), "O dono tirou a casa do aluguel: não dá para estender.", pequeno);
                return y + 24;
            }
            if (!sessao.TemAvatar)
            {
                GUI.Label(new Rect(x, y, w, 18), "Crie o seu avatar para alugar.", pequeno);
                return y + 24;
            }
            var opcoes = new[] { 1, 3, 7, 15, ferias.MaxDias };
            var l = (w - (opcoes.Length - 1) * 5) / opcoes.Length;
            for (var i = 0; i < opcoes.Length; i++)
                if (Toque(new Rect(x + i * (l + 5), y, l, 24), $"{opcoes[i]} d", BotaoDe(diasFerias == opcoes[i], 11)))
                {
                    diasFerias = opcoes[i];
                    confirmaFerias = null;
                }
            y += 30;
            if (BotaoFerias(new Rect(x, y, w, 32), $"aluguel:{c.numero}", c.alugadaPorMim ? $"Estender {diasFerias} d" : $"Alugar {diasFerias} d", c.diaria.Value * diasFerias))
                StartCoroutine(AgirFerias(ferias.Alugar(sessao, c, diasFerias)));
            return y + 38;
        }

        float MinhaFerias(float x, float y, float w, Ferias.Casa c, GUIStyle pequeno)
        {
            var g = ferias;
            var conta = $"Já rendeu {Ferias.Br(c.rendeu)} THALER em {c.dias} dia(s) de aluguel.\n" + (c.alugadaAte is DateTime ate ? $"Alugada até {ate.ToLocalTime():dd/MM HH:mm}." : "Vazia: você pode ficar nela de graça.");
            var h = pequeno.CalcHeight(new GUIContent(conta), w);
            GUI.Label(new Rect(x, y, w, h), conta, pequeno);
            y += h + 6;
            GUI.Label(new Rect(x, y, w, 16), $"Preço por dia, de {g.MinDiaria:0} a {g.MaxDiaria:0} THALER", pequeno);
            y += 18;
            if (!diariaFerias.TryGetValue(c.numero, out var digitado)) digitado = (c.diaria ?? g.ModeloDe(c)?.referencia ?? 0).ToString("0.##", Formato.Br);
            diariaFerias[c.numero] = digitado = Campo(new Rect(x, y, w * 0.4f, 28), digitado, 8, PetCampo, "ferias-diaria-" + c.numero);
            var vale = decimal.TryParse(digitado.Replace('.', ','), NumberStyles.AllowDecimalPoint, Formato.Br, out var novo) && novo >= g.MinDiaria && novo <= g.MaxDiaria;
            var mudou = vale && novo != c.diaria;
            GUI.enabled = mudou && !g.Ocupado;
            if (Toque(new Rect(x + w * 0.4f + 6, y, w * 0.6f - 6, 28), c.diaria == null ? "Pôr para alugar" : "Mudar o preço", BotaoDe(mudou, 12)))
            {
                diariaFerias.Remove(c.numero);
                StartCoroutine(AgirFerias(g.PorPreco(sessao, c, novo)));
            }
            GUI.enabled = !g.Ocupado;
            y += 34;
            if (c.diaria != null)
            {
                if (Toque(new Rect(x, y, w, 26), "Tirar do aluguel", BotaoDe(false, 12)))
                {
                    diariaFerias.Remove(c.numero);
                    StartCoroutine(AgirFerias(g.PorPreco(sessao, c, null)));
                }
                y += 32;
            }
            GUI.enabled = true;
            return y;
        }

        /// <summary>O botão azul (escolhido, ou que dá para tocar) ou o cinza, com o texto branco nos dois.</summary>
        GUIStyle BotaoDe(bool destaque, int tamanho)
        {
            var s = new GUIStyle(destaque ? botao : botaoCinza) { fontSize = tamanho };
            s.normal.textColor = s.hover.textColor = s.active.textColor = Color.white;
            return s;
        }

        /// <summary>O botão que cobra: o primeiro toque arma e o segundo confirma.</summary>
        bool BotaoFerias(Rect r, string chave, string rotulo, decimal custo, bool pode = true)
        {
            var saldo = custo <= sessao.Thaler;
            var ok = pode && saldo && !ferias.Ocupado;
            var armado = confirmaFerias == chave;
            GUI.enabled = ok;
            var nome = !pode ? rotulo : $"{(!saldo ? "Sem saldo" : armado ? "Confirmar" : rotulo)} · {Ferias.Br(custo)}";
            var clicou = Toque(r, nome, BotaoDe(ok, 12));
            GUI.enabled = true;
            if (!clicou) return false;
            confirmaFerias = armado ? null : chave;
            if (!armado) ferias.Mensagem = null;
            return armado;
        }
    }
}
