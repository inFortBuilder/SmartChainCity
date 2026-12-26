// O interior da Casa T1 (o interior-casa.js do mapa web): três andares com móveis, feitos em código, para o avatar entrar
// na casa do lote (ImoveisRua.cs) e andar por ela. Fica longe da cidade, como o salão do banco e o Residencial; ao sair,
// o avatar volta para a porta, do lado de fora.
//
// A planta é a da web, no espaço do modelo (metros do house-pack, frente em +z) e com a mesma escala da casca (1,3):
// - térreo: a sala de estar à esquerda, a entrada com a escada logo atrás da porta, o lavabo no fundo e a garagem à
//   direita;
// - 1º andar: a sala de TV, o hall e a cozinha com a mesa de jantar;
// - 2º andar: a suíte, o banheiro e o escritório com a cama de solteiro.
// A escada é em U: o primeiro lance sobe para o fundo, o patamar fica no fundo, e o segundo volta para a frente.
//
// Diferente da web: a colisão é a do Unity (colisores nas paredes, nos móveis e nos degraus) em vez da grade por andar, e
// as janelas e o portão da garagem não abrem. As portas de dentro começam fechadas e o E as abre e fecha. O E também
// senta nos sofás, nas poltronas e nas cadeiras (andar levanta).
//
// Os pontos de uso chamam as regras do game-core pelos mesmos modelos do celular (Mercado.cs e Moradia.cs): a geladeira
// (comer da despensa), o fogão (cozinhar), as camas (dormir 8 h ou cochilar 4 h) e o banheiro e o lavabo (as atividades
// de higiene). Só o dono e o morador usam a casa; o convidado só olha.
//
// A visita (o interior-mp.js da web): quem está na casa entra na sala "interior" do realtime (SalaInterior.cs, uma por
// lote). Cada um manda onde está no espaço do modelo, com o andar e a pose, e vê os outros: o avatar com o nome em cima
// (o dono com "(dono)"), andando, parado ou sentado. O painel "Aqui dentro" tem o chat de quem está na casa.
//
// O interior dos prédios dos jogadores (saguão, elevador, corredor e apartamentos) é a outra parte desta classe, no
// InteriorPredio.cs. A casa modular, montada pelo dono no SCC Builder, é a do InteriorModular.cs.
//
// PREMISSAS (as da web): alturas dos andares tiradas da fachada; a mesma planta para a T1, a T2 e a T3; o alcance do E
// de 0,8 m (no espaço do modelo).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public partial class InteriorCasa : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public Celular celular;
        public Material materialBase;

        /// <summary>O interior fica aqui (longe da cidade e dos outros interiores).</summary>
        public static readonly Vector3 Origem = new Vector3(0f, CidadePittsburg.AlturaRuas + 0.02f, 280000f);
        public const float Escala = 1.3f, Alcance = 0.8f;

        public static bool Dentro { get; private set; }
        public static bool PainelAberto { get; private set; }
        public string avatarGlb = "Avatar/avatar-man.glb";

        static readonly float[] Niveis = { 0.02f, 2.36f, 4.42f };
        static readonly float[] Forros = { 2.3f, 4.36f, 6.25f };
        const float Parede = 0.08f;
        static readonly Vector2 Entrada = new Vector2(-0.35f, 2.35f);

        /// <summary>Lances da escada: a faixa em x, de z0 (andar de baixo) a z1 (andar de cima).</summary>
        static readonly (float x0, float x1, float z0, float z1, int de, int para)[] Escadas =
        {
            (-0.6f, 0.3f, 0.9f, -2.5f, 0, 1),
            (0.3f, 1.25f, -2.5f, 0.9f, 1, 2),
        };

        static readonly float[][][] Pisos =
        {
            new[] { new[] { -3.55f, -5.75f, -0.7f, 3.55f }, new[] { -0.7f, -5.75f, 3.68f, 2.85f } },
            new[] { new[] { -3.55f, -5.6f, -0.7f, 3.55f }, new[] { -0.7f, -5.6f, 3.3f, 2.85f } },
            new[] { new[] { -3.05f, -5.3f, -0.7f, 2.85f }, new[] { -0.7f, -2.2f, 2.65f, 2.85f } },
        };

        static readonly float[][][] Vaos =
        {
            new float[0][],
            new[] { new[] { -0.7f, -2.5f, 1.25f, 0.95f } },
            new[] { new[] { 0.3f, -2.2f, 1.25f, 0.95f } },
        };

        /// <summary>Um vão na parede: porta de dentro, janela (vidro de y0 a y1), a porta da frente ou o portão.</summary>
        struct Abertura
        {
            public float a, b, y0, y1;
            public char tipo; // d porta, w janela, f frente, g portão, e vão livre, v porta de vidro
        }

        sealed class ParedeDef
        {
            public Vector2 a, b;
            public float h; // > 0: corrimão
            public Abertura[] vaos = new Abertura[0];
        }

        static Abertura D(float a, float b) => new Abertura { a = a, b = b, tipo = 'd' };
        static Abertura W(float a, float b, float y0, float y1) => new Abertura { a = a, b = b, y0 = y0, y1 = y1, tipo = 'w' };
        static ParedeDef P(float ax, float az, float bx, float bz, params Abertura[] v) => new ParedeDef { a = new Vector2(ax, az), b = new Vector2(bx, bz), vaos = v };
        static ParedeDef Corrimao(float ax, float az, float bx, float bz) => new ParedeDef { a = new Vector2(ax, az), b = new Vector2(bx, bz), h = 0.9f };

        static readonly ParedeDef[][] Paredes =
        {
            new[]
            {
                P(-3.55f, 3.55f, -0.7f, 3.55f, W(0.3f, 2.55f, 0.5f, 2.0f)),
                P(-0.7f, 2.85f, 3.68f, 2.85f, new Abertura { a = 0.05f, b = 0.65f, tipo = 'f' }, W(0.68f, 0.85f, 0.1f, 2.0f), new Abertura { a = 2.2f, b = 4.2f, tipo = 'g' }),
                P(-3.55f, -5.75f, -3.55f, 3.55f, W(3.75f, 5.75f, 0.6f, 2.0f)),
                P(3.68f, -5.75f, 3.68f, 2.85f),
                P(-3.55f, -5.75f, 3.68f, -5.75f, W(0.55f, 2.05f, 0.7f, 2.0f)),
                P(-0.7f, -5.75f, -0.7f, 3.55f, D(1.45f, 2.35f), D(7.05f, 8.25f)),
                P(-0.7f, -2.55f, 1.25f, -2.55f),
                P(0.3f, -2.55f, 0.3f, 0.9f),
                P(0.3f, 0.9f, 1.25f, 0.9f),
                P(1.25f, -5.75f, 1.25f, 2.85f, D(7.05f, 8.15f)),
            },
            new[]
            {
                P(-3.55f, 3.55f, -0.7f, 3.55f, W(0.25f, 2.6f, 0.3f, 1.8f)),
                P(-0.7f, 2.85f, 3.3f, 2.85f, W(0.2f, 1.7f, 0.4f, 1.8f), W(2.3f, 3.8f, 0.05f, 1.9f)),
                P(-3.55f, -5.6f, -3.55f, 3.55f, W(2.6f, 4.6f, 0.5f, 1.8f)),
                P(3.3f, -5.6f, 3.3f, 2.85f, W(1.6f, 3.1f, 0.6f, 1.8f)),
                P(-3.55f, -5.6f, 3.3f, -5.6f, W(5.35f, 6.45f, 0.9f, 1.8f)),
                P(-0.7f, -5.6f, -0.7f, 3.55f, D(1.3f, 2.3f), D(6.9f, 8.0f)),
                P(1.25f, -5.6f, 1.25f, 2.85f, D(1.3f, 2.3f), D(6.9f, 7.9f)),
                Corrimao(0.3f, -2.1f, 0.3f, 0.95f),
                Corrimao(-0.7f, 0.95f, 1.25f, 0.95f),
            },
            new[]
            {
                P(-3.05f, 2.85f, 2.65f, 2.85f, W(0.25f, 2.05f, 0.3f, 1.7f), W(4.5f, 5.5f, 0.02f, 1.75f)),
                P(-3.05f, -5.3f, -3.05f, 2.85f, W(3.0f, 4.8f, 0.5f, 1.6f)),
                P(-3.05f, -5.3f, -0.7f, -5.3f, W(0.4f, 1.9f, 0.6f, 1.6f)),
                P(-0.7f, -2.2f, 2.65f, -2.2f, W(0.2f, 0.8f, 1.1f, 1.6f), W(2.2f, 3.1f, 0.6f, 1.6f)),
                P(2.65f, -2.2f, 2.65f, 2.85f),
                P(-0.7f, -5.3f, -0.7f, 2.85f, D(6.6f, 7.7f)),
                P(0.3f, -2.2f, 0.3f, 0.95f),
                P(1.25f, -2.2f, 1.25f, 2.85f, D(3.5f, 4.6f)),
                P(-0.7f, 0.95f, 0.3f, 0.95f, D(0.25f, 0.95f)),
            },
        };

        sealed class Porta
        {
            public Transform pivo;
            public bool aberta;
            public float k, giro;
        }

        sealed class Ponto
        {
            public int nivel;
            public Vector2 xz;
            public string acao; // porta, sentar, comer, cozinhar, dormir, higiene, sair
            public Func<string> rotulo;
            public Porta porta;
            public Vector2 assento, face;
            public int horas;
            public Unidade unidade; // no prédio: de quem é a porta, a cama, a geladeira (InteriorPredio.cs)
            public SmartChainCity.Obra.CasaModular.Peca saida; // na casa modular: a porta por onde se sai
            public Func<bool> vale; // o ponto só aparece quando vale (nulo: sempre)
        }

        // A planta em uso: a da casa (montada uma vez e guardada) ou a do prédio (montada a cada entrada).
        Transform raiz, raizCasa;
        Transform[] andaresCasa;
        List<Porta> portas = new List<Porta>(), portasCasa;
        List<Ponto> pontos = new List<Ponto>(), pontosCasa;
        readonly Dictionary<string, Material> cores = new Dictionary<string, Material>();
        Ponto perto, uso;
        Ponto sentado;
        string papel, titulo;
        Vector3 portaFora;
        float yawFora, distAntes, pitchAntes;
        float escuro;
        string legenda, aviso;
        float avisoAte;
        bool emCena;
        Coroutine cena;

        sealed class Visitante
        {
            public string id, nome, pose = "idle", clipe;
            public int nivel;
            public Vector2 pos, alvo;
            public float rot, rotAlvo;
            public GameObject avatar;
            public Animation anim;
            public TextMesh rotulo;
            public bool carregando;
        }

        SalaInterior sala;
        int lote = -1;
        readonly Dictionary<string, Visitante> visitantes = new Dictionary<string, Visitante>();
        GLTFast.GltfImport gltfAvatar;
        bool carregandoAvatar;
        string textoChat = "";

        /// <summary>Os outros na casa agora (a sala do interior).</summary>
        public int Visitantes => visitantes.Count;
        public IEnumerable<string> NomesVisitantes => visitantes.Values.Select(v => $"{v.nome} andar {v.nivel} {v.pose}");
        public SalaInterior Sala => sala;

        Moradia M => celular ? celular.Moradia : null;
        Mercado Me => celular ? celular.Mercado : null;
        bool PodeUsar => predio == null ? papel != "guest" : uso?.unidade != null && uso.unidade.acesso != null && uso.unidade.acesso != "guest";

        public int Andar { get; private set; }
        public string Perto => perto?.rotulo();
        public string Papel => papel;
        public int Portas => portas.Count;
        public int Pontos => pontos.Count;

        // ------------------------------------------------------------ entrar e sair

        /// <summary>
        /// Entra na casa ou no prédio (depois de o world liberar a visita). `papel`: owner, tenant ou guest. `dados`: o
        /// `building` da visita (os andares e as unidades); nulo na casa.
        /// </summary>
        public void Entrar(string papel, string titulo, Vector3 portaFora, float yawFora, int lote, object dados = null,
            SmartChainCity.Obra.CasaModular.Montada casaModular = null, SmartChainCity.Obra.CasaModular.Peca entrada = null)
        {
            if (!streetView || !streetView.jogador || Dentro) return;
            this.lote = lote;
            if (casaModular != null) PrepararModular(casaModular, entrada);
            else if (dados != null) PrepararPredio(dados);
            else PrepararCasa();
            OcuparTela();
            this.papel = papel;
            this.titulo = titulo;
            this.portaFora = portaFora;
            this.yawFora = yawFora;
            foreach (var p in portas) { p.aberta = false; p.k = 0; p.pivo.localRotation = Quaternion.identity; }
            raiz.gameObject.SetActive(true);
            Dentro = true;
            uso = null;
            distAntes = streetView.distancia;
            pitchAntes = streetView.pitch;
            Teleportar(streetView.jogador, modular != null ? JuntoDaPorta(entrada, -1, 0.7f) : predio != null ? Mundo(0, Niveis[0] + 0.05f, 4.8f) : Mundo(Entrada.x, Niveis[0] + 0.05f, Entrada.y));
            // Para dentro da casa é o −z do modelo; na modular, as costas da porta.
            var paraDentro = modular != null ? YawDe(entrada.Rumo(0, -1)) : 180f;
            streetView.jogador.transform.rotation = Quaternion.Euler(0, paraDentro, 0);
            streetView.yaw = paraDentro;
            streetView.distancia = 3f;
            streetView.pitch = 18f;
            if (predio != null) Avisar(BoasVindas(), 6f);
            else Avisar(papel == "guest" ? "Você entrou como convidado." : papel == "tenant" ? "Em casa (morador)." : "Em casa.");
            if (Sessao.Atual && Sessao.Atual.Logado)
            {
                if (M != null) StartCoroutine(M.Atualizar(Sessao.Atual));
                if (Me != null) StartCoroutine(Me.Atualizar(Sessao.Atual));
            }
            // A visita: a sala do interior do lote, com quem mais estiver na casa.
            if (!sala)
            {
                sala = gameObject.AddComponent<SalaInterior>();
                sala.Pares += Recebeu;
                sala.Onde = Onde;
            }
            var s = Sessao.Atual;
            sala.Entrar(lote, string.IsNullOrEmpty(s?.Profissao) ? "Jogador" : s.Profissao, s && s.Logado ? s.Token : null);
        }

        void PrepararCasa()
        {
            predio = null;
            if (!raizCasa)
            {
                portas = portasCasa = new List<Porta>();
                pontos = pontosCasa = new List<Ponto>();
                Montar();
                raizCasa = raiz;
                andaresCasa = andares;
            }
            raiz = raizCasa;
            andares = andaresCasa;
            portas = portasCasa;
            pontos = pontosCasa;
        }

        // O que os painéis cobrem da tela: o clique neles não anda nem gira a câmera.
        readonly List<Rect> ocupada = new List<Rect>();
        bool telaLigada;

        void OcuparTela()
        {
            if (telaLigada) return;
            telaLigada = true;
            var antes = CameraMapa.PainelEm;
            CameraMapa.PainelEm = tela => (antes != null && antes(tela)) || (Dentro && ocupada.Any(r => r.Contains(new Vector2(tela.x, Screen.height - tela.y))));
        }

        void Area(Rect r)
        {
            if (Event.current.type == EventType.Repaint) ocupada.Add(r);
        }

        /// <summary>Sai para a porta, do lado de fora, de frente para a rua.</summary>
        public void Sair() => Sair(true);

        /// <summary>`levar`: põe o avatar na porta. Na casa modular ele pode já estar do lado de fora.</summary>
        void Sair(bool levar)
        {
            if (!Dentro) return;
            Levantar();
            Dentro = false;
            uso = null;
            PainelAberto = false;
            if (raiz && modular == null) raiz.gameObject.SetActive(false);
            if (sala) sala.Sair();
            foreach (var v in visitantes.Values) if (v.avatar) Destroy(v.avatar);
            visitantes.Clear();
            textoChat = "";
            lote = -1;
            DesmontarPredio();
            DesmontarModular();
            if (levar && streetView && streetView.jogador && streetView.Ativo)
            {
                Teleportar(streetView.jogador, portaFora + Vector3.up * 0.1f);
                streetView.jogador.transform.rotation = Quaternion.Euler(0, yawFora, 0);
                streetView.yaw = yawFora;
            }
            if (streetView)
            {
                streetView.distancia = distAntes;
                streetView.pitch = pitchAntes;
            }
        }

        static void Teleportar(Jogador j, Vector3 p)
        {
            var cc = j.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            j.transform.position = p;
            j.destino = null;
            if (cc) cc.enabled = true;
        }

        /// <summary>Modelo (x, y, z) → mundo. O x troca de sinal como no CidadePittsburg.ParaUnity.</summary>
        Vector3 Mundo(float x, float y, float z) => raiz.TransformPoint(new Vector3(-x, y, z));

        /// <summary>O andar para a sala: na casa, pela altura; no prédio, o do elevador (só existe um de cada vez).</summary>
        int NivelAqui(float y) => predio != null ? andarPredio : NivelDe(y);

        int NivelDe(float y)
        {
            var n = Nv;
            var l = n.Length - 1;
            while (l > 0 && y < n[l] - 0.35f) l--;
            return l;
        }

        // ------------------------------------------------------------ a cada quadro

        void Update()
        {
            if (!Dentro) return;
            var j = streetView ? streetView.jogador : null;
            if (!j || !streetView.Ativo)
            {
                Sair();
                return;
            }
            // As portas giram devagar até o estado pedido.
            var passo = Mathf.Min(1, Time.deltaTime * 4);
            foreach (var p in portas)
            {
                p.k += ((p.aberta ? 1 : 0) - p.k) * passo;
                p.pivo.localRotation = Quaternion.Euler(0, p.k * p.giro, 0);
            }
            Visitas();
            if (emCena) return;

            var kb = Keyboard.current;
            var e = kb != null && kb.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto;
            if (sentado != null)
            {
                var anda = kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed || kb.upArrowKey.isPressed || kb.downArrowKey.isPressed || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed);
                // O clique para andar também levanta (e segue para onde clicou).
                var destino = j.destino;
                if (anda || e || destino.HasValue)
                {
                    Levantar();
                    j.destino = destino;
                }
                perto = null;
                return;
            }

            // O ponto de uso mais perto, no andar do avatar.
            var local = raiz.InverseTransformPoint(j.transform.position);
            var m = new Vector2(-local.x, local.z);
            Andar = NivelAqui(local.y);
            if (predio != null) NoPredioCadaQuadro(m);
            if (modular != null) NaModularCadaQuadro(m, local.y);
            if (!Dentro) return;
            perto = null;
            var melhor = Alcance * Escala / Esc; // o mesmo alcance em metros nas duas escalas
            foreach (var p in pontos)
            {
                if (p.nivel != (predio != null ? 0 : Andar) || (p.vale != null && !p.vale())) continue;
                var d = (p.xz - m).magnitude;
                if (d < melhor) { melhor = d; perto = p; }
            }
            if (uso != null && uso != perto) uso = null;
            PainelAberto = uso != null;
            if (e && perto != null && uso == null) Usar(perto);
            if (uso != null && kb != null && kb.escapeKey.wasPressedThisFrame) uso = null;
        }

        // ------------------------------------------------------------ a visita (a sala do interior)

        /// <summary>Onde o avatar está, para a sala: no espaço do modelo, com o andar, o rumo e a pose.</summary>
        Dictionary<string, object> Onde()
        {
            if (!Dentro || !raiz || !streetView || !streetView.jogador) return null;
            var j = streetView.jogador;
            var l = raiz.InverseTransformPoint(j.transform.position);
            var rot = Mathf.Repeat((Giro - j.transform.eulerAngles.y) * Mathf.Deg2Rad + Mathf.PI, Mathf.PI * 2) - Mathf.PI;
            return new Dictionary<string, object>
            {
                ["x"] = Math.Round(-l.x, 2), ["z"] = Math.Round(l.z, 2), ["rot"] = Math.Round(rot, 3), ["level"] = NivelAqui(l.y),
                ["pose"] = sentado != null ? "sit" : j.Velocidade > 2.5f ? "run" : j.Velocidade > 0.2f ? "walk" : "idle",
            };
        }

        void Recebeu(List<object> lista)
        {
            var vivos = new HashSet<string>();
            foreach (var p in lista)
            {
                var id = Json.Texto(p, "id");
                if (string.IsNullOrEmpty(id)) continue;
                vivos.Add(id);
                var alvo = new Vector2((float)Json.Numero(p, "x"), (float)Json.Numero(p, "z"));
                if (!visitantes.TryGetValue(id, out var v))
                {
                    v = new Visitante { id = id, pos = alvo, rot = (float)Json.Numero(p, "rot") };
                    visitantes[id] = v;
                }
                v.nome = Json.Texto(p, "name", "Visitante") + (Json.Texto(p, "role") == "owner" ? " (dono)" : "");
                v.alvo = alvo;
                v.rotAlvo = (float)Json.Numero(p, "rot");
                v.pose = Json.Texto(p, "pose", "idle");
                v.nivel = Mathf.Clamp((int)Json.Numero(p, "level"), 0, predio != null ? 255 : Nv.Length - 1);
            }
            foreach (var id in visitantes.Keys.Where(k => !vivos.Contains(k)).ToList())
            {
                if (visitantes[id].avatar) Destroy(visitantes[id].avatar);
                visitantes.Remove(id);
            }
        }

        /// <summary>Os outros na casa: suaviza a posição, põe no chão do andar (ou no degrau) e escolhe a animação.</summary>
        void Visitas()
        {
            var k = 1 - Mathf.Exp(-10f * Time.deltaTime);
            var cam = Camera.main;
            foreach (var v in visitantes.Values)
            {
                var gap = (v.alvo - v.pos).magnitude;
                v.pos = gap > 3f ? v.alvo : Vector2.Lerp(v.pos, v.alvo, k);
                v.rot = Mathf.LerpAngle(v.rot * Mathf.Rad2Deg, v.rotAlvo * Mathf.Rad2Deg, k) * Mathf.Deg2Rad;
                if (!v.avatar)
                {
                    if (!v.carregando) StartCoroutine(CriarVisitante(v));
                    continue;
                }
                var aparece = Aparece(v);
                if (v.avatar.activeSelf != aparece)
                {
                    v.avatar.SetActive(aparece);
                    v.clipe = null; // a animação recomeça quando ele volta a aparecer
                }
                if (!aparece) continue;
                var nivel = predio != null ? 0 : v.nivel;
                // O chão: o do andar, ou o degrau da escada (o raio de cima do andar para baixo).
                var y = Nv[nivel];
                if (v.pose != "sit")
                {
                    var de = Mundo(v.pos.x, Nv[nivel] + 1.2f, v.pos.y);
                    if (Physics.Raycast(de, Vector3.down, out var hit, 2.4f * Esc, ~0, QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(raiz))
                        y = raiz.InverseTransformPoint(hit.point).y;
                }
                v.avatar.transform.SetPositionAndRotation(Mundo(v.pos.x, y, v.pos.y), Quaternion.Euler(0, Giro - v.rot * Mathf.Rad2Deg, 0));
                var clipe = v.pose == "sit" ? "Sitting_Idle_Loop" : v.pose == "run" ? "Jog_Fwd_Loop" : v.pose == "walk" || gap > 0.15f ? "Walk_Loop" : "Idle_Loop";
                if (v.anim != null && v.clipe != clipe && v.anim[clipe] != null)
                {
                    v.anim.CrossFade(clipe, 0.25f);
                    v.clipe = clipe;
                }
                v.rotulo.text = v.nome;
                if (cam) v.rotulo.transform.rotation = Quaternion.LookRotation(v.rotulo.transform.position - cam.transform.position);
            }
        }

        IEnumerator CriarVisitante(Visitante v)
        {
            v.carregando = true;
            if (gltfAvatar == null && !carregandoAvatar)
            {
                carregandoAvatar = true;
                var url = System.IO.Path.Combine(Application.streamingAssetsPath, avatarGlb);
                var g = new GLTFast.GltfImport();
                var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
                while (!tarefa.IsCompleted) yield return null;
                if (tarefa.Result) gltfAvatar = g;
                else Debug.LogWarning($"[Casa] o avatar dos visitantes não carregou ({url}).");
                carregandoAvatar = false;
            }
            while (carregandoAvatar) yield return null;
            if (gltfAvatar == null || !visitantes.ContainsValue(v) || !raiz) { v.carregando = false; yield break; }
            var go = new GameObject($"Visitante {v.nome}");
            go.transform.SetParent(raiz, true);
            go.transform.localScale = Vector3.one / Esc; // o avatar no tamanho de verdade, dentro da casa escalada
            var inst = gltfAvatar.InstantiateMainSceneAsync(go.transform);
            while (!inst.IsCompleted) yield return null;
            v.carregando = false;
            if (!visitantes.ContainsValue(v)) { Destroy(go); yield break; }
            v.avatar = go;
            v.anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(go.GetComponentInChildren<Animation>());
            if (v.anim != null) foreach (AnimationState s in v.anim) s.wrapMode = WrapMode.Loop;
            var nome = new GameObject("Nome");
            nome.transform.SetParent(go.transform, false);
            nome.transform.localPosition = new Vector3(0, 2.1f, 0);
            v.rotulo = nome.AddComponent<TextMesh>();
            v.rotulo.anchor = TextAnchor.LowerCenter;
            v.rotulo.alignment = TextAlignment.Center;
            v.rotulo.characterSize = 0.02f;
            v.rotulo.fontSize = 64;
            v.rotulo.fontStyle = FontStyle.Bold;
            v.rotulo.color = new Color(1f, 0.9f, 0.54f);
        }

        void Usar(Ponto p)
        {
            switch (p.acao)
            {
                case "sair":
                    if (p.saida != null)
                    {
                        portaFora = JuntoDaPorta(p.saida, 1, 1.2f);
                        yawFora = YawDe(p.saida.Rumo(0, 1));
                    }
                    Sair();
                    return;
                case "elevador":
                    abrirElevador = true;
                    tempoAberto = 0;
                    return;
                case "unidade":
                case "porta":
                    if (p.acao == "unidade" && !PodeAbrir(p.unidade)) return;
                    // A porta não fecha com o avatar no vão.
                    if (p.porta.aberta && Vector3.Distance(streetView.jogador.transform.position, p.porta.pivo.position) < 1.1f * Esc && NoVao(p.porta))
                    {
                        Avisar("Saia do vão para fechar a porta.");
                        return;
                    }
                    p.porta.aberta = !p.porta.aberta;
                    return;
                case "sentar":
                    Sentar(p);
                    return;
            }
            uso = p;
            if (Sessao.Atual && Sessao.Atual.Logado)
            {
                if (M != null) { M.Mensagem = null; StartCoroutine(M.Atualizar(Sessao.Atual)); }
                if (Me != null) { Me.Mensagem = null; StartCoroutine(Me.Atualizar(Sessao.Atual)); }
            }
        }

        bool NoVao(Porta p)
        {
            var folha = p.pivo.GetComponentInChildren<Collider>();
            if (!folha) return false;
            var b = folha.bounds;
            b.Expand(0.4f);
            return b.Contains(streetView.jogador.transform.position + Vector3.up * 0.9f);
        }

        void Sentar(Ponto p)
        {
            var j = streetView.jogador;
            sentado = p;
            j.Preso = true;
            Teleportar(j, Mundo(p.assento.x, Nv[p.nivel], p.assento.y));
            // Rumo do modelo (fx, fz) → yaw do Unity (o x troca de sinal).
            j.transform.rotation = Quaternion.Euler(0, YawDe(p.face), 0);
            j.Tocar("Sitting_Idle_Loop", false, 0.3f);
        }

        void Levantar()
        {
            if (sentado == null) return;
            var j = streetView ? streetView.jogador : null;
            var p = sentado;
            sentado = null;
            if (!j) return;
            Teleportar(j, Mundo(p.xz.x, Nv[p.nivel] + 0.05f, p.xz.y));
            j.transform.rotation = Quaternion.Euler(0, j.transform.eulerAngles.y, 0);
            j.Preso = false;
            j.Tocar("Idle_Loop");
        }

        IEnumerator Dormir(int horas)
        {
            var m = M;
            if (m == null) yield break;
            emCena = true;
            PainelAberto = true;
            uso = null;
            var j = streetView.jogador;
            j.Preso = true;
            for (var t = 0f; t < 1; t += Time.deltaTime / 0.8f) { escuro = t; yield return null; }
            escuro = 1;
            yield return m.Dormir(Sessao.Atual, horas);
            legenda = m.Dormindo ? $"Dormindo até {m.DormindoAte?.ToLocalTime():HH:mm}\n{m.Mensagem}" : m.Mensagem;
            yield return new WaitForSeconds(2.6f);
            legenda = null;
            for (var t = 1f; t > 0; t -= Time.deltaTime / 0.8f) { escuro = t; yield return null; }
            escuro = 0;
            j.Preso = false;
            PainelAberto = false;
            emCena = false;
            cena = null;
        }

        void OnDisable()
        {
            if (cena != null) StopCoroutine(cena);
            escuro = 0;
            emCena = false;
        }

        void Avisar(string texto, float segundos = 3f)
        {
            aviso = texto;
            avisoAte = Time.time + segundos;
        }

        // ------------------------------------------------------------ a montagem

        Material Cor(string nome, Color cor, float suave = 0.2f, float metal = 0f, Color? brilho = null, float alfa = 1f)
        {
            if (cores.TryGetValue(nome, out var pronto)) return pronto;
            var m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Casa " + nome;
            cor.a = alfa;
            m.SetColor("_BaseColor", cor);
            m.color = cor;
            m.SetFloat("_Smoothness", suave);
            m.SetFloat("_Metallic", metal);
            if (brilho.HasValue)
            {
                m.SetColor("_EmissionColor", brilho.Value);
                m.EnableKeyword("_EMISSION");
            }
            if (alfa < 1f)
            {
                // Transparente (URP): mistura alfa, sem escrever a profundidade.
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            cores[nome] = m;
            return m;
        }

        Material Mt(string n) => n switch
        {
            "parede" => Cor(n, new Color(0.95f, 0.93f, 0.91f), 0.05f),
            "forro" => Cor(n, new Color(0.98f, 0.98f, 0.97f), 0f),
            "assoalho" => Cor(n, new Color(0.66f, 0.47f, 0.31f), 0.35f),
            "piso" => Cor(n, new Color(0.91f, 0.9f, 0.88f), 0.5f),
            "cimento" => Cor(n, new Color(0.66f, 0.65f, 0.63f), 0.15f),
            "vidro" => Cor(n, new Color(0.75f, 0.85f, 0.9f), 0.95f, 0.1f, null, 0.28f),
            "caixilho" => Cor(n, new Color(0.17f, 0.17f, 0.17f), 0.5f, 0.4f),
            "porta" => Cor(n, new Color(0.54f, 0.35f, 0.2f), 0.45f),
            "escura" => Cor(n, new Color(0.36f, 0.24f, 0.15f), 0.4f),
            "clara" => Cor(n, new Color(0.78f, 0.65f, 0.49f), 0.4f),
            "branco" => Cor(n, new Color(0.96f, 0.96f, 0.95f), 0.6f),
            "cinza" => Cor(n, new Color(0.56f, 0.58f, 0.6f), 0f),
            "bege" => Cor(n, new Color(0.85f, 0.8f, 0.7f), 0f),
            "verde" => Cor(n, new Color(0.31f, 0.48f, 0.29f), 0f),
            "azul" => Cor(n, new Color(0.29f, 0.4f, 0.52f), 0f),
            "linho" => Cor(n, new Color(0.95f, 0.93f, 0.89f), 0f),
            "tapete" => Cor(n, new Color(0.73f, 0.65f, 0.55f), 0f),
            "metal" => Cor(n, new Color(0.6f, 0.63f, 0.66f), 0.65f, 0.8f),
            "preto" => Cor(n, new Color(0.11f, 0.12f, 0.13f), 0.6f),
            "tela" => Cor(n, new Color(0.05f, 0.07f, 0.09f), 0.8f, 0f, new Color(0.06f, 0.14f, 0.23f)),
            "aco" => Cor(n, new Color(0.79f, 0.81f, 0.83f), 0.7f, 0.7f),
            "folha" => Cor(n, new Color(0.25f, 0.49f, 0.23f), 0.1f),
            "vaso" => Cor(n, new Color(0.71f, 0.4f, 0.24f), 0.1f),
            "luz" => Cor(n, new Color(1f, 0.95f, 0.84f), 0.3f, 0f, new Color(1f, 0.89f, 0.66f) * 1.2f),
            "portao" => Cor(n, new Color(0.42f, 0.44f, 0.45f), 0.4f, 0.3f),
            "vermelho" => Cor(n, new Color(0.72f, 0.23f, 0.2f), 0.5f),
            "laranja" => Cor(n, new Color(0.85f, 0.51f, 0.17f), 0.3f),
            "arte0" => Cor(n, new Color(0.24f, 0.44f, 0.56f), 0.3f),
            "arte1" => Cor(n, new Color(0.79f, 0.47f, 0.24f), 0.3f),
            "arte2" => Cor(n, new Color(0.49f, 0.6f, 0.39f), 0.3f),
            _ => Cor(n, new Color(0.6f, 0.31f, 0.42f), 0.3f),
        };

        Transform[] andares;

        /// <summary>
        /// Uma caixa de w × h × d com a base em y (acima do chão do andar), no ponto (x, z) do modelo. `colisor`: segura o
        /// avatar. `rot`: o giro do modelo (radianos, como na web).
        /// </summary>
        GameObject Caixa(int l, float w, float h, float d, float x, float y, float z, string mat, bool colisor = false, float rot = 0f, Transform pai = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = mat;
            go.transform.SetParent(pai ? pai : andares[l], false);
            go.transform.localPosition = pai ? new Vector3(-x, y + h / 2, z) : new Vector3(-x, Niveis[l] + y + h / 2, z);
            go.transform.localRotation = Quaternion.Euler(0, -rot * Mathf.Rad2Deg, 0);
            go.transform.localScale = new Vector3(w, h, d);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Mt(mat);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!colisor) Destroy(go.GetComponent<Collider>());
            return go;
        }

        GameObject Cilindro(int l, float raio, float h, float x, float y, float z, string mat, bool colisor = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = mat;
            go.transform.SetParent(andares[l], false);
            go.transform.localPosition = new Vector3(-x, Niveis[l] + y + h / 2, z);
            go.transform.localScale = new Vector3(raio * 2, h / 2, raio * 2);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Mt(mat);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!colisor) Destroy(go.GetComponent<Collider>());
            return go;
        }

        GameObject Esfera(int l, float raio, float x, float y, float z, string mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = mat;
            go.transform.SetParent(andares[l], false);
            go.transform.localPosition = new Vector3(-x, Niveis[l] + y, z);
            go.transform.localScale = Vector3.one * raio * 2;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mt(mat);
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Um grupo (sofá, poltrona, cadeira, vaso, pia) no ponto do modelo, girado como na web.</summary>
        Transform Grupo(int l, float x, float z, float rot)
        {
            var g = new GameObject("móvel").transform;
            g.SetParent(andares[l], false);
            g.localPosition = new Vector3(-x, Niveis[l], z);
            g.localRotation = Quaternion.Euler(0, -rot * Mathf.Rad2Deg, 0);
            return g;
        }

        void Montar()
        {
            raiz = new GameObject("Casa T1 (por dentro)").transform;
            raiz.SetParent(transform, false);
            raiz.position = Origem;
            raiz.localScale = Vector3.one * Escala;
            andares = new Transform[3];
            for (var l = 0; l < 3; l++)
            {
                andares[l] = new GameObject($"Andar {l}").transform;
                andares[l].SetParent(raiz, false);
            }

            // ---- Lajes: o piso em cima e o forro embaixo; o vão da escada fica aberto. ----
            for (var l = 0; l < 3; l++)
                foreach (var r in Pisos[l])
                    foreach (var p in Menos(r, Vaos[l]))
                        Caixa(l, p[2] - p[0], 0.06f, p[3] - p[1], (p[0] + p[2]) / 2, -0.06f, (p[1] + p[3]) / 2, "assoalho", true);
            // O forro do último andar (o telhado) e o chão por baixo do térreo (a terra, para nada cair).
            foreach (var r in Pisos[2]) Caixa(2, r[2] - r[0], 0.05f, r[3] - r[1], (r[0] + r[2]) / 2, Forros[2] - Niveis[2], (r[1] + r[3]) / 2, "forro", true);
            Caixa(0, 7.5f, 0.3f, 9.6f, 0.06f, -0.4f, -1.1f, "cimento", true);
            // Os pisos da garagem, do lavabo, da cozinha e do banheiro.
            Caixa(0, 2.43f, 0.004f, 8.6f, 2.465f, 0, -1.45f, "cimento");
            Caixa(0, 1.95f, 0.004f, 3.2f, 0.275f, 0, -4.15f, "piso");
            Caixa(1, 2.05f, 0.004f, 4.6f, 2.275f, 0, -3.3f, "piso");
            Caixa(2, 1.0f, 0.004f, 3.15f, -0.2f, 0, -0.625f, "piso");

            // ---- Paredes, portas e janelas. ----
            for (var l = 0; l < 3; l++)
                foreach (var w in Paredes[l])
                    ParedeCom(l, w);

            // ---- A escada: 14 degraus maciços por lance. ----
            foreach (var s in Escadas)
            {
                const int n = 14;
                float yA = Niveis[s.de], yB = Niveis[s.para], corrida = (s.z1 - s.z0) / n;
                for (var i = 0; i < n; i++)
                {
                    var topo = (i + 1f) / n * (yB - yA);
                    Caixa(s.de, s.x1 - s.x0, topo, Mathf.Abs(corrida), (s.x0 + s.x1) / 2, 0, s.z0 + corrida * (i + 0.5f), "clara", true);
                }
            }

            Moveis();

            // ---- A luz: uma luminária no forro de cada cômodo. ----
            var lampadas = new (int l, float x, float z)[]
            {
                (0, -2.2f, 1.1f), (0, -2.2f, -3.5f), (0, -0.2f, 1.9f), (0, 0.3f, -4.2f), (0, 2.4f, -1.5f),
                (1, -2.3f, 1.2f), (1, -2.2f, -3.4f), (1, 0.25f, 1.9f), (1, 0.25f, -4.2f), (1, 2.4f, -3.6f),
                (2, -1.9f, -0.2f), (2, -1.9f, -3.8f), (2, -0.2f, -0.3f), (2, 0.25f, 1.9f), (2, 1.95f, 0.4f),
            };
            foreach (var (l, x, z) in lampadas) Lampada(l, x, z, Forros[l] - Niveis[l], 4.2f, 2.2f);

            // ---- Pontos de uso (E). ----
            Uso(1, 2.4f, -1.9f, "comer", "Abrir a geladeira");
            Uso(1, 2.4f, -4.6f, "cozinhar", "Usar o fogão");
            Uso(2, -1.45f, 0.95f, "dormir", "Deitar na cama de casal", 8);
            Uso(2, -1.45f, -1.35f, "dormir", "Deitar na cama de casal", 8);
            Uso(2, 1.66f, 0.8f, "dormir", "Deitar na cama de solteiro", 4);
            Uso(2, -0.15f, -1.65f, "higiene", "Usar o banheiro");
            Uso(2, -0.05f, -0.05f, "higiene", "Usar a pia");
            Uso(0, -0.2f, -4.95f, "higiene", "Usar o lavabo");
            Uso(0, Entrada.x, Entrada.y + 0.15f, "sair", "Sair da casa");
            Assento(0, -3.08f, 0.7f, 1, 0, -2.45f, 0.45f, "Sentar no sofá");
            Assento(0, -3.08f, 1.7f, 1, 0, -2.45f, 1.95f, "Sentar no sofá");
            Assento(0, -2.6f, -0.7f, 0, 1, -2.6f, -0.05f, "Sentar no sofá");
            Assento(0, -1.8f, -0.7f, 0, 1, -1.8f, -0.05f, "Sentar no sofá");
            Assento(0, -2.55f, -3.2f, -1, 0, -2.5f, -2.45f, "Sentar na poltrona");
            Assento(1, -1.82f, 0.95f, -1, 0, -1.75f, 0.25f, "Sentar no sofá");
            Assento(1, -1.82f, 1.85f, -1, 0, -1.75f, 2.55f, "Sentar no sofá");
            Assento(1, -2.4f, -0.6f, Mathf.Sin(0.3f), Mathf.Cos(0.3f), -2.2f, 0.05f, "Sentar na poltrona");
            foreach (var z in new[] { 0.2f, 0.7f, 1.2f })
            {
                Assento(1, 1.72f, z, 1, 0, 1.6f, z, "Sentar à mesa");
                Assento(1, 2.88f, z, -1, 0, 2.97f, z, "Sentar à mesa");
            }
            Assento(2, 2.0f, -1.4f, 0, -1, 1.8f, -0.9f, "Sentar na cadeira");

            raiz.gameObject.SetActive(false);
        }

        /// <summary>A luminária no forro (a `alto` do chão do andar) e a luz dela.</summary>
        void Lampada(int l, float x, float z, float alto, float alcance, float forca)
        {
            Cilindro(l, 0.16f, 0.03f, x, alto - 0.03f, z, "luz");
            var luz = new GameObject("Luz").AddComponent<Light>();
            luz.transform.SetParent(andares[l], false);
            luz.transform.localPosition = new Vector3(-x, Niveis[l] + alto - 0.25f, z);
            luz.type = LightType.Point;
            luz.range = alcance * Escala;
            luz.intensity = forca;
            luz.color = new Color(1f, 0.93f, 0.83f);
            luz.shadows = LightShadows.None;
        }

        void Uso(int l, float x, float z, string acao, string rotulo, int horas = 0) =>
            pontos.Add(new Ponto { nivel = l, xz = new Vector2(x, z), acao = acao, rotulo = () => rotulo, horas = horas });

        void Assento(int l, float sx, float sz, float fx, float fz, float ax, float az, string rotulo) =>
            pontos.Add(new Ponto { nivel = l, xz = new Vector2(ax, az), acao = "sentar", rotulo = () => rotulo, assento = new Vector2(sx, sz), face = new Vector2(fx, fz) });

        /// <summary>Um retângulo menos os vãos (até um vão por retângulo, o caso da planta).</summary>
        static IEnumerable<float[]> Menos(float[] r, float[][] vaos)
        {
            foreach (var h in vaos)
            {
                if (h[0] >= r[2] || h[2] <= r[0] || h[1] >= r[3] || h[3] <= r[1]) continue;
                var partes = new[]
                {
                    new[] { r[0], r[1], h[0], r[3] }, new[] { h[2], r[1], r[2], r[3] },
                    new[] { Mathf.Max(r[0], h[0]), r[1], Mathf.Min(r[2], h[2]), h[1] }, new[] { Mathf.Max(r[0], h[0]), h[3], Mathf.Min(r[2], h[2]), r[3] },
                };
                return partes.Where(p => p[2] - p[0] > 0.01f && p[3] - p[1] > 0.01f).ToList();
            }
            return new[] { r };
        }

        void ParedeCom(int l, ParedeDef w)
        {
            var H = Forros[l] - Niveis[l];
            var aoLongoX = Mathf.Approximately(w.a.y, w.b.y);
            float s = aoLongoX ? w.a.x : w.a.y, e = aoLongoX ? w.b.x : w.b.y, fixo = aoLongoX ? w.a.y : w.a.x;
            // Um pedaço de parede de `a` até `b` (no eixo), de y0 a y1.
            void Pedaco(float a, float b, float y0, float y1, string mat = "parede", bool colisor = true, float esp = Parede)
            {
                if (b - a < 0.01f || y1 - y0 < 0.01f) return;
                float comp = b - a, meio = (a + b) / 2;
                if (aoLongoX) Caixa(l, comp, y1 - y0, esp, meio, y0, fixo, mat, colisor);
                else Caixa(l, esp, y1 - y0, comp, fixo, y0, meio, mat, colisor);
            }
            if (w.h > 0)
            {
                // Corrimão: a mureta de vidro (segura o avatar) com a borda de madeira.
                Pedaco(s, e, 0, w.h - 0.05f, "vidro", true, 0.03f);
                Pedaco(s, e, w.h - 0.05f, w.h, "escura", false, 0.08f);
                return;
            }
            var at = s;
            foreach (var op in w.vaos.OrderBy(v => v.a))
            {
                float a = s + op.a, b = s + op.b;
                Pedaco(at, a, 0, H);
                switch (op.tipo)
                {
                    case 'd':
                        Pedaco(a, b, 2.0f, H); // a verga
                        Folha(l, aoLongoX, fixo, a, b);
                        break;
                    case 'w':
                        Pedaco(a, b, 0, op.y0);
                        Pedaco(a, b, op.y1, H);
                        Pedaco(a, b, op.y0, op.y1, "vidro", true, 0.02f);
                        Pedaco(a, b, op.y0 - 0.02f, op.y0 + 0.02f, "caixilho", false, Parede + 0.02f);
                        break;
                    case 'f':
                        // A porta da frente, de madeira, fechada (para sair, o E perto dela).
                        Pedaco(a, b, 2.0f, H);
                        Pedaco(a, b, 0, 2.0f, "porta", true, 0.06f);
                        break;
                    case 'e':
                        Pedaco(a, b, 2.0f, H);
                        break;
                    case 'v':
                        // A porta de vidro do prédio, fechada (para sair, o E perto dela).
                        Pedaco(a, b, 2.05f, H);
                        Pedaco(a, b, 0, 2.05f, "vidro", true, 0.03f);
                        Pedaco((a + b) / 2 - 0.03f, (a + b) / 2 + 0.03f, 0, 2.05f, "caixilho", false, 0.05f);
                        foreach (var lado in new[] { -0.12f, 0.12f }) Pedaco((a + b) / 2 + lado - 0.012f, (a + b) / 2 + lado + 0.012f, 0.75f, 1.35f, "metal", false, 0.12f);
                        break;
                    case 'g':
                        // O portão da garagem: lâminas fechadas.
                        Pedaco(a, b, 2.05f, H);
                        for (var k = 0; k < 8; k++) Pedaco(a, b, k * 0.256f, k * 0.256f + 0.25f, "portao", true, 0.05f);
                        break;
                }
                at = b;
            }
            Pedaco(at, e, 0, H);
        }

        /// <summary>A folha da porta de dentro: gira na dobradiça (no começo do vão), fechada no início.</summary>
        void Folha(int l, bool aoLongoX, float fixo, float a, float b)
        {
            var comp = b - a;
            var pivo = new GameObject("Porta").transform;
            pivo.SetParent(andares[l], false);
            pivo.localPosition = new Vector3(-(aoLongoX ? a : fixo), Niveis[l], aoLongoX ? fixo : a);
            var folha = aoLongoX
                ? Caixa(l, comp - 0.02f, 1.98f, 0.04f, comp / 2, 0, 0, "porta", true, 0, pivo)
                : Caixa(l, 0.04f, 1.98f, comp - 0.02f, 0, 0, comp / 2, "porta", true, 0, pivo);
            folha.name = "Folha da porta";
            var p = new Porta { pivo = pivo, giro = (aoLongoX ? 90f : -90f) };
            portas.Add(p);
            var meio = (a + b) / 2;
            foreach (var lado in new[] { -1f, 1f })
                pontos.Add(new Ponto
                {
                    nivel = l,
                    xz = aoLongoX ? new Vector2(meio, fixo + lado * 0.45f) : new Vector2(fixo + lado * 0.45f, meio),
                    acao = "porta",
                    porta = p,
                    rotulo = () => p.aberta ? "Fechar a porta" : "Abrir a porta",
                });
        }

        // ------------------------------------------------------------ os móveis (os da web)

        void Moveis()
        {
            // ---- Térreo. Sala de estar. ----
            Caixa(0, 2.0f, 0.005f, 1.6f, -2.25f, 0, 1.1f, "tapete");
            Sofa(0, -3.15f, 1.2f, Mathf.PI / 2, 2.0f, "cinza");
            Sofa(0, -2.2f, -0.75f, 0, 1.6f, "bege");
            Caixa(0, 0.9f, 0.38f, 0.55f, -2.25f, 0, 1.1f, "clara", true);
            Planta(0, -3.25f, 3.25f, 0.9f);
            Planta(0, -1.0f, 3.25f, 0.7f);
            Planta(0, -1.0f, -5.4f, 0.8f);
            Luminaria(0, -3.25f, -0.4f);
            Quadro(0, 'x', -3.5f, 1.4f, 1.2f, 1.0f, 0.7f, 0);
            Quadro(0, 'x', -3.5f, 1.5f, 2.3f, 0.5f, 0.5f, 1);
            Estante(0, 'x', -3.4f, -3.5f, 2.0f, 1.9f);
            Poltrona(0, -2.5f, -3.2f, -Mathf.PI / 2, "azul");
            Caixa(0, 0.4f, 0.5f, 0.4f, -2.55f, 0, -4.1f, "escura", true);
            // Entrada.
            Caixa(0, 0.7f, 0.005f, 0.5f, -0.35f, 0, 2.5f, "escura");
            Caixa(0, 0.8f, 0.45f, 0.32f, 0.72f, 0, 2.62f, "clara", true);
            Planta(0, 1.05f, 1.15f, 0.6f);
            Quadro(0, 'z', 2.78f, 1.4f, 0.72f, 0.6f, 0.4f, 2);
            // Lavabo.
            Vaso(0, 0.85f, -5.35f, 0);
            Pia(0, -0.2f, -5.5f, 0);
            // Garagem.
            Bicicleta(0, 1.75f, -0.6f);
            Prateleiras(0, 3.42f, -2.2f);
            Caixa(0, 1.5f, 0.9f, 0.55f, 2.55f, 0, -5.4f, "escura", true);
            Caixa(0, 1.6f, 0.9f, 0.03f, 2.55f, 1.15f, -5.7f, "clara");
            for (var k = 0; k < 6; k++) Caixa(0, 0.05f, 0.3f + (k % 3) * 0.1f, 0.04f, 1.95f + k * 0.22f, 1.4f, -5.66f, k % 2 == 1 ? "vermelho" : "metal");
            Caixa(0, 0.5f, 0.35f, 0.4f, 3.3f, 0, 1.9f, "laranja", true);
            Caixa(0, 0.5f, 0.35f, 0.4f, 3.3f, 0.35f, 1.9f, "laranja");

            // ---- 1º andar. Sala de TV. ----
            Caixa(1, 1.8f, 0.005f, 1.5f, -2.55f, 0, 1.4f, "tapete");
            Caixa(1, 0.45f, 0.5f, 1.7f, -3.3f, 0, 1.4f, "escura", true);
            Caixa(1, 0.06f, 0.75f, 1.35f, -3.3f, 0.55f, 1.4f, "preto");
            Caixa(1, 0.065f, 0.7f, 1.28f, -3.29f, 0.575f, 1.4f, "tela");
            Sofa(1, -1.75f, 1.4f, -Mathf.PI / 2, 1.8f, "cinza");
            Caixa(1, 0.4f, 0.35f, 0.9f, -2.6f, 0, 1.4f, "clara", true);
            Poltrona(1, -2.4f, -0.6f, 0.3f, "verde");
            Estante(1, 'x', -3.4f, -2.5f, 2.0f, 1.85f);
            Estante(1, 'z', -5.42f, -2.2f, 1.5f, 1.85f);
            Planta(1, -3.25f, 3.25f, 0.8f);
            Luminaria(1, -1.1f, -0.2f);
            // Hall e patamar.
            Caixa(1, 1.3f, 0.75f, 0.38f, 0.25f, 0, 2.6f, "escura", true);
            Quadro(1, 'z', 2.78f, 1.6f, 0.25f, 0.9f, 0.55f, 3);
            Planta(1, 1.0f, -5.3f, 0.7f);
            Quadro(1, 'z', -5.55f, 1.5f, 0.25f, 0.8f, 0.5f, 0);
            // Cozinha: a bancada com o cooktop, a pia, os armários e a geladeira.
            Caixa(1, 0.6f, 0.9f, 3.1f, 3.0f, 0, -3.95f, "branco", true);
            Caixa(1, 0.62f, 0.04f, 3.12f, 3.0f, 0.9f, -3.95f, "preto");
            Caixa(1, 0.35f, 0.6f, 3.1f, 3.12f, 1.3f, -3.95f, "branco");
            Caixa(1, 0.5f, 0.02f, 0.5f, 3.0f, 0.94f, -4.6f, "preto");
            foreach (var dz in new[] { -0.12f, 0.12f })
                foreach (var dx in new[] { -0.12f, 0.12f })
                    Cilindro(1, 0.07f, 0.01f, 3.0f + dx, 0.95f, -4.6f + dz, "metal");
            Caixa(1, 0.02f, 0.55f, 0.55f, 2.69f, 0.15f, -4.6f, "preto");
            Caixa(1, 0.45f, 0.02f, 0.6f, 3.0f, 0.92f, -3.4f, "aco");
            Caixa(1, 0.7f, 1.9f, 0.7f, 2.95f, 0, -1.9f, "aco", true);
            Caixa(1, 0.02f, 0.5f, 0.03f, 2.59f, 1.1f, -1.7f, "preto");
            // A mesa de jantar e as cadeiras.
            Caixa(1, 0.75f, 0.05f, 1.5f, 2.3f, 0.72f, 0.7f, "clara", true);
            foreach (var (dx, dz) in new[] { (-0.3f, -0.65f), (0.3f, -0.65f), (-0.3f, 0.65f), (0.3f, 0.65f) }) Cilindro(1, 0.03f, 0.72f, 2.3f + dx, 0, 0.7f + dz, "escura");
            Caixa(1, 0.6f, 0.7f, 1.4f, 2.3f, 0, 0.7f, "escura", true).GetComponent<MeshRenderer>().enabled = false; // segura o avatar embaixo da mesa
            foreach (var dz in new[] { -0.45f, 0.05f, 0.55f })
            {
                Cadeira(1, 1.72f, 0.7f + dz - 0.05f, Mathf.PI / 2, "escura");
                Cadeira(1, 2.88f, 0.7f + dz - 0.05f, -Mathf.PI / 2, "escura");
            }
            Caixa(1, 0.01f, 0.55f, 0.01f, 2.3f, Forros[1] - Niveis[1] - 0.55f, 0.7f, "preto");
            Esfera(1, 0.16f, 2.3f, Forros[1] - Niveis[1] - 0.62f, 0.7f, "luz");
            Planta(1, 3.05f, 2.6f, 0.6f);

            // ---- 2º andar. Suíte. ----
            Cama(2, -2.15f, -0.2f, 1.6f, "bege", 0, 1.7f);
            Caixa(2, 0.4f, 0.5f, 0.4f, -2.85f, 0, -1.25f, "escura", true);
            Caixa(2, 0.4f, 0.5f, 0.4f, -2.85f, 0, 0.85f, "escura", true);
            Esfera(2, 0.1f, -2.85f, 0.62f, -1.25f, "luz");
            Esfera(2, 0.1f, -2.85f, 0.62f, 0.85f, "luz");
            Caixa(2, 1.8f, 1.8f, 0.6f, -1.95f, 0, -4.95f, "clara", true);
            Caixa(2, 0.01f, 1.7f, 0.02f, -1.95f, 0.05f, -4.64f, "escura");
            Caixa(2, 2.0f, 0.005f, 1.4f, -1.9f, 0, 1.6f, "tapete");
            Quadro(2, 'x', -3.0f, 1.6f, -0.2f, 1.2f, 0.45f, 1);
            Planta(2, -2.8f, 2.55f, 0.7f);
            Caixa(2, 0.45f, 0.8f, 1.0f, -2.8f, 0, -3.2f, "branco", true);
            // Banheiro: o box de vidro, o chuveiro, o vaso e a pia.
            Caixa(2, 0.45f, 1.7f, 0.02f, -0.425f, 0.03f, -1.3f, "vidro");
            Caixa(2, 0.95f, 0.03f, 0.9f, -0.2f, 0, -1.75f, "branco");
            Cilindro(2, 0.08f, 0.02f, -0.2f, 1.65f, -1.75f, "aco");
            Vaso(2, -0.45f, -0.75f, Mathf.PI / 2);
            Pia(2, -0.48f, -0.05f, Mathf.PI / 2);
            // Escritório.
            Caixa(2, 1.0f, 0.04f, 0.55f, 2.0f, 0.72f, -1.85f, "clara", true);
            Caixa(2, 0.04f, 0.72f, 0.5f, 1.52f, 0, -1.85f, "preto", true);
            Caixa(2, 0.04f, 0.72f, 0.5f, 2.48f, 0, -1.85f, "preto", true);
            Caixa(2, 0.5f, 0.3f, 0.04f, 2.0f, 0.76f, -2.0f, "tela");
            Cadeira(2, 2.0f, -1.35f, Mathf.PI, "preto");
            Cama(2, 2.23f, 0.8f, 0.75f, "azul", Mathf.PI / 2, 2.0f);
            Estante(2, 'x', 2.5f, -0.9f, 0.8f, 1.6f, true);
            Planta(2, 1.45f, 2.6f, 0.5f);
        }

        void Sofa(int l, float x, float z, float rot, float comp, string mat)
        {
            var g = Grupo(l, x, z, rot);
            Caixa(l, comp, 0.42f, 0.78f, 0, 0, 0, mat, true, 0, g);
            Caixa(l, comp, 0.42f, 0.18f, 0, 0.42f, -0.3f, mat, true, 0, g);
            Caixa(l, 0.16f, 0.22f, 0.78f, -comp / 2 + 0.08f, 0.42f, 0, mat, false, 0, g);
            Caixa(l, 0.16f, 0.22f, 0.78f, comp / 2 - 0.08f, 0.42f, 0, mat, false, 0, g);
            for (var i = 0; i < 2; i++) Caixa(l, 0.38f, 0.3f, 0.1f, (i - 0.5f) * comp * 0.5f, 0.45f, -0.18f, "linho", false, 0, g);
        }

        void Poltrona(int l, float x, float z, float rot, string mat)
        {
            var g = Grupo(l, x, z, rot);
            Caixa(l, 0.75f, 0.42f, 0.75f, 0, 0, 0, mat, true, 0, g);
            Caixa(l, 0.75f, 0.45f, 0.16f, 0, 0.42f, -0.3f, mat, false, 0, g);
            Caixa(l, 0.14f, 0.2f, 0.75f, -0.3f, 0.42f, 0, mat, false, 0, g);
            Caixa(l, 0.14f, 0.2f, 0.75f, 0.3f, 0.42f, 0, mat, false, 0, g);
        }

        void Cadeira(int l, float x, float z, float rot, string mat)
        {
            var g = Grupo(l, x, z, rot);
            Caixa(l, 0.4f, 0.05f, 0.4f, 0, 0.425f, 0, mat, false, 0, g);
            Caixa(l, 0.4f, 0.45f, 0.04f, 0, 0.475f, -0.18f, mat, false, 0, g);
            foreach (var (dx, dz) in new[] { (-0.17f, -0.17f), (0.17f, -0.17f), (-0.17f, 0.17f), (0.17f, 0.17f) })
                Caixa(l, 0.03f, 0.45f, 0.03f, dx, 0, dz, mat, false, 0, g);
        }

        /// <summary>A cama: a cabeceira no −x (rot 0) ou no +z (rot π/2); `comp` de comprimento.</summary>
        void Cama(int l, float x, float z, float largura, string mat, float rot, float comp)
        {
            var deitada = rot != 0;
            float ax = deitada ? largura : comp, az = deitada ? comp : largura;
            float hx = deitada ? 0 : -comp / 2 + 0.04f, hz = deitada ? comp / 2 - 0.04f : 0;
            Caixa(l, ax, 0.3f, az, x, 0, z, "escura", true);
            Caixa(l, ax - 0.05f, 0.2f, az - 0.05f, x, 0.3f, z, "linho");
            Caixa(l, deitada ? ax - 0.05f : comp * 0.6f, 0.04f, deitada ? comp * 0.55f : az - 0.04f, deitada ? x : x + comp * 0.2f, 0.5f, deitada ? z - comp * 0.18f : z, mat);
            Caixa(l, deitada ? largura - 0.2f : 0.4f, 0.12f, deitada ? 0.4f : largura - 0.2f, deitada ? x : x - comp / 2 + 0.3f, 0.5f, deitada ? z + comp / 2 - 0.3f : z, "branco");
            Caixa(l, deitada ? largura : 0.08f, 1.0f, deitada ? 0.08f : largura, x + hx, 0, z + hz, "escura", true);
        }

        void Planta(int l, float x, float z, float h)
        {
            Cilindro(l, 0.17f, 0.32f, x, 0, z, "vaso", true);
            Esfera(l, h * 0.35f, x, 0.32f + h * 0.35f, z, "folha");
            Esfera(l, h * 0.25f, x + 0.08f, 0.32f + h * 0.7f, z - 0.05f, "folha");
        }

        void Luminaria(int l, float x, float z)
        {
            Cilindro(l, 0.14f, 0.03f, x, 0, z, "preto", true);
            Cilindro(l, 0.015f, 1.45f, x, 0.03f, z, "preto");
            Cilindro(l, 0.17f, 0.25f, x, 1.43f, z, "luz");
        }

        /// <summary>O quadro na parede: `eixo` 'x' = parede em x fixo, 'z' = parede em z fixo.</summary>
        void Quadro(int l, char eixo, float fixo, float y, float ao, float w, float h, int k)
        {
            var off = Mathf.Sign(-fixo) * 0.05f;
            var arte = "arte" + (k % 4);
            if (eixo == 'x')
            {
                Caixa(l, 0.04f, h + 0.06f, w + 0.06f, fixo + off, y - h / 2 - 0.03f, ao, "preto");
                Caixa(l, 0.045f, h, w, fixo + off * 1.1f, y - h / 2, ao, arte);
            }
            else
            {
                Caixa(l, w + 0.06f, h + 0.06f, 0.04f, ao, y - h / 2 - 0.03f, fixo + off, "preto");
                Caixa(l, w, h, 0.045f, ao, y - h / 2, fixo + off * 1.1f, arte);
            }
        }

        void Estante(int l, char eixo, float fixo, float ao, float comp, float h, bool fina = false)
        {
            var d = fina ? 0.25f : 0.32f;
            float sx = eixo == 'x' ? d : comp, sz = eixo == 'x' ? comp : d;
            float cx = eixo == 'x' ? fixo : ao, cz = eixo == 'x' ? ao : fixo;
            Caixa(l, sx, h, sz, cx, 0, cz, "escura", true);
            var cores = new[] { "vermelho", "azul", "verde", "bege", "laranja" };
            for (var s = 0; s < 4; s++)
            {
                var y = 0.15f + s * (h / 4.3f);
                for (var i = 0; i < 6; i++)
                {
                    var t = -comp / 2 + 0.15f + i * ((comp - 0.3f) / 6);
                    var bw = 0.06f + (i % 3) * 0.02f;
                    var dentro = fixo < 0 ? 0.01f : -0.01f;
                    if (eixo == 'x') Caixa(l, d + 0.02f, 0.22f + (i % 2) * 0.05f, bw, fixo + dentro, y, ao + t, cores[(i + s) % cores.Length]);
                    else Caixa(l, bw, 0.22f + (i % 2) * 0.05f, d + 0.02f, ao + t, y, fixo + dentro, cores[(i + s) % cores.Length]);
                }
            }
        }

        void Vaso(int l, float x, float z, float rot)
        {
            var g = Grupo(l, x, z, rot);
            Caixa(l, 0.34f, 0.4f, 0.4f, 0, 0, 0.1f, "branco", true, 0, g);
            Caixa(l, 0.4f, 0.4f, 0.15f, 0, 0.3f, -0.13f, "branco", true, 0, g);
        }

        void Pia(int l, float x, float z, float rot)
        {
            var g = Grupo(l, x, z, rot);
            Caixa(l, 0.6f, 0.8f, 0.4f, 0, 0, 0, "clara", true, 0, g);
            Caixa(l, 0.45f, 0.06f, 0.32f, 0, 0.8f, 0, "branco", false, 0, g);
            Caixa(l, 0.5f, 0.6f, 0.02f, 0, 1.1f, -0.19f, "aco", false, 0, g);
        }

        void Bicicleta(int l, float x, float z)
        {
            foreach (var dz in new[] { -0.5f, 0.5f }) Caixa(l, 0.04f, 0.64f, 0.64f, x, 0.01f, z + dz, "preto");
            Caixa(l, 0.04f, 0.04f, 1.0f, x, 0.55f, z, "vermelho");
            Caixa(l, 0.04f, 0.4f, 0.04f, x, 0.35f, z - 0.1f, "vermelho");
            Caixa(l, 0.2f, 0.04f, 0.1f, x, 0.78f, z - 0.1f, "preto");
            Caixa(l, 0.45f, 0.03f, 0.03f, x, 0.85f, z + 0.45f, "preto");
            Caixa(l, 0.4f, 0.9f, 1.7f, x, 0, z, "preto", true).GetComponent<MeshRenderer>().enabled = false;
        }

        void Prateleiras(int l, float x, float z)
        {
            const float comp = 1.8f, d = 0.45f;
            foreach (var dz in new[] { -comp / 2, comp / 2 }) Caixa(l, d, 1.9f, 0.04f, x, 0, z + dz, "metal");
            var cx = new[] { "laranja", "bege", "azul" };
            for (var s = 0; s < 4; s++)
            {
                Caixa(l, d, 0.03f, comp, x, 0.15f + s * 0.55f, z, "metal");
                for (var i = 0; i < 3; i++) Caixa(l, 0.3f, 0.25f, 0.4f, x, 0.18f + s * 0.55f, z - 0.6f + i * 0.6f, cx[(i + s) % 3]);
            }
            Caixa(l, d, 1.9f, comp, x, 0, z, "metal", true).GetComponent<MeshRenderer>().enabled = false;
        }

        // ------------------------------------------------------------ a tela

        GUIStyle sCartao, sBotao, sBotaoCor, sTitulo, sTexto, sAviso, sTecla, sLegenda;
        float esc;

        void Estilos()
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCartao != null && Mathf.Approximately(sTitulo.fontSize, Mathf.RoundToInt(17 * esc))) return;
            var cor = new Color(0.2f, 0.55f, 0.42f);
            sCartao = VisualCelular.Fatia(16, new Color(0.1f, 0.11f, 0.13f, 0.95f));
            sBotao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.1f));
            sBotao.normal.textColor = Color.white;
            sBotao.hover = new GUIStyleState { background = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.2f)).normal.background, textColor = Color.white };
            sBotao.fontSize = Mathf.RoundToInt(13 * esc);
            sBotao.alignment = TextAnchor.MiddleCenter;
            sBotao.border = new RectOffset(10, 10, 10, 10);
            sBotaoCor = new GUIStyle(sBotao) { fontStyle = FontStyle.Bold, normal = { background = VisualCelular.Fatia(10, cor).normal.background, textColor = Color.white } };
            sBotaoCor.hover = new GUIStyleState { background = VisualCelular.Fatia(10, Color.Lerp(cor, Color.white, 0.2f)).normal.background, textColor = Color.white };
            sTitulo = new GUIStyle { fontSize = Mathf.RoundToInt(17 * esc), fontStyle = FontStyle.Bold, normal = { textColor = Color.Lerp(cor, Color.white, 0.55f) }, wordWrap = true };
            sTexto = new GUIStyle { fontSize = Mathf.RoundToInt(13 * esc), normal = { textColor = new Color(0.9f, 0.9f, 0.88f) }, wordWrap = true };
            sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
            sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
            sAviso.fontSize = Mathf.RoundToInt(14 * esc);
            sAviso.fontStyle = FontStyle.Bold;
            sAviso.alignment = TextAnchor.MiddleCenter;
            sAviso.border = new RectOffset(18, 18, 18, 18);
            sTecla = new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(8, new Color(0.1f, 0.12f, 0.16f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(12 * esc), border = new RectOffset(8, 8, 8, 8) };
            sLegenda = new GUIStyle { fontSize = Mathf.RoundToInt(18 * esc), alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = Color.white } };
        }

        void OnGUI()
        {
            if (!Dentro || !streetView || !streetView.Ativo) return;
            Estilos();
            GUI.depth = -5;
            if (Event.current.type == EventType.Repaint) ocupada.Clear();
            if (escuro > 0)
            {
                GUI.color = new Color(0, 0, 0, escuro);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (legenda != null) GUI.Label(new Rect(0, Screen.height / 2f - 60 * esc, Screen.width, 120 * esc), legenda, sLegenda);
                return;
            }
            if (Celular.Aberto) return;
            // O nome da casa e o andar, no alto.
            var topo = new Rect(Screen.width / 2f - 170 * esc, 70 * esc, 340 * esc, 30 * esc);
            GUI.Label(topo, $"{titulo} · {(unidadeAqui != null ? unidadeAqui.Nome : NomeAndar(Andar))}", new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(15, new Color(0.2f, 0.45f, 0.36f, 0.92f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(13 * esc) });
            if (uso != null) { Painel(uso); return; }
            AquiDentro();
            if (predio != null && naCabine) PainelElevador();
            var texto = Time.time < avisoAte ? aviso : sentado != null ? "Andar (W A S D) levanta" : perto?.rotulo();
            if (texto == null) return;
            var tecla = Time.time >= avisoAte && perto != null && sentado == null;
            var w = (texto.Length * 8.2f + (tecla ? 70 : 40)) * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - 74 * esc, w, 38 * esc);
            Area(r);
            if (GUI.Button(r, (tecla ? "      " : "") + texto, sAviso) && tecla) Usar(perto);
            if (tecla) GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
        }

        /// <summary>O painel "Aqui dentro": quantos estão na casa e o chat deles.</summary>
        void AquiDentro()
        {
            if (!sala) return;
            if (!sala.Conectado)
            {
                // Conectando ou sem convite: só o aviso, numa caixa do tamanho do texto.
                if (string.IsNullOrEmpty(sala.Estado)) return;
                var lw0 = 276 * esc;
                var alto = sTexto.CalcHeight(new GUIContent(sala.Estado), lw0) + 20 * esc;
                var r0 = new Rect(Screen.width - lw0 - 38 * esc, Screen.height - alto - 14 * esc, lw0 + 24 * esc, alto);
                GUI.Box(r0, GUIContent.none, sCartao);
                GUI.Label(new Rect(r0.x + 12 * esc, r0.y + 10 * esc, lw0, alto - 20 * esc), sala.Estado, sTexto);
                return;
            }
            var w = 300 * esc;
            var h = 196 * esc;
            var r = new Rect(Screen.width - w - 14 * esc, Screen.height - h - 14 * esc, w, h);
            Area(r);
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 12 * esc;
            var lw = w - 24 * esc;
            var total = visitantes.Count + 1;
            var cabeca = $"Aqui dentro: {total} {(total == 1 ? "pessoa" : "pessoas")}";
            GUI.Label(new Rect(x, r.y + 8 * esc, lw, 20 * esc), cabeca, new GUIStyle(sTexto) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip });
            var y = r.y + 30 * esc;
            var pequeno = new GUIStyle(sTexto) { fontSize = Mathf.RoundToInt(12 * esc), wordWrap = false, clipping = TextClipping.Clip };
            var nomes = visitantes.Values.Select(v => v.nome).ToList();
            if (nomes.Count > 0)
            {
                GUI.Label(new Rect(x, y, lw, 16 * esc), "Com você: " + string.Join(", ", nomes), new GUIStyle(pequeno) { normal = { textColor = new Color(1f, 0.9f, 0.54f) } });
                y += 18 * esc;
            }
            var linhas = sala.Linhas.Skip(Math.Max(0, sala.Linhas.Count - 5)).ToList();
            foreach (var l in linhas)
            {
                var t = l.sistema ? l.texto : $"{l.hora} {(l.minha ? "Você" : l.nome)}: {l.texto}";
                GUI.Label(new Rect(x, y, lw, 16 * esc), t, new GUIStyle(pequeno) { normal = { textColor = l.sistema ? new Color(0.66f, 0.66f, 0.7f) : l.minha ? new Color(0.6f, 0.9f, 0.75f) : new Color(0.9f, 0.9f, 0.88f) } });
                y += 17 * esc;
            }
            if (!sala.Conectado) return;
            var campo = new Rect(x, r.yMax - 36 * esc, lw - 74 * esc, 26 * esc);
            var enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "chatCasa";
            GUI.SetNextControlName("chatCasa");
            textoChat = GUI.TextField(campo, textoChat ?? "", 200);
            if (GUI.Button(new Rect(campo.xMax + 6 * esc, campo.y, 68 * esc, 26 * esc), "Enviar", sBotao) || enter)
            {
                sala.Enviar(textoChat);
                textoChat = "";
                if (enter) Event.current.Use();
            }
        }

        void Painel(Ponto p)
        {
            var s = Sessao.Atual;
            var m = M;
            var me = Me;
            var w = 380 * esc;
            var h = 300 * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - h - 24 * esc, w, h);
            Area(r);
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 18 * esc;
            var y = r.y + 16 * esc;
            var lw = w - 36 * esc;
            GUI.DrawTexture(new Rect(x, y, 34 * esc, 34 * esc), VisualCelular.Icone(p.acao == "comer" || p.acao == "cozinhar" ? "mercado" : "moradia"));
            var titulo2 = p.acao switch { "comer" => "Geladeira", "cozinhar" => "Fogão", "dormir" => "Cama", _ => "Banheiro" };
            GUI.Label(new Rect(x + 44 * esc, y, lw - 44 * esc, 22 * esc), titulo2, sTitulo);
            GUI.Label(new Rect(x + 44 * esc, y + 20 * esc, lw - 44 * esc, 18 * esc), p.unidade != null ? $"{p.unidade.Nome} · {titulo}" : titulo, sTexto);
            y += 48 * esc;
            void Botao(string rotulo, bool cor, Action fazer)
            {
                if (GUI.Button(new Rect(x, y, lw, 30 * esc), rotulo, cor ? sBotaoCor : sBotao)) fazer();
                y += 35 * esc;
            }
            var mercado = p.acao == "comer" || p.acao == "cozinhar";
            var lido = mercado ? me != null && me.Lido : m != null && m.Lido;
            string fala;
            if (!PodeUsar) fala = predio != null ? "Você é convidado: só o dono e o morador usam o apartamento." : "Você é convidado: só o dono e o morador usam a casa.";
            else if (!s || !s.Logado) fala = "Entre no jogo (aba Jogo, no mapa) para usar " + (predio != null ? "o apartamento." : "a casa.");
            else if (!lido) fala = "Um momento...";
            else if (p.acao == "comer") fala = me.NaDespensa == 0 ? "A despensa está vazia: compre no mercado (app Mercado)." : $"Alimentação {me.Alimentacao}/{Mercado.Maximo}. Na despensa: {me.NaDespensa}.";
            else if (p.acao == "cozinhar") fala = me.Cozinha == null ? "Sem fogão nem micro-ondas: compre na Loja do jogo." : me.NaDespensa == 0 ? "A despensa está vazia: compre no mercado (app Mercado)." : $"Alimentação {me.Alimentacao}/{Mercado.Maximo}. Cozinhar rende mais que comer cru.";
            else if (p.acao == "dormir") fala = m.Dormindo ? $"Já está dormindo até {m.DormindoAte?.ToLocalTime():HH:mm}." : $"Energia {m.Energia}/10." + (m.PrecisaDormir ? " Acordado há 16 h ou mais: precisa dormir." : "");
            else fala = $"Higiene {m.Higiene}/10. Cada atividade de novo a cada 4 h.";
            var alt = sTexto.CalcHeight(new GUIContent(fala), lw);
            GUI.Label(new Rect(x, y, lw, alt), fala, sTexto);
            y += alt + 10 * esc;
            GUI.enabled = PodeUsar && lido && s && s.Logado && !(mercado ? me.Ocupado : m.Ocupado);
            if (GUI.enabled && mercado)
            {
                // Os alimentos com mais unidades na despensa (até 3).
                foreach (var kv in me.Despensa.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Take(3))
                {
                    var a = me.Achar(kv.Key);
                    if (a == null) continue;
                    var antes = GUI.enabled;
                    GUI.enabled = antes && (p.acao == "comer" || me.Cozinha != null);
                    Botao(p.acao == "comer" ? $"Comer {a.rotulo} ({kv.Value})" : $"Cozinhar {a.rotulo} ({kv.Value})", true, () => StartCoroutine(p.acao == "comer" ? me.ComerDaDespensa(s, a) : me.Cozinhar(s, a)));
                    GUI.enabled = antes;
                }
            }
            else if (GUI.enabled && p.acao == "dormir")
            {
                GUI.enabled = !m.Dormindo;
                foreach (var horas in m.HorasDeSono)
                {
                    if (horas > p.horas) continue; // a cama de solteiro: só o cochilo
                    var hh = horas;
                    Botao(hh >= 8 ? $"Dormir {hh} h" : $"Cochilar {hh} h", hh >= 8, () => cena = StartCoroutine(Dormir(hh)));
                }
            }
            else if (GUI.enabled && p.acao == "higiene")
            {
                foreach (var t in m.Tarefas)
                {
                    var tt = t;
                    var livre = t.liberaEm == null || t.liberaEm <= DateTime.UtcNow;
                    var antes = GUI.enabled;
                    GUI.enabled = antes && livre && !m.Dormindo;
                    Botao(livre ? $"{t.rotulo} (+{t.higiene})" : $"{t.rotulo} · às {t.liberaEm?.ToLocalTime():HH:mm}", livre, () => StartCoroutine(m.FazerTarefa(s, tt)));
                    GUI.enabled = antes;
                }
            }
            GUI.enabled = true;
            var msg = mercado ? me?.Mensagem : m?.Mensagem;
            if (lido && PodeUsar && !string.IsNullOrEmpty(msg)) GUI.Label(new Rect(x, Mathf.Min(y, r.yMax - 84 * esc), lw, 36 * esc), msg, sTexto);
            if (GUI.Button(new Rect(x, r.yMax - 44 * esc, lw, 28 * esc), "Fechar (Esc)", sBotao)) uso = null;
        }
    }
}
