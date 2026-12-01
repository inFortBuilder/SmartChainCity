// As faixas de trânsito a partir do grafo das ruas, como o vias.js do mapa web (porte para C#, com os mesmos números):
// - cada trecho vira duas faixas, uma em cada sentido, à direita de quem anda (mão direita): a 1/4 da largura da linha
//   do meio (mín. 1,6 m);
// - as faixas param antes do cruzamento (0,6 vez a rua mais larga dele), e o carro passa numa curva (Bézier
//   quadrática) até a faixa nova: reto pesa 3, virar pesa 1; voltar pelo mesmo trecho só no fim de rua;
// - a distância é o IDM: 2,5 m de folga, 1,2 s de tempo de seguimento, 2 m/s² de aceleração e 3 m/s² de freio
//   confortável (até 9 m/s² no aperto).
// As faixas são feitas sob demanda (trecho e sentido) e guardadas. Tudo nas coordenadas do Three.js.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public static class Vias
    {
        public const float LaneShare = 0.25f, MinLane = 1.6f, Junction = 0.6f, S0 = 2.5f, T = 1.2f, AMax = 2f, B = 3f, HardBrake = 9f, StraightWeight = 3f;

        public sealed class Faixa
        {
            public int trecho, de, para;
            public bool ida; // de a para b
            public float largura, comprimento;
            public List<Vector2> pts;
            public Faixa reverso;
        }

        static readonly Dictionary<long, Faixa> cache = new Dictionary<long, Faixa>();
        static GrafoRuas grafoDoCache;

        static float Comp(List<Vector2> p)
        {
            var s = 0f;
            for (var i = 1; i < p.Count; i++) s += Vector2.Distance(p[i - 1], p[i]);
            return s;
        }

        /// <summary>Ponto e rumo (0 = +z) a `s` metros do começo da linha.</summary>
        public static (Vector2 p, float h) Along(List<Vector2> pts, float s)
        {
            var run = 0f;
            for (var i = 1; i < pts.Count; i++)
            {
                Vector2 a = pts[i - 1], b = pts[i];
                var seg = Vector2.Distance(a, b);
                if (run + seg >= s || i == pts.Count - 1)
                {
                    var t = seg > 0 ? Mathf.Clamp01((s - run) / seg) : 0;
                    return (Vector2.Lerp(a, b, t), Mathf.Atan2(b.x - a.x, b.y - a.y));
                }
                run += seg;
            }
            return (pts[0], 0);
        }

        /// <summary>A linha deslocada `off` m para a direita de quem anda (direita = (−dz, dx) do rumo).</summary>
        static List<Vector2> OffsetRight(List<Vector2> pts, float off)
        {
            var r = new List<Vector2>(pts.Count);
            for (var i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[Mathf.Max(0, i - 1)], b = pts[Mathf.Min(pts.Count - 1, i + 1)];
                var d = b - a;
                var l = d.magnitude;
                if (l == 0) l = 1;
                r.Add(pts[i] + new Vector2(-d.y / l, d.x / l) * off);
            }
            return r;
        }

        /// <summary>Corta `a` m do começo e `b` do fim (vazia se não sobrar 1 m).</summary>
        static List<Vector2> Cut(List<Vector2> pts, float a, float b)
        {
            var total = Comp(pts);
            var r = new List<Vector2>();
            if (total - a - b < 1) return r;
            r.Add(Along(pts, a).p);
            var run = 0f;
            for (var i = 1; i < pts.Count - 1; i++)
            {
                run += Vector2.Distance(pts[i], pts[i - 1]);
                if (run > a && run < total - b) r.Add(pts[i]);
            }
            r.Add(Along(pts, total - b).p);
            return r;
        }

        /// <summary>Quanto o cruzamento ocupa a partir do centro do nó (0 fora de cruzamento).</summary>
        static float Raio(GrafoRuas g, int no)
        {
            if (g.GrauDo(no) < 3) return 0;
            var w = 0;
            foreach (var t in g.TrechosDo(no)) w = Mathf.Max(w, g.Largura(t));
            return Junction * w;
        }

        /// <summary>A faixa do trecho no sentido de a para b (`ida`) ou de b para a; null se o trecho for curto demais.</summary>
        public static Faixa FaixaDe(GrafoRuas g, int trecho, bool ida)
        {
            if (grafoDoCache != g) { cache.Clear(); grafoDoCache = g; }
            var chave = ((long)trecho << 1) | (ida ? 1L : 0L);
            if (cache.TryGetValue(chave, out var f)) return f;
            var pts = g.Pontos(trecho);
            int a = g.PontaA(trecho), b = g.PontaB(trecho);
            var off = Mathf.Max(MinLane, g.Largura(trecho) * LaneShare);
            float ra = Raio(g, a), rb = Raio(g, b);
            var fwd = Cut(OffsetRight(pts, off), ra, rb);
            var rev = new List<Vector2>(pts);
            rev.Reverse();
            var back = Cut(OffsetRight(rev, off), rb, ra);
            Faixa l1 = null, l2 = null;
            if (fwd.Count >= 2 && back.Count >= 2)
            {
                l1 = new Faixa { trecho = trecho, de = a, para = b, ida = true, largura = g.Largura(trecho), pts = fwd, comprimento = Comp(fwd) };
                l2 = new Faixa { trecho = trecho, de = b, para = a, ida = false, largura = g.Largura(trecho), pts = back, comprimento = Comp(back) };
                l1.reverso = l2;
                l2.reverso = l1;
            }
            cache[((long)trecho << 1) | 1L] = l1;
            cache[(long)trecho << 1] = l2;
            return ida ? l1 : l2;
        }

        /// <summary>
        /// A próxima faixa no fim de `lane` (o chooseNext do vias.js): reto pesa 3, virar pesa 1; voltar só no fim de
        /// rua. Devolve a faixa e a manobra ("reto", "direita", "esquerda", "volta"), ou null.
        /// </summary>
        public static (Faixa faixa, string manobra)? Proxima(GrafoRuas g, Faixa lane, System.Random rand)
        {
            var opcoes = new List<(Faixa f, string m, float w)>();
            var fimH = Along(lane.pts, lane.comprimento).h;
            foreach (var t in g.TrechosDo(lane.para))
            {
                if (t == lane.trecho) continue;
                var f = FaixaDe(g, t, g.PontaA(t) == lane.para);
                if (f == null) continue;
                var d = Mathf.DeltaAngle(fimH * Mathf.Rad2Deg, Along(f.pts, 0).h * Mathf.Rad2Deg);
                var m = Mathf.Abs(d) < 36 ? "reto" : d < 0 ? "direita" : "esquerda";
                opcoes.Add((f, m, m == "reto" ? StraightWeight : 1));
            }
            if (opcoes.Count == 0) return lane.reverso != null ? (lane.reverso, "volta") : ((Faixa, string)?)null;
            var total = 0f;
            foreach (var o in opcoes) total += o.w;
            var r = (float)rand.NextDouble() * total;
            foreach (var o in opcoes)
                if ((r -= o.w) <= 0) return (o.f, o.m);
            var u = opcoes[opcoes.Count - 1];
            return (u.f, u.m);
        }

        /// <summary>A curva pelo cruzamento, do fim de `a` ao começo de `b` (Bézier quadrática, como o connector do vias.js).</summary>
        public static List<Vector2> Conector(Faixa a, Faixa b)
        {
            var (p0, h0) = Along(a.pts, a.comprimento);
            var (p2, h2) = Along(b.pts, 0);
            Vector2 d0 = new Vector2(Mathf.Sin(h0), Mathf.Cos(h0)), d2 = new Vector2(Mathf.Sin(h2), Mathf.Cos(h2));
            Vector2? c = null;
            var den = d0.x * d2.y - d0.y * d2.x;
            if (Mathf.Abs(den) > 0.2f)
            {
                var t = ((p2.x - p0.x) * d2.y - (p2.y - p0.y) * d2.x) / den;
                if (t >= 0 && t <= 3 * Vector2.Distance(p0, p2)) c = p0 + d0 * t;
            }
            if (c == null)
            {
                var reach = Mathf.Max(3, Vector2.Distance(p0, p2));
                c = (p0 + p2) / 2 + d0 * reach * 0.6f;
            }
            var pts = new List<Vector2>(12);
            for (var i = 0; i <= 11; i++)
            {
                float t = i / 11f, u = 1 - t;
                pts.Add(u * u * p0 + 2 * u * t * c.Value + t * t * p2);
            }
            return pts;
        }

        public static float Comprimento(List<Vector2> p) => Comp(p);

        /// <summary>Aceleração do IDM (sem obstáculo, gap = infinito).</summary>
        public static float Idm(float v, float v0, float gap, float dv)
        {
            var livre = 1 - Mathf.Pow(v / Mathf.Max(0.1f, v0), 4);
            if (float.IsInfinity(gap)) return AMax * livre;
            var sStar = S0 + Mathf.Max(0, v * T + v * dv / (2 * Mathf.Sqrt(AMax * B)));
            return Mathf.Max(-HardBrake, AMax * (livre - Mathf.Pow(sStar / Mathf.Max(0.1f, gap), 2)));
        }
    }
}
