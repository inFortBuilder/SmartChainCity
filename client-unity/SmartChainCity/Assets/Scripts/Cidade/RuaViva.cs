// A rua em volta do avatar no street view, como no mapa web: a calçada com o meio-fio, a guia e a sarjeta, as
// faixas de pedestre, os postes e as árvores. Refeita a cada 30 m andados (Calcada.cs, numa thread de fundo), num
// raio de 90 m. A calçada tem colisor: o avatar sobe o meio-fio de 15 cm e anda nela.
//
// PREMISSAS (as da web): calçada #eeeae2, guia #c4c5c2, listras #f4f4f0 5 cm acima do asfalto; poste de metal
// #3b4048 com 6 m e braço de 1,6 m, luminária #f5f0e0 que acende à noite (#ffd58a); árvore com tronco #5b4330 de
// 2,4 m e copa #4f7f38 (icosaedro de 1,6 m, facetado), na escala sorteada de 0,85 a 1,2.
using System.Collections.Generic;
using System.Threading.Tasks;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class RuaViva : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public CicloDia ciclo;

        [Header("Materiais (criados pelo menu SmartChainCity > Montar cena de Pittsburg)")]
        public Material calcada;
        public Material guia;
        public Material listra;
        public Material metal;
        public Material luminaria;
        public Material tronco;
        public Material copa;

        [Header("Árvore de verdade (comprada, fora do git; sem ela, ficam as árvores procedurais)")]
        [Tooltip("O plátano SpeedTree (Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2/Plane_Tree_Green_New.st).")]
        public GameObject arvoreModelo;
        [Tooltip("Altura da árvore na calçada (m), antes da escala sorteada de 0,85 a 1,2. O modelo vem com 18,8 m.")]
        public float arvoreAltura = 10f;

        readonly List<GameObject> arvores = new List<GameObject>();
        float alturaDoModelo = 1f;

        /// <summary>A árvore número i do conjunto reaproveitado (cria quando falta).</summary>
        GameObject Arvore(int i)
        {
            while (arvores.Count <= i)
            {
                var a = Instantiate(arvoreModelo, raiz.transform);
                a.name = $"Arvore {arvores.Count}";
                // O colisor do SpeedTree cobre a copa e prendia a câmera do street view: fica só o tronco (o avatar contorna).
                foreach (var c in a.GetComponentsInChildren<Collider>(true)) Destroy(c);
                var tronco = a.AddComponent<CapsuleCollider>();
                tronco.center = new Vector3(0, 2f, 0);
                tronco.height = 4f;
                tronco.radius = 0.4f;
                arvores.Add(a);
            }
            return arvores[i];
        }

        /// <summary>O que a última montagem achou (para os testes e o HUD).</summary>
        public string Resumo { get; private set; } = "";
        public int Faixas { get; private set; }
        public int Postes { get; private set; }
        public int Arvores { get; private set; }
        public int TriangulosCalcada { get; private set; }

        Task<Resultado> tarefa;
        Vector2 centro = new Vector2(float.NaN, float.NaN);
        GameObject raiz;
        MeshFilter mfCalcada, mfFaixas, mfPostes, mfLuz, mfTroncos, mfCopas;
        MeshCollider colisor;
        bool noite;

        sealed class Resultado
        {
            public Calcada.Grade grade;
            public Calcada.Malha malha;
            public List<Calcada.Faixa> faixas;
            public List<Calcada.Peca> postes, arvores;
            public float ms;
        }

        void Start()
        {
            raiz = new GameObject("Rua em volta do avatar");
            raiz.transform.SetParent(transform, false);
            mfCalcada = Parte("Calcada", new[] { calcada, guia }, true, out colisor);
            mfFaixas = Parte("Faixas", new[] { listra }, false, out _);
            mfPostes = Parte("Postes", new[] { metal }, false, out _);
            mfLuz = Parte("Luminarias", new[] { luminaria }, false, out _);
            mfTroncos = Parte("Troncos", new[] { tronco }, false, out _);
            mfCopas = Parte("Copas", new[] { copa }, false, out _);
            raiz.SetActive(false);
            if (arvoreModelo)
            {
                // A altura do modelo, para a escala: pelos renderers dele, numa cópia de medida.
                var medida = Instantiate(arvoreModelo);
                var rs = medida.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    alturaDoModelo = Mathf.Max(0.1f, b.size.y);
                }
                Destroy(medida);
            }
        }

        MeshFilter Parte(string nome, Material[] mats, bool comColisor, out MeshCollider mc)
        {
            var go = new GameObject(nome);
            go.transform.SetParent(raiz.transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = nome == "Calcada" || nome == "Faixas" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            mc = comColisor ? go.AddComponent<MeshCollider>() : null;
            return mf;
        }

        void Update()
        {
            var ativo = streetView && streetView.Ativo && cidade && cidade.Ruas != null;
            if (raiz.activeSelf != ativo) raiz.SetActive(ativo);
            if (!ativo)
            {
                centro = new Vector2(float.NaN, float.NaN);
                return;
            }
            AcenderLuzes();
            if (etapas != null)
            {
                if (!etapas.MoveNext()) etapas = null;
                return;
            }
            if (tarefa != null)
            {
                if (!tarefa.IsCompleted) return;
                if (tarefa.Exception != null) Debug.LogWarning("[Rua] " + tarefa.Exception.InnerException);
                else Aplicar(tarefa.Result);
                tarefa = null;
            }
            // Refaz quando o avatar se afasta 20 m do centro da última grade.
            var p = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);
            if (!float.IsNaN(centro.x) && (p - centro).magnitude <= Calcada.RefazA) return;
            centro = p;
            var ruas = cidade.Ruas;
            var y = CidadePittsburg.AlturaRuas;
            var c = cidade;
            if (emEtapas)
            {
                etapas = Etapas(p);
                return;
            }
            tarefa = CidadePittsburg.Rodar(() =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var g = Calcada.MontarGrade(ruas.EhRua, p.x, p.y, c.Bloqueado);
                var m = Calcada.MontarMalha(g, y + Calcada.MeioFio, y, ruas.EhRua, c.Bloqueado);
                var f = Calcada.AcharFaixas(g);
                var (postes, arvores) = Calcada.PorMobiliario(g);
                return new Resultado { grade = g, malha = m, faixas = f, postes = postes, arvores = arvores, ms = (float)sw.Elapsed.TotalMilliseconds };
            });
        }

        /// <summary>
        /// No build Web não há thread de fundo: a montagem roda na thread do jogo, uma parte por quadro (a grade, a
        /// malha, as faixas e o mobiliário), em vez de travar um quadro inteiro com tudo.
        /// </summary>
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.NonSerialized] public bool emEtapas = true;
#else
        [System.NonSerialized] public bool emEtapas = false;
