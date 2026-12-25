// O lazer no Celular (app Lazer), pelas rotas do game-core e do world (E3.3):
// - GET /v1/catalog/leisure: as atividades, onde acontecem, o que mexem no avatar e o intervalo entre elas;
// - GET /v1/world/cities/:cidade/venues: as academias e galerias de jogadores, com a entrada e se estão abertas;
// - GET /v1/avatars: a energia, a felicidade, a saúde, a educação e quando cada atividade libera de novo;
// - POST /v1/avatars/:id/leisure {activity, venue_id?}: faz a atividade. No parque é de graça; no negócio de outro
//   jogador, a entrada vai 90% para o dono e 10% para a queima; no próprio, não paga.
// Quem decide é o servidor (ADR-0002): a entrada, o efeito, a energia mínima e o intervalo. O app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Lazer
    {
        public sealed class Atividade
        {
            public string codigo, rotulo, lugar; // lugar: parque | academia | galeria
            public int energia, felicidade, saude, educacao; // só a direção (-1, 0 ou 1), como o servidor mostra
            public DateTime? liberaEm; // null: já pode
            public bool Livre => liberaEm is not DateTime d || d <= DateTime.UtcNow;
        }

        public sealed class Negocio
        {
            public string id, rotulo, atividade, codigoLote, fase;
            public int lote;
            public decimal entrada;
            public bool aberto, meu;
            /// <summary>O que o jogador paga: no próprio negócio, nada.</summary>
            public decimal Paga => meu ? 0 : entrada;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public readonly List<Atividade> Atividades = new List<Atividade>();
        public readonly List<Negocio> Negocios = new List<Negocio>();
        public bool NegociosLigados { get; private set; }
        public int IntervaloHoras { get; private set; } = 4;
        public int ParteDoDono { get; private set; } = 90;

        public int Energia { get; private set; }
        public int Felicidade { get; private set; }
        public int Saude { get; private set; }
        public int Educacao { get; private set; }
        /// <summary>O avatar pode ter lazer agora (energia, saúde, sono e trabalho, pelo servidor).</summary>
        public bool Pode { get; private set; }

        public Atividade Achar(string codigo) => Atividades.Find(x => x.codigo == codigo);

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta cat = null, neg = null, av = null;
            if (Atividades.Count == 0) yield return Api.Chamar(Api.Game, "/v1/catalog/leisure", "GET", null, null, x => cat = x);
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Moradia.CidadeCodigo}/venues", "GET", null, s.Token, x => neg = x);
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => av = x);
            Ocupado = false;
            Lido = true;
            if (cat != null && cat.Ok) LerCatalogo(cat.dados);
            if (neg.Ok) LerNegocios(neg.dados);
            if (av.Ok) LerAvatar(Json.Em(av.dados, "avatars.0"));
            Mensagem = cat != null && !cat.Ok ? Erro(cat) : !av.Ok ? Erro(av) : !neg.Ok ? "As academias e galerias não responderam agora." : null;
        }

        /// <summary>Faz a atividade: no parque (negocio null) ou no negócio de um jogador.</summary>
        public IEnumerator Fazer(Sessao s, Atividade a, Negocio negocio)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            var corpo = new Dictionary<string, object> { ["activity"] = a.codigo };
            if (negocio != null) corpo["venue_id"] = negocio.id;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/leisure", "POST", corpo, s.Token, x => r = x, Guid.NewGuid().ToString());
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            if (!r.Ok)
            {
                Mensagem = Erro(r);
                yield break;
            }
            var preco = Moradia.Thaler(Json.Texto(r.dados, "purchase.price", "0"));
            var at = Json.Em(r.dados, "avatar.attributes");
            Mensagem = $"{a.rotulo}{(preco > 0 ? $": −{Fazenda.Br(preco)} THALER" : "")}. Felicidade {(int)Json.Numero(at, "happiness")}/10, energia {(int)Json.Numero(at, "energy")}/10.";
        }

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_thaler" => "THALER insuficiente para a entrada.",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void LerCatalogo(object d)
        {
            IntervaloHoras = (int)Json.Numero(d, "cooldown_hours", IntervaloHoras);
            ParteDoDono = (int)Math.Round(Json.Numero(d, "owner_share", 0.9) * 100);
            NegociosLigados = Json.Em(d, "venues_on") is true;
            Atividades.Clear();
            foreach (var x in Json.Lista(d, "activities"))
                Atividades.Add(new Atividade
                {
                    codigo = Json.Texto(x, "code"),
                    rotulo = Json.Texto(x, "label"),
                    lugar = Json.Texto(x, "place"),
                    energia = (int)Json.Numero(x, "energy"),
                    felicidade = (int)Json.Numero(x, "happiness"),
                    saude = (int)Json.Numero(x, "health"),
                    educacao = (int)Json.Numero(x, "education"),
                });
        }

        void LerNegocios(object d)
        {
            Negocios.Clear();
            foreach (var x in Json.Lista(d, "venues"))
                Negocios.Add(new Negocio
                {
                    id = Json.Texto(x, "id"),
                    rotulo = Json.Texto(x, "label"),
                    atividade = Json.Texto(x, "activity"),
                    codigoLote = Json.Texto(x, "lot_code"),
                    fase = Json.Texto(x, "phase"),
                    lote = (int)Json.Numero(x, "lot_id", -1),
                    entrada = (decimal)Json.Numero(x, "fee_cents") / 100m,
                    aberto = Json.Em(x, "open") is true,
                    meu = Json.Em(x, "mine") is true,
                });
            // Os abertos primeiro; entre eles, o próprio (de graça) e os mais baratos.
            Negocios.Sort((a, b) => a.aberto != b.aberto ? (a.aberto ? -1 : 1) : a.Paga != b.Paga ? a.Paga.CompareTo(b.Paga) : a.lote.CompareTo(b.lote));
        }

        void LerAvatar(object a)
        {
            if (a == null) return;
            Energia = (int)Json.Numero(a, "attributes.energy");
            Felicidade = (int)Json.Numero(a, "attributes.happiness");
            Saude = (int)Json.Numero(a, "attributes.health");
            Educacao = (int)Json.Numero(a, "attributes.education");
            Pode = Json.Em(a, "status.canLeisure") is true;
            foreach (var x in Atividades) x.liberaEm = Moradia.Data(Json.Texto(a, $"leisure.{x.codigo}", null));
        }
    }
}
