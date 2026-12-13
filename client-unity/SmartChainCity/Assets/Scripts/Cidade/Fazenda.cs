// A fazenda no Celular (app Fazenda), pelas rotas do game-core (E3.4):
// - GET /v1/farm: o catálogo (preço do slot, sementes, aragem contratada, culturas por nível, máquinas, estruturas e
//   animais) e, com a fazenda comprada, os 4 canteiros, a estação, o nível e o rebanho;
// - GET /v1/avatars: a despensa do avatar (o milho e o trigo que os animais comem, os ovos da chocadeira);
// - lavoura: POST /v1/farm (o slot), /machines, /plots/:i/plow, /plots/:i/plant, /plots/:i/harvest e /level;
// - criação: POST /v1/farm/structures, /animals, /animals/:id/feed, /collect, /animals/:id/slaughter, /coop/clean, /hatch e /breed.
// Toda cobrança tem a chave da operação no servidor: tentar de novo não cobra outra vez. A regra é do servidor; aqui só
// se mostra e se pede.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Fazenda
    {
        public sealed class Cultura { public string codigo, tipo; public int nivel; public double dias; }
        public sealed class Item { public string codigo, rotulo; public decimal preco; public string especie; public string[] precisa = new string[0]; }

        public sealed class Canteiro
        {
            public int indice; // 1 a 4, o da rota
            public bool arado, pronto;
            public string cultura, dano;
            public DateTime? prontoEm;
            public int unidades;
        }

        public sealed class Animal
        {
            public string id, raca, rotulo;
            public bool adulto, comeuHoje, ouro;
            public int refeicoes, nivel, guardado;
            public DateTime? morreEm, cruzaEm;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        // O catálogo.
        public decimal PrecoSlot { get; private set; } = 10000m;
        public decimal PrecoSemente { get; private set; } = 5m;
        public decimal PrecoAragem { get; private set; } = 10m;
        public decimal PrecoLimpeza { get; private set; } = 30m;
        public int ColheitasPorNivel { get; private set; } = 3;
        public readonly List<string> Agricultores = new List<string>();
        public readonly List<Cultura> Culturas = new List<Cultura>();
        public readonly List<Item> Maquinas = new List<Item>();
        public readonly List<Item> Estruturas = new List<Item>();
        public readonly List<Item> Racas = new List<Item>();
        public readonly List<string> Racao = new List<string> { "milho", "trigo" };

        // A fazenda (null sem slot).
        public bool Tem { get; private set; }
        public int Nivel { get; private set; }
        public int ColheitasNoNivel { get; private set; }
        public bool PodeSubir { get; private set; }
        public decimal? PrecoSubir { get; private set; }
        public string Estacao { get; private set; }
        public double FatorEstacao { get; private set; } = 1;
        public DateTime? EstacaoAte { get; private set; }
        public readonly List<string> MinhasMaquinas = new List<string>();
        public readonly List<Cultura> Plantaveis = new List<Cultura>();
        public readonly List<Canteiro> Canteiros = new List<Canteiro>();

        // O rebanho.
        public readonly List<string> MinhasEstruturas = new List<string>();
        public bool GalinheiroLimpo { get; private set; }
        public DateTime? LimpoAte { get; private set; }
        public readonly List<Animal> Animais = new List<Animal>();
        public readonly List<string> Diario = new List<string>();

        // O avatar.
        public readonly Dictionary<string, int> Despensa = new Dictionary<string, int>();

        public int Guardado => Animais.Sum(a => a.guardado);
        public int NaDespensa(string codigo) => Despensa.TryGetValue(codigo, out var n) ? n : 0;
        public Item Maquina(string codigo) => Maquinas.Find(m => m.codigo == codigo);

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta f = null, av = null;
            yield return Api.Chamar(Api.Game, "/v1/farm", "GET", null, s.Token, x => f = x);
            if (s.TemAvatar) yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, s.Token, x => av = x);
            Ocupado = false;
            Lido = true;
            if (f != null && f.Ok) Ler(f.dados);
            if (av != null && av.Ok)
            {
                Despensa.Clear();
                var a0 = Json.Em(av.dados, "avatars.0");
                if (a0 != null) foreach (var p in Json.Lista(a0, "pantry")) Despensa[Json.Texto(p, "food")] = (int)Json.Numero(p, "units");
            }
            if (f != null && !f.Ok) Mensagem = Erro(f);
        }

        // ------------------------------------------------------------ a lavoura

        public IEnumerator ComprarSlot(Sessao s) => Pedir(s, "/v1/farm", null, _ => "Fazenda comprada: 4 canteiros prontos para arar.");
        public IEnumerator ComprarMaquina(Sessao s, Item m) => Pedir(s, "/v1/farm/machines", Corpo("machine", m.codigo), _ => $"{m.rotulo} na fazenda.");
        public IEnumerator SubirNivel(Sessao s) => Pedir(s, "/v1/farm/level", null, _ => $"A fazenda subiu para o nível {Nivel + 1}.");

        /// <summary>Ara o canteiro: com o próprio avatar (agricultor, −1 de energia) ou contratado (cobra a aragem).</summary>
        public IEnumerator Arar(Sessao s, Canteiro c, bool proprio) =>
            Pedir(s, $"/v1/farm/plots/{c.indice}/plow", proprio ? Corpo("avatar_id", s.AvatarId) : new Dictionary<string, object>(),
                _ => proprio ? $"Canteiro {c.indice} arado (−1 de energia)." : $"Canteiro {c.indice} arado: −{Br(PrecoAragem)} THALER.");

        public IEnumerator Plantar(Sessao s, Canteiro c, Cultura k) =>
            Pedir(s, $"/v1/farm/plots/{c.indice}/plant", Corpo("crop", k.codigo), _ => $"{NomeCultura(k.codigo)} plantado no canteiro {c.indice}: −{Br(PrecoSemente)} THALER.");

        public IEnumerator Colher(Sessao s, Canteiro c) =>
            Pedir(s, $"/v1/farm/plots/{c.indice}/harvest", Corpo("avatar_id", s.AvatarId), d =>
            {
                var n = (int)Json.Numero(d, "harvest.units");
                var dano = Json.Texto(d, "harvest.damage", null);
                return $"Colheita: {n} × {NomeCultura(Json.Texto(d, "harvest.crop", c.cultura))} na despensa.{(dano != null ? " " + NomeDano(dano) : "")}";
            });

        // ------------------------------------------------------------ a criação

        public IEnumerator ComprarEstrutura(Sessao s, Item e) => Pedir(s, "/v1/farm/structures", Corpo("structure", e.codigo), _ => $"{e.rotulo} pronto.");
        public IEnumerator ComprarAnimal(Sessao s, Item r) => Pedir(s, "/v1/farm/animals", Corpo("breed", r.codigo), _ => $"{r.rotulo} na fazenda.");
        public IEnumerator LimparGalinheiro(Sessao s) => Pedir(s, "/v1/farm/coop/clean", null, _ => "Galinheiro limpo por 5 dias.");

        public IEnumerator Alimentar(Sessao s, Animal a, string comida)
        {
            var corpo = Corpo("avatar_id", s.AvatarId);
            corpo["food"] = comida;
            return Pedir(s, $"/v1/farm/animals/{a.id}/feed", corpo, _ => $"{a.rotulo} comeu 1 {NomeCultura(comida).ToLowerInvariant()}.");
        }

        public IEnumerator Coletar(Sessao s) =>
            Pedir(s, "/v1/farm/collect", Corpo("avatar_id", s.AvatarId), d =>
            {
                var ovos = (int)Json.Numero(d, "collected.ovos");
                var leite = (int)Json.Numero(d, "collected.leite");
                return ovos + leite == 0 ? "Nada guardado para coletar." : $"Na despensa: {ovos} ovo(s) e {leite} leite(s).";
            });

        public IEnumerator Abater(Sessao s, Animal a) =>
            Pedir(s, $"/v1/farm/animals/{a.id}/slaughter", Corpo("avatar_id", s.AvatarId), d =>
            {
                var carne = (int)Json.Numero(d, "meat");
                return carne > 0 ? $"{a.rotulo}: {carne} carne(s) crua(s) na despensa." : $"{a.rotulo} era filhote: não deu carne.";
            });

        public IEnumerator Chocar(Sessao s) =>
            Pedir(s, "/v1/farm/hatch", Corpo("avatar_id", s.AvatarId), d => Json.Em(d, "golden") is true ? "Nasceu uma galinha dos ovos de ouro!" : "Nasceu um pinto.");

        public IEnumerator Reproduzir(Sessao s, Casal c, string comida)
        {
            var corpo = Corpo("avatar_id", s.AvatarId);
            corpo["ids"] = new List<object> { c.a.id, c.b.id };
            corpo["food"] = comida;
            return Pedir(s, "/v1/farm/breed", corpo, d => $"Nasceu: {Racas.Find(r => r.codigo == Json.Texto(d, "baby"))?.rotulo ?? "um filhote"}. O casal descansa 3 dias.");
        }

        /// <summary>Um casal que pode reproduzir: aves com um galo e uma galinha; porcos e gado, dois da mesma espécie.</summary>
        public sealed class Casal { public string especie, rotulo; public Animal a, b; public DateTime? esperaAte; }

        public string Especie(Animal a) => Racas.Find(r => r.codigo == a.raca)?.especie ?? a.raca;

        /// <summary>
        /// O melhor casal de cada espécie, entre os adultos: primeiro os que já podem (sem espera de 3 dias), senão o que
        /// fica livre antes. A regra é do servidor; aqui só se escolhe o par para mostrar.
        /// </summary>
        public List<Casal> Casais(DateTime agora)
        {
            var lista = new List<Casal>();
            DateTime Livre(Animal x) => x.cruzaEm is DateTime d && d > agora ? d : DateTime.MinValue;
            foreach (var g in Animais.Where(x => x.adulto).GroupBy(Especie))
            {
                var ord = g.OrderBy(Livre).ToList();
                Animal a, b;
                if (g.Key == "ave")
                {
                    a = ord.FirstOrDefault(x => x.raca == "galinha");
                    b = ord.FirstOrDefault(x => x.raca == "galo");
                }
                else
                {
                    a = ord.ElementAtOrDefault(0);
                    b = ord.ElementAtOrDefault(1);
                }
                if (a == null || b == null) continue;
                var espera = Livre(a) > Livre(b) ? Livre(a) : Livre(b);
                lista.Add(new Casal { especie = g.Key, a = a, b = b, rotulo = $"{a.rotulo} + {b.rotulo}", esperaAte = espera > agora ? espera : (DateTime?)null });
            }
            return lista;
        }

        // ------------------------------------------------------------

        static Dictionary<string, object> Corpo(string k, object v) => new Dictionary<string, object> { [k] = v };

        IEnumerator Pedir(Sessao s, string caminho, Dictionary<string, object> corpo, Func<object, string> ok)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, caminho, "POST", corpo ?? new Dictionary<string, object>(), s.Token, x => r = x);
            Ocupado = false;
            s.Recarregar();
            // A mensagem do sucesso usa o estado de antes (o nível que subiu, por exemplo).
            var msg = r.Ok ? ok(r.dados) : Erro(r);
            yield return Atualizar(s);
            Mensagem = msg;
        }

        /// <summary>As mensagens do servidor já são do jogo; só os códigos de infraestrutura ganham texto próprio.</summary>
        static string Erro(Api.Resposta r) => r.erroCodigo switch
        {
            "insufficient_thaler" or "insufficient_funds" => "Saldo de THALER insuficiente.",
            "farms_disabled" or "ledger_unavailable" => "A fazenda está fechada agora.",
            "no_farm" => null,
            _ => r.erro ?? "Não foi possível falar com o servidor.",
        };

        void Ler(object d)
        {
            PrecoSlot = Moradia.Thaler(Json.Texto(d, "price", "1000000"));
            PrecoSemente = Moradia.Thaler(Json.Texto(d, "seed_price", "500"));
            PrecoAragem = Moradia.Thaler(Json.Texto(d, "hired_plow_price", "1000"));
            PrecoLimpeza = Moradia.Thaler(Json.Texto(d, "coop_clean_price", "3000"));
            ColheitasPorNivel = (int)Json.Numero(d, "harvests_to_level", 3);
            Agricultores.Clear();
            foreach (var j in Json.Lista(d, "farmer_jobs")) Agricultores.Add(Convert.ToString(j));
            Culturas.Clear();
            foreach (var c in Json.Lista(d, "crops"))
                Culturas.Add(new Cultura { codigo = Json.Texto(c, "code"), tipo = Json.Texto(c, "kind", ""), nivel = (int)Json.Numero(c, "level", 1) });
            Maquinas.Clear();
            foreach (var m in Json.Lista(d, "machines")) Maquinas.Add(new Item { codigo = Json.Texto(m, "code"), rotulo = Json.Texto(m, "label"), preco = Moradia.Thaler(Json.Texto(m, "price", "0")) });
            Estruturas.Clear();
            foreach (var m in Json.Lista(d, "structures")) Estruturas.Add(new Item { codigo = Json.Texto(m, "code"), rotulo = Json.Texto(m, "label"), preco = Moradia.Thaler(Json.Texto(m, "price", "0")) });
            Racas.Clear();
            foreach (var m in Json.Lista(d, "breeds"))
                Racas.Add(new Item { codigo = Json.Texto(m, "code"), rotulo = Json.Texto(m, "label"), preco = Moradia.Thaler(Json.Texto(m, "price", "0")), especie = Json.Texto(m, "species", null), precisa = Json.Lista(m, "needs").Select(Convert.ToString).ToArray() });
            var racao = Json.Lista(d, "feed_foods").Select(Convert.ToString).ToList();
            if (racao.Count > 0) { Racao.Clear(); Racao.AddRange(racao); }

            var f = Json.Em(d, "farm");
            Tem = f != null;
            MinhasMaquinas.Clear();
            Plantaveis.Clear();
            Canteiros.Clear();
            if (Tem)
            {
                Nivel = (int)Json.Numero(f, "level", 1);
                ColheitasNoNivel = (int)Json.Numero(f, "harvests_at_level");
                PodeSubir = Json.Em(f, "can_level_up") is true;
                var subir = Json.Texto(f, "level_up_cents", null);
                PrecoSubir = subir != null ? Moradia.Thaler(subir) : (decimal?)null;
                Estacao = Json.Texto(f, "season.label", "");
                FatorEstacao = Json.Numero(f, "season.factor", 1);
                EstacaoAte = Moradia.Data(Json.Texto(f, "season.ends_at", null));
                foreach (var m in Json.Lista(f, "machines")) MinhasMaquinas.Add(Convert.ToString(m));
                foreach (var c in Json.Lista(f, "crops"))
                    Plantaveis.Add(new Cultura { codigo = Json.Texto(c, "code"), tipo = Json.Texto(c, "kind", ""), dias = Json.Numero(c, "days", 1) });
                foreach (var p in Json.Lista(f, "plots"))
                    Canteiros.Add(new Canteiro
                    {
                        indice = (int)Json.Numero(p, "index") + 1,
                        arado = Json.Em(p, "plowed") is true,
                        cultura = Json.Texto(p, "crop", null),
                        prontoEm = Moradia.Data(Json.Texto(p, "ready_at", null)),
                        pronto = Json.Em(p, "ready") is true,
                        unidades = (int)Json.Numero(p, "units_now"),
                        dano = Json.Texto(p, "damage", null),
                    });
            }

            var l = Json.Em(d, "livestock");
            MinhasEstruturas.Clear();
            Animais.Clear();
            Diario.Clear();
            if (l != null)
            {
                foreach (var x in Json.Lista(l, "structures")) MinhasEstruturas.Add(Convert.ToString(x));
                GalinheiroLimpo = Json.Em(l, "coop_clean") is true;
                LimpoAte = Moradia.Data(Json.Texto(l, "coop_clean_until", null));
                foreach (var a in Json.Lista(l, "animals"))
                    Animais.Add(new Animal
                    {
                        id = Json.Texto(a, "id"),
                        raca = Json.Texto(a, "breed"),
                        rotulo = Json.Texto(a, "label"),
                        adulto = Json.Em(a, "adult") is true,
                        refeicoes = (int)Json.Numero(a, "feeds"),
                        nivel = (int)Json.Numero(a, "level", 1),
                        comeuHoje = Json.Em(a, "fed_today") is true,
                        ouro = Json.Em(a, "golden") is true,
                        guardado = (int)Json.Numero(a, "stock"),
                        morreEm = Moradia.Data(Json.Texto(a, "dies_at", null)),
                        cruzaEm = Moradia.Data(Json.Texto(a, "can_breed_at", null)),
                    });
                foreach (var x in Json.Lista(l, "log").Take(5)) Diario.Add(Json.Texto(x, "text"));
            }
        }

        public static string NomeCultura(string c) => c switch
        {
            "uva" => "Uva", "morango" => "Morango", "tomate" => "Tomate", "cenoura" => "Cenoura", "laranja" => "Laranja",
            "beterraba" => "Beterraba", "milho" => "Milho", "maca" => "Maçã", "trigo" => "Trigo", "batata" => "Batata",
            null => "", _ => char.ToUpperInvariant(c[0]) + c.Substring(1),
        };

        public static string NomeDano(string d) => d switch
        {
            "apodreceu" => "A colheita apodreceu.",
            "passaros" => "Os pássaros levaram metade.",
            "corvos" => "Os corvos levaram metade.",
            "coelhos" => "Os coelhos comeram uma parte.",
            _ => "",
        };

        public static string Br(decimal v) => v.ToString("N2", Formato.Br);
    }
}
