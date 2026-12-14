// O Centro Aquático: a arena de competição de natação e saltos ao lado do Centro de Convenções (CentroConvencoes.cs),
// montada em código. Um deck elevado com rampas nas duas pontas, a piscina olímpica (50 m × 25 m, 10 raias, com as
// faixas no fundo, as cordas das raias, os blocos de partida e as bandeirolas do nado de costas), a piscina de saltos
// (20 m × 20 m) com a torre de plataformas de 3, 5, 7,5 e 10 m e os trampolins de 1 e 3 m, as arquibancadas cobertas
// dos dois lados (com escadas nos corredores) e o placar na ponta sul. Na piscina, oito nadadores disputam os 100 m
// livre sem parar: a chamada nos blocos, a prova (duas piscinas, com a virada) e o resultado no placar.
//
// As caixas de cada material viram uma malha só (poucas chamadas de desenho); os colisores ficam à parte. Cercas
// invisíveis na borda das piscinas: o avatar anda pelo deck e pelas arquibancadas, mas não cai na água.
//
// À noite (CicloDia), quatro refletores sob as coberturas iluminam a piscina e a água ganha um brilho leve (as luzes
// da piscina); o placar é de LED (o texto não depende da luz).
//
// PREMISSAS: deck a 1,2 m do chão, água 12 cm abaixo dele; rampas de 12 m (~6°); 12 fileiras de 85 cm × 45 cm, com
// degraus de 22,5 cm nos corredores (o avatar sobe até 35 cm); cobertura a 14 m; os nadadores de 1,75 a 2,05 m/s
// (provas de ~50 s a ~57 s); chamada de 10 s, resultado por 15 s; a animação e os refletores só até 500 m da câmera;
// refletores spot de 120°, alcance de 80 m e intensidade 300, sem sombra.
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class CentroAquatico : MonoBehaviour
    {
        public Material materialBase, materialTexto;
        public CicloDia ciclo;

        public const float Deck = 1.2f;
        const float Agua = Deck - 0.12f;
        const float DeckX = 21f, DeckSul = -45f, DeckNorte = 50f;
        const int Fileiras = 12;
        const float Piso = 0.85f, Degrau = 0.45f, Cobertura = 14f;
        // x, z, largura, comprimento (a piscina olímpica no sentido do z).
        static readonly Rect Piscina = new Rect(-12.5f, -37f, 25f, 50f);
        static readonly Rect Saltos = new Rect(-10f, 21f, 20f, 20f);
        static readonly float[] Corredores = { -25f, -12f, 1f };

        readonly Dictionary<Material, List<CombineInstance>> partes = new Dictionary<Material, List<CombineInstance>>();
        readonly Dictionary<string, Material> cores = new Dictionary<string, Material>();
        Mesh cubo;
        Transform colisores;

        void Start()
        {
            cubo = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            colisores = new GameObject("Colisores").transform;
            colisores.SetParent(transform, false);
            Montar();
            Juntar();
            Placar();
            Nadadores();
            Refletores();
        }

        // ------------------------------------------------------------ a noite

        readonly List<Light> refletores = new List<Light>();
        Material aguaNoite;
        bool acesa;

        void Refletores()
        {
            if (!ciclo) ciclo = FindAnyObjectByType<CicloDia>();
            aguaNoite = cores.TryGetValue("Água da piscina", out var m) ? m : null;
            foreach (var lado in new[] { -1f, 1f })
                foreach (var z in new[] { -25f, 1f })
                {
                    var l = new GameObject("Refletor").AddComponent<Light>();
                    l.transform.SetParent(transform, false);
                    var p = new Vector3(lado * (DeckX - 1f), Cobertura - 0.6f, z);
                    l.transform.SetLocalPositionAndRotation(p, Quaternion.LookRotation(new Vector3(0, Agua, z) - p));
                    l.type = LightType.Spot;
                    l.spotAngle = 120f;
                    l.innerSpotAngle = 80f;
                    l.range = 80f;
                    l.intensity = 300f;
                    l.color = new Color(1f, 0.96f, 0.9f);
                    l.shadows = LightShadows.None;
                    l.enabled = false;
                    refletores.Add(l);
                }
        }

        void Noite(bool perto)
        {
            var quer = perto && ciclo && ciclo.Noite;
            if (quer == acesa) return;
            acesa = quer;
            foreach (var l in refletores) l.enabled = quer;
            if (!aguaNoite) return;
            if (quer)
            {
                aguaNoite.SetColor("_EmissionColor", new Color(0.03f, 0.16f, 0.24f));
                aguaNoite.EnableKeyword("_EMISSION");
            }
            else aguaNoite.DisableKeyword("_EMISSION");
        }

        // ------------------------------------------------------------ materiais e caixas

        Material Cor(string nome, Color c, float liso = 0.2f, float metal = 0f, float alfa = 1f)
        {
            if (cores.TryGetValue(nome, out var m)) return m;
            m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            c.a = alfa;
            m.SetColor("_BaseColor", c);
            m.color = c;
            m.SetFloat("_Smoothness", liso);
            m.SetFloat("_Metallic", metal);
            if (alfa < 1f)
            {
                // Transparente (URP): mistura alfa, sem escrever a profundidade.
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            cores[nome] = m;
            return m;
        }

        /// <summary>Uma caixa (no espaço da arena) na malha do material; com `colide`, também um colisor.</summary>
        void Caixa(Vector3 centro, Vector3 tam, Material m, bool colide = true, Quaternion? giro = null)
        {
            var r = giro ?? Quaternion.identity;
            if (m)
            {
                if (!partes.TryGetValue(m, out var l)) partes[m] = l = new List<CombineInstance>();
                l.Add(new CombineInstance { mesh = cubo, transform = Matrix4x4.TRS(centro, r, tam) });
            }
            if (!colide) return;
            var go = new GameObject("Colisor");
            go.transform.SetParent(colisores, false);
            go.transform.SetLocalPositionAndRotation(centro, r);
            go.AddComponent<BoxCollider>().size = tam;
        }

        /// <summary>A caixa pelos limites (x, y, z).</summary>
        void De(float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool colide = true) =>
            Caixa(new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), Mathf.Abs(z1 - z0)), m, colide);

        /// <summary>As caixas de cada material numa malha só, com sombra.</summary>
        void Juntar()
        {
            foreach (var kv in partes)
            {
                var malha = new Mesh { name = kv.Key.name, indexFormat = IndexFormat.UInt32 };
                malha.CombineMeshes(kv.Value.ToArray(), true, true);
                malha.RecalculateBounds();
                var go = new GameObject(kv.Key.name);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = malha;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = kv.Key.renderQueue >= (int)RenderQueue.Transparent ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            partes.Clear();
        }

        // ------------------------------------------------------------ a arena

        void Montar()
        {
            var deck = Cor("Deck", new Color(0.86f, 0.87f, 0.87f), 0.35f);
            var azulejo = Cor("Azulejo da piscina", new Color(0.4f, 0.7f, 0.83f), 0.6f);
            var faixa = Cor("Faixa da raia", new Color(0.05f, 0.14f, 0.4f), 0.5f);
            var agua = Cor("Água da piscina", new Color(0.12f, 0.5f, 0.72f), 0.95f, 0f, 0.5f);
            var concreto = Cor("Concreto da arena", new Color(0.78f, 0.78f, 0.76f), 0.15f);
            var metal = Cor("Metal da arena", new Color(0.62f, 0.64f, 0.67f), 0.5f, 0.7f);
            var branco = Cor("Branco", new Color(0.93f, 0.93f, 0.93f), 0.4f);
            var azul = Cor("Azul", new Color(0.08f, 0.28f, 0.68f), 0.4f);
            var vermelho = Cor("Vermelho", new Color(0.8f, 0.1f, 0.12f), 0.4f);

            // O deck: o bloco em volta das duas piscinas.
            De(-DeckX, DeckX, 0, Deck, DeckSul, Piscina.yMin, deck);
            De(-DeckX, DeckX, 0, Deck, Piscina.yMax, Saltos.yMin, deck);
            De(-DeckX, DeckX, 0, Deck, Saltos.yMax, DeckNorte, deck);
            De(-DeckX, Piscina.xMin, 0, Deck, Piscina.yMin, Piscina.yMax, deck);
            De(Piscina.xMax, DeckX, 0, Deck, Piscina.yMin, Piscina.yMax, deck);
            De(-DeckX, Saltos.xMin, 0, Deck, Saltos.yMin, Saltos.yMax, deck);
            De(Saltos.xMax, DeckX, 0, Deck, Saltos.yMin, Saltos.yMax, deck);
            foreach (var p in new[] { Piscina, Saltos })
            {
                // O tanque: o fundo e as paredes de azulejo, a água e a cerca invisível na borda.
                De(p.xMin, p.xMax, 0, 0.06f, p.yMin, p.yMax, azulejo, false);
                const float e = 0.04f;
                De(p.xMin, p.xMin + e, 0.06f, Deck - 0.02f, p.yMin, p.yMax, azulejo, false);
                De(p.xMax - e, p.xMax, 0.06f, Deck - 0.02f, p.yMin, p.yMax, azulejo, false);
                De(p.xMin, p.xMax, 0.06f, Deck - 0.02f, p.yMin, p.yMin + e, azulejo, false);
                De(p.xMin, p.xMax, 0.06f, Deck - 0.02f, p.yMax - e, p.yMax, azulejo, false);
                De(p.xMin + e, p.xMax - e, Agua - 0.01f, Agua, p.yMin + e, p.yMax - e, agua, false);
                De(p.xMin, p.xMin + 0.2f, Deck, Deck + 1f, p.yMin, p.yMax, null);
                De(p.xMax - 0.2f, p.xMax, Deck, Deck + 1f, p.yMin, p.yMax, null);
                De(p.xMin, p.xMax, Deck, Deck + 1f, p.yMin, p.yMin + 0.2f, null);
                De(p.xMin, p.xMax, Deck, Deck + 1f, p.yMax - 0.2f, p.yMax, null);
            }

            // As 10 raias: a faixa no fundo (com o T perto das paredes), as cordas e os blocos de partida.
            for (var i = 0; i < 10; i++)
            {
                var xc = Piscina.xMin + 1.25f + 2.5f * i;
                De(xc - 0.125f, xc + 0.125f, 0.06f, 0.075f, Piscina.yMin + 2, Piscina.yMax - 2, faixa, false);
                foreach (var zt in new[] { Piscina.yMin + 2, Piscina.yMax - 2 })
                    De(xc - 0.5f, xc + 0.5f, 0.06f, 0.075f, zt - 0.125f, zt + 0.125f, faixa, false);
                var zb = Piscina.yMin - 0.6f;
                De(xc - 0.22f, xc + 0.22f, Deck, Deck + 0.62f, zb - 0.22f, zb + 0.22f, metal);
                // A plataforma do bloco inclinada para a água.
                Caixa(new Vector3(xc, Deck + 0.68f, zb), new Vector3(0.52f, 0.08f, 0.72f), branco, true, Quaternion.Euler(8, 0, 0));
            }
            for (var k = 1; k < 10; k++)
            {
                var x = Piscina.xMin + 2.5f * k;
                for (var s = 0; s < 20; s++)
                {
                    var z0 = Piscina.yMin + 2.5f * s;
                    // Vermelho nos 5 m de cada ponta; no meio, azul e branco.
                    var cor = s < 2 || s > 17 ? vermelho : s % 2 == 0 ? azul : branco;
                    De(x - 0.07f, x + 0.07f, Agua - 0.04f, Agua + 0.08f, z0 + 0.03f, z0 + 2.47f, cor, false);
                }
            }
            // As bandeirolas do nado de costas, a 5 m de cada parede.
            foreach (var zf in new[] { Piscina.yMin + 5, Piscina.yMax - 5 })
            {
                foreach (var px in new[] { Piscina.xMin - 0.8f, Piscina.xMax + 0.8f })
                    De(px - 0.05f, px + 0.05f, Deck, Deck + 2f, zf - 0.05f, zf + 0.05f, metal, false);
                De(Piscina.xMin - 0.8f, Piscina.xMax + 0.8f, Deck + 1.79f, Deck + 1.81f, zf - 0.01f, zf + 0.01f, metal, false);
                var n = 0;
                for (var x = Piscina.xMin + 0.3f; x < Piscina.xMax; x += 0.6f, n++)
                    Caixa(new Vector3(x, Deck + 1.62f, zf), new Vector3(0.24f, 0.24f, 0.01f), n % 3 == 0 ? vermelho : n % 3 == 1 ? branco : azul, false, Quaternion.Euler(0, 0, 45));
            }

            Torre(concreto, metal, deck, branco);
            foreach (var lado in new[] { -1, 1 }) Arquibancada(lado, concreto, metal, azul, branco);
            Rampa(DeckSul, -1, deck);
            Rampa(DeckNorte, 1, deck);
        }

        /// <summary>A torre de saltos atrás da piscina de saltos: plataformas de 3, 5, 7,5 e 10 m e os trampolins de 1 e 3 m.</summary>
        void Torre(Material concreto, Material metal, Material deck, Material branco)
        {
            const float fundo = 43.6f;
            De(-5, 5, Deck, Deck + 10.4f, fundo, 47.5f, concreto);
            void Plataforma(float xa, float xb, float h, float frente)
            {
                De(xa, xb, Deck + h - 0.3f, Deck + h, frente, fundo, deck);
                // O guarda-corpo dos lados, deixando a ponta livre.
                De(xa, xa + 0.05f, Deck + h, Deck + h + 1f, frente + 1f, fundo, metal, false);
                De(xb - 0.05f, xb, Deck + h, Deck + h + 1f, frente + 1f, fundo, metal, false);
            }
            Plataforma(-1.5f, 1.5f, 10f, 37.5f);
            Plataforma(-4.5f, -1.5f, 7.5f, 38.5f);
            Plataforma(1.5f, 4.5f, 5f, 38.5f);
            Plataforma(-1.5f, 1.5f, 3f, 39.5f);
            foreach (var (x, h) in new[] { (-7.5f, 1f), (7.5f, 3f) })
            {
                De(x - 0.5f, x + 0.5f, Deck, Deck + h - 0.1f, 42.5f, 45f, concreto);
                De(x - 0.25f, x + 0.25f, Deck + h - 0.1f, Deck + h, 38.4f, 45f, branco);
            }
        }

        /// <summary>
        /// A arquibancada de um lado (lado −1 a oeste, +1 a leste): 12 fileiras em quatro setores, os degraus dos três
        /// corredores, a parede do fundo e a cobertura sobre pilares.
        /// </summary>
        void Arquibancada(int lado, Material concreto, Material metal, Material azul, Material branco)
        {
            const float z0 = -38f, z1 = 14f, meio = 0.65f;
            var fundo = DeckX + Fileiras * Piso;
            void X(float a, float b, float y0, float y1, float za, float zb, Material m, bool colide = true) =>
                De(lado * a, lado * b, y0, y1, za, zb, m, colide);
            var setores = new List<(float, float)>();
            var ini = z0;
            foreach (var c in Corredores)
            {
                setores.Add((ini, c - meio));
                ini = c + meio;
            }
            setores.Add((ini, z1));
            for (var k = 0; k < Fileiras; k++)
            {
                var xa = DeckX + k * Piso;
                var topo = Deck + Degrau * (k + 1);
                for (var s = 0; s < setores.Count; s++)
                {
                    var (za, zb) = setores[s];
                    X(xa, fundo, 0, topo, za, zb, concreto);
                    // O assento na frente da fileira (azul nos setores das pontas, branco no meio).
                    X(xa + 0.05f, xa + 0.45f, topo, topo + 0.06f, za + 0.05f, zb - 0.05f, s == 0 || s == setores.Count - 1 ? azul : branco, false);
                }
            }
            foreach (var c in Corredores)
                for (var j = 0; j < Fileiras * 2; j++)
                    X(DeckX + j * Piso / 2, fundo, 0, Deck + Degrau / 2 * (j + 1), c - meio, c + meio, concreto);
            var alto = Deck + Degrau * Fileiras + 1.1f;
            X(fundo, fundo + 0.4f, 0, alto, z0, z1, concreto);
            for (var z = z0; z <= z1 + 0.01f; z += (z1 - z0) / 4)
                X(fundo + 0.4f, fundo + 0.9f, 0, Cobertura, z - 0.25f, z + 0.25f, metal);
            X(DeckX - 2f, fundo + 0.9f, Cobertura, Cobertura + 0.4f, z0 - 1f, z1 + 1f, Cor("Cobertura", new Color(0.94f, 0.94f, 0.95f), 0.45f, 0.3f), false);
        }

        /// <summary>A rampa de 12 m do chão ao deck, numa das pontas (dir −1 ao sul, +1 ao norte).</summary>
        void Rampa(float borda, int dir, Material m)
        {
            const float comp = 12f, larg = 8f, esp = 0.3f;
            var a = Mathf.Atan2(Deck, comp);
            var topo = new Vector3(0, Deck / 2, borda + dir * comp / 2);
            var n = new Vector3(0, Mathf.Cos(a), dir * Mathf.Sin(a));
            Caixa(topo - n * esp / 2, new Vector3(larg, esp, Mathf.Sqrt(comp * comp + Deck * Deck)), m, true, Quaternion.Euler(dir * a * Mathf.Rad2Deg, 0, 0));
        }

        // ------------------------------------------------------------ o placar

        TextMesh titulo, quadro;

        void Placar()
        {
            const float z = -48f;
            var metal = Cor("Metal da arena", Color.gray);
            var painel = Cor("Placar", new Color(0.04f, 0.05f, 0.06f), 0.6f);
            foreach (var px in new[] { -7.2f, 7.2f }) De(px - 0.3f, px + 0.3f, 0, 11.2f, z - 0.3f, z + 0.3f, metal);
            De(-8, 8, 5, 11, z - 0.4f, z + 0.2f, painel);
            Juntar();
            if (!materialTexto) return;
            titulo = Texto("CENTRO AQUÁTICO", new Vector3(0, 10.25f, z + 0.25f), 0.17f, new Color(1f, 0.82f, 0.2f));
            quadro = Texto("", new Vector3(0, 7.55f, z + 0.25f), 0.085f, new Color(0.85f, 0.95f, 1f));
        }

        TextMesh Texto(string s, Vector3 p, float tamanho, Color cor)
        {
            var fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("Texto do placar");
            go.transform.SetParent(transform, false);
            // O TextMesh se lê olhando para o +z dele: a plateia olha para o sul (−z).
            go.transform.SetLocalPositionAndRotation(p, Quaternion.Euler(0, 180, 0));
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 64;
            t.characterSize = tamanho;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Left;
            t.color = cor;
            t.text = s;
            go.GetComponent<MeshRenderer>().sharedMaterial = new Material(materialTexto) { mainTexture = fonte.material.mainTexture };
            return t;
        }

        // ------------------------------------------------------------ a competição

        class Nadador
        {
            public Transform raiz, bracoE, bracoD;
            public int raia;
            public string nome;
            public float vel, dist, chegada;
            public bool terminou;
        }

        static readonly string[] Nomes =
        {
            "Ana Costa", "Bruno Lima", "Carla Dias", "Diego Rocha", "Elisa Prado", "Felipe Nunes", "Gabi Souza", "Hugo Melo",
            "Iara Campos", "João Pires", "Karen Lopes", "Lucas Reis", "Marina Alves", "Nicolas Vaz", "Olívia Brito", "Pedro Sá",
        };

        static readonly Color[] Toucas =
        {
            new Color(0.9f, 0.15f, 0.15f), new Color(0.1f, 0.35f, 0.85f), new Color(0.98f, 0.8f, 0.1f), new Color(0.1f, 0.65f, 0.3f),
            new Color(0.95f, 0.95f, 0.95f), new Color(0.95f, 0.45f, 0.1f), new Color(0.55f, 0.2f, 0.75f), new Color(0.1f, 0.1f, 0.12f),
        };

        readonly List<Nadador> nadadores = new List<Nadador>();
        GameObject grupoNadadores;
        int fase; // 0 chamada, 1 prova, 2 resultado
        float relogio, proximoTexto;
        int prova;
        System.Random sorteio = new System.Random(2027);

        void Nadadores()
        {
            grupoNadadores = new GameObject("Nadadores");
            grupoNadadores.transform.SetParent(transform, false);
            var peles = new[] { new Color(0.96f, 0.8f, 0.68f), new Color(0.78f, 0.57f, 0.42f), new Color(0.45f, 0.3f, 0.2f) };
            for (var i = 0; i < 8; i++)
            {
                var n = new Nadador { raia = i + 2 };
                var raiz = new GameObject($"Nadador da raia {n.raia}").transform;
                raiz.SetParent(grupoNadadores.transform, false);
                var pele = Cor($"Pele {i % 3}", peles[i % 3], 0.3f);
                Parte(PrimitiveType.Capsule, raiz, Vector3.zero, new Vector3(0.42f, 0.85f, 0.28f), pele);
                Parte(PrimitiveType.Sphere, raiz, new Vector3(0, 0.95f, 0), Vector3.one * 0.24f, pele);
                Parte(PrimitiveType.Sphere, raiz, new Vector3(0, 1.0f, 0), Vector3.one * 0.26f, Cor($"Touca {i}", Toucas[i], 0.6f));
                Parte(PrimitiveType.Cube, raiz, new Vector3(0, -0.3f, 0), new Vector3(0.44f, 0.3f, 0.3f), Cor($"Maiô {i}", Toucas[i] * 0.7f, 0.5f));
                n.bracoE = Braco(raiz, -0.27f, pele);
                n.bracoD = Braco(raiz, 0.27f, pele);
                n.raiz = raiz;
                nadadores.Add(n);
            }
            NovaProva();
        }

        GameObject Parte(PrimitiveType tipo, Transform pai, Vector3 p, Vector3 esc, Material m)
        {
            var go = GameObject.CreatePrimitive(tipo);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localScale = esc;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        Transform Braco(Transform raiz, float x, Material pele)
        {
            var ombro = new GameObject("Ombro").transform;
            ombro.SetParent(raiz, false);
            ombro.localPosition = new Vector3(x, 0.62f, 0);
            Parte(PrimitiveType.Cube, ombro, new Vector3(0, 0.35f, 0), new Vector3(0.11f, 0.7f, 0.11f), pele);
            return ombro;
        }

        static float XRaia(int raia) => Piscina.xMin + 1.25f + 2.5f * (raia - 1);

        void NovaProva()
        {
            prova++;
            fase = 0;
            relogio = 0;
            var nomes = new List<string>(Nomes);
            foreach (var n in nadadores)
            {
                var k = sorteio.Next(nomes.Count);
                n.nome = nomes[k];
                nomes.RemoveAt(k);
                n.vel = 1.75f + (float)sorteio.NextDouble() * 0.3f;
                n.dist = 0;
                n.chegada = 0;
                n.terminou = false;
            }
            proximoTexto = 0;
        }

        void Update()
        {
            if (nadadores.Count == 0) return;
            var dt = Time.deltaTime;
            relogio += dt;
            var cam = Camera.main;
            var perto = cam && (cam.transform.position - transform.position).sqrMagnitude < 500f * 500f;
            if (grupoNadadores.activeSelf != perto) grupoNadadores.SetActive(perto);
            Noite(perto);
            switch (fase)
            {
                case 0:
                    if (relogio >= 10f) { fase = 1; relogio = 0; }
                    break;
                case 1:
                    var todos = true;
                    for (var i = 0; i < nadadores.Count; i++)
                    {
                        var n = nadadores[i];
                        if (n.terminou) continue;
                        todos = false;
                        // O salto leva 0,8 s e põe o nadador a 5 m da parede; depois, o ritmo com uma oscilação.
                        if (relogio < 0.8f) continue;
                        n.dist = Mathf.Max(n.dist, 5f) + n.vel * (1f + 0.03f * Mathf.Sin(relogio * 0.7f + i * 1.7f)) * dt;
                        if (n.dist >= 100f)
                        {
                            n.dist = 100f;
                            n.terminou = true;
                            n.chegada = relogio;
                        }
                    }
                    if (todos || relogio > 120f) { fase = 2; relogio = 0; }
                    break;
                default:
                    if (relogio >= 15f) NovaProva();
                    break;
            }
            if (perto) Posicionar();
            if (Time.time >= proximoTexto)
            {
                proximoTexto = Time.time + 0.25f;
                Escrever();
            }
        }

        void Posicionar()
        {
            var zBloco = Piscina.yMin - 0.6f;
            var t = Time.time;
            foreach (var n in nadadores)
            {
                var x = XRaia(n.raia);
                if (fase == 0 || (fase == 1 && relogio < 0.8f && !n.terminou && n.dist == 0))
                {
                    if (fase == 1)
                    {
                        // O salto: um arco do bloco até a água, a 5 m da parede.
                        var u = relogio / 0.8f;
                        var y = Mathf.Lerp(Deck + 1.65f, Agua - 0.1f, u) + Mathf.Sin(u * Mathf.PI) * 0.8f;
                        n.raiz.SetLocalPositionAndRotation(new Vector3(x, y, Mathf.Lerp(zBloco, Piscina.yMin + 5f, u)), Quaternion.Euler(Mathf.Lerp(30f, 90f, u), 0, 0));
                        Bracos(n, 0f, 0f);
                    }
                    else
                    {
                        // Em pé no bloco, de frente para a piscina, os braços para baixo.
                        n.raiz.SetLocalPositionAndRotation(new Vector3(x, Deck + 0.72f + 0.85f, zBloco), Quaternion.identity);
                        Bracos(n, 180f, 180f);
                    }
                    continue;
                }
                // Na água: a primeira piscina para o norte, a volta para o sul.
                var ida = n.dist < 50f;
                var z = ida ? Piscina.yMin + n.dist : Piscina.yMax - (n.dist - 50f);
                var dir = ida ? Vector3.forward : Vector3.back;
                if (n.terminou)
                {
                    // Chegou: de cabeça para fora, encostado na parede.
                    n.raiz.SetLocalPositionAndRotation(new Vector3(x, Agua - 0.75f + Mathf.Sin(t * 2f + n.raia) * 0.04f, Piscina.yMin + 0.6f), Quaternion.Euler(0, 180, 0));
                    Bracos(n, 150f, 210f);
                    continue;
                }
                n.raiz.SetLocalPositionAndRotation(new Vector3(x, Agua - 0.1f + Mathf.Sin(t * 6f + n.raia) * 0.03f, Mathf.Clamp(z, Piscina.yMin + 0.4f, Piscina.yMax - 0.4f)), Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(90, 0, 0));
                // Crawl: ~0,8 braçada por segundo, um braço de cada vez.
                var a = (t * 0.8f * 360f + n.raia * 40f) % 360f;
                Bracos(n, a, a + 180f);
            }
        }

        static void Bracos(Nadador n, float e, float d)
        {
            n.bracoE.localRotation = Quaternion.Euler(e, 0, 0);
            n.bracoD.localRotation = Quaternion.Euler(d, 0, 0);
        }

        void Escrever()
        {
            if (!titulo || !quadro) return;
            var sb = new System.Text.StringBuilder();
            switch (fase)
            {
                case 0:
                    titulo.text = $"100 M LIVRE · PROVA {prova}";
                    sb.Append($"Atletas nos blocos · largada em {Mathf.CeilToInt(10f - relogio)} s").Append('\n');
                    foreach (var n in nadadores) sb.Append($"Raia {n.raia}   {n.nome}").Append('\n');
                    break;
                case 1:
                    titulo.text = $"100 M LIVRE · {Tempo(relogio)}";
                    var ordem = new List<Nadador>(nadadores);
                    ordem.Sort((a, b) => a.terminou != b.terminou ? (a.terminou ? -1 : 1) : a.terminou ? a.chegada.CompareTo(b.chegada) : b.dist.CompareTo(a.dist));
                    for (var k = 0; k < ordem.Count; k++)
                    {
                        var n = ordem[k];
                        sb.Append($"{k + 1}º  Raia {n.raia}   {n.nome}   {(n.terminou ? Tempo(n.chegada) : $"{n.dist:0} m")}").Append('\n');
                    }
                    break;
                default:
                    titulo.text = "100 M LIVRE · RESULTADO";
                    var fim = new List<Nadador>(nadadores);
                    fim.Sort((a, b) => a.chegada.CompareTo(b.chegada));
                    for (var k = 0; k < fim.Count; k++) sb.Append($"{k + 1}º  Raia {fim[k].raia}   {fim[k].nome}   {Tempo(fim[k].chegada)}").Append('\n');
                    break;
            }
            quadro.text = sb.ToString().TrimEnd();
        }

        static string Tempo(float s) => s >= 60f ? $"{(int)(s / 60)}:{s % 60:00.00}".Replace('.', ',') : $"{s:0.00}".Replace('.', ',');
    }
}
