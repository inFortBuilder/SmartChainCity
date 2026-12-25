import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

/**
 * Bairro de férias (E2.5): casas de temporada mobiliadas, com número fixo, que os jogadores compram e alugam
 * por dia, ou alugam da Prefeitura enquanto ninguém comprou.
 *
 * As casas não ficam em lotes: o bairro é um lugar da cidade, desenhado pelo jogo (BairroFerias.cs, no Unity) com
 * um pacote de modelos comprado. A licença do pacote deixa usar as peças e cobrar por elas DENTRO do jogo, e não
 * deixa ligá-las a NFT: por isso a casa de férias não tem mint, voucher nem revenda por SCITY.
 *
 * 1. **Compra:** em THALER, pelo valor do card (estrutura mais móveis). Vai para a queima
 *    (`burn/construction`), como a obra. Quem chega primeiro fica com a casa.
 * 2. **Aluguel:** o dono escolhe o preço por dia (ou tira do aluguel). Um avatar aluga de 1 a 30 dias, pagos
 *    adiantado: 90% ao dono e 10% de taxa (`burn/rent`), o mesmo das casas e das unidades. A casa sem dono é da
 *    Prefeitura, no preço de referência, e o aluguel inteiro vai para a queima.
 * 3. **Moradia:** a casa alugada é a moradia regular do avatar inquilino até o fim do aluguel. Desocupada, é a
 *    do dono. Água, energia e regularização já estão incluídas.
 *
 * Cobrança em duas fases, como no aluguel das casas: fica pendente, o ledger cobra com a chave do registro, e só
 * então vale. Ledger fora: fica pendente, e o job termina.
 *
 * PREMISSAS: 20 casas; até 3 por conta; referência de 0,3% do valor por dia; de 1 a 500 THALER por dia; sem IPTU
 * nem condomínio; o casarão sem o porão do modelo original (e sem o preço dele); a compra de uma casa da Prefeitura alugada respeita o aluguel em curso.
 */
export const VACATION_FEE_BPS = 1000n;
export const MAX_VACATION_HOUSES = 3;
export const MAX_VACATION_LEASE_DAYS = 30;
export const MIN_VACATION_CENTS_PER_DAY = 1_00;
export const MAX_VACATION_CENTS_PER_DAY = 500_00;
const REFERENCE_BPS = 30n;
const DAY_MS = 24 * 3_600_000;

export interface VacationModel {
  code: string;
  label: string;
  areaM2: number;
  floors: number;
  beds: number;
  baths: number;
  /** Estrutura e móveis, em centavos de THALER (a soma dos preços das peças da casa). */
  structureCents: number;
  furnitureCents: number;
}

/** Os cinco modelos de casa. Os valores são a soma das peças, com os preços da loja e do kit (50 THALER/m²). */
export const VACATION_MODELS: readonly VacationModel[] = [
  { code: 'casarao', label: 'Casarão da Varanda', areaM2: 508, floors: 2, beds: 2, baths: 2, structureCents: 20_135_00, furnitureCents: 15_633_00 },
  { code: 'sobrado', label: 'Sobrado com Garagem', areaM2: 190, floors: 2, beds: 1, baths: 1, structureCents: 8_196_00, furnitureCents: 6_782_00 },
  { code: 'mansardas', label: 'Casa das Mansardas', areaM2: 166, floors: 1, beds: 1, baths: 1, structureCents: 8_579_00, furnitureCents: 5_941_00 },
  { code: 'tijolinho', label: 'Casa do Tijolinho', areaM2: 171, floors: 1, beds: 2, baths: 1, structureCents: 7_758_00, furnitureCents: 5_948_00 },
  { code: 'azul', label: 'Casa Azul', areaM2: 154, floors: 1, beds: 1, baths: 1, structureCents: 7_465_00, furnitureCents: 5_963_00 },
];

/**
 * O modelo de cada número, por cidade. Ímpares do lado oeste e pares do leste, da entrada para o fim da rua; as
 * duas últimas são os casarões. A ordem é contrato com o jogo (BairroFerias.cs): só se acrescenta no fim.
 */
export const VACATION_HOUSES: Readonly<Record<string, { name: string; models: readonly string[] }>> = {
  pittsburg: {
    name: 'Bairro de Férias',
    models: [
      'sobrado', 'azul',
      'tijolinho', 'mansardas',
      'azul', 'sobrado',
      'mansardas', 'tijolinho',
      'sobrado', 'azul',
      'tijolinho', 'mansardas',
      'azul', 'sobrado',
      'mansardas', 'tijolinho',
      'sobrado', 'azul',
      'casarao', 'casarao',
    ],
  },
};

