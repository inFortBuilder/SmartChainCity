// As linhas de ônibus do street view: o trajeto pelas faixas do grafo das ruas (Vias.cs), os pontos na calçada
// (PontoOnibus.cs) e os ônibus da frota (Frota.cs, tipo Onibus) que o Transito.cs leva de ponto em ponto.
// - Cada linha é uma volta fechada pelas avenidas: sai do Centro Administrativo, passa por dois bairros e volta. O
//   caminho é o menor pelo grafo pesando as ruas estreitas (as avenidas largas primeiro), sem meia-volta.
// - Os pontos: um a cada ~380 m de trajeto, no meio de uma quadra comprida, na calçada da direita. Duas linhas que
//   passam pela mesma quadra no mesmo sentido usam o mesmo ponto.
// - Os ônibus: alguns por linha, espalhados pela volta; param 8 s em cada ponto com as portas abertas. Não somem longe
//   do avatar (só ficam invisíveis): a linha continua rodando e o próximo ônibus chega no horário.
//
// PREMISSAS: 2 linhas, 4 ônibus por linha, bairros a ~1,4 km do centro; ruas de 7 m ou mais; o ponto fica 1,6 m depois
// da guia; o ônibus anda a 8 a 10 m/s.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class LinhasOnibus : MonoBehaviour
    {
        public GrafoRuas grafo;
        public Transito transito;
        public StreetViewCidade streetView;
        [Tooltip("Os ônibus da frota (MontarFrota.cs). Vazio: um ônibus procedural.")]
        public ModeloVeiculo[] onibus;
        [Tooltip("O abrigo do ponto (MontarOnibus.cs). Vazio: o abrigo procedural.")]
        public GameObject pontoPrefab;
        [Tooltip("Os anúncios dos painéis dos pontos.")]
        public Texture2D[] anuncios;
        public Material baseMat;
        [Tooltip("O centro das linhas (o Centro Administrativo), em coordenadas do Unity.")]
        public Vector3 centro = new Vector3(208, 3, 5378.5f);
        public float raio = 1400, espaco = 380;
        public int porLinha = 4;

        public const float Parada = 8, LargMin = 7, Calcada = 1.6f;

        /// <summary>Um ponto do trajeto de uma linha: a faixa (índice na rota), os metros nela e o ponto de ônibus.</summary>
        public struct ParadaLinha
        {
            public int rota;
            public float s;
            public PontoOnibus ponto;
        }

        public sealed class Linha
        {
            public string codigo, nome;
            public readonly List<Vias.Faixa> rota = new List<Vias.Faixa>();
            public readonly List<ParadaLinha> paradas = new List<ParadaLinha>();
            public float metros;
        }

        /// <summary>Um ônibus rodando numa linha (o Transito.cs move; a viagem do jogador lê e segura).</summary>
        public sealed class Onibus
        {
            public Linha linha;
            public int indice; // a faixa da rota em que está
            public GameObject go;
            public PortasOnibus portas;
            public int parado = -1; // o ponto (índice) em que está parado com as portas abertas; -1 andando
            public int ultimo = -1; // o último ponto em que parou (para não parar duas vezes)
            public float espera;
            public bool segurar; // a viagem do jogador segura o ônibus no ponto (embarcando ou descendo)
            public bool vivo = true;
            public Vector2 pos;
        }

        public readonly List<Linha> Linhas = new List<Linha>();
        public readonly List<PontoOnibus> Pontos = new List<PontoOnibus>();
        public bool Pronto { get; private set; }

        readonly List<Onibus> frota = new List<Onibus>();
        List<ModeloVeiculo> modelos;
        int sorteio;

        public IReadOnlyList<Onibus> Rodando => frota;

        void Awake()
        {
            if (!grafo) grafo = FindAnyObjectByType<GrafoRuas>();
            if (!transito) transito = FindAnyObjectByType<Transito>();
            if (!streetView) streetView = FindAnyObjectByType<StreetViewCidade>();
        }

        void Update()
        {
            if (!Pronto)
            {
                // Depois das rotatórias (as faixas são cortadas no anel): as faixas das linhas são as mesmas do trânsito.
                if (grafo && grafo.Pronto && (Vias.Aneis?.Count ?? 0) > 0) Montar();
                return;
            }
            frota.RemoveAll(o => !o.vivo);
            if (!transito || !streetView || !streetView.Ativo) return;
            foreach (var l in Linhas)
            {
                var n = 0;
                foreach (var o in frota) if (o.linha == l) n++;
                // Os que faltam (no começo e depois de sair do street view), espalhados pela volta.
                for (var k = n; k < porLinha; k++) Lancar(l, k);
            }
        }

        // ------------------------------------------------------------ as linhas

        void Montar()
        {
            Pronto = true;
            var c = CidadePittsburg.ParaWeb(centro);
            var bairros = new[]
            {
                ("1", "Centro · Norte · Leste", new[] { new Vector2(0, raio), new Vector2(raio, 0) }),
                ("2", "Centro · Sul · Oeste", new[] { new Vector2(0, -raio), new Vector2(-raio, 0) }),
            };
            // Os bairros só nos nós que o centro alcança pelas faixas (a cidade tem pedaços separados pelos rios).
            var inicio = Ancora(c, null);
            if (inicio < 0) { Debug.LogWarning("[Ônibus] Sem avenida perto do centro."); return; }
            var alcance = Alcance(inicio);
            foreach (var (codigo, nome, desvios) in bairros)
            {
                var nos = new List<int> { inicio };
                foreach (var d in desvios) nos.Add(Ancora(c + d, alcance));
                if (nos.Contains(-1)) { Debug.LogWarning($"[Ônibus] A linha {codigo} não achou os bairros."); continue; }
                var l = new Linha { codigo = codigo, nome = nome };
                Vias.Faixa antes = null;
                var ok = true;
                for (var i = 0; i < nos.Count && ok; i++)
                {
                    // Sem caminho seguindo em frente (um bolsão sem saída), faz a meia-volta no cruzamento.
                    var trecho = Caminho(nos[i], nos[(i + 1) % nos.Count], antes) ?? Caminho(nos[i], nos[(i + 1) % nos.Count], null);
                    if (trecho == null || trecho.Count == 0)
                    {
                        ok = false;
                        Debug.LogWarning($"[Ônibus] Linha {codigo}: sem caminho do nó {nos[i]} ao {nos[(i + 1) % nos.Count]} (perna {i + 1}).");
                    }
                    else
                    {
                        l.rota.AddRange(trecho);
                        antes = trecho[trecho.Count - 1];
                    }
                }
                if (!ok || l.rota.Count < 4) { Debug.LogWarning($"[Ônibus] A linha {codigo} não fechou a volta pelo grafo."); continue; }
                foreach (var f in l.rota) l.metros += f.comprimento;
                Paradas(l);
                Linhas.Add(l);
                Debug.Log($"[Ônibus] Linha {codigo}: {l.metros / 1000f:0.0} km, {l.rota.Count} faixas, {l.paradas.Count} pontos.");
            }
            foreach (var p in Pontos) p.Placa();
        }

        /// <summary>Os nós que se alcançam pelas faixas a partir de `no` (sem meia-volta).</summary>
        HashSet<int> Alcance(int no)
        {
            var nos = new HashSet<int> { no };
            var vistas = new HashSet<long>();
            var fila = new Queue<Vias.Faixa>(Saidas(no, null));
            while (fila.Count > 0)
            {
                var f = fila.Dequeue();
                if (!vistas.Add(Chave(f))) continue;
                nos.Add(f.para);
                foreach (var n in Saidas(f.para, f)) fila.Enqueue(n);
            }
            return nos;
        }

        /// <summary>O nó de cruzamento de uma avenida (rua larga) mais perto do ponto (web), entre os de `alcance`; ou -1.</summary>
        int Ancora(Vector2 p, HashSet<int> alcance)
        {
            for (var r = 150f; r <= 900; r += 150)
            {
                var melhor = -1;
                var dm = float.MaxValue;
                foreach (var t in grafo.TrechosPerto(p.x, p.y, r))
                {
                    if (grafo.Largura(t) < 10 || Vias.FaixaDe(grafo, t, true) == null) continue;
                    foreach (var n in new[] { grafo.PontaA(t), grafo.PontaB(t) })
                    {
                        if (Saidas(n, null).Count() < 3 || (alcance != null && !alcance.Contains(n))) continue;
                        var d = Vector2.Distance(grafo.No(n), p);
                        if (d < dm) { dm = d; melhor = n; }
                    }
                }
                if (melhor >= 0) return melhor;
            }
            return -1;
        }

        static long Chave(Vias.Faixa f) => ((long)f.trecho << 1) | (f.ida ? 1L : 0L);

        /// <summary>As faixas que saem do nó (sem voltar pela faixa `antes`).</summary>
        IEnumerable<Vias.Faixa> Saidas(int no, Vias.Faixa antes)
        {
            foreach (var t in grafo.TrechosDo(no))
            {
                if (antes != null && t == antes.trecho) continue;
                var f = Vias.FaixaDe(grafo, t, grafo.PontaA(t) == no);
                if (f != null) yield return f;
            }
        }

        float Custo(Vias.Faixa f)
        {
            var w = f.largura;
            var peso = w >= 12 ? 1f : w >= 9 ? 1.4f : w >= LargMin ? 2.2f : 6f;
            return f.comprimento * peso + 12; // + o cruzamento
        }

        /// <summary>O menor caminho (Dijkstra pelas faixas) do nó `de` ao nó `para`, saindo sem meia-volta.</summary>
        List<Vias.Faixa> Caminho(int de, int para, Vias.Faixa antes)
        {
            var dist = new Dictionary<long, float>();
            var pai = new Dictionary<long, Vias.Faixa>();
            var faixa = new Dictionary<long, Vias.Faixa>();
            var fila = new SortedSet<(float, long)>();
            foreach (var f in Saidas(de, antes))
            {
                var k = Chave(f);
                dist[k] = Custo(f);
                faixa[k] = f;
                fila.Add((dist[k], k));
            }
            var expandidos = 0;
            while (fila.Count > 0 && expandidos++ < 200000)
            {
                var (d, k) = fila.Min;
                fila.Remove(fila.Min);
                if (d > dist[k]) continue;
                var f = faixa[k];
                if (f.para == para)
                {
                    var r = new List<Vias.Faixa>();
                    for (var x = f; x != null; x = pai.TryGetValue(Chave(x), out var p) ? p : null) r.Add(x);
                    r.Reverse();
                    return r;
                }
                foreach (var n in Saidas(f.para, f))
                {
                    var kn = Chave(n);
                    var dn = d + Custo(n);
                    if (dist.TryGetValue(kn, out var dv) && dv <= dn) continue;
                    if (dist.ContainsKey(kn)) fila.Remove((dv, kn));
                    dist[kn] = dn;
                    pai[kn] = f;
                    faixa[kn] = n;
                    fila.Add((dn, kn));
                }
            }
            return null;
        }

        // ------------------------------------------------------------ os pontos

        void Paradas(Linha l)
        {
            var andado = espaco; // o primeiro ponto logo na saída do centro
            for (var i = 0; i < l.rota.Count; i++)
            {
                var f = l.rota[i];
                andado += f.comprimento;
                if (andado < espaco || f.comprimento < 45 || f.largura < LargMin) continue;
                // No meio da quadra, a 25 m do fim no mínimo (longe da linha de parada do cruzamento).
                var s = Mathf.Min(f.comprimento * 0.5f, f.comprimento - 25);
                var ponto = PontoDa(f, s) ?? NovoPonto(f, s);
                if (!ponto.linhas.Contains(l.codigo)) ponto.linhas.Add(l.codigo);
                l.paradas.Add(new ParadaLinha { rota = i, s = s, ponto = ponto });
                andado = 0;
            }
        }

        // A faixa de cada ponto, para outra linha que passa pela mesma quadra parar no mesmo ponto.
        readonly Dictionary<PontoOnibus, (long faixa, float s)> ondeFica = new Dictionary<PontoOnibus, (long, float)>();

        PontoOnibus PontoDa(Vias.Faixa f, float s)
        {
            var k = Chave(f);
            foreach (var kv in ondeFica)
                if (kv.Value.faixa == k && Mathf.Abs(kv.Value.s - s) < 40) return kv.Key;
            return null;
        }

        PontoOnibus NovoPonto(Vias.Faixa f, float s)
        {
            var (p, h) = Vias.Along(f.pts, s);
            var direita = new Vector2(-Mathf.Cos(h), Mathf.Sin(h));
            var afastar = f.largura * 0.5f - Mathf.Max(Vias.MinLane, f.largura * Vias.LaneShare) + Calcada;
            var onde = p + direita * afastar;
            var pos = CidadePittsburg.ParaUnity(onde.x, CidadePittsburg.AlturaRuas, onde.y);
            pos.y = Chao(pos);
            var paraRua = CidadePittsburg.ParaUnity(-direita.x, 0, -direita.y);
            var go = pontoPrefab ? Instantiate(pontoPrefab, transform) : PontoOnibus.Procedural(transform, baseMat, anuncios);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(paraRua, Vector3.up));
            var ponto = go.GetComponent<PontoOnibus>() ?? go.AddComponent<PontoOnibus>();
            ponto.indice = Pontos.Count;
            ponto.nome = $"Ponto {Pontos.Count + 1:00}";
            go.name = $"Ponto de ônibus {ponto.indice + 1:00}";
            // Cada painel começa num anúncio diferente.
            foreach (var painel in go.GetComponentsInChildren<PainelPublicidade>())
            {
                if (painel.anuncios == null || painel.anuncios.Length == 0) painel.anuncios = anuncios;
                painel.deslocamento = ponto.indice;
            }
            Pontos.Add(ponto);
            ondeFica[ponto] = (Chave(f), s);
            return ponto;
        }

        /// <summary>A altura da calçada (o chão mais alto até 0,6 m acima das ruas).</summary>
        static float Chao(Vector3 p)
        {
            var y = CidadePittsburg.AlturaRuas;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, y + 0.6f, p.z), Vector3.down, 2f, ~0, QueryTriggerInteraction.Ignore))
                y = Mathf.Max(y, hit.point.y);
            return y;
        }

        /// <summary>O ponto de ônibus a até `raio` m de `p` (Unity), ou null.</summary>
        public PontoOnibus PontoPerto(Vector3 p, float raio)
        {
            PontoOnibus melhor = null;
            var dm = raio;
            foreach (var o in Pontos)
            {
                var d = Vector3.Distance(new Vector3(o.transform.position.x, p.y, o.transform.position.z), p);
                if (d < dm) { dm = d; melhor = o; }
            }
            return melhor;
        }

        /// <summary>A linha pelo código.</summary>
        public Linha DaLinha(string codigo) => Linhas.Find(l => l.codigo == codigo);

        // ------------------------------------------------------------ os ônibus

        void Lancar(Linha l, int k)
        {
            // A volta dividida em `porLinha`: o k-ésimo ônibus começa no k-ésimo pedaço.
            var alvo = l.metros * k / porLinha;
            var i = 0;
            var andado = 0f;
            while (i < l.rota.Count - 1 && andado + l.rota[i].comprimento < alvo) andado += l.rota[i++].comprimento;
            var f = l.rota[i];
            var s = Mathf.Clamp(alvo - andado, 2, Mathf.Max(2, f.comprimento - 20));
            modelos ??= new List<ModeloVeiculo>(System.Array.FindAll(onibus ?? new ModeloVeiculo[0], m => m != null && m.prefab)); // peso 0: fora do sorteio do trânsito
            var o = new Onibus { linha = l, indice = i };
            float comp, v0;
            if (modelos.Count > 0)
            {
                var m = modelos[sorteio++ % modelos.Count];
                o.go = Frota.Criar(m, $"Ônibus {l.codigo}", transito.transform);
                comp = m.comprimento;
                v0 = Random.Range(m.vMin, m.vMax);
            }
            else
            {
                o.go = Procedural($"Ônibus {l.codigo}", transito.transform);
                comp = 12;
                v0 = 9;
            }
            o.portas = o.go.GetComponent<PortasOnibus>();
            Letreiro(o.go, l);
            frota.Add(o);
            transito.AdicionarOnibus(o, comp, v0, s);
        }

        /// <summary>O letreiro da linha em cima do para-brisa.</summary>
        static void Letreiro(GameObject go, Linha l)
        {
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            var t = new GameObject("Letreiro");
            t.transform.SetParent(go.transform, false);
            var local = go.transform.InverseTransformPoint(b.center);
            var tam = go.transform.InverseTransformVector(b.size);
            t.transform.localPosition = new Vector3(0, Mathf.Abs(tam.y) * 0.5f + local.y - 0.75f, local.z + Mathf.Abs(tam.z) * 0.5f + 0.03f);
            t.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var tm = t.AddComponent<TextMesh>();
            var fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = fonte;
            t.GetComponent<MeshRenderer>().sharedMaterial = fonte.material;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.characterSize = 0.03f;
            tm.fontSize = 48;
            tm.color = new Color(1f, 0.7f, 0.1f);
            tm.text = $"{l.codigo}  {l.nome}";
        }

        /// <summary>O ônibus procedural (sem os modelos no projeto): uma caixa de 12 m com faixa de janelas.</summary>
        GameObject Procedural(string nome, Transform pai)
        {
            var raiz = new GameObject(nome);
            raiz.transform.SetParent(pai, false);
            Material Cor(Color c)
            {
                var m = baseMat ? new Material(baseMat) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", c);
                return m;
            }
            void Peca(Vector3 centro, Vector3 tam, Material m)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(raiz.transform, false);
                c.transform.localPosition = centro;
                c.transform.localScale = tam;
                c.GetComponent<Renderer>().sharedMaterial = m;
            }
            Peca(new Vector3(0, 1.75f, 0), new Vector3(2.5f, 2.6f, 12f), Cor(new Color(0.9f, 0.9f, 0.88f)));
            Peca(new Vector3(0, 2.2f, 0.2f), new Vector3(2.52f, 0.9f, 10.8f), Cor(new Color(0.1f, 0.14f, 0.18f)));
            Peca(new Vector3(0, 0.75f, 0), new Vector3(2.52f, 0.25f, 12.02f), Cor(new Color(0.1f, 0.45f, 0.8f)));
            var portas = raiz.AddComponent<PortasOnibus>();
            portas.entradas = new[] { new Vector3(1.9f, 0, 4.6f), new Vector3(1.9f, 0, -1.6f) };
            return raiz;
        }

        // Chamado pelo Transito.cs quando o ônibus sai da cena (saindo do street view).
        internal void Removido(Onibus o) => o.vivo = false;
    }
}
