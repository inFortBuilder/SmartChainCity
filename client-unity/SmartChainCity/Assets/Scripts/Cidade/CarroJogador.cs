// O próprio veículo no street view, como o carro-jogo.js do mapa web:
// 1. No celular (app Carro), "Chamar" pede o veículo da conta (o primeiro em dia, de GET /v1/vehicles do game-core):
//    ele aparece estacionado na faixa da direita da rua mais perto do avatar.
// 2. Perto dele, "E Dirigir". Como é dinheiro, o 1º E confirma e o 2º, em 4 s, paga: o game-core
//    (POST /v1/avatars/:id/drive) confere a habilitação e o veículo em dia e cobra o combustível (2 THALER). Sem a
//    cobrança aceita, ninguém dirige (ADR-0002: quem decide é o servidor).
// 3. O embarque (com o avatar carregado e o posto do motorista no modelo, Cabine.cs): o avatar anda até a porta do
//    motorista, abre a porta, senta (o quadril no banco, as mãos no volante e os pés nos pedais, Motorista.cs) e fecha
//    a porta. Na moto, sem porta: sobe pelo lado esquerdo e monta.
// 4. Dirigindo (arcade): W acelera, S freia e dá ré, A e D viram (modelo de bicicleta: a virada cresce com a
//    velocidade). A velocidade máxima é a do modelo (Hatch 50 km/h, Sedã 70, Superesportivo 90, moto 80, caminhão 60);
//    o caminhão acelera devagar e a câmera fica mais longe. O veículo só anda na rua: a frente fora dela
//    o para. Para atrás de outro veículo. A moto inclina nas curvas. Os tratores não andam na cidade (só nos sítios).
// 5. E de novo (parado ou quase): abre a porta, desce pelo lado esquerdo e fecha; o veículo fica estacionado ali.
// 6. As luzes (Luzes.cs): o farol acende sozinho à noite e na chuva, e L liga ou desliga na mão; as lanternas acendem
//    fortes no freio e a luz de ré, dando ré. O farol do jogador ilumina a rua.
//
// PREMISSAS (DRIVE do carro-jogo.js para os carros): aceleração de 4 m/s², freio de 8 m/s², ré até 4 m/s, arrasto de
// 1,5 m/s², esterço de até 0,5 rad (35% dele a 20 m/s) com entre-eixos de 2,6 m, parada a 3,5 m de outro veículo;
// embarque a 2,5 m da lataria. Moto: 5 m/s², entre-eixos de 1,4 m, ré de 1 m/s (empurrando com os pés). Caminhão:
// 2 m/s², freio de 5 m/s², entre-eixos de 3,8 m, câmera a 10 m.
// O avatar anda até a porta a 1,5 m/s; a porta leva 0,6 s; sentar e levantar, 0,9 s.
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
        [Tooltip("Os modelos de verdade (Frota.cs) por modelo da conta; sem eles, o carro procedural.")]
        public GameObject modeloHatch, modeloSedan, modeloSuper;
        [Tooltip("A moto e o caminhão (os modelos \"moto\" e \"caminhao\" da conta).")]
        public GameObject modeloMoto, modeloCaminhao;

        const float Arrasto = 1.5f, Estercar = 0.5f, Folga = 3.5f, Alcance = 2.5f, ConfirmarS = 4, Andar = 1.5f, Sentar = 0.9f;

        /// <summary>Como cada modelo anda: velocidade máxima (m/s), aceleração, freio e ré, entre-eixos e a câmera.</summary>
        public readonly struct Conducao
        {
            public readonly float max, accel, freio, re, entreEixos, camera;
            public Conducao(float kmh, float accel, float freio, float re, float entreEixos, float camera)
            {
                max = kmh / 3.6f; this.accel = accel; this.freio = freio; this.re = re; this.entreEixos = entreEixos; this.camera = camera;
            }
        }

        public static Conducao Do(string modelo) => modelo switch
        {
            "sedan" => new Conducao(70, 4, 8, 4, 2.6f, 7),
            "super" => new Conducao(90, 5, 9, 4, 2.6f, 7),
            "moto" => new Conducao(80, 5, 8, 1, 1.4f, 5),
            "caminhao" => new Conducao(60, 2, 5, 3, 3.8f, 10),
            _ => new Conducao(50, 4, 8, 4, 2.6f, 7),
        };

        public sealed class Veiculo
        {
            public string id, modelo, rotulo, estado;
        }

        public readonly List<Veiculo> Veiculos = new List<Veiculo>();
        public string Mensagem { get; set; }
        public bool Ocupado { get; private set; }
        public bool Estacionado => carro != null && !Dirigindo;
        public bool Dirigindo { get; private set; }
        /// <summary>Entrando ou saindo (a porta, sentar, levantar): nem anda nem aceita E.</summary>
        public bool Embarcando { get; private set; }
        public float Velocidade => velocidade;
        public Veiculo Atual { get; private set; }
        /// <summary>O posto do motorista do veículo (null no carro procedural, sem ele).</summary>
        public Cabine Posto => carro ? cabine : null;
        /// <summary>O veículo na cena (null sem veículo chamado).</summary>
        public Transform Carro => carro ? carro.transform : null;

        GameObject carro;
        Cabine cabine;
        Luzes luzes;
        bool? farolNaMao; // o farol ligado ou desligado com L (null: automático, à noite e na chuva)
        Motorista motorista;
        Conducao conducao = Do("hatch");
        float x, z, rumo, velocidade, meio = 2.2f, inclinacao;
        float confirmarAte = -1;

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
            Mensagem = Veiculos.Count == 0 ? "A conta não tem carro: compre ou alugue na aba Agência do app Carro." : null;
        }

        /// <summary>Chama o carro em dia: ele aparece estacionado na faixa da direita da rua mais perto.</summary>
        public void Chamar()
        {
            if (Dirigindo || Embarcando) return;
            var v = Veiculos.Find(x => x.estado == "ok");
            if (v == null)
            {
                Mensagem = Veiculos.Count == 0 ? "A conta não tem carro." : "Nenhum carro em dia (IPVA, quebra ou vida útil).";
                return;
            }
            Estacionar(v, streetView.jogador.transform.position);
        }

        GameObject ModeloDe(string codigo) => codigo switch
        {
            "sedan" => modeloSedan,
            "super" => modeloSuper,
            "moto" => modeloMoto,
            "caminhao" => modeloCaminhao,
            _ => modeloHatch,
        };

        /// <summary>Põe o veículo estacionado na faixa da direita da rua mais perto de `onde` (também para os testes).</summary>
        public bool Estacionar(Veiculo v, Vector3 onde)
        {
            if (Dirigindo || Embarcando) return false;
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
            if (carro) Destroy(carro);
            var modelo = ModeloDe(v.modelo);
            if (modelo)
            {
                carro = Instantiate(modelo, transform, false);
                carro.name = $"Meu carro ({v.rotulo})";
            }
            else carro = CarroMalha.Criar($"Meu carro ({v.rotulo})", CarroMalha.CorDoModelo(v.modelo), transform);
            cabine = carro.GetComponent<Cabine>();
            luzes = carro.GetComponent<Luzes>();
            var caixa = carro.GetComponent<BoxCollider>();
            meio = caixa ? caixa.size.z * 0.5f : 2.2f;
            var (p, h) = Vias.Along(faixa.pts, Mathf.Clamp(s, meio, Mathf.Max(meio, faixa.comprimento - meio)));
            Atual = v;
            conducao = Do(v.modelo);
            x = p.x; z = p.y; rumo = h; velocidade = 0; inclinacao = 0;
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

        // ------------------------------------------------------------ entrar e sair

        /// <summary>Entra no veículo (depois da cobrança aceita; os testes chamam direto): anda até a porta, abre, senta e fecha.</summary>
        public void Entrar()
        {
            if (!carro || Dirigindo || Embarcando) return;
            StartCoroutine(Embarcar());
        }

        IEnumerator Embarcar()
        {
            Embarcando = true;
            var j = streetView.jogador;
            if (!cabine || !j.Corpo)
            {
                // Sem o posto no modelo (o carro procedural) ou sem o avatar carregado: some dentro do carro, como antes.
                j.Preso = true;
                j.gameObject.SetActive(false);
                AoVolante();
                yield break;
            }
            j.Preso = true;
            var v = carro.transform;
            // 1. Anda até a porta (do lado esquerdo).
            var porta = cabine.Mundo(cabine.saida);
            var de = j.transform.position;
            porta.y = de.y;
            var passo = porta - de;
            if (passo.sqrMagnitude > 0.01f)
            {
                j.Tocar("Walk_Loop");
                var olhar = Quaternion.LookRotation(Vector3.ProjectOnPlane(passo, Vector3.up));
                var dur = passo.magnitude / Andar;
                for (var t = 0f; t < dur; t += Time.deltaTime)
                {
                    j.transform.SetPositionAndRotation(Vector3.Lerp(de, porta, t / dur), Quaternion.Slerp(j.transform.rotation, olhar, Mathf.Min(1, Time.deltaTime * 10)));
                    yield return null;
                }
            }
            j.transform.position = porta;
            // 2. Vira para o veículo e abre a porta.
            var paraDentro = cabine.TemPorta ? Quaternion.LookRotation(v.right) : v.rotation;
            j.Tocar("Idle_Loop");
            for (var t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                j.transform.rotation = Quaternion.Slerp(j.transform.rotation, paraDentro, Mathf.Min(1, Time.deltaTime * 12));
                yield return null;
            }
            j.transform.rotation = paraDentro;
            if (cabine.TemPorta)
            {
                j.Tocar("Interact", true);
                yield return new WaitForSeconds(0.35f);
                cabine.Abrir(true);
                while (!cabine.Parada) yield return null;
            }
            // 3. Senta: o quadril vai do lado de fora para o banco.
            motorista = j.Corpo.gameObject.AddComponent<Motorista>();
            motorista.cabine = cabine;
            motorista.peso = 0;
            motorista.livre = j.transform.position;
            motorista.rumoLivre = paraDentro;
            j.Tocar("Sitting_Enter", true);
            for (var t = 0f; t < Sentar; t += Time.deltaTime)
            {
                motorista.peso = Mathf.SmoothStep(0, 1, t / Sentar);
                yield return null;
            }
            motorista.peso = 1;
            j.Tocar("Sitting_Idle_Loop", false, 0.3f);
            // 4. Fecha a porta e sai dirigindo.
            if (cabine.TemPorta)
            {
                cabine.Abrir(false);
                while (!cabine.Parada) yield return null;
            }
            AoVolante();
        }

        /// <summary>Sentado: dirige, com a câmera atrás do veículo (mais longe nos pesados).</summary>
        void AoVolante()
        {
            Embarcando = false;
            Dirigindo = true;
            StreetViewCidade.AlvoExtra = carro.transform;
            StreetViewCidade.DistanciaExtra = conducao.camera;
            if (luzes) luzes.IluminarRua(true);
        }

        /// <summary>Sai do veículo: abre a porta, levanta e desce pelo lado esquerdo; `ja` tira na hora (saindo do street view).</summary>
        public void Sair(bool ja = false)
        {
            if (!Dirigindo && !Embarcando) return;
            StopAllCoroutines();
            Ocupado = false;
            Dirigindo = false;
            velocidade = 0;
            if (ja || !motorista || !cabine) Soltar();
            else StartCoroutine(Desembarcar());
        }

        IEnumerator Desembarcar()
        {
            Embarcando = true;
            var v = carro.transform;
            if (cabine.TemPorta)
            {
                cabine.Abrir(true);
                while (!cabine.Parada) yield return null;
            }
            var fora = cabine.Mundo(cabine.saida);
            fora.y = CidadePittsburg.AlturaRuas;
            var paraFora = cabine.TemPorta ? Quaternion.LookRotation(-v.right) : v.rotation;
            motorista.livre = fora;
            motorista.rumoLivre = paraFora;
            streetView.jogador.Tocar("Sitting_Exit", true);
            for (var t = 0f; t < Sentar; t += Time.deltaTime)
            {
                motorista.peso = Mathf.SmoothStep(1, 0, t / Sentar);
                yield return null;
            }
            Soltar();
            if (cabine.TemPorta) cabine.Abrir(false);
        }

        /// <summary>Solta o avatar ao lado do veículo (no ponto de saída, ou na calçada da direita sem o posto).</summary>
        void Soltar()
        {
            Embarcando = false;
            Dirigindo = false;
            var j = streetView.jogador;
            if (motorista) { motorista.enabled = false; Destroy(motorista); motorista = null; }
            if (luzes)
            {
                luzes.IluminarRua(false);
                luzes.farol = luzes.freio = luzes.re = false;
            }
            if (cabine) cabine.Abrir(false);
            Vector3 onde;
            var olhar = j.transform.rotation;
            if (cabine && carro)
            {
                onde = cabine.Mundo(cabine.saida);
                onde.y = CidadePittsburg.AlturaRuas + 0.3f;
                olhar = cabine.TemPorta ? Quaternion.LookRotation(-carro.transform.right) : carro.transform.rotation;
            }
            else
            {
                // Na calçada do lado direito: direita = (−cos h, sen h) no Three.js.
                var lado = new Vector2(-Mathf.Cos(rumo), Mathf.Sin(rumo)) * (meio * 0.4f + 2.5f);
                onde = CidadePittsburg.ParaUnity(x + lado.x, CidadePittsburg.AlturaRuas + 0.3f, z + lado.y);
            }
            j.transform.SetPositionAndRotation(onde, olhar);
            j.gameObject.SetActive(true);
            j.Preso = false;
            j.destino = null;
            StreetViewCidade.AlvoExtra = null;
        }

        // ------------------------------------------------------------ quadro

        void Update()
        {
            if (!streetView || !streetView.Ativo)
            {
                if (Dirigindo || Embarcando) Sair(true);
                return;
            }
            var kb = Quarteirao.Jogador.TecladoOcupado != null && Quarteirao.Jogador.TecladoOcupado() ? null : Keyboard.current;
            if (Dirigindo)
            {
                Dirigir(kb, Mathf.Min(Time.deltaTime, 0.05f));
                if (kb != null && kb.lKey.wasPressedThisFrame) farolNaMao = !(farolNaMao ?? Luzes.HoraDoFarol());
                if (luzes) luzes.farol = farolNaMao ?? Luzes.HoraDoFarol();
                // O avatar (e com ele o trânsito e a cidade em volta) vai junto com o veículo.
                if (carro && streetView.jogador.Preso) streetView.jogador.transform.position = carro.transform.position;
                if (kb != null && kb.eKey.wasPressedThisFrame && Mathf.Abs(velocidade) < 1.5f) Sair();
                return;
            }
            if (Embarcando || !carro || kb == null || Ocupado || !PertoDoCarro()) return;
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

        /// <summary>O avatar está a até 2,5 m da lataria (a caixa do veículo; no procedural, 4,2 m do centro).</summary>
        public bool PertoDoCarro()
        {
            if (!carro) return false;
            var p = streetView.jogador.transform.position;
            var col = carro.GetComponent<Collider>();
            if (col) return Vector3.Distance(col.ClosestPoint(p), p) <= Alcance;
            return Vector3.Distance(p, carro.transform.position) <= Alcance + 1.7f;
        }

        /// <summary>Um passo de direção (o driveStep do carro-jogo.js).</summary>
        void Dirigir(Keyboard kb, float dt)
        {
            var setas = Quarteirao.Jogador.SetasLivres;
            bool frente = kb != null && (kb.wKey.isPressed || (setas && kb.upArrowKey.isPressed)), tras = kb != null && (kb.sKey.isPressed || (setas && kb.downArrowKey.isPressed));
            bool esq = kb != null && (kb.aKey.isPressed || (setas && kb.leftArrowKey.isPressed)), dir = kb != null && (kb.dKey.isPressed || (setas && kb.rightArrowKey.isPressed));
            Passo(frente, tras, esq, dir, dt);
        }

        /// <summary>Um passo com a entrada dada (público para os testes).</summary>
        public void Passo(bool frente, bool tras, bool esq, bool dir, float dt)
        {
            var c = conducao;
            var bloqueado = CarroAFrente();
            if (bloqueado && velocidade > 0) velocidade = Mathf.Max(0, velocidade - c.freio * 2 * dt);
            else if (frente) velocidade = Mathf.Min(c.max, velocidade + c.accel * dt);
            else if (tras) velocidade = velocidade > 0 ? Mathf.Max(0, velocidade - c.freio * dt) : Mathf.Max(-c.re, velocidade - c.accel * dt);
            else velocidade = Mathf.Sign(velocidade) * Mathf.Max(0, Mathf.Abs(velocidade) - Arrasto * dt);
            if (bloqueado && velocidade > 0) velocidade = 0;
            var giro = (esq ? 1 : 0) - (dir ? 1 : 0);
            var trava = Estercar * Mathf.Max(0.35f, 1 - Mathf.Abs(velocidade) / 30);
            // A esquerda do motorista: o rumo (0 = +z) cresce para a esquerda no Three.js.
            rumo += velocidade / c.entreEixos * Mathf.Tan(giro * trava) * dt;
            float nx = x + Mathf.Sin(rumo) * velocidade * dt, nz = z + Mathf.Cos(rumo) * velocidade * dt;
            var ponta = velocidade >= 0 ? meio - 0.2f : 0.2f - meio;
            if (!NaRua(nx + Mathf.Sin(rumo) * ponta, nz + Mathf.Cos(rumo) * ponta) || !NaRua(nx, nz)) velocidade = 0;
            else { x = nx; z = nz; }
            CarroMalha.Por(carro.transform, x, z, rumo);
            if (luzes)
            {
                // As lanternas fortes freando ou parado sem acelerar (o pé no freio); a ré, andando para trás.
                luzes.freio = (tras && velocidade > 0.05f) || bloqueado || (!frente && Mathf.Abs(velocidade) < 0.3f);
                luzes.re = velocidade < -0.05f || (tras && velocidade <= 0.05f);
            }
            if (Atual?.modelo == "moto")
            {
                // A moto deita para o lado da curva (até 25°), mais quanto mais rápido.
                var quer = giro * Mathf.Clamp01(Mathf.Abs(velocidade) / 12) * 25 * Mathf.Sign(velocidade == 0 ? 1 : velocidade);
                inclinacao = Mathf.Lerp(inclinacao, quer, 1 - Mathf.Exp(-4 * dt));
                carro.transform.rotation *= Quaternion.Euler(0, 0, inclinacao);
            }
        }

        bool NaRua(float px, float pz) => cidade && ((cidade.Ruas != null && cidade.Ruas.EhRua(px, pz)) || cidade.NaPistaDeAcesso(px, pz));

        /// <summary>Um veículo do trânsito à frente, a menos da folga (3,5 m de para-choque a para-choque).</summary>
        bool CarroAFrente()
        {
            if (!transito || velocidade <= 0) return false;
            var d = new Vector2(Mathf.Sin(rumo), Mathf.Cos(rumo));
            foreach (var (p, _, comp, _) in transito.Veiculos())
            {
                var rel = p - new Vector2(x, z);
                var frente = Vector2.Dot(rel, d);
                if (frente > 0 && frente < Folga + meio + comp * 0.5f && Mathf.Abs(rel.x * d.y - rel.y * d.x) < 1.8f) return true;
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
            var moto = Atual?.modelo == "moto";
            if (Embarcando) texto = Dirigindo ? null : moto ? "Subindo na moto..." : "Abrindo a porta...";
            else if (Dirigindo) texto = $"{Mathf.Abs(velocidade) * 3.6f:0} km/h · W acelera · S freia/ré · A D viram · L farol · E desce (parado)";
            else if (Ocupado) texto = "Pagando o combustível...";
            else if (PertoDoCarro()) texto = Time.time <= confirmarAte ? "E de novo para pagar 2 THALER de combustível e dirigir" : moto ? "E Pilotar" : "E Dirigir";
            if (texto == null) return;
            var r = new Rect(w / 2 - 290, h - 70, 580, 36);
            GUI.Box(r, GUIContent.none);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, 22), texto, new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } });
        }
    }
}
