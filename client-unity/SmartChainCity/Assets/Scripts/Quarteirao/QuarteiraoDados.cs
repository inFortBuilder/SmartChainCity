// Formato do quarteirão exportado por tools/scc-builder/bin/unity-block.js (formato 1).
// O JsonUtility do Unity não lê listas de listas: malhas e polígonos vêm como listas planas.
using System;

namespace SmartChainCity.Quarteirao
{
    [Serializable]
    public class Malha
    {
        /// <summary>Posições x, y, z em sequência (metros, origem no centro do recorte, sistema do Unity).</summary>
        public float[] pos;
        /// <summary>Cores por vértice r, g, b em 0–1 (pode vir vazia).</summary>
        public float[] col;
        public int[] idx;
        public int triangles;
    }

    [Serializable]
    public class Lote
    {
        public int id;
        public float area;
        /// <summary>0 residencial, 1 uso misto, 2 comercial central.</summary>
        public int zone;
        /// <summary>16 pontos x, z em sequência.</summary>
        public float[] points;
    }

    [Serializable]
    public class No
    {
        public int id;
        public string kind;
        public float x;
        public float z;
    }

    [Serializable]
    public class Trecho
    {
        public int id;
        public int a;
        public int b;
        public float width;
        /// <summary>Linha do meio x, z em sequência, com as curvas.</summary>
        public float[] points;
    }

    [Serializable]
    public class Grafo
    {
        public No[] nos;
        public Trecho[] trechos;
    }

    [Serializable]
    public class Dados
    {
        public int formato;
        public string cidade;
        public float[] centro;
        public float raio;
        /// <summary>Altura das ruas no modelo da cidade: o chão do quarteirão fica em y = 0.</summary>
        public float chao;
        public string fonte;
        public Malha ruas;
        public Malha predios;
        public Malha terreno;
        public Malha agua;
        public Lote[] lotes;
        public Grafo grafo;
    }
}
