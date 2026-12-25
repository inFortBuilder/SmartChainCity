// Modo obra (ADR-0018, fase 1): o dono edita a casa pronta do lote dele no próprio lugar, com as peças do SCC Kit.
// - Abre com O no street view, de pé no lote da casa (T1, T2 ou T3 pronta). O avatar fica parado e a câmera gira em
//   volta da casa (botão direito arrastando gira, a roda aproxima).
// - Controles deslizantes: largura, profundidade e andares. Setas movem a planta (0,5 m), Q/E giram (15°).
// - Na fachada: clique escolhe a célula; Shift + botão direito troca a forma da peça, Ctrl + botão direito o material,
//   Alt + botão direito o extra (toldo, floreira, marquise). Ctrl+Z / Ctrl+Y desfazem e refazem. L troca dia e noite
//   (só na tela). No controle: cruz escolhe a célula, LB/RB trocam a fachada, X a forma, Y o material, B sai.
// - A cada mudança o world orça (POST .../project/quote, meio segundo depois): recuo, gabarito, coeficiente,
//   triângulos e preço. "Salvar rascunho" guarda sem cobrar; "Construir" cobra em THALER e vira a casa de todos.
//
// Fase 2 (comércio e prédios): no lote sem casa das zonas mista e comercial, o O abre o projeto pronto da zona (loja,
// prédio), que vira o prédio do lote. Acima do coeficiente, o painel mostra a outorga em SCITY que a obra cobra antes
// do THALER; a área paga fica no lote.
//
// Fase 3 (exportação): "Baixar GLB" grava o projeto em edição como GLB (glTFast, em tempo de execução) na pasta de dados
// do jogo, em Projetos/. As peças são próprias: o jogador pode levar o próprio prédio para o Blender. O assembly
// glTFast.Export não é referenciado automaticamente pelo código sem asmdef, então o exportador é achado por reflexão.
//
// PREMISSAS: até 8 vãos por lado e 6 andares no controle na casa, 20 no prédio (o world corta pelo gabarito); o meio
// dia e as 21 h do botão de dia e noite.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SmartChainCity.Cidade;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Obra
{
    [DefaultExecutionOrder(1000)]
    public class ModoObra : MonoBehaviour
    {
        public static bool Aberto { get; private set; }

        public ImoveisRua imoveis;
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;

        const int MaxVaos = 8, MaxAndaresCasa = 6, MaxAndaresPredio = 20;
        const float Passo = 0.5f, Giro = 15f;

        // A casa do jogador em que ele está de pé (de me/properties), para mostrar o convite "O: modo obra"; e, na fase 2,
        // os lotes dele sem casa nas zonas de prédio, com o pronto da zona (loja, prédio).
        readonly Dictionary<int, string> minhasCasas = new Dictionary<int, string>();
        float casasEm = -999;
        bool lendoCasas;

        ProjetoCasa projeto, vigente;
        readonly List<string> desfazer = new List<string>(), refazer = new List<string>();
        int lote = -1;
        string zona = "residential", tipoCasa;
        long baseCentavos = -1; // preço do projeto vigente (ou do pronto do tipo): a obra cobra a diferença
        long taxaCentavos; // a taxa de reforma; 0 na primeira obra do prédio do projeto
        bool predio; // o lote sem casa nas zonas de prédio (fase 2)
        int MaxAndares => predio ? MaxAndaresPredio : MaxAndaresCasa;
        GameObject casa, destaque, selecao;
        LineRenderer linhaLote, linhaPlanta;
        float yChao;

        // A câmera em volta da casa.
        float yaw = 200f, pitch = 25f, dist = 26f;
        Vector2 inicioDireito;
        bool arrastou;

        // A célula sob o cursor e a escolhida.
        string ladoSob, ladoSel = "frente";
        int andarSob = -1, vaoSob = -1, andarSel = 0, vaoSel = 0;

        // Orçamento do world.
        float orcarEm = -1;
        bool orcando, enviando;
        object orcamento;
        string mensagem;
        float mensagemAte;
        bool confirmando;

        // Dia e noite só na tela.
        CicloDia ciclo;
        float horaAntes, velocidadeAntes;
        bool noite;

        void Start()
        {
            if (!imoveis) imoveis = FindAnyObjectByType<ImoveisRua>();
            if (!cidade) cidade = FindAnyObjectByType<CidadePittsburg>();
            if (!streetView) streetView = FindAnyObjectByType<StreetViewCidade>();
        }

        Sessao S => Sessao.Atual;
        bool Logado => S && S.Logado;

        int LoteDoAvatar() => streetView && streetView.jogador && cidade && cidade.Pronto ? cidade.LoteEm(streetView.jogador.transform.position) : -1;

        /// <summary>A casa pronta do jogador no lote em que ele está, ou null.</summary>
        public string CasaAqui
        {
            get
            {
                var l = LoteDoAvatar();
                return l >= 0 && !(imoveis && imoveis.TemModelo(l)) && minhasCasas.TryGetValue(l, out var t) ? t : null;
            }
        }

        void Update()
        {
            var rua = streetView && streetView.Ativo && !InteriorCasa.Dentro;
            if (!Aberto)
            {
                if (rua && Logado && !lendoCasas && Time.time - casasEm > 30f) StartCoroutine(LerCasas());
                var kb = Keyboard.current;
                if (rua && kb != null && kb.oKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto && CasaAqui != null)
                    StartCoroutine(Abrir(LoteDoAvatar(), CasaAqui));
                return;
            }
            if (!rua) { Fechar(); return; }
            Teclas();
            Mouse();
            Controle();
            if (orcarEm > 0 && Time.time >= orcarEm && !orcando) StartCoroutine(Orcar());
            if (noite && ciclo) ciclo.hora = 21f;
            else if (ciclo) ciclo.hora = 12f;
        }

        void LateUpdate()
        {
            if (!Aberto || !casa || !streetView || !streetView.cameraMapa) return;
            // Depois do street view (ordem 1000): a câmera é nossa enquanto o modo obra estiver aberto.
            var alvo = casa.transform.position + Vector3.up * (MontadorProjeto.AlturaCorpo(projeto) * 0.45f);
            var rot = Quaternion.Euler(pitch, yaw, 0);
            var cam = streetView.cameraMapa.transform;
            cam.SetPositionAndRotation(alvo - rot * Vector3.forward * dist, rot);
        }

        IEnumerator LerCasas()
        {
            lendoCasas = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, "/v1/world/me/properties", "GET", null, S.Token, x => r = x);
            casasEm = Time.time;
            if (r == null || !r.Ok) { lendoCasas = false; yield break; }
            minhasCasas.Clear();
            var comCasa = new HashSet<int>();
            foreach (var p in Json.Lista(r.dados, "properties"))
            {
                var tipo = Json.Texto(p, "type");
                var l = (int)Json.Numero(p, "lot_id", -1);
                comCasa.Add(l);
                if (Json.Texto(p, "phase") == "ready" && (tipo == "t1" || tipo == "t2" || tipo == "t3")) minhasCasas[l] = tipo;
            }
            // Fase 2: os lotes do jogador sem casa nas zonas de prédio abrem com o pronto da zona.
            yield return KitObra.Ler();
            Api.Resposta lotes = null;
            yield return Api.Chamar(Api.World, "/v1/world/me/lots", "GET", null, S.Token, x => lotes = x);
            if (lotes != null && lotes.Ok)
                foreach (var lt in Json.Lista(lotes.dados, "lots"))
                {
                    var l = (int)Json.Numero(lt, "id", -1);
                    if (!comCasa.Contains(l) && KitObra.ProntosZona.TryGetValue(Json.Texto(lt, "zone"), out var pronto)) minhasCasas[l] = pronto;
                }
            lendoCasas = false;
        }

        // ------------------------------------------------------------ abrir e fechar

        IEnumerator Abrir(int l, string tipo)
        {
            Avisar("Abrindo o modo obra…", 10);
            string erro = null;
            yield return KitObra.Ler(e => erro = e);
            if (!KitObra.Lido) { Avisar(erro ?? "O kit de peças não veio do world."); yield break; }

            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{l}", "GET", null, S.Token, x => r = x);
            if (r == null || !r.Ok) { Avisar(r?.erro ?? "O lote não veio do world."); yield break; }
            zona = Json.Texto(r.dados, "lot.zone", "residential");

            // O projeto: o rascunho, senão o vigente, senão o pronto do tipo na frente do lote.
            ProjetoCasa ativo = null, rascunho = null;
            baseCentavos = -1;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{l}/project", "GET", null, null, x => r = x);
            if (r.Ok)
            {
                ativo = ProjetoCasa.Ler(Json.Em(r.dados, "project.project"));
                baseCentavos = (long)Json.Numero(r.dados, "project.total_cents", -1);
            }
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{l}/project/draft", "GET", null, S.Token, x => r = x);
            if (r.Ok) rascunho = ProjetoCasa.Ler(Json.Em(r.dados, "draft.project"));
            var pronto = KitObra.Prontos.TryGetValue(tipo, out var j) ? ProjetoCasa.Ler(j) : new ProjetoCasa();
            if (ativo == null) imoveis.NaFrente(pronto, l);
            vigente = ativo ?? pronto;
            projeto = (rascunho ?? vigente).Copia();
            // O prédio do projeto (fase 2): a primeira obra cobra o prédio inteiro, sem a taxa de reforma.
            predio = tipo != "t1" && tipo != "t2" && tipo != "t3";
            taxaCentavos = predio && ativo == null ? 0 : KitObra.TaxaReformaCentavos;
            if (predio && ativo == null) baseCentavos = 0;
            if (baseCentavos < 0)
            {
                // Sem projeto vigente, a base da cobrança é o preço do projeto pronto do tipo neste lote.
                yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{l}/project/quote", "POST", pronto.Escrever(), S.Token, x => r = x);
                if (r.Ok) baseCentavos = (long)Json.Numero(r.dados, "cost.total_cents", -1);
            }

            lote = l;
            tipoCasa = tipo;
            yChao = CidadePittsburg.AlturaRuas + Calcada.MeioFio;
            Aberto = true;
            desfazer.Clear();
            refazer.Clear();
            orcamento = null;
            imoveis.Esconder(lote, true);
            if (streetView.jogador) streetView.jogador.Preso = true;
            ciclo = FindAnyObjectByType<CicloDia>();
            if (ciclo)
            {
                horaAntes = ciclo.hora;
                velocidadeAntes = ciclo.segundosPorHora;
                ciclo.segundosPorHora = 1e9f;
            }
            noite = ciclo && ciclo.Noite;
            yaw = (float)projeto.rotacao + 20f; // de frente, um pouco de lado
            dist = 26f + Mathf.Max(0, MontadorProjeto.AlturaCorpo(projeto) - 8f) * 1.4f; // o prédio alto cabe na tela
            ContornoDoLote();
            Remontar(false);
            Avisar(rascunho != null ? "Rascunho aberto." : "Modo obra: clique numa parede da casa para escolher a peça.");
        }

        void Fechar()
        {
            if (!Aberto) return;
            Aberto = false;
            confirmando = false;
            if (casa) Destroy(casa);
            if (destaque) Destroy(destaque);
            if (selecao) Destroy(selecao);
            if (linhaLote) Destroy(linhaLote.gameObject);
            if (linhaPlanta) Destroy(linhaPlanta.gameObject);
            if (imoveis) imoveis.Esconder(lote, false);
            if (streetView && streetView.jogador)
            {
                streetView.jogador.destino = null;
                streetView.jogador.Preso = false;
            }
            if (ciclo)
            {
                ciclo.hora = horaAntes;
                ciclo.segundosPorHora = velocidadeAntes;
            }
            lote = -1;
        }

        void OnDisable() => Fechar();

        // ------------------------------------------------------------ edição

        void Mudar(System.Action mudanca)
        {
            desfazer.Add(Json.Escrever(projeto.Escrever()));
            if (desfazer.Count > 100) desfazer.RemoveAt(0);
            refazer.Clear();
            mudanca();
            projeto.Aparar();
            Remontar(true);
        }

        void Voltar(List<string> de, List<string> para)
        {
            if (de.Count == 0) return;
            para.Add(Json.Escrever(projeto.Escrever()));
            projeto = ProjetoCasa.Ler(Json.Ler(de[de.Count - 1]));
            de.RemoveAt(de.Count - 1);
            Remontar(true);
        }

        void Remontar(bool orcar)
        {
            if (casa) Destroy(casa);
            var r = MontadorProjeto.Montar(projeto, transform, $"Obra no lote {lote}", colisor: false);
            casa = r.go;
            MontadorProjeto.Posicionar(casa.transform, projeto, yChao);
            Planta();
            Destacar(ref selecao, ladoSel, andarSel, vaoSel, 0.55f);
            orcarEm = Time.time + (orcar ? 0.5f : 0f);
        }

        /// <summary>Troca a forma (Shift), o material (Ctrl) ou o extra (Alt) da célula, na ordem do kit.</summary>
        void Trocar(string lado, int andar, int vao, string o)
        {
            if (lado == null) return;
            ladoSel = lado;
            andarSel = andar;
            vaoSel = vao;
            var c = projeto.Em(lado, andar, vao)?.Copia() ?? new ProjetoCasa.Celula { andar = andar, vao = vao };
            if (o == "forma")
            {
                var ops = KitObra.Opcoes("fachada", zona, andar);
                var i = ops.FindIndex(p => p.id == (c.peca ?? "parede_lisa"));
                var nova = ops.Count > 0 ? ops[(i + 1) % ops.Count] : null;
                c.peca = nova == null || nova.id == "parede_lisa" ? null : nova.id;
                c.material = null;
            }
            else if (o == "material")
            {
                var peca = KitObra.PecaDe(c.peca ?? "parede_lisa");
                if (peca?.material == null) { Avisar("Esta peça não troca de material."); return; }
                var ops = KitObra.MateriaisDo(peca.material);
                var i = ops.FindIndex(m => m.id == c.material);
                var prox = i + 1 >= ops.Count ? null : ops[i + 1].id;
                if (c.peca == null) c.peca = prox == null ? null : "parede_lisa";
                c.material = prox;
                if (c.peca == "parede_lisa" && prox == null) c.peca = null;
            }
            else
            {
                var ops = KitObra.Opcoes("extra", zona);
                var i = ops.FindIndex(p => p.id == c.extra);
                c.extra = i + 1 >= ops.Count ? null : ops[i + 1].id;
                c.materialExtra = null;
            }
            Mudar(() => projeto.Por(lado, c));
            var p2 = projeto.Em(lado, andar, vao);
            Avisar($"{NomeLado(lado)}, andar {andar}, vão {vao + 1}: {Rotulo(p2?.peca ?? "parede_lisa")}" + (p2?.material != null ? $" · {RotuloMaterial(p2.material)}" : "") + (p2?.extra != null ? $" · {Rotulo(p2.extra)}" : ""));
        }

        void Teclas()
        {
            var kb = Keyboard.current;
            if (kb == null || GUIUtility.keyboardControl != 0) return;
            var ctrl = kb.ctrlKey.isPressed;
            if (kb.escapeKey.wasPressedThisFrame) { if (confirmando) confirmando = false; else Fechar(); return; }
            if (ctrl && kb.zKey.wasPressedThisFrame) Voltar(desfazer, refazer);
            if (ctrl && kb.yKey.wasPressedThisFrame) Voltar(refazer, desfazer);
            if (kb.lKey.wasPressedThisFrame) noite = !noite;
            // A planta anda nos eixos da casa (u na largura, v na profundidade), em coordenadas da web.
            var r = (float)projeto.rotacao * Mathf.Deg2Rad;
            Vector2 u = new Vector2(Mathf.Cos(r), Mathf.Sin(r)), v = new Vector2(-Mathf.Sin(r), Mathf.Cos(r));
            var d = Vector2.zero;
            if (kb.leftArrowKey.wasPressedThisFrame) d -= u;
            if (kb.rightArrowKey.wasPressedThisFrame) d += u;
            if (kb.upArrowKey.wasPressedThisFrame) d -= v;
            if (kb.downArrowKey.wasPressedThisFrame) d += v;
            if (d != Vector2.zero) Mudar(() => { projeto.x += d.x * Passo; projeto.z += d.y * Passo; });
            if (kb.qKey.wasPressedThisFrame) Mudar(() => projeto.rotacao = Mathf.Repeat((float)projeto.rotacao - Giro, 360f));
            if (kb.eKey.wasPressedThisFrame) Mudar(() => projeto.rotacao = Mathf.Repeat((float)projeto.rotacao + Giro, 360f));
        }

        void Mouse()
        {
            var m = UnityEngine.InputSystem.Mouse.current;
            if (m == null || !streetView.cameraMapa) return;
            var pos = m.position.ReadValue();
            var sobrePainel = Painel.Contains(new Vector2(pos.x, Screen.height - pos.y)) || confirmando;
            var roda = m.scroll.ReadValue().y;
            if (!sobrePainel && Mathf.Abs(roda) > 0.01f) dist = Mathf.Clamp(dist * (roda > 0 ? 0.9f : 1.1f), 6f, 90f);

            // A célula sob o cursor (o raio no sistema local da casa).
            ladoSob = null;
            if (!sobrePainel && casa)
            {
                var raio = streetView.cameraMapa.GetComponent<Camera>().ScreenPointToRay(pos);
                var local = new Ray(casa.transform.InverseTransformPoint(raio.origin), casa.transform.InverseTransformDirection(raio.direction));
                if (MontadorProjeto.Acertar(projeto, local, out var l, out var a, out var v)) { ladoSob = l; andarSob = a; vaoSob = v; }
            }
            Destacar(ref destaque, ladoSob, andarSob, vaoSob, 0.3f);

            if (m.rightButton.wasPressedThisFrame) { inicioDireito = pos; arrastou = false; }
            if (m.rightButton.isPressed && (pos - inicioDireito).sqrMagnitude > 16) arrastou = true;
            if (m.rightButton.isPressed && arrastou && !sobrePainel)
            {
                var d = m.delta.ReadValue();
                yaw += d.x * 0.25f;
                pitch = Mathf.Clamp(pitch - d.y * 0.25f, 5f, 80f);
            }
            var kb = Keyboard.current;
            if (m.rightButton.wasReleasedThisFrame && !arrastou && !sobrePainel && kb != null)
            {
                if (kb.shiftKey.isPressed) Trocar(ladoSob, andarSob, vaoSob, "forma");
                else if (kb.ctrlKey.isPressed) Trocar(ladoSob, andarSob, vaoSob, "material");
                else if (kb.altKey.isPressed) Trocar(ladoSob, andarSob, vaoSob, "extra");
            }
            if (m.leftButton.wasPressedThisFrame && !sobrePainel && ladoSob != null)
            {
                ladoSel = ladoSob;
                andarSel = andarSob;
                vaoSel = vaoSob;
                Destacar(ref selecao, ladoSel, andarSel, vaoSel, 0.55f);
            }
        }

        void Controle()
        {
            var g = Gamepad.current;
            if (g == null) return;
            var s = g.rightStick.ReadValue();
            yaw += s.x * 90f * Time.deltaTime;
            pitch = Mathf.Clamp(pitch - s.y * 60f * Time.deltaTime, 5f, 80f);
            var mudou = false;
            if (g.dpad.left.wasPressedThisFrame) { vaoSel--; mudou = true; }
            if (g.dpad.right.wasPressedThisFrame) { vaoSel++; mudou = true; }
            if (g.dpad.up.wasPressedThisFrame) { andarSel++; mudou = true; }
            if (g.dpad.down.wasPressedThisFrame) { andarSel--; mudou = true; }
            if (g.leftShoulder.wasPressedThisFrame || g.rightShoulder.wasPressedThisFrame)
            {
                var i = System.Array.IndexOf(ProjetoCasa.Lados, ladoSel) + (g.rightShoulder.wasPressedThisFrame ? 1 : 3);
                ladoSel = ProjetoCasa.Lados[i % 4];
                mudou = true;
            }
            if (mudou)
            {
                vaoSel = Mathf.Clamp(vaoSel, 0, projeto.VaosDo(ladoSel) - 1);
                andarSel = Mathf.Clamp(andarSel, 0, projeto.andares - 1);
                Destacar(ref selecao, ladoSel, andarSel, vaoSel, 0.55f);
            }
            if (g.buttonWest.wasPressedThisFrame) Trocar(ladoSel, andarSel, vaoSel, "forma");
            if (g.buttonNorth.wasPressedThisFrame) Trocar(ladoSel, andarSel, vaoSel, "material");
            if (g.buttonEast.wasPressedThisFrame) Fechar();
        }

        // ------------------------------------------------------------ marcas na cena

        void Destacar(ref GameObject q, string lado, int andar, int vao, float alfa)
        {
            if (lado == null || !casa || andar < 0 || andar >= projeto.andares || vao < 0 || vao >= projeto.VaosDo(lado))
            {
                if (q) q.SetActive(false);
                return;
            }
            if (!q)
            {
                q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.name = "Célula";
                var mat = new Material(KitObra.MaterialUnity("destaque"));
                mat.SetColor("_BaseColor", new Color(0.1f, 0.85f, 1f, alfa));
                q.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            q.SetActive(true);
            var (c, n, _, largura, altura) = MontadorProjeto.Retangulo(projeto, lado, andar, vao);
            q.transform.SetPositionAndRotation(casa.transform.TransformPoint(c), Quaternion.LookRotation(-casa.transform.TransformDirection(n)));
            q.transform.localScale = new Vector3(largura - 0.1f, altura - 0.1f, 1);
        }

        void ContornoDoLote()
        {
            linhaLote = Linha("Divisas do lote", new Color(1f, 1f, 1f, 0.9f));
            var c = cidade.Contorno(lote, 0.25f);
            linhaLote.positionCount = c.Length;
            linhaLote.SetPositions(c);
        }

        void Planta()
        {
            if (!linhaPlanta) linhaPlanta = Linha("Planta da casa", Color.green);
            float w = MontadorProjeto.Meia(projeto.vaosLargura), d = MontadorProjeto.Meia(projeto.vaosProfundidade);
            linhaPlanta.positionCount = 4;
            for (var i = 0; i < 4; i++)
            {
                var p = new Vector3(i == 0 || i == 3 ? w : -w, 0.3f, i < 2 ? -d : d);
                linhaPlanta.SetPosition(i, casa.transform.TransformPoint(p));
            }
        }

        LineRenderer Linha(string nome, Color cor)
        {
            var l = new GameObject(nome).AddComponent<LineRenderer>();
            l.transform.SetParent(transform, false);
            l.loop = true;
            l.widthMultiplier = 0.25f;
            l.material = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            l.material.color = cor;
            l.startColor = l.endColor = cor;
            return l;
        }

        // ------------------------------------------------------------ world

        IEnumerator Orcar()
        {
            orcando = true;
            orcarEm = -1;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{lote}/project/quote", "POST", projeto.Escrever(), S.Token, x => r = x);
            orcando = false;
            if (!Aberto) yield break;
            if (r.Ok) orcamento = r.dados;
            else
            {
                orcamento = null;
                Avisar(r.erro ?? "O orçamento falhou.", 6);
            }
            var cabe = Checagem("fits_setback");
            if (linhaPlanta) linhaPlanta.material.color = cabe == null || Json.Em(cabe, "ok") is true ? Color.green : Color.red;
        }

        IEnumerator Salvar()
        {
            enviando = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{lote}/project/draft", "PUT", projeto.Escrever(), S.Token, x => r = x);
            enviando = false;
            Avisar(r.Ok ? "Rascunho salvo (nada foi cobrado)." : r.erro ?? "Não deu para salvar.");
        }

        IEnumerator Construir()
        {
            enviando = true;
            confirmando = false;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{lote}/project/build", "POST", projeto.Escrever(), S.Token, x => r = x);
            enviando = false;
            if (!r.Ok)
            {
                Avisar(r.erroCodigo switch
                {
                    "insufficient_thaler" => "THALER insuficiente para a obra.",
                    "insufficient_scity" => "SCITY insuficiente para a outorga onerosa.",
                    "units_lock_size" => "O prédio já tem unidades: a reforma não muda a planta, os andares nem o térreo.",
                    "lot_has_building" => "Este lote já tem um prédio de construtor.",
                    "project_rejected" => r.erro,
                    "work_in_progress" => "Já há uma obra em andamento neste lote.",
                    "tax_default" => "O lote tem imposto vencido: pague para construir.",
                    _ => r.erro ?? "A obra não foi feita.",
                }, 6);
                yield break;
            }
            var cobrado = (long)Json.Numero(r.dados, "project.charged_cents");
            var outorgaPaga = Json.Numero(r.dados, "project.outorga_scity");
            baseCentavos = (long)Json.Numero(r.dados, "project.total_cents");
            taxaCentavos = KitObra.TaxaReformaCentavos;
            vigente = projeto.Copia();
            Avisar($"Obra feita (versão {Json.Numero(r.dados, "project.version")}): {Thaler(cobrado)} THALER" + (outorgaPaga > 0 ? $" e {outorgaPaga:N2} SCITY de outorga." : "."), 6);
            imoveis.Recarregar();
        }

        /// <summary>Grava o projeto em edição como GLB, montado de novo na origem (o centro da planta, a frente em −z).</summary>
        async void BaixarGlb()
        {
            if (enviando) return;
            enviando = true;
            var nome = $"lote-{lote}-projeto";
            var r = MontadorProjeto.Montar(projeto, null, nome, colisor: false);
            try
            {
                var pasta = Path.Combine(Application.persistentDataPath, "Projetos");
                Directory.CreateDirectory(pasta);
                var arquivo = Path.Combine(pasta, $"{nome}.glb");
                var ok = await GravarGlb(r.go, nome, arquivo);
                Avisar(ok ? $"GLB salvo em {arquivo} ({r.triangulos} triângulos)." : "O GLB não foi gravado.", 10);
            }
            catch (System.Exception e)
            {
                Avisar($"O GLB não foi gravado: {e.Message}", 8);
            }
            finally
            {
                Destroy(r.go);
                enviando = false;
            }
        }

        /// <summary>GameObjectExport do glTFast (formato binário), por reflexão: o assembly glTFast.Export não tem
        /// referência automática.</summary>
        static Task<bool> GravarGlb(GameObject go, string nome, string arquivo)
        {
            const string asm = "glTFast.Export";
            var tExp = System.Type.GetType($"GLTFast.Export.GameObjectExport, {asm}");
            var tCfg = System.Type.GetType($"GLTFast.Export.ExportSettings, {asm}");
            var tFmt = System.Type.GetType($"GLTFast.Export.GltfFormat, {asm}");
            if (tExp == null || tCfg == null || tFmt == null) throw new System.InvalidOperationException("o glTFast.Export não está no jogo");
            var cfg = System.Activator.CreateInstance(tCfg);
            tCfg.GetProperty("Format").SetValue(cfg, System.Enum.Parse(tFmt, "Binary"));
            var ctor = tExp.GetConstructors()[0];
            var args = new object[ctor.GetParameters().Length];
            args[0] = cfg;
            var exp = ctor.Invoke(args);
            tExp.GetMethod("AddScene", new[] { typeof(GameObject[]), typeof(string) }).Invoke(exp, new object[] { new[] { go }, nome });
            var salvar = tExp.GetMethod("SaveToFileAndDispose", new[] { typeof(string), typeof(CancellationToken) });
            return (Task<bool>)salvar.Invoke(exp, new object[] { arquivo, CancellationToken.None });
        }

        object Checagem(string codigo)
        {
            foreach (var c in Json.Lista(orcamento, "checks"))
                if (Json.Texto(c, "code") == codigo) return c;
            return null;
        }

        long Total => orcamento == null ? -1 : (long)Json.Numero(orcamento, "cost.total_cents", -1);
        long Cobranca => Total < 0 || baseCentavos < 0 ? -1 : System.Math.Max(0, Total - baseCentavos) + taxaCentavos;
        double OutorgaScity => orcamento == null ? 0 : Json.Numero(orcamento, "outorga.scity");
        bool Valido => orcamento != null && Json.Em(orcamento, "valid") is true;

        // ------------------------------------------------------------ tela

        Rect Painel => new Rect(12 * esc, 80 * esc, 330 * esc, Screen.height - 100 * esc);
        float esc = 1;
        GUIStyle sCaixa, sTitulo, sTexto, sBotao, sAviso;

        void Estilos()
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCaixa != null && Mathf.Approximately(sTexto.fontSize, Mathf.RoundToInt(12 * esc))) return;
            sCaixa = VisualCelular.Fatia(14, new Color(0.08f, 0.1f, 0.14f, 0.92f));
            sCaixa.padding = new RectOffset(Mathf.RoundToInt(12 * esc), Mathf.RoundToInt(12 * esc), Mathf.RoundToInt(10 * esc), Mathf.RoundToInt(10 * esc));
            sTitulo = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * esc), fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            sTexto = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(12 * esc), wordWrap = true, richText = true, normal = { textColor = new Color(0.86f, 0.9f, 0.95f) } };
            sBotao = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(12 * esc) };
            sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
            sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
            sAviso.fontSize = Mathf.RoundToInt(14 * esc);
            sAviso.fontStyle = FontStyle.Bold;
            sAviso.alignment = TextAnchor.MiddleCenter;
            sAviso.border = new RectOffset(18, 18, 18, 18);
        }

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo || Celular.Aberto || InteriorCasa.Dentro) return;
            Estilos();
            GUI.depth = -6;
            if (!Aberto)
            {
                var aqui = CasaAqui;
                var texto = Time.time < mensagemAte ? mensagem : aqui == null ? null : aqui.StartsWith("t") ? "O: modo obra (editar a casa)" : "O: modo obra (projetar o prédio)";
                if (texto != null) GUI.Label(new Rect(Screen.width / 2f - 170 * esc, Screen.height - 120 * esc, 340 * esc, 36 * esc), texto, sAviso);
                return;
            }
            GUILayout.BeginArea(Painel, sCaixa);
            GUILayout.Label($"Obra · lote {lote} · {NomeTipo(tipoCasa)}", sTitulo);
            GUILayout.Space(4 * esc);
            Slider("Largura", ref projeto.vaosLargura, 1, MaxVaos, $"{projeto.vaosLargura * KitObra.Vao:0} m");
            Slider("Profundidade", ref projeto.vaosProfundidade, 1, MaxVaos, $"{projeto.vaosProfundidade * KitObra.Vao:0} m");
            Slider("Andares", ref projeto.andares, 1, MaxAndares, $"{projeto.andares}");
            Ciclar("Parede", projeto.parede, KitObra.MateriaisDo("parede"), v => projeto.parede = v);
            Ciclar("Esquadrias", projeto.moldura, KitObra.MateriaisDo("esquadria"), v => projeto.moldura = v);
            var coberturas = KitObra.Opcoes("cobertura", zona);
            if (GUILayout.Button($"Telhado: {Rotulo(projeto.cobertura)}", sBotao))
            {
                var i = coberturas.FindIndex(p => p.id == projeto.cobertura);
                if (coberturas.Count > 0) Mudar(() => projeto.cobertura = coberturas[(i + 1) % coberturas.Count].id);
            }
            Ciclar("Telhas", projeto.telha, KitObra.MateriaisDo("cobertura"), v => projeto.telha = v);
            if (zona != "residential" && zona != "rural" && GUILayout.Button($"Térreo: {projeto.terreo}", sBotao))
                Mudar(() => projeto.terreo = projeto.terreo == "comercial" ? "residencial" : "comercial");

            GUILayout.Space(6 * esc);
            var cel = projeto.Em(ladoSel, andarSel, vaoSel);
            GUILayout.Label($"<b>{NomeLado(ladoSel)}, andar {andarSel}, vão {vaoSel + 1}</b>: {Rotulo(cel?.peca ?? "parede_lisa")}" + (cel?.material != null ? $" · {RotuloMaterial(cel.material)}" : "") + (cel?.extra != null ? $" · {Rotulo(cel.extra)}" : ""), sTexto);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Forma", sBotao)) Trocar(ladoSel, andarSel, vaoSel, "forma");
            if (GUILayout.Button("Material", sBotao)) Trocar(ladoSel, andarSel, vaoSel, "material");
            if (GUILayout.Button("Extra", sBotao)) Trocar(ladoSel, andarSel, vaoSel, "extra");
            GUILayout.EndHorizontal();
            GUILayout.Label("Shift + botão direito: forma · Ctrl: material · Alt: extra · setas movem, Q/E giram · L: dia/noite · Ctrl+Z desfaz", sTexto);

            GUILayout.Space(6 * esc);
            if (orcamento == null) GUILayout.Label(orcando ? "Orçando no world…" : "Sem orçamento.", sTexto);
            else
            {
                foreach (var c in Json.Lista(orcamento, "checks")) GUILayout.Label(Linha(c), sTexto);
                GUILayout.Label($"Medidas: {Json.Numero(orcamento, "size.width_m"):0} × {Json.Numero(orcamento, "size.depth_m"):0} m, {Json.Numero(orcamento, "size.height_m"):0.0} m de altura, {Json.Numero(orcamento, "size.gfa_m2"):0} m²", sTexto);
                var porque = taxaCentavos > 0 ? "diferença para a casa atual + taxa" : "o prédio novo inteiro";
                GUILayout.Label($"Preço do projeto: <b>{Thaler(Total)} THALER</b>" + (Cobranca >= 0 ? $"\nA obra cobra: <b>{Thaler(Cobranca)} THALER</b> ({porque})" : "") + "\n<i>Valores provisórios.</i>", sTexto);
                if (OutorgaScity > 0)
                    GUILayout.Label($"<color=#F5B942>Outorga onerosa: <b>{OutorgaScity:N2} SCITY</b></color> ({Json.Numero(orcamento, "outorga.m2"):0.##} m² a {Json.Numero(orcamento, "outorga.scity_per_m2"):0.##} SCITY/m²)", sTexto);
                if (Json.Numero(orcamento, "outorga.credit_m2") > 0)
                    GUILayout.Label($"Outorga já paga no lote: {Json.Numero(orcamento, "outorga.credit_m2"):0.##} m²", sTexto);
            }
            GUILayout.FlexibleSpace();
            GUI.enabled = !enviando;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(noite ? "Ver de dia" : "Ver à noite", sBotao)) noite = !noite;
            if (GUILayout.Button("Voltar à atual", sBotao)) Mudar(() => projeto = vigente.Copia());
            if (GUILayout.Button("Baixar GLB", sBotao)) BaixarGlb();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Salvar rascunho", sBotao)) StartCoroutine(Salvar());
            GUI.enabled = !enviando && Valido && !orcando && orcarEm < 0;
            if (GUILayout.Button("Construir…", sBotao)) confirmando = true;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Sair (Esc)", sBotao)) Fechar();
            GUILayout.EndArea();

            if (confirmando)
            {
                var r = new Rect(Screen.width / 2f - 190 * esc, Screen.height / 2f - 80 * esc, 380 * esc, (OutorgaScity > 0 ? 180 : 140) * esc);
                GUILayout.BeginArea(r, sCaixa);
                GUILayout.Label("Construir este projeto?", sTitulo);
                GUILayout.Label($"Cobra <b>{Thaler(Cobranca)} THALER</b> da sua conta agora. A diferença não volta se você reformar para um projeto mais barato.", sTexto);
                if (OutorgaScity > 0) GUILayout.Label($"Antes, cobra <b>{OutorgaScity:N2} SCITY</b> de outorga onerosa. A área paga fica no lote.", sTexto);
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Construir", sBotao)) StartCoroutine(Construir());
                if (GUILayout.Button("Cancelar", sBotao)) confirmando = false;
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
            }
            if (Time.time < mensagemAte) GUI.Label(new Rect(Screen.width / 2f - 220 * esc + 170 * esc, Screen.height - 74 * esc, 440 * esc, 38 * esc), mensagem, sAviso);
        }

        void Slider(string nome, ref int valor, int min, int max, string texto)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{nome}: {texto}", sTexto, GUILayout.Width(130 * esc));
            var novo = Mathf.RoundToInt(GUILayout.HorizontalSlider(valor, min, max));
            GUILayout.EndHorizontal();
            if (novo == valor) return;
            if (nome == "Largura") Mudar(() => projeto.vaosLargura = novo);
            else if (nome == "Profundidade") Mudar(() => projeto.vaosProfundidade = novo);
            else Mudar(() => projeto.andares = novo);
        }

        void Ciclar(string nome, string atual, List<KitObra.MaterialKit> ops, System.Action<string> por)
        {
            if (!GUILayout.Button($"{nome}: {RotuloMaterial(atual)}", sBotao) || ops.Count == 0) return;
            var i = ops.FindIndex(m => m.id == atual);
            var prox = ops[(i + 1) % ops.Count].id;
            Mudar(() => por(prox));
        }

        static string Linha(object c)
        {
            var ok = Json.Em(c, "ok") is true;
            var marca = ok ? "<color=#7CFC9A>✔</color>" : "<color=#FF7A7A>✘</color>";
            switch (Json.Texto(c, "code"))
            {
                case "fits_setback":
                    if (Json.Em(c, "inside") is false) return $"{marca} Recuo: a casa sai do lote";
                    return $"{marca} Recuo: frente {Json.Numero(c, "front_m"):0.0} m (mínimo {Json.Numero(c, "required_front_m"):0.#}), lados e fundos {Json.Numero(c, "min_distance_m"):0.0} m (mínimo {Json.Numero(c, "required_m"):0.#})";
                case "height": return $"{marca} Altura: {Json.Numero(c, "value_m"):0.0} m (gabarito {Json.Numero(c, "max_m"):0} m)";
                case "far":
                    if (Json.Texto(c, "severity") == "fee")
                        return $"<color=#F5B942>⚠</color> Área: {Json.Numero(c, "gfa_m2"):0} m² (até {Json.Numero(c, "max_m2"):0} m² no lote): {Json.Numero(c, "outorga_m2"):0.##} m² pagam outorga";
                    return $"{marca} Área: {Json.Numero(c, "gfa_m2"):0} m² (até {Json.Numero(c, "max_m2"):0} m² no lote)";
                case "triangles": return $"{marca} Triângulos: {Json.Numero(c, "value"):0} (até {Json.Numero(c, "max"):0})";
                default: return $"{marca} {Json.Texto(c, "code")}";
            }
        }

        static string Thaler(long centavos) => centavos < 0 ? "…" : (centavos / 100.0).ToString("N2", Formato.Br);
        static string Rotulo(string id) => KitObra.PecaDe(id)?.rotulo ?? id;
        static string RotuloMaterial(string id) => KitObra.MaterialDe(id)?.rotulo ?? id;
        static string NomeTipo(string t) => t == "t1" ? "Casa T1" : t == "t2" ? "Casa T2" : t == "t3" ? "Casa T3" : t == "loja" ? "Loja" : t == "predio" ? "Prédio" : t;
        static string NomeLado(string l) => l == "frente" ? "Frente" : l == "fundos" ? "Fundos" : l == "esquerda" ? "Esquerda" : "Direita";

        void Avisar(string texto, float segundos = 3.5f)
        {
            mensagem = texto;
            mensagemAte = Time.time + segundos;
        }
    }
}
