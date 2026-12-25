// O Aeroporto de Pittsburg, no vão livre ao sul do Parque Ecológico (sem lote, sítio nem rua embaixo: 450 m × 1.900 m em
// volta de (-448; 7104), conferido com o lotes.bin, o rural.json e as ruas do cidade.glb).
// Montado em código, no chão da cidade (o terreno fica plano embaixo, CidadePittsburg.Reserva):
// - a pista de pouso (1.700 m × 45 m, de norte a sul) com as faixas de cabeceira, o eixo tracejado, as bordas e as luzes;
// - a pista de táxi paralela (amarela, com as luzes azuis) e as três ligações com a pista de pouso;
// - o pátio de concreto das aeronaves, ao lado das pontes de embarque, com os postes altos;
// - o terminal: o modelo do CGTrader (fora do git, em Assets/_ThirdParty/CGTrader/Aeroporto/Resources, preparado pelo
//   MontarAeroporto do Editor). Sem ele, o resto do aeroporto aparece do mesmo jeito;
// - o estacionamento na frente do terminal e o acesso pela rua do parque (o carro do jogador anda nos dois, e na pista).
// À noite (CicloDia), acendem as luzes da pista e os postes do pátio, com a câmera a até 2,5 km.
//
// PREMISSAS: a escala do terminal (180 m de lado: as pontes de embarque com ~50 m); as pontes viradas para o pátio
// (oeste); o chão no plano das ruas, como o Centro de Convenções.
using System;
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class Aeroporto : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public RegiaoCidade regiao;

        public static Aeroporto Atual { get; private set; }

        // ------------------------------------------------------------ o lugar (na web: x, z; z cresce para o sul)

        /// <summary>A área do aeroporto (sem lote, sítio nem rua), plana: o centro e o tamanho (m).</summary>
        public static readonly Vector2 Centro = new Vector2(-448f, 7104f);
        public static readonly Vector2 Tamanho = new Vector2(450f, 1900f);

        /// <summary>Um retângulo na web (x0..x1, z0..z1).</summary>
        public readonly struct Faixa
        {
            public readonly float x0, x1, z0, z1;
            public Faixa(float x0, float x1, float z0, float z1) { this.x0 = x0; this.x1 = x1; this.z0 = z0; this.z1 = z1; }
            public bool Tem(float x, float z, float folga = 0) => x >= x0 - folga && x <= x1 + folga && z >= z0 - folga && z <= z1 + folga;
            public float Cx => (x0 + x1) / 2;
            public float Cz => (z0 + z1) / 2;
        }

        public static readonly Faixa PistaPouso = new Faixa(-632.5f, -587.5f, 6300f, 8000f);
        public static readonly Faixa PistaTaxi = new Faixa(-541.5f, -518.5f, 6250f, 7960f);
        public static readonly Faixa[] Ligacoes =
        {
            new Faixa(-588f, -541f, 6300f, 6323f),
            new Faixa(-588f, -541f, 7140f, 7163f),
            new Faixa(-588f, -541f, 7937f, 7960f),
        };
        public static readonly Faixa Patio = new Faixa(-519f, -416f, 6195f, 6470f);
        /// <summary>O terminal (o modelo de 180 m de lado): o centro.</summary>
        public static readonly Vector2 Terminal = new Vector2(-330f, 6332f);
        public const float LadoTerminal = 180f;
        public static readonly Faixa Estacionamento = new Faixa(-416f, -246f, 6166f, 6236f);
        /// <summary>O acesso: da rua do parque (que passa em z ≈ 6030) até o estacionamento.</summary>
        public static readonly Faixa Acesso = new Faixa(-339f, -321f, 6032.5f, 6168f);
        /// <summary>O piso em volta do terminal, do estacionamento ao pátio (a pé: o carro não entra).</summary>
        public static readonly Faixa Calcadao = new Faixa(-416f, -240f, 6236f, 6430f);
        /// <summary>A boca do acesso na rua (só o lado do aeroporto; o do parque segue com a calçada): sem calçada, árvore nem poste (os carros entram por ela).</summary>
        public static readonly Faixa Boca = new Faixa(-345f, -315f, 6026f, 6050f);

        /// <summary>As áreas planas (CidadePittsburg.Reserva): a do aeroporto e a do acesso. Centro (web), largura, profundidade.</summary>
        public static IEnumerable<(Vector2 c, float w, float d)> Reservas()
        {
            yield return (Centro, Tamanho.x, Tamanho.y);
            yield return (new Vector2(Acesso.Cx, Acesso.Cz), Acesso.x1 - Acesso.x0, Acesso.z1 - Acesso.z0);
        }

        public static bool NaBoca(float x, float z) => Boca.Tem(x, z);

        /// <summary>O chão de carro do aeroporto: o acesso, o estacionamento, o pátio e as pistas.</summary>
        public static bool Dirigivel(float x, float z)
        {
            // O acesso entra 8 m na rua: o asfalto dela passa um pouco do índice das ruas, e o carro não pode travar no vão.
            if ((x >= Acesso.x0 && x <= Acesso.x1 && z >= Acesso.z0 - 8f && z <= Acesso.z1) || Estacionamento.Tem(x, z) || Patio.Tem(x, z) || PistaPouso.Tem(x, z) || PistaTaxi.Tem(x, z)) return true;
            foreach (var l in Ligacoes) if (l.Tem(x, z)) return true;
            return false;
        }

        // ------------------------------------------------------------ alturas (Unity)

        /// <summary>O chão do aeroporto: o asfalto do acesso no nível da rua; as pistas e o pátio, um pouco acima.</summary>
        const float Base = CidadePittsburg.AlturaRuas - 0.4f, Asfalto = CidadePittsburg.AlturaRuas + 0.01f, Pintura = Asfalto + 0.012f;

        /// <summary>O terminal (null sem o modelo).</summary>
        public Transform Predio { get; private set; }

        void Awake() => Atual = this;

        void OnDestroy()
        {
            if (Atual == this) Atual = null;
        }

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            while (regiao && !regiao.Pronto) yield return null;
            cubo = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var raiz = new GameObject("Aeroporto").transform;
            raiz.SetParent(transform, false);
            colisores = new GameObject("Colisores").transform;
            colisores.SetParent(raiz, false);
            Montar(raiz);
            Terminal3D(raiz);
            Debug.Log($"[Aeroporto] pista de {PistaPouso.z1 - PistaPouso.z0:0} m, pátio, estacionamento e {luzes.Count} luzes; terminal {(Predio ? "do modelo" : "ausente (rode SmartChainCity/Montar aeroporto)")}.");
        }

        // ------------------------------------------------------------ a montagem

        void Montar(Transform raiz)
        {
            var asfalto = Cor("Asfalto do aeroporto", CidadePittsburg.CorAsfalto, 0.15f);
            var pistaCor = Cor("Pista de pouso", CidadePittsburg.CorAsfalto * 0.82f, 0.12f);
            var concreto = Cor("Concreto do pátio", new Color(0.66f, 0.66f, 0.63f), 0.2f);
            var branco = Cor("Pintura branca", new Color(0.93f, 0.93f, 0.9f), 0.3f);
            var amarelo = Cor("Pintura amarela", new Color(0.95f, 0.76f, 0.12f), 0.3f);
            var metal = Cor("Metal", new Color(0.42f, 0.44f, 0.46f), 0.55f);
            luzAzul = Cor("Luz azul da pista de táxi", new Color(0.2f, 0.35f, 0.9f), 0.6f, Color.black);

            // O chão: as placas (com 40 cm de espessura, para não sumir no terreno).
            Placa(Acesso, Asfalto, asfalto, true);
            Placa(Estacionamento, Asfalto, asfalto, true);
            Placa(Patio, Asfalto + 0.02f, concreto, true);
            Placa(Calcadao, Asfalto + 0.015f, concreto, true);
            Placa(PistaTaxi, Asfalto + 0.01f, asfalto, true);
            foreach (var l in Ligacoes) Placa(l, Asfalto + 0.005f, asfalto, true);
            Placa(PistaPouso, Asfalto + 0.03f, pistaCor, true);

            // A pista de pouso: as bordas, o eixo tracejado, as faixas de cabeceira e as da zona de toque.
            var p = PistaPouso;
            var yp = Asfalto + 0.03f + 0.012f;
            Pinta(p.x0 + 0.6f, p.x0 + 1.5f, p.z0, p.z1, yp, branco);
            Pinta(p.x1 - 1.5f, p.x1 - 0.6f, p.z0, p.z1, yp, branco);
            for (var z = p.z0 + 90f; z + 30f < p.z1 - 90f; z += 50f) Pinta(p.Cx - 0.45f, p.Cx + 0.45f, z, z + 30f, yp, branco);
            foreach (var (z0, dir) in new[] { (p.z0, 1f), (p.z1, -1f) })
            {
                // As teclas de piano da cabeceira: 6 de cada lado do eixo, de 30 m.
                for (var k = 0; k < 6; k++)
                {
                    var o = 3f + k * 3.3f;
                    var za = z0 + dir * 6f;
                    var zb = z0 + dir * 36f;
                    Pinta(p.Cx + o, p.Cx + o + 1.8f, Mathf.Min(za, zb), Mathf.Max(za, zb), yp, branco);
                    Pinta(p.Cx - o - 1.8f, p.Cx - o, Mathf.Min(za, zb), Mathf.Max(za, zb), yp, branco);
                }
                // A faixa de cabeceira e as marcas da zona de toque (aos 150 m e aos 300 m).
                Pinta(p.x0 + 2f, p.x1 - 2f, Mathf.Min(z0 + dir * 2f, z0 + dir * 3.8f), Mathf.Max(z0 + dir * 2f, z0 + dir * 3.8f), yp, branco);
                foreach (var d in new[] { 150f, 300f })
                {
                    float za = z0 + dir * d, zb = z0 + dir * (d + 22f);
                    Pinta(p.Cx + 6f, p.Cx + 9f, Mathf.Min(za, zb), Mathf.Max(za, zb), yp, branco);
                    Pinta(p.Cx - 9f, p.Cx - 6f, Mathf.Min(za, zb), Mathf.Max(za, zb), yp, branco);
                }
            }

            // A pista de táxi: o eixo amarelo contínuo, que segue pelas ligações até o eixo da pista de pouso.
            var t = PistaTaxi;
            var yt = Asfalto + 0.01f + 0.012f;
            Pinta(t.Cx - 0.2f, t.Cx + 0.2f, t.z0, t.z1, yt, amarelo);
            foreach (var l in Ligacoes) Pinta(p.Cx, t.Cx, l.Cz - 0.2f, l.Cz + 0.2f, Asfalto + 0.005f + 0.012f, amarelo);
            // Do pátio para a pista de táxi, nas duas pontas do pátio.
            foreach (var z in new[] { Patio.z0 + 30f, Patio.z1 - 30f }) Pinta(t.Cx, Patio.x0 + 40f, z - 0.2f, z + 0.2f, Asfalto + 0.02f + 0.012f, amarelo);

            // O pátio: as linhas de parada das aeronaves (em frente às pontes) e a faixa de serviço.
            var ya = Asfalto + 0.02f + 0.012f;
            Pinta(Patio.x1 - 12f, Patio.x1 - 11.6f, Patio.z0 + 4f, Patio.z1 - 4f, ya, branco);
            foreach (var z in new[] { Terminal.y - 38f, Terminal.y + 38f })
                Pinta(Patio.x0 + 30f, Patio.x1 - 14f, z - 0.2f, z + 0.2f, ya, amarelo);

            // O estacionamento: as vagas (2,5 m × 5 m) em duas fileiras de frente uma para a outra, com o corredor no meio.
            var e = Estacionamento;
            var ye = Asfalto + 0.012f;
            foreach (var (z0, z1) in new[] { (e.z0 + 4f, e.z0 + 9f), (e.z1 - 9f, e.z1 - 4f) })
            {
                for (var x = e.x0 + 6f; x <= e.x1 - 6f; x += 2.5f)
                {
                    if (Mathf.Abs(x - Acesso.Cx) < 12f) continue; // a entrada do acesso
                    Pinta(x - 0.06f, x + 0.06f, z0, z1, ye, branco);
                }
            }
            Pinta(Acesso.x0 + 0.3f, Acesso.x0 + 0.45f, Acesso.z0 + 20f, Acesso.z1, ye, branco);
            Pinta(Acesso.x1 - 0.45f, Acesso.x1 - 0.3f, Acesso.z0 + 20f, Acesso.z1, ye, branco);
            for (var z = Acesso.z0 + 22f; z < Acesso.z1 - 4f; z += 8f) Pinta(Acesso.Cx - 0.07f, Acesso.Cx + 0.07f, z, z + 4f, ye, amarelo);

            // As luzes da pista de pouso (brancas, a cada 60 m) e da pista de táxi (azuis, a cada 45 m).
            for (var z = p.z0; z <= p.z1 + 0.1f; z += 60f)
                foreach (var x in new[] { p.x0 - 1.5f, p.x1 + 1.5f })
                    Caixa(x - 0.25f, x + 0.25f, Asfalto, Asfalto + 0.45f, z - 0.25f, z + 0.25f, Luz, false);
            for (var z = t.z0; z <= t.z1 + 0.1f; z += 45f)
                foreach (var x in new[] { t.x0 - 1f, t.x1 + 1f })
                    Caixa(x - 0.2f, x + 0.2f, Asfalto, Asfalto + 0.35f, z - 0.2f, z + 0.2f, luzAzul, false);

            // Os postes altos do pátio (25 m, com quatro refletores) e os do estacionamento (10 m).
            foreach (var z in new[] { Patio.z0 + 20f, Patio.Cz, Patio.z1 - 20f })
                Poste(raiz, Patio.x0 + 6f, z, 25f, metal, 120f, 2200f);
            // Do lado do terminal, longe das duas pontes de embarque.
            foreach (var z in new[] { Terminal.y - 100f, Terminal.y + 88f })
                Poste(raiz, Calcadao.x0 + 2f, z, 25f, metal, 120f, 2200f);
            for (var x = e.x0 + 20f; x < e.x1; x += 42f)
                Poste(raiz, x, e.Cz, 10f, metal, 45f, 500f);
            foreach (var z in new[] { Acesso.z0 + 40f, Acesso.z0 + 90f })
                Poste(raiz, Acesso.x1 + 1.5f, z, 10f, metal, 45f, 400f);
            // A fachada do terminal: a da frente (norte) por refletores no chão e a torre, por dois na cobertura do térreo.
            for (var x = -396f; x <= -270f; x += 21f) Refletor(raiz, new Vector3(x, Asfalto + 0.5f, 6238f), new Vector3(x, Asfalto + 11f, 6246f), 100f, 45f, 260f);
            foreach (var (de, para) in new[] { (new Vector3(-353f, 17f, 6286f), new Vector3(-353f, 60f, 6309f)), (new Vector3(-372f, 17f, 6360f), new Vector3(-353f, 60f, 6350f)) })
                Refletor(raiz, de, para, 90f, 90f, 2500f);

            Juntar(raiz, new[] { branco, amarelo, Luz, luzAzul });
        }

        /// <summary>A placa do chão (asfalto ou concreto), de Base até `topo`.</summary>
        void Placa(Faixa f, float topo, Material m, bool colide) => Caixa(f.x0, f.x1, Base, topo, f.z0, f.z1, m, colide);

        /// <summary>A pintura no chão (sem colisor), de 1,2 cm.</summary>
        void Pinta(float x0, float x1, float z0, float z1, float y, Material m) => Caixa(Mathf.Min(x0, x1), Mathf.Max(x0, x1), y - 0.012f, y, z0, z1, m, false);

        /// <summary>O poste com o refletor: o pé de concreto, a coluna, a cabeça e um spot para baixo.</summary>
        void Poste(Transform raiz, float x, float z, float alto, Material metal, float alcance, float intensidade)
        {
            var g = alto > 15f ? 0.3f : 0.11f;
            Caixa(x - g, x + g, Asfalto, Asfalto + alto, z - g, z + g, metal);
            var y = Asfalto + alto;
            var cabeca = alto > 15f ? 1.6f : 0.4f;
            Caixa(x - cabeca, x + cabeca, y - 0.5f, y, z - cabeca, z + cabeca, metal, false);
            Caixa(x - cabeca * 0.85f, x + cabeca * 0.85f, y - 0.62f, y - 0.5f, z - cabeca * 0.85f, z + cabeca * 0.85f, Luz, false);
            Refletor(raiz, new Vector3(x, y - 0.8f, z), new Vector3(x, 0, z), alto > 15f ? 140f : 150f, alcance, intensidade);
        }

        /// <summary>Um spot de `de` para `para` (web: x, z; altura do Unity), aceso só à noite.</summary>
        void Refletor(Transform raiz, Vector3 de, Vector3 para, float angulo, float alcance, float intensidade)
        {
            var l = new GameObject("Refletor").AddComponent<Light>();
            l.transform.SetParent(raiz, false);
            var dir = CidadePittsburg.ParaUnity(para.x, para.y, para.z) - CidadePittsburg.ParaUnity(de.x, de.y, de.z);
            l.transform.SetLocalPositionAndRotation(CidadePittsburg.ParaUnity(de.x, de.y, de.z),
                Quaternion.LookRotation(dir, Mathf.Abs(dir.normalized.y) > 0.99f ? Vector3.forward : Vector3.up));
            l.type = LightType.Spot;
            l.spotAngle = angulo;
            l.innerSpotAngle = l.spotAngle * 0.6f;
            l.range = alcance;
            l.intensity = intensidade;
            l.color = PostesLed.CorLed;
            l.shadows = LightShadows.None;
            l.enabled = false;
            luzes.Add(l);
        }

        /// <summary>O terminal: o prefab do Resources (o modelo de fora do git), virado com as pontes para o pátio.</summary>
        void Terminal3D(Transform raiz)
        {
            var prefab = Resources.Load<GameObject>("AeroportoTerminal");
            if (!prefab) return;
            var go = Instantiate(prefab, raiz);
            go.name = "Terminal";
            go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(Terminal.x, CidadePittsburg.AlturaRuas, Terminal.y), Quaternion.identity);
            // Longe, o modelo some: a alguns quilômetros já não se vê.
            var grupo = go.AddComponent<LODGroup>();
            grupo.SetLODs(new[] { new LOD(0.02f, go.GetComponentsInChildren<Renderer>()) });
            grupo.RecalculateBounds();
            Predio = go.transform;
        }

        // ------------------------------------------------------------ as peças, a junção e a luz da noite

        readonly Dictionary<Material, List<CombineInstance>> partes = new Dictionary<Material, List<CombineInstance>>();
        readonly List<Light> luzes = new List<Light>();
        Mesh cubo;
        Transform colisores;
        Material luz, luzAzul;
        CicloDia ciclo;
        bool acesa;
        float proximaOlhada;

        Material Cor(string nome, Color cor, float liso, Color? brilho = null)
        {
            var m = regiao && regiao.materialBase ? new Material(regiao.materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = nome;
            m.SetTexture("_BaseMap", null);
            m.mainTexture = null;
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", liso);
            if (brilho.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", brilho.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return m;
        }

        /// <summary>A luz das bordas da pista e dos postes: apagada de dia, acesa à noite (Update).</summary>
        Material Luz => luz ? luz : luz = Cor("Luz do aeroporto", new Color(0.88f, 0.88f, 0.84f), 0.6f, Color.black);

        /// <summary>A caixa pelos limites na web (x, z) e na altura do Unity (y); com `colide`, um colisor.</summary>
        void Caixa(float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool colide = true)
        {
            // Na web o x cresce para o leste; no Unity, para o oeste (ParaUnity).
            var c = CidadePittsburg.ParaUnity((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
            var tam = new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), Mathf.Abs(z1 - z0));
            if (!partes.TryGetValue(m, out var l)) partes[m] = l = new List<CombineInstance>();
            l.Add(new CombineInstance { mesh = cubo, transform = Matrix4x4.TRS(c, Quaternion.identity, tam) });
            if (!colide) return;
            var go = new GameObject("Colisor");
            go.transform.SetParent(colisores, false);
            go.transform.localPosition = c;
            go.AddComponent<BoxCollider>().size = tam;
        }

        /// <summary>As peças de cada material numa malha só; as pinturas e as luzes sem sombra.</summary>
        void Juntar(Transform raiz, Material[] semSombra)
        {
            foreach (var kv in partes)
            {
                var malha = new Mesh { name = kv.Key.name, indexFormat = IndexFormat.UInt32 };
                malha.CombineMeshes(kv.Value.ToArray(), true, true);
                malha.RecalculateBounds();
                var go = new GameObject(kv.Key.name);
                go.transform.SetParent(raiz, false);
                go.AddComponent<MeshFilter>().sharedMesh = malha;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = Array.IndexOf(semSombra, kv.Key) >= 0 ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            partes.Clear();
        }

        void Update()
        {
            if (Time.time < proximaOlhada || luzes.Count == 0) return;
            proximaOlhada = Time.time + 0.5f;
            if (!ciclo) ciclo = FindAnyObjectByType<CicloDia>();
            var cam = Camera.main;
            var perto = cam && (new Vector2(-cam.transform.position.x, cam.transform.position.z) - Centro).sqrMagnitude < 2500f * 2500f;
            var quer = perto && ciclo && ciclo.Noite;
            if (quer == acesa) return;
            acesa = quer;
            foreach (var l in luzes) l.enabled = quer;
            if (luz) luz.SetColor("_EmissionColor", quer ? (Color)PostesLed.CorLed * 2.4f : Color.black);
            if (luzAzul) luzAzul.SetColor("_EmissionColor", quer ? new Color(0.02f, 0.12f, 1f) * 2f : Color.black);
        }
    }
}
