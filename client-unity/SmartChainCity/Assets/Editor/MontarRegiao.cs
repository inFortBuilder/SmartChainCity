// Liga ao RegiaoCidade (o terreno da região em volta da cidade) os assets: o material do terreno (o mesmo do parque) e,
// se estiverem no projeto (fora do git), as texturas do Poly Haven (grama aparada, pasto, encosta, rocha, lavoura), os
// plátanos SpeedTree e os modelos do campo (Assets/_ThirdParty/PolyHaven/Regiao/Modelos, preparados pelo
// tools/scc-builder/bin/park-assets.js --conjunto regiao). Sem as texturas, o terreno fica sem pintura (o cinza do
// shader); sem os modelos, sem as pedras e as flores perto da câmera.
//
// PREMISSAS: o tamanho de cada textura (m): grama 5, pasto 10, encosta 24, rocha 40, lavoura 16 (vistas de longe, as
// grandes repetem menos).
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;

namespace SmartChainCity.EditorTools
{
    public static class MontarRegiao
    {
        public static string Configurar(RegiaoCidade regiao, ParqueCidade parque)
        {
            regiao.materialTerreno = parque.materialTerreno;
            regiao.arvoresModelo = parque.arvoresModelo;
            regiao.materialBase = parque.materialBase;
            // O texto das placas dos sítios (vai no git): o shader que respeita a profundidade.
            regiao.materialTexto = MontarParque.Salvar(new Material(Shader.Find("SmartChainCity/TextoMundo")) { name = "RegiaoTexto" }, "Assets/Art/Materiais/Pittsburg/RegiaoTexto.mat");
            if (!AssetDatabase.IsValidFolder(MontarParque.Pasta))
            {
                regiao.camadas = new TerrainLayer[0];
                regiao.modelos = new ModeloParque[0];
                return "sem Assets/_ThirdParty/PolyHaven: terreno sem pintura e sem as plantas do campo";
            }
            if (!AssetDatabase.IsValidFolder(MontarParque.Gerados)) AssetDatabase.CreateFolder(MontarParque.Pasta, "Gerados");
            var camadas = new List<TerrainLayer>();
            foreach (var (nome, tam) in new[] { ("leafy_grass", 5f), ("sparse_grass", 10f), ("aerial_grass_rock", 24f), ("aerial_rocks_02", 40f), ("dry_mud_field_001", 16f) })
            {
                var (cor, normal) = MontarParque.Texturas(nome);
                if (!cor) break;
                var c = new TerrainLayer { diffuseTexture = cor, normalMapTexture = normal, tileSize = new Vector2(tam, tam), smoothness = 0.04f };
                // A grama do Poly Haven tem muita folha seca: puxada para o verde (como no parque).
                if (nome == "leafy_grass") c.diffuseRemapMax = new Vector4(0.75f, 1.2f, 0.55f, 1f);
                var caminho = $"{MontarParque.Gerados}/Regiao_{nome}.terrainlayer";
                AssetDatabase.DeleteAsset(caminho);
                AssetDatabase.CreateAsset(c, caminho);
                camadas.Add(c);
            }
            regiao.camadas = camadas.Count == 5 ? camadas.ToArray() : new TerrainLayer[0];
            // A estrada de terra: a terra seca do Poly Haven bem clareada (terra batida), para destacar da lavoura escura.
            var (terra, terraN) = MontarParque.Texturas("dry_mud_field_001");
            if (terra)
            {
                var e = new Material(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultMaterial) { name = "Estrada de terra" };
                e.SetTexture("_BaseMap", terra);
                e.mainTexture = terra;
                e.SetColor("_BaseColor", new Color(1.7f, 1.45f, 1.1f));
                if (terraN)
                {
                    e.SetTexture("_BumpMap", terraN);
                    e.EnableKeyword("_NORMALMAP");
                }
                e.SetFloat("_Smoothness", 0.05f);
                regiao.materialEstrada = MontarParque.Salvar(e, $"{MontarParque.Gerados}/Regiao_Estrada.mat");
            }
            var modelos = new List<ModeloParque>();
            var pasta = $"{MontarParque.Pasta}/Regiao/Modelos";
            if (AssetDatabase.IsValidFolder(pasta))
                foreach (var arquivo in Directory.GetFiles(pasta, "*.glb"))
                {
                    var m = MontarParque.Preparar(arquivo.Replace('\\', '/'));
                    if (m != null) modelos.Add(m);
                }
            regiao.modelos = modelos.ToArray();
            AssetDatabase.SaveAssets();
            return $"{regiao.camadas.Length} texturas, {modelos.Count} modelos do campo";
        }
    }
}
