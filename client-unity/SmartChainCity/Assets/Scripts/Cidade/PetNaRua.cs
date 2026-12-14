// O pet do avatar na rua (E3.1): o gato ou o cachorro do app Pet anda atrás do avatar no street view.
// - Aparece com o pet vivo e fora do hotel (ou do Pet Sitter); some no mapa, sem pet, com o pet morto.
// - Segue o avatar um pouco atrás e ao lado, no passo dele (anda e corre), e pula para perto se ficar longe demais
//   (o ônibus, o carro, a entrada num prédio).
// - O estado vem do mesmo modelo do app Pet (Pet.cs), lido de novo a cada 60 s enquanto o avatar está na rua.
// - Triste (felicidade 0): anda devagar, de cabeça baixa.
//
// PREMISSAS: feito em código com primitivas (sem modelo comprado): o gato menor e laranja, o cachorro maior e marrom.
// Sem colisão: atravessa o que estiver no caminho.
using System.Collections;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class PetNaRua : MonoBehaviour
    {
        public StreetViewCidade streetView;
        public Celular celular;
        public Sessao sessao;
        public Material materialBase;

        const float Intervalo = 60f, Longe = 14f;
        float proxima;
        string especie;
        GameObject corpo;
        Transform cabeca, rabo;
        readonly Transform[] patas = new Transform[4];
        Vector3 posicao;
        float rumo, passo;
        bool visivel;

        Pet Modelo => celular ? celular.Pet : null;

        void Update()
        {
            var naRua = streetView && streetView.Ativo && streetView.jogador && sessao && sessao.Logado && sessao.TemAvatar;
            var p = Modelo;
            if (naRua && p != null && !p.Ocupado && Time.realtimeSinceStartup >= proxima)
            {
                proxima = Time.realtimeSinceStartup + Intervalo;
                StartCoroutine(Ler(p));
            }
            var mostra = naRua && p != null && p.Lido && p.Tem && p.Vivo && !p.NoHotel;
            if (!mostra)
            {
                if (corpo) corpo.SetActive(false);
                visivel = false;
                return;
            }
            if (!corpo || especie != p.Especie) Montar(p.Especie);
            var dono = streetView.jogador.transform;
            var alvo = dono.position - dono.forward * 1.3f + dono.right * 0.7f;
            if (!visivel || (posicao - dono.position).sqrMagnitude > Longe * Longe)
            {
                posicao = alvo;
                rumo = dono.eulerAngles.y;
            }
            corpo.SetActive(true);
            visivel = true;
            Andar(alvo, p.Triste);
        }

        IEnumerator Ler(Pet p)
        {
            yield return p.Atualizar(sessao);
        }

        void Andar(Vector3 alvo, bool triste)
        {
            var dt = Time.deltaTime;
            var plano = alvo - posicao;
            plano.y = 0;
            var dist = plano.magnitude;
            var maxima = triste ? 3f : 7.5f;
            var vel = dist < 0.25f ? 0 : Mathf.Min(maxima, dist * 2.6f);
            if (vel > 0)
            {
                posicao += plano / dist * Mathf.Min(dist, vel * dt);
                rumo = Mathf.MoveTowardsAngle(rumo, Mathf.Atan2(plano.x, plano.z) * Mathf.Rad2Deg, 540 * dt);
            }
            posicao.y = Chao(posicao, alvo.y);
            corpo.transform.SetPositionAndRotation(posicao, Quaternion.Euler(0, rumo, 0));
            // As patas balançam no passo; o rabo abana parado; a cabeça baixa quando ele está triste.
            passo += dt * (vel > 0 ? 4 + vel * 2.2f : 0);
            var ang = vel > 0 ? Mathf.Sin(passo) * 32f : 0;
            for (var i = 0; i < 4; i++) if (patas[i]) patas[i].localRotation = Quaternion.Euler((i == 0 || i == 3 ? ang : -ang), 0, 0);
            if (rabo) rabo.localRotation = Quaternion.Euler(-35, Mathf.Sin(Time.time * (vel > 0 ? 6 : 9)) * (triste ? 5 : 25), 0);
            if (cabeca) cabeca.localRotation = Quaternion.Euler(triste ? 25 : 0, 0, 0);
        }

        /// <summary>A altura do chão no ponto (o primeiro que não é o avatar), senão a do avatar.</summary>
        float Chao(Vector3 p, float padrao)
        {
            var dono = streetView.jogador.transform;
            var acertos = Physics.RaycastAll(new Vector3(p.x, padrao + 2f, p.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            var melhor = float.NegativeInfinity;
            foreach (var h in acertos)
                if (!h.transform.IsChildOf(dono) && !h.transform.IsChildOf(corpo.transform) && h.point.y > melhor) melhor = h.point.y;
            return float.IsNegativeInfinity(melhor) ? padrao : melhor;
        }

        // ------------------------------------------------------------ o corpo

        void Montar(string codigo)
        {
            if (corpo) Destroy(corpo);
            especie = codigo;
            var cachorro = codigo == "dog";
            var cor = cachorro ? new Color(0.55f, 0.38f, 0.22f) : new Color(0.9f, 0.56f, 0.24f);
            var escuro = Color.Lerp(cor, Color.black, 0.35f);
            var m = Material(cor);
            var me = Material(escuro);
            // As medidas, em metros: o cachorro médio e o gato.
            var comp = cachorro ? 0.66f : 0.42f;
            var alt = cachorro ? 0.32f : 0.2f;
            var larg = cachorro ? 0.27f : 0.16f;
            var perna = cachorro ? 0.2f : 0.12f;
            corpo = new GameObject(cachorro ? "Cachorro do jogador" : "Gato do jogador");
            corpo.transform.SetParent(transform, false);
            Parte(PrimitiveType.Sphere, corpo.transform, new Vector3(0, perna + alt / 2, 0), new Vector3(larg, alt, comp), m);
            // As quatro patas: um pivô no quadril para balançar.
            var k = 0;
            foreach (var z in new[] { comp * 0.32f, -comp * 0.32f })
                foreach (var x in new[] { -larg * 0.3f, larg * 0.3f })
                {
                    var pivo = new GameObject("Pata").transform;
                    pivo.SetParent(corpo.transform, false);
                    pivo.localPosition = new Vector3(x, perna + 0.02f, z);
                    Parte(PrimitiveType.Cube, pivo, new Vector3(0, -perna / 2 + alt * 0.15f, 0), new Vector3(larg * 0.2f, perna + alt * 0.3f, larg * 0.2f), me);
                    patas[k++] = pivo;
                }
            // A cabeça com o focinho e as orelhas (do gato, em pé; do cachorro, caídas).
            cabeca = new GameObject("Cabeça").transform;
            cabeca.SetParent(corpo.transform, false);
            cabeca.localPosition = new Vector3(0, perna + alt * 0.9f, comp * 0.5f);
            var cab = cachorro ? 0.2f : 0.15f;
            Parte(PrimitiveType.Sphere, cabeca, new Vector3(0, cab * 0.2f, cab * 0.2f), Vector3.one * cab, m);
            Parte(PrimitiveType.Sphere, cabeca, new Vector3(0, cab * 0.05f, cab * (cachorro ? 0.75f : 0.6f)), new Vector3(cab * 0.5f, cab * 0.4f, cab * (cachorro ? 0.6f : 0.35f)), cachorro ? me : m);
            Parte(PrimitiveType.Sphere, cabeca, new Vector3(0, cab * 0.05f, cab * (cachorro ? 1.05f : 0.78f)), Vector3.one * cab * 0.16f, Material(new Color(0.1f, 0.08f, 0.07f)));
            foreach (var lado in new[] { -1f, 1f })
            {
                var orelha = Parte(PrimitiveType.Cube, cabeca, cachorro ? new Vector3(lado * cab * 0.48f, cab * 0.15f, cab * 0.15f) : new Vector3(lado * cab * 0.3f, cab * 0.65f, cab * 0.15f),
                    cachorro ? new Vector3(cab * 0.12f, cab * 0.5f, cab * 0.3f) : new Vector3(cab * 0.28f, cab * 0.28f, cab * 0.08f), me);
                orelha.localRotation = cachorro ? Quaternion.Euler(0, 0, lado * 12) : Quaternion.Euler(0, 0, 45);
            }
            // O rabo: um pivô no fim do corpo.
            rabo = new GameObject("Rabo").transform;
            rabo.SetParent(corpo.transform, false);
            rabo.localPosition = new Vector3(0, perna + alt * 0.75f, -comp * 0.48f);
            var rc = cachorro ? 0.26f : 0.3f;
            Parte(PrimitiveType.Cube, rabo, new Vector3(0, 0, -rc / 2), new Vector3(0.04f, 0.04f, rc), me);
            foreach (var r in corpo.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Transform Parte(PrimitiveType tipo, Transform pai, Vector3 pos, Vector3 escala, Material m)
        {
            var go = GameObject.CreatePrimitive(tipo);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(pai, false);
            go.transform.localPosition = pos;
            go.transform.localScale = escala;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go.transform;
        }

        readonly System.Collections.Generic.Dictionary<Color, Material> materiais = new System.Collections.Generic.Dictionary<Color, Material>();

        Material Material(Color cor)
        {
            if (materiais.TryGetValue(cor, out var m)) return m;
            m = materialBase ? new Material(materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Pet";
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", cor);
            m.color = cor;
            return materiais[cor] = m;
        }

        void OnDestroy()
        {
            foreach (var m in materiais.Values) Destroy(m);
        }
    }
}
