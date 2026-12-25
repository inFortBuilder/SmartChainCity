// O prédio de construtor na rua: o modelo (GLB) que o jogador enviou pelo SCC Builder e que recebeu o alvará.
// - O arquivo vem do world (GET /v1/world/buildings/:id/model), que confere se é o mesmo que passou pela validação.
// - O modelo é posto como o validate-lot do Builder o conferiu: centrado na planta, apoiado no chão, com a altura e o
//   giro gravados no world. A altura dá a escala, porque a unidade do arquivo (cm, pés...) não vem na lista.
// - Sem o arquivo (o Builder desligado, a rede caiu), fica um volume simples com a área, a altura e os andares certos, e
//   o ImoveisRua tenta de novo mais tarde.
//
// PREMISSAS: até 60 mil triângulos, o colisor é a própria malha; acima disso, uma caixa (calcular o colisor de uma malha
// grande trava o quadro). O volume simples é quadrado.
using System.Collections;
using System.Collections.Generic;
using SmartChainCity.Servicos;
using UnityEngine;
using UnityEngine.Networking;

namespace SmartChainCity.Cidade
{
    /// <summary>O que o world diz do prédio com alvará.</summary>
    public sealed class DadosPredio
    {
        public string id, sha;
        public Vector2 centro;
        public float giro, altura, area;
        public int andares;
        public bool TemModelo => !string.IsNullOrEmpty(sha);
    }

    public sealed class PredioConstrutor
    {
        const int TriangulosDoColisor = 60000;

        public GameObject go;
        /// <summary>Metade da largura e do fundo, sem o giro.</summary>
        public Vector2 meia;
        /// <summary>É o volume simples no lugar do modelo?</summary>
        public bool simples;
        GLTFast.GltfImport gltf;

        static Material parede, faixa;

        /// <summary>Monta o prédio no lugar dele, no chão `y`: o modelo do construtor ou, sem ele, o volume simples.</summary>
        public static IEnumerator Montar(DadosPredio d, Transform pai, string nome, float y, System.Action<PredioConstrutor> pronto)
        {
            var p = new PredioConstrutor { go = new GameObject(nome) };
            p.go.transform.SetParent(pai, false);
            if (d.TemModelo) yield return p.Modelo(d);
            if (!p.go) yield break; // a rua foi desmontada enquanto o arquivo vinha
            if (p.gltf == null) p.Volume(d);
            p.go.transform.SetPositionAndRotation(CidadePittsburg.ParaUnity(d.centro.x, y, d.centro.y), Quaternion.Euler(0, -d.giro, 0));
            pronto(p);
        }

        public void Destruir()
        {
            if (go) Object.Destroy(go);
            gltf?.Dispose(); // as malhas e as texturas do arquivo
            gltf = null;
        }

        IEnumerator Modelo(DadosPredio d)
        {
            byte[] bytes;
            using (var req = UnityWebRequest.Get($"{Api.World.TrimEnd('/')}/v1/world/buildings/{d.id}/model"))
            {
                req.timeout = 45;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.Log($"[Imóveis] o modelo do prédio {d.id} não veio ({req.responseCode}): fica o volume simples.");
                    yield break;
                }
                bytes = req.downloadHandler.data;
            }
            var g = new GLTFast.GltfImport();
            go.transform.position = new Vector3(0, -2000, 0); // longe da vista enquanto as partes chegam
            var tarefa = g.Load(bytes);
            while (!tarefa.IsCompleted) yield return null;
            var ok = !tarefa.IsFaulted && tarefa.Result && g.SceneCount > 0 && go;
            // Dentro de um apoio: o apoio leva a escala e o centro, e o prédio leva o lugar e o giro.
            var apoio = ok ? new GameObject("Modelo").transform : null;
            if (ok)
            {
                apoio.SetParent(go.transform, false);
                // O arquivo pode não dizer qual é a cena principal (é opcional no glTF): vale a primeira.
                var inst = g.InstantiateSceneAsync(apoio, g.DefaultSceneIndex ?? 0);
                while (!inst.IsCompleted) yield return null;
                ok = !inst.IsFaulted && inst.Result && go;
            }
            var malhas = ok ? go.GetComponentsInChildren<MeshRenderer>() : null;
            if (!ok || malhas.Length == 0)
            {
                if (apoio) Object.Destroy(apoio.gameObject);
                g.Dispose();
                Debug.LogWarning($"[Imóveis] o modelo do prédio {d.id} não abriu: fica o volume simples.");
                yield break;
            }
            // O prédio ainda está na origem e sem giro: a caixa das malhas é a do modelo.
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var caixa = malhas[0].bounds;
            foreach (var r in malhas) caixa.Encapsulate(r.bounds);
            var k = d.altura > 0 && caixa.size.y > 0.0001f ? d.altura / caixa.size.y : 1;
            apoio.localScale = Vector3.one * k;
            apoio.localPosition = new Vector3(-caixa.center.x, -caixa.min.y, -caixa.center.z) * k;
            meia = new Vector2(caixa.extents.x, caixa.extents.z) * k;
            gltf = g;

