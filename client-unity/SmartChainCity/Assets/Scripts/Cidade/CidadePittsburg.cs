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
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class CidadePittsburg : MonoBehaviour
    {
        [Tooltip("Pasta da cidade, relativa à pasta do projeto Unity (no Editor). Num build: StreamingAssets/Pittsburg.")]
        public string pasta = "../../.local/cidades/pittsburg";

        public string nome = "Pittsburg, Califórnia";
        public string prefixoLote = "PIT";

        [Tooltip("A planta das ilhas das rotatórias (GLB, comprado e fora do git), relativa à pasta do projeto no Editor. " +
                 "Num build: StreamingAssets/Modelos. Sem o arquivo, ficam os coqueiros.")]
        public string planta = "../../.local/modelos/monstera/monstera.glb";

        [Header("Materiais (criados pelo menu SmartChainCity > Montar cena de Pittsburg)")]
        public Material materialLinhas;
        public Material materialPreenchimento;
        public Material materialAnel;
        public Material materialGrama;
        public Material materialTronco;
        public Material materialFolha;
        [Header("Fachada do Centro Administrativo")]
        [Tooltip("Concreto branco (URP/Lit); a textura de concreto é gerada no código.")]
        public Material materialConcreto;
        [Tooltip("Vidro azul espelhado (URP/Lit, metálico e liso).")]
        public Material materialVidro;
        [Tooltip("Caixilho de alumínio grafite (URP/Lit, metálico).")]
        public Material materialAluminio;

        public const float AlturaLotes = 3f;
        public const float AlturaRuas = 1.25f;
        /// <summary>O asfalto das ruas (o mesmo do anel das rotatórias, RotatoriaAnel.mat).</summary>
        public static readonly Color CorAsfalto = new Color(0.2f, 0.2f, 0.22f);
        public const int Pontos = 16;
        const float CelulaGrade = 150f;

        // ------------------------------------------------------------ estado lido
        public bool Pronto { get; private set; }
        public string Erro { get; private set; }
        public string Etapa { get; private set; } = "Carregando a cidade...";
        public Resumo ResumoCidade { get; private set; }
        public Lotes LotesInfo { get; private set; }
        public Civico CivicoInfo { get; private set; }
        /// <summary>O Centro de Convenções e o Centro Aquático (convencoes.json, tools/scc-builder/bin/city-convention.js), ou null.</summary>
        public Convencoes ConvencoesInfo { get; private set; }
        public int TotalLotes { get; private set; }
        public Vector3 Centro { get; private set; }
        public int Rotatorias { get; private set; }

        /// <summary>As camadas do modelo (ground, land, water, rail, roads) e os lotes, para ligar e desligar.</summary>
        public readonly Dictionary<string, GameObject> Camadas = new Dictionary<string, GameObject>();

        public Transform PredioCivico { get; private set; }

        /// <summary>O índice das ruas para o street view (null até ficar pronto, logo depois do modelo).</summary>
        public RuasIndice Ruas { get; private set; }

        readonly List<(float x, float z, float R, float r)> rotatoriasWeb = new List<(float, float, float, float)>();

        /// <summary>As rotatórias dos finais de rua (centro, raio do anel e da ilha), em coordenadas do Three.js.</summary>
        public IReadOnlyList<(float x, float z, float R, float r)> RotatoriasWeb => rotatoriasWeb;

        float[] poligonos;
        float[] areas;
        byte[] zonas;
        byte[] vazios;
        ushort[] bairros;
        HashSet<int> lotesCivicos = new HashSet<int>();
        readonly Dictionary<long, List<int>> grade = new Dictionary<long, List<int>>();
        GameObject grupoLotes;

        static readonly Color CorVenda = Hex(0x8ddc0e), CorFechado = Hex(0xaab2bd), CorCivico = Hex(0xfacc15), CorRural = Hex(0xd9a441);
        static readonly Color[] CorZona = { Hex(0x60a5fa), Hex(0xf59e0b), Hex(0xf472b6), Hex(0x65a30d) };

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>Do Three.js (x, z) para o Unity.</summary>
        public static Vector3 ParaUnity(float x, float y, float z) => new Vector3(-x, y, z);

        /// <summary>Do Unity para o Three.js (x, z).</summary>
        public static Vector2 ParaWeb(Vector3 p) => new Vector2(-p.x, p.z);

        /// <summary>
        /// O endereço de um arquivo da cidade: no Editor, a pasta .local do repositório (se existir); no build,
        /// StreamingAssets/Pittsburg (no navegador, um endereço http; no PC, um arquivo).
        /// </summary>
        string Url(string arquivo)
        {
#if UNITY_EDITOR
            var noProjeto = Path.GetFullPath(Path.Combine(Application.dataPath, "..", pasta, arquivo));
            if (File.Exists(noProjeto)) return new Uri(noProjeto).AbsoluteUri;
#endif
            var sa = Application.streamingAssetsPath + "/Pittsburg/" + arquivo;
            return sa.Contains("://") ? sa : new Uri(sa).AbsoluteUri;
        }

        /// <summary>O endereço de um arquivo da pasta da cidade (para os outros componentes, como o grafo das ruas).</summary>
        public string UrlDe(string arquivo) => Url(arquivo);

        /// <summary>Baixa o arquivo (null se não existe), pelo mesmo caminho no Editor, no PC e no navegador.</summary>
        IEnumerator Baixar(string arquivo, Action<byte[]> pronto)
        {
            using (var req = UnityWebRequest.Get(Url(arquivo)))
            {
                yield return req.SendWebRequest();
                pronto(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
            }
        }

        /// <summary>
        /// Roda numa thread de fundo; no navegador (WebGL), onde não há threads, roda aqui mesmo.
        /// </summary>
        public static Task<T> Rodar<T>(Func<T> trabalho)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            try { return Task.FromResult(trabalho()); }
            catch (Exception e) { return Task.FromException<T>(e); }
#else
            return Task.Run(trabalho);
#endif
        }

        byte[] binPredios, binLotesJson, binCivico, binLotes, binRotatorias, binConvencoes;

        IEnumerator Start()
        {
            var t0 = Time.realtimeSinceStartup;
            // 1) Os JSON pequenos e o binário dos lotes.
            Etapa = "Baixando os lotes...";
            yield return Baixar("predios.json", b => binPredios = b);
            yield return Baixar("lotes.json", b => binLotesJson = b);
            yield return Baixar("civico.json", b => binCivico = b);
            yield return Baixar("convencoes.json", b => binConvencoes = b);
            yield return Baixar("rotatorias.json", b => binRotatorias = b);
            yield return Baixar("lotes.bin", b => binLotes = b);
            if (binPredios == null || binLotesJson == null || binLotes == null)
            {
                Falhar($"Sem os dados da cidade em {Url("")}: gere com o tools/scc-builder.");
                yield break;
            }
            Etapa = "Lendo os lotes...";
            yield return null;
            var leitura = Rodar(() => { LerDados(); return true; });
            while (!leitura.IsCompleted) yield return null;
            if (leitura.Exception != null)
            {
                Falhar($"Os dados da cidade não leram ({leitura.Exception.InnerException?.Message}).");
                yield break;
            }
            binLotes = null;

            // 2) O modelo da cidade (camadas).
            Etapa = "Carregando o modelo da cidade...";
            var gltf = new GLTFast.GltfImport();
            var carga = gltf.Load(Url("cidade.glb"));
            while (!carga.IsCompleted) yield return null;
            if (!carga.Result)
            {
                Falhar($"O cidade.glb não carregou ({Url("cidade.glb")}).");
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
            // O asfalto das ruas no tom do anel das rotatórias e das pistas do Centro de Convenções (o cinza claro do GLB
            // parecia concreto, e a pintura branca sumia nele).
            if (Camadas.TryGetValue("roads", out var camadaRuas))
                foreach (var r in camadaRuas.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.sharedMaterials)
                    {
                        if (!m) continue;
                        if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", CorAsfalto);
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", CorAsfalto);
                    }

            // 3) Lotes, rotatórias e o Centro Administrativo.
            Etapa = "Montando os lotes...";
            yield return null;
            MontarLotes();
            Etapa = "Montando as rotatórias...";
            yield return null;
            MontarRotatorias();
            StartCoroutine(CarregarPlanta());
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
            string Texto(byte[] b) => System.Text.Encoding.UTF8.GetString(b);
            ResumoCidade = JsonUtility.FromJson<Predios>(Texto(binPredios)).resumo;
            LotesInfo = JsonUtility.FromJson<Lotes>(Texto(binLotesJson));
            if (binCivico != null) CivicoInfo = JsonUtility.FromJson<Civico>(Texto(binCivico));
            if (CivicoInfo?.lotes != null) lotesCivicos = new HashSet<int>(CivicoInfo.lotes);
            if (binConvencoes != null) ConvencoesInfo = JsonUtility.FromJson<Convencoes>(Texto(binConvencoes));
            Reservas();
            var c = ResumoCidade?.centro;
            Centro = c != null && c.Length == 2 ? ParaUnity(c[0], 0, c[1]) : Vector3.zero;

            // lotes.bin: polígonos (N × 16 × 2 Float32), áreas (Float32), zonas (Uint8), vazio (Uint8), bairro (Uint16).
            var bin = binLotes;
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
        /// <summary>O lote é um sítio da área rural (sempre à venda, fora da regra de um bairro).</summary>
        public bool EhRural(int i) => LotesInfo?.rural != null && LotesInfo.rural.total > 0 && i >= LotesInfo.rural.inicio;
        public bool Aberto(int i) => EhRural(i) || bairros[i] < AbertosNoInicio;
        public bool EhCivico(int i) => lotesCivicos.Contains(i);
        public bool Vazio(int i) => !EhCivico(i) && vazios[i] == 1;
        public float Area(int i) => areas[i];
        public int ZonaDoLote(int i) => zonas[i];
        public int Bairro(int i) => bairros[i];
        public string Codigo(int i) => $"{prefixoLote}-{i + 1:000000}";

        public Color CorDoLote(int i) => EhCivico(i) ? CorCivico : Vazio(i) ? (EhRural(i) ? CorRural : Aberto(i) ? CorVenda : CorFechado) : CorZona[Mathf.Clamp(zonas[i], 0, CorZona.Length - 1)];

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
            if (binRotatorias == null) return;
            var lista = JsonUtility.FromJson<ListaRotatorias>(System.Text.Encoding.UTF8.GetString(binRotatorias))?.rotatorias;
            binRotatorias = null;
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

        // ------------------------------------------------------------ planta das ilhas (GLB)

        // PREMISSAS (as do rotatorias.js): os mesmos pontos e o mesmo sorteio da web (palmsOf); escala de 0,8 a 1,3;
        // as 40 plantas mais perto da câmera, a até 250 m, refeitas quando a câmera anda 40 m. O modelo vai inteiro:
        // as folhas são geometria, e os LODs simplificados viravam espetos.
        const int PlantasMax = 40;
        const float PlantasRaio = 250f, PlantasRefaz = 40f, IlhaTopo = 0.22f;

        struct PecaPlanta
        {
            public Mesh malha;
            public Material[] mats;
            public Matrix4x4 local;
        }

        PecaPlanta[] pecasPlanta;
        readonly List<Matrix4x4> instancias = new List<Matrix4x4>();
        Vector3 centroPlantas = new Vector3(float.NaN, 0, 0);
        List<(float x, float z, float yaw, float escala)> plantasWeb;

        /// <summary>O sorteio fixo do rotatorias.js (hash de um inteiro, de 0 a 1).</summary>
        static double HashWeb(int n)
        {
            var h = (uint)n * 2654435761u;
            h = (h ^ (h >> 15)) * 2246822507u;
            return (h ^ (h >> 13)) / 4294967296.0;
        }

        /// <summary>Onde vão as plantas de cada rotatória: o palmsOf do rotatorias.js (1 a 3 pelo raio da ilha).</summary>
        List<(float, float, float, float)> PlantasDaWeb()
        {
            var l = new List<(float, float, float, float)>();
            for (var i = 0; i < rotatoriasWeb.Count; i++)
            {
                var rb = rotatoriasWeb[i];
                var n = rb.r >= 5 ? 3 : rb.r >= 3.5f ? 2 : 1;
                for (var k = 0; k < n; k++)
                {
                    var a = HashWeb(i * 7 + k) * Math.PI * 2 + k * Math.PI * 2 / n;
                    var d = n == 1 ? 0 : rb.r * 0.45f;
                    var altura = 6 + HashWeb(i * 13 + k) * 3;
                    var yaw = HashWeb(i * 31 + k) * Math.PI * 2;
                    l.Add((rb.x + (float)Math.Sin(a) * d, rb.z + (float)Math.Cos(a) * d, (float)yaw, 0.8f + (float)((altura - 6) / 3 * 0.5)));
                }
            }
            return l;
        }

        string UrlPlanta()
        {
#if UNITY_EDITOR
            var noProjeto = Path.GetFullPath(Path.Combine(Application.dataPath, "..", planta));
            if (File.Exists(noProjeto)) return new Uri(noProjeto).AbsoluteUri;
#endif
            var sa = Application.streamingAssetsPath + "/Modelos/" + Path.GetFileName(planta);
            return sa.Contains("://") ? sa : new Uri(sa).AbsoluteUri;
        }

        IEnumerator CarregarPlanta()
        {
            if (rotatoriasWeb.Count == 0 || string.IsNullOrEmpty(planta)) yield break;
            Debug.Log($"[Pittsburg] carregando a planta das rotatórias: {UrlPlanta()}");
            var gltf = new GLTFast.GltfImport();
            var carga = gltf.Load(UrlPlanta());
            while (!carga.IsCompleted) yield return null;
            if (!carga.Result)
            {
                Debug.Log($"[Pittsburg] sem a planta das rotatórias ({UrlPlanta()}): ficam os coqueiros");
                yield break;
            }
            var raiz = new GameObject("Planta (modelo)");
            raiz.transform.SetParent(transform, false);
            var inst = gltf.SceneCount > 0 ? gltf.InstantiateSceneAsync(raiz.transform, 0) : gltf.InstantiateMainSceneAsync(raiz.transform);
            while (!inst.IsCompleted) yield return null;
            var pecas = new List<PecaPlanta>();
            var w2l = raiz.transform.worldToLocalMatrix;
            foreach (var mr in raiz.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                foreach (var m in mr.sharedMaterials) if (m) m.enableInstancing = true;
                pecas.Add(new PecaPlanta { malha = mf.sharedMesh, mats = mr.sharedMaterials, local = w2l * mr.transform.localToWorldMatrix });
            }
            raiz.SetActive(false);
            if (pecas.Count == 0) yield break;
            pecasPlanta = pecas.ToArray();
            plantasWeb = PlantasDaWeb();
            // Os coqueiros procedurais saem: a planta entra nos lugares da web.
            foreach (var nome in new[] { "Rotatorias/Troncos", "Rotatorias/Folhas" })
            {
                var t = transform.Find(nome);
                if (t) t.gameObject.SetActive(false);
            }
            var tris = 0;
            foreach (var p in pecasPlanta) for (var s = 0; s < p.malha.subMeshCount; s++) tris += (int)p.malha.GetIndexCount(s) / 3;
            Debug.Log($"[Pittsburg] planta das rotatórias: {pecasPlanta.Length} malhas, {tris} triângulos, {plantasWeb.Count} lugares");
        }

        /// <summary>As plantas mais perto da câmera, refeitas quando ela anda 40 m.</summary>
        void ColocarPlantas(Vector3 cam)
        {
            centroPlantas = cam;
            var w = ParaWeb(cam);
            var perto = new List<(float d, int i)>();
            for (var i = 0; i < plantasWeb.Count; i++)
            {
                var p = plantasWeb[i];
                var d = Mathf.Sqrt((p.x - w.x) * (p.x - w.x) + (p.z - w.y) * (p.z - w.y));
                if (d <= PlantasRaio) perto.Add((d, i));
            }
            perto.Sort((a, b) => a.d.CompareTo(b.d));
            instancias.Clear();
            var topo = AlturaRuas + 0.02f + IlhaTopo - 0.02f;
            for (var k = 0; k < Mathf.Min(PlantasMax, perto.Count); k++)
            {
                var p = plantasWeb[perto[k].i];
                // O giro do Three.js vira o contrário no Unity, por causa do espelho do x.
                instancias.Add(Matrix4x4.TRS(ParaUnity(p.x, topo, p.z), Quaternion.Euler(0, -p.yaw * Mathf.Rad2Deg, 0), Vector3.one * p.escala));
            }
        }

        public int PlantasPerto => instancias.Count;

        void Update()
        {
            if (pecasPlanta == null || !Camera.main) return;
            if (Camadas.TryGetValue("rotatorias", out var rbs) && !rbs.activeInHierarchy) return;
            var cam = Camera.main.transform.position;
            if (float.IsNaN(centroPlantas.x) || Vector2.Distance(new Vector2(cam.x, cam.z), new Vector2(centroPlantas.x, centroPlantas.z)) > PlantasRefaz)
                ColocarPlantas(cam);
            if (instancias.Count == 0) return;
            var lista = new Matrix4x4[instancias.Count];
            foreach (var p in pecasPlanta)
            {
                for (var i = 0; i < lista.Length; i++) lista[i] = instancias[i] * p.local;
                for (var s = 0; s < p.malha.subMeshCount && s < p.mats.Length; s++)
                {
                    var rp = new RenderParams(p.mats[s]) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                    Graphics.RenderMeshInstanced(rp, p.malha, s, lista);
                }
            }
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
            yield return null;
            var tarefa = Rodar(() => new RuasIndice(v, idx, mundo, rotatoriasWeb));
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
            // A boca da pista de acesso ao Centro de Convenções: sem calçada, árvore nem poste (os carros entram por ela).
            if (PaisagemConvencoes.Atual && PaisagemConvencoes.Atual.NaBoca(x, z)) return true;
            // A boca do acesso ao aeroporto, do mesmo jeito.
            if (Aeroporto.NaBoca(x, z)) return true;
            // E a da rua do bairro de férias, na rotatória.
            if (BairroFerias.NaBoca(x, z)) return true;
            var c = CivicoInfo;
            if (c?.centro == null || c.modelo?.tamanho_m == null || c.modelo.tamanho_m.Length < 3) return false;
            float dx = x - c.centro[0], dz = z - c.centro[1];
            float cos = Mathf.Cos(c.angulo), sin = Mathf.Sin(c.angulo);
            float lx = dx * cos + dz * sin, lz = -dx * sin + dz * cos;
            return Mathf.Abs(lx) <= c.modelo.tamanho_m[0] / 2 && Mathf.Abs(lz) <= c.modelo.tamanho_m[2] / 2;
        }

        // ------------------------------------------------------------ áreas reservadas (Centro de Convenções, Centro Aquático e aeroporto)

        struct Reservada
        {
            public Vector2 c, meia;
            public float cos, sin;
        }

        Reservada[] reservadas = new Reservada[0];

        /// <summary>Folga (m) em volta da área reservada, plana, e a transição (m) até o relevo de fora.</summary>
        const float FolgaReserva = 12f, TransicaoReserva = 40f;

        void Reservas()
        {
            var c = ConvencoesInfo;
            var l = new List<Reservada>();
            void Por(float[] centro, float angulo, float w, float d)
            {
                if (centro == null || centro.Length < 2 || w <= 0 || d <= 0) return;
                l.Add(new Reservada { c = new Vector2(centro[0], centro[1]), meia = new Vector2(w / 2 + FolgaReserva, d / 2 + FolgaReserva), cos = Mathf.Cos(angulo), sin = Mathf.Sin(angulo) });
            }
            var t = c?.modelo?.tamanho_m;
            if (t != null && t.Length >= 3) Por(c.centro, c.angulo, t[0], t[2]);
            var a = c?.aquatico;
            if (a?.tamanho_m != null && a.tamanho_m.Length >= 2) Por(a.centro, a.angulo, a.tamanho_m[0], a.tamanho_m[1]);
            // A pista de acesso: a faixa inteira (calçadas, pistas e canteiro), do ponto na rua até a entrada.
            var p = c?.acesso;
            var temPista = p?.de != null && p.de.Length >= 2 && p.ate != null && p.ate.Length >= 2 && p.largura > 0;
            if (temPista)
            {
                float dx = p.ate[0] - p.de[0], dz = p.ate[1] - p.de[1];
                var comp = Mathf.Sqrt(dx * dx + dz * dz);
                if (comp > 1) Por(new[] { (p.de[0] + p.ate[0]) / 2, (p.de[1] + p.ate[1]) / 2 }, Mathf.Atan2(dz, dx), comp, p.largura);
            }
            // O aeroporto (Aeroporto.cs): a área toda e o acesso pela rua do parque.
            foreach (var (rc, rw, rd) in Aeroporto.Reservas()) Por(new[] { rc.x, rc.y }, 0f, rw, rd);
            // O bairro de férias (BairroFerias.cs): a rua inteira, com os lotes dos dois lados.
            var (bc, bw, bd) = BairroFerias.Reserva;
            Por(new[] { bc.x, bc.y }, 0f, bw, bd);
            reservadas = l.ToArray();

            // A paisagem (gramado com desníveis, PaisagemConvencoes): a caixa do complexo, da arena e da pista, com 110 m em volta.
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            void Caixa(float[] centro, float angulo, float w, float d)
            {
                if (centro == null || centro.Length < 2) return;
                float co = Mathf.Abs(Mathf.Cos(angulo)), si = Mathf.Abs(Mathf.Sin(angulo));
                float mx = (w * co + d * si) / 2, mz = (w * si + d * co) / 2;
                x0 = Mathf.Min(x0, centro[0] - mx); x1 = Mathf.Max(x1, centro[0] + mx);
                z0 = Mathf.Min(z0, centro[1] - mz); z1 = Mathf.Max(z1, centro[1] + mz);
            }
            if (t != null && t.Length >= 3) Caixa(c.centro, c.angulo, t[0], t[2]);
            if (a?.tamanho_m != null && a.tamanho_m.Length >= 2) Caixa(a.centro, a.angulo, a.tamanho_m[0], a.tamanho_m[1]);
            if (temPista)
            {
                Caixa(p.de, 0, p.largura, p.largura);
                Caixa(p.ate, 0, p.largura, p.largura);
            }
            TemPaisagem = x0 < x1;
            if (TemPaisagem) AreaPaisagem = Rect.MinMaxRect(x0 - MargemPaisagem, z0 - MargemPaisagem, x1 + MargemPaisagem, z1 + MargemPaisagem);
        }

        /// <summary>Quanto a paisagem do Centro de Convenções passa da caixa do complexo, da arena e da pista (m).</summary>
        public const float MargemPaisagem = 110f;
        /// <summary>A caixa (na web: x, z) da paisagem do Centro de Convenções; vale com TemPaisagem.</summary>
        public Rect AreaPaisagem { get; private set; }
        public bool TemPaisagem { get; private set; }

        /// <summary>O ponto (web) está na caixa da paisagem do Centro de Convenções (o gramado próprio, sem as árvores da região).</summary>
        public bool NaPaisagem(float x, float z) => TemPaisagem && AreaPaisagem.Contains(new Vector2(x, z));

        /// <summary>
        /// O ponto (web) é chão de carro do Centro de Convenções: as duas pistas do acesso (fora do canteiro), o pátio da
        /// entrada e os corredores e as vagas do estacionamento (PaisagemConvencoes.Dirigivel).
        /// </summary>
        public bool NaPistaDeAcesso(float x, float z) => (PaisagemConvencoes.Atual && PaisagemConvencoes.Atual.Dirigivel(x, z)) || (Aeroporto.Atual && Aeroporto.Dirigivel(x, z)) || (BairroFerias.Atual && BairroFerias.Dirigivel(x, z));

        /// <summary>
        /// O peso (0 a 1) da área reservada no ponto da web: 1 no Centro de Convenções e no Centro Aquático (com a folga),
        /// caindo a 0 em `TransicaoReserva` m. O terreno fica plano onde é 1, sem árvores nem pedras (RegiaoCidade).
        /// Barato (sem Unity API): o relevo chama para cada amostra do terreno.
        /// </summary>
        public float Reserva(float x, float z)
        {
            var peso = 0f;
            foreach (var r in reservadas)
            {
                float dx = x - r.c.x, dz = z - r.c.y;
                float lx = Mathf.Abs(dx * r.cos + dz * r.sin) - r.meia.x, lz = Mathf.Abs(-dx * r.sin + dz * r.cos) - r.meia.y;
                var fora = new Vector2(Mathf.Max(lx, 0), Mathf.Max(lz, 0)).magnitude;
                peso = Mathf.Max(peso, 1 - Mathf.SmoothStep(0, 1, fora / TransicaoReserva));
            }
            return peso;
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
                var gltf = new GLTFast.GltfImport();
                var carga = gltf.Load(Url(c.modelo.lods[k]));
                while (!carga.IsCompleted) yield return null;
                if (!carga.Result) continue;
                var nivel = new GameObject($"LOD{k}");
                nivel.transform.SetParent(raiz.transform, false);
                var inst = gltf.InstantiateMainSceneAsync(nivel.transform);
                while (!inst.IsCompleted) yield return null;
                var rs = nivel.GetComponentsInChildren<Renderer>();
                foreach (var r in rs) r.shadowCastingMode = ShadowCastingMode.On;
                Fachada(nivel);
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
            Espelho(raiz.transform);
            Debug.Log($"[Pittsburg] {c.nome}: {niveis.Count} LODs em {raiz.transform.position}");
        }

        // ------------------------------------------------------------ fachada do Centro Administrativo

        Material concretoComTextura, vidroComJanelas;

        /// <summary>
        /// Troca os materiais do modelo pelos da fachada, pelo nome do material do glTF: vidro ("vidro", "glass") vira
        /// vidro azul espelhado; concreto e paredes ("concreto", "walls", "default", "paint") viram concreto branco
        /// texturizado; o resto do alumínio ("alu…") vira caixilho grafite. O modelo não tem UV: o concreto ganha UV
        /// pela projeção da face (o eixo dominante da normal), 1 ladrilho a cada 3 m.
        /// </summary>
        void Fachada(GameObject nivel)
        {
            if (materialConcreto && !concretoComTextura)
            {
                concretoComTextura = new Material(materialConcreto) { name = "Concreto branco" };
                var tex = TexturaConcreto(256);
                concretoComTextura.SetTexture("_BaseMap", tex);
                concretoComTextura.mainTexture = tex;
            }
            // O vidro com as janelas acesas à noite (JanelasNoite): a grade de 16 x 16 janelas de 3,5 m x 4,2 m (um andar).
            if (materialVidro && !vidroComJanelas)
            {
                vidroComJanelas = new Material(materialVidro) { name = "Vidro com janelas" };
                vidroComJanelas.SetTexture("_EmissionMap", JanelasNoite.Grade(16, 0.4f, 1720));
                vidroComJanelas.SetTextureScale("_BaseMap", new Vector2(3f / (3.5f * 16), 3f / (4.2f * 16)));
                JanelasNoite.Registrar(vidroComJanelas, Color.white * 3f);
            }
            foreach (var r in nivel.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                var temConcreto = false;
                var temVidro = false;
                for (var i = 0; i < mats.Length; i++)
                {
                    var nome = mats[i] ? mats[i].name.ToLowerInvariant() : "";
                    if ((nome.Contains("vidro") || nome.Contains("glass")) && vidroComJanelas)
                    {
                        mats[i] = vidroComJanelas;
                        temVidro = true;
                    }
                    else if ((nome.Contains("concreto") || nome.Contains("walls") || nome.Contains("default") || nome.Contains("paint")) && concretoComTextura)
                    {
                        mats[i] = concretoComTextura;
                        temConcreto = true;
                    }
                    else if (nome.StartsWith("alu") && materialAluminio) mats[i] = materialAluminio;
                }
                r.sharedMaterials = mats;
                if (!(temConcreto || temVidro) || !r.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                // O vidro sozinho: a grade em metros de verdade (a malha do modelo é pequena e o transform a amplia).
                if (temConcreto) UvDaCaixa(mf.sharedMesh, 3f);
                else UvDaCaixa(mf.sharedMesh, 3f / Mathf.Max(1e-4f, Mathf.Abs(r.transform.lossyScale.x)));
            }
        }

        /// <summary>UV pela projeção da caixa: cada vértice usa o plano do eixo dominante da sua normal (em metros / lado).</summary>
        static void UvDaCaixa(Mesh m, float lado)
        {
            var v = m.vertices;
            var n = m.normals;
            if (n == null || n.Length != v.Length) return;
            var uv = new Vector2[v.Length];
            for (var i = 0; i < v.Length; i++)
            {
                var a = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                var p = v[i] / lado;
                uv[i] = a.x >= a.y && a.x >= a.z ? new Vector2(p.z, p.y) : a.y >= a.z ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
            }
            m.uv = uv;
        }

        /// <summary>
        /// A textura do concreto branco, sem emenda (ruído periódico): grão fino, manchas suaves e as linhas das juntas
        /// das placas, em volta de um branco quente. Gerada aqui: o modelo não traz textura.
        /// </summary>
        static Texture2D TexturaConcreto(int lado)
        {
            var rnd = new System.Random(7);
            float[,] Grade(int n)
            {
                var g = new float[n, n];
                for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) g[x, y] = (float)rnd.NextDouble();
                return g;
            }
            // Ruído de valor periódico: a grade dá a volta, então a textura não tem emenda.
            float Ruido(float[,] g, int n, float u, float v)
            {
                float x = u * n, y = v * n;
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3 - 2 * fx);
                fy = fy * fy * (3 - 2 * fy);
                float A(int i, int j) => g[((i % n) + n) % n, ((j % n) + n) % n];
                return Mathf.Lerp(Mathf.Lerp(A(x0, y0), A(x0 + 1, y0), fx), Mathf.Lerp(A(x0, y0 + 1), A(x0 + 1, y0 + 1), fx), fy);
            }
            var g4 = Grade(4);
            var g16 = Grade(16);
            var g64 = Grade(64);
            var px = new Color[lado * lado];
            for (var y = 0; y < lado; y++)
                for (var x = 0; x < lado; x++)
                {
                    float u = (float)x / lado, v = (float)y / lado;
                    var mancha = Ruido(g4, 4, u, v) * 0.5f + Ruido(g16, 16, u, v) * 0.35f;
                    var grao = Ruido(g64, 64, u, v);
                    var b = 0.97f + (mancha - 0.45f) * 0.06f + (grao - 0.5f) * 0.05f + ((float)rnd.NextDouble() - 0.5f) * 0.025f;
                    // As juntas das placas de concreto, nas bordas do ladrilho (um pouco mais escuras).
                    if (x < 2 || y < 2) b -= 0.06f;
                    px[y * lado + x] = new Color(b, b * 0.995f, b * 0.98f);
                }
            var t = new Texture2D(lado, lado, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "Concreto branco" };
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        /// <summary>
        /// Uma sonda de reflexo no prédio, renderizada uma vez: o vidro azul reflete o céu e a cidade em volta (o efeito
        /// do vidro espelhado da foto), em vez de só o céu genérico.
        /// </summary>
        void Espelho(Transform predio)
        {
            var go = new GameObject("Reflexo do Centro Administrativo");
            go.transform.SetParent(predio, false);
            go.transform.localPosition = new Vector3(0, 40, 0);
            var sonda = go.AddComponent<ReflectionProbe>();
            sonda.mode = ReflectionProbeMode.Realtime;
            sonda.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            sonda.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            sonda.size = new Vector3(600, 400, 600);
            sonda.resolution = 256;
            sonda.boxProjection = false;
            sonda.importance = 2;
            sonda.RenderProbe();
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
            public Rural rural;
        }

        /// <summary>A área rural (tools/scc-builder, city-rural.js): os sítios ficam no fim dos lotes, em bairros próprios.</summary>
        [Serializable]
        public class Rural
        {
            public string nome;
            public int inicio, total, bairros_inicio, bairros;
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
        public class Convencoes
        {
            public string nome, funcao;
            public Modelo modelo;
            public float[] centro;
            public float angulo;
            public Aquatico aquatico;
            public Acesso acesso;
        }

        [Serializable]
        public class Acesso
        {
            public string nome;
            public float[] de, ate;
            public float largura, comprimento;
        }

        [Serializable]
        public class Aquatico
        {
            public string nome, funcao;
            public float[] centro, tamanho_m;
            public float angulo;
        }

        [Serializable]
        public class Modelo
        {
            public string[] lods;
            public float[] tamanho_m;
        }
    }
}