export const vacationModel = (code: string) => VACATION_MODELS.find((m) => m.code === code) ?? null;
export const vacationPrice = (m: VacationModel) => m.structureCents + m.furnitureCents;

/** A referência do aluguel por dia: 0,3% do valor, em THALER inteiros. */
export const referenceRent = (m: VacationModel) => Math.max(1, Math.round(Number((BigInt(vacationPrice(m)) * REFERENCE_BPS) / 10_000n) / 100)) * 100;

export interface VacationSpec {
  city: string;
  number: number;
  model: VacationModel;
}

/** A casa daquele número na cidade, ou null. */
export function vacationSpec(city: string, number: number): VacationSpec | null {
  const code = Object.hasOwn(VACATION_HOUSES, city) ? VACATION_HOUSES[city]!.models[number - 1] : undefined;
  const model = code ? vacationModel(code) : null;
  return model ? { city, number, model } : null;
}

export const vacationSpecs = (city: string): VacationSpec[] =>
  (Object.hasOwn(VACATION_HOUSES, city) ? VACATION_HOUSES[city]!.models : []).map((_, i) => vacationSpec(city, i + 1)!);

export type VacationStatus = 'pending' | 'owned';

/** A casa comprada. Sem registro, ela é da Prefeitura. */
export interface VacationHouse {
  id: string;
  city: string;
  number: number;
  ownerAccountId: string;
  priceCents: number;
  status: VacationStatus;
  /** Preço do aluguel por dia escolhido pelo dono; null fora do aluguel. */
  centsPerDay: number | null;
  createdAt: Date;
}

export interface VacationLease {
  id: string;
  city: string;
  number: number;
  /** null: a casa era da Prefeitura. */
  ownerAccountId: string | null;
  tenantAccountId: string;
  avatarId: string;
  centsPerDay: number;
  days: number;
  startsAt: Date;
  endsAt: Date;
  status: 'pending' | 'paid' | 'failed';
  createdAt: Date;
}

export interface VacationStore {
  /**
   * Grava a compra pendente. Recusa `house_taken` se a casa já tem dono (ou compra em curso) e
   * `vacation_limit` se a conta já tem `limit` casas, contadas com a conta travada.
   */
  beginPurchase(house: VacationHouse, limit: number): Promise<void>;
  finishPurchase(id: string): Promise<void>;
  /** Apaga a compra pendente: a casa volta para a Prefeitura. */
  dropPurchase(id: string): Promise<void>;
  pendingPurchases(olderThan: Date): Promise<VacationHouse[]>;
  getHouse(city: string, number: number): Promise<VacationHouse | null>;
  housesIn(city: string): Promise<VacationHouse[]>;
  housesOf(accountId: string): Promise<VacationHouse[]>;
  setRent(id: string, centsPerDay: number | null): Promise<void>;
  /**
   * Grava o aluguel pendente, com a casa travada: recusa `house_rented` se outro avatar tem aluguel em curso ou
   * pendente. O mesmo avatar estende do fim do atual.
   */
  beginLease(lease: VacationLease, now: Date): Promise<VacationLease>;
  finishLease(id: string): Promise<void>;
  failLease(id: string): Promise<void>;
  pendingLeases(olderThan: Date): Promise<VacationLease[]>;
  /** Aluguéis pagos que ainda não terminaram, da cidade. */
  leasesIn(city: string, now: Date): Promise<VacationLease[]>;
  /** Aluguéis pagos e em curso de uma conta inquilina. */
  activeLeasesOf(accountId: string, now: Date): Promise<VacationLease[]>;
  /** Total pago pelos inquilinos de cada casa do dono, em centavos (antes da taxa), e os dias alugados. */
  incomeOf(accountId: string): Promise<{ city: string; number: number; grossCents: number; ownerCents: number; days: number }[]>;
}

export interface VacationPayments {
  /** Comprador → queima, pelo valor da casa. Idempotente pela compra. */
  chargePurchase(house: VacationHouse, requestId?: string): Promise<void>;
  /** Inquilino → dono, com a taxa (ou tudo para a queima, na casa da Prefeitura). Idempotente pelo aluguel. */
  chargeLease(lease: VacationLease, requestId?: string): Promise<void>;
}

