// O texto no canto do quarteirão de teste (uGUI, nunca OnGUI): a hora, o que está carregado e os comandos.
using UnityEngine;
using UnityEngine.UI;

namespace SmartChainCity.Quarteirao
{
    public class Hud : MonoBehaviour
    {
        public Quarteirao quarteirao;
        public Jogador jogador;
        public CicloDia ciclo;
        Text texto;

        void Start()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            gameObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            var go = new GameObject("Texto");
            go.transform.SetParent(transform, false);
            texto = go.AddComponent<Text>();
            texto.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texto.fontSize = 18;
            texto.color = Color.white;
            go.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            var rt = texto.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(16, -12);
            rt.sizeDelta = new Vector2(760, 120);
        }

        void Update()
        {
            if (!texto) return;
            var h = ciclo ? ciclo.hora : 0;
            var estado = quarteirao == null ? "" : quarteirao.Erro ?? (quarteirao.Pronto ? $"{quarteirao.Dados.lotes.Length} lotes" + (quarteirao.Casa ? " · Casa T1" : "") : "carregando…");
            texto.text = $"Smart Chain City · quarteirão de teste · {Mathf.FloorToInt(h):00}:{Mathf.FloorToInt(h % 1 * 60):00} · {estado}\n"
                + "WASD/setas andar · Shift correr · Espaço pular · botão direito girar · roda aproximar · N acelerar o tempo";
        }
    }
}
