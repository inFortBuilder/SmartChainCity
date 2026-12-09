import { AppError, forwardRequestId } from '@scc/shared';

import type { HospitalPayer, HospitalStay } from '../domain/hospital.js';
import { type Meal, type MealPayer, isBusFare, isRideApp, isHousing, isLeisure, isShop, isLicense, isMedicine, isPack, isPetShop, isSchool, isSitter } from '../domain/meal.js';
import { hotelSplit, rentSplit } from '../domain/housing.js';
import { feeSplit } from '../domain/leisure.js';
import { sitterSplit } from '../domain/sitter.js';
import type { Championship, ChampionshipPayer, ChampionshipResult, Member } from '../domain/championship.js';
import type { VehiclePayer } from '../domain/vehicle.js';
import type { Race, RacePayer } from '../domain/race.js';
import type { BankPayer, LedgerLeg } from '../domain/bank.js';
import type { BusPayer, BusTrip } from '../domain/bus.js';
import type { GamePassPayer } from '../domain/events.js';
import type { FarmPayer } from '../domain/farm.js';
import type { Payer, Shift } from '../domain/shift.js';

/**
 * Lança no ledger do economy o que o game-core paga e cobra. A chave de
 * idempotência é a própria entidade (`shift:<id>`, `meal:<id>`, `hospital:<id>`): se a resposta
 * se perder no caminho e o lançamento for repetido, o ledger devolve a mesma
 * transação em vez de lançar duas vezes.
 */
/** Escrow do campeonato no ledger: o id de sistema só aceita letras, números e _ (AAAA-MM → championship_AAAA_MM). */
const escrowOf = (month: string) => `championship_${month.replace('-', '_')}`;

export class EconomyPayer implements Payer, MealPayer, HospitalPayer, ChampionshipPayer, VehiclePayer, RacePayer, GamePassPayer, FarmPayer, BusPayer, BankPayer {
  constructor(
    private readonly baseUrl: string,
    private readonly token: string,
    private readonly fetchFn: typeof fetch = fetch,
  ) {}

  /** Lança; devolve o código de erro do ledger, ou null se entrou. */
  private async post(key: string, body: object, requestId?: string): Promise<string | null> {
    let response: Response;
    try {
      response = await this.fetchFn(`${this.baseUrl.replace(/\/$/, '')}/internal/v1/ledger/transactions`, {
        method: 'POST',
        headers: {
          'content-type': 'application/json',
          'x-service-token': this.token,
          'idempotency-key': key,
          ...forwardRequestId(requestId),
        },
        body: JSON.stringify(body),
        signal: AbortSignal.timeout(10_000),
      });
    } catch {
      throw new AppError('ledger_unavailable', 'O ledger não respondeu.', 502);
    }
    if (response.ok) return null;
    const answer = (await response.json().catch(() => null)) as { error?: { code?: string } } | null;
    return answer?.error?.code ?? 'ledger_error';
  }

  /** New Bank: o domínio monta os lançamentos (empréstimo, quitação, aplicação, resgate) e trata o erro. */
  bankPost(key: string, body: { kind: string; ref_type: string; ref_id: string; legs: LedgerLeg[] }, requestId?: string) {
    return this.post(key, body, requestId);
  }

