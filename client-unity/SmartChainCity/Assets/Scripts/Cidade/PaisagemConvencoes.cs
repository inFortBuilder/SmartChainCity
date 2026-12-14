// A paisagem do Centro de Convenções: o gramado com desníveis em volta do complexo e da arena, e a pista de acesso ao
// estacionamento (o "acesso" do convencoes.json, tools/scc-builder/bin/city-convention.js).
// - O gramado: uma malha própria de 4 em 4 m na caixa da paisagem (CidadePittsburg.AreaPaisagem), só onde o mapa da
//   região é livre (sem lote, rua, parque nem água por perto). É plano junto do complexo, da arena e da pista e sobe em
//   morros suaves (até ~4 m, ruído de Perlin) a partir de ~10 m deles, voltando ao chão nas bordas. O terreno da região
//   tem um vértice a cada 67 m: não dá esses desníveis. Árvores (os plátanos da região) nos morros; colisor para o
//   avatar.
// - A pista: dupla, da rua lateral até a entrada do estacionamento: duas pistas de 7 m (duas faixas cada), canteiro
//   central de 4 m com grama, árvores e postes de braço duplo, meio-fio e calçadas de 2,8 m dos dois lados. Faixas
//   tracejadas entre as faixas, linhas de borda (branca fora, amarela junto do canteiro) e faixas de pedestre nas duas
//   pontas. O carro do jogador anda nas duas pistas (CidadePittsburg.NaPistaDeAcesso).
//
// PREMISSAS: a seção da pista (calçada 2,8 + meio-fio 0,2 + pista 7 + canteiro 4 + pista 7 + meio-fio 0,2 + calçada 2,8
// = 24 m); o canteiro começa 10 m depois da rua e para 14 m antes da entrada (o retorno); árvores a cada 12 m e postes
// de 9 m a cada 24 m no canteiro; o gramado 6 cm acima do chão da cidade; os morros com 85 m de onda.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class PaisagemConvencoes : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public RegiaoCidade regiao;

        /// <summary>A meia-largura das duas pistas com o canteiro (m, do eixo à borda do asfalto).</summary>
        public const float MeiaPista = 9f;
        public const float MeioCanteiro = 2f, CanteiroInicio = 10f, CanteiroFim = 14f;
        const float MeiaCalcada = 12f, Passo = 4f, AlturaGrama = 0.06f, AlturaMorro = 4f;

        /// <summary>Quantos vértices do gramado e quantas árvores (para o teste).</summary>
        public int Vertices { get; private set; }
        public int Arvores { get; private set; }

        struct Ret
        {
            public Vector2 c, meia;
            public float cos, sin;

            public static Ret De(float cx, float cz, float angulo, float w, float d) =>
                new Ret { c = new Vector2(cx, cz), meia = new Vector2(w / 2, d / 2), cos = Mathf.Cos(angulo), sin = Mathf.Sin(angulo) };

            /// <summary>Distância com sinal à borda (negativa dentro).</summary>
            public float Dist(float x, float z)
            {
                float dx = x - c.x, dz = z - c.y;
                float lx = Mathf.Abs(dx * cos + dz * sin) - meia.x, lz = Mathf.Abs(-dx * sin + dz * cos) - meia.y;
                return new Vector2(Mathf.Max(lx, 0), Mathf.Max(lz, 0)).magnitude + Mathf.Min(Mathf.Max(lx, lz), 0);
            }

            /// <summary>Empurra o ponto de dentro para a borda mais perto; devolve qual borda (0 a 3).</summary>
            public int ParaBorda(ref float x, ref float z)
            {
                float dx = x - c.x, dz = z - c.y;
                float lx = dx * cos + dz * sin, lz = -dx * sin + dz * cos;
                int borda;
                if (meia.x - Mathf.Abs(lx) < meia.y - Mathf.Abs(lz))
                {
                    lx = Mathf.Sign(lx) * meia.x;
                    borda = lx > 0 ? 0 : 1;
                }
                else
                {
                    lz = Mathf.Sign(lz) * meia.y;
                    borda = lz > 0 ? 2 : 3;
                }
                x = c.x + lx * cos - lz * sin;
                z = c.y + lx * sin + lz * cos;
                return borda;
            }
        }

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto || !regiao || !regiao.Pronto) yield return null;
            var c = cidade.ConvencoesInfo;
            if (c == null || !cidade.TemPaisagem) yield break;
            var buracos = new List<Ret>();
            var planos = new List<Ret>();
            var t = c.modelo?.tamanho_m;
            if (c.centro != null && t != null && t.Length >= 3)
            {
                var r = Ret.De(c.centro[0], c.centro[1], c.angulo, t[0], t[2]);
                buracos.Add(r);
                planos.Add(r);
            }
            var a = c.aquatico;
            if (a?.centro != null && a.tamanho_m != null && a.tamanho_m.Length >= 2)
                planos.Add(Ret.De(a.centro[0], a.centro[1], a.angulo, a.tamanho_m[0], a.tamanho_m[1]));
            var p = c.acesso;
            if (p?.de != null && p.de.Length >= 2 && p.ate != null && p.ate.Length >= 2)
            {
                float dx = p.ate[0] - p.de[0], dz = p.ate[1] - p.de[1];
                var comp = Mathf.Sqrt(dx * dx + dz * dz);
                var r = Ret.De((p.de[0] + p.ate[0]) / 2, (p.de[1] + p.ate[1]) / 2, Mathf.Atan2(dz, dx), comp, MeiaCalcada * 2);
                buracos.Add(r);
                planos.Add(r);
                Pista(new Vector2(p.de[0], p.de[1]), new Vector2(dx / comp, dz / comp), comp);
            }
            Gramado(cidade.AreaPaisagem, buracos, planos);
            Debug.Log($"[Convenções] paisagem: {Vertices} vértices de gramado e {Arvores} árvores; pista de acesso {(p != null ? $"de {p.comprimento} m" : "—")}");
        }

        // ------------------------------------------------------------ o gramado

        void Gramado(Rect area, List<Ret> buracos, List<Ret> planos)
        {
            int nx = Mathf.CeilToInt(area.width / Passo) + 1, nz = Mathf.CeilToInt(area.height / Passo) + 1;
            var livre = new bool[nx * nz];
            var dBorda = new float[nx * nz];
            // Livre: o mapa da região diz "livre" no ponto e a 10 m em volta (o mapa tem ~17 m por pixel).
            for (var j = 0; j < nz; j++)
                for (var i = 0; i < nx; i++)
                {
                    float x = area.xMin + i * Passo, z = area.yMin + j * Passo;
                    var ok = i > 0 && j > 0 && i < nx - 1 && j < nz - 1
                        && regiao.Classe(x, z) == 0 && regiao.Classe(x + 10, z) == 0 && regiao.Classe(x - 10, z) == 0
                        && regiao.Classe(x, z + 10) == 0 && regiao.Classe(x, z - 10) == 0;
                    livre[j * nx + i] = ok;
                    dBorda[j * nx + i] = ok ? 1e6f : 0f;
                }
            // A distância à borda do que é livre (chanfro de duas passadas).
            float d1 = Passo, d2 = Passo * 1.4142f;
            for (var j = 1; j < nz; j++)
                for (var i = 1; i < nx - 1; i++)
                {
                    var k = j * nx + i;
                    dBorda[k] = Mathf.Min(dBorda[k], Mathf.Min(dBorda[k - 1] + d1, Mathf.Min(dBorda[k - nx] + d1, Mathf.Min(dBorda[k - nx - 1] + d2, dBorda[k - nx + 1] + d2))));
                }
            for (var j = nz - 2; j >= 0; j--)
                for (var i = nx - 2; i >= 1; i--)
                {
                    var k = j * nx + i;
                    dBorda[k] = Mathf.Min(dBorda[k], Mathf.Min(dBorda[k + 1] + d1, Mathf.Min(dBorda[k + nx] + d1, Mathf.Min(dBorda[k + nx + 1] + d2, dBorda[k + nx - 1] + d2))));
                }

            var pos = new Vector3[nx * nz];
            var uv = new Vector2[nx * nz];
            var borda = new int[nx * nz]; // -1: fora dos buracos; senão buraco * 4 + borda
            var tile = 8f;
            var camada = regiao.camadas != null && regiao.camadas.Length > 0 ? regiao.camadas[0] : null;
            if (camada && camada.tileSize.x > 0.1f) tile = camada.tileSize.x;
            var morros = new float[nx * nz];
            for (var j = 0; j < nz; j++)
                for (var i = 0; i < nx; i++)
                {
                    var k = j * nx + i;
                    float x = area.xMin + i * Passo, z = area.yMin + j * Passo;
                    borda[k] = -1;
                    for (var b = 0; b < buracos.Count; b++)
                        if (buracos[b].Dist(x, z) < 0)
                        {
                            borda[k] = b * 4 + buracos[b].ParaBorda(ref x, ref z);
                            break;
                        }
                    var dPlano = float.MaxValue;
                    foreach (var r in planos) dPlano = Mathf.Min(dPlano, r.Dist(x, z));
                    // Os morros: Perlin em 85 m, só a parte de cima da onda, longe do que é plano e da borda do livre.
                    var n = Mathf.Clamp01((Mathf.PerlinNoise(x / 85f + 31.7f, z / 85f + 12.3f) - 0.28f) / 0.6f);
                    var n2 = Mathf.PerlinNoise(x / 31f + 5.1f, z / 31f + 77.9f);
                    var h = (0.5f + AlturaMorro * n * n * (3 - 2 * n) + 0.6f * n2) * S(10, 45, dPlano) * S(2, 32, dBorda[k]);
                    morros[k] = h;
                    var chao = Mathf.Max(CidadePittsburg.AlturaRuas - 0.1f, regiao.AlturaDoChao(x, z));
                    pos[k] = new Vector3(-x, chao + AlturaGrama + h, z);
                    uv[k] = new Vector2(x / tile, z / tile);
                }

            var tri = new List<int>();
            for (var j = 0; j < nz - 1; j++)
                for (var i = 0; i < nx - 1; i++)
                {
                    int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
                    if (!livre[a] || !livre[b] || !livre[c] || !livre[d]) continue;
                    // Junto de um buraco (o complexo, a pista): os cantos de dentro vão para a borda; a célula toda dentro
                    // (ou com cantos em bordas diferentes) sai.
                    int dentro = -2, fora = 0;
                    var mista = false;
                    foreach (var q in new[] { a, b, c, d })
                    {
                        if (borda[q] < 0) { fora++; continue; }
                        if (dentro == -2) dentro = borda[q];
                        else if (dentro != borda[q]) mista = true;
                    }
                    if (fora == 0 || mista) continue;
                    // A ordem (horário visto de cima, no espaço do Unity, onde o x é o da web invertido).
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                }
            var malha = new Mesh { name = "Gramado do Centro de Convenções", indexFormat = IndexFormat.UInt32 };
            malha.vertices = pos;
            malha.uv = uv;
            malha.SetTriangles(tri, 0);
            malha.RecalculateNormals();
            malha.RecalculateBounds();
            // A face para cima: com o x invertido, a ordem pode ter saído ao contrário.
            if (malha.normals.Length > 0)
            {
                var soma = 0f;
                foreach (var nn in malha.normals) soma += nn.y;
                if (soma < 0)
                {
                    for (var k = 0; k < tri.Count; k += 3) (tri[k + 1], tri[k + 2]) = (tri[k + 2], tri[k + 1]);
                    malha.SetTriangles(tri, 0);
                    malha.RecalculateNormals();
                }
            }
            var go = new GameObject("Gramado");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = malha;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MaterialGrama(camada);
            mr.shadowCastingMode = ShadowCastingMode.On;
            go.AddComponent<MeshCollider>().sharedMesh = malha;
            Vertices = pos.Length;

            // As árvores nos morros: os plátanos da região, em grupos (onde o morro é mais alto), longe do plano e da borda.
            var prot = regiao.arvoresModelo;
            if (prot == null || prot.Length == 0) return;
            var rnd = new System.Random(5773);
            var arvores = new GameObject("Árvores do gramado").transform;
            arvores.SetParent(transform, false);
            for (var tent = 0; tent < 4000 && Arvores < 110; tent++)
            {
                int i = rnd.Next(1, nx - 1), j = rnd.Next(1, nz - 1);
                var k = j * nx + i;
                if (!livre[k] || borda[k] >= 0 || dBorda[k] < 10 || morros[k] < 1.6f) continue;
                var x = area.xMin + i * Passo + (float)(rnd.NextDouble() - 0.5) * Passo;
                var z = area.yMin + j * Passo + (float)(rnd.NextDouble() - 0.5) * Passo;
                var dPlano = float.MaxValue;
                foreach (var r in planos) dPlano = Mathf.Min(dPlano, r.Dist(x, z));
                if (dPlano < 16) continue;
                var tipo = rnd.NextDouble() < 0.2 ? 1 : 0;
                if (!prot[Mathf.Min(tipo, prot.Length - 1)]) continue;
                Arvore(prot[Mathf.Min(tipo, prot.Length - 1)], new Vector3(-x, pos[k].y - 0.3f, z), 0.75f + (float)rnd.NextDouble() * 0.5f, (float)rnd.NextDouble() * 360f, arvores);
            }
        }

        void Arvore(GameObject prefab, Vector3 onde, float escala, float giro, Transform pai)
        {
            var a = Instantiate(prefab, onde, Quaternion.Euler(0, giro, 0), pai);
            a.transform.localScale = Vector3.one * escala;
            Arvores++;
        }

        Material MaterialGrama(TerrainLayer camada)
        {
            var m = regiao.materialBase ? new Material(regiao.materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Grama do gramado";
            if (camada && camada.diffuseTexture)
            {
                m.SetTexture("_BaseMap", camada.diffuseTexture);
                m.mainTexture = camada.diffuseTexture;
                // O mesmo tom do terreno da região (medido na tela, lado a lado: o shader do terreno aplica o remapeamento da
                // camada de outro jeito), para a borda não aparecer.
                m.SetColor("_BaseColor", new Color(0.77f, 0.9f, 0.62f));
            }
            else m.SetColor("_BaseColor", new Color(0.33f, 0.5f, 0.2f));
            if (camada && camada.normalMapTexture)
            {
                m.SetTexture("_BumpMap", camada.normalMapTexture);
                m.EnableKeyword("_NORMALMAP");
            }
            m.SetFloat("_Smoothness", 0.05f);
            return m;
        }

        static float S(float a, float b, float v) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, v));

        // ------------------------------------------------------------ a pista de acesso

        readonly Dictionary<Material, List<CombineInstance>> partes = new Dictionary<Material, List<CombineInstance>>();
        Mesh cubo;
        Transform colisores;

        Material Cor(string nome, Color cor, float liso, Color? brilho = null)
        {
            var m = regiao.materialBase ? new Material(regiao.materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetTexture("_BaseMap", null);
            m.mainTexture = null;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", liso);
            if (brilho.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", brilho.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return m;
        }

        /// <summary>A caixa pelos limites (x lateral, y, z ao longo), no espaço da pista; com `colide`, um colisor.</summary>
        void De(float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool colide = true)
        {
            var centro = new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
            var tam = new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), Mathf.Abs(z1 - z0));
            if (!partes.TryGetValue(m, out var l)) partes[m] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = cubo, transform = Matrix4x4.TRS(centro, Quaternion.identity, tam) });
            if (!colide) return;
            var go = new GameObject("Colisor");
            go.transform.SetParent(colisores, false);
            go.transform.localPosition = centro;
            go.AddComponent<BoxCollider>().size = tam;
        }

        void Pista(Vector2 de, Vector2 dir, float comp)
        {
            var raiz = new GameObject("Acesso ao estacionamento").transform;
            raiz.SetParent(transform, false);
            raiz.SetPositionAndRotation(CidadePittsburg.ParaUnity(de.x, CidadePittsburg.AlturaRuas, de.y), Quaternion.LookRotation(new Vector3(-dir.x, 0, dir.y)));
            colisores = new GameObject("Colisores").transform;
            colisores.SetParent(raiz, false);
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cubo = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);

            var asfalto = Cor("Asfalto do acesso", new Color(0.2f, 0.2f, 0.21f), 0.12f);
            var guia = Cor("Meio-fio do acesso", new Color(0.78f, 0.78f, 0.75f), 0.15f);
            var calcada = Cor("Calçada do acesso", new Color(0.66f, 0.65f, 0.62f), 0.1f);
            var grama = Cor("Grama do canteiro", new Color(0.27f, 0.42f, 0.16f), 0.05f);
            var branco = Cor("Faixa branca", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            var amarelo = Cor("Faixa amarela", new Color(0.95f, 0.75f, 0.1f), 0.3f);
            var metal = Cor("Poste do acesso", new Color(0.45f, 0.47f, 0.5f), 0.5f);
            var luz = Cor("Luminária do acesso", new Color(1f, 0.95f, 0.82f), 0.6f, new Color(1f, 0.9f, 0.7f) * 1.5f);

            // O asfalto das duas pistas (entra 4 m na rua, por baixo dela: a rua pode cruzar torta).
            De(-MeiaPista, MeiaPista, -0.3f, -0.01f, -4f, comp, asfalto);
            // As calçadas com o meio-fio, dos dois lados.
            foreach (var lado in new[] { -1f, 1f })
            {
                De(lado * MeiaPista, lado * (MeiaPista + 0.2f), -0.3f, 0.17f, 1.5f, comp, guia);
                De(lado * (MeiaPista + 0.2f), lado * MeiaCalcada, -0.3f, 0.15f, 1.5f, comp, calcada);
            }
            // O canteiro central: o meio-fio em volta e a grama por cima.
            float c0 = CanteiroInicio, c1 = comp - CanteiroFim;
            De(-MeioCanteiro, MeioCanteiro, -0.3f, 0.17f, c0, c1, guia);
            De(-MeioCanteiro + 0.2f, MeioCanteiro - 0.2f, 0.17f, 0.2f, c0 + 0.2f, c1 - 0.2f, grama, false);

            // As faixas: tracejada no meio de cada pista; borda branca por fora e amarela junto do canteiro.
            const float y0 = -0.012f, y1 = 0.004f, w = 0.12f;
            foreach (var lado in new[] { -1f, 1f })
            {
                for (var z = c0 + 2f; z + 3f < c1; z += 9f)
                    De(lado * 5.5f - w / 2, lado * 5.5f + w / 2, y0, y1, z, z + 3f, branco, false);
                De(lado * (MeiaPista - 0.3f) - w / 2, lado * (MeiaPista - 0.3f) + w / 2, y0, y1, c0, c1, branco, false);
                De(lado * (MeioCanteiro + 0.3f) - w / 2, lado * (MeioCanteiro + 0.3f) + w / 2, y0, y1, c0, c1, amarelo, false);
            }
            // As faixas de pedestre: junto da rua e junto da entrada.
            foreach (var zc in new[] { 5f, comp - 8f })
                for (var x = -MeiaPista + 0.6f; x + 0.5f <= MeiaPista - 0.4f; x += 1f)
                    De(x, x + 0.5f, y0, y1, zc - 1.5f, zc + 1.5f, branco, false);

            // Os postes de braço duplo no canteiro, a cada 24 m (entre as árvores).
            for (var z = c0 + 10f; z < c1 - 4f; z += 24f)
            {
                De(-0.12f, 0.12f, 0.2f, 9f, z - 0.12f, z + 0.12f, metal);
                De(-3.6f, 3.6f, 8.8f, 8.95f, z - 0.06f, z + 0.06f, metal, false);
                foreach (var lado in new[] { -1f, 1f })
                    De(lado * 3.6f - 0.35f, lado * 3.6f + 0.35f, 8.65f, 8.82f, z - 0.18f, z + 0.18f, luz, false);
            }

            foreach (var kv in partes)
            {
                var malha = new Mesh { name = kv.Key.name, indexFormat = IndexFormat.UInt32 };
                malha.CombineMeshes(kv.Value.ToArray(), true, true);
                malha.RecalculateBounds();
                var go = new GameObject(kv.Key.name);
                go.transform.SetParent(raiz, false);
                go.AddComponent<MeshFilter>().sharedMesh = malha;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = kv.Key == branco || kv.Key == amarelo || kv.Key == asfalto ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            partes.Clear();

            // As árvores do canteiro, a cada 12 m.
            var prot = regiao.arvoresModelo;
            if (prot == null || prot.Length == 0 || !prot[0]) return;
            var rnd = new System.Random(5976);
            for (var z = c0 + 4f; z < c1 - 3f; z += 12f)
            {
                if (Mathf.Abs(Mathf.Repeat(z - c0 - 10f, 24f)) < 3f) continue; // o lugar do poste
                var local = new Vector3(0, 0.2f, z);
                Arvore(prot[0], raiz.TransformPoint(local), 0.5f + (float)rnd.NextDouble() * 0.15f, (float)rnd.NextDouble() * 360f, raiz);
            }
        }
    }
}
