// O Mercado, como no mapa web (mercado.js): as vendas a preço fixo e os leilões vêm do chain-indexer, e comprar,
// cancelar a venda, dar lance, encerrar e cancelar o leilão são transações da carteira do jogador no contrato
// Marketplace (ele paga o gás), pelas regras do mercado-acoes.js do site:
// - no navegador, a ponte (Plugins/WebGL/SccPonte.jslib, SccMercado) importa o módulo e usa a carteira da página (a
//   MetaMask ou, na máquina local, a carteira de teste no anvil);
// - no PC e no Editor, o jogo abre a carteira-unity.html do site com a ação, a carteira de lá assina e a página devolve
//   o resultado pelo 127.0.0.1 (CarteiraNavegador.cs), como no login.
// "Seu" é o que a carteira com que o jogador entrou (Sessao.Carteira) pôs à venda.
//
// Também põe à venda pela ficha do lote (Vender): se a carteira do jogador é dona do lote na blockchain (o
// /v1/chain/owners do chain-indexer), a preço fixo por 7 dias ou em leilão de 1, 3 ou 7 dias, com o imóvel junto (combo)
// se ele também estiver na carteira.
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
            public string id, rotulo, preco, situacao, minimo, precoWei, vendedor;
            public int lote = -1, lances;
            public bool terminou, seu, lidera;
        }

        public readonly List<Item> Leiloes = new List<Item>();
        public readonly List<Item> AVenda = new List<Item>();
        public string Mercado { get; private set; }
        public bool Carregando { get; private set; }
        public string Mensagem { get; set; }
        public bool Ocupado { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SccMercado(string acao, string dados);
#endif

        /// <summary>A página aberta no navegador para a carteira assinar (no PC), enquanto espera.</summary>
        public string UrlDaAcao { get; private set; }
        public bool EsperandoNavegador { get; private set; }
        bool cancelar;
        /// <summary>Desiste de esperar a carteira no navegador (no PC).</summary>
        public void Cancelar() => cancelar = true;
        const float EsperaNavegador = 300f;

        void OnEnable() => PonteWebGL.RespostaDoLance += Respondeu;
        void OnDisable() => PonteWebGL.RespostaDoLance -= Respondeu;

        public void Atualizar()
        {
            if (!Carregando) StartCoroutine(Ler(null));
        }

        /// <summary>
        /// Depois de uma transação: o chain-indexer lê a chain a cada poucos segundos, então a lista é lida de novo
        /// algumas vezes, sem apagar a mensagem do resultado.
        /// </summary>
        IEnumerator DepoisDaTransacao(string mensagem, int lote)
        {
            foreach (var espera in new[] { 2f, 4f, 6f })
            {
                yield return new WaitForSecondsRealtime(espera);
                while (Carregando) yield return null;
                yield return Ler(mensagem);
                // A ficha do lote lê a posse de novo, já com a venda ou o leilão na lista.
                if (lote >= 0 && PosseDoLote.lote == lote && !PosseDoLote.lendo) PosseDoLote = new Posse();
            }
        }

        IEnumerator Ler(string mensagem)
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
            var eu = Sessao.Atual ? Sessao.Atual.Carteira : null;
            bool Meu(object x) => !string.IsNullOrEmpty(eu) && string.Equals(Json.Texto(x, "seller"), eu, StringComparison.OrdinalIgnoreCase);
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
                    vendedor = Json.Texto(a, "seller"),
                    seu = Meu(a),
                    lances = bids,
                    lidera = !string.IsNullOrEmpty(eu) && string.Equals(Json.Texto(a, "highest_bidder"), eu, StringComparison.OrdinalIgnoreCase),
                    situacao = $"{bids} lance{(bids == 1 ? "" : "s")} · {(Json.Em(a, "ended") is bool e && e ? "terminou" : "termina em " + Falta(Json.Texto(a, "ends_at")))}",
                });
            }
            AVenda.Clear();
            foreach (var l in Json.Lista(listagens?.dados, "listings"))
                AVenda.Add(new Item
                {
                    id = Json.Texto(l, "listing_id"), rotulo = Rotulo(Json.Lista(l, "items"), out var lote), lote = lote,
                    preco = $"{Scity(Json.Texto(l, "price_wei", "0"))} SCITY",
                    precoWei = Json.Texto(l, "price_wei", "0"),
                    vendedor = Json.Texto(l, "seller"),
                    seu = Meu(l),
                });
            Mensagem = mensagem ?? (Leiloes.Count == 0 && AVenda.Count == 0 ? "Nada à venda nem em leilão." : null);
        }

        /// <summary>O lote na carteira do jogador, na blockchain (para a ficha do lote).</summary>
        public sealed class Posse
        {
            public int lote = -1;
            public bool lendo, lido, dono;
            /// <summary>O tokenId do lote e o do imóvel dele na carteira (ou null), e os contratos.</summary>
            public string token, imovel, landNft, propertyNft;
            /// <summary>A venda ou o leilão em aberto deste lote, se a carteira já o pôs no mercado.</summary>
            public Item venda, leilao;
        }

        public Posse PosseDoLote { get; private set; } = new Posse();
        public static readonly (int segundos, string rotulo)[] Prazos = { (86400, "1 dia"), (3 * 86400, "3 dias"), (7 * 86400, "7 dias") };

        /// <summary>Lê se a carteira do jogador é dona do lote `lote` na blockchain (uma vez por lote, até Esquecer).</summary>
        public void VerPosse(int lote)
        {
            var carteira = Sessao.Atual ? Sessao.Atual.Carteira : null;
            if (string.IsNullOrEmpty(carteira) || lote < 0) return;
            if (PosseDoLote.lote == lote && (PosseDoLote.lido || PosseDoLote.lendo)) return;
            PosseDoLote = new Posse { lote = lote, lendo = true };
            StartCoroutine(LerPosse(PosseDoLote, carteira));
        }

        /// <summary>Esquece a leitura da posse (para ler de novo na próxima vez).</summary>
        public void EsquecerPosse() => PosseDoLote = new Posse();

        IEnumerator LerPosse(Posse p, string carteira)
        {
            Api.Resposta dono = null, estado = null;
            yield return Api.Chamar(Api.Indexer, $"/v1/chain/owners/{carteira.ToLowerInvariant()}", "GET", null, null, x => dono = x);
            yield return Api.Chamar(Api.Indexer, "/v1/chain/status", "GET", null, null, x => estado = x);
            if (string.IsNullOrEmpty(Mercado) || (Leiloes.Count == 0 && AVenda.Count == 0)) yield return Ler(Mensagem);
            p.token = ((BigInteger.One << 32) | p.lote).ToString();
            p.landNft = Json.Texto(estado?.dados, "contracts.LandNFT", null);
            p.propertyNft = Json.Texto(estado?.dados, "contracts.PropertyNFT", null);
            foreach (var l in Json.Lista(dono?.dados, "lots"))
                if (Json.Texto(l, "token_id") == p.token) p.dono = true;
            foreach (var im in Json.Lista(dono?.dados, "properties"))
                if (Json.Texto(im, "lot_token_id") == p.token) p.imovel = Json.Texto(im, "token_id");
            p.venda = AVenda.Find(x => x.seu && x.lote == p.lote);
            p.leilao = Leiloes.Find(x => x.seu && x.lote == p.lote);
            p.lendo = false;
            p.lido = dono != null && dono.Ok;
        }

        /// <summary>
        /// Põe o lote da posse lida à venda: a preço fixo (7 dias) ou em leilão (`prazo` em segundos), com o imóvel
        /// junto se `combo`. `valor` em SCITY, como "120,5".
        /// </summary>
        public void Vender(bool leilao, string valor, int prazo, bool combo)
        {
            var p = PosseDoLote;
            if (!p.dono || string.IsNullOrEmpty(p.landNft)) return;
            var itens = $"{p.landNft}:{p.token}";
            if (combo && !string.IsNullOrEmpty(p.imovel) && !string.IsNullOrEmpty(p.propertyNft)) itens += $",{p.propertyNft}:{p.imovel}";
            Executar(leilao ? "leiloar" : "vender", new Dictionary<string, string>
            {
                ["valor"] = valor, ["itens"] = itens, ["prazo"] = prazo.ToString(),
                ["rotulo"] = $"o lote PIT-{p.lote + 1:000000}", ["carteira"] = Sessao.Atual ? Sessao.Atual.Carteira : "",
            });
        }

        /// <summary>Dá o lance. `valor` em SCITY, como "12,5".</summary>
        public void DarLance(Item a, string valor) => Agir("lance", a, valor);

        /// <summary>
        /// Uma ação do Mercado no item: "comprar" e "cancelar" (a venda), "lance", "encerrar" e "cancelar-leilao". No
        /// navegador, pela carteira da página; no PC, pela página do site no navegador do jogador.
        /// </summary>
        public void Agir(string acao, Item it, string valor = null)
        {
            if (it == null) return;
            Executar(acao, new Dictionary<string, string> { ["id"] = it.id, ["valor"] = valor ?? "", ["preco"] = it.precoWei ?? "" });
        }

        void Executar(string acao, Dictionary<string, string> dados)
        {
            if (Ocupado) return;
            if (string.IsNullOrEmpty(Mercado))
            {
                Mensagem = "Sem o endereço do Mercado (o chain-indexer não respondeu).";
                return;
            }
            Ocupado = true;
            Mensagem = "Confirme na carteira...";
#if UNITY_WEBGL && !UNITY_EDITOR
            dados["mercado"] = Mercado;
            PonteWebGL.Garantir();
            SccMercado(acao, Json.Escrever(dados));
#else
            StartCoroutine(NoNavegador(acao, dados));
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        IEnumerator NoNavegador(string acao, Dictionary<string, string> dados)
        {
            CarteiraNavegador escuta;
            try { escuta = new CarteiraNavegador(); }
            catch (Exception e)
            {
                Respondeu(false, "Não deu para esperar a carteira: " + e.Message);
                yield break;
            }
            using (escuta)
            {
                string E(string v) => UnityEngine.Networking.UnityWebRequest.EscapeURL(v ?? "");
                var url = new System.Text.StringBuilder(Api.Site.TrimEnd('/') + "/docs/proposta-cidade-realista/carteira-unity.html");
                url.Append($"?acao={E(acao)}&mercado={E(Mercado)}");
                foreach (var kv in dados) url.Append($"&{kv.Key}={E(kv.Value)}");
                url.Append($"&porta={escuta.Porta}&estado={escuta.Estado}");
                UrlDaAcao = url.ToString();
                if (Sessao.AbrirNavegador) Application.OpenURL(UrlDaAcao);
                Mensagem = "Confirme na carteira, na página que abriu no navegador...";
                EsperandoNavegador = true;
                cancelar = false;
                var limite = Time.realtimeSinceStartup + EsperaNavegador;
                while (!escuta.Pronto && !cancelar && Time.realtimeSinceStartup < limite) yield return null;
                EsperandoNavegador = false;
                UrlDaAcao = null;
                var json = escuta.Resultado;
                if (json == null)
                {
                    Respondeu(false, cancelar ? "Cancelado: nada foi assinado por aqui." : "A carteira não respondeu a tempo: tente de novo.");
                    yield break;
                }
                var obj = Json.Ler(json);
                var erro = Json.Texto(obj, "erro", null);
                if (!string.IsNullOrEmpty(erro)) Respondeu(false, erro);
                else Respondeu(true, Json.Texto(obj, "mensagem", "Feito."));
            }
        }
#endif

        void Respondeu(bool ok, string texto)
        {
            Ocupado = false;
            Mensagem = texto;
            if (ok)
            {
                var lote = PosseDoLote.lote;
                PosseDoLote = new Posse();
                StartCoroutine(DepoisDaTransacao(texto, lote));
            }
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
