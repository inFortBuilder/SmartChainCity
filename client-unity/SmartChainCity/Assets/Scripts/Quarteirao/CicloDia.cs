// Dia e noite do quarteirão de teste: o sol gira com a hora do dia, a luz e o ambiente acompanham, e à noite fica a
// luz fraca e azulada da lua. N acelera o tempo (60 vezes) e solta de volta.
//
// PREMISSAS: 1 hora de jogo a cada 10 s (um dia em 4 min); sol nasce às 6 h e se põe às 18 h; luz do sol até 1,4 e
// a da lua 0,12.
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Quarteirao
{
    public class CicloDia : MonoBehaviour
    {
        public Light sol;
        [Range(0, 24)] public float hora = 9f;
        public float segundosPorHora = 10f;
        public float rumoDoSol = -30f;

        public bool Noite => hora < 6f || hora >= 18f;

        void Update()
        {
            var rapido = Keyboard.current != null && Keyboard.current.nKey.isPressed;
            hora = (hora + Time.deltaTime / segundosPorHora * (rapido ? 60f : 1f)) % 24f;
            if (!sol) return;
            // 6 h no horizonte leste, 12 h no alto, 18 h no oeste; à noite a "lua" faz o mesmo arco.
            var dia = !Noite;
            var t = dia ? (hora - 6f) / 12f : ((hora + 6f) % 24f) / 12f;
            var elevacao = Mathf.Sin(t * Mathf.PI) * 70f + 2f;
            sol.transform.rotation = Quaternion.Euler(elevacao, rumoDoSol + t * 180f, 0);
            var altura = Mathf.Sin(t * Mathf.PI);
            if (dia)
            {
                sol.intensity = Mathf.Lerp(0.25f, 1.4f, Mathf.SmoothStep(0, 1, altura * 1.6f));
                sol.color = Color.Lerp(new Color(1f, 0.62f, 0.38f), new Color(1f, 0.96f, 0.9f), Mathf.SmoothStep(0, 1, altura * 2f));
                RenderSettings.ambientIntensity = Mathf.Lerp(0.5f, 1f, altura);
            }
            else
            {
                sol.intensity = 0.12f;
                sol.color = new Color(0.55f, 0.65f, 0.95f);
                RenderSettings.ambientIntensity = 0.25f;
            }
        }
    }
}
