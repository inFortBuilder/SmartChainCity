// Interior da Casa T1 (biblioteca de imóveis, imoveis.js): três andares com móveis, gerados em código dentro da
// casca do modelo, para o avatar entrar na própria casa e andar por ela (docs/desenvolvimento/street-view.md).
//
// O modelo da casa (.local/imoveis/house-t1) é só a casca de fora: não tem lajes, paredes de dentro nem escada.
// A planta segue as imagens de referência da casa:
//
// - térreo: sala de estar à esquerda (dois sofás, mesa de centro, plantas, quadros, estante), a entrada no meio
//   com a escada logo atrás da porta, um lavabo no fundo e a garagem à direita (bicicleta, prateleiras, bancada
//   e quadro de ferramentas);
// - 1º andar: sala de TV à esquerda (sofá, TV no rack, estantes, poltrona verde), o hall com o aparador no meio,
//   e a cozinha com a mesa de jantar à direita (bancada, fogão, geladeira, armários);
// - 2º andar: a suíte à esquerda (cama de casal, guarda-roupa, criados-mudos), o banheiro no meio (box de vidro,
//   pia e vaso) e o escritório com cama de solteiro à direita (mesa, cadeira, estante).
//
// Tudo está no espaço do modelo (metros do house-pack, antes da escala da biblioteca): frente em +z, a porta em
// x = -0,35, z = 2,85. A escada é em U: o primeiro lance sobe de frente para o fundo (térreo → 1º), o patamar
// fica no fundo e o segundo lance volta para a frente (1º → 2º).
//
// A colisão é uma grade por andar (células de 5 cm): o chão de cada andar, menos as paredes e os móveis, com a
// folga do raio do avatar. Nas escadas, a altura do chão sobe em rampa; o andar em que o avatar está sai da
// altura dele.
//
// Portas e janelas abrem e fecham (E perto delas): as portas de dentro giram na dobradiça e começam fechadas (a
// porta fechada segura o avatar; o clique para andar abre as portas do caminho), as janelas correm de lado e o
// portão da garagem sobe para o forro. Dá para sentar nos sofás, nas poltronas e nas cadeiras e deitar nas camas.
//
// PREMISSAS: alturas dos andares tiradas da fachada (faixas em 2,3 m e 4,3 m); raio do avatar de 0,18 m (no
// espaço do modelo); a planta é uma só para a T1 (a T2 e a T3 usam o mesmo modelo por enquanto).

export const INTERIOR = {
  levels: [0.02, 2.36, 4.42],
  ceil: [2.3, 4.36, 6.25],
  wall: 0.08,
  radius: 0.18,
  cell: 0.05,
  bounds: { x0: -4, z0: -6.2, x1: 4, z1: 4 },
  /** Onde o avatar aparece ao entrar (logo depois da porta) e onde fica o "Sair". */
  door: { x: -0.35, z: 2.85 },
  entry: { x: -0.35, z: 2.35 },
  reach: 0.7,
};

const [Y0, Y1, Y2] = INTERIOR.levels;

/** Lances da escada: a faixa em x, de onde (z0, nível baixo) até onde (z1, nível alto). */
export const STAIRS = [
  { x0: -0.6, x1: 0.3, z0: 0.9, z1: -2.5, from: 0, to: 1 },
  { x0: 0.3, x1: 1.25, z0: -2.5, z1: 0.9, from: 1, to: 2 },
];

/** O chão de cada andar: retângulos [x0, z0, x1, z1]. */
export const FLOORS = [
  [[-3.55, -5.75, -0.7, 3.55], [-0.7, -5.75, 3.68, 2.85]],
  [[-3.55, -5.6, -0.7, 3.55], [-0.7, -5.6, 3.3, 2.85]],
  [[-3.05, -5.3, -0.7, 2.85], [-0.7, -2.2, 2.65, 2.85]],
];

/** Os vãos nas lajes (por cima das escadas): [x0, z0, x1, z1] em cada andar. */
const HOLES = [[], [[-0.7, -2.5, 1.25, 0.95]], [[0.3, -2.2, 1.25, 0.95]]];

/**
 * Paredes por andar: de a até b (eixo x ou z), com vãos ao longo dela: `d` (porta, de a até b medidos do
 * início), `w` (janela de vidro, com y0 e y1 acima do chão). `h` = altura (corrimão: 0,9).
 */
const D = (a, b) => ({ a, b, kind: 'door' });
const W = (a, b, y0, y1) => ({ a, b, y0, y1, kind: 'glass' });
export const WALLS = [
  [
    // Perímetro do térreo.
    { a: [-3.55, 3.55], b: [-0.7, 3.55], open: [W(0.3, 2.55, 0.5, 2.0)] },
    { a: [-0.7, 2.85], b: [3.68, 2.85], open: [{ a: 0.05, b: 0.65, kind: 'front' }, W(0.68, 0.85, 0.1, 2.0), { a: 2.2, b: 4.2, kind: 'garage' }] },
    { a: [-3.55, -5.75], b: [-3.55, 3.55], open: [W(3.75, 5.75, 0.6, 2.0)] },
    { a: [3.68, -5.75], b: [3.68, 2.85] },
    { a: [-3.55, -5.75], b: [3.68, -5.75], open: [W(0.55, 2.05, 0.7, 2.0)] },
    // Sala | escada e lavabo; o lavabo; o armário embaixo do 2º lance; garagem.
    { a: [-0.7, -5.75], b: [-0.7, 3.55], open: [D(1.45, 2.35), D(7.05, 8.25)] },
    { a: [-0.7, -2.55], b: [1.25, -2.55] },
    { a: [0.3, -2.55], b: [0.3, 0.9] },
    { a: [0.3, 0.9], b: [1.25, 0.9] },
    { a: [1.25, -5.75], b: [1.25, 2.85], open: [D(7.05, 8.15)] },
  ],
  [
    { a: [-3.55, 3.55], b: [-0.7, 3.55], open: [W(0.25, 2.6, 0.3, 1.8)] },
    { a: [-0.7, 2.85], b: [3.3, 2.85], open: [W(0.2, 1.7, 0.4, 1.8), W(2.3, 3.8, 0.05, 1.9)] },
    { a: [-3.55, -5.6], b: [-3.55, 3.55], open: [W(2.6, 4.6, 0.5, 1.8)] },
    { a: [3.3, -5.6], b: [3.3, 2.85], open: [W(1.6, 3.1, 0.6, 1.8)] },
    { a: [-3.55, -5.6], b: [3.3, -5.6], open: [W(5.35, 6.45, 0.9, 1.8)] },
    { a: [-0.7, -5.6], b: [-0.7, 3.55], open: [D(1.3, 2.3), D(6.9, 8.0)] },
    { a: [1.25, -5.6], b: [1.25, 2.85], open: [D(1.3, 2.3), D(6.9, 7.9)] },
    // Corrimãos em volta do vão da escada.
    // (começa 0,4 m depois do patamar: o topo do 1º lance e o pé do 2º ficam na mesma altura, e a folga do
    // corrimão não fecha a passagem no patamar)
    { a: [0.3, -2.1], b: [0.3, 0.95], h: 0.9 },
    { a: [-0.7, 0.95], b: [1.25, 0.95], h: 0.9 },
  ],
  [
    { a: [-3.05, 2.85], b: [2.65, 2.85], open: [W(0.25, 2.05, 0.3, 1.7), W(4.5, 5.5, 0.02, 1.75)] },
    { a: [-3.05, -5.3], b: [-3.05, 2.85], open: [W(3.0, 4.8, 0.5, 1.6)] },
    { a: [-3.05, -5.3], b: [-0.7, -5.3], open: [W(0.4, 1.9, 0.6, 1.6)] },
    { a: [-0.7, -2.2], b: [2.65, -2.2], open: [W(0.2, 0.8, 1.1, 1.6), W(2.2, 3.1, 0.6, 1.6)] },
    { a: [2.65, -2.2], b: [2.65, 2.85] },
    { a: [-0.7, -5.3], b: [-0.7, 2.85], open: [D(6.6, 7.7)] },
    { a: [0.3, -2.2], b: [0.3, 0.95] },
    { a: [1.25, -2.2], b: [1.25, 2.85], open: [D(3.5, 4.6)] },
    { a: [-0.7, 0.95], b: [0.3, 0.95], open: [D(0.25, 0.95)] },
  ],
];

