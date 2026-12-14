// O celular do personagem no street view, como no mapa web (celular.js): os painéis do mapa ficam escondidos na rua, e
// o celular traz o essencial deles. Abre no botão "Celular" da barra ou na tecla C; fecha no Esc ou na barra de
// início (num app, a barra volta ao início).
// - Carteira: THALER e SCITY (do economy, como no painel Jogo).
// - Status: a profissão, a raridade, os atributos (0 a 10, educação até 100) e se é dia ou noite em Pittsburg. O relógio do celular mostra a hora local do jogador (o fuso do navegador), não a do ciclo do jogo.
// - Cidade: volta para o mapa visto de cima.
// - Conversas (no dock): o grupo do bairro e os avisos da Prefeitura, com a última mensagem, a hora e as não lidas;
//   na conversa, balões (os seus à direita, em verde; os dos outros à esquerda, em branco, com o nome).
// - Mapas (no dock): "Para onde?" com os lugares do jogo (Lugares.cs); escolhido o destino, a seta, a distância, a
//   chegada estimada a pé e um marcador azul no lugar. "Ir andando" leva o avatar em linha reta. A rota pelas ruas
//   (a do minimapa da web) fica para a etapa do grafo das ruas no Unity.
// - Carro: os carros da conta e o "Chamar meu carro". EWgo: a logo do site ewgo.com.br (Resources/Marca), "por
//   EventosWeb" e o aviso de que as corridas chegam depois.
// - Loja (na grade): a vitrine dos apps internos que vêm depois (música, vídeos e minigames com prêmios).
// - Prefeitura: os serviços pedidos nos guichês do Centro Administrativo e o agendamento de atendimento nos órgãos
//   (CelularPrefeitura.cs).
//
// Visual dos iPhones recentes (VisualCelular.cs): proporção de 19,5:9, moldura de titânio com cantos bem redondos,
// Dynamic Island, barra de status com sinal, Wi-Fi e bateria, papel de parede com manchas suaves, widget de vidro com
// data e hora, ícones em squircle com gradiente e símbolo branco, dock de vidro sem rótulos e barra de início. Telas dos
// apps no modo escuro do iOS: "‹ Início" em azul, título grande, cartões arredondados e botões azuis. As Conversas
// imitam um mensageiro verde: fundo escuro, fotos redondas, não lidas em verde, balões verde-escuros (os seus) e
// cinza-azulados (os dos outros, com o nome colorido), a hora dentro do balão. Feito em IMGUI, como o HUD.
//
// PREMISSAS (as do celular.js): chegada a pé a 1,5 m/s; "chegou" a menos de 12 m; a seta compara o rumo da câmera com
// o rumo do destino (até 25° é "siga em frente").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public partial class Celular : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public CidadePittsburg cidade;
        public CameraMapa cameraMapa;
        public CicloDia ciclo;
        public Sessao sessao;
        public ChatBairro chat;
        public GrafoRuas grafo;
        public CarroJogador carroJogador;

        /// <summary>O celular está aberto (o Esc do street view fecha o celular antes de sair da rua).</summary>
        public static bool Aberto { get; private set; }
        /// <summary>Quadro em que o Esc fechou o celular (o street view não sai nesse quadro).</summary>
        public static int EscNoQuadro = -1;
        /// <summary>A área do celular na tela, em pixels (y de cima para baixo), para o clique não passar ao mundo.</summary>
        public static Rect AreaNaTela;

        string app; // null = início
        string conversa;
        string campoMsg = "", busca = "";
        Vector2 rolagem;
        int vistasBairro, vistasPrefeitura, linhasVistas;
        Lugares.Lugar? destino;
        GameObject marcador;
        // A rota pelas ruas (GrafoRuas): os pontos (Three.js), o próximo a alcançar, a linha azul na rua e o "Ir andando".
        GrafoRuas.Rota rota;
        int proximo;
        bool seguindo;
        float proximoCalculo;
        LineRenderer linha;
        float escala = 1f;
        // O app Trabalho: o turno e a ida de ônibus (o ponto de cada viagem vem das linhas da cidade).
        readonly Turno turno = new Turno();
        readonly Banco banco = new Banco();
        /// <summary>O estado do app do banco (a agência usa o mesmo).</summary>
        public Banco Banco => banco;
        string abaBanco = "conta", valorBanco = "50", planoBanco = "cdb7", direcaoCambio = "scity_to_thaler";
        Vector2 rolagemBanco;
        LinhasOnibus linhasOnibus;

        void Start()
        {
            // O teclado do avatar fica livre quando nenhum campo de texto está com o foco.
            Jogador.TecladoOcupado = () => GUIUtility.keyboardControl != 0;
            marcador = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marcador.name = "Destino do GPS";
            Destroy(marcador.GetComponent<Collider>());
            var padrao = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.defaultMaterial;
            var mat = padrao ? new Material(padrao) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.2f, 0.5f, 1f));
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.2f, 0.5f, 1f) * 2f);
            marcador.GetComponent<MeshRenderer>().sharedMaterial = mat;
            marcador.transform.localScale = new Vector3(1.2f, 30f, 1.2f);
            marcador.SetActive(false);
            var lr = new GameObject("Rota do GPS");
            linha = lr.AddComponent<LineRenderer>();
            linha.widthMultiplier = 1.1f;
            linha.alignment = LineAlignment.TransformZ;
            lr.transform.rotation = Quaternion.Euler(90, 0, 0); // a fita deitada na rua
            linha.sharedMaterial = mat;
            linha.numCornerVertices = 2;
            linha.enabled = false;
        }

        /// <summary>Calcula (ou refaz) a rota do avatar até o destino, pelas ruas.</summary>
        void CalcularRota()
        {
            proximoCalculo = Time.unscaledTime + 2f;
            if (!destino.HasValue || grafo == null || !grafo.Pronto) { rota = null; return; }
            var aqui = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);
            rota = grafo.Calcular(aqui.x, aqui.y, destino.Value.x, destino.Value.z);
            proximo = 1;
        }

        /// <summary>Avança o próximo ponto da rota e refaz a rota quando o avatar sai dela (mais de 25 m).</summary>
        void AcompanharRota()
        {
            if (!destino.HasValue) { rota = null; seguindo = false; linha.enabled = false; return; }
            if (rota == null)
            {
                if (Time.unscaledTime >= proximoCalculo) CalcularRota();
                if (rota == null) { linha.enabled = false; return; }
            }
            var aqui = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);
            var p = rota.pontos;
            while (proximo < p.Count - 1 && Vector2.Distance(aqui, p[proximo]) < 4f) proximo++;
            // Já passou do ponto (está mais perto do seguinte do que o ponto está dele)?
            while (proximo < p.Count - 1 && Vector2.Distance(aqui, p[proximo + 1]) < Vector2.Distance(p[proximo], p[proximo + 1])) proximo++;
            if (DistanciaAoSegmento(aqui, p[proximo - 1], p[proximo]) > 25f && Time.unscaledTime >= proximoCalculo)
            {
                CalcularRota();
                if (rota == null) return;
                p = rota.pontos;
            }
            if (seguindo)
            {
                streetView.jogador.destino = CidadePittsburg.ParaUnity(p[proximo].x, CidadePittsburg.AlturaRuas, p[proximo].y);
                if (proximo >= p.Count - 1 && Vector2.Distance(aqui, p[p.Count - 1]) < 3f) seguindo = false;
            }
            // A linha azul: do avatar ao destino, deitada 25 cm acima da rua.
            var n = p.Count - proximo + 1;
            linha.positionCount = n;
            linha.SetPosition(0, CidadePittsburg.ParaUnity(aqui.x, CidadePittsburg.AlturaRuas + 0.25f, aqui.y));
            for (var i = proximo; i < p.Count; i++) linha.SetPosition(i - proximo + 1, CidadePittsburg.ParaUnity(p[i].x, CidadePittsburg.AlturaRuas + 0.25f, p[i].y));
            linha.enabled = true;
        }

        static float DistanciaAoSegmento(Vector2 q, Vector2 a, Vector2 b)
        {
            var v = b - a;
            var t = v.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(q - a, v) / v.sqrMagnitude) : 0;
            return Vector2.Distance(q, a + v * t);
        }

        float Restante(Vector2 aqui)
        {
            var p = rota.pontos;
            var s = Vector2.Distance(aqui, p[proximo]);
            for (var i = proximo + 1; i < p.Count; i++) s += Vector2.Distance(p[i - 1], p[i]);
            return s;
        }

        public void Abrir() { Aberto = true; }

        public void Fechar()
        {
            Aberto = false;
            app = null;
            conversa = null;
            GUIUtility.keyboardControl = 0;
        }

        void Update()
        {
            var naRua = streetView && streetView.Ativo;
            if (!naRua && Aberto) Fechar();
            var kb = Keyboard.current;
            if (naRua && kb != null && GUIUtility.keyboardControl == 0)
            {
                if (kb.cKey.wasPressedThisFrame)
                {
                    if (Aberto) Fechar();
                    else Abrir();
                }
                else if (Aberto && kb.escapeKey.wasPressedThisFrame)
                {
                    Fechar();
                    EscNoQuadro = Time.frameCount;
                }
            }
            if (naRua) AcompanharRota();
            else if (linha) linha.enabled = false;
            // O marcador do destino do GPS, na rua.
            if (marcador)
            {
                marcador.SetActive(naRua && destino.HasValue);
                if (destino.HasValue) marcador.transform.position = CidadePittsburg.ParaUnity(destino.Value.x, CidadePittsburg.AlturaRuas + 15f, destino.Value.z);
            }
        }

        // ------------------------------------------------------------ estilos

        static Color Hex(int rgb, float a = 1) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        // Cores do iOS (modo escuro) e as do mensageiro verde nas Conversas.
        static readonly Color AzulIos = Hex(0x0A84FF), VerdeZap = Hex(0x00A884), FundoZap = Hex(0x0B141A), CinzaZap = Hex(0x8696A0);

        GUIStyle cartaoDestaque, corMusica, corVideo, corJogo, seloEmBreve, widgetData, widgetHora, widgetTempo, dica;
        GUIStyle titulo, texto, mudo, azul, verdeLink, cartao, rotuloIcone, balaoMeu, balaoOutro, textoBalao, horaBalao, horaMeu,
            relogio, barraStatus, valor, botao, botaoCinza, campo, campoZap, vidro, dock, ilha, inicio, selo, seloZap, sistemaZap,
            faixaVerde, barraFundo, barraCheia, avatarZap, separador, enviar;

        static Texture2D Cor(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        static GUIStyle Fatia(int raio, Color cor) => VisualCelular.Fatia(raio, cor);

        /// <summary>Botão do iOS: 9-slice com a cor, mais clara no hover e mais escura no clique.</summary>
        static GUIStyle Botao(Color cor, Color textoCor)
        {
            var s = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, border = new RectOffset(10, 10, 10, 10),
                normal = { background = Fatia(10, cor).normal.background, textColor = textoCor },
                hover = { background = Fatia(10, Color.Lerp(cor, Color.white, 0.12f)).normal.background, textColor = textoCor },
                active = { background = Fatia(10, Color.Lerp(cor, Color.black, 0.2f)).normal.background, textColor = textoCor },
            };
            return s;
        }

        void Estilos()
        {
            if (titulo != null) return;
            titulo = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            texto = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, normal = { textColor = Color.white } };
            mudo = new GUIStyle(texto) { fontSize = 12, normal = { textColor = Hex(0x8E8E93) } };
            valor = new GUIStyle(texto) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            azul = new GUIStyle(GUI.skin.label) { fontSize = 15, normal = { textColor = AzulIos }, hover = { textColor = Hex(0x64B5FF) } };
            verdeLink = new GUIStyle(azul) { normal = { textColor = VerdeZap }, hover = { textColor = Hex(0x25D366) } };
            cartao = Fatia(12, Hex(0x1C1C1E));
            cartao.padding = new RectOffset(12, 12, 10, 10);
            rotuloIcone = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.UpperCenter, clipping = TextClipping.Overflow, normal = { textColor = Color.white } };
            // Balões do mensageiro: os seus em verde escuro, os dos outros em cinza azulado; a hora dentro, embaixo à direita.
            balaoMeu = Fatia(9, Hex(0x005C4B));
            balaoOutro = Fatia(9, Hex(0x1F2C34));
            textoBalao = new GUIStyle(texto) { fontSize = 13, normal = { textColor = Hex(0xE9EDEF) } };
            horaBalao = new GUIStyle(mudo) { fontSize = 10, alignment = TextAnchor.LowerRight, wordWrap = false, normal = { textColor = CinzaZap } };
            horaMeu = new GUIStyle(horaBalao) { normal = { textColor = Hex(0x99BEB7) } };
            sistemaZap = Fatia(7, Hex(0x182229));
            sistemaZap.alignment = TextAnchor.MiddleCenter;
            sistemaZap.fontSize = 11;
            sistemaZap.normal.textColor = CinzaZap;
            sistemaZap.padding = new RectOffset(10, 10, 3, 3);
            relogio = new GUIStyle(GUI.skin.label) { fontSize = 48, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            barraStatus = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            botao = Botao(AzulIos, Color.white);
            botaoCinza = Botao(Hex(0x2C2C2E), Hex(0xFF453A));
            campo = Fatia(10, Hex(0x1C1C1E));
            campo.padding = new RectOffset(10, 10, 6, 6);
            campo.fontSize = 13;
            campo.alignment = TextAnchor.MiddleLeft;
            campo.normal.textColor = campo.focused.textColor = campo.hover.textColor = Color.white;
            campo.focused.background = campo.hover.background = campo.normal.background;
            campoZap = new GUIStyle(campo) { normal = { background = Fatia(14, Hex(0x1F2C34)).normal.background, textColor = Color.white }, border = new RectOffset(14, 14, 14, 14) };
            campoZap.focused.background = campoZap.hover.background = campoZap.normal.background;
            campoZap.focused.textColor = Color.white;
            vidro = Fatia(22, new Color(1, 1, 1, 0.17f));
            dock = Fatia(30, new Color(1, 1, 1, 0.2f));
            ilha = Fatia(14, Color.black);
            inicio = Fatia(3, Color.white);
            selo = Fatia(10, Hex(0xFF3B30));
            selo.alignment = TextAnchor.MiddleCenter;
            selo.fontSize = 11;
            selo.fontStyle = FontStyle.Bold;
            selo.normal.textColor = Color.white;
            seloZap = new GUIStyle(selo) { normal = { background = Fatia(10, Hex(0x25D366)).normal.background, textColor = FundoZap } };
            faixaVerde = Fatia(12, Hex(0x1E8E3E));
            barraFundo = Fatia(3, new Color(1, 1, 1, 0.15f));
            barraCheia = Fatia(3, Hex(0x30D158));
            avatarZap = Fatia(20, Hex(0x2A3942));
            avatarZap.alignment = TextAnchor.MiddleCenter;
            avatarZap.fontSize = 17;
            avatarZap.fontStyle = FontStyle.Bold;
            avatarZap.normal.textColor = Hex(0xD1D7DB);
            separador = new GUIStyle { normal = { background = Cor(Hex(0x222D34)) } };
            enviar = Botao(VerdeZap, Color.white);
            enviar.border = new RectOffset(15, 15, 15, 15);
            enviar.normal.background = Fatia(15, VerdeZap).normal.background;
            enviar.hover.background = Fatia(15, Hex(0x06CF9C)).normal.background;
            enviar.active.background = Fatia(15, Hex(0x008069)).normal.background;
            enviar.fontSize = 16;
            cartaoDestaque = Fatia(16, Hex(0x5E5CE6));
            corMusica = Fatia(10, Hex(0xFF375F));
            corVideo = Fatia(10, Hex(0x0A84FF));
            corJogo = Fatia(10, Hex(0x30D158));
            seloEmBreve = Fatia(12, Hex(0x2C2C2E));
            seloEmBreve.alignment = TextAnchor.MiddleCenter;
            seloEmBreve.fontSize = 10;
            seloEmBreve.fontStyle = FontStyle.Bold;
            seloEmBreve.normal.textColor = AzulIos;
            // O widget e a dica do início, como no celular.js (hora grande e fina à esquerda, tempo à direita).
            widgetData = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = new Color(1, 1, 1, 0.9f) } };
            widgetHora = new GUIStyle(GUI.skin.label) { fontSize = 36, normal = { textColor = Color.white } };
            widgetTempo = new GUIStyle(widgetData) { alignment = TextAnchor.LowerRight };
            dica = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1, 1, 1, 0.75f) } };
            GUI.skin.settings.cursorColor = Color.white;
        }

        // ------------------------------------------------------------ desenho

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo) return;
            Estilos();
            GUI.depth = -10;
            escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            var h = Screen.height / escala;
            // O botão "Celular" na barra do street view (à direita).
            var b = new Rect(w - 120, 26, 100, 30); // no meio da barra do street view (62 de altura)
            if (GUI.Button(b, Aberto ? "Fechar (C)" : "Celular (C)")) { if (Aberto) Fechar(); else Abrir(); }
            if (!Aberto)
            {
                AreaNaTela = new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala);
                return;
            }
            var altura = Mathf.Min(660f, h - 76f);
            var largura = altura * 9f / 19.5f;
            var f = new Rect(w - largura - 24, h - altura - 16, largura, altura);
            AreaNaTela = new Rect(Mathf.Min(f.x, b.x) * escala, b.y * escala, (w - Mathf.Min(f.x, b.x)) * escala, (f.yMax - b.y) * escala);

            // A tela (dentro da moldura): o papel de parede no início, o fundo do app nos apps.
            var m = VisualCelular.Espessura(f.width * escala) / escala;
            var t = new Rect(f.x + m - 1, f.y + m - 1, f.width - 2 * m + 2, f.height - 2 * m + 2);
            var raioTela = Mathf.RoundToInt(f.width * 0.16f - m + 1);
            GUI.DrawTexture(t, VisualCelular.Tela(Mathf.RoundToInt(t.width), Mathf.RoundToInt(t.height), raioTela, app == null ? (Color?)null : app == "conversas" ? FundoZap : Color.black));
            var ilhaL = t.width * 0.32f;
            var ilhaA = t.width * 0.088f;
            var area = new Rect(t.x + 14, t.y + ilhaA + 24, t.width - 28, t.height - ilhaA - 24 - 22);
            switch (app)
            {
                case null: Inicio(area); break;
                case "carteira": Carteira(area); break;
                case "status": Status(area); break;
                case "cidade": CidadeApp(area); break;
                case "carro": CarroApp(area); break;
                case "trabalho": Trabalho(area); break;
                case "banco": BancoApp(area); break;
                case "ewgo": Ewgo(area); break;
                case "loja": Loja(area); break;
                case "prefeitura": Prefeitura(area); break;
                case "moradia": MoradiaApp(area); break;
                case "mercado": MercadoApp(area); break;
                case "fazenda": FazendaApp(area); break;
                case "pet": PetApp(area); break;
                case "eventos": EventosApp(area); break;
                case "conversas": Conversas(area); break;
                case "mapas": Mapas(area); break;
            }

            // Por cima: a moldura de titânio (arredonda os cantos da tela), a Dynamic Island e a barra de status.
            GUI.DrawTexture(f, VisualCelular.Moldura(Mathf.RoundToInt(f.width * escala), Mathf.RoundToInt(f.height * escala)));
            var ilhaR = new Rect(t.center.x - ilhaL / 2, t.y + 9, ilhaL, ilhaA);
            GUI.Box(ilhaR, GUIContent.none, ilha);
            var orelha = (t.width - ilhaL) / 4; // centro de cada "orelha" ao lado da ilha
            GUI.Label(new Rect(t.x + orelha - 30, ilhaR.y, 60, ilhaA), Hora(), barraStatus);
            GUI.DrawTexture(new Rect(t.xMax - orelha - 27, ilhaR.center.y - 8, 54, 16), VisualCelular.BarraDeStatus());
            // Barra de início: num app, volta ao início; no início, fecha.
            var barra = new Rect(t.center.x - t.width * 0.18f, t.yMax - 11, t.width * 0.36f, 5);
            GUI.Box(barra, GUIContent.none, inicio);
            if (GUI.Button(new Rect(barra.x, barra.y - 10, barra.width, 20), GUIContent.none, GUIStyle.none))
            {
                if (app == null) Fechar();
                else if (conversa != null) conversa = null;
                else app = null;
                GUIUtility.keyboardControl = 0;
            }
        }

        /// <summary>
        /// A hora do relógio do celular: a hora local de onde o jogador está (o fuso do navegador, no build Web), não a
        /// do ciclo do jogo, que corre bem mais rápido.
        /// </summary>
        static string Hora() => PonteWebGL.Agora().ToString("HH:mm");

        static readonly string[] Dias = { "Domingo", "Segunda-feira", "Terça-feira", "Quarta-feira", "Quinta-feira", "Sexta-feira", "Sábado" };
        static readonly string[] Meses = { "janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro" };

        /// <summary>
        /// O início, no modelo do celular do mapa web (celular.js): o widget de vidro com a data por extenso e a hora à
        /// esquerda e o tempo à direita, a grade de apps com rótulo, a dica das teclas e o dock só com Conversas e Mapas.
        /// </summary>
        void Inicio(Rect a)
        {
            var hoje = PonteWebGL.Agora();
            var wg = new Rect(a.x + 2, a.y + 6, a.width - 4, 82);
            GUI.Box(wg, GUIContent.none, vidro);
            GUI.Label(new Rect(wg.x + 14, wg.y + 10, wg.width - 28, 18), $"{Dias[(int)hoje.DayOfWeek]}, {hoje.Day} de {Meses[hoje.Month - 1]}", widgetData);
            GUI.Label(new Rect(wg.x + 12, wg.y + 28, wg.width - 60, 46), Hora(), widgetHora);
            // O tempo: o sol de dia e a lua de noite, pela hora local (o street view do Unity ainda não tem clima).
            GUI.Label(new Rect(wg.xMax - 64, wg.yMax - 26, 52, 18), hoje.Hour >= 6 && hoje.Hour < 18 ? "Sol" : "Noite", widgetTempo);
            // A grade de apps (4 colunas, rótulo embaixo).
            var colunas = 4;
            var lado = Mathf.Floor(a.width / colunas * 0.78f);
            var passo = (a.width - colunas * lado) / colunas;
            var apps = new[] { ("carteira", "Carteira"), ("status", "Status"), ("trabalho", "Trabalho"), ("banco", "New Bank"), ("carro", "Carro"), ("ewgo", "EWgo"), ("cidade", "Cidade"), ("prefeitura", "Prefeitura"), ("loja", "Loja"), ("moradia", "Casa"), ("mercado", "Mercado"), ("fazenda", "Fazenda"), ("pet", "Pet"), ("eventos", "Eventos") };
            var fim = wg.yMax;
            for (var i = 0; i < apps.Length; i++)
            {
                var (id, nome) = apps[i];
                var x = a.x + passo / 2 + (i % colunas) * (lado + passo);
                var y = wg.yMax + 18 + (i / colunas) * (lado + 30);
                if (IconeApp(new Rect(x, y, lado, lado), id)) Abrir(id);
                GUI.Label(new Rect(x - 10, y + lado + 4, lado + 20, 16), nome, rotuloIcone);
                fim = y + lado + 22;
            }
            GUI.Label(new Rect(a.x, fim + 16, a.width, 16), "C abre e fecha · Esc volta", dica);
            // O dock de vidro (sem rótulos): Conversas e Mapas, espaçados por igual.
            var d = new Rect(a.x - 2, a.yMax - lado - 26, a.width + 4, lado + 22);
            GUI.Box(d, GUIContent.none, dock);
            var noDock = new[] { "conversas", "mapas" };
            var vao = (d.width - noDock.Length * lado) / (noDock.Length + 1);
            for (var i = 0; i < noDock.Length; i++)
            {
                var r = new Rect(d.x + vao + i * (lado + vao), d.y + 11, lado, lado);
                if (IconeApp(r, noDock[i])) Abrir(noDock[i]);
                if (noDock[i] == "conversas")
                {
                    var n = NaoLidas("bairro") + NaoLidas("prefeitura");
                    if (n > 0) Selo(new Rect(r.xMax - 14, r.y - 6, n > 9 ? 28 : 20, 20), n, selo);
                }
            }
        }

        /// <summary>O ícone do app (squircle do VisualCelular): escurece sob o mouse; devolve o clique.</summary>
        bool IconeApp(Rect r, string id)
        {
            var sobre = r.Contains(Event.current.mousePosition);
            // A sombra suave embaixo do ícone (como no papel de parede do iOS).
            GUI.DrawTexture(new Rect(r.x - r.width * 0.12f, r.y - r.height * 0.06f, r.width * 1.24f, r.height * 1.3f), VisualCelular.SombraIcone());
            var antes = GUI.color;
            if (sobre) GUI.color = new Color(0.82f, 0.82f, 0.82f, 1);
            GUI.DrawTexture(r, VisualCelular.Icone(id));
            // O EWgo leva a logo de verdade (a do site ewgo.com.br) por cima do fundo azul-noite.
            if (id == "ewgo" && Marca("ewgo-logo")) GUI.DrawTexture(new Rect(r.x + r.width * 0.05f, r.y, r.width * 0.9f, r.height), Marca("ewgo-logo"), ScaleMode.ScaleToFit);
            GUI.color = antes;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        static readonly Dictionary<string, Texture2D> marcas = new Dictionary<string, Texture2D>();

        /// <summary>Uma logo de Resources/Marca (a do EWgo e a da EventosWeb), carregada uma vez.</summary>
        static Texture2D Marca(string nome)
        {
            if (!marcas.TryGetValue(nome, out var t)) marcas[nome] = t = Resources.Load<Texture2D>("Marca/" + nome);
            return t;
        }

        static void Selo(Rect r, int n, GUIStyle s) => GUI.Label(r, n > 99 ? "99+" : n.ToString(), s);

        /// <summary>Abre o celular direto num app (a agência abre o do banco numa aba).</summary>
        public void AbrirApp(string id, string aba = null)
        {
            if (!Aberto) Abrir();
            Abrir(id);
            if (id == "banco" && aba != null) abaBanco = aba;
            if (id == "moradia" && aba != null) abaCasa = aba;
            if (id == "mercado" && aba != null) abaMercado = aba;
            if (id == "fazenda" && aba != null) abaFazenda = aba;
        }

        void Abrir(string id)
        {
            app = id;
            conversa = null;
            rolagem = Vector2.zero;
            if (id == "carteira" && sessao && sessao.Logado) sessao.Recarregar();
            if (id == "carro" && carroJogador) carroJogador.Atualizar();
            if (id == "trabalho") StartCoroutine(turno.Atualizar(sessao));
            if (id == "moradia") AbrirMoradia();
            if (id == "mercado") AbrirMercado();
            if (id == "fazenda") AbrirFazenda();
            if (id == "pet") AbrirPet();
            if (id == "eventos") AbrirEventos();
            if (id == "banco")
            {
                banco.Mensagem = null;
                rolagemBanco = Vector2.zero;
                StartCoroutine(banco.Atualizar(sessao));
            }
        }

        /// <summary>Cabeçalho dos apps: "‹ Início" (azul; verde nas Conversas) e o título grande. Devolve o y do conteúdo.</summary>
        float Cabecalho(Rect a, string nome, string voltar = "‹ Início")
        {
            if (GUI.Button(new Rect(a.x, a.y, 120, 22), voltar, app == "conversas" ? verdeLink : azul))
            {
                if (conversa != null) conversa = null;
                else app = null;
                GUIUtility.keyboardControl = 0;
            }
            GUI.Label(new Rect(a.x, a.y + 24, a.width, 36), nome, titulo);
            return a.y + 68;
        }

        bool Logado(Rect a, ref float y)
        {
            if (sessao && sessao.Logado) return true;
            GUI.Label(new Rect(a.x, y, a.width, 60), "Entre no jogo pela aba Jogo, no mapa, para ver os seus dados.", mudo);
            return false;
        }

        // ------------------------------------------------------------ apps

        void Carteira(Rect a)
        {
            var y = Cabecalho(a, "Carteira");
            if (!Logado(a, ref y)) return;
            foreach (var (moeda, v, nota) in new[] { ("THALER", sessao.Thaler, "Moeda do jogo: salário, compras e serviços."), ("SCITY", sessao.Scity, "Token da cidade: lotes, imóveis e o mercado.") })
            {
                var c = new Rect(a.x, y, a.width, 74);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 14, c.y + 8, 120, 20), moeda, mudo);
                GUI.Label(new Rect(c.x + 14, c.y + 26, c.width - 28, 30), v.ToString("N2", Formato.Br), new GUIStyle(titulo) { fontSize = 22 });
                GUI.Label(new Rect(c.x + 14, c.y + 52, c.width - 28, 18), nota, new GUIStyle(mudo) { fontSize = 10 });
                y += 82;
            }
            GUI.enabled = !sessao.Ocupado;
            if (GUI.Button(new Rect(a.x, y + 4, a.width, 36), sessao.Ocupado ? "Atualizando..." : "Atualizar", botao)) sessao.Recarregar();
            GUI.enabled = true;
        }

        void Status(Rect a)
        {
            var y = Cabecalho(a, "Status");
            if (!Logado(a, ref y)) return;
            var c = new Rect(a.x, y, a.width, 64);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 22), sessao.Profissao ?? "Sem avatar", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 14, c.y + 32, c.width - 28, 20), $"{sessao.AvatarNome ?? "—"} · em Pittsburg é {(ciclo && ciclo.Noite ? "noite" : "dia")}", mudo);
            y += 72;
            if (sessao.Atributos == null) return;
            var linhas = sessao.Atributos.Count * 26 + 16;
            GUI.Box(new Rect(a.x, y, a.width, linhas), GUIContent.none, cartao);
            y += 8;
            foreach (var kv in sessao.Atributos)
            {
                var v = kv.Value is double d ? d : 0;
                var max = kv.Key == "education" ? 100 : 10;
                GUI.Label(new Rect(a.x + 14, y, 90, 20), NomeAtributo(kv.Key), mudo);
                var barra = new Rect(a.x + 100, y + 7, a.width - 150, 7);
                GUI.Box(barra, GUIContent.none, barraFundo);
                var cheia = barra.width * Mathf.Clamp01((float)(v / max));
                if (cheia >= 7) GUI.Box(new Rect(barra.x, barra.y, cheia, barra.height), GUIContent.none, barraCheia);
                GUI.Label(new Rect(a.xMax - 48, y, 36, 20), $"{v:0}", valor);
                y += 26;
            }
        }

        static string NomeAtributo(string k) => k switch
        {
            "energy" => "Energia",
            "health" => "Saúde",
            "food" => "Alimentação",
            "happiness" => "Felicidade",
            "hygiene" => "Higiene",
            "education" => "Educação",
            _ => k,
        };

        void CidadeApp(Rect a)
        {
            var y = Cabecalho(a, "Cidade");
            GUI.Box(new Rect(a.x, y, a.width, 60), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 10, a.width - 28, 44), "Volta para o mapa visto de cima, com os painéis Jogo e Camadas e o Mercado.", mudo);
            if (GUI.Button(new Rect(a.x, y + 70, a.width, 36), "Voltar ao mapa", botao))
            {
                Fechar();
                streetView.Sair();
            }
        }

        /// <summary>O app Carro: os carros da conta (game-core), "Chamar" e a situação do carro na rua.</summary>
        void CarroApp(Rect a)
        {
            var y = Cabecalho(a, "Carro");
            if (!Logado(a, ref y)) return;
            var c = carroJogador;
            if (!c)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "Sem o carro nesta cena.", mudo);
                return;
            }
            if (c.Dirigindo || c.Estacionado)
            {
                var r = new Rect(a.x, y, a.width, 56);
                GUI.Box(r, GUIContent.none, cartao);
                GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), c.Atual?.rotulo ?? "Meu carro", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(r.x + 14, r.y + 30, r.width - 28, 20), c.Dirigindo ? $"Dirigindo · {Mathf.Abs(c.Velocidade) * 3.6f:0} km/h" : "Estacionado: chegue perto e aperte E", mudo);
                y += 64;
            }
            if (c.Ocupado) GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
            foreach (var v in c.Veiculos)
            {
                var r = new Rect(a.x, y, a.width, 50);
                GUI.Box(r, GUIContent.none, cartao);
                GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 28, 20), v.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(r.x + 14, r.y + 26, r.width - 28, 18), v.estado == "ok" ? "em dia" : v.estado, mudo);
                y += 56;
            }
            GUI.enabled = !c.Ocupado && !c.Dirigindo;
            if (GUI.Button(new Rect(a.x, y + 4, a.width, 36), c.Estacionado ? "Chamar de novo" : "Chamar meu carro", botao)) c.Chamar();
            GUI.enabled = true;
            y += 48;
            if (!string.IsNullOrEmpty(c.Mensagem)) GUI.Label(new Rect(a.x, y, a.width, 60), c.Mensagem, texto);
        }

        /// <summary>
        /// O app Trabalho: o turno de 6 ou 12 h e o modo de ir ao trabalho. De ônibus, a viagem da última hora vale como
        /// a ida e o turno sai sem a tarifa (o cartão verde mostra de qual ponto a qual e até quando).
        /// </summary>
        void Trabalho(Rect a)
        {
            var y = Cabecalho(a, "Trabalho");
            if (!Logado(a, ref y)) return;
            if (!sessao.TemAvatar)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "Sem avatar: pegue um na aba Jogo, no mapa.", mudo);
                return;
            }
            var t = turno;
            var c = new Rect(a.x, y, a.width, 64);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 22), sessao.Profissao ?? "Profissão", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 14, c.y + 32, c.width - 28, 20), t.Ocupado && t.Situacao == null ? "Lendo..."
                : t.Trabalhando ? $"Trabalhando: turno de {t.Horas} h até {t.Fim.Value.ToLocalTime():HH:mm}"
                : t.Ganho is decimal g ? $"Último turno: +{g.ToString("N2", Formato.Br)} THALER" : "Nenhum turno ainda.", mudo);
            y += 72;

            // A ida de ônibus: a viagem que ainda vale, ou como fazer valer.
            if (!linhasOnibus) linhasOnibus = FindAnyObjectByType<LinhasOnibus>();
            var veio = t.OnibusAte is DateTime ate && ate > DateTime.UtcNow;
            var b = new Rect(a.x, y, a.width, 62);
            GUI.Box(b, GUIContent.none, cartao);
            var antes = GUI.color;
            if (veio) GUI.color = new Color(0.55f, 1f, 0.6f);
            GUI.Label(new Rect(b.x + 14, b.y + 6, b.width - 28, 50), veio
                ? $"Você veio de ônibus ({NomePonto(t.OnibusDe)} → {NomePonto(t.OnibusPara)}). Indo de ônibus até {t.OnibusAte.Value.ToLocalTime():HH:mm}, a ida sai sem a tarifa."
                : "Ande de ônibus pela cidade antes do turno: até 1 h depois de descer, a ida de ônibus sai sem a tarifa.", new GUIStyle(texto) { fontSize = 11 });
            GUI.color = antes;
            y += 70;

            // O modo de ir ao trabalho (o catálogo da rotina).
            GUI.Label(new Rect(a.x, y, a.width, 18), "Ir ao trabalho", mudo);
            y += 20;
            foreach (var m in t.Modos)
            {
                var gratis = m.codigo == "onibus" && veio;
                var preco = gratis ? "passagem já paga" : m.tarifa > 0 ? $"{m.tarifa.ToString("N0", Formato.Br)} THALER" : "grátis";
                var sel = t.Escolhido == m.codigo;
                // O escolhido fica azul e com a bolinha cheia.
                var cor = GUI.color;
                if (sel) GUI.color = new Color(0.45f, 0.7f, 1f);
                if (GUI.Button(new Rect(a.x, y, a.width, 22), $"{(sel ? "●" : "○")} {m.rotulo} · {m.atraso} min · {preco}", texto)) t.Escolhido = m.codigo;
                GUI.color = cor;
                y += 24;
            }
            y += 6;
            GUI.enabled = !t.Ocupado && !t.Trabalhando;
            var meio = (a.width - 8) / 2;
            if (GUI.Button(new Rect(a.x, y, meio, 36), "Turno de 6 h", botao)) StartCoroutine(t.Comecar(sessao, 6));
            if (GUI.Button(new Rect(a.x + meio + 8, y, meio, 36), "Turno de 12 h", botao)) StartCoroutine(t.Comecar(sessao, 12));
            GUI.enabled = !t.Ocupado;
            y += 44;
            if (GUI.Button(new Rect(a.x, y, a.width, 30), t.Ocupado ? "Lendo..." : "Atualizar", botao)) StartCoroutine(t.Atualizar(sessao));
            GUI.enabled = true;
            y += 38;
            if (!string.IsNullOrEmpty(t.Mensagem)) GUI.Label(new Rect(a.x, y, a.width, 60), t.Mensagem, texto);
        }

        // ------------------------------------------------------------ New Bank

        static readonly Color OuroBanco = Hex(0xF5C451), NavyBanco = Hex(0x0B1F3A);

        /// <summary>
        /// O app do New Bank: a logo, e as abas Conta (saldos, depósito, extrato), Crédito (reputação e empréstimo),
        /// Investir (aplicações em THALER) e Câmbio (THALER ↔ SCITY). Os valores são do servidor.
        /// </summary>
        void BancoApp(Rect a)
        {
            if (GUI.Button(new Rect(a.x, a.y, 120, 22), "‹ Início", azul)) app = null;
            // A logo: o ícone e o nome, com o lema embaixo.
            GUI.DrawTexture(new Rect(a.x, a.y + 26, 38, 38), VisualCelular.Icone("banco"));
            GUI.Label(new Rect(a.x + 46, a.y + 24, a.width - 46, 26), "New Bank", new GUIStyle(titulo) { fontSize = 22, normal = { textColor = OuroBanco } });
            GUI.Label(new Rect(a.x + 47, a.y + 48, a.width - 47, 16), "o banco da cidade", new GUIStyle(mudo) { fontSize = 11 });
            var y = a.y + 72;
            if (!Logado(a, ref y)) return;
            var b = banco;
            if (!b.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return;
            }
            if (!b.TemConta)
            {
                BancoAbrirConta(a, y);
                return;
            }

            // As abas.
            var abas = new[] { ("conta", "Conta"), ("credito", "Crédito"), ("investir", "Investir"), ("cambio", "Câmbio") };
            var la = a.width / abas.Length;
            for (var i = 0; i < abas.Length; i++)
            {
                var (id, nome) = abas[i];
                var cor = GUI.color;
                GUI.color = abaBanco == id ? new Color(1f, 0.85f, 0.45f) : new Color(1, 1, 1, 0.55f);
                if (GUI.Button(new Rect(a.x + i * la, y, la, 24), nome, new GUIStyle(texto) { alignment = TextAnchor.MiddleCenter, fontStyle = abaBanco == id ? FontStyle.Bold : FontStyle.Normal }))
                {
                    abaBanco = id;
                    rolagemBanco = Vector2.zero;
                    b.Mensagem = null;
                }
                GUI.color = cor;
            }
            GUI.Box(new Rect(a.x + abas.ToList().FindIndex(t => t.Item1 == abaBanco) * la + 8, y + 24, la - 16, 2), GUIContent.none, barraCheia);
            y += 32;

            // O conteúdo da aba rola; a mensagem fica fixa embaixo.
            var msgA = string.IsNullOrEmpty(b.Mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemBanco = GUI.BeginScrollView(caixa, rolagemBanco, new Rect(0, 0, largura, alturaBanco));
            var r = new Rect(0, 0, largura, 10000);
            var fim = abaBanco switch
            {
                "credito" => BancoCredito(r),
                "investir" => BancoInvestir(r),
                "cambio" => BancoCambio(r),
                _ => BancoConta(r),
            };
            alturaBanco = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0) GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), b.Mensagem, new GUIStyle(texto) { fontSize = 12 });
        }

        float alturaBanco = 600;

        void BancoAbrirConta(Rect a, float y)
        {
            var b = banco;
            var c = new Rect(a.x, y, a.width, 150);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 10, c.width - 28, 22), "Abra sua conta", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 16 });
            GUI.Label(new Rect(c.x + 14, c.y + 36, c.width - 28, 110),
                "• Saldo, extrato, depósito e câmbio THALER ↔ SCITY\n• Empréstimo com juros pela sua reputação\n• Aplicações em THALER com rendimento do jogo\n\nTambém dá para abrir no atendimento da agência.",
                new GUIStyle(texto) { fontSize = 12 });
            y += 158;
            GUI.Label(new Rect(a.x, y, a.width, 20), $"Sua reputação hoje: {b.Pontos} ({b.Faixa})", mudo);
            y += 26;
            GUI.enabled = !b.Ocupado;
            if (GUI.Button(new Rect(a.x, y, a.width, 38), b.Ocupado ? "Abrindo..." : "Abrir conta no New Bank", botao)) StartCoroutine(b.AbrirConta(sessao));
            GUI.enabled = true;
            y += 46;
            if (!string.IsNullOrEmpty(b.Mensagem)) GUI.Label(new Rect(a.x, y, a.width, 60), b.Mensagem, texto);
        }

        float BancoConta(Rect a)
        {
            var b = banco;
            var y = a.y;
            // O cartão do banco: a conta e os saldos.
            var c = new Rect(a.x, y, a.width, 116);
            GUI.Box(c, GUIContent.none, cartaoBanco ??= Fatia(14, NavyBanco));
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 18), $"Conta {b.Numero}", new GUIStyle(mudo) { fontSize = 11 });
            GUI.Label(new Rect(c.x + 14, c.y + 26, c.width - 28, 30), $"{sessao.Thaler.ToString("N2", Formato.Br)} THALER", new GUIStyle(titulo) { fontSize = 22 });
            GUI.Label(new Rect(c.x + 14, c.y + 58, c.width - 28, 20), $"{sessao.Scity.ToString("N2", Formato.Br)} SCITY", new GUIStyle(texto) { fontSize = 15 });
            var aplicado = b.Aplicacoes.Where(i => i.situacao == "active").Sum(i => i.principal);
            GUI.Label(new Rect(c.x + 14, c.y + 86, c.width - 28, 20),
                $"Aplicado {aplicado.ToString("N2", Formato.Br)}" + (b.Aberto != null ? $" · Devendo {b.Aberto.devido.ToString("N2", Formato.Br)}" : ""), new GUIStyle(mudo) { fontSize = 11, normal = { textColor = OuroBanco } });
            y += 124;

            // Depósito: na rede, pela GameVault; no teste, o depósito simulado.
            var d = new Rect(a.x, y, a.width, 96);
            GUI.Box(d, GUIContent.none, cartao);
            GUI.Label(new Rect(d.x + 14, d.y + 8, d.width - 28, 20), "Depositar SCITY", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(d.x + 14, d.y + 28, d.width - 28, 30), "Da sua carteira pelo cofre do jogo (GameVault): cai aqui sozinho.", new GUIStyle(mudo) { fontSize = 11 });
            GUI.enabled = !b.Ocupado;
            if (GUI.Button(new Rect(d.x + 10, d.y + 60, d.width - 20, 28), "+1.000 SCITY de teste", botao)) StartCoroutine(b.DepositoDeTeste(sessao));
            GUI.enabled = true;
            y += 104;

            // O extrato.
            GUI.Label(new Rect(a.x, y, a.width, 20), "Extrato", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 24;
            if (b.Extrato.Count == 0) GUI.Label(new Rect(a.x, y, a.width, 20), "Sem lançamentos.", mudo);
            foreach (var e in b.Extrato)
            {
                var l = new Rect(a.x, y, a.width, 40);
                GUI.Box(l, GUIContent.none, cartao);
                GUI.Label(new Rect(l.x + 10, l.y + 4, l.width - 112, 18), Banco.NomeLancamento(e.tipo), new GUIStyle(texto) { fontSize = 11 });
                GUI.Label(new Rect(l.x + 12, l.y + 21, l.width - 120, 16), e.quando?.ToLocalTime().ToString("dd/MM HH:mm") ?? "", new GUIStyle(mudo) { fontSize = 10 });
                var cor = e.valor >= 0 ? new Color(0.45f, 0.9f, 0.55f) : new Color(1f, 0.55f, 0.5f);
                GUI.Label(new Rect(l.xMax - 104, l.y + 10, 96, 20), $"{(e.valor >= 0 ? "+" : "")}{e.valor.ToString("N2", Formato.Br)} {e.moeda}",
                    new GUIStyle(texto) { fontSize = 11, alignment = TextAnchor.MiddleRight, normal = { textColor = cor } });
                y += 44;
            }
            return y + 8;
        }

        float BancoCredito(Rect a)
        {
            var b = banco;
            var y = a.y;
            // A reputação: a nota, a faixa, a barra de 0 a 1.000 e os fatores.
            var alt = 84 + b.Fatores.Count * 18;
            var c = new Rect(a.x, y, a.width, alt);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, 140, 16), "Sua reputação", new GUIStyle(mudo) { fontSize = 11 });
            GUI.Label(new Rect(c.x + 14, c.y + 22, 120, 32), b.Pontos.ToString(), new GUIStyle(titulo) { fontSize = 26 });
            GUI.Label(new Rect(c.xMax - 70, c.y + 22, 56, 32), b.Faixa, new GUIStyle(titulo) { fontSize = 26, alignment = TextAnchor.UpperRight, normal = { textColor = OuroBanco } });
            var barra = new Rect(c.x + 14, c.y + 60, c.width - 28, 7);
            GUI.Box(barra, GUIContent.none, barraFundo);
            var cheia = barra.width * Mathf.Clamp01(b.Pontos / 1000f);
            if (cheia >= 7) GUI.Box(new Rect(barra.x, barra.y, cheia, barra.height), GUIContent.none, barraCheia);
            var fy = c.y + 74;
            foreach (var f in b.Fatores)
            {
                GUI.Label(new Rect(c.x + 14, fy, c.width - 80, 18), f.rotulo, new GUIStyle(mudo) { fontSize = 11 });
                GUI.Label(new Rect(c.xMax - 64, fy, 50, 18), (f.pontos > 0 ? "+" : "") + f.pontos, new GUIStyle(valor) { fontSize = 11 });
                fy += 18;
            }
            y += alt + 8;

            var e = b.Aberto;
            if (e != null)
            {
                // O empréstimo em aberto e a quitação.
                var r = new Rect(a.x, y, a.width, 112);
                GUI.Box(r, GUIContent.none, cartao);
                GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), e.atrasado ? "Empréstimo em atraso" : "Empréstimo em aberto",
                    new GUIStyle(texto) { fontStyle = FontStyle.Bold, normal = { textColor = e.atrasado ? new Color(1f, 0.55f, 0.5f) : Color.white } });
                GUI.Label(new Rect(r.x + 14, r.y + 30, r.width - 28, 50),
                    $"Pegou {e.principal.ToString("N2", Formato.Br)} · juros {e.juros.ToString("N2", Formato.Br)} ({e.jurosBps / 100f:0.#}%)" +
                    (e.multa > 0 ? $" · multa {e.multa.ToString("N2", Formato.Br)}" : "") + $"\nVence {e.vence?.ToLocalTime():dd/MM HH:mm}", new GUIStyle(mudo) { fontSize = 11 });
                GUI.enabled = !b.Ocupado && e.situacao == "open";
                if (GUI.Button(new Rect(r.x + 10, r.y + 74, r.width - 20, 30), $"Quitar {e.devido.ToString("N2", Formato.Br)} THALER", botao)) StartCoroutine(b.Quitar(sessao));
                GUI.enabled = true;
                y += 120;
            }
            else
            {
                // O pedido: o limite e os juros da faixa, o valor e os atalhos.
                var r = new Rect(a.x, y, a.width, 172);
                GUI.Box(r, GUIContent.none, cartao);
                GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), "Empréstimo", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(r.x + 14, r.y + 28, r.width - 28, 32), b.Limite > 0
                    ? $"Limite {b.Limite.ToString("N2", Formato.Br)} THALER · juros {b.JurosBps / 100f:0.#}% em {b.PrazoDias} dias · atraso: 2% ao dia"
                    : "Sua reputação ainda não libera crédito: trabalhe e pague em dia para subir.", new GUIStyle(mudo) { fontSize = 11 });
                GUI.enabled = !b.Ocupado && b.Limite > 0;
                valorBanco = GUI.TextField(new Rect(r.x + 10, r.y + 64, r.width - 20, 30), valorBanco ?? "", 9, campo);
                var q = (r.width - 20 - 16) / 3;
                for (var i = 0; i < 3; i++)
                {
                    var p = new[] { 0.25m, 0.5m, 1m }[i];
                    if (GUI.Button(new Rect(r.x + 10 + i * (q + 8), r.y + 98, q, 20), $"{p * 100:0}%", new GUIStyle(azul) { alignment = TextAnchor.MiddleCenter }))
                        valorBanco = decimal.Floor(b.Limite * p).ToString(CultureInfo.InvariantCulture);
                }
                var ok = LerValor(valorBanco, out var v) && v >= 10 && v <= b.Limite;
                GUI.enabled = GUI.enabled && ok;
                GUI.Label(new Rect(r.x + 14, r.y + 120, r.width - 28, 16), ok ? $"Devolve {(v * (1 + b.JurosBps / 10000m)).ToString("N2", Formato.Br)} em {b.PrazoDias} dias" : "Valor de 10 até o limite", new GUIStyle(mudo) { fontSize = 11 });
                if (GUI.Button(new Rect(r.x + 10, r.y + 138, r.width - 20, 28), ok ? $"Pedir {v.ToString("N0", Formato.Br)} THALER" : "Pedir empréstimo", botao))
                    StartCoroutine(b.PedirEmprestimo(sessao, v));
                GUI.enabled = true;
                y += 180;
            }

            // Os últimos empréstimos.
            var pagos = b.Emprestimos.Where(x => x.situacao == "paid").Take(5).ToList();
            if (pagos.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Histórico", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                y += 22;
                foreach (var x in pagos)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 18), $"{x.pagoEm?.ToLocalTime():dd/MM} · {x.principal.ToString("N2", Formato.Br)} → pago {x.pago.ToString("N2", Formato.Br)}{(x.atrasado ? " (com atraso)" : " em dia")}", new GUIStyle(mudo) { fontSize = 11 });
                    y += 18;
                }
            }
            return y + 8;
        }

        float BancoInvestir(Rect a)
        {
            var b = banco;
            var y = a.y;
            var r = new Rect(a.x, y, a.width, 82 + b.Planos.Count * 24 + 92);
            GUI.Box(r, GUIContent.none, cartao);
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), "Aplicar THALER", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(r.x + 14, r.y + 28, r.width - 28, 48), $"Rende em THALER (mecânica do jogo). De 10 a {b.AplicacaoMaxima.ToString("N0", Formato.Br)} por conta; resgate antes do prazo devolve só o valor aplicado.", new GUIStyle(mudo) { fontSize = 11, wordWrap = true });
            var py = r.y + 78;
            foreach (var p in b.Planos)
            {
                var sel = planoBanco == p.codigo;
                var cor = GUI.color;
                if (sel) GUI.color = new Color(1f, 0.85f, 0.45f);
                if (GUI.Button(new Rect(r.x + 14, py, r.width - 28, 22), $"{(sel ? "●" : "○")} {p.rotulo} · rende {p.taxaBps / 100f:0.#}%", texto)) planoBanco = p.codigo;
                GUI.color = cor;
                py += 24;
            }
            GUI.enabled = !b.Ocupado;
            valorBanco = GUI.TextField(new Rect(r.x + 10, py + 4, r.width - 20, 30), valorBanco ?? "", 9, campo);
            var plano = b.Planos.FirstOrDefault(p => p.codigo == planoBanco);
            var ok = plano != null && LerValor(valorBanco, out var v) && v >= 10 && v <= sessao.Thaler;
            LerValor(valorBanco, out var valorAplicar);
            GUI.enabled = GUI.enabled && ok;
            GUI.Label(new Rect(r.x + 14, py + 38, r.width - 28, 16), ok ? $"Recebe {(valorAplicar * (1 + plano.taxaBps / 10000m)).ToString("N2", Formato.Br)} em {plano.dias} dias" : "Valor de 10 até o seu saldo", new GUIStyle(mudo) { fontSize = 11 });
            if (GUI.Button(new Rect(r.x + 10, py + 56, r.width - 20, 28), ok ? $"Aplicar {valorAplicar.ToString("N0", Formato.Br)} THALER" : "Aplicar", botao))
                StartCoroutine(b.Aplicar(sessao, planoBanco, valorAplicar));
            GUI.enabled = true;
            y += r.height + 8;

            GUI.Label(new Rect(a.x, y, a.width, 20), "Suas aplicações", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            y += 24;
            var ativas = b.Aplicacoes.Where(i => i.situacao == "active").ToList();
            if (ativas.Count == 0) GUI.Label(new Rect(a.x, y, a.width, 20), "Nenhuma aplicação ativa.", mudo);
            foreach (var i in ativas)
            {
                var c = new Rect(a.x, y, a.width, 74);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 12, c.y + 6, c.width - 24, 18), $"{i.rotulo} · {i.principal.ToString("N2", Formato.Br)} THALER", new GUIStyle(texto) { fontSize = 12, fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(c.x + 12, c.y + 24, c.width - 24, 16), i.vencida ? $"Venceu: rende {i.rendimento.ToString("N2", Formato.Br)}" : $"Vence {i.vence?.ToLocalTime():dd/MM HH:mm} · rende {i.taxaBps / 100f:0.#}%", new GUIStyle(mudo) { fontSize = 11 });
                GUI.enabled = !b.Ocupado;
                if (GUI.Button(new Rect(c.x + 10, c.y + 44, c.width - 20, 24), i.vencida ? "Resgatar com rendimento" : "Resgatar sem rendimento", i.vencida ? botao : botaoCinza))
                    StartCoroutine(b.Resgatar(sessao, i.id));
                GUI.enabled = true;
                y += 80;
            }
            return y + 8;
        }

        float BancoCambio(Rect a)
        {
            var b = banco;
            var y = a.y;
            var r = new Rect(a.x, y, a.width, 214);
            GUI.Box(r, GUIContent.none, cartao);
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), "Câmbio", new GUIStyle(texto) { fontStyle = FontStyle.Bold });
            if (!b.CambioLigado)
            {
                GUI.Label(new Rect(r.x + 14, r.y + 30, r.width - 28, 40), "O câmbio está fechado agora.", mudo);
                return y + r.height;
            }
            GUI.Label(new Rect(r.x + 14, r.y + 28, r.width - 28, 20), $"1 SCITY = {b.ThalerPorScity.ToString("N2", Formato.Br)} THALER", new GUIStyle(texto) { fontSize = 15, normal = { textColor = OuroBanco } });
            var py = r.y + 54;
            foreach (var (dir, nome) in new[] { ("scity_to_thaler", "SCITY → THALER"), ("thaler_to_scity", "THALER → SCITY") })
            {
                var sel = direcaoCambio == dir;
                var cor = GUI.color;
                if (sel) GUI.color = new Color(1f, 0.85f, 0.45f);
                if (GUI.Button(new Rect(r.x + 14, py, r.width - 28, 22), $"{(sel ? "●" : "○")} {nome}", texto)) direcaoCambio = dir;
                GUI.color = cor;
                py += 24;
            }
            GUI.enabled = !b.Ocupado;
            valorBanco = GUI.TextField(new Rect(r.x + 10, py + 6, r.width - 20, 30), valorBanco ?? "", 9, campo);
            var deScity = direcaoCambio == "scity_to_thaler";
            var saldo = deScity ? sessao.Scity : sessao.Thaler;
            var ok = LerValor(valorBanco, out var v) && v >= 1 && v == decimal.Floor(v) && v <= saldo;
            var taxa = (decimal)b.ThalerPorScity;
            var recebe = deScity ? v * taxa : taxa > 0 ? v / taxa * (1 - b.SpreadSaidaBps / 10000m) : 0;
            GUI.Label(new Rect(r.x + 14, py + 40, r.width - 28, 18), ok ? $"Recebe cerca de {recebe.ToString("N2", Formato.Br)} {(deScity ? "THALER" : "SCITY")}" + (deScity ? "" : $" (taxa {b.SpreadSaidaBps / 100f:0.#}%)") : $"Valor inteiro até {saldo.ToString("N0", Formato.Br)} {(deScity ? "SCITY" : "THALER")}", new GUIStyle(mudo) { fontSize = 11 });
            GUI.enabled = GUI.enabled && ok;
            if (GUI.Button(new Rect(r.x + 10, py + 62, r.width - 20, 30), "Converter", botao)) StartCoroutine(b.Converter(sessao, direcaoCambio, v));
            GUI.enabled = true;
            return y + r.height + 8;
        }

        GUIStyle cartaoBanco;

        static bool LerValor(string s, out decimal v) =>
            decimal.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out v) && v > 0;

        string NomePonto(int? i) =>
            i is int k && linhasOnibus && k >= 0 && k < linhasOnibus.Pontos.Count ? linhasOnibus.Pontos[k].nome : $"ponto {i}";

        /// <summary>O EWgo: a marca no alto e o aviso de que as corridas chegam ao Unity numa próxima etapa.</summary>
        void Ewgo(Rect a)
        {
            var y = Cabecalho(a, "");
            // A logo do EWgo e o "por EventosWeb" com a marca da EventosWeb, como no site.
            var logo = new Rect(a.x, y - 44, 150, 36);
            if (Marca("ewgo-logo")) GUI.DrawTexture(logo, Marca("ewgo-logo"), ScaleMode.ScaleToFit);
            if (Marca("ewgo-icone")) GUI.DrawTexture(new Rect(a.x, y - 2, 12, 14), Marca("ewgo-icone"), ScaleMode.ScaleToFit);
            GUI.Label(new Rect(a.x + 16, y - 3, a.width, 16), "por EventosWeb", new GUIStyle(mudo) { fontSize = 10 });
            y += 24;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Carro por aplicativo", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 26;
            GUI.Box(new Rect(a.x, y, a.width, 84), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 10, a.width - 28, 68), "As corridas chegam ao Unity numa próxima etapa: o orçamento pelo game-core, o motorista e a viagem.", texto);
        }

        /// <summary>
        /// A Loja de apps internos (em breve): música, vídeos e minigames com prêmios. Por enquanto, a vitrine com o
        /// destaque e as categorias.
        /// </summary>
        void Loja(Rect a)
        {
            var y = Cabecalho(a, "Loja");
            // O destaque, como o cartão grande da aba Hoje.
            var destaque = new Rect(a.x, y, a.width, 150);
            GUI.Box(destaque, GUIContent.none, cartaoDestaque);
            GUI.Label(new Rect(destaque.x + 14, destaque.y + 12, destaque.width - 28, 16), "EM BREVE", new GUIStyle(mudo) { fontSize = 11, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1, 1, 1, 0.75f) } });
            GUI.Label(new Rect(destaque.x + 14, destaque.y + 30, destaque.width - 80, 56), "Minigames que dão prêmios", new GUIStyle(titulo) { fontSize = 20 });
            GUI.Label(new Rect(destaque.x + 14, destaque.y + 92, destaque.width - 28, 50), "Jogue dentro do celular e ganhe THALER e itens da cidade.", new GUIStyle(texto) { fontSize = 12, normal = { textColor = new Color(1, 1, 1, 0.85f) } });
            GUI.DrawTexture(new Rect(destaque.xMax - 60, destaque.y + 34, 44, 44), VisualCelular.Simbolo("jogo"));
            y += 162;
            GUI.Label(new Rect(a.x, y, a.width, 22), "Categorias", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 16 });
            y += 28;
            foreach (var (id, nome, nota, cor) in new[]
            {
                ("musica", "Música", "Rádios e playlists", corMusica),
                ("video", "Vídeos", "Canais e ao vivo", corVideo),
                ("jogo", "Minigames", "Jogos com prêmios", corJogo),
            })
            {
                var c = new Rect(a.x, y, a.width, 58);
                GUI.Box(c, GUIContent.none, cartao);
                var ic = new Rect(c.x + 10, c.y + 9, 40, 40);
                GUI.Box(ic, GUIContent.none, cor);
                GUI.DrawTexture(new Rect(ic.x + 9, ic.y + 9, 22, 22), VisualCelular.Simbolo(id));
                GUI.Label(new Rect(c.x + 60, c.y + 10, c.width - 140, 20), nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
                GUI.Label(new Rect(c.x + 60, c.y + 30, c.width - 140, 18), nota, new GUIStyle(mudo) { wordWrap = false, clipping = TextClipping.Clip });
                GUI.Label(new Rect(c.xMax - 78, c.y + 17, 68, 24), "EM BREVE", seloEmBreve);
                y += 64;
            }
        }

        // ------------------------------------------------------------ Conversas (no visual do mensageiro verde)

        IEnumerable<ChatBairro.Linha> Da(string qual)
        {
            if (!chat) return Enumerable.Empty<ChatBairro.Linha>();
            return qual == "prefeitura" ? chat.Linhas.Where(l => l.nome == "Prefeitura") : chat.Linhas.Where(l => l.nome != "Prefeitura");
        }

        int NaoLidas(string qual)
        {
            var n = Da(qual).Count(l => !l.sistema || qual == "prefeitura");
            var vistas = qual == "prefeitura" ? vistasPrefeitura : vistasBairro;
            return Mathf.Max(0, n - vistas);
        }

        void MarcarLidas(string qual)
        {
            var n = Da(qual).Count(l => !l.sistema || qual == "prefeitura");
            if (qual == "prefeitura") vistasPrefeitura = n;
            else vistasBairro = n;
        }

        /// <summary>As cores dos nomes no grupo (como num mensageiro: cada pessoa com a sua).</summary>
        static readonly Color[] CoresNome = { Hex(0x53BDEB), Hex(0xFFA06B), Hex(0xA791F2), Hex(0x06CF9C), Hex(0xFF72A1), Hex(0xFFD279) };

        static Color CorDoNome(string nome)
        {
            var hsh = 0;
            foreach (var ch in nome ?? "") hsh = hsh * 31 + ch;
            return CoresNome[Mathf.Abs(hsh) % CoresNome.Length];
        }

        void Conversas(Rect a)
        {
            if (conversa != null)
            {
                Conversa(a);
                return;
            }
            var y = Cabecalho(a, "Conversas");
            if (!chat || !(sessao && sessao.Logado))
            {
                GUI.Label(new Rect(a.x, y, a.width, 60), "Entre no jogo pela aba Jogo, no mapa, para conversar com o bairro.", new GUIStyle(mudo) { normal = { textColor = CinzaZap } });
                return;
            }
            foreach (var (id, nome) in new[] { ("bairro", chat.Bairro >= 0 ? $"Bairro {chat.Bairro + 1}" : "Bairro"), ("prefeitura", "Prefeitura") })
            {
                var ultima = Da(id).LastOrDefault();
                var c = new Rect(a.x, y, a.width, 62);
                if (GUI.Button(c, GUIContent.none, GUIStyle.none))
                {
                    conversa = id;
                    linhasVistas = -1;
                }
                // A foto redonda (a inicial), o nome, a prévia, a hora e as não lidas em verde.
                GUI.Label(new Rect(c.x, c.y + 10, 42, 42), id == "bairro" ? "B" : "P", avatarZap);
                var n = NaoLidas(id);
                var tx = c.x + 52;
                GUI.Label(new Rect(tx, c.y + 12, c.width - 110, 20), nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14, wordWrap = false });
                GUI.Label(new Rect(c.xMax - 60, c.y + 13, 60, 18), ultima?.hora ?? "", new GUIStyle(mudo) { fontSize = 11, alignment = TextAnchor.UpperRight, normal = { textColor = n > 0 ? Hex(0x25D366) : CinzaZap } });
                var previa = ultima == null ? (id == "bairro" ? chat.Estado : "Avisos da Prefeitura aparecem aqui.") : ultima.sistema && id == "bairro" ? ultima.texto : $"{ultima.nome}: {ultima.texto}";
                GUI.Label(new Rect(tx, c.y + 34, c.width - 90, 18), previa, new GUIStyle(mudo) { wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = CinzaZap } });
                if (n > 0) Selo(new Rect(c.xMax - (n > 9 ? 28 : 20), c.y + 34, n > 9 ? 28 : 20, 20), n, seloZap);
                GUI.Box(new Rect(tx, c.yMax, c.width - 52, 1), GUIContent.none, separador);
                y += 64;
            }
        }

        void Conversa(Rect a)
        {
            MarcarLidas(conversa);
            var y = Cabecalho(a, conversa == "prefeitura" ? "Prefeitura" : chat.Bairro >= 0 ? $"Bairro {chat.Bairro + 1}" : "Bairro", "‹ Conversas");
            var linhas = Da(conversa).ToList();
            var caixa = new Rect(a.x - 4, y, a.width + 8, a.yMax - y - (conversa == "bairro" ? 44 : 0));
            var largura = caixa.width - 16;
            // Cada balão: o nome (dos outros), o texto e a hora dentro, embaixo à direita. Até 78% da largura.
            var medidas = new List<(float lb, float ht, float alt)>();
            var total = 0f;
            foreach (var l in linhas)
            {
                if (l.sistema && conversa == "bairro")
                {
                    medidas.Add((0, 0, 28));
                    total += 28;
                    continue;
                }
                var cont = new GUIContent(l.texto);
                var lb = Mathf.Clamp(textoBalao.CalcSize(cont).x + 22, 76, largura * 0.78f);
                if (!l.minha) lb = Mathf.Max(lb, Mathf.Min(largura * 0.78f, textoBalao.CalcSize(new GUIContent(l.nome)).x + 22));
                var ht = textoBalao.CalcHeight(cont, lb - 18);
                var alt = 6 + (l.minha ? 0 : 16) + ht + 14 + 2;
                medidas.Add((lb, ht, alt));
                total += alt + 6;
            }
            if (linhas.Count != linhasVistas)
            {
                linhasVistas = linhas.Count;
                rolagem.y = Mathf.Max(0, total - caixa.height);
            }
            rolagem = GUI.BeginScrollView(caixa, rolagem, new Rect(0, 0, largura, Mathf.Max(total, caixa.height)));
            var ly = 0f;
            for (var i = 0; i < linhas.Count; i++)
            {
                var l = linhas[i];
                var (lb, ht, alt) = medidas[i];
                if (l.sistema && conversa == "bairro")
                {
                    // Aviso do sistema: a pílula escura no meio.
                    var txt = new GUIContent($"{l.texto} · {l.hora}");
                    var lp = Mathf.Min(largura, sistemaZap.CalcSize(txt).x);
                    GUI.Label(new Rect((largura - lp) / 2 + 4, ly + 3, lp, 20), txt, sistemaZap);
                    ly += alt;
                    continue;
                }
                var x = l.minha ? largura - lb + 4 : 4;
                var r = new Rect(x, ly, lb, alt);
                GUI.Box(r, GUIContent.none, l.minha ? balaoMeu : balaoOutro);
                var top = r.y + 6;
                if (!l.minha)
                {
                    GUI.Label(new Rect(r.x + 9, top - 2, r.width - 18, 16), l.nome, new GUIStyle(textoBalao) { fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = false, normal = { textColor = CorDoNome(l.nome) } });
                    top += 16;
                }
                GUI.Label(new Rect(r.x + 9, top, r.width - 18, ht), l.texto, textoBalao);
                GUI.Label(new Rect(r.x + 8, r.yMax - 16, r.width - 16, 14), l.hora, l.minha ? horaMeu : horaBalao);
                ly += alt + 6;
            }
            GUI.EndScrollView();
            if (conversa != "bairro") return;
            // O campo em pílula e o botão redondo verde de enviar (Enter também envia).
            var campoR = new Rect(a.x - 4, a.yMax - 36, a.width - 32, 30);
            GUI.enabled = chat.Conectado;
            GUI.SetNextControlName("celular-msg");
            var enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "celular-msg";
            campoMsg = GUI.TextField(campoR, campoMsg ?? "", 200, campoZap);
            if (string.IsNullOrEmpty(campoMsg) && GUI.GetNameOfFocusedControl() != "celular-msg")
                GUI.Label(new Rect(campoR.x + 12, campoR.y, campoR.width - 20, campoR.height), "Mensagem", new GUIStyle(mudo) { alignment = TextAnchor.MiddleLeft, normal = { textColor = CinzaZap } });
            if (GUI.Button(new Rect(a.xMax - 30, a.yMax - 36, 32, 30), "➤", enviar) || enter)
            {
                chat.Enviar(campoMsg);
                campoMsg = "";
                if (enter) Event.current.Use();
            }
            GUI.enabled = true;
        }

        // ------------------------------------------------------------ Mapas (GPS)

        void Mapas(Rect a)
        {
            var y = Cabecalho(a, "Mapas");
            var aqui = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);
            if (destino.HasValue)
            {
                Navegar(a, y, aqui);
                return;
            }
            GUI.Label(new Rect(a.x, y, a.width, 20), "Para onde?", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            y += 24;
            GUI.SetNextControlName("celular-busca");
            busca = GUI.TextField(new Rect(a.x, y, a.width, 30), busca ?? "", 40, campo);
            if (string.IsNullOrEmpty(busca) && GUI.GetNameOfFocusedControl() != "celular-busca")
                GUI.Label(new Rect(a.x + 12, y, a.width - 20, 30), "Buscar lugar", new GUIStyle(mudo) { alignment = TextAnchor.MiddleLeft });
            y += 38;
            var lista = Lugares.Todos(sessao ? sessao.ProfissaoCodigo : null, cidade)
                .Where(l => string.IsNullOrEmpty(busca) || l.rotulo.ToLowerInvariant().Contains(busca.ToLowerInvariant()))
                .OrderBy(l => Distancia(aqui, l)).ToList();
            if (lista.Count == 0) GUI.Label(new Rect(a.x, y, a.width, 40), "Nenhum lugar com esse nome.", mudo);
            foreach (var l in lista)
            {
                var c = new Rect(a.x, y, a.width, 52);
                GUI.Box(c, GUIContent.none, cartao);
                if (GUI.Button(c, GUIContent.none, GUIStyle.none))
                {
                    destino = l;
                    rota = null;
                    seguindo = false;
                    proximoCalculo = 0;
                }
                GUI.Label(new Rect(c.x + 14, c.y + 7, c.width - 28, 20), l.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(c.x + 14, c.y + 27, c.width - 28, 18), $"{DistanciaTexto(Distancia(aqui, l))} em linha reta", mudo);
                y += 58;
            }
        }

        void Navegar(Rect a, float y, Vector2 aqui)
        {
            var d = destino.Value;
            var dist = rota != null ? Restante(aqui) : Distancia(aqui, d);
            if (dist < 12f)
            {
                GUI.Box(new Rect(a.x, y, a.width, 70), GUIContent.none, cartao);
                GUI.Label(new Rect(a.x + 14, y + 10, a.width - 28, 50), $"Você chegou: {d.rotulo}.", new GUIStyle(texto) { fontSize = 15, fontStyle = FontStyle.Bold });
                if (GUI.Button(new Rect(a.x, y + 80, a.width, 36), "Encerrar", botaoCinza))
                {
                    destino = null;
                    rota = null;
                    seguindo = false;
                }
                return;
            }
            // A seta: o rumo do próximo ponto da rota (ou do destino, sem rota) comparado com o rumo da câmera.
            var mira = rota != null ? rota.pontos[proximo] : new Vector2(d.x, d.z);
            var alvo = CidadePittsburg.ParaUnity(mira.x, 0, mira.y) - streetView.jogador.transform.position;
            alvo.y = 0;
            var frente = Vector3.ProjectOnPlane(cameraMapa.transform.forward, Vector3.up);
            var angulo = Vector3.SignedAngle(frente, alvo, Vector3.up);
            var instrucao = Mathf.Abs(angulo) <= 25 ? "Siga em frente" : Mathf.Abs(angulo) >= 150 ? "Volte" : angulo > 0 ? "Vire à direita" : "Vire à esquerda";
            if (rota != null)
            {
                // A próxima manobra da rota, como no celular.js: "Em 80 m, vire à direita".
                var (tipo, em) = GrafoRuas.ProximaManobra(aqui, rota.pontos, proximo);
                instrucao = tipo == "chegada" ? $"Em {DistanciaTexto(em)}, chegada" : $"Em {DistanciaTexto(em)}, vire à {tipo}";
                if (Mathf.Abs(angulo) >= 150) instrucao = "Volte";
            }
            var faixa = new Rect(a.x, y, a.width, 58);
            GUI.Box(faixa, GUIContent.none, faixaVerde);
            GUI.Label(new Rect(faixa.x + 14, faixa.y + 7, faixa.width - 28, 22), instrucao, new GUIStyle(texto) { fontSize = 18, fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(faixa.x + 14, faixa.y + 31, faixa.width - 28, 20), $"para {d.rotulo}", texto);
            y += 68;
            // A seta grande, girada pelo ângulo.
            var centro = new Vector2(a.center.x, y + 70);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angulo, centro * escala);
            GUI.Label(new Rect(centro.x - 50, centro.y - 50, 100, 100), "▲", new GUIStyle(relogio) { fontSize = 80, normal = { textColor = AzulIos } });
            GUI.matrix = m;
            y += 150;
            var minutos = Mathf.CeilToInt(dist / 1.5f / 60f);
            GUI.Box(new Rect(a.x, y, a.width, 58), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 14, y + 7, a.width - 28, 22), $"{minutos} min · {DistanciaTexto(dist)}", new GUIStyle(texto) { fontSize = 16, fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(a.x + 14, y + 31, a.width - 28, 20), $"chegada em ~{minutos} min · a pé, {(rota != null ? "pelas ruas" : "em linha reta")}", mudo);
            y += 66;
            if (GUI.Button(new Rect(a.x, y, a.width * 0.5f - 4, 36), seguindo ? "Andando..." : "Ir andando", botao))
            {
                if (rota != null) seguindo = true;
                else streetView.jogador.destino = CidadePittsburg.ParaUnity(d.x, CidadePittsburg.AlturaRuas, d.z);
            }
            if (GUI.Button(new Rect(a.x + a.width * 0.5f + 4, y, a.width * 0.5f - 4, 36), "Encerrar", botaoCinza))
            {
                destino = null;
                rota = null;
                seguindo = false;
                streetView.jogador.destino = null;
            }
            y += 44;
            if (rota == null)
                GUI.Label(new Rect(a.x, y, a.width, 40), grafo != null && grafo.Pronto ? "Sem caminho pelas ruas até aqui: a seta aponta em linha reta." : "Carregando o grafo das ruas...", new GUIStyle(mudo) { fontSize = 10 });
        }

        static float Distancia(Vector2 aqui, Lugares.Lugar l) => Vector2.Distance(aqui, new Vector2(l.x, l.z));

        static string DistanciaTexto(float m) => m < 1000 ? $"{Mathf.Round(m / 10) * 10:0} m" : $"{(m / 1000f).ToString("0.0", Formato.Br)} km";
    }
}
