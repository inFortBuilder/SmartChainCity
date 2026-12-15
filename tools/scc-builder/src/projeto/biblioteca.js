/**
 * Biblioteca de elementos do editor de projetos (ADR-0018, fase 4): o catálogo do SCC Kit em cartões, para construir
 * ou mudar a casa e o prédio sem decorar as listas. Cada item sabe onde vai (a célula escolhida, o estilo do prédio ou
 * o projeto inteiro), se a zona e o andar aceitam, e monta uma amostra pequena para a miniatura.
 *
 * Só peças próprias e texturas CC0 (o kit). Modelos da Unity Asset Store ficam fora: a EULA deles proíbe, sem
 * autorização, monetizar o asset em produto de conteúdo do usuário e usá-lo em representação digital de valor
 * (o kit cobra THALER por peça e o prédio vira BuildingNFT).
 */
import { kit, materiaisDo } from './kit.js';
import { lerProjeto, novoProjeto, porCelula } from './projeto.js';

/** As abas da biblioteca, na ordem da tela. `alvo` diz onde o item vai (o texto de cada uma fica no editor, no t()). */
export const GRUPOS = [
  { id: 'fachada', alvo: 'celula' },
  { id: 'terreo', alvo: 'celula' },
  { id: 'extra', alvo: 'celula' },
  { id: 'cobertura', alvo: 'predio' },
  { id: 'parede', alvo: 'predio' },
  { id: 'esquadria', alvo: 'predio' },
  { id: 'telha', alvo: 'predio' },
  { id: 'pronto', alvo: 'projeto' },
];

const ZONAS_COMERCIO = ['mixed', 'commercial'];

/** O campo do projeto que cada aba do prédio troca. */
export const CAMPO_PREDIO = {
  cobertura: 'cobertura',
  parede: 'parede',
  esquadria: 'moldura',
  telha: 'telha',
};

/**
 * Os itens de uma aba, com `permitido` e o `motivo` (zona, terreo, andar ou comercio) para a zona do lote e a célula
 * escolhida.
 * @param {string} grupo
 * @param {{ zona: string, andar: number }} onde
 */
export function itensDo(grupo, { zona, andar }) {
  if (['fachada', 'terreo', 'extra', 'cobertura'].includes(grupo))
    return kit.pecas
      .filter((p) => p.encaixe === grupo)
      .map((p) => {
        let motivo = null;
        if (!p.zonas.includes(zona)) motivo = 'zona';
        else if (grupo === 'terreo' && andar !== 0) motivo = 'terreo';
        else if (andar < p.andarMinimo) motivo = 'andar';
        return {
          grupo,
          id: p.id,
          rotulo: p.rotulo,
          custoCentavos: p.custoCentavos,
          permitido: !motivo,
          motivo,
        };
      });
  if (['parede', 'esquadria'].includes(grupo))
    return materiaisDo(grupo).map((m) => ({ grupo, id: m.id, rotulo: m.rotulo, permitido: true }));
  if (grupo === 'telha')
    return materiaisDo('cobertura').map((m) => ({
      grupo,
      id: m.id,
      rotulo: m.rotulo,
      permitido: true,
    }));
  if (grupo === 'pronto')
    return Object.keys(kit.prontos).map((id) => {
      const soComercio = ['loja', 'predio'].includes(id) && !ZONAS_COMERCIO.includes(zona);
      return {
        grupo,
        id,
        rotulo: id,
        permitido: !soComercio,
        motivo: soComercio ? 'comercio' : null,
      };
    });
  return [];
}

/** Uma casa pequena (1 × 1 vão) só para mostrar o item na miniatura. */
export function amostraDo(item) {
  if (item.grupo === 'pronto') return lerProjeto(kit.prontos[item.id]);
  const p = novoProjeto();
  // Laje no lugar do telhado de duas águas, que numa casinha de um vão tomaria a foto inteira; as abas de telhado e
  // de telhas trocam a cobertura logo abaixo.
  Object.assign(p, {
    vaosLargura: 1,
    vaosProfundidade: 1,
    andares: 1,
    x: 0,
    z: 0,
    rotacao: 0,
    cobertura: 'laje_platibanda',
  });
  const comercio = ['vitrine', 'entrada_comercial', 'marquise'].includes(item.id);
  if (comercio) p.terreo = 'comercial';
  const frente = (c) =>
    porCelula(p, 'frente', { material: null, extra: null, materialExtra: null, ...c });
  switch (item.grupo) {
    case 'fachada':
      if (item.id === 'sacada') {
        p.andares = 2;
        frente({ andar: 1, vao: 0, peca: item.id });
      } else frente({ andar: 0, vao: 0, peca: item.id });
      break;
    case 'terreo':
      frente({ andar: 0, vao: 0, peca: item.id });
      break;
    case 'extra':
      frente({
        andar: 0,
        vao: 0,
        peca: comercio ? 'vitrine' : 'janela_dupla',
        extra: item.id,
      });
      break;
    case 'cobertura':
      Object.assign(p, { vaosLargura: 2, vaosProfundidade: 2, cobertura: item.id });
      break;
    case 'parede':
      p.parede = item.id;
      frente({ andar: 0, vao: 0, peca: 'janela_simples' });
      break;
    case 'esquadria':
      p.moldura = item.id;
      frente({ andar: 0, vao: 0, peca: 'janela_dupla' });
      break;
    case 'telha':
      Object.assign(p, {
        vaosLargura: 2,
        vaosProfundidade: 2,
        telha: item.id,
        cobertura: 'duas_aguas',
      });
      break;
  }
  return p;
}
