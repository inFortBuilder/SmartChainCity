// O avatar do quarteirão de teste: anda com WASD ou as setas (para onde a câmera olha), corre com Shift e pula com
// Espaço. O modelo é o avatar CC0 da Universal Animation Library (StreamingAssets/Avatar), carregado pelo glTFast
// com as animações em modo legado; até ele chegar, fica uma cápsula.
//
// PREMISSAS: andar a 1,5 m/s e correr a 4,2 m/s (os mesmos números do street view web); pulo de 1,1 m;
// gravidade de 9,8 m/s²; o avatar vira para o rumo do passo em ~0,1 s.
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Quarteirao
{
    [RequireComponent(typeof(CharacterController))]
    public class Jogador : MonoBehaviour
    {
        public float andar = 1.5f;
        public float correr = 4.2f;
        public float pulo = 1.1f;
        public string avatarGlb = "Avatar/avatar-man.glb";
        public Transform cameraRef;

        /// <summary>Um ponto para ir andando (o clique no chão do street view); as teclas cancelam.</summary>
        public Vector3? destino;

        /// <summary>Quando verdadeiro, o teclado é de outra coisa (um campo de texto aberto): o avatar não anda nem pula.</summary>
        public static System.Func<bool> TecladoOcupado;

        /// <summary>As setas são de outra coisa (o celular na mão): só W A S D andam e dirigem.</summary>
        public static System.Func<bool> SetasOcupadas;
        public static bool SetasLivres => SetasOcupadas == null || !SetasOcupadas();

        CharacterController cc;
        Animation anim;
        Transform corpo;
        float vy;
        string atual;

        /// <summary>O modelo do avatar já carregou.</summary>
        public bool AvatarPronto => anim != null;
        public float Velocidade { get; private set; }
        public string Clipe => atual;
        /// <summary>O modelo do avatar (o filho "Avatar"), ou null até ele carregar.</summary>
        public Transform Corpo => corpo;

        /// <summary>
        /// Preso a outra coisa (entrando, dirigindo ou saindo de um veículo, CarroJogador.cs): não anda nem cai; quem
        /// prende move o avatar e escolhe a animação (Tocar). Ao soltar, o corpo volta para o lugar dele.
        /// </summary>
        public bool Preso
        {
            get => preso;
            set
            {
                if (preso == value) return;
                preso = value;
                if (!cc) cc = GetComponent<CharacterController>();
                if (cc) cc.enabled = !value;
                vy = 0;
                destino = null;
                if (!value && corpo)
                {
                    corpo.localPosition = Vector3.zero;
                    corpo.localRotation = Quaternion.identity;
                }
            }
        }
        bool preso;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.height = 1.75f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0, 0.875f, 0);
            cc.stepOffset = 0.35f;
        }

        IEnumerator Start()
        {
            // Cápsula provisória, até o modelo chegar.
            var capsula = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(capsula.GetComponent<Collider>());
            // O material do pipeline em uso (URP): o padrão do CreatePrimitive é do Built-in e sai magenta num build.
            var padrao = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.defaultMaterial;
            if (padrao) capsula.GetComponent<MeshRenderer>().sharedMaterial = padrao;
            capsula.transform.SetParent(transform, false);
            capsula.transform.localPosition = new Vector3(0, 0.875f, 0);
            capsula.transform.localScale = new Vector3(0.6f, 0.875f, 0.6f);

            var url = Path.Combine(Application.streamingAssetsPath, avatarGlb);
            var gltf = new GLTFast.GltfImport();
            var ajustes = new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy };
            var tarefa = gltf.Load(url.Contains("://") ? url : "file://" + url, ajustes);
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result)
            {
                Debug.LogWarning($"O avatar não carregou ({url}); fica a cápsula.");
                yield break;
            }
            var raiz = new GameObject("Avatar");
            raiz.transform.SetParent(transform, false);
            var inst = gltf.InstantiateMainSceneAsync(raiz.transform);
            while (!inst.IsCompleted) yield return null;
            Destroy(capsula);
            corpo = raiz.transform;
            anim = GestosMocap.Vestir(raiz.GetComponentInChildren<Animation>());
            if (anim != null)
                foreach (AnimationState s in anim) s.wrapMode = WrapMode.Loop;
            Tocar("Idle_Loop");
        }

        /// <summary>Toca um clipe do avatar (o glTFast dá aos clipes o nome da animação do glTF); `vez` toca uma vez só e para no fim.</summary>
        public void Tocar(string nome, bool vez = false, float misturar = 0.2f)
        {
            if (anim == null || atual == nome) return;
            var s = anim[nome];
            if (s == null) return;
            s.wrapMode = vez ? WrapMode.ClampForever : WrapMode.Loop;
            if (vez) s.time = 0;
            anim.CrossFade(nome, misturar);
            atual = nome;
        }

        void Update()
        {
            if (preso) return;
            var kb = TecladoOcupado != null && TecladoOcupado() ? null : Keyboard.current;
            var entrada = Vector2.zero;
            if (kb != null)
            {
                var setas = SetasLivres;
                if (kb.wKey.isPressed || (setas && kb.upArrowKey.isPressed)) entrada.y += 1;
                if (kb.sKey.isPressed || (setas && kb.downArrowKey.isPressed)) entrada.y -= 1;
                if (kb.dKey.isPressed || (setas && kb.rightArrowKey.isPressed)) entrada.x += 1;
                if (kb.aKey.isPressed || (setas && kb.leftArrowKey.isPressed)) entrada.x -= 1;
            }
            var correndo = kb != null && kb.leftShiftKey.isPressed;
            if (entrada.sqrMagnitude > 0) destino = null;
            // Para frente é para onde a câmera olha, no plano do chão.
            var frente = cameraRef ? Vector3.ProjectOnPlane(cameraRef.forward, Vector3.up).normalized : Vector3.forward;
            var direita = new Vector3(frente.z, 0, -frente.x);
            var dir = (frente * entrada.y + direita * entrada.x);
            if (destino.HasValue)
            {
                // Andando até o ponto clicado: para a 30 cm dele.
                var falta = Vector3.ProjectOnPlane(destino.Value - transform.position, Vector3.up);
                if (falta.magnitude < 0.3f) destino = null;
                else dir = falta.normalized;
            }
            if (dir.sqrMagnitude > 1) dir.Normalize();
            var vel = correndo ? correr : andar;
            if (cc.isGrounded)
            {
                vy = -1f;
                if (kb != null && kb.spaceKey.wasPressedThisFrame) vy = Mathf.Sqrt(2 * 9.8f * pulo);
            }
            vy -= 9.8f * Time.deltaTime;
            cc.Move((dir * vel + Vector3.up * vy) * Time.deltaTime);
            Velocidade = dir.magnitude * vel;
            if (dir.sqrMagnitude > 0.01f)
            {
                var alvo = Quaternion.LookRotation(dir);
                transform.rotation = Quaternion.Slerp(transform.rotation, alvo, Mathf.Min(1, Time.deltaTime * 10));
            }
            if (!cc.isGrounded && vy > 0) Tocar("Jump_Loop");
            else if (Velocidade > 3f) Tocar("Jog_Fwd_Loop");
            else if (Velocidade > 0.1f) Tocar("Walk_Loop");
            else Tocar("Idle_Loop");
        }
    }
}
