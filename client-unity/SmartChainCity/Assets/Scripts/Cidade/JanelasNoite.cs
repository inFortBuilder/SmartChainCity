// As janelas acesas à noite: os materiais de vidro dos prédios (o Residencial, a fachada da Prefeitura) se registram aqui
// com a cor da luz de dentro; de dia a emissão fica apagada, à noite acende em 4 s (com o CicloDia, como os postes).
// Para nem todas as janelas acenderem, a emissão usa uma grade (Grade): cada pixel é uma janela, acesa ou não, com o
// tom quente das lâmpadas variando um pouco de uma para outra.
//
// PREMISSAS: cerca de 40% das janelas acesas; luz de dentro entre o branco quente (2700 K) e o neutro, uma ou outra fria
// (a TV); a grade se repete a cada 16 janelas.
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class JanelasNoite : MonoBehaviour
    {
        static JanelasNoite unico;
        readonly List<(Material m, Color cor)> materiais = new List<(Material, Color)>();
        CicloDia ciclo;
        float acesa = -1f;

        /// <summary>Acende `m` à noite com a cor `cor` (a intensidade vai na própria cor, acima de 1 brilha mais).</summary>
        public static void Registrar(Material m, Color cor)
        {
            if (!m) return;
            if (!unico) unico = new GameObject("Janelas acesas à noite").AddComponent<JanelasNoite>();
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var a = Mathf.Max(unico.acesa, 0f);
            m.SetColor("_EmissionColor", cor * a);
            unico.materiais.Add((m, cor));
        }

        void Update()
        {
            if (!ciclo && Time.frameCount % 60 == 0) ciclo = FindAnyObjectByType<CicloDia>();
            var quer = ciclo && ciclo.Noite ? 1f : 0f;
            var antes = acesa;
            acesa = acesa < 0 ? quer : Mathf.MoveTowards(acesa, quer, Time.deltaTime / 4f);
            if (Mathf.Approximately(antes, acesa)) return;
            foreach (var (m, cor) in materiais)
                if (m) m.SetColor("_EmissionColor", cor * acesa);
        }

        /// <summary>
        /// Os vidros de um modelo (os materiais com glass, window, vidro ou janela no nome): cada um vira uma cópia que acende à
        /// noite; com mais de um vidro, só a fração `fracao` deles acende (sorteada com a `semente`, sempre a mesma).
        /// </summary>
        public static void AcenderVidros(GameObject raiz, Color cor, float fracao, int semente)
        {
            if (!raiz) return;
            var sorteio = new System.Random(semente);
            var copias = new Dictionary<Material, Material>();
            foreach (var r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                var mudou = false;
                for (var i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!m) continue;
                    var nome = m.name.ToLowerInvariant();
                    if (!(nome.Contains("glass") || nome.Contains("window") || nome.Contains("vidro") || nome.Contains("janela"))) continue;
                    if (sorteio.NextDouble() >= fracao) continue;
                    if (!copias.TryGetValue(m, out var aceso))
                    {
                        aceso = new Material(m) { name = m.name + " (acesa)" };
                        Registrar(aceso, cor);
                        copias[m] = aceso;
                    }
                    mats[i] = aceso;
                    mudou = true;
                }
                if (mudou) r.sharedMaterials = mats;
            }
        }

        /// <summary>A grade de janelas (`lado` x `lado` pixels, um por janela): `fracao` delas acesas, o resto apagado.</summary>
        public static Texture2D Grade(int lado, float fracao, int semente)
        {
            var t = new Texture2D(lado, lado, TextureFormat.RGBA32, true) { name = "Janelas acesas", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var r = new System.Random(semente);
            var px = new Color[lado * lado];
            for (var i = 0; i < px.Length; i++)
            {
                if (r.NextDouble() >= fracao) { px[i] = Color.black; continue; }
                var tom = (float)r.NextDouble();
                px[i] = tom < 0.08f ? new Color(0.65f, 0.78f, 1f) // a luz fria da TV
                    : Color.Lerp(new Color(1f, 0.72f, 0.42f), new Color(1f, 0.92f, 0.8f), tom) * (0.75f + 0.25f * (float)r.NextDouble());
            }
            t.SetPixels(px);
            t.Apply(true, true);
            return t;
        }
    }
}
