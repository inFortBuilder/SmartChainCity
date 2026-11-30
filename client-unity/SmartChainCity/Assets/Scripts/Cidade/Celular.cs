// O celular do personagem no street view, como no mapa web (celular.js): os painéis do mapa ficam escondidos na rua, e
// o celular traz o essencial deles. Abre no botão "Celular" da barra ou na tecla C; fecha no Esc ou na barra de
// início (num app, a barra volta ao início).
// - Carteira: THALER e SCITY (do economy, como no painel Jogo).
// - Status: a profissão, a raridade, os atributos (0 a 10, educação até 100) e a hora do jogo.
// - Cidade: volta para o mapa visto de cima.
// - Conversas (no dock): o grupo do bairro e os avisos da Prefeitura, com a última mensagem, a hora e as não lidas;
//   na conversa, balões (os seus à direita, em verde; os dos outros à esquerda, em branco, com o nome).
// - Mapas (no dock): "Para onde?" com os lugares do jogo (Lugares.cs); escolhido o destino, a seta, a distância, a
//   chegada estimada a pé e um marcador azul no lugar. "Ir andando" leva o avatar em linha reta. A rota pelas ruas
//   (a do minimapa da web) fica para a etapa do grafo das ruas no Unity.
// - Carro e EWgo: na grade, com o aviso de que chegam com o carro do jogador e as corridas.
//
// Visual de smartphone grande (proporção de 19,5:9, moldura escura, ilha no alto, barra de status, papel de parede em
// gradiente, widget de data e hora, ícones quadrados coloridos, dock e barra de início). Telas dos apps: fundo preto,
// "‹ Início" em azul, título grande e listas em cartões. Feito em IMGUI, como o HUD.
//
// PREMISSAS (as do celular.js): chegada a pé a 1,5 m/s; "chegou" a menos de 12 m; a seta compara o rumo da câmera com
// o rumo do destino (até 25° é "siga em frente").
using System;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public class Celular : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public CidadePittsburg cidade;
        public CameraMapa cameraMapa;
        public CicloDia ciclo;
        public Sessao sessao;
        public ChatBairro chat;
        public GrafoRuas grafo;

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

        GUIStyle tela, titulo, texto, mudo, azul, cartao, icone, rotuloIcone, balaoMeu, balaoOutro, nomeBalao, relogio, data, barraStatus, valor;
        Texture2D fundoPreto, papel, moldura, cinza, verde, branco, barraFundo, barraCheia;

        static Texture2D Cor(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        static Texture2D Gradiente(Color a, Color b)
        {
            var t = new Texture2D(1, 64) { wrapMode = TextureWrapMode.Clamp };
            for (var i = 0; i < 64; i++) t.SetPixel(0, i, Color.Lerp(b, a, i / 63f));
            t.Apply();
            return t;
        }

        void Estilos()
        {
            if (tela != null) return;
            fundoPreto = Cor(Color.black);
            papel = Gradiente(new Color(0.24f, 0.3f, 0.78f), new Color(0.56f, 0.22f, 0.6f));
            moldura = Cor(new Color(0.09f, 0.09f, 0.1f));
            cinza = Cor(new Color(0.11f, 0.11f, 0.12f));
            verde = Cor(new Color(0.2f, 0.73f, 0.35f));
            branco = Cor(new Color(0.92f, 0.92f, 0.94f));
            barraFundo = Cor(new Color(1, 1, 1, 0.15f));
            barraCheia = Cor(new Color(0.2f, 0.78f, 0.35f));
            tela = new GUIStyle { normal = { background = fundoPreto } };
            titulo = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            texto = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, normal = { textColor = Color.white } };
            mudo = new GUIStyle(texto) { fontSize = 12, normal = { textColor = new Color(0.6f, 0.6f, 0.65f) } };
            valor = new GUIStyle(texto) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            azul = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = new Color(0.04f, 0.52f, 1f) }, hover = { textColor = new Color(0.4f, 0.7f, 1f) } };
            cartao = new GUIStyle { normal = { background = cinza }, padding = new RectOffset(12, 12, 10, 10) };
            icone = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white }, hover = { textColor = Color.white }, active = { textColor = Color.white } };
            rotuloIcone = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.UpperCenter, normal = { textColor = Color.white } };
            balaoMeu = new GUIStyle(texto) { padding = new RectOffset(10, 10, 6, 6), normal = { background = verde, textColor = Color.white } };
            balaoOutro = new GUIStyle(texto) { padding = new RectOffset(10, 10, 6, 6), normal = { background = branco, textColor = Color.black } };
            nomeBalao = new GUIStyle(mudo) { fontSize = 11, fontStyle = FontStyle.Bold };
            relogio = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            data = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1, 1, 1, 0.85f) } };
            barraStatus = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        }

        static readonly Dictionary<string, Texture2D> coresIcone = new Dictionary<string, Texture2D>();

        Texture2D CorIcone(string id)
        {
            if (coresIcone.TryGetValue(id, out var t)) return t;
            var c = id switch
            {
                "carteira" => new Color(0.13f, 0.6f, 0.33f),
                "status" => new Color(0.95f, 0.55f, 0.15f),
                "cidade" => new Color(0.2f, 0.45f, 0.95f),
                "carro" => new Color(0.86f, 0.22f, 0.25f),
                "ewgo" => new Color(0.1f, 0.1f, 0.12f),
                "conversas" => new Color(0.2f, 0.78f, 0.35f),
                "mapas" => new Color(0.25f, 0.55f, 0.95f),
                _ => Color.gray,
            };
            t = Cor(c);
            coresIcone[id] = t;
            return t;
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
            var b = new Rect(w - 120, 18, 100, 30);
            if (GUI.Button(b, Aberto ? "Fechar (C)" : "Celular (C)")) { if (Aberto) Fechar(); else Abrir(); }
            if (!Aberto)
            {
                AreaNaTela = new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala);
                return;
            }
            var altura = Mathf.Min(640f, h - 80f);
            var largura = altura * 9f / 19.5f;
            var f = new Rect(w - largura - 24, h - altura - 16, largura, altura);
            AreaNaTela = new Rect(Mathf.Min(f.x, b.x) * escala, b.y * escala, (w - Mathf.Min(f.x, b.x)) * escala, (f.yMax - b.y) * escala);

            // Moldura e tela.
            GUI.DrawTexture(new Rect(f.x - 6, f.y - 6, f.width + 12, f.height + 12), moldura);
            var t = f;
            GUI.DrawTexture(t, app == null ? papel : fundoPreto);
            // Ilha no alto e barra de status.
            GUI.DrawTexture(new Rect(t.center.x - 40, t.y + 8, 80, 22), fundoPreto);
            GUI.Label(new Rect(t.x + 18, t.y + 8, 60, 22), HoraDoJogo(), barraStatus);
            GUI.Label(new Rect(t.xMax - 80, t.y + 8, 66, 22), "5G  100%", new GUIStyle(barraStatus) { alignment = TextAnchor.UpperRight });
            var area = new Rect(t.x + 12, t.y + 40, t.width - 24, t.height - 64);
            switch (app)
            {
                case null: Inicio(area); break;
                case "carteira": Carteira(area); break;
                case "status": Status(area); break;
                case "cidade": CidadeApp(area); break;
                case "carro": EmBreve(area, "Carro", "Chamar o seu carro chega no Unity com o carro do jogador (a mesma etapa da direção)."); break;
                case "ewgo": EmBreve(area, "EWgo", "O carro por aplicativo chega no Unity com as corridas: o orçamento pelo game-core, o motorista e a viagem."); break;
                case "conversas": Conversas(area); break;
                case "mapas": Mapas(area); break;
            }
            // Barra de início: num app, volta ao início; no início, fecha.
            if (GUI.Button(new Rect(t.center.x - 60, t.yMax - 16, 120, 8), GUIContent.none, new GUIStyle { normal = { background = branco } }))
            {
                if (app == null) Fechar();
                else if (conversa != null) conversa = null;
                else app = null;
                GUIUtility.keyboardControl = 0;
            }
        }

        string HoraDoJogo()
        {
            var hora = ciclo ? ciclo.hora : DateTime.Now.Hour + DateTime.Now.Minute / 60f;
            var hh = Mathf.FloorToInt(hora);
            return $"{hh:00}:{Mathf.FloorToInt((hora - hh) * 60):00}";
        }

        static readonly string[] Dias = { "domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado" };
        static readonly string[] Meses = { "jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez" };

        void Inicio(Rect a)
        {
            // Widget de data e hora.
            var hoje = DateTime.Now;
            GUI.Label(new Rect(a.x, a.y + 16, a.width, 22), $"{Dias[(int)hoje.DayOfWeek]}, {hoje.Day} de {Meses[hoje.Month - 1]}", data);
            GUI.Label(new Rect(a.x, a.y + 36, a.width, 60), HoraDoJogo(), relogio);
            GUI.Label(new Rect(a.x, a.y + 94, a.width, 20), ciclo && ciclo.Noite ? "Noite em Pittsburg" : "Dia em Pittsburg", data);
            // Grade de apps.
            var apps = new[] { ("carteira", "Carteira", "$"), ("status", "Status", "+"), ("cidade", "Cidade", "C"), ("carro", "Carro", "P"), ("ewgo", "EWgo", "E") };
            var lado = 58f;
            var colunas = 4;
            var passo = (a.width - colunas * lado) / (colunas + 1);
            for (var i = 0; i < apps.Length; i++)
            {
                var (id, nome, letra) = apps[i];
                var x = a.x + passo + (i % colunas) * (lado + passo);
                var y = a.y + 140 + (i / colunas) * (lado + 30);
                if (BotaoIcone(new Rect(x, y, lado, lado), id, letra)) Abrir(id);
                GUI.Label(new Rect(x - 10, y + lado + 2, lado + 20, 18), nome, rotuloIcone);
            }
            // Dock de vidro: Conversas e Mapas.
            var dock = new Rect(a.x + 8, a.yMax - 92, a.width - 16, 84);
            GUI.DrawTexture(dock, barraFundo);
            var naoLidas = NaoLidas("bairro") + NaoLidas("prefeitura");
            if (BotaoIcone(new Rect(dock.center.x - lado - 14, dock.y + 6, lado, lado), "conversas", "···")) Abrir("conversas");
            GUI.Label(new Rect(dock.center.x - lado - 24, dock.y + lado + 6, lado + 20, 16), "Conversas", rotuloIcone);
            if (naoLidas > 0) Selo(new Rect(dock.center.x - 30, dock.y + 4, 22, 22), naoLidas);
            if (BotaoIcone(new Rect(dock.center.x + 14, dock.y + 6, lado, lado), "mapas", "M")) Abrir("mapas");
            GUI.Label(new Rect(dock.center.x + 4, dock.y + lado + 6, lado + 20, 16), "Mapas", rotuloIcone);
        }

        bool BotaoIcone(Rect r, string id, string letra)
        {
            var s = new GUIStyle(icone) { normal = { background = CorIcone(id), textColor = Color.white }, hover = { background = CorIcone(id), textColor = Color.white }, active = { background = CorIcone(id), textColor = Color.white } };
            return GUI.Button(r, letra, s);
        }

        void Selo(Rect r, int n)
        {
            GUI.DrawTexture(r, Cor(new Color(1f, 0.23f, 0.19f)));
            GUI.Label(r, n > 99 ? "99+" : n.ToString(), new GUIStyle(rotuloIcone) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold });
        }

        void Abrir(string id)
        {
            app = id;
            conversa = null;
            rolagem = Vector2.zero;
            if (id == "carteira" && sessao && sessao.Logado) sessao.Recarregar();
        }

        /// <summary>Cabeçalho dos apps: "‹ Início" em azul e o título grande. Devolve o y do conteúdo.</summary>
        float Cabecalho(Rect a, string nome, string voltar = "‹ Início")
        {
            if (GUI.Button(new Rect(a.x, a.y, 120, 22), voltar, azul))
            {
                if (conversa != null) conversa = null;
                else app = null;
                GUIUtility.keyboardControl = 0;
            }
            GUI.Label(new Rect(a.x, a.y + 24, a.width, 34), nome, titulo);
            return a.y + 66;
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
                var c = new Rect(a.x, y, a.width, 70);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 12, c.y + 8, 120, 20), moeda, mudo);
                GUI.Label(new Rect(c.x + 12, c.y + 26, c.width - 24, 30), v.ToString("N2", Formato.Br), new GUIStyle(titulo) { fontSize = 22 });
                GUI.Label(new Rect(c.x + 12, c.y + 50, c.width - 24, 18), nota, new GUIStyle(mudo) { fontSize = 10 });
                y += 78;
            }
            GUI.enabled = !sessao.Ocupado;
            if (GUI.Button(new Rect(a.x, y + 4, a.width, 30), sessao.Ocupado ? "Atualizando..." : "Atualizar")) sessao.Recarregar();
            GUI.enabled = true;
        }

        void Status(Rect a)
        {
            var y = Cabecalho(a, "Status");
            if (!Logado(a, ref y)) return;
            var c = new Rect(a.x, y, a.width, 64);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 12, c.y + 8, c.width - 24, 22), sessao.Profissao ?? "Sem avatar", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 12, c.y + 32, c.width - 24, 20), $"{sessao.AvatarNome ?? "—"} · {HoraDoJogo()} · {(ciclo && ciclo.Noite ? "noite" : "dia")}", mudo);
            y += 72;
            if (sessao.Atributos == null) return;
            var linhas = sessao.Atributos.Count * 24 + 16;
            GUI.Box(new Rect(a.x, y, a.width, linhas), GUIContent.none, cartao);
            y += 8;
            foreach (var kv in sessao.Atributos)
            {
                var v = kv.Value is double d ? d : 0;
                var max = kv.Key == "education" ? 100 : 10;
                GUI.Label(new Rect(a.x + 12, y, 90, 20), NomeAtributo(kv.Key), mudo);
                var barra = new Rect(a.x + 100, y + 7, a.width - 150, 7);
                GUI.DrawTexture(barra, barraFundo);
                GUI.DrawTexture(new Rect(barra.x, barra.y, barra.width * Mathf.Clamp01((float)(v / max)), barra.height), barraCheia);
                GUI.Label(new Rect(a.xMax - 48, y, 38, 20), $"{v:0}", valor);
                y += 24;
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
            GUI.Label(new Rect(a.x, y, a.width, 40), "Volta para o mapa visto de cima, com os painéis Jogo e Camadas e o Mercado.", mudo);
            if (GUI.Button(new Rect(a.x, y + 50, a.width, 34), "Voltar ao mapa"))
            {
                Fechar();
                streetView.Sair();
            }
        }

        void EmBreve(Rect a, string nome, string aviso)
        {
            var y = Cabecalho(a, nome);
            GUI.Box(new Rect(a.x, y, a.width, 80), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 12, y + 10, a.width - 24, 64), aviso, texto);
        }

        // ------------------------------------------------------------ Conversas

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
                GUI.Label(new Rect(a.x, y, a.width, 60), "Entre no jogo pela aba Jogo, no mapa, para conversar com o bairro.", mudo);
                return;
            }
            foreach (var (id, nome) in new[] { ("bairro", chat.Bairro >= 0 ? $"Bairro {chat.Bairro + 1}" : "Bairro"), ("prefeitura", "Prefeitura") })
            {
                var ultima = Da(id).LastOrDefault();
                var c = new Rect(a.x, y, a.width, 60);
                if (GUI.Button(c, GUIContent.none, cartao))
                {
                    conversa = id;
                    linhasVistas = -1;
                }
                GUI.Label(new Rect(c.x + 12, c.y + 8, c.width - 70, 20), nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(c.xMax - 60, c.y + 8, 50, 18), ultima?.hora ?? "", new GUIStyle(mudo) { alignment = TextAnchor.UpperRight });
                var previa = ultima == null ? (id == "bairro" ? chat.Estado : "Avisos da Prefeitura aparecem aqui.") : ultima.sistema && id == "bairro" ? ultima.texto : $"{ultima.nome}: {ultima.texto}";
                GUI.Label(new Rect(c.x + 12, c.y + 30, c.width - 50, 20), previa, mudo);
                var n = NaoLidas(id);
                if (n > 0) Selo(new Rect(c.xMax - 34, c.y + 30, 22, 20), n);
                y += 66;
            }
        }

        void Conversa(Rect a)
        {
            MarcarLidas(conversa);
            var y = Cabecalho(a, conversa == "prefeitura" ? "Prefeitura" : chat.Bairro >= 0 ? $"Bairro {chat.Bairro + 1}" : "Bairro", "‹ Conversas");
            var linhas = Da(conversa).ToList();
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - (conversa == "bairro" ? 44 : 0));
            var largura = caixa.width - 16;
            // Alturas dos balões (até 75% da largura).
            var alturas = new List<float>();
            var total = 0f;
            foreach (var l in linhas)
            {
                var estilo = l.minha ? balaoMeu : balaoOutro;
                var hl = l.sistema && conversa == "bairro" ? 22 : estilo.CalcHeight(new GUIContent(l.texto), largura * 0.75f) + (l.minha ? 18 : 32);
                alturas.Add(hl);
                total += hl;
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
                if (l.sistema && conversa == "bairro")
                {
                    GUI.Label(new Rect(0, ly, largura, 20), $"{l.texto} · {l.hora}", new GUIStyle(mudo) { alignment = TextAnchor.MiddleCenter, fontSize = 11 });
                }
                else
                {
                    var estilo = l.minha ? balaoMeu : balaoOutro;
                    var lb = Mathf.Min(largura * 0.75f, estilo.CalcSize(new GUIContent(l.texto)).x + 4);
                    var hb = estilo.CalcHeight(new GUIContent(l.texto), lb);
                    var x = l.minha ? largura - lb : 0;
                    var top = ly;
                    if (!l.minha)
                    {
                        GUI.Label(new Rect(4, ly, largura, 14), l.nome, nomeBalao);
                        top += 14;
                    }
                    GUI.Label(new Rect(x, top, lb, hb), l.texto, estilo);
                    GUI.Label(new Rect(x, top + hb, lb, 14), l.hora, new GUIStyle(mudo) { fontSize = 10, alignment = l.minha ? TextAnchor.UpperRight : TextAnchor.UpperLeft });
                }
                ly += alturas[i];
            }
            GUI.EndScrollView();
            if (conversa != "bairro") return;
            // O campo e o botão redondo de enviar (Enter também envia).
            var campo = new Rect(a.x, a.yMax - 36, a.width - 44, 30);
            GUI.enabled = chat.Conectado;
            GUI.SetNextControlName("celular-msg");
            var enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "celular-msg";
            campoMsg = GUI.TextField(campo, campoMsg ?? "", 200);
            if (GUI.Button(new Rect(a.xMax - 36, a.yMax - 36, 36, 30), "↑", new GUIStyle(icone) { fontSize = 16, normal = { background = CorIcone("conversas"), textColor = Color.white } }) || enter)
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
            busca = GUI.TextField(new Rect(a.x, y, a.width, 26), busca ?? "", 40);
            y += 32;
            var lista = Lugares.Todos(sessao ? sessao.ProfissaoCodigo : null, cidade)
                .Where(l => string.IsNullOrEmpty(busca) || l.rotulo.ToLowerInvariant().Contains(busca.ToLowerInvariant()))
                .OrderBy(l => Distancia(aqui, l)).ToList();
            if (lista.Count == 0) GUI.Label(new Rect(a.x, y, a.width, 40), "Nenhum lugar com esse nome.", mudo);
            foreach (var l in lista)
            {
                var c = new Rect(a.x, y, a.width, 50);
                if (GUI.Button(c, GUIContent.none, cartao))
                {
                    destino = l;
                    rota = null;
                    seguindo = false;
                    proximoCalculo = 0;
                }
                GUI.Label(new Rect(c.x + 12, c.y + 6, c.width - 24, 20), l.rotulo, new GUIStyle(texto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(c.x + 12, c.y + 26, c.width - 24, 18), $"{DistanciaTexto(Distancia(aqui, l))} em linha reta", mudo);
                y += 56;
            }
        }

        void Navegar(Rect a, float y, Vector2 aqui)
        {
            var d = destino.Value;
            var dist = rota != null ? Restante(aqui) : Distancia(aqui, d);
            if (dist < 12f)
            {
                GUI.Box(new Rect(a.x, y, a.width, 70), GUIContent.none, cartao);
                GUI.Label(new Rect(a.x + 12, y + 10, a.width - 24, 50), $"Você chegou: {d.rotulo}.", new GUIStyle(texto) { fontSize = 15, fontStyle = FontStyle.Bold });
                if (GUI.Button(new Rect(a.x, y + 80, a.width, 32), "Encerrar"))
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
            var faixa = new Rect(a.x, y, a.width, 56);
            GUI.DrawTexture(faixa, verde);
            GUI.Label(new Rect(faixa.x + 12, faixa.y + 6, faixa.width - 24, 22), instrucao, new GUIStyle(texto) { fontSize = 18, fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(faixa.x + 12, faixa.y + 30, faixa.width - 24, 20), $"para {d.rotulo}", texto);
            y += 66;
            // A seta grande, girada pelo ângulo.
            var centro = new Vector2(a.center.x, y + 70);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angulo, centro * escala);
            GUI.Label(new Rect(centro.x - 50, centro.y - 50, 100, 100), "▲", new GUIStyle(relogio) { fontSize = 80, normal = { textColor = new Color(0.25f, 0.55f, 0.95f) } });
            GUI.matrix = m;
            y += 150;
            var minutos = Mathf.CeilToInt(dist / 1.5f / 60f);
            GUI.Box(new Rect(a.x, y, a.width, 56), GUIContent.none, cartao);
            GUI.Label(new Rect(a.x + 12, y + 6, a.width - 24, 22), $"{minutos} min · {DistanciaTexto(dist)}", new GUIStyle(texto) { fontSize = 16, fontStyle = FontStyle.Bold });
            GUI.Label(new Rect(a.x + 12, y + 30, a.width - 24, 20), $"chegada em ~{minutos} min · a pé, {(rota != null ? "pelas ruas" : "em linha reta")}", mudo);
            y += 64;
            if (GUI.Button(new Rect(a.x, y, a.width * 0.5f - 4, 32), seguindo ? "Andando..." : "Ir andando"))
            {
                if (rota != null) seguindo = true;
                else streetView.jogador.destino = CidadePittsburg.ParaUnity(d.x, CidadePittsburg.AlturaRuas, d.z);
            }
            if (GUI.Button(new Rect(a.x + a.width * 0.5f, y, a.width * 0.5f, 32), "Encerrar"))
            {
                destino = null;
                rota = null;
                seguindo = false;
                streetView.jogador.destino = null;
            }
            y += 40;
            if (rota == null)
                GUI.Label(new Rect(a.x, y, a.width, 40), grafo != null && grafo.Pronto ? "Sem caminho pelas ruas até aqui: a seta aponta em linha reta." : "Carregando o grafo das ruas...", new GUIStyle(mudo) { fontSize = 10 });
        }

        static float Distancia(Vector2 aqui, Lugares.Lugar l) => Vector2.Distance(aqui, new Vector2(l.x, l.z));

        static string DistanciaTexto(float m) => m < 1000 ? $"{Mathf.Round(m / 10) * 10:0} m" : $"{(m / 1000f).ToString("0.0", Formato.Br)} km";
    }
}
