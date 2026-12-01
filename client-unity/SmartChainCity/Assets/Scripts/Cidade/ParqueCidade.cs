// O Parque Ecológico do Centro Administrativo: monta, a partir do parque.json e do parque.bin (tools/scc-builder,
// city-park.js), o relevo com grama, as trilhas de concreto claro com a borda de aço corten, os canteiros, os bosques,
// o lago, o anfiteatro, a pista de skate, o cachorródromo, a academia ao ar livre, o mirante, os bancos e os postes.
// O avatar anda por tudo no street view: o relevo, os equipamentos e os troncos têm colisor.
//
// Tudo é montado nas coordenadas do Three.js (as do parque.json) dentro de um pai com escala x = −1: o espelho para
// o Unity sai de graça, e o Unity inverte o giro dos triângulos sozinho.
//
// PREMISSAS: trilha de 3,5 m com a borda de corten de 12 cm; o relevo do parque.bin em cm; árvores low-poly desenhadas
// por instância (o SpeedTree da rua é pesado demais para 1.200 árvores no navegador), com colisor só no tronco; o
// espelho d'água do lago 12 cm acima do chão, dentro do barranco.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class ParqueCidade : MonoBehaviour
    {
        public CidadePittsburg cidade;
        [Tooltip("Material URP/Lit de base (um asset: vai no build); as cores do parque saem de cópias dele.")]
        public Material materialBase;

        public bool Pronto { get; private set; }
        public string Resumo { get; private set; } = "";

        // A grade do relevo (Three.js).
        int largura, altura;
        float celula, x0, z0;
        byte[] mascara;
        short[] relevo;
        Transform espelho;

        // ------------------------------------------------------------ JSON

        [Serializable]
        class Recurso
        {
            public string tipo;
            public float x, z, raio, altura;
        }

        [Serializable]
        class Dados
        {
            public string nome;
            public float celula;
            public float[] origem;
            public int largura, altura;
            public float area_ha, altura_max_m;
            public Recurso[] recursos;
        }

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            byte[] json = null, bin = null;
            yield return Baixar("parque.json", b => json = b);
            yield return Baixar("parque.bin", b => bin = b);
            if (json == null || bin == null)
            {
                Debug.Log("[Parque] sem parque.json ou parque.bin: rode o tools/scc-builder/bin/city-park.js.");
                yield break;
            }
            var t0 = Time.realtimeSinceStartup;
            var texto = System.Text.Encoding.UTF8.GetString(json);
            var d = JsonUtility.FromJson<Dados>(texto);
            // As listas de números (trilhas, árvores...) vão pelo leitor de JSON do projeto (o JsonUtility não lê arrays
            // de arrays).
            var raw = SmartChainCity.Servicos.Json.Ler(texto);
            largura = d.largura;
            altura = d.altura;
            celula = d.celula;
            x0 = d.origem[0];
            z0 = d.origem[1];
            mascara = new byte[largura * altura];
            Array.Copy(bin, mascara, mascara.Length);
            relevo = new short[largura * altura];
            Buffer.BlockCopy(bin, largura * altura, relevo, 0, relevo.Length * 2);

            espelho = new GameObject(d.nome ?? "Parque").transform;
            espelho.SetParent(transform, false);
            espelho.localScale = new Vector3(-1, 1, 1);
            Materiais();
            Relevo();
            var trilhas = Listas(raw, "trilhas");
            foreach (var t in trilhas) Trilha(t);
            Canteiros(trilhas);
            foreach (var r in d.recursos) Equipamento(r);
            Arvores(SmartChainCity.Servicos.Json.Lista(raw, "arvores"));
            Bancos(SmartChainCity.Servicos.Json.Lista(raw, "bancos"));
            Postes(SmartChainCity.Servicos.Json.Lista(raw, "postes"));
            Pronto = true;
            Resumo = $"{d.area_ha:0.0} ha, {trilhas.Count} trilhas, {d.recursos.Length} equipamentos, {instArvores.Count} árvores, {instArbustos.Count} arbustos";
            Debug.Log($"[Parque] {d.nome}: {Resumo} em {Time.realtimeSinceStartup - t0:0.0} s");
        }

        IEnumerator Baixar(string arquivo, Action<byte[]> pronto)
        {
            using (var req = UnityWebRequest.Get(cidade.UrlDe(arquivo)))
            {
                yield return req.SendWebRequest();
                pronto(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
            }
        }

        static List<List<Vector2>> Listas(object raiz, string caminho)
        {
            var saida = new List<List<Vector2>>();
            foreach (var t in SmartChainCity.Servicos.Json.Lista(raiz, caminho))
            {
                var pts = new List<Vector2>();
                if (t is List<object> l)
                    foreach (var p in l)
                        if (p is List<object> xz && xz.Count >= 2) pts.Add(new Vector2(F(xz[0]), F(xz[1])));
                if (pts.Count >= 2) saida.Add(pts);
            }
            return saida;
        }

        static float F(object o) => Convert.ToSingle(o, System.Globalization.CultureInfo.InvariantCulture);

        // ------------------------------------------------------------ relevo

        /// <summary>A altura do chão do parque (Unity y) no ponto da web, pelo relevo (bilinear), fora do parque o chão das ruas.</summary>
        public float Altura(float x, float z)
        {
            float fi = (x - x0) / celula - 0.5f, fj = (z - z0) / celula - 0.5f;
            int i = Mathf.FloorToInt(fi), j = Mathf.FloorToInt(fj);
            float u = fi - i, v = fj - j;
            float H(int a, int b) => a < 0 || b < 0 || a >= largura || b >= altura ? 0 : relevo[b * largura + a] / 100f;
            var h = Mathf.Lerp(Mathf.Lerp(H(i, j), H(i + 1, j), u), Mathf.Lerp(H(i, j + 1), H(i + 1, j + 1), u), v);
            return CidadePittsburg.AlturaRuas + 0.05f + h;
        }

        public bool NoParque(float x, float z)
        {
            int i = Mathf.FloorToInt((x - x0) / celula), j = Mathf.FloorToInt((z - z0) / celula);
            return i >= 0 && j >= 0 && i < largura && j < altura && mascara[j * largura + i] == 1;
        }

        void Relevo()
        {
            // Um vértice no centro de cada célula; um quadrado onde as quatro células são do parque.
            var idx = new int[largura * altura];
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var cores = new List<Color>();
            for (var j = 0; j < altura; j++)
                for (var i = 0; i < largura; i++)
                {
                    idx[j * largura + i] = -1;
                    if (!Perto(i, j)) continue;
                    float x = x0 + (i + 0.5f) * celula, z = z0 + (j + 0.5f) * celula;
                    idx[j * largura + i] = v.Count;
                    v.Add(new Vector3(x, Altura(x, z), z));
                    uv.Add(new Vector2(x / 6f, z / 6f));
                    cores.Add(Color.white);
                }
            var tri = new List<int>();
            for (var j = 0; j < altura - 1; j++)
                for (var i = 0; i < largura - 1; i++)
                {
                    int a = idx[j * largura + i], b = idx[j * largura + i + 1], c = idx[(j + 1) * largura + i], e = idx[(j + 1) * largura + i + 1];
                    if (a < 0 || b < 0 || c < 0 || e < 0) continue;
                    if (!(M(i, j) || M(i + 1, j) || M(i, j + 1) || M(i + 1, j + 1))) continue;
                    tri.AddRange(new[] { a, c, b, b, c, e });
                }
            var m = new Mesh { name = "Relevo do parque", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            var go = Objeto("Relevo", m, matGrama);
            go.AddComponent<MeshCollider>().sharedMesh = m;
        }

        bool M(int i, int j) => i >= 0 && j >= 0 && i < largura && j < altura && mascara[j * largura + i] == 1;
        /// <summary>A célula ou uma vizinha é do parque (o relevo cobre meia célula a mais na borda, sem degrau).</summary>
        bool Perto(int i, int j) => M(i, j) || M(i + 1, j) || M(i - 1, j) || M(i, j + 1) || M(i, j - 1) || M(i + 1, j + 1) || M(i - 1, j - 1) || M(i + 1, j - 1) || M(i - 1, j + 1);

        // ------------------------------------------------------------ materiais

        Material matGrama, matTrilha, matCorten, matAgua, matConcreto, matSkate, matMadeira, matMetal, matPintado, matBorracha, matTronco, matCopa, matCopa2, matArbusto, matFlor, matLuz;

        Material Cor(string nome, Color cor, float suave = 0.15f, float metal = 0f, bool doisLados = true)
        {
            var m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suave);
            m.SetFloat("_Metallic", metal);
            m.enableInstancing = true;
            // As peças do parque são feitas à mão (rampas, degraus, lâminas): as duas faces aparecem.
            if (doisLados)
            {
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.doubleSidedGI = true;
            }
            return m;
        }

        void Materiais()
        {
            matGrama = Cor("Grama do parque", Color.white, 0.08f, 0, false);
            var tex = TexturaGrama(256);
            matGrama.SetTexture("_BaseMap", tex);
            matGrama.mainTexture = tex;
            matTrilha = Cor("Trilha", new Color(0.86f, 0.84f, 0.8f), 0.2f);
            matCorten = Cor("Aço corten", new Color(0.55f, 0.27f, 0.13f), 0.35f, 0.4f);
            matAgua = Cor("Água do lago", new Color(0.12f, 0.33f, 0.42f), 0.88f, 0.05f);
            matConcreto = Cor("Concreto do parque", new Color(0.9f, 0.89f, 0.86f), 0.18f);
            matSkate = Cor("Concreto da pista", new Color(0.72f, 0.73f, 0.74f), 0.45f);
            matMadeira = Cor("Madeira", new Color(0.55f, 0.36f, 0.2f), 0.3f);
            matMetal = Cor("Metal grafite", new Color(0.18f, 0.19f, 0.21f), 0.5f, 0.8f);
            matPintado = Cor("Metal pintado", new Color(0.16f, 0.55f, 0.35f), 0.45f, 0.4f);
            matBorracha = Cor("Piso emborrachado", new Color(0.28f, 0.55f, 0.5f), 0.1f);
            matTronco = Cor("Tronco", new Color(0.33f, 0.24f, 0.17f), 0.1f, 0, false);
            matCopa = Cor("Copa", new Color(0.2f, 0.42f, 0.17f), 0.12f, 0, false);
            matCopa2 = Cor("Copa clara", new Color(0.33f, 0.52f, 0.2f), 0.12f, 0, false);
            matArbusto = Cor("Arbusto", new Color(0.15f, 0.34f, 0.15f), 0.1f, 0, false);
            matFlor = Cor("Flores", new Color(0.92f, 0.45f, 0.2f), 0.2f, 0, false);
            matLuz = Cor("Luz do poste", new Color(1f, 0.95f, 0.8f), 0.6f);
            matLuz.EnableKeyword("_EMISSION");
            matLuz.SetColor("_EmissionColor", new Color(1f, 0.9f, 0.7f) * 1.6f);
        }

        /// <summary>A textura da grama: verdes variados, sem emenda (ruído periódico), com touceiras mais escuras.</summary>
        static Texture2D TexturaGrama(int lado)
        {
            var rnd = new System.Random(11);
            float[,] Grade(int n)
            {
                var g = new float[n, n];
                for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) g[x, y] = (float)rnd.NextDouble();
                return g;
            }
            float Ruido(float[,] g, int n, float u, float v)
            {
                float x = u * n, y = v * n;
                int a = Mathf.FloorToInt(x), b = Mathf.FloorToInt(y);
                float fx = x - a, fy = y - b;
                fx = fx * fx * (3 - 2 * fx);
                fy = fy * fy * (3 - 2 * fy);
                float A(int i, int j) => g[((i % n) + n) % n, ((j % n) + n) % n];
                return Mathf.Lerp(Mathf.Lerp(A(a, b), A(a + 1, b), fx), Mathf.Lerp(A(a, b + 1), A(a + 1, b + 1), fx), fy);
            }
            var g4 = Grade(4);
            var g16 = Grade(16);
            var g64 = Grade(64);
            var px = new Color[lado * lado];
            var claro = new Color(0.42f, 0.62f, 0.24f);
            var escuro = new Color(0.25f, 0.45f, 0.16f);
            for (var y = 0; y < lado; y++)
                for (var x = 0; x < lado; x++)
                {
                    float u = (float)x / lado, v = (float)y / lado;
                    var t = Ruido(g4, 4, u, v) * 0.45f + Ruido(g16, 16, u, v) * 0.35f + Ruido(g64, 64, u, v) * 0.2f;
                    var c = Color.Lerp(escuro, claro, t);
                    var grao = ((float)rnd.NextDouble() - 0.5f) * 0.06f;
                    px[y * lado + x] = new Color(c.r + grao, c.g + grao, c.b + grao * 0.5f);
                }
            var tx = new Texture2D(lado, lado, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "Grama" };
            tx.SetPixels(px);
            tx.Apply(true);
            return tx;
        }

        // ------------------------------------------------------------ malhas

        GameObject Objeto(string nome, Mesh m, Material mat, Transform pai = null)
        {
            var go = new GameObject(nome);
            go.transform.SetParent(pai ? pai : espelho, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>Acumula triângulos (com normais duras por face) para uma malha só.</summary>
        sealed class Malha
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<int> t = new List<int>();

            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                var k = v.Count;
                v.Add(a);
                v.Add(b);
                v.Add(c);
                t.Add(k);
                t.Add(k + 1);
                t.Add(k + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }

            /// <summary>Caixa centrada em `c`, com meio tamanho `h`, girada `rumo` (rad, 0 = +z) no plano.</summary>
            public void Caixa(Vector3 c, Vector3 h, float rumo = 0)
            {
                Vector3 ux = new Vector3(Mathf.Cos(rumo), 0, -Mathf.Sin(rumo)) * h.x, uy = Vector3.up * h.y, uz = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo)) * h.z;
                Vector3 P(int x, int y, int z) => c + ux * x + uy * y + uz * z;
                Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)); // topo
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1)); // fundo
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1)); // +z
                Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1)); // −z
                Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1)); // +x
                Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1)); // −x
            }

            /// <summary>Cilindro de `a` a `b`, raio `r`, `lados` lados (com as tampas).</summary>
            public void Cilindro(Vector3 a, Vector3 b, float r, int lados = 8)
            {
                var eixo = (b - a).normalized;
                var p = Vector3.Cross(eixo, Mathf.Abs(eixo.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var q = Vector3.Cross(eixo, p);
                for (var k = 0; k < lados; k++)
                {
                    float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                    var o0 = (p * Mathf.Cos(a0) + q * Mathf.Sin(a0)) * r;
                    var o1 = (p * Mathf.Cos(a1) + q * Mathf.Sin(a1)) * r;
                    Quad(a + o0, b + o0, b + o1, a + o1);
                    Tri(b, b + o1, b + o0);
                    Tri(a, a + o0, a + o1);
                }
            }

            /// <summary>Esfera achatada (elipsoide), com as faces um pouco tortas (copa, arbusto).</summary>
            public void Bolha(Vector3 c, Vector3 raio, int seed, int an = 10, int fa = 7)
            {
                var rnd = new System.Random(seed);
                var pts = new Vector3[an * (fa + 1)];
                for (var j = 0; j <= fa; j++)
                    for (var i = 0; i < an; i++)
                    {
                        float th = Mathf.PI * j / fa, ph = Mathf.PI * 2 * i / an;
                        var s = 1 + ((float)rnd.NextDouble() - 0.5f) * 0.22f;
                        pts[j * an + i] = c + new Vector3(Mathf.Sin(th) * Mathf.Cos(ph) * raio.x, Mathf.Cos(th) * raio.y, Mathf.Sin(th) * Mathf.Sin(ph) * raio.z) * s;
                    }
                for (var j = 0; j < fa; j++)
                    for (var i = 0; i < an; i++)
                    {
                        int i1 = (i + 1) % an;
                        Quad(pts[j * an + i], pts[j * an + i1], pts[(j + 1) * an + i1], pts[(j + 1) * an + i]);
                    }
            }

            public Mesh Fazer(string nome)
            {
                var m = new Mesh { name = nome, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }

            public int Vertices => v.Count;
        }

        // ------------------------------------------------------------ trilhas e canteiros

        /// <summary>A trilha: a faixa de concreto claro (3,5 m) colada no relevo, com a borda de corten dos dois lados.</summary>
        void Trilha(List<Vector2> pts)
        {
            // Reamostra a cada 1,5 m (a faixa acompanha o relevo).
            var p = Reamostrar(pts, 1.5f);
            var piso = new Malha();
            var borda = new Malha();
            const float meia = 1.75f, corten = 0.06f;
            for (var k = 0; k < p.Count - 1; k++)
            {
                var a = p[k];
                var b = p[k + 1];
                var na = Normal(p, k);
                var nb = Normal(p, k + 1);
                Vector3 P(Vector2 c, Vector2 n, float lado, float acima) => new Vector3(c.x + n.x * lado, Altura(c.x + n.x * lado, c.y + n.y * lado) + acima, c.y + n.y * lado);
                // O piso, 6 cm acima do relevo (some o z-fight).
                piso.Quad(P(a, na, -meia, 0.06f), P(b, nb, -meia, 0.06f), P(b, nb, meia, 0.06f), P(a, na, meia, 0.06f));
                // A borda de corten: uma lâmina de 12 cm de altura em cada lado.
                foreach (var lado in new[] { -meia - corten, meia + corten })
                {
                    borda.Quad(P(a, na, lado - corten, 0.12f), P(b, nb, lado - corten, 0.12f), P(b, nb, lado + corten, 0.12f), P(a, na, lado + corten, 0.12f));
                    borda.Quad(P(a, na, lado - corten, -0.05f), P(b, nb, lado - corten, -0.05f), P(b, nb, lado - corten, 0.12f), P(a, na, lado - corten, 0.12f));
                    borda.Quad(P(b, nb, lado + corten, -0.05f), P(a, na, lado + corten, -0.05f), P(a, na, lado + corten, 0.12f), P(b, nb, lado + corten, 0.12f));
                }
            }
            Objeto("Trilha", piso.Fazer("Trilha"), matTrilha);
            Objeto("Borda de corten", borda.Fazer("Corten"), matCorten);
        }

        static List<Vector2> Reamostrar(List<Vector2> pts, float passo)
        {
            var saida = new List<Vector2> { pts[0] };
            for (var k = 1; k < pts.Count; k++)
            {
                var a = saida[saida.Count - 1];
                var b = pts[k];
                var d = Vector2.Distance(a, b);
                var n = Mathf.Max(1, Mathf.CeilToInt(d / passo));
                for (var s = 1; s <= n; s++) saida.Add(Vector2.Lerp(a, b, (float)s / n));
            }
            return saida;
        }

        /// <summary>A normal (à direita de quem anda) no ponto k da linha.</summary>
        static Vector2 Normal(List<Vector2> p, int k)
        {
            var d = p[Mathf.Min(p.Count - 1, k + 1)] - p[Mathf.Max(0, k - 1)];
            if (d.sqrMagnitude < 1e-6f) d = Vector2.up;
            d.Normalize();
            return new Vector2(d.y, -d.x);
        }

        readonly List<Matrix4x4> instArbustos = new List<Matrix4x4>();
        readonly List<Matrix4x4> instFlores = new List<Matrix4x4>();
        Mesh malhaArbusto, malhaFlor;

        /// <summary>Os canteiros: moitas e flores na beira das trilhas (como as fotos do parque), em grupos.</summary>
        void Canteiros(List<List<Vector2>> trilhas)
        {
            var rnd = new System.Random(5);
            foreach (var t in trilhas)
            {
                var p = Reamostrar(t, 2.2f);
                for (var k = 1; k < p.Count - 1; k++)
                {
                    // Trechos com canteiro e trechos abertos (gramado), alternados.
                    if (Mathf.PerlinNoise(p[k].x * 0.04f, p[k].y * 0.04f) < 0.45f) continue;
                    var n = Normal(p, k);
                    foreach (var lado in new[] { -1f, 1f })
                    {
                        if (rnd.NextDouble() < 0.35) continue;
                        var off = 2.5f + (float)rnd.NextDouble() * 1.8f;
                        float x = p[k].x + n.x * off * lado, z = p[k].y + n.y * off * lado;
                        if (!NoParque(x, z)) continue;
                        var s = 0.7f + (float)rnd.NextDouble() * 0.8f;
                        var pos = Mundo(x, Altura(x, z), z);
                        instArbustos.Add(Matrix4x4.TRS(pos, Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0), new Vector3(s * 1.4f, s, s * 1.4f)));
                        if (rnd.NextDouble() < 0.4)
                            instFlores.Add(Matrix4x4.TRS(pos + new Vector3(0, s * 0.75f, 0), Quaternion.identity, Vector3.one * (0.5f + (float)rnd.NextDouble() * 0.4f)));
                    }
                }
            }
            var mb = new Malha();
            mb.Bolha(Vector3.up * 0.35f, new Vector3(0.9f, 0.6f, 0.9f), 3);
            malhaArbusto = mb.Fazer("Arbusto");
            var mf = new Malha();
            for (var k = 0; k < 5; k++)
                mf.Bolha(new Vector3(Mathf.Cos(k * 1.26f) * 0.35f, 0.05f, Mathf.Sin(k * 1.26f) * 0.35f), new Vector3(0.14f, 0.12f, 0.14f), 20 + k, 6, 4);
            malhaFlor = mf.Fazer("Flores");
        }

        /// <summary>O ponto da web (x, y, z) no mundo do Unity (o pai espelha o x).</summary>
        Vector3 Mundo(float x, float y, float z) => transform.TransformPoint(new Vector3(-x, y, z));

        // ------------------------------------------------------------ árvores

        readonly List<Matrix4x4> instArvores = new List<Matrix4x4>();
        readonly List<Matrix4x4> instTroncos = new List<Matrix4x4>();
        readonly List<Matrix4x4> instCopas2 = new List<Matrix4x4>();
        Mesh malhaTronco, malhaCopa, malhaCopa2;

        void Arvores(List<object> lista)
        {
            var rnd = new System.Random(9);
            var troncos = new GameObject("Troncos (colisores)");
            troncos.transform.SetParent(transform, false);
            foreach (var a in lista)
            {
                if (!(a is List<object> l) || l.Count < 3) continue;
                float x = F(l[0]), z = F(l[1]), s = F(l[2]);
                var pos = Mundo(x, Altura(x, z) - 0.1f, z);
                var giro = Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0);
                var esc = Vector3.one * s * (0.9f + (float)rnd.NextDouble() * 0.3f);
                instTroncos.Add(Matrix4x4.TRS(pos, giro, esc));
                // Duas copas (escura e clara), para dar volume.
                instArvores.Add(Matrix4x4.TRS(pos, giro, esc));
                instCopas2.Add(Matrix4x4.TRS(pos, giro * Quaternion.Euler(0, 140, 0), esc));
                var c = troncos.AddComponent<CapsuleCollider>();
                c.center = troncos.transform.InverseTransformPoint(pos) + new Vector3(0, 2f * s, 0);
                c.height = 4f * s;
                c.radius = 0.35f * s;
            }
            var mt = new Malha();
            mt.Cilindro(Vector3.zero, new Vector3(0, 4.2f, 0), 0.28f, 7);
            mt.Cilindro(new Vector3(0, 3f, 0), new Vector3(1.1f, 4.6f, 0.3f), 0.12f, 5);
            mt.Cilindro(new Vector3(0, 3.3f, 0), new Vector3(-0.9f, 4.8f, -0.5f), 0.12f, 5);
            malhaTronco = mt.Fazer("Tronco");
            var mc = new Malha();
            mc.Bolha(new Vector3(0, 6.2f, 0), new Vector3(3.1f, 2.4f, 3.1f), 1);
            mc.Bolha(new Vector3(1.6f, 5.4f, 0.6f), new Vector3(2f, 1.6f, 2f), 2);
            malhaCopa = mc.Fazer("Copa");
            var mc2 = new Malha();
            mc2.Bolha(new Vector3(-1.5f, 5.6f, -0.8f), new Vector3(2.1f, 1.7f, 2.1f), 4);
            mc2.Bolha(new Vector3(0.3f, 7.4f, -0.2f), new Vector3(1.8f, 1.4f, 1.8f), 5);
            malhaCopa2 = mc2.Fazer("Copa clara");
        }

        void Update()
        {
            if (!Pronto) return;
            Desenhar(malhaTronco, matTronco, instTroncos);
            Desenhar(malhaCopa, matCopa, instArvores);
            Desenhar(malhaCopa2, matCopa2, instCopas2);
            Desenhar(malhaArbusto, matArbusto, instArbustos);
            Desenhar(malhaFlor, matFlor, instFlores);
        }

        static readonly Matrix4x4[] lote = new Matrix4x4[1023];

        static void Desenhar(Mesh m, Material mat, List<Matrix4x4> inst)
        {
            if (!m || inst.Count == 0) return;
            var rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (var k = 0; k < inst.Count; k += 1023)
            {
                var n = Mathf.Min(1023, inst.Count - k);
                inst.CopyTo(k, lote, 0, n);
                Graphics.RenderMeshInstanced(rp, m, 0, lote, n);
            }
        }

        // ------------------------------------------------------------ bancos e postes

        void Bancos(List<object> lista)
        {
            var mm = new Malha();
            var mc = new Malha();
            foreach (var b in lista)
            {
                if (!(b is List<object> l) || l.Count < 3) continue;
                float x = F(l[0]), z = F(l[1]), rumo = F(l[2]);
                Banco(mm, mc, new Vector3(x, Altura(x, z), z), rumo);
            }
            Finalizar("Bancos (madeira)", mm, matMadeira, true);
            Finalizar("Bancos (concreto)", mc, matConcreto, true);
        }

        /// <summary>Banco de madeira (assento e encosto) sobre dois pés de concreto; `rumo` é para onde ele olha.</summary>
        static void Banco(Malha madeira, Malha concreto, Vector3 c, float rumo)
        {
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var lado = new Vector3(f.z, 0, -f.x);
            foreach (var s in new[] { -0.75f, 0.75f }) concreto.Caixa(c + lado * s + Vector3.up * 0.22f, new Vector3(0.09f, 0.22f, 0.22f), rumo);
            madeira.Caixa(c + Vector3.up * 0.47f, new Vector3(0.95f, 0.035f, 0.24f), rumo);
            madeira.Caixa(c + Vector3.up * 0.78f - f * 0.22f, new Vector3(0.95f, 0.17f, 0.025f), rumo);
        }

        void Postes(List<object> lista)
        {
            var mp = new Malha();
            var ml = new Malha();
            foreach (var p in lista)
            {
                if (!(p is List<object> l) || l.Count < 2) continue;
                float x = F(l[0]), z = F(l[1]);
                var b = new Vector3(x, Altura(x, z), z);
                mp.Cilindro(b, b + Vector3.up * 4.2f, 0.06f, 6);
                ml.Cilindro(b + Vector3.up * 4.2f, b + Vector3.up * 4.55f, 0.22f, 10);
            }
            Finalizar("Postes", mp, matMetal, true);
            Finalizar("Luzes dos postes", ml, matLuz, false);
        }

        /// <summary>Faz a malha (se tiver algo), põe no parque e, se pedir, um colisor de malha.</summary>
        GameObject Finalizar(string nome, Malha m, Material mat, bool colisor)
        {
            if (m.Vertices == 0) return null;
            var mesh = m.Fazer(nome);
            var go = Objeto(nome, mesh, mat);
            if (colisor) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        // ------------------------------------------------------------ equipamentos

        void Equipamento(Recurso r)
        {
            var c = new Vector3(r.x, CidadePittsburg.AlturaRuas + 0.05f + r.altura, r.z);
            // De frente para o meio do parque (a entrada do equipamento).
            var meio = new Vector2(x0 + largura * celula / 2, z0 + altura * celula / 2);
            var rumo = Mathf.Atan2(meio.x - r.x, meio.y - r.z);
            switch (r.tipo)
            {
                case "anfiteatro": Anfiteatro(c, r.raio, rumo); break;
                case "skate": Skate(c, r.raio, rumo); break;
                case "pets": Pets(c, r.raio, rumo); break;
                case "academia": Academia(c, r.raio, rumo); break;
                case "lago": Lago(c, r.raio); break;
                case "mirante": Mirante(c, r.raio); break;
            }
        }

        /// <summary>Um disco de piso (`raio`), 4 cm acima do platô.</summary>
        void Piso(string nome, Vector3 c, float raio, Material mat, float espessura = 0.08f)
        {
            var m = new Malha();
            const int lados = 40;
            for (var k = 0; k < lados; k++)
            {
                float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                var p0 = new Vector3(Mathf.Sin(a0) * raio, 0, Mathf.Cos(a0) * raio);
                var p1 = new Vector3(Mathf.Sin(a1) * raio, 0, Mathf.Cos(a1) * raio);
                var topo = Vector3.up * espessura;
                m.Tri(c + topo, c + p1 + topo, c + p0 + topo);
                m.Quad(c + p0 + topo, c + p1 + topo, c + p1 - Vector3.up * 0.2f, c + p0 - Vector3.up * 0.2f);
            }
            Finalizar(nome, m, mat, true);
        }

        /// <summary>O anfiteatro (o lugar de encontro): palco redondo e degraus em arco, com o assento de madeira e o guarda-corpo.</summary>
        void Anfiteatro(Vector3 c, float raio, float rumo)
        {
            Piso("Anfiteatro (piso)", c, raio, matConcreto);
            var palco = c - new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo)) * (raio * 0.35f);
            Piso("Anfiteatro (palco)", palco + Vector3.up * 0.08f, 4.5f, matMadeira, 0.35f);
            var degraus = new Malha();
            var assento = new Malha();
            var guarda = new Malha();
            const int fileiras = 5;
            for (var f = 0; f < fileiras; f++)
            {
                float r0 = 7.5f + f * 1.9f, r1 = r0 + 1.9f, h = 0.08f + (f + 1) * 0.45f;
                const int passos = 28;
                for (var k = 0; k < passos; k++)
                {
                    // Meia volta, de frente para o palco.
                    float a0 = rumo + Mathf.PI * (0.5f + (float)k / passos), a1 = rumo + Mathf.PI * (0.5f + (float)(k + 1) / passos);
                    Vector3 P(float a, float r, float y) => palco + new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
                    degraus.Quad(P(a0, r0, h), P(a0, r1, h), P(a1, r1, h), P(a1, r0, h));
                    degraus.Quad(P(a0, r0, h - 0.45f), P(a0, r0, h), P(a1, r0, h), P(a1, r0, h - 0.45f));
                    // O assento de madeira na frente de cada degrau.
                    assento.Quad(P(a0, r0 + 0.05f, h + 0.06f), P(a0, r0 + 0.55f, h + 0.06f), P(a1, r0 + 0.55f, h + 0.06f), P(a1, r0 + 0.05f, h + 0.06f));
                    if (f == fileiras - 1) guarda.Cilindro(P(a0, r1 - 0.2f, h + 1f), P(a1, r1 - 0.2f, h + 1f), 0.035f, 6);
                    if (f == fileiras - 1 && k % 3 == 0) guarda.Cilindro(P(a0, r1 - 0.2f, h), P(a0, r1 - 0.2f, h + 1f), 0.03f, 6);
                }
            }
            Finalizar("Anfiteatro (degraus)", degraus, matConcreto, true);
            Finalizar("Anfiteatro (assentos)", assento, matMadeira, false);
            Finalizar("Anfiteatro (guarda-corpo)", guarda, matMetal, false);
        }

        /// <summary>A pista de skate: o piso de concreto, dois quarter pipes, o funbox com rampas, o corrimão e o caixote.</summary>
        void Skate(Vector3 c, float raio, float rumo)
        {
            Piso("Pista de skate (piso)", c, raio, matSkate);
            var m = new Malha();
            var metal = new Malha();
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var l = new Vector3(f.z, 0, -f.x);
            var topo = c + Vector3.up * 0.08f;
            // Quarter pipes nas duas pontas: perfil de quarto de círculo (raio 2,4 m), 9 m de largura.
            foreach (var s in new[] { -1f, 1f })
            {
                var base0 = topo + f * s * (raio - 4.5f);
                const int seg = 10;
                const float R = 2.4f, larg = 4.5f;
                for (var k = 0; k < seg; k++)
                {
                    float a0 = Mathf.PI / 2 * k / seg, a1 = Mathf.PI / 2 * (k + 1) / seg;
                    Vector3 P(float a, float lado) => base0 + f * s * (Mathf.Sin(a) * R) + Vector3.up * (R - Mathf.Cos(a) * R) + l * lado;
                    var q = new[] { P(a0, -larg), P(a0, larg), P(a1, larg), P(a1, -larg) };
                    if (s > 0) m.Quad(q[0], q[1], q[2], q[3]);
                    else m.Quad(q[3], q[2], q[1], q[0]);
                }
                // A plataforma em cima e a parede de trás.
                var plat = base0 + f * s * (R + 0.9f) + Vector3.up * (R / 2);
                m.Caixa(plat, new Vector3(4.5f, R / 2, 0.9f), rumo);
                metal.Cilindro(base0 + f * s * R + Vector3.up * R + l * -4.5f, base0 + f * s * R + Vector3.up * R + l * 4.5f, 0.05f, 8);
            }
            // O funbox no meio: caixa de 0,6 m com rampas dos dois lados.
            m.Caixa(topo + Vector3.up * 0.3f, new Vector3(2.5f, 0.3f, 2f), rumo);
            foreach (var s in new[] { -1f, 1f })
            {
                var b0 = topo + f * s * 2f;
                var b1 = topo + f * s * 4.5f;
                m.Quad(b0 + Vector3.up * 0.6f + l * 2.5f, b0 + Vector3.up * 0.6f - l * 2.5f, b1 - l * 2.5f, b1 + l * 2.5f);
            }
            // O corrimão (rail) e o caixote (ledge) de lado.
            var rail = topo + l * 7f;
            metal.Cilindro(rail - f * 4f + Vector3.up * 0.45f, rail + f * 4f + Vector3.up * 0.45f, 0.04f, 8);
            foreach (var s in new[] { -3.6f, 0f, 3.6f }) metal.Cilindro(rail + f * s, rail + f * s + Vector3.up * 0.45f, 0.035f, 6);
            m.Caixa(topo - l * 7f + Vector3.up * 0.25f, new Vector3(0.6f, 0.25f, 3.5f), rumo);
            Finalizar("Pista de skate (obstáculos)", m, matSkate, true);
            Finalizar("Pista de skate (metal)", metal, matMetal, true);
        }

        /// <summary>O cachorródromo: cerca redonda (com o portão), obstáculos de agility, o túnel e o bebedouro.</summary>
        void Pets(Vector3 c, float raio, float rumo)
        {
            var cerca = new Malha();
            var pintado = new Malha();
            var concreto = new Malha();
            const int postes = 56;
            for (var k = 0; k < postes; k++)
            {
                float a0 = Mathf.PI * 2 * k / postes, a1 = Mathf.PI * 2 * (k + 1) / postes;
                // O portão: uma folga de dois vãos de frente para o meio do parque.
                var porta = Mathf.Abs(Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, rumo * Mathf.Rad2Deg)) < 6f;
                Vector3 P(float a) { var x = c.x + Mathf.Sin(a) * raio; var z = c.z + Mathf.Cos(a) * raio; return new Vector3(x, Altura(x, z), z); }
                var p0 = P(a0);
                var p1 = P(a1);
                cerca.Cilindro(p0, p0 + Vector3.up * 1.2f, 0.04f, 6);
                if (porta) continue;
                cerca.Cilindro(p0 + Vector3.up * 1.15f, p1 + Vector3.up * 1.15f, 0.025f, 5);
                cerca.Cilindro(p0 + Vector3.up * 0.6f, p1 + Vector3.up * 0.6f, 0.025f, 5);
                cerca.Cilindro(p0 + Vector3.up * 0.12f, p1 + Vector3.up * 0.12f, 0.025f, 5);
            }
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var l = new Vector3(f.z, 0, -f.x);
            var topo = c + Vector3.up * 0.05f;
            // Saltos de agility (duas barras em alturas diferentes).
            for (var k = -1; k <= 1; k++)
            {
                var b = topo + l * (k * 5f) - f * 6f;
                pintado.Cilindro(b - l * 0.8f, b - l * 0.8f + Vector3.up * 0.8f, 0.04f, 6);
                pintado.Cilindro(b + l * 0.8f, b + l * 0.8f + Vector3.up * 0.8f, 0.04f, 6);
                pintado.Cilindro(b - l * 0.8f + Vector3.up * (0.35f + 0.15f * (k + 1)), b + l * 0.8f + Vector3.up * (0.35f + 0.15f * (k + 1)), 0.03f, 6);
            }
            // O túnel: meio cilindro deitado.
            var tunel = topo + f * 5f;
            const int seg = 10;
            for (var k = 0; k < seg; k++)
            {
                float a0 = Mathf.PI * k / seg, a1 = Mathf.PI * (k + 1) / seg;
                Vector3 P(float a, float s) => tunel + l * (Mathf.Cos(a) * 0.55f) + Vector3.up * (Mathf.Sin(a) * 0.55f) + f * s;
                pintado.Quad(P(a0, -2f), P(a1, -2f), P(a1, 2f), P(a0, 2f));
                pintado.Quad(P(a0, 2f), P(a1, 2f), P(a1, -2f), P(a0, -2f));
            }
            // A rampa de equilíbrio e o bebedouro.
            concreto.Caixa(topo + l * 8f + Vector3.up * 0.35f, new Vector3(0.2f, 0.05f, 2.5f), rumo);
            concreto.Caixa(topo - l * 9f + f * 2f + Vector3.up * 0.45f, new Vector3(0.3f, 0.45f, 0.3f), rumo);
            Finalizar("Cachorródromo (cerca)", cerca, matMetal, true);
            Finalizar("Cachorródromo (agility)", pintado, matPintado, true);
            Finalizar("Cachorródromo (concreto)", concreto, matConcreto, true);
        }

        /// <summary>A academia ao ar livre: piso emborrachado, barra fixa, paralelas, banco de abdominal e os degraus de step.</summary>
        void Academia(Vector3 c, float raio, float rumo)
        {
            Piso("Academia (piso)", c, raio, matBorracha);
            var m = new Malha();
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var l = new Vector3(f.z, 0, -f.x);
            var topo = c + Vector3.up * 0.08f;
            // Barra fixa (três alturas).
            for (var k = 0; k < 3; k++)
            {
                var b = topo - f * 5f + l * (k * 2f - 2f);
                var alto = 1.9f + k * 0.3f;
                m.Cilindro(b - l * 0.9f, b - l * 0.9f + Vector3.up * alto, 0.05f, 8);
                m.Cilindro(b + l * 0.9f, b + l * 0.9f + Vector3.up * alto, 0.05f, 8);
                m.Cilindro(b - l * 0.9f + Vector3.up * alto, b + l * 0.9f + Vector3.up * alto, 0.03f, 8);
            }
            // Paralelas.
            var p = topo + f * 4f;
            foreach (var s in new[] { -0.3f, 0.3f })
            {
                m.Cilindro(p + l * s - f * 1.2f + Vector3.up * 1.1f, p + l * s + f * 1.2f + Vector3.up * 1.1f, 0.03f, 8);
                foreach (var t in new[] { -1.1f, 1.1f }) m.Cilindro(p + l * s + f * t, p + l * s + f * t + Vector3.up * 1.1f, 0.04f, 6);
            }
            // Banco de abdominal (inclinado) e os steps.
            m.Caixa(topo + l * 5f + Vector3.up * 0.45f, new Vector3(0.3f, 0.05f, 0.9f), rumo);
            for (var k = 0; k < 3; k++) m.Caixa(topo - l * 5f + f * (k * 1.3f - 1.3f) + Vector3.up * (0.1f + k * 0.1f), new Vector3(0.45f, 0.1f + k * 0.1f, 0.45f), rumo);
            Finalizar("Academia (aparelhos)", m, matPintado, true);
        }

        /// <summary>O lago: o espelho d'água no fundo rebaixado (o relevo já afunda), com a margem de pedras.</summary>
        void Lago(Vector3 c, float raio)
        {
            var nivel = CidadePittsburg.AlturaRuas + 0.05f + 0.12f;
            var m = new Malha();
            const int lados = 48;
            var centro = new Vector3(c.x, nivel, c.z);
            for (var k = 0; k < lados; k++)
            {
                float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                // A margem ondulada (não é um círculo perfeito).
                float r0 = raio * (0.85f + 0.08f * Mathf.Sin(a0 * 3) + 0.05f * Mathf.Cos(a0 * 5));
                float r1 = raio * (0.85f + 0.08f * Mathf.Sin(a1 * 3) + 0.05f * Mathf.Cos(a1 * 5));
                m.Tri(centro, centro + new Vector3(Mathf.Sin(a1) * r1, 0, Mathf.Cos(a1) * r1), centro + new Vector3(Mathf.Sin(a0) * r0, 0, Mathf.Cos(a0) * r0));
            }
            var agua = Finalizar("Lago", m, matAgua, false);
            if (agua) agua.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>O mirante no topo do morro: a pracinha, o guarda-corpo em volta e quatro bancos de frente para fora.</summary>
        void Mirante(Vector3 c, float raio)
        {
            Piso("Mirante (piso)", c, raio, matConcreto);
            var madeira = new Malha();
            var concreto = new Malha();
            var guarda = new Malha();
            for (var k = 0; k < 4; k++)
            {
                var a = k * Mathf.PI / 2 + Mathf.PI / 4;
                var p = c + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (raio - 2.5f) + Vector3.up * 0.08f;
                Banco(madeira, concreto, p, a);
            }
            const int lados = 32;
            for (var k = 0; k < lados; k++)
            {
                float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                var p0 = c + new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0)) * (raio - 0.3f) + Vector3.up * 0.08f;
                var p1 = c + new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * (raio - 0.3f) + Vector3.up * 0.08f;
                guarda.Cilindro(p0 + Vector3.up, p1 + Vector3.up, 0.035f, 6);
                if (k % 2 == 0) guarda.Cilindro(p0, p0 + Vector3.up, 0.03f, 6);
            }
            Finalizar("Mirante (bancos)", madeira, matMadeira, true);
            Finalizar("Mirante (pés)", concreto, matConcreto, true);
            Finalizar("Mirante (guarda-corpo)", guarda, matMetal, false);
        }
    }
}
