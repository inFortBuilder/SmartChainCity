// Os eventos da cidade e o GamePass da temporada (E3.10) no Celular (app Eventos), pelas rotas do game-core:
// - GET /v1/events?job= (público): o evento da semana (um grupo de profissões com ×1,2 no turno), os 3 próximos e os de
//   data marcada (Natal, Carnaval), com o fator que vale para a profissão do avatar (os dois juntos, até ×1,5);
// - GET /v1/gamepass: a temporada, o nível (1 a 5, em SCITY), o corte de dano e o ganho a mais, os itens dos níveis e a
//   loja da temporada;
// - subir de nível: POST /v1/gamepass {level} (paga só a diferença, em SCITY); a loja: POST /v1/gamepass/shop/:code.
// A regra é do servidor (a chave da cobrança é o nível e o item: o clique repetido não cobra de novo); o app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Eventos
    {
        public sealed class Semana
        {
            public string nome, grupo;
            public double fator;
            public DateTime? inicio, fim;
            public readonly List<string> profissoes = new List<string>();
        }

        public sealed class Data
        {
            public string codigo, rotulo, descricao;
            public double fator;
            public bool todas;
            public DateTime? inicio, fim;
            public readonly List<string> profissoes = new List<string>();
            public readonly List<string> grupos = new List<string>();
        }

        public sealed class Item
        {
            public string codigo, rotulo, efeito; // earn | damage | cosmetic
            public double valor;
            public int nivel; // do GamePass (0: da loja)
            public bool liberado, aVenda, meu;
            public decimal preco; // SCITY, na loja
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;
        public bool UltimoOk { get; private set; }

        // Os eventos.
        public Semana Atual { get; private set; }
        public readonly List<Semana> Proximas = new List<Semana>();
        public Data DataAtual { get; private set; }
        public readonly List<Data> ProximasDatas = new List<Data>();
        /// <summary>O fator do turno para a profissão do avatar (a semana e a data juntas, até ×1,5); 1 sem avatar.</summary>
        public double FatorMeu { get; private set; } = 1;
        public double FatorSemanaMeu { get; private set; } = 1;
        public double FatorDataMeu { get; private set; } = 1;

        // O GamePass.
        public bool TemTemporada { get; private set; }
        public string Temporada { get; private set; }
        public DateTime? FimTemporada { get; private set; }
        public int Nivel { get; private set; }
        public int NivelMaximo { get; private set; }
        public decimal PrecoNivel { get; private set; }
        public double CortePorNivel { get; private set; }
        public double CorteDano { get; private set; }
        public double GanhoAMais { get; private set; }
        public readonly List<Item> Itens = new List<Item>();
        public readonly List<Item> Loja = new List<Item>();

        /// <summary>O preço, em SCITY, de subir do nível atual até o nível pedido.</summary>
        public decimal PrecoAte(int nivel) => Math.Max(0, nivel - Nivel) * PrecoNivel;

        public bool MinhaProfissao(Semana s, Sessao sessao) => s != null && sessao && s.profissoes.Contains(sessao.ProfissaoCodigo ?? "");

        public bool MinhaProfissao(Data d, Sessao sessao) => d != null && (d.todas || (sessao && d.profissoes.Contains(sessao.ProfissaoCodigo ?? "")));

        public IEnumerator Atualizar(Sessao s)
        {
            if (Ocupado) yield break;
            Ocupado = true;
            Api.Resposta ev = null, pass = null;
            var job = s && s.TemAvatar && !string.IsNullOrEmpty(s.ProfissaoCodigo) ? $"?job={Uri.EscapeDataString(s.ProfissaoCodigo)}" : "";
            yield return Api.Chamar(Api.Game, "/v1/events" + job, "GET", null, null, x => ev = x);
            yield return Api.Chamar(Api.Game, "/v1/gamepass", "GET", null, s && s.Logado ? s.Token : null, x => pass = x);
            Ocupado = false;
            Lido = true;
            if (ev != null && ev.Ok) LerEventos(ev.dados);
            if (pass != null && pass.Ok) LerPasse(pass.dados);
            Mensagem = ev != null && !ev.Ok ? ev.erro : pass != null && !pass.Ok ? pass.erro : null;
        }

        /// <summary>Sobe o GamePass até o nível (paga só a diferença, em SCITY).</summary>
        public IEnumerator Subir(Sessao s, int nivel) =>
            Pedir(s, "/v1/gamepass", new Dictionary<string, object> { ["level"] = nivel },
                d => $"GamePass nível {Json.Numero(d, "level")}: −{Banco.Scity(Json.Texto(d, "wei", "0")).ToString("N2", Formato.Br)} SCITY. {Vantagens(d)}");

        /// <summary>Compra um item da loja da temporada, em SCITY.</summary>
        public IEnumerator Comprar(Sessao s, Item i) =>
            Pedir(s, $"/v1/gamepass/shop/{Uri.EscapeDataString(i.codigo)}", null,
                d => $"{i.rotulo}: −{Banco.Scity(Json.Texto(d, "wei", "0")).ToString("N2", Formato.Br)} SCITY. {Vantagens(d)}");

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, Func<object, string> ok)
        {
            UltimoOk = false;
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, caminho, "POST", corpo ?? new Dictionary<string, object>(), s.Token, x => r = x);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            UltimoOk = r.Ok;
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        static string Vantagens(object d)
        {
            var corte = Json.Numero(d, "damage_cut");
            var ganho = Json.Numero(d, "earn_bonus");
            return $"Dano no turno −{Math.Round(corte * 100)}%{(ganho > 0 ? $", ganho +{Math.Round(ganho * 100)}%" : "")}.";
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_scity" => "Saldo de SCITY insuficiente.",
            "gamepass_disabled" or "ledger_unavailable" => "O GamePass está fechado agora.",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        /// <summary>O efeito do item em palavras: "+3% no ganho", "−5% de dano" ou nada (cosmético).</summary>
        public static string Efeito(Item i) => i.efeito switch
        {
            "earn" => $"+{Math.Round(i.valor * 100)}% no ganho",
            "damage" => $"−{Math.Round(i.valor * 100)}% de dano",
            _ => "distintivo",
        };

        static Semana LerSemana(object x)
        {
            if (x == null) return null;
            var s = new Semana
            {
                nome = Json.Texto(x, "name"),
                grupo = Json.Texto(x, "group_label"),
                fator = Json.Numero(x, "factor", 1),
                inicio = Moradia.Data(Json.Texto(x, "starts_at", null)),
                fim = Moradia.Data(Json.Texto(x, "ends_at", null)),
            };
            foreach (var j in Json.Lista(x, "jobs")) s.profissoes.Add(Convert.ToString(j));
            return s;
        }

        static Data LerData(object x)
        {
            if (x == null) return null;
            var d = new Data
            {
                codigo = Json.Texto(x, "code"),
                rotulo = Json.Texto(x, "label"),
                descricao = Json.Texto(x, "description", ""),
                fator = Json.Numero(x, "factor", 1),
                todas = Json.Em(x, "all_jobs") is true,
                inicio = Moradia.Data(Json.Texto(x, "starts_at", null)),
                fim = Moradia.Data(Json.Texto(x, "ends_at", null)),
            };
            foreach (var j in Json.Lista(x, "jobs")) d.profissoes.Add(Convert.ToString(j));
            foreach (var g in Json.Lista(x, "groups")) d.grupos.Add(Convert.ToString(g));
            return d;
        }

        void LerEventos(object d)
        {
            Atual = LerSemana(Json.Em(d, "current"));
            Proximas.Clear();
            foreach (var x in Json.Lista(d, "next")) Proximas.Add(LerSemana(x));
            DataAtual = LerData(Json.Em(d, "dated.current"));
            ProximasDatas.Clear();
            foreach (var x in Json.Lista(d, "dated.next")) ProximasDatas.Add(LerData(x));
            FatorSemanaMeu = Json.Numero(d, "job.weekly", 1);
            FatorDataMeu = Json.Numero(d, "job.dated", 1);
            FatorMeu = Json.Numero(d, "job.total", 1);
        }

        void LerPasse(object d)
        {
            var t = Json.Em(d, "season");
            TemTemporada = t != null;
            Temporada = t != null ? Json.Texto(t, "label") : null;
            FimTemporada = t != null ? Moradia.Data(Json.Texto(t, "ends_at", null)) : null;
            Nivel = (int)Json.Numero(d, "level");
            NivelMaximo = (int)Json.Numero(d, "max_level");
            PrecoNivel = Banco.Scity(Json.Texto(d, "level_price_wei", "0"));
            CortePorNivel = Json.Numero(d, "damage_cut_per_level");
            CorteDano = Json.Numero(d, "damage_cut");
            GanhoAMais = Json.Numero(d, "earn_bonus");
            Itens.Clear();
            foreach (var x in Json.Lista(d, "items"))
                Itens.Add(new Item
                {
                    codigo = Json.Texto(x, "code"), rotulo = Json.Texto(x, "label"), efeito = Json.Texto(x, "effect"),
                    valor = Json.Numero(x, "value"), nivel = (int)Json.Numero(x, "level"), liberado = Json.Em(x, "unlocked") is true,
                });
            Loja.Clear();
            foreach (var x in Json.Lista(d, "shop"))
                Loja.Add(new Item
                {
                    codigo = Json.Texto(x, "code"), rotulo = Json.Texto(x, "label"), efeito = Json.Texto(x, "effect"),
                    valor = Json.Numero(x, "value"), aVenda = Json.Em(x, "on_sale") is true, meu = Json.Em(x, "owned") is true,
                    preco = Banco.Scity(Json.Texto(x, "price_wei", "0")),
                });
        }
    }
}
