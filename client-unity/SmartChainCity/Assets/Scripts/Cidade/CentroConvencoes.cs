// O Centro de Convenções e o Centro Aquático, no vão livre a leste do Parque Ecológico (perto do lago). Entram o
// convencoes.json e os LODs do prédio (tools/scc-builder/bin/city-convention.js, fora do git): o complexo (auditórios,
// área de convivência, restaurante, guaritas, praças de eventos, jardins e o estacionamento) fica num LODGroup, com
// colisor no LOD0 (o avatar anda pelas praças no street view) e o nome na testeira da fachada do auditório. O Centro Aquático, a arena de
// competição de natação e saltos, é montado em código (CentroAquatico.cs). O terreno fica plano embaixo dos dois e sem
// árvores (CidadePittsburg.Reserva, RegiaoCidade). Em volta, o gramado com desníveis e a pista de acesso ao
// estacionamento (PaisagemConvencoes.cs).
//
// PREMISSAS: os dois no plano das ruas (o chão da cidade fica 10 cm abaixo); LOD0 até ~600 m, LOD1 até ~2 km, LOD2
// além (como o Centro Administrativo); a fachada do auditório olha para o +z do modelo (a entrada, as guaritas).
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartChainCity.Cidade
{
    public class CentroConvencoes : MonoBehaviour
    {
        public CidadePittsburg cidade;
        public RegiaoCidade regiao;

        /// <summary>O prédio (null até carregar) e a arena.</summary>
        public Transform Predio { get; private set; }
        public CentroAquatico Aquatico { get; private set; }

        IEnumerator Start()
        {
            while (!cidade || !cidade.Pronto) yield return null;
            var c = cidade.ConvencoesInfo;
            if (c == null)
            {
                Debug.Log("[Convenções] sem convencoes.json: rode o tools/scc-builder/bin/city-convention.js.");
                yield break;
            }
            var a = c.aquatico;
            if (a?.centro != null && a.centro.Length >= 2)
            {
                var go = new GameObject(a.nome ?? "Centro Aquático");
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(a.centro[0], CidadePittsburg.AlturaRuas, a.centro[1]), Quaternion.Euler(0, a.angulo * Mathf.Rad2Deg, 0));
                Aquatico = go.AddComponent<CentroAquatico>();
                Aquatico.materialBase = regiao ? regiao.materialBase : null;
                Aquatico.materialTexto = regiao ? regiao.materialTexto : null;
            }
            // O gramado com desníveis em volta e a pista de acesso ao estacionamento (PaisagemConvencoes.cs).
            var paisagem = new GameObject("Paisagem do Centro de Convenções").AddComponent<PaisagemConvencoes>();
            paisagem.transform.SetParent(transform, false);
            paisagem.cidade = cidade;
            paisagem.regiao = regiao;
            yield return Carregar(c);
        }

        /// <summary>Os LODs do prédio (o mais detalhado primeiro), num LODGroup no centro do convencoes.json.</summary>
        IEnumerator Carregar(CidadePittsburg.Convencoes c)
        {
            if (c.modelo?.lods == null || c.modelo.lods.Length == 0 || c.centro == null || c.centro.Length < 2) yield break;
            var raiz = new GameObject(c.nome ?? "Centro de Convenções");
            raiz.transform.SetParent(transform, false);
            raiz.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(c.centro[0], CidadePittsburg.AlturaRuas, c.centro[1]), Quaternion.Euler(0, c.angulo * Mathf.Rad2Deg, 0));
            var niveis = new List<LOD>();
            var corte = new[] { 0.25f, 0.06f, 0.004f };
            for (var k = 0; k < c.modelo.lods.Length; k++)
            {
                var gltf = new GLTFast.GltfImport();
                var carga = gltf.Load(cidade.UrlDe(c.modelo.lods[k]));
                while (!carga.IsCompleted) yield return null;
                if (!carga.Result) continue;
                var nivel = new GameObject($"LOD{k}");
                nivel.transform.SetParent(raiz.transform, false);
                // O GLB do gltf-transform não marca a cena principal: vale a primeira (como no cidade.glb).
                var inst = gltf.SceneCount > 0 ? gltf.InstantiateSceneAsync(nivel.transform, 0) : gltf.InstantiateMainSceneAsync(nivel.transform);
                while (!inst.IsCompleted) yield return null;
                var rs = nivel.GetComponentsInChildren<Renderer>();
                foreach (var r in rs)
                {
                    r.shadowCastingMode = k == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    // O asfalto das vias e do estacionamento no tom das ruas da cidade (o do builder é um cinza claro).
                    foreach (var m in r.sharedMaterials)
                        if (m && m.name.StartsWith("asfalto"))
                        {
                            if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", CidadePittsburg.CorAsfalto);
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", CidadePittsburg.CorAsfalto);
                        }
                }
                // O LOD 0 segura o avatar no street view (as praças, as escadarias e os prédios).
                if (k == 0)
                    foreach (var mf in nivel.GetComponentsInChildren<MeshFilter>())
                        if (mf.sharedMesh) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                niveis.Add(new LOD(corte[Mathf.Min(k, corte.Length - 1)], rs));
            }
            if (niveis.Count == 0)
            {
                Destroy(raiz);
                Debug.Log($"[Convenções] os LODs do prédio não carregaram ({cidade.UrlDe(c.modelo.lods[0])}).");
                yield break;
            }
            var grupo = raiz.AddComponent<LODGroup>();
            grupo.SetLODs(niveis.ToArray());
            grupo.RecalculateBounds();
            Letreiro(raiz.transform, raiz.transform.Find("LOD0"), c.nome ?? "Centro de Convenções");
            Predio = raiz.transform;
            Debug.Log($"[Convenções] {c.nome}: {niveis.Count} LODs em {raiz.transform.position}; Centro Aquático em {(Aquatico ? Aquatico.transform.position.ToString() : "—")}");
        }

        /// <summary>
        /// O nome na testeira do auditório (a faixa azul da fachada, o material "destaque" do modelo), de frente para a
        /// entrada: no meio da faixa, logo à frente dela. A caixa sai da própria malha, sem posição fixa no código.
        /// </summary>
        void Letreiro(Transform raiz, Transform lod0, string nome)
        {
            var mat = regiao ? regiao.materialTexto : null;
            if (!mat || !lod0) return;
            var caixa = new Bounds();
            var achou = false;
            foreach (var mf in lod0.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (!mf.sharedMesh || !r || !r.sharedMaterial || !r.sharedMaterial.name.StartsWith("destaque")) continue;
                var b = mf.sharedMesh.bounds;
                for (var k = 0; k < 8; k++)
                {
                    var canto = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var p = raiz.InverseTransformPoint(mf.transform.TransformPoint(canto));
                    if (!achou) caixa = new Bounds(p, Vector3.zero);
                    else caixa.Encapsulate(p);
                    achou = true;
                }
            }
            if (!achou) return;
            var fonte = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("Letreiro");
            go.transform.SetParent(raiz, false);
            // O TextMesh se lê olhando para o +z dele: quem chega pela entrada (+z) olha para −z.
            go.transform.SetLocalPositionAndRotation(new Vector3(caixa.center.x, caixa.center.y, caixa.max.z + 0.3f), Quaternion.Euler(0, 180, 0));
            var t = go.AddComponent<TextMesh>();
            t.font = fonte;
            t.fontSize = 64;
            t.characterSize = Mathf.Clamp(caixa.size.y * 0.06f, 0.15f, 0.5f);
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.color = Color.white;
            t.text = nome.ToUpperInvariant();
            go.GetComponent<MeshRenderer>().sharedMaterial = new Material(mat) { mainTexture = fonte.material.mainTexture };
        }
    }
}
