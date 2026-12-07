// Uma malha montada aos poucos (caixas, cilindros, coroas, discos, bolhas), com normais duras por face e o UV pelo plano
// dominante de cada face. Usada pelo parque (ParqueCidade, ParqueObras) e pelo prédio do Centro Administrativo
// (PredioAdministrativo).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    /// <summary>Acumula triângulos (com normais duras por face) para uma malha só; o UV, se pedido, é o do plano (x, z) / `escalaUV`.</summary>
    sealed class Malha
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<int> t = new List<int>();
        readonly List<Vector2> uv = new List<Vector2>();
        public float escalaUV = 2f;

        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            var k = v.Count;
            v.Add(a);
            v.Add(b);
            v.Add(c);
            // O UV pelo plano dominante da face: o piso pelo (x, z); as paredes pelo lado e pela altura.
            var n = Vector3.Cross(b - a, c - a);
            foreach (var p in new[] { a, b, c })
                uv.Add(Mathf.Abs(n.y) >= Mathf.Max(Mathf.Abs(n.x), Mathf.Abs(n.z)) ? new Vector2(p.x, p.z) / escalaUV
                    : Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector2(p.z, p.y) / escalaUV : new Vector2(p.x, p.y) / escalaUV);
            t.Add(k);
            t.Add(k + 1);
            t.Add(k + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(a, b, c);
            Tri(a, c, d);
        }

        /// <summary>Caixa centrada em `c`, com meio tamanho `h`, girada `rumo` (rad, 0 = +z) no plano.</summary>
        public void Caixa(Vector3 c, Vector3 h, float rumo = 0)
        {
            Vector3 ux = new Vector3(Mathf.Cos(rumo), 0, -Mathf.Sin(rumo)) * h.x, uy = Vector3.up * h.y, uz = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo)) * h.z;
            Vector3 P(int x, int y, int z) => c + ux * x + uy * y + uz * z;
            Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)); // topo
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1)); // fundo
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1)); // +z
            Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1)); // −z
            Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1)); // +x
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1)); // −x
        }

        /// <summary>Cilindro de `a` a `b`, raio `r`, `lados` lados (com as tampas).</summary>
        public void Cilindro(Vector3 a, Vector3 b, float r, int lados = 8)
        {
            var eixo = (b - a).normalized;
            var p = Vector3.Cross(eixo, Mathf.Abs(eixo.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var q = Vector3.Cross(eixo, p);
            for (var k = 0; k < lados; k++)
            {
                float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                var o0 = (p * Mathf.Cos(a0) + q * Mathf.Sin(a0)) * r;
                var o1 = (p * Mathf.Cos(a1) + q * Mathf.Sin(a1)) * r;
                Quad(a + o0, b + o0, b + o1, a + o1);
                Tri(b, b + o1, b + o0);
                Tri(a, a + o0, a + o1);
            }
        }

        /// <summary>Anel (coroa) de `r0` a `r1`, do ângulo a0 ao a1, da altura y0 à y1: as paredes, o topo e o fundo.</summary>
        public void Coroa(Vector3 c, float r0, float r1, float y0, float y1, float a0 = 0, float a1 = Mathf.PI * 2, int lados = 48)
        {
            var n = Mathf.Max(2, Mathf.CeilToInt(lados * Mathf.Abs(a1 - a0) / (Mathf.PI * 2)));
            Vector3 P(float a, float r, float y) => c + new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
            for (var k = 0; k < n; k++)
            {
                float b0 = Mathf.Lerp(a0, a1, (float)k / n), b1 = Mathf.Lerp(a0, a1, (float)(k + 1) / n);
                Quad(P(b0, r0, y1), P(b0, r1, y1), P(b1, r1, y1), P(b1, r0, y1));
                Quad(P(b0, r1, y0), P(b1, r1, y0), P(b1, r1, y1), P(b0, r1, y1));
                Quad(P(b1, r0, y0), P(b0, r0, y0), P(b0, r0, y1), P(b1, r0, y1));
            }
            if (Mathf.Abs(a1 - a0) < Mathf.PI * 2 - 0.01f)
                foreach (var a in new[] { a0, a1 })
                    Quad(P(a, r0, y0), P(a, r1, y0), P(a, r1, y1), P(a, r0, y1));
        }

        /// <summary>Disco (topo em `y`, saia até `fundo`).</summary>
        public void Disco(Vector3 c, float raio, float y, float fundo, int lados = 48)
        {
            for (var k = 0; k < lados; k++)
            {
                float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                var p0 = new Vector3(Mathf.Sin(a0) * raio, 0, Mathf.Cos(a0) * raio);
                var p1 = new Vector3(Mathf.Sin(a1) * raio, 0, Mathf.Cos(a1) * raio);
                Tri(c + Vector3.up * y, c + p1 + Vector3.up * y, c + p0 + Vector3.up * y);
                Quad(c + p0 + Vector3.up * y, c + p1 + Vector3.up * y, c + p1 + Vector3.up * fundo, c + p0 + Vector3.up * fundo);
            }
        }

        /// <summary>Esfera achatada (elipsoide), com as faces um pouco tortas (copa, arbusto, escultura).</summary>
        public void Bolha(Vector3 c, Vector3 raio, int seed, int an = 10, int fa = 7)
        {
            var rnd = new System.Random(seed);
            var pts = new Vector3[an * (fa + 1)];
            for (var j = 0; j <= fa; j++)
                for (var i = 0; i < an; i++)
                {
                    float th = Mathf.PI * j / fa, ph = Mathf.PI * 2 * i / an;
                    var s = 1 + ((float)rnd.NextDouble() - 0.5f) * 0.22f;
                    pts[j * an + i] = c + new Vector3(Mathf.Sin(th) * Mathf.Cos(ph) * raio.x, Mathf.Cos(th) * raio.y, Mathf.Sin(th) * Mathf.Sin(ph) * raio.z) * s;
                }
            for (var j = 0; j < fa; j++)
                for (var i = 0; i < an; i++)
                {
                    int i1 = (i + 1) % an;
                    Quad(pts[j * an + i], pts[j * an + i1], pts[(j + 1) * an + i1], pts[(j + 1) * an + i]);
                }
        }

        public Mesh Fazer(string nome)
        {
            var m = new Mesh { name = nome, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        public int Vertices => v.Count;
    }
}
