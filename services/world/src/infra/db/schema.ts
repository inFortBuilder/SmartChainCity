import { sql } from 'drizzle-orm';
import {
  bigserial,
  boolean,
  check,
  doublePrecision,
  index,
  integer,
  jsonb,
  numeric,
  pgSchema,
  primaryKey,
  real,
  smallint,
  text,
  timestamp,
  uniqueIndex,
  uuid,
} from 'drizzle-orm/pg-core';

/**
 * Esquema próprio `world`. A geometria dos lotes fica nos arquivos estáticos
 * por bairro (o mapa já baixa); aqui fica o que muda e o que decide a venda:
 * zona, área, bairro, situação e dono (ADR-0012, doc 06 §2).
 */
export const world = pgSchema('world');

const timestamptz = (name: string) => timestamp(name, { withTimezone: true });

export const city = world.table('city', {
  code: text('code').primaryKey(),
  name: text('name').notNull(),
  zones: jsonb('zones').notNull(),
  openCount: integer('open_count').notNull(),
  districtCount: integer('district_count').notNull(),
  releaseThreshold: real('release_threshold').notNull(),
});

export const lot = world.table(
  'lot',
  {
    city: text('city')
      .notNull()
      .references(() => city.code),
    id: integer('id').notNull(),
    district: smallint('district').notNull(),
    zone: text('zone').notNull(),
    areaM2: doublePrecision('area_m2').notNull(),
    status: text('status').notNull(),
    ownerAccountId: uuid('owner_account_id'),
    reservedBy: uuid('reserved_by'),
    reservedUntil: timestamptz('reserved_until'),
    reservationId: uuid('reservation_id'),
    soldAt: timestamptz('sold_at'),
    polygon: jsonb('polygon'),
  },
  (t) => [
    primaryKey({ columns: [t.city, t.id] }),
    index('lot_district_idx').on(t.city, t.district),
    index('lot_owner_idx').on(t.ownerAccountId),
    check('lot_status_check', sql`${t.status} in ('vacant', 'reserved', 'sold', 'civic')`),
    // Lote vendido sempre tem dono; nenhum outro tem.
    check('lot_owner_check', sql`(${t.status} = 'sold') = (${t.ownerAccountId} is not null)`),
  ],
);

export const purchase = world.table(
  'purchase',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    accountId: uuid('account_id').notNull(),
    priceWei: numeric('price_wei', { precision: 78, scale: 0 }).notNull(),
    priceUsd: doublePrecision('price_usd').notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    index('purchase_pending_idx').on(t.status, t.createdAt),
    check('purchase_status_check', sql`${t.status} in ('pending', 'paid', 'failed', 'refunded')`),
  ],
);

/** Imóveis sobre os lotes (doc 03 §6, E2.5). Um por lote, por enquanto. */
export const property = world.table(
  'property',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    ownerAccountId: uuid('owner_account_id').notNull(),
    type: text('type').notNull(),
    level: smallint('level').notNull(),
    status: text('status').notNull(),
    priceCents: numeric('price_cents', { precision: 20, scale: 0 }).notNull(),
    createdAt: timestamptz('created_at').notNull(),
    readyAt: timestamptz('ready_at').notNull(),
    wearBase: real('wear_base').notNull(),
    wearSince: timestamptz('wear_since').notNull(),
    lastClaimAt: timestamptz('last_claim_at').notNull(),
    // Regularização e infraestrutura (doc 03 §3): sem elas, renda de 50%.
    regularizedAt: timestamptz('regularized_at'),
    waterFrom: timestamptz('water_from'),
    waterUntil: timestamptz('water_until'),
    powerFrom: timestamptz('power_from'),
    powerUntil: timestamptz('power_until'),
  },
  (t) => [
    uniqueIndex('property_lot_idx').on(t.city, t.lotId),
    index('property_owner_idx').on(t.ownerAccountId),
    index('property_pending_idx').on(t.status, t.createdAt),
    check('property_status_check', sql`${t.status} in ('pending', 'active')`),
  ],
);

