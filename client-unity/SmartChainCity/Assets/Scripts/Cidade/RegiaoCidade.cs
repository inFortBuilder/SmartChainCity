// O terreno da região: a base da cidade e o que fica em volta dela, numa grade de 3 × 3 Unity Terrains do tamanho da
// base (34,6 km cada). No meio, a cidade: o chão logo abaixo das ruas, com grama aparada nos lotes e campo nativo (com
// as árvores do regiao.json) onde não tem lote nem rua, e as primeiras colinas onde não há nada construído. Em volta:
// a faixa rural (lavouras e pasto), as colinas, as serras (mais altas ao sul, com o maciço do Monte Diablo, como na
// Pittsburg real) e a baía, que continua para fora da base pelas bordas onde a água chega. Perto da câmera, pedras,
// flores, arbustos e troncos caídos (modelos CC0 do Poly Haven), por instância.
//
// Entram o regiao.json e o regiao-cidade.png (tools/scc-builder/bin/city-region.js): o mapa do que é livre, parque,
// lote, rua ou água dentro da base. O relevo de fora é calculado aqui (ruído de Perlin, sempre o mesmo), para não
// baixar megabytes de alturas.
//
// PREMISSAS: o chão da cidade 10 cm abaixo das ruas (o avatar pisa no plano das ruas e a grama fica rente); perto da
// água o chão desce para baixo do espelho d'água; o relevo só sobe longe do que é construído (ondulação a partir de
// 120 m, colinas a partir de 400 m, serras a partir de 1,2 km); serras de até ~1 km e o Monte Diablo com ~1,2 km;
// lavouras em talhões de 240 m × 170 m na faixa de 250 m a 3,5 km da cidade; até 2.200 árvores por terreno de fora;
// as plantas e as pedras só até `alcanceProps` m da câmera.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class RegiaoCidade : MonoBehaviour
    {
        public CidadePittsburg cidade;
        [Tooltip("URP Terrain/Lit (o mesmo do parque).")]
        public Material materialTerreno;
        [Tooltip("0 grama aparada, 1 pasto, 2 encosta com pedra, 3 rocha, 4 lavoura (Poly Haven).")]
        public TerrainLayer[] camadas;
        [Tooltip("Os plátanos (SpeedTree): 0 verde, 1 alaranjado.")]
        public GameObject[] arvoresModelo;
        [Tooltip("Pedras, flores, arbustos e troncos (Poly Haven), pelo nome do modelo.")]
        public ModeloParque[] modelos;
        public float alcanceProps = 160f;

        public bool Pronto { get; private set; }

        // 67 m por vértice: a cidade é plana e as serras ficam longe (1025 deixava a montagem 4 vezes mais lenta).
        const int Res = 513;
        const float HMin = -8f, HMax = 1600f;
        static float BaseY => CidadePittsburg.AlturaRuas - 0.1f;

        float lado;
        int nMapa;
        byte[] mapa; // a classe de cada célula da base (0 livre, 40 parque, 85 lote, 170 rua, 255 água)
        // O campo de distância ao construído (lote, rua, parque e água), em grade grossa sobre a região toda.
        const float Grosso = 200f;
        int nG;
        float[] dist;
        float[] agua; // a água dos canais de fora da base (0 a 1), na mesma grade grossa
        readonly List<Terrain> terrenos = new List<Terrain>();

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            byte[] json = null, png = null;
            yield return Baixar("regiao.json", b => json = b);
            if (json == null)
            {
                Debug.Log("[Região] sem regiao.json: rode o tools/scc-builder/bin/city-region.js.");
                yield break;
            }
            var raw = Servicos.Json.Ler(System.Text.Encoding.UTF8.GetString(json));
            lado = (float)Servicos.Json.Numero(raw, "lado", 34600);
            yield return Baixar(Servicos.Json.Texto(raw, "mapa", "regiao-cidade.png"), b => png = b);
            if (png == null) yield break;
            var t0 = Time.realtimeSinceStartup;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(png);
            nMapa = tex.width;
            var px = tex.GetPixels32();
            Destroy(tex);
            mapa = new byte[nMapa * nMapa];
            // O PNG vem de cima para baixo (linha 0 = z menor) e o Texture2D de baixo para cima: inverte as linhas.
            for (var j = 0; j < nMapa; j++)
                for (var i = 0; i < nMapa; i++)
                    mapa[j * nMapa + i] = px[(nMapa - 1 - j) * nMapa + i].r;
            Campos();
            yield return null;
            // A cidade primeiro (é onde o jogador está); depois as oito de volta, uma por quadro.
            var ordem = new List<(int, int)> { (0, 0) };
            for (var tj = -1; tj <= 1; tj++)
                for (var ti = -1; ti <= 1; ti++)
                    if (ti != 0 || tj != 0) ordem.Add((ti, tj));
            var porTile = new Dictionary<(int, int), Terrain>();
            foreach (var (ti, tj) in ordem)
            {
                var t = Tile(ti, tj, ti == 0 && tj == 0 ? Servicos.Json.Lista(raw, "arvores") : null);
                porTile[(ti, tj)] = t;
                yield return null;
            }
            // Os vizinhos: o LOD costura as bordas. Unity: a esquerda é o x menor (o x da web é espelhado).
            foreach (var kv in porTile)
            {
                var (ti, tj) = kv.Key;
                Terrain T(int a, int b) => porTile.TryGetValue((a, b), out var v) ? v : null;
                kv.Value.SetNeighbors(T(ti + 1, tj), T(ti, tj + 1), T(ti - 1, tj), T(ti, tj - 1));
            }
            Baia();
            // O chão antigo (o quadrado da base e as manchas de terra do OSM) fica embaixo do terreno: some.
            foreach (var antigo in new[] { "ground", "land" })
                if (cidade.Camadas.TryGetValue(antigo, out var go)) go.SetActive(false);
            Pronto = true;
            Debug.Log($"[Região] {terrenos.Count} terrenos de {lado / 1000:0.0} km, a cidade com {nMapa}² células, em {Time.realtimeSinceStartup - t0:0.0} s");
        }

        IEnumerator Baixar(string arquivo, Action<byte[]> pronto)
        {
            using (var req = UnityWebRequest.Get(cidade.UrlDe(arquivo)))
            {
                yield return req.SendWebRequest();
                pronto(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
            }
        }

        // ------------------------------------------------------------ o mapa da cidade

        /// <summary>A classe no ponto da web (dentro da base), ou 0 (livre) fora dela.</summary>
        byte Classe(float x, float z)
        {
            var i = Mathf.FloorToInt((x + lado / 2) / lado * nMapa);
            var j = Mathf.FloorToInt((z + lado / 2) / lado * nMapa);
            return i < 0 || j < 0 || i >= nMapa || j >= nMapa ? (byte)0 : mapa[j * nMapa + i];
        }

        bool NaBase(float x, float z) => Mathf.Abs(x) < lado / 2 && Mathf.Abs(z) < lado / 2;

        /// <summary>
        /// Os campos da grade grossa (200 m): a distância ao construído (lote, rua, parque, água e os canais de fora) e a
        /// água dos canais, que continuam a baía para fora da base pelas bordas oeste e leste.
        /// </summary>
        void Campos()
        {
            var regiao = lado * 3;
            nG = Mathf.CeilToInt(regiao / Grosso);
            dist = new float[nG * nG];
            agua = new float[nG * nG];
            const float longe = 1e9f;
            for (var k = 0; k < dist.Length; k++) dist[k] = longe;
            // O construído dentro da base.
            for (var j = 0; j < nMapa; j++)
                for (var i = 0; i < nMapa; i++)
                {
                    if (mapa[j * nMapa + i] == 0) continue;
                    float x = -lado / 2 + (i + 0.5f) * lado / nMapa, z = -lado / 2 + (j + 0.5f) * lado / nMapa;
                    dist[G(x, z)] = 0;
                }
            // Os canais: as corridas de água nas bordas oeste e leste do mapa seguem para fora, estreitando e serpenteando.
            foreach (var lado0 in new[] { -1, 1 })
            {
                var col = lado0 < 0 ? 1 : nMapa - 2;
                var j = 0;
                while (j < nMapa)
                {
                    if (mapa[j * nMapa + col] != 255) { j++; continue; }
                    var ini = j;
                    while (j < nMapa && mapa[j * nMapa + col] == 255) j++;
                    float z1 = -lado / 2 + ini * lado / nMapa, z2 = -lado / 2 + j * lado / nMapa;
                    if (z2 - z1 < 300) continue;
                    float zc = (z1 + z2) / 2, meia = (z2 - z1) / 2;
                    for (var gi = 0; gi < nG; gi++)
                    {
                        var x = -regiao / 2 + (gi + 0.5f) * Grosso;
                        var alem = lado0 < 0 ? -lado / 2 - x : x - lado / 2;
                        if (alem <= 0) continue;
                        var m = meia * Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(alem / 30000f));
                        var c = zc + Mathf.Sin(alem / 4500f) * 900f;
                        for (var gj = 0; gj < nG; gj++)
                        {
                            var z = -regiao / 2 + (gj + 0.5f) * Grosso;
                            var f = 1 - Mathf.SmoothStep(0, 1, (Mathf.Abs(z - c) - m) / Grosso + 0.5f);
                            if (f <= 0) continue;
                            var k = gj * nG + gi;
                            agua[k] = Mathf.Max(agua[k], f);
                            if (f > 0.5f) dist[k] = 0;
                        }
                    }
                }
            }
            // A distância (chamfer em dois passes), em metros.
            float d1 = Grosso, d2 = Grosso * 1.4142f;
            for (var j = 0; j < nG; j++)
                for (var i = 0; i < nG; i++)
                {
                    var k = j * nG + i;
                    var d = dist[k];
                    if (i > 0) d = Mathf.Min(d, dist[k - 1] + d1);
                    if (j > 0) d = Mathf.Min(d, dist[k - nG] + d1);
                    if (i > 0 && j > 0) d = Mathf.Min(d, dist[k - nG - 1] + d2);
                    if (i < nG - 1 && j > 0) d = Mathf.Min(d, dist[k - nG + 1] + d2);
                    dist[k] = d;
                }
            for (var j = nG - 1; j >= 0; j--)
                for (var i = nG - 1; i >= 0; i--)
                {
                    var k = j * nG + i;
                    var d = dist[k];
                    if (i < nG - 1) d = Mathf.Min(d, dist[k + 1] + d1);
                    if (j < nG - 1) d = Mathf.Min(d, dist[k + nG] + d1);
                    if (i < nG - 1 && j < nG - 1) d = Mathf.Min(d, dist[k + nG + 1] + d2);
                    if (i > 0 && j < nG - 1) d = Mathf.Min(d, dist[k + nG - 1] + d2);
                    dist[k] = d;
                }
        }

        int G(float x, float z)
        {
            var regiao = lado * 3;
            var i = Mathf.Clamp(Mathf.FloorToInt((x + regiao / 2) / Grosso), 0, nG - 1);
            var j = Mathf.Clamp(Mathf.FloorToInt((z + regiao / 2) / Grosso), 0, nG - 1);
            return j * nG + i;
        }

        /// <summary>Um campo da grade grossa no ponto da web, bilinear.</summary>
        float Grade(float[] campo, float x, float z)
        {
            var regiao = lado * 3;
            float fi = (x + regiao / 2) / Grosso - 0.5f, fj = (z + regiao / 2) / Grosso - 0.5f;
            int i = Mathf.Clamp(Mathf.FloorToInt(fi), 0, nG - 2), j = Mathf.Clamp(Mathf.FloorToInt(fj), 0, nG - 2);
            float u = Mathf.Clamp01(fi - i), v = Mathf.Clamp01(fj - j);
            return Mathf.Lerp(Mathf.Lerp(campo[j * nG + i], campo[j * nG + i + 1], u), Mathf.Lerp(campo[(j + 1) * nG + i], campo[(j + 1) * nG + i + 1], u), v);
        }

        // ------------------------------------------------------------ o relevo

        static float S(float e0, float e1, float v) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((v - e0) / (e1 - e0)));

        static float Fbm(float x, float z, int oitavas)
        {
            float s = 0, a = 0.5f, t = 0;
            for (var o = 0; o < oitavas; o++)
            {
                s += Mathf.PerlinNoise(x, z) * a;
                t += a;
                x = x * 2.03f + 17.1f;
                z = z * 2.03f + 9.7f;
                a *= 0.5f;
            }
            return s / t;
        }

        /// <summary>Ruído de cumeeiras (as cristas das serras): 1 − |2p − 1| ao quadrado, com as oitavas pesando pelas de cima.</summary>
        static float Cumeeiras(float x, float z, int oitavas)
        {
            float s = 0, a = 0.5f, t = 0, peso = 1;
            for (var o = 0; o < oitavas; o++)
            {
                var r = 1 - Mathf.Abs(2 * Mathf.PerlinNoise(x, z) - 1);
                r *= r * peso;
                peso = Mathf.Clamp01(r * 1.6f);
                s += r * a;
                t += a;
                x = x * 2.07f + 31.3f;
                z = z * 2.07f + 5.9f;
                a *= 0.5f;
            }
            return s / t;
        }

        /// <summary>A altura do chão (m, acima do chão da cidade) no ponto da web.</summary>
        public float Altura(float x, float z)
        {
            var db = Grade(dist, x, z);
            var a = Grade(agua, x, z);
            var ondula = (Fbm(x * 0.0014f + 11.3f, z * 0.0014f + 7.1f, 2) - 0.5f) * 8f * S(120, 600, db);
            var colinas = Fbm(x * 0.00035f + 3.7f, z * 0.00035f + 5.3f, 4) * 220f * S(400, 2500, db);
            var crista = Cumeeiras(x * 0.00016f + 17.2f, z * 0.00016f + 23.4f, 5);
            // As serras: fortes ao sul (z maior), médias a leste e oeste, baixas ao norte, depois da baía.
            var peso = Mathf.Max(S(5000, 24000, z), S(15000, 38000, Mathf.Abs(x)) * 0.6f, S(-16000, -34000, z) * 0.4f);
            var serra = Mathf.Pow(crista, 1.5f) * 950f * peso;
            // O maciço do Monte Diablo, a sudoeste da cidade.
            float dx = x + 9000f, dz = z - 24000f;
            var diablo = Mathf.Exp(-(dx * dx + dz * dz) / (2 * 7000f * 7000f)) * (950f + 300f * crista);
            var h = ondula + colinas + (serra + diablo) * S(1200, 6000, db);
            if (NaBase(x, z))
            {
                // Rente à água, o chão desce para baixo do espelho d'água (a margem da água é a do mapa).
                if (PertoDaAgua(x, z)) return -0.6f;
            }
            return Mathf.Lerp(h, -6f, a);
        }

        bool PertoDaAgua(float x, float z)
        {
            var c = lado / nMapa;
            for (var dj = -1; dj <= 1; dj++)
                for (var di = -1; di <= 1; di++)
                    if (Classe(x + di * c, z + dj * c) == 255) return true;
            return false;
        }

        // ------------------------------------------------------------ um terreno

        Terrain Tile(int ti, int tj, List<object> arvoresCidade)
        {
            var cidadeTile = ti == 0 && tj == 0;
            var td = new TerrainData { name = $"Região {ti},{tj}", heightmapResolution = Res };
            td.size = new Vector3(lado, HMax - HMin, lado);
            // O canto (Unity): o x da web é espelhado, então o x menor do Unity é o x maior da web.
            var pos = new Vector3(-(ti + 0.5f) * lado, BaseY + HMin, (tj - 0.5f) * lado);
            float WebX(float ux) => -ux;
            var alt = new float[Res, Res];
            var bruto = new float[Res * Res];
            for (var hz = 0; hz < Res; hz++)
                for (var hx = 0; hx < Res; hx++)
                {
                    var x = WebX(pos.x + hx / (float)(Res - 1) * lado);
                    var z = pos.z + hz / (float)(Res - 1) * lado;
                    var h = Altura(x, z);
                    bruto[hz * Res + hx] = h;
                    alt[hz, hx] = Mathf.Clamp01((h - HMin) / (HMax - HMin));
                }
            td.SetHeights(0, 0, alt);

            // As texturas: o mapa da cidade no meio; a altura, a inclinação e as lavouras em volta.
            var temCamadas = camadas != null && camadas.Length >= 5 && Array.TrueForAll(camadas, c => c);
            if (temCamadas) td.terrainLayers = camadas;
            var nCam = temCamadas ? camadas.Length : 0;
            if (nCam > 0)
            {
                var ar = cidadeTile ? 2048 : 512;
                td.alphamapResolution = ar;
                var passo = lado / (Res - 1);
                // A inclinação em cada vértice (diferença central), interpolada depois: por célula, ela saía em quadrados.
                var inclV = new float[Res * Res];
                for (var vz = 0; vz < Res; vz++)
                    for (var vx = 0; vx < Res; vx++)
                    {
                        int xa = Mathf.Max(0, vx - 1), xb = Mathf.Min(Res - 1, vx + 1), za = Mathf.Max(0, vz - 1), zb = Mathf.Min(Res - 1, vz + 1);
                        var gx = (bruto[vz * Res + xb] - bruto[vz * Res + xa]) / ((xb - xa) * passo);
                        var gz = (bruto[zb * Res + vx] - bruto[za * Res + vx]) / ((zb - za) * passo);
                        inclV[vz * Res + vx] = Mathf.Sqrt(gx * gx + gz * gz);
                    }
                // Em blocos de linhas (o alfa inteiro de 2048² × 5 camadas pesaria na memória do navegador).
                const int bloco = 128;
                for (var a0 = 0; a0 < ar; a0 += bloco)
                {
                    var linhas = Mathf.Min(bloco, ar - a0);
                    var alfa = new float[linhas, ar, nCam];
                    for (var az = 0; az < linhas; az++)
                        for (var ax = 0; ax < ar; ax++)
                        {
                            var ux = pos.x + (ax + 0.5f) / ar * lado;
                            var x = WebX(ux);
                            var z = pos.z + (a0 + az + 0.5f) / ar * lado;
                            // A altura e a inclinação pela grade das alturas (bilinear e diferenças).
                            float fx = (ax + 0.5f) / ar * (Res - 1), fz = (a0 + az + 0.5f) / ar * (Res - 1);
                            int ix = Mathf.Min(Res - 2, (int)fx), iz = Mathf.Min(Res - 2, (int)fz);
                            float h00 = bruto[iz * Res + ix], h10 = bruto[iz * Res + ix + 1], h01 = bruto[(iz + 1) * Res + ix], h11 = bruto[(iz + 1) * Res + ix + 1];
                            float u = fx - ix, v = fz - iz;
                            var h = Mathf.Lerp(Mathf.Lerp(h00, h10, u), Mathf.Lerp(h01, h11, u), v);
                            var incl = Mathf.Lerp(Mathf.Lerp(inclV[iz * Res + ix], inclV[iz * Res + ix + 1], u), Mathf.Lerp(inclV[(iz + 1) * Res + ix], inclV[(iz + 1) * Res + ix + 1], u), v);
                            Pesos(x, z, h, incl, cidadeTile ? Classe(x, z) : (byte)0, out var g, out var p, out var e, out var r, out var l);
                            alfa[az, ax, 0] = g;
                            alfa[az, ax, 1] = p;
                            alfa[az, ax, 2] = e;
                            alfa[az, ax, 3] = r;
                            alfa[az, ax, 4] = l;
                        }
                    td.SetAlphamaps(0, a0, alfa);
                }
            }

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = cidadeTile ? "Terreno da cidade" : $"Terreno da região {ti},{tj}";
            go.transform.SetParent(transform, true);
            go.transform.position = pos;
            var t = go.GetComponent<Terrain>();
            if (materialTerreno) t.materialTemplate = materialTerreno;
            t.drawInstanced = true;
            t.heightmapPixelError = cidadeTile ? 5 : 8;
            t.basemapDistance = 1500;
            t.treeDistance = 4000;
            t.treeBillboardDistance = 220;
            t.treeCrossFadeLength = 30;
            t.treeMaximumFullLODCount = 150;
            t.shadowCastingMode = ShadowCastingMode.On;
            Arvores(t, ti, tj, bruto, arvoresCidade);
            terrenos.Add(t);
            return t;
        }

        /// <summary>
        /// Os pesos das cinco texturas (grama aparada, pasto, encosta, rocha, lavoura) no ponto: a rocha nas encostas
        /// íngremes e no alto; a encosta com pedra no meio do caminho; a lavoura em talhões na faixa rural; nos lotes e nas
        /// ruas da cidade, a grama aparada; o resto, o campo nativo (grama com pasto).
        /// </summary>
        void Pesos(float x, float z, float h, float incl, byte classe, out float grama, out float pasto, out float encosta, out float rocha, out float lavoura)
        {
            rocha = Mathf.Clamp01(S(0.55f, 0.85f, incl) + S(700, 950, h));
            encosta = Mathf.Clamp01(S(0.22f, 0.5f, incl) + S(250, 500, h) * 0.7f) * (1 - rocha);
            grama = classe == 85 || classe == 170 || classe == 40 ? 0.85f : 0f;
            lavoura = 0;
            if (classe == 0)
            {
                var db = Grade(dist, x, z);
                if (db > 250 && db < 3500 && h < 40 && incl < 0.12f)
                {
                    // Os talhões: retângulos de 240 m × 170 m, uns de lavoura (terra), outros de pasto, por sorteio fixo.
                    int ti = Mathf.FloorToInt(x / 240f), tj = Mathf.FloorToInt(z / 170f);
                    var sorte = Mathf.Abs((ti * 73856093) ^ (tj * 19349663)) % 100;
                    if (sorte < 55) lavoura = 0.9f * S(250, 500, db) * (1 - S(2800, 3500, db));
                }
            }
            // O campo nativo: o pasto do Poly Haven é quase só terra; misturado com a grama verde, fica o campo das fotos.
            var resto = Mathf.Max(0, 1 - rocha - encosta - grama - lavoura);
            grama += resto * 0.55f;
            pasto = resto * 0.45f;
            var soma = grama + pasto + encosta + rocha + lavoura;
            grama /= soma;
            pasto /= soma;
            encosta /= soma;
            rocha /= soma;
            lavoura /= soma;
        }

        // ------------------------------------------------------------ árvores

        void Arvores(Terrain t, int ti, int tj, float[] bruto, List<object> daCidade)
        {
            var prot = new List<GameObject>();
            if (arvoresModelo != null) foreach (var a in arvoresModelo) if (a) prot.Add(a);
            if (prot.Count == 0) return;
            var td = t.terrainData;
            td.treePrototypes = prot.ConvertAll(p => new TreePrototype { prefab = p }).ToArray();
            var lista = new List<TreeInstance>();
            var rnd = new System.Random(1000 + ti * 31 + tj * 7);
            var pos = t.transform.position;
            void Por(float x, float z, float s, int tipo)
            {
                var ux = -x;
                lista.Add(new TreeInstance
                {
                    position = new Vector3((ux - pos.x) / lado, 0, (z - pos.z) / lado),
                    prototypeIndex = Mathf.Min(tipo, prot.Count - 1),
                    widthScale = s,
                    heightScale = s * (0.9f + (float)rnd.NextDouble() * 0.25f),
                    rotation = (float)rnd.NextDouble() * Mathf.PI * 2,
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
            if (daCidade != null)
            {
                // As árvores das áreas verdes da cidade (regiao.json).
                foreach (var o in daCidade)
                    if (o is List<object> l && l.Count >= 4)
                        Por(Convert.ToSingle(l[0]), Convert.ToSingle(l[1]), Convert.ToSingle(l[2]), (int)Convert.ToSingle(l[3]));
            }
            else
            {
                // Fora da base: matas nas colinas e nas serras (até ~800 m, onde não é íngreme) e árvores soltas na faixa
                // rural, até 2.200.
                var passo = lado / (Res - 1);
                for (var tentativa = 0; tentativa < 60000 && lista.Count < 2200; tentativa++)
                {
                    float u = (float)rnd.NextDouble(), v = (float)rnd.NextDouble();
                    var x = -(pos.x + u * lado);
                    var z = pos.z + v * lado;
                    int ix = Mathf.Min(Res - 2, (int)(u * (Res - 1))), iz = Mathf.Min(Res - 2, (int)(v * (Res - 1)));
                    var h = bruto[iz * Res + ix];
                    var incl = Mathf.Abs(bruto[iz * Res + ix + 1] - h) / passo + Mathf.Abs(bruto[(iz + 1) * Res + ix] - h) / passo;
                    if (h < 0.5f || h > 800 || incl > 0.45f) continue;
                    var db = Grade(dist, x, z);
                    if (db < 250) continue;
                    var mata = Fbm(x * 0.0007f + 41f, z * 0.0007f + 13f, 3);
                    var chance = db < 3500 ? 0.05f : mata > 0.55f ? 0.9f : 0.08f;
                    if (rnd.NextDouble() > chance) continue;
                    Por(x, z, 0.8f + (float)rnd.NextDouble() * 0.5f, rnd.NextDouble() < 0.12 ? 1 : 0);
                }
            }
            td.SetTreeInstances(lista.ToArray(), true);
        }

        // ------------------------------------------------------------ a baía de fora da base

        /// <summary>O espelho d'água dos canais de fora da base: quadrados da grade grossa, na altura da água da cidade.</summary>
        void Baia()
        {
            Material mat = null;
            if (cidade.Camadas.TryGetValue("water", out var w))
            {
                var r = w.GetComponentInChildren<MeshRenderer>();
                if (r) mat = r.sharedMaterial;
            }
            if (!mat) return;
            var v = new List<Vector3>();
            var tri = new List<int>();
            var regiao = lado * 3;
            const float y = 0.84f;
            for (var gj = 0; gj < nG; gj++)
                for (var gi = 0; gi < nG; gi++)
                {
                    if (agua[gj * nG + gi] < 0.05f) continue;
                    float x0 = -regiao / 2 + gi * Grosso, z0 = -regiao / 2 + gj * Grosso;
                    if (NaBase(x0 + Grosso / 2, z0 + Grosso / 2)) continue;
                    var k = v.Count;
                    // Um pouco maior que a célula (as vizinhas se cobrem; a margem fica com o terreno, que sobe).
                    const float m = 60f;
                    v.Add(new Vector3(-(x0 - m), y, z0 - m));
                    v.Add(new Vector3(-(x0 + Grosso + m), y, z0 - m));
                    v.Add(new Vector3(-(x0 + Grosso + m), y, z0 + Grosso + m));
                    v.Add(new Vector3(-(x0 - m), y, z0 + Grosso + m));
                    tri.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
                }
            if (v.Count == 0) return;
            var mesh = new Mesh { name = "Baía (fora da base)", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("Baía (fora da base)");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ pedras, flores e arbustos perto da câmera

        class Grupo
        {
            public ModeloParque m;
            public readonly List<Matrix4x4> inst = new List<Matrix4x4>();
        }

        readonly Dictionary<string, Grupo> grupos = new Dictionary<string, Grupo>();
        Vector3 ultimoCentro = new Vector3(float.NaN, 0, 0);
        static readonly Matrix4x4[] lote = new Matrix4x4[1023];

        ModeloParque Modelo(string nome)
        {
            if (modelos == null) return null;
            foreach (var m in modelos) if (m != null && m.nome == nome && m.malha && m.materiais != null && m.materiais.Length > 0) return m;
            return null;
        }

        /// <summary>
        /// Refaz as instâncias em volta da câmera (células de 14 m até `alcanceProps`): no pasto, flores, arbustos e
        /// dentes-de-leão; nas encostas e no alto, pedras; aqui e ali, um tronco caído. Nada em lote, rua, parque ou água.
        /// </summary>
        void Props(Vector3 cam)
        {
            foreach (var g in grupos.Values) g.inst.Clear();
            const float cel = 14f;
            var wx = -cam.x;
            int i0 = Mathf.FloorToInt((wx - alcanceProps) / cel), i1 = Mathf.FloorToInt((wx + alcanceProps) / cel);
            int j0 = Mathf.FloorToInt((cam.z - alcanceProps) / cel), j1 = Mathf.FloorToInt((cam.z + alcanceProps) / cel);
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    // Um sorteio fixo por célula (a mesma célula dá sempre o mesmo).
                    var hsh = (uint)(i * 73856093) ^ (uint)(j * 19349663);
                    hsh ^= hsh >> 13;
                    hsh *= 0x5bd1e995;
                    hsh ^= hsh >> 15;
                    float r1 = (hsh & 0xffff) / 65535f, r2 = ((hsh >> 16) & 0xffff) / 65535f;
                    float x = (i + r1) * cel, z = (j + r2) * cel;
                    if ((new Vector2(x, z) - new Vector2(wx, cam.z)).sqrMagnitude > alcanceProps * alcanceProps) continue;
                    if (NaBase(x, z) && Classe(x, z) != 0) continue;
                    if (Grade(agua, x, z) > 0.2f) continue;
                    var h = Altura(x, z);
                    if (h < 0.2f && NaBase(x, z) && PertoDaAgua(x, z)) continue;
                    var incl = Mathf.Abs(Altura(x + 3, z) - h) / 3 + Mathf.Abs(Altura(x, z + 3) - h) / 3;
                    var sorte = (hsh >> 8) % 100;
                    string nome;
                    float esc;
                    if (incl > 0.35f || h > 450) { if (sorte > 45) continue; nome = "rock_moss_set_01"; esc = 1.2f + r2 * 2.5f; }
                    else if (sorte < 22) { nome = "flower_heliophila"; esc = 0.9f + r1 * 0.5f; }
                    else if (sorte < 34) { nome = "wild_rooibos_bush"; esc = 0.8f + r2 * 0.6f; }
                    else if (sorte < 40) { nome = "dandelion_01"; esc = 1f; }
                    else if (sorte < 46) { nome = "rock_moss_set_01"; esc = 0.6f + r1; }
                    else if (sorte < 48) { nome = "dead_tree_trunk_02"; esc = 0.8f + r2 * 0.4f; }
                    else continue;
                    var m = Modelo(nome);
                    if (m == null) continue;
                    if (!grupos.TryGetValue(nome, out var g)) grupos[nome] = g = new Grupo { m = m };
                    g.inst.Add(Matrix4x4.TRS(new Vector3(-x, BaseY + h - 0.05f, z), Quaternion.Euler(0, r1 * 360f, 0), Vector3.one * esc));
                }
        }

        void Update()
        {
            if (!Pronto) return;
            var cam = Camera.main;
            if (!cam) return;
            var p = cam.transform.position;
            // Só com a câmera baixa (no street view ou o mapa bem perto do chão).
            if (p.y - BaseY > 400) return;
            if (float.IsNaN(ultimoCentro.x) || Vector2.Distance(new Vector2(p.x, p.z), new Vector2(ultimoCentro.x, ultimoCentro.z)) > 25f)
            {
                ultimoCentro = p;
                Props(p);
            }
            foreach (var g in grupos.Values)
            {
                if (g.inst.Count == 0) continue;
                for (var s = 0; s < g.m.malha.subMeshCount && s < g.m.materiais.Length; s++)
                {
                    var rp = new RenderParams(g.m.materiais[s]) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                    for (var k = 0; k < g.inst.Count; k += 1023)
                    {
                        var n = Mathf.Min(1023, g.inst.Count - k);
                        g.inst.CopyTo(k, lote, 0, n);
                        Graphics.RenderMeshInstanced(rp, g.m.malha, s, lote, n);
                    }
                }
            }
        }
    }
}
