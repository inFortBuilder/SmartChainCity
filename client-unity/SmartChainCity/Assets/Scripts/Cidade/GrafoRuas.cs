// O grafo das ruas da cidade inteira no Unity: os nós (cruzamentos e fins de rua) e os trechos (a linha do meio com as
// curvas e a largura), gerados pelo tools/scc-builder/bin/city-road-graph.js com o mesmo grafo do street view web
// (ruas-grafo.js). Serve para o GPS do celular (a rota pelas ruas) e, depois, para o trânsito e o carro.
//
// A rota: o ponto da rua mais perto da saída e o do destino (projeção no trecho, até 400 m), e o A* entre eles, com a
// distância em linha reta como estimativa. Tudo nas coordenadas do Three.js (as do arquivo); quem desenha no Unity troca
// o sinal do x.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace SmartChainCity.Cidade
{
    public class GrafoRuas : MonoBehaviour
    {
        public CidadePittsburg cidade;

        public bool Pronto { get; private set; }
        public int Nos => nx?.Length ?? 0;
        public int Trechos => ea?.Length ?? 0;
        public string Erro { get; private set; }

        float[] nx, nz;          // nós
        int[] ea, eb, ini;       // trechos: pontas e o 1º ponto de cada um
        float[] px, pz;          // pontos das linhas do meio
        byte[] largura;
        float[] comprimento;     // de cada trecho
        int[] adjIni, adjTrecho; // trechos de cada nó (CSR)

        const float Celula = 50f, AlcanceMax = 400f;
        readonly Dictionary<long, List<long>> grade = new Dictionary<long, List<long>>(); // célula → segmentos (trecho << 16 | i)

        IEnumerator Start()
        {
            // Espera os dados da cidade (o endereço da pasta é o mesmo do CidadePittsburg).
            while (!cidade || !cidade.Pronto) yield return null;
            byte[] meta = null, bin = null;
            yield return Baixar(cidade.UrlDe("ruas-grafo.json"), b => meta = b);
            yield return Baixar(cidade.UrlDe("ruas-grafo.bin"), b => bin = b);
            if (meta == null || bin == null)
            {
                Erro = "Sem o grafo das ruas (rode o tools/scc-builder/bin/city-road-graph.js).";
                Debug.LogWarning("[Grafo] " + Erro);
                yield break;
            }
            var t0 = Time.realtimeSinceStartup;
            var tarefa = CidadePittsburg.Rodar(() => { Ler(System.Text.Encoding.UTF8.GetString(meta), bin); return true; });
            while (!tarefa.IsCompleted) yield return null;
            if (tarefa.Exception != null)
            {
                Erro = "O grafo das ruas não leu: " + tarefa.Exception.InnerException?.Message;
                Debug.LogWarning("[Grafo] " + Erro);
                yield break;
            }
            Pronto = true;
            Debug.Log($"[Grafo] {Nos} nós, {Trechos} trechos, {px.Length} pontos em {Time.realtimeSinceStartup - t0:0.0} s");
        }

        static IEnumerator Baixar(string url, Action<byte[]> pronto)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                yield return req.SendWebRequest();
                pronto(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
            }
        }

        void Ler(string metaJson, byte[] bin)
        {
            var meta = Servicos.Json.Ler(metaJson);
            int n = (int)Servicos.Json.Numero(meta, "nos"), e = (int)Servicos.Json.Numero(meta, "trechos"), p = (int)Servicos.Json.Numero(meta, "pontos");
            var o = 0;
            float[] F(int qtd) { var r = new float[qtd]; Buffer.BlockCopy(bin, o, r, 0, qtd * 4); o += qtd * 4; return r; }
            int[] U(int qtd) { var r = new int[qtd]; Buffer.BlockCopy(bin, o, r, 0, qtd * 4); o += qtd * 4; return r; }
            var nos = F(n * 2);
            ea = U(e);
            eb = U(e);
            ini = U(e + 1);
            var pts = F(p * 2);
            largura = new byte[e];
            Buffer.BlockCopy(bin, o, largura, 0, e);
            nx = new float[n];
            nz = new float[n];
            for (var i = 0; i < n; i++) { nx[i] = nos[i * 2]; nz[i] = nos[i * 2 + 1]; }
            px = new float[p];
            pz = new float[p];
            for (var i = 0; i < p; i++) { px[i] = pts[i * 2]; pz[i] = pts[i * 2 + 1]; }
            // Comprimentos, adjacência e o índice dos segmentos.
            comprimento = new float[e];
            var grau = new int[n + 1];
            for (var t = 0; t < e; t++)
            {
                var s = 0f;
                for (var k = ini[t] + 1; k < ini[t + 1]; k++)
                {
                    s += Mathf.Sqrt(Sq(px[k] - px[k - 1]) + Sq(pz[k] - pz[k - 1]));
                    var seg = ((long)t << 16) | (uint)(k - ini[t]);
                    foreach (var c in Celulas(px[k - 1], pz[k - 1], px[k], pz[k]))
                    {
                        if (!grade.TryGetValue(c, out var l)) grade[c] = l = new List<long>();
                        l.Add(seg); // trecho << 16 | ponto (até 65 mil pontos por trecho)
                    }
                }
                comprimento[t] = s;
                grau[ea[t] + 1]++;
                if (eb[t] != ea[t]) grau[eb[t] + 1]++;
            }
            for (var i = 1; i <= n; i++) grau[i] += grau[i - 1];
            adjIni = grau;
            adjTrecho = new int[grau[n]];
            var cursor = (int[])grau.Clone();
            for (var t = 0; t < e; t++)
            {
                adjTrecho[cursor[ea[t]]++] = t;
                if (eb[t] != ea[t]) adjTrecho[cursor[eb[t]]++] = t;
            }
        }

        static float Sq(float v) => v * v;

        static long Chave(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        static IEnumerable<long> Celulas(float ax, float az, float bx, float bz)
        {
            int c0 = Mathf.FloorToInt(Mathf.Min(ax, bx) / Celula), c1 = Mathf.FloorToInt(Mathf.Max(ax, bx) / Celula);
            int r0 = Mathf.FloorToInt(Mathf.Min(az, bz) / Celula), r1 = Mathf.FloorToInt(Mathf.Max(az, bz) / Celula);
            for (var r = r0; r <= r1; r++)
                for (var c = c0; c <= c1; c++) yield return Chave(c, r);
        }

        // ------------------------------------------------------------ ponto da rua mais perto

        struct Projecao
        {
            public int trecho, ponto; // segmento entre ponto-1 e ponto (índices dentro do trecho)
            public float t, dist, aoInicio; // fração no segmento, distância ao ponto, metros desde a ponta a
            public float x, z;
        }

        bool MaisPerto(float x, float z, out Projecao melhor)
        {
            melhor = new Projecao { dist = float.MaxValue, trecho = -1 };
            int cx = Mathf.FloorToInt(x / Celula), cz = Mathf.FloorToInt(z / Celula);
            for (var raio = 0; raio * Celula <= AlcanceMax && melhor.trecho < 0; raio++)
                for (var dz = -raio; dz <= raio; dz++)
                    for (var dx = -raio; dx <= raio; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != raio) continue;
                        if (!grade.TryGetValue(Chave(cx + dx, cz + dz), out var l)) continue;
                        foreach (var s in l)
                        {
                            int t = (int)(s >> 16), k = (int)(s & 0xffff) + ini[t];
                            float ax = px[k - 1], az = pz[k - 1], bx = px[k], bz = pz[k];
                            float vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz;
                            var f = l2 > 0 ? Mathf.Clamp01(((x - ax) * vx + (z - az) * vz) / l2) : 0;
                            float qx = ax + vx * f, qz = az + vz * f;
                            var d = Mathf.Sqrt(Sq(x - qx) + Sq(z - qz));
                            if (d < melhor.dist) melhor = new Projecao { trecho = t, ponto = k - ini[t], t = f, dist = d, x = qx, z = qz };
                        }
                    }
            if (melhor.trecho < 0 || melhor.dist > AlcanceMax) return false;
            // Metros desde a ponta a do trecho até a projeção.
            var s0 = 0f;
            for (var k = ini[melhor.trecho] + 1; k < ini[melhor.trecho] + melhor.ponto; k++) s0 += Mathf.Sqrt(Sq(px[k] - px[k - 1]) + Sq(pz[k] - pz[k - 1]));
            var kk = ini[melhor.trecho] + melhor.ponto;
            s0 += Mathf.Sqrt(Sq(melhor.x - px[kk - 1]) + Sq(melhor.z - pz[kk - 1]));
            melhor.aoInicio = s0;
            return true;
        }

        // ------------------------------------------------------------ rota (A*)

        public sealed class Rota
        {
            public readonly List<Vector2> pontos = new List<Vector2>(); // Three.js (x, z), da saída ao destino
            public float metros;
        }

        /// <summary>A rota pelas ruas de (x0, z0) a (x1, z1), nas coordenadas do Three.js; null sem caminho.</summary>
        public Rota Calcular(float x0, float z0, float x1, float z1)
        {
            if (!Pronto || !MaisPerto(x0, z0, out var a) || !MaisPerto(x1, z1, out var b)) return null;
            var rota = new Rota();
            rota.pontos.Add(new Vector2(x0, z0));
            // Mesmo trecho: anda por ele, sem passar por nó.
            if (a.trecho == b.trecho)
            {
                rota.pontos.Add(new Vector2(a.x, a.z));
                Trecho(a.trecho, a.aoInicio, b.aoInicio, rota.pontos);
                rota.pontos.Add(new Vector2(b.x, b.z));
                rota.pontos.Add(new Vector2(x1, z1));
                rota.metros = Medir(rota.pontos);
                return rota;
            }
            // A*: as duas pontas do trecho de saída começam com o custo até elas; as do trecho de chegada terminam.
            var n = nx.Length;
            var g = new float[n];
            var veio = new int[n];      // trecho por onde chegou (-1: começo)
            var fechado = new bool[n];
            for (var i = 0; i < n; i++) { g[i] = float.MaxValue; veio[i] = -2; }
            var fila = new SortedSet<(float f, int no)>();
            void Abrir(int no, float custo, int trecho)
            {
                if (custo >= g[no]) return;
                if (g[no] < float.MaxValue) fila.Remove((g[no] + H(no, b.x, b.z), no));
                g[no] = custo;
                veio[no] = trecho;
                fila.Add((custo + H(no, b.x, b.z), no));
            }
            Abrir(ea[a.trecho], a.aoInicio, -1);
            Abrir(eb[a.trecho], comprimento[a.trecho] - a.aoInicio, -1);
            float fimA = b.aoInicio, fimB = comprimento[b.trecho] - b.aoInicio;
            int chegou = -1;
            var melhorTotal = float.MaxValue;
            while (fila.Count > 0)
            {
                var (_, no) = fila.Min;
                fila.Remove(fila.Min);
                if (fechado[no]) continue;
                fechado[no] = true;
                if (g[no] >= melhorTotal) break;
                // Chegou a uma ponta do trecho do destino?
                if (no == ea[b.trecho] && g[no] + fimA < melhorTotal) { melhorTotal = g[no] + fimA; chegou = no; }
                if (no == eb[b.trecho] && g[no] + fimB < melhorTotal) { melhorTotal = g[no] + fimB; chegou = no; }
                for (var k = adjIni[no]; k < adjIni[no + 1]; k++)
                {
                    var t = adjTrecho[k];
                    var outro = ea[t] == no ? eb[t] : ea[t];
                    if (!fechado[outro]) Abrir(outro, g[no] + comprimento[t], t);
                }
            }
            if (chegou < 0) return null;
            // Volta pelo caminho: a lista de (nó, trecho por onde chegou).
            var caminho = new List<(int no, int trecho)>();
            for (var no = chegou; ; )
            {
                var t = veio[no];
                caminho.Add((no, t));
                if (t < 0) break;
                no = ea[t] == no ? eb[t] : ea[t];
            }
            caminho.Reverse();
            // Saída: da projeção até o primeiro nó, pelo trecho de saída.
            rota.pontos.Add(new Vector2(a.x, a.z));
            var primeiro = caminho[0].no;
            Trecho(a.trecho, a.aoInicio, primeiro == ea[a.trecho] ? 0 : comprimento[a.trecho], rota.pontos);
            for (var i = 1; i < caminho.Count; i++)
            {
                var (no, t) = caminho[i];
                var de = caminho[i - 1].no;
                Trecho(t, de == ea[t] ? 0 : comprimento[t], de == ea[t] ? comprimento[t] : 0, rota.pontos);
            }
            // Chegada: do último nó até a projeção do destino.
            Trecho(b.trecho, chegou == ea[b.trecho] ? 0 : comprimento[b.trecho], b.aoInicio, rota.pontos);
            rota.pontos.Add(new Vector2(b.x, b.z));
            rota.pontos.Add(new Vector2(x1, z1));
            rota.metros = Medir(rota.pontos);
            return rota;
        }

        float H(int no, float x, float z) => Mathf.Sqrt(Sq(nx[no] - x) + Sq(nz[no] - z));

        /// <summary>Os pontos do trecho entre as distâncias `de` e `ate` (metros desde a ponta a), em ordem.</summary>
        void Trecho(int t, float de, float ate, List<Vector2> saida)
        {
            var pts = new List<Vector2>();
            for (var k = ini[t]; k < ini[t + 1]; k++) pts.Add(new Vector2(px[k], pz[k]));
            var ida = ate >= de;
            float lo = Mathf.Min(de, ate), hi = Mathf.Max(de, ate);
            var trecho = new List<Vector2>();
            var s = 0f;
            for (var i = 0; i < pts.Count; i++)
            {
                if (i > 0) s += Vector2.Distance(pts[i - 1], pts[i]);
                if (s > lo && s < hi) trecho.Add(pts[i]);
            }
            if (!ida) trecho.Reverse();
            saida.AddRange(trecho);
        }

        static float Medir(List<Vector2> p)
        {
            var s = 0f;
            for (var i = 1; i < p.Count; i++) s += Vector2.Distance(p[i - 1], p[i]);
            return s;
        }

        // ------------------------------------------------------------ acesso (para as faixas do trânsito)

        public int PontaA(int t) => ea[t];
        public int PontaB(int t) => eb[t];
        public int Largura(int t) => largura[t];
        public Vector2 No(int n) => new Vector2(nx[n], nz[n]);

        /// <summary>Os trechos que chegam ao nó.</summary>
        public IEnumerable<int> TrechosDo(int no)
        {
            for (var k = adjIni[no]; k < adjIni[no + 1]; k++) yield return adjTrecho[k];
        }

        public int GrauDo(int no) => adjIni[no + 1] - adjIni[no];

        /// <summary>Os pontos da linha do meio do trecho, de a para b (Three.js).</summary>
        public List<Vector2> Pontos(int t)
        {
            var l = new List<Vector2>(ini[t + 1] - ini[t]);
            for (var k = ini[t]; k < ini[t + 1]; k++) l.Add(new Vector2(px[k], pz[k]));
            return l;
        }

        /// <summary>Os trechos com algum segmento nas células em volta de (x, z), até `raio` m.</summary>
        public HashSet<int> TrechosPerto(float x, float z, float raio)
        {
            var r = new HashSet<int>();
            int c0 = Mathf.FloorToInt((x - raio) / Celula), c1 = Mathf.FloorToInt((x + raio) / Celula);
            int r0 = Mathf.FloorToInt((z - raio) / Celula), r1 = Mathf.FloorToInt((z + raio) / Celula);
            for (var cz = r0; cz <= r1; cz++)
                for (var cx = c0; cx <= c1; cx++)
                    if (grade.TryGetValue(Chave(cx, cz), out var l))
                        foreach (var s in l) r.Add((int)(s >> 16));
            return r;
        }

        /// <summary>O trecho mais perto de (x, z) e os metros desde a ponta a (para o carro chamado).</summary>
        public bool PontoDaRua(float x, float z, out int trecho, out float aoInicio, out Vector2 ponto)
        {
            if (!Pronto || !MaisPerto(x, z, out var p))
            {
                trecho = -1;
                aoInicio = 0;
                ponto = default;
                return false;
            }
            trecho = p.trecho;
            aoInicio = p.aoInicio;
            ponto = new Vector2(p.x, p.z);
            return true;
        }

        public float Comprimento(int t) => comprimento[t];

        // ------------------------------------------------------------ manobra

        /// <summary>
        /// A próxima manobra a partir de `pos` (o nextTurn do celular.js): a distância até a primeira curva de mais de
        /// 30° e o lado, ou a chegada. `pontos` começa no próximo ponto da rota (Three.js).
        /// </summary>
        public static (string tipo, float dist) ProximaManobra(Vector2 pos, IList<Vector2> pontos, int desde)
        {
            var pts = new List<Vector2> { pos };
            for (var i = desde; i < pontos.Count; i++) pts.Add(pontos[i]);
            if (pts.Count < 2) return ("chegada", 0);
            var run = 0f;
            for (var i = 1; i < pts.Count - 1; i++)
            {
                run += Vector2.Distance(pts[i - 1], pts[i]);
                var d = Mathf.DeltaAngle(Rumo(pts[i - 1], pts[i]) * Mathf.Rad2Deg, Rumo(pts[i], pts[i + 1]) * Mathf.Rad2Deg);
                if (Mathf.Abs(d) > 30f && Vector2.Distance(pts[i], pts[i + 1]) > 1f) return (d < 0 ? "direita" : "esquerda", run);
            }
            return ("chegada", run + Vector2.Distance(pts[pts.Count - 2], pts[pts.Count - 1]));
        }

        static float Rumo(Vector2 a, Vector2 b) => Mathf.Atan2(b.x - a.x, b.y - a.y);
    }
}
