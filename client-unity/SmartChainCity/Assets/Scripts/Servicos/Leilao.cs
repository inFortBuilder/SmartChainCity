// O Mercado (aba Leilões), como no mapa web (mercado.js): os leilões abertos vêm do chain-indexer, e o lance é uma
// transação da carteira do jogador no contrato Marketplace (ele paga o gás). No navegador, a ponte
// (Plugins/WebGL/SccPonte.jslib) usa a carteira do mapa web: a MetaMask ou, na máquina local, a carteira de teste no
// anvil. No PC, por enquanto, só a lista: a assinatura fica para a etapa da carteira (WalletConnect).
//
// Também lista o que está à venda a preço fixo (só a lista; a compra é a mesma transação, na etapa seguinte).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace SmartChainCity.Servicos
{
    public class Leilao : MonoBehaviour
    {
        public sealed class Item
        {
            public string id, rotulo, preco, situacao, minimo;
            public int lote = -1;
            public bool terminou, seu, lidera;
        }

        public readonly List<Item> Leiloes = new List<Item>();
        public readonly List<Item> AVenda = new List<Item>();
        public string Mercado { get; private set; }
        public bool Carregando { get; private set; }
        public string Mensagem { get; set; }
        public bool Ocupado { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SccLance(string mercado, string leilao, string valor);
        public static bool PodeAssinar => true;
#else
        public static bool PodeAssinar => false;
#endif

        void OnEnable() => PonteWebGL.RespostaDoLance += Respondeu;
        void OnDisable() => PonteWebGL.RespostaDoLance -= Respondeu;

        public void Atualizar()
        {
            if (!Carregando) StartCoroutine(Ler());
        }

        IEnumerator Ler()
        {
            Carregando = true;
            Api.Resposta listagens = null, leiloes = null;
            yield return Api.Chamar(Api.Indexer, "/v1/market/listings", "GET", null, null, x => listagens = x);
            yield return Api.Chamar(Api.Indexer, "/v1/market/auctions", "GET", null, null, x => leiloes = x);
            Carregando = false;
            if (!leiloes.Ok && leiloes.erroCodigo == "offline")
            {
                Mensagem = $"O chain-indexer ({Api.Indexer}) não respondeu.";
                Leiloes.Clear();
                AVenda.Clear();
                yield break;
            }
            Mercado = Json.Texto(listagens?.dados, "marketplace", Mercado);
            Leiloes.Clear();
            foreach (var a in Json.Lista(leiloes.dados, "auctions"))
            {
                var maior = Json.Texto(a, "highest_bid_wei", null);
                var bids = (int)Json.Numero(a, "bids");
                Leiloes.Add(new Item
                {
                    id = Json.Texto(a, "auction_id"),
                    rotulo = Rotulo(Json.Lista(a, "items"), out var lote),
                    lote = lote,
                    preco = string.IsNullOrEmpty(maior) ? $"a partir de {Scity(Json.Texto(a, "start_price_wei", "0"))} SCITY" : $"{Scity(maior)} SCITY",
                    minimo = Scity(Json.Texto(a, "minimum_bid_wei", "0")).Replace(".", ""),
                    terminou = Json.Em(a, "ended") is bool t && t,
                    situacao = $"{bids} lance{(bids == 1 ? "" : "s")} · {(Json.Em(a, "ended") is bool e && e ? "terminou" : "termina em " + Falta(Json.Texto(a, "ends_at")))}",
                });
            }
            AVenda.Clear();
            foreach (var l in Json.Lista(listagens?.dados, "listings"))
                AVenda.Add(new Item
                {
                    id = Json.Texto(l, "listing_id"), rotulo = Rotulo(Json.Lista(l, "items"), out var lote), lote = lote,
                    preco = $"{Scity(Json.Texto(l, "price_wei", "0"))} SCITY",
                });
            Mensagem = Leiloes.Count == 0 ? "Nenhum leilão aberto." : null;
        }

        /// <summary>Dá o lance (no navegador, pela carteira). `valor` em SCITY, como "12,5".</summary>
        public void DarLance(Item a, string valor)
        {
            if (Ocupado) return;
            if (!PodeAssinar)
            {
                Mensagem = "Para dar lance, abra o jogo no navegador: a carteira (MetaMask ou a de teste) assina a transação.";
                return;
            }
            if (string.IsNullOrEmpty(Mercado))
            {
                Mensagem = "Sem o endereço do Mercado (o chain-indexer não respondeu).";
                return;
            }
            Ocupado = true;
            Mensagem = "Confirme o lance na carteira...";
#if UNITY_WEBGL && !UNITY_EDITOR
            PonteWebGL.Garantir();
            SccLance(Mercado, a.id, valor);
#endif
        }

        void Respondeu(bool ok, string texto)
        {
            Ocupado = false;
            Mensagem = texto;
            if (ok) Atualizar();
        }

        // ------------------------------------------------------------ texto

        /// <summary>"Lote PIT-000123" (o tokenId do LandNFT é cidade << 32 | lote), ou a coleção e o token.</summary>
        static string Rotulo(List<object> itens, out int lote)
        {
            lote = -1;
            var partes = new List<string>();
            foreach (var it in itens)
            {
                var colecao = Json.Texto(it, "collection");
                var token = Json.Texto(it, "token_id", "0");
                if (colecao == "LandNFT" && BigInteger.TryParse(token, out var t))
                {
                    lote = (int)(t & 0xffffffff);
                    partes.Add($"Lote PIT-{lote + 1:000000}");
                }
                else partes.Add($"{colecao} #{token}");
            }
            return string.Join(" + ", partes) + (itens.Count > 1 ? " (combo)" : "");
        }

        /// <summary>wei (texto) → "1.234,50".</summary>
        static string Scity(string wei)
        {
            if (!BigInteger.TryParse(wei, out var w)) return "0,00";
            var centavos = (decimal)(w / BigInteger.Pow(10, 14)) / 10000m;
            return centavos.ToString("N2", Formato.Br);
        }

        static string Falta(string iso)
        {
            if (!DateTime.TryParse(iso, out var fim)) return "?";
            var ms = (fim.ToUniversalTime() - DateTime.UtcNow).TotalMinutes;
            if (ms <= 0) return "terminou";
            var min = (int)Math.Ceiling(ms);
            if (min < 60) return $"{min} min";
            var h = min / 60;
            return h < 48 ? $"{h} h {min % 60} min" : $"{h / 24} dias";
        }
    }
}
