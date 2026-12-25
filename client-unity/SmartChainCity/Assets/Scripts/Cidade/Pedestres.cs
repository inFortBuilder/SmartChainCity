// Pedestres nas calçadas do street view, como o pedestres.js do mapa web (fase 3 do mundo aberto).
//
// Gente do cliente, não jogadores: cada um sorteia os seus, e eles não vão pelo realtime.
// - Nascem numa célula de calçada da grade da RuaViva (tipo 2), entre 12 m e 35 m do avatar, e somem passando de
//   45 m (ou quando a grade é refeita e ficam fora dela).
// - Andam em linha reta pela calçada. Se o chão 0,9 m à frente não é calçada, ou se há alguém perto (outro pedestre ou
//   o avatar), viram: tentam ±30°, ±60°… até 180°, o menor ângulo que dá. Às vezes param uns segundos, e às
//   vezes conversam ou coçam o braço (GestosMocap.cs) parados.
// - O corpo é o manequim da UAL com a cor da roupa sorteada.
// - A quantidade segue o FPS: abaixo de 45, tira 4 (até 4); acima de 55, põe 2 (até 24).
// - Na ponta de uma faixa de pedestre, metade atravessa: espera no meio-fio até não haver carro andando a menos de 12 m
//   da faixa (desiste depois de 8 s) e cruza em linha reta até a outra calçada. Enquanto atravessa, os carros do
//   Transito param para ele (NaRua).
// - Passando por um ponto de ônibus (LinhasOnibus.cs), 40% vão esperar nele: cada um num lugar da frente do abrigo,
//   de frente para a rua, até 45 s. Quando um ônibus da linha para no ponto com a porta da frente a menos de 10 m,
//   andam até a porta e entram (saem da cena). Quem cansa de esperar volta a andar.
//
// PREMISSAS (as da web): até 24 pedestres, 1,1 a 1,5 m/s, raio de 12 a 35 m, somem a 45 m, FPS alvo de 45 a 55; metade
// atravessa na faixa, rua livre de carros a 12 m, espera de até 8 s; 40% esperam no ponto (alcance de 2,5 m), até 45 s,
// e embarcam com a porta a menos de 10 m. Diferente da web, por ora: na faixa com semáforo o pedestre também só espera
// a rua livre (os carros param no vermelho de qualquer jeito). Só há o manequim masculino nos StreamingAssets.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class Pedestres : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public RuaViva rua;
        public Transito transito;
        public LinhasOnibus linhas;
        public string avatarGlb = "Avatar/avatar-man.glb";

        public const int Max = 24, Min = 4, Inicio = 12;
        public const float Perto = 12f, Nasce = 35f, Some = 45f, Olhar = 0.9f, Espaco = 0.9f;
        public const float FpsBaixo = 45f, FpsAlto = 55f, ChanceParar = 0.04f, ChanceConversa = 0.3f, ChanceCocar = 0.25f;
        public const float ChanceAtravessar = 0.5f, AlcancePonta = 1.2f, CarroPerto = 12f, EsperaMax = 8f;
        public const float ChanceEmbarcar = 0.4f, AlcancePonto = 2.5f, EsperaPonto = 45f, PortaPerto = 10f;
        /// <summary>A frente do abrigo, onde se espera (m do centro do ponto, para a rua), e a largura da fila (m).</summary>
        public const float FrentePonto = 1.0f, FilaPonto = 2.8f;
        static readonly float[] Velocidade = { 1.1f, 1.5f };
        static readonly Color[] Roupas =
        {
            Hex(0x3b5b8c), Hex(0x8c3b3b), Hex(0x3b7a57), Hex(0x6b6b6b), Hex(0xc9a227),
            Hex(0x2f2f3a), Hex(0xb36b2e), Hex(0x7a4e8c), Hex(0xd9d4c7), Hex(0x4d7f9a),
        };

        /// <summary>Quem está atravessando a rua agora, em coordenadas web: os carros do Transito param para eles.</summary>
        public static readonly List<Vector2> NaRua = new List<Vector2>();

        sealed class Travessia
        {
            public string chave;
            public Vector2 centro, destino;
            public bool esperando = true;
            public float esperou;
        }

        sealed class Embarque
        {
            public int ponto;
            public Vector2 lugar, porta;
            public float rumo, esperou;
            public int fase; // 0 indo ao lugar, 1 esperando, 2 indo à porta
        }

        sealed class Pedestre
        {
            public GameObject go;
            public Animation anim;
            public Renderer[] corpos;
            public string clipe;
            public Vector2 pos;
            public float rumo, rumoCorpo, velocidade, espera, y;
            public int lado;
            public bool conversando;
            public Travessia travessia;
            public Embarque embarque;
            public string tentou, ultimaFaixa;
            public int tentouPonto = -1;
        }

        sealed class Ponta
        {
            public string chave;
            public Vector2 centro, a, b, dir;
        }

        readonly List<Pedestre> gente = new List<Pedestre>();
        readonly Stack<Pedestre> sobra = new Stack<Pedestre>();
        readonly List<Ponta> pontas = new List<Ponta>();
        GLTFast.GltfImport gltf;
        bool carregando, criando;
        int alvo = Inicio;
        float fpsTempo, relogio, pontasEm = -10;
        int fpsQuadros;
        Calcada.Grade gradePontas;

        public int Quantos => gente.Count;
        public int Alvo => alvo;
        public int Pontas => pontas.Count;
        public int Atravessando { get { var n = 0; foreach (var p in gente) if (p.travessia != null && !p.travessia.esperando) n++; return n; } }
        public int NoMeioFio { get { var n = 0; foreach (var p in gente) if (p.travessia != null && p.travessia.esperando) n++; return n; } }
        public int Atravessaram { get; private set; }
        public int Desistiram { get; private set; }
        /// <summary>Esperando no ponto de ônibus agora.</summary>
        public int NoPonto { get { var n = 0; foreach (var p in gente) if (p.embarque != null && p.embarque.fase == 1) n++; return n; } }
        public int IndoAoPonto { get { var n = 0; foreach (var p in gente) if (p.embarque != null && p.embarque.fase == 0) n++; return n; } }
        public int Embarcaram { get; private set; }
        public int CansaramDoPonto { get; private set; }

        /// <summary>Para testes: fixa o alvo (o FPS volta a mexer depois de 2 s).</summary>
        public void FixarAlvo(int n) => alvo = Mathf.Clamp(n, 0, Max);

        void Start()
        {
            if (!rua) rua = FindAnyObjectByType<RuaViva>();
            if (!streetView) streetView = FindAnyObjectByType<StreetViewCidade>();
            if (!transito) transito = FindAnyObjectByType<Transito>();
            if (!linhas) linhas = FindAnyObjectByType<LinhasOnibus>();
        }

        void OnDestroy() => NaRua.Clear();

        void Update()
        {
            NaRua.Clear();
            var g = rua ? rua.Grade : null;
            var ligado = streetView && streetView.Ativo && streetView.jogador && g != null;
            if (!ligado)
            {
                for (var i = gente.Count - 1; i >= 0; i--) Guardar(i);
                return;
            }
            if (gltf == null)
            {
                if (!carregando) StartCoroutine(Carregar());
                return;
            }
            var dt = Time.deltaTime;
            if (dt <= 0) return;
            Adaptar(dt);
            var eu = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);

            // Some quem ficou longe ou fora da grade; nasce quem falta (um por quadro, sem engasgo).
            for (var i = gente.Count - 1; i >= 0; i--)
            {
                var p = gente[i];
                var foraDaCalcada = p.travessia == null && p.embarque == null && g.At(p.pos.x, p.pos.y) != 2;
                if ((p.pos - eu).magnitude > Some || foraDaCalcada || gente.Count > alvo || p.embarque?.fase == 3)
                {
                    if (p.embarque?.fase == 3) Embarcaram++;
                    Guardar(i);
                }
            }
            if (gente.Count < alvo && !criando) StartCoroutine(Nascer(g, eu));

            relogio += dt;
            if (relogio - pontasEm > 1 || gradePontas != g)
            {
                pontasEm = relogio;
                gradePontas = g;
                AcharPontas(g);
            }

            foreach (var p in gente)
            {
                Andar(p, g, eu, dt);
                if (p.travessia != null && !p.travessia.esperando) NaRua.Add(p.pos);
                // O corpo gira suave até o rumo; a altura segue o meio-fio.
                p.rumoCorpo = Mathf.LerpAngle(p.rumoCorpo * Mathf.Rad2Deg, p.rumo * Mathf.Rad2Deg, Mathf.Min(1, dt * 8)) * Mathf.Deg2Rad;
                var chao = CidadePittsburg.AlturaRuas + (g.At(p.pos.x, p.pos.y) >= 2 ? Calcada.MeioFio : 0);
                p.y += (chao - p.y) * Mathf.Min(1, dt * 18);
                p.go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(p.pos.x, p.y, p.pos.y), Quaternion.Euler(0, -p.rumoCorpo * Mathf.Rad2Deg, 0));
            }
        }

        void Andar(Pedestre p, Calcada.Grade g, Vector2 eu, float dt)
        {
            if (p.embarque != null)
            {
                Esperar(p, dt);
                return;
            }
            if (p.travessia != null)
            {
                var t = p.travessia;
                if (t.esperando)
                {
                    // No meio-fio: atravessa quando não há carro andando perto da faixa.
                    t.esperou += dt;
                    if (!CarroAndandoPerto(t.centro))
                    {
                        t.esperando = false;
                        Tocar(p, "Walk_Loop");
                    }
                    else if (t.esperou > EsperaMax)
                    {
                        p.travessia = null;
                        p.ultimaFaixa = t.chave;
                        Desistiram++;
                        Tocar(p, "Walk_Loop");
                    }
                    return;
                }
                var falta = t.destino - p.pos;
                var d = falta.magnitude;
                if (d < 0.3f)
                {
                    p.travessia = null;
                    p.ultimaFaixa = t.chave;
                    Atravessaram++;
                    // Na outra calçada: segue para um lado dela.
                    var h = Virar(Livre(g, p, eu), p.pos, p.rumo + p.lado * Mathf.PI / 2, Olhar, p.lado);
                    if (h.HasValue) p.rumo = h.Value;
                    return;
                }
                p.rumo = Mathf.Atan2(falta.x, falta.y);
                p.pos += falta / d * Mathf.Min(d, p.velocidade * dt);
                return;
            }
            if (p.espera > 0)
            {
                p.espera -= dt;
                if (p.espera <= 0)
                {
                    p.conversando = false;
                    Tocar(p, "Walk_Loop");
                }
                return;
            }
            if (Random.value < ChanceParar * dt)
            {
                p.espera = 2 + Random.value * 4;
                p.conversando = Random.value < ChanceConversa;
                var cocar = !p.conversando && p.anim != null && Random.value < ChanceCocar ? p.anim[SmartChainCity.Quarteirao.GestosMocap.Cocar] : null;
                if (cocar != null)
                {
                    // O gesto inteiro, do começo: a parada dura o que ele dura.
                    cocar.time = 0;
                    p.espera = cocar.length;
                }
                Tocar(p, cocar != null ? cocar.name : p.conversando ? "Idle_Talking_Loop" : "Idle_Loop");
                return;
            }
            if (ComecarEmbarque(p))
            {
                Tocar(p, "Walk_Loop");
                return;
            }
            if (ComecarTravessia(p))
            {
                // Na ponta da faixa: para no meio-fio e olha o trânsito.
                Tocar(p, "Idle_Loop");
                return;
            }
            var livre = Livre(g, p, eu);
            bool Frente(float h) => livre(p.pos.x + Mathf.Sin(h) * Olhar, p.pos.y + Mathf.Cos(h) * Olhar);
            if (!Frente(p.rumo))
            {
                var h = Virar(livre, p.pos, p.rumo, Olhar, p.lado);
                if (!h.HasValue)
                {
                    // Cercado (esquina estreita, gente em volta): espera um pouco.
                    p.espera = 0.6f;
                    Tocar(p, "Idle_Loop");
                    return;
                }
                p.rumo = h.Value;
            }
            p.pos += new Vector2(Mathf.Sin(p.rumo), Mathf.Cos(p.rumo)) * p.velocidade * dt;
        }

        /// <summary>
        /// Para onde virar: o rumo (rad) mais perto do atual em que o ponto `olhar` metros à frente é livre, ou null se
        /// nenhum dá. Tenta 0, ±30°, ±60°… e por fim 180°, primeiro para o `lado` de cada um.
        /// </summary>
        public static float? Virar(System.Func<float, float, bool> livre, Vector2 pos, float rumo, float olhar, int lado)
        {
            for (var i = 0; i <= 6; i++)
            {
                var sinais = i == 0 || i == 6 ? new[] { 1 } : new[] { lado, -lado };
                foreach (var s in sinais)
                {
                    var h = rumo + s * i * (Mathf.PI / 6);
                    if (livre(pos.x + Mathf.Sin(h) * olhar, pos.y + Mathf.Cos(h) * olhar)) return h;
                }
            }
            return null;
        }

        /// <summary>Ponto livre: calçada e ninguém a menos de 0,9 m (fora o próprio pedestre); o avatar pede 1,2 m.</summary>
        System.Func<float, float, bool> Livre(Calcada.Grade g, Pedestre eu, Vector2 avatar) => (x, z) =>
        {
            if (g.At(x, z) != 2) return false;
            var q = new Vector2(x, z);
            if ((q - avatar).magnitude < Espaco + 0.3f) return false;
            foreach (var o in gente)
                if (o != eu && (q - o.pos).magnitude < Espaco) return false;
            return true;
        };

        bool CarroAndandoPerto(Vector2 c)
        {
            if (!transito) return false;
            foreach (var v in transito.Movimento())
                if (v.velocidade > 1 && (v.pos - c).magnitude < CarroPerto) return true;
            return false;
        }

        /// <summary>
        /// As pontas das faixas: as duas calçadas de cada lado (meia largura da rua + 0,7 m do centro), só as que caem na
        /// calçada.
        /// </summary>
        // ------------------------------------------------------------ o ponto de ônibus

        /// <summary>Perto de um ponto de ônibus, decide uma vez se vai esperar nele (40%).</summary>
        bool ComecarEmbarque(Pedestre p)
        {
            if (!linhas || !linhas.Pronto) return false;
            PontoOnibus perto = null;
            foreach (var o in linhas.Pontos)
                if ((LugarNoPonto(o) - p.pos).magnitude < AlcancePonto) { perto = o; break; }
            if (perto == null)
            {
                p.tentouPonto = -1;
                return false;
            }
            if (perto.indice == p.tentouPonto) return false;
            p.tentouPonto = perto.indice;
            if (Random.value >= ChanceEmbarcar) return false;
            // Cada um num lugar da frente do abrigo, de frente para a rua: o mais longe de quem já espera ali (8 sorteios).
            var paraRua = CidadePittsburg.ParaWeb(perto.transform.position + perto.transform.forward) - CidadePittsburg.ParaWeb(perto.transform.position);
            var aoLado = new Vector2(-paraRua.y, paraRua.x);
            var centro = LugarNoPonto(perto);
            var lugar = centro;
            var folga = -1f;
            for (var k = 0; k < 8; k++)
            {
                var c = centro + aoLado * ((Random.value - 0.5f) * FilaPonto);
                var d = float.MaxValue;
                foreach (var o in gente)
                    if (o != p && o.embarque != null && o.embarque.ponto == perto.indice) d = Mathf.Min(d, (o.embarque.lugar - c).magnitude);
                if (d > folga) { folga = d; lugar = c; }
            }
            p.embarque = new Embarque { ponto = perto.indice, lugar = lugar, rumo = Mathf.Atan2(paraRua.x, paraRua.y) };
            return true;
        }

        /// <summary>Onde se espera no ponto (web): a frente do abrigo, do lado da rua.</summary>
        public static Vector2 LugarNoPonto(PontoOnibus o) => CidadePittsburg.ParaWeb(o.transform.position + o.transform.forward * FrentePonto);

        void Esperar(Pedestre p, float dt)
        {
            var e = p.embarque;
            if (e.fase == 0)
            {
                if (Ir(p, e.lugar, dt))
                {
                    e.fase = 1;
                    p.rumo = e.rumo;
                    Tocar(p, "Idle_Loop");
                }
                return;
            }
            if (e.fase == 1)
            {
                e.esperou += dt;
                var bus = OnibusNoPonto(e.ponto, p.pos);
                if (bus != null)
                {
                    e.fase = 2;
                    e.porta = CidadePittsburg.ParaWeb(bus.portas.Entrada(0));
                    Tocar(p, "Walk_Loop");
                }
                else if (e.esperou > EsperaPonto)
                {
                    p.embarque = null;
                    CansaramDoPonto++;
                    Tocar(p, "Walk_Loop");
                }
                return;
            }
            if (e.fase == 2 && Ir(p, e.porta, dt)) e.fase = 3; // entrou: sai da cena no Update
        }

        /// <summary>O ônibus parado neste ponto com a porta da frente a menos de 10 m, ou null.</summary>
        LinhasOnibus.Onibus OnibusNoPonto(int ponto, Vector2 pos)
        {
            foreach (var o in linhas.Rodando)
            {
                if (!o.vivo || o.parado != ponto || !o.portas || !o.go || !o.go.activeInHierarchy) continue;
                if ((CidadePittsburg.ParaWeb(o.portas.Entrada(0)) - pos).magnitude < PortaPerto) return o;
            }
            return null;
        }

        /// <summary>Anda reto até `alvo`; true ao chegar.</summary>
        static bool Ir(Pedestre p, Vector2 alvo, float dt)
        {
            var falta = alvo - p.pos;
            var d = falta.magnitude;
            if (d < 0.25f) return true;
            p.rumo = Mathf.Atan2(falta.x, falta.y);
            p.pos += falta / d * Mathf.Min(d, p.velocidade * dt);
            return false;
        }

        void AcharPontas(Calcada.Grade g)
        {
            pontas.Clear();
            foreach (var f in rua.ListaFaixas)
            {
                var meia = f.largura / 2 + 0.7f;
                var dir = new Vector2(f.ux, f.uz);
                var c = new Vector2(f.x, f.z);
                var a = c - dir * meia;
                var b = c + dir * meia;
                if (g.At(a.x, a.y) != 2 || g.At(b.x, b.y) != 2) continue;
                pontas.Add(new Ponta { chave = $"{f.x:0.0},{f.z:0.0}", centro = c, a = a, b = b, dir = dir });
            }
        }

        /// <summary>Na ponta de uma faixa, decide uma vez se atravessa (metade). A faixa de onde acabou de chegar não conta.</summary>
        bool ComecarTravessia(Pedestre p)
        {
            Ponta perto = null;
            Vector2 para = default;
            foreach (var e in pontas)
            {
                if ((e.a - p.pos).magnitude <= AlcancePonta) { perto = e; para = e.b; break; }
                if ((e.b - p.pos).magnitude <= AlcancePonta) { perto = e; para = e.a; break; }
            }
            if (perto == null) p.tentou = null;
            if (p.ultimaFaixa != null && perto?.chave != p.ultimaFaixa) p.ultimaFaixa = null;
            if (perto == null || perto.chave == p.tentou || perto.chave == p.ultimaFaixa) return false;
            p.tentou = perto.chave;
            if (Random.value >= ChanceAtravessar) return false;
            // Um desvio de lado sorteado, dentro dos 3 m de fundo da faixa.
            var lado = (Random.value - 0.5f) * (Calcada.FaixaFundo - 1);
            var desvio = new Vector2(-perto.dir.y, perto.dir.x) * lado;
            p.travessia = new Travessia { chave = perto.chave, centro = perto.centro, destino = para + desvio };
            return true;
        }

        void Adaptar(float dt)
        {
            fpsQuadros++;
            fpsTempo += dt;
            if (fpsTempo < 2) return;
            var fps = fpsQuadros / fpsTempo;
            fpsQuadros = 0;
            fpsTempo = 0;
            if (fps < FpsBaixo) alvo = Mathf.Max(Min, alvo - 4);
            else if (fps > FpsAlto) alvo = Mathf.Min(Max, alvo + 2);
        }

        // ------------------------------------------------------------ corpos

        IEnumerator Carregar()
        {
            carregando = true;
            var url = Path.Combine(Application.streamingAssetsPath, avatarGlb);
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
            while (!tarefa.IsCompleted) yield return null;
            if (tarefa.Result) gltf = g;
            else Debug.LogWarning($"[Pedestres] o manequim não carregou ({url}).");
            // Sem o modelo, não tenta de novo a cada quadro.
            if (gltf == null) enabled = false;
            carregando = false;
        }

        IEnumerator Nascer(Calcada.Grade g, Vector2 eu)
        {
            var ponto = SortearCalcada(g, eu, Perto, Nasce);
            if (!ponto.HasValue) yield break;
            criando = true;
            Pedestre p;
            if (sobra.Count > 0) p = sobra.Pop();
            else
            {
                var go = new GameObject("Pedestre");
                go.transform.SetParent(transform, false);
                go.SetActive(false);
                var inst = gltf.InstantiateMainSceneAsync(go.transform);
                while (!inst.IsCompleted) yield return null;
                p = new Pedestre { go = go, anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(go.GetComponentInChildren<Animation>()), corpos = go.GetComponentsInChildren<Renderer>() };
                if (p.anim != null) foreach (AnimationState s in p.anim) s.wrapMode = WrapMode.Loop;
                // Sombra só do avatar: 24 corpos a mais no mapa de sombra pesam.
                foreach (var r in p.corpos) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            criando = false;
            // A grade pode ter mudado enquanto o corpo era criado: o ponto ainda tem de ser calçada.
            if (!streetView.Ativo || rua.Grade != g || g.At(ponto.Value.x, ponto.Value.y) != 2)
            {
                sobra.Push(p);
                yield break;
            }
            var cor = Roupas[Random.Range(0, Roupas.Length)];
            foreach (var r in p.corpos)
                foreach (var m in r.materials)
                {
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", cor);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", cor);
                }
            p.pos = ponto.Value;
            p.rumo = p.rumoCorpo = Random.value * Mathf.PI * 2;
            p.velocidade = Velocidade[0] + Random.value * (Velocidade[1] - Velocidade[0]);
            p.lado = Random.value < 0.5f ? 1 : -1;
            p.espera = 0;
            p.conversando = false;
            p.travessia = null;
            p.embarque = null;
            p.tentouPonto = -1;
            p.tentou = p.ultimaFaixa = null;
            p.y = CidadePittsburg.AlturaRuas + Calcada.MeioFio;
            p.clipe = null;
            p.go.SetActive(true);
            Tocar(p, "Walk_Loop");
            var andar = p.anim != null ? p.anim["Walk_Loop"] : null;
            if (andar != null)
            {
                andar.speed = p.velocidade / 1.5f;
                andar.normalizedTime = Random.value; // passos fora de compasso
            }
            gente.Add(p);
        }

        /// <summary>Uma célula de calçada sorteada entre `perto` e `longe` metros do ponto, ou null.</summary>
        public static Vector2? SortearCalcada(Calcada.Grade g, Vector2 centro, float perto, float longe, int tentativas = 60)
        {
            for (var t = 0; t < tentativas; t++)
            {
                var a = Random.value * Mathf.PI * 2;
                var d = perto + Random.value * (longe - perto);
                var p = centro + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * d;
                if (g.At(p.x, p.y) == 2) return p;
            }
            return null;
        }

        void Guardar(int i)
        {
            var p = gente[i];
            gente.RemoveAt(i);
            p.go.SetActive(false);
            sobra.Push(p);
        }

        static void Tocar(Pedestre p, string nome)
        {
            if (p.anim == null || p.clipe == nome || p.anim[nome] == null) return;
            p.anim.CrossFade(nome, 0.2f);
            p.clipe = nome;
        }

        static Color Hex(int c) => new Color(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f);
    }
}
