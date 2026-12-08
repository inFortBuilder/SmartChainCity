// A rua do street view, portada do mapa web para C#, com os mesmos números e o mesmo resultado:
// - Grade (buildSidewalkGrid, streetview.js): uma grade de 0,5 m em volta do avatar. Marca a rua (1) e a calçada
//   (2), a faixa de 3 m ao lado do asfalto. A distância até a rua é euclidiana, medida até a beira achada por
//   bissecção, e a borda de fora fica paralela à rua.
// - Malha (sidewalkMesh): marching squares preenchido. A borda corta cada aresta no lugar certo: na beira do
//   asfalto, por bissecção (a borda segue a rua, reta na reta e curva na curva); na borda de fora, pela
//   distância. Do lado da rua vão a face do meio-fio, a faixa de 15 cm de concreto no alto e a sarjeta de 35 cm.
// - Faixas de pedestre (findCrosswalks, faixas.js): atravessa a rua do meio-fio; onde a largura salta 1,7 vez ao
//   longo dela, começa o cruzamento, e a faixa vai 3 m antes.
// - Postes e árvores (placeFurniture, mobiliario.js): um poste a cada ~24 m de meio-fio e uma árvore a cada
//   ~11 m, pelo mesmo sorteio fixo por posição (cellHash).
//
// Tudo roda nas coordenadas do Three.js (x, z), as dos dados da cidade. Quem desenha no Unity troca o sinal do x
// e inverte a ordem dos triângulos (o espelho do x vira a face).
using System;
using System.Collections.Generic;

namespace SmartChainCity.Cidade
{
    public static class Calcada
    {
        // PREMISSAS (SIDEWALK do streetview.js, com o raio maior no Unity): 3 m de calçada, meio-fio de 15 cm, grade de 0,5 m
        // em 90 m de raio (a web usa 40 m; no Unity a calçada, as árvores e os postes vão mais longe, para dar profundidade),
        // refeita a cada 30 m; guia de 15 cm e sarjeta de 35 cm.
        public const float Largura = 3f, MeioFio = 0.15f, Celula = 0.5f, Raio = 90f, RefazA = 30f, Guia = 0.15f, Sarjeta = 0.35f;

        public sealed class Grade
        {
            public int n;
            public float x0, z0, cell, cx, cz, maxCells;
            public byte[] kind; // 0 fora, 1 rua, 2 calçada, 3 calçada ocupada (poste, árvore)
            public float[] dist;
            public byte[] blk;
            public int calcada;

            public int At(float x, float z)
            {
                var c = (int)Math.Floor((x - x0) / cell);
                var r = (int)Math.Floor((z - z0) / cell);
                return c < 0 || r < 0 || c >= n || r >= n ? -1 : kind[r * n + c];
            }
        }

        public static Grade MontarGrade(Func<float, float, bool> isRoad, float cx, float cz, Func<float, float, bool> blocked)
        {
            Grade g = null;
            foreach (var passo in MontarGradeEmPassos(isRoad, cx, cz, blocked, 0)) g = passo ?? g;
            return g;
        }