/** O andar pela altura (no espaço do modelo). */
export const levelOf = (y) => (y >= Y2 - 0.35 ? 2 : y >= Y1 - 0.35 ? 1 : 0);

/** A altura do chão no ponto, no andar dado: a do andar, ou a rampa da escada. */
export function floorLocal(level, x, z) {
  for (const s of STAIRS) {
    if (level !== s.from && level !== s.to) continue;
    if (x < s.x0 - 0.02 || x > s.x1 + 0.02) continue;
    const lo = Math.min(s.z0, s.z1), hi = Math.max(s.z0, s.z1);
    if (z < lo || z > hi) continue;
    const t = Math.max(0, Math.min(1, (z - s.z0) / (s.z1 - s.z0)));
    return INTERIOR.levels[s.from] + t * (INTERIOR.levels[s.to] - INTERIOR.levels[s.from]);
  }
  return INTERIOR.levels[level];
}

/**
 * Grade de colisão de um andar: 1 onde dá para pisar. `solids` = retângulos dos móveis [x0, z0, x1, z1].
 * `doors` = as portas do andar ({ rect, open }): a célula do vão de uma porta fechada não é andável (`at`), mas
 * o caminho do clique (`g`) passa por ela, e quem anda abre a porta.
 */
export function buildGrid(level, solids, o = INTERIOR, doors = []) {
  const { x0, z0, x1, z1 } = o.bounds;
  const nx = Math.ceil((x1 - x0) / o.cell), nz = Math.ceil((z1 - z0) / o.cell);
  const g = new Uint8Array(nx * nz);
  const fill = ([ax, az, bx, bz], v) => {
    const i0 = Math.max(0, Math.floor((ax - x0) / o.cell)), i1 = Math.min(nx - 1, Math.ceil((bx - x0) / o.cell) - 1);
    const k0 = Math.max(0, Math.floor((az - z0) / o.cell)), k1 = Math.min(nz - 1, Math.ceil((bz - z0) / o.cell) - 1);
    for (let k = k0; k <= k1; k++) for (let i = i0; i <= i1; i++) g[k * nx + i] = v;
  };
  const r = o.radius;
  for (const rect of FLOORS[level]) fill(rect, 1);
  // Paredes (menos as portas), com a folga do raio.
  const t = o.wall / 2 + r;
  for (const w of WALLS[level]) {
    for (const [a, b] of wallRuns(w)) {
      if (w.a[1] === w.b[1]) fill([Math.min(a, b) - r, w.a[1] - t, Math.max(a, b) + r, w.a[1] + t], 0);
      else fill([w.a[0] - t, Math.min(a, b) - r, w.a[0] + t, Math.max(a, b) + r], 0);
    }
  }
  for (const [ax, az, bx, bz] of solids) fill([ax - r, az - r, bx + r, bz + r], 0);
  const door = new Int16Array(nx * nz).fill(-1);
  doors.forEach((d, id) => {
    const [ax, az, bx, bz] = d.rect;
    const i0 = Math.max(0, Math.floor((ax - x0) / o.cell)), i1 = Math.min(nx - 1, Math.ceil((bx - x0) / o.cell) - 1);
    const k0 = Math.max(0, Math.floor((az - z0) / o.cell)), k1 = Math.min(nz - 1, Math.ceil((bz - z0) / o.cell) - 1);
    for (let k = k0; k <= k1; k++) for (let i = i0; i <= i1; i++) if (g[k * nx + i]) door[k * nx + i] = id;
  });
  const cellAt = (x, z) => {
    const i = Math.floor((x - x0) / o.cell), k = Math.floor((z - z0) / o.cell);
    return i >= 0 && k >= 0 && i < nx && k < nz ? k * nx + i : -1;
  };
  return {
    nx, nz, g, x0, z0, cell: o.cell,
    at(x, z) {
      const c = cellAt(x, z);
      if (c < 0 || !g[c]) return 0;
      return door[c] < 0 || doors[door[c]].open ? 1 : 0;
    },
    /** A porta no ponto (índice em `doors`), ou -1. */
    doorAt(x, z) {
      const c = cellAt(x, z);
      return c < 0 ? -1 : door[c];
    },
    count: () => g.reduce((s, v) => s + v, 0),
  };
}

/**
 * Caminho do clique dentro da casa, na própria grade de colisão do andar (alinhada com as paredes): A* em 8
 * direções sem cortar quina, do ponto andável mais perto da origem até o mais perto do destino, alisado por linha
 * de visada. Os pontos ficam a uma célula das bordas (a grade "encolhida"), para o avatar, que chega perto de
 * cada ponto e não nele, não raspar a quina. `goalOk(x, z)` filtra o ponto de chegada quando o clique cai num
 * móvel (o mais perto na mesma altura, e não no vão da escada). Devolve os pontos ({x, z}, sem a origem) ou null.
 */
