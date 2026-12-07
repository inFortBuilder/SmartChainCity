// Liga ao PredioAdministrativo (o Centro Administrativo por dentro) os assets de fora do git, se estiverem no projeto:
// os móveis do Poly Haven (CC0, em Assets/_ThirdParty/PolyHaven/Predio/Modelos, preparados pelo
// tools/scc-builder/bin/park-assets.js --conjunto predio) e as texturas do piso do saguão (mármore), do piso dos
// escritórios (laminado), das paredes e do forro. Sem eles, o prédio fica com cores lisas e sem os móveis.
//
// PREMISSAS: tamanho de cada textura (m): mármore 2, laminado 1,5, parede 3, forro 1,2 (o UV das peças é em metros / 2,
// então a escala do material compensa).
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class MontarPredio
    {
        public static string Configurar(PredioAdministrativo predio)
        {
            // O texto das placas (vai no git): o shader que respeita a profundidade.
            var texto = new Material(Shader.Find("SmartChainCity/TextoMundo")) { name = "PredioTexto" };
            predio.materialTexto = MontarParque.Salvar(texto, "Assets/Art/Materiais/Pittsburg/PredioTexto.mat");
            var pasta = $"{MontarParque.Pasta}/Predio/Modelos";
            if (!AssetDatabase.IsValidFolder(pasta))
            {
                predio.modelos = new ModeloParque[0];
                predio.pisoSaguao = predio.pisoEscritorio = predio.parede = predio.forro = null;
                return "sem Assets/_ThirdParty/PolyHaven/Predio: cores lisas e sem móveis";
            }
            if (!AssetDatabase.IsValidFolder(MontarParque.Gerados)) AssetDatabase.CreateFolder(MontarParque.Pasta, "Gerados");
            predio.pisoSaguao = Superficie("marble_tiles", 1f, 0.6f);
            predio.pisoEscritorio = Superficie("laminate_floor_02", 1.3f, 0.35f);
            predio.parede = Superficie("painted_plaster_wall", 0.7f, 0.1f, new Color(1.05f, 1.04f, 1.02f));
            predio.forro = Superficie("ceiling_interior", 1.6f, 0.05f);
            var modelos = new List<ModeloParque>();
            foreach (var arquivo in Directory.GetFiles(pasta, "*.glb"))
            {
                var m = MontarParque.Preparar(arquivo.Replace('\\', '/'));
                if (m != null) modelos.Add(m);
            }
            predio.modelos = modelos.ToArray();
            AssetDatabase.SaveAssets();
            return $"{modelos.Count} móveis, texturas: {string.Join(", ", new[] { predio.pisoSaguao, predio.pisoEscritorio, predio.parede, predio.forro }.Where(m => m).Select(m => m.name))}";
        }

        /// <summary>Um material URP/Lit com a textura do Poly Haven (cor e normal, comprimidas), repetida `repetir` vezes por UV.</summary>
        static Material Superficie(string nome, float repetir, float liso, Color? tom = null)
        {
            var (cor, normal) = MontarParque.Texturas(nome);
            if (!cor) return null;
            var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial) { name = nome };
            m.SetTexture("_BaseMap", cor);
            m.mainTexture = cor;
            m.SetTextureScale("_BaseMap", Vector2.one * repetir);
            m.SetColor("_BaseColor", tom ?? Color.white);
            if (normal)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", Vector2.one * repetir);
                m.EnableKeyword("_NORMALMAP");
            }
            m.SetFloat("_Smoothness", liso);
            // As paredes e o forro são vistos dos dois lados (de dentro e pelo vão das portas).
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.doubleSidedGI = true;
            return MontarParque.Salvar(m, $"{MontarParque.Gerados}/Predio_{nome}.mat");
        }
    }
}
