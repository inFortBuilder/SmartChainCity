// As ações do Mercado (o contrato Marketplace) para o cliente Unity, com as regras do mercado.js do mapa web:
// comprar, cancelar a venda, dar lance, encerrar e cancelar o leilão, e pôr à venda (preço fixo ou leilão). São transações da carteira do jogador (ele paga
// o gás): a MetaMask ou, na máquina local, a carteira de teste no anvil (carteira.js).
// - No navegador, a ponte do Unity (SccPonte.jslib, SccMercado) importa este módulo.
// - No PC, a página carteira-unity.html importa este módulo e devolve o resultado ao jogo pelo 127.0.0.1.
// Cada ação devolve a mensagem para o jogador; um erro sai com a mensagem já em português.

import { connectWallet, readContract, sendTx, txError } from './carteira.js';

const ABI = [
  'function buy(uint256 listingId, uint256 maxPrice)',
  'function cancel(uint256 listingId)',
  'function currency() view returns (address)',
  'function allowance(address owner, address spender) view returns (uint256)',
  'function approve(address spender, uint256 amount) returns (bool)',
  'function balanceOf(address) view returns (uint256)',
  'function bid(uint256 auctionId, uint256 amount)',
  'function settle(uint256 auctionId)',
  'function cancelAuction(uint256 auctionId)',
  'function minimumBid(uint256 auctionId) view returns (uint256)',
  'function isApprovedForAll(address owner, address operator) view returns (bool)',
  'function setApprovalForAll(address operator, bool approved)',
  'function list((address collection,uint256 tokenId)[] items, uint256 price, uint64 expiresAt) returns (uint256)',
  'function createAuction((address collection,uint256 tokenId)[] items, uint256 startPrice, uint64 duration) returns (uint256)',
  'error NotOwner(address collection, uint256 tokenId)',
  'error NotApproved(address collection, uint256 tokenId)',
  'error AlreadyListed(uint256 listingId)',
  'error BadDuration()',
  'error CollectionNotAllowed(address collection)',
  // Os erros do Marketplace, para a simulação dizer o motivo pelo nome antes de mandar a transação.
  'error NotActive()',
  'error Expired()',
  'error PriceChanged(uint256 price)',
  'error ListingStale(address collection, uint256 tokenId)',
  'error NotSeller()',
  'error SelfPurchase()',
  'error AuctionEnded()',
  'error AuctionNotEnded()',
  'error BidTooLow(uint256 minimum)',
  'error HasBids()',
  'error EnforcedPause()',
  'error ERC20InsufficientBalance(address sender, uint256 balance, uint256 needed)',
];

/** Os prazos do leilão que o mapa web oferece (segundos). */
const PRAZOS = { 86400: '1 dia', 259200: '3 dias', 604800: '7 dias' };
/** A venda a preço fixo fica 7 dias, como no mapa web. */
const VALIDADE_VENDA = 7n * 86_400n;

const E14 = 10n ** 14n;
const E18 = 10n ** 18n;

/** wei → "1.234,50" SCITY. */
export const scity = (wei) => (Number(wei / E14) / 10000).toLocaleString('pt-BR', { minimumFractionDigits: 2 });

/** "12,5" ou "12.5" → wei, ou null. */
export function toWei(texto) {
  const t = String(texto ?? '').trim().replace(',', '.');
  if (!/^\d+(\.\d{1,18})?$/.test(t)) return null;
  const [i, f = ''] = t.split('.');
  return BigInt(i) * E18 + BigInt(f.padEnd(18, '0'));
}

