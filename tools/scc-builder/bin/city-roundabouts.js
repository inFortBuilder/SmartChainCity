#!/usr/bin/env node
/**
 * Acha os finais de rua sem saída da cidade inteira e grava uma rotatória para cada um (rotatorias.json, ao lado
 * do cidade.glb). O mapa desenha a rotatória (anel de asfalto, ilha com grama e coqueiros), a calçada a
 * contorna e os carros dão a volta na ilha em vez de manobrar (docs/proposta-cidade-realista/rotatorias.js).
 *
 *   node tools/scc-builder/bin/city-roundabouts.js <pasta-da-cidade> [--tile=240] [--step=200]
 *
 * Como: o mesmo grafo das ruas do street view (ruas-grafo.js), rodado em quadrados de 240 m, a cada 200 m. Os
 * nós "fim" (rua que acaba, longe da borda do quadrado) que caem no miolo de 200 m do quadrado são os finais de
 * rua. Cada um vira uma rotatória com o centro um pouco além do fim da rua (35% do raio), na direção dela.
 *
 * PREMISSAS: raio do anel = maior de 9 m e 1,15 × a largura padrão (lib/road-width.js); ilha = raio menos a pista
 * (maior de 5,5 m e 0,65 × a largura padrão); só ruas de 6 m ou mais medidas no asfalto original (as de 4 a 5 m são
 * becos e acessos de serviço) e trechos de 25 m ou mais
 * (o resto é sobra do esqueleto); fora se o anel
 * encosta em outra rua (outra pista a menos do raio, fora da própria rua).
 */
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { readCity, roadIndex } from './lib/road-index.js';
import { roadWidth } from './lib/road-width.js';

const [cityDir, ...flags] = process.argv.slice(2);
if (!cityDir) {
  console.error('uso: city-roundabouts.js <pasta-da-cidade> [--tile=240] [--step=200]');
  process.exit(2);
}
const flag = (name, dflt) => {
  const f = flags.find((a) => a.startsWith(`--${name}=`));
  return f ? Number(f.split('=')[1]) : dflt;
};
const TILE = flag('tile', 240),
  STEP = flag('step', 200);
const OPT = {
  minWidth: 6,
  minEdge: 25,
  radiusMin: 9,
  radiusK: 1.15,
  laneMin: 5.5,
  laneK: 0.65,
  ahead: 0.35,
};

const t0 = Date.now();
const here = dirname(fileURLToPath(import.meta.url));
const { roadGraph, GRAPH } = await import(
  pathToFileURL(resolve(here, '../../../docs/proposta-cidade-realista/ruas-grafo.js')).href
);
// Os finais de rua e a largura medida vêm do asfalto original (cidade-osm.glb): na malha nova, todas as ruas têm a
// largura padrão (10 m ou mais) e o filtro dos becos (menos de 6 m) deixaria de valer, pondo rotatória em beco e em
// acesso colado em outra rua. O teste de encostar em outra rua usa a malha nova (cidade.glb), a que aparece.
const osmPath = join(cityDir, 'cidade-osm.glb');
const osm = roadIndex(await readCity(existsSync(osmPath) ? osmPath : join(cityDir, 'cidade.glb')));
const { isRoad: isRoadNow } = roadIndex(await readCity(join(cityDir, 'cidade.glb')));
const { isRoad, nearRoad, bbox, triangles } = osm;

const found = [];
let tiles = 0,
  ends = 0;
for (let cz = bbox[1] + STEP / 2; cz < bbox[3] + STEP / 2; cz += STEP) {
  for (let cx = bbox[0] + STEP / 2; cx < bbox[2] + STEP / 2; cx += STEP) {
    if (!nearRoad(cx, cz, STEP / 2)) continue;
    tiles++;
    const g = roadGraph(isRoad, cx, cz, { ...GRAPH, size: TILE });
    for (const n of g.nodes) {
      if (n.kind !== 'fim') continue;
      // Só o miolo do quadrado: os vizinhos cobrem o resto, sem repetir.
      if (Math.abs(n.x - cx) > STEP / 2 || Math.abs(n.z - cz) > STEP / 2) continue;
      ends++;
      const e = g.edges[n.edges[0]];
      if (!e || e.width < OPT.minWidth || e.length < OPT.minEdge) continue;
      // Rumo da rua chegando ao fim: do ponto a 12 m de volta até o nó.
      const pts = e.a === n.id ? e.points.slice().reverse() : e.points;
      let back = pts[0];
      for (let i = pts.length - 2, run = 0; i >= 0; i--) {
        run += Math.hypot(pts[i + 1].x - pts[i].x, pts[i + 1].z - pts[i].z);
        back = pts[i];
        if (run >= 12) break;
      }
      const h = Math.atan2(n.x - back.x, n.z - back.z);
      // A largura padrão da rua (lib/road-width.js), a mesma da malha e do grafo dos carros.
      const w = roadWidth(e.width);
      const R = Math.max(OPT.radiusMin, OPT.radiusK * w);
      const r = R - Math.max(OPT.laneMin, OPT.laneK * w);
      const x = n.x + Math.sin(h) * R * OPT.ahead,
        z = n.z + Math.cos(h) * R * OPT.ahead;
      // O anel não pode encostar em outra rua: pontos do círculo (fora da boca, ±70° da rua) no asfalto.
      let clash = false;
      for (let k = 0; k < 24 && !clash; k++) {
        const a = (k / 24) * Math.PI * 2;
        const rel = Math.atan2(Math.sin(a - (h + Math.PI)), Math.cos(a - (h + Math.PI)));
        if (Math.abs(rel) < (70 * Math.PI) / 180) continue;
        if (isRoadNow(x + Math.sin(a) * (R + 1), z + Math.cos(a) * (R + 1))) clash = true;
      }
      if (clash) continue;
      if (found.some((f) => Math.hypot(f.x - x, f.z - z) < f.R + R)) continue;
      found.push({
        x: +x.toFixed(2),
        z: +z.toFixed(2),
        h: +h.toFixed(3),
        w,
        R: +R.toFixed(2),
        r: +r.toFixed(2),
      });
    }
  }
}

const out = {
  formato: 1,
  premissas: OPT,
  gerado: new Date().toISOString(),
  rotatorias: found,
};
writeFileSync(join(cityDir, 'rotatorias.json'), JSON.stringify(out));
const meta = JSON.parse(readFileSync(join(cityDir, 'predios.json'), 'utf8')).resumo?.fonte ?? '';
console.log(
  JSON.stringify({
    cidade: meta,
    triangulosDeRua: triangles,
    quadrados: tiles,
    finaisDeRua: ends,
    rotatorias: found.length,
    s: +((Date.now() - t0) / 1000).toFixed(1),
  })
);
