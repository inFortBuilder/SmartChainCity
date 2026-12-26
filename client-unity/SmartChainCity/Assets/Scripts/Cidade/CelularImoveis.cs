// A aba Imóveis do app Casa (a outra parte do Celular), com os dados do MeusImoveis (E2.5):
// - cada imóvel: a obra (progresso e quanto falta) ou, pronto, a renda para coletar, o desgaste com o reparo, a
//   regularização, a água e a energia (sem as três, a renda cai pela metade), o próximo nível, a troca de tipo e, nas
//   casas, o aluguel para outros jogadores;
// - os lotes sem imóvel: o que a zona aceita construir, com o preço, a renda e o tempo da obra.
// Tudo o que custa THALER pede dois toques: o primeiro mostra o valor, o segundo paga.
//
// PREMISSAS: o visual do app Casa (cartões escuros, botões azuis, pílulas coloridas).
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
        readonly MeusImoveis imoveis = new MeusImoveis();
        /// <summary>O estado da aba Imóveis (para o teste).</summary>
        public MeusImoveis Imoveis => imoveis;
        string confirmaImovel;
        readonly Dictionary<string, string> aluguelDigitado = new Dictionary<string, string>();
        /// <summary>A altura de cada cartão, medida no desenho anterior (o fundo é desenhado antes do conteúdo).</summary>
        readonly Dictionary<string, float> alturaCartao = new Dictionary<string, float>();

        void AbrirImoveis()
        {
            imoveis.Mensagem = null;
            confirmaImovel = null;
            StartCoroutine(imoveis.Atualizar(sessao));
        }

        /// <summary>Faz a ação e atualiza o que depende dela: a moradia (o fator do turno) e as casas da rua.</summary>
        IEnumerator AgirImovel(IEnumerator acao, bool naMoradia = false)
        {
            confirmaImovel = null;
            yield return acao;
            yield return moradia.Atualizar(sessao);
            if (naMoradia) moradia.Mensagem = imoveis.Mensagem;
            var rua = FindAnyObjectByType<ImoveisRua>();
            if (rua) rua.Recarregar();
        }

        /// <summary>O botão de uma ação paga: o primeiro toque arma e o segundo confirma.</summary>
        bool BotaoImovel(Rect r, string chave, string rotulo, decimal custo, bool pode = true)
        {
            var antes = GUI.enabled;
            var saldo = custo <= sessao.Thaler;
            var ok = pode && saldo && !imoveis.Ocupado;
            var armado = confirmaImovel == chave;
            GUI.enabled = ok;
            var nome = !pode ? rotulo : $"{(!saldo ? "Sem saldo" : armado ? "Confirmar" : rotulo)} · {Fazenda.Br(custo)}";
            var clicou = Toque(r, nome, new GUIStyle(ok ? botao : botaoCinza) { fontSize = 11 });
            GUI.enabled = antes;
            if (!clicou) return false;
            confirmaImovel = armado ? null : chave;
            if (!armado) imoveis.Mensagem = unidades.Mensagem = null;
            return armado;
        }

        float CasaImoveis(Rect a)
        {
            var g = imoveis;
            var y = a.y;
            var pequeno = new GUIStyle(mudo) { fontSize = 11, wordWrap = true };
            if (!g.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return y + 30;
            }

            if (g.Imoveis.Count == 0 && g.Terrenos.Count == 0 && string.IsNullOrEmpty(g.Mensagem))
            {
                var c = new Rect(a.x, y, a.width, 84);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 10, c.width - 28, 20), "Você ainda não tem lote", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(c.x + 14, c.y + 32, c.width - 28, 46), "Compre um lote verde no mapa da cidade. Depois, a obra da casa começa por aqui.", pequeno);
                return c.yMax + 8;
            }

            foreach (var i in g.Imoveis) y = CartaoImovel(new Rect(a.x, y, a.width, 0), i, pequeno) + 8;

            if (g.Terrenos.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lotes sem imóvel", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                y += 24;
                foreach (var t in g.Terrenos) y = CartaoTerreno(new Rect(a.x, y, a.width, 0), t, pequeno) + 8;
            }

            var regras = $"• A renda junta por até {g.DiasDeRenda} dias: depois disso, para até você coletar.\n" +
                         $"• A conservação cai 1 ponto por dia e reduz a renda. Abaixo de {g.DesgasteMinimo}%, o imóvel para de render.\n" +
                         "• Sem regularização, água ou energia, a renda cai pela metade.\n" +
                         "• Subir de nível ou trocar de tipo paga antes a renda juntada até ali.";
            var h = pequeno.CalcHeight(new GUIContent(regras), a.width - 28) + 18;
            GUI.Box(new Rect(a.x, y, a.width, h), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 9, a.width - 28, h - 18), regras, pequeno);
            return y + h + 10;
        }

        float CartaoImovel(Rect a, MeusImoveis.Imovel i, GUIStyle pequeno)
        {
            var g = imoveis;
            var negrito = new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 };
            GUI.Box(new Rect(a.x, a.y, a.width, alturaCartao.TryGetValue(i.id, out var alt) ? alt : 120), GUIContent.none, cartao);
            var x = a.x + 14;
            var w = a.width - 28;
            var y = a.y + 10;

            GUI.Label(new Rect(x, y, w - 84, 20), i.tipo == "modular" ? i.rotulo : $"{i.rotulo} · nível {i.nivel}", new GUIStyle(negrito) { fontSize = 14 });
            var (selo, cor) = i.fase == "building" ? ("EM OBRA", AzulImposto) : !i.Pronto ? ("PAGANDO", LaranjaImposto)
                : i.alugadaAte != null ? ("ALUGADA", AzulImposto) : i.regular ? ("REGULAR", VerdeImposto) : ("IRREGULAR", LaranjaImposto);
            Pilula(new Rect(a.xMax - 94, y + 1, 80, 18), selo, cor);
            y += 22;
            GUI.Label(new Rect(x, y, w - 90, 16), CodigoLote(i.lote), pequeno);
            if (Toque(new Rect(a.xMax - 98, y - 2, 84, 20), "Ver no mapa", new GUIStyle(azul) { fontSize = 11, alignment = TextAnchor.MiddleRight })) VerLoteNoMapa(i.lote);
            y += 22;

            if (!i.Pronto)
            {
                Barra(new Rect(x, y, w, 8), (float)i.progresso, AzulImposto);
                y += 14;
                GUI.Label(new Rect(x, y, w, 18), i.fase == "building" ? $"{i.progresso * 100:0}% · pronta em {Impostos.Falta(i.prontoEm)}" : "Esperando o pagamento da obra.", new GUIStyle(texto) { fontSize = 12 });
                return FimDoCartao(a, i.id, y + 24);
            }

            if (i.tipo == "modular")
            {
                if (Toque(new Rect(x, y, w, 28), "Reformar no SCC Builder", new GUIStyle(botao) { fontSize = 12 })) MontarCasa(i.lote);
                y += 36;
            }
            // A renda por dia: só nas casas (os negócios de lazer e o hotel recebem dos clientes; a modular rende o aluguel).
            else if (i.casa)
            {
                GUI.Label(new Rect(x, y, w, 18), i.produz ? $"Rende {Fazenda.Br(i.rendaDia * (decimal)i.fator)} THALER por dia" : "Parada: repare para voltar a render",
                    new GUIStyle(texto) { fontSize = 12, normal = { textColor = i.produz ? Color.white : VermelhoImposto } });
                y += 20;
                var antes = GUI.enabled;
                GUI.enabled = i.acumulado > 0 && !g.Ocupado;
                if (Toque(new Rect(x, y, w, 30), i.acumulado > 0 ? $"Coletar {Fazenda.Br(i.acumulado)} THALER" : "Nada para coletar ainda", new GUIStyle(GUI.enabled ? botao : botaoCinza) { fontSize = 12 }))
                    StartCoroutine(AgirImovel(g.Coletar(sessao, i)));
                GUI.enabled = antes;
                y += 36;
                if (i.cheio)
                {
                    GUI.Label(new Rect(x, y, w, 16), $"Cheio: passou de {g.DiasDeRenda} dias sem coletar.", new GUIStyle(pequeno) { normal = { textColor = LaranjaImposto } });
                    y += 18;
                }
            }

            // A conservação e o reparo.
            GUI.Label(new Rect(x, y, w, 16), $"Conservação {i.desgaste:0}%", new GUIStyle(texto) { fontSize = 12 });
            y += 20;
            Barra(new Rect(x, y, w, 6), (float)i.desgaste / 100f, i.desgaste < g.DesgasteMinimo ? VermelhoImposto : i.desgaste < 60 ? LaranjaImposto : VerdeImposto);
            y += 14;
            if (i.reparo > 0)
            {
                if (BotaoImovel(new Rect(x, y, w, 26), "reparo-" + i.id, "Reparar", i.reparo)) StartCoroutine(AgirImovel(g.Obra(sessao, i, "repair")));
                y += 34;
            }

            // A Prefeitura e os serviços: uma linha para cada, com o botão ao lado.
            y = LinhaServico(x, y, w, "Prefeitura", i.regularizado ? "regularizado" : "não regularizado", i.regularizado, i.regularizado ? null : "regularize", "Regularizar", i.regularizacao, true, i);
            y = LinhaServico(x, y, w, "Água", Ate(i.aguaAte), EmDia(i.aguaAte), "water", $"+{g.DiasDeServico} dias", i.agua, g.PodeServico(i.aguaAte), i);
            y = LinhaServico(x, y, w, "Energia", Ate(i.luzAte), EmDia(i.luzAte), "power", $"+{g.DiasDeServico} dias", i.luz, g.PodeServico(i.luzAte), i);

            y = Melhorar(x, y, w, i, i.proximoNivel, "upgrade", negrito, pequeno);
            y = Melhorar(x, y, w, i, i.proximoTipo, "retype", negrito, pequeno);
            if (i.casa) y = AluguelDaCasa(x, y + 4, w, i, negrito, pequeno);
            return FimDoCartao(a, i.id, y + 4);
        }

        /// <summary>O próximo nível ou a troca de tipo, com a renda nova e o custo.</summary>
        float Melhorar(float x, float y, float w, MeusImoveis.Imovel i, MeusImoveis.Melhoria m, string obra, GUIStyle negrito, GUIStyle pequeno)
        {
            if (m == null) return y;
            y += 4;
            GUI.Label(new Rect(x, y, w, 18), m.rotulo, negrito);
            var info = !m.pode ? "depois do último nível" : m.rendaDia > 0 ? $"rende {Fazenda.Br(m.rendaDia)}/dia" : "";
            GUI.Label(new Rect(x, y, w, 18), info, new GUIStyle(pequeno) { alignment = TextAnchor.MiddleRight });
            y += 20;
            if (m.pode)
            {
                if (BotaoImovel(new Rect(x, y, w, 26), $"{obra}-{i.id}", obra == "retype" ? "Trocar de tipo" : "Subir de nível", m.custo)) StartCoroutine(AgirImovel(imoveis.Obra(sessao, i, obra)));
                y += 30;
            }
            return y;
        }

        float LinhaServico(float x, float y, float w, string nome, string estado, bool ok, string obra, string rotulo, decimal custo, bool pode, MeusImoveis.Imovel i)
        {
            GUI.Label(new Rect(x, y, w * 0.4f, 16), nome, new GUIStyle(texto) { fontSize = 12 });
            GUI.Label(new Rect(x, y + 14, w * 0.4f, 14), estado, new GUIStyle(mudo) { fontSize = 10, normal = { textColor = ok ? VerdeImposto : LaranjaImposto } });
            if (obra != null)
            {
                var wb = w * 0.6f;
                if (BotaoImovel(new Rect(x + w - wb, y + 2, wb, 26), $"{obra}-{i.id}", pode ? rotulo : "Pago adiantado", custo, pode)) StartCoroutine(AgirImovel(imoveis.Obra(sessao, i, obra)));
            }
            return y + 34;
        }

        /// <summary>O aluguel da casa para outros jogadores: o preço por dia, pôr e tirar.</summary>
        float AluguelDaCasa(float x, float y, float w, MeusImoveis.Imovel i, GUIStyle negrito, GUIStyle pequeno)
        {
            var g = imoveis;
            GUI.Label(new Rect(x, y, w, 18), "Alugar para jogadores", negrito);
            y += 20;
            var linha = i.alugadaAte is DateTime ate ? $"Alugada até {ate.ToLocalTime():dd/MM HH:mm}: até lá, não é a sua moradia."
                : !i.regular ? "Regularize e pague água e energia: sem isso, ninguém consegue alugar."
                : i.aluguelDia is decimal v ? $"Para alugar por {Fazenda.Br(v)} por dia. Você recebe 90%."
                : "Você recebe 90% do aluguel; 10% vão para a Prefeitura.";
            var h = pequeno.CalcHeight(new GUIContent(linha), w);
            GUI.Label(new Rect(x, y, w, h), linha, pequeno);
            y += h + 4;
            if (!aluguelDigitado.TryGetValue(i.id, out var dig)) dig = i.aluguelDia is decimal d ? d.ToString("0.##", Formato.Br) : "20";
            var temOferta = i.aluguelDia != null;
            var wc = w * 0.3f;
            aluguelDigitado[i.id] = Campo(new Rect(x, y, wc, 28), dig, 6, PetCampo);
            var valido = decimal.TryParse(dig, NumberStyles.AllowDecimalPoint, Formato.Br, out var preco) && preco >= 1 && preco <= 500;
            var antes = GUI.enabled;
            GUI.enabled = antes && valido && !g.Ocupado;
            var wb = temOferta ? (w - wc - 12) / 2 : w - wc - 6;
            if (Toque(new Rect(x + wc + 6, y, wb, 28), !valido ? "De 1 a 500" : temOferta ? "Mudar" : "Pôr para alugar", new GUIStyle(GUI.enabled ? botao : botaoCinza) { fontSize = 11 }))
                StartCoroutine(AgirImovel(g.PorParaAlugar(sessao, i, preco)));
            GUI.enabled = antes && !g.Ocupado;
            if (temOferta && Toque(new Rect(x + wc + 12 + wb, y, wb, 28), "Tirar", new GUIStyle(botaoCinza) { fontSize = 11 }))
                StartCoroutine(AgirImovel(g.PorParaAlugar(sessao, i, null)));
            GUI.enabled = antes;
            return y + 32;
        }

        /// <summary>
        /// Abre o SCC Builder no lote, com a sessão do jogo no fragmento da URL (não vai para o servidor nem para o registro
        /// dele; a página o tira do endereço ao abrir).
        /// </summary>
        void MontarCasa(int lote)
        {
            if (!sessao || !sessao.Logado) return;
            if (Sessao.AbrirNavegador) Application.OpenURL($"{Api.Construtor}?modo=casa&lote={lote}#token={UnityEngine.Networking.UnityWebRequest.EscapeURL(sessao.Token)}");
            imoveis.Mensagem = "O SCC Builder abriu no navegador. Monte a casa, cerque o lote e compre por lá.";
        }

        float CartaoTerreno(Rect a, MeusImoveis.Terreno t, GUIStyle pequeno)
        {
            var g = imoveis;
            var chave = "lote-" + t.lote;
            GUI.Box(new Rect(a.x, a.y, a.width, alturaCartao.TryGetValue(chave, out var alt) ? alt : 80), GUIContent.none, cartao);
            var x = a.x + 14;
            var w = a.width - 28;
            var y = a.y + 10;
            GUI.Label(new Rect(x, y, w - 84, 18), CodigoLote(t.lote), new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            if (Toque(new Rect(a.xMax - 98, y - 1, 84, 20), "Ver no mapa", new GUIStyle(azul) { fontSize = 11, alignment = TextAnchor.MiddleRight })) VerLoteNoMapa(t.lote);
            y += 24;
            if (t.zona == "residential" || t.zona == "mixed")
            {
                GUI.Label(new Rect(x, y, w, 18), "Casa modular", new GUIStyle(texto) { fontSize = 13 });
                GUI.Label(new Rect(x, y + 17, w, 16), "você monta peça por peça · pronta na hora", pequeno);
                y += 36;
                if (Toque(new Rect(x, y, w, 28), "Montar no SCC Builder", new GUIStyle(botao) { fontSize = 12 })) MontarCasa(t.lote);
                y += 34;
            }
            var tipos = g.Cabem(t).ToList();
            if (tipos.Count == 0)
            {
                var nada = cidade && t.lote >= 0 && cidade.EhRural(t.lote) ? "Área rural: use o app Fazenda." : "A zona deste lote não aceita as construções do jogo.";
                GUI.Label(new Rect(x, y, w, 30), nada, pequeno);
                y += 30;
            }
            foreach (var tipo in tipos)
            {
                GUI.Label(new Rect(x, y, w, 18), tipo.rotulo, new GUIStyle(texto) { fontSize = 13 });
                var ganho = tipo.rendaDia > 0 ? $"rende {Fazenda.Br(tipo.rendaDia)}/dia" : tipo.entrada > 0 ? $"entrada {Fazenda.Br(tipo.entrada)}" : "diária dos hóspedes";
                GUI.Label(new Rect(x, y + 17, w, 16), $"{ganho} · obra de {tipo.minutos / 60} h", pequeno);
                y += 36;
                if (BotaoImovel(new Rect(x, y, w, 28), $"obra-{t.lote}-{tipo.codigo}", "Construir", tipo.preco)) StartCoroutine(AgirImovel(g.Construir(sessao, t, tipo)));
                y += 34;
            }
            return FimDoCartao(a, chave, y);
        }

        float FimDoCartao(Rect a, string chave, float y)
        {
            alturaCartao[chave] = y + 6 - a.y;
            return y + 6;
        }

        void Barra(Rect r, float t, Color cor)
        {
            GUI.Box(r, GUIContent.none, Fatia(3, new Color(1, 1, 1, 0.14f)));
            var l = r.width * Mathf.Clamp01(t);
            if (l > 4) GUI.Box(new Rect(r.x, r.y, l, r.height), GUIContent.none, Fatia(3, cor));
        }

        static bool EmDia(DateTime? ate) => ate is DateTime d && d > DateTime.UtcNow;

        static string Ate(DateTime? ate) => ate is not DateTime d ? "desligada" : EmDia(ate) ? $"até {d.ToLocalTime():dd/MM/yy}" : $"venceu em {d.ToLocalTime():dd/MM/yy}";

        /// <summary>Na aba Morar: as casas de outros jogadores para alugar (as mais baratas primeiro).</summary>
        float CasasDeJogadores(Rect a, float y)
        {
            var lista = imoveis.ParaAlugar.Where(c => !c.minha).Take(20).ToList();
            if (lista.Count == 0) return y;
            y += 4;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Casas de jogadores", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 24;
            var antes = GUI.enabled;
            foreach (var c in lista)
            {
                var cc = c;
                GUI.enabled = antes && !imoveis.Ocupado && c.regular;
                var detalhe = c.alugadaPorMim ? $"Você aluga até {c.ate?.ToLocalTime():dd/MM}" : !c.regular ? "Sem água, energia ou regularização" : $"Nível {c.nivel} · {CodigoLote(c.lote)}";
                y = OpcaoCasa(a, y, $"casa:{c.id}", c.rotulo, detalhe, c.diaria, () => StartCoroutine(AgirImovel(imoveis.Alugar(sessao, cc, diasCasa), true)));
            }
            GUI.enabled = antes;
            return y;
        }
    }
}