export function pathLocal(grid, from, to, goalOk = () => true) {
  const { nx, nz, g, x0, z0, cell } = grid;
  const cellOf = (x, z) => [Math.floor((x - x0) / cell), Math.floor((z - z0) / cell)];
  const raw1 = (i, k) => i >= 0 && k >= 0 && i < nx && k < nz && g[k * nx + i] === 1;
  const free = (i, k) => raw1(i, k) && raw1(i + 1, k) && raw1(i - 1, k) && raw1(i, k + 1) && raw1(i, k - 1);
  const at = (i, k) => ({ x: x0 + (i + 0.5) * cell, z: z0 + (k + 0.5) * cell });
  const nearest = ([i, k], max, ok = () => true) => {
    for (let r = 0; r <= max; r++)
      for (let dk = -r; dk <= r; dk++)
        for (let di = -r; di <= r; di++) {
          if (Math.max(Math.abs(di), Math.abs(dk)) !== r || !free(i + di, k + dk)) continue;
          const p = at(i + di, k + dk);
          if (ok(p.x, p.z)) return [i + di, k + dk];
        }
    return null;
  };
  const s = nearest(cellOf(from.x, from.z), 10), t = nearest(cellOf(to.x, to.z), 30, goalOk);
  if (!s || !t) return null;
  const idx = (i, k) => k * nx + i;
  const cost = new Float32Array(nx * nz).fill(Infinity);
  const came = new Int32Array(nx * nz).fill(-1);
  const closed = new Uint8Array(nx * nz);
  const heap = [];
  const push = (f, k) => {
    heap.push([f, k]);
    for (let i = heap.length - 1; i > 0; ) {
      const p = (i - 1) >> 1;
      if (heap[p][0] <= heap[i][0]) break;
      [heap[p], heap[i]] = [heap[i], heap[p]];
      i = p;
    }
  };
  const pop = () => {
    const top = heap[0], last = heap.pop();
    if (heap.length) {
      heap[0] = last;
      for (let i = 0; ; ) {
        const l = 2 * i + 1, r = l + 1;
        let m = i;
        if (l < heap.length && heap[l][0] < heap[m][0]) m = l;
        if (r < heap.length && heap[r][0] < heap[m][0]) m = r;
        if (m === i) break;
        [heap[m], heap[i]] = [heap[i], heap[m]];
        i = m;
      }
    }
    return top;
  };
  const h = (i, k) => {
    const a = Math.abs(i - t[0]), b = Math.abs(k - t[1]);
    return a + b + (Math.SQRT2 - 2) * Math.min(a, b);
  };
  const goal = idx(t[0], t[1]), start = idx(s[0], s[1]);
  cost[start] = 0;
  push(h(s[0], s[1]), start);
  const N8 = [[1, 0, 1], [-1, 0, 1], [0, 1, 1], [0, -1, 1], [1, 1, Math.SQRT2], [1, -1, Math.SQRT2], [-1, 1, Math.SQRT2], [-1, -1, Math.SQRT2]];
  while (heap.length) {
    const [, k] = pop();
    if (closed[k]) continue;
    closed[k] = 1;
    if (k === goal) break;
    const i = k % nx, r = (k / nx) | 0;
    for (const [di, dk, w] of N8) {
      const ni = i + di, nk = r + dk;
      if (!free(ni, nk) || (di && dk && (!free(i + di, r) || !free(i, r + dk)))) continue;
      const n = idx(ni, nk), c = cost[k] + w;
      if (c < cost[n]) {
        cost[n] = c;
        came[n] = k;
        push(c + h(ni, nk), n);
      }
    }
  }
  if (came[goal] === -1 && goal !== start) return null;
  const center = (k) => ({ x: x0 + ((k % nx) + 0.5) * cell, z: z0 + (((k / nx) | 0) + 0.5) * cell });
  const raw = [];
  for (let k = goal; k !== -1; k = came[k]) raw.push(center(k));
  raw.reverse();
  // Linha de visada: todos os pontos a cada 1/4 de célula andáveis.
  const clear = (a, b) => {
    const n = Math.max(1, Math.ceil(Math.hypot(b.x - a.x, b.z - a.z) / (cell / 4)));
    for (let j = 1; j <= n; j++) {
      const [i, k] = cellOf(a.x + ((b.x - a.x) * j) / n, a.z + ((b.z - a.z) * j) / n);
      if (!free(i, k)) return false;
    }
    return true;
  };
  const out = [];
  let a = from;
  for (let i = 0; i < raw.length; ) {
    let j = raw.length - 1;
    while (j > i && !clear(a, raw[j])) j--;
    out.push(raw[j]);
    a = raw[j];
    i = j + 1;
  }
  if (raw1(...cellOf(to.x, to.z)) && clear(a, to)) out.push({ x: to.x, z: to.z });
  return out;
}

/** Os trechos cheios (que seguram o avatar) de uma parede, em coordenadas do eixo dela: tudo menos as portas. */
function wallRuns(w) {
  const alongX = w.a[1] === w.b[1];
  const s = alongX ? w.a[0] : w.a[1], e = alongX ? w.b[0] : w.b[1];
  const doors = (w.open ?? []).filter((o) => o.kind === 'door').sort((p, q) => p.a - q.a);
  const out = [];
  let at = s;
  for (const d of doors) {
    out.push([at, s + d.a]);
    at = s + d.b;
  }
  out.push([at, e]);
  return out.filter(([a, b]) => b - a > 1e-3);
}

// ---------------------------------------------------------------------------------------------------------
// Malhas

function canvasTexture(THREE, draw, size = 256, repeat = 1) {
  const c = document.createElement('canvas');
  c.width = c.height = size;
  draw(c.getContext('2d'), size);
  const t = new THREE.CanvasTexture(c);
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.repeat.set(repeat, repeat);
  t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 4;
  return t;
}

function materials(THREE) {
  const std = (color, o = {}) => new THREE.MeshStandardMaterial({ color, roughness: 0.75, ...o });
  // Assoalho de tábuas, piso cerâmico e cimento queimado, desenhados no canvas (sem arquivo).
  const wood = canvasTexture(THREE, (g, n) => {
    const tones = ['#a8794f', '#9c6e46', '#b3845a', '#a27249', '#ad7d52'];
    for (let i = 0; i < 8; i++) {
      g.fillStyle = tones[i % tones.length];
      g.fillRect(0, (i * n) / 8, n, n / 8);
      g.fillStyle = 'rgba(60,35,15,.35)';
      g.fillRect(0, (i * n) / 8, n, 2);
      g.fillRect(((i * 97) % 7) * (n / 7), (i * n) / 8, 2, n / 8);
    }
  }, 256, 1);
  const tile = canvasTexture(THREE, (g, n) => {
    g.fillStyle = '#e9e6e1';
    g.fillRect(0, 0, n, n);
    g.strokeStyle = '#bdb8b0';
    g.lineWidth = 3;
    for (let i = 0; i <= 4; i++) {
      g.beginPath(); g.moveTo(0, (i * n) / 4); g.lineTo(n, (i * n) / 4); g.stroke();
      g.beginPath(); g.moveTo((i * n) / 4, 0); g.lineTo((i * n) / 4, n); g.stroke();
    }
  });
  const concrete = canvasTexture(THREE, (g, n) => {
    g.fillStyle = '#a9a6a1';
    g.fillRect(0, 0, n, n);
    for (let i = 0; i < 900; i++) {
      g.fillStyle = `rgba(${i % 2 ? 255 : 40},${i % 2 ? 255 : 40},${i % 2 ? 255 : 40},.06)`;
      g.fillRect((i * 37) % n, (i * 91) % n, 3, 3);
    }
  });
  const floor = (map) => (rx, rz = rx) => {
    const m = map.clone();
    m.needsUpdate = true;
    m.repeat.set(rx, rz);
    return std(0xffffff, { map: m, roughness: 0.6 });
  };
  return {
    wall: std(0xf2eee8, { roughness: 0.95, side: THREE.DoubleSide }),
    accent: std(0x5b6b73, { roughness: 0.9, side: THREE.DoubleSide }),
    ceiling: std(0xfbfaf7, { roughness: 1 }),
    slabEdge: std(0xdedad3),
    wood: floor(wood),
    tile: floor(tile),
    concrete: floor(concrete),
    glass: new THREE.MeshStandardMaterial({ color: 0xbfd9e6, roughness: 0.05, metalness: 0.1, transparent: true, opacity: 0.28, side: THREE.DoubleSide, depthWrite: false }),
    frame: std(0x2b2b2b, { roughness: 0.5, metalness: 0.4 }),
    door: std(0x8a5a33, { roughness: 0.55 }),
    darkWood: std(0x5c3d26, { roughness: 0.6 }),
    lightWood: std(0xc8a57e, { roughness: 0.6 }),
    white: std(0xf5f5f2, { roughness: 0.4 }),
    fabricGray: std(0x8f949a, { roughness: 1 }),
    fabricBeige: std(0xd8cbb3, { roughness: 1 }),
    fabricGreen: std(0x4f7a4a, { roughness: 1 }),
    fabricBlue: std(0x4b6584, { roughness: 1 }),
    linen: std(0xf1ede4, { roughness: 1 }),
    rug: std(0xb9a58b, { roughness: 1 }),
    metal: std(0x9aa1a8, { roughness: 0.35, metalness: 0.8 }),
    black: std(0x1d1f22, { roughness: 0.4 }),
    screen: std(0x0d1117, { roughness: 0.2, emissive: 0x10233a, emissiveIntensity: 0.6 }),
    steel: std(0xc9ced3, { roughness: 0.3, metalness: 0.7 }),
    leaf: std(0x3f7d3a, { roughness: 0.9 }),
    pot: std(0xb5653d, { roughness: 0.9 }),
    lamp: std(0xfff3d6, { emissive: 0xffe2a8, emissiveIntensity: 1.2 }),
    garage: std(0x6b6f73, { roughness: 0.6, metalness: 0.3 }),
    red: std(0xb83a32, { roughness: 0.5 }),
    orange: std(0xd9822b, { roughness: 0.7 }),
    art: [std(0x3d6f8e), std(0xc9773c), std(0x7c9a63), std(0x9a4f6b)],
  };
}

