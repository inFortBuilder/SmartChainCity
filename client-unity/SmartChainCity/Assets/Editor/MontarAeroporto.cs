// Prepara o terminal do aeroporto (Aeroporto.cs) a partir do modelo do CGTrader, que fica fora do git:
//   Assets/_ThirdParty/CGTrader/Aeroporto/TerminalAeroporto.fbx e as texturas modernairportterminal3dmodel_*.JPEG
// (a cor, o metálico, a rugosidade e a normal). Gera, na mesma pasta:
// - o material URP/Lit, com o mapa metálico + lisura (o metálico no R, 1 − a rugosidade no A) montado das duas texturas;
// - o prefab Resources/AeroportoTerminal: o modelo em pé (ele vem com o Z para cima), virado com as pontes de embarque
//   para o oeste da web (o pátio), com 180 m de lado, o chão em y = 0 e o centro da planta na origem; e os colisores
//   aproximados (o saguão, a torre e as pontes), para o avatar não atravessar o prédio no street view.
// - a malha reduzida: o modelo tem ~1 milhão de triângulos, demais para o build Web (o Resources entra sempre no build).
//   O importador gera os Mesh LODs (Unity 6.2+); o nível escolhido vira o asset TerminalAeroporto_Malha, com os LODs dele.
// Sem o modelo, nada é gerado e o aeroporto aparece sem o terminal.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SmartChainCity.EditorTools
{
    public static class MontarAeroporto
    {
        const string Pasta = "Assets/_ThirdParty/CGTrader/Aeroporto";
        const string Modelo = Pasta + "/TerminalAeroporto.fbx";
        const string Texturas = Pasta + "/modernairportterminal3dmodel_";
        const string Prefab = Pasta + "/Resources/AeroportoTerminal.prefab";
        /// <summary>O lado do terminal (m): o modelo vem normalizado em 1 unidade.</summary>
        const float Lado = 180f;
        /// <summary>O Mesh LOD do modelo que vira a malha do jogo (2: ~284 mil triângulos dos 964 mil; no 3 a torre
        /// já fura e ondula).</summary>
        const int Nivel = 2;

        [MenuItem("SmartChainCity/Montar aeroporto (terminal)")]
        public static string Montar()
        {
            if (!File.Exists(Modelo)) return $"sem {Modelo}: o aeroporto fica sem o terminal";
            Importador();
            var material = Material();
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Modelo);

            var raiz = new GameObject("AeroportoTerminal");
            var modelo = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(modelo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            modelo.name = "Modelo";
            modelo.transform.SetParent(raiz.transform, false);
            // Em pé (o Z do modelo vira o Y) e as pontes de embarque para o +x do Unity (o oeste da web, onde fica o pátio).
            modelo.transform.localRotation = Quaternion.Euler(-90f, 180f, 0f);
            modelo.transform.localScale = Vector3.one * Lado;
            foreach (var f in modelo.GetComponentsInChildren<MeshFilter>()) f.sharedMesh = Reduzida(f.sharedMesh);
            foreach (var r in modelo.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            // O chão em y = 0 e o centro da planta na origem.
            var b = Limites(modelo);
            modelo.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            b = Limites(modelo);
            Colisores(raiz.transform, b);

            Directory.CreateDirectory(Path.GetDirectoryName(Prefab));
            PrefabUtility.SaveAsPrefabAsset(raiz, Prefab);
            Object.DestroyImmediate(raiz);
            AssetDatabase.SaveAssets();
            return $"terminal: {b.size.x:0} × {b.size.z:0} m, {b.size.y:0} m de altura ({Prefab})";
        }

        /// <summary>Só os triângulos e os vértices do nível escolhido, num asset ao lado do modelo, com os Mesh LODs dele.</summary>
        static Mesh Reduzida(Mesh cheia)
        {
            var doNivel = cheia.GetIndices(0, Mathf.Min(Nivel, cheia.lodCount - 1), true);
            int[] indices = new int[doNivel.Length], novo = new int[cheia.vertexCount];
            Vector3[] v = cheia.vertices, n = cheia.normals;
            var t = cheia.tangents;
            var uv = cheia.uv;
            var usados = new List<int>();
            for (var i = 0; i < indices.Length; i++)
            {
                var k = doNivel[i];
                if (novo[k] == 0)
                {
                    usados.Add(k);
                    novo[k] = usados.Count; // +1: o 0 é "ainda não visto"
                }
                indices[i] = novo[k] - 1;
            }
            T[] Filtra<T>(T[] a) => a.Length == 0 ? a : usados.ConvertAll(k => a[k]).ToArray();
            var m = new Mesh { name = "TerminalAeroporto_Malha", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.vertices = Filtra(v);
            m.normals = Filtra(n);
            m.tangents = Filtra(t);
            m.uv = Filtra(uv);
            m.triangles = indices;
            m.RecalculateBounds();
            MeshUtility.SetMeshCompression(m, ModelImporterMeshCompression.Medium);
            MeshLodUtility.GenerateMeshLods(m);
            AssetDatabase.CreateAsset(m, Pasta + "/TerminalAeroporto_Malha.asset");
            return m;
        }

        static Bounds Limites(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>
        /// Os colisores aproximados: o embasamento em três blocos e a torre, pelos contornos medidos na planta do modelo
        /// (em metros, com o centro da planta na origem; +x é o lado do pátio, +z é o sul da web).
        /// </summary>
        static void Colisores(Transform raiz, Bounds b)
        {
            var c = new GameObject("Colisores").transform;
            c.SetParent(raiz, false);
            void Caixa(string nome, float x0, float x1, float z0, float z1, float alto)
            {
                var go = new GameObject(nome);
                go.transform.SetParent(c, false);
                go.transform.localPosition = new Vector3((x0 + x1) / 2, alto / 2, (z0 + z1) / 2);
                go.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, alto, z1 - z0);
            }
            Caixa("Embasamento", -74f, 20f, -88f, 56f, 14f);
            Caixa("Ala do pátio", 20f, 43f, -56f, 80f, 14f);
            Caixa("Ala sul", -3f, 20f, 56f, 80f, 14f);
            Caixa("Torre", 9f, 37f, -23f, 19f, b.size.y);
        }

        static void Importador()
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(Modelo);
            var muda = false;
            if (imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; muda = true; }
            if (imp.importAnimation) { imp.importAnimation = false; muda = true; }
            if (imp.meshCompression != ModelImporterMeshCompression.Medium) { imp.meshCompression = ModelImporterMeshCompression.Medium; muda = true; }
            if (!imp.isReadable) { imp.isReadable = true; muda = true; }
            if (!imp.generateMeshLods) { imp.generateMeshLods = true; muda = true; }
            if (muda) imp.SaveAndReimport();
        }

        static Material Material()
        {
            var caminho = Pasta + "/TerminalAeroporto.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (!m)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, caminho);
            }
            var cor = Textura(Texturas + "basecolor.JPEG", false);
            var normal = Textura(Texturas + "normal.JPEG", true);
            m.SetTexture("_BaseMap", cor);
            m.SetColor("_BaseColor", Color.white);
            if (normal)
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            var ms = MetalicoLisura();
            if (ms)
            {
                m.SetTexture("_MetallicGlossMap", ms);
                m.SetFloat("_Smoothness", 1f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D Textura(string caminho, bool normal)
        {
            var imp = AssetImporter.GetAtPath(caminho) as TextureImporter;
            if (!imp) return null;
            var tipo = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (imp.textureType != tipo || imp.maxTextureSize != 4096)
            {
                imp.textureType = tipo;
                imp.maxTextureSize = 4096;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(caminho);
        }

        /// <summary>O mapa do URP/Lit: o metálico no R e a lisura (1 − a rugosidade) no A, num PNG ao lado.</summary>
        static Texture2D MetalicoLisura()
        {
            var saida = Pasta + "/TerminalAeroporto_MetalLisura.png";
            if (File.Exists(saida)) return AssetDatabase.LoadAssetAtPath<Texture2D>(saida);
            var met = Ler(Texturas + "metallic.JPEG");
            var rug = Ler(Texturas + "roughness.JPEG");
            if (met == null || rug == null) return null;
            int w = rug.width, h = rug.height;
            var pm = met.GetPixels(0, 0, met.width, met.height);
            var pr = rug.GetPixels();
            var px = new Color[w * h];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var m = pm[(y * met.height / h) * met.width + x * met.width / w].r;
                    px[y * w + x] = new Color(m, 0, 0, 1f - pr[y * w + x].r);
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            t.SetPixels(px);
            File.WriteAllBytes(saida, t.EncodeToPNG());
            AssetDatabase.ImportAsset(saida);
            var imp = (TextureImporter)AssetImporter.GetAtPath(saida);
            imp.sRGBTexture = false;
            imp.maxTextureSize = 4096;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(saida);
        }

        static Texture2D Ler(string caminho)
        {
            if (!File.Exists(caminho)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            return t.LoadImage(File.ReadAllBytes(caminho)) ? t : null;
        }
    }
}
