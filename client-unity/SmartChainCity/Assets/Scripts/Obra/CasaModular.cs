// Monta a casa modular (`scc.casa/v1`) que o jogador comprou no SCC Builder: as mesmas peças, no mesmo lugar e com as
// mesmas cores do editor. A geometria das peças vem de Resources/CasaModular/pecas.bytes, gerado por
// tools/scc-builder/bin/casa-kit.js (desenhos próprios: nada de pacote comprado). As regras de montagem são as do
// montarCasa (tools/scc-builder/src/casa/pecas3d.js): as pontas do telhado que ganham beiral, o montante nas quinas e a
// cerca da divisa com rumo e comprimento próprios.
//
// Sistema local: o da web com o x trocado de sinal (CidadePittsburg.ParaUnity). O chão do lote fica em y = 0 e o piso do
// térreo em 0,2 m. A raiz vai para a `planta` da casa, girada −rotacao em y.
//
// As plantas (material "folhagem") são recortes de folhas numa malha só, com a normal, a cor e o vento de cada vértice
// (FolhagemVento.shader, pelo material Resources/CasaModular/Folhagem). A folha não segura ninguém: o corpo de cada planta
// é uma caixa no tronco ou na cerca.
//
// Uma malha por material, com colisor. As folhas das portas são objetos à parte, para abrir por dentro
// (Cidade/InteriorModular.cs).
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Cidade;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Obra
{
    public static class CasaModular
    {
        public const float Laje = 0.2f, Andar = 3f, Grade = 3f;
        const float M = Grade / 2;

        /// <summary>Uma peça da casa: o tipo, o lugar (web, a partir do meio da casa), o andar e o giro em graus.</summary>
        public sealed class Peca
        {
            public string id;
            public float x, z, graus, escala = 1;
            public int andar, quartos;

            /// <summary>Um ponto do lado da peça para o plano da casa (a mesma conta do rotation.y do Three.js).</summary>
            public Vector2 Ponto(float px, float pz) => new Vector2(x, z) + Rumo(px * escala, pz);
            /// <summary>Uma direção do lado da peça para o plano da casa.</summary>
            public Vector2 Rumo(float px, float pz)
            {
                float s = Seno, c = Cosseno;
                return new Vector2(px * c + pz * s, pz * c - px * s);
            }
            // O giro da grade é exato: sem as sobras do seno de 90°, as peças vizinhas se encontram.
            float Seno => quartos >= 0 ? new[] { 0f, 1f, 0f, -1f }[quartos] : Mathf.Sin(graus * Mathf.Deg2Rad);
            float Cosseno => quartos >= 0 ? new[] { 1f, 0f, -1f, 0f }[quartos] : Mathf.Cos(graus * Mathf.Deg2Rad);
        }

        /// <summary>A casa como o world a guarda (GET .../lots/:id/house).</summary>
        public sealed class Casa
        {
            public string nome;
            public readonly Dictionary<string, string> cores = new Dictionary<string, string>();
            public readonly List<Peca> pecas = new List<Peca>();
            public Vector2 planta;
            public float rotacao;
        }

        /// <summary>A folha de uma porta: o eixo em que ela gira.</summary>
        public sealed class Folha
        {
            public Peca peca;
            public Transform pivo;
        }

        public sealed class Montada
        {
            public Casa casa;
            public GameObject go;
            public readonly List<Folha> folhas = new List<Folha>();
            public int triangulos;
        }

        public static bool PortaDaRua(string id) => id == "parede_porta" || id == "parede_porta_vidro";
        public static float AlturaDo(int andar) => Laje + andar * Andar;

        public static Casa Ler(object d)
        {
            if (!(Json.Em(d, "planta") is object p)) return null;
            var c = new Casa
            {
                nome = Json.Texto(d, "nome", ""),
                planta = new Vector2((float)Json.Numero(p, "x"), (float)Json.Numero(p, "z")),
                rotacao = (float)Json.Numero(p, "rotacao"),
            };
            if (Json.Em(d, "cores") is Dictionary<string, object> cores)
                foreach (var kv in cores) c.cores[kv.Key] = kv.Value as string;
            foreach (var o in Json.Lista(d, "pecas"))
            {
                var naDivisa = Json.Em(o, "r") != null;
                var g = (int)Json.Numero(o, "g");
                c.pecas.Add(new Peca
                {
                    id = Json.Texto(o, "p"),
                    x = (float)Json.Numero(o, "x"),
                    z = (float)Json.Numero(o, "z"),
                    andar = (int)Json.Numero(o, "a"),
                    quartos = naDivisa ? -1 : ((g % 4) + 4) % 4,
                    graus = naDivisa ? (float)Json.Numero(o, "r") : g * 90,
                    escala = naDivisa ? (float)Json.Numero(o, "l", Grade) / Grade : 1,
                });
            }
            return c;
        }

        // ------------------------------------------------------------ o kit

        struct Grupo
        {
            public string material;
            public int inicio, quantos;
            /// <summary>Onde começam os dados da folhagem do grupo.</summary>
            public int folhas;
        }

        const string Folhagem = "folhagem";
        const int BytesDaFolha = 9;

        static Dictionary<string, Grupo[]> desenhos;
        static readonly Dictionary<string, (Color cor, string textura, float metros)> tintas = new Dictionary<string, (Color, string, float)>();
        static Vector3[] pontos;
        static Vector2[] uvs;
        static Vector3[] folhaNormal, folhaVento;
        static Color32[] folhaCor;
        static readonly Dictionary<string, Vector3> corpos = new Dictionary<string, Vector3>();

        /// <summary>Lê o pecas.bytes uma vez. Falso: o arquivo não está no jogo.</summary>
        public static bool Pronto()
        {
            if (desenhos != null) return desenhos.Count > 0;
            desenhos = new Dictionary<string, Grupo[]>();
            var arquivo = Resources.Load<TextAsset>("CasaModular/pecas");
            if (!arquivo)
            {
                Debug.LogWarning("[Casa modular] sem Resources/CasaModular/pecas.bytes: rode node tools/scc-builder/bin/casa-kit.js.");
                return false;
            }
            var b = arquivo.bytes;
            var n = BitConverter.ToInt32(b, 4);
            var topo = Json.Ler(System.Text.Encoding.UTF8.GetString(b, 8, n));
            var total = (int)Json.Numero(topo, "vertices");
            pontos = new Vector3[total];
            uvs = new Vector2[total];
            int p = 8 + n, u = p + total * 6;
            float Curto(int em) => BitConverter.ToInt16(b, em);
            for (var i = 0; i < total; i++, p += 6, u += 4)
            {
                pontos[i] = new Vector3(Curto(p), Curto(p + 2), Curto(p + 4)) / 1000f;
                uvs[i] = new Vector2(Curto(u), Curto(u + 2)) / 100f;
            }
            // A folhagem: a normal (com sinal), a cor e o vento, um byte cada.
            var folhas = (b.Length - u) / BytesDaFolha;
            folhaNormal = new Vector3[folhas];
            folhaVento = new Vector3[folhas];
            folhaCor = new Color32[folhas];
            for (var i = 0; i < folhas; i++, u += BytesDaFolha)
            {
                folhaNormal[i] = new Vector3((sbyte)b[u], (sbyte)b[u + 1], (sbyte)b[u + 2]) / 127f;
                folhaCor[i] = new Color32(b[u + 3], b[u + 4], b[u + 5], 255);
                folhaVento[i] = new Vector3(b[u + 6], b[u + 7], b[u + 8]) / 255f;
            }
            if (Json.Em(topo, "corpos") is Dictionary<string, object> caixas)
                foreach (var kv in caixas)
                {
                    var t = (List<object>)kv.Value;
                    corpos[kv.Key] = new Vector3(Convert.ToSingle(t[0]), Convert.ToSingle(t[1]), Convert.ToSingle(t[2]));
                }
            foreach (var kv in (Dictionary<string, object>)Json.Em(topo, "materiais"))
            {
                var hex = (int)Json.Numero(kv.Value, "cor");
                tintas[kv.Key] = (new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255), Json.Em(kv.Value, "textura") as string, (float)Json.Numero(kv.Value, "metros", 1));
            }
            foreach (var kv in (Dictionary<string, object>)Json.Em(topo, "pecas"))
            {
                var inicio = (int)Json.Numero(kv.Value, "inicio");
                var grupos = new List<Grupo>();
                foreach (var g in Json.Lista(kv.Value, "grupos"))
                {
                    var t = (List<object>)g;
                    grupos.Add(new Grupo { material = (string)t[0], inicio = inicio + Convert.ToInt32(t[1]), quantos = Convert.ToInt32(t[2]), folhas = t.Count > 3 ? Convert.ToInt32(t[3]) : 0 });
                }
                desenhos[kv.Key] = grupos.ToArray();
            }
            return desenhos.Count > 0;
        }

        // ------------------------------------------------------------ a montagem

        sealed class Malha
        {
            public readonly List<Vector3> pos = new List<Vector3>(), nor = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color32> cor = new List<Color32>();
            public readonly List<Vector3> vento = new List<Vector3>();

            /// <summary>
            /// O triângulo (a, b, c) do Three.js, já com o x trocado de sinal: a forma é a mesma, mas o Unity quer a volta contrária.
            /// </summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 c, int de)
            {
                var n = Vector3.Cross(c - a, b - a).normalized;
                pos.Add(a); pos.Add(c); pos.Add(b);
                nor.Add(n); nor.Add(n); nor.Add(n);
                uv.Add(uvs[de]); uv.Add(uvs[de + 2]); uv.Add(uvs[de + 1]);
            }

            /// <summary>Um vértice da folhagem, com a normal da copa já no plano da casa.</summary>
            public void Folha(Vector3 p, Vector3 n, int de, int folha)
            {
                pos.Add(p);
                nor.Add(n);
                uv.Add(uvs[de]);
                cor.Add(folhaCor[folha]);
                vento.Add(folhaVento[folha]);
            }

            public Mesh Fechar(string nome)
            {
                var m = new Mesh { name = nome, indexFormat = pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(pos);
                m.SetNormals(nor);
                m.SetUVs(0, uv);
                if (cor.Count > 0)
                {
                    m.SetColors(cor);
                    m.SetUVs(1, vento);
                }
                var i = new int[pos.Count];
                for (var k = 0; k < i.Length; k++) i[k] = k;
                m.SetTriangles(i, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static string Lugar(float x, float z, int a) => $"{Mathf.RoundToInt(x * 100)}/{Mathf.RoundToInt(z * 100)}/{a}";
        static bool EhTelhado(string id) => id.StartsWith("telhado");
        static bool EhParede(string id) => id.StartsWith("parede");

        /// <summary>Os materiais da folha da porta e a largura dela (0: a peça não tem folha que abra).</summary>
        static float FolhaDe(string id, string material) =>
            id == "parede_porta" && (material == "porta" || material == "metal") ? 0.95f
            : id == "interna_porta" && (material == "branco" || material == "metal") ? 0.85f : 0;

        /// <summary>As pontas do telhado que ganham beiral: as que não encostam em outro telhado igual nem em parede do andar.</summary>
        static string Telhado(Peca o, HashSet<string> telhados, HashSet<string> paredes)
        {
            bool Livre(int s)
            {
                var v = o.Ponto(s * Grade, 0);
                if (telhados.Contains($"{o.id}/{o.quartos}/{Lugar(v.x, v.y, o.andar)}")) return false;
                foreach (var f in o.id == "telhado_grande" ? new[] { -M, M } : new[] { 0f })
                {
                    var q = o.Ponto(s * M, f);
                    if (paredes.Contains(Lugar(q.x, q.y, o.andar))) return false;
                }
                return true;
            }
            return $"{o.id}:{(Livre(-1) ? 1 : 0)}{(Livre(1) ? 1 : 0)}";
        }

        /// <summary>As quinas: onde duas paredes de fora se encontram em ângulo, um montante cobre o encontro.</summary>
        static List<Peca> Quinas(Casa casa)
        {
            var sentidos = new Dictionary<string, (Peca p, int quais)>();
            foreach (var o in casa.pecas)
            {
                if (!EhParede(o.id)) continue;
                foreach (var s in new[] { -M, M })
                {
                    var q = o.Ponto(s, 0);
                    var k = Lugar(q.x, q.y, o.andar);
                    var antes = sentidos.TryGetValue(k, out var v) ? v.quais : 0;
                    sentidos[k] = (new Peca { id = "quina", x = q.x, z = q.y, andar = o.andar }, antes | (o.quartos % 2 == 0 ? 1 : 2));
                }
            }
            var l = new List<Peca>();
            foreach (var v in sentidos.Values) if (v.quais == 3) l.Add(v.p);
            return l;
        }

        /// <summary>
        /// Monta a casa como filha de `pai`, com o chão do lote na altura y. Vai aos poucos (uma malha por quadro), para o jogo
        /// não travar com uma casa grande.
        /// </summary>
        public static IEnumerator Montar(Casa casa, Transform pai, string nome, float y, Action<Montada> pronto)
        {
            if (!Pronto()) yield break;
            var m = new Montada { casa = casa, go = new GameObject(nome) };
            m.go.SetActive(false);
            m.go.transform.SetParent(pai, false);
            m.go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(casa.planta.x, y, casa.planta.y), Quaternion.Euler(0, -casa.rotacao, 0));

            HashSet<string> telhados = new HashSet<string>(), paredes = new HashSet<string>();
            foreach (var o in casa.pecas)
            {
                if (EhTelhado(o.id)) telhados.Add($"{o.id}/{o.quartos}/{Lugar(o.x, o.z, o.andar)}");
                if (EhParede(o.id)) paredes.Add(Lugar(o.x, o.z, o.andar));
            }
            var malhas = new Dictionary<string, Malha>();
            var todas = new List<Peca>(casa.pecas);
            todas.AddRange(Quinas(casa));
            foreach (var o in todas)
            {
                if (!desenhos.TryGetValue(EhTelhado(o.id) ? Telhado(o, telhados, paredes) : o.id, out var grupos)) continue;
                var alto = AlturaDo(o.andar);
                Folha folha = null;
                foreach (var g in grupos)
                {
                    var largura = FolhaDe(o.id, g.material);
                    if (largura > 0)
                    {
                        folha ??= NovaFolha(o, m, largura, alto);
                        PorNaFolha(folha, g, largura, casa);
                        continue;
                    }
                    if (!malhas.TryGetValue(g.material, out var malha)) malhas[g.material] = malha = new Malha();
                    Vector3 V(int i)
                    {
                        var q = o.Ponto(pontos[i].x, pontos[i].z);
                        return new Vector3(-q.x, pontos[i].y + alto, q.y);
                    }
                    if (g.material == Folhagem)
                    {
                        for (var i = 0; i < g.quantos; i++)
                        {
                            var n = folhaNormal[g.folhas + i];
                            var r = o.Rumo(n.x, n.z);
                            malha.Folha(V(g.inicio + i), new Vector3(-r.x, n.y, r.y), g.inicio + i, g.folhas + i);
                        }
                        continue;
                    }
                    for (var i = g.inicio; i < g.inicio + g.quantos; i += 3) malha.Tri(V(i), V(i + 1), V(i + 2), i);
                }
                if (corpos.TryGetValue(o.id, out var corpo)) NovoCorpo(o, m, corpo, alto);
            }
            yield return null;
            foreach (var kv in malhas)
            {
                if (!m.go) yield break; // o jogador saiu de perto no meio da montagem
                var go = new GameObject(kv.Key);
                go.transform.SetParent(m.go.transform, false);
                var mesh = kv.Value.Fechar(kv.Key);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = MaterialDe(kv.Key, casa);
                if (kv.Key == "vidro") r.shadowCastingMode = ShadowCastingMode.Off;
                // O balanço passa um pouco da caixa da malha: sem a folga, a copa sumiria na borda da tela.
                if (kv.Key == Folhagem) mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one);
                // O tapete e as folhas não seguram o avatar.
                if (kv.Key != "tapete" && kv.Key != Folhagem && kv.Key != "luz") go.AddComponent<MeshCollider>().sharedMesh = mesh;
                go.AddComponent<LiberaMalha>().malha = mesh;
                m.triangulos += kv.Value.pos.Count / 3;
                yield return null;
            }
            if (!m.go) yield break;
            m.go.SetActive(true);
            pronto(m);
        }

        /// <summary>A caixa que segura o avatar no tronco ou na cerca viva, do chão para cima.</summary>
        static void NovoCorpo(Peca o, Montada m, Vector3 tamanho, float alto)
        {
            var go = new GameObject("Corpo " + o.id);
            go.transform.SetParent(m.go.transform, false);
            go.transform.localPosition = new Vector3(-o.x, alto - Laje + tamanho.y / 2, o.z);
            go.transform.localRotation = Quaternion.Euler(0, -o.graus, 0);
            go.AddComponent<BoxCollider>().size = new Vector3(tamanho.x * o.escala, tamanho.y, tamanho.z);
        }

        /// <summary>A malha feita em código não sai da memória sozinha: sai com o objeto dela.</summary>
        sealed class LiberaMalha : MonoBehaviour
        {
            public Mesh malha;
            void OnDestroy() { if (malha) Destroy(malha); }
        }

        // ------------------------------------------------------------ as portas

        static Folha NovaFolha(Peca o, Montada m, float largura, float alto)
        {
            var pivo = new GameObject("Porta").transform;
            var eixo = o.Ponto(-largura / 2, 0);
            pivo.SetParent(m.go.transform, false);
            pivo.localPosition = new Vector3(-eixo.x, alto, eixo.y);
            // O pivô fica reto (quem abre gira ele); o giro da parede é do filho.
            var filho = new GameObject("Folha").transform;
            filho.SetParent(pivo, false);
            filho.localRotation = Quaternion.Euler(0, -o.graus, 0);
            var c = filho.gameObject.AddComponent<BoxCollider>();
            c.center = new Vector3(-largura / 2, 1.06f, 0);
            c.size = new Vector3(largura, 2.12f, 0.08f);
            var f = new Folha { peca = o, pivo = pivo };
            m.folhas.Add(f);
            return f;
        }

        static readonly Dictionary<string, Mesh> malhasDeFolha = new Dictionary<string, Mesh>();

        static void PorNaFolha(Folha f, Grupo g, float largura, Casa casa)
        {
            var chave = f.peca.id + "/" + g.material;
            if (!malhasDeFolha.TryGetValue(chave, out var mesh) || !mesh)
            {
                var malha = new Malha();
                Vector3 V(int i) => new Vector3(-(pontos[i].x + largura / 2), pontos[i].y, pontos[i].z);
                for (var i = g.inicio; i < g.inicio + g.quantos; i += 3) malha.Tri(V(i), V(i + 1), V(i + 2), i);
                malhasDeFolha[chave] = mesh = malha.Fechar(chave);
            }
            var go = new GameObject(g.material);
            go.transform.SetParent(f.pivo.GetChild(0), false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MaterialDe(g.material, casa);
        }

        // ------------------------------------------------------------ os materiais

        static readonly Dictionary<string, Material> materiais = new Dictionary<string, Material>();
        static Texture2D tabuas;

        /// <summary>As tábuas da parede e do piso: uma linha de sombra a cada 20 cm (o desenhoTabua do editor).</summary>
        static Texture2D Tabuas()
        {
            if (tabuas) return tabuas;
            const int n = 32;
            var px = new Color32[n];
            for (var i = 0; i < n; i++)
            {
                var v = (byte)(i < 3 ? 150 + i * 25 : 238 + Mathf.RoundToInt(i / (float)n * 17));
                px[i] = new Color32(v, v, v, 255);
            }
            tabuas = new Texture2D(1, n, TextureFormat.RGBA32, true) { name = "tábuas", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            tabuas.SetPixels32(px);
            tabuas.Apply(true);
            return tabuas;
        }

        static Material MaterialDe(string nome, Casa casa)
        {
            var chave = casa.cores.TryGetValue(nome, out var opcao) && tintas.ContainsKey($"{nome}:{opcao}") ? $"{nome}:{opcao}" : nome;
            if (materiais.TryGetValue(chave, out var m) && m) return m;
            if (nome == Folhagem)
            {
                // Um asset, e não um material feito aqui: é ele que leva o shader do vento para o jogo publicado.
                m = Resources.Load<Material>("CasaModular/Folhagem");
                if (m) return materiais[chave] = m;
            }
            var tinta = tintas.TryGetValue(chave, out var t) ? t : (cor: Color.magenta, textura: null, metros: 1f);
            m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "casa_" + chave };
            var cor = tinta.cor;
            if (tinta.textura != null)
            {
                var tabua = tinta.textura == "tabua";
                var tx = tabua ? Tabuas() : Resources.Load<Texture2D>("Obra/Texturas/" + tinta.textura);
                if (tx)
                {
                    tx.wrapMode = TextureWrapMode.Repeat;
                    var escala = tabua ? new Vector2(1, 1 / 0.2f) : Vector2.one / tinta.metros;
                    m.SetTexture("_BaseMap", tx);
                    m.mainTexture = tx;
                    m.SetTextureScale("_BaseMap", escala);
                    m.mainTextureScale = escala;
                }
            }
            m.SetFloat("_Smoothness", nome == "vidro" || nome == "agua" ? 0.9f : nome == "metal" ? 0.6f : nome == "grama" || nome == "terra" ? 0 : 0.15f);
            m.SetFloat("_Metallic", nome == "metal" ? 0.6f : 0);
            if (nome == "vidro")
            {
                cor.a = 0.35f;
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            m.SetColor("_BaseColor", cor);
            m.color = cor;
            if (nome == "luz" || nome == "brasa") JanelasNoite.Registrar(m, tinta.cor * 1.6f);
            if (nome == "vidro") JanelasNoite.Registrar(m, new Color(1f, 0.78f, 0.5f) * 0.3f); // a casa parece habitada
            materiais[chave] = m;
            return m;
        }
    }
}
