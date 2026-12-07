import { AppError } from '@scc/shared';

/**
 * Lotes da cidade e venda primária (doc 03 §5, doc 13 §3, ADR-0012). A
 * geometria fica nos arquivos estáticos por bairro (tools/scc-builder
 * city-chunks); o servidor guarda o que muda: situação, dono e preço.
 */

export interface Zone {
  key: string;
  label: string;
  /** US$ por m² (doc 13 §3): o preço é fixado em dólar e pago em SCITY. */
  usdPerM2: number;
  maxHeightM: number;
  far: number;
  setbackM: number;
}

export interface City {
  code: string;
  name: string;
  zones: Zone[];
  /** Bairros abertos à venda, contados do centro para fora (0..openCount-1). */
  openCount: number;
  districtCount: number;
  /** Fração vendida dos bairros abertos que abre o próximo (doc 03 §5). */
  releaseThreshold: number;
}

export type LotStatus = 'vacant' | 'reserved' | 'sold' | 'civic';

/** Polígono do lote em metros, [[x, z], …] (ADR-0012), como no lotes.bin do city-import. */
export type Polygon = [number, number][];

export interface Lot {
  city: string;
  id: number;
  district: number;
  zone: string;
  areaM2: number;
  /** Sem polígono (cidade importada antes de 2026-11-20), o lote não aceita prédio de construtor. */
  polygon: Polygon | null;
  status: LotStatus;
  ownerAccountId: string | null;
  reservedBy: string | null;
  reservedUntil: Date | null;
  /** Compra que segura a reserva: só ela pode confirmar o lote. */
  reservationId: string | null;
  soldAt: Date | null;
}

export type PurchaseStatus = 'pending' | 'paid' | 'failed' | 'refunded';

export interface Purchase {
  id: string;
  city: string;
  lotId: number;
  accountId: string;
  /** Preço em wei de SCITY (18 casas), fixado na reserva. */
  priceWei: bigint;
  priceUsd: number;
  status: PurchaseStatus;
  createdAt: Date;
}

/** Quanto tempo a reserva segura o lote enquanto o pagamento passa pelo ledger. */
export const RESERVATION_MS = 2 * 60_000;

/**
 * A área rural (doc 03, região A3): os sítios da zona `rural` (tools/scc-builder, bin/city-rural.js) ficam à venda
 * desde o início, fora da regra de um bairro por jogador e do teto de área do bairro, com até `RURAL_MAX` por jogador.
 */
export const RURAL_ZONE = 'rural';
export const RURAL_MAX = 2;

/** O lote está num bairro aberto à venda? A área rural está sempre aberta. */
export const isOpen = (lot: Pick<Lot, 'district' | 'zone'>, city: Pick<City, 'openCount'>) => lot.zone === RURAL_ZONE || lot.district < city.openCount;

/** Teto de área de um jogador num bairro (doc 13 §3: "até 30% da área do bairro"). */
export const AREA_CAP_SHARE = 0.3;

const WEI = 10n ** 18n;

/** Preço em dólar e em wei de SCITY, pela cotação (US$ por SCITY). Arredonda em micro-SCITY. */
export function priceOf(areaM2: number, zone: Zone, scityUsd: number) {
  const priceUsd = Math.round(areaM2 * zone.usdPerM2 * 100) / 100;
  const micro = BigInt(Math.round((priceUsd / scityUsd) * 1e6));
  return { priceUsd, priceWei: (micro * WEI) / 1_000_000n };
}

export const lotCode = (city: string, id: number) => `${city.slice(0, 3).toUpperCase()}-${String(id + 1).padStart(6, '0')}`;

const notForSale = (message: string) => new AppError('lot_not_for_sale', message, 409);

/** O lote está livre agora? Reserva vencida conta como livre. */
export const isAvailable = (lot: Lot, now: Date) =>
  lot.status === 'vacant' || (lot.status === 'reserved' && (lot.reservedUntil?.getTime() ?? 0) <= now.getTime());

/**
 * Pode comprar? `owned` são os lotes que o jogador já tem na cidade;
 * `districtArea` é a área somada dos lotes do bairro.
 */
