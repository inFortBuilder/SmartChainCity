// As casas dos jogadores nos lotes, no street view, como o imoveis.js do mapa web (biblioteca de imóveis).
// - A lista vem do world, por bairro (GET /v1/world/cities/:code/districts/:order/properties): o tipo, o nível e se está
//   pronto. O bairro é o do lote mais perto do avatar; a lista é refeita a cada 60 s ou ao mudar de bairro.
// - O modelo da Casa T1 vem de `.local/imoveis/house-t1/house-t1-unity.glb` (fora do git: licença não confirmada); sem
//   o arquivo, a casa não aparece. A T2 e a T3 usam o da T1 até terem o próprio. O modelo cresce 30% para o pé-direito
//   ficar com ~3 m.
// - Cada casa fica na frente do lote (a fachada a 4 m da divisa da frente), de frente para a rua mais perto, na altura
//   do meio-fio. Se o lote é pequeno, encolhe para caber (até 80% dele). Em obra: um tapume laranja.
// - A casa segura o avatar (colisor nas malhas). Um caminho de concreto de 2,4 m vai da porta até a rua.
// - Perto da porta (3,5 m) aparece "Entrar": o E pergunta ao world se pode entrar (GET .../lots/:id/visit; quem
//   entra é o dono, o morador e os convidados). Liberada, o avatar entra no interior da casa (InteriorCasa.cs) ou do prédio
//   (InteriorPredio.cs); se não,
//   aparece o motivo.
// - Com o SCC Kit do world (ADR-0018), a casa é montada pelo projeto: o do dono (o vigente, que vem na lista do bairro)
//   ou o pronto do tipo, na frente do lote. O modelo de .local/ só fica para quando o kit não vem. O modo obra
//   (Obra/ModoObra.cs) edita a casa do dono no lugar.
// - A casa modular, montada e comprada no SCC Builder, é desenhada peça por peça (Obra/CasaModular.cs) onde o dono a pôs no
//   lote, com as cercas da divisa. O avatar entra nela mesma (InteriorModular.cs).
// - Os prédios com alvará vêm na mesma lista: os do projeto são montados como as casas, e os do SCC Builder pelo modelo do
//   construtor (PredioConstrutor.cs). Perto da porta, o U abre o prédio no celular: as unidades (E3.11) e a denúncia (E3.12).
//
// PREMISSAS (as da web): casas a até 250 m do avatar, e prédios do SCC Builder a até 500 m (são altos); lista refeita a cada 60 s; recuo de 4 m; a porta 1,2 m à frente da
// fachada; caminho de 2,4 m.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Obra;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public class ImoveisRua : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public GrafoRuas grafo;
        public RuaViva rua;
        public Material materialBase;
        InteriorCasa interior;
        public string casaGlb = "../../.local/imoveis/house-t1/house-t1-unity.glb";

        public const float Raio = 250f, RaioPredio = 500f, RepeteModeloS = 300f, RefazS = 60f, Ocupa = 0.8f, Porta = 1.2f, Alcance = 3.5f, Recuo = 4f, Caminho = 2.4f, EscalaModelo = 1.3f;

        static readonly Dictionary<string, string> Tipos = new Dictionary<string, string> { ["t1"] = "Casa T1", ["t2"] = "Casa T2", ["t3"] = "Casa T3", ["modular"] = "Casa modular", ["projeto"] = "Prédio", ["modelo"] = "Prédio" };

        sealed class Imovel
        {
            public string id, tipo, rotulo, fase;
            public int lote, versao;
            /// <summary>O projeto vigente da casa (null: o pronto do tipo).</summary>
            public ProjetoCasa projeto;
            /// <summary>O prédio com alvará deste lote (null: é uma casa).</summary>
            public DadosPredio predio;
        }

        /// <summary>Onde a casa fica no lote (coordenadas web): o centro, o rumo da frente, a escala e a porta.</summary>
        public struct Lugar
        {
            public Vector2 centro, porta;
            public float rumo, escala;
            /// <summary>Quantos metros o caminho pula a partir da porta (o dono já fez um caminho no jardim).</summary>
            public float pula;
        }

        sealed class Feita
        {
            public Imovel imovel;
            public GameObject go, caminho;
            public PredioConstrutor predio; // o prédio do SCC Builder
            public CasaModular.Montada modular; // a casa montada no SCC Builder, com a porta da frente dela
            public CasaModular.Peca entrada;
            public float feitaEm;
            public Lugar lugar;
            public Calcada.Grade gradeDoCaminho; // a calçada com que o caminho foi cortado no meio-fio
        }

        readonly Dictionary<string, Feita> feitas = new Dictionary<string, Feita>();
        List<Imovel> lista = new List<Imovel>();
        int bairro = -1;
        float listaEm = -999, proximaChecagem;
        bool lendo, montando, semModelo;
        GLTFast.GltfImport gltf;
        Vector3 tamanhoModelo;
        Material tapume, concreto;
        Feita perto;
        string aviso;
        float avisoAte;
        bool perguntando;

        public int Quantas => feitas.Count;
        public int NaLista => lista.Count;
        public int Bairro => bairro;
        public string Perto => perto != null ? $"{perto.imovel.rotulo} lote {perto.imovel.lote}" : null;
        /// <summary>O prédio com unidades da porta mais perto (null: não há).</summary>
        public string PredioPerto => perto?.imovel.predio?.id;
        public string Aviso => Time.time < avisoAte ? aviso : null;

        void Start()
        {
            if (!cidade) cidade = FindAnyObjectByType<CidadePittsburg>();
            if (!streetView) streetView = FindAnyObjectByType<StreetViewCidade>();
            if (!grafo) grafo = FindAnyObjectByType<GrafoRuas>();
            if (!rua) rua = FindAnyObjectByType<RuaViva>();
            interior = gameObject.AddComponent<InteriorCasa>();
            interior.streetView = streetView;
            interior.celular = FindAnyObjectByType<Celular>();
            interior.materialBase = materialBase;
            var obra = gameObject.AddComponent<ModoObra>();
            obra.imoveis = this;
            obra.cidade = cidade;
            obra.streetView = streetView;
            StartCoroutine(KitObra.Ler());
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            tapume = new Material(lit) { color = new Color(0.976f, 0.451f, 0.086f) };
            concreto = new Material(lit) { color = new Color(0.812f, 0.792f, 0.761f) };
        }

        void Update()
        {
            var ativo = streetView && streetView.Ativo && streetView.jogador && cidade && cidade.Pronto && !InteriorCasa.Dentro;
            if (!ativo)
            {
                perto = null;
                return;
            }
            var eu = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);
            if (Time.time >= proximaChecagem)
            {
                proximaChecagem = Time.time + 1f;
                var b = BairroAqui();
                if (b >= 0 && !lendo && (b != bairro || Time.time - listaEm > RefazS)) StartCoroutine(Ler(b));
                if (!montando) StartCoroutine(Sincronizar(eu));
            }

            // O caminho é refeito quando chega uma calçada que cobre a porta (o corte no meio-fio fica certo).
            var g = rua ? rua.Grade : null;
            if (g != null)
                foreach (var f in feitas.Values)
                    if (f.imovel.fase == "ready" && f.gradeDoCaminho != g && g.At(f.lugar.porta.x, f.lugar.porta.y) >= 0)
                    {
                        if (f.caminho) Destroy(f.caminho);
                        f.caminho = CaminhoDeEntrada(f.lugar, CidadePittsburg.AlturaRuas + Calcada.MeioFio);
                        f.gradeDoCaminho = g;
                    }

            // A porta mais perto, ao alcance.
            perto = null;
            var melhor = Alcance;
            foreach (var f in feitas.Values)
            {
                if (f.imovel.fase != "ready") continue;
                var d = (f.lugar.porta - eu).magnitude;
                if (d < melhor) { melhor = d; perto = f; }
            }
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto && !ModoObra.Aberto;
            if (perto != null && e && !perguntando) StartCoroutine(Visitar(perto));
            var u = Keyboard.current != null && Keyboard.current.uKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto && !ModoObra.Aberto;
            if (perto?.imovel.predio != null && u) VerUnidades(perto);
        }

        /// <summary>Abre as unidades do prédio no app Casa do celular.</summary>
        void VerUnidades(Feita f)
        {
            var s = Sessao.Atual;
            if (s == null || !s.Logado) Avisar("Entre no jogo (aba Jogo) para ver o prédio.");
            else if (interior.celular) interior.celular.AbrirUnidades(f.imovel.predio.id, f.imovel.lote);
        }

        /// <summary>O bairro do lote embaixo do avatar, ou do mais perto até 40 m (na rua não há lote embaixo).</summary>
        int BairroAqui()
        {
            var p = streetView.jogador.transform.position;
            var lote = cidade.LoteEm(p);
            for (var r = 5f; lote < 0 && r <= 40f; r += 5f)
                for (var k = 0; k < 8 && lote < 0; k++)
                {
                    var a = k / 8f * Mathf.PI * 2;
                    lote = cidade.LoteEm(p + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r));
                }
            return lote >= 0 ? cidade.Bairro(lote) : bairro;
        }

        IEnumerator Ler(int b)
        {
            lendo = true;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/districts/{b}/properties", "GET", null, null, x => r = x);
            lendo = false;
            listaEm = Time.time;
            if (r == null || !r.Ok) yield break;
            bairro = b;
            var nova = new List<Imovel>();
            foreach (var p in Json.Lista(r.dados, "properties"))
            {
                var tipo = Json.Texto(p, "type");
                nova.Add(new Imovel
                {
                    id = Json.Texto(p, "id"),
                    lote = (int)Json.Numero(p, "lot_id", -1),
                    tipo = tipo,
                    rotulo = Json.Texto(p, "label", Tipos.TryGetValue(tipo, out var t) ? t : tipo),
                    fase = Json.Texto(p, "phase", "building"),
                    versao = (int)Json.Numero(p, tipo == "modular" ? "house_version" : "project.version", 0),
                    projeto = ProjetoCasa.Ler(Json.Em(p, "project.data")),
                });
            }
            var predios = new Dictionary<int, DadosPredio>();
            foreach (var p in Json.Lista(r.dados, "buildings"))
            {
                var lote = (int)Json.Numero(p, "lot_id", -1);
                var lugar = Json.Lista(p, "position");
                var d = predios[lote] = new DadosPredio
                {
                    id = Json.Texto(p, "id"),
                    sha = Json.Texto(p, "model_sha256"),
                    giro = (float)Json.Numero(p, "rotation_deg", 0),
                    altura = (float)Json.Numero(p, "height_m", 0),
                    area = (float)Json.Numero(p, "footprint_m2", 0),
                    andares = (int)Json.Numero(p, "floors", 1),
                };
                if (lugar.Count == 2) d.centro = new Vector2(System.Convert.ToSingle(lugar[0]), System.Convert.ToSingle(lugar[1]));
                if (Json.Em(p, "project") is true || lugar.Count != 2) continue; // o do projeto vem em `projects`
                nova.Add(new Imovel { id = $"predio:{d.id}", lote = lote, tipo = "modelo", rotulo = "Prédio", fase = "ready", predio = d });
            }
            // Fase 2 (ADR-0018): o prédio do projeto, no lote sem casa das zonas de comércio, só pelo projeto.
            foreach (var p in Json.Lista(r.dados, "projects"))
            {
                var lote = (int)Json.Numero(p, "lot_id", -1);
                nova.Add(new Imovel
                {
                    id = $"projeto:{lote}",
                    lote = lote,
                    tipo = "projeto",
                    rotulo = "Prédio",
                    fase = "ready",
                    versao = (int)Json.Numero(p, "version", 0),
                    projeto = ProjetoCasa.Ler(Json.Em(p, "data")),
                    predio = predios.TryGetValue(lote, out var alvara) ? alvara : null,
                });
            }
            lista = nova;
        }

        IEnumerator Sincronizar(Vector2 eu)
        {
            montando = true;
            var quer = new Dictionary<string, Imovel>();
            foreach (var p in lista)
            {
                if (p.lote < 0 || p.lote >= cidade.TotalLotes) continue;
                if ((CentroWeb(p.lote) - eu).magnitude <= (p.tipo == "modelo" ? RaioPredio : Raio)) quer[p.id] = p;
            }
            // Saiu do raio, sumiu ou mudou (ficou pronto, trocou de tipo): tira para refazer.
            var tirar = new List<string>();
            foreach (var kv in feitas)
                if (!quer.TryGetValue(kv.Key, out var p) || p.fase != kv.Value.imovel.fase || p.tipo != kv.Value.imovel.tipo || p.versao != kv.Value.imovel.versao
                    || p.tipo == "modelo" && p.predio.sha != kv.Value.imovel.predio?.sha) tirar.Add(kv.Key); // a Prefeitura escondeu ou devolveu o modelo
                else
                {
                    kv.Value.imovel.predio = p.predio; // o alvará pode chegar depois do desenho
                    // O modelo que não veio: tenta de novo de tempos em tempos.
                    if (kv.Value.predio != null && kv.Value.predio.simples && p.predio.TemModelo && Time.time - kv.Value.feitaEm > RepeteModeloS) tirar.Add(kv.Key);
                }
            foreach (var id in tirar)
            {
                if (feitas[id].predio != null) feitas[id].predio.Destruir();
                else Destroy(feitas[id].go);
                if (feitas[id].caminho) Destroy(feitas[id].caminho);
                feitas.Remove(id);
            }
            foreach (var kv in quer)
            {
                if (feitas.ContainsKey(kv.Key)) continue;
                Feita f = null;
                yield return Montar(kv.Value, x => f = x);
                if (f == null) continue;
                feitas[kv.Key] = f;
                if (escondido == kv.Value.lote) f.go.SetActive(false);
            }
            montando = false;
        }

        IEnumerator Montar(Imovel p, System.Action<Feita> pronto)
        {
            var anel = Anel(p.lote);
            var c = Centro(anel);
            var rua = RuaPerto(c, 80);
            var y = CidadePittsburg.AlturaRuas + Calcada.MeioFio;
            var tipoConhecido = Tipos.ContainsKey(p.tipo);
            GameObject go;
            Lugar lugar;
            PredioConstrutor predio = null;
            CasaModular.Montada modular = null;
            CasaModular.Peca entrada = null;
            if (p.fase != "ready" || !tipoConhecido)
            {
                // Em obra (ou tipo sem modelo): o tapume.
                lugar = NoLote(anel, rua, 10, 10);
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"Obra no lote {p.lote}";
                go.GetComponent<MeshRenderer>().sharedMaterial = tapume;
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(lugar.centro.x, y + 1.1f, lugar.centro.y), Quaternion.Euler(0, -lugar.rumo * Mathf.Rad2Deg, 0));
                go.transform.localScale = new Vector3(10 * lugar.escala, 2.2f, 10 * lugar.escala);
            }
            else if (p.tipo == "modelo")
            {
                yield return PredioConstrutor.Montar(p.predio, transform, $"{p.rotulo} no lote {p.lote}", y, x => predio = x);
                if (predio == null) yield break;
                go = predio.go;
                lugar = PortaDoPredio(p.predio, predio.meia, rua);
            }
            else if (p.tipo == "modular")
            {
                // A casa montada no SCC Builder: a lista de peças vem à parte, e a planta diz onde ela fica no lote.
                if (tentarDeNovo.TryGetValue(p.id, out var quando) && Time.time < quando) yield break;
                tentarDeNovo[p.id] = Time.time + EsperaS;
                Api.Resposta r = null;
                yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{p.lote}/house", "GET", null, null, x => r = x);
                var casa = r != null && r.Ok ? CasaModular.Ler(Json.Em(r.dados, "house.data")) : null;
                if (casa == null) yield break;
                // No chão que se vê (10 cm abaixo do nível das ruas, RegiaoCidade.BaseY), e não no nível da calçada: as plantas
                // e as cercas nascem da grama. O piso de dentro (+20 cm) continua acima do chão em que o avatar pisa.
                yield return CasaModular.Montar(casa, transform, $"{p.rotulo} no lote {p.lote}", CidadePittsburg.AlturaRuas - 0.09f, x => modular = x);
                if (modular == null) yield break;
                tentarDeNovo.Remove(p.id);
                go = modular.go;
                (entrada, lugar) = PortaDaModular(modular, rua);
                if (casa.pecas.Exists(o => o.id == "caminho"))
                {
                    var passo = new Vector2(Mathf.Sin(lugar.rumo), Mathf.Cos(lugar.rumo)) * 0.25f;
                    var q = lugar.porta;
                    while (lugar.pula < 30 && DentroDoAnel(anel, q)) { q += passo; lugar.pula += 0.25f; }
                }
            }
            else if (ProjetoDa(p) is ProjetoCasa proj)
            {
                // A casa pelo projeto (o do dono ou o pronto do tipo), no lugar que o projeto diz.
                var feita = MontadorProjeto.Montar(proj, transform, $"{p.rotulo} no lote {p.lote}");
                go = feita.go;
                MontadorProjeto.Posicionar(go.transform, proj, y);
                var r = (float)proj.rotacao * Mathf.Deg2Rad;
                var rumo = Mathf.PI - r; // a frente (−v) fica virada para (sin rumo, cos rumo)
                var frente = new Vector2(Mathf.Sin(rumo), Mathf.Cos(rumo));
                var porta = CidadePittsburg.ParaWeb(go.transform.TransformPoint(feita.portaLocal));
                lugar = new Lugar { centro = new Vector2((float)proj.x, (float)proj.z), rumo = rumo, escala = 1, porta = porta + frente * Porta };
            }
            else
            {
                if (gltf == null && !semModelo) yield return Carregar();
                if (gltf == null) yield break;
                var k = EscalaModelo;
                lugar = NoLote(anel, rua, tamanhoModelo.x * k, tamanhoModelo.z * k);
                go = new GameObject($"{p.rotulo} no lote {p.lote}");
                go.transform.SetParent(transform, false);
                var inst = gltf.InstantiateMainSceneAsync(go.transform);
                while (!inst.IsCompleted) yield return null;
                go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(lugar.centro.x, y, lugar.centro.y), Quaternion.Euler(0, -lugar.rumo * Mathf.Rad2Deg, 0));
                go.transform.localScale = Vector3.one * (lugar.escala * k);
                // A casa segura o avatar: colisor em cada malha.
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                    if (mf.sharedMesh) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            var f = new Feita { imovel = p, go = go, lugar = lugar, predio = predio, modular = modular, entrada = entrada, feitaEm = Time.time };
            if (p.fase == "ready" && tipoConhecido) f.caminho = CaminhoDeEntrada(lugar, y);
            if (f.caminho && escondido == p.lote) f.caminho.SetActive(false);
            pronto(f);
        }

        const float EsperaS = 20f;
        readonly Dictionary<string, float> tentarDeNovo = new Dictionary<string, float>();

        /// <summary>A porta da frente da casa modular: a porta para fora, no térreo, mais perto da rua.</summary>
        static (CasaModular.Peca, Lugar) PortaDaModular(CasaModular.Montada m, Vector2? rua)
        {
            Vector2 Web(Vector2 q) => CidadePittsburg.ParaWeb(m.go.transform.TransformPoint(new Vector3(-q.x, 0, q.y)));
            CasaModular.Peca melhor = null;
            var perto = float.MaxValue;
            foreach (var o in m.casa.pecas)
            {
                if (o.andar != 0 || !CasaModular.PortaDaRua(o.id)) continue;
                var p = Web(o.Ponto(0, 0));
                var d = rua.HasValue ? (rua.Value - p).magnitude : -o.z;
                if (d < perto) { perto = d; melhor = o; }
            }
            var centro = Web(Vector2.zero);
            // O world só vende casa com porta para fora; sem ela, a entrada fica no meio.
            if (melhor == null) return (null, new Lugar { centro = centro, escala = 1, porta = centro });
            var fora = Web(melhor.Ponto(0, Porta));
            var n = fora - Web(melhor.Ponto(0, 0));
            return (melhor, new Lugar { centro = centro, rumo = Mathf.Atan2(n.x, n.y), escala = 1, porta = fora });
        }

        /// <summary>
        /// A porta do prédio do SCC Builder. O modelo não diz onde ela fica: vale o meio da face virada para a rua.
        /// </summary>
        static Lugar PortaDoPredio(DadosPredio d, Vector2 meia, Vector2? rua)
        {
            var g = d.giro * Mathf.Deg2Rad;
            Vector2 frente = new Vector2(Mathf.Sin(g), Mathf.Cos(g)), lado = new Vector2(Mathf.Cos(g), -Mathf.Sin(g));
            var melhor = frente * meia.y;
            var normal = frente;
            if (rua.HasValue)
            {
                var perto = float.MaxValue;
                foreach (var (n, m) in new[] { (frente, meia.y), (-frente, meia.y), (lado, meia.x), (-lado, meia.x) })
                {
                    var dist = (rua.Value - d.centro - n * m).sqrMagnitude;
                    if (dist < perto) { perto = dist; melhor = n * m; normal = n; }
                }
            }
            return new Lugar { centro = d.centro, rumo = Mathf.Atan2(normal.x, normal.y), escala = 1, porta = d.centro + melhor + normal * Porta };
        }

        /// <summary>O projeto da casa: o vigente do dono ou, com o kit lido, o pronto do tipo na frente do lote.</summary>
        ProjetoCasa ProjetoDa(Imovel p)
        {
            if (p.projeto != null) return p.projeto;
            if (!KitObra.Prontos.TryGetValue(p.tipo, out var j)) return null;
            var pronto = ProjetoCasa.Ler(j);
            NaFrente(pronto, p.lote);
            return pronto;
        }

        /// <summary>Põe o projeto na frente do lote, de frente para a rua mais perto (a fachada a `Recuo` m da divisa).</summary>
        public void NaFrente(ProjetoCasa p, int lote)
        {
            var anel = Anel(lote);
            var l = NoLote(anel, RuaPerto(Centro(anel), 80), p.vaosLargura * KitObra.Vao, p.vaosProfundidade * KitObra.Vao);
            p.rotacao = System.Math.Round(Mathf.Repeat(180f - l.rumo * Mathf.Rad2Deg, 360f));
            // Com a divisa da frente torta, a ponta da fachada fica a menos de `Recuo` m: a casa recua de 10 em 10 cm
            // até caber o jardim da frente, como o world confere (fits_setback, front_m).
            var r = (float)p.rotacao * Mathf.Deg2Rad;
            var v = new Vector2(-Mathf.Sin(r), Mathf.Cos(r));
            var centro = l.centro;
            for (var i = 0; i < 100 && !JardimCabe(anel, p, centro, v); i++) centro += v * 0.1f;
            p.x = System.Math.Round(centro.x * 100) / 100;
            p.z = System.Math.Round(centro.y * 100) / 100;
        }

        /// <summary>O jardim da frente (a largura da fachada por `Recuo` m, para fora dela) fica dentro do lote?</summary>
        static bool JardimCabe(Vector2[] anel, ProjetoCasa p, Vector2 c, Vector2 v)
        {
            var r = (float)p.rotacao * Mathf.Deg2Rad;
            var u = new Vector2(Mathf.Cos(r), Mathf.Sin(r));
            float w = p.vaosLargura * KitObra.Vao / 2, d = p.vaosProfundidade * KitObra.Vao / 2;
            Vector2 a = c - u * w - v * d, b = c + u * w - v * d, fora = -v * (Recuo + 0.05f);
            var jardim = new[] { a, b, b + fora, a + fora };
            foreach (var q in jardim)
                if (!DentroDoAnel(anel, q)) return false;
            for (var i = 0; i < 4; i++)
                for (var j = 0; j < anel.Length; j++)
                    if (Cruzam(jardim[i], jardim[(i + 1) % 4], anel[j], anel[(j + 1) % anel.Length])) return false;
            return true;
        }

        static bool DentroDoAnel(Vector2[] anel, Vector2 q)
        {
            var dentro = false;
            for (int i = 0, j = anel.Length - 1; i < anel.Length; j = i++)
                if ((anel[i].y > q.y) != (anel[j].y > q.y) && q.x < (anel[j].x - anel[i].x) * (q.y - anel[i].y) / (anel[j].y - anel[i].y) + anel[i].x)
                    dentro = !dentro;
            return dentro;
        }

        static bool Cruzam(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float X(Vector2 o, Vector2 p, Vector2 q) => (p.x - o.x) * (q.y - o.y) - (p.y - o.y) * (q.x - o.x);
            float d1 = X(c, d, a), d2 = X(c, d, b), d3 = X(a, b, c), d4 = X(a, b, d);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        /// <summary>O lote tem um prédio ou uma casa do SCC Builder? (O modo obra não mexe neles.)</summary>
        public bool TemModelo(int lote) => lista.Exists(p => p.lote == lote && (p.tipo == "modelo" || p.tipo == "modular"));

        int escondido = -1;

        /// <summary>Esconde a casa do lote (o modo obra desenha a dele no lugar).</summary>
        public void Esconder(int lote, bool sim)
        {
            escondido = sim ? lote : -1;
            foreach (var f in feitas.Values)
                if (f.imovel.lote == lote)
                {
                    if (f.go) f.go.SetActive(!sim);
                    if (f.caminho) f.caminho.SetActive(!sim);
                }
        }

        /// <summary>Lê o bairro de novo (depois de uma obra).</summary>
        public void Recarregar()
        {
            listaEm = -999;
            proximaChecagem = 0;
        }

        IEnumerator Carregar()
        {
            var caminho = Path.GetFullPath(Path.Combine(Application.dataPath, "..", casaGlb));
            if (!File.Exists(caminho))
            {
                semModelo = true;
                Debug.LogWarning($"[Imóveis] sem a casa em {caminho} (fica em .local/, fora do git): as casas prontas não aparecem.");
                yield break;
            }
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(new System.Uri(caminho));
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result)
            {
                semModelo = true;
                Debug.LogWarning($"[Imóveis] a casa não carregou: {caminho}");
                yield break;
            }
            // O tamanho do modelo (largura em x, fundo em z), medido numa cópia na origem.
            var medida = new GameObject("medida");
            var inst = g.InstantiateMainSceneAsync(medida.transform);
            while (!inst.IsCompleted) yield return null;
            var rs = medida.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, new Vector3(7.72f, 6.76f, 12f));
            foreach (var r in rs) b.Encapsulate(r.bounds);
            tamanhoModelo = b.size;
            Destroy(medida);
            gltf = g;
        }

        /// <summary>
        /// Onde e como a casa fica no lote (o placeOnLot da web): o centro, o rumo (a frente, +z do modelo, virada para a
        /// rua) e a escala para caber (largura em x e fundo em z do modelo). `anel` são os vértices do lote na web.
        /// </summary>
        public static Lugar NoLote(Vector2[] anel, Vector2? rua, float largura, float fundo)
        {
            var c = Centro(anel);
            var h = rua.HasValue ? Mathf.Atan2(rua.Value.x - c.x, rua.Value.y - c.y) : 0;
            Vector2 f = new Vector2(Mathf.Sin(h), Mathf.Cos(h)), lado = new Vector2(Mathf.Cos(h), -Mathf.Sin(h));
            float Min(Vector2 v) { var m = float.MaxValue; foreach (var p in anel) m = Mathf.Min(m, Vector2.Dot(p - c, v)); return m; }
            float Max(Vector2 v) { var m = float.MinValue; foreach (var p in anel) m = Mathf.Max(m, Vector2.Dot(p - c, v)); return m; }
            var escala = Mathf.Min(1, Ocupa * (Max(lado) - Min(lado)) / largura, Ocupa * (Max(f) - Min(f)) / fundo);
            // Na frente do lote: a fachada a `Recuo` m da divisa da frente.
            var meio = fundo / 2 * escala;
            var desloca = Mathf.Max(0, Max(f) - Recuo - meio);
            var centro = c + f * desloca;
            return new Lugar { centro = centro, rumo = h, escala = escala, porta = centro + f * (meio + Porta) };
        }

        /// <summary>
        /// O caminho de entrada: da fachada até a rua mais perto da porta, no alto do meio-fio, com colisor. Para no
        /// meio-fio: a ponta da rua é o primeiro ponto do asfalto (pela calçada da RuaViva) ou, sem ela, 4 m antes do eixo.
        /// </summary>
        GameObject CaminhoDeEntrada(Lugar l, float y)
        {
            var f = new Vector2(Mathf.Sin(l.rumo), Mathf.Cos(l.rumo));
            var a = l.porta - f * Porta;
            var eixo = RuaPerto(l.porta, 60);
            if (!eixo.HasValue) return null;
            var b = Meiofio(a, eixo.Value);
            var comp = (b.Value - a).magnitude;
            if (l.pula > 0) a += (b.Value - a) / comp * Mathf.Min(l.pula + Porta, comp);
            comp = (b.Value - a).magnitude;
            if (comp < 0.5f) return null;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Caminho de entrada";
            go.GetComponent<MeshRenderer>().sharedMaterial = concreto;
            go.transform.SetParent(transform, false);
            var meio = (a + b.Value) / 2;
            var rumo = Mathf.Atan2(b.Value.x - a.x, b.Value.y - a.y);
            go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(meio.x, y - 0.01f, meio.y), Quaternion.Euler(0, -rumo * Mathf.Rad2Deg, 0));
            go.transform.localScale = new Vector3(Caminho, 0.04f, comp);
            return go;
        }

        /// <summary>De a até o eixo da rua: o último ponto antes do asfalto.</summary>
        Vector2? Meiofio(Vector2 a, Vector2 eixo)
        {
            var d = eixo - a;
            var total = d.magnitude;
            if (total < 0.01f) return null;
            var u = d / total;
            var g = rua ? rua.Grade : null;
            if (g != null && g.At(a.x, a.y) >= 0)
                for (var s = 0f; s <= total; s += 0.25f)
                    if (g.At(a.x + u.x * s, a.y + u.y * s) == 1) return a + u * Mathf.Max(0, s - 0.1f);
            return a + u * Mathf.Max(0, total - 4f);
        }

        IEnumerator Visitar(Feita f)
        {
            var s = Sessao.Atual;
            if (s == null || !s.Logado)
            {
                Avisar("Entre no jogo (aba Jogo) para visitar imóveis.");
                yield break;
            }
            perguntando = true;
            Avisar("Batendo na porta…", 10);
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, $"/v1/world/cities/{Api.Cidade}/lots/{f.imovel.lote}/visit", "GET", null, s.Token, x => r = x);
            perguntando = false;
            if (r.Ok)
            {
                var papel = Json.Texto(r.dados, "role", "guest");
                aviso = null;
                // Do lado de fora, na porta, de frente para a rua (a volta da visita).
                var porta = CidadePittsburg.ParaUnity(f.lugar.porta.x, CidadePittsburg.AlturaRuas + Calcada.MeioFio, f.lugar.porta.y);
                var titulo = $"{f.imovel.rotulo} · lote {f.imovel.lote}" + (papel == "guest" ? " · convidado" : papel == "tenant" ? " · morador" : "");
                interior.Entrar(papel, titulo, porta, -f.lugar.rumo * Mathf.Rad2Deg, f.imovel.lote, Json.Em(r.dados, "building"),
                    f.entrada != null && f.go ? f.modular : null, f.entrada);
                yield break;
            }
            Avisar(r.erroCodigo switch
            {
                "not_invited" => f.imovel.predio != null || f.imovel.tipo == "projeto" ? "Este prédio é de outra pessoa: entram o dono, os moradores e os convidados dele." : "Este imóvel é de outra pessoa: só entra quem ela convidou.",
                "nothing_to_visit" => "Não há imóvel pronto neste lote.",
                "under_construction" => "Este imóvel ainda está em obra.",
                "offline" => "O serviço world está fora do ar.",
                _ => r.erro ?? "Não deu para bater na porta.",
            });
        }

        void Avisar(string texto, float segundos = 3.5f)
        {
            aviso = texto;
            avisoAte = Time.time + segundos;
        }

        Vector2[] Anel(int lote)
        {
            var c = cidade.Contorno(lote);
            var a = new Vector2[c.Length];
            for (var i = 0; i < c.Length; i++) a[i] = CidadePittsburg.ParaWeb(c[i]);
            return a;
        }

        Vector2 CentroWeb(int lote) => CidadePittsburg.ParaWeb(cidade.CentroDoLote(lote));

        static Vector2 Centro(Vector2[] anel)
        {
            var c = Vector2.zero;
            foreach (var p in anel) c += p;
            return c / anel.Length;
        }

        Vector2? RuaPerto(Vector2 p, float alcance)
        {
            if (!grafo || !grafo.PontoDaRua(p.x, p.y, out _, out _, out var q)) return null;
            return (q - p).magnitude <= alcance ? q : (Vector2?)null;
        }

        // ------------------------------------------------------------ tela

        GUIStyle sAviso, sTecla;
        float esc;

        void OnDestroy()
        {
            foreach (var f in feitas.Values) f.predio?.Destruir();
        }

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo || Celular.Aberto || InteriorCasa.Dentro || ModoObra.Aberto) return;
            var texto = Aviso ?? (perto != null ? $"Entrar: {perto.imovel.rotulo}" : null);
            if (texto == null) return;
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sAviso == null || !Mathf.Approximately(sAviso.fontSize, Mathf.RoundToInt(14 * esc)))
            {
                sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
                sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
                sAviso.fontSize = Mathf.RoundToInt(14 * esc);
                sAviso.fontStyle = FontStyle.Bold;
                sAviso.alignment = TextAnchor.MiddleCenter;
                sAviso.border = new RectOffset(18, 18, 18, 18);
                sTecla = new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(8, new Color(0.1f, 0.12f, 0.16f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(12 * esc), border = new RectOffset(8, 8, 8, 8) };
            }
            GUI.depth = -5;
            var comTecla = Aviso == null;
            var w = (texto.Length * 8.2f + (comTecla ? 70 : 40)) * esc;
            // Na porta de um prédio, os dois convites ficam lado a lado (acima deles vem o aviso do modo obra).
            var comUnidades = comTecla && perto.imovel.predio != null;
            float w2 = 200 * esc, vao = 10 * esc;
            var r = new Rect(Screen.width / 2f - (comUnidades ? w + vao + w2 : w) / 2, Screen.height - 74 * esc, w, 38 * esc);
            if (GUI.Button(r, (comTecla ? "      " : "") + texto, sAviso) && comTecla && perto != null && !perguntando) StartCoroutine(Visitar(perto));
            if (comTecla) GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
            if (!comUnidades) return;
            var ru = new Rect(r.xMax + vao, r.y, w2, r.height);
            if (GUI.Button(ru, "      Ver o prédio", sAviso)) VerUnidades(perto);
            GUI.Label(new Rect(ru.x + 10 * esc, ru.y + 7 * esc, 24 * esc, 24 * esc), "U", sTecla);
        }
    }
}
