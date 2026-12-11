// O mercado no Celular (app Mercado): comer na hora, abastecer a despensa e comer ou cozinhar o que está guardado, pelas
// rotas do game-core.
// - o catálogo: GET /v1/catalog/foods (os alimentos, o preço por unidade e por pacote, o tempo de compra e os limites da
//   despensa: sem moradia, com moradia e com geladeira);
// - o avatar: GET /v1/avatars (alimentação, energia e saúde, a despensa, "no mercado até" e o fogão ou micro-ondas) e
//   GET /v1/avatars/:id/housing (com moradia regular, a despensa é maior);
// - comprar: POST /meals {food} (come uma unidade na hora) e POST /pantry {food} (o pacote inteiro vai para a despensa),
//   os dois cobrados pelo ledger com a chave de idempotência;
// - a despensa: POST /consume {food} (come cru, sem cobrar) e POST /cook {food} (cozinha: rende mais, sem dor de barriga).
// A regra é do servidor (satisfeito não come; a compra ocupa o avatar alguns minutos); o app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Mercado
    {
        public const int Maximo = 10;

        public sealed class Alimento
        {
            public string codigo, rotulo, grupo;
            public int energia, saude, pacote;
            public decimal preco, precoPacote;
            public bool provisorio;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;
        /// <summary>O último pedido deu certo (o caixa do mercado da rua paga um pacote por vez).</summary>
        public bool UltimoOk { get; private set; }

        // O catálogo.
        public readonly List<Alimento> Alimentos = new List<Alimento>();
        public int PontosPorRefeicao { get; private set; } = 3;
        public int LimiteSemCasa { get; private set; } = 10;
        public int LimiteComCasa { get; private set; } = 30;
        public int LimiteGeladeira { get; private set; } = 60;
        public double MinutosBase { get; private set; } = 4;
        public double SegundosPorUnidade { get; private set; } = 30;

        // O avatar.
        public int Alimentacao { get; private set; }
        public int Energia { get; private set; }
        public int Saude { get; private set; }
        public readonly Dictionary<string, int> Despensa = new Dictionary<string, int>();
        public DateTime? NoMercadoAte { get; private set; }
        public string Cozinha { get; private set; } // fogao | micro_ondas | null
        public bool Geladeira { get; private set; }
        public bool ComMoradia { get; private set; }
        public bool Internado { get; private set; }

        public bool Satisfeito => Alimentacao >= Maximo;
        public bool NoMercado => NoMercadoAte is DateTime d && d > DateTime.UtcNow;
        public int NaDespensa => Despensa.Values.Sum();
        public int Capacidade => !ComMoradia ? LimiteSemCasa : Geladeira ? LimiteGeladeira : LimiteComCasa;

        public Alimento Achar(string codigo) => Alimentos.Find(a => a.codigo == codigo);

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta catalogo = null, avatars = null, moradia = null;
            if (Alimentos.Count == 0) yield return Api.Chamar(Api.Game, "/v1/catalog/foods", "GET", null, null, x => catalogo = x);
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => avatars = x);
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/housing", "GET", null, s.Token, x => moradia = x);
            Ocupado = false;
            Lido = true;
            if (catalogo != null && catalogo.Ok) LerCatalogo(catalogo.dados);
            if (avatars != null && avatars.Ok) LerAvatar(Json.Em(avatars.dados, "avatars.0"));
            if (moradia != null && moradia.Ok) ComMoradia = Json.Numero(moradia.dados, "factor", 1) >= 1;
            Mensagem = catalogo != null && !catalogo.Ok ? catalogo.erro : avatars != null && !avatars.Ok ? avatars.erro : null;
        }

        /// <summary>Compra uma unidade e come na hora.</summary>
        public IEnumerator Comer(Sessao s, Alimento a) =>
            Pedir(s, "/meals", a, true, d => $"{a.rotulo}: −{T(Json.Texto(d, "meal.price", "0"))} THALER. {Efeitos(Json.Em(d, "meal.effects"))}{Barriga(Json.Em(d, "meal.effects"))}");

        /// <summary>Compra o pacote inteiro para a despensa.</summary>
        public IEnumerator Abastecer(Sessao s, Alimento a) =>
            Pedir(s, "/pantry", a, true, d => $"{a.pacote} × {a.rotulo} na despensa: −{T(Json.Texto(d, "purchase.price", "0"))} THALER.");

        /// <summary>Come cru uma unidade da despensa, sem pagar.</summary>
        public IEnumerator ComerDaDespensa(Sessao s, Alimento a) =>
            Pedir(s, "/consume", a, false, _ => $"Comeu {a.rotulo} da despensa.");

        /// <summary>Cozinha uma unidade da despensa (fogão ou micro-ondas, com moradia regular).</summary>
        public IEnumerator Cozinhar(Sessao s, Alimento a) =>
            Pedir(s, "/cook", a, false, _ => $"{a.rotulo} cozido{(Cozinha == "fogao" ? " no fogão" : " no micro-ondas")}.");

        IEnumerator Pedir(Sessao s, string caminho, Alimento a, bool chave, Func<object, string> ok)
        {
            UltimoOk = false;
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}{caminho}", "POST",
                new Dictionary<string, object> { ["food"] = a.codigo }, s.Token, x => r = x, chave ? Guid.NewGuid().ToString() : null);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            UltimoOk = r.Ok;
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        string Efeitos(object e)
        {
            if (e == null) return "";
            var partes = new List<string>();
            var comida = (int)Json.Numero(e, "food");
            var energia = (int)Json.Numero(e, "energy");
            var saude = (int)Json.Numero(e, "health");
            if (comida != 0) partes.Add($"{Sinal(comida)} de alimentação");
            if (energia != 0) partes.Add($"{Sinal(energia)} de energia");
            if (saude != 0) partes.Add($"{Sinal(saude)} de saúde");
            return partes.Count == 0 ? "" : string.Join(", ", partes) + ".";
        }

        static string Barriga(object e) => e != null && Json.Texto(e, "condition", null) == "dor_de_barriga" ? " Deu dor de barriga." : "";

        static string Sinal(int n) => n > 0 ? $"+{n}" : n.ToString();

        /// <summary>O erro do servidor em palavras do jogo (os códigos mais comuns), senão a mensagem dele.</summary>
        static string Erro(Api.Resposta r)
        {
            return r.erroCodigo switch
            {
                "not_hungry" => "O avatar está satisfeito: coma quando a alimentação baixar.",
                "pantry_full" => r.erro,
                "not_in_pantry" => "Esse alimento acabou na despensa.",
                "no_stove" => "Para cozinhar, compre um fogão ou micro-ondas na Loja.",
                "no_home" => "Para cozinhar, precisa de moradia regular (app Casa).",
                "in_hospital" => "O avatar está internado.",
                "at_market" => "O avatar ainda está no mercado.",
                "insufficient_thaler" or "insufficient_funds" => "Saldo de THALER insuficiente.",
                "ledger_unavailable" => "O mercado está fechado agora.",
                _ => r.erro ?? "Não foi possível falar com o servidor.",
            };
        }

        void LerCatalogo(object d)
        {
            Alimentos.Clear();
            foreach (var f in Json.Lista(d, "foods"))
                Alimentos.Add(new Alimento
                {
                    codigo = Json.Texto(f, "code"),
                    rotulo = Json.Texto(f, "label"),
                    grupo = Json.Texto(f, "group", ""),
                    energia = (int)Json.Numero(f, "energy"),
                    saude = (int)Json.Numero(f, "health"),
                    pacote = (int)Json.Numero(f, "pack", 1),
                    preco = Moradia.Thaler(Json.Texto(f, "price", "0")),
                    precoPacote = Moradia.Thaler(Json.Texto(f, "pack_price", "0")),
                    provisorio = Json.Em(f, "provisional_price") is true,
                });
            if (Alimentos.Count > 0) PontosPorRefeicao = (int)Json.Numero(Json.Em(d, "foods.0"), "food", 3);
            LimiteSemCasa = (int)Json.Numero(d, "pantry_limits.unhoused", 10);
            LimiteComCasa = (int)Json.Numero(d, "pantry_limits.housed", 30);
            LimiteGeladeira = (int)Json.Numero(d, "pantry_limits.fridge", 60);
            MinutosBase = Json.Numero(d, "market.base_ms", 240000) / 60000;
            SegundosPorUnidade = Json.Numero(d, "market.per_unit_ms", 30000) / 1000;
        }

        void LerAvatar(object a)
        {
            if (a == null) return;
            Alimentacao = (int)Json.Numero(a, "attributes.food");
            Energia = (int)Json.Numero(a, "attributes.energy");
            Saude = (int)Json.Numero(a, "attributes.health");
            Internado = Json.Texto(a, "hospital_until", null) != null;
            NoMercadoAte = Moradia.Data(Json.Texto(a, "market_until", null));
            Despensa.Clear();
            foreach (var p in Json.Lista(a, "pantry")) Despensa[Json.Texto(p, "food")] = (int)Json.Numero(p, "units");
            Cozinha = Json.Texto(a, "gear.cooks_with", null);
            Geladeira = Json.Lista(a, "gear.home").Any(x => Convert.ToString(x) == "geladeira");
        }

        /// <summary>Os grupos do catálogo, na ordem do mercado.</summary>
        public static string NomeGrupo(string g) => g switch
        {
            "grao_legume" => "Grãos e legumes",
            "fruta" => "Frutas",
            "proteina" => "Proteínas",
            "lanche" => "Lanches",
            _ => "Outros",
        };

        public static string T(string centavos) => Moradia.Thaler(centavos).ToString("N2", Formato.Br);
    }
}
