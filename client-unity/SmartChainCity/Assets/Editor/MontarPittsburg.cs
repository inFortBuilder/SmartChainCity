// Monta a cena de Pittsburg (menu SmartChainCity > Montar cena de Pittsburg, ou pela linha de comando:
// unity command script eval 'return SmartChainCity.EditorTools.MontarPittsburg.Montar();'). Refaz a cena e os
// materiais do zero toda vez. Os dados da cidade não entram na cena: são lidos de .local/cidades/pittsburg ao dar Play.
using System.Linq;
using SmartChainCity.Cidade;
using SmartChainCity.Quarteirao;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SmartChainCity.EditorTools
{
    public static class MontarPittsburg
    {
        public const string Caminho = "Assets/Scenes/Pittsburg.unity";
        const string PastaMateriais = "Assets/Art/Materiais/Pittsburg";

        static Material Salvar(Material m, string nome)
        {
            var caminho = $"{PastaMateriais}/{nome}.mat";
            AssetDatabase.DeleteAsset(caminho);
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        static Material Lit(string nome, Color cor, float suavidade = 0.1f)
        {
            var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial);
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", suavidade);
            return Salvar(m, nome);
        }

        static Material Metal(string nome, Color cor, float metalico, float suavidade)
        {
            var m = new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial);
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Metallic", metalico);
            m.SetFloat("_Smoothness", suavidade);
            return Salvar(m, nome);
        }

        static Material DoisLados(Material m)
        {
            // Como o side: DoubleSide da web: a face do meio-fio pode vir virada para qualquer lado.
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.doubleSidedGI = true;
            return m;
        }

        static Material Metal(string nome, Color cor)
        {
            var m = Lit(nome, cor, 0.45f);
            m.SetFloat("_Metallic", 0.6f);
            return m;
        }

        static Material CorDoVertice(string nome, Color cor, bool transparente)
        {
            var m = new Material(Shader.Find("SmartChainCity/CorDoVertice"));
            m.SetColor("_Color", cor);
            if (transparente)
            {
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return Salvar(m, nome);
        }

        /// <summary>O perfil de pós-processamento da web: ACES e exposição 0,85 (-0,23 EV), nada mais.</summary>
        static VolumeProfile PerfilDaWeb()
        {
            const string caminho = PastaMateriais + "/PerfilDaWeb.asset";
            AssetDatabase.DeleteAsset(caminho);
            var perfil = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(perfil, caminho);
            var tm = perfil.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);
            var cor = perfil.Add<ColorAdjustments>(true);
            cor.postExposure.Override(Mathf.Log(0.85f, 2));
            // O perfil base dos assets do URP (PC e Mobile) liga bloom e vinheta: aqui os dois ficam em zero. No build
            // Web (qualidade Mobile), o bloom virava manchas brancas sobre o mapa.
            perfil.Add<Bloom>(true).intensity.Override(0f);
            perfil.Add<Vignette>(true).intensity.Override(0f);
            foreach (var c in perfil.components) AssetDatabase.AddObjectToAsset(c, perfil);
            EditorUtility.SetDirty(perfil);
            return perfil;
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        [MenuItem("SmartChainCity/Montar cena de Pittsburg")]
        public static string Montar()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Art/Materiais")) AssetDatabase.CreateFolder("Assets/Art", "Materiais");
            if (!AssetDatabase.IsValidFolder(PastaMateriais)) AssetDatabase.CreateFolder("Assets/Art/Materiais", "Pittsburg");

            var cena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var solGo = new GameObject("Sol");
            var sol = solGo.AddComponent<Light>();
            sol.type = LightType.Directional;
            sol.shadows = LightShadows.Soft;
            sol.intensity = 1.2f;
            solGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.sun = sol;
            // A luz e a névoa do mapa web: sol 0xfff4e6, céu branco e chão 0xa89f8c, névoa 0xcfe0ef de 9 a 42 km.
            sol.color = new Color(1f, 0.957f, 0.902f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.6f, 0.6f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.52f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.4f, 0.37f, 0.33f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.81f, 0.878f, 0.937f);
            // A neblina das serras: começa a 15 km e fecha a 60 km (as do sul ficam azuladas, como de longe).
            RenderSettings.fogStartDistance = 15000f;
            RenderSettings.fogEndDistance = 60000f;

            var perfil = PerfilDaWeb();
            var vol = new GameObject("Global Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = perfil;

            var cidadeGo = new GameObject("Pittsburg");
            var cidade = cidadeGo.AddComponent<CidadePittsburg>();
            // Linhas dos lotes com a cor do lote; preenchimento a 35%, como no mapa web.
            cidade.materialLinhas = CorDoVertice("LotesLinhas", Color.white, false);
            cidade.materialPreenchimento = CorDoVertice("LotesPreenchimento", new Color(1, 1, 1, 0.35f), true);
            cidade.materialAnel = Lit("RotatoriaAnel", new Color(0.2f, 0.2f, 0.22f), 0.3f);
            cidade.materialGrama = Lit("RotatoriaGrama", new Color(0.3f, 0.55f, 0.22f));
            cidade.materialTronco = Lit("CoqueiroTronco", new Color(0.45f, 0.33f, 0.22f));
            cidade.materialFolha = Lit("CoqueiroFolha", new Color(0.2f, 0.5f, 0.18f));
            // A fachada do Centro Administrativo: concreto branco (a textura vem do código), vidro azul espelhado e
            // caixilho grafite.
            cidade.materialConcreto = Lit("PrefeituraConcreto", Color.white, 0.12f);
            cidade.materialVidro = Metal("PrefeituraVidro", new Color(0.36f, 0.6f, 0.92f), 0.35f, 0.92f);
            cidade.materialAluminio = Metal("PrefeituraAluminio", new Color(0.22f, 0.24f, 0.27f), 0.85f, 0.6f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 2f;
            cam.farClipPlane = 120000f;
            camGo.AddComponent<AudioListener>();
            // Só o tone mapping da web (ACES, exposição 0,85), sem bloom: o bloom estourava as cores claras do mapa.
            camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            var mapa = camGo.AddComponent<CameraMapa>();

            var jogadorGo = new GameObject("Jogador");
            var jogador = jogadorGo.AddComponent<Jogador>();
            jogador.cameraRef = camGo.transform;
            // Inativo desde o início: o avatar só começa a carregar ao entrar no street view. Desligar o objeto no meio
            // da carga para a corrotina (no build Web, o avatar nunca chegava e ficava a cápsula).
            jogadorGo.SetActive(false);

            var svGo = new GameObject("StreetView");
            var sv = svGo.AddComponent<StreetViewCidade>();
            sv.cidade = cidade;
            sv.cameraMapa = mapa;
            sv.jogador = jogador;

            // Um dia por minuto, como o relógio do mapa web ("1 dia por minuto").
            var ciclo = new GameObject("CicloDia").AddComponent<CicloDia>();
            ciclo.sol = sol;
            ciclo.segundosPorHora = 2.5f;
            ciclo.hora = 10f;

            var hud = new GameObject("HUD").AddComponent<HudCidade>();
            hud.cidade = cidade;
            hud.cameraMapa = mapa;
            hud.streetView = sv;
            hud.materialDestaque = CorDoVertice("LoteDestaque", Color.white, false);

            // Os serviços do jogo (como no mapa web): a sessão (login por e-mail, avatar e saldos), o chat do bairro
            // (realtime) e o mercado (leilões do chain-indexer).
            var servicos = new GameObject("Servicos");
            var sessao = servicos.AddComponent<SmartChainCity.Servicos.Sessao>();
            var chat = servicos.AddComponent<SmartChainCity.Servicos.ChatBairro>();
            chat.cidade = cidade;
            chat.cameraMapa = mapa;
            chat.streetView = sv;
            var leilao = servicos.AddComponent<SmartChainCity.Servicos.Leilao>();
            hud.sessao = sessao;
            hud.chat = chat;
            hud.leilao = leilao;

            // O celular do street view (Carteira, Status, Cidade, Conversas e Mapas), como o celular.js.
            var celular = hud.gameObject.AddComponent<Celular>();
            celular.streetView = sv;
            celular.cidade = cidade;
            celular.cameraMapa = mapa;
            celular.ciclo = ciclo;
            celular.sessao = sessao;
            celular.chat = chat;

            // O grafo das ruas da cidade inteira (city-road-graph.js): a rota do GPS do celular.
            var grafo = cidadeGo.AddComponent<GrafoRuas>();
            grafo.cidade = cidade;
            celular.grafo = grafo;

            // O trânsito pelas faixas do grafo e o carro do jogador (carros.js e carro-jogo.js da web).
            var carroJogador = new GameObject("CarroJogador").AddComponent<CarroJogador>();
            var transito = new GameObject("Transito").AddComponent<Transito>();
            transito.streetView = sv;
            transito.grafo = grafo;
            transito.carroJogador = carroJogador;
            transito.baseCarro = Lit("CarroBase", Color.white, 0.6f);
            // A frota de verdade (os modelos grátis da Asset Store, fora do git); sem eles, os carros procedurais.
            transito.frota = MontarFrota.Gerar();
            carroJogador.modeloHatch = MontarFrota.Prefab(transito.frota, "Sedã");
            carroJogador.modeloSedan = MontarFrota.Prefab(transito.frota, "Sedã esportivo");
            carroJogador.modeloSuper = MontarFrota.Prefab(transito.frota, "Esportivo");
            carroJogador.modeloMoto = MontarFrota.Prefab(transito.frota, "Moto naked");
            carroJogador.modeloCaminhao = MontarFrota.Prefab(transito.frota, "Cavalo mecânico");
            // As linhas de ônibus (os ônibus da CGTrader, fora do git; sem eles, o procedural), os pontos com publicidade
            // e a viagem do jogador (passagem e bônus do transporte público no game-core).
            var linhas = new GameObject("LinhasOnibus").AddComponent<LinhasOnibus>();
            linhas.grafo = grafo;
            linhas.transito = transito;
            linhas.streetView = sv;
            linhas.baseMat = transito.baseCarro;
            linhas.onibus = System.Array.FindAll(transito.frota, m => m.tipo == TipoVeiculo.Onibus);
            linhas.anuncios = MontarOnibus.GerarAnuncios();
            linhas.pontoPrefab = MontarOnibus.GerarPonto(linhas.anuncios);
            var viagem = linhas.gameObject.AddComponent<ViagemOnibus>();
            viagem.linhas = linhas;
            viagem.streetView = sv;
            viagem.carroJogador = carroJogador;
            // O Parque Ecológico do Centro Administrativo (parque.json e parque.bin do tools/scc-builder).
            var parque = new GameObject("Parque").AddComponent<ParqueCidade>();
            parque.cidade = cidade;
            parque.materialBase = Lit("ParqueBase", Color.white, 0.15f);
            // As árvores e as moitas são desenhadas por instância: o asset precisa da instância ligada, senão o build Web
            // tira as variantes de instância do shader e elas não aparecem.
            parque.materialBase.enableInstancing = true;
            EditorUtility.SetDirty(parque.materialBase);
            // O terreno, as árvores, as texturas e os modelos do Poly Haven (os de fora do git, se estiverem no projeto).
            Debug.Log($"[Montar] parque: {MontarParque.Configurar(parque)}");
            // O terreno da região: a cidade no meio, a faixa rural, as colinas, as serras e a baía em volta.
            var regiao = new GameObject("RegiaoCidade").AddComponent<RegiaoCidade>();
            regiao.cidade = cidade;
            Debug.Log($"[Montar] região: {MontarRegiao.Configurar(regiao, parque)}");
            // As máquinas agrícolas paradas nos sítios de lavoura (fora do git; sem elas, nenhuma).
            regiao.maquinas = MontarFrota.GerarMaquinas();
            // O Centro Administrativo por dentro: a recepção, os elevadores e um órgão da prefeitura por andar.
            var predio = new GameObject("PredioAdministrativo").AddComponent<PredioAdministrativo>();
            predio.cidade = cidade;
            predio.streetView = sv;
            predio.materialBase = parque.materialBase;
            Debug.Log($"[Montar] prédio: {MontarPredio.Configurar(predio)}");
            // A agência do New Bank: a fachada na beira do parque e o interior com o caixa eletrônico, os caixas e os gerentes.
            var agencia = new GameObject("AgenciaBanco").AddComponent<AgenciaBanco>();
            agencia.cidade = cidade;
            agencia.streetView = sv;
            agencia.celular = celular;
            Debug.Log($"[Montar] banco: {MontarBanco.Configurar(agencia, parque.materialBase)}");
            AssetDatabase.SaveAssets();
            carroJogador.streetView = sv;
            carroJogador.cidade = cidade;
            carroJogador.grafo = grafo;
            carroJogador.transito = transito;
            carroJogador.sessao = sessao;
            celular.carroJogador = carroJogador;

            // A rua em volta do avatar no street view: calçada com guia, faixas, postes e árvores (as cores da web).
            var rua = new GameObject("RuaViva").AddComponent<RuaViva>();
            rua.cidade = cidade;
            rua.streetView = sv;
            rua.ciclo = ciclo;
            rua.calcada = DoisLados(Lit("Calcada", Hex(0xeeeae2), 0.1f));
            rua.guia = DoisLados(Lit("Guia", Hex(0xc4c5c2), 0.2f));
            rua.listra = Lit("FaixaListra", Hex(0xf4f4f0), 0.3f);
            // Os postes de LED: coluna de aço galvanizado, luminária cinza e o painel de LEDs (que nasce com a emissão
            // ligada, como a lente do semáforo: o build guarda a variante e o jogo só troca a cor).
            var postesLed = rua.gameObject.AddComponent<PostesLed>();
            postesLed.streetView = sv;
            postesLed.ciclo = ciclo;
            postesLed.aco = Metal("PosteAco", Hex(0x9ea4aa), 0.7f, 0.55f);
            postesLed.carcaca = Lit("LuminariaCarcaca", Hex(0x5b6168), 0.5f);
            var led = Lit("LuminariaLed", Hex(0xc0c4ca), 0.85f);
            led.EnableKeyword("_EMISSION");
            led.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            led.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(led);
            postesLed.led = led;
            postesLed.poca = Salvar(new Material(Shader.Find("SmartChainCity/PocaDeLuz")), "PosteLuzNoChao");
            rua.postesLed = postesLed;
            rua.tronco = Lit("ArvoreTronco", Hex(0x5b4330), 0f);
            rua.copa = Lit("ArvoreCopa", Hex(0x4f7f38), 0.1f);
            // O plátano SpeedTree, se estiver no projeto (comprado, fora do git); sem ele, ficam as árvores procedurais.
            rua.arvoreModelo = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2/Plane_Tree_Green_New.st");
            EditorUtility.SetDirty(rua.calcada);
            EditorUtility.SetDirty(rua.guia);

            // A sinalização (MUTCD): pintura das ruas, PARE, placas de velocidade e semáforos em volta do avatar.
            var sinal = new GameObject("Sinalizacao").AddComponent<Sinalizacao>();
            sinal.cidade = cidade;
            sinal.streetView = sv;
            sinal.grafo = grafo;
            sinal.ciclo = ciclo;
            // Os carros do trânsito param no vermelho e no PARE.
            transito.sinalizacao = sinal;
            sinal.branco = Lit("SinalBranco", Hex(0xf4f4f0), 0.3f);
            sinal.amarelo = Lit("SinalAmarelo", Hex(0xf2b705), 0.3f);
            sinal.metal = Metal("SinalMetal", Hex(0x9aa0a6));
            sinal.caixa = Lit("SinalCaixa", Hex(0x1d2023), 0.35f);
            sinal.vermelho = Lit("SinalVermelho", Hex(0xc8102e), 0.4f);
            sinal.verso = Metal("SinalVerso", Hex(0xb8bcc0));
            // A lente nasce com a emissão ligada: o build guarda a variante, e o jogo só troca a cor.
            var lente = Lit("SinalLente", Hex(0x2a0a08), 0.8f);
            lente.EnableKeyword("_EMISSION");
            lente.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            lente.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(lente);
            sinal.lente = lente;
            sinal.texto = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materiais/Pittsburg/RegiaoTexto.mat");

            // A duração do dia, escolhida na barra do street view (ao lado do Celular).
            var tempo = sinal.gameObject.AddComponent<TempoDoDia>();
            tempo.streetView = sv;
            tempo.ciclo = ciclo;

            // O céu do street view (nuvens, sol, lua com a fase e estrelas) e o tempo: sol, nublado ou chuva.
            var ceu = new GameObject("Ceu").AddComponent<CeuCidade>();
            ceu.streetView = sv;
            ceu.ciclo = ciclo;
            ceu.sol = sol;
            ceu.ceu = Salvar(new Material(Shader.Find("SmartChainCity/Ceu")), "Ceu");
            ceu.chuva = Salvar(new Material(Shader.Find("SmartChainCity/Chuva")), "Chuva");

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(cena, Caminho);
            // Pittsburg vira a primeira cena do build; o quarteirão continua na lista.
            var lista = EditorBuildSettings.scenes.Where(s => s.path != Caminho).ToList();
            lista.Insert(0, new EditorBuildSettingsScene(Caminho, true));
            EditorBuildSettings.scenes = lista.ToArray();
            return $"{Caminho} salva · perfil {(perfil ? perfil.name : "nenhum")} · {lista.Count} cena(s) no build";
        }
    }
}