        /// <summary>
        /// A mesma grade, devolvida aos pedaços para quem não tem thread de fundo (o build Web): devolve null depois de
        /// cada bloco de linhas (0 = sem pausas) e a grade pronta no fim.
        /// </summary>
        public static IEnumerable<Grade> MontarGradeEmPassos(Func<float, float, bool> isRoad, float cx, float cz, Func<float, float, bool> blocked, int linhas)
        {
            bool Pausa(int r) => linhas > 0 && r % linhas == linhas - 1;
            var n = (int)Math.Ceiling(Raio * 2 / Celula);
            // Alinhada a múltiplos da célula no mundo: refazer em outro centro dá as mesmas células (e o mesmo sorteio).
            var x0 = (float)Math.Floor((cx - n * Celula / 2) / Celula) * Celula;
            var z0 = (float)Math.Floor((cz - n * Celula / 2) / Celula) * Celula;
            var kind = new byte[n * n];
            var dist = new float[n * n];
            for (var i = 0; i < dist.Length; i++) dist[i] = float.PositiveInfinity;
            for (var r = 0; r < n; r++)
            {
                for (var c = 0; c < n; c++)
                if (isRoad(x0 + (c + 0.5f) * Celula, z0 + (r + 0.5f) * Celula))
                {
                    kind[r * n + c] = 1;
                    dist[r * n + c] = 0;
                }
                if (Pausa(r)) yield return null;
            }
            var sx = new float[n * n];
            var sz = new float[n * n];
            for (var i = 0; i < sx.Length; i++) sx[i] = sz[i] = float.NaN;
            int[] dcs = { 1, -1, 0, 0 }, drs = { 0, 0, 1, -1 };
            for (var r = 0; r < n; r++)
            {
                if (Pausa(r)) yield return null;
                for (var c = 0; c < n; c++)
                {
                    var k = r * n + c;
                    if (kind[k] == 1) continue;
                    for (var q = 0; q < 4; q++)
                    {
                        int dc = dcs[q], dr = drs[q], cc = c + dc, rr = r + dr;
                        if (cc < 0 || rr < 0 || cc >= n || rr >= n || kind[rr * n + cc] != 1) continue;
                        // Bissecção do centro desta célula (fora) até o da vizinha (rua).
                        float lo = 0, hi = 1;
                        for (var i = 0; i < 6; i++)
                        {
                            var m = (lo + hi) / 2;
                            if (isRoad(x0 + (c + 0.5f + dc * m) * Celula, z0 + (r + 0.5f + dr * m) * Celula)) hi = m;
                            else lo = m;
                        }
                        var t = (lo + hi) / 2;
                        if (t < dist[k])
                        {
                            dist[k] = t;
                            sx[k] = c + dc * t;
                            sz[k] = r + dr * t;
                        }
                    }
                }
            }
            // Só a faixa da calçada (3 m) e a beira dela usam a distância: depois de 5 m a vizinha não espalha mais.
            // Dentro do corte o resultado é o mesmo; fora, a célula fica com infinito e não vira calçada nem árvore.
            const float corte = Largura / Celula + 4;
            void Relax(int k, int j)
            {
                if (float.IsNaN(sx[j]) || kind[k] == 1 || dist[j] > corte) return;
                var d = (float)Math.Sqrt(Sq(k % n - sx[j]) + Sq(k / n - sz[j]));
                if (d < dist[k])
                {
                    dist[k] = d;
                    sx[k] = sx[j];
                    sz[k] = sz[j];
                }
            }
            for (var r = 0; r < n; r++)
            {
                for (var c = 0; c < n; c++)
                {
                    var k = r * n + c;
                    if (c > 0) Relax(k, k - 1);
                    if (r > 0)
                    {
                        Relax(k, k - n);
                        if (c > 0) Relax(k, k - n - 1);
                        if (c < n - 1) Relax(k, k - n + 1);
                    }
                }
                for (var c = n - 2; c >= 0; c--) Relax(r * n + c, r * n + c + 1);
                if (Pausa(r)) yield return null;
            }
            for (var r = n - 1; r >= 0; r--)
            {
                for (var c = n - 1; c >= 0; c--)
                {
                    var k = r * n + c;
                    if (c < n - 1) Relax(k, k + 1);
                    if (r < n - 1)
                    {
                        Relax(k, k + n);
                        if (c < n - 1) Relax(k, k + n + 1);
                        if (c > 0) Relax(k, k + n - 1);
                    }
                }
                for (var c = 1; c < n; c++) Relax(r * n + c, r * n + c - 1);
                if (Pausa(n - 1 - r)) yield return null;
            }
            var maxCells = Largura / Celula;
            var blk = new byte[n * n];
            var calcada = 0;
            for (var r = 0; r < n; r++)
            {
                if (Pausa(r)) yield return null;
                for (var c = 0; c < n; c++)
                {
                    var k = r * n + c;
                    if (kind[k] != 0 || dist[k] > maxCells) continue;
                    if (blocked != null && blocked(x0 + (c + 0.5f) * Celula, z0 + (r + 0.5f) * Celula))
                    {
                        blk[k] = 1;
                        continue;
                    }
                    kind[k] = 2;
                    calcada++;
                }
            }
            yield return new Grade { n = n, x0 = x0, z0 = z0, cell = Celula, cx = cx, cz = cz, kind = kind, dist = dist, blk = blk, maxCells = maxCells, calcada = calcada };
        }

