/**
 * A largura padrão das ruas, a mesma na malha do asfalto (city-streets-lots.js), no grafo dos carros
 * (city-road-graph.js) e nas rotatórias (city-roundabouts.js).
 *
 * O grafo mede a largura no asfalto do OSM, trecho a trecho e quadrado a quadrado. Medida assim, a mesma rua saía com
 * 5 m num pedaço e 9 m no outro, e a guia fazia um "dente" na troca. Os carros também andavam na largura do grafo e,
 * onde o asfalto era mais estreito, subiam na calçada. Com a largura em classes, a rua tem uma largura só, e o carro
 * anda no mesmo asfalto que se vê.
 *
 * PREMISSAS (classes, em metros, pela largura medida):
 * - rua comum: até 12 m → 10 m (duas faixas de 3,5 m e a sarjeta; a largura das ruas largas da cidade);
 * - avenida: de 13 a 16 m → 14 m;
 * - avenida larga: de 17 m em diante → 20 m.
 */
export const ROAD_CLASSES = [
  { upTo: 12.5, width: 10 },
  { upTo: 16.5, width: 14 },
  { upTo: Infinity, width: 20 },
];

/** A largura padrão (m) da rua com a largura medida `measured` (m). */
export function roadWidth(measured) {
  for (const c of ROAD_CLASSES) if (measured <= c.upTo) return c.width;
  return ROAD_CLASSES[ROAD_CLASSES.length - 1].width;
}
