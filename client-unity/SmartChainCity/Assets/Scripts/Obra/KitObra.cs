// O SCC Kit do editor de casas (ADR-0018) do lado do cliente: o catálogo vem do world (GET /v1/world/building-kit:
// peças, materiais, módulo e os projetos prontos); as malhas de cada peça são geradas aqui, por código
// (MontadorProjeto). Nada de modelo de terceiros: as peças e as cores são próprias.
//
// PREMISSAS: as cores de cada material (sem textura no MVP) e o vidro (aceso à noite em parte das janelas).
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Obra
{
    public static class KitObra
    {
        public sealed class Peca
        {
            public string id, rotulo, encaixe, material;
            public int andarMinimo;
            public List<string> zonas = new List<string>();
            public long custoCentavos;
        }

        public sealed class MaterialKit
        {
            public string id, rotulo, encaixe;
        }

        // O módulo (o mesmo do kit 2026.12.1, se o world não responder).
        public static float Vao = 3f, Terreo = 3.5f, TerreoComercial = 4.5f, Andar = 3f;

        public static readonly List<Peca> Pecas = new List<Peca>();
        public static readonly List<MaterialKit> Materiais = new List<MaterialKit>();
        public static readonly Dictionary<string, object> Prontos = new Dictionary<string, object>();
        /// <summary>Fase 2: o projeto pronto do lote sem casa em cada zona de prédio (misto: loja; comercial: prédio).</summary>
        public static readonly Dictionary<string, string> ProntosZona = new Dictionary<string, string>();
        /// <summary>Outorga onerosa por m² acima do coeficiente (SCITY), para o texto; quem cobra é o world.</summary>
        public static double OutorgaScityM2 = 2.5;
        public static string Versao;
        /// <summary>A taxa de cada obra de projeto (centavos de THALER), além da diferença de preço.</summary>
        public static long TaxaReformaCentavos = 100_00;
        public static bool Lido => Versao != null;

        public static Peca PecaDe(string id)
        {
            foreach (var p in Pecas)
                if (p.id == id) return p;
            return null;
        }

        public static MaterialKit MaterialDe(string id)
        {
            foreach (var m in Materiais)
                if (m.id == id) return m;
            return null;
        }

        /// <summary>As peças de um encaixe que a zona aceita (e o andar, para as de fachada).</summary>
        public static List<Peca> Opcoes(string encaixe, string zona, int andar = 0)
        {
            var l = new List<Peca>();
            foreach (var p in Pecas)
            {
                var ok = encaixe == "fachada" ? p.encaixe == "fachada" || (p.encaixe == "terreo" && andar == 0) : p.encaixe == encaixe;
                if (ok && p.zonas.Contains(zona) && p.andarMinimo <= andar) l.Add(p);
            }
            return l;
        }

        public static List<MaterialKit> MateriaisDo(string encaixe)
        {
            var l = new List<MaterialKit>();
            foreach (var m in Materiais)
                if (m.encaixe == encaixe) l.Add(m);
            return l;
        }

        public static IEnumerator Ler(System.Action<string> erro = null)
        {
            if (Lido) yield break;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, "/v1/world/building-kit", "GET", null, null, x => r = x);
            if (r == null || !r.Ok)
            {
                erro?.Invoke(r?.erro ?? "O world não respondeu.");
                yield break;
            }
            var k = Json.Em(r.dados, "kit");
            Vao = (float)Json.Numero(k, "bay_m", 3);
            Terreo = (float)Json.Numero(k, "ground_floor_m.residencial", 3.5);
            TerreoComercial = (float)Json.Numero(k, "ground_floor_m.comercial", 4.5);
            Andar = (float)Json.Numero(k, "floor_m", 3);
            Pecas.Clear();
            foreach (var p in Json.Lista(k, "pieces"))
            {
                var peca = new Peca
                {
                    id = Json.Texto(p, "id"),
                    rotulo = Json.Texto(p, "label"),
                    encaixe = Json.Texto(p, "slot"),
                    material = Json.Em(p, "material") as string,
                    andarMinimo = (int)Json.Numero(p, "min_floor"),
                    custoCentavos = (long)Json.Numero(p, "cost_cents"),
                };
                foreach (var z in Json.Lista(p, "zones")) peca.zonas.Add(z as string);
                Pecas.Add(peca);
            }
            Materiais.Clear();
            foreach (var m in Json.Lista(k, "materials"))
                Materiais.Add(new MaterialKit { id = Json.Texto(m, "id"), rotulo = Json.Texto(m, "label"), encaixe = Json.Texto(m, "slot") });
            Prontos.Clear();
            if (Json.Em(r.dados, "presets") is Dictionary<string, object> pr)
                foreach (var kv in pr) Prontos[kv.Key] = kv.Value;
            TaxaReformaCentavos = (long)Json.Numero(r.dados, "reform_fee_cents", 100_00);
            ProntosZona.Clear();
            if (Json.Em(r.dados, "zone_presets") is Dictionary<string, object> pz)
                foreach (var kv in pz) ProntosZona[kv.Key] = kv.Value as string;
            OutorgaScityM2 = Json.Numero(r.dados, "outorga_scity_per_m2", 2.5);
            Versao = Json.Texto(k, "version");
        }

        // ------------------------------------------------------------ materiais

        static readonly Dictionary<string, Color> Cores = new Dictionary<string, Color>
        {
            ["reboco_creme"] = new Color(0.9f, 0.84f, 0.71f),
            ["reboco_branco"] = new Color(0.93f, 0.93f, 0.91f),
            ["tijolo_aparente"] = new Color(0.6f, 0.31f, 0.23f),
            ["concreto"] = new Color(0.64f, 0.64f, 0.62f),
            ["esquadria_branca"] = new Color(0.95f, 0.95f, 0.95f),
            ["esquadria_preta"] = new Color(0.1f, 0.1f, 0.11f),
            ["madeira_clara"] = new Color(0.7f, 0.52f, 0.33f),
            ["telha_ceramica"] = new Color(0.62f, 0.28f, 0.19f),
            ["telha_cinza"] = new Color(0.33f, 0.34f, 0.37f),
            ["lona_verde"] = new Color(0.14f, 0.43f, 0.29f),
            ["lona_listrada"] = new Color(0.74f, 0.2f, 0.2f),
            ["floreira"] = new Color(0.22f, 0.42f, 0.17f),
            ["vidro"] = new Color(0.28f, 0.36f, 0.44f),
            ["vidro_aceso"] = new Color(0.28f, 0.36f, 0.44f),
            ["destaque"] = new Color(0.1f, 0.85f, 1f, 0.35f),
        };

        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        /// <summary>O material URP/Lit do id (uma cópia por id, compartilhada por todas as casas).</summary>
        /// <summary>A textura CC0 de cada material (fase 4; Resources/Obra/Texturas, fontes no LICENCAS.md): o
        /// arquivo, quantos metros a imagem cobre e se a cor tinge a textura. A mesma tabela do src/projeto/kit.js do
        /// SCC Builder. Sem textura (esquadrias, vidro, lona), fica a cor lisa.</summary>
        static readonly Dictionary<string, (string arquivo, float metros, bool tingir)> Texturas = new Dictionary<string, (string, float, bool)>
        {
            ["reboco_creme"] = ("reboco", 2f, true),
            ["reboco_branco"] = ("reboco", 2f, true),
            ["tijolo_aparente"] = ("tijolo", 1.4f, false),
            ["concreto"] = ("concreto", 3f, true),
            ["madeira_clara"] = ("madeira", 1.5f, false),
            ["telha_ceramica"] = ("telha_ceramica", 2.5f, false),
            ["telha_cinza"] = ("telha_cinza", 1.5f, false),
        };

        public static Material MaterialUnity(string id)
        {
            if (cache.TryGetValue(id, out var m) && m) return m;
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(lit) { name = "obra_" + id };
            var cor = Cores.TryGetValue(id, out var c) ? c : new Color(0.8f, 0.8f, 0.8f);
            if (Texturas.TryGetValue(id, out var tx))
            {
                var t = Resources.Load<Texture2D>("Obra/Texturas/" + tx.arquivo);
                if (t)
                {
                    t.wrapMode = TextureWrapMode.Repeat;
                    m.SetTexture("_BaseMap", t);
                    m.mainTexture = t;
                    var escala = new Vector2(1f / tx.metros, 1f / tx.metros);
                    m.SetTextureScale("_BaseMap", escala);
                    m.mainTextureScale = escala;
                    if (!tx.tingir) cor = Color.white;
                }
            }
            m.SetColor("_BaseColor", cor);
            m.color = cor;
            var vidro = id.StartsWith("vidro");
            m.SetFloat("_Smoothness", vidro ? 0.92f : id.StartsWith("esquadria") ? 0.5f : 0.15f);
            if (vidro) m.SetFloat("_Metallic", 0.2f);
            // Parte das janelas acende à noite, com o CicloDia (as outras ficam com o vidro apagado).
            if (id == "vidro_aceso") Cidade.JanelasNoite.Registrar(m, new Color(1f, 0.78f, 0.5f) * 1.6f);
            if (id == "destaque")
            {
                // Transparente, para marcar a célula sob o cursor no modo obra.
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            cache[id] = m;
            return m;
        }
    }
}
