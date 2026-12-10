// As luzes de um veículo da frota (Frota.cs): faróis, lanternas e luz de ré. O MontarFrota.cs (Editor) põe um brilho
// (um disco emissivo) em cada lâmpada do modelo, na superfície da lataria; aqui eles acendem e apagam:
// - farol: os faróis brancos na frente e as lanternas vermelhas atrás, fracas;
// - freio: as lanternas fortes (mesmo de dia);
// - ré: as luzes brancas de ré atrás.
// No veículo do jogador, o farol também ilumina a rua: dois spots (os do trânsito só brilham, para o build Web não
// passar do limite de luzes do URP). Todos, com o farol aceso, pintam a mancha de luz no asfalto à frente (a mesma
// luz no chão dos postes, PocaDeLuz.shader), e o brilho das lâmpadas é o dobro do material gerado pelo MontarFrota.
//
// PREMISSAS: o farol acende com a noite do CicloDia (18 h às 6 h) e na chuva forte (mais de 30%), como a lei pede;
// os spots têm 55 m de alcance, 50° de abertura e 16 de intensidade, inclinados 6° para baixo; a mancha no chão tem
// 5,5 x 14 m, começando no para-choque.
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
        GameObject manchaChao;

        // O brilho forte de cada material de farol (uma cópia por material, dividida por todos os veículos).
        static readonly System.Collections.Generic.Dictionary<Material, Material> brilhoForte = new System.Collections.Generic.Dictionary<Material, Material>();
        static Material luzNoChao;
        static Mesh quadro;

        void Awake()
        {
            foreach (var r in farois)
            {
                if (!r || !r.sharedMaterial || !r.sharedMaterial.HasProperty("_EmissionColor")) continue;
                var m = r.sharedMaterial;
                if (!brilhoForte.TryGetValue(m, out var forte))
                {
                    forte = new Material(m) { name = m.name + " (forte)" };
                    forte.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * 2.2f);
                    brilhoForte[m] = forte;
                }
                r.sharedMaterial = forte;
            }
        }

        /// <summary>A mancha de luz do farol no asfalto, à frente do veículo (criada na primeira vez que o farol acende).</summary>
        void LuzNoChao(bool acesa)
        {
            if (acesa && !manchaChao && PostesLed.Poca && farois.Length > 0)
            {
                if (!luzNoChao)
                {
                    luzNoChao = new Material(PostesLed.Poca) { name = "FarolNoChao" };
                    luzNoChao.SetFloat("_Modo", 0f);
                    luzNoChao.SetFloat("_Forca", 0.7f);
                    luzNoChao.SetColor("_Cor", new Color(1f, 0.95f, 0.85f));
                }
                if (!quadro)
                {
                    quadro = new Mesh { name = "Quadro da luz no chao" };
                    quadro.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
                    quadro.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                    quadro.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                    quadro.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                    quadro.RecalculateBounds();
                }
                // O chão: o ponto mais baixo do veículo (as rodas); a frente: os faróis.
                var baixo = float.MaxValue;
                foreach (var r in GetComponentsInChildren<Renderer>()) if (r.enabled || System.Array.IndexOf(farois, r) >= 0) baixo = Mathf.Min(baixo, r.bounds.min.y);
                if (baixo == float.MaxValue) baixo = transform.position.y;
                var frente = 0f;
                foreach (var r in farois) if (r) frente += transform.InverseTransformPoint(r.transform.position).z / farois.Length;
                manchaChao = new GameObject("Farol no chão");
                manchaChao.transform.SetParent(transform, false);
                var chao = transform.InverseTransformPoint(new Vector3(transform.position.x, baixo, transform.position.z)).y;
                manchaChao.transform.localPosition = new Vector3(0, chao + 0.06f, frente + 6.5f);
                manchaChao.transform.localScale = new Vector3(5.5f / transform.lossyScale.x, 1, 14f / transform.lossyScale.z);
                manchaChao.AddComponent<MeshFilter>().sharedMesh = quadro;
                var mr = manchaChao.AddComponent<MeshRenderer>();
                mr.sharedMaterial = luzNoChao;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            if (manchaChao) manchaChao.SetActive(acesa);
        }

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
                    l.range = 55;
                    l.spotAngle = 50;
                    l.innerSpotAngle = 25;
                    l.intensity = 16;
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
            LuzNoChao(farol);
        }
    }
}
