// Prepara a frota de verdade do street view (Frota.cs) a partir dos modelos grátis da Unity Asset Store que estão no
// projeto, fora do git (Assets/_ThirdParty/Veiculos, Standard Unity Asset Store EULA: não se redistribui o modelo).
// Para cada um, gera em Assets/_ThirdParty/Veiculos/_Gerados um prefab pronto para o trânsito:
// - a frente para +z, a base no chão e o centro em (0, 0), no comprimento real do veículo;
// - só a malha (sem os scripts, luzes, animadores e colisores do pacote) e um BoxCollider na caixa do veículo;
// - os materiais do Built-in (Standard, Autodesk Interactive, os de pintura do pacote) viram URP/Lit, com as mesmas
//   texturas (até 1024 px, para o build Web não crescer demais).
// Sem a pasta (num clone novo, no CI), não gera nada e o trânsito fica com os carros procedurais.
//
// O HEAVY POLICE CAR (3DRedBox) também foi baixado, mas é um blindado futurista de 6 rodas: fica fora da frota.
//
// PREMISSAS: comprimentos reais aproximados (sedã 4,6 m, esportivo 4,5 m, cavalo mecânico 6 m,
// caminhão de lixo 8,5 m, moto 2,15 m, trator antigo 3,8 m); os pesos dão uma rua de cidade pequena do Kansas: muitos
// carros e picapes, alguns caminhões e motos. Os tratores têm peso 0: ficam fora do trânsito da cidade, só nos sítios.
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using SmartChainCity.Cidade;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.EditorTools
{
    public static class MontarFrota
    {
        public const string Pasta = "Assets/_ThirdParty/Veiculos";
        const string Gerados = Pasta + "/_Gerados";
        const int TexturaMax = 1024;

        sealed class Item
        {
            public string nome, origem;
            public TipoVeiculo tipo;
            public float comprimento, peso, vMin, vMax, giro;
            public string porta; // regex das partes da porta do motorista (null: sem porta)
            public bool tesoura; // a porta sobe (esportivo)
            public Vector3 dAssento, dVolante; // acertos do posto do motorista (m, no espaço do veículo)
            public float? inclinar; // o tronco (graus; negativo reclina)
            public bool espelhar; // espelha em x (o ônibus indiano, com as portas na esquerda)
            public string pneus; // regex das malhas dos pneus pesadas demais (viram pneus simples)
            public string folhas; // regex das partes das folhas das portas de passageiros (ônibus)

            public Item O(bool espelho = false, string pneu = null, string folha = null)
            {
                espelhar = espelho;
                pneus = pneu;
                folhas = folha;
                return this;
            }

            public Item P(string regex, bool sobe = false)
            {
                porta = regex;
                tesoura = sobe;
                return this;
            }

            public Item A(Vector3 assento, Vector3 volante, float? tronco = null)
            {
                dAssento = assento;
                dVolante = volante;
                inclinar = tronco;
                return this;
            }
        }

        static Item I(string nome, string origem, TipoVeiculo tipo, float comprimento, float peso, float vMin, float vMax, float giro = 0) =>
            new Item { nome = nome, origem = origem, tipo = tipo, comprimento = comprimento, peso = peso, vMin = vMin, vMax = vMax, giro = giro };

        static readonly Item[] Catalogo =
        {
            I("Sedã", "RealisticMobileCars - Pro3DModels/RMCar26/Prefabs/RMCar26.prefab", TipoVeiculo.Carro, 4.6f, 2f, 7, 10).P("^RMCar26_DoorFrontLeft$"),
            I("Sedã esportivo", "RealisticMobileCars - Pro3DModels/RMCar26/Prefabs/RMCar26_C.prefab", TipoVeiculo.Carro, 4.6f, 1f, 7, 10).P("^RMCar26_DoorFrontLeft$"),
            I("Clássico 1950", "1950s Classic Car #6 Variant/URP/Prefabs/1950sClassicCar#6.prefab", TipoVeiculo.Carro, 4.84f, 0.8f, 6, 9).P(@"^S_LeftDoor(_LOD\d)?$"),
            I("Esportivo", "Sport Car - 3D model/Prefabs/SportCar.prefab", TipoVeiculo.Carro, 4.5f, 0.6f, 9, 12).P("^Left_Door(_Window)?$", true).A(new Vector3(0, -0.11f, 0.25f), new Vector3(0, -0.05f, 0.1f), -40),
            I("Picape", "Pickup/Prefabs/PickUp_Mate.prefab", TipoVeiculo.Carro, 5.4f, 1f, 7, 10).P("^LeftFrontDoor$"),
            I("Picape metálica", "Pickup/Prefabs/PickUp_Metallic.prefab", TipoVeiculo.Carro, 5.4f, 1f, 7, 10).P("^LeftFrontDoor$"),
            I("Picape de serviço", "Pickup/Prefabs/PickUp_Mate_Dirt_Red.prefab", TipoVeiculo.Carro, 5.4f, 0.6f, 6, 9).P("^LeftFrontDoor$"),
            I("Cavalo mecânico", "Single_detailed_truck/Prefabs/Truck.prefab", TipoVeiculo.Caminhao, 6f, 0.7f, 6, 8).A(new Vector3(0, 0.2f, 1f), new Vector3(0, 0.2f, 1f)),
            I("Caminhão de lixo", "Garbage_Truck/Prefab/Garbage_truck_no_damage.prefab", TipoVeiculo.Caminhao, 8.5f, 0.4f, 5, 7).P("^garbage_truck_door_0[12]$"),
            I("Caminhão ZIL-130", "ZIL130_MilitaryTruck/Prefabs/ZIL130_NoCover.prefab", TipoVeiculo.Caminhao, 6.6f, 0.4f, 6, 8).P("^Zil_Door_F[LR]$"),
            I("Moto naked", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_1_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 2", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_2_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 3", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_3_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 4", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_4_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 5", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_5_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto 6", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_6_.prefab", TipoVeiculo.Moto, 2.15f, 0.3f, 8, 11),
            I("Moto da polícia", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_7_.prefab", TipoVeiculo.Moto, 2.3f, 0.3f, 8, 11),
            I("Moto 8", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_8_.prefab", TipoVeiculo.Moto, 2.2f, 0.3f, 8, 11),
            I("Chopper", "MotorcyclePack_/MotorcyclePack_SRP_Build_/Prefab/SuperMotors_9_.prefab", TipoVeiculo.Moto, 2.2f, 0.3f, 7, 10).A(new Vector3(0, -0.06f, -0.12f), new Vector3(0, 0.05f, -0.1f)),
            I("Trator", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Cab_Green.prefab", TipoVeiculo.Agricola, 4.42f, 0, 4, 6).P("^Door_L(_Low1|_Glass)?$").A(new Vector3(0, 0, -0.3f), Vector3.zero),
            I("Trator grande", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Large_Green.prefab", TipoVeiculo.Agricola, 5.9f, 0, 4, 6).P("^Door_L(_Low1|_Glass)?$").A(new Vector3(0, 0, -0.3f), Vector3.zero),
            I("Trator antigo", "OldTractor/Prefab/Old Tractor.prefab", TipoVeiculo.Agricola, 3.8f, 0, 3.5f, 5),
            // Os ônibus das linhas (LinhasOnibus.cs): peso 0, ficam fora do sorteio do trânsito.
            I("Ônibus urbano", Onibus + "/OnibusDTC/OnibusDTC.fbx", TipoVeiculo.Onibus, 12f, 0, 7, 9)
                .O(true, @"^Plane\.04[56]$", @"^Plane\.0(0[689]|1[0-35-9]|2[01]|29|3\d|4[0-2])$"),
            I("Ônibus VDL", Onibus + "/OnibusVDL/OnibusVDL.fbx", TipoVeiculo.Onibus, 11.6f, 0, 7, 9).O(),
        };

        // Os ônibus da CGTrader (Royalty Free, fora do git).
        const string Onibus = "Assets/_ThirdParty/CGTrader/Veiculos";

        static string Origem(Item it) => it.origem.StartsWith("Assets/") ? it.origem : $"{Pasta}/{it.origem}";

        // As máquinas paradas nos sítios de lavoura (RegiaoCidade.cs), no tamanho do pacote (já real).
        static readonly Item[] Maquinas =
        {
            I("Trator com arado", "FarmMachinery/Lite/Art/Prefabs/CMP/FMS_Mach_CMP_01_Ploughing.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator e graneleiro", "FarmMachinery/Lite/Art/Prefabs/CMP/FMS_Mach_CMP_02_GrainHaul.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator grande azul", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Large_Blue.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator azul", "FarmMachinery/Lite/Art/Prefabs/TRC/FMS_Mach_Tractor_Cab_Blue.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Plantadeira", "FarmMachinery/Lite/Art/Prefabs/IMP/FMS_Mach_Seeder.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Grade de discos", "FarmMachinery/Lite/Art/Prefabs/IMP/FMS_Mach_DiscHarrow.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Pulverizador", "FarmMachinery/Lite/Art/Prefabs/IMP/FMS_Mach_Sprayer.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Carreta basculante", "FarmMachinery/Lite/Art/Prefabs/TRL/FMS_Mach_Trailer_Tipper_Grain.prefab", TipoVeiculo.Agricola, 0, 1, 0, 0),
            I("Trator antigo parado", "OldTractor/Prefab/Old Tractor.prefab", TipoVeiculo.Agricola, 3.8f, 1, 0, 0),
        };

        /// <summary>Gera as máquinas agrícolas dos sítios (vazio sem os pacotes no projeto).</summary>
        public static GameObject[] GerarMaquinas()
        {
            var lista = new List<GameObject>();
            if (!AssetDatabase.IsValidFolder(Gerados)) return lista.ToArray();
            var convertidos = new Dictionary<Material, Material>();
            foreach (var it in Maquinas)
            {
                var origem = AssetDatabase.LoadAssetAtPath<GameObject>($"{Pasta}/{it.origem}");
                if (origem) lista.Add(Preparar(it, origem, convertidos));
            }
            AssetDatabase.SaveAssets();
            return lista.ToArray();
        }

        /// <summary>O prefab gerado de um modelo pelo nome (para o carro do jogador), ou null.</summary>
        public static GameObject Prefab(ModeloVeiculo[] frota, string nome)
        {
            foreach (var m in frota) if (m.nome == nome) return m.prefab;
            return null;
        }

        /// <summary>Gera os prefabs da frota e devolve os modelos para o Transito (vazio sem os pacotes no projeto).</summary>
        public static ModeloVeiculo[] Gerar()
        {
            var lista = new List<ModeloVeiculo>();
            if (!AssetDatabase.IsValidFolder(Pasta)) return lista.ToArray();
            if (!AssetDatabase.IsValidFolder(Gerados)) AssetDatabase.CreateFolder(Pasta, "_Gerados");
            if (!AssetDatabase.IsValidFolder(Gerados + "/Materiais")) AssetDatabase.CreateFolder(Gerados, "Materiais");
            var convertidos = new Dictionary<Material, Material>();
            foreach (var it in Catalogo)
            {
                var origem = AssetDatabase.LoadAssetAtPath<GameObject>(Origem(it));
                if (!origem) { Debug.LogWarning($"[Frota] sem {it.origem}"); continue; }
                var prefab = Preparar(it, origem, convertidos, true);
                lista.Add(new ModeloVeiculo { nome = it.nome, prefab = prefab, tipo = it.tipo, comprimento = it.comprimento, peso = it.peso, vMin = it.vMin, vMax = it.vMax });
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Frota] {lista.Count} modelos; {convertidos.Count} materiais convertidos para o URP");
            return lista.ToArray();
        }

        static GameObject Preparar(Item it, GameObject origem, Dictionary<Material, Material> convertidos, bool posto = false)
        {
            var raiz = new GameObject(it.nome);
            var modelo = (GameObject)PrefabUtility.InstantiatePrefab(origem);
            PrefabUtility.UnpackPrefabInstance(modelo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Limpar(modelo);
            modelo.transform.SetParent(raiz.transform, false);
            modelo.transform.localPosition = Vector3.zero;
            modelo.transform.localRotation = Quaternion.Euler(0, it.giro, 0) * modelo.transform.localRotation;
            if (it.espelhar) modelo.transform.localScale = Vector3.Scale(modelo.transform.localScale, new Vector3(-1, 1, 1));

            // Tamanho real (pelo comprimento, ao longo de z) e a caixa com a base no chão e o centro em (0, 0).
            var b = Caixa(raiz);
            if (it.comprimento > 0) modelo.transform.localScale *= it.comprimento / Mathf.Max(0.01f, b.size.z);
            b = Caixa(raiz);
            modelo.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = Caixa(raiz);

            foreach (var r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                    // O ônibus: as janelas translúcidas (dá para ver o motorista e os passageiros).
                    mats[i] = !mats[i] ? Vidro() : it.tipo == TipoVeiculo.Onibus && JanelaOnibus.IsMatch(mats[i].name) ? Vidro(0.5f) : Urp(mats[i], convertidos);
                r.sharedMaterials = mats;
            }
            var col = raiz.AddComponent<BoxCollider>();
            col.center = b.center;
            col.size = b.size;
            if (!string.IsNullOrEmpty(it.pneus)) Pneus(it, raiz);
            if (posto)
            {
                Equipar(it, raiz, b);
                Iluminar(it, raiz, b);
                if (it.tipo == TipoVeiculo.Onibus) Portas(it, raiz, b);
            }

            var caminho = $"{Gerados}/{Arquivo(it.nome)}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(raiz, caminho);
            Object.DestroyImmediate(raiz);
            return prefab;
        }

        // O volante pelo nome (SteeringWheel, S_SteeringWheel, garbage_truck_sterring_wheel...), sem os LODs baixos.
        static readonly Regex Volante = new Regex(@"(?i)ste+r+ing_?wheel");
        static readonly Regex LodBaixo = new Regex(@"(?i)lod[1-9]|low\d");

        /// <summary>
        /// O posto do motorista (Cabine.cs): o volante pelo nome no modelo (ou pela caixa, nos que não têm), o quadril
        /// 40 cm abaixo e 50 cm atrás dele, os pés nos pedais; na moto, o banco, o guidão e as pedaleiras pela caixa.
        /// A porta do motorista é a do lado esquerdo (−x), com a dobradiça na borda da frente.
        /// </summary>
        static void Equipar(Item it, GameObject raiz, Bounds b)
        {
            var cab = raiz.AddComponent<Cabine>();
            cab.tipo = it.tipo;
            var partes = raiz.GetComponentsInChildren<Transform>(true);
            Bounds? vol = null;
            foreach (var t in partes)
                if (Volante.IsMatch(t.name) && !LodBaixo.IsMatch(t.name) && (vol = CaixaDe(t)).HasValue) break;

            if (it.tipo == TipoVeiculo.Moto)
            {
                // Pela altura de uma moto de verdade (o quadril a 78 cm, o guidão a 95 cm, as pedaleiras a 42 cm): a
                // caixa das motos inclui espelhos, para-brisa e giroflex.
                cab.assento = new Vector3(0, 0.78f, b.center.z - b.size.z * 0.16f);
                cab.volante = new Vector3(0, 0.95f, b.center.z + b.size.z * 0.17f);
                cab.larguraVolante = 0.32f;
                cab.pes = new Vector3(0, 0.42f, b.center.z - b.size.z * 0.1f);
                cab.larguraPes = 0.17f;
                cab.inclinar = 30;
            }
            else
            {
                if (it.tipo == TipoVeiculo.Onibus)
                {
                    // O ônibus: o motorista na frente, à esquerda, sentado alto (o volante a 1,45 m do chão), quase deitado.
                    cab.volante = new Vector3(b.min.x + 0.62f, 1.45f, b.max.z - 1.05f);
                    cab.larguraVolante = 0.2f;
                }
                else if (vol.HasValue)
                {
                    var v = vol.Value;
                    // Com a coluna junto (o trator antigo), o volante é a ponta de cima, atrás.
                    cab.volante = v.size.z > 0.6f ? new Vector3(v.center.x, v.max.y - 0.12f, v.min.z + 0.12f) : v.center;
                    cab.larguraVolante = Mathf.Clamp(Mathf.Min(v.size.x, 0.45f) * 0.42f, 0.13f, 0.22f);
                }
                else
                {
                    var frente = it.tipo == TipoVeiculo.Caminhao ? 0.2f : 0.03f;
                    cab.volante = new Vector3(b.center.x - b.size.x * 0.21f, b.min.y + b.size.y * 0.62f, b.center.z + b.size.z * frente);
                }
                cab.assento = cab.volante + new Vector3(0, -0.4f, -0.5f);
                cab.pes = cab.assento + new Vector3(0, -0.38f, 0.72f);
                cab.larguraPes = 0.12f;
            }
            // Os acertos do modelo (vistos na vitrine): o quadril, o volante e o tronco.
            cab.assento += it.dAssento;
            cab.pes += it.dAssento;
            cab.volante += it.dVolante;
            if (it.inclinar.HasValue) cab.inclinar = it.inclinar.Value;

            // A porta: as partes pelo nome, do lado esquerdo, sem repetir as que já vão junto com uma parte-mãe.
            var porta = new List<Transform>();
            Bounds? caixaPorta = null;
            if (!string.IsNullOrEmpty(it.porta))
            {
                var re = new Regex(it.porta);
                foreach (var t in partes)
                {
                    if (!re.IsMatch(t.name)) continue;
                    var c = CaixaDe(t);
                    if (c.HasValue && c.Value.center.x > b.center.x) continue;
                    porta.Add(t);
                    if (!c.HasValue) continue; // um LOD baixo: gira junto, mas não conta na caixa
                    if (caixaPorta.HasValue) { var u = caixaPorta.Value; u.Encapsulate(c.Value); caixaPorta = u; }
                    else caixaPorta = c;
                }
                porta.RemoveAll(t => porta.Exists(o => o != t && t.IsChildOf(o)));
            }
            cab.porta = porta.ToArray();
            if (caixaPorta.HasValue)
            {
                var p = caixaPorta.Value;
                if (it.tesoura)
                {
                    // Tesoura: gira em torno do eixo x, na frente e embaixo da porta, e sobe.
                    cab.dobradica = new Vector3(p.center.x, p.min.y + p.size.y * 0.35f, p.max.z);
                    cab.eixoPorta = Vector3.right;
                    cab.anguloPorta = 70;
                }
                else
                {
                    cab.dobradica = new Vector3(p.center.x, p.center.y, p.max.z - 0.05f);
                    cab.eixoPorta = Vector3.up;
                    cab.anguloPorta = 65;
                }
                cab.saida = new Vector3(b.min.x - 0.45f, 0, p.center.z - 0.15f);
            }
            else cab.saida = new Vector3(b.min.x - 0.55f, 0, cab.assento.z);
            if (it.tipo == TipoVeiculo.Moto) cab.saida = new Vector3(-0.75f, 0, cab.assento.z);
        }

        // As lâmpadas pelo nome da peça ou do material: RMCar26_MainLight, FrontLightLeft1, S_Headlights, BrakeLights...
        static readonly Regex Farol = new Regex(@"(?i)main_?light|front_?light|head_?light");
        static readonly Regex Lanterna = new Regex(@"(?i)brake_?light|back_?light|rear_?light|tail_?light");
        static readonly Regex LuzRe = new Regex(@"(?i)revers");

        /// <summary>
        /// As luzes (Luzes.cs): um brilho em cada farol, lanterna e luz de ré, na superfície da lataria. As lâmpadas vêm
        /// do modelo quando ele as tem (peças ou materiais com o nome); senão, da caixa do veículo, na altura de um carro
        /// de verdade. Sem luz de ré no modelo, ela fica ao lado de cada lanterna (para dentro). A moto tem um farol e uma
        /// lanterna, no meio, e não tem ré.
        /// </summary>
        static void Iluminar(Item it, GameObject raiz, Bounds b)
        {
            var luzes = raiz.AddComponent<Luzes>();
            // Colisores provisórios nas malhas, para achar a lataria com raios.
            var provisorios = new List<MeshCollider>();
            foreach (var mf in raiz.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && !LodBaixo.IsMatch(mf.name)) provisorios.Add(mf.gameObject.AddComponent<MeshCollider>());

            List<Bounds> farol = new List<Bounds>(), lanterna = new List<Bounds>(), re = new List<Bounds>();
            foreach (var r in raiz.GetComponentsInChildren<Renderer>(true))
            {
                if (LodBaixo.IsMatch(r.name)) continue;
                if (Farol.IsMatch(r.name)) farol.Add(r.bounds);
                else if (Lanterna.IsMatch(r.name)) lanterna.Add(r.bounds);
                else if (LuzRe.IsMatch(r.name)) re.Add(r.bounds);
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh)
                {
                    // As lâmpadas que são um material da malha (o clássico, o esportivo): a caixa daquele pedaço.
                    var mats = r.sharedMaterials;
                    for (var i = 0; i < mats.Length && i < mf.sharedMesh.subMeshCount; i++)
                    {
                        if (!mats[i]) continue;
                        var n = mats[i].name;
                        var lista = Farol.IsMatch(n) || n.StartsWith("S_Headlights") || n.StartsWith("FrontLights") ? farol
                            : Lanterna.IsMatch(n) || n.StartsWith("S_RearLights") ? lanterna : LuzRe.IsMatch(n) ? re : null;
                        var caixa = lista != null ? CaixaDoPedaco(mf.sharedMesh, i, r.transform) : null;
                        if (caixa.HasValue) lista.Add(caixa.Value);
                    }
                }
            }

            var moto = it.tipo == TipoVeiculo.Moto;
            var pesado = it.tipo == TipoVeiculo.Caminhao || it.tipo == TipoVeiculo.Agricola || it.tipo == TipoVeiculo.Onibus;
            var meiaLarg = b.size.x * 0.5f - (pesado ? 0.3f : 0.25f);
            var pFarol = Lampadas(farol, b, moto) ?? (moto
                ? new List<Vector3> { new Vector3(0, 0.95f, 0) }
                : Par(meiaLarg, pesado ? 1.0f : 0.68f));
            var pLanterna = Lampadas(lanterna, b, moto) ?? (moto
                ? new List<Vector3> { new Vector3(0, 0.8f, 0) }
                : Par(meiaLarg, pesado ? 0.75f : 0.85f));
            var pRe = moto ? new List<Vector3>() : Lampadas(re, b, false) ?? pLanterna.ConvertAll(p => new Vector3(p.x - Mathf.Sign(p.x) * 0.16f, p.y - 0.05f, 0));

            float tF = moto ? 0.2f : pesado ? 0.34f : 0.3f, tL = moto ? 0.14f : pesado ? 0.24f : 0.2f, tR = 0.13f;
            luzes.farois = Brilhos(raiz, "Farol", pFarol, +1, tF, MatBrilho("_Farol", new Color(4f, 3.8f, 3.3f)), b, provisorios);
            luzes.lanternaForte = MatBrilho("_LanternaForte", new Color(4f, 0.12f, 0.06f));
            luzes.lanternaFraca = MatBrilho("_LanternaFraca", new Color(1.3f, 0.04f, 0.02f));
            luzes.lanternas = Brilhos(raiz, "Lanterna", pLanterna, -1, tL, luzes.lanternaFraca, b, provisorios);
            luzes.res = Brilhos(raiz, "Ré", pRe, -1, tR, MatBrilho("_Re", new Color(3f, 3f, 3f)), b, provisorios);
            foreach (var c in provisorios) Object.DestroyImmediate(c);
        }

        /// <summary>
        /// Os pneus pesados demais do modelo (centenas de milhares de triângulos) viram pneus simples: as malhas pelo nome
        /// saem e, no lugar de cada roda (os vértices agrupados por lado e por eixo), entra um cilindro de 24 lados.
        /// </summary>
        static void Pneus(Item it, GameObject raiz)
        {
            var re = new Regex(it.pneus);
            var pontos = new List<Vector3>();
            foreach (var mf in raiz.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!re.IsMatch(mf.name) || !mf.sharedMesh) continue;
                var v = mf.sharedMesh.vertices;
                for (var i = 0; i < v.Length; i += 7) pontos.Add(raiz.transform.InverseTransformPoint(mf.transform.TransformPoint(v[i])));
                Object.DestroyImmediate(mf.gameObject);
            }
            if (pontos.Count == 0) return;
            // As rodas: por lado (x) e, em cada lado, os grupos ao longo de z separados por mais de 40 cm.
            var rodas = new List<Bounds>();
            foreach (var lado in new[] { -1, 1 })
            {
                var l = pontos.FindAll(p => Mathf.Sign(p.x) == lado);
                l.Sort((a, c) => a.z.CompareTo(c.z));
                Bounds? atual = null;
                foreach (var p in l)
                {
                    if (atual.HasValue && p.z - atual.Value.max.z > 0.4f) { rodas.Add(atual.Value); atual = null; }
                    if (atual.HasValue) { var u = atual.Value; u.Encapsulate(p); atual = u; }
                    else atual = new Bounds(p, Vector3.zero);
                }
                if (atual.HasValue) rodas.Add(atual.Value);
            }
            var malha = Cilindro(24);
            var borracha = AssetDatabase.LoadAssetAtPath<Material>($"{Gerados}/Materiais/_Borracha.mat");
            if (!borracha)
            {
                borracha = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Borracha" };
                borracha.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.05f));
                borracha.SetFloat("_Smoothness", 0.15f);
                AssetDatabase.CreateAsset(borracha, $"{Gerados}/Materiais/_Borracha.mat");
            }
            for (var i = 0; i < rodas.Count; i++)
            {
                var r = rodas[i];
                if (r.size.y < 0.3f) continue;
                var go = new GameObject($"Pneu {i + 1}");
                go.transform.SetParent(raiz.transform, false);
                go.transform.localPosition = r.center;
                go.transform.localScale = new Vector3(r.size.x, r.size.y, r.size.z);
                go.AddComponent<MeshFilter>().sharedMesh = malha;
                go.AddComponent<MeshRenderer>().sharedMaterial = borracha;
            }
            Debug.Log($"[Frota] {it.nome}: {rodas.Count} pneus simples no lugar dos do modelo");
        }

        /// <summary>Um cilindro de diâmetro 1 e largura 1 deitado no eixo x (um asset em _Gerados).</summary>
        static Mesh Cilindro(int lados)
        {
            var caminho = $"{Gerados}/Materiais/_Pneu.asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(caminho);
            if (m) return m;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            for (var i = 0; i <= lados; i++)
            {
                var a = i * Mathf.PI * 2 / lados;
                var d = new Vector3(0, Mathf.Sin(a), Mathf.Cos(a));
                v.Add(new Vector3(-0.5f, 0, 0) + d * 0.5f); n.Add(d);
                v.Add(new Vector3(0.5f, 0, 0) + d * 0.5f); n.Add(d);
            }
            for (var i = 0; i < lados; i++)
            {
                var k = i * 2;
                t.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
            }
            // As tampas (o lado de fora da roda).
            foreach (var s in new[] { -1, 1 })
            {
                var c = v.Count;
                v.Add(new Vector3(0.5f * s, 0, 0)); n.Add(new Vector3(s, 0, 0));
                for (var i = 0; i <= lados; i++)
                {
                    var a = i * Mathf.PI * 2 / lados;
                    v.Add(new Vector3(0.5f * s, Mathf.Sin(a) * 0.5f, Mathf.Cos(a) * 0.5f)); n.Add(new Vector3(s, 0, 0));
                }
                for (var i = 0; i < lados; i++)
                    if (s > 0) t.AddRange(new[] { c, c + 1 + i, c + 2 + i });
                    else t.AddRange(new[] { c, c + 2 + i, c + 1 + i });
            }
            m = new Mesh { name = "Pneu" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        /// <summary>
        /// As portas de passageiros (PortasOnibus.cs), do lado direito (+x): as partes das folhas pelo nome, agrupadas
        /// por folha (o centro ao longo de z, a 15 cm), cada folha num pivô no centro dela. As entradas: na calçada, em
        /// frente à porta da frente (a folha mais à frente) e à do meio; sem as folhas, pela caixa do ônibus.
        /// </summary>
        static void Portas(Item it, GameObject raiz, Bounds b)
        {
            var portas = raiz.AddComponent<PortasOnibus>();
            var folhas = new List<(float z, List<Transform> partes, Bounds caixa)>();
            if (!string.IsNullOrEmpty(it.folhas))
            {
                var re = new Regex(it.folhas);
                foreach (var t in raiz.GetComponentsInChildren<Transform>(true))
                {
                    if (!re.IsMatch(t.name)) continue;
                    var c = CaixaDe(t);
                    if (!c.HasValue || c.Value.center.x < b.center.x) continue;
                    var i = folhas.FindIndex(f => Mathf.Abs(f.z - c.Value.center.z) < 0.15f);
                    if (i < 0) folhas.Add((c.Value.center.z, new List<Transform> { t }, c.Value));
                    else
                    {
                        var f = folhas[i];
                        f.partes.Add(t);
                        f.caixa.Encapsulate(c.Value);
                        folhas[i] = f;
                    }
                }
            }
            var pivos = new List<Transform>();
            foreach (var f in folhas)
            {
                var p = new GameObject($"Folha {pivos.Count + 1}").transform;
                p.SetParent(raiz.transform, false);
                p.localPosition = f.caixa.center;
                foreach (var t in f.partes) t.SetParent(p, true);
                pivos.Add(p);
            }
            portas.folhas = pivos.ToArray();
            float frente = b.max.z - 1.1f, meio = b.center.z - 0.6f;
            if (folhas.Count >= 2)
            {
                folhas.Sort((a, c) => c.z.CompareTo(a.z));
                frente = (folhas[0].z + folhas[Mathf.Min(1, folhas.Count - 1)].z) * 0.5f;
                // A porta do meio: a folha mais à frente entre as que ficam a mais de 3 m da porta da frente.
                var m = folhas.FindAll(f => f.z < frente - 3);
                if (m.Count > 0) meio = (m[0].z + m[Mathf.Min(m.Count - 1, 1)].z) * 0.5f;
            }
            portas.entradas = new[] { new Vector3(b.max.x + 0.6f, 0, frente), new Vector3(b.max.x + 0.6f, 0, meio) };
            Debug.Log($"[Frota] {it.nome}: {pivos.Count} folhas de porta; entradas z {frente:0.00} e {meio:0.00}");
        }

        static List<Vector3> Par(float x, float y) => new List<Vector3> { new Vector3(-x, y, 0), new Vector3(x, y, 0) };

        /// <summary>
        /// As lâmpadas (x, y) a partir das caixas achadas: uma peça que pega os dois lados vira duas lâmpadas perto das
        /// pontas; as do mesmo lado viram uma (a média). Null se não achou nada.
        /// </summary>
        static List<Vector3> Lampadas(List<Bounds> caixas, Bounds b, bool meio)
        {
            if (caixas.Count == 0) return null;
            var pontos = new List<Vector3>();
            foreach (var c in caixas)
            {
                if (!meio && c.size.x > b.size.x * 0.45f)
                {
                    pontos.Add(new Vector3(c.min.x + c.size.x * 0.12f, c.center.y, 0));
                    pontos.Add(new Vector3(c.max.x - c.size.x * 0.12f, c.center.y, 0));
                }
                else pontos.Add(new Vector3(meio ? 0 : c.center.x, c.center.y, 0));
            }
            if (meio)
            {
                var y = 0f;
                foreach (var p in pontos) y += p.y;
                return new List<Vector3> { new Vector3(0, y / pontos.Count, 0) };
            }
            // As peças do meio (uma luz de ré central, a terceira luz de freio) não entram na média dos lados.
            var laterais = pontos.FindAll(p => Mathf.Abs(p.x - b.center.x) > b.size.x * 0.15f);
            if (laterais.Count > 0) pontos = laterais;
            Vector3 esq = Vector3.zero, dir = Vector3.zero;
            int ne = 0, nd = 0;
            foreach (var p in pontos)
                if (p.x < b.center.x) { esq += p; ne++; }
                else { dir += p; nd++; }
            var r = new List<Vector3>();
            if (ne > 0) r.Add(esq / ne);
            if (nd > 0) r.Add(dir / nd);
            return r;
        }

        /// <summary>A caixa de um pedaço (submalha) da malha, no espaço do veículo.</summary>
        static Bounds? CaixaDoPedaco(Mesh malha, int pedaco, Transform t)
        {
            var v = malha.vertices;
            Bounds? r = null;
            foreach (var i in malha.GetIndices(pedaco))
            {
                var p = t.TransformPoint(v[i]);
                if (r.HasValue) { var u = r.Value; u.Encapsulate(p); r = u; }
                else r = new Bounds(p, Vector3.zero);
            }
            return r;
        }

        /// <summary>
        /// Um brilho (um disco emissivo, apagado) em cada lâmpada, na lataria: um raio vindo de fora (da frente, lado
        /// +1, ou de trás, −1) acha a superfície naquele (x, y).
        /// </summary>
        static Renderer[] Brilhos(GameObject raiz, string nome, List<Vector3> pontos, int lado, float tamanho, Material mat, Bounds b, List<MeshCollider> malhas)
        {
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var lista = new List<Renderer>();
            for (var i = 0; i < pontos.Count; i++)
            {
                var p = pontos[i];
                var de = new Vector3(p.x, p.y, lado > 0 ? b.max.z + 1 : b.min.z - 1);
                var raio = new Ray(de, new Vector3(0, 0, -lado));
                var z = lado > 0 ? b.max.z : b.min.z;
                var melhor = float.MaxValue;
                foreach (var c in malhas)
                    if (c.Raycast(raio, out var hit, 3f) && hit.distance < melhor) { melhor = hit.distance; z = hit.point.z; }
                var go = new GameObject($"{nome} {i + 1}");
                go.transform.SetParent(raiz.transform, false);
                go.transform.localPosition = new Vector3(p.x, p.y, z + lado * 0.02f);
                // O quad do Unity aparece de −z: o da frente vira para +z.
                go.transform.localRotation = lado > 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
                go.transform.localScale = Vector3.one * tamanho;
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.enabled = false;
                lista.Add(mr);
            }
            return lista.ToArray();
        }

        /// <summary>O material do brilho: URP/Unlit aditivo com a mancha redonda (_Brilho), na cor dada (acima de 1 satura).</summary>
        static Material MatBrilho(string nome, Color cor)
        {
            var caminho = $"{Gerados}/Materiais/{nome}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            var novo = !m;
            if (novo) m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = nome };
            m.SetTexture("_BaseMap", Mancha());
            m.SetColor("_BaseColor", cor);
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 2);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Cull", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent + 10;
            if (novo) AssetDatabase.CreateAsset(m, caminho);
            else EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A mancha redonda dos brilhos (64 px, branca, com a borda suave).</summary>
        static Texture2D Mancha()
        {
            var caminho = $"{Gerados}/Materiais/_Brilho.asset";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(caminho);
            if (t) return t;
            const int N = 64;
            t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Brilho", wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < N; y++)
                for (var x = 0; x < N; x++)
                {
                    var d = new Vector2(x + 0.5f - N / 2f, y + 0.5f - N / 2f).magnitude / (N / 2f);
                    var a = Mathf.Clamp01(1 - d);
                    a = a * a * (3 - 2 * a); // núcleo forte, borda que some
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a * 1.6f)));
                }
            t.Apply();
            AssetDatabase.CreateAsset(t, caminho);
            return t;
        }

        /// <summary>A caixa das malhas de uma parte (sem os LODs baixos), no espaço do veículo (a raiz está na origem).</summary>
        static Bounds? CaixaDe(Transform t)
        {
            Bounds? r = null;
            foreach (var m in t.GetComponentsInChildren<Renderer>(true))
            {
                if (LodBaixo.IsMatch(m.name)) continue;
                if (r.HasValue) { var u = r.Value; u.Encapsulate(m.bounds); r = u; }
                else r = m.bounds;
            }
            return r;
        }

        /// <summary>Tira tudo que não é malha (scripts, luzes, animadores, colisores, física, som).</summary>
        static void Limpar(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (!c) continue;
                if (c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer || c is LODGroup) continue;
                Object.DestroyImmediate(c);
            }
            // Componentes faltando (scripts de outro pacote que não está no projeto).
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        }

        static Bounds Caixa(GameObject raiz)
        {
            var rs = raiz.GetComponentsInChildren<Renderer>(true);
            var b = new Bounds(raiz.transform.position, Vector3.zero);
            var primeiro = true;
            foreach (var r in rs)
            {
                if (primeiro) { b = r.bounds; primeiro = false; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static string Arquivo(string nome)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '_');
            return nome;
        }

        static bool EhUrp(Shader s) =>
            s && (s.name.StartsWith("Universal Render Pipeline/") || s.name.StartsWith("Shader Graphs/") || s.name.StartsWith("Unlit/") || s.name.StartsWith("SmartChainCity/"));

        /// <summary>O material no URP: o mesmo, se já for; senão um URP/Lit com as texturas e cores do original.</summary>
        static Material Urp(Material m, Dictionary<Material, Material> convertidos)
        {
            if (!m) return m;
            if (EhUrp(m.shader))
            {
                foreach (var p in m.GetTexturePropertyNames()) Limitar(m.GetTexture(p));
                return m;
            }
            if (convertidos.TryGetValue(m, out var pronto)) return pronto;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var n = new Material(lit) { name = m.name };
            Texture Tex(string p) => m.HasProperty(p) ? m.GetTexture(p) : null;
            float F(string p, float padrao) => m.HasProperty(p) ? m.GetFloat(p) : padrao;

            var cor = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            n.SetColor("_BaseColor", cor);
            n.SetTexture("_BaseMap", Limitar(Tex("_MainTex")));
            n.mainTextureScale = m.mainTextureScale;
            n.mainTextureOffset = m.mainTextureOffset;
            var normal = Limitar(Tex("_BumpMap"));
            if (normal)
            {
                n.SetTexture("_BumpMap", normal);
                n.SetFloat("_BumpScale", F("_BumpScale", 1));
                n.EnableKeyword("_NORMALMAP");
            }
            var metal = Limitar(Tex("_MetallicGlossMap"));
            n.SetFloat("_Metallic", F("_Metallic", 0));
            if (metal)
            {
                n.SetTexture("_MetallicGlossMap", metal);
                n.SetFloat("_Smoothness", F("_GlossMapScale", 1));
                n.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else n.SetFloat("_Smoothness", F("_Glossiness", F("_Shininess", 0.5f)));
            var ao = Limitar(Tex("_OcclusionMap"));
            if (ao)
            {
                n.SetTexture("_OcclusionMap", ao);
                n.SetFloat("_OcclusionStrength", F("_OcclusionStrength", 1));
                n.EnableKeyword("_OCCLUSIONMAP");
            }
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor"))
            {
                n.SetColor("_EmissionColor", m.GetColor("_EmissionColor"));
                var em = Limitar(Tex("_EmissionMap"));
                if (em) n.SetTexture("_EmissionMap", em);
                n.EnableKeyword("_EMISSION");
                n.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            // Recorte e transparência (o _Mode do Standard: 1 recorte, 2 fade, 3 transparente; os Legacy transparentes).
            var modo = Mathf.RoundToInt(F("_Mode", 0));
            var transparente = modo >= 2 || m.shader.name.Contains("Transparent") || m.renderQueue >= 2900;
            if (modo == 1)
            {
                n.SetFloat("_AlphaClip", 1);
                n.SetFloat("_Cutoff", F("_Cutoff", 0.5f));
                n.EnableKeyword("_ALPHATEST_ON");
                n.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (transparente)
            {
                n.SetFloat("_Surface", 1);
                n.SetFloat("_Blend", 0);
                n.SetOverrideTag("RenderType", "Transparent");
                n.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                n.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                n.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                n.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                n.SetFloat("_ZWrite", 0);
                n.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                n.SetShaderPassEnabled("ShadowCaster", false);
                n.renderQueue = (int)RenderQueue.Transparent;
            }

            // Um caminho fixo por material de origem: refazer a frota mantém os GUIDs (a cena não muda à toa).
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(m));
            var id = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out var g, out long local) ? $"{g.Substring(0, 8)}_{local}" : guid;
            var caminho = $"{Gerados}/Materiais/{Arquivo(m.name)}_{id}.mat";
            var existente = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (existente)
            {
                existente.shader = lit;
                existente.CopyPropertiesFromMaterial(n);
                existente.shaderKeywords = n.shaderKeywords;
                existente.renderQueue = n.renderQueue;
                existente.SetOverrideTag("RenderType", n.GetTag("RenderType", false));
                existente.SetShaderPassEnabled("ShadowCaster", n.GetShaderPassEnabled("ShadowCaster"));
                existente.globalIlluminationFlags = n.globalIlluminationFlags;
                Object.DestroyImmediate(n);
                EditorUtility.SetDirty(existente);
                n = existente;
            }
            else AssetDatabase.CreateAsset(n, caminho);
            convertidos[m] = n;
            return n;
        }

        /// <summary>O vidro escuro para as janelas sem material no pacote (que ficariam magenta no URP).</summary>
        static readonly Regex JanelaOnibus = new Regex(@"(?i)window|glass|vidro");

        static Material Vidro(float alfa = 0.75f)
        {
            var caminho = alfa < 0.75f ? $"{Gerados}/Materiais/_VidroClaro.mat" : $"{Gerados}/Materiais/_Vidro.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (m) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Vidro" };
            m.SetColor("_BaseColor", new Color(0.06f, 0.08f, 0.1f, alfa));
            m.SetFloat("_Smoothness", 0.95f);
            m.SetFloat("_Surface", 1);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, caminho);
            return m;
        }

        /// <summary>Limita a textura a 1024 px (no importador do pacote, fora do git): o build Web não cresce demais.</summary>
        static Texture Limitar(Texture t)
        {
            if (!t) return t;
            var caminho = AssetDatabase.GetAssetPath(t);
            if (AssetImporter.GetAtPath(caminho) is TextureImporter imp && imp.maxTextureSize > TexturaMax)
            {
                imp.maxTextureSize = TexturaMax;
                imp.SaveAndReimport();
            }
            return t;
        }
    }
}
