// O app Fazenda no celular (a outra parte do Celular): a lavoura e a criação do slot da Prefeitura. Os dados vêm da Fazenda.
// - Sem fazenda: o que o slot traz e o botão de compra.
// - Lavoura: a estação, o nível (colheitas e subir) e os 4 canteiros: arar, escolher a cultura e plantar, esperar, colher
//   para a despensa.
// - Criação: o galinheiro (limpo ou não), coletar ovos e leite, a chocadeira e os animais (alimentar com o milho ou o
//   trigo da despensa, abater o adulto), e comprar animais.
// - Loja: as máquinas e as estruturas, com o que já tem.
// Tudo que cobra ou não volta atrás pede dois toques: o primeiro mostra o valor, o segundo confirma.
//
// - Reprodução: o melhor casal de cada espécie (aves: galinha e galo), com 1 milho ou trigo da despensa.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS, como o app Mercado).
using System.Collections;
using System.Linq;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Fazenda fazenda = new Fazenda();
        public Fazenda Fazenda => fazenda;
        string abaFazenda = "lavoura", confirmaFazenda;
        int canteiroEscolhido;
        Vector2 rolagemFazenda;
        float alturaFazenda = 600;

        static readonly Color VerdeFazenda = Hex(0x30D158), LaranjaFazenda = Hex(0xFF9F0A);

        void AbrirFazenda()
        {
            fazenda.Mensagem = null;
            confirmaFazenda = null;
            canteiroEscolhido = 0;
            rolagemFazenda = Vector2.zero;
            StartCoroutine(fazenda.Atualizar(sessao));
        }

        void FazendaApp(Rect a)
        {
            var y = Cabecalho(a, "Fazenda");
            if (!Logado(a, ref y)) return;
            var f = fazenda;
            if (!f.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return;
            }
            if (f.Tem)
            {
                var abas = new[] { ("lavoura", "Lavoura"), ("criacao", "Criação"), ("loja", "Loja") };
                var la = a.width / abas.Length;
                for (var i = 0; i < abas.Length; i++)
                {
                    var (id, nome) = abas[i];
                    var cor = GUI.color;
                    GUI.color = abaFazenda == id ? Color.white : new Color(1, 1, 1, 0.55f);
                    if (GUI.Button(new Rect(a.x + i * la, y, la, 24), nome, new GUIStyle(texto) { alignment = TextAnchor.MiddleCenter, fontStyle = abaFazenda == id ? FontStyle.Bold : FontStyle.Normal }))
                    {
                        abaFazenda = id;
                        rolagemFazenda = Vector2.zero;
                        f.Mensagem = null;
                        confirmaFazenda = null;
                        canteiroEscolhido = 0;
                    }
                    GUI.color = cor;
                }
                var ia = System.Array.FindIndex(abas, x => x.Item1 == abaFazenda);
                GUI.Box(new Rect(a.x + ia * la + 8, y + 24, la - 16, 2), GUIContent.none, barraCheia);
                y += 32;
            }

            var msgA = string.IsNullOrEmpty(f.Mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemFazenda = GUI.BeginScrollView(caixa, rolagemFazenda, new Rect(0, 0, largura, alturaFazenda));
            var r = new Rect(0, 0, largura, 10000);
            var fim = !f.Tem ? SemFazenda(r) : abaFazenda == "criacao" ? Criacao(r) : abaFazenda == "loja" ? LojaFazenda(r) : Lavoura(r);
            alturaFazenda = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), f.Mensagem, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        /// <summary>
        /// O botão de uma ação: com `preco` (ou `confirmar`), o primeiro toque arma e mostra o valor; o segundo faz.
        /// Devolve verdadeiro quando é para fazer.
        /// </summary>
        bool BotaoFazenda(Rect r, string chave, string rotulo, decimal? preco, bool pode, bool confirmar = false, bool curto = false)
        {
            var antes = GUI.enabled;
            var saldo = !preco.HasValue || preco.Value <= sessao.Thaler;
            var ok = pode && saldo && !fazenda.Ocupado;
            GUI.enabled = ok;
            var armado = confirmaFazenda == chave;
            var precisa = preco.HasValue || confirmar;
            var nome = !pode ? (preco.HasValue && !curto ? $"{rotulo} · {Fazenda.Br(preco.Value)}" : rotulo)
                : !saldo ? (curto ? "Sem saldo" : $"Sem saldo · {Fazenda.Br(preco.Value)}")
                : armado ? (preco.HasValue ? (curto ? "Confirmar" : $"Confirmar · {Fazenda.Br(preco.Value)}") : curto ? "Confirmar" : $"Confirmar: {rotulo.ToLowerInvariant()}")
                : preco.HasValue && !curto ? $"{rotulo} · {Fazenda.Br(preco.Value)}" : rotulo;
            var clicou = GUI.Button(r, nome, ok ? botao : botaoCinza);
            GUI.enabled = antes;
            if (!clicou) return false;
            if (precisa && !armado)
            {
                confirmaFazenda = chave;
                fazenda.Mensagem = null;
                return false;
            }
            confirmaFazenda = null;
            return true;
        }

        void Fazer(IEnumerator pedido) => StartCoroutine(pedido);

        float SemFazenda(Rect a)
        {
            var f = fazenda;
            var y = a.y;
            var c = new Rect(a.x, y, a.width, 168);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 10, c.width - 28, 20), "Slot da Prefeitura", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 14, c.y + 32, c.width - 28, 92),
                $"4 canteiros para plantar frutas e grãos e espaço para criar galinhas, porcos e gado. A colheita vai para a despensa do avatar. Sementes de {Fazenda.Br(f.PrecoSemente)} THALER; arar pede enxada (ou contrate por {Fazenda.Br(f.PrecoAragem)}).",
                new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
            if (BotaoFazenda(new Rect(c.x + 10, c.yMax - 38, c.width - 20, 28), "slot", "Comprar a fazenda", f.PrecoSlot, true)) Fazer(f.ComprarSlot(sessao));
            y += c.height + 10;
            y = LugarDaFazenda(a, y);
            return y + 4;
        }

        /// <summary>
        /// Onde a fazenda fica no mapa: no sítio da área rural do jogador (FazendaMapa.cs), com "Ver no mapa"; sem sítio,
        /// o aviso para comprar um.
        /// </summary>
        float LugarDaFazenda(Rect a, float y)
        {
            var fm = FazendaMapa.Atual;
            if (fm && fm.Lote >= 0)
            {
                GUI.Label(new Rect(a.x, y, a.width - 110, 30), $"No mapa: sítio {cidade.Codigo(fm.Lote)}, na área rural.", new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
                if (GUI.Button(new Rect(a.xMax - 104, y, 104, 26), "Ver no mapa", botao))
                {
                    var hud = FindAnyObjectByType<HudCidade>();
                    if (hud)
                    {
                        // Volta ao mapa (o celular só existe na rua) e mostra o sítio, com a ficha aberta.
                        Fechar();
                        if (streetView) streetView.Sair();
                        hud.MostrarLote(fm.Lote);
                    }
                }
                return y + 36;
            }
            GUI.Label(new Rect(a.x, y, a.width, 46), "A fazenda fica no seu sítio da área rural. Compre um no mapa (as placas VENDE-SE em volta da cidade): a fazenda aparece lá.", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            return y + 50;
        }

        // ------------------------------------------------------------ lavoura

        float Lavoura(Rect a)
        {
            var f = fazenda;
            var y = a.y;
            // A estação e o nível.
            var c = new Rect(a.x, y, a.width, 92);
            GUI.Box(c, GUIContent.none, cartao);
            var meia = (c.width - 28) / 2;
            GUI.Label(new Rect(c.x + 14, c.y + 8, meia, 16), "Estação", new GUIStyle(mudo) { fontSize = 11 });
            GUI.Label(new Rect(c.x + 14, c.y + 24, meia, 22), f.Estacao, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 16 });
            GUI.Label(new Rect(c.x + 14, c.y + 46, meia, 16), $"colheita ×{f.FatorEstacao:0.##}" + (f.EstacaoAte is System.DateTime t ? $" · até {t.ToLocalTime():dd/MM}" : ""), new GUIStyle(mudo) { fontSize = 10 });
            GUI.Label(new Rect(c.x + 14 + meia, c.y + 8, meia, 16), "Nível", new GUIStyle(mudo) { fontSize = 11 });
            GUI.Label(new Rect(c.x + 14 + meia, c.y + 24, meia, 22), $"{f.Nivel} de 3", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 16 });
            GUI.Label(new Rect(c.x + 14 + meia, c.y + 46, meia, 16), f.Nivel >= 3 ? "nível máximo" : $"{Mathf.Min(f.ColheitasNoNivel, f.ColheitasPorNivel)}/{f.ColheitasPorNivel} colheitas", new GUIStyle(mudo) { fontSize = 10 });
            if (f.Nivel < 3 && f.PrecoSubir.HasValue)
            {
                if (!f.PodeSubir)
                    GUI.Label(new Rect(c.x + 14, c.y + 66, c.width - 28, 18), $"Nível {f.Nivel + 1}: {f.ColheitasPorNivel} colheitas + {Fazenda.Br(f.PrecoSubir.Value)}", new GUIStyle(mudo) { fontSize = 10 });
                else if (BotaoFazenda(new Rect(c.x + 10, c.y + 64, c.width - 20, 22), "nivel", $"Subir para o nível {f.Nivel + 1}", f.PrecoSubir, true)) Fazer(f.SubirNivel(sessao));
            }
            y += c.height + 10;
            y = LugarDaFazenda(a, y);

            var enxada = f.MinhasMaquinas.Contains("enxada");
            var agricultor = sessao.TemAvatar && f.Agricultores.Contains(sessao.ProfissaoCodigo ?? "");
            if (!enxada)
            {
                GUI.Label(new Rect(a.x, y, a.width, 30), "Arar precisa de enxada: compre na aba Loja.", new GUIStyle(texto) { fontSize = 11, wordWrap = true, normal = { textColor = LaranjaFazenda } });
                y += 30;
            }
            foreach (var p in f.Canteiros) y = CartaoCanteiro(a, y, p, enxada, agricultor);
            GUI.Label(new Rect(a.x, y, a.width, 30), "Preços, tempos e riscos provisórios, à espera do game designer.", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            return y + 34;
        }

        float CartaoCanteiro(Rect a, float y, Fazenda.Canteiro p, bool enxada, bool agricultor)
        {
            var f = fazenda;
            var escolhendo = canteiroEscolhido == p.indice && p.arado && p.cultura == null;
            var linhas = escolhendo ? Mathf.CeilToInt(f.Plantaveis.Count / 2f) : 0;
            var c = new Rect(a.x, y, a.width, 88 + linhas * 32);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 20), $"Canteiro {p.indice}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            string estado;
            if (p.cultura != null && p.pronto) estado = $"{Fazenda.NomeCultura(p.cultura)} pronto: {p.unidades} un.{(p.dano != null ? " " + Fazenda.NomeDano(p.dano) : "")}";
            else if (p.cultura != null) estado = $"{Fazenda.NomeCultura(p.cultura)} crescendo · pronto {(p.prontoEm is System.DateTime t ? t.ToLocalTime().ToString("dd/MM 'às' HH:mm") : "logo")}";
            else if (p.arado)
            {
                var armada = escolhendo ? f.Plantaveis.Find(k => confirmaFazenda == $"plantar{p.indice}:{k.codigo}") : null;
                estado = armada != null ? $"{Fazenda.NomeCultura(armada.codigo)}: {armada.dias:0.#} dia(s) · semente {Fazenda.Br(f.PrecoSemente)}" : "Arado: escolha a cultura.";
            }
            else estado = "Terra sem arar.";
            GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 28, 18), estado, new GUIStyle(mudo) { fontSize = 11, normal = { textColor = p.pronto ? VerdeFazenda : mudo.normal.textColor } });
            var b = new Rect(c.x + 10, c.y + 52, c.width - 20, 28);
            if (p.cultura != null && p.pronto)
            {
                if (BotaoFazenda(b, "colher" + p.indice, $"Colher {p.unidades} un.", null, sessao.TemAvatar)) Fazer(f.Colher(sessao, p));
            }
            else if (p.cultura != null)
            {
                GUI.Label(b, "Crescendo: volte quando estiver pronto.", new GUIStyle(mudo) { fontSize = 11, alignment = TextAnchor.MiddleCenter });
            }
            else if (!p.arado)
            {
                if (agricultor)
                {
                    if (BotaoFazenda(b, "arar" + p.indice, "Arar (−1 de energia)", null, enxada)) Fazer(f.Arar(sessao, p, true));
                }
                else if (BotaoFazenda(b, "arar" + p.indice, "Contratar a aragem", f.PrecoAragem, enxada)) Fazer(f.Arar(sessao, p, false));
            }
            else
            {
                GUI.enabled = !f.Ocupado;
                if (GUI.Button(b, escolhendo ? "Escolha a semente abaixo" : "Plantar...", botao))
                {
                    canteiroEscolhido = escolhendo ? 0 : p.indice;
                    confirmaFazenda = null;
                }
                GUI.enabled = true;
                if (escolhendo)
                {
                    var w = (c.width - 20 - 6) / 2;
                    for (var i = 0; i < f.Plantaveis.Count; i++)
                    {
                        var k = f.Plantaveis[i];
                        var r = new Rect(c.x + 10 + (i % 2) * (w + 6), c.y + 88 + (i / 2) * 32, w, 26);
                        var chave = $"plantar{p.indice}:{k.codigo}";
                        var rot = Fazenda.NomeCultura(k.codigo);
                        if (BotaoFazenda(r, chave, rot, f.PrecoSemente, true, false, true))
                        {
                            canteiroEscolhido = 0;
                            Fazer(f.Plantar(sessao, p, k));
                        }
                    }
                }
            }
            return y + c.height + 8;
        }

        // ------------------------------------------------------------ criação

        float Criacao(Rect a)
        {
            var f = fazenda;
            var y = a.y;
            var temGalinheiro = f.MinhasEstruturas.Contains("galinheiro");
            var c = new Rect(a.x, y, a.width, 92);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 20), $"Rebanho: {f.Animais.Count} animal(is)", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            var galinheiro = !temGalinheiro ? "Sem galinheiro."
                : f.GalinheiroLimpo ? $"Galinheiro limpo{(f.LimpoAte is System.DateTime t ? $" até {t.ToLocalTime():dd/MM HH:mm}" : "")}."
                : "Galinheiro sujo: as galinhas não põem.";
            GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 28, 18), galinheiro + $" Guardado: {f.Guardado}.", new GUIStyle(mudo) { fontSize = 11, normal = { textColor = temGalinheiro && !f.GalinheiroLimpo ? LaranjaFazenda : mudo.normal.textColor } });
            var lb = (c.width - 28) / 2;
            if (BotaoFazenda(new Rect(c.x + 10, c.y + 54, lb, 28), "coletar", f.Guardado > 0 ? $"Coletar ({f.Guardado})" : "Nada a coletar", null, f.Guardado > 0 && sessao.TemAvatar)) Fazer(f.Coletar(sessao));
            if (BotaoFazenda(new Rect(c.x + 18 + lb, c.y + 54, lb, 28), "limpar", "Limpar", f.PrecoLimpeza, temGalinheiro && !f.GalinheiroLimpo)) Fazer(f.LimparGalinheiro(sessao));
            y += c.height + 10;

            if (f.MinhasEstruturas.Contains("chocadeira"))
            {
                var ovos = f.NaDespensa("ovos");
                var ch = new Rect(a.x, y, a.width, 52);
                GUI.Box(ch, GUIContent.none, cartao);
                GUI.Label(new Rect(ch.x + 14, ch.y + 8, ch.width - 150, 36), $"Chocadeira: 1 ovo vira pinto ({ovos} na despensa).", new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
                if (BotaoFazenda(new Rect(ch.xMax - 130, ch.y + 12, 120, 28), "chocar", "Chocar", null, ovos > 0 && sessao.TemAvatar, true)) Fazer(f.Chocar(sessao));
                y += ch.height + 10;
            }

            if (f.Animais.Count == 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 36), "Nenhum animal ainda. Compre abaixo (cada um precisa da sua estrutura, na aba Loja).", new GUIStyle(texto) { fontSize = 12, wordWrap = true });
                y += 40;
            }
            var comida = f.Racao.FirstOrDefault(x => f.NaDespensa(x) > 0);
            foreach (var an in f.Animais)
            {
                var ca = new Rect(a.x, y, a.width, 88);
                GUI.Box(ca, GUIContent.none, cartao);
                GUI.Label(new Rect(ca.x + 14, ca.y + 8, ca.width - 28, 20), an.rotulo + (an.ouro ? " · ovos de ouro" : ""), new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                var info = (an.adulto ? $"Adulto, nível {an.nivel}" : $"Filhote ({an.refeicoes}/3 refeições)") + (an.comeuHoje ? " · comeu hoje" : " · com fome")
                    + (an.guardado > 0 ? $" · {an.guardado} guardado(s)" : "") + (an.morreEm is System.DateTime m ? $" · até {m.ToLocalTime():dd/MM}" : "");
                GUI.Label(new Rect(ca.x + 14, ca.y + 28, ca.width - 28, 18), info, new GUIStyle(mudo) { fontSize = 10, normal = { textColor = an.comeuHoje ? mudo.normal.textColor : LaranjaFazenda } });
                var w = (ca.width - 28) / 2;
                var rotComer = an.comeuHoje ? "Já comeu" : comida == null ? "Sem milho ou trigo" : $"Dar {Fazenda.NomeCultura(comida).ToLowerInvariant()}";
                if (BotaoFazenda(new Rect(ca.x + 10, ca.y + 52, w, 28), "comer" + an.id, rotComer, null, !an.comeuHoje && comida != null && sessao.TemAvatar)) Fazer(f.Alimentar(sessao, an, comida));
                if (BotaoFazenda(new Rect(ca.x + 18 + w, ca.y + 52, w, 28), "abater" + an.id, "Abater", null, sessao.TemAvatar, true)) Fazer(f.Abater(sessao, an));
                y += ca.height + 8;
            }

            var casais = f.Casais(System.DateTime.UtcNow);
            if (casais.Count > 0)
            {
                var cr = new Rect(a.x, y, a.width, 30 + casais.Count * 46);
                GUI.Box(cr, GUIContent.none, cartao);
                GUI.Label(new Rect(cr.x + 14, cr.y + 8, cr.width - 28, 20), "Reprodução", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                var cy = cr.y + 32;
                foreach (var k in casais)
                {
                    var info = k.esperaAte is System.DateTime e ? $"descansa até {e.ToLocalTime():dd/MM HH:mm}" : comida == null ? "precisa de milho ou trigo" : $"gasta 1 {Fazenda.NomeCultura(comida).ToLowerInvariant()}";
                    GUI.Label(new Rect(cr.x + 14, cy, cr.width - 130, 18), k.rotulo, new GUIStyle(texto) { fontSize = 12 });
                    GUI.Label(new Rect(cr.x + 14, cy + 18, cr.width - 130, 16), info, new GUIStyle(mudo) { fontSize = 10 });
                    if (BotaoFazenda(new Rect(cr.xMax - 106, cy + 2, 96, 28), "cruzar" + k.especie, "Cruzar", null, k.esperaAte == null && comida != null && sessao.TemAvatar, true, true)) Fazer(f.Reproduzir(sessao, k, comida));
                    cy += 46;
                }
                y += cr.height + 10;
            }

            GUI.Label(new Rect(a.x, y, a.width, 20), "Comprar animais", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 26;
            foreach (var r in f.Racas)
            {
                var falta = r.precisa.Where(x => !f.MinhasEstruturas.Contains(x)).Select(x => f.Estruturas.Find(e => e.codigo == x)?.rotulo ?? x).ToList();
                var cr = new Rect(a.x, y, a.width, 52);
                GUI.Box(cr, GUIContent.none, cartao);
                GUI.Label(new Rect(cr.x + 14, cr.y + 8, cr.width - 130, 20), r.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                GUI.Label(new Rect(cr.x + 14, cr.y + 28, cr.width - 130, 18), $"{Fazenda.Br(r.preco)} THALER" + (falta.Count == 0 ? "" : " · precisa de " + string.Join(" e ", falta).ToLowerInvariant()), new GUIStyle(mudo) { fontSize = 10 });
                if (BotaoFazenda(new Rect(cr.xMax - 106, cr.y + 12, 96, 28), "animal" + r.codigo, "Comprar", r.preco, falta.Count == 0, false, true)) Fazer(f.ComprarAnimal(sessao, r));
                y += cr.height + 8;
            }
            if (f.Diario.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Diário", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                y += 24;
                foreach (var d in f.Diario)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 30), d, new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
                    y += 30;
                }
            }
            GUI.Label(new Rect(a.x, y, a.width, 30), "Os animais comem milho ou trigo da despensa (plante na Lavoura). Cada filhote precisa de lugar na estrutura da espécie.", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            return y + 34;
        }

        // ------------------------------------------------------------ loja

        float LojaFazenda(Rect a)
        {
            var f = fazenda;
            var y = a.y;
            y = ListaLoja(a, y, "Máquinas", f.Maquinas, f.MinhasMaquinas, "maq", i => f.ComprarMaquina(sessao, i));
            y = ListaLoja(a, y + 6, "Estruturas", f.Estruturas, f.MinhasEstruturas, "est", i => f.ComprarEstrutura(sessao, i));
            return y;
        }

        float ListaLoja(Rect a, float y, string titulo, System.Collections.Generic.List<Fazenda.Item> itens, System.Collections.Generic.List<string> tem, string prefixo, System.Func<Fazenda.Item, IEnumerator> comprar)
        {
            GUI.Label(new Rect(a.x, y, a.width, 20), titulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 26;
            foreach (var i in itens)
            {
                var ja = tem.Contains(i.codigo);
                var c = new Rect(a.x, y, a.width, 52);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 130, 20), i.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 130, 18), $"{Fazenda.Br(i.preco)} THALER", new GUIStyle(mudo) { fontSize = 10 });
                if (ja) GUI.Label(new Rect(c.xMax - 116, c.y + 16, 102, 20), "Na fazenda", new GUIStyle(valor) { fontSize = 12, normal = { textColor = VerdeFazenda } });
                else if (BotaoFazenda(new Rect(c.xMax - 106, c.y + 12, 96, 28), prefixo + i.codigo, "Comprar", i.preco, true, false, true)) Fazer(comprar(i));
                y += c.height + 8;
            }
            return y;
        }
    }
}
