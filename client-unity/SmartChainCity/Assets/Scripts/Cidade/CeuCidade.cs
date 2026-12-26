// O céu e o tempo do street view: o céu procedural (Ceu.shader) com as nuvens passando, o sol, a lua com a fase e as
// estrelas; o tempo (ensolarado, nublado ou chuvoso, ou automático, trocando sozinho) escolhido na barra, ao lado do
// tempo do dia; a chuva caindo em volta da câmera; e a luz, o ambiente e a névoa acompanhando. Fora do street view,
// a câmera e a névoa voltam ao que eram (o mapa de cima continua com o fundo liso).
//
// PREMISSAS:
// - A fase da lua começa na fase real de hoje (lua nova de referência em 6/1/2000, 18h14 UTC, mês sinódico de
//   29,53 dias) e anda 1/29,53 a cada dia de jogo. A luz da lua vai de 20% (nova) a 100% (cheia).
// - Ensolarado: 30% de nuvens; nublado: 80%, sol com 40% da força e sombra fraca; chuvoso: céu fechado, nuvens
//   carregadas, sol com 25% da força, névoa de 300 m a 4 km e chuva de até 2.500 gotas por segundo.
// - No automático, o tempo muda a cada 3 a 8 horas de jogo: 50% sol, 30% nublado e 20% chuva.
// - As trocas de tempo são suaves (uns 20 s).
// - O vento é um só: a direção é a das folhas dos jardins (FolhagemVento.shader) e das nuvens, e a força cresce com a
//   chuva. Os plátanos (SpeedTree) só se mexem com uma WindZone na cena; é ela que os balança, na rua e no parque.
using System;
using SmartChainCity.Quarteirao;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class CeuCidade : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public CicloDia ciclo;
        public Light sol;
        [Tooltip("Material do céu (Ceu.shader).")]
        public Material ceu;
        [Tooltip("Material das gotas (Chuva.shader).")]
        public Material chuva;

        public enum Clima { Ensolarado, Nublado, Chuvoso }

        const string Chave = "scc.clima";
        public static readonly string[] Opcoes = { "Automático", "Ensolarado", "Nublado", "Chuvoso" };

        /// <summary>0 = automático; 1 a 3 = o tempo fixo (Clima + 1).</summary>
        public int Escolha { get; private set; }
        public Clima Agora { get; private set; } = Clima.Ensolarado;
        /// <summary>Fase da lua: 0 nova, 0,25 quarto crescente, 0,5 cheia, 0,75 quarto minguante.</summary>
        public float FaseLua { get; private set; }
        /// <summary>Fração iluminada da lua (0 a 1).</summary>
        public float LuaCheia => 0.5f - 0.5f * Mathf.Cos(FaseLua * Mathf.PI * 2);
        /// <summary>Quanto chove agora (0 a 1, já suavizado).</summary>
        public float Chuva => chuvaAtual;

        float cobertura = 0.3f, escuridao, chuvaAtual;
        float faseInicial, diasDeJogo, horaAntes = -1, horasAteTrocar;
        Vector2 vento;
        Material ceuInst;
        ParticleSystem gotas;
        WindZone zonaDeVento;
        bool aplicado, aberto;
        GUIStyle item, itemAtual, nota;

        // O que estava antes de entrar no street view (volta ao sair).
        CameraClearFlags flagsAntes;
        Color fundoAntes, nevoaAntes, ambCeuAntes, ambMeioAntes, ambChaoAntes;
        float nevoaIniAntes, nevoaFimAntes, reflexoAntes;
        Material skyboxAntes;
        Camera cam;

        void Start()
        {
            if (!ciclo) ciclo = FindAnyObjectByType<CicloDia>();
            if (!sol && ciclo) sol = ciclo.sol;
            if (ceu) ceuInst = new Material(ceu);
            var referencia = new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);
            faseInicial = (float)((DateTime.UtcNow - referencia).TotalDays / 29.530588853 % 1.0);
            FaseLua = faseInicial;
            Escolha = Mathf.Clamp(PlayerPrefs.GetInt(Chave, 0), 0, Opcoes.Length - 1);
            Agora = Escolha == 0 ? Sortear() : (Clima)(Escolha - 1);
            horasAteTrocar = UnityEngine.Random.Range(3f, 8f);
            var alvo = Alvo(Agora);
            cobertura = alvo.cobertura;
            escuridao = alvo.escuridao;
            CriarChuva();
            var zona = new GameObject("Vento (plátanos)");
            zona.transform.SetParent(transform, false);
            zona.transform.rotation = Quaternion.LookRotation(new Vector3(0.8f, 0, 0.6f));
            zonaDeVento = zona.AddComponent<WindZone>();
            zonaDeVento.mode = WindZoneMode.Directional;
            Ventar();
        }

        /// <summary>A força do vento de agora, nas folhas dos jardins e nos plátanos.</summary>
        void Ventar()
        {
            Shader.SetGlobalFloat("_ForcaVento", 1f + 1.2f * chuvaAtual); // as folhas (FolhagemVento.shader) balançam mais na chuva
            zonaDeVento.windMain = 0.35f + 0.45f * chuvaAtual;
            zonaDeVento.windTurbulence = 0.4f + 0.4f * chuvaAtual;
            zonaDeVento.windPulseMagnitude = 0.4f;
            zonaDeVento.windPulseFrequency = 0.15f;
        }

        public void Escolher(int i)
        {
            Escolha = i;
            if (i > 0) Agora = (Clima)(i - 1);
            else horasAteTrocar = UnityEngine.Random.Range(3f, 8f);
            PlayerPrefs.SetInt(Chave, i);
            PlayerPrefs.Save();
        }

        static Clima Sortear()
        {
            var r = UnityEngine.Random.value;
            return r < 0.5f ? Clima.Ensolarado : r < 0.8f ? Clima.Nublado : Clima.Chuvoso;
        }

        static (float cobertura, float escuridao, float chuva) Alvo(Clima c) => c switch
        {
            Clima.Nublado => (0.8f, 0.25f, 0f),
            Clima.Chuvoso => (1f, 1f, 1f),
            _ => (0.3f, 0f, 0f),
        };

        public static string NomeDaFase(float f)
        {
            if (f < 0.03f || f > 0.97f) return "nova";
            if (f < 0.22f) return "crescente";
            if (f < 0.28f) return "quarto crescente";
            if (f < 0.47f) return "gibosa crescente";
            if (f < 0.53f) return "cheia";
            if (f < 0.72f) return "gibosa minguante";
            if (f < 0.78f) return "quarto minguante";
            return "minguante";
        }

        void CriarChuva()
        {
            var go = new GameObject("Chuva");
            go.transform.SetParent(transform, false);
            gotas = go.AddComponent<ParticleSystem>();
            gotas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = gotas.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = 0.025f;
            main.maxParticles = 4000;
            // O emissor fica acima da câmera, fora da vista: sem isto o Unity pausa a simulação e nunca chove.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startColor = new Color(0.78f, 0.82f, 0.9f, 0.35f);
            var vel = gotas.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.6f);
            vel.y = new ParticleSystem.MinMaxCurve(-13f);
            vel.z = new ParticleSystem.MinMaxCurve(0.3f);
            var em = gotas.emission;
            em.rateOverTime = 0;
            var forma = gotas.shape;
            forma.shapeType = ParticleSystemShapeType.Box;
            forma.scale = new Vector3(44f, 0.5f, 44f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.055f;
            r.lengthScale = 1f;
            r.sharedMaterial = chuva;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void LateUpdate()
        {
            var ativo = streetView && streetView.Ativo && ceuInst;
            if (!ativo)
            {
                if (aplicado) Restaurar();
                if (gotas && gotas.isPlaying) gotas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if (!aplicado) Guardar();
            AndarOTempo();
            Desenhar();
        }

        void AndarOTempo()
        {
            if (ciclo)
            {
                if (horaAntes >= 0)
                {
                    var dh = ciclo.hora - horaAntes;
                    if (dh < -12f) dh += 24f; // virou o dia
                    if (dh > 0)
                    {
                        diasDeJogo += dh / 24f;
                        if (Escolha == 0 && (horasAteTrocar -= dh) <= 0)
                        {
                            Agora = Sortear();
                            horasAteTrocar = UnityEngine.Random.Range(3f, 8f);
                        }
                    }
                }
                horaAntes = ciclo.hora;
            }
            FaseLua = (faseInicial + diasDeJogo / 29.530588853f) % 1f;
            var alvo = Alvo(Agora);
            var k = 1 - Mathf.Exp(-Time.deltaTime / 7f);
            cobertura = Mathf.Lerp(cobertura, alvo.cobertura, k);
            escuridao = Mathf.Lerp(escuridao, alvo.escuridao, k);
            // A chuva só cai com o céu já fechado, e para antes de abrir.
            var querChuva = alvo.chuva > 0 && cobertura > 0.9f ? 1f : 0f;
            chuvaAtual = Mathf.MoveTowards(chuvaAtual, querChuva, Time.deltaTime / 8f);
            Ventar();
            var velocidade = 0.006f + 0.014f * escuridao;
            vento += new Vector2(0.8f, 0.45f) * velocidade * Time.deltaTime;
            if (vento.x > 512f) vento -= new Vector2(512f, 512f * 0.5625f);
        }

        static float Luma(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;

        static Color Cinza(Color c, float fator) { var l = Luma(c) * fator; return new Color(l * 0.97f, l, l * 1.04f); }

        void Desenhar()
        {
            var hora = ciclo ? ciclo.hora : 12f;
            var rumo = ciclo ? ciclo.rumoDoSol : -30f;
            // O sol de verdade no céu: de dia o mesmo arco do CicloDia, à noite abaixo do horizonte.
            var s = (hora - 6f) / 12f * Mathf.PI;
            var dirSol = -(Quaternion.Euler(Mathf.Sin(s) * 72f, rumo + (hora - 6f) / 12f * 180f, 0) * Vector3.forward);
            var noite = ciclo && ciclo.Noite;
            // A lua é a luz da noite do CicloDia (as sombras batem com ela); de dia fica abaixo do horizonte.
            var dirLua = noite && sol ? -sol.transform.forward : Vector3.down;
            var dia = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.1f, 0.25f, dirSol.y));
            var poente = Mathf.Exp(-Mathf.Pow(dirSol.y / 0.14f, 2));
            var lua = LuaCheia;
            var fechado = cobertura * cobertura;

            var zenDia = new Color(0.2f, 0.42f, 0.8f);
            var horDia = new Color(0.72f, 0.83f, 0.94f);
            var zenNoite = new Color(0.006f, 0.01f, 0.026f) + new Color(0.012f, 0.02f, 0.045f) * lua;
            var horNoite = new Color(0.03f, 0.04f, 0.07f) + new Color(0.03f, 0.04f, 0.065f) * lua;
            var zen = Color.Lerp(zenNoite, zenDia, dia);
            var hor = Color.Lerp(horNoite, horDia, dia);
            hor = Color.Lerp(hor, new Color(1f, 0.56f, 0.32f), poente * 0.75f);
            zen = Color.Lerp(zen, new Color(0.24f, 0.3f, 0.55f), poente * 0.35f);
            // Fechado, o céu vira cinza (mais escuro na chuva).
            zen = Color.Lerp(zen, Cinza(zen, 1.6f - 0.7f * escuridao), fechado * 0.92f);
            hor = Color.Lerp(hor, Cinza(hor, 1.05f - 0.4f * escuridao), fechado * 0.85f);

            var nivel = Mathf.Lerp(0.05f + 0.06f * lua, 1f, dia);
            var nuvem = Color.Lerp(Color.white, new Color(1f, 0.72f, 0.55f), poente) * nivel;
            if (!noite || dia > 0.01f) nuvem = Color.Lerp(nuvem, nuvem * 0.85f, fechado);
            var sombra = new Color(nuvem.r * 0.58f, nuvem.g * 0.62f, nuvem.b * 0.7f);
            var corSol = (sol && !noite ? sol.color : new Color(1f, 0.6f, 0.4f)) * dia;

            var m = ceuInst;
            m.SetColor("_CorZenite", zen);
            m.SetColor("_CorHorizonte", hor);
            m.SetColor("_CorChao", hor * 0.55f);
            m.SetVector("_DirSol", dirSol);
            m.SetColor("_CorSol", corSol);
            m.SetVector("_DirLua", dirLua);
            m.SetFloat("_FaseLua", FaseLua);
            m.SetFloat("_Estrelas", (1 - dia) * (1 - 0.6f * lua) * (1 - fechado));
            m.SetFloat("_Cobertura", cobertura);
            m.SetFloat("_Escuridao", escuridao);
            m.SetColor("_CorNuvem", nuvem);
            m.SetColor("_CorSombra", sombra);
            m.SetVector("_Vento", vento);

            // A luz: o CicloDia já pôs a do sol (ou da lua) neste quadro; aqui entram as nuvens e a fase.
            if (sol)
            {
                if (noite) sol.intensity *= (0.2f + 0.8f * lua) * (1 - 0.75f * cobertura);
                else sol.intensity *= Mathf.Lerp(1f, 0.4f - 0.15f * escuridao, fechado);
                sol.shadowStrength = Mathf.Lerp(1f, 0.2f, fechado);
            }
            var amb = Mathf.Lerp(0.4f + 0.1f * lua, 1f, dia) * Mathf.Lerp(1f, 0.78f, fechado * escuridao);
            var tom = Color.Lerp(new Color(0.6f, 0.7f, 1f), Color.white, dia);
            RenderSettings.ambientSkyColor = ambCeuAntes * amb * tom;
            RenderSettings.ambientEquatorColor = ambMeioAntes * amb * tom;
            RenderSettings.ambientGroundColor = ambChaoAntes * amb * tom;
            // O reflexo do ambiente é o céu de antes (não acompanha este): à noite ele acendia as folhas das árvores.
            RenderSettings.reflectionIntensity = reflexoAntes * Mathf.Lerp(0.06f, 1f, dia) * Mathf.Lerp(1f, 0.6f, fechado);
            RenderSettings.fogColor = hor;
            RenderSettings.fogStartDistance = Mathf.Lerp(Mathf.Lerp(nevoaIniAntes, 6000f, fechado), 300f, chuvaAtual);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Lerp(nevoaFimAntes, 30000f, fechado), 4000f, chuvaAtual);

            // A chuva em volta da câmera, uns 16 m acima dela.
            if (gotas && cam)
            {
                gotas.transform.position = cam.transform.position + Vector3.up * 16f + cam.transform.forward * 8f;
                var em = gotas.emission;
                em.rateOverTime = 2500f * chuvaAtual;
                var main = gotas.main;
                var c = Color.Lerp(new Color(0.35f, 0.4f, 0.5f), new Color(0.8f, 0.84f, 0.9f), dia);
                main.startColor = new Color(c.r, c.g, c.b, 0.32f);
                if (chuvaAtual > 0.01f && !gotas.isPlaying) gotas.Play();
                else if (chuvaAtual <= 0.01f && gotas.isPlaying) gotas.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        void Guardar()
        {
            cam = Camera.main;
            if (cam)
            {
                flagsAntes = cam.clearFlags;
                fundoAntes = cam.backgroundColor;
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            skyboxAntes = RenderSettings.skybox;
            RenderSettings.skybox = ceuInst;
            nevoaAntes = RenderSettings.fogColor;
            nevoaIniAntes = RenderSettings.fogStartDistance;
            nevoaFimAntes = RenderSettings.fogEndDistance;
            ambCeuAntes = RenderSettings.ambientSkyColor;
            ambMeioAntes = RenderSettings.ambientEquatorColor;
            ambChaoAntes = RenderSettings.ambientGroundColor;
            reflexoAntes = RenderSettings.reflectionIntensity;
            horaAntes = ciclo ? ciclo.hora : -1;
            aplicado = true;
        }

        void Restaurar()
        {
            if (cam)
            {
                cam.clearFlags = flagsAntes;
                cam.backgroundColor = fundoAntes;
            }
            RenderSettings.skybox = skyboxAntes;
            RenderSettings.fogColor = nevoaAntes;
            RenderSettings.fogStartDistance = nevoaIniAntes;
            RenderSettings.fogEndDistance = nevoaFimAntes;
            RenderSettings.ambientSkyColor = ambCeuAntes;
            RenderSettings.ambientEquatorColor = ambMeioAntes;
            RenderSettings.ambientGroundColor = ambChaoAntes;
            RenderSettings.reflectionIntensity = reflexoAntes;
            if (sol) sol.shadowStrength = 1f;
            aplicado = false;
        }

        void OnGUI()
        {
            if (!streetView || !streetView.Ativo) return;
            GUI.depth = -10;
            var escala = Mathf.Max(1f, Screen.height / 820f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(escala, escala, 1));
            var w = Screen.width / escala;
            item ??= new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 4, 4) };
            itemAtual ??= new GUIStyle(item) { fontStyle = FontStyle.Bold };
            nota ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 4, 4), wordWrap = true };
            // À esquerda do tempo do dia (TempoDoDia, em w - 298), na mesma linha da barra.
            var b = new Rect(w - 120 - 178 - 158, 26, 150, 30);
            var nome = Agora switch { Clima.Nublado => "Nublado", Clima.Chuvoso => "Chuva", _ => "Sol" };
            if (GUI.Button(b, $"Tempo: {(Escolha == 0 ? "auto, " + nome.ToLowerInvariant() : nome)}  {(aberto ? "-" : "+")}", item)) aberto = !aberto;
            if (!aberto) return;
            for (var i = 0; i < Opcoes.Length; i++)
            {
                var r = new Rect(b.x, b.yMax + 2 + i * 30, b.width, 28);
                if (GUI.Button(r, Opcoes[i], i == Escolha ? itemAtual : item))
                {
                    Escolher(i);
                    aberto = false;
                }
            }
            GUI.Box(new Rect(b.x, b.yMax + 4 + Opcoes.Length * 30, b.width, 44), $"Lua {NomeDaFase(FaseLua)}\n{LuaCheia * 100:0}% iluminada", nota);
        }
    }
}
