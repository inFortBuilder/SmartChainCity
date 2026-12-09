// A agência do New Bank no street view, de frente para a Praça da Prefeitura: a fachada (o kit modular do CGTrader,
// fora do git) com a placa e a logo do banco, e a porta de vidro. O clique na porta (ou E perto dela) leva para dentro:
// o interior (Bank Interior da Icepun, URP, fora do git) fica longe da cidade, como o Centro Administrativo. Dentro:
// - o caixa eletrônico (dois ATMs à direita da entrada): abre o app do banco no celular;
// - os caixas (quatro guichês no fundo do térreo), com os atendentes sentados: depósito, câmbio e extrato;
// - os gerentes (quatro mesas no andar de cima), que abrem a conta e mostram a reputação, o crédito e as aplicações;
// - o segurança na entrada, que indica o caminho.
// Os valores e as operações são os do game-core e do economy (Banco.cs); o atendimento só leva até eles.
//
// Sem os assets de fora do git, a agência fica com um prédio de blocos lisos e sem o interior.
//
// PREMISSAS: o terreno escolhido na beira sul do parque (web: centro −219,6 / 5.254,4, frente −223,9 / 5.276,0); a porta
// abre a até 12 m (mais longe, o avatar anda até ela e entra ao chegar); o atendimento a até 1,6 m do lugar do cliente.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class AgenciaBanco : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public Celular celular;
        [Tooltip("Material URP/Lit de base; as cores saem de cópias dele.")]
        public Material materialBase;
        [Tooltip("O material do texto das placas (shader SmartChainCity/TextoMundo).")]
        public Material materialTexto;
        [Tooltip("A fachada montada do kit modular (MontarBanco); sem ela, blocos lisos.")]
        public GameObject fachada;
        [Tooltip("O interior da agência (Icepun Bank_Interior.prefab); sem ele, a porta só avisa.")]
        public GameObject interior;
        public string avatarGlb = "Avatar/avatar-man.glb";

        /// <summary>O ponto do terreno e o da frente, na rua (coordenadas do mapa web).</summary>
        public static readonly Vector2 CentroWeb = new Vector2(-219.62f, 5254.37f), FrenteWeb = new Vector2(-223.87f, 5275.96f);
        /// <summary>O interior fica aqui (longe da cidade e do Centro Administrativo, que está em z = 250 km).</summary>
        public static readonly Vector3 Origem = new Vector3(0f, CidadePittsburg.AlturaRuas + 0.02f, 260000f);
        const float Meio = 12f; // meia largura da fachada

        public static bool Dentro { get; private set; }
        public static bool PainelAberto { get; private set; }

        static readonly Color Navy = new Color(0.043f, 0.12f, 0.23f), Ouro = new Color(0.96f, 0.77f, 0.32f);
        static readonly string[] Nomes = { "Patrícia", "Ricardo", "Juliana", "Marcos", "Fernanda", "Rafael", "Camila", "Eduardo", "Beatriz" };

        Transform predio, raiz, porta;
        GameObject interiorGo;
        Font fonte;
        Material matTexto;
        Vector3 posRua;
        float yawRua;
        bool indoPara;

        enum Tipo { Caixa, Gerente, Atm, Seguranca, Subir, Descer }

        struct Lugar
        {
            public Tipo tipo;
            public Vector3 cliente; // local do interior
            public string nome;
        }

        readonly List<Lugar> lugares = new List<Lugar>();

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            matTexto = materialTexto ? new Material(materialTexto) : new Material(fonte.material);
            matTexto.mainTexture = fonte.material.mainTexture;
            Fachada();
            if (interior) Interior();
            // A calçada da frente sem árvore: a placa e a porta à vista.
            RuaViva.SemArvore = (x, z) => (new Vector2(x, z) - FrenteWeb).sqrMagnitude < 16f * 16f;
            var antes = CameraMapa.PainelEm;
            CameraMapa.PainelEm = tela => (antes != null && antes(tela)) || (painel.width > 0 && painel.Contains(new Vector2(tela.x, Screen.height - tela.y)));
            var teclado = Jogador.TecladoOcupado;
            Jogador.TecladoOcupado = () => (teclado != null && teclado()) || PainelAberto;
            Debug.Log($"[Banco] agência New Bank em {predio.position}: fachada {(fachada ? "do kit" : "lisa")}, interior {(interior ? "Icepun" : "ausente")}, {lugares.Count} lugares de atendimento");
        }

        // ------------------------------------------------------------ materiais e peças

        Material Cor(string nome, Color cor, float suave = 0.2f, float metal = 0f)
        {
            var m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suave);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        static GameObject Caixa(Transform pai, string nome, Vector3 centro, Vector3 tamanho, Material m, bool colisor = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = nome;
            if (!colisor) Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(pai, false);
            go.transform.localPosition = centro;
            go.transform.localScale = tamanho;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        TextMesh Texto(Transform pai, string s, Vector3 p, float rumo, float altura, Color cor)
        {
            var go = new GameObject("Texto: " + s);
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, rumo, 0);
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 96;
            t.characterSize = altura / 9.6f * 1.4f;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.fontStyle = FontStyle.Bold;
            t.color = cor;
            t.text = s;
            go.GetComponent<MeshRenderer>().sharedMaterial = matTexto;
            return t;
        }

        /// <summary>A placa do banco: o painel azul-marinho, a logo (o ícone do app) e o nome em dourado. Frente para +z.</summary>
        void Placa(Transform pai, Vector3 p, float largura, float altura, string subtitulo)
        {
            var placa = new GameObject("Placa New Bank").transform;
            placa.SetParent(pai, false);
            placa.localPosition = p;
            Caixa(placa, "Painel", Vector3.zero, new Vector3(largura, altura, 0.22f), Cor("PlacaNavy", Navy, 0.6f), false);
            Caixa(placa, "Friso", new Vector3(0, -altura / 2 + 0.05f, 0.06f), new Vector3(largura, 0.08f, 0.2f), Cor("PlacaOuro", Ouro, 0.7f, 0.8f), false);
            var logo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(logo.GetComponent<Collider>());
            logo.name = "Logo";
            logo.transform.SetParent(placa, false);
            var lado = altura * 0.78f;
            logo.transform.localPosition = new Vector3(largura / 2 - lado / 2 - altura * 0.15f, 0, 0.115f);
            logo.transform.localRotation = Quaternion.Euler(0, 180, 0);
            logo.transform.localScale = new Vector3(lado, lado, 1);
            var ml = Cor("Logo", Color.white, 0.3f);
            var icone = VisualCelular.Icone("banco");
            ml.SetTexture("_BaseMap", icone);
            ml.mainTexture = icone;
            ml.SetFloat("_Surface", 1);
            ml.SetFloat("_AlphaClip", 1);
            ml.SetFloat("_Cutoff", 0.5f);
            ml.EnableKeyword("_ALPHATEST_ON");
            ml.SetTexture("_EmissionMap", icone);
            ml.SetColor("_EmissionColor", Color.white * 0.6f);
            ml.EnableKeyword("_EMISSION");
            logo.GetComponent<MeshRenderer>().sharedMaterial = ml;
            var texto = Texto(placa, "NEW BANK", new Vector3(-lado / 2 - 0.1f, subtitulo == null ? 0 : altura * 0.1f, 0.12f), 180, altura * (subtitulo == null ? 0.5f : 0.42f), Ouro);
            texto.transform.localRotation = Quaternion.Euler(0, 180, 0);
            if (subtitulo != null)
                Texto(placa, subtitulo, new Vector3(-lado / 2 - 0.1f, -altura * 0.3f, 0.12f), 180, altura * 0.16f, new Color(0.85f, 0.88f, 0.95f));
        }

        // ------------------------------------------------------------ a fachada

        void Fachada()
        {
            var c = CidadePittsburg.ParaUnity(CentroWeb.x, 0, CentroWeb.y);
            var f = CidadePittsburg.ParaUnity(FrenteWeb.x, 0, FrenteWeb.y);
            var frente = new Vector3(f.x - c.x, 0, f.z - c.z).normalized;
            var y = CidadePittsburg.AlturaRuas;
            if (Physics.Raycast(new Vector3(c.x, 300f, c.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > -2 && hit.point.y < 6) y = hit.point.y;
            predio = new GameObject("Agência New Bank").transform;
            predio.SetParent(transform, false);
            predio.SetPositionAndRotation(new Vector3(c.x, y, c.z), Quaternion.LookRotation(frente));
            if (fachada) Instantiate(fachada, predio, false).name = "Fachada";
            else
            {
                Caixa(predio, "Prédio", new Vector3(0, 6.25f, 0), new Vector3(2 * Meio, 12.5f, 2 * Meio), Cor("PredioBanco", new Color(0.78f, 0.76f, 0.72f), 0.25f));
                Caixa(predio, "Vitrine", new Vector3(0, 1.75f, Meio + 0.01f), new Vector3(2 * Meio - 1, 3f, 0.05f), Cor("VidroBanco", new Color(0.2f, 0.3f, 0.38f), 0.9f), false);
            }
            // O corpo do prédio segura o avatar (o kit não tem colisor); a porta é o alvo do clique.
            var corpo = new GameObject("Colisor").AddComponent<BoxCollider>();
            corpo.transform.SetParent(predio, false);
            corpo.center = new Vector3(0, 6.25f, -0.2f);
            corpo.size = new Vector3(2 * Meio, 12.5f, 2 * Meio - 0.4f);
            Placa(predio, new Vector3(0, 4.55f, Meio + 0.35f), 13f, 1.7f, null);
            // A placa de pé da calçada, com o horário.
            Placa(predio, new Vector3(-3.4f, 2.75f, Meio + 0.3f), 3.6f, 0.8f, "Agência Praça · Caixa 24 h");
            var p = new GameObject("PortaNewBank");
            p.transform.SetParent(predio, false);
            p.transform.localPosition = new Vector3(0, 1.3f, Meio + 0.15f);
            var bc = p.AddComponent<BoxCollider>();
            bc.size = new Vector3(2.2f, 2.6f, 0.5f);
            porta = p.transform;
            if (!fachada)
                Caixa(predio, "Porta", new Vector3(0, 1.25f, Meio + 0.03f), new Vector3(1.8f, 2.5f, 0.06f), Cor("PortaBanco", new Color(0.55f, 0.7f, 0.78f), 0.95f), false);
        }

        // ------------------------------------------------------------ o interior

        void Interior()
        {
            raiz = new GameObject("New Bank (por dentro)").transform;
            raiz.SetParent(transform, false);
            raiz.position = Origem;
            interiorGo = Instantiate(interior, raiz, false);
            interiorGo.name = "Interior";
            // A luz do salão (o pacote não traz luz): o térreo e o andar de cima.
            foreach (var (x, yy, z) in new[] { (3.5f, 3.1f, 3f), (10.5f, 3.1f, 3f), (3.5f, 3.1f, 7f), (10.5f, 3.1f, 7f), (7f, 3.1f, 5f), (4f, 7f, 7f), (10f, 7f, 7f), (7f, 7f, 10f) })
            {
                var l = new GameObject("Luz").AddComponent<Light>();
                l.transform.SetParent(raiz, false);
                l.transform.localPosition = new Vector3(x, yy, z);
                l.type = LightType.Point;
                l.range = 9f;
                l.intensity = 2.2f;
                l.color = new Color(1f, 0.96f, 0.9f);
                l.shadows = LightShadows.None;
            }
            // A logo atrás dos caixas e na parede do andar dos gerentes.
            var marca = new GameObject("Marcas").transform;
            marca.SetParent(raiz, false);
            marca.localRotation = Quaternion.Euler(0, 180, 0);
            Placa(marca, new Vector3(-4.6f, 2.75f, -10.85f), 4.6f, 0.9f, null);
            Placa(marca, new Vector3(-6.4f, 6.4f, -11.2f), 4.2f, 0.85f, "Abertura de conta · Gerentes");
            // Os lugares do cliente.
            lugares.Add(new Lugar { tipo = Tipo.Atm, cliente = new Vector3(12.5f, 0, 1.97f), nome = "Caixa eletrônico" });
            lugares.Add(new Lugar { tipo = Tipo.Seguranca, cliente = new Vector3(9.35f, 0, 2.6f), nome = "Segurança" });
            // A escada (no canto, de 0 a 2,75 m): o pé e o topo levam de um andar ao outro.
            lugares.Add(new Lugar { tipo = Tipo.Subir, cliente = new Vector3(1.4f, 0, 5.9f), nome = "Escada" });
            lugares.Add(new Lugar { tipo = Tipo.Descer, cliente = new Vector3(3.6f, 3.9f, 6.2f), nome = "Escada" });
            var n = 0;
            foreach (var x in new[] { 3.63f, 5.38f, 7.13f, 8.88f }) lugares.Add(new Lugar { tipo = Tipo.Caixa, cliente = new Vector3(x, 0, 7.0f), nome = Nomes[n++] });
            foreach (var x in new[] { 3.9f, 5.6f, 7.3f, 9f }) lugares.Add(new Lugar { tipo = Tipo.Gerente, cliente = new Vector3(x, 3.9f, 8.7f), nome = Nomes[n++] });
            interiorGo.SetActive(false);
        }

        // ------------------------------------------------------------ os atendentes

        GLTFast.GltfImport boneco;
        bool comGente;

        IEnumerator PorGente()
        {
            if (comGente) yield break;
            comGente = true;
            var url = System.IO.Path.Combine(Application.streamingAssetsPath, avatarGlb);
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result) { Debug.LogWarning("[Banco] o boneco dos atendentes não carregou"); yield break; }
            boneco = g;
            var gente = new GameObject("Atendentes").transform;
            gente.SetParent(interiorGo.transform, false);
            foreach (var x in new[] { 3.43f, 5.13f, 6.93f, 8.63f }) yield return Pessoa(gente, new Vector3(x, 0.02f, 9.42f), 180, "Sitting_Idle_Loop");
            foreach (var x in new[] { 3.75f, 5.45f, 7.15f, 8.85f }) yield return Pessoa(gente, new Vector3(x, 3.92f, 10.3f), 180, "Sitting_Idle_Loop");
            yield return Pessoa(gente, new Vector3(9.35f, 0, 3.0f), 180, "Idle_Talking_Loop");
        }

        IEnumerator Pessoa(Transform pai, Vector3 p, float rumo, string clipe)
        {
            var go = new GameObject("Atendente");
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, rumo, 0);
            var inst = boneco.InstantiateMainSceneAsync(go.transform);
            while (!inst.IsCompleted) yield return null;
            // O uniforme azul-marinho do banco, com o crachá dourado.
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                foreach (var m in r.materials)
                {
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", Navy * 1.6f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Navy * 1.6f);
                }
            var cracha = Caixa(go.transform, "Crachá", clipe.StartsWith("Sitting") ? new Vector3(0.08f, 1.05f, 0.2f) : new Vector3(0.08f, 1.38f, 0.12f), new Vector3(0.08f, 0.1f, 0.01f), Cor("Cracha", Ouro, 0.6f, 0.6f), false);
            cracha.name = "Crachá";
            var anim = go.GetComponentInChildren<Animation>();
            if (anim != null && anim[clipe] != null)
            {
                anim[clipe].wrapMode = WrapMode.Loop;
                anim.Play(clipe);
            }
        }

        // ------------------------------------------------------------ entrar, atender, sair

        string aviso;
        Action acao;
        Rect painel;
        Lugar? atendimento;
        Vector2 cliqueInicio;

        void Update()
        {
            aviso = null;
            acao = null;
            var jogador = streetView ? streetView.jogador : null;
            if (!predio || !jogador) return;
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto;
            var clique = Clique();
            if (Dentro && !streetView.Ativo)
            {
                Sair(false);
                return;
            }
            if (!Dentro)
            {
                if (!streetView.Ativo || StreetViewCidade.AlvoExtra || PredioAdministrativo.Dentro) { indoPara = false; return; }
                var dist = Vector3.Distance(jogador.transform.position, porta.position);
                // O clique na porta: perto, entra; longe, o avatar anda até ela (o street view já pôs o destino) e entra ao chegar.
                if (clique.HasValue && clique.Value.transform == porta)
                {
                    if (dist < 12f) Entrar();
                    else indoPara = true;
                    return;
                }
                if (clique.HasValue) indoPara = false;
                if (indoPara && dist < 3f) { indoPara = false; Entrar(); return; }
                if (dist < 6f)
                {
                    aviso = interior ? "Entrar no New Bank" : "New Bank: agência em reforma";
                    acao = Entrar;
                }
            }
            else
            {
                var local = raiz.InverseTransformPoint(jogador.transform.position);
                if (clique.HasValue && clique.Value.transform.name.StartsWith("Entrance_")) { Sair(true); return; }
                if (local.z < 1.1f && Mathf.Abs(local.x - 7f) < 1.6f && local.y < 1.5f)
                {
                    aviso = "Sair para a rua";
                    acao = () => Sair(true);
                    atendimento = null;
                }
                else
                {
                    Lugar? perto = null;
                    var melhor = 1.6f;
                    foreach (var l in lugares)
                    {
                        var d = Vector3.Distance(local, l.cliente);
                        if (d < melhor) { melhor = d; perto = l; }
                    }
                    if (perto.HasValue)
                    {
                        var l = perto.Value;
                        aviso = l.tipo switch
                        {
                            Tipo.Atm => "Usar o caixa eletrônico",
                            Tipo.Caixa => $"Falar com o caixa ({l.nome})",
                            Tipo.Gerente => $"Abrir conta e crédito com {l.nome} (gerente)",
                            Tipo.Subir => "Subir ao andar dos gerentes",
                            Tipo.Descer => "Descer ao térreo",
                            _ => "Falar com o segurança",
                        };
                        acao = () => Atender(l);
                        // Saiu de um atendimento para outro lugar (o próximo caixa, a escada): o painel antigo fecha.
                        if (atendimento.HasValue && (atendimento.Value.tipo != l.tipo || atendimento.Value.nome != l.nome)) atendimento = null;
                    }
                    else if (atendimento.HasValue) atendimento = null;
                }
            }
            PainelAberto = atendimento.HasValue;
            if (e && acao != null && !atendimento.HasValue) acao();
            if (atendimento.HasValue && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) atendimento = null;
        }

        /// <summary>O clique sem arrastar no mundo (fora da HUD): o que ele acertou.</summary>
        RaycastHit? Clique()
        {
            var mouse = Mouse.current;
            if (mouse == null || !Camera.main) return null;
            var pos = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) cliqueInicio = pos;
            if (!mouse.leftButton.wasReleasedThisFrame || (pos - cliqueInicio).sqrMagnitude > 16 || CameraMapa.SobreHud(pos)) return null;
            if (Physics.Raycast(Camera.main.ScreenPointToRay(pos), out var hit, 500f, ~0, QueryTriggerInteraction.Ignore)) return hit;
            return null;
        }

        void Atender(Lugar l)
        {
            if (l.tipo == Tipo.Subir || l.tipo == Tipo.Descer)
            {
                var j = streetView.jogador;
                Teleportar(j, raiz.TransformPoint(l.tipo == Tipo.Subir ? new Vector3(4.2f, 4.0f, 6.6f) : new Vector3(1.4f, 0.1f, 5.0f)));
                streetView.yaw = raiz.eulerAngles.y + (l.tipo == Tipo.Subir ? 60f : 150f);
                return;
            }
            if (l.tipo == Tipo.Atm)
            {
                AbrirApp("conta");
                return;
            }
            atendimento = l;
            var b = celular ? celular.Banco : null;
            if (b != null && Sessao.Atual && Sessao.Atual.Logado)
            {
                b.Mensagem = null;
                StartCoroutine(b.Atualizar(Sessao.Atual));
            }
        }

        void AbrirApp(string aba)
        {
            atendimento = null;
            if (celular) celular.AbrirApp("banco", aba);
        }

        public void Entrar()
        {
            if (!interior || !raiz) return;
            var jogador = streetView.jogador;
            posRua = jogador.transform.position;
            yawRua = streetView.yaw;
            Dentro = true;
            interiorGo.SetActive(true);
            StartCoroutine(PorGente());
            Teleportar(jogador, raiz.TransformPoint(new Vector3(7f, 0.1f, 1.6f)));
            jogador.transform.rotation = raiz.rotation;
            streetView.yaw = raiz.eulerAngles.y;
            streetView.pitch = 12f;
            streetView.distancia = Mathf.Min(streetView.distancia, 3.2f);
        }

        void Sair(bool paraRua)
        {
            Dentro = false;
            atendimento = null;
            PainelAberto = false;
            if (interiorGo) interiorGo.SetActive(false);
            if (paraRua)
            {
                // Na calçada, de costas para a porta.
                Teleportar(streetView.jogador, predio.TransformPoint(new Vector3(0, 0.1f, Meio + 2.2f)));
                streetView.yaw = predio.eulerAngles.y;
            }
        }

        static void Teleportar(Jogador jogador, Vector3 p)
        {
            var cc = jogador.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            jogador.transform.position = p;
            jogador.destino = null;
            if (cc) cc.enabled = true;
        }

        // ------------------------------------------------------------ a tela

        GUIStyle sCartao, sBotao, sBotaoCor, sTitulo, sTexto, sAviso, sTecla;
        float esc;

        void Estilos()
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCartao != null && Mathf.Approximately(sTitulo.fontSize, Mathf.RoundToInt(17 * esc))) return;
            sCartao = VisualCelular.Fatia(16, new Color(Navy.r, Navy.g, Navy.b, 0.95f));
            sCartao.padding = new RectOffset(Mathf.RoundToInt(16 * esc), Mathf.RoundToInt(16 * esc), Mathf.RoundToInt(14 * esc), Mathf.RoundToInt(14 * esc));
            sBotao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.1f));
            sBotao.normal.textColor = Color.white;
            sBotao.hover = new GUIStyleState { background = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.2f)).normal.background, textColor = Color.white };
            sBotao.fontSize = Mathf.RoundToInt(13 * esc);
            sBotao.alignment = TextAnchor.MiddleCenter;
            sBotao.border = new RectOffset(10, 10, 10, 10);
            sBotaoCor = new GUIStyle(sBotao) { fontStyle = FontStyle.Bold, normal = { background = VisualCelular.Fatia(10, Ouro).normal.background, textColor = Navy } };
            sBotaoCor.hover = new GUIStyleState { background = VisualCelular.Fatia(10, Color.Lerp(Ouro, Color.white, 0.25f)).normal.background, textColor = Navy };
            sTitulo = new GUIStyle { fontSize = Mathf.RoundToInt(17 * esc), fontStyle = FontStyle.Bold, normal = { textColor = Ouro }, wordWrap = true };
            sTexto = new GUIStyle { fontSize = Mathf.RoundToInt(13 * esc), normal = { textColor = new Color(0.85f, 0.88f, 0.94f) }, wordWrap = true };
            sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
            sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
            sAviso.fontSize = Mathf.RoundToInt(14 * esc);
            sAviso.fontStyle = FontStyle.Bold;
            sAviso.alignment = TextAnchor.MiddleCenter;
            sAviso.border = new RectOffset(18, 18, 18, 18);
            sTecla = new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(8, new Color(0.1f, 0.12f, 0.16f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(12 * esc), border = new RectOffset(8, 8, 8, 8) };
        }

        void OnGUI()
        {
            painel = default;
            if (!streetView || !streetView.Ativo || Celular.Aberto) return;
            Estilos();
            GUI.depth = -5;
            if (Dentro)
            {
                var topo = new Rect(Screen.width / 2f - 160 * esc, 70 * esc, 320 * esc, 30 * esc);
                GUI.Label(topo, "New Bank · Agência Praça", new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(15, new Color(Navy.r, Navy.g, Navy.b, 0.92f)).normal.background, textColor = Ouro }, fontSize = Mathf.RoundToInt(13 * esc) });
            }
            if (atendimento.HasValue) PainelAtendimento(atendimento.Value);
            else if (aviso != null)
            {
                var w = (aviso.Length * 8.2f + 70) * esc;
                var r = new Rect(Screen.width / 2f - w / 2, Screen.height - 74 * esc, w, 38 * esc);
                painel = r;
                if (GUI.Button(r, "      " + aviso, sAviso)) acao?.Invoke();
                GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
            }
        }

        void PainelAtendimento(Lugar l)
        {
            var s = Sessao.Atual;
            var b = celular ? celular.Banco : null;
            var w = 380 * esc;
            var h = (l.tipo == Tipo.Seguranca ? 200 : 270) * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - h - 24 * esc, w, h);
            painel = r;
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 18 * esc;
            var y = r.y + 16 * esc;
            var lw = w - 36 * esc;
            GUI.DrawTexture(new Rect(x, y, 34 * esc, 34 * esc), VisualCelular.Icone("banco"));
            var titulo = l.tipo switch
            {
                Tipo.Gerente => $"{l.nome}, gerente",
                Tipo.Caixa => $"{l.nome}, caixa",
                _ => "Segurança",
            };
            GUI.Label(new Rect(x + 44 * esc, y, lw - 44 * esc, 22 * esc), titulo, sTitulo);
            GUI.Label(new Rect(x + 44 * esc, y + 20 * esc, lw - 44 * esc, 18 * esc), "New Bank · Agência Praça", sTexto);
            y += 48 * esc;
            float Botao(string rotulo, bool cor, Action fazer)
            {
                if (GUI.Button(new Rect(x, y, lw, 32 * esc), rotulo, cor ? sBotaoCor : sBotao)) fazer();
                y += 38 * esc;
                return y;
            }
            string fala;
            if (!s || !s.Logado) fala = "Entre no jogo (aba Jogo, no mapa) para ser atendido.";
            else if (b == null || !b.Lido) fala = "Um momento, estou consultando o seu cadastro...";
            else if (l.tipo == Tipo.Seguranca) fala = b.TemConta
                ? "Bem-vindo de volta! Os caixas ficam no fundo; o caixa eletrônico, aqui à direita; os gerentes, no andar de cima."
                : "Bem-vindo ao New Bank! Para abrir a sua conta, suba a escada: os gerentes atendem no andar de cima.";
            else if (l.tipo == Tipo.Gerente && !b.TemConta) fala = "Olá! Vamos abrir a sua conta? É gratuita e sai na hora: saldo, extrato, depósito, câmbio, empréstimo pela sua reputação e aplicações em THALER.";
            else if (l.tipo == Tipo.Gerente) fala = $"Conta {b.Numero}. Sua reputação é {b.Pontos} ({b.Faixa}): " + (b.Aberto != null
                ? $"há um empréstimo de {b.Aberto.devido.ToString("N2", Formato.Br)} THALER a pagar."
                : b.Limite > 0 ? $"limite de {b.Limite.ToString("N0", Formato.Br)} THALER a {b.JurosBps / 100f:0.#}% em {b.PrazoDias} dias." : "o crédito ainda não está liberado.");
            else if (!b.TemConta) fala = "Para depositar e trocar moedas, abra a conta com um dos gerentes, no andar de cima.";
            else fala = "Posso ajudar com depósito, câmbio ou extrato.";
            var alt = sTexto.CalcHeight(new GUIContent(fala), lw);
            GUI.Label(new Rect(x, y, lw, alt), fala, sTexto);
            y += alt + 12 * esc;
            GUI.enabled = b != null && b.Lido && !b.Ocupado && s && s.Logado;
            if (l.tipo == Tipo.Gerente && b != null && !b.TemConta) Botao(b.Ocupado ? "Abrindo..." : "Abrir minha conta", true, () => StartCoroutine(b.AbrirConta(s)));
            else if (l.tipo == Tipo.Gerente && b != null)
            {
                Botao("Crédito e reputação", true, () => AbrirApp("credito"));
                Botao("Aplicações", false, () => AbrirApp("investir"));
            }
            else if (l.tipo == Tipo.Caixa && b != null && b.TemConta)
            {
                Botao("Depósito e extrato", true, () => AbrirApp("conta"));
                Botao("Câmbio THALER ↔ SCITY", false, () => AbrirApp("cambio"));
            }
            GUI.enabled = true;
            if (b != null && !string.IsNullOrEmpty(b.Mensagem)) { GUI.Label(new Rect(x, y, lw, 36 * esc), b.Mensagem, sTexto); y += 36 * esc; }
            if (GUI.Button(new Rect(x, r.yMax - 46 * esc, lw, 30 * esc), "Obrigado (Esc)", sBotao)) atendimento = null;
        }
    }
}
