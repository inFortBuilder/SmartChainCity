// Os postes de iluminação da rua em volta do avatar, no modelo LED de hoje: coluna cônica de aço galvanizado com a
// base e o flange, braço curvo para a rua e a luminária chata (tipo "cobra head" LED) com o painel de LEDs embaixo.
// À noite o painel acende, o chão embaixo de cada poste recebe a mancha de luz (PocaDeLuz.shader, alongada ao longo
// da rua) e os postes mais perto do avatar ganham uma luz de verdade (spot), que ilumina o avatar, os carros e as
// árvores. Os pontos dos postes vêm da RuaViva (Calcada.PorMobiliario, os mesmos da web).
//
// PREMISSAS: coluna de 8 m (18 cm na base, 11 cm no topo), braço de 2 m subindo 40 cm, luminária de 75 x 32 x 11 cm
// inclinada 5°, LED branco neutro de 4000 K; mancha de luz de 22 x 15 m; 6 luzes de verdade (spot de 125°, alcance
// de 20 m, sem sombra), trocadas para os postes mais perto a cada 0,5 s. Acende com a noite do CicloDia, em 3 s.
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
        public int luzesReais = 6;
        public float intensidadeReal = 12f;

        public int Quantos { get; private set; }

        GameObject raiz;
        MeshFilter mfAco, mfCarcaca, mfLed, mfPoca;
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
            mfPoca = Parte("Luz no chao", poca, ShadowCastingMode.Off);
            mfPoca.GetComponent<MeshRenderer>().receiveShadows = false;
            for (var i = 0; i < luzesReais; i++)
            {
                var l = new GameObject($"Luz do poste {i}").AddComponent<Light>();
                l.transform.SetParent(raiz.transform, false);
                l.type = LightType.Spot;
                l.spotAngle = 125f;
                l.innerSpotAngle = 60f;
                l.range = 20f;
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
        public void Montar(List<Calcada.Peca> postes, float topo, float asfalto)
        {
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
                // A luz no chão: centrada embaixo da luminária, alongada ao longo da rua (lado), no asfalto e na calçada.
                var chao = new Vector3(centroLed.x, asfalto + 0.04f, centroLed.z);
                Vector3 semiRua = lado * 11f, semiTravessa = dir * 7.5f;
                p.Mancha(chao, semiRua, semiTravessa, chao, semiRua, semiTravessa);
                // Na calçada (15 cm acima): só a faixa atrás do poste, com a mesma elipse.
                var calc = new Vector3(pe.x, topo + 0.02f, pe.z) - dir * 1.5f;
                p.Mancha(calc, lado * 11f, dir * 1.6f, chao, semiRua, semiTravessa);
            }
            Trocar(mfAco, a.Gerar("Colunas", false));
            Trocar(mfCarcaca, c.Gerar("Luminarias", false));
            Trocar(mfLed, l.Gerar("Paineis LED", false));
            Trocar(mfPoca, p.Gerar("Luz no chao", true));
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
                led.SetColor("_EmissionColor", CorLed * (3.5f * acesa));
                led.SetColor("_BaseColor", Color.Lerp(new Color(0.75f, 0.77f, 0.8f), Color.white, acesa));
            }
            mfPoca.gameObject.SetActive(acesa > 0.001f);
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
            /// Um quad deitado (centro c, semi-eixos eu e ev) com o uv da elipse de luz (centro e, semi-eixos su e sv):
            /// 0,5 no centro da elipse e 0 e 1 na borda.
            /// </summary>
            public void Mancha(Vector3 c, Vector3 eu, Vector3 ev, Vector3 e, Vector3 su, Vector3 sv)
            {
                Vector3[] cantos = { c - eu - ev, c + eu - ev, c + eu + ev, c - eu + ev };
                var k = v.Count;
                foreach (var p in cantos)
                {
                    v.Add(p);
                    var d = p - e;
                    uv.Add(new Vector2(Vector3.Dot(d, su) / su.sqrMagnitude * 0.5f + 0.5f, Vector3.Dot(d, sv) / sv.sqrMagnitude * 0.5f + 0.5f));
                }
                var cima = Vector3.Dot(Vector3.Cross(cantos[1] - cantos[0], cantos[2] - cantos[0]), Vector3.up) >= 0;
                if (cima) t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
                else t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
            }

            public Mesh Gerar(string nome, bool comUv)
            {
                var m = new Mesh { name = nome, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v);
                if (comUv) m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
