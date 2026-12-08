// As luzes de um veículo da frota (Frota.cs): faróis, lanternas e luz de ré. O MontarFrota.cs (Editor) põe um brilho
// (um disco emissivo) em cada lâmpada do modelo, na superfície da lataria; aqui eles acendem e apagam:
// - farol: os faróis brancos na frente e as lanternas vermelhas atrás, fracas;
// - freio: as lanternas fortes (mesmo de dia);
// - ré: as luzes brancas de ré atrás.
// No veículo do jogador, o farol também ilumina a rua: dois spots (os do trânsito só brilham, para o build Web não
// passar do limite de luzes do URP).
//
// PREMISSAS: o farol acende com a noite do CicloDia (18 h às 6 h) e na chuva forte (mais de 30%), como a lei pede;
// os spots têm 40 m de alcance, 50° de abertura e 8 de intensidade, inclinados 6° para baixo.
using SmartChainCity.Quarteirao;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class Luzes : MonoBehaviour
    {
        public Renderer[] farois = new Renderer[0];
        public Renderer[] lanternas = new Renderer[0];
        public Renderer[] res = new Renderer[0];
        [Tooltip("As lanternas com o farol aceso (fracas) e no freio (fortes).")]
        public Material lanternaFraca, lanternaForte;

        public bool farol, freio, re;
        bool aplicadoFarol, aplicadoFreio, aplicadoRe, primeiro = true;
        Light[] spots;

        static CicloDia ciclo;
        static CeuCidade ceu;
        static bool procurou;

        /// <summary>É hora de farol aceso: de noite ou na chuva forte.</summary>
        public static bool HoraDoFarol()
        {
            if (!procurou || (!ciclo && Time.frameCount % 120 == 0))
            {
                procurou = true;
                ciclo = FindAnyObjectByType<CicloDia>();
                ceu = FindAnyObjectByType<CeuCidade>();
            }
            return (ciclo && ciclo.Noite) || (ceu && ceu.Chuva > 0.3f);
        }

        /// <summary>Liga os spots que iluminam a rua (só no veículo do jogador).</summary>
        public void IluminarRua(bool sim)
        {
            if (sim && spots == null && farois.Length > 0)
            {
                // Um spot por lado (na moto, um só), um pouco à frente do farol.
                var n = Mathf.Min(2, farois.Length);
                spots = new Light[n];
                for (var i = 0; i < n; i++)
                {
                    var f = n == 1 ? farois[0] : i == 0 ? farois[0] : farois[farois.Length - 1];
                    var go = new GameObject("Farol (luz)");
                    go.transform.SetParent(transform, false);
                    go.transform.position = f.transform.position + transform.forward * 0.1f;
                    go.transform.rotation = transform.rotation * Quaternion.Euler(6, 0, 0);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Spot;
                    l.range = 40;
                    l.spotAngle = 50;
                    l.innerSpotAngle = 25;
                    l.intensity = 8;
                    l.color = new Color(1f, 0.95f, 0.85f);
                    l.shadows = LightShadows.None;
                    spots[i] = l;
                }
                primeiro = true;
            }
            else if (!sim && spots != null)
            {
                foreach (var l in spots) if (l) Destroy(l.gameObject);
                spots = null;
            }
        }

        void LateUpdate()
        {
            if (!primeiro && farol == aplicadoFarol && freio == aplicadoFreio && re == aplicadoRe) return;
            primeiro = false;
            aplicadoFarol = farol; aplicadoFreio = freio; aplicadoRe = re;
            foreach (var r in farois) if (r) r.enabled = farol;
            foreach (var r in res) if (r) r.enabled = re;
            var lanterna = farol || freio;
            foreach (var r in lanternas)
            {
                if (!r) continue;
                r.enabled = lanterna;
                if (lanterna) r.sharedMaterial = freio || !lanternaFraca ? lanternaForte : lanternaFraca;
            }
            if (spots != null) foreach (var l in spots) if (l) l.enabled = farol;
        }
    }
}
