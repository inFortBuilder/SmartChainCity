/**
 * Leva o catálogo das casas modulares (src/casa/) para quem não roda JavaScript do editor:
 *
 * - `services/world/src/domain/modular-kit.ts`: preço, encaixe, medida e altura de cada peça, para o world orçar e
 *   conferir a casa (ADR-0002: o preço que vale é o do servidor);
 * - `client-unity/.../Resources/CasaModular/pecas.bytes`: a geometria das peças, para o jogo montar a mesma casa.
 *
 * As peças são desenhos próprios do SCC Builder (pecas3d.js); nada aqui vem de pacote comprado.
 * Rode depois de mudar uma peça, um preço ou um acabamento: node bin/casa-kit.js
 * (tests/casa-kit.test.js falha quando o arquivo do world não acompanha o catálogo.)
 *
 * O binário: "SCCP", o tamanho do cabeçalho JSON (uint32), o cabeçalho, as posições (int16, milímetros, x y z) e as
 * uvs (int16, centímetros, u v), um ponto por vértice, três vértices por triângulo, no sistema do Three.js. No fim, 9
 * bytes por vértice da folhagem, na ordem das peças: a normal (int8 x y z), a cor (uint8 r g b) e o vento (uint8:
 * balanço, tremor e fase).
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

import { ACABAMENTOS, ANDAR, GRADE, LAJE, PECAS } from '../src/casa/catalogo.js';
import { MAX_ANDAR, MAX_PECAS } from '../src/casa/casa.js';
import { CORPOS, FOLHAGEM } from '../src/casa/folhagem.js';
import { recua } from '../src/casa/lote.js';
import { desenhosParaExportar, materiaisParaExportar } from '../src/casa/pecas3d.js';

const doRepo = (caminho) => fileURLToPath(new URL(`../../../${caminho}`, import.meta.url));

/** O texto do modular-kit.ts. */
export function kitDoWorld() {
  const altura = new Map(
    desenhosParaExportar().map(({ id, pos }) => [
      id,
      Math.max(...pos.filter((_, i) => i % 3 === 1)),
    ])
  );
  const linhas = [...PECAS.values()].map((p) => {
    const medida =
      p.encaixe === 'celula'
        ? p.medida.map((n) => n * GRADE)
        : p.encaixe === 'parede'
          ? [p.medida, 0.2]
          : p.medida;
    const campos = [
      `group: '${p.valor}'`,
      `cents: ${p.preco * 100}`,
      `fit: '${p.encaixe}'`,
      `size: [${medida.join(', ')}]`,
      `heightM: ${Math.round((altura.get(p.id) ?? altura.get(`${p.id}:00`)) * 100) / 100}`,
      ...(recua(p.id) ? ['setback: true'] : []),
      ...(p.camada === 'cerca' ? ['fence: true'] : []),
    ];
    return `  ${p.id}: { ${campos.join(', ')} },`;
  });
  const acabamentos = Object.entries(ACABAMENTOS).map(
    ([k, v]) => `  ${k}: [${v.map((o) => `'${o.id}'`).join(', ')}],`
  );
  return `/**
 * As peças da casa modular. ARQUIVO GERADO por tools/scc-builder/bin/casa-kit.js a partir do catálogo do editor
 * (tools/scc-builder/src/casa/catalogo.js): mude lá e gere de novo.
 */
export interface ModularPiece {
  group: 'estrutura' | 'moveis' | 'externo';
  cents: number;
  fit: 'celula' | 'parede' | 'livre';
  /** Largura e fundo, em metros. */
  size: readonly [number, number];
  /** Altura acima do piso do andar. */
  heightM: number;
  /** Respeita o recuo do lote. */
  setback?: boolean;
  /** Pode ficar em cima da divisa. */
  fence?: boolean;
}

export const MODULAR_FLOOR_M = ${ANDAR};
export const MODULAR_SLAB_M = ${LAJE};
export const MODULAR_MAX_PIECES = ${MAX_PECAS};
export const MODULAR_MAX_FLOOR = ${MAX_ANDAR};

export const MODULAR_PIECES: Readonly<Record<string, ModularPiece>> = {
${linhas.join('\n')}
};

export const MODULAR_FINISHES = {
${acabamentos.join('\n')}
} as const;
`;
}

/** O binário das peças para o jogo. */
export function pecasDoJogo() {
  const desenhos = desenhosParaExportar();
  let inicio = 0;
  const pecas = {};
  const folhas = [];
  for (const d of desenhos) {
    pecas[d.id] = {
      inicio,
      // A folhagem diz também onde começam os dados dela, no fim do arquivo.
      grupos: d.grupos.map((g) => [
        g.material,
        g.inicio,
        g.quantos,
        ...(g.material === FOLHAGEM ? [folhas.length / 9] : []),
      ]),
    };
    for (const g of d.grupos) {
      if (g.material !== FOLHAGEM) continue;
      for (let v = g.inicio * 3; v < (g.inicio + g.quantos) * 3; v += 3)
        folhas.push(
          ...d.nor.slice(v, v + 3).map((x) => Math.round(x * 127) & 255),
          ...[...d.cor.slice(v, v + 3), ...d.vento.slice(v, v + 3)].map((x) => Math.round(x * 255))
        );
    }
    inicio += d.pos.length / 3;
  }
  const jogo = {};
  for (const p of PECAS.values())
    jogo[p.id] = { nome: p.nome, encaixe: p.encaixe, medida: [p.medida].flat() };
  const cabecalho = Buffer.from(
    JSON.stringify({
      vertices: inicio,
      pecas,
      catalogo: jogo,
      corpos: CORPOS,
      materiais: materiaisParaExportar(),
    })
  );
  const pos = Int16Array.from(desenhos.flatMap((d) => d.pos.map((v) => Math.round(v * 1000))));
  const uv = Int16Array.from(desenhos.flatMap((d) => d.uv.map((v) => Math.round(v * 100))));
  const tamanho = Buffer.alloc(4);
  tamanho.writeUInt32LE(cabecalho.length);
  return Buffer.concat([
    Buffer.from('SCCP'),
    tamanho,
    cabecalho,
    Buffer.from(pos.buffer),
    Buffer.from(uv.buffer),
    Buffer.from(folhas),
  ]);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const saidas = {
    'services/world/src/domain/modular-kit.ts': kitDoWorld(),
    'client-unity/SmartChainCity/Assets/Resources/CasaModular/pecas.bytes': pecasDoJogo(),
  };
  for (const [caminho, dados] of Object.entries(saidas)) {
    mkdirSync(dirname(doRepo(caminho)), { recursive: true });
    writeFileSync(doRepo(caminho), dados);
    console.log(`${caminho}: ${(dados.length / 1024).toFixed(0)} KB`);
  }
}