        static float Sq(float v) => v * v;

        // ------------------------------------------------------------ malha (marching squares)

        static readonly int[][] MsFill =
        {
            new int[0], new[] { 0, 4, 7 }, new[] { 4, 1, 5 }, new[] { 0, 1, 5, 7 }, new[] { 5, 2, 6 }, new[] { 0, 4, 5, 2, 6, 7 }, new[] { 4, 1, 2, 6 }, new[] { 0, 1, 2, 6, 7 },
            new[] { 6, 3, 7 }, new[] { 0, 4, 6, 3 }, new[] { 4, 1, 5, 6, 3, 7 }, new[] { 0, 1, 5, 6, 3 }, new[] { 5, 2, 3, 7 }, new[] { 0, 4, 5, 2, 3 }, new[] { 4, 1, 2, 3, 7 }, new[] { 0, 1, 2, 3 },
        };

        static readonly int[][] MsEdge =
        {
            new int[0], new[] { 4, 7 }, new[] { 4, 5 }, new[] { 5, 7 }, new[] { 5, 6 }, new[] { 4, 5, 6, 7 }, new[] { 4, 6 }, new[] { 6, 7 },
            new[] { 6, 7 }, new[] { 4, 6 }, new[] { 5, 6, 7, 4 }, new[] { 5, 6 }, new[] { 5, 7 }, new[] { 4, 5 }, new[] { 4, 7 }, new int[0],
        };

        /// <summary>Malha sem índice: posição (x, y, z) e normal por vértice, no Three.js. 0 = calçada, 1 = guia e sarjeta.</summary>
        public sealed class Malha
        {
            public readonly List<float> pos0 = new List<float>(), nor0 = new List<float>(), pos1 = new List<float>(), nor1 = new List<float>();
            public int Triangulos => (pos0.Count + pos1.Count) / 9;
        }

