// Prepara a frota de verdade do street view (Frota.cs) a partir dos modelos grátis da Unity Asset Store que estão no
// projeto, fora do git (Assets/_ThirdParty/Veiculos, Standard Unity Asset Store EULA: não se redistribui o modelo).
// Para cada um, gera em Assets/_ThirdParty/Veiculos/_Gerados um prefab pronto para o trânsito:
// - a frente para +z, a base no chão e o centro em (0, 0), no comprimento real do veículo;
// - só a malha (sem os scripts, luzes, animadores e colisores do pacote) e um BoxCollider na caixa do veículo;
// - os materiais do Built-in (Standard, Autodesk Interactive, os de pintura do pacote) viram URP/Lit, com as mesmas
//   texturas (até 1024 px, para o build Web não crescer demais).
// Sem a pasta (num clone novo, no CI), não gera nada e o trânsito fica com os carros procedurais.
//
// O HEAVY POLICE CAR (3DRedBox) também foi baixado, mas é um blindado futurista de 6 rodas: fica fora da frota.
//
// PREMISSAS: comprimentos reais aproximados (sedã 4,6 m, esportivo 4,5 m, cavalo mecânico 6 m,
// caminhão de lixo 8,5 m, moto 2,15 m, trator antigo 3,8 m); os pesos dão uma rua de cidade pequena do Kansas: muitos
// carros e picapes, alguns caminhões e motos, um trator de vez em quando.
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class MontarFrota
    {
        public const string Pasta = "Assets/_ThirdParty/Veiculos";
        const string Gerados = Pasta + "/_Gerados";
        const int TexturaMax = 1024;

        sealed class Item
        {
            public string nome, origem;
            public TipoVeiculo tipo;
            public float comprimento, peso, vMin, vMax, giro;
        }

        static Item I(string nome, string origem, TipoVeiculo tipo, float comprimento, float peso, float vMin, float vMax, float giro = 0) =>
            new Item { nome = nome, origem = origem, tipo = tipo, comprimento = comprimento, peso = peso, vMin = vMin, vMax = vMax, giro = giro };

        static readonly Item[] Catalogo =
        {
            I("Sedã", "RealisticMobileCars - Pro3DModels/RMCar26/Prefabs/RMCar26.prefab", TipoVeiculo.Carro, 4.6f, 2f, 7, 10),
            I("Sedã esportivo", "RealisticMobileCars - Pro3DModels/RMCar26/Prefabs/RMCar26_C.prefab", TipoVeiculo.Carro, 4.6f, 1f, 7, 10),
            I("Clássico 1950", "1950s Classic Car #6 Variant/URP/Prefabs/1950sClassicCar#6.prefab", TipoVeiculo.Carro, 4.84f, 0.8f, 6, 9),
            I("Esportivo", "Sport Car - 3D model/Prefabs/SportCar.prefab", TipoVeiculo.Carro, 4.5f, 0.6f, 9, 12),
            I("Picape", "Pickup/Prefabs/PickUp_Mate.prefab", TipoVeiculo.Carro, 5.4f, 1f, 7, 10),
            I("Picape metálica", "Pickup/Prefabs/PickUp_Metallic.prefab", TipoVeiculo.Carro, 5.4f, 1f, 7, 10),
            I("Picape de serviço", "Pickup/Prefabs/PickUp_Mate_Dirt_Red.prefab", TipoVeiculo.Carro, 5.4f, 0.6f, 6, 9),
            I("Cavalo mecânico", "Single_detailed_truck/Prefabs/Truck.prefab", TipoVeiculo.Caminhao, 6f, 0.7f, 6, 8),
            I("Caminhão de lixo", "Garbage_Truck/Prefab/Garbage_truck_no_damage.prefab", TipoVeiculo.Caminhao, 8.5f, 0.4f, 5, 7),
            I("Caminhão ZIL-130", "ZIL130_MilitaryTruck/Prefabs/ZIL130_NoCover.prefab", TipoVeiculo.Caminhao, 6.6f, 0.4f, 6, 8),
            I("Moto naked", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_1_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 2", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_2_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 3", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_3_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 4", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_4_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 5", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_5_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 6", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_6_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Chopper", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_7_.prefab", TipoVeiculo.Moto, 2.3f, 0.3f, 7, 10),
            I("Moto 8", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_8_.prefab", TipoVeiculo.Moto, 2.2f, 0.3f, 8, 11),
            I("Moto da polícia", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_9_.prefab", TipoVeiculo.Moto, 2.2f, 0.3f, 8, 11),
            I("Trator", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Cab_Green.prefab", TipoVeiculo.Agricola, 4.42f, 0.25f, 4, 6),
            I("Trator grande", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Large_Green.prefab", TipoVeiculo.Agricola, 5.9f, 0.15f, 4, 6),
            I("Trator antigo", "OldTractor/Prefab/Old Tractor.prefab", TipoVeiculo.Agricola, 3.8f, 0.15f, 3.5f, 5),
        };

        // As máquinas paradas nos sítios de lavoura (RegiaoCidade.cs), no tamanho do pacote (já real).
        static readonly Item[] Maquinas =
        {
            I("Trator com arado", "FarmMachinery/Lite/Art/Prefabs/CMP/FMS_Mach_CMP_01_Ploughing.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator e graneleiro", "FarmMachinery/Lite/Art/Prefabs/CMP/FMS_Mach_CMP_02_GrainHaul.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator grande azul", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Large_Blue.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator azul", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Cab_Blue.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Plantadeira", "FarmMachinery/Lite/Art/Prefabs/IMP/FMS_Mach_Seeder.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Grade de discos", "FarmMachinery/Lite/Art/Prefabs/IMP/FMS_Mach_DiscHarrow.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Pulverizador", "FarmMachinery/Lite/Art/Prefabs/IMP/FMS_Mach_Sprayer.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Carreta basculante", "FarmMachinery/Lite/Art/Prefabs/TRL/FMS_Mach_Trailer_Tipper_Grain.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator antigo parado", "OldTractor/Prefab/Old Tractor.prefab", TipoVeiculo.Agricola, 3.8f, 1, 0, 0),
        };

        /// <summary>Gera as máquinas agrícolas dos sítios (vazio sem os pacotes no projeto).</summary>
        public static GameObject[] GerarMaquinas()
        {
            var lista = new List<GameObject>();
            if (!AssetDatabase.IsValidFolder(Gerados)) return lista.ToArray();
            var convertidos = new Dictionary<Material, Material>();
            foreach (var it in Maquinas)
            {
                var origem = AssetDatabase.LoadAssetAtPath<GameObject>($"{Pasta}/{it.origem}");
                if (origem) lista.Add(Preparar(it, origem, convertidos));
            }
            AssetDatabase.SaveAssets();
            return lista.ToArray();
        }

        /// <summary>O prefab gerado de um modelo pelo nome (para o carro do jogador), ou null.</summary>
        public static GameObject Prefab(ModeloVeiculo[] frota, string nome)
        {
            foreach (var m in frota) if (m.nome == nome) return m.prefab;
            return null;
        }

        /// <summary>Gera os prefabs da frota e devolve os modelos para o Transito (vazio sem os pacotes no projeto).</summary>
        public static ModeloVeiculo[] Gerar()
        {
            var lista = new List<ModeloVeiculo>();
            if (!AssetDatabase.IsValidFolder(Pasta)) return lista.ToArray();
            if (!AssetDatabase.IsValidFolder(Gerados)) AssetDatabase.CreateFolder(Pasta, "_Gerados");
            if (!AssetDatabase.IsValidFolder(Gerados + "/Materiais")) AssetDatabase.CreateFolder(Gerados, "Materiais");
            var convertidos = new Dictionary<Material, Material>();
            foreach (var it in Catalogo)
            {
                var origem = AssetDatabase.LoadAssetAtPath<GameObject>($"{Pasta}/{it.origem}");
                if (!origem) { Debug.LogWarning($"[Frota] sem {it.origem}"); continue; }
                var prefab = Preparar(it, origem, convertidos);
                lista.Add(new ModeloVeiculo { nome = it.nome, prefab = prefab, tipo = it.tipo, comprimento = it.comprimento, peso = it.peso, vMin = it.vMin, vMax = it.vMax });
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Frota] {lista.Count} modelos; {convertidos.Count} materiais convertidos para o URP");
            return lista.ToArray();
        }

        static GameObject Preparar(Item it, GameObject origem, Dictionary<Material, Material> convertidos)
        {
            var raiz = new GameObject(it.nome);
            var modelo = (GameObject)PrefabUtility.InstantiatePrefab(origem);
            PrefabUtility.UnpackPrefabInstance(modelo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Limpar(modelo);
            modelo.transform.SetParent(raiz.transform, false);
            modelo.transform.localPosition = Vector3.zero;
            modelo.transform.localRotation = Quaternion.Euler(0, it.giro, 0) * modelo.transform.localRotation;

            // Tamanho real (pelo comprimento, ao longo de z) e a caixa com a base no chão e o centro em (0, 0).
            var b = Caixa(raiz);
            if (it.comprimento > 0) modelo.transform.localScale *= it.comprimento / Mathf.Max(0.01f, b.size.z);
            b = Caixa(raiz);
            modelo.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Caixa(raiz);

            foreach (var r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++) mats[i] = mats[i] ? Urp(mats[i], convertidos) : Vidro();
                r.sharedMaterials = mats;
            }
            var col = raiz.AddComponent<BoxCollider>();
            col.center = b.center;
            col.size = b.size;

            var caminho = $"{Gerados}/{Arquivo(it.nome)}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(raiz, caminho);
            Object.DestroyImmediate(raiz);
            return prefab;
        }

        /// <summary>Tira tudo que não é malha (scripts, luzes, animadores, colisores, física, som).</summary>
        static void Limpar(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (!c) continue;
                if (c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer || c is LODGroup) continue;
                Object.DestroyImmediate(c);
            }
            // Componentes faltando (scripts de outro pacote que não está no projeto).
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        }

        static Bounds Caixa(GameObject raiz)
        {
            var rs = raiz.GetComponentsInChildren<Renderer>(true);
            var b = new Bounds(raiz.transform.position, Vector3.zero);
            var primeiro = true;
            foreach (var r in rs)
            {
                if (primeiro) { b = r.bounds; primeiro = false; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static string Arquivo(string nome)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '_');
            return nome;
        }

        static bool EhUrp(Shader s) =>
            s && (s.name.StartsWith("Universal Render Pipeline/") || s.name.StartsWith("Shader Graphs/") || s.name.StartsWith("Unlit/") || s.name.StartsWith("SmartChainCity/"));

        /// <summary>O material no URP: o mesmo, se já for; senão um URP/Lit com as texturas e cores do original.</summary>
        static Material Urp(Material m, Dictionary<Material, Material> convertidos)
        {
            if (!m) return m;
            if (EhUrp(m.shader))
            {
                foreach (var p in m.GetTexturePropertyNames()) Limitar(m.GetTexture(p));
                return m;
            }
            if (convertidos.TryGetValue(m, out var pronto)) return pronto;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var n = new Material(lit) { name = m.name };
            Texture Tex(string p) => m.HasProperty(p) ? m.GetTexture(p) : null;
            float F(string p, float padrao) => m.HasProperty(p) ? m.GetFloat(p) : padrao;

            var cor = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            n.SetColor("_BaseColor", cor);
            n.SetTexture("_BaseMap", Limitar(Tex("_MainTex")));
            n.mainTextureScale = m.mainTextureScale;
            n.mainTextureOffset = m.mainTextureOffset;
            var normal = Limitar(Tex("_BumpMap"));
            if (normal)
            {
                n.SetTexture("_BumpMap", normal);
                n.SetFloat("_BumpScale", F("_BumpScale", 1));
                n.EnableKeyword("_NORMALMAP");
            }
            var metal = Limitar(Tex("_MetallicGlossMap"));
            n.SetFloat("_Metallic", F("_Metallic", 0));
            if (metal)
            {
                n.SetTexture("_MetallicGlossMap", metal);
                n.SetFloat("_Smoothness", F("_GlossMapScale", 1));
                n.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else n.SetFloat("_Smoothness", F("_Glossiness", F("_Shininess", 0.5f)));
            var ao = Limitar(Tex("_OcclusionMap"));
            if (ao)
            {
                n.SetTexture("_OcclusionMap", ao);
                n.SetFloat("_OcclusionStrength", F("_OcclusionStrength", 1));
                n.EnableKeyword("_OCCLUSIONMAP");
            }
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor"))
            {
                n.SetColor("_EmissionColor", m.GetColor("_EmissionColor"));
                var em = Limitar(Tex("_EmissionMap"));
                if (em) n.SetTexture("_EmissionMap", em);
                n.EnableKeyword("_EMISSION");
                n.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            // Recorte e transparência (o _Mode do Standard: 1 recorte, 2 fade, 3 transparente; os Legacy transparentes).
            var modo = Mathf.RoundToInt(F("_Mode", 0));
            var transparente = modo >= 2 || m.shader.name.Contains("Transparent") || m.renderQueue >= 2900;
            if (modo == 1)
            {
                n.SetFloat("_AlphaClip", 1);
                n.SetFloat("_Cutoff", F("_Cutoff", 0.5f));
                n.EnableKeyword("_ALPHATEST_ON");
                n.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (transparente)
            {
                n.SetFloat("_Surface", 1);
                n.SetFloat("_Blend", 0);
                n.SetOverrideTag("RenderType", "Transparent");
                n.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                n.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                n.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                n.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                n.SetFloat("_ZWrite", 0);
                n.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                n.SetShaderPassEnabled("ShadowCaster", false);
                n.renderQueue = (int)RenderQueue.Transparent;
            }

            // Um caminho fixo por material de origem: refazer a frota mantém os GUIDs (a cena não muda à toa).
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(m));
            var id = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out var g, out long local) ? $"{g.Substring(0, 8)}_{local}" : guid;
            var caminho = $"{Gerados}/Materiais/{Arquivo(m.name)}_{id}.mat";
            var existente = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (existente)
            {
                existente.shader = lit;
                existente.CopyPropertiesFromMaterial(n);
                existente.shaderKeywords = n.shaderKeywords;
                existente.renderQueue = n.renderQueue;
                existente.SetOverrideTag("RenderType", n.GetTag("RenderType", false));
                existente.SetShaderPassEnabled("ShadowCaster", n.GetShaderPassEnabled("ShadowCaster"));
                existente.globalIlluminationFlags = n.globalIlluminationFlags;
                Object.DestroyImmediate(n);
                EditorUtility.SetDirty(existente);
                n = existente;
            }
            else AssetDatabase.CreateAsset(n, caminho);
            convertidos[m] = n;
            return n;
        }

        /// <summary>O vidro escuro para as janelas sem material no pacote (que ficariam magenta no URP).</summary>
        static Material Vidro()
        {
            var caminho = $"{Gerados}/Materiais/_Vidro.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (m) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Vidro" };
            m.SetColor("_BaseColor", new Color(0.06f, 0.08f, 0.1f, 0.75f));
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_Surface", 1);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        /// <summary>Limita a textura a 1024 px (no importador do pacote, fora do git): o build Web não cresce demais.</summary>
        static Texture Limitar(Texture t)
        {
            if (!t) return t;
            var caminho = AssetDatabase.GetAssetPath(t);
            if (AssetImporter.GetAtPath(caminho) is TextureImporter imp && imp.maxTextureSize > TexturaMax)
            {
                imp.maxTextureSize = TexturaMax;
                imp.SaveAndReimport();
            }
            return t;
        }
    }
}
