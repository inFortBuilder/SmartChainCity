// O New Bank no Celular: a conta (game-core /v1/bank), os saldos e o extrato (economy), o depósito, o câmbio
// THALER ↔ SCITY (economy /v1/economy/exchange), o empréstimo e a aplicação. Os valores vêm do servidor; o app só
// mostra e pede. THALER tem 2 casas; SCITY, 18.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Banco
    {
        public sealed class Fator
        {
            public string rotulo;
            public int pontos;
        }

        public sealed class Emprestimo
        {
            public string id, situacao;
            public decimal principal, juros, multa, devido, pago;
            public int jurosBps;
            public DateTime? vence, pagoEm;
            public bool atrasado, calote;
        }

        public sealed class Aplicacao
        {
            public string id, plano, rotulo, situacao;
            public decimal principal, rendimento;
            public int taxaBps;
            public DateTime? vence;
            public bool vencida;
        }

        public sealed class Plano
        {
            public string codigo, rotulo;
            public int dias, taxaBps;
        }

        public sealed class Lancamento
        {
            public string tipo, moeda;
            public decimal valor;
            public DateTime? quando;
        }

        public bool Ocupado { get; private set; }
        public bool Lido { get; private set; }
        public string Mensagem;

        public string Numero { get; private set; }
        public bool TemConta => Numero != null;
        public int Pontos { get; private set; }
        public string Faixa { get; private set; }
        public decimal Limite { get; private set; }
        public int JurosBps { get; private set; }
        public readonly List<Fator> Fatores = new List<Fator>();
        public Emprestimo Aberto { get; private set; }
        public readonly List<Emprestimo> Emprestimos = new List<Emprestimo>();
        public readonly List<Aplicacao> Aplicacoes = new List<Aplicacao>();
        public readonly List<Plano> Planos = new List<Plano>();
        public readonly List<Lancamento> Extrato = new List<Lancamento>();
        public int PrazoDias { get; private set; } = 7;
        public decimal AplicacaoMaxima { get; private set; } = 1000;

        /// <summary>Câmbio: THALER por SCITY e o spread da saída (THALER → SCITY).</summary>
        public double ThalerPorScity { get; private set; }
        public int SpreadSaidaBps { get; private set; }
        public bool CambioLigado => ThalerPorScity > 0;

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta banco = null, regras = null, extrato = null, fx = null;
            yield return Api.Chamar(Api.Game, "/v1/bank", "GET", null, s.Token, x => banco = x);
            if (Planos.Count == 0) yield return Api.Chamar(Api.Game, "/v1/bank/rules", "GET", null, null, x => regras = x);
            yield return Api.Chamar(Api.Economy, "/v1/economy/ledger?limit=8", "GET", null, s.Token, x => extrato = x);
            yield return Api.Chamar(Api.Economy, "/v1/economy/fx", "GET", null, null, x => fx = x);
            Ocupado = false;
            Lido = true;
            if (banco != null && banco.Ok) LerResumo(banco.dados);
            if (regras != null && regras.Ok) LerRegras(regras.dados);
            if (extrato != null && extrato.Ok) LerExtrato(extrato.dados);
            if (fx != null && fx.Ok)
            {
                ThalerPorScity = Json.Numero(fx.dados, "thaler_per_scity");
                SpreadSaidaBps = (int)Json.Numero(fx.dados, "exit_spread_bps");
            }
            Mensagem = banco != null && !banco.Ok ? banco.erro : null;
        }

        public IEnumerator AbrirConta(Sessao s) => Pedir(s, Api.Game, "/v1/bank/account", null, false, _ => "Conta aberta no New Bank. Bem-vindo!");

        /// <summary>Pede `thaler` emprestados (inteiro), até o limite da reputação.</summary>
        public IEnumerator PedirEmprestimo(Sessao s, decimal thaler) =>
            Pedir(s, Api.Game, "/v1/bank/loans", new Dictionary<string, object> { ["amount"] = Centavos(thaler) }, true,
                d => $"Empréstimo liberado: {T(Json.Texto(d, "loan.principal"))} THALER. Devolva {T(Json.Texto(d, "loan.due_now"))} até {Dia(Json.Texto(d, "loan.due_at", null))}.");

        public IEnumerator Quitar(Sessao s) =>
            Aberto == null ? Nada() : Pedir(s, Api.Game, $"/v1/bank/loans/{Aberto.id}/repay", null, false,
                d => $"Empréstimo quitado: {T(Json.Texto(d, "loan.paid"))} THALER. Sua reputação sobe.");

        public IEnumerator Aplicar(Sessao s, string plano, decimal thaler) =>
            Pedir(s, Api.Game, "/v1/bank/investments", new Dictionary<string, object> { ["plan"] = plano, ["amount"] = Centavos(thaler) }, true,
                d => $"Aplicado: {T(Json.Texto(d, "investment.principal"))} THALER até {Dia(Json.Texto(d, "investment.matures_at", null))}.");

        public IEnumerator Resgatar(Sessao s, string id) =>
            Pedir(s, Api.Game, $"/v1/bank/investments/{id}/redeem", null, false, d =>
            {
                var y = Json.Texto(d, "investment.yield_now", "0");
                return y == "0" ? $"Resgatado: {T(Json.Texto(d, "investment.principal"))} THALER (antes do vencimento, sem rendimento)."
                    : $"Resgatado: {T(Json.Texto(d, "investment.principal"))} THALER + {T(y)} de rendimento.";
            });

        /// <summary>Converte `valor` (inteiro) da moeda de origem: "scity_to_thaler" ou "thaler_to_scity".</summary>
        public IEnumerator Converter(Sessao s, string direcao, decimal valor)
        {
            var amount = direcao == "scity_to_thaler" ? Base(valor, 18) : Base(valor, 2);
            return Pedir(s, Api.Economy, "/v1/economy/exchange", new Dictionary<string, object> { ["direction"] = direcao, ["amount"] = amount }, true, d =>
            {
                var c = Json.Em(d, "conversion");
                return direcao == "scity_to_thaler"
                    ? $"Câmbio feito: +{T(Json.Texto(c, "thaler_cents", "0"))} THALER."
                    : $"Câmbio feito: +{S(Json.Texto(c, "scity_wei", "0"))} SCITY.";
            });
        }

        /// <summary>Desenvolvimento: o depósito simulado da ponte (1.000 SCITY de teste), como na aba Jogo do mapa.</summary>
        public IEnumerator DepositoDeTeste(Sessao s) =>
            Pedir(s, Api.Economy, "/v1/dev/faucet", null, false, _ => "Depósito de teste: +1.000 SCITY na sua conta.");

        IEnumerator Pedir(Sessao s, string baseUrl, string caminho, object corpo, bool chave, Func<object, string> ok)
        {
            if (!s || !s.Logado || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            yield return Api.Chamar(baseUrl, caminho, "POST", corpo ?? new Dictionary<string, object>(), s.Token, x => r = x, chave ? Guid.NewGuid().ToString() : null);
            Ocupado = false;
            s.Recarregar();
            yield return Atualizar(s);
            // Depois da leitura, que limpa a mensagem.
            Mensagem = r.Ok ? ok(r.dados) : r.erro ?? "Não foi possível falar com o banco.";
        }

        static IEnumerator Nada()
        {
            yield break;
        }

        void LerResumo(object d)
        {
            Numero = Json.Texto(d, "account.number", null);
            var rep = Json.Em(d, "reputation");
            Pontos = (int)Json.Numero(rep, "score");
            Faixa = Json.Texto(rep, "grade", "—");
            Limite = Thaler(Json.Texto(rep, "loan_limit", "0"));
            JurosBps = (int)Json.Numero(rep, "loan_rate_bps");
            Fatores.Clear();
            foreach (var f in Json.Lista(rep, "factors")) Fatores.Add(new Fator { rotulo = Json.Texto(f, "label"), pontos = (int)Json.Numero(f, "points") });
            var aberto = Json.Em(d, "loan");
            Aberto = aberto == null ? null : LerEmprestimo(aberto);
            Emprestimos.Clear();
            foreach (var l in Json.Lista(d, "loans")) Emprestimos.Add(LerEmprestimo(l));
            Aplicacoes.Clear();
            foreach (var i in Json.Lista(d, "investments"))
                Aplicacoes.Add(new Aplicacao
                {
                    id = Json.Texto(i, "id"),
                    plano = Json.Texto(i, "plan"),
                    rotulo = Json.Texto(i, "label"),
                    situacao = Json.Texto(i, "status"),
                    principal = Thaler(Json.Texto(i, "principal", "0")),
                    rendimento = Thaler(Json.Texto(i, "yield_now", "0")),
                    taxaBps = (int)Json.Numero(i, "rate_bps"),
                    vence = Data(Json.Texto(i, "matures_at", null)),
                    vencida = Json.Em(i, "matured") is true,
                });
        }

        static Emprestimo LerEmprestimo(object l) => new Emprestimo
        {
            id = Json.Texto(l, "id"),
            situacao = Json.Texto(l, "status"),
            principal = Thaler(Json.Texto(l, "principal", "0")),
            juros = Thaler(Json.Texto(l, "interest", "0")),
            multa = Thaler(Json.Texto(l, "late_fee", "0")),
            devido = Thaler(Json.Texto(l, "due_now", "0")),
            pago = Thaler(Json.Texto(l, "paid", "0")),
            jurosBps = (int)Json.Numero(l, "rate_bps"),
            vence = Data(Json.Texto(l, "due_at", null)),
            pagoEm = Data(Json.Texto(l, "paid_at", null)),
            atrasado = Json.Em(l, "late") is true,
            calote = Json.Em(l, "defaulted") is true,
        };

        void LerRegras(object d)
        {
            PrazoDias = (int)Json.Numero(d, "loan.term_days", 7);
            AplicacaoMaxima = Thaler(Json.Texto(d, "investment.max_total", "100000"));
            Planos.Clear();
            foreach (var p in Json.Lista(d, "investment.plans"))
                Planos.Add(new Plano { codigo = Json.Texto(p, "plan"), rotulo = Json.Texto(p, "label"), dias = (int)Json.Numero(p, "days"), taxaBps = (int)Json.Numero(p, "rate_bps") });
        }

        void LerExtrato(object d)
        {
            Extrato.Clear();
            foreach (var e in Json.Lista(d, "entries"))
            {
                var moeda = Json.Texto(e, "currency");
                var v = Json.Texto(e, "amount", "0");
                Extrato.Add(new Lancamento { tipo = Json.Texto(e, "kind"), moeda = moeda, valor = moeda == "SCITY" ? Scity(v) : Thaler(v), quando = Data(Json.Texto(e, "created_at", null)) });
            }
        }

        /// <summary>O nome do lançamento do ledger, para o extrato.</summary>
        public static string NomeLancamento(string kind) => kind switch
        {
            "bank_loan" => "Empréstimo",
            "bank_repay" => "Quitação",
            "bank_invest" => "Aplicação",
            "bank_redeem" => "Resgate",
            "shift_pay" => "Salário do turno",
            "fx_scity_to_thaler" => "Câmbio SCITY → THALER",
            "fx_thaler_to_scity" => "Câmbio THALER → SCITY",
            "dev_faucet" => "Depósito de teste",
            "deposit" or "vault_deposit" => "Depósito",
            "scity_withdrawal" => "Saque",
            "bus_fare" => "Passagem de ônibus",
            "bus_bonus" => "Bônus do ônibus",
            "meal" => "Refeição",
            _ => kind.Replace('_', ' '),
        };

        static string Centavos(decimal thaler) => decimal.Round(thaler * 100m).ToString("0", CultureInfo.InvariantCulture);

        static string Base(decimal valor, int casas)
        {
            var inteiro = decimal.Truncate(valor).ToString("0", CultureInfo.InvariantCulture);
            return inteiro == "0" ? "0" : inteiro + new string('0', casas);
        }

        public static decimal Thaler(string centavos) =>
            centavos != null && decimal.TryParse(centavos, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c / 100m : 0m;

        /// <summary>SCITY (18 casas) para decimal: corta nas 4 casas (o decimal não cabe 10^18 grandes com folga).</summary>
        public static decimal Scity(string wei)
        {
            if (string.IsNullOrEmpty(wei)) return 0;
            var neg = wei.StartsWith("-");
            var s = (neg ? wei.Substring(1) : wei).PadLeft(19, '0');
            var inteiro = s.Substring(0, s.Length - 18);
            var frac = s.Substring(s.Length - 18, 4);
            var v = decimal.Parse(inteiro + "." + frac, CultureInfo.InvariantCulture);
            return neg ? -v : v;
        }

        static string T(string centavos) => Thaler(centavos).ToString("N2", Formato.Br);
        static string S(string wei) => Scity(wei).ToString("N2", Formato.Br);

        static string Dia(string iso) => Data(iso) is DateTime d ? d.ToLocalTime().ToString("dd/MM HH:mm") : "—";

        static DateTime? Data(string iso) =>
            iso != null && DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : (DateTime?)null;
    }
}
