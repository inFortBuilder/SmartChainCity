// O Mercado da Prefeitura na rua do street view, no mesmo lugar do mapa web (mercado-rua.js): uma loja de 14 x 12 m num
// lote ao lado da calçada, com a fachada verde, a vitrine, o letreiro com o carrinho do app Mercado e a porta aberta. O
// avatar entra andando, sem tela de transição (a câmera fica dentro pelo telhado). Dentro:
// - quatro gôndolas, uma por grupo do catálogo (grãos e legumes, frutas, proteínas e lanches): E mostra os alimentos e
//   põe o pacote no carrinho (só aqui no cliente);
// - o caixa, com a atendente: E mostra o carrinho e paga; cada pacote vai para a despensa (POST /pantry, um por vez);
// - o balcão de lanches: E come uma unidade na hora (POST /meals).
// As regras e os valores são os do game-core (Mercado.cs, o mesmo estado do app Mercado); a loja só leva até eles.
//
// PREMISSAS: a frente e o rumo do mapa web ([-1409,1; 4860,2], 4,974 rad); pé-direito de 4,5 m e porta de 2,4 m; as
// gôndolas de 6 m em x = ±1,4 e ±4,2; o lugar de uso a até 1,6 m; duas luzes de dentro (o limite do URP por objeto).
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
    public class MercadoRua : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public Celular celular;
        public Material materialBase;
        public Material materialTexto;
        public string avatarGlb = "Avatar/avatar-man.glb";

        /// <summary>O meio da porta, na borda de fora da calçada, e o rumo para dentro (coordenadas do mapa web).</summary>
        public static readonly Vector2 FrenteWeb = new Vector2(-1409.1f, 4860.2f);
        public const float RumoWeb = 4.974f;
        const float W = 14f, D = 12f, H = 4.5f, T = 0.2f, Porta = 1.2f;
        static readonly string[] Grupos = { "grao_legume", "fruta", "proteina", "lanche" };
        static readonly float[] Gondolas = { -4.2f, -1.4f, 1.4f, 4.2f };

        public static bool Dentro { get; private set; }
        public static bool PainelAberto { get; private set; }

        static readonly Color Verde = new Color(0.18f, 0.44f, 0.31f), Creme = new Color(0.91f, 0.89f, 0.83f), Escuro = new Color(0.08f, 0.11f, 0.09f);

        Transform loja;
        Font fonte;
        Material matTexto;

        enum Tipo { Gondola, Caixa, Balcao }

        struct Lugar
        {
            public Tipo tipo;
            public string grupo;
            public Vector3 ponto; // local da loja
        }

        readonly List<Lugar> lugares = new List<Lugar>();
        /// <summary>O carrinho: os pacotes escolhidos nas gôndolas (código do alimento e quantos pacotes).</summary>
        readonly Dictionary<string, int> carrinho = new Dictionary<string, int>();
        Mercado M => celular ? celular.Mercado : null;

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            matTexto = materialTexto ? new Material(materialTexto) : new Material(fonte.material);
            matTexto.mainTexture = fonte.material.mainTexture;
            Montar();
            var arvore = RuaViva.SemArvore;
            RuaViva.SemArvore = (x, z) => (arvore != null && arvore(x, z)) || Perto(x, z);
            var antes = CameraMapa.PainelEm;
            CameraMapa.PainelEm = tela => (antes != null && antes(tela)) || (painel.width > 0 && painel.Contains(new Vector2(tela.x, Screen.height - tela.y)));
            var teclado = Jogador.TecladoOcupado;
            Jogador.TecladoOcupado = () => (teclado != null && teclado()) || PainelAberto;
            StartCoroutine(PorGente());
            Debug.Log($"[Mercado] Mercado da Prefeitura em {loja.position}, {lugares.Count} lugares de uso");
        }

        /// <summary>Sem árvore da calçada na frente nem dentro da loja (coordenadas do mapa web).</summary>
        static bool Perto(float x, float z)
        {
            float s = Mathf.Sin(RumoWeb), c = Mathf.Cos(RumoWeb);
            float dx = x - FrenteWeb.x, dz = z - FrenteWeb.y;
            float lx = dx * c - dz * s, lz = dx * s + dz * c;
            return Mathf.Abs(lx) < W / 2 + 2f && lz > -5f && lz < D + 1f;
        }

        // ------------------------------------------------------------ peças

        readonly Dictionary<string, Material> cores = new Dictionary<string, Material>();

        Material Cor(string nome, Color cor, float suave = 0.2f, float metal = 0f, Color? brilho = null)
        {
            if (cores.TryGetValue(nome, out var pronto)) return pronto;
            var m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suave);
            m.SetFloat("_Metallic", metal);
            if (brilho.HasValue)
            {
                m.SetColor("_EmissionColor", brilho.Value);
                m.EnableKeyword("_EMISSION");
            }
            cores[nome] = m;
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

        static GameObject Bloco(Transform pai, string nome, Vector3 min, Vector3 max, Material m, bool colisor = true) =>
            Caixa(pai, nome, (min + max) / 2f, max - min, m, colisor);

        /// <summary>Um texto que se lê de frente para −z (de fora, quando está na fachada) ou para +z (`paraDentro`).</summary>
        TextMesh Texto(Transform pai, string s, Vector3 p, float altura, Color cor, bool paraDentro = false)
        {
            var go = new GameObject("Texto: " + s);
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = paraDentro ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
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

        /// <summary>O ícone de um app num quadro (a frente para −z, ou +z com `paraDentro`).</summary>
        void Icone(Transform pai, string app, Vector3 p, float lado, bool paraDentro = false)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Ícone " + app;
            q.transform.SetParent(pai, false);
            q.transform.localPosition = p;
            q.transform.localRotation = paraDentro ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
            q.transform.localScale = new Vector3(lado, lado, 1);
            var m = new Material(materialBase ? materialBase : new Material(Shader.Find("Universal Render Pipeline/Lit"))) { name = "Icone " + app };
            var tex = VisualCelular.Icone(app);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            m.SetFloat("_AlphaClip", 1);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetTexture("_EmissionMap", tex);
            m.SetColor("_EmissionColor", Color.white * 0.6f);
            m.EnableKeyword("_EMISSION");
            q.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        // ------------------------------------------------------------ a loja

        void Montar()
        {
            // O rumo para dentro no mapa web é (sen, cos) do rumo; o Unity espelha o x.
            var f = CidadePittsburg.ParaUnity(FrenteWeb.x, 0, FrenteWeb.y);
            var dentroWeb = new Vector2(Mathf.Sin(RumoWeb), Mathf.Cos(RumoWeb));
            var d = CidadePittsburg.ParaUnity(FrenteWeb.x + dentroWeb.x, 0, FrenteWeb.y + dentroWeb.y) - f;
            d.y = 0;
            d.Normalize();
            var meio = f + d * (D / 2);
            var y = CidadePittsburg.AlturaRuas + 0.15f;
            if (Physics.Raycast(new Vector3(meio.x, 300f, meio.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > -2 && hit.point.y < 6) y = hit.point.y;
            loja = new GameObject("Mercado da Prefeitura").transform;
            loja.SetParent(transform, false);
            // Local: x para a direita de quem entra, z para dentro, a partir do meio da porta.
            loja.SetPositionAndRotation(new Vector3(f.x, y, f.z), Quaternion.LookRotation(d));

            var parede = Cor("MercParede", Creme, 0.12f);
            var verde = Cor("MercVerde", Verde, 0.35f);
            var piso = Cor("MercPiso", new Color(0.8f, 0.81f, 0.78f), 0.55f);
            var forro = Cor("MercForro", new Color(0.95f, 0.95f, 0.93f), 0.1f);
            var vidro = Cor("MercVidro", new Color(0.12f, 0.18f, 0.2f), 0.95f);
            var vidroAceso = Cor("MercVidroAceso", new Color(0.12f, 0.18f, 0.2f), 0.95f, 0f, Color.black);
            JanelasNoite.Registrar(vidroAceso, new Color(1f, 0.92f, 0.78f) * 2.6f);

            // O chão (com a calçada até a porta), o forro e o telhado, que segura a câmera dentro.
            Bloco(loja, "Piso", new Vector3(-W / 2, -0.15f, -0.1f), new Vector3(W / 2, 0.02f, D), piso);
            Bloco(loja, "Forro", new Vector3(-W / 2, H - 0.05f, 0), new Vector3(W / 2, H, D), forro);
            Bloco(loja, "Telhado", new Vector3(-W / 2 - 0.2f, H, -0.3f), new Vector3(W / 2 + 0.2f, H + 0.35f, D + 0.2f), verde);
            // As paredes: o fundo, os lados e a frente com a porta no meio e a vitrine dos dois lados.
            Bloco(loja, "Fundo", new Vector3(-W / 2, 0, D - T), new Vector3(W / 2, H, D), parede);
            Bloco(loja, "Lado esquerdo", new Vector3(-W / 2, 0, 0), new Vector3(-W / 2 + T, H, D), parede);
            Bloco(loja, "Lado direito", new Vector3(W / 2 - T, 0, 0), new Vector3(W / 2, H, D), parede);
            foreach (var lado in new[] { -1f, 1f })
            {
                float a = lado * Porta, b = lado * W / 2;
                var x0 = Mathf.Min(a, b);
                var x1 = Mathf.Max(a, b);
                Bloco(loja, "Rodapé da frente", new Vector3(x0, 0, 0), new Vector3(x1, 0.6f, T), verde);
                Bloco(loja, "Vitrine", new Vector3(x0 + 0.1f, 0.6f, 0.06f), new Vector3(x1 - 0.1f, 2.9f, 0.14f), vidroAceso);
                Bloco(loja, "Montante", new Vector3(lado > 0 ? x0 : x1 - 0.12f, 0.6f, 0), new Vector3(lado > 0 ? x0 + 0.12f : x1, 2.9f, T), verde);
                Bloco(loja, "Montante de fora", new Vector3(lado > 0 ? x1 - 0.12f : x0, 0.6f, 0), new Vector3(lado > 0 ? x1 : x0 + 0.12f, 2.9f, T), verde);
            }
            Bloco(loja, "Frente em cima", new Vector3(-W / 2, 2.9f, 0), new Vector3(W / 2, H, T), parede);
            // A marquise verde e o letreiro com o carrinho do app.
            Bloco(loja, "Marquise", new Vector3(-W / 2 - 0.2f, 2.95f, -1.4f), new Vector3(W / 2 + 0.2f, 3.1f, 0), verde, false);
            var placa = new GameObject("Letreiro").transform;
            placa.SetParent(loja, false);
            placa.localPosition = new Vector3(0, 3.75f, -0.12f);
            Caixa(placa, "Painel", Vector3.zero, new Vector3(7.2f, 1.05f, 0.14f), Cor("MercPlaca", Verde * 0.85f, 0.4f, 0f, Verde * 0.4f), false);
            Icone(placa, "mercado", new Vector3(-2.95f, 0, -0.08f), 0.82f);
            Texto(placa, "MERCADO", new Vector3(0.45f, 0.08f, -0.08f), 0.5f, Color.white);
            Texto(placa, "da Prefeitura", new Vector3(0.45f, -0.34f, -0.08f), 0.16f, new Color(0.85f, 1f, 0.9f));

            // As gôndolas: uma por grupo, com as prateleiras e as caixas dos produtos na cor do grupo.
            var metal = Cor("MercGondola", new Color(0.86f, 0.87f, 0.88f), 0.5f, 0.4f);
            var cartaz = Cor("MercCartaz", Verde, 0.3f);
            for (var g = 0; g < Gondolas.Length; g++)
            {
                var gx = Gondolas[g];
                var grupo = Grupos[g];
                Bloco(loja, "Gôndola " + grupo, new Vector3(gx - 0.45f, 0, 3.5f), new Vector3(gx + 0.45f, 0.12f, 9.5f), metal);
                Bloco(loja, "Divisória " + grupo, new Vector3(gx - 0.04f, 0.12f, 3.5f), new Vector3(gx + 0.04f, 1.8f, 9.5f), metal);
                var cor = CorDoGrupo(grupo);
                var sorteio = new System.Random(g * 7 + 3);
                for (var p = 0; p < 4; p++)
                {
                    var py = 0.35f + p * 0.42f;
                    foreach (var lado in new[] { -1f, 1f })
                    {
                        Bloco(loja, "Prateleira", new Vector3(lado < 0 ? gx - 0.45f : gx + 0.04f, py - 0.03f, 3.5f), new Vector3(lado < 0 ? gx - 0.04f : gx + 0.45f, py, 9.5f), metal, false);
                        for (var z = 3.65f; z < 9.35f; z += 0.32f)
                        {
                            var tom = Color.Lerp(cor, Color.white, (float)sorteio.NextDouble() * 0.35f);
                            var alt = 0.18f + (float)sorteio.NextDouble() * 0.14f;
                            var x0 = lado < 0 ? gx - 0.42f : gx + 0.1f;
                            Bloco(loja, "Produto", new Vector3(x0, py, z), new Vector3(x0 + 0.32f, py + alt, z + 0.26f), Cor($"MercProduto{grupo}{Mathf.RoundToInt(tom.r * 8)}{Mathf.RoundToInt(tom.g * 8)}", tom, 0.35f), false);
                        }
                    }
                }
                // O cartaz do grupo em cima da gôndola, para quem entra.
                var c = Caixa(loja, "Cartaz " + grupo, new Vector3(gx, 2.6f, 3.45f), new Vector3(1.9f, 0.42f, 0.05f), cartaz, false);
                Texto(c.transform.parent, Mercado.NomeGrupo(grupo), new Vector3(gx, 2.6f, 3.41f), 0.16f, Color.white);
                foreach (var lado in new[] { -1f, 1f })
                    for (var s = 0; s < 3; s++)
                        lugares.Add(new Lugar { tipo = Tipo.Gondola, grupo = grupo, ponto = new Vector3(gx + lado * 1.0f, 0, 4.5f + s * 2f) });
            }

            // O caixa (à direita de quem entra) e o balcão de lanches (à esquerda).
            var balcao = Cor("MercBalcao", new Color(0.35f, 0.25f, 0.18f), 0.4f);
            var tampo = Cor("MercTampo", new Color(0.2f, 0.2f, 0.21f), 0.7f, 0.2f);
            Bloco(loja, "Caixa", new Vector3(3.0f, 0, 1.2f), new Vector3(6.2f, 0.95f, 2.0f), balcao);
            Bloco(loja, "Tampo do caixa", new Vector3(2.95f, 0.95f, 1.15f), new Vector3(6.25f, 1.0f, 2.05f), tampo, false);
            Bloco(loja, "Esteira", new Vector3(3.2f, 1.0f, 1.35f), new Vector3(5.0f, 1.03f, 1.85f), Cor("MercEsteira", new Color(0.05f, 0.05f, 0.05f), 0.3f), false);
            Bloco(loja, "Leitor", new Vector3(5.3f, 1.0f, 1.4f), new Vector3(5.7f, 1.25f, 1.8f), Cor("MercLeitor", new Color(0.1f, 0.1f, 0.12f), 0.6f), false);
            Bloco(loja, "Balcão de lanches", new Vector3(-6.2f, 0, 1.2f), new Vector3(-3.0f, 0.95f, 2.0f), balcao);
            Bloco(loja, "Tampo dos lanches", new Vector3(-6.25f, 0.95f, 1.15f), new Vector3(-2.95f, 1.0f, 2.05f), tampo, false);
            Bloco(loja, "Vitrine de lanches", new Vector3(-6.0f, 1.0f, 1.35f), new Vector3(-3.6f, 1.45f, 1.85f), Cor("MercVitrineLanche", new Color(0.7f, 0.85f, 0.9f), 0.95f), false);
            foreach (var (x, nome) in new[] { (4.6f, "CAIXA"), (-4.6f, "LANCHES") })
            {
                Caixa(loja, "Placa " + nome, new Vector3(x, 2.55f, 1.6f), new Vector3(1.7f, 0.4f, 0.05f), cartaz, false);
                Texto(loja, nome, new Vector3(x, 2.55f, 1.56f), 0.18f, Color.white);
            }
            lugares.Add(new Lugar { tipo = Tipo.Caixa, ponto = new Vector3(4.6f, 0, 2.7f) });
            lugares.Add(new Lugar { tipo = Tipo.Balcao, ponto = new Vector3(-4.6f, 0, 2.7f) });

            // A luz de dentro: duas, uma na frente e uma no fundo (o URP acende poucas por objeto).
            foreach (var z in new[] { 3f, 8.5f })
            {
                var l = new GameObject("Luz do mercado").AddComponent<Light>();
                l.transform.SetParent(loja, false);
                l.transform.localPosition = new Vector3(0, H - 0.4f, z);
                l.type = LightType.Point;
                l.range = 11f;
                l.intensity = 3.2f;
                l.color = new Color(1f, 0.97f, 0.9f);
                l.shadows = LightShadows.None;
            }
            // As luminárias no forro.
            var luminaria = Cor("MercLuminaria", Color.white, 0.2f, 0f, Color.white * 1.6f);
            foreach (var x in new[] { -4.2f, 0f, 4.2f })
                Bloco(loja, "Luminária", new Vector3(x - 0.3f, H - 0.08f, 1.5f), new Vector3(x + 0.3f, H - 0.05f, D - 1.5f), luminaria, false);
        }

        static Color CorDoGrupo(string g) => g switch
        {
            "fruta" => new Color(0.85f, 0.27f, 0.23f),
            "grao_legume" => new Color(0.88f, 0.7f, 0.26f),
            "proteina" => new Color(0.55f, 0.35f, 0.23f),
            "lanche" => new Color(0.6f, 0.36f, 0.82f),
            _ => new Color(0.3f, 0.69f, 0.31f),
        };

        bool comGente;

        IEnumerator PorGente()
        {
            if (comGente) yield break;
            comGente = true;
            var url = System.IO.Path.Combine(Application.streamingAssetsPath, avatarGlb);
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result) { Debug.LogWarning("[Mercado] a atendente do caixa não carregou"); yield break; }
            var go = new GameObject("Atendente do caixa");
            go.transform.SetParent(loja, false);
            go.transform.localPosition = new Vector3(4.6f, 0.02f, 0.75f);
            go.transform.localRotation = Quaternion.Euler(0, 0, 0);
            var inst = g.InstantiateMainSceneAsync(go.transform);
            while (!inst.IsCompleted) yield return null;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                foreach (var m in r.materials)
                {
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", Verde);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Verde);
                }
            var anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(go.GetComponentInChildren<Animation>());
            if (anim != null && anim["Idle_Talking_Loop"] != null)
            {
                anim["Idle_Talking_Loop"].wrapMode = WrapMode.Loop;
                anim.Play("Idle_Talking_Loop");
            }
        }

        // ------------------------------------------------------------ usar

        string aviso;
        Action acao;
        Rect painel;
        Lugar? uso;
        Vector2 rolagem;
        bool pagando;
        string resultado;

        void Update()
        {
            aviso = null;
            acao = null;
            var jogador = streetView ? streetView.jogador : null;
            if (!loja || !jogador || !streetView.Ativo)
            {
                Dentro = false;
                uso = null;
                PainelAberto = false;
                return;
            }
            var local = loja.InverseTransformPoint(jogador.transform.position);
            var dentro = Mathf.Abs(local.x) < W / 2 && local.z > 0.1f && local.z < D && Mathf.Abs(local.y) < 3f;
            if (dentro && !Dentro && M != null && Sessao.Atual && Sessao.Atual.Logado) StartCoroutine(M.Atualizar(Sessao.Atual));
            Dentro = dentro;
            if (!dentro)
            {
                uso = null;
                PainelAberto = false;
                return;
            }
            Lugar? perto = null;
            var melhor = 1.6f;
            foreach (var l in lugares)
            {
                var d = Vector2.Distance(new Vector2(local.x, local.z), new Vector2(l.ponto.x, l.ponto.z));
                if (d < melhor) { melhor = d; perto = l; }
            }
            if (perto.HasValue)
            {
                var l = perto.Value;
                aviso = l.tipo switch
                {
                    Tipo.Gondola => $"Ver {Mercado.NomeGrupo(l.grupo).ToLowerInvariant()}",
                    Tipo.Caixa => carrinho.Count > 0 ? $"Pagar no caixa ({Pacotes()} pacote{(Pacotes() == 1 ? "" : "s")})" : "Falar com o caixa",
                    _ => "Pedir no balcão de lanches",
                };
                acao = () => Usar(l);
                if (uso.HasValue && (uso.Value.tipo != l.tipo || uso.Value.grupo != l.grupo)) uso = null;
            }
            else if (uso.HasValue && !pagando) uso = null;
            PainelAberto = uso.HasValue;
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto;
            if (e && acao != null && !uso.HasValue) acao();
            if (uso.HasValue && !pagando && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) uso = null;
        }

        void Usar(Lugar l)
        {
            uso = l;
            rolagem = Vector2.zero;
            resultado = null;
            if (M != null)
            {
                M.Mensagem = null;
                if (Sessao.Atual && Sessao.Atual.Logado) StartCoroutine(M.Atualizar(Sessao.Atual));
            }
        }

        int Pacotes() => carrinho.Values.Sum();

        decimal Total(Mercado m) => carrinho.Sum(p => (m.Achar(p.Key)?.precoPacote ?? 0) * p.Value);

        int Unidades(Mercado m) => carrinho.Sum(p => (m.Achar(p.Key)?.pacote ?? 0) * p.Value);

        /// <summary>Paga o carrinho: um pacote de cada vez para a despensa; o que falhar fica no carrinho.</summary>
        IEnumerator Pagar()
        {
            var m = M;
            var s = Sessao.Atual;
            if (m == null || !s || !s.Logado || pagando) yield break;
            pagando = true;
            var ok = 0;
            string erro = null;
            foreach (var codigo in carrinho.Keys.ToList())
            {
                var f = m.Achar(codigo);
                while (f != null && carrinho.TryGetValue(codigo, out var n) && n > 0)
                {
                    while (m.Ocupado) yield return null;
                    yield return m.Abastecer(s, f);
                    if (m.UltimoOk)
                    {
                        ok++;
                        if (n == 1) carrinho.Remove(codigo);
                        else carrinho[codigo] = n - 1;
                    }
                    else
                    {
                        erro = m.Mensagem ?? "Não foi possível pagar agora.";
                        break;
                    }
                }
                if (erro != null) break;
            }
            pagando = false;
            resultado = erro == null ? $"Pago: {ok} pacote{(ok == 1 ? "" : "s")} na despensa." : (ok > 0 ? $"{ok} pago(s). " : "") + erro;
        }

        // ------------------------------------------------------------ a tela

        GUIStyle sCartao, sBotao, sBotaoCor, sTitulo, sTexto, sMudo, sAviso, sTecla;
        float esc;

        void Estilos()
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCartao != null && Mathf.Approximately(sTitulo.fontSize, Mathf.RoundToInt(17 * esc))) return;
            sCartao = VisualCelular.Fatia(16, new Color(Escuro.r, Escuro.g, Escuro.b, 0.95f));
            sBotao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.1f));
            sBotao.normal.textColor = Color.white;
            sBotao.hover = new GUIStyleState { background = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.2f)).normal.background, textColor = Color.white };
            sBotao.fontSize = Mathf.RoundToInt(13 * esc);
            sBotao.alignment = TextAnchor.MiddleCenter;
            sBotao.border = new RectOffset(10, 10, 10, 10);
            var claro = Color.Lerp(Verde, Color.white, 0.15f);
            sBotaoCor = new GUIStyle(sBotao) { fontStyle = FontStyle.Bold, normal = { background = VisualCelular.Fatia(10, claro).normal.background, textColor = Color.white } };
            sBotaoCor.hover = new GUIStyleState { background = VisualCelular.Fatia(10, Color.Lerp(claro, Color.white, 0.2f)).normal.background, textColor = Color.white };
            sTitulo = new GUIStyle { fontSize = Mathf.RoundToInt(17 * esc), fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.55f, 0.92f, 0.65f) }, wordWrap = true };
            sTexto = new GUIStyle { fontSize = Mathf.RoundToInt(13 * esc), normal = { textColor = new Color(0.9f, 0.9f, 0.88f) }, wordWrap = true };
            sMudo = new GUIStyle(sTexto) { fontSize = Mathf.RoundToInt(11 * esc), normal = { textColor = new Color(0.65f, 0.68f, 0.66f) } };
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
            if (!Dentro || !streetView || !streetView.Ativo || Celular.Aberto) return;
            Estilos();
            GUI.depth = -5;
            var topo = new Rect(Screen.width / 2f - 160 * esc, 70 * esc, 320 * esc, 30 * esc);
            var titulo = carrinho.Count > 0 ? $"Mercado da Prefeitura · carrinho: {Pacotes()}" : "Mercado da Prefeitura";
            GUI.Label(topo, titulo, new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(15, new Color(Verde.r, Verde.g, Verde.b, 0.92f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(13 * esc) });
            if (uso.HasValue) Painel(uso.Value);
            else if (aviso != null)
            {
                var w = (aviso.Length * 8.2f + 70) * esc;
                var r = new Rect(Screen.width / 2f - w / 2, Screen.height - 74 * esc, w, 38 * esc);
                painel = r;
                if (GUI.Button(r, "      " + aviso, sAviso)) acao?.Invoke();
                GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
            }
        }

        void Painel(Lugar l)
        {
            var s = Sessao.Atual;
            var m = M;
            var w = 400 * esc;
            var h = 430 * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - h - 24 * esc, w, h);
            painel = r;
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 18 * esc;
            var y = r.y + 16 * esc;
            var lw = w - 36 * esc;
            GUI.DrawTexture(new Rect(x, y, 34 * esc, 34 * esc), VisualCelular.Icone("mercado"));
            var titulo = l.tipo switch
            {
                Tipo.Gondola => Mercado.NomeGrupo(l.grupo),
                Tipo.Caixa => "Caixa",
                _ => "Balcão de lanches",
            };
            GUI.Label(new Rect(x + 44 * esc, y, lw - 44 * esc, 22 * esc), titulo, sTitulo);
            var lido = m != null && m.Lido;
            var linha = lido ? $"Alimentação {m.Alimentacao}/{Mercado.Maximo} · despensa {m.NaDespensa}/{m.Capacidade}" : "Mercado da Prefeitura";
            GUI.Label(new Rect(x + 44 * esc, y + 20 * esc, lw - 44 * esc, 18 * esc), linha, sMudo);
            y += 48 * esc;
            var rodape = r.yMax - 44 * esc;

            if (!s || !s.Logado) GUI.Label(new Rect(x, y, lw, 40 * esc), "Entre no jogo (aba Jogo, no mapa) para comprar.", sTexto);
            else if (!lido) GUI.Label(new Rect(x, y, lw, 20 * esc), "Um momento...", sTexto);
            else if (l.tipo == Tipo.Gondola) Gondola(m, l.grupo, x, y, lw, rodape - 44 * esc);
            else if (l.tipo == Tipo.Caixa) CaixaPainel(m, x, y, lw, rodape - 44 * esc);
            else Balcao(m, x, y, lw, rodape - 44 * esc);

            var msg = resultado ?? (lido ? m.Mensagem : null);
            if (!string.IsNullOrEmpty(msg)) GUI.Label(new Rect(x, rodape - 40 * esc, lw, 38 * esc), msg, sMudo);
            GUI.enabled = !pagando;
            if (GUI.Button(new Rect(x, rodape, lw, 28 * esc), "Fechar (Esc)", sBotao)) uso = null;
            GUI.enabled = true;
        }

        /// <summary>A lista de alimentos com rolagem; `linha` desenha cada um (devolve a altura usada).</summary>
        void Lista(System.Collections.Generic.IEnumerable<Mercado.Alimento> itens, float x, float y, float lw, float ate, Func<Mercado.Alimento, Rect, float> linha)
        {
            var lista = itens.ToList();
            var alt = 46 * esc;
            var area = new Rect(x, y, lw, Mathf.Max(40 * esc, ate - y));
            rolagem = GUI.BeginScrollView(area, rolagem, new Rect(0, 0, lw - 18 * esc, lista.Count * alt));
            for (var i = 0; i < lista.Count; i++) linha(lista[i], new Rect(0, i * alt, lw - 18 * esc, alt - 6 * esc));
            GUI.EndScrollView();
        }

        void Gondola(Mercado m, string grupo, float x, float y, float lw, float ate)
        {
            GUI.Label(new Rect(x, y, lw, 18 * esc), "O pacote vai para o carrinho; pague no caixa.", sMudo);
            y += 22 * esc;
            Lista(m.Alimentos.Where(f => f.grupo == grupo), x, y, lw, ate, (f, c) =>
            {
                carrinho.TryGetValue(f.codigo, out var n);
                GUI.Label(new Rect(c.x, c.y, c.width * 0.55f, 20 * esc), f.rotulo + (n > 0 ? $" ({n})" : ""), new GUIStyle(sTexto) { fontStyle = FontStyle.Bold, wordWrap = false });
                GUI.Label(new Rect(c.x, c.y + 20 * esc, c.width * 0.55f, 18 * esc), $"{f.pacote} un. · energia {Sinal(f.energia)} · saúde {Sinal(f.saude)}", sMudo);
                var cabe = m.NaDespensa + Unidades(m) + f.pacote <= m.Capacidade;
                GUI.enabled = cabe && !pagando;
                if (GUI.Button(new Rect(c.xMax - c.width * 0.42f, c.y + 4 * esc, c.width * 0.42f, 30 * esc), cabe ? $"+ {f.precoPacote.ToString("N2", Formato.Br)}" : "Despensa cheia", sBotaoCor))
                {
                    carrinho[f.codigo] = n + 1;
                    resultado = $"{f.rotulo} no carrinho.";
                }
                GUI.enabled = true;
                return c.height;
            });
        }

        void CaixaPainel(Mercado m, float x, float y, float lw, float ate)
        {
            if (carrinho.Count == 0)
            {
                GUI.Label(new Rect(x, y, lw, 60 * esc), "Olá! O carrinho está vazio: escolha os pacotes nas gôndolas e volte aqui para pagar. Para comer agora, vá ao balcão de lanches.", sTexto);
                return;
            }
            var total = Total(m);
            GUI.Label(new Rect(x, y, lw, 20 * esc), $"{Pacotes()} pacote(s), {Unidades(m)} unidades · total {total.ToString("N2", Formato.Br)} THALER", sTexto);
            y += 26 * esc;
            Lista(carrinho.Keys.Select(m.Achar).Where(f => f != null), x, y, lw, ate - 40 * esc, (f, c) =>
            {
                var n = carrinho[f.codigo];
                GUI.Label(new Rect(c.x, c.y, c.width * 0.6f, 20 * esc), $"{n} × {f.rotulo}", new GUIStyle(sTexto) { fontStyle = FontStyle.Bold, wordWrap = false });
                GUI.Label(new Rect(c.x, c.y + 20 * esc, c.width * 0.6f, 18 * esc), $"{(f.precoPacote * n).ToString("N2", Formato.Br)} THALER", sMudo);
                GUI.enabled = !pagando;
                if (GUI.Button(new Rect(c.xMax - c.width * 0.3f, c.y + 4 * esc, c.width * 0.3f, 30 * esc), "Tirar 1", sBotao))
                {
                    if (n <= 1) carrinho.Remove(f.codigo);
                    else carrinho[f.codigo] = n - 1;
                }
                GUI.enabled = true;
                return c.height;
            });
            var ok = total <= Sessao.Atual.Thaler;
            GUI.enabled = !pagando && !m.Ocupado && ok && !m.Internado;
            if (GUI.Button(new Rect(x, ate - 34 * esc, lw, 30 * esc), pagando ? "Pagando..." : ok ? $"Pagar {total.ToString("N2", Formato.Br)} THALER" : "Saldo de THALER insuficiente", sBotaoCor))
                StartCoroutine(Pagar());
            GUI.enabled = true;
        }

        void Balcao(Mercado m, float x, float y, float lw, float ate)
        {
            GUI.Label(new Rect(x, y, lw, 18 * esc), m.Satisfeito ? "Satisfeito: coma quando a alimentação baixar." : $"Come uma unidade na hora: +{m.PontosPorRefeicao} de alimentação.", sMudo);
            y += 22 * esc;
            Lista(m.Alimentos.OrderBy(f => f.grupo == "lanche" ? 0 : 1), x, y, lw, ate, (f, c) =>
            {
                GUI.Label(new Rect(c.x, c.y, c.width * 0.55f, 20 * esc), f.rotulo, new GUIStyle(sTexto) { fontStyle = FontStyle.Bold, wordWrap = false });
                GUI.Label(new Rect(c.x, c.y + 20 * esc, c.width * 0.55f, 18 * esc), $"energia {Sinal(f.energia)} · saúde {Sinal(f.saude)}", sMudo);
                GUI.enabled = !m.Ocupado && !m.Satisfeito && !m.Internado && f.preco <= Sessao.Atual.Thaler;
                if (GUI.Button(new Rect(c.xMax - c.width * 0.42f, c.y + 4 * esc, c.width * 0.42f, 30 * esc), $"Comer · {f.preco.ToString("N2", Formato.Br)}", sBotaoCor))
                {
                    resultado = null;
                    StartCoroutine(m.Comer(Sessao.Atual, f));
                }
                GUI.enabled = true;
                return c.height;
            });
        }

        static string Sinal(int n) => n > 0 ? $"+{n}" : n.ToString();
    }
}
