// Fase 3 da ADR-0018 (exportação), só no Editor: transforma um projeto `scc.projeto/v1` (o JSON que o modo obra, o
// SCC Builder ou GET .../project devolvem) num prefab do Unity, com as malhas e os materiais salvos como assets e os
// colisores; e, com o pacote oficial FBX Exporter (com.unity.formats.fbx) instalado, num FBX para ajustar no Blender.
//
// - Menu SmartChainCity > Projeto > Prefab de um projeto (JSON)… e > FBX de um projeto (JSON)….
// - Por código (script run): MontarProjeto.Prefab("caminho/projeto.json", "nome") e MontarProjeto.Fbx(...).
//
// O prefab fica em Assets/Projetos/<nome>/, com o centro da planta na origem e a frente virada para −z (o mesmo
// sistema local do MontadorProjeto). Colisores: uma caixa por andar (o avatar não atravessa a laje) e o telhado; as
// portas ficam para quando houver interior por projeto.
//
// O FBX Exporter não é dependência do projeto: a ferramenta acha o exportador por reflexão e, sem ele, avisa como
// instalar (Package Manager > Unity Registry > FBX Exporter), em vez de quebrar a compilação.
using System;
using System.IO;
using SmartChainCity.Obra;
using SmartChainCity.Servicos;
using UnityEditor;
using UnityEngine;

namespace SmartChainCity.EditorTools
{
    public static class MontarProjeto
    {
        public const string Pasta = "Assets/Projetos";

        [MenuItem("SmartChainCity/Projeto/Prefab de um projeto (JSON)…")]
        static void MenuPrefab()
        {
            var json = EditorUtility.OpenFilePanel("Projeto scc.projeto/v1", "", "json");
            if (string.IsNullOrEmpty(json)) return;
            var r = Prefab(json, Path.GetFileNameWithoutExtension(json));
            EditorUtility.DisplayDialog("Prefab do projeto", r, "OK");
        }

        [MenuItem("SmartChainCity/Projeto/FBX de um projeto (JSON)…")]
        static void MenuFbx()
        {
            var json = EditorUtility.OpenFilePanel("Projeto scc.projeto/v1", "", "json");
            if (string.IsNullOrEmpty(json)) return;
            var destino = EditorUtility.SaveFilePanel("Salvar o FBX", "", Path.GetFileNameWithoutExtension(json), "fbx");
            if (string.IsNullOrEmpty(destino)) return;
            EditorUtility.DisplayDialog("FBX do projeto", Fbx(json, destino), "OK");
        }

        /// <summary>Lê o JSON do projeto: o projeto puro ou a resposta do world (project.project, draft.project).</summary>
        public static ProjetoCasa Ler(string caminho)
        {
            var j = Json.Ler(File.ReadAllText(caminho));
            var dentro = Json.Em(j, "project.project") ?? Json.Em(j, "draft.project") ?? Json.Em(j, "project") ?? j;
            var p = ProjetoCasa.Ler(dentro);
            if (p == null) throw new InvalidDataException("O arquivo não é um projeto scc.projeto/v1.");
            p.x = p.z = 0;
            p.rotacao = 0;
            return p;
        }

        /// <summary>Monta o prefab do projeto em Assets/Projetos/&lt;nome&gt;. Devolve o resumo (ou o erro).</summary>
        public static string Prefab(string caminhoJson, string nome)
        {
            ProjetoCasa p;
            try { p = Ler(caminhoJson); }
            catch (Exception e) { return e.Message; }
            nome = Limpo(nome);
            var pasta = $"{Pasta}/{nome}";
            if (!AssetDatabase.IsValidFolder(Pasta)) AssetDatabase.CreateFolder("Assets", "Projetos");
            if (!AssetDatabase.IsValidFolder(pasta)) AssetDatabase.CreateFolder(Pasta, nome);

            var r = MontadorProjeto.Montar(p, null, nome, colisor: false);
            try
            {
                // Malhas e materiais viram assets: o prefab não guarda objeto criado em memória.
                foreach (var mf in r.go.GetComponentsInChildren<MeshFilter>())
                {
                    var malha = UnityEngine.Object.Instantiate(mf.sharedMesh);
                    malha.name = $"{nome}_{mf.gameObject.name}";
                    AssetDatabase.CreateAsset(malha, $"{pasta}/{malha.name}.asset");
                    mf.sharedMesh = malha;
                    var mr = mf.GetComponent<MeshRenderer>();
                    var mat = new Material(mr.sharedMaterial) { name = $"{nome}_{mf.gameObject.name}" };
                    AssetDatabase.CreateAsset(mat, $"{pasta}/{mat.name}.mat");
                    mr.sharedMaterial = mat;
                }
                Colisores(r.go, p);
                var caminhoPrefab = $"{pasta}/{nome}.prefab";
                PrefabUtility.SaveAsPrefabAsset(r.go, caminhoPrefab, out var ok);
                AssetDatabase.SaveAssets();
                return ok
                    ? $"{caminhoPrefab}: {r.largura:0} × {r.profundidade:0} m, {r.altura:0.#} m de altura, {r.triangulos} triângulos, {p.andares + 1} colisores"
                    : "O Unity não salvou o prefab.";
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(r.go);
            }
        }

        /// <summary>Uma caixa por andar e uma no telhado, no sistema local da casa.</summary>
        static void Colisores(GameObject go, ProjetoCasa p)
        {
            float w = MontadorProjeto.Meia(p.vaosLargura) * 2, d = MontadorProjeto.Meia(p.vaosProfundidade) * 2;
            for (var a = 0; a < p.andares; a++)
            {
                var b = go.AddComponent<BoxCollider>();
                var y = MontadorProjeto.BaseDoAndar(p, a);
                var h = MontadorProjeto.AlturaDoAndar(p, a);
                b.center = new Vector3(0, y + h / 2, 0);
                b.size = new Vector3(w, h, d);
            }
            var t = MontadorProjeto.AlturaTelhado(p.cobertura);
            var telhado = go.AddComponent<BoxCollider>();
            telhado.center = new Vector3(0, MontadorProjeto.AlturaCorpo(p) + t / 2, 0);
            telhado.size = new Vector3(w, Mathf.Max(t, 0.2f), d);
        }

        /// <summary>O FBX do projeto, pelo FBX Exporter (com.unity.formats.fbx), se estiver instalado.</summary>
        public static string Fbx(string caminhoJson, string destino)
        {
            var exportador = Type.GetType("UnityEditor.Formats.Fbx.Exporter.ModelExporter, Unity.Formats.Fbx.Editor");
            var exportar = exportador?.GetMethod("ExportObject", new[] { typeof(string), typeof(UnityEngine.Object) });
            if (exportar == null)
                return "O FBX Exporter não está instalado. Instale em Window > Package Manager > Unity Registry > FBX Exporter (com.unity.formats.fbx).";
            ProjetoCasa p;
            try { p = Ler(caminhoJson); }
            catch (Exception e) { return e.Message; }
            var r = MontadorProjeto.Montar(p, null, Path.GetFileNameWithoutExtension(destino), colisor: false);
            try
            {
                var saida = exportar.Invoke(null, new object[] { destino, r.go }) as string;
                return string.IsNullOrEmpty(saida) ? "O FBX Exporter não gravou o arquivo." : $"{saida}: {r.triangulos} triângulos";
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(r.go);
            }
        }

        static string Limpo(string nome)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '_');
            return string.IsNullOrWhiteSpace(nome) ? "projeto" : nome.Trim();
        }
    }
}