/** Cada coleta de renda: fecha o período e é paga pelo ledger com a chave da coleta. */
export const propertyClaim = world.table(
  'property_claim',
  {
    id: uuid('id').primaryKey(),
    propertyId: uuid('property_id')
      .notNull()
      .references(() => property.id),
    accountId: uuid('account_id').notNull(),
    amountCents: numeric('amount_cents', { precision: 20, scale: 0 }).notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    index('property_claim_pending_idx').on(t.status, t.createdAt),
    check('property_claim_status_check', sql`${t.status} in ('pending', 'paid')`),
  ],
);

/** Reparo e upgrade: cobrados antes e aplicados com o imóvel travado. Um pendente por imóvel. */
export const propertyWork = world.table(
  'property_work',
  {
    id: uuid('id').primaryKey(),
    propertyId: uuid('property_id')
      .notNull()
      .references(() => property.id),
    accountId: uuid('account_id').notNull(),
    kind: text('kind').notNull(),
    costCents: numeric('cost_cents', { precision: 20, scale: 0 }).notNull(),
    toLevel: smallint('to_level'),
    /** Troca de tipo: o tipo de destino (T1 → T2). */
    toType: text('to_type'),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    uniqueIndex('property_work_one_pending_idx').on(t.propertyId).where(sql`status = 'pending'`),
    index('property_work_pending_idx').on(t.status, t.createdAt),
    check('property_work_kind_check', sql`${t.kind} in ('repair', 'upgrade', 'regularize', 'water', 'power', 'retype')`),
    check('property_work_status_check', sql`${t.status} in ('pending', 'applied', 'failed')`),
  ],
);

/** Impostos dos lotes (E2.6): uma conta por lote, tipo e período. */
export const taxBill = world.table(
  'tax_bill',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    accountId: uuid('account_id').notNull(),
    kind: text('kind').notNull(),
    period: integer('period').notNull(),
    amountCents: numeric('amount_cents', { precision: 20, scale: 0 }).notNull(),
    fineCents: numeric('fine_cents', { precision: 20, scale: 0 }).notNull(),
    dueAt: timestamptz('due_at').notNull(),
    status: text('status').notNull(),
    paidAt: timestamptz('paid_at'),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    uniqueIndex('tax_bill_period_idx').on(t.city, t.lotId, t.kind, t.period),
    index('tax_bill_account_idx').on(t.accountId, t.dueAt),
    index('tax_bill_pending_idx').on(t.status, t.dueAt),
    check('tax_bill_kind_check', sql`${t.kind} in ('iptu', 'pt')`),
    check('tax_bill_status_check', sql`${t.status} in ('pending', 'paid')`),
  ],
);

/** Leilão do lote inadimplente (E2.6): um ativo (`open` ou `charged`) por lote. */
export const auction = world.table(
  'auction',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    sellerAccountId: uuid('seller_account_id').notNull(),
    debtCents: numeric('debt_cents', { precision: 20, scale: 0 }).notNull(),
    billIds: jsonb('bill_ids').notNull(),
    status: text('status').notNull(),
    startsAt: timestamptz('starts_at').notNull(),
    endsAt: timestamptz('ends_at').notNull(),
    winnerAccountId: uuid('winner_account_id'),
    priceCents: numeric('price_cents', { precision: 20, scale: 0 }),
    closedAt: timestamptz('closed_at'),
  },
  (t) => [
    uniqueIndex('auction_one_active_idx').on(t.city, t.lotId).where(sql`status in ('open', 'charged')`),
    index('auction_status_idx').on(t.status, t.endsAt),
    check('auction_status_check', sql`${t.status} in ('open', 'charged', 'settled', 'cancelled', 'unsold')`),
  ],
);

