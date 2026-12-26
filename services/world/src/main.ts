import { JobRunner, metricsOf } from '@scc/shared';
import { Pool } from 'pg';
import type { Address, Hex } from 'viem';

import { buildApp } from './app.js';
import { loadConfig } from './config.js';
import { fetchCmsPropertyTypes, mergeCatalog } from './domain/catalog.js';
import { settleBuildings } from './domain/buildings.js';
import { setPropertyCatalog, settleProperties } from './domain/properties.js';
import { afterSettledProject, settleProjects } from './domain/lot-projects.js';
import { afterSettledHouse, dropOrphanHouses } from './domain/modular-house.js';
import { PostgresProjectStore } from './infra/db/postgres-project-store.js';
import { LedgerProjectPayments } from './infra/ledger-project-payments.js';
import { MemoryProjectStore } from './infra/memory-project-store.js';
import { HttpBuilderClient } from './infra/builder-client.js';
import { HttpBuilderModels } from './infra/builder-models.js';
import { PostgresAuctionStore } from './infra/db/postgres-auction-store.js';
import { PostgresBuildingStore } from './infra/db/postgres-building-store.js';
import { LedgerOutorgaPayments } from './infra/ledger-outorga-payments.js';
import { LedgerUnitPayments } from './infra/ledger-unit-payments.js';
import { MemoryUnitStore } from './infra/memory-unit-store.js';
import { PostgresReportStore } from './infra/db/postgres-report-store.js';
import { PostgresRemovalStore } from './infra/db/postgres-removal-store.js';
import { MemoryRemovalStore } from './infra/memory-removal-store.js';
import { LedgerRefundPayments } from './infra/ledger-refund-payments.js';
import { MemoryReportStore } from './infra/memory-report-store.js';
import { PostgresUnitStore } from './infra/db/postgres-unit-store.js';
import { settleRefunds } from './domain/removals.js';
import { settleUnits } from './domain/units.js';
import { settleHouseLeases } from './domain/house-rent.js';
import { settleVacation } from './domain/vacation.js';
import { PostgresHouseRentStore } from './infra/db/postgres-house-rent-store.js';
import { PostgresVacationStore } from './infra/db/postgres-vacation-store.js';
import { LedgerHouseRentPayments } from './infra/ledger-house-rent-payments.js';
import { LedgerVacationPayments } from './infra/ledger-vacation-payments.js';
import { MemoryHouseRentStore } from './infra/memory-house-rent-store.js';
import { MemoryVacationStore } from './infra/memory-vacation-store.js';
import { LedgerAuctionPayments } from './infra/ledger-auction-payments.js';
import { EconomyScityPrice } from './infra/economy-price.js';
import { MemoryAuctionStore } from './infra/memory-auction-store.js';
import { MemoryBuildingStore } from './infra/memory-building-store.js';
import { settleStale } from './domain/purchase.js';
import { chargeTaxes } from './domain/taxes.js';
import { chargeUnitFees } from './domain/unit-fees.js';
import { PostgresUnitBillStore } from './infra/db/postgres-unit-bill-store.js';
import { LedgerUnitBillPayments } from './infra/ledger-unit-bill-payments.js';
import { MemoryUnitBillStore } from './infra/memory-unit-bill-store.js';
import { tickAuctions } from './domain/auctions.js';
import { syncChain } from './domain/chain-sync.js';
import { GatewayWalletOwners, IndexerChainFeed } from './infra/chain-feed.js';
import { PostgresGuestStore } from './infra/db/postgres-guest-store.js';
import { PostgresSaleStore } from './infra/db/postgres-sale-store.js';
import { MemoryGuestStore } from './infra/memory-guest-store.js';
import { MemorySaleStore } from './infra/memory-sale-store.js';
import { PostgresChainSyncStore } from './infra/db/postgres-chain-sync-store.js';
import { MemoryChainSyncStore } from './infra/memory-chain-sync-store.js';
import { PostgresPropertyStore } from './infra/db/postgres-property-store.js';
import { PostgresWorldStore } from './infra/db/postgres-store.js';
import { PostgresTaxStore } from './infra/db/postgres-tax-store.js';
import { lotTokenId } from './domain/land-quote.js';
import { PostgresSeizureStore } from './infra/db/postgres-seizure-store.js';
import {
  GatewayWalletDirectory,
  IndexerChainTokens,
  LocalKeyBuildingSigner,
  LocalKeyPropertySigner,
  LocalKeyQuoteSigner,
  LocalKeySeizureSigner,
} from './infra/land-chain.js';
import { MemorySeizureStore } from './infra/memory-seizure-store.js';
import { LedgerLandPayments } from './infra/ledger-payments.js';
import { LedgerPropertyPayments } from './infra/ledger-property-payments.js';
import { LedgerTaxPayments } from './infra/ledger-tax-payments.js';
import { MemoryPropertyStore } from './infra/memory-property-store.js';
import { MemoryWorldStore } from './infra/memory-store.js';
import { MemoryTaxStore } from './infra/memory-tax-store.js';

