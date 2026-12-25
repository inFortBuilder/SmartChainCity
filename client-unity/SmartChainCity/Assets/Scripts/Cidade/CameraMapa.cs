// A câmera do mapa, com os controles do mapa web (OrbitControls do Three.js): arrastar com o botão esquerdo gira em
// volta do alvo, o botão direito (ou o do meio) move, e a roda aproxima e afasta. A câmera desliza até parar
// (amortecimento), e `IrPara` voa até um ponto (o "Ir ao Centro Administrativo").
//
// PREMISSAS (as do mapa web): distância de 60 m a 40 km; ângulo de no máximo 86° do alto (0,48 π); campo de visão de
// 42°; amortecimento de 0,05 por quadro a 60 fps.
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    [RequireComponent(typeof(Camera))]
    public class CameraMapa : MonoBehaviour
    {
        public Vector3 alvo;
        public float distancia = 3000f;
        public float minimo = 60f, maximo = 40000f;
        /// <summary>Rumo (graus) e altura (graus acima do horizonte).</summary>
        public float rumo = 40f, elevacao = 40f;
        public float elevacaoMinima = 3.6f, elevacaoMaxima = 89f;
        public float sensibilidade = 0.25f;

        /// <summary>Quando falso, a câmera não lê o mouse (o street view assume).</summary>
        public bool ativa = true;

        /// <summary>O último clique sem arrasto (posição de tela), para o HUD escolher o lote.</summary>
        public System.Action<Vector2> AoClicar;

        Vector2 inicio;
        bool arrastou;
        /// <summary>O botão esquerdo desceu no mapa: sem isso, soltar o mouse não é clique (veio do celular ou de um painel).</summary>
        bool apertouNoMapa;
        /// <summary>A câmera estava parada no quadro anterior: o clique que a religou (o "Ver no mapa" do celular) não é do mapa.</summary>
        bool estavaParada;
        float vRumo, vElev, vZoom;
        Vector3 vMove;
        Vector3? voo;
        float vooDist;

        /// <summary>O HUD diz se um ponto da tela (y de baixo para cima) cai num painel dele.</summary>
        public static System.Func<Vector2, bool> PainelEm;

        /// <summary>O ponto da tela está sobre um painel do HUD (aí o mouse não mexe na câmera).</summary>
        public static bool SobreHud(Vector2 tela) => PainelEm != null && PainelEm(tela);

        public void Enquadrar(Vector3 centro)
        {
            // Como o frameCity do mapa web: (cx - 2200, 2000, cz + 2600) olhando para o centro.
            alvo = centro;
            var deslocamento = new Vector3(2200, 2000, 2600); // x invertido pelo espelho do eixo
            distancia = deslocamento.magnitude;
            rumo = Mathf.Atan2(-deslocamento.x, -deslocamento.z) * Mathf.Rad2Deg;
            elevacao = Mathf.Asin(deslocamento.y / distancia) * Mathf.Rad2Deg;
            Aplicar();
        }

        public void IrPara(Vector3 ponto, float dist)
        {
            voo = ponto;
            vooDist = dist;
        }

        void LateUpdate()
        {
            if (!ativa)
            {
                apertouNoMapa = false;
                estavaParada = true;
                return;
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) apertouNoMapa = !estavaParada && !SobreHud(mouse.position.ReadValue());
            estavaParada = false;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (mouse != null && !SobreHud(mouse.position.ReadValue()))
            {
                var d = mouse.delta.ReadValue();
                var pos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
                {
                    inicio = pos;
                    arrastou = false;
                }
                if ((mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed) && (pos - inicio).sqrMagnitude > 16) arrastou = true;
                if (mouse.leftButton.isPressed && arrastou)
                {
                    vRumo = d.x * sensibilidade;
                    vElev = -d.y * sensibilidade;
                    voo = null;
                }
                else if ((mouse.rightButton.isPressed || mouse.middleButton.isPressed) && arrastou)
                {
                    // Move no plano do chão, na escala da distância (como o pan do OrbitControls).
                    var cam = GetComponent<Camera>();
                    var k = 2f * distancia * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
                    var dir = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
                    var fr = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    vMove = (-dir * d.x - fr * d.y) * k;
                    voo = null;
                }
                if (mouse.leftButton.wasReleasedThisFrame && apertouNoMapa && !arrastou) AoClicar?.Invoke(pos);
                var roda = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(roda) > 0.01f)
                {
                    vZoom = roda > 0 ? -0.12f : 0.12f;
                    voo = null;
                }
            }

            if (voo.HasValue)
            {
                var t = 1f - Mathf.Exp(-dt * 3f);
                alvo = Vector3.Lerp(alvo, voo.Value, t);
                distancia = Mathf.Lerp(distancia, vooDist, t);
                if ((alvo - voo.Value).sqrMagnitude < 1f && Mathf.Abs(distancia - vooDist) < 1f) voo = null;
            }

            rumo += vRumo;
            elevacao = Mathf.Clamp(elevacao + vElev, elevacaoMinima, elevacaoMaxima);
            alvo += vMove;
            distancia = Mathf.Clamp(distancia * (1f + vZoom), minimo, maximo);
            // Amortecimento: 5% por quadro a 60 fps.
            var amortece = Mathf.Pow(0.95f, dt * 60f);
            vRumo *= amortece * amortece;
            vElev *= amortece * amortece;
            vMove *= amortece * amortece;
            vZoom *= amortece * amortece * amortece;
            Aplicar();
        }

        void Aplicar()
        {
            var rot = Quaternion.Euler(elevacao, rumo, 0);
            transform.SetPositionAndRotation(alvo - rot * Vector3.forward * distancia, rot);
            // Perto do chão, o plano de corte próximo encolhe (sem "furar" o asfalto); longe, cresce (sem z-fighting).
            var cam = GetComponent<Camera>();
            cam.nearClipPlane = Mathf.Clamp(distancia * 0.002f, 0.5f, 50f);
            cam.farClipPlane = 120000f;
        }

        /// <summary>O ponto do plano y = altura sob a posição de tela.</summary>
        public bool PontoNoPlano(Vector2 tela, float altura, out Vector3 ponto)
        {
            var raio = GetComponent<Camera>().ScreenPointToRay(tela);
            var plano = new Plane(Vector3.up, new Vector3(0, altura, 0));
            if (plano.Raycast(raio, out var d))
            {
                ponto = raio.GetPoint(d);
                return true;
            }
            ponto = default;
            return false;
        }
    }
}
