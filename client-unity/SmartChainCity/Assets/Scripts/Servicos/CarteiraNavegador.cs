// A carteira de verdade no PC (e no Editor): o jogo não tem MetaMask, então abre a página carteira-unity.html do site
// no navegador do jogador, e a MetaMask de lá assina a mensagem SIWE. A página devolve a assinatura para cá por um POST
// em http://127.0.0.1:<porta>/, com o código de estado que só este pedido conhece. O jogo é que manda a assinatura ao
// gateway (Sessao.cs), como no login com a carteira de teste.
// - Escuta só no 127.0.0.1, numa porta livre escolhida pelo sistema, e fecha ao receber a resposta (ou ao desistir).
// - O corpo vem como text/plain (sem pré-voo de CORS); a resposta libera qualquer origem, porque a página pode estar
//   no site ou na máquina local, e o código de estado é que separa este pedido de qualquer outro.
//
// PREMISSAS: corpo de até 16 KB; cada conexão tem 10 s para mandar o pedido inteiro.
#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SmartChainCity.Servicos
{
    public sealed class CarteiraNavegador : IDisposable
    {
        const int MaxCorpo = 16 * 1024;

        readonly TcpListener ouvinte;
        readonly CancellationTokenSource parar = new CancellationTokenSource();
        readonly Task<string> espera;

        /// <summary>A porta em que escuta (no 127.0.0.1).</summary>
        public int Porta { get; }
        /// <summary>O código de estado (32 hex) que a página tem de devolver.</summary>
        public string Estado { get; }
        public bool Pronto => espera.IsCompleted;
        /// <summary>O JSON devolvido pela página (com address, message e signature, ou erro), ou null.</summary>
        public string Resultado => espera.Status == TaskStatus.RanToCompletion ? espera.Result : null;

        public CarteiraNavegador()
        {
            var b = new byte[16];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            var sb = new StringBuilder(32);
            foreach (var x in b) sb.Append(x.ToString("x2"));
            Estado = sb.ToString();
            ouvinte = new TcpListener(IPAddress.Loopback, 0);
            ouvinte.Start();
            Porta = ((IPEndPoint)ouvinte.LocalEndpoint).Port;
            espera = Task.Run(Ouvir);
        }

        async Task<string> Ouvir()
        {
            while (!parar.IsCancellationRequested)
            {
                TcpClient cliente;
                try { cliente = await ouvinte.AcceptTcpClientAsync(); }
                catch { return null; } // fechou
                using (cliente)
                {
                    string corpo = null;
                    try { corpo = await Atender(cliente); }
                    catch { /* conexão ruim: espera a próxima */ }
                    if (corpo != null) return corpo;
                }
            }
            return null;
        }

        /// <summary>Lê um pedido HTTP; devolve o corpo quando é o POST com o estado certo.</summary>
        async Task<string> Atender(TcpClient cliente)
        {
            var s = cliente.GetStream();
            s.ReadTimeout = 10000;
            var buf = new byte[MaxCorpo + 4096];
            var n = 0;
            var fimCabecalho = -1;
            var prazo = DateTime.UtcNow.AddSeconds(10);
            while (fimCabecalho < 0)
            {
                if (n == buf.Length || DateTime.UtcNow > prazo) return null;
                var lidos = await s.ReadAsync(buf, n, buf.Length - n);
                if (lidos <= 0) return null;
                n += lidos;
                fimCabecalho = Indice(buf, n);
            }
            var cabecalho = Encoding.ASCII.GetString(buf, 0, fimCabecalho);
            var linhas = cabecalho.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var metodo = linhas[0].Split(' ')[0];
            if (metodo == "OPTIONS")
            {
                await Responder(s, "204 No Content", "");
                return null;
            }
            if (metodo != "POST")
            {
                await Responder(s, "404 Not Found", "");
                return null;
            }
            var tamanho = 0;
            foreach (var l in linhas)
                if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(15).Trim(), out tamanho);
            if (tamanho <= 0 || tamanho > MaxCorpo)
            {
                await Responder(s, "413 Payload Too Large", "");
                return null;
            }
            var inicio = fimCabecalho + 4;
            while (n - inicio < tamanho)
            {
                if (DateTime.UtcNow > prazo) return null;
                var lidos = await s.ReadAsync(buf, n, Math.Min(buf.Length - n, inicio + tamanho - n));
                if (lidos <= 0) return null;
                n += lidos;
            }
            var corpo = Encoding.UTF8.GetString(buf, inicio, tamanho);
            object json;
            try { json = Json.Ler(corpo); } catch { json = null; }
            if (Json.Texto(json, "estado") != Estado)
            {
                await Responder(s, "403 Forbidden", "estado");
                return null;
            }
            await Responder(s, "200 OK", "ok");
            return corpo;
        }

        static int Indice(byte[] b, int n)
        {
            for (var i = 3; i < n; i++)
                if (b[i - 3] == '\r' && b[i - 2] == '\n' && b[i - 1] == '\r' && b[i] == '\n') return i - 3;
            return -1;
        }

        static async Task Responder(NetworkStream s, string status, string texto)
        {
            var corpo = Encoding.UTF8.GetBytes(texto);
            var cab = $"HTTP/1.1 {status}\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Methods: POST, OPTIONS\r\n" +
                      $"Access-Control-Allow-Headers: Content-Type\r\nAccess-Control-Allow-Private-Network: true\r\n" +
                      $"Content-Type: text/plain; charset=utf-8\r\nContent-Length: {corpo.Length}\r\nConnection: close\r\n\r\n";
            var c = Encoding.ASCII.GetBytes(cab);
            await s.WriteAsync(c, 0, c.Length);
            if (corpo.Length > 0) await s.WriteAsync(corpo, 0, corpo.Length);
        }

        public void Dispose()
        {
            parar.Cancel();
            try { ouvinte.Stop(); } catch { /* já fechado */ }
        }
    }
}
#endif