const config = loadConfig();

if (config.NODE_ENV === 'production' && !config.DATABASE_URL) {
  throw new Error('Defina DATABASE_URL: em produção o world não roda em memória.');
}

const pool = config.DATABASE_URL ? new Pool({ connectionString: config.DATABASE_URL }) : null;
const store = pool ? new PostgresWorldStore(pool) : new MemoryWorldStore();
const payments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerLandPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;

// Posse on-chain do lote: só com o gateway (carteiras) e a chave do SIGNER do LandNFT.
const land =
  config.GATEWAY_URL && config.GATEWAY_TOKEN && config.LAND_NFT_ADDRESS && config.LAND_SIGNER_KEY
    ? {
        wallets: new GatewayWalletDirectory(config.GATEWAY_URL, config.GATEWAY_TOKEN),
        signer: new LocalKeyQuoteSigner(
          config.LAND_SIGNER_KEY as Hex,
          config.CHAIN_ID,
          config.LAND_NFT_ADDRESS as Address,
        ),
        contract: config.LAND_NFT_ADDRESS,
        chainId: config.CHAIN_ID,
      }
    : null;
if (land && config.NODE_ENV === 'production') {
  throw new Error('LAND_SIGNER_KEY no .env é só para o MVP local: em produção a chave fica num KMS.');
}

// Imóveis: obra e renda em THALER no mesmo ledger.
const propertyStore = pool ? new PostgresPropertyStore(pool) : new MemoryPropertyStore();
const propertyPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerPropertyPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
// Projeto paramétrico da casa (ADR-0018): rascunho e obra em THALER no mesmo ledger.
const projectStore = pool ? new PostgresProjectStore(pool) : new MemoryProjectStore();
const projectPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerProjectPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
// Aluguel das casas (E2.5): oferta, inquilino e o pagamento no mesmo ledger.
const houseRentStore = pool ? new PostgresHouseRentStore(pool) : new MemoryHouseRentStore();
const houseRentPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerHouseRentPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
// Bairro de férias (E2.5): compra e aluguel das casas de temporada.
const vacationStore = pool ? new PostgresVacationStore(pool) : new MemoryVacationStore();
const vacationPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerVacationPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;

// Impostos: IPTU e PT em THALER no mesmo ledger.
const taxStore = pool ? new PostgresTaxStore(pool) : new MemoryTaxStore();
// Leilão do lote inadimplente: lance do vencedor no mesmo ledger.
const auctionStore = pool ? new PostgresAuctionStore(pool) : new MemoryAuctionStore();
const auctionPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerAuctionPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
const taxPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerTaxPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;

