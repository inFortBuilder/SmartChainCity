// O Parque Ecológico do Centro Administrativo: monta, a partir do parque.json e do parque.bin (tools/scc-builder,
// city-park.js), o relevo (Unity Terrain com grama, chão de mata, terra e seixos), os bosques de plátanos (SpeedTree) e
// coqueiros, as plantas e as pedras (modelos CC0 do Poly Haven), os caminhos (calçadão, eixo, trilhas), o mobiliário
// e as obras (ParqueObras.cs: praça do chafariz, espelhos d'água, lago com ilha, gazebo e ponte, equipamentos). O
// avatar anda por tudo no street view: o terreno, as obras e os troncos têm colisor.
//
// As obras e os caminhos são montados nas coordenadas do Three.js (as do parque.json) dentro de um pai com escala
// x = −1: o espelho para o Unity sai de graça. O terreno e as instâncias (árvores, plantas) ficam no mundo do Unity,
// sem espelho (o Terrain não aceita escala negativa): Mundo() faz a conta.
//
// Sem os assets de fora do git (o SpeedTree comprado, os modelos e as texturas do Poly Haven), o parque continua de pé:
// a grama gerada no código, as árvores low-poly e as moitas procedurais.
//
// PREMISSAS: trilha de 3,5 m com a borda de corten; calçadão e eixos com meio-fio de granito; o relevo do parque.bin em
// cm; plantas e pedras desenhadas por instância só até `alcancePlantas` m da câmera; o espelho d'água do lago 12 cm
// acima do fundo da orla, com uma mureta invisível em volta (o avatar não entra na água).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    /// <summary>Um modelo CC0 do parque, preparado no Editor (MontarParque): a malha com uma submalha por material.</summary>
    [Serializable]
    public class ModeloParque
    {
        public string nome;
        public Mesh malha;
        public Material[] materiais;
        [Tooltip("Giro (graus) para a frente do modelo ficar em +z.")]
        public float giro;
    }

    public partial class ParqueCidade : MonoBehaviour
    {
        public CidadePittsburg cidade;
        [Tooltip("Material URP/Lit de base (um asset: vai no build); as cores do parque saem de cópias dele.")]
        public Material materialBase;

        [Header("Terreno")]
        [Tooltip("URP Terrain/Lit (um asset: leva o shader do terreno para o build).")]
        public Material materialTerreno;
        [Tooltip("0 grama, 1 chão de mata, 2 terra com folhas, 3 seixos (Poly Haven). Sem elas, a grama gerada no código.")]
        public TerrainLayer[] camadas;

        [Header("Árvores e modelos")]
        [Tooltip("Os plátanos (SpeedTree): 0 verde, 1 alaranjado. Sem eles, as árvores low-poly.")]
        public GameObject[] arvoresModelo;
        [Tooltip("Plantas, pedras e mobiliário (Poly Haven, CC0), pelo nome do modelo.")]
        public ModeloParque[] modelos;
        [Tooltip("O piso dos caminhos e das praças (blocos de concreto); sem ele, concreto liso.")]
        public Material materialPiso;
        [Tooltip("As gotas dos jatos do chafariz (URP Particles/Unlit).")]
        public Material materialParticula;
        [Tooltip("Até onde (m da câmera) as plantas e as pedras são desenhadas.")]
        public float alcancePlantas = 170f;

        public bool Pronto { get; private set; }
        public string Resumo { get; private set; } = "";
        public Terrain TerrenoDoParque => terreno;

        // A grade do relevo (Three.js).
        int largura, altura;
        float celula, x0, z0, alturaMax;
        byte[] mascara;
        short[] relevo;
        Transform espelho;
        Terrain terreno;
        Dados dados;

        // ------------------------------------------------------------ JSON

        [Serializable]
        class Recurso
        {
            public string tipo;
            public float x, z, raio, altura;
        }

        [Serializable]
        class Praca
        {
            public float x, z, raio, altura, chafariz, rumo;
            public int escadaria;
        }

        [Serializable]
        class Ilha
        {
            public float x, z, raio, altura;
        }

        [Serializable]
        class Lago
        {
            public float nivel;
            public Ilha ilha;
        }

        [Serializable]
        class Dados
        {
            public string nome;
            public int formato;
            public float celula;
            public float[] origem;
            public int largura, altura;
            public float area_ha, altura_max_m;
            public string[] plantas_tipos, pedras_tipos;
            public Recurso[] recursos;
            public Praca praca;
            public Lago lago;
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
            dados = JsonUtility.FromJson<Dados>(texto);
            if (dados.formato < 2)
            {
                Debug.Log("[Parque] parque.json antigo (formato 1): rode de novo o tools/scc-builder/bin/city-park.js.");
                yield break;
            }
            // As listas de números (trilhas, árvores...) vão pelo leitor de JSON do projeto (o JsonUtility não lê arrays
            // de arrays).
            var raw = Servicos.Json.Ler(texto);
            largura = dados.largura;
            altura = dados.altura;
            celula = dados.celula;
            x0 = dados.origem[0];
            z0 = dados.origem[1];
            alturaMax = dados.altura_max_m;
            mascara = new byte[largura * altura];
            Array.Copy(bin, mascara, mascara.Length);
            relevo = new short[largura * altura];
            Buffer.BlockCopy(bin, largura * altura, relevo, 0, relevo.Length * 2);

            espelho = new GameObject(dados.nome ?? "Parque").transform;
            espelho.SetParent(transform, false);
            espelho.localScale = new Vector3(-1, 1, 1);
            Materiais();

            var trilhas = Linhas(Servicos.Json.Lista(raw, "trilhas"));
            var passeios = new List<(List<Vector2> p, float l, int eixo, bool anel)>();
            foreach (var p in Servicos.Json.Lista(raw, "passeios"))
            {
                var pts = Linha(Servicos.Json.Em(p, "p"));
                if (pts.Count >= 2)
                    passeios.Add((pts, (float)Servicos.Json.Numero(p, "l", 5), (int)Servicos.Json.Numero(p, "eixo"), Servicos.Json.Numero(p, "anel") > 0));
            }
            contornoLago = Linha(Servicos.Json.Em(raw, "lago.contorno"));
            var arvores = Servicos.Json.Lista(raw, "arvores");

            MontarTerreno(arvores, trilhas, passeios);
            yield return null;
            Arvores(arvores);
            foreach (var t in trilhas) Caminho(t, 1.75f, matCorten, 0.12f);
            foreach (var p in passeios) Caminho(p.p, p.l / 2, matGranito, 0.1f, p.anel);
            Obras(raw);
            yield return null;
            Plantas(Servicos.Json.Lista(raw, "plantas"), dados.plantas_tipos, instPlantas);
            Plantas(Servicos.Json.Lista(raw, "pedras"), dados.pedras_tipos, instPedras);
            Mobiliario(Servicos.Json.Lista(raw, "bancos"), "modular_street_seating", 1);
            Mobiliario(Servicos.Json.Lista(raw, "mesas"), "wooden_picnic_table", 2);
            Mobiliario(Servicos.Json.Lista(raw, "postes"), "street_lamp_02", 3);
            Pronto = true;
            var nPlantas = 0;
            foreach (var g in instPlantas) nPlantas += g.Value.Count;
            Resumo = $"{dados.area_ha:0.0} ha, {trilhas.Count} trilhas, {passeios.Count} passeios, {dados.recursos.Length} equipamentos, {arvores.Count} árvores, {nPlantas} plantas" +
                     (terreno ? $", terreno {terreno.terrainData.heightmapResolution}² com {terreno.terrainData.terrainLayers.Length} texturas" : "");
            Debug.Log($"[Parque] {dados.nome}: {Resumo} em {Time.realtimeSinceStartup - t0:0.0} s");
        }

        IEnumerator Baixar(string arquivo, Action<byte[]> pronto)
        {
            using (var req = UnityWebRequest.Get(cidade.UrlDe(arquivo)))
            {
                yield return req.SendWebRequest();
                pronto(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
            }
        }

        static List<Vector2> Linha(object l)
        {
            var pts = new List<Vector2>();
            if (l is List<object> lista)
                foreach (var p in lista)
                    if (p is List<object> xz && xz.Count >= 2) pts.Add(new Vector2(F(xz[0]), F(xz[1])));
            return pts;
        }

        static List<List<Vector2>> Linhas(List<object> lista)
        {
            var saida = new List<List<Vector2>>();
            foreach (var t in lista)
            {
                var pts = Linha(t);
                if (pts.Count >= 2) saida.Add(pts);
            }
            return saida;
        }

        static float F(object o) => Convert.ToSingle(o, System.Globalization.CultureInfo.InvariantCulture);

        // ------------------------------------------------------------ relevo

        /// <summary>A altura do relevo do parque.bin (m, relativa ao chão do parque) no ponto da web, bilinear.</summary>
        float RelevoEm(float x, float z)
        {
            float fi = (x - x0) / celula - 0.5f, fj = (z - z0) / celula - 0.5f;
            int i = Mathf.FloorToInt(fi), j = Mathf.FloorToInt(fj);
            float u = fi - i, v = fj - j;
            float H(int a, int b) => a < 0 || b < 0 || a >= largura || b >= altura ? 0 : relevo[b * largura + a] / 100f;
            return Mathf.Lerp(Mathf.Lerp(H(i, j), H(i + 1, j), u), Mathf.Lerp(H(i, j + 1), H(i + 1, j + 1), u), v);
        }

        /// <summary>O chão do parque (Unity y) sem relevo: o plano das ruas.</summary>
        float Base => transform.position.y + CidadePittsburg.AlturaRuas + 0.05f;

        /// <summary>A altura do chão do parque (Unity y) no ponto da web: a do terreno (ou a do relevo, antes dele).</summary>
        public float Altura(float x, float z)
        {
            if (terreno) return terreno.SampleHeight(Mundo(x, 0, z)) + terreno.transform.position.y;
            return Base + RelevoEm(x, z);
        }

        public bool NoParque(float x, float z)
        {
            int i = Mathf.FloorToInt((x - x0) / celula), j = Mathf.FloorToInt((z - z0) / celula);
            return i >= 0 && j >= 0 && i < largura && j < altura && mascara[j * largura + i] == 1;
        }

        bool M(int i, int j) => i >= 0 && j >= 0 && i < largura && j < altura && mascara[j * largura + i] == 1;
        /// <summary>A célula ou uma vizinha é do parque (o terreno cobre meia célula a mais na borda, sem degrau).</summary>
        bool Perto(int i, int j) => M(i, j) || M(i + 1, j) || M(i - 1, j) || M(i, j + 1) || M(i, j - 1);

        /// <summary>O ponto da web (x, y, z) no mundo do Unity (o x espelhado).</summary>
        Vector3 Mundo(float x, float y, float z) => transform.TransformPoint(new Vector3(-x, y - transform.position.y, z));

        List<Vector2> contornoLago = new List<Vector2>();

        /// <summary>O ponto da web cai na água do lago.</summary>
        public bool NaAgua(float x, float z)
        {
            var c = contornoLago;
            if (c.Count < 3) return false;
            var dentro = false;
            for (int a = 0, b = c.Count - 1; a < c.Count; b = a++)
                if ((c[a].y > z) != (c[b].y > z) && x < (c[b].x - c[a].x) * (z - c[a].y) / (c[b].y - c[a].y) + c[a].x) dentro = !dentro;
            return dentro;
        }

        /// <summary>
        /// O terreno: o relevo do parque.bin num Unity Terrain do tamanho da caixa do parque, com buracos fora dele (a
        /// cidade aparece), e as texturas pintadas pelo desenho: chão de mata sob os bosques, terra com folhas na beira
        /// dos caminhos e no fundo do lago, seixos na orla.
        /// </summary>
        void MontarTerreno(List<object> arvores, List<List<Vector2>> trilhas, List<(List<Vector2> p, float l, int eixo, bool anel)> passeios)
        {
            float tamX = largura * celula, tamZ = altura * celula;
            const float hMin = -0.6f;
            var hMax = alturaMax + 1.5f;
            var res = Mathf.Max(tamX, tamZ) > 600 ? 1025 : 513;
            var td = new TerrainData { name = "Terreno do parque", heightmapResolution = res };
            td.size = new Vector3(tamX, hMax - hMin, tamZ);
            // O canto do terreno no mundo: o menor x do Unity é o maior x da web.
            var pos = new Vector3(transform.position.x - (x0 + tamX), Base + hMin, transform.position.z + z0);
            float WebX(float ux) => -(ux - transform.position.x);

            var alturas = new float[res, res];
            for (var hz = 0; hz < res; hz++)
                for (var hx = 0; hx < res; hx++)
                {
                    var wx = WebX(pos.x + hx / (float)(res - 1) * tamX);
                    var wz = z0 + hz / (float)(res - 1) * tamZ;
                    alturas[hz, hx] = Mathf.Clamp01((RelevoEm(wx, wz) - hMin) / (hMax - hMin));
                }
            td.SetHeights(0, 0, alturas);

            // Os buracos: fora do parque o terreno some (true = chão).
            var hr = res - 1;
            var chao = new bool[hr, hr];
            for (var hz = 0; hz < hr; hz++)
                for (var hx = 0; hx < hr; hx++)
                {
                    var wx = WebX(pos.x + (hx + 0.5f) / hr * tamX);
                    var wz = z0 + (hz + 0.5f) / hr * tamZ;
                    chao[hz, hx] = Perto(Mathf.FloorToInt((wx - x0) / celula), Mathf.FloorToInt((wz - z0) / celula));
                }
            td.SetHoles(0, 0, chao);

            // As texturas.
            var temCamadas = camadas != null && camadas.Length >= 4 && Array.TrueForAll(camadas, c => c);
            if (temCamadas) td.terrainLayers = camadas;
            else
                td.terrainLayers = new[] { new TerrainLayer { diffuseTexture = TexturaGrama(256), tileSize = new Vector2(6, 6), name = "Grama gerada" } };
            var ar = Mathf.Max(tamX, tamZ) > 600 ? 1024 : 512;
            td.alphamapResolution = ar;
            var n = td.terrainLayers.Length;
            var alfa = new float[ar, ar, n];
            if (n == 1)
            {
                for (var az = 0; az < ar; az++)
                    for (var ax = 0; ax < ar; ax++) alfa[az, ax, 0] = 1;
            }
            else
            {
                var mata = new float[ar, ar];
                var terra = new float[ar, ar];
                var seixo = new float[ar, ar];
                // O texel da posição da web.
                Vector2 Texel(float wx, float wz) => new Vector2((-wx + transform.position.x - pos.x) / tamX * ar, (wz - z0) / tamZ * ar);
                void Disco(float[,] g, float wx, float wz, float raio, float valor)
                {
                    var t = Texel(wx, wz);
                    float rx = raio / tamX * ar, rz = raio / tamZ * ar;
                    int a0 = Mathf.Max(0, Mathf.FloorToInt(t.x - rx)), a1 = Mathf.Min(ar - 1, Mathf.CeilToInt(t.x + rx));
                    int b0 = Mathf.Max(0, Mathf.FloorToInt(t.y - rz)), b1 = Mathf.Min(ar - 1, Mathf.CeilToInt(t.y + rz));
                    for (var b = b0; b <= b1; b++)
                        for (var a = a0; a <= a1; a++)
                        {
                            float dx = (a + 0.5f - t.x) / rx, dz = (b + 0.5f - t.y) / rz;
                            var d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d >= 1) continue;
                            var v = valor * (1 - Mathf.SmoothStep(0.45f, 1f, d));
                            if (v > g[b, a]) g[b, a] = v;
                        }
                }
                foreach (var a in arvores)
                {
                    if (!(a is List<object> l) || l.Count < 4 || F(l[3]) >= 2) continue;
                    Disco(mata, F(l[0]), F(l[1]), 7.5f * F(l[2]), 0.9f);
                }
                void Beira(List<Vector2> pts, float meia, float valor)
                {
                    foreach (var p in Reamostrar(pts, 1.2f)) Disco(terra, p.x, p.y, meia + 1.6f, valor);
                }
                foreach (var t in trilhas) Beira(t, 1.75f, 0.55f);
                foreach (var p in passeios) Beira(p.p, p.l / 2, 0.35f);
                if (contornoLago.Count > 2)
                {
                    var orla = new List<Vector2>(contornoLago) { contornoLago[0] };
                    foreach (var p in Reamostrar(orla, 1f)) Disco(seixo, p.x, p.y, 3.2f, 1f);
                }
                for (var az = 0; az < ar; az++)
                    for (var ax = 0; ax < ar; ax++)
                    {
                        var wx = WebX(pos.x + (ax + 0.5f) / ar * tamX);
                        var wz = z0 + (az + 0.5f) / ar * tamZ;
                        // O fundo do lago: terra; a mata e a terra com manchas (não um carimbo liso).
                        var fundo = NaAgua(wx, wz) ? 1f : 0f;
                        var mancha = Mathf.PerlinNoise(wx * 0.07f + 13, wz * 0.07f + 7);
                        var m = mata[az, ax] * (0.65f + 0.5f * mancha);
                        var t = Mathf.Max(fundo, terra[az, ax] * (0.7f + 0.5f * Mathf.PerlinNoise(wx * 0.3f, wz * 0.3f)));
                        var s = seixo[az, ax];
                        var soma = m + t + s;
                        if (soma > 1)
                        {
                            m /= soma;
                            t /= soma;
                            s /= soma;
                            soma = 1;
                        }
                        alfa[az, ax, 0] = 1 - soma;
                        alfa[az, ax, 1] = m;
                        alfa[az, ax, 2] = t;
                        alfa[az, ax, 3] = s;
                    }
            }
            td.SetAlphamaps(0, 0, alfa);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terreno do parque";
            go.transform.SetParent(transform, true);
            go.transform.position = pos;
            terreno = go.GetComponent<Terrain>();
            if (materialTerreno) terreno.materialTemplate = materialTerreno;
            terreno.drawInstanced = true;
            terreno.heightmapPixelError = 3;
            terreno.basemapDistance = 350;
            terreno.shadowCastingMode = ShadowCastingMode.On;
            terreno.treeDistance = 900;
            terreno.treeBillboardDistance = 140;
            terreno.treeCrossFadeLength = 12;
            terreno.treeMaximumFullLODCount = 120;
        }

        // ------------------------------------------------------------ materiais

        Material matPiso, matGranito, matCorten, matAgua, matAguaClara, matConcreto, matSkate, matMadeira, matMetal, matPintado, matBorracha,
            matTronco, matCopa, matCopa2, matArbusto, matFlor, matLuz, matVidro, matTerra, matEscultura, matCoqueiroTronco, matCoqueiroFolha;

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
            matPiso = materialPiso ? materialPiso : Cor("Piso", new Color(0.86f, 0.84f, 0.8f), 0.2f);
            matGranito = Cor("Granito", new Color(0.74f, 0.73f, 0.7f), 0.3f);
            matCorten = Cor("Aço corten", new Color(0.55f, 0.27f, 0.13f), 0.35f, 0.4f);
            // A água do lago verde, como a das fotos; a do chafariz e dos espelhos, mais clara e azul.
            // Cores que não dependem do reflexo do céu: no navegador não há a sonda de reflexo, e uma água escura e
            // lisa demais fica preta.
            matAgua = Cor("Água do lago", new Color(0.3f, 0.45f, 0.38f), 0.72f, 0f);
            matAguaClara = Cor("Água clara", new Color(0.32f, 0.55f, 0.66f), 0.75f, 0f);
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
            matVidro = Cor("Vidro do gazebo", new Color(0.3f, 0.5f, 0.7f), 0.95f, 0.7f);
            matTerra = Cor("Terra do canteiro", new Color(0.24f, 0.17f, 0.11f), 0.05f);
            matEscultura = Cor("Escultura", new Color(0.12f, 0.12f, 0.13f), 0.55f, 0.6f);
            matCoqueiroTronco = Cor("Tronco do coqueiro", new Color(0.47f, 0.37f, 0.27f), 0.1f, 0, false);
            matCoqueiroFolha = Cor("Folha do coqueiro", new Color(0.22f, 0.45f, 0.16f), 0.15f);
            matLuz = Cor("Luz do poste", new Color(1f, 0.95f, 0.8f), 0.6f);
            matLuz.EnableKeyword("_EMISSION");
            matLuz.SetColor("_EmissionColor", new Color(1f, 0.9f, 0.7f) * 1.6f);
        }

        /// <summary>A textura da grama (sem os assets do Poly Haven): verdes variados, sem emenda, com touceiras mais escuras.</summary>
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

        /// <summary>Acumula triângulos (com normais duras por face) para uma malha só; o UV, se pedido, é o do plano (x, z) / `escalaUV`.</summary>
        sealed class Malha
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<int> t = new List<int>();
            readonly List<Vector2> uv = new List<Vector2>();
            public float escalaUV = 2f;

            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                var k = v.Count;
                v.Add(a);
                v.Add(b);
                v.Add(c);
                // O UV pelo plano dominante da face: o piso pelo (x, z); as paredes pelo lado e pela altura.
                var n = Vector3.Cross(b - a, c - a);
                foreach (var p in new[] { a, b, c })
                    uv.Add(Mathf.Abs(n.y) >= Mathf.Max(Mathf.Abs(n.x), Mathf.Abs(n.z)) ? new Vector2(p.x, p.z) / escalaUV
                        : Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector2(p.z, p.y) / escalaUV : new Vector2(p.x, p.y) / escalaUV);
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

            /// <summary>Anel (coroa) de `r0` a `r1`, do ângulo a0 ao a1, da altura y0 à y1: as paredes, o topo e o fundo.</summary>
            public void Coroa(Vector3 c, float r0, float r1, float y0, float y1, float a0 = 0, float a1 = Mathf.PI * 2, int lados = 48)
            {
                var n = Mathf.Max(2, Mathf.CeilToInt(lados * Mathf.Abs(a1 - a0) / (Mathf.PI * 2)));
                Vector3 P(float a, float r, float y) => c + new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
                for (var k = 0; k < n; k++)
                {
                    float b0 = Mathf.Lerp(a0, a1, (float)k / n), b1 = Mathf.Lerp(a0, a1, (float)(k + 1) / n);
                    Quad(P(b0, r0, y1), P(b0, r1, y1), P(b1, r1, y1), P(b1, r0, y1));
                    Quad(P(b0, r1, y0), P(b1, r1, y0), P(b1, r1, y1), P(b0, r1, y1));
                    Quad(P(b1, r0, y0), P(b0, r0, y0), P(b0, r0, y1), P(b1, r0, y1));
                }
                if (Mathf.Abs(a1 - a0) < Mathf.PI * 2 - 0.01f)
                    foreach (var a in new[] { a0, a1 })
                        Quad(P(a, r0, y0), P(a, r1, y0), P(a, r1, y1), P(a, r0, y1));
            }

            /// <summary>Disco (topo em `y`, saia até `fundo`).</summary>
            public void Disco(Vector3 c, float raio, float y, float fundo, int lados = 48)
            {
                for (var k = 0; k < lados; k++)
                {
                    float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                    var p0 = new Vector3(Mathf.Sin(a0) * raio, 0, Mathf.Cos(a0) * raio);
                    var p1 = new Vector3(Mathf.Sin(a1) * raio, 0, Mathf.Cos(a1) * raio);
                    Tri(c + Vector3.up * y, c + p1 + Vector3.up * y, c + p0 + Vector3.up * y);
                    Quad(c + p0 + Vector3.up * y, c + p1 + Vector3.up * y, c + p1 + Vector3.up * fundo, c + p0 + Vector3.up * fundo);
                }
            }

            /// <summary>Esfera achatada (elipsoide), com as faces um pouco tortas (copa, arbusto, escultura).</summary>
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
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }

            public int Vertices => v.Count;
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

        // ------------------------------------------------------------ caminhos

        /// <summary>
        /// Um caminho: a faixa de piso (largura 2 × `meia`) colada no terreno, com os vértices compartilhados (a faixa
        /// curva sem facetas) e o UV em metros, e a borda dos dois lados (corten nas trilhas, granito nos passeios).
        /// </summary>
        void Caminho(List<Vector2> pts, float meia, Material matBorda, float alturaBorda, bool fechado = false)
        {
            var p = Reamostrar(pts, 1.25f);
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            var borda = new Malha();
            const float folga = 0.06f, lamina = 0.06f;
            var andou = 0f;
            for (var k = 0; k < p.Count; k++)
            {
                if (k > 0) andou += Vector2.Distance(p[k], p[k - 1]);
                var n = Normal(p, k, fechado);
                for (var s = -1; s <= 1; s += 2)
                {
                    float x = p[k].x + n.x * meia * s, z = p[k].y + n.y * meia * s;
                    // O piso pega a altura mais alta entre o meio e a beira (não afunda na encosta).
                    var y = Mathf.Max(Altura(x, z), Altura(p[k].x, p[k].y)) + folga;
                    v.Add(new Vector3(x, y, z));
                    uv.Add(new Vector2((s + 1) * meia / 2f / 2f, andou / 2f));
                }
                if (k == 0) continue;
                var b = v.Count - 4;
                tri.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
                // A borda: uma lâmina em cada lado.
                var na = Normal(p, k - 1, fechado);
                foreach (var s in new[] { -1f, 1f })
                {
                    Vector3 Q(Vector2 c, Vector2 nn, float lado, float acima) { var x = c.x + nn.x * lado; var z = c.y + nn.y * lado; return new Vector3(x, Mathf.Max(Altura(x, z), Altura(c.x, c.y)) + acima, z); }
                    float l0 = (meia + lamina) * s - lamina, l1 = (meia + lamina) * s + lamina;
                    borda.Quad(Q(p[k - 1], na, l0, alturaBorda), Q(p[k], n, l0, alturaBorda), Q(p[k], n, l1, alturaBorda), Q(p[k - 1], na, l1, alturaBorda));
                    borda.Quad(Q(p[k - 1], na, l0, -0.1f), Q(p[k], n, l0, -0.1f), Q(p[k], n, l0, alturaBorda), Q(p[k - 1], na, l0, alturaBorda));
                    borda.Quad(Q(p[k], n, l1, -0.1f), Q(p[k - 1], na, l1, -0.1f), Q(p[k - 1], na, l1, alturaBorda), Q(p[k], n, l1, alturaBorda));
                }
            }
            if (tri.Count == 0) return;
            var m = new Mesh { name = "Caminho", indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            var go = Objeto(meia > 2 ? "Passeio" : "Trilha", m, matPiso);
            go.AddComponent<MeshCollider>().sharedMesh = m;
            Finalizar("Borda", borda, matBorda, false);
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
        static Vector2 Normal(List<Vector2> p, int k, bool fechado = false)
        {
            Vector2 d;
            if (fechado && (k == 0 || k == p.Count - 1)) d = p[1] - p[p.Count - 2];
            else d = p[Mathf.Min(p.Count - 1, k + 1)] - p[Mathf.Max(0, k - 1)];
            if (d.sqrMagnitude < 1e-6f) d = Vector2.up;
            d.Normalize();
            return new Vector2(d.y, -d.x);
        }

        // ------------------------------------------------------------ árvores

        readonly List<Matrix4x4> instTroncos = new List<Matrix4x4>(), instCopas = new List<Matrix4x4>(), instCopas2 = new List<Matrix4x4>();
        readonly List<Matrix4x4> instCoqueiros = new List<Matrix4x4>();
        Mesh malhaTronco, malhaCopa, malhaCopa2, malhaCoqueiroTronco, malhaCoqueiroFolha;

        /// <summary>
        /// Os plátanos como árvores do terreno (o SpeedTree com LOD e billboard ao longe), ou low-poly sem o modelo; os
        /// coqueiros por instância. Cada tronco ganha um colisor.
        /// </summary>
        void Arvores(List<object> lista)
        {
            var rnd = new System.Random(9);
            var troncos = new GameObject("Troncos (colisores)");
            troncos.transform.SetParent(transform, false);
            var prototipos = new List<GameObject>();
            if (arvoresModelo != null) foreach (var a in arvoresModelo) if (a) prototipos.Add(a);
            var noTerreno = terreno && prototipos.Count > 0;
            var inst = new List<TreeInstance>();
            var td = terreno ? terreno.terrainData : null;
            foreach (var a in lista)
            {
                if (!(a is List<object> l) || l.Count < 4) continue;
                float x = F(l[0]), z = F(l[1]), s = F(l[2]);
                var tipo = (int)F(l[3]);
                var pos = Mundo(x, Altura(x, z) - 0.05f, z);
                var giro = (float)rnd.NextDouble() * 360;
                var c = troncos.AddComponent<CapsuleCollider>();
                c.center = troncos.transform.InverseTransformPoint(pos) + new Vector3(0, 2f * s, 0);
                c.height = 4f * s;
                c.radius = (tipo == 2 ? 0.25f : 0.4f) * s;
                if (tipo == 2)
                {
                    instCoqueiros.Add(Matrix4x4.TRS(pos, Quaternion.Euler(0, giro, 0), Vector3.one * s));
                    continue;
                }
                if (noTerreno)
                {
                    var rel = pos - terreno.transform.position;
                    inst.Add(new TreeInstance
                    {
                        position = new Vector3(rel.x / td.size.x, 0, rel.z / td.size.z),
                        prototypeIndex = Mathf.Min(tipo, prototipos.Count - 1),
                        widthScale = s,
                        heightScale = s * (0.9f + (float)rnd.NextDouble() * 0.25f),
                        rotation = giro * Mathf.Deg2Rad,
                        color = Color.white,
                        lightmapColor = Color.white,
                    });
                    continue;
                }
                var q = Quaternion.Euler(0, giro, 0);
                var esc = Vector3.one * s * (0.9f + (float)rnd.NextDouble() * 0.3f);
                instTroncos.Add(Matrix4x4.TRS(pos, q, esc));
                instCopas.Add(Matrix4x4.TRS(pos, q, esc));
                instCopas2.Add(Matrix4x4.TRS(pos, q * Quaternion.Euler(0, 140, 0), esc));
            }
            if (noTerreno)
            {
                td.treePrototypes = prototipos.ConvertAll(p => new TreePrototype { prefab = p }).ToArray();
                td.SetTreeInstances(inst.ToArray(), true);
            }
            if (instTroncos.Count > 0)
            {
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
            if (instCoqueiros.Count > 0) Coqueiro();
        }

        /// <summary>O coqueiro: o tronco curvo em anéis e nove folhas compridas que caem em arco, com os folíolos.</summary>
        void Coqueiro()
        {
            var tronco = new Malha();
            const float alt = 8f;
            Vector3 Eixo(float t) => new Vector3(Mathf.Sin(t * 1.2f) * 0.9f, t * alt, Mathf.Sin(t * 0.8f) * 0.3f);
            const int aneis = 10;
            for (var k = 0; k < aneis; k++)
            {
                float t0 = (float)k / aneis, t1 = (float)(k + 1) / aneis;
                tronco.Cilindro(Eixo(t0), Eixo(t1), Mathf.Lerp(0.24f, 0.15f, t0), 7);
            }
            malhaCoqueiroTronco = tronco.Fazer("Coqueiro (tronco)");
            var folha = new Malha();
            var topo = Eixo(1);
            for (var f = 0; f < 9; f++)
            {
                var a = f * Mathf.PI * 2 / 9 + (f % 2) * 0.2f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var lado = new Vector3(-d.z, 0, d.x);
                const int seg = 8;
                const float comp = 3.6f;
                for (var s = 0; s < seg; s++)
                {
                    float u0 = (float)s / seg, u1 = (float)(s + 1) / seg;
                    // O arco da folha: sobe um pouco e cai na ponta.
                    Vector3 P(float u) => topo + d * (u * comp) + Vector3.up * (Mathf.Sin(u * Mathf.PI * 0.8f) * 0.7f - u * u * 1.6f);
                    float l0 = Mathf.Sin(u0 * Mathf.PI) * 0.55f + 0.05f, l1 = Mathf.Sin(u1 * Mathf.PI) * 0.55f + 0.05f;
                    // Os folíolos, um pouco caídos para os dois lados (a folha tem volume, não é uma lâmina reta).
                    folha.Quad(P(u0), P(u1), P(u1) + lado * l1 - Vector3.up * 0.18f, P(u0) + lado * l0 - Vector3.up * 0.18f);
                    folha.Quad(P(u0) - lado * l0 - Vector3.up * 0.18f, P(u1) - lado * l1 - Vector3.up * 0.18f, P(u1), P(u0));
                }
            }
            malhaCoqueiroFolha = folha.Fazer("Coqueiro (folhas)");
        }

        // ------------------------------------------------------------ plantas, pedras e mobiliário

        /// <summary>As instâncias de cada modelo (plantas, pedras), com a posição para o corte pela distância.</summary>
        sealed class Grupo
        {
            public ModeloParque modelo;
            public Mesh malhaProc;
            public Material matProc;
            public readonly List<Matrix4x4> m = new List<Matrix4x4>();
            public readonly List<Vector3> p = new List<Vector3>();
            public int Count => m.Count;
        }

        readonly Dictionary<string, Grupo> instPlantas = new Dictionary<string, Grupo>();
        readonly Dictionary<string, Grupo> instPedras = new Dictionary<string, Grupo>();
        readonly Dictionary<string, Grupo> instMobilia = new Dictionary<string, Grupo>();

        ModeloParque Modelo(string nome)
        {
            if (modelos == null) return null;
            foreach (var m in modelos) if (m != null && m.nome == nome && m.malha && m.materiais != null && m.materiais.Length > 0) return m;
            return null;
        }

        Mesh malhaArbusto, malhaFlor, malhaPedra;

        /// <summary>O grupo do modelo; sem o modelo do Poly Haven, uma forma procedural (moita, flores ou pedra).</summary>
        Grupo GrupoDe(Dictionary<string, Grupo> dic, string nome)
        {
            if (dic.TryGetValue(nome, out var g)) return g;
            g = new Grupo { modelo = Modelo(nome) };
            if (g.modelo == null)
            {
                if (nome.StartsWith("rock"))
                {
                    if (!malhaPedra) { var mp = new Malha(); mp.Bolha(Vector3.up * 0.2f, new Vector3(0.7f, 0.45f, 0.55f), 7, 8, 5); malhaPedra = mp.Fazer("Pedra"); }
                    g.malhaProc = malhaPedra;
                    g.matProc = matGranito;
                }
                else if (nome.StartsWith("flower") || nome.Contains("sorrel"))
                {
                    if (!malhaFlor)
                    {
                        var mf = new Malha();
                        for (var k = 0; k < 5; k++) mf.Bolha(new Vector3(Mathf.Cos(k * 1.26f) * 0.3f, 0.3f, Mathf.Sin(k * 1.26f) * 0.3f), new Vector3(0.14f, 0.12f, 0.14f), 20 + k, 6, 4);
                        mf.Bolha(Vector3.up * 0.15f, new Vector3(0.45f, 0.25f, 0.45f), 30, 8, 5);
                        malhaFlor = mf.Fazer("Flores");
                    }
                    g.malhaProc = malhaFlor;
                    g.matProc = matFlor;
                }
                else
                {
                    if (!malhaArbusto) { var mb = new Malha(); mb.Bolha(Vector3.up * 0.35f, new Vector3(0.7f, 0.55f, 0.7f), 3); malhaArbusto = mb.Fazer("Arbusto"); }
                    g.malhaProc = malhaArbusto;
                    g.matProc = matArbusto;
                }
            }
            dic[nome] = g;
            return g;
        }

        /// <summary>Plantas ou pedras: [x, z, tipo, escala, rumo] do parque.json, com `tipos` os nomes dos modelos.</summary>
        void Plantas(List<object> lista, string[] tipos, Dictionary<string, Grupo> dic)
        {
            if (tipos == null || tipos.Length == 0) return;
            foreach (var o in lista)
            {
                if (!(o is List<object> l) || l.Count < 5) continue;
                float x = F(l[0]), z = F(l[1]), s = F(l[3]), rumo = F(l[4]);
                var tipo = Mathf.Clamp((int)F(l[2]), 0, tipos.Length - 1);
                var g = GrupoDe(dic, tipos[tipo]);
                var pos = Mundo(x, Chao(x, z) - 0.03f, z);
                g.m.Add(Matrix4x4.TRS(pos, Quaternion.Euler(0, -rumo * Mathf.Rad2Deg, 0), Vector3.one * s));
                g.p.Add(pos);
            }
        }

        /// <summary>Bancos (1), mesas (2) ou postes (3): o modelo do Poly Haven, ou o procedural; cada um com colisor.</summary>
        void Mobiliario(List<object> lista, string nome, int tipo)
        {
            var modelo = Modelo(nome);
            var colisores = new GameObject(nome + " (colisores)");
            colisores.transform.SetParent(transform, false);
            var madeira = new Malha();
            var concreto = new Malha();
            var metal = new Malha();
            var luz = new Malha();
            foreach (var o in lista)
            {
                if (!(o is List<object> l) || l.Count < 2) continue;
                float x = F(l[0]), z = F(l[1]), rumo = l.Count > 2 ? F(l[2]) : 0;
                var y = Chao(x, z);
                if (modelo != null)
                {
                    var g = GrupoDe(instMobilia, nome);
                    var pos = Mundo(x, y, z);
                    var q = Quaternion.Euler(0, -rumo * Mathf.Rad2Deg + modelo.giro, 0);
                    g.m.Add(Matrix4x4.TRS(pos, q, Vector3.one));
                    g.p.Add(pos);
                    // O colisor: a caixa da malha (o poste, só a haste).
                    var b = modelo.malha.bounds;
                    var filho = new GameObject("c");
                    filho.transform.SetParent(colisores.transform, false);
                    filho.transform.SetPositionAndRotation(pos, q);
                    var bc = filho.AddComponent<BoxCollider>();
                    bc.center = tipo == 3 ? new Vector3(0, b.size.y / 2, 0) : b.center;
                    bc.size = tipo == 3 ? new Vector3(0.25f, b.size.y, 0.25f) : b.size;
                    continue;
                }
                var c = new Vector3(x, y, z);
                if (tipo == 1) Banco(madeira, concreto, c, rumo);
                else if (tipo == 2)
                {
                    var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
                    madeira.Caixa(c + Vector3.up * 0.75f, new Vector3(0.9f, 0.03f, 0.45f), rumo);
                    foreach (var s in new[] { -0.75f, 0.75f }) madeira.Caixa(c + f * s + Vector3.up * 0.45f, new Vector3(0.9f, 0.03f, 0.15f), rumo);
                    concreto.Caixa(c + Vector3.up * 0.37f, new Vector3(0.12f, 0.37f, 0.12f), rumo);
                }
                else
                {
                    metal.Cilindro(c, c + Vector3.up * 4.2f, 0.06f, 6);
                    luz.Cilindro(c + Vector3.up * 4.2f, c + Vector3.up * 4.55f, 0.22f, 10);
                }
            }
            Finalizar(nome + " (madeira)", madeira, matMadeira, true);
            Finalizar(nome + " (concreto)", concreto, matConcreto, true);
            Finalizar(nome + " (metal)", metal, matMetal, true);
            Finalizar(nome + " (luz)", luz, matLuz, false);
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

        // ------------------------------------------------------------ desenho por instância

        void Update()
        {
            if (!Pronto) return;
            Desenhar(malhaTronco, matTronco, instTroncos);
            Desenhar(malhaCopa, matCopa, instCopas);
            Desenhar(malhaCopa2, matCopa2, instCopas2);
            Desenhar(malhaCoqueiroTronco, matCoqueiroTronco, instCoqueiros);
            Desenhar(malhaCoqueiroFolha, matCoqueiroFolha, instCoqueiros);
            var cam = Camera.main;
            if (!cam) return;
            var olho = cam.transform.position;
            foreach (var g in instPlantas.Values) DesenharPerto(g, olho, alcancePlantas);
            foreach (var g in instPedras.Values) DesenharPerto(g, olho, alcancePlantas);
            foreach (var g in instMobilia.Values) DesenharPerto(g, olho, alcancePlantas * 2.5f);
        }

        static readonly Matrix4x4[] lote = new Matrix4x4[1023];
        readonly List<Matrix4x4> visiveis = new List<Matrix4x4>();

        static void Desenhar(Mesh m, Material mat, List<Matrix4x4> inst, int sub = 0)
        {
            if (!m || !mat || inst.Count == 0) return;
            var rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (var k = 0; k < inst.Count; k += 1023)
            {
                var n = Mathf.Min(1023, inst.Count - k);
                inst.CopyTo(k, lote, 0, n);
                Graphics.RenderMeshInstanced(rp, m, sub, lote, n);
            }
        }

        /// <summary>Só as instâncias a menos de `alcance` m do olho (as plantas somem ao longe, onde ninguém as vê).</summary>
        void DesenharPerto(Grupo g, Vector3 olho, float alcance)
        {
            visiveis.Clear();
            var a2 = alcance * alcance;
            for (var k = 0; k < g.p.Count; k++)
                if ((g.p[k] - olho).sqrMagnitude < a2) visiveis.Add(g.m[k]);
            if (visiveis.Count == 0) return;
            if (g.modelo != null)
                for (var s = 0; s < g.modelo.malha.subMeshCount && s < g.modelo.materiais.Length; s++) Desenhar(g.modelo.malha, g.modelo.materiais[s], visiveis, s);
            else Desenhar(g.malhaProc, g.matProc, visiveis);
        }
    }
}
