// O trânsito do street view, como o carros.js do mapa web: carros do cliente (não jogadores), sorteados em volta do
// avatar, andando pelas faixas do grafo das ruas (Vias.cs).
// - Mão direita: cada carro segue a geometria da faixa do seu sentido (não há contramão nem saída da faixa).
// - No fim da faixa, escolhe a saída (reto é o mais provável) e passa pelo cruzamento numa curva até a faixa nova;
//   volta pelo mesmo trecho só no fim de rua (dando a volta na ilha, quando o fim de rua tem rotatória).
// - Um carro por vez no cruzamento: quem chega primeiro entra; os outros esperam 1 m antes do fim da faixa.
// - Distância pelo IDM: o carro da frente na mesma faixa (ou na curva para ela), o avatar na faixa e o carro do jogador
//   (estacionado ou dirigindo) entram como obstáculos, e também o pedestre que atravessa na faixa (Pedestres.NaRua).
// - Obedecem a sinalização (Sinalizacao.cs): param na linha de parada no vermelho; no amarelo, param se ainda dá
//   para frear (a 3 m/s²), senão passam; no PARE, param de vez na linha, esperam 1 s e só então entram (o cruzamento
//   continua com um carro por vez, na ordem de chegada).
// - Nascem numa faixa de rua de 5 m ou mais, entre 30 e 85 m do avatar e a 15 m dos outros, e somem a 110 m.
//
// - A frota de verdade (Frota.cs): carros, picapes, caminhões e motos da Asset Store (os tratores só nos sítios), pelo peso,
//   cada um com o seu comprimento e a sua velocidade. Sem os modelos no projeto, os carros procedurais (CarroMalha).
// - Os ônibus das linhas (LinhasOnibus.cs) andam aqui também, mas pela rota da linha (e não pelo sorteio no cruzamento),
//   param 8 s em cada ponto com as portas abertas e não somem longe do avatar: só ficam invisíveis a mais de 300 m.
//
// PREMISSAS (as do carros.js): até 10 veículos, 7 a 10 m/s (o carro procedural); o carro procedural tem 4,4 m;
// obstáculo a até 1,6 m do eixo da faixa.
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class Transito : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public GrafoRuas grafo;
        public CarroJogador carroJogador;
        [Tooltip("A sinalização (semáforos e PARE) que os carros obedecem.")]
        public Sinalizacao sinalizacao;
        [Tooltip("Material de base dos carros (URP/Lit, um asset: vai no build).")]
        public Material baseCarro;
        [Tooltip("Os veículos de verdade (MontarFrota.cs). Vazio: os carros procedurais.")]
        public ModeloVeiculo[] frota;

        public int maximo = 10;
        const float Perto = 30, Nasce = 85, Some = 110, Comprimento = 4.4f, Lateral = 1.6f, MinLargura = 5, VerOnibus = 300;

        sealed class Carro
        {
            public GameObject go;
            public float comp = Comprimento; // comprimento do veículo (m)
            public Vias.Faixa faixa;
            public List<Vector2> curva; // no cruzamento: a curva até `proxima`
            public float curvaComp;
            public Vias.Faixa proxima;
            public float s, v, v0;
            public int noReservado = -1;
            public Vector2 pos;
            public float rumo;
            public int pareCumprido = -1; // nó do PARE em que já parou
            public float parado;
            public bool esperando; // parado no vermelho ou no PARE (para os testes)
            public bool motorista; // já tem (ou não terá) o motorista sentado
            public Luzes luzes;
            public float vAntes;
            public LinhasOnibus.Onibus bus; // um ônibus de linha
        }

        readonly List<Carro> carros = new List<Carro>();
        readonly Dictionary<int, Carro> cruzamentos = new Dictionary<int, Carro>(); // nó → carro que está passando
        readonly System.Random rand = new System.Random();
        float proximoNascer;
        List<ModeloVeiculo> modelos;

        /// <summary>Quantos carros estão na cena (para os testes e o HUD).</summary>
        public int Quantos => carros.Count;

        /// <summary>Quantos carros estão parados agora por um semáforo ou um PARE.</summary>
        public int Esperando
        {
            get
            {
                var n = 0;
                foreach (var c in carros) if (c.esperando) n++;
                return n;
            }
        }

        /// <summary>Os carros do trânsito (posição na web e rumo), para o carro do jogador frear atrás deles.</summary>
        public IEnumerable<(Vector2 pos, float rumo)> Posicoes()
        {
            foreach (var c in carros) yield return (c.pos, c.rumo);
        }

        /// <summary>Os carros do trânsito (posição na web e velocidade em m/s), para os pedestres esperarem a rua livre.</summary>
        public IEnumerable<(Vector2 pos, float velocidade)> Movimento()
        {
            foreach (var c in carros) yield return (c.pos, c.v);
        }

        /// <summary>Os veículos do trânsito com o comprimento (para os testes).</summary>
        public IEnumerable<(Vector2 pos, float rumo, float comp, string nome)> Veiculos()
        {
            foreach (var c in carros) yield return (c.pos, c.rumo, c.comp, c.go ? c.go.name : "");
        }

        void Awake()
        {
            if (baseCarro) CarroMalha.Base = baseCarro;
            if (!sinalizacao) sinalizacao = FindAnyObjectByType<Sinalizacao>();
            // As rotatórias dos finais de rua: a volta é pelo anel (a lista se enche quando a cidade termina de carregar).
            var cidade = FindAnyObjectByType<CidadePittsburg>();
            if (cidade) Vias.Aneis = cidade.RotatoriasWeb;
        }

        void Update()
        {
            var ativo = streetView && streetView.Ativo && grafo && grafo.Pronto;
            if (!ativo)
            {
                if (carros.Count > 0) Limpar();
                return;
            }
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            var avatar = CidadePittsburg.ParaWeb(Centro());
            // Some quem ficou longe; nasce quem falta (um a cada 0,4 s).
            var soltos = 0;
            for (var i = carros.Count - 1; i >= 0; i--)
            {
                var c = carros[i];
                if (c.bus != null)
                {
                    // O ônibus de linha continua rodando; longe, só não aparece.
                    var ver = Vector2.Distance(c.pos, avatar) < VerOnibus;
                    if (c.go.activeSelf != ver) c.go.SetActive(ver);
                    continue;
                }
                if (Vector2.Distance(c.pos, avatar) > Some) Remover(i);
                else soltos++;
            }
            if (soltos < maximo && Time.time >= proximoNascer)
            {
                proximoNascer = Time.time + 0.4f;
                Nascer(avatar);
            }
            // Os motoristas (o avatar CC0 sentado no posto do veículo), assim que o boneco carrega.
            Bonecos.Carregar(this);
            if (Bonecos.Pronto)
                foreach (var c in carros)
                    if (!c.motorista && c.go && c.go.activeInHierarchy)
                    {
                        c.motorista = true;
                        var cab = c.go.GetComponent<Cabine>();
                        if (cab) Bonecos.Sentar(cab, rand.Next());
                    }
            foreach (var c in carros) Passo(c, dt, avatar);
            // As luzes: o farol à noite e na chuva; as lanternas fortes freando (mais de 1 m/s²) ou parado.
            var farol = Luzes.HoraDoFarol();
            foreach (var c in carros)
            {
                if (!c.luzes) continue;
                c.luzes.farol = farol;
                c.luzes.freio = c.v < 0.3f || (c.vAntes - c.v) > 1f * dt;
                c.vAntes = c.v;
            }
        }

        // Dirigindo, o avatar vai sentado no carro: o centro é sempre ele.
        Vector3 Centro() => streetView.jogador.transform.position;

        void Limpar()
        {
            for (var i = carros.Count - 1; i >= 0; i--) Remover(i);
            cruzamentos.Clear();
        }

        void Remover(int i)
        {
            var c = carros[i];
            if (c.noReservado >= 0 && cruzamentos.TryGetValue(c.noReservado, out var r) && r == c) cruzamentos.Remove(c.noReservado);
            if (c.bus != null) c.bus.vivo = false;
            Destroy(c.go);
            carros.RemoveAt(i);
        }

        /// <summary>Põe um ônibus de linha (LinhasOnibus.cs) na faixa `o.indice` da rota, a `s` m do começo dela.</summary>
        public void AdicionarOnibus(LinhasOnibus.Onibus o, float comp, float v0, float s)
        {
            var f = o.linha.rota[o.indice];
            var (p, h) = Vias.Along(f.pts, s);
            var c = new Carro { faixa = f, s = s, pos = p, rumo = h, comp = comp, v0 = v0, v = 0, bus = o, go = o.go };
            c.luzes = o.go.GetComponent<Luzes>();
            o.pos = p;
            CarroMalha.Por(o.go.transform, p.x, p.y, h);
            carros.Add(c);
        }

        void Nascer(Vector2 avatar)
        {
            var trechos = new List<int>(grafo.TrechosPerto(avatar.x, avatar.y, Nasce));
            for (var tentativa = 0; tentativa < 12 && trechos.Count > 0; tentativa++)
            {
                var t = trechos[rand.Next(trechos.Count)];
                if (grafo.Largura(t) < MinLargura) continue;
                var f = Vias.FaixaDe(grafo, t, rand.Next(2) == 0);
                if (f == null || f.comprimento < 8) continue;
                // Antes da linha de parada: não nasce dentro do cruzamento (passaria sem parar).
                if (f.comprimento < 22) continue;
                var s = (float)rand.NextDouble() * (f.comprimento - 19) + 3;
                var (p, h) = Vias.Along(f.pts, s);
                var d = Vector2.Distance(p, avatar);
                if (d < Perto || d > Nasce) continue;
                var longe = true;
                foreach (var o in carros) if (Vector2.Distance(o.pos, p) < 15) { longe = false; break; }
                if (!longe) continue;
                modelos ??= Frota.Validos(frota);
                var m = Frota.Sortear(modelos, rand);
                var c = new Carro { faixa = f, s = s, pos = p, rumo = h };
                if (m != null)
                {
                    c.v0 = m.vMin + (float)rand.NextDouble() * (m.vMax - m.vMin);
                    c.comp = m.comprimento;
                    c.go = Frota.Criar(m, "Trânsito", transform);
                    c.luzes = c.go.GetComponent<Luzes>();
                }
                else
                {
                    c.v0 = 7 + (float)rand.NextDouble() * 3;
                    c.go = CarroMalha.Criar("Carro do trânsito", CarroMalha.Cores[rand.Next(CarroMalha.Cores.Length)], transform);
                }
                c.v = c.v0 * 0.7f;
                CarroMalha.Por(c.go.transform, p.x, p.y, h);
                carros.Add(c);
                return;
            }
        }

        void Passo(Carro c, float dt, Vector2 avatar)
        {
            // O caminho à frente: o resto da faixa (ou da curva) e, depois, o começo da próxima.
            var gap = float.PositiveInfinity;
            var dvLider = 0f;
            var naCurva = c.curva != null;
            var restante = naCurva ? c.curvaComp - c.s : c.faixa.comprimento - c.s;
            // O carro da frente: na mesma faixa (à frente), na curva para a mesma faixa ou no começo da faixa seguinte.
            foreach (var o in carros)
            {
                if (o == c) continue;
                float d;
                if (!naCurva && o.curva == null && o.faixa == c.faixa && o.s > c.s) d = o.s - c.s;
                else if (naCurva && o.curva == null && o.faixa == c.proxima) d = restante + o.s;
                else if (!naCurva && o.curva == null && c.proxima != null && o.faixa == c.proxima) d = restante + o.s;
                else if (!naCurva && o.curva != null && o.faixa == c.faixa) d = restante + o.s; // já passando pelo cruzamento
                else continue;
                d -= (c.comp + o.comp) * 0.5f;
                if (d < gap) { gap = d; dvLider = c.v - o.v; }
            }
            // Obstáculos parados: o avatar, o carro do jogador e quem atravessa na faixa, se estiverem na faixa à frente (até 14 m).
            foreach (var ob in Obstaculos(avatar))
            {
                var (ok, d) = AFrente(c, ob, 14f);
                if (ok && d - c.comp * 0.5f < gap) { gap = d - c.comp * 0.5f; dvLider = c.v; }
            }
            // Cruzamento ocupado por outro carro: espera 1 m antes do fim da faixa.
            if (!naCurva && Ocupado(c, c.faixa.para))
            {
                var dFim = c.faixa.comprimento - 1 - c.s;
                if (dFim < gap) { gap = Mathf.Max(0.05f, dFim); dvLider = c.v; }
            }
            // A sinalização: a linha de parada vira um obstáculo parado (2,5 m depois dela, a folga do IDM).
            c.esperando = false;
            if (!naCurva && Sinal(c, dt, out var dLinha))
            {
                var g = Mathf.Max(0.05f, dLinha + Vias.S0);
                if (g < gap) { gap = g; dvLider = c.v; }
                c.esperando = c.v < 0.3f;
            }
            if (c.bus != null && !naCurva && PontoDoOnibus(c, dt, out var dPonto))
            {
                var g = Mathf.Max(0.05f, dPonto + Vias.S0);
                if (g < gap) { gap = g; dvLider = c.v; }
            }
            var a = Vias.Idm(c.v, c.v0, gap, dvLider);
            c.v = Mathf.Max(0, c.v + a * dt);
            if (gap < 0.5f) c.v = 0;
            c.s += c.v * dt;

            if (!naCurva && c.s >= c.faixa.comprimento)
            {
                // Fim da faixa: escolhe a próxima (se ainda não) e entra na curva, reservando o cruzamento.
                c.proxima ??= ProximaFaixa(c);
                if (c.proxima == null) { c.s = c.faixa.comprimento; c.v = 0; }
                else
                {
                    c.s -= c.faixa.comprimento;
                    c.curva = Vias.Conector(grafo, c.faixa, c.proxima);
                    c.curvaComp = Vias.Comprimento(c.curva);
                    c.noReservado = c.faixa.para;
                    cruzamentos[c.noReservado] = c;
                }
            }
            else if (!naCurva && c.proxima == null && c.faixa.comprimento - c.s < 30)
                c.proxima = ProximaFaixa(c); // escolhe a saída com antecedência
            if (c.curva != null && c.s >= c.curvaComp)
            {
                c.s -= c.curvaComp;
                c.faixa = c.proxima;
                c.proxima = null;
                if (c.bus != null) c.bus.indice = (c.bus.indice + 1) % c.bus.linha.rota.Count;
                c.curva = null;
                if (c.noReservado >= 0 && cruzamentos.TryGetValue(c.noReservado, out var r) && r == c) cruzamentos.Remove(c.noReservado);
                c.noReservado = -1;
            }
            var (p, h) = c.curva != null ? Vias.Along(c.curva, c.s) : Vias.Along(c.faixa.pts, c.s);
            c.pos = p;
            c.rumo = h;
            if (c.bus != null) c.bus.pos = p;
            CarroMalha.Por(c.go.transform, p.x, p.y, h);
        }

        /// <summary>A faixa seguinte: a da rota (o ônibus de linha) ou a sorteada no cruzamento.</summary>
        Vias.Faixa ProximaFaixa(Carro c)
        {
            if (c.bus == null) return Vias.Proxima(grafo, c.faixa, rand)?.faixa;
            var rota = c.bus.linha.rota;
            return rota[(c.bus.indice + 1) % rota.Count];
        }

        /// <summary>
        /// O ônibus tem de parar num ponto desta faixa? Devolve a distância até o lugar de parar (o meio do ônibus no
        /// ponto). Parado ali, abre as portas, espera 8 s (ou enquanto a viagem do jogador segurar), fecha e segue.
        /// </summary>
        bool PontoDoOnibus(Carro c, float dt, out float d)
        {
            d = 0;
            var o = c.bus;
            foreach (var p in o.linha.paradas)
            {
                if (p.rota != o.indice || p.ponto.indice == o.ultimo) continue;
                d = p.s - c.s;
                if (d < -3f) { o.ultimo = p.ponto.indice; continue; } // passou (nasceu depois do ponto)
                if (d > 60f) return false;
                if (Mathf.Abs(d) < 1.5f && c.v < 0.3f)
                {
                    if (o.parado != p.ponto.indice) { o.parado = p.ponto.indice; o.espera = 0; }
                    o.espera += dt;
                    var fechar = o.espera >= LinhasOnibus.Parada && !o.segurar;
                    if (o.portas) o.portas.Abrir(!fechar);
                    if (fechar && (!o.portas || o.portas.Fechada))
                    {
                        o.ultimo = p.ponto.indice;
                        o.parado = -1;
                        return false;
                    }
                }
                return true;
            }
            return false;
        }

        /// <summary>
        /// O carro tem de parar na linha de parada do cruzamento à frente? Devolve a distância da frente do carro até a
        /// linha (negativa se já passou).
        /// </summary>
        bool Sinal(Carro c, float dt, out float dLinha)
        {
            dLinha = 0;
            if (!sinalizacao) return false;
            if (SinalDaFaixa(c, dt, out dLinha)) return true;
            // A faixa seguinte é curta demais para parar nela (a outra pista de uma avenida de pista dupla): o semáforo
            // do fim dela já vale aqui, na linha desta faixa (ou 1 m antes do fim, se aqui não há linha).
            var px = c.proxima;
            if (px == null) return false;
            var r2 = sinalizacao.RegraDo(px.para);
            if (r2.tipo != Sinalizacao.Controle.Semaforo || !r2.linha.TryGetValue(px.trecho, out var l2) || px.comprimento > l2 + c.comp + 2) return false;
            var luz2 = Sinalizacao.LuzDoEixo(r2.eixo[px.trecho]);
            if (luz2 == Sinalizacao.Luz.Verde) return false;
            var r1 = sinalizacao.RegraDo(c.faixa.para);
            var l1 = r1.linha.TryGetValue(c.faixa.trecho, out var lin1) ? lin1 : 1f;
            dLinha = c.faixa.comprimento - l1 - c.comp / 2 - c.s;
            if (dLinha < -1f || dLinha > 40f) return false;
            return luz2 == Sinalizacao.Luz.Vermelho || dLinha > c.v * c.v / (2 * 3f);
        }

        /// <summary>A regra do cruzamento no fim da faixa atual.</summary>
        bool SinalDaFaixa(Carro c, float dt, out float dLinha)
        {
            dLinha = 0;
            var no = c.faixa.para;
            var regra = sinalizacao.RegraDo(no);
            if (regra.tipo == Sinalizacao.Controle.Livre || !regra.linha.TryGetValue(c.faixa.trecho, out var linha)) return false;
            dLinha = c.faixa.comprimento - linha - c.comp / 2 - c.s;
            if (dLinha > 40f) return false;
            if (regra.tipo == Sinalizacao.Controle.Semaforo)
            {
                var luz = Sinalizacao.LuzDoEixo(regra.eixo[c.faixa.trecho]);
                if (luz == Sinalizacao.Luz.Verde) return false;
                // Já em cima da linha: segue (não trava no meio da faixa de pedestre).
                if (dLinha < -1f) return false;
                // Amarelo: só para se der para frear com calma.
                return luz == Sinalizacao.Luz.Vermelho || dLinha > c.v * c.v / (2 * 3f);
            }
            // PARE: parar de vez na linha e esperar 1 s; depois, segue (o cruzamento ocupado ainda segura).
            if (c.pareCumprido == no || dLinha < -2f) return false;
            if (dLinha < 1.5f && c.v < 0.3f)
            {
                c.parado += dt;
                if (c.parado >= 1f)
                {
                    c.pareCumprido = no;
                    c.parado = 0;
                    return false;
                }
            }
            else c.parado = 0;
            return true;
        }

        /// <summary>O cruzamento no fim da faixa está com outro carro (que não vem da mesma faixa, logo à frente)?</summary>
        bool Ocupado(Carro c, int no)
        {
            if (grafo.GrauDo(no) < 3) return false;
            if (!cruzamentos.TryGetValue(no, out var o) || o == c) return false;
            return o.curva == null || o.faixa != c.faixa; // quem vem atrás na mesma faixa segue junto
        }

        IEnumerable<Vector2> Obstaculos(Vector2 avatar)
        {
            if (carroJogador && carroJogador.Dirigindo && carroJogador.Carro) yield return CidadePittsburg.ParaWeb(carroJogador.Carro.position);
            else
            {
                yield return avatar;
                if (carroJogador && carroJogador.Estacionado) yield return CidadePittsburg.ParaWeb(carroJogador.Carro.position);
            }
            foreach (var p in Pedestres.NaRua) yield return p;
        }

        /// <summary>O ponto está na faixa à frente do carro (até `alcance` m, a até 1,6 m do eixo)? Devolve a distância.</summary>
        static (bool, float) AFrente(Carro c, Vector2 q, float alcance)
        {
            var dir = new Vector2(Mathf.Sin(c.rumo), Mathf.Cos(c.rumo));
            var rel = q - c.pos;
            var frente = Vector2.Dot(rel, dir);
            if (frente <= 0 || frente > alcance) return (false, 0);
            var lado = Mathf.Abs(rel.x * dir.y - rel.y * dir.x);
            return (lado < Lateral, frente);
        }
    }
}