#endif
        System.Collections.IEnumerator etapas;

        System.Collections.IEnumerator Etapas(Vector2 p)
        {
            var ruas = cidade.Ruas;
            var y = CidadePittsburg.AlturaRuas;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var maior = 0.0;
            var qual = "";
            var quadros = 0;
            double Marca(string etapa)
            {
                var ms = sw.Elapsed.TotalMilliseconds;
                if (ms > maior)
                {
                    maior = ms;
                    qual = etapa;
                }
                quadros++;
                sw.Restart();
                return ms;
            }
            var total = 0.0;
            // A grade é a parte mais pesada: vai em blocos de 45 linhas (de 360), um bloco por quadro.
            Calcada.Grade g = null;
            foreach (var passo in Calcada.MontarGradeEmPassos(ruas.EhRua, p.x, p.y, cidade.Bloqueado, 45))
            {
                total += Marca("grade");
                g = passo;
                yield return null;
                sw.Restart();
            }
            var m = Calcada.MontarMalha(g, y + Calcada.MeioFio, y, ruas.EhRua, cidade.Bloqueado);
            total += Marca("malha");
            yield return null;
            sw.Restart();
            var f = Calcada.AcharFaixas(g);
            total += Marca("faixas");
            yield return null;
            sw.Restart();
            var (postes, arvores) = Calcada.PorMobiliario(g);
            total += Marca("mobiliário");
            yield return null;
            sw.Restart();
            Aplicar(new Resultado { grade = g, malha = m, faixas = f, postes = postes, arvores = arvores, ms = (float)total });
            Marca("aplicar");
            Debug.Log($"[Rua] em etapas: {quadros} quadros; o mais pesado levou {maior:0} ms ({qual})");
        }

        void AcenderLuzes()
        {
            var agora = ciclo && ciclo.Noite;
            if (agora == noite || !luminaria) return;
            noite = agora;
            if (noite)
            {
                luminaria.EnableKeyword("_EMISSION");
                luminaria.SetColor("_EmissionColor", new Color(1f, 0.835f, 0.54f) * 2.2f);
            }
            else
            {
                luminaria.DisableKeyword("_EMISSION");
                luminaria.SetColor("_EmissionColor", Color.black);
            }
        }

        // ------------------------------------------------------------ do Three.js para o Unity

        /// <summary>
        /// A malha da calçada no Unity: o x troca de sinal e cada triângulo inverte a ordem (o espelho do x vira a
        /// face). As normais vêm prontas, como na web.
        /// </summary>
        static Mesh MalhaDaCalcada(Calcada.Malha m)
        {
            var n0 = m.pos0.Count / 3;
            var n1 = m.pos1.Count / 3;
            var v = new Vector3[n0 + n1];
            var nor = new Vector3[n0 + n1];
            for (var i = 0; i < n0; i++)
            {
                v[i] = new Vector3(-m.pos0[i * 3], m.pos0[i * 3 + 1], m.pos0[i * 3 + 2]);
                nor[i] = new Vector3(-m.nor0[i * 3], m.nor0[i * 3 + 1], m.nor0[i * 3 + 2]);
            }
            for (var i = 0; i < n1; i++)
            {
                v[n0 + i] = new Vector3(-m.pos1[i * 3], m.pos1[i * 3 + 1], m.pos1[i * 3 + 2]);
                nor[n0 + i] = new Vector3(-m.nor1[i * 3], m.nor1[i * 3 + 1], m.nor1[i * 3 + 2]);
            }
            int[] Tris(int ini, int qtd)
            {
                var t = new int[qtd];
                for (var i = 0; i < qtd; i += 3)
                {
                    t[i] = ini + i;
                    t[i + 1] = ini + i + 2;
                    t[i + 2] = ini + i + 1;
                }
                return t;
            }
            // UV pelo mundo, a cada 2,5 m (para uma textura de concreto); na face do meio-fio, x + z e a altura.
            var uv = new Vector2[v.Length];
            for (var i = 0; i < v.Length; i++)
            {
                var parede = Mathf.Abs(nor[i].y) < 0.5f;
                uv[i] = parede ? new Vector2((v[i].x + v[i].z) / 2.5f, v[i].y / 2.5f) : new Vector2(v[i].x / 2.5f, v[i].z / 2.5f);
            }
            var mesh = new Mesh { name = "Calcada", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetNormals(nor);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(Tris(0, n0), 0);
            mesh.SetTriangles(Tris(n0, n1), 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        void Aplicar(Resultado r)
        {
            var y = CidadePittsburg.AlturaRuas;
            Trocar(mfCalcada, MalhaDaCalcada(r.malha));
            colisor.sharedMesh = mfCalcada.sharedMesh;

            // Faixas: listras de 0,5 m (no rumo da travessia) por 3 m (ao longo da rua), a cada 1 m.
            var fx = new Construtor();
            foreach (var f in r.faixas)
            {
                var qtd = Mathf.FloorToInt((f.largura - 0.6f) / (Calcada.Listra + Calcada.Vao));
                var ini = -((qtd - 1) * (Calcada.Listra + Calcada.Vao)) / 2;
                var u = new Vector3(-f.ux, 0, f.uz);
                var a = new Vector3(f.uz, 0, f.ux); // (-uz, ux) no Three.js, com o x espelhado
                for (var i = 0; i < qtd; i++)
                {
                    var o = ini + i * (Calcada.Listra + Calcada.Vao);
                    var c = CidadePittsburg.ParaUnity(f.x, y + 0.05f, f.z) + u * o;
                    fx.Quad(c, u * (Calcada.Listra / 2), a * (Calcada.FaixaFundo / 2));
                }
            }
            Trocar(mfFaixas, fx.Malha("Faixas", false));

            // Postes no meio-fio, com o braço para a rua; árvores no lado de dentro.
            var topo = y + Calcada.MeioFio;
            var postes = new Construtor();
            var luz = new Construtor();
            var H = Calcada.AlturaPoste;
            foreach (var p in r.postes)
            {
                var pe = CidadePittsburg.ParaUnity(p.x, topo, p.z);
                var dir = new Vector3(-Mathf.Sin(p.rumo), 0, Mathf.Cos(p.rumo));
                postes.Cilindro(pe, 0.1f, 0.07f, H, 8);
                postes.Caixa(pe + Vector3.up * (H - 0.1f) + dir * (Calcada.Braco / 2), dir, new Vector3(0.08f, 0.08f, Calcada.Braco));
                luz.Caixa(pe + Vector3.up * (H - 0.2f) + dir * Calcada.Braco, dir, new Vector3(0.28f, 0.12f, 0.55f));
            }
            Trocar(mfPostes, postes.Malha("Postes", false));
            Trocar(mfLuz, luz.Malha("Luminarias", false));
            var troncos = new Construtor();
            var copas = new Construtor();
            var usadas = 0;
            foreach (var t in r.arvores)
            {
                var pe = CidadePittsburg.ParaUnity(t.x, topo, t.z);
                if (arvoreModelo)
                {
                    // O plátano (SpeedTree, com os LODs dele): o mesmo ponto, o mesmo giro (espelhado) e a mesma escala da web.
                    var a = Arvore(usadas++);
                    a.transform.SetPositionAndRotation(pe, Quaternion.Euler(0, -t.h * 360f, 0));
                    a.transform.localScale = Vector3.one * (arvoreAltura / alturaDoModelo * t.escala);
                    a.SetActive(true);
                    continue;
                }
                troncos.Cilindro(pe, 0.18f * t.escala, 0.12f * t.escala, 2.4f * t.escala, 7);
                copas.Icosaedro(pe + Vector3.up * 3.3f * t.escala, 1.6f * t.escala, t.h * Mathf.PI * 2);
            }
            for (var i = usadas; i < arvores.Count; i++) arvores[i].SetActive(false);
            Trocar(mfTroncos, troncos.Malha("Troncos", false));
            Trocar(mfCopas, copas.Malha("Copas", true));

            Faixas = r.faixas.Count;
            Postes = r.postes.Count;
            Arvores = r.arvores.Count;
            TriangulosCalcada = r.malha.Triangulos;
            Resumo = $"calçada {r.grade.calcada} células, {TriangulosCalcada} triângulos · {Faixas} faixas · {Postes} postes · {Arvores} árvores · {r.ms:0} ms";
            Debug.Log("[Rua] " + Resumo);
        }

        static void Trocar(MeshFilter mf, Mesh nova)
        {
            var velha = mf.sharedMesh;
            mf.sharedMesh = nova;
            if (velha) Destroy(velha);
        }

        // ------------------------------------------------------------ peças simples

        /// <summary>Monta uma malha com faces para fora (sentido horário visto de fora, a face da frente no Unity).</summary>
        sealed class Construtor
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<int> t = new List<int>();

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 fora)
            {
                var k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                // A normal Cross(b - a, c - a) tem de apontar para fora.
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), fora) >= 0) t.AddRange(new[] { k, k + 1, k + 2 });
                else t.AddRange(new[] { k, k + 2, k + 1 });
            }

            public void Quad(Vector3 c, Vector3 eu, Vector3 ev)
            {
                Tri(c - eu - ev, c + eu - ev, c + eu + ev, Vector3.up);
                Tri(c - eu - ev, c + eu + ev, c - eu + ev, Vector3.up);
            }

            public void Cilindro(Vector3 pe, float rBase, float rTopo, float h, int lados)
            {
                var topo = pe + Vector3.up * h;
                for (var i = 0; i < lados; i++)
                {
                    float a0 = i * Mathf.PI * 2 / lados, a1 = (i + 1) * Mathf.PI * 2 / lados;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    var fora = (d0 + d1).normalized;
                    Tri(pe + d0 * rBase, pe + d1 * rBase, topo + d1 * rTopo, fora);
                    Tri(pe + d0 * rBase, topo + d1 * rTopo, topo + d0 * rTopo, fora);
                    Tri(topo, topo + d0 * rTopo, topo + d1 * rTopo, Vector3.up);
                }
            }

            public void Caixa(Vector3 centro, Vector3 frente, Vector3 tamanho)
            {
                var f = frente.normalized * tamanho.z / 2;
                var l = Vector3.Cross(Vector3.up, frente.normalized) * tamanho.x / 2;
                var u = Vector3.up * tamanho.y / 2;
                Vector3[] eixos = { f, l, u };
                Vector3[][] outros = { new[] { l, u }, new[] { f, u }, new[] { f, l } };
                for (var e = 0; e < 3; e++)
                foreach (var s in new[] { 1f, -1f })
                {
                    var c = centro + eixos[e] * s;
                    Vector3 a = outros[e][0], b = outros[e][1];
                    Tri(c - a - b, c + a - b, c + a + b, eixos[e] * s);
                    Tri(c - a - b, c + a + b, c - a + b, eixos[e] * s);
                }
            }

            /// <summary>Icosaedro subdividido uma vez (80 faces), facetado, como o IcosahedronGeometry(r, 1).</summary>
            public void Icosaedro(Vector3 c, float r, float giro)
            {
                var p = (1 + Mathf.Sqrt(5)) / 2;
                Vector3[] b =
                {
                    new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                    new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                    new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
                };
                int[] f =
                {
                    0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                    3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
                };
                var rot = Quaternion.Euler(0, giro * Mathf.Rad2Deg, 0);
                Vector3 P(Vector3 q) => c + rot * (q.normalized * r);
                for (var i = 0; i < f.Length; i += 3)
                {
                    Vector3 a = b[f[i]], bb = b[f[i + 1]], cc = b[f[i + 2]];
                    Vector3 ab = (a + bb) / 2, bc = (bb + cc) / 2, ca = (cc + a) / 2;
                    foreach (var (x, y, z) in new[] { (a, ab, ca), (ab, bb, bc), (ca, bc, cc), (ab, bc, ca) })
                    {
                        Vector3 pa = P(x), pb = P(y), pc = P(z);
                        Tri(pa, pb, pc, (pa + pb + pc) / 3 - c);
                    }
                }
            }

            public Mesh Malha(string nome, bool facetada)
            {
                var m = new Mesh { name = nome, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v);
                m.SetTriangles(t, 0);
                m.RecalculateNormals(); // vértices próprios por triângulo: fica facetado, como o flatShading da web
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
