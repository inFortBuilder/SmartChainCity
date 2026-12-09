// A viagem de ônibus do jogador no street view (LinhasOnibus.cs): no ponto, escolhe o destino (Tab) entre os pontos das
// linhas que param ali; com o ônibus da linha parado no ponto, B embarca. Logado com avatar, paga a passagem no
// game-core (POST /v1/avatars/:id/bus/trips, 1 THALER); chegando ao destino (POST /v1/bus/trips/:id/arrive), ganha o
// bônus do transporte público (+1 THALER do pool P2E, até 5 viagens por dia). Sem login, viaja de graça, sem bônus.
// - Embarcando: o ônibus espera, o avatar anda até a porta da frente e entra; a câmera vai para trás do ônibus.
// - Viajando: o avatar vai junto (escondido); B desce no próximo ponto. No destino, o ônibus espera, o avatar desce
//   pela porta do meio e o bônus aparece no HUD.
//
// PREMISSAS: o ponto vale a até 6 m do avatar; o ônibus parado a até 25 m do ponto; a câmera a 18 m do ônibus.
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public class ViagemOnibus : MonoBehaviour
    {
        public LinhasOnibus linhas;
        public StreetViewCidade streetView;
        public CarroJogador carroJogador;

        const float RaioPonto = 6, Camera = 18, Andar = 1.6f;

        enum Estado { Livre, Pagando, Embarcando, Viajando, Descendo }
        Estado estado;
        PontoOnibus ponto, origem, destino;
        readonly List<(LinhasOnibus.Linha linha, PontoOnibus ponto)> destinos = new List<(LinhasOnibus.Linha, PontoOnibus)>();
        int escolha;
        LinhasOnibus.Onibus bus;
        string viagem; // o id da viagem no game-core (null: visitante)
        bool descerNoProximo;
        float inicio;
        string mensagem;
        float mensagemAte;

        public bool Viajando => estado == Estado.Viajando || estado == Estado.Embarcando || estado == Estado.Descendo;

        void Awake()
        {
            if (!linhas) linhas = FindAnyObjectByType<LinhasOnibus>();
            if (!streetView) streetView = FindAnyObjectByType<StreetViewCidade>();
            if (!carroJogador) carroJogador = FindAnyObjectByType<CarroJogador>();
        }

        Keyboard Teclado => Quarteirao.Jogador.TecladoOcupado != null && Quarteirao.Jogador.TecladoOcupado() ? null : Keyboard.current;

        void Update()
        {
            if (!linhas || !streetView) return;
            if (!streetView.Ativo)
            {
                if (estado != Estado.Livre) { Debug.Log($"[Ônibus] viagem interrompida: saiu do street view ({estado})"); Soltar(null); }
                ponto = null;
                return;
            }
            var j = streetView.jogador;
            var kb = Teclado;
            switch (estado)
            {
                case Estado.Livre:
                    if (carroJogador && (carroJogador.Dirigindo || carroJogador.Embarcando)) { ponto = null; return; }
                    var perto = linhas.PontoPerto(j.transform.position, RaioPonto);
                    if (perto != ponto) { ponto = perto; Destinos(); }
                    if (!ponto || destinos.Count == 0) return;
                    if (kb != null && kb.tabKey.wasPressedThisFrame) escolha = (escolha + 1) % destinos.Count;
                    var b = OnibusNoPonto(ponto, destinos[escolha].linha);
                    if (b != null && kb != null && kb.bKey.wasPressedThisFrame) Embarcar(b);
                    break;
                case Estado.Viajando:
                    if (bus == null || !bus.vivo || !bus.go)
                    {
                        Debug.Log($"[Ônibus] viagem interrompida: ônibus {(bus == null ? "nulo" : bus.vivo ? "sem objeto" : "removido")}");
                        Soltar(null);
                        return;
                    }
                    // O avatar vai junto (para o trânsito e a cidade carregarem em volta do ônibus).
                    j.transform.position = bus.go.transform.position;
                    if (kb != null && kb.bKey.wasPressedThisFrame) descerNoProximo = !descerNoProximo;
                    if (bus.parado >= 0 && bus.parado != origem.indice && (bus.parado == destino.indice || descerNoProximo))
                        StartCoroutine(Descer(linhas.Pontos[bus.parado]));
                    break;
            }
        }

        /// <summary>Os destinos a partir do ponto: os pontos seguintes de cada linha que para nele, na ordem da volta.</summary>
        void Destinos()
        {
            destinos.Clear();
            escolha = 0;
            if (!ponto) return;
            foreach (var l in linhas.Linhas)
            {
                var i = l.paradas.FindIndex(p => p.ponto == ponto);
                if (i < 0) continue;
                for (var k = 1; k < l.paradas.Count; k++)
                {
                    var p = l.paradas[(i + k) % l.paradas.Count].ponto;
                    if (p != ponto) destinos.Add((l, p));
                }
            }
        }

        LinhasOnibus.Onibus OnibusNoPonto(PontoOnibus p, LinhasOnibus.Linha l)
        {
            foreach (var o in linhas.Rodando)
                if (o.vivo && o.linha == l && o.parado == p.indice) return o;
            return null;
        }

        /// <summary>O ônibus mais perto chegando a este ponto (os segundos até ele, pela distância a 8 m/s), para o HUD.</summary>
        float? Chegando(PontoOnibus p, LinhasOnibus.Linha l)
        {
            var w = CidadePittsburg.ParaWeb(p.transform.position);
            float? melhor = null;
            foreach (var o in linhas.Rodando)
            {
                if (!o.vivo || o.linha != l) continue;
                var t = Vector2.Distance(o.pos, w) / 8f;
                if (melhor == null || t < melhor) melhor = t;
            }
            return melhor;
        }

        // ------------------------------------------------------------ embarque

        void Embarcar(LinhasOnibus.Onibus b)
        {
            bus = b;
            bus.segurar = true;
            origem = ponto;
            (var linha, var para) = destinos[escolha];
            destino = para;
            descerNoProximo = false;
            viagem = null;
            var sessao = Sessao.Atual;
            if (sessao && sessao.Logado && sessao.TemAvatar)
            {
                estado = Estado.Pagando;
                var corpo = new Dictionary<string, object> { ["line"] = linha.codigo, ["from"] = origem.indice, ["to"] = destino.indice };
                StartCoroutine(Api.Chamar(Api.Game, $"/v1/avatars/{sessao.AvatarId}/bus/trips", "POST", corpo, sessao.Token, r =>
                {
                    if (estado != Estado.Pagando) return;
                    if (!r.Ok)
                    {
                        bus.segurar = false;
                        bus = null;
                        estado = Estado.Livre;
                        Avisar(Erro(r));
                        return;
                    }
                    viagem = Json.Texto(r.dados, "trip.id", null);
                    sessao.Recarregar();
                    StartCoroutine(Entrar());
                }, System.Guid.NewGuid().ToString()));
            }
            else
            {
                Avisar("Sem login: viagem de visitante, de graça e sem bônus.");
                StartCoroutine(Entrar());
            }
        }

        IEnumerator Entrar()
        {
            estado = Estado.Embarcando;
            var j = streetView.jogador;
            j.Preso = true;
            var porta = bus.portas ? bus.portas.Entrada(0) : bus.go.transform.position + bus.go.transform.right * 2f;
            yield return Caminhar(j, porta);
            // Entra pela porta: some dentro do ônibus.
            Esconder(j, true);
            inicio = Time.time;
            StreetViewCidade.AlvoExtra = bus.go.transform;
            StreetViewCidade.DistanciaExtra = Camera;
            bus.segurar = false;
            estado = Estado.Viajando;
        }

        IEnumerator Descer(PontoOnibus onde)
        {
            estado = Estado.Descendo;
            bus.segurar = true;
            var j = streetView.jogador;
            // Espera as portas abrirem e sai pela porta do meio.
            var t0 = Time.time;
            while (bus.vivo && bus.portas && !bus.portas.Aberta && Time.time - t0 < 3) yield return null;
            var saida = bus.portas ? bus.portas.Entrada(1) : bus.go.transform.position + bus.go.transform.right * 2f;
            saida.y = Mathf.Max(saida.y, onde.transform.position.y);
            var porta = saida - bus.go.transform.right * 0.8f;
            j.transform.position = porta;
            Esconder(j, false);
            StreetViewCidade.AlvoExtra = null;
            yield return Caminhar(j, saida);
            var b = bus;
            Soltar(onde);
            b.segurar = false;
        }

        /// <summary>Anda até o ponto (o avatar preso, com a animação de andar).</summary>
        IEnumerator Caminhar(Quarteirao.Jogador j, Vector3 alvo)
        {
            var de = j.transform.position;
            alvo.y = de.y;
            var passo = alvo - de;
            if (passo.sqrMagnitude < 0.01f) yield break;
            j.Tocar("Walk_Loop");
            var olhar = Quaternion.LookRotation(Vector3.ProjectOnPlane(passo, Vector3.up));
            var dur = Mathf.Min(4, passo.magnitude / Andar);
            for (var t = 0f; t < dur; t += Time.deltaTime)
            {
                j.transform.SetPositionAndRotation(Vector3.Lerp(de, alvo, t / dur), Quaternion.Slerp(j.transform.rotation, olhar, Mathf.Min(1, Time.deltaTime * 10)));
                yield return null;
            }
            j.transform.position = alvo;
            j.Tocar("Idle_Loop");
        }

        static void Esconder(Quarteirao.Jogador j, bool sim)
        {
            foreach (var r in j.GetComponentsInChildren<Renderer>(true)) r.enabled = !sim;
        }

        /// <summary>Termina a viagem: solta o avatar (no ponto `onde`, ou onde o ônibus estava) e fecha a viagem no game-core.</summary>
        void Soltar(PontoOnibus onde)
        {
            var j = streetView ? streetView.jogador : null;
            if (j)
            {
                if (estado == Estado.Viajando && bus != null && bus.go) j.transform.position = bus.go.transform.position + bus.go.transform.right * 2.5f;
                Esconder(j, false);
                j.Preso = false;
            }
            StreetViewCidade.AlvoExtra = null;
            if (bus != null) bus.segurar = false;
            var id = viagem;
            var chegou = onde != null;
            if (id != null && chegou) Chegar(id, Time.time - inicio);
            else if (chegou) Avisar($"Você chegou ao {onde.nome}. Entre na conta para ganhar o bônus do ônibus.");
            else if (estado == Estado.Viajando) Avisar("Você saiu da viagem antes de chegar.");
            viagem = null;
            bus = null;
            estado = Estado.Livre;
            ponto = null;
        }

        void Chegar(string id, float segundos)
        {
            var sessao = Sessao.Atual;
            if (!sessao || !sessao.Logado) return;
            StartCoroutine(Api.Chamar(Api.Game, $"/v1/bus/trips/{id}/arrive", "POST", new Dictionary<string, object>(), sessao.Token, r =>
            {
                if (!r.Ok)
                {
                    Avisar(Erro(r));
                    return;
                }
                var bonus = Json.Numero(r.dados, "trip.bonus_cents") / 100.0;
                var resta = (int)Json.Numero(r.dados, "bonus_left_today");
                Avisar(bonus > 0
                    ? $"Chegou! +{bonus:0.##} THALER de bônus por usar o transporte público (restam {resta} hoje)."
                    : "Chegou! O bônus do transporte público de hoje já acabou (5 por dia).");
                sessao.Recarregar();
            }, $"chegada-{id}"));
        }

        // As mensagens do game-core já vêm em português.
        static string Erro(Api.Resposta r) => r.erroCodigo == "insufficient_thaler"
            ? "THALER insuficiente: a passagem custa 1 THALER."
            : string.IsNullOrEmpty(r.erro) ? "Não foi possível falar com o servidor." : r.erro;

        void Avisar(string texto)
        {
            mensagem = texto;
            mensagemAte = Time.time + 7;
        }

        // ------------------------------------------------------------ HUD

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo) return;
            string texto = null;
            switch (estado)
            {
                case Estado.Livre when ponto && destinos.Count > 0:
                    var (l, p) = destinos[escolha];
                    var parado = OnibusNoPonto(ponto, l) != null;
                    var chega = Chegando(ponto, l);
                    var quando = parado ? "B embarca: 1 THALER, +1 de bônus na chegada" : chega.HasValue ? $"ônibus em ~{Mathf.CeilToInt(chega.Value / 60f)} min" : "sem ônibus agora";
                    texto = $"{ponto.nome} · Linha {l.codigo} → {p.nome} (Tab troca) · {quando}";
                    break;
                case Estado.Pagando:
                    texto = "Pagando a passagem...";
                    break;
                case Estado.Embarcando:
                    texto = "Embarcando...";
                    break;
                case Estado.Viajando:
                    texto = $"Linha {bus?.linha.codigo} → {destino?.nome} · {Mathf.FloorToInt(Time.time - inicio)} s · " + (descerNoProximo ? "desce no próximo ponto (B cancela)" : "B desce no próximo ponto");
                    break;
                case Estado.Descendo:
                    texto = "Descendo do ônibus...";
                    break;
            }
            var temMsg = mensagem != null && Time.time < mensagemAte;
            if (texto == null && !temMsg) return;
            var escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            var h = Screen.height / escala;
            var estilo = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            if (texto != null)
            {
                var r = new Rect(w / 2 - 380, h - 112, 760, 36);
                GUI.Box(r, GUIContent.none);
                GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, 22), texto, estilo);
            }
            if (temMsg)
            {
                var r = new Rect(w / 2 - 380, h - 154, 760, 36);
                GUI.Box(r, GUIContent.none);
                GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, 22), mensagem, new GUIStyle(estilo) { normal = { textColor = new Color(1f, 0.85f, 0.3f) } });
            }
        }
    }
}
