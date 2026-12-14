// Os carros da conta no Celular (app Carro), pelas rotas do game-core (E3.5):
// - GET /v1/catalog/vehicles (público): os modelos da agência (preço, aluguel, velocidade, força) e as regras (autoescola,
//   IPVA, recompra, revisão, corridas por dia, gasolina e prêmios);
// - GET /v1/vehicles: os carros da conta, com a situação, os atributos de agora, o valor, a recompra e o IPVA;
// - GET /v1/races: as últimas 20 corridas da conta;
// - as ações: autoescola (POST /v1/avatars/:id/license), compra e aluguel (POST /v1/vehicles), IPVA, revisão, oficina,
//   venda para a agência e corrida do dia (POST /v1/vehicles/:id/...).
// Quem decide é o servidor (ADR-0002): preço, limite, habilitação e a chave de cada cobrança. O app só mostra e pede; a
// mensagem de erro é a do próprio game-core, já em português.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Garagem
    {
        public sealed class Modelo
        {
            public string codigo, rotulo, raridade;
            public decimal preco, aluguel;
            public int velocidade, forca;
        }

        public sealed class Carro
        {
            public string id, modelo, rotulo, tipo, estado, pane;
            public DateTime? aluguelAte, ipvaAte, oficinaAte, revisaoAte;
            public decimal? ipva, valor, recompra;
            public bool ipvaPagavel;
            public int velocidade, forca;
            public double conservacao;
            public bool Alugado => tipo == "rental";
        }

        public sealed class Corrida
        {
            public string veiculo, pane;
            public int posicao, de;
            public decimal premio, gasolina;
            public DateTime? quando;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public readonly List<Modelo> Modelos = new List<Modelo>();
        public readonly List<Carro> Carros = new List<Carro>();
        public readonly List<Corrida> Corridas = new List<Corrida>();
        public decimal PrecoAutoescola { get; private set; }
        public double HorasAutoescola { get; private set; } = 3;
        public double ParteIpva { get; private set; }
        public double ParteRevisao { get; private set; }
        public double DiasRevisao { get; private set; }
        public double DiasAluguel { get; private set; }
        public double ParteAluguel { get; private set; }
        public int CorridasPorDia { get; private set; } = 3;
        public decimal Gasolina { get; private set; }
        public readonly List<decimal> Premios = new List<decimal>();
        /// <summary>As corridas da conta hoje (dia UTC), contadas das últimas lidas.</summary>
        public int CorridasHoje(Sessao s)
        {
            if (!s || !s.TemAvatar) return 0;
            var hoje = DateTime.UtcNow.Date;
            var n = 0;
            foreach (var c in Corridas) if (c.quando is DateTime q && q.ToUniversalTime().Date == hoje) n++;
            return n;
        }

        public string Rotulo(string modelo) => Modelos.Find(m => m.codigo == modelo)?.rotulo ?? modelo;

        public static decimal Centavos(string texto) => decimal.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var c) ? c / 100m : 0;

        static decimal? CentavosOuNada(object x, string campo)
        {
            var t = Json.Texto(x, campo, null);
            return string.IsNullOrEmpty(t) ? null : Centavos(t);
        }

        public IEnumerator Atualizar(Sessao s)
        {
            if (Ocupado) yield break;
            Ocupado = true;
            Api.Resposta cat = null, car = null, cor = null;
            yield return Api.Chamar(Api.Game, "/v1/catalog/vehicles", "GET", null, null, x => cat = x);
            if (s && s.Logado)
            {
                yield return Api.Chamar(Api.Game, "/v1/vehicles", "GET", null, s.Token, x => car = x);
                yield return Api.Chamar(Api.Game, "/v1/races", "GET", null, s.Token, x => cor = x);
            }
            Ocupado = false;
            Lido = true;
            if (cat != null && cat.Ok) LerCatalogo(cat.dados);
            if (car != null && car.Ok) LerCarros(car.dados);
            if (cor != null && cor.Ok) LerCorridas(cor.dados);
            Mensagem = cat != null && !cat.Ok ? cat.erro : car != null && !car.Ok ? car.erro : cor != null && !cor.Ok ? cor.erro : null;
        }

        /// <summary>Autoescola: paga e o avatar fica parado algumas horas; depois, habilitado.</summary>
        public IEnumerator Autoescola(Sessao s) =>
            Pedir(s, $"/v1/avatars/{s.AvatarId}/license", new Dictionary<string, object>(),
                _ => $"Autoescola paga: {Fazenda.Br(PrecoAutoescola)} THALER. Habilitado daqui a {HorasAutoescola:0} h (sem trabalhar nem lazer até lá).");

        /// <summary>Compra ou aluga o modelo na agência.</summary>
        public IEnumerator Comprar(Sessao s, Modelo m, bool alugar) =>
            Pedir(s, "/v1/vehicles", new Dictionary<string, object> { ["model"] = m.codigo, ["rent"] = alugar },
                _ => alugar ? $"{m.rotulo} alugado por {DiasAluguel:0} dias: {Fazenda.Br(m.aluguel)} THALER." : $"{m.rotulo} comprado: {Fazenda.Br(m.preco)} THALER. Chame-o na aba Meus carros.");

        public IEnumerator PagarIpva(Sessao s, Carro c) =>
            Pedir(s, $"/v1/vehicles/{c.id}/ipva", new Dictionary<string, object>(), _ => $"IPVA do {c.rotulo} pago: {Fazenda.Br(c.ipva ?? 0)} THALER.");

        public IEnumerator Revisao(Sessao s, Carro c) =>
            Pedir(s, $"/v1/vehicles/{c.id}/revision", new Dictionary<string, object>(),
                d => $"Revisão do {c.rotulo}: {Fazenda.Br(Centavos(Json.Texto(d, "cents", "0")))} THALER. Menos panes por {DiasRevisao:0} dias.");

        public IEnumerator Oficina(Sessao s, Carro c) =>
            Pedir(s, $"/v1/vehicles/{c.id}/repair", new Dictionary<string, object>(),
                d => $"{c.rotulo} na oficina: {Fazenda.Br(Centavos(Json.Texto(d, "cents", "0")))} THALER, pronto em {DiasPane(c.pane)} dia(s).");

        public IEnumerator Vender(Sessao s, Carro c) =>
            Pedir(s, $"/v1/vehicles/{c.id}/sell", new Dictionary<string, object>(),
                d => $"{c.rotulo} vendido para a agência: +{Fazenda.Br(Centavos(Json.Texto(d, "sold.cents", "0")))} THALER.");

        /// <summary>A corrida do dia com o avatar da sessão: gasolina antes, resultado com a semente, prêmio do pool.</summary>
        public IEnumerator Correr(Sessao s, Carro c) =>
            Pedir(s, $"/v1/vehicles/{c.id}/races", new Dictionary<string, object> { ["avatar_id"] = s.AvatarId }, d =>
            {
                var pos = (int)Json.Numero(d, "race.position");
                var de = (int)Json.Numero(d, "race.of", 8);
                var premio = Centavos(Json.Texto(d, "race.prize", "0"));
                var pane = Json.Texto(d, "race.breakdown", null);
                var resto = (int)Json.Numero(d, "races_left_today");
                return $"{pos}º de {de} com o {c.rotulo}" + (premio > 0 ? $": +{Fazenda.Br(premio)} THALER de prêmio." : ".")
                    + (string.IsNullOrEmpty(pane) ? "" : $" Pane {pane} no fim: leve à oficina.")
                    + $" Restam {resto} corrida(s) hoje.";
            });

        public static int DiasPane(string pane) => pane switch { "grave" => 7, "moderado" => 3, _ => 1 };

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, Func<object, string> ok)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, caminho, "POST", corpo, s.Token, x => r = x, Guid.NewGuid().ToString());
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_thaler" => "THALER insuficiente.",
            "vehicles_disabled" or "races_disabled" or "ledger_unavailable" => "A agência está fechada agora (o ledger não respondeu).",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void LerCatalogo(object d)
        {
            Modelos.Clear();
            foreach (var x in Json.Lista(d, "models"))
                Modelos.Add(new Modelo
                {
                    codigo = Json.Texto(x, "code"),
                    rotulo = Json.Texto(x, "label"),
                    raridade = Json.Texto(x, "rarity", ""),
                    preco = Centavos(Json.Texto(x, "price", "0")),
                    aluguel = Centavos(Json.Texto(x, "rent_price", "0")),
                    velocidade = (int)Json.Numero(x, "speed"),
                    forca = (int)Json.Numero(x, "power"),
                });
            PrecoAutoescola = Centavos(Json.Texto(d, "rules.license_price", "0"));
            HorasAutoescola = Json.Numero(d, "rules.license_hours", 3);
            ParteIpva = Json.Numero(d, "rules.ipva_share");
            ParteAluguel = Json.Numero(d, "rules.rent_share");
            DiasAluguel = Json.Numero(d, "rules.rent_days", 3);
            ParteRevisao = Json.Numero(d, "races.revision_share");
            DiasRevisao = Json.Numero(d, "races.revision_days", 30);
            CorridasPorDia = (int)Json.Numero(d, "races.per_day", 3);
            Gasolina = Centavos(Json.Texto(d, "races.fuel", "0"));
            Premios.Clear();
            foreach (var p in Json.Lista(d, "races.prizes")) Premios.Add(Centavos(Convert.ToString(p)));
        }

        void LerCarros(object d)
        {
            Carros.Clear();
            foreach (var x in Json.Lista(d, "vehicles"))
                Carros.Add(new Carro
                {
                    id = Json.Texto(x, "id"),
                    modelo = Json.Texto(x, "model"),
                    rotulo = Json.Texto(x, "label"),
                    tipo = Json.Texto(x, "kind"),
                    estado = Json.Texto(x, "state"),
                    pane = Json.Texto(x, "breakdown", null),
                    aluguelAte = Moradia.Data(Json.Texto(x, "rental_until", null)),
                    ipvaAte = Moradia.Data(Json.Texto(x, "ipva_paid_until", null)),
                    oficinaAte = Moradia.Data(Json.Texto(x, "repair_until", null)),
                    revisaoAte = Moradia.Data(Json.Texto(x, "revision_until", null)),
                    ipva = CentavosOuNada(x, "ipva_cents"),
                    valor = CentavosOuNada(x, "value_cents"),
                    recompra = CentavosOuNada(x, "buyback_cents"),
                    ipvaPagavel = Json.Em(x, "ipva_payable") is true,
                    velocidade = (int)Json.Numero(x, "attributes.speed"),
                    forca = (int)Json.Numero(x, "attributes.power"),
                    conservacao = Json.Numero(x, "attributes.factor", 1),
                });
        }

        void LerCorridas(object d)
        {
            Corridas.Clear();
            foreach (var x in Json.Lista(d, "races"))
                Corridas.Add(new Corrida
                {
                    veiculo = Json.Texto(x, "vehicle_id"),
                    pane = Json.Texto(x, "breakdown", null),
                    posicao = (int)Json.Numero(x, "position"),
                    de = (int)Json.Numero(x, "of", 8),
                    premio = Centavos(Json.Texto(x, "prize", "0")),
                    gasolina = Centavos(Json.Texto(x, "fuel", "0")),
                    quando = Moradia.Data(Json.Texto(x, "created_at", null)),
                });
        }

        /// <summary>A situação do carro em palavras.</summary>
        public static string Situacao(Carro c) => c.estado switch
        {
            "ok" => c.Alugado && c.aluguelAte is DateTime a ? $"Alugado até {a.ToLocalTime():dd/MM HH:mm}" : "Em dia",
            "suspended" => "Suspenso: IPVA atrasado",
            "worn_out" => "Gasto (vida útil acabou): só vende",
            "expired" => "Aluguel vencido",
            "broken" => $"Com pane {c.pane}: leve à oficina",
            "repairing" => c.oficinaAte is DateTime o ? $"Na oficina até {o.ToLocalTime():dd/MM HH:mm}" : "Na oficina",
            "pending" => "Aguardando a cobrança",
            _ => c.estado,
        };
    }
}
