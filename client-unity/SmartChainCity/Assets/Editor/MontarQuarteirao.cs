// Monta a cena do quarteirão de teste (menu SmartChainCity > Montar cena do Quarteirão, ou pela linha de comando:
// unity command script eval 'SmartChainCity.EditorTools.MontarQuarteirao.Montar();'). Refaz a cena do zero toda vez.
using System.Linq;
using SmartChainCity.Quarteirao;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SmartChainCity.EditorTools
{
    public static class MontarQuarteirao
    {
        public const string Caminho = "Assets/Scenes/Quarteirao.unity";

        [MenuItem("SmartChainCity/Montar cena do Quarteirão")]
        public static string Montar()
        {
            var cena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Sol (o ciclo do dia gira ele) com sombra suave.
            var solGo = new GameObject("Sol");
            var sol = solGo.AddComponent<Light>();
            sol.type = LightType.Directional;
            sol.shadows = LightShadows.Soft;
            sol.intensity = 1.2f;
            solGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.sun = sol;

            // O pós-processamento da cena base (tone mapping ACES, bloom, vinheta).
            var perfil = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset")
                ?? AssetDatabase.FindAssets("t:VolumeProfile").Select(g => AssetDatabase.LoadAssetAtPath<VolumeProfile>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = perfil;

            var quarteiraoGo = new GameObject("Quarteirao");
            var quarteirao = quarteiraoGo.AddComponent<Quarteirao.Quarteirao>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 1500f;
            camGo.AddComponent<AudioListener>();
            var dados = camGo.AddComponent<UniversalAdditionalCameraData>();
            dados.renderPostProcessing = true;
            var orbita = camGo.AddComponent<CameraTerceira>();

            // O avatar começa no cruzamento (o centro do recorte), 2 m acima, e cai no chão.
            var jogadorGo = new GameObject("Jogador");
            jogadorGo.transform.position = new Vector3(6, 2, 6);
            var jogador = jogadorGo.AddComponent<Jogador>();
            jogador.cameraRef = camGo.transform;
            orbita.alvo = jogadorGo.transform;
            orbita.yaw = 225;

            var carroGo = new GameObject("Carro");
            carroGo.AddComponent<CarroLoop>().quarteirao = quarteirao;

            var cicloGo = new GameObject("CicloDia");
            var ciclo = cicloGo.AddComponent<CicloDia>();
            ciclo.sol = sol;

            var hudGo = new GameObject("HUD");
            var hud = hudGo.AddComponent<Hud>();
            hud.quarteirao = quarteirao;
            hud.jogador = jogador;
            hud.ciclo = ciclo;

            EditorSceneManager.SaveScene(cena, Caminho);
            // A cena do quarteirão é a primeira do build.
            var lista = EditorBuildSettings.scenes.Where(s => s.path != Caminho).ToList();
            lista.Insert(0, new EditorBuildSettingsScene(Caminho, true));
            EditorBuildSettings.scenes = lista.ToArray();
            return $"{Caminho} salva · perfil {(perfil ? perfil.name : "nenhum")} · {lista.Count} cena(s) no build";
        }
    }
}