/**
 * Monta o interior (um THREE.Group no espaço do modelo) e as grades de colisão. Devolve também os pontos de
 * uso (geladeira, fogão, cama, banho), as paredes de cada andar (para a câmera) e a luz.
 */
export function buildHouseInterior(THREE, o = INTERIOR) {
  const M = materials(THREE);
  const root = new THREE.Group();
  root.name = 'interior-casa';
  const levels = [0, 1, 2].map((l) => {
    const g = new THREE.Group();
    g.name = `andar-${l}`;
    root.add(g);
    return g;
  });
  const solids = [[], [], []];
  const walls = [[], [], []];
  const spots = [];

  const box = (l, w, h, d, x, y, z, mat, { solid = false, wall = false, rotY = 0 } = {}) => {
    const m = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat);
    m.position.set(x, o.levels[l] + y + h / 2, z);
    m.rotation.y = rotY;
    levels[l].add(m);
    if (solid) {
      const sw = rotY ? d : w, sd = rotY ? w : d;
      solids[l].push([x - sw / 2, z - sd / 2, x + sw / 2, z + sd / 2]);
    }
    if (wall) walls[l].push(m);
    return m;
  };
  const cyl = (l, r, h, x, y, z, mat, seg = 16) => {
    const m = new THREE.Mesh(new THREE.CylinderGeometry(r, r, h, seg), mat);
    m.position.set(x, o.levels[l] + y + h / 2, z);
    levels[l].add(m);
    return m;
  };
  const sphere = (l, r, x, y, z, mat) => {
    const m = new THREE.Mesh(new THREE.SphereGeometry(r, 14, 10), mat);
    m.position.set(x, o.levels[l] + y, z);
    levels[l].add(m);
    return m;
  };

  // ---- Lajes: piso em cima, forro embaixo (o forro do andar de baixo). ----
  const slab = (l, [ax, az, bx, bz], topMat, repeat) => {
    const w = bx - ax, d = bz - az;
    if (w <= 0.01 || d <= 0.01) return;
    const geo = new THREE.BoxGeometry(w, 0.06, d);
    const top = topMat(w / repeat, d / repeat);
    const m = new THREE.Mesh(geo, [M.slabEdge, M.slabEdge, top, M.ceiling, M.slabEdge, M.slabEdge]);
    m.position.set((ax + bx) / 2, o.levels[l] - 0.03, (az + bz) / 2);
    levels[l].add(m);
  };
  /** Um retângulo menos os vãos (até um vão por retângulo, o caso da planta). */
  const minus = (r, holes) => {
    for (const h of holes) {
      if (h[0] >= r[2] || h[2] <= r[0] || h[1] >= r[3] || h[3] <= r[1]) continue;
      const [ax, az, bx, bz] = r;
      return [
        [ax, az, h[0], bz], [h[2], az, bx, bz],
        [Math.max(ax, h[0]), az, Math.min(bx, h[2]), h[1]], [Math.max(ax, h[0]), h[3], Math.min(bx, h[2]), bz],
      ].filter(([a, b, c, d]) => c - a > 0.01 && d - b > 0.01);
    }
    return [r];
  };
  FLOORS.forEach((rects, l) => rects.forEach((r) => minus(r, HOLES[l]).forEach((p) => slab(l, p, M.wood, 1.6))));
  // O forro do último andar (o telhado).
  for (const [ax, az, bx, bz] of FLOORS[2]) {
    const m = new THREE.Mesh(new THREE.BoxGeometry(bx - ax, 0.05, bz - az), M.ceiling);
    m.position.set((ax + bx) / 2, o.ceil[2] + 0.025, (az + bz) / 2);
    levels[2].add(m);
    walls[2].push(m);
  }
  // Pisos dos cômodos molhados e da garagem.
  const overlay = (l, [ax, az, bx, bz], mat, repeat) => {
    const m = new THREE.Mesh(new THREE.PlaneGeometry(bx - ax, bz - az), mat((bx - ax) / repeat, (bz - az) / repeat));
    m.rotation.x = -Math.PI / 2;
    m.position.set((ax + bx) / 2, o.levels[l] + 0.004, (az + bz) / 2);
    levels[l].add(m);
  };
  overlay(0, [1.25, -5.75, 3.68, 2.85], M.concrete, 2.5);
  overlay(0, [-0.7, -5.75, 1.25, -2.55], M.tile, 0.6);
  overlay(1, [1.25, -5.6, 3.3, -1.0], M.tile, 0.6);
  overlay(2, [-0.7, -2.2, 0.3, 0.95], M.tile, 0.6);

  // ---- Paredes com portas e janelas. ----
  // O que abre e fecha: doors[l] = { rect (vão na grade), pivot, open, target, spots }, windows, garage.
  const doors = [[], [], []];
  const windows = [];
  let garage = null;
  WALLS.forEach((list, l) => {
    const H = o.ceil[l] - o.levels[l];
    for (const w of list) {
      const alongX = w.a[1] === w.b[1];
      const s = alongX ? w.a[0] : w.a[1], e = alongX ? w.b[0] : w.b[1];
      const fixed = alongX ? w.a[1] : w.a[0];
      const h = w.h ?? H;
      // Um pedaço de parede de `a` até `b` (no eixo), de y0 a y1.
      const piece = (a, b, y0, y1, mat = M.wall) => {
        if (b - a < 0.01 || y1 - y0 < 0.01) return;
        const len = b - a, mid = (a + b) / 2;
        const m = alongX
          ? box(l, len, y1 - y0, o.wall, mid, y0, fixed, mat, { wall: true })
          : box(l, o.wall, y1 - y0, len, fixed, y0, mid, mat, { wall: true });
        return m;
      };
      if (w.h) {
        // Corrimão: mureta de vidro com a borda de madeira.
        const len = e - s, mid = (s + e) / 2;
        if (alongX) {
          box(l, len, h - 0.05, 0.03, mid, 0, fixed, M.glass);
          box(l, len, 0.05, 0.08, mid, h - 0.05, fixed, M.darkWood);
        } else {
          box(l, 0.03, h - 0.05, len, fixed, 0, mid, M.glass);
          box(l, 0.08, 0.05, len, fixed, h - 0.05, mid, M.darkWood);
        }
        continue;
      }
      const opens = [...(w.open ?? [])].sort((p, q) => p.a - q.a);
      let at = s;
      for (const op of opens) {
        const a = s + op.a, b = s + op.b;
        piece(at, a, 0, H);
        if (op.kind === 'door') {
          piece(a, b, 2.0, H); // verga
          doorLeaf(l, alongX, fixed, a, b);
        } else if (op.kind === 'glass') {
          piece(a, b, 0, op.y0);
          piece(a, b, op.y1, H);
          const len = b - a, mid = (a + b) / 2;
          const g = alongX ? box(l, len, op.y1 - op.y0, 0.02, mid, op.y0, fixed, M.glass) : box(l, 0.02, op.y1 - op.y0, len, fixed, op.y0, mid, M.glass);
          g.renderOrder = 2;
          // Janela de correr: o vidro anda meia largura para o lado (as estreitas, ao lado da porta, não).
          if (len >= 0.4) {
            const inward = alongX ? (fixed > -1.4 ? -1 : 1) : fixed > 0 ? -1 : 1;
            const p = alongX ? { x: mid, z: fixed + inward * 0.5 } : { x: fixed + inward * 0.5, z: mid };
            const win = { level: l, mesh: g, axis: alongX ? 'x' : 'z', base: mid, slide: len * 0.48, open: false, k: 0, door: op.y0 < 0.15 };
            windows.push(win);
            spots.push({ level: l, ...p, act: 'window', ref: win, label: () => `${win.open ? 'Fechar' : 'Abrir'} ${win.door ? 'a porta de vidro' : 'a janela'}` });
          }
          // Caixilho.
          if (alongX) box(l, len, 0.04, o.wall + 0.02, mid, op.y0 - 0.02, fixed, M.frame);
          else box(l, o.wall + 0.02, 0.04, len, fixed, op.y0 - 0.02, mid, M.frame);
        } else if (op.kind === 'front') {
          // A porta da frente, de madeira, fechada (para sair, o E perto dela).
          piece(a, b, 2.0, H);
          const len = b - a, mid = (a + b) / 2;
          box(l, len, 2.0, 0.06, mid, 0, fixed, M.door, { wall: true });
          box(l, 0.04, 0.04, 0.12, a + len * 0.85, 1.0, fixed - 0.05, M.steel);
        } else if (op.kind === 'garage') {
          piece(a, b, 2.05, H);
          const len = b - a, mid = (a + b) / 2;
          const slats = [];
          for (let k = 0; k < 8; k++) slats.push(box(l, len, 0.25, 0.05, mid, k * 0.256, fixed, M.garage, { wall: true }));
          garage = { level: l, slats, fixed, open: false, k: 0 };
          spots.push({ level: l, x: mid, z: fixed - 0.6, act: 'garage', ref: garage, label: () => (garage.open ? 'Fechar o portão' : 'Abrir o portão') });
        }
        at = b;
      }
      piece(at, e, 0, H);
    }
  });

  // ---- Escadas: degraus maciços de madeira e o corrimão. ----
  for (const st of STAIRS) {
    const n = 14;
    const yA = o.levels[st.from], yB = o.levels[st.to];
    const run = (st.z1 - st.z0) / n;
    for (let i = 0; i < n; i++) {
      const top = ((i + 1) / n) * (yB - yA);
      const zc = st.z0 + run * (i + 0.5);
      box(st.from, st.x1 - st.x0, top, Math.abs(run), (st.x0 + st.x1) / 2, 0, zc, M.lightWood);
    }
    // Corrimão inclinado no lado de dentro do U.
    const len = Math.hypot(st.z1 - st.z0, yB - yA);
    const rail = new THREE.Mesh(new THREE.CylinderGeometry(0.025, 0.025, len, 8), M.darkWood);
    const xr = st.from === 0 ? st.x1 - 0.06 : st.x0 + 0.06;
    rail.position.set(xr, (yA + yB) / 2 + 0.9, (st.z0 + st.z1) / 2);
    rail.lookAt(xr, yB + 0.9, st.z1);
    rail.rotateX(Math.PI / 2);
    levels[st.from].add(rail);
  }

  // ---- Móveis: térreo. ----
  // Sala de estar.
  box(0, 2.0, 0.005, 1.6, -2.25, 0, 1.1, M.rug);
  sofa(0, -3.15, 1.2, Math.PI / 2, 2.0, M.fabricGray);
  sofa(0, -2.2, -0.75, 0, 1.6, M.fabricBeige);
  box(0, 0.9, 0.38, 0.55, -2.25, 0, 1.1, M.lightWood, { solid: true });
  plant(0, -3.25, 3.25, 0.9);
  plant(0, -1.0, 3.25, 0.7);
  plant(0, -1.0, -5.4, 0.8);
  floorLamp(0, -3.25, -0.4);
  frame(0, 'x', -3.5, 1.4, 1.2, 1.0, 0.7, 0);
  frame(0, 'x', -3.5, 1.5, 2.3, 0.5, 0.5, 1);
  bookshelf(0, 'x', -3.4, -3.5, 2.0, 1.9);
  armchair(0, -2.5, -3.2, -Math.PI / 2, M.fabricBlue);
  box(0, 0.4, 0.5, 0.4, -2.55, 0, -4.1, M.darkWood, { solid: true });
  // Entrada.
  box(0, 0.7, 0.005, 0.5, -0.35, 0, 2.5, M.darkWood);
  box(0, 0.8, 0.45, 0.32, 0.72, 0, 2.62, M.lightWood, { solid: true });
  plant(0, 1.05, 1.15, 0.6);
  frame(0, 'z', 2.78, 1.4, 0.72, 0.6, 0.4, 2);
  // Lavabo.
  toilet(0, 0.85, -5.35, 0);
  sink(0, -0.2, -5.5, 0);
  // Garagem.
  bike(0, 1.75, -0.6);
  shelves(0, 3.42, -2.2, 'x');
  box(0, 1.5, 0.9, 0.55, 2.55, 0, -5.4, M.darkWood, { solid: true });
  box(0, 1.6, 0.9, 0.03, 2.55, 1.15, -5.7, M.lightWood);
  for (let k = 0; k < 6; k++) box(0, 0.05, 0.3 + (k % 3) * 0.1, 0.04, 1.95 + k * 0.22, 1.4, -5.66, k % 2 ? M.red : M.metal);
  box(0, 0.5, 0.35, 0.4, 3.3, 0, 1.9, M.orange, { solid: true });
  box(0, 0.5, 0.35, 0.4, 3.3, 0.35, 1.9, M.orange);

  // ---- 1º andar. ----
  // Sala de TV.
  box(1, 1.8, 0.005, 1.5, -2.55, 0, 1.4, M.rug);
  box(1, 0.45, 0.5, 1.7, -3.3, 0, 1.4, M.darkWood, { solid: true });
  box(1, 0.06, 0.75, 1.35, -3.3, 0.55, 1.4, M.black);
  box(1, 0.065, 0.7, 1.28, -3.29, 0.575, 1.4, M.screen);
  // O sofá fica a 0,8 m da parede do hall: a passagem da porta para a frente da sala fica livre.
  sofa(1, -1.75, 1.4, -Math.PI / 2, 1.8, M.fabricGray);
  box(1, 0.4, 0.35, 0.9, -2.6, 0, 1.4, M.lightWood, { solid: true });
  armchair(1, -2.4, -0.6, 0.3, M.fabricGreen);
  bookshelf(1, 'x', -3.4, -2.5, 2.0, 1.85);
  bookshelf(1, 'z', -5.42, -2.2, 1.5, 1.85);
  plant(1, -3.25, 3.25, 0.8);
  floorLamp(1, -1.1, -0.2);
  // Hall e patamar.
  box(1, 1.3, 0.75, 0.38, 0.25, 0, 2.6, M.darkWood, { solid: true });
  frame(1, 'z', 2.78, 1.6, 0.25, 0.9, 0.55, 3);
  plant(1, 1.0, -5.3, 0.7);
  frame(1, 'z', -5.55, 1.5, 0.25, 0.8, 0.5, 0);
  // Cozinha.
  box(1, 0.6, 0.9, 3.1, 3.0, 0, -3.95, M.white, { solid: true });
  box(1, 0.62, 0.04, 3.12, 3.0, 0.9, -3.95, M.black);
  box(1, 0.35, 0.6, 3.1, 3.12, 1.3, -3.95, M.white);
  box(1, 0.5, 0.02, 0.5, 3.0, 0.94, -4.6, M.black);
  for (const dz of [-0.12, 0.12]) for (const dx of [-0.12, 0.12]) cyl(1, 0.07, 0.01, 3.0 + dx, 0.95, -4.6 + dz, M.metal);
  box(1, 0.02, 0.55, 0.55, 2.69, 0.15, -4.6, M.black);
  box(1, 0.45, 0.02, 0.6, 3.0, 0.92, -3.4, M.steel);
  box(1, 0.7, 1.9, 0.7, 2.95, 0, -1.9, M.steel, { solid: true });
  box(1, 0.02, 0.5, 0.03, 2.59, 1.1, -1.7, M.black);
  // Mesa de jantar e cadeiras.
  box(1, 0.75, 0.05, 1.5, 2.3, 0.72, 0.7, M.lightWood);
  for (const [dx, dz] of [[-0.3, -0.65], [0.3, -0.65], [-0.3, 0.65], [0.3, 0.65]]) cyl(1, 0.03, 0.72, 2.3 + dx, 0, 0.7 + dz, M.darkWood, 6);
  solids[1].push([2.3 - 0.38, 0.7 - 0.75, 2.3 + 0.38, 0.7 + 0.75]);
  for (const dz of [-0.45, 0.05, 0.55]) {
    chair(1, 1.72, 0.7 + dz - 0.05, Math.PI / 2);
    chair(1, 2.88, 0.7 + dz - 0.05, -Math.PI / 2);
  }
  pendant(1, 2.3, 0.7);
  plant(1, 3.05, 2.6, 0.6);

  // ---- 2º andar. ----
  // Suíte.
  bed(2, -2.15, -0.2, 1.6, M.fabricBeige, 0, 1.7);
  box(2, 0.4, 0.5, 0.4, -2.85, 0, -1.25, M.darkWood, { solid: true });
  box(2, 0.4, 0.5, 0.4, -2.85, 0, 0.85, M.darkWood, { solid: true });
  sphere(2, 0.1, -2.85, 0.62, -1.25, M.lamp);
  sphere(2, 0.1, -2.85, 0.62, 0.85, M.lamp);
  box(2, 1.8, 1.8, 0.6, -1.95, 0, -4.95, M.lightWood, { solid: true });
  box(2, 0.01, 1.7, 0.02, -1.95, 0.05, -4.64, M.darkWood);
  box(2, 2.0, 0.005, 1.4, -1.9, 0, 1.6, M.rug);
  frame(2, 'x', -3.0, 1.6, -0.2, 1.2, 0.45, 1);
  plant(2, -2.8, 2.55, 0.7);
  box(2, 0.45, 0.8, 1.0, -2.8, 0, -3.2, M.white, { solid: true });
  // Banheiro.
  box(2, 0.45, 1.7, 0.02, -0.425, 0.03, -1.3, M.glass);
  box(2, 0.95, 0.03, 0.9, -0.2, 0, -1.75, M.white);
  cyl(2, 0.08, 0.02, -0.2, 1.65, -1.75, M.steel);
  toilet(2, -0.45, -0.75, Math.PI / 2);
  sink(2, -0.48, -0.05, Math.PI / 2);
  // Escritório.
  box(2, 1.0, 0.04, 0.55, 2.0, 0.72, -1.85, M.lightWood);
  box(2, 0.04, 0.72, 0.5, 1.52, 0, -1.85, M.black);
  box(2, 0.04, 0.72, 0.5, 2.48, 0, -1.85, M.black);
  solids[2].push([1.5, -2.15, 2.5, -1.58]);
  box(2, 0.5, 0.3, 0.04, 2.0, 0.76, -2.0, M.screen);
  chair(2, 2.0, -1.35, Math.PI, M.black);
  bed(2, 2.23, 0.8, 0.75, M.fabricBlue, Math.PI / 2);
  bookshelf(2, 'x', 2.5, -0.9, 0.8, 1.6, true);
  plant(2, 1.45, 2.6, 0.5);

  // ---- Luminárias (emissivas) no forro. ----
  const lamps = [
    [0, -2.2, 1.1], [0, -2.2, -3.5], [0, -0.2, 1.9], [0, 0.3, -4.2], [0, 2.4, -1.5],
    [1, -2.3, 1.2], [1, -2.2, -3.4], [1, 0.25, 1.9], [1, 0.25, -4.2], [1, 2.4, -3.6],
    [2, -1.9, -0.2], [2, -1.9, -3.8], [2, -0.2, -0.3], [2, 0.25, 1.9], [2, 1.95, 0.4],
  ];
  for (const [l, x, z] of lamps) {
    const m = new THREE.Mesh(new THREE.CylinderGeometry(0.16, 0.16, 0.03, 18), M.lamp);
    m.position.set(x, o.ceil[l] - 0.03, z);
    levels[l].add(m);
  }

  // ---- Pontos de uso (E): o que o jogo da casa faz em cada um (casa-jogo.js). ----
  spots.push(
    { level: 1, x: 2.4, z: -1.9, act: 'eat', label: 'Comer da geladeira' },
    { level: 1, x: 2.4, z: -4.6, act: 'cook', label: 'Cozinhar (fogão)' },
    // Camas: deita com os pés em `lie` e a cabeça para a cabeceira (`head`), no colchão (0,5 m).
    { level: 2, x: -1.45, z: 0.95, act: 'sleep8', label: 'Deitar e dormir 8 h', lie: { x: -1.4, z: 0.2, head: [-1, 0], y: 0.5 } },
    { level: 2, x: -1.45, z: -1.35, act: 'sleep4', label: 'Deitar e cochilar 4 h', lie: { x: -1.4, z: -0.6, head: [-1, 0], y: 0.5 } },
    { level: 2, x: 1.66, z: 0.8, act: 'sleep4', label: 'Deitar e cochilar 4 h', lie: { x: 2.23, z: -0.1, head: [0, 1], y: 0.5 } },
    { level: 2, x: -0.15, z: -1.65, act: 'banho', label: 'Tomar banho' },
    { level: 2, x: -0.05, z: -0.05, act: 'dentes', label: 'Escovar os dentes' },
    { level: 0, x: -0.2, z: -4.95, act: 'maos', label: 'Lavar as mãos' },
    { level: 0, x: o.entry.x, z: o.entry.z + 0.15, act: 'sair', label: 'Sair da casa' },
  );
  // Assentos: onde senta (x, z, de frente para `face`) e de onde chega (o ponto do E, onde levanta).
  const seat = (level, x, z, face, at, label) => spots.push({ level, x: at[0], z: at[1], act: 'sit', label, seat: { x, z, face } });
  seat(0, -3.08, 0.7, [1, 0], [-2.45, 0.45], 'Sentar no sofá');
  seat(0, -3.08, 1.7, [1, 0], [-2.45, 1.95], 'Sentar no sofá');
  seat(0, -2.6, -0.7, [0, 1], [-2.6, -0.05], 'Sentar no sofá');
  seat(0, -1.8, -0.7, [0, 1], [-1.8, -0.05], 'Sentar no sofá');
  seat(0, -2.55, -3.2, [-1, 0], [-2.5, -2.45], 'Sentar na poltrona');
  seat(1, -1.82, 0.95, [-1, 0], [-1.75, 0.25], 'Sentar no sofá');
  seat(1, -1.82, 1.85, [-1, 0], [-1.75, 2.55], 'Sentar no sofá');
  seat(1, -2.4, -0.6, [Math.sin(0.3), Math.cos(0.3)], [-2.2, 0.05], 'Sentar na poltrona');
  for (const z of [0.2, 0.7, 1.2]) {
    seat(1, 1.72, z, [1, 0], [1.6, z], 'Sentar à mesa');
    seat(1, 2.88, z, [-1, 0], [2.97, z], 'Sentar à mesa');
  }
  seat(2, 2.0, -1.4, [0, -1], [1.8, -0.9], 'Sentar na cadeira');

  root.traverse((m) => {
    if (m.isMesh) {
      m.castShadow = false;
      m.receiveShadow = false;
    }
  });

  const grids = [0, 1, 2].map((l) => buildGrid(l, solids[l], o, doors[l]));

  /** Abre ou fecha (a porta, a janela, o portão); `open` força o estado. */
  const toggle = (thing, open = !thing.open) => {
    thing.open = open;
  };
  /** A cada quadro: as portas giram, as janelas correm e o portão sobe, devagar até o estado pedido. */
  const animate = (dt) => {
    const step = Math.min(1, dt * 4);
    for (const d of doors.flat()) {
      d.k += ((d.open ? 1 : 0) - d.k) * step;
      d.pivot.rotation.y = d.k * d.swing;
    }
    for (const w of windows) {
      w.k += ((w.open ? 1 : 0) - w.k) * step;
      w.mesh.position[w.axis] = w.base - w.k * w.slide;
    }
    if (garage) {
      garage.k += ((garage.open ? 1 : 0) - garage.k) * step;
      garage.slats.forEach((s, i) => {
        // Fechado: em pé, na parede; aberto: deitado no forro, para dentro da garagem.
        const yUp = 2.05 + 0.03, zUp = garage.fixed - 0.15 - i * 0.256;
        const yDown = i * 0.256 + 0.125, zDown = garage.fixed;
        s.position.y = o.levels[garage.level] + yDown + (yUp - yDown) * garage.k;
        s.position.z = zDown + (zUp - zDown) * garage.k;
        s.rotation.x = (garage.k * Math.PI) / 2;
      });
    }
  };
  return { root, levels, grids, walls, spots, solids, doors, windows, garage: () => garage, toggle, animate };

  /** A folha da porta de dentro: gira na dobradiça (no começo do vão), fechada no início. */
  function doorLeaf(l, alongX, fixed, a, b) {
    const len = b - a;
    const pivot = new THREE.Group();
    pivot.position.set(alongX ? a : fixed, o.levels[l], alongX ? fixed : a);
    const leaf = new THREE.Mesh(alongX ? new THREE.BoxGeometry(len - 0.02, 1.98, 0.04) : new THREE.BoxGeometry(0.04, 1.98, len - 0.02), M.door);
    leaf.position.set(alongX ? len / 2 : 0, 0.99, alongX ? 0 : len / 2);
    const knob = new THREE.Mesh(new THREE.SphereGeometry(0.035, 10, 8), M.steel);
    knob.position.set(alongX ? len - 0.12 : 0.05, 1.0, alongX ? 0.05 : len - 0.12);
    const knob2 = knob.clone();
    knob2.position.set(alongX ? len - 0.12 : -0.05, 1.0, alongX ? -0.05 : len - 0.12);
    pivot.add(leaf, knob, knob2);
    levels[l].add(pivot);
    walls[l].push(leaf);
    const t = o.wall / 2 + o.radius;
    const rect = alongX ? [a, fixed - t, b, fixed + t] : [fixed - t, a, fixed + t, b];
    const d = { level: l, pivot, open: false, k: 0, swing: alongX ? -Math.PI / 2 : Math.PI / 2, rect };
    doors[l].push(d);
    const mid = (a + b) / 2, label = () => (d.open ? 'Fechar a porta' : 'Abrir a porta');
    for (const side of [-1, 1]) {
      spots.push(alongX ? { level: l, x: mid, z: fixed + side * 0.45, act: 'door', ref: d, label } : { level: l, x: fixed + side * 0.45, z: mid, act: 'door', ref: d, label });
    }
  }

  // ---------- peças ----------
  function sofa(l, x, z, rot, len, mat) {
    const g = new THREE.Group();
    const add = (w, h, d, px, py, pz, m) => {
      const b = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), m);
      b.position.set(px, py + h / 2, pz);
      g.add(b);
    };
    add(len, 0.42, 0.78, 0, 0, 0, mat);
    add(len, 0.42, 0.18, 0, 0.42, -0.3, mat);
    add(0.16, 0.22, 0.78, -len / 2 + 0.08, 0.42, 0, mat);
    add(0.16, 0.22, 0.78, len / 2 - 0.08, 0.42, 0, mat);
    for (let i = 0; i < 2; i++) add(0.38, 0.3, 0.1, (i - 0.5) * len * 0.5, 0.45, -0.18, M.linen);
    g.position.set(x, o.levels[l], z);
    g.rotation.y = rot;
    levels[l].add(g);
    const c = Math.abs(Math.cos(rot)) > 0.5;
    const w = c ? len : 0.78, d = c ? 0.78 : len;
    solids[l].push([x - w / 2, z - d / 2, x + w / 2, z + d / 2]);
  }
  function armchair(l, x, z, rot, mat) {
    const g = new THREE.Group();
    const add = (w, h, d, px, py, pz) => {
      const b = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat);
      b.position.set(px, py + h / 2, pz);
      g.add(b);
    };
    add(0.75, 0.42, 0.75, 0, 0, 0);
    add(0.75, 0.45, 0.16, 0, 0.42, -0.3);
    add(0.14, 0.2, 0.75, -0.3, 0.42, 0);
    add(0.14, 0.2, 0.75, 0.3, 0.42, 0);
    g.position.set(x, o.levels[l], z);
    g.rotation.y = rot;
    levels[l].add(g);
    solids[l].push([x - 0.4, z - 0.4, x + 0.4, z + 0.4]);
  }
  function chair(l, x, z, rot, mat = M.darkWood) {
    const g = new THREE.Group();
    const seat = new THREE.Mesh(new THREE.BoxGeometry(0.4, 0.05, 0.4), mat);
    seat.position.y = 0.45;
    const back = new THREE.Mesh(new THREE.BoxGeometry(0.4, 0.45, 0.04), mat);
    back.position.set(0, 0.7, -0.18);
    g.add(seat, back);
    for (const [dx, dz] of [[-0.17, -0.17], [0.17, -0.17], [-0.17, 0.17], [0.17, 0.17]]) {
      const leg = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.45, 0.03), mat);
      leg.position.set(dx, 0.225, dz);
      g.add(leg);
    }
    g.position.set(x, o.levels[l], z);
    g.rotation.y = rot;
    levels[l].add(g);
  }
  function bed(l, x, z, width, mat, rot = 0, len = 2.0) {
    // Cabeceira no -x (rot 0) ou no +z (rot π/2); `len` de comprimento.
    const along = rot ? [width, len] : [len, width];
    const hx = rot ? 0 : -len / 2 + 0.04, hz = rot ? len / 2 - 0.04 : 0;
    box(l, along[0], 0.3, along[1], x, 0, z, M.darkWood, { solid: true });
    box(l, along[0] - 0.05, 0.2, along[1] - 0.05, x, 0.3, z, M.linen);
    // Coberta nos 60% do pé; travesseiro perto da cabeceira.
    box(l, rot ? along[0] - 0.05 : len * 0.6, 0.04, rot ? len * 0.55 : along[1] - 0.04, rot ? x : x + len * 0.2, 0.5, rot ? z - len * 0.18 : z, mat);
    box(l, rot ? width - 0.2 : 0.4, 0.12, rot ? 0.4 : width - 0.2, rot ? x : x - len / 2 + 0.3, 0.5, rot ? z + len / 2 - 0.3 : z, M.white);
    box(l, rot ? width : 0.08, 1.0, rot ? 0.08 : width, x + hx, 0, z + hz, M.darkWood);
  }
  function plant(l, x, z, h) {
    cyl(l, 0.17, 0.32, x, 0, z, M.pot);
    sphere(l, h * 0.35, x, 0.32 + h * 0.35, z, M.leaf);
    sphere(l, h * 0.25, x + 0.08, 0.32 + h * 0.7, z - 0.05, M.leaf);
    solids[l].push([x - 0.2, z - 0.2, x + 0.2, z + 0.2]);
  }
  function floorLamp(l, x, z) {
    cyl(l, 0.14, 0.03, x, 0, z, M.black);
    cyl(l, 0.015, 1.45, x, 0.03, z, M.black, 6);
    const shade = new THREE.Mesh(new THREE.CylinderGeometry(0.13, 0.2, 0.25, 16, 1, true), M.lamp);
    shade.position.set(x, o.levels[l] + 1.55, z);
    levels[l].add(shade);
    solids[l].push([x - 0.15, z - 0.15, x + 0.15, z + 0.15]);
  }
  /** Quadro na parede: `axis` 'x' = parede em x fixo (a arte de frente para +x ou -x), 'z' = parede em z fixo. */
  function frame(l, axis, fixed, y, along, w, h, k) {
    const off = Math.sign(-fixed) * 0.05;
    if (axis === 'x') {
      box(l, 0.04, h + 0.06, w + 0.06, fixed + off, y - h / 2 - 0.03, along, M.black);
      box(l, 0.045, h, w, fixed + off * 1.1, y - h / 2, along, M.art[k % M.art.length]);
    } else {
      box(l, w + 0.06, h + 0.06, 0.04, along, y - h / 2 - 0.03, fixed + off, M.black);
      box(l, w, h, 0.045, along, y - h / 2, fixed + off * 1.1, M.art[k % M.art.length]);
    }
  }
  function bookshelf(l, axis, fixed, along, len, h, slim = false) {
    const d = slim ? 0.25 : 0.32;
    const sx = axis === 'x' ? d : len, sz = axis === 'x' ? len : d;
    const cx = axis === 'x' ? fixed : along, cz = axis === 'x' ? along : fixed;
    box(l, sx, h, sz, cx, 0, cz, M.darkWood, { solid: true });
    const colors = [M.red, M.fabricBlue, M.fabricGreen, M.fabricBeige, M.orange];
    for (let s = 0; s < 4; s++) {
      const y = 0.15 + s * (h / 4.3);
      for (let i = 0; i < 6; i++) {
        const t = -len / 2 + 0.15 + i * ((len - 0.3) / 6);
        const bw = 0.06 + (i % 3) * 0.02;
        if (axis === 'x') box(l, d + 0.02, 0.22 + (i % 2) * 0.05, bw, fixed + (fixed < 0 ? 0.01 : -0.01), y, along + t, colors[(i + s) % colors.length]);
        else box(l, bw, 0.22 + (i % 2) * 0.05, d + 0.02, along + t, y, fixed + (fixed < 0 ? 0.01 : -0.01), colors[(i + s) % colors.length]);
      }
    }
  }
  function toilet(l, x, z, rot) {
    const g = new THREE.Group();
    const bowl = new THREE.Mesh(new THREE.CylinderGeometry(0.18, 0.15, 0.4, 16), M.white);
    bowl.position.set(0, 0.2, 0.1);
    const tank = new THREE.Mesh(new THREE.BoxGeometry(0.4, 0.4, 0.15), M.white);
    tank.position.set(0, 0.5, -0.13);
    g.add(bowl, tank);
    g.position.set(x, o.levels[l], z);
    g.rotation.y = rot;
    levels[l].add(g);
    solids[l].push([x - 0.15, z - 0.15, x + 0.15, z + 0.15]);
  }
  function sink(l, x, z, rot) {
    const g = new THREE.Group();
    const cab = new THREE.Mesh(new THREE.BoxGeometry(0.6, 0.8, 0.4), M.lightWood);
    cab.position.y = 0.4;
    const bowl = new THREE.Mesh(new THREE.BoxGeometry(0.45, 0.06, 0.32), M.white);
    bowl.position.y = 0.83;
    const mirror = new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.6, 0.02), M.steel);
    mirror.position.set(0, 1.4, -0.19);
    g.add(cab, bowl, mirror);
    g.position.set(x, o.levels[l], z);
    g.rotation.y = rot;
    levels[l].add(g);
    const c = Math.abs(Math.cos(rot)) > 0.5;
    solids[l].push(c ? [x - 0.3, z - 0.2, x + 0.3, z + 0.2] : [x - 0.16, z - 0.3, x + 0.16, z + 0.3]);
  }
  function bike(l, x, z) {
    for (const dz of [-0.5, 0.5]) {
      const w = new THREE.Mesh(new THREE.TorusGeometry(0.32, 0.03, 8, 24), M.black);
      w.position.set(x, o.levels[l] + 0.33, z + dz);
      w.rotation.y = Math.PI / 2;
      levels[l].add(w);
    }
    box(l, 0.04, 0.04, 1.0, x, 0.55, z, M.red);
    box(l, 0.04, 0.4, 0.04, x, 0.35, z - 0.1, M.red);
    box(l, 0.2, 0.04, 0.1, x, 0.78, z - 0.1, M.black);
    box(l, 0.45, 0.03, 0.03, x, 0.85, z + 0.45, M.black);
    solids[l].push([x - 0.2, z - 0.85, x + 0.2, z + 0.85]);
  }
  function shelves(l, x, z) {
    const len = 1.8, d = 0.45;
    for (const dz of [-len / 2, len / 2]) box(l, d, 1.9, 0.04, x, 0, z + dz, M.metal);
    for (let s = 0; s < 4; s++) {
      box(l, d, 0.03, len, x, 0.15 + s * 0.55, z, M.metal);
      for (let i = 0; i < 3; i++) box(l, 0.3, 0.25, 0.4, x, 0.18 + s * 0.55, z - 0.6 + i * 0.6, [M.orange, M.fabricBeige, M.fabricBlue][(i + s) % 3]);
    }
    solids[l].push([x - d / 2, z - len / 2, x + d / 2, z + len / 2]);
  }
  function pendant(l, x, z) {
    const y = o.ceil[l] - o.levels[l];
    box(l, 0.01, 0.55, 0.01, x, y - 0.55, z, M.black);
    const s = new THREE.Mesh(new THREE.ConeGeometry(0.2, 0.18, 18, 1, true), M.lamp);
    s.position.set(x, o.ceil[l] - 0.6, z);
    levels[l].add(s);
  }
}
