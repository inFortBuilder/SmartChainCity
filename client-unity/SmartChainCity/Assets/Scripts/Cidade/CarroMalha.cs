// O carro procedural da cidade (como o carMesh do carro-jogo.js e o do CarroLoop do quarteirão): lataria na cor dada,
// cabine escura, faróis, lanternas e quatro rodas. 4,4 × 1,8 m, a frente para +z. Só a lataria tem colisor (o avatar
// e a câmera batem nela). Um GLB comprado (CGTrader) entra no lugar quando houver o carro.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public static class CarroMalha
    {
        static readonly Dictionary<Color, Material> materiais = new Dictionary<Color, Material>();

        /// <summary>
        /// O material de base (URP/Lit, um asset da cena, que vai no build). No build Web, o material padrão do pipeline
        /// vem vazio, e o new Material(null) falhava a cada carro.
        /// </summary>
        public static Material Base;

        static Material Mat(Color c, float suavidade)
        {
            if (materiais.TryGetValue(c, out var m)) return m;
            var basem = Base ? Base : GraphicsSettings.currentRenderPipeline ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
            m = basem ? new Material(basem) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", suavidade);
            materiais[c] = m;
            return m;
        }

        /// <summary>As cores do trânsito (sorteadas por carro).</summary>
        public static readonly Color[] Cores =
        {
            new Color(0.75f, 0.75f, 0.77f), new Color(0.1f, 0.1f, 0.11f), new Color(0.92f, 0.92f, 0.9f), new Color(0.12f, 0.24f, 0.5f),
            new Color(0.55f, 0.08f, 0.08f), new Color(0.3f, 0.32f, 0.34f), new Color(0.2f, 0.4f, 0.25f), new Color(0.75f, 0.6f, 0.2f),
        };

        /// <summary>A cor de cada modelo do jogador (PAINT do carro-jogo.js).</summary>
        public static Color CorDoModelo(string modelo) => modelo switch
        {
            "hatch" => new Color(0.75f, 0.22f, 0.17f),
            "sedan" => new Color(0.12f, 0.23f, 0.58f),
            "super" => new Color(0.95f, 0.77f, 0.06f),
            _ => new Color(0.53f, 0.53f, 0.53f),
        };

        public static GameObject Criar(string nome, Color cor, Transform pai)
        {
            var raiz = new GameObject(nome);
            raiz.transform.SetParent(pai, false);
            void Caixa(string n, Vector3 pos, Vector3 tam, Material mat, bool colisor)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = n;
                go.transform.SetParent(raiz.transform, false);
                go.transform.localPosition = pos;
                go.transform.localScale = tam;
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                if (!colisor) Object.Destroy(go.GetComponent<Collider>());
            }
            Caixa("Lataria", new Vector3(0, 0.62f, 0), new Vector3(1.8f, 0.6f, 4.4f), Mat(cor, 0.75f), true);
            Caixa("Cabine", new Vector3(0, 1.17f, -0.2f), new Vector3(1.6f, 0.5f, 2.3f), Mat(new Color(0.08f, 0.1f, 0.12f), 0.9f), false);
            var farol = Mat(new Color(1f, 0.95f, 0.8f), 0.9f);
            var lanterna = Mat(new Color(0.75f, 0.05f, 0.05f), 0.8f);
            Caixa("Farol E", new Vector3(-0.6f, 0.7f, 2.21f), new Vector3(0.35f, 0.12f, 0.02f), farol, false);
            Caixa("Farol D", new Vector3(0.6f, 0.7f, 2.21f), new Vector3(0.35f, 0.12f, 0.02f), farol, false);
            Caixa("Lanterna E", new Vector3(-0.6f, 0.72f, -2.21f), new Vector3(0.35f, 0.1f, 0.02f), lanterna, false);
            Caixa("Lanterna D", new Vector3(0.6f, 0.72f, -2.21f), new Vector3(0.35f, 0.1f, 0.02f), lanterna, false);
            var pneu = Mat(new Color(0.05f, 0.05f, 0.05f), 0.1f);
            foreach (var (x, z) in new[] { (-0.82f, 1.35f), (0.82f, 1.35f), (-0.82f, -1.35f), (0.82f, -1.35f) })
            {
                var roda = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                roda.name = "Roda";
                Object.Destroy(roda.GetComponent<Collider>());
                roda.transform.SetParent(raiz.transform, false);
                roda.transform.localPosition = new Vector3(x, 0.34f, z);
                roda.transform.localRotation = Quaternion.Euler(0, 0, 90);
                roda.transform.localScale = new Vector3(0.68f, 0.12f, 0.68f);
                roda.GetComponent<MeshRenderer>().sharedMaterial = pneu;
            }
            return raiz;
        }

        /// <summary>Posiciona o carro no ponto (Three.js) com o rumo da web (0 = +z); o espelho do x inverte o giro.</summary>
        public static void Por(Transform t, float x, float z, float rumo)
        {
            t.SetPositionAndRotation(CidadePittsburg.ParaUnity(x, CidadePittsburg.AlturaRuas, z), Quaternion.Euler(0, -rumo * Mathf.Rad2Deg, 0));
        }
    }
}