        public static Malha MontarMalha(Grade g, float top, float bottom, Func<float, float, bool> isRoad, Func<float, float, bool> blocked)
        {
            int n = g.n;
            var cell = g.cell;
            var T = g.maxCells;
            var kind = g.kind;
            var dist = g.dist;
            var blk = g.blk;
            var m = new Malha();
            var px = new double[8];
            var pz = new double[8];
            var road = new byte[8];
            var K = new int[4];
            int[] eu = { 0, 1, 2, 3 }, ev = { 1, 2, 3, 0 };
            bool Filled(int k) => kind[k] >= 2;

            double Bisect(Func<float, float, bool> inside, double ax, double az, double bx, double bz)
            {
                double lo = 0, hi = 1;
                for (var i = 0; i < 7; i++)
                {
                    var mm = (lo + hi) / 2;
                    if (inside((float)(ax + (bx - ax) * mm), (float)(az + (bz - az) * mm))) hi = mm;
                    else lo = mm;
                }
                return (lo + hi) / 2;
            }

            void Tri(List<float> pos, List<float> nor, double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz)
            {
                // Virado para cima no Three.js (anti-horário visto de cima).
                if ((bx - ax) * (cz - az) - (bz - az) * (cx - ax) > 0)
                {
                    (bx, cx) = (cx, bx);
                    (by, cy) = (cy, by);
                    (bz, cz) = (cz, bz);
                }
                pos.Add((float)ax); pos.Add((float)ay); pos.Add((float)az);
                pos.Add((float)bx); pos.Add((float)by); pos.Add((float)bz);
                pos.Add((float)cx); pos.Add((float)cy); pos.Add((float)cz);
                for (var i = 0; i < 3; i++) { nor.Add(0); nor.Add(1); nor.Add(0); }
            }

            (double, double) Wall(List<float> pos, List<float> nor, double ax, double az, double bx, double bz, double y0, double y1)
            {
                double dx = bx - ax, dz = bz - az;
                var len = Math.Sqrt(dx * dx + dz * dz);
                if (len == 0) len = 1;
                double nx = dz / len, nz = -dx / len;
                double[] v = { ax, y1, az, bx, y1, bz, bx, y0, bz, ax, y1, az, bx, y0, bz, ax, y0, az };
                for (var i = 0; i < 18; i += 3)
                {
                    pos.Add((float)v[i]); pos.Add((float)v[i + 1]); pos.Add((float)v[i + 2]);
                    nor.Add((float)nx); nor.Add(0); nor.Add((float)nz);
                }
                return (nx, nz);
            }

            for (var r = 0; r < n - 1; r++)
            for (var c = 0; c < n - 1; c++)
            {
                K[0] = r * n + c; K[1] = r * n + c + 1; K[2] = (r + 1) * n + c + 1; K[3] = (r + 1) * n + c;
                var code = (Filled(K[0]) ? 1 : 0) | (Filled(K[1]) ? 2 : 0) | (Filled(K[2]) ? 4 : 0) | (Filled(K[3]) ? 8 : 0);
                if (code == 0) continue;
                double xa = g.x0 + (c + 0.5) * cell, xb = xa + cell, za = g.z0 + (r + 0.5) * cell, zb = za + cell;
                px[0] = xa; pz[0] = za; px[1] = xb; pz[1] = za; px[2] = xb; pz[2] = zb; px[3] = xa; pz[3] = zb;
                for (var e = 0; e < 4; e++)
                {
                    int u = eu[e], v = ev[e];
                    bool fu = Filled(K[u]), fv = Filled(K[v]);
                    var tt = 0.5;
                    road[4 + e] = 0;
                    if (fu != fv)
                    {
                        int a = fu ? u : v, b = fu ? v : u; // a: calçada; b: fora
                        var kb = K[b];
                        if (kind[kb] == 1 && isRoad != null)
                        {
                            tt = Bisect(isRoad, px[a], pz[a], px[b], pz[b]);
                            road[4 + e] = 1;
                        }
                        else if (blk[kb] != 0 && blocked != null) tt = Bisect(blocked, px[a], pz[a], px[b], pz[b]);
                        else
                        {
                            double da = dist[K[a]], db = dist[kb];
                            tt = !double.IsInfinity(db) && db > da ? (T - da) / (db - da) : 0.5;
                        }
                        tt = Math.Min(0.98, Math.Max(0.02, tt));
                        if (a == v) tt = 1 - tt;
                    }
                    px[4 + e] = px[u] + (px[v] - px[u]) * tt;
                    pz[4 + e] = pz[u] + (pz[v] - pz[u]) * tt;
                }
                var poly = MsFill[code];
                for (var i = 1; i < poly.Length - 1; i++)
                {
                    int v0 = poly[0], v1 = poly[i + 1], v2 = poly[i];
                    Tri(m.pos0, m.nor0, px[v0], top, pz[v0], px[v1], top, pz[v1], px[v2], top, pz[v2]);
                }
                var edge = MsEdge[code];
                for (var i = 0; i < edge.Length; i += 2)
                {
                    int a = edge[i], b = edge[i + 1];
                    if (road[a] != road[b]) Wall(m.pos1, m.nor1, px[a], pz[a], px[b], pz[b], bottom, top);
                    else if (road[a] != 0)
                    {
                        var (nx, nz) = Wall(m.pos1, m.nor1, px[a], pz[a], px[b], pz[b], bottom, top);
                        // Para fora é para o asfalto.
                        double mx = (px[a] + px[b]) / 2, mz = (pz[a] + pz[b]) / 2;
                        if (!isRoad((float)(mx + nx * 0.1), (float)(mz + nz * 0.1))) { nx = -nx; nz = -nz; }
                        double gg = Guia, s = Sarjeta, yt = top + 0.003, ys = bottom + 0.045;
                        // A faixa de concreto no alto (do lado da calçada) e a sarjeta (no asfalto).
                        Tri(m.pos1, m.nor1, px[a], yt, pz[a], px[b] - nx * gg, yt, pz[b] - nz * gg, px[b], yt, pz[b]);
                        Tri(m.pos1, m.nor1, px[a], yt, pz[a], px[a] - nx * gg, yt, pz[a] - nz * gg, px[b] - nx * gg, yt, pz[b] - nz * gg);
                        Tri(m.pos1, m.nor1, px[a], ys, pz[a], px[b], ys, pz[b], px[b] + nx * s, ys, pz[b] + nz * s);
                        Tri(m.pos1, m.nor1, px[a], ys, pz[a], px[b] + nx * s, ys, pz[b] + nz * s, px[a] + nx * s, ys, pz[a] + nz * s);
                    }
                    else Wall(m.pos0, m.nor0, px[a], pz[a], px[b], pz[b], bottom, top);
                }
            }
            return m;
        }

