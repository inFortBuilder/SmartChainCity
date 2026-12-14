// A paisagem do Centro de Convenções: o gramado com desníveis em volta do complexo e da arena, e a pista de acesso ao
// estacionamento (o "acesso" do convencoes.json, tools/scc-builder/bin/city-convention.js).
// - O gramado: uma malha própria de 4 em 4 m na caixa da paisagem (CidadePittsburg.AreaPaisagem), só onde o mapa da
//   região é livre (sem lote, rua, parque nem água por perto). É plano junto do complexo, da arena e da pista e sobe em
//   morros suaves (até ~4 m, ruído de Perlin) a partir de ~10 m deles, voltando ao chão nas bordas. O terreno da região
//   tem um vértice a cada 67 m: não dá esses desníveis. Árvores (os plátanos da região) nos morros; colisor para o
//   avatar.
// - A pista: dupla, da rua lateral até a entrada do estacionamento: duas pistas de 7 m (duas faixas cada), canteiro
//   central de 4 m com grama, árvores e postes de braço duplo, meio-fio e calçadas de 2,8 m dos dois lados. Faixas
//   tracejadas entre as faixas, linhas de borda (branca fora, amarela junto do canteiro) e faixas de pedestre. Na rua,
//   a calçada dela abre (CidadePittsburg.Bloqueado: sem calçada, árvore nem poste na boca). Nos últimos 30 m a pista
//   abre em leque até a entrada do complexo (56 m entre os jardins): o canteiro alarga até encostar na ilha da entrada
//   e as pistas passam dos dois lados dela.
// - O carro do jogador anda nas pistas, no pátio da entrada e nos corredores e vagas do estacionamento (Dirigivel).
// - À noite (CicloDia), os postes da pista e do estacionamento acendem: a luminária brilha e cada poste ganha uma luz
//   de verdade (spot), só com a câmera a até 900 m.
// - O estacionamento (PaisagemConvencoesEstacionamento.cs): vagas pintadas, postes e carros estacionados.
//
// PREMISSAS: a seção da pista (calçada 2,8 + meio-fio 0,2 + pista 7 + canteiro 4 + pista 7 + meio-fio 0,2 + calçada 2,8
// = 24 m); o canteiro começa 10 m depois da rua; o leque dos últimos 30 m vai a 28 m de meia-largura de asfalto e 8,5 m
// de meio canteiro (a ilha do modelo tem 17 m na base); árvores a cada 12 m e postes de 9 m a cada 24 m no canteiro; o
// gramado 6 cm acima do chão da cidade (25 cm abaixo sob o leque); os morros com 85 m de onda.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public partial class PaisagemConvencoes : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public RegiaoCidade regiao;

        /// <summary>A meia-largura das duas pistas com o canteiro (m, do eixo à borda do asfalto).</summary>
        public const float MeiaPista = 9f;
        public const float MeioCanteiro = 2f, CanteiroInicio = 10f, Leque = 30f, MeiaLeque = 28f, MeioCanteiroLeque = 8.5f;

        /// <summary>A paisagem da cidade (só há um Centro de Convenções): o carro e a calçada da rua perguntam a ela.</summary>
        public static PaisagemConvencoes Atual { get; private set; }

        // A pista (web): o início na rua, a direção e o comprimento; o centro e o giro do complexo.
        bool temPista;
        Vector2 de, dir, centro;
        float comp, giro;

        void Awake() => Atual = this;

        void OnDestroy()
        {
            if (Atual == this) Atual = null;
        }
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
            while (!cidade || !cidade.Pronto) yield return null;
            var c = cidade.ConvencoesInfo;
            if (c == null || !cidade.TemPaisagem) yield break;
            if (c.centro != null && c.centro.Length >= 2)
            {
                centro = new Vector2(c.centro[0], c.centro[1]);
                giro = c.angulo - Mathf.PI / 2;
            }
            var pa = c.acesso;
            if (pa?.de != null && pa.de.Length >= 2 && pa.ate != null && pa.ate.Length >= 2)
            {
                de = new Vector2(pa.de[0], pa.de[1]);
                var v = new Vector2(pa.ate[0], pa.ate[1]) - de;
                comp = v.magnitude;
                dir = comp > 1 ? v / comp : Vector2.zero;
                temPista = comp > 1;
            }
            while (!regiao || !regiao.Pronto) yield return null;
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
                Pista();
            }
            Gramado(cidade.AreaPaisagem, buracos, planos);
            Estacionamento();
            Debug.Log($"[Convenções] paisagem: {Vertices} vértices de gramado e {Arvores} árvores; pista de acesso {(p != null ? $"de {p.comprimento} m" : "—")}; " +
                $"estacionamento com {Vagas} vagas, {Estacionados} carros e {luzes.Count} luzes");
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
                    // Sob o leque da pista (mais largo que o buraco reto dela): a grama passa por baixo do asfalto.
                    if (SobOLeque(x, z)) pos[k].y -= 0.25f;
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

        // ------------------------------------------------------------ a geometria da pista (web)

        /// <summary>O ponto (web) na pista: o quanto andou do início (ao) e a distância ao eixo (lado).</summary>
        void NaPista(float x, float z, out float ao, out float lado)
        {
            float px = x - de.x, pz = z - de.y;
            ao = px * dir.x + pz * dir.y;
            lado = Mathf.Abs(-px * dir.y + pz * dir.x);
        }

        /// <summary>De 0 (pista reta) a 1 (na entrada do complexo), ao longo do leque dos últimos 30 m.</summary>
        float Abre(float ao) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(comp - Leque, comp, ao));

        /// <summary>A meia-largura do asfalto (do eixo à borda) a `ao` m do início.</summary>
        float MeiaAsfalto(float ao) => Mathf.Lerp(MeiaPista, MeiaLeque, Abre(ao));

        /// <summary>O meio canteiro central a `ao` m do início.</summary>
        float MeioCanteiroEm(float ao) => Mathf.Lerp(MeioCanteiro, MeioCanteiroLeque, Abre(ao));

        /// <summary>A boca da pista na rua (web): ali a calçada da rua abre, sem árvore nem poste.</summary>
        public bool NaBoca(float x, float z)
        {
            if (!temPista) return false;
            NaPista(x, z, out var ao, out var lado);
            return ao > -4f && ao < 8f && lado < MeiaPista + 0.3f;
        }

        bool SobOLeque(float x, float z)
        {
            if (!temPista) return false;
            NaPista(x, z, out var ao, out var lado);
            return ao > comp - Leque - 2f && ao < comp + 2f && lado < MeiaAsfalto(ao) + 3.5f;
        }

        /// <summary>
        /// O ponto (web) é chão de carro: as duas pistas (fora do canteiro), o pátio da entrada e os corredores e as vagas
        /// do estacionamento (o carro do jogador, CidadePittsburg.NaPistaDeAcesso).
        /// </summary>
        public bool Dirigivel(float x, float z)
        {
            if (temPista)
            {
                NaPista(x, z, out var ao, out var lado);
                if (ao >= -3f && ao <= comp + 1f && lado <= MeiaAsfalto(ao) && (ao < CanteiroInicio || lado >= MeioCanteiroEm(ao) + 0.2f))
                    return true;
            }
            return NoEstacionamento(x, z);
        }

        // ------------------------------------------------------------ as peças (caixas e faixas) e a luz da noite

        readonly Dictionary<Material, List<CombineInstance>> partes = new Dictionary<Material, List<CombineInstance>>();
        readonly List<CombineInstance> colisao = new List<CombineInstance>();
        readonly List<Light> luzes = new List<Light>();
        Mesh cubo;
        Transform colisores;
        Material luz;
        CicloDia ciclo;
        bool acesa;
        float proximaOlhada;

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

        /// <summary>A luminária: apagada de dia, acesa à noite (Update).</summary>
        Material Luz => luz ? luz : luz = Cor("Luminária", new Color(0.85f, 0.85f, 0.82f), 0.6f, Color.black);

        /// <summary>A caixa pelos limites (no espaço do pai de `colisores`); com `colide`, um colisor.</summary>
        void De(float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool colide = true)
        {
            var centroC = new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
            var tam = new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), Mathf.Abs(z1 - z0));
            Peca(m, cubo, Matrix4x4.TRS(centroC, Quaternion.identity, tam));
            if (!colide) return;
            var go = new GameObject("Colisor");
            go.transform.SetParent(colisores, false);
            go.transform.localPosition = centroC;
            go.AddComponent<BoxCollider>().size = tam;
        }

        void Peca(Material m, Mesh malha, Matrix4x4 onde)
        {
            if (!partes.TryGetValue(m, out var l)) partes[m] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = malha, transform = onde });
        }

        /// <summary>
        /// Uma faixa da pista (no espaço dela: x de lado, z ao longo) entre os lados a(ao) e b(ao), de ao0 a ao1, de y0
        /// a y1; reta antes do leque e em pedaços de 2,5 m nele, com as paredes dos lados.
        /// </summary>
        void Banda(Func<float, float> a, Func<float, float> b, float ao0, float ao1, float y0, float y1, Material m, bool colide)
        {
            if (ao1 <= ao0) return;
            var cortes = new List<float> { ao0 };
            var ini = comp - Leque;
            if (ao1 > ini)
            {
                var s0 = Mathf.Max(ao0, ini);
                if (s0 > ao0) cortes.Add(s0);
                var n = Mathf.Max(1, Mathf.CeilToInt((ao1 - s0) / 2.5f));
                for (var i = 1; i <= n; i++) cortes.Add(Mathf.Lerp(s0, ao1, (float)i / n));
            }
            else cortes.Add(ao1);
            for (var i = 0; i + 1 < cortes.Count; i++)
            {
                float u = cortes[i], v = cortes[i + 1];
                var malha = Prisma(Mathf.Min(a(u), b(u)), Mathf.Max(a(u), b(u)), Mathf.Min(a(v), b(v)), Mathf.Max(a(v), b(v)), u, v, y0, y1);
                Peca(m, malha, Matrix4x4.identity);
                if (colide) colisao.Add(new CombineInstance { mesh = malha, transform = Matrix4x4.identity });
            }
        }

        /// <summary>O prisma de topo (la0..lb0 em z0, la1..lb1 em z1): o topo e as quatro paredes, sem o fundo.</summary>
        static Mesh Prisma(float la0, float lb0, float la1, float lb1, float z0, float z1, float y0, float y1)
        {
            // O topo em ordem horária vista de cima (x à direita, z para cima): A, B, C, D.
            var topo = new[] { new Vector3(la0, y1, z0), new Vector3(la1, y1, z1), new Vector3(lb1, y1, z1), new Vector3(lb0, y1, z0) };
            var v = new List<Vector3>();
            var t = new List<int>();
            v.AddRange(topo);
            t.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            for (var i = 0; i < 4; i++)
            {
                Vector3 p = topo[i], q = topo[(i + 1) % 4];
                var k = v.Count;
                v.Add(q); v.Add(p); v.Add(new Vector3(p.x, y0, p.z)); v.Add(new Vector3(q.x, y0, q.z));
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var m = new Mesh { name = "Faixa" };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>As peças de cada material numa malha só, debaixo de `raiz`; as faixas com colisor numa malha de colisão.</summary>
        void Juntar(Transform raiz, Material[] semSombra)
        {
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
                r.shadowCastingMode = Array.IndexOf(semSombra, kv.Key) >= 0 ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            partes.Clear();
            if (colisao.Count == 0) return;
            var col = new Mesh { name = "Colisão", indexFormat = IndexFormat.UInt32 };
            col.CombineMeshes(colisao.ToArray(), true, true);
            var gc = new GameObject("Colisão");
            gc.transform.SetParent(raiz, false);
            gc.AddComponent<MeshCollider>().sharedMesh = col;
            colisao.Clear();
        }

        /// <summary>Um spot para baixo, aceso só à noite (Update): ilumina o chão em volta do poste.</summary>
        void Spot(Transform pai, Vector3 local, float angulo, float alcance, float intensidade)
        {
            var l = new GameObject("Luz do poste").AddComponent<Light>();
            l.transform.SetParent(pai, false);
            l.transform.SetLocalPositionAndRotation(local, Quaternion.Euler(90, 0, 0));
            l.type = LightType.Spot;
            l.spotAngle = angulo;
            l.innerSpotAngle = angulo * 0.6f;
            l.range = alcance;
            l.intensity = intensidade;
            l.color = PostesLed.CorLed;
            l.shadows = LightShadows.None;
            l.enabled = false;
            luzes.Add(l);
        }

        void Update()
        {
            if (Time.time < proximaOlhada || luzes.Count == 0) return;
            proximaOlhada = Time.time + 0.5f;
            if (!ciclo) ciclo = FindAnyObjectByType<CicloDia>();
            var cam = Camera.main;
            var perto = cam && (new Vector2(-cam.transform.position.x, cam.transform.position.z) - centro).sqrMagnitude < 900f * 900f;
            var quer = perto && ciclo && ciclo.Noite;
            if (quer == acesa) return;
            acesa = quer;
            foreach (var l in luzes) l.enabled = quer;
            if (luz) luz.SetColor("_EmissionColor", quer ? (Color)PostesLed.CorLed * 2.2f : Color.black);
        }

        // ------------------------------------------------------------ a pista de acesso

        void Pista()
        {
            var raiz = new GameObject("Acesso ao estacionamento").transform;
            raiz.SetParent(transform, false);
            raiz.SetPositionAndRotation(CidadePittsburg.ParaUnity(de.x, CidadePittsburg.AlturaRuas, de.y), Quaternion.LookRotation(new Vector3(-dir.x, 0, dir.y)));
            colisores = new GameObject("Colisores").transform;
            colisores.SetParent(raiz, false);
            if (!cubo)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cubo = temp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(temp);
            }

            var asfalto = Cor("Asfalto do acesso", CidadePittsburg.CorAsfalto, 0.12f);
            var guia = Cor("Meio-fio do acesso", new Color(0.78f, 0.78f, 0.75f), 0.15f);
            var calcada = Cor("Calçada do acesso", new Color(0.66f, 0.65f, 0.62f), 0.1f);
            var grama = Cor("Grama do canteiro", new Color(0.27f, 0.42f, 0.16f), 0.05f);
            var branco = Cor("Faixa branca", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            var amarelo = Cor("Faixa amarela", new Color(0.95f, 0.75f, 0.1f), 0.3f);
            var metal = Cor("Poste do acesso", new Color(0.45f, 0.47f, 0.5f), 0.5f);

            Func<float, float> A = MeiaAsfalto, M = MeioCanteiroEm;
            float c0 = CanteiroInicio, ini = comp - Leque;
            // O asfalto: entra 4 m na rua, por baixo dela (a rua pode cruzar torta), e abre em leque até a entrada.
            Banda(ao => -A(ao), ao => A(ao), -4f, comp, -0.3f, -0.01f, asfalto, true);
            foreach (var lado in new[] { -1f, 1f })
            {
                // O meio-fio e a calçada, que acompanham o leque.
                Banda(ao => lado * A(ao), ao => lado * (A(ao) + 0.2f), 1.5f, comp, -0.3f, 0.17f, guia, true);
                Banda(ao => lado * (A(ao) + 0.2f), ao => lado * (A(ao) + 3f), 1.5f, comp, -0.3f, 0.15f, calcada, true);
                // As linhas: branca contínua na borda, amarela junto do canteiro, tracejada entre as faixas (só na reta).
                const float y0 = -0.012f, y1 = 0.004f;
                Banda(ao => lado * (A(ao) - 0.36f), ao => lado * (A(ao) - 0.24f), 6f, comp - 1f, y0, y1, branco, false);
                Banda(ao => lado * (M(ao) + 0.24f), ao => lado * (M(ao) + 0.36f), c0, comp - 1f, y0, y1, amarelo, false);
                for (var z = c0 + 2f; z + 3f < ini - 4f; z += 9f)
                    De(lado * 5.5f - 0.06f, lado * 5.5f + 0.06f, y0, y1, z, z + 3f, branco, false);
            }
            // O canteiro central: o meio-fio em volta e a grama por cima; alarga no leque até encostar na ilha da entrada.
            Banda(ao => -M(ao), ao => M(ao), c0, comp, -0.3f, 0.17f, guia, true);
            Banda(ao => -(M(ao) - 0.2f), ao => M(ao) - 0.2f, c0 + 0.2f, comp - 0.2f, 0.17f, 0.2f, grama, false);

            // As faixas de pedestre: na linha da calçada da rua (a boca) e antes do leque (só nas pistas).
            for (var x = -MeiaPista + 0.6f; x + 0.5f <= MeiaPista - 0.4f; x += 1f)
            {
                De(x, x + 0.5f, -0.012f, 0.004f, 1f, 4f, branco, false);
                if (Mathf.Abs(x + 0.25f) > MeioCanteiro + 0.3f) De(x, x + 0.5f, -0.012f, 0.004f, ini - 9f, ini - 6f, branco, false);
            }

            // Os postes de braço duplo no canteiro, a cada 24 m (entre as árvores), com o braço até sobre as pistas.
            for (var z = c0 + 10f; z < comp - 4f; z += 24f)
            {
                var braco = M(z) + 1.6f;
                De(-0.12f, 0.12f, 0.2f, 9f, z - 0.12f, z + 0.12f, metal);
                De(-braco, braco, 8.8f, 8.95f, z - 0.06f, z + 0.06f, metal, false);
                foreach (var lado in new[] { -1f, 1f })
                {
                    De(lado * braco - 0.35f, lado * braco + 0.35f, 8.65f, 8.82f, z - 0.18f, z + 0.18f, Luz, false);
                    Spot(raiz, new Vector3(lado * braco, 8.6f, z), 120f, 40f, 90f);
                }
            }
            Juntar(raiz, new[] { branco, amarelo, asfalto });

            // As árvores do canteiro, a cada 12 m (duas lado a lado onde o canteiro alarga).
            var prot = regiao.arvoresModelo;
            if (prot == null || prot.Length == 0 || !prot[0]) return;
            var rnd = new System.Random(5976);
            for (var z = c0 + 4f; z < comp - 3f; z += 12f)
            {
                if (Mathf.Abs(Mathf.Repeat(z - c0 - 10f, 24f)) < 3f) continue; // o lugar do poste
                var m = M(z);
                foreach (var x in m > 4.5f ? new[] { -m / 2, m / 2 } : new[] { 0f })
                    Arvore(prot[0], raiz.TransformPoint(new Vector3(x, 0.2f, z)), 0.5f + (float)rnd.NextDouble() * 0.15f, (float)rnd.NextDouble() * 360f, raiz);
            }
        }
    }
}
