// Prepara os pontos de ônibus das linhas (LinhasOnibus.cs) e os anúncios dos painéis de publicidade.
// - O abrigo: o British Bus Stop da CGTrader (Royalty Free, fora do git, em Assets/_ThirdParty/CGTrader/MobiliarioUrbano)
//   virado para a rua (+z) e com a base no chão; na caixa de luz da ponta, um painel de cada lado (PainelPublicidade.cs).
//   Sem o modelo (num clone novo, no CI), o LinhasOnibus usa o abrigo procedural (PontoOnibus.cs).
// - Os anúncios: PNGs de 660 × 1020 (a caixa de luz, 1,1 m × 1,7 m) em Assets/Art/Publicidade, no git, desenhados aqui
//   por uma câmera ortográfica (fundo, logo de Resources/Marca e textos). Refeitos só se faltarem.
//
// PREMISSAS (o modelo): o FBX vem deitado (o importador já põe em pé), com a frente aberta para −x e o comprimento em z;
// a caixa de luz é o pedaço 0 da malha.
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class MontarOnibus
    {
        const string Abrigo = "Assets/_ThirdParty/CGTrader/MobiliarioUrbano/PontoOnibusBritanico/PontoOnibusBritanico.fbx";
        const string Gerados = "Assets/_ThirdParty/CGTrader/MobiliarioUrbano/_Gerados";
        const string Anuncios = "Assets/Art/Publicidade";
        const int Largura = 660, Altura = 1020;

        sealed class Anuncio
        {
            public string arquivo, logo;
            public Color fundo, faixa;
            public string titulo, texto, rodape;
        }

        static readonly Anuncio[] Lista =
        {
            new Anuncio
            {
                arquivo = "anuncie-aqui", logo = "logo-scc", fundo = new Color(0.06f, 0.1f, 0.22f), faixa = new Color(0.98f, 0.8f, 0.08f),
                titulo = "ANUNCIE\nAQUI", texto = "Seu negócio em todos\nos pontos de ônibus\nda cidade", rodape = "SmartChainCity · Prefeitura",
            },
            new Anuncio
            {
                arquivo = "va-de-onibus", logo = "logo-scc", fundo = new Color(0.9f, 0.38f, 0.05f), faixa = new Color(1f, 1f, 1f),
                titulo = "VÁ DE\nÔNIBUS", texto = "Passagem: 1 THALER\n+1 THALER de bônus\nna chegada", rodape = "até 5 viagens por dia",
            },
            new Anuncio
            {
                arquivo = "ewgo", logo = "ewgo-logo", fundo = new Color(0.04f, 0.07f, 0.16f), faixa = new Color(0.2f, 0.85f, 0.95f),
                titulo = "", texto = "Seu carro chega\naonde você estiver", rodape = "no celular do jogo",
            },
        };

        /// <summary>Os anúncios (gera os PNGs que faltam).</summary>
        public static Texture2D[] GerarAnuncios()
        {
            if (!AssetDatabase.IsValidFolder(Anuncios)) AssetDatabase.CreateFolder("Assets/Art", "Publicidade");
            var lista = new List<Texture2D>();
            foreach (var a in Lista)
            {
                var caminho = $"{Anuncios}/{a.arquivo}.png";
                if (!File.Exists(caminho)) Desenhar(a, caminho);
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(caminho);
                if (t) lista.Add(t);
            }
            return lista.ToArray();
        }

        [MenuItem("SmartChainCity/Refazer anúncios dos pontos de ônibus")]
        static void Refazer()
        {
            foreach (var a in Lista) File.Delete($"{Anuncios}/{a.arquivo}.png");
            Debug.Log($"[Ônibus] {GerarAnuncios().Length} anúncios refeitos");
        }

        static Material Unlit(Color c, Texture t = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", c);
            if (t)
            {
                m.SetTexture("_BaseMap", t);
                m.SetFloat("_Surface", 1);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        /// <summary>Desenha o anúncio (longe de tudo, numa câmera ortográfica) e salva o PNG.</summary>
        static void Desenhar(Anuncio a, string caminho)
        {
            var raiz = new GameObject("__Anuncio");
            raiz.transform.position = new Vector3(0, -9000, 0);
            const float w = 1.1f, h = 1.7f;
            GameObject Quad(string nome, Vector3 pos, Vector2 tam, Material m)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = nome;
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(raiz.transform, false);
                q.transform.localPosition = pos;
                q.transform.localScale = new Vector3(tam.x, tam.y, 1);
                q.GetComponent<Renderer>().sharedMaterial = m;
                return q;
            }
            void Texto(string t, float y, float tamanho, Color cor, FontStyle estilo)
            {
                if (string.IsNullOrEmpty(t)) return;
                var go = new GameObject("Texto");
                go.transform.SetParent(raiz.transform, false);
                go.transform.localPosition = new Vector3(0, y, -0.02f);
                var tm = go.AddComponent<TextMesh>();
                var fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                tm.font = fonte;
                go.GetComponent<MeshRenderer>().sharedMaterial = fonte.material;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.fontSize = 96;
                tm.characterSize = tamanho;
                tm.fontStyle = estilo;
                tm.color = cor;
                tm.text = t;
            }
            Quad("Fundo", new Vector3(0, 0, 0.02f), new Vector2(w, h), Unlit(a.fundo));
            Quad("Faixa", new Vector3(0, -0.62f, 0.01f), new Vector2(w, 0.06f), Unlit(a.faixa));
            var logo = Resources.Load<Texture2D>($"Marca/{a.logo}");
            var temTitulo = !string.IsNullOrEmpty(a.titulo);
            if (logo)
            {
                var lw = temTitulo ? 0.5f : 0.9f;
                var lh = lw * logo.height / Mathf.Max(1, logo.width);
                Quad("Logo", new Vector3(0, temTitulo ? 0.6f : 0.35f, 0), new Vector2(lw, lh), Unlit(Color.white, logo));
            }
            Texto(a.titulo, 0.18f, 0.016f, a.faixa, FontStyle.Bold);
            Texto(a.texto, temTitulo ? -0.3f : -0.2f, 0.0085f, Color.white, FontStyle.Normal);
            Texto(a.rodape, -0.73f, 0.0065f, new Color(1, 1, 1, 0.8f), FontStyle.Italic);

            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.transform.SetParent(raiz.transform, false);
            cam.transform.localPosition = new Vector3(0, 0, -2);
            cam.orthographic = true;
            cam.orthographicSize = h / 2;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 5;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = a.fundo;
            var rt = new RenderTexture(Largura, Altura, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.aspect = w / h;
            cam.Render();
            var antes = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Largura, Altura, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Largura, Altura), 0, 0);
            tex.Apply();
            RenderTexture.active = antes;
            File.WriteAllBytes(caminho, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(raiz);
            AssetDatabase.ImportAsset(caminho);
            if (AssetImporter.GetAtPath(caminho) is TextureImporter imp)
            {
                imp.maxTextureSize = 1024;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }
        }

        /// <summary>O prefab do ponto de ônibus (o modelo da CGTrader com os painéis), ou null sem o modelo no projeto.</summary>
        public static GameObject GerarPonto(Texture2D[] anuncios)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Abrigo);
            if (!fbx) { Debug.Log("[Ônibus] sem o modelo do abrigo: o ponto procedural"); return null; }
            if (!AssetDatabase.IsValidFolder(Gerados)) AssetDatabase.CreateFolder(Path.GetDirectoryName(Gerados).Replace('\\', '/'), "_Gerados");
            var raiz = new GameObject("Ponto de ônibus");
            var modelo = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(modelo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            modelo.transform.SetParent(raiz.transform, false);
            // A frente aberta para +z (a rua).
            modelo.transform.localRotation = Quaternion.Euler(0, -90, 0) * modelo.transform.localRotation;
            // Os materiais do FBX vêm pretos (sem as texturas): as cores do abrigo londrino, pelo nome.
            foreach (var r in modelo.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++) mats[i] = Material(mats[i] ? mats[i].name : "");
                r.sharedMaterials = mats;
            }
            var b = Caixa(raiz);
            modelo.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Caixa(raiz);

            // A caixa de luz (o pedaço 0): um painel de cada lado, por cima das faces.
            string caixaRend = null;
            Bounds? luz = null;
            foreach (var r in raiz.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || mf.sharedMesh.subMeshCount == 0) continue;
                luz = Pedaco(mf.sharedMesh, 0, r.transform, raiz.transform);
                caixaRend = r.name;
                break;
            }
            if (luz.HasValue)
            {
                var c = luz.Value;
                // A face larga da caixa: no eixo mais fino ficam as duas faces.
                var finoX = c.size.x < c.size.z;
                var largura = finoX ? c.size.z : c.size.x;
                for (var lado = -1; lado <= 1; lado += 2)
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Object.DestroyImmediate(q.GetComponent<Collider>());
                    q.name = lado < 0 ? "Anúncio" : "Anúncio (verso)";
                    q.transform.SetParent(raiz.transform, false);
                    var off = (finoX ? c.extents.x : c.extents.z) + 0.006f;
                    q.transform.localPosition = c.center + (finoX ? new Vector3(off * lado, 0, 0) : new Vector3(0, 0, off * lado));
                    // O quad aparece de −z: olha para fora da caixa.
                    var fora = finoX ? new Vector3(lado, 0, 0) : new Vector3(0, 0, lado);
                    q.transform.localRotation = Quaternion.LookRotation(-fora, Vector3.up);
                    q.transform.localScale = new Vector3(largura * 0.94f, c.size.y * 0.94f, 1);
                    var p = q.AddComponent<PainelPublicidade>();
                    p.painel = q.GetComponent<Renderer>();
                    p.anuncios = anuncios;
                }
            }
            else Debug.LogWarning("[Ônibus] o abrigo não tem a caixa de luz (pedaço 0)");
            raiz.AddComponent<PontoOnibus>();
            var caminho = $"{Gerados}/PontoOnibus.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(raiz, caminho);
            Object.DestroyImmediate(raiz);
            Debug.Log($"[Ônibus] abrigo {b.size.x:0.00} × {b.size.z:0.00} × {b.size.y:0.00} m; caixa de luz {(luz.HasValue ? luz.Value.size.ToString("F2") : "-")} ({caixaRend})");
            return prefab;
        }

        /// <summary>O material do abrigo pelo nome do original (um asset em _Gerados).</summary>
        static Material Material(string nome)
        {
            var (arquivo, cor, liso, metal, vidro) =
                nome.StartsWith("dark-grey") ? ("Estrutura", new Color(0.16f, 0.17f, 0.18f), 0.55f, 0.7f, false)
                : nome == "RED" ? ("Vermelho", new Color(0.62f, 0.06f, 0.05f), 0.6f, 0.2f, false)
                : nome.StartsWith("GREY-PLASTIC") ? ("Plastico", new Color(0.35f, 0.36f, 0.37f), 0.35f, 0f, false)
                : nome.StartsWith("Window-Glass") ? ("Vidro", new Color(0.62f, 0.72f, 0.76f, 0.28f), 0.95f, 0f, true)
                : nome == "issuer" ? ("Faixa", new Color(0.08f, 0.08f, 0.09f), 0.4f, 0.3f, false)
                : nome == "grey" ? ("Cinza", new Color(0.5f, 0.51f, 0.52f), 0.45f, 0.5f, false)
                : ("Painel", new Color(0.92f, 0.92f, 0.9f), 0.3f, 0f, false);
            var caminho = $"{Gerados}/Ponto{arquivo}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (m) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = $"Ponto{arquivo}" };
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Smoothness", liso);
            m.SetFloat("_Metallic", metal);
            if (vidro)
            {
                m.SetFloat("_Surface", 1);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        static Bounds Caixa(GameObject raiz)
        {
            Bounds? b = null;
            foreach (var r in raiz.GetComponentsInChildren<Renderer>(true))
                if (b.HasValue) { var u = b.Value; u.Encapsulate(r.bounds); b = u; }
                else b = r.bounds;
            return b ?? new Bounds();
        }

        static Bounds? Pedaco(Mesh malha, int pedaco, Transform t, Transform raiz)
        {
            var v = malha.vertices;
            Bounds? r = null;
            foreach (var i in malha.GetIndices(pedaco))
            {
                var p = raiz.InverseTransformPoint(t.TransformPoint(v[i]));
                if (r.HasValue) { var u = r.Value; u.Encapsulate(p); r = u; }
                else r = new Bounds(p, Vector3.zero);
            }
            return r;
        }
    }
}
