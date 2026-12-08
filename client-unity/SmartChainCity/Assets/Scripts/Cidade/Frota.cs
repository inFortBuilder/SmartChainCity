// A frota de verdade do street view: os modelos 3D grátis da Unity Asset Store (carros, caminhões, motos e máquinas
// agrícolas, Standard Unity Asset Store EULA, fora do git em Assets/_ThirdParty/Veiculos). O MontarFrota.cs (Editor)
// prepara cada um: frente para +z, tamanho real, base no chão, materiais do URP, sem scripts e com um só colisor.
// Sem os modelos no projeto (num clone novo, no CI), a frota fica vazia e o trânsito usa os carros procedurais
// (CarroMalha.cs), como a rua faz com o plátano SpeedTree.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public enum TipoVeiculo { Carro, Caminhao, Moto, Agricola, Onibus }

    [Serializable]
    public class ModeloVeiculo
    {
        public string nome;
        public GameObject prefab;
        public TipoVeiculo tipo;
        [Tooltip("Comprimento (m), do para-choque ao para-choque.")]
        public float comprimento = 4.4f;
        [Tooltip("Chance relativa de nascer no trânsito.")]
        public float peso = 1;
        [Tooltip("Velocidade desejada (m/s): sorteada entre o mínimo e o máximo.")]
        public float vMin = 7, vMax = 10;
    }

    public static class Frota
    {
        /// <summary>Os modelos que estão no projeto (com prefab).</summary>
        public static List<ModeloVeiculo> Validos(ModeloVeiculo[] frota)
        {
            var l = new List<ModeloVeiculo>();
            if (frota != null) foreach (var m in frota) if (m != null && m.prefab && m.peso > 0) l.Add(m);
            return l;
        }

        /// <summary>Sorteia um modelo pelo peso.</summary>
        public static ModeloVeiculo Sortear(List<ModeloVeiculo> validos, System.Random rand)
        {
            if (validos.Count == 0) return null;
            var total = 0f;
            foreach (var m in validos) total += m.peso;
            var r = (float)rand.NextDouble() * total;
            foreach (var m in validos)
            {
                r -= m.peso;
                if (r <= 0) return m;
            }
            return validos[validos.Count - 1];
        }

        public static GameObject Criar(ModeloVeiculo m, string nome, Transform pai)
        {
            var go = UnityEngine.Object.Instantiate(m.prefab, pai, false);
            go.name = $"{nome} ({m.nome})";
            return go;
        }
    }
}
