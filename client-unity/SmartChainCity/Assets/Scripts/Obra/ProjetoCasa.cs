// O projeto paramétrico da casa, `scc.projeto/v1` (ADR-0018): o mesmo JSON que o world valida, mede e cobra
// (services/world/src/domain/projects.ts). Aqui só se lê, se edita e se escreve; quem decide preço e regras é o world.
//
// Geometria (a mesma do servidor, nas coordenadas da web, as do lotes.bin): `x`/`z` é o centro da planta; a largura
// corre no eixo u = (cos r, sin r) e a profundidade no v = (−sin r, cos r), com r = `rotacao` em graus. A `frente` é a
// face em v = −profundidade/2 e os `fundos` a de v = +profundidade/2, com os vãos contados de u negativo para u
// positivo; a `esquerda` é a face em u = −largura/2 e a `direita` a de u = +largura/2, com os vãos de v negativo para
// v positivo.
using System.Collections.Generic;
using SmartChainCity.Servicos;

namespace SmartChainCity.Obra
{
    public sealed class ProjetoCasa
    {
        public const string Formato = "scc.projeto/v1";
        public static readonly string[] Lados = { "frente", "fundos", "esquerda", "direita" };

        public sealed class Celula
        {
            public int andar, vao;
            public string peca, material, extra, materialExtra;

            public Celula Copia() => (Celula)MemberwiseClone();
            public bool Vazia => peca == null && extra == null;
        }

        public string kit = "2026.12.1";
        public int vaosLargura = 3, vaosProfundidade = 3, andares = 1;
        public double x, z, rotacao;
        public string parede = "reboco_creme", moldura = "esquadria_branca", telha = "telha_ceramica";
        public string terreo = "residencial", cobertura = "duas_aguas";
        public readonly Dictionary<string, List<Celula>> fachadas = new Dictionary<string, List<Celula>>
        {
            ["frente"] = new List<Celula>(), ["fundos"] = new List<Celula>(), ["esquerda"] = new List<Celula>(), ["direita"] = new List<Celula>(),
        };

        /// <summary>Quantos vãos tem o lado (frente e fundos: a largura; esquerda e direita: a profundidade).</summary>
        public int VaosDo(string lado) => lado == "frente" || lado == "fundos" ? vaosLargura : vaosProfundidade;

        public Celula Em(string lado, int andar, int vao)
        {
            foreach (var c in fachadas[lado])
                if (c.andar == andar && c.vao == vao) return c;
            return null;
        }

        /// <summary>Troca a célula (null ou vazia: volta à parede padrão do estilo).</summary>
        public void Por(string lado, Celula c)
        {
            fachadas[lado].RemoveAll(x => x.andar == c.andar && x.vao == c.vao);
            if (!c.Vazia) fachadas[lado].Add(c);
        }

        /// <summary>Tira as células que ficaram fora do prédio (depois de encolher a planta ou os andares).</summary>
        public void Aparar()
        {
            foreach (var lado in Lados) fachadas[lado].RemoveAll(c => c.andar >= andares || c.vao >= VaosDo(lado));
        }

        public ProjetoCasa Copia() => Ler(Escrever());

        // ------------------------------------------------------------ JSON

        public static ProjetoCasa Ler(object j)
        {
            if (j == null) return null;
            var p = new ProjetoCasa
            {
                kit = Json.Texto(j, "kit", "2026.12.1"),
                vaosLargura = (int)Json.Numero(j, "planta.vaos_largura", 3),
                vaosProfundidade = (int)Json.Numero(j, "planta.vaos_profundidade", 3),
                x = Json.Numero(j, "planta.x"),
                z = Json.Numero(j, "planta.z"),
                rotacao = Json.Numero(j, "planta.rotacao"),
                andares = (int)Json.Numero(j, "andares", 1),
                parede = Json.Texto(j, "estilo.parede", "reboco_creme"),
                moldura = Json.Texto(j, "estilo.moldura", "esquadria_branca"),
                telha = Json.Texto(j, "estilo.cobertura", "telha_ceramica"),
                terreo = Json.Texto(j, "terreo.tipo", "residencial"),
                cobertura = Json.Texto(j, "cobertura.tipo", "duas_aguas"),
            };
            foreach (var lado in Lados)
                foreach (var c in Json.Lista(j, "fachadas." + lado))
                    p.fachadas[lado].Add(new Celula
                    {
                        andar = (int)Json.Numero(c, "andar"),
                        vao = (int)Json.Numero(c, "vao"),
                        peca = Json.Em(c, "peca") as string,
                        material = Json.Em(c, "material") as string,
                        extra = Json.Em(c, "extra") as string,
                        materialExtra = Json.Em(c, "material_extra") as string,
                    });
            return p;
        }

        /// <summary>O projeto como o world espera (sem campos nulos onde o esquema não aceita).</summary>
        public Dictionary<string, object> Escrever()
        {
            var lados = new Dictionary<string, object>();
            foreach (var lado in Lados)
            {
                var lista = new List<object>();
                foreach (var c in fachadas[lado])
                {
                    var d = new Dictionary<string, object> { ["andar"] = c.andar, ["vao"] = c.vao };
                    if (c.peca != null) d["peca"] = c.peca;
                    if (c.peca != null && c.material != null) d["material"] = c.material;
                    if (c.extra != null) d["extra"] = c.extra;
                    if (c.extra != null && c.materialExtra != null) d["material_extra"] = c.materialExtra;
                    lista.Add(d);
                }
                lados[lado] = lista;
            }
            return new Dictionary<string, object>
            {
                ["formato"] = Formato,
                ["kit"] = kit,
                ["planta"] = new Dictionary<string, object>
                {
                    ["vaos_largura"] = vaosLargura, ["vaos_profundidade"] = vaosProfundidade,
                    ["x"] = System.Math.Round(x, 2), ["z"] = System.Math.Round(z, 2), ["rotacao"] = System.Math.Round(rotacao, 2),
                },
                ["andares"] = andares,
                ["estilo"] = new Dictionary<string, object> { ["parede"] = parede, ["moldura"] = moldura, ["cobertura"] = telha },
                ["terreo"] = new Dictionary<string, object> { ["tipo"] = terreo },
                ["cobertura"] = new Dictionary<string, object> { ["tipo"] = cobertura },
                ["fachadas"] = lados,
            };
        }
    }
}
