// A sinalização das ruas em volta do avatar no street view, no padrão americano (MUTCD), como na Pittsburg real:
// - Pintura: a linha dupla amarela no meio das ruas de mão dupla, as linhas brancas contínuas das bordas (a 45 cm do
//   meio-fio), as linhas brancas tracejadas entre as faixas das avenidas e a linha de parada antes da faixa de pedestre (só na metade da rua de quem chega).
// - Cruzamento só de ruas comuns: PARE em todas as chegadas (STOP com a plaqueta ALL-WAY, R1-1 e R1-3P).
// - Cruzamento com avenida: semáforo de braço (mast arm) em cada chegada, com um grupo focal sobre a faixa e outro no
//   poste; os dois eixos do cruzamento se alternam em verde, amarelo e vermelho.
// - Ao longo das ruas: a placa de velocidade (SPEED LIMIT, R2-1) logo depois de cada cruzamento.
// Tudo sai do grafo das ruas (GrafoRuas.cs), num raio em volta do avatar, refeito a cada 40 m andados. As placas e os
// semáforos são modelados aqui, nas medidas do MUTCD; o texto das placas é um TextMesh.
//
// PREMISSAS: linhas de 12 cm (a dupla com 10 cm entre elas); tracejado de 3 m a cada 12 m; linha de parada de 45 cm,
// 1,2 m antes da faixa de 3 m; STOP de 75 cm com a base a 2,13 m do chão; SPEED LIMIT de 60 × 75 cm (25 mph nas ruas,
// 35 nas avenidas); avenida = rua de 14 m ou mais; ciclo do semáforo de 60 s (26 s de verde, 4 de amarelo por eixo).
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class Sinalizacao : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public GrafoRuas grafo;
        public CicloDia ciclo;

        [Header("Materiais (criados pelo menu SmartChainCity > Montar cena de Pittsburg)")]
        public Material branco;
        public Material amarelo;
        public Material metal;
        public Material caixa;
        public Material vermelho;
        public Material verso;
        [Tooltip("A lente do semáforo: Lit com emissão (cada grupo ganha uma cópia, acesa ou apagada).")]
        public Material lente;
        public Material texto;

        [Tooltip("Raio em volta do avatar (m).")]
        public float raio = 160f;
        [Tooltip("Refaz a cada tantos metros andados (fora do passo de 30 m da calçada, para não somar no mesmo quadro).")]
        public float refazA = 40f;

        public const float Avenida = 14f, Ciclo = 60f, Verde = 26f, AmareloS = 4f;

        public int Semaforos { get; private set; }
        public int Pares { get; private set; }
        public int Placas { get; private set; }
        public string Resumo { get; private set; } = "";

        GameObject raiz;
        MeshFilter mfBranco, mfAmarelo, mfMetal, mfCaixa, mfVermelho, mfVerso;
        readonly MeshFilter[] mfLentes = new MeshFilter[6];
        readonly Material[] matLentes = new Material[6];
        readonly List<TextMesh> textos = new List<TextMesh>();
        int textosUsados;
        Font fonte;
        Vector2 centro = new Vector2(float.NaN, float.NaN);

        static readonly Color[] CorLente = { new Color(1f, 0.1f, 0.06f), new Color(1f, 0.68f, 0.05f), new Color(0.15f, 1f, 0.5f) };

        void Start()
        {
            raiz = new GameObject("Sinalização em volta do avatar");
            raiz.transform.SetParent(transform, false);
            mfBranco = Parte("Pintura branca", branco, false);
            mfAmarelo = Parte("Pintura amarela", amarelo, false);
            mfMetal = Parte("Postes e braços", metal, true);
            mfCaixa = Parte("Caixas dos semáforos", caixa, true);
            mfVermelho = Parte("Placas vermelhas", vermelho, true);
            mfVerso = Parte("Verso das placas", verso, true);
            for (var i = 0; i < 6; i++)
            {
                matLentes[i] = lente ? new Material(lente) { name = $"Lente {i}" } : null;
                mfLentes[i] = Parte($"Lentes {i}", matLentes[i], false);
            }
            raiz.SetActive(false);
        }

        MeshFilter Parte(string nome, Material m, bool sombra)
        {
            var go = new GameObject(nome);
            go.transform.SetParent(raiz.transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = sombra ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return mf;
        }

        void Update()
        {
            var ativo = streetView && streetView.Ativo && grafo && grafo.Pronto && cidade && cidade.Ruas != null;
            if (raiz.activeSelf != ativo) raiz.SetActive(ativo);
            if (!ativo)
            {
                centro = new Vector2(float.NaN, float.NaN);
                return;
            }
            Semaforo();
            var p = CidadePittsburg.ParaWeb(streetView.jogador.transform.position);
            if (!float.IsNaN(centro.x) && (p - centro).magnitude <= refazA) return;
            centro = p;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Montar(p);
            Resumo = $"{Pares} cruzamentos com PARE · {Semaforos} com semáforo · {Placas} placas · {sw.Elapsed.TotalMilliseconds:0} ms";
            Debug.Log("[Sinalização] " + Resumo);
        }

        /// <summary>Acende as lentes pela fase do ciclo: o eixo 0 abre primeiro, o eixo 1 na outra metade.</summary>
        void Semaforo()
        {
            for (var eixo = 0; eixo < 2; eixo++)
            {
                var acesa = (int)LuzDoEixo(eixo);
                for (var k = 0; k < 3; k++)
                {
                    var m = matLentes[eixo * 3 + k];
                    if (!m) continue;
                    var on = k == acesa;
                    m.SetColor("_BaseColor", on ? CorLente[k] : CorLente[k] * 0.18f);
                    m.SetColor("_EmissionColor", on ? CorLente[k] * 1.3f : Color.black);
                }
            }
        }

        // ------------------------------------------------------------ a regra do cruzamento (para o trânsito)

        public enum Controle { Livre, Pare, Semaforo }
        public enum Luz { Vermelho = 0, Amarelo = 1, Verde = 2 }

        /// <summary>O que vale num cruzamento: PARE ou semáforo, o eixo de cada chegada e a linha de parada.</summary>
        public sealed class Regra
        {
            public Controle tipo;
            /// <summary>Trecho que chega → eixo do semáforo (0 ou 1).</summary>
            public readonly Dictionary<int, int> eixo = new Dictionary<int, int>();
            /// <summary>Trecho que chega → distância (m) do nó até a linha de parada.</summary>
            public readonly Dictionary<int, float> linha = new Dictionary<int, float>();
        }

        static readonly Regra Nenhuma = new Regra { tipo = Controle.Livre };
        readonly Dictionary<int, Regra> regras = new Dictionary<int, Regra>();

        /// <summary>A luz do eixo agora: o eixo 0 abre primeiro, o eixo 1 na outra metade do ciclo.</summary>
        public static Luz LuzDoEixo(int eixo)
        {
            var te = (Time.time % Ciclo + eixo * Ciclo / 2) % Ciclo;
            return te < Verde ? Luz.Verde : te < Verde + AmareloS ? Luz.Amarelo : Luz.Vermelho;
        }

        /// <summary>
        /// A regra do cruzamento no nó, a mesma que a montagem desenha (vale para o grafo todo, montado ou não): os
        /// trechos de 12 m ou mais que chegam, com 3 ou mais chegadas; semáforo se uma delas for avenida, PARE se não.
        /// </summary>
        public Regra RegraDo(int no)
        {
            if (!grafo || !grafo.Pronto) return Nenhuma;
            if (regras.TryGetValue(no, out var r)) return r;
            var chegadas = Chegadas(no, out var maior);
            r = Nenhuma;
            if (chegadas.Count >= 3)
            {
                r = new Regra { tipo = maior >= Avenida ? Controle.Semaforo : Controle.Pare };
                // O eixo 0 é o da chegada mais norte-sul. Pela direção (não pela ordem dos trechos), as duas metades
                // de um cruzamento com avenida de pista dupla (dois nós colados) ficam na mesma fase.
                var d0 = chegadas[0].d;
                foreach (var ch in chegadas) if (Mathf.Abs(ch.d.y) > Mathf.Abs(d0.y)) d0 = ch.d;
                foreach (var (t, d, _) in chegadas)
                {
                    r.eixo[t] = Mathf.Abs(Vector2.Dot(d, d0)) > 0.7f ? 0 : 1;
                    r.linha[t] = LinhaDeParada(Outra(no, t));
                }
            }
            regras[no] = r;
            return r;
        }

        /// <summary>Do nó até a linha de parada: metade da rua cruzada, a faixa de pedestre e 1,2 m.</summary>
        static float LinhaDeParada(float outra) => outra / 2 + Calcada.FaixaFundo + 1.2f;

        /// <summary>As chegadas do cruzamento: trecho, direção (do nó para fora) e largura.</summary>
        List<(int t, Vector2 d, float w)> Chegadas(int no, out float maior)
        {
            maior = 0f;
            var chegadas = new List<(int t, Vector2 d, float w)>();
            if (grafo.GrauDo(no) < 3) return chegadas;
            var c = grafo.No(no);
            foreach (var t in grafo.TrechosDo(no))
            {
                if (grafo.Comprimento(t) < 12f) continue;
                var pts = grafo.Pontos(t);
                if (grafo.PontaA(t) != no) pts.Reverse();
                var d = Vector2.zero;
                foreach (var q in pts)
                    if ((q - c).magnitude >= 4f) { d = (q - c).normalized; break; }
                if (d == Vector2.zero) continue;
                var w = (float)grafo.Largura(t);
                chegadas.Add((t, d, w));
                maior = Mathf.Max(maior, w);
            }
            return chegadas;
        }

        // ------------------------------------------------------------ montagem

        static Vector3 U(Vector2 p, float y) => new Vector3(-p.x, y, p.y);
        static Vector3 Ud(Vector2 d) => new Vector3(-d.x, 0, d.y);

        void Montar(Vector2 p)
        {
            var y = CidadePittsburg.AlturaRuas;
            var topo = y + Calcada.MeioFio;
            var pintaB = new Construtor();
            var pintaA = new Construtor();
            var met = new Construtor();
            var cx = new Construtor();
            var verm = new Construtor();
            var vs = new Construtor();
            var lentes = new Construtor[6];
            for (var i = 0; i < 6; i++) lentes[i] = new Construtor();
            mfCaixaBorda = cx;
            textosUsados = 0;
            Semaforos = Pares = Placas = 0;

            var trechos = grafo.TrechosPerto(p.x, p.y, raio);
            var nos = new HashSet<int>();
            var r2 = raio * raio;
            foreach (var t in trechos)
            {
                foreach (var no in new[] { grafo.PontaA(t), grafo.PontaB(t) })
                    if ((grafo.No(no) - p).sqrMagnitude <= r2) nos.Add(no);
                Pintura(t, p, y, pintaB, pintaA, met, vs, topo);
            }
            foreach (var no in nos) Cruzamento(no, y, topo, pintaB, met, cx, verm, vs, lentes);

            Trocar(mfBranco, pintaB.Malha("Pintura branca"));
            Trocar(mfAmarelo, pintaA.Malha("Pintura amarela"));
            Trocar(mfMetal, met.Malha("Postes"));
            Trocar(mfCaixa, cx.Malha("Caixas"));
            Trocar(mfVermelho, verm.Malha("Placas vermelhas"));
            Trocar(mfVerso, vs.Malha("Verso"));
            for (var i = 0; i < 6; i++) Trocar(mfLentes[i], lentes[i].Malha($"Lentes {i}"));
            for (var i = textosUsados; i < textos.Count; i++) textos[i].gameObject.SetActive(false);
        }

        /// <summary>O recuo da pintura numa ponta do trecho: até a linha de parada no cruzamento, a rotatória no fim de rua.</summary>
        float Recuo(int no, int trecho)
        {
            var g = grafo.GrauDo(no);
            if (g >= 3) return Outra(no, trecho) / 2 + Calcada.FaixaFundo + 1.2f + 0.5f;
            return g <= 1 ? 16f : 0f;
        }

        /// <summary>A rua mais larga do cruzamento, fora a de quem chega.</summary>
        float Outra(int no, int trecho)
        {
            var w = 0f;
            foreach (var t in grafo.TrechosDo(no))
                if (t != trecho) w = Mathf.Max(w, grafo.Largura(t));
            return w > 0 ? w : 10f;
        }

        void Pintura(int t, Vector2 p, float y, Construtor b, Construtor a, Construtor met, Construtor vs, float topo)
        {
            var w = (float)grafo.Largura(t);
            if (w < 8f) return; // rua estreita: sem pintura
            var pts = grafo.Pontos(t);
            var acum = Acumulado(pts);
            var len = acum[acum.Count - 1];
            float s0 = Recuo(grafo.PontaA(t), t), s1 = len - Recuo(grafo.PontaB(t), t);
            if (s1 - s0 < 2f) return;
            var yp = y + 0.03f;
            var r2 = raio * raio;
            const float passo = 2f;
            for (var s = s0; s < s1; s += passo)
            {
                var e = Mathf.Min(s + passo, s1);
                var (pa, _) = Ponto(pts, acum, s);
                var (pb, _) = Ponto(pts, acum, e);
                if (((pa + pb) / 2 - p).sqrMagnitude > r2) continue;
                var d = (pb - pa).normalized;
                var n = new Vector2(-d.y, d.x);
                // A dupla amarela do meio (12 cm cada, 10 cm entre elas).
                foreach (var off in new[] { -0.11f, 0.11f }) Faixa(a, pa + n * off, pb + n * off, 0.06f, yp);
                // As linhas brancas contínuas da borda, a 45 cm do meio-fio (como na pista de acesso do Centro de Convenções).
                foreach (var off in new[] { -(w / 2 - 0.45f), w / 2 - 0.45f }) Faixa(b, pa + n * off, pb + n * off, 0.06f, yp);
                if (w < Avenida) continue;
                // Avenida: o tracejado branco entre as duas faixas de cada lado (3 m a cada 12 m).
                for (var q = Mathf.Ceil(s / 12f) * 12f; q < e; q += 12f)
                {
                    var (qa, _) = Ponto(pts, acum, q);
                    var (qb, _) = Ponto(pts, acum, Mathf.Min(q + 3f, s1));
                    foreach (var off in new[] { -w / 4, w / 4 }) Faixa(b, qa + n * off, qb + n * off, 0.06f, yp);
                }
            }
            // A placa de velocidade, 25 m depois de cada ponta, do lado direito de quem sai do cruzamento.
            var mph = w >= Avenida ? 35 : 25;
            if (len < 120f) return;
            foreach (var deA in new[] { true, false })
            {
                var s = deA ? s0 + 25f : s1 - 25f;
                var (pp, tan) = Ponto(pts, acum, s);
                if ((pp - p).sqrMagnitude > r2) continue;
                var v = deA ? tan : -tan; // o sentido de quem anda
                var dir = new Vector2(-v.y, v.x);
                var calc = NaCalcada(pp, dir, w);
                if (calc == null) continue;
                var pe = U(calc.Value, topo);
                PlacaVelocidade(pe, Ud(-v), mph, met, vs, b);
            }
        }

        void Cruzamento(int no, float y, float topo, Construtor b, Construtor met, Construtor cx, Construtor verm, Construtor vs, Construtor[] lentes)
        {
            var regra = RegraDo(no);
            if (regra.tipo == Controle.Livre) return;
            var c = grafo.No(no);
            var chegadas = Chegadas(no, out _);
            var semaforo = regra.tipo == Controle.Semaforo;
            if (semaforo) Semaforos++;
            else Pares++;
            foreach (var (t, d, w) in chegadas)
            {
                var sLinha = regra.linha[t];
                var dir = new Vector2(d.y, -d.x); // a direita de quem chega (andando em -d)
                // A linha de parada, do meio até a guia do lado de quem chega.
                var meio = c + d * (sLinha + 0.22f);
                Faixa(b, meio + dir * 0.25f, meio + dir * (w / 2 - 0.35f), 0.22f, y + 0.03f);
                var calc = NaCalcada(c + d * (sLinha + 0.8f), dir, w);
                if (calc == null) continue;
                var pe = U(calc.Value, topo);
                var face = Ud(d); // a face olha para quem chega
                if (!semaforo)
                {
                    PlacaPare(pe, face, met, verm, vs, b);
                    continue;
                }
                var eixo = regra.eixo[t];
                var sobre = Ud(-dir); // do poste para cima da rua
                // Do poste até o meio da metade de quem chega (w / 4 do meio da rua).
                var braco = Vector2.Dot(calc.Value - (c + d * (sLinha + 0.8f)), dir) - w / 4;
                SemaforoDeBraco(pe, face, sobre, braco, eixo, met, cx, lentes);
            }
        }

        /// <summary>
        /// O pé do poste: 60 cm depois da guia, andando de `meio` (no meio da rua) para `dir`. A guia é onde o asfalto
        /// acaba de verdade (o índice das ruas), não a largura do grafo: nos cruzamentos colados a rua é mais larga.
        /// Sem calçada até 8 m além da largura do grafo, não tem poste.
        /// </summary>
        Vector2? NaCalcada(Vector2 meio, Vector2 dir, float w)
        {
            var ruas = cidade.Ruas;
            for (var s = 1f; s <= w / 2 + 8f; s += 0.25f)
            {
                var q = meio + dir * s;
                if (ruas.EhRua(q.x, q.y)) continue;
                var pe = q + dir * 0.6f;
                return ruas.EhRua(pe.x, pe.y) ? (Vector2?)null : pe;
            }
            return null;
        }

        // ------------------------------------------------------------ peças

        void PlacaPare(Vector3 pe, Vector3 face, Construtor met, Construtor verm, Construtor vs, Construtor b)
        {
            const float alto = 2.13f, rOct = 0.406f; // 75 cm entre os lados retos
            met.Cilindro(pe, 0.032f, 0.032f, alto + 0.8f, 8);
            var c = pe + Vector3.up * (alto + rOct) + face * 0.05f;
            vs.Poligono(c, -face, rOct, 8, 22.5f);
            b.Poligono(c + face * 0.004f, face, rOct, 8, 22.5f);
            verm.Poligono(c + face * 0.008f, face, rOct * 0.92f, 8, 22.5f);
            Texto("STOP", c + face * 0.012f, face, 0.033f, Color.white, true);
            // A plaqueta ALL-WAY embaixo (45 × 15 cm, vermelha com borda branca).
            var c2 = c - Vector3.up * (rOct + 0.13f);
            vs.Retangulo(c2, -face, 0.46f, 0.16f);
            b.Retangulo(c2 + face * 0.004f, face, 0.46f, 0.16f);
            verm.Retangulo(c2 + face * 0.008f, face, 0.43f, 0.13f);
            Texto("ALL-WAY", c2 + face * 0.012f, face, 0.016f, Color.white, true);
            Placas++;
        }

        void PlacaVelocidade(Vector3 pe, Vector3 face, int mph, Construtor met, Construtor vs, Construtor b)
        {
            const float alto = 2.13f, larg = 0.6f, alt = 0.75f;
            met.Cilindro(pe, 0.032f, 0.032f, alto + alt + 0.05f, 8);
            var c = pe + Vector3.up * (alto + alt / 2) + face * 0.05f;
            vs.Retangulo(c, -face, larg, alt);
            // Borda preta fina (é a caixa, quase preta) e o fundo branco.
            mfCaixaBorda.Retangulo(c + face * 0.004f, face, larg, alt);
            b.Retangulo(c + face * 0.008f, face, larg - 0.03f, alt - 0.03f);
            var preto = new Color(0.06f, 0.06f, 0.06f);
            Texto("SPEED\nLIMIT", c + face * 0.012f + Vector3.up * 0.17f, face, 0.019f, preto, true);
            Texto(mph.ToString(), c + face * 0.012f - Vector3.up * 0.1f, face, 0.055f, preto, true);
            Placas++;
        }

        // A borda das placas usa a caixa (quase preta): o construtor é o mesmo da caixa do semáforo na montagem.
        Construtor mfCaixaBorda;

        void SemaforoDeBraco(Vector3 pe, Vector3 face, Vector3 sobre, float alcance, int eixo, Construtor met, Construtor cx, Construtor[] lentes)
        {
            const float altura = 6.2f, braco = 5.9f;
            met.Cilindro(pe, 0.13f, 0.09f, altura, 10);
            // O braço sai do poste para cima da metade da rua de quem chega, até o meio das faixas dela.
            var L = Mathf.Clamp(alcance, 2.5f, 9f);
            met.Caixa(pe + Vector3.up * braco + sobre * (L / 2), sobre, new Vector3(0.12f, 0.12f, L));
            Grupo(pe + Vector3.up * (braco - 0.75f) + sobre * L, face, eixo, cx, lentes);
            // O grupo do poste, mais baixo, para quem para perto.
            Grupo(pe + Vector3.up * 3.2f + sobre * 0.35f, face, eixo, cx, lentes);
            // O suporte do grupo do braço.
            met.Caixa(pe + Vector3.up * (braco - 0.12f) + sobre * L, face, new Vector3(0.05f, 0.24f, 0.05f));
        }

        void Grupo(Vector3 c, Vector3 face, int eixo, Construtor cx, Construtor[] lentes)
        {
            cx.Caixa(c, face, new Vector3(0.36f, 1.05f, 0.26f));
            // A placa de fundo (backplate) que dá contraste.
            cx.Retangulo(c - face * 0.13f, face, 0.56f, 1.25f);
            cx.Retangulo(c - face * 0.131f, -face, 0.56f, 1.25f);
            for (var k = 0; k < 3; k++)
            {
                var lc = c + Vector3.up * (0.33f - k * 0.33f) + face * 0.135f;
                lentes[eixo * 3 + k].Poligono(lc, face, 0.13f, 16, 0f);
                // A pala em cima da lente.
                cx.Caixa(lc + Vector3.up * 0.15f + face * 0.08f, face, new Vector3(0.3f, 0.02f, 0.16f));
            }
        }

        void Texto(string s, Vector3 pos, Vector3 face, float tamanho, Color cor, bool negrito)
        {
            if (!texto) return;
            if (!fonte) fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            TextMesh t;
            if (textosUsados < textos.Count) t = textos[textosUsados];
            else
            {
                var go = new GameObject("Texto da placa");
                go.transform.SetParent(raiz.transform, false);
                t = go.AddComponent<TextMesh>();
                t.font = fonte;
                t.fontSize = 64;
                t.anchor = TextAnchor.MiddleCenter;
                t.alignment = TextAlignment.Center;
                t.lineSpacing = 0.9f;
                go.GetComponent<MeshRenderer>().sharedMaterial = new Material(texto) { mainTexture = fonte.material.mainTexture };
                textos.Add(t);
            }
            textosUsados++;
            t.gameObject.SetActive(true);
            t.text = s;
            t.characterSize = tamanho;
            t.color = cor;
            t.fontStyle = negrito ? FontStyle.Bold : FontStyle.Normal;
            // O TextMesh se lê olhando para o +z dele: o +z aponta para dentro da placa.
            t.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-face, Vector3.up));
        }

        // ------------------------------------------------------------ linhas

        static List<float> Acumulado(List<Vector2> pts)
        {
            var a = new List<float>(pts.Count) { 0 };
            for (var i = 1; i < pts.Count; i++) a.Add(a[i - 1] + Vector2.Distance(pts[i - 1], pts[i]));
            return a;
        }

        static (Vector2 p, Vector2 tan) Ponto(List<Vector2> pts, List<float> acum, float s)
        {
            s = Mathf.Clamp(s, 0, acum[acum.Count - 1]);
            var i = 1;
            while (i < pts.Count - 1 && acum[i] < s) i++;
            var seg = acum[i] - acum[i - 1];
            var k = seg > 1e-4f ? (s - acum[i - 1]) / seg : 0;
            var tan = (pts[i] - pts[i - 1]).normalized;
            return (Vector2.Lerp(pts[i - 1], pts[i], k), tan);
        }

        /// <summary>Uma faixa de tinta no chão de a até b (Three.js), com meia largura `meia`.</summary>
        static void Faixa(Construtor c, Vector2 a, Vector2 b, float meia, float y)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized * meia;
            c.Quad(U((a + b) / 2, y), Ud(d / 2), Ud(n), Vector3.up);
        }

        static void Trocar(MeshFilter mf, Mesh nova)
        {
            var velha = mf.sharedMesh;
            mf.sharedMesh = nova;
            if (velha) Destroy(velha);
        }

        // ------------------------------------------------------------ construtor de malhas

        /// <summary>Malha com faces para fora (a normal Cross(b - a, c - a) aponta para fora, a face da frente no Unity).</summary>
        public sealed class Construtor
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<int> t = new List<int>();

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 fora)
            {
                var k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), fora) >= 0) t.AddRange(new[] { k, k + 1, k + 2 });
                else t.AddRange(new[] { k, k + 2, k + 1 });
            }

            public void Quad(Vector3 c, Vector3 eu, Vector3 ev, Vector3 fora)
            {
                Tri(c - eu - ev, c + eu - ev, c + eu + ev, fora);
                Tri(c - eu - ev, c + eu + ev, c - eu + ev, fora);
            }

            /// <summary>Polígono regular de pé, virado para `face` (giro em graus a partir do topo).</summary>
            public void Poligono(Vector3 c, Vector3 face, float r, int lados, float giro)
            {
                var lado = Vector3.Cross(Vector3.up, face).normalized;
                for (var i = 0; i < lados; i++)
                {
                    float a0 = (giro + i * 360f / lados) * Mathf.Deg2Rad, a1 = (giro + (i + 1) * 360f / lados) * Mathf.Deg2Rad;
                    var p0 = c + (lado * Mathf.Sin(a0) + Vector3.up * Mathf.Cos(a0)) * r;
                    var p1 = c + (lado * Mathf.Sin(a1) + Vector3.up * Mathf.Cos(a1)) * r;
                    Tri(c, p0, p1, face);
                }
            }

            public void Retangulo(Vector3 c, Vector3 face, float largura, float altura)
            {
                var lado = Vector3.Cross(Vector3.up, face).normalized * largura / 2;
                Quad(c, lado, Vector3.up * altura / 2, face);
            }

            public void Cilindro(Vector3 pe, float rBase, float rTopo, float h, int lados)
            {
                var topo = pe + Vector3.up * h;
                for (var i = 0; i < lados; i++)
                {
                    float a0 = i * Mathf.PI * 2 / lados, a1 = (i + 1) * Mathf.PI * 2 / lados;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    var fora = (d0 + d1).normalized;
                    Tri(pe + d0 * rBase, pe + d1 * rBase, topo + d1 * rTopo, fora);
                    Tri(pe + d0 * rBase, topo + d1 * rTopo, topo + d0 * rTopo, fora);
                    Tri(topo, topo + d0 * rTopo, topo + d1 * rTopo, Vector3.up);
                }
            }

            public void Caixa(Vector3 centro, Vector3 frente, Vector3 tamanho)
            {
                var f = frente.normalized * tamanho.z / 2;
                var l = Vector3.Cross(Vector3.up, frente.normalized).normalized * tamanho.x / 2;
                if (l.sqrMagnitude < 1e-8f) l = Vector3.right * tamanho.x / 2;
                var u = Vector3.Cross(f.normalized, l.normalized).normalized * tamanho.y / 2;
                if (Vector3.Dot(u, Vector3.up) < 0) u = -u;
                Vector3[] eixos = { f, l, u };
                Vector3[][] outros = { new[] { l, u }, new[] { f, u }, new[] { f, l } };
                for (var e = 0; e < 3; e++)
                foreach (var s in new[] { 1f, -1f })
                {
                    var c = centro + eixos[e] * s;
                    Vector3 a = outros[e][0], b = outros[e][1];
                    Tri(c - a - b, c + a - b, c + a + b, eixos[e] * s);
                    Tri(c - a - b, c + a + b, c - a + b, eixos[e] * s);
                }
            }

            public Mesh Malha(string nome)
            {
                var m = new Mesh { name = nome, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
