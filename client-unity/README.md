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
- `CicloDia.cs`: o sol gira com a hora, com 1 h de jogo a cada 10 s. À noite fica a luz da lua; N acelera o tempo.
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

## Onde colocar os assets

| O que é | Onde | No git? |
|---|---|---|
| **Comprado** (CGTrader e outras lojas), licença Royalty Free | `SmartChainCity/Assets/_ThirdParty/CGTrader/<Categoria>/<NomeDoModelo>/` | **Não** (licença sem redistribuição, ADR-0017) |
| **CC0** (Kenney, Quaternius, Poly Haven, ambientCG) | `SmartChainCity/Assets/Art/CC0/<Fonte>/` | Sim |
| **Próprio ou encomendado** com cessão de direitos (o SCC Kit, o que pode ser vendido e virar NFT) | `SmartChainCity/Assets/Art/SCCKit/<Categoria>/` | Sim |
| **Original pesado** baixado da loja (zip, `.max`, `.blend`, `.c4d`) | `.local/assets-brutos/<loja>/` na raiz do repositório, fora do Unity | Não |
| GLB carregado **em tempo de execução** (avatar, prédios de construtores) | `SmartChainCity/Assets/StreamingAssets/` | Só o que for CC0 ou próprio |

**Categorias** já criadas em `_ThirdParty/CGTrader/`: `Veiculos`, `MobiliarioUrbano`, `Casas`, `Predios`, `Interiores`, `Vegetacao` e `Pessoas`.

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
