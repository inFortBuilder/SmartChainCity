// A Loja do jogo e a Farmácia na rua do street view, nos mesmos lugares do mapa web (lojas-rua.js): duas lojas de 12 x 10 m
// ao lado da calçada, com a casca do Mercado da Prefeitura (fachada na cor da loja, vitrine acesa à noite, marquise e
// letreiro). O avatar entra andando pela porta. Dentro:
// - Loja do jogo: os itens do catálogo em expositores (roupas 1–3 à esquerda, eletrodomésticos à direita, móveis no
//   fundo e, no meio, a ferramenta de trabalho, a cama e o skate). E abre o item; comprar pede confirmação (é dinheiro);
// - Farmácia: o balcão com o farmacêutico vende o remédio da doença em curso; as graves só o hospital trata.
// As regras e os valores são os do game-core (LojaJogo.cs); a loja só leva até eles.
//
// PREMISSAS: os lugares e o rumo do mapa web, o tamanho (12 x 10 m, pé-direito de 4,2 m) e a arrumação dos expositores;
// o lugar de uso a até 1,3 m.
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
    public class LojasRua : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public Material materialBase;
        public Material materialTexto;
        public string avatarGlb = "Avatar/avatar-man.glb";

        const float W = 12f, D = 10f, H = 4.2f, T = 0.2f, Porta = 1.2f, Alcance = 1.3f;

        sealed class Spec
        {
            public string id, rotulo, letreiro, sub;
            public Color cor;
            public Vector2 frente; // web
            public float rumo;
        }

        static readonly Spec[] Specs =
        {
            new Spec { id = "loja", rotulo = "Loja do jogo", letreiro = "LOJA", sub = "roupas · casa · trabalho", cor = Hex(0x7a3e9d), frente = new Vector2(-1385.7f, 4872.5f), rumo = 1.885f },
            new Spec { id = "farmacia", rotulo = "Farmácia", letreiro = "FARMÁCIA", sub = "remédios", cor = Hex(0x1f8a70), frente = new Vector2(-1402.6f, 4836.5f), rumo = 1.885f },
        };

        public static bool Dentro { get; private set; }
        public static bool PainelAberto { get; private set; }

        static readonly Color Creme = new Color(0.93f, 0.92f, 0.9f), Escuro = new Color(0.09f, 0.08f, 0.11f);

        sealed class Lugar
        {
            public Spec loja;
            public string item; // código do item da Loja; null: o balcão da Farmácia
            public Vector3 ponto; // local da loja
        }

        sealed class Construida
        {
            public Spec spec;
            public Transform raiz;
            public readonly List<Lugar> lugares = new List<Lugar>();
        }

        readonly List<Construida> lojas = new List<Construida>();
        readonly LojaJogo modelo = new LojaJogo();
        Font fonte;
        Material matTexto;
        bool expositores;

        static Color Hex(int c) => new Color(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f);

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            matTexto = materialTexto ? new Material(materialTexto) : new Material(fonte.material);
            matTexto.mainTexture = fonte.material.mainTexture;
            foreach (var s in Specs) lojas.Add(Montar(s));
            var arvore = RuaViva.SemArvore;
            RuaViva.SemArvore = (x, z) => (arvore != null && arvore(x, z)) || Specs.Any(s => Perto(s, x, z));
            var antes = CameraMapa.PainelEm;
            CameraMapa.PainelEm = tela => (antes != null && antes(tela)) || (painel.width > 0 && painel.Contains(new Vector2(tela.x, Screen.height - tela.y)));
            var teclado = Jogador.TecladoOcupado;
            Jogador.TecladoOcupado = () => (teclado != null && teclado()) || PainelAberto;
            StartCoroutine(Farmaceutica(lojas.First(l => l.spec.id == "farmacia")));
            Debug.Log($"[Lojas] {string.Join(", ", lojas.Select(l => $"{l.spec.rotulo} em {l.raiz.position}"))}");
        }

        /// <summary>Sem árvore da calçada na frente nem dentro da loja (coordenadas do mapa web).</summary>
        static bool Perto(Spec s, float x, float z)
        {
            float sn = Mathf.Sin(s.rumo), c = Mathf.Cos(s.rumo);
            float dx = x - s.frente.x, dz = z - s.frente.y;
            float lx = dx * c - dz * sn, lz = dx * sn + dz * c;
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

        /// <summary>Um texto que se lê de frente para −z (de fora, na fachada).</summary>
        void Texto(Transform pai, string s, Vector3 p, float altura, Color cor)
        {
            var go = new GameObject("Texto: " + s);
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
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
        }

        // ------------------------------------------------------------ as lojas

        Construida Montar(Spec s)
        {
            // O rumo para dentro no mapa web é (sen, cos) do rumo; o Unity espelha o x.
            var f = CidadePittsburg.ParaUnity(s.frente.x, 0, s.frente.y);
            var d = CidadePittsburg.ParaUnity(s.frente.x + Mathf.Sin(s.rumo), 0, s.frente.y + Mathf.Cos(s.rumo)) - f;
            d.y = 0;
            d.Normalize();
            var meio = f + d * (D / 2);
            var y = CidadePittsburg.AlturaRuas + 0.15f;
            if (Physics.Raycast(new Vector3(meio.x, 300f, meio.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > -2 && hit.point.y < 6) y = hit.point.y;
            var raiz = new GameObject(s.rotulo).transform;
            raiz.SetParent(transform, false);
            // Local: x para a direita de quem entra, z para dentro, a partir do meio da porta.
            raiz.SetPositionAndRotation(new Vector3(f.x, y, f.z), Quaternion.LookRotation(d));
            var loja = new Construida { spec = s, raiz = raiz };

            var parede = Cor("LojaParede", Creme, 0.12f);
            var cor = Cor("Loja" + s.id, s.cor, 0.35f);
            var piso = Cor("LojaPiso", new Color(0.84f, 0.82f, 0.79f), 0.6f);
            var forro = Cor("LojaForro", new Color(0.96f, 0.96f, 0.95f), 0.1f);
            var vidroAceso = Cor("LojaVidroAceso" + s.id, new Color(0.12f, 0.16f, 0.2f), 0.95f, 0f, Color.black);
            JanelasNoite.Registrar(vidroAceso, new Color(1f, 0.93f, 0.8f) * 2.6f);

            Bloco(raiz, "Piso", new Vector3(-W / 2, -0.15f, -0.1f), new Vector3(W / 2, 0.02f, D), piso);
            Bloco(raiz, "Forro", new Vector3(-W / 2, H - 0.05f, 0), new Vector3(W / 2, H, D), forro);
            Bloco(raiz, "Telhado", new Vector3(-W / 2 - 0.2f, H, -0.3f), new Vector3(W / 2 + 0.2f, H + 0.35f, D + 0.2f), cor);
            Bloco(raiz, "Fundo", new Vector3(-W / 2, 0, D - T), new Vector3(W / 2, H, D), parede);
            Bloco(raiz, "Lado esquerdo", new Vector3(-W / 2, 0, 0), new Vector3(-W / 2 + T, H, D), parede);
            Bloco(raiz, "Lado direito", new Vector3(W / 2 - T, 0, 0), new Vector3(W / 2, H, D), parede);
            foreach (var lado in new[] { -1f, 1f })
            {
                float a = lado * Porta, b = lado * W / 2;
                var x0 = Mathf.Min(a, b);
                var x1 = Mathf.Max(a, b);
                Bloco(raiz, "Rodapé da frente", new Vector3(x0, 0, 0), new Vector3(x1, 0.6f, T), cor);
                Bloco(raiz, "Vitrine", new Vector3(x0 + 0.1f, 0.6f, 0.06f), new Vector3(x1 - 0.1f, 2.8f, 0.14f), vidroAceso);
                Bloco(raiz, "Montante", new Vector3(lado > 0 ? x0 : x1 - 0.12f, 0.6f, 0), new Vector3(lado > 0 ? x0 + 0.12f : x1, 2.8f, T), cor);
                Bloco(raiz, "Montante de fora", new Vector3(lado > 0 ? x1 - 0.12f : x0, 0.6f, 0), new Vector3(lado > 0 ? x1 : x0 + 0.12f, 2.8f, T), cor);
            }
            Bloco(raiz, "Frente em cima", new Vector3(-W / 2, 2.8f, 0), new Vector3(W / 2, H, T), parede);
            Bloco(raiz, "Marquise", new Vector3(-W / 2 - 0.2f, 2.85f, -1.3f), new Vector3(W / 2 + 0.2f, 3.0f, 0), cor, false);
            var placa = new GameObject("Letreiro").transform;
            placa.SetParent(raiz, false);
            placa.localPosition = new Vector3(0, 3.6f, -0.12f);
            Caixa(placa, "Painel", Vector3.zero, new Vector3(6.4f, 0.95f, 0.14f), Cor("LojaPlaca" + s.id, s.cor * 0.85f, 0.4f, 0f, s.cor * 0.45f), false);
            Texto(placa, s.letreiro, new Vector3(0.35f, 0.08f, -0.08f), 0.46f, Color.white);
            Texto(placa, s.sub, new Vector3(0.35f, -0.3f, -0.08f), 0.15f, new Color(1f, 1f, 1f, 0.85f));
            // O símbolo: uma cruz na Farmácia e um cabide na Loja.
            var simbolo = Cor("LojaSimbolo", Color.white, 0.3f, 0f, Color.white * 0.8f);
            if (s.id == "farmacia")
            {
                Caixa(placa, "Cruz", new Vector3(-2.55f, 0, -0.09f), new Vector3(0.62f, 0.2f, 0.03f), simbolo, false);
                Caixa(placa, "Cruz", new Vector3(-2.55f, 0, -0.09f), new Vector3(0.2f, 0.62f, 0.03f), simbolo, false);
            }
            else
            {
                Caixa(placa, "Cabide", new Vector3(-2.55f, -0.08f, -0.09f), new Vector3(0.62f, 0.06f, 0.03f), simbolo, false);
                var gancho = Caixa(placa, "Cabide", new Vector3(-2.72f, 0.08f, -0.09f), new Vector3(0.42f, 0.06f, 0.03f), simbolo, false);
                gancho.transform.localRotation = Quaternion.Euler(0, 0, 38);
                gancho = Caixa(placa, "Cabide", new Vector3(-2.38f, 0.08f, -0.09f), new Vector3(0.42f, 0.06f, 0.03f), simbolo, false);
                gancho.transform.localRotation = Quaternion.Euler(0, 0, -38);
                Caixa(placa, "Cabide", new Vector3(-2.55f, 0.27f, -0.09f), new Vector3(0.05f, 0.14f, 0.03f), simbolo, false);
            }

            if (s.id == "farmacia")
            {
                // O balcão no meio e as prateleiras de remédios no fundo.
                var branco = Cor("FarmBalcao", Color.white, 0.5f);
                Bloco(raiz, "Balcão", new Vector3(-2.5f, 0, 5.65f), new Vector3(2.5f, 1.0f, 6.35f), branco);
                Bloco(raiz, "Tampo", new Vector3(-2.55f, 1.0f, 5.6f), new Vector3(2.55f, 1.05f, 6.4f), Cor("FarmTampo", s.cor, 0.6f));
                var prat = Cor("FarmPrateleira", new Color(0.7f, 0.87f, 0.86f), 0.4f);
                var sorteio = new System.Random(31);
                foreach (var x in new[] { -4f, -1.3f, 1.3f, 4f })
                {
                    Bloco(raiz, "Prateleira", new Vector3(x - 1.1f, 0, 9.3f), new Vector3(x + 1.1f, 2.0f, 9.8f), prat);
                    for (var py = 0.35f; py < 1.9f; py += 0.45f)
                        for (var px = x - 1.0f; px < x + 0.95f; px += 0.2f)
                        {
                            var tom = Color.Lerp(Color.white, new[] { s.cor, new Color(0.9f, 0.4f, 0.3f), new Color(0.3f, 0.5f, 0.85f) }[sorteio.Next(3)], (float)sorteio.NextDouble() * 0.7f);
                            Bloco(raiz, "Remédio", new Vector3(px, py, 9.12f), new Vector3(px + 0.14f, py + 0.18f + (float)sorteio.NextDouble() * 0.08f, 9.3f), Cor($"FarmCaixa{Mathf.RoundToInt(tom.r * 6)}{Mathf.RoundToInt(tom.g * 6)}{Mathf.RoundToInt(tom.b * 6)}", tom, 0.3f), false);
                        }
                }
                Caixa(raiz, "Placa", new Vector3(0, 2.6f, 6.0f), new Vector3(1.8f, 0.4f, 0.05f), Cor("LojaPlaca" + s.id, s.cor, 0.4f), false);
                Texto(raiz, "BALCÃO", new Vector3(0, 2.6f, 5.96f), 0.17f, Color.white);
                loja.lugares.Add(new Lugar { loja = s, ponto = new Vector3(0, 0, 4.8f) });
            }

            // A luz de dentro: duas (o URP acende poucas por objeto) e as luminárias.
            foreach (var z in new[] { 2.8f, 7.5f })
            {
                var l = new GameObject("Luz da loja").AddComponent<Light>();
                l.transform.SetParent(raiz, false);
                l.transform.localPosition = new Vector3(0, H - 0.4f, z);
                l.type = LightType.Point;
                l.range = 10f;
                l.intensity = 3.2f;
                l.color = new Color(1f, 0.97f, 0.92f);
                l.shadows = LightShadows.None;
            }
            var luminaria = Cor("LojaLuminaria", Color.white, 0.2f, 0f, Color.white * 1.6f);
            foreach (var x in new[] { -3.5f, 0f, 3.5f })
                Bloco(raiz, "Luminária", new Vector3(x - 0.3f, H - 0.08f, 1.5f), new Vector3(x + 0.3f, H - 0.05f, D - 1.5f), luminaria, false);
            return loja;
        }

        /// <summary>Os expositores da Loja do jogo, a partir do catálogo (lojas-rua.js, shopDisplays).</summary>
        void Expositores()
        {
            var loja = lojas.FirstOrDefault(l => l.spec.id == "loja");
            if (loja == null || expositores || modelo.Itens.Count == 0) return;
            expositores = true;
            var pedestal = Cor("LojaPedestal", new Color(0.88f, 0.88f, 0.88f), 0.4f);
            void Por(LojaJogo.Item i, Vector2 em, Vector2 lugar, Vector3 tam, Color c)
            {
                Bloco(loja.raiz, "Pedestal " + i.codigo, new Vector3(em.x - tam.x / 2 - 0.1f, 0, em.y - tam.z / 2 - 0.1f), new Vector3(em.x + tam.x / 2 + 0.1f, 0.3f, em.y + tam.z / 2 + 0.1f), pedestal);
                Bloco(loja.raiz, "Expositor " + i.codigo, new Vector3(em.x - tam.x / 2, 0.3f, em.y - tam.z / 2), new Vector3(em.x + tam.x / 2, 0.3f + tam.y, em.y + tam.z / 2), Cor("LojaItem" + i.codigo, c, 0.45f), false);
                // A etiqueta com o nome e o preço, de frente para quem entra.
                Texto(loja.raiz, $"{Curto(i)}\n{i.preco.ToString("N2", Formato.Br)}", new Vector3(em.x, 0.3f + tam.y + 0.28f, em.y), 0.085f, new Color(0.25f, 0.12f, 0.33f));
                loja.lugares.Add(new Lugar { loja = loja.spec, item = i.codigo, ponto = new Vector3(lugar.x, 0, lugar.y) });
            }
            var roupas = new[] { Hex(0x6c8ebf), Hex(0x9b59b6), Hex(0xe67e22) };
            var r = 0;
            foreach (var i in modelo.Itens.Where(i => i.tipo == "roupa"))
            {
                Por(i, new Vector2(-5.1f, 2.5f + r * 2), new Vector2(-3.9f, 2.5f + r * 2), new Vector3(0.5f, 1.2f, 0.5f), roupas[r % 3]);
                r++;
            }
            var e = 0;
            foreach (var i in modelo.Itens.Where(i => i.tipo == "eletro"))
            {
                var tam = i.codigo switch { "fogao" => new Vector3(0.7f, 0.9f, 0.6f), "geladeira" => new Vector3(0.7f, 1.8f, 0.65f), "micro_ondas" => new Vector3(0.5f, 0.3f, 0.4f), _ => new Vector3(0.6f, 0.8f, 0.6f) };
                Por(i, new Vector2(5.1f, 2.5f + e * 2), new Vector2(3.9f, 2.5f + e * 2), tam, Hex(0xdfe3e6));
                e++;
            }
            var m = 0;
            foreach (var i in modelo.Itens.Where(i => i.tipo == "movel"))
            {
                var tam = i.codigo switch { "sofa" => new Vector3(1.8f, 0.8f, 0.8f), "mesa" => new Vector3(1.2f, 0.75f, 0.8f), "guarda_roupa" => new Vector3(1.0f, 1.9f, 0.6f), _ => new Vector3(1f, 1f, 0.6f) };
                Por(i, new Vector2(-3 + m * 3, 8.9f), new Vector2(-3 + m * 3, 7.6f), tam, Hex(0x8d6e63));
                m++;
            }
            foreach (var (tipo, x, tam, c) in new[] { ("ferramenta", -1.6f, new Vector3(0.5f, 0.5f, 0.5f), Hex(0x546e7a)), ("cama", 0f, new Vector3(1.4f, 0.5f, 2.0f), Hex(0xb0bec5)), ("skate", 1.6f, new Vector3(0.8f, 0.12f, 0.25f), Hex(0xff7043)) })
            {
                var i = modelo.Itens.FirstOrDefault(it => it.tipo == tipo);
                if (i != null) Por(i, new Vector2(x, 5f), new Vector2(x, 3.6f), tam, c);
            }
            Debug.Log($"[Lojas] Loja do jogo com {loja.lugares.Count} expositores");
        }

        IEnumerator Farmaceutica(Construida farmacia)
        {
            var url = System.IO.Path.Combine(Application.streamingAssetsPath, avatarGlb);
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result) { Debug.LogWarning("[Lojas] o farmacêutico não carregou"); yield break; }
            var go = new GameObject("Farmacêutico");
            go.transform.SetParent(farmacia.raiz, false);
            go.transform.localPosition = new Vector3(0, 0.02f, 6.9f);
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var inst = g.InstantiateMainSceneAsync(go.transform);
            while (!inst.IsCompleted) yield return null;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                foreach (var mt in r.materials)
                {
                    if (mt.HasProperty("baseColorFactor")) mt.SetColor("baseColorFactor", Color.white);
                    if (mt.HasProperty("_BaseColor")) mt.SetColor("_BaseColor", Color.white);
                }
            var anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(go.GetComponentInChildren<Animation>());
            if (anim != null && anim["Idle_Talking_Loop"] != null)
            {
                anim["Idle_Talking_Loop"].wrapMode = WrapMode.Loop;
                anim.Play("Idle_Talking_Loop");
            }
        }

        // ------------------------------------------------------------ usar

        Construida aqui;
        string aviso;
        Action acao;
        Rect painel;
        Lugar uso;
        string confirmar; // o código do item (ou da doença) esperando a confirmação

        void Update()
        {
            aviso = null;
            acao = null;
            var jogador = streetView ? streetView.jogador : null;
            Construida dentro = null;
            Vector3 local = default;
            if (jogador && streetView.Ativo)
                foreach (var l in lojas)
                {
                    var p = l.raiz.InverseTransformPoint(jogador.transform.position);
                    if (Mathf.Abs(p.x) < W / 2 && p.z > 0.1f && p.z < D && Mathf.Abs(p.y) < 3f) { dentro = l; local = p; break; }
                }
            var s = Sessao.Atual;
            if (dentro != null && dentro != aqui && s && s.Logado) StartCoroutine(Ler(s));
            aqui = dentro;
            Dentro = dentro != null;
            if (dentro == null)
            {
                uso = null;
                PainelAberto = false;
                return;
            }
            Lugar perto = null;
            var melhor = Alcance;
            foreach (var l in dentro.lugares)
            {
                var d = Vector2.Distance(new Vector2(local.x, local.z), new Vector2(l.ponto.x, l.ponto.z));
                if (d < melhor) { melhor = d; perto = l; }
            }
            if (perto != null)
            {
                var item = perto.item != null ? modelo.Itens.FirstOrDefault(i => i.codigo == perto.item) : null;
                aviso = item != null ? $"{Curto(item)} · {item.preco.ToString("N2", Formato.Br)}" : "Falar com o farmacêutico";
                acao = () => Usar(perto);
                if (uso != null && uso != perto) uso = null;
            }
            else if (!modelo.Ocupado) uso = null;
            PainelAberto = uso != null;
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto;
            if (e && acao != null && uso == null) acao();
            if (uso != null && !modelo.Ocupado && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) uso = null;
        }

        IEnumerator Ler(Sessao s)
        {
            while (modelo.Ocupado) yield return null;
            yield return modelo.Atualizar(s);
            Expositores();
        }

        static string Curto(LojaJogo.Item i) => i.rotulo.Split(" (")[0];

        void Usar(Lugar l)
        {
            uso = l;
            confirmar = null;
            modelo.Mensagem = null;
            if (Sessao.Atual && Sessao.Atual.Logado) StartCoroutine(Ler(Sessao.Atual));
        }

        // ------------------------------------------------------------ a tela

        GUIStyle sCartao, sBotao, sBotaoCor, sTitulo, sTexto, sMudo, sAviso, sTecla;
        float esc;
        Color corEstilo;

        void Estilos(Color c)
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCartao != null && corEstilo == c && Mathf.Approximately(sTitulo.fontSize, Mathf.RoundToInt(17 * esc))) return;
            corEstilo = c;
            sCartao = VisualCelular.Fatia(16, new Color(Escuro.r, Escuro.g, Escuro.b, 0.95f));
            sBotao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.1f));
            sBotao.normal.textColor = Color.white;
            sBotao.hover = new GUIStyleState { background = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.2f)).normal.background, textColor = Color.white };
            sBotao.fontSize = Mathf.RoundToInt(13 * esc);
            sBotao.alignment = TextAnchor.MiddleCenter;
            sBotao.border = new RectOffset(10, 10, 10, 10);
            var claro = Color.Lerp(c, Color.white, 0.15f);
            sBotaoCor = new GUIStyle(sBotao) { fontStyle = FontStyle.Bold, normal = { background = VisualCelular.Fatia(10, claro).normal.background, textColor = Color.white } };
            sBotaoCor.hover = new GUIStyleState { background = VisualCelular.Fatia(10, Color.Lerp(claro, Color.white, 0.2f)).normal.background, textColor = Color.white };
            sTitulo = new GUIStyle { fontSize = Mathf.RoundToInt(17 * esc), fontStyle = FontStyle.Bold, normal = { textColor = Color.Lerp(c, Color.white, 0.55f) }, wordWrap = true };
            sTexto = new GUIStyle { fontSize = Mathf.RoundToInt(13 * esc), normal = { textColor = new Color(0.9f, 0.9f, 0.88f) }, wordWrap = true };
            sMudo = new GUIStyle(sTexto) { fontSize = Mathf.RoundToInt(11 * esc), normal = { textColor = new Color(0.66f, 0.66f, 0.7f) } };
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
            if (aqui == null || !streetView || !streetView.Ativo || Celular.Aberto) return;
            var c = aqui.spec.cor;
            Estilos(c);
            GUI.depth = -5;
            var topo = new Rect(Screen.width / 2f - 150 * esc, 70 * esc, 300 * esc, 30 * esc);
            GUI.Label(topo, aqui.spec.rotulo, new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(15, new Color(c.r, c.g, c.b, 0.92f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(13 * esc) });
            if (uso != null) Painel(uso);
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
            var w = 380 * esc;
            var h = (l.item != null ? 250 : modelo.Doencas.Count == 0 ? 210 : 330) * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - h - 24 * esc, w, h);
            painel = r;
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 18 * esc;
            var y = r.y + 16 * esc;
            var lw = w - 36 * esc;
            var item = l.item != null ? modelo.Itens.FirstOrDefault(i => i.codigo == l.item) : null;
            GUI.Label(new Rect(x, y, lw, 22 * esc), item != null ? Curto(item) : "Balcão da Farmácia", sTitulo);
            GUI.Label(new Rect(x, y + 22 * esc, lw, 18 * esc), s && s.Logado ? $"Saldo: {s.Thaler.ToString("N2", Formato.Br)} THALER" : aqui.spec.rotulo, sMudo);
            y += 50 * esc;
            var rodape = r.yMax - 44 * esc;
            if (!s || !s.Logado) GUI.Label(new Rect(x, y, lw, 40 * esc), "Entre no jogo (aba Jogo, no mapa) para comprar.", sTexto);
            else if (!modelo.Lido) GUI.Label(new Rect(x, y, lw, 20 * esc), "Um momento...", sTexto);
            else if (modelo.Internado) GUI.Label(new Rect(x, y, lw, 40 * esc), "Internado: sem loja por enquanto.", sTexto);
            else if (item != null) ItemPainel(s, item, x, y, lw, rodape - 44 * esc);
            else Balcao(s, x, y, lw, rodape - 44 * esc);

            if (!string.IsNullOrEmpty(modelo.Mensagem)) GUI.Label(new Rect(x, rodape - 40 * esc, lw, 38 * esc), modelo.Mensagem, sMudo);
            GUI.enabled = !modelo.Ocupado;
            if (GUI.Button(new Rect(x, rodape, lw, 28 * esc), "Fechar (Esc)", sBotao)) uso = null;
            GUI.enabled = true;
        }

        /// <summary>O botão de compra em dois toques: o primeiro mostra o valor, o segundo paga (é dinheiro).</summary>
        bool Comprar(Rect b, string chave, string rotulo, decimal preco, bool pode)
        {
            var armado = confirmar == chave;
            GUI.enabled = pode && !modelo.Ocupado && preco <= Sessao.Atual.Thaler;
            var texto = modelo.Ocupado && armado ? "Comprando..." : preco > Sessao.Atual.Thaler ? "Saldo de THALER insuficiente" : armado ? $"Confirmar: pagar {preco.ToString("N2", Formato.Br)} THALER" : $"{rotulo} · {preco.ToString("N2", Formato.Br)}";
            var clicou = false;
            if (armado)
            {
                var meio = b.width * 0.66f;
                if (GUI.Button(new Rect(b.x, b.y, meio - 4 * esc, b.height), texto, sBotaoCor)) clicou = true;
                GUI.enabled = !modelo.Ocupado;
                if (GUI.Button(new Rect(b.x + meio, b.y, b.width - meio, b.height), "Cancelar", sBotao)) confirmar = null;
            }
            else if (GUI.Button(b, texto, sBotaoCor))
            {
                confirmar = chave;
                modelo.Mensagem = null;
            }
            GUI.enabled = true;
            if (!clicou) return false;
            confirmar = null;
            return true;
        }

        void ItemPainel(Sessao s, LojaJogo.Item i, float x, float y, float lw, float ate)
        {
            var tem = modelo.Tem(i);
            GUI.Label(new Rect(x, y, lw, 60 * esc), Descricao(i, tem), sTexto);
            if (Comprar(new Rect(x, ate - 34 * esc, lw, 32 * esc), i.codigo, "Comprar", i.preco, !tem))
                StartCoroutine(modelo.Comprar(s, i));
        }

        string Descricao(LojaJogo.Item i, bool tem)
        {
            if (tem) return i.tipo == "skate" ? $"O skate ainda aguenta {modelo.ViagensSkate} viagem(ns)." : "O avatar já tem este item (ou um melhor).";
            var extra = i.tipo switch
            {
                "roupa" => modelo.Roupa > 0 ? $" Hoje: roupa {modelo.Roupa}." : "",
                "ferramenta" => modelo.FerramentaAte is DateTime t && t > DateTime.UtcNow ? $" Já tem até {t.ToLocalTime():dd/MM HH:mm}; compra soma dias." : "",
                _ => "",
            };
            var uso2 = i.tipo switch
            {
                "eletro" => i.codigo == "geladeira" ? " Despensa maior e +1 de saúde ao cozinhar." : " Para cozinhar em casa (rende mais).",
                "movel" => " Com cama, sofá, mesa e guarda-roupa, a casa fica completa: +1 de felicidade ao acordar.",
                _ => "",
            };
            return i.rotulo + "." + uso2 + extra;
        }

        void Balcao(Sessao s, float x, float y, float lw, float ate)
        {
            var preco = modelo.PrecoRemedio;
            if (modelo.Doencas.Count == 0)
            {
                GUI.Label(new Rect(x, y, lw, 60 * esc), $"Bom dia! O avatar não está doente. Quando estiver, o remédio custa {preco.ToString("N2", Formato.Br)} THALER e cura em {Math.Round(modelo.ChanceCura * 100)}% das vezes.", sTexto);
                return;
            }
            GUI.Label(new Rect(x, y, lw, 18 * esc), $"Remédio: {preco.ToString("N2", Formato.Br)} THALER, cura em {Math.Round(modelo.ChanceCura * 100)}% das vezes.", sMudo);
            y += 24 * esc;
            foreach (var d in modelo.Doencas)
            {
                if (y > ate - 40 * esc) break;
                GUI.Label(new Rect(x, y, lw * 0.5f, 20 * esc), d.rotulo, new GUIStyle(sTexto) { fontStyle = FontStyle.Bold });
                GUI.Label(new Rect(x, y + 20 * esc, lw * 0.5f, 18 * esc), d.ate is DateTime t ? $"passa às {t.ToLocalTime():HH:mm}" : "", sMudo);
                if (d.grave) GUI.Label(new Rect(x + lw * 0.45f, y + 4 * esc, lw * 0.55f, 34 * esc), "Grave: só o hospital trata.", sMudo);
                else if (Comprar(new Rect(x + lw * 0.42f, y + 4 * esc, lw * 0.58f, 30 * esc), "doenca:" + d.codigo, "Remédio", preco, true))
                    StartCoroutine(modelo.Remedio(s, d));
                y += 46 * esc;
            }
        }
    }
}
