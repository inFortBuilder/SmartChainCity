// Os lugares do jogo para o celular (app Mapas), os mesmos do mapa web (pittsburg.js, phonePlaces): as lojas da rua
// (lojas-rua.js), o Mercado da Prefeitura (mercado-rua.js), o local de trabalho do setor da profissão do avatar
// (trabalho.js) e a Praça da Prefeitura (o Centro Administrativo). As coordenadas são as da frente de cada prédio no
// mapa web, nas coordenadas do Three.js. Os prédios ainda não estão no Unity: o GPS leva até o ponto.
using System.Collections.Generic;

namespace SmartChainCity.Cidade
{
    public static class Lugares
    {
        public struct Lugar
        {
            public string id, rotulo;
            public float x, z;
        }

        /// <summary>O setor de cada profissão (SECTORS do trabalho.js).</summary>
        static readonly Dictionary<string, string> SetorDaProfissao = new Dictionary<string, string>();

        static readonly (string setor, string rotulo, float x, float z, string[] profissoes)[] Setores =
        {
            ("padaria", "Padaria e Cozinha", -1430.9f, 4811.3f, new[] { "padeiro", "confeiteiro", "cozinheiro", "chef", "garcom" }),
            ("saude", "Hospital", -1364.1f, 4919.9f, new[] { "enfermeira", "dentista", "farmaceutico", "medico" }),
            ("escola", "Escola", -1336.0f, 4819.7f, new[] { "professor", "orientador_escolar", "coordenador_escolar", "diretor" }),
            ("seguranca", "Delegacia e Bombeiros", -1477.0f, 4853.9f, new[] { "bombeiro", "policial", "perito", "delegado" }),
            ("obras", "Construtora", -1351.8f, 4780.8f, new[] { "pedreiro", "construtor", "arquiteto", "engenheiro_civil", "incorporador" }),
            ("imoveis", "Imobiliária", -1311.2f, 4880.9f, new[] { "corretor_imoveis", "consultor_imoveis", "administrador_condominio" }),
            ("pet", "Clínica Pet", -1299.7f, 4824.6f, new[] { "tosador", "pet_sitter", "adestrador", "veterinario" }),
            ("moda", "Ateliê de Moda", -1433.7f, 4761.2f, new[] { "alfaiate", "modelista", "designer_acessorios", "estilista" }),
            ("campo", "Cooperativa do Campo", -1349.0f, 4952.6f, new[] { "agricultor", "pescador", "fazendeiro", "agronomo" }),
            ("transporte", "Garagem de Transportes", -1315.0f, 4788.2f, new[] { "motorista", "mecanico" }),
            ("hotel", "Hotel", -1502.1f, 4883.9f, new[] { "recepcionista", "concierge", "hoteleiro" }),
            ("aeroporto", "Escritório da Aviação", -1284.2f, 4857.1f, new[] { "piloto", "astronauta" }),
        };

        static Lugares()
        {
            foreach (var s in Setores)
                foreach (var p in s.profissoes) SetorDaProfissao[p] = s.setor;
        }

        /// <summary>Os lugares, com o trabalho da profissão (se houver) e a praça do Centro Administrativo.</summary>
        public static List<Lugar> Todos(string profissao, CidadePittsburg cidade)
        {
            var l = new List<Lugar>
            {
                new Lugar { id = "loja", rotulo = "Loja do jogo", x = -1385.7f, z = 4872.5f },
                new Lugar { id = "farmacia", rotulo = "Farmácia", x = -1402.6f, z = 4836.5f },
                new Lugar { id = "mercado", rotulo = "Mercado da Prefeitura", x = -1409.1f, z = 4860.2f },
                new Lugar { id = "banco", rotulo = "New Bank (agência)", x = AgenciaBanco.FrenteWeb.x, z = AgenciaBanco.FrenteWeb.y },
                new Lugar { id = "moradia", rotulo = "Residencial e Hotel", x = Residencial.FrenteWeb.x, z = Residencial.FrenteWeb.y },
                // A entrada do acesso ao aeroporto, na rua do parque (Aeroporto.cs).
                new Lugar { id = "aeroporto", rotulo = "Aeroporto", x = Aeroporto.Acesso.Cx, z = Aeroporto.Acesso.z0 },
                // A rotatória onde começa a rua do bairro de férias (BairroFerias.cs).
                new Lugar { id = "ferias", rotulo = "Bairro de Férias", x = BairroFerias.EntradaWeb.x, z = BairroFerias.EntradaWeb.y },
            };
            if (!string.IsNullOrEmpty(profissao) && SetorDaProfissao.TryGetValue(profissao, out var setor))
                foreach (var s in Setores)
                    if (s.setor == setor) l.Add(new Lugar { id = "trabalho", rotulo = $"Trabalho: {s.rotulo}", x = s.x, z = s.z });
            var c = cidade ? cidade.CivicoInfo : null;
            if (c?.centro != null) l.Add(new Lugar { id = "praca", rotulo = "Praça da Prefeitura", x = c.centro[0], z = c.centro[1] });
            return l;
        }
    }
}