export const auctionBid = world.table(
  'auction_bid',
  {
    id: uuid('id').primaryKey(),
    auctionId: uuid('auction_id')
      .notNull()
      .references(() => auction.id),
    accountId: uuid('account_id').notNull(),
    amountCents: numeric('amount_cents', { precision: 20, scale: 0 }).notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [index('auction_bid_auction_idx').on(t.auctionId, t.amountCents)],
);

/** Prédios de construtores (doc 13 §4, E2.10): validados contra o lote, à espera do alvará. */
export const building = world.table(
  'building',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    ownerAccountId: uuid('owner_account_id').notNull(),
    jobId: text('job_id').notNull(),
    modelId: text('model_id').notNull(),
    modelVersion: integer('model_version').notNull(),
    rotationDeg: real('rotation_deg').notNull(),
    position: jsonb('position').notNull(),
    heightM: real('height_m').notNull(),
    footprintM2: integer('footprint_m2').notNull(),
    floors: integer('floors').notNull(),
    gfaM2: integer('gfa_m2').notNull(),
    outorgaWei: numeric('outorga_wei', { precision: 78, scale: 0 }).notNull(),
    checks: jsonb('checks').notNull(),
    artifacts: jsonb('artifacts').notNull(),
    modelSha256: text('model_sha256'),
    status: text('status').notNull(),
    reviewNote: text('review_note'),
    createdAt: timestamptz('created_at').notNull(),
    reviewedAt: timestamptz('reviewed_at'),
    // Moderação depois do alvará (E3.12): o modelo escondido e a observação para o dono.
    modelHiddenAt: timestamptz('model_hidden_at'),
    modelHiddenNote: text('model_hidden_note'),
  },
  (t) => [
    // Um prédio vigente por lote; os recusados e os removidos ficam no histórico.
    uniqueIndex('building_lot_active_idx').on(t.city, t.lotId).where(sql`status not in ('rejected', 'removed')`),
    index('building_owner_idx').on(t.ownerAccountId),
    index('building_status_idx').on(t.status, t.createdAt),
    check('building_status_check', sql`${t.status} in ('pending_payment', 'pending_review', 'approved', 'rejected', 'removed')`),
  ],
);

/** Posse on-chain → jogo (job chain.sync): até onde o feed do chain-indexer já foi lido. */
export const chainCursor = world.table('chain_cursor', {
  name: text('name').primaryKey(),
  after: integer('after').notNull(),
});

/** Transferência on-chain para uma carteira sem conta: aplicada quando a carteira for ligada. */
export const chainTransferPending = world.table(
  'chain_transfer_pending',
  {
    eventId: integer('event_id').primaryKey(),
    kind: text('kind').notNull(),
    tokenId: text('token_id').notNull(),
    toAddress: text('to_address').notNull(),
  },
  (t) => [index('chain_transfer_pending_token_idx').on(t.kind, t.tokenId), check('chain_transfer_pending_kind_check', sql`${t.kind} in ('lot', 'property')`)],
);

/**
 * Apreensão do NFT no leilão por imposto (ADR-0016): o vencedor pede o voucher
 * e o contrato leva o token até ele. Uma aberta por token.
 */
