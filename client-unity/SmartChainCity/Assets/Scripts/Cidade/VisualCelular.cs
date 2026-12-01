// As texturas do celular no estilo dos iPhones recentes, desenhadas aqui (sem arquivo e sem marca de ninguém): os ícones
// em "squircle" (superelipse, a forma dos ícones do iOS) em camadas coloridas, com gradientes, sombra suave sob cada
// camada e brilho no alto (carteira com cartões, coração da saúde, prédios com janelas, carro com vidros e rodas, mapa
// verde com rio, ruas e pino, o fundo do EWgo e a cesta da Loja); a moldura de titânio com cantos bem redondos, a Dynamic
// Island, o papel de parede com manchas suaves, os cartões arredondados e os símbolos da barra de status. O ícone das
// Conversas imita o de um mensageiro verde (balão com o fone, o mesmo desenho do mapa web), sem ser o logotipo de verdade.
// A logo do EWgo é o PNG do site ewgo.com.br (Resources/Marca/ewgo-logo.png), desenhado por cima do fundo no celular.
//
// Cada forma é uma função de distância (SDF) avaliada por pixel, com várias amostras por pixel (borda suave).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public static class VisualCelular
    {
        const int LadoIcone = 192;
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        // ------------------------------------------------------------ formas (coordenadas de -1 a 1, y para cima)

        static float Circulo(float x, float y, float cx, float cy, float r) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        static float CaixaRedonda(float x, float y, float cx, float cy, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(x - cx) - hx + r, qy = Mathf.Abs(y - cy) - hy + r;
            return Mathf.Sqrt(Mathf.Max(qx, 0) * Mathf.Max(qx, 0) + Mathf.Max(qy, 0) * Mathf.Max(qy, 0)) + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }

        static float Segmento(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float px = x - ax, py = y - ay, vx = bx - ax, vy = by - ay;
            var h = Mathf.Clamp01((px * vx + py * vy) / (vx * vx + vy * vy));
            return Mathf.Sqrt((px - vx * h) * (px - vx * h) + (py - vy * h) * (py - vy * h)) - r;
        }

        static float Uniao(float a, float b) => Mathf.Min(a, b);
        static float Menos(float a, float b) => Mathf.Max(a, -b);

        /// <summary>A superelipse do iOS (n = 5): dentro se |x|^5 + |y|^5 ≤ 1.</summary>
        static bool Squircle(float x, float y) => Mathf.Pow(Mathf.Abs(x), 5) + Mathf.Pow(Mathf.Abs(y), 5) <= 1;

        // ------------------------------------------------------------ ícones

        /// <summary>Uma camada do ícone: a forma (distância, negativa dentro) e a cor no ponto.</summary>
        readonly struct Camada
        {
            public readonly Func<float, float, float> forma;
            public readonly Func<float, float, Color> cor;
            public readonly bool sombra;

            public Camada(Func<float, float, float> forma, Func<float, float, Color> cor, bool sombra = true)
            {
                this.forma = forma;
                this.cor = cor;
                this.sombra = sombra;
            }
        }

        static Func<float, float, Color> Liso(Color c) => (x, y) => c;

        /// <summary>Gradiente vertical: `cima` no alto da forma (y = y1) e `baixo` embaixo (y = y0).</summary>
        static Func<float, float, Color> Vertical(Color cima, Color baixo, float y0 = -1, float y1 = 1) =>
            (x, y) => Color.Lerp(baixo, cima, Mathf.InverseLerp(y0, y1, y));

        static float Inter(float a, float b) => Mathf.Max(a, b);

        /// <summary>Distância ao triângulo (a, b, c), negativa dentro.</summary>
        static float Triangulo(float x, float y, float ax, float ay, float bx, float by, float cx, float cy)
        {
            Vector2 p = new Vector2(x, y), p0 = new Vector2(ax, ay), p1 = new Vector2(bx, by), p2 = new Vector2(cx, cy);
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2, v0 = p - p0, v1 = p - p1, v2 = p - p2;
            var pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            var pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            var pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            var sn = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            var d = Mathf.Min(Mathf.Min(pq0.sqrMagnitude, pq1.sqrMagnitude), pq2.sqrMagnitude);
            var sg = Mathf.Min(Mathf.Min(sn * (v0.x * e0.y - v0.y * e0.x), sn * (v1.x * e1.y - v1.y * e1.x)), sn * (v2.x * e2.y - v2.y * e2.x));
            return -Mathf.Sqrt(d) * Mathf.Sign(sg);
        }

        /// <summary>A estrela de 5 pontas (r: raio das pontas; rf: quanto as pontas afinam).</summary>
        static float Estrela(float x, float y, float cx, float cy, float r, float rf)
        {
            float px = x - cx, py = -(y - cy);
            const float k1x = 0.809016994f, k1y = -0.587785252f, k2x = -k1x, k2y = k1y;
            px = Mathf.Abs(px);
            var d1 = Mathf.Max(k1x * px + k1y * py, 0);
            px -= 2 * d1 * k1x;
            py -= 2 * d1 * k1y;
            var d2 = Mathf.Max(k2x * px + k2y * py, 0);
            px -= 2 * d2 * k2x;
            py -= 2 * d2 * k2y;
            px = Mathf.Abs(px);
            py -= r;
            float bax = -rf * k1y, bay = rf * k1x - 1;
            var h = Mathf.Clamp(px * bax + py * bay, 0, r) / (bax * bax + bay * bay);
            float qx = px - bax * h, qy = py - bay * h;
            return Mathf.Sqrt(qx * qx + qy * qy) * Mathf.Sign(py * bax - px * bay);
        }

        /// <summary>As camadas de cada app (de trás para a frente) e o fundo do ícone.</summary>
        static (Func<float, float, Color> fundo, Camada[] camadas) Desenho(string id)
        {
            switch (id)
            {
                case "carteira":
                {
                    // Cartões coloridos saindo de uma carteira de couro.
                    Camada Cartao(float cy, int c1, int c2) => new Camada((x, y) => CaixaRedonda(x, y, 0, cy, 0.58f, 0.2f, 0.07f), Vertical(Hex(c1), Hex(c2), cy - 0.2f, cy + 0.2f));
                    return (Vertical(Hex(0x2C2C2E), Hex(0x000000)), new[]
                    {
                        Cartao(0.42f, 0x5AC8FA, 0x0A84FF), Cartao(0.27f, 0xFFE066, 0xFFB800), Cartao(0.12f, 0x5EE07F, 0x28B44A),
                        Cartao(-0.03f, 0xFF8A65, 0xFF453A),
                        new Camada((x, y) => Menos(CaixaRedonda(x, y, 0, -0.36f, 0.66f, 0.36f, 0.12f), Circulo(x, y, 0, 0.16f, 0.3f)), Vertical(Hex(0x8E8E93), Hex(0x48484A), -0.72f, 0)),
                        new Camada((x, y) => Mathf.Abs(Menos(CaixaRedonda(x, y, 0, -0.36f, 0.6f, 0.3f, 0.09f), Circulo(x, y, 0, 0.16f, 0.36f))) - 0.008f, Liso(new Color(1, 1, 1, 0.25f)), false),
                    });
                }
                case "status":
                    // O coração vermelho no fundo branco, com o brilho no lado esquerdo.
                    return (Vertical(Hex(0xFFFFFF), Hex(0xECECF1)), new[]
                    {
                        new Camada((x, y) => Coracao(x, y + 0.02f, 0.56f), Vertical(Hex(0xFF7A93), Hex(0xFF2D55), -0.55f, 0.45f)),
                        new Camada((x, y) => Inter(Circulo(x, y, -0.28f, 0.2f, 0.16f), Coracao(x, y + 0.02f, 0.56f)), Liso(new Color(1, 1, 1, 0.28f)), false),
                    });
                case "cidade":
                {
                    // O céu, o sol, os prédios com janelas e a grama.
                    Func<float, float, Color> Fachada(int c) => (x, y) =>
                    {
                        var jx = Mathf.Repeat(x * 11f, 1f);
                        var jy = Mathf.Repeat(y * 11f, 1f);
                        return jx > 0.3f && jx < 0.75f && jy > 0.3f && jy < 0.75f ? Hex(0x64B5F6) : Hex(c);
                    };
                    return (Vertical(Hex(0x8ADFFF), Hex(0x1E88FF)), new[]
                    {
                        new Camada((x, y) => Circulo(x, y, 0.5f, 0.5f, 0.15f), Liso(Hex(0xFFD60A)), false),
                        new Camada((x, y) => CaixaRedonda(x, y, -0.45f, -0.18f, 0.17f, 0.42f, 0.03f), Fachada(0xE5E5EA)),
                        new Camada((x, y) => CaixaRedonda(x, y, -0.06f, -0.02f, 0.2f, 0.6f, 0.03f), Fachada(0xFFFFFF)),
                        new Camada((x, y) => CaixaRedonda(x, y, 0.34f, -0.26f, 0.17f, 0.34f, 0.03f), Fachada(0xD1D1D6)),
                        new Camada((x, y) => y + 0.6f, Vertical(Hex(0x4CD964), Hex(0x248A3D), -1, -0.6f), false),
                    });
                }
                case "carro":
                    // O carro de perfil: lataria branca, vidros, rodas com calota e o farol.
                    return (Vertical(Hex(0xFFB340), Hex(0xFF3B30)), new[]
                    {
                        new Camada((x, y) => Uniao(CaixaRedonda(x, y, 0, -0.1f, 0.7f, 0.17f, 0.12f), CaixaRedonda(x, y, -0.06f, 0.14f, 0.38f, 0.17f, 0.15f)), Vertical(Hex(0xFFFFFF), Hex(0xDADADF), -0.27f, 0.31f)),
                        new Camada((x, y) => Uniao(CaixaRedonda(x, y, -0.2f, 0.14f, 0.15f, 0.1f, 0.06f), CaixaRedonda(x, y, 0.12f, 0.14f, 0.14f, 0.1f, 0.06f)), Vertical(Hex(0x5E8BB0), Hex(0x1F3A56), 0.04f, 0.24f), false),
                        new Camada((x, y) => Uniao(Circulo(x, y, -0.4f, -0.28f, 0.17f), Circulo(x, y, 0.4f, -0.28f, 0.17f)), Liso(Hex(0x1C1C1E))),
                        new Camada((x, y) => Uniao(Circulo(x, y, -0.4f, -0.28f, 0.08f), Circulo(x, y, 0.4f, -0.28f, 0.08f)), Liso(Hex(0xAEAEB2)), false),
                        new Camada((x, y) => CaixaRedonda(x, y, 0.65f, -0.04f, 0.05f, 0.04f, 0.03f), Liso(Hex(0xFFE08A)), false),
                    });
                case "ewgo":
                    // Só o fundo, no azul-noite do site; a logo de verdade (Resources/Marca/ewgo-logo.png) vai por cima no celular.
                    return (Vertical(Hex(0x26206E), Hex(0x0B0A2E)), new Camada[0]);
                case "conversas":
                    // O balão branco com o fone, no verde de mensageiro.
                    return (Vertical(Hex(0x67E67E), Hex(0x1AAE4A)), new[] { new Camada(Mensageiro, Liso(Color.white)) });
                case "mapas":
                {
                    // O mapa verde: quadras, ruas brancas, o rio azul, a via amarela no alto e o pino vermelho com a sombra.
                    Func<float, float, Color> chao = (x, y) => CaixaRedonda(x, y, -0.2f, -0.15f, 0.22f, 0.3f, 0.12f) < 0 ? Hex(0xE8E2C8) : Hex(0x7BD46A);
                    float Ruas(float x, float y) => Uniao(Uniao(Mathf.Abs(y + 0.55f) - 0.045f, Mathf.Abs(x + 0.6f) - 0.04f), Uniao(Mathf.Abs(y - 0.25f) - 0.04f, Mathf.Abs(x * 0.6f - y * 0.8f - 0.55f) - 0.04f));
                    float Rio(float x, float y) => Mathf.Abs(x - 0.45f - Mathf.Sin(y * 2.2f) * 0.06f) - 0.11f;
                    float Via(float x, float y) => Mathf.Abs(y - 0.62f) - 0.085f;
                    float Pino(float x, float y) => Uniao(Circulo(x, y, 0.45f, 0.3f, 0.17f), Triangulo(x, y, 0.3f, 0.22f, 0.6f, 0.22f, 0.45f, 0.02f));
                    return (chao, new[]
                    {
                        new Camada(Ruas, Liso(Color.white), false),
                        new Camada(Rio, Vertical(Hex(0x5AC8FA), Hex(0x2D8CFF)), false),
                        new Camada(Via, Liso(Hex(0xFFCC00)), false),
                        new Camada((x, y) => Mathf.Abs(Via(x, y) + 0.04f) - 0.012f, Liso(Hex(0xFF9500)), false),
                        new Camada(Pino, Vertical(Hex(0xFF6B60), Hex(0xD62D20), 0.02f, 0.47f)),
                        new Camada((x, y) => Circulo(x, y, 0.45f, 0.3f, 0.065f), Liso(Color.white), false),
                    });
                }
                case "loja":
                {
                    // A loja de apps: a cesta branca no amarelo (com as frestas e a alça na diagonal).
                    float Corpo(float x, float y) => Inter(Inter(y - 0.05f, -y - 0.5f), Mathf.Abs(x) - 0.56f + (0.05f - y) * 0.22f);
                    float Frestas(float x, float y) => Inter(Mathf.Abs(Mathf.Repeat(x + 0.06f, 0.2f) - 0.1f) - 0.03f, Inter(y + 0.08f, -y - 0.4f));
                    return (Vertical(Hex(0xFFD60A), Hex(0xFF9F0A)), new[]
                    {
                        new Camada((x, y) => Segmento(x, y, -0.05f, 0.08f, 0.32f, 0.5f, 0.06f), Liso(Color.white)),
                        new Camada((x, y) => Menos(Corpo(x, y), Frestas(x, y)), Liso(Color.white)),
                        new Camada((x, y) => CaixaRedonda(x, y, 0, 0.1f, 0.66f, 0.07f, 0.04f), Liso(Color.white)),
                    });
                }
                default:
                    return (Liso(Color.gray), new Camada[0]);
            }
        }

        /// <summary>
        /// O ícone do app no estilo do iOS (192 px): squircle com o fundo, as camadas do símbolo com uma sombra suave
        /// embaixo de cada uma e um brilho no alto.
        /// </summary>
        public static Texture2D Icone(string id)
        {
            if (cache.TryGetValue("i:" + id, out var t)) return t;
            var (fundo, camadas) = Desenho(id);
            const float px = 2f / LadoIcone; // um pixel, na escala de -1 a 1
            t = Desenhar(LadoIcone, LadoIcone, (x, y) =>
            {
                if (!Squircle(x, y)) return Color.clear;
                var c = fundo(x, y);
                foreach (var k in camadas)
                {
                    if (k.sombra)
                    {
                        // A sombra: a forma um pouco abaixo, borrada.
                        var ds = k.forma(x, y + 0.035f);
                        var a = 0.22f * Mathf.Clamp01(0.5f - ds / 0.05f);
                        c = Color.Lerp(c, Color.black, a);
                    }
                    var d = k.forma(x, y);
                    var cor = k.cor(x, y);
                    c = Color.Lerp(c, new Color(cor.r, cor.g, cor.b, 1), cor.a * Mathf.Clamp01(0.5f - d / px));
                }
                // O brilho no alto e a borda levemente mais escura.
                c = Color.Lerp(c, Color.white, Mathf.Clamp01(y - 0.3f) * 0.1f);
                var borda = Mathf.Pow(Mathf.Abs(x), 5) + Mathf.Pow(Mathf.Abs(y), 5);
                c = Color.Lerp(c, Color.black, Mathf.Clamp01((borda - 0.85f) / 0.15f) * 0.12f);
                c.a = 1;
                return c;
            }, 3);
            cache["i:" + id] = t;
            return t;
        }

        /// <summary>A sombra do ícone no papel de parede (um squircle borrado), desenhada um pouco abaixo dele.</summary>
        public static Texture2D SombraIcone()
        {
            if (cache.TryGetValue("sombra", out var t)) return t;
            t = Desenhar(64, 64, (x, y) =>
            {
                x *= 1.25f;
                y *= 1.25f;
                var f = Mathf.Pow(Mathf.Abs(x), 5) + Mathf.Pow(Mathf.Abs(y), 5);
                return new Color(0, 0, 0, 0.35f * Mathf.Clamp01(1 - (f - 0.6f) / 0.9f));
            }, 1);
            cache["sombra"] = t;
            return t;
        }

        /// <summary>Os símbolos pequenos da Loja (música, vídeo, jogo), brancos, 96 px.</summary>
        public static Texture2D Simbolo(string id)
        {
            if (cache.TryGetValue("s:" + id, out var t)) return t;
            Func<float, float, float> forma = id switch
            {
                "musica" => (x, y) => Uniao(Uniao(Circulo(x, y, -0.32f, -0.42f, 0.2f), Circulo(x, y, 0.38f, -0.3f, 0.2f)),
                    Uniao(Uniao(Segmento(x, y, -0.15f, -0.42f, -0.15f, 0.48f, 0.06f), Segmento(x, y, 0.55f, -0.3f, 0.55f, 0.6f, 0.06f)), Segmento(x, y, -0.15f, 0.48f, 0.55f, 0.6f, 0.09f))),
                "video" => (x, y) => Inter(Inter(-x - 0.35f, x * 0.5f + y * 0.87f - 0.3f), x * 0.5f - y * 0.87f - 0.3f) - 0.04f,
                "jogo" => (x, y) => Menos(Menos(Uniao(CaixaRedonda(x, y, 0, 0, 0.66f, 0.3f, 0.28f), Uniao(Circulo(x, y, -0.42f, -0.18f, 0.3f), Circulo(x, y, 0.42f, -0.18f, 0.3f))),
                    Uniao(CaixaRedonda(x, y, -0.4f, 0.02f, 0.18f, 0.05f, 0.02f), CaixaRedonda(x, y, -0.4f, 0.02f, 0.05f, 0.18f, 0.02f))),
                    Uniao(Circulo(x, y, 0.32f, 0.1f, 0.07f), Circulo(x, y, 0.48f, -0.06f, 0.07f))),
                _ => (x, y) => 1,
            };
            const float px = 2f / 96;
            t = Desenhar(96, 96, (x, y) =>
            {
                var c = Color.white;
                c.a = Mathf.Clamp01(0.5f - forma(x, y) / px);
                return c;
            }, 3);
            cache["s:" + id] = t;
            return t;
        }

        /// <summary>Coração: dois círculos e o bico.</summary>
        static float Coracao(float x, float y, float s)
        {
            x /= s;
            y /= s;
            var c = Uniao(Circulo(x, y, -0.48f, 0.25f, 0.52f), Circulo(x, y, 0.48f, 0.25f, 0.52f));
            var bico = Mathf.Abs(x) * 1.02f - (y + 0.95f) * 0.98f;
            return Uniao(c, Mathf.Max(bico, y - 0.3f)) * s;
        }

        /// <summary>O balão do mensageiro verde: um anel com o rabinho embaixo à esquerda e o fone dentro.</summary>
        static float Mensageiro(float x, float y)
        {
            var anel = Mathf.Abs(Circulo(x, y, 0.02f, 0.03f, 0.52f)) - 0.07f;
            // O rabinho: um triângulo embaixo à esquerda, colado no anel (o miolo do balão fica vazado).
            var rabo = Menos(Triangulo(x, y, -0.5f, -0.18f, -0.18f, -0.5f, -0.62f, -0.62f), Circulo(x, y, 0.02f, 0.03f, 0.45f));
            var balao = Uniao(anel, rabo);
            var fone = Uniao(Uniao(Segmento(x, y, -0.2f, 0.2f, -0.1f, -0.04f, 0.085f), Segmento(x, y, -0.1f, -0.04f, 0.16f, -0.2f, 0.085f)),
                Uniao(CaixaRedonda(x, y, -0.2f, 0.22f, 0.09f, 0.11f, 0.06f), CaixaRedonda(x, y, 0.21f, -0.2f, 0.11f, 0.09f, 0.06f)));
            return Uniao(balao, fone);
        }

        // ------------------------------------------------------------ moldura, ilha e papel de parede

        /// <summary>
        /// A moldura do celular (w × h px): o titânio por fora, a borda preta e a tela transparente, com cantos bem
        /// redondos. Desenhada por cima do conteúdo, ela também arredonda os cantos da tela.
        /// </summary>
        public static Texture2D Moldura(int w, int h)
        {
            var chave = $"m:{w}x{h}";
            if (cache.TryGetValue(chave, out var t)) return t;
            float raio = w * 0.16f, aro = Mathf.Max(3, w * 0.018f), borda = Mathf.Max(3, w * 0.022f);
            t = DesenharPx(w, h, (px, py) =>
            {
                var fora = CaixaRedonda(px, py, w / 2f, h / 2f, w / 2f, h / 2f, raio);
                if (fora > 0.5f) return Color.clear;
                var tela = CaixaRedonda(px, py, w / 2f, h / 2f, w / 2f - aro - borda, h / 2f - aro - borda, raio - aro - borda);
                var dentroDoAro = CaixaRedonda(px, py, w / 2f, h / 2f, w / 2f - aro, h / 2f - aro, raio - aro);
                Color c;
                if (tela < -0.5f) return Color.clear;
                if (dentroDoAro < 0) c = Color.black; // a borda preta em volta da tela
                else
                {
                    // Titânio: cinza com um brilho na diagonal.
                    var brilho = Mathf.PingPong((px + py) / (w * 0.9f), 1f);
                    c = Color.Lerp(Hex(0x4A4D52), Hex(0x9EA2A8), brilho * 0.6f);
                }
                c.a = Mathf.Clamp01(0.5f - fora);
                if (tela > -0.5f && tela < 0.5f) c.a *= Mathf.Clamp01(tela + 0.5f);
                return c;
            });
            cache[chave] = t;
            return t;
        }

        /// <summary>A espessura da moldura (aro de titânio + borda preta), em pixels, para uma moldura de `w` px de largura.</summary>
        public static float Espessura(float w) => Mathf.Max(3, w * 0.018f) + Mathf.Max(3, w * 0.022f);

        /// <summary>Um estilo 9-slice arredondado (cartão, botão, balão, pílula): os cantos não esticam.</summary>
        public static GUIStyle Fatia(int raio, Color cor)
        {
            var lado = raio * 2 + 2;
            return new GUIStyle { normal = { background = Cartao(lado, lado, raio, cor) }, border = new RectOffset(raio, raio, raio, raio) };
        }

        /// <summary>Uma pílula (a Dynamic Island, a barra de início, os selos): preenchida com a cor dada.</summary>
        public static Texture2D Pilula(int w, int h, Color cor)
        {
            var chave = $"p:{w}x{h}:{cor}";
            if (cache.TryGetValue(chave, out var t)) return t;
            t = DesenharPx(w, h, (px, py) =>
            {
                var d = CaixaRedonda(px, py, w / 2f, h / 2f, w / 2f, h / 2f, h / 2f);
                var c = cor;
                c.a *= Mathf.Clamp01(0.5f - d);
                return c;
            });
            cache[chave] = t;
            return t;
        }

        /// <summary>Um cartão arredondado (os grupos de lista do iOS, o widget, o dock de vidro).</summary>
        public static Texture2D Cartao(int w, int h, int raio, Color cor)
        {
            var chave = $"c:{w}x{h}:{raio}:{cor}";
            if (cache.TryGetValue(chave, out var t)) return t;
            t = DesenharPx(w, h, (px, py) =>
            {
                var d = CaixaRedonda(px, py, w / 2f, h / 2f, w / 2f, h / 2f, raio);
                var c = cor;
                c.a *= Mathf.Clamp01(0.5f - d);
                return c;
            });
            cache[chave] = t;
            return t;
        }

        static readonly (float x, float y, float r, Color cor)[] Manchas =
        {
            (0.2f, 0.8f, 0.55f, Hex(0x3D5AFE)), (0.85f, 0.65f, 0.5f, Hex(0xB14CFF)),
            (0.3f, 0.3f, 0.55f, Hex(0xFF6D3A)), (0.8f, 0.15f, 0.45f, Hex(0xFF2D78)),
        };

        /// <summary>O papel de parede no ponto (u, v de 0 a 1): gradiente escuro com manchas suaves (o estilo do iOS recente).</summary>
        static Color PapelEm(float u, float v)
        {
            var c = Color.Lerp(Hex(0x0B0D2A), Hex(0x1A1240), v);
            foreach (var (mx, my, r, cor) in Manchas)
            {
                var d = Mathf.Sqrt((u - mx) * (u - mx) + (v - my) * (v - my) * 0.25f);
                c = Color.Lerp(c, cor, Mathf.Clamp01(1 - d / r) * 0.75f);
            }
            return c;
        }

        /// <summary>
        /// O fundo da tela (w × h, cantos de raio `raio`): o papel de parede (sem cor) ou a cor lisa de um app. Com os
        /// cantos redondos, o fundo não sai pela curva da moldura.
        /// </summary>
        public static Texture2D Tela(int w, int h, int raio, Color? cor)
        {
            var chave = $"t:{w}x{h}:{raio}:{cor}";
            if (cache.TryGetValue(chave, out var t)) return t;
            t = DesenharPx(w, h, (px, py) =>
            {
                var c = cor ?? PapelEm(px / w, py / h);
                c.a = Mathf.Clamp01(0.5f - CaixaRedonda(px, py, w / 2f, h / 2f, w / 2f, h / 2f, raio));
                return c;
            });
            cache[chave] = t;
            return t;
        }

        // ------------------------------------------------------------ símbolos da barra de status

        /// <summary>Sinal (4 barras), Wi-Fi e bateria cheia, num só desenho branco de 54 × 16 px.</summary>
        public static Texture2D BarraDeStatus()
        {
            if (cache.TryGetValue("status", out var t)) return t;
            const int w = 108, h = 32;
            t = DesenharPx(w, h, (px, py) =>
            {
                var d = 1f;
                // Sinal: 4 barras crescentes.
                for (var i = 0; i < 4; i++) d = Uniao(d, CaixaRedonda(px, py, 6 + i * 7, 6 + i * 3.5f, 2.4f, 4 + i * 3.5f, 1.2f));
                // Wi-Fi: três arcos e o ponto (anéis cortados por baixo).
                for (var i = 0; i < 3; i++)
                {
                    var r = 6 + i * 6;
                    var arco = Mathf.Abs(Circulo(px, py, 50, 6, r)) - 1.8f;
                    var cone = Mathf.Abs(px - 50) - (py - 6) * 0.95f;
                    d = Uniao(d, Mathf.Max(arco, cone));
                }
                d = Uniao(d, Circulo(px, py, 50, 8, 2.5f));
                // Bateria: contorno, carga e o polo.
                var corpo = CaixaRedonda(px, py, 86, 15, 13, 8, 3.5f);
                var contorno = Mathf.Abs(corpo + 1.2f) - 1.2f;
                d = Uniao(d, Uniao(contorno, CaixaRedonda(px, py, 85, 15, 9.5f, 4.8f, 1.5f)));
                d = Uniao(d, CaixaRedonda(px, py, 101.5f, 15, 1.5f, 3.5f, 1f));
                var c = Color.white;
                c.a = Mathf.Clamp01(0.5f - d);
                return c;
            });
            cache["status"] = t;
            return t;
        }

        // ------------------------------------------------------------ desenho

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>Desenha em coordenadas normalizadas (-1 a 1, y para cima), com n × n amostras por pixel.</summary>
        static Texture2D Desenhar(int w, int h, Func<float, float, Color> cor, int n = 2)
        {
            var px = new Color[w * h];
            for (var j = 0; j < h; j++)
                for (var i = 0; i < w; i++)
                {
                    var soma = Color.clear;
                    for (var s = 0; s < n * n; s++)
                    {
                        float x = (i + ((s % n) + 0.5f) / n) / w * 2 - 1, y = (j + ((s / n) + 0.5f) / n) / h * 2 - 1;
                        var c = cor(x, y);
                        soma += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                    }
                    soma /= n * n;
                    px[j * w + i] = soma.a > 0 ? new Color(soma.r / soma.a, soma.g / soma.a, soma.b / soma.a, soma.a) : Color.clear;
                }
            return Textura(w, h, px);
        }

        /// <summary>Desenha em pixels (y para cima, origem embaixo); a forma já devolve o alfa suave.</summary>
        static Texture2D DesenharPx(int w, int h, Func<float, float, Color> cor, bool suave = true)
        {
            var px = new Color[w * h];
            for (var j = 0; j < h; j++)
                for (var i = 0; i < w; i++)
                    px[j * w + i] = cor(i + 0.5f, j + 0.5f);
            return Textura(w, h, px);
        }

        static Texture2D Textura(int w, int h, Color[] px)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(px);
            t.Apply();
            return t;
        }
    }
}
