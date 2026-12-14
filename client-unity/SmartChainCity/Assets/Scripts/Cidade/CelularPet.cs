// O app Pet no celular (a outra parte do Celular): o pet do avatar (E3.1). Os dados vêm do Pet (Pet.cs).
// - Sem pet: a adoção no Pet Shop (gato ou cachorro, com o nome).
// - Com pet: o nível e o multiplicador do turno, a alimentação, a água e a felicidade de 0 a 5, a ração, a água e o
//   passeio, o banho, a tosa e o hotel de 24 h, e os Pet Sitters da cidade (24 h, como o hotel).
// - Morto: enterrar, para adotar outro.
// - Quem é Pet Sitter (a profissão) vê também o próprio atendimento: a diária, abrir e fechar, e os pets sob cuidado.
//
// PREMISSAS: o visual dos outros apps (modo escuro do iOS): título grande, cartões e botões azuis; preços provisórios.
using System.Globalization;
using SmartChainCity.Servicos;
using UnityEngine;

namespace SmartChainCity.Cidade
{
    public partial class Celular
    {
        readonly Pet pet = new Pet();
        /// <summary>O estado do app Pet (o pet que segue o avatar na rua usa o mesmo).</summary>
        public Pet Pet => pet;
        string especiePet = "cat", nomePet = "", diariaPet;
        Vector2 rolagemPet;
        float alturaPet = 600;

        static readonly Color VerdePet = Hex(0x30D158), LaranjaPet = Hex(0xFF9F0A), VermelhoPet = Hex(0xFF453A);

        void AbrirPet()
        {
            pet.Mensagem = null;
            diariaPet = null;
            rolagemPet = Vector2.zero;
            StartCoroutine(pet.Atualizar(sessao));
        }

        void PetApp(Rect a)
        {
            var y = Cabecalho(a, "Pet");
            if (!Logado(a, ref y)) return;
            var p = pet;
            if (!sessao.TemAvatar)
            {
                GUI.Label(new Rect(a.x, y, a.width, 60), "Sem avatar: pegue um na aba Jogo, no mapa, para adotar um pet.", new GUIStyle(mudo) { wordWrap = true });
                return;
            }
            if (!p.Lido)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Lendo...", mudo);
                return;
            }
            var msgA = string.IsNullOrEmpty(p.Mensagem) ? 0 : 46;
            var caixa = new Rect(a.x, y, a.width, a.yMax - y - msgA);
            var largura = a.width - 18;
            rolagemPet = GUI.BeginScrollView(caixa, rolagemPet, new Rect(0, 0, largura, alturaPet));
            var r = new Rect(0, 0, largura, 10000);
            var fim = !p.Tem ? PetAdocao(r) : !p.Vivo ? PetMorto(r) : PetCuidados(r);
            if (p.SouSitter) fim = PetSitterPainel(new Rect(0, fim, largura, 10000));
            alturaPet = Mathf.Max(fim, caixa.height);
            GUI.EndScrollView();
            if (msgA > 0)
                GUI.Label(new Rect(a.x, a.yMax - msgA + 4, a.width, msgA - 4), p.Mensagem,
                    new GUIStyle(texto) { fontSize = 12, wordWrap = true, normal = { textColor = p.UltimoOk ? Color.white : LaranjaPet } });
        }

        static string NomeEspecie(string codigo) => codigo == "cat" ? "Gato" : codigo == "dog" ? "Cachorro" : codigo;

