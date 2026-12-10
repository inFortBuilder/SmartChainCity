// Os postes de iluminação da rua em volta do avatar, no modelo LED de hoje: coluna cônica de aço galvanizado com a
// base e o flange, braço curvo para a rua e a luminária chata (tipo "cobra head" LED) com o painel de LEDs embaixo.
// À noite o painel acende, o chão embaixo de cada poste recebe a mancha de luz (PocaDeLuz.shader, alongada ao longo
// da rua) e os postes mais perto do avatar ganham uma luz de verdade (spot), que ilumina o avatar, os carros e as
// árvores. Os pontos dos postes vêm da RuaViva (Calcada.PorMobiliario, os mesmos da web).
//
// PREMISSAS: coluna de 8 m (18 cm na base, 11 cm no topo), braço de 2 m subindo 40 cm, luminária de 75 x 32 x 11 cm
// inclinada 5°, LED branco neutro de 4000 K; mancha de luz de 22 x 15 m; 8 luzes de verdade (spot de 125°, alcance
// de 34 m e intensidade 24, sem sombra), trocadas para os postes mais perto a cada 0,5 s. Acende com a noite do CicloDia, em 3 s.
using System.Collections.Generic;
using SmartChainCity.Quarteirao;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class PostesLed : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public CicloDia ciclo;

        [Header("Materiais (criados pelo menu SmartChainCity > Montar cena de Pittsburg)")]
        [Tooltip("Aço galvanizado da coluna e do braço.")]
        public Material aco;
        [Tooltip("Carcaça da luminária (alumínio pintado de cinza).")]
        public Material carcaca;
        [Tooltip("Painel de LEDs (com a emissão ligada no material).")]
        public Material led;
        [Tooltip("A mancha de luz no chão (PocaDeLuz.shader).")]
        public Material poca;

        public const float Altura = 8f, Braco = 2f, Subida = 0.4f;
        public static readonly Color CorLed = new Color(1f, 0.93f, 0.82f);
        [Tooltip("Quantas luzes de verdade (as dos postes mais perto do avatar).")]
        public int luzesReais = 8;
        public float intensidadeReal = 24f;
        /// <summary>A mancha de luz (o material dos postes), para os faróis dos carros usarem a mesma.</summary>
        public static Material Poca { get; private set; }

        public int Quantos { get; private set; }

        GameObject raiz;
        MeshFilter mfAco, mfCarcaca, mfLed, mfPoca, mfPocaCalcada;
        Material pocaCalcada;
        // Os postes que acendem a calçada (o shader soma as elipses deles em cada ponto dela): no máximo MaxPostes.
        const int MaxPostes = 128;
        readonly Vector4[] centros = new Vector4[MaxPostes], eixos = new Vector4[MaxPostes];
        readonly List<Vector3> cabecas = new List<Vector3>();
        readonly List<Light> luzes = new List<Light>();
        float acesa, proximaTroca;

        void Awake()
        {
            raiz = new GameObject("Postes LED");
            raiz.transform.SetParent(transform, false);
            // Uma cópia do painel: acender mexe na cor, e no Editor isso gravaria no material do projeto.
            if (led) led = new Material(led);
            mfAco = Parte("Colunas", aco, ShadowCastingMode.On);
            mfCarcaca = Parte("Luminarias", carcaca, ShadowCastingMode.On);
            mfLed = Parte("Paineis LED", led, ShadowCastingMode.Off);
            Poca = poca;
            mfPoca = Parte("Luz no chao", poca, ShadowCastingMode.Off);
            mfPoca.GetComponent<MeshRenderer>().receiveShadows = false;
            // A luz na calçada: a própria malha da calçada (e do meio-fio), com a poça calculada ponto a ponto.
            if (poca)
            {
                pocaCalcada = new Material(poca) { name = "PosteLuzNaCalcada" };
                pocaCalcada.SetFloat("_Modo", 1f);
            }
            mfPocaCalcada = Parte("Luz na calcada", pocaCalcada, ShadowCastingMode.Off);
            var rc = mfPocaCalcada.GetComponent<MeshRenderer>();
            rc.receiveShadows = false;
            rc.sharedMaterials = new[] { pocaCalcada, pocaCalcada };
            for (var i = 0; i < luzesReais; i++)
            {
                var l = new GameObject($"Luz do poste {i}").AddComponent<Light>();
                l.transform.SetParent(raiz.transform, false);
                l.type = LightType.Spot;
                l.spotAngle = 125f;
                l.innerSpotAngle = 60f;
                l.range = 34f;
                l.color = CorLed;
                l.shadows = LightShadows.None;
                l.enabled = false;
                luzes.Add(l);
            }
            raiz.SetActive(false);
            Shader.SetGlobalFloat("_LuzPostes", 0f);
        }

        MeshFilter Parte(string nome, Material m, ShadowCastingMode sombra)
        {
            var go = new GameObject(nome);
            go.transform.SetParent(raiz.transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = sombra;
            return mf;
        }

        /// <summary>Monta os postes nos pontos da RuaViva (coordenadas do Three.js), no topo da calçada e no asfalto.</summary>
        public void Montar(List<Calcada.Peca> postes, float topo, float asfalto, Calcada.Grade grade = null, Mesh calcada = null)
        {
            // A poça no asfalto é plana; onde a grade diz que não há rua nem calçada (grama, fora), ela some. Embaixo da
            // calçada ela fica escondida pelo piso (o meio-fio é a borda): a calçada tem a dela, à parte.
            float? Chao(Vector3 u)
            {
                var k = grade == null ? 1 : grade.At(-u.x, u.z);
                return k >= 1 ? asfalto + 0.04f : (float?)null;
            }
            var n = 0;
            var a = new Malha();
            var c = new Malha();
            var l = new Malha();
            var p = new Malha();
            cabecas.Clear();
            foreach (var peca in postes)
            {
                var pe = CidadePittsburg.ParaUnity(peca.x, topo, peca.z);
                var dir = new Vector3(-Mathf.Sin(peca.rumo), 0, Mathf.Cos(peca.rumo));
                var lado = Vector3.Cross(Vector3.up, dir);
                // Base: chapa, a saia cônica e a coluna afinando.
                a.Caixa(pe + Vector3.up * 0.025f, dir, lado, new Vector3(0.42f, 0.05f, 0.42f));
                a.Tubo(pe + Vector3.up * 0.05f, pe + Vector3.up * 0.5f, 0.17f, 0.12f, 12);
                a.Tubo(pe + Vector3.up * 0.5f, pe + Vector3.up * Altura, 0.09f, 0.055f, 12);
                a.Tubo(pe + Vector3.up * (Altura - 0.02f), pe + Vector3.up * (Altura + 0.06f), 0.065f, 0.045f, 12);
                // O braço: sai 40 cm abaixo do topo e sobe em curva até a luminária.
                var anterior = pe + Vector3.up * (Altura - 0.4f);
                const int Gomos = 5;
                for (var i = 1; i <= Gomos; i++)
                {
                    var t = i / (float)Gomos;
                    var ponto = pe + Vector3.up * (Altura - 0.4f + Subida * Mathf.Sin(t * Mathf.PI * 0.5f)) + dir * (Braco * t);
                    a.Tubo(anterior, ponto, 0.04f, 0.04f, 8);
                    anterior = ponto;
                }
                // A luminária: corpo chato e afilado para o braço, com a frente levemente para cima.
                var inclina = Quaternion.AngleAxis(-5f, lado);
                var frente = inclina * dir;
                var cima = inclina * Vector3.up;
                var ini = anterior - frente * 0.05f;
                c.Corpo(ini, frente, cima, lado, 0.75f, 0.18f, 0.32f, 0.11f);
                // O painel de LEDs: um pouco abaixo do corpo, virado para baixo.
                var centroLed = ini + frente * 0.45f - cima * 0.062f;
                l.Placa(centroLed, frente * 0.26f, lado * 0.13f, -cima);
                cabecas.Add(centroLed - cima * 0.05f);
                // A luz no chão: a elipse embaixo da luminária, alongada ao longo da rua (lado). É uma malha que segue o
                // chão (o asfalto, o meio-fio e a calçada) e some fora da rua: sem tira reta passando por cima de nada.
                var chao = new Vector3(centroLed.x, asfalto + 0.04f, centroLed.z);
                p.Poca(chao, lado * 11f, dir * 7.5f, Chao, 0.75f);
                if (n < MaxPostes)
                {
                    centros[n] = new Vector4(chao.x, chao.y, chao.z, 0);
                    eixos[n] = new Vector4(lado.x / 11f, lado.z / 11f, dir.x / 7.5f, dir.z / 7.5f);
                    n++;
                }
            }
            Trocar(mfAco, a.Gerar("Colunas", false));
            Trocar(mfCarcaca, c.Gerar("Luminarias", false));
            Trocar(mfLed, l.Gerar("Paineis LED", false));
            Trocar(mfPoca, p.Gerar("Luz no chao", true));
            // A calçada é da RuaViva (não é destruída aqui): só a mesma malha, com a soma das poças dos postes.
            mfPocaCalcada.sharedMesh = calcada;
            if (pocaCalcada)
            {
                pocaCalcada.SetVectorArray("_Centros", centros);
                pocaCalcada.SetVectorArray("_Eixos", eixos);
                pocaCalcada.SetFloat("_N", n);
            }
            Quantos = postes.Count;
            proximaTroca = 0;
        }

        static void Trocar(MeshFilter mf, Mesh nova)
        {
            var velha = mf.sharedMesh;
            mf.sharedMesh = nova;
            if (velha) Destroy(velha);
        }

        void Update()
        {
            var ativo = streetView && streetView.Ativo;
            if (raiz.activeSelf != ativo) raiz.SetActive(ativo);
            if (!ativo) return;
            // Acende com a noite (como a fotocélula), em 3 s.
            var querAcesa = ciclo && ciclo.Noite ? 1f : 0f;
            acesa = Mathf.MoveTowards(acesa, querAcesa, Time.deltaTime / 3f);
            Shader.SetGlobalFloat("_LuzPostes", acesa);
            if (led)
            {
                led.SetColor("_EmissionColor", CorLed * (6f * acesa));
                led.SetColor("_BaseColor", Color.Lerp(new Color(0.75f, 0.77f, 0.8f), Color.white, acesa));
            }
            mfPoca.gameObject.SetActive(acesa > 0.001f);
            mfPocaCalcada.gameObject.SetActive(acesa > 0.001f && mfPocaCalcada.sharedMesh);
            if (acesa <= 0.001f)
            {
                foreach (var l in luzes) l.enabled = false;
                return;
            }
            if (Time.time >= proximaTroca)
            {
                proximaTroca = Time.time + 0.5f;
                var foco = streetView.jogador ? streetView.jogador.transform.position : Camera.main.transform.position;
                cabecas.Sort((x, y) => (x - foco).sqrMagnitude.CompareTo((y - foco).sqrMagnitude));
                for (var i = 0; i < luzes.Count; i++)
                {
                    var l = luzes[i];
                    l.enabled = i < cabecas.Count;
                    if (!l.enabled) continue;
                    l.transform.SetPositionAndRotation(cabecas[i], Quaternion.LookRotation(Vector3.down, Vector3.forward));
                }
            }
            foreach (var l in luzes) l.intensity = intensidadeReal * acesa;
        }

        // ------------------------------------------------------------ malha com uv

        sealed class Malha
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> t = new List<int>();
            readonly List<Color> cor = new List<Color>();

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 fora)
            {
                var k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                uv.Add(Vector2.zero); uv.Add(Vector2.zero); uv.Add(Vector2.zero);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), fora) >= 0) t.AddRange(new[] { k, k + 1, k + 2 });
                else t.AddRange(new[] { k, k + 2, k + 1 });
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 fora)
            {
                Tri(a, b, c, fora);
                Tri(a, c, d, fora);
            }

            /// <summary>Tubo de a até b (cônico), com as tampas.</summary>
            public void Tubo(Vector3 a, Vector3 b, float ra, float rb, int lados)
            {
                var eixo = (b - a).normalized;
                var u = Vector3.Cross(eixo, Mathf.Abs(eixo.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var w = Vector3.Cross(eixo, u);
                for (var i = 0; i < lados; i++)
                {
                    float a0 = i * Mathf.PI * 2 / lados, a1 = (i + 1) * Mathf.PI * 2 / lados;
                    var d0 = u * Mathf.Cos(a0) + w * Mathf.Sin(a0);
                    var d1 = u * Mathf.Cos(a1) + w * Mathf.Sin(a1);
                    var fora = (d0 + d1).normalized;
                    Quad(a + d0 * ra, a + d1 * ra, b + d1 * rb, b + d0 * rb, fora);
                    Tri(b, b + d0 * rb, b + d1 * rb, eixo);
                    Tri(a, a + d1 * ra, a + d0 * ra, -eixo);
                }
            }

            public void Caixa(Vector3 centro, Vector3 frente, Vector3 lado, Vector3 tamanho)
            {
                Corpo(centro - frente * tamanho.z / 2, frente, Vector3.up, lado, tamanho.z, tamanho.x, tamanho.x, tamanho.y);
            }

            /// <summary>Corpo de seção retangular, de `ini` para a frente, com a largura indo de `l0` a `l1`.</summary>
            public void Corpo(Vector3 ini, Vector3 frente, Vector3 cima, Vector3 lado, float comprimento, float l0, float l1, float altura)
            {
                var fim = ini + frente * comprimento;
                Vector3 P(Vector3 o, float l, float sx, float sy) => o + lado * (l / 2 * sx) + cima * (altura / 2 * sy);
                Vector3 a0 = P(ini, l0, -1, -1), a1 = P(ini, l0, 1, -1), a2 = P(ini, l0, 1, 1), a3 = P(ini, l0, -1, 1);
                Vector3 b0 = P(fim, l1, -1, -1), b1 = P(fim, l1, 1, -1), b2 = P(fim, l1, 1, 1), b3 = P(fim, l1, -1, 1);
                Quad(a0, a1, a2, a3, -frente);
                Quad(b0, b1, b2, b3, frente);
                Quad(a3, a2, b2, b3, cima);
                Quad(a0, a1, b1, b0, -cima);
                Quad(a1, b1, b2, a2, lado);
                Quad(a0, b0, b3, a3, -lado);
            }

            /// <summary>Uma placa (um lado só), virada para `fora`.</summary>
            public void Placa(Vector3 c, Vector3 eu, Vector3 ev, Vector3 fora)
            {
                Quad(c - eu - ev, c + eu - ev, c + eu + ev, c - eu + ev, fora);
            }

            /// <summary>
            /// A poça de luz em grade (passo em m), centrada em c, com os semieixos su e sv: cada vértice no chão que
            /// `altura` dá; onde ela não dá chão (fora da rua), a força (a do vértice) é zero.
            /// </summary>
            public void Poca(Vector3 c, Vector3 su, Vector3 sv, System.Func<Vector3, float?> altura, float passo)
            {
                var nu = Mathf.CeilToInt(2 * su.magnitude / passo);
                var nv = Mathf.CeilToInt(2 * sv.magnitude / passo);
                var k = v.Count;
                var forca = new List<float>();
                for (var j = 0; j <= nv; j++)
                    for (var i = 0; i <= nu; i++)
                    {
                        var a = i / (float)nu * 2 - 1;
                        var b = j / (float)nv * 2 - 1;
                        var p = c + su * a + sv * b;
                        var h = altura(p);
                        p.y = h ?? c.y;
                        v.Add(p);
                        uv.Add(new Vector2(a * 0.5f + 0.5f, b * 0.5f + 0.5f));
                        cor.Add(new Color(1, 1, 1, h.HasValue ? 1 : 0));
                        forca.Add(h.HasValue ? 1 : 0);
                    }
                for (var j = 0; j < nv; j++)
                    for (var i = 0; i < nu; i++)
                    {
                        var o = j * (nu + 1) + i;
                        // Só os quadrados com algum chão (e dentro da elipse): menos triângulos.
                        if (forca[o] + forca[o + 1] + forca[o + nu + 1] + forca[o + nu + 2] == 0) continue;
                        var q = k + o;
                        t.AddRange(new[] { q, q + nu + 1, q + 1, q + 1, q + nu + 1, q + nu + 2 });
                    }
            }

            public Mesh Gerar(string nome, bool comUv)
            {
                var m = new Mesh { name = nome, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v);
                if (comUv) m.SetUVs(0, uv);
                if (cor.Count == v.Count) m.SetColors(cor);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
