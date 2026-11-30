// O chat do bairro, como no mapa web (multiplayer.js): a sala "district" do serviço realtime (Colyseus 0.18), uma por
// bairro. O bairro é o do lote para onde a câmera olha (ou onde o avatar está, no street view); mudou de bairro,
// troca de sala sozinho.
//
// Cliente mínimo do protocolo do Colyseus, sem o SDK:
// 1. POST {realtime}/matchmake/joinOrCreate/district com {city, district, name, x, z} e o token (Authorization);
//    volta a reserva {roomId, processId, sessionId}.
// 2. WebSocket em ws://{realtime}/{processId}/{roomId}?sessionId=...&_authToken=...
// 3. O servidor manda JOIN_ROOM (10); o cliente confirma com o byte 10.
// 4. Mensagens: ROOM_DATA (13) + o tipo (texto no formato do MessagePack) + o corpo em MessagePack. O estado da sala
//    (14 e 15, os jogadores) não é lido aqui: os alfinetes e os avatares dos outros ficam para a etapa seguinte.
//
// O chat exige login (o realtime confere o token). Mensagens: "chat" {from, name, text, at}, "chat_error" {reason} e
// "event" (avisos da Prefeitura).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Cidade;
using UnityEngine;
using UnityEngine.Networking;

namespace SmartChainCity.Servicos
{
    public class ChatBairro : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public CameraMapa cameraMapa;
        public StreetViewCidade streetView;

        public sealed class Linha
        {
            public string nome, texto, hora;
            public bool minha, sistema;
        }

        public readonly List<Linha> Linhas = new List<Linha>();
        public int Bairro { get; private set; } = -1;
        public string Estado { get; private set; } = "";
        public bool Conectado => socket != null && socket.Aberto && entrou;

        /// <summary>Chegou mensagem nova (o HUD rola para o fim).</summary>
        public event Action Novidade;

        const int MaxLinhas = 80;
        const byte JoinRoom = 10, Erro = 11, LeaveRoom = 12, RoomData = 13, Mascara = 31;

        SocketWeb socket;
        string sessionId;
        bool entrou, entrando;
        float proximaChecagem;

        void OnDestroy() => Sair();

        void Update()
        {
            socket?.Despachar();
            if (Time.unscaledTime < proximaChecagem) return;
            proximaChecagem = Time.unscaledTime + 1f;
            var sessao = Sessao.Atual;
            if (sessao == null || !sessao.Logado)
            {
                if (socket != null) Sair();
                Estado = "Entre no jogo (aba Jogo) para conversar com o bairro.";
                return;
            }
            var b = BairroAtual();
            if (b >= 0 && b != Bairro && !entrando) StartCoroutine(Entrar(b));
        }

