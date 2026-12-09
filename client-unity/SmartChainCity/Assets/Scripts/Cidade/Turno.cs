// O turno de trabalho do avatar, para o app Trabalho do Celular: o último turno, os modos de ir ao trabalho e a
// viagem de ônibus que ainda vale como a ida (o turno de ônibus sai sem a tarifa: a passagem já foi paga no ponto).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using SmartChainCity.Servicos;

namespace SmartChainCity.Cidade
{
    public sealed class Turno
    {
        public sealed class Modo
        {
            public string codigo, rotulo;
            public int atraso;
            public decimal tarifa;
            public bool precisaCarro, precisaSkate;
        }

        public readonly List<Modo> Modos = new List<Modo>();
        public string Escolhido = "a_pe";
        public bool Ocupado { get; private set; }
        public string Mensagem;

        /// <summary>O turno mais recente: "running" ou "done", com o fim e o ganho.</summary>
        public string Situacao { get; private set; }
        public DateTime? Fim { get; private set; }
        public int Horas { get; private set; }
        public decimal? Ganho { get; private set; }

        /// <summary>A viagem de ônibus que vale como a ida (pontos de embarque e de descida), até quando.</summary>
        public int? OnibusDe { get; private set; }
        public int? OnibusPara { get; private set; }
        public DateTime? OnibusAte { get; private set; }

        public bool Trabalhando => Situacao == "running" && Fim > DateTime.UtcNow;

        public IEnumerator Atualizar(Sessao s)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta rotina = null, turnos = null, onibus = null;
            if (Modos.Count == 0) yield return Api.Chamar(Api.Game, "/v1/catalog/routine", "GET", null, null, x => rotina = x);
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/shifts", "GET", null, s.Token, x => turnos = x);
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/bus/commute", "GET", null, s.Token, x => onibus = x);
            Ocupado = false;
            if (rotina != null && rotina.Ok)
            {
                foreach (var c in Json.Lista(rotina.dados, "commutes"))
                    Modos.Add(new Modo
                    {
                        codigo = Json.Texto(c, "mode"),
                        rotulo = Json.Texto(c, "label"),
                        atraso = (int)Json.Numero(c, "delay_min"),
                        tarifa = (decimal)Json.Numero(c, "cost") / 100m,
                        precisaCarro = Json.Em(c, "needs_car") is true,
                        precisaSkate = Json.Em(c, "needs_skate") is true,
                    });
            }
            if (turnos != null && turnos.Ok) LerTurno(Json.Em(turnos.dados, "shifts.0"));
            if (onibus != null && onibus.Ok) LerOnibus(onibus.dados);
            Mensagem = turnos != null && !turnos.Ok ? turnos.erro : onibus != null && !onibus.Ok ? onibus.erro : null;
        }

        /// <summary>Começa o turno de `horas` com o modo escolhido; o resultado vai para `Mensagem`.</summary>
        public IEnumerator Comecar(Sessao s, int horas)
        {
            if (!s || !s.Logado || !s.TemAvatar || Ocupado) yield break;
            Ocupado = true;
            Api.Resposta r = null;
            var corpo = new Dictionary<string, object> { ["shift"] = horas, ["commute"] = Escolhido };
            yield return Api.Chamar(Api.Game, $"/v1/avatars/{s.AvatarId}/work", "POST", corpo, s.Token, x => r = x);
            Ocupado = false;
            if (!r.Ok)
            {
                Mensagem = r.erro ?? "Não foi possível falar com o servidor.";
                yield break;
            }
            LerTurno(Json.Em(r.dados, "shift"));
            var deOnibus = Json.Em(r.dados, "commute_bus_trip") != null;
            Mensagem = deOnibus
                ? $"Turno de {horas} h começou. Você veio de ônibus: a ida saiu sem a tarifa."
                : $"Turno de {horas} h começou.";
            if (deOnibus) LimparOnibus();
            s.Recarregar();
        }

        void LerTurno(object t)
        {
            if (t == null)
            {
                Situacao = null;
                return;
            }
            Situacao = Json.Texto(t, "status", null);
            Horas = (int)Json.Numero(t, "hours");
            Fim = Data(Json.Texto(t, "ends_at", null));
            var ganho = Json.Texto(t, "result.thaler", null);
            Ganho = ganho != null && decimal.TryParse(ganho, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c / 100m : (decimal?)null;
        }

        void LerOnibus(object dados)
        {
            var v = Json.Em(dados, "trip");
            if (v == null)
            {
                LimparOnibus();
                return;
            }
            OnibusDe = (int)Json.Numero(v, "from_stop");
            OnibusPara = (int)Json.Numero(v, "to_stop");
            var chegou = Data(Json.Texto(v, "arrived_at", null));
            OnibusAte = chegou?.AddMinutes(Json.Numero(dados, "window_min", 60));
        }

        void LimparOnibus()
        {
            OnibusDe = OnibusPara = null;
            OnibusAte = null;
        }

        static DateTime? Data(string iso) =>
            iso != null && DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : (DateTime?)null;
    }
}
