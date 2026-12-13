// A compra de lote na ficha do mapa, como no servidor.js do mapa web (E4.1 e a venda de lançamento, E4.3).
// - A ficha pergunta ao world como o lote está agora (GET /v1/world/cities/:code/lots/:id): à venda, reservado,
//   vendido ou seu, o bairro aberto e o preço em SCITY. O mapa só tem a foto dos lotes de quando foi gerado.
// - Comprar é um passo do world em três (reserva, cobrança em SCITY no ledger e posse; domain/purchase.ts): o botão
//   pede uma confirmação com o preço antes do POST .../lots/:id/buy. Sem saldo, o world recusa e a reserva é desfeita.
// - Com a venda de lançamento (GET .../sale), a compra só vale na vez do jogador na fila, até o limite por carteira; a
//   ficha mostra a fase, a posição e o botão de entrar na fila (POST .../sale/queue).
//
// PREMISSAS: o id do lote no world é o índice do lote no mapa (o mesmo do ImoveisRua.cs).
using System.Collections;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class CompraLote : MonoBehaviour
    {
        /// <summary>O lote lido do world (-1: nenhum), e o que se sabe dele.</summary>
        public int Lote { get; private set; } = -1;
        public bool Lido { get; private set; }
        public bool Lendo { get; private set; }
        public bool Comprando { get; private set; }
        public string Codigo { get; private set; }
        public string Status { get; private set; } // vacant, reserved, sold
        public bool Meu { get; private set; }
        public bool BairroAberto { get; private set; }
        public string PrecoScity { get; private set; }
        public string Mensagem { get; private set; }
        public bool MensagemOk { get; private set; }

        /// <summary>A venda de lançamento (null: não há, ou acabou).</summary>
        public string Fase { get; private set; }
        public string Fila { get; private set; } // waiting, admitted, expired (null: fora da fila)
        public int Posicao { get; private set; }
        public int Limite { get; private set; }
        public int Comprados { get; private set; }

        public bool AVenda => Lido && Status == "vacant" && BairroAberto && !Meu;
        public bool Lancamento => Fase != null && Fase != "ended";
        public bool MinhaVez => !Lancamento || (Fase == "launch" && Fila == "admitted" && Comprados < Limite);

        /// <summary>Lê o lote `i` (e a venda de lançamento) do world, se ainda não leu.</summary>
        public void Ver(int i, Sessao s)
        {
            if (i == Lote && (Lido || Lendo)) return;
            Lote = i;
            Lido = false;
            Mensagem = null;
            StopAllCoroutines();
            Comprando = false;
            if (i >= 0) StartCoroutine(Ler(i, s));
        }

        /// <summary>Esquece a leitura (para ler de novo na próxima vez que a ficha abrir).</summary>
        public void Esquecer()
        {
            StopAllCoroutines();
            Lote = -1;
            Lido = Lendo = Comprando = false;
            Mensagem = null;
        }

        IEnumerator Ler(int i, Sessao s)
        {
            Lendo = true;
            var token = s && s.Logado ? s.Token : null;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{i}", "GET", null, token, x => r = x);
            if (i != Lote) yield break;
            if (r.Ok)
            {
                var l = Json.Em(r.dados, "lot");
                Codigo = Json.Texto(l, "code");
                Status = Json.Texto(l, "status");
                Meu = Json.Texto(l, "mine") == "True";
                BairroAberto = Json.Texto(l, "district_open") == "True";
                PrecoScity = Json.Texto(l, "price_scity");
            }
            else
            {
                Status = null;
                Mensagem = r.status == 0 ? "O world não respondeu: a ficha mostra o mapa de quando foi gerado." : r.erro;
                MensagemOk = false;
            }
            Fase = Fila = null;
            if (token != null)
            {
                Api.Resposta v = null;
                yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/sale", "GET", null, token, x => v = x);
                if (i != Lote) yield break;
                var sale = v.Ok ? Json.Em(v.dados, "sale") : null;
                if (sale != null)
                {
                    Fase = Json.Texto(sale, "phase");
                    Limite = (int)Json.Numero(sale, "max_lots", 1);
                    var t = Json.Em(v.dados, "me.ticket");
                    Fila = t != null ? Json.Texto(t, "state") : null;
                    Posicao = (int)Json.Numero(t, "position");
                    Comprados = (int)Json.Numero(v.dados, "me.bought");
                }
            }
            Lendo = false;
            Lido = r.Ok;
        }

        /// <summary>Compra o lote lido (o jogador já confirmou o preço).</summary>
        public IEnumerator Comprar(Sessao s)
        {
            if (!s || !s.Logado || !AVenda || Comprando) yield break;
            var i = Lote;
            Comprando = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{i}/buy", "POST", new System.Collections.Generic.Dictionary<string, object>(), s.Token, x => r = x);
            Comprando = false;
            if (i != Lote) yield break;
            if (r.Ok)
            {
                var preco = Json.Texto(r.dados, "purchase.price_scity");
                Mensagem = $"{Json.Texto(r.dados, "lot.code", Codigo)} é seu por {Scity(preco)} SCITY.";
                MensagemOk = true;
            }
            else
            {
                Mensagem = r.erroCodigo switch
                {
                    "insufficient_scity" => "Saldo de SCITY insuficiente para este lote.",
                    "ledger_unavailable" => "A venda de lotes está desligada agora.",
                    _ => r.erro ?? "Não foi possível falar com o world.",
                };
                MensagemOk = false;
            }
            s.Recarregar();
            var msg = Mensagem;
            var ok = MensagemOk;
            Lido = false;
            yield return Ler(i, s);
            Mensagem = msg;
            MensagemOk = ok;
        }

        /// <summary>O SCITY do world (texto com ponto) no formato brasileiro.</summary>
        public static string Scity(string v) => decimal.TryParse(v, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString(d == decimal.Truncate(d) ? "N0" : "N2", Formato.Br) : v;

        /// <summary>Entra na fila da venda de lançamento.</summary>
        public IEnumerator EntrarNaFila(Sessao s)
        {
            if (!s || !s.Logado || Comprando) yield break;
            var i = Lote;
            Comprando = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/sale/queue", "POST", new System.Collections.Generic.Dictionary<string, object>(), s.Token, x => r = x);
            Comprando = false;
            if (i != Lote) yield break;
            var msg = r.Ok ? null : r.erro ?? "Não foi possível entrar na fila.";
            Lido = false;
            yield return Ler(i, s);
            Mensagem = msg;
            MensagemOk = false;
        }
    }
}
