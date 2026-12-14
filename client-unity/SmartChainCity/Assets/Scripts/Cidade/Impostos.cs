// Os impostos da conta e os leilões de lotes inadimplentes no Celular (app Prefeitura), pelas rotas do world (E2.6):
// - GET /v1/world/me/taxes: as contas dos lotes (PT do lote vazio e IPTU do lote com imóvel) e as das unidades de prédio
//   (IPTU e condomínio), com a multa, o vencimento, os dias de atraso e o total devido;
// - POST /v1/world/me/taxes/pay: paga tudo o que está pendente (lotes e unidades), em THALER, para a queima;
// - GET /v1/world/auctions: os leilões abertos (o lote com conta vencida há mais de 120 dias), com o lance mínimo, o
//   maior lance e se ele é seu;
// - POST /v1/world/auctions/:id/bids: o lance, em THALER.
// Quem decide é o servidor (ADR-0002): o valor, a multa, o débito automático, o bloqueio e o lance mínimo. O app só mostra
// e pede; a mensagem de erro é a do próprio world, já em português.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Impostos
    {
        /// <summary>Os prazos e valores do world (services/world/README.md, Impostos), para o texto das regras.</summary>
        public const int DiasBloqueio = 90, DiasLeilao = 120;

        public sealed class Conta
        {
            public string id, tipo, unidade;
            public int lote, periodo, atraso;
            public decimal valor, multa, total;
            public DateTime? vence, pagaEm;
            public bool pendente;
            public bool DeUnidade => !string.IsNullOrEmpty(unidade);
        }

        public sealed class Leilao
        {
            public string id, status;
            public int lote, lances;
            public decimal divida, minimo;
            public decimal? maior;
            public DateTime? fim;
            public bool voceLidera, seuLote;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public readonly List<Conta> Contas = new List<Conta>();
        public readonly List<Leilao> Leiloes = new List<Leilao>();
        public decimal Devido { get; private set; }

        /// <summary>A conta pendente mais atrasada (dias), para o aviso de bloqueio e de leilão.</summary>
        public int MaiorAtraso
        {
            get
            {
                var m = 0;
                foreach (var c in Contas) if (c.pendente) m = Math.Max(m, c.atraso);
                return m;
            }
        }

        public IEnumerator Atualizar(Sessao s)
        {
            if (Ocupado) yield break;
            Ocupado = true;
            Api.Resposta imp = null, lei = null;
            var token = s && s.Logado ? s.Token : null;
            if (token != null) yield return Api.Chamar(Api.World, "/v1/world/me/taxes", "GET", null, token, x => imp = x);
            yield return Api.Chamar(Api.World, "/v1/world/auctions", "GET", null, token, x => lei = x);
            Ocupado = false;
            Lido = true;
            if (imp != null && imp.Ok) LerContas(imp.dados);
            if (lei != null && lei.Ok) LerLeiloes(lei.dados);
            Mensagem = imp != null && !imp.Ok ? Erro(imp) : lei != null && !lei.Ok ? Erro(lei) : null;
        }

        /// <summary>Paga todas as contas pendentes (lotes e unidades) de uma vez.</summary>
        public IEnumerator PagarTudo(Sessao s)
        {
            var devia = Devido;
            return Pedir(s, "/v1/world/me/taxes/pay", new Dictionary<string, object>(), d =>
            {
                var pagas = (int)Json.Numero(d, "paid");
                var faltam = (int)Json.Numero(d, "unpaid");
                return faltam > 0
                    ? $"{pagas} conta(s) paga(s); {faltam} ficaram pendentes (THALER insuficiente)."
                    : $"{pagas} conta(s) paga(s): {Fazenda.Br(devia)} THALER. Em dia com a Prefeitura.";
            });
        }

        /// <summary>O lance no leilão do lote: o valor vai do jogador só se ele vencer, no fim.</summary>
        public IEnumerator DarLance(Sessao s, Leilao l, decimal valor) =>
            Pedir(s, $"/v1/world/auctions/{l.id}/bids", new Dictionary<string, object> { ["amount_cents"] = (long)Math.Round(valor * 100) },
                _ => $"Lance de {Fazenda.Br(valor)} THALER no lote. Se ninguém cobrir até o fim, o lote é seu (cobrado na hora).");

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, Func<object, string> ok)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, caminho, "POST", corpo, s.Token, x => r = x, Guid.NewGuid().ToString());
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_thaler" => "THALER insuficiente.",
            "taxes_disabled" or "auctions_disabled" or "ledger_unavailable" => "A Prefeitura está fora do ar agora (o ledger não respondeu).",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        static decimal Reais(object x, string campo) => (decimal)Json.Numero(x, campo) / 100m;

        void LerContas(object d)
        {
            Contas.Clear();
            Devido = Reais(d, "due_cents");
            void Ler(object x, bool unidade)
            {
                Contas.Add(new Conta
                {
                    id = Json.Texto(x, "id"),
                    tipo = Json.Texto(x, "kind"),
                    unidade = unidade ? Json.Texto(x, "unit_id", null) : null,
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    periodo = (int)Json.Numero(x, "period"),
                    atraso = (int)Json.Numero(x, "overdue_days"),
                    valor = Reais(x, "amount_cents"),
                    multa = Reais(x, "fine_cents"),
                    total = Reais(x, "total_cents"),
                    vence = Moradia.Data(Json.Texto(x, "due_at", null)),
                    pagaEm = Moradia.Data(Json.Texto(x, "paid_at", null)),
                    pendente = Json.Texto(x, "status") == "pending",
                });
            }
            foreach (var x in Json.Lista(d, "bills")) Ler(x, false);
            foreach (var x in Json.Lista(d, "unit_bills")) Ler(x, true);
            // As pendentes primeiro (a mais atrasada no topo); depois as pagas, da mais nova à mais velha.
            Contas.Sort((a, b) => a.pendente != b.pendente ? (a.pendente ? -1 : 1)
                : a.pendente ? b.atraso.CompareTo(a.atraso)
                : Nullable.Compare(b.pagaEm ?? b.vence, a.pagaEm ?? a.vence));
        }

        void LerLeiloes(object d)
        {
            Leiloes.Clear();
            foreach (var x in Json.Lista(d, "auctions"))
            {
                var maior = Json.Em(x, "top_bid_cents");
                Leiloes.Add(new Leilao
                {
                    id = Json.Texto(x, "id"),
                    status = Json.Texto(x, "status"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    lances = (int)Json.Numero(x, "bids"),
                    divida = Reais(x, "debt_cents"),
                    minimo = Reais(x, "min_bid_cents"),
                    maior = maior == null ? null : Reais(x, "top_bid_cents"),
                    fim = Moradia.Data(Json.Texto(x, "ends_at", null)),
                    voceLidera = Json.Em(x, "you_lead") is true,
                    seuLote = Json.Em(x, "you_are_seller") is true,
                });
            }
            Leiloes.Sort((a, b) => Nullable.Compare(a.fim, b.fim));
        }

        /// <summary>O nome da conta: "PT · 3º mês", "IPTU · 2º semestre", "Condomínio".</summary>
        public static string Nome(Conta c) => c.tipo switch
        {
            "pt" => $"PT (lote vazio) · {c.periodo}º mês",
            "iptu" => c.DeUnidade ? $"IPTU da unidade · {c.periodo}º semestre" : $"IPTU · {c.periodo}º semestre",
            "condominio" => $"Condomínio · {c.periodo}º mês",
            _ => c.tipo,
        };

        /// <summary>Quanto falta para o fim (ex.: "2 d 5 h", "45 min").</summary>
        public static string Falta(DateTime? fim)
        {
            if (fim is not DateTime f) return "—";
            var t = f.ToUniversalTime() - DateTime.UtcNow;
            if (t.TotalSeconds <= 0) return "encerrando";
            return t.TotalDays >= 1 ? $"{(int)t.TotalDays} d {t.Hours} h" : t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, t.Minutes)} min";
        }
    }
}