// Apreensão do NFT no leilão (ADR-0016): mesma chave do world (papel SIGNER) nos dois contratos.
const seizureStore = pool ? new PostgresSeizureStore(pool) : new MemorySeizureStore();
const guestStore = pool ? new PostgresGuestStore(pool) : new MemoryGuestStore();
const lotToken = (city: string, lotId: number) => {
  const n = config.LAND_CITY_IDS[city];
  return n ? lotTokenId(n, lotId) : null;
};
const seizureSigners = {
  ...(land ? { lot: new LocalKeySeizureSigner(config.LAND_SIGNER_KEY as Hex, config.CHAIN_ID, config.LAND_NFT_ADDRESS as Address, 'land') } : {}),
  ...(land && config.PROPERTY_NFT_ADDRESS
    ? { property: new LocalKeySeizureSigner(config.LAND_SIGNER_KEY as Hex, config.CHAIN_ID, config.PROPERTY_NFT_ADDRESS as Address, 'property') }
    : {}),
};

// Prédios de construtores: validação no SCC Builder e outorga em SCITY no ledger.
const memoryBuildings = new MemoryBuildingStore();
const buildingStore = pool ? new PostgresBuildingStore(pool) : memoryBuildings;
// Unidades dos prédios (E3.11): venda e aluguel em THALER pelo ledger.
const memoryUnits = new MemoryUnitStore();
const unitStore = pool ? new PostgresUnitStore(pool) : memoryUnits;
// Denúncias e remoção com devolução (E3.12).
const reportStore = pool ? new PostgresReportStore(pool) : new MemoryReportStore();
const removalStore = pool ? new PostgresRemovalStore(pool) : new MemoryRemovalStore(memoryBuildings, memoryUnits, reportStore);
const refundPayments = config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerRefundPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
const unitPayments = config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerUnitPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
// IPTU por unidade e condomínio (E3.11), no mesmo ledger.
const unitBillStore = pool ? new PostgresUnitBillStore(pool) : new MemoryUnitBillStore();
const unitBillPayments =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerUnitBillPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;
const builder = config.BUILDER_URL ? new HttpBuilderClient(config.BUILDER_URL) : null;
const outorga =
  config.ECONOMY_URL && config.ECONOMY_TOKEN ? new LedgerOutorgaPayments(config.ECONOMY_URL, config.ECONOMY_TOKEN) : null;

// Cotação do SCITY: do câmbio do economy, renovada a cada minuto; sem ele, o SCITY_USD fixo.
const price = config.ECONOMY_URL ? new EconomyScityPrice(config.ECONOMY_URL, config.SCITY_USD) : null;
if (price) await price.refresh();

