// O próprio carro no street view, como o carro-jogo.js do mapa web:
// 1. No celular (app Carro), "Chamar" pede o carro da conta (o primeiro em dia, de GET /v1/vehicles do game-core): ele
//    aparece estacionado na faixa da direita da rua mais perto do avatar.
// 2. Perto dele (3 m), "E Dirigir". Como é dinheiro, o 1º E confirma e o 2º, em 4 s, paga: o game-core
//    (POST /v1/avatars/:id/drive) confere a habilitação e o carro em dia e cobra o combustível (2 THALER). Sem a
//    cobrança aceita, ninguém dirige (ADR-0002: quem decide é o servidor).
// 3. Dirigindo (arcade): W acelera, S freia e dá ré, A e D viram (modelo de bicicleta: a virada cresce com a
//    velocidade). A velocidade máxima é a do modelo (Hatch 50 km/h, Sedã 70, Superesportivo 90). O carro só anda na
//    rua: a frente fora dela para o carro. Para atrás de outro carro. A câmera vai atrás do carro (7 m).
// 4. E de novo (parado ou quase): sai do carro, na calçada do lado direito, e o carro fica estacionado ali.
//
// PREMISSAS (DRIVE do carro-jogo.js): aceleração de 4 m/s², freio de 8 m/s², ré até 4 m/s, arrasto de 1,5 m/s²,
// esterço de até 0,5 rad (35% dele a 20 m/s) com entre-eixos de 2,6 m, parada a 3,5 m de outro carro; embarque a 3 m.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public class CarroJogador : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public CidadePittsburg cidade;
        public GrafoRuas grafo;
        public Transito transito;
        public Sessao sessao;
        [Tooltip("Os modelos de verdade do carro (Frota.cs) por modelo da conta; sem eles, o carro procedural.")]
        public GameObject modeloHatch, modeloSedan, modeloSuper;

        const float Accel = 4, Freio = 8, Arrasto = 1.5f, Re = 4, Estercar = 0.5f, EntreEixos = 2.6f, Folga = 3.5f, Alcance = 3, ConfirmarS = 4, CamDist = 7;

        public sealed class Veiculo
        {
            public string id, modelo, rotulo, estado;
        }

        public readonly List<Veiculo> Veiculos = new List<Veiculo>();
        public string Mensagem { get; set; }
        public bool Ocupado { get; private set; }
        public bool Estacionado => carro != null && !Dirigindo;
        public bool Dirigindo { get; private set; }
        public float Velocidade => velocidade;
        public Veiculo Atual { get; private set; }

        GameObject carro;
        float x, z, rumo, velocidade, max;
        float confirmarAte = -1;

        static float MaxDo(string modelo) => modelo switch { "sedan" => 70 / 3.6f, "super" => 90 / 3.6f, _ => 50 / 3.6f };

        // ------------------------------------------------------------ servidor

        public void Atualizar()
        {
            if (!Ocupado && sessao && sessao.Logado) StartCoroutine(Ler());
        }

        IEnumerator Ler()
        {
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, "/v1/vehicles", "GET", null, sessao.Token, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erro;
                yield break;
            }
            Veiculos.Clear();
            foreach (var v in Json.Lista(r.dados, "vehicles"))
                Veiculos.Add(new Veiculo { id = Json.Texto(v, "id"), modelo = Json.Texto(v, "model"), rotulo = Json.Texto(v, "label"), estado = Json.Texto(v, "state") });
            Mensagem = Veiculos.Count == 0 ? "A conta não tem carro (compre ou alugue na agência, no painel Jogo do mapa web)." : null;
        }

        /// <summary>Chama o carro em dia: ele aparece estacionado na faixa da direita da rua mais perto.</summary>
        public void Chamar()
        {
            var v = Veiculos.Find(x => x.estado == "ok");
            if (v == null)
            {
                Mensagem = Veiculos.Count == 0 ? "A conta não tem carro." : "Nenhum carro em dia (IPVA, quebra ou vida útil).";
                return;
            }
            Estacionar(v, streetView.jogador.transform.position);
        }

        /// <summary>Põe o carro estacionado na faixa da direita da rua mais perto de `onde` (também para os testes).</summary>
        public bool Estacionar(Veiculo v, Vector3 onde)
        {
            var w = CidadePittsburg.ParaWeb(onde);
            if (!grafo || !grafo.PontoDaRua(w.x, w.y, out var t, out var s, out _))
            {
                Mensagem = "Sem rua por perto para o carro parar.";
                return false;
            }
            var faixa = Vias.FaixaDe(grafo, t, true) ?? Vias.FaixaDe(grafo, t, false);
            if (faixa == null)
            {
                Mensagem = "A rua aqui é curta demais para o carro parar.";
                return false;
            }
            var (p, h) = Vias.Along(faixa.pts, Mathf.Clamp(s, 2, faixa.comprimento - 2));
            if (carro) Destroy(carro);
            var modelo = v.modelo switch { "sedan" => modeloSedan, "super" => modeloSuper, _ => modeloHatch };
            if (modelo)
            {
                carro = Instantiate(modelo, transform, false);
                carro.name = $"Meu carro ({v.rotulo})";
            }
            else carro = CarroMalha.Criar($"Meu carro ({v.rotulo})", CarroMalha.CorDoModelo(v.modelo), transform);
            Atual = v;
            x = p.x; z = p.y; rumo = h; velocidade = 0; max = MaxDo(v.modelo);
            CarroMalha.Por(carro.transform, x, z, rumo);
            Mensagem = $"{v.rotulo} estacionado na rua mais perto.";
            return true;
        }

        IEnumerator PagarEDirigir()
        {
            if (!sessao.TemAvatar)
            {
                Mensagem = "Entre no jogo e pegue um avatar para dirigir.";
                yield break;
            }
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{sessao.AvatarId}/drive", "POST", new Dictionary<string, object> { ["vehicle"] = Atual.id }, sessao.Token, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erroCodigo switch
                {
                    "insufficient_thaler" => "THALER insuficiente para o combustível.",
                    "no_license" => "Sem habilitação: faça a autoescola.",
                    "in_driving_school" => "Ainda na autoescola.",
                    "vehicle_unavailable" => "O carro não pode rodar agora (IPVA, quebra ou vida útil).",
                    "in_hospital" => "Internado: sem dirigir.",
                    "resting" => "O avatar está dormindo.",
                    _ => r.erro,
                };
                yield break;
            }
            sessao.Recarregar();
            Entrar();
            Mensagem = "Combustível pago (2 THALER). Boa viagem!";
        }

        /// <summary>Entra no carro (depois da cobrança aceita; os testes chamam direto).</summary>
        public void Entrar()
        {
            if (!carro) return;
            Dirigindo = true;
            streetView.jogador.gameObject.SetActive(false);
            StreetViewCidade.AlvoExtra = carro.transform;
            StreetViewCidade.DistanciaExtra = CamDist;
        }

        public void Sair()
        {
            if (!Dirigindo) return;
            Dirigindo = false;
            velocidade = 0;
            // Na calçada do lado direito: direita = (−cos h, sen h) no Three.js.
            var lado = new Vector2(-Mathf.Cos(rumo), Mathf.Sin(rumo)) * 3.4f;
            var j = streetView.jogador;
            var cc = j.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            j.transform.position = CidadePittsburg.ParaUnity(x + lado.x, CidadePittsburg.AlturaRuas + 0.3f, z + lado.y);
            if (cc) cc.enabled = true;
            j.destino = null;
            j.gameObject.SetActive(true);
            StreetViewCidade.AlvoExtra = null;
        }

        // ------------------------------------------------------------ quadro

        void Update()
        {
            if (!streetView || !streetView.Ativo)
            {
                if (Dirigindo) Sair();
                return;
            }
            var kb = Quarteirao.Jogador.TecladoOcupado != null && Quarteirao.Jogador.TecladoOcupado() ? null : Keyboard.current;
            if (Dirigindo)
            {
                Dirigir(kb, Mathf.Min(Time.deltaTime, 0.05f));
                if (kb != null && kb.eKey.wasPressedThisFrame && Mathf.Abs(velocidade) < 1.5f) Sair();
                return;
            }
            if (!carro || kb == null || Ocupado || !PertoDoCarro()) return;
            if (kb.eKey.wasPressedThisFrame)
            {
                if (Time.time > confirmarAte) confirmarAte = Time.time + ConfirmarS;
                else
                {
                    confirmarAte = -1;
                    StartCoroutine(PagarEDirigir());
                }
            }
        }

        public bool PertoDoCarro() => carro && Vector3.Distance(streetView.jogador.transform.position, carro.transform.position) <= Alcance + 1.2f;

        /// <summary>Um passo de direção (o driveStep do carro-jogo.js).</summary>
        void Dirigir(Keyboard kb, float dt)
        {
            bool frente = kb != null && (kb.wKey.isPressed || kb.upArrowKey.isPressed), tras = kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed);
            bool esq = kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed), dir = kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed);
            Passo(frente, tras, esq, dir, dt);
        }

        /// <summary>Um passo com a entrada dada (público para os testes).</summary>
        public void Passo(bool frente, bool tras, bool esq, bool dir, float dt)
        {
            var bloqueado = CarroAFrente();
            if (bloqueado && velocidade > 0) velocidade = Mathf.Max(0, velocidade - Freio * 2 * dt);
            else if (frente) velocidade = Mathf.Min(max, velocidade + Accel * dt);
            else if (tras) velocidade = velocidade > 0 ? Mathf.Max(0, velocidade - Freio * dt) : Mathf.Max(-Re, velocidade - Accel * dt);
            else velocidade = Mathf.Sign(velocidade) * Mathf.Max(0, Mathf.Abs(velocidade) - Arrasto * dt);
            if (bloqueado && velocidade > 0) velocidade = 0;
            var giro = (esq ? 1 : 0) - (dir ? 1 : 0);
            var trava = Estercar * Mathf.Max(0.35f, 1 - Mathf.Abs(velocidade) / 30);
            // A esquerda do motorista: o rumo (0 = +z) cresce para a esquerda no Three.js.
            rumo += velocidade / EntreEixos * Mathf.Tan(giro * trava) * dt;
            float nx = x + Mathf.Sin(rumo) * velocidade * dt, nz = z + Mathf.Cos(rumo) * velocidade * dt;
            var ponta = velocidade >= 0 ? 2.1f : -2.1f;
            if (!NaRua(nx + Mathf.Sin(rumo) * ponta, nz + Mathf.Cos(rumo) * ponta) || !NaRua(nx, nz)) velocidade = 0;
            else { x = nx; z = nz; }
            CarroMalha.Por(carro.transform, x, z, rumo);
        }

        bool NaRua(float px, float pz) => cidade && cidade.Ruas != null && cidade.Ruas.EhRua(px, pz);

        /// <summary>Um carro do trânsito à frente, a menos da folga (3,5 m de para-choque a para-choque).</summary>
        bool CarroAFrente()
        {
            if (!transito || velocidade <= 0) return false;
            var d = new Vector2(Mathf.Sin(rumo), Mathf.Cos(rumo));
            foreach (var (p, _) in transito.Posicoes())
            {
                var rel = p - new Vector2(x, z);
                var frente = Vector2.Dot(rel, d);
                if (frente > 0 && frente < Folga + 4.4f && Mathf.Abs(rel.x * d.y - rel.y * d.x) < 1.8f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ aviso na tela

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo || carro == null) return;
            var escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            var h = Screen.height / escala;
            string texto = null;
            if (Dirigindo) texto = $"{Mathf.Abs(velocidade) * 3.6f:0} km/h · W acelera · S freia/ré · A D viram · E sai (parado)";
            else if (Ocupado) texto = "Pagando o combustível...";
            else if (PertoDoCarro()) texto = Time.time <= confirmarAte ? "E de novo para pagar 2 THALER de combustível e dirigir" : "E Dirigir";
            if (texto == null) return;
            var r = new Rect(w / 2 - 230, h - 70, 460, 36);
            GUI.Box(r, GUIContent.none);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, 22), texto, new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } });
        }
    }
}
