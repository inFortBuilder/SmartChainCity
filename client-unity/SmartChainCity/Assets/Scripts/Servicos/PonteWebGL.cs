// O objeto que recebe as respostas do navegador (Plugins/WebGL/SccPonte.jslib), pelo SendMessage do Unity: os
// eventos do WebSocket do chat e o resultado das ações do Mercado (assinado pela carteira do navegador). Só existe no
// build Web; no Editor e no PC, nada passa por aqui.
using System;
using UnityEngine;

namespace SmartChainCity.Servicos
{
    public class PonteWebGL : MonoBehaviour
    {
        public const string Nome = "SccPonte";

        /// <summary>Resposta do lance: "ok|mensagem" ou "erro|mensagem".</summary>
        public static event Action<bool, string> RespostaDoLance;

        /// <summary>Resposta da carteira de teste: (ok, json com address, message e signature) ou (falso, mensagem).</summary>
        public static event Action<bool, string> RespostaDaCarteira;

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int SccFusoMinutos();
#endif

        /// <summary>
        /// A hora local do jogador: no navegador, o UTC mais o fuso do próprio navegador (no build Web o DateTime.Now
        /// não conhece o fuso); no Editor e no PC, o relógio do sistema.
        /// </summary>
        public static DateTime Agora()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return DateTime.UtcNow.AddMinutes(SccFusoMinutos());
#else
            return DateTime.Now;
#endif
        }

        /// <summary>Cria o objeto da ponte (com o nome que a .jslib procura), se ainda não existe.</summary>
        public static void Garantir()
        {
            if (GameObject.Find(Nome)) return;
            var go = new GameObject(Nome);
            DontDestroyOnLoad(go);
            go.AddComponent<PonteWebGL>();
        }

        // Chamados pelo navegador (SendMessage).
        public void Socket(string msg)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            SocketWeb.DoNavegador(msg);
#endif
        }

        public void Carteira(string msg)
        {
            var p = msg.Split(new[] { '|' }, 2);
            RespostaDaCarteira?.Invoke(p[0] == "ok", p.Length > 1 ? p[1] : "");
        }

        public void Lance(string msg)
        {
            var p = msg.Split(new[] { '|' }, 2);
            RespostaDoLance?.Invoke(p[0] == "ok", p.Length > 1 ? p[1] : "");
        }
    }
}
