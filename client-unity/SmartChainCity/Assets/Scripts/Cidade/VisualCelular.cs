// As texturas do celular no estilo dos iPhones recentes, desenhadas aqui (sem arquivo e sem marca de ninguém): o ícone
// em "squircle" (superelipse, a forma dos ícones do iOS) com gradiente e o símbolo branco, a moldura de titânio com
// cantos bem redondos, a Dynamic Island, o papel de parede com manchas suaves, os cartões arredondados e os símbolos da
// barra de status. O ícone das Conversas imita o de um mensageiro verde (balão com o fone, o mesmo desenho do mapa web),
// sem ser o logotipo de verdade.
//
// Cada forma é uma função de distância (SDF) avaliada por pixel, com 4 amostras por pixel (borda suave).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public static class VisualCelular
    {
        const int Lado = 128;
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

        /// <summary>O ícone do app no estilo do iOS (128 px): squircle com gradiente e o símbolo branco.</summary>
        public static Texture2D Icone(string id)
        {
            if (cache.TryGetValue("i:" + id, out var t)) return t;
            var (cima, baixo) = id switch
            {
                "carteira" => (Hex(0x34C759), Hex(0x1E8E3E)),
                "status" => (Hex(0xFF6B81), Hex(0xFF2D55)),
                "cidade" => (Hex(0x5AC8FA), Hex(0x007AFF)),
                "carro" => (Hex(0xFF9F0A), Hex(0xFF3B30)),
                "ewgo" => (Hex(0x3A3A3C), Hex(0x111113)),
                "conversas" => (Hex(0x5DE07C), Hex(0x1DAA4F)),
                "mapas" => (Hex(0xFFFFFF), Hex(0xE6EEF5)),
                _ => (Color.gray, Color.gray),
            };
            Func<float, float, float> simbolo = id switch
            {
                "carteira" => (x, y) => Uniao(Menos(CaixaRedonda(x, y, 0, -0.06f, 0.5f, 0.34f, 0.1f), CaixaRedonda(x, y, 0.4f, -0.06f, 0.2f, 0.11f, 0.06f)),
                    Uniao(CaixaRedonda(x, y, -0.06f, 0.33f, 0.4f, 0.06f, 0.04f), Circulo(x, y, 0.4f, -0.06f, 0.05f))),
                "status" => (x, y) => Coracao(x, y + 0.05f, 0.55f),
                "cidade" => (x, y) => Uniao(Uniao(CaixaRedonda(x, y, -0.32f, -0.12f, 0.17f, 0.4f, 0.03f), CaixaRedonda(x, y, 0.02f, 0.02f, 0.17f, 0.54f, 0.03f)), CaixaRedonda(x, y, 0.34f, -0.22f, 0.15f, 0.3f, 0.03f)),
                "carro" => (x, y) => Uniao(Uniao(CaixaRedonda(x, y, 0, -0.08f, 0.58f, 0.17f, 0.1f), CaixaRedonda(x, y, -0.04f, 0.16f, 0.32f, 0.14f, 0.1f)), Uniao(Circulo(x, y, -0.34f, -0.28f, 0.13f), Circulo(x, y, 0.34f, -0.28f, 0.13f))),
                "ewgo" => (x, y) => Uniao(Uniao(CaixaRedonda(x, y, -0.18f, 0, 0.08f, 0.45f, 0.03f), CaixaRedonda(x, y, 0.06f, 0.37f, 0.3f, 0.08f, 0.03f)), Uniao(CaixaRedonda(x, y, 0.02f, 0, 0.26f, 0.08f, 0.03f), CaixaRedonda(x, y, 0.06f, -0.37f, 0.3f, 0.08f, 0.03f))),
                "conversas" => Mensageiro,
                "mapas" => (x, y) => Menos(Uniao(Circulo(x, y, 0, 0.12f, 0.34f), Segmento(x, y, 0, 0.12f, 0, -0.5f, 0.12f)), Circulo(x, y, 0, 0.12f, 0.13f)),
                _ => (x, y) => 1,
            };
            // Nos Mapas, o símbolo é vermelho (o pino) num mapa claro; nos outros, branco.
            var corSimbolo = id == "mapas" ? Hex(0xFF3B30) : Color.white;
            t = Desenhar(Lado, Lado, (x, y) =>
            {
                if (!Squircle(x, y)) return Color.clear;
                var fundo = Color.Lerp(baixo, cima, (y + 1) / 2);
                if (id == "mapas")
                {
                    // Ruas do mapa claro: duas linhas largas e uma diagonal.
                    if (Mathf.Abs(y + 0.35f) < 0.06f || Mathf.Abs(x - 0.45f) < 0.05f) fundo = Hex(0xFFD60A);
                    else if (Mathf.Abs(x + y * 0.6f + 0.1f) < 0.04f) fundo = Hex(0xC7D6E3);
                }
                var d = simbolo(x, y);
                var a = Mathf.Clamp01(0.5f - d * Lado / 2);
                return Color.Lerp(fundo, corSimbolo, a);
            });
            cache["i:" + id] = t;
            return t;
        }

        /// <summary>Coração: dois círculos e o bico (a união de um losango).</summary>
        static float Coracao(float x, float y, float s)
        {
            x /= s;
            y /= s;
            var c = Uniao(Circulo(x, y, -0.48f, 0.25f, 0.52f), Circulo(x, y, 0.48f, 0.25f, 0.52f));
            // O bico: |x| + (0.25 - y) * 0.95 ≤ 0.98 abaixo do meio.
            var bico = Mathf.Abs(x) * 1.02f - (y + 0.95f) * 0.98f;
            return Uniao(c, Mathf.Max(bico, y - 0.3f)) * s;
        }

        /// <summary>O balão do mensageiro verde: um anel com o rabinho embaixo à esquerda e o fone dentro.</summary>
        static float Mensageiro(float x, float y)
        {
            var anel = Mathf.Abs(Circulo(x, y, 0.02f, 0.03f, 0.5f)) - 0.065f;
            var rabo = Segmento(x, y, -0.36f, -0.34f, -0.5f, -0.52f, 0.065f);
            var balao = Uniao(anel, rabo);
            // O fone: duas pontas redondas ligadas por um arco (aproximado por segmentos).
            var fone = Uniao(Uniao(Segmento(x, y, -0.2f, 0.18f, -0.08f, -0.06f, 0.075f), Segmento(x, y, -0.08f, -0.06f, 0.16f, -0.2f, 0.075f)),
                Uniao(Circulo(x, y, -0.2f, 0.2f, 0.1f), Circulo(x, y, 0.2f, -0.2f, 0.1f)));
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

        /// <summary>Desenha em coordenadas normalizadas (-1 a 1, y para cima), com 4 amostras por pixel.</summary>
        static Texture2D Desenhar(int w, int h, Func<float, float, Color> cor)
        {
            var px = new Color[w * h];
            for (var j = 0; j < h; j++)
                for (var i = 0; i < w; i++)
                {
                    var soma = Color.clear;
                    for (var s = 0; s < 4; s++)
                    {
                        float x = (i + 0.25f + (s % 2) * 0.5f) / w * 2 - 1, y = (j + 0.25f + (s / 2) * 0.5f) / h * 2 - 1;
                        var c = cor(x, y);
                        soma += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                    }
                    soma /= 4;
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
