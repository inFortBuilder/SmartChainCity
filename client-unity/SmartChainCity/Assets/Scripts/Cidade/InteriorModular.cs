// A casa modular por dentro. Diferente da T1 e dos prédios, ela não tem uma cópia longe da cidade: a casa do lote já tem
// os cômodos e os móveis que o dono montou no SCC Builder, então o avatar entra nela mesma, e pela janela se vê a rua.
//
// Os pontos de uso saem das peças: a geladeira, o fogão, as camas, o banheiro, os assentos, as portas de dentro (abrem e
// fecham com o E) e as portas da rua (saem por elas). O chat e os visitantes são os mesmos das outras casas.
//
// PREMISSAS: o lugar de ficar de pé na frente de cada móvel e a altura do assento; uma luz só, no teto do cômodo em que o
// avatar está.
using System.Collections.Generic;
using System.Linq;
using SmartChainCity.Obra;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class InteriorCasa
    {
        CasaModular.Montada modular;
        CasaModular.Peca portaDaEntrada;
        Light luzModular;
        float foraDesde;
        static readonly float[] NiveisModular = Enumerable.Range(0, 5).Select(a => CasaModular.AlturaDo(a)).ToArray();

        /// <summary>As alturas dos andares da planta em uso.</summary>
        float[] Nv => modular != null ? NiveisModular : Niveis;
        /// <summary>A escala da planta em uso (a modular já está em metros).</summary>
        float Esc => modular != null ? 1f : Escala;
        /// <summary>O giro da planta no mundo: só a casa modular fica no rumo do lote.</summary>
        float Giro => raiz ? raiz.eulerAngles.y : 0;

        void PrepararModular(CasaModular.Montada m, CasaModular.Peca entrada)
        {
            predio = null;
            modular = m;
            portaDaEntrada = entrada;
            raiz = m.go.transform;
            andares = new[] { raiz };
            portas = new List<Porta>();
            pontos = new List<Ponto>();
            foraDesde = 0;

            foreach (var f in m.folhas)
            {
                if (f.peca.andar == 0 && CasaModular.PortaDaRua(f.peca.id)) continue; // essa é a de sair
                var porta = new Porta { pivo = f.pivo, giro = 95 };
                portas.Add(porta);
                pontos.Add(new Ponto { nivel = f.peca.andar, xz = new Vector2(f.peca.x, f.peca.z), acao = "porta", porta = porta, rotulo = () => porta.aberta ? "Fechar a porta" : "Abrir a porta" });
            }
            foreach (var o in m.casa.pecas)
            {
                void Usa(float px, float pz, string acao, string rotulo, int horas = 0) =>
                    pontos.Add(new Ponto { nivel = o.andar, xz = o.Ponto(px, pz), acao = acao, rotulo = () => rotulo, horas = horas });
                void Senta(float px, float pz, float rumo, float levanta, string rotulo) =>
                    pontos.Add(new Ponto { nivel = o.andar, xz = o.Ponto(px, pz + levanta), acao = "sentar", rotulo = () => rotulo, assento = o.Ponto(px, pz), face = o.Rumo(0, rumo) });
                switch (o.id)
                {
                    case "geladeira": Usa(0, 0.8f, "comer", "Abrir a geladeira"); break;
                    case "fogao": Usa(0, 0.75f, "cozinhar", "Usar o fogão"); break;
                    case "cama_casal":
                        Usa(-1.15f, 0.2f, "dormir", "Deitar na cama de casal", 8);
                        Usa(1.15f, 0.2f, "dormir", "Deitar na cama de casal", 8);
                        break;
                    case "cama_solteiro":
                        Usa(-0.85f, 0.2f, "dormir", "Deitar na cama de solteiro", 4);
                        Usa(0.85f, 0.2f, "dormir", "Deitar na cama de solteiro", 4);
                        break;
                    case "vaso": Usa(0, 0.7f, "higiene", "Usar o banheiro"); break;
                    case "pia_banheiro": Usa(0, 0.65f, "higiene", "Usar a pia"); break;
                    case "banheira": Usa(0, 0.8f, "higiene", "Usar a banheira"); break;
                    case "chuveiro": Usa(0, 0.9f, "higiene", "Usar o chuveiro"); break;
                    case "sofa":
                        foreach (var x in new[] { -0.6f, 0, 0.6f }) Senta(x, 0.1f, 1, 0.75f, "Sentar no sofá");
                        break;
                    case "poltrona": Senta(0, 0.1f, 1, 0.75f, "Sentar na poltrona"); break;
                    case "mesa_jantar":
                        foreach (var x in new[] { -0.42f, 0.42f })
                        {
                            Senta(x, 0.68f, -1, 0.5f, "Sentar à mesa");
                            Senta(x, -0.68f, 1, -0.5f, "Sentar à mesa");
                        }
                        break;
                    case "escrivaninha": Senta(0.05f, 0.3f, -1, 0.55f, "Sentar na cadeira"); break;
                    default:
                        if (o.andar != 0 || !CasaModular.PortaDaRua(o.id)) break;
                        var qual = o;
                        pontos.Add(new Ponto { nivel = 0, xz = o.Ponto(0, -0.6f), acao = "sair", rotulo = () => "Sair da casa", saida = qual });
                        break;
                }
            }
            if (!luzModular)
            {
                luzModular = new GameObject("Luz do cômodo").AddComponent<Light>();
                luzModular.transform.SetParent(transform, false);
                luzModular.type = LightType.Point;
                luzModular.range = 8f;
                luzModular.intensity = 1.6f;
                luzModular.color = new Color(1f, 0.93f, 0.83f);
                luzModular.shadows = LightShadows.None;
            }
            luzModular.gameObject.SetActive(true);
        }

        /// <summary>O lado de dentro (−1) ou de fora (1) de uma porta da rua, no mundo.</summary>
        Vector3 JuntoDaPorta(CasaModular.Peca p, float lado, float longe)
        {
            var q = p.Ponto(0, lado * longe);
            return Mundo(q.x, lado < 0 ? NiveisModular[0] + 0.05f : 0.1f, q.y);
        }

        /// <summary>O yaw do Unity de uma direção no plano da casa.</summary>
        float YawDe(Vector2 rumo) => Mathf.Atan2(-rumo.x, rumo.y) * Mathf.Rad2Deg + Giro;

        /// <summary>A cada quadro: a luz do cômodo, e quem foi parar no quintal (caiu do deck) já está na rua.</summary>
        void NaModularCadaQuadro(Vector2 m, float y)
        {
            luzModular.transform.position = Mundo(m.x, Nv[Andar] + 2.5f, m.y);
            var dentro = y > 1f || modular.casa.pecas.Any(o => o.andar == 0 && o.id == "piso" && Mathf.Abs(o.x - m.x) < 1.7f && Mathf.Abs(o.z - m.y) < 1.7f);
            foraDesde = dentro ? 0 : foraDesde + Time.deltaTime;
            if (foraDesde > 0.5f) Sair(false);
        }

        void DesmontarModular()
        {
            if (modular == null) return;
            foreach (var p in portas) if (p.pivo) p.pivo.localRotation = Quaternion.identity;
            if (luzModular) luzModular.gameObject.SetActive(false);
            modular = null;
            portaDaEntrada = null;
            raiz = null; // a casa continua no lote
        }
    }
}
