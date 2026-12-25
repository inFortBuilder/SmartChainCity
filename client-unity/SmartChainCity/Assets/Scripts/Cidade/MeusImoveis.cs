// Os imóveis do jogador no Celular (app Casa, aba Imóveis), pelas rotas do world (E2.5):
// - GET /v1/world/me/properties: cada imóvel com a fase da obra, o desgaste, a renda acumulada, os custos (reparo, próximo
//   nível, troca de tipo, regularização, 30 dias de água e de energia) e o aluguel;
// - GET /v1/world/me/lots e /v1/world/property-types: os lotes sem imóvel e o que cada zona aceita construir;
// - POST /v1/world/cities/:cidade/lots/:id/property {type}: a obra;
// - POST /v1/world/properties/:id/(claim|repair|upgrade|retype|regularize|water|power): a coleta e as obras;
// - PUT /v1/world/properties/:id/rent {cents_per_day}: pôr (ou, com null, tirar) a casa do aluguel;
// - GET /v1/world/cities/:cidade/houses/for-rent e POST /v1/world/properties/:id/lease {avatar_id, days}: morar na casa de
//   outro jogador.
// Quem decide é o servidor (ADR-0002): os custos, a renda e as regras. O app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class MeusImoveis
    {
        const string Cidade = Moradia.CidadeCodigo;

        public sealed class Imovel
        {
            public string id, tipo, rotulo, fase; // fase: pending_payment | building | ready
            public int lote, nivel;
            public double progresso, desgaste, fator;
            public DateTime? prontoEm, aguaAte, luzAte, alugadaAte;
            public bool produz, cheio, regularizado, regular, casa;
            public decimal rendaDia, acumulado, reparo, regularizacao, agua, luz;
            public Melhoria proximoNivel, proximoTipo;
            public decimal? aluguelDia;
            public bool Pronto => fase == "ready";
        }

        /// <summary>O próximo nível ou o próximo tipo (T1 → T2): o custo, a renda por dia e se já pode.</summary>
        public sealed class Melhoria
        {
            public string rotulo;
            public decimal custo, rendaDia;
            public bool pode;
        }

        public sealed class Terreno
        {
            public int lote;
            public string zona;
        }

        public sealed class Tipo
        {
            public string codigo, rotulo;
            public decimal preco, rendaDia, entrada;
            public int minutos;
            public readonly HashSet<string> zonas = new HashSet<string>();
        }

        public sealed class CasaParaAlugar
        {
            public string id, rotulo;
            public int lote, nivel;
            public bool regular, minha, alugadaPorMim;
            public decimal diaria;
            public DateTime? ate;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public readonly List<Imovel> Imoveis = new List<Imovel>();
        public readonly List<Terreno> Terrenos = new List<Terreno>();
        public readonly List<Tipo> Tipos = new List<Tipo>();
        public readonly List<CasaParaAlugar> ParaAlugar = new List<CasaParaAlugar>();

        /// <summary>As regras do servidor (property-types), com os valores de hoje de reserva.</summary>
        public int DiasDeRenda { get; private set; } = 7;
        public int DesgasteMinimo { get; private set; } = 30;
        public int DiasDeServico { get; private set; } = 30;
        public int DiasAdiantados { get; private set; } = 60;

        public IEnumerable<Tipo> Cabem(Terreno t) => Tipos.Where(x => x.zonas.Contains(t.zona));

        /// <summary>Dá para pagar mais um período de água ou energia? (o servidor limita o adiantado)</summary>
        public bool PodeServico(DateTime? ate) => ate is not DateTime d || (d - DateTime.UtcNow).TotalDays <= DiasAdiantados - DiasDeServico;

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta im = null, lo = null, ti = null, al = null;
            yield return Api.Chamar(Api.World, "/v1/world/me/properties", "GET", null, s.Token, x => im = x);
            yield return Api.Chamar(Api.World, "/v1/world/me/lots", "GET", null, s.Token, x => lo = x);
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Cidade}/houses/for-rent", "GET", null, s.Token, x => al = x);
            if (Tipos.Count == 0) yield return Api.Chamar(Api.World, "/v1/world/property-types", "GET", null, null, x => ti = x);
            Ocupado = false;
            Lido = true;
            if (ti != null && ti.Ok) LerTipos(ti.dados);
            if (im.Ok) LerImoveis(im.dados);
            // Sem a lista de imóveis não dá para saber qual lote está vazio.
            if (lo.Ok && im.Ok) LerTerrenos(lo.dados);
            if (al.Ok) LerParaAlugar(al.dados);
            Mensagem = !im.Ok ? Erro(im) : !lo.Ok ? Erro(lo) : null;
        }

        public IEnumerator Construir(Sessao s, Terreno t, Tipo tipo) =>
            Pedir(s, "POST", $"/v1/world/cities/{Cidade}/lots/{t.lote}/property", new Dictionary<string, object> { ["type"] = tipo.codigo },
                d => $"Obra de {tipo.rotulo} começou: −{Fazenda.Br(tipo.preco)} THALER. Pronta em {Impostos.Falta(Moradia.Data(Json.Texto(d, "property.ready_at", null)))}.");

        public IEnumerator Coletar(Sessao s, Imovel i) =>
            Pedir(s, "POST", $"/v1/world/properties/{i.id}/claim", new Dictionary<string, object>(), d => $"Renda coletada: +{Fazenda.Br(Reais(d, "claim.amount_cents"))} THALER.");

        /// <summary>Uma obra do imóvel: repair, upgrade, retype, regularize, water ou power. A renda até ali é paga junto.</summary>
        public IEnumerator Obra(Sessao s, Imovel i, string obra) =>
            Pedir(s, "POST", $"/v1/world/properties/{i.id}/{obra}", new Dictionary<string, object>(), d =>
            {
                var feito = obra switch
                {
                    "repair" => "Imóvel reparado",
                    "upgrade" => $"Agora é nível {(int)Json.Numero(d, "property.level")}",
                    "retype" => $"Agora é {Json.Texto(d, "property.label")}",
                    "regularize" => "Regularizado na Prefeitura",
                    "water" => "Água paga",
                    "power" => "Energia paga",
                    _ => "Feito",
                };
                var renda = Json.Em(d, "claim") == null ? 0 : Reais(d, "claim.amount_cents");
                return $"{feito}: −{Fazenda.Br(Reais(d, "work.cost_cents"))} THALER.{(renda > 0 ? $" Renda até aqui: +{Fazenda.Br(renda)}." : "")}";
            });

        /// <summary>Põe a casa para alugar por `diaria` (null: tira).</summary>
        public IEnumerator PorParaAlugar(Sessao s, Imovel i, decimal? diaria) =>
            Pedir(s, "PUT", $"/v1/world/properties/{i.id}/rent",
                new Dictionary<string, object> { ["cents_per_day"] = diaria is decimal v ? (object)(long)Math.Round(v * 100) : null },
                _ => diaria is decimal v ? $"Casa para alugar por {Fazenda.Br(v)} THALER por dia." : "Casa fora do aluguel. Quem já alugou fica até o fim.");

        /// <summary>O avatar aluga a casa de outro jogador para morar (90% para o dono, 10% para a Prefeitura).</summary>
        public IEnumerator Alugar(Sessao s, CasaParaAlugar c, int dias) =>
            Pedir(s, "POST", $"/v1/world/properties/{c.id}/lease", new Dictionary<string, object> { ["avatar_id"] = s.AvatarId, ["days"] = dias },
                d => $"{c.rotulo} alugada: −{Fazenda.Br(Reais(d, "lease.amount_cents"))} THALER, até {Moradia.Dia(Json.Texto(d, "lease.ends_at", null))}.");

        IEnumerator Pedir(Sessao s, string metodo, string caminho, Dictionary<string, object> corpo, Func<object, string> ok)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, caminho, metodo, corpo, s.Token, x => r = x);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_thaler" => "THALER insuficiente.",
            "properties_disabled" or "ledger_unavailable" => "As obras estão fora do ar agora (o servidor não respondeu).",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        static decimal Reais(object x, string campo) => (decimal)Json.Numero(x, campo) / 100m;

        void LerImoveis(object d)
        {
            Imoveis.Clear();
            foreach (var x in Json.Lista(d, "properties"))
            {
                if (Json.Texto(x, "city") != Cidade) continue;
                Melhoria Ler(string campo, Func<object, string> nome, bool semCondicao)
                {
                    var m = Json.Em(x, campo);
                    return m == null ? null : new Melhoria { rotulo = nome(m), custo = Reais(m, "cost_cents"), rendaDia = Reais(m, "income_cents_per_day"), pode = semCondicao || Json.Em(m, "ready") is true };
                }
                Imoveis.Add(new Imovel
                {
                    id = Json.Texto(x, "id"),
                    tipo = Json.Texto(x, "type"),
                    rotulo = Json.Texto(x, "label", "Imóvel"),
                    fase = Json.Texto(x, "phase"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    nivel = (int)Json.Numero(x, "level", 1),
                    progresso = Json.Numero(x, "build_progress"),
                    prontoEm = Moradia.Data(Json.Texto(x, "ready_at", null)),
                    desgaste = Json.Numero(x, "wear", 100),
                    fator = Json.Numero(x, "income_factor", 1),
                    produz = Json.Em(x, "producing") is true,
                    cheio = Json.Em(x, "accrual_full") is true,
                    rendaDia = Reais(x, "income_cents_per_day"),
                    acumulado = Reais(x, "accrued_cents"),
                    reparo = Reais(x, "repair_cost_cents"),
                    casa = Json.Texto(x, "use") == "residencial",
                    regularizado = Json.Em(x, "regularized_at") != null,
                    regularizacao = Reais(x, "regularization_cost_cents"),
                    regular = Json.Em(x, "regular") is true,
                    aguaAte = Moradia.Data(Json.Texto(x, "water_until", null)),
                    luzAte = Moradia.Data(Json.Texto(x, "power_until", null)),
                    agua = Reais(x, "utility_cost_cents.water"),
                    luz = Reais(x, "utility_cost_cents.power"),
                    proximoNivel = Ler("next_level", m => $"Nível {(int)Json.Numero(m, "level")}", true),
                    proximoTipo = Ler("next_type", m => Json.Texto(m, "label"), false),
                    aluguelDia = Json.Em(x, "rent.rent_cents_per_day") == null ? (decimal?)null : Reais(x, "rent.rent_cents_per_day"),
                    alugadaAte = Moradia.Data(Json.Texto(x, "rent.rented_until", null)),
                });
            }
        }

        void LerTerrenos(object d)
        {
            Terrenos.Clear();
            var comImovel = new HashSet<int>(Imoveis.Select(i => i.lote));
            foreach (var x in Json.Lista(d, "lots"))
            {
                var lote = (int)Json.Numero(x, "id", -1);
                if (lote < 0 || Json.Texto(x, "status") != "sold" || comImovel.Contains(lote)) continue;
                Terrenos.Add(new Terreno { lote = lote, zona = Json.Texto(x, "zone") });
            }
        }

        void LerTipos(object d)
        {
            DiasDeRenda = (int)Json.Numero(d, "rules.accrual_cap_days", DiasDeRenda);
            DesgasteMinimo = (int)Json.Numero(d, "rules.min_wear_for_income", DesgasteMinimo);
            DiasDeServico = (int)Json.Numero(d, "rules.utility_period_days", DiasDeServico);
            DiasAdiantados = (int)Json.Numero(d, "rules.utility_max_ahead_days", DiasAdiantados);
            Tipos.Clear();
            foreach (var x in Json.Lista(d, "types"))
            {
                // Só o que se constrói direto: a T2 e a T3 vêm da troca de tipo.
                if (Json.Em(x, "buildable") is not true) continue;
                var t = new Tipo
                {
                    codigo = Json.Texto(x, "code"),
                    rotulo = Json.Texto(x, "label"),
                    preco = Reais(x, "price_cents"),
                    minutos = (int)Json.Numero(x, "build_minutes"),
                    rendaDia = Reais(x, "levels.0.income_cents_per_day"),
                    entrada = Reais(x, "venue.fee_cents"),
                };
                foreach (var z in Json.Lista(x, "zones")) t.zonas.Add(z.ToString());
                Tipos.Add(t);
            }
        }

        void LerParaAlugar(object d)
        {
            ParaAlugar.Clear();
            foreach (var x in Json.Lista(d, "houses"))
                ParaAlugar.Add(new CasaParaAlugar
                {
                    id = Json.Texto(x, "property_id"),
                    rotulo = Json.Texto(x, "label", "Casa"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    nivel = (int)Json.Numero(x, "level", 1),
                    regular = Json.Em(x, "regular") is true,
                    minha = Json.Em(x, "mine") is true,
                    alugadaPorMim = Json.Em(x, "rented_by_me") is true,
                    diaria = Reais(x, "rent_cents_per_day"),
                    ate = Moradia.Data(Json.Texto(x, "rented_until", null)),
                });
        }
    }
}
