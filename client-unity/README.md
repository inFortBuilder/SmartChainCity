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

**Próximo passo** (ADR-0017): montar o quarteirão de teste com os dados do `world`.

O build legado 0.0.23 (`C:\SmartChainCity\scc_web`) não tem projeto-fonte e não é a base.

Os builds **não** são versionados aqui; o CI publica no CDN. Os modelos comprados (CGTrader) ficam fora do git.
