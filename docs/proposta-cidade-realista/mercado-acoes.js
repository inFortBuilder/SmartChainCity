// As ações do Mercado (o contrato Marketplace) para o cliente Unity, com as regras do mercado.js do mapa web:
// comprar, cancelar a venda, dar lance, encerrar e cancelar o leilão. São transações da carteira do jogador (ele paga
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
export function descrever(acao, { id, valor, preco }) {
  switch (acao) {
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
  });

/** O nome do erro do contrato que a simulação decodificou (viem), ou null. */
function nomeDoErro(e) {
  for (let x = e; x; x = x.cause) if (x.data?.errorName) return x.data.errorName;
  return null;
}

/**
 * Faz a ação no Marketplace `mercado`. `id` é o da venda ou do leilão; `preco` (wei) é o preço da venda que o jogador
 * viu (o teto da compra); `valor` é o lance em SCITY, como "12,5". `aviso(texto)` mostra o passo atual.
 */
export async function executar(acao, { mercado, id, valor, preco }, aviso = () => {}) {
  if (!/^0x[0-9a-fA-F]{40}$/.test(mercado ?? '')) throw new Error('Sem o endereço do Mercado.');
  if (!/^\d+$/.test(String(id ?? ''))) throw new Error('Venda ou leilão inválido.');
  const n = BigInt(id);
  const w = await connectWallet();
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
