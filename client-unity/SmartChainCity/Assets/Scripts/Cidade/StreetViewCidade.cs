// O street view de Pittsburg, com os controles do mapa web: o avatar entra num ponto do mapa (o boneco do canto,
// depois um clique no mapa), anda com WASD ou as setas, corre com Shift, pula com Espaço e vai andando até onde se
// clica no chão. Arrastar com o mouse gira a câmera, a roda aproxima. "Voltar ao mapa" devolve a câmera do mapa.
//
// PREMISSAS: o chão do street view é um plano em y = 1,25 m (a altura das ruas do cidade.glb), invisível; no street
// view os lotes (as linhas em y = 3 m) ficam escondidos, como no mapa web; câmera a 4,5 m (2 a 14), cabeça a 1,6 m,
// inclinação de -20° a 70°.
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public class StreetViewCidade : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public CameraMapa cameraMapa;
        public Jogador jogador;

        [Header("Câmera")]
        public float distancia = 4.5f;
        public float minimo = 2f, maximo = 14f;
        public float altura = 1.6f;
        public float yaw, pitch = 12f;
        public float sensibilidade = 0.2f;

        public bool Ativo { get; private set; }

        /// <summary>Outro alvo para a câmera (o carro do jogador dirigindo) e a distância dela; null: o avatar.</summary>
        public static Transform AlvoExtra;
        public static float DistanciaExtra = 7f;

        /// <summary>Esperando o clique no mapa que põe o avatar na rua.</summary>
        public bool Escolhendo { get; set; }

        /// <summary>A câmera nos olhos do avatar (o celular na mão, CelularNaMao.cs).</summary>
        public bool NosOlhos { get; private set; }
        Cabine posto; // dirigindo: o posto do motorista; null: a pé
        float campoAntes, rumoAntes;
        const float OlhosAtras = -0.1f; // um pouco atrás do rosto, para o volante e a mão caberem na vista

        Vector2 inicio;
        bool arrastou;
        GameObject chao;

        void Start()
        {
            // O chão: uma caixa fina do tamanho da cidade, só para a colisão.
            chao = new GameObject("Chao do street view");
            chao.transform.SetParent(transform, false);
            chao.transform.position = new Vector3(0, CidadePittsburg.AlturaRuas - 0.5f, 0);
            var caixa = chao.AddComponent<BoxCollider>();
            caixa.size = new Vector3(80000, 1, 80000);
            if (jogador) jogador.gameObject.SetActive(false);
        }

        /// <summary>Põe o avatar no ponto (no Unity) e troca para a câmera de terceira pessoa.</summary>
        public void Entrar(Vector3 ponto)
        {
            if (!jogador) return;
            Escolhendo = false;
            var cc = jogador.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            // No chão de verdade: no parque, o relevo fica acima do plano das ruas (o avatar não pode nascer dentro do morro).
            var y = CidadePittsburg.AlturaRuas + 0.05f;
            // Do alto (3 km: acima das serras da região) para baixo.
            if (Physics.Raycast(new Vector3(ponto.x, 3000f, ponto.z), Vector3.down, out var chaoReal, 3100f, ~0, QueryTriggerInteraction.Ignore))
                y = Mathf.Max(y, chaoReal.point.y + 0.05f);
            jogador.transform.position = new Vector3(ponto.x, y, ponto.z);
            if (cc) cc.enabled = true;
            jogador.destino = null;
            jogador.gameObject.SetActive(true);
            jogador.cameraRef = cameraMapa.transform;
            cameraMapa.ativa = false;
            yaw = cameraMapa.rumo;
            pitch = 12f;
            Mostrar("lotes", false);
            Ativo = true;
        }

        public void Sair()
        {
            if (!Ativo) return;
            Ativo = false;
            jogador.gameObject.SetActive(false);
            Mostrar("lotes", true);
            // O mapa volta olhando para onde o avatar estava na cidade, a 400 m. De dentro de um interior (que fica longe da
            // cidade), para a porta por onde ele entrou.
            cameraMapa.alvo = NaCidade(jogador.transform.position) ? jogador.transform.position : ultimoNaCidade;
            cameraMapa.distancia = 400f;
            cameraMapa.elevacao = 45f;
            cameraMapa.rumo = yaw;
            cameraMapa.ativa = true;
        }

        /// <summary>Os interiores ficam a 100 km ou mais, no +z.</summary>
        static bool NaCidade(Vector3 p) => p.z < 90000f;
        Vector3 ultimoNaCidade;

        /// <summary>Leva a câmera aos olhos do avatar, olhando para onde ele (ou o veículo) olha.</summary>
        public void EntrarNosOlhos(Cabine cabine)
        {
            var c = cameraMapa.GetComponent<Camera>();
            if (!NosOlhos) campoAntes = c.fieldOfView;
            c.fieldOfView = 60f;
            NosOlhos = true;
            posto = cabine;
            yaw = rumoAntes = posto ? posto.transform.eulerAngles.y : jogador.transform.eulerAngles.y;
            pitch = posto ? 20f : 4f;
        }

        public void SairDosOlhos()
        {
            if (!NosOlhos) return;
            NosOlhos = false;
            posto = null;
            pitch = 12f;
            cameraMapa.GetComponent<Camera>().fieldOfView = campoAntes;
        }

        /// <summary>Um quadro em primeira pessoa: a posição vem do assento ou do avatar; o mouse só olha em volta.</summary>
        void Olhos(bool segurando)
        {
            var cam = cameraMapa.transform;
            Vector3 olhos;
            if (posto)
            {
                // O olhar gira junto com o veículo e volta para a frente quando o mouse solta.
                var rumo = posto.transform.eulerAngles.y;
                yaw += Mathf.DeltaAngle(rumoAntes, rumo);
                rumoAntes = rumo;
                yaw = rumo + Mathf.Clamp(Mathf.DeltaAngle(rumo, yaw), -110f, 110f);
                if (!segurando) yaw = Mathf.LerpAngle(yaw, rumo, 1 - Mathf.Exp(-2f * Time.deltaTime));
                // A cabeça gira em volta da cintura com a inclinação do tronco (deitado no esportivo, para a frente na moto).
                // Nunca atrás do quadril: no banco deitado, os olhos cairiam dentro do encosto.
                var cabeca = new Vector3(0, 0.22f, OlhosAtras) + Quaternion.Euler(posto.inclinar, 0, 0) * new Vector3(0, 0.52f, 0.17f);
                cabeca.z = Mathf.Max(cabeca.z, 0.02f);
                olhos = posto.Mundo(posto.assento + cabeca);
            }
            else
            {
                // Indo sozinho até um ponto (o GPS, o clique no chão), o olhar acompanha o corpo.
                if (jogador.destino.HasValue && !segurando) yaw = Mathf.LerpAngle(yaw, jogador.transform.eulerAngles.y, 1 - Mathf.Exp(-3f * Time.deltaTime));
                olhos = jogador.transform.position + Vector3.up * 1.62f;
            }
            cam.SetPositionAndRotation(olhos, Quaternion.Euler(pitch, yaw, 0));
            var c = cam.GetComponent<Camera>();
            c.nearClipPlane = 0.08f; // a mão fica a 20 cm
            c.farClipPlane = 50000f;
        }

        void Mostrar(string camada, bool sim)
        {
            if (cidade && cidade.Camadas.TryGetValue(camada, out var go)) go.SetActive(sim && HudCidade.CamadaLigada(camada));
        }

        void Update()
        {
            // O Esc fecha antes o celular (se aberto) e o atendimento no prédio; só sai da rua com eles fechados.
            if (Ativo && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !Celular.Aberto && Celular.EscNoQuadro != Time.frameCount && !PredioAdministrativo.PainelAberto && !AgenciaBanco.PainelAberto && !Residencial.PainelAberto && !MercadoRua.PainelAberto && !LojasRua.PainelAberto && !InteriorCasa.PainelAberto && !Obra.ModoObra.Aberto) Sair();
        }

        void LateUpdate()
        {
            if (!Ativo || !jogador) return;
            if (NaCidade(jogador.transform.position)) ultimoNaCidade = jogador.transform.position;
            var mouse = Mouse.current;
            if (mouse != null && !CameraMapa.SobreHud(mouse.position.ReadValue()))
            {
                var pos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
                {
                    inicio = pos;
                    arrastou = false;
                }
                if ((mouse.leftButton.isPressed || mouse.rightButton.isPressed) && (pos - inicio).sqrMagnitude > 16) arrastou = true;
                if ((mouse.leftButton.isPressed || mouse.rightButton.isPressed) && arrastou)
                {
                    var d = mouse.delta.ReadValue();
                    yaw += d.x * sensibilidade;
                    pitch = Mathf.Clamp(pitch - d.y * sensibilidade, NosOlhos ? -60f : -20f, 70f);
                }
                // Clique sem arrastar: anda até o ponto do chão (ou do prédio) clicado.
                if (mouse.leftButton.wasReleasedThisFrame && !arrastou)
                {
                    var raio = cameraMapa.GetComponent<Camera>().ScreenPointToRay(pos);
                    if (!AlvoExtra && Physics.Raycast(raio, out var hit, 500f, ~0, QueryTriggerInteraction.Ignore) && hit.transform.root != jogador.transform.root)
                        jogador.destino = hit.point;
                }
                var roda = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(roda) > 0.01f && !NosOlhos) distancia = Mathf.Clamp(distancia * (roda > 0 ? 0.89f : 1.12f), minimo, maximo);
            }
            var cam = cameraMapa.transform;
            var alvoT = AlvoExtra ? AlvoExtra : jogador.transform;
            // Dirigindo, a câmera volta sozinha para trás do carro (menos quando o mouse arrasta).
            var segurando = Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed);
            if (NosOlhos)
            {
                Olhos(segurando);
                return;
            }
            if (AlvoExtra && !segurando) yaw = Mathf.LerpAngle(yaw, AlvoExtra.eulerAngles.y, 1 - Mathf.Exp(-3f * Time.deltaTime));
            var cabeca = alvoT.position + Vector3.up * altura;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var quer = cabeca - rot * Vector3.forward * (AlvoExtra ? DistanciaExtra : distancia);
            // Não atravessa prédio: para 0,3 m antes do que estiver entre a cabeça e a câmera.
            var dir = quer - cabeca;
            if (Physics.SphereCast(cabeca, 0.2f, dir.normalized, out var obst, dir.magnitude, ~0, QueryTriggerInteraction.Ignore) && obst.transform.root != alvoT.root && obst.transform.root != jogador.transform.root && obst.collider.gameObject != chao)
                quer = cabeca + dir.normalized * Mathf.Max(0.6f, obst.distance - 0.3f);
            if (quer.y < CidadePittsburg.AlturaRuas + 0.3f) quer.y = CidadePittsburg.AlturaRuas + 0.3f;
            cam.SetPositionAndRotation(quer, Quaternion.LookRotation(cabeca - quer));
            var c = cam.GetComponent<Camera>();
            // Até as serras (a 20–50 km, sumindo na neblina); o perto em 0,3 m guarda a precisão da profundidade.
            c.nearClipPlane = 0.3f;
            c.farClipPlane = 50000f;
        }
    }
}
