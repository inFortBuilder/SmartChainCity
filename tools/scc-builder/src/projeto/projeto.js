/**
 * O projeto paramétrico da casa, `scc.projeto/v1` (ADR-0018): o mesmo JSON que o world valida, mede e cobra
 * (services/world/src/domain/projects.ts) e que o modo obra do jogo edita (Obra/ProjetoCasa.cs). Aqui só se lê, se
 * edita e se escreve; quem decide preço e regras é o world.
 *
 * Geometria (a do servidor, nas coordenadas da web, as do lotes.bin): `x`/`z` é o centro da planta; a largura corre
 * no eixo u = (cos r, sin r) e a profundidade no v = (−sin r, cos r), com r = `rotacao` em graus. A `frente` é a face
 * em v = −profundidade/2 e os `fundos` a de v = +profundidade/2, com os vãos contados de u negativo para u positivo;
 * a `esquerda` é a face em u = −largura/2 e a `direita` a de u = +largura/2, com os vãos de v negativo para v
 * positivo.
 */

export const FORMATO = 'scc.projeto/v1';
export const LADOS = ['frente', 'fundos', 'esquerda', 'direita'];

/** Um projeto novo (o mesmo padrão do jogo: 3 × 3 vãos, 1 andar, duas águas). */
export function novoProjeto() {
  return {
    kit: '2026.12.1',
    vaosLargura: 3,
    vaosProfundidade: 3,
    andares: 1,
    x: 0,
    z: 0,
    rotacao: 0,
    parede: 'reboco_creme',
    moldura: 'esquadria_branca',
    telha: 'telha_ceramica',
    terreo: 'residencial',
    cobertura: 'duas_aguas',
    fachadas: { frente: [], fundos: [], esquerda: [], direita: [] },
  };
}

/** Quantos vãos tem o lado (frente e fundos: a largura; esquerda e direita: a profundidade). */
export const vaosDo = (p, lado) =>
  lado === 'frente' || lado === 'fundos' ? p.vaosLargura : p.vaosProfundidade;

export const celulaEm = (p, lado, andar, vao) =>
  p.fachadas[lado].find((c) => c.andar === andar && c.vao === vao) ?? null;

const vazia = (c) => !c.peca && !c.extra;

/** Troca a célula (vazia: volta à parede padrão do estilo). */
export function porCelula(p, lado, c) {
  p.fachadas[lado] = p.fachadas[lado].filter((x) => !(x.andar === c.andar && x.vao === c.vao));
  if (!vazia(c)) p.fachadas[lado].push({ ...c });
}

/** Tira as células que ficaram fora do prédio (depois de encolher a planta ou os andares). */
export function aparar(p) {
  for (const lado of LADOS)
    p.fachadas[lado] = p.fachadas[lado].filter(
      (c) => c.andar < p.andares && c.vao < vaosDo(p, lado)
    );
}

const num = (v, padrao) => (typeof v === 'number' && Number.isFinite(v) ? v : padrao);
const txt = (v, padrao) => (typeof v === 'string' ? v : padrao);

/** Lê o JSON do world (ou de um arquivo). Devolve null se não for um projeto. */
export function lerProjeto(j) {
  if (!j || typeof j !== 'object') return null;
  const p = novoProjeto();
  p.kit = txt(j.kit, p.kit);
  p.vaosLargura = num(j.planta?.vaos_largura, 3);
  p.vaosProfundidade = num(j.planta?.vaos_profundidade, 3);
  p.x = num(j.planta?.x, 0);
  p.z = num(j.planta?.z, 0);
  p.rotacao = num(j.planta?.rotacao, 0);
  p.andares = num(j.andares, 1);
  p.parede = txt(j.estilo?.parede, p.parede);
  p.moldura = txt(j.estilo?.moldura, p.moldura);
  p.telha = txt(j.estilo?.cobertura, p.telha);
  p.terreo = txt(j.terreo?.tipo, p.terreo);
  p.cobertura = txt(j.cobertura?.tipo, p.cobertura);
  for (const lado of LADOS)
    for (const c of Array.isArray(j.fachadas?.[lado]) ? j.fachadas[lado] : [])
      p.fachadas[lado].push({
        andar: num(c.andar, 0),
        vao: num(c.vao, 0),
        peca: txt(c.peca, null),
        material: txt(c.material, null),
        extra: txt(c.extra, null),
        materialExtra: txt(c.material_extra, null),
      });
  return p;
}

const r2 = (v) => Math.round(v * 100) / 100;

/** O projeto como o world espera (sem campos nulos onde o esquema não aceita). */
export function escreverProjeto(p) {
  const fachadas = {};
  for (const lado of LADOS)
    fachadas[lado] = p.fachadas[lado].map((c) => {
      const d = { andar: c.andar, vao: c.vao };
      if (c.peca) d.peca = c.peca;
      if (c.peca && c.material) d.material = c.material;
      if (c.extra) d.extra = c.extra;
      if (c.extra && c.materialExtra) d.material_extra = c.materialExtra;
      return d;
    });
  return {
    formato: FORMATO,
    kit: p.kit,
    planta: {
      vaos_largura: p.vaosLargura,
      vaos_profundidade: p.vaosProfundidade,
      x: r2(p.x),
      z: r2(p.z),
      rotacao: r2(p.rotacao),
    },
    andares: p.andares,
    estilo: { parede: p.parede, moldura: p.moldura, cobertura: p.telha },
    terreo: { tipo: p.terreo },
    cobertura: { tipo: p.cobertura },
    fachadas,
  };
}

export const copiarProjeto = (p) => lerProjeto(escreverProjeto(p));

/**
 * O projeto de outro lote (galeria, fase 4) no lugar do atual: leva a forma, as peças e os materiais, e fica onde o
 * projeto atual está (posição e rotação no lote). Devolve null se o JSON não for um projeto.
 */
export function copiarDaGaleria(atual, doOutro) {
  const p = doOutro?.planta ? lerProjeto(doOutro) : null;
  if (!p) return null;
  return Object.assign(p, { x: atual.x, z: atual.z, rotacao: atual.rotacao });
}

/** Os 4 cantos da planta (coordenadas da web), no sentido u−v−, u+v−, u+v+, u−v+: os mesmos do world. */
export function cantosDaPlanta(p, vao = 3) {
  const w = (p.vaosLargura * vao) / 2;
  const d = (p.vaosProfundidade * vao) / 2;
  const r = (p.rotacao * Math.PI) / 180;
  const u = [Math.cos(r), Math.sin(r)];
  const v = [-Math.sin(r), Math.cos(r)];
  return [
    [-w, -d],
    [w, -d],
    [w, d],
    [-w, d],
  ].map(([a, b]) => [p.x + a * u[0] + b * v[0], p.z + a * u[1] + b * v[1]]);
}
