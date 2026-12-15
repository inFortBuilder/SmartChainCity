# Biblioteca do editor: peças realistas candidatas (CC0)

A biblioteca do editor de projetos (ADR-0018, fase 4) mostra o SCC Kit: peças
geradas por código e texturas CC0. Este documento lista os modelos **CC0** que
podem virar peças mais realistas do kit. Cada download precisa de aprovação.

Em 2026-12-15 entraram, como piloto só no editor web, `rollershutter_window_01`,
`rollershutter_door`, `planter_box_01` e `industrial_wall_lamp` (ver
`public/kit/modelos/LICENCAS.md`). Os demais continuam candidatos.

## Por que não a Unity Asset Store

Os modelos grátis da Asset Store seguem a _Standard Unity Asset Store EULA_. A
seção 2.2.1.1 proíbe, sem autorização expressa do autor:

- **(c)** monetizar um asset num produto cujo propósito principal é criar
  conteúdo do usuário. O editor cobra THALER por peça.
- **(f)** usar assets em representação digital de valor, propriedade ou
  direitos. O prédio construído vira BuildingNFT.

Há mais dois motivos:

- o editor web exporta GLB, o que distribuiria o modelo fora do jogo;
- a regra do monorepo deixa conteúdo de terceiros fora do git.

Um pacote da Asset Store só entra com autorização escrita do autor, e só no
Unity, como decoração.

## Candidatos do Poly Haven (CC0)

Licença: CC0, domínio público, sem atribuição obrigatória
(polyhaven.com/license). Levantado pela API pública
(`api.polyhaven.com/assets?t=models`) em 2026-12-15. A coluna de triângulos
traz o `polycount` da API.

| Modelo Poly Haven                                           | Triângulos       | Encaixe no kit                                            | Trabalho antes de entrar                                                             |
| ----------------------------------------------------------- | ---------------- | --------------------------------------------------------- | ------------------------------------------------------------------------------------ |
| `rollershutter_window_01`, `_02`, `_03`                     | 1.104 a 1.120    | fachada: janela com persiana de enrolar                   | escalar para o vão de 3 m e recortar no módulo da janela                             |
| `rollershutter_door`                                        | 1.104            | térreo: porta de enrolar (loja, garagem)                  | escalar para 3 × 3,5 m (térreo residencial) e 3 × 4,5 m (comercial)                  |
| `planter_box_01`, `_02`, `_03`                              | 8.094 a 13.112   | extra: floreira realista                                  | reduzir para menos de 1.500 triângulos (Decimate no Blender)                         |
| `exterior_aircon_unit`                                      | 18.986           | extra: ar-condicionado de parede (novo)                   | reduzir para menos de 1.000 triângulos; peça nova no catálogo do world, com preço    |
| `industrial_wall_lamp`                                      | 4.446            | extra: luminária de fachada (novo); acesa no modo noite   | reduzir; ligar o material emissivo ao `noite()` do montador                          |
| `modular_metal_gutter`                                      | 16.490           | cobertura: calha e condutor                               | cortar em módulos de 3 m                                                             |
| `modular_fire_escape`                                       | 11.322           | fachada a partir do 1º andar: escada de incêndio (prédio) | um módulo por andar; conta como sacada para o recuo                                  |
| `modular_urban_apartments_facade`, `modular_factory_facade` | 118 mil, 175 mil | referência de proporção e material                        | pesadas demais para peça, porque o lote inteiro aceita 300 mil; servem de referência |

As texturas desses modelos já vêm em PBR (cor, normal, rugosidade). A peça do
kit usa só a cor, para o editor web, e o mapa normal, no Unity.

## Outras fontes CC0

- **ambientCG:** só texturas e materiais PBR CC0, como mais rebocos, pedras,
  azulejos de fachada e pisos. Mesmo fluxo de `bin/kit-texturas.js`.
- **Kenney** e **Quaternius:** modelos CC0, mas no estilo low poly. Não são
  realistas.

## Como uma peça entra

1. Você aprova o download (nome, fonte, tamanho).
2. O original fica em `.local/` (fora do git). A peça reduzida, com o
   `LICENCAS.md`, vai para `public/kit/` e para o Unity.
3. O world ganha a peça no catálogo do `building-kit`, com preço e
   triângulos. O preço é do servidor (ADR-0002).
4. O montador do editor e o `KitObra.cs` carregam o modelo no lugar da caixa
   gerada por código, com a mesma caixa de encaixe.
