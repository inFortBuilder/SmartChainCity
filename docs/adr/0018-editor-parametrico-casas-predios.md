# ADR-0018 — Editor paramétrico de casas e prédios no jogo

- **Status:** Proposto
- **Data:** 2026-12-14
- **Trilhas afetadas:** client · backend · tools · econ

## Contexto

Hoje o jogador tem dois caminhos para pôr algo no lote:

1. **Imóvel do catálogo** (E2.5). `POST /v1/world/cities/:code/lots/:id/property` com `{type}` (Casa T1, T2, T3…). O world cobra THALER (`burn/construction`). No Unity, o [ImoveisRua.cs](../../client-unity/SmartChainCity/Assets/Scripts/Cidade/ImoveisRua.cs) desenha a casa com um modelo único, que fica fora do git (`.local/imoveis/house-t1/`, licença não confirmada). A casa fica com a fachada a 4 m da divisa da frente. Sem o arquivo, nenhuma casa aparece.
2. **Prédio de construtor** (E2.10). O construtor converte um GLB no [SCC Builder](../../tools/scc-builder/README.md). O world manda o polígono do lote e as regras da zona ao `validate-lot.php`, cobra a outorga em SCITY e espera o alvará da moderação. Pede um modelo 3D pronto, ou seja, um jogador que saiba modelar. O cliente Unity ainda não desenha esses prédios.

O responsável pelo produto quer um terceiro caminho: **o jogador monta a própria casa ou o próprio prédio dentro do jogo e o põe no lote**. A referência é o asset de Unity *Fantastic Building Maker*.

Zonas da cidade hoje (`.local/cidades/pittsburg/lotes.json`, gravadas no world pelo `import-city.ts`):

| Zona | Gabarito | Coeficiente | Recuo |
|---|---|---|---|
| Residencial | 15 m | 1,4 | 4 m |
| Uso misto | 60 m | 3,5 | 3 m |
| Comercial central | 160 m | 6 | 3 m |
| Rural | 12 m | 0,15 | 10 m |

### O que é o Fantastic Building Maker (FBM)

