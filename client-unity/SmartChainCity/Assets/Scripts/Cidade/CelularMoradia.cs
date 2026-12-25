// O app Casa no celular (a outra parte do Celular): onde o avatar mora e a rotina de casa. Os dados vêm da Moradia.
// - Casa: a situação (com moradia regular o turno rende inteiro; sem, metade), a estadia paga e as casas próprias, o
//   sono (4 ou 8 h), a higiene (banho, ducha, dentes, mãos, cada uma a cada 4 h) e a refeição do hotel.
// - Morar: o aluguel no residencial da Prefeitura, o hotel do jogo (níveis 1 a 3, com refeições) e os hotéis de
//   jogador da cidade e as casas e os apartamentos de outros jogadores, por 1 a 30 dias; escolher e pagar são dois toques. Sair da
//   estadia não devolve o valor.
// - Imóveis: os imóveis e os lotes do jogador (CelularImoveis.cs).
// - Férias: as casas do bairro de férias, para alugar por dia, comprar e pôr para alugar (CelularFerias.cs).
// - Prédios: as unidades dos prédios, para comprar, vender e alugar (CelularPredios.cs).
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS, como o New Bank): título grande, abas, cartões e botões azuis.
using System.Linq;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Moradia moradia = new Moradia();
        /// <summary>O estado do app Casa (a moradia na cidade usa o mesmo).</summary>
        public Moradia Moradia => moradia;
        string abaCasa = "casa", escolhaCasa;
        int diasCasa = 7;
        bool confirmarSaida;
        Vector2 rolagemCasa;
        float alturaCasa = 600;

        static readonly Color VerdeCasa = Hex(0x30D158), LaranjaCasa = Hex(0xFF9F0A);

        void AbrirMoradia()
        {
            moradia.Mensagem = null;
            escolhaCasa = null;
            confirmarSaida = false;
            rolagemCasa = Vector2.zero;
            StartCoroutine(moradia.Atualizar(sessao));
            AbrirImoveis();
            AbrirPredios();
            AbrirFerias();
        }

        void MoradiaApp(Rect a)
        {
            var y = Cabecalho(a, "Casa");
            if (!Logado(a, ref y)) return;
            var m = moradia;

            var abas = new[] { ("casa", "Casa"), ("morar", "Morar"), ("ferias", "Férias"), ("imoveis", "Imóveis"), ("predios", "Prédios") };
            var la = a.width / abas.Length;
            for (var i = 0; i < abas.Length; i++)
            {
                var (id, nome) = abas[i];
                var cor = GUI.color;
                GUI.color = abaCasa == id ? Color.white : new Color(1, 1, 1, 0.55f);
                if (Toque(new Rect(a.x + i * la, y, la, 24), nome, new GUIStyle(texto) { alignment = TextAnchor.MiddleCenter, fontStyle = abaCasa == id ? FontStyle.Bold : FontStyle.Normal }))
                {
                    abaCasa = id;
                    rolagemCasa = Vector2.zero;
                    m.Mensagem = null;
                    imoveis.Mensagem = null;
                    unidades.Mensagem = null;
                    ferias.Mensagem = null;
                    casaFerias = 0;
                    confirmaFerias = null;
                    escolhaCasa = null;
                    confirmaImovel = null;
                    confirmarSaida = false;
                }
                GUI.color = cor;
            }
            GUI.Box(new Rect(a.x + Mathf.Max(0, System.Array.FindIndex(abas, b => b.Item1 == abaCasa)) * la + 8, y + 24, la - 16, 2), GUIContent.none, barraCheia);
            y += 32;

            // Quem ainda não tem avatar não tem moradia para ler, mas pode ter lotes e imóveis.
            if (abaCasa != "imoveis" && abaCasa != "predios" && abaCasa != "ferias" && !m.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), sessao.TemAvatar ? "Lendo..." : "Crie o seu avatar para morar na cidade.", mudo);
                return;
            }
            var msg = abaCasa == "imoveis" ? imoveis.Mensagem : abaCasa == "predios" ? unidades.Mensagem : abaCasa == "ferias" ? ferias.Mensagem : m.Mensagem;
            var msgA = string.IsNullOrEmpty(msg) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemCasa = Rolar(caixa, rolagemCasa, new Rect(0, 0, largura, alturaCasa));
            var r = new Rect(0, 0, largura, 10000);
            var fim = abaCasa == "imoveis" ? CasaImoveis(r) : abaCasa == "predios" ? CasaPredios(r) : abaCasa == "ferias" ? CasaFerias(r) : abaCasa == "morar" ? CasaMorar(r) : CasaRotina(r);
            alturaCasa = Mathf.Max(fim, caixa.height);
            FimDeRolar();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), msg, new GUIStyle(texto) { fontSize = 12, wordWrap = true });
        }

        float CasaRotina(Rect a)
        {
            var m = moradia;
            var y = a.y;
            GUI.enabled = !m.Ocupado;

            // A situação: a moradia e o fator do turno.
            var alt = 92 + m.Casas.Count * 18;
            var c = new Rect(a.x, y, a.width, alt);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 16), "Onde você mora", new GUIStyle(mudo) { fontSize = 11 });
            var nome = m.Atual != null ? m.NomeEstadia(m.Atual) : m.Casas.Any(h => h.regular) ? "Casa própria" : "Sem moradia regular";
            GUI.Label(new Rect(c.x + 14, c.y + 24, c.width - 28, 22), nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 14, c.y + 46, c.width - 28, 18), m.Atual != null ? $"Até {m.Atual.ate?.ToLocalTime():dd/MM HH:mm}" : m.TemMoradia ? "" : "Alugue ou vá para um hotel na aba Morar.",
                new GUIStyle(mudo) { fontSize = 11 });
            GUI.Label(new Rect(c.x + 14, c.y + 64, c.width - 28, 18), m.TemMoradia ? "O turno rende inteiro" : $"O turno e o sono rendem {m.FatorSemMoradia * 100:0}%",
                new GUIStyle(texto) { fontSize = 12, normal = { textColor = m.TemMoradia ? VerdeCasa : LaranjaCasa } });
            var cy = c.y + 84;
            foreach (var h in m.Casas)
            {
                GUI.Label(new Rect(c.x + 14, cy, c.width - 28, 18), $"{h.rotulo}{(h.arrendada ? " (alugada)" : "")} · {(h.regular ? "regular" : "irregular")}", new GUIStyle(mudo) { fontSize = 11 });
                cy += 18;
            }
            y += alt + 8;

            // O sono.
            var s = new Rect(a.x, y, a.width, 112);
            GUI.Box(s, GUIContent.none, cartao);
            GUI.Label(new Rect(s.x + 14, s.y + 8, s.width - 28, 20), "Dormir", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            string linha;
            if (m.Dormindo) linha = $"Dormindo até {m.DormindoAte?.ToLocalTime():HH:mm}: acorda com +{m.EnergiaAoAcordar} de energia.";
            else if (m.PrecisaDormir) linha = $"Acordado há 16 h ou mais: precisa dormir antes de trabalhar. Energia {m.Energia}/10.";
            else linha = $"Energia {m.Energia}/10" + (m.DormirAte is System.DateTime d ? $" · precisa dormir até {d.ToLocalTime():dd/MM HH:mm}" : "");
            GUI.Label(new Rect(s.x + 14, s.y + 28, s.width - 28, 36), linha, new GUIStyle(mudo) { fontSize = 11, wordWrap = true, normal = { textColor = m.PrecisaDormir ? LaranjaCasa : mudo.normal.textColor } });
            var n = Mathf.Max(1, m.HorasDeSono.Count);
            var lb = (s.width - 20 - (n - 1) * 8) / n;
            GUI.enabled = !m.Ocupado && !m.Dormindo;
            for (var i = 0; i < m.HorasDeSono.Count; i++)
            {
                var h = m.HorasDeSono[i];
                if (Toque(new Rect(s.x + 10 + i * (lb + 8), s.y + 72, lb, 30), h >= 8 ? $"Dormir {h} h" : $"Cochilar {h} h", botao)) StartCoroutine(m.Dormir(sessao, h));
            }
            GUI.enabled = !m.Ocupado;
            y += s.height + 8;

            // A higiene.
            var hi = new Rect(a.x, y, a.width, 52 + m.Tarefas.Count * 34);
            GUI.Box(hi, GUIContent.none, cartao);
            GUI.Label(new Rect(hi.x + 14, hi.y + 8, hi.width - 28, 20), "Higiene", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(hi.x + 14, hi.y + 28, hi.width - 28, 16), m.TemMoradia ? $"Higiene {m.Higiene}/10 · cada uma a cada 4 h" : $"Higiene {m.Higiene}/10 · só com moradia regular", new GUIStyle(mudo) { fontSize = 11 });
            var ty = hi.y + 48;
            foreach (var t in m.Tarefas)
            {
                var livre = t.liberaEm == null || t.liberaEm <= System.DateTime.UtcNow;
                GUI.enabled = !m.Ocupado && livre && m.TemMoradia && !m.Dormindo;
                var rotulo = livre ? $"{t.rotulo} (+{t.higiene})" : $"{t.rotulo} · de novo às {t.liberaEm?.ToLocalTime():HH:mm}";
                if (Toque(new Rect(hi.x + 10, ty, hi.width - 20, 28), rotulo, livre && m.TemMoradia ? botao : botaoCinza)) StartCoroutine(m.FazerTarefa(sessao, t));
                ty += 34;
            }
            GUI.enabled = !m.Ocupado;
            y += hi.height + 8;

            // A refeição do hotel.
            if (m.Atual != null && m.Atual.tipo == "hotel")
            {
                var rf = new Rect(a.x, y, a.width, 76);
                GUI.Box(rf, GUIContent.none, cartao);
                GUI.Label(new Rect(rf.x + 14, rf.y + 8, rf.width - 28, 20), $"Refeição do hotel · {m.Atual.refeicoesHoje} hoje", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.enabled = !m.Ocupado && m.Atual.refeicoesHoje > 0 && !m.Dormindo;
                if (Toque(new Rect(rf.x + 10, rf.y + 38, rf.width - 20, 28), "Pedir a refeição", botao)) StartCoroutine(m.RefeicaoDoHotel(sessao));
                GUI.enabled = !m.Ocupado;
                y += rf.height + 8;
            }
            GUI.enabled = true;
            return y + 8;
        }

        float CasaMorar(Rect a)
        {
            var m = moradia;
            var y = a.y;
            GUI.enabled = !m.Ocupado;

            // Os dias (1 a 30).
            var d = new Rect(a.x, y, a.width, 64);
            GUI.Box(d, GUIContent.none, cartao);
            GUI.Label(new Rect(d.x + 14, d.y + 8, d.width - 28, 18), $"Por quantos dias: {diasCasa}", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            var atalhos = new[] { 1, 3, 7, 15, m.MaxDias };
            var la = (d.width - 20 - (atalhos.Length - 1) * 6) / atalhos.Length;
            for (var i = 0; i < atalhos.Length; i++)
            {
                var sel = diasCasa == atalhos[i];
                if (Toque(new Rect(d.x + 10 + i * (la + 6), d.y + 32, la, 24), $"{atalhos[i]} d", sel ? botao : new GUIStyle(azul) { alignment = TextAnchor.MiddleCenter }))
                {
                    diasCasa = atalhos[i];
                    escolhaCasa = null;
                }
            }
            y += d.height + 8;

            if (m.Atual != null)
            {
                GUI.Label(new Rect(a.x, y, a.width, 44), $"Você já está em: {m.NomeEstadia(m.Atual)}, até {m.Atual.ate?.ToLocalTime():dd/MM}. Pagar a mesma soma os dias (até {m.MaxDias} adiantados); para trocar, saia antes.",
                    new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
                y += 50;
            }

            // O bairro de férias vem primeiro: uma casa inteira, no lugar do quarto de hotel.
            var livres = ferias.Casas.Where(k => k.paraAlugar && !k.alugadaPorMim).ToList();
            if (livres.Count > 0)
            {
                var f = new Rect(a.x, y, a.width, 58);
                GUI.Box(f, GUIContent.none, cartao);
                GUI.Label(new Rect(f.x + 14, f.y + 8, f.width - 44, 20), "Casas de férias", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
                GUI.Label(new Rect(f.x + 14, f.y + 28, f.width - 44, 26), $"{livres.Count} casa(s) mobiliada(s), desde {Ferias.Br(livres.Min(k => k.diaria ?? 0))}/dia", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
                GUI.Label(new Rect(f.xMax - 30, f.y + 16, 18, 24), "›", new GUIStyle(mudo) { fontSize = 18, alignment = TextAnchor.MiddleCenter });
                if (Toque(f, GUIContent.none, GUIStyle.none))
                {
                    abaCasa = "ferias";
                    abaFerias = "alugar";
                    casaFerias = 0;
                    rolagemCasa = Vector2.zero;
                }
                y += f.height + 8;
            }

            // As opções do jogo: o aluguel e os três níveis de hotel.
            GUI.Label(new Rect(a.x, y, a.width, 20), "Da cidade", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 24;
            y = OpcaoCasa(a, y, "aluguel:1", "Residencial", "Aluguel da Prefeitura: quarto, banheiro e cama", m.AluguelDia,
                () => StartCoroutine(m.Morar(sessao, "aluguel", 1, diasCasa)));
            foreach (var h in m.Niveis)
                y = OpcaoCasa(a, y, $"hotel:{h.nivel}", $"Hotel nível {h.nivel}", Refeicoes(h.refeicoes) + " por dia, incluídas", h.diaria,
                    () => StartCoroutine(m.Morar(sessao, "hotel", h.nivel, diasCasa)));

            // Os hotéis de jogador.
            var abertos = m.Hoteis.Where(h => h.aberto && h.diaria != null).ToList();
            if (abertos.Count > 0)
            {
                y += 4;
                GUI.Label(new Rect(a.x, y, a.width, 20), "Hotéis de jogadores", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
                y += 24;
                foreach (var h in abertos)
                {
                    var hh = h;
                    GUI.enabled = !m.Ocupado && !h.Lotado && !h.meu;
                    y = OpcaoCasa(a, y, $"jogador:{h.id}", h.rotulo, h.meu ? "Seu hotel" : h.Lotado ? "Lotado" : $"Nível {h.nivel} · {h.quartos - h.hospedes} livre(s) · {Refeicoes(h.refeicoes)}",
                        h.diaria.Value, () => StartCoroutine(m.MorarNoHotel(sessao, hh, diasCasa)));
                    GUI.enabled = !m.Ocupado;
                }
            }

            y = CasasDeJogadores(a, y);
            y = ApartamentosDeJogadores(a, y);

            // Sair da estadia paga.
            if (m.Atual != null)
            {
                y += 4;
                var label = confirmarSaida ? "Confirmar: sair sem reembolso" : "Sair da moradia paga";
                if (Toque(new Rect(a.x, y, a.width, 30), label, botaoCinza))
                {
                    if (confirmarSaida) StartCoroutine(m.Sair(sessao));
                    confirmarSaida = !confirmarSaida;
                }
                y += 38;
            }
            GUI.enabled = true;
            return y + 8;
        }

        static string Refeicoes(int n) => n == 1 ? "1 refeição" : $"{n} refeições";

        /// <summary>Um cartão de moradia: o primeiro toque escolhe e mostra o total; o segundo paga.</summary>
        float OpcaoCasa(Rect a, float y, string id, string nome, string detalhe, decimal diaria, System.Action pagar)
        {
            var sel = escolhaCasa == id;
            var c = new Rect(a.x, y, a.width, sel ? 92 : 58);
            GUI.Box(c, GUIContent.none, cartao);
            if (Toque(new Rect(c.x, c.y, c.width, 58), GUIContent.none, GUIStyle.none)) escolhaCasa = sel ? null : id;
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 120, 20), nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 13 });
            GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 120, 26), detalhe, new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            GUI.Label(new Rect(c.xMax - 110, c.y + 10, 96, 18), $"{diaria.ToString("N2", Formato.Br)}/dia", new GUIStyle(valor) { fontSize = 12 });
            if (sel)
            {
                var total = diaria * diasCasa;
                var ok = total <= sessao.Thaler;
                var antes = GUI.enabled;
                GUI.enabled = antes && ok;
                if (Toque(new Rect(c.x + 10, c.y + 58, c.width - 20, 28), ok ? $"Pagar {total.ToString("N2", Formato.Br)} THALER · {diasCasa} d" : "Saldo de THALER insuficiente", botao))
                {
                    escolhaCasa = null;
                    pagar();
                }
                GUI.enabled = antes;
            }
            return y + c.height + 8;
        }
    }
}
