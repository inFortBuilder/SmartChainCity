// As faixas de trânsito a partir do grafo das ruas, como o vias.js do mapa web (porte para C#, com os mesmos números):
// - cada trecho vira duas faixas, uma em cada sentido, à direita de quem anda (mão direita): a 1/4 da largura da linha
//   do meio (mín. 1,6 m);
// - as faixas param antes do cruzamento (0,6 vez a rua mais larga dele), e o carro passa numa curva (Bézier
//   quadrática) até a faixa nova: reto pesa 3, virar pesa 1; voltar pelo mesmo trecho só no fim de rua;
// - a distância é o IDM: 2,5 m de folga, 1,2 s de tempo de seguimento, 2 m/s² de aceleração e 3 m/s² de freio
//   confortável (até 9 m/s² no aperto);
// - no fim de rua com rotatória (rotatorias.json), a faixa para na borda do anel e a volta é pelo anel, com a ilha à
//   esquerda do motorista (o ringConnector do vias.js), em vez da curva reta que cortava a ilha.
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

        /// <summary>As rotatórias dos finais de rua (Three.js): centro, raio do anel (R) e da ilha (r).</summary>
        public static IReadOnlyList<(float x, float z, float R, float r)> Aneis;
        static readonly Dictionary<int, int> anelDoNo = new Dictionary<int, int>(); // nó → índice em Aneis (−1: sem)
        static int aneisNoCache = -1;

        /// <summary>A rotatória do fim de rua `no` (a até R + 4 m do nó, como no ruas-grafo.js), ou null.</summary>
        public static (float x, float z, float R, float r)? AnelDo(GrafoRuas g, int no)
        {
            if (Aneis == null || Aneis.Count == 0 || g.GrauDo(no) != 1) return null;
            if (!anelDoNo.TryGetValue(no, out var k))
            {
                k = -1;
                var n = g.No(no);
                for (var i = 0; i < Aneis.Count; i++)
                    if (Vector2.Distance(new Vector2(Aneis[i].x, Aneis[i].z), n) <= Aneis[i].R + 4) { k = i; break; }
                anelDoNo[no] = k;
            }
            return k >= 0 ? Aneis[k] : ((float, float, float, float)?)null;
        }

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
            // Fim de rua com rotatória: a faixa para na borda do anel (o resto é a volta na ilha).
            var anel = AnelDo(g, no);
            if (anel.HasValue) return Mathf.Max(0, anel.Value.R - Vector2.Distance(g.No(no), new Vector2(anel.Value.x, anel.Value.z)));
            if (g.GrauDo(no) < 3) return 0;
            var w = 0;
            foreach (var t in g.TrechosDo(no)) w = Mathf.Max(w, g.Largura(t));
            return Junction * w;
        }

        /// <summary>A faixa do trecho no sentido de a para b (`ida`) ou de b para a; null se o trecho for curto demais.</summary>
        public static Faixa FaixaDe(GrafoRuas g, int trecho, bool ida)
        {
            // As faixas dependem das rotatórias (o corte no anel): refaz se a lista mudou (ela chega depois do grafo).
            var na = Aneis?.Count ?? 0;
            if (grafoDoCache != g || aneisNoCache != na) { cache.Clear(); anelDoNo.Clear(); grafoDoCache = g; aneisNoCache = na; }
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

        /// <summary>
        /// A volta na rotatória de um fim de rua (o ringConnector do vias.js): do fim de `a` ao começo de `b` (a mesma rua,
        /// no outro sentido), pelo meio do anel (entre a ilha e a borda), com a ilha à esquerda do motorista. O raio vai
        /// do da chegada até o do meio do anel nos primeiros 40° e volta ao da saída nos últimos 40°, sem degrau.
        /// </summary>
        public static List<Vector2> ConectorAnel(Faixa a, Faixa b, (float x, float z, float R, float r) anel, float passo = 1.5f)
        {
            var p0 = Along(a.pts, a.comprimento).p;
            var p2 = Along(b.pts, 0).p;
            var c = new Vector2(anel.x, anel.z);
            var rc = (anel.r + anel.R) / 2;
            float Ang(Vector2 q) => Mathf.Atan2(q.y - c.y, q.x - c.x);
            float f0 = Ang(p0), f2 = Ang(p2);
            float r0 = Vector2.Distance(p0, c), r2 = Vector2.Distance(p2, c);
            // Ilha à esquerda: o ângulo (em x, z) diminui. A volta vai de f0 até f2 nesse sentido.
            var volta = ((f0 - f2) % (2 * Mathf.PI) + 2 * Mathf.PI) % (2 * Mathf.PI);
            if (volta < 0.3f) volta += 2 * Mathf.PI;
            var n = Mathf.Max(8, Mathf.CeilToInt(volta * rc / passo));
            var mistura = 40 * Mathf.Deg2Rad;
            var pts = new List<Vector2>(n + 1) { p0 };
            for (var k = 1; k < n; k++)
            {
                var s = volta * k / n;
                var f = f0 - s;
                var raio = s < mistura ? r0 + (rc - r0) * (s / mistura) : volta - s < mistura ? r2 + (rc - r2) * ((volta - s) / mistura) : rc;
                pts.Add(c + new Vector2(Mathf.Cos(f), Mathf.Sin(f)) * raio);
            }
            pts.Add(p2);
            return pts;
        }

        /// <summary>A curva de `a` para `b`: pelo anel na volta de um fim de rua com rotatória; senão, a Bézier.</summary>
        public static List<Vector2> Conector(GrafoRuas g, Faixa a, Faixa b)
        {
            if (a.trecho == b.trecho)
            {
                var anel = AnelDo(g, a.para);
                if (anel.HasValue) return ConectorAnel(a, b, anel.Value);
            }
            return Conector(a, b);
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
