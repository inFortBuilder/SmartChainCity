// Liga à AgenciaBanco (a agência do New Bank) os assets de fora do git, se estiverem no projeto:
// - a fachada: o kit modular do CGTrader (Assets/_ThirdParty/CGTrader/Banco/Fachada, FBX e texturas TGA). Aqui viram
//   materiais URP/Lit (cor e normal) e o prefab FachadaNewBank: os três níveis da casca de 24 m × 24 m (térreo com
//   vitrine, andar e topo), a porta dupla de vidro e o toldo, com a frente para +z;
// - o interior: o Bank Interior da Icepun (Assets/_ThirdParty/Icepun/Bank_Interior, pacote URP).
// Sem eles, a agência fica com blocos lisos e sem o interior.
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class MontarBanco
    {
        const string Kit = "Assets/_ThirdParty/CGTrader/Banco/Fachada";
        const string Interior = "Assets/_ThirdParty/Icepun/Bank_Interior/Prefabs/Bank_Interior.prefab";

        public static string Configurar(AgenciaBanco agencia, Material materialBase)
        {
            agencia.materialBase = materialBase;
            agencia.materialTexto = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materiais/Pittsburg/PredioTexto.mat");
            agencia.interior = AssetDatabase.LoadAssetAtPath<GameObject>(Interior);
            agencia.fachada = AssetDatabase.IsValidFolder(Kit) ? Fachada() : null;
            return $"fachada {(agencia.fachada ? "do kit" : "lisa")}, interior {(agencia.interior ? "Icepun" : "ausente")}";
        }

        /// <summary>O material do kit pelo nome do material do FBX: textura (_A cor, _N normal) ou cor lisa (vidros, gesso).</summary>
        static Material Material(string nome)
        {
            var pasta = $"{Kit}/Materiais";
            if (!AssetDatabase.IsValidFolder(pasta)) AssetDatabase.CreateFolder(Kit, "Materiais");
            var caminho = $"{pasta}/{nome}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (m) return m;
            m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial) { name = nome };
            var baseNome = nome.Replace("_mat", "").Replace("_TintA", "");
            var cor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Kit}/Texturas/{baseNome}_A.tga");
            m.SetFloat("_Smoothness", 0.25f);
            if (cor)
            {
                m.SetTexture("_BaseMap", cor);
                m.mainTexture = cor;
                var caminhoN = $"{Kit}/Texturas/{baseNome}_N.tga";
                if (AssetImporter.GetAtPath(caminhoN) is TextureImporter imp)
                {
                    if (imp.textureType != TextureImporterType.NormalMap)
                    {
                        imp.textureType = TextureImporterType.NormalMap;
                        imp.SaveAndReimport();
                    }
                    m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(caminhoN));
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            switch (baseNome)
            {
                case "BusStopGlass":
                    // O vidro das vitrines e da porta: azul-esverdeado, transparente e liso.
                    m.SetColor("_BaseColor", new Color(0.55f, 0.72f, 0.78f, 0.35f));
                    m.SetFloat("_Surface", 1);
                    m.SetFloat("_Blend", 0);
                    m.SetFloat("_ZWrite", 0);
                    m.SetFloat("_Smoothness", 0.95f);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.renderQueue = (int)RenderQueue.Transparent;
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    break;
                case "GlassOpaque":
                    // O vidro das janelas: reflete o céu e deixa ver a luz quente de dentro.
                    m.SetColor("_BaseColor", new Color(0.36f, 0.46f, 0.55f));
                    m.SetFloat("_Smoothness", 0.9f);
                    m.SetColor("_EmissionColor", new Color(0.3f, 0.26f, 0.18f));
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    break;
                case "Plaster":
                    // A base da fachada em pedra clara (a do kit é escura demais para um banco).
                    m.SetTexture("_BaseMap", null);
                    m.mainTexture = null;
                    m.SetColor("_BaseColor", new Color(0.8f, 0.78f, 0.72f));
                    m.SetFloat("_Smoothness", 0.35f);
                    break;
                case "Drywall":
                    m.SetColor("_BaseColor", new Color(0.86f, 0.85f, 0.82f));
                    break;
                case "Window":
                case "StoreWindow":
                    m.SetFloat("_Smoothness", 0.6f);
                    break;
            }
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        static GameObject Peca(Transform pai, string fbx, Vector3 p, float rumo = 0)
        {
            var modelo = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kit}/Modelos/{fbx}.fbx");
            if (!modelo) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(modelo, pai);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, rumo, 0);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                    if (mats[i]) mats[i] = Material(mats[i].name.Replace(" (Instance)", ""));
                r.sharedMaterials = mats;
            }
            return go;
        }

        /// <summary>O prefab da fachada: a casca de três níveis centrada, com a porta e o toldo na frente (+z).</summary>
        static GameObject Fachada()
        {
            var raiz = new GameObject("FachadaNewBank");
            const float m = 12f;
            Peca(raiz.transform, "Building_LevelModularShell_Bottom", new Vector3(-m, 0, m));
            Peca(raiz.transform, "Building_LevelModularShell_Mid", new Vector3(-m, 3.5f, m));
            Peca(raiz.transform, "Building_LevelModularShell_Top", new Vector3(-m, 6.53f, m));
            Peca(raiz.transform, "Building_Door_Left", new Vector3(0, 0, m + 0.08f));
            Peca(raiz.transform, "Building_Door_Right", new Vector3(0, 0, m + 0.08f));
            var caminho = $"{Kit}/FachadaNewBank.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(raiz, caminho);
            Object.DestroyImmediate(raiz);
            AssetDatabase.SaveAssets();
            return prefab;
        }
    }
}