const app = await buildApp(
  config,
  store,
  undefined,
  payments,
  land,
  {
    store: propertyStore,
    payments: propertyPayments,
    rent: { store: houseRentStore, payments: houseRentPayments },
    vacation: { store: vacationStore, payments: vacationPayments },
    // PropertyNFT: mesma chave e mesmo gateway da posse on-chain do lote.
    onchain:
      land && config.PROPERTY_NFT_ADDRESS && config.LAND_SIGNER_KEY
        ? {
            wallets: land.wallets,
            signer: new LocalKeyPropertySigner(config.LAND_SIGNER_KEY as Hex, config.CHAIN_ID, config.PROPERTY_NFT_ADDRESS as Address),
            contract: config.PROPERTY_NFT_ADDRESS,
            chainId: config.CHAIN_ID,
          }
        : null,
  },
  { store: taxStore, payments: taxPayments, auctions: auctionStore },
  {
    store: buildingStore,
    reports: reportStore,
    removals: { store: removalStore, payments: refundPayments },
    units: { store: unitStore, payments: unitPayments, fees: { store: unitBillStore, payments: unitBillPayments } },
    builder,
    models: config.BUILDER_URL && config.BUILDER_API_KEY ? new HttpBuilderModels(config.BUILDER_URL, config.BUILDER_API_KEY) : null,
    payments: outorga,
    // BuildingNFT: mesma chave e mesmo gateway da posse on-chain do lote.
    onchain:
      land && config.BUILDING_NFT_ADDRESS && config.LAND_SIGNER_KEY
        ? {
            wallets: land.wallets,
            signer: new LocalKeyBuildingSigner(config.LAND_SIGNER_KEY as Hex, config.CHAIN_ID, config.BUILDING_NFT_ADDRESS as Address),
            contract: config.BUILDING_NFT_ADDRESS,
            chainId: config.CHAIN_ID,
          }
        : null,
  },
  price ? price.usd : undefined,
  {
    store: seizureStore,
    wallets: land?.wallets ?? null,
    signers: seizureSigners,
    chain: config.CHAIN_INDEXER_URL ? new IndexerChainTokens(config.CHAIN_INDEXER_URL) : null,
    chainId: config.CHAIN_ID,
  },
  {
    store: guestStore,
    owners: config.GATEWAY_URL && config.GATEWAY_TOKEN ? new GatewayWalletOwners(config.GATEWAY_URL, config.GATEWAY_TOKEN) : null,
  },
  pool ? new PostgresSaleStore(pool) : new MemorySaleStore(),
  { store: projectStore, payments: projectPayments },
);
// Catálogo de imóveis do Strapi (tipos, preços e renda); fora do ar, segue o do código.
const loadCatalog = async () => {
  if (!config.CMS_URL) return;
  try {
    const types = mergeCatalog(await fetchCmsPropertyTypes(config.CMS_URL));
    setPropertyCatalog(types);
    app.log.info(`catálogo de imóveis: ${types.length} tipos do Strapi, ${types.filter((t) => t.available !== false).length} à venda`);
  } catch (error) {
    app.log.warn(`catálogo de imóveis: Strapi indisponível, segue o atual (${(error as Error).message})`);
  }
};
await loadCatalog();
const onchain = land ? `${land.contract} (chain ${land.chainId}, signer ${land.signer.address})` : 'desligada';
app.log.info(
  `armazenamento: ${pool ? 'postgres' : 'memória'}; venda de lotes: ${payments ? config.ECONOMY_URL : 'desligada'}; posse on-chain: ${onchain}`,
);

// Jobs do world (trilha do backend): com mais de uma instância, só uma roda cada passada (JobRunner).
const jobs = new JobRunner({
  service: 'world',
  pool,
  log: { info: (m) => app.log.info(m), error: (m) => app.log.error(m) },
  metrics: metricsOf(app),
});
// Catálogo e cotação ficam na memória de cada instância: rodam em todas.
if (config.CMS_URL) jobs.add('catalog.refresh', config.CATALOG_REFRESH_SECONDS * 1000, async () => void (await loadCatalog()), { local: true });
if (price) jobs.add('price.refresh', 60_000, async () => void (await price.refresh()), { local: true });

// Jobs purchases.settle, properties.settle, units.settle e buildings.settle: compras, obras, coletas,
// vendas e outorgas que ficaram pendentes (resposta do ledger perdida, por exemplo).
if (payments) {
  jobs.add('purchases.settle', config.SETTLE_EVERY_SECONDS * 1000, async () => {
    const out: string[] = [];
    const n = await settleStale(store, payments, new Date());
    if (n) out.push(`${n} compra(s)`);
    if (propertyPayments) {
      const m = await settleProperties(propertyStore, propertyPayments, new Date(), store);
      if (m) out.push(`${m} obra(s) ou coleta(s)`);
    }
    if (projectPayments) {
      const r = await settleProjects(
        projectStore,
        projectPayments,
        new Date(),
        async (p) => {
          await afterSettledProject(store, buildingStore, projectStore, p, new Date());
          await afterSettledHouse(propertyStore, p, true);
        },
        (p) => afterSettledHouse(propertyStore, p, false),
      );
      if (r) out.push(`${r} obra(s) de projeto`);
      await dropOrphanHouses(propertyStore, projectStore, new Date());
    }
    if (houseRentPayments) {
      const h = await settleHouseLeases(houseRentStore, houseRentPayments, new Date());
      if (h) out.push(`${h} aluguel(is) de casa`);
    }
    if (vacationPayments) {
      const v = await settleVacation(vacationStore, vacationPayments, new Date());
      if (v) out.push(`${v} compra(s) ou aluguel(is) de férias`);
    }
    if (unitPayments) {
      const u = await settleUnits(unitStore, unitPayments, new Date());
      if (u) out.push(`${u} venda(s) ou aluguel(is) de unidade`);
    }
    if (outorga) {
      const k = await settleBuildings(buildingStore, outorga, new Date());
      if (k) out.push(`${k} outorga(s)`);
    }
    return out.length ? `resolvido(s): ${out.join(', ')}` : undefined;
  });
}

