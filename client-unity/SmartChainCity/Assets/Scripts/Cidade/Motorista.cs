// Uma pessoa sentada no posto de um veículo (Cabine.cs): no trânsito, os motoristas; no carro do jogador, o próprio
// avatar. Toca o Sitting_Idle_Loop do avatar CC0 (StreamingAssets/Avatar, o mesmo do Jogador) e, depois da animação
// de cada quadro, põe o quadril no assento e leva as mãos ao volante (ou ao guidão) e os pés aos pedais (ou às
// pedaleiras), com IK de dois ossos. `peso` mistura de 0 (o boneco livre, onde a animação o põe) a 1 (sentado),
// para entrar e sair do veículo.
//
// Bonecos: carrega o glb uma vez e dá cópias (os motoristas do trânsito), cada uma com uma cor de roupa.
using System.Collections;
using System.IO;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class Motorista : MonoBehaviour
    {
        public Cabine cabine;
        [Range(0, 1)] public float peso = 1;
        // Onde fica o corpo com peso 0 (no chão, ao lado da porta) e para onde olha; vazio: a saída da cabine.
        public Vector3? livre;
        public Quaternion? rumoLivre;

        Transform pelvis, spine, braE, anteE, maoE, braD, anteD, maoD, coxaE, pernaE, peE, coxaD, pernaD, peD;
        bool achou;

        public static Transform Osso(Transform raiz, string nome)
        {
            foreach (var t in raiz.GetComponentsInChildren<Transform>(true)) if (t.name == nome) return t;
            return null;
        }

        void Achar()
        {
            achou = true;
            pelvis = Osso(transform, "pelvis");
            spine = Osso(transform, "spine_01");
            braE = Osso(transform, "upperarm_l"); anteE = Osso(transform, "lowerarm_l"); maoE = Osso(transform, "hand_l");
            braD = Osso(transform, "upperarm_r"); anteD = Osso(transform, "lowerarm_r"); maoD = Osso(transform, "hand_r");
            coxaE = Osso(transform, "thigh_l"); pernaE = Osso(transform, "calf_l"); peE = Osso(transform, "foot_l");
            coxaD = Osso(transform, "thigh_r"); pernaD = Osso(transform, "calf_r"); peD = Osso(transform, "foot_r");
        }

        void LateUpdate()
        {
            if (!cabine) return;
            if (!achou) Achar();
            if (!pelvis) return;
            var v = cabine.transform;
            var w = Mathf.Clamp01(peso);
            var sentado = v.rotation;
            var chao = livre ?? cabine.Mundo(cabine.saida);
            var rumo = rumoLivre ?? sentado;
            transform.rotation = Quaternion.Slerp(rumo, sentado, w);
            // O quadril no assento: desloca o corpo todo (a pélvis segue a raiz do boneco).
            var alvo = cabine.Mundo(cabine.assento);
            var quadrilLivre = chao + (pelvis.position - transform.position);
            transform.position += Vector3.Lerp(quadrilLivre, alvo, w) - pelvis.position;
            if (w <= 0.01f) return;

            if (spine && cabine.inclinar != 0)
                spine.rotation = Quaternion.AngleAxis(cabine.inclinar * w, v.right) * spine.rotation;
            var lado = v.right;
            var baixo = -v.up;
            var frente = v.forward;
            var volante = cabine.Mundo(cabine.volante);
            var pes = cabine.Mundo(cabine.pes);
            // Os cotovelos para baixo e para fora; os joelhos para a frente e para cima (na moto, também para fora).
            var abre = cabine.tipo == TipoVeiculo.Moto ? 0.25f : 0.15f;
            Ik(braE, anteE, maoE, volante - lado * cabine.larguraVolante, braE ? braE.position + baixo + (-lado) * 0.6f : Vector3.zero, w);
            Ik(braD, anteD, maoD, volante + lado * cabine.larguraVolante, braD ? braD.position + baixo + lado * 0.6f : Vector3.zero, w);
            Ik(coxaE, pernaE, peE, pes - lado * cabine.larguraPes, coxaE ? coxaE.position + frente + v.up * 0.5f - lado * abre : Vector3.zero, w);
            Ik(coxaD, pernaD, peD, pes + lado * cabine.larguraPes, coxaD ? coxaD.position + frente + v.up * 0.5f + lado * abre : Vector3.zero, w);
        }

        /// <summary>IK de dois ossos (a → b → c): leva a ponta `c` ao alvo, dobrando o meio para o lado da dica.</summary>
        public static void Ik(Transform a, Transform b, Transform c, Vector3 alvo, Vector3 dica, float peso)
        {
            if (!a || !b || !c || peso <= 0) return;
            alvo = Vector3.Lerp(c.position, alvo, peso);
            float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position);
            var ate = alvo - a.position;
            var d = Mathf.Clamp(ate.magnitude, Mathf.Abs(la - lb) + 0.001f, (la + lb) * 0.999f);
            var dir = ate.sqrMagnitude > 1e-8f ? ate.normalized : a.forward;
            var eixo = Vector3.Cross(dir, dica - a.position);
            if (eixo.sqrMagnitude < 1e-8f) eixo = Vector3.Cross(dir, Vector3.up);
            eixo.Normalize();
            var angulo = Mathf.Acos(Mathf.Clamp((la * la + d * d - lb * lb) / (2 * la * d), -1, 1)) * Mathf.Rad2Deg;
            var meio = a.position + Quaternion.AngleAxis(angulo, eixo) * dir * la;
            a.rotation = Quaternion.FromToRotation(b.position - a.position, meio - a.position) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, alvo - b.position) * b.rotation;
        }
    }

    /// <summary>As cópias do avatar CC0 para os motoristas (carrega o glb uma vez).</summary>
    public static class Bonecos
    {
        const string Glb = "Avatar/avatar-man.glb";
        static GameObject modelo;
        static bool carregando;

        public static bool Pronto => modelo;

        /// <summary>Começa a carregar (uma vez), numa corrotina de quem pede.</summary>
        public static void Carregar(MonoBehaviour dono)
        {
            if (modelo || carregando || !dono) return;
            carregando = true;
            dono.StartCoroutine(Ler());
        }

        static IEnumerator Ler()
        {
            var url = Path.Combine(Application.streamingAssetsPath, Glb);
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result)
            {
                carregando = false;
                Debug.LogWarning("[Motorista] o avatar dos motoristas não carregou");
                yield break;
            }
            var raiz = new GameObject("Boneco (modelo)");
            raiz.SetActive(false);
            Object.DontDestroyOnLoad(raiz);
            var inst = g.InstantiateMainSceneAsync(raiz.transform);
            while (!inst.IsCompleted) yield return null;
            modelo = raiz;
            carregando = false;
        }

        static readonly Color[] Roupas =
        {
            new Color(0.2f, 0.3f, 0.55f), new Color(0.55f, 0.15f, 0.15f), new Color(0.25f, 0.4f, 0.25f), new Color(0.35f, 0.35f, 0.38f),
            new Color(0.6f, 0.5f, 0.3f), new Color(0.15f, 0.15f, 0.18f), new Color(0.45f, 0.3f, 0.5f), new Color(0.75f, 0.72f, 0.68f),
        };

        /// <summary>Um motorista sentado na cabine do veículo (null se o boneco ainda não carregou).</summary>
        public static Motorista Sentar(Cabine cabine, int semente)
        {
            if (!modelo || !cabine) return null;
            var go = Object.Instantiate(modelo, cabine.transform, false);
            go.name = "Motorista";
            var m = go.AddComponent<Motorista>();
            m.cabine = cabine;
            var cor = Roupas[Mathf.Abs(semente) % Roupas.Length];
            var bloco = new MaterialPropertyBlock();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(bloco);
                bloco.SetColor("baseColorFactor", cor);
                bloco.SetColor("_BaseColor", cor);
                r.SetPropertyBlock(bloco);
            }
            go.SetActive(true);
            var anim = go.GetComponentInChildren<Animation>();
            if (anim != null && anim["Sitting_Idle_Loop"] != null)
            {
                anim["Sitting_Idle_Loop"].wrapMode = WrapMode.Loop;
                anim.Play("Sitting_Idle_Loop");
            }
            return m;
        }
    }
}
