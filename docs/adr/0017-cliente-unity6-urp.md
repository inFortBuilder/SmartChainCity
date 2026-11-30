# ADR-0017 — Cliente do jogo em Unity 6 (URP) para web, PC e console

- **Status:** Aceito (decisão do responsável pelo produto em 2026-11-29)
- **Data:** 2026-11-29
- **Substitui:** [ADR-0009](0009-cliente-web-nativo.md). Substitui também a parte de render do [ADR-0015](0015-render-realista-e-biblioteca-3d.md); as regras de licença do ADR-0015 continuam valendo.
- **Trilhas afetadas:** client · tools · infra · legal · econ

## Contexto
O resultado gráfico do protótipo Three.js (`docs/proposta-cidade-realista/`) não atende o que o produto quer agora: um jogo de mundo aberto realista, no gênero de GTA, com versões para **web, PC e console**. O plano é usar modelos comprados na [CGTrader](https://www.cgtrader.com/). O ADR-0009 escolheu o Three.js pelo download pequeno e pelo GLB nativo, mas o Three.js não tem caminho para console. O ADR-0015 tentou chegar ao realismo no próprio Three.js.

Pesquisa feita em 2026-11-29 (fontes no fim):

| | Unreal Engine 5 | Unity 6 (URP) |
|---|---|---|
| Visual realista de mundo aberto | Melhor (Lumen, Nanite, World Partition) | Bom. O HDRP entrou em manutenção em 2026; o foco da Unity é o URP |
| PC e console | Sim | Sim |
| Web | Sem exportação oficial. A Epic só oferece Pixel Streaming, que roda o jogo numa GPU no servidor, por jogador | Sim, pelo URP: WebGPU (experimental no 6.1, opcional no 6.6, segundo notícias) e WebGL 2 |
| Uma base de código nas 3 plataformas | Não (a web precisaria de streaming) | **Sim** |

## Opções consideradas
1. **Unreal 5 em PC e console, e a web à parte** (cliente leve ou Pixel Streaming). Tem a melhor imagem, mas são dois clientes, e a web paga GPU por jogador.
2. **Unity 6 com URP nas três plataformas.** Um projeto só, com níveis de qualidade por plataforma. A imagem fica abaixo da Unreal, mas acima do Three.js, com ferramentas maduras (editor, física, navmesh, animação, Addressables).
3. **Manter o Three.js** (ADR-0009 e ADR-0015). Não chega ao console nem ao visual pedido.

## Decisão
**Opção 2: Unity 6 com o URP**, um só projeto em `client-unity/` para web, PC e console.

- **Pipeline:** URP em todas as plataformas. O HDRP não roda na web e está em manutenção.
- **Versão:** a LTS mais recente do Unity 6 no dia da instalação. O build web usa WebGPU quando a versão escolhida o trouxer como suportado; senão, WebGL 2. Os limites do WebGPU devem ser conferidos na documentação da versão.
- **Qualidade por plataforma** (perfis do URP):
  - **PC alto:** Deferred+ ou Forward+, Adaptive Probe Volumes, SSAO, sombras em cascata, pós-processamento (tone mapping ACES, bloom), céu e neblina volumétrica;
  - **Console:** o mesmo perfil, com a resolução e os efeitos ajustados para 30 ou 60 FPS;
  - **Web:** texturas menores, menos luzes em tempo real, mais luz assada, e streaming de conteúdo por região com Addressables.
- **O backend não muda.** O cliente Unity fala com os mesmos serviços (`world`, `game-core`, `economy`, `realtime`, `gateway`) por REST e WebSocket ([ADR-0005](0005-multiplayer-colyseus.md), [ADR-0008](0008-tempo-real.md)).

## Consequências
- **O protótipo Three.js fica como referência e ferramenta.** As regras de jogo já testadas nele (rua e calçada, imóveis, interior da casa, celular, EWgo, ônibus) viram a especificação do cliente Unity. O SCC Builder continua no Node para validar e otimizar os prédios dos construtores, e o Unity os carrega em tempo real com o **glTFast**. Os 60 FPS e o download de 2,5 MB do spike E0.9 deixam de valer: o build Unity é maior, e as metas novas saem do primeiro build.
- **Modelos da CGTrader:**
  - Só a licença **Royalty Free**, que permite uso comercial em jogo sem royalty. A licença **Editorial** (modelos com marca registrada, como carros reais com logotipo) **não entra no jogo**: os carros precisam ser genéricos ou sem marca.
  - Vale o ADR-0015: **não vender nem repassar** o modelo ao jogador e não colocá-lo dentro de NFT. Os modelos comprados são cenário do jogo; o que se vende continua sendo o SCC Kit (CC0 e peças encomendadas com cessão de direitos).
  - O Unity empacota os modelos no build e em AssetBundles, que não são o GLB aberto do navegador. Isso atende melhor à exigência de "formato proprietário" das licenças de lojas como a CGTrader. O parecer jurídico (E0.8) confirma antes da primeira compra.
  - Os arquivos comprados ficam fora do git (`.local/` ou armazenamento de assets), como já é feito com os modelos de licença não confirmada.
- **API da CGTrader:** existe, com OAuth 2.0, busca e filtros, compra e download em lote ([developers](https://www.cgtrader.com/developers), [docs](https://api.cgtrader.com/docs/overview.html)). O acesso é pedido pelo dono da conta, e as credenciais ficam no `.env` local, fora do git. Com elas, uma ferramenta em `tools/` busca os candidatos e monta a lista para aprovação: licença Royalty Free, polígonos, PBR, LODs, FBX ou glTF, preço. A compra é sempre aprovada por pessoa.
- **Console:** exige o cadastro nos programas de desenvolvedor da Sony (PlayStation Partners) e da Microsoft (ID@Xbox). Os kits e os módulos de plataforma do Unity ficam sob contrato de sigilo, fora do repositório público.
- **Custo:** o MVP deixa de ser só local e gratuito na parte de conteúdo: os modelos são pagos, e a licença do Unity Personal tem limite de receita (acima dele, Unity Pro). A infraestrutura continua local até a validação.
- **Docs a atualizar:** o doc 05 §3 já previa Unity 6; o doc 08 e a trilha `docs/desenvolvimento/trilha-client-unity.md` passam a valer de novo, com o URP; o ROADMAP ganha o épico do cliente Unity.
- **Escopo realista:** um recorte da cidade (um bairro de Pittsburg) com qualidade alta, e não a cidade inteira de uma vez. O gênero é a referência; nada de nomes, personagens, mapas ou visual copiados de jogos existentes.

### Primeiros passos
1. **Pelo responsável:** instalar o Unity Hub e o Unity 6 LTS com os módulos Web e Windows (os de console vêm depois, pelos programas de desenvolvedor), entrar com a conta Unity e pedir o acesso à API da CGTrader.
2. Criar o projeto em `client-unity/` com URP e os três perfis de qualidade, mais um `.gitignore` do Unity (sem `Library/`, `Temp/` nem builds).
3. Montar uma cena de teste: um quarteirão de Pittsburg com os dados do `world` (lotes e ruas), o avatar andando, um carro, um prédio GLB carregado pelo glTFast e o dia e a noite.
4. Medir no PC de desenvolvimento e no navegador (WebGPU e WebGL 2) e fixar as metas de FPS e de download.
5. Fazer a ferramenta de busca da CGTrader e a primeira lista de modelos (ruas, calçadas, carros genéricos, mobiliário urbano, uma casa) para aprovação.

## Fontes (lidas em 2026-11-29)
- [CGTrader for Developers](https://www.cgtrader.com/developers)
- [Conector CGTrader (Microsoft)](https://learn.microsoft.com/en-us/connectors/cgtrader)
- [Licença Royalty Free vs Editorial (CGTrader)](https://help.cgtrader.com/hc/en-us/articles/360015193418-What-is-the-difference-between-Royalty-Free-and-Editorial-licenses)
- [Uso justo da assinatura CGTrader](https://www.cgtrader.com/pages/subscription-fair-use-policy)
- [WebGPU experimental no Unity 6.1](https://discussions.unity.com/t/public-access-to-webgpu-experimental-in-unity-6-1/1572462)
- [Unity 6.6 e WebGPU](https://alternativeto.net/news/2026/9/unity-6-6-adds-webgpu-build-analysis-and-coreclr-prep/)
- [Estratégia de pipelines da Unity para 2026](https://80.lv/articles/unity-unveils-2026-render-pipelines-strategy/)
- [HDRP no WebGPU (fórum da Unity)](https://discussions.unity.com/t/unity-6-hdrp-on-webgpu/1540460)
- [UE5 e WebGPU (fórum da Epic)](https://forums.unrealengine.com/t/webgpu-for-unreal-engine-5-5-6-and-5-7-support/2693960)
- [Exportação HTML5 da Unreal](https://www.summerengine.com/make-great-games/unreal-engine-html5-export.md)
