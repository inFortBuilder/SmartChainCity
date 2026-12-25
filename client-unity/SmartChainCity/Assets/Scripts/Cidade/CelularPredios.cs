// A aba Prédios do app Casa (a outra parte do Celular), com os dados das Unidades (E3.11):
// - os prédios do jogador: a situação do alvará, a divisão em unidades (uma vez) e o atalho para as unidades;
// - as unidades compradas, com os preços de venda e de aluguel;
// - os prédios da cidade com unidades à venda; tocar num deles abre a lista das unidades, para comprar ou alugar.
// - o que voltou de um prédio que a Prefeitura removeu (E3.12);
// - no prédio aberto, a denúncia à Prefeitura (E3.12): o motivo e um comentário opcional.
// Na aba Morar, os apartamentos de jogadores para alugar. O que custa THALER pede dois toques.
//
// PREMISSAS: o visual do app Casa; 20 unidades por vez, com "Mostrar mais" (um prédio pode ter até 1.000).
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
        const int UnidadesPorVez = 20;

        readonly Unidades unidades = new Unidades();
        /// <summary>O estado da aba Prédios (para o teste).</summary>
        public Unidades UnidadesDosPredios => unidades;
        /// <summary>Os preços digitados por unidade; saem daqui ao salvar, e o campo volta a mostrar o do servidor.</summary>
        readonly Dictionary<string, string> vendaDigitada = new Dictionary<string, string>(), diariaDigitada = new Dictionary<string, string>();
        string unidadesPorAndar = "4", precoPorM2 = "10";
        bool terreoComercial;
        int unidadesVisiveis = UnidadesPorVez;

        void AbrirPredios()
        {
            unidades.Mensagem = null;
            unidades.Fechar();
            unidadesVisiveis = UnidadesPorVez;
            vendaDigitada.Clear();
            diariaDigitada.Clear();
            StartCoroutine(unidades.Atualizar(sessao));
        }

        /// <summary>Faz a ação e atualiza a moradia: comprar ou alugar um apartamento muda onde o avatar pode morar.</summary>
        IEnumerator AgirUnidade(IEnumerator acao, bool naMoradia = false)
        {
            confirmaImovel = null;
            yield return acao;
            yield return moradia.Atualizar(sessao);
            if (naMoradia) moradia.Mensagem = unidades.Mensagem;
        }

        float CasaPredios(Rect a)
        {
            var g = unidades;
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            var secao = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 };
            if (g.Aberto != null) return PredioAberto(a, pequeno);
            var y = a.y;
            if (!g.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return y + 30;
            }

            if (g.MeusPredios.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Meus prédios", secao);
                y += 24;
                foreach (var p in g.MeusPredios) y = CartaoMeuPredio(new Rect(a.x, y, a.width, 0), p, pequeno) + 8;
            }

            if (g.Devolucoes.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Devoluções", secao);
                y += 24;
                foreach (var d in g.Devolucoes.Take(UnidadesPorVez)) y = CartaoDevolucao(new Rect(a.x, y, a.width, 0), d, pequeno) + 8;
            }

            // As que o jogador comprou; as que ele construiu e ainda não vendeu ficam dentro do prédio.
            if (g.Minhas.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), $"Minhas unidades ({g.Minhas.Count})", secao);
                y += 24;
                y = ListaDeUnidades(a, y, g.Minhas, true, pequeno);
            }

            if (g.Alugadas.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Alugadas por mim", secao);
                y += 24;
                foreach (var u in g.Alugadas)
                {
                    GUI.Box(new Rect(a.x, y, a.width, 48), GUIContent.none, cartao);
                    GUI.Label(new Rect(a.x + 14, y + 7, a.width - 28, 18), $"Apartamento {u.codigo} · {CodigoLote(u.lote)}", new GUIStyle(texto) { fontSize = 13 });
                    GUI.Label(new Rect(a.x + 14, y + 25, a.width - 28, 16), $"Até {u.alugadaAte?.ToLocalTime():dd/MM HH:mm} · estenda na aba Morar", pequeno);
                    y += 56;
                }
            }

            GUI.Label(new Rect(a.x, y, a.width, 20), "À venda na cidade", secao);
            y += 24;
            if (g.AVenda.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 34), "Nenhum prédio com unidades à venda agora.", pequeno);
                y += 38;
            }
            foreach (var p in g.AVenda)
            {
                var c = new Rect(a.x, y, a.width, 58);
                GUI.Box(c, GUIContent.none, cartao);
                if (Toque(c, GUIContent.none, GUIStyle.none)) AbrirPredio(p.id, p.lote);
                GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 44, 20), $"Prédio {CodigoLote(p.lote)}{(p.meu ? " · seu" : "")}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                GUI.Label(new Rect(c.x + 14, c.y + 29, c.width - 44, 18), $"{p.aVenda} de {p.unidades} à venda · desde {Fazenda.Br(p.menorPreco)}", pequeno);
                GUI.Label(new Rect(c.xMax - 30, c.y + 16, 18, 24), "›", new GUIStyle(mudo) { fontSize = 18, alignment = TextAnchor.MiddleCenter });
                y += 66;
            }

            const string regras = "• Na 1ª venda, 95% vão para quem construiu e 5% são taxa.\n" +
                                  "• Na revenda, 2% são royalty de quem construiu.\n" +
                                  "• No aluguel, 90% vão para o dono e 10% para a Prefeitura.\n" +
                                  "• A unidade paga IPTU e condomínio: veja em Prefeitura, aba Impostos.";
            var h = pequeno.CalcHeight(new GUIContent(regras), a.width - 28) + 18;
            GUI.Box(new Rect(a.x, y, a.width, h), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 9, a.width - 28, h - 18), regras, pequeno);
            return y + h + 10;
        }

        /// <summary>Abre o app Casa direto nas unidades de um prédio (a porta dele, na rua).</summary>
        public void AbrirUnidades(string id, int lote)
        {
            AbrirApp("moradia", "predios");
            AbrirPredio(id, lote);
        }

        static readonly (string codigo, string rotulo)[] Motivos =
        {
            ("offensive", "Conteúdo ofensivo"), ("trademark", "Marca de terceiros"), ("copied", "Cópia de um projeto real"), ("other", "Outro motivo"),
        };
        const int TextoDaDenuncia = 300; // o máximo do world
        bool denunciando;
        string motivoDaDenuncia, comentarioDaDenuncia = "";

        void AbrirPredio(string id, int lote)
        {
            FecharDenuncia();
            unidadesVisiveis = UnidadesPorVez;
            rolagemCasa = Vector2.zero;
            confirmaImovel = null;
            StartCoroutine(unidades.Abrir(sessao, id, lote));
        }

        void FecharDenuncia()
        {
            denunciando = false;
            motivoDaDenuncia = null;
            comentarioDaDenuncia = "";
        }

        /// <summary>A denúncia do prédio aberto: o atalho, o formulário ou o aviso de que já foi feita.</summary>
        float DenunciaDoPredio(Rect a, float y, GUIStyle pequeno)
        {
            var g = unidades;
            if (g.Denuncia == "already_reported")
            {
                GUI.Label(new Rect(a.x, y, a.width, 34), "Você denunciou este prédio. A Prefeitura analisa e pode tirar o modelo da rua.", pequeno);
                return y + 40;
            }
            if (g.Denuncia != "can_report") return y;
            if (!denunciando)
            {
                if (Toque(new Rect(a.x, y, a.width, 26), "Denunciar este prédio", new GUIStyle(azul) { fontSize = 12, alignment = TextAnchor.MiddleCenter })) denunciando = true;
                return y + 34;
            }
            var c = new Rect(a.x, y, a.width, 254);
            GUI.Box(c, GUIContent.none, cartao);
            float x = c.x + 14, w = c.width - 28;
            y += 10;
            GUI.Label(new Rect(x, y, w, 18), "O que há de errado no prédio?", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            y += 24;
            foreach (var (codigo, rotulo) in Motivos)
            {
                var opcao = new GUIStyle(motivoDaDenuncia == codigo ? botao : botaoCinza) { fontSize = 12 };
                opcao.normal.textColor = opcao.hover.textColor = opcao.active.textColor = Color.white;
                if (Toque(new Rect(x, y, w, 26), rotulo, opcao)) motivoDaDenuncia = codigo;
                y += 30;
            }
            GUI.Label(new Rect(x, y, w, 16), "Comentário (opcional)", pequeno);
            y += 17;
            comentarioDaDenuncia = Campo(new Rect(x, y, w, 28), comentarioDaDenuncia, TextoDaDenuncia, new GUIStyle(PetCampo) { clipping = TextClipping.Clip });
            y += 38;
            var meio = (w - 8) / 2;
            if (Toque(new Rect(x, y, meio, 28), "Cancelar", new GUIStyle(azul) { fontSize = 12, alignment = TextAnchor.MiddleCenter }))
            {
                GUIUtility.keyboardControl = 0;
                FecharDenuncia();
            }
            var antes = GUI.enabled;
            GUI.enabled = antes && motivoDaDenuncia != null && !g.Ocupado;
            if (Toque(new Rect(x + meio + 8, y, meio, 28), "Enviar", new GUIStyle(GUI.enabled ? botao : botaoCinza) { fontSize = 12 }))
            {
                GUIUtility.keyboardControl = 0;
                StartCoroutine(g.Denunciar(sessao, motivoDaDenuncia, comentarioDaDenuncia));
                FecharDenuncia();
            }
            GUI.enabled = antes;
            return c.yMax + 10;
        }

        /// <summary>As unidades de um prédio, por andar.</summary>
        float PredioAberto(Rect a, GUIStyle pequeno)
        {
            var g = unidades;
            var y = a.y;
            if (Toque(new Rect(a.x, y, 100, 22), "‹ Prédios", azul))
            {
                g.Fechar();
                g.Mensagem = null;
                confirmaImovel = null;
                unidadesVisiveis = UnidadesPorVez;
                rolagemCasa = Vector2.zero;
                return y + 30;
            }
            if (Toque(new Rect(a.xMax - 90, y, 90, 22), "Ver no mapa", new GUIStyle(azul) { fontSize = 11, alignment = TextAnchor.MiddleRight })) VerLoteNoMapa(g.LoteAberto);
            y += 28;
            GUI.Label(new Rect(a.x, y, a.width, 20), $"Prédio {CodigoLote(g.LoteAberto)}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 24;
            if (g.DoPredio == null)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), string.IsNullOrEmpty(g.Mensagem) ? "Lendo..." : "", mudo);
                return y + 30;
            }
            if (g.DoPredio.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 34), "Este prédio ainda não foi dividido em unidades.", pequeno);
                return DenunciaDoPredio(a, y + 38, pequeno);
            }
            GUI.Label(new Rect(a.x, y, a.width, 16), $"{g.DoPredio.Count} unidades · {g.DoPredio.Count(u => u.preco != null)} à venda · {g.DoPredio.Count(u => u.aluguelDia != null)} para alugar", pequeno);
            y += 22;
            // Antes da lista, que pode ter centenas de unidades.
            y = DenunciaDoPredio(a, y, pequeno);
            return ListaDeUnidades(a, y, g.DoPredio, false, pequeno);
        }

        float ListaDeUnidades(Rect a, float y, List<Unidades.Unidade> lista, bool comLote, GUIStyle pequeno)
        {
            foreach (var u in lista.Take(unidadesVisiveis)) y = CartaoUnidade(new Rect(a.x, y, a.width, 0), u, comLote, pequeno) + 8;
            if (lista.Count > unidadesVisiveis)
            {
                if (Toque(new Rect(a.x, y, a.width, 28), $"Mostrar mais ({lista.Count - unidadesVisiveis})", new GUIStyle(azul) { fontSize = 12, alignment = TextAnchor.MiddleCenter })) unidadesVisiveis += UnidadesPorVez;
                y += 36;
            }
            return y;
        }

        float CartaoUnidade(Rect a, Unidades.Unidade u, bool comLote, GUIStyle pequeno)
        {
            var g = unidades;
            var chave = "un-" + u.id;
            GUI.Box(new Rect(a.x, a.y, a.width, alturaCartao.TryGetValue(chave, out var alt) ? alt : 80), GUIContent.none, cartao);
            var x = a.x + 14;
            var w = a.width - 28;
            var y = a.y + 10;
            GUI.Label(new Rect(x, y, w - 84, 18), $"Unidade {u.codigo}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            var (selo, cor) = u.alugadaPorMim ? ("VOCÊ ALUGA", VerdeImposto) : u.alugadaAte != null ? ("ALUGADA", AzulImposto) : u.minha ? ("SUA", VerdeImposto)
                : u.preco != null ? ("À VENDA", LaranjaImposto) : ("", Color.clear);
            if (selo != "") Pilula(new Rect(a.xMax - 94, y, 80, 18), selo, cor);
            y += 20;
            var andar = u.andar == 0 ? "térreo" : $"{u.andar}º andar";
            GUI.Label(new Rect(x, y, w, 16), $"{u.area.ToString("0.#", Formato.Br)} m² · {andar} · {(u.residencial ? "residencial" : "comercial")}", pequeno);
            y += 18;
            if (comLote)
            {
                GUI.Label(new Rect(x, y, w, 16), $"Prédio {CodigoLote(u.lote)}", pequeno);
                y += 18;
            }
            if (u.alugadaAte is DateTime ate)
            {
                GUI.Label(new Rect(x, y, w, 16), $"Alugada até {ate.ToLocalTime():dd/MM HH:mm}", pequeno);
                y += 18;
            }
            if (u.minha) return FimDoCartao(a, chave, PrecosDaUnidade(x, y + 2, w, u, pequeno));

            if (u.preco is decimal p)
            {
                if (BotaoImovel(new Rect(x, y + 2, w, 28), "comprar-" + u.id, "Comprar", p, !u.vendendo && !g.Ocupado)) StartCoroutine(AgirUnidade(g.Comprar(sessao, u)));
                y += 34;
            }
            if (u.aluguelDia is decimal d && (u.alugadaAte == null || u.alugadaPorMim) && sessao.TemAvatar)
            {
                GUI.Label(new Rect(x, y + 2, w, 16), $"Aluguel: {Fazenda.Br(d)}/dia · por {diasCasa} dias", pequeno);
                y += 20;
                if (BotaoImovel(new Rect(x, y, w, 28), $"alugar-{u.id}-{diasCasa}", u.alugadaPorMim ? "Estender" : "Alugar", d * diasCasa, !g.Ocupado)) StartCoroutine(AgirUnidade(g.Alugar(sessao, u, diasCasa)));
                y += 32;
            }
            if (u.preco == null && u.aluguelDia == null)
            {
                GUI.Label(new Rect(x, y, w, 16), "Sem oferta agora.", pequeno);
                y += 18;
            }
            return FimDoCartao(a, chave, y);
        }

        /// <summary>Os dois preços do dono (venda e, na residencial, aluguel por dia) e o Salvar; em branco tira a oferta.</summary>
        float PrecosDaUnidade(float x, float y, float w, Unidades.Unidade u, GUIStyle pequeno)
        {
            static string Mostrar(decimal? v) => v is decimal d ? d.ToString("0.##", Formato.Br) : "";
            var venda = vendaDigitada.TryGetValue(u.id, out var v0) ? v0 : Mostrar(u.preco);
            var diaria = diariaDigitada.TryGetValue(u.id, out var d0) ? d0 : Mostrar(u.aluguelDia);
            var meio = (w - 8) / 2;
            GUI.Label(new Rect(x, y, meio, 16), "Venda", pequeno);
            if (u.residencial) GUI.Label(new Rect(x + meio + 8, y, meio, 16), "Aluguel por dia", pequeno);
            y += 17;
            var novaVenda = Campo(new Rect(x, y, meio, 28), venda, 10, PetCampo);
            if (novaVenda != venda) vendaDigitada[u.id] = novaVenda;
            var novaDiaria = diaria;
            if (u.residencial)
            {
                novaDiaria = Campo(new Rect(x + meio + 8, y, meio, 28), diaria, 8, PetCampo);
                if (novaDiaria != diaria) diariaDigitada[u.id] = novaDiaria;
            }
            y += 34;
            var valido = Preco(novaVenda, out var preco) & Preco(novaDiaria, out var porDia);
            var mudou = preco != u.preco || u.residencial && porDia != u.aluguelDia;
            if (valido && !mudou)
            {
                GUI.Label(new Rect(x, y, w, 16), "Apague o preço para tirar a oferta.", pequeno);
                return y + 20;
            }
            var antes = GUI.enabled;
            GUI.enabled = antes && valido && !unidades.Ocupado && !u.vendendo;
            if (Toque(new Rect(x, y, w, 28), valido ? "Salvar preços" : "Preço inválido", new GUIStyle(GUI.enabled ? botao : botaoCinza) { fontSize = 12 }))
            {
                vendaDigitada.Remove(u.id);
                diariaDigitada.Remove(u.id);
                GUIUtility.keyboardControl = 0;
                StartCoroutine(AgirUnidade(unidades.Precos(sessao, u, preco, porDia)));
            }
            GUI.enabled = antes;
            return y + 32;
        }

        /// <summary>Um preço digitado (vírgula decimal); em branco vale "sem oferta" (null). Falso se não é um preço.</summary>
        static bool Preco(string s, out decimal? v)
        {
            v = null;
            if (string.IsNullOrWhiteSpace(s)) return true;
            if (!decimal.TryParse(s.Trim(), NumberStyles.AllowDecimalPoint, Formato.Br, out var d) || d < 0.01m) return false;
            v = Math.Round(d, 2);
            return true;
        }

        float CartaoDevolucao(Rect a, Unidades.Devolucao d, GUIStyle pequeno)
        {
            var w = a.width - 28;
            var oque = d.tipo switch
            {
                "outorga" => "Metade da outorga",
                "unit" => $"Unidade {d.unidade}, o preço que você pagou",
                _ => $"Unidade {d.unidade}, os dias de aluguel que faltavam",
            };
            var linhas = $"Prédio {CodigoLote(d.lote)} · {oque}" + (string.IsNullOrEmpty(d.motivo) ? "" : $"\nMotivo da remoção: {d.motivo}") + (d.paga ? "" : "\nO valor entra na sua conta assim que for pago.");
            var h = pequeno.CalcHeight(new GUIContent(linhas), w);
            GUI.Box(new Rect(a.x, a.y, a.width, h + 42), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, a.y + 10, w - 84, 18), d.valor, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            Pilula(new Rect(a.xMax - 94, a.y + 10, 80, 18), d.paga ? "PAGA" : "A PAGAR", d.paga ? VerdeImposto : LaranjaImposto);
            GUI.Label(new Rect(a.x + 14, a.y + 32, w, h), linhas, pequeno);
            return a.y + h + 42;
        }

        float CartaoMeuPredio(Rect a, Unidades.MeuPredio p, GUIStyle pequeno)
        {
            var g = unidades;
            var chave = "predio-" + p.id;
            GUI.Box(new Rect(a.x, a.y, a.width, alturaCartao.TryGetValue(chave, out var alt) ? alt : 90), GUIContent.none, cartao);
            var x = a.x + 14;
            var w = a.width - 28;
            var y = a.y + 10;
            GUI.Label(new Rect(x, y, w - 84, 18), $"Prédio {CodigoLote(p.lote)}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            var (selo, cor) = p.situacao switch
            {
                "approved" => ("ALVARÁ", VerdeImposto),
                "rejected" => ("RECUSADO", VermelhoImposto),
                "removed" => ("REMOVIDO", VermelhoImposto),
                "pending_payment" => ("PAGANDO", LaranjaImposto),
                _ => ("ANÁLISE", LaranjaImposto),
            };
            Pilula(new Rect(a.xMax - 94, y, 80, 18), selo, cor);
            y += 20;
            GUI.Label(new Rect(x, y, w, 16), $"{p.andares} andar(es) · {p.area.ToString("N0", Formato.Br)} m²", pequeno);
            y += 20;
            if (p.situacao == "removed" || p.situacao == "rejected")
            {
                var decisao = (p.situacao == "removed" ? "A Prefeitura removeu este prédio e o lote está livre" : "A Prefeitura recusou o prédio")
                    + (string.IsNullOrEmpty(p.parecer) ? "." : $". Motivo: {p.parecer}");
                var hd = pequeno.CalcHeight(new GUIContent(decisao), w);
                GUI.Label(new Rect(x, y, w, hd), decisao, pequeno);
                return FimDoCartao(a, chave, y + hd + 2);
            }
            if (!p.Aprovado)
            {
                GUI.Label(new Rect(x, y, w, 32), "As unidades vêm depois do alvará.", pequeno);
                return FimDoCartao(a, chave, y + 18);
            }
            if (p.modeloEscondido)
            {
                var porque = "A Prefeitura tirou o modelo da rua depois de denúncias" + (string.IsNullOrEmpty(p.observacao) ? "." : $": {p.observacao}");
                var h = pequeno.CalcHeight(new GUIContent(porque), w);
                GUI.Label(new Rect(x, y, w, h), porque, new GUIStyle(pequeno) { normal = { textColor = VermelhoImposto } });
                y += h + 6;
            }
            if (g.TemUnidades(p.id))
            {
                if (Toque(new Rect(x, y, w, 28), "Ver as unidades", new GUIStyle(botao) { fontSize = 12 })) AbrirPredio(p.id, p.lote);
                return FimDoCartao(a, chave, y + 32);
            }

            // A divisão em unidades: uma vez só, por isso pede dois toques.
            var meio = (w - 8) / 2;
            GUI.Label(new Rect(x, y, meio, 16), "Por andar (1 a 20)", pequeno);
            GUI.Label(new Rect(x + meio + 8, y, meio, 16), "THALER por m²", pequeno);
            y += 17;
            unidadesPorAndar = Campo(new Rect(x, y, meio, 28), unidadesPorAndar, 2, PetCampo);
            precoPorM2 = Campo(new Rect(x + meio + 8, y, meio, 28), precoPorM2, 8, PetCampo);
            y += 34;
            if (Toque(new Rect(x, y, w, 26), terreoComercial ? "Térreo: comercial · mudar" : "Térreo: residencial · mudar", new GUIStyle(azul) { fontSize = 12, alignment = TextAnchor.MiddleLeft })) terreoComercial = !terreoComercial;
            y += 32;
            var ok = int.TryParse(unidadesPorAndar, NumberStyles.None, Formato.Br, out var n) && n >= 1 && n <= 20;
            var okM2 = Preco(precoPorM2, out var m2) && m2 != null;
            var total = ok ? n * p.andares : 0;
            if (ok && okM2 && total <= 1000)
            {
                var area = Math.Max(1, Math.Round(p.area / total, 1));
                GUI.Label(new Rect(x, y, w, 16), $"{total} unidades de {area.ToString("0.#", Formato.Br)} m², a {Fazenda.Br((decimal)area * m2.Value)} cada", pequeno);
                y += 20;
            }
            var armado = confirmaImovel == "gerar-" + p.id;
            var antes = GUI.enabled;
            GUI.enabled = antes && ok && okM2 && total <= 1000 && !g.Ocupado;
            var rotulo = !ok ? "De 1 a 20 por andar" : !okM2 ? "Preço por m² inválido" : total > 1000 ? "No máximo 1.000 unidades" : armado ? "Confirmar: só se divide uma vez" : "Dividir e pôr à venda";
            if (Toque(new Rect(x, y, w, 28), rotulo, new GUIStyle(GUI.enabled ? botao : botaoCinza) { fontSize = 12 }))
            {
                g.Mensagem = null;
                if (armado) StartCoroutine(AgirUnidade(g.Gerar(sessao, p, n, m2.Value, terreoComercial)));
                else confirmaImovel = "gerar-" + p.id;
            }
            GUI.enabled = antes;
            return FimDoCartao(a, chave, y + 32);
        }

        /// <summary>Na aba Morar: os apartamentos de jogadores para alugar (os mais baratos primeiro).</summary>
        float ApartamentosDeJogadores(Rect a, float y)
        {
            var lista = unidades.ParaAlugar.Where(u => !u.minha && u.aluguelDia != null).Take(20).ToList();
            if (lista.Count == 0) return y;
            y += 4;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Apartamentos de jogadores", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 24;
            var antes = GUI.enabled;
            GUI.enabled = antes && !unidades.Ocupado;
            foreach (var u in lista)
            {
                var uu = u;
                var detalhe = u.alugadaPorMim ? $"Você aluga até {u.alugadaAte?.ToLocalTime():dd/MM}" : $"{u.area.ToString("0.#", Formato.Br)} m² · {CodigoLote(u.lote)}";
                y = OpcaoCasa(a, y, "un:" + u.id, $"Apto {u.codigo}", detalhe, u.aluguelDia.Value, () => StartCoroutine(AgirUnidade(unidades.Alugar(sessao, uu, diasCasa), true)));
            }
            GUI.enabled = antes;
            return y;
        }
    }
}
