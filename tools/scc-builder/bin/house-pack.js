#!/usr/bin/env node
/**
 * Biblioteca de imóveis: prepara o modelo de uma casa para o mapa (street view).
 *
 *   node bin/house-pack.js <modelo.glb> <pasta-de-saída> <código> [--width=12] [--tris=80000] [--tex=2048] [--yaw=0]
 *
 * Gera, na pasta de saída (use .local/imoveis/<código>/: a licença dos modelos não está confirmada e nada deles vai
 * para o repositório):
 * - <código>.glb: a malha simplificada (até `--tris` triângulos), as texturas em WebP (até `--tex` px), centrada em
 *   x e z, com o chão em y = 0 e a largura maior em `--width` metros; comprimida com meshopt (o mapa já decodifica);
 * - <código>.json: as medidas em metros (largura em x, profundidade em z, altura), os triângulos e o tamanho.
 *
 * A frente da casa é o +z do modelo (o mapa vira essa face para a rua). Se o modelo vier de lado, use --yaw=90
 * (graus, em torno do eixo vertical).
 *
 * Roda em duas etapas, cada uma num processo: as texturas (sharp) e a malha (@gltf-transform/functions). O
 * functions traz outra cópia do sharp (pelo ndarray-pixels), e as duas no mesmo processo falham
 * ("colourspace: parameter space not set" ou o sharp que não carrega).
 */
import { spawnSync } from 'node:child_process';
import { mkdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';

const args = process.argv.slice(2);
const flag = (name, dflt) => args.find((a) => a.startsWith(`--${name}=`))?.split('=')[1] ?? dflt;
const [input, outDir, code] = args.filter((a) => !a.startsWith('--'));
if (!input || !outDir || !code) {
  console.error(
    'Uso: node bin/house-pack.js <modelo.glb> <pasta-de-saída> <código> [--width=12] [--tris=80000] [--tex=2048] [--yaw=0]'
  );
  process.exit(1);
}
const stage = flag('stage', 'all');

if (stage === 'all') {
  // Orquestra as duas etapas, cada uma num processo.
  mkdirSync(outDir, { recursive: true });
  const tmp = join(outDir, `${code}.tmp.glb`);
  const self = fileURLToPath(import.meta.url);
  const extra = args.filter((a) => a.startsWith('--') && !a.startsWith('--stage='));
  const run = (st, from) => {
    const r = spawnSync(process.execPath, [self, from, outDir, code, `--stage=${st}`, ...extra], {
      stdio: 'inherit',
    });
    if (r.status !== 0) process.exit(r.status ?? 1);
  };
  run('tex', input);
  run('geo', tmp);
  rmSync(tmp, { force: true });
  process.exit(0);
}

if (stage === 'tex') {
  // Etapa 1: as texturas em WebP (até `--tex` px), uma a uma pelo sharp. A malha fica como está.
  const sharp = (await import('sharp')).default;
  const { EXTTextureWebP } = await import('@gltf-transform/extensions');
  const tex = Number(flag('tex', 2048));
  const io = new NodeIO().registerExtensions(ALL_EXTENSIONS);
  const doc = await io.read(input);
  for (const t of doc.getRoot().listTextures()) {
    const img = t.getImage();
    if (!img) continue;
    const out = await sharp(Buffer.from(img), { limitInputPixels: false })
      .resize(tex, tex, { fit: 'inside', withoutEnlargement: true })
      .webp({ quality: 85 })
      .toBuffer();
    t.setImage(out).setMimeType('image/webp');
    if (t.getURI()) t.setURI(t.getURI().replace(/\.\w+$/, '.webp'));
  }
  doc.createExtension(EXTTextureWebP).setRequired(true);
  await io.write(join(outDir, `${code}.tmp.glb`), doc);
  process.exit(0);
}

// Etapa 2: a malha. Simplifica, normaliza (escala, giro, centro e chão) e comprime com meshopt.
const { dedup, getBounds, meshopt, prune, simplify, weld } =
  await import('@gltf-transform/functions');
const { EXTMeshoptCompression } = await import('@gltf-transform/extensions');
const { MeshoptEncoder, MeshoptSimplifier } = await import('meshoptimizer');
await MeshoptSimplifier.ready;
await MeshoptEncoder.ready;
const width = Number(flag('width', 12));
const targetTris = Number(flag('tris', 80000));
const yaw = (Number(flag('yaw', 0)) * Math.PI) / 180;
const io = new NodeIO()
  .registerExtensions(ALL_EXTENSIONS)
  .registerDependencies({ 'meshopt.encoder': MeshoptEncoder });
const t0 = Date.now();
const doc = await io.read(input);
const root = doc.getRoot();
const triangles = () =>
  root
    .listMeshes()
    .reduce(
      (s, m) =>
        s +
        m
          .listPrimitives()
          .reduce(
            (t, p) =>
              t +
              (p.getIndices() ? p.getIndices().getCount() : p.getAttribute('POSITION').getCount()) /
                3,
            0
          ),
      0
    );
const before = Math.round(triangles());

// A malha precisa estar soldada para o simplificador funcionar.
await doc.transform(dedup(), weld());
const ratio = Math.min(1, targetTris / Math.max(1, triangles()));
if (ratio < 1) await doc.transform(simplify({ simplifier: MeshoptSimplifier, ratio, error: 0.01 }));
await doc.transform(prune());

// Um nó-raiz novo com a escala (largura maior = `width` m), o giro e o centro no chão.
const scene = root.getDefaultScene() ?? root.listScenes()[0];
const holder = doc.createNode(code);
for (const n of scene.listChildren()) {
  scene.removeChild(n);
  holder.addChild(n);
}
scene.addChild(holder);
holder.setRotation([0, Math.sin(yaw / 2), 0, Math.cos(yaw / 2)]);
let b = getBounds(scene);
const k = width / Math.max(b.max[0] - b.min[0], b.max[2] - b.min[2]);
holder.setScale([k, k, k]);
b = getBounds(scene);
holder.setTranslation([-(b.min[0] + b.max[0]) / 2, -b.min[1], -(b.min[2] + b.max[2]) / 2]);
b = getBounds(scene);

await doc.transform(meshopt({ encoder: MeshoptEncoder, level: 'medium' }));
doc.createExtension(EXTMeshoptCompression).setRequired(true);

const glb = join(outDir, `${code}.glb`);
await io.write(glb, doc);
const info = {
  code,
  meters: {
    width: +(b.max[0] - b.min[0]).toFixed(2),
    depth: +(b.max[2] - b.min[2]).toFixed(2),
    height: +(b.max[1] - b.min[1]).toFixed(2),
  },
  triangles: { before, after: Math.round(triangles()) },
  textures: root
    .listTextures()
    .map((t) => ({
      name: t.getName(),
      mime: t.getMimeType(),
      bytes: t.getImage()?.byteLength ?? 0,
    })),
  bytes: statSync(glb).size,
  seconds: Math.round((Date.now() - t0) / 1000),
};
writeFileSync(join(outDir, `${code}.json`), JSON.stringify(info, null, 2));
console.log(JSON.stringify(info));
