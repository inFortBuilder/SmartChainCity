import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

import { type Property, type PropertyStore, isRegular, phaseOf, typeOf } from './properties.js';

/**
 * Aluguel das casas do catálogo (doc 03 §6, E2.5): o dono de uma casa pronta (T1, T2, T3) oferece por dia, e
 * um avatar de outra conta aluga para morar, como nas unidades dos prédios (units.ts, E3.11).
 *
 * 1. **Oferta:** o dono põe o preço por dia (ou tira). Só casa residencial pronta. A oferta vale enquanto quem
 *    a fez for o dono: se a casa troca de dono (venda, leilão, blockchain), ela cai sozinha.
 * 2. **Aluguel:** de 1 a 30 dias, pagos adiantado; 90% vão ao dono e 10% são a taxa da Prefeitura
 *    (`burn/rent`, a mesma das unidades). Um morador por vez; o mesmo avatar estende do fim do atual.
 *    A casa precisa estar regular na hora (regularizada, com água e energia, e o dono com o lote): é o que o
 *    inquilino compra.
 * 3. **Moradia:** a casa alugada é a moradia regular do avatar inquilino (game-core, fator do turno) até o
 *    fim do aluguel ou até a água ou a energia vencerem, o que vier antes. Enquanto ela está alugada, não
 *    conta como moradia do dono (ele saiu dela).
 * 4. **Visita:** o inquilino entra na casa como morador (geladeira, fogão, cama e banheiro valem para ele).
 *
 * Cobrança em duas fases, como nas unidades: o aluguel fica pendente, o ledger cobra com a chave do aluguel,
 * e só então vale. Ledger fora: fica pendente, e o job termina.
 *
 * PREMISSAS: de 1 a 500 THALER por dia; 10% de taxa; até 30 dias pagos adiantado; a renda do imóvel (pool
 * P2E) continua com o dono durante o aluguel (é a renda do imóvel, não a do inquilino); o aluguel em curso
 * segue até o fim mesmo se a casa trocar de dono (o inquilino já pagou).
 */
export const HOUSE_RENT_FEE_BPS = 1000n;
export const MAX_HOUSE_LEASE_DAYS = 30;
export const MAX_HOUSE_RENT_CENTS_PER_DAY = 500_00;
const DAY_MS = 24 * 3_600_000;

export type HouseLeaseStatus = 'pending' | 'paid' | 'failed';

export interface HouseRentOffer {
  propertyId: string;
  /** Quem ofereceu: a oferta só vale enquanto ele for o dono da casa. */
  ownerAccountId: string;
  city: string;
  centsPerDay: number;
  updatedAt: Date;
}

export interface HouseLease {
  id: string;
  propertyId: string;
  ownerAccountId: string;
  tenantAccountId: string;
  avatarId: string;
  centsPerDay: number;
  days: number;
  startsAt: Date;
  endsAt: Date;
  status: HouseLeaseStatus;
  createdAt: Date;
}

export interface HouseRentStore {
  setOffer(offer: HouseRentOffer): Promise<void>;
  dropOffer(propertyId: string): Promise<void>;
  getOffer(propertyId: string): Promise<HouseRentOffer | null>;
  /** Ofertas da cidade, as mais baratas primeiro. */
  offersIn(city: string, limit: number): Promise<HouseRentOffer[]>;
  /**
   * Grava o aluguel pendente, numa transação com a casa travada: recusa (`house_rented`) se outro avatar tem
   * aluguel em curso ou pendente nela. O mesmo avatar estende do fim do atual.
   */
  beginLease(lease: HouseLease, now: Date): Promise<HouseLease>;
  finishLease(id: string): Promise<void>;
  failLease(id: string): Promise<void>;
  pendingLeases(olderThan: Date): Promise<HouseLease[]>;
  /** Aluguéis pagos e em curso de uma conta inquilina. */
  activeLeasesOf(accountId: string, now: Date): Promise<HouseLease[]>;
  /** O aluguel pago em curso (o que termina por último) da casa. */
  activeLeaseOf(propertyId: string, now: Date): Promise<HouseLease | null>;
}

export interface HouseRentPayments {
  /** Inquilino → dono, com a taxa da Prefeitura. Idempotente pelo aluguel. */
  chargeLease(lease: HouseLease, requestId?: string): Promise<void>;
}

const bps = (cents: number, b: bigint) => Number((BigInt(cents) * b) / 10_000n);

export function houseLeaseSplit(amountCents: number) {
  const fee = bps(amountCents, HOUSE_RENT_FEE_BPS);
  return { owner: amountCents - fee, fee };
}

export const houseLeaseAmount = (l: Pick<HouseLease, 'centsPerDay' | 'days'>) => l.centsPerDay * l.days;

/** A casa pode ser alugada: residencial e pronta. */
export const rentableHouse = (p: Property, now: Date) => typeOf(p.type)?.use === 'residencial' && phaseOf(p, now) === 'ready';

/** A oferta em vigor da casa (a de quem ainda é o dono), ou null. */
export const liveOffer = (offer: HouseRentOffer | null, p: Property | null) =>
  offer && p && offer.ownerAccountId === p.ownerAccountId ? offer : null;

