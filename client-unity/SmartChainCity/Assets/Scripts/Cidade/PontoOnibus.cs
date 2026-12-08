// Um ponto de ônibus na calçada (LinhasOnibus.cs): o abrigo (o modelo da CGTrader preparado pelo MontarOnibus.cs, ou
// um abrigo procedural sem ele), virado para a rua (+z do ponto), com o painel de publicidade (PainelPublicidade.cs) e
// a placa com o nome do ponto e as linhas que param nele.
//
// PREMISSAS (o abrigo procedural): 3,2 m × 1,3 m × 2,4 m, cobertura de vidro escuro, banco, fundo de vidro e a caixa de
// luz de 1,1 m × 1,7 m na ponta.
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class PontoOnibus : MonoBehaviour
    {
        public int indice;
        public string nome;
        public readonly List<string> linhas = new List<string>();

        TextMesh placa;

        /// <summary>Escreve o nome e as linhas na placa do abrigo.</summary>
        public void Placa()
        {
            if (!placa)
            {
                var go = new GameObject("Placa");
                go.transform.SetParent(transform, false);
                // Na beira da cobertura, para a rua, um pouco acima da cabeça.
                go.transform.localPosition = new Vector3(0, 2.45f, 0.7f);
                go.transform.localRotation = Quaternion.Euler(0, 180, 0);
                placa = go.AddComponent<TextMesh>();
                var fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                placa.font = fonte;
                go.GetComponent<MeshRenderer>().sharedMaterial = fonte.material;
                placa.anchor = TextAnchor.LowerCenter;
                placa.alignment = TextAlignment.Center;
                placa.characterSize = 0.045f;
                placa.fontSize = 48;
                placa.color = Color.white;
            }
            placa.text = $"{nome}\nLinhas {string.Join(" · ", linhas)}";
        }

        /// <summary>O abrigo procedural (sem o modelo no projeto), com o painel de publicidade.</summary>
        public static GameObject Procedural(Transform pai, Material baseMat, Texture2D[] anuncios)
        {
            var raiz = new GameObject("Ponto de ônibus");
            raiz.transform.SetParent(pai, false);
            Material Cor(Color c)
            {
                var m = baseMat ? new Material(baseMat) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", c);
                return m;
            }
            var metal = Cor(new Color(0.12f, 0.13f, 0.14f));
            var vidro = Cor(new Color(0.35f, 0.45f, 0.5f, 0.35f));
            var madeira = Cor(new Color(0.45f, 0.3f, 0.18f));
            void Peca(string nome, Vector3 centro, Vector3 tamanho, Material m)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = nome;
                Object.Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(raiz.transform, false);
                c.transform.localPosition = centro;
                c.transform.localScale = tamanho;
                c.GetComponent<Renderer>().sharedMaterial = m;
            }
            Peca("Cobertura", new Vector3(0, 2.35f, 0.1f), new Vector3(3.3f, 0.08f, 1.5f), metal);
            Peca("Fundo", new Vector3(0, 1.3f, -0.55f), new Vector3(3.1f, 1.9f, 0.03f), vidro);
            foreach (var x in new[] { -1.55f, 1.55f })
            {
                Peca("Coluna", new Vector3(x, 1.17f, -0.55f), new Vector3(0.08f, 2.35f, 0.08f), metal);
                Peca("Coluna", new Vector3(x, 1.17f, 0.6f), new Vector3(0.08f, 2.35f, 0.08f), metal);
            }
            Peca("Banco", new Vector3(-0.3f, 0.48f, -0.3f), new Vector3(1.8f, 0.06f, 0.4f), madeira);
            Peca("Caixa de luz", new Vector3(1.55f, 1.1f, 0.02f), new Vector3(0.12f, 1.8f, 1.2f), metal);
            // O anúncio dos dois lados da caixa de luz.
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(face.GetComponent<Collider>());
            face.name = "Anúncio";
            face.transform.SetParent(raiz.transform, false);
            face.transform.localPosition = new Vector3(1.48f, 1.1f, 0.02f);
            face.transform.localRotation = Quaternion.Euler(0, 90, 0);
            face.transform.localScale = new Vector3(1.1f, 1.7f, 1);
            var verso = Object.Instantiate(face, raiz.transform);
            verso.transform.localPosition = new Vector3(1.62f, 1.1f, 0.02f);
            verso.transform.localRotation = Quaternion.Euler(0, -90, 0);
            foreach (var f in new[] { face, verso })
            {
                var p = f.AddComponent<PainelPublicidade>();
                p.painel = f.GetComponent<Renderer>();
                p.anuncios = anuncios;
            }
            raiz.AddComponent<PontoOnibus>();
            return raiz;
        }
    }
}
