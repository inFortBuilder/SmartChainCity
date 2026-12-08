// O posto do motorista de um veículo da frota (Frota.cs): onde fica o quadril, o volante (ou o guidão) e os pés, a
// porta do motorista com a dobradiça e o ponto da calçada de onde se entra. O MontarFrota.cs (Editor) preenche tudo,
// no espaço do veículo (frente +z, base y = 0, a esquerda é −x, o lado do motorista nos EUA). A porta abre e fecha
// girando na dobradiça (~0,6 s); a do esportivo é tesoura e sobe.
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class Cabine : MonoBehaviour
    {
        public TipoVeiculo tipo;
        [Tooltip("Onde fica o quadril (a articulação da pélvis) do motorista sentado.")]
        public Vector3 assento;
        [Tooltip("O centro do volante ou do guidão; as mãos ficam a ± largura para os lados.")]
        public Vector3 volante;
        public float larguraVolante = 0.18f;
        [Tooltip("O meio dos pés (pedais ou pedaleiras); os pés ficam a ± largura para os lados.")]
        public Vector3 pes;
        public float larguraPes = 0.16f;
        [Tooltip("Quanto o tronco se inclina para a frente (graus): pouco no carro, mais na moto.")]
        public float inclinar;
        [Tooltip("As partes da porta do motorista (vazio: sem porta, como na moto).")]
        public Transform[] porta = new Transform[0];
        public Vector3 dobradica;
        public Vector3 eixoPorta = Vector3.up;
        public float anguloPorta = 65;
        [Tooltip("No chão, do lado de fora da porta: de onde o motorista entra e para onde sai.")]
        public Vector3 saida;

        const float Tempo = 0.6f;
        float aberto, alvo;
        Vector3[] p0;
        Quaternion[] r0;

        public bool TemPorta => porta != null && porta.Length > 0;
        public float Abertura => aberto;
        public bool Parada => Mathf.Approximately(aberto, alvo);

        public void Abrir(bool sim) => alvo = sim ? 1 : 0;

        public Vector3 Mundo(Vector3 local) => transform.TransformPoint(local);

        void Awake()
        {
            if (!TemPorta) return;
            p0 = new Vector3[porta.Length];
            r0 = new Quaternion[porta.Length];
            for (var i = 0; i < porta.Length; i++)
                if (porta[i]) { p0[i] = porta[i].localPosition; r0[i] = porta[i].localRotation; }
        }

        void Update()
        {
            if (!TemPorta || p0 == null || Mathf.Approximately(aberto, alvo)) return;
            aberto = Mathf.MoveTowards(aberto, alvo, Time.deltaTime / Tempo);
            var giro = anguloPorta * Mathf.SmoothStep(0, 1, aberto);
            var pivo = transform.TransformPoint(dobradica);
            var eixo = transform.TransformDirection(eixoPorta);
            for (var i = 0; i < porta.Length; i++)
            {
                if (!porta[i]) continue;
                porta[i].localPosition = p0[i];
                porta[i].localRotation = r0[i];
                porta[i].RotateAround(pivo, eixo, giro);
            }
        }
    }
}
