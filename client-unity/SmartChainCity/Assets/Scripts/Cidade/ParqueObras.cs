// As obras do Parque Ecológico (a outra metade do ParqueCidade): a praça do chafariz com os canteiros e a escadaria,
// a praça da entrada com a escultura, os espelhos d'água, o lago (a água, a mureta, a ilha com o gazebo e a ponte), as
// pracinhas com gazebo e os equipamentos (anfiteatro, pista de skate, cachorródromo, academia, mirante).
//
// Tudo nas coordenadas do Three.js, dentro do pai espelhado (ParqueCidade.espelho); as alturas são as do mundo.
//
// PREMISSAS: chafariz com bacia de 8 m de raio e jatos de partícula (o do meio com ~5 m); escadaria de 6 degraus de
// 45 cm; espelhos com borda de granito de 30 cm; gazebo hexagonal de 4,2 m de raio com o telhado de vidro; ponte de
// madeira de 2,6 m de largura com um arco de 45 cm; mureta invisível de 1,1 m em volta da água.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public partial class ParqueCidade
    {
        readonly List<Vector4> canteirosPraca = new List<Vector4>();

        /// <summary>
        /// O chão onde as coisas pousam: o topo das obras (a praça, os canteiros, os pisos dos equipamentos) ou o terreno.
        /// </summary>
        float Chao(float x, float z)
        {
            var p = dados.praca;
            if (p != null && p.raio > 0)
            {
                var d = Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z));
                if (d < p.raio)
                {
                    var a = Mathf.Atan2(x - p.x, z - p.z);
                    foreach (var c in canteirosPraca)
                        if (d >= c.x && d <= c.y && Mathf.DeltaAngle(a * Mathf.Rad2Deg, (c.z + c.w) / 2 * Mathf.Rad2Deg) <= (c.w - c.z) / 2 * Mathf.Rad2Deg)
                            return Base + p.altura + 0.42f;
                    return Base + p.altura + 0.08f;
                }
            }
            foreach (var r in dados.recursos)
            {
                if (r.tipo == "lago" || r.tipo == "praca" || r.tipo == "pets") continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(r.x, r.z)) < r.raio) return Base + r.altura + 0.08f;
            }
            return Altura(x, z);
        }

        void Obras(object raw)
        {
            foreach (var c in Servicos.Json.Lista(raw, "praca.canteiros"))
                if (c is List<object> l && l.Count >= 4) canteirosPraca.Add(new Vector4(F(l[0]), F(l[1]), F(l[2]), F(l[3])));
            var entradas = Linha(Servicos.Json.Em(raw, "entradas"));
            if (dados.praca != null && dados.praca.raio > 0) MontarPraca(dados.praca, entradas.Count > 0 ? entradas[0] : (Vector2?)null);
            Espelhos(Servicos.Json.Lista(raw, "espelhos"));
            if (contornoLago.Count > 2) MontarLago(raw);
            // De frente para o meio do parque (a entrada do equipamento).
            var meio = new Vector2(x0 + largura * celula / 2, z0 + altura * celula / 2);
            foreach (var r in dados.recursos)
            {
                var c = new Vector3(r.x, Base + r.altura, r.z);
                var rumo = Mathf.Atan2(meio.x - r.x, meio.y - r.z);
                switch (r.tipo)
                {
                    case "anfiteatro": Anfiteatro(c, r.raio, rumo); break;
                    case "skate": Skate(c, r.raio, rumo); break;
                    case "pets": Pets(c, r.raio, rumo); break;
                    case "academia": Academia(c, r.raio, rumo); break;
                    case "mirante": Mirante(c, r.raio); break;
                    case "gazebo":
                        Piso("Pracinha do gazebo", c, r.raio, matPiso);
                        Gazebo(c + Vector3.up * 0.08f, rumo);
                        break;
                }
            }
        }

        // ------------------------------------------------------------ a praça do chafariz

        void MontarPraca(Praca p, Vector2? entrada)
        {
            var c = new Vector3(p.x, Base + p.altura, p.z);
            Piso("Praça do chafariz (piso)", c, p.raio, matPiso);
            // Os canteiros: blocos de granito em arco, com a terra por cima (as plantas vêm do parque.json).
            var granito = new Malha();
            var terra = new Malha();
            foreach (var k in canteirosPraca)
            {
                granito.Coroa(c, k.x, k.y, 0.05f, 0.4f, k.z, k.w);
                terra.Coroa(c, k.x + 0.2f, k.y - 0.2f, 0.4f, 0.42f, k.z + 0.2f / k.x, k.w - 0.2f / k.x);
            }
            Finalizar("Praça do chafariz (canteiros)", granito, matGranito, true);
            Finalizar("Praça do chafariz (terra)", terra, matTerra, false);
            Chafariz(c + Vector3.up * 0.08f, p.chafariz > 0 ? p.chafariz : 8f);
            if (p.escadaria > 0) Escadaria(c, p.raio, p.altura, p.rumo);
            if (entrada.HasValue) Entrada(entrada.Value, p.rumo);
        }

        /// <summary>O chafariz: a bacia redonda de granito, a fonte de duas taças no meio e os jatos (o do meio e o anel).</summary>
        void Chafariz(Vector3 c, float rb)
        {
            var g = new Malha();
            g.Coroa(c, rb - 0.45f, rb, -0.5f, 0.55f, 0, Mathf.PI * 2, 64);
            g.Cilindro(c + Vector3.up * 0.3f, c + Vector3.up * 1.2f, 1f, 16);
            g.Coroa(c, 0.9f, 2.4f, 1.2f, 1.45f, 0, Mathf.PI * 2, 32);
            g.Cilindro(c + Vector3.up * 1.2f, c + Vector3.up * 2.6f, 0.35f, 12);
            g.Coroa(c, 0.3f, 1.3f, 2.6f, 2.8f, 0, Mathf.PI * 2, 24);
            g.Cilindro(c + Vector3.up * 2.8f, c + Vector3.up * 3.3f, 0.18f, 10);
            g.Bolha(c + Vector3.up * 3.4f, new Vector3(0.22f, 0.22f, 0.22f), 3, 8, 5);
            Finalizar("Chafariz", g, matGranito, true);
            var agua = new Malha();
            agua.Disco(c, rb - 0.45f, 0.4f, 0.35f, 64);
            agua.Disco(c, 2.25f, 1.47f, 1.46f, 32);
            agua.Disco(c, 1.15f, 2.82f, 2.81f, 24);
            var a = Finalizar("Chafariz (água)", agua, matAguaClara, false);
            if (a) a.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            // A mureta invisível: o avatar não entra na bacia.
            var muro = new Malha();
            muro.Coroa(c, rb - 0.1f, rb, 0.5f, 1.5f, 0, Mathf.PI * 2, 32);
            Colisor("Chafariz (mureta)", muro);
            // Os jatos: o do meio sobe ~5 m; os doze do anel saem da água e caem para dentro.
            Jato(c + Vector3.up * 3.4f, Vector3.up, 10f, 160, 0.4f, 2.1f);
            for (var k = 0; k < 12; k++)
            {
                var ang = k * Mathf.PI * 2 / 12;
                var radial = new Vector3(Mathf.Sin(ang), 0, Mathf.Cos(ang));
                Jato(c + radial * (rb - 1.4f) + Vector3.up * 0.42f, (-radial * 0.5f + Vector3.up * 0.86f).normalized, 6f, 50, 0.25f, 1.5f);
            }
        }

        static Texture2D gota;

        /// <summary>Um jato d'água (partículas que sobem e caem pela gravidade); `p` e `dir` na web.</summary>
        void Jato(Vector3 p, Vector3 dir, float vel, float taxa, float tam, float vida)
        {
            if (!materialParticula) return;
            if (!gota)
            {
                // A gota: um círculo branco com a borda suave.
                const int n = 32;
                gota = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Gota" };
                var px = new Color[n * n];
                for (var y = 0; y < n; y++)
                    for (var x = 0; x < n; x++)
                    {
                        var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                        px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(1 - d) * Mathf.Clamp01(1 - d));
                    }
                gota.SetPixels(px);
                gota.Apply();
                materialParticula = new Material(materialParticula);
                materialParticula.SetTexture("_BaseMap", gota);
                materialParticula.mainTexture = gota;
            }
            var go = new GameObject("Jato");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Mundo(p.x, p.y, p.z), Quaternion.LookRotation(new Vector3(-dir.x, dir.y, dir.z)));
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startSpeed = new ParticleSystem.MinMaxCurve(vel * 0.9f, vel);
            main.startLifetime = vida;
            main.startSize = new ParticleSystem.MinMaxCurve(tam * 0.6f, tam);
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.CeilToInt(taxa * vida * 1.3f);
            main.startColor = new Color(0.88f, 0.95f, 1f, 0.6f);
            var em = ps.emission;
            em.rateOverTime = taxa;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 2.5f;
            sh.radius = 0.05f;
            var cor = ps.colorOverLifetime;
            cor.enabled = true;
            var gr = new Gradient();
            gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0.7f, 0), new GradientAlphaKey(0.5f, 0.7f), new GradientAlphaKey(0, 1) });
            cor.color = gr;
            var tamanho = ps.sizeOverLifetime;
            tamanho.enabled = true;
            tamanho.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.5f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = materialParticula;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>A escadaria do eixo: seis degraus de granito da praça até o eixo, com as muretas dos lados.</summary>
        void Escadaria(Vector3 c, float raio, float alt, float rumo)
        {
            var u = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            const int n = 6;
            const float piso = 0.45f, meia = 4.6f;
            var topo = alt + 0.08f;
            var espelhoDegrau = topo / (n + 1);
            var m = new Malha();
            for (var k = 0; k < n; k++)
            {
                var t = topo - espelhoDegrau * (k + 1);
                var centro = new Vector3(c.x, 0, c.z) - u * (raio - 0.1f + (k + 0.5f) * piso);
                m.Caixa(new Vector3(centro.x, Base + (t - 1f) / 2f, centro.z), new Vector3(meia, (t + 1f) / 2f, piso / 2f), rumo);
            }
            // As muretas: do pé da escadaria até dentro da praça, 30 cm acima dela.
            foreach (var s in new[] { -1f, 1f })
            {
                var lado = new Vector3(u.z, 0, -u.x) * (meia + 0.2f) * s;
                var centro = new Vector3(c.x, 0, c.z) - u * (raio - 0.6f + n * piso / 2f) + lado;
                m.Caixa(new Vector3(centro.x, Base + (topo + 0.3f - 1f) / 2f, centro.z), new Vector3(0.2f, (topo + 0.3f + 1f) / 2f, (n * piso + 1f) / 2f), rumo);
            }
            Finalizar("Escadaria", m, matGranito, true);
        }

        /// <summary>A praça da entrada: um piso redondo no começo do eixo, com a escultura escura no meio (como a foto).</summary>
        void Entrada(Vector2 e, float rumo)
        {
            var u = new Vector2(Mathf.Sin(rumo), Mathf.Cos(rumo));
            var p = e + u * 7f;
            var c = new Vector3(p.x, Altura(p.x, p.y), p.y);
            Piso("Praça da entrada", c, 7f, matPiso);
            var pedestal = new Malha();
            pedestal.Caixa(c + Vector3.up * 0.35f, new Vector3(0.7f, 0.27f, 0.7f), rumo);
            Finalizar("Escultura (pedestal)", pedestal, matGranito, true);
            var esc = new Malha();
            esc.Bolha(c + new Vector3(0, 1.05f, 0), new Vector3(0.45f, 0.45f, 0.4f), 41, 12, 8);
            esc.Bolha(c + new Vector3(0.06f, 1.75f, 0.03f), new Vector3(0.36f, 0.42f, 0.32f), 42, 12, 8);
            esc.Bolha(c + new Vector3(-0.04f, 2.35f, 0), new Vector3(0.24f, 0.28f, 0.22f), 43, 12, 8);
            Finalizar("Escultura", esc, matEscultura, true);
        }

        /// <summary>Os espelhos d'água do eixo das águas: [x, z, comprimento, largura, rumo, ordem, altura] do parque.json.</summary>
        void Espelhos(List<object> lista)
        {
            var borda = new Malha();
            var agua = new Malha();
            var tampa = new Malha();
            foreach (var o in lista)
            {
                if (!(o is List<object> l) || l.Count < 7) continue;
                float x = F(l[0]), z = F(l[1]), comp = F(l[2]), larg = F(l[3]), rumo = F(l[4]), alt = F(l[6]);
                var y = Mathf.Max(Base + alt, Altura(x, z)) + 0.06f;
                var c = new Vector3(x, y, z);
                var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
                var lado = new Vector3(f.z, 0, -f.x);
                const float b = 0.3f;
                foreach (var s in new[] { -1f, 1f })
                {
                    borda.Caixa(c + lado * s * (larg / 2 + b / 2) + Vector3.up * 0.05f, new Vector3(b / 2, 0.35f, comp / 2 + b), rumo);
                    borda.Caixa(c + f * s * (comp / 2 + b / 2) + Vector3.up * 0.05f, new Vector3(larg / 2, 0.35f, b / 2), rumo);
                }
                agua.Caixa(c + Vector3.up * 0.15f, new Vector3(larg / 2, 0.15f, comp / 2), rumo);
                tampa.Caixa(c + Vector3.up * 0.6f, new Vector3(larg / 2 + b, 0.2f, comp / 2 + b), rumo);
                // Um borbulhador no meio de cada espelho.
                Jato(c + Vector3.up * 0.3f, Vector3.up, 3.2f, 40, 0.22f, 0.9f);
            }
            Finalizar("Espelhos d'água (borda)", borda, matGranito, true);
            var a = Finalizar("Espelhos d'água", agua, matAguaClara, false);
            if (a) a.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Colisor("Espelhos d'água (mureta)", tampa);
        }

        /// <summary>Uma malha só de colisão (sem desenho).</summary>
        void Colisor(string nome, Malha m)
        {
            if (m.Vertices == 0) return;
            var go = new GameObject(nome);
            go.transform.SetParent(espelho, false);
            go.AddComponent<MeshCollider>().sharedMesh = m.Fazer(nome);
        }

        // ------------------------------------------------------------ o lago

        void MontarLago(object raw)
        {
            Recurso lago = null;
            foreach (var r in dados.recursos) if (r.tipo == "lago") lago = r;
            if (lago == null) return;
            var nivel = Base + (dados.lago != null ? dados.lago.nivel : 0.12f);
            // A água: um leque a partir do centro do lago (o contorno é estrelado em volta dele).
            var m = new Malha();
            var centro = new Vector3(lago.x, nivel, lago.z);
            var c = contornoLago;
            for (var k = 0; k < c.Count; k++)
            {
                var a = c[k];
                var b = c[(k + 1) % c.Count];
                m.Tri(centro, new Vector3(b.x, nivel, b.y), new Vector3(a.x, nivel, a.y));
            }
            var agua = Finalizar("Lago", m, matAgua, false);
            if (agua) agua.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            var ponte = Linha(Servicos.Json.Em(raw, "lago.ponte"));
            bool PertoDaPonte(Vector2 p) => ponte.Count == 2 && DistSeg(p, ponte[0], ponte[1]) < 3.2f;
            // A mureta invisível na beira da água (fora onde a ponte passa).
            var muro = new Malha();
            for (var k = 0; k < c.Count; k++)
            {
                var a = c[k];
                var b = c[(k + 1) % c.Count];
                if (PertoDaPonte((a + b) / 2)) continue;
                muro.Quad(new Vector3(a.x, nivel - 0.6f, a.y), new Vector3(b.x, nivel - 0.6f, b.y), new Vector3(b.x, nivel + 1f, b.y), new Vector3(a.x, nivel + 1f, a.y));
            }
            var ilha = dados.lago?.ilha;
            if (ilha != null && ilha.raio > 0)
            {
                var ci = new Vector3(ilha.x, Altura(ilha.x, ilha.z), ilha.z);
                Gazebo(ci, 0);
                for (var k = 0; k < 32; k++)
                {
                    float a0 = k * Mathf.PI * 2 / 32, a1 = (k + 1) * Mathf.PI * 2 / 32;
                    var pa = new Vector2(ilha.x + Mathf.Sin(a0) * (ilha.raio + 0.4f), ilha.z + Mathf.Cos(a0) * (ilha.raio + 0.4f));
                    var pb = new Vector2(ilha.x + Mathf.Sin(a1) * (ilha.raio + 0.4f), ilha.z + Mathf.Cos(a1) * (ilha.raio + 0.4f));
                    if (PertoDaPonte((pa + pb) / 2)) continue;
                    muro.Quad(new Vector3(pa.x, nivel - 0.6f, pa.y), new Vector3(pb.x, nivel - 0.6f, pb.y), new Vector3(pb.x, nivel + 1f, pb.y), new Vector3(pa.x, nivel + 1f, pa.y));
                }
            }
            Colisor("Lago (mureta)", muro);
            if (ponte.Count == 2) Ponte(ponte[0], ponte[1], nivel);
        }

        static float DistSeg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>A ponte de madeira da ilha ao calçadão: as tábuas num arco baixo, as longarinas e o guarda-corpo.</summary>
        void Ponte(Vector2 a, Vector2 b, float nivel)
        {
            float ya = Mathf.Max(Altura(a.x, a.y), nivel + 0.25f), yb = Mathf.Max(Altura(b.x, b.y), nivel + 0.25f);
            var d = b - a;
            var comp = d.magnitude;
            var rumo = Mathf.Atan2(d.x, d.y);
            var u = d / comp;
            var lado = new Vector3(u.y, 0, -u.x);
            Vector3 P(float t) => new Vector3(a.x + d.x * t, Mathf.Lerp(ya, yb, t) + Mathf.Sin(t * Mathf.PI) * 0.45f + 0.12f, a.y + d.y * t);
            var tabuas = new Malha();
            var n = Mathf.Max(4, Mathf.CeilToInt(comp / 0.3f));
            for (var k = 0; k < n; k++)
            {
                var t = (k + 0.5f) / n;
                tabuas.Caixa(P(t), new Vector3(1.3f, 0.05f, comp / n / 2 - 0.02f), rumo);
            }
            var estrutura = new Malha();
            var passos = Mathf.Max(3, Mathf.CeilToInt(comp / 1.6f));
            for (var s = -1; s <= 1; s += 2)
            {
                for (var k = 0; k < passos; k++)
                {
                    float t0 = (float)k / passos, t1 = (float)(k + 1) / passos;
                    var l = lado * 1.25f * s;
                    estrutura.Cilindro(P(t0) + l - Vector3.up * 0.15f, P(t1) + l - Vector3.up * 0.15f, 0.09f, 6);
                    estrutura.Cilindro(P(t0) + l + Vector3.up * 0.95f, P(t1) + l + Vector3.up * 0.95f, 0.045f, 6);
                    estrutura.Cilindro(P(t0) + l + Vector3.up * 0.5f, P(t1) + l + Vector3.up * 0.5f, 0.03f, 6);
                }
                for (var k = 0; k <= passos; k++)
                {
                    var t = (float)k / passos;
                    estrutura.Cilindro(P(t) + lado * 1.25f * s - Vector3.up * 0.6f, P(t) + lado * 1.25f * s + Vector3.up * 1f, 0.06f, 6);
                }
            }
            Finalizar("Ponte (tábuas)", tabuas, matMadeira, true);
            Finalizar("Ponte (estrutura)", estrutura, matMadeira, true);
        }

        // ------------------------------------------------------------ gazebo

        /// <summary>O gazebo hexagonal: o piso elevado, seis colunas brancas, a viga, o telhado de vidro com a estrutura e três bancos.</summary>
        void Gazebo(Vector3 c, float rumo)
        {
            const float r = 4.2f, alto = 0.35f, coluna = 2.8f, cumeeira = 1.9f, beiral = 0.45f;
            Vector3 Canto(float raio, float y, int k) { var a = rumo + k * Mathf.PI / 3; return c + new Vector3(Mathf.Sin(a) * raio, y, Mathf.Cos(a) * raio); }
            var piso = new Malha();
            for (var k = 0; k < 6; k++)
            {
                piso.Tri(c + Vector3.up * alto, Canto(r, alto, k + 1), Canto(r, alto, k));
                piso.Quad(Canto(r, alto, k), Canto(r, alto, k + 1), Canto(r, -0.6f, k + 1), Canto(r, -0.6f, k));
                // O degrau em volta.
                piso.Quad(Canto(r + 0.45f, alto / 2, k), Canto(r + 0.45f, alto / 2, k + 1), Canto(r, alto / 2, k + 1), Canto(r, alto / 2, k));
                piso.Quad(Canto(r + 0.45f, alto / 2, k + 1), Canto(r + 0.45f, alto / 2, k), Canto(r + 0.45f, -0.6f, k), Canto(r + 0.45f, -0.6f, k + 1));
            }
            Finalizar("Gazebo (piso)", piso, matGranito, true);
            var colunas = new Malha();
            for (var k = 0; k < 6; k++) colunas.Cilindro(Canto(r - 0.35f, alto, k), Canto(r - 0.35f, alto + coluna, k), 0.15f, 10);
            Finalizar("Gazebo (colunas)", colunas, matConcreto, true);
            var topo = alto + coluna;
            var apice = c + Vector3.up * (topo + cumeeira);
            var vidro = new Malha();
            var estrutura = new Malha();
            for (var k = 0; k < 6; k++)
            {
                vidro.Tri(Canto(r + beiral, topo, k), Canto(r + beiral, topo, k + 1), apice);
                estrutura.Cilindro(Canto(r + beiral, topo, k), apice, 0.06f, 6);
                estrutura.Cilindro(Canto(r + beiral, topo, k), Canto(r + beiral, topo, k + 1), 0.07f, 6);
                estrutura.Cilindro(Canto(r - 0.35f, topo - 0.05f, k), Canto(r - 0.35f, topo - 0.05f, k + 1), 0.12f, 6);
                // Uma travessa no meio de cada água do telhado.
                estrutura.Cilindro(Vector3.Lerp(Canto(r + beiral, topo, k), apice, 0.5f), Vector3.Lerp(Canto(r + beiral, topo, k + 1), apice, 0.5f), 0.04f, 5);
            }
            estrutura.Cilindro(apice, apice + Vector3.up * 0.5f, 0.07f, 8);
            estrutura.Bolha(apice + Vector3.up * 0.55f, new Vector3(0.14f, 0.14f, 0.14f), 2, 8, 5);
            Finalizar("Gazebo (telhado)", vidro, matVidro, false);
            Finalizar("Gazebo (estrutura)", estrutura, matMetal, false);
            var madeira = new Malha();
            var concreto = new Malha();
            for (var k = 0; k < 6; k += 2)
            {
                var a = rumo + (k + 0.5f) * Mathf.PI / 3;
                var p = c + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (r - 1.1f) + Vector3.up * alto;
                Banco(madeira, concreto, p, a + Mathf.PI);
            }
            Finalizar("Gazebo (bancos)", madeira, matMadeira, true);
            Finalizar("Gazebo (pés dos bancos)", concreto, matConcreto, false);
        }

        // ------------------------------------------------------------ equipamentos

        /// <summary>Um disco de piso (`raio`), 8 cm acima do platô, com a saia até 1 m abaixo (não descola na encosta).</summary>
        void Piso(string nome, Vector3 c, float raio, Material mat, float espessura = 0.08f)
        {
            var m = new Malha();
            m.Disco(c, raio, espessura, -1f, 48);
            Finalizar(nome, m, mat, true);
        }

        /// <summary>O anfiteatro (o lugar de encontro): palco redondo e degraus em arco, com o assento de madeira e o guarda-corpo.</summary>
        void Anfiteatro(Vector3 c, float raio, float rumo)
        {
            Piso("Anfiteatro (piso)", c, raio, matPiso);
            var palco = c - new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo)) * (raio * 0.35f);
            Piso("Anfiteatro (palco)", palco + Vector3.up * 0.08f, 4.5f, matMadeira, 0.35f);
            var degraus = new Malha();
            var assento = new Malha();
            var guarda = new Malha();
            const int fileiras = 5;
            for (var f = 0; f < fileiras; f++)
            {
                float r0 = 7.5f + f * 1.9f, r1 = r0 + 1.9f, h = 0.08f + (f + 1) * 0.45f;
                const int passos = 28;
                for (var k = 0; k < passos; k++)
                {
                    // Meia volta, de frente para o palco.
                    float a0 = rumo + Mathf.PI * (0.5f + (float)k / passos), a1 = rumo + Mathf.PI * (0.5f + (float)(k + 1) / passos);
                    Vector3 P(float a, float r, float y) => palco + new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
                    degraus.Quad(P(a0, r0, h), P(a0, r1, h), P(a1, r1, h), P(a1, r0, h));
                    degraus.Quad(P(a0, r0, h - 0.45f), P(a0, r0, h), P(a1, r0, h), P(a1, r0, h - 0.45f));
                    // O assento de madeira na frente de cada degrau.
                    assento.Quad(P(a0, r0 + 0.05f, h + 0.06f), P(a0, r0 + 0.55f, h + 0.06f), P(a1, r0 + 0.55f, h + 0.06f), P(a1, r0 + 0.05f, h + 0.06f));
                    if (f == fileiras - 1) guarda.Cilindro(P(a0, r1 - 0.2f, h + 1f), P(a1, r1 - 0.2f, h + 1f), 0.035f, 6);
                    if (f == fileiras - 1 && k % 3 == 0) guarda.Cilindro(P(a0, r1 - 0.2f, h), P(a0, r1 - 0.2f, h + 1f), 0.03f, 6);
                }
            }
            Finalizar("Anfiteatro (degraus)", degraus, matConcreto, true);
            Finalizar("Anfiteatro (assentos)", assento, matMadeira, false);
            Finalizar("Anfiteatro (guarda-corpo)", guarda, matMetal, false);
        }

        /// <summary>A pista de skate: o piso de concreto, dois quarter pipes, o funbox com rampas, o corrimão e o caixote.</summary>
        void Skate(Vector3 c, float raio, float rumo)
        {
            Piso("Pista de skate (piso)", c, raio, matSkate);
            var m = new Malha();
            var metal = new Malha();
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var l = new Vector3(f.z, 0, -f.x);
            var topo = c + Vector3.up * 0.08f;
            // Quarter pipes nas duas pontas: perfil de quarto de círculo (raio 2,4 m), 9 m de largura.
            foreach (var s in new[] { -1f, 1f })
            {
                var base0 = topo + f * s * (raio - 4.5f);
                const int seg = 10;
                const float R = 2.4f, larg = 4.5f;
                for (var k = 0; k < seg; k++)
                {
                    float a0 = Mathf.PI / 2 * k / seg, a1 = Mathf.PI / 2 * (k + 1) / seg;
                    Vector3 P(float a, float lado) => base0 + f * s * (Mathf.Sin(a) * R) + Vector3.up * (R - Mathf.Cos(a) * R) + l * lado;
                    var q = new[] { P(a0, -larg), P(a0, larg), P(a1, larg), P(a1, -larg) };
                    if (s > 0) m.Quad(q[0], q[1], q[2], q[3]);
                    else m.Quad(q[3], q[2], q[1], q[0]);
                }
                // A plataforma em cima e a parede de trás.
                var plat = base0 + f * s * (R + 0.9f) + Vector3.up * (R / 2);
                m.Caixa(plat, new Vector3(4.5f, R / 2, 0.9f), rumo);
                metal.Cilindro(base0 + f * s * R + Vector3.up * R + l * -4.5f, base0 + f * s * R + Vector3.up * R + l * 4.5f, 0.05f, 8);
            }
            // O funbox no meio: caixa de 0,6 m com rampas dos dois lados.
            m.Caixa(topo + Vector3.up * 0.3f, new Vector3(2.5f, 0.3f, 2f), rumo);
            foreach (var s in new[] { -1f, 1f })
            {
                var b0 = topo + f * s * 2f;
                var b1 = topo + f * s * 4.5f;
                m.Quad(b0 + Vector3.up * 0.6f + l * 2.5f, b0 + Vector3.up * 0.6f - l * 2.5f, b1 - l * 2.5f, b1 + l * 2.5f);
            }
            // O corrimão (rail) e o caixote (ledge) de lado.
            var rail = topo + l * 7f;
            metal.Cilindro(rail - f * 4f + Vector3.up * 0.45f, rail + f * 4f + Vector3.up * 0.45f, 0.04f, 8);
            foreach (var s in new[] { -3.6f, 0f, 3.6f }) metal.Cilindro(rail + f * s, rail + f * s + Vector3.up * 0.45f, 0.035f, 6);
            m.Caixa(topo - l * 7f + Vector3.up * 0.25f, new Vector3(0.6f, 0.25f, 3.5f), rumo);
            Finalizar("Pista de skate (obstáculos)", m, matSkate, true);
            Finalizar("Pista de skate (metal)", metal, matMetal, true);
        }

        /// <summary>O cachorródromo: cerca redonda (com o portão), obstáculos de agility, o túnel e o bebedouro.</summary>
        void Pets(Vector3 c, float raio, float rumo)
        {
            var cerca = new Malha();
            var pintado = new Malha();
            var concreto = new Malha();
            const int postes = 56;
            for (var k = 0; k < postes; k++)
            {
                float a0 = Mathf.PI * 2 * k / postes, a1 = Mathf.PI * 2 * (k + 1) / postes;
                // O portão: uma folga de dois vãos de frente para o meio do parque.
                var porta = Mathf.Abs(Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, rumo * Mathf.Rad2Deg)) < 6f;
                Vector3 P(float a) { var x = c.x + Mathf.Sin(a) * raio; var z = c.z + Mathf.Cos(a) * raio; return new Vector3(x, Altura(x, z), z); }
                var p0 = P(a0);
                var p1 = P(a1);
                cerca.Cilindro(p0, p0 + Vector3.up * 1.2f, 0.04f, 6);
                if (porta) continue;
                cerca.Cilindro(p0 + Vector3.up * 1.15f, p1 + Vector3.up * 1.15f, 0.025f, 5);
                cerca.Cilindro(p0 + Vector3.up * 0.6f, p1 + Vector3.up * 0.6f, 0.025f, 5);
                cerca.Cilindro(p0 + Vector3.up * 0.12f, p1 + Vector3.up * 0.12f, 0.025f, 5);
            }
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var l = new Vector3(f.z, 0, -f.x);
            var topo = c + Vector3.up * 0.05f;
            // Saltos de agility (duas barras em alturas diferentes).
            for (var k = -1; k <= 1; k++)
            {
                var b = topo + l * (k * 5f) - f * 6f;
                pintado.Cilindro(b - l * 0.8f, b - l * 0.8f + Vector3.up * 0.8f, 0.04f, 6);
                pintado.Cilindro(b + l * 0.8f, b + l * 0.8f + Vector3.up * 0.8f, 0.04f, 6);
                pintado.Cilindro(b - l * 0.8f + Vector3.up * (0.35f + 0.15f * (k + 1)), b + l * 0.8f + Vector3.up * (0.35f + 0.15f * (k + 1)), 0.03f, 6);
            }
            // O túnel: meio cilindro deitado.
            var tunel = topo + f * 5f;
            const int seg = 10;
            for (var k = 0; k < seg; k++)
            {
                float a0 = Mathf.PI * k / seg, a1 = Mathf.PI * (k + 1) / seg;
                Vector3 P(float a, float s) => tunel + l * (Mathf.Cos(a) * 0.55f) + Vector3.up * (Mathf.Sin(a) * 0.55f) + f * s;
                pintado.Quad(P(a0, -2f), P(a1, -2f), P(a1, 2f), P(a0, 2f));
                pintado.Quad(P(a0, 2f), P(a1, 2f), P(a1, -2f), P(a0, -2f));
            }
            // A rampa de equilíbrio e o bebedouro.
            concreto.Caixa(topo + l * 8f + Vector3.up * 0.35f, new Vector3(0.2f, 0.05f, 2.5f), rumo);
            concreto.Caixa(topo - l * 9f + f * 2f + Vector3.up * 0.45f, new Vector3(0.3f, 0.45f, 0.3f), rumo);
            Finalizar("Cachorródromo (cerca)", cerca, matMetal, true);
            Finalizar("Cachorródromo (agility)", pintado, matPintado, true);
            Finalizar("Cachorródromo (concreto)", concreto, matConcreto, true);
        }

        /// <summary>A academia ao ar livre: piso emborrachado, barra fixa, paralelas, banco de abdominal e os degraus de step.</summary>
        void Academia(Vector3 c, float raio, float rumo)
        {
            Piso("Academia (piso)", c, raio, matBorracha);
            var m = new Malha();
            var f = new Vector3(Mathf.Sin(rumo), 0, Mathf.Cos(rumo));
            var l = new Vector3(f.z, 0, -f.x);
            var topo = c + Vector3.up * 0.08f;
            // Barra fixa (três alturas).
            for (var k = 0; k < 3; k++)
            {
                var b = topo - f * 5f + l * (k * 2f - 2f);
                var alto = 1.9f + k * 0.3f;
                m.Cilindro(b - l * 0.9f, b - l * 0.9f + Vector3.up * alto, 0.05f, 8);
                m.Cilindro(b + l * 0.9f, b + l * 0.9f + Vector3.up * alto, 0.05f, 8);
                m.Cilindro(b - l * 0.9f + Vector3.up * alto, b + l * 0.9f + Vector3.up * alto, 0.03f, 8);
            }
            // Paralelas.
            var p = topo + f * 4f;
            foreach (var s in new[] { -0.3f, 0.3f })
            {
                m.Cilindro(p + l * s - f * 1.2f + Vector3.up * 1.1f, p + l * s + f * 1.2f + Vector3.up * 1.1f, 0.03f, 8);
                foreach (var t in new[] { -1.1f, 1.1f }) m.Cilindro(p + l * s + f * t, p + l * s + f * t + Vector3.up * 1.1f, 0.04f, 6);
            }
            // Banco de abdominal (inclinado) e os steps.
            m.Caixa(topo + l * 5f + Vector3.up * 0.45f, new Vector3(0.3f, 0.05f, 0.9f), rumo);
            for (var k = 0; k < 3; k++) m.Caixa(topo - l * 5f + f * (k * 1.3f - 1.3f) + Vector3.up * (0.1f + k * 0.1f), new Vector3(0.45f, 0.1f + k * 0.1f, 0.45f), rumo);
            Finalizar("Academia (aparelhos)", m, matPintado, true);
        }

        /// <summary>O mirante no topo do morro: a pracinha, o guarda-corpo em volta e quatro bancos de frente para fora.</summary>
        void Mirante(Vector3 c, float raio)
        {
            Piso("Mirante (piso)", c, raio, matPiso);
            var madeira = new Malha();
            var concreto = new Malha();
            var guarda = new Malha();
            for (var k = 0; k < 4; k++)
            {
                var a = k * Mathf.PI / 2 + Mathf.PI / 4;
                var p = c + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (raio - 2.5f) + Vector3.up * 0.08f;
                Banco(madeira, concreto, p, a);
            }
            const int lados = 32;
            for (var k = 0; k < lados; k++)
            {
                float a0 = k * Mathf.PI * 2 / lados, a1 = (k + 1) * Mathf.PI * 2 / lados;
                var p0 = c + new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0)) * (raio - 0.3f) + Vector3.up * 0.08f;
                var p1 = c + new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * (raio - 0.3f) + Vector3.up * 0.08f;
                guarda.Cilindro(p0 + Vector3.up, p1 + Vector3.up, 0.035f, 6);
                if (k % 2 == 0) guarda.Cilindro(p0, p0 + Vector3.up, 0.03f, 6);
            }
            Finalizar("Mirante (bancos)", madeira, matMadeira, true);
            Finalizar("Mirante (pés)", concreto, matConcreto, true);
            Finalizar("Mirante (guarda-corpo)", guarda, matMetal, false);
        }
    }
}