        /// <summary>O bairro do lote no ponto de interesse (o avatar no street view; o alvo da câmera no mapa).</summary>
        int BairroAtual()
        {
            if (!cidade || !cidade.Pronto) return -1;
            var p = streetView && streetView.Ativo ? streetView.jogador.transform.position : cameraMapa ? cameraMapa.alvo : Vector3.zero;
            var lote = cidade.LoteEm(p);
            // Na rua não há lote embaixo: vale o lote mais perto, até 40 m (como o districtHere do multiplayer.js).
            for (var r = 5f; lote < 0 && r <= 40f; r += 5f)
                for (var k = 0; k < 8 && lote < 0; k++)
                {
                    var a = k / 8f * Mathf.PI * 2;
                    lote = cidade.LoteEm(p + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r));
                }
            return lote >= 0 ? cidade.Bairro(lote) : Bairro;
        }

        string MeuNome()
        {
            var s = Sessao.Atual;
            return string.IsNullOrEmpty(s?.Profissao) ? "Jogador" : s.Profissao;
        }

        IEnumerator Entrar(int bairro)
        {
            entrando = true;
            Estado = $"Entrando no bairro {bairro + 1}...";
            var token = Sessao.Atual.Token;
            var w = CidadePittsburg.ParaWeb(cameraMapa ? cameraMapa.alvo : Vector3.zero);
            var corpo = new Dictionary<string, object>
            {
                ["city"] = Api.Cidade, ["district"] = bairro, ["name"] = MeuNome(), ["x"] = Math.Round(w.x, 1), ["z"] = Math.Round(w.y, 1),
            };
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Realtime, "/matchmake/joinOrCreate/district", "POST", corpo, token, x => r = x);
            entrando = false;
            if (!r.Ok)
            {
                Estado = r.erroCodigo == "offline" ? $"Sem conexão com o multiplayer ({Api.Realtime})." : $"O bairro recusou: {r.erro}";
                Bairro = bairro; // não tenta de novo a cada segundo; tenta ao mudar de bairro
                yield break;
            }
            // A reserva pode vir direto ou em {room, sessionId} (versões do Colyseus).
            var roomId = Json.Texto(r.dados, "roomId", Json.Texto(r.dados, "room.roomId"));
            var processId = Json.Texto(r.dados, "processId", Json.Texto(r.dados, "room.processId"));
            sessionId = Json.Texto(r.dados, "sessionId");
            Sair();
            Bairro = bairro;
            Linhas.Clear();
            var http = new Uri(Api.Realtime);
            var url = $"{(http.Scheme == "https" ? "wss" : "ws")}://{http.Authority}/{processId}/{roomId}?sessionId={UnityWebRequest.EscapeURL(sessionId)}&_authToken={UnityWebRequest.EscapeURL(token)}";
            socket = new SocketWeb();
            socket.Recebeu += Recebeu;
            socket.Fechou += motivo =>
            {
                if (entrou) Sistema("Você saiu do bairro.");
                entrou = false;
                Estado = string.IsNullOrEmpty(motivo) ? "Desconectado." : $"Desconectado ({motivo}).";
            };
            socket.Conectar(url);
        }

        public void Sair()
        {
            entrou = false;
            socket?.Dispose();
            socket = null;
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
                        // Confirma a entrada (o estado da sala que vem junto não é lido aqui).
                        socket.Enviar(new[] { JoinRoom });
                        entrou = true;
                        Estado = "";
                        Sistema($"Você entrou no bairro {Bairro + 1}.");
                        break;
                    case Erro:
                    {
                        var cod = MsgPack.Ler(b, ref i);
                        var msg = MsgPack.Ler(b, ref i);
                        Estado = $"Erro do bairro ({cod}): {msg}";
                        break;
                    }
                    case LeaveRoom:
                        Sair();
                        break;
                    case RoomData:
                    {
                        var tipo = MsgPack.EhTexto(b, i) ? Convert.ToString(MsgPack.Ler(b, ref i)) : Convert.ToString(MsgPack.Ler(b, ref i));
                        var corpo = i < b.Length ? MsgPack.Ler(b, ref i) : null;
                        Mensagem(tipo, corpo);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Chat] mensagem não lida (código {codigo}): {e.Message}");
            }
        }

        void Mensagem(string tipo, object corpo)
        {
            switch (tipo)
            {
                case "chat":
                    Adicionar(new Linha
                    {
                        nome = Json.Texto(corpo, "name", "?"), texto = Json.Texto(corpo, "text"), hora = Hora(Json.Texto(corpo, "at")),
                        minha = Json.Texto(corpo, "from") == sessionId,
                    });
                    break;
                case "chat_error":
                    var motivo = Json.Texto(corpo, "reason");
                    Sistema(motivo switch
                    {
                        "too_fast" => "Devagar: uma mensagem por segundo.",
                        "link" => "Link não pode no chat.",
                        "muted" => "Você está em silêncio por um tempo.",
                        "empty" => "Mensagem vazia.",
                        "too_long" => "Mensagem longa demais.",
                        _ => $"Mensagem recusada ({motivo}).",
                    });
                    break;
                case "event":
                    var titulo = Json.Texto(corpo, "title", Json.Texto(corpo, "kind", "Aviso"));
                    Adicionar(new Linha { nome = "Prefeitura", texto = titulo, hora = DateTime.Now.ToString("HH:mm"), sistema = true });
                    break;
            }
        }

        public void Enviar(string texto)
        {
            texto = texto?.Trim();
            if (string.IsNullOrEmpty(texto) || !Conectado) return;
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(RoomData);
                MsgPack.Texto(ms, "chat");
                MsgPack.Escrever(ms, new Dictionary<string, object> { ["text"] = texto });
                socket.Enviar(ms.ToArray());
            }
        }

        void Sistema(string texto) => Adicionar(new Linha { texto = texto, hora = DateTime.Now.ToString("HH:mm"), sistema = true });

        void Adicionar(Linha l)
        {
            Linhas.Add(l);
            if (Linhas.Count > MaxLinhas) Linhas.RemoveAt(0);
            Novidade?.Invoke();
        }

        static string Hora(string iso) => DateTime.TryParse(iso, out var d) ? d.ToLocalTime().ToString("HH:mm") : DateTime.Now.ToString("HH:mm");
    }
}
