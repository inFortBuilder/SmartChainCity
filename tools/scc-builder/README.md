# SCC Builder — conversor e validador de prédios da Smart Chain City

![versão](https://img.shields.io/badge/SCC%20Builder-v0.1.0-00f0ff?style=for-the-badge)
![Three.js](https://img.shields.io/badge/Three.js-r170-purple?style=for-the-badge)
![PHP](https://img.shields.io/badge/PHP-8.1+-blue?style=for-the-badge)
![Node](https://img.shields.io/badge/Node-18+-green?style=for-the-badge)

> Converte projetos arquitetônicos (FBX, OBJ, DAE, GLB…) no **GLB "preset
> SCC"** que o jogador-construtor sobe no lote, e confere o modelo contra as
> regras do lote: recuo, gabarito, coeficiente de aproveitamento e orçamento
> de triângulos ([doc 13 §4–§5](../../docs/13-cidade-realista-construtores.md)).

> **Estado: v0.1.0, em desenvolvimento no monorepo** — ainda não publicado em
> nenhum ambiente. Derivado do Convert3D v2.8.0, sem vínculo de código em
> tempo de execução, de identidade nem de armazenamento com a aplicação de
> origem.
>
> **Pendente antes de publicar:** confirmar por escrito a titularidade do
> código do Convert3D para uso e modificação pela Smart Chain City / UZAACOM
> (doc 13 §5.2).
>
> Este é o único lugar que declara o estado da ferramenta. O `CLAUDE.md`
> aponta para cá. O `AUDITORIA.md` é histórico do Convert3D.

## Como ler

| #   | Documento                                                   | O que responde                                              |
| --- | ----------------------------------------------------------- | ----------------------------------------------------------- |
| —   | [CLAUDE.md](CLAUDE.md)                                      | Regras e convenções. **Leia antes de escrever código**      |
| 01  | [Deploy](docs/01-DEPLOY.md)                                 | Instalação local (WAMP) e checklist de produção             |
| —   | [`deploy/`](deploy/README.md)                               | Contêiner da infraestrutura SCC                             |
| 02  | [Validação](docs/02-VALIDACAO.md)                           | O que conferir depois de instalar, no servidor e no browser |
| 03  | [Integração](docs/03-PHP_INTEGRATION.md)                    | JWT do gateway, API, `validate-lot` e SDK PHP               |
| 04  | [Guia de exportação](docs/04-EXPORT_GUIDE.md)               | Como exportar de cada software para o SCC Builder           |
| —   | [CHANGELOG.md](CHANGELOG.md) · [AUDITORIA.md](AUDITORIA.md) | O histórico e a análise que originou a v2 do Convert3D      |

---

## O que funciona hoje

Esta seção descreve o comportamento **implementado e testado**. Nada aqui é
roadmap.

| Recurso                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          | Estado                                                                                                                                                                                                   |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Editor 3D no browser (importar, editar, exportar)                                                                                                                                                                                                                                                                                                                                                                                                                                                | ✅                                                                                                                                                                                                       |
| Conversão no servidor via API REST                                                                                                                                                                                                                                                                                                                                                                                                                                                               | ✅                                                                                                                                                                                                       |
| **Preset `scc`**: Y-up, metros, Meshopt, LOD1/LOD2, `modelo.meta.json` (base, caixa/colisor)                                                                                                                                                                                                                                                                                                                                                                                                     | ✅ no CLI e na API; no editor, eixo/escala e aviso de orçamento                                                                                                                                          |
| **Exportar para o mapa**: ajusta aos limites da plataforma e coloca o prédio no lote do mapa                                                                                                                                                                                                                                                                                                                                                                                                     | ✅ (protótipo da cidade; o World ainda não existe)                                                                                                                                                       |
| **Editor de prédios** (modo Projeto do `index.html`, no mesmo ambiente 3D do conversor; `projeto.html` redireciona para lá, ADR-0018): o JSON `scc.projeto/v1` do modo obra do jogo, com as mesmas peças, orçado e construído pelo world                                                                                                                                                                                                                                                         | ✅ (testes em `tests/projeto.test.js`; visto no navegador contra o world local: sem login e como dono do lote 57044, orçando no world)                                                                   |
| **Casas modulares** (`?modo=casa`): casa montada com peças próprias numa grade de 3 m, jardim com 12 plantas de folhas fotografadas (CC0) que balançam com o vento, com preço em THALER por peça, seis casas prontas em cards (compra ou aluguel) e o JSON `scc.casa/v1`. Com um lote aberto, mostra as divisas e o recuo, cerca o terreno e compra ou reforma a casa em THALER; ela aparece no lote no jogo                                                                                                                                                                  | ✅ (testes em `tests/casa.test.js`, `tests/lote.test.js` e `tests/e2e/casa.spec.js`; visto no navegador e no Unity com um world de teste)                                                                |
| **Texturas do kit** (ADR-0018, fase 4): reboco, tijolo, concreto, madeira e telhas com textura CC0 repetida por metro (`public/kit/texturas`, `LICENCAS.md`)                                                                                                                                                                                                                                                                                                                                     | ✅ (vistas no navegador, no editor e nas miniaturas; as mesmas no Unity)                                                                                                                                 |
| **Galeria de projetos** (ADR-0018, fase 4): os projetos construídos na cidade, com miniatura, e "Copiar para o meu lote" sem cobrar                                                                                                                                                                                                                                                                                                                                                              | ⚠️ (visto no navegador contra um world falso com os prontos do kit, em português e inglês; a rota do world está testada em memória, e o teste no Postgres não rodou porque o banco de teste estava fora) |
| **Biblioteca de elementos** (ADR-0018, fase 4): o catálogo do kit em cartões com miniatura, por aba (janelas, portas e vitrines, toldos, telhados, paredes, esquadrias, telhas, projetos prontos); o clique põe a peça na célula escolhida ou troca o estilo do prédio, e o que a zona ou o andar não aceitam fica apagado com o motivo. Candidatos CC0 para peças realistas em [docs/05](docs/05-BIBLIOTECA_CC0.md)                                                                             | ✅ (visto no navegador contra o world local, como dono do lote misto 83294)                                                                                                                              |
| **Peças realistas** (ADR-0018, fase 4, piloto só no editor): modelos CC0 do Poly Haven no lugar do desenho por código da janela dupla e do portão de garagem (persiana de enrolar), da floreira e de uma luminária ao lado das portas, acesa à noite. O botão "Peças realistas" volta ao desenho por código. Só a aparência: o preço e a validação do world e o jogo não mudam. `bin/kit-modelos.js` prepara os modelos (ver [`public/kit/modelos/LICENCAS.md`](public/kit/modelos/LICENCAS.md)) | ✅ (visto no navegador e no render: dia e noite, liga e desliga; 323 testes)                                                                                                                             |
| **Render fotorrealista** no editor de projetos: path tracing (three-gpu-pathtracer) com céu HDRI CC0, até 400 amostras, de dia e de noite, e "Baixar imagem (PNG)"                                                                                                                                                                                                                                                                                                                               | ✅ (visto no navegador: dia e noite, fechar e reabrir; a primeira compilação do shader levou ~1 min no Windows)                                                                                          |
| **Prédios no editor** (ADR-0018, fase 2): lote sem casa nas zonas mista e comercial com o pronto da zona, outorga onerosa em SCITY no orçamento e na confirmação, e o painel **Unidades**                                                                                                                                                                                                                                                                                                        | ⚠️ (visto no navegador o lote comercial 68709 sem login; a outorga, a obra do prédio e as unidades estão testadas no world, mas não pelo editor)                                                         |
| **`POST /api/validate-lot.php`**: recuo, gabarito, coeficiente/outorga, triângulos, escala                                                                                                                                                                                                                                                                                                                                                                                                       | ✅ (testes em `tests/php/`); o world chama com o polígono do próprio banco ([services/world](../../services/world/README.md#prédios-de-construtores-e210))                                               |
| **Login pelo JWT HS256 do gateway SCC**, escopo dos jobs por `account_id`                                                                                                                                                                                                                                                                                                                                                                                                                        | ✅                                                                                                                                                                                                       |
| API key opcional servidor a servidor (com `X-Account-Id`)                                                                                                                                                                                                                                                                                                                                                                                                                                        | ✅                                                                                                                                                                                                       |
| Publicação no bucket SCC: `builder/<account_id>/<model_id>/v<n>/modelo.glb`                                                                                                                                                                                                                                                                                                                                                                                                                      | ✅ (SigV4 próprio; S3, MinIO, R2) — sem teste contra bucket real                                                                                                                                         |
| Otimização real (dedup, weld, join, simplify, Draco/Meshopt)                                                                                                                                                                                                                                                                                                                                                                                                                                     | ✅                                                                                                                                                                                                       |
| Fila assíncrona com worker e persistência SQLite                                                                                                                                                                                                                                                                                                                                                                                                                                                 | ✅                                                                                                                                                                                                       |
| CORS allowlist, rate limiting                                                                                                                                                                                                                                                                                                                                                                                                                                                                    | ✅                                                                                                                                                                                                       |
| SDK PHP com retry e polling                                                                                                                                                                                                                                                                                                                                                                                                                                                                      | ✅                                                                                                                                                                                                       |
| Parsing em Web Worker com progresso e cancelamento                                                                                                                                                                                                                                                                                                                                                                                                                                               | ✅                                                                                                                                                                                                       |
| Otimização e LOD no browser                                                                                                                                                                                                                                                                                                                                                                                                                                                                      | ✅                                                                                                                                                                                                       |
| Presets de exportação por engine (SCC, Unity, Unreal, Godot…)                                                                                                                                                                                                                                                                                                                                                                                                                                    | ✅                                                                                                                                                                                                       |
| Undo/redo, atalhos de teclado e navegação por teclado                                                                                                                                                                                                                                                                                                                                                                                                                                            | ✅                                                                                                                                                                                                       |
| Editor de blocos (ocultar, excluir, isolar antes de exportar)                                                                                                                                                                                                                                                                                                                                                                                                                                    | ✅                                                                                                                                                                                                       |
| Texturização: triplanar sem UV, geração de UV, 12 materiais                                                                                                                                                                                                                                                                                                                                                                                                                                      | ✅                                                                                                                                                                                                       |
| Camadas e divisão de malhas em peças soltas                                                                                                                                                                                                                                                                                                                                                                                                                                                      | ✅                                                                                                                                                                                                       |
| Editor em português, espanhol e inglês                                                                                                                                                                                                                                                                                                                                                                                                                                                           | ✅                                                                                                                                                                                                       |
| Miniatura PNG no servidor, _webhook_ para o World, KTX2                                                                                                                                                                                                                                                                                                                                                                                                                                          | ❌ ainda não (doc 13 §5.1)                                                                                                                                                                               |
| Geração de textura por IA                                                                                                                                                                                                                                                                                                                                                                                                                                                                        | ❌ exige GPU dedicada ([por quê](#texturização))                                                                                                                                                         |
| FBX / DAE no servidor                                                                                                                                                                                                                                                                                                                                                                                                                                                                            | ⚠️ requer FBX2glTF ou Assimp instalado                                                                                                                                                                   |
| IFC / 3MF                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        | ❌ não suportado ([por quê](#formatos))                                                                                                                                                                  |

### Formatos

| Entrada                                | No browser            | No servidor               |
| -------------------------------------- | --------------------- | ------------------------- |
| `.glb` / `.gltf`                       | ✅ nativo (com Draco) | ✅ nativo                 |
| `.obj` (+ `.mtl`)                      | ✅ nativo             | ✅ nativo                 |
| `.stl`                                 | ✅ nativo             | ✅ nativo                 |
| `.ply`                                 | ✅ nativo             | ✅ nativo                 |
| `.fbx`                                 | ✅ nativo             | ⚠️ requer FBX2glTF/Assimp |
| `.dae` (Collada)                       | ✅ nativo             | ⚠️ requer Assimp          |
| `.ifc`, `.3mf`                         | ❌                    | ❌                        |
| `.rvt`, `.skp`, `.max`, `.pln`, `.3dm` | ❌ proprietários      | ❌                        |

Formatos proprietários (`.rvt` do Revit, `.skp` do SketchUp, `.max` do 3ds Max…)
não têm leitor público — só o software de origem os abre. Ao tentar importar um
deles, o SCC Builder mostra o passo a passo de exportação daquele software
específico em vez de um erro genérico.

**Saída:** `.glb` (recomendado) e `.gltf` no servidor; adicionalmente `.obj`,
`.stl` e `.ply` no browser.

> **Sobre IFC e 3MF:** a v1 listava esses formatos, mas nenhum loader existia —
> o upload era aceito e a conversão falhava. Foram removidos em vez de
> mantidos como promessa. Para BIM, exporte do Revit como FBX ou DAE.

### Resultados medidos

Esfera de teste com 32.400 triângulos, OBJ de 1,08 MB:

| Perfil       | Saída   | Redução   | Triângulos |
| ------------ | ------- | --------- | ---------- |
| `none`       | 2,33 MB | —         | 32.400     |
| `balanced`   | 49,6 KB | **95,4%** | 32.400     |
| `aggressive` | 39,2 KB | **96,4%** | 16.200     |

Arestas vivas são preservadas: um cubo importado sai com 24 vértices
(6 faces × 4 cantos), não 8 — as quinas não são suavizadas.

**Bundle inicial** (após o code-splitting e o tree-shaking dos ícones):

| Chunk             | Tamanho | gzip   | Quando carrega      |
| ----------------- | ------- | ------ | ------------------- |
| `index`           | 75 KB   | 26 KB  | sempre              |
| `vendor` (ícones) | 93 KB   | 29 KB  | sempre              |
| `three-core`      | 664 KB  | 180 KB | sempre              |
| `three-loaders`   | 169 KB  | 50 KB  | ao abrir um arquivo |
| `three-exporters` | 44 KB   | 13 KB  | ao exportar         |
| `jszip`           | 97 KB   | 30 KB  | no batch ZIP        |
| `parser.worker`   | 142 KB  | —      | worker, sob demanda |

Na v1 tudo isso era um único arquivo de 906 KB carregado de imediato.

---

## Instalação

### Caminho rápido

```bat
cd C:\wamp64\www\scc-builder
instalar.bat
```

Um comando faz tudo: dependências, chaves de API, `.env`, storage fora do
webroot, banco SQLite, build de produção e validação (~45 verificações).

Depois, **como Administrador**, registre o worker da fila:

```bat
bin\windows\worker-instalar.bat
```

Acesse `http://localhost/scc-builder/`.

O guia completo — incluindo domínio próprio, HTTPS e checklist de produção —
está em [`docs/01-DEPLOY.md`](docs/01-DEPLOY.md).

### Pré-requisitos

- Node.js 18+ e PHP 8.1+ (com `pdo_sqlite`, `curl` e `fileinfo`)
- Apache com `mod_rewrite` (e, de preferência, `mod_headers` e `mod_deflate`)
- _(opcional)_ [FBX2glTF](https://github.com/facebookincubator/FBX2glTF/releases)
  ou [Assimp](https://github.com/assimp/assimp) no PATH, para FBX/DAE no servidor

### Instalação manual

Se preferir controlar cada etapa, veja [`docs/01-DEPLOY.md`](docs/01-DEPLOY.md).
O instalador aceita parâmetros:

```bat
php bin\instalar.php --base=/3d/ --storage=D:\dados --forcar-chaves
```

### Verificação

```bat
validar.bat                REM tudo: servidor + lint + testes + build
php bin\validar.php        REM só o servidor
php bin\validar.php --skip-http
```

O validador não só confere configuração: ele **converte um cubo de verdade**
pelo pipeline, tenta subir um PHP disfarçado de `.obj` para provar que a
validação por magic bytes rejeita, e verifica se o banco SQLite está exposto
por HTTP.

---

## Uso

### Editor web

```bash
npm run dev      # http://localhost:5173/scc-builder/
```

Arraste **a pasta inteira** do modelo (não só o arquivo): o `.mtl`, o `.bin`
e as texturas são resolvidos automaticamente.

#### Atalhos

| Tecla               | Ação                                       |
| ------------------- | ------------------------------------------ |
| `W` / `E` / `R`     | Mover / Rotacionar / Escalar               |
| `Q`                 | Desativar o gizmo                          |
| `F` / `Shift+F`     | Enquadrar o ambiente / a seleção           |
| `+` / `−`           | Aproximar / afastar                        |
| `A`                 | Zoom por área (arrastar retângulo)         |
| `1` `2` `3` `4`     | Vista isométrica / topo / frente / lateral |
| `Z`                 | Alternar wireframe                         |
| `Ctrl+Z` / `Ctrl+Y` | Desfazer / Refazer                         |
| `H` / `Shift+H`     | Ocultar seleção / Mostrar tudo             |
| `I`                 | Isolar a seleção                           |
| `Delete`            | Excluir blocos selecionados                |
| `Esc`               | Fechar modais e cancelar o carregamento    |
| `?`                 | Lista de atalhos                           |

A árvore de hierarquia é navegável por teclado (setas, `Home`, `End`, `Enter`)
e segue o padrão WAI-ARIA de _treeview_.

#### Editor de blocos

Um estande de feira exportado do Lumion chega com mobiliário, vegetação e
luminárias que raramente devem ir para a engine. O painel **Blocos da cena**
resolve isso sem voltar ao software de origem:

- clique no **◉** ao lado de qualquer nó da árvore para ocultá-lo;
- `Ctrl+clique` seleciona vários blocos, `Shift+clique` seleciona o intervalo;
- **Isolar** mostra só a seleção; **Excluir** remove de vez (com `Ctrl+Z`);
- **Ocultar por material** esconde de uma vez tudo que usa determinado
  material — o caminho mais rápido para tirar a vegetação inteira.

O que está oculto **não entra no arquivo exportado**, em qualquer formato. O
painel mostra em tempo real quantos triângulos serão exportados, e a árvore
traz a contagem de cada bloco para você saber o que pesa.

#### Camadas e divisão de blocos

Exportações de Lumion e SketchUp costumam chegar com tudo em poucas malhas
gigantes e nomes como `Mesh`, `Mesh`, `Mesh` — impossível ocultar só as
cadeiras ou texturizar só o piso.

**Dividir** separa uma malha em peças:

| Modo               | Quando usar                                              |
| ------------------ | -------------------------------------------------------- |
| Peças soltas       | Separa ilhas de geometria — cada cadeira vira um objeto  |
| Grupos de material | Malha multi-material vira uma malha por material         |
| Fatias por eixo    | Casca contínua (fachada inteira) em pedaços gerenciáveis |

Use **Prever** antes: a divisão por peças soltas de uma malha muito
fragmentada pode gerar centenas de objetos.

**Camadas** reconstroem a organização perdida na exportação. O sistema
compara três estratégias — nome, material e hierarquia — e sugere a que
separa melhor este arquivo. "Organizar em camadas" reescreve a hierarquia,
então a árvore e a exportação passam a enxergar essa estrutura.

#### Texturização

Modelos de arquitetura chegam sem textura com frequência: ou o `.dae` veio
sem a pasta de imagens, ou o exportador não gravou coordenadas UV. O painel
**Texturas** resolve os dois casos.

O diagnóstico no topo informa quantas malhas têm UV. A partir daí:

| Situação           | Caminho                                           |
| ------------------ | ------------------------------------------------- |
| Sem UV nenhuma     | **Projeção triplanar** — dispensa UV, sem costura |
| Com UV do arquivo  | Usa o mapeamento original                         |
| Quer UV de verdade | Gerar cúbica, planar, cilíndrica ou esférica      |

A **triplanar** amostra a textura nos três planos do mundo e mistura pela
normal da superfície. É o único caminho quando não há UV — e é justamente
a limitação das ferramentas de textura por IA, que exigem mapeamento.

A **biblioteca** traz 12 materiais de arquitetura com parâmetros PBR
plausíveis (concreto, madeira, aço escovado, vidro, tijolo…), com texturas
procedurais geradas em canvas — sem peso no bundle e funcionando offline.

Você também pode enviar a própria imagem e ajustar a escala do ladrilho em
metros, com resultado ao vivo.

> **Sobre geração por IA:** ferramentas como o Hi3D geram textura com
> modelos de difusão rodando em GPU. Isso não roda em WAMP local — exige
> GPU dedicada e minutos por modelo. O SCC Builder cobre o lado que funciona
> no browser: aplicar e mapear texturas existentes.

#### Otimização e destino

O painel **Otimização** solda vértices e simplifica a malha no próprio browser,
com previsão do resultado antes de aplicar. **Gerar LOD** cria três níveis de
detalhe para cenas grandes.

O painel **Destino (engine)** resolve o problema clássico do modelo que chega
deitado ou 100× fora de escala: informe a unidade e o eixo vertical do arquivo
de origem, escolha o motor de destino e o preset aplica a rotação e a escala
corretas na exportação.

O preset **Smart Chain City** (padrão) é Y-up e metros, como o lote espera,
e avisa quando o modelo passa dos 300 mil triângulos.

| Motor                                              | Eixo vertical | Unidade    |
| -------------------------------------------------- | ------------- | ---------- |
| Smart Chain City / glTF / Unity / Three.js / Godot | Y-up          | metro      |
| Unreal Engine                                      | Z-up          | centímetro |
| Blender                                            | Z-up          | metro      |

### CLI

```bash
node bin/convert.js -i torre.fbx -o torre.glb --preset scc
node bin/convert.js -i casa.obj -o casa.glb --optimize aggressive
node bin/convert.js -i planta.stl -o planta.glb --flip-axis --scale 0.001
node bin/convert.js --help
```

Com `--preset scc`, o LOD0 é simplificado até 240 mil triângulos quando passa
de 300 mil, e saem, ao lado do `torre.glb`: `torre-lod1.glb` (25% do LOD0),
`torre-lod2.glb` (5%) e `torre.meta.json` — contorno convexo da
base, até 6 mil pontos da projeção no chão, caixa (que serve de colisor),
altura e triângulos. A compressão é Meshopt no lugar do Draco: decodifica mais
rápido quando a cidade carrega dezenas de prédios.

### API REST

Todo endpoint exige **`Authorization: Bearer <JWT SCC>`** (jogador; claims
`sub` = `account_id` e `exp`) ou, servidor a servidor, `X-API-Key` (com
`X-Account-Id` para agir em nome de um jogador). Cada jogador só enxerga os
próprios jobs.

| Método   | Endpoint                        | Descrição                                                                 |
| -------- | ------------------------------- | ------------------------------------------------------------------------- |
| `POST`   | `/api/convert.php`              | Envia arquivo (`preset=scc` por padrão, `model_id` opcional); devolve job |
| `POST`   | `/api/validate-lot.php`         | Confere o job contra o polígono e as regras do lote                       |
| `GET`    | `/api/jobs.php?job_id=…`        | Status de um job                                                          |
| `GET`    | `/api/jobs.php?status=…&page=1` | Lista paginada                                                            |
| `GET`    | `/api/models.php?action=list`   | Modelos convertidos                                                       |
| `GET`    | `/api/download.php?job_id=…`    | Baixa o arquivo                                                           |
| `DELETE` | `/api/models.php?job_id=…`      | Remove modelo e arquivos                                                  |
| `GET`    | `/api/health.php`               | Diagnóstico da instalação                                                 |

```bash
curl -X POST http://localhost/scc-builder/api/convert.php \
  -H "Authorization: Bearer $JWT" \
  -F "file=@torre.fbx" -F "model_id=mdl_torre_a1"

curl -X POST http://localhost/scc-builder/api/validate-lot.php \
  -H "Authorization: Bearer $JWT" -H "Content-Type: application/json" \
  -d '{"job_id":"job_a1b2","lot":{"id":"A1-078","polygon":[[0,0],[50,0],[50,50],[0,50]],"setback_m":3,"max_height_m":160,"far":6},"transform":{"rotation_deg":0,"units":"m"}}'
```

Resposta do `validate-lot` (formato do doc 13 §5.3):

```jsonc
{
  "status": "success",
  "data": {
    "valid": true,
    "checks": [
      { "code": "scale", "ok": true, "value": 80.8, "min": 2, "max": 400 },
      { "code": "fits_setback", "ok": true, "setback_m": 3, "outside": 0, "points": 44 },
      { "code": "height", "ok": true, "value": 80.8, "max": 160 },
      {
        "code": "far",
        "ok": false,
        "severity": "fee",
        "gfa_m2": 8500,
        "max_m2": 7500,
        "outorga_scity": 2500,
      },
      { "code": "triangles", "ok": true, "value": 84320, "max": 300000 },
    ],
    "footprint": { "hull": [[15, 15], "…"], "area_m2": 400 },
    "suggested_floors": 25,
    "placement": { "position": [25, 25], "rotation_deg": 0, "scale": 1 },
    "artifacts": {
      "glb": "builder/0xabc…/mdl_torre_a1/v1/modelo.glb",
      "lod1": "…",
      "lod2": "…",
      "meta": "…",
      "thumb": null,
    },
  },
}
```

Como cada regra é conferida:

| Check          | Regra                                                                                                                                                                                             |
| -------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `fits_setback` | Todo ponto da base (projeção dos vértices, já girada e posicionada) dentro do lote **e** a pelo menos `setback_m` de todas as divisas — o polígono reduzido exato, que vale também para lote em L |
| `height`       | Altura da caixa ≤ `max_height_m` (gabarito)                                                                                                                                                       |
| `far`          | Área construída = área do contorno × 0,85 × andares, contra área do lote × `far`. Passar **não reprova**: vira `severity: "fee"` com a outorga onerosa (2,5 SCITY/m² excedente)                   |
| `triangles`    | ≤ 300 mil                                                                                                                                                                                         |
| `scale`        | Altura entre 2 e 400 m — pega o modelo em milímetros lido como metros                                                                                                                             |

Andares sugeridos: altura ÷ pé-direito de 3,2 m. Pé-direito, eficiência,
taxa da outorga e limites ficam em `lot_*` na configuração. Sem `position`, o
prédio vai para o centroide do lote. O resultado não é gravado: quem guarda a
validação aprovada é o serviço World.

Erros trazem `error.code` estável (`missing_credentials`, `invalid_token`,
`token_expired`, `invalid_polygon`, `meta_missing`, `file_too_large`,
`rate_limited`…), mensagem e `request_id` para correlacionar com
`storage/logs/api-AAAA-MM-DD.jsonl`.

### Exportar para o mapa

O botão **Exportar para o mapa**, abaixo de "Baixar arquivo convertido", leva o
modelo do editor direto para o lote do jogador no mapa da Smart Chain City:

1. aplica o preset `scc` com a unidade e o eixo do painel **Destino** (Y-up,
   metros) e omite os blocos ocultos;
2. **ajusta ao tamanho que a plataforma aceita** (doc 13 §9 e §13.3), com o
   mesmo código do servidor (`src/utils/sccPlatform.js`):

   | Limite             | Valor                  | O que o ajuste faz                                                                                    |
   | ------------------ | ---------------------- | ----------------------------------------------------------------------------------------------------- |
   | Triângulos do LOD0 | 300 mil                | simplifica até 240 mil                                                                                |
   | LOD1 / LOD2        | 25% / 5% do LOD0       | gera, só com posições                                                                                 |
   | Texturas           | 2048 px                | reduz no canvas                                                                                       |
   | Envio              | 40 MB (3 LODs somados) | Meshopt + quantização; se ainda passar, tenta de novo com texturas e triângulos menores (até 4 vezes) |
   | Materiais          | 8 por prédio           | avisa                                                                                                 |

3. abre o mapa e entrega os três LODs por `postMessage` (o arquivo vai de
   uma aba para a outra, sem rede). O mapa de Pittsburg confere se o prédio
   cabe no seu lote (gabarito, recuo e coeficiente) e, com a sua confirmação
   na ficha, troca a construção que estiver lá pelo prédio; a resposta volta
   para o editor.

Medido no browser: plano de 400 mil triângulos com textura de 4096 px, 11 MB →
LOD0 240 mil, LOD1 60 mil, LOD2 12 mil, textura de 2048 px, **1,4 MB** em 3,7 s.

O endereço do mapa vem de `VITE_SCC_MAP_URL`; em desenvolvimento, sem ela, é
o mapa de Pittsburg em `http://localhost:8081/docs/proposta-cidade-realista/pittsburg.html`
(a cidade de exemplo, `index.html`, também recebe). O mapa só aceita mensagens
das origens listadas em `BUILDER_ORIGINS`, no `gestao.js` (Pittsburg) e no `main.js` (exemplo) — acrescente lá o domínio de produção do SCC Builder.

### Cidade inteira em OBJ

`bin/city-import.js` converte uma cidade gerada do OpenStreetMap (um objeto por etiqueta) em poucas camadas para o mapa:

```bash
node --max-old-space-size=8000 bin/city-import.js Pittsburg.obj ../../.local/cidades/pittsburg
```

Gera `cidade.glb` (Meshopt, cor por vértice), `predios.json` (uma ficha por prédio, por componente conexa) e os lotes poligonais (`lotes.bin` e `lotes.json`). Recorta o que sai da base e descarta rotas, relações e linhas de energia. Medido com um modelo de 151 MB: 5,3 MB, 75.495 prédios, 10 s.

Deixe a saída em `.local/`, fora do repositório, até confirmar a licença do modelo. Dados do OpenStreetMap exigem a atribuição "© OpenStreetMap contributors".

#### Lotes poligonais

Com `--sem-predios`, a cidade sai só com o traçado (ruas, água, áreas verdes) e todo terreno vira lote à venda, com a zona herdada do prédio que havia ali. Em Pittsburg são 100.152 lotes à venda, somando 137 M de SCITY.

Os lotes são agrupados em bairros de 1 km, numerados do centro para fora (quadrado com menos de 200 lotes entra no vizinho): 198 em Pittsburg. O bairro de cada lote vai no fim de `lotes.bin`, e a regra de liberação (`limiar` 70%, 1 aberto no início) vai em `lotes.json`.

Cada prédio vira um lote ocupado, e as áreas livres perto de rua viram lotes vazios à venda. O polígono tem 16 pontos: raios saem do centro e param na rua, na água, no parque ou na fronteira com o vizinho, onde o prédio maior pesa mais. Polígono, recuo, gabarito e coeficiente são os mesmos campos do `validate-lot`.

Medido em Pittsburg: 100.152 lotes (24.717 vazios), área mediana de 1.259 m², 15 s. Em 400 mil pontos sorteados, 21 caem em dois lotes (0,005%).

A zona vem do porte do prédio, porque o OBJ não traz o uso; lote vazio é residencial. É um ponto de partida, não um zoneamento: 23.571 prédios existentes passam do gabarito da própria zona. Conjuntos colados contam como um prédio e geram lotes grandes, até 34 hectares.

#### Lotes por bairro

`bin/city-chunks.js` divide `lotes.bin` em um arquivo por bairro, para o mapa baixar só os bairros perto da câmera ([spike E0.9](../../docs/desenvolvimento/spike-e0.9-cliente-web.md)):

```bash
node bin/city-chunks.js ../../.local/cidades/pittsburg
```

Grava `lotes/b<bairro>.bin` (formato em `bin/lib/lot-chunks.js`, lido pelo mapa com o mesmo código), `lotes-bairros.bin` (o bairro de cada lote) e a lista `blocos` no `lotes.json`. O número de cada lote não muda. Em Pittsburg: 198 blocos em 0,2 s, mediano de 65 KB e maior de 154 KB, contra 13,6 MB do `lotes.bin` inteiro, que fica para as ferramentas.

#### Ruas e lotes refeitos pelo grafo

`bin/city-streets-lots.js` refaz as ruas e os lotes da cidade inteira a partir do grafo das ruas do street view (`docs/proposta-cidade-realista/ruas-grafo.js`). O asfalto do OSM vem com quinas e chanfros, e os lotes antigos eram "bolhas" que invadiam a rua.

```bash
node --max-old-space-size=8000 bin/city-streets-lots.js ../../.local/cidades/pittsburg
node bin/city-chunks.js ../../.local/cidades/pittsburg
node bin/city-roundabouts.js ../../.local/cidades/pittsburg
node bin/city-civic.js ../../.local/cidades/pittsburg ../../.local/cidades/pittsburg/civico --nome "Centro Administrativo" --margem 6
```

- **Ruas:** o grafo roda em quadrados de 300 m, a cada 200 m. Cada trecho vira uma fita com a largura padrão da rua (`bin/lib/road-width.js`: 10 m na rua comum, que é tudo até 12 m medidos; 14 m nas avenidas de 13 a 16 m; 20 m acima disso). Medida no asfalto do OSM, a mesma rua saía com 5 m num pedaço e 9 m no outro, a guia fazia um dente e os carros subiam na calçada; com a classe, a rua tem uma largura só, a mesma no grafo dos carros e nas rotatórias. A fita segue com retas exatas e as dobras em curvas longas. Cada cruzamento vira um disco com as esquinas arredondadas: entre duas ruas vizinhas, as guias se encontram num canto, que vira um arco de 4 m de raio (`curbFillets`, a mesma função do street view). A malha entra no lugar da camada `roads` do `cidade.glb`.
- **Lotes:** retangulares, em fila dos dois lados de cada rua. A frente fica na borda da calçada de 3 m, com testada de 12 a 20 m e fundo de 12 a 32 m. A esquina fica livre, e o lote não pode ficar sobre a rua, sobre a água nem sobre outro lote. A zona vem do lote antigo mais perto, e os bairros são refeitos.
- **Originais:** a ferramenta lê sempre `cidade-osm.glb`, `lotes-osm.bin` e `lotes-osm.json` (cópias feitas na primeira vez), então pode rodar de novo.
- **Costura entre quadrados:** o pedaço de rua é cortado no miolo de 200 m do quadrado com o Liang–Barsky. Um segmento com as duas pontas fora do quadrado que o atravessa entra também; antes ele saía, e abria buracos na costura.

Em Pittsburg, em 22 min (8.831 quadrados), saíram:

- 41.688 pedaços de rua e 12.088 cruzamentos, com 1,72 milhão de triângulos de rua; o `cidade.glb` ficou com 10,9 MB;
- 4.548 finais de rua, o mesmo número do asfalto original (sem buracos nas costuras);
- 152.892 lotes (eram 100.152), com mediana de 490 m², em 244 bairros;
- depois, 2.274 rotatórias e o Centro Administrativo a 20 m do centro, sobre 10 lotes (hoje ele fica num vão livre, a 85 m, sem lote embaixo).

O mapa roda a 60 quadros por segundo, com 2,4 milhões de triângulos na tela.

Depois, importe os lotes no `world` (`services/world/scripts/import-city.ts`). O número de cada lote muda, então os dados de teste ligados a lotes antigos deixam de valer.

#### Grafo das ruas da cidade inteira

`bin/city-road-graph.js` grava `ruas-grafo.bin` e `ruas-grafo.json` na pasta da cidade: os nós (cruzamentos e fins de rua) e os trechos (a linha do meio com as curvas e a largura). O cliente Unity usa o grafo para o GPS do celular (`client-unity/README.md`), e depois para o trânsito.

```bash
node --max-old-space-size=8000 bin/city-road-graph.js ../../.local/cidades/pittsburg
```

- **Grafo:** é o mesmo do street view (`ruas-grafo.js`), nos mesmos quadrados do `city-streets-lots.js` (300 m, a cada 200 m) e sobre o mesmo asfalto (`cidade-osm.glb`). As ruas do grafo coincidem com a malha de ruas do `cidade.glb`.
- **Corte:** cada trecho é cortado no miolo de 200 m do quadrado, então os vizinhos se encontram na mesma linha.
- **Nós:** as pontas viram nós, juntando as que ficam a até 2,5 m.
- **Pontas soltas:** a até 6 m de outra rua, ganham a ligação. A outra rua é cortada no ponto mais perto, porque na costura a ponta de um quadrado cai no meio do trecho do vizinho.
- **Nós de passagem:** os de grau 2 somem, e o trecho vai de cruzamento a cruzamento.
- **Formato:** o do `.bin` está no cabeçalho da ferramenta.

**Em Pittsburg**, em 71 s, saíram 17.592 nós, 22.894 trechos e 554.629 pontos, com 2.960 km de rua e 4,9 MB.

- **Pontas ligadas:** 1.024. Sem essa ligação, eram 594 pedaços separados, e o maior tinha 61% dos nós.
- **Componentes:** a maior componente ficou com 85% dos nós, entre 346 componentes.
- **Fins de rua:** 4.919, perto dos 4.548 do asfalto original. Nenhum fica a 6 m ou menos de outra componente; os 28 que ficam a até 10 m são vãos do próprio OSM.

#### Recorte pelo alfa (folhas)

`bin/model-alpha-mask.js` marca como recorte pelo alfa (`alphaMode: MASK`, corte em 0,5) os materiais com textura PNG que ainda estão opacos. O exportador do glTFast deixa opaco o URP/Lit com "Alpha Clipping", e a folha vira um quadrado. A compressão Meshopt continua.

```bash
node bin/model-alpha-mask.js ../../.local/modelos/monstera/monstera.glb ../../.local/modelos/monstera/monstera-lod1.glb
```

Usado na planta das rotatórias (`docs/desenvolvimento/street-view.md`, "Rotatórias").

#### Rotatórias nos finais de rua

`bin/city-roundabouts.js` acha os finais de rua sem saída da cidade inteira e grava `rotatorias.json` na pasta da cidade. O mapa desenha uma rotatória em cada um (`docs/proposta-cidade-realista/rotatorias.js`). Os finais de rua vêm do asfalto original (`cidade-osm.glb`), o mesmo de onde a malha nova saiu. O teste de o anel encostar em outra rua usa a malha nova (`cidade.glb`), a que aparece no mapa.

```bash
node bin/city-roundabouts.js ../../.local/cidades/pittsburg
```

Ele roda o grafo das ruas do street view (`ruas-grafo.js`) em quadrados de 240 m, a cada 200 m, com o asfalto do `cidade.glb` lido por `bin/lib/road-index.js`. Toda rua sem saída ganha a rotatória, qualquer que seja a largura medida no OSM: a malha desenha todas com a largura padrão (10 m ou mais), e um beco de 4 m no OSM aparece como uma rua comum. Antes, as ruas de menos de 6 m e os trechos de menos de 25 m ficavam sem rotatória, e o mapa mostrava ruas sem saída que acabavam em toco. Saem só os trechos de menos de 8 m (sobra do esqueleto), os anéis que encostariam em outra rua e os que cairiam em cima de outra rotatória.

Em Pittsburg: 4.567 finais de rua viraram 4.047 rotatórias (eram 1.975), em 57 s. Nenhum anel cai sobre lote: os lotes já deixam o fim da rua livre.

#### Quarteirão para o cliente Unity

`bin/unity-block.js` recorta um quarteirão da cidade importada para o cliente Unity ([ADR-0017](../../docs/adr/0017-cliente-unity6-urp.md)). O JSON leva:

- as ruas, o terreno, a água e os prédios do modelo da cidade;
- os lotes;
- o grafo das ruas: a linha do meio com as curvas, as larguras e os cruzamentos, o mesmo de `docs/proposta-cidade-realista/ruas-grafo.js`.

```bash
node bin/unity-block.js ../../.local/cidades/pittsburg ../../client-unity/SmartChainCity/Assets/StreamingAssets/Quarteirao/quarteirao.json --x=-241.6 --z=4462.6 --radius=160
```

As coordenadas saem em metros, com a origem no centro do recorte e já no sistema do Unity: o z do Three.js vira -z, e os triângulos trocam de ordem. As malhas e os polígonos vão em listas planas, porque o `JsonUtility` não lê listas de listas. O JSON gerado fica fora do git, como os dados da cidade.

Em Pittsburg, no cruzamento de (-241,6; 4462,6) com 160 m de raio, saíram 26 KB em ~2 s: 296 triângulos de rua, 52 lotes e um grafo com 10 nós e 9 trechos. O modelo da cidade não tem prédios nem terreno nesse recorte.

#### Parque ecológico

`bin/city-park.js` desenha o parque no vão em volta do Centro Administrativo, no desenho dos parques urbanos das fotos de referência, e grava `parque.json` (o desenho) e `parque.bin` (a máscara e o relevo, recortados na caixa do parque) na pasta da cidade. O Unity monta o parque a partir deles (`client-unity`, `ParqueCidade.cs`). As funções puras ficam em `bin/lib/park.js`, com testes em `tests/park.test.js`.

```bash
node bin/city-park.js ../../.local/cidades/pittsburg
```

1. **Área:** o vão livre ligado à Prefeitura, numa grade de 2 m.
   - Célula livre: fora de lote e a 6 m ou mais do asfalto, até 700 m do prédio.
   - Saem as tiras finas e a praça do prédio (a base com 12 m de folga).
2. **Entradas:** cinco, na borda de frente para a rua. A principal é a mais perto da Prefeitura.
3. **O eixo formal** (a segunda foto):
   - da entrada principal, um passeio reto de 7 m com coqueiros dos dois lados até a escadaria;
   - a praça do chafariz (24 m de raio) fica 1,2 m acima, com canteiros em arco;
   - da praça ao lago, o eixo das águas: 12 m de piso com espelhos d'água em degraus.
4. **O lago** (a primeira foto):
   - o maior que couber adiante, na direção do eixo;
   - o contorno orgânico (`lakeOutline`: um círculo deformado por três ondas);
   - a ilha com o gazebo e a ponte até o calçadão de 5 m em volta da água.
5. **Equipamentos:**
   - o anfiteatro perto da praça;
   - o mirante no topo do morro mais alto;
   - a pista de skate, o cachorródromo e a academia ao ar livre, espalhados;
   - duas pracinhas com gazebo perto do lago.
6. **Trilhas:**
   - ligam entradas, praças, equipamentos e três clareiras (árvore geradora mínima e laços curtos);
   - cada uma é o caminho mais barato na grade (A*), longe da borda, da água e dos equipamentos, alisado em curvas;
   - um trecho que já tem caminho custa menos, então as trilhas se juntam ao calçadão e ao eixo.
7. **Relevo** (Int16 em cm no `parque.bin`):
   - morros de até ~9 m (ruído em três escalas), zero na borda;
   - o lago no fundo do vale: os morros baixam até ~90 m da água;
   - rampas suaves sob os caminhos e platôs nos equipamentos;
   - o micro-relevo (ondulações de até ~30 cm) fora do que é pavimentado.
8. **Vegetação e mobiliário:**
   - bosques de plátanos (92% verdes, 8% alaranjados) e coqueiros no eixo, na praça e na beira do lago;
   - plantas nos canteiros da praça, em touceiras na beira dos caminhos e samambaias sob os bosques;
   - pedras na orla do lago;
   - bancos e postes nos caminhos e na praça, mesas de piquenique nas clareiras.

Pittsburg: 27,3 ha, relevo até 7,5 m, lago com ~55 m de raio, 6 espelhos d'água, 18 trilhas (1,9 km) e 0,5 km de passeios, 1.100 árvores (21 coqueiros), 4.078 plantas, 121 pedras, 65 bancos, 7 mesas e 96 postes, em ~2,5 min.

#### Modelos do parque

`bin/park-assets.js` prepara os modelos CC0 do Poly Haven (plantas, pedras, banco, mesa e poste) para o cliente Unity:

- lê o `.gltf` de cada pasta, reduz os triângulos (meshoptimizer) e grava um `.glb`;
- nas plantas, a borda de cada folha fica presa na redução: sem isso, a simplificação apaga folhas inteiras;
- junta o mapa alfa (`<nome>_alpha_1k.jpg`) na textura de cor: o Poly Haven entrega a cor em JPG e o recorte das folhas à parte.
- grava também as texturas soltas (`texturas/<modelo>/<material>_cor` e `_normal`): o Unity comprime as imagens soltas (Crunch), e a textura de dentro do `.glb` entra crua no build Web.

```bash
node bin/park-assets.js ../../.local/assets-cc0/polyhaven ../../.local/assets-cc0/parque
node bin/park-assets.js ../../.local/assets-cc0/polyhaven ../../.local/assets-cc0/predio --conjunto predio
```

O conjunto `predio` são os móveis do Centro Administrativo por dentro (mesa, poltrona, laptop, sofás, armários, estantes, luminárias, plantas, relógio, quadros), com alvos baixos: são dezenas de cópias de cada um por andar.

Os originais (com o `LICENCA.txt` de cada um) ficam em `.local/assets-cc0/polyhaven`; os `.glb` vão para `client-unity/SmartChainCity/Assets/_ThirdParty/PolyHaven/Modelos` e as texturas soltas para `Assets/_ThirdParty/PolyHaven/Texturas/Modelos`. Os dois ficam fora do git.

#### Terreno da região

`bin/city-region.js` prepara o chão da cidade para o terreno da região (`client-unity`, `RegiaoCidade.cs`):

```bash
node bin/city-region.js ../../.local/cidades/pittsburg
node bin/park-assets.js ../../.local/assets-cc0/polyhaven ../../.local/assets-cc0/regiao --conjunto regiao
```

- **`regiao-cidade.png`:** o mapa da base da cidade em 2048² (17 m por pixel), em cinza: 0 área livre, 40 Parque Ecológico, 85 lote, 170 rua, 255 água. A classificação é feita em 4096²; cada bloco de 2 × 2 fica com a classe mais "construída", para o terreno nunca subir em cima de rua, lote ou água.
- **`regiao.json`:** o lado da base, a fração de água em cada borda e a fração verde. Também leva as árvores das áreas verdes, até 25.000: onde não tem lote nem rua, a 12 m ou mais deles, em bosques, fora do Parque Ecológico.
- **O relevo de fora** (a faixa rural, as colinas, as serras e a baía) é calculado no Unity, com a mesma semente, para o navegador não baixar megabytes de alturas.
- **`bin/lib/road-index.js`:** o índice das ruas aceita outra camada (`layer: 'water'`).
- **O conjunto `regiao`** do `park-assets.js` tem as pedras, as flores e os arbustos do campo e o tronco caído.

Pittsburg: 73% da base é área livre; 25.000 árvores; o PNG tem 219 KB; ~40 s.

#### Área rural

`bin/city-rural.js` demarca os sítios à venda fora da cidade e as estradas de terra que levam até eles. Roda depois do `city-region.js`, e o `city-chunks.js` roda de novo depois dele:

```bash
node bin/city-rural.js ../../.local/cidades/pittsburg
node bin/city-chunks.js ../../.local/cidades/pittsburg
```

- **Estradas de terra** (`bin/lib/rural.js`, curvas de nível por marching squares): dois anéis em volta da mancha urbana, a 900 m e a 2.100 m do que é construído, cortados perto da água. As saídas partem da rua da cidade mais perto, a cada ~2,5 km, e vão até o primeiro anel; ligações a cada ~3,5 km unem os dois anéis.
- **Sítios:** dos dois lados das estradas, com frente de 150 a 220 m e fundo de 160 a 280 m (de 2 a 6 ha). Ficam a 220 m ou mais da cidade e a 150 m ou mais da água, sem encostar em outro sítio nem em outra estrada. Dos candidatos, 300 são escolhidos espalhados por todas as estradas.
- **Venda:** os sítios entram no fim do `lotes.bin` como lotes da zona `rural` (US$ 0,06/m², gabarito de 12 m), vazios, em 8 setores rurais (um a cada 45° em volta do centro). O número dos lotes da cidade não muda. O `lotes.json` ganha o bloco `rural` ("Venda de área rural", primeiro lote, total e setores).
- **`rural.json`:** as estradas (pontos a cada 25 m) e, de cada sítio, os quatro cantos, o portão, o rumo, a área e o número do lote, para as cercas e a placa no Unity.
- **Pode rodar de novo:** os lotes e setores rurais antigos saem antes.

Pittsburg: 111 estradas (377 km), 59 saídas, 300 sítios de 2,5 a 6 ha, 148.872 lotes no total.

#### Centro Administrativo

`bin/city-civic.js` põe um prédio público no centro da cidade (`bin/lib/civic.js`). Ele procura, do centro para fora, o lugar onde a base do prédio, mais uma margem de praça, não cruza rua nem água:

1. **Primeiro, um vão livre:** a base toda fora dos lotes e a 4 m ou mais do asfalto (com o `cidade.glb` na pasta). A Prefeitura não fica em cima de lote, e nenhum lote sai da venda. A busca é fina (passo de 5 m e 36 giros), porque com passos maiores o prédio não cabia nos vãos perto do centro.
2. **Só sem vão até 2 km:** a base pode ocupar lotes, que saem da venda e passam a ser da Prefeitura.

Com `--centro x,z` (e `--angulo`, em radianos), o prédio vai para um lugar escolhido à mão, conferido do mesmo jeito (a base com a praça livre, sem lote embaixo). Sem lugar livre ali, o script para com erro.

Pittsburg fica na borda da mancha urbana, de frente para o campo onde vai o parque em volta dele: `--centro -208,5378.5 --angulo 0.2618`, a 220 m do centro, sem lote embaixo.

```bash
node ../scc-optimize/scc-optimize.mjs edificio.glb ../../.local/cidades/pittsburg/civico --scale 0.01
node bin/city-civic.js ../../.local/cidades/pittsburg ../../.local/cidades/pittsburg/civico --nome "Centro Administrativo" --margem 6
```

O primeiro comando gera os três LODs e o `.meta.json` com o tamanho; o segundo grava `civico.json` na pasta da cidade (centro, giro e lotes), que o mapa lê. Medido em Pittsburg com o prédio do [estudo de caso do doc 13](../../docs/13-cidade-realista-construtores.md#13-estudo-de-caso-edifício-grande-edificioglb) (86 × 89 m, 272 m de altura): 9 lotes unidos a 320 m do centro, em 0,8 s.

> Esse prédio é de uma biblioteca comercial (doc 13 §13.4): serve para teste, fica em `.local/` e não pode ser versionado nem publicado no jogo.

#### Centro de Convenções e Centro Aquático

`bin/city-convention.js` põe o Centro de Convenções e o Centro Aquático (a arena de natação e saltos) num vão livre da cidade. As funções puras ficam em `bin/lib/convention.js`, com testes em `tests/convention.test.js`.

1. **O modelo:** lê o OBJ do projeto (3ds Max, em cm, Y para cima) e fica só com o prédio e a praça: as camadas `Layer_`, a testeira e as bandeiras. Saem os carros de demonstração (~200 mil dos 295 mil triângulos), as placas do terreno (1,5 km) e o muro de 1,2 km. O que passa da caixa do núcleo, com 2 m de folga, também sai.
2. **As cores:** o OBJ vem com as cores de arame do 3ds Max (`wire_…`), e o `OBJLoader` do conversor ignora o `.mtl`. Por isso cada camada é pintada pelo nome: vidro (transparente), esquadria, concreto, estrutura, cobertura, jardim, calçada, praça, meio-fio, pedra e placa do totem, e as seis bandeiras. As vias internas e o estacionamento viram uma placa de asfalto.
3. **Os LODs:** o GLB (centro do núcleo na origem, chão em y = 0, metros) passa pelo pipeline com o preset `scc`. Saem o LOD0, o LOD1, o LOD2 e o `.meta.json` em `<pasta-da-cidade>/convencoes/`.
4. **Os lugares:** o prédio com a praça e a arena são conferidos como o Centro Administrativo: sem lote embaixo e a 4 m ou mais do asfalto. Sem lugar livre, o script para com erro.
5. **A pista de acesso** (`--acesso x1,z1,x2,z2`, com `--acesso-largura`, 24 m por padrão): a pista dupla da rua lateral até a entrada do estacionamento. O início precisa cair no asfalto da rua; a pista começa onde o asfalto acaba e não pode cruzar outra rua, passar por um lote nem pela arena (`tracarAcesso`).
6. **O `convencoes.json`:** o modelo, o centro e o giro de cada um, e a pista (`acesso`: início, fim, largura e comprimento). O Unity (`CentroConvencoes.cs`) carrega os LODs, monta a arena e aplaina o terreno embaixo dos dois.

Em Pittsburg, os dois ficam no vão livre a leste do Parque Ecológico, perto do lago. O prédio (589 × 318 m, girado 90°) fica em `277,5773`, e a arena (90 × 120 m) em `0,5650`, entre ele e o parque. A pista de acesso sai da rua do parque (x ≈ −140) e vai reto até a entrada do estacionamento, ao norte do complexo (255,5 m):

```bash
node bin/city-convention.js ../../.local/cidades/pittsburg ../../../modelos-otimizados/ccg/ccg.obj --centro 277,5773 --angulo 1.5708 --aquatico 0,5650 --acesso -140,5976,120,5976
```

Medido em 2026-12-13: 157.050 triângulos no LOD0, 39.207 no LOD1 e 7.799 no LOD2, com 0,9 MB no LOD0, em 9 s. Os 1.800 triângulos de fora do núcleo saíram. O `ccg-auditorio.obj` da mesma pasta repete as camadas do auditório e não entra.

> O modelo é de terceiros: fica em `.local/`, fora do git.

### Editor e o JWT

O jogo abre o editor com `https://<host>/#token=<jwt>`. O fragmento não vai
ao servidor; o editor o guarda no `sessionStorage` da aba e o manda em
`Authorization: Bearer`. Em desenvolvimento, `VITE_SCC_TOKEN` (gerado por
`php bin/token-dev.php <account_id>`) ou `VITE_API_KEY` no `.env`.

### SDK PHP

```php
require 'sdk/SccBuilder.php';

use SccBuilder\SccBuilderClient;
use SccBuilder\SccBuilderException;

// Servidor a servidor (serviço World): API key
$client = new SccBuilderClient('http://localhost/scc-builder/api', 'sua-chave');

try {
    $job = $client->convertAndWait('torre.obj', [
        'optimize' => SccBuilderClient::OPTIMIZE_BALANCED,
    ]);

    $client->downloadTo($job['id'], 'saida/torre.glb');
} catch (SccBuilderException $e) {
    echo $e->getUserMessage();
}
```

---

## Estrutura

```
tools/scc-builder/
├── src/                     Frontend (editor 3D)
│   ├── viewer.js            Motor Three.js, gizmo, slicer, picking, colisores
│   ├── converter.js         Loaders/exporters com import dinâmico
│   ├── api/client.js        Cliente da API REST (JWT do jogador)
│   ├── i18n/                Português (chave), en.js, es.js
│   ├── ui/                  hierarchyTree (virtualizada), icons
│   ├── workers/             parser.worker — OBJ/STL/PLY fora da main thread
│   └── utils/               geometry, materials, optimizer, history,
│                            enginePresets (inclui "scc"), parseClient…
│
├── api/                     API REST PHP
│   ├── config.php           Bootstrap, autoload, tratamento de erros
│   ├── config.local.php     Segredos (NÃO versionado)
│   ├── convert.php · validate-lot.php · jobs.php · models.php · download.php · health.php
│   └── lib/                 Security, Jwt, LotValidator, S3Publisher,
│                            FileValidator, Storage, JobRepository…
│
├── bin/
│   ├── convert.js           CLI de conversão (--preset scc)
│   ├── worker.php           Worker da fila
│   ├── token-dev.php        JWT de desenvolvimento
│   └── lib/                 pipeline, optimize, footprint, mesh-import, gltf-build
│
├── sdk/SccBuilder.php       SDK PHP
├── deploy/                  Dockerfile e vhost do contêiner
├── tests/                   Vitest + php/ (JWT, validate-lot, HTTP) + e2e/ (Playwright)
└── storage/                 Uploads, convertidos, logs, SQLite (não versionado)
```

---

## Desenvolvimento

```bash
npm run dev            # editor em http://localhost:5173/scc-builder/
npm test               # Vitest
npm run test:php       # JWT, validate-lot e o endpoint por HTTP (php -S)
npm run lint           # ESLint (zero warnings permitidos)
npm run format         # Prettier
npm run check          # lint + format + testes + build
```

O `test:php` usa o `php` do PATH, que precisa de `pdo_sqlite` (o do WAMP tem).

---

## Segurança

- JWT HS256 do gateway SCC em todo endpoint: só HS256 (o `alg` do token não é
  obedecido), `exp` obrigatório, `iss`/`aud` conferidos quando configurados,
  `sub` restrito a caracteres seguros — ele vira pasta no bucket
- API key opcional, comparada com `hash_equals`, só para servidor a servidor
- CORS por allowlist explícita; `*` só com `allow_public` ativo
- Rate limiting por identidade + IP, com janela configurável
- Validação de upload por **magic bytes**, não só pela extensão
- Storage fora do webroot; quando isso não é possível, `.htaccess` desliga o
  motor PHP e nega acesso direto
- Downloads mediados por `download.php`, com proteção contra path traversal
- Escopo por dono: cada `account_id` só enxerga os próprios jobs
- Logs estruturados em JSONL com `request_id`

Encontrou uma vulnerabilidade? Veja o [SECURITY.md](../../SECURITY.md) do monorepo.

---

## Histórico

**v0.1.0 (SCC Builder)** — derivado do Convert3D v2.8.0: identidade pelo JWT
do gateway SCC, escopo por `account_id`, bucket SCC próprio, preset `scc`,
`validate-lot` e deploy em contêiner.

Detalhes em [`CHANGELOG.md`](CHANGELOG.md); a análise que originou a v2 do
Convert3D está em [`AUDITORIA.md`](AUDITORIA.md).

## Licença

MIT — veja [LICENSE](LICENSE).