export const seizure = world.table(
  'seizure',
  {
    id: uuid('id').primaryKey(),
    kind: text('kind').notNull(),
    tokenId: text('token_id').notNull(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    propertyId: uuid('property_id'),
    toAccountId: uuid('to_account_id').notNull(),
    nonce: numeric('nonce', { precision: 78, scale: 0 }).notNull(),
    status: text('status').notNull(),
    createdAt: timestamp('created_at', { withTimezone: true }).notNull(),
    closedAt: timestamp('closed_at', { withTimezone: true }),
  },
  (t) => [
    uniqueIndex('seizure_open_token_idx').on(t.kind, t.tokenId).where(sql`status = 'open'`),
    index('seizure_account_idx').on(t.toAccountId, t.status),
    check('seizure_kind_check', sql`${t.kind} in ('lot', 'property')`),
    check('seizure_status_check', sql`${t.status} in ('open', 'done', 'cancelled')`),
  ],
);

/**
 * Convidados de um imóvel (residência) ou prédio (escritório) para a visita pelo
 * street view. O convite só vale enquanto `invited_by` ainda é o dono.
 */
export const placeGuest = world.table(
  'place_guest',
  {
    kind: text('kind').notNull(),
    placeId: uuid('place_id').notNull(),
    guestAccountId: uuid('guest_account_id').notNull(),
    invitedBy: uuid('invited_by').notNull(),
    createdAt: timestamp('created_at', { withTimezone: true }).notNull(),
  },
  (t) => [
    primaryKey({ columns: [t.kind, t.placeId, t.guestAccountId] }),
    index('place_guest_guest_idx').on(t.guestAccountId),
    check('place_guest_kind_check', sql`${t.kind} in ('property', 'building')`),
  ],
);

/**
 * Venda de lançamento (E4.3): a configuração da abertura de uma cidade, com fila e limite por carteira.
 * Sem linha, a cidade vende sem fila.
 */
export const sale = world.table(
  'sale',
  {
    city: text('city')
      .primaryKey()
      .references(() => city.code),
    opensAt: timestamptz('opens_at').notNull(),
    endsAt: timestamptz('ends_at').notNull(),
    preQueueSeconds: integer('pre_queue_seconds').notNull(),
    batchSize: integer('batch_size').notNull(),
    batchSeconds: integer('batch_seconds').notNull(),
    windowSeconds: integer('window_seconds').notNull(),
    maxLots: integer('max_lots').notNull(),
    requireWallet: boolean('require_wallet').notNull(),
  },
  (t) => [check('sale_window_check', sql`${t.endsAt} > ${t.opensAt} and ${t.batchSize} > 0 and ${t.maxLots} > 0`)],
);

/**
 * Fichas da fila do lançamento. A posição é calculada: quem entrou antes da abertura (`pre_open`) fica na
 * ordem do sorteio (`lottery`), e depois vêm os outros pela ordem de chegada (`id`).
 */
export const saleTicket = world.table(
  'sale_ticket',
  {
    id: bigserial('id', { mode: 'number' }).primaryKey(),
    city: text('city').notNull(),
    accountId: uuid('account_id').notNull(),
    joinedAt: timestamptz('joined_at').notNull(),
    preOpen: boolean('pre_open').notNull(),
    lottery: doublePrecision('lottery').notNull(),
  },
  (t) => [
    index('sale_ticket_account_idx').on(t.city, t.accountId, t.id),
    index('sale_ticket_rank_idx').on(t.city, t.preOpen, t.lottery),
  ],
);

/** Unidades dos prédios de construtores (E3.11): uma linha por apartamento ou loja. */
export const buildingUnit = world.table(
  'building_unit',
  {
    id: uuid('id').primaryKey(),
    buildingId: uuid('building_id')
      .notNull()
      .references(() => building.id),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    builderAccountId: uuid('builder_account_id').notNull(),
    floor: integer('floor').notNull(),
    number: integer('number').notNull(),
    areaM2: real('area_m2').notNull(),
    kind: text('kind').notNull(),
    ownerAccountId: uuid('owner_account_id'),
    priceCents: numeric('price_cents', { precision: 20, scale: 0 }),
    rentCentsPerDay: numeric('rent_cents_per_day', { precision: 20, scale: 0 }),
    pendingSaleId: uuid('pending_sale_id'),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    uniqueIndex('building_unit_position_idx').on(t.buildingId, t.floor, t.number),
    index('building_unit_owner_idx').on(t.ownerAccountId),
    index('building_unit_rent_idx').on(t.city, t.rentCentsPerDay),
    check('building_unit_kind_check', sql`${t.kind} in ('residencial', 'comercial')`),
  ],
);

/** Venda de unidade (primária ou revenda), paga pelo ledger com a chave da venda. */
export const unitSale = world.table(
  'unit_sale',
  {
    id: uuid('id').primaryKey(),
    unitId: uuid('unit_id')
      .notNull()
      .references(() => buildingUnit.id),
    buyerAccountId: uuid('buyer_account_id').notNull(),
    sellerAccountId: uuid('seller_account_id').notNull(),
    builderAccountId: uuid('builder_account_id').notNull(),
    primary: boolean('primary').notNull(),
    priceCents: numeric('price_cents', { precision: 20, scale: 0 }).notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [index('unit_sale_pending_idx').on(t.status, t.createdAt), check('unit_sale_status_check', sql`${t.status} in ('pending', 'paid', 'failed')`)],
);

/** Aluguel de unidade para morar: o avatar inquilino, o período e o pagamento. */
export const unitLease = world.table(
  'unit_lease',
  {
    id: uuid('id').primaryKey(),
    unitId: uuid('unit_id')
      .notNull()
      .references(() => buildingUnit.id),
    ownerAccountId: uuid('owner_account_id').notNull(),
    tenantAccountId: uuid('tenant_account_id').notNull(),
    avatarId: uuid('avatar_id').notNull(),
    centsPerDay: numeric('cents_per_day', { precision: 20, scale: 0 }).notNull(),
    days: integer('days').notNull(),
    startsAt: timestamptz('starts_at').notNull(),
    endsAt: timestamptz('ends_at').notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    index('unit_lease_unit_idx').on(t.unitId, t.endsAt),
    index('unit_lease_tenant_idx').on(t.tenantAccountId, t.endsAt),
    index('unit_lease_pending_idx').on(t.status, t.createdAt),
    check('unit_lease_status_check', sql`${t.status} in ('pending', 'paid', 'failed')`),
  ],
);

/** Oferta de aluguel de uma casa do catálogo (E2.5): só vale enquanto `owner_account_id` for o dono da casa. */
export const houseRentOffer = world.table(
  'house_rent_offer',
  {
    propertyId: uuid('property_id')
      .primaryKey()
      .references(() => property.id),
    ownerAccountId: uuid('owner_account_id').notNull(),
    city: text('city').notNull(),
    centsPerDay: numeric('cents_per_day', { precision: 20, scale: 0 }).notNull(),
    updatedAt: timestamptz('updated_at').notNull(),
  },
  (t) => [index('house_rent_offer_city_idx').on(t.city, t.centsPerDay)],
);

/** Aluguel de casa para morar: o avatar inquilino, o período e o pagamento. */
export const houseLease = world.table(
  'house_lease',
  {
    id: uuid('id').primaryKey(),
    propertyId: uuid('property_id')
      .notNull()
      .references(() => property.id),
    ownerAccountId: uuid('owner_account_id').notNull(),
    tenantAccountId: uuid('tenant_account_id').notNull(),
    avatarId: uuid('avatar_id').notNull(),
    centsPerDay: numeric('cents_per_day', { precision: 20, scale: 0 }).notNull(),
    days: integer('days').notNull(),
    startsAt: timestamptz('starts_at').notNull(),
    endsAt: timestamptz('ends_at').notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    index('house_lease_property_idx').on(t.propertyId, t.endsAt),
    index('house_lease_tenant_idx').on(t.tenantAccountId, t.endsAt),
    index('house_lease_pending_idx').on(t.status, t.createdAt),
    check('house_lease_status_check', sql`${t.status} in ('pending', 'paid', 'failed')`),
  ],
);

/** Bairro de férias (E2.5): a casa comprada. Sem linha, a casa é da Prefeitura. */
export const vacationHouse = world.table(
  'vacation_house',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    number: integer('number').notNull(),
    ownerAccountId: uuid('owner_account_id').notNull(),
    priceCents: numeric('price_cents', { precision: 20, scale: 0 }).notNull(),
    status: text('status').notNull(),
    /** Preço do aluguel por dia; null fora do aluguel. */
    centsPerDay: numeric('cents_per_day', { precision: 20, scale: 0 }),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    uniqueIndex('vacation_house_number_idx').on(t.city, t.number),
    index('vacation_house_owner_idx').on(t.ownerAccountId),
    index('vacation_house_pending_idx').on(t.status, t.createdAt),
    check('vacation_house_status_check', sql`${t.status} in ('pending', 'owned')`),
  ],
);

/** Aluguel de casa de férias: o avatar, o período e o pagamento. Sem dono, a casa era da Prefeitura. */
export const vacationLease = world.table(
  'vacation_lease',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    number: integer('number').notNull(),
    ownerAccountId: uuid('owner_account_id'),
    tenantAccountId: uuid('tenant_account_id').notNull(),
    avatarId: uuid('avatar_id').notNull(),
    centsPerDay: numeric('cents_per_day', { precision: 20, scale: 0 }).notNull(),
    days: integer('days').notNull(),
    startsAt: timestamptz('starts_at').notNull(),
    endsAt: timestamptz('ends_at').notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    index('vacation_lease_house_idx').on(t.city, t.number, t.endsAt),
    index('vacation_lease_tenant_idx').on(t.tenantAccountId, t.endsAt),
    index('vacation_lease_owner_idx').on(t.ownerAccountId),
    index('vacation_lease_pending_idx').on(t.status, t.createdAt),
    check('vacation_lease_status_check', sql`${t.status} in ('pending', 'paid', 'failed')`),
  ],
);

