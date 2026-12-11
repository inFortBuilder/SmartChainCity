// A Loja do jogo e a Farmácia (as lojas da rua, LojasRua.cs), pelas rotas do game-core:
// - o catálogo da loja: GET /v1/catalog/shop (roupas 1–3, ferramenta de trabalho, cama, skate, móveis e eletrodomésticos);
// - o da farmácia: GET /v1/catalog/pharmacy (o preço do remédio e a chance de cura);
// - o avatar: GET /v1/avatars (os itens que ele já tem em `gear` e as doenças em curso em `conditions`);
// - comprar: POST /v1/avatars/:id/shop {item, level?} e POST /v1/avatars/:id/medicine {condition}, cobrados pelo ledger
//   com a chave de idempotência.
// A regra é do servidor (saldo, item que já tem, doença grave só no hospital); aqui só se mostra e se pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class LojaJogo
    {
        public sealed class Item
        {
            public string codigo, rotulo, tipo; // tipo: roupa | ferramenta | cama | skate | movel | eletro
            public int nivel;
            public decimal preco;
        }

        public sealed class Doenca
        {
            public string codigo, rotulo;
            public bool grave;
            public DateTime? ate;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public readonly List<Item> Itens = new List<Item>();
        public decimal PrecoRemedio { get; private set; } = 10m;
        public double ChanceCura { get; private set; } = 0.7;

        // O avatar.
        public int Roupa { get; private set; }
        public bool Cama { get; private set; }
        public int ViagensSkate { get; private set; }
        public DateTime? FerramentaAte { get; private set; }
        public readonly HashSet<string> Casa = new HashSet<string>();
        public readonly List<Doenca> Doencas = new List<Doenca>();
        public bool Internado { get; private set; }

        /// <summary>O avatar já tem o item (ou um melhor)? A ferramenta não conta: ela soma dias até o limite.</summary>
        public bool Tem(Item i) => i.tipo switch
        {
            "roupa" => Roupa >= i.nivel,
            "cama" => Cama,
            "skate" => ViagensSkate > 0,
            "movel" or "eletro" => Casa.Contains(i.codigo),
            _ => false,
        };

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta loja = null, farmacia = null, avatars = null;
            if (Itens.Count == 0)
            {
                yield return Api.Chamar(Api.Game, "/v1/catalog/shop", "GET", null, null, x => loja = x);
                yield return Api.Chamar(Api.Game, "/v1/catalog/pharmacy", "GET", null, null, x => farmacia = x);
            }
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => avatars = x);
            Ocupado = false;
            Lido = true;
            if (loja != null && loja.Ok) LerLoja(loja.dados);
            if (farmacia != null && farmacia.Ok)
            {
                PrecoRemedio = Moradia.Thaler(Json.Texto(farmacia.dados, "price", "1000"));
                ChanceCura = Json.Numero(farmacia.dados, "cure_chance", 0.7);
            }
            if (avatars != null && avatars.Ok) LerAvatar(Json.Em(avatars.dados, "avatars.0"));
            Mensagem = loja != null && !loja.Ok ? loja.erro : avatars != null && !avatars.Ok ? avatars.erro : null;
        }

        /// <summary>Compra o item da loja.</summary>
        public IEnumerator Comprar(Sessao s, Item i)
        {
            var corpo = new Dictionary<string, object> { ["item"] = i.tipo == "movel" || i.tipo == "eletro" ? i.codigo : i.tipo };
            if (i.tipo == "roupa") corpo["level"] = i.nivel;
            return Pedir(s, "/shop", corpo, d => $"{i.rotulo}: −{Mercado.T(Json.Texto(d, "purchase.price", "0"))} THALER.");
        }

        /// <summary>Compra o remédio da doença e toma na hora (a cura não é certa).</summary>
        public IEnumerator Remedio(Sessao s, Doenca d) =>
            Pedir(s, "/medicine", new Dictionary<string, object> { ["condition"] = d.codigo },
                r => Json.Em(r, "cured") is true ? $"Remédio tomado: {d.rotulo} curada." : $"Remédio tomado: {d.rotulo} ainda não passou (a cura é de {Math.Round(ChanceCura * 100)}%).");

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, Func<object, string> ok)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}{caminho}", "POST", corpo, s.Token, x => r = x, Guid.NewGuid().ToString());
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "already_owned" => r.erro ?? "O avatar já tem este item.",
            "insufficient_thaler" or "insufficient_funds" => "Saldo de THALER insuficiente.",
            "not_sick" => "O avatar não está com essa doença.",
            "hospital_only" => "Doença grave: só o hospital trata.",
            "in_hospital" => "O avatar está internado.",
            "ledger_unavailable" => "A loja está fechada agora.",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void LerLoja(object d)
        {
            Itens.Clear();
            foreach (var c in Json.Lista(d, "clothes"))
            {
                var n = (int)Json.Numero(c, "level");
                Itens.Add(new Item { codigo = "roupa" + n, tipo = "roupa", nivel = n, rotulo = $"Roupa {n} (+{Math.Round(Json.Numero(c, "bonus") * 100)}% no turno)", preco = Moradia.Thaler(Json.Texto(c, "price", "0")) });
            }
            if (Json.Em(d, "tool") != null)
                Itens.Add(new Item { codigo = "ferramenta", tipo = "ferramenta", rotulo = $"Ferramenta de trabalho (+{Math.Round(Json.Numero(d, "tool.bonus") * 100)}%, {Json.Numero(d, "tool.days")} dias)", preco = Moradia.Thaler(Json.Texto(d, "tool.price", "0")) });
            if (Json.Em(d, "bed") != null)
                Itens.Add(new Item { codigo = "cama", tipo = "cama", rotulo = "Cama (libera o 2º turno de 6 h)", preco = Moradia.Thaler(Json.Texto(d, "bed.price", "0")) });
            if (Json.Em(d, "skate") != null)
                Itens.Add(new Item { codigo = "skate", tipo = "skate", rotulo = $"Skate ({Json.Numero(d, "skate.trips")} viagens)", preco = Moradia.Thaler(Json.Texto(d, "skate.price", "0")) });
            foreach (var h in Json.Lista(d, "home"))
                Itens.Add(new Item { codigo = Json.Texto(h, "code"), tipo = Json.Texto(h, "kind", "movel"), rotulo = Json.Texto(h, "label"), preco = Moradia.Thaler(Json.Texto(h, "price", "0")) });
        }

        void LerAvatar(object a)
        {
            if (a == null) return;
            Internado = Json.Texto(a, "hospital_until", null) != null;
            Roupa = (int)Json.Numero(a, "gear.clothes");
            Cama = Json.Em(a, "gear.bed") is true;
            ViagensSkate = (int)Json.Numero(a, "gear.skate_trips");
            FerramentaAte = Moradia.Data(Json.Texto(a, "gear.tool.until", null));
            Casa.Clear();
            foreach (var x in Json.Lista(a, "gear.home")) Casa.Add(Convert.ToString(x));
            Doencas.Clear();
            foreach (var c in Json.Lista(a, "conditions"))
                Doencas.Add(new Doenca { codigo = Json.Texto(c, "code"), rotulo = Json.Texto(c, "label"), grave = Json.Em(c, "hospital_only") is true, ate = Moradia.Data(Json.Texto(c, "ends_at", null)) });
        }
    }
}
