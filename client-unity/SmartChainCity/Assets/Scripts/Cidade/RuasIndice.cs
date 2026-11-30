// "Este ponto é rua?" para o street view do Unity, como o buildRoadIndex do streetview.js e o inRing do
// ruas-grafo.js: os triângulos da camada roads do cidade.glb numa grade de 8 m (formato CSR), e as rotatórias (o
// anel é rua, a ilha não). Tudo nas coordenadas do Three.js (x, z), as da Calcada.cs.
//
// Montado uma vez, numa thread de fundo, a partir dos vértices já carregados pelo glTFast.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public sealed class RuasIndice
    {
        const float Cel = 8f;
        readonly float[] tx; // 6 floats por triângulo: ax, az, bx, bz, cx, cz
        readonly int[] inicio, lista;
        readonly float gx0, gz0;
        readonly int nx, nz;
        readonly List<(float x, float z, float R, float r)> aneis;
        readonly Dictionary<long, List<int>> aneisPorCelula = new Dictionary<long, List<int>>();

        public int Triangulos => tx.Length / 6;

        /// <summary>
        /// `vertices` e `indices` da malha das ruas no Unity e a matriz do nó (para o mundo). As rotatórias vêm nas
        /// coordenadas do Three.js.
        /// </summary>
        public RuasIndice(Vector3[] vertices, int[] indices, Matrix4x4 mundo, List<(float x, float z, float R, float r)> rotatorias)
        {
            var nt = indices.Length / 3;
            tx = new float[nt * 6];
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            var w = new Vector2[vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var p = mundo.MultiplyPoint3x4(vertices[i]);
                w[i] = new Vector2(-p.x, p.z); // do Unity para o Three.js
                x0 = Mathf.Min(x0, w[i].x); x1 = Mathf.Max(x1, w[i].x);
                z0 = Mathf.Min(z0, w[i].y); z1 = Mathf.Max(z1, w[i].y);
            }
            gx0 = x0; gz0 = z0;
            nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / Cel) + 1);
            nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / Cel) + 1);
            var conta = new int[nx * nz + 1];
            for (var t = 0; t < nt; t++)
            {
                Vector2 a = w[indices[t * 3]], b = w[indices[t * 3 + 1]], c = w[indices[t * 3 + 2]];
                tx[t * 6] = a.x; tx[t * 6 + 1] = a.y; tx[t * 6 + 2] = b.x; tx[t * 6 + 3] = b.y; tx[t * 6 + 4] = c.x; tx[t * 6 + 5] = c.y;
                Celulas(a, b, c, (k) => conta[k + 1]++);
            }
            for (var k = 1; k < conta.Length; k++) conta[k] += conta[k - 1];
            inicio = conta;
            lista = new int[conta[conta.Length - 1]];
            var cursor = (int[])conta.Clone();
            for (var t = 0; t < nt; t++)
            {
                var tt = t;
                Celulas(new Vector2(tx[t * 6], tx[t * 6 + 1]), new Vector2(tx[t * 6 + 2], tx[t * 6 + 3]), new Vector2(tx[t * 6 + 4], tx[t * 6 + 5]), (k) => lista[cursor[k]++] = tt);
            }
            aneis = rotatorias ?? new List<(float, float, float, float)>();
            for (var i = 0; i < aneis.Count; i++)
            {
                var a = aneis[i];
                for (var cz = Mathf.FloorToInt((a.z - a.R) / 50f); cz <= Mathf.FloorToInt((a.z + a.R) / 50f); cz++)
                for (var cx = Mathf.FloorToInt((a.x - a.R) / 50f); cx <= Mathf.FloorToInt((a.x + a.R) / 50f); cx++)
                {
                    var key = ((long)cx << 32) ^ (uint)cz;
                    if (!aneisPorCelula.TryGetValue(key, out var l)) aneisPorCelula[key] = l = new List<int>();
                    l.Add(i);
                }
            }
        }

        void Celulas(Vector2 a, Vector2 b, Vector2 c, Action<int> fazer)
        {
            int c0 = Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - gx0) / Cel), c1 = Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - gx0) / Cel);
            int r0 = Mathf.FloorToInt((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - gz0) / Cel), r1 = Mathf.FloorToInt((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - gz0) / Cel);
            for (var r = Mathf.Max(0, r0); r <= Mathf.Min(nz - 1, r1); r++)
            for (var cc = Mathf.Max(0, c0); cc <= Mathf.Min(nx - 1, c1); cc++)
                fazer(r * nx + cc);
        }

        /// <summary>Anel de rotatória: true no anel (rua), false na ilha; null fora de todas.</summary>
        public bool? Anel(float x, float z)
        {
            var key = ((long)Mathf.FloorToInt(x / 50f) << 32) ^ (uint)Mathf.FloorToInt(z / 50f);
            if (!aneisPorCelula.TryGetValue(key, out var l)) return null;
            foreach (var i in l)
            {
                var a = aneis[i];
                var d = Mathf.Sqrt((x - a.x) * (x - a.x) + (z - a.z) * (z - a.z));
                if (d <= a.R) return d > a.r;
            }
            return null;
        }

        /// <summary>O ponto (Three.js) é rua: o anel da rotatória ou um triângulo da camada roads.</summary>
        public bool EhRua(float x, float z)
        {
            var anel = Anel(x, z);
            if (anel.HasValue) return anel.Value;
            int c = (int)Math.Floor((x - gx0) / Cel), r = (int)Math.Floor((z - gz0) / Cel);
            if (c < 0 || r < 0 || c >= nx || r >= nz) return false;
            var k = r * nx + c;
            for (var i = inicio[k]; i < inicio[k + 1]; i++)
            {
                var t = lista[i] * 6;
                float ax = tx[t], az = tx[t + 1], bx = tx[t + 2], bz = tx[t + 3], cx = tx[t + 4], cz = tx[t + 5];
                var d1 = (x - bx) * (az - bz) - (ax - bx) * (z - bz);
                var d2 = (x - cx) * (bz - cz) - (bx - cx) * (z - cz);
                var d3 = (x - ax) * (cz - az) - (cx - ax) * (z - az);
                var neg = d1 < 0 || d2 < 0 || d3 < 0;
                var pos = d1 > 0 || d2 > 0 || d3 > 0;
                if (!(neg && pos)) return true;
            }
            return false;
        }
    }
}
