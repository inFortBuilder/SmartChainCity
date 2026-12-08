// As portas de passageiros de um ônibus da frota (MontarFrota.cs): do lado direito (+x), a da frente para embarcar e a
// do meio para descer. Cada folha da porta é um pivô no centro dela; abrindo, a folha sai um pouco para fora e gira em
// torno do próprio eixo vertical (a porta sanfonada de ônibus urbano). O modelo sem as folhas separadas (o VDL) não anima,
// mas tem as entradas.
//
// PREMISSAS: a porta leva 0,8 s; a folha gira 80° e sai 6 cm.
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class PortasOnibus : MonoBehaviour
    {
        [Tooltip("Os pivôs das folhas das portas (no centro de cada folha).")]
        public Transform[] folhas = new Transform[0];
        [Tooltip("Onde se entra e se sai, na calçada (espaço do ônibus): a porta da frente e a do meio.")]
        public Vector3[] entradas = new Vector3[0];

        const float Duracao = 0.8f, Giro = 80, Saida = 0.06f;

        Vector3[] pos;
        Quaternion[] rot;
        float abertura, quer;

        /// <summary>Abre (ou fecha) as portas.</summary>
        public void Abrir(bool sim) => quer = sim ? 1 : 0;

        public bool Aberta => abertura > 0.99f;
        public bool Fechada => abertura < 0.01f;

        /// <summary>A entrada `i` no mundo (0: a da frente).</summary>
        public Vector3 Entrada(int i) => entradas.Length == 0 ? transform.position : transform.TransformPoint(entradas[Mathf.Clamp(i, 0, entradas.Length - 1)]);

        void Awake()
        {
            pos = new Vector3[folhas.Length];
            rot = new Quaternion[folhas.Length];
            for (var i = 0; i < folhas.Length; i++)
            {
                if (!folhas[i]) continue;
                pos[i] = folhas[i].localPosition;
                rot[i] = folhas[i].localRotation;
            }
        }

        void Update()
        {
            if (Mathf.Approximately(abertura, quer)) return;
            abertura = Mathf.MoveTowards(abertura, quer, Time.deltaTime / Duracao);
            var t = Mathf.SmoothStep(0, 1, abertura);
            for (var i = 0; i < folhas.Length; i++)
            {
                if (!folhas[i]) continue;
                // As folhas vizinhas giram para lados opostos (a sanfona).
                var lado = i % 2 == 0 ? 1 : -1;
                folhas[i].localPosition = pos[i] + Vector3.right * (Saida * t);
                folhas[i].localRotation = rot[i] * Quaternion.Euler(0, lado * Giro * t, 0);
            }
        }
    }
}
