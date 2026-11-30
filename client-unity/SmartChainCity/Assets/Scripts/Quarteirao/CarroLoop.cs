// Um carro de teste rodando no quarteirão: vai e volta pelo trecho mais comprido do grafo das ruas, sempre na faixa
// da direita (a um quarto da largura da rua a partir do meio), com as rodas girando. Feito de peças simples
// (caixas e cilindros), até entrar um modelo de carro comprado.
//
// PREMISSAS: 10 m/s (36 km/h); faixa da direita a 1/4 da largura do meio; carro de 4,4 × 1,8 × 1,5 m.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Quarteirao
{
    public class CarroLoop : MonoBehaviour
    {
        public Quarteirao quarteirao;
        public float velocidade = 10f;
        public Color cor = new Color(0.12f, 0.33f, 0.62f);

        readonly List<Vector3> rota = new List<Vector3>();
        float percorrido, total;
        readonly List<Transform> rodas = new List<Transform>();
        bool montado;

        /// <summary>Metros andados desde o começo (para os testes).</summary>
        public float Andado { get; private set; }

        void Update()
        {
            if (!montado)
            {
                if (quarteirao == null || !quarteirao.Pronto || quarteirao.Dados?.grafo?.trechos == null) return;
                MontarRota();
                MontarCarro();
                montado = true;
            }
            if (total <= 0) return;
            percorrido = (percorrido + velocidade * Time.deltaTime) % total;
            Andado += velocidade * Time.deltaTime;
            var (p, dir) = PontoEm(percorrido);
            transform.position = p;
            if (dir.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Mathf.Min(1, Time.deltaTime * 8));
            var giro = velocidade * Time.deltaTime / 0.34f * Mathf.Rad2Deg;
            foreach (var r in rodas) r.Rotate(giro, 0, 0, Space.Self);
        }

        void MontarRota()
        {
            Trecho melhor = null;
            var maior = 0f;
            foreach (var t in quarteirao.Dados.grafo.trechos)
            {
                var len = 0f;
                for (var i = 2; i + 1 < t.points.Length; i += 2) len += Vector2.Distance(new Vector2(t.points[i - 2], t.points[i - 1]), new Vector2(t.points[i], t.points[i + 1]));
                if (len > maior) { maior = len; melhor = t; }
            }
            if (melhor == null) return;
            var linha = new List<Vector2>();
            for (var i = 0; i + 1 < melhor.points.Length; i += 2) linha.Add(new Vector2(melhor.points[i], melhor.points[i + 1]));
            var faixa = melhor.width / 4f;
            // Ida pela faixa da direita e volta pela outra (a direita de quem volta).
            Faixa(linha, faixa);
            linha.Reverse();
            Faixa(linha, faixa);
            rota.Add(rota[0]);
            for (var i = 1; i < rota.Count; i++) total += Vector3.Distance(rota[i - 1], rota[i]);
        }

        void Faixa(List<Vector2> linha, float desvio)
        {
            for (var i = 0; i < linha.Count; i++)
            {
                var a = linha[Mathf.Max(0, i - 1)];
                var b = linha[Mathf.Min(linha.Count - 1, i + 1)];
                var d = (b - a).normalized;
                // Direita de quem anda no sentido d (plano x, z com z para frente): (d.y, -d.x).
                var lado = new Vector2(d.y, -d.x) * desvio;
                var q = linha[i] + lado;
                rota.Add(new Vector3(q.x, 0.02f, q.y));
            }
        }

        (Vector3, Vector3) PontoEm(float s)
        {
            for (var i = 1; i < rota.Count; i++)
            {
                var seg = Vector3.Distance(rota[i - 1], rota[i]);
                if (s <= seg) return (Vector3.Lerp(rota[i - 1], rota[i], seg > 0 ? s / seg : 0), rota[i] - rota[i - 1]);
                s -= seg;
            }
            return (rota[rota.Count - 1], Vector3.forward);
        }

        void MontarCarro()
        {
            Material Mat(Color c, float s)
            {
                var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial);
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Smoothness", s);
                return m;
            }
            void Caixa(string nome, Vector3 pos, Vector3 tam, Material mat)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = nome;
                go.transform.SetParent(transform, false);
                go.transform.localPosition = pos;
                go.transform.localScale = tam;
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            var lataria = Mat(cor, 0.75f);
            var vidro = Mat(new Color(0.08f, 0.1f, 0.12f), 0.9f);
            var pneu = Mat(new Color(0.05f, 0.05f, 0.05f), 0.1f);
            Caixa("Lataria", new Vector3(0, 0.62f, 0), new Vector3(1.8f, 0.6f, 4.4f), lataria);
            Caixa("Cabine", new Vector3(0, 1.17f, -0.2f), new Vector3(1.6f, 0.5f, 2.3f), vidro);
            Caixa("Farol E", new Vector3(-0.6f, 0.7f, 2.21f), new Vector3(0.35f, 0.12f, 0.02f), Mat(new Color(1f, 0.95f, 0.8f), 0.9f));
            Caixa("Farol D", new Vector3(0.6f, 0.7f, 2.21f), new Vector3(0.35f, 0.12f, 0.02f), Mat(new Color(1f, 0.95f, 0.8f), 0.9f));
            Caixa("Lanterna E", new Vector3(-0.6f, 0.72f, -2.21f), new Vector3(0.35f, 0.1f, 0.02f), Mat(new Color(0.75f, 0.05f, 0.05f), 0.8f));
            Caixa("Lanterna D", new Vector3(0.6f, 0.72f, -2.21f), new Vector3(0.35f, 0.1f, 0.02f), Mat(new Color(0.75f, 0.05f, 0.05f), 0.8f));
            foreach (var (x, z) in new[] { (-0.82f, 1.35f), (0.82f, 1.35f), (-0.82f, -1.35f), (0.82f, -1.35f) })
            {
                var roda = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                roda.name = "Roda";
                Destroy(roda.GetComponent<Collider>());
                var eixo = new GameObject("Eixo").transform;
                eixo.SetParent(transform, false);
                eixo.localPosition = new Vector3(x, 0.34f, z);
                roda.transform.SetParent(eixo, false);
                // O cilindro do Unity fica em pé (eixo y): deitado de lado, o eixo vira o x do carro.
                roda.transform.localRotation = Quaternion.Euler(0, 0, 90);
                roda.transform.localScale = new Vector3(0.68f, 0.12f, 0.68f);
                roda.GetComponent<MeshRenderer>().sharedMaterial = pneu;
                rodas.Add(eixo);
            }
        }
    }
}
