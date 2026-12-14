// Monta a casa de um projeto `scc.projeto/v1` (ADR-0018): paredes, aberturas, molduras, extras e telhado, gerados por
// código a partir das peças do SCC Kit. Junta tudo numa malha por material (poucas chamadas de desenho por casa), com
// um colisor de caixa no corpo. Parte dos vidros acende à noite (JanelasNoite, pelo CicloDia).
//
// Sistema local da casa: o centro da planta na origem, o chão em y = 0. Para a casa ficar certa no mapa (ParaUnity
// espelha o x da web), o eixo u da largura vira o −x local e o v da profundidade o +z local; a raiz gira
// `rotacao` graus em y (Posicionar). A frente fica em z = −profundidade/2, virada para −z.
//
// PREMISSAS: as medidas das aberturas de cada peça; o recuo do vidro (12 cm); o beiral (40 cm); a altura dos telhados
// (as mesmas do kit: duas águas 2,5 m, quatro águas 2 m, platibanda 1 m); ~45% das janelas acesas à noite.
using System.Collections.Generic;
using SmartChainCity.Cidade;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Obra
{
    public static class MontadorProjeto
    {
        const float Recesso = 0.12f, Beiral = 0.4f, Moldura = 0.07f, FracaoAcesa = 0.45f;

        public sealed class Resultado
        {
            public GameObject go;
            /// <summary>A porta de entrada, no sistema local (no chão, na fachada da frente).</summary>
            public Vector3 portaLocal;
            public float largura, profundidade, altura;
            public int triangulos;
        }

        /// <summary>Uma face da casa: a origem do vão 0 no chão, o eixo em que os vãos crescem e a normal para fora.</summary>
        public struct Face
        {
            public Vector3 origem, eixo, normal;
        }

        /// <summary>A abertura de uma peça: largura, peitoril e altura (0 de largura: sem abertura); `vidro` ou painel.</summary>
        struct Abertura
        {
            public float largura, peitoril, altura;
            public bool vidro, divisoria;
        }

        // ------------------------------------------------------------ medidas

        public static float Meia(int vaos) => vaos * KitObra.Vao / 2f;
        public static float AlturaTerreo(ProjetoCasa p) => p.terreo == "comercial" ? KitObra.TerreoComercial : KitObra.Terreo;
        public static float BaseDoAndar(ProjetoCasa p, int andar) => andar == 0 ? 0 : AlturaTerreo(p) + (andar - 1) * KitObra.Andar;
        public static float AlturaDoAndar(ProjetoCasa p, int andar) => andar == 0 ? AlturaTerreo(p) : KitObra.Andar;
        public static float AlturaCorpo(ProjetoCasa p) => BaseDoAndar(p, p.andares - 1) + AlturaDoAndar(p, p.andares - 1);

        public static float AlturaTelhado(string tipo) => tipo == "duas_aguas" ? 2.5f : tipo == "quatro_aguas" ? 2f : tipo == "laje_platibanda" ? 1f : 0f;

        public static Face FaceDo(ProjetoCasa p, string lado)
        {
            float w = Meia(p.vaosLargura), d = Meia(p.vaosProfundidade);
            switch (lado)
            {
                case "frente": return new Face { origem = new Vector3(w, 0, -d), eixo = Vector3.left, normal = Vector3.back };
                case "fundos": return new Face { origem = new Vector3(w, 0, d), eixo = Vector3.left, normal = Vector3.forward };
                case "esquerda": return new Face { origem = new Vector3(w, 0, -d), eixo = Vector3.forward, normal = Vector3.right };
                default: return new Face { origem = new Vector3(-w, 0, -d), eixo = Vector3.forward, normal = Vector3.left };
            }
        }

        static Abertura AberturaDe(string peca, float alturaAndar)
        {
            switch (peca)
            {
                case "janela_simples": return new Abertura { largura = 1.2f, peitoril = 0.9f, altura = 1.4f, vidro = true };
                case "janela_dupla": return new Abertura { largura = 2.2f, peitoril = 0.9f, altura = 1.4f, vidro = true, divisoria = true };
                case "janela_alta": return new Abertura { largura = 1.2f, peitoril = 0.4f, altura = 2.2f, vidro = true };
                case "sacada": return new Abertura { largura = 1.6f, peitoril = 0f, altura = 2.3f, vidro = true, divisoria = true };
                case "porta_madeira": return new Abertura { largura = 1.1f, peitoril = 0f, altura = 2.2f };
                case "porta_vidro": return new Abertura { largura = 1.4f, peitoril = 0f, altura = 2.4f, vidro = true };
                case "garagem": return new Abertura { largura = 2.6f, peitoril = 0f, altura = 2.5f };
                case "vitrine": return new Abertura { largura = 2.6f, peitoril = 0.4f, altura = Mathf.Max(1.5f, alturaAndar - 1.0f), vidro = true, divisoria = true };
                case "entrada_comercial": return new Abertura { largura = 2.2f, peitoril = 0f, altura = Mathf.Min(3f, alturaAndar - 0.5f), vidro = true, divisoria = true };
                default: return default;
            }
        }

        public static bool EhPorta(string peca) => peca == "porta_madeira" || peca == "porta_vidro" || peca == "entrada_comercial";

        // ------------------------------------------------------------ montagem

        /// <summary>Uma malha por material, montada aos poucos.</summary>
        sealed class Malhas
        {
            readonly Dictionary<string, MalhaObra> por = new Dictionary<string, MalhaObra>();
            public MalhaObra Em(string material)
            {
                if (!por.TryGetValue(material, out var m)) por[material] = m = new MalhaObra();
                return m;
            }
            public IEnumerable<KeyValuePair<string, MalhaObra>> Todas => por;
        }

        /// <summary>Monta a casa do projeto como filha de `pai` (posicione com Posicionar).</summary>
        public static Resultado Montar(ProjetoCasa p, Transform pai, string nome, bool colisor = true)
        {
            var m = new Malhas();
            float w = Meia(p.vaosLargura), d = Meia(p.vaosProfundidade), h = AlturaCorpo(p);
            var res = new Resultado { largura = w * 2, profundidade = d * 2, altura = h + AlturaTelhado(p.cobertura), portaLocal = new Vector3(0, 0, -d) };
            var portaAchada = false;

            // Embasamento e cintas entre os andares.
            m.Em("concreto").Caixa(new Vector3(0, 0.15f, 0), new Vector3(w + 0.04f, 0.15f, d + 0.04f));
            for (var a = 1; a < p.andares; a++)
            {
                var y = BaseDoAndar(p, a);
                m.Em(p.moldura).Caixa(new Vector3(0, y, 0), new Vector3(w + 0.06f, 0.09f, d + 0.06f));
            }

            foreach (var lado in ProjetoCasa.Lados)
            {
                var f = FaceDo(p, lado);
                var vaos = p.VaosDo(lado);
                for (var a = 0; a < p.andares; a++)
                    for (var v = 0; v < vaos; v++)
                    {
                        var c = p.Em(lado, a, v);
                        Celula(m, p, f, lado, a, v, c);
                        if (!portaAchada && lado == "frente" && a == 0 && c != null && EhPorta(c.peca))
                        {
                            portaAchada = true;
                            res.portaLocal = f.origem + f.eixo * ((v + 0.5f) * KitObra.Vao);
                        }
                    }
            }

            Telhado(m, p, w, d, h);

            var go = new GameObject(nome);
            go.transform.SetParent(pai, false);
            foreach (var kv in m.Todas)
            {
                var filho = new GameObject(kv.Key);
                filho.transform.SetParent(go.transform, false);
                var mesh = kv.Value.Fazer($"{nome} {kv.Key}");
                res.triangulos += mesh.triangles.Length / 3;
                filho.AddComponent<MeshFilter>().sharedMesh = mesh;
                filho.AddComponent<MeshRenderer>().sharedMaterial = KitObra.MaterialUnity(kv.Key);
            }
            if (colisor)
            {
                var b = go.AddComponent<BoxCollider>();
                b.center = new Vector3(0, h / 2, 0);
                b.size = new Vector3(w * 2, h, d * 2);
            }
            res.go = go;
            return res;
        }

        /// <summary>Põe a casa no mapa: o centro da planta (coordenadas da web), a altura do chão e a rotação.</summary>
        public static void Posicionar(Transform t, ProjetoCasa p, float y)
        {
            t.SetPositionAndRotation(CidadePittsburg.ParaUnity((float)p.x, y, (float)p.z), Quaternion.Euler(0, (float)p.rotacao, 0));
        }

        static void Celula(Malhas m, ProjetoCasa p, Face f, string lado, int andar, int vao, ProjetoCasa.Celula c)
        {
            var y0 = BaseDoAndar(p, andar);
            var alt = AlturaDoAndar(p, andar);
            var s0 = vao * KitObra.Vao;
            var peca = c?.peca ?? "parede_lisa";
            var parede = peca == "parede_lisa" || peca == "parede_pilastra" ? c?.material ?? p.parede : p.parede;
            var esquadria = c?.material ?? p.moldura;
            var ab = AberturaDe(peca, alt);

            Vector3 P(float s, float y, float prof = 0) => f.origem + f.eixo * s + Vector3.up * y + f.normal * prof;

            if (ab.largura <= 0)
            {
                Quad(m.Em(parede), P(s0, y0), P(s0 + KitObra.Vao, y0), P(s0 + KitObra.Vao, y0 + alt), P(s0, y0 + alt), f.normal);
                if (peca == "parede_pilastra")
                    foreach (var s in new[] { s0 + 0.15f, s0 + KitObra.Vao - 0.15f })
                        CaixaNa(m.Em(parede), f, P(s, y0 + alt / 2, 0.08f), new Vector3(0.15f, alt / 2, 0.08f));
            }
            else
            {
                float sA = s0 + (KitObra.Vao - ab.largura) / 2, sB = sA + ab.largura, yA = y0 + ab.peitoril, yB = Mathf.Min(y0 + alt - 0.15f, yA + ab.altura);
                var mp = m.Em(parede);
                Quad(mp, P(s0, y0), P(sA, y0), P(sA, y0 + alt), P(s0, y0 + alt), f.normal);
                Quad(mp, P(sB, y0), P(s0 + KitObra.Vao, y0), P(s0 + KitObra.Vao, y0 + alt), P(sB, y0 + alt), f.normal);
                if (yA > y0) Quad(mp, P(sA, y0), P(sB, y0), P(sB, yA), P(sA, yA), f.normal);
                Quad(mp, P(sA, yB), P(sB, yB), P(sB, y0 + alt), P(sA, y0 + alt), f.normal);
                // O vão da abertura (as faces de dentro da parede).
                Quad(mp, P(sA, yA), P(sA, yA, -Recesso), P(sA, yB, -Recesso), P(sA, yB), f.eixo);
                Quad(mp, P(sB, yA), P(sB, yA, -Recesso), P(sB, yB, -Recesso), P(sB, yB), -f.eixo);
                Quad(mp, P(sA, yB), P(sB, yB), P(sB, yB, -Recesso), P(sA, yB, -Recesso), Vector3.down);
                if (yA > y0) Quad(mp, P(sA, yA), P(sB, yA), P(sB, yA, -Recesso), P(sA, yA, -Recesso), Vector3.up);

                // O vidro (parte acesa à noite) ou o painel da porta.
                var acesa = ab.vidro && Sorteio(lado, andar, vao) < FracaoAcesa;
                var fundo = ab.vidro ? (acesa ? "vidro_aceso" : "vidro") : esquadria;
                Quad(m.Em(fundo), P(sA, yA, -Recesso), P(sB, yA, -Recesso), P(sB, yB, -Recesso), P(sA, yB, -Recesso), f.normal);

                // A moldura em volta e a divisória do meio.
                var me = m.Em(esquadria);
                float mh = Moldura / 2;
                CaixaNa(me, f, P(sA - mh, (yA + yB) / 2, 0.02f), new Vector3(mh, (yB - yA) / 2 + Moldura, 0.04f));
                CaixaNa(me, f, P(sB + mh, (yA + yB) / 2, 0.02f), new Vector3(mh, (yB - yA) / 2 + Moldura, 0.04f));
                CaixaNa(me, f, P((sA + sB) / 2, yB + mh, 0.02f), new Vector3((sB - sA) / 2, mh, 0.04f));
                if (yA > y0) CaixaNa(me, f, P((sA + sB) / 2, yA - mh, 0.06f), new Vector3((sB - sA) / 2 + 0.05f, mh, 0.08f));
                if (ab.divisoria) CaixaNa(me, f, P((sA + sB) / 2, (yA + yB) / 2, -Recesso + 0.03f), new Vector3(0.03f, (yB - yA) / 2, 0.03f));

                // A sacada: a laje para fora e o guarda-corpo.
                if (peca == "sacada")
                {
                    CaixaNa(mp, f, P((sA + sB) / 2, y0 + 0.08f, 0.5f), new Vector3((sB - sA) / 2 + 0.3f, 0.08f, 0.5f));
                    CaixaNa(me, f, P((sA + sB) / 2, y0 + 1.0f, 0.97f), new Vector3((sB - sA) / 2 + 0.3f, 0.03f, 0.03f));
                    for (var k = 0; k <= 6; k++)
                        CaixaNa(me, f, P(sA - 0.3f + k * (sB - sA + 0.6f) / 6, y0 + 0.58f, 0.97f), new Vector3(0.02f, 0.42f, 0.02f));
                }
                Extra(m, p, f, c, sA, sB, yA, yB, y0, alt);
                return;
            }
            Extra(m, p, f, c, s0 + 0.4f, s0 + KitObra.Vao - 0.4f, y0 + 0.9f, y0 + Mathf.Min(alt - 0.4f, 2.4f), y0, alt);
        }

        static void Extra(Malhas m, ProjetoCasa p, Face f, ProjetoCasa.Celula c, float sA, float sB, float yA, float yB, float y0, float alt)
        {
            if (c?.extra == null) return;
            Vector3 P(float s, float y, float prof = 0) => f.origem + f.eixo * s + Vector3.up * y + f.normal * prof;
            switch (c.extra)
            {
                case "toldo_lona":
                {
                    var ml = m.Em(c.materialExtra ?? "lona_verde");
                    float a = sA - 0.2f, b = sB + 0.2f, alto = Mathf.Min(y0 + alt - 0.05f, yB + 0.35f), baixo = alto - 0.6f;
                    Vector3 a0 = P(a, alto), b0 = P(b, alto), b1 = P(b, baixo, 1.1f), a1 = P(a, baixo, 1.1f);
                    var n = Vector3.Cross(b0 - a0, a1 - a0);
                    if (Vector3.Dot(n, Vector3.up) < 0) n = -n;
                    Quad(ml, a0, b0, b1, a1, n);
                    Quad(ml, a0, b0, b1, a1, -n);
                    foreach (var (o, i, e) in new[] { (a0, a1, -f.eixo), (b0, b1, f.eixo) })
                    {
                        var parede = o + Vector3.down * 0.6f;
                        Tri(ml, o, i, parede, e);
                        Tri(ml, o, i, parede, -e);
                    }
                    Quad(ml, a1, b1, P(b, baixo - 0.2f, 1.1f), P(a, baixo - 0.2f, 1.1f), f.normal);
                    break;
                }
                case "floreira":
                {
                    var largura = Mathf.Max(0.8f, sB - sA);
                    var y = yA > y0 + 0.3f ? yA - 0.35f : y0;
                    CaixaNa(m.Em("concreto"), f, P((sA + sB) / 2, y + 0.15f, 0.22f), new Vector3(largura / 2, 0.15f, 0.2f));
                    CaixaNa(m.Em("floreira"), f, P((sA + sB) / 2, y + 0.38f, 0.22f), new Vector3(largura / 2 - 0.04f, 0.1f, 0.17f));
                    break;
                }
                case "marquise":
                {
                    var y = y0 + Mathf.Min(alt - 0.3f, 3.2f);
                    var s0 = Mathf.Floor(sA / KitObra.Vao) * KitObra.Vao;
                    CaixaNa(m.Em(c.materialExtra ?? p.parede), f, P(s0 + KitObra.Vao / 2, y, 0.8f), new Vector3(KitObra.Vao / 2, 0.08f, 0.8f));
                    break;
                }
            }
        }

        static void Telhado(Malhas m, ProjetoCasa p, float w, float d, float h)
        {
            var hr = AlturaTelhado(p.cobertura);
            if (p.cobertura == "laje_platibanda")
            {
                var mp = m.Em(p.parede);
                Quad(m.Em("concreto"), new Vector3(w, h, -d), new Vector3(-w, h, -d), new Vector3(-w, h, d), new Vector3(w, h, d), Vector3.up);
                mp.Caixa(new Vector3(0, h + hr / 2, -d + 0.1f), new Vector3(w, hr / 2, 0.1f));
                mp.Caixa(new Vector3(0, h + hr / 2, d - 0.1f), new Vector3(w, hr / 2, 0.1f));
                mp.Caixa(new Vector3(w - 0.1f, h + hr / 2, 0), new Vector3(0.1f, hr / 2, d - 0.2f));
                mp.Caixa(new Vector3(-w + 0.1f, h + hr / 2, 0), new Vector3(0.1f, hr / 2, d - 0.2f));
                return;
            }
            var mt = m.Em(p.telha);
            var mpar = m.Em(p.parede);
            float W = w + Beiral, D = d + Beiral, y1 = h + hr;
            Vector3 A = new Vector3(W, h, -D), B = new Vector3(-W, h, -D), C = new Vector3(-W, h, D), E = new Vector3(W, h, D);
            if (p.cobertura == "duas_aguas")
            {
                // A cumeeira corre na largura (x); as empenas nas laterais.
                Vector3 r0 = new Vector3(W, y1, 0), r1 = new Vector3(-W, y1, 0);
                Lados2(mt, A, B, r1, r0);
                Lados2(mt, C, E, r0, r1);
                Tri(mpar, new Vector3(w, h, -d), new Vector3(w, h, d), new Vector3(w, h + hr, 0), Vector3.right);
                Tri(mpar, new Vector3(-w, h, d), new Vector3(-w, h, -d), new Vector3(-w, h + hr, 0), Vector3.left);
                return;
            }
            // Quatro águas: a cumeeira no lado maior (ou um ponto, na planta quadrada).
            if (W >= D)
            {
                Vector3 r0 = new Vector3(W - D, y1, 0), r1 = new Vector3(-(W - D), y1, 0);
                Lados2(mt, A, B, r1, r0);
                Lados2(mt, C, E, r0, r1);
                Tri2(mt, E, A, r0);
                Tri2(mt, B, C, r1);
            }
            else
            {
                Vector3 r0 = new Vector3(0, y1, -(D - W)), r1 = new Vector3(0, y1, D - W);
                Tri2(mt, A, B, r0);
                Tri2(mt, C, E, r1);
                Lados2(mt, E, A, r0, r1);
                Lados2(mt, B, C, r1, r0);
            }
        }

        // ------------------------------------------------------------ primitivas

        /// <summary>Quadrilátero com a face virada para `n` (a ordem dos vértices é acertada aqui).</summary>
        static void Quad(MalhaObra m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0) m.Quad(d, c, b, a);
            else m.Quad(a, b, c, d);
        }

        static void Tri(MalhaObra m, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0) m.Tri(c, b, a);
            else m.Tri(a, b, c);
        }

        /// <summary>Uma água do telhado (de cima, para fora) e o forro do beiral (de baixo).</summary>
        static void Lados2(MalhaObra m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var n = Vector3.Cross(b - a, d - a);
            if (n.y < 0) n = -n;
            Quad(m, a, b, c, d, n);
            Quad(m, a, b, c, d, -n);
        }

        static void Tri2(MalhaObra m, Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.y < 0) n = -n;
            Tri(m, a, b, c, n);
            Tri(m, a, b, c, -n);
        }

        /// <summary>Caixa alinhada com a face: `h.x` no eixo da face, `h.y` na altura, `h.z` na normal.</summary>
        static void CaixaNa(MalhaObra m, Face f, Vector3 c, Vector3 h)
        {
            var rumo = Mathf.Atan2(f.eixo.z, f.eixo.x);
            // MalhaObra.Caixa: ux = (cos r, 0, −sin r); o eixo da face precisa ser ±ux.
            m.Caixa(c, new Vector3(h.x, h.y, h.z), -rumo);
        }

        static float Sorteio(string lado, int andar, int vao)
        {
            unchecked
            {
                var k = lado.GetHashCode() * 31 + andar * 977 + vao * 7919;
                k ^= k >> 13;
                k *= 0x5bd1e995;
                return (k & 0xffff) / 65535f;
            }
        }

        // ------------------------------------------------------------ escolha da célula (modo obra)

        /// <summary>A célula da fachada que o raio (no sistema local da casa) acerta primeiro.</summary>
        public static bool Acertar(ProjetoCasa p, Ray r, out string lado, out int andar, out int vao)
        {
            lado = null;
            andar = vao = -1;
            var melhor = float.MaxValue;
            var h = AlturaCorpo(p);
            foreach (var l in ProjetoCasa.Lados)
            {
                var f = FaceDo(p, l);
                var dn = Vector3.Dot(r.direction, f.normal);
                if (dn >= -1e-4f) continue;
                var t = Vector3.Dot(f.origem - r.origin, f.normal) / dn;
                if (t <= 0 || t >= melhor) continue;
                var q = r.origin + r.direction * t;
                var s = Vector3.Dot(q - f.origem, f.eixo);
                if (s < 0 || s > p.VaosDo(l) * KitObra.Vao || q.y < 0 || q.y > h) continue;
                melhor = t;
                lado = l;
                vao = Mathf.Min(p.VaosDo(l) - 1, (int)(s / KitObra.Vao));
                andar = 0;
                for (var a = p.andares - 1; a >= 0; a--)
                    if (q.y >= BaseDoAndar(p, a)) { andar = a; break; }
            }
            return lado != null;
        }

        /// <summary>O retângulo da célula (no sistema local): centro, normal, largura no eixo da face e altura.</summary>
        public static (Vector3 centro, Vector3 normal, Vector3 eixo, float largura, float altura) Retangulo(ProjetoCasa p, string lado, int andar, int vao)
        {
            var f = FaceDo(p, lado);
            var alt = AlturaDoAndar(p, andar);
            var c = f.origem + f.eixo * ((vao + 0.5f) * KitObra.Vao) + Vector3.up * (BaseDoAndar(p, andar) + alt / 2) + f.normal * 0.05f;
            return (c, f.normal, f.eixo, KitObra.Vao, alt);
        }
    }

    /// <summary>Acumula triângulos com normais duras e o UV pelo plano dominante de cada face (em metros).</summary>
    public sealed class MalhaObra
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<int> t = new List<int>();
        readonly List<Vector2> uv = new List<Vector2>();

        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            var k = v.Count;
            v.Add(a);
            v.Add(b);
            v.Add(c);
            var n = Vector3.Cross(b - a, c - a);
            foreach (var p in new[] { a, b, c })
                uv.Add(Mathf.Abs(n.y) >= Mathf.Max(Mathf.Abs(n.x), Mathf.Abs(n.z)) ? new Vector2(p.x, p.z)
                    : Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
            t.Add(k);
            t.Add(k + 1);
            t.Add(k + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(a, b, c);
            Tri(a, c, d);
        }

        /// <summary>Caixa centrada em `c`, com meio tamanho `h`, girada `rumo` (rad) no plano: ux = (cos r, 0, −sin r).</summary>
        public void Caixa(Vector3 c, Vector3 h, float rumo = 0)
        {
            Vector3 ux = new Vector3(Mathf.Cos(rumo), 0, -Mathf.Sin(rumo)) * h.x, uy = Vector3.up * h.y, uz = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo)) * h.z;
            Vector3 P(int x, int y, int z) => c + ux * x + uy * y + uz * z;
            Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
            Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1));
            Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1));
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
        }

        public Mesh Fazer(string nome)
        {
            var m = new Mesh { name = nome, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
