// As unidades dos prédios no Celular (app Casa, abas Prédios e Morar), pelas rotas do world (E3.11):
// - GET /v1/world/cities/:cidade/units/for-sale: os prédios com unidades à venda, com quantas e o menor preço;
// - GET /v1/world/buildings/:id/units: as unidades de um prédio;
// - GET /v1/world/me/buildings e /v1/world/me/units: os prédios que o jogador construiu, as unidades dele e as que aluga;
// - POST /v1/world/buildings/:id/units: o construtor gera as unidades do prédio com alvará (uma vez);
// - PUT /v1/world/units/:id/offer {price_cents, rent_cents_per_day}: os preços de venda e de aluguel (null tira);
// - POST /v1/world/units/:id/buy: a compra (primária ou revenda);
// - GET e POST /v1/world/buildings/:id/report {reason, details}: se o jogador pode denunciar o prédio, e a denúncia (E3.12);
// - GET /v1/world/me/refunds: o que volta para o jogador quando a Prefeitura remove um prédio (E3.12);
// - GET /v1/world/cities/:cidade/units/for-rent e POST /v1/world/units/:id/lease {avatar_id, days}: morar num apartamento.
// Quem decide é o servidor (ADR-0002): os preços, as taxas e as regras. O app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Unidades
    {
        const string Cidade = Moradia.CidadeCodigo;

        public sealed class Unidade
        {
            public string id, predio, codigo;
            public int lote, andar;
            public double area;
            public bool residencial, comDono, minha, alugadaPorMim, vendendo;
            public decimal? preco, aluguelDia;
            public DateTime? alugadaAte;
        }

        /// <summary>Um prédio com unidades à venda na cidade.</summary>
        public sealed class Predio
        {
            public string id;
            public int lote, unidades, aVenda;
            public decimal menorPreco;
            public bool meu;
        }

        /// <summary>Um prédio que o jogador construiu (SCC Builder ou o projeto do lote).</summary>
        public sealed class MeuPredio
        {
            public string id, situacao; // pending_payment | pending_review | approved | rejected | removed
            public int lote, andares;
            public double area;
            public bool Aprovado => situacao == "approved";
            /// <summary>A Prefeitura escondeu o modelo depois de uma denúncia; a observação pode vir vazia.</summary>
            public bool modeloEscondido;
            public string observacao;
            /// <summary>A observação da Prefeitura no alvará, na recusa ou na remoção; pode vir vazia.</summary>
            public string parecer;
        }

        /// <summary>O que volta de um prédio removido: metade da outorga (construtor), o preço da unidade ou os dias de aluguel.</summary>
        public sealed class Devolucao
        {
            public string tipo, unidade, valor, motivo; // outorga | unit | lease
            public int lote;
            public bool paga;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public readonly List<Predio> AVenda = new List<Predio>();
        public readonly List<MeuPredio> MeusPredios = new List<MeuPredio>();
        public readonly List<Unidade> Minhas = new List<Unidade>();
        public readonly List<Unidade> Alugadas = new List<Unidade>();
        public readonly List<Devolucao> Devolucoes = new List<Devolucao>();
        public readonly List<Unidade> ParaAlugar = new List<Unidade>();

        /// <summary>O prédio aberto no app e as unidades dele (null: ainda lendo).</summary>
        public string Aberto { get; private set; }
        public int LoteAberto { get; private set; }
        public List<Unidade> DoPredio { get; private set; }

        /// <summary>can_report | already_reported | own_building | nothing_to_report (null: ainda não se sabe).</summary>
        public string Denuncia { get; private set; }

        /// <summary>O prédio do jogador já foi dividido em unidades?</summary>
        public bool TemUnidades(string predio) => divididos.Contains(predio);
        readonly HashSet<string> divididos = new HashSet<string>();

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta ve = null, pr = null, mi = null, al = null, un = null, dv = null;
            var aberto = Aberto;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Cidade}/units/for-sale", "GET", null, s.Token, x => ve = x);
            yield return Api.Chamar(Api.World, "/v1/world/me/buildings", "GET", null, s.Token, x => pr = x);
            yield return Api.Chamar(Api.World, "/v1/world/me/units", "GET", null, s.Token, x => mi = x);
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Cidade}/units/for-rent", "GET", null, s.Token, x => al = x);
            if (aberto != null) yield return Api.Chamar(Api.World, $"/v1/world/buildings/{aberto}/units", "GET", null, s.Token, x => un = x);
            yield return Api.Chamar(Api.World, "/v1/world/me/refunds", "GET", null, s.Token, x => dv = x);
            if (pr.Ok) LerMeusPredios(pr.dados);
            if (dv.Ok) LerDevolucoes(dv.dados); // sem a resposta (servidor antigo), o app só não mostra a lista
            // Quais dos prédios aprovados já foram divididos (não volta atrás, então basta saber uma vez).
            foreach (var p in MeusPredios.Where(p => p.Aprovado && !divididos.Contains(p.id)).ToList())
            {
                Api.Resposta r = null;
                yield return Api.Chamar(Api.World, $"/v1/world/buildings/{p.id}/units", "GET", null, s.Token, x => r = x);
                if (r.Ok && Json.Lista(r.dados, "units").Count > 0) divididos.Add(p.id);
            }
            Ocupado = false;
            Lido = true;
            if (ve.Ok) LerAVenda(ve.dados);
            if (mi.Ok)
            {
                LerUnidades(mi.dados, "owned", Minhas);
                LerUnidades(mi.dados, "rented", Alugadas);
            }
            if (al.Ok) LerUnidades(al.dados, "units", ParaAlugar);
            if (un != null && un.Ok && Aberto == aberto) LerUnidades(un.dados, "units", DoPredio = new List<Unidade>());
            var falha = new[] { ve, pr, mi, al, un }.FirstOrDefault(r => r != null && !r.Ok);
            Mensagem = falha == null ? null : Erro(falha);
        }

        /// <summary>Abre um prédio: lê as unidades dele.</summary>
        public IEnumerator Abrir(Sessao s, string predio, int lote)
        {
            if (!s || !s.Logado) yield break;
            Aberto = predio;
            LoteAberto = lote;
            DoPredio = null;
            Denuncia = null;
            Mensagem = null;
            Api.Resposta r = null, de = null;
            yield return Api.Chamar(Api.World, $"/v1/world/buildings/{predio}/units", "GET", null, s.Token, x => r = x);
            if (Aberto != predio) yield break;
            if (r.Ok) LerUnidades(r.dados, "units", DoPredio = new List<Unidade>());
            else Mensagem = Erro(r);
            // Sem a resposta (servidor antigo), o app só não mostra a denúncia.
            yield return Api.Chamar(Api.World, $"/v1/world/buildings/{predio}/report", "GET", null, s.Token, x => de = x);
            if (Aberto == predio && de.Ok) Denuncia = Json.Texto(de.dados, "state", null);
        }

        /// <summary>Denuncia o prédio aberto: motivo offensive | trademark | copied | other, com um comentário opcional.</summary>
        public IEnumerator Denunciar(Sessao s, string motivo, string comentario)
        {
            if (!s || !s.Logado || Ocupado || Aberto == null) yield break;
            Ocupado = true;
            var predio = Aberto;
            var corpo = new Dictionary<string, object> { ["reason"] = motivo };
            if (!string.IsNullOrWhiteSpace(comentario)) corpo["details"] = comentario.Trim();
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/buildings/{predio}/report", "POST", corpo, s.Token, x => r = x);
            Ocupado = false;
            if (Aberto != predio) yield break;
            if (r.Ok || r.erroCodigo == "already_reported") Denuncia = "already_reported";
            Mensagem = r.Ok ? "Denúncia enviada à Prefeitura." : Erro(r);
        }

        public void Fechar()
        {
            Aberto = null;
            DoPredio = null;
            Denuncia = null;
        }

        /// <summary>O construtor divide o prédio em unidades iguais e as põe à venda pelo preço por m².</summary>
        public IEnumerator Gerar(Sessao s, MeuPredio p, int porAndar, decimal precoM2, bool terreoComercial) =>
            Pedir(s, "POST", $"/v1/world/buildings/{p.id}/units",
                new Dictionary<string, object> { ["units_per_floor"] = porAndar, ["ground_commercial"] = terreoComercial, ["price_cents_per_m2"] = Centavos(precoM2) },
                d => $"{Json.Lista(d, "units").Count} unidades à venda.");

        public IEnumerator Comprar(Sessao s, Unidade u) =>
            Pedir(s, "POST", $"/v1/world/units/{u.id}/buy", new Dictionary<string, object>(),
                d => $"A unidade {Json.Texto(d, "unit.code")} é sua: −{Fazenda.Br(Reais(d, "sale.price_cents"))} THALER.");

        /// <summary>Os preços do dono; null tira da venda ou do aluguel. A unidade comercial não se aluga para morar.</summary>
        public IEnumerator Precos(Sessao s, Unidade u, decimal? venda, decimal? aluguelDia)
        {
            var corpo = new Dictionary<string, object> { ["price_cents"] = venda is decimal v ? (object)Centavos(v) : null };
            if (u.residencial) corpo["rent_cents_per_day"] = aluguelDia is decimal a ? (object)Centavos(a) : null;
            return Pedir(s, "PUT", $"/v1/world/units/{u.id}/offer", corpo, _ => $"Preços da unidade {u.codigo} salvos.");
        }

        /// <summary>O avatar aluga o apartamento para morar (90% para o dono, 10% para a Prefeitura).</summary>
        public IEnumerator Alugar(Sessao s, Unidade u, int dias) =>
            Pedir(s, "POST", $"/v1/world/units/{u.id}/lease", new Dictionary<string, object> { ["avatar_id"] = s.AvatarId, ["days"] = dias },
                d => $"Apartamento {u.codigo} alugado: −{Fazenda.Br(Reais(d, "lease.amount_cents"))} THALER, até {Moradia.Dia(Json.Texto(d, "lease.ends_at", null))}.");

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
            "buildings_disabled" or "units_disabled" or "ledger_unavailable" => "Os prédios estão fora do ar agora (o servidor não respondeu).",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        static long Centavos(decimal v) => (long)Math.Round(v * 100);
        static decimal Reais(object x, string campo) => (decimal)Json.Numero(x, campo) / 100m;
        static decimal? ReaisOuNada(object x, string campo) => Json.Em(x, campo) == null ? (decimal?)null : Reais(x, campo);

        void LerAVenda(object d)
        {
            AVenda.Clear();
            foreach (var x in Json.Lista(d, "buildings"))
                AVenda.Add(new Predio
                {
                    id = Json.Texto(x, "building_id"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    unidades = (int)Json.Numero(x, "units"),
                    aVenda = (int)Json.Numero(x, "for_sale"),
                    menorPreco = Reais(x, "min_price_cents"),
                    meu = Json.Em(x, "mine") is true,
                });
        }

        void LerMeusPredios(object d)
        {
            MeusPredios.Clear();
            foreach (var x in Json.Lista(d, "buildings"))
            {
                if (Json.Texto(x, "city") != Cidade) continue;
                var andares = Math.Max(1, (int)Json.Numero(x, "floors", 1));
                var area = Json.Numero(x, "gfa_m2");
                MeusPredios.Add(new MeuPredio
                {
                    id = Json.Texto(x, "id"),
                    situacao = Json.Texto(x, "status"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    andares = andares,
                    modeloEscondido = Json.Em(x, "model_hidden_at") != null,
                    observacao = Json.Texto(x, "model_hidden_note", ""),
                    parecer = Json.Texto(x, "review_note", ""),
                    area = area > 0 ? area : Json.Numero(x, "footprint_m2") * andares,
                });
            }
        }

        void LerDevolucoes(object d)
        {
            Devolucoes.Clear();
            foreach (var x in Json.Lista(d, "refunds"))
            {
                if (Json.Texto(x, "city") != Cidade) continue;
                var scity = Json.Texto(x, "amount_scity", null);
                Devolucoes.Add(new Devolucao
                {
                    tipo = Json.Texto(x, "kind"),
                    unidade = Json.Texto(x, "unit", ""),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    valor = scity != null ? scity.Replace('.', ',') + " SCITY" : Fazenda.Br(Reais(x, "amount_cents")) + " THALER",
                    motivo = Json.Texto(x, "note", ""),
                    paga = Json.Texto(x, "status") == "paid",
                });
            }
        }

        static void LerUnidades(object d, string campo, List<Unidade> para)
        {
            para.Clear();
            foreach (var x in Json.Lista(d, campo))
            {
                if (Json.Texto(x, "city") != Cidade) continue;
                para.Add(new Unidade
                {
                    id = Json.Texto(x, "id"),
                    predio = Json.Texto(x, "building_id"),
                    codigo = Json.Texto(x, "code"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    andar = (int)Json.Numero(x, "floor"),
                    area = Json.Numero(x, "area_m2"),
                    residencial = Json.Texto(x, "kind") == "residencial",
                    comDono = Json.Em(x, "owned") is true,
                    minha = Json.Em(x, "mine") is true,
                    alugadaPorMim = Json.Em(x, "rented_by_me") is true,
                    vendendo = Json.Em(x, "selling") is true,
                    preco = ReaisOuNada(x, "price_cents"),
                    aluguelDia = ReaisOuNada(x, "rent_cents_per_day"),
                    alugadaAte = Moradia.Data(Json.Texto(x, "rented_until", null)),
                });
            }
        }
    }
}
