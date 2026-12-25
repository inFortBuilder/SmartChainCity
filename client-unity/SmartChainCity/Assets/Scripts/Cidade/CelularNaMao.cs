// O celular na mão, em primeira pessoa (tecla X): a pé ou dirigindo, a câmera vai para os olhos do avatar e a mão
// direita segura o aparelho na frente do rosto, com a rua em volta. É o mesmo celular da tecla C (os mesmos apps), só
// que maior no meio da tela e com dois comandos no canto: Selecionar (Enter) e Voltar (Esc). As setas escolhem o botão;
// W A S D continuam andando e dirigindo. O mouse também funciona, e arrastar fora do celular olha em volta.
//
// Como funciona:
// - Os botões e campos dos apps passam por Toque() e Campo(), que guardam onde cada um está. As setas vão ao vizinho
//   mais perto na direção, e o Selecionar "toca" o botão com o foco no Layout seguinte.
// - A mão é a do próprio avatar: uma cópia com os dedos dobrados, recortada só no antebraço e na mão (MaoDoAvatar),
//   filha da câmera e alinhada com o retângulo do celular na tela.
// - Dirigindo, o corpo aparece sem a cabeça e sem o braço direito (a mão esquerda fica no volante); a pé, só a sombra.
//
// PREMISSAS: olhos a 1,62 m do chão, ou uns 0,75 m acima do assento (Olhos, em StreetViewCidade.cs); campo de visão de 60°; celular de 15 cm a 20 cm dos
// olhos. No ônibus, dentro de casa e nas cenas a câmera é de outro: ali o X abre o celular comum.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        /// <summary>O celular está na mão, em primeira pessoa (as setas são dele).</summary>
        public static bool NaMao { get; private set; }
        static Rect areaComandos;

        /// <summary>O ponto (pixels, y de cima para baixo) cai no celular ou nos comandos: o clique não passa ao mundo.</summary>
        public static bool SeguraMouse(Vector2 p) => AreaNaTela.Contains(p) || (NaMao && areaComandos.Contains(p));

        const float AlturaReal = 0.15f, DistanciaDosOlhos = 0.2f, TempoSubir = 0.25f;

        struct Alvo { public int i; public Rect tela; }
        readonly List<Alvo> alvos = new List<Alvo>();
        int contagem, foco, pedido = -1, indiceVoltar = -1;
        bool mostrarFoco, digitava;
        string telaDoFoco;
        int focoInicio; // o ícone de onde se abriu o app: a volta ao início cai nele
        Rect lugarDoFoco; // onde o foco estava por último (um botão apagado enquanto o servidor responde)
        float focoSumiu;
        Vector2 daLista; // dentro de uma lista rolável: do conteúdo para a tela
        float subida, passada;
        GameObject mao;
        Transform corpoDaMao;
        SkinnedMeshRenderer pele;
        Mesh malhaInteira, malhaSemBraco;
        GUIStyle anel, comando, tecla;

        // ------------------------------------------------------------ abrir e fechar

        bool PodeNaMao()
        {
            if (!streetView || !streetView.Ativo || InteriorCasa.Dentro || Obra.ModoObra.Aberto) return false;
            if (carroJogador && carroJogador.Embarcando) return false;
            if (carroJogador && carroJogador.Dirigindo) return carroJogador.Posto;
            return !StreetViewCidade.AlvoExtra && !streetView.jogador.Preso;
        }

        void AbrirNaMao()
        {
            Abrir();
            if (!PodeNaMao()) return;
            NaMao = true;
            subida = 0;
            telaDoFoco = null;
            focoInicio = 0;
            pedido = -1;
            streetView.EntrarNosOlhos(carroJogador && carroJogador.Dirigindo ? carroJogador.Posto : null);
            PrepararCorpo();
        }

        void GuardarDaMao()
        {
            if (!NaMao) return;
            NaMao = false;
            pedido = -1;
            alvos.Clear();
            if (mao) mao.SetActive(false);
            if (pele)
            {
                pele.sharedMesh = malhaInteira;
                pele.shadowCastingMode = ShadowCastingMode.On;
            }
            if (streetView) streetView.SairDosOlhos();
        }

        void OnDisable() => GuardarDaMao();

        /// <summary>As teclas do modo na mão; devolve se já tratou o teclado neste quadro.</summary>
        bool TeclasNaMao(Keyboard kb)
        {
            if (!NaMao)
            {
                digitava = GUIUtility.keyboardControl != 0;
                return false;
            }
            if (!PodeNaMao())
            {
                Fechar();
                return true;
            }
            var enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            var esc = kb.escapeKey.wasPressedThisFrame;
            // Num campo de texto as letras são dele: Enter e Esc só largam o campo.
            if (digitava || GUIUtility.keyboardControl != 0)
            {
                if (enter || esc) GUIUtility.keyboardControl = 0;
                digitava = GUIUtility.keyboardControl != 0;
                return true;
            }
            if (enter) Selecionar();
            else if (esc || kb.backspaceKey.wasPressedThisFrame) Voltar();
            else if (kb.upArrowKey.wasPressedThisFrame) Mover(Vector2.down);
            else if (kb.downArrowKey.wasPressedThisFrame) Mover(Vector2.up);
            else if (kb.leftArrowKey.wasPressedThisFrame) Mover(Vector2.left);
            else if (kb.rightArrowKey.wasPressedThisFrame) Mover(Vector2.right);
            else return false;
            return true;
        }

        void Selecionar()
        {
            if (alvos.Exists(a => a.i == foco)) pedido = foco;
        }

        /// <summary>Um passo atrás: o "‹" mais de dentro da tela (detalhe, conversa, app); no início, guarda o celular.</summary>
        void Voltar()
        {
            if (app == null)
            {
                Fechar();
                EscNoQuadro = Time.frameCount;
            }
            else if (indiceVoltar >= 0) pedido = indiceVoltar;
            else app = null;
        }

        /// <summary>Leva o foco ao botão mais perto na direção (y para baixo), preferindo os alinhados.</summary>
        void Mover(Vector2 dir)
        {
            var de = lugarDoFoco;
            var melhor = float.MaxValue;
            foreach (var a in alvos)
            {
                if (a.i == foco) continue;
                // A distância entre as bordas: um botão largo está "embaixo" mesmo com o centro longe.
                float dx = Vao(de.xMin, de.xMax, a.tela.xMin, a.tela.xMax), dy = Vao(de.yMin, de.yMax, a.tela.yMin, a.tela.yMax);
                var meio = a.tela.center - de.center;
                var horizontal = dir.x != 0;
                if ((horizontal ? meio.x * dir.x : meio.y * dir.y) < 2f) continue;
                if (horizontal ? dy > 0 : dx > 0 && dy <= 0) continue;
                var nota = (horizontal ? dx : dy) + (horizontal ? dy : dx) * 3f + (horizontal ? Mathf.Abs(meio.y) : Mathf.Abs(meio.x)) * 0.1f;
                if (nota >= melhor) continue;
                melhor = nota;
                foco = a.i;
            }
            mostrarFoco = true;
        }

        static float Vao(float a0, float a1, float b0, float b1) => Mathf.Max(0, Mathf.Max(b0 - a1, a0 - b1));

        // ------------------------------------------------------------ botões e campos dos apps

        /// <summary>GUI.Button dos apps: também responde ao Selecionar quando tem o foco.</summary>
        bool Toque(Rect r, string rotulo, GUIStyle s) => Registrar(r, GUI.Button(r, rotulo, s), rotulo);

        bool Toque(Rect r, GUIContent rotulo, GUIStyle s) => Registrar(r, GUI.Button(r, rotulo, s), null);

        /// <summary>GUI.TextField dos apps: o Selecionar põe o cursor nele.</summary>
        string Campo(Rect r, string valorAtual, int maximo, GUIStyle s, string nome = null)
        {
            nome ??= "campo-" + contagem;
            GUI.SetNextControlName(nome);
            var novo = GUI.TextField(r, valorAtual, maximo, s);
            if (Registrar(r, false, null)) GUI.FocusControl(nome);
            return novo;
        }

        /// <summary>GUI.BeginScrollView dos apps: guarda o deslocamento, para o foco saber onde cada botão está.</summary>
        Vector2 Rolar(Rect caixa, Vector2 posicao, Rect conteudo)
        {
            var nova = GUI.BeginScrollView(caixa, posicao, conteudo);
            daLista = caixa.position - conteudo.position - nova;
            return nova;
        }

        Vector2 Rolar(Rect caixa, Vector2 posicao, Rect conteudo, bool horizontal, bool vertical, GUIStyle barraH, GUIStyle barraV)
        {
            var nova = GUI.BeginScrollView(caixa, posicao, conteudo, horizontal, vertical, barraH, barraV);
            daLista = caixa.position - conteudo.position - nova;
            return nova;
        }

        void FimDeRolar()
        {
            GUI.EndScrollView();
            daLista = Vector2.zero;
        }

        bool Registrar(Rect r, bool clicou, string rotulo)
        {
            var i = contagem++;
            if (!NaMao || !GUI.enabled) return clicou;
            if (Event.current.type == EventType.Repaint)
            {
                var lugar = new Rect(r.position + daLista, r.size);
                alvos.Add(new Alvo { i = i, tela = lugar });
                if (rotulo != null && rotulo.StartsWith("‹")) indiceVoltar = i;
                if (i == foco)
                {
                    lugarDoFoco = lugar;
                    if (mostrarFoco) GUI.ScrollTo(new Rect(r.x, r.y - 24, r.width, r.height + 48));
                    mostrarFoco = false;
                    GUI.Box(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), GUIContent.none, anel);
                }
            }
            if (Event.current.type == EventType.Layout && pedido == i)
            {
                pedido = -1;
                return true;
            }
            return clicou;
        }

        /// <summary>No começo de cada OnGUI com o celular aberto: zera a contagem e acerta o foco da tela.</summary>
        void ComecarAlvos()
        {
            contagem = 0;
            daLista = Vector2.zero;
            if (!NaMao) return;
            anel ??= VisualCelular.Anel(12, 3, Color.white);
            var tela = app + "|" + conversa;
            if (Event.current.type == EventType.Layout)
            {
                // Tela nova: o primeiro botão depois do "‹ Início"; de volta ao início, o ícone do app. O botão que se apaga
                // enquanto o servidor responde guarda o foco; se não voltar em 2 s, vai para o mais perto na ordem.
                if (telaDoFoco != tela)
                {
                    if (telaDoFoco == "|") focoInicio = foco;
                    foco = app == null ? focoInicio : 1;
                    telaDoFoco = tela;
                    alvos.Clear();
                    focoSumiu = Time.unscaledTime - 1.8f;
                }
                if (alvos.Exists(a => a.i == foco)) focoSumiu = Time.unscaledTime;
                else if (alvos.Count > 0 && Time.unscaledTime - focoSumiu > 2f)
                {
                    var melhor = alvos[0].i;
                    foreach (var a in alvos) if (Mathf.Abs(a.i - foco) < Mathf.Abs(melhor - foco)) melhor = a.i;
                    foco = melhor;
                }
            }
            if (Event.current.type != EventType.Repaint) return;
            alvos.Clear();
            indiceVoltar = -1;
        }

        // ------------------------------------------------------------ na tela

        /// <summary>Onde o celular fica na tela: à direita do meio, subindo ao abrir e balançando de leve ao andar.</summary>
        Rect LugarNaMao(float w, float h)
        {
            var altura = Mathf.Min(660f, h - 130f);
            var largura = altura * 9f / 19.5f;
            var y = 82 + (1 - Mathf.SmoothStep(0, 1, subida)) * h;
            var bx = Mathf.Round(Mathf.Sin(passada) * 2f);
            var by = Mathf.Round(Mathf.Abs(Mathf.Cos(passada)) * 3f);
            // Em telas estreitas, o celular fica no meio para os comandos caberem.
            return new Rect(Mathf.Min(w * 0.63f, w - 200f) - largura / 2 + bx, y + by, largura, altura);
        }

        /// <summary>Os dois comandos no canto de baixo, à direita: Selecionar (Enter) e Voltar (Esc). Também clicam.</summary>
        void Comandos(float w, float h)
        {
            comando ??= new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, wordWrap = false };
            if (tecla == null)
            {
                tecla = VisualCelular.Fatia(9, new Color(1, 1, 1, 0.95f));
                tecla.alignment = TextAnchor.MiddleCenter;
                tecla.fontSize = 12;
                tecla.fontStyle = FontStyle.Bold;
                tecla.normal.textColor = Hex(0x111111);
            }
            var r = new Rect(w - 214, h - 92, 194, 76);
            areaComandos = new Rect(r.x * escala, r.y * escala, r.width * escala, r.height * escala);
            if (Comando(new Rect(r.x, r.y, r.width, 34), "SELECIONAR", "Enter")) Selecionar();
            if (Comando(new Rect(r.x, r.y + 40, r.width, 34), "VOLTAR", "Esc")) Voltar();
        }

        bool Comando(Rect r, string nome, string qual)
        {
            var t = new Rect(r.xMax - 50, r.y + 5, 50, 24);
            var l = new Rect(r.x, r.y, r.width - 58, r.height);
            comando.normal.textColor = new Color(0, 0, 0, 0.7f);
            GUI.Label(new Rect(l.x + 1.5f, l.y + 1.5f, l.width, l.height), nome, comando);
            comando.normal.textColor = Color.white;
            GUI.Label(l, nome, comando);
            GUI.Label(t, qual, tecla);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        // ------------------------------------------------------------ a mão e o corpo

        void PrepararCorpo()
        {
            var corpo = streetView.jogador.Corpo;
            if (!corpo) return; // o avatar ainda carregando: só o celular
            if (corpoDaMao != corpo)
            {
                corpoDaMao = corpo;
                pele = corpo.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (!pele) return;
                malhaInteira = pele.sharedMesh;
                if (mao) Destroy(mao);
                if (malhaSemBraco) Destroy(malhaSemBraco);
                malhaSemBraco = MaoDoAvatar.Recortar(malhaInteira, MaoDoAvatar.Ossos(pele, o => o != "Head" && o != "neck_01" && !MaoDoAvatar.BracoDireito(o)));
                mao = MaoDoAvatar.Criar(corpo, pele);
                mao.transform.SetParent(cameraMapa.transform, false);
            }
            if (!pele) return;
            var dirigindo = carroJogador && carroJogador.Dirigindo;
            pele.sharedMesh = dirigindo ? malhaSemBraco : malhaInteira;
            pele.shadowCastingMode = dirigindo ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            mao.SetActive(true);
        }

        void LateUpdate()
        {
            if (!NaMao) return;
            subida = Mathf.MoveTowards(subida, 1, Time.unscaledDeltaTime / TempoSubir);
            var v = carroJogador && carroJogador.Dirigindo ? 0 : streetView.jogador.Velocidade;
            if (v > 0.1f) passada += Time.deltaTime * (4f + v * 1.5f);
            else passada = Mathf.MoveTowards(passada, Mathf.Round(passada / Mathf.PI) * Mathf.PI, Time.deltaTime * 4);
            if (!mao) return;
            // A mão no lugar do celular da tela: a mesma altura aparente, a 20 cm dos olhos.
            var e = Mathf.Max(1f, Screen.height / 820f);
            float w = Screen.width / e, h = Screen.height / e;
            var f = LugarNaMao(w, h);
            var u = 2 * DistanciaDosOlhos * Mathf.Tan(cameraMapa.GetComponent<Camera>().fieldOfView * 0.5f * Mathf.Deg2Rad) / h;
            mao.transform.localPosition = new Vector3((f.center.x - w / 2) * u, (h / 2 - f.center.y) * u, DistanciaDosOlhos);
            mao.transform.localRotation = Quaternion.identity;
            mao.transform.localScale = Vector3.one * (f.height * u / AlturaReal);
        }
    }

    /// <summary>A mão direita do avatar segurando o celular, recortada da malha dele.</summary>
    public static class MaoDoAvatar
    {
        // Quanto cada junta dos dedos fecha (graus) e o tamanho da mão ao lado do celular.
        static readonly float[] Fecha = { 25, 50, 40 };
        const float Tamanho = 0.7f, Inclina = 50f * Mathf.Deg2Rad;

        static readonly string[] Dedos = { "index", "middle", "ring", "pinky" };

        public static bool BracoDireito(string osso) => osso.EndsWith("_r") && (osso.StartsWith("upperarm") || osso.StartsWith("lowerarm") || DaMao(osso));

        static bool DaMao(string osso)
        {
            if (osso.StartsWith("hand") || osso.StartsWith("thumb")) return true;
            foreach (var d in Dedos) if (osso.StartsWith(d)) return true;
            return false;
        }

        /// <summary>Quais ossos da malha passam no filtro (pelo nome), na ordem dos índices dela.</summary>
        public static bool[] Ossos(SkinnedMeshRenderer s, System.Func<string, bool> fica)
        {
            var r = new bool[s.bones.Length];
            for (var i = 0; i < r.Length; i++) r[i] = s.bones[i] && fica(s.bones[i].name);
            return r;
        }

        /// <summary>Uma cópia da malha só com os triângulos presos (pelo maior peso) aos ossos que ficam.</summary>
        public static Mesh Recortar(Mesh m, bool[] ossos, BoneWeight[] pesos = null)
        {
            pesos ??= m.boneWeights;
            var novo = Object.Instantiate(m);
            for (var s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                var fica = new List<int>(t.Length);
                for (var i = 0; i < t.Length; i += 3)
                    if (ossos[pesos[t[i]].boneIndex0] && ossos[pesos[t[i + 1]].boneIndex0] && ossos[pesos[t[i + 2]].boneIndex0])
                    {
                        fica.Add(t[i]);
                        fica.Add(t[i + 1]);
                        fica.Add(t[i + 2]);
                    }
                novo.SetTriangles(fica, s);
            }
            return novo;
        }

        /// <summary>
        /// A mão pronta: origem no centro do celular, x para a direita, y para cima e z para longe dos olhos, em metros. A
        /// palma fica atrás do aparelho, os dedos dão a volta pela borda esquerda e o polegar sobe pela direita.
        /// </summary>
        public static GameObject Criar(Transform corpo, SkinnedMeshRenderer original)
        {
            var copia = Object.Instantiate(corpo.gameObject);
            copia.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var a in copia.GetComponentsInChildren<Animation>()) a.enabled = false;
            foreach (var c in copia.GetComponentsInChildren<Motorista>()) c.enabled = false;
            var s = copia.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Transform O(string n) => Motorista.Osso(copia.transform, n);
            Transform pulso = O("hand_r"), medio = O("middle_01_r"), indicador = O("index_01_r"), minimo = O("pinky_01_r");
            // Os dedos e o antebraço na pose de repouso da malha (a animação do momento não importa).
            var poses = s.sharedMesh.bindposes;
            var raiz = s.transform.localToWorldMatrix;
            for (var i = 0; i < s.bones.Length; i++)
            {
                if (!s.bones[i] || !BracoDireito(s.bones[i].name)) continue;
                var mundo = raiz * poses[i].inverse;
                s.bones[i].SetPositionAndRotation(mundo.GetColumn(3), mundo.rotation);
            }
            var frente = (medio.position - pulso.position).normalized;
            var lado = Vector3.ProjectOnPlane(indicador.position - minimo.position, frente).normalized;
            var palma = Vector3.Cross(frente, lado);
            // Os dedos fecham para a palma, em volta da largura do celular.
            var eixo = Vector3.Cross(frente, palma);
            foreach (var d in Dedos)
                for (var k = 1; k <= 3; k++)
                {
                    var o = O($"{d}_0{k}_r");
                    if (o) o.rotation = Quaternion.AngleAxis(Fecha[k - 1], eixo) * o.rotation;
                }
            // O polegar abre para o lado e acompanha a borda.
            var polegar = O("thumb_01_r");
            if (polegar) polegar.rotation = Quaternion.AngleAxis(18, palma) * polegar.rotation;
            Transform polegar2 = O("thumb_02_r"), polegar3 = O("thumb_03_r");
            if (polegar2) polegar2.rotation = Quaternion.AngleAxis(-6, palma) * polegar2.rotation;
            if (polegar3) polegar3.rotation = Quaternion.AngleAxis(-10, palma) * polegar3.rotation;

            // Da mão para o celular: os dedos para cima e para a esquerda, a palma virada para os olhos.
            var gira = Quaternion.LookRotation(Vector3.back, new Vector3(-Mathf.Sin(Inclina), Mathf.Cos(Inclina), 0)) * Quaternion.Inverse(Quaternion.LookRotation(palma, frente));
            var centro = Vector3.Lerp(pulso.position, medio.position, 0.6f);
            var leva = Matrix4x4.TRS(new Vector3(0.006f, -0.03f, 0.02f), gira, Vector3.one * Tamanho) * Matrix4x4.Translate(-centro);

            var assada = new Mesh();
            s.BakeMesh(assada, true);
            leva *= s.transform.localToWorldMatrix;
            var malha = Recortar(assada, Ossos(s, o => o.EndsWith("_r") && (o.StartsWith("lowerarm") || DaMao(o))), s.sharedMesh.boneWeights);
            malha.name = "Mão com o celular";
            var v = malha.vertices;
            for (var i = 0; i < v.Length; i++) v[i] = leva.MultiplyPoint3x4(v[i]);
            malha.vertices = v;
            var n = malha.normals;
            for (var i = 0; i < n.Length; i++) n[i] = leva.MultiplyVector(n[i]).normalized;
            malha.normals = n;
            malha.RecalculateBounds();
            Object.Destroy(assada);
            Object.Destroy(copia);
            copia.SetActive(false);

            var go = new GameObject("Mão do celular");
            go.AddComponent<MeshFilter>().sharedMesh = malha;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = original.sharedMaterials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }
    }
}
