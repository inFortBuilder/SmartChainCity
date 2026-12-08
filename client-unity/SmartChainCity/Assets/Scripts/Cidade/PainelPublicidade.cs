// O espaço de publicidade do ponto de ônibus: uma caixa de luz (o painel na ponta do abrigo) que troca o anúncio de
// tempos em tempos, como os painéis digitais dos pontos de verdade. O anúncio é uma textura; quem vender o espaço
// (um anunciante, a Prefeitura) só troca a lista (`Definir`). À noite, a caixa acende mais.
//
// PREMISSAS: um anúncio a cada 12 s; o painel brilha 1,0 de dia e 1,6 à noite.
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class PainelPublicidade : MonoBehaviour
    {
        [Tooltip("O renderer do painel e o índice do material da face do anúncio nele.")]
        public Renderer painel;
        public int material;
        [Tooltip("Os anúncios, em rodízio.")]
        public Texture2D[] anuncios = new Texture2D[0];
        [Tooltip("Começa em um anúncio diferente em cada ponto.")]
        public int deslocamento;

        const float Troca = 12;

        Material mat;
        int atual = -1;
        bool noite;

        /// <summary>Troca os anúncios do painel (o espaço vendido).</summary>
        public void Definir(params Texture2D[] lista)
        {
            anuncios = lista ?? new Texture2D[0];
            atual = -1;
        }

        public Texture2D Atual => anuncios.Length == 0 ? null : anuncios[Mathf.Max(0, atual) % anuncios.Length];

        void Start()
        {
            if (!painel) return;
            // Unlit: a caixa de luz não depende do sol (as cores do anúncio aparecem iguais de dia e de noite).
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) return;
            mat = new Material(shader) { name = "Anúncio" };
            var mats = painel.sharedMaterials;
            if (material < 0 || material >= mats.Length) return;
            mats[material] = mat;
            painel.sharedMaterials = mats;
        }

        void Update()
        {
            if (!mat || anuncios.Length == 0) return;
            var i = ((int)(Time.time / Troca) + deslocamento) % anuncios.Length;
            var escuro = Luzes.HoraDoFarol();
            if (i == atual && escuro == noite) return;
            atual = i;
            noite = escuro;
            mat.SetTexture("_BaseMap", anuncios[i]);
            var brilho = noite ? 1.6f : 1f;
            mat.SetColor("_BaseColor", new Color(brilho, brilho, brilho, 1));
        }

        void OnDestroy()
        {
            if (mat) Destroy(mat);
        }
    }
}
