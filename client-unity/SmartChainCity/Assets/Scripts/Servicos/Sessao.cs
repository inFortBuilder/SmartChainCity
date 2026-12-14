// A sessão do jogador, como no painel "Jogo" do mapa web (servidor.js): entra com um código de 6 dígitos mandado
// por e-mail (no MVP local, o código sai no log do gateway) e, logado, lê o avatar (game-core) e os saldos THALER e
// SCITY (economy). Quem decide é o servidor (ADR-0002): aqui nada é simulado.
//
// Na máquina local também entra com a carteira de teste (como o "Entrar com carteira de teste" do mapa web): uma chave
// guardada no aparelho assina a mensagem SIWE, e o gateway devolve o mesmo token do login por e-mail. No navegador, a
// ponte (SccPonte.jslib) assina com a mesma chave do mapa web (a mesma conta); no Editor, um processo Node assina com o
// viem do repositório. A carteira de verdade (MetaMask no navegador, WalletConnect no PC) fica para outra etapa.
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
        // O endereço da carteira com que entrou (público), para o Mercado saber o que é seu depois de reabrir o jogo.
        const string ChaveCarteiraSessao = "scc-sessao-carteira";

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
        /// <summary>A habilitação (autoescola, E3.5): null sem; com a autoescola em curso, o fim dela e Habilitado falso.</summary>
        public DateTime? HabilitacaoEm { get; private set; }
        public bool Habilitado { get; private set; }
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
                var carteira = PlayerPrefs.GetString(ChaveCarteiraSessao, "");
                Carteira = string.IsNullOrEmpty(carteira) ? null : carteira;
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
            Carteira = null;
            Guardar(r, Json.Texto(r.dados, "account.email", Email));
            yield return Atualizar();
        }

        public void Sair()
        {
            Token = null;
            Carteira = null;
            AguardandoCodigo = false;
            AvatarNome = AvatarId = Profissao = null;
            Atributos = null;
            HabilitacaoEm = null;
            Habilitado = false;
            Thaler = Scity = 0;
            Atualizado = null;
            PlayerPrefs.DeleteKey(ChaveToken);
            PlayerPrefs.DeleteKey(ChaveValidade);
            PlayerPrefs.DeleteKey(ChaveCarteiraSessao);
            PlayerPrefs.Save();
            Mensagem = null;
            Mudou?.Invoke();
        }

        // ------------------------------------------------------------ carteira de teste (SIWE)

        /// <summary>A carteira de teste existe aqui? Só no Editor e no navegador da máquina local (localhost).</summary>
        public static bool CarteiraDeTesteDisponivel
        {
            get
            {
                if (Application.isEditor) return true;
                var url = Application.absoluteURL ?? "";
                return url.Contains("://localhost") || url.Contains("://127.0.0.1");
            }
        }

        /// <summary>O endereço da carteira com que entrou (null no login por e-mail).</summary>
        public string Carteira { get; private set; }

        public void EntrarComCarteiraDeTeste()
        {
            if (Ocupado || !CarteiraDeTesteDisponivel) return;
            StartCoroutine(EntrarCarteira(true));
        }

        /// <summary>
        /// Entra com a carteira de verdade (SIWE, como no mapa web): no navegador, pela MetaMask da página (a ponte); no PC
        /// e no Editor, abrindo a página carteira-unity.html do site no navegador do jogador (CarteiraNavegador.cs).
        /// </summary>
        public void EntrarComMetaMask()
        {
            if (Ocupado) return;
            StartCoroutine(EntrarCarteira(false));
        }

        /// <summary>Para os testes: false não abre o navegador (o teste abre a UrlDaCarteira por conta própria).</summary>
        public static bool AbrirNavegador = true;
        /// <summary>A página aberta no navegador para a MetaMask assinar (no PC), enquanto espera.</summary>
        public string UrlDaCarteira { get; private set; }

        /// <summary>Desiste de esperar a MetaMask (no PC).</summary>
        public void CancelarCarteira() => cancelarCarteira = true;
        bool cancelarCarteira;

        /// <summary>Esperando a assinatura na página do navegador (no PC).</summary>
        public bool EsperandoNavegador { get; private set; }

        IEnumerator EntrarCarteira(bool teste)
        {
            Ocupado = true;
            Mensagem = teste ? "Assinando com a carteira de teste..." : "Assine a entrada na MetaMask...";
            Api.Resposta r = null;
            yield return Api.Chamar(Api.Gateway, "/v1/auth/siwe/nonce", "POST", Corpo(), null, x => r = x);
            if (!r.Ok)
            {
                Ocupado = false;
                Mensagem = r.erro;
                yield break;
            }
            var nonce = Json.Texto(r.dados, "nonce");
            string prova = null, erro = null;
            void Assinou(bool ok, string texto)
            {
                if (ok) prova = texto;
                else erro = texto;
            }
            if (teste) yield return AssinarComCarteiraDeTeste(nonce, "Entrar na Smart Chain City.", Assinou);
            else yield return AssinarComMetaMask(nonce, "Entrar na Smart Chain City.", Assinou);
            if (prova == null)
            {
                Ocupado = false;
                Mensagem = erro ?? (teste ? "A carteira de teste não respondeu." : "A MetaMask não respondeu.");
                yield break;
            }
            var p = Json.Ler(prova);
            string captcha = null;
            yield return Captcha(c => captcha = c);
            yield return Api.Chamar(Api.Gateway, "/v1/auth/siwe/verify", "POST",
                Corpo("message", Json.Texto(p, "message"), "signature", Json.Texto(p, "signature"), "captcha", captcha), null, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erro;
                yield break;
            }
            Carteira = Json.Texto(p, "address");
            // Conta de carteira não tem e-mail: mostra o endereço curto no lugar.
            var email = Json.Texto(r.dados, "account.email", "");
            Guardar(r, string.IsNullOrEmpty(email) ? Curto(Carteira) : email);
            yield return Atualizar();
        }

        static string Curto(string endereco) => string.IsNullOrEmpty(endereco) || endereco.Length < 12 ? endereco : endereco.Substring(0, 6) + "…" + endereco.Substring(endereco.Length - 4);

        /// <summary>Guarda o token do gateway (e-mail ou carteira) e avisa quem desenha.</summary>
        void Guardar(Api.Resposta r, string quem)
        {
            Token = Json.Texto(r.dados, "access_token");
            Email = quem;
            var validade = DateTimeOffset.UtcNow.AddSeconds(Json.Numero(r.dados, "expires_in", 3600)).ToUnixTimeMilliseconds();
            PlayerPrefs.SetString(ChaveToken, Token);
            PlayerPrefs.SetString(ChaveEmail, Email);
            PlayerPrefs.SetString(ChaveValidade, validade.ToString());
            if (string.IsNullOrEmpty(Carteira)) PlayerPrefs.DeleteKey(ChaveCarteiraSessao);
            else PlayerPrefs.SetString(ChaveCarteiraSessao, Carteira);
            PlayerPrefs.Save();
            AguardandoCodigo = false;
            Mensagem = null;
            Mudou?.Invoke();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void SccCarteiraTeste(string nonce, string frase);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void SccCarteiraMetaMask(string nonce, string frase);
#endif

        /// <summary>Quanto se espera a MetaMask (s): no PC, o jogador ainda tem de ir ao navegador.</summary>
        const float EsperaMetaMask = 180f;

        /// <summary>
        /// Assina a mensagem SIWE com a MetaMask. No navegador, pela ponte (a MetaMask da página). No PC e no Editor, abre
        /// a carteira-unity.html do site no navegador do jogador e espera a assinatura voltar pelo 127.0.0.1. Devolve (ok,
        /// json com address, message e signature) ou (falso, mensagem).
        /// </summary>
        IEnumerator AssinarComMetaMask(string nonce, string frase, Action<bool, string> pronto)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            PonteWebGL.Garantir();
            bool? ok = null;
            string texto = null;
            void Resposta(bool o, string t) { ok = o; texto = t; }
            PonteWebGL.RespostaDaCarteira += Resposta;
            SccCarteiraMetaMask(nonce, frase);
            var limite = Time.realtimeSinceStartup + EsperaMetaMask;
            while (ok == null && Time.realtimeSinceStartup < limite) yield return null;
            PonteWebGL.RespostaDaCarteira -= Resposta;
            pronto(ok == true, texto ?? "A MetaMask não respondeu.");
#else
            CarteiraNavegador escuta;
            try { escuta = new CarteiraNavegador(); }
            catch (Exception e)
            {
                pronto(false, "Não deu para esperar a carteira: " + e.Message);
                yield break;
            }
            using (escuta)
            {
                UrlDaCarteira = Api.Site.TrimEnd('/') + "/docs/proposta-cidade-realista/carteira-unity.html" +
                    $"?nonce={UnityEngine.Networking.UnityWebRequest.EscapeURL(nonce)}&frase={UnityEngine.Networking.UnityWebRequest.EscapeURL(frase)}" +
                    $"&porta={escuta.Porta}&estado={escuta.Estado}";
                if (AbrirNavegador) Application.OpenURL(UrlDaCarteira);
                Mensagem = "Assine a entrada na MetaMask, na página que abriu no navegador...";
                EsperandoNavegador = true;
                cancelarCarteira = false;
                var limite = Time.realtimeSinceStartup + EsperaMetaMask;
                while (!escuta.Pronto && !cancelarCarteira && Time.realtimeSinceStartup < limite) yield return null;
                EsperandoNavegador = false;
                UrlDaCarteira = null;
                var json = escuta.Resultado;
                if (json == null)
                {
                    pronto(false, cancelarCarteira ? "Entrada pela MetaMask cancelada." : "A MetaMask não respondeu a tempo: tente de novo.");
                    yield break;
                }
                var obj = Json.Ler(json);
                var erro = Json.Texto(obj, "erro", null);
                if (!string.IsNullOrEmpty(erro))
                {
                    pronto(false, erro);
                    yield break;
                }
                pronto(true, Json.Escrever(new Dictionary<string, object>
                {
                    ["address"] = Json.Texto(obj, "address"),
                    ["message"] = Json.Texto(obj, "message"),
                    ["signature"] = Json.Texto(obj, "signature"),
                }));
            }
#endif
        }

        /// <summary>
        /// Assina a mensagem SIWE com a carteira de teste: no navegador, pela ponte (a chave do mapa web); no Editor, com
        /// um processo Node e o viem do repositório (a chave fica no PlayerPrefs, e passa ao Node por variável de ambiente,
        /// nunca na linha de comando). Devolve (ok, json com address, message e signature) ou (falso, mensagem).
        /// </summary>
        IEnumerator AssinarComCarteiraDeTeste(string nonce, string frase, Action<bool, string> pronto)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            PonteWebGL.Garantir();
            bool? ok = null;
            string texto = null;
            void Resposta(bool o, string t) { ok = o; texto = t; }
            PonteWebGL.RespostaDaCarteira += Resposta;
            SccCarteiraTeste(nonce, frase);
            var limite = Time.realtimeSinceStartup + 30f;
            while (ok == null && Time.realtimeSinceStartup < limite) yield return null;
            PonteWebGL.RespostaDaCarteira -= Resposta;
            pronto(ok == true, texto ?? "A carteira de teste não respondeu.");
