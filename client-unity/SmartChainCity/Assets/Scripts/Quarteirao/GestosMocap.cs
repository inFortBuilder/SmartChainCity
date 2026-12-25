// Gestos capturados de atores (MC Sample, da Mocap Central) no lugar dos clipes de parado e de conversa do avatar CC0:
// a pose fica relaxada, e a conversa tem 15 s de gestos em vez de 3. Andar, correr, pular e sentar seguem os da
// Universal Animation Library.
//
// Os clipes vêm de Assets/_ThirdParty (fora do git, licença da Asset Store), feitos por ConverterMocap.cs. Sem eles, o
// avatar fica com os clipes CC0, e nada mais muda.
using UnityEngine;

namespace SmartChainCity.Quarteirao
{
    public static class GestosMocap
    {
        /// <summary>Coçar o braço, de vez em quando, ao ficar parado; só existe com o pacote.</summary>
        public const string Cocar = "Idle_Cocar";

        /// <summary>O nome que o jogo toca e o clipe convertido que entra nele.</summary>
        static readonly (string nome, string gesto)[] Trocas =
        {
            ("Idle_Loop", "Stand_Idle_03_LookAround"),
            ("Idle_Talking_Loop", "Stand_Conv_Talk_05_Generic"),
            (Cocar, "Stand_Idle_06_ScratchArm"),
        };

        /// <summary>Troca os clipes do avatar pelos gestos que houver e devolve o próprio componente (que pode ser null).</summary>
        public static Animation Vestir(Animation anim)
        {
            if (anim == null) return null;
            foreach (var (nome, gesto) in Trocas)
            {
                var clipe = Resources.Load<AnimationClip>("GestosMocap/" + gesto);
                if (!clipe) continue;
                // O clipe padrão também muda: o Unity o põe de volta quando o corpo é desligado e religado (os pedestres).
                var padrao = anim.clip && anim.clip.name == nome;
                if (anim[nome] != null) anim.RemoveClip(nome);
                anim.AddClip(clipe, nome);
                if (padrao) anim.clip = anim[nome].clip;
                // Cada um num ponto do clipe: dois atendentes lado a lado não gesticulam juntos.
                if (nome != Cocar) anim[nome].normalizedTime = Random.value;
            }
            return anim;
        }
    }
}
