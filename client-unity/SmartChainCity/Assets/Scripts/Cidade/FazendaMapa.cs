// A fazenda no mapa (E3.4, região A3): a fazenda do jogador (o slot da Prefeitura, no game-core) fica no sítio da
// área rural que ele tem no world. Se ele tem mais de um, ela fica no primeiro (o de número menor).
// - Os sítios do jogador vêm do world (GET /v1/world/me/lots, os lotes da área rural); a fazenda, do app Fazenda
//   (Fazenda.cs, o mesmo modelo do celular).
// - No sítio da fazenda: a casa da fazenda, os 4 canteiros com a cor do estado de cada um (sem arar, arado,
//   crescendo, pronto para colher) e as estruturas que ele comprou (galinheiro, chiqueiro, pasto com curral,
//   comedouro). A placa troca "VENDE-SE" por "FAZENDA" (RegiaoCidade.cs).
// - Sem sítio, a fazenda continua no app, sem lugar no mapa; o app diz para comprar um sítio.
//
// PREMISSAS: o lugar é só do cliente (o game-core não guarda onde a fazenda fica); tudo feito em código, com o
// material base da região, sem modelo comprado; os canteiros de 14 x 10 m e a casa de 10 x 8 m ficam perto da porteira.
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public class FazendaMapa : MonoBehaviour
    {
        public static FazendaMapa Atual { get; private set; }

        public CidadePittsburg cidade;
        public RegiaoCidade regiao;
        public Sessao sessao;
        public Celular celular;

        /// <summary>O sítio (lote) onde a fazenda fica, ou -1.</summary>
        public int Lote { get; private set; } = -1;
        /// <summary>Os sítios da área rural do jogador, em ordem.</summary>
        public readonly List<int> Sitios = new List<int>();
        public bool Lido { get; private set; }
        public Fazenda Modelo => celular ? celular.Fazenda : null;
        public bool TemFazenda => Modelo != null && Modelo.Lido && Modelo.Tem;

        const float Intervalo = 60f;
        string quem, assinatura;
        float proxima;
        bool lendo;
        GameObject obra;
        readonly Dictionary<Color, Material> materiais = new Dictionary<Color, Material>();

        void Awake() => Atual = this;

        void Update()
        {
            if (!sessao || !cidade || !cidade.Pronto) return;
            // Entrou, saiu ou trocou de conta: lê de novo agora.
            var agora = sessao.Logado ? sessao.Email : null;
            if (agora != quem)
            {
                quem = agora;
                proxima = 0;
                Sitios.Clear();
                MudarLote(-1);
                Lido = false;
            }
            if (quem != null && !lendo && Time.realtimeSinceStartup >= proxima) StartCoroutine(Ler());
            Montar();
        }

        /// <summary>Lê de novo já (depois de comprar um sítio ou a fazenda).</summary>
        public void Atualizar() => proxima = 0;

        IEnumerator Ler()
        {
            lendo = true;
            proxima = Time.realtimeSinceStartup + Intervalo;
            Api.Resposta r = null;
            yield return Api.Chamar(Api.World, "/v1/world/me/lots", "GET", null, sessao.Token, x => r = x);
            if (r != null && r.Ok && sessao.Logado)
            {
                Sitios.Clear();
                foreach (var l in Json.Lista(r.dados, "lots"))
                {
                    var id = (int)Json.Numero(l, "id", -1);
                    if (id >= 0 && cidade.EhRural(id)) Sitios.Add(id);
                }
                Sitios.Sort();
                Lido = true;
                MudarLote(Sitios.Count > 0 ? Sitios[0] : -1);
            }
            // A fazenda (o mesmo modelo do app): o mapa mostra o estado dos canteiros e as estruturas.
            if (Lote >= 0 && Modelo != null && !Modelo.Ocupado) yield return Modelo.Atualizar(sessao);
            lendo = false;
        }

        void MudarLote(int novo)
        {
            if (novo == Lote) return;
            var antes = Lote;
            Lote = novo;
            if (regiao)
            {
                regiao.RefazerPlaca(antes);
                regiao.RefazerPlaca(novo);
            }
        }

        // ------------------------------------------------------------ a obra no sítio

        /// <summary>Monta (ou desmonta) a fazenda no sítio quando o lugar, os canteiros ou as estruturas mudam.</summary>
        void Montar()
        {
            var a = Assinatura();
            if (a == assinatura) return;
            if (Lote >= 0 && (!regiao || !regiao.Pronto)) return;
            assinatura = a;
            if (obra) Destroy(obra);
            obra = null;
            if (Lote < 0 || !regiao.SitioDoLote(Lote, out var cantos, out var portao)) return;
            obra = new GameObject("Fazenda do jogador");
            obra.transform.SetParent(transform, false);
            Construir(cantos, portao);
        }

        string Assinatura()
        {
            if (Lote < 0) return "-";
            var f = Modelo;
            var s = new System.Text.StringBuilder($"{Lote}|{TemFazenda}");
            if (TemFazenda)
            {
                foreach (var c in f.Canteiros) s.Append('|').Append(EstadoDoCanteiro(c));
                foreach (var e in f.MinhasEstruturas) s.Append('|').Append(e);
            }
            return s.ToString();
        }

        /// <summary>"mato" (sem arar), "arado", "crescendo" ou "pronto".</summary>
        public static string EstadoDoCanteiro(Fazenda.Canteiro c) =>
            c.pronto ? "pronto" : !string.IsNullOrEmpty(c.cultura) ? "crescendo" : c.arado ? "arado" : "mato";

        static readonly Color Parede = new Color(0.93f, 0.9f, 0.82f), Telhado = new Color(0.62f, 0.25f, 0.18f), Madeira = new Color(0.45f, 0.32f, 0.2f),
            Mato = new Color(0.36f, 0.5f, 0.24f), Terra = new Color(0.42f, 0.29f, 0.18f), Broto = new Color(0.3f, 0.66f, 0.22f), Maduro = new Color(0.86f, 0.7f, 0.22f),
            Lama = new Color(0.4f, 0.31f, 0.24f), Agua = new Color(0.3f, 0.45f, 0.6f);

        void Construir(Vector2[] c, Vector2 portao)
        {
            // Os eixos do sítio (na web): u ao longo da estrada, d para o fundo.
            var u = (c[1] - c[0]).normalized;
            var d = ((c[2] + c[3]) / 2 - (c[0] + c[1]) / 2).normalized;
            var giro = Quaternion.LookRotation(new Vector3(-d.x, 0, d.y));
            Vector2 P(float lado, float fundo) => portao + u * lado + d * fundo;

            // A casa da fazenda: à esquerda da porteira, com o telhado de duas águas.
            Casa(P(-24, 22), giro, 10, 3.2f, 8, Parede, Telhado);

            // Os 4 canteiros, 2 x 2, à direita da porteira.
            var f = Modelo;
            for (var k = 0; k < 4; k++)
            {
                var estado = TemFazenda && k < f.Canteiros.Count ? EstadoDoCanteiro(f.Canteiros[k]) : "mato";
                var centro = P(14 + (k % 2) * 17, 18 + (k / 2) * 13);
                Canteiro(centro, giro, estado);
            }

            if (!TemFazenda) return;
            var tem = f.MinhasEstruturas;
            if (tem.Contains("galinheiro")) Casa(P(-28, 44), giro, 5, 2.2f, 4, new Color(0.7f, 0.3f, 0.22f), Madeira);
            if (tem.Contains("comedouro")) Caixa(P(-21, 44), giro, new Vector3(2.4f, 0.5f, 0.7f), Madeira, 0.25f);
            if (tem.Contains("chocadeira")) Caixa(P(-28, 39), giro, new Vector3(1.2f, 0.9f, 0.9f), new Color(0.85f, 0.85f, 0.8f), 0.45f);
            if (tem.Contains("chiqueiro"))
            {
                Caixa(P(-12, 46), giro, new Vector3(9, 0.08f, 9), Lama, 0.04f);
                Cerca(P(-12, 46), giro, 9, 9, 0.9f);
            }
            if (tem.Contains("pasto"))
            {
                Cerca(P(10, 62), giro, 40, 24, 1.3f);
                Caixa(P(26, 54), giro, new Vector3(3, 0.6f, 1.2f), Agua, 0.3f);
            }
        }

        /// <summary>A altura do chão desenhado no ponto da web.</summary>
        float Chao(Vector2 p) => regiao.AlturaDoChao(p.x, p.y);

        Vector3 Em(Vector2 p, float y) => new Vector3(-p.x, Chao(p) + y, p.y);

        GameObject Caixa(Vector2 p, Quaternion giro, Vector3 tamanho, Color cor, float y)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(obra.transform, false);
            go.transform.SetPositionAndRotation(Em(p, y), giro);
            go.transform.localScale = tamanho;
            go.GetComponent<MeshRenderer>().sharedMaterial = Material(cor);
            return go;
        }

        void Casa(Vector2 p, Quaternion giro, float largura, float altura, float fundo, Color parede, Color telhado)
        {
            Caixa(p, giro, new Vector3(largura, altura, fundo), parede, altura / 2 - 0.2f);
            // As duas águas: placas inclinadas que se encontram no meio.
            var meia = largura / 2 + 0.4f;
            var inclinacao = 28f;
            var aba = meia / Mathf.Cos(inclinacao * Mathf.Deg2Rad);
            var subida = Mathf.Tan(inclinacao * Mathf.Deg2Rad) * meia / 2;
            foreach (var lado in new[] { -1f, 1f })
            {
                var go = Caixa(p, giro, new Vector3(aba, 0.18f, fundo + 0.8f), telhado, 0);
                var direita = giro * Vector3.right;
                go.transform.position = Em(p, altura - 0.2f + subida) + direita * lado * meia / 2;
                go.transform.rotation = giro * Quaternion.Euler(0, 0, -lado * inclinacao);
            }
        }

        void Canteiro(Vector2 p, Quaternion giro, string estado)
        {
            var chao = estado == "mato" ? Mato : Terra;
            Caixa(p, giro, new Vector3(14, 0.3f, 10), chao, 0.1f);
            if (estado != "crescendo" && estado != "pronto") return;
            // As fileiras da plantação: verdes crescendo, douradas prontas para colher.
            var cor = estado == "pronto" ? Maduro : Broto;
            var direita = giro * Vector3.right;
            for (var k = 0; k < 6; k++)
            {
                var go = Caixa(p, giro, new Vector3(0.9f, estado == "pronto" ? 0.9f : 0.5f, 8.6f), cor, 0.5f);
                go.transform.position += direita * (-5.5f + k * 2.2f);
            }
        }

        /// <summary>Uma cerca retangular de réguas (sem colisão), com a altura dada.</summary>
        void Cerca(Vector2 p, Quaternion giro, float largura, float fundo, float altura)
        {
            var direita = giro * Vector3.right;
            var frente = giro * Vector3.forward;
            var centro = Em(p, altura / 2);
            foreach (var (desloca, tamanho) in new[]
            {
                (frente * fundo / 2, new Vector3(largura, altura, 0.12f)), (-frente * fundo / 2, new Vector3(largura, altura, 0.12f)),
                (direita * largura / 2, new Vector3(0.12f, altura, fundo)), (-direita * largura / 2, new Vector3(0.12f, altura, fundo)),
            })
            {
                var go = Caixa(p, giro, tamanho, Madeira, altura / 2);
                go.transform.position = centro + desloca;
            }
        }

        Material Material(Color cor)
        {
            if (materiais.TryGetValue(cor, out var m)) return m;
            m = regiao && regiao.materialBase ? new Material(regiao.materialBase) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Fazenda";
            m.SetColor("_BaseColor", cor);
            m.color = cor;
            return materiais[cor] = m;
        }

        void OnDestroy()
        {
            foreach (var m in materiais.Values) Destroy(m);
            if (Atual == this) Atual = null;
        }
    }
}