/** O dono põe (ou, com null, tira) o preço do aluguel por dia. */
export async function offerHouse(
  properties: PropertyStore,
  rents: HouseRentStore,
  input: { propertyId: string; accountId: string; centsPerDay: number | null },
  now: Date,
): Promise<HouseRentOffer | null> {
  const p = await properties.getProperty(input.propertyId);
  if (!p) throw new AppError('not_found', 'Imóvel não encontrado.', 404);
  if (p.ownerAccountId !== input.accountId) throw new AppError('not_owner', 'Só o dono põe a casa para alugar.', 403);
  if (input.centsPerDay === null) {
    await rents.dropOffer(p.id);
    return null;
  }
  if (!rentableHouse(p, now)) throw new AppError('not_rentable', 'Só casa residencial pronta vai para aluguel.', 409);
  if (!Number.isInteger(input.centsPerDay) || input.centsPerDay < 1_00 || input.centsPerDay > MAX_HOUSE_RENT_CENTS_PER_DAY) {
    throw new AppError('invalid_rent', `O aluguel vai de 1 a ${MAX_HOUSE_RENT_CENTS_PER_DAY / 100} THALER por dia.`, 400);
  }
  const offer = { propertyId: p.id, ownerAccountId: p.ownerAccountId, city: p.city, centsPerDay: input.centsPerDay, updatedAt: now };
  await rents.setOffer(offer);
  return offer;
}

/**
 * Um avatar aluga a casa para morar. `lotOwner` diz quem tem o lote agora: a casa só vale (regular) com o dono
 * também dono do lote (doc 07 §2.2).
 */
export async function leaseHouse(
  properties: PropertyStore,
  rents: HouseRentStore,
  payments: HouseRentPayments,
  input: { propertyId: string; accountId: string; avatarId: string; days: number; requestId?: string },
  now: Date,
  lotOwner: (city: string, lotId: number) => Promise<string | null>,
): Promise<HouseLease> {
  if (!Number.isInteger(input.days) || input.days < 1 || input.days > MAX_HOUSE_LEASE_DAYS) {
    throw new AppError('invalid_lease', `De 1 a ${MAX_HOUSE_LEASE_DAYS} dias por vez.`, 400);
  }
  const p = await properties.getProperty(input.propertyId);
  if (!p) throw new AppError('not_found', 'Imóvel não encontrado.', 404);
  const offer = liveOffer(await rents.getOffer(p.id), p);
  if (!offer || !rentableHouse(p, now)) throw new AppError('house_not_for_rent', 'A casa não está para alugar.', 409);
  if (p.ownerAccountId === input.accountId) throw new AppError('own_house', 'A casa é sua: more nela de graça.', 409);
  if (!isRegular(p, now) || (await lotOwner(p.city, p.lotId)) !== p.ownerAccountId) {
    throw new AppError('house_not_regular', 'A casa está sem regularização, água ou energia em dia: o dono precisa acertar antes.', 409);
  }
  const lease = await rents.beginLease(
    {
      id: randomUUID(),
      propertyId: p.id,
      ownerAccountId: p.ownerAccountId,
      tenantAccountId: input.accountId,
      avatarId: input.avatarId,
      centsPerDay: offer.centsPerDay,
      days: input.days,
      startsAt: now,
      endsAt: new Date(now.getTime() + input.days * DAY_MS),
      status: 'pending',
      createdAt: now,
    },
    now,
  );
  if (lease.endsAt.getTime() - now.getTime() > MAX_HOUSE_LEASE_DAYS * DAY_MS) {
    await rents.failLease(lease.id);
    throw new AppError('lease_prepaid', `No máximo ${MAX_HOUSE_LEASE_DAYS} dias pagos adiantado.`, 409);
  }
  try {
    await payments.chargeLease(lease, input.requestId);
  } catch (error) {
    if (error instanceof AppError && error.code === 'insufficient_thaler') await rents.failLease(lease.id);
    throw error;
  }
  await rents.finishLease(lease.id);
  return { ...lease, status: 'paid' };
}

/** Job: aluguéis que ficaram pendentes (resposta do ledger perdida). */
export async function settleHouseLeases(rents: HouseRentStore, payments: HouseRentPayments, now: Date): Promise<number> {
  let n = 0;
  for (const l of await rents.pendingLeases(new Date(now.getTime() - 30_000))) {
    try {
      await payments.chargeLease(l);
      await rents.finishLease(l.id);
      n++;
    } catch (error) {
      if (error instanceof AppError && error.code === 'insufficient_thaler') {
        await rents.failLease(l.id);
        n++;
      }
    }
  }
  return n;
}

/** O que a ficha da casa mostra do aluguel. */
export const houseRentDto = (offer: HouseRentOffer | null, lease: HouseLease | null, me: string | null, now: Date) => ({
  rent_cents_per_day: offer?.centsPerDay ?? null,
  rented_until: lease && lease.endsAt > now ? lease.endsAt.toISOString() : null,
  rented_by_me: !!lease && me !== null && lease.tenantAccountId === me && lease.endsAt > now,
});

export const houseLeaseDto = (l: HouseLease) => ({
  id: l.id,
  property_id: l.propertyId,
  avatar_id: l.avatarId,
  days: l.days,
  cents_per_day: l.centsPerDay,
  amount_cents: houseLeaseAmount(l),
  starts_at: l.startsAt.toISOString(),
  ends_at: l.endsAt.toISOString(),
});
