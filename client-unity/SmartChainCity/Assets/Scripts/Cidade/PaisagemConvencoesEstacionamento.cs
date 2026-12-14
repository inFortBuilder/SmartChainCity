// O estacionamento do Centro de Convenções (parte da PaisagemConvencoes): as vagas pintadas nos dois pátios ao norte
// do complexo, os postes de iluminação e os carros estacionados de um dia de evento.
// - Os pátios do modelo (a "calçada" de cada lado do corredor central, 30 m de fundo) ganham o piso de asfalto e quatro
//   fileiras de vagas de 2,5 × 5 m: uma de frente para o corredor central, duas encostadas pela traseira dos dois lados
//   do corredor de dentro (9 m) e uma de frente para o corredor de fora. As linhas brancas separam as vagas e marcam a
//   traseira das fileiras encostadas.
// - Os postes: 10 m, braço duplo sobre as duas fileiras encostadas, a cada 30 m; um de quatro braços na ilha da entrada
//   e outro na rotatória. À noite, cada um acende a luminária e um spot para baixo (Update da PaisagemConvencoes).
// - Os carros: os da cidade (CarroMalha), ~60% das vagas (mais perto da entrada), quase todos de frente para dentro,
//   numa malha por material (centenas de carros em poucas chamadas de desenho), cada um com o seu colisor.
// - O carro do jogador anda nos corredores, nas vagas e no pátio da entrada (NoEstacionamento), fora da ilha da entrada
//   e da rotatória.
//
// PREMISSAS: as medidas vêm do modelo (Pittsburg, giro de 90°), em metros a partir do centro do complexo na web
// (dx para +x da web, dz para +z): os pátios de dz 215,5 a 245,5 (norte) e 160,5 a 190,5 (sul, o espelho em dz 203, o
// eixo do corredor central), as vagas de dx −114 a 61 (70 por fileira, longe do recorte da rotatória); o pátio da
// entrada de dx −159 a −124,5, aberto de dz 174 a 231,5; a ilha da entrada com 17 m de base em dx −152 e a ponta em
// dx −131; a rotatória com 26 m de raio em dx 95,5. Com outro giro, as peças giram junto (só testado com 90°).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public partial class PaisagemConvencoes
    {
        const float EixoDz = 203f, VagaX0 = -114f, Vaga = 2.5f, Fundo = 5f;
        const int VagasPorFileira = 70;
        // As fileiras do pátio norte (dz da frente e do fundo); o sul é o espelho em EixoDz.
        static readonly (float frente, float fundo)[] Fileiras = { (216f, 221f), (226f, 221f), (235f, 240f), (245f, 240f) };
        static readonly float[] PostesX = { -104f, -74f, -44f, -14f, 16f, 46f };

        public int Vagas { get; private set; }
        public int Estacionados { get; private set; }

        /// <summary>Do ponto da web para o espaço do complexo (dx, dz), desfazendo o giro.</summary>
        Vector2 NoComplexo(float x, float z)
        {
            float px = x - centro.x, pz = z - centro.y, c = Mathf.Cos(-giro), s = Mathf.Sin(-giro);
            return new Vector2(px * c - pz * s, px * s + pz * c);
        }

        /// <summary>O ponto (web) é corredor, vaga ou pátio da entrada do estacionamento.</summary>
        bool NoEstacionamento(float x, float z)
        {
            if (centro == Vector2.zero) return false;
            var p = NoComplexo(x, z);
            float dx = p.x, dz = p.y;
            if (dx < -159f || dx > 140f || dz < 136f || dz > 270f) return false;
            if (dx < -150f && (dz < 174f || dz > 231.5f)) return false; // os jardins da frente, dos lados da entrada
            if ((dx - 95.5f) * (dx - 95.5f) + (dz - EixoDz) * (dz - EixoDz) < 26f * 26f) return false; // a rotatória
            if (dx >= -152f && dx <= -131f && Mathf.Abs(dz - EixoDz) < 8.5f * (1f - (dx + 152f) / 21f) + 0.5f) return false; // a ilha
            return true;
        }

        void Estacionamento()
        {
            if (centro == Vector2.zero) return;
            var raiz = new GameObject("Estacionamento").transform;
            raiz.SetParent(transform, false);
            // O espaço do complexo: x do Unity = −dx (o espelho da web), z = dz; o giro em volta do centro.
            raiz.SetPositionAndRotation(CidadePittsburg.ParaUnity(centro.x, 0, centro.y), Quaternion.Euler(0, giro * Mathf.Rad2Deg, 0));
            colisores = new GameObject("Colisores").transform;
            colisores.SetParent(raiz, false);
            if (!cubo)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cubo = temp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(temp);
            }
            var piso = Cor("Piso do estacionamento", CidadePittsburg.CorAsfalto * 1.15f, 0.1f);
            var branco = Cor("Faixa da vaga", new Color(0.92f, 0.92f, 0.9f), 0.3f);
            var metal = Cor("Poste do estacionamento", new Color(0.45f, 0.47f, 0.5f), 0.5f);
            var concreto = Cor("Base do poste", new Color(0.7f, 0.7f, 0.68f), 0.1f);
            const float topo = 1.4f, yPiso = topo + 0.012f, yLinha = yPiso + 0.008f;
            float x0 = VagaX0, x1 = VagaX0 + VagasPorFileira * Vaga;

            foreach (var espelho in new[] { false, true })
            {
                float Z(float dz) => espelho ? 2 * EixoDz - dz : dz;
                // O piso de asfalto do pátio, com 50 cm da calçada do modelo em volta.
                De(-(x1 + 0.5f), -(x0 - 0.5f), topo - 0.05f, yPiso, Mathf.Min(Z(215.9f), Z(245.1f)), Mathf.Max(Z(215.9f), Z(245.1f)), piso, false);
                foreach (var (frente, fundo) in Fileiras)
                {
                    // As linhas entre as vagas (12 cm, o fundo todo da vaga).
                    for (var k = 0; k <= VagasPorFileira; k++)
                    {
                        var dx = x0 + k * Vaga;
                        De(-dx - 0.06f, -dx + 0.06f, yPiso, yLinha, Mathf.Min(Z(frente), Z(fundo)), Mathf.Max(Z(frente), Z(fundo)), branco, false);
                    }
                    Vagas += VagasPorFileira;
                }
                // A traseira das fileiras encostadas (a linha do meio das duas).
                foreach (var dz in new[] { 221f, 240f })
                    De(-x1, -x0, yPiso, yLinha, Z(dz) - 0.06f, Z(dz) + 0.06f, branco, false);
                // Os postes na traseira das fileiras encostadas, com o braço sobre as duas fileiras.
                foreach (var dz in new[] { 221f, 240f })
                    foreach (var dx in PostesX)
                        Poste(raiz, new Vector3(-dx, topo, Z(dz)), false, metal, concreto);
            }
            // O de quatro braços na ilha da entrada e o da rotatória.
            Poste(raiz, new Vector3(145f, topo, EixoDz), true, metal, concreto);
            Poste(raiz, new Vector3(-95.5f, topo, EixoDz), true, metal, concreto);
            Carros(raiz, x0, topo);
            Juntar(raiz, new[] { branco, piso });
        }

        /// <summary>O poste de 10 m (no espaço do estacionamento): braço ao longo do z (ou em cruz) e um spot.</summary>
        void Poste(Transform raiz, Vector3 pe, bool cruz, Material metal, Material concreto)
        {
            const float alto = 10f, braco = 2.6f;
            De(pe.x - 0.2f, pe.x + 0.2f, pe.y, pe.y + 0.5f, pe.z - 0.2f, pe.z + 0.2f, concreto);
            De(pe.x - 0.11f, pe.x + 0.11f, pe.y + 0.5f, pe.y + alto, pe.z - 0.11f, pe.z + 0.11f, metal);
            var y = pe.y + alto - 0.2f;
            De(pe.x - 0.06f, pe.x + 0.06f, y, y + 0.14f, pe.z - braco, pe.z + braco, metal, false);
            if (cruz) De(pe.x - braco, pe.x + braco, y, y + 0.14f, pe.z - 0.06f, pe.z + 0.06f, metal, false);
            var pontas = cruz
                ? new[] { new Vector3(0, 0, braco), new Vector3(0, 0, -braco), new Vector3(braco, 0, 0), new Vector3(-braco, 0, 0) }
                : new[] { new Vector3(0, 0, braco), new Vector3(0, 0, -braco) };
            foreach (var o in pontas)
                De(pe.x + o.x - 0.35f, pe.x + o.x + 0.35f, y - 0.16f, y, pe.z + o.z - 0.35f, pe.z + o.z + 0.35f, Luz, false);
            Spot(raiz, new Vector3(pe.x, y - 0.2f, pe.z), 150f, 40f, cruz ? 210f : 150f);
        }

        /// <summary>Os carros estacionados: o carro da cidade copiado em cada vaga sorteada, numa malha por material.</summary>
        void Carros(Transform raiz, float x0, float topo)
        {
            // Os modelos: um carro de cada cor, desmontado em peças (malha, material e lugar dentro do carro).
            var molde = new GameObject("Molde");
            var pecas = new List<(Mesh malha, Material mat, Matrix4x4 m)>[CarroMalha.Cores.Length];
            for (var i = 0; i < CarroMalha.Cores.Length; i++)
            {
                var c = CarroMalha.Criar("Carro", CarroMalha.Cores[i], molde.transform);
                pecas[i] = new List<(Mesh, Material, Matrix4x4)>();
                foreach (var mf in c.GetComponentsInChildren<MeshFilter>())
                    pecas[i].Add((mf.sharedMesh, mf.GetComponent<MeshRenderer>().sharedMaterial, c.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix));
            }
            Destroy(molde);

            var rnd = new System.Random(2026);
            foreach (var espelho in new[] { false, true })
                foreach (var (frente, fundo) in Fileiras)
                    for (var k = 0; k < VagasPorFileira; k++)
                    {
                        // Mais carros perto da entrada (dx baixo), como num evento que encheu de lá para cá.
                        var dx = x0 + (k + 0.5f) * Vaga;
                        var chance = Mathf.Lerp(0.85f, 0.4f, (float)k / VagasPorFileira);
                        if (rnd.NextDouble() > chance) continue;
                        var dzMeio = (frente + fundo) / 2;
                        var paraDentro = Mathf.Sign(fundo - frente); // a frente do carro aponta para o fundo da vaga
                        if (rnd.NextDouble() < 0.12) paraDentro = -paraDentro; // alguns entraram de ré
                        var z = espelho ? 2 * EixoDz - dzMeio : dzMeio;
                        var sentido = espelho ? -paraDentro : paraDentro;
                        var pos = new Vector3(-dx + (float)(rnd.NextDouble() - 0.5) * 0.3f, topo, z + (float)(rnd.NextDouble() - 0.5) * 0.3f);
                        var giroCarro = Quaternion.Euler(0, (sentido > 0 ? 0f : 180f) + (float)(rnd.NextDouble() - 0.5) * 4f, 0);
                        var onde = Matrix4x4.TRS(pos, giroCarro, Vector3.one);
                        foreach (var (malha, mat, m) in pecas[rnd.Next(pecas.Length)]) Peca(mat, malha, onde * m);
                        var go = new GameObject("Carro estacionado");
                        go.transform.SetParent(colisores, false);
                        go.transform.SetLocalPositionAndRotation(pos + Vector3.up * 0.75f, giroCarro);
                        go.AddComponent<BoxCollider>().size = new Vector3(1.8f, 1.5f, 4.4f);
                        Estacionados++;
                    }
        }
    }
}
