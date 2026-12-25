// A sala "interior" do realtime (uma por lote): quem está dentro da casa se vê andando, sentado e conversando, como o
// interior-mp.js da web. O prédio também é uma sala só. Só entra o dono, o morador e os convidados: o realtime pergunta ao world com o token do jogador.
//
// O mesmo cliente mínimo do Colyseus do ChatBairro (sem o SDK):
// 1. POST {realtime}/matchmake/joinOrCreate/interior com {city, lot, name, skin} e o token; volta a reserva.
// 2. WebSocket em ws://{realtime}/{processId}/{roomId}?sessionId=...&_authToken=...; o JOIN_ROOM (10) é confirmado.
// 3. A cada 150 ms: "move" {x, z, rot, pose, level, skin} (no espaço do modelo da casa) quando mudou, ou a cada 2 s, e
//    "peers", que volta com os outros {id, name, role, x, z, rot, pose, skin, level}.
// 4. "chat" {text} manda; "chat" {from, name, text, at} e "chat_error" {reason} chegam.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SmartChainCity.Servicos
{
    public class SalaInterior : MonoBehaviour
    {
        public sealed class Linha
        {
            public string nome, texto, hora;
            public bool minha, sistema;
        }

        public readonly List<Linha> Linhas = new List<Linha>();
        public string Estado { get; private set; } = "";
        public bool Conectado => socket != null && socket.Aberto && entrou;
        public int Lote { get; private set; } = -1;

        /// <summary>Os outros da sala (a resposta de "peers").</summary>
        public event Action<List<object>> Pares;

        /// <summary>Quem chama diz onde o avatar está: {x, z, rot, pose, level}. Null: não manda.</summary>
        public Func<Dictionary<string, object>> Onde;

        const int MaxLinhas = 40;
        const byte JoinRoom = 10, Erro = 11, LeaveRoom = 12, RoomData = 13, Mascara = 31;

        SocketWeb socket;
        string sessionId;
        bool entrou;
        float proxima, ultimoMove;
        string ultimoEnvio;
        Coroutine entrando;

        void Update()
        {
            socket?.Despachar();
            if (!Conectado || Time.unscaledTime < proxima) return;
            proxima = Time.unscaledTime + 0.15f;
            var corpo = Onde?.Invoke();
            if (corpo != null)
            {
                corpo["skin"] = "man";
                var chave = Json.Escrever(corpo);
                if (chave != ultimoEnvio || Time.unscaledTime - ultimoMove > 2f)
                {
                    EnviarSala("move", corpo);
                    ultimoEnvio = chave;
                    ultimoMove = Time.unscaledTime;
                }
            }
            EnviarSala("peers", null);
        }

        void OnDestroy() => Sair();

        /// <summary>Entra na sala do imóvel do lote. `token`: o do jogador (o realtime confere a visita no world).</summary>
        public void Entrar(int lote, string nome, string token)
        {
            Sair();
            Linhas.Clear();
            Lote = lote;
            if (string.IsNullOrEmpty(token))
            {
                Estado = "Entre no jogo para ver quem está na casa.";
                return;
            }
            entrando = StartCoroutine(Conectar(lote, nome, token));
        }

        IEnumerator Conectar(int lote, string nome, string token)
        {
            Estado = "Conectando...";
            var corpo = new Dictionary<string, object> { ["city"] = Api.Cidade, ["lot"] = lote, ["name"] = nome, ["skin"] = "man" };
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Realtime, "/matchmake/joinOrCreate/interior", "POST", corpo, token, x => r = x);
            entrando = null;
            if (lote != Lote) yield break; // saiu (ou trocou de casa) enquanto pedia
            if (!r.Ok)
            {
                Estado = r.erroCodigo == "offline" ? $"Sem conexão com o multiplayer ({Api.Realtime})."
                    : r.erro != null && r.erro.Contains("not_invited") ? "Sem convite para a sala desta casa."
                    : $"A sala da casa recusou: {r.erro}";
                yield break;
            }
            var roomId = Json.Texto(r.dados, "roomId", Json.Texto(r.dados, "room.roomId"));
            var processId = Json.Texto(r.dados, "processId", Json.Texto(r.dados, "room.processId"));
            sessionId = Json.Texto(r.dados, "sessionId");
            var http = new Uri(Api.Realtime);
            var url = $"{(http.Scheme == "https" ? "wss" : "ws")}://{http.Authority}/{processId}/{roomId}?sessionId={UnityWebRequest.EscapeURL(sessionId)}&_authToken={UnityWebRequest.EscapeURL(token)}";
            var meu = socket = new SocketWeb();
            socket.Recebeu += Recebeu;
            socket.Fechou += motivo =>
            {
                if (socket != meu) return; // o socket de antes (saiu ou trocou de casa)
                // Fechou antes de entrar: o realtime recusou (o world não deixa este jogador visitar a casa).
                Estado = !entrou ? "Sem convite para a sala desta casa: os outros não aparecem."
                    : string.IsNullOrEmpty(motivo) ? "Desconectado." : $"Desconectado ({motivo}).";
                entrou = false;
                Pares?.Invoke(new List<object>());
            };
            socket.Conectar(url);
        }

        public void Sair()
        {
            if (entrando != null) StopCoroutine(entrando);
            entrando = null;
            if (entrou) Pares?.Invoke(new List<object>());
            entrou = false;
            ultimoEnvio = null;
            Lote = -1;
            var s = socket;
            socket = null;
            s?.Dispose();
            Estado = "";
        }

        void Recebeu(byte[] b)
        {
            if (b.Length == 0) return;
            var codigo = b[0] & Mascara;
            var i = 1;
            try
            {
                switch (codigo)
                {
                    case JoinRoom:
                        socket.Enviar(new[] { JoinRoom });
                        entrou = true;
                        Estado = "";
                        break;
                    case Erro:
                    {
                        var cod = MsgPack.Ler(b, ref i);
                        var msg = MsgPack.Ler(b, ref i);
                        Estado = $"Erro da sala ({cod}): {msg}";
                        break;
                    }
                    case LeaveRoom:
                        Sair();
                        break;
                    case RoomData:
                    {
                        var tipo = Convert.ToString(MsgPack.Ler(b, ref i));
                        var corpo = i < b.Length ? MsgPack.Ler(b, ref i) : null;
                        Mensagem(tipo, corpo);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Interior] mensagem não lida (código {codigo}): {e.Message}");
            }
        }

        void Mensagem(string tipo, object corpo)
        {
            switch (tipo)
            {
                case "peers":
                    var lista = Json.Lista(corpo, "players");
                    Pares?.Invoke(lista as List<object> ?? new List<object>(lista));
                    break;
                case "chat":
                    Adicionar(new Linha
                    {
                        nome = Json.Texto(corpo, "name", "?"), texto = Json.Texto(corpo, "text"),
                        hora = DateTime.TryParse(Json.Texto(corpo, "at"), out var d) ? d.ToLocalTime().ToString("HH:mm") : DateTime.Now.ToString("HH:mm"),
                        minha = Json.Texto(corpo, "from") == sessionId,
                    });
                    break;
                case "chat_error":
                    var motivo = Json.Texto(corpo, "reason");
                    Adicionar(new Linha
                    {
                        sistema = true, hora = DateTime.Now.ToString("HH:mm"),
                        texto = motivo switch
                        {
                            "too_fast" => "Devagar: uma mensagem por segundo.",
                            "link" => "Link não pode no chat.",
                            "muted" => "Você está em silêncio por um tempo.",
                            "empty" => "Mensagem vazia.",
                            "too_long" => "Mensagem longa demais.",
                            _ => $"Mensagem recusada ({motivo}).",
                        },
                    });
                    break;
            }
        }

        public void Enviar(string texto)
        {
            texto = texto?.Trim();
            if (string.IsNullOrEmpty(texto) || !Conectado) return;
            EnviarSala("chat", new Dictionary<string, object> { ["text"] = texto });
        }

        void EnviarSala(string tipo, object corpo)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(RoomData);
                MsgPack.Texto(ms, tipo);
                if (corpo != null) MsgPack.Escrever(ms, corpo);
                socket.Enviar(ms.ToArray());
            }
        }

        void Adicionar(Linha l)
        {
            Linhas.Add(l);
            if (Linhas.Count > MaxLinhas) Linhas.RemoveAt(0);
        }
    }
}