Fontes lidas em 2026-12-14: a [página do produto](https://www.masterpixel3d.com.rksoft.com.br/fbm/) e a [página do vídeo](https://www.youtube.com/watch?v=EChOiKVwWYE). Nada foi baixado nem comprado.

- **O que a página diz.** O FBM monta prédios a partir de peças reutilizáveis, dentro do editor do Unity. A página cita fachadas e lojas no térreo, janelas, materiais, detalhes de arquitetura, toldos e entradas. Diz que a altura, a planta e o ritmo da fachada variam, e que há um modo de dia e noite para ver o prédio em cada luz.
- **O que a página não diz.** Não traz lista de peças, regras de encaixe, atalhos, formatos de exportação, nem a forma como os dados são salvos. A página do vídeo só devolveu o cabeçalho do YouTube, sem título nem descrição. Os tutoriais citados na página (montagem e troca de dia e noite) não foram vistos.
- **O que vem do pedido do responsável.** Os atalhos (Ctrl + botão direito troca o material, Shift troca a forma), os controles deslizantes de largura, profundidade e andares, e a exportação em prefab com colisores ou em FBX vêm do texto do responsável, não da página.

O modelo de peças que se tira daí é o mesmo dos kits modulares de arquitetura em geral:

- o prédio é uma **grade**: vãos na largura e na profundidade, e andares na altura;
- cada célula da fachada recebe uma **peça** (parede, janela, porta, vitrine, coluna) e um **material**;
- o térreo e a cobertura têm peças próprias;
- o editor troca a peça ou o material de cada célula sem remodelar nada.

Isso cabe bem num formato de dados pequeno, que o servidor consegue validar.

## Opções consideradas

### Onde o editor roda

1. **Editor dentro do cliente Unity, no próprio lote.** O cliente Unity já é o jogo na web (build WebGL/WebGPU), no PC e no console ([ADR-0017](0017-cliente-unity6-urp.md)). O jogador edita no lugar onde a casa vai ficar, com a luz e o `CicloDia` do jogo. É uma base de código só.
2. **Editor web à parte, em Three.js, no SCC Builder.** Reaproveita o `sceneEditor.js`. Mas seria um segundo motor desenhando as mesmas peças, com materiais e luz diferentes dos do jogo. Também iria contra o [ADR-0017](0017-cliente-unity6-urp.md), que substituiu o [ADR-0009](0009-cliente-web-nativo.md).
3. **Os dois.** Dobra o trabalho de cada peça nova.

### Formato do projeto

1. **Malha gerada no cliente e enviada como GLB** ao SCC Builder, como no E2.10. O servidor só vê triângulos: não sabe o que é janela nem o que é porta, não sabe o preço de cada peça, e o arquivo pesa MB. Cada mudança passaria pela moderação.
2. **Projeto paramétrico em JSON.** O projeto guarda apenas medidas e ids de peças e de materiais de um catálogo do servidor. O world calcula a altura, a área construída, os triângulos e o preço sem ver nenhuma malha. Cada cliente remonta o prédio a partir do JSON. O projeto tem poucos KB.

### Peças

1. **Kit comprado** (o próprio FBM ou peças da CGTrader). A licença não deixa pôr no git, nem vender, nem colocar em NFT ([ADR-0015](0015-render-realista-e-biblioteca-3d.md), [ADR-0017](0017-cliente-unity6-urp.md)), e o prédio do jogador vira NFT (`PropertyNFT`, `BuildingNFT`).
2. **Peças próprias, geradas por código em C#**, com texturas CC0 (ambientCG, Poly Haven). É o mesmo jeito dos `Montar*.cs` e dos prédios da cidade. A peça é o próprio código, original e versionado; o número de triângulos é fixo e conhecido.
3. **Peças próprias modeladas no Blender** (originais ou CC0). Ficam mais bonitas, mas custam mais para fazer. Podem substituir as do código depois, peça a peça, sem mudar o formato.

## Decisão

**Editor paramétrico dentro do cliente Unity (opção 1).** O projeto é um **JSON validado e precificado pelo world** (ADR-0002). As peças do **SCC Kit** são próprias, geradas por código, com texturas CC0. O SCC Builder continua sendo o caminho do GLB para quem modela fora do jogo.

### 1. Onde roda

- **No jogo (Unity).** É o mesmo editor na web (build WebGL/WebGPU), no PC e no console. O jogador abre o "modo obra" pelo celular (app Prefeitura ou um app "Obra") estando no próprio lote. A câmera passa a orbitar o lote. O chão mostra a área em que se pode construir (o polígono menos o recuo), verde quando o projeto cabe e vermelha quando não cabe.
- **No Editor do Unity (equipe).** Uma janela `Assets/Editor/MontarProjeto.cs` abre o mesmo JSON. Ela serve para a equipe criar os projetos prontos (presets) e os prédios da cidade, e para exportar (seção 7).
- **SCC Builder (web).** Revisto em 2026-12-14, a pedido do dono do produto: ganha um editor do mesmo JSON (`projeto.html`), com as peças traduzidas do `MontadorProjeto.cs` para Three.js (`src/projeto/montador.js`), os mesmos números e o mesmo world para orçar, guardar e construir. O jogo continua sendo o lugar principal; o Builder serve a quem prefere a tela grande, exporta o GLB e o JSON e abre um JSON salvo. As duas cópias do montador precisam andar juntas: mudança de peça entra nas duas.
  Em 2026-12-15 o editor passou a morar no mesmo ambiente 3D do conversor (`index.html`, modo Projeto: a mesma câmera, as mesmas vistas, o mesmo HUD), e o `projeto.html` só redireciona para lá com o lote e o token.

### 2. Formato: `scc.projeto/v1`

```json
{
  "formato": "scc.projeto/v1",
  "kit": "2026.12.1",
  "planta": { "vaos_largura": 4, "vaos_profundidade": 3, "x": 10.0, "z": 15.0, "rotacao": 0 },
  "andares": 2,
  "estilo": { "parede": "reboco_creme", "moldura": "branco", "cobertura": "telha_ceramica" },
  "terreo": { "tipo": "residencial" },
  "cobertura": { "tipo": "duas_aguas" },
  "fachadas": {
    "frente": [
      { "andar": 0, "vao": 1, "peca": "porta_madeira_1", "material": null },
      { "andar": 0, "vao": 2, "peca": "janela_dupla", "material": "esquadria_preta" },
      { "andar": 0, "vao": 2, "extra": "toldo_lona", "material": "lona_verde" }
    ],
    "fundos": [], "esquerda": [], "direita": []
  }
}
```

- **Posição.** `planta.x` e `planta.z` são o centro da planta, em metros, no mesmo sistema do `lot.polygon`. A `rotacao` é em graus.
- **Módulo fixo.** O vão tem 3 m de largura. O térreo tem 3,5 m de altura (4,5 m no comercial), os outros andares 3 m, e a cobertura até mais 2,5 m. Os controles de largura e profundidade andam de vão em vão; o de andares, de andar em andar. Com o módulo fixo, o servidor sabe a medida exata do prédio, e as peças sempre encaixam.
- **Só a exceção é guardada.** Uma célula que não aparece na lista usa a peça padrão do estilo (parede lisa). Uma casa comum cabe em 1 a 3 KB.
- **Sem texto livre, sem cor livre e sem arquivo** no MVP. Tudo é id do catálogo, e nada precisa de moderação.
- **Catálogo do kit no servidor.** `services/world/src/domain/project-kit.ts` lista, para cada peça: id, tipo de célula em que pode entrar (fachada, térreo, cobertura, extra), zonas permitidas, triângulos, materiais permitidos e custo. O cliente lê o catálogo em `GET /v1/world/building-kit` e não decide preço nenhum. O projeto fixa a versão do kit. Uma versão nova não muda os prédios já feitos.

### 3. Validação e rotas no world

A validação é uma função pura em `services/world/src/domain/projects.ts`, com testes, no mesmo padrão de `buildings.ts`. Ela não usa o `validate-lot.php`: o projeto é um retângulo de medida conhecida, e as contas são simples.

| Checagem | Regra |
|---|---|
| Esquema | Campos e tipos exatos, `kit` conhecido, ids que existem no catálogo, peça na célula certa e permitida na zona, no máximo 16 KB |
| Recuo | Os 4 cantos da planta (posição e rotação, em metros, no sistema do `lot.polygon`) ficam dentro do polígono. Na frente da fachada cabe um jardim de `setback_m` (o recuo da zona). Nos lados e nos fundos, a planta fica a pelo menos 1,5 m de cada divisa (`side_setback_m` do kit, nunca acima do recuo da zona). Revisto em 2026-12-14: com 4 m em volta, a casa de 9 m não cabia no lote comum de 15 m de largura |
| Gabarito | Altura calculada (térreo + andares + cobertura) até `max_height_m` |
| Coeficiente | Área construída (planta × andares) até `far` × área do lote. No MVP, acima disso o projeto era reprovado. Desde a fase 2, passa com `severity: fee` e a obra cobra a outorga em SCITY, como no E2.10 |
| Orçamento de render | Triângulos somados pelo catálogo até o limite da zona (premissa: 60 mil no residencial e no rural; 200 mil no misto e no comercial) |
| Uso do lote | Um uso por lote, como hoje: o projeto ocupa o lugar do imóvel do catálogo ou do prédio GLB |

Rotas propostas:

| Método | Rota | O que faz | Dinheiro |
|---|---|---|---|
| GET | `/v1/world/building-kit` | Catálogo do kit vigente | — |
| PUT | `/v1/world/cities/:code/lots/:id/project/draft` | Salva o rascunho (dono do lote) | nenhum |
| POST | `/v1/world/cities/:code/lots/:id/project/quote` | Valida e devolve as checagens, a medida, os triângulos e o preço da obra | nenhum |
| POST | `/v1/world/cities/:code/lots/:id/project/build` | Valida de novo, cobra e grava a versão `n` como vigente | THALER, chave `project-build:<lote>:v<n>` |
| GET | `/v1/world/cities/:code/lots/:id/project` | Projeto vigente (público) | — |
| GET | `/v1/world/cities/:code/districts/:order/properties` | Já existe; passa a trazer o projeto vigente de cada lote | — |

Tabela nova `lot_project` (lote, versão, JSON, kit, medidas calculadas, preço cobrado, situação, datas), com uma migração. A obra segue o mesmo caminho da construção de imóvel: cobra antes e depois grava; com o ledger fora, fica pendente e o job `properties.settle` termina.

**Casa e projeto.** No MVP, o projeto é **a aparência e o tamanho do imóvel residencial do lote** (T1, T2, T3). A renda, o desgaste, o aluguel e o NFT continuam os do tipo, sem mudar nada no imóvel. Cada tipo ganha um projeto pronto, feito pela equipe com o kit, e esse projeto substitui o modelo `.local/` de licença não confirmada. O jogador parte do projeto pronto e o modifica. Prédios com unidades (E3.11) ficam para a fase 2.

### 4. Custo em THALER e SCITY

- **Obra nova:** área construída × preço por m² da zona + a soma do custo das peças especiais (janelas, portas, toldos, vitrines). A parede lisa não custa à parte.
- **Reforma:** cobra só a diferença positiva entre o projeto novo e o vigente, mais uma taxa fixa de mão de obra. Nada é devolvido.
- **Moeda:** THALER para a obra (`burn/construction`, como o E2.5). SCITY só para a outorga, na fase 2.
- **Premissas** (marcadas `provisional` na API, como as do E2.5): 50 THALER por m² no residencial, porque a Casa T1, de cerca de 80 m², custa 4.000; peças especiais entre 20 e 200 THALER; reforma com taxa de 100 THALER. Os valores definitivos vêm da economia (doc 04).

### 5. Render

- Cada peça é uma malha pequena, gerada por código e guardada em cache por id e versão do kit.
- Ao carregar, o cliente junta as malhas do prédio por material (`Mesh.CombineMeshes`). Com até 8 materiais, o prédio custa até 8 draw calls.
- O LOD1 deixa de fora os extras (toldos, molduras, floreiras). O LOD2 é a caixa com a textura da fachada.
- O colisor é uma caixa por andar mais as portas, e não a malha inteira.
- Para os outros jogadores, o projeto (poucos KB) chega no lugar de um GLB (vários MB): o download por casa cai muito.

### 6. Dia e noite

- Os vidros das janelas e das vitrines se registram no `JanelasNoite.Registrar`, como os dos prédios da cidade. Assim eles acendem à noite pelo `CicloDia`, no jogo e no editor.
- No modo obra, um botão "Dia / Noite" muda a hora vista **só no cliente**: guarda a `hora` do `CicloDia`, fixa 12 h ou 21 h e devolve a hora ao sair. O relógio do jogo no servidor não muda.
- As vitrines e os toldos podem ter luz própria (emissão), que acende junto com as janelas.

### 7. Exportação

| O que | Onde | Como |
|---|---|---|
| Prefab com colisores | Só no Editor do Unity (equipe) | `MontarProjeto.cs` gera o prefab a partir do JSON, com as malhas juntadas, os LODs e os colisores |
| FBX para ajustar no Blender | Só no Editor do Unity | Pacote oficial `com.unity.formats.fbx` (FBX Exporter). A exportação de FBX não roda dentro do jogo |
| GLB do jogador | No jogo (fase 3) | Exportação do glTFast em tempo de execução. O Blender importa GLB. As peças são próprias, então o jogador pode baixar o próprio prédio |
| O projeto em si | Sempre | O JSON. Qualquer cliente remonta o prédio |

O pacote do FBX Exporter é da Unity, gratuito. Instalar o pacote no projeto pede a aprovação do responsável.

### 8. Edição na cena

O modo obra usa o Input System e marca a peça sob o cursor.

| Ação | Mouse e teclado | Controle (console) |
|---|---|---|
| Trocar a forma da peça (janela simples → dupla → vitrine…) | Shift + botão direito | X |
| Trocar o material da peça | Ctrl + botão direito | Y |
| Escolher a peça na lista | Botão esquerdo | A |
| Largura, profundidade e andares | Controles deslizantes no painel | Gatilhos |
| Girar e mover a planta (de 0,5 m em 0,5 m, dentro da área permitida) | Q / E e setas | Analógico direito |
| Desfazer e refazer | Ctrl+Z / Ctrl+Y | Botões de ombro |
| Dia / Noite | N | Select |

O painel mostra o tempo todo as checagens do servidor (recuo, gabarito, coeficiente, triângulos) e o preço, a partir de um `quote` feito ao mudar alguma coisa (com espera de 0,5 s). O cliente pode adiantar as checagens geométricas, mas quem decide é o `quote` e o `build`.

## Fases

### Fase 0: formato e validação no servidor (sem dinheiro)
- Catálogo `kit/2026.12.1.json` com cerca de 25 peças: parede, 3 janelas, 2 portas, vitrine, coluna, toldo, floreira, 2 coberturas e cantos; e 8 materiais.
- `domain/projects.ts` com o esquema, as checagens e o preço, com testes. Rotas `building-kit` e `quote`. O rascunho (`draft`) precisa de tabela e fica para a fase 1.

### Fase 1, o MVP: casa residencial no jogo
- Peças geradas em C# (`Scripts/Obra/KitPecas.cs`) e um montador que transforma o JSON em malha (`MontadorProjeto.cs`).
- Modo obra no lote próprio: controles de largura, profundidade e andares (1 a 3), Shift / Ctrl + botão direito, área permitida no chão, painel com as checagens e o preço, Dia / Noite.
- Rotas `draft` e `build` (esta cobrando THALER), tabela `lot_project`, projetos prontos de T1, T2 e T3. O `ImoveisRua` desenha o projeto vigente de cada casa no lugar do modelo `.local/`.
- Só a zona residencial; sem outorga; sem texto; só para casas do catálogo prontas.

### Fase 2: comércio e prédios
- Térreo comercial: vitrines, entradas, marquises e colunas. Zonas mista e comercial, até o gabarito.
- Outorga em SCITY acima do coeficiente, como no E2.10. O projeto gera as unidades (E3.11) e o voucher do `BuildingNFT`, com o hash do JSON no lugar do hash do GLB.

Decisões do world na fase 2 (2026-12-14):
- **Prédio do projeto.** Nas zonas mista e comercial, o lote sem casa recebe o projeto como prédio. O world grava um `Building` já aprovado, porque as peças são do kit e não há o que moderar. É o mesmo registro do prédio GLB, e por isso as unidades e o voucher funcionam sem mudança. O lote residencial continua pedindo a casa do catálogo.
- **Hash.** O `modelSha256` é o SHA-256 do JSON canônico do projeto, com as chaves em ordem alfabética. O Postgres reordena o `jsonb`, e o texto precisa sair igual em qualquer cliente.
- **Outorga.** A obra cobra primeiro a outorga em SCITY, depois o THALER. A área paga fica no lote para sempre e vale nas reformas seguintes. Se o THALER faltar depois da outorga paga, a obra fica `failed`, mas a outorga não se perde.
- **Unidades travam a planta.** Com unidades vendidas, a reforma muda a aparência, mas não a planta, os andares nem o térreo: a área de cada unidade não muda.
- **Projetos prontos de prédio:** `loja` (misto: 4 × 4 vãos, 3 andares, térreo comercial) e `predio` (comercial: 5 × 4 vãos, 8 andares).

### Fase 3: exportação
- `MontarProjeto.cs` no Editor: prefab com colisores e FBX.
- Botão "Baixar GLB" no jogo.

Feito em 2026-12-14. O FBX usa o FBX Exporter por reflexão: sem o pacote instalado, o projeto compila e a ferramenta diz como instalar. Assim, a instalação continua uma decisão do responsável. Os colisores do prefab são uma caixa por andar e uma no telhado; as das portas ficam para quando houver interior por projeto.

### Fase 4: acabamento
- Peças modeladas no Blender no lugar das peças de código, uma a uma (originais ou CC0).
- Atlas de texturas, miniatura do projeto no site e no SCC Builder, e uma galeria de projetos de outros jogadores para copiar.

Primeiro passo, feito em 2026-12-14: a galeria e a miniatura no SCC Builder. O world lista os projetos vigentes da cidade em `GET .../projects`, sem a conta do dono nem o que ele pagou: o mesmo que a rua já mostra. A miniatura é desenhada no navegador pelas mesmas peças, sem imagem guardada no servidor. Copiar não cobra: vira o projeto em edição, na posição do projeto aberto. Faltam o atlas de texturas, as peças modeladas e a miniatura no site.

Texturas, feito em 2026-12-14: uma textura CC0 de 512 px por material, e não um atlas. As peças repetem a textura por metro (o UV é em metros), o que um atlas não faz sem shader próprio no navegador e no Unity. E a casa já é uma malha por material, então o número de chamadas de desenho não muda. A mesma tabela de texturas está no `kit.js` do editor e no `KitObra.cs` do jogo. Faltam as peças modeladas e a miniatura no site.

Peças realistas, piloto feito em 2026-12-15, a pedido do dono do produto: quatro modelos CC0 do Poly Haven (persiana de janela, porta de enrolar, floreira e luminária) entram só no editor web, como aparência da janela dupla, do portão de garagem e da floreira, mais a luminária ao lado das portas. O catálogo do world, o preço e o jogo não mudam. Levá-los ao jogo pede a versão nova do kit, com os triângulos das peças, e o mesmo modelo no `KitObra.cs`.

### Casa montada por peças (2026-12-25)

O modo Casas do SCC Builder ganhou a compra. É um segundo kit (`casa-modular-1`, documento `scc.casa/v1`) na mesma tabela `lot_project`, com um imóvel do tipo `modular` no lote: a casa ganha regularização, água, energia, conservação e aluguel sem código novo e sem migração. O lote abre no editor com as divisas e o recuo; as cercas da divisa guardam o ângulo e o comprimento, porque o lote quase nunca segue a grade. As peças são código próprio com texturas CC0: nada do pacote comprado para o jogo passa pelo editor.

## Consequências

- **Fica mais fácil.** O jogador constrói sem saber modelar. O servidor sabe o que tem em cada prédio e o preço de cada peça, sem moderação, sem GLB e sem o SCC Builder no caminho. A casa deixa de depender do modelo `.local/` de licença não confirmada, e o download das casas dos outros jogadores cai de MB para KB.
- **Fica mais difícil.** O catálogo do kit vira contrato entre o world e o cliente. Uma peça não pode mudar de medida nem de triângulos sem uma versão nova do kit, e o cliente precisa manter as versões antigas para desenhar os prédios antigos.
- **Dinheiro e banco.** A fase 1 cria a tabela `lot_project` e uma cobrança nova em THALER. As duas pedem a aprovação do responsável antes de serem implementadas.
- **Sem conteúdo de terceiros no git.** As peças são código próprio. As texturas são CC0, com a fonte anotada num `LICENCAS.md` do kit. Nada do FBM ou da CGTrader entra no kit.
- **Decisões em aberto:**
  - os preços (seção 4);
  - o módulo de 3 m;
  - se a reforma tem prazo de obra (24 h, como o imóvel) ou é imediata;
  - se o projeto do jogador pode ser vendido como modelo para outros jogadores (mercado de projetos).
