<?php
// Confere que o roadmap da home sai do ROADMAP.md: as 6 etapas, cada uma com entregas marcadas (✅ 🟡 ⏳ ↪).
// Roda no CI (job website): php website/tests/roadmap.php
declare(strict_types=1);
require __DIR__ . '/../src/bootstrap.php';

$md = (string) file_get_contents((string) cfg('roadmap_file'));
$stages = Roadmap::parse($md);
$fail = static function (string $msg): never {
    fwrite(STDERR, "roadmap: $msg\n");
    exit(1);
};
if (count($stages) !== 6) {
    $fail('esperava 6 etapas no ROADMAP.md, achei ' . count($stages));
}
foreach ($stages as $i => $s) {
    if ($s['code'] !== "E$i") {
        $fail("a etapa $i veio como {$s['code']}");
    }
    if ($s['total'] < 3) {
        $fail("{$s['code']} tem só {$s['total']} entrega(s) marcada(s)");
    }
    printf("%s %-40s %-7s %d/%d\n", $s['code'], $s['title'], $s['status'], $s['done'], $s['total']);
}
$up = Roadmap::updated($md);
if (!$up || !preg_match('/^\d{4}-\d{2}-\d{2}$/', $up['date']) || $up['text'] === '') {
    $fail('falta a linha "**Última atualização:** AAAA-MM-DD — texto" no ROADMAP.md');
}
printf("atualizado em %s: %s\n", $up['date'], $up['text']);
echo "ok\n";