#elif UNITY_EDITOR
            const string ChaveCarteira = "scc-carteira-de-teste";
            var pasta = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "..", "services", "gateway"));
            var codigo = string.Join("\n",
                "import { generatePrivateKey, privateKeyToAccount } from 'viem/accounts';",
                "import { createSiweMessage } from 'viem/siwe';",
                "const key = process.env.SCC_CHAVE || generatePrivateKey();",
                "const conta = privateKeyToAccount(key);",
                "const message = createSiweMessage({ address: conta.address, chainId: 97, domain: 'localhost:8081', nonce: process.env.SCC_NONCE, uri: 'http://localhost:8081', version: '1', statement: process.env.SCC_FRASE });",
                "const signature = await conta.signMessage({ message });",
                "process.stdout.write(JSON.stringify({ key, address: conta.address, message, signature }));");
            var info = new System.Diagnostics.ProcessStartInfo("node", "--input-type=module")
            {
                WorkingDirectory = pasta,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            info.EnvironmentVariables["SCC_CHAVE"] = PlayerPrefs.GetString(ChaveCarteira, "");
            info.EnvironmentVariables["SCC_NONCE"] = nonce;
            info.EnvironmentVariables["SCC_FRASE"] = frase;
            System.Threading.Tasks.Task<(int, string, string)> tarefa;
            try
            {
                var proc = System.Diagnostics.Process.Start(info);
                proc.StandardInput.Write(codigo);
                proc.StandardInput.Close();
                tarefa = System.Threading.Tasks.Task.Run(() =>
                {
                    var saida = proc.StandardOutput.ReadToEnd();
                    var erros = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(20000);
                    return (proc.HasExited ? proc.ExitCode : -1, saida, erros);
                });
            }
            catch (Exception e)
            {
                pronto(false, "Sem o Node para a carteira de teste: " + e.Message);
                yield break;
            }
            while (!tarefa.IsCompleted) yield return null;
            var (codigoSaida, json, erro) = tarefa.Result;
            if (codigoSaida != 0 || string.IsNullOrEmpty(json))
            {
                pronto(false, "A carteira de teste falhou: " + (erro ?? "").Split('\n')[0]);
                yield break;
            }
            var obj = Json.Ler(json);
            PlayerPrefs.SetString(ChaveCarteira, Json.Texto(obj, "key"));
            PlayerPrefs.Save();
            pronto(true, Json.Escrever(new Dictionary<string, object>
            {
                ["address"] = Json.Texto(obj, "address"),
                ["message"] = Json.Texto(obj, "message"),
                ["signature"] = Json.Texto(obj, "signature"),
            }));
#else
            pronto(false, "A carteira de teste só existe no navegador da máquina local e no Editor.");
            yield break;
#endif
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
                HabilitacaoEm = DateTime.TryParse(Json.Texto(a, "license.ready_at", null), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var pronto) ? pronto : null;
                Habilitado = Json.Em(a, "license.licensed") is true;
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
