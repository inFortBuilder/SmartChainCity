// Os serviços do jogo, como no mapa web (docs/proposta-cidade-realista/servidor.js): o gateway (login), o economy
// (saldos), o game-core (avatar), o world, o chain-indexer (mercado e leilões) e o realtime (chat do bairro).
// Endereços padrão da máquina local; no navegador, `?gateway=`, `?economy=`... na URL da página trocam cada um.
using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SmartChainCity.Servicos
{
    public static class Api
    {
        public static string Gateway = "http://127.0.0.1:8000";
        public static string Economy = "http://127.0.0.1:8010";
        public static string Game = "http://127.0.0.1:8020";
        public static string World = "http://127.0.0.1:8030";
        public static string Indexer = "http://127.0.0.1:8040";
        public static string Realtime = "http://127.0.0.1:8050";
        /// <summary>O site (o mapa web), onde fica a página da carteira no PC (carteira-unity.html).</summary>
        public static string Site = "http://localhost:8081";
        /// <summary>O SCC Builder, onde o dono do lote monta e compra a casa. Sem parâmetro na URL: o endereço leva a sessão junto.</summary>
        public static string Construtor = "http://localhost:5173/scc-builder/";
        public const string Cidade = "pittsburg";

        static bool lidos;
        static readonly System.Collections.Generic.Dictionary<string, string> parametros = new System.Collections.Generic.Dictionary<string, string>();

        /// <summary>Um parâmetro da URL da página (no navegador), ou null.</summary>
        public static string Parametro(string nome)
        {
            LerParametros();
            return parametros.TryGetValue(nome, out var v) ? v : null;
        }

        /// <summary>No navegador, os parâmetros da URL da página trocam os endereços (como no mapa web).</summary>
        public static void LerParametros()
        {
            if (lidos) return;
            lidos = true;
            var url = Application.absoluteURL;
            var q = url.IndexOf('?');
            if (q < 0) return;
            foreach (var par in url.Substring(q + 1).Split('&'))
            {
                var kv = par.Split('=');
                if (kv.Length != 2) continue;
                var v = UnityWebRequest.UnEscapeURL(kv[1]);
                parametros[kv[0]] = v;
                switch (kv[0])
                {
                    case "gateway": Gateway = v; break;
                    case "economy": Economy = v; break;
                    case "game": Game = v; break;
                    case "world": World = v; break;
                    case "indexer": Indexer = v; break;
                    case "site": Site = v; break;
                    case "realtime": Realtime = v.Split(',')[0]; break;
                }
            }
        }

        /// <summary>Resposta de uma chamada: status HTTP, o JSON lido e, com erro, o código e a mensagem do serviço.</summary>
        public sealed class Resposta
        {
            public long status;
            public object dados;
            public string erroCodigo;
            public string erro;
            public bool Ok => status >= 200 && status < 300 && erro == null;
        }

        /// <summary>Chama `base + caminho` com JSON (corpo opcional), o token (opcional) e a Idempotency-Key (opcional).</summary>
        public static IEnumerator Chamar(string baseUrl, string caminho, string metodo, object corpo, string token, Action<Resposta> pronto, string chave = null)
        {
            LerParametros();
            using (var req = new UnityWebRequest(baseUrl.TrimEnd('/') + caminho, metodo))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                if (corpo != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(Json.Escrever(corpo)));
                    req.SetRequestHeader("Content-Type", "application/json");
                }
                req.SetRequestHeader("Accept", "application/json");
                if (!string.IsNullOrEmpty(token)) req.SetRequestHeader("Authorization", "Bearer " + token);
                if (!string.IsNullOrEmpty(chave)) req.SetRequestHeader("Idempotency-Key", chave);
                req.timeout = 15;
                yield return req.SendWebRequest();
                var r = new Resposta { status = req.responseCode };
                var texto = req.downloadHandler?.text;
                try { r.dados = Json.Ler(texto); }
                catch { r.dados = null; }
                if (req.result == UnityWebRequest.Result.ConnectionError || req.responseCode == 0)
                {
                    r.erroCodigo = "offline";
                    r.erro = $"O serviço ({baseUrl}) não respondeu.";
                }
                else if (req.responseCode >= 400)
                {
                    r.erroCodigo = Json.Texto(r.dados, "error.code", "erro");
                    r.erro = Json.Texto(r.dados, "error.message", $"Erro {req.responseCode}");
                }
                pronto(r);
            }
        }
    }
}
