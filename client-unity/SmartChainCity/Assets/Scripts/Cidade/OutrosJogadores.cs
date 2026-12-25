// Os outros jogadores da sala do bairro, como no mapa web (multiplayer.js): a lista vem da mensagem "peers" do realtime
// (ChatBairro pergunta 5 vezes por segundo).
// - No mapa: um alfinete azul com o nome, do tamanho certo para a distância da câmera.
// - Na rua (street view): quem anda vira o avatar, andando ou correndo pela velocidade; quem dirige vira o carro do
//   modelo dele; o carro estacionado de quem anda fica onde está. Só quem está a até 400 m aparece na rua.
// O movimento é suavizado: cada um anda até a última posição na velocidade que mandou (ou mais, se ficou para trás) e
// salta se a distância passar de 60 m.
//
// PREMISSAS: o único avatar nos StreamingAssets é o masculino (avatar-man.glb); o skin "woman" usa o mesmo, por ora.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class OutrosJogadores : MonoBehaviour
    {
        public ChatBairro chat;
        public StreetViewCidade streetView;
        public CameraMapa cameraMapa;
        public string avatarGlb = "Avatar/avatar-man.glb";

        const float RaioRua = 400f, Salto = 60f;

        sealed class Outro
        {
            public string id, nome, modo = "map", veiculo = "";
            public Vector2 alvo, pos, carro; // em coordenadas web
            public float rot, rotCarro, velocidade, rotAtual;
            public GameObject alfinete, avatar, malhaCarro;
            public string modeloMalha;
            public TextMesh rotuloAlfinete, rotuloAvatar, rotuloCarro;
            public Animation anim;
            public string clipe;
            public bool carregando;
            public float visto;
        }

        readonly Dictionary<string, Outro> outros = new Dictionary<string, Outro>();
        GLTFast.GltfImport gltf;
        bool carregandoGlb;
        Material matAlfinete;

        /// <summary>Quantos estão na sala com você (para o HUD e os testes).</summary>
        public int Quantos => outros.Count;
        public IEnumerable<string> Nomes { get { foreach (var o in outros.Values) yield return o.nome; } }

        void Start()
        {
            if (chat) chat.Pares += Recebeu;
            matAlfinete = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { color = new Color(0.04f, 0.52f, 1f) };
        }

        void OnDestroy()
        {
            if (chat) chat.Pares -= Recebeu;
        }

        void Recebeu(List<object> lista)
        {
            var agora = Time.time;
            foreach (var p in lista)
            {
                var id = Json.Texto(p, "id");
                if (string.IsNullOrEmpty(id)) continue;
                var novo = !outros.TryGetValue(id, out var o);
                if (novo) outros[id] = o = new Outro { id = id };
                o.nome = Json.Texto(p, "name", "Visitante");
                o.modo = Json.Texto(p, "mode", "map");
                o.veiculo = Json.Texto(p, "vehicle", "");
                o.alvo = new Vector2((float)Json.Numero(p, "x"), (float)Json.Numero(p, "z"));
                o.rot = (float)Json.Numero(p, "rot");
                o.velocidade = (float)Json.Numero(p, "speed");
                o.carro = new Vector2((float)Json.Numero(p, "carX"), (float)Json.Numero(p, "carZ"));
                o.rotCarro = (float)Json.Numero(p, "carRot");
                o.visto = agora;
                if (novo || (o.alvo - o.pos).magnitude > Salto) { o.pos = o.alvo; o.rotAtual = o.rot; }
            }
            // Quem não veio na lista saiu da sala.
            var sairam = new List<string>();
            foreach (var o in outros.Values) if (o.visto < agora) sairam.Add(o.id);
            foreach (var id in sairam) Remover(id);
        }

        void Remover(string id)
        {
            if (!outros.TryGetValue(id, out var o)) return;
            if (o.alfinete) Destroy(o.alfinete);
            if (o.avatar) Destroy(o.avatar);
            if (o.malhaCarro) Destroy(o.malhaCarro);
            outros.Remove(id);
        }

        void Update()
        {
            var rua = streetView && streetView.Ativo;
            var eu = rua && streetView.jogador ? CidadePittsburg.ParaWeb(streetView.jogador.transform.position) : Vector2.zero;
            var cam = Camera.main;
            var dt = Time.deltaTime;
            foreach (var o in outros.Values)
            {
                // Anda até a última posição: na velocidade dele, ou 4× a distância por segundo se ficou para trás.
                var falta = o.alvo - o.pos;
                var gap = falta.magnitude;
                if (gap > 0.001f) o.pos += falta / gap * Mathf.Min(gap, Mathf.Max(o.velocidade, gap * 4) * dt);
                o.rotAtual = Mathf.LerpAngle(o.rotAtual * Mathf.Rad2Deg, o.rot * Mathf.Rad2Deg, Mathf.Min(1, dt * 10)) * Mathf.Deg2Rad;

                var perto = rua && (o.pos - eu).magnitude <= RaioRua;
                Alfinete(o, !rua, cam);
                Avatar(o, perto && o.modo == "street", cam, gap);
                Carro(o, perto && !string.IsNullOrEmpty(o.veiculo) && o.modo != "map");
            }
        }

        // ------------------------------------------------------------ mapa

        void Alfinete(Outro o, bool ver, Camera cam)
        {
            if (!ver)
            {
                if (o.alfinete) o.alfinete.SetActive(false);
                return;
            }
            if (!o.alfinete)
            {
                o.alfinete = new GameObject($"Jogador {o.nome}");
                o.alfinete.transform.SetParent(transform, false);
                var haste = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(haste.GetComponent<Collider>());
                haste.transform.SetParent(o.alfinete.transform, false);
                haste.transform.localPosition = new Vector3(0, 0.5f, 0);
                haste.transform.localScale = new Vector3(0.08f, 0.5f, 0.08f);
                haste.GetComponent<MeshRenderer>().sharedMaterial = matAlfinete;
                var cabeca = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(cabeca.GetComponent<Collider>());
                cabeca.transform.SetParent(o.alfinete.transform, false);
                cabeca.transform.localPosition = new Vector3(0, 1.1f, 0);
                cabeca.transform.localScale = Vector3.one * 0.45f;
                cabeca.GetComponent<MeshRenderer>().sharedMaterial = matAlfinete;
                o.rotuloAlfinete = Rotulo(o.alfinete.transform, new Vector3(0, 1.55f, 0), 0.08f);
            }
            o.alfinete.SetActive(true);
            o.rotuloAlfinete.text = o.nome;
            // O tamanho acompanha a distância da câmera: ~3% da tela.
            var escala = cameraMapa ? Mathf.Clamp(cameraMapa.distancia * 0.05f, 4f, 800f) : 20f;
            o.alfinete.transform.position = CidadePittsburg.ParaUnity(o.pos.x, CidadePittsburg.AlturaRuas, o.pos.y);
            o.alfinete.transform.localScale = Vector3.one * escala;
            if (cam) o.rotuloAlfinete.transform.rotation = Quaternion.LookRotation(o.rotuloAlfinete.transform.position - cam.transform.position);
        }

        // ------------------------------------------------------------ rua

        void Avatar(Outro o, bool ver, Camera cam, float gap)
        {
            if (!ver)
            {
                if (o.avatar) o.avatar.SetActive(false);
                return;
            }
            if (!o.avatar)
            {
                if (!o.carregando) StartCoroutine(CriarAvatar(o));
                return;
            }
            o.avatar.SetActive(true);
            var chao = Chao(o.pos);
            o.avatar.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(o.pos.x, chao, o.pos.y), Quaternion.Euler(0, -o.rotAtual * Mathf.Rad2Deg, 0));
            Tocar(o, o.velocidade > 2.5f ? "Jog_Fwd_Loop" : o.velocidade > 0.2f || gap > 0.3f ? "Walk_Loop" : "Idle_Loop");
            o.rotuloAvatar.text = o.nome;
            if (cam) o.rotuloAvatar.transform.rotation = Quaternion.LookRotation(o.rotuloAvatar.transform.position - cam.transform.position);
        }

        IEnumerator CriarAvatar(Outro o)
        {
            o.carregando = true;
            if (gltf == null && !carregandoGlb)
            {
                carregandoGlb = true;
                var url = Path.Combine(Application.streamingAssetsPath, avatarGlb);
                var g = new GLTFast.GltfImport();
                var tarefa = g.Load(url.Contains("://") ? url : "file://" + url, new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy });
                while (!tarefa.IsCompleted) yield return null;
                if (tarefa.Result) gltf = g;
                else Debug.LogWarning($"[Outros] o avatar não carregou ({url}).");
                carregandoGlb = false;
            }
            while (carregandoGlb) yield return null;
            if (gltf == null || !outros.ContainsKey(o.id)) { o.carregando = false; yield break; }
            var raiz = new GameObject($"Avatar de {o.nome}");
            raiz.transform.SetParent(transform, false);
            raiz.SetActive(false);
            var inst = gltf.InstantiateMainSceneAsync(raiz.transform);
            while (!inst.IsCompleted) yield return null;
            o.carregando = false;
            if (!outros.ContainsKey(o.id)) { Destroy(raiz); yield break; }
            o.avatar = raiz;
            o.anim = SmartChainCity.Quarteirao.GestosMocap.Vestir(raiz.GetComponentInChildren<Animation>());
            if (o.anim != null) foreach (AnimationState s in o.anim) s.wrapMode = WrapMode.Loop;
            o.rotuloAvatar = Rotulo(raiz.transform, new Vector3(0, 2.15f, 0), 0.025f);
        }

        void Tocar(Outro o, string nome)
        {
            if (o.anim == null || o.clipe == nome || o.anim[nome] == null) return;
            o.anim.CrossFade(nome, 0.2f);
            o.clipe = nome;
        }

        void Carro(Outro o, bool ver)
        {
            if (!ver)
            {
                if (o.malhaCarro) o.malhaCarro.SetActive(false);
                return;
            }
            if (!o.malhaCarro || o.modeloMalha != o.veiculo)
            {
                if (o.malhaCarro) Destroy(o.malhaCarro);
                o.malhaCarro = CarroMalha.Criar($"Carro de {o.nome} ({o.veiculo})", CarroMalha.CorDoModelo(o.veiculo), transform);
                // Carro de outro jogador não bate no seu: é só a imagem dele.
                foreach (var c in o.malhaCarro.GetComponentsInChildren<Collider>()) Destroy(c);
                o.modeloMalha = o.veiculo;
                o.rotuloCarro = Rotulo(o.malhaCarro.transform, new Vector3(0, 2.2f, 0), 0.03f);
            }
            o.malhaCarro.SetActive(true);
            // Dirigindo, o carro é ele (a posição suavizada); estacionado, fica onde o dono deixou.
            if (o.modo == "drive") CarroMalha.Por(o.malhaCarro.transform, o.pos.x, o.pos.y, o.rotAtual);
            else CarroMalha.Por(o.malhaCarro.transform, o.carro.x, o.carro.y, o.rotCarro);
            // O nome só no carro que ele dirige (o estacionado fica sem).
            o.rotuloCarro.text = o.modo == "drive" ? o.nome : "";
            var cam = Camera.main;
            if (cam) o.rotuloCarro.transform.rotation = Quaternion.LookRotation(o.rotuloCarro.transform.position - cam.transform.position);
        }

        /// <summary>A altura do chão sob o ponto (a calçada é mais alta que a rua); sem nada embaixo, a das ruas.</summary>
        static float Chao(Vector2 web)
        {
            // De pouco acima da rua: o telhado das lojas não conta.
            var p = CidadePittsburg.ParaUnity(web.x, CidadePittsburg.AlturaRuas + 2.5f, web.y);
            return Physics.Raycast(p, Vector3.down, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : CidadePittsburg.AlturaRuas;
        }

        static TextMesh Rotulo(Transform pai, Vector3 pos, float tamanho)
        {
            var go = new GameObject("Nome");
            go.transform.SetParent(pai, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TextMesh>();
            t.anchor = TextAnchor.LowerCenter;
            t.alignment = TextAlignment.Center;
            t.characterSize = tamanho;
            t.fontSize = 64;
            t.color = Color.white;
            t.fontStyle = FontStyle.Bold;
            return t;
        }
    }
}