        // ------------------------------------------------------------ faixas de pedestre

        // PREMISSAS (CROSSWALK do faixas.js): faixa de 3 m, listras de 0,5 m a cada 1 m, rua de 4 a 20 m, salto de
        // 1,7 vez na largura, 16 m à frente e a faixa 3 m antes do cruzamento.
        public const float FaixaFundo = 3f, Listra = 0.5f, Vao = 0.5f, RuaMin = 4f, RuaMax = 20f, Salto = 1.7f, Frente = 16f, Recuo = 3f, Teto = 40f;

        public struct Faixa
        {
            public float x, z, ux, uz, largura;
        }

        public static List<Faixa> AcharFaixas(Grade g)
        {
            int n = g.n;
            var cell = g.cell;
            var step = cell / 2;
            var kind = g.kind;
            float? Run(float x, float z, float ux, float uz)
            {
                for (float d = 0; d <= Teto; d += step)
                {
                    var k = g.At(x + ux * d, z + uz * d);
                    if (k == -1) return d >= RuaMax ? Teto : (float?)null;
                    if (k != 1) return d;
                }
                return Teto;
            }
            (float w, float shift)? Width(float x, float z, float ux, float uz)
            {
                if (g.At(x, z) != 1) return null;
                var a = Run(x, z, ux, uz);
                var b = Run(x, z, -ux, -uz);
                if (a == null || b == null) return null;
                return (a.Value + b.Value, (a.Value - b.Value) / 2);
            }
            int[] dcs = { 1, -1, 0, 0, 1, 1, -1, -1 }, drs = { 0, 0, 1, -1, 1, -1, 1, -1 };
            var seen = new HashSet<long>();
            var found = new List<Faixa>();
            for (var r = 1; r < n - 1; r++)
            for (var c = 1; c < n - 1; c++)
            {
                if (kind[r * n + c] < 2) continue;
                float dx = 0, dz = 0;
                for (var q = 0; q < 8; q++)
                    if (kind[(r + drs[q]) * n + c + dcs[q]] == 1) { dx += dcs[q]; dz += drs[q]; }
                if (dx == 0 && dz == 0) continue;
                float x = g.x0 + (c + 0.5f) * cell, z = g.z0 + (r + 0.5f) * cell;
                var key = ((long)Math.Floor(x / 3) << 32) ^ (uint)(int)Math.Floor(z / 3);
                if (!seen.Add(key)) continue;
                var len = (float)Math.Sqrt(dx * dx + dz * dz);
                float ux = dx / len, uz = dz / len;
                float sx = x + ux * cell, sz = z + uz * cell;
                var across = Run(sx, sz, ux, uz);
                if (across == null || across < RuaMin || across > RuaMax) continue;
                if (g.At(sx + ux * (across.Value + step), sz + uz * (across.Value + step)) < 2) continue;
                float mx = sx + ux * (across.Value / 2), mz = sz + uz * (across.Value / 2);
                var w0 = Width(mx, mz, ux, uz);
                if (w0 == null) continue;
                float ax = -uz, az = ux;
                foreach (var sgn in new[] { 1, -1 })
                {
                    float? junction = null;
                    for (var s = 1f; s <= Frente; s += 0.5f)
                    {
                        var w = Width(mx + ax * s * sgn, mz + az * s * sgn, ux, uz);
                        if (w == null) break;
                        if (w.Value.w > w0.Value.w * Salto) { junction = s; break; }
                    }
                    if (junction == null || junction.Value - Recuo < 0.5f) continue;
                    float behind = 0;
                    for (var s = 0.5f; s <= 8; s += 0.5f)
                    {
                        var w = Width(mx - ax * s * sgn, mz - az * s * sgn, ux, uz);
                        if (w == null || w.Value.w > w0.Value.w * 1.25f || w.Value.w < w0.Value.w * 0.75f) break;
                        behind = s;
                    }
                    if (behind < 8) continue;
                    var ss = junction.Value - Recuo;
                    float fx = mx + ax * ss * sgn, fz = mz + az * ss * sgn;
                    var wf = Width(fx, fz, ux, uz);
                    if (wf == null || wf.Value.w > RuaMax) continue;
                    fx += ux * wf.Value.shift;
                    fz += uz * wf.Value.shift;
                    var same = false;
                    foreach (var f in found)
                        if (Math.Sqrt(Sq(f.x - fx) + Sq(f.z - fz)) < 6 && Math.Abs(f.ux * ux + f.uz * uz) > Math.Cos(Math.PI / 6)) { same = true; break; }
                    if (!same) found.Add(new Faixa { x = fx, z = fz, ux = ux, uz = uz, largura = wf.Value.w });
                }
            }
            return found;
        }

