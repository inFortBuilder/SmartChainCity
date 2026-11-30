// Quarteirão de teste (ADR-0017): monta, a partir do JSON exportado do modelo da cidade, o chão, as ruas, os
// lotes (gramado), prédios simples nos lotes e a Casa T1 (GLB carregado em tempo de execução pelo glTFast).
//
// PREMISSAS: o chão do quarteirão é o da calçada (y = 0) e o asfalto fica 2 cm acima, para não brigar com ele;
// os prédios ocupam o lote encolhido para 62% (o recuo), com a altura pela zona; a casa vai no lote residencial
// mais perto de (20, 20) m do cruzamento, 30% maior (como no mapa web), virada para a rua mais perto.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace SmartChainCity.Quarteirao
{
    public class Quarteirao : MonoBehaviour
    {
        [Tooltip("Arquivo em StreamingAssets gerado por tools/scc-builder/bin/unity-block.js.")]
        public string arquivo = "Quarteirao/quarteirao.json";

        [Tooltip("GLB da casa, relativo à pasta do projeto Unity (fica em .local/, fora do git).")]
        public string casaGlb = "../../.local/imoveis/house-t1/house-t1-unity.glb";

        public float escalaCasa = 1.3f;

        /// <summary>Os dados lidos (null até carregar).</summary>
        public Dados Dados { get; private set; }

        /// <summary>Pronto: chão, ruas e prédios montados (a casa pode chegar depois).</summary>
        public bool Pronto { get; private set; }

        public Transform Casa { get; private set; }
        public string Erro { get; private set; }

        readonly List<GameObject> partes = new List<GameObject>();

        IEnumerator Start()
        {
            var url = Path.Combine(Application.streamingAssetsPath, arquivo);
            if (!url.Contains("://")) url = "file://" + url;
            using (var req = UnityWebRequest.Get(url))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Erro = $"Sem o quarteirão em {url}: rode tools/scc-builder/bin/unity-block.js ({req.error})";
                    Debug.LogWarning(Erro);
                    yield break;
                }
                Dados = JsonUtility.FromJson<Dados>(req.downloadHandler.text);
            }
            Montar();
            Pronto = true;
            yield return CarregarCasa();
        }

        static Material NovoMaterial(Color cor, float suavidade = 0.2f)
        {
            // O material padrão do pipeline em uso (URP/Lit): Shader.Find pode voltar null num build.
            var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial);
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suavidade);
            return m;
        }

        GameObject Peca(string nome, Mesh malha, Material mat, bool colisor)
        {
            var go = new GameObject(nome);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = malha;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            if (colisor) go.AddComponent<MeshCollider>().sharedMesh = malha;
            partes.Add(go);
            return go;
        }

        void Montar()
        {
            var d = Dados;
            // Chão: a calçada, um quadrado do tamanho do recorte (com sobra).
            var chao = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chao.name = "Chao";
            chao.transform.SetParent(transform, false);
            chao.transform.localScale = new Vector3(d.raio * 2 + 80, 0.2f, d.raio * 2 + 80);
            chao.transform.localPosition = new Vector3(0, -0.1f, 0);
            chao.GetComponent<MeshRenderer>().sharedMaterial = NovoMaterial(new Color(0.62f, 0.61f, 0.58f), 0.1f);
            partes.Add(chao);

            // Ruas: o asfalto do modelo, 2 cm acima do chão.
            if (d.ruas != null && d.ruas.idx.Length > 0)
            {
                var m = MalhaDe(d.ruas, -d.chao + 0.02f);
                Peca("Ruas", m, NovoMaterial(new Color(0.16f, 0.16f, 0.17f), 0.35f), true);
            }
            // Faixas: a linha amarela do meio em cada trecho do grafo.
            if (d.grafo?.trechos != null) Peca("LinhaDoMeio", LinhasDoMeio(d.grafo.trechos, 0.035f), NovoMaterial(new Color(0.95f, 0.78f, 0.1f), 0.4f), false);

            // Lotes: gramado, e um prédio simples em cada um (menos o da casa).
            var gramado = NovoMaterial(new Color(0.27f, 0.42f, 0.2f), 0.05f);
            var paleta = new[]
            {
                new Color(0.82f, 0.78f, 0.7f), new Color(0.66f, 0.55f, 0.45f), new Color(0.75f, 0.73f, 0.72f),
                new Color(0.55f, 0.58f, 0.62f), new Color(0.86f, 0.84f, 0.8f), new Color(0.6f, 0.45f, 0.38f),
            };
            var mats = new Material[paleta.Length];
            for (var i = 0; i < paleta.Length; i++) mats[i] = NovoMaterial(paleta[i], 0.15f);
            var loteCasa = LoteDaCasa();
            foreach (var lote in d.lotes)
            {
                var pts = Pontos(lote.points);
                Peca($"Lote {lote.id}", Poligono(pts, 0.01f), gramado, false);
                if (lote == loteCasa) continue;
                var h = AlturaDoPredio(lote);
                Peca($"Predio {lote.id}", Prisma(Encolher(pts, 0.62f), 0.01f, h), mats[Mathf.Abs(lote.id) % mats.Length], true);
            }
            _loteCasa = loteCasa;
        }

        Lote _loteCasa;

        Lote LoteDaCasa()
        {
            Lote melhor = null;
            var alvo = new Vector2(20, 20);
            var dmin = float.MaxValue;
            foreach (var l in Dados.lotes)
            {
                if (l.zone != 0 || l.area < 250 || l.area > 2500) continue;
                var c = Centro(Pontos(l.points));
                var dist = Vector2.Distance(c, alvo);
                if (dist < dmin) { dmin = dist; melhor = l; }
            }
            return melhor;
        }

        static float AlturaDoPredio(Lote lote)
        {
            // Sorteio fixo pelo número do lote: a mesma cidade toda vez.
            var r = Mathf.Abs(Mathf.Sin(lote.id * 12.9898f) * 43758.5453f) % 1f;
            return lote.zone switch
            {
                2 => 40f + r * 60f,
                1 => 12f + r * 24f,
                _ => 6f + r * 6f,
            };
        }

        IEnumerator CarregarCasa()
        {
            if (_loteCasa == null) yield break;
            var caminho = Path.GetFullPath(Path.Combine(Application.dataPath, "..", casaGlb));
            if (!File.Exists(caminho))
            {
                Debug.LogWarning($"Sem a casa em {caminho} (fica em .local/, fora do git): o lote fica só com o gramado.");
                yield break;
            }
            var gltf = new GLTFast.GltfImport();
            var tarefa = gltf.Load(new System.Uri(caminho));
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result)
            {
                Debug.LogWarning($"A casa não carregou: {caminho}");
                yield break;
            }
            var casa = new GameObject("CasaT1");
            casa.transform.SetParent(transform, false);
            var inst = gltf.InstantiateMainSceneAsync(casa.transform);
            while (!inst.IsCompleted) yield return null;
            var pts = Pontos(_loteCasa.points);
            var c = Centro(pts);
            // De frente (o +z do modelo) para a rua mais perto do centro do lote.
            var rua = RuaMaisPerto(c);
            var frente = rua - c;
            casa.transform.localPosition = new Vector3(c.x, 0f, c.y);
            casa.transform.localRotation = Quaternion.LookRotation(new Vector3(frente.x, 0, frente.y));
            casa.transform.localScale = Vector3.one * escalaCasa;
            // A casa segura o avatar: colisor em cada malha.
            foreach (var mf in casa.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            Casa = casa.transform;
        }

        Vector2 RuaMaisPerto(Vector2 p)
        {
            var melhor = p;
            var dmin = float.MaxValue;
            foreach (var t in Dados.grafo.trechos)
                for (var i = 0; i + 1 < t.points.Length; i += 2)
                {
                    var q = new Vector2(t.points[i], t.points[i + 1]);
                    var dist = Vector2.Distance(p, q);
                    if (dist < dmin) { dmin = dist; melhor = q; }
                }
            return melhor;
        }

        // ------------------------------------------------------------ malhas

        static Mesh MalhaDe(Malha m, float dy)
        {
            var v = new Vector3[m.pos.Length / 3];
            for (var i = 0; i < v.Length; i++) v[i] = new Vector3(m.pos[i * 3], m.pos[i * 3 + 1] + dy, m.pos[i * 3 + 2]);
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetTriangles(m.idx, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Uma fita de 15 cm ao longo da linha do meio de cada trecho.</summary>
        static Mesh LinhasDoMeio(Trecho[] trechos, float y)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            foreach (var tr in trechos)
            {
                var n = tr.points.Length / 2;
                for (var i = 0; i + 1 < n; i++)
                {
                    var a = new Vector3(tr.points[i * 2], y, tr.points[i * 2 + 1]);
                    var b = new Vector3(tr.points[i * 2 + 2], y, tr.points[i * 2 + 3]);
                    var dir = (b - a).normalized;
                    var lado = new Vector3(dir.z, 0, -dir.x) * 0.075f;
                    var k = v.Count;
                    v.Add(a - lado); v.Add(a + lado); v.Add(b + lado); v.Add(b - lado);
                    // Horário visto de cima: a face fica para cima (o Unity desenha a face no sentido horário).
                    t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
                }
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        public static List<Vector2> Pontos(float[] xz)
        {
            var p = new List<Vector2>(xz.Length / 2);
            for (var i = 0; i + 1 < xz.Length; i += 2) p.Add(new Vector2(xz[i], xz[i + 1]));
            // Sem pontos repetidos seguidos (o polígono de 16 pontos repete os do fim nos lotes simples).
            for (var i = p.Count - 1; i > 0; i--) if ((p[i] - p[i - 1]).sqrMagnitude < 1e-4f) p.RemoveAt(i);
            if (p.Count > 1 && (p[0] - p[p.Count - 1]).sqrMagnitude < 1e-4f) p.RemoveAt(p.Count - 1);
            return p;
        }

        public static Vector2 Centro(List<Vector2> p)
        {
            var c = Vector2.zero;
            foreach (var q in p) c += q;
            return c / Mathf.Max(1, p.Count);
        }

        static List<Vector2> Encolher(List<Vector2> p, float k)
        {
            var c = Centro(p);
            var o = new List<Vector2>(p.Count);
            foreach (var q in p) o.Add(c + (q - c) * k);
            return o;
        }

        /// <summary>Área com sinal no plano (x, z) com z para cima: positiva no sentido anti-horário.</summary>
        static float Area(List<Vector2> p)
        {
            var a = 0f;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].x * p[i].y - p[i].x * p[j].y;
            return a / 2f;
        }

        /// <summary>O polígono no sentido anti-horário (visto de cima, x para a direita e z para cima).</summary>
        static List<Vector2> AntiHorario(List<Vector2> p)
        {
            var o = new List<Vector2>(p);
            if (Area(o) < 0) o.Reverse();
            return o;
        }

        static float Virada(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        static bool DentroTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Virada(a, b, p), d2 = Virada(b, c, p), d3 = Virada(c, a, p);
            return d1 >= 0 && d2 >= 0 && d3 >= 0;
        }

        /// <summary>
        /// Triangulação por orelhas (ear clipping) de um polígono anti-horário. Devolve os triângulos no sentido
        /// horário visto de cima, que é a face para cima no Unity.
        /// </summary>
        static List<int> Triangular(List<Vector2> p)
        {
            var idx = new List<int>();
            var ordem = new List<int>();
            for (var i = 0; i < p.Count; i++) ordem.Add(i);
            var guarda = 0;
            while (ordem.Count > 3 && guarda++ < 2000)
            {
                var achou = false;
                for (var i = 0; i < ordem.Count; i++)
                {
                    int a = ordem[(i + ordem.Count - 1) % ordem.Count], b = ordem[i], c = ordem[(i + 1) % ordem.Count];
                    if (Virada(p[a], p[b], p[c]) <= 0) continue; // vértice côncavo: não é orelha
                    var dentro = false;
                    foreach (var k in ordem)
                    {
                        if (k == a || k == b || k == c) continue;
                        if (DentroTri(p[k], p[a], p[b], p[c])) { dentro = true; break; }
                    }
                    if (dentro) continue;
                    idx.AddRange(new[] { a, c, b });
                    ordem.RemoveAt(i);
                    achou = true;
                    break;
                }
                if (!achou) break; // polígono que se cruza: o resto vai em leque
            }
            for (var i = 1; i + 1 < ordem.Count; i++) idx.AddRange(new[] { ordem[0], ordem[i + 1], ordem[i] });
            return idx;
        }

        static Mesh Poligono(List<Vector2> pontos, float y)
        {
            var p = AntiHorario(pontos);
            var v = new List<Vector3>();
            foreach (var q in p) v.Add(new Vector3(q.x, y, q.y));
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetTriangles(Triangular(p), 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>O polígono extrudado de y0 até y0 + h: tampa em cima e paredes (vértices próprios, para a luz).</summary>
        static Mesh Prisma(List<Vector2> pontos, float y0, float h)
        {
            var p = AntiHorario(pontos);
            var v = new List<Vector3>();
            var t = new List<int>();
            foreach (var q in p) v.Add(new Vector3(q.x, y0 + h, q.y));
            t.AddRange(Triangular(p));
            for (var i = 0; i < p.Count; i++)
            {
                var a = p[i];
                var b = p[(i + 1) % p.Count];
                var k = v.Count;
                // Base de a, base de b, topo de b, topo de a: horário visto de fora (a parede vira para fora).
                v.Add(new Vector3(a.x, y0, a.y)); v.Add(new Vector3(b.x, y0, b.y));
                v.Add(new Vector3(b.x, y0 + h, b.y)); v.Add(new Vector3(a.x, y0 + h, a.y));
                t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            }
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
