// Os plátanos comprados (SpeedTree, fora do git) vêm com o brilho das folhas no máximo: a textura "Extra" traz quase 1 em
// toda a folha, e ela vira um espelho do céu, azulada de dia. Aqui, na importação do .st, as folhas ficam foscas e no verde
// dos jardins das casas modulares. Vale para todos os lugares que usam o modelo (rua, parque, campo) e para o build, sem
// mexer nos arquivos comprados. Mudou um valor? Suba a Versao, e o Unity importa os plátanos de novo.
//
// PREMISSA: os tons foram escolhidos a olho, comparando a rua com os jardins às 14 h.
using UnityEditor;
using UnityEngine;

namespace SmartChainCity.EditorTools
{
    public class AcertarPlatanos : AssetPostprocessor
    {
        const uint Versao = 1;

        public override uint GetVersion() => Versao;

        void OnPostprocessSpeedTree(GameObject arvore)
        {
            if (!assetPath.Contains("/Vegetacao/Arvore-")) return;
            foreach (var r in arvore.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.HasProperty("_Glossiness") || m.name.Contains("Bark")) continue; // a casca já é fosca
                    m.SetFloat("_Glossiness", 0.25f);
                    m.SetColor("_Color", m.name.Contains("Orange") ? new Color(1.2f, 1.12f, 1f) : new Color(1.15f, 1.42f, 0.84f));
                }
        }
    }
}
