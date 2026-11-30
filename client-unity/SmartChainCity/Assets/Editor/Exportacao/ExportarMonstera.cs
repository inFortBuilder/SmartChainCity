// Exporta a Monstera deliciosa das rotatórias para GLB (menu SmartChainCity > Exportar Monstera das rotatórias, ou
// pela linha de comando: unity command script run --file ... / script eval 'return await
// SmartChainCity.EditorTools.ExportarMonstera.Exportar();').
//
// O modelo é comprado (CGTrader) e fica fora do git, em Assets/_ThirdParty/CGTrader/Vegetacao/MonsteraDeliciosa
// (o FBX e as texturas). O FBX chega sem as texturas ligadas, então aqui:
// - cada folha ganha uma textura RGBA: a cor (leaf_1_color_a ou _b) com a máscara (leaf_1_mask_1 ou _2) no alfa,
//   em 1024 px;
// - os materiais são URP/Lit com recorte pelo alfa (0,5) e os dois lados; o caule fica verde, sem textura;
// - a planta fica com 3,2 m de altura (o FBX vem com 21 m), com a base no chão e o centro em (0, 0).
// Sai em .local/modelos/monstera/monstera-full.glb. Depois, o tools/scc-builder faz os LODs:
//   node bin/convert.js -i ../../.local/modelos/monstera/monstera-full.glb -o ../../.local/modelos/monstera/monstera.glb --preset scc
// O mapa web (rotatorias.js) e o Unity (CidadePittsburg.cs) usam o monstera-lod2.glb (~5% dos triângulos).
using System.IO;
using System.Threading.Tasks;
using GLTFast.Export;
using UnityEditor;
using UnityEngine;

namespace SmartChainCity.EditorTools
{
    public static class ExportarMonstera
    {
        const string Pasta = "Assets/_ThirdParty/CGTrader/Vegetacao/MonsteraDeliciosa";
        const string Saida = "../../.local/modelos/monstera/monstera-full.glb";
        const float Altura = 3.2f;
        const int Lado = 1024;

        [MenuItem("SmartChainCity/Exportar Monstera das rotatórias")]
        static async void Menu() => Debug.Log(await Exportar());

        public static async Task<string> Exportar()
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Pasta + "/monsterra.fbx");
            if (!fbx) return $"sem o modelo em {Pasta} (comprado, fora do git)";

            var folha1 = Folha("monsterra_deliciosa_leaf_1_color_a.jpg", "monsterra_deliciosa_leaf_1_mask_1.jpg");
            var folha2 = Folha("monsterra_deliciosa_leaf_1_color_b.jpg", "monsterra_deliciosa_leaf_1_mask_2.jpg");
            var caule = Lit("MonsteraCaule", new Color(0.24f, 0.4f, 0.19f), null);
            var mats = new[] { caule, Lit("MonsteraFolha1", Color.white, folha1), Lit("MonsteraFolha2", Color.white, folha2) };

            var raiz = new GameObject("monstera");
            var planta = (GameObject)Object.Instantiate(fbx, raiz.transform);
            planta.name = "planta";
            foreach (var r in planta.GetComponentsInChildren<Renderer>()) r.sharedMaterials = mats;
            // Altura de 3,2 m, base em y = 0 e centro em (0, 0).
            var b = Limites(planta);
            var k = Altura / b.size.y;
            planta.transform.localScale *= k;
            b = Limites(planta);
            planta.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Limites(planta);

            var caminho = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Saida));
            Directory.CreateDirectory(Path.GetDirectoryName(caminho));
            var export = new GameObjectExport(new ExportSettings
            {
                Format = GltfFormat.Binary,
                FileConflictResolution = FileConflictResolution.Overwrite,
            });
            export.AddScene(new[] { raiz }, "monstera");
            var ok = await export.SaveToFileAndDispose(caminho);
            Object.DestroyImmediate(raiz);
            var tris = 0;
            foreach (var mf in fbx.GetComponentsInChildren<MeshFilter>())
                for (var s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)mf.sharedMesh.GetIndexCount(s) / 3;
            return ok
                ? $"{caminho}: {tris} triângulos, {b.size.x:0.0} × {b.size.y:0.0} × {b.size.z:0.0} m, {new FileInfo(caminho).Length / 1e6:0.0} MB"
                : "a exportação falhou (ver o console)";
        }

        static Bounds Limites(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>A cor com a máscara no alfa, em 1024 × 1024.</summary>
        static Texture2D Folha(string cor, string mascara)
        {
            var c = Reduzir(Ler(cor));
            var m = Reduzir(Ler(mascara));
            var pc = c.GetPixels32();
            var pm = m.GetPixels32();
            for (var i = 0; i < pc.Length; i++) pc[i].a = pm[i].r;
            var t = new Texture2D(Lado, Lado, TextureFormat.RGBA32, true) { name = Path.GetFileNameWithoutExtension(cor) + "_alfa" };
            t.SetPixels32(pc);
            t.Apply(true);
            return t;
        }

        static Texture2D Ler(string arquivo)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(Path.Combine(Pasta, "maps", arquivo)));
            return t;
        }

        static Texture2D Reduzir(Texture2D t)
        {
            var rt = RenderTexture.GetTemporary(Lado, Lado, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(t, rt);
            var antes = RenderTexture.active;
            RenderTexture.active = rt;
            var r = new Texture2D(Lado, Lado, TextureFormat.RGBA32, false);
            r.ReadPixels(new Rect(0, 0, Lado, Lado), 0, 0);
            r.Apply();
            RenderTexture.active = antes;
            RenderTexture.ReleaseTemporary(rt);
            return r;
        }

        static Material Lit(string nome, Color cor, Texture2D tex)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = nome };
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", 0.25f);
            m.SetFloat("_Cull", 0f); // as folhas são finas: os dois lados
            m.doubleSidedGI = true;
            if (tex)
            {
                m.SetTexture("_BaseMap", tex);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
            }
            return m;
        }
    }
}
