// O Centro Administrativo por dentro: o avatar chega à porta da Prefeitura no street view, aperta E e entra no saguão
// (a recepção com a recepcionista, a espera e os dois elevadores). O elevador leva a cada andar, um órgão da prefeitura
// por andar (licenciamento de veículos, IPTU, impostos, receita, secretarias...), com a placa do órgão, o painel de
// senhas, a espera e os guichês com os atendentes sentados. No guichê, E abre o atendimento: os serviços do órgão e o
// protocolo, que o app da Prefeitura no celular acompanha (ServicosPrefeitura); com horário marcado para o órgão no dia,
// o guichê atende na hora. O andamento é simulado: o atendimento pelos serviços do jogo fica para depois.
//
// O prédio por dentro não fica dentro da torre (a malha de fora é fechada): é um conjunto à parte, longe da cidade
// (Origem), com os andares empilhados. Só o andar onde o avatar está fica ligado (as luzes, os atendentes e os móveis
// dos outros apagam), e os atendentes de um andar só nascem na primeira visita.
//
// PREMISSAS: planta de 40 m × 30 m, pé-direito de 4,2 m; elevadores com cabine de 2,4 m × 2,4 m, portas de 1,4 m que
// abrem em 1 s, e 2,5 m/s de subida; o atendimento a até 1,8 m da cadeira do cidadão; a porta do Centro Administrativo
// a até 8 m da base da torre.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class PredioAdministrativo : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        [Tooltip("Material URP/Lit de base (um asset: vai no build); as cores saem de cópias dele.")]
        public Material materialBase;
        [Tooltip("Pisos, paredes e forro com textura (Poly Haven); sem eles, cores lisas.")]
        public Material pisoSaguao, pisoEscritorio, parede, forro;
        [Tooltip("Os móveis (Poly Haven, CC0), pelo nome do modelo.")]
        public ModeloParque[] modelos;
        [Tooltip("O material do texto das placas (shader SmartChainCity/TextoMundo, que respeita a profundidade).")]
        public Material materialTexto;
        public string avatarGlb = "Avatar/avatar-man.glb";

        /// <summary>O avatar está dentro do prédio.</summary>
        public static bool Dentro { get; private set; }
        /// <summary>Um painel do prédio (elevador, atendimento) está aberto: o avatar não anda pelo teclado.</summary>
        public static bool PainelAberto { get; private set; }

        public int AndarAtual { get; private set; }

        // ------------------------------------------------------------ os órgãos

        public class Orgao
        {
            public string nome, sigla;
            public Color cor;
            public string[] servicos;
        }

        /// <summary>O térreo (a recepção) e um órgão por andar, de baixo para cima.</summary>
        public static readonly Orgao[] Andares =
        {
            new Orgao { nome = "Recepção e Protocolo Geral", sigla = "Térreo", cor = new Color(0.16f, 0.36f, 0.62f), servicos = new[] { "Informações sobre os andares", "Protocolo de documentos", "Achados e perdidos" } },
            new Orgao { nome = "Licenciamento de Veículos", sigla = "Detran", cor = new Color(0.12f, 0.45f, 0.85f), servicos = new[] { "Licenciamento anual (CRLV)", "Transferência de propriedade", "Primeiro emplacamento", "Consulta de multas e débitos" } },
            new Orgao { nome = "IPTU e Cadastro Imobiliário", sigla = "IPTU", cor = new Color(0.15f, 0.6f, 0.35f), servicos = new[] { "Emitir a guia do IPTU", "Parcelar o IPTU", "Atualizar o cadastro do imóvel", "Isenção e descontos" } },
            new Orgao { nome = "Impostos e Taxas", sigla = "ISS · ITBI", cor = new Color(0.9f, 0.5f, 0.1f), servicos = new[] { "Emitir a guia do ISS", "ITBI na compra de imóvel", "Nota fiscal de serviço", "Taxas municipais" } },
            new Orgao { nome = "Receita Municipal", sigla = "Fazenda", cor = new Color(0.55f, 0.35f, 0.75f), servicos = new[] { "Certidão negativa de débitos", "Dívida ativa e negociação", "Restituição de tributos", "Cadastro de contribuinte" } },
            new Orgao { nome = "Secretaria de Saúde", sigla = "Saúde", cor = new Color(0.85f, 0.2f, 0.25f), servicos = new[] { "Cartão SUS", "Agendar consulta", "Vigilância sanitária", "Vacinação" } },
            new Orgao { nome = "Secretaria do Comércio", sigla = "Alvarás", cor = new Color(0.1f, 0.6f, 0.65f), servicos = new[] { "Alvará de funcionamento", "Abrir empresa (MEI)", "Licença de ambulante", "Feiras e eventos" } },
            new Orgao { nome = "Obras e Urbanismo", sigla = "Urbanismo", cor = new Color(0.6f, 0.45f, 0.28f), servicos = new[] { "Alvará de construção", "Habite-se", "Consulta de zoneamento", "Regularização de imóvel" } },
            new Orgao { nome = "Secretaria de Meio Ambiente", sigla = "Meio Ambiente", cor = new Color(0.3f, 0.6f, 0.15f), servicos = new[] { "Licença ambiental", "Poda e corte de árvore", "Coleta e reciclagem", "Denúncia ambiental" } },
            new Orgao { nome = "Secretaria de Educação", sigla = "Educação", cor = new Color(0.9f, 0.72f, 0.1f), servicos = new[] { "Matrícula escolar", "Transporte escolar", "Bolsas e programas", "Merenda e uniformes" } },
            new Orgao { nome = "Assistência Social", sigla = "Social", cor = new Color(0.85f, 0.35f, 0.6f), servicos = new[] { "Cadastro Único", "Benefícios sociais", "Auxílio emergencial", "Atendimento à família" } },
            new Orgao { nome = "Trabalho e Emprego", sigla = "Sine", cor = new Color(0.2f, 0.42f, 0.62f), servicos = new[] { "Vagas de emprego", "Seguro-desemprego", "Carteira de trabalho", "Cursos e qualificação" } },
            new Orgao { nome = "Mobilidade e Transportes", sigla = "Transportes", cor = new Color(0.3f, 0.34f, 0.4f), servicos = new[] { "Cartão do ônibus", "Licença de táxi e aplicativo", "Estacionamento rotativo", "Recurso de multa" } },
            new Orgao { nome = "Procon", sigla = "Consumidor", cor = new Color(0.8f, 0.3f, 0.1f), servicos = new[] { "Reclamação contra empresa", "Orientação ao consumidor", "Audiência de conciliação", "Consulta de reclamações" } },
            new Orgao { nome = "Ouvidoria e Gabinete do Prefeito", sigla = "Gabinete", cor = new Color(0.15f, 0.2f, 0.35f), servicos = new[] { "Falar com a ouvidoria", "Agendar audiência", "Sugestões para a cidade", "Acesso à informação" } },
        };

        static readonly string[] Nomes = { "Ana", "Bruno", "Carla", "Diego", "Elisa", "Fábio", "Gabriela", "Hugo", "Isabel", "João", "Karina", "Lucas", "Marina", "Nelson", "Olívia", "Paulo", "Renata", "Sérgio", "Tânia", "Vítor" };

        // ------------------------------------------------------------ a planta

        /// <summary>O canto do térreo (no mundo do Unity): longe da cidade e do terreno da região (que vai a ~52 km), no nível das ruas.</summary>
        public static readonly Vector3 Origem = new Vector3(0f, CidadePittsburg.AlturaRuas + 0.02f, 250000f);
        const float Larg = 40f, Prof = 30f, PeDireito = 4.2f, Laje = 0.3f;
        const int Guiches = 5;
        // Os poços dos elevadores: o meio (x) de cada um, a frente (z) e o tamanho da cabine.
        static readonly float[] Pocos = { -3.2f, 3.2f };
        const float FrentePoco = 25.2f, Cabine = 2.4f, Porta = 1.4f, AltPorta = 2.3f;

        Transform raiz;
        readonly List<GameObject> andares = new List<GameObject>();
        readonly HashSet<int> comGente = new HashSet<int>();
        Font fonte;
        Material matTexto;

        Material matParede, matPisoSaguao, matPisoEscritorio, matForro, matLaje, matVidro, matJanela, matMadeira, matGranito, matMetal, matInox, matTela, matLuz, matPreto;

        // Os guichês de cada andar (a cadeira do cidadão, no mundo) e a recepção.
        readonly List<(int andar, int guiche, Vector3 cadeira, string atendente)> lugares = new List<(int, int, Vector3, string)>();
        Vector3 balcaoRecepcao;

        // A volta para a rua.
        Vector3 posRua;
        float yawRua;

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // O shader de texto da fonte desenha por cima de tudo (é o da GUI): as placas usam o TextoMundo, com a textura
            // da fonte.
            matTexto = materialTexto ? new Material(materialTexto) : new Material(fonte.material);
            matTexto.mainTexture = fonte.material.mainTexture;
            Materiais();
            raiz = new GameObject("Centro Administrativo (por dentro)").transform;
            raiz.SetParent(transform, false);
            raiz.position = Origem;
            for (var k = 0; k < Andares.Length; k++) andares.Add(Andar(k));
            Elevadores();
            foreach (var a in andares) a.SetActive(false);
            // O painel do prédio também é HUD: o clique nele não vira passo do avatar.
            var antes = CameraMapa.PainelEm;
            CameraMapa.PainelEm = tela => (antes != null && antes(tela)) || (painel.width > 0 && painel.Contains(new Vector2(tela.x, Screen.height - tela.y)));
            var teclado = Jogador.TecladoOcupado;
            Jogador.TecladoOcupado = () => (teclado != null && teclado()) || PainelAberto || Travado;
            Debug.Log($"[Prédio] Centro Administrativo por dentro: {Andares.Length} andares, {lugares.Count} guichês, 2 elevadores");
        }

        // ------------------------------------------------------------ materiais

        Material Cor(string nome, Color cor, float suave = 0.2f, float metal = 0f)
        {
            var m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suave);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.doubleSidedGI = true;
            return m;
        }

        void Materiais()
        {
            matParede = parede ? parede : Cor("Parede", new Color(0.93f, 0.92f, 0.89f), 0.1f);
            matPisoSaguao = pisoSaguao ? pisoSaguao : Cor("Piso do saguão", new Color(0.85f, 0.84f, 0.82f), 0.7f);
            matPisoEscritorio = pisoEscritorio ? pisoEscritorio : Cor("Piso do escritório", new Color(0.62f, 0.5f, 0.38f), 0.35f);
            matForro = forro ? forro : Cor("Forro", new Color(0.96f, 0.96f, 0.95f), 0.05f);
            matLaje = Cor("Laje", new Color(0.7f, 0.7f, 0.7f), 0.05f);
            matVidro = Cor("Vidro", new Color(0.55f, 0.7f, 0.78f, 1f), 0.95f, 0.4f);
            // As janelas: o céu claro lá fora (emissivo, sem luz de verdade).
            matJanela = Cor("Janela", new Color(0.62f, 0.78f, 0.92f), 0.9f);
            matJanela.EnableKeyword("_EMISSION");
            matJanela.SetColor("_EmissionColor", new Color(0.55f, 0.72f, 0.9f) * 0.9f);
            matMadeira = Cor("Madeira", new Color(0.5f, 0.34f, 0.2f), 0.35f);
            matGranito = Cor("Granito", new Color(0.2f, 0.2f, 0.22f), 0.75f);
            matMetal = Cor("Metal", new Color(0.25f, 0.27f, 0.3f), 0.5f, 0.8f);
            matInox = Cor("Inox", new Color(0.78f, 0.8f, 0.82f), 0.85f, 1f);
            matTela = Cor("Painel de senhas", new Color(0.03f, 0.03f, 0.04f), 0.9f);
            matPreto = Cor("Preto", new Color(0.05f, 0.05f, 0.06f), 0.3f);
            matLuz = Cor("Luminária", Color.white, 0.5f);
            matLuz.EnableKeyword("_EMISSION");
            matLuz.SetColor("_EmissionColor", new Color(1f, 0.97f, 0.9f) * 2.2f);
        }

        // ------------------------------------------------------------ peças

        GameObject Peca(Transform pai, string nome, Malha m, Material mat, bool colisor = true)
        {
            if (m.Vertices == 0) return null;
            var mesh = m.Fazer(nome);
            var go = new GameObject(nome);
            go.transform.SetParent(pai, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            if (colisor) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>Uma caixa de (x0, y0, z0) a (x1, y1, z1), na planta local do andar.</summary>
        static void Bloco(Malha m, float x0, float y0, float z0, float x1, float y1, float z1) =>
            m.Caixa(new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(Mathf.Abs(x1 - x0) / 2, Mathf.Abs(y1 - y0) / 2, Mathf.Abs(z1 - z0) / 2));

        ModeloParque Modelo(string nome)
        {
            if (modelos == null) return null;
            foreach (var m in modelos) if (m != null && m.nome == nome && m.malha) return m;
            return null;
        }

        /// <summary>Um móvel do Poly Haven no ponto local (y no chão), girado `rumo` graus; com caixa de colisão se pedir.</summary>
        GameObject Movel(Transform pai, string nome, Vector3 p, float rumo, bool colisor = true, float escala = 1f)
        {
            var m = Modelo(nome);
            if (m == null) return null;
            var go = new GameObject(nome);
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, rumo + m.giro, 0);
            go.transform.localScale = Vector3.one * escala;
            go.AddComponent<MeshFilter>().sharedMesh = m.malha;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = m.materiais;
            if (colisor)
            {
                var b = go.AddComponent<BoxCollider>();
                b.center = m.malha.bounds.center;
                b.size = m.malha.bounds.size;
            }
            return go;
        }

        /// <summary>Um texto no mundo (placa), virado para −z local do pai girado `rumo` graus; `altura` é a das maiúsculas (m).</summary>
        TextMesh Texto(Transform pai, string s, Vector3 p, float rumo, float altura, Color cor, TextAnchor ancora = TextAnchor.MiddleCenter)
        {
            var go = new GameObject("Texto: " + s.Split('\n')[0]);
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, rumo, 0);
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 96;
            t.characterSize = altura / 9.6f * 1.4f;
            t.anchor = ancora;
            t.alignment = ancora == TextAnchor.MiddleLeft || ancora == TextAnchor.UpperLeft ? TextAlignment.Left : TextAlignment.Center;
            t.color = cor;
            t.text = s;
            go.GetComponent<MeshRenderer>().sharedMaterial = matTexto;
            return t;
        }

        // ------------------------------------------------------------ um andar

        GameObject Andar(int k)
        {
            var o = Andares[k];
            var go = new GameObject($"Andar {k}: {o.nome}");
            go.transform.SetParent(raiz, false);
            go.transform.localPosition = new Vector3(0, k * PeDireito, 0);
            var t = go.transform;
            var acento = Cor($"Cor do órgão {k}", o.cor, 0.3f);

            // O piso (com os buracos dos poços) e o forro.
            var piso = new Malha { escalaUV = k == 0 ? 2f : 1.5f };
            const float x0 = -Larg / 2, x1 = Larg / 2;
            float zp0 = FrentePoco + 0.1f, zp1 = FrentePoco + Cabine + 0.4f;
            Bloco(piso, x0, -Laje, 0, x1, 0, zp0);
            Bloco(piso, x0, -Laje, zp1, x1, 0, Prof);
            var cortes = new List<float> { x0 };
            foreach (var c in Pocos) { cortes.Add(c - Cabine / 2 - 0.15f); cortes.Add(c + Cabine / 2 + 0.15f); }
            cortes.Add(x1);
            for (var i = 0; i < cortes.Count; i += 2) Bloco(piso, cortes[i], -Laje, zp0, cortes[i + 1], 0, zp1);
            Peca(t, "Piso", piso, k == 0 ? matPisoSaguao : matPisoEscritorio);
            var teto = new Malha { escalaUV = 1.2f };
            // O forro: mais alto no saguão.
            var alturaForro = k == 0 ? PeDireito - 0.35f : 3.4f;
            teto.Quad(new Vector3(x0, alturaForro, 0), new Vector3(x1, alturaForro, 0), new Vector3(x1, alturaForro, FrentePoco), new Vector3(x0, alturaForro, FrentePoco));
            Peca(t, "Forro", teto, matForro, false);

            // As paredes de fora: um rodapé de 0,9 m, a faixa de janelas e a viga em cima; no térreo, a frente de vidro.
            var paredes = new Malha();
            var janelas = new Malha();
            void Lado(Vector3 a, Vector3 b, bool frente)
            {
                var d = (b - a).normalized;
                var n = new Vector3(-d.z, 0, d.x) * 0.25f;
                if (k == 0 && frente)
                {
                    // A fachada de vidro do saguão, com a porta de 6 m no meio.
                    foreach (var (s0, s1) in new[] { (0f, (Larg - 6) / 2), ((Larg + 6) / 2, Larg) })
                        janelas.Quad(a + d * s0, a + d * s1, a + d * s1 + Vector3.up * PeDireito, a + d * s0 + Vector3.up * PeDireito);
                    paredes.Quad(a + d * ((Larg - 6) / 2) + Vector3.up * 3f, a + d * ((Larg + 6) / 2) + Vector3.up * 3f, a + d * ((Larg + 6) / 2) + Vector3.up * PeDireito, a + d * ((Larg - 6) / 2) + Vector3.up * PeDireito);
                    return;
                }
                var l = Vector3.Distance(a, b);
                Bloco2(paredes, a, b, n, 0, 0.9f);
                Bloco2(paredes, a, b, n, 3.3f, PeDireito);
                janelas.Quad(a + Vector3.up * 0.9f, b + Vector3.up * 0.9f, b + Vector3.up * 3.3f, a + Vector3.up * 3.3f);
                // Os montantes das janelas, a cada 2,5 m.
                for (var s = 2.5f; s < l; s += 2.5f) Bloco2(paredes, a + d * (s - 0.06f), a + d * (s + 0.06f), n * 0.6f, 0.9f, 3.3f);
            }
            Lado(new Vector3(x0, 0, 0), new Vector3(x1, 0, 0), true);
            Lado(new Vector3(x1, 0, 0), new Vector3(x1, 0, Prof), false);
            Lado(new Vector3(x0, 0, Prof), new Vector3(x0, 0, 0), false);
            // O fundo (o núcleo dos elevadores): parede cheia.
            Bloco(paredes, x0, 0, Prof - 0.25f, x1, PeDireito, Prof);
            Nucleo(paredes, acento, t, k);
            Peca(t, "Paredes", paredes, matParede);
            var jan = Peca(t, "Janelas", janelas, k == 0 ? matVidro : matJanela);
            if (jan) jan.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // As luzes: luminárias no forro e quatro luzes de verdade (sem sombra).
            var luzes = new Malha();
            for (var x = -15f; x <= 15f; x += 7.5f)
                for (var z = 3f; z <= 21f; z += 6f)
                {
                    if (Modelo("mounted_fluorescent_lights") != null && k > 0) Movel(t, "mounted_fluorescent_lights", new Vector3(x, alturaForro - 0.02f, z), 90, false);
                    else Bloco(luzes, x - 0.6f, alturaForro - 0.04f, z - 0.3f, x + 0.6f, alturaForro, z + 0.3f);
                }
            Peca(t, "Luminárias", luzes, matLuz, false);
            foreach (var (x, z) in new[] { (-10f, 7f), (10f, 7f), (-10f, 19f), (10f, 19f) })
            {
                var l = new GameObject("Luz").AddComponent<Light>();
                l.transform.SetParent(t, false);
                l.transform.localPosition = new Vector3(x, alturaForro - 0.4f, z);
                l.type = LightType.Point;
                l.range = 17f;
                l.intensity = k == 0 ? 3f : 2.2f;
                l.color = new Color(1f, 0.96f, 0.9f);
                l.shadows = LightShadows.None;
            }

            if (k == 0) Saguao(t, acento);
            else Escritorio(t, k, o, acento);
            return go;
        }

        /// <summary>Uma parede de `a` a `b` (no chão), com espessura pela normal `n`, da altura y0 à y1.</summary>
        static void Bloco2(Malha m, Vector3 a, Vector3 b, Vector3 n, float y0, float y1)
        {
            var c = (a + b) / 2 + n / 2 + Vector3.up * (y0 + y1) / 2;
            var d = b - a;
            var rumo = Mathf.Atan2(d.x, d.z);
            m.Caixa(c, new Vector3(n.magnitude / 2, (y1 - y0) / 2, d.magnitude / 2), rumo);
        }

        /// <summary>O núcleo: a parede da frente dos elevadores (com as duas portas), as laterais e as placas do andar.</summary>
        void Nucleo(Malha paredes, Material acento, Transform t, int k)
        {
            const float esp = 0.25f, nx0 = -6.2f, nx1 = 6.2f;
            float z0 = FrentePoco - esp, z1 = FrentePoco;
            // A frente, com os vãos das portas.
            var pontos = new List<float> { nx0 };
            foreach (var c in Pocos) { pontos.Add(c - Porta / 2); pontos.Add(c + Porta / 2); }
            pontos.Add(nx1);
            for (var i = 0; i < pontos.Count; i += 2) Bloco(paredes, pontos[i], 0, z0, pontos[i + 1], PeDireito, z1);
            foreach (var c in Pocos) Bloco(paredes, c - Porta / 2, AltPorta, z0, c + Porta / 2, PeDireito, z1);
            // As laterais do núcleo e o meio entre os poços.
            Bloco(paredes, nx0 - esp, 0, z0, nx0, PeDireito, Prof);
            Bloco(paredes, nx1, 0, z0, nx1 + esp, PeDireito, Prof);
            Bloco(paredes, -0.1f, 0, z1, 0.1f, PeDireito, Prof);
            // O revestimento de granito em volta das portas e a faixa da cor do órgão.
            var moldura = new Malha();
            foreach (var c in Pocos)
            {
                Bloco(moldura, c - Porta / 2 - 0.25f, 0, z0 - 0.04f, c - Porta / 2, AltPorta + 0.25f, z0);
                Bloco(moldura, c + Porta / 2, 0, z0 - 0.04f, c + Porta / 2 + 0.25f, AltPorta + 0.25f, z0);
                Bloco(moldura, c - Porta / 2, AltPorta, z0 - 0.04f, c + Porta / 2, AltPorta + 0.25f, z0);
                // O botão de chamar, ao lado da porta.
                Bloco(moldura, c + Porta / 2 + 0.4f, 1.1f, z0 - 0.05f, c + Porta / 2 + 0.55f, 1.3f, z0);
            }
            Peca(t, "Moldura dos elevadores", moldura, matInox, false);
            var faixa = new Malha();
            Bloco(faixa, nx0, 2.85f, z0 - 0.03f, nx1, 3.55f, z0);
            Peca(t, "Faixa do órgão", faixa, acento, false);
            var o = Andares[k];
            // O texto 8 cm à frente da faixa: mais perto, no navegador, ele briga com a faixa pela profundidade.
            var frente = z0 - 0.11f;
            Texto(t, k == 0 ? "CENTRO ADMINISTRATIVO" : $"{k}º ANDAR  ·  {o.nome.ToUpperInvariant()}", new Vector3(0, 3.2f, frente), 0, 0.3f, Color.white);
            foreach (var c in Pocos) Texto(t, "ELEVADOR", new Vector3(c, AltPorta + 0.12f, frente - 0.01f), 0, 0.09f, new Color(0.15f, 0.15f, 0.15f));
        }

        // ------------------------------------------------------------ o saguão

        void Saguao(Transform t, Material acento)
        {
            // O balcão da recepção: um arco de granito com a frente de madeira, de frente para a entrada.
            var c = new Vector3(0, 0, 12f);
            var balcao = new Malha();
            var tampo = new Malha();
            balcao.Coroa(c, 2.6f, 3.1f, 0, 1.05f, Mathf.PI * 0.62f, Mathf.PI * 1.38f, 32);
            tampo.Coroa(c, 2.5f, 3.25f, 1.05f, 1.12f, Mathf.PI * 0.6f, Mathf.PI * 1.4f, 32);
            Peca(t, "Recepção (balcão)", balcao, matMadeira);
            Peca(t, "Recepção (tampo)", tampo, matGranito);
            balcaoRecepcao = raiz.TransformPoint(c + new Vector3(0, 0, -3.6f));
            Movel(t, "classic_laptop", c + new Vector3(0.6f, 1.12f, -2.5f), 180, false);
            Movel(t, "stationery_supplies", c + new Vector3(-0.8f, 1.12f, -2.6f), 0, false);
            Texto(t, "RECEPÇÃO", c + new Vector3(0, 0.62f, -3.13f), 0, 0.16f, new Color(0.95f, 0.9f, 0.75f));
            // A placa da prefeitura na parede de fundo, acima dos elevadores, e o diretório dos andares ao lado.
            var quadro = new Malha();
            Bloco(quadro, -14.7f, 0.5f, FrentePoco - 0.33f, -8.1f, 3.3f, FrentePoco - 0.25f);
            Peca(t, "Diretório", quadro, matPreto, false);
            var lista = "ANDARES\n";
            for (var k = Andares.Length - 1; k >= 1; k--) lista += $"{k,2}º  {Andares[k].nome}\n";
            lista += " T   Recepção";
            var paredeDiretorio = new Malha();
            Bloco(paredeDiretorio, -14.9f, 0, FrentePoco - 0.25f, -7.9f, PeDireito, FrentePoco);
            Peca(t, "Parede do diretório", paredeDiretorio, matParede);
            Texto(t, lista, new Vector3(-14.4f, 3.15f, FrentePoco - 0.36f), 0, 0.1f, Color.white, TextAnchor.UpperLeft);
            // A espera: sofás, mesinhas e plantas dos dois lados.
            foreach (var s in new[] { -1f, 1f })
            {
                var x = 11f * s;
                Movel(t, "sofa_03", new Vector3(x, 0, 9f), 90 * s);
                Movel(t, "sofa_03", new Vector3(x + 2.6f * s, 0, 12.5f), 180);
                Movel(t, "sofa_02", new Vector3(x - 2.8f * s, 0, 12.5f), 180);
                Movel(t, "modern_coffee_table_01", new Vector3(x - 1f * s, 0, 10.5f), 0);
                Movel(t, "potted_plant_02", new Vector3(18.5f * s, 0, 1.5f), 0);
                Movel(t, "potted_plant_02", new Vector3(18.5f * s, 0, 23.5f), 0);
                Movel(t, "potted_plant_04", new Vector3(7f * s, 0, 23.8f), 0);
            }
            Movel(t, "wall_clock", new Vector3(8.6f, 2.6f, FrentePoco - 0.27f), 180, false);
            Movel(t, "WetFloorSign_01", new Vector3(-3.5f, 0, 4f), 20, false);
            Movel(t, "fire_alarm", new Vector3(19.7f, 1.4f, 15f), -90, false);
            // O tapete da entrada e o letreiro em cima da porta.
            var tapete = new Malha();
            Bloco(tapete, -3f, 0, 0.3f, 3f, 0.015f, 3.3f);
            Peca(t, "Tapete", tapete, acento, false);
            Texto(t, "PREFEITURA DE PITTSBURG", new Vector3(0, 3.6f, 0.35f), 180, 0.22f, new Color(0.1f, 0.2f, 0.4f));
        }

        // ------------------------------------------------------------ um andar de atendimento

        void Escritorio(Transform t, int k, Orgao o, Material acento)
        {
            // O painel de senhas pendurado no forro, entre a espera e os guichês, de frente para quem espera.
            var painelM = new Malha();
            Bloco(painelM, -1.6f, 2.55f, 9.95f, 1.6f, 3.25f, 10.05f);
            Peca(t, "Painel de senhas", painelM, matTela, false);
            var senha = Texto(t, $"SENHA {k}{(k * 7) % 10}{(k * 3) % 10}   GUICHÊ {1 + k % Guiches}", new Vector3(0, 2.9f, 10.08f), 0, 0.09f, new Color(1f, 0.35f, 0.2f));
            senha.transform.localRotation = Quaternion.Euler(0, 180, 0);
            // A espera: fileiras de sofás de frente para os guichês, com o corredor no meio.
            foreach (var x in new[] { -13f, -7.5f, 7.5f, 13f })
                foreach (var z in new[] { 12.5f, 15.5f })
                    Movel(t, z > 14 ? "sofa_03" : "sofa_02", new Vector3(x, 0, z), 180);
            Movel(t, "potted_plant_02", new Vector3(-18.5f, 0, 23.5f), 0);
            Movel(t, "potted_plant_02", new Vector3(18.5f, 0, 23.5f), 0);
            Movel(t, "WetFloorSign_01", new Vector3(4.2f, 0, 20f), -30, false);
            // Os guichês: a mesa do atendente (que olha para a espera), a cadeira dele e a do cidadão, o computador, as
            // divisórias de vidro e o número em cima.
            var divisorias = new Malha();
            var molduras = new Malha();
            var placas = new Malha();
            for (var g = 0; g < Guiches; g++)
            {
                var x = ((Guiches - 1) / 2f - g) * 7f; // o guichê 1 à esquerda de quem espera (olhando para −z)
                Movel(t, "metal_office_desk", new Vector3(x, 0, 6.6f), 0);
                Movel(t, "modern_arm_chair_01", new Vector3(x, 0, 5.4f), 0);
                Movel(t, "modern_arm_chair_01", new Vector3(x, 0, 8.1f), 180);
                Movel(t, "classic_laptop", new Vector3(x - 0.3f, 0.76f, 6.5f), 180, false);
                Movel(t, g % 2 == 0 ? "binder_notebook" : "clipboard", new Vector3(x + 0.55f, 0.76f, 6.6f), 30, false);
                foreach (var s in new[] { -1f, 1f })
                {
                    var xd = x + 3.5f * s;
                    if (Mathf.Abs(xd) > Larg / 2 - 0.5f) continue;
                    Bloco(divisorias, xd - 0.02f, 0.85f, 4.6f, xd + 0.02f, 2.1f, 8.6f);
                    Bloco(molduras, xd - 0.05f, 0, 4.6f, xd + 0.05f, 0.85f, 8.6f);
                    Bloco(molduras, xd - 0.04f, 2.1f, 4.6f, xd + 0.04f, 2.16f, 8.6f);
                }
                // A placa do guichê, pendurada em cima da mesa.
                Bloco(placas, x - 0.75f, 2.35f, 6.58f, x + 0.75f, 2.75f, 6.62f);
                Texto(t, $"GUICHÊ {g + 1}", new Vector3(x, 2.55f, 6.65f), 180, 0.13f, Color.white);
                var nome = Nomes[(k * Guiches + g) % Nomes.Length];
                lugares.Add((k, g + 1, raiz.TransformPoint(new Vector3(x, k * PeDireito, 8.1f)), nome));
            }
            Peca(t, "Divisórias de vidro", divisorias, matVidro);
            Peca(t, "Divisórias (base)", molduras, matMetal);
            Peca(t, "Placas dos guichês", placas, acento, false);
            // O fundo: armários, estantes, plantas, o relógio, quadros e o alarme de incêndio.
            for (var x = -18f; x <= 18f; x += 3f)
            {
                var qual = Mathf.Abs(Mathf.RoundToInt(x / 3f)) % 3;
                if (qual == 0) Movel(t, "drawer_cabinet", new Vector3(x, 0, 0.55f), 0);
                else if (qual == 1) Movel(t, "modern_wooden_cabinet", new Vector3(x, 0, 0.55f), 0);
                else Movel(t, "Shelf_01", new Vector3(x, 1.4f, 0.4f), 0, false);
            }
            Movel(t, "wall_clock", new Vector3(0, 3.0f, 0.28f), 0, false);
            Movel(t, "hanging_picture_frame_01", new Vector3(-9f, 2f, 0.28f), 0, false);
            Movel(t, "hanging_picture_frame_01", new Vector3(9f, 2f, 0.28f), 0, false);
            Movel(t, "fire_alarm", new Vector3(19.7f, 1.4f, 15f), -90, false);
            Movel(t, "potted_plant_04", new Vector3(-19f, 0, 3f), 0);
            Movel(t, "potted_plant_04", new Vector3(19f, 0, 3f), 0);
            // A faixa da cor do órgão nas paredes da espera e a placa na parede do fundo.
            var faixa = new Malha();
            Bloco(faixa, -Larg / 2 + 0.25f, 0.9f, 0.25f, Larg / 2 - 0.25f, 1.05f, 0.3f);
            Peca(t, "Faixa", faixa, acento, false);
            Texto(t, $"{o.nome.ToUpperInvariant()}\n{o.sigla}", new Vector3(0, 3.55f, 0.32f), 180, 0.2f, o.cor);
        }

        // ------------------------------------------------------------ os atendentes

        GLTFast.GltfImport boneco;
        bool carregando;

        /// <summary>Os atendentes do andar (na primeira visita): sentados nos guichês; no térreo, a recepcionista em pé.</summary>
        IEnumerator PorGente(int k)
        {
            if (comGente.Contains(k)) yield break;
            comGente.Add(k);
            while (carregando) yield return null;
            if (boneco == null)
            {
                carregando = true;
                var url = System.IO.Path.Combine(Application.streamingAssetsPath, avatarGlb);
                var g = new GLTFast.GltfImport();
                var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
                while (!tarefa.IsCompleted) yield return null;
                carregando = false;
                if (!tarefa.Result) { Debug.LogWarning("[Prédio] o boneco dos atendentes não carregou"); yield break; }
                boneco = g;
            }
            var andar = andares[k].transform;
            var cor = Andares[k].cor;
            if (k == 0)
            {
                yield return Pessoa(andar, new Vector3(0, 0, 13.6f), 180, "Idle_Talking_Loop", cor);
                yield break;
            }
            for (var g = 0; g < Guiches; g++)
            {
                var x = ((Guiches - 1) / 2f - g) * 7f; // o guichê 1 à esquerda de quem espera (olhando para −z)
                yield return Pessoa(andar, new Vector3(x, 0.02f, 5.25f), 0, "Sitting_Idle_Loop", cor);
            }
        }

        IEnumerator Pessoa(Transform pai, Vector3 p, float rumo, string clipe, Color cor)
        {
            var go = new GameObject("Atendente");
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, rumo, 0);
            var inst = boneco.InstantiateMainSceneAsync(go.transform);
            while (!inst.IsCompleted) yield return null;
            // O uniforme: o boneco na cor do órgão (o avatar do jogador fica laranja), com o crachá branco no peito.
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                foreach (var m in r.materials)
                {
                    var c = Color.Lerp(cor, Color.black, 0.25f);
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", c);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                }
            var cracha = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(cracha.GetComponent<Collider>());
            cracha.transform.SetParent(go.transform, false);
            cracha.transform.localScale = new Vector3(0.08f, 0.1f, 0.01f);
            cracha.transform.localPosition = clipe.StartsWith("Sitting") ? new Vector3(0.08f, 1.05f, 0.2f) : new Vector3(0.08f, 1.38f, 0.12f);
            cracha.GetComponent<MeshRenderer>().sharedMaterial = matLuz;
            var anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(go.GetComponentInChildren<Animation>());
            if (anim != null && anim[clipe] != null)
            {
                anim[clipe].wrapMode = WrapMode.Loop;
                anim.Play(clipe);
            }
        }

        // ------------------------------------------------------------ os elevadores

        class Elevador
        {
            public Transform cabine;
            public Transform[] portasCabine;
            public List<Transform[]> portasAndar = new List<Transform[]>();
            public float x;
            public float y; // a altura da cabine (local)
            public int andar, destino = -1;
            public float abertura; // 0 fechada, 1 aberta
            public bool abrir;
            public float aberta; // tempo com a porta aberta
        }

        readonly List<Elevador> elevadores = new List<Elevador>();

        void Elevadores()
        {
            foreach (var x in Pocos)
            {
                var e = new Elevador { x = x };
                // A cabine: o piso, as três paredes de inox, o teto com a luz e as duas folhas da porta.
                var cab = new GameObject("Cabine do elevador").transform;
                cab.SetParent(raiz, false);
                cab.localPosition = new Vector3(x, 0, FrentePoco + 0.15f + Cabine / 2);
                var corpo = new Malha();
                float h = Cabine / 2;
                Bloco(corpo, -h, -0.15f, -h, h, 0, h);
                Bloco(corpo, -h, 0, h - 0.06f, h, 2.6f, h);
                Bloco(corpo, -h, 0, -h, -h + 0.06f, 2.6f, h);
                Bloco(corpo, h - 0.06f, 0, -h, h, 2.6f, h);
                Bloco(corpo, -h, 2.6f, -h, h, 2.7f, h);
                // A frente da cabine, com o vão da porta.
                Bloco(corpo, -h, 0, -h, -Porta / 2, 2.6f, -h + 0.06f);
                Bloco(corpo, Porta / 2, 0, -h, h, 2.6f, -h + 0.06f);
                Bloco(corpo, -Porta / 2, AltPorta, -h, Porta / 2, 2.6f, -h + 0.06f);
                Peca(cab, "Cabine", corpo, matInox);
                var teto = new Malha();
                Bloco(teto, -0.8f, 2.55f, -0.8f, 0.8f, 2.6f, 0.8f);
                Peca(cab, "Luz da cabine", teto, matLuz, false);
                var corrimao = new Malha();
                corrimao.Cilindro(new Vector3(-h + 0.12f, 0.95f, -0.9f), new Vector3(-h + 0.12f, 0.95f, 0.9f), 0.025f, 8);
                corrimao.Cilindro(new Vector3(h - 0.12f, 0.95f, -0.9f), new Vector3(h - 0.12f, 0.95f, 0.9f), 0.025f, 8);
                corrimao.Cilindro(new Vector3(-0.9f, 0.95f, h - 0.12f), new Vector3(0.9f, 0.95f, h - 0.12f), 0.025f, 8);
                Peca(cab, "Corrimão", corrimao, matMetal, false);
                var luz = new GameObject("Luz").AddComponent<Light>();
                luz.transform.SetParent(cab, false);
                luz.transform.localPosition = new Vector3(0, 2.3f, 0);
                luz.type = LightType.Point;
                luz.range = 4f;
                luz.intensity = 1.5f;
                luz.shadows = LightShadows.None;
                e.portasCabine = Folhas(cab, new Vector3(0, 0, -h + 0.1f));
                e.cabine = cab;
                // As portas de cada andar, na frente do poço.
                for (var k = 0; k < Andares.Length; k++)
                    e.portasAndar.Add(Folhas(andares[k].transform, new Vector3(x, 0, FrentePoco - 0.12f)));
                elevadores.Add(e);
            }
        }

        /// <summary>As duas folhas de uma porta de elevador (inox), centradas em `c`.</summary>
        Transform[] Folhas(Transform pai, Vector3 c)
        {
            var folhas = new Transform[2];
            for (var s = 0; s < 2; s++)
            {
                var m = new Malha();
                Bloco(m, -Porta / 4, 0, -0.03f, Porta / 4, AltPorta, 0.03f);
                var go = Peca(pai, "Folha da porta", m, matInox);
                go.transform.localPosition = c + new Vector3((s == 0 ? -1 : 1) * Porta / 4, 0, 0);
                folhas[s] = go.transform;
            }
            return folhas;
        }

        static void Abrir(Transform[] folhas, float c, float t)
        {
            // Cada folha corre para o seu lado, até sair do vão.
            folhas[0].localPosition = new Vector3(c - Porta / 4 - t * Porta / 2, folhas[0].localPosition.y, folhas[0].localPosition.z);
            folhas[1].localPosition = new Vector3(c + Porta / 4 + t * Porta / 2, folhas[1].localPosition.y, folhas[1].localPosition.z);
        }

        /// <summary>O elevador na frente do avatar (até 2,5 m da porta, no hall), ou −1.</summary>
        int ElevadorPerto(Vector3 local)
        {
            for (var i = 0; i < elevadores.Count; i++)
                if (Mathf.Abs(local.x - elevadores[i].x) < 1.8f && local.z > FrentePoco - 3f && local.z < FrentePoco) return i;
            return -1;
        }

        /// <summary>O elevador com o avatar dentro, ou −1.</summary>
        int ElevadorDentro(Vector3 local)
        {
            for (var i = 0; i < elevadores.Count; i++)
            {
                var c = elevadores[i].cabine.localPosition;
                if (Mathf.Abs(local.x - c.x) < Cabine / 2 && Mathf.Abs(local.z - c.z) < Cabine / 2 && Mathf.Abs(local.y - c.y) < 1.5f) return i;
            }
            return -1;
        }

        void Chamar(Elevador e, int andar)
        {
            if (e.destino >= 0) return;
            if (Mathf.Abs(e.y - andar * PeDireito) < 0.01f) { e.abrir = true; e.aberta = 0; return; }
            e.abrir = false;
            e.destino = andar;
        }

        void Mover(Elevador e, Jogador jogador, bool levando)
        {
            // Primeiro fecha (as portas andam antes: sem isso, a cabine esperava uma porta que nunca fechava); depois anda;
            // chegando, abre.
            if (e.destino >= 0) e.abrir = false;
            Portas(e, levando);
            if (e.destino >= 0 && e.abertura <= 0.001f)
            {
                var alvo = e.destino * PeDireito;
                var antes = e.y;
                e.y = Mathf.MoveTowards(e.y, alvo, 2.5f * Time.deltaTime);
                e.cabine.localPosition = new Vector3(e.cabine.localPosition.x, e.y, e.cabine.localPosition.z);
                if (levando)
                {
                    // O avatar vai junto (o CharacterController não é empurrado pelo piso que sobe).
                    var cc = jogador.GetComponent<CharacterController>();
                    if (cc) cc.enabled = false;
                    jogador.transform.position += Vector3.up * (e.y - antes);
                    if (cc) cc.enabled = true;
                }
                if (Mathf.Abs(e.y - alvo) < 0.001f)
                {
                    e.andar = e.destino;
                    e.destino = -1;
                    e.abrir = true;
                    e.aberta = 0;
                    if (levando) IrAoAndar(e.andar);
                }
                else e.andar = Mathf.RoundToInt(e.y / PeDireito);
            }
        }

        /// <summary>As portas: 1 s para abrir ou fechar; aberta, fecha sozinha depois de 8 s sem ninguém dentro.</summary>
        static void Portas(Elevador e, bool levando)
        {
            e.abertura = Mathf.MoveTowards(e.abertura, e.abrir ? 1 : 0, Time.deltaTime);
            if (e.abrir) { e.aberta += Time.deltaTime; if (e.aberta > 8f && !levando) e.abrir = false; }
            Abrir(e.portasCabine, 0, e.abertura);
            // A porta do andar acompanha a da cabine enquanto ela está parada nele; nos outros andares, fechada.
            for (var k = 0; k < e.portasAndar.Count; k++) Abrir(e.portasAndar[k], e.x, Mathf.Abs(e.y - k * PeDireito) < 0.01f ? e.abertura : 0);
        }

        /// <summary>O avatar está dentro de uma cabine que vai andar, anda ou ainda abre a porta: fica parado.</summary>
        public static bool Travado { get; private set; }

        /// <summary>Liga o andar `k` (e apaga os outros), pondo os atendentes na primeira visita.</summary>
        void IrAoAndar(int k)
        {
            AndarAtual = k;
            for (var i = 0; i < andares.Count; i++) andares[i].SetActive(i == k);
            StartCoroutine(PorGente(k));
        }

        // ------------------------------------------------------------ entrar, andar, sair

        string aviso;
        Action acao;
        Rect painel;
        int elevadorDoPainel = -1;
        (int andar, int guiche, string atendente)? atendimento;
        string resultado;

        void Update()
        {
            aviso = null;
            acao = null;
            var jogador = streetView ? streetView.jogador : null;
            if (!raiz || !jogador || !cidade) return;
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0;
            if (Dentro && !streetView.Ativo)
            {
                // Voltou para o mapa (Esc) de dentro do prédio: o prédio apaga.
                Sair(false);
                return;
            }
            if (!Dentro)
            {
                if (streetView.Ativo && cidade.PredioCivico && cidade.CivicoInfo?.modelo?.tamanho_m != null && !StreetViewCidade.AlvoExtra)
                {
                    var l = cidade.PredioCivico.InverseTransformPoint(jogador.transform.position);
                    var t = cidade.CivicoInfo.modelo.tamanho_m;
                    if (Mathf.Abs(l.x) < t[0] / 2 + 8 && Mathf.Abs(l.z) < t[2] / 2 + 8)
                    {
                        aviso = "Entrar no Centro Administrativo";
                        acao = Entrar;
                    }
                }
            }
            else
            {
                var local = raiz.InverseTransformPoint(jogador.transform.position);
                var dentroDe = ElevadorDentro(local);
                for (var i = 0; i < elevadores.Count; i++) Mover(elevadores[i], jogador, i == dentroDe);
                // Dentro da cabine, parado da porta fechando até ela abrir de novo no andar pedido.
                Travado = dentroDe >= 0 && (elevadores[dentroDe].destino >= 0 || elevadores[dentroDe].abertura < 0.98f);
                if (Travado) jogador.destino = null;
                if (dentroDe >= 0)
                {
                    // Dentro da cabine: o painel dos andares.
                    elevadorDoPainel = dentroDe;
                }
                else
                {
                    elevadorDoPainel = -1;
                    var perto = ElevadorPerto(local);
                    if (perto >= 0 && elevadores[perto].abertura < 0.5f)
                    {
                        aviso = "Chamar o elevador";
                        var el = elevadores[perto];
                        acao = () => Chamar(el, AndarAtual);
                    }
                    else if (AndarAtual == 0 && local.z < 3f && Mathf.Abs(local.x) < 4f)
                    {
                        aviso = "Sair para a rua";
                        acao = () => Sair(true);
                    }
                    else if (AndarAtual == 0 && Vector3.Distance(jogador.transform.position, balcaoRecepcao) < 2.2f)
                    {
                        aviso = "Falar com a recepção";
                        acao = () => { atendimento = (0, 0, "Recepção"); resultado = null; };
                    }
                    else
                        foreach (var lg in lugares)
                            if (lg.andar == AndarAtual && Vector3.Distance(jogador.transform.position, lg.cadeira) < 1.8f)
                            {
                                aviso = $"Ser atendido no guichê {lg.guiche} ({lg.atendente})";
                                var esse = lg;
                                acao = () => { atendimento = (esse.andar, esse.guiche, esse.atendente); resultado = null; };
                                break;
                            }
                }
                // Longe do guichê, o atendimento fecha.
                if (atendimento.HasValue && aviso == null && elevadorDoPainel < 0) atendimento = null;
            }
            PainelAberto = atendimento.HasValue;
            if (e && acao != null && !atendimento.HasValue) acao();
            if (atendimento.HasValue && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) atendimento = null;
        }

        void Entrar()
        {
            var jogador = streetView.jogador;
            posRua = jogador.transform.position;
            yawRua = streetView.yaw;
            Dentro = true;
            IrAoAndar(0);
            Teleportar(jogador, raiz.TransformPoint(new Vector3(0, 0.05f, 2f)));
            // Olhando para dentro (para os elevadores), com a câmera perto (é um lugar fechado).
            streetView.yaw = raiz.eulerAngles.y;
            streetView.pitch = 10f;
            streetView.distancia = Mathf.Min(streetView.distancia, 3.2f);
            foreach (var el in elevadores)
            {
                el.y = 0;
                el.andar = 0;
                el.destino = -1;
                el.cabine.localPosition = new Vector3(el.cabine.localPosition.x, 0, el.cabine.localPosition.z);
            }
        }

        void Sair(bool paraRua)
        {
            Dentro = false;
            Travado = false;
            atendimento = null;
            PainelAberto = false;
            foreach (var a in andares) a.SetActive(false);
            if (paraRua)
            {
                Teleportar(streetView.jogador, posRua);
                streetView.yaw = yawRua + 180f;
            }
        }

        static void Teleportar(Jogador jogador, Vector3 p)
        {
            var cc = jogador.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            jogador.transform.position = p;
            jogador.destino = null;
            if (cc) cc.enabled = true;
        }

        // ------------------------------------------------------------ a tela

        GUIStyle sCartao, sBotao, sBotaoCor, sTitulo, sTexto, sAviso, sTecla;
        float esc;

        void Estilos()
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCartao != null && Mathf.Approximately(sTitulo.fontSize, Mathf.RoundToInt(17 * esc))) return;
            sCartao = VisualCelular.Fatia(16, new Color(0.07f, 0.09f, 0.13f, 0.94f));
            sCartao.padding = new RectOffset(Mathf.RoundToInt(16 * esc), Mathf.RoundToInt(16 * esc), Mathf.RoundToInt(14 * esc), Mathf.RoundToInt(14 * esc));
            sBotao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.1f));
            sBotao.normal.textColor = Color.white;
            sBotao.hover = new GUIStyleState { background = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.2f)).normal.background, textColor = Color.white };
            sBotao.fontSize = Mathf.RoundToInt(13 * esc);
            sBotao.alignment = TextAnchor.MiddleLeft;
            sBotao.padding = new RectOffset(Mathf.RoundToInt(12 * esc), 8, 0, 0);
            sBotao.border = new RectOffset(10, 10, 10, 10);
            sBotaoCor = new GUIStyle(sBotao) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            sTitulo = new GUIStyle { fontSize = Mathf.RoundToInt(17 * esc), fontStyle = FontStyle.Bold, normal = { textColor = Color.white }, wordWrap = true };
            sTexto = new GUIStyle { fontSize = Mathf.RoundToInt(13 * esc), normal = { textColor = new Color(0.82f, 0.86f, 0.92f) }, wordWrap = true };
            sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
            sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
            sAviso.fontSize = Mathf.RoundToInt(14 * esc);
            sAviso.fontStyle = FontStyle.Bold;
            sAviso.alignment = TextAnchor.MiddleCenter;
            sAviso.border = new RectOffset(18, 18, 18, 18);
            sTecla = new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(8, new Color(0.1f, 0.12f, 0.16f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(12 * esc), border = new RectOffset(8, 8, 8, 8) };
        }

        void OnGUI()
        {
            painel = default;
            if (!streetView || !streetView.Ativo) return;
            Estilos();
            GUI.depth = -5;
            if (Dentro)
            {
                // O andar onde o avatar está, no alto da tela.
                var o = Andares[AndarAtual];
                var topo = new Rect(Screen.width / 2f - 200 * esc, 70 * esc, 400 * esc, 30 * esc);
                GUI.Label(topo, AndarAtual == 0 ? "Térreo · Recepção" : $"{AndarAtual}º andar · {o.nome}", new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(15, new Color(o.cor.r, o.cor.g, o.cor.b, 0.92f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(13 * esc) });
            }
            if (elevadorDoPainel >= 0 && Dentro) PainelElevador(elevadores[elevadorDoPainel]);
            else if (atendimento.HasValue) PainelAtendimento();
            else if (aviso != null)
            {
                var w = (aviso.Length * 8.2f + 70) * esc;
                var r = new Rect(Screen.width / 2f - w / 2, Screen.height - 74 * esc, w, 38 * esc);
                painel = r;
                if (GUI.Button(r, "      " + aviso, sAviso)) acao?.Invoke();
                GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
            }
        }

        /// <summary>Manda a cabine (com o avatar dentro) ao andar `k`: o avatar vai para o meio da cabine, de frente para a porta.</summary>
        void Ir(Elevador e, int k)
        {
            var j = streetView.jogador;
            Teleportar(j, e.cabine.position + Vector3.up * 0.05f);
            j.transform.rotation = Quaternion.LookRotation(-raiz.forward);
            streetView.yaw = raiz.eulerAngles.y + 180f;
            e.destino = k;
            Travado = true;
        }

        void PainelElevador(Elevador e)
        {
            var w = 330 * esc;
            var linha = 30 * esc;
            var h = (70 + Andares.Length * 33) * esc;
            var r = new Rect(Screen.width - w - 20 * esc, Mathf.Max(80 * esc, (Screen.height - h) / 2), w, h);
            painel = r;
            GUILayout.BeginArea(r, sCartao);
            var andarCabine = Mathf.RoundToInt(e.y / PeDireito);
            GUILayout.Label(e.destino >= 0 ? $"{(e.destino > andarCabine ? "Subindo" : "Descendo")}: {(andarCabine == 0 ? "T" : andarCabine + "º")} para {(e.destino == 0 ? "T" : e.destino + "º")}" : "Elevador · escolha o andar", sTitulo);
            GUILayout.Space(8 * esc);
            for (var k = Andares.Length - 1; k >= 0; k--)
            {
                var o = Andares[k];
                var aqui = k == andarCabine && e.destino < 0;
                var antes = GUI.backgroundColor;
                if (aqui) GUI.backgroundColor = o.cor;
                if (GUILayout.Button($"{(k == 0 ? "T " : k.ToString().PadLeft(2) + "º")}   {o.nome}", sBotao, GUILayout.Height(linha)) && e.destino < 0 && !aqui) Ir(e, k);
                GUI.backgroundColor = antes;
                GUILayout.Space(3 * esc);
            }
            GUILayout.EndArea();
        }

        void PainelAtendimento()
        {
            var (k, guiche, atendente) = atendimento.Value;
            var o = Andares[k];
            var w = 380 * esc;
            // Com horário marcado para este órgão hoje, o guichê atende na hora (o cartão do agendamento vem primeiro).
            var marcado = k > 0 && resultado == null ? ServicosPrefeitura.DeHoje(k) : null;
            var h = (resultado == null ? 150 + o.servicos.Length * 40 + (marcado != null ? 96 : 0) : 250) * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - h - 24 * esc, w, h);
            painel = r;
            GUILayout.BeginArea(r, sCartao);
            GUILayout.Label(k == 0 ? "Recepção do Centro Administrativo" : $"{o.nome} · guichê {guiche}", sTitulo);
            GUILayout.Label(k == 0 ? "Bom dia! Em que posso ajudar?" : $"{atendente}: bom dia! Qual serviço o senhor procura?", sTexto);
            GUILayout.Space(10 * esc);
            if (resultado == null)
            {
                if (marcado != null)
                {
                    GUILayout.Label($"Você tem horário marcado às {ServicosPrefeitura.Local(marcado.quando):HH:mm}: {marcado.servico} (código {marcado.codigo}).", sTexto);
                    GUILayout.Space(4 * esc);
                    if (GUILayout.Button("Ser atendido agora (agendado)", sBotaoCor, GUILayout.Height(34 * esc)))
                    {
                        var pa = ServicosPrefeitura.Atender(marcado, guiche, atendente);
                        resultado = $"Pronto: atendimento agendado concluído.\nProtocolo nº {pa.numero}.\nAcompanhe o andamento no app da Prefeitura, no celular.";
                    }
                    GUILayout.Space(10 * esc);
                    GUILayout.Label("Ou outro serviço:", sTexto);
                }
                foreach (var s in o.servicos)
                    if (GUILayout.Button(s, sBotao, GUILayout.Height(34 * esc)))
                        resultado = k == 0 && s.StartsWith("Informações")
                            ? "Os órgãos ficam um por andar: é só pegar o elevador ao fundo e escolher o andar no painel. A lista está no diretório, ao lado dos elevadores. Pelo app da Prefeitura, no celular, dá para marcar o atendimento e acompanhar os pedidos."
                            : $"Pronto: \"{s}\" registrado.\nProtocolo nº {ServicosPrefeitura.Registrar(k, s, guiche, atendente).numero}.\nAcompanhe o andamento no app da Prefeitura, no celular.";
            }
            else
            {
                GUILayout.Label(resultado, sTexto);
                GUILayout.Space(10 * esc);
                if (GUILayout.Button("Outro serviço", sBotaoCor, GUILayout.Height(32 * esc))) resultado = null;
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Encerrar o atendimento (Esc)", sBotaoCor, GUILayout.Height(32 * esc))) atendimento = null;
            GUILayout.EndArea();
        }
    }
}
