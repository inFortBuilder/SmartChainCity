// As texturas do celular, no modelo do celular do mapa web (celular.js), desenhadas aqui (sem arquivo e sem marca de
// ninguém): os ícones em "squircle" com o gradiente de 160° de cada app e o símbolo branco do SVG do mapa web (carteira,
// coração, carro, prédios, balão, pino; a cesta da Loja no mesmo traço), a moldura escura com cantos bem redondos, a
// Dynamic Island, o papel de parede laranja, roxo e azul, os cartões arredondados e os símbolos da barra de status. Também
// os símbolos do HUD do mapa (carrinho do Mercado, o boneco do street view, as camadas). O ícone das Conversas imita o
// de um mensageiro verde (balão com o fone, o mesmo desenho do mapa web), sem ser o logotipo de verdade.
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

        // Os símbolos do celular.js do mapa web (SVG de 24 × 24, 32 px num ícone de 56 px), convertidos para a escala do
        // ícone (−1 a 1, y para cima): a mesma figura nos dois clientes.
        const float K = 32f / 56f; // meia largura do SVG, na escala do ícone
        const float Traco = 0.9f / 12f * K; // meio traço de 1,8 px do SVG

        static float SX(float x) => (x - 12) / 12 * K;
        static float SY(float y) => -(y - 12) / 12 * K;
        static float SL(float l) => l / 12 * K;

        /// <summary>Segmento do SVG (de a até b) com o traço do celular.js.</summary>
        static float Linha(float x, float y, float ax, float ay, float bx, float by, float r = Traco) =>
            Segmento(x, y, SX(ax), SY(ay), SX(bx), SY(by), r);

        /// <summary>Retângulo do SVG (x, y, largura, altura, raio): cheio ou só o contorno.</summary>
        static float Ret(float x, float y, float rx, float ry, float w, float h, float raio, bool cheio)
        {
            var d = CaixaRedonda(x, y, SX(rx + w / 2), SY(ry + h / 2), SL(w / 2), SL(h / 2), SL(raio));
            return cheio ? d : Mathf.Abs(d) - Traco;
        }

        static float Bola(float x, float y, float cx, float cy, float r) => Circulo(x, y, SX(cx), SY(cy), SL(r));

        /// <summary>Gradiente de 160° do CSS (de `a` no alto à esquerda para `b` embaixo à direita).</summary>
        static Func<float, float, Color> Css160(int a, int b) => (x, y) =>
        {
            var t = Mathf.Clamp01(((x * 0.342f) + (y * -0.94f)) / 2f + 0.5f);
            return Color.Lerp(Hex(a), Hex(b), t);
        };

        /// <summary>
        /// As camadas de cada app (de trás para a frente) e o fundo do ícone, no modelo do celular do mapa web: o
        /// gradiente de 160° e o símbolo branco, de traço (carteira, carro, prédios) ou cheio (coração, balão, pino).
        /// </summary>
        static (Func<float, float, Color> fundo, Camada[] camadas) Desenho(string id)
        {
            var branco = Liso(Color.white);
            switch (id)
            {
                case "carteira":
                    return (Css160(0x5EE07A, 0x1F9D45), new[]
                    {
                        new Camada((x, y) => Uniao(Uniao(Ret(x, y, 3, 7, 18, 12, 3, false), Linha(x, y, 3, 11, 21, 11)),
                            Uniao(Bola(x, y, 16.5f, 15, 1.3f), Uniao(Linha(x, y, 6, 7, 15, 4), Linha(x, y, 15, 4, 16.4f, 7)))), branco),
                    });
                case "status":
                    return (Css160(0xFF7A96, 0xE11D48), new[]
                    {
                        // O coração cheio do SVG (M12 20 s−7−4,4 −7−10 a4 4 …): dois círculos e o bico.
                        new Camada((x, y) => Coracao(x - SX(12), y - SY(11.6f), SL(8.2f)), branco),
                    });
                case "carro":
                    return (Css160(0xFFB340, 0xF06A00), new[]
                    {
                        new Camada((x, y) => Uniao(Uniao(Linha(x, y, 5, 13, 6.6f, 8), Linha(x, y, 6.6f, 8, 17.4f, 8)), Linha(x, y, 17.4f, 8, 19, 13)), branco),
                        new Camada((x, y) => Uniao(Ret(x, y, 3, 13, 18, 4.5f, 1.5f, true), Uniao(Bola(x, y, 7, 19, 1.6f), Bola(x, y, 17, 19, 1.6f))), branco),
                    });
                case "trabalho":
                    // A maleta no mesmo traço: a alça, o corpo e a faixa do fecho.
                    return (Css160(0xA78BFA, 0x5B21B6), new[]
                    {
                        new Camada((x, y) => Uniao(Uniao(Ret(x, y, 3, 8, 18, 12, 2.5f, false), Ret(x, y, 8.5f, 4.5f, 7, 3.5f, 1.2f, false)),
                            Linha(x, y, 3, 13, 21, 13)), branco),
                    });
                case "banco":
                    // A logo do New Bank: o "N" dourado (duas hastes e a diagonal) sobre o azul-marinho, com a seta de
                    // alta saindo da haste direita e a linha de base.
                    return (Css160(0x1E3A8A, 0x0B1F3A), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var g = SL(1.5f);
                            var d = Uniao(Linha(x, y, 6.5f, 17, 6.5f, 7, g), Linha(x, y, 6.5f, 7, 15.5f, 17, g));
                            d = Uniao(d, Linha(x, y, 15.5f, 17, 15.5f, 9, g));
                            d = Uniao(d, Uniao(Linha(x, y, 15.5f, 9, 19, 5.5f, SL(1.1f)), Triangulo(x, y, SX(16.6f), SY(4.2f), SX(20.4f), SY(4.2f), SX(20.4f), SY(8))));
                            return Uniao(d, Linha(x, y, 4.5f, 20, 19.5f, 20, SL(0.7f)));
                        }, Vertical(Hex(0xFDE68A), Hex(0xD99A1E)), true),
                    });
                case "ewgo":
                    // O fundo do EWgo; a logo de verdade (Resources/Marca/ewgo-logo.png) vai por cima no celular.
                    return (Css160(0x4B5563, 0x0B0F19), new Camada[0]);
                case "cidade":
                    return (Css160(0x7DD3FC, 0x0E9F8F), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var d = Uniao(Linha(x, y, 3, 20, 21, 20), Uniao(Ret(x, y, 5, 9, 5, 11, 0, false), Ret(x, y, 12, 4, 6, 16, 0, false)));
                            foreach (var yy in new[] { 8f, 11f, 14f }) d = Uniao(d, Linha(x, y, 14, yy, 16, yy));
                            return Uniao(d, Uniao(Linha(x, y, 7, 12, 8, 12), Linha(x, y, 7, 15, 8, 15)));
                        }, branco),
                    });
                case "conversas":
                    return (Css160(0x4ADE80, 0x15803D), new[]
                    {
                        // O balão cheio (círculo de raio 8,5 com o rabinho embaixo à esquerda) e o fone verde por cima.
                        new Camada((x, y) => Uniao(Bola(x, y, 12, 12, 8.5f), Triangulo(x, y, SX(4.6f), SY(16.2f), SX(3.5f), SY(20.5f), SX(7.9f), SY(19.4f))), branco, true),
                        new Camada((x, y) => Uniao(Linha(x, y, 9, 9.2f, 10.6f, 12.3f, SL(0.8f)), Uniao(Linha(x, y, 10.6f, 12.3f, 14, 14.4f, SL(0.8f)), Linha(x, y, 14, 14.4f, 15.2f, 13.1f, SL(0.8f)))), Liso(Hex(0x16A34A)), false),
                    });
                case "mapas":
                    return (Css160(0x93C5FD, 0x1D4ED8), new[]
                    {
                        // O pino cheio (círculo de raio 6,5 em 12,10 e a ponta em 12,21) com o ponto azul.
                        new Camada((x, y) => Uniao(Bola(x, y, 12, 10, 6.5f), Triangulo(x, y, SX(6.1f), SY(12.4f), SX(17.9f), SY(12.4f), SX(12), SY(21))), branco),
                        new Camada((x, y) => Bola(x, y, 12, 10, 2.4f), Liso(Hex(0x2563EB)), false),
                    });
                case "prefeitura":
                    // O prédio público: o frontão, a viga, quatro colunas e a base, no azul dos órgãos de governo.
                    return (Css160(0x60A5FA, 0x1E40AF), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var d = Uniao(Triangulo(x, y, SX(2.5f), SY(8.5f), SX(12), SY(3), SX(21.5f), SY(8.5f)), Ret(x, y, 3.5f, 8.6f, 17, 1.6f, 0.3f, true));
                            foreach (var cx in new[] { 5.5f, 9.5f, 14.5f, 18.5f }) d = Uniao(d, Ret(x, y, cx - 1, 10.8f, 2, 7, 0.3f, true));
                            return Uniao(d, Ret(x, y, 2.5f, 18.4f, 19, 2.2f, 0.4f, true));
                        }, branco, true),
                    });
                case "loja":
                    // A cesta no mesmo traço (não há Loja no mapa web): alça, borda e o corpo com as frestas.
                    return (Css160(0xFFD60A, 0xFF9500), new[]
                    {
                        new Camada((x, y) => Uniao(Uniao(Linha(x, y, 9, 10, 14.5f, 4), Ret(x, y, 3.5f, 10, 17, 3, 1.2f, true)),
                            Menos(Inter(Inter(y - SY(13), SY(19.5f) - y), Mathf.Abs(x) - SL(7.2f) + (SY(13) - y) * 0.18f),
                                Uniao(Uniao(Mathf.Abs(x - SX(9)), Mathf.Abs(x - SX(12))), Mathf.Abs(x - SX(15))) - Traco)), branco),
                    });
                case "moradia":
                    // A casa: o telhado, o corpo com a porta e a janela, no laranja quente do lar.
                    return (Css160(0xFDBA74, 0xEA580C), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var d = Uniao(Triangulo(x, y, SX(2.5f), SY(11), SX(12), SY(3), SX(21.5f), SY(11)), Ret(x, y, 5, 10.5f, 14, 10, 0.6f, true));
                            return Menos(Menos(d, Ret(x, y, 10, 14, 4, 6.6f, 0.4f, true)), Ret(x, y, 15.2f, 12.5f, 2.6f, 2.6f, 0.3f, true));
                        }, branco, true),
                    });
                case "mercado":
                    // O carrinho de compras: a alça, o cesto inclinado com as frestas e as duas rodas, no verde da feira.
                    return (Css160(0x86EFAC, 0x16A34A), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var cesto = Menos(Inter(Inter(y - SY(8), SY(15) - y), Mathf.Abs(x - SX(12.5f)) - SL(6.5f) + (SY(8) - y) * 0.25f),
                                Uniao(Mathf.Abs(x - SX(10.5f)), Mathf.Abs(x - SX(14.5f))) - Traco);
                            var d = Uniao(Uniao(Linha(x, y, 3, 5, 6, 5), Linha(x, y, 6, 5, 7.5f, 15)), cesto);
                            return Uniao(Uniao(d, Bola(x, y, 9, 19, 1.8f)), Bola(x, y, 16, 19, 1.8f));
                        }, branco, true),
                    });
                case "fazenda":
                    // O broto: o caule, as duas folhas (lentes entre dois círculos) e a linha da terra, no verde-oliva do campo.
                    return (Css160(0xD9F99D, 0x65A30D), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var folhaE = Inter(Bola(x, y, 6.5f, 13.5f, 5f), Bola(x, y, 11f, 8.5f, 5f));
                            var folhaD = Inter(Bola(x, y, 17.5f, 10.5f, 5.5f), Bola(x, y, 12.5f, 5f, 5.5f));
                            var caule = Linha(x, y, 12, 19.5f, 12, 9.5f);
                            return Uniao(Uniao(Uniao(caule, folhaE), folhaD), Linha(x, y, 4.5f, 19.8f, 19.5f, 19.8f));
                        }, branco, true),
                    });
                case "eventos":
                    // A estrela de seis pontas (dois triângulos) com o miolo vazado, no rosa da festa.
                    return (Css160(0xFBCFE8, 0xDB2777), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var estrela = Uniao(Triangulo(x, y, SX(12), SY(2.5f), SX(20.5f), SY(17), SX(3.5f), SY(17)), Triangulo(x, y, SX(12), SY(21.5f), SX(3.5f), SY(7), SX(20.5f), SY(7)));
                            return Menos(estrela, Bola(x, y, 12, 12, 2.6f));
                        }, branco, true),
                    });
                case "escola":
                    // O capelo: a base por baixo, o losango por cima (com um vão entre os dois) e o cordão.
                    return (Css160(0xA5B4FC, 0x4338CA), new[]
                    {
                        new Camada((x, y) =>
                        {
                            float Topo(float f) => Uniao(Triangulo(x, y, SX(12 - 10.5f * f), SY(9.5f), SX(12 + 10.5f * f), SY(9.5f), SX(12), SY(9.5f - 5 * f)),
                                Triangulo(x, y, SX(12 - 10.5f * f), SY(9.5f), SX(12 + 10.5f * f), SY(9.5f), SX(12), SY(9.5f + 5 * f)));
                            var baixo = Menos(Ret(x, y, 6.5f, 9.5f, 11, 9, 2.5f, true), Topo(1.28f));
                            var cordao = Uniao(Linha(x, y, 21, 10.2f, 21, 15.5f), Bola(x, y, 21, 16.5f, 1.3f));
                            return Uniao(Uniao(Topo(1), baixo), cordao);
                        }, branco, true),
                    });
                case "lazer":
                    // A bola de basquete: o disco com as costuras vazadas (a cruz e os dois arcos), no azul-turquesa do parque.
                    return (Css160(0x67E8F9, 0x0891B2), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var costura = SL(0.7f);
                            var arcos = Uniao(Mathf.Abs(Bola(x, y, 1.5f, 12, 7.2f)) - costura, Mathf.Abs(Bola(x, y, 22.5f, 12, 7.2f)) - costura);
                            return Menos(Bola(x, y, 12, 12, 9), Uniao(Uniao(Mathf.Abs(x) - costura, Mathf.Abs(y) - costura), arcos));
                        }, branco, true),
                    });
                case "pet":
                    // A pata: a almofada grande (três círculos juntos) e os quatro dedos, no laranja do Pet Shop.
                    return (Css160(0xFED7AA, 0xEA580C), new[]
                    {
                        new Camada((x, y) =>
                        {
                            var almofada = Uniao(Uniao(Bola(x, y, 12, 15.5f, 4.2f), Bola(x, y, 9.2f, 17.2f, 2.9f)), Bola(x, y, 14.8f, 17.2f, 2.9f));
                            var dedos = Uniao(Uniao(Bola(x, y, 5.6f, 10.2f, 2.1f), Bola(x, y, 9.3f, 6.4f, 2.2f)), Uniao(Bola(x, y, 14.7f, 6.4f, 2.2f), Bola(x, y, 18.4f, 10.2f, 2.1f)));
                            return Uniao(almofada, dedos);
                        }, branco, true),
                    });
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
                "carrinho" => (x, y) => Uniao(Uniao(Segmento(x, y, -0.75f, 0.55f, -0.5f, 0.55f, 0.09f), Segmento(x, y, -0.5f, 0.55f, -0.3f, -0.2f, 0.09f)),
                    Uniao(Menos(CaixaRedonda(x, y, 0.15f, 0.12f, 0.5f, 0.3f, 0.06f), CaixaRedonda(x, y, 0.15f, 0.12f, 0.36f, 0.16f, 0.03f)),
                        Uniao(Circulo(x, y, -0.18f, -0.52f, 0.13f), Circulo(x, y, 0.5f, -0.52f, 0.13f)))),
                "pessoa" => (x, y) => Uniao(Circulo(x, y, 0, 0.66f, 0.2f), Uniao(CaixaRedonda(x, y, 0, 0.12f, 0.3f, 0.3f, 0.12f),
                    Uniao(CaixaRedonda(x, y, -0.13f, -0.5f, 0.1f, 0.38f, 0.08f), CaixaRedonda(x, y, 0.13f, -0.5f, 0.1f, 0.38f, 0.08f)))),
                "camadas" => (x, y) => Uniao(Mathf.Abs(Losango(x, y + 0.35f)) - 0.07f, Losango(x, y - 0.12f)),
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

        /// <summary>O losango achatado das camadas (meia largura 0,75, meia altura 0,38).</summary>
        static float Losango(float x, float y) => (Mathf.Abs(x) / 0.75f + Mathf.Abs(y) / 0.38f - 1) * 0.33f;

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
            var anel = Mathf.Abs(Circulo(x, y, 0.02f, 0.03f, 0.54f)) - 0.095f;
            // O rabinho: um triângulo embaixo à esquerda, colado no anel (o miolo do balão fica vazado).
            var rabo = Menos(Triangulo(x, y, -0.5f, -0.18f, -0.18f, -0.5f, -0.62f, -0.62f), Circulo(x, y, 0.02f, 0.03f, 0.445f));
            var balao = Uniao(anel, rabo);
            var fone = Uniao(Uniao(Segmento(x, y, -0.2f, 0.2f, -0.1f, -0.04f, 0.1f), Segmento(x, y, -0.1f, -0.04f, 0.16f, -0.2f, 0.1f)),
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
                    // A borda escura do celular.js: gradiente de 145° (#5a5f67 → #1d2024 → #44484f).
                    var t = Mathf.Clamp01((px / w + (1 - py / h)) / 2);
                    c = t < 0.4f ? Color.Lerp(Hex(0x5A5F67), Hex(0x1D2024), t / 0.4f) : Color.Lerp(Hex(0x1D2024), Hex(0x44484F), (t - 0.4f) / 0.6f);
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

        static readonly Dictionary<string, Texture2D> aneis = new Dictionary<string, Texture2D>();

        /// <summary>Um contorno arredondado sem fundo (9-slice): o foco do celular na mão.</summary>
        public static GUIStyle Anel(int raio, int linha, Color cor)
        {
            var chave = $"{raio}/{linha}/{cor}";
            if (!aneis.TryGetValue(chave, out var t) || !t)
            {
                var n = raio * 2 + 2;
                aneis[chave] = t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var d = CaixaRedonda(x + 0.5f, y + 0.5f, n / 2f, n / 2f, n / 2f, n / 2f, raio);
                    var c = cor;
                    c.a *= Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + linha + 0.5f);
                    t.SetPixel(x, y, c);
                }
                t.Apply();
            }
            return new GUIStyle { normal = { background = t }, border = new RectOffset(raio, raio, raio, raio) };
        }

        /// <summary>
        /// Como a Fatia, mas só com os cantos da direita arredondados: a aba que encosta no painel (ou na borda da tela)
        /// pelo lado esquerdo, reto, sem sobrepor nada.
        /// </summary>
        public static GUIStyle FatiaDireita(int raio, Color cor)
        {
            var chave = $"fd:{raio}:{cor}";
            if (!cache.TryGetValue(chave, out var t))
            {
                var lado = raio * 2 + 2;
                // A caixa passa da borda esquerda da textura: os cantos da esquerda ficam de fora (retos).
                t = DesenharPx(lado, lado, (px, py) =>
                {
                    var d = CaixaRedonda(px, py, lado / 2f - raio, lado / 2f, lado / 2f + raio, lado / 2f, raio);
                    var c = cor;
                    c.a *= Mathf.Clamp01(0.5f - d);
                    return c;
                });
                cache[chave] = t;
            }
            return new GUIStyle { normal = { background = t }, border = new RectOffset(1, raio, raio, raio) };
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
            (0.15f, 1.0f, 0.6f, Hex(0xFF8A5C)), (1.0f, 0.6f, 0.62f, Hex(0x7C4DFF)), (0.0f, 0.0f, 0.65f, Hex(0x00A6FF)),
        };

        /// <summary>O papel de parede no ponto (u, v de 0 a 1): gradiente escuro com manchas suaves (o estilo do iOS recente).</summary>
        static Color PapelEm(float u, float v)
        {
            var c = Hex(0x1B1440);
            foreach (var (mx, my, r, cor) in Manchas)
            {
                var d = Mathf.Sqrt((u - mx) * (u - mx) + (v - my) * (v - my) * 0.25f);
                c = Color.Lerp(c, cor, Mathf.Clamp01(1 - d / r) * 0.95f);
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
            // Com mipmaps e filtro trilinear: o ícone de 192 px aparece com uns 45 px no celular, e sem mipmap a redução
            // granulava a borda e os detalhes (os ícones ficavam ilegíveis).
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }
    }
}
