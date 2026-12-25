// O campeonato mensal de futebol de botão no Celular (app Eventos, aba Futebol), pelas rotas do game-core (E3.3):
// - GET /v1/championships/current: as regras, o campeonato do mês (os times, o bolo e o hash da semente) e o do mês
//   passado, com a classificação;
// - POST /v1/championships/current/teams {name, avatar_id}: cria um time e já entra nele;
// - POST /v1/championships/current/teams/:id/members {avatar_id}: entra num time.
// As duas cobram a inscrição, e não há rota para sair do time. Quem decide é o servidor (ADR-0002): na virada do mês
// (UTC) ele disputa, paga os 3 primeiros e devolve a inscrição de quem não jogou. Uma conta só entra uma vez por mês:
// o pedido repetido é recusado e não cobra de novo.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Campeonato
    {
        public sealed class Time
        {
            public string id, nome;
            public int jogadores;
            public bool cheio, meu;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        /// <summary>A leitura deu certo ao menos uma vez.</summary>
        public bool Tem { get; private set; }
        public string Mensagem;
        public bool UltimoOk { get; private set; }

        // As regras.
        public decimal Inscricao { get; private set; }
        public int PorTime { get; private set; }
        public int ParteDoPremio { get; private set; } // % do bolo
        public readonly List<int> Premios = new List<int>(); // % do prêmio, do 1º ao 3º
        public int MinimoTimes { get; private set; }

        // O mês.
        public DateTime? Mes { get; private set; }
        public DateTime? Fim { get; private set; }
        public decimal Bolo { get; private set; }
        public string HashSemente { get; private set; }
        public bool Inscrito { get; private set; }
        public bool Processando { get; private set; } // a cobrança da inscrição ainda não terminou
        public readonly List<Time> Times = new List<Time>();
        public Time Meu => Times.Find(t => t.meu);

        // O mês passado.
        public bool TemUltimo { get; private set; }
        public bool UltimoJogado { get; private set; }
        public readonly List<string> Podio = new List<string>();
        /// <summary>A colocação do meu time no mês passado; 0: não joguei (ou o time estava incompleto).</summary>
        public int MinhaColocacao { get; private set; }
        public string MeuTimeUltimo { get; private set; }

        public IEnumerator Atualizar(Sessao s)
        {
            if (Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, "/v1/championships/current", "GET", null, s && s.Logado ? s.Token : null, x => r = x);
            Ocupado = false;
            Lido = true;
            if (r.Ok) Ler(r.dados);
            UltimoOk = r.Ok;
            Mensagem = r.Ok ? null : Erro(r);
        }

        /// <summary>O nome como o servidor guarda: sem espaços nas pontas nem repetidos.</summary>
        public static string Nome(string n) => string.Join(" ", (n ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        public static bool NomeValido(string n) => Nome(n).Length is >= 2 and <= 30;

        public IEnumerator Criar(Sessao s, string nome) =>
            Pedir(s, "/v1/championships/current/teams", new Dictionary<string, object> { ["name"] = Nome(nome) },
                () => $"Time {Nome(nome)} criado: −{Fazenda.Br(Inscricao)} THALER. Chame mais {PorTime - 1} jogadores.");

        public IEnumerator Entrar(Sessao s, Time t) =>
            Pedir(s, $"/v1/championships/current/teams/{t.id}/members", new Dictionary<string, object>(),
                () => $"Você entrou no {Meu?.nome ?? t.nome} ({Meu?.jogadores}/{PorTime}): −{Fazenda.Br(Inscricao)} THALER.");

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, Func<string> feito)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            corpo["avatar_id"] = s.AvatarId;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, caminho, "POST", corpo, s.Token, x => r = x);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            UltimoOk = r.Ok;
            Mensagem = r.Ok ? feito() : Erro(r);
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_thaler" => "THALER insuficiente para a inscrição.",
            "championships_disabled" => "O campeonato está fora do ar agora.",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void Ler(object d)
        {
            Tem = true;
            Inscricao = Moradia.Thaler(Json.Texto(d, "rules.entry", "0"));
            PorTime = (int)Json.Numero(d, "rules.team_size");
            ParteDoPremio = (int)Math.Round(Json.Numero(d, "rules.prize_share") * 100);
            MinimoTimes = (int)Json.Numero(d, "rules.min_teams");
            Premios.Clear();
            foreach (var x in Json.Lista(d, "rules.prizes")) Premios.Add((int)Math.Round(Convert.ToDouble(x, System.Globalization.CultureInfo.InvariantCulture) * 100));

            Mes = Moradia.Data(Json.Texto(d, "championship.id") + "-01T12:00:00Z");
            Fim = Moradia.Data(Json.Texto(d, "championship.ends_at", null));
            Bolo = Moradia.Thaler(Json.Texto(d, "championship.pool", "0"));
            HashSemente = Json.Texto(d, "championship.seed_commit");
            Inscrito = Json.Em(d, "championship.me") != null;
            Processando = Json.Texto(d, "championship.me.status", null) == "pending";
            Times.Clear();
            foreach (var x in Json.Lista(d, "championship.teams"))
                Times.Add(new Time
                {
                    id = Json.Texto(x, "id"),
                    nome = Json.Texto(x, "name"),
                    jogadores = (int)Json.Numero(x, "players"),
                    cheio = Json.Em(x, "full") is true,
                    meu = Json.Em(x, "mine") is true,
                });
            // O meu primeiro; depois os que têm vaga, os mais perto de completar antes.
            Times.Sort((a, b) => a.meu != b.meu ? (a.meu ? -1 : 1) : a.cheio != b.cheio ? (a.cheio ? 1 : -1)
                : a.jogadores != b.jogadores ? b.jogadores.CompareTo(a.jogadores) : string.Compare(a.nome, b.nome, StringComparison.CurrentCulture));

            TemUltimo = Json.Em(d, "last.result") != null;
            UltimoJogado = Json.Em(d, "last.result.played") is true;
            var meuUltimo = Json.Texto(d, "last.me.team_id", null);
            Podio.Clear();
            MinhaColocacao = 0;
            MeuTimeUltimo = null;
            var lugar = 0;
            foreach (var x in Json.Lista(d, "last.result.ranking"))
            {
                var completo = Json.Em(x, "complete") is true;
                if (completo) lugar++;
                if (completo && lugar <= 3) Podio.Add(Json.Texto(x, "name"));
                if (meuUltimo == null || Json.Texto(x, "teamId") != meuUltimo) continue;
                MeuTimeUltimo = Json.Texto(x, "name");
                MinhaColocacao = completo && UltimoJogado ? lugar : 0;
            }
        }
    }
}
