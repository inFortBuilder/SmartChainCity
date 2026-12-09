// A moradia no Celular (app Casa): onde o avatar mora e a rotina de casa, pelas rotas do game-core.
// - a moradia: GET /v1/avatars/:id/housing (o fator do turno, a estadia paga e as casas próprias) e os hotéis de jogador
//   da cidade (GET /v1/housing/hotels);
// - morar: POST /v1/avatars/:id/housing {kind, level, days, hotel_id?} (aluguel no residencial da Prefeitura ou hotel)
//   e DELETE para sair (sem reembolso);
// - a rotina: dormir 4 ou 8 h (POST /rest), a higiene em casa (POST /chores) e a refeição do hotel (POST /housing/meal),
//   com o descanso e as horas acordado do avatar (GET /v1/avatars).
// A regra é do servidor (sem moradia regular, o turno e o descanso rendem metade); o app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Moradia
    {
        public const string CidadeCodigo = "pittsburg";

        public sealed class Estadia
        {
            public string tipo; // aluguel | hotel
            public int nivel, refeicoesHoje;
            public DateTime? desde, ate;
            public string hotelId;
        }

        public sealed class Casa
        {
            public string id, rotulo;
            public bool regular, arrendada;
            public DateTime? regularAte;
        }

        public sealed class NivelHotel
        {
            public int nivel, refeicoes;
            public decimal diaria;
        }

        public sealed class HotelJogador
        {
            public string id, rotulo;
            public int nivel, quartos, hospedes, refeicoes;
            public bool aberto, meu;
            public decimal? diaria;
            public bool Lotado => hospedes >= quartos;
        }

        public sealed class Tarefa
        {
            public string codigo, rotulo;
            public int higiene, saude, felicidade;
            public DateTime? liberaEm; // null: já pode
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        // A moradia.
        public double Fator { get; private set; } = 1;
        public Estadia Atual { get; private set; }
        public readonly List<Casa> Casas = new List<Casa>();
        public bool WorldLigado { get; private set; }
        public decimal AluguelDia { get; private set; } = 15;
        public readonly List<NivelHotel> Niveis = new List<NivelHotel>();
        public int MaxDias { get; private set; } = 30;
        public double FatorSemMoradia { get; private set; } = 0.5;
        public readonly List<HotelJogador> Hoteis = new List<HotelJogador>();
        public bool TemMoradia => Fator >= 1;

        // A rotina (do avatar e do catálogo).
        public int Energia { get; private set; }
        public int Higiene { get; private set; }
        public DateTime? DormindoAte { get; private set; }
        public int EnergiaAoAcordar { get; private set; }
        public DateTime? DormirAte { get; private set; } // a hora-limite das 16 h acordado
        public bool PrecisaDormir { get; private set; }
        public readonly List<Tarefa> Tarefas = new List<Tarefa>();
        public readonly List<int> HorasDeSono = new List<int>();
        public bool Dormindo => DormindoAte is DateTime d && d > DateTime.UtcNow;

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta moradia = null, avatars = null, hoteis = null, rotina = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/housing", "GET", null, s.Token, x => moradia = x);
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => avatars = x);
            yield return Api.Chamar(Api.Game, $"/v1/housing/hotels?city={CidadeCodigo}", "GET", null, s.Token, x => hoteis = x);
            if (Tarefas.Count == 0) yield return Api.Chamar(Api.Game, "/v1/catalog/routine", "GET", null, null, x => rotina = x);
            Ocupado = false;
            Lido = true;
            if (rotina != null && rotina.Ok) LerRotina(rotina.dados);
            if (moradia != null && moradia.Ok) LerMoradia(moradia.dados);
            if (avatars != null && avatars.Ok) LerAvatar(Json.Em(avatars.dados, "avatars.0"));
            if (hoteis != null && hoteis.Ok) LerHoteis(hoteis.dados);
            Mensagem = moradia != null && !moradia.Ok ? moradia.erro : null;
        }

        /// <summary>Aluguel no residencial da Prefeitura ou hotel do jogo (nível 1 a 3), por `dias`.</summary>
        public IEnumerator Morar(Sessao s, string tipo, int nivel, int dias) =>
            Pedir(s, "POST", "/housing", new Dictionary<string, object> { ["kind"] = tipo, ["level"] = nivel, ["days"] = dias }, true,
                d => $"{(tipo == "hotel" ? $"Hotel nível {nivel}" : "Aluguel no residencial")}: −{T(Json.Texto(d, "purchase.price", "0"))} THALER, até {Dia(Json.Texto(d, "housing.stay.until", null))}.");

        /// <summary>Hotel de jogador (o nível é o do hotel; 90% da diária vai para o dono).</summary>
        public IEnumerator MorarNoHotel(Sessao s, HotelJogador h, int dias) =>
            Pedir(s, "POST", "/housing", new Dictionary<string, object> { ["kind"] = "hotel", ["level"] = h.nivel, ["days"] = dias, ["hotel_id"] = h.id }, true,
                d => $"{h.rotulo}: −{T(Json.Texto(d, "purchase.price", "0"))} THALER, até {Dia(Json.Texto(d, "housing.stay.until", null))}.");

        public IEnumerator Sair(Sessao s) => Pedir(s, "DELETE", "/housing", null, false, _ => "Saiu da moradia paga (sem reembolso).");

        public IEnumerator Dormir(Sessao s, int horas) =>
            Pedir(s, "POST", "/rest", new Dictionary<string, object> { ["hours"] = horas }, false, d =>
            {
                var energia = (int)Json.Numero(d, "avatar.rest.energy");
                var comCasa = Json.Em(d, "housed") is true;
                return $"Dormindo {horas} h: acorda com +{energia} de energia{(comCasa ? "" : " (sem moradia regular, metade)")}.";
            });

        public IEnumerator FazerTarefa(Sessao s, Tarefa t) =>
            Pedir(s, "POST", "/chores", new Dictionary<string, object> { ["code"] = t.codigo }, false, _ => $"{t.rotulo}: feito (+{t.higiene} de higiene).");

        public IEnumerator RefeicaoDoHotel(Sessao s) => Pedir(s, "POST", "/housing/meal", null, false, _ => "Refeição do hotel servida.");

        IEnumerator Pedir(Sessao s, string metodo, string caminho, object corpo, bool chave, Func<object, string> ok)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}{caminho}", metodo,
                metodo == "DELETE" ? null : corpo ?? new Dictionary<string, object>(), s.Token, x => r = x, chave ? Guid.NewGuid().ToString() : null);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        /// <summary>O erro do servidor em palavras do jogo (os códigos mais comuns), senão a mensagem dele.</summary>
        static string Erro(Api.Resposta r)
        {
            return r.erroCodigo switch
            {
                "no_home" => "Sem moradia regular: alugue ou vá para um hotel.",
                "not_tired" => "O avatar está com a energia cheia.",
                "resting" => "O avatar já está dormindo.",
                "shift_running" => "O avatar está trabalhando.",
                "chore_cooldown" => "Já fez isso há pouco: de novo daqui a algumas horas.",
                "in_hospital" => "O avatar está internado.",
                "insufficient_funds" => "Saldo de THALER insuficiente.",
                "hotel_meals_used" => r.erro,
                _ => r.erro ?? "Não foi possível falar com o servidor.",
            };
        }

        void LerMoradia(object d)
        {
            Fator = Json.Numero(d, "factor", 1);
            WorldLigado = Json.Em(d, "world_on") is true;
            var e = Json.Em(d, "stay");
            Atual = e == null ? null : new Estadia
            {
                tipo = Json.Texto(e, "kind"),
                nivel = (int)Json.Numero(e, "level", 1),
                desde = Data(Json.Texto(e, "since", null)),
                ate = Data(Json.Texto(e, "until", null)),
                refeicoesHoje = (int)Json.Numero(e, "meals_left_today"),
                hotelId = Json.Texto(e, "hotel_id", null),
            };
            Casas.Clear();
            foreach (var c in Json.Lista(d, "own_homes"))
                Casas.Add(new Casa
                {
                    id = Json.Texto(c, "id"),
                    rotulo = Json.Texto(c, "label", "Casa"),
                    regular = Json.Em(c, "regular") is true,
                    arrendada = Json.Em(c, "lease") is true,
                    regularAte = Data(Json.Texto(c, "regular_until", null)),
                });
            var p = Json.Em(d, "prices");
            if (p != null)
            {
                AluguelDia = Thaler(Json.Texto(p, "aluguel.cents_per_day", "1500"));
                MaxDias = (int)Json.Numero(p, "max_days", 30);
                FatorSemMoradia = Json.Numero(p, "unhoused_factor", 0.5);
                Niveis.Clear();
                foreach (var h in Json.Lista(p, "hotel"))
                    Niveis.Add(new NivelHotel { nivel = (int)Json.Numero(h, "level"), diaria = Thaler(Json.Texto(h, "cents_per_day", "0")), refeicoes = (int)Json.Numero(h, "meals_per_day") });
            }
        }

        void LerAvatar(object a)
        {
            if (a == null) return;
            Energia = (int)Json.Numero(a, "attributes.energy");
            Higiene = (int)Json.Numero(a, "attributes.hygiene");
            var r = Json.Em(a, "rest");
            DormindoAte = r == null ? null : Data(Json.Texto(r, "ends_at", null));
            EnergiaAoAcordar = r == null ? 0 : (int)Json.Numero(r, "energy");
            DormirAte = Data(Json.Texto(a, "must_rest_at", null));
            PrecisaDormir = Json.Em(a, "status.mustRest") is true;
            foreach (var t in Tarefas) t.liberaEm = Data(Json.Texto(a, $"chores.{t.codigo}", null));
        }

        void LerHoteis(object d)
        {
            Hoteis.Clear();
            foreach (var h in Json.Lista(d, "hotels"))
            {
                var diaria = Json.Texto(h, "cents_per_day", null);
                Hoteis.Add(new HotelJogador
                {
                    id = Json.Texto(h, "id"),
                    rotulo = Json.Texto(h, "label", "Hotel"),
                    nivel = (int)Json.Numero(h, "level", 1),
                    quartos = (int)Json.Numero(h, "rooms"),
                    hospedes = (int)Json.Numero(h, "guests"),
                    refeicoes = (int)Json.Numero(h, "meals_per_day"),
                    aberto = Json.Em(h, "open") is true,
                    meu = Json.Em(h, "mine") is true,
                    diaria = diaria == null ? (decimal?)null : Thaler(diaria),
                });
            }
        }

        void LerRotina(object d)
        {
            HorasDeSono.Clear();
            foreach (var h in Json.Lista(d, "rest.hours")) HorasDeSono.Add(Convert.ToInt32(h, CultureInfo.InvariantCulture));
            if (HorasDeSono.Count == 0) HorasDeSono.AddRange(new[] { 4, 8 });
            Tarefas.Clear();
            foreach (var c in Json.Lista(d, "chores"))
                Tarefas.Add(new Tarefa
                {
                    codigo = Json.Texto(c, "code"),
                    rotulo = Json.Texto(c, "label"),
                    higiene = (int)Json.Numero(c, "hygiene"),
                    saude = (int)Json.Numero(c, "health"),
                    felicidade = (int)Json.Numero(c, "happiness"),
                });
        }

        /// <summary>O nome da estadia para a tela: "Hotel nível 2", "Aluguel no residencial".</summary>
        public string NomeEstadia(Estadia e)
        {
            if (e == null) return "Sem moradia paga";
            if (e.tipo == "aluguel") return "Aluguel no residencial da Prefeitura";
            var h = e.hotelId == null ? null : Hoteis.Find(x => x.id == e.hotelId);
            return h != null ? $"{h.rotulo} (nível {e.nivel})" : $"Hotel do jogo, nível {e.nivel}";
        }

        public static decimal Thaler(string centavos) => Banco.Thaler(centavos);

        static string T(string centavos) => Thaler(centavos).ToString("N2", Formato.Br);

        public static string Dia(string iso) => Data(iso) is DateTime d ? d.ToLocalTime().ToString("dd/MM HH:mm") : "—";

        public static DateTime? Data(string iso) =>
            iso != null && DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : (DateTime?)null;
    }
}
