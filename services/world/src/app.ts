import cors from '@fastify/cors';
import { AppError, bearerToken, observe, requireServiceToken, serverOptions, verifyAccessToken } from '@scc/shared';
import Fastify, { type FastifyRequest } from 'fastify';
import { z } from 'zod';

import type { Config } from './config.js';
import { type QuoteSigner, type WalletDirectory, issueOnchainQuote } from './domain/land-quote.js';
import { type BuildingRefund, type RefundPayments, type RemovalStore, quoteRemoval, removeBuilding } from './domain/removals.js';
import {
  type BuildingReport,
  MAX_REPORT_TEXT,
  REPORT_REASONS,
  type ReportStore,
  moderateBuilding,
  reportBuilding,
  reportQueue,
  reportState,
} from './domain/reports.js';
import { MODERATION_CSP, MODERATION_PAGE } from './infra/moderation-page.js';
import { type BuildingVoucherSigner, issueBuildingVoucher } from './domain/building-voucher.js';
import { type PropertyVoucherSigner, issueLevelVoucher, issuePropertyVoucher } from './domain/property-voucher.js';
import {
  ACCRUAL_CAP_DAYS,
  MIN_WEAR_FOR_INCOME,
  REGULARIZATION_SHARE,
  REPAIR_SHARE_PER_POINT,
  UNREGULAR_FACTOR,
  UTILITIES,
  UTILITY_DAILY_CENTS,
  UTILITY_EDGE_EXTRA,
  UTILITY_MAX_AHEAD_DAYS,
  UTILITY_PERIOD_DAYS,
  type Property,
  type PropertyPayments,
  type PropertyStore,
  WEAR_PER_DAY,
  accrued,
  buildProperty,
  claimIncome,
  incomePerDay,
  isRegular,
  nextLevel,
  phaseOf,
  propertyTypes,
  buildable,
  nextTypeOf,
  chainTypeAndLevel,
  regularWindow,
  regularizationCostCents,
  repairCostCents,
  utilityCostOf,
  type WorkKind,
  startWork,
  typeOf,
  wearAt,
  VENUE_TYPES,
  HOTEL_TYPES,
  hotelRooms,
  venueOpen,
} from './domain/properties.js';
import { type LandPayments, type Lot, type WorldStore, isOpen, lotCode, priceOf } from './domain/lots.js';
import { buyLot } from './domain/purchase.js';
import { CURRENT_KIT, kitDto } from './domain/project-kit.js';
import { OUTORGA_CENTI_SCITY_PER_M2, ProjectInvalidError, quoteDto, quoteProject } from './domain/projects.js';
import { PROJECT_PRESETS, ZONE_PRESETS } from './domain/project-presets.js';
import {
  isProjectBuilding,
  type ProjectBuildings,
  type ProjectPayments,
  type ProjectStore,
  REFORM_FEE_CENTS,
  buildProject,
  galleryDto,
  lotProjectDto,
  saveDraft,
} from './domain/lot-projects.js';
import { MODULAR_KIT, buyHouse, houseDto, houseSite, isModularProject, quoteHouse } from './domain/modular-house.js';
import { MemoryProjectStore } from './infra/memory-project-store.js';
import {
  type UnitPayments,
  type UnitStore,
  buyUnit,
  controllerOf,
  generateUnits,
  leaseUnit,
  setUnitOffer,
  unitBuildingDto,
  unitDto,
  unitLabel,
  type Unit,
  unitCode,
} from './domain/units.js';
import {
  type QueueTicket,
  type SaleConfig,
  type SaleStore,
  admitPurchase,
  joinQueue,
  queueOpensAt,
  salePhase,
  ticketState,
  turnOf,
  validateSale,
} from './domain/sale.js';
import { MemorySaleStore } from './infra/memory-sale-store.js';
import {
  type BuilderClient,
  type Building,
  BuildingInvalidError,
  type BuildingStore,
  type OutorgaPayments,
  reviewBuilding,
  submitBuilding,
} from './domain/buildings.js';
import { type BuildingModelSource, BuildingModels, hasModel } from './domain/building-model.js';
import { type ChainTokens, type SeizureKind, type SeizureSigner, type SeizureStore, issueSeizureVoucher, seizureDto } from './domain/seizures.js';
import { type GuestStore, type PlaceKind, buildingInside, guestDto, invite, ownedPlace, placeDto, visit } from './domain/visits.js';
import {
  type UnitBillPayments,
  type UnitBillStore,
  assertUnitNotInDefault,
  payMyUnitFees,
  unitBillDto,
  unitBillTotal,
} from './domain/unit-fees.js';
import {
  type HouseRentPayments,
  type HouseRentStore,
  MAX_HOUSE_LEASE_DAYS,
  MAX_HOUSE_RENT_CENTS_PER_DAY,
  houseLeaseDto,
  houseRentDto,
  leaseHouse,
  liveOffer,
  offerHouse,
  rentableHouse,
} from './domain/house-rent.js';
import {
  MAX_VACATION_CENTS_PER_DAY,
  MAX_VACATION_HOUSES,
  MAX_VACATION_LEASE_DAYS,
  MIN_VACATION_CENTS_PER_DAY,
  VACATION_FEE_BPS,
  VACATION_HOUSES,
  VACATION_MODELS,
  type VacationLease,
  type VacationPayments,
  type VacationSpec,
  type VacationStore,
  buyVacationHouse,
  leaseVacationHouse,
  setVacationRent,
  vacationHomeId,
  vacationHouseDto,
  vacationLabel,
  vacationLeaseDto,
  vacationModelDto,
  vacationSpec,
  vacationSpecs,
} from './domain/vacation.js';
import { type TaxPayments, type TaxStore, assertNotInDefault, payMyTaxes, totalOf } from './domain/taxes.js';
import { type Auction, type AuctionStore, minBid, placeBid } from './domain/auctions.js';
import { rentsHere } from './domain/chain-sync.js';

const WEI = 10n ** 18n;
/** wei → texto em SCITY com até 6 casas, para a tela. */
const scityText = (wei: bigint) => {
  const micro = (wei * 1_000_000n) / WEI;
  const whole = micro / 1_000_000n;
  const frac = (micro % 1_000_000n).toString().padStart(6, '0').replace(/0+$/, '');
  return frac ? `${whole}.${frac}` : `${whole}`;
};

const codeParam = z.object({ code: z.string().regex(/^[a-z][a-z0-9-]{1,30}$/) });
const lotParams = codeParam.extend({ id: z.coerce.number().int().min(0) });
const districtParams = codeParam.extend({ order: z.coerce.number().int().min(0) });