export function checkPurchase(
  lot: Lot,
  city: City,
  buyer: { accountId: string; owned: (Pick<Lot, 'district' | 'areaM2'> & { zone?: string })[]; districtArea: number },
  now: Date,
) {
  if (lot.status === 'civic') throw notForSale('Este lote é da Prefeitura.');
  if (lot.status === 'sold') throw notForSale('Este lote já tem dono.');
  if (lot.status === 'reserved' && !isAvailable(lot, now) && lot.reservedBy !== buyer.accountId) {
    throw new AppError('lot_reserved', 'Outro jogador está comprando este lote agora.', 409);
  }
  // A área rural: aberta, fora da regra do bairro, até RURAL_MAX por jogador.
  if (lot.zone === RURAL_ZONE) {
    const rurais = buyer.owned.filter((o) => o.zone === RURAL_ZONE).length;
    if (rurais >= RURAL_MAX) throw new AppError('rural_limit', `Cada jogador pode ter até ${RURAL_MAX} áreas rurais.`, 409);
    return;
  }
  if (lot.district >= city.openCount) {
    throw new AppError('district_closed', 'Este bairro ainda não abriu para venda.', 409);
  }
  // doc 03 §5: um bairro por jogador na região (as áreas rurais não contam).
  const urbanos = buyer.owned.filter((o) => o.zone !== RURAL_ZONE);
  const other = urbanos.find((o) => o.district !== lot.district);
  if (other) {
    throw new AppError('other_district', `Seus lotes ficam no bairro ${other.district + 1}: compre lá.`, 409);
  }
  const area = urbanos.reduce((s, o) => s + o.areaM2, 0) + lot.areaM2;
  if (area > buyer.districtArea * AREA_CAP_SHARE) {
    throw new AppError('area_cap', `Um jogador pode ter até ${AREA_CAP_SHARE * 100}% da área do bairro.`, 409);
  }
}

/**
 * Liberação por bairro (doc 03 §5): enquanto os bairros abertos passarem do
 * limiar de vendidos, abre o próximo. `sold` e `forSale` contam só os lotes
 * vendáveis (sem os da Prefeitura) dos bairros já abertos.
 */
export function nextOpenCount(
  city: Pick<City, 'openCount' | 'districtCount' | 'releaseThreshold'>,
  soldAndForSale: (openCount: number) => { sold: number; forSale: number },
): number {
  let open = city.openCount;
  while (open < city.districtCount) {
    const { sold, forSale } = soldAndForSale(open);
    if (forSale === 0 || sold / forSale < city.releaseThreshold) break;
    open++;
  }
  return open;
}

/** Persistência. Memória e Postgres passam pelo mesmo teste de contrato. */
/** O que a importação da cidade traz de cada lote. */
/** Limite do lançamento (E4.3): até `max` compras pagas ou em andamento desde `since`. */
export interface PurchaseCap {
  since: Date;
  max: number;
}

export function checkCap(cap: PurchaseCap | undefined, bought: number) {
  if (cap && bought >= cap.max) {
    throw new AppError('sale_limit', `No lançamento, cada carteira compra até ${cap.max} lote${cap.max > 1 ? 's' : ''}.`, 409);
  }
}

export type LotImport = Pick<Lot, 'id' | 'district' | 'zone' | 'areaM2' | 'status'> & { polygon?: Polygon | null };

export interface WorldStore {
  /** Carrega (ou recarrega) a cidade; lotes já vendidos mantêm o dono. */
  importCity(city: City, lots: LotImport[]): Promise<void>;
  getCity(code: string): Promise<City | null>;
  /** `rural`: o bairro só tem lotes da área rural (sempre aberto). */
  districts(code: string): Promise<{ order: number; lots: number; sold: number; forSale: number; areaM2: number; rural: boolean }[]>;
  lotsOfDistrict(code: string, district: number): Promise<Lot[]>;
  getLot(code: string, id: number): Promise<Lot | null>;
  lotsOf(accountId: string): Promise<Lot[]>;
  /** Lotes vendidos de todas as cidades (job de impostos). */
  soldLots(): Promise<Lot[]>;
  /** Leilão (E2.6): passa o lote vendido de `from` para `to`. Repetir não faz nada. */
  transferLot(code: string, lotId: number, from: string, to: string): Promise<void>;
  /**
   * Trava o lote, confere a compra e reserva para o comprador; devolve a
   * compra pendente. Pedido repetido do mesmo comprador devolve a mesma compra.
   */
  reserve(
    code: string,
    lotId: number,
    accountId: string,
    now: Date,
    price: (lot: Lot, city: City) => { priceWei: bigint; priceUsd: number },
    cap?: PurchaseCap,
  ): Promise<Purchase>;
  /** Compras pagas ou em andamento da conta na cidade, desde `since` (limite do lançamento). */
  countPurchases(code: string, accountId: string, since: Date): Promise<number>;
  /** Pagamento feito: o lote passa a ser do comprador. false se a reserva se perdeu (vencida e tomada). */
  confirm(purchaseId: string, now: Date): Promise<boolean>;
  /** Pagamento recusado ou devolvido: libera o lote. */
  fail(purchaseId: string, status: 'failed' | 'refunded'): Promise<void>;
  /** Compras pendentes mais antigas que `before`: o job resolve. */
  stalePending(before: Date, limit: number): Promise<Purchase[]>;
}

/** Quem cobra o lote: o ledger do economy. Separado para os testes trocarem por um falso. */
export interface LandPayments {
  /** SCITY do jogador para a Prefeitura. Idempotente pela compra. */
  charge(purchase: Purchase, requestId?: string): Promise<void>;
  /** Devolve o valor, quando a reserva se perdeu depois de pago. Idempotente pela compra. */
  refund(purchase: Purchase, requestId?: string): Promise<void>;
}
