// O HUD de Pittsburg, com os painéis do mapa web (docs/proposta-cidade-realista/pittsburg.html):
// - a barra de cima: o nome da cidade e o resumo (km de base, MB, lotes e bairros);
// - "Camadas" à esquerda: Ruas, Água, Uso do solo, Ferrovias, Terreno e Lotes, e "Ir ao Centro Administrativo";
// - a ficha do lote à direita (clique num lote): situação, bairro, zona, área, gabarito, coeficiente, recuo, área
//   construível e preço;
// - o boneco no canto de baixo: um clique nele e outro numa rua do mapa entram no street view;
// - no street view, a barra com "Voltar ao mapa" e os comandos.
//
// Feito em IMGUI (OnGUI), sem prefab: a cena se monta inteira pelo menu do Editor.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class HudCidade : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public CameraMapa cameraMapa;
        public StreetViewCidade streetView;
        public Material materialDestaque;

        static readonly CultureInfo Br = CulturaBr();

        /// <summary>pt-BR; no navegador (WebGL), sem os dados de cultura, um formato com o mesmo ponto e a mesma vírgula.</summary>
        static CultureInfo CulturaBr()
        {
            try { return new CultureInfo("pt-BR"); }
            catch (CultureNotFoundException)
            {
                var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                c.NumberFormat.NumberDecimalSeparator = ",";
                c.NumberFormat.NumberGroupSeparator = ".";
                return c;
            }
        }
        static readonly Dictionary<string, bool> ligadas = new Dictionary<string, bool>();

        static readonly (string chave, string rotulo)[] Lista =
        {
            ("roads", "Ruas"), ("water", "Água"), ("land", "Uso do solo"), ("rail", "Ferrovias"), ("ground", "Terreno"), ("lotes", "Lotes"),
        };

        /// <summary>A camada está ligada no painel (todas começam ligadas).</summary>
        public static bool CamadaLigada(string chave) => !ligadas.TryGetValue(chave, out var v) || v;

        public int LoteEscolhido { get; private set; } = -1;
        LineRenderer destaque;
        bool enquadrou;
        readonly List<Rect> paineis = new List<Rect>();
        GUIStyle painel, titulo, texto, mudo, botao, botaoAzul, rotulo, valor, cabecalho;
        float escala = 1f;

        void Start()
        {
            if (cameraMapa) cameraMapa.AoClicar = Clicou;
            CameraMapa.PainelEm = PainelEm;
            var go = new GameObject("Destaque do lote");
            go.transform.SetParent(transform, false);
            destaque = go.AddComponent<LineRenderer>();
            destaque.loop = true;
            destaque.widthMultiplier = 1.2f;
            destaque.sharedMaterial = materialDestaque;
            destaque.startColor = destaque.endColor = Color.white;
            destaque.enabled = false;
        }

        void Update()
        {
            if (!enquadrou && cidade && cidade.Pronto && cameraMapa)
            {
                cameraMapa.Enquadrar(cidade.Centro);
                enquadrou = true;
            }
            // O contorno do lote escolhido engrossa com a distância, para continuar visível de longe.
            if (destaque.enabled && cameraMapa)
                destaque.widthMultiplier = Mathf.Clamp(cameraMapa.distancia * 0.004f, 0.4f, 20f);
        }

        void Clicou(Vector2 tela)
        {
            if (!cidade || !cidade.Pronto) return;
            if (streetView && streetView.Escolhendo)
            {
                if (cameraMapa.PontoNoPlano(tela, CidadePittsburg.AlturaRuas, out var p)) streetView.Entrar(p);
                return;
            }
            if (cameraMapa.PontoNoPlano(tela, CidadePittsburg.AlturaLotes, out var q)) Escolher(cidade.LoteEm(q));
        }

        public void Escolher(int i)
        {
            LoteEscolhido = i;
            destaque.enabled = i >= 0;
            if (i < 0) return;
            var c = cidade.Contorno(i);
            destaque.positionCount = c.Length;
            destaque.SetPositions(c);
        }

        void IrAoCentro()
        {
            var c = cidade.CivicoInfo;
            if (c?.centro == null) return;
            // Como no mapa web: o alvo a 110 m de altura, a câmera a ~800 m.
            cameraMapa.IrPara(CidadePittsburg.ParaUnity(c.centro[0], 110, c.centro[1]), 800f);
            if (c.lotes != null && c.lotes.Length > 0) Escolher(c.lotes[0]);
        }

        // ------------------------------------------------------------ estilos

        static Texture2D Cor(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        void Estilos()
        {
            if (painel != null) return;
            painel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(14, 14, 12, 12), normal = { background = Cor(new Color(0.06f, 0.09f, 0.16f, 0.88f)) } };
            titulo = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            cabecalho = new GUIStyle(titulo) { fontSize = 17 };
            texto = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.86f, 0.89f, 0.94f) } };
            mudo = new GUIStyle(texto) { normal = { textColor = new Color(0.6f, 0.65f, 0.73f) } };
            rotulo = new GUIStyle(texto) { normal = { textColor = new Color(0.6f, 0.65f, 0.73f) } };
            valor = new GUIStyle(texto) { alignment = TextAnchor.UpperRight, wordWrap = false, normal = { textColor = Color.white } };
            botao = new GUIStyle(GUI.skin.button) { fontSize = 12, padding = new RectOffset(10, 10, 6, 6), normal = { background = Cor(new Color(0.16f, 0.2f, 0.28f)), textColor = Color.white }, hover = { background = Cor(new Color(0.22f, 0.27f, 0.36f)), textColor = Color.white } };
            botaoAzul = new GUIStyle(botao) { fontStyle = FontStyle.Bold, normal = { background = Cor(new Color(0.23f, 0.51f, 0.96f)), textColor = Color.white }, hover = { background = Cor(new Color(0.15f, 0.39f, 0.92f)), textColor = Color.white } };
        }

        Rect Painel(Rect r)
        {
            paineis.Add(new Rect(r.x * escala, r.y * escala, r.width * escala, r.height * escala));
            GUI.Box(r, GUIContent.none, painel);
            return r;
        }

        // ------------------------------------------------------------ desenho

        void OnGUI()
        {
            Estilos();
            escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            var h = Screen.height / escala;
            if (Event.current.type == EventType.Layout) paineis.Clear();

            if (cidade && cidade.Etapa != null)
            {
                var r = Painel(new Rect(w / 2 - 120, h / 2 - 22, 240, 44));
                GUI.Label(new Rect(r.x + 14, r.y + 12, r.width - 28, 22), cidade.Etapa, texto);
            }
            if (cidade && cidade.Erro != null)
            {
                var r = Painel(new Rect(w / 2 - 260, h / 2 + 30, 520, 70));
                GUI.Label(new Rect(r.x + 14, r.y + 10, r.width - 28, 52), cidade.Erro, texto);
            }

            if (streetView && streetView.Ativo) BarraStreetView(w);
            else
            {
                Cabecalho(w);
                Camadas();
                Ficha(w);
                Boneco(w, h);
            }

        }

        /// <summary>
        /// O ponto da tela (em pixels, y de baixo para cima, como o Input System) cai num painel? Medido na hora do
        /// clique: um clique que chega junto com o movimento do mouse (num quadro só) não usa a posição velha.
        /// </summary>
        bool PainelEm(Vector2 tela)
        {
            var p = new Vector2(tela.x, Screen.height - tela.y);
            foreach (var r in paineis) if (r.Contains(p)) return true;
            return false;
        }

        void Cabecalho(float w)
        {
            var r = Painel(new Rect(10, 10, w - 20, 46));
            GUI.Label(new Rect(r.x + 14, r.y + 12, 200, 24), "SMART CHAIN", cabecalho);
            GUI.Label(new Rect(r.x + 150, r.y + 13, 220, 24), cidade ? cidade.nome : "", titulo);
            var s = cidade ? cidade.ResumoCidade : null;
            if (s != null && cidade.Pronto)
            {
                var lotes = cidade.LotesInfo.resumo;
                var linha = $"{(s.sem_predios ? "Cidade sem prédios" : $"{s.predios.ToString("N0", Br)} prédios")} · {(s.base_m / 1000f).ToString("0.#", Br)} km de base · {s.glb_mb.ToString("0.#", Br)} MB · {lotes.total.ToString("N0", Br)} lotes em {lotes.bairros.ToString("N0", Br)} bairros · {cidade.Rotatorias.ToString("N0", Br)} rotatórias";
                GUI.Label(new Rect(r.x + 340, r.y + 15, r.width - 350, 20), linha, mudo);
            }
        }

        void Camadas()
        {
            var r = Painel(new Rect(10, 66, 210, 292));
            GUI.Label(new Rect(r.x + 14, r.y + 10, 180, 22), "Camadas", titulo);
            var y = r.y + 38;
            foreach (var (chave, nome) in Lista)
            {
                var antes = CamadaLigada(chave);
                var agora = GUI.Toggle(new Rect(r.x + 14, y, 180, 20), antes, " " + nome);
                if (agora != antes)
                {
                    ligadas[chave] = agora;
                    if (cidade && cidade.Camadas.TryGetValue(chave, out var go)) go.SetActive(agora);
                    // As rotatórias vão com as ruas.
                    if (chave == "roads" && cidade.Camadas.TryGetValue("rotatorias", out var rb)) rb.SetActive(agora);
                }
                y += 22;
            }
            var civico = cidade ? cidade.CivicoInfo : null;
            GUI.enabled = civico != null && cidade.Pronto;
            if (GUI.Button(new Rect(r.x + 14, y + 6, 182, 28), $"Ir ao {(civico != null ? civico.nome : "Centro Administrativo")}", botao)) IrAoCentro();
            GUI.enabled = true;
            GUI.Label(new Rect(r.x + 14, y + 42, 182, 80), "Arraste para girar. Clique direito para mover. Roda aproxima. Clique num lote verde para ver a ficha.", mudo);
        }

        void Ficha(float w)
        {
            var i = LoteEscolhido;
            if (i < 0 || !cidade || !cidade.Pronto) return;
            var linhas = new List<(string, string)>();
            string tituloFicha, nota = null;
            var civ = cidade.CivicoInfo;
            if (cidade.EhCivico(i) && civ != null)
            {
                tituloFicha = civ.nome;
                var t = civ.modelo?.tamanho_m;
                linhas.Add(("Situação", "Prefeitura · não está à venda"));
                linhas.Add(("Lote", cidade.Codigo(i)));
                linhas.Add(("Terreno", $"{civ.lotes.Length} lotes unidos"));
                if (t != null && t.Length == 3) linhas.Add(("Prédio", $"{Mathf.Round(t[0])} × {Mathf.Round(t[2])} m, {Mathf.Round(t[1])} m"));
                linhas.Add(("Do centro", $"{civ.distancia_do_centro_m.ToString("N0", Br)} m"));
                nota = "Sede do governo da cidade, no centro. Os lotes dele saíram da venda.";
            }
            else
            {
                tituloFicha = $"Lote {cidade.Codigo(i)}";
                var z = cidade.LotesInfo.zonas[Mathf.Clamp(cidade.ZonaDoLote(i), 0, cidade.LotesInfo.zonas.Length - 1)];
                var area = cidade.Area(i);
                var livre = cidade.Vazio(i);
                var aberto = cidade.Aberto(i);
                linhas.Add(("Situação", !livre ? "Ocupado" : aberto ? "À venda" : "Bairro ainda fechado"));
                linhas.Add(("Bairro", $"{cidade.Bairro(i) + 1} de {cidade.LotesInfo.resumo.bairros}"));
                if (!aberto) linhas.Add(("Abre em", $"{cidade.Bairro(i) + 1 - cidade.AbertosNoInicio}ª fase"));
                linhas.Add(("Zona", z.label));
                linhas.Add(("Área", $"{Mathf.Round(area).ToString("N0", Br)} m²"));
                linhas.Add(("Gabarito", $"{z.max_height_m.ToString("N0", Br)} m"));
                linhas.Add(("Coeficiente", z.far.ToString("0.##", Br)));
                linhas.Add(("Recuo", $"{z.setback_m.ToString("N0", Br)} m"));
                linhas.Add(("Área construível", $"{Mathf.Round(area * z.far).ToString("N0", Br)} m²"));
                linhas.Add(("Preço", $"{Mathf.Round(area * z.price).ToString("N0", Br)} SCITY"));
                if (livre && !aberto)
                    nota = $"Cada bairro abre quando os já abertos passam de {Mathf.RoundToInt(cidade.LotesInfo.liberacao.limiar * 100)}% vendidos, do centro para fora.";
            }
            var altura = 50 + linhas.Count * 21 + (nota != null ? 44 : 0);
            var r = Painel(new Rect(w - 290, 66, 280, altura));
            GUI.Label(new Rect(r.x + 14, r.y + 10, 220, 22), tituloFicha, titulo);
            if (GUI.Button(new Rect(r.x + r.width - 34, r.y + 8, 24, 24), "×", botao)) Escolher(-1);
            var y = r.y + 42;
            foreach (var (a, b) in linhas)
            {
                GUI.Label(new Rect(r.x + 14, y, 120, 20), a, rotulo);
                GUI.Label(new Rect(r.x + 110, y, r.width - 124, 20), b, valor);
                y += 21;
            }
            if (nota != null) GUI.Label(new Rect(r.x + 14, y + 4, r.width - 28, 40), nota, mudo);
        }

        void Boneco(float w, float h)
        {
            if (!streetView || !cidade || !cidade.Pronto) return;
            if (streetView.Escolhendo)
            {
                var r = Painel(new Rect(w / 2 - 170, h - 64, 340, 44));
                GUI.Label(new Rect(r.x + 14, r.y + 12, 230, 22), "Clique numa rua do mapa para entrar", texto);
                if (GUI.Button(new Rect(r.x + r.width - 90, r.y + 8, 78, 28), "Cancelar", botao)) streetView.Escolhendo = false;
            }
            var b = new Rect(w - 130, h - 54, 120, 40);
            paineis.Add(new Rect(b.x * escala, b.y * escala, b.width * escala, b.height * escala));
            if (GUI.Button(b, streetView.Escolhendo ? "Escolha a rua" : "Street view", botaoAzul)) streetView.Escolhendo = !streetView.Escolhendo;
        }

        void BarraStreetView(float w)
        {
            var r = Painel(new Rect(10, 10, w - 20, 46));
            if (GUI.Button(new Rect(r.x + 10, r.y + 8, 130, 30), "← Voltar ao mapa", botao)) streetView.Sair();
            GUI.Label(new Rect(r.x + 156, r.y + 6, r.width - 170, 36),
                "W A S D ou setas para andar · Shift corre · Espaço pula · clique na rua ou na calçada para ir até lá · arraste para olhar · roda aproxima · Esc volta ao mapa", mudo);
        }
    }
}
