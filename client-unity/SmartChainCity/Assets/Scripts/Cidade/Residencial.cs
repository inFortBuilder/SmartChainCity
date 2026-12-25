// O Residencial e Hotel da cidade no street view, ao lado da agência do New Bank: o prédio (feito em código: quatro
// andares, o térreo de vidro, a marquise e a placa com a casa do app Casa) e o interior, longe da cidade como o salão do
// banco. A porta abre na mesma cena da agência (o avatar anda, empurra o vidro, passa e aparece na recepção). Dentro:
// - a recepção: a atendente mostra a sua moradia e leva ao app Casa (aluguel da Prefeitura, hotel nos níveis 1 a 3);
// - o quarto, atrás da porta do corredor, só para quem tem aluguel ou hotel da cidade em curso: a cama (dormir 8 h ou
//   cochilar 4 h), o banheiro (banho, ducha, dentes, mãos) e a mesa (a refeição incluída no hotel).
// As regras e os valores são os do game-core (Moradia.cs); o prédio só leva até eles.
//
// PREMISSAS: o terreno a 40 m da agência, na mesma calçada (frente alinhada à do banco); o prédio de 18 x 16 m e 14 m de
// altura; a porta abre a até 12 m (como a do banco); o lugar de uso a até 1,4 m. Um quarto só para todos os hóspedes (o
// servidor não numera os quartos).
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SmartChainCity.Cidade
{
    public class Residencial : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public StreetViewCidade streetView;
        public Celular celular;
        public Material materialBase;
        public Material materialTexto;
        public string avatarGlb = "Avatar/avatar-man.glb";

        /// <summary>O centro do terreno e o ponto da rua em frente à porta (coordenadas do mapa web).</summary>
        public static readonly Vector2 CentroWeb = new Vector2(-181.14f, 5266.01f), FrenteWeb = new Vector2(-184.62f, 5283.67f);
        /// <summary>O interior fica aqui (longe da cidade, do Centro Administrativo e do salão do banco).</summary>
        public static readonly Vector3 Origem = new Vector3(0f, CidadePittsburg.AlturaRuas + 0.02f, 270000f);
        const float MeioX = 9f, MeioZ = 8f, Altura = 14f;

        public static bool Dentro { get; private set; }
        public static bool PainelAberto { get; private set; }

        static readonly Color Laranja = new Color(0.92f, 0.35f, 0.05f), Creme = new Color(0.93f, 0.89f, 0.82f), Escuro = new Color(0.12f, 0.1f, 0.09f);

        Transform predio, raiz, porta, folhaEsq, folhaDir, portaQuarto;
        GameObject interiorGo;
        Font fonte;
        Material matTexto;
        Coroutine cena;
        bool emCena, indoPara;
        float escuro;
        string legenda; // o texto no meio da tela escura (o sono)
        Vector3 posRua;

        enum Tipo { Recepcao, Quarto, Corredor, Cama, Banheiro, Mesa }

        struct Lugar
        {
            public Tipo tipo;
            public Vector3 cliente; // local do interior
        }

        readonly List<Lugar> lugares = new List<Lugar>();
        Moradia M => celular ? celular.Moradia : null;

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            matTexto = materialTexto ? new Material(materialTexto) : new Material(fonte.material);
            matTexto.mainTexture = fonte.material.mainTexture;
            Predio();
            Interior();
            var arvore = RuaViva.SemArvore;
            RuaViva.SemArvore = (x, z) => (arvore != null && arvore(x, z)) || (new Vector2(x, z) - FrenteWeb).sqrMagnitude < 13f * 13f;
            var antes = CameraMapa.PainelEm;
            CameraMapa.PainelEm = tela => (antes != null && antes(tela)) || (painel.width > 0 && painel.Contains(new Vector2(tela.x, Screen.height - tela.y)));
            var teclado = Jogador.TecladoOcupado;
            Jogador.TecladoOcupado = () => (teclado != null && teclado()) || PainelAberto;
            Debug.Log($"[Moradia] Residencial e Hotel em {predio.position}, {lugares.Count} lugares de uso");
        }

        // ------------------------------------------------------------ peças

        readonly Dictionary<string, Material> cores = new Dictionary<string, Material>();

        Material Cor(string nome, Color cor, float suave = 0.2f, float metal = 0f, Color? brilho = null)
        {
            if (cores.TryGetValue(nome, out var pronto)) return pronto;
            var m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suave);
            m.SetFloat("_Metallic", metal);
            if (brilho.HasValue)
            {
                m.SetColor("_EmissionColor", brilho.Value);
                m.EnableKeyword("_EMISSION");
            }
            cores[nome] = m;
            return m;
        }

        static GameObject Caixa(Transform pai, string nome, Vector3 centro, Vector3 tamanho, Material m, bool colisor = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = nome;
            if (!colisor) Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(pai, false);
            go.transform.localPosition = centro;
            go.transform.localScale = tamanho;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>Uma caixa de canto a canto (mín. e máx. locais): as paredes e os móveis ficam mais fáceis de ler.</summary>
        static GameObject Bloco(Transform pai, string nome, Vector3 min, Vector3 max, Material m, bool colisor = true) =>
            Caixa(pai, nome, (min + max) / 2f, max - min, m, colisor);

        TextMesh Texto(Transform pai, string s, Vector3 p, float altura, Color cor)
        {
            var go = new GameObject("Texto: " + s);
            go.transform.SetParent(pai, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 96;
            t.characterSize = altura / 9.6f * 1.4f;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.fontStyle = FontStyle.Bold;
            t.color = cor;
            t.text = s;
            go.GetComponent<MeshRenderer>().sharedMaterial = matTexto;
            return t;
        }

        /// <summary>A placa: o painel laranja, a casa do app Casa e o nome em branco. Frente para +z.</summary>
        void Placa(Transform pai, Vector3 p, float largura, float altura, string nome, string subtitulo)
        {
            var placa = new GameObject("Placa " + nome).transform;
            placa.SetParent(pai, false);
            placa.localPosition = p;
            Caixa(placa, "Painel", Vector3.zero, new Vector3(largura, altura, 0.2f), Cor("PlacaLaranja", Laranja, 0.5f), false);
            var logo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(logo.GetComponent<Collider>());
            logo.name = "Logo";
            logo.transform.SetParent(placa, false);
            var lado = altura * 0.78f;
            logo.transform.localPosition = new Vector3(largura / 2 - lado / 2 - altura * 0.12f, 0, 0.105f);
            logo.transform.localRotation = Quaternion.Euler(0, 180, 0);
            logo.transform.localScale = new Vector3(lado, lado, 1);
            var ml = new Material(materialBase ? materialBase : new Material(Shader.Find("Universal Render Pipeline/Lit"))) { name = "LogoCasa" };
            var icone = VisualCelular.Icone("moradia");
            ml.SetColor("_BaseColor", Color.white);
            ml.SetTexture("_BaseMap", icone);
            ml.mainTexture = icone;
            ml.SetFloat("_AlphaClip", 1);
            ml.SetFloat("_Cutoff", 0.5f);
            ml.EnableKeyword("_ALPHATEST_ON");
            ml.SetTexture("_EmissionMap", icone);
            ml.SetColor("_EmissionColor", Color.white * 0.6f);
            ml.EnableKeyword("_EMISSION");
            logo.GetComponent<MeshRenderer>().sharedMaterial = ml;
            Texto(placa, nome, new Vector3(-lado / 2 - 0.1f, subtitulo == null ? 0 : altura * 0.12f, 0.11f), altura * (subtitulo == null ? 0.4f : 0.4f), Color.white);
            if (subtitulo != null) Texto(placa, subtitulo, new Vector3(-lado / 2 - 0.1f, -altura * 0.28f, 0.11f), altura * 0.17f, new Color(1f, 0.93f, 0.85f));
        }

        // ------------------------------------------------------------ o prédio

        void Predio()
        {
            var c = CidadePittsburg.ParaUnity(CentroWeb.x, 0, CentroWeb.y);
            var f = CidadePittsburg.ParaUnity(FrenteWeb.x, 0, FrenteWeb.y);
            var frente = new Vector3(f.x - c.x, 0, f.z - c.z).normalized;
            var y = CidadePittsburg.AlturaRuas;
            if (Physics.Raycast(new Vector3(c.x, 300f, c.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > -2 && hit.point.y < 6) y = hit.point.y;
            predio = new GameObject("Residencial e Hotel").transform;
            predio.SetParent(transform, false);
            predio.SetPositionAndRotation(new Vector3(c.x, y, c.z), Quaternion.LookRotation(frente));

            var reboco = Cor("ResReboco", Creme, 0.15f);
            var faixa = Cor("ResFaixa", new Color(0.55f, 0.5f, 0.45f), 0.2f);
            var vidro = Cor("ResVidro", new Color(0.1f, 0.15f, 0.2f), 0.95f, 0f, new Color(0.08f, 0.06f, 0.035f));
            // À noite (JanelasNoite) a recepção acende e, nos andares, uma parte dos quartos (sempre os mesmos).
            var vidroAceso = Cor("ResVidroAceso", new Color(0.1f, 0.15f, 0.2f), 0.95f, 0f, Color.black);
            JanelasNoite.Registrar(vidroAceso, new Color(1f, 0.7f, 0.38f) * 3.2f);
            var sorteio = new System.Random(5266);
            var caixilho = Cor("ResCaixilho", new Color(0.18f, 0.18f, 0.19f), 0.5f, 0.6f);
            // O corpo: o térreo (4 m) e três andares (3,3 m cada), com a faixa entre o térreo e o primeiro andar e a platibanda.
            Bloco(predio, "Corpo", new Vector3(-MeioX, 4f, -MeioZ), new Vector3(MeioX, Altura, MeioZ), reboco, false);
            Bloco(predio, "Base", new Vector3(-MeioX, 0f, -MeioZ), new Vector3(MeioX, 4f, MeioZ - 0.4f), Cor("ResBase", new Color(0.3f, 0.28f, 0.27f), 0.3f), false);
            Bloco(predio, "Faixa", new Vector3(-MeioX - 0.1f, 3.8f, -MeioZ - 0.1f), new Vector3(MeioX + 0.1f, 4.2f, MeioZ + 0.12f), faixa, false);
            Bloco(predio, "Platibanda", new Vector3(-MeioX - 0.1f, Altura, -MeioZ - 0.1f), new Vector3(MeioX + 0.1f, Altura + 0.5f, MeioZ + 0.1f), faixa, false);
            // O térreo de vidro na frente: a vitrine da recepção, com os montantes.
            Bloco(predio, "Vitrine", new Vector3(-MeioX + 0.4f, 0.3f, MeioZ - 0.32f), new Vector3(MeioX - 0.4f, 3.6f, MeioZ - 0.26f), vidroAceso, false);
            for (var x = -MeioX + 0.4f; x <= MeioX - 0.3f; x += 2.2f)
                if (Mathf.Abs(x) > 1.2f) Bloco(predio, "Montante", new Vector3(x - 0.05f, 0.3f, MeioZ - 0.3f), new Vector3(x + 0.05f, 3.6f, MeioZ - 0.2f), caixilho, false);
            // As janelas dos andares: na frente e nos lados, com o peitoril.
            for (var andar = 0; andar < 3; andar++)
            {
                var y0 = 4.2f + andar * 3.3f + 0.9f;
                for (var x = -MeioX + 1.6f; x < MeioX - 1f; x += 2.6f)
                {
                    Bloco(predio, "Janela", new Vector3(x - 0.7f, y0, MeioZ - 0.02f), new Vector3(x + 0.7f, y0 + 1.6f, MeioZ + 0.04f), sorteio.NextDouble() < 0.45 ? vidroAceso : vidro, false);
                    Bloco(predio, "Peitoril", new Vector3(x - 0.8f, y0 - 0.12f, MeioZ), new Vector3(x + 0.8f, y0, MeioZ + 0.16f), faixa, false);
                }
                foreach (var lado in new[] { -1f, 1f })
                    for (var z = -MeioZ + 2f; z < MeioZ - 1f; z += 3f)
                        Bloco(predio, "Janela", new Vector3(lado * MeioX - 0.04f, y0, z - 0.6f), new Vector3(lado * MeioX + 0.04f, y0 + 1.6f, z + 0.6f), sorteio.NextDouble() < 0.45 ? vidroAceso : vidro, false);
            }
            // A porta de vidro (duas folhas em dobradiças nas bordas) e o vão escuro atrás dela.
            Bloco(predio, "Vão da porta", new Vector3(-0.85f, 0f, MeioZ - 0.36f), new Vector3(0.85f, 2.5f, MeioZ - 0.34f), Cor("ResVao", new Color(0.035f, 0.03f, 0.026f), 0.1f), false);
            var folha = Cor("ResFolha", new Color(0.3f, 0.42f, 0.5f), 0.95f);
            folhaEsq = Folha("Folha esquerda", new Vector3(-0.82f, 0, MeioZ - 0.24f), 0.8f, folha, caixilho);
            folhaDir = Folha("Folha direita", new Vector3(0.82f, 0, MeioZ - 0.24f), -0.8f, folha, caixilho);
            // A marquise sobre a porta, a placa no alto e a placa de pé ao lado.
            Bloco(predio, "Marquise", new Vector3(-2.4f, 2.9f, MeioZ - 0.2f), new Vector3(2.4f, 3.1f, MeioZ + 1.6f), caixilho, false);
            Placa(predio, new Vector3(0, 4.9f, MeioZ + 0.3f), 12.5f, 1.5f, "RESIDENCIAL & HOTEL", null);
            Placa(predio, new Vector3(-4.6f, 2.55f, MeioZ + 0.05f), 3.6f, 0.8f, "Moradia", "Aluguel da Prefeitura · Hotel");
            // O corpo segura o avatar; a porta é o alvo do clique.
            var corpo = new GameObject("Colisor").AddComponent<BoxCollider>();
            corpo.transform.SetParent(predio, false);
            corpo.center = new Vector3(0, Altura / 2, -0.2f);
            corpo.size = new Vector3(2 * MeioX, Altura, 2 * MeioZ - 0.4f);
            var p = new GameObject("PortaResidencial");
            p.transform.SetParent(predio, false);
            p.transform.localPosition = new Vector3(0, 1.3f, MeioZ + 0.1f);
            p.AddComponent<BoxCollider>().size = new Vector3(2.2f, 2.6f, 0.5f);
            porta = p.transform;
        }

        /// <summary>Uma folha da porta: a dobradiça em `local` e o vidro com o caixilho para o lado `largura` (negativa: para a esquerda).</summary>
        Transform Folha(string nome, Vector3 local, float largura, Material vidro, Material caixilho)
        {
            var h = new GameObject("Dobradiça " + nome).transform;
            h.SetParent(predio, false);
            h.localPosition = local;
            var meio = new Vector3(largura / 2f, 1.25f, 0);
            Caixa(h, nome, meio, new Vector3(Mathf.Abs(largura), 2.5f, 0.05f), vidro, false);
            Caixa(h, "Caixilho", meio + new Vector3(0, 1.22f, 0), new Vector3(Mathf.Abs(largura), 0.06f, 0.07f), caixilho, false);
            Caixa(h, "Caixilho", meio + new Vector3(0, -1.22f, 0), new Vector3(Mathf.Abs(largura), 0.06f, 0.07f), caixilho, false);
            Caixa(h, "Puxador", new Vector3(largura * 0.88f, 1.1f, 0.06f), new Vector3(0.03f, 0.6f, 0.03f), caixilho, false);
            return h;
        }

        // ------------------------------------------------------------ o interior

        void Interior()
        {
            raiz = new GameObject("Residencial (por dentro)").transform;
            raiz.SetParent(transform, false);
            raiz.position = Origem;
            interiorGo = new GameObject("Interior");
            interiorGo.transform.SetParent(raiz, false);
            var t = interiorGo.transform;

            var piso = Cor("ResPiso", new Color(0.62f, 0.56f, 0.5f), 0.45f);
            var parede = Cor("ResParede", new Color(0.92f, 0.9f, 0.85f), 0.1f);
            var madeira = Cor("ResMadeira", new Color(0.45f, 0.3f, 0.2f), 0.35f);
            var clara = Cor("ResMadeiraClara", new Color(0.72f, 0.6f, 0.45f), 0.35f);
            var tecido = Cor("ResTecido", new Color(0.24f, 0.36f, 0.5f), 0.1f);
            var lencol = Cor("ResLencol", new Color(0.95f, 0.95f, 0.93f), 0.15f);
            var louca = Cor("ResLouca", Color.white, 0.8f);
            var metal = Cor("ResMetal", new Color(0.7f, 0.72f, 0.75f), 0.8f, 0.9f);
            var azulejo = Cor("ResAzulejo", new Color(0.78f, 0.86f, 0.88f), 0.7f);
            var vidroBox = Cor("ResVidroBox", new Color(0.7f, 0.85f, 0.9f), 0.95f);
            var laranja = Cor("ResLaranja", Laranja, 0.4f);
            var verde = Cor("ResPlanta", new Color(0.2f, 0.45f, 0.22f), 0.2f);
            const float pe = 3.2f; // o pé-direito

            // O piso, o forro e as paredes de fora: a recepção (z 0 a 8) e o quarto (z 8 a 15), de x −5 a 5. Uma peça por
            // cômodo: o URP acende poucas luzes por peça, e uma peça comprida ficaria com as luzes do outro cômodo.
            foreach (var (z0, z1, nome) in new[] { (-0.2f, 8f, "recepção"), (8f, 15.2f, "quarto") })
            {
                Bloco(t, "Piso da " + nome, new Vector3(-5.2f, -0.2f, z0), new Vector3(5.2f, 0f, z1), piso);
                Bloco(t, "Forro da " + nome, new Vector3(-5.2f, pe, z0), new Vector3(5.2f, pe + 0.2f, z1), parede, false);
                Bloco(t, "Parede oeste da " + nome, new Vector3(-5.2f, 0, z0), new Vector3(-5f, pe, z1), parede);
                Bloco(t, "Parede leste da " + nome, new Vector3(5f, 0, z0), new Vector3(5.2f, pe, z1), parede);
            }
            Bloco(t, "Parede do fundo", new Vector3(-5.2f, 0, 15f), new Vector3(5.2f, pe, 15.2f), parede);
            // A frente com a porta de vidro no meio (x −0,85 a 0,85).
            Bloco(t, "Frente", new Vector3(-5.2f, 0, -0.2f), new Vector3(-0.85f, pe, 0f), parede);
            Bloco(t, "Frente", new Vector3(0.85f, 0, -0.2f), new Vector3(5.2f, pe, 0f), parede);
            Bloco(t, "Bandeira", new Vector3(-0.85f, 2.5f, -0.2f), new Vector3(0.85f, pe, 0f), parede);
            var vidro = Cor("ResFolhaDentro", new Color(0.3f, 0.42f, 0.5f), 0.95f);
            var caixilho = Cor("ResCaixilho", new Color(0.18f, 0.18f, 0.19f), 0.5f, 0.6f);
            portaOeste = FolhaDentro("Entrance_Oeste", new Vector3(-0.82f, 0, -0.1f), 0.8f, vidro, caixilho);
            portaLeste = FolhaDentro("Entrance_Leste", new Vector3(0.82f, 0, -0.1f), -0.8f, vidro, caixilho);
            // A parede entre a recepção e o quarto (z = 8), com a porta do corredor em x 3 a 4.
            Bloco(t, "Divisa", new Vector3(-5f, 0, 7.9f), new Vector3(3f, pe, 8.1f), parede);
            Bloco(t, "Divisa", new Vector3(4f, 0, 7.9f), new Vector3(5f, pe, 8.1f), parede);
            Bloco(t, "Divisa", new Vector3(3f, 2.2f, 7.9f), new Vector3(4f, pe, 8.1f), parede);
            var dq = new GameObject("Dobradiça porta do quarto").transform;
            dq.SetParent(t, false);
            dq.localPosition = new Vector3(3.02f, 0, 8f);
            Caixa(dq, "Porta do quarto", new Vector3(0.48f, 1.1f, 0), new Vector3(0.96f, 2.2f, 0.05f), madeira);
            Caixa(dq, "Maçaneta", new Vector3(0.85f, 1.0f, -0.05f), new Vector3(0.1f, 0.03f, 0.05f), metal, false);
            portaQuarto = dq;
            Texto(t, "QUARTOS", new Vector3(3.5f, 2.5f, 7.88f), 0.16f, new Color(0.25f, 0.18f, 0.12f)).transform.localRotation = Quaternion.identity;

            // A recepção: o balcão à esquerda, a placa atrás, o sofá e a planta à direita, o tapete na entrada.
            Bloco(t, "Balcão", new Vector3(-4.6f, 0, 4.8f), new Vector3(-1.4f, 1.1f, 5.5f), clara);
            Bloco(t, "Tampo", new Vector3(-4.65f, 1.1f, 4.7f), new Vector3(-1.35f, 1.16f, 5.6f), madeira);
            Bloco(t, "Faixa do balcão", new Vector3(-4.6f, 0.75f, 4.78f), new Vector3(-1.4f, 0.85f, 4.79f), laranja, false);
            Bloco(t, "Painel da recepção", new Vector3(-4.6f, 1.5f, 7.75f), new Vector3(-1.4f, 2.6f, 7.9f), laranja, false);
            Texto(t, "RECEPÇÃO", new Vector3(-3f, 2.05f, 7.73f), 0.26f, Color.white).transform.localRotation = Quaternion.identity;
            Bloco(t, "Sofá", new Vector3(3f, 0, 2.2f), new Vector3(4.8f, 0.45f, 5.2f), tecido);
            Bloco(t, "Encosto", new Vector3(4.5f, 0.45f, 2.2f), new Vector3(4.8f, 0.95f, 5.2f), tecido);
            Bloco(t, "Mesinha", new Vector3(1.8f, 0, 3f), new Vector3(2.6f, 0.4f, 4.4f), madeira);
            Bloco(t, "Vaso", new Vector3(4.3f, 0, 0.4f), new Vector3(4.8f, 0.5f, 0.9f), Cor("ResVaso", new Color(0.3f, 0.3f, 0.3f), 0.3f));
            Bloco(t, "Planta", new Vector3(4.1f, 0.5f, 0.2f), new Vector3(5f, 1.6f, 1.1f), verde, false);
            Bloco(t, "Tapete", new Vector3(-1.2f, 0f, 0.3f), new Vector3(1.2f, 0.01f, 2.4f), laranja, false);

            // O quarto: a cama de casal no fundo, os criados-mudos, o guarda-roupa, a mesa com a cadeira e a TV.
            Bloco(t, "Cama", new Vector3(-3.4f, 0, 12.9f), new Vector3(-1.6f, 0.45f, 14.95f), madeira);
            Bloco(t, "Colchão", new Vector3(-3.35f, 0.45f, 12.95f), new Vector3(-1.65f, 0.65f, 14.9f), lencol, false);
            Bloco(t, "Edredom", new Vector3(-3.38f, 0.65f, 12.93f), new Vector3(-1.62f, 0.7f, 14.1f), tecido, false);
            Bloco(t, "Travesseiro", new Vector3(-3.2f, 0.65f, 14.35f), new Vector3(-2.55f, 0.8f, 14.8f), lencol, false);
            Bloco(t, "Travesseiro", new Vector3(-2.45f, 0.65f, 14.35f), new Vector3(-1.8f, 0.8f, 14.8f), lencol, false);
            Bloco(t, "Cabeceira", new Vector3(-3.5f, 0, 14.9f), new Vector3(-1.5f, 1.2f, 15f), madeira);
            Bloco(t, "Criado-mudo", new Vector3(-4.4f, 0, 14.4f), new Vector3(-3.6f, 0.55f, 14.95f), clara);
            Bloco(t, "Criado-mudo", new Vector3(-1.4f, 0, 14.4f), new Vector3(-0.6f, 0.55f, 14.95f), clara);
            Bloco(t, "Abajur", new Vector3(-4.1f, 0.55f, 14.6f), new Vector3(-3.9f, 0.9f, 14.8f), Cor("ResAbajur", new Color(1f, 0.9f, 0.7f), 0.2f, 0f, new Color(1f, 0.8f, 0.5f)), false);
            Bloco(t, "Guarda-roupa", new Vector3(-5f, 0, 8.4f), new Vector3(-4.4f, 2.2f, 10.6f), clara);
            Bloco(t, "Mesa", new Vector3(-0.4f, 0.72f, 8.3f), new Vector3(1.4f, 0.78f, 9.1f), madeira);
            foreach (var x in new[] { -0.3f, 1.3f })
                foreach (var z in new[] { 8.35f, 9.05f })
                    Bloco(t, "Pé da mesa", new Vector3(x - 0.03f, 0, z - 0.03f), new Vector3(x + 0.03f, 0.72f, z + 0.03f), madeira, false);
            Bloco(t, "Pés da mesa", new Vector3(-0.4f, 0, 8.3f), new Vector3(1.4f, 0.72f, 9.1f), madeira).GetComponent<MeshRenderer>().enabled = false;
            Bloco(t, "Cadeira", new Vector3(0.2f, 0, 9.3f), new Vector3(0.8f, 0.46f, 9.85f), tecido);
            Bloco(t, "Encosto da cadeira", new Vector3(0.2f, 0.46f, 9.8f), new Vector3(0.8f, 1f, 9.85f), tecido, false);
            Bloco(t, "Prato", new Vector3(0.25f, 0.78f, 8.5f), new Vector3(0.75f, 0.8f, 8.9f), louca, false);
            Bloco(t, "TV", new Vector3(-4.95f, 1.1f, 11.2f), new Vector3(-4.9f, 1.8f, 12.4f), Cor("ResTV", new Color(0.03f, 0.03f, 0.04f), 0.9f), false);

            // O banheiro no canto (x 1,5 a 5, z 11,5 a 15), com a porta em x 2,4 a 3,2: o box, a pia e o vaso.
            Bloco(t, "Parede do banheiro", new Vector3(1.4f, 0, 11.4f), new Vector3(2.4f, pe, 11.6f), parede);
            Bloco(t, "Parede do banheiro", new Vector3(3.2f, 0, 11.4f), new Vector3(5f, pe, 11.6f), parede);
            Bloco(t, "Parede do banheiro", new Vector3(2.4f, 2.2f, 11.4f), new Vector3(3.2f, pe, 11.6f), parede);
            Bloco(t, "Parede do banheiro", new Vector3(1.4f, 0, 11.6f), new Vector3(1.6f, pe, 15f), parede);
            Bloco(t, "Piso do banheiro", new Vector3(1.6f, 0f, 11.6f), new Vector3(5f, 0.01f, 15f), azulejo, false);
            Bloco(t, "Azulejo", new Vector3(1.6f, 0, 14.95f), new Vector3(5f, 1.8f, 15f), azulejo, false);
            Bloco(t, "Box", new Vector3(3.8f, 0, 13.6f), new Vector3(3.84f, 2.1f, 15f), vidroBox, false);
            Bloco(t, "Chuveiro", new Vector3(4.3f, 2.0f, 14.6f), new Vector3(4.6f, 2.05f, 14.95f), metal, false);
            Bloco(t, "Pia", new Vector3(1.6f, 0.8f, 13.5f), new Vector3(2.2f, 0.9f, 14.3f), louca);
            Bloco(t, "Espelho", new Vector3(1.62f, 1.2f, 13.55f), new Vector3(1.64f, 1.9f, 14.25f), Cor("ResEspelho", new Color(0.8f, 0.85f, 0.9f), 1f, 1f), false);
            Bloco(t, "Vaso sanitário", new Vector3(2.5f, 0, 14.4f), new Vector3(2.95f, 0.42f, 14.95f), louca);

            // A luz: a recepção, o corredor, o quarto e o banheiro.
            foreach (var (x, z, cor) in new[] { (-2.5f, 3f, 1f), (2.5f, 3f, 1f), (0f, 6.5f, 1f), (-1.5f, 10.5f, 0.85f), (-1.5f, 13.5f, 0.75f), (3.3f, 13.3f, 1f) })
            {
                var l = new GameObject("Luz").AddComponent<Light>();
                l.transform.SetParent(t, false);
                l.transform.localPosition = new Vector3(x, pe - 0.3f, z);
                l.type = LightType.Point;
                l.range = 6.5f;
                l.intensity = 2.4f;
                l.color = new Color(1f, 0.93f * cor + 0.05f, 0.82f * cor + 0.1f);
                l.shadows = LightShadows.None;
            }

            lugares.Add(new Lugar { tipo = Tipo.Recepcao, cliente = new Vector3(-3f, 0, 4.1f) });
            lugares.Add(new Lugar { tipo = Tipo.Quarto, cliente = new Vector3(3.5f, 0, 7.1f) });
            lugares.Add(new Lugar { tipo = Tipo.Corredor, cliente = new Vector3(3.5f, 0, 8.9f) });
            lugares.Add(new Lugar { tipo = Tipo.Cama, cliente = new Vector3(-1.1f, 0, 13.2f) });
            lugares.Add(new Lugar { tipo = Tipo.Banheiro, cliente = new Vector3(2.8f, 0, 12.9f) });
            lugares.Add(new Lugar { tipo = Tipo.Mesa, cliente = new Vector3(0.5f, 0, 10.2f) });
            interiorGo.SetActive(false);
        }

        Transform portaOeste, portaLeste;

        Transform FolhaDentro(string nome, Vector3 local, float largura, Material vidro, Material caixilho)
        {
            var h = new GameObject(nome).transform;
            h.SetParent(interiorGo.transform, false);
            h.localPosition = local;
            var meio = new Vector3(largura / 2f, 1.25f, 0);
            var v = Caixa(h, "Vidro", meio, new Vector3(Mathf.Abs(largura), 2.5f, 0.05f), vidro);
            v.name = nome; // o clique no vidro de dentro sai para a rua
            Caixa(h, "Caixilho", meio + new Vector3(0, 1.22f, 0), new Vector3(Mathf.Abs(largura), 0.06f, 0.07f), caixilho, false);
            Caixa(h, "Puxador", new Vector3(largura * 0.88f, 1.1f, -0.06f), new Vector3(0.03f, 0.6f, 0.03f), caixilho, false);
            return h;
        }

        // ------------------------------------------------------------ a recepcionista

        bool comGente;

        IEnumerator PorGente()
        {
            if (comGente) yield break;
            comGente = true;
            var url = System.IO.Path.Combine(Application.streamingAssetsPath, avatarGlb);
            var g = new GLTFast.GltfImport();
            var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
            while (!tarefa.IsCompleted) yield return null;
            if (!tarefa.Result) { Debug.LogWarning("[Moradia] a recepcionista não carregou"); yield break; }
            var go = new GameObject("Recepcionista");
            go.transform.SetParent(interiorGo.transform, false);
            go.transform.localPosition = new Vector3(-3f, 0.02f, 6.2f);
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var inst = g.InstantiateMainSceneAsync(go.transform);
            while (!inst.IsCompleted) yield return null;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                foreach (var m in r.materials)
                {
                    if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", Laranja * 0.9f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Laranja * 0.9f);
                }
            var anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(go.GetComponentInChildren<Animation>());
            if (anim != null && anim["Idle_Talking_Loop"] != null)
            {
                anim["Idle_Talking_Loop"].wrapMode = WrapMode.Loop;
                anim.Play("Idle_Talking_Loop");
            }
        }

        // ------------------------------------------------------------ entrar, usar, sair

        string aviso;
        Action acao;
        Rect painel;
        Lugar? uso;
        Vector2 cliqueInicio;

        /// <summary>Tem aluguel ou hotel da cidade em curso: o quarto daqui é dele (hotel de jogador fica no prédio do dono).</summary>
        bool Hospede => M != null && M.Atual != null && M.Atual.hotelId == null && M.Atual.ate > DateTime.UtcNow;

        void Update()
        {
            aviso = null;
            acao = null;
            var jogador = streetView ? streetView.jogador : null;
            if (!predio || !jogador) return;
            if (emCena)
            {
                if (!streetView.Ativo) Cancelar();
                else return;
            }
            var e = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && !Celular.Aberto;
            var clique = Clique();
            if (Dentro && !streetView.Ativo)
            {
                Sair();
                return;
            }
            if (!Dentro)
            {
                if (!streetView.Ativo || StreetViewCidade.AlvoExtra || PredioAdministrativo.Dentro || AgenciaBanco.Dentro) { indoPara = false; return; }
                var dist = Vector3.Distance(jogador.transform.position, porta.position);
                if (clique.HasValue && clique.Value.transform == porta)
                {
                    if (dist < 12f) Entrar();
                    else indoPara = true;
                    return;
                }
                if (clique.HasValue) indoPara = false;
                if (indoPara && dist < 3f) { indoPara = false; Entrar(); return; }
                if (dist < 6f)
                {
                    aviso = "Entrar no Residencial e Hotel";
                    acao = Entrar;
                }
            }
            else
            {
                var local = raiz.InverseTransformPoint(jogador.transform.position);
                if (clique.HasValue && clique.Value.transform.name.StartsWith("Entrance_")) { SairParaRua(); return; }
                if (local.z < 1.1f && Mathf.Abs(local.x) < 1.6f)
                {
                    aviso = "Sair para a rua";
                    acao = SairParaRua;
                    uso = null;
                }
                else
                {
                    Lugar? perto = null;
                    var melhor = 1.4f;
                    foreach (var l in lugares)
                    {
                        var d = Vector3.Distance(local, l.cliente);
                        if (d < melhor) { melhor = d; perto = l; }
                    }
                    if (perto.HasValue)
                    {
                        var l = perto.Value;
                        aviso = l.tipo switch
                        {
                            Tipo.Recepcao => "Falar com a recepção",
                            Tipo.Quarto => Hospede ? "Entrar no quarto" : "Quarto: só para hóspedes",
                            Tipo.Corredor => "Voltar à recepção",
                            Tipo.Cama => "Deitar na cama",
                            Tipo.Banheiro => "Usar o banheiro",
                            _ => "Sentar à mesa",
                        };
                        acao = () => Usar(l);
                        if (uso.HasValue && uso.Value.tipo != l.tipo) uso = null;
                    }
                    else if (uso.HasValue) uso = null;
                }
            }
            PainelAberto = uso.HasValue;
            if (e && acao != null && !uso.HasValue) acao();
            if (uso.HasValue && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) uso = null;
        }

        RaycastHit? Clique()
        {
            var mouse = Mouse.current;
            if (mouse == null || !Camera.main) return null;
            var pos = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) cliqueInicio = pos;
            if (!mouse.leftButton.wasReleasedThisFrame || (pos - cliqueInicio).sqrMagnitude > 16 || CameraMapa.SobreHud(pos)) return null;
            if (Physics.Raycast(Camera.main.ScreenPointToRay(pos), out var hit, 500f, ~0, QueryTriggerInteraction.Ignore)) return hit;
            return null;
        }

        void Usar(Lugar l)
        {
            var m = M;
            if (l.tipo == Tipo.Quarto && Hospede) { cena = StartCoroutine(Passar(new Vector3(3.5f, 0.02f, 9.4f), 0f, true)); return; }
            if (l.tipo == Tipo.Corredor) { cena = StartCoroutine(Passar(new Vector3(3.5f, 0.02f, 6.6f), 180f, false)); return; }
            uso = l;
            if (m != null && Sessao.Atual && Sessao.Atual.Logado)
            {
                m.Mensagem = null;
                StartCoroutine(m.Atualizar(Sessao.Atual));
            }
        }

        void AbrirApp(string aba)
        {
            uso = null;
            if (celular) celular.AbrirApp("moradia", aba);
        }

        public void Entrar()
        {
            if (!raiz || emCena) return;
            if (M != null && Sessao.Atual && Sessao.Atual.Logado) StartCoroutine(M.Atualizar(Sessao.Atual));
            cena = StartCoroutine(Entrada());
        }

        void SairParaRua()
        {
            if (emCena) return;
            cena = StartCoroutine(Saida());
        }

        void Sair()
        {
            Dentro = false;
            uso = null;
            PainelAberto = false;
            if (interiorGo) interiorGo.SetActive(false);
        }

        // ------------------------------------------------------------ as cenas

        IEnumerator Entrada()
        {
            var j = Comecar();
            indoPara = false;
            posRua = j.transform.position;
            var chao = posRua.y;
            StartCoroutine(Girar(predio.eulerAngles.y + 180f, 1.2f));
            var frente = predio.TransformPoint(new Vector3(0, 0, MeioZ + 0.9f));
            frente.y = chao;
            yield return Andar(j, frente, Vector3.Distance(posRua, frente) > 5f ? 3.4f : 1.5f);
            yield return Virar(j, Quaternion.LookRotation(-predio.forward));
            j.Tocar("Interact", true);
            yield return new WaitForSeconds(0.35f);
            yield return Portas(folhaEsq, folhaDir, -95f, 0f, 1f, 0.8f);
            var dentro = predio.TransformPoint(new Vector3(0, 0, MeioZ - 1.4f));
            dentro.y = chao;
            StartCoroutine(Escurecer(1f, 0.8f, 0.7f));
            yield return Andar(j, dentro, 1.5f);
            while (escuro < 1f) yield return null;
            Dentro = true;
            interiorGo.SetActive(true);
            StartCoroutine(PorGente());
            yield return Portas(folhaEsq, folhaDir, -95f, 1f, 0f, 0f);
            yield return Portas(portaOeste, portaLeste, -95f, 0f, 1f, 0f);
            j.transform.SetPositionAndRotation(raiz.TransformPoint(new Vector3(0f, 0.02f, -0.9f)), raiz.rotation);
            streetView.yaw = raiz.eulerAngles.y + 180f;
            streetView.pitch = 10f;
            streetView.distancia = Mathf.Min(streetView.distancia, 3.2f);
            yield return null;
            StartCoroutine(Escurecer(0f, 0.6f));
            yield return Andar(j, raiz.TransformPoint(new Vector3(0f, 0.02f, 1.8f)), 1.5f);
            StartCoroutine(Girar(raiz.eulerAngles.y, 1.1f));
            yield return Portas(portaOeste, portaLeste, -95f, 1f, 0f, 0.8f);
            Terminar(j);
        }

        IEnumerator Saida()
        {
            var j = Comecar();
            uso = null;
            var chao = j.transform.position.y;
            StartCoroutine(Girar(raiz.eulerAngles.y + 180f, 1f));
            var junto = raiz.TransformPoint(new Vector3(0f, 0, 0.7f));
            junto.y = chao;
            yield return Andar(j, junto, 1.5f);
            yield return Virar(j, Quaternion.LookRotation(-raiz.forward));
            j.Tocar("Interact", true);
            yield return new WaitForSeconds(0.35f);
            yield return Portas(portaOeste, portaLeste, -95f, 0f, 1f, 0.8f);
            var fora = raiz.TransformPoint(new Vector3(0f, 0, -1f));
            fora.y = chao;
            StartCoroutine(Escurecer(1f, 0.6f, 0.5f));
            yield return Andar(j, fora, 1.5f);
            while (escuro < 1f) yield return null;
            Dentro = false;
            yield return Portas(portaOeste, portaLeste, -95f, 1f, 0f, 0f);
            interiorGo.SetActive(false);
            yield return Portas(folhaEsq, folhaDir, -95f, 0f, 1f, 0f);
            var y = posRua != Vector3.zero ? posRua.y : predio.position.y + 0.1f;
            var saindo = predio.TransformPoint(new Vector3(0, 0, MeioZ - 1.2f));
            saindo.y = y;
            j.transform.SetPositionAndRotation(saindo, predio.rotation);
            streetView.yaw = predio.eulerAngles.y + 180f;
            streetView.pitch = 10f;
            yield return null;
            StartCoroutine(Escurecer(0f, 0.6f));
            var calcada = predio.TransformPoint(new Vector3(0, 0, MeioZ + 2.2f));
            calcada.y = y;
            yield return Andar(j, calcada, 1.5f);
            StartCoroutine(Portas(folhaEsq, folhaDir, -95f, 1f, 0f, 0.8f));
            yield return Girar(predio.eulerAngles.y, 1.2f);
            Terminar(j);
        }

        /// <summary>Pela porta do corredor: abre, passa (escurece um instante) e fecha atrás.</summary>
        IEnumerator Passar(Vector3 ate, float yaw, bool entrando)
        {
            var j = Comecar();
            uso = null;
            yield return Virar(j, Quaternion.LookRotation(entrando ? raiz.forward : -raiz.forward));
            j.Tocar("Interact", true);
            yield return new WaitForSeconds(0.3f);
            yield return Porta1(portaQuarto, entrando ? -100f : 100f, 0f, 1f, 0.5f);
            StartCoroutine(Escurecer(1f, 0.35f));
            yield return Andar(j, raiz.TransformPoint(new Vector3(3.5f, 0.02f, entrando ? 8.6f : 7.4f)), 1.5f);
            Teleportar(j, raiz.TransformPoint(ate));
            j.transform.rotation = Quaternion.Euler(0, raiz.eulerAngles.y + yaw, 0);
            streetView.yaw = raiz.eulerAngles.y + yaw;
            yield return Porta1(portaQuarto, entrando ? -100f : 100f, 1f, 0f, 0f);
            yield return Escurecer(0f, 0.4f);
            Terminar(j);
        }

        /// <summary>O sono: a tela escurece, o avatar deita (some na cama) e o aviso mostra até quando ele dorme.</summary>
        IEnumerator Dormir(int horas)
        {
            var m = M;
            if (m == null) yield break;
            var j = Comecar();
            uso = null;
            yield return Escurecer(1f, 0.8f);
            yield return m.Dormir(Sessao.Atual, horas);
            legenda = m.Dormindo ? $"Dormindo até {m.DormindoAte?.ToLocalTime():HH:mm}\n{m.Mensagem}" : m.Mensagem;
            yield return new WaitForSeconds(2.6f);
            legenda = null;
            yield return Escurecer(0f, 0.8f);
            Terminar(j);
        }

        Jogador Comecar()
        {
            emCena = true;
            PainelAberto = true;
            if (porta) porta.GetComponent<Collider>().enabled = false;
            var j = streetView.jogador;
            j.Preso = true;
            return j;
        }

        void Terminar(Jogador j)
        {
            j.transform.rotation = Quaternion.Euler(0, j.transform.eulerAngles.y, 0);
            j.Preso = false;
            j.Tocar("Idle_Loop");
            if (porta) porta.GetComponent<Collider>().enabled = true;
            PainelAberto = false;
            emCena = false;
            cena = null;
        }

        void Cancelar()
        {
            if (cena != null) StopCoroutine(cena);
            escuro = 0f;
            legenda = null;
            StartCoroutine(Portas(folhaEsq, folhaDir, -95f, 0f, 0f, 0f));
            StartCoroutine(Portas(portaOeste, portaLeste, -95f, 0f, 0f, 0f));
            StartCoroutine(Porta1(portaQuarto, 100f, 0f, 0f, 0f));
            Terminar(streetView.jogador);
        }

        IEnumerator Andar(Jogador j, Vector3 alvo, float vel)
        {
            j.Tocar(vel > 3f ? "Jog_Fwd_Loop" : "Walk_Loop");
            while (true)
            {
                var falta = alvo - j.transform.position;
                falta.y = 0;
                if (falta.magnitude < 0.04f) break;
                var dir = falta.normalized;
                var p = j.transform.position + dir * Mathf.Min(falta.magnitude, vel * Time.deltaTime);
                p.y = Mathf.MoveTowards(p.y, alvo.y, 2f * Time.deltaTime);
                j.transform.position = p;
                j.transform.rotation = Quaternion.Slerp(j.transform.rotation, Quaternion.LookRotation(dir), Mathf.Min(1, Time.deltaTime * 10));
                yield return null;
            }
            j.transform.position = alvo;
            j.Tocar("Idle_Loop");
        }

        IEnumerator Virar(Jogador j, Quaternion alvo)
        {
            var de = j.transform.rotation;
            for (var t = 0f; t < 1f; t += Time.deltaTime / 0.3f)
            {
                j.transform.rotation = Quaternion.Slerp(de, alvo, t);
                yield return null;
            }
            j.transform.rotation = alvo;
        }

        /// <summary>As duas folhas de uma porta dupla, de `de` a `ate` (0 fechada, 1 aberta), girando ±`angulo`.</summary>
        IEnumerator Portas(Transform a, Transform b, float angulo, float de, float ate, float dur)
        {
            for (var t = 0f; t < 1f && dur > 0; t += Time.deltaTime / dur)
            {
                var k = Mathf.Lerp(de, ate, Mathf.SmoothStep(0, 1, t));
                if (a) a.localRotation = Quaternion.Euler(0, angulo * k, 0);
                if (b) b.localRotation = Quaternion.Euler(0, -angulo * k, 0);
                yield return null;
            }
            if (a) a.localRotation = Quaternion.Euler(0, angulo * ate, 0);
            if (b) b.localRotation = Quaternion.Euler(0, -angulo * ate, 0);
        }

        IEnumerator Porta1(Transform a, float angulo, float de, float ate, float dur) => Portas(a, null, angulo, de, ate, dur);

        IEnumerator Girar(float yaw, float dur)
        {
            var de = streetView.yaw;
            for (var t = 0f; t < 1f; t += Time.deltaTime / dur)
            {
                if (!emCena) yield break;
                streetView.yaw = Mathf.LerpAngle(de, yaw, Mathf.SmoothStep(0, 1, t));
                yield return null;
            }
            streetView.yaw = yaw;
        }

        IEnumerator Escurecer(float ate, float dur, float espera = 0f)
        {
            if (espera > 0) yield return new WaitForSeconds(espera);
            var de = escuro;
            for (var t = 0f; t < 1f; t += Time.deltaTime / dur)
            {
                if (!emCena) yield break;
                escuro = Mathf.Lerp(de, ate, t);
                yield return null;
            }
            escuro = ate;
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

        GUIStyle sCartao, sBotao, sBotaoCor, sTitulo, sTexto, sAviso, sTecla, sLegenda;
        float esc;

        void Estilos()
        {
            esc = Mathf.Max(1f, Screen.height / 820f);
            if (sCartao != null && Mathf.Approximately(sTitulo.fontSize, Mathf.RoundToInt(17 * esc))) return;
            sCartao = VisualCelular.Fatia(16, new Color(Escuro.r, Escuro.g, Escuro.b, 0.95f));
            sBotao = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.1f));
            sBotao.normal.textColor = Color.white;
            sBotao.hover = new GUIStyleState { background = VisualCelular.Fatia(10, new Color(1f, 1f, 1f, 0.2f)).normal.background, textColor = Color.white };
            sBotao.fontSize = Mathf.RoundToInt(13 * esc);
            sBotao.alignment = TextAnchor.MiddleCenter;
            sBotao.border = new RectOffset(10, 10, 10, 10);
            sBotaoCor = new GUIStyle(sBotao) { fontStyle = FontStyle.Bold, normal = { background = VisualCelular.Fatia(10, Laranja).normal.background, textColor = Color.white } };
            sBotaoCor.hover = new GUIStyleState { background = VisualCelular.Fatia(10, Color.Lerp(Laranja, Color.white, 0.2f)).normal.background, textColor = Color.white };
            sTitulo = new GUIStyle { fontSize = Mathf.RoundToInt(17 * esc), fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.7f, 0.45f) }, wordWrap = true };
            sTexto = new GUIStyle { fontSize = Mathf.RoundToInt(13 * esc), normal = { textColor = new Color(0.9f, 0.88f, 0.85f) }, wordWrap = true };
            sAviso = VisualCelular.Fatia(18, new Color(1f, 1f, 1f, 0.95f));
            sAviso.normal.textColor = new Color(0.1f, 0.12f, 0.16f);
            sAviso.fontSize = Mathf.RoundToInt(14 * esc);
            sAviso.fontStyle = FontStyle.Bold;
            sAviso.alignment = TextAnchor.MiddleCenter;
            sAviso.border = new RectOffset(18, 18, 18, 18);
            sTecla = new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(8, new Color(0.1f, 0.12f, 0.16f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(12 * esc), border = new RectOffset(8, 8, 8, 8) };
            sLegenda = new GUIStyle { fontSize = Mathf.RoundToInt(18 * esc), alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = Color.white } };
        }

        void OnGUI()
        {
            painel = default;
            if (escuro > 0f)
            {
                GUI.depth = -10;
                GUI.color = new Color(0, 0, 0, escuro);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (legenda != null)
                {
                    Estilos();
                    GUI.Label(new Rect(Screen.width * 0.2f, Screen.height * 0.4f, Screen.width * 0.6f, Screen.height * 0.2f), legenda, sLegenda);
                }
            }
            if (emCena || !streetView || !streetView.Ativo || Celular.Aberto) return;
            Estilos();
            GUI.depth = -5;
            if (Dentro)
            {
                var topo = new Rect(Screen.width / 2f - 160 * esc, 70 * esc, 320 * esc, 30 * esc);
                GUI.Label(topo, "Residencial e Hotel da cidade", new GUIStyle(sAviso) { normal = { background = VisualCelular.Fatia(15, new Color(Laranja.r, Laranja.g, Laranja.b, 0.92f)).normal.background, textColor = Color.white }, fontSize = Mathf.RoundToInt(13 * esc) });
            }
            if (uso.HasValue) Painel(uso.Value);
            else if (aviso != null)
            {
                var w = (aviso.Length * 8.2f + 70) * esc;
                var r = new Rect(Screen.width / 2f - w / 2, Screen.height - 74 * esc, w, 38 * esc);
                painel = r;
                if (GUI.Button(r, "      " + aviso, sAviso)) acao?.Invoke();
                GUI.Label(new Rect(r.x + 10 * esc, r.y + 7 * esc, 24 * esc, 24 * esc), "E", sTecla);
            }
        }

        void Painel(Lugar l)
        {
            var s = Sessao.Atual;
            var m = M;
            var w = 380 * esc;
            var h = (l.tipo == Tipo.Banheiro ? 330 : 250) * esc;
            var r = new Rect(Screen.width / 2f - w / 2, Screen.height - h - 24 * esc, w, h);
            painel = r;
            GUI.Box(r, GUIContent.none, sCartao);
            var x = r.x + 18 * esc;
            var y = r.y + 16 * esc;
            var lw = w - 36 * esc;
            GUI.DrawTexture(new Rect(x, y, 34 * esc, 34 * esc), VisualCelular.Icone("moradia"));
            var titulo = l.tipo switch
            {
                Tipo.Recepcao => "Recepção",
                Tipo.Cama => "Cama",
                Tipo.Banheiro => "Banheiro",
                Tipo.Mesa => "Mesa do quarto",
                _ => "Quartos",
            };
            GUI.Label(new Rect(x + 44 * esc, y, lw - 44 * esc, 22 * esc), titulo, sTitulo);
            GUI.Label(new Rect(x + 44 * esc, y + 20 * esc, lw - 44 * esc, 18 * esc), "Residencial e Hotel da cidade", sTexto);
            y += 48 * esc;
            void Botao(string rotulo, bool cor, Action fazer)
            {
                if (GUI.Button(new Rect(x, y, lw, 30 * esc), rotulo, cor ? sBotaoCor : sBotao)) fazer();
                y += 35 * esc;
            }
            string fala;
            var lido = m != null && m.Lido;
            if (!s || !s.Logado) fala = "Entre no jogo (aba Jogo, no mapa) para usar a moradia.";
            else if (!lido) fala = "Um momento...";
            else if (l.tipo == Tipo.Recepcao) fala = Hospede
                ? $"Bem-vinda de volta! Você está no {m.NomeEstadia(m.Atual).ToLowerInvariant()} até {m.Atual.ate?.ToLocalTime():dd/MM HH:mm}. O seu quarto fica no corredor, à direita."
                : m.Atual != null ? $"Você está no {m.NomeEstadia(m.Atual)}, de outro jogador. Aqui é o residencial da Prefeitura e o hotel da cidade."
                : $"Olá! Aluguel no residencial a {m.AluguelDia.ToString("N2", Formato.Br)} THALER por dia, ou o hotel com refeições. Sem moradia, o turno e o sono rendem {m.FatorSemMoradia * 100:0}%.";
            else if (l.tipo == Tipo.Cama) fala = m.Dormindo ? $"Já está dormindo até {m.DormindoAte?.ToLocalTime():HH:mm}." : $"Energia {m.Energia}/10." + (m.PrecisaDormir ? " Acordado há 16 h ou mais: precisa dormir." : "");
            else if (l.tipo == Tipo.Banheiro) fala = $"Higiene {m.Higiene}/10. Cada atividade de novo a cada 4 h.";
            else if (l.tipo == Tipo.Mesa) fala = m.Atual?.tipo == "hotel" ? $"A refeição do hotel: {m.Atual.refeicoesHoje} hoje." : "No aluguel, a comida é sua: o hotel inclui as refeições.";
            else fala = "";
            var alt = sTexto.CalcHeight(new GUIContent(fala), lw);
            GUI.Label(new Rect(x, y, lw, alt), fala, sTexto);
            y += alt + 10 * esc;
            GUI.enabled = lido && !m.Ocupado && s && s.Logado;
            if (l.tipo == Tipo.Recepcao)
            {
                Botao(Hospede ? "Renovar a estadia" : "Alugar ou reservar o hotel", true, () => AbrirApp("morar"));
                Botao("A minha casa (sono e higiene)", false, () => AbrirApp("casa"));
            }
            else if (l.tipo == Tipo.Cama && lido)
            {
                GUI.enabled = GUI.enabled && !m.Dormindo;
                foreach (var horas in m.HorasDeSono)
                {
                    var hh = horas;
                    Botao(hh >= 8 ? $"Dormir {hh} h" : $"Cochilar {hh} h", hh >= 8, () => cena = StartCoroutine(Dormir(hh)));
                }
            }
            else if (l.tipo == Tipo.Banheiro && lido)
            {
                foreach (var t in m.Tarefas)
                {
                    var tt = t;
                    var livre = t.liberaEm == null || t.liberaEm <= DateTime.UtcNow;
                    var antes = GUI.enabled;
                    GUI.enabled = antes && livre && !m.Dormindo;
                    Botao(livre ? $"{t.rotulo} (+{t.higiene})" : $"{t.rotulo} · às {t.liberaEm?.ToLocalTime():HH:mm}", livre, () => StartCoroutine(m.FazerTarefa(s, tt)));
                    GUI.enabled = antes;
                }
            }
            else if (l.tipo == Tipo.Mesa && lido && m.Atual?.tipo == "hotel")
            {
                GUI.enabled = GUI.enabled && m.Atual.refeicoesHoje > 0 && !m.Dormindo;
                Botao("Pedir a refeição", true, () => StartCoroutine(m.RefeicaoDoHotel(s)));
            }
            GUI.enabled = true;
            if (lido && !string.IsNullOrEmpty(m.Mensagem)) GUI.Label(new Rect(x, y, lw, 36 * esc), m.Mensagem, sTexto);
            if (GUI.Button(new Rect(x, r.yMax - 44 * esc, lw, 28 * esc), "Fechar (Esc)", sBotao)) uso = null;
        }
    }
}
