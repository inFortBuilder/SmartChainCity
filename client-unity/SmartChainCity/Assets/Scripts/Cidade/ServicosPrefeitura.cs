// Os serviços pedidos à Prefeitura e os agendamentos de atendimento, do jogador: o que o app da Prefeitura (no celular)
// mostra e o que os guichês do Centro Administrativo (PredioAdministrativo) criam e consultam.
//
// Por enquanto tudo fica no aparelho (PlayerPrefs: o localStorage no navegador), separado por conta (a carteira, ou
// "convidado" sem login). O andamento de um protocolo é simulado pelo tempo: recebido, em análise e concluído. Quando
// os serviços do jogo tiverem a Prefeitura, este registro passa a ler e gravar no servidor, com a mesma forma.
//
// PREMISSAS: em análise 2 min depois do pedido e concluído 8 min depois (o tempo do jogo corre mais rápido que o real);
// agendamento de segunda a sexta, das 8h às 16h30, a cada 30 min, nos próximos 7 dias úteis; uns horários já
// ocupados (sorteio fixo pelo órgão, dia e hora).
using System;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public static class ServicosPrefeitura
    {
        [Serializable]
        public class Protocolo
        {
            public string numero;
            public int andar;
            public string servico;
            public int guiche;
            public string atendente;
            public long criado; // ms desde 1970 (UTC)
            public bool agendado; // veio de um agendamento
        }

        [Serializable]
        public class Agendamento
        {
            public string codigo;
            public int andar;
            public string servico;
            public long quando; // ms desde 1970 (UTC), o horário marcado
            public bool atendido, cancelado;
        }

        [Serializable]
        class Dados
        {
            public List<Protocolo> protocolos = new List<Protocolo>();
            public List<Agendamento> agendamentos = new List<Agendamento>();
        }

        static Dados dados;
        static string chaveCarregada;

        /// <summary>A conta dona dos registros: a carteira do jogador logado, ou "convidado".</summary>
        static string Chave()
        {
            var s = Sessao.Atual;
            var conta = s != null && s.Logado && !string.IsNullOrEmpty(s.Carteira) ? s.Carteira.ToLowerInvariant() : "convidado";
            return "scc-prefeitura:" + conta;
        }

        static Dados D
        {
            get
            {
                var chave = Chave();
                if (dados == null || chaveCarregada != chave)
                {
                    chaveCarregada = chave;
                    try { dados = JsonUtility.FromJson<Dados>(PlayerPrefs.GetString(chave, "")) ?? new Dados(); }
                    catch { dados = new Dados(); }
                }
                return dados;
            }
        }

        static void Gravar()
        {
            PlayerPrefs.SetString(chaveCarregada, JsonUtility.ToJson(dados));
            PlayerPrefs.Save();
        }

        public static long Agora => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        /// <summary>O fuso do jogador (o do navegador), em minutos inteiros (o DateTimeOffset não aceita fração).</summary>
        static TimeSpan Fuso() => TimeSpan.FromMinutes(Math.Round((PonteWebGL.Agora() - DateTime.UtcNow).TotalMinutes));

        public static DateTime Local(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(Fuso()).DateTime;

        public static IReadOnlyList<Protocolo> Protocolos => D.protocolos;
        public static IReadOnlyList<Agendamento> Agendamentos => D.agendamentos;

        // ------------------------------------------------------------ protocolos

        /// <summary>Registra o serviço pedido num guichê e devolve o protocolo (ano-andar-sequência).</summary>
        public static Protocolo Registrar(int andar, string servico, int guiche, string atendente, bool agendado = false)
        {
            var p = new Protocolo
            {
                numero = $"{PonteWebGL.Agora():yyyy}{andar:00}-{D.protocolos.Count + 1:0000}",
                andar = andar,
                servico = servico,
                guiche = guiche,
                atendente = atendente,
                criado = Agora,
                agendado = agendado,
            };
            D.protocolos.Insert(0, p);
            Gravar();
            return p;
        }

        public static readonly string[] Etapas = { "Recebido", "Em análise", "Concluído" };

        /// <summary>A etapa do protocolo agora (0 recebido, 1 em análise, 2 concluído) e quando cada uma começa.</summary>
        public static int Etapa(Protocolo p)
        {
            var min = (Agora - p.criado) / 60000.0;
            return min >= 8 ? 2 : min >= 2 ? 1 : 0;
        }

        public static long InicioDaEtapa(Protocolo p, int etapa) => p.criado + (etapa == 0 ? 0 : etapa == 1 ? 2 : 8) * 60000L;

        // ------------------------------------------------------------ agendamentos

        /// <summary>Os próximos 7 dias úteis (o de hoje entra se ainda houver horário).</summary>
        public static List<DateTime> Dias()
        {
            var hoje = PonteWebGL.Agora().Date;
            var dias = new List<DateTime>();
            for (var d = hoje; dias.Count < 7; d = d.AddDays(1))
            {
                if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) continue;
                if (Horarios(d).Count == 0) continue;
                dias.Add(d);
            }
            return dias;
        }

        /// <summary>Os horários de um dia (8h às 16h30, de 30 em 30 min), sem os que já passaram.</summary>
        public static List<DateTime> Horarios(DateTime dia)
        {
            var agora = PonteWebGL.Agora();
            var h = new List<DateTime>();
            for (var m = 8 * 60; m <= 16 * 60 + 30; m += 30)
            {
                var t = dia.Date.AddMinutes(m);
                if (t > agora.AddMinutes(15)) h.Add(t);
            }
            return h;
        }

        /// <summary>O horário já está tomado: por outro cidadão (sorteio fixo) ou por um agendamento do jogador no mesmo órgão.</summary>
        public static bool Ocupado(int andar, DateTime t)
        {
            var semente = andar * 7919 + t.Year * 373 + t.DayOfYear * 97 + t.Hour * 13 + t.Minute;
            if (((semente * 2654435761u) >> 16) % 100 < 35) return true;
            return D.agendamentos.Any(a => !a.cancelado && !a.atendido && a.andar == andar && Math.Abs(Local(a.quando).Subtract(t).TotalMinutes) < 1);
        }

        public static Agendamento Agendar(int andar, string servico, DateTime local)
        {
            var utc = new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Fuso()).ToUnixTimeMilliseconds();
            var a = new Agendamento
            {
                codigo = $"AG-{andar:00}{local:MMdd}-{local:HHmm}",
                andar = andar,
                servico = servico,
                quando = utc,
            };
            D.agendamentos.Add(a);
            D.agendamentos.Sort((x, y) => x.quando.CompareTo(y.quando));
            Gravar();
            return a;
        }

        public static void Cancelar(Agendamento a)
        {
            a.cancelado = true;
            Gravar();
        }

        /// <summary>Os agendamentos que ainda valem (não atendidos, não cancelados, até 1 h depois do horário).</summary>
        public static IEnumerable<Agendamento> Proximos() =>
            D.agendamentos.Where(a => !a.cancelado && !a.atendido && a.quando > Agora - 3600000L);

        /// <summary>O agendamento de hoje no órgão do andar (até 1 h antes ou depois do horário), ou null.</summary>
        public static Agendamento DeHoje(int andar)
        {
            var agora = Agora;
            return Proximos().FirstOrDefault(a => a.andar == andar && Math.Abs(a.quando - agora) <= 3600000L);
        }

        /// <summary>O atendimento agendado aconteceu: o agendamento sai da lista e vira protocolo.</summary>
        public static Protocolo Atender(Agendamento a, int guiche, string atendente)
        {
            a.atendido = true;
            Gravar();
            return Registrar(a.andar, a.servico, guiche, atendente, true);
        }
    }
}