export const vacationLeaseAmount = (l: Pick<VacationLease, 'centsPerDay' | 'days'>) => l.centsPerDay * l.days;

/** 90% ao dono e 10% de taxa; na casa da Prefeitura, tudo é taxa. */
export function vacationLeaseSplit(l: Pick<VacationLease, 'centsPerDay' | 'days' | 'ownerAccountId'>) {
  const amount = vacationLeaseAmount(l);
  const fee = l.ownerAccountId ? Number((BigInt(amount) * VACATION_FEE_BPS) / 10_000n) : amount;
  return { owner: amount - fee, fee };
}

const specOr404 = (city: string, number: number) => {
  const spec = vacationSpec(city, number);
  if (!spec) throw new AppError('not_found', 'Casa de férias não encontrada.', 404);
  return spec;
};

const isBroke = (error: unknown) => error instanceof AppError && error.code === 'insufficient_thaler';

/** Compra a casa da Prefeitura. Ela já entra no aluguel pelo preço de referência, e o dono muda quando quiser. */
export async function buyVacationHouse(
  store: VacationStore,
  payments: VacationPayments,
  input: { city: string; number: number; accountId: string; requestId?: string },
  now: Date,
): Promise<VacationHouse> {
  const spec = specOr404(input.city, input.number);
  const house: VacationHouse = {
    id: randomUUID(),
    city: spec.city,
    number: spec.number,
    ownerAccountId: input.accountId,
    priceCents: vacationPrice(spec.model),
    status: 'pending',
    centsPerDay: referenceRent(spec.model),
    createdAt: now,
  };
  await store.beginPurchase(house, MAX_VACATION_HOUSES);
  try {
    await payments.chargePurchase(house, input.requestId);
  } catch (error) {
    if (isBroke(error)) await store.dropPurchase(house.id);
    throw error;
  }
  await store.finishPurchase(house.id);
  return { ...house, status: 'owned' };
}

/** O dono põe (ou, com null, tira) o preço do aluguel por dia. O aluguel em curso segue como foi pago. */
export async function setVacationRent(
  store: VacationStore,
  input: { city: string; number: number; accountId: string; centsPerDay: number | null },
): Promise<void> {
  specOr404(input.city, input.number);
  const house = await store.getHouse(input.city, input.number);
  if (house?.status !== 'owned' || house.ownerAccountId !== input.accountId) {
    throw new AppError('not_owner', 'Só o dono muda o aluguel da casa.', 403);
  }
  const c = input.centsPerDay;
  if (c !== null && (!Number.isInteger(c) || c < MIN_VACATION_CENTS_PER_DAY || c > MAX_VACATION_CENTS_PER_DAY)) {
    throw new AppError('invalid_rent', `O aluguel vai de 1 a ${MAX_VACATION_CENTS_PER_DAY / 100} THALER por dia.`, 400);
  }
  await store.setRent(house.id, c);
}

/** Um avatar aluga a casa: do dono, pelo preço dele, ou da Prefeitura, pelo de referência. */
export async function leaseVacationHouse(
  store: VacationStore,
  payments: VacationPayments,
  input: { city: string; number: number; accountId: string; avatarId: string; days: number; maxCentsPerDay?: number; requestId?: string },
  now: Date,
): Promise<VacationLease> {
  const spec = specOr404(input.city, input.number);
  if (!Number.isInteger(input.days) || input.days < 1 || input.days > MAX_VACATION_LEASE_DAYS) {
    throw new AppError('invalid_lease', `De 1 a ${MAX_VACATION_LEASE_DAYS} dias por vez.`, 400);
  }
  const house = await store.getHouse(spec.city, spec.number);
  if (house?.status === 'pending') throw new AppError('house_taken', 'A casa está sendo comprada agora.', 409);
  if (house?.ownerAccountId === input.accountId) throw new AppError('own_house', 'A casa é sua: fique nela de graça.', 409);
  const centsPerDay = house ? house.centsPerDay : referenceRent(spec.model);
  if (centsPerDay === null) throw new AppError('house_not_for_rent', 'A casa não está para alugar.', 409);
  // O preço que o jogador viu no card: se o dono subiu nesse meio-tempo, ele decide de novo.
  if (input.maxCentsPerDay !== undefined && centsPerDay > input.maxCentsPerDay) {
    throw new AppError('rent_changed', 'O preço do aluguel mudou. Confira de novo.', 409);
  }
  const lease = await store.beginLease(
    {
      id: randomUUID(),
      city: spec.city,
      number: spec.number,
      ownerAccountId: house?.ownerAccountId ?? null,
      tenantAccountId: input.accountId,
      avatarId: input.avatarId,
      centsPerDay,
      days: input.days,
      startsAt: now,
      endsAt: new Date(now.getTime() + input.days * DAY_MS),
      status: 'pending',
      createdAt: now,
    },
    now,
  );
  if (lease.endsAt.getTime() - now.getTime() > MAX_VACATION_LEASE_DAYS * DAY_MS) {
    await store.failLease(lease.id);
    throw new AppError('lease_prepaid', `No máximo ${MAX_VACATION_LEASE_DAYS} dias pagos adiantado.`, 409);
  }
  try {
    await payments.chargeLease(lease, input.requestId);
  } catch (error) {
    if (isBroke(error)) await store.failLease(lease.id);
    throw error;
  }
  await store.finishLease(lease.id);
  return { ...lease, status: 'paid' };
}