/** O que cada ação faz, para a página mostrar antes de pedir a assinatura. */
export function descrever(acao, { id, valor, preco, rotulo, prazo, itens }) {
  const oque = (rotulo || 'o item') + (String(itens ?? '').includes(',') ? ' (com o imóvel)' : '');
  switch (acao) {
    case 'vender': return `Pôr ${oque} à venda por ${valor} SCITY, por 7 dias. A taxa de 2,5% sai do preço.`;
    case 'leiloar': return `Leiloar ${oque} a partir de ${valor} SCITY, por ${PRAZOS[prazo] ?? '?'}. O lote fica guardado no contrato até o fim.`;
    case 'comprar': return `Comprar a venda nº ${id} por ${preco ? scity(BigInt(preco)) : '?'} SCITY.`;
    case 'cancelar': return `Cancelar a sua venda nº ${id}.`;
    case 'lance': return `Dar um lance de ${valor} SCITY no leilão nº ${id}.`;
    case 'encerrar': return `Encerrar o leilão nº ${id}: o vencedor recebe e o vendedor é pago.`;
    case 'cancelar-leilao': return `Cancelar o seu leilão nº ${id}, sem lances.`;
    default: return null;
  }
}

/** Mensagem de erro da carteira ou do contrato, em português (as mesmas do mercado.js). */
export const erro = (e) =>
  txError(nomeDoErro(e) ?? e, {
    ListingStale: 'O vendedor já não tem o item: a listagem caiu.',
    PriceChanged: 'O preço mudou. Atualize a lista.',
    Expired: 'A listagem venceu.',
    NotActive: 'A listagem já foi vendida ou cancelada.',
    NotSeller: 'Só quem vendeu pode fazer isso.',
    SelfPurchase: 'Esta listagem é sua.',
    ERC20InsufficientBalance: 'SCITY insuficiente na carteira.',
    EnforcedPause: 'O mercado está pausado.',
    BidTooLow: 'Lance abaixo do mínimo: alguém deu um lance antes. Atualize.',
    AuctionEnded: 'O leilão já terminou.',
    AuctionNotEnded: 'O leilão ainda não terminou.',
    HasBids: 'O leilão já tem lance: não dá mais para cancelar.',
    AlreadyListed: 'Este item já está à venda.',
    NotOwner: 'A carteira não é dona deste item na blockchain.',
    BadDuration: 'Prazo do leilão inválido.',
  });

/** "0xColecao:tokenId,0xColecao:tokenId" → [{ collection, tokenId }], ou null. */
function lerItens(texto) {
  const partes = String(texto ?? '').split(',').filter(Boolean);
  if (partes.length === 0 || partes.length > 2) return null;
  const lista = [];
  for (const p of partes) {
    const m = /^(0x[0-9a-fA-F]{40}):(\d+)$/.exec(p.trim());
    if (!m) return null;
    lista.push({ collection: m[1], tokenId: BigInt(m[2]) });
  }
  return lista;
}

/** O nome do erro do contrato que a simulação decodificou (viem), ou null. */
function nomeDoErro(e) {
  for (let x = e; x; x = x.cause) if (x.data?.errorName) return x.data.errorName;
  return null;
}

/**
 * Faz a ação no Marketplace `mercado`. `id` é o da venda ou do leilão; `preco` (wei) é o preço da venda que o jogador
 * viu (o teto da compra); `valor` é o lance em SCITY, como "12,5". `aviso(texto)` mostra o passo atual.
 */
