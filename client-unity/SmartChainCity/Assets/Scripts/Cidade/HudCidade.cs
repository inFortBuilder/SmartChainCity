// O HUD de Pittsburg, com os painéis do mapa web (docs/proposta-cidade-realista/pittsburg.html):
// - a barra de cima: o nome da cidade e o resumo (km de base, MB, lotes e bairros);
// - "Camadas" à esquerda: Ruas, Água, Uso do solo, Ferrovias, Terreno e Lotes, e "Ir ao Centro Administrativo";
// - a ficha do lote à direita (clique num lote): situação, bairro, zona, área, gabarito, coeficiente, recuo, área
//   construível e preço;
// - o boneco no canto de baixo: um clique nele e outro numa rua do mapa entram no street view;
// - no street view, a barra com "Voltar ao mapa" e os comandos.
//
// Feito em IMGUI (OnGUI), sem prefab: a cena se monta inteira pelo menu do Editor.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class HudCidade : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public CameraMapa cameraMapa;
        public StreetViewCidade streetView;
        public Material materialDestaque;

        static readonly CultureInfo Br = CulturaBr();

        /// <summary>pt-BR; no navegador (WebGL), sem os dados de cultura, um formato com o mesmo ponto e a mesma vírgula.</summary>
        static CultureInfo CulturaBr()
        {
            try { return new CultureInfo("pt-BR"); }
            catch (CultureNotFoundException)
            {
                var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                c.NumberFormat.NumberDecimalSeparator = ",";
                c.NumberFormat.NumberGroupSeparator = ".";
                return c;
            }
        }
        static readonly Dictionary<string, bool> ligadas = new Dictionary<string, bool>();

        static readonly (string chave, string rotulo)[] Lista =
        {
            ("roads", "Ruas"), ("water", "Água"), ("land", "Uso do solo"), ("rail", "Ferrovias"), ("ground", "Terreno"), ("lotes", "Lotes"),
        };

        /// <summary>A camada está ligada no painel (todas começam ligadas).</summary>
        public static bool CamadaLigada(string chave) => !ligadas.TryGetValue(chave, out var v) || v;

        public int LoteEscolhido { get; private set; } = -1;
        LineRenderer destaque;
        bool enquadrou;
        readonly List<Rect> paineis = new List<Rect>();
        GUIStyle painel, titulo, texto, mudo, botao, botaoAzul, rotulo, valor, cabecalho;
        float escala = 1f;

        void Start()
        {
            if (cameraMapa) cameraMapa.AoClicar = Clicou;
            CameraMapa.PainelEm = PainelEm;
            // ?email= na URL já preenche o e-mail do login (um link de convite, por exemplo).
            campoEmail = SmartChainCity.Servicos.Api.Parametro("email") ?? "";
            var go = new GameObject("Destaque do lote");
            go.transform.SetParent(transform, false);
            destaque = go.AddComponent<LineRenderer>();
            destaque.loop = true;
            destaque.widthMultiplier = 1.2f;
            destaque.sharedMaterial = materialDestaque;
            destaque.startColor = destaque.endColor = Color.white;
            destaque.enabled = false;
        }

        void Update()
        {
            if (!enquadrou && cidade && cidade.Pronto && cameraMapa)
            {
                cameraMapa.Enquadrar(cidade.Centro);
                enquadrou = true;
            }
            // O contorno do lote escolhido engrossa com a distância, para continuar visível de longe.
            if (destaque.enabled && cameraMapa)
                destaque.widthMultiplier = Mathf.Clamp(cameraMapa.distancia * 0.004f, 0.4f, 20f);
        }

        void Clicou(Vector2 tela)
        {
            if (!cidade || !cidade.Pronto) return;
            if (streetView && streetView.Escolhendo)
            {
                if (cameraMapa.PontoNoPlano(tela, CidadePittsburg.AlturaRuas, out var p)) streetView.Entrar(p);
                return;
            }
            if (cameraMapa.PontoNoPlano(tela, CidadePittsburg.AlturaLotes, out var q)) Escolher(cidade.LoteEm(q));
        }

        public void Escolher(int i)
        {
            LoteEscolhido = i;
            destaque.enabled = i >= 0;
            if (i < 0) return;
            var c = cidade.Contorno(i);
            destaque.positionCount = c.Length;
            destaque.SetPositions(c);
        }

        void IrAoCentro()
        {
            var c = cidade.CivicoInfo;
            if (c?.centro == null) return;
            // Como no mapa web: o alvo a 110 m de altura, a câmera a ~800 m.
            cameraMapa.IrPara(CidadePittsburg.ParaUnity(c.centro[0], 110, c.centro[1]), 800f);
            if (c.lotes != null && c.lotes.Length > 0) Escolher(c.lotes[0]);
        }

        // ------------------------------------------------------------ estilos

        static Texture2D Cor(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        void Estilos()
        {
            if (painel != null) return;
            painel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(14, 14, 12, 12), normal = { background = Cor(new Color(0.06f, 0.09f, 0.16f, 0.88f)) } };
            titulo = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            cabecalho = new GUIStyle(titulo) { fontSize = 17 };
            texto = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.86f, 0.89f, 0.94f) } };
            mudo = new GUIStyle(texto) { normal = { textColor = new Color(0.6f, 0.65f, 0.73f) } };
            rotulo = new GUIStyle(texto) { normal = { textColor = new Color(0.6f, 0.65f, 0.73f) } };
            valor = new GUIStyle(texto) { alignment = TextAnchor.UpperRight, wordWrap = false, normal = { textColor = Color.white } };
            botao = new GUIStyle(GUI.skin.button) { fontSize = 12, padding = new RectOffset(10, 10, 6, 6), normal = { background = Cor(new Color(0.16f, 0.2f, 0.28f)), textColor = Color.white }, hover = { background = Cor(new Color(0.22f, 0.27f, 0.36f)), textColor = Color.white } };
            minha = new GUIStyle(texto) { normal = { textColor = new Color(0.55f, 0.86f, 0.42f) } };
            cartao = new GUIStyle(GUI.skin.box) { normal = { background = Cor(new Color(1f, 1f, 1f, 0.05f)) } };
            preco = new GUIStyle(texto) { fontStyle = FontStyle.Bold, wordWrap = false, normal = { textColor = new Color(0.98f, 0.75f, 0.14f) } };
            fundoBarra = Cor(new Color(1f, 1f, 1f, 0.12f));
            cheioBarra = Cor(new Color(0.55f, 0.86f, 0.05f));
            botaoAzul = new GUIStyle(botao) { fontStyle = FontStyle.Bold, normal = { background = Cor(new Color(0.23f, 0.51f, 0.96f)), textColor = Color.white }, hover = { background = Cor(new Color(0.15f, 0.39f, 0.92f)), textColor = Color.white } };
        }

        Rect Painel(Rect r)
        {
            paineis.Add(new Rect(r.x * escala, r.y * escala, r.width * escala, r.height * escala));
            GUI.Box(r, GUIContent.none, painel);
            return r;
        }

        // ------------------------------------------------------------ desenho

        void OnGUI()
        {
            Estilos();
            escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            var h = Screen.height / escala;
            if (Event.current.type == EventType.Layout) paineis.Clear();

            if (cidade && cidade.Etapa != null)
            {
                var r = Painel(new Rect(w / 2 - 120, h / 2 - 22, 240, 44));
                GUI.Label(new Rect(r.x + 14, r.y + 12, r.width - 28, 22), cidade.Etapa, texto);
            }
            if (cidade && cidade.Erro != null)
            {
                var r = Painel(new Rect(w / 2 - 260, h / 2 + 30, 520, 70));
                GUI.Label(new Rect(r.x + 14, r.y + 10, r.width - 28, 52), cidade.Erro, texto);
            }

            if (streetView && streetView.Ativo) BarraStreetView(w);
            else
            {
                Cabecalho(w);
                Cortinas(w, h);
                if (!mercadoAberto) Ficha(w);
                Mercado(w, h);
                Boneco(w, h);
            }

        }

        /// <summary>
        /// O ponto da tela (em pixels, y de baixo para cima, como o Input System) cai num painel? Medido na hora do
        /// clique: um clique que chega junto com o movimento do mouse (num quadro só) não usa a posição velha.
        /// </summary>
        bool PainelEm(Vector2 tela)
        {
            var p = new Vector2(tela.x, Screen.height - tela.y);
            foreach (var r in paineis) if (r.Contains(p)) return true;
            // O celular (street view) desenha por conta própria: a área dele também segura o clique.
            if (streetView && streetView.Ativo && Celular.AreaNaTela.Contains(p)) return true;
            return false;
        }

        /// <summary>Onde começam os painéis, logo abaixo da barra do topo (com a logo).</summary>
        const float Topo = 98;
        Texture2D logo;
        GUIStyle selo;

        /// <summary>
        /// A logo da Smart Chain City num selo claro arredondado: o "CITY" da logo é escuro e sumia na barra escura.
        /// </summary>
        void Logo(Rect r)
        {
            if (!logo) logo = Resources.Load<Texture2D>("Marca/logo-scc");
            if (!logo) return;
            selo ??= VisualCelular.Fatia(10, new Color(0.93f, 0.95f, 0.98f, 0.95f));
            GUI.Box(r, GUIContent.none, selo);
            GUI.DrawTexture(new Rect(r.x + 4, r.y + 3, r.width - 8, r.height - 6), logo, ScaleMode.ScaleToFit);
        }

        /// <summary>A barra do topo, como a do mapa web: a logo da Smart Chain City, a cidade e o resumo.</summary>
        void Cabecalho(float w)
        {
            var r = Painel(new Rect(10, 10, w - 20, 78));
            Logo(new Rect(r.x + 8, r.y + 3, 140, 72));
            if (!logo) GUI.Label(new Rect(r.x + 14, r.y + 28, 200, 24), "SMART CHAIN CITY", cabecalho);
            GUI.Label(new Rect(r.x + 162, r.y + 27, 220, 24), cidade ? cidade.nome : "", titulo);
            var s = cidade ? cidade.ResumoCidade : null;
            if (s != null && cidade.Pronto)
            {
                var lotes = cidade.LotesInfo.resumo;
                var linha = $"{(s.sem_predios ? "Cidade sem prédios" : $"{s.predios.ToString("N0", Br)} prédios")} · {(s.base_m / 1000f).ToString("0.#", Br)} km de base · {s.glb_mb.ToString("0.#", Br)} MB · {lotes.total.ToString("N0", Br)} lotes em {lotes.bairros.ToString("N0", Br)} bairros · {cidade.Rotatorias.ToString("N0", Br)} rotatórias";
                GUI.Label(new Rect(r.x + 352, r.y + 29, r.width - 362, 20), linha, mudo);
            }
        }

        // ------------------------------------------------------------ cortinas (Jogo e Camadas)

        // Como o cortinas.js do mapa web: painéis colados na borda esquerda, do topo até a base; uma aberta por vez,
        // pelas abas na borda; o × fecha. Começa com o Jogo aberto.
        string cortina = "jogo";
        const float LarguraCortina = 300f;

        void Cortinas(float w, float h)
        {
            if (cortina == null)
            {
                // Fechadas: as abas na borda.
                var a = Painel(new Rect(10, Topo, 92, 76));
                if (GUI.Button(new Rect(a.x + 6, a.y + 6, 80, 30), "Jogo", botao)) cortina = "jogo";
                if (GUI.Button(new Rect(a.x + 6, a.y + 40, 80, 30), "Camadas", botao)) cortina = "camadas";
                return;
            }
            var r = Painel(new Rect(10, Topo, LarguraCortina, h - Topo - 10));
            // As duas abas no alto da cortina aberta, e o × para fechar.
            if (GUI.Button(new Rect(r.x + 10, r.y + 10, 90, 28), "Jogo", cortina == "jogo" ? botaoAzul : botao)) cortina = "jogo";
            if (GUI.Button(new Rect(r.x + 104, r.y + 10, 90, 28), "Camadas", cortina == "camadas" ? botaoAzul : botao)) cortina = "camadas";
            if (GUI.Button(new Rect(r.x + r.width - 38, r.y + 10, 28, 28), "×", botao)) cortina = null;
            var area = new Rect(r.x + 14, r.y + 50, r.width - 28, r.height - 60);
            if (cortina == "jogo") Jogo(area);
            else Camadas(area);
        }

        // ------------------------------------------------------------ Jogo (sessão, avatar e saldos)

        public SmartChainCity.Servicos.Sessao sessao;
        public SmartChainCity.Servicos.ChatBairro chat;
        public SmartChainCity.Servicos.Leilao leilao;

        string campoEmail = "", campoCodigo = "", campoChat = "";
        Vector2 rolagemChat, rolagemJogo;
        int linhasVistas;

        void Jogo(Rect a)
        {
            var y = a.y;
            var s = sessao;
            if (!s)
            {
                GUI.Label(new Rect(a.x, y, a.width, 40), "Sem a sessão nesta cena (monte de novo pelo menu).", mudo);
                return;
            }
            if (!s.Logado)
            {
                GUI.Label(new Rect(a.x, y, a.width, 22), "Entrar no jogo", titulo);
                y += 28;
                GUI.Label(new Rect(a.x, y, a.width, 52), "Com um código de 6 dígitos mandado para o seu e-mail. Quem decide é o servidor: nada aqui é simulado.", mudo);
                y += 56;
                GUI.Label(new Rect(a.x, y, a.width, 18), "E-mail", rotulo);
                y += 18;
                GUI.enabled = !s.Ocupado && !s.AguardandoCodigo;
                campoEmail = GUI.TextField(new Rect(a.x, y, a.width, 26), campoEmail ?? "", 120);
                y += 32;
                if (!s.AguardandoCodigo)
                {
                    GUI.enabled = !s.Ocupado && campoEmail.Contains("@");
                    if (GUI.Button(new Rect(a.x, y, a.width, 30), s.Ocupado ? "Enviando..." : "Enviar código", botaoAzul)) s.EnviarCodigo(campoEmail);
                    y += 36;
                }
                else
                {
                    GUI.enabled = !s.Ocupado;
                    GUI.Label(new Rect(a.x, y, a.width, 18), "Código", rotulo);
                    y += 18;
                    campoCodigo = GUI.TextField(new Rect(a.x, y, a.width, 26), campoCodigo ?? "", 6);
                    y += 32;
                    GUI.enabled = !s.Ocupado && campoCodigo.Trim().Length == 6;
                    if (GUI.Button(new Rect(a.x, y, a.width * 0.6f - 4, 30), "Entrar", botaoAzul)) s.Entrar(campoCodigo);
                    GUI.enabled = !s.Ocupado;
                    if (GUI.Button(new Rect(a.x + a.width * 0.6f, y, a.width * 0.4f, 30), "Trocar e-mail", botao))
                    {
                        s.Sair();
                        campoCodigo = "";
                    }
                    y += 36;
                }
                GUI.enabled = true;
                if (!string.IsNullOrEmpty(s.Mensagem)) GUI.Label(new Rect(a.x, y, a.width, 60), s.Mensagem, texto);
                return;
            }

            // Logado: quem é, o avatar e os saldos (do servidor).
            GUI.Label(new Rect(a.x, y, a.width, 22), "Você", titulo);
            y += 26;
            GUI.Label(new Rect(a.x, y, a.width, 18), s.Email, mudo);
            y += 26;
            Linha(a, ref y, "Profissão", s.Profissao ?? "—");
            Linha(a, ref y, "Raridade", s.AvatarNome ?? "—");
            Linha(a, ref y, "THALER", s.Thaler.ToString("N2", SmartChainCity.Servicos.Formato.Br));
            Linha(a, ref y, "SCITY", s.Scity.ToString("N2", SmartChainCity.Servicos.Formato.Br));
            if (s.Atributos != null && s.Atributos.Count > 0)
            {
                y += 6;
                GUI.Label(new Rect(a.x, y, a.width, 20), "Atributos", titulo);
                y += 24;
                foreach (var kv in s.Atributos)
                {
                    var v = SmartChainCity.Servicos.Json.Numero(kv.Value, "", 0);
                    if (kv.Value is double d) v = d;
                    var max = kv.Key == "education" ? 100 : 10;
                    GUI.Label(new Rect(a.x, y, 110, 18), NomeAtributo(kv.Key), rotulo);
                    // A barra: o fundo e a parte cheia.
                    var barra = new Rect(a.x + 112, y + 5, a.width - 160, 8);
                    GUI.DrawTexture(barra, fundoBarra);
                    GUI.DrawTexture(new Rect(barra.x, barra.y, barra.width * Mathf.Clamp01((float)(v / max)), barra.height), cheioBarra);
                    GUI.Label(new Rect(a.x + a.width - 44, y, 44, 18), $"{v:0}/{max}", valor);
                    y += 20;
                }
            }
            y += 8;
            GUI.enabled = !s.Ocupado;
            // Desenvolvimento, como no mapa web: o avatar de teste (conta nova) e o SCITY de teste.
            if (!s.TemAvatar && GUI.Button(new Rect(a.x, y, a.width, 28), "Pegar avatar de teste", botaoAzul)) s.PegarAvatarDeTeste();
            if (!s.TemAvatar) y += 34;
            if (GUI.Button(new Rect(a.x, y, a.width, 28), "+1.000 SCITY de teste", botao)) s.Torneira();
            y += 34;
            if (GUI.Button(new Rect(a.x, y, a.width * 0.5f - 4, 28), s.Ocupado ? "Lendo..." : "Atualizar", botao)) s.Recarregar();
            if (GUI.Button(new Rect(a.x + a.width * 0.5f, y, a.width * 0.5f, 28), "Sair", botao)) s.Sair();
            GUI.enabled = true;
            y += 36;
            if (!string.IsNullOrEmpty(s.Mensagem)) GUI.Label(new Rect(a.x, y, a.width, 48), s.Mensagem, texto);
            y += 4;
            GUI.Label(new Rect(a.x, a.yMax - 34, a.width, 34), "Login por carteira (SIWE), turno, carros, fazenda e moradia chegam nas próximas etapas.", mudo);
        }

        Texture2D fundoBarra, cheioBarra;

        void Linha(Rect a, ref float y, string nome, string v)
        {
            GUI.Label(new Rect(a.x, y, 110, 20), nome, rotulo);
            GUI.Label(new Rect(a.x + 110, y, a.width - 110, 20), v, valor);
            y += 22;
        }

        static string NomeAtributo(string k) => k switch
        {
            "energy" => "Energia",
            "health" => "Saúde",
            "food" => "Alimentação",
            "happiness" => "Felicidade",
            "hygiene" => "Higiene",
            "education" => "Educação",
            "social" => "Social",
            _ => k,
        };

        // ------------------------------------------------------------ Camadas (com o chat do bairro)

        void Camadas(Rect a)
        {
            var r = a;
            var y = r.y;
            foreach (var (chave, nome) in Lista)
            {
                var antes = CamadaLigada(chave);
                var agora = GUI.Toggle(new Rect(r.x, y, 180, 20), antes, " " + nome);
                if (agora != antes)
                {
                    ligadas[chave] = agora;
                    if (cidade && cidade.Camadas.TryGetValue(chave, out var go)) go.SetActive(agora);
                    // As rotatórias vão com as ruas.
                    if (chave == "roads" && cidade.Camadas.TryGetValue("rotatorias", out var rb)) rb.SetActive(agora);
                }
                y += 22;
            }
            var civico = cidade ? cidade.CivicoInfo : null;
            GUI.enabled = civico != null && cidade.Pronto;
            if (GUI.Button(new Rect(r.x, y + 6, r.width, 28), $"Ir ao {(civico != null ? civico.nome : "Centro Administrativo")}", botao)) IrAoCentro();
            GUI.enabled = true;
            GUI.Label(new Rect(r.x, y + 40, r.width, 48), "Arraste para girar. Clique direito para mover. Roda aproxima. Clique num lote verde para ver a ficha.", mudo);
            ChatDoBairro(new Rect(r.x, y + 92, r.width, r.yMax - (y + 92)));
        }

        /// <summary>O chat do bairro, logo abaixo da descrição das Camadas (como no mapa web).</summary>
        void ChatDoBairro(Rect a)
        {
            if (!chat || a.height < 120) return;
            var y = a.y;
            GUI.Label(new Rect(a.x, y, a.width, 22), chat.Bairro >= 0 ? $"Bairro {chat.Bairro + 1}" : "Chat do bairro", titulo);
            GUI.Label(new Rect(a.x + 120, y + 3, a.width - 120, 18), chat.Conectado ? "conectado" : "", valor);
            y += 26;
            if (!string.IsNullOrEmpty(chat.Estado))
            {
                GUI.Label(new Rect(a.x, y, a.width, 34), chat.Estado, mudo);
                y += 36;
            }
            // As mensagens, com rolagem; a nova leva para o fim.
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - 40);
            var altura = 0f;
            var linhas = chat.Linhas;
            foreach (var l in linhas) altura += texto.CalcHeight(new GUIContent(TextoDaLinha(l)), a.width - 20) + 2;
            if (linhas.Count != linhasVistas)
            {
                linhasVistas = linhas.Count;
                rolagemChat.y = Mathf.Max(0, altura - caixa.height);
            }
            rolagemChat = GUI.BeginScrollView(caixa, rolagemChat, new Rect(0, 0, a.width - 20, Mathf.Max(altura, caixa.height)));
            var ly = 0f;
            foreach (var l in linhas)
            {
                var c = new GUIContent(TextoDaLinha(l));
                var hl = texto.CalcHeight(c, a.width - 20);
                GUI.Label(new Rect(0, ly, a.width - 20, hl), c, l.sistema ? mudo : l.minha ? minha : texto);
                ly += hl + 2;
            }
            GUI.EndScrollView();
            // O campo e o Enviar (Enter também envia).
            var campo = new Rect(a.x, a.yMax - 32, a.width - 76, 28);
            GUI.enabled = chat.Conectado;
            GUI.SetNextControlName("chat");
            var enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "chat";
            campoChat = GUI.TextField(campo, campoChat ?? "", 200);
            if (GUI.Button(new Rect(a.xMax - 70, a.yMax - 32, 70, 28), "Enviar", botaoAzul) || enter)
            {
                chat.Enviar(campoChat);
                campoChat = "";
                if (enter) Event.current.Use();
            }
            GUI.enabled = true;
        }

        static string TextoDaLinha(SmartChainCity.Servicos.ChatBairro.Linha l) =>
            l.sistema && string.IsNullOrEmpty(l.nome) ? $"{l.hora} · {l.texto}" : $"{l.hora} {l.nome}: {l.texto}";

        GUIStyle minha;

        // ------------------------------------------------------------ Mercado (leilões)

        bool mercadoAberto;
        string abaMercado = "leilao";
        readonly Dictionary<string, string> lances = new Dictionary<string, string>();
        Vector2 rolagemMercado;

        void Mercado(float w, float h)
        {
            var b = new Rect(w - 130, h - 100, 120, 36);
            paineis.Add(new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala));
            if (GUI.Button(b, mercadoAberto ? "Fechar mercado" : "Mercado", botao))
            {
                mercadoAberto = !mercadoAberto;
                if (mercadoAberto) leilao?.Atualizar();
            }
            if (!mercadoAberto || !leilao) return;
            var r = Painel(new Rect(w - 370, Topo, 360, h - Topo - 114));
            GUI.Label(new Rect(r.x + 14, r.y + 10, 200, 22), "Mercado", titulo);
            if (GUI.Button(new Rect(r.xMax - 96, r.y + 8, 82, 26), leilao.Carregando ? "Lendo..." : "Atualizar", botao)) leilao.Atualizar();
            if (GUI.Button(new Rect(r.x + 14, r.y + 40, 160, 28), $"Leilões ({leilao.Leiloes.Count})", abaMercado == "leilao" ? botaoAzul : botao)) abaMercado = "leilao";
            if (GUI.Button(new Rect(r.x + 178, r.y + 40, 160, 28), $"À venda ({leilao.AVenda.Count})", abaMercado == "venda" ? botaoAzul : botao)) abaMercado = "venda";
            var y = r.y + 76;
            if (!string.IsNullOrEmpty(leilao.Mensagem))
            {
                GUI.Label(new Rect(r.x + 14, y, r.width - 28, 46), leilao.Mensagem, texto);
                y += 48;
            }
            var lista = abaMercado == "leilao" ? leilao.Leiloes : leilao.AVenda;
            var caixa = new Rect(r.x + 14, y, r.width - 28, r.yMax - y - 10);
            var alturaItem = abaMercado == "leilao" ? 96f : 72f;
            rolagemMercado = GUI.BeginScrollView(caixa, rolagemMercado, new Rect(0, 0, caixa.width - 20, Mathf.Max(caixa.height, lista.Count * alturaItem)));
            var iy = 0f;
            foreach (var it in lista)
            {
                var c = new Rect(0, iy, caixa.width - 20, alturaItem - 6);
                GUI.Box(c, GUIContent.none, cartao);
                GUI.Label(new Rect(c.x + 8, c.y + 6, c.width - 16, 18), it.rotulo, titulo);
                GUI.Label(new Rect(c.x + 8, c.y + 26, c.width - 16, 18), it.preco, preco);
                if (abaMercado == "leilao")
                {
                    GUI.Label(new Rect(c.x + 8, c.y + 44, c.width - 16, 18), it.situacao, mudo);
                    if (it.lote >= 0 && GUI.Button(new Rect(c.x + 8, c.y + 64, 90, 24), "Ver no mapa", botao)) VerLote(it.lote);
                    if (!it.terminou)
                    {
                        if (!lances.TryGetValue(it.id, out var v)) v = it.minimo;
                        lances[it.id] = GUI.TextField(new Rect(c.x + 104, c.y + 64, 80, 24), v ?? "", 20);
                        GUI.enabled = !leilao.Ocupado;
                        if (GUI.Button(new Rect(c.x + 190, c.y + 64, c.width - 198, 24), "Dar lance", botaoAzul)) leilao.DarLance(it, lances[it.id]);
                        GUI.enabled = true;
                    }
                }
                else if (it.lote >= 0 && GUI.Button(new Rect(c.x + 8, c.y + 44, 90, 20), "Ver no mapa", botao)) VerLote(it.lote);
                iy += alturaItem;
            }
            GUI.EndScrollView();
        }

        GUIStyle cartao, preco;

        void VerLote(int lote)
        {
            cameraMapa.IrPara(cidade.CentroDoLote(lote), 250f);
            Escolher(lote);
        }

        void Ficha(float w)
        {
            var i = LoteEscolhido;
            if (i < 0 || !cidade || !cidade.Pronto) return;
            var linhas = new List<(string, string)>();
            string tituloFicha, nota = null;
            var civ = cidade.CivicoInfo;
            if (cidade.EhCivico(i) && civ != null)
            {
                tituloFicha = civ.nome;
                var t = civ.modelo?.tamanho_m;
                linhas.Add(("Situação", "Prefeitura · não está à venda"));
                linhas.Add(("Lote", cidade.Codigo(i)));
                linhas.Add(("Terreno", $"{civ.lotes.Length} lotes unidos"));
                if (t != null && t.Length == 3) linhas.Add(("Prédio", $"{Mathf.Round(t[0])} × {Mathf.Round(t[2])} m, {Mathf.Round(t[1])} m"));
                linhas.Add(("Do centro", $"{civ.distancia_do_centro_m.ToString("N0", Br)} m"));
                nota = "Sede do governo da cidade, no centro. Os lotes dele saíram da venda.";
            }
            else
            {
                tituloFicha = $"Lote {cidade.Codigo(i)}";
                var z = cidade.LotesInfo.zonas[Mathf.Clamp(cidade.ZonaDoLote(i), 0, cidade.LotesInfo.zonas.Length - 1)];
                var area = cidade.Area(i);
                var livre = cidade.Vazio(i);
                var aberto = cidade.Aberto(i);
                linhas.Add(("Situação", !livre ? "Ocupado" : aberto ? "À venda" : "Bairro ainda fechado"));
                linhas.Add(("Bairro", $"{cidade.Bairro(i) + 1} de {cidade.LotesInfo.resumo.bairros}"));
                if (!aberto) linhas.Add(("Abre em", $"{cidade.Bairro(i) + 1 - cidade.AbertosNoInicio}ª fase"));
                linhas.Add(("Zona", z.label));
                linhas.Add(("Área", $"{Mathf.Round(area).ToString("N0", Br)} m²"));
                linhas.Add(("Gabarito", $"{z.max_height_m.ToString("N0", Br)} m"));
                linhas.Add(("Coeficiente", z.far.ToString("0.##", Br)));
                linhas.Add(("Recuo", $"{z.setback_m.ToString("N0", Br)} m"));
                linhas.Add(("Área construível", $"{Mathf.Round(area * z.far).ToString("N0", Br)} m²"));
                linhas.Add(("Preço", $"{Mathf.Round(area * z.price).ToString("N0", Br)} SCITY"));
                if (livre && !aberto)
                    nota = $"Cada bairro abre quando os já abertos passam de {Mathf.RoundToInt(cidade.LotesInfo.liberacao.limiar * 100)}% vendidos, do centro para fora.";
            }
            var altura = 50 + linhas.Count * 21 + (nota != null ? 44 : 0);
            var r = Painel(new Rect(w - 290, Topo, 280, altura));
            GUI.Label(new Rect(r.x + 14, r.y + 10, 220, 22), tituloFicha, titulo);
            if (GUI.Button(new Rect(r.x + r.width - 34, r.y + 8, 24, 24), "×", botao)) Escolher(-1);
            var y = r.y + 42;
            foreach (var (a, b) in linhas)
            {
                GUI.Label(new Rect(r.x + 14, y, 120, 20), a, rotulo);
                GUI.Label(new Rect(r.x + 110, y, r.width - 124, 20), b, valor);
                y += 21;
            }
            if (nota != null) GUI.Label(new Rect(r.x + 14, y + 4, r.width - 28, 40), nota, mudo);
        }

        void Boneco(float w, float h)
        {
            if (!streetView || !cidade || !cidade.Pronto) return;
            if (streetView.Escolhendo)
            {
                var r = Painel(new Rect(w / 2 - 170, h - 64, 340, 44));
                GUI.Label(new Rect(r.x + 14, r.y + 12, 230, 22), "Clique numa rua do mapa para entrar", texto);
                if (GUI.Button(new Rect(r.x + r.width - 90, r.y + 8, 78, 28), "Cancelar", botao)) streetView.Escolhendo = false;
            }
            var b = new Rect(w - 130, h - 54, 120, 40);
            paineis.Add(new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala));
            if (GUI.Button(b, streetView.Escolhendo ? "Escolha a rua" : "Street view", botaoAzul)) streetView.Escolhendo = !streetView.Escolhendo;
        }

        void BarraStreetView(float w)
        {
            var r = Painel(new Rect(10, 10, w - 20, 62));
            Logo(new Rect(r.x + 8, r.y + 3, 108, 56));
            if (GUI.Button(new Rect(r.x + 126, r.y + 16, 130, 30), "← Voltar ao mapa", botao)) streetView.Sair();
            GUI.Label(new Rect(r.x + 272, r.y + 13, r.width - 406, 36),
                "W A S D ou setas para andar · Shift corre · Espaço pula · clique na rua ou na calçada para ir até lá · arraste para olhar · roda aproxima · Esc volta ao mapa", mudo);
        }
    }
}
