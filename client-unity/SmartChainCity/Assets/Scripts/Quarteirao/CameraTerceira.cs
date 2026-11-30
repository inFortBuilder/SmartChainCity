// Câmera em terceira pessoa do quarteirão de teste: atrás e acima do avatar; arrastar com o botão direito gira,
// a roda aproxima e afasta. A câmera não atravessa parede: para antes do primeiro obstáculo entre a cabeça e ela.
//
// PREMISSAS: 4,5 m de distância (2 a 14), cabeça a 1,6 m, inclinação entre -20° e 70° (os números do street view).
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Quarteirao
{
    public class CameraTerceira : MonoBehaviour
    {
        public Transform alvo;
        public float distancia = 4.5f;
        public float minimo = 2f, maximo = 14f;
        public float altura = 1.6f;
        public float yaw, pitch = 12f;
        public float sensibilidade = 0.2f;

        void LateUpdate()
        {
            if (!alvo) return;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    var d = mouse.delta.ReadValue();
                    yaw += d.x * sensibilidade;
                    pitch = Mathf.Clamp(pitch - d.y * sensibilidade, -20f, 70f);
                }
                var roda = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(roda) > 0.01f) distancia = Mathf.Clamp(distancia * (roda > 0 ? 0.89f : 1.12f), minimo, maximo);
            }
            var cabeca = alvo.position + Vector3.up * altura;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var quer = cabeca - rot * Vector3.forward * distancia;
            // Não atravessa: para 0,3 m antes do que estiver no caminho (o avatar não conta).
            var dir = quer - cabeca;
            if (Physics.SphereCast(cabeca, 0.2f, dir.normalized, out var hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore) && hit.transform.root != alvo.root)
                quer = cabeca + dir.normalized * Mathf.Max(0.6f, hit.distance - 0.3f);
            transform.SetPositionAndRotation(quer, Quaternion.LookRotation(cabeca - quer));
        }
    }
}
