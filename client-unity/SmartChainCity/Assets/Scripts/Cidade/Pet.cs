// O pet do avatar (E3.1) no Celular (app Pet), pelas rotas do game-core:
// - o catálogo: GET /v1/catalog/petshop (as espécies com o preço da adoção, os serviços, o passeio e os níveis);
// - o avatar: GET /v1/avatars (o pet: espécie, nome, vivo ou morto, nível, experiência, alimentação, água e felicidade
//   de 0 a 5, triste, no hotel até);
// - adotar: POST /pet {species, name}; serviços do Pet Shop: POST /pet/services {service} (ração, banho, tosa, hotel),
//   os dois cobrados pelo ledger com a chave de idempotência;
// - de graça: POST /pet/actions {action} (água, passeio, enterrar);
// - Pet Sitter: GET /v1/pet-sitters?avatar_id (os que atendem e a estadia do pet), POST /pet/sitter {sitter_avatar_id}
//   (24 h, como o hotel, 90% para o sitter); quem é Pet Sitter: GET/PUT /v1/avatars/:id/pet-sitter {open, price}.
// A regra é do servidor; o app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Pet
    {
        public const int Maximo = 5;

        public sealed class Opcao
        {
            public string codigo, rotulo;
            public decimal preco;
        }

        public sealed class Sitter
        {
            public string avatarId;
            public decimal preco;
            public int vagas;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;
        public bool UltimoOk { get; private set; }

        // O catálogo.
        public readonly List<Opcao> Especies = new List<Opcao>();
        public readonly List<Opcao> Servicos = new List<Opcao>();
        public int EnergiaDoPasseio { get; private set; } = 5;

        // O pet (Tem = false: sem pet).
        public bool Tem { get; private set; }
        public string Especie { get; private set; }
        public string EspecieRotulo { get; private set; }
        public string Nome { get; private set; }
        public bool Vivo { get; private set; }
        public int Nivel { get; private set; }
        public int Xp { get; private set; }
        public int? ProximoNivel { get; private set; }
        public double Multiplicador { get; private set; } = 1;
        public int Alimentacao { get; private set; }
        public int Agua { get; private set; }
        public int Felicidade { get; private set; }
        public bool Triste { get; private set; }
        public DateTime? NoHotelAte { get; private set; }

        // O avatar.
        public int EnergiaAvatar { get; private set; }
        public bool PodeLazer { get; private set; }
        public bool Internado { get; private set; }

        // Pet Sitter.
        public readonly List<Sitter> Sitters = new List<Sitter>();
        public bool ComSitter { get; private set; }
        public decimal DiariaMin { get; private set; } = 10;
        public decimal DiariaMax { get; private set; } = 40;
        public int Capacidade { get; private set; } = 3;
        /// <summary>O avatar é Pet Sitter (a profissão): o painel de quem atende.</summary>
        public bool SouSitter { get; private set; }
        public bool Atendendo { get; private set; }
        public decimal MinhaDiaria { get; private set; } = 20;
        public int MinhasVagas { get; private set; }
        public int Cuidando { get; private set; }
        public DateTime? PrimeiroVaiEmbora { get; private set; }

        public bool NoHotel => NoHotelAte is DateTime d && d > DateTime.UtcNow;
        public bool PodePasseio => Tem && Vivo && !NoHotel && !Internado && Agua > 1 && PodeLazer && EnergiaAvatar >= EnergiaDoPasseio;

        public Opcao Servico(string codigo) => Servicos.Find(s => s.codigo == codigo);

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta catalogo = null, avatars = null, sitters = null, painel = null;
            if (Especies.Count == 0) yield return Api.Chamar(Api.Game, "/v1/catalog/petshop", "GET", null, null, x => catalogo = x);
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => avatars = x);
            yield return Api.Chamar(Api.Game, $"/v1/pet-sitters?avatar_id={s.AvatarId}", "GET", null, s.Token, x => sitters = x);
            SouSitter = s.ProfissaoCodigo == "pet_sitter";
            if (SouSitter) yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/pet-sitter", "GET", null, s.Token, x => painel = x);
            Ocupado = false;
            Lido = true;
            if (catalogo != null && catalogo.Ok) LerCatalogo(catalogo.dados);
            if (avatars != null && avatars.Ok) LerAvatar(Json.Em(avatars.dados, "avatars.0"));
            if (sitters != null && sitters.Ok) LerSitters(sitters.dados);
            if (painel != null && painel.Ok) LerPainel(painel.dados);
            Mensagem = catalogo != null && !catalogo.Ok ? catalogo.erro : avatars != null && !avatars.Ok ? avatars.erro : null;
        }

        public IEnumerator Adotar(Sessao s, string especie, string nome) =>
            Pedir(s, "/pet", new Dictionary<string, object> { ["species"] = especie, ["name"] = nome }, true,
                d => $"{nome} chegou: −{Mercado.T(Json.Texto(d, "purchase.price", "0"))} THALER.");

        public IEnumerator Servico(Sessao s, Opcao o) =>
            Pedir(s, "/pet/services", new Dictionary<string, object> { ["service"] = o.codigo }, true,
                d => $"{o.rotulo} para {Nome}: −{Mercado.T(Json.Texto(d, "purchase.price", "0"))} THALER.");

        public IEnumerator Acao(Sessao s, string acao)
        {
            var nome = Nome ?? "o pet";
            return Pedir(s, "/pet/actions", new Dictionary<string, object> { ["action"] = acao }, false, d => acao switch
            {
                "enterrar" => $"{nome} foi enterrado. O Pet Shop tem outros esperando.",
                "agua" => $"{nome} bebeu água.",
                _ => $"Passeio com {nome}: energia {Json.Numero(d, "avatar.attributes.energy")}/10, felicidade {Json.Numero(d, "avatar.attributes.happiness")}/10.",
            });
        }

        public IEnumerator DeixarComSitter(Sessao s, Sitter x) =>
            Pedir(s, "/pet/sitter", new Dictionary<string, object> { ["sitter_avatar_id"] = x.avatarId }, true,
                d => $"{Nome} ficou com o Pet Sitter por 24 h: −{Mercado.T(Json.Texto(d, "purchase.price", "0"))} THALER.");

        /// <summary>Quem é Pet Sitter abre (ou fecha) o atendimento com a diária, em THALER.</summary>
        public IEnumerator Atender(Sessao s, bool abrir, decimal diaria)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            var centavos = ((long)Math.Round(diaria * 100)).ToString();
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/pet-sitter", "PUT",
                new Dictionary<string, object> { ["open"] = abrir, ["price"] = centavos }, s.Token, x => r = x);
            Ocupado = false;
            yield return Atualizar(s);
            UltimoOk = r.Ok;
            Mensagem = r.Ok ? abrir ? $"Atendendo por {diaria.ToString("N2", Formato.Br)} THALER a diária." : "Parou de atender." : Erro(r);
        }

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, bool chave, Func<object, string> ok)
        {
            UltimoOk = false;
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}{caminho}", "POST", corpo, s.Token, x => r = x, chave ? Guid.NewGuid().ToString() : null);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            UltimoOk = r.Ok;
            Mensagem = r.Ok ? ok(r.dados) : Erro(r);
        }

        /// <summary>O erro do servidor em palavras do jogo (os códigos mais comuns), senão a mensagem dele.</summary>
        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_thaler" or "insufficient_funds" => "Saldo de THALER insuficiente.",
            "in_hospital" => "O avatar está internado.",
            "ledger_unavailable" => "O Pet Shop está fechado agora.",
            "pet_not_hungry" or "pet_in_hotel" or "has_pet" or "pet_alive" or "invalid_name" => r.erro,
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void LerCatalogo(object d)
        {
            Especies.Clear();
            foreach (var x in Json.Lista(d, "species"))
                Especies.Add(new Opcao { codigo = Json.Texto(x, "code"), rotulo = Json.Texto(x, "label"), preco = Moradia.Thaler(Json.Texto(x, "price", "0")) });
            Servicos.Clear();
            foreach (var x in Json.Lista(d, "services"))
                Servicos.Add(new Opcao { codigo = Json.Texto(x, "code"), rotulo = Json.Texto(x, "label"), preco = Moradia.Thaler(Json.Texto(x, "price", "0")) });
            EnergiaDoPasseio = -(int)Json.Numero(d, "walk.avatar_energy", -5);
        }

        void LerAvatar(object a)
        {
            if (a == null) return;
            EnergiaAvatar = (int)Json.Numero(a, "attributes.energy");
            PodeLazer = Json.Em(a, "status.canLeisure") is true;
            Internado = Json.Texto(a, "hospital_until", null) != null;
            var p = Json.Em(a, "pet");
            Tem = p != null;
            if (!Tem) return;
            Especie = Json.Texto(p, "species");
            EspecieRotulo = Json.Texto(p, "species_label", Especie);
            Nome = Json.Texto(p, "name");
            Vivo = Json.Em(p, "alive") is true;
            Nivel = (int)Json.Numero(p, "level", 3);
            Xp = (int)Json.Numero(p, "xp");
            ProximoNivel = Json.Em(p, "next_level_xp") == null ? (int?)null : (int)Json.Numero(p, "next_level_xp");
            Multiplicador = Json.Numero(p, "multiplier", 1);
            Alimentacao = (int)Json.Numero(p, "attributes.food");
            Agua = (int)Json.Numero(p, "attributes.water");
            Felicidade = (int)Json.Numero(p, "attributes.happiness");
            Triste = Json.Em(p, "sad") is true;
            NoHotelAte = Moradia.Data(Json.Texto(p, "hotel_until", null));
        }

        void LerSitters(object d)
        {
            Sitters.Clear();
            foreach (var x in Json.Lista(d, "sitters"))
                Sitters.Add(new Sitter { avatarId = Json.Texto(x, "avatar_id"), preco = Moradia.Thaler(Json.Texto(x, "price", "0")), vagas = (int)Json.Numero(x, "slots") });
            DiariaMin = Moradia.Thaler(Json.Texto(d, "price_min", "1000"));
            DiariaMax = Moradia.Thaler(Json.Texto(d, "price_max", "4000"));
            Capacidade = (int)Json.Numero(d, "capacity", 3);
            ComSitter = Json.Em(d, "stay") != null;
        }

        void LerPainel(object d)
        {
            var o = Json.Em(d, "offer");
            Atendendo = o != null && Json.Em(o, "open") is true;
            if (o != null) MinhaDiaria = Moradia.Thaler(Json.Texto(o, "price", "2000"));
            MinhasVagas = o != null ? (int)Json.Numero(o, "slots") : Capacidade;
            var lista = Json.Lista(d, "caring");
            Cuidando = lista.Count;
            PrimeiroVaiEmbora = Cuidando > 0 ? Moradia.Data(Json.Texto(lista[0], "ends_at", null)) : null;
        }
    }
}