/** IPTU e condomínio das unidades dos prédios (E3.11): uma conta por unidade, tipo e período. */
export const unitBill = world.table(
  'unit_bill',
  {
    id: uuid('id').primaryKey(),
    unitId: uuid('unit_id')
      .notNull()
      .references(() => buildingUnit.id),
    buildingId: uuid('building_id').notNull(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    accountId: uuid('account_id').notNull(),
    kind: text('kind').notNull(),
    period: integer('period').notNull(),
    amountCents: numeric('amount_cents', { precision: 20, scale: 0 }).notNull(),
    fineCents: numeric('fine_cents', { precision: 20, scale: 0 }).notNull(),
    dueAt: timestamptz('due_at').notNull(),
    status: text('status').notNull(),
    paidAt: timestamptz('paid_at'),
    createdAt: timestamptz('created_at').notNull(),
  },
  (t) => [
    uniqueIndex('unit_bill_period_idx').on(t.unitId, t.kind, t.period),
    index('unit_bill_account_idx').on(t.accountId, t.dueAt),
    index('unit_bill_pending_idx').on(t.status, t.dueAt),
    check('unit_bill_kind_check', sql`${t.kind} in ('iptu', 'condominio')`),
    check('unit_bill_status_check', sql`${t.status} in ('pending', 'paid')`),
  ],
);

/**
 * Projeto paramétrico da casa no lote (ADR-0018, fase 1): o rascunho (versão 0), as obras e a versão vigente.
 * Um rascunho, uma obra pendente e uma versão vigente por lote, no máximo.
 */
export const lotProject = world.table(
  'lot_project',
  {
    id: uuid('id').primaryKey(),
    city: text('city').notNull(),
    lotId: integer('lot_id').notNull(),
    propertyId: uuid('property_id').references(() => property.id),
    accountId: uuid('account_id').notNull(),
    version: integer('version').notNull(),
    status: text('status').notNull(),
    kit: text('kit').notNull(),
    data: jsonb('data').notNull(),
    totalCents: numeric('total_cents', { precision: 20, scale: 0 }).notNull(),
    chargedCents: numeric('charged_cents', { precision: 20, scale: 0 }).notNull(),
    heightM: real('height_m').notNull(),
    gfaM2: real('gfa_m2').notNull(),
    triangles: integer('triangles').notNull(),
    // Outorga onerosa (fase 2): a área acima do coeficiente que esta obra paga, o valor e quando foi paga.
    outorgaM2: numeric('outorga_m2', { precision: 12, scale: 2 }).notNull().default('0'),
    outorgaCentiScity: numeric('outorga_centi_scity', { precision: 20, scale: 0 }).notNull().default('0'),
    outorgaPaidAt: timestamptz('outorga_paid_at'),
    createdAt: timestamptz('created_at').notNull(),
    activatedAt: timestamptz('activated_at'),
  },
  (t) => [
    uniqueIndex('lot_project_draft_idx').on(t.city, t.lotId).where(sql`${t.status} = 'draft'`),
    uniqueIndex('lot_project_pending_idx').on(t.city, t.lotId).where(sql`${t.status} = 'pending'`),
    uniqueIndex('lot_project_active_idx').on(t.city, t.lotId).where(sql`${t.status} = 'active'`),
    uniqueIndex('lot_project_version_idx').on(t.city, t.lotId, t.version).where(sql`${t.status} <> 'draft'`),
    index('lot_project_stale_idx').on(t.status, t.createdAt),
    check('lot_project_status_check', sql`${t.status} in ('draft', 'pending', 'active', 'superseded', 'failed')`),
  ],
);

/** Denúncias de prédio (E3.12): uma por conta e prédio; a Prefeitura arquiva ou esconde o modelo. */
export const buildingReport = world.table(
  'building_report',
  {
    id: uuid('id').primaryKey(),
    buildingId: uuid('building_id')
      .notNull()
      .references(() => building.id),
    reporterAccountId: uuid('reporter_account_id').notNull(),
    reason: text('reason').notNull(),
    details: text('details'),
    status: text('status').notNull(),
    note: text('note'),
    createdAt: timestamptz('created_at').notNull(),
    resolvedAt: timestamptz('resolved_at'),
  },
  (t) => [
    uniqueIndex('building_report_once_idx').on(t.buildingId, t.reporterAccountId),
    index('building_report_open_idx').on(t.createdAt).where(sql`${t.status} = 'open'`),
    index('building_report_account_idx').on(t.reporterAccountId, t.createdAt),
    check('building_report_reason_check', sql`${t.reason} in ('offensive', 'trademark', 'copied', 'other')`),
    check('building_report_status_check', sql`${t.status} in ('open', 'dismissed', 'upheld')`),
  ],
);

/** Devoluções da remoção de um prédio (E3.12), pagas pelo ledger com a chave da devolução. */
export const buildingRefund = world.table(
  'building_refund',
  {
    id: uuid('id').primaryKey(),
    buildingId: uuid('building_id')
      .notNull()
      .references(() => building.id),
    kind: text('kind').notNull(),
    refId: uuid('ref_id').notNull(),
    unitId: uuid('unit_id').references(() => buildingUnit.id),
    payeeAccountId: uuid('payee_account_id').notNull(),
    builderAccountId: uuid('builder_account_id').notNull(),
    currency: text('currency').notNull(),
    amount: numeric('amount', { precision: 78, scale: 0 }).notNull(),
    fromBuilder: numeric('from_builder', { precision: 78, scale: 0 }).notNull(),
    status: text('status').notNull(),
    createdAt: timestamptz('created_at').notNull(),
    triedAt: timestamptz('tried_at'),
    paidAt: timestamptz('paid_at'),
  },
  (t) => [
    uniqueIndex('building_refund_once_idx').on(t.kind, t.refId),
    index('building_refund_building_idx').on(t.buildingId),
    index('building_refund_payee_idx').on(t.payeeAccountId, t.createdAt),
    index('building_refund_pending_idx').on(t.triedAt).where(sql`${t.status} = 'pending'`),
    check('building_refund_kind_check', sql`${t.kind} in ('outorga', 'unit', 'lease')`),
    check('building_refund_status_check', sql`${t.status} in ('pending', 'paid')`),
    check('building_refund_amount_check', sql`${t.amount} > 0 and ${t.fromBuilder} >= 0 and ${t.fromBuilder} <= ${t.amount}`),
  ],
);
