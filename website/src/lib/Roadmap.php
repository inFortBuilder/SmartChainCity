<?php
declare(strict_types=1);

/**
 * O roadmap da home, lido do ROADMAP.md do repositório: cada "## Etapa N — Título" vira uma etapa, e cada linha das
 * tabelas que começa com um marcador vira uma entrega com o estado dela:
 *   ✅ pronto · 🟡 em andamento · ⏳ a fazer · ↪ substituído.
 * Quem fecha um épico troca o marcador no mesmo PR, e o site se atualiza sozinho. Sem o arquivo (o site publicado sem
 * o repositório) ou sem etapas nele, vale a lista fixa de src/data/roadmap.php.
 */
final class Roadmap
{
    private const MARKS = ['✅' => 'done', '🟡' => 'doing', '⏳' => 'todo', '↪' => 'replaced'];

    /** @var ?list<array> */
    private static ?array $cache = null;

    /**
     * @return list<array{code:string, title:string, status:string, items:list<array{code:string, name:string, status:string}>,
     *                    done:int, total:int}>
     */
    public static function stages(): array
    {
        if (self::$cache !== null) {
            return self::$cache;
        }
        $file = (string) cfg('roadmap_file');
        $stages = is_file($file) ? self::parse((string) file_get_contents($file)) : [];
        if (!$stages) {
            $stages = self::fallback();
        }
        return self::$cache = $stages;
    }

    /** Lê o markdown do ROADMAP.md. Público para o teste do CI. */
    public static function parse(string $md): array
    {
        $stages = [];
        $cur = null;
        foreach (preg_split('/\r?\n/', $md) as $line) {
            if (preg_match('/^## Etapa (\d+)\s+[—-]\s+(.+)$/u', $line, $m)) {
                if ($cur) {
                    $stages[] = $cur;
                }
                $title = trim(preg_replace('/\s*\(S\d.*$|\s*·.*$/u', '', $m[2]));
                $cur = ['code' => 'E' . $m[1], 'title' => $title, 'items' => []];
                continue;
            }
            if (str_starts_with($line, '## ')) {
                if ($cur) {
                    $stages[] = $cur;
                }
                $cur = null;
                continue;
            }
            if (!$cur || !preg_match('/^\|\s*(✅|🟡|⏳|↪)\s*([^|]+)\|([^|]*)\|/u', $line, $m)) {
                continue;
            }
            $first = trim($m[2]);
            if (preg_match('/^(E\d+\.\d+)\s+(.+)$/u', $first, $e)) {
                [$code, $name] = [$e[1], $e[2]];
            } else {
                // As ondas da Etapa 5: "| ⏳ 5.1 | conteúdo |".
                [$code, $name] = [$first, str_replace(';', ',', trim($m[3]))];
            }
            $cur['items'][] = ['code' => $code, 'name' => self::plain($name), 'status' => self::MARKS[$m[1]]];
        }
        if ($cur) {
            $stages[] = $cur;
        }
        $stages = array_values(array_filter($stages, fn ($s) => $s['items']));
        return array_map([self::class, 'summarize'], $stages);
    }

    /** Conta as entregas e decide o estado da etapa: concluída, em andamento ou próxima. */
    private static function summarize(array $s): array
    {
        $total = count($s['items']);
        $done = count(array_filter($s['items'], fn ($i) => in_array($i['status'], ['done', 'replaced'], true)));
        $started = count(array_filter($s['items'], fn ($i) => $i['status'] !== 'todo'));
        $s['done'] = $done;
        $s['total'] = $total;
        $s['status'] = $done === $total ? 'done' : ($started > 0 ? 'current' : 'next');
        return $s;
    }

    /**
     * A linha "**Última atualização:** AAAA-MM-DD — texto" do ROADMAP.md: a última entrega, para a home mostrar em
     * cima do roadmap. Sem a linha (ou no roteiro fixo), null.
     *
     * @return ?array{date:string, text:string}
     */
    public static function updated(?string $md = null): ?array
    {
        if ($md === null) {
            $file = (string) cfg('roadmap_file');
            $md = is_file($file) ? (string) file_get_contents($file) : '';
        }
        if (!preg_match('/^\*\*Última atualização:\*\*\s*(\d{4}-\d{2}-\d{2})\s*[—–-]\s*(.+)$/mu', $md, $m)) {
            return null;
        }
        return ['date' => $m[1], 'text' => rtrim(self::plain($m[2]), '.')];
    }

    /** Tira o markdown do nome: links, código e negrito. */
    private static function plain(string $s): string
    {
        $s = preg_replace('/\[([^\]]+)\]\([^)]*\)/u', '$1', $s);
        $s = str_replace(['`', '**'], '', $s);
        return trim(preg_replace('/\s+/u', ' ', $s));
    }

    /** A lista fixa (src/data/roadmap.php), no mesmo formato. */
    private static function fallback(): array
    {
        $data = require __DIR__ . '/../data/roadmap.php';
        return array_map(function ($s) {
            $items = array_map(fn ($it) => is_array($it) ? $it + ['code' => ''] : ['code' => '', 'name' => $it, 'status' => 'todo'], $s['items']);
            return self::summarize(['code' => $s['code'], 'title' => $s['title'], 'items' => $items]);
        }, $data);
    }
}
