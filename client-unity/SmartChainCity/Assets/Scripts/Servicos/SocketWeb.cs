// WebSocket binário para o chat do bairro: no Editor e no PC, o ClientWebSocket do .NET; no navegador (WebGL), onde
// o .NET não tem socket, o WebSocket do próprio navegador pela ponte Plugins/WebGL/SccPonte.jslib. Os eventos chegam
// no quadro (Update), na thread do Unity.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace SmartChainCity.Servicos
{
    public sealed class SocketWeb : IDisposable
    {
        public event Action Abriu;
        public event Action<byte[]> Recebeu;
        public event Action<string> Fechou;

        public bool Aberto { get; private set; }

        readonly ConcurrentQueue<Action> fila = new ConcurrentQueue<Action>();

        /// <summary>Chame a cada quadro: entrega os eventos na thread do Unity.</summary>
        public void Despachar()
        {
            while (fila.TryDequeue(out var a)) a();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int SccSocketAbrir(string url);
        [DllImport("__Internal")] static extern void SccSocketEnviar(int id, byte[] dados, int tamanho);
        [DllImport("__Internal")] static extern void SccSocketFechar(int id);

        static readonly Dictionary<int, SocketWeb> abertos = new Dictionary<int, SocketWeb>();
        int id = -1;

        public void Conectar(string url)
        {
            id = SccSocketAbrir(url);
            abertos[id] = this;
            PonteWebGL.Garantir();
        }

        public void Enviar(byte[] dados)
        {
            if (Aberto) SccSocketEnviar(id, dados, dados.Length);
        }

        public void Dispose()
        {
            if (id < 0) return;
            SccSocketFechar(id);
            abertos.Remove(id);
            id = -1;
            Aberto = false;
        }

        /// <summary>Chamado pela ponte (PonteWebGL): "id|evento|base64".</summary>
        internal static void DoNavegador(string msg)
        {
            var p = msg.Split(new[] { '|' }, 3);
            if (p.Length < 2 || !int.TryParse(p[0], out var i) || !abertos.TryGetValue(i, out var s)) return;
            switch (p[1])
            {
                case "abriu":
                    s.Aberto = true;
                    s.fila.Enqueue(() => s.Abriu?.Invoke());
                    break;
                case "dados":
                    var bytes = Convert.FromBase64String(p.Length > 2 ? p[2] : "");
                    s.fila.Enqueue(() => s.Recebeu?.Invoke(bytes));
                    break;
                case "fechou":
                    s.Aberto = false;
                    var motivo = p.Length > 2 ? p[2] : "";
                    s.fila.Enqueue(() => s.Fechou?.Invoke(motivo));
                    abertos.Remove(i);
                    break;
            }
        }
#else
        ClientWebSocket ws;
        CancellationTokenSource cancela;

        public void Conectar(string url)
        {
            ws = new ClientWebSocket();
            cancela = new CancellationTokenSource();
            _ = Rodar(url, ws, cancela.Token);
        }

        async Task Rodar(string url, ClientWebSocket s, CancellationToken ct)
        {
            try
            {
                await s.ConnectAsync(new Uri(url), ct);
                Aberto = true;
                fila.Enqueue(() => Abriu?.Invoke());
                var buf = new byte[64 * 1024];
                var msg = new List<byte>();
                while (s.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    var r = await s.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    for (var k = 0; k < r.Count; k++) msg.Add(buf[k]);
                    if (!r.EndOfMessage) continue;
                    var dados = msg.ToArray();
                    msg.Clear();
                    fila.Enqueue(() => Recebeu?.Invoke(dados));
                }
                Aberto = false;
                var motivo = s.CloseStatusDescription ?? "";
                fila.Enqueue(() => Fechou?.Invoke(motivo));
            }
            catch (Exception e)
            {
                Aberto = false;
                if (!ct.IsCancellationRequested) fila.Enqueue(() => Fechou?.Invoke(e.Message));
            }
        }

        public void Enviar(byte[] dados)
        {
            if (!Aberto) return;
            _ = ws.SendAsync(new ArraySegment<byte>(dados), WebSocketMessageType.Binary, true, cancela.Token);
        }

        public void Dispose()
        {
            Aberto = false;
            try { cancela?.Cancel(); } catch { /* já fechado */ }
            try { ws?.Abort(); ws?.Dispose(); } catch { /* já fechado */ }
            ws = null;
        }
#endif
    }
}
