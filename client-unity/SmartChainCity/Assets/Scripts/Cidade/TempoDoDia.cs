// O tempo do dia no jogo, escolhido na barra do street view (ao lado do botão Celular): quanto dura um dia inteiro,
// do nascer ao nascer do sol. Mexe só na velocidade do CicloDia; a escolha fica guardada no aparelho (PlayerPrefs).
//
// PREMISSAS: 4 opções, 24 h de jogo em 5 min, 30 min ou 1 h de relógio, ou o tempo real (24 h em 24 h, na hora do
// aparelho); sem escolha, 24 h em 5 min (perto do ciclo antigo, de 4 min).
using System;
using SmartChainCity.Quarteirao;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class TempoDoDia : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public CicloDia ciclo;

        const string Chave = "scc.tempo-do-dia";

        public static readonly (string nome, float minutosPorDia)[] Opcoes =
        {
            ("24 h em 5 min", 5f),
            ("24 h em 30 min", 30f),
            ("24 h em 1 h", 60f),
            ("Tempo real (24 h)", 24f * 60f),
        };

        public int Escolha { get; private set; }
        bool aberto;
        GUIStyle item, itemAtual;

        public bool TempoReal => Escolha == Opcoes.Length - 1;

        void Start()
        {
            if (!ciclo) ciclo = FindAnyObjectByType<CicloDia>();
            Escolher(Mathf.Clamp(PlayerPrefs.GetInt(Chave, 0), 0, Opcoes.Length - 1), false);
        }

        /// <summary>Troca a duração do dia; no tempo real, o sol vai para a hora do aparelho.</summary>
        public void Escolher(int i, bool guardar = true)
        {
            Escolha = i;
            if (ciclo)
            {
                ciclo.segundosPorHora = Opcoes[i].minutosPorDia * 60f / 24f;
                if (TempoReal)
                {
                    var agora = DateTime.Now;
                    ciclo.hora = agora.Hour + agora.Minute / 60f + agora.Second / 3600f;
                }
            }
            if (!guardar) return;
            PlayerPrefs.SetInt(Chave, i);
            PlayerPrefs.Save();
        }

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo) return;
            GUI.depth = -10;
            var escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            item ??= new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 4, 4) };
            itemAtual ??= new GUIStyle(item) { fontStyle = FontStyle.Bold };
            // À esquerda do botão Celular (w - 120), na mesma linha da barra.
            var b = new Rect(w - 120 - 178, 26, 170, 30);
            if (GUI.Button(b, $"Dia: {Opcoes[Escolha].nome}  {(aberto ? "-" : "+")}", item)) aberto = !aberto;
            if (!aberto) return;
            for (var i = 0; i < Opcoes.Length; i++)
            {
                var r = new Rect(b.x, b.yMax + 2 + i * 30, b.width, 28);
                if (GUI.Button(r, Opcoes[i].nome, i == Escolha ? itemAtual : item))
                {
                    Escolher(i);
                    aberto = false;
                }
            }
        }
    }
}