export async function buildApp(
  config: Config,
  store: WorldStore,
  now: () => Date = () => new Date(),
  payments: LandPayments | null = null,
  land: { wallets: WalletDirectory; signer: QuoteSigner; contract: string; chainId: number } | null = null,
  properties: {
    store: PropertyStore;
    payments: PropertyPayments | null;
    /** PropertyNFT (E2.5): vouchers de mint e de nível do imóvel pronto. */
    onchain?: { wallets: WalletDirectory; signer: PropertyVoucherSigner; contract: string; chainId: number } | null;
    /** Aluguel das casas (E2.5): oferta por dia e o avatar inquilino. */
    rent?: { store: HouseRentStore; payments: HouseRentPayments | null } | null;
    /** Bairro de férias (E2.5): casas mobiliadas para comprar e alugar por dia. */
    vacation?: { store: VacationStore; payments: VacationPayments | null } | null;
  } | null = null,
  taxes: {
    store: TaxStore;
    payments: TaxPayments | null;
    /** Leilão do lote inadimplente (E2.6). */
    auctions?: AuctionStore | null;
  } | null = null,
  buildings: {
    store: BuildingStore;
    builder: BuilderClient | null;
    /** O modelo 3D dos prédios aprovados, para o jogo desenhar. */
    models?: BuildingModelSource | null;
    /** Denúncias dos prédios (E3.12). Sem o store, as rotas respondem 503. */
    reports?: ReportStore | null;
    /** Remoção de prédio com devolução (E3.12). Sem o ledger, fica desligada. */
    removals?: { store: RemovalStore; payments: RefundPayments | null } | null;
    payments: OutorgaPayments | null;
    /** BuildingNFT (E2.11): voucher para levar o prédio aprovado à blockchain. */
    onchain?: { wallets: WalletDirectory; signer: BuildingVoucherSigner; contract: string; chainId: number } | null;
    /** Unidades (E3.11): venda primária, revenda e aluguel em THALER. */
    units?: {
      store: UnitStore;
      payments: UnitPayments | null;
      /** IPTU por unidade e condomínio (unit-fees.ts). */
      fees?: { store: UnitBillStore; payments: UnitBillPayments | null } | null;
    } | null;
  } | null = null,
  /** Preço do SCITY em dólar agora: a cotação do economy (passo 11) ou o SCITY_USD fixo. */
  scityUsd: () => number = () => config.SCITY_USD,
  /** Apreensão do NFT no leilão (ADR-0016). */
  seizures: {
    store: SeizureStore;
    wallets: WalletDirectory | null;
    signers: Partial<Record<SeizureKind, SeizureSigner>>;
    chain?: ChainTokens | null;
    chainId: number;
  } | null = null,
  /** Visitas pelo street view: dono e convidados entram no interior. */
  visits: {
    store: GuestStore;
    /** Carteira → conta, para convidar pela carteira (gateway). */
    owners: { ownerOf(wallet: string): Promise<string | null> } | null;
  } | null = null,
  /** Venda de lançamento com fila e limite por carteira (E4.3). Sem store, fica em memória. */
  sale: SaleStore | null = null,
  /** Projeto paramétrico da casa (ADR-0018). Sem store, fica em memória; sem payments, a obra fica desligada. */
  projects: { store: ProjectStore; payments: ProjectPayments | null } | null = null,
) {
  const sales = sale ?? new MemorySaleStore();
  const projectStore = projects?.store ?? new MemoryProjectStore();
  const models = new BuildingModels(buildings?.models ?? null);
  const app = Fastify({
    ...serverOptions({ service: 'world', nodeEnv: config.NODE_ENV, logLevel: config.LOG_LEVEL }),
  });
  observe(app, { service: 'world', nodeEnv: config.NODE_ENV, metricsToken: config.METRICS_TOKEN });
  // PUT e DELETE também: o padrão do @fastify/cors é só GET, HEAD e POST, e as telas usam os dois.
  await app.register(cors, { origin: config.CORS_ORIGINS, methods: ['GET', 'HEAD', 'POST', 'PUT', 'PATCH', 'DELETE'] });

  app.setErrorHandler((error, request, reply) => {
    if (error instanceof BuildingInvalidError) {
      return reply.status(422).send({
        error: { code: error.code, message: error.message },
        checks: error.validation.checks,
        footprint: error.validation.footprint,
      });
    }
    if (error instanceof ProjectInvalidError) {
      return reply.status(422).send({ error: { code: error.code, message: error.message }, issues: error.issues });
    }
    if (error instanceof AppError) {
      return reply.status(error.status).send({ error: { code: error.code, message: error.message } });
    }
    if (error instanceof z.ZodError) {
      return reply.status(400).send({ error: { code: 'invalid_request', message: 'Requisição inválida.' } });
    }
    const status = (error as { statusCode?: number }).statusCode;
    if (status && status < 500) {
      return reply.status(status).send({ error: { code: 'invalid_request', message: 'Requisição inválida.' } });
    }
    request.log.error(error);
    return reply.status(500).send({ error: { code: 'internal_error', message: 'Erro interno.' } });
  });

  const player = (request: FastifyRequest) =>
    verifyAccessToken(bearerToken(request.headers.authorization), {
      secret: config.JWT_SECRET,
      issuer: config.JWT_ISSUER,
    });
  /** Leitura pública que, com token, também diz quais lotes são seus. */
  const maybePlayer = async (request: FastifyRequest) => (request.headers.authorization ? player(request) : null);

  const cityOr404 = async (code: string) => {
    const c = await store.getCity(code);
    if (!c) throw new AppError('not_found', 'Cidade não encontrada.', 404);
    return c;
  };

  const lotDto = (lot: Lot, me: string | null, open: boolean, zones: Awaited<ReturnType<typeof cityOr404>>['zones']) => {
    const zone = zones.find((z) => z.key === lot.zone)!;
    const { priceUsd, priceWei } = priceOf(lot.areaM2, zone, scityUsd());
    // Reserva vencida aparece como à venda; o dono não é exposto, só "seu".
    const status = lot.status === 'reserved' && (lot.reservedUntil?.getTime() ?? 0) <= now().getTime() ? 'vacant' : lot.status;
    return {
      id: lot.id,
      code: lotCode(lot.city, lot.id),
      district: lot.district,
      district_open: open,
      zone: lot.zone,
      area_m2: Math.round(lot.areaM2),
      status,
      mine: me !== null && lot.ownerAccountId === me,
      price_usd: priceUsd,
      price_scity: scityText(priceWei),
    };
  };

  // Números públicos para o site (E4.5): lotes vendidos e impostos pagos (THALER), com cache de 1 minuto.
  let publicCache: { at: number; body: { lands: number; taxes: number } } | null = null;
  app.get('/v1/public/stats', async () => {
    const t = now().getTime();
    if (!publicCache || t - publicCache.at >= 60_000) {
      const lands = (await store.soldLots()).length;
      const cents = taxes ? await taxes.store.paidTotalCents() : 0n;
      publicCache = { at: t, body: { lands, taxes: Number(cents / 100n) } };
    }
    return publicCache.body;
  });

  app.get('/healthz', async () => ({ status: 'ok' }));

  app.get('/v1/world/cities/:code', async (request) => {
    const { code } = codeParam.parse(request.params);
    const c = await cityOr404(code);
    const districts = await store.districts(code);
    return {
      city: { code: c.code, name: c.name, open_count: c.openCount, release_threshold: c.releaseThreshold, scity_usd: scityUsd() },
      districts: districts.map((d) => ({ order: d.order, open: d.rural || d.order < c.openCount, rural: d.rural, lots: d.lots, for_sale: d.forSale, sold: d.sold })),
    };
  });

  // Situação dos lotes de um bairro. A geometria o mapa já tem nos arquivos estáticos.
  app.get('/v1/world/cities/:code/districts/:order/lots', async (request) => {
    const { code, order } = districtParams.parse(request.params);
    const c = await cityOr404(code);
    const me = await maybePlayer(request);
    const lots = await store.lotsOfDistrict(code, order);
    return { lots: lots.map((l) => lotDto(l, me, isOpen(l, c), c.zones)) };
  });

  // Imóveis de um bairro, para o mapa desenhar as casas (biblioteca de imóveis, imoveis.js): o tipo, o nível e se
  // está pronto ou em obra. Público, sem o dono: quem entra continua decidido pela visita.
  app.get('/v1/world/cities/:code/districts/:order/properties', async (request) => {
    const { code, order } = districtParams.parse(request.params);
    await cityOr404(code);
    const lots = await store.lotsOfDistrict(code, order);
    const list = properties ? await properties.store.propertiesInLots(code, lots.map((l) => l.id)) : [];
    // O projeto vigente de cada casa (ADR-0018): o cliente desenha pelo projeto no lugar do modelo fixo do tipo.
    const active = await projectStore.activeIn(
      code,
      lots.map((l) => l.id),
    );
    const designs = new Map(active.filter((d) => !isModularProject(d)).map((d) => [d.lotId, d]));
    // A casa modular vai só com a versão: a lista de peças é grande, e o jogo lê uma vez por casa (GET .../house).
    const houses = new Map(active.filter(isModularProject).map((d) => [d.lotId, d.version]));
    const approved = buildings ? await buildings.store.approvedIn(code, lots.map((l) => l.id)) : [];
    const t = now();
    return {
      // Os prédios do projeto (fase 2): lote sem casa, desenhado só pelo projeto.
      projects: active.filter((d) => d.propertyId === null).map((d) => ({ lot_id: d.lotId, version: d.version, data: d.data })),
      // Os prédios com alvará. Os de `project` já estão em `projects`; os outros são o modelo do SCC Builder.
      buildings: approved.map((b) => ({
        id: b.id,
        lot_id: b.lotId,
        project: isProjectBuilding(b),
        position: b.position,
        rotation_deg: b.rotationDeg,
        height_m: b.heightM,
        footprint_m2: b.footprintM2,
        floors: b.floors,
        model_sha256: hasModel(b) ? b.modelSha256 : null,
      })),
      properties: list.map((p) => ({
        project: designs.get(p.lotId) ? { version: designs.get(p.lotId)!.version, data: designs.get(p.lotId)!.data } : null,
        house_version: houses.get(p.lotId) ?? null,
        id: p.id,
        lot_id: p.lotId,
        type: p.type,
        label: typeOf(p.type)?.label ?? p.type,
        level: p.level,
        phase: phaseOf(p, t),
        ready_at: p.readyAt.toISOString(),
      })),
    };
  });

  app.get('/v1/world/cities/:code/lots/:id', async (request) => {
    const { code, id } = lotParams.parse(request.params);
    const c = await cityOr404(code);
    const lot = await store.getLot(code, id);
    if (!lot) throw new AppError('not_found', 'Lote não encontrado.', 404);
    // O lote sozinho leva o polígono e as regras da zona: o editor de projetos (SCC Builder) desenha o lote e mostra
    // os limites. A lista de lotes não leva (pesaria muito); o mapa usa o lotes.bin.
    const zone = c.zones.find((z) => z.key === lot.zone);
    return {
      lot: {
        ...lotDto(lot, await maybePlayer(request), isOpen(lot, c), c.zones),
        polygon: lot.polygon,
        rules: zone ? { setback_m: zone.setbackM, max_height_m: zone.maxHeightM, far: zone.far } : null,
      },
    };
  });

  app.get('/v1/world/me/lots', async (request) => {
    const me = await player(request);
    const lots = await store.lotsOf(me);
    const out = [];
    for (const l of lots) {
      const c = await cityOr404(l.city);
      out.push(lotDto(l, me, isOpen(l, c), c.zones));
    }
    return { lots: out };
  });

  app.post('/v1/world/cities/:code/lots/:id/buy', async (request, reply) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    if (!payments) throw new AppError('ledger_unavailable', 'A venda de lotes está desligada.', 503);
    // Lançamento: só com a vez na fila, e com o limite por carteira (conferido dentro da reserva).
    const cap = (await admitPurchase(sales, code, me, now())) ?? undefined;
    const purchase = await buyLot(
      store,
      payments,
      { city: code, lotId: id, accountId: me, scityUsd: scityUsd(), requestId: request.id, cap },
      now,
    );
    const c = await cityOr404(code);
    const lot = (await store.getLot(code, id))!;
    return reply.status(201).send({
      purchase: { id: purchase.id, price_usd: purchase.priceUsd, price_scity: scityText(purchase.priceWei), status: 'paid' },
      lot: lotDto(lot, me, isOpen(lot, c), c.zones),
      city: { open_count: c.openCount },
    });
  });

  // ---------------------------------------------------------------- venda de lançamento (E4.3)

  const saleDto = (s: SaleConfig) => ({
    phase: salePhase(s, now()),
    queue_opens_at: queueOpensAt(s).toISOString(),
    opens_at: s.opensAt.toISOString(),
    ends_at: s.endsAt.toISOString(),
    batch_size: s.batchSize,
    batch_seconds: s.batchSeconds,
    window_seconds: s.windowSeconds,
    max_lots: s.maxLots,
    require_wallet: s.requireWallet,
  });
  const ticketDto = (s: SaleConfig, t: QueueTicket) => {
    const { admitAt, expiresAt } = turnOf(s, t);
    return {
      state: ticketState(s, t, now()),
      position: t.position,
      // Antes da abertura, a posição de quem entrou cedo ainda muda: sai do sorteio na abertura.
      provisional: t.preOpen && now().getTime() < s.opensAt.getTime(),
      admit_at: admitAt.toISOString(),
      expires_at: expiresAt.toISOString(),
    };
  };
  const saleView = async (code: string, me: string | null) => {
    const s = await sales.getSale(code);
    if (!s) return { sale: null };
    if (!me) return { sale: saleDto(s) };
    const t = await sales.latestTicket(code, me);
    const bought = await store.countPurchases(code, me, s.opensAt);
    return { sale: saleDto(s), me: { ticket: t ? ticketDto(s, t) : null, bought } };
  };

  app.get('/v1/world/cities/:code/sale', async (request) => {
    const { code } = codeParam.parse(request.params);
    await cityOr404(code);
    return saleView(code, await maybePlayer(request));
  });

  app.post('/v1/world/cities/:code/sale/queue', async (request, reply) => {
    const me = await player(request);
    const { code } = codeParam.parse(request.params);
    const s = await sales.getSale(code);
    if (!s) throw new AppError('no_sale', 'Esta cidade não tem venda de lançamento: compre direto.', 409);
    // Uma carteira só se liga a uma conta (gateway): com carteira obrigatória, o limite vale por carteira.
    const directory = land?.wallets ?? seizures?.wallets ?? null;
    if (s.requireWallet && directory) {
      const linked = await directory.walletsOf(me, request.id);
      if (linked.length === 0) {
        throw new AppError('wallet_required', 'O lançamento exige uma carteira ligada à conta.', 403);
      }
    }
    await joinQueue(sales, s, me, now());
    return reply.status(201).send(await saleView(code, me));
  });

  const internalOnly = (request: FastifyRequest) => {
    if (!config.INTERNAL_TOKEN) {
      throw new AppError('internal_disabled', 'Rotas internas desligadas: defina INTERNAL_TOKEN.', 503);
    }
    requireServiceToken(request.headers['x-service-token'], config.INTERNAL_TOKEN);
  };
  const saleBody = z.object({
    opens_at: z.iso.datetime({ offset: true }),
    ends_at: z.iso.datetime({ offset: true }),
    pre_queue_seconds: z.number().int().min(0).max(86_400).default(1800),
    batch_size: z.number().int().min(1).max(100_000).default(200),
    batch_seconds: z.number().int().min(1).max(3600).default(60),
    window_seconds: z.number().int().min(60).max(3600).default(600),
    max_lots: z.number().int().min(1).max(324).default(3),
    require_wallet: z.boolean().default(true),
  });

  // Ferramenta da operação: agenda (ou muda) o lançamento de uma cidade.
  app.put('/internal/v1/cities/:code/sale', async (request) => {
    internalOnly(request);
    const { code } = codeParam.parse(request.params);
    await cityOr404(code);
    const b = saleBody.parse(request.body);
    const s: SaleConfig = {
      city: code,
      opensAt: new Date(b.opens_at),
      endsAt: new Date(b.ends_at),
      preQueueSeconds: b.pre_queue_seconds,
      batchSize: b.batch_size,
      batchSeconds: b.batch_seconds,
      windowSeconds: b.window_seconds,
      maxLots: b.max_lots,
      requireWallet: b.require_wallet,
    };
    validateSale(s);
    await sales.setSale(s);
    return { sale: saleDto(s) };
  });

  app.delete('/internal/v1/cities/:code/sale', async (request, reply) => {
    internalOnly(request);
    const { code } = codeParam.parse(request.params);
    await sales.clearSale(code);
    return reply.status(204).send();
  });

  // Cotação assinada para levar o lote (já pago no ledger) ao LandNFT. O jogador
  // chama buyPrimary(quote, signature) com a própria carteira.
  app.post('/v1/world/cities/:code/lots/:id/onchain-quote', async (request) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    const { wallet } = z.object({ wallet: z.string() }).parse(request.body);
    if (!land) throw new AppError('onchain_disabled', 'A posse on-chain dos lotes está desligada.', 503);
    await cityOr404(code);
    await assertNotInDefault(taxes?.store ?? null, code, id, now());
    const { quote, signature, tokenId } = await issueOnchainQuote(
      store,
      land.wallets,
      land.signer,
      { city: code, lotId: id, accountId: me, wallet, cityNftId: config.LAND_CITY_IDS[code], ttlSeconds: config.QUOTE_TTL_SECONDS, requestId: request.id },
      now,
    );
    return {
      contract: land.contract,
      chain_id: land.chainId,
      token_id: tokenId.toString(),
      quote: { ...quote, price: quote.price.toString(), nonce: quote.nonce.toString(), deadline: quote.deadline.toString() },
      signature,
    };
  });

  // ---------------------------------------------------------------- imóveis (E2.5)

  const propertiesOn = () => {
    if (!properties) throw new AppError('properties_disabled', 'Os imóveis estão desligados.', 503);
    return properties;
  };

  const propertyDto = (p: Property) => {
    const t = now();
    const type = typeOf(p.type);
    const phase = phaseOf(p, t);
    const wear = wearAt(p, t);
    const income = accrued(p, t);
    const buildMs = p.readyAt.getTime() - p.createdAt.getTime();
    return {
      id: p.id,
      city: p.city,
      lot_id: p.lotId,
      type: p.type,
      label: type?.label ?? p.type,
      level: p.level,
      phase,
      build_progress: phase === 'building' ? Math.min(1, (t.getTime() - p.createdAt.getTime()) / buildMs) : phase === 'ready' ? 1 : 0,
      ready_at: p.readyAt.toISOString(),
      wear: Math.round(wear * 10) / 10,
      producing: phase === 'ready' && wear >= MIN_WEAR_FOR_INCOME,
      income_cents_per_day: Math.floor((incomePerDay(p) * wear) / 100),
      accrued_cents: income.cents,
      accrual_full: income.capped,
      repair_cost_cents: phase === 'ready' ? repairCostCents(p, t) : 0,
      // Regularização e infraestrutura (doc 03 §3): sem as três, a renda é de 50%.
      use: type?.use ?? null,
      regularized_at: p.regularizedAt?.toISOString() ?? null,
      water_until: p.waterUntil?.toISOString() ?? null,
      power_until: p.powerUntil?.toISOString() ?? null,
      regular: isRegular(p, t),
      income_factor: isRegular(p, t) ? 1 : UNREGULAR_FACTOR,
      regularization_cost_cents: p.regularizedAt ? 0 : regularizationCostCents(p),
      // Troca de tipo: o próximo da família, o custo (a diferença de preço) e se já pode (último nível).
      next_type: (() => {
        const n = nextTypeOf(p.type);
        if (!n || !type) return null;
        return {
          code: n.code,
          label: n.label,
          cost_cents: Math.max(0, n.priceCents - type.priceCents),
          income_cents_per_day: n.levels[0]?.incomeCentsPerDay ?? 0,
          ready: p.level >= type.levels.length,
        };
      })(),
      // No PropertyNFT: a família vai como o tipo da raiz e o nível corrido.
      chain: chainTypeAndLevel(p),
      next_level: (() => {
        const n = nextLevel(p);
        return n ? { level: n.level, cost_cents: n.upgradeCostCents, income_cents_per_day: n.incomeCentsPerDay } : null;
      })(),
    };
  };

  /** O imóvel com os custos de 30 dias de água e energia no lote dele (sobem com a distância ao centro). */
  const propertyOut = async (p: Property) => ({
    ...propertyDto(p),
    // Aluguel da casa (E2.5): a oferta em vigor e até quando está alugada; null quando não é casa.
    rent: properties?.rent && typeOf(p.type)?.use === 'residencial'
      ? houseRentDto(liveOffer(await properties.rent.store.getOffer(p.id), p), await properties.rent.store.activeLeaseOf(p.id, now()), p.ownerAccountId, now())
      : null,
    utility_cost_cents: {
      water: await utilityCostOf(store, p, 'water'),
      power: await utilityCostOf(store, p, 'power'),
    },
  });

  const workRoute = (kind: WorkKind) => async (request: FastifyRequest) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { store: propStore, payments: propPayments } = propertiesOn();
    if (!propPayments) throw new AppError('ledger_unavailable', 'As obras estão desligadas.', 503);
    const target = await propStore.getProperty(id);
    if (target && target.ownerAccountId === me) await assertNotInDefault(taxes?.store ?? null, target.city, target.lotId, now());
    const { work, property, claim } = await startWork(propStore, propPayments, { propertyId: id, accountId: me, kind, requestId: request.id }, now, store);
    return {
      work: { id: work.id, kind: work.kind, cost_cents: work.costCents, to_level: work.toLevel, to_type: work.toType ?? null },
      // Renda acumulada até a obra, fechada e paga antes de o imóvel mudar.
      claim: claim ? { id: claim.id, amount_cents: claim.amountCents, status: claim.status } : null,
      property: await propertyOut(property),
    };
  };

  app.get('/v1/world/property-types', async () => ({
    rules: {
      accrual_cap_days: ACCRUAL_CAP_DAYS,
      wear_per_day: WEAR_PER_DAY,
      min_wear_for_income: MIN_WEAR_FOR_INCOME,
      repair_share_per_point: REPAIR_SHARE_PER_POINT,
      unregular_factor: UNREGULAR_FACTOR,
      regularization_share: REGULARIZATION_SHARE,
      utility_period_days: UTILITY_PERIOD_DAYS,
      utility_max_ahead_days: UTILITY_MAX_AHEAD_DAYS,
      utility_daily_cents: UTILITY_DAILY_CENTS,
      utility_edge_extra: UTILITY_EDGE_EXTRA,
      utilities: UTILITIES,
    },
    types: propertyTypes().map((t) => ({
      code: t.code,
      label: t.label,
      zones: t.zones,
      price_cents: t.priceCents,
      build_minutes: t.buildMinutes,
      levels: t.levels.map((l) => ({ level: l.level, income_cents_per_day: l.incomeCentsPerDay, upgrade_cost_cents: l.upgradeCostCents ?? null })),
      provisional: t.provisional,
      use: t.use,
      // Troca de tipo (T1 → T2 → T3) e disponibilidade: sem os valores no catálogo, o tipo aparece e não constrói.
      upgrades_from: t.upgradesFrom ?? null,
      available: t.available !== false,
      unavailable_reason: t.unavailableReason ?? null,
      buildable: buildable(t),
      venue: t.venue ? { activity: t.venue.activity, fee_cents: t.venue.feeCents } : null,
    })),
  }));

  // Lazer (E3.3): academias e galerias abertas da cidade. O dono não é exposto, só "seu".
  app.get('/v1/world/cities/:code/venues', async (request) => {
    const { code } = codeParam.parse(request.params);
    await cityOr404(code);
    const me = await maybePlayer(request);
    const t = now();
    const list = await propertiesOn().store.propertiesOfTypes(code, VENUE_TYPES(), 200);
    return {
      venues: list.map((p) => {
        const type = typeOf(p.type)!;
        return {
          id: p.id,
          type: p.type,
          label: type.label,
          activity: type.venue!.activity,
          fee_cents: type.venue!.feeCents,
          lot_id: p.lotId,
          lot_code: lotCode(p.city, p.lotId),
          open: venueOpen(p, t),
          phase: phaseOf(p, t),
          mine: me !== null && p.ownerAccountId === me,
        };
      }),
    };
  });

  // Hotéis de jogador (GDD §6 "Hotel"): os da cidade, com nível e quartos. O dono não é exposto, só "seu".
  const hotelDto = (p: Property, t: Date) => {
    const type = typeOf(p.type)!;
    return {
      id: p.id,
      label: type.label,
      level: p.level,
      rooms: hotelRooms(type, p.level),
      lot_id: p.lotId,
      lot_code: lotCode(p.city, p.lotId),
      open: venueOpen(p, t),
    };
  };
  app.get('/v1/world/cities/:code/hotels', async (request) => {
    const { code } = codeParam.parse(request.params);
    await cityOr404(code);
    const me = await maybePlayer(request);
    const t = now();
    const list = await propertiesOn().store.propertiesOfTypes(code, HOTEL_TYPES(), 200);
    return { hotels: list.map((p) => ({ ...hotelDto(p, t), mine: me !== null && p.ownerAccountId === me })) };
  });

  // O game-core lista os hotéis (com o dono, para marcar os da conta e barrar o próprio) e confere um
  // antes de cobrar a diária.
  app.get('/internal/v1/cities/:code/hotels', async (request) => {
    internalOnly(request);
    const { code } = codeParam.parse(request.params);
    const t = now();
    const list = await propertiesOn().store.propertiesOfTypes(code, HOTEL_TYPES(), 200);
    return { hotels: list.map((p) => ({ ...hotelDto(p, t), city: p.city, owner_account_id: p.ownerAccountId })) };
  });
  app.get('/internal/v1/hotels/:id', async (request) => {
    internalOnly(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const p = await propertiesOn().store.getProperty(id);
    if (!p || !typeOf(p.type)?.lodging) throw new AppError('not_found', 'Hotel não encontrado.', 404);
    return { hotel: { ...hotelDto(p, now()), city: p.city, owner_account_id: p.ownerAccountId } };
  });

  // O game-core pergunta o negócio antes de cobrar a entrada: tipo, dono e se está aberto.
  app.get('/internal/v1/venues/:id', async (request) => {
    if (!config.INTERNAL_TOKEN) {
      throw new AppError('internal_disabled', 'Rotas internas desligadas: defina INTERNAL_TOKEN.', 503);
    }
    requireServiceToken(request.headers['x-service-token'], config.INTERNAL_TOKEN);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const p = await propertiesOn().store.getProperty(id);
    const type = p && typeOf(p.type);
    if (!p || !type?.venue) throw new AppError('not_found', 'Negócio não encontrado.', 404);
    return {
      venue: {
        id: p.id,
        city: p.city,
        lot_id: p.lotId,
        type: p.type,
        activity: type.venue.activity,
        fee_cents: type.venue.feeCents,
        owner_account_id: p.ownerAccountId,
        open: venueOpen(p, now()),
      },
    };
  });

  app.post('/v1/world/cities/:code/lots/:id/property', async (request, reply) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    const { type } = z.object({ type: z.string().min(1).max(40) }).parse(request.body);
    const { store: propStore, payments: propPayments } = propertiesOn();
    if (!propPayments) throw new AppError('ledger_unavailable', 'A construção está desligada.', 503);
    await cityOr404(code);
    await assertNotInDefault(taxes?.store ?? null, code, id, now());
    if (buildings && (await buildings.store.buildingOnLot(code, id))) {
      throw new AppError('lot_has_building', 'Este lote já tem um prédio de construtor.', 409);
    }
    const p = await buildProperty(store, propStore, propPayments, { city: code, lotId: id, accountId: me, type, requestId: request.id }, now);
    return reply.status(201).send({ property: propertyDto(p) });
  });

  app.get('/v1/world/me/properties', async (request) => {
    const me = await player(request);
    const list = await propertiesOn().store.propertiesOf(me);
    return { properties: await Promise.all(list.map(propertyOut)) };
  });

  app.post('/v1/world/properties/:id/claim', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { store: propStore, payments: propPayments } = propertiesOn();
    if (!propPayments) throw new AppError('ledger_unavailable', 'A coleta está desligada.', 503);
    // Doc 07 §2.2: o imóvel só rende se o dono dele também for o dono do lote (o lote pode ter sido vendido na blockchain).
    const target = await propStore.getProperty(id);
    if (target && target.ownerAccountId === me && !rentsHere((await store.getLot(target.city, target.lotId))?.ownerAccountId, me)) {
      throw new AppError('lot_not_owned', 'O lote deste imóvel é de outra pessoa: o imóvel só rende para quem também é dono do lote.', 409);
    }
    const { claim, property } = await claimIncome(propStore, propPayments, { propertyId: id, accountId: me, requestId: request.id }, now);
    return { claim: { id: claim.id, amount_cents: claim.amountCents, status: claim.status }, property: propertyDto(property) };
  });

  app.post('/v1/world/properties/:id/repair', workRoute('repair'));
  app.post('/v1/world/properties/:id/upgrade', workRoute('upgrade'));
  // Prefeitura e serviços (doc 03 §3): regularizar uma vez; água e energia por 30 dias.
  app.post('/v1/world/properties/:id/regularize', workRoute('regularize'));
  // Troca de tipo (doc 03 §6.1): T1 → T2 → T3, com o tipo de origem no último nível.
  app.post('/v1/world/properties/:id/retype', workRoute('retype'));
  app.post('/v1/world/properties/:id/water', workRoute('water'));
  app.post('/v1/world/properties/:id/power', workRoute('power'));

  // Moradia própria para o game-core (fator do turno, doc 04 §4): as casas prontas da conta e até quando
  // cada uma fica regular (regularizada, com água e energia).
  app.get('/internal/v1/accounts/:accountId/homes', async (request) => {
    if (!config.INTERNAL_TOKEN) {
      throw new AppError('internal_disabled', 'Rotas internas desligadas: defina INTERNAL_TOKEN.', 503);
    }
    requireServiceToken(request.headers['x-service-token'], config.INTERNAL_TOKEN);
    const { accountId } = z.object({ accountId: z.uuid() }).parse(request.params);
    const t = now();
    // Sem imóveis ligados, só os aluguéis de unidade contam.
    const rents = properties?.rent?.store ?? null;
    const own = (properties ? await properties.store.propertiesOf(accountId) : []).filter(
      (p) => typeOf(p.type)?.use === 'residencial' && phaseOf(p, t) === 'ready',
    );
    // A casa alugada para outro morador não é moradia do dono enquanto o aluguel vale (ele saiu dela).
    const homes: Property[] = [];
    for (const p of own) {
      const l = rents ? await rents.activeLeaseOf(p.id, t) : null;
      if (!l || l.startsAt > t || l.tenantAccountId === accountId) homes.push(p);
    }
    // Casas alugadas (E2.5): moradia regular do avatar inquilino até o fim do aluguel ou até a água ou a
    // energia vencerem, o que vier antes.
    const houseLeases = rents ? await rents.activeLeasesOf(accountId, t) : [];
    const rentedHouses = (
      await Promise.all(
        houseLeases.map(async (l) => {
          const p = await properties!.store.getProperty(l.propertyId);
          if (!p) return null;
          const window = regularWindow(p);
          const until = window && window[1] < l.endsAt ? window[1] : l.endsAt;
          const regular = isRegular(p, t);
          return {
            id: p.id,
            city: p.city,
            lot_id: p.lotId,
            type: p.type,
            label: `${typeOf(p.type)?.label ?? p.type} (alugada, lote ${p.lotId + 1})`,
            regular,
            regular_until: regular ? until.toISOString() : null,
            regularized: !!p.regularizedAt,
            water_until: p.waterUntil?.toISOString() ?? null,
            power_until: p.powerUntil?.toISOString() ?? null,
            avatar_id: l.avatarId,
            lease: true,
          };
        }),
      )
    ).filter((h) => h !== null);
    // Unidades alugadas (E3.11): moradia regular do avatar inquilino enquanto o aluguel vale.
    const leases = buildings?.units ? await buildings.units.store.activeLeasesOf(accountId, t) : [];
    const leased = await Promise.all(
      leases.map(async (l) => {
        const u = await buildings!.units!.store.getUnit(l.unitId);
        return {
          id: l.unitId,
          city: u?.city ?? null,
          lot_id: u?.lotId ?? null,
          type: 'unidade',
          label: u ? unitLabel(u, { lotId: u.lotId }) : 'Apartamento',
          regular: true,
          regular_until: l.endsAt.toISOString(),
          regularized: true,
          water_until: null,
          power_until: null,
          avatar_id: l.avatarId,
          lease: true,
        };
      }),
    );
    // Bairro de férias: a casa alugada vale para o avatar inquilino; a comprada, para o dono enquanto está vazia.
    const vacationStore = properties?.vacation?.store ?? null;
    const vacationHome = (s: VacationSpec, until: Date | null, lease: VacationLease | null) => ({
      id: vacationHomeId(s.city, s.number),
      city: s.city,
      lot_id: null,
      type: 'ferias',
      label: `${vacationLabel(s)} (${lease ? 'férias, alugada' : 'férias'})`,
      regular: true,
      regular_until: until?.toISOString() ?? null,
      regularized: true,
      water_until: null,
      power_until: null,
      ...(lease ? { avatar_id: lease.avatarId, lease: true } : {}),
    });
    const vacationHomes = [];
    if (vacationStore) {
      for (const l of await vacationStore.activeLeasesOf(accountId, t)) {
        const s = vacationSpec(l.city, l.number);
        if (s) vacationHomes.push(vacationHome(s, l.endsAt, l));
      }
      const mine = await vacationStore.housesOf(accountId);
      for (const city of new Set(mine.map((h) => h.city))) {
        const taken = new Set((await vacationStore.leasesIn(city, t)).filter((l) => l.startsAt <= t).map((l) => l.number));
        for (const h of mine) {
          const s = h.city === city && !taken.has(h.number) ? vacationSpec(h.city, h.number) : null;
          if (s) vacationHomes.push(vacationHome(s, null, null));
        }
      }
    }
    return {
      homes: [...leased, ...rentedHouses, ...vacationHomes, ...(await Promise.all(
        homes.map(async (p) => {
          // A casa só vale enquanto o dono também tem o lote (doc 07 §2.2).
          const lot = await store.getLot(p.city, p.lotId);
          const window = regularWindow(p);
          const regular = isRegular(p, t) && lot?.ownerAccountId === p.ownerAccountId;
          return {
            id: p.id,
            city: p.city,
            lot_id: p.lotId,
            type: p.type,
            label: typeOf(p.type)?.label ?? p.type,
            regular,
            regular_until: regular && window ? window[1].toISOString() : null,
            regularized: !!p.regularizedAt,
            water_until: p.waterUntil?.toISOString() ?? null,
            power_until: p.powerUntil?.toISOString() ?? null,
          };
        }),
      ))],
    };
  });

  // PropertyNFT (E2.5): o imóvel pronto vai para a carteira do dono do lote; o nível sobe com outro voucher.
  const propertyChain = () => {
    const onchain = propertiesOn().onchain;
    if (!onchain) throw new AppError('onchain_disabled', 'O PropertyNFT não está configurado.', 503);
    return onchain;
  };

  app.post('/v1/world/properties/:id/onchain-voucher', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { wallet } = z.object({ wallet: z.string() }).parse(request.body);
    const onchain = propertyChain();
    const { voucher, signature, property } = await issuePropertyVoucher(
      propertiesOn().store,
      onchain.wallets,
      onchain.signer,
      { propertyId: id, accountId: me, wallet, cityNftId: (c) => config.LAND_CITY_IDS[c], ttlSeconds: config.QUOTE_TTL_SECONDS, requestId: request.id },
      now,
    );
    await assertNotInDefault(taxes?.store ?? null, property.city, property.lotId, now());
    return {
      contract: onchain.contract,
      chain_id: onchain.chainId,
      token_id: voucher.tokenId.toString(),
      voucher: {
        tokenId: voucher.tokenId.toString(),
        owner: voucher.owner,
        lotId: voucher.lotId.toString(),
        typeCode: voucher.typeCode,
        level: voucher.level,
        deadline: voucher.deadline.toString(),
      },
      signature,
    };
  });

  app.post('/v1/world/properties/:id/level-voucher', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const onchain = propertyChain();
    const { voucher, signature } = await issueLevelVoucher(
      propertiesOn().store,
      onchain.signer,
      { propertyId: id, accountId: me, ttlSeconds: config.QUOTE_TTL_SECONDS },
      now,
    );
    return {
      contract: onchain.contract,
      chain_id: onchain.chainId,
      voucher: { tokenId: voucher.tokenId.toString(), level: voucher.level, deadline: voucher.deadline.toString() },
      signature,
    };
  });

  // ---------------------------------------------------------------- impostos (E2.6)

  const taxesOn = () => {
    if (!taxes) throw new AppError('taxes_disabled', 'Os impostos estão desligados.', 503);
    return taxes;
  };

  app.get('/v1/world/me/taxes', async (request) => {
    const me = await player(request);
    const { store: taxStore } = taxesOn();
    const bills = await taxStore.billsOf(me, 100);
    const t = now();
    const pending = bills.filter((b) => b.status === 'pending');
    // IPTU e condomínio das unidades de prédio que a conta controla (E3.11).
    const fees = buildings?.units?.fees?.store ?? null;
    const unitBills = fees ? await fees.billsOf(me, 100) : [];
    const unitDue = unitBills.filter((b) => b.status === 'pending').reduce((s, b) => s + unitBillTotal(b), 0);
    return {
      due_cents: pending.reduce((s, b) => s + totalOf(b), 0) + unitDue,
      unit_due_cents: unitDue,
      unit_bills: unitBills.map((b) => unitBillDto(b, t)),
      bills: bills.map((b) => ({
        id: b.id,
        city: b.city,
        lot_id: b.lotId,
        kind: b.kind,
        period: b.period,
        amount_cents: b.amountCents,
        fine_cents: b.fineCents,
        total_cents: totalOf(b),
        due_at: b.dueAt.toISOString(),
        status: b.status,
        paid_at: b.paidAt?.toISOString() ?? null,
        overdue_days: b.status === 'pending' ? Math.max(0, Math.floor((t.getTime() - b.dueAt.getTime()) / 86_400_000)) : 0,
      })),
    };
  });

  // Leilão do lote inadimplente (E2.6): lances abertos em THALER; o job fecha e passa o lote.
  const auctionsOn = () => {
    const a = taxes?.auctions;
    if (!a) throw new AppError('auctions_disabled', 'Os leilões estão desligados.', 503);
    return a;
  };

  const auctionDto = async (a: Auction, me: string | null) => {
    const bids = await auctionsOn().bidsOf(a.id);
    const top = bids[0] ?? null;
    return {
      id: a.id,
      city: a.city,
      lot_id: a.lotId,
      status: a.status,
      debt_cents: a.debtCents,
      starts_at: a.startsAt.toISOString(),
      ends_at: a.endsAt.toISOString(),
      bids: bids.length,
      top_bid_cents: top?.amountCents ?? null,
      min_bid_cents: minBid(a, top),
      // Sem expor as contas dos outros jogadores: só se o lance mais alto é seu.
      you_lead: me !== null && top?.accountId === me,
      you_are_seller: me !== null && a.sellerAccountId === me,
      price_cents: a.priceCents,
      you_won: me !== null && a.winnerAccountId === me,
    };
  };

  app.get('/v1/world/auctions', async (request) => {
    const me = await maybePlayer(request);
    const list = await auctionsOn().listOpen(100);
    return { auctions: await Promise.all(list.map((a) => auctionDto(a, me))) };
  });

  app.get('/v1/world/auctions/:id', async (request) => {
    const me = await maybePlayer(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const a = await auctionsOn().getAuction(id);
    if (!a) throw new AppError('not_found', 'Leilão não encontrado.', 404);
    return { auction: await auctionDto(a, me) };
  });

  app.post('/v1/world/auctions/:id/bids', async (request, reply) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { amount_cents } = z.object({ amount_cents: z.number().int().positive().max(1e12) }).parse(request.body);
    const { auction } = await placeBid(auctionsOn(), store, { auctionId: id, accountId: me, amountCents: amount_cents }, now());
    return reply.status(201).send({ auction: await auctionDto(auction, me) });
  });

  app.post('/v1/world/me/taxes/pay', async (request) => {
    const me = await player(request);
    const { store: taxStore, payments: taxPayments } = taxesOn();
    if (!taxPayments) throw new AppError('ledger_unavailable', 'O pagamento de impostos está desligado.', 503);
    const lots = await payMyTaxes(taxStore, taxPayments, me, now(), request.id);
    // E as contas das unidades (IPTU e condomínio), no mesmo botão.
    const fees = buildings?.units?.fees;
    if (!fees?.payments) return lots;
    const units = await payMyUnitFees(fees.store, fees.payments, me, now(), request.id);
    return { paid: lots.paid + units.paid, unpaid: lots.unpaid + units.unpaid, units };
  });

  // ---------------------------------------------------------------- prédios de construtores (E2.10)

  const buildingsOn = () => {
    if (!buildings) throw new AppError('buildings_disabled', 'Os prédios de construtores estão desligados.', 503);
    return buildings;
  };

  const buildingDto = (b: Building) => ({
    id: b.id,
    city: b.city,
    lot_id: b.lotId,
    status: b.status,
    model: { job_id: b.jobId, model_id: b.modelId, version: b.modelVersion },
    placement: { position: b.position, rotation_deg: b.rotationDeg },
    height_m: b.heightM,
    footprint_m2: b.footprintM2,
    floors: b.floors,
    gfa_m2: b.gfaM2,
    outorga_scity: scityText(b.outorgaWei),
    checks: b.checks,
    artifacts: b.artifacts,
    model_sha256: b.modelSha256,
    review_note: b.reviewNote,
    created_at: b.createdAt.toISOString(),
    reviewed_at: b.reviewedAt?.toISOString() ?? null,
    model_hidden_at: b.modelHiddenAt?.toISOString() ?? null,
    model_hidden_note: b.modelHiddenNote ?? null,
  });

  const buildingBody = z.object({
    job_id: z.string().min(1).max(64),
    rotation_deg: z.number().min(-360).max(360).default(0),
    units: z.enum(['m', 'cm', 'mm', 'in', 'ft']).default('m'),
    position: z.tuple([z.number(), z.number()]).optional(),
  });

  // Envia o modelo do SCC Builder para o lote: o world manda o polígono e as regras.
  app.post('/v1/world/cities/:code/lots/:id/building', async (request, reply) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    const body = buildingBody.parse(request.body);
    const { store: bStore, builder, payments: outorga } = buildingsOn();
    if (!builder || !outorga) throw new AppError('builder_unavailable', 'O SCC Builder ou o ledger não estão configurados.', 503);
    const c = await cityOr404(code);
    await assertNotInDefault(taxes?.store ?? null, code, id, now());
    const b = await submitBuilding(
      store,
      properties?.store ?? null,
      bStore,
      builder,
      outorga,
      {
        city: c,
        lotId: id,
        accountId: me,
        authorization: request.headers.authorization!,
        jobId: body.job_id,
        rotationDeg: body.rotation_deg,
        units: body.units,
        ...(body.position ? { position: body.position } : {}),
        requestId: request.id,
      },
      now,
    );
    return reply.status(201).send({ building: buildingDto(b) });
  });

  app.get('/v1/world/me/buildings', async (request) => {
    const me = await player(request);
    return { buildings: (await buildingsOn().store.buildingsOf(me)).map(buildingDto) };
  });

  // Público: só o prédio com alvará aparece para os outros jogadores (o mapa desenha).
  app.get('/v1/world/cities/:code/lots/:id/building', async (request) => {
    const { code, id } = lotParams.parse(request.params);
    const b = await buildingsOn().store.buildingOnLot(code, id);
    if (!b || b.status !== 'approved') throw new AppError('not_found', 'Este lote não tem prédio aprovado.', 404);
    return { building: buildingDto(b) };
  });

  // Público: o GLB do prédio com alvará, para o jogo desenhar. O hash do arquivo é o ETag: ele nunca muda no mesmo prédio.
  app.get('/v1/world/buildings/:id/model', async (request, reply) => {
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const b = await models.approved(buildingsOn().store, id);
    const etag = `"${b.modelSha256}"`;
    reply.header('etag', etag).header('cache-control', 'public, max-age=86400').header('x-content-type-options', 'nosniff');
    if (request.headers['if-none-match'] === etag) return reply.status(304).send();
    let data: Buffer;
    try {
      data = await models.read(b, request.id);
    } catch (error) {
      // O erro não pode ficar no cache como se fosse o modelo.
      reply.removeHeader('etag').header('cache-control', 'no-store');
      throw error;
    }
    return reply.type('model/gltf-binary').send(data);
  });

  // ---------------------------------------------------------------- projeto paramétrico (ADR-0018, fase 0)

  // O SCC Kit vigente: peças, materiais, módulo e preços (premissas). O cliente desenha pelos ids; o world cobra.
  // Fase 2: `zone_presets` diz o projeto pronto do lote sem casa nas zonas mista e comercial (o prédio do projeto).
  app.get('/v1/world/building-kit', async () => ({
    kit: kitDto(CURRENT_KIT),
    presets: PROJECT_PRESETS,
    zone_presets: ZONE_PRESETS,
    reform_fee_cents: REFORM_FEE_CENTS,
    outorga_scity_per_m2: OUTORGA_CENTI_SCITY_PER_M2 / 100,
  }));

  // O prédio do projeto (fase 2) usa o mesmo `Building` dos prédios GLB: unidades e BuildingNFT.
  const projectBuildings = (): ProjectBuildings | null =>
    buildings
      ? {
          store: buildings.store,
          unitCount: async (id) => (buildings.units ? (await buildings.units.store.unitsOfBuilding(id)).length : 0),
        }
      : null;

  // Orçamento do projeto no lote do jogador: medidas, checagens do lote e preço. Não grava nem cobra nada.
  app.post('/v1/world/cities/:code/lots/:id/project/quote', async (request) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    const c = await cityOr404(code);
    return quoteDto(
      await quoteProject(store, { city: c, lotId: id, accountId: me, body: request.body }, (city, lot) => projectStore.outorgaCreditM2(city, lot)),
    );
  });

  // Rascunho do projeto (fase 1): só o dono vê e grava. Segue o kit, mas pode ainda não caber no lote. Não cobra.
  app.get('/v1/world/cities/:code/lots/:id/project/draft', async (request) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    await cityOr404(code);
    const lot = await store.getLot(code, id);
    if (!lot || lot.status !== 'sold' || lot.ownerAccountId !== me) throw new AppError('not_lot_owner', 'Só o dono do lote vê o rascunho.', 403);
    const draft = await projectStore.getDraft(code, id);
    if (!draft) throw new AppError('not_found', 'Este lote não tem rascunho.', 404);
    return { draft: lotProjectDto(draft) };
  });

  app.put('/v1/world/cities/:code/lots/:id/project/draft', async (request) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    const c = await cityOr404(code);
    const { draft, quote } = await saveDraft(store, propertiesOn().store, projectStore, { city: c, lotId: id, accountId: me, body: request.body }, now);
    return { draft: lotProjectDto(draft), quote: quoteDto(quote) };
  });

  // Obra: o projeto que passa no lote vira a aparência da casa pronta, cobrando a diferença e a taxa em THALER.
  app.post('/v1/world/cities/:code/lots/:id/project/build', async (request, reply) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    if (!projects?.payments) throw new AppError('ledger_unavailable', 'A obra do projeto está desligada.', 503);
    const c = await cityOr404(code);
    await assertNotInDefault(taxes?.store ?? null, code, id, now());
    const { project, quote } = await buildProject(
      store,
      propertiesOn().store,
      projectStore,
      projects.payments,
      { city: c, lotId: id, accountId: me, body: request.body, requestId: request.id },
      now,
      projectBuildings(),
    );
    const b = project.propertyId === null && buildings ? await buildings.store.buildingOnLot(code, id) : null;
    return reply.status(201).send({ project: lotProjectDto(project), quote: quoteDto(quote), building_id: b?.id ?? null });
  });

  // Público: a galeria (ADR-0018, fase 4), os projetos vigentes da cidade, do mais recente, para copiar no editor.
  // Mostra o que a rua já mostra: sem a conta do dono nem o que ele pagou. `before` é o activated_at do último.
  app.get('/v1/world/cities/:code/projects', async (request) => {
    const { code } = codeParam.parse(request.params);
    const q = z
      .object({ limit: z.coerce.number().int().min(1).max(50).default(24), before: z.iso.datetime().optional() })
      .parse(request.query);
    const list = await projectStore.listActive(code, q.limit, q.before ? new Date(q.before) : undefined, MODULAR_KIT);
    return {
      projects: list.map(galleryDto),
      next_before: list.length === q.limit ? (list.at(-1)!.activatedAt?.toISOString() ?? null) : null,
    };
  });

  // Público: o projeto vigente do lote, para o mapa desenhar.
  app.get('/v1/world/cities/:code/lots/:id/project', async (request) => {
    const { code, id } = lotParams.parse(request.params);
    const p = await projectStore.activeOf(code, id);
    if (!p || isModularProject(p)) throw new AppError('not_found', 'Este lote não tem projeto.', 404);
    return { project: lotProjectDto(p) };
  });

  // ---------------------------------------------------------------- casa modular (SCC Builder, modo Casa)

  const houseDeps = () => ({ lots: store, properties: propertiesOn().store, buildings: buildings?.store ?? null, projects: projectStore });

  // Público: o terreno (as divisas, os recuos e o lado da rua). Com token, diz se o lote é seu e traz a casa dele.
  app.get('/v1/world/cities/:code/lots/:id/house/site', async (request) => {
    const { code, id } = lotParams.parse(request.params);
    return houseSite(houseDeps(), { city: await cityOr404(code), lotId: id, accountId: await maybePlayer(request) });
  });

  // Público: a casa modular do lote, para o jogo desenhar.
  app.get('/v1/world/cities/:code/lots/:id/house', async (request) => {
    const { code, id } = lotParams.parse(request.params);
    const p = await projectStore.activeOf(code, id);
    if (!p || !isModularProject(p)) throw new AppError('not_found', 'Este lote não tem casa modular.', 404);
    return { house: houseDto(p) };
  });

  // Orçamento: o valor das peças e as checagens no lote. Não grava nem cobra nada.
  app.post('/v1/world/cities/:code/lots/:id/house/quote', async (request) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    return quoteHouse(houseDeps(), { city: await cityOr404(code), lotId: id, accountId: me, body: request.body });
  });

  // Compra (ou reforma): cobra em THALER e põe a casa no lote.
  app.post('/v1/world/cities/:code/lots/:id/house/buy', async (request, reply) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    if (!projects?.payments) throw new AppError('ledger_unavailable', 'A compra da casa está desligada.', 503);
    const c = await cityOr404(code);
    await assertNotInDefault(taxes?.store ?? null, code, id, now());
    const out = await buyHouse(houseDeps(), projects.payments, { city: c, lotId: id, accountId: me, body: request.body, requestId: request.id }, now);
    return reply.status(201).send(out);
  });

  // ---------------------------------------------------------------- unidades (E3.11, doc 13 §4)

  const unitsOn = () => {
    const u = buildingsOn().units;
    if (!u) throw new AppError('units_disabled', 'As unidades estão desligadas.', 503);
    return u;
  };
  const unitPaymentsOn = () => {
    const p = unitsOn().payments;
    if (!p) throw new AppError('ledger_unavailable', 'A venda de unidades está desligada: o ledger não está ligado.', 503);
    return p;
  };
  const unitOut = async (u: Awaited<ReturnType<UnitStore['getUnit']>>, me: string | null) =>
    unitDto(u!, me, await unitsOn().store.activeLeaseOfUnit(u!.id, now()), now());

  // O construtor gera as unidades do prédio aprovado: {units_per_floor, ground_commercial, price_cents_per_m2}.
  app.post('/v1/world/buildings/:id/units', async (request, reply) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z
      .object({ units_per_floor: z.number().int(), ground_commercial: z.boolean().default(false), price_cents_per_m2: z.number().int() })
      .parse(request.body);
    const units = await generateUnits(
      buildingsOn().store,
      unitsOn().store,
      { buildingId: id, accountId: me, unitsPerFloor: body.units_per_floor, groundCommercial: body.ground_commercial, priceCentsPerM2: body.price_cents_per_m2 },
      now(),
    );
    return reply.status(201).send({ units: units.map((u) => unitDto(u, me, null, now())) });
  });

  // Público: as unidades do prédio, com preço, aluguel e se estão ocupadas.
  app.get('/v1/world/buildings/:id/units', async (request) => {
    const me = await maybePlayer(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const list = await unitsOn().store.unitsOfBuilding(id);
    return { units: await Promise.all(list.map((u) => unitOut(u, me))) };
  });

  // ---------------------------------------------------------------- aluguel das casas (E2.5)

  const rentOn = () => {
    const r = propertiesOn().rent;
    if (!r) throw new AppError('rent_disabled', 'O aluguel das casas está desligado.', 503);
    return r;
  };

  app.get('/v1/world/house-rent/rules', async () => ({
    fee_bps: 1000,
    max_days: MAX_HOUSE_LEASE_DAYS,
    max_cents_per_day: MAX_HOUSE_RENT_CENTS_PER_DAY,
    provisional: ['taxa de 10% da Prefeitura', 'de 1 a 500 THALER por dia', 'até 30 dias pagos adiantado'],
  }));

  // O dono põe (ou, com null, tira) o preço do aluguel por dia da casa pronta.
  app.put('/v1/world/properties/:id/rent', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { cents_per_day } = z.object({ cents_per_day: z.number().int().nullable() }).parse(request.body);
    await offerHouse(propertiesOn().store, rentOn().store, { propertyId: id, accountId: me, centsPerDay: cents_per_day }, now());
    return { property: await propertyOut((await propertiesOn().store.getProperty(id))!) };
  });

  // Casas para alugar na cidade, as mais baratas primeiro (sem as já alugadas para outro morador).
  app.get('/v1/world/cities/:code/houses/for-rent', async (request) => {
    const { code } = codeParam.parse(request.params);
    const me = await maybePlayer(request);
    const r = rentOn().store;
    const t = now();
    const out = [];
    for (const o of await r.offersIn(code, 100)) {
      const p = await propertiesOn().store.getProperty(o.propertyId);
      if (!p || !liveOffer(o, p) || !rentableHouse(p, t)) continue;
      const lease = await r.activeLeaseOf(p.id, t);
      const rent = houseRentDto(o, lease, me, t);
      if (rent.rented_until && !rent.rented_by_me) continue;
      out.push({
        property_id: p.id,
        city: p.city,
        lot_id: p.lotId,
        type: p.type,
        label: typeOf(p.type)?.label ?? p.type,
        level: p.level,
        regular: isRegular(p, t),
        mine: me !== null && p.ownerAccountId === me,
        ...rent,
      });
    }
    return { houses: out };
  });

  // Aluguel para morar: {avatar_id, days}. 90% ao dono, 10% de taxa da Prefeitura.
  app.post('/v1/world/properties/:id/lease', async (request, reply) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z.object({ avatar_id: z.uuid(), days: z.number().int() }).parse(request.body);
    const r = rentOn();
    if (!r.payments) throw new AppError('ledger_unavailable', 'O aluguel está desligado.', 503);
    const lease = await leaseHouse(
      propertiesOn().store,
      r.store,
      r.payments,
      { propertyId: id, accountId: me, avatarId: body.avatar_id, days: body.days, requestId: request.id },
      now(),
      async (city, lotId) => (await store.getLot(city, lotId))?.ownerAccountId ?? null,
    );
    return reply.status(201).send({ lease: houseLeaseDto(lease) });
  });

  // As casas que a conta aluga para morar.
  app.get('/v1/world/me/houses/rented', async (request) => {
    const me = await player(request);
    const t = now();
    const leases = await rentOn().store.activeLeasesOf(me, t);
    const out = [];
    for (const l of leases) {
      const p = await propertiesOn().store.getProperty(l.propertyId);
      if (p) out.push({ ...houseLeaseDto(l), city: p.city, lot_id: p.lotId, label: typeOf(p.type)?.label ?? p.type, regular: isRegular(p, t) });
    }
    return { leases: out };
  });

  // ---------------------------------------------------------------- bairro de férias (E2.5)

  const vacationOn = () => {
    const v = propertiesOn().vacation;
    if (!v) throw new AppError('vacation_disabled', 'O bairro de férias está desligado.', 503);
    return v;
  };
  const vacationPay = () => {
    const v = vacationOn();
    if (!v.payments) throw new AppError('ledger_unavailable', 'As casas de férias estão sem o ledger.', 503);
    return { store: v.store, payments: v.payments };
  };
  const vacationParams = codeParam.extend({ number: z.coerce.number().int().min(1).max(1000) });
  const vacationCard = async (s: VacationSpec, me: string) =>
    vacationHouseDto(
      s,
      await vacationOn().store.getHouse(s.city, s.number),
      (await vacationOn().store.leasesIn(s.city, now())).filter((l) => l.number === s.number),
      me,
      now(),
    );

  // Os cards do bairro: os modelos, as casas (à venda, para alugar, suas) e as regras. Cidade sem bairro: lista vazia.
  app.get('/v1/world/cities/:code/vacation', async (request) => {
    const { code } = codeParam.parse(request.params);
    const me = await maybePlayer(request);
    const s = vacationOn().store;
    const t = now();
    const [owned, leases] = await Promise.all([s.housesIn(code), s.leasesIn(code, t)]);
    return {
      name: Object.hasOwn(VACATION_HOUSES, code) ? VACATION_HOUSES[code]!.name : null,
      models: VACATION_MODELS.map(vacationModelDto),
      houses: vacationSpecs(code).map((spec) =>
        vacationHouseDto(spec, owned.find((h) => h.number === spec.number) ?? null, leases.filter((l) => l.number === spec.number), me, t),
      ),
      rules: {
        fee_bps: Number(VACATION_FEE_BPS),
        max_houses: MAX_VACATION_HOUSES,
        max_days: MAX_VACATION_LEASE_DAYS,
        min_cents_per_day: MIN_VACATION_CENTS_PER_DAY,
        max_cents_per_day: MAX_VACATION_CENTS_PER_DAY,
        provisional: ['valores das casas', 'referência de 0,3% do valor por dia', 'até 3 casas por conta', 'taxa de 10%', 'sem IPTU'],
      },
    };
  });

  // Compra a casa da Prefeitura, em THALER.
  app.post('/v1/world/cities/:code/vacation/:number/buy', async (request, reply) => {
    const me = await player(request);
    const { code, number } = vacationParams.parse(request.params);
    const { store: s, payments: p } = vacationPay();
    await buyVacationHouse(s, p, { city: code, number, accountId: me, requestId: request.id }, now());
    return reply.status(201).send({ house: await vacationCard(vacationSpec(code, number)!, me) });
  });

  // O dono põe (ou, com null, tira) o preço do aluguel por dia.
  app.put('/v1/world/cities/:code/vacation/:number/rent', async (request) => {
    const me = await player(request);
    const { code, number } = vacationParams.parse(request.params);
    const { cents_per_day } = z.object({ cents_per_day: z.number().int().nullable() }).parse(request.body);
    await setVacationRent(vacationOn().store, { city: code, number, accountId: me, centsPerDay: cents_per_day });
    return { house: await vacationCard(vacationSpec(code, number)!, me) };
  });

  // Aluga para um avatar: {avatar_id, days, max_cents_per_day?} (o preço que o jogador viu no card).
  app.post('/v1/world/cities/:code/vacation/:number/lease', async (request, reply) => {
    const me = await player(request);
    const { code, number } = vacationParams.parse(request.params);
    const body = z
      .object({ avatar_id: z.uuid(), days: z.number().int(), max_cents_per_day: z.number().int().positive().optional() })
      .parse(request.body);
    const { store: s, payments: p } = vacationPay();
    const lease = await leaseVacationHouse(
      s,
      p,
      { city: code, number, accountId: me, avatarId: body.avatar_id, days: body.days, maxCentsPerDay: body.max_cents_per_day, requestId: request.id },
      now(),
    );
    return reply.status(201).send({ lease: vacationLeaseDto(lease), house: await vacationCard(vacationSpec(code, number)!, me) });
  });

  // O que as casas da conta já renderam, e os aluguéis em curso dela.
  app.get('/v1/world/me/vacation', async (request) => {
    const me = await player(request);
    const s = vacationOn().store;
    const [houses, income, leases] = await Promise.all([s.housesOf(me), s.incomeOf(me), s.activeLeasesOf(me, now())]);
    return {
      houses: houses.map((h) => {
        const r = income.find((i) => i.city === h.city && i.number === h.number);
        return { city: h.city, number: h.number, price_cents: h.priceCents, earned_cents: r?.ownerCents ?? 0, rented_days: r?.days ?? 0 };
      }),
      earned_cents: income.reduce((sum, i) => sum + i.ownerCents, 0),
      leases: leases.map(vacationLeaseDto),
    };
  });

  // Unidades residenciais para alugar na cidade, as mais baratas primeiro.
  app.get('/v1/world/cities/:code/units/for-rent', async (request) => {
    const { code } = codeParam.parse(request.params);
    const me = await maybePlayer(request);
    const list = await unitsOn().store.unitsForRent(code, 100);
    const out = await Promise.all(list.map((u) => unitOut(u, me)));
    return { units: out.filter((u) => !u.rented_until || u.rented_by_me) };
  });

  // Prédios da cidade com unidades à venda, os mais baratos primeiro (as unidades de cada um: /buildings/:id/units).
  app.get('/v1/world/cities/:code/units/for-sale', async (request) => {
    const { code } = codeParam.parse(request.params);
    const me = await maybePlayer(request);
    return { buildings: (await unitsOn().store.buildingsWithUnitsForSale(code, 100)).map((b) => unitBuildingDto(b, me)) };
  });

  // As unidades da conta (como dona ou construtora) e as que ela aluga.
  app.get('/v1/world/me/units', async (request) => {
    const me = await player(request);
    const s = unitsOn().store;
    const owned = await s.unitsOwnedBy(me);
    const leases = await s.activeLeasesOf(me, now());
    const rented = (await Promise.all(leases.map((l) => s.getUnit(l.unitId)))).filter((u) => u !== null);
    return {
      owned: await Promise.all(owned.map((u) => unitOut(u, me))),
      rented: await Promise.all(
        rented.map(async (u) => ({ ...(await unitOut(u, me)), avatar_id: leases.find((l) => l.unitId === u!.id)?.avatarId ?? null })),
      ),
    };
  });

  // O dono (ou o construtor, antes da 1ª venda) põe ou tira o preço de venda e o de aluguel (null tira).
  app.put('/v1/world/units/:id/offer', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z
      .object({ price_cents: z.number().int().nullable().optional(), rent_cents_per_day: z.number().int().nullable().optional() })
      .parse(request.body);
    // Com IPTU ou condomínio vencido há mais de 90 dias, a unidade não vai à venda nem para alugar (tirar pode).
    if ((body.price_cents ?? null) !== null || (body.rent_cents_per_day ?? null) !== null) {
      await assertUnitNotInDefault(unitsOn().fees?.store ?? null, id, now());
    }
    const u = await setUnitOffer(unitsOn().store, { unitId: id, accountId: me, priceCents: body.price_cents, rentCentsPerDay: body.rent_cents_per_day });
    return { unit: await unitOut(u, me) };
  });

  // Compra: venda primária (95% ao construtor, 5% de taxa) ou revenda (2% de royalty ao construtor).
  app.post('/v1/world/units/:id/buy', async (request, reply) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    await assertUnitNotInDefault(unitsOn().fees?.store ?? null, id, now());
    const { sale, unit } = await buyUnit(unitsOn().store, unitPaymentsOn(), { unitId: id, accountId: me, requestId: request.id }, now());
    return reply.status(201).send({
      sale: { id: sale.id, primary: sale.primary, price_cents: sale.priceCents, status: sale.status },
      unit: await unitOut(unit, me),
    });
  });

  // Aluguel para morar: {avatar_id, days}. 90% ao dono, 10% de taxa da Prefeitura.
  app.post('/v1/world/units/:id/lease', async (request, reply) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z.object({ avatar_id: z.uuid(), days: z.number().int() }).parse(request.body);
    await assertUnitNotInDefault(unitsOn().fees?.store ?? null, id, now());
    const lease = await leaseUnit(
      unitsOn().store,
      unitPaymentsOn(),
      { unitId: id, accountId: me, avatarId: body.avatar_id, days: body.days, requestId: request.id },
      now(),
    );
    const u = (await unitsOn().store.getUnit(id))!;
    return reply.status(201).send({
      lease: { id: lease.id, avatar_id: lease.avatarId, days: lease.days, amount_cents: lease.centsPerDay * lease.days, starts_at: lease.startsAt.toISOString(), ends_at: lease.endsAt.toISOString() },
      unit: await unitOut(u, me),
      owner_is_me: controllerOf(u) === me,
    });
  });

  // Voucher do BuildingNFT (E2.11): o prédio aprovado vai para a blockchain pela carteira do construtor.
  app.post('/v1/world/buildings/:id/onchain-voucher', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { wallet } = z.object({ wallet: z.string() }).parse(request.body);
    const onchain = buildingsOn().onchain;
    if (!onchain) throw new AppError('onchain_disabled', 'O BuildingNFT não está configurado.', 503);
    const { voucher, signature, building: b } = await issueBuildingVoucher(
      buildingsOn().store,
      onchain.wallets,
      onchain.signer,
      { buildingId: id, accountId: me, wallet, cityNftId: (c) => config.LAND_CITY_IDS[c], ttlSeconds: config.QUOTE_TTL_SECONDS, requestId: request.id },
      now,
    );
    await assertNotInDefault(taxes?.store ?? null, b.city, b.lotId, now());
    return {
      contract: onchain.contract,
      chain_id: onchain.chainId,
      voucher: {
        lotId: voucher.lotId.toString(),
        developer: voucher.developer,
        modelHash: voucher.modelHash,
        floors: voucher.floors,
        nonce: voucher.nonce.toString(),
        deadline: voucher.deadline.toString(),
      },
      signature,
    };
  });

  // Alvará (moderação de conteúdo, doc 13 §4 passo 4): ferramenta interna da Prefeitura.
  app.post('/internal/v1/buildings/:id/review', async (request) => {
    if (!config.INTERNAL_TOKEN) {
      throw new AppError('internal_disabled', 'Rotas internas desligadas: defina INTERNAL_TOKEN.', 503);
    }
    requireServiceToken(request.headers['x-service-token'], config.INTERNAL_TOKEN);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z.object({ approve: z.boolean(), note: z.string().max(500).optional() }).parse(request.body);
    const b = await reviewBuilding(buildingsOn().store, id, body.approve, body.note ?? null, now());
    return { building: buildingDto(b) };
  });

  // ---------------------------------------------------------------- denúncias (E3.12)

  const reportsOn = () => {
    const { store: b, reports } = buildingsOn();
    if (!reports) throw new AppError('reports_disabled', 'As denúncias estão desligadas.', 503);
    return { buildings: b, reports };
  };
  const internal = (request: FastifyRequest) => {
    if (!config.INTERNAL_TOKEN) throw new AppError('internal_disabled', 'Rotas internas desligadas: defina INTERNAL_TOKEN.', 503);
    requireServiceToken(request.headers['x-service-token'], config.INTERNAL_TOKEN);
  };

  // O jogador pode denunciar este prédio? {state: can_report | already_reported | own_building | nothing_to_report}
  app.get('/v1/world/buildings/:id/report', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { buildings: b, reports } = reportsOn();
    return { state: await reportState(b, reports, id, me) };
  });

  // Denuncia o prédio: {reason: offensive | trademark | copied | other, details?}.
  app.post('/v1/world/buildings/:id/report', async (request, reply) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z.object({ reason: z.enum(REPORT_REASONS), details: z.string().max(MAX_REPORT_TEXT).optional() }).parse(request.body);
    const { buildings: b, reports } = reportsOn();
    const r = await reportBuilding(b, reports, { buildingId: id, accountId: me, reason: body.reason, ...(body.details ? { details: body.details } : {}) }, now());
    return reply.status(201).send({ report: { id: r.id, building_id: r.buildingId, reason: r.reason, created_at: r.createdAt.toISOString() } });
  });

  const moderationDto = (b: Building) => ({
    id: b.id,
    city: b.city,
    lot_id: b.lotId,
    lot_code: lotCode(b.city, b.lotId),
    floors: b.floors,
    height_m: b.heightM,
    has_model: hasModel(b),
    model_hidden_at: b.modelHiddenAt?.toISOString() ?? null,
    model_hidden_note: b.modelHiddenNote ?? null,
  });
  // Sem a conta de quem denunciou: o moderador decide pelo prédio.
  const reportDto = (r: BuildingReport) => ({ id: r.id, reason: r.reason, details: r.details, created_at: r.createdAt.toISOString() });

  // A fila da Prefeitura e os modelos escondidos. `at` volta na decisão, para não fechar o que chegou depois.
  app.get('/internal/v1/reports', async (request) => {
    internal(request);
    const { buildings: b, reports } = reportsOn();
    const at = now();
    const queue = await reportQueue(b, reports);
    return {
      at: at.toISOString(),
      queue: queue.map((q) => ({ building: moderationDto(q.building), reports: q.reports.map(reportDto) })),
      hidden: (await b.hiddenModels(200)).map(moderationDto),
    };
  });

  app.post('/internal/v1/buildings/:id/moderation', async (request) => {
    internal(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z
      .object({
        action: z.enum(['dismiss', 'hide_model', 'restore_model']),
        note: z.string().max(500).optional(),
        seen_until: z.iso.datetime().optional(),
      })
      .parse(request.body);
    const { buildings: b, reports } = reportsOn();
    const r = await moderateBuilding(
      b,
      reports,
      { buildingId: id, action: body.action, note: body.note ?? null, ...(body.seen_until ? { seenUntil: new Date(body.seen_until) } : {}) },
      now(),
    );
    return { building: moderationDto(r.building), resolved: r.resolved };
  });

  // ---------------------------------------------------------------- remoção com devolução (E3.12)

  const removalsOn = () => {
    const r = buildingsOn().removals;
    if (!r?.payments) throw new AppError('removals_disabled', 'A remoção de prédios está desligada: o ledger não está ligado.', 503);
    return { store: r.store, payments: r.payments };
  };
  const money = (r: Pick<BuildingRefund, 'currency' | 'amount'>) =>
    r.currency === 'SCITY' ? { amount_scity: scityText(r.amount), amount_cents: null } : { amount_scity: null, amount_cents: Number(r.amount) };
  // Sem a conta de quem recebe: o moderador vê a unidade e o valor.
  const refundDto = (r: BuildingRefund, unit: Unit | null) => ({
    kind: r.kind,
    unit: unit ? unitCode(unit) : null,
    ...money(r),
    status: r.status,
    paid_at: r.paidAt?.toISOString() ?? null,
  });

  // Simulação: quem recebe, quanto e de onde sai. O quote_id volta na remoção.
  app.get('/internal/v1/buildings/:id/removal', async (request) => {
    internal(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { store: s, payments: p } = removalsOn();
    const q = await quoteRemoval(s, p, id, now());
    const units = new Map(q.units.map((u) => [u.id, u]));
    return {
      quote_id: q.quoteId,
      building: moderationDto(q.building),
      units: q.units.length,
      busy: q.pending > 0,
      refunds: q.refunds.map((r) => refundDto(r, units.get(r.unitId ?? '') ?? null)),
      funding: q.funding && {
        from_builder_cents: Number(q.funding.fromBuilder),
        from_treasury_cents: Number(q.funding.fromTreasury),
        treasury_cents: Number(q.funding.treasury),
      },
    };
  });

  // Remove de vez: {note, quote_id}. O que não puder ser pago agora fica pendente e o job tenta de novo.
  app.post('/internal/v1/buildings/:id/removal', async (request) => {
    internal(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const body = z.object({ note: z.string().trim().min(3).max(500), quote_id: z.string().regex(/^[0-9a-f]{32}$/) }).parse(request.body);
    const { store: s, payments: p } = removalsOn();
    const r = await removeBuilding(s, p, { buildingId: id, note: body.note, quoteId: body.quote_id }, now(), request.id);
    return { building: moderationDto(r.building), refunds: r.refunds.length, refunds_pending: r.refunds.filter((x) => x.status === 'pending').length };
  });

  app.get('/internal/v1/removals', async (request) => {
    internal(request);
    const { store: s } = removalsOn();
    return {
      removals: await Promise.all(
        (await s.removedBuildings(50)).map(async (b) => {
          const refunds = await s.refundsOf(b.id);
          return {
            building: moderationDto(b),
            note: b.reviewNote,
            removed_at: b.reviewedAt?.toISOString() ?? null,
            refunds: refunds.length,
            refunds_pending: refunds.filter((x) => x.status === 'pending').length,
          };
        }),
      ),
    };
  });

  // As devoluções da conta: construtor, dono de unidade ou inquilino.
  app.get('/v1/world/me/refunds', async (request) => {
    const me = await player(request);
    const list = (await buildingsOn().removals?.store.refundsTo(me, 100)) ?? [];
    return {
      refunds: list.map(({ refund, building, unit }) => ({
        id: refund.id,
        building_id: building.id,
        city: building.city,
        lot_id: building.lotId,
        lot_code: lotCode(building.city, building.lotId),
        ...refundDto(refund, unit),
        note: building.reviewNote,
        created_at: refund.createdAt.toISOString(),
      })),
    };
  });

  // A tela da fila, só no MVP local: em produção a chave interna não passa por um navegador.
  if (config.NODE_ENV !== 'production') {
    app.get('/moderacao', async (_request, reply) =>
      reply.type('text/html; charset=utf-8').header('content-security-policy', MODERATION_CSP).header('cache-control', 'no-store').send(MODERATION_PAGE),
    );
  }

  // ---------------------------------------------------------------- apreensão (ADR-0016)

  const seizuresOn = () => {
    if (!seizures) throw new AppError('seizures_disabled', 'A apreensão do leilão não está configurada.', 503);
    return seizures;
  };

  app.get('/v1/world/me/seizures', async (request) => {
    const me = await player(request);
    return { seizures: (await seizuresOn().store.openOf(me)).map(seizureDto) };
  });

  // Voucher para o vencedor do leilão trazer o token: LandNFT.seize ou PropertyNFT.seize.
  app.post('/v1/world/seizures/:id/voucher', async (request) => {
    const me = await player(request);
    const { id } = z.object({ id: z.uuid() }).parse(request.params);
    const { wallet } = z.object({ wallet: z.string() }).parse(request.body);
    const s = seizuresOn();
    if (!s.wallets) throw new AppError('onchain_disabled', 'A posse on-chain não está configurada.', 503);
    const r = await issueSeizureVoucher({ store: s.store, wallets: s.wallets, signers: s.signers, chain: s.chain }, { seizureId: id, accountId: me, wallet, requestId: request.id }, now());
    return {
      contract: r.contract,
      chain_id: s.chainId,
      seizure: seizureDto(r.seizure),
      voucher: { tokenId: r.voucher.tokenId.toString(), to: r.voucher.to, nonce: r.voucher.nonce.toString(), deadline: r.voucher.deadline.toString() },
      signature: r.signature,
    };
  });


  // ---------------------------------------------------------------- visitas (street view)

  const visitsOn = () => {
    if (!visits) throw new AppError('visits_disabled', 'As visitas ainda não estão ligadas.', 503);
    return visits;
  };
  const placeDeps = () => ({ properties: properties?.store ?? null, buildings: buildings?.store ?? null, guests: visitsOn().store, rents: properties?.rent?.store ?? null, units: buildings?.units?.store ?? null });
  const placeParams = z.object({ kind: z.enum(['property', 'building']), id: z.uuid() });

  // Posso entrar no imóvel deste lote? O dono, o morador e os convidados do dono, sim. No prédio, vão junto os andares e
  // as unidades, com a porta que esta conta abre.
  app.get('/v1/world/cities/:code/lots/:id/visit', async (request) => {
    const me = await player(request);
    const { code, id } = lotParams.parse(request.params);
    const { place, role } = await visit(placeDeps(), code, id, me, now());
    const building = await buildingInside(placeDeps(), place, me, now());
    return { place: placeDto(place), role, ...(building ? { building } : {}) };
  });

  app.get('/v1/world/places/:kind/:id/guests', async (request) => {
    const me = await player(request);
    const { kind, id } = placeParams.parse(request.params);
    await ownedPlace(placeDeps(), kind, id, me, now());
    return { guests: (await visitsOn().store.guestsOf(kind, id, me)).map(guestDto) };
  });

  // Convida pela conta ou pela carteira ligada a ela.
  app.post('/v1/world/places/:kind/:id/guests', async (request, reply) => {
    const me = await player(request);
    const { kind, id } = placeParams.parse(request.params);
    const body = z
      .object({ account_id: z.uuid().optional(), wallet: z.string().regex(/^0x[0-9a-fA-F]{40}$/).optional() })
      .refine((b) => !!b.account_id !== !!b.wallet, 'Informe account_id ou wallet.')
      .parse(request.body);
    let guest = body.account_id ?? null;
    if (body.wallet) {
      const owners = visitsOn().owners;
      if (!owners) throw new AppError('gateway_unavailable', 'Convidar pela carteira precisa do gateway.', 503);
      guest = await owners.ownerOf(body.wallet.toLowerCase());
      if (!guest) throw new AppError('wallet_unknown', 'Esta carteira não está ligada a nenhuma conta.', 404);
    }
    const g = await invite(placeDeps(), { kind: kind as PlaceKind, placeId: id, ownerAccountId: me, guestAccountId: guest! }, now());
    return reply.status(201).send({ guest: guestDto(g) });
  });

  app.delete('/v1/world/places/:kind/:id/guests/:account', async (request) => {
    const me = await player(request);
    const { kind, id } = placeParams.parse(request.params);
    const { account } = z.object({ account: z.uuid() }).parse(request.params);
    await ownedPlace(placeDeps(), kind, id, me, now());
    return { removed: await visitsOn().store.removeGuest(kind, id, account) };
  });

  // Onde fui convidado (só os convites que ainda valem).
  app.get('/v1/world/me/invitations', async (request) => {
    const me = await player(request);
    const out = [];
    for (const g of await visitsOn().store.invitationsOf(me)) {
      try {
        const { place } = await visit(placeDeps(), ...(await placeCityLot(g)), me, now());
        out.push({ place: placeDto(place), invited_at: g.createdAt.toISOString() });
      } catch {
        // Convite que não vale mais (dono mudou, imóvel em obra): fica de fora.
      }
    }
    return { invitations: out };
  });
  const placeCityLot = async (g: { kind: PlaceKind; placeId: string }): Promise<[string, number]> => {
    const w = g.kind === 'building' ? await buildings?.store.getBuilding(g.placeId) : await properties?.store.getProperty(g.placeId);
    if (!w) throw new AppError('not_found', 'Imóvel não encontrado.', 404);
    return [w.city, w.lotId];
  };

  return app;
}
