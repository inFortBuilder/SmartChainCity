// O interior próprio dos prédios dos jogadores (parte do InteriorCasa.cs: usa os mesmos móveis, os pontos do E, o painel e
// a sala do realtime). Quem entra é o world que diz (GET .../lots/:id/visit): o dono, quem comprou ou aluga uma unidade e
// os convidados do dono. A resposta traz os andares, as unidades e a porta que esta conta abre.
//
// A planta (metros do modelo, com a escala 1,3 da casa) é a mesma em todos os andares:
// - o miolo (x de −2,3 a 2,3): o elevador no fundo (−z) e, no térreo, o saguão com a porta da rua (+z); nos outros andares,
//   uma salinha de espera com janela;
// - o corredor ao longo de x, com até 5 unidades de cada lado e de cada ponta (20 por andar, o máximo do servidor);
// - a unidade de 4,6 x 6,4 m: o apartamento (entrada, banheiro, cozinha aberta para a sala e quarto) ou a sala comercial.
// Só existe um andar de cada vez: o elevador fecha a porta, o andar novo é montado e a porta abre nele. O apartamento por
// dentro é montado quando a porta dele abre pela primeira vez.
//
// O prédio sem unidades tem os andares abertos, com mesas de trabalho.
//
// PREMISSAS: a planta não segue o modelo do construtor (o GLB só tem a casca); todas as unidades têm o mesmo tamanho por
// dentro, qualquer que seja a área; a viagem do elevador leva de 1,5 a 6 s; a porta dele fecha sozinha depois de 8 s.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class InteriorCasa
    {
        /// <summary>Mais perto que o interior da casa: as coordenadas menores guardam a precisão (o street view enxerga 50 km).</summary>
        public static readonly Vector3 OrigemPredio = new Vector3(0f, CidadePittsburg.AlturaRuas + 0.02f, 100000f);

        const float MeioU = 2.3f, LarguraU = 4.6f, FundoU = 6.4f, MeioCorredor = 1f, AltoP = 2.28f;

        sealed class Unidade
        {
            public string codigo, acesso; // acesso: owner, tenant, guest ou null (trancada)
            public int andar, numero;
            public bool comercial, montada;
            public float cx;
            public int lado; // +1: z positivo; −1: z negativo
            public Porta porta;
            public string Nome => (comercial ? "Sala " : "Ap. ") + codigo;
            public float Z(float v) => lado * (MeioCorredor + v);
            /// <summary>O giro do móvel do lado −z é o espelho do outro.</summary>
            public float R(float rot) => lado > 0 ? rot : Mathf.PI - rot;
        }

        sealed class PredioPorDentro
        {
            public int andares = 1;
            public readonly List<Unidade> unidades = new List<Unidade>();
        }

        PredioPorDentro predio;
        int andarPredio;
        Unidade unidadeAqui;
        Transform fixo;
        Transform folhaE, folhaD;
        TextMesh visor;
        float abertura, tempoAberto;
        bool abrirElevador, viajando, naCabine;
        Coroutine viagem;
        Vector2 rolagemAndares;
        Material matPlaca;
        readonly List<Ponto> pontosFixos = new List<Ponto>();

        /// <summary>O prédio em que o avatar está (nulo na casa ou fora).</summary>
        public bool NoPredio => Dentro && predio != null;
        public bool NaCabine => naCabine;
        public bool Viajando => viajando;
        public float PortaDoElevador => abertura;
        public string UnidadeAqui => unidadeAqui?.codigo;

        static string NomeAndar(int n) => n == 0 ? "térreo" : n + "º andar";

        // ------------------------------------------------------------ entrar

        void PrepararPredio(object dados)
        {
            predio = new PredioPorDentro { andares = Mathf.Max(1, (int)Json.Numero(dados, "floors", 1)) };
            foreach (var u in Json.Lista(dados, "units"))
                predio.unidades.Add(new Unidade
                {
                    codigo = Json.Texto(u, "code"), andar = (int)Json.Numero(u, "floor"), numero = (int)Json.Numero(u, "number"),
                    comercial = Json.Texto(u, "kind") == "comercial", acesso = string.IsNullOrEmpty(Json.Texto(u, "access")) ? null : Json.Texto(u, "access"),
                });
            portas = new List<Porta>();
            pontos = new List<Ponto>();
            raiz = new GameObject("Prédio (por dentro)").transform;
            raiz.SetParent(transform, false);
            raiz.position = OrigemPredio;
            raiz.localScale = Vector3.one * Escala;
            abertura = tempoAberto = 0;
            abrirElevador = viajando = naCabine = false;
            unidadeAqui = null;
            rolagemAndares = Vector2.zero;
            Elevador();
            MontarAndar(0);
        }

        string BoasVindas()
        {
            if (papel == "owner") return "Seu prédio. O elevador fica no fundo do saguão.";
            var minhas = predio.unidades.Where(u => u.acesso == "owner" || u.acesso == "tenant").ToList();
            if (minhas.Count == 0) return papel == "guest" ? "Você entrou como convidado." : "Sua unidade está alugada: só o inquilino entra nela.";
            return "Em casa: " + string.Join(", ", minhas.Take(3).Select(u => $"{u.Nome} ({NomeAndar(u.andar)})")) + (minhas.Count > 3 ? "…" : ".");
        }

        void DesmontarPredio()
        {
            if (predio == null) return;
            if (viagem != null) StopCoroutine(viagem);
            viagem = null;
            if (viajando && streetView && streetView.jogador) streetView.jogador.Preso = false;
            viajando = naCabine = false;
            unidadeAqui = null;
            predio = null;
            if (raiz) Destroy(raiz.gameObject);
            raiz = null;
        }

        // ------------------------------------------------------------ o elevador

        void Elevador()
        {
            fixo = new GameObject("Elevador").transform;
            fixo.SetParent(raiz, false);
            andares = new[] { fixo };
            // O chão por baixo de tudo, para nada cair.
            Caixa(0, 56f, 0.3f, 17f, 0, -0.4f, 0, "cimento", true);
            Caixa(0, 1.9f, 0.06f, 1.9f, 0, -0.06f, -2f, "preto", true);
            Caixa(0, 1.9f, 0.05f, 1.9f, 0, 2.2f, -2f, "aco", true);
            Caixa(0, 1.9f, 2.2f, 0.06f, 0, 0, -2.95f, "aco", true);
            foreach (var x in new[] { -0.95f, 0.95f })
            {
                Caixa(0, 0.06f, 2.2f, 1.9f, x, 0, -2f, "aco", true);
                Caixa(0, 0.03f, 0.04f, 1.6f, x - Mathf.Sign(x) * 0.07f, 0.9f, -2f, "metal");
            }
            Caixa(0, 1.3f, 1.2f, 0.01f, 0, 0.85f, -2.91f, "vidro"); // o espelho
            Lampada(0, 0, -2f, 2.2f, 2.6f, 1.6f);
            folhaE = Caixa(0, 0.62f, 2f, 0.03f, -0.3f, 0, -1.09f, "metal", true).transform;
            folhaD = Caixa(0, 0.62f, 2f, 0.03f, 0.3f, 0, -1.09f, "metal", true).transform;
            visor = Placa(0, 2.09f, -1.07f, 0.1f, new Color(1f, 0.55f, 0.2f), true, "T");
            pontosFixos.Clear();
            pontosFixos.Add(new Ponto { nivel = 0, xz = new Vector2(0, -0.25f), acao = "elevador", rotulo = () => "Chamar o elevador", vale = () => !abrirElevador && !viajando });
        }

        /// <summary>A cada quadro: onde o avatar está (cabine, unidade) e a porta do elevador.</summary>
        void NoPredioCadaQuadro(Vector2 m)
        {
            naCabine = Mathf.Abs(m.x) < 0.95f && m.y < -1.15f && m.y > -3f;
            unidadeAqui = Mathf.Abs(m.y) > MeioCorredor
                ? predio.unidades.FirstOrDefault(u => u.andar == andarPredio && u.lado * m.y > 0 && Mathf.Abs(m.x - u.cx) < MeioU)
                : null;
            if (!viajando)
            {
                var noVao = Mathf.Abs(m.x) < 1f && m.y < -0.5f && m.y > -1.6f;
                if (naCabine) { abrirElevador = true; tempoAberto = 0; }
                else if (abrirElevador)
                {
                    tempoAberto += Time.deltaTime;
                    if (tempoAberto > 8f && !noVao) abrirElevador = false;
                }
            }
            abertura = Mathf.MoveTowards(abertura, abrirElevador ? 1 : 0, Time.deltaTime / 0.9f);
            // O x do modelo é o −x local: a folha da esquerda corre para +x local.
            var corre = 0.3f + 0.6f * abertura;
            folhaE.localPosition = new Vector3(corre, folhaE.localPosition.y, folhaE.localPosition.z);
            folhaD.localPosition = new Vector3(-corre, folhaD.localPosition.y, folhaD.localPosition.z);
        }

        /// <summary>Leva o avatar (dentro da cabine) ao andar pedido.</summary>
        public void IrAoAndar(int n)
        {
            if (predio == null || viajando || !naCabine || n == andarPredio || n < 0 || n >= predio.andares) return;
            viagem = StartCoroutine(Viajar(n));
        }

        IEnumerator Viajar(int n)
        {
            viajando = true;
            abrirElevador = false;
            var j = streetView.jogador;
            var l = raiz.InverseTransformPoint(j.transform.position);
            // Longe da porta, para as folhas não prenderem o avatar.
            if (l.z > -1.5f) Teleportar(j, Mundo(-l.x, l.y + 0.02f, -1.6f));
            j.destino = null;
            j.Preso = true;
            while (abertura > 0.001f) yield return null;
            var de = andarPredio;
            var dura = Mathf.Clamp(1.2f + 0.3f * Mathf.Abs(n - de), 1.5f, 6f);
            MontarAndar(n);
            for (var t = 0f; t < dura; t += Time.deltaTime)
            {
                var k = Mathf.RoundToInt(Mathf.Lerp(de, n, t / dura));
                visor.text = (n > de ? "▲ " : "▼ ") + (k == 0 ? "T" : k.ToString());
                yield return null;
            }
            visor.text = n == 0 ? "T" : n.ToString();
            j.Preso = false;
            viajando = false;
            abrirElevador = true;
            tempoAberto = 0;
            viagem = null;
        }

        // ------------------------------------------------------------ o andar

        void MontarAndar(int n)
        {
            if (andares[0] != fixo)
            {
                andares[0].gameObject.SetActive(false);
                Destroy(andares[0].gameObject);
            }
            andares[0] = new GameObject($"Andar {n}").transform;
            andares[0].SetParent(raiz, false);
            andarPredio = n;
            portas.Clear();
            pontos.Clear();
            pontos.AddRange(pontosFixos);
            var daqui = predio.unidades.Where(u => u.andar == n).OrderBy(u => u.numero).ToList();
            var colunas = Mathf.Max(1, (daqui.Count + 3) / 4);

            Miolo(n);
            if (daqui.Count == 0)
            {
                AndarAberto();
                return;
            }
            for (var c = 0; c < colunas; c++)
                foreach (var ponta in new[] { -1, 1 })
                {
                    var x = ponta * (MeioU + LarguraU * (c + 0.5f));
                    Caixa(0, LarguraU, 0.06f, 2f, x, -0.06f, 0, "piso", true);
                    Caixa(0, LarguraU, 0.05f, 2f, x, AltoP, 0, "forro", true);
                    Lampada(0, x, 0, AltoP, 4.2f, 1.8f);
                }
            foreach (var ponta in new[] { -1, 1 })
            {
                var x = ponta * (MeioU + LarguraU * colunas);
                ParedeCom(0, P(x, -MeioCorredor, x, MeioCorredor, W(0.45f, 1.55f, 0.6f, 1.9f)));
                Planta(0, x - ponta * 0.3f, 0.65f, 0.6f);
            }
            for (var i = 0; i < colunas * 4; i++)
            {
                // A ordem das portas: as quatro mais perto do elevador, depois as quatro seguintes.
                var cx = (i % 2 == 0 ? -1 : 1) * (MeioU + LarguraU * (i / 4 + 0.5f));
                var lado = i % 4 < 2 ? 1 : -1;
                if (i >= daqui.Count)
                {
                    ParedeCom(0, P(cx - MeioU, lado * MeioCorredor, cx + MeioU, lado * MeioCorredor));
                    continue;
                }
                var u = daqui[i];
                u.cx = cx;
                u.lado = lado;
                u.montada = false;
                ParedeCom(0, P(cx - MeioU, lado * MeioCorredor, cx + MeioU, lado * MeioCorredor, new Abertura { a = 0.4f, b = 1.3f, tipo = 'e' }));
                PortaDaUnidade(u);
            }
        }

        /// <summary>O miolo do andar: a frente do elevador e o saguão (térreo) ou a salinha de espera.</summary>
        void Miolo(int n)
        {
            Caixa(0, LarguraU, 0.06f, 2f, 0, -0.06f, 0, "piso", true);
            Caixa(0, LarguraU, 0.05f, 2f, 0, AltoP, 0, "forro", true);
            Lampada(0, 0, 0, AltoP, 4.2f, 1.8f);
            ParedeCom(0, P(-MeioU, -MeioCorredor, MeioU, -MeioCorredor, new Abertura { a = MeioU - 0.6f, b = MeioU + 0.6f, tipo = 'e' }));
            foreach (var x in new[] { -0.64f, 0.64f }) Caixa(0, 0.08f, 2.05f, 0.1f, x, 0, -0.97f, "metal");
            Placa(0, 2.14f, -0.95f, 0.11f, new Color(0.15f, 0.15f, 0.17f), false, n == 0 ? "TÉRREO" : $"{n}º ANDAR");
            var fundo = n == 0 ? MeioCorredor + FundoU : 3.4f;
            var comp = fundo - MeioCorredor;
            Caixa(0, LarguraU, 0.06f, comp, 0, -0.06f, MeioCorredor + comp / 2, "piso", true);
            Caixa(0, LarguraU, 0.05f, comp, 0, AltoP, MeioCorredor + comp / 2, "forro", true);
            foreach (var x in new[] { -MeioU, MeioU }) ParedeCom(0, P(x, MeioCorredor, x, fundo));
            if (n > 0)
            {
                ParedeCom(0, P(-MeioU, fundo, MeioU, fundo, W(0.5f, 4.1f, 0.6f, 2f)));
                Sofa(0, -1.8f, 2.2f, Mathf.PI / 2, 1.5f, "cinza");
                AssentoAqui(null, -1.73f, 2.2f, 1, 0, -1.1f, 2.2f, "Sentar no sofá");
                Caixa(0, 1.4f, 0.005f, 1.3f, -0.6f, 0, 2.2f, "tapete");
                Planta(0, 1.95f, 3.05f, 0.9f);
                Tela(MeioU - 0.06f, 1.4f, 2f, 0.9f, 0.6f, n);
                return;
            }
            // O saguão: a porta de vidro, a portaria, as caixas de correio e a espera.
            ParedeCom(0, P(-MeioU, fundo, MeioU, fundo, W(0.2f, 1.55f, 0.15f, 2.05f), new Abertura { a = 1.7f, b = 2.9f, tipo = 'v' }, W(3.05f, 4.4f, 0.15f, 2.05f)));
            Lampada(0, 0, 3.2f, AltoP, 4.4f, 2.2f);
            Lampada(0, 0, 5.8f, AltoP, 4.4f, 2.2f);
            Caixa(0, 1.6f, 0.006f, 1.2f, 0, 0, 6.6f, "escura");
            Caixa(0, 0.55f, 1.05f, 1.9f, -1.35f, 0, 3.9f, "escura", true);
            Caixa(0, 0.65f, 0.04f, 2f, -1.35f, 1.05f, 3.9f, "branco");
            Caixa(0, 0.03f, 0.3f, 0.45f, -1.45f, 1.1f, 3.6f, "tela");
            Cadeira(0, -1.92f, 3.9f, Mathf.PI / 2, "preto");
            Caixa(0, 0.03f, 1.1f, 1.7f, -MeioU + 0.06f, 0.95f, 3.9f, "azul");
            for (var k = 0; k < 15; k++) Caixa(0, 0.12f, 0.18f, 0.22f, MeioU - 0.1f, 0.8f + k / 5 * 0.22f, 1.5f + k % 5 * 0.26f, "metal");
            Sofa(0, 1.8f, 4.9f, -Mathf.PI / 2, 1.8f, "bege");
            AssentoAqui(null, 1.73f, 4.5f, -1, 0, 1.1f, 4.5f, "Sentar no sofá");
            AssentoAqui(null, 1.73f, 5.3f, -1, 0, 1.1f, 5.3f, "Sentar no sofá");
            Tela(MeioU - 0.06f, 1.45f, 4.9f, 1.3f, 0.7f, lote);
            Planta(0, 1.95f, 6.9f, 1f);
            Planta(0, -1.95f, 6.9f, 1f);
            Placa(0, 2.17f, 7.33f, 0.12f, new Color(0.15f, 0.15f, 0.17f), true, "SAÍDA");
            pontos.Add(new Ponto { nivel = 0, xz = new Vector2(0, 6.95f), acao = "sair", rotulo = () => "Sair do prédio" });
        }

        /// <summary>O andar do prédio sem unidades: aberto, com as mesas de trabalho.</summary>
        void AndarAberto()
        {
            const float ate = MeioCorredor + FundoU;
            for (var i = 0; i < 4; i++)
            {
                var u = new Unidade { cx = (i % 2 == 0 ? -1 : 1) * (MeioU + LarguraU / 2), lado = i < 2 ? 1 : -1, acesso = "guest", comercial = true, montada = true };
                Caixa(0, LarguraU, 0.06f, ate, u.cx, -0.06f, u.lado * ate / 2, "cimento", true);
                Caixa(0, LarguraU, 0.05f, ate, u.cx, AltoP, u.lado * ate / 2, "forro", true);
                ParedeCom(0, P(u.cx - MeioU, u.lado * ate, u.cx + MeioU, u.lado * ate, W(0.5f, 4.1f, 0.6f, 2f)));
                var x = u.cx + Mathf.Sign(u.cx) * MeioU;
                ParedeCom(0, u.lado > 0 ? P(x, 0, x, ate, W(1.5f, 6f, 0.6f, 2f)) : P(x, -ate, x, 0, W(1.4f, 5.9f, 0.6f, 2f)));
                x = Mathf.Sign(u.cx) * MeioU;
                ParedeCom(0, u.lado > 0 ? P(x, MeioCorredor, x, ate) : P(x, -ate, x, -MeioCorredor));
                Lampada(0, u.cx, u.lado * 2f, AltoP, 4.4f, 1.8f);
                Lampada(0, u.cx, u.lado * 5.4f, AltoP, 4.4f, 1.8f);
                MesasDeTrabalho(u);
            }
        }

        // ------------------------------------------------------------ as unidades

        void PortaDaUnidade(Unidade u)
        {
            float a = u.cx - 1.9f, z = u.lado * MeioCorredor;
            var pivo = new GameObject("Porta " + u.codigo).transform;
            pivo.SetParent(andares[0], false);
            pivo.localPosition = new Vector3(-a, Niveis[0], z);
            Caixa(0, 0.88f, 1.98f, 0.05f, 0.45f, 0, 0, u.comercial ? "clara" : "porta", true, 0, pivo).name = "Folha da porta";
            Caixa(0, 0.1f, 0.03f, 0.12f, 0.78f, 0.95f, 0, "metal", false, 0, pivo);
            u.porta = new Porta { pivo = pivo, giro = u.lado > 0 ? 90f : -90f }; // abre para dentro da unidade
            portas.Add(u.porta);
            // A placa com o número, ao lado da porta: verde na que esta conta abre.
            Caixa(0, 0.36f, 0.2f, 0.02f, u.cx - 0.7f, 1.4f, z - u.lado * 0.05f, u.acesso != null ? "verde" : "preto");
            Placa(u.cx - 0.7f, 1.5f, z - u.lado * 0.09f, 0.09f, Color.white, u.lado > 0, u.codigo);
            foreach (var dentro in new[] { false, true })
            {
                if (dentro && u.acesso == null) continue;
                pontos.Add(new Ponto
                {
                    nivel = 0, xz = new Vector2(a + 0.45f, z + (dentro ? 0.45f : -0.45f) * u.lado), acao = "unidade", unidade = u, porta = u.porta,
                    rotulo = () => u.acesso == null ? $"{u.Nome} (porta trancada)" : u.porta.aberta ? $"Fechar a porta ({u.Nome})" : $"Abrir a porta ({u.Nome})",
                });
            }
        }

        /// <summary>O E na porta da unidade. Devolve falso se ela não abre para esta conta.</summary>
        bool PodeAbrir(Unidade u)
        {
            if (u.acesso == null)
            {
                Avisar(u.comercial ? "Esta sala é de outra pessoa." : "Este apartamento é de outra pessoa.");
                return false;
            }
            if (!u.montada) MontarUnidade(u);
            return true;
        }

        /// <summary>Uma parede da unidade ao longo do corredor, em `v` (a distância até ele), de u0 a u1.</summary>
        void ParedeU(Unidade u, float v, float u0, float u1, params Abertura[] vaos) => ParedeCom(0, P(u.cx + u0, u.Z(v), u.cx + u1, u.Z(v), vaos));

        /// <summary>Uma parede da unidade perpendicular ao corredor, de v0 a v1, com uma porta opcional (d0 a d1).</summary>
        void ParedeV(Unidade u, float uu, float v0, float v1, float d0 = 0, float d1 = 0)
        {
            var x = u.cx + uu;
            var porta = d1 > d0 ? new[] { u.lado > 0 ? D(d0 - v0, d1 - v0) : D(v1 - d1, v1 - d0) } : new Abertura[0];
            ParedeCom(0, u.lado > 0 ? P(x, u.Z(v0), x, u.Z(v1), porta) : P(x, u.Z(v1), x, u.Z(v0), porta));
        }

        void MontarUnidade(Unidade u)
        {
            u.montada = true;
            float cx = u.cx, zm = u.Z(FundoU / 2);
            Caixa(0, LarguraU, 0.06f, FundoU, cx, -0.06f, zm, u.comercial ? "cimento" : "assoalho", true);
            Caixa(0, LarguraU, 0.05f, FundoU, cx, AltoP, zm, "forro", true);
            foreach (var lado in new[] { -1f, 1f }) ParedeV(u, lado * (MeioU - 0.04f), 0, FundoU);
            ParedeU(u, FundoU, -MeioU, MeioU, W(0.4f, 1.9f, 0.6f, 1.95f), W(2.7f, 4.2f, 0.6f, 1.95f));
            if (u.comercial)
            {
                Lampada(0, cx, u.Z(1.6f), AltoP, 4.4f, 2f);
                Lampada(0, cx, u.Z(4.8f), AltoP, 4.4f, 2f);
                MesasDeTrabalho(u);
                return;
            }
            var k = u.andar + u.numero;
            // As paredes de dentro: o banheiro ao lado da entrada e o quarto no fundo.
            ParedeV(u, -0.4f, 0, 2f, 1f, 1.8f);
            ParedeU(u, 2f, -0.4f, MeioU);
            ParedeU(u, 3.6f, 0, MeioU);
            ParedeV(u, 0, 3.6f, FundoU, 3.8f, 4.6f);
            Lampada(0, cx - 1.3f, u.Z(1f), AltoP, 3f, 1.4f);
            Lampada(0, cx - 0.9f, u.Z(4.1f), AltoP, 4.4f, 2.2f);
            Lampada(0, cx + 1.1f, u.Z(5f), AltoP, 3.4f, 1.6f);
            Lampada(0, cx + 0.9f, u.Z(1f), AltoP, 3f, 1.6f);

            // A entrada e a sala.
            Caixa(0, 0.7f, 0.005f, 0.45f, cx - 1.45f, 0, u.Z(0.4f), "escura");
            Caixa(0, 0.28f, 0.75f, 0.8f, cx - 2.05f, 0, u.Z(1.45f), "clara", true);
            Caixa(0, 1.7f, 0.005f, 1.7f, cx - 1.05f, 0, u.Z(5.2f), "tapete");
            Sofa(0, cx - 1.8f, u.Z(5.2f), u.R(Mathf.PI / 2), 1.7f, new[] { "cinza", "bege", "azul", "verde" }[k % 4]);
            Caixa(0, 0.35f, 0.4f, 1.3f, cx - 0.25f, 0, u.Z(5.5f), "escura", true);
            Caixa(0, 0.05f, 0.62f, 1.05f, cx - 0.1f, 0.6f, u.Z(5.5f), "tela");
            Tela(cx - MeioU + 0.1f, 1.45f, u.Z(5.2f), 1.1f, 0.6f, k);
            Planta(0, cx - 1.95f, u.Z(6.05f), 0.6f);
            // A mesa com duas cadeiras.
            Caixa(0, 0.7f, 0.05f, 0.7f, cx - 1.5f, 0.72f, u.Z(3.1f), "clara", true);
            Cilindro(0, 0.05f, 0.72f, cx - 1.5f, 0, u.Z(3.1f), "escura", true);
            Cadeira(0, cx - 2f, u.Z(3.1f), u.R(Mathf.PI / 2), "escura");
            Cadeira(0, cx - 1f, u.Z(3.1f), u.R(-Mathf.PI / 2), "escura");
            // A cozinha aberta: a geladeira, a bancada com a pia e o cooktop, e o armário.
            Caixa(0, 0.6f, 1.75f, 0.6f, cx + 1.9f, 0, u.Z(2.4f), "aco", true);
            Caixa(0, 0.02f, 0.45f, 0.03f, cx + 1.59f, 1f, u.Z(2.6f), "preto");
            Caixa(0, 0.6f, 0.88f, 0.8f, cx + 1.9f, 0, u.Z(3.13f), "branco", true);
            Caixa(0, 0.62f, 0.04f, 0.82f, cx + 1.9f, 0.88f, u.Z(3.13f), "preto");
            foreach (var du in new[] { -0.12f, 0.12f }) Cilindro(0, 0.08f, 0.01f, cx + 1.9f + du, 0.92f, u.Z(2.95f), "metal");
            Caixa(0, 0.4f, 0.02f, 0.3f, cx + 1.9f, 0.91f, u.Z(3.33f), "aco");
            Caixa(0, 0.32f, 0.55f, 0.8f, cx + 2.06f, 1.35f, u.Z(3.13f), "branco");
            // O quarto: a cama de casal, o criado-mudo e o guarda-roupa.
            Cama(0, cx + 0.94f, u.Z(5.55f), 1.4f, new[] { "azul", "bege", "verde", "laranja" }[k % 4], 0, 1.75f);
            Caixa(0, 1f, 1.85f, 0.45f, cx + 1.7f, 0, u.Z(3.88f), "clara", true);
            Caixa(0, 0.01f, 1.75f, 0.02f, cx + 1.7f, 0.05f, u.Z(4.11f), "escura");
            // O banheiro: o box, o vaso e a pia.
            Caixa(0, 2.6f, 0.004f, 1.9f, cx + 0.9f, 0, u.Z(1f), "piso");
            Caixa(0, 0.02f, 1.8f, 1f, cx + 1.45f, 0.03f, u.Z(0.55f), "vidro");
            Caixa(0, 0.78f, 0.03f, 1.9f, cx + 1.85f, 0, u.Z(1f), "branco");
            Cilindro(0, 0.09f, 0.02f, cx + 1.9f, 1.9f, u.Z(0.6f), "aco");
            Vaso(0, cx + 0.95f, u.Z(0.32f), u.R(0));
            Pia(0, cx + 0.15f, u.Z(0.27f), u.R(0));

            UsoAqui(u, 1.35f, 2.4f, "comer", "Abrir a geladeira");
            UsoAqui(u, 1.35f, 3.1f, "cozinhar", "Usar o fogão");
            UsoAqui(u, 1.1f, 4.5f, "dormir", "Deitar na cama", 8);
            UsoAqui(u, 0.95f, 1.15f, "higiene", "Usar o banheiro");
            UsoAqui(u, 0.2f, 0.85f, "higiene", "Usar a pia");
            AssentoAqui(u, -1.73f, 4.8f, 1, 0, -1.1f, 4.8f, "Sentar no sofá");
            AssentoAqui(u, -1.73f, 5.6f, 1, 0, -1.1f, 5.6f, "Sentar no sofá");
            AssentoAqui(u, -2f, 3.1f, 1, 0, -1.9f, 2.5f, "Sentar à mesa");
            AssentoAqui(u, -1f, 3.1f, -1, 0, -0.75f, 2.65f, "Sentar à mesa");
        }

        /// <summary>A sala comercial (e o andar aberto): duas mesas de trabalho, a estante e as plantas.</summary>
        void MesasDeTrabalho(Unidade u)
        {
            foreach (var v in new[] { 2.4f, 4.4f })
            {
                Caixa(0, 1.5f, 0.04f, 0.65f, u.cx + 0.4f, 0.72f, u.Z(v), "clara", true);
                foreach (var du in new[] { -0.7f, 0.7f }) Caixa(0, 0.04f, 0.72f, 0.6f, u.cx + 0.4f + du, 0, u.Z(v), "preto", true);
                Caixa(0, 0.6f, 0.36f, 0.04f, u.cx + 0.4f, 0.82f, u.Z(v - 0.18f), "tela");
                Caixa(0, 0.2f, 0.06f, 0.15f, u.cx + 0.4f, 0.76f, u.Z(v - 0.18f), "preto");
                Cadeira(0, u.cx + 0.4f, u.Z(v + 0.55f), u.R(Mathf.PI), "azul");
                AssentoAqui(u, 0.4f, v + 0.55f, 0, -1, 1.1f, v + 0.75f, "Sentar à mesa");
            }
            Estante(0, 'z', u.Z(FundoU - 0.25f), u.cx, 0.8f, 1.7f);
            Planta(0, u.cx + 1.9f, u.Z(5.9f), 0.8f);
            Planta(0, u.cx - 1.9f, u.Z(5.9f), 0.7f);
        }

        // ------------------------------------------------------------ peças

        void UsoAqui(Unidade u, float uu, float v, string acao, string rotulo, int horas = 0) =>
            pontos.Add(new Ponto { nivel = 0, xz = new Vector2(u.cx + uu, u.Z(v)), acao = acao, rotulo = () => rotulo, horas = horas, unidade = u });

        /// <summary>Um assento: da unidade (em u, v) ou, sem unidade, no ponto do andar.</summary>
        void AssentoAqui(Unidade u, float sx, float sz, float fx, float fz, float ax, float az, string rotulo)
        {
            if (u == null) Assento(0, sx, sz, fx, fz, ax, az, rotulo);
            else Assento(0, u.cx + sx, u.Z(sz), fx, fz * u.lado, u.cx + ax, u.Z(az), rotulo);
        }

        /// <summary>O quadro numa parede de x fixo (o canto do InteriorCasa supõe a casa em volta da origem).</summary>
        void Tela(float x, float y, float z, float w, float h, int k)
        {
            Caixa(0, 0.03f, h + 0.06f, w + 0.06f, x, y - h / 2 - 0.03f, z, "preto");
            Caixa(0, 0.045f, h, w, x, y - h / 2, z, "arte" + Mathf.Abs(k) % 4);
        }

        /// <summary>Um texto na parede. `paraMais`: quem lê olha para +z.</summary>
        TextMesh Placa(float x, float y, float z, float altura, Color cor, bool paraMais, string texto)
        {
            var fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!matPlaca)
            {
                var res = FindAnyObjectByType<Residencial>();
                matPlaca = new Material(res && res.materialTexto ? res.materialTexto : fonte.material) { mainTexture = fonte.material.mainTexture };
            }
            var go = new GameObject("Texto: " + texto);
            go.transform.SetParent(andares[0], false);
            go.transform.localPosition = new Vector3(-x, Niveis[0] + y, z);
            go.transform.localRotation = Quaternion.Euler(0, paraMais ? 0 : 180, 0);
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 64;
            t.characterSize = altura / 6.4f * 1.4f;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.fontStyle = FontStyle.Bold;
            t.color = cor;
            t.text = texto;
            go.GetComponent<MeshRenderer>().sharedMaterial = matPlaca;
            return t;
        }

        /// <summary>O outro jogador aparece? Só no mesmo andar e fora das unidades que esta conta ainda não abriu.</summary>
        bool Aparece(Visitante v)
        {
            if (predio == null) return true;
            if (v.nivel != andarPredio || viajando) return false;
            if (Mathf.Abs(v.pos.y) <= MeioCorredor) return true;
            var u = predio.unidades.FirstOrDefault(x => x.andar == andarPredio && x.lado * v.pos.y > 0 && Mathf.Abs(v.pos.x - x.cx) < MeioU);
            return u == null || u.montada;
        }

        // ------------------------------------------------------------ a tela do elevador

        void PainelElevador()
        {
            const int porLinha = 5;
            var linhas = (predio.andares + porLinha - 1) / porLinha;
            var lado = 42 * esc;
            var w = porLinha * lado + 48 * esc;
            var visiveis = Mathf.Min(linhas, 7) * lado;
            var minhas = predio.unidades.Where(u => u.acesso == "tenant" || (u.acesso == "owner" && papel != "owner")).ToList();
            var h = visiveis + (minhas.Count > 0 ? 92 : 66) * esc;
            var r = new Rect(24 * esc, Screen.height / 2f - h / 2, w, h);
            Area(r);
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 16 * esc;
            GUI.Label(new Rect(x, r.y + 12 * esc, w - 32 * esc, 22 * esc), "Elevador", sTitulo);
            GUI.Label(new Rect(x, r.y + 34 * esc, w - 32 * esc, 18 * esc), viajando ? "Aguarde…" : "Escolha o andar", sTexto);
            var y = r.y + 58 * esc;
            var antes = GUI.enabled;
            GUI.enabled = !viajando;
            rolagemAndares = GUI.BeginScrollView(new Rect(x, y, w - 16 * esc, visiveis), rolagemAndares, new Rect(0, 0, porLinha * lado, linhas * lado), false, false);
            for (var n = 0; n < predio.andares; n++)
            {
                var b = new Rect(n % porLinha * lado, n / porLinha * lado, lado - 5 * esc, lado - 5 * esc);
                var meu = minhas.Any(u => u.andar == n);
                if (GUI.Button(b, (n == 0 ? "T" : n.ToString()) + (meu ? "•" : ""), n == andarPredio ? sBotaoCor : sBotao)) IrAoAndar(n);
            }
            GUI.EndScrollView();
            GUI.enabled = antes;
            if (minhas.Count > 0)
                GUI.Label(new Rect(x, y + visiveis + 4 * esc, w - 32 * esc, 20 * esc), "• " + string.Join(", ", minhas.Take(2).Select(u => u.Nome)) + (minhas.Count > 2 ? "…" : ""), new GUIStyle(sTexto) { wordWrap = false, clipping = TextClipping.Clip });
        }
    }
}
