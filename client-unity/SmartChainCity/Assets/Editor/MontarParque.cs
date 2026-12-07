// Liga ao ParqueCidade os assets do parque: o material do terreno (URP Terrain/Lit) e o das gotas do chafariz (que vão
// no git), e, se estiverem no projeto (fora do git), os plátanos SpeedTree, as texturas do chão e os modelos do Poly
// Haven (CC0, em Assets/_ThirdParty/PolyHaven, preparados pelo tools/scc-builder/bin/park-assets.js).
//
// Cada modelo .glb (importado pelo glTFast) vira uma malha só, com uma submalha por material, e materiais URP/Lit com a
// instância ligada (o parque desenha as plantas por instância; sem a instância no asset, o build Web tira as variantes
// do shader e elas somem). Os gerados ficam em Assets/_ThirdParty/PolyHaven/Gerados, também fora do git.
//
// PREMISSAS: as folhas (alfa no modo MASK) com recorte em 0,25 e as duas faces; a grama puxada para o verde; o piso
// clareado (×1,75); o tamanho de cada textura do chão (m):
// grama 5, chão de mata 4, terra com folhas 3, seixos 2.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class MontarParque
    {
        internal const string Pasta = "Assets/_ThirdParty/PolyHaven";
        internal const string Gerados = Pasta + "/Gerados";
        const string PastaMateriais = "Assets/Art/Materiais/Pittsburg";

        public static string Configurar(ParqueCidade parque)
        {
            var log = new List<string>();
            // O terreno: o material leva o shader do terreno (e os de basemap) para o build.
            var terreno = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")) { enableInstancing = true };
            parque.materialTerreno = Salvar(terreno, $"{PastaMateriais}/ParqueTerreno.mat");
            // As gotas do chafariz: partículas transparentes (a textura da gota é feita no código).
            var gota = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            gota.SetFloat("_Surface", 1);
            gota.SetFloat("_Blend", 0);
            gota.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            gota.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            gota.SetFloat("_ZWrite", 0);
            gota.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            gota.SetColor("_BaseColor", new Color(0.9f, 0.96f, 1f, 0.75f));
            gota.renderQueue = (int)RenderQueue.Transparent;
            parque.materialParticula = Salvar(gota, $"{PastaMateriais}/ParqueGota.mat");

            // Os plátanos (SpeedTree, comprados): o verde e o alaranjado.
            parque.arvoresModelo = new[] { "Plane_Tree_Green_New", "Plane_Tree_Orange_New" }
                .Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2/{n}.st"))
                .Where(a => a).ToArray();
            log.Add($"{parque.arvoresModelo.Length} plátanos");
            // As texturas do SpeedTree vêm em PNG cheio (5,6 MB cada no build Web): comprimidas.
            const string pastaPlatano = "Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2";
            if (AssetDatabase.IsValidFolder(pastaPlatano))
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { pastaPlatano }))
                {
                    var c = AssetDatabase.GUIDToAssetPath(guid);
                    Comprimir(c, AssetImporter.GetAtPath(c) is TextureImporter ti && ti.textureType == TextureImporterType.NormalMap, 1024);
                }

            if (!AssetDatabase.IsValidFolder(Pasta))
            {
                parque.camadas = new TerrainLayer[0];
                parque.modelos = new ModeloParque[0];
                parque.materialPiso = null;
                log.Add("sem Assets/_ThirdParty/PolyHaven: grama, plantas e piso gerados no código");
                return string.Join(" · ", log);
            }
            if (!AssetDatabase.IsValidFolder(Gerados)) AssetDatabase.CreateFolder(Pasta, "Gerados");

            // As texturas do chão (terreno) e do piso.
            var camadas = new List<TerrainLayer>();
            foreach (var (nome, lado) in new[] { ("leafy_grass", 5f), ("forest_ground_04", 4f), ("brown_mud_leaves_01", 3f), ("clean_pebbles", 2f) })
            {
                var (cor, normal) = Texturas(nome);
                if (!cor) break;
                var camada = new TerrainLayer { diffuseTexture = cor, normalMapTexture = normal, tileSize = new Vector2(lado, lado), smoothness = 0.05f, normalScale = 1f };
                // A grama do Poly Haven tem muita folha seca: puxada para o verde vivo das fotos.
                if (nome == "leafy_grass") camada.diffuseRemapMax = new Vector4(0.75f, 1.2f, 0.55f, 1f);
                var caminho = $"{Gerados}/Camada_{nome}.terrainlayer";
                AssetDatabase.DeleteAsset(caminho);
                AssetDatabase.CreateAsset(camada, caminho);
                camadas.Add(camada);
            }
            parque.camadas = camadas.Count == 4 ? camadas.ToArray() : new TerrainLayer[0];
            log.Add($"{parque.camadas.Length} texturas do chão");
            var (pisoCor, pisoNormal) = Texturas("square_concrete_pavers");
            if (pisoCor)
            {
                var piso = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial) { name = "Piso do parque", enableInstancing = true };
                piso.SetTexture("_BaseMap", pisoCor);
                piso.mainTexture = pisoCor;
                // O concreto do Poly Haven é escuro e quente; as calçadas das fotos são cinza-claro, quase brancas.
                piso.SetColor("_BaseColor", new Color(1.5f, 1.62f, 1.72f));
                if (pisoNormal)
                {
                    piso.SetTexture("_BumpMap", pisoNormal);
                    piso.EnableKeyword("_NORMALMAP");
                }
                piso.SetFloat("_Smoothness", 0.25f);
                parque.materialPiso = Salvar(piso, $"{Gerados}/ParquePiso.mat");
            }

            // Os modelos (plantas, pedras, mobiliário).
            var modelos = new List<ModeloParque>();
            foreach (var arquivo in Directory.GetFiles($"{Pasta}/Modelos", "*.glb"))
            {
                var m = Preparar(arquivo.Replace('\\', '/'));
                if (m != null) modelos.Add(m);
            }
            parque.modelos = modelos.ToArray();
            log.Add($"{modelos.Count} modelos ({string.Join(", ", modelos.Select(m => $"{m.nome} {m.malha.triangles.Length / 3} tri"))})");
            AssetDatabase.SaveAssets();
            return string.Join(" · ", log);
        }

        internal static Material Salvar(Material m, string caminho)
        {
            AssetDatabase.DeleteAsset(caminho);
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        /// <summary>
        /// Importa a imagem comprimida (Crunch, qualidade 50) com o tamanho máximo dado; o normal marcado como normal map.
        /// Sem isso, o build Web leva as texturas cruas (190 MB).
        /// </summary>
        static Texture2D Comprimir(string caminho, bool normal, int maximo)
        {
            if (AssetImporter.GetAtPath(caminho) is TextureImporter imp)
            {
                var tipo = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (imp.textureType != tipo || imp.maxTextureSize != maximo || imp.textureCompression != TextureImporterCompression.Compressed || !imp.crunchedCompression || imp.compressionQuality != 50)
                {
                    imp.textureType = tipo;
                    imp.maxTextureSize = maximo;
                    imp.textureCompression = TextureImporterCompression.Compressed;
                    imp.crunchedCompression = true;
                    imp.compressionQuality = 50;
                    imp.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(caminho);
        }

        /// <summary>A textura solta de um material de modelo (<modelo>/<material>_cor ou _normal), comprimida; ou null.</summary>
        static Texture2D Solta(string modelo, string material, string sufixo)
        {
            foreach (var ext in new[] { "png", "jpg" })
            {
                var c = $"{Pasta}/Texturas/Modelos/{modelo}/{material}_{sufixo}.{ext}";
                if (File.Exists(c)) return Comprimir(c, sufixo == "normal", sufixo == "normal" ? 512 : 1024);
            }
            return null;
        }

        /// <summary>A cor e o normal (o normal marcado como normal map no import) de uma textura do Poly Haven.</summary>
        internal static (Texture2D cor, Texture2D normal) Texturas(string nome)
        {
            var pasta = $"{Pasta}/Texturas/{nome}";
            if (!AssetDatabase.IsValidFolder(pasta)) return (null, null);
            Texture2D cor = null, normal = null;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { pasta }))
            {
                var caminho = AssetDatabase.GUIDToAssetPath(guid);
                if (caminho.Contains("_diff_")) cor = Comprimir(caminho, false, 1024);
                else if (caminho.Contains("_nor_gl_")) normal = Comprimir(caminho, true, 512);
            }
            return (cor, normal);
        }

        /// <summary>O .glb importado vira uma malha com uma submalha por material, e os materiais viram URP/Lit com a instância ligada.</summary>
        internal static ModeloParque Preparar(string caminho)
        {
            var raiz = AssetDatabase.LoadAssetAtPath<GameObject>(caminho);
            if (!raiz) return null;
            var nome = Path.GetFileNameWithoutExtension(caminho);
            var porMaterial = new Dictionary<Material, List<CombineInstance>>();
            var ordem = new List<Material>();
            var paraRaiz = raiz.transform.worldToLocalMatrix;
            foreach (var f in raiz.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = f.GetComponent<MeshRenderer>();
                var malha = f.sharedMesh;
                if (!malha || !r) continue;
                for (var s = 0; s < malha.subMeshCount; s++)
                {
                    var mat = r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)];
                    if (!mat) continue;
                    if (!porMaterial.TryGetValue(mat, out var lista))
                    {
                        porMaterial[mat] = lista = new List<CombineInstance>();
                        ordem.Add(mat);
                    }
                    lista.Add(new CombineInstance { mesh = malha, subMeshIndex = s, transform = paraRaiz * f.transform.localToWorldMatrix });
                }
            }
            if (ordem.Count == 0) return null;
            var partes = new List<CombineInstance>();
            var materiais = new List<Material>();
            for (var k = 0; k < ordem.Count; k++)
            {
                var parte = new Mesh { indexFormat = IndexFormat.UInt32 };
                parte.CombineMeshes(porMaterial[ordem[k]].ToArray(), true, true);
                partes.Add(new CombineInstance { mesh = parte, transform = Matrix4x4.identity });
                materiais.Add(Converter(ordem[k], $"{nome}_{k}", nome));
            }
            var final = new Mesh { name = nome, indexFormat = IndexFormat.UInt32 };
            final.CombineMeshes(partes.ToArray(), false, true);
            final.RecalculateBounds();
            if (!final.HasVertexAttribute(VertexAttribute.Tangent)) final.RecalculateTangents();
            var destino = $"{Gerados}/{nome}.asset";
            AssetDatabase.DeleteAsset(destino);
            AssetDatabase.CreateAsset(final, destino);
            return new ModeloParque { nome = nome, malha = final, materiais = materiais.ToArray(), giro = 0 };
        }

        static Material Converter(Material origem, string nome, string modelo)
        {
            var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial) { name = nome, enableInstancing = true };
            Texture Tex(params string[] ps) { foreach (var p in ps) if (origem.HasProperty(p) && origem.GetTexture(p)) return origem.GetTexture(p); return null; }
            // As texturas soltas (comprimidas), se o park-assets.js as gravou; senão, as de dentro do .glb (cruas).
            var cor = (Texture)Solta(modelo, origem.name, "cor") ?? Tex("baseColorTexture", "_BaseMap", "_MainTex");
            var normal = (Texture)Solta(modelo, origem.name, "normal") ?? Tex("normalTexture", "_BumpMap");
            var fator = origem.HasProperty("baseColorFactor") ? origem.GetColor("baseColorFactor") : origem.HasProperty("_BaseColor") ? origem.GetColor("_BaseColor") : Color.white;
            if (cor)
            {
                m.SetTexture("_BaseMap", cor);
                m.mainTexture = cor;
            }
            m.SetColor("_BaseColor", fator);
            if (normal)
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            m.SetFloat("_Smoothness", 0.15f);
            m.SetFloat("_Metallic", 0);
            // As folhas: o recorte pelo alfa e as duas faces.
            var recorte = origem.IsKeywordEnabled("_ALPHATEST_ON") || (origem.HasProperty("alphaCutoff") && cor is Texture2D t2 && GraphicsFormatTemAlfa(t2));
            if (recorte)
            {
                m.SetFloat("_AlphaClip", 1);
                // Corte baixo: no mipmap o alfa das folhas cai, e com 0,5 as moitas viravam galhos secos ao longe.
                m.SetFloat("_Cutoff", 0.25f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.doubleSidedGI = true;
            }
            return Salvar(m, $"{Gerados}/{nome}.mat");
        }

        static bool GraphicsFormatTemAlfa(Texture2D t) => UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(t.graphicsFormat);
    }
}