  /** Turno: sai do pool P2E e entra na conta do jogador. */
  async payShift(shift: Shift, amountCents: bigint, requestId?: string) {
    const error = await this.post(
      `shift:${shift.id}`,
      {
        kind: 'shift_pay',
        ref_type: 'work_shift',
        ref_id: shift.id,
        legs: [
          { owner_type: 'pool', owner_id: 'p2e', currency: 'THALER', amount: `-${amountCents}` },
          { owner_type: 'player', owner_id: shift.accountId, currency: 'THALER', amount: `${amountCents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') {
      throw new AppError('pool_empty', 'O pool P2E está sem saldo para pagar o turno.', 503);
    }
    throw new AppError('ledger_unavailable', 'O ledger recusou o pagamento do turno.', 502);
  }

  /** Refeição ou remédio: os dois são sink (doc 04 §7), o THALER do jogador vai para a queima. */
  async chargeMeal(meal: Meal, requestId?: string) {
    if (isSitter(meal)) return this.chargeSitter(meal, requestId);
    if (isHousing(meal)) return this.chargeHousing(meal, requestId);
    if (isShop(meal)) return this.chargeShop(meal, requestId);
    if (isLeisure(meal)) return this.chargeLeisure(meal, requestId);
    const medicine = isMedicine(meal);
    const petShop = isPetShop(meal);
    const school = isSchool(meal);
    const license = isLicense(meal);
    const bus = isBusFare(meal);
    const app = isRideApp(meal);
    const error = await this.post(
      `meal:${meal.id}`,
      {
        kind: bus ? 'bus_fare' : app ? 'ride_app' : license ? 'license_buy' : school ? 'school_buy' : petShop ? 'petshop_buy' : medicine ? 'medicine_buy' : isPack(meal) ? 'pack_buy' : 'meal_buy',
        ref_type: 'meal',
        ref_id: meal.id,
        legs: [
          { owner_type: 'player', owner_id: meal.accountId, currency: 'THALER', amount: `-${meal.priceCents}` },
          { owner_type: 'burn', owner_id: bus ? 'transit' : app ? 'ride_app' : license ? 'license' : school ? 'school' : petShop ? 'petshop' : medicine ? 'pharmacy' : 'food', currency: 'THALER', amount: `${meal.priceCents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') {
      throw new AppError('insufficient_thaler', `THALER insuficiente para ${bus ? 'a passagem' : app ? 'a corrida' : license ? 'a autoescola' : school ? 'a escola' : petShop ? 'o Pet Shop' : medicine ? 'o remédio' : isPack(meal) ? 'o pacote' : 'esta refeição'}.`, 409);
    }
    throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
  }

  /**
   * Entrada de um negócio de lazer (E3.3): a maior parte vai para o dono e o resto para a
   * queima (taxa da Prefeitura). No negócio próprio a entrada é 0 e nada é lançado.
   */
  private async chargeLeisure(meal: Meal, requestId?: string) {
    const owner = meal.effects.leisure?.ownerAccountId;
    if (meal.priceCents <= 0n || !owner) return;
    const split = feeSplit(meal.priceCents);
    const legs = [
      { owner_type: 'player', owner_id: meal.accountId, currency: 'THALER', amount: `-${meal.priceCents}` },
      { owner_type: 'player', owner_id: owner, currency: 'THALER', amount: `${split.owner}` },
      ...(split.burn > 0n ? [{ owner_type: 'burn', owner_id: 'leisure', currency: 'THALER', amount: `${split.burn}` }] : []),
    ];
    const error = await this.post(`meal:${meal.id}`, { kind: 'leisure_fee', ref_type: 'meal', ref_id: meal.id, legs }, requestId);
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para a entrada.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
  }

  /** Diária do Pet Sitter (E3.1): 90% para o sitter e 10% para a queima (taxa da Prefeitura). */
  /**
   * Moradia: o hotel do jogo é queima; o aluguel segue o simulador (40% queima, 60% de volta ao pool P2E,
   * de onde sai a renda dos imóveis, até os prédios de jogadores alugarem unidades).
   */
  private async chargeHousing(meal: Meal, requestId?: string) {
    const rent = meal.effects.housing?.kind === 'aluguel';
    // Hotel de jogador: 90% ao dono, 10% de taxa da Prefeitura (queima).
    const hotel = meal.effects.housing?.hotel;
    if (hotel) {
      const split = hotelSplit(meal.priceCents);
      const legs = [
        { owner_type: 'player', owner_id: meal.accountId, currency: 'THALER', amount: `-${meal.priceCents}` },
        { owner_type: 'player', owner_id: hotel.ownerAccountId, currency: 'THALER', amount: `${split.owner}` },
        ...(split.burn > 0n ? [{ owner_type: 'burn', owner_id: 'hotel', currency: 'THALER', amount: `${split.burn}` }] : []),
      ];
      const error = await this.post(`meal:${meal.id}`, { kind: 'hotel_fee', ref_type: 'meal', ref_id: meal.id, legs }, requestId);
      if (error === null) return;
      if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para o hotel.', 409);
      throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
    }
    const split = rent ? rentSplit(meal.priceCents) : { burn: meal.priceCents, pool: 0n };
    const legs = [
      { owner_type: 'player', owner_id: meal.accountId, currency: 'THALER', amount: `-${meal.priceCents}` },
      ...(split.burn > 0n ? [{ owner_type: 'burn', owner_id: rent ? 'rent' : 'hotel', currency: 'THALER', amount: `${split.burn}` }] : []),
      ...(split.pool > 0n ? [{ owner_type: 'pool', owner_id: 'p2e', currency: 'THALER', amount: `${split.pool}` }] : []),
    ];
    const error = await this.post(`meal:${meal.id}`, { kind: rent ? 'rent_fee' : 'hotel_fee', ref_type: 'meal', ref_id: meal.id, legs }, requestId);
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', `THALER insuficiente para ${rent ? 'o aluguel' : 'o hotel'}.`, 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
  }

  /** Loja do jogo (fase 1): tudo para a queima (`burn/shop`). */
  private async chargeShop(meal: Meal, requestId?: string) {
    const legs = [
      { owner_type: 'player', owner_id: meal.accountId, currency: 'THALER', amount: `-${meal.priceCents}` },
      { owner_type: 'burn', owner_id: 'shop', currency: 'THALER', amount: `${meal.priceCents}` },
    ];
    const error = await this.post(`meal:${meal.id}`, { kind: 'shop_buy', ref_type: 'meal', ref_id: meal.id, legs }, requestId);
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para este item.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
  }

  private async chargeSitter(meal: Meal, requestId?: string) {
    const sitter = meal.effects.sitter;
    if (!sitter) throw new AppError('ledger_unavailable', 'Diária sem o Pet Sitter.', 500);
    const split = sitterSplit(meal.priceCents);
    const legs = [
      { owner_type: 'player', owner_id: meal.accountId, currency: 'THALER', amount: `-${meal.priceCents}` },
      { owner_type: 'player', owner_id: sitter.sitterAccountId, currency: 'THALER', amount: `${split.sitter}` },
      ...(split.burn > 0n ? [{ owner_type: 'burn', owner_id: 'petsitter', currency: 'THALER', amount: `${split.burn}` }] : []),
    ];
    const error = await this.post(`meal:${meal.id}`, { kind: 'petsitter_fee', ref_type: 'meal', ref_id: meal.id, legs }, requestId);
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para a diária do Pet Sitter.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
  }

  /** Veículos (E3.5): compra, aluguel e IPVA, do jogador para a queima. */
  async chargeVehicle(input: { key: string; kind: string; accountId: string; cents: bigint; sink: string; refId: string }, requestId?: string) {
    const error = await this.post(
      input.key,
      {
        kind: input.kind,
        ref_type: 'vehicle',
        ref_id: input.refId,
        legs: [
          { owner_type: 'player', owner_id: input.accountId, currency: 'THALER', amount: `-${input.cents}` },
          { owner_type: 'burn', owner_id: input.sink, currency: 'THALER', amount: `${input.cents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a cobrança.', 502);
  }

  /** Fazenda (E3.4): slot, máquinas, sementes, aragem contratada e níveis, para a queima. */
  async chargeFarm(input: { key: string; kind: string; accountId: string; cents: bigint }, requestId?: string) {
    await this.chargeVehicle({ key: input.key, kind: input.kind, accountId: input.accountId, cents: input.cents, sink: 'farm', refId: input.accountId }, requestId);
  }

  /** GamePass (E3.10): SCITY do jogador para a queima (sink, doc 04 §8). */
  async chargePass(input: { key: string; accountId: string; wei: bigint; season: string }, requestId?: string) {
    const error = await this.post(
      input.key,
      {
        kind: 'gamepass_buy',
        ref_type: 'gamepass',
        ref_id: input.season,
        legs: [
          { owner_type: 'player', owner_id: input.accountId, currency: 'SCITY', amount: `-${input.wei}` },
          { owner_type: 'burn', owner_id: 'gamepass', currency: 'SCITY', amount: `${input.wei}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_scity', 'SCITY insuficiente no jogo para o GamePass.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou o GamePass.', 502);
  }

  async chargeShopItem(input: { key: string; accountId: string; wei: bigint; season: string; item: string }, requestId?: string) {
    const error = await this.post(
      input.key,
      {
        kind: 'season_shop_buy',
        ref_type: 'season_shop',
        ref_id: `${input.season}:${input.item}`,
        legs: [
          { owner_type: 'player', owner_id: input.accountId, currency: 'SCITY', amount: `-${input.wei}` },
          { owner_type: 'burn', owner_id: 'season_shop', currency: 'SCITY', amount: `${input.wei}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_scity', 'SCITY insuficiente no jogo para o item.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a compra do item.', 502);
  }

  /** Gasolina da corrida (E3.5): do jogador para a queima. */
  async chargeFuel(race: Race, requestId?: string) {
    await this.chargeVehicle(
      { key: `race-fuel:${race.id}`, kind: 'race_fuel', accountId: race.accountId, cents: race.fuelCents, sink: 'fuel', refId: race.id },
      requestId,
    );
  }

  /** Prêmio da corrida: do pool P2E para o jogador, como o turno (emissão). */
  async payPrize(race: Race, requestId?: string) {
    const cents = BigInt(race.result.prizeCents);
    if (cents <= 0n) return;
    const error = await this.post(
      `race-prize:${race.id}`,
      {
        kind: 'race_prize',
        ref_type: 'vehicle_race',
        ref_id: race.id,
        legs: [
          { owner_type: 'pool', owner_id: 'p2e', currency: 'THALER', amount: `-${cents}` },
          { owner_type: 'player', owner_id: race.accountId, currency: 'THALER', amount: `${cents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('pool_empty', 'O pool P2E está sem saldo para o prêmio.', 503);
    throw new AppError('ledger_unavailable', 'O ledger recusou o prêmio.', 502);
  }

  /** Passagem do ônibus na rua: do jogador para a queima `transit`. */
  async chargeBusFare(trip: BusTrip, requestId?: string) {
    const error = await this.post(
      `bus-fare:${trip.id}`,
      {
        kind: 'bus_fare',
        ref_type: 'bus_trip',
        ref_id: trip.id,
        legs: [
          { owner_type: 'player', owner_id: trip.accountId, currency: 'THALER', amount: `-${trip.fareCents}` },
          { owner_type: 'burn', owner_id: 'transit', currency: 'THALER', amount: `${trip.fareCents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para a passagem.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a passagem.', 502);
  }

  /** Bônus do transporte público: do pool P2E para o jogador, como o prêmio da corrida (emissão). */
  async payBusBonus(trip: BusTrip, requestId?: string) {
    if (trip.bonusCents <= 0n) return;
    const error = await this.post(
      `bus-bonus:${trip.id}`,
      {
        kind: 'bus_bonus',
        ref_type: 'bus_trip',
        ref_id: trip.id,
        legs: [
          { owner_type: 'pool', owner_id: 'p2e', currency: 'THALER', amount: `-${trip.bonusCents}` },
          { owner_type: 'player', owner_id: trip.accountId, currency: 'THALER', amount: `${trip.bonusCents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('pool_empty', 'O pool P2E está sem saldo para o bônus.', 503);
    throw new AppError('ledger_unavailable', 'O ledger recusou o bônus.', 502);
  }

  /** Recompra da agência: da conta de sistema da agência para o jogador. */
  async payBuyback(input: { key: string; accountId: string; cents: bigint; refId: string }, requestId?: string) {
    if (input.cents <= 0n) return;
    const error = await this.post(
      input.key,
      {
        kind: 'vehicle_buyback',
        ref_type: 'vehicle',
        ref_id: input.refId,
        legs: [
          { owner_type: 'system', owner_id: 'vehicle_agency', currency: 'THALER', amount: `-${input.cents}` },
          { owner_type: 'player', owner_id: input.accountId, currency: 'THALER', amount: `${input.cents}` },
        ],
      },
      requestId,
    );
    if (error !== null) throw new AppError('ledger_unavailable', 'O ledger recusou a recompra.', 502);
  }

  /** Inscrição no campeonato de botão (E3.3): do jogador para o escrow do campeonato. */
  async chargeEntry(m: Member, requestId?: string) {
    const error = await this.post(
      `championship-entry:${m.championshipId}:${m.accountId}`,
      {
        kind: 'championship_entry',
        ref_type: 'championship',
        ref_id: m.championshipId,
        legs: [
          { owner_type: 'player', owner_id: m.accountId, currency: 'THALER', amount: `-${m.feeCents}` },
          { owner_type: 'escrow', owner_id: escrowOf(m.championshipId), currency: 'THALER', amount: `${m.feeCents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') throw new AppError('insufficient_thaler', 'THALER insuficiente para a inscrição.', 409);
    throw new AppError('ledger_unavailable', 'O ledger recusou a inscrição.', 502);
  }

  /** Disputa: prêmios, devoluções e queima saem do escrow numa transação só. */
  async payOut(c: Championship, result: ChampionshipResult, requestId?: string) {
    const pool = BigInt(result.poolCents);
    if (pool === 0n) return;
    // Uma perna por conta (a mesma conta não aparece duas vezes).
    const byAccount = new Map<string, bigint>();
    for (const p of result.payouts) byAccount.set(p.accountId, (byAccount.get(p.accountId) ?? 0n) + BigInt(p.cents));
    const burn = BigInt(result.burnCents);
    const legs = [
      { owner_type: 'escrow', owner_id: escrowOf(c.id), currency: 'THALER', amount: `-${pool}` },
      ...[...byAccount].filter(([, v]) => v > 0n).map(([id, v]) => ({ owner_type: 'player', owner_id: id, currency: 'THALER', amount: `${v}` })),
      ...(burn > 0n ? [{ owner_type: 'burn', owner_id: 'championship', currency: 'THALER', amount: `${burn}` }] : []),
    ];
    const error = await this.post(
      `championship-payout:${c.id}`,
      { kind: 'championship_payout', ref_type: 'championship', ref_id: c.id, legs },
      requestId,
    );
    if (error !== null) throw new AppError('ledger_unavailable', 'O ledger recusou o pagamento do campeonato.', 502);
  }

  /** Taxa do hospital: sink, como a comida. */
  async chargeHospital(stay: HospitalStay, requestId?: string) {
    const error = await this.post(
      `hospital:${stay.id}`,
      {
        kind: 'hospital_fee',
        ref_type: 'hospital_stay',
        ref_id: stay.id,
        legs: [
          { owner_type: 'player', owner_id: stay.accountId, currency: 'THALER', amount: `-${stay.feeCents}` },
          { owner_type: 'burn', owner_id: 'hospital', currency: 'THALER', amount: `${stay.feeCents}` },
        ],
      },
      requestId,
    );
    if (error === null) return;
    if (error === 'insufficient_funds') {
      throw new AppError('insufficient_thaler', 'THALER insuficiente para a taxa do hospital.', 409);
    }
    throw new AppError('ledger_unavailable', 'O ledger recusou a taxa do hospital.', 502);
  }
}