        // ------------------------------------------------------------ postes e árvores

        // PREMISSAS (FURNITURE do mobiliario.js): poste a cada 24 m, árvore a cada 11 m e a 2 m ou mais do meio-fio.
        public const float PosteCada = 24f, ArvoreCada = 11f, ArvoreLonge = 2f, AlturaPoste = 6f, Braco = 1.6f;

        public struct Peca
        {
            public float x, z, h, rumo, escala;
            public int k;
        }

        /// <summary>O sorteio fixo de 0 a 1 por célula inteira do mundo (cellHash do mobiliario.js).</summary>
        public static double CellHash(int ix, int iz)
        {
            var h = (uint)(ix * 73856093) ^ (uint)(iz * 19349663);
            h = (uint)((h ^ (h >> 13)) * 1274126177u);
            return (h ^ (h >> 16)) / 4294967296.0;
        }

        public static (List<Peca> postes, List<Peca> arvores) PorMobiliario(Grade g)
        {
            int n = g.n;
            var cell = g.cell;
            var postes = new Dictionary<long, Peca>();
            var arvores = new Dictionary<long, Peca>();
            var ordemP = new List<long>();
            var ordemA = new List<long>();
            int[] dcs = { 1, -1, 0, 0, 1, 1, -1, -1 }, drs = { 0, 0, 1, -1, 1, -1, 1, -1 };
            for (var r = 1; r < n - 1; r++)
            for (var c = 1; c < n - 1; c++)
            {
                var k = r * n + c;
                if (g.kind[k] != 2) continue;
                float x = g.x0 + (c + 0.5f) * cell, z = g.z0 + (r + 0.5f) * cell;
                // Math.round do JavaScript: o meio arredonda para cima (também nos negativos).
                int wx = (int)Math.Floor(x / cell + 0.5f), wz = (int)Math.Floor(z / cell + 0.5f);
                float? toRoad = null;
                for (var q = 0; q < 8; q++)
                    if (g.kind[(r + drs[q]) * n + c + dcs[q]] == 1) { toRoad = (float)Math.Atan2(dcs[q], drs[q]); break; }
                if (toRoad != null)
                {
                    var key = ((long)Math.Floor(x / PosteCada) << 32) ^ (uint)(int)Math.Floor(z / PosteCada);
                    var h = (float)CellHash(wx, wz);
                    if (!postes.TryGetValue(key, out var cur)) ordemP.Add(key);
                    if (!postes.ContainsKey(key) || h < cur.h) postes[key] = new Peca { x = x, z = z, h = h, rumo = toRoad.Value, k = k, escala = 1 };
                    continue;
                }
                if (g.dist[k] * cell >= ArvoreLonge)
                {
                    var key = ((long)Math.Floor(x / ArvoreCada) << 32) ^ (uint)(int)Math.Floor(z / ArvoreCada);
                    var h = (float)CellHash(wx + 7919, wz - 104729);
                    if (!arvores.TryGetValue(key, out var cur)) ordemA.Add(key);
                    if (!arvores.ContainsKey(key) || h < cur.h)
                        arvores[key] = new Peca { x = x, z = z, h = h, k = k, escala = 0.85f + (float)CellHash(wz, wx) * 0.35f };
                }
            }
            var lp = new List<Peca>();
            foreach (var k in ordemP) lp.Add(postes[k]);
            var la = new List<Peca>();
            foreach (var k in ordemA) la.Add(arvores[k]);
            return (lp, la);
        }
    }
}
