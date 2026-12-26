# client-unity

Cliente do jogo em **Unity 6 LTS** com **URP**, para **web, PC e console** ([ADR-0017](../docs/adr/0017-cliente-unity6-urp.md)).

- Caminho de desenvolvimento: [docs/desenvolvimento/trilha-client-unity.md](../docs/desenvolvimento/trilha-client-unity.md)
- Especificação: [docs/05](../docs/05-arquitetura-tecnica.md#3-cliente--unity-webgl) · [docs/08](../docs/08-metaverso-webgl.md)

**Projeto:** [`SmartChainCity/`](SmartChainCity/), criado em 2026-11-29 com o Unity CLI:
- Unity **6000.3.29f1** (6.3 LTS), com os módulos Web e Windows (IL2CPP);
- template URP 3D (`com.unity.template.urp-blank` 17.0.14), sem ligação com a Unity Cloud (o backend é o nosso);
- pacotes do template e mais Pipeline (`com.unity.pipeline` 1.0.1, que deixa um agente operar o Editor pela linha de comando) e Cinemachine 3.1.8;
- perfis de qualidade `PC` (em uso) e `Mobile` (para a web).

Base visual da cena `Assets/Scenes/SampleScene.unity`: volume global com tone mapping ACES, bloom 0,7 com limiar 0,9 e vinheta 0,2; luz direcional com sombra suave; espaço de cor Linear.

Abrir: no Unity Hub, "Add project from disk" com a pasta `client-unity/SmartChainCity`, ou `unity open client-unity/SmartChainCity`.

## Quarteirão de teste (`Assets/Scenes/Quarteirao.unity`)

A primeira cena jogável é um quarteirão de Pittsburg, com 160 m de raio em volta do cruzamento de (-241,6; 4462,6).

**Para rodar:**
1. Gere os dados do quarteirão. Eles vêm de `.local/` e ficam fora do git:
   ```bash
   node tools/scc-builder/bin/unity-block.js .local/cidades/pittsburg client-unity/SmartChainCity/Assets/StreamingAssets/Quarteirao/quarteirao.json
   ```
2. Abra a cena `Quarteirao` e dê Play. O menu **SmartChainCity → Montar cena do Quarteirão** refaz a cena do zero.

**O que tem** (scripts em `Assets/Scripts/Quarteirao/`):
- `Quarteirao.cs`:
  - o chão da calçada, as ruas do modelo da cidade (2 cm acima do chão) e a linha amarela de cada trecho do grafo;
  - os 52 lotes com gramado e um prédio simples em cada um (o lote encolhido para 62%, com a altura pela zona);
  - a **Casa T1**, um GLB carregado pelo glTFast em tempo de execução, 30% maior e de frente para a rua. A casa vem de `.local/imoveis/house-t1/house-t1-unity.glb`, uma cópia com as texturas em JPEG e PNG, porque o glTFast não lê WebP. Sem o arquivo, o lote fica só com o gramado.
- `Jogador.cs`: o avatar CC0 da Universal Animation Library (`StreamingAssets/Avatar`), carregado pelo glTFast com as animações em modo legado. Anda com WASD ou as setas, corre com Shift e pula com Espaço, a 1,5 m/s andando e 4,2 m/s correndo, como no street view web.
- `CameraTerceira.cs`: câmera atrás e acima do avatar. O botão direito gira e a roda aproxima; a câmera para antes de uma parede.
- `CarroLoop.cs`: um carro de peças simples, de 4,4 × 1,8 m, que vai e volta pelo trecho mais comprido do grafo, na faixa da direita, a 36 km/h.
- `CicloDia.cs`: o sol gira com a hora, com 1 h de jogo a cada 10 s (em Pittsburg, o `TempoDoDia.cs` troca a velocidade). À noite fica a luz da lua; N acelera o tempo.
- `Hud.cs`: a hora e os comandos, em uGUI.

**Pacotes adicionados:** glTFast (`com.unity.cloud.gltfast` 6.21.0) e o meshopt (`com.unity.meshopt.decompress` 0.3.0-exp.1, experimental), porque os GLB do projeto usam `EXT_meshopt_compression`.

**Testado no Editor** em 2026-11-29, em Play mode, com o estado lido por `script eval` e a imagem pelo `capture game_view`:
- os frames avançaram;
- o quarteirão montou 107 peças, e a casa carregou com as texturas;
- o avatar ficou no chão, com o modelo e o clipe `Idle_Loop`;
- o carro andou 944 m na faixa da direita;
- a hora correu de 11 h a 16 h 50, com a luz baixa no fim da tarde;
- o console ficou sem erros e sem avisos.

O andar pelo teclado não foi testado pelo agente (as teclas são do usuário).

**Próximos passos:** modelos realistas no lugar das peças simples (CGTrader, ADR-0017), a calçada com a guia, os interiores e a ligação com os serviços (`world`, `game-core`).

## Pittsburg inteira (`Assets/Scenes/Pittsburg.unity`)

A mesma cidade do mapa web (`docs/proposta-cidade-realista/pittsburg.html`), com os mesmos dados e controles. A cena é a primeira do build; o Quarteirão continua na lista.

**Para rodar:**
1. Gere a cidade com o `tools/scc-builder` (ver o README dele). Os dados ficam em `.local/cidades/pittsburg`, fora do git, e o Unity lê de lá direto. Num build, os mesmos arquivos vão em `StreamingAssets/Pittsburg/`.
2. Abra a cena `Pittsburg` e dê Play. O menu **SmartChainCity → Montar cena de Pittsburg** refaz a cena e os materiais do zero.

**O que vem do mapa web** (scripts em `Assets/Scripts/Cidade/`):
- `CidadePittsburg.cs` carrega:
  - o `cidade.glb` pelo glTFast, com as camadas `ground`, `land`, `water`, `rail` e `roads`;
  - os 152.892 lotes do `lotes.bin`, em linhas com a cor do lote. Os lotes à venda e os da Prefeitura ganham preenchimento a 35%, com as cores da web: verde à venda, cinza em bairro fechado, amarelo da Prefeitura e a cor da zona quando ocupado;
  - as 2.274 rotatórias (anel de asfalto, ilha com grama e 3 coqueiros);
  - o **Centro Administrativo**, com os 3 LODs num `LODGroup`, no centro e no ângulo do `civico.json`. A fachada troca os materiais do modelo pelo nome:
    - vidro ("vidro", "glass"): azul espelhado (metálico e liso), com uma sonda de reflexo renderizada uma vez, para refletir o céu e a cidade em volta;
    - concreto e paredes ("concreto", "walls", "default", "paint"): branco texturizado. A textura de concreto (grão, manchas e juntas, sem emenda) é gerada no código, e a UV sai da projeção da face, porque o modelo não tem UV;
    - alumínio ("alu…"): caixilho grafite.

    Os materiais (`PrefeituraConcreto`, `PrefeituraVidro`, `PrefeituraAluminio`) são assets da cena, criados pelo `MontarPittsburg`.
- `CameraMapa.cs` repete os controles do mapa: arrastar gira, o botão direito move, a roda aproxima, e a câmera desliza até parar. A câmera começa no mesmo enquadramento da web.
- `HudCidade.cs` tem:
  - a barra do topo com a logo da Smart Chain City (`Assets/Resources/Marca/logo-scc.png`, a mesma `logo-3d` do site), a cidade e o resumo; no street view, a logo também abre a barra;
  - o painel **Camadas** (Ruas, Água, Uso do solo, Ferrovias, Terreno e Lotes) e o **Ir ao Centro Administrativo**;
  - a **ficha do lote** ao clicar (situação, bairro, zona, área, gabarito, coeficiente, recuo, área construível e preço), com o lote contornado em branco. A situação e o preço vêm do world na hora, e o lote à venda tem o botão de comprar (veja "A compra de lote", abaixo).
- `StreetViewCidade.cs`: como no mapa web, arraste o **boneco** (o quadrado branco no canto de baixo) até a rua onde quer entrar. Solto fora do asfalto, ele vai para a rua mais perto (até 25 pixels da tela convertidos em metros, nunca menos de 40 m: com o mapa longe, um pixel vale vários metros). Um clique no boneco, sem arrastar, liga o modo antigo (clicar numa rua). **Voltar ao mapa** (ou Esc) devolve o mapa.
  - Os controles são os da web: WASD ou as setas, Shift corre, Espaço pula, o clique no chão anda até o ponto, arrastar gira a câmera e a roda aproxima.
  - O avatar é o `Jogador.cs` do Quarteirão (1,5 m/s andando e 4,2 m/s correndo), que agora também anda até um ponto clicado.
- **A rua em volta do avatar** (`RuaViva.cs`, `Calcada.cs` e `RuasIndice.cs`): a calçada com o meio-fio de 15 cm, a guia de concreto e a sarjeta, as faixas de pedestre, os postes e as árvores. Tudo num raio de 90 m (a web usa 40 m), refeito a cada 30 m numa thread de fundo. O raio maior dá profundidade: a calçada, as árvores e os postes vão até onde a vista alcança na rua.
  - O `Calcada.cs` é o porte para C# das funções puras da web, com os mesmos números: `buildSidewalkGrid` e `sidewalkMesh` do `streetview.js`, `findCrosswalks` do `faixas.js`, e `placeFurniture` e `cellHash` do `mobiliario.js`. Elas rodam nas coordenadas do Three.js; o desenho troca o sinal do x e inverte a ordem dos triângulos.
  - **"É rua?"** vem do `RuasIndice.cs`: os triângulos da camada `roads` numa grade de 8 m, mais o anel das rotatórias. A camada `roads` já tem as curvas e as esquinas arredondadas do `city-streets-lots.js`. A ilha das rotatórias e a base do Centro Administrativo não viram calçada.
  - A calçada tem colisor: o avatar sobe o meio-fio.
  - **Postes de LED** (`PostesLed.cs`): coluna cônica de aço galvanizado de 8 m, com a base e o flange, braço curvo de 2 m e a luminária chata de LED (75 x 32 cm) com o painel de LEDs embaixo, em branco neutro (4000 K). À noite o painel acende, o chão embaixo de cada poste recebe a mancha de luz (`PocaDeLuz.shader`, 22 x 15 m, alongada ao longo da rua) e os 6 postes mais perto do avatar ganham uma luz de verdade (spot), que ilumina o avatar, os carros e as árvores.
- **Sinalização** (`Sinalizacao.cs`), no padrão americano (MUTCD), como na Pittsburg real. Sai do grafo das ruas, num raio de 160 m em volta do avatar, refeita a cada 40 m:
  - **Pintura:** a linha dupla amarela no meio das ruas de mão dupla, as linhas brancas contínuas das bordas (a 45 cm do meio-fio), o tracejado branco entre as faixas das avenidas (3 m a cada 12 m) e a linha de parada antes da faixa de pedestre, na metade da rua de quem chega. O asfalto das ruas é escuro, no tom do anel das rotatórias (`CidadePittsburg.CorAsfalto`); o cinza claro do `cidade.glb` parecia concreto e escondia a pintura.
  - **Cruzamento de ruas comuns:** PARE (STOP de 75 cm, com a plaqueta ALL-WAY) em todas as chegadas.
  - **Cruzamento com avenida (14 m ou mais):** semáforo de braço em cada chegada, com um grupo focal sobre a faixa e outro no poste. Os dois eixos se alternam num ciclo de 60 s: 26 s de verde e 4 s de amarelo para cada um.
  - **Placa de velocidade:** SPEED LIMIT 25 nas ruas e 35 nas avenidas, 25 m depois de cada cruzamento.
  - Os postes, as placas e os semáforos são modelados no código, nas medidas do MUTCD, com o texto num TextMesh. O pé do poste fica 60 cm depois da guia de verdade (o índice das ruas), não da largura do grafo.
  - Os carros do trânsito obedecem (ver "Trânsito e o carro do jogador").
- **Céu e tempo** (`CeuCidade.cs` e `Ceu.shader`): no street view, o céu é procedural, com o degradê da hora (o poente alaranjado), o sol com o halo, as nuvens passando com o vento, a lua e o céu estrelado com a Via Láctea. Na barra, à esquerda do tempo do dia, o tempo: automático (muda a cada 3 a 8 horas de jogo: 50% sol, 30% nublado e 20% chuva), ensolarado, nublado ou chuvoso. As trocas são suaves.
  - **Nublado:** o céu fica cinza, o sol perde força e as sombras ficam fracas. **Chuvoso:** céu fechado e escuro, névoa de 300 m a 4 km e chuva de até 2.500 gotas por segundo em volta da câmera (`Chuva.shader`).
  - **Lua:** começa na fase real de hoje e anda uma fase a cada dia de jogo (o mês tem 29,53 dias). A parte iluminada segue a fase (crescente pela direita) e a luz da lua vai de 20% (nova) a 100% (cheia). O seletor do tempo mostra a fase e quanto dela está iluminada.
  - Fora do street view, a câmera e a névoa voltam ao fundo liso do mapa.
- **Tempo do dia** (`TempoDoDia.cs`): na barra do street view, ao lado do botão Celular, a duração de um dia inteiro no jogo: 24 h em 5 min, em 30 min, em 1 h ou o tempo real (24 h em 24 h, com o sol na hora do aparelho). A escolha fica guardada no aparelho.
- O pós-processamento é só o da web: ACES com exposição de 0,85 (`PerfilDaWeb.asset`). O bloom da cena base saiu, porque estourava as cores claras.
- `Art/Shaders/CorDoVertice.shader` desenha as linhas e o preenchimento dos lotes com a cor de cada vértice, sem luz, como o `vertexColors` do Three.js.

**PREMISSAS:**
- **Eixos:** o glTFast troca o sinal do x (o glTF tem mão direita, o Unity tem mão esquerda). Por isso o ponto (x, z) dos JSON e do `lotes.bin` vai para (-x, z), e o giro do Centro Administrativo passa de -ângulo para +ângulo.
- **Alturas:** ruas a 1,25 m e lotes a 3 m, como na web.
- **Faces:** a malha das camadas tem triângulos virados para baixo (a web desenha os dois lados). Ao carregar, cada um é virado para cima.
- **Luz:** ACES sem bloom, luz ambiente do céu e do chão, e névoa de 9 a 42 km na cor do fundo da web.

**Testado no Editor** em 2026-11-30, em Play mode, com o estado lido por `script run` e as imagens pelo `capture game_view`:
- a cidade montou em ~4 s: 5 camadas, 152.892 lotes, 2.274 rotatórias e o Centro Administrativo com 3 LODs em (244,5; 3; 5.179,6);
- **Ir ao Centro Administrativo** voou até o prédio e abriu a ficha dele (10 lotes unidos, 86 × 89 m, 272 m);
- o lote PIT-090421 foi achado pelo ponto e abriu a ficha: bairro 3 de 244, 2ª fase, 336 m² e 262 SCITY;
- no street view, no cruzamento de (-226; 4.969) da web, o avatar andou até um ponto a 15 m a 1,5 m/s com o clipe `Walk_Loop`, parou nele e voltou ao `Idle_Loop`, a 80–90 quadros por segundo;
- **Voltar ao mapa** devolveu a câmera do mapa a 400 m;
- o console ficou sem erros.

**A rua no street view**, testada em 2026-11-30 no cruzamento de (-226; 4.969):
- o índice das ruas ficou pronto em 1,8 s, com 1.719.884 triângulos;
- em volta do avatar saíram 2.958 células de calçada (12.736 triângulos), 3 faixas, 13 postes e 31 árvores. A montagem levou 39 ms numa thread de fundo, e a cena ficou em ~100 quadros por segundo;
- o avatar subiu o meio-fio até a calçada (y = 1,38 m). Depois de 36 m andados, a rua foi refeita em 20 ms;
- as guias ficaram retas e as esquinas, em curva, como na web;
- o console ficou sem erros.

O teclado e o mouse não foram testados pelo agente: as teclas e os cliques são do usuário. O agente chamou os mesmos métodos que eles chamam.

### No navegador (build Web)

O menu **SmartChainCity → Build Web de Pittsburg** (`Assets/Editor/BuildWeb.cs`) gera o WebGL em `.local/unity-web/pittsburg` (fora do git). Com o servidor estático do repositório (porta 8081), abre em `http://localhost:8081/.local/unity-web/pittsburg/`.

- **Dados:** a cidade, os lotes, as rotatórias, o Centro Administrativo e a planta das rotatórias são copiados para `StreamingAssets` do build. O jogo baixa tudo por `UnityWebRequest`, o mesmo caminho do Editor e do PC.
- **Sem threads** (o WebGL não tem): o que roda numa thread de fundo no Editor roda no quadro (`CidadePittsburg.Rodar`). No navegador, o índice das ruas levou 0,5 s, e a rua do street view, algumas dezenas de ms.
- **Configuração do build:**
  - sem compressão (abre em qualquer servidor estático);
  - até 4 GB de memória;
  - corte de código mínimo, porque o `JsonUtility` lê por reflexão;
  - os shaders do glTFast em "Always Included Shaders";
  - o jogo ocupa a janela inteira.
- **Pós-processamento:** o perfil da cena zera o bloom e a vinheta do perfil base do URP. No build Web (qualidade Mobile), o bloom virava manchas brancas.
- O primeiro build leva ~15 min; os seguintes, poucos minutos. Num deles, o compilador (clang) caiu com a exceção 0xC0000096 num arquivo; na segunda tentativa, passou.

**Testado no navegador** em 2026-11-30 (painel do app, WebGL 2): a cidade montou em 2 s, com as 5 camadas, os 152.892 lotes, as 2.274 rotatórias e o Centro Administrativo. O "Ir ao Centro Administrativo" voou até o prédio. Os 3 avisos de "shader not supported" são shaders de depuração do URP que o WebGL não usa.

**Clique e painel:** o mapa pergunta ao HUD "o mouse está num painel?" com a posição do próprio clique. Antes, valia a posição do quadro anterior: um clique que chegava junto com o movimento passava pelo painel e chegava ao mapa (e o "Ir ao Centro Administrativo" desmarcava o lote).

### Planta das rotatórias

A Monstera deliciosa (comprada, em `Assets/_ThirdParty/CGTrader/Vegetacao/MonsteraDeliciosa`, fora do git) entra no lugar dos coqueiros das ilhas, aqui e na web.

1. Coloque o FBX e a pasta `maps` nessa pasta. O menu **SmartChainCity → Exportar Monstera das rotatórias** (`Assets/Editor/Exportacao/ExportarMonstera.cs`) faz o seguinte:
   - liga as texturas: a cor da folha com a máscara no alfa, em 1024 px;
   - põe os materiais com recorte e os dois lados;
   - deixa a planta com 3,2 m (o FBX vem com 21 m);
   - grava `.local/modelos/monstera/monstera-full.glb`.
2. No `tools/scc-builder`:
   ```bash
   node bin/convert.js -i ../../.local/modelos/monstera/monstera-full.glb -o ../../.local/modelos/monstera/monstera.glb --preset scc
   node bin/model-alpha-mask.js ../../.local/modelos/monstera/monstera.glb ../../.local/modelos/monstera/monstera-lod1.glb ../../.local/modelos/monstera/monstera-lod2.glb
   ```

O `CidadePittsburg.cs` carrega o `monstera.glb` e desenha as 40 plantas mais perto da câmera, a até 250 m, com `Graphics.RenderMeshInstanced`. Os pontos e o sorteio são os do `rotatorias.js` (o `palmsOf`): 5.071 lugares, o mesmo número da web. Sem o arquivo, ficam os coqueiros.

### Árvore da calçada

As árvores do street view são o plátano comprado (SpeedTree 8, em `Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2`, fora do git), aqui e na web, nos mesmos pontos do `placeFurniture`.

- **No Unity:** o `RuaViva.cs` põe o próprio `Plane_Tree_Green_New.st`, com 3 LODs (14.575, 8.230 e 4.104 triângulos), o shader SpeedTree8 do URP e as sombras das folhas.
- **Vento:** o `CeuCidade.cs` cria a `WindZone` que balança os plátanos da rua, do parque e do campo. A direção é a mesma das folhas dos jardins (`FolhagemVento.shader`), e a força cresce com a chuva. Os coqueiros do parque usam a palma e o shader dos jardins, com o mesmo vento. As árvores low-poly (sem os modelos comprados) ficam paradas.
- **Cor:** o modelo vem com o brilho das folhas no máximo, e elas refletiam o céu (azuladas). O `Assets/Editor/AcertarPlatanos.cs` acerta o brilho e o tom na importação, sem mexer nos arquivos comprados.
  - O modelo vem com 18,8 m; na calçada, a árvore fica com 10 m vezes a escala sorteada (0,85 a 1,2).
  - As árvores são reaproveitadas a cada montagem da rua. O `MontarPittsburg.cs` liga o modelo quando ele está no projeto; sem ele, ficam as árvores procedurais.
- **Na web:** o menu **SmartChainCity → Exportar árvore da calçada** (`Assets/Editor/Exportacao/ExportarArvore.cs`) faz o seguinte:
  - exporta o LOD 1 (8.230 triângulos);
  - troca os materiais por URP/Lit (folha com o alfa da própria textura, casca), com as texturas em 1024 px;
  - deixa a árvore com 10 m e grava `.local/modelos/arvore/arvore-full.glb`.

  Depois, no `tools/scc-builder`:
  ```bash
  node bin/convert.js -i ../../.local/modelos/arvore/arvore-full.glb -o ../../.local/modelos/arvore/arvore.glb --preset scc
  node bin/model-alpha-mask.js ../../.local/modelos/arvore/arvore.glb
  ```
  O `mobiliario.js` usa o `arvore.glb` (3,1 MB) no lugar do tronco e da copa procedurais (`setTreeModel`); `?arvore=0` volta às procedurais.

**Testado** em 2026-11-30 no cruzamento de (-232; 4.958):
- **Na web:** 35 plátanos em volta do avatar, a 60 quadros por segundo, com 3,6 milhões de triângulos na tela.
- **No Editor do Unity:** 33 plátanos SpeedTree. A medida de quadros no Editor caiu de 44 para 22 com as árvores.
  - A queda não vem dos triângulos: o LOD 2 dá 24.
  - Não vem do shader: o URP/Lit simples dá 24.
  - Não vem das sombras: sem elas, dá 22.
  - O Editor em segundo plano também derruba a medida. A medida que vale é a do build Web, no navegador.

### Jogo, chat do bairro e mercado (etapa 1 dos serviços)

Nativo em C#, para servir à web, ao PC e ao console. Os scripts ficam em `Assets/Scripts/Servicos/`, e o HUD em `HudCidade.cs`.

- **Cortinas Jogo e Camadas** (como o `cortinas.js`): painéis colados na borda esquerda, um aberto por vez. As abas ficam em pé, na borda da tela ou da cortina aberta, com o ícone e o nome; a aba ou o – fecha.
- **Visual do HUD** (como o mapa web): painéis, cartões, botões e campos com cantos arredondados; o Mercado é uma pílula branca com o carrinho.
- **Jogo** (`Sessao.cs`, o login do `servidor.js`):
  - **Login:** entra com um código de 6 dígitos mandado por e-mail; na máquina local, o código sai no log do gateway. O captcha do gateway (ALTCHA, SHA-256) é resolvido aqui, como na web.
  - **Painel:** logado, mostra o e-mail, a profissão e a raridade do avatar (game-core), os saldos THALER e SCITY (economy) e as barras dos atributos.
  - **Avatar de teste** (só na máquina local, como o mapa web): "Entrar com carteira de teste" entra sem e-mail, pelo login por carteira (SIWE) com uma chave de teste:
    - no navegador, a ponte (`SccPonte.jslib`) assina com a mesma chave do mapa web (`scc-carteira-de-teste` no `localStorage`), então os dois entram com a mesma conta;
    - no Editor, um processo Node assina com o viem do repositório (a chave fica no `PlayerPrefs` e vai ao Node por variável de ambiente).

    Logado, os botões "Pegar avatar de teste" e "+1.000 SCITY de teste" completam o jogador para testar o jogo.
  - **Token:** fica no aparelho (`PlayerPrefs`) até vencer.
- **Chat do bairro** (`ChatBairro.cs`, o chat do `multiplayer.js`), dentro das Camadas, abaixo da descrição:
  - **Cliente:** um cliente mínimo do protocolo do Colyseus 0.18, sem o SDK. Faz o `matchmake/joinOrCreate/district` com o token, abre o WebSocket com `sessionId` e `_authToken`, confirma o `JOIN_ROOM` e troca `chat` em MessagePack (`MsgPack.cs`).
  - **Sala:** é a do bairro do lote para onde a câmera olha, ou do mais perto até 40 m; troca de sala ao mudar de bairro.
  - **Mensagens:** as suas ficam em verde; chegam também os avisos da Prefeitura (`event`) e as recusas da moderação (`chat_error`).
- **Outros jogadores** (`OutrosJogadores.cs`, o `multiplayer.js`), na mesma sala do chat:
  - **Presença:** a cada 200 ms o cliente manda `move` quando mudou (ou a cada 2 s): o alvo da câmera no mapa, o avatar na rua (com a velocidade e o carro estacionado) ou o carro que dirige. E pergunta `peers`: o realtime responde com os outros da sala numa mensagem só, sem precisar decodificar o estado do Colyseus.
  - **No mapa:** um alfinete azul com o nome, do tamanho certo para a distância da câmera.
  - **Na rua:** quem anda vira o avatar (parado, andando ou correndo pela velocidade); quem dirige vira o carro do modelo dele, com o nome em cima; o carro estacionado fica onde o dono deixou. Só aparecem os que estão a até 400 m. O movimento é suavizado até a última posição.
  - O avatar feminino ainda não está nos StreamingAssets: todos usam o masculino.
  - **WebSocket** (`SocketWeb.cs`): o `ClientWebSocket` do .NET no Editor e no PC; no navegador, o do próprio navegador, pela ponte `Plugins/WebGL/SccPonte.jslib`.
- **Mercado** (`Leilao.cs`, o `mercado.js`), no botão "Mercado":
  - **Listas:** as abas Leilões e À venda, lidas do chain-indexer, com o lance mínimo já preenchido e o "Ver no mapa".
  - **Ações:** comprar, cancelar a venda, dar lance, encerrar e cancelar o leilão, pela carteira (veja "As ações do Mercado").
- **Endereços:** os mesmos do mapa web (gateway 8000, economy 8010, game-core 8020, world 8030, indexer 8040, realtime 8050). No navegador, `?gateway=`, `?indexer=`... trocam cada um (`Api.cs`).

**Testado no Editor** em 2026-11-30, contra os serviços locais:
- o captcha foi resolvido e o código pedido; o login com o código do log do gateway funcionou;
- o avatar de teste saiu (Tosador, common), e o SCITY de teste somou 1.000;
- a sessão continuou depois de reiniciar o Play mode;
- o chat entrou no bairro 1, mandou "Olá do Unity!" e recebeu a própria mensagem de volta do servidor;
- o Mercado leu um leilão e uma venda de um indexer de teste, no formato do chain-indexer: "Lote PIT-090501, a partir de 120,00 SCITY, 0 lances, termina em 26 h".

O chain-indexer de verdade não estava rodando: ele precisa da chain local (anvil) com os contratos.

### Celular (etapa 2)

O celular do street view (`Celular.cs`), como o `celular.js`.

- **Abrir e fechar:** abre no botão "Celular" da barra ou na tecla C. O Esc fecha o celular antes de sair da rua; a barra de início volta ao início (num app) ou fecha (no início).
- **Na mão, em primeira pessoa (tecla X, `CelularNaMao.cs`):** a pé ou dirigindo, a câmera vai para os olhos do avatar e a mão direita segura o mesmo celular, com os mesmos apps.
  - **Comandos:** as setas escolhem o botão (contorno claro), **Selecionar** (Enter) toca nele e **Voltar** (Esc ou Backspace) dá um passo atrás; no início, guarda o celular. Os dois aparecem no canto de baixo e também aceitam clique; o mouse continua valendo na tela. Num campo de texto, as letras são do campo, e Enter ou Esc só o largam.
  - **Trocar de modo:** com o celular na mão, C passa para o celular comum; com o comum aberto, X o põe na mão. X de novo guarda.
  - **Andar e dirigir:** W A S D continuam valendo; as setas são do celular. Ao volante, a mão esquerda fica nele.
  - **A mão** é a do próprio avatar (cópia em tempo de execução do modelo CC0), com os dedos fechados por código; não há modelo novo.
  - **Onde não vale:** dentro de casa, no modo obra, embarcando e no ônibus, X abre o celular comum.
  - **Botões dos apps:** use `Toque()`, `Campo()` e `Rolar()` no lugar de `GUI.Button`, `GUI.TextField` e `GUI.BeginScrollView`; é por eles que as setas acham cada botão.
- **Visual (estilo iPhone recente, `VisualCelular.cs`):** todas as texturas são geradas no código, por funções de distância com borda suave (sem imagem nem marca de terceiros).
  - **Aparelho:** proporção 19,5:9, a moldura escura do celular.js com cantos bem redondos (a tela também é arredondada), Dynamic Island, barra de status com a hora local do jogador (no navegador, pelo fuso do próprio navegador; o ciclo do jogo corre mais rápido e não aparece no relógio), sinal, Wi-Fi e bateria, e a barra de início.
  - **Início** (o modelo do `celular.js`): o papel de parede do mapa web (laranja, roxo e azul), o widget de vidro com a data por extenso, a hora e o tempo, Carteira, Status, Carro, EWgo, Cidade e Loja na grade, a dica "C abre e fecha · Esc volta" e o dock com Conversas e Mapas.
  - **Ícones** (os mesmos do `celular.js`): squircle de 192 px com o gradiente de 160° de cada app e o símbolo branco do SVG do mapa web, convertido para funções de distância (a mesma figura nos dois clientes). As texturas têm mipmaps com filtro trilinear; sem eles, a redução para uns 45 px na tela granulava os ícones.
    - Carteira (verde): a carteira de traço com o cartão.
    - Status (rosa): o coração cheio.
    - Carro (laranja): o carro de traço.
    - Cidade (azul-esverdeado): os prédios de traço.
    - Conversas (verde): o balão cheio com o fone.
    - Mapas (azul): o pino cheio.
    - Loja (amarelo, só no Unity): a cesta no mesmo traço.
    - EWgo: a logo de verdade (`Resources/Marca/ewgo-logo.png`, do site ewgo.com.br) sobre o fundo escuro do app.

    As Conversas imitam o ícone de um mensageiro verde (balão com fone), com o mesmo desenho do mapa web, sem usar o logotipo real.
  - **Apps:** modo escuro do iOS, com "‹ Início" em azul, título grande, cartões arredondados (estilos 9-slice) e botões azuis.
  - **Conversas:** cores de mensageiro, com fundo escuro, fotos redondas e não lidas em verde. Os seus balões ficam em verde-escuro; os dos outros, em cinza-azulado com o nome colorido. A hora fica dentro do balão, e os avisos aparecem numa pílula central.
- **Carteira:** THALER e SCITY do economy (atualiza ao abrir).
- **Status:** a profissão, a raridade, a hora e as barras dos atributos.
- **Cidade:** volta ao mapa visto de cima.
- **Conversas:** o grupo do bairro (o chat do `ChatBairro.cs`) e os avisos da Prefeitura, com a última mensagem, a hora e as não lidas. Na conversa, os balões (os seus à direita) e o campo em pílula com o botão redondo de enviar.
- **Mapas:**
  - **Lugares:** "Para onde?", com busca, mostra os lugares do mapa web, nas mesmas coordenadas (`Lugares.cs`): a Loja do jogo, a Farmácia, o Mercado da Prefeitura, o trabalho do setor da profissão e a Praça da Prefeitura.
  - **Navegação:** com o destino, a faixa verde ("Vire à esquerda"), a seta girada para o destino, os minutos e a distância a pé, um marcador azul de 30 m no lugar e o "Ir andando" (o avatar vai em linha reta).
- **Carro:** os carros da conta e o "Chamar meu carro" (ver "Trânsito e o carro do jogador"). **EWgo:** a logo do site ewgo.com.br, "por EventosWeb" com a marca da EventosWeb (`Resources/Marca/ewgo-icone.png`) e o aviso de que as corridas chegam depois.
- **Loja:** a vitrine dos apps internos que vêm depois: o destaque "Minigames que dão prêmios" e as categorias Música, Vídeos e Minigames, todas "em breve".
- **Teclado:** com um campo de texto aberto (chat, busca), o avatar não anda nem pula com as teclas.

Os prédios das lojas, do mercado e do trabalho ainda não estão no Unity: o GPS leva até o ponto da frente deles.

### Grafo das ruas e a rota do GPS (etapa 3)

- **Grafo** (`GrafoRuas.cs`): lê o grafo da cidade inteira (`ruas-grafo.bin`, do `tools/scc-builder/bin/city-road-graph.js`), por download, como os outros dados. Leva 0,5 s no Editor e também vai no build Web.
- **Rota:** sai do ponto da rua mais perto da saída e chega ao mais perto do destino (projeção no trecho, até 400 m). O caminho é o A* com a distância em linha reta como estimativa.
- **No celular:**
  - **Instrução:** o Mapas mostra a próxima manobra como o `nextTurn` da web ("Em 80 m, vire à direita"), com a curva de mais de 30° na rota.
  - **Linha e seta:** os metros e os minutos pelas ruas, a seta para o próximo ponto da rota e a linha azul na rua, do avatar ao destino.
  - **Fora da rota:** a mais de 25 m dela, a rota é refeita (no máximo a cada 2 s).
  - **Ir andando:** o avatar segue a rota ponto a ponto.
  - **Sem caminho:** sem caminho pelas ruas (ou com o grafo ainda carregando), volta a seta em linha reta.
- **Árvores:** o colisor do SpeedTree (a copa inteira) prendia a câmera do street view. Ficou só um cilindro no tronco.

**Testado no Editor** em 2026-11-30, a partir de (-1.395; 4.850):
- **Até o Mercado da Prefeitura:** 20 m de rota. O "Ir andando" levou o avatar até lá.
- **Até a Praça da Prefeitura:** 3.437 m pelas ruas, contra 1.197 m em linha reta. Desenhada sobre o grafo, a rota segue as ruas: os loteamentos dali só se ligam pela avenida.
- **Ao andar:** a linha azul aparece na rua, o avatar seguiu a rota, e o console ficou sem erros.

**Testado no Editor** em 2026-11-30, no street view perto do Mercado da Prefeitura, (-1.395; 4.850):
- o início, a Carteira (THALER 0,00 e SCITY 1.000,00 do servidor) e a conversa do bairro 6;
- o Mapas com os 5 lugares e a navegação até "Trabalho: Clínica Pet" ("Vire à esquerda", 100 m, 2 min);
- o console ficou sem erros.

### Trânsito e o carro do jogador (etapa 4)

- **Faixas** (`Vias.cs`, porte do `vias.js`):
  - duas faixas por trecho do grafo, à direita de quem anda, a 1/4 da largura (mínimo de 1,6 m);
  - param antes do cruzamento (0,6 vez a rua mais larga), e a curva pelo cruzamento é uma Bézier quadrática;
  - a saída é sorteada (reto pesa 3, virar pesa 1), e a volta só acontece no fim de rua. No fim de rua com rotatória, a faixa para na borda do anel e o carro dá a volta pelo meio do anel, com a ilha à esquerda (o `ringConnector` do `vias.js`), em vez de cortar a ilha;
  - a distância é o IDM (2,5 m e 1,2 s).
  As faixas são montadas sob demanda e guardadas.
- **Trânsito** (`Transito.cs`, o `carros.js`):
  - até 10 carros, de 7 a 10 m/s, com cor sorteada (`CarroMalha.cs`), só no street view;
  - nascem numa rua de 5 m ou mais, entre 30 e 85 m do avatar (antes da linha de parada), e somem a 110 m;
  - um carro por vez no cruzamento;
  - **obedecem a sinalização** (`Sinalizacao.RegraDo`, a mesma regra que desenha as placas e os semáforos): param com a frente na linha de parada no vermelho; no amarelo, param se ainda dá para frear a 3 m/s², senão passam; no PARE, param de vez, esperam 1 s e só então entram, um por vez. Na avenida de pista dupla (dois nós colados), o semáforo da segunda metade já vale antes da primeira, e as duas metades ficam na mesma fase (o eixo vem da direção da rua, não da ordem dos trechos);
  - o avatar e o carro do jogador na faixa são obstáculos.
- **Carro do jogador** (`CarroJogador.cs`, o `carro-jogo.js`):
  - **Chamar:** no app Carro do celular (aba Meus carros), o "Chamar meu carro". O carro estaciona na faixa da direita da rua mais perto. As outras abas do app estão em "App Carro: agência, autoescola e corridas".
  - **Embarcar:** perto dele, o E confirma, e o 2º E (em 4 s) paga. O game-core (`POST /v1/avatars/:id/drive`) confere a habilitação e cobra 2 THALER de combustível; sem a cobrança aceita, ninguém dirige.
  - **Dirigir:** W acelera, S freia e dá ré, A e D viram (modelo de bicicleta). A velocidade máxima é a do modelo (50, 70 ou 90 km/h). O carro só anda na rua, freia atrás dos carros do trânsito e leva a câmera 7 m atrás.
  - **Sair:** o E, parado, desce o avatar na calçada da direita.
  - **Erros do servidor:** aparecem como na web (sem habilitação, THALER insuficiente, carro sem IPVA...).

**Testado no Editor** em 2026-11-30, no cruzamento de (-232; 4.958):
- **Trânsito:** em 20 s, 9 carros. A menor distância entre os centros foi de 4,5 m (o carro tem 4,4 m), sem sobreposição. Uma fila parou atrás do avatar, que estava na faixa. 3% das amostras ficaram fora da malha da rua, na curva do cruzamento. A cena ficou em 51 quadros por segundo.
- **Carro, pelo servidor:** a conta de teste não tem carro, e o app disse "A conta não tem carro".
- **Direção (iniciada direto):** o carro estacionou na faixa, andou 17 m até 22 km/h (com o trânsito à frente) e parou na guia ao virar. A saída pôs o avatar na calçada, a 3,4 m do carro.
- **Console:** ficou sem erros.

**Sinalização no trânsito, testado no Editor** em 2026-12-08, observando as entradas nos cruzamentos:
- **Semáforo** (-1.700; 4.273), em 120 s: 37 carros entraram no verde, 1 no amarelo e 2 no vermelho. Os 2 já tinham passado a linha no verde e esperavam o cruzamento à frente esvaziar. Chegou a haver 9 carros parados ao mesmo tempo.
- **PARE** (8; 5.133), em 90 s: 33 entradas, todas depois de parar.

O ônibus e os pedestres do trânsito da web ficam para a etapa seguinte.

### Frota de verdade (modelos grátis da Asset Store)

O trânsito, o carro do jogador e os sítios usam modelos reais, todos grátis na Unity Asset Store. A licença é a Standard Unity Asset Store EULA: o modelo não pode ser redistribuído, então fica fora do git, em `SmartChainCity/Assets/_ThirdParty/Veiculos/`. Sem essa pasta (num clone novo ou no CI), o jogo continua com os carros procedurais (`CarroMalha.cs`) e os sítios ficam sem máquinas.

| Tipo | Pacote (autor) |
|---|---|
| Carros | Realistic Mobile Car #26 Demo (Surdov Vadym), 1950s Classic Car #6 Variant (TheKnightsKing), Sport Car – 3D model (Andrej Mikuš) |
| Picapes | Pickup model (Perfect Games): três pinturas |
| Caminhões | Single Detailed Truck (VIS Games), Garbage Truck HQ (KrazyFX), ZIL 130 Military truck (JN 3D) |
| Motos | Motorcycle Pack: Naked, Chopper, Police Bikes – Free (gameVgames): nove motos |
| Tratores e máquinas | Farm Machinery Lite – Animated Tractors (VvedaStudio), Old Antique Farm Tractor (Gade Embossed) |

**Para instalar,** adicione os pacotes à conta Unity ("Add to My Assets"), baixe-os no Package Manager (*My Assets*) e importe-os. Depois, mova as pastas de cada pacote para `Assets/_ThirdParty/Veiculos/` e rode **SmartChainCity → Montar Pittsburg**.

**Também baixados, mas fora da frota:**
- **HEAVY POLICE CAR** (3DRedBox): é um blindado futurista de 6 rodas, sem a forma de um carro real.
- **Honda SUPER CUB C125**: não foi aceito. A licença da Honda proíbe colisões e qualquer interação com viaturas de polícia, o que o trânsito do jogo não garante.

**O que o `MontarFrota.cs` (Editor) faz com cada modelo:** gera um prefab em `_ThirdParty/Veiculos/_Gerados` com:
- a frente para +z, o comprimento real, a base no chão e o centro em (0, 0);
- só as malhas e os LODs, sem scripts, luzes e colisores, mais um BoxCollider na caixa do veículo;
- os materiais do Built-in convertidos para URP/Lit com as mesmas texturas, limitadas a 1024 px;
- vidro escuro nas janelas que vinham sem material.

**No trânsito** (`Transito.cs` e `Frota.cs`), o modelo é sorteado pelo peso:
- carros e picapes são a maioria;
- há alguns caminhões e motos;
- os tratores não andam na cidade: ficam só nos sítios (abaixo);
- cada veículo tem o seu comprimento, usado na distância do IDM e na linha de parada, e a sua velocidade.

**No carro do jogador:** o Hatch é o sedã, o Sedã é o sedã esportivo e o Superesportivo é o esportivo. O cliente também aceita os modelos `moto` (a moto naked) e `caminhao` (o cavalo mecânico) da conta. O trator não é veículo do jogador na cidade.

### Motoristas e o avatar dirigindo

**O posto do motorista** (`Cabine.cs`): o `MontarFrota.cs` grava em cada prefab da frota:
- onde fica o quadril, o volante (ou o guidão) e os pés;
- a porta do motorista, do lado esquerdo, e a dobradiça dela (a do esportivo é tesoura e sobe);
- o ponto no chão de onde se entra.

O volante vem do nome no modelo (`SteeringWheel` e parecidos). Nos modelos que não têm, ele sai da caixa do veículo, com acertos por modelo vistos na vitrine. Na moto, o banco, o guidão e as pedaleiras seguem a altura de uma moto de verdade.

**Os motoristas do trânsito** (`Motorista.cs`): cada veículo leva uma cópia do avatar CC0, sentada (Sitting_Idle_Loop) e com uma cor de roupa. Depois da animação de cada quadro:
- o quadril vai para o banco;
- as mãos vão para o volante, com IK de dois ossos;
- os pés vão para os pedais ou as pedaleiras;
- na moto, o tronco inclina para a frente.

**O jogador** (`CarroJogador.cs`): depois de pagar o combustível, o próprio avatar:
1. anda até a porta;
2. abre a porta (Interact);
3. senta (Sitting_Enter) e fecha a porta;
4. dirige.

Na moto, que não tem porta, o avatar sobe pelo lado esquerdo. Para sair (E, parado), ele abre a porta, levanta (Sitting_Exit), desce na rua e a porta fecha.

Cada tipo anda de um jeito:

| Tipo | Velocidade máxima | Aceleração | Entre-eixos | Câmera |
|---|---|---|---|---|
| Carro | 50–90 km/h | 4–5 m/s² | 2,6 m | 7 m |
| Moto | 80 km/h | 5 m/s² | 1,4 m | 5 m |
| Caminhão | 60 km/h | 2 m/s² | 3,8 m | 10 m |

A moto também deita nas curvas, até 25°.

### Faróis, lanternas e luz de ré

**As lâmpadas** (`MontarFrota.cs`): em cada prefab da frota, um brilho (um disco aditivo) fica na superfície da lataria, em cada lâmpada:
- os faróis, brancos, na frente;
- as lanternas, vermelhas, atrás;
- as luzes de ré, brancas, ao lado das lanternas (a moto não tem).

A posição vem do nome da peça ou do material no modelo (`HeadLight`, `BrakeLight`, `Reverse` e parecidos). Quando o modelo não tem, ela sai da caixa do veículo, na altura comum de cada tipo.

**Quando acendem** (`Luzes.cs`):

| Luz | Acende |
|---|---|
| Farol | de noite (18 h às 6 h) ou na chuva forte (mais de 30%) |
| Lanterna fraca | junto com o farol |
| Lanterna forte (freio) | freando ou parado, mesmo de dia |
| Ré | andando para trás |

No carro do jogador, o farol também ilumina a rua com dois spots, de 40 m de alcance. A tecla L acende e apaga o farol à mão. Os carros do trânsito só brilham, sem spots, para o build Web não passar do limite de luzes do URP.

**Nos sítios** (`RegiaoCidade.cs`): 70% dos sítios de lavoura têm uma máquina parada perto da porteira, assentada na altura do Terrain. As máquinas são:
- o trator com arado;
- o trator com graneleiro;
- os tratores grandes;
- a plantadeira, a grade de discos e o pulverizador;
- a carreta basculante;
- o trator antigo.

**Testado no Editor** em 2026-12-08:
- **Frota:** 22 modelos.
- **Variedade:** em 60 s de rua, passaram 14 modelos diferentes, até 9 veículos ao mesmo tempo, sem sobreposição.
- **Semáforo,** em 120 s: 22 carros entraram no verde, 3 no amarelo e nenhum no vermelho.
- **PARE:** 46 entradas, todas depois de parar.
- **Carro do jogador:** o Superesportivo estacionou como o esportivo.
- **Sítios:** o trator ficou assentado no chão do sítio.
- **Luzes,** às 21 h: o farol do sedã do jogador iluminou a rua; os carros do trânsito acenderam os faróis; parado, a lanterna de freio acendeu; de ré, a luz de ré acendeu.
- **Console:** sem erros.

### Ônibus, pontos com publicidade e a viagem do jogador

**Os modelos** (CGTrader, Royalty Free, fora do git em `Assets/_ThirdParty/CGTrader`):

| Modelo | Origem | No jogo |
|---|---|---|
| Ônibus urbano (DTC, Índia) | `Veiculos/OnibusDTC/OnibusDTC.fbx` | espelhado (as portas ficam à direita); os pneus de 750 mil triângulos viram cilindros simples; 8 folhas de porta animadas |
| Ônibus VDL | `Veiculos/OnibusVDL/OnibusVDL.fbx` | 11,6 m, sem folhas separadas (só as entradas) |
| British Bus Stop | `MobiliarioUrbano/PontoOnibusBritanico/PontoOnibusBritanico.fbx` | o abrigo dos pontos, com as cores refeitas (o FBX vem preto) |

Sem os modelos (num clone novo, no CI), o jogo usa um ônibus e um abrigo procedurais.

**As linhas** (`LinhasOnibus.cs`): duas voltas fechadas pelas faixas do grafo das ruas, saindo do Centro Administrativo:

| Linha | Trajeto | Tamanho | Pontos |
|---|---|---|---|
| 1 | Centro · Norte · Leste | 3,9 km | 9 |
| 2 | Centro · Sul · Oeste | 7,2 km | 16 |

- **Trajeto:** o menor caminho pelo grafo, sem meia-volta, só entre nós que o centro alcança (os rios dividem a cidade).
- **Pontos:** um a cada ~380 m, no meio da quadra, na calçada da direita. Duas linhas na mesma quadra usam o mesmo ponto.
- **Ônibus:** 4 por linha, andando no `Transito.cs` pela rota da linha, com o motorista sentado. Param 8 s em cada ponto, com as portas abertas. Não somem longe do avatar: a mais de 300 m, só ficam invisíveis.

**Os pontos** (`PontoOnibus.cs`, `PainelPublicidade.cs`, `MontarOnibus.cs`):
- a placa mostra o nome do ponto e as linhas;
- a caixa de luz tem um painel de cada lado, que troca de anúncio a cada 12 s e brilha mais à noite.

Os anúncios são PNGs no git (`Assets/Art/Publicidade`), desenhados pelo `MontarOnibus.cs`:
- "Anuncie aqui";
- "Vá de ônibus";
- EWgo.

**A viagem** (`ViagemOnibus.cs`):
1. No ponto, o HUD mostra a linha, o destino e quanto falta para o ônibus. Tab troca o destino.
2. Com o ônibus parado no ponto, B embarca: o avatar anda até a porta da frente e entra, e a câmera vai para trás do ônibus.
3. No destino, o avatar desce pela porta do meio. Durante a viagem, B desce no próximo ponto.

| Jogador | Passagem | Na chegada |
|---|---|---|
| Logado, com avatar | 1 THALER (`POST /v1/avatars/:id/bus/trips`) | +1 THALER de bônus do pool P2E, até 5 viagens por dia (`POST /v1/bus/trips/:id/arrive`) |
| Sem login | de graça | sem bônus |

**Testado no Editor** em 2026-12-08, sem login:
- **Linhas:** as duas fecharam a volta.
- **Ônibus:** pararam nos pontos e abriram as portas. O motorista aparece pelo para-brisa.
- **Viagem:** embarque no Ponto 01, viagem até o Ponto 02 e descida, com o aviso no HUD.
- **Pontos:** os anúncios aparecem nos painéis.

### App Trabalho: o turno e a ida de ônibus

O app **Trabalho** do Celular mostra a profissão e o último turno, e começa o turno de 6 ou de 12 h com o modo de ir ao trabalho do catálogo da rotina (`/v1/catalog/routine`): a pé, skate, ônibus, carro ou home office. O código fica em `Cidade/Turno.cs`.

A viagem de ônibus pela cidade vale como a ida ao trabalho. Até 1 h depois de descer, o cartão do app fica verde ("Você veio de ônibus (Ponto 01 → Ponto 02)"). Nesse tempo, o modo Ônibus aparece como "passagem já paga", e o turno de ônibus sai sem a tarifa de 3 THALER (`GET /v1/avatars/:id/bus/commute`; veja "Viagem de ônibus com bônus" no [README do game-core](../services/game-core/README.md)). Cada viagem serve a um turno só.

**Testado no Editor** em 2026-12-09, com a carteira de teste:
- viagem do Ponto 01 ao Ponto 02, com o bônus pago;
- o cartão verde e a opção "passagem já paga" no app;
- o turno de 6 h de ônibus começou com tarifa 0, e a viagem ficou presa a ele no banco;
- o turno recusado (o avatar acordado há 16 h) devolveu a viagem.

### App New Bank: conta, crédito, aplicação e câmbio

O app **New Bank** do Celular é o banco da cidade. A logo é o "N" dourado com a seta de alta sobre o azul-marinho (`VisualCelular`, ícone `banco`). O código fica em `Cidade/Banco.cs` (as chamadas) e em `Celular.BancoApp` (a tela). As regras e os valores vêm do servidor: veja "New Bank" no [README do game-core](../services/game-core/README.md).

| Aba | O que tem |
|---|---|
| Conta | O cartão com o número da conta e os saldos de THALER e SCITY, o valor aplicado e o devido. O depósito de SCITY: na rede, pela GameVault da carteira; no teste, o botão "+1.000 SCITY de teste". O extrato do ledger |
| Crédito | A reputação (nota de 0 a 1.000, faixa, barra e fatores), o pedido de empréstimo até o limite (atalhos de 25, 50 e 100%), o empréstimo em aberto com a quitação e o histórico |
| Investir | Os planos de 7 e 30 dias, o valor, as aplicações ativas e o resgate (antes do vencimento, sem rendimento) |
| Câmbio | A cotação, SCITY → THALER ou THALER → SCITY (com a taxa de saída) e a prévia do valor |

Sem conta, o app mostra "Abrir conta no New Bank". A conta também pode ser aberta com um gerente, na agência.

### App Casa: moradia, sono, higiene e imóveis

O app **Casa** do Celular mostra onde o avatar mora e cuida da rotina de casa. O ícone é a casa branca sobre o laranja (`VisualCelular`, ícone `moradia`). O código fica em `Cidade/Moradia.cs` (as chamadas ao game-core: `/v1/avatars/:id/housing`, `/rest`, `/chores`, `/housing/meal`, `/v1/housing/hotels` e `/v1/catalog/routine`) e em `Cidade/CelularMoradia.cs` (a tela). As regras são do servidor: sem moradia regular, o turno e o sono rendem metade.

| Aba | O que tem |
|---|---|
| Casa | Onde você mora (estadia paga, casa própria ou nenhuma) e o fator do turno. Dormir 8 h ou cochilar 4 h, com a energia e a hora-limite das 16 h acordado. A higiene (banho, ducha, dentes, mãos; cada uma a cada 4 h, só com moradia regular) e a refeição do hotel |
| Morar | Os dias (1 a 30), o aluguel no residencial da Prefeitura, o hotel do jogo nos níveis 1 a 3 os hotéis de jogadores abertos e as casas de outros jogadores para alugar. Um toque escolhe e mostra o total; o segundo paga. "Sair da moradia paga" pede confirmação e não devolve o valor |
| Imóveis | Os seus imóveis e os lotes sem imóvel (E2.5). Em cada imóvel: a obra e quanto falta, a renda para coletar, a conservação e o reparo, a regularização, a água e a energia, o próximo nível, a troca de tipo e o aluguel da casa para outros jogadores. Em cada lote vazio: o que a zona aceita construir, com o preço, a renda e o tempo da obra. O que custa THALER pede dois toques |

A aba Imóveis usa as rotas do world: `Cidade/MeusImoveis.cs` faz as chamadas e `Cidade/CelularImoveis.cs` desenha a tela. Os custos, a renda e as recusas vêm do servidor. A coleta, as obras e o aluguel atualizam também a moradia (o fator do turno) e as casas da rua.

A aba **Prédios** (E3.11) cuida das [unidades dos prédios](../services/world/README.md#unidades-venda-revenda-e-aluguel-e311-doc-13-4): `Cidade/Unidades.cs` faz as chamadas e `Cidade/CelularPredios.cs` desenha a tela.

| Parte | O que faz |
|---|---|
| Meus prédios | A situação do alvará. Com ele, divide o prédio em unidades (por andar, preço por m² e térreo comercial ou não), uma vez só |
| Minhas unidades | Os preços de venda e de aluguel por dia. Em branco, a unidade sai da oferta |
| À venda na cidade | Os prédios com unidades à venda, os mais baratos primeiro. Tocar num deles abre as unidades, para comprar ou alugar |

A aba Morar lista também os apartamentos para alugar. Comprar, alugar e dividir pedem dois toques.

#### Prédios dos jogadores na rua

No street view, o `ImoveisRua` desenha os prédios com alvará do bairro:

| Prédio | Como é desenhado |
|---|---|
| Do modo obra | Pelo projeto, como as casas, a até 250 m do avatar |
| Do SCC Builder | Pelo modelo do construtor (`Cidade/PredioConstrutor.cs`), a até 500 m. O GLB vem do world, que confere se é o do alvará. O lugar, o giro e a altura são os que o Builder validou |
| Do SCC Builder, sem o arquivo | Um volume simples, com a área, a altura e os andares certos. O jogo tenta o modelo de novo a cada 5 minutos |

- **Porta:** o modelo não diz onde ela fica, então vale o meio da face virada para a rua. Um caminho liga a porta à calçada.
- **E** entra (o dono e os convidados) e **U** abre as unidades do prédio no app Casa. Os dois avisos também aceitam clique.
- **Colisor:** a própria malha até 60 mil triângulos (premissa); acima disso, uma caixa.
- **Modo obra:** o aviso não aparece no lote com prédio do SCC Builder, que não se edita por ali.
- **Para ver os modelos**, o world precisa de `BUILDER_URL` e `BUILDER_API_KEY` ([como configurar](../services/world/README.md#prédios-de-construtores-e210)).

**Testado no Editor** em 2026-12-25, com o world em memória e uma cópia isolada do SCC Builder real (envio, validação, alvará e download): a posição dos pontos do modelo bate com a conta do validador, a malha de 172 mil triângulos usa a caixa, e a memória é liberada ao sair da área. O interior ainda é o mesmo das casas. Falta testar no build web.

### App Lazer: parque, academias e galerias

O app **Lazer** do Celular (E3.3) sobe a felicidade do avatar. O ícone é a bola de basquete sobre o azul-turquesa. `Cidade/Lazer.cs` faz as chamadas ao game-core (`/v1/catalog/leisure`, `/v1/avatars/:id/leisure`) e ao world (`/v1/world/cities/:code/venues`), e `Cidade/CelularLazer.cs` desenha a tela.

- **No parque:** skate e basquete, de graça.
- **Academias e galerias:** os negócios de jogadores, os abertos e mais baratos primeiro. A entrada pede dois toques e vai 90% para o dono; no próprio negócio, é de graça. **Como chegar** põe o lote no GPS do app Mapas.
- **Regras do servidor:** 2 de energia no mínimo e cada atividade uma vez a cada 4 h. O avatar não precisa estar no lugar, como no mapa web.

### App Escola: aula do dia e troca de profissão

O app **Escola** do Celular (E3.2) cuida da educação do avatar. O ícone é o capelo sobre o índigo. `Cidade/Escola.cs` faz as chamadas ao game-core (`/v1/catalog/school`, `/v1/catalog/professions`, `/v1/avatars/:id/school/class` e `/change`), e `Cidade/CelularEscola.cs` desenha a tela.

- **Educação:** de 0 a 100, com um risco na barra em cada marco de grau (33 e 66) e o quanto ela multiplica o turno (de ×1 a ×3).
- **Aula do dia:** uma por dia, na data UTC. O botão diz por que está desligado e quando é a próxima.
- **Trocar de profissão:** as da mesma raridade, as que rendem mais primeiro. Durante a troca, o app só mostra o tempo que falta; a nova profissão vale no fim.

As duas pedem dois toques, porque custam THALER. O avatar não precisa estar na escola, como no mapa web.

### Agência do New Bank

A agência fica na rua da beira sul do parque, de frente para a Praça da Prefeitura. O código está em `Cidade/AgenciaBanco.cs`. No app Mapas, ela aparece como "New Bank (agência)".

**Fachada:** o prédio de 24 m × 24 m tem base de pedra clara, vitrines, porta de vidro e a placa azul-marinho com a logo e "NEW BANK" em dourado. Uma placa menor perto da porta diz "Agência Praça · Caixa 24 h". As árvores da calçada da frente saem para a placa ficar à vista.

**Para entrar:** clique na porta, ou aperte E a até 6 m dela. De longe, o avatar primeiro anda até a porta.

A entrada é uma cena curta:
1. O avatar vai até a porta e empurra o vidro, e as duas folhas abrem para dentro.
2. Ele passa pelo vão e a tela escurece.
3. No salão, a câmera olha a entrada de dentro. O avatar entra pela porta de vidro, ela fecha atrás dele e a câmera volta para trás do avatar.

A saída faz o mesmo caminho ao contrário.

Pela porta de vidro de dentro aparece a rua de verdade. É uma foto tirada da porta no momento da entrada, com a hora e o tempo daquele instante. Durante a cena, o teclado e o Esc ficam travados.

**Por dentro** (o interior fica longe da cidade, como o do Centro Administrativo):

| Onde | O que faz (E) |
|---|---|
| Caixa eletrônico (à direita da entrada) | Abre o app do banco no celular |
| Segurança (na entrada) | Diz onde fica cada atendimento |
| Caixas (4 guichês no fundo, com atendentes sentados) | Depósito, extrato e câmbio, pelo app |
| Escada (no canto esquerdo) | Sobe ao andar dos gerentes e desce ao térreo |
| Gerentes (4 mesas no andar de cima) | Abrem a conta. Com a conta aberta, mostram a reputação, o limite e os juros, e levam ao crédito e às aplicações |
| Porta (na saída) | Abre a porta de vidro e sai para a calçada pela porta da fachada (E ou clique na porta) |

Os atendentes usam o uniforme azul-marinho com crachá dourado.

**Assets de fora do git:**
- a fachada é o kit modular do CGTrader, em `Assets/_ThirdParty/CGTrader/Banco/Fachada`. O `MontarBanco` gera os materiais URP e o prefab;
- o interior é o Bank Interior da Icepun (pacote URP), em `Assets/_ThirdParty/Icepun/Bank_Interior`.

Sem esses assets, a agência fica com blocos lisos e sem o interior.

**Testado no Editor** em 2026-12-09:
- a fachada e a placa;
- o clique na porta (o raio acerta a porta);
- a entrada, o painel do caixa, a escada e o painel do gerente (reputação 605, A);
- o caixa eletrônico abrindo o app e a saída para a calçada.

O console ficou com 0 erros.

**Testado no Editor** em 2026-12-09, com a carteira de teste:
- o câmbio de 1 SCITY rendeu 20 THALER;
- o empréstimo de 10 THALER e a quitação de 10,80 levaram a reputação de 555 (B) para 605 (A);
- a aplicação de 10 THALER e o resgate antes do vencimento devolveram só o principal;
- os saldos e o extrato bateram (24,20 THALER e 999 SCITY).

**Próximas etapas:** nenhuma por ora; as seguintes estão no ROADMAP.

### A carteira de verdade (MetaMask)

O botão "Entrar com a MetaMask" do painel Jogo entra com a carteira (SIWE), como o mapa web.

- **No navegador (build Web):** a MetaMask da página assina, pela ponte `SccCarteiraMetaMask` (`SccPonte.jslib`).
- **No PC e no Editor:** em vez do WalletConnect, que pede cadastro num serviço externo, o jogo abre no navegador a página `docs/proposta-cidade-realista/carteira-unity.html` do site (`?site=` troca o endereço; o padrão é `http://localhost:8081`). A MetaMask de lá assina, e a página devolve a assinatura ao jogo, que escuta só no 127.0.0.1, numa porta livre e com um código de estado de uso único (`CarteiraNavegador.cs`). O jogo manda a assinatura ao gateway. O jogo espera até 3 minutos, e o botão "Cancelar" desiste.
- **Testado no Editor** em 2026-12-13: a página abriu no navegador do app, a carteira de teste local assinou e o Unity entrou com a conta dela. A MetaMask de verdade ainda precisa do teste de quem tem a extensão.

### A compra de lote

`CompraLote.cs` leva a compra de lote do mapa web (`servidor.js`) para a ficha do lote no mapa do Unity.

- **A situação de agora:** a ficha pergunta ao world como o lote está (`GET /v1/world/cities/:code/lots/:id`). Pode estar à venda, reservado (compra em andamento), vendido, num bairro ainda fechado ou ser seu. O preço em SCITY também vem do world. O mapa só tem os lotes de quando foi gerado.
- **Comprar:** num lote à venda, com o jogador logado, a ficha mostra o saldo de SCITY e o botão "Comprar por X SCITY". O botão pede uma confirmação com o preço, e só "Confirmar" faz o `POST .../lots/:id/buy`. O world reserva o lote, cobra o SCITY no ledger e passa a posse. Sem saldo, ele recusa e desfaz a reserva.
- **Venda de lançamento:** se a cidade tiver um lançamento (`GET .../sale`), a compra só vale na vez do jogador na fila e até o limite por carteira. A ficha mostra a fase e a posição, e tem o botão "Entrar na fila" (`POST .../sale/queue`).
- **Por ora:** a cor do lote no mapa continua a de quando o mapa foi gerado. Um lote comprado só muda na ficha.

**Testado no Editor** em 2026-12-13, com a conta de teste local:
- O lote PIT-057045, de outro jogador, apareceu como "Vendido", sem botão.
- O lote PIT-083227 apareceu à venda por 210,24 SCITY, o preço do world. A confirmação apareceu, e "Cancelar" a fechou.
- Com "Confirmar", a ficha mostrou "PIT-083227 é seu por 210,24 SCITY" e "Este lote é seu". O SCITY foi de 11.949,00 para 11.738,76.
- O console ficou sem erros.
- A venda de lançamento não foi testada, porque a cidade local não tem uma.

### As ações do Mercado

O painel Mercado (`Leilao.cs`) faz as ações do mapa web (`mercado.js`). São transações da carteira no contrato Marketplace, e o jogador paga o gás. As regras ficam num módulo do site, `docs/proposta-cidade-realista/mercado-acoes.js`: o mesmo código para o navegador e para o PC.

| Onde | Botão | Ação no contrato |
|---|---|---|
| À venda, item de outro jogador | Comprar | confere o saldo, autoriza o SCITY se faltar e chama `buy` com o preço visto como teto |
| À venda, item seu | Cancelar | `cancel` |
| Leilões, de outro jogador | Dar lance (ou Cobrir, se você lidera) | confere o lance mínimo e o saldo, autoriza o SCITY e chama `bid` |
| Leilões, seu, sem lance | Cancelar | `cancelAuction` |
| Leilões, terminado | Encerrar | `settle`: o vencedor recebe e o vendedor é pago |

"Seu" é o que a carteira com que o jogador entrou pôs à venda.

- **No navegador (build Web):** a ponte `SccMercado` (`SccPonte.jslib`) importa o módulo, e a carteira da página assina: a MetaMask ou, na máquina local, a carteira de teste no anvil.
- **No PC e no Editor:** o jogo abre a `carteira-unity.html` com a ação (`?acao=`). A página mostra o que vai ser feito, e "Confirmar na carteira" assina. O resultado volta ao jogo pelo 127.0.0.1, como no login. O jogo espera até 5 minutos, e "Cancelar a espera" desiste.
- **Antes de mandar:** a página simula a chamada no contrato. Se ela não passa (o leilão terminou, a venda caiu, o lance ficou abaixo do mínimo), nada é enviado e a mensagem diz o motivo.
- **Depois:** a mensagem do resultado fica no painel, e a lista é lida de novo algumas vezes, porque o chain-indexer leva uns segundos para ver a transação. Depois de uma transação feita, a página não libera o botão de novo, mesmo que o jogo já não esteja esperando: assim não repete a compra nem o lance. A posse do lote muda no jogo pelo `chain.sync` do world.
- **A carteira da sessão:** o endereço com que o jogador entrou fica guardado junto com a sessão, para o Mercado saber o que é seu depois de reabrir o jogo.

**Testado no Editor** em 2026-12-13, numa chain local (anvil, com o `DeployLocal`) e no chain-indexer local. Para o teste, a carteira foi falsa: uma MetaMask de mentira injetada na página, que repassa tudo ao anvil com a conta padrão nº 3 dele.
- O login pela página com essa "MetaMask" entrou como 0x90F7…b906. A carteira continuou na sessão depois de reiniciar o Play mode.
- **Comprar:** a venda nº 2 (PIT-083303) por 50 SCITY. A página autorizou o SCITY e comprou, e o lote passou para a carteira, que foi de 500 para 450 SCITY.
- **Cancelar a venda:** a carteira pôs o lote à venda. O painel mostrou "Cancelar" no lugar de "Comprar", e a venda saiu da lista.
- **Lance:** 20 SCITY no leilão nº 1 (PIT-083302). O painel passou a mostrar "1 lance" e "Cobrir".
- **Encerrar:** com o relógio do anvil adiantado um dia, os leilões mostraram "terminou" e "Encerrar". O lote foi para a carteira.
- **Cancelar o leilão:** a carteira leiloou esse lote, e o painel mostrou "Cancelar". O leilão saiu da lista.
- **Erro:** um lance no leilão terminado voltou "O leilão já terminou.", sem mandar a transação.
- O console ficou sem erros.
- **Ainda não testado:** a MetaMask de verdade e o build Web (`SccMercado`).

### Pôr o lote à venda (ficha do lote)

Com o jogador logado pela carteira, a ficha do lote pergunta ao chain-indexer se a carteira é dona do lote na blockchain (`/v1/chain/owners/:carteira`). Se for, a ficha mostra "Seu (na carteira)" e a parte "Vender no mercado", como no mapa web. A blockchain manda: a compra do world não aparece num lote que a carteira já tem.

- **Preço fixo:** fica à venda por 7 dias. A taxa de 2,5% sai do preço (`list`).
- **Leilão:** 1, 3 ou 7 dias, a partir do lance inicial (`createAuction`). O lote fica guardado no contrato até o fim, e a ficha mostra "Seu (em leilão)", o maior lance e o prazo, com "Ver no Mercado".
- **Combo:** se o imóvel do lote também está na carteira, a opção "Junto com o imóvel" põe os dois na mesma venda.
- **Já no mercado:** a ficha mostra o preço e "Cancelar a venda".
- **A carteira certa:** antes de mandar, a página confere que a carteira que assina é a mesma com que o jogador entrou no jogo. Se o Mercado ainda não pode mover o lote, ela pede a autorização (`setApprovalForAll`).

A transação passa pelo mesmo caminho das outras ações: a página do site no PC, ou a ponte no navegador.

**Testado no Editor** em 2026-12-13, na chain local, com a carteira falsa:
- **Preço fixo:** o lote PIT-083302 apareceu como "Seu (na carteira)", com "Vender no mercado" e sem "Comprar". Com a autorização do Mercado retirada antes, a página pediu a autorização e pôs o lote à venda por 40 SCITY. A ficha passou a mostrar "No mercado", o preço e "Cancelar a venda", e a venda apareceu no painel Mercado como sua.
- **Leilão:** o lote PIT-083303 foi a leilão por 1 dia, a partir de 15 SCITY. A ficha passou a mostrar "Seu (em leilão)" e "Em leilão", com "Ver no Mercado".
- O console ficou sem erros.
- **Ainda não testado:** o combo, porque a chain local não tinha imóvel cunhado.

O teste achou um defeito no mapa web (`mercado.js`): ele procurava o imóvel do lote pelo campo `lot_id`, mas o chain-indexer devolve `lot_token_id`. Por isso o combo nunca aparecia no mapa web. Corrigido junto.

### Residencial e Hotel da cidade

O prédio da moradia fica ao lado da agência do New Bank, na mesma calçada, a 40 m dela (web: centro −181,1 / 5.266,0; frente −184,6 / 5.283,7). É todo feito em código, sem modelo comprado: quatro andares, o térreo de vidro, a marquise e a placa laranja com a casa do app Casa. O código fica em `Cidade/Residencial.cs`. A `AgenciaBanco` cria o prédio no `Awake` com as mesmas referências, então ele não precisa de objeto na cena.

A porta abre na mesma cena da agência: o avatar anda até ela, empurra o vidro, passa e aparece na recepção. O interior fica longe da cidade (z = 270 km).

| Lugar | O que faz |
|---|---|
| Recepção | A recepcionista mostra a sua moradia e abre o app Casa (aba Morar para alugar ou reservar, aba Casa para o sono e a higiene) |
| Porta dos quartos | Só passa quem tem aluguel ou hotel da cidade em curso. Hotel de jogador fica no prédio do dono |
| Cama | Dormir 8 h ou cochilar 4 h: a tela escurece e mostra até quando o avatar dorme |
| Banheiro | Banho, ducha, dentes e mãos, cada um a cada 4 h |
| Mesa | A refeição incluída no hotel |

Cada peça do interior (piso, forro, paredes) cobre um cômodo só: o URP acende poucas luzes por peça, e uma peça que atravessa a recepção e o quarto deixava o quarto escuro.

### Parque ecológico

`ParqueCidade.cs` (o terreno, a vegetação, os caminhos e o mobiliário) e `ParqueObras.cs` (as obras) montam o Parque Ecológico do Centro Administrativo a partir do `parque.json` e do `parque.bin` (`tools/scc-builder/bin/city-park.js`). No build Web, os dois vão em `StreamingAssets/Pittsburg`.

- **Terreno:** um Unity Terrain do tamanho da caixa do parque (heightmap 1025²), com buracos fora dele. Tem colisor: o avatar sobe e desce os morros no street view.
- **Texturas do chão:** pintadas pelo desenho:
  - grama;
  - chão de mata sob os bosques;
  - terra com folhas na beira das trilhas e no fundo do lago;
  - seixos na orla.
- **Caminhos:** piso de blocos de concreto colado no terreno, com a borda de aço corten nas trilhas e o meio-fio de granito no calçadão e nos eixos.
- **Obras:**
  - a praça do chafariz: bacia de 8 m, fonte de duas taças e jatos de partícula; canteiros de granito em arco e a escadaria de seis degraus;
  - a praça da entrada, com a escultura;
  - os espelhos d'água com borbulhadores;
  - o lago: a água, a ilha com o gazebo de telhado de vidro e a ponte de madeira em arco;
  - as pracinhas com gazebo;
  - os equipamentos: anfiteatro, pista de skate, cachorródromo, academia ao ar livre e mirante.
- **Água:** uma mureta invisível em volta do lago, do chafariz e dos espelhos: o avatar não entra na água.
- **Árvores:** os plátanos SpeedTree são árvores do terreno, com LOD e billboard ao longe. Os coqueiros são procedurais. Todos os troncos têm colisor.
- **Plantas e pedras:** os modelos do Poly Haven, desenhados por instância só até 170 m da câmera.
- **Mobiliário:** bancos, mesas e postes do Poly Haven, com colisor.
- **Espelho:** as obras e os caminhos são montados nas coordenadas do Three.js, dentro de um pai com escala x = −1. O terreno e as instâncias ficam no mundo do Unity: o Terrain não aceita escala negativa.
- **Boneco:** pode ser solto dentro do parque. O street view entra no chão de verdade (raio para baixo).

`MontarParque.cs` (Editor) liga os assets. O material do terreno e o das gotas do chafariz vão no git. O resto fica fora do git e só entra se estiver no projeto:

- os plátanos SpeedTree, comprados, em `Assets/_ThirdParty/CGTrader/Vegetacao/Arvore-2`;
- os modelos e as texturas do Poly Haven, CC0, em `Assets/_ThirdParty/PolyHaven` (`tools/scc-builder/bin/park-assets.js`);
- os gerados, em `Assets/_ThirdParty/PolyHaven/Gerados`: cada `.glb` vira uma malha com materiais URP/Lit com a instância ligada.

Sem esses assets, o parque fica de pé com o que é gerado no código: a grama, as árvores low-poly, as moitas e o piso liso.

Os outros jogadores no parque (a presença na sala do bairro) e o parque no mapa web ficam para uma próxima etapa.

### Terreno da região

`RegiaoCidade.cs` monta o terreno da cidade e da região em volta: uma grade de 3 × 3 Unity Terrains do tamanho da base (34,6 km cada). Ele lê o `regiao.json` e o `regiao-cidade.png` (`tools/scc-builder/bin/city-region.js`); no build Web, os dois vão em `StreamingAssets/Pittsburg`.

- **No meio, a cidade:** o chão fica 10 cm abaixo das ruas e substitui as camadas antigas `ground` e `land`.
  - Os lotes e as ruas ficam com grama aparada.
  - Onde não tem lote nem rua, fica o campo nativo, com as árvores do `regiao.json`.
  - Rente à água, o chão desce para baixo do espelho d'água.
  - Longe do que é construído, o relevo começa a subir, como no sul vazio da base.
- **Em volta, a região, como a Pittsburg real:**
  - a faixa rural, com pasto e os sítios à venda (veja Área rural);
  - as colinas;
  - as serras, mais altas ao sul, com o maciço do Monte Diablo (~1,2 km);
  - a baía, que continua para fora da base pelas bordas oeste e leste.
- **Texturas:** cinco texturas do Poly Haven, pintadas pela classe, pela altura e pela inclinação: grama aparada, pasto, encosta com pedra, rocha e lavoura.
- **Árvores:** os plátanos SpeedTree, como árvores do terreno. Nas matas das colinas e soltas na faixa rural, são até 2.200 por terreno de fora.
- **Perto da câmera** (até 160 m), desenhados por instância: as flores do campo, os arbustos, os dentes-de-leão, as pedras e os troncos caídos.
- **Câmera:** o street view enxerga até 50 km. A neblina começa a 15 km e fecha a 60 km.
- **Montagem:** o relevo é calculado no Unity, com ruído de Perlin e numa grade de 513 por terreno. Leva ~15 s no Editor, um terreno por quadro.

`MontarRegiao.cs` (Editor) liga as texturas e os modelos (`Assets/_ThirdParty/PolyHaven`, fora do git).

#### Área rural

O `RegiaoCidade.cs` também lê o `rural.json` (`tools/scc-builder/bin/city-rural.js`):

- **Estradas de terra:** fitas de 6 m de terra batida, 12 cm acima do chão, uma malha por estrada. O relevo se aplaina na beira delas, e as pedras e as flores do campo ficam fora.
- **Sítios:** o chão de cada sítio fica plano, na altura do meio dele. Seis em cada dez têm lavoura; os outros, pasto. Fora dos sítios não há mais talhões.
- **Cercas e placa:** perto da câmera (até 450 m), cada sítio ganha uma cerca de mourões a cada 3 m com duas réguas, o vão de 8 m do portão virado para a estrada e a placa "VENDE-SE · Área rural · X ha".
- **No mapa:** o sítio vazio aparece em amarelo-palha, e a ficha se chama "Venda de área rural": código do sítio, setor rural, área em hectares e preço. A área rural está à venda desde o começo, fora da regra de um bairro, com até 2 sítios por jogador.

### Centro Administrativo por dentro

`PredioAdministrativo.cs` monta o prédio da Prefeitura por dentro. No street view, perto da torre, aparece "Entrar no Centro Administrativo" (tecla E ou clique), e o avatar vai para o saguão. O interior é um conjunto à parte, longe da cidade, com os andares empilhados: a malha de fora da torre é fechada.

- **Térreo:**
  - a recepção: balcão de granito e madeira em arco, com a recepcionista;
  - a espera com sofás, plantas e o diretório dos andares;
  - a fachada de vidro com a porta. "Sair para a rua" fica na porta e devolve o avatar ao lugar de onde ele entrou.
- **Elevadores:** dois, com cabine de inox, portas de duas folhas que correm (na cabine e em cada andar) e o painel dos andares, que abre com o avatar dentro da cabine. O botão "Chamar o elevador" fica no hall. A cabine sobe e desce pelo poço, levando o avatar. Ao escolher o andar, o avatar vai para o meio da cabine, de frente para a porta, e fica parado (sem teclado nem clique para andar) da porta fechando até ela abrir no andar pedido.
- **Um órgão por andar** (14):
  - 1º Licenciamento de Veículos (Detran), 2º IPTU e Cadastro Imobiliário, 3º Impostos e Taxas (ISS, ITBI), 4º Receita Municipal, 5º Secretaria de Saúde;
  - 6º Secretaria do Comércio (alvarás), 7º Obras e Urbanismo, 8º Meio Ambiente, 9º Educação, 10º Assistência Social;
  - 11º Trabalho e Emprego, 12º Mobilidade e Transportes, 13º Procon, 14º Ouvidoria e Gabinete do Prefeito.
- **Cada andar** tem:
  - a placa e a cor do órgão;
  - o painel de senhas e a espera;
  - cinco guichês, com a mesa, o computador, as cadeiras, as divisórias de vidro e o número em cima;
  - os armários e as estantes no fundo.
- **Atendentes:** o boneco do jogo, sentado (`Sitting_Idle_Loop`), na cor do órgão e com o crachá. A recepcionista fica em pé (`Idle_Talking_Loop`).
- **Atendimento:** perto da cadeira do cidadão, "Ser atendido no guichê N" abre o painel com os serviços do órgão. Cada serviço gera um protocolo simulado. O atendimento de verdade, pelos serviços do jogo, fica para depois.
- **Desempenho:** só o andar onde o avatar está fica ligado, com as luzes, os móveis e os atendentes. Os atendentes de um andar nascem na primeira visita.
- **Placas:** `TextMesh` com a fonte embutida e o shader `SmartChainCity/TextoMundo` (`Assets/Shaders`). O shader de texto da fonte desenha por cima de tudo.

**App da Prefeitura** (no celular, `CelularPrefeitura.cs`, com os dados em `ServicosPrefeitura.cs`; as abas de impostos em `CelularImpostos.cs` e `Impostos.cs`). As abas ficam em duas linhas: os atendimentos em cima, os impostos embaixo.

- **Serviços:** os protocolos pedidos nos guichês, com a etapa (recebido, em análise, concluído) e o detalhe com a linha do tempo, o guichê e o atendente. O andamento é simulado pelo tempo: em análise 2 min depois do pedido, concluído 8 min depois.
- **Agendar:** o órgão, o serviço, o dia (os próximos 7 dias úteis), o horário (8h às 16h30, de 30 em 30 min; os ocupados apagados) e a confirmação, com o código e o andar.
- **Agenda:** os atendimentos marcados, com o cancelamento. No dia, o guichê do órgão mostra o horário marcado e atende na hora ("Ser atendido agora"); o agendamento vira protocolo.
- **Impostos (E2.6):** as contas do world (`GET /v1/world/me/taxes`): o PT do lote vazio, o IPTU do lote com imóvel e, nos prédios, o IPTU e o condomínio da unidade.
  - **Resumo:** o total a pagar, em vermelho quando há atraso, e "Pagar tudo" com confirmação em dois toques (`POST /v1/world/me/taxes/pay`). Os avisos mudam com o atraso: multa, lote travado aos 90 dias e leilão aos 120 dias.
  - **Contas:** as pendentes primeiro (a mais atrasada no topo), depois as 12 pagas mais novas, com o valor, a multa, o selo (atraso, a vencer, paga), o lote, a data e "Ver no mapa". No fim, as regras.
- **Leilões:** os leilões abertos (`GET /v1/world/auctions`), com o lote, a dívida, o maior lance, o número de lances e o tempo que falta. O selo mostra "Você lidera" ou "Seu lote". O lance (`POST /v1/world/auctions/:id/bids`) é o mínimo ou 10% acima, com confirmação; no próprio lote não há botão, e sim o aviso de que pagar os impostos cancela o leilão.
- **Ver no mapa:** fecha o celular, sai do street view e mostra o lote com a ficha aberta.
- **Onde fica:** no aparelho (PlayerPrefs, o localStorage no navegador), por conta (a carteira, ou "convidado"). Quando os serviços do jogo tiverem a Prefeitura, o registro passa para o servidor com a mesma forma.

`MontarPredio.cs` (Editor) liga ao prédio:

- os móveis do Poly Haven, CC0, preparados por `tools/scc-builder/bin/park-assets.js --conjunto predio` e guardados em `Assets/_ThirdParty/PolyHaven/Predio`;
- as texturas do piso do saguão (mármore), dos escritórios (laminado), das paredes e do forro.

Os dois ficam fora do git. Sem eles, o prédio monta com cores lisas e sem móveis.

### Centro de Convenções e Centro Aquático

`CentroConvencoes.cs` e `CentroAquatico.cs` põem os dois no vão livre a leste do Parque Ecológico, perto do lago. Os lugares e o modelo vêm do `convencoes.json` (`tools/scc-builder/bin/city-convention.js`).

- **Centro de Convenções:** o complexo do projeto, com os auditórios, a área de convivência, o restaurante, as guaritas, as praças de eventos, os jardins e o estacionamento. Os 3 LODs ficam num `LODGroup`, com colisor no LOD0 (o avatar anda pelas praças no street view). O nome vai no totem de pedra da entrada.
- **Centro Aquático:** a arena de competição, feita em código:
  - um deck elevado (1,2 m) com rampas de 12 m nas duas pontas;
  - a piscina olímpica de 50 × 25 m: 10 raias, as faixas no fundo, as cordas (vermelhas nos 5 m das pontas), os blocos de partida e as bandeirolas do nado de costas;
  - a piscina de saltos de 20 × 20 m, com a torre de plataformas de 3, 5, 7,5 e 10 m e os trampolins de 1 e 3 m;
  - as arquibancadas cobertas dos dois lados, com 12 fileiras e degraus nos três corredores (o avatar sobe);
  - o placar na ponta sul.
- **A competição:** oito nadadores disputam os 100 m livre sem parar. São 10 s de chamada nos blocos (o placar mostra quem está em cada raia), a prova com a largada e a virada (o placar mostra o tempo e a ordem) e 15 s de resultado com os tempos. A animação só roda até 500 m da câmera.
- **Água:** uma cerca invisível na borda das piscinas: o avatar anda pelo deck e pelas arquibancadas, mas não cai na água.
- **Noite:** quatro refletores sob as coberturas iluminam a piscina, e a água ganha o brilho das luzes da piscina (só até 500 m da câmera). O placar é de LED: o texto aparece também no escuro.
- **Terreno:** fica plano embaixo dos dois, com 12 m de folga e 40 m de transição. Sem as árvores e as pedras do `regiao.json` (`CidadePittsburg.Reserva`, usado pelo `RegiaoCidade.cs`).
- **Gramado** (`PaisagemConvencoes.cs`): em volta do complexo, da arena e da pista, até 110 m deles, um gramado próprio com desníveis. A malha tem um vértice a cada 4 m (o terreno da região tem um a cada 67 m) e só cobre o que o mapa da região diz que é livre. Fica plano junto do que foi construído e sobe em morros suaves de até ~4 m, com plátanos em grupos nos mais altos. A grama tem o tom do terreno da região, e a borda não aparece. Tem colisor: o avatar sobe os morros.
- **Pista de acesso** (`PaisagemConvencoes.cs`): uma pista dupla de 24 m vai da rua do parque até a entrada do estacionamento (255,5 m, o `acesso` do `convencoes.json`):
  - duas pistas de 7 m, com faixa tracejada no meio, linha de borda branca por fora e amarela junto do canteiro;
  - o canteiro central de 4 m, com grama, meio-fio, um plátano a cada 12 m e postes de braço duplo a cada 24 m;
  - calçadas de 2,8 m com meio-fio dos dois lados e faixas de pedestre;
  - na rua, a calçada abre na boca da pista, sem árvore nem poste (`CidadePittsburg.Bloqueado`);
  - nos últimos 30 m a pista abre em leque até a entrada do complexo: o canteiro alarga até a ilha da entrada, e as pistas passam dos dois lados dela;
  - o carro do jogador anda nas pistas, no pátio da entrada e nos corredores e vagas do estacionamento (`PaisagemConvencoes.Dirigivel`).
- **Estacionamento** (`PaisagemConvencoesEstacionamento.cs`): os dois pátios ao norte do complexo têm piso de asfalto e 560 vagas pintadas de 2,5 × 5 m, em 4 fileiras de 70 por pátio. Um dia de evento deixa ~350 carros estacionados, mais perto da entrada, numa malha por material e cada um com o seu colisor. O asfalto das vias do modelo fica no tom das ruas.
- **Iluminação:** 24 postes de 10 m com braço duplo no estacionamento, um de quatro braços na ilha da entrada e outro na rotatória, e os postes do canteiro da pista. À noite, a luminária acende e cada poste ganha uma luz de verdade (46 spots), só com a câmera a até 900 m.
- **Camadas:** os botões **Ir ao Centro de Convenções** e **Ir ao Centro Aquático** levam a câmera do mapa até eles.

O modelo do Centro de Convenções é de terceiros e fica fora do git, na pasta da cidade (`.local/`). Sem o `convencoes.json`, nada muda na cidade.

### Aeroporto

O aeroporto (`Aeroporto.cs`) fica ao sul do Parque Ecológico, num vão de 450 m × 1.900 m em volta de (-448; 7.104), sem lote, sítio rural nem rua embaixo. O terreno fica plano e sem árvores ali (`CidadePittsburg.Reserva`). Tudo é montado em código, menos o terminal:

- **Pista de pouso:** 1.700 m × 45 m, de norte a sul, com as faixas de cabeceira, o eixo tracejado, a zona de toque e as luzes brancas nas bordas.
- **Pista de táxi:** paralela à de pouso, com o eixo amarelo, as luzes azuis e três ligações.
- **Pátio e calçadão:** o concreto das aeronaves, ao lado das pontes de embarque, e o piso em volta do terminal.
- **Estacionamento e acesso:** as vagas pintadas na frente do terminal e a entrada pela rua do parque, sem calçada na boca. O carro do jogador anda no acesso, no estacionamento, no pátio e nas pistas (`Aeroporto.Dirigivel`).
- **Noite:** acendem as luzes das pistas, os postes e os refletores do terminal (20 spots), só com a câmera a até 2,5 km.
- **Como chegar:** o botão **Ir ao Aeroporto** nas Camadas e o lugar "Aeroporto" no app Mapas.

**O terminal** é um modelo comprado no CGTrader, fora do git, em `Assets/_ThirdParty/CGTrader/Aeroporto` (`TerminalAeroporto.fbx` e as texturas `modernairportterminal3dmodel_*.JPEG`). O menu **SmartChainCity → Montar aeroporto (terminal)** gera o prefab em `Resources/`: o modelo em pé, com 180 m de lado (premissa, pelo tamanho das pontes), os colisores e a malha reduzida de 964 mil para 284 mil triângulos, com Mesh LODs. Sem o modelo, o aeroporto aparece sem o terminal. De perto, a fachada é irregular: o defeito é do modelo, não da redução.

### Bairro de Férias

O bairro (`BairroFerias.cs`) continua a rua que terminava na rotatória ao lado do Parque Ecológico: 20 casas mobiliadas, dez de cada lado, e uma rotatória no fim. Não há lote, sítio nem rua embaixo.

- **Comprar e alugar:** a aba **Férias** do app Casa (`Ferias.cs` e `CelularFerias.cs`) mostra os cards com a foto, o tamanho e o preço, em três listas: Alugar, Comprar e Minhas. O dono muda o preço por dia, tira a casa do aluguel e vê quanto ela já rendeu. As regras e os preços vêm do world.
- **Placas:** cada casa diz se está para alugar, à venda, alugada ou se é sua. O **E** perto da placa abre o card. As placas atualizam ao chegar e a cada 30 s.
- **Portas:** abrem sozinhas para o hóspede, para o dono da casa vazia e para quem visita uma casa à venda ou para alugar. A casa alugada para outro fica trancada, mas quem está dentro sempre consegue sair.
- **Por dentro:** os móveis só existem com a câmera a até 42 m. As luzes de dentro acendem à noite e, de dia, na casa em que a câmera está.
- **Como chegar:** o botão **Ir ao Bairro de Férias** nas Camadas, "Ver no mapa" no card e o lugar "Bairro de Férias" no app Mapas. O carro anda na rua e na rotatória (`BairroFerias.Dirigivel`).

**As casas** são do pacote "Suburb Neighborhood House Pack Modular" (Finward Studios), comprado na Asset Store e fora do git, em `Assets/_ThirdParty/Finward/SuburbNeighborhoodHousePack`. O menu **SmartChainCity → Montar bairro de férias (casas)** gera os prefabs em `_ThirdParty/Finward/Resources` (as malhas, 76 MB, entram no build). As fotos dos cards são `FeriasFoto_<modelo>.jpg`, na mesma pasta, e não saem do menu. Sem o pacote, aparece só o asfalto da rua; sem as fotos, o card mostra só o texto. A licença vale para uso dentro do jogo: estes modelos não vão para o site, para o SCC Builder nem para NFT.

**Limites:** o porão do casarão ficou de fora, porque o chão da cidade não tem buraco. No Editor, a rua do bairro roda a cerca de 40 quadros por segundo, contra 56 no mesmo ponto sem ele; o build do navegador ainda não foi medido.

### App Mercado: comer e a despensa

O app Mercado (carrinho verde) no celular usa as rotas de comida do game-core (`Mercado.cs` e `CelularMercado.cs`):

- em cima, a alimentação, a energia e a saúde do avatar, o aviso de fome e, durante a compra, até quando ele fica no mercado (sem turno até lá);
- **Comprar**: os alimentos por grupo (grãos e legumes, frutas, proteínas e lanches), com a energia e a saúde de cada um. O primeiro toque escolhe; o segundo come na hora (`POST /meals`) ou leva o pacote para a despensa (`POST /pantry`), com a chave de idempotência;
- **Despensa**: o que está guardado, até 10 unidades sem moradia, 30 com moradia e 60 com geladeira. Comer cru (`POST /consume`) não cobra de novo; cozinhar (`POST /cook`) precisa de fogão ou micro-ondas e moradia regular.

Os preços são provisórios (4 THALER por unidade), à espera do game designer.

### Mercado da Prefeitura na rua

`MercadoRua.cs` monta o Mercado da Prefeitura no mesmo lugar do mapa web (`mercado-rua.js`): uma loja de 14 x 12 m ao lado da calçada, com a fachada verde, a vitrine (acesa à noite), a marquise e o letreiro com o carrinho do app Mercado. O avatar entra andando pela porta, sem tela de transição; o telhado segura a câmera dentro.

- **Gôndolas**: uma por grupo do catálogo (grãos e legumes, frutas, proteínas e lanches). E mostra os alimentos e põe o pacote no carrinho, só no cliente.
- **Caixa**, com a atendente: mostra o carrinho e paga. Cada pacote vai para a despensa (`POST /pantry`), um por vez; o que falhar fica no carrinho.
- **Balcão de lanches**: come uma unidade na hora (`POST /meals`).

O estado é o mesmo do app Mercado (`Mercado.cs`). O Mercado aparece no app Mapas como "Mercado da Prefeitura".

### Loja do jogo e Farmácia na rua

`LojasRua.cs` monta as duas lojas nos lugares do mapa web (`lojas-rua.js`), perto do Mercado da Prefeitura. Cada uma tem 12 x 10 m e a mesma casca do Mercado na cor dela: roxa na Loja, com um cabide no letreiro; verde na Farmácia, com uma cruz. A vitrine acende à noite e o avatar entra andando pela porta. O código das rotas fica em `LojaJogo.cs`.

- **Loja do jogo**: os 12 itens de `GET /v1/catalog/shop` em expositores, com o nome e o preço. As roupas 1–3 ficam à esquerda, os eletrodomésticos à direita, os móveis no fundo e, no meio, a ferramenta de trabalho, a cama e o skate. O E abre o item: a descrição, o que o avatar já tem e o botão de compra (`POST /v1/avatars/:id/shop`).
- **Farmácia**: o balcão com o farmacêutico mostra as doenças em curso e vende o remédio (`POST /v1/avatars/:id/medicine`, 10 THALER, cura em 70% das vezes). As doenças graves só o hospital trata.
- **Compra em dois toques**: o primeiro mostra o valor ("Confirmar: pagar 250,00 THALER" e "Cancelar"); só o segundo paga. A regra é do servidor: saldo, item que o avatar já tem, doença.

**Testado no Editor** em 2026-12-11, sem comprar nada: as duas fachadas de dia e de noite, os 12 expositores com as etiquetas, o painel da cama com a confirmação e o balcão da Farmácia (avatar sem doença). O console ficou sem erros.

### App Fazenda: lavoura e criação

O app Fazenda (broto verde) no celular usa as rotas da fazenda do game-core (`Fazenda.cs` e `CelularFazenda.cs`). A fazenda fica no mapa, no sítio da área rural do jogador (veja "A fazenda no mapa", abaixo).

- **Sem fazenda**: o que o slot da Prefeitura traz e a compra (`POST /v1/farm`, 10.000 THALER).
- **Lavoura**: a estação (e o quanto ela muda a colheita), o nível com as colheitas que faltam e o botão de subir (`POST /v1/farm/level`) e os 4 canteiros. Cada canteiro mostra o próximo passo: arar (o agricultor ara com o próprio avatar, por 1 de energia; os outros contratam por 10 THALER; os dois precisam da enxada), escolher a semente das culturas do nível, esperar e colher para a despensa.
- **Criação**: o galinheiro (limpo ou sujo) com a limpeza, a coleta dos ovos e do leite, a chocadeira, os animais (alimentar com o milho ou o trigo da despensa, abater), a reprodução e a compra de animais, com a estrutura que cada um precisa.
- **Loja**: as máquinas e as estruturas, com o preço e o que a fazenda já tem.
- **Dois toques** em tudo que cobra ou não volta atrás: o primeiro mostra o valor, o segundo confirma. A cobrança tem a chave da operação no servidor, e as mensagens de erro vêm dele.

A **reprodução** (`POST /v1/farm/breed`) mostra o melhor casal de cada espécie entre os adultos: galinha e galo nas aves, dois porcos, dois do gado. O cruzamento gasta 1 milho ou trigo da despensa e o casal descansa 3 dias; o cartão mostra até quando. Os preços, tempos e riscos são provisórios, à espera do game designer.

**Testado no Editor** em 2026-12-13, sem comprar nada: o ícone na tela inicial, a tela sem fazenda com o catálogo real (10 culturas, 7 máquinas, 5 estruturas e 5 animais) e as três abas com uma fazenda de exemplo preenchida só no cliente (os canteiros nos quatro estados, a escolha da semente com a confirmação, o rebanho e a loja). O console ficou sem erros.

A reprodução foi testada em 2026-12-13 do mesmo jeito: o casal de aves pronto, com a confirmação, e o de porcos descansando. O corpo do pedido (`ids`, `avatar_id`, `food`) foi conferido, mas sem chamar o servidor.

### A fazenda no mapa

A fazenda (o slot da Prefeitura, no game-core) fica no sítio da área rural (região A3) que o jogador tem no world. Quem tem mais de um sítio tem a fazenda no primeiro (o de número menor). O lugar é só do cliente: o game-core não guarda onde a fazenda fica (`FazendaMapa.cs`).

- **Os sítios:** vêm do world (`GET /v1/world/me/lots`, os lotes que são da área rural), lidos ao entrar e a cada 60 s; depois de comprar um lote na ficha, lidos de novo na hora.
- **No sítio:** a casa da fazenda à esquerda da porteira e os 4 canteiros à direita, com a cor do estado de cada um: grama (sem arar), terra (arado), fileiras verdes (crescendo) e douradas (pronto para colher). Com as estruturas compradas, aparecem o galinheiro, o comedouro, a chocadeira, o chiqueiro (cercado, com lama) e o pasto (cercado, com bebedouro). Tudo é feito em código com o material base da região, sem modelo comprado, e refeito quando o estado muda.
- **A placa:** "FAZENDA" no sítio da fazenda, "VENDE-SE" no sítio à venda e só a área no sítio vendido (`RegiaoCidade.cs`).
- **A ficha do sítio:** no sítio da fazenda, "Sua fazenda" com o nível, os canteiros prontos e crescendo e a estação, e o botão "Ir à fazenda" (entra na rua na porteira e abre o app Fazenda, que só existe na rua). Sem a fazenda comprada, o botão leva ao sítio e abre o app para comprar. Num segundo sítio, a ficha diz onde a fazenda fica, com "Ver a fazenda".
- **O app Fazenda:** mostra o sítio da fazenda com "Ver no mapa" (volta ao mapa com a ficha aberta). Sem sítio, diz para comprar um (as placas VENDE-SE em volta da cidade).
- **Testado** no Editor com o sítio e a fazenda preenchidos só no cliente (comprar um sítio e a fazenda mexe no banco de teste): a fazenda com os 4 estados e as estruturas, a placa, a ficha, "Ir à fazenda" e "Ver no mapa". Sem sítio, a conta de teste fica sem fazenda no mapa.

### App Pet e o pet na rua

O app Pet (pata laranja) no celular usa as rotas do pet do game-core (E3.1; `Pet.cs` e `CelularPet.cs`). Quem decide é o servidor; o app só mostra e pede.

- **Sem pet:** a adoção no Pet Shop: gato ou cachorro, com o preço, e o nome (até 24 letras), por `POST /v1/avatars/:id/pet`.
- **Com pet:** o nível e o multiplicador do turno, a experiência até o próximo nível, a alimentação, a água e a felicidade de 0 a 5 e o aviso de pet triste. Os cuidados: ração, água e passeio; banho, tosa e hotel de 24 h. Os pagos vão por `POST /pet/services` com a chave de idempotência; água e passeio, de graça, por `POST /pet/actions`. No hotel (ou com um Pet Sitter), o app diz até quando.
- **Pet Sitters:** os da cidade com vaga, com a diária (`GET /v1/pet-sitters`), e deixar o pet com um por 24 h (`POST /pet/sitter`).
- **Morto:** enterrar, para adotar outro.
- **Quem é Pet Sitter** (a profissão) vê também o próprio atendimento: a diária (de 10 a 40 THALER), atender e parar, e os pets sob cuidado com o +20% no turno (`PUT /v1/avatars/:id/pet-sitter`).
- **Sem avatar:** o app diz para pegar um na aba Jogo.

**O pet na rua** (`PetNaRua.cs`): no street view, o gato ou o cachorro anda atrás do avatar, um pouco ao lado, no passo dele, e pula para perto se ficar a mais de 14 m. Some no mapa, no hotel, com o Pet Sitter e morto. Triste, anda devagar e de cabeça baixa. É feito em código com primitivas (o gato menor e laranja, o cachorro maior e marrom), sem modelo comprado, e lê o pet de novo a cada 60 s.

**Testado no Editor** em 2026-12-13, sem comprar nada: o ícone na tela inicial, a tela sem avatar, a adoção com o catálogo real (gato 50, cachorro 80), e com o pet preenchido só no cliente, os cuidados, o pet triste, o morto e o no hotel, o painel do Pet Sitter e o pet seguindo o avatar na rua. Adotar e os serviços cobram THALER no banco de teste: não foram feitos.

### App Eventos: o evento da semana, o GamePass e o futebol de botão

O app Eventos (estrela rosa) no celular usa as rotas do E3.10 do game-core (`Eventos.cs` e `CelularEventos.cs`). Quem decide é o servidor; o app só mostra e pede.

- **Eventos:**
  - o evento da semana, com o grupo de profissões, o ×1,2 no turno e as datas da semana (UTC, de segunda a domingo); se a profissão do avatar está nele, o cartão fica em destaque com o fator que vale no turno (`GET /v1/events?job=`);
  - o evento de data marcada em curso (Natal, Carnaval), com o fator junto com o da semana (até ×1,5), ou o próximo;
  - as 3 próximas semanas, com "sua profissão" na que for dela.
- **GamePass:**
  - a temporada, até quando vale, o nível com a barra e o que ele dá (corte de dano e ganho a mais);
  - subir para o próximo nível e para o máximo, pagando só a diferença em SCITY (`POST /v1/gamepass`);
  - os itens dos níveis, liberados ou com o nível que falta;
  - a loja da temporada: comprar (`POST /v1/gamepass/shop/:code`), "é seu" ou "só à venda no evento".
- **Futebol:** o campeonato mensal de futebol de botão (E3.3, `Campeonato.cs` e `CelularCampeonato.cs`):
  - o mês, o bolo e quanto falta para a disputa, que o servidor faz na virada do mês (UTC) (`GET /v1/championships/current`);
  - criar um time (`POST /v1/championships/current/teams`) ou entrar num com vaga (`POST …/teams/:id/members`), com dois toques: a inscrição custa THALER e não dá para sair do time;
  - o pódio do mês passado, a colocação do time do jogador e as regras, com o hash da semente do sorteio.
- **Dois toques** no que cobra SCITY: o primeiro mostra o valor, o segundo confirma. A chave da cobrança é o nível e o item, e o clique repetido não cobra de novo.
- **Sem login:** o calendário e a temporada aparecem; subir e comprar pedem para entrar no jogo.

**Testado no Editor** em 2026-12-13, sem comprar nada, com os eventos e a temporada de verdade do game-core: a semana da Comida (Agroweek), o Natal como próximo evento, as próximas semanas, o GamePass sem login e, com a sessão e a profissão (padeiro) preenchidas só no cliente, a profissão no evento, os botões de nível com a confirmação e a loja. Subir de nível e comprar cobram SCITY: não foram feitos.

### App Carro: agência, autoescola e corridas

O app Carro no celular usa as rotas do E3.5 do game-core (`Garagem.cs` e `CelularCarro.cs`). Quem decide é o servidor; o app só mostra e pede.

- **Meus carros:**
  - o carro na rua (dirigindo ou estacionado) e o "Chamar meu carro";
  - cada carro da conta com a situação em cores (em dia, alugado até, pane, na oficina, IPVA atrasado, gasto), a velocidade e a força de agora, o estado (cai com a idade), o valor, a recompra e o vencimento do IPVA e da revisão (`GET /v1/vehicles`);
  - as ações que valem para cada carro: correr, revisão, pagar o IPVA, oficina e vender para a agência.
- **Agência:**
  - a autoescola (`POST /v1/avatars/:id/license`): sem habilitação, com o curso em andamento ou habilitado. A sessão lê a habilitação do avatar (`license`);
  - os modelos (`GET /v1/catalog/vehicles`), com a velocidade, a força, a raridade, o preço e o aluguel, para comprar ou alugar por 3 dias (`POST /v1/vehicles`).
- **Corridas:** as regras (até 3 por dia, gasolina e os prêmios dos 3 primeiros), quantas já foram hoje e as últimas corridas da conta, com a posição, o prêmio e a pane (`GET /v1/races`). A corrida sai do cartão do carro (`POST /v1/vehicles/:id/races`), com o avatar da sessão como piloto.
- **Dois toques** no que cobra ou não volta atrás: o primeiro mostra o valor ("Confirmar · 80,00"), o segundo faz. Cada pedido leva a sua `Idempotency-Key`. Depois de cada ação, o app relê a garagem e o saldo, e o "Chamar" passa a ver o carro novo.
- **Mensagens:** as do próprio game-core (habilitação, energia, limite do dia, saldo).

**Testado no Editor** em 2026-12-14, com o game-core, o economy e o gateway locais, sem cobrar nada:
- com uma conta nova do `login:dev` (sem avatar e sem saldo): o catálogo de verdade (5 modelos, autoescola de 50, gasolina de 3, prêmios de 20/10/5), a autoescola pedindo avatar, "Sem saldo" nos botões da agência e nenhuma corrida;
- com carros e corridas preenchidos só no cliente: os cartões em cada situação (em dia, alugado, pane moderada, IPVA atrasado e gasto) com os botões que valem para cada um, o "Confirmar · 80,00" da revisão e a lista de corridas.

Comprar, alugar, pagar a autoescola e correr cobram THALER: não foram feitos.

### Outros jogadores no mapa e na rua

**Testado no Editor** em 2026-12-13, com dois jogadores de teste na sala do bairro 1 (um script com o SDK do Colyseus): a Bot Ana andando em círculo apareceu como avatar animado, com o nome, e o Bot Caio dirigindo um sedan apareceu como o carro azul, com o nome; no mapa, os dois viraram alfinetes. No sentido contrário, um observador na sala viu o Padeiro do Unity em `street`, na posição certa, e o rumo virou −1,57 rad quando o avatar olhou para o lado. O console ficou sem erros.

### Gestos capturados de atores (MC Sample)

O avatar CC0 fica parado de punhos fechados e conversa com um gesto só, de 3 s. O pacote grátis **MC Sample – Believable 3D Animations** (Mocap Central, Asset Store) melhora três movimentos:

| Movimento | Clipe do pacote | Onde aparece |
|---|---|---|
| Parado | `Stand_Idle_03_LookAround` (5 s) | O jogador, os outros jogadores e os pedestres |
| Conversar | `Stand_Conv_Talk_05_Generic` (15 s) | Os atendentes e os pedestres que conversam |
| Coçar o braço | `Stand_Idle_06_ScratchArm` (4,7 s) | 25% das paradas dos pedestres sem conversa (premissa) |

Andar, correr, pular e sentar continuam os da Universal Animation Library: o pacote não tem corrida, pulo nem cadeira, e o andar dele é gingado demais para a rua.

- `GestosMocap.cs` troca os clipes quando o avatar carrega. **Sem o pacote, ficam os clipes CC0** e nada mais muda.
- `ConverterMocap.cs` (Editor) passa os clipes humanoides para o esqueleto do avatar e grava clipes legados, a 15 quadros por segundo.

**Para instalar** (a licença da Asset Store não deixa redistribuir, então fica fora do git):
1. Adicione o pacote à conta Unity e baixe-o no Package Manager (*My Assets*).
2. Importe os três FBX da tabela, com o prefixo `MCU_am_`, e `rig_MCUnity.fbx`.
3. Mova os três para `Assets/_ThirdParty/MocapCentral/Clipes`, e o `rig_MCUnity.fbx` para `Assets/_ThirdParty/MocapCentral`.
4. Rode **SmartChainCity → Converter gestos (MC Sample)**.

### Pedestres nas calçadas

`Pedestres.cs` põe gente nas calçadas do street view, como o `pedestres.js` do mapa web. São pedestres do cliente, não jogadores: cada um sorteia os seus, e eles não vão pelo realtime.

- **Onde:** nascem numa célula de calçada da grade da `RuaViva`, entre 12 e 35 m do avatar, e somem passando de 45 m. Andam em linha reta e, quando a calçada acaba ou tem alguém na frente, viram o menor ângulo que dá (±30°, ±60°… até 180°). Às vezes param uns segundos, e às vezes conversam.
- **Corpo:** o manequim da UAL com a cor da roupa sorteada, sem sombra (só o avatar faz sombra).
- **Quantos:** seguem o FPS. Abaixo de 45 tira 4 (até ficar 4); acima de 55 põe 2 (até 24).
- **Travessia:** na ponta de uma faixa de pedestre, metade atravessa. Espera no meio-fio até não haver carro andando a menos de 12 m (desiste depois de 8 s) e cruza até a outra calçada. Enquanto atravessa, os carros do `Transito` param para ele (`Pedestres.NaRua` entra nos obstáculos).
- **Ponto de ônibus:** quem passa a menos de 2,5 m da frente de um ponto tem 40% de chance de esperar nele. Cada um fica num lugar da frente do abrigo, longe de quem já espera, e olha para a rua. Quando um ônibus da linha para no ponto com a porta da frente a menos de 10 m, quem espera anda até a porta e entra. Quem espera 45 s sem ônibus volta a andar.
- **Diferente da web, por ora:** na faixa com semáforo, o pedestre também só espera a rua ficar livre (os carros já param no vermelho).

**Testado no Editor** em 2026-12-13: 16 pedestres em frente ao Residencial; num cruzamento com 7 faixas, em 1 minuto, 6 atravessaram e 1 desistiu depois de esperar, e os carros perto de quem atravessava estavam freando (0,6 a 2,1 m/s). O FPS do Editor nesse cruzamento foi de 19 sem pedestres e 18 com eles. O console ficou sem erros.

**O ponto de ônibus, testado no Editor** em 2026-12-13 no Ponto 01 da Linha 1, com um script do Editor que levava pedestres para perto do ponto:
- Os pedestres esperaram na frente do abrigo, de frente para a rua.
- Quando um ônibus parou no ponto, andaram até a porta da frente e entraram. Em uns 10 minutos, 13 embarcaram, e 16 cansaram de esperar e voltaram a andar.
- O console ficou sem erros.

### Casas dos jogadores nos lotes

`ImoveisRua.cs` desenha as casas dos jogadores nos lotes do street view, como o `imoveis.js` do mapa web.

- **De onde vem:** a lista é do world, por bairro (`GET /v1/world/cities/:code/districts/:order/properties`), com o tipo, o nível e se a casa está pronta. O bairro é o do lote mais perto do avatar. A lista é refeita a cada 60 s ou quando o avatar muda de bairro, e entram as casas a até 250 m.
- **Modelo:** com o SCC Kit do world (`GET /v1/world/building-kit`, ADR-0018), a casa pronta é montada pelo projeto: o do dono (o vigente, que vem em `project` na lista do bairro) ou o pronto do tipo (T1, T2, T3), na frente do lote. As peças são geradas por código (`Obra/MontadorProjeto.cs`), sem modelo de fora. Só se o kit não vier, a casa usa o GLB de `.local/imoveis/house-t1/house-t1-unity.glb`, que fica fora do git e cresce 30%. A casa em obra é um tapume laranja.
- **No lote:** a casa fica na frente do lote, com a fachada a 4 m da divisa e de frente para a rua mais perto. Em lote pequeno, ela encolhe até ocupar 80% dele. A casa tem colisor, então o avatar não a atravessa. Um caminho de concreto de 2,4 m liga a porta à calçada e para no meio-fio.
- **Na porta:** a menos de 3,5 m da porta aparece "E Entrar". O E (ou um clique no aviso) pergunta ao world se o avatar pode entrar (`GET .../lots/:id/visit`). Entram o dono, o morador e os convidados, e o avatar vai para dentro da casa ou do prédio. Para quem não pode entrar, aparece o motivo, como "Este imóvel é de outra pessoa: só entra quem ela convidou".
- **Dentro:** veja "A casa por dentro", "O prédio por dentro" e "A visita", abaixo.

### Modo obra: editar a casa (ADR-0018, fase 1)

`Obra/ModoObra.cs` deixa o dono editar a casa pronta do lote dele, no próprio lugar, com as peças do SCC Kit. O world mede, confere e cobra; o cliente só desenha.

- **Abrir:** de pé no lote da sua casa pronta (T1, T2 ou T3), aparece "O: modo obra". O O abre. O avatar fica parado, e a câmera gira em volta da casa: botão direito arrastando gira, a roda aproxima. O Esc sai.
- **Forma da casa:** controles deslizantes de largura e profundidade (de 1 a 8 vãos de 3 m) e de andares (de 1 a 6; o gabarito corta). Há botões para a parede, as esquadrias, o telhado (duas águas, quatro águas, laje com platibanda), as telhas e, nas zonas mista e comercial, o térreo comercial. As setas movem a planta de 0,5 em 0,5 m, e Q/E giram de 15 em 15°.
- **Peças na fachada:** o clique escolhe a célula, que fica marcada em azul. Shift + botão direito troca a forma: parede, pilastra, janelas, sacada, portas, garagem e, no comércio, vitrine e entrada. Ctrl + botão direito troca o material. Alt + botão direito troca o extra: toldo, floreira ou marquise. Os botões Forma, Material e Extra do painel fazem o mesmo. Ctrl+Z e Ctrl+Y desfazem e refazem.
- **Controle:** a cruz escolhe a célula, LB/RB trocam a fachada, X troca a forma, Y o material, e B sai.
- **Dia e noite:** o L, ou o botão do painel, mostra a casa ao meio-dia ou às 21 h, só na tela. Parte das janelas acende à noite pelo `JanelasNoite`. Ao sair, o relógio do jogo volta ao que era.
- **Orçamento:** meio segundo depois de cada mudança, o world orça (`POST .../project/quote`). O painel mostra:
  - o recuo (o jardim na frente da fachada, com o recuo da zona, e 1,5 m nos lados e nos fundos), a altura, a área e os triângulos, com ✔ ou ✘;
  - as medidas e o preço do projeto;
  - quanto a obra cobra: a diferença para a casa atual mais a taxa. Os valores são provisórios.

  A planta fica verde quando cabe no recuo e vermelha quando não cabe, e as divisas do lote aparecem em branco.
- **Salvar e construir:** "Salvar rascunho" guarda sem cobrar (`PUT .../project/draft`), e o rascunho volta na próxima vez. "Construir…" só fica ativo com tudo ✔. Ele pede confirmação com o valor e cobra em THALER (`POST .../project/build`). A casa nova aparece para todos na próxima leitura do bairro. "Voltar à atual" descarta as mudanças.
- **Ainda não:** o interior continua o da Casa T1, qualquer que seja o projeto. As peças têm cor lisa, sem textura. Não há LOD nem exportação, que ficam para as fases 3 e 4.

**Testado no Editor** em 2026-12-14, no lote 57044, com o world do `main` numa segunda porta e um token local do dono:
- a T1 pronta foi montada pelo kit, de frente para a rua, com o caminho até a porta; às 21 h, as janelas acendem;
- o modo obra abriu, orçou a cada mudança e recusou um material fora do kit;
- a casa foi editada para 2 andares, tijolo, quatro águas, porta, toldo e janela dupla, e ficou toda ✔;
- o rascunho foi salvo sem cobrança; a obra cobrou 1.550 THALER (`project_build` no ledger), virou a versão 1, e a casa nova apareceu na rua;
- com a regra nova de recuo (#251), a T1 pronta passa no 57044 (frente 4,07 m, lados 3,2 m) e a T2 no 56384 (frente 4,12 m, lados 1,9 m);
- o console ficou sem erros.

### Modo obra: prédios (ADR-0018, fase 2)

- **Prédio do projeto:** de pé num lote seu **sem casa** nas zonas mista ou comercial, aparece "O: modo obra (projetar o prédio)". O O abre com o projeto pronto da zona: `loja` no misto, com 3 andares, e `predio` no comercial, com 8. Os dois têm térreo comercial de vitrines. O controle de andares vai até 20, e o gabarito da zona corta. A câmera se afasta conforme a altura.
- **Cobrança:** a primeira obra cobra o prédio inteiro, sem a taxa de reforma. Depois disso, cada reforma cobra a diferença mais a taxa, como na casa.
- **Outorga:** acima do coeficiente, a linha da área fica com ⚠, em âmbar, e não com ✘. O painel mostra a outorga onerosa em SCITY e a área já paga no lote. A confirmação avisa que a outorga é cobrada antes do THALER.
- **Erros:** SCITY insuficiente, prédio com unidades (a reforma não muda a planta) e lote com prédio GLB têm mensagem própria.
- **Na rua:** a lista do bairro traz os prédios do projeto em `projects`, e o `ImoveisRua` os desenha pelo projeto, como as casas.

**Conferido** em 2026-12-14 só na compilação: os 91 scripts de runtime compilam com o Roslyn do Unity 6000.3 contra as DLLs do projeto. **Não foi testado no Play**, porque o jogador de teste não tem lote misto nem comercial; o world da fase 2 está testado no `services/world`.

### Exportar o projeto (ADR-0018, fase 3)

- **No jogo:** "Baixar GLB", no painel do modo obra, grava o projeto em edição como GLB, pelo glTFast em tempo de execução. O arquivo vai para `Projetos/lote-<n>-projeto.glb`, na pasta de dados do jogo (`Application.persistentDataPath`), e o aviso mostra o caminho. O centro da planta fica na origem, com a frente virada para −z. As peças são próprias, então o jogador pode levar o próprio prédio para o Blender.
- **No Editor:** em `Editor/MontarProjeto.cs`, o menu **SmartChainCity > Projeto** tem duas opções:
  - **Prefab de um projeto (JSON)…:** lê o projeto puro ou a resposta do world (`project.project` ou `draft.project`). Monta o prefab em `Assets/Projetos/<nome>/`, com as malhas e os materiais salvos como assets, uma caixa de colisão por andar e outra no telhado.
  - **FBX de um projeto (JSON)…:** usa o FBX Exporter oficial (`com.unity.formats.fbx`). O pacote não é dependência do projeto: a ferramenta o acha por reflexão e, sem ele, diz como instalar.
- Por código: `MontarProjeto.Prefab(json, nome)` e `MontarProjeto.Fbx(json, destino)`, com `script run`.

**Testado no Editor** em 2026-12-14 com o pronto `predio` do kit (8 andares):
- o prefab saiu com 15 × 12 m, 26,5 m de altura, 5.330 triângulos, 5 malhas (uma por material) e 9 colisores;
- sem o FBX Exporter instalado, o FBX devolveu o aviso de instalação;
- no Play, o exportador do modo obra gravou um GLB de 548 KB, que o glTFast reimportou com 5 malhas e 5 materiais.

O `glTFast.Export` não tem referência automática, então o "Baixar GLB" também acha o exportador por reflexão. Num build com remoção de código (managed stripping), pode ser preciso um `link.xml` para preservá-lo.

### Texturas do kit (ADR-0018, fase 4)

O `KitObra.MaterialUnity` põe a textura CC0 de cada material, carregada de `Resources/Obra/Texturas` e repetida pelos metros que a imagem cobre: reboco 2 m, tijolo 1,4 m, concreto 3 m, madeira 1,5 m, telha cerâmica 2,5 m e telha cinza 1,5 m. O reboco e o concreto são tingidos pela cor do material. As fontes estão no `LICENCAS.md` da pasta, e as cópias saem do `tools/scc-builder/bin/kit-texturas.js`. Esquadrias, vidro e lona continuam com a cor lisa.

**Testado no Editor** em 2026-12-14: a T2 de tijolo e o `predio` de concreto, fotografados por uma câmera de teste, saem com as texturas na escala certa. Os `.meta` das imagens são os que o Unity gerou: um `.meta` mínimo, feito à mão, era importado como cubemap.

### A casa por dentro

`InteriorCasa.cs` monta o interior da Casa T1 como o `interior-casa.js` do mapa web: a mesma planta, com a mesma escala da casca (1,3). Fica longe da cidade, como o salão do banco e o Residencial. Ao sair, o avatar volta para a porta, de frente para a rua.

- **Planta:** o térreo tem a sala de estar, a entrada com a escada, o lavabo e a garagem. O 1º andar tem a sala de TV, o hall e a cozinha com a mesa de jantar. O 2º andar tem a suíte, o banheiro e o escritório com a cama de solteiro. A escada é em U, com 14 degraus por lance.
- **Colisão:** colisores nas paredes, nos móveis e nos degraus, no lugar da grade por andar da web. As portas de dentro começam fechadas e seguram o avatar. O E abre e fecha a porta, mas não fecha com o avatar no vão.
- **Sentar:** o E senta nos sofás, nas poltronas e nas cadeiras da mesa e do escritório. Andar ou clicar para andar levanta.
- **Pontos de uso:** usam as regras do game-core pelos modelos do celular (`Mercado.cs` e `Moradia.cs`).
  - A geladeira come da despensa e o fogão cozinha, com os três alimentos que têm mais unidades.
  - A cama de casal tem dormir 8 h e cochilar 4 h. A de solteiro só tem o cochilo.
  - O banheiro, a pia e o lavabo têm as atividades de higiene.
  - Só o dono e o morador usam a casa. O convidado vê "só o dono e o morador usam a casa".
- **Na tela:** no alto aparecem o nome da casa e o andar. Embaixo aparece o aviso do ponto mais perto, como "Abrir a porta", "Sentar no sofá" ou "Sair da casa".
- **Diferente da web, por ora:** as janelas e o portão da garagem não abrem, e não dá para deitar na cama (o sono escurece a tela, como no Residencial). A câmera fica perto do avatar nos cômodos pequenos.

**Testado no Editor** em 2026-12-13 na Casa T1 do lote 57044. Para o teste, entrei por um script do Editor, sem a visita do world, porque a conta de teste não é dona nem convidada de nenhuma das duas casas do banco local.
- O avatar subiu a pé os dois lances da escada até o 2º andar.
- A porta fechada do escritório parou o avatar antes da parede. Depois do E, a porta abriu e ele passou.
- O avatar sentou na poltrona da sala, e o clique para andar o levantou.
- Como convidado, a cama mostrou "só o dono e o morador usam a casa". Como dono, a geladeira mostrou a despensa vazia e o banheiro mostrou a higiene e as quatro atividades. Nenhum botão de ação foi apertado.
- "Sair da casa" levou o avatar de volta à porta, do lado de fora.
- O console ficou sem erros.

### Denunciar um prédio (E3.12)

Na porta de um prédio, o U ("Ver o prédio") abre o app Casa nele. Em "Denunciar este prédio", o jogador escolhe o motivo e pode escrever um comentário. O atalho não aparece no prédio do próprio jogador nem no que é feito só de peças do catálogo.

A Prefeitura analisa na tela do world (`/moderacao`). Se ela esconder o modelo, a rua troca o prédio por um volume simples em até 60 s, e o dono lê o motivo no cartão do prédio, na aba Prédios.

Se ela remover o prédio, ele some da rua em até 60 s. Na aba Prédios, o construtor vê o cartão "Removido" com o motivo, e quem tem dinheiro a receber (construtor, dono de unidade ou inquilino) vê a lista "Devoluções", com o valor e se já foi pago.

### O prédio por dentro

`InteriorPredio.cs` (a outra parte do `InteriorCasa`) monta o interior dos prédios dos jogadores: os do SCC Builder e os do modo construção. A resposta da visita (`GET .../lots/:id/visit`) traz em `building` os andares, as unidades e a porta que o jogador abre.

- **Quem entra:** o dono do prédio, quem comprou ou aluga uma unidade e os convidados do dono. A placa da porta fica verde nas unidades que o jogador abre. Nas outras aparece "porta trancada".
- **Portas:** a unidade alugada só abre para o inquilino. A livre abre para quem a controla: o dono dela, ou o construtor enquanto não vendeu. Os convidados do dono do prédio entram nas que ainda são dele, só para olhar.
- **Saguão:** a portaria, as caixas de correio, o sofá e a porta de vidro. Ali o E sai para a rua.
- **Elevador:** o E chama. Dentro da cabine, o painel tem os andares, e um ponto marca os das suas unidades. O andar novo é montado com a porta fechada, e só existe um andar por vez.
- **Andar:** o corredor tem até 20 portas, o máximo do servidor. O apartamento tem sala, cozinha, quarto e banheiro, com os mesmos pontos de uso da casa (geladeira, fogão, cama e banheiro). A unidade comercial é uma sala com mesas. Cada unidade só é montada quando a porta dela abre pela primeira vez.
- **Prédio sem unidades:** os andares são abertos, com mesas de trabalho.
- **Os outros:** o prédio inteiro é uma sala do realtime, com um chat só. Cada um vê quem está no mesmo andar. Quem está numa unidade que você ainda não abriu não aparece.
- **Premissas:** a planta não segue o modelo do construtor, que só tem a casca, e as unidades têm o mesmo tamanho por dentro, qualquer que seja a área.

O Esc dentro de qualquer interior volta ao mapa em cima da porta por onde o avatar entrou.

### A visita (a sala do interior)

`SalaInterior.cs` liga a casa à sala `interior` do realtime, uma por lote, como o `interior-mp.js` da web. Ela usa o mesmo cliente mínimo do Colyseus do chat do bairro.

- **Quem entra:** o dono, o morador e os convidados. O realtime pergunta ao world com o token do jogador. Sem convite, o painel avisa "Sem convite para a sala desta casa: os outros não aparecem".
- **O que vai e vem:** a cada 150 ms, o avatar manda onde está, no espaço do modelo da casa, com o andar (`level`), o rumo e a pose (`idle`, `walk`, `run` ou `sit`). Depois pergunta `peers` e recebe os outros.
- **Os outros:** aparecem com o avatar e o nome em cima, e o dono leva "(dono)". Cada um anda, para ou fica sentado no próprio andar. Na escada, o avatar fica no degrau.
- **Painel "Aqui dentro":** mostra quantos estão na casa, quem está com você, as últimas falas e o campo do chat (Enter envia). O chat tem a mesma moderação do bairro.
- **No realtime:** a sala ganhou o campo `level` (o andar, de 0 a 7) e a mensagem `peers`, como a do bairro. O mapa web, que lê o estado da sala, continua igual.

**Testado no Editor** em 2026-12-13 na Casa T1 do lote 57044, com um bot que entrou na sala como o dono. O bot usou um token local assinado no teste, e o Unity usou outro token do dono, pelo mesmo caminho.
- Com o token da conta de teste, que não é convidada, a sala recusou, e o painel mostrou o aviso.
- Com o token do dono, o painel mostrou "Aqui dentro: 2 pessoas" e "Com você: Bot Dona (dono)".
- O bot apareceu andando na sala de estar e depois sentado no sofá, de frente para a mesa de centro.
- O chat foi nos dois sentidos: o Unity recebeu "Oi! Bem-vindo à casa." e o bot recebeu "Oi, Dona! Casa linda.".
- Quando o bot saiu, o painel voltou a "1 pessoa".
- O console ficou sem erros. No realtime, o vitest passou 24 testes (2 pulados, como antes).

**Testado no Editor** em 2026-12-13, na Casa T1 do lote 57044 (bairro 195), uma das duas casas prontas do banco local. A casa apareceu de frente para a rua, com o caminho até a calçada. Na porta apareceu "E Entrar: Casa T1". A conta de teste, que não é dona da casa, recebeu "Este imóvel é de outra pessoa". O console ficou sem erros.

### Noite mais clara

- Postes: 8 luzes de verdade (eram 6) perto do avatar, com intensidade 24 e alcance de 34 m; o painel de LED brilha mais e a mancha de luz no chão ficou mais forte (`_Forca` 0,62).
- Faróis: o brilho das lâmpadas dobrou; o farol do carro do jogador ilumina 55 m com intensidade 16; com o farol aceso, todo veículo pinta uma mancha de luz no asfalto à frente (a mesma `PocaDeLuz` dos postes).
- Luz da noite: a luz ambiente e a da lua subiram um pouco (`CeuCidade`, `CicloDia`).
- Janelas acesas (`JanelasNoite.cs`): à noite os vidros acendem em 4 s. Na Prefeitura, uma grade de janelas sorteadas (40% acesas, uma ou outra com a luz fria da TV); no Residencial, a recepção e cerca de 45% dos quartos; na agência do banco, os vidros do modelo.

## Onde colocar os assets

| O que é | Onde | No git? |
|---|---|---|
| **Comprado** (CGTrader e outras lojas), licença Royalty Free | `SmartChainCity/Assets/_ThirdParty/CGTrader/<Categoria>/<NomeDoModelo>/` | **Não** (licença sem redistribuição, ADR-0017) |
| **Grátis da Unity Asset Store** (Standard Unity Asset Store EULA) | `SmartChainCity/Assets/_ThirdParty/<Categoria>/` (os veículos: `_ThirdParty/Veiculos/`) | **Não** (a licença não permite redistribuir) |
| **CC0** (Kenney, Quaternius, Poly Haven, ambientCG) | `SmartChainCity/Assets/Art/CC0/<Fonte>/` | Sim |
| **Próprio ou encomendado** com cessão de direitos (o SCC Kit, o que pode ser vendido e virar NFT) | `SmartChainCity/Assets/Art/SCCKit/<Categoria>/` | Sim |
| **Original pesado** baixado da loja (zip, `.max`, `.blend`, `.c4d`) | `.local/assets-brutos/<loja>/` na raiz do repositório, fora do Unity | Não |
| GLB carregado **em tempo de execução** (avatar, prédios de construtores) | `SmartChainCity/Assets/StreamingAssets/` | Só o que for CC0 ou próprio |

**Categorias** já criadas em `_ThirdParty/CGTrader/`: `Veiculos`, `MobiliarioUrbano`, `Casas`, `Predios`, `Interiores`, `Vegetacao`, `Pessoas` e `Aeroporto`.

**Cada modelo numa pasta,** com:
- os arquivos que o Unity importa: `.fbx` (preferido), `.obj`, `.glb` ou `.gltf` (pelo glTFast), e as texturas em `.png`, `.jpg` ou `.tga`;
- um `LICENCA.txt` com o tipo de licença (só **Royalty Free**; nada de **Editorial**, como carro com marca), o link do produto e a data da compra.

**Cuidados ao importar:**
- **Arquivos fora do Unity:** `.max`, `.c4d` e `.blend` não vão para `Assets/`. O Unity não lê `.max` nem `.c4d`, e só lê `.blend` com o Blender instalado. Exporte FBX do programa de origem e guarde o original em `.local/assets-brutos/`.
- **Material:** o do FBX entra como material padrão. No URP, converta para `Universal Render Pipeline/Lit` (Inspector do modelo → aba *Materials* → *Extract Materials*, ou o conversor do URP). Material de V-Ray ou Corona não funciona em tempo real e precisa ser refeito em PBR.
- **Escala:** confira no Inspector (*Model* → *Scale Factor*) que 1 unidade = 1 m. Um carro tem ~4,5 m, e uma porta, ~2,1 m.
- **Tamanho:** modelo de cenário de até ~20 mil triângulos (carro, banco, poste), prédio de até 300 mil (doc 13), texturas de até 2048 px.

O build legado 0.0.23 (`C:\SmartChainCity\scc_web`) não tem projeto-fonte e não é a base.

Os builds **não** são versionados aqui; o CI publica no CDN. Os modelos comprados (CGTrader) ficam fora do git.
