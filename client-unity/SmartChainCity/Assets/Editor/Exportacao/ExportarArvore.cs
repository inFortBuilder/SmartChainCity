// Exporta a árvore da calçada (o plátano SpeedTree comprado, fora do git) para GLB, para o mapa web (menu
// SmartChainCity > Exportar árvore da calçada, ou: unity command script eval 'return await
// SmartChainCity.EditorTools.ExportarArvore.Exportar();').
//
// No Unity, a árvore é o próprio SpeedTree (Arvore-2/Plane_Tree_Green_New.st, com 3 LODs e o shader SpeedTree8 do
// URP; ver RuaViva.cs). O glTF não tem esse shader, então aqui:
// - vai o LOD 1 (~8,2 mil triângulos): o LOD 0 tem 14,6 mil e a web desenha dezenas de árvores em volta do avatar;
// - os materiais viram URP/Lit: a casca (WhiteBirchBark_G2) e as folhas (Plane_Tree_Green_New, com o alfa da
//   própria textura e recorte em 0,5, dos dois lados), com as texturas reduzidas para 1024 px;
// - a árvore fica com 10 m de altura (o SpeedTree vem com 18,8 m), com a base no chão e o centro em (0, 0).
// Sai em .local/modelos/arvore/arvore-full.glb. Depois, no tools/scc-builder:
//   node bin/convert.js -i ../../.local/modelos/arvore/arvore-full.glb -o ../../.local/modelos/arvore/arvore.glb --preset scc
//   node bin/model-alpha-mask.js ../../.local/modelos/arvore/arvore.glb
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GLTFast.Export;
using UnityEditor;
using UnityEngine;

namespace SmartChainCity.EditorTools
{
    public static class ExportarArvore
    {
        public const string Modelo = "Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2/Plane_Tree_Green_New.st";
        const string Pasta = "Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2";
        const string Saida = "../../.local/modelos/arvore/arvore-full.glb";
        const float Altura = 10f;
        const int Lado = 1024;

        [MenuItem("SmartChainCity/Exportar árvore da calçada")]
        static async void Menu() => Debug.Log(await Exportar());

        public static async Task<string> Exportar()
        {
            var st = AssetDatabase.LoadAssetAtPath<GameObject>(Modelo);
            if (!st) return $"sem o modelo em {Modelo} (comprado, fora do git)";
            var lod1 = st.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name.EndsWith("_LOD1"))
                ?? st.GetComponentsInChildren<MeshFilter>(true).First();

            var casca = Lit("ArvoreCasca", Reduzir(Ler("WhiteBirchBark_G2_Color.png"), Lado / 2, Lado), false);
            var folha = Lit("ArvoreFolha", Reduzir(Ler("Plane_Tree_Green_New_Color.png"), Lado, Lado), true);
            var raiz = new GameObject("arvore");
            var go = new GameObject("plataneiro");
            go.transform.SetParent(raiz.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = lod1.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            // A ordem dos submeshes é a dos materiais do SpeedTree: casca, depois folhas.
            var nomes = lod1.GetComponent<MeshRenderer>().sharedMaterials.Select(m => m.name).ToArray();
            mr.sharedMaterials = nomes.Select(n => n.Contains("Bark") ? casca : folha).ToArray();

            var b = mr.bounds;
            go.transform.localScale = Vector3.one * (Altura / b.size.y);
            b = mr.bounds;
            go.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = mr.bounds;

            var caminho = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Saida));
            Directory.CreateDirectory(Path.GetDirectoryName(caminho));
            var export = new GameObjectExport(new ExportSettings { Format = GltfFormat.Binary, FileConflictResolution = FileConflictResolution.Overwrite });
            export.AddScene(new[] { raiz }, "arvore");
            var ok = await export.SaveToFileAndDispose(caminho);
            Object.DestroyImmediate(raiz);
            var tris = 0;
            for (var s = 0; s < lod1.sharedMesh.subMeshCount; s++) tris += (int)lod1.sharedMesh.GetIndexCount(s) / 3;
            return ok
                ? $"{caminho}: {lod1.name}, {tris} triângulos, {b.size.x:0.0} × {b.size.y:0.0} × {b.size.z:0.0} m, {new FileInfo(caminho).Length / 1e6:0.0} MB"
                : "a exportação falhou (ver o console)";
        }

        static Texture2D Ler(string arquivo)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(Path.Combine(Pasta, arquivo)));
            return t;
        }

        static Texture2D Reduzir(Texture2D t, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(t, rt);
            var antes = RenderTexture.active;
            RenderTexture.active = rt;
            var r = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = t.name };
            r.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            r.Apply(true);
            RenderTexture.active = antes;
            RenderTexture.ReleaseTemporary(rt);
            return r;
        }

        static Material Lit(string nome, Texture2D tex, bool recorte)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = nome };
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Smoothness", 0.2f);
            if (recorte)
            {
                m.SetFloat("_Cull", 0f);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
            }
            return m;
        }
    }
}
