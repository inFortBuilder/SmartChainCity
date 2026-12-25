// Converte clipes humanoides comprados ou baixados (MC Sample, da Mocap Central) para o esqueleto do avatar CC0 do
// jogo (StreamingAssets/Avatar), em clipes legados que o componente Animation do glTFast toca. A entrada e a saída
// ficam em Assets/_ThirdParty, fora do git (a licença da Asset Store não deixa redistribuir): sem o pacote, o jogo
// segue só com os clipes CC0 (GestosMocap.cs).
//
// Para refazer: importe o pacote, copie os FBX de `Clipes` (com os .meta) para Assets/_ThirdParty/MocapCentral/Clipes e
// use o menu SmartChainCity > Converter gestos (MC Sample).
//
// PREMISSAS: 15 quadros por segundo e 0,3° de tolerância ao tirar quadros repetidos, para o clipe ficar leve.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SmartChainCity.EditorTools
{
    public static class ConverterMocap
    {
        public const string Entrada = "Assets/_ThirdParty/MocapCentral/Clipes";
        public const string Saida = "Assets/_ThirdParty/MocapCentral/Resources/GestosMocap";
        /// <summary>Só o que o jogo toca (GestosMocap.cs): o resto pesaria no build à toa.</summary>
        static readonly string[] Usados = { "Stand_Idle_03_LookAround", "Stand_Idle_06_ScratchArm", "Stand_Conv_Talk_05_Generic" };
        const float Quadros = 15, Tolerancia = 0.3f;

        /// <summary>Osso humano do Unity → osso do avatar, sem o lado (_l ou _r).</summary>
        static readonly (string humano, string osso)[] Meio =
        {
            ("Hips", "pelvis"), ("Spine", "spine_01"), ("Chest", "spine_02"), ("UpperChest", "spine_03"), ("Neck", "neck_01"), ("Head", "Head"),
        };
        static readonly (string humano, string osso)[] Lados =
        {
            ("Shoulder", "clavicle"), ("UpperArm", "upperarm"), ("LowerArm", "lowerarm"), ("Hand", "hand"),
            ("UpperLeg", "thigh"), ("LowerLeg", "calf"), ("Foot", "foot"), ("Toes", "ball"),
            (" Thumb Proximal", "thumb_01"), (" Thumb Intermediate", "thumb_02"), (" Thumb Distal", "thumb_03"),
            (" Index Proximal", "index_01"), (" Index Intermediate", "index_02"), (" Index Distal", "index_03"),
            (" Middle Proximal", "middle_01"), (" Middle Intermediate", "middle_02"), (" Middle Distal", "middle_03"),
            (" Ring Proximal", "ring_01"), (" Ring Intermediate", "ring_02"), (" Ring Distal", "ring_03"),
            (" Little Proximal", "pinky_01"), (" Little Intermediate", "pinky_02"), (" Little Distal", "pinky_03"),
        };

        [MenuItem("SmartChainCity/Converter gestos (MC Sample)")]
        static async void PeloMenu() => Debug.Log(await Converter());

        /// <summary>Converte todos os clipes da pasta de entrada e devolve um resumo.</summary>
        public static async Task<string> Converter()
        {
            if (!AssetDatabase.IsValidFolder(Entrada)) return $"Sem {Entrada}: importe o MC Sample primeiro.";
            var alvo = await Alvo();
            try
            {
                Directory.CreateDirectory(Saida);
                AssetDatabase.Refresh();
                var feitos = new List<string>();
                foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { Entrada }))
                    foreach (var clipe in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)).OfType<AnimationClip>())
                    {
                        if (!clipe.humanMotion || clipe.name.StartsWith("__") || !Usados.Contains(Nome(clipe.name))) continue;
                        var novo = Assar(alvo, clipe);
                        novo.name = Nome(clipe.name);
                        var caminho = $"{Saida}/{novo.name}.anim";
                        AssetDatabase.DeleteAsset(caminho);
                        AssetDatabase.CreateAsset(novo, caminho);
                        feitos.Add($"{novo.name} {novo.length:F1}s {new FileInfo(caminho).Length / 1024} KB");
                    }
                AssetDatabase.SaveAssets();
                return $"{feitos.Count} gestos em {Saida}: {string.Join(", ", feitos)}";
            }
            finally
            {
                Object.DestroyImmediate(alvo.gameObject);
            }
        }

        /// <summary>MCU_am_Stand_Idle_03_LookAround → Stand_Idle_03_LookAround.</summary>
        static string Nome(string n)
        {
            foreach (var p in new[] { "MCU_am_", "MCU_af_" })
                if (n.StartsWith(p)) return n.Substring(p.Length);
            return n;
        }

        /// <summary>O avatar do jogo em pose T, com um Animator humanoide feito dos ossos dele.</summary>
        public static async Task<Animator> Alvo()
        {
            var gltf = new GLTFast.GltfImport(null, new GLTFast.UninterruptedDeferAgent());
            var ajustes = new GLTFast.ImportSettings { AnimationMethod = GLTFast.AnimationMethod.Legacy };
            if (!await gltf.Load($"file://{Application.streamingAssetsPath}/Avatar/avatar-man.glb", ajustes)) throw new IOException("O avatar não carregou.");
            var go = new GameObject("AvatarConversor") { hideFlags = HideFlags.DontSave };
            await gltf.InstantiateMainSceneAsync(go.transform);
            Object.DestroyImmediate(go.GetComponentInChildren<Animation>());

            var ossos = go.GetComponentsInChildren<Transform>();
            var humanos = new List<HumanBone>();
            void Osso(string humano, string osso)
            {
                if (ossos.All(o => o.name != osso)) throw new IOException($"O avatar não tem o osso {osso}.");
                humanos.Add(new HumanBone { humanName = humano, boneName = osso, limit = new HumanLimit { useDefaultValues = true } });
            }
            foreach (var (h, o) in Meio) Osso(h, o);
            foreach (var (h, o) in Lados)
            {
                Osso("Left" + h, o + "_l");
                Osso("Right" + h, o + "_r");
            }
            var descricao = new HumanDescription
            {
                human = humanos.ToArray(),
                skeleton = ossos.Select(o => new SkeletonBone { name = o.name, position = o.localPosition, rotation = o.localRotation, scale = o.localScale }).ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0, hasTranslationDoF = false,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(go, descricao);
            if (!avatar.isValid || !avatar.isHuman) throw new IOException("O esqueleto do avatar não virou humanoide.");
            var animator = go.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return animator;
        }

        /// <summary>Toca o clipe humanoide no avatar e grava a rotação de cada osso (e a posição do quadril) num clipe legado.</summary>
        static AnimationClip Assar(Animator alvo, AnimationClip clipe)
        {
            var raiz = alvo.transform;
            var ossos = alvo.GetComponentsInChildren<Transform>()
                .Where(o => Meio.Any(m => m.osso == o.name) || Lados.Any(l => o.name == l.osso + "_l" || o.name == l.osso + "_r")).ToArray();
            var quadril = ossos.First(o => o.name == "pelvis");
            var n = Mathf.Max(2, Mathf.RoundToInt(clipe.length * Quadros) + 1);
            var tempos = new float[n];
            var giros = ossos.Select(_ => new Quaternion[n]).ToArray();
            var lugares = new Vector3[n];

            var grafo = PlayableGraph.Create("ConverterMocap");
            grafo.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var toca = AnimationClipPlayable.Create(grafo, clipe);
            toca.SetApplyFootIK(true);
            AnimationPlayableOutput.Create(grafo, "saida", alvo).SetSourcePlayable(toca);
            for (var i = 0; i < n; i++)
            {
                tempos[i] = clipe.length * i / (n - 1);
                toca.SetTime(tempos[i]);
                grafo.Evaluate();
                raiz.localPosition = Vector3.zero;
                raiz.localRotation = Quaternion.identity;
                for (var b = 0; b < ossos.Length; b++) giros[b][i] = ossos[b].localRotation;
                lugares[i] = quadril.localPosition;
            }
            grafo.Destroy();

            var novo = new AnimationClip { legacy = true, frameRate = Quadros };
            for (var b = 0; b < ossos.Length; b++)
            {
                var q = giros[b];
                for (var i = 1; i < n; i++)
                    if (Quaternion.Dot(q[i - 1], q[i]) < 0) q[i] = new Quaternion(-q[i].x, -q[i].y, -q[i].z, -q[i].w);
                var ficam = Ficam(n, (a, c, i) => Quaternion.Angle(Quaternion.Slerp(q[a], q[c], (i - a) / (float)(c - a)), q[i]) < Tolerancia);
                var caminho = AnimationUtility.CalculateTransformPath(ossos[b], raiz);
                for (var e = 0; e < 4; e++)
                {
                    var eixo = e;
                    novo.SetCurve(caminho, typeof(Transform), "localRotation." + "xyzw"[e], Curva(ficam, tempos, i => q[i][eixo]));
                }
            }
            var fica = Ficam(n, (a, c, i) => (Vector3.Lerp(lugares[a], lugares[c], (i - a) / (float)(c - a)) - lugares[i]).magnitude < 0.002f);
            for (var e = 0; e < 3; e++)
            {
                var eixo = e;
                novo.SetCurve(AnimationUtility.CalculateTransformPath(quadril, raiz), typeof(Transform), "localPosition." + "xyz"[e], Curva(fica, tempos, i => lugares[i][eixo]));
            }
            return novo;
        }

        /// <summary>Os quadros que ficam: tira os que a reta entre os vizinhos já acerta (`serve(de, até, quadro)`).</summary>
        static List<int> Ficam(int n, System.Func<int, int, int, bool> serve)
        {
            var r = new List<int> { 0 };
            var de = 0;
            while (de < n - 1)
            {
                var ate = de + 1;
                while (ate + 1 < n && Enumerable.Range(de + 1, ate - de).All(i => serve(de, ate + 1, i))) ate++;
                r.Add(ate);
                de = ate;
            }
            return r;
        }

        static AnimationCurve Curva(List<int> ficam, float[] tempos, System.Func<int, float> valor)
        {
            var c = new AnimationCurve(ficam.Select(i => new Keyframe(tempos[i], valor(i))).ToArray());
            for (var i = 0; i < c.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.Linear);
            }
            return c;
        }
    }
}