            long triangulos = 0;
            var filtros = go.GetComponentsInChildren<MeshFilter>();
            foreach (var f in filtros)
                if (f.sharedMesh)
                    for (var i = 0; i < f.sharedMesh.subMeshCount; i++) triangulos += f.sharedMesh.GetIndexCount(i) / 3;
            if (triangulos <= TriangulosDoColisor)
            {
                foreach (var f in filtros)
                    if (f.sharedMesh) f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
            }
            else Caixa(caixa.size.y * k);
        }

        void Caixa(float altura)
        {
            var c = go.AddComponent<BoxCollider>();
            c.center = new Vector3(0, altura / 2, 0);
            c.size = new Vector3(meia.x * 2, altura, meia.y * 2);
        }

        /// <summary>O volume simples: o corpo claro com uma faixa de janelas por andar, numa malha só.</summary>
        void Volume(DadosPredio d)
        {
            simples = true;
            var lado = Mathf.Sqrt(Mathf.Max(9, d.area)) / 2;
            var altura = Mathf.Max(2.5f, d.altura);
            meia = new Vector2(lado, lado);
            var pos = new List<Vector3>();
            var nor = new List<Vector3>();
            List<int> corpo = new List<int>(), vidro = new List<int>();
            void Quadro(List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 e, Vector3 n)
            {
                var i = pos.Count;
                pos.AddRange(new[] { a, b, c, e });
                for (var k = 0; k < 4; k++) nor.Add(n);
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            void Anel(List<int> t, float m, float y0, float y1)
            {
                for (var k = 0; k < 4; k++)
                {
                    var q = Quaternion.Euler(0, 90 * k, 0);
                    Quadro(t, q * new Vector3(-m, y0, -m), q * new Vector3(-m, y1, -m), q * new Vector3(m, y1, -m), q * new Vector3(m, y0, -m), q * Vector3.back);
                }
            }
            Anel(corpo, lado, 0, altura);
            Quadro(corpo, new Vector3(-lado, altura, -lado), new Vector3(-lado, altura, lado), new Vector3(lado, altura, lado), new Vector3(lado, altura, -lado), Vector3.up);
            var andares = Mathf.Clamp(d.andares, 1, 120);
            var pe = altura / andares;
            for (var i = 0; i < andares; i++) Anel(vidro, lado + 0.03f, (i + 0.32f) * pe, (i + 0.8f) * pe);
            var malha = new Mesh { name = "Volume do prédio" };
            malha.SetVertices(pos);
            malha.SetNormals(nor);
            malha.subMeshCount = 2;
            malha.SetTriangles(corpo, 0);
            malha.SetTriangles(vidro, 1);
            malha.RecalculateBounds();
            if (!parede)
            {
                var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                parede = new Material(lit) { name = "Prédio simples", color = new Color(0.80f, 0.79f, 0.76f) };
                parede.SetFloat("_Smoothness", 0.15f);
                faixa = new Material(lit) { name = "Prédio simples: janelas", color = new Color(0.17f, 0.23f, 0.29f) };
                faixa.SetFloat("_Smoothness", 0.85f);
            }
            var v = new GameObject("Volume");
            v.transform.SetParent(go.transform, false);
            v.AddComponent<MeshFilter>().sharedMesh = malha;
            v.AddComponent<MeshRenderer>().sharedMaterials = new[] { parede, faixa };
            v.AddComponent<DestroiMalha>();
            Caixa(altura);
        }

        /// <summary>A malha feita em código não sai da memória com o objeto: sai aqui.</summary>
        sealed class DestroiMalha : MonoBehaviour
        {
            void OnDestroy()
            {
                var f = GetComponent<MeshFilter>();
                if (f && f.sharedMesh) Destroy(f.sharedMesh);
            }
        }
    }
}
