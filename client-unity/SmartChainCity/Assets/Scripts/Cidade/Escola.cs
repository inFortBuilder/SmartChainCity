// A escola no Celular (app Escola), pelas rotas do game-core (E3.2):
// - GET /v1/catalog/school: o preço da aula e da troca de profissão, o que a aula dá e os marcos dos graus;
// - GET /v1/catalog/professions: as profissões, com a raridade e o THALER por dia;
// - GET /v1/avatars: a educação, a energia, o grau, se a aula de hoje já foi e a troca em curso;
// - POST /v1/avatars/:id/school/class: a aula do dia (uma por dia, na data UTC);
// - POST /v1/avatars/:id/school/change {job}: a matrícula para outra profissão da mesma raridade.
// Quem decide é o servidor (ADR-0002): o preço, o limite e quando a nova profissão vale. O app só mostra e pede.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Escola
    {
        public sealed class Profissao
        {
            public string codigo, rotulo, raridade;
            public decimal porDia; // THALER por dia de turno
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        // O catálogo.
        public bool TemCatalogo { get; private set; }
        public decimal PrecoAula { get; private set; }
        public int GanhoAula { get; private set; }
        public int EnergiaAula { get; private set; } // positivo: o que a aula gasta
        public decimal PrecoTroca { get; private set; }
        public int DiasTroca { get; private set; }
        public readonly List<int> Marcos = new List<int>();
        readonly List<Profissao> profissoes = new List<Profissao>();

        // O avatar.
        public int Educacao { get; private set; }
        public int Energia { get; private set; }
        public int Grau { get; private set; }
        public int? ProximoGrau { get; private set; }
        public bool AulaFeita { get; private set; }
        public bool Internado { get; private set; }
        public string Emprego { get; private set; }
        public string EmpregoRotulo { get; private set; }
        public string Raridade { get; private set; }
        /// <summary>A troca em curso: para qual profissão e até quando. Null: nenhuma.</summary>
        public string TrocaRotulo { get; private set; }
        public DateTime? TrocaAte { get; private set; }

        /// <summary>O quanto a educação multiplica o ganho do turno: de 1 a 3 (ADR-0013).</summary>
        public decimal Multiplicador => 1 + Educacao / 50m;
        public bool Trocando => TrocaAte is DateTime d && d > DateTime.UtcNow;

        /// <summary>As profissões para onde dá para trocar: da mesma raridade, menos a atual. As que rendem mais primeiro.</summary>
        public List<Profissao> Opcoes()
        {
            var l = profissoes.FindAll(p => p.raridade == Raridade && p.codigo != Emprego);
            l.Sort((a, b) => a.porDia != b.porDia ? b.porDia.CompareTo(a.porDia) : string.Compare(a.rotulo, b.rotulo, StringComparison.CurrentCulture));
            return l;
        }

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta cat = null, prof = null, av = null;
            if (!TemCatalogo) yield return Api.Chamar(Api.Game, "/v1/catalog/school", "GET", null, null, x => cat = x);
            if (profissoes.Count == 0) yield return Api.Chamar(Api.Game, "/v1/catalog/professions", "GET", null, null, x => prof = x);
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => av = x);
            Ocupado = false;
            Lido = true;
            if (cat != null && cat.Ok) LerCatalogo(cat.dados);
            if (prof != null && prof.Ok) LerProfissoes(prof.dados);
            if (av.Ok) LerAvatar(Json.Em(av.dados, "avatars.0"));
            Mensagem = cat != null && !cat.Ok ? Erro(cat) : prof != null && !prof.Ok ? Erro(prof) : !av.Ok ? Erro(av) : null;
        }

        /// <summary>A aula do dia.</summary>
        public IEnumerator Aula(Sessao s) => Pedir(s, "class", null, r =>
        {
            var at = Json.Em(r.dados, "avatar.attributes");
            return $"Aula feita: −{Preco(r)} THALER. Educação {(int)Json.Numero(at, "education")}/100, energia {(int)Json.Numero(at, "energy")}/10.";
        });

        /// <summary>A matrícula para outra profissão: dias de escola sem trabalhar, e a nova vale no fim.</summary>
        public IEnumerator Trocar(Sessao s, Profissao p) => Pedir(s, "change", new Dictionary<string, object> { ["job"] = p.codigo }, r =>
            $"Matrícula para {p.rotulo}: −{Preco(r)} THALER. Volta a trabalhar em {Impostos.Falta(Moradia.Data(Json.Texto(r.dados, "avatar.school.changing_to.ends_at", null)))}.");

        IEnumerator Pedir(Sessao s, string rota, Dictionary<string, object> corpo, Func<Api.Resposta, string> feito)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/school/{rota}", "POST", corpo ?? new Dictionary<string, object>(), s.Token, x => r = x, Guid.NewGuid().ToString());
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? feito(r) : Erro(r);
        }

        static string Preco(Api.Resposta r) => Fazenda.Br(Moradia.Thaler(Json.Texto(r.dados, "purchase.price", "0")));

        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_funds" or "insufficient_thaler" => "THALER insuficiente para a escola.",
            "in_school" => "O avatar já está na escola, trocando de profissão.",
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void LerCatalogo(object d)
        {
            PrecoAula = Moradia.Thaler(Json.Texto(d, "class.price", "0"));
            GanhoAula = (int)Json.Numero(d, "class.education");
            EnergiaAula = -(int)Json.Numero(d, "class.energy");
            PrecoTroca = Moradia.Thaler(Json.Texto(d, "change.price", "0"));
            DiasTroca = (int)Json.Numero(d, "change.days");
            Marcos.Clear();
            foreach (var x in Json.Lista(d, "grades")) Marcos.Add(Convert.ToInt32(x));
            TemCatalogo = true;
        }

        void LerProfissoes(object d)
        {
            foreach (var x in Json.Lista(d, "professions"))
                profissoes.Add(new Profissao
                {
                    codigo = Json.Texto(x, "code"),
                    rotulo = Json.Texto(x, "label"),
                    raridade = Json.Texto(x, "rarity"),
                    porDia = (decimal)Json.Numero(x, "thaler_per_day"),
                });
        }

        void LerAvatar(object a)
        {
            if (a == null) return;
            Educacao = (int)Json.Numero(a, "attributes.education");
            Energia = (int)Json.Numero(a, "attributes.energy");
            Raridade = Json.Texto(a, "rarity");
            Emprego = Json.Texto(a, "job.code");
            EmpregoRotulo = Json.Texto(a, "job.label");
            Internado = Json.Em(a, "status.inHospital") is true;
            Grau = (int)Json.Numero(a, "school.grade");
            var prox = (int)Json.Numero(a, "school.next_grade_at");
            ProximoGrau = prox > 0 ? prox : (int?)null;
            AulaFeita = Json.Em(a, "school.class_today") is true;
            TrocaRotulo = Json.Texto(a, "school.changing_to.label", null);
            TrocaAte = Moradia.Data(Json.Texto(a, "school.changing_to.ends_at", null));
        }
    }
}
