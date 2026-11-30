// A cidade de Pittsburg no Unity, com os mesmos dados do mapa web (docs/proposta-cidade-realista/pittsburg.js):
// o modelo da cidade (cidade.glb, com as camadas ground, land, water, rail e roads), os lotes (lotes.bin), as
// rotatórias dos finais de rua (rotatorias.json) e o Centro Administrativo (civico.json e os LODs do prédio).
//
// Os dados ficam em .local/cidades/pittsburg (fora do git), gerados pelo tools/scc-builder. No Editor, são lidos de
// lá direto; num build, de StreamingAssets/Pittsburg.
//
// PREMISSAS (as mesmas do mapa web):
// - eixos: o glTFast troca o sinal do x ao passar do glTF (mão direita) para o Unity (mão esquerda). Os dados em
//   JSON e binário vêm nas coordenadas do Three.js, então o ponto (x, z) do Three.js fica em (-x, z) no Unity;
// - os lotes ficam em y = 3 m, acima das ruas (1,25 m), como no mapa;
// - o Centro Administrativo fica no centro do civico.json, em y = 3 m, girado pelo ângulo do civico.json
//   (rotation.y = -ângulo no Three.js vira +ângulo no Unity, por causa do espelho do x);
// - cores dos lotes: à venda #8ddc0e, bairro fechado #aab2bd, Prefeitura #facc15, ocupado pela cor da zona.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class CidadePittsburg : MonoBehaviour
    {
        [Tooltip("Pasta da cidade, relativa à pasta do projeto Unity (no Editor). Num build: StreamingAssets/Pittsburg.")]
        public string pasta = "../../.local/cidades/pittsburg";

        public string nome = "Pittsburg, Califórnia";
        public string prefixoLote = "PIT";

        [Header("Materiais (criados pelo menu SmartChainCity > Montar cena de Pittsburg)")]
        public Material materialLinhas;
        public Material materialPreenchimento;
        public Material materialAnel;
        public Material materialGrama;
        public Material materialTronco;
        public Material materialFolha;

        public const float AlturaLotes = 3f;
        public const float AlturaRuas = 1.25f;
        public const int Pontos = 16;
        const float CelulaGrade = 150f;

        // ------------------------------------------------------------ estado lido
        public bool Pronto { get; private set; }
        public string Erro { get; private set; }
        public string Etapa { get; private set; } = "Carregando a cidade...";
        public Resumo ResumoCidade { get; private set; }
        public Lotes LotesInfo { get; private set; }
        public Civico CivicoInfo { get; private set; }
        public int TotalLotes { get; private set; }
        public Vector3 Centro { get; private set; }
        public int Rotatorias { get; private set; }

        /// <summary>As camadas do modelo (ground, land, water, rail, roads) e os lotes, para ligar e desligar.</summary>
        public readonly Dictionary<string, GameObject> Camadas = new Dictionary<string, GameObject>();

        public Transform PredioCivico { get; private set; }

        /// <summary>O índice das ruas para o street view (null até ficar pronto, logo depois do modelo).</summary>
        public RuasIndice Ruas { get; private set; }

        readonly List<(float x, float z, float R, float r)> rotatoriasWeb = new List<(float, float, float, float)>();

        float[] poligonos;
        float[] areas;
        byte[] zonas;
        byte[] vazios;
        ushort[] bairros;
        HashSet<int> lotesCivicos = new HashSet<int>();
        readonly Dictionary<long, List<int>> grade = new Dictionary<long, List<int>>();
        GameObject grupoLotes;

        static readonly Color CorVenda = Hex(0x8ddc0e), CorFechado = Hex(0xaab2bd), CorCivico = Hex(0xfacc15);
        static readonly Color[] CorZona = { Hex(0x60a5fa), Hex(0xf59e0b), Hex(0xf472b6) };

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>Do Three.js (x, z) para o Unity.</summary>
        public static Vector3 ParaUnity(float x, float y, float z) => new Vector3(-x, y, z);

        /// <summary>Do Unity para o Three.js (x, z).</summary>
        public static Vector2 ParaWeb(Vector3 p) => new Vector2(-p.x, p.z);

        string Caminho(string arquivo)
        {
            var noProjeto = Path.GetFullPath(Path.Combine(Application.dataPath, "..", pasta, arquivo));
            if (File.Exists(noProjeto) || Directory.Exists(Path.GetDirectoryName(noProjeto) ?? "")) return noProjeto;
            return Path.Combine(Application.streamingAssetsPath, "Pittsburg", arquivo);
        }

        IEnumerator Start()
        {
            var t0 = Time.realtimeSinceStartup;
            // 1) Os JSON pequenos e o binário dos lotes.
            Etapa = "Lendo os lotes...";
            var leitura = Task.Run(LerDados);
            while (!leitura.IsCompleted) yield return null;
            if (leitura.Exception != null)
            {
                Falhar($"Sem os dados da cidade em {Caminho("")}: gere com o tools/scc-builder ({leitura.Exception.InnerException?.Message})");
                yield break;
            }

            // 2) O modelo da cidade (camadas).
            Etapa = "Carregando o modelo da cidade...";
            var gltf = new GLTFast.GltfImport();
            var carga = gltf.Load(new Uri(Caminho("cidade.glb")));
            while (!carga.IsCompleted) yield return null;
            if (!carga.Result)
            {
                Falhar($"O cidade.glb não carregou ({Caminho("cidade.glb")}).");
                yield break;
            }
            var modelo = new GameObject("Modelo da cidade");
            modelo.transform.SetParent(transform, false);
            // O cidade.glb não marca a cena principal: vale a primeira.
            var inst = gltf.SceneCount > 0 ? gltf.InstantiateSceneAsync(modelo.transform, 0) : gltf.InstantiateMainSceneAsync(modelo.transform);
            while (!inst.IsCompleted) yield return null;
            foreach (Transform t in modelo.GetComponentsInChildren<Transform>(true))
                if (t.GetComponent<MeshRenderer>() && !Camadas.ContainsKey(t.name)) Camadas[t.name] = t.gameObject;
            foreach (var mf in modelo.GetComponentsInChildren<MeshFilter>()) ViradoParaCima(mf);
            foreach (var r in modelo.GetComponentsInChildren<MeshRenderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }

            // 3) Lotes, rotatórias e o Centro Administrativo.
            Etapa = "Montando os lotes...";
            yield return null;
            MontarLotes();
            Etapa = "Montando as rotatórias...";
            yield return null;
            MontarRotatorias();
            Pronto = true;
            StartCoroutine(MontarIndiceDasRuas());
            Etapa = null;
            Debug.Log($"[Pittsburg] {TotalLotes} lotes, {Rotatorias} rotatórias, camadas: {string.Join(", ", Camadas.Keys)} em {Time.realtimeSinceStartup - t0:0.0} s");
            yield return CarregarCivico();
        }

        /// <summary>
        /// As camadas do modelo são planas, mas parte dos triângulos vem virada para baixo (o mapa web desenha os dois
        /// lados). Aqui cada triângulo fica com a face para cima, e a luz bate certo.
        /// </summary>
        static void ViradoParaCima(MeshFilter mf)
        {
            var m = mf.sharedMesh;
            if (!m) return;
            if (!m.isReadable)
            {
                Debug.LogWarning($"[Pittsburg] {mf.name}: malha sem leitura, ficam as faces como vieram");
                return;
            }
            var v = m.vertices;
            var virados = 0;
            for (var s = 0; s < m.subMeshCount; s++)
            {
                var idx = m.GetIndices(s);
                for (var i = 0; i + 2 < idx.Length; i += 3)
                {
                    // A face da frente no Unity tem a normal Cross(b - a, c - a).
                    if (Vector3.Cross(v[idx[i + 1]] - v[idx[i]], v[idx[i + 2]] - v[idx[i]]).y >= 0) continue;
                    (idx[i + 1], idx[i + 2]) = (idx[i + 2], idx[i + 1]);
                    virados++;
                }
                if (virados > 0) m.SetIndices(idx, MeshTopology.Triangles, s);
            }
            if (virados == 0) return;
            m.RecalculateNormals();
            Debug.Log($"[Pittsburg] {mf.name}: {virados} triângulos virados para cima");
        }

        void Falhar(string msg)
        {
            Erro = msg;
            Etapa = null;
            Debug.LogWarning("[Pittsburg] " + msg);
        }

        // ------------------------------------------------------------ dados

        void LerDados()
        {
            ResumoCidade = JsonUtility.FromJson<Predios>(File.ReadAllText(Caminho("predios.json"))).resumo;
            LotesInfo = JsonUtility.FromJson<Lotes>(File.ReadAllText(Caminho("lotes.json")));
            var civico = Caminho("civico.json");
            if (File.Exists(civico)) CivicoInfo = JsonUtility.FromJson<Civico>(File.ReadAllText(civico));
            if (CivicoInfo?.lotes != null) lotesCivicos = new HashSet<int>(CivicoInfo.lotes);
            var c = ResumoCidade?.centro;
            Centro = c != null && c.Length == 2 ? ParaUnity(c[0], 0, c[1]) : Vector3.zero;

            // lotes.bin: polígonos (N × 16 × 2 Float32), áreas (Float32), zonas (Uint8), vazio (Uint8), bairro (Uint16).
            var bin = File.ReadAllBytes(Caminho("lotes.bin"));
            var n = LotesInfo.resumo.total;
            var p = LotesInfo.pontos > 0 ? LotesInfo.pontos : Pontos;
            if (p != Pontos) throw new Exception($"lotes.bin com {p} pontos por lote (esperado {Pontos})");
            var o = 0;
            poligonos = new float[n * p * 2];
            Buffer.BlockCopy(bin, o, poligonos, 0, poligonos.Length * 4);
            o += poligonos.Length * 4;
            areas = new float[n];
            Buffer.BlockCopy(bin, o, areas, 0, n * 4);
            o += n * 4;
            zonas = new byte[n];
            Buffer.BlockCopy(bin, o, zonas, 0, n);
            o += n;
            vazios = new byte[n];
            Buffer.BlockCopy(bin, o, vazios, 0, n);
            o += n;
            bairros = new ushort[n];
            if (bin.Length >= o + n * 2) Buffer.BlockCopy(bin, o, bairros, 0, n * 2);
            TotalLotes = n;
            for (var i = 0; i < n; i++)
            {
                var cx = 0f;
                var cz = 0f;
                for (var k = 0; k < p; k++)
                {
                    cx += poligonos[(i * p + k) * 2] / p;
                    cz += poligonos[(i * p + k) * 2 + 1] / p;
                }
                var chave = Chave(Mathf.FloorToInt(cx / CelulaGrade), Mathf.FloorToInt(cz / CelulaGrade));
                if (!grade.TryGetValue(chave, out var lista)) grade[chave] = lista = new List<int>();
                lista.Add(i);
            }
        }

        static long Chave(int gx, int gz) => ((long)gx << 32) ^ (uint)gz;

        public int AbertosNoInicio => LotesInfo?.liberacao != null && LotesInfo.liberacao.abertos_no_inicio > 0 ? LotesInfo.liberacao.abertos_no_inicio : int.MaxValue;
        public bool Aberto(int i) => bairros[i] < AbertosNoInicio;
        public bool EhCivico(int i) => lotesCivicos.Contains(i);
        public bool Vazio(int i) => !EhCivico(i) && vazios[i] == 1;
        public float Area(int i) => areas[i];
        public int ZonaDoLote(int i) => zonas[i];
        public int Bairro(int i) => bairros[i];
        public string Codigo(int i) => $"{prefixoLote}-{i + 1:000000}";

        public Color CorDoLote(int i) => EhCivico(i) ? CorCivico : Vazio(i) ? (Aberto(i) ? CorVenda : CorFechado) : CorZona[Mathf.Clamp(zonas[i], 0, 2)];

        /// <summary>O centro do lote, no Unity.</summary>
        public Vector3 CentroDoLote(int i)
        {
            var c = Vector2.zero;
            for (var k = 0; k < Pontos; k++) c += new Vector2(poligonos[(i * Pontos + k) * 2], poligonos[(i * Pontos + k) * 2 + 1]);
            c /= Pontos;
            return ParaUnity(c.x, AlturaLotes, c.y);
        }

        /// <summary>O contorno do lote no Unity (16 pontos), um pouco acima dos lotes.</summary>
        public Vector3[] Contorno(int i, float acima = 0.15f)
        {
            var p = new Vector3[Pontos];
            for (var k = 0; k < Pontos; k++) p[k] = ParaUnity(poligonos[(i * Pontos + k) * 2], AlturaLotes + acima, poligonos[(i * Pontos + k) * 2 + 1]);
            return p;
        }

        /// <summary>O lote no ponto do Unity (o x, z), ou -1.</summary>
        public int LoteEm(Vector3 p)
        {
            if (poligonos == null) return -1;
            var w = ParaWeb(p);
            // A grade guarda cada lote pela célula do centro: olha a célula e as 8 em volta.
            int gx = Mathf.FloorToInt(w.x / CelulaGrade), gz = Mathf.FloorToInt(w.y / CelulaGrade);
            for (var a = -1; a <= 1; a++)
            for (var b = -1; b <= 1; b++)
            {
                if (!grade.TryGetValue(Chave(gx + a, gz + b), out var lista)) continue;
                foreach (var i in lista)
                    if (Dentro(i, w.x, w.y)) return i;
            }
            return -1;
        }

        bool Dentro(int i, float x, float z)
        {
            var dentro = false;
            for (int k = 0, j = Pontos - 1; k < Pontos; j = k++)
            {
                float xi = poligonos[(i * Pontos + k) * 2], zi = poligonos[(i * Pontos + k) * 2 + 1];
                float xj = poligonos[(i * Pontos + j) * 2], zj = poligonos[(i * Pontos + j) * 2 + 1];
                if ((zi > z) != (zj > z) && x < (xj - xi) * (z - zi) / (zj - zi) + xi) dentro = !dentro;
            }
            return dentro;
        }

        // ------------------------------------------------------------ lotes

        /// <summary>
        /// Os lotes em malhas de até ~60 mil vértices: o contorno de todos (linhas com a cor do lote) e o
        /// preenchimento dos que estão à venda e dos da Prefeitura, como no mapa web.
        /// </summary>
        void MontarLotes()
        {
            grupoLotes = new GameObject("Lotes");
            grupoLotes.transform.SetParent(transform, false);
            Camadas["lotes"] = grupoLotes;
            const int porMalha = 3800; // 3800 × 16 = 60.800 vértices
            for (var ini = 0; ini < TotalLotes; ini += porMalha)
            {
                var fim = Mathf.Min(TotalLotes, ini + porMalha);
                var v = new Vector3[(fim - ini) * Pontos];
                var cor = new Color32[v.Length];
                var linhas = new List<int>(v.Length * 2);
                var tris = new List<int>();
                for (var i = ini; i < fim; i++)
                {
                    var c = (Color32)CorDoLote(i);
                    var baseV = (i - ini) * Pontos;
                    for (var k = 0; k < Pontos; k++)
                    {
                        v[baseV + k] = ParaUnity(poligonos[(i * Pontos + k) * 2], AlturaLotes, poligonos[(i * Pontos + k) * 2 + 1]);
                        cor[baseV + k] = c;
                        linhas.Add(baseV + k);
                        linhas.Add(baseV + (k + 1) % Pontos);
                    }
                    if ((Vazio(i) && Aberto(i)) || EhCivico(i))
                        // Leque dos dois lados: o polígono pode vir em qualquer sentido.
                        for (var k = 2; k < Pontos; k++) tris.AddRange(new[] { baseV, baseV + k - 1, baseV + k, baseV, baseV + k, baseV + k - 1 });
                }
                var m = new Mesh { name = $"Lotes {ini}", indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v);
                m.SetColors(cor);
                m.subMeshCount = 2;
                m.SetIndices(linhas, MeshTopology.Lines, 0);
                m.SetIndices(tris, MeshTopology.Triangles, 1);
                m.RecalculateBounds();
                var go = new GameObject(m.name);
                go.transform.SetParent(grupoLotes.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { materialLinhas, materialPreenchimento };
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        // ------------------------------------------------------------ rotatórias

        [Serializable]
        class Rotatoria
        {
            public float x, z, h, w, R, r;
        }

        [Serializable]
        class ListaRotatorias
        {
            public Rotatoria[] rotatorias;
        }

        /// <summary>
        /// Cada rotatória: o anel de asfalto (do raio da ilha ao raio externo), a ilha com grama e 3 coqueiros, como em
        /// docs/proposta-cidade-realista/rotatorias.js. Tudo junto em poucas malhas.
        /// </summary>
        void MontarRotatorias()
        {
            var arq = Caminho("rotatorias.json");
            if (!File.Exists(arq)) return;
            var lista = JsonUtility.FromJson<ListaRotatorias>(File.ReadAllText(arq))?.rotatorias;
            if (lista == null) return;
            Rotatorias = lista.Length;
            foreach (var rb in lista) rotatoriasWeb.Add((rb.x, rb.z, rb.R, rb.r));
            var grupo = new GameObject("Rotatorias");
            grupo.transform.SetParent(transform, false);
            Camadas["rotatorias"] = grupo;
            var anel = new MalhaJunta("Anel", materialAnel, grupo.transform);
            var grama = new MalhaJunta("Ilha", materialGrama, grupo.transform);
            var tronco = new MalhaJunta("Troncos", materialTronco, grupo.transform);
            var folha = new MalhaJunta("Folhas", materialFolha, grupo.transform);
            const int lados = 32;
            foreach (var rb in lista)
            {
                var c = ParaUnity(rb.x, AlturaRuas + 0.02f, rb.z);
                // Anel: coroa entre r e R, logo acima da rua.
                var k0 = anel.Base;
                for (var k = 0; k < lados; k++)
                {
                    var a = k * Mathf.PI * 2 / lados;
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    anel.V(c + d * rb.R);
                    anel.V(c + d * rb.r);
                }
                for (var k = 0; k < lados; k++)
                {
                    int a0 = k0 + k * 2, a1 = k0 + ((k + 1) % lados) * 2;
                    anel.T(a0, a0 + 1, a1 + 1);
                    anel.T(a0, a1 + 1, a1);
                }
                // Ilha: disco de grama 20 cm acima, com a borda (o meio-fio).
                var top = c + Vector3.up * 0.2f;
                var g0 = grama.Base;
                grama.V(top);
                for (var k = 0; k < lados; k++)
                {
                    var a = k * Mathf.PI * 2 / lados;
                    grama.V(top + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rb.r);
                }
                for (var k = 0; k < lados; k++) grama.T(g0, g0 + 1 + (k + 1) % lados, g0 + 1 + k);
                var b0 = grama.Base;
                for (var k = 0; k < lados; k++)
                {
                    var a = k * Mathf.PI * 2 / lados;
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rb.r;
                    grama.V(c + d);
                    grama.V(top + d);
                }
                for (var k = 0; k < lados; k++)
                {
                    int a0 = b0 + k * 2, a1 = b0 + ((k + 1) % lados) * 2;
                    grama.T(a0, a0 + 1, a1 + 1);
                    grama.T(a0, a1 + 1, a1);
                }
                // Três coqueiros, a 40% do raio da ilha, com alturas sorteadas pela posição.
                for (var q = 0; q < 3; q++)
                {
                    var a = rb.h + q * Mathf.PI * 2 / 3;
                    var pe = top + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rb.r * 0.4f;
                    var alt = 5.5f + Mathf.Abs(Mathf.Sin(rb.x * 0.13f + q * 7.1f)) * 2.5f;
                    Coqueiro(tronco, folha, pe, alt, a);
                }
            }
            anel.Fechar(false);
            grama.Fechar(true);
            tronco.Fechar(true);
            folha.Fechar(true);
        }

        static void Coqueiro(MalhaJunta tronco, MalhaJunta folha, Vector3 pe, float alt, float giro)
        {
            const int lados = 6;
            var topo = pe + new Vector3(0.35f, alt, 0.2f); // levemente torto
            var t0 = tronco.Base;
            for (var k = 0; k < lados; k++)
            {
                var a = k * Mathf.PI * 2 / lados;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                tronco.V(pe + d * 0.22f);
                tronco.V(topo + d * 0.14f);
            }
            for (var k = 0; k < lados; k++)
            {
                int a0 = t0 + k * 2, a1 = t0 + ((k + 1) % lados) * 2;
                tronco.T(a0, a0 + 1, a1 + 1);
                tronco.T(a0, a1 + 1, a1);
            }
            // Sete folhas: losangos que saem do topo e caem para fora.
            for (var f = 0; f < 7; f++)
            {
                var a = giro + f * Mathf.PI * 2 / 7;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var lado = new Vector3(-d.z, 0, d.x) * 0.45f;
                var meio = topo + d * 1.6f + Vector3.up * 0.25f;
                var ponta = topo + d * 3.1f - Vector3.up * 1.1f;
                var i0 = folha.Base;
                folha.V(topo);
                folha.V(meio + lado);
                folha.V(ponta);
                folha.V(meio - lado);
                folha.T(i0, i0 + 1, i0 + 2);
                folha.T(i0, i0 + 2, i0 + 3);
                // As duas faces: a folha é fina.
                folha.T(i0, i0 + 2, i0 + 1);
                folha.T(i0, i0 + 3, i0 + 2);
            }
        }

        /// <summary>Uma malha montada aos poucos, que vira um GameObject no fim.</summary>
        class MalhaJunta
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<int> t = new List<int>();
            readonly string nome;
            readonly Material mat;
            readonly Transform pai;

            public MalhaJunta(string nome, Material mat, Transform pai)
            {
                this.nome = nome;
                this.mat = mat;
                this.pai = pai;
            }

            public int Base => v.Count;
            public void V(Vector3 p) => v.Add(p);
            public void T(int a, int b, int c) => t.AddRange(new[] { a, b, c });

            public void Fechar(bool sombra)
            {
                if (v.Count == 0) return;
                var m = new Mesh { name = nome, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                var go = new GameObject(nome);
                go.transform.SetParent(pai, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = sombra ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        // ------------------------------------------------------------ street view

        IEnumerator MontarIndiceDasRuas()
        {
            if (!Camadas.TryGetValue("roads", out var ruas)) yield break;
            var mf = ruas.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) yield break;
            var t0 = Time.realtimeSinceStartup;
            var v = mf.sharedMesh.vertices;
            var idx = mf.sharedMesh.triangles;
            var mundo = mf.transform.localToWorldMatrix;
            var tarefa = Task.Run(() => new RuasIndice(v, idx, mundo, rotatoriasWeb));
            while (!tarefa.IsCompleted) yield return null;
            if (tarefa.Exception != null)
            {
                Debug.LogWarning("[Pittsburg] índice das ruas: " + tarefa.Exception.InnerException?.Message);
                yield break;
            }
            Ruas = tarefa.Result;
            Debug.Log($"[Pittsburg] índice das ruas: {Ruas.Triangulos} triângulos em {Time.realtimeSinceStartup - t0:0.0} s");
        }

        /// <summary>
        /// Chão que não é calçada (Three.js): a ilha das rotatórias e a base do Centro Administrativo (o retângulo do
        /// prédio, girado como no civico.json).
        /// </summary>
        public bool Bloqueado(float x, float z)
        {
            if (Ruas != null && Ruas.Anel(x, z) == false) return true;
            var c = CivicoInfo;
            if (c?.centro == null || c.modelo?.tamanho_m == null || c.modelo.tamanho_m.Length < 3) return false;
            float dx = x - c.centro[0], dz = z - c.centro[1];
            float cos = Mathf.Cos(c.angulo), sin = Mathf.Sin(c.angulo);
            float lx = dx * cos + dz * sin, lz = -dx * sin + dz * cos;
            return Mathf.Abs(lx) <= c.modelo.tamanho_m[0] / 2 && Mathf.Abs(lz) <= c.modelo.tamanho_m[2] / 2;
        }

        // ------------------------------------------------------------ Centro Administrativo

        /// <summary>Os LODs do prédio (o mais leve primeiro), num LODGroup no centro do civico.json.</summary>
        IEnumerator CarregarCivico()
        {
            var c = CivicoInfo;
            if (c?.modelo?.lods == null || c.modelo.lods.Length == 0 || c.centro == null) yield break;
            var raiz = new GameObject(c.nome);
            raiz.transform.SetParent(transform, false);
            raiz.transform.localPosition = ParaUnity(c.centro[0], AlturaLotes, c.centro[1]);
            raiz.transform.localRotation = Quaternion.Euler(0, c.angulo * Mathf.Rad2Deg, 0);
            PredioCivico = raiz.transform;
            var niveis = new List<LOD>();
            // Do LOD mais detalhado ao mais leve: 0 até ~600 m, 1 até ~2 km, 2 além (as distâncias do mapa web).
            var corte = new[] { 0.25f, 0.06f, 0.004f };
            for (var k = 0; k < c.modelo.lods.Length; k++)
            {
                var arq = Caminho(c.modelo.lods[k]);
                if (!File.Exists(arq)) continue;
                var gltf = new GLTFast.GltfImport();
                var carga = gltf.Load(new Uri(arq));
                while (!carga.IsCompleted) yield return null;
                if (!carga.Result) continue;
                var nivel = new GameObject($"LOD{k}");
                nivel.transform.SetParent(raiz.transform, false);
                var inst = gltf.InstantiateMainSceneAsync(nivel.transform);
                while (!inst.IsCompleted) yield return null;
                var rs = nivel.GetComponentsInChildren<Renderer>();
                foreach (var r in rs) r.shadowCastingMode = ShadowCastingMode.On;
                // O LOD 0 segura a câmera e o avatar no street view.
                if (k == 0)
                    foreach (var mf in nivel.GetComponentsInChildren<MeshFilter>())
                        if (mf.sharedMesh) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                niveis.Add(new LOD(corte[Mathf.Min(k, corte.Length - 1)], rs));
            }
            if (niveis.Count == 0) yield break;
            var grupo = raiz.AddComponent<LODGroup>();
            grupo.SetLODs(niveis.ToArray());
            grupo.RecalculateBounds();
            Debug.Log($"[Pittsburg] {c.nome}: {niveis.Count} LODs em {raiz.transform.position}");
        }

        // ------------------------------------------------------------ JSON

        [Serializable]
        public class Predios
        {
            public Resumo resumo;
        }

        [Serializable]
        public class Resumo
        {
            public float base_m;
            public float glb_mb;
            public float[] centro;
            public bool sem_predios;
            public int predios;
        }

        [Serializable]
        public class Lotes
        {
            public int pontos;
            public Zona[] zonas;
            public ResumoLotes resumo;
            public Liberacao liberacao;
        }

        [Serializable]
        public class Zona
        {
            public string key, label;
            public float max_height_m, far, setback_m, price;
        }

        [Serializable]
        public class ResumoLotes
        {
            public int total, vazios, bairros;
            public float area_mediana_m2;
        }

        [Serializable]
        public class Liberacao
        {
            public float limiar = 0.7f;
            public int abertos_no_inicio;
        }

        [Serializable]
        public class Civico
        {
            public string nome, funcao;
            public Modelo modelo;
            public float[] centro;
            public float angulo, distancia_do_centro_m;
            public int[] lotes;
        }

        [Serializable]
        public class Modelo
        {
            public string[] lods;
            public float[] tamanho_m;
        }
    }
}