/** Job: compras e aluguéis que ficaram pendentes (resposta do ledger perdida). */
export async function settleVacation(store: VacationStore, payments: VacationPayments, now: Date): Promise<number> {
  const before = new Date(now.getTime() - 30_000);
  let n = 0;
  const settle = async (charge: () => Promise<void>, finish: () => Promise<void>, undo: () => Promise<void>) => {
    try {
      await charge();
    } catch (error) {
      if (!isBroke(error)) return;
      await undo();
      n++;
      return;
    }
    await finish();
    n++;
  };
  for (const h of await store.pendingPurchases(before)) {
    await settle(() => payments.chargePurchase(h), () => store.finishPurchase(h.id), () => store.dropPurchase(h.id));
  }
  for (const l of await store.pendingLeases(before)) {
    await settle(() => payments.chargeLease(l), () => store.finishLease(l.id), () => store.failLease(l.id));
  }
  return n;
}

export const vacationLabel = (s: VacationSpec) => `${s.model.label}, nº ${s.number}`;
/** O identificador da casa como moradia (rota interna `homes`). */
export const vacationHomeId = (city: string, number: number) => `ferias:${city}:${number}`;

export const vacationModelDto = (m: VacationModel) => ({
  code: m.code,
  label: m.label,
  area_m2: m.areaM2,
  floors: m.floors,
  beds: m.beds,
  baths: m.baths,
  structure_cents: m.structureCents,
  furniture_cents: m.furnitureCents,
  price_cents: vacationPrice(m),
  reference_cents_per_day: referenceRent(m),
});

/** O card da casa: à venda, para alugar, sua ou alugada. O dono não é exposto, só "seu" e "da Prefeitura". */
export function vacationHouseDto(s: VacationSpec, house: VacationHouse | null, leases: VacationLease[], me: string | null, now: Date) {
  // O aluguel que termina por último, entre os que ainda valem.
  const lease = leases.filter((l) => l.endsAt > now).sort((a, b) => b.endsAt.getTime() - a.endsAt.getTime())[0] ?? null;
  const mine = me !== null && house?.status === 'owned' && house.ownerAccountId === me;
  const rentedByMe = !!lease && me !== null && lease.tenantAccountId === me;
  const rent = house ? house.centsPerDay : referenceRent(s.model);
  return {
    number: s.number,
    model: s.model.code,
    label: vacationLabel(s),
    price_cents: vacationPrice(s.model),
    for_sale: !house,
    city_owned: !house,
    mine,
    rent_cents_per_day: rent,
    for_rent: rent !== null && house?.status !== 'pending' && !mine && (!lease || rentedByMe),
    rented_until: lease ? lease.endsAt.toISOString() : null,
    rented_by_me: rentedByMe,
    ...(rentedByMe ? { avatar_id: lease.avatarId } : {}),
  };
}

export const vacationLeaseDto = (l: VacationLease) => ({
  id: l.id,
  city: l.city,
  number: l.number,
  avatar_id: l.avatarId,
  days: l.days,
  cents_per_day: l.centsPerDay,
  amount_cents: vacationLeaseAmount(l),
  starts_at: l.startsAt.toISOString(),
  ends_at: l.endsAt.toISOString(),
});