        float PetAdocao(Rect a)
        {
            var p = pet;
            var y = a.y;
            var c = new Rect(a.x, y, a.width, 196);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 10, c.width - 28, 20), "Pet Shop: adoção", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
            var n = Mathf.Max(1, p.Especies.Count);
            var lb = (c.width - 28 - (n - 1) * 8) / n;
            for (var i = 0; i < p.Especies.Count; i++)
            {
                var e = p.Especies[i];
                var sel = especiePet == e.codigo;
                if (GUI.Button(new Rect(c.x + 14 + i * (lb + 8), c.y + 38, lb, 30), $"{e.rotulo} · {e.preco.ToString("N0", Formato.Br)}", new GUIStyle(sel ? botao : PetNeutro) { fontSize = 12 })) especiePet = e.codigo;
            }
            GUI.Label(new Rect(c.x + 14, c.y + 76, c.width - 28, 16), "Nome (até 24 letras)", new GUIStyle(mudo) { fontSize = 11 });
            GUI.SetNextControlName("nomePet");
            nomePet = GUI.TextField(new Rect(c.x + 14, c.y + 94, c.width - 28, 28), nomePet ?? "", 24, PetCampo);
            var escolhida = p.Especies.Find(e => e.codigo == especiePet);
            var nome = (nomePet ?? "").Trim();
            var pode = !p.Ocupado && !p.Internado && escolhida != null && nome.Length > 0 && escolhida.preco <= sessao.Thaler;
            var antes = GUI.enabled;
            GUI.enabled = pode;
            var rotulo = escolhida == null ? "Adotar" : escolhida.preco > sessao.Thaler ? "Sem saldo" : $"Adotar · {escolhida.preco.ToString("N2", Formato.Br)}";
            if (GUI.Button(new Rect(c.x + 14, c.y + 130, c.width - 28, 30), rotulo, pode ? botao : PetApagado))
            {
                GUIUtility.keyboardControl = 0;
                StartCoroutine(p.Adotar(sessao, escolhida.codigo, nome));
            }
            GUI.enabled = antes;
            GUI.Label(new Rect(c.x + 14, c.y + 164, c.width - 28, 30), "Um pet por avatar. O nível dele multiplica a experiência no turno (até 1,25×).",
                new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            y += c.height + 8;
            GUI.Label(new Rect(a.x, y, a.width, 44), "Sem comida, o pet morre; triste, o avatar rende com metade da felicidade. Preços provisórios.",
                new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            return y + 48;
        }

        float PetMorto(Rect a)
        {
            var p = pet;
            var c = new Rect(a.x, a.y, a.width, 104);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 10, c.width - 28, 20), $"{p.Nome} morreu", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 14, c.y + 32, c.width - 28, 18), "Ficou sem comida. Enterre para adotar outro.", new GUIStyle(mudo) { fontSize = 10 });
            var antes = GUI.enabled;
            GUI.enabled = !p.Ocupado;
            if (GUI.Button(new Rect(c.x + 14, c.y + 62, c.width - 28, 30), "Enterrar", PetNeutro)) StartCoroutine(p.Acao(sessao, "enterrar"));
            GUI.enabled = antes;
            return a.y + c.height + 10;
        }

        float PetCuidados(Rect a)
        {
            var p = pet;
            var y = a.y;
            // O pet: nome, espécie, nível e as três barras.
            var c = new Rect(a.x, y, a.width, 132);
            GUI.Box(c, GUIContent.none, cartao);
            GUI.Label(new Rect(c.x + 14, c.y + 8, c.width - 28, 20), p.Nome, new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 15 });
            GUI.Label(new Rect(c.x + 14, c.y + 28, c.width - 28, 16),
                $"{p.EspecieRotulo} · nível {p.Nivel} · ×{p.Multiplicador.ToString("0.00", Formato.Br)} no turno", new GUIStyle(mudo) { fontSize = 11 });
            var col = (c.width - 28) / 3;
            var itens = new[] { ("Alimentação", p.Alimentacao), ("Água", p.Agua), ("Felicidade", p.Felicidade) };
            for (var i = 0; i < itens.Length; i++)
            {
                var (nome, v) = itens[i];
                var x = c.x + 14 + i * col;
                GUI.Label(new Rect(x, c.y + 50, col - 6, 16), nome, new GUIStyle(mudo) { fontSize = 11 });
                GUI.Label(new Rect(x, c.y + 66, col - 6, 22), $"{v}/{Pet.Maximo}", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 16,
                    normal = { textColor = v <= 1 ? VermelhoPet : v <= 2 ? LaranjaPet : Color.white } });
                GUI.Box(new Rect(x, c.y + 90, col - 10, 4), GUIContent.none, barraFundo);
                GUI.Box(new Rect(x, c.y + 90, (col - 10) * Mathf.Clamp01(v / (float)Pet.Maximo), 4), GUIContent.none, barraCheia);
            }
            var proximo = p.ProximoNivel is int px ? $"{p.Xp}/{px} de experiência para o próximo nível" : "Nível máximo";
            GUI.Label(new Rect(c.x + 14, c.y + 104, c.width - 28, 18), p.Triste ? "Triste: o turno conta metade da felicidade." : proximo,
                new GUIStyle(mudo) { fontSize = 11, normal = { textColor = p.Triste ? LaranjaPet : mudo.normal.textColor } });
            y += c.height + 10;

            if (p.NoHotel)
            {
                var onde = p.ComSitter ? "com um Pet Sitter" : "no hotel";
                GUI.Label(new Rect(a.x, y, a.width, 44), $"{p.Nome} está {onde} até {p.NoHotelAte?.ToLocalTime():dd/MM HH:mm}: não perde alimentação nem felicidade.",
                    new GUIStyle(texto) { fontSize = 12, wordWrap = true, normal = { textColor = VerdePet } });
                return y + 48;
            }

            // Cuidados: ração, água e passeio; banho, tosa e hotel.
            var antes = GUI.enabled;
            var lb = (a.width - 16) / 3;
            var racao = p.Servico("racao");
            BotaoPet(new Rect(a.x, y, lb, 30), racao == null ? "Ração" : $"Ração · {racao.preco.ToString("N0", Formato.Br)}",
                racao != null && !p.Ocupado && p.Alimentacao < Pet.Maximo && racao.preco <= sessao.Thaler, () => StartCoroutine(p.Servico(sessao, racao)));
            BotaoPet(new Rect(a.x + lb + 8, y, lb, 30), "Água", !p.Ocupado && p.Agua < Pet.Maximo, () => StartCoroutine(p.Acao(sessao, "agua")));
            BotaoPet(new Rect(a.x + 2 * (lb + 8), y, lb, 30), "Passear", !p.Ocupado && p.PodePasseio, () => StartCoroutine(p.Acao(sessao, "passeio")));
            y += 38;
            var codigos = new[] { "banho", "tosa", "hotel" };
            for (var i = 0; i < codigos.Length; i++)
            {
                var s = p.Servico(codigos[i]);
                if (s == null) continue;
                var nome = codigos[i] == "hotel" ? "Hotel" : s.rotulo;
                BotaoPet(new Rect(a.x + i * (lb + 8), y, lb, 30), $"{nome} · {s.preco.ToString("N0", Formato.Br)}", !p.Ocupado && s.preco <= sessao.Thaler,
                    () => StartCoroutine(p.Servico(sessao, s)), false);
            }
            GUI.enabled = antes;
            y += 38;
            GUI.Label(new Rect(a.x, y, a.width, 44), $"Passear gasta {p.EnergiaDoPasseio} de energia e dá felicidade e saúde ao avatar. O hotel cuida do pet por 24 h. Preços em THALER, provisórios.",
                new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            y += 48;

            // Os Pet Sitters da cidade com vaga: o mesmo cuidado do hotel, pago ao jogador.
            var lista = p.Sitters.FindAll(x => x.vagas > 0);
            if (lista.Count > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 20), "Pet Sitters da cidade", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
                y += 22;
                GUI.Label(new Rect(a.x, y, a.width, 30), "24 h, como o hotel; 90% da diária vai para o sitter.", new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
                y += 18;
                for (var i = 0; i < lista.Count && i < 3; i++)
                {
                    var x = lista[i];
                    BotaoPet(new Rect(a.x, y, a.width, 28), $"Sitter {i + 1} · {x.preco.ToString("N2", Formato.Br)} · {x.vagas} vaga{(x.vagas > 1 ? "s" : "")}",
                        !p.Ocupado && x.preco <= sessao.Thaler, () => StartCoroutine(p.DeixarComSitter(sessao, x)), false);
                    y += 34;
                }
            }
            return y + 6;
        }

        /// <summary>Quem é Pet Sitter: a diária, abrir e fechar o atendimento e os pets sob cuidado.</summary>
        float PetSitterPainel(Rect a)
        {
            var p = pet;
            var y = a.y + 6;
            GUI.Label(new Rect(a.x, y, a.width, 20), "Pet Sitter (você)", new GUIStyle(texto) { fontStyle = FontStyle.Bold, fontSize = 14 });
            y += 22;
            GUI.Label(new Rect(a.x, y, a.width, 44), $"Cuide do pet de outros jogadores por 24 h: você recebe 90% da diária e, com algum pet sob cuidado, o seu turno rende +20%. Até {p.Capacidade} pets por vez.",
                new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            y += 44;
            if (p.Cuidando > 0)
            {
                GUI.Label(new Rect(a.x, y, a.width, 30), $"+20% no turno: cuidando de {p.Cuidando} pet{(p.Cuidando > 1 ? "s" : "")}; o primeiro vai embora {p.PrimeiroVaiEmbora?.ToLocalTime():dd/MM HH:mm}.",
                    new GUIStyle(texto) { fontSize = 11, wordWrap = true, normal = { textColor = VerdePet } });
                y += 32;
            }
            diariaPet ??= p.MinhaDiaria.ToString("0.##", Formato.Br);
            GUI.Label(new Rect(a.x, y + 6, 90, 18), "Diária (THALER)", new GUIStyle(mudo) { fontSize = 11 });
            diariaPet = GUI.TextField(new Rect(a.x + 96, y, a.width - 96, 28), diariaPet, 8, PetCampo);
            y += 36;
            var ok = decimal.TryParse(diariaPet.Replace(".", ","), NumberStyles.Number, Formato.Br, out var diaria) && diaria >= p.DiariaMin && diaria <= p.DiariaMax;
            var antes = GUI.enabled;
            var lb = p.Atendendo ? (a.width - 8) / 2 : a.width;
            BotaoPet(new Rect(a.x, y, lb, 30), p.Atendendo ? "Mudar a diária" : "Atender", !p.Ocupado && ok, () => StartCoroutine(p.Atender(sessao, true, diaria)));
            if (p.Atendendo) BotaoPet(new Rect(a.x + lb + 8, y, lb, 30), "Parar de atender", !p.Ocupado, () => StartCoroutine(p.Atender(sessao, false, p.MinhaDiaria)), false);
            GUI.enabled = antes;
            y += 36;
            var estado = p.Atendendo ? $"Atendendo por {p.MinhaDiaria.ToString("N2", Formato.Br)}, {p.MinhasVagas} vaga{(p.MinhasVagas == 1 ? "" : "s")}." : "Fechado.";
            GUI.Label(new Rect(a.x, y, a.width, 30), $"Diária de {p.DiariaMin.ToString("N2", Formato.Br)} a {p.DiariaMax.ToString("N2", Formato.Br)} THALER. {estado}",
                new GUIStyle(mudo) { fontSize = 10, wordWrap = true });
            return y + 36;
        }

        GUIStyle petNeutro, petApagado, petCampo;
        /// <summary>O campo de texto, mais claro que o cartão.</summary>
        GUIStyle PetCampo
        {
            get
            {
                if (petCampo != null) return petCampo;
                petCampo = new GUIStyle(campo) { normal = { background = Fatia(10, Hex(0x3A3A3C)).normal.background, textColor = Color.white } };
                petCampo.focused.background = petCampo.hover.background = petCampo.normal.background;
                petCampo.focused.textColor = petCampo.hover.textColor = Color.white;
                return petCampo;
            }
        }
        /// <summary>O botão secundário (cinza, texto branco).</summary>
        GUIStyle PetNeutro => petNeutro ??= Botao(Hex(0x2C2C2E), Color.white);
        /// <summary>O botão que não dá agora (cinza, texto apagado).</summary>
        GUIStyle PetApagado => petApagado ??= Botao(Hex(0x1C1C1E), new Color(1, 1, 1, 0.35f));

        /// <summary>Um botão do app: azul (ou cinza) quando dá, cinza apagado quando não dá.</summary>
        void BotaoPet(Rect r, string rotulo, bool pode, System.Action acao, bool principal = true)
        {
            var antes = GUI.enabled;
            GUI.enabled = pode;
            if (GUI.Button(r, rotulo, new GUIStyle(!pode ? PetApagado : principal ? botao : PetNeutro) { fontSize = 12 })) acao();
            GUI.enabled = antes;
        }
    }
}
