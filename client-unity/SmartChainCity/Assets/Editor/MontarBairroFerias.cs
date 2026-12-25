// Prepara as casas do bairro de férias (BairroFerias.cs) a partir do pacote "Suburb Neighborhood House Pack Modular"
// (Finward Studios), comprado na Asset Store e fora do git:
//   Assets/_ThirdParty/Finward/SuburbNeighborhoodHousePack, com a cena Demoscene_Day (as cinco casas mobiliadas).
// De cada casa da cena recorta o terreno inteiro (a meia rua da frente, a entrada, o jardim, as cercas, a casa e os
// móveis), junta as peças numa malha por parte e grava, em Assets/_ThirdParty/Finward/Resources:
// - FeriasLote_<modelo>: o terreno, a casa e as portas (com o eixo na dobradiça, para abrir);
// - FeriasDentro_<modelo>: os móveis, com colisores de caixa e as luzes; o jogo só carrega o de perto;
// - FeriasEntrada e FeriasFim: o começo da rua e a rotatória do fim.
// O referencial de cada lote: o meio da rua em z = 0, a casa para o -z, o meio da testada em x = 0 e o asfalto em y = 0.
//
// A licença do pacote deixa usar as peças dentro do jogo; estes prefabs nunca saem dele (nem para o site, nem para o
// SCC Builder, nem para NFT) e não vão para o git. Sem o pacote, nada é gerado e o bairro aparece só com a rua.
//
// PREMISSAS: o porão do casarão fica de fora (o chão da cidade é uma placa contínua, sem buraco), e a porta dele, trancada.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SmartChainCity.EditorTools
{
    public static class MontarBairroFerias
    {
        const string Pacote = "Assets/_ThirdParty/Finward/SuburbNeighborhoodHousePack/";
        const string Cena = Pacote + "Scenes/Demoscene_Day.unity";
        const string Malhas = "Assets/_ThirdParty/Finward/Ferias/";
        const string Saida = "Assets/_ThirdParty/Finward/Resources/";

        /// <summary>O recorte de um lote na cena: onde fica o meio da testada, o giro que leva a casa para o -z e a testada.</summary>
        class Lote
        {
            public string modelo, casa;
            public Vector3 origem;
            public float giro, testada, fundo;
            /// <summary>As peças de rua da frente, em ordem de x (local): o nome sem "Road_".</summary>
            public string[] rua;
        }

        static readonly Lote[] Lotes =
        {
            new Lote { modelo = "sobrado", casa = "House_02", origem = new Vector3(6, 0, 0), giro = 0, testada = 28, fundo = 31, rua = new[] { "4x", "8x_driveway", "8x", "4x_walkway", "4x" } },
            new Lote { modelo = "mansardas", casa = "House_03", origem = new Vector3(-19, 0, 0), giro = 0, testada = 28, fundo = 31, rua = new[] { "4x", "1x", "8x_driveway", "4x", "4x_walkway", "4x", "1x", "1x", "1x" } },
            new Lote { modelo = "tijolinho", casa = "House_04", origem = new Vector3(-24, 0, 0), giro = 180, testada = 28, fundo = 31, rua = new[] { "1x", "1x", "4x", "8x", "4x_walkway_double", "8x_driveway", "1x", "1x" } },
            new Lote { modelo = "azul", casa = "House_05", origem = new Vector3(5, 0, 0), giro = 180, testada = 28, fundo = 31, rua = new[] { "1x", "1x", "1x", "8x_driveway", "4x", "4x_walkway", "1x", "8x" } },
            new Lote { modelo = "casarao", casa = "House_01", origem = new Vector3(9, 0, 5), giro = 90, testada = 46, fundo = 39, rua = new[] { "8x", "8x", "4x_walkway", "4x", "1x", "1x", "8x_driveway", "8x", "4x" } },
        };

        /// <summary>As partes do lote: cada uma vira uma malha.</summary>
        enum Parte { Terreno, Casa, Verde, Dentro }

        /// <summary>O que o recorte não leva: a rua e o chão são refeitos em módulos; o resto é cenário de fundo ou da obra.</summary>
        static bool Fora(string n) =>
            n.StartsWith("Road") || n.StartsWith("Ground_1x") || n.StartsWith("Ground_2") || n.StartsWith("Ground_4") || n.StartsWith("Ground_8")
            || n.StartsWith("Background_house") || n.StartsWith("Background_billboard") || n.StartsWith("Background_tree") || n.StartsWith("Powerpole")
            || n.StartsWith("House_exterior") || n == "Car_gray" || n.StartsWith("Particles") || n == "Stop_sign" || n == "Street_sign" || n == "Fence_white_18x";

        static bool Planta(string n) => n.StartsWith("Plant_") || n.StartsWith("Flower") || n.StartsWith("Ground_moss") || n.StartsWith("Stone_");

        [MenuItem("SmartChainCity/Montar bairro de férias (casas)")]
        public static string Montar() => MontarSo("");

        /// <summary>Monta um modelo (ou "fim", ou "entrada"); vazio, todos.</summary>
        public static string MontarSo(string qual)
        {
            if (!File.Exists(Cena)) return $"sem {Cena}: o bairro de férias fica só com a rua";
            Directory.CreateDirectory(Malhas);
            Directory.CreateDirectory(Saida);
            var origem = EditorSceneManager.OpenPreviewScene(Cena);
            var palco = EditorSceneManager.NewPreviewScene();
            var conta = new List<string>();
            try
            {
                var pecas = origem.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>())
                    .Where(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)).ToList();
                foreach (var l in Lotes)
                    if (qual == "" || qual == l.modelo) conta.Add(MontarLote(l, pecas, palco));
                if (qual == "" || qual == "entrada") conta.Add(Trecho("FeriasEntrada", palco, false));
                if (qual == "" || qual == "fim") conta.Add(Trecho("FeriasFim", palco, true));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(origem);
                EditorSceneManager.ClosePreviewScene(palco);
            }
            AssetDatabase.SaveAssets();
            return string.Join("\n", conta);
        }

        // ------------------------------------------------------------ o lote

        static string MontarLote(Lote l, List<Transform> pecas, Scene palco)
        {
            // Da cena para o referencial do lote.
            var m = Matrix4x4.Rotate(Quaternion.Euler(0, l.giro, 0)) * Matrix4x4.Translate(-l.origem);
            var junta = new Junta();
            var lote = Novo("FeriasLote_" + l.modelo);
            var dentro = Novo("FeriasDentro_" + l.modelo);
            var portas = Filho(lote.transform, "Portas");
            var colisores = Filho(dentro.transform, "Colisores");
            var luzes = new List<Vector3>();
            var varandas = new List<Vector3>();
            var tirado = new List<string>();
            Vector3? escadaPorao = null;

            foreach (var p in pecas)
            {
                var nome = Nome(p);
                var rs = Renderers(p);
                if (rs.Count == 0) continue;
                var b = Limites(rs, m);
                var daCasa = p.root.name == l.casa;
                var dosMoveis = p.parent && p.parent.name == l.casa + "_Props";
                if (daCasa || dosMoveis)
                {
                    // O porão: o que está inteiro abaixo do gramado.
                    if (l.modelo == "casarao" && (b.max.y < 0.62f || nome.StartsWith("Basement") || nome == "Stairs_basement"))
                    {
                        if (nome == "Stairs_basement") escadaPorao = b.center;
                        tirado.Add(nome);
                        continue;
                    }
                    if (daCasa && p.parent && p.parent.name == "Doors")
                    {
                        foreach (var r in rs)
                            if (r.GetComponent<Animator>()) Porta(r, m, portas, nome);
                            else junta.Por(Parte.Casa, r, m);
                        continue;
                    }
                    foreach (var r in rs) junta.Por(daCasa ? Parte.Casa : Parte.Dentro, r, m);
                    if (dosMoveis)
                    {
                        Colisores(p, m, colisores);
                        if (nome.StartsWith("Lamp_")) luzes.Add(b.center + Vector3.down * 0.15f);
                    }
                    else if (nome.StartsWith("Lamp_")) varandas.Add(b.center);
                    continue;
                }
                // O que é do quintal: o centro dentro do recorte.
                if (p.root.name.StartsWith("House_0") || (p.parent && p.parent.name.StartsWith("House_0"))) continue;
                var piscina = nome.StartsWith("Ground_pool");
                if (Fora(nome) && !piscina) continue;
                var c = b.center;
                if (Mathf.Abs(c.x) > l.testada / 2 || c.z > -3.9f || c.z < -l.fundo) continue;
                // Nada passa da divisa (uma cerca comprida, por exemplo), fora as copas das árvores.
                var arvore = nome.StartsWith("Tree");
                if (!arvore && (b.max.x > l.testada / 2 + 0.6f || b.min.x < -l.testada / 2 - 0.6f)) continue;
                foreach (var r in rs) junta.Por(Planta(nome) || p.root.name == "Exterior_Grass" ? Parte.Verde : Parte.Terreno, r, m, arvore);
                if (nome.StartsWith("Lamp_wall")) varandas.Add(c);
                if (nome.StartsWith("Lamp_street")) Marca(lote.transform, "LuzRua", new Vector3(c.x, b.max.y - 0.3f, b.min.z < -6 ? b.max.z - 0.4f : c.z));
                if (arvore)
                {
                    var pe = m.MultiplyPoint3x4(p.position);
                    var tronco = Filho(lote.transform, "Tronco").gameObject.AddComponent<CapsuleCollider>();
                    tronco.transform.localPosition = pe + Vector3.up * 1.5f;
                    tronco.radius = 0.3f;
                    tronco.height = 3.5f;
                }
            }

            // A rua da frente e o gramado, em módulos.
            var x = -l.testada / 2;
            foreach (var nome in l.rua) x = Modulo(junta, palco, "Road_" + nome, x);
            if (Mathf.Abs(x - l.testada / 2) > 0.01f) throw new Exception($"{l.modelo}: a rua tem {x + l.testada / 2} m, e a testada, {l.testada}");
            var buracos = pecas.Where(p => Nome(p).StartsWith("Ground_pool")).Select(p => Limites(Renderers(p), m)).ToList();
            Gramado(junta, palco, -l.testada / 2, l.testada / 2, -15f, -l.fundo, buracos);
            Cerca(junta, palco, l.testada, l.fundo);
            foreach (var a in buracos.Where(a => Mathf.Abs(a.center.x) < l.testada / 2 && a.center.z > -l.fundo && a.center.z < -15f)) Marca(lote.transform, "Piscina", new Vector3(a.center.x, 0.32f, a.center.z)).localScale = new Vector3(a.size.x - 0.7f, 1, a.size.z - 0.7f);

            // A porta mais perto da escada do porão fica trancada.
            if (escadaPorao is Vector3 e)
            {
                var perto = portas.Cast<Transform>().OrderBy(t => (new Vector2(t.localPosition.x, t.localPosition.z) - new Vector2(e.x, e.z)).sqrMagnitude).First();
                perto.name = "Trancada";
            }
            foreach (var v in varandas.Take(2)) Marca(lote.transform, "LuzVaranda", v);
            foreach (var v in Espalhadas(luzes, 10)) Marca(dentro.transform, "LuzDentro", v);

            var t = junta.Gravar(l.modelo, lote.transform, Parte.Terreno, true) + junta.Gravar(l.modelo, lote.transform, Parte.Casa, true);
            var g = junta.Gravar(l.modelo, lote.transform, Parte.Verde, false);
            var d = junta.Gravar(l.modelo, dentro.transform, Parte.Dentro, false);
            var nPortas = portas.childCount;
            junta.Limpar();
            Salvar(lote);
            Salvar(dentro);
            File.WriteAllLines(Malhas + l.modelo + "-fora.txt", tirado);
            return $"{l.modelo}: casa e terreno {t:N0} triângulos, plantas {g:N0}, móveis {d:N0}, {nPortas} portas, {luzes.Count} luminárias, {tirado.Count} peças do porão fora";
        }

        /// <summary>O começo da rua (12 m, os dois lados) ou a rotatória do fim. O meio da rua em x = 0, para o +z.</summary>
        static string Trecho(string nome, Scene palco, bool fim)
        {
            var junta = new Junta();
            var raiz = Novo(nome);
            if (fim)
            {
                // A boca da rotatória em z = 0 (a peça tem 52 m na direção da rua e 56 m de largura).
                var go = Peca(palco, "Ground/Road_circle");
                var b = Limites(Renderers(go.transform), Matrix4x4.identity);
                // Vira a boca para o -z e encosta em z = 0 (o pivô da peça fica na boca).
                go.transform.rotation = Quaternion.Euler(0, Boca(b), 0);
                b = Limites(Renderers(go.transform), Matrix4x4.identity);
                go.transform.position = new Vector3(-b.center.x, 0, -b.min.z);
                foreach (var r in Renderers(go.transform)) junta.Por(Parte.Terreno, r, Matrix4x4.identity);
                Object.DestroyImmediate(go);
                for (var k = 0; k < 9; k++)
                    foreach (var lado in new[] { -1, 1 }) Arbusto(junta, palco, new Vector3(lado * 27.6f, 0.5f, 2.9f + k * 5.77f), 90);
                for (var k = 0; k < 10; k++) Arbusto(junta, palco, new Vector3(-25.2f + k * 5.6f, 0.5f, 51.6f), 0);
                foreach (var (x, z) in new[] { (-22f, 46f), (22f, 46f), (-21f, 8f), (21f, 8f) }) Arvore(junta, palco, raiz.transform, new Vector3(x, 0.5f, z), "Tree_skinned_large");
            }
            else
            {
                foreach (var lado in new[] { 90f, -90f })
                {
                    var m = Matrix4x4.TRS(new Vector3(0, 0, 6f), Quaternion.Euler(0, lado, 0), Vector3.one);
                    var x = -6f;
                    foreach (var r in new[] { "8x", "4x" }) x = Modulo(junta, palco, "Road_" + r, x, m);
                    Gramado(junta, palco, -6f, 6f, -15f, -31f, new List<Bounds>(), m);
                    foreach (var rx in new[] { -3f, 3f }) Arbusto(junta, palco, m.MultiplyPoint3x4(new Vector3(rx, 0.5f, -30.6f)), lado);
                }
                foreach (var x in new[] { -12f, 12f }) Arvore(junta, palco, raiz.transform, new Vector3(x, 0.5f, 5f), "Tree_skinned_small");
            }
            var t = junta.Gravar(nome, raiz.transform, Parte.Terreno, true);
            junta.Limpar();
            Salvar(raiz);
            return $"{nome}: {t:N0} triângulos";
        }

        /// <summary>O giro que leva a boca da rotatória (no x, do lado do pivô) para o -z.</summary>
        static float Boca(Bounds b) => Mathf.Abs(b.max.x) < Mathf.Abs(b.min.x) ? 90 : -90;

        // ------------------------------------------------------------ os módulos do chão

        static GameObject Peca(Scene palco, string caminho)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(Pacote + "Prefabs/" + caminho + ".prefab");
            if (!pf) throw new Exception("falta a peça " + caminho);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, palco);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return go;
        }

        /// <summary>Uma meia rua a partir de `x`, com o meio da rua em z = 0. Devolve onde ela termina.</summary>
        static float Modulo(Junta junta, Scene palco, string nome, float x, Matrix4x4? m = null)
        {
            var go = Peca(palco, "Ground/" + nome);
            // A peça vai do pivô 15 m para o -z e, em x, um pouco além da medida do nome.
            var largura = nome.Contains("1x") ? 1f : nome.Contains("4x") ? 4f : 8f;
            var b = Limites(Renderers(go.transform), Matrix4x4.identity);
            go.transform.position = new Vector3(x + largura / 2 - b.center.x, 0, 0);
            foreach (var r in Renderers(go.transform)) junta.Por(Parte.Terreno, r, m ?? Matrix4x4.identity);
            Object.DestroyImmediate(go);
            return x + largura;
        }

        /// <summary>O gramado atrás da rua, em placas de 4 × 8 m, sem as que caem na piscina.</summary>
        static void Gramado(Junta junta, Scene palco, float x0, float x1, float z0, float z1, List<Bounds> buracos, Matrix4x4? m = null)
        {
            for (var z = z0; z > z1 + 0.1f; z -= 8f)
                for (var x = x0; x < x1 - 0.1f; x += 2f)
                {
                    var c = new Vector3(x + 1f, 0.5f, z - 4f);
                    // Na faixa da piscina, a placa é cortada em volta dela.
                    var livres = new List<(float a, float b)> { (z - 8f, z) };
                    foreach (var h in buracos)
                    {
                        if (c.x + 1f <= h.min.x + 0.02f || c.x - 1f >= h.max.x - 0.02f) continue;
                        livres = livres.SelectMany(f => new[] { (f.a, Mathf.Min(f.b, h.min.z)), (Mathf.Max(f.a, h.max.z), f.b) }).Where(f => f.Item2 - f.Item1 > 0.02f).ToList();
                    }
                    foreach (var (a, b) in livres)
                    {
                        var go = Peca(palco, "Ground/Ground_2x8x");
                        var lim = Limites(Renderers(go.transform), Matrix4x4.identity);
                        go.transform.localScale = new Vector3(1, 1, (b - a) / lim.size.z);
                        lim = Limites(Renderers(go.transform), Matrix4x4.identity);
                        go.transform.position = new Vector3(c.x - lim.center.x, 0.5f - lim.center.y, (a + b) / 2 - lim.center.z);
                        foreach (var r in Renderers(go.transform)) junta.Por(Parte.Terreno, r, m ?? Matrix4x4.identity);
                        Object.DestroyImmediate(go);
                    }
                }
        }

        /// <summary>A cerca viva no fundo do lote.</summary>
        static void Cerca(Junta junta, Scene palco, float testada, float fundo)
        {
            var n = Mathf.CeilToInt(testada / 6f);
            for (var k = 0; k < n; k++) Arbusto(junta, palco, new Vector3(-testada / 2 + (k + 0.5f) * testada / n, 0.5f, -fundo + 0.4f), 0);
        }

        static void Arbusto(Junta junta, Scene palco, Vector3 p, float giro) => Solta(junta, palco, "Props_exterior/Background_bush_6x", p, giro, false);

        static void Arvore(Junta junta, Scene palco, Transform raiz, Vector3 p, string nome)
        {
            Solta(junta, palco, "Props_exterior/" + nome, p, p.x * 37f % 360f, true);
            var c = Filho(raiz, "Tronco").gameObject.AddComponent<CapsuleCollider>();
            c.transform.localPosition = p + Vector3.up * 1.5f;
            c.radius = 0.3f;
            c.height = 3.5f;
        }

        static void Solta(Junta junta, Scene palco, string caminho, Vector3 p, float giro, bool folha)
        {
            var go = Peca(palco, caminho);
            go.transform.rotation = Quaternion.Euler(0, giro, 0);
            var b = Limites(Renderers(go.transform), Matrix4x4.identity);
            go.transform.position = folha ? p : new Vector3(p.x - b.center.x, p.y - b.min.y, p.z - b.center.z);
            foreach (var r in Renderers(go.transform)) junta.Por(Parte.Terreno, r, Matrix4x4.identity, true);
            Object.DestroyImmediate(go);
        }

        // ------------------------------------------------------------ as portas, os colisores e as marcas

        /// <summary>A folha da porta como objeto próprio, no eixo da dobradiça. As de fora têm o prefixo "Fora".</summary>
        static void Porta(Renderer r, Matrix4x4 m, Transform portas, string nome)
        {
            var quem = nome.Contains("garage") ? "Garagem" : nome.Contains("exterior") ? "Fora" : "Dentro";
            var t = Filho(portas, quem);
            Encaixar(t, m * r.transform.localToWorldMatrix);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
            foreach (var b in r.GetComponents<BoxCollider>())
            {
                var c = t.gameObject.AddComponent<BoxCollider>();
                c.center = b.center;
                c.size = b.size;
            }
        }

        /// <summary>Os colisores do móvel, em caixas (a malha côncava vira a caixa dela).</summary>
        static void Colisores(Transform p, Matrix4x4 m, Transform pai)
        {
            foreach (var c in p.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger) continue;
                Bounds b;
                if (c is BoxCollider q) b = new Bounds(q.center, q.size);
                else if (c is MeshCollider k && k.sharedMesh) b = k.sharedMesh.bounds;
                else continue;
                var tam = Vector3.Scale(b.size, c.transform.lossyScale);
                // O miúdo (copos, livros, quadros) não segura o avatar.
                if (Mathf.Max(Mathf.Abs(tam.x), Mathf.Abs(tam.y), Mathf.Abs(tam.z)) < 0.35f || Mathf.Abs(tam.y) < 0.12f) continue;
                var t = Filho(pai, "c");
                Encaixar(t, m * c.transform.localToWorldMatrix);
                var novo = t.gameObject.AddComponent<BoxCollider>();
                novo.center = b.center;
                novo.size = b.size;
            }
        }

        static void Encaixar(Transform t, Matrix4x4 m)
        {
            t.localPosition = m.GetPosition();
            t.localRotation = m.rotation;
            t.localScale = m.lossyScale;
        }

        static Transform Marca(Transform pai, string nome, Vector3 p)
        {
            var t = Filho(pai, nome);
            t.localPosition = p;
            return t;
        }

        /// <summary>Até `n` pontos, os mais espalhados pela casa.</summary>
        static List<Vector3> Espalhadas(List<Vector3> pontos, int n)
        {
            var l = new List<Vector3>();
            while (l.Count < Mathf.Min(n, pontos.Count))
            {
                var melhor = l.Count == 0 ? pontos[0] : pontos.OrderByDescending(p => l.Min(q => (p - q).sqrMagnitude)).First();
                if (l.Count > 0 && l.Min(q => (melhor - q).sqrMagnitude) < 4f) break;
                l.Add(melhor);
            }
            return l;
        }

        static GameObject Novo(string nome) => new GameObject(nome);

        static Transform Filho(Transform pai, string nome)
        {
            var t = new GameObject(nome).transform;
            t.SetParent(pai, false);
            return t;
        }

        static void Salvar(GameObject go)
        {
            PrefabUtility.SaveAsPrefabAsset(go, Saida + go.name + ".prefab");
            Object.DestroyImmediate(go);
        }

        static string Nome(Transform p)
        {
            var fonte = PrefabUtility.GetCorrespondingObjectFromSource(p.gameObject);
            return fonte ? fonte.name : p.name;
        }

        static List<Renderer> Renderers(Transform p) => p.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer) && MalhaDe(r)).ToList();

        static Mesh MalhaDe(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;

        static Bounds Limites(List<Renderer> rs, Matrix4x4 m)
        {
            Bounds? total = null;
            foreach (var r in rs)
            {
                var b = r.bounds;
                for (var k = 0; k < 8; k++)
                {
                    var p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1)));
                    if (total is Bounds t)
                    {
                        t.Encapsulate(p);
                        total = t;
                    }
                    else total = new Bounds(p, Vector3.zero);
                }
            }
            return total ?? default;
        }

        // ------------------------------------------------------------ a junção das malhas

        /// <summary>Junta as peças de cada parte numa malha só, com um submesh por material.</summary>
        class Junta
        {
            readonly Dictionary<Parte, Dictionary<Material, List<CombineInstance>>> partes = new Dictionary<Parte, Dictionary<Material, List<CombineInstance>>>();
            readonly HashSet<Material> folhas = new HashSet<Material>();
            readonly List<Mesh> provisorias = new List<Mesh>();

            public void Por(Parte parte, Renderer r, Matrix4x4 m, bool folha = false)
            {
                var malha = MalhaDe(r);
                var matriz = m * r.transform.localToWorldMatrix;
                if (r is SkinnedMeshRenderer s)
                {
                    malha = new Mesh();
                    s.BakeMesh(malha, true);
                    provisorias.Add(malha);
                }
                if (matriz.determinant < 0)
                {
                    // A peça espelhada: os triângulos trocam de ordem para continuarem virados para fora.
                    malha = Object.Instantiate(malha);
                    for (var i = 0; i < malha.subMeshCount; i++) malha.SetTriangles(malha.GetTriangles(i).Reverse().ToArray(), i);
                    provisorias.Add(malha);
                }
                if (!partes.TryGetValue(parte, out var porMaterial)) partes[parte] = porMaterial = new Dictionary<Material, List<CombineInstance>>();
                var mats = r.sharedMaterials;
                for (var i = 0; i < malha.subMeshCount && i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    if (folha) folhas.Add(mats[i]);
                    if (!porMaterial.TryGetValue(mats[i], out var lista)) porMaterial[mats[i]] = lista = new List<CombineInstance>();
                    lista.Add(new CombineInstance { mesh = malha, subMeshIndex = i, transform = matriz });
                }
            }

            /// <summary>Grava a malha da parte e o objeto dela em `raiz`; com `colide`, um colisor de malha sem as folhas. Devolve os triângulos.</summary>
            public long Gravar(string nome, Transform raiz, Parte parte, bool colide)
            {
                if (!partes.TryGetValue(parte, out var porMaterial)) return 0;
                var mats = porMaterial.Keys.OrderBy(k => k.name).ToArray();
                var total = Uma(mats, porMaterial);
                total.name = $"{nome}_{parte}";
                var tri = Enumerable.Range(0, total.subMeshCount).Sum(i => (long)total.GetIndexCount(i) / 3);
                MeshUtility.SetMeshCompression(total, ModelImporterMeshCompression.Medium);
                MeshLodUtility.GenerateMeshLods(total);
                Guardar(total, total.name);
                var go = Filho(raiz, parte.ToString()).gameObject;
                go.AddComponent<MeshFilter>().sharedMesh = total;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mats;
                r.shadowCastingMode = parte == Parte.Verde ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (colide)
                {
                    var solidos = mats.Where(k => !folhas.Contains(k)).ToArray();
                    var c = Uma(solidos, porMaterial, true);
                    c.name = $"{nome}_{parte}_colisor";
                    Guardar(c, c.name);
                    go.AddComponent<MeshCollider>().sharedMesh = c;
                }
                return tri;
            }

            /// <summary>As malhas de passagem (as árvores e as peças espelhadas) saem da memória.</summary>
            public void Limpar()
            {
                foreach (var p in provisorias) Object.DestroyImmediate(p);
                provisorias.Clear();
            }

            static void Guardar(Mesh m, string nome)
            {
                var f = Malhas + nome + ".asset";
                AssetDatabase.DeleteAsset(f);
                AssetDatabase.CreateAsset(m, f);
            }

            static Mesh Uma(Material[] mats, Dictionary<Material, List<CombineInstance>> porMaterial, bool soForma = false)
            {
                var partes = new List<CombineInstance>();
                foreach (var k in mats)
                {
                    var sub = new Mesh { indexFormat = IndexFormat.UInt32 };
                    sub.CombineMeshes(porMaterial[k].ToArray(), true, true);
                    partes.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity });
                }
                var m = new Mesh { indexFormat = IndexFormat.UInt32 };
                m.CombineMeshes(partes.ToArray(), soForma, false);
                foreach (var p in partes) Object.DestroyImmediate(p.mesh);
                m.uv2 = null;
                m.uv3 = null;
                m.uv4 = null;
                m.colors32 = null;
                if (soForma)
                {
                    m.normals = null;
                    m.tangents = null;
                    m.uv = null;
                }
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