export async function executar(acao, { mercado, id, valor, preco, itens, prazo, carteira }, aviso = () => {}) {
  if (!/^0x[0-9a-fA-F]{40}$/.test(mercado ?? '')) throw new Error('Sem o endereço do Mercado.');
  const vendendo = acao === 'vender' || acao === 'leiloar';
  if (!vendendo && !/^\d+$/.test(String(id ?? ''))) throw new Error('Venda ou leilão inválido.');
  const n = vendendo ? 0n : BigInt(id);
  const w = await connectWallet();
  // Na venda, a carteira que assina precisa ser a dona (a com que o jogador entrou no jogo).
  if (vendendo && carteira && w.address.toLowerCase() !== String(carteira).toLowerCase())
    throw new Error(`A carteira conectada (${w.address.slice(0, 6)}…${w.address.slice(-4)}) não é a da sua conta no jogo.`);
  const ler = (endereco, f, args = []) => readContract(w, endereco, ABI, f, args);
  const enviar = (endereco, f, args) => sendTx(w, endereco, ABI, f, args);
  /** Simula a chamada no Mercado e só então manda: um revert sai com o nome do erro, sem gastar gás. */
  const noMercado = async (f, args) => {
    await w.pub.simulateContract({ address: mercado, abi: w.viem.parseAbi(ABI), functionName: f, args, account: w.address });
    return enviar(mercado, f, args);
  };
  /** Autoriza o SCITY que falta para o Mercado gastar `quanto`, conferindo o saldo antes. */
  const pagar = async (quanto) => {
    const moeda = await ler(mercado, 'currency');
    if ((await ler(moeda, 'balanceOf', [w.address])) < quanto) throw new Error('Saldo de SCITY insuficiente na carteira.');
    if ((await ler(moeda, 'allowance', [w.address, mercado])) < quanto) {
      aviso('Autorize o SCITY na carteira…');
      await enviar(moeda, 'approve', [mercado, quanto]);
    }
  };
  switch (acao) {
    case 'comprar': {
      if (!/^\d+$/.test(String(preco ?? ''))) throw new Error('Preço da venda inválido.');
      const p = BigInt(preco);
      await pagar(p);
      aviso('Confirme a compra na carteira…');
      await noMercado('buy', [n, p]);
      return 'Comprado. O jogo atualiza a posse em instantes.';
    }
    case 'cancelar':
      aviso('Confirme o cancelamento na carteira…');
      await noMercado('cancel', [n]);
      return 'Venda cancelada.';
    case 'lance': {
      const v = toWei(valor);
      if (!v) throw new Error('Valor do lance inválido.');
      const minimo = await ler(mercado, 'minimumBid', [n]);
      if (v < minimo) throw new Error(`Lance mínimo agora: ${scity(minimo)} SCITY.`);
      await pagar(v);
      aviso('Confirme o lance na carteira…');
      await noMercado('bid', [n, v]);
      return `Lance de ${scity(v)} SCITY: você lidera. Se alguém cobrir, o SCITY volta para a sua carteira.`;
    }
    case 'vender':
    case 'leiloar': {
      const v = toWei(valor);
      if (!v) throw new Error('Preço inválido.');
      const lista = lerItens(itens);
      if (!lista) throw new Error('Itens da venda inválidos.');
      if (acao === 'leiloar' && !PRAZOS[prazo]) throw new Error('Prazo do leilão inválido.');
      // O Mercado precisa poder mover o lote (e o imóvel, no combo) quando vender.
      for (const it of lista) {
        if (!(await ler(it.collection, 'isApprovedForAll', [w.address, mercado]))) {
          aviso('Autorize o mercado na carteira…');
          await enviar(it.collection, 'setApprovalForAll', [mercado, true]);
        }
      }
      if (acao === 'leiloar') {
        aviso('Confirme o leilão na carteira…');
        await noMercado('createAuction', [lista, v, BigInt(prazo)]);
        return `Em leilão a partir de ${scity(v)} SCITY, por ${PRAZOS[prazo]}.`;
      }
      const agora = (await w.pub.getBlock()).timestamp;
      aviso('Confirme a venda na carteira…');
      await noMercado('list', [lista, v, agora + VALIDADE_VENDA]);
      return `À venda por ${scity(v)} SCITY, por 7 dias.`;
    }
    case 'encerrar':
      aviso('Confirme o encerramento na carteira…');
      await noMercado('settle', [n]);
      return 'Leilão encerrado: o vencedor recebeu e o vendedor foi pago (sem lance, tudo voltou ao vendedor).';
    case 'cancelar-leilao':
      aviso('Confirme o cancelamento na carteira…');
      await noMercado('cancelAuction', [n]);
      return 'Leilão cancelado: o lote voltou para a sua carteira.';
    default:
      throw new Error('Ação do Mercado desconhecida.');
  }
}
