// O bairro de férias no Celular (app Casa, aba Férias) e nas placas da rua (BairroFerias.cs), pelas rotas do world:
// - GET /v1/world/cities/:cidade/vacation: os modelos, as casas (à venda, para alugar, suas) e as regras;
// - GET /v1/world/me/vacation: o que cada casa do jogador já rendeu;
// - POST .../vacation/:numero/buy: compra a casa da Prefeitura;
// - PUT .../vacation/:numero/rent {cents_per_day}: o preço por dia (null tira do aluguel);
// - POST .../vacation/:numero/lease {avatar_id, days, max_cents_per_day}: aluga para o avatar.
// Quem decide é o servidor (ADR-0002): os preços, a taxa e os limites. O app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Ferias
    {
        const string Raiz = "/v1/world/cities/" + Moradia.CidadeCodigo + "/vacation";

        public sealed class Modelo
        {
            public string codigo, nome;
            public int area, andares, camas, banheiros;
            public decimal estrutura, moveis, preco, referencia;
        }

        public sealed class Casa
        {
            public int numero;
            public string modelo, nome;
            public decimal preco;
            public decimal? diaria;
            public bool aVenda, daPrefeitura, minha, paraAlugar, alugadaPorMim;
            public DateTime? alugadaAte;
            /// <summary>Quanto a casa do jogador já rendeu (sem a taxa) e por quantos dias.</summary>
            public decimal rendeu;
            public int dias;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;
        public int MaxCasas { get; private set; } = 3;
        public int MaxDias { get; private set; } = 30;
        public decimal MinDiaria { get; private set; } = 1;
        public decimal MaxDiaria { get; private set; } = 500;
        public int TaxaPorCento { get; private set; } = 10;
        public decimal RendeuTotal { get; private set; }

        public readonly List<Modelo> Modelos = new List<Modelo>();
        public readonly List<Casa> Casas = new List<Casa>();

        /// <summary>As casas mudaram (compra, aluguel, preço): a placa e a porta na rua acompanham.</summary>
        public event Action Mudou;

        public Modelo ModeloDe(Casa c) => Modelos.Find(m => m.codigo == c.modelo);
        public Casa Numero(int n) => Casas.Find(c => c.numero == n);

        /// <summary>Lê os cards. Sem login também (só não diz quais são do jogador).</summary>
        public IEnumerator Atualizar(Sessao s)
        {
            if (Ocupado) yield break;
            Ocupado = true;
            var token = s && s.Logado ? s.Token : null;
            Api.Resposta r = null, meu = null;
            yield return Api.Chamar(Api.World, Raiz, "GET", null, token, x => r = x);
            if (token != null && r.Ok) yield return Api.Chamar(Api.World, "/v1/world/me/vacation", "GET", null, token, x => meu = x);
            Ocupado = false;
            Mensagem = r.Ok ? null : Erro(r);
            if (!r.Ok) yield break;
            Ler(r.dados);
            if (meu != null && meu.Ok) LerMeu(meu.dados);
            Lido = true;
            Mudou?.Invoke();
        }

        public IEnumerator Comprar(Sessao s, Casa c) =>
            Pedir(s, $"{Raiz}/{c.numero}/buy", "POST", new Dictionary<string, object>(), $"{c.nome}: a casa é sua! Ela já está para alugar por {Br(c.diaria ?? 0)} THALER por dia.");

        /// <summary>O preço por dia; null tira a casa do aluguel.</summary>
        public IEnumerator PorPreco(Sessao s, Casa c, decimal? diaria) =>
            Pedir(s, $"{Raiz}/{c.numero}/rent", "PUT", new Dictionary<string, object> { ["cents_per_day"] = diaria is decimal d ? (object)(long)Math.Round(d * 100) : null },
                diaria is decimal v ? $"{c.nome}: para alugar por {Br(v)} THALER por dia." : $"{c.nome}: fora do aluguel.");

        /// <summary>Aluga por `dias`, pelo preço que está no card: se o dono subiu, o servidor recusa e o card atualiza.</summary>
        public IEnumerator Alugar(Sessao s, Casa c, int dias) =>
            Pedir(s, $"{Raiz}/{c.numero}/lease", "POST",
                new Dictionary<string, object> { ["avatar_id"] = s.AvatarId, ["days"] = dias, ["max_cents_per_day"] = (long)Math.Round((c.diaria ?? 0) * 100) },
                $"{c.nome}: sua por {dias} dia(s). A porta já abre para você.");

        IEnumerator Pedir(Sessao s, string caminho, string metodo, object corpo, string ok)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, caminho, metodo, corpo, s.Token, x => r = x);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? ok : Erro(r);
        }

        string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_thaler" => "Saldo de THALER insuficiente.",
            "house_taken" => "Outro jogador comprou esta casa antes.",
            "house_rented" => "Outro avatar alugou esta casa antes.",
            "vacation_limit" => $"Você já tem {MaxCasas} casas de férias, o máximo por conta.",
            "ledger_unavailable" => "O pagamento não respondeu. Se ele passar, a casa aparece aqui em instantes.",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void Ler(object d)
        {
            Modelos.Clear();
            foreach (var m in Json.Lista(d, "models"))
                Modelos.Add(new Modelo
                {
                    codigo = Json.Texto(m, "code"),
                    nome = Json.Texto(m, "label"),
                    area = (int)Json.Numero(m, "area_m2"),
                    andares = (int)Json.Numero(m, "floors", 1),
                    camas = (int)Json.Numero(m, "beds"),
                    banheiros = (int)Json.Numero(m, "baths"),
                    estrutura = Valor(m, "structure_cents"),
                    moveis = Valor(m, "furniture_cents"),
                    preco = Valor(m, "price_cents"),
                    referencia = Valor(m, "reference_cents_per_day"),
                });
            Casas.Clear();
            foreach (var c in Json.Lista(d, "houses"))
                Casas.Add(new Casa
                {
                    numero = (int)Json.Numero(c, "number"),
                    modelo = Json.Texto(c, "model"),
                    nome = Json.Texto(c, "label"),
                    preco = Valor(c, "price_cents"),
                    diaria = Json.Em(c, "rent_cents_per_day") == null ? (decimal?)null : Valor(c, "rent_cents_per_day"),
                    aVenda = Json.Em(c, "for_sale") is true,
                    daPrefeitura = Json.Em(c, "city_owned") is true,
                    minha = Json.Em(c, "mine") is true,
                    paraAlugar = Json.Em(c, "for_rent") is true,
                    alugadaPorMim = Json.Em(c, "rented_by_me") is true,
                    alugadaAte = Moradia.Data(Json.Texto(c, "rented_until", null)),
                });
            MaxCasas = (int)Json.Numero(d, "rules.max_houses", 3);
            MaxDias = (int)Json.Numero(d, "rules.max_days", 30);
            TaxaPorCento = (int)Json.Numero(d, "rules.fee_bps", 1000) / 100;
            MinDiaria = Valor(d, "rules.min_cents_per_day");
            MaxDiaria = Valor(d, "rules.max_cents_per_day");
        }

        void LerMeu(object d)
        {
            RendeuTotal = Valor(d, "earned_cents");
            foreach (var h in Json.Lista(d, "houses"))
            {
                var c = Numero((int)Json.Numero(h, "number"));
                if (c == null || !c.minha) continue;
                c.rendeu = Valor(h, "earned_cents");
                c.dias = (int)Json.Numero(h, "rented_days");
            }
        }

        static decimal Valor(object o, string caminho) => (decimal)Json.Numero(o, caminho) / 100m;

        public static string Br(decimal v) => Fazenda.Br(v);

        /// <summary>O avatar pode entrar: na casa alugada, só o hóspede; na vazia, o dono ou quem visita (à venda ou para alugar).</summary>
        public static bool PodeEntrar(Casa c) => c == null || c.alugadaPorMim || (c.alugadaAte == null && (c.minha || c.aVenda || c.paraAlugar));
    }
}
