<?php
// Reserva do roadmap da home: só vale quando o site não acha o ROADMAP.md do repositório (src/lib/Roadmap.php lê
// os marcadores de lá). Foto de 2026-12-13. status: done | doing | todo | replaced.
$i = static fn (string $name, string $status): array => ['name' => $name, 'status' => $status];
return [
    ['code' => 'E0', 'title' => 'Fundação', 'items' => [
        $i('Repositório e padrões', 'done'),
        $i('Simulador da economia', 'done'),
        $i('Cliente web nativo da cidade', 'done'),
        $i('SCC Builder', 'done'),
        $i('Decisões pendentes do GDD', 'doing'),
        $i('Segurança do legado', 'todo'),
        $i('Parecer jurídico', 'todo'),
    ]],
    ['code' => 'E1', 'title' => 'Vertical Slice', 'items' => [
        $i('Contas e login com carteira', 'done'),
        $i('Catálogo no Strapi 5', 'done'),
        $i('Avatar, atributos e turno de trabalho', 'done'),
        $i('Ledger do THALER', 'done'),
        $i('Célula jogável e lote poligonal', 'done'),
        $i('Observabilidade', 'done'),
    ]],
    ['code' => 'E2', 'title' => 'Alpha fechado', 'items' => [
        $i('Região A1', 'done'),
        $i('Prédios de jogadores na blockchain', 'done'),
        $i('Lucky Box', 'doing'),
        $i('Profissões, alimentação e saúde', 'doing'),
        $i('Imóveis e impostos', 'doing'),
        $i('Multiplayer por bairro', 'doing'),
        $i('Painel econômico e antifraude', 'doing'),
    ]],
    ['code' => 'E3', 'title' => 'Beta público + preparação da Mainnet', 'items' => [
        $i('Educação, lazer, fazenda e veículos', 'done'),
        $i('GameVault', 'done'),
        $i('Pets e Pet Shop', 'doing'),
        $i('Marketplace', 'doing'),
        $i('Unidades dos prédios', 'doing'),
        $i('Auditoria externa', 'doing'),
    ]],
    ['code' => 'E4', 'title' => 'Lançamento', 'items' => [
        $i('Venda de lotes da A1', 'done'),
        $i('Deploy na mainnet e TGE do SCITY', 'doing'),
        $i('Site e comunidade', 'doing'),
        $i('Espaços Spatial', 'todo'),
    ]],
    ['code' => 'E5', 'title' => 'Live Ops', 'items' => [
        $i('Abertura do anel A2', 'todo'),
        $i('Mineração, combustível e energia', 'todo'),
        $i('Staking e transporte', 'todo'),
        $i('Mobile e outros idiomas', 'todo'),
    ]],
];