// Job refunds.settle: devoluções de prédios removidos que ficaram pendentes (E3.12).
if (refundPayments) {
  jobs.add('refunds.settle', config.SETTLE_EVERY_SECONDS * 1000, async () => {
    const n = await settleRefunds(removalStore, refundPayments, new Date());
    if (n) return `${n} devolução(ões) paga(s)`;
  });
}

// Job tax.charge: contas de IPTU e PT vencidas e débito automático (doc 03 §4).
if (taxPayments) {
  jobs.add('tax.charge', config.TAX_EVERY_SECONDS * 1000, async () => {
    const r = await chargeTaxes(store, propertyStore, taxStore, taxPayments, new Date(), buildingStore);
    // IPTU por unidade e condomínio dos prédios (E3.11), no mesmo job.
    const u = unitBillPayments ? await chargeUnitFees(unitStore, unitBillStore, unitBillPayments, new Date()) : { created: 0, paid: 0, unpaid: 0 };
    const sum = { created: r.created + u.created, paid: r.paid + u.paid, unpaid: r.unpaid + u.unpaid };
    if (sum.created || sum.paid || sum.unpaid) return `${sum.created} conta(s) nova(s), ${sum.paid} paga(s), ${sum.unpaid} sem saldo (unidades: ${u.created}/${u.paid}/${u.unpaid})`;
  });
}

// Job auctions.tick: abre o leilão do lote inadimplente e fecha os vencidos (doc 03 §4).
if (auctionPayments) {
  jobs.add('auctions.tick', config.AUCTION_EVERY_SECONDS * 1000, async () => {
    const r = await tickAuctions(
      {
        auctions: auctionStore,
        taxes: taxStore,
        lots: store,
        properties: propertyStore,
        payments: auctionPayments,
        buildings: buildingStore,
        seizures: { store: seizureStore, lotToken },
      },
      new Date(),
    );
    if (r.opened || r.settled || r.cancelled || r.unsold) {
      return `${r.opened} aberto(s), ${r.settled} vendido(s), ${r.cancelled} cancelado(s), ${r.unsold} sem comprador`;
    }
  });
}

// Job chain.sync: lote e imóvel vendidos na blockchain mudam de dono no jogo (doc 07 §2.1 e §2.2).
const chainSync =
  config.CHAIN_INDEXER_URL && config.CHAIN_INDEXER_TOKEN && config.GATEWAY_URL && config.GATEWAY_TOKEN
    ? {
        feed: new IndexerChainFeed(config.CHAIN_INDEXER_URL, config.CHAIN_INDEXER_TOKEN),
        owners: new GatewayWalletOwners(config.GATEWAY_URL, config.GATEWAY_TOKEN),
        store: pool ? new PostgresChainSyncStore(pool) : new MemoryChainSyncStore(),
        lots: store,
        properties: propertyStore,
        cityOf: (id: number) => Object.entries(config.LAND_CITY_IDS).find(([, n]) => n === id)?.[0],
        seizures: seizureStore,
      }
    : null;
if (chainSync) {
  jobs.add('chain.sync', config.CHAIN_SYNC_SECONDS * 1000, async () => {
    const r = await syncChain(chainSync);
    if (r.applied || r.pending) return `${r.applied} passagem(ns) de dono, ${r.pending} esperando a carteira ser ligada`;
  });
}

const shutdown = async () => {
  await jobs.stop();
  await app.close();
  await pool?.end();
  process.exit(0);
};
process.on('SIGINT', shutdown);
process.on('SIGTERM', shutdown);

await app.listen({ port: config.PORT, host: config.HOST });
