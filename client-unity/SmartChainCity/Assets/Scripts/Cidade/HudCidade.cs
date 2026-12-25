// O HUD de Pittsburg, com os painéis do mapa web (docs/proposta-cidade-realista/pittsburg.html):
// - a barra de cima: o nome da cidade e o resumo (km de base, MB, lotes e bairros);
// - "Camadas" à esquerda: Ruas, Água, Uso do solo, Ferrovias, Terreno e Lotes, e "Ir ao Centro Administrativo";
// - a ficha do lote à direita (clique num lote): situação, bairro, zona, área, gabarito, coeficiente, recuo, área
//   construível e preço;
// - o boneco no canto de baixo: um clique nele e outro numa rua do mapa entram no street view;
// - no street view, a barra com "Voltar ao mapa" e os comandos.
//
// Feito em IMGUI (OnGUI), sem prefab: a cena se monta inteira pelo menu do Editor.
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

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
            // A fazenda no mapa: no sítio da área rural do jogador (FazendaMapa.cs).
            fazendaMapa = gameObject.AddComponent<FazendaMapa>();
            fazendaMapa.cidade = cidade;
            fazendaMapa.sessao = sessao;
            fazendaMapa.regiao = FindAnyObjectByType<RegiaoCidade>();
            fazendaMapa.celular = FindAnyObjectByType<Celular>(FindObjectsInactive.Include);
            // O pet do avatar anda atrás dele na rua (PetNaRua.cs, com o modelo do app Pet).
            var petNaRua = gameObject.AddComponent<PetNaRua>();
            petNaRua.streetView = streetView;
            petNaRua.sessao = sessao;
            petNaRua.celular = fazendaMapa.celular;
            petNaRua.materialBase = fazendaMapa.regiao ? fazendaMapa.regiao.materialBase : null;
            // O Centro de Convenções e o Centro Aquático, perto do lago do parque (CentroConvencoes.cs).
            var convencoes = gameObject.AddComponent<CentroConvencoes>();
            convencoes.cidade = cidade;
            convencoes.regiao = fazendaMapa.regiao;
            // O aeroporto, ao sul do Parque Ecológico (Aeroporto.cs).
            var aeroporto = gameObject.AddComponent<Aeroporto>();
            aeroporto.cidade = cidade;
            aeroporto.regiao = fazendaMapa.regiao;
            // O bairro de férias, na rua ao lado do parque (BairroFerias.cs).
            var bairroFerias = gameObject.AddComponent<BairroFerias>();
            bairroFerias.cidade = cidade;
            bairroFerias.regiao = fazendaMapa.regiao;
            bairroFerias.streetView = streetView;
            bairroFerias.celular = fazendaMapa.celular;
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
            ArrastarBoneco();
            MostrarAlvoDoBoneco();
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
            if (i != LoteEscolhido)
            {
                confirmando = false;
                if (compra) compra.Esquecer();
                if (leilao) leilao.EsquecerPosse();
                vendaLeilao = false;
                vendaPreco = "";
                vendaPrazo = 2;
                vendaCombo = true;
                vendaFeita = false;
            }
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
            // Cantos arredondados (9-slice do VisualCelular), como os painéis "glass" do mapa web.
            painel = VisualCelular.Fatia(14, new Color(0.06f, 0.09f, 0.16f, 0.88f));
            painel.padding = new RectOffset(14, 14, 12, 12);
            titulo = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            cabecalho = new GUIStyle(titulo) { fontSize = 17 };
            texto = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.86f, 0.89f, 0.94f) } };
            mudo = new GUIStyle(texto) { normal = { textColor = new Color(0.6f, 0.65f, 0.73f) } };
            rotulo = new GUIStyle(texto) { normal = { textColor = new Color(0.6f, 0.65f, 0.73f) } };
            valor = new GUIStyle(texto) { alignment = TextAnchor.UpperRight, wordWrap = false, normal = { textColor = Color.white } };
            botao = Arredondado(new Color(0.16f, 0.2f, 0.28f), new Color(0.22f, 0.27f, 0.36f), Color.white);
            minha = new GUIStyle(texto) { normal = { textColor = new Color(0.55f, 0.86f, 0.42f) } };
            cartao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.06f));
            preco = new GUIStyle(texto) { fontStyle = FontStyle.Bold, wordWrap = false, normal = { textColor = new Color(0.98f, 0.75f, 0.14f) } };
            fundoBarra = Cor(new Color(1f, 1f, 1f, 0.12f));
            cheioBarra = Cor(new Color(0.55f, 0.86f, 0.05f));
            botaoAzul = Arredondado(new Color(0.23f, 0.51f, 0.96f), new Color(0.15f, 0.39f, 0.92f), Color.white);
            botaoAzul.fontStyle = FontStyle.Bold;
            botaoBranco = Arredondado(Color.white, new Color(0.93f, 0.95f, 0.98f), new Color(0.07f, 0.09f, 0.15f), 18);
            botaoBranco.fontStyle = FontStyle.Bold;
            botaoBranco.fontSize = 13;
            aba = VisualCelular.FatiaDireita(12, new Color(0.13f, 0.17f, 0.25f, 0.92f));
            // A aba aberta tem a cor do painel (a mesma do estilo painel), para continuar a cortina.
            abaAtiva = VisualCelular.FatiaDireita(12, new Color(0.06f, 0.09f, 0.16f, 0.88f));
            textoAba = new GUIStyle(titulo) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
            // O resto do IMGUI (o botão do celular, os campos de texto) também com cantos arredondados.
            GUI.skin.button.normal.background = botao.normal.background;
            GUI.skin.button.hover.background = botao.hover.background;
            GUI.skin.button.active.background = botao.active.background;
            GUI.skin.button.border = botao.border;
            GUI.skin.button.normal.textColor = GUI.skin.button.hover.textColor = Color.white;
            var fundoCampo = VisualCelular.Fatia(8, new Color(0.03f, 0.05f, 0.1f, 0.9f)).normal.background;
            GUI.skin.textField.normal.background = GUI.skin.textField.hover.background = GUI.skin.textField.focused.background = fundoCampo;
            GUI.skin.textField.border = new RectOffset(8, 8, 8, 8);
            GUI.skin.textField.padding = new RectOffset(8, 8, 5, 5);
        }

        GUIStyle botaoBranco, aba, abaAtiva, textoAba;

        /// <summary>Botão de cantos arredondados: a cor, a do hover (e a do clique, um pouco mais escura) e o texto.</summary>
        static GUIStyle Arredondado(Color cor, Color sobre, Color textoCor, int raio = 8)
        {
            var s = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(10, 10, 6, 6), border = new RectOffset(raio, raio, raio, raio),
                normal = { background = VisualCelular.Fatia(raio, cor).normal.background, textColor = textoCor },
                hover = { background = VisualCelular.Fatia(raio, sobre).normal.background, textColor = textoCor },
                active = { background = VisualCelular.Fatia(raio, Color.Lerp(cor, Color.black, 0.15f)).normal.background, textColor = textoCor },
            };
            return s;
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
        /// <summary>O ponto da tela (pixels, y de baixo para cima) cai num painel desenhado (sem contar o arrasto do boneco)?</summary>
        bool SobrePainel(Vector2 tela)
        {
            var p = new Vector2(tela.x, Screen.height - tela.y);
            foreach (var r in paineis) if (r.Contains(p)) return true;
            return false;
        }

        bool PainelEm(Vector2 tela)
        {
            if (apertouBoneco || Time.frameCount - soltouNoQuadro <= 1) return true;
            if (SobrePainel(tela)) return true;
            // O celular (street view) desenha por conta própria: a área dele também segura o clique.
            if (streetView && streetView.Ativo && Celular.SeguraMouse(new Vector2(tela.x, Screen.height - tela.y))) return true;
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
            // As abas na borda esquerda (ou na borda da cortina aberta), como no cortinas.js: o ícone e o nome em pé.
            // Com a cortina aberta, encostam na borda direita dela, abaixo do canto arredondado, e a aba aberta tem a
            // cor do painel: parece um pedaço dele, sem sobreposição.
            var aberta = cortina != null;
            var borda = aberta ? 10 + LarguraCortina : 0f;
            var topoAbas = Topo + (aberta ? 20 : 6);
            if (Aba(new Rect(borda, topoAbas, 38, 92), "Jogo", "jogo", new Color(0.66f, 0.55f, 0.98f)))
                cortina = cortina == "jogo" ? null : "jogo";
            if (Aba(new Rect(borda, topoAbas + 98, 38, 112), "Camadas", "camadas", new Color(0.38f, 0.76f, 0.98f)))
                cortina = cortina == "camadas" ? null : "camadas";
            if (cortina == null) return;
            var r = Painel(new Rect(10, Topo, LarguraCortina, h - Topo - 10));
            // O título da cortina e o – para fechar (as abas ficam na borda).
            GUI.Label(new Rect(r.x + 14, r.y + 12, r.width - 60, 24), cortina == "jogo" ? "Jogo no servidor" : "Camadas", titulo);
            if (GUI.Button(new Rect(r.x + r.width - 38, r.y + 10, 28, 28), "-", new GUIStyle(botao) { fontSize = 16, fontStyle = FontStyle.Bold })) cortina = null;
            var area = new Rect(r.x + 14, r.y + 50, r.width - 28, r.height - 60);
            if (cortina == "jogo") Jogo(area);
            else Camadas(area);
        }

        /// <summary>
        /// Uma aba lateral: colada na borda (só os cantos da direita aparecem arredondados), com o ícone no alto e o nome
        /// em pé, lido de baixo para cima. Devolve o clique.
        /// </summary>
        bool Aba(Rect r, string nome, string id, Color corIcone)
        {
            var ativa = cortina == id;
            // Reta do lado esquerdo (encosta na borda da tela ou do painel) e arredondada do lado direito.
            GUI.Box(r, GUIContent.none, ativa ? abaAtiva : aba);
            paineis.Add(new Rect(r.x * escala, r.y * escala, r.width * escala, r.height * escala));
            var antes = GUI.color;
            GUI.color = corIcone;
            GUI.DrawTexture(new Rect(r.x + 10, r.y + 9, 18, 18), VisualCelular.Simbolo(id));
            GUI.color = antes;
            var centro = new Vector2(r.x + r.width / 2, r.y + 32 + (r.height - 32) / 2);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(-90, centro * escala);
            GUI.Label(new Rect(centro.x - 40, centro.y - 10, 80, 20), nome, textoAba);
            GUI.matrix = m;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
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
                // A área do avatar de teste (como o mapa web, só na máquina local): entra com a carteira de teste, sem
                // e-mail; depois, o "Pegar avatar de teste" e o "+1.000 SCITY de teste" aparecem no painel.
                if (SmartChainCity.Servicos.Sessao.CarteiraDeTesteDisponivel)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 22), "Avatar de teste", titulo);
                    y += 26;
                    GUI.Label(new Rect(a.x, y, a.width, 40), "Na máquina local: entra com uma carteira de teste (a mesma do mapa web), sem e-mail.", mudo);
                    y += 40;
                    GUI.enabled = !s.Ocupado && !s.AguardandoCodigo;
                    if (GUI.Button(new Rect(a.x, y, a.width, 30), s.Ocupado ? "Entrando..." : "Entrar com carteira de teste", botaoAzul)) s.EntrarComCarteiraDeTeste();
                    GUI.enabled = true;
                    y += 44;
                }
                // A carteira de verdade (SIWE): no navegador, a MetaMask da página; no PC, a página do site no navegador.
                GUI.Label(new Rect(a.x, y, a.width, 22), "Carteira", titulo);
                y += 26;
                if (s.EsperandoNavegador)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 40), "Assine na página que abriu no navegador. Ela devolve a assinatura ao jogo.", mudo);
                    y += 40;
                    if (GUI.Button(new Rect(a.x, y, a.width, 30), "Cancelar", botao)) s.CancelarCarteira();
                }
                else
                {
                    GUI.Label(new Rect(a.x, y, a.width, 40), Application.platform == RuntimePlatform.WebGLPlayer
                        ? "Entra com a MetaMask deste navegador. A assinatura não custa nada."
                        : "Abre o navegador para a MetaMask assinar a entrada. A assinatura não custa nada.", mudo);
                    y += 40;
                    GUI.enabled = !s.Ocupado && !s.AguardandoCodigo;
                    if (GUI.Button(new Rect(a.x, y, a.width, 30), "Entrar com a MetaMask", botaoAzul)) s.EntrarComMetaMask();
                    GUI.enabled = true;
                }
                y += 44;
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
            GUI.Label(new Rect(a.x, a.yMax - 46, a.width, 46), "O trabalho, a casa, o mercado e a fazenda ficam no celular (C). A carteira (MetaMask) entra pelo botão \"Entrar com a MetaMask\".", mudo);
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
            var conv = cidade ? cidade.ConvencoesInfo : null;
            if (conv?.centro != null && conv.centro.Length >= 2)
            {
                y += 34;
                if (GUI.Button(new Rect(r.x, y + 6, r.width, 28), $"Ir ao {conv.nome}", botao))
                    cameraMapa.IrPara(CidadePittsburg.ParaUnity(conv.centro[0], 30, conv.centro[1]), 900f);
                var aq = conv.aquatico;
                if (aq?.centro != null && aq.centro.Length >= 2)
                {
                    y += 34;
                    if (GUI.Button(new Rect(r.x, y + 6, r.width, 28), $"Ir ao {aq.nome}", botao))
                        cameraMapa.IrPara(CidadePittsburg.ParaUnity(aq.centro[0], 8, aq.centro[1]), 220f);
                }
            }
            y += 34;
            if (GUI.Button(new Rect(r.x, y + 6, r.width, 28), "Ir ao Aeroporto", botao))
                cameraMapa.IrPara(CidadePittsburg.ParaUnity(Aeroporto.Terminal.x, 20, Aeroporto.Terminal.y), 700f);
            y += 34;
            if (GUI.Button(new Rect(r.x, y + 6, r.width, 28), "Ir ao Bairro de Férias", botao)) IrAoBairroDeFerias(0);
            GUI.enabled = true;
            GUI.Label(new Rect(r.x, y + 40, r.width, 48), "Arraste para girar. Clique direito para mover. Roda aproxima. Clique num lote verde para ver a ficha.", mudo);
            ChatDoBairro(new Rect(r.x, y + 92, r.width, r.yMax - (y + 92)));
        }

        /// <summary>O mapa no bairro de férias, ou numa das casas dele (de 1 em diante).</summary>
        public void IrAoBairroDeFerias(int numero)
        {
            if (streetView && streetView.Ativo) streetView.Sair();
            if (cameraMapa) cameraMapa.IrPara(BairroFerias.Lugar(numero), numero > 0 ? 70f : 420f);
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
            // O botão do mapa web: pílula branca com o carrinho.
            var b = new Rect(w - 138, h - 108, 124, 38);
            paineis.Add(new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala));
            if (GUI.Button(b, GUIContent.none, botaoBranco))
            {
                mercadoAberto = !mercadoAberto;
                if (mercadoAberto) leilao?.Atualizar();
            }
            var antes = GUI.color;
            GUI.color = new Color(0.07f, 0.09f, 0.15f);
            GUI.DrawTexture(new Rect(b.x + 14, b.y + 10, 18, 18), VisualCelular.Simbolo("carrinho"));
            GUI.color = antes;
            GUI.Label(new Rect(b.x + 36, b.y, b.width - 44, b.height), mercadoAberto ? "Fechar" : "Mercado", new GUIStyle(botaoBranco) { normal = { background = null, textColor = botaoBranco.normal.textColor }, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(4, 0, 0, 0) });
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
            if (leilao.EsperandoNavegador)
            {
                if (GUI.Button(new Rect(r.x + 14, y, r.width - 28, 26), "Cancelar a espera", botao)) leilao.Cancelar();
                y += 32;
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
                    var acao = new Rect(c.x + 104, c.y + 64, c.width - 112, 24);
                    GUI.enabled = !leilao.Ocupado;
                    // Como no mercado.js: terminou, qualquer um encerra; o seu, sem lance, se cancela; o dos outros, lance.
                    if (it.terminou)
                    {
                        if (GUI.Button(acao, "Encerrar", botaoAzul)) leilao.Agir("encerrar", it);
                    }
                    else if (it.seu)
                    {
                        if (it.lances == 0) { if (GUI.Button(acao, "Cancelar", botao)) leilao.Agir("cancelar-leilao", it); }
                        else GUI.Label(acao, "Seu leilão", mudo);
                    }
                    else
                    {
                        if (!lances.TryGetValue(it.id, out var v)) v = it.minimo;
                        lances[it.id] = GUI.TextField(new Rect(c.x + 104, c.y + 64, 80, 24), v ?? "", 20);
                        if (GUI.Button(new Rect(c.x + 190, c.y + 64, c.width - 198, 24), it.lidera ? "Cobrir" : "Dar lance", botaoAzul)) leilao.DarLance(it, lances[it.id]);
                    }
                    GUI.enabled = true;
                }
                else
                {
                    if (it.lote >= 0 && GUI.Button(new Rect(c.x + 8, c.y + 44, 90, 20), "Ver no mapa", botao)) VerLote(it.lote);
                    GUI.enabled = !leilao.Ocupado;
                    var acao = new Rect(c.xMax - 98, c.y + 42, 90, 22);
                    if (it.seu) { if (GUI.Button(acao, "Cancelar", botao)) leilao.Agir("cancelar", it); }
                    else if (GUI.Button(acao, "Comprar", botaoAzul)) leilao.Agir("comprar", it);
                    GUI.enabled = true;
                }
                iy += alturaItem;
            }
            GUI.EndScrollView();
        }

        GUIStyle cartao, preco;

        /// <summary>Leva a câmera do mapa até o lote e abre a ficha dele (o app Fazenda usa para "Ver no mapa").</summary>
        public void MostrarLote(int lote) => VerLote(lote);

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
            // O lote como está agora no world (a venda e o preço); o mapa só tem a foto de quando foi gerado.
            var vende = !cidade.EhCivico(i);
            if (vende)
            {
                if (!compra) compra = gameObject.AddComponent<CompraLote>();
                compra.Ver(i, sessao);
                if (PodeVender) leilao.VerPosse(i);
            }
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
            else if (cidade.EhRural(i))
            {
                // A venda de área rural: o sítio, em hectares, no setor rural; sempre à venda, até 2 por jogador.
                var z = cidade.LotesInfo.zonas[Mathf.Clamp(cidade.ZonaDoLote(i), 0, cidade.LotesInfo.zonas.Length - 1)];
                var area = cidade.Area(i);
                var ru = cidade.LotesInfo.rural;
                tituloFicha = string.IsNullOrEmpty(ru.nome) ? "Venda de área rural" : ru.nome;
                linhas.Add(("Situação", cidade.Vazio(i) ? "À venda" : "Vendido"));
                linhas.Add(("Sítio", cidade.Codigo(i)));
                linhas.Add(("Setor rural", $"{cidade.Bairro(i) - ru.bairros_inicio + 1} de {ru.bairros}"));
                linhas.Add(("Zona", z.label));
                linhas.Add(("Área", $"{(area / 10000f).ToString("0.0", Br)} ha ({Mathf.Round(area).ToString("N0", Br)} m²)"));
                linhas.Add(("Uso", "Lavoura e criação"));
                linhas.Add(("Gabarito", $"{z.max_height_m.ToString("N0", Br)} m"));
                linhas.Add(("Preço", $"{Mathf.Round(area * z.price).ToString("N0", Br)} SCITY"));
                nota = "À venda desde já, à parte dos bairros da cidade: cada jogador pode ter até 2 áreas rurais, além dos lotes. Chega-se pela estrada de terra.";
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
            if (vende && compra.Lote == i && compra.Lido)
            {
                var situacao = compra.Meu ? "Seu" : compra.Status == "sold" ? "Vendido" : compra.Status == "reserved" ? "Reservado (compra em andamento)"
                    : !compra.BairroAberto ? "Bairro ainda fechado" : "À venda";
                for (var k = 0; k < linhas.Count; k++)
                {
                    if (linhas[k].Item1 == "Situação") linhas[k] = ("Situação", situacao);
                    if (linhas[k].Item1 == "Preço" && !string.IsNullOrEmpty(compra.PrecoScity)) linhas[k] = ("Preço", $"{CompraLote.Scity(compra.PrecoScity)} SCITY");
                }
                if (compra.Status != "vacant")
                {
                    nota = null;
                    linhas.RemoveAll(l => l.Item1 == "Abre em");
                }
            }
            // A blockchain manda: se a carteira é dona do lote, ele é seu, mesmo que o world ainda não tenha visto.
            if (vende && NaCarteira(i))
            {
                for (var k = 0; k < linhas.Count; k++)
                    if (linhas[k].Item1 == "Situação") linhas[k] = ("Situação", leilao.PosseDoLote.leilao != null ? "Seu (em leilão)" : "Seu (na carteira)");
                nota = null;
                linhas.RemoveAll(l => l.Item1 == "Abre em");
            }
            var alturaCompra = vende && !NaCarteira(i) ? AlturaCompra(i) : 0;
            var alturaVenda = vende ? AlturaVenda(i) : 0;
            var alturaFazenda = cidade.EhRural(i) ? AlturaFazenda(i) : 0;
            if (alturaFazenda > 0) nota = null;
            var altura = 50 + linhas.Count * 21 + (nota != null ? 44 : 0) + alturaCompra + alturaVenda + alturaFazenda;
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
            if (alturaCompra > 0) Compra(new Rect(r.x + 14, r.yMax - alturaCompra - alturaFazenda - alturaVenda - 6, r.width - 28, alturaCompra), i);
            if (alturaVenda > 0) Venda(new Rect(r.x + 14, r.yMax - alturaVenda - 6, r.width - 28, alturaVenda));
            if (alturaFazenda > 0) FazendaNoSitio(new Rect(r.x + 14, r.yMax - alturaVenda - alturaFazenda - 6, r.width - 28, alturaFazenda), i);
        }

        // ---------------------------------------------------------------- a fazenda no sítio (FazendaMapa.cs)

        FazendaMapa fazendaMapa;

        /// <summary>
        /// O celular só existe na rua: entra no street view na porteira do sítio e abre o app Fazenda.
        /// </summary>
        IEnumerator IrAFazenda(int lote)
        {
            var regiao = fazendaMapa.regiao;
            if (!streetView || !regiao || !regiao.SitioDoLote(lote, out var cantos, out var portao)) yield break;
            // Um pouco para dentro da porteira, olhando o sítio.
            var dentro = ((cantos[2] + cantos[3]) / 2 - (cantos[0] + cantos[1]) / 2).normalized;
            var p = portao + dentro * 6f;
            Escolher(-1);
            streetView.Entrar(CidadePittsburg.ParaUnity(p.x, CidadePittsburg.AlturaRuas, p.y));
            yield return null;
            if (streetView.Ativo && fazendaMapa.celular) fazendaMapa.celular.AbrirApp("fazenda");
        }

        /// <summary>A altura da parte da fazenda na ficha do sítio (0: o sítio não é do jogador).</summary>
        float AlturaFazenda(int i)
        {
            if (!fazendaMapa || !Logado || !fazendaMapa.Sitios.Contains(i)) return 0;
            return 8 + 22 + 40 + 34;
        }

        void FazendaNoSitio(Rect a, int i)
        {
            var fm = fazendaMapa;
            var y = a.y + 8;
            string titulo0, linha, botaoTexto;
            int irPara = -1;
            if (fm.Lote != i)
            {
                titulo0 = "Seu sítio";
                linha = $"A sua fazenda fica no sítio {cidade.Codigo(fm.Lote)}, o primeiro que você comprou.";
                botaoTexto = "Ver a fazenda";
                irPara = fm.Lote;
            }
            else if (fm.TemFazenda)
            {
                var f = fm.Modelo;
                int prontos = 0, crescendo = 0;
                foreach (var c in f.Canteiros)
                {
                    var e = FazendaMapa.EstadoDoCanteiro(c);
                    if (e == "pronto") prontos++;
                    else if (e == "crescendo") crescendo++;
                }
                titulo0 = "Sua fazenda";
                linha = $"Nível {f.Nivel} · {prontos} canteiro{(prontos == 1 ? "" : "s")} pronto{(prontos == 1 ? "" : "s")} para colher, {crescendo} crescendo · {f.Estacao}.";
                botaoTexto = "Ir à fazenda";
            }
            else
            {
                titulo0 = "Seu sítio";
                linha = fm.Modelo != null && fm.Modelo.Lido
                    ? "Compre a fazenda no app Fazenda: ela fica aqui, com os 4 canteiros e a criação."
                    : "Abra o app Fazenda: a fazenda fica neste sítio.";
                botaoTexto = "Ir ao sítio e abrir o app";
            }
            GUI.Label(new Rect(a.x, y, a.width, 20), titulo0, titulo);
            y += 22;
            GUI.Label(new Rect(a.x, y, a.width, 38), linha, new GUIStyle(mudo) { wordWrap = true });
            y += 40;
            if (GUI.Button(new Rect(a.x, y, a.width, 28), botaoTexto, irPara >= 0 ? botao : botaoAzul))
            {
                if (irPara >= 0) VerLote(irPara);
                else StartCoroutine(IrAFazenda(i));
            }
        }

        // ---------------------------------------------------------------- pôr à venda no Mercado (Leilao.cs)

        bool vendaLeilao, vendaCombo = true, vendaFeita;
        string vendaPreco = "";
        int vendaPrazo = 2;

        /// <summary>Só com a carteira: o Mercado é on-chain, e quem vende é a carteira dona do lote.</summary>
        bool PodeVender => leilao && Logado && !string.IsNullOrEmpty(sessao.Carteira);

        bool NaCarteira(int i) => PodeVender && leilao.PosseDoLote.lote == i && (leilao.PosseDoLote.dono || leilao.PosseDoLote.leilao != null);

        /// <summary>A altura da parte "Vender no mercado" na ficha (0: a carteira não é dona do lote).</summary>
        float AlturaVenda(int i)
        {
            if (!PodeVender) return 0;
            var p = leilao.PosseDoLote;
            if (p.lote != i) return 0;
            float h = 0;
            if (p.lendo) h = 22;
            // No leilão, o lote fica guardado no contrato: a carteira não é mais dona até o fim.
            else if (p.leilao != null) h = 8 + 22 + 40 + 34;
            else if (!p.dono) return 0;
            else if (p.venda != null) h = 8 + 22 + 22 + 34;
            else h = 8 + 22 + 32 + (vendaLeilao ? 32 : 0) + 34 + (string.IsNullOrEmpty(p.imovel) ? 0 : 26) + 40;
            if (vendaFeita && !string.IsNullOrEmpty(leilao.Mensagem)) h += 40;
            if (leilao.EsperandoNavegador) h += 32;
            return h;
        }

        void Venda(Rect a)
        {
            var p = leilao.PosseDoLote;
            var y = a.y;
            if (p.lendo)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Consultando a sua carteira na blockchain…", mudo);
                y += 22;
            }
            else if (p.leilao != null)
            {
                y += 8;
                GUI.Label(new Rect(a.x, y, a.width, 20), "Em leilão", titulo);
                y += 22;
                GUI.Label(new Rect(a.x, y, a.width, 38), $"{p.leilao.preco} · {p.leilao.situacao}.", new GUIStyle(mudo) { wordWrap = true });
                y += 40;
                if (GUI.Button(new Rect(a.x, y, a.width, 28), "Ver no Mercado", botao))
                {
                    mercadoAberto = true;
                    abaMercado = "leilao";
                    leilao.Atualizar();
                }
                y += 34;
            }
            else if (p.venda != null)
            {
                y += 8;
                GUI.Label(new Rect(a.x, y, a.width, 20), "No mercado", titulo);
                y += 22;
                GUI.Label(new Rect(a.x, y, a.width, 20), $"À venda por {p.venda.preco}{(p.venda.rotulo.Contains("+") ? ", com o imóvel" : "")}.", mudo);
                y += 22;
                GUI.enabled = !leilao.Ocupado;
                if (GUI.Button(new Rect(a.x, y, a.width, 28), "Cancelar a venda", botao))
                {
                    vendaFeita = true;
                    leilao.Agir("cancelar", p.venda);
                }
                GUI.enabled = true;
                y += 34;
            }
            else
            {
                y += 8;
                GUI.Label(new Rect(a.x, y, a.width, 20), "Vender no mercado", titulo);
                y += 22;
                var meio = (a.width - 6) / 2;
                if (GUI.Button(new Rect(a.x, y, meio, 26), "Preço fixo", vendaLeilao ? botao : botaoAzul)) vendaLeilao = false;
                if (GUI.Button(new Rect(a.x + meio + 6, y, meio, 26), "Leilão", vendaLeilao ? botaoAzul : botao)) vendaLeilao = true;
                y += 32;
                if (vendaLeilao)
                {
                    var terco = (a.width - 12) / 3;
                    for (var k = 0; k < SmartChainCity.Servicos.Leilao.Prazos.Length; k++)
                        if (GUI.Button(new Rect(a.x + k * (terco + 6), y, terco, 26), SmartChainCity.Servicos.Leilao.Prazos[k].rotulo, vendaPrazo == k ? botaoAzul : botao)) vendaPrazo = k;
                    y += 32;
                }
                GUI.Label(new Rect(a.x, y + 4, 60, 20), "SCITY", mudo);
                vendaPreco = GUI.TextField(new Rect(a.x + 48, y, a.width - 48 - 96, 28), vendaPreco, 20);
                GUI.enabled = !leilao.Ocupado && !string.IsNullOrWhiteSpace(vendaPreco);
                if (GUI.Button(new Rect(a.xMax - 90, y, 90, 28), vendaLeilao ? "Leiloar" : "Vender", botaoAzul))
                {
                    vendaFeita = true;
                    leilao.Vender(vendaLeilao, vendaPreco.Trim(), SmartChainCity.Servicos.Leilao.Prazos[vendaPrazo].segundos, vendaCombo);
                }
                GUI.enabled = true;
                y += 34;
                if (!string.IsNullOrEmpty(p.imovel))
                {
                    vendaCombo = GUI.Toggle(new Rect(a.x, y, a.width, 22), vendaCombo, " Junto com o imóvel (combo)");
                    y += 26;
                }
                var ajuda = vendaLeilao
                    ? "O lote fica guardado no contrato até o fim. Lances 5% acima do maior. Sem lance, ele volta para você."
                    : "Fica à venda por 7 dias. A taxa de 2,5% sai do preço. O lote só passa ao comprador na venda.";
                GUI.Label(new Rect(a.x, y, a.width, 38), ajuda, new GUIStyle(mudo) { wordWrap = true, fontSize = 11 });
                y += 40;
            }
            if (vendaFeita && !string.IsNullOrEmpty(leilao.Mensagem))
            {
                GUI.Label(new Rect(a.x, y, a.width, 38), leilao.Mensagem, new GUIStyle(texto) { wordWrap = true, fontSize = 12 });
                y += 40;
            }
            if (leilao.EsperandoNavegador && GUI.Button(new Rect(a.x, y, a.width, 26), "Cancelar a espera", botao)) leilao.Cancelar();
        }

        // ---------------------------------------------------------------- a compra do lote (CompraLote.cs)

        CompraLote compra;
        bool confirmando;

        bool Logado => sessao && sessao.Logado;

        /// <summary>A altura da parte da compra na ficha (0: nada a mostrar).</summary>
        float AlturaCompra(int i)
        {
            if (!compra || compra.Lote != i) return 0;
            float h = 0;
            if (!compra.Lido) h += compra.Lendo ? 22 : 0;
            else if (compra.Meu) h += 22;
            else if (compra.AVenda)
            {
                if (!Logado) h += 22;
                else if (compra.Lancamento && !compra.MinhaVez) h += 44 + (PodeEntrarNaFila ? 34 : 0);
                else h += confirmando ? 40 + 34 : 22 + 34;
            }
            if (!string.IsNullOrEmpty(compra.Mensagem)) h += 40;
            return h;
        }

        /// <summary>Compra o lote; um sítio da área rural comprado pode virar o lugar da fazenda.</summary>
        IEnumerator ComprarLote()
        {
            yield return compra.Comprar(sessao);
            if (fazendaMapa) fazendaMapa.Atualizar();
        }

        bool PodeEntrarNaFila => compra.Fase != "soon" && (compra.Fila == null || compra.Fila == "expired") && compra.Comprados < compra.Limite;

        void Compra(Rect a, int i)
        {
            var y = a.y;
            if (!compra.Lido)
            {
                if (compra.Lendo) GUI.Label(new Rect(a.x, y, a.width, 20), "Consultando o lote no world…", mudo);
            }
            else if (compra.Meu)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Este lote é seu.", new GUIStyle(texto) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.55f, 0.9f, 0.6f) } });
                y += 22;
            }
            else if (compra.AVenda)
            {
                var preco = CompraLote.Scity(compra.PrecoScity);
                if (!Logado)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 20), "Entre no jogo para comprar este lote.", mudo);
                    y += 22;
                }
                else if (compra.Lancamento && !compra.MinhaVez)
                {
                    var fila = compra.Fase == "soon" ? "A venda de lançamento ainda não abriu."
                        : compra.Comprados >= compra.Limite ? $"Você já comprou o limite do lançamento ({compra.Limite})."
                        : compra.Fila == "waiting" ? $"Venda de lançamento: você é o {compra.Posicao}º da fila."
                        : "Venda de lançamento: para comprar, entre na fila.";
                    GUI.Label(new Rect(a.x, y, a.width, 40), fila, new GUIStyle(mudo) { wordWrap = true });
                    y += 44;
                    if (PodeEntrarNaFila)
                    {
                        GUI.enabled = !compra.Comprando;
                        if (GUI.Button(new Rect(a.x, y, a.width, 28), compra.Comprando ? "Entrando…" : "Entrar na fila", botaoAzul)) StartCoroutine(compra.EntrarNaFila(sessao));
                        GUI.enabled = true;
                        y += 34;
                    }
                }
                else if (!confirmando)
                {
                    GUI.Label(new Rect(a.x, y, a.width, 20), $"Seu saldo: {sessao.Scity.ToString("N2", Br)} SCITY", mudo);
                    y += 22;
                    GUI.enabled = !compra.Comprando;
                    if (GUI.Button(new Rect(a.x, y, a.width, 28), compra.Comprando ? "Comprando…" : $"Comprar por {preco} SCITY", botaoAzul)) confirmando = true;
                    GUI.enabled = true;
                    y += 34;
                }
                else
                {
                    GUI.Label(new Rect(a.x, y, a.width, 38), $"Confirma? {preco} SCITY saem da sua conta para a Prefeitura, e o lote passa a ser seu.", new GUIStyle(texto) { wordWrap = true, fontSize = 12 });
                    y += 40;
                    var meio = (a.width - 8) / 2;
                    if (GUI.Button(new Rect(a.x, y, meio, 28), "Confirmar", botaoAzul))
                    {
                        confirmando = false;
                        StartCoroutine(ComprarLote());
                    }
                    if (GUI.Button(new Rect(a.x + meio + 8, y, meio, 28), "Cancelar", botao)) confirmando = false;
                    y += 34;
                }
            }
            if (!string.IsNullOrEmpty(compra.Mensagem))
                GUI.Label(new Rect(a.x, y, a.width, 38), compra.Mensagem, new GUIStyle(texto) { wordWrap = true, fontSize = 12, normal = { textColor = compra.MensagemOk ? new Color(0.55f, 0.9f, 0.6f) : new Color(1f, 0.6f, 0.55f) } });
        }

        // O boneco do mapa web: arrasta do canto até a rua onde quer entrar no street view. Um clique sem arrastar liga o
        // modo antigo (clicar numa rua). Solto fora da rua, ele vai para a rua mais perto (até 25 pixels da tela, mín. 40 m).
        bool arrastandoBoneco, apertouBoneco;
        Vector2 posBoneco;
        Rect botaoBoneco;
        int soltouNoQuadro = -10; // a soltura não vira clique no mapa (a câmera lê o mouse no mesmo quadro ou no seguinte)

        /// <summary>Fim do arrasto (no ponto da tela, em GUI): entra na rua, ou, sem arrastar, liga o modo de clicar.</summary>
        void TerminarArrasto(Vector2 gui)
        {
            apertouBoneco = false;
            soltouNoQuadro = Time.frameCount;
            if (!botaoBoneco.Contains(gui)) arrastandoBoneco = true;
            if (arrastandoBoneco) SoltarBoneco(gui);
            else streetView.Escolhendo = !streetView.Escolhendo;
            arrastandoBoneco = ArrastandoBoneco = false;
        }

        /// <summary>
        /// Garantia: se a soltura do mouse não chegou ao IMGUI (o botão já está solto no Input System há meio segundo),
        /// termina o arrasto onde o mouse está.
        /// </summary>
        void ArrastarBoneco()
        {
            if (!apertouBoneco) { semBotao = 0; return; }
            var m = Mouse.current;
            if (m == null || m.leftButton.isPressed) { semBotao = 0; return; }
            semBotao += Time.unscaledDeltaTime;
            if (semBotao < 0.5f) return;
            var px = m.position.ReadValue();
            TerminarArrasto(new Vector2(px.x / escala, (Screen.height - px.y) / escala));
        }

        float semBotao;

        // ---------------------------------------------------------------- o retorno visual do arrasto (como no streetview.js)
        LineRenderer anelAlvo;
        Material materialAnel;
        bool ruasAzuis;
        static readonly Color AzulRuas = new Color(0.45f, 0.72f, 1f); // clara: a cor multiplica a textura do asfalto

        /// <summary>
        /// Enquanto o boneco é arrastado: as ruas ficam azuis e um anel no chão, sob o mouse, fica verde em cima de rua e
        /// vermelho fora dela (o mesmo retorno do mapa web).
        /// </summary>
        void MostrarAlvoDoBoneco()
        {
            PintarRuas(arrastandoBoneco);
            if (!arrastandoBoneco || !cidade || !cameraMapa)
            {
                if (anelAlvo) anelAlvo.enabled = false;
                return;
            }
            if (!anelAlvo)
            {
                var go = new GameObject("Alvo do boneco");
                go.transform.SetParent(transform, false);
                anelAlvo = go.AddComponent<LineRenderer>();
                anelAlvo.loop = true;
                anelAlvo.positionCount = 40;
                anelAlvo.useWorldSpace = true;
                materialAnel = new Material(materialDestaque);
                anelAlvo.sharedMaterial = materialAnel;
            }
            var tela = new Vector2(posBoneco.x * escala, Screen.height - posBoneco.y * escala);
            if (SobrePainel(tela) || !cameraMapa.PontoNoPlano(tela, CidadePittsburg.AlturaRuas, out var ponto))
            {
                anelAlvo.enabled = false;
                return;
            }
            var web = CidadePittsburg.ParaWeb(ponto);
            var naRua = (cidade.Ruas != null && cidade.Ruas.EhRua(web.x, web.y)) || NoParque(web);
            var cor = naRua ? new Color(0.13f, 0.77f, 0.37f) : new Color(0.94f, 0.27f, 0.27f);
            materialAnel.color = cor;
            if (materialAnel.HasProperty("_BaseColor")) materialAnel.SetColor("_BaseColor", cor);
            anelAlvo.startColor = anelAlvo.endColor = cor;
            // O tamanho acompanha a distância da câmera (como o ring.scale do mapa web).
            var raio = Mathf.Max(4f, Vector3.Distance(cameraMapa.transform.position, ponto) / 60f);
            anelAlvo.widthMultiplier = raio * 0.25f;
            for (var i = 0; i < 40; i++)
            {
                var a = i / 40f * Mathf.PI * 2;
                anelAlvo.SetPosition(i, ponto + new Vector3(Mathf.Cos(a) * raio, 0.6f, Mathf.Sin(a) * raio));
            }
            anelAlvo.enabled = true;
        }

        /// <summary>Pinta (ou despinta) a camada das ruas de azul, sem mexer no material (MaterialPropertyBlock).</summary>
        void PintarRuas(bool azul)
        {
            if (azul == ruasAzuis || !cidade || !cidade.Camadas.TryGetValue("roads", out var ruas) || !ruas) return;
            ruasAzuis = azul;
            var bloco = new MaterialPropertyBlock();
            foreach (var rend in ruas.GetComponentsInChildren<Renderer>())
            {
                if (!azul) { rend.SetPropertyBlock(null); continue; }
                rend.GetPropertyBlock(bloco);
                bloco.SetColor("_BaseColor", AzulRuas);
                bloco.SetColor("baseColorFactor", AzulRuas);
                bloco.SetColor("_Color", AzulRuas);
                rend.SetPropertyBlock(bloco);
            }
        }
        string avisoBoneco;
        float avisoAte;
        GrafoRuas grafoRuas;

        /// <summary>Arrastando o boneco: a câmera do mapa não gira enquanto isso.</summary>
        public static bool ArrastandoBoneco { get; private set; }

        void Boneco(float w, float h)
        {
            if (!streetView || !cidade || !cidade.Pronto) return;
            if (streetView.Escolhendo)
            {
                var r = Painel(new Rect(w / 2 - 170, h - 64, 340, 44));
                GUI.Label(new Rect(r.x + 14, r.y + 12, 230, 22), "Clique numa rua do mapa para entrar", texto);
                if (GUI.Button(new Rect(r.x + r.width - 90, r.y + 8, 78, 28), "Cancelar", botao)) streetView.Escolhendo = false;
            }
            if (avisoBoneco != null && Time.unscaledTime < avisoAte)
            {
                var r = Painel(new Rect(w / 2 - 200, h - 64, 400, 40));
                GUI.Label(new Rect(r.x + 14, r.y + 11, r.width - 28, 20), avisoBoneco, texto);
            }
            var b = new Rect(w - 56, h - 58, 42, 42);
            paineis.Add(new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala));
            GUI.Box(b, GUIContent.none, botaoBranco);
            var laranja = new Color(0.98f, 0.55f, 0.09f);
            var antes = GUI.color;
            GUI.color = arrastandoBoneco ? new Color(laranja.r, laranja.g, laranja.b, 0.35f) : laranja;
            GUI.DrawTexture(new Rect(b.x + 9, b.y + 7, 24, 28), VisualCelular.Simbolo("pessoa"), ScaleMode.ScaleToFit);
            GUI.color = antes;

            // O arrasto todo pelo IMGUI: o aperto no botão prende o mouse (hotControl), e os eventos seguintes chegam
            // mesmo fora do botão. O rawType pega a soltura também quando outro controle já usou o evento.
            botaoBoneco = b;
            var id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && b.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                apertouBoneco = true;
                arrastandoBoneco = ArrastandoBoneco = false;
                posBoneco = e.mousePosition;
                e.Use();
            }
            else if (apertouBoneco && (e.rawType == EventType.MouseDrag || e.rawType == EventType.MouseMove))
            {
                posBoneco = e.mousePosition;
                if (!b.Contains(posBoneco)) arrastandoBoneco = ArrastandoBoneco = true;
                if (e.type != EventType.Used) e.Use();
            }
            else if (apertouBoneco && e.rawType == EventType.MouseUp)
            {
                if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                TerminarArrasto(e.mousePosition);
                if (e.type != EventType.Used) e.Use();
            }
            if (arrastandoBoneco)
            {
                // O boneco segue o mouse, com a dica embaixo.
                GUI.color = laranja;
                GUI.DrawTexture(new Rect(posBoneco.x - 14, posBoneco.y - 38, 28, 34), VisualCelular.Simbolo("pessoa"), ScaleMode.ScaleToFit);
                GUI.color = antes;
                GUI.Label(new Rect(posBoneco.x - 90, posBoneco.y + 2, 180, 18), "Solte o boneco numa rua (azul) ou no parque", new GUIStyle(textoAba) { fontSize = 11 });
            }
        }

        /// <summary>Solta o boneco no ponto da tela (GUI): entra no street view na rua dali ou na mais perto.</summary>
        void SoltarBoneco(Vector2 gui)
        {
            var tela = new Vector2(gui.x * escala, Screen.height - gui.y * escala);
            if (SobrePainel(tela) || !cameraMapa.PontoNoPlano(tela, CidadePittsburg.AlturaRuas, out var p))
            {
                Avisar("Solte o boneco numa rua do mapa.");
                return;
            }
            var web = CidadePittsburg.ParaWeb(p);
            // Na rua ou dentro do parque ecológico (as trilhas e os gramados também são lugar de andar).
            if ((cidade.Ruas != null && cidade.Ruas.EhRua(web.x, web.y)) || NoParque(web))
            {
                streetView.Entrar(p);
                return;
            }
            // O anel ficou vermelho, mas perto de uma rua: entra nela (o asfalto visto de longe é fino na tela).
            // Fora do asfalto: o ponto mais perto da linha do meio das ruas. O alcance segue o zoom: 25 pixels da tela
            // em metros (com o mapa longe, um pixel vale vários metros), e nunca menos de 40 m.
            if (!grafoRuas) grafoRuas = FindAnyObjectByType<GrafoRuas>();
            var alcance = 40f;
            if (cameraMapa.PontoNoPlano(tela + new Vector2(25, 0), CidadePittsburg.AlturaRuas, out var q25))
                alcance = Mathf.Max(40f, Vector3.Distance(p, q25));
            if (grafoRuas && grafoRuas.Pronto)
            {
                var melhor = float.MaxValue;
                var alvo = web;
                foreach (var t in grafoRuas.TrechosPerto(web.x, web.y, alcance))
                {
                    var pts = grafoRuas.Pontos(t);
                    for (var k = 1; k < pts.Count; k++)
                    {
                        var d = pts[k] - pts[k - 1];
                        var u = d.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(web - pts[k - 1], d) / d.sqrMagnitude) : 0;
                        var q = pts[k - 1] + d * u;
                        var dist = Vector2.Distance(q, web);
                        if (dist < melhor) { melhor = dist; alvo = q; }
                    }
                }
                if (melhor <= alcance)
                {
                    streetView.Entrar(CidadePittsburg.ParaUnity(alvo.x, CidadePittsburg.AlturaRuas, alvo.y));
                    return;
                }
            }
            Avisar("Aqui não é rua. Solte o boneco numa rua azul.");
        }

        ParqueCidade parque;

        /// <summary>O ponto (web) está dentro do parque ecológico?</summary>
        bool NoParque(Vector2 web)
        {
            if (!parque) parque = FindAnyObjectByType<ParqueCidade>();
            // Na água do lago, não: o avatar cairia no fundo.
            return parque && parque.Pronto && parque.NoParque(web.x, web.y) && !parque.NaAgua(web.x, web.y);
        }

        void Avisar(string msg)
        {
            avisoBoneco = msg;
            avisoAte = Time.unscaledTime + 3f;
        }

        void BarraStreetView(float w)
        {
            var r = Painel(new Rect(10, 10, w - 20, 62));
            Logo(new Rect(r.x + 8, r.y + 3, 108, 56));
            if (GUI.Button(new Rect(r.x + 126, r.y + 16, 130, 30), "← Voltar ao mapa", botao)) streetView.Sair();
            // A ajuda acaba antes dos seletores do tempo (CeuCidade) e do dia (TempoDoDia), à esquerda do Celular.
            GUI.Label(new Rect(r.x + 272, r.y + 13, r.width - 748, 36),
                "W A S D ou setas para andar · Shift corre · Espaço pula · clique na rua ou na calçada para ir até lá · arraste para olhar · roda aproxima · C celular · X celular na mão · Esc volta ao mapa", mudo);
        }
    }
}
