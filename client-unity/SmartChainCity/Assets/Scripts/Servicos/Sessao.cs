// A sessão do jogador, como no painel "Jogo" do mapa web (servidor.js): entra com um código de 6 dígitos mandado
// por e-mail (no MVP local, o código sai no log do gateway) e, logado, lê o avatar (game-core) e os saldos THALER e
// SCITY (economy). Quem decide é o servidor (ADR-0002): aqui nada é simulado.
//
// O login por carteira (SIWE) fica para a etapa seguinte: no navegador, a MetaMask; no PC, a WalletConnect.
//
// PREMISSAS: o captcha do gateway é o do ALTCHA (SHA-256 de salt + número, até `maxnumber`), resolvido aqui como no
// mapa web; o token fica guardado no aparelho (PlayerPrefs) até expirar ou o jogador sair.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace SmartChainCity.Servicos
{
    public class Sessao : MonoBehaviour
    {
        const string ChaveToken = "scc-sessao-token", ChaveEmail = "scc-sessao-email", ChaveValidade = "scc-sessao-validade";

        public static Sessao Atual { get; private set; }

        public string Token { get; private set; }
        public string Email { get; private set; }
        public bool Logado => !string.IsNullOrEmpty(Token);

        /// <summary>Esperando o código (depois de "Enviar código").</summary>
        public bool AguardandoCodigo { get; private set; }
        public bool Ocupado { get; private set; }
        public string Mensagem { get; set; }

        // O que o servidor diz do jogador.
        /// <summary>A raridade do avatar (o game-core não dá nome ao avatar).</summary>
        public string AvatarNome { get; private set; }
        public string AvatarId { get; private set; }
        public string Profissao { get; private set; }
        /// <summary>O código da profissão (job.code), para achar o local de trabalho.</summary>
        public string ProfissaoCodigo { get; private set; }
        public Dictionary<string, object> Atributos { get; private set; }
        public decimal Thaler { get; private set; }
        public decimal Scity { get; private set; }
        public DateTime? Atualizado { get; private set; }

        /// <summary>Mudou alguma coisa (login, saída, dados novos): o chat troca de nome, o HUD redesenha.</summary>
        public event Action Mudou;

        void Awake()
        {
            Atual = this;
            Api.LerParametros();
            var validade = PlayerPrefs.GetString(ChaveValidade, "");
            if (long.TryParse(validade, out var ms) && DateTimeOffset.FromUnixTimeMilliseconds(ms) > DateTimeOffset.UtcNow.AddMinutes(1))
            {
                Token = PlayerPrefs.GetString(ChaveToken, null);
                Email = PlayerPrefs.GetString(ChaveEmail, null);
            }
        }

        void Start()
        {
            if (Logado) StartCoroutine(Atualizar());
        }

        // ------------------------------------------------------------ login por e-mail

        public void EnviarCodigo(string email)
        {
            if (Ocupado) return;
            StartCoroutine(Enviar(email.Trim()));
        }

        IEnumerator Enviar(string email)
        {
            Ocupado = true;
            Mensagem = "Enviando o código...";
            string captcha = null;
            yield return Captcha(c => captcha = c);
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Gateway, "/v1/auth/email/start", "POST", Corpo("email", email, "captcha", captcha), null, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erro;
                yield break;
            }
            Email = email;
            AguardandoCodigo = true;
            Mensagem = "Mandamos um código de 6 dígitos para o seu e-mail (na máquina local, ele sai no log do gateway).";
            Mudou?.Invoke();
        }

        public void Entrar(string codigo)
        {
            if (Ocupado || string.IsNullOrEmpty(Email)) return;
            StartCoroutine(Verificar(codigo.Trim()));
        }

        IEnumerator Verificar(string codigo)
        {
            Ocupado = true;
            Mensagem = "Conferindo o código...";
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Gateway, "/v1/auth/email/verify", "POST", Corpo("email", Email, "code", codigo), null, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erroCodigo == "invalid_code" ? "Código errado ou vencido. Confira e tente de novo." : r.erro;
                yield break;
            }
            Token = Json.Texto(r.dados, "access_token");
            Email = Json.Texto(r.dados, "account.email", Email);
            var validade = DateTimeOffset.UtcNow.AddSeconds(Json.Numero(r.dados, "expires_in", 3600)).ToUnixTimeMilliseconds();
            PlayerPrefs.SetString(ChaveToken, Token);
            PlayerPrefs.SetString(ChaveEmail, Email);
            PlayerPrefs.SetString(ChaveValidade, validade.ToString());
            PlayerPrefs.Save();
            AguardandoCodigo = false;
            Mensagem = null;
            Mudou?.Invoke();
            yield return Atualizar();
        }

        public void Sair()
        {
            Token = null;
            AguardandoCodigo = false;
            AvatarNome = AvatarId = Profissao = null;
            Atributos = null;
            Thaler = Scity = 0;
            Atualizado = null;
            PlayerPrefs.DeleteKey(ChaveToken);
            PlayerPrefs.DeleteKey(ChaveValidade);
            PlayerPrefs.Save();
            Mensagem = null;
            Mudou?.Invoke();
        }

        // ------------------------------------------------------------ avatar e saldos

        /// <summary>Desenvolvimento (como o mapa web): o avatar de teste do game-core, para a conta nova.</summary>
        public void PegarAvatarDeTeste() => StartCoroutine(Acao(Api.Game, "/v1/dev/avatar", "Avatar de teste criado."));

        /// <summary>Desenvolvimento: +1.000 SCITY de teste no ledger (economy).</summary>
        public void Torneira() => StartCoroutine(Acao(Api.Economy, "/v1/dev/faucet", "+1.000 SCITY de teste no ledger."));

        IEnumerator Acao(string baseUrl, string caminho, string ok)
        {
            if (!Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(baseUrl, caminho, "POST", new Dictionary<string, object>(), Token, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erro;
                Mudou?.Invoke();
                yield break;
            }
            yield return Atualizar();
            Mensagem = ok;
        }

        public bool TemAvatar => !string.IsNullOrEmpty(AvatarId);

        public void Recarregar()
        {
            if (Logado && !Ocupado) StartCoroutine(Atualizar());
        }

        IEnumerator Atualizar()
        {
            Ocupado = true;
            Api.Resposta avatars = null, saldos = null;
            yield return Api.Chamar(Api.Game, "/v1/avatars", "GET", null, Token, x => avatars = x);
            yield return Api.Chamar(Api.Economy, "/v1/economy/balances", "GET", null, Token, x => saldos = x);
            Ocupado = false;
            // Token vencido ou recusado: sai, como o mapa web.
            if (avatars.status == 401 || saldos.status == 401)
            {
                Sair();
                Mensagem = "A sessão expirou. Entre de novo.";
                yield break;
            }
            if (avatars.Ok)
            {
                var a = Json.Em(avatars.dados, "avatars.0");
                AvatarId = Json.Texto(a, "id", null);
                AvatarNome = Json.Texto(a, "rarity", null);
                Profissao = Json.Texto(a, "job.label", null);
                ProfissaoCodigo = Json.Texto(a, "job.code", null);
                Atributos = Json.Em(a, "attributes") as Dictionary<string, object>;
            }
            if (saldos.Ok)
                foreach (var b in Json.Lista(saldos.dados, "balances"))
                {
                    var valor = Valor(Json.Texto(b, "amount", "0"), (int)Json.Numero(b, "decimals", 0));
                    var moeda = Json.Texto(b, "currency");
                    if (moeda == "THALER") Thaler = valor;
                    else if (moeda == "SCITY") Scity = valor;
                }
            Mensagem = !avatars.Ok ? avatars.erro : !saldos.Ok ? saldos.erro : null;
            Atualizado = DateTime.Now;
            Mudou?.Invoke();
        }

        /// <summary>"12500" com 2 casas → 125,00 (o valor vem como texto inteiro, sem float).</summary>
        static decimal Valor(string inteiro, int casas)
        {
            if (!decimal.TryParse(inteiro, out var v)) return 0;
            for (var k = 0; k < casas; k++) v /= 10;
            return v;
        }

        static Dictionary<string, object> Corpo(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (var i = 0; i + 1 < kv.Length; i += 2)
                if (kv[i + 1] != null) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        // ------------------------------------------------------------ captcha

        /// <summary>Resolve o desafio do gateway (null se o captcha está desligado), em base64, como o mapa web.</summary>
        IEnumerator Captcha(Action<string> pronto)
        {
            Api.Resposta c = null;
            yield return Api.Chamar(Api.Gateway, "/v1/auth/captcha", "GET", null, null, x => c = x);
            if (c == null || !c.Ok || !(Json.Em(c.dados, "enabled") is bool ligado) || !ligado)
            {
                pronto(null);
                yield break;
            }
            var salt = Json.Texto(c.dados, "salt");
            var desafio = Json.Texto(c.dados, "challenge");
            var max = (int)Json.Numero(c.dados, "maxnumber", 1000000);
            using (var sha = SHA256.Create())
            {
                for (var n = 0; n <= max; n++)
                {
                    var h = sha.ComputeHash(Encoding.ASCII.GetBytes(salt + n));
                    var hex = new StringBuilder(64);
                    foreach (var x in h) hex.Append(x.ToString("x2"));
                    if (hex.ToString() == desafio)
                    {
                        var prova = Json.Escrever(new Dictionary<string, object>
                        {
                            ["algorithm"] = Json.Texto(c.dados, "algorithm"), ["challenge"] = desafio, ["number"] = n,
                            ["salt"] = salt, ["signature"] = Json.Texto(c.dados, "signature"),
                        });
                        pronto(Convert.ToBase64String(Encoding.UTF8.GetBytes(prova)));
                        yield break;
                    }
                    // No navegador não há thread: devolve a vez à tela a cada 5 mil tentativas.
                    if (n % 5000 == 4999) yield return null;
                }
            }
            pronto(null);
        }
    }
}
