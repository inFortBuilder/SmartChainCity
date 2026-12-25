// O bairro de férias: a continuação da rua que terminava na rotatória ao lado do Parque Ecológico, com 20 casas
// mobiliadas para comprar e alugar por dia (Ferias.cs e a aba Férias do app Casa). Sem lote, sítio nem rua embaixo:
// a faixa de 92 m × 360 m em volta de (-809; 5660), conferida com o lotes.bin e as ruas do cidade.glb.
// - A rua, as casas, os jardins e a rotatória do fim são prefabs do pacote comprado da Finward Studios (fora do git,
//   preparados pelo MontarBairroFerias do Editor). Sem eles, aparece só o asfalto da rua, e o resto do jogo segue igual.
// - Os móveis, os colisores deles e as luzes de cada casa só existem com a câmera perto (Mobiliar).
// - As portas abrem sozinhas para quem pode entrar: o hóspede, o dono da casa vazia ou qualquer um nas casas em visitação
//   (à venda ou para alugar). A casa alugada para outro, ou fora do aluguel, fica trancada.
// - A placa na frente de cada casa diz o que ela é (para alugar, à venda, sua, alugada), e o E abre o card no celular.
// - À noite (CicloDia), acendem os postes, as varandas, as luzes de dentro e as janelas. De dia, só as de dentro da
//   casa em que a câmera está.
//
// PREMISSAS: a ordem dos modelos é a do world (VACATION_HOUSES em services/world/src/domain/vacation.ts, conferida num
// teste de lá); ímpares a oeste e pares a leste, da entrada para o fim; os casarões são as duas últimas casas.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class BairroFerias : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public RegiaoCidade regiao;
        public StreetViewCidade streetView;
        public Celular celular;

        public static BairroFerias Atual { get; private set; }

        // ------------------------------------------------------------ o lugar (na web: x, z; z cresce para o sul)

        /// <summary>O modelo de cada casa, do nº 1 ao 20.</summary>
        public static readonly string[] Modelos =
        {
            "sobrado", "azul", "tijolinho", "mansardas", "azul", "sobrado", "mansardas", "tijolinho", "sobrado", "azul",
            "tijolinho", "mansardas", "azul", "sobrado", "mansardas", "tijolinho", "sobrado", "azul", "casarao", "casarao",
        };

        /// <summary>O meio da rua e onde ela começa (na rotatória que já existia, de raio 11,5 m em (-808,7; 5467,3)).</summary>
        const float RuaX = -808.72f, RuaZ = 5478f;
        const float Entrada = 12f, Fundo = 39f, TamanhoFim = 52f;
        const float MeiaPista = 3.9f;
        static float Testada(string modelo) => modelo == "casarao" ? 46f : 28f;

        static readonly float FimZ = RuaZ + Entrada + Enumerable.Range(0, Modelos.Length / 2).Sum(i => Testada(Modelos[i * 2]));

        /// <summary>A área plana (CidadePittsburg.Reserva): o centro (web), a largura e o comprimento.</summary>
        public static (Vector2 c, float w, float d) Reserva => (new Vector2(RuaX, (RuaZ + FimZ + TamanhoFim) / 2), Fundo * 2 + 4, FimZ + TamanhoFim - RuaZ);

        /// <summary>Onde o GPS leva: a rua que chega à rotatória.</summary>
        public static readonly Vector2 EntradaWeb = new Vector2(RuaX, 5452f);

        /// <summary>O pedaço da rotatória antiga em que a rua do bairro entra: sem calçada, árvore nem poste.</summary>
        public static bool NaBoca(float x, float z) => Mathf.Abs(x - RuaX) < 9f && z > 5474f && z < 5486f;

        /// <summary>O asfalto do bairro: a rua e o anel da rotatória do fim.</summary>
        public static bool Dirigivel(float x, float z)
        {
            var dx = Mathf.Abs(x - RuaX);
            if (dx <= MeiaPista && z >= RuaZ - 4f && z <= FimZ + 14f) return true;
            var r = new Vector2(dx, z - (FimZ + TamanhoFim / 2)).magnitude;
            return r >= RaioIlha && r <= RaioAnel;
        }

        const float RaioIlha = 7.6f, RaioAnel = 14.6f;

        /// <summary>O meio da testada da casa (web) e o lado dela: +1 a oeste (o +x do Unity), -1 a leste.</summary>
        static (float z, int lado) Frente(int numero)
        {
            var par = (numero - 1) / 2;
            var z = RuaZ + Entrada;
            for (var i = 0; i < par; i++) z += Testada(Modelos[i * 2]);
            return (z + Testada(Modelos[numero - 1]) / 2, numero % 2 == 1 ? 1 : -1);
        }

        /// <summary>O ponto do Unity para o mapa olhar: a casa, ou o meio do bairro (0).</summary>
        public static Vector3 Lugar(int numero)
        {
            if (numero < 1 || numero > Modelos.Length) return CidadePittsburg.ParaUnity(RuaX, 4f, (RuaZ + FimZ) / 2);
            var (z, lado) = Frente(numero);
            return CidadePittsburg.ParaUnity(RuaX, 4f, z) + Vector3.right * (lado * 18f);
        }

        // ------------------------------------------------------------ o estado

        class Porta
        {
            public Transform t;
            public Quaternion fechada;
            public Vector3 meio; // o meio do vão, no mundo, com a porta fechada
            public Vector3 paraDentro; // atravessa a porta, para o lado do meio da casa
            public Collider[] colisores;
            public bool deFora, trancada;
            public float aberta, sentido = 1;
        }

        class Imovel
        {
            public int numero;
            public string modelo;
            public Transform raiz;
            public Vector3 centro;
            public readonly List<Porta> portas = new List<Porta>();
            public readonly List<Light> luzes = new List<Light>(); // da rua e da varanda
            public GameObject dentro;
            public readonly List<Light> luzesDentro = new List<Light>();
            public MeshRenderer casa;
            public Transform placa;
            public TextMesh titulo, linha;
            public Renderer painel;
            public bool janelasAcesas;
        }

        readonly List<Imovel> imoveis = new List<Imovel>();
        readonly Dictionary<string, GameObject> moveis = new Dictionary<string, GameObject>();
        readonly HashSet<string> carregando = new HashSet<string>();
        readonly Dictionary<Material, Material> vidroAceso = new Dictionary<Material, Material>();
        readonly Dictionary<Color, Material> paineis = new Dictionary<Color, Material>();
        CicloDia ciclo;
        Material matTexto;
        Font fonte;
        float proximaOlhada, proximaLeitura;
        bool noite;
        string aviso;
        int numeroPerto;

        /// <summary>As casas montadas (0 sem o pacote) e as mobiliadas agora, para o teste.</summary>
        public int Casas => imoveis.Count;
        public int Mobiliadas => imoveis.Count(i => i.dentro);
        public string Aviso => aviso;

        void Awake() => Atual = this;

        void OnDestroy()
        {
            if (Atual == this) Atual = null;
            if (celular) celular.Ferias.Mudou -= AtualizarPlacas;
        }

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            while (regiao && !regiao.Pronto) yield return null;
            fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // O material com teste de profundidade (o da fonte desenha por cima de tudo, e a placa se leria por trás).
            matTexto = new Material(regiao && regiao.materialTexto ? regiao.materialTexto : fonte.material) { mainTexture = fonte.material.mainTexture };
            var raiz = new GameObject("Bairro de férias").transform;
            raiz.SetParent(transform, false);
            var lotes = new Dictionary<string, GameObject>();
            foreach (var m in Modelos.Distinct())
            {
                var pedido = Resources.LoadAsync<GameObject>("FeriasLote_" + m);
                yield return pedido;
                if (pedido.asset is GameObject g) lotes[m] = g;
            }
            if (lotes.Count < Modelos.Distinct().Count())
            {
                // Para a cidade não ficar com uma rua que não leva a nada.
                Asfalto(raiz, Chao);
                Debug.Log("[Bairro de férias] sem as casas (rode SmartChainCity/Montar bairro de férias): só a rua.");
                yield break;
            }
            Solto(raiz, "FeriasEntrada", RuaZ);
            Solto(raiz, "FeriasFim", FimZ);
            for (var n = 1; n <= Modelos.Length; n++)
            {
                Montar(raiz, n, lotes[Modelos[n - 1]]);
                if (n % 4 == 0) yield return null;
            }
            Physics.SyncTransforms();
            // Por baixo das emendas entre os prefabs.
            Asfalto(raiz, Chao - 0.03f);
            Beiradas(raiz);
            PlacaDaEntrada(raiz);
            if (celular)
            {
                celular.Ferias.Mudou += AtualizarPlacas;
                AtualizarPlacas();
            }
            Debug.Log($"[Bairro de férias] {imoveis.Count} casas, da rotatória até z = {FimZ + TamanhoFim:0}.");
        }

        // ------------------------------------------------------------ a montagem

        /// <summary>O asfalto do pacote um dedo acima do chão da cidade.</summary>
        const float Chao = CidadePittsburg.AlturaRuas + 0.01f;

        void Solto(Transform raiz, string nome, float z)
        {
            var pf = Resources.Load<GameObject>(nome);
            if (!pf) return;
            var t = Instantiate(pf, raiz).transform;
            t.SetPositionAndRotation(CidadePittsburg.ParaUnity(RuaX, Chao, z), Quaternion.identity);
            Longe(t.gameObject);
        }

        void Montar(Transform raiz, int numero, GameObject prefab)
        {
            var (z, lado) = Frente(numero);
            var t = Instantiate(prefab, raiz).transform;
            t.name = $"Casa {numero}";
            // O prefab tem a casa para o -z: a oeste ela vai para o +x do Unity, e a leste, para o -x.
            t.SetPositionAndRotation(CidadePittsburg.ParaUnity(RuaX, Chao, z), Quaternion.Euler(0, -90f * lado, 0));
            var i = new Imovel { numero = numero, modelo = Modelos[numero - 1], raiz = t, centro = t.TransformPoint(new Vector3(0, 2f, -20f)) };
            i.casa = t.Find("Casa").GetComponent<MeshRenderer>();
            Longe(t.gameObject);
            foreach (Transform p in t.Find("Portas"))
            {
                var r = p.GetComponent<Renderer>().bounds;
                // A folha é fina no sentido de quem passa por ela.
                var fina = r.size.x < r.size.z ? Vector3.right : Vector3.forward;
                var para = Vector3.Dot(fina, i.casa.bounds.center - r.center) < 0 ? -fina : fina;
                i.portas.Add(new Porta
                {
                    t = p,
                    fechada = p.rotation,
                    meio = r.center,
                    paraDentro = para,
                    colisores = p.GetComponents<Collider>(),
                    deFora = p.name == "Fora",
                    trancada = p.name == "Trancada" || p.name == "Garagem",
                });
            }
            foreach (Transform m in t)
            {
                if (m.name == "LuzRua") i.luzes.Add(Luz(m, LightType.Spot, 26f, 260f, PostesLed.CorLed, 130f));
                else if (m.name == "LuzVaranda") i.luzes.Add(Luz(m, LightType.Point, 7f, 5f, new Color(1f, 0.8f, 0.55f)));
                else if (m.name == "Piscina") Agua(m);
            }
            Placa(i);
            imoveis.Add(i);
        }

        /// <summary>O jardim miúdo (o que mais pesa na placa de vídeo) some a ~90 m, e as portas, quando já são um ponto na tela.</summary>
        static void Longe(GameObject go)
        {
            foreach (var (nome, tela) in new[] { ("Verde", 0.36f), ("Portas", 0.12f) })
            {
                var t = go.transform.Find(nome);
                if (!t) continue;
                var g = t.gameObject.AddComponent<LODGroup>();
                g.SetLODs(new[] { new LOD(tela, t.GetComponentsInChildren<Renderer>()) });
                g.RecalculateBounds();
            }
        }

        static Light Luz(Transform t, LightType tipo, float alcance, float forca, Color cor, float angulo = 0)
        {
            var l = t.gameObject.AddComponent<Light>();
            l.type = tipo;
            l.range = alcance;
            l.intensity = forca;
            l.color = cor;
            l.shadows = LightShadows.None;
            l.enabled = false;
            if (tipo == LightType.Spot)
            {
                l.spotAngle = angulo;
                l.innerSpotAngle = angulo * 0.5f;
                t.rotation = Quaternion.LookRotation(Vector3.down);
            }
            return l;
        }

        void Agua(Transform m)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(q.GetComponent<Collider>());
            q.name = "Água da piscina";
            q.transform.SetParent(m, false);
            q.transform.localScale = new Vector3(1f, 0.01f, 1f);
            q.GetComponent<Renderer>().sharedMaterial = Cor(new Color(0.12f, 0.52f, 0.66f), 0.95f);
        }

        Material Cor(Color cor, float liso = 0.25f)
        {
            if (paineis.TryGetValue(cor, out var m)) return m;
            m = regiao && regiao.materialBase ? new Material(regiao.materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Bairro de férias";
            m.SetTexture("_BaseMap", null);
            m.mainTexture = null;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", liso);
            return paineis[cor] = m;
        }

        /// <summary>
        /// O barranco em volta do bairro: o gramado do pacote fica até meio metro acima do chão da cidade, e a borda
        /// apareceria vazia. Uma parede de terra segue a altura do gramado, medida ponto a ponto.
        /// </summary>
        void Beiradas(Transform raiz)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            void Borda(Vector3 a, Vector3 b, Vector3 paraDentro)
            {
                var n = Mathf.CeilToInt(Vector3.Distance(a, b));
                for (var k = 0; k <= n; k++)
                {
                    var p = Vector3.Lerp(a, b, k / (float)n);
                    var y = Physics.Raycast(p + paraDentro * 0.15f + Vector3.up * 1.2f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : Chao;
                    // Os dois lados: o de fora e o de dentro (a borda da rua, vista de cima).
                    v.Add(new Vector3(p.x, Mathf.Clamp(y, Chao, Chao + 0.6f), p.z));
                    v.Add(new Vector3(p.x, Chao - 0.3f, p.z));
                    if (k == 0) continue;
                    var i = v.Count - 4;
                    tri.AddRange(new[] { i, i + 1, i + 2, i + 2, i + 1, i + 3, i, i + 2, i + 1, i + 2, i + 3, i + 1 });
                }
            }
            var casarao = FimZ - Testada("casarao");
            foreach (var s in new[] { 1f, -1f })
            {
                Vector3 P(float x, float z) => new Vector3(-RuaX + s * x, Chao, z);
                var dentro = Vector3.left * s;
                Borda(P(0, RuaZ), P(31, RuaZ), Vector3.forward);
                Borda(P(31, RuaZ), P(31, casarao), dentro);
                Borda(P(31, casarao), P(39, casarao), Vector3.forward);
                Borda(P(39, casarao), P(39, FimZ), dentro);
                Borda(P(28, FimZ), P(39, FimZ), Vector3.back);
                Borda(P(28, FimZ), P(28, FimZ + TamanhoFim), dentro);
                Borda(P(0, FimZ + TamanhoFim), P(28, FimZ + TamanhoFim), Vector3.back);
            }
            var m = new Mesh { name = "Barranco do bairro de férias", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            // Os dois lados com a luz do gramado ao lado.
            m.SetNormals(Enumerable.Repeat(Vector3.up, v.Count).ToList());
            m.RecalculateBounds();
            var go = new GameObject("Barranco");
            go.transform.SetParent(raiz, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = Cor(new Color(0.24f, 0.25f, 0.13f), 0.05f);
        }

        /// <summary>Uma faixa lisa de asfalto no comprimento da rua.</summary>
        void Asfalto(Transform raiz, float topo)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Rua";
            go.transform.SetParent(raiz, false);
            go.transform.position = CidadePittsburg.ParaUnity(RuaX, topo - 0.1f, (RuaZ + FimZ) / 2);
            go.transform.localScale = new Vector3(MeiaPista * 2, 0.2f, FimZ - RuaZ);
            go.GetComponent<Renderer>().sharedMaterial = Cor(CidadePittsburg.CorAsfalto, 0.15f);
        }

        // ------------------------------------------------------------ as placas

        static readonly Color VerdePlaca = new Color(0.07f, 0.42f, 0.24f), AzulPlaca = new Color(0.06f, 0.27f, 0.5f), LaranjaPlaca = new Color(0.75f, 0.38f, 0.05f), CinzaPlaca = new Color(0.3f, 0.32f, 0.35f);

        GameObject Tabua(Transform pai, Vector3 p, Vector3 tamanho, Material m, bool colide = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            if (!colide) Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localScale = tamanho;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        TextMesh Texto(Transform pai, string s, Vector3 p, float altura)
        {
            var go = new GameObject("Texto");
            go.transform.SetParent(pai, false);
            // O TextMesh se lê olhando para o +z dele: a placa olha para o +z do lote (a rua).
            go.transform.SetLocalPositionAndRotation(p, Quaternion.Euler(0, 180, 0));
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 72;
            t.characterSize = altura / 7.2f * 1.4f;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.color = Color.white;
            t.text = s;
            go.GetComponent<MeshRenderer>().sharedMaterial = matTexto;
            return t;
        }

        void Placa(Imovel i)
        {
            // Do lado oposto ao da garagem, logo depois da calçada.
            var x = i.modelo == "casarao" ? 19f : i.modelo == "tijolinho" ? -12.4f : 12.4f;
            var p = new GameObject("Placa").transform;
            p.SetParent(i.raiz, false);
            p.localPosition = new Vector3(x, 0.3f, -8.4f);
            var branco = Cor(new Color(0.9f, 0.9f, 0.88f));
            Tabua(p, new Vector3(-0.85f, 0.75f, 0), new Vector3(0.07f, 1.7f, 0.07f), branco, true);
            Tabua(p, new Vector3(0.85f, 0.75f, 0), new Vector3(0.07f, 1.7f, 0.07f), branco, true);
            i.painel = Tabua(p, new Vector3(0, 1.1f, 0), new Vector3(1.66f, 0.84f, 0.04f), Cor(CinzaPlaca)).GetComponent<Renderer>();
            i.titulo = Texto(p, "", new Vector3(0, 1.32f, 0.03f), 0.105f);
            i.titulo.fontStyle = FontStyle.Bold;
            i.linha = Texto(p, "", new Vector3(0, 1.02f, 0.03f), 0.12f);
            i.placa = p;
            Escrever(i, null);
        }

        void PlacaDaEntrada(Transform raiz)
        {
            var p = new GameObject("Placa da entrada").transform;
            p.SetParent(raiz, false);
            // Vira para quem vem da rotatória (o -z do Unity).
            p.SetPositionAndRotation(CidadePittsburg.ParaUnity(RuaX - 9.6f, Chao + 0.35f, RuaZ + 4f), Quaternion.Euler(0, 180, 0));
            var pedra = Cor(new Color(0.62f, 0.58f, 0.52f), 0.1f);
            Tabua(p, new Vector3(0, 0.7f, 0), new Vector3(4.4f, 1.5f, 0.35f), pedra, true);
            Tabua(p, new Vector3(0, 0.75f, 0.18f), new Vector3(4.1f, 1.15f, 0.04f), Cor(VerdePlaca));
            Texto(p, "Bairro de Férias", new Vector3(0, 0.95f, 0.21f), 0.34f).fontStyle = FontStyle.Bold;
            Texto(p, "casas para alugar por dia e para comprar", new Vector3(0, 0.48f, 0.21f), 0.14f);
        }

        void AtualizarPlacas()
        {
            foreach (var i in imoveis) Escrever(i, celular.Ferias.Numero(i.numero));
        }

        void Escrever(Imovel i, Ferias.Casa c)
        {
            i.titulo.text = c?.nome ?? $"Nº {i.numero}";
            // Os nomes compridos diminuem para caber na tábua.
            i.titulo.transform.localScale = Vector3.one * Mathf.Min(1f, 19f / i.titulo.text.Length);
            if (c == null)
            {
                i.linha.text = "Veja o card no celular";
                i.painel.sharedMaterial = Cor(CinzaPlaca);
                return;
            }
            string D(decimal v) => v.ToString("N0", Formato.Br);
            var dia = c.diaria is decimal d ? $"Aluga: {D(d)} por dia" : "Fora do aluguel";
            var (linha, cor) = c.minha ? ($"Sua casa\n{(c.alugadaAte != null ? "Alugada" : dia)}", LaranjaPlaca)
                : c.alugadaPorMim ? ($"Com você até\n{c.alugadaAte?.ToLocalTime():dd/MM HH:mm}", LaranjaPlaca)
                : c.alugadaAte != null ? (c.aVenda ? $"Alugada\nVende: {D(c.preco)}" : "Alugada", c.aVenda ? AzulPlaca : CinzaPlaca)
                : c.aVenda ? ($"{dia}\nVende: {D(c.preco)}", VerdePlaca)
                : c.paraAlugar ? (dia, VerdePlaca) : (dia, CinzaPlaca);
            i.linha.text = linha;
            i.painel.sharedMaterial = Cor(cor);
        }

        // ------------------------------------------------------------ cada quadro

        void Update()
        {
            aviso = null;
            numeroPerto = 0;
            if (imoveis.Count == 0) return;
            if (Time.time >= proximaOlhada)
            {
                proximaOlhada = Time.time + 0.3f;
                Olhar();
            }
            var j = streetView && streetView.Ativo ? streetView.jogador : null;
            if (!j) return;
            var p = j.transform.position;
            Imovel perto = null;
            foreach (var i in imoveis)
            {
                if ((i.centro - p).sqrMagnitude > 45f * 45f) continue;
                Portas(i, p);
                if (Vector3.Distance(i.placa.position + Vector3.up, p + Vector3.up) < 3.2f) perto = i;
            }
            if (perto != null && aviso == null)
            {
                numeroPerto = perto.numero;
                aviso = celular && celular.Ferias.Numero(perto.numero)?.nome is string nome ? $"Ver {nome}" : $"Ver a casa nº {perto.numero}";
            }
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto;
            if (e && numeroPerto > 0) VerCard();
        }

        void VerCard()
        {
            if (celular) celular.AbrirCasaDeFerias(numeroPerto);
        }

        /// <summary>A cada 0,3 s: quem mobiliar, as luzes da noite e, de tempo em tempo, os cards.</summary>
        void Olhar()
        {
            var cam = Camera.main;
            if (!cam) return;
            var olho = cam.transform.position;
            if (!ciclo) ciclo = FindAnyObjectByType<CicloDia>();
            noite = ciclo && ciclo.Noite;
            var chegou = false;
            foreach (var i in imoveis)
            {
                var d = Vector3.Distance(olho, i.centro);
                chegou |= d < 120f;
                if (d < 42f && !i.dentro) Mobiliar(i);
                else if (d > 70f && i.dentro) Esvaziar(i);
                foreach (var l in i.luzes) l.enabled = noite && d < 160f;
                // De dia, só na casa em que a câmera está: as janelas sozinhas deixam a sala escura.
                var aqui = i.dentro && i.casa.bounds.Contains(olho);
                foreach (var l in i.luzesDentro) l.enabled = noite || aqui;
                Janelas(i, noite && !i.dentro);
            }
            // As placas: ao chegar, e a cada 30 s por ali.
            if (chegou && celular && Time.time >= proximaLeitura && !Celular.Aberto)
            {
                proximaLeitura = Time.time + 30f;
                StartCoroutine(celular.Ferias.Atualizar(Sessao.Atual));
            }
        }

        void Mobiliar(Imovel i)
        {
            if (!moveis.TryGetValue(i.modelo, out var pf))
            {
                if (carregando.Add(i.modelo)) StartCoroutine(Buscar(i.modelo));
                return;
            }
            if (!pf) return;
            i.dentro = Instantiate(pf, i.raiz, false);
            i.dentro.name = "Dentro";
            i.luzesDentro.Clear();
            foreach (Transform t in i.dentro.transform)
                if (t.name == "LuzDentro") i.luzesDentro.Add(Luz(t, LightType.Point, 6.5f, 3.2f, new Color(1f, 0.84f, 0.62f)));
        }

        IEnumerator Buscar(string modelo)
        {
            var pedido = Resources.LoadAsync<GameObject>("FeriasDentro_" + modelo);
            yield return pedido;
            moveis[modelo] = pedido.asset as GameObject;
        }

        static void Esvaziar(Imovel i)
        {
            Destroy(i.dentro);
            i.dentro = null;
            i.luzesDentro.Clear();
        }

        /// <summary>As janelas acesas à noite, nas casas que ainda não têm as luzes de dentro.</summary>
        void Janelas(Imovel i, bool acesas)
        {
            if (acesas == i.janelasAcesas) return;
            i.janelasAcesas = acesas;
            var ms = i.casa.sharedMaterials;
            for (var k = 0; k < ms.Length; k++)
            {
                if (acesas && ms[k].name == "Glass")
                {
                    if (!vidroAceso.TryGetValue(ms[k], out var aceso))
                    {
                        aceso = new Material(ms[k]) { name = "Glass aceso" };
                        aceso.EnableKeyword("_EMISSION");
                        aceso.SetColor("_EmissionColor", new Color(1f, 0.72f, 0.38f) * 0.9f);
                        aceso.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                        vidroAceso[ms[k]] = aceso;
                    }
                    ms[k] = aceso;
                }
                else if (!acesas && ms[k].name == "Glass aceso")
                    foreach (var par in vidroAceso) if (par.Value == ms[k]) { ms[k] = par.Key; break; }
            }
            i.casa.sharedMaterials = ms;
        }

        /// <summary>As portas perto do avatar abrem para o lado oposto ao dele e fecham quando ele se afasta.</summary>
        void Portas(Imovel i, Vector3 p)
        {
            var c = celular ? celular.Ferias.Numero(i.numero) : null;
            var entra = Ferias.PodeEntrar(c);
            foreach (var o in i.portas)
            {
                var d = o.meio - p;
                var altura = Mathf.Abs(d.y - 0.9f);
                d.y = 0;
                var perto = altura < 1.6f && d.sqrMagnitude < (o.aberta > 0 ? 2.2f * 2.2f : 1.7f * 1.7f);
                // Quem já está do lado de dentro (alugaram a casa durante a visita, por exemplo) sempre pode sair.
                var saindo = Vector3.Dot(p - o.meio, o.paraDentro) > 0.2f;
                if (perto && o.deFora && !entra && !saindo && aviso == null)
                {
                    aviso = c != null && c.alugadaAte != null ? "Casa alugada: só o hóspede entra" : "Casa fechada pelo dono";
                    numeroPerto = i.numero;
                }
                var abre = perto && !o.trancada && (!o.deFora || entra || saindo);
                if (abre && o.aberta <= 0) o.sentido = Sentido(o, p);
                var alvo = Mathf.MoveTowards(o.aberta, abre ? 1 : 0, Time.deltaTime * 2.8f);
                if (alvo == o.aberta) continue;
                o.aberta = alvo;
                o.t.rotation = Quaternion.AngleAxis(Mathf.SmoothStep(0, 1, alvo) * 92f * o.sentido, Vector3.up) * o.fechada;
                // A folha em movimento não empurra o avatar.
                foreach (var k in o.colisores) k.enabled = alvo <= 0;
            }
        }

        /// <summary>O giro que leva a folha para longe de quem chega.</summary>
        static float Sentido(Porta o, Vector3 p)
        {
            var braco = o.meio - o.t.position;
            braco.y = 0;
            // Girando +90° em torno do eixo, a ponta da folha vai para cima × braço.
            var ponta = Vector3.Cross(Vector3.up, braco);
            return Vector3.Dot(ponta, p - o.meio) > 0 ? -1 : 1;
        }

        // ------------------------------------------------------------ o aviso na tela

        GUIStyle sAviso, sTecla;
        float esc;

        void OnGUI()
        {
            if (aviso == null || !streetView || !streetView.Ativo || Celular.Aberto) return;
            var agora = Mathf.Max(1f, Screen.height / 820f);
            if (sAviso == null || !Mathf.Approximately(esc, agora))
            {
                esc = agora;
                sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
                sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
                sAviso.fontSize = Mathf.RoundToInt(14 * esc);
                sAviso.fontStyle = FontStyle.Bold;
                sAviso.alignment = TextAnchor.MiddleCenter;
                sAviso.border = new RectOffset(18, 18, 18, 18);
                sTecla = new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(8, new Color(0.1f, 0.12f, 0.16f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(12 * esc), border = new RectOffset(8, 8, 8, 8) };
            }
            GUI.depth = -5;
            var w = (aviso.Length * 8.2f + 70) * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - 74 * esc, w, 38 * esc);
            if (GUI.Button(r, "      " + aviso, sAviso) && numeroPerto > 0) VerCard();
            GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
        }
    }
}
