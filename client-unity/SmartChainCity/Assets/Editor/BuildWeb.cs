// Build Web (WebGL) da cena de Pittsburg, para abrir no navegador (menu SmartChainCity > Build Web de Pittsburg, ou
// pela linha de comando: unity command script eval 'return SmartChainCity.EditorTools.BuildWeb.Gerar();' --detach).
//
// - Sai em .local/unity-web/pittsburg (fora do git), com os dados da cidade copiados de .local/cidades/pittsburg para
//   StreamingAssets/Pittsburg dentro do build (o cidade.glb, os lotes, as rotatórias e o Centro Administrativo).
// - Sem compressão (abre em qualquer servidor estático, sem cabeçalho especial) e sem threads (o WebGL não tem).
// - Os shaders do glTFast (URP) entram em "Always Included Shaders": o cidade.glb e o prédio chegam em tempo de
//   execução, e sem isso o build não teria os shaders deles.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class BuildWeb
    {
        const string Saida = "../../.local/unity-web/pittsburg";
        const string Dados = "../../.local/cidades/pittsburg";

        static readonly string[] Arquivos =
        {
            "cidade.glb", "ruas-grafo.bin", "ruas-grafo.json", "lotes.bin", "lotes.json", "predios.json", "civico.json", "rotatorias.json", "parque.json", "parque.bin", "regiao.json", "regiao-cidade.png", "rural.json",
            "civico/edificio-lod0.glb", "civico/edificio-lod1.glb", "civico/edificio-lod2.glb",
        };

        static readonly string[] ShadersGltf = { "glTF-pbrMetallicRoughness", "glTF-unlit", "glTF-pbrSpecularGlossiness" };

        [MenuItem("SmartChainCity/Build Web de Pittsburg")]
        public static string Gerar()
        {
            IncluirShaders();
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.dataCaching = false;
            PlayerSettings.WebGL.maximumMemorySize = 4096;
            // O JsonUtility lê os campos das classes [Serializable] por reflexão: nada de cortar código gerenciado demais.
            PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);
            // Menos código C++ genérico para compilar: o clang do Emscripten caiu (0xC0000005 e 0xC0000096) em arquivos
            // diferentes a cada build, sempre nos Generics.
            PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);

            var saida = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Saida));
            var opcoes = new BuildPlayerOptions
            {
                scenes = new[] { MontarPittsburg.Caminho },
                locationPathName = saida,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };
            var t0 = System.DateTime.Now;
            var rel = BuildPipeline.BuildPlayer(opcoes);
            if (rel.summary.result != BuildResult.Succeeded)
                return $"build falhou: {rel.summary.result}, {rel.summary.totalErrors} erros";

            // O jogo ocupa a janela inteira (o modelo padrão do Unity dá um quadro fixo de 960 × 600 com rodapé).
            var index = Path.Combine(saida, "index.html");
            if (File.Exists(index))
            {
                var html = File.ReadAllText(index);
                const string css = "<style>html,body{margin:0;height:100%;overflow:hidden;background:#cfe0ef}" +
                    "#unity-container{position:fixed!important;inset:0;width:100%!important;height:100%!important;transform:none!important;left:0!important;top:0!important}" +
                    "#unity-canvas{width:100%!important;height:100%!important}#unity-footer{display:none}</style>";
                if (!html.Contains("#unity-footer{display:none}")) File.WriteAllText(index, html.Replace("</head>", css + "</head>"));
            }

            // Os dados da cidade vão para StreamingAssets/Pittsburg dentro do build.
            var origem = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Dados));
            var destino = Path.Combine(saida, "StreamingAssets", "Pittsburg");
            long bytes = 0;
            foreach (var a in Arquivos)
            {
                var de = Path.Combine(origem, a);
                if (!File.Exists(de)) continue;
                var para = Path.Combine(destino, a);
                Directory.CreateDirectory(Path.GetDirectoryName(para));
                File.Copy(de, para, true);
                bytes += new FileInfo(para).Length;
            }
            // A planta das ilhas das rotatórias (comprada, fora do git): vai junto se existir.
            var planta = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "../../.local/modelos/monstera/monstera.glb"));
            if (File.Exists(planta))
            {
                var para = Path.Combine(saida, "StreamingAssets", "Modelos", "monstera.glb");
                Directory.CreateDirectory(Path.GetDirectoryName(para));
                File.Copy(planta, para, true);
                bytes += new FileInfo(para).Length;
            }
            var mb = rel.summary.totalSize / 1e6;
            return $"build em {saida} · {mb:0.0} MB do jogo + {bytes / 1e6:0.0} MB de dados · {(System.DateTime.Now - t0).TotalMinutes:0.0} min";
        }

        static void IncluirShaders()
        {
            var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            var lista = so.FindProperty("m_AlwaysIncludedShaders");
            foreach (var nome in ShadersGltf)
            {
                var sh = Shader.Find("Shader Graphs/" + nome);
                if (!sh) continue;
                var ja = Enumerable.Range(0, lista.arraySize).Any(i => lista.GetArrayElementAtIndex(i).objectReferenceValue == sh);
                if (ja) continue;
                lista.InsertArrayElementAtIndex(lista.arraySize);
                lista.GetArrayElementAtIndex(lista.arraySize - 1).objectReferenceValue = sh;
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }
    }
}
