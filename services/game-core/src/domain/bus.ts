// Ônibus do street view: o avatar paga a passagem no ponto, viaja no ônibus da linha até o ponto escolhido e, ao
// descer, ganha o bônus do transporte público (do pool P2E, como o prêmio da corrida), até um limite por dia.
//
// Ciclo da viagem: riding (passagem paga) → arrived (desceu; o bônus decidido) → done (bônus pago). Pool P2E vazio:
// fica `arrived` e a chegada pode ser repetida (cada lançamento tem a sua chave).
//
// PREMISSAS: passagem de 1 THALER (o carro gasta 2 de combustível por saída); bônus de 1 THALER por viagem, até 5
// viagens com bônus por dia na conta; a viagem precisa de 30 s no ônibus para valer o bônus e expira em 2 h.
//
// Deslocamento: a viagem que desceu há até 1 h (PREMISSA) vale como a ida ao trabalho de ônibus. O turno começado com
// `commute: onibus` usa essa viagem (uma vez só) e não cobra a tarifa do deslocamento: a passagem já foi paga no ponto.
import { AppError } from '@scc/shared';

import type { Avatar } from './avatar.js';
import { assertNotInHospital } from './hospital.js';

export const BUS_FARE_CENTS = 1_00n;
export const BUS_BONUS_CENTS = 1_00n;
export const BUS_BONUS_PER_DAY = 5;
export const BUS_MIN_RIDE_MS = 30_000;
export const BUS_MAX_RIDE_MS = 2 * 60 * 60_000;
export const BUS_COMMUTE_WINDOW_MS = 60 * 60_000;

export type BusTripStatus = 'riding' | 'arrived' | 'done';

export interface BusTrip {
  id: string;
  avatarId: string;
  accountId: string;
  /** Dia (UTC) da chegada que conta no limite do bônus; o da saída até descer. */
  day: string;
  line: string;
  fromStop: number;
  toStop: number;
  fareCents: bigint;
  bonusCents: bigint;
  status: BusTripStatus;
  boardedAt: Date;
  arrivedAt: Date | null;
  /** Turno que usou a viagem como deslocamento (uma vez só). */
  commuteShiftId: string | null;
}

export const busDay = (now: Date) => now.toISOString().slice(0, 10);

/** Confere se o avatar pode embarcar: fora do hospital e acordado. */
export function checkBoard(avatar: Avatar, now: Date, isResting: boolean, fromStop: number, toStop: number) {
  assertNotInHospital(avatar, now);
  if (isResting) throw new AppError('resting', 'O avatar está dormindo.', 409);
  if (fromStop === toStop) throw new AppError('same_stop', 'Escolha um ponto diferente do de embarque.', 400);
}

export function newTrip(input: { id: string; avatar: Avatar; line: string; fromStop: number; toStop: number }, now: Date): BusTrip {
  return {
    id: input.id,
    avatarId: input.avatar.id,
    accountId: input.avatar.accountId,
    day: busDay(now),
    line: input.line,
    fromStop: input.fromStop,
    toStop: input.toStop,
    fareCents: BUS_FARE_CENTS,
    bonusCents: 0n,
    status: 'riding',
    boardedAt: now,
    arrivedAt: null,
    commuteShiftId: null,
  };
}

/** A chegada vale o bônus? Curta demais não vale (desceu logo); velha demais expirou. */
export function checkArrival(trip: BusTrip, now: Date) {
  if (trip.status !== 'riding') return;
  const ms = now.getTime() - trip.boardedAt.getTime();
  if (ms > BUS_MAX_RIDE_MS) throw new AppError('trip_expired', 'A viagem expirou: embarque de novo.', 409);
  if (ms < BUS_MIN_RIDE_MS) throw new AppError('trip_too_short', 'A viagem ainda não chegou ao ponto.', 409);
}

export interface BusTripStore {
  create(trip: BusTrip): Promise<void>;
  get(id: string): Promise<BusTrip | null>;
  /**
   * Desce do ônibus (riding → arrived), atômico por conta: o bônus vale se a conta ainda tem viagens com bônus no
   * dia de `now`. Devolve a viagem como ficou, ou null se ela não estava mais `riding`.
   */
  arrive(id: string, now: Date, bonusCents: bigint, limit: number): Promise<BusTrip | null>;
  /** Viagens com bônus da conta no dia. */
  bonusesToday(accountId: string, day: string): Promise<number>;
  /** Muda a situação se ainda for `from`. */
  transition(id: string, from: BusTripStatus, to: BusTripStatus): Promise<boolean>;
  /** A última viagem do avatar que desceu desde `since` e ainda não serviu de deslocamento. */
  commuteReady(avatarId: string, since: Date): Promise<BusTrip | null>;
  /** Marca essa viagem como o deslocamento do turno `shiftId` (atômico: uma viagem, um turno). */
  claimForCommute(avatarId: string, since: Date, shiftId: string): Promise<BusTrip | null>;
  /** Devolve a viagem do turno que não chegou a começar. */
  releaseCommute(shiftId: string): Promise<void>;
}

/** Quem cobra e paga: o ledger do economy. */
export interface BusPayer {
  /** Passagem: do jogador para a queima `transit`. Chave `bus-fare:<id>`. */
  chargeBusFare(trip: BusTrip, requestId?: string): Promise<void>;
  /** Bônus: do pool P2E para o jogador. Chave `bus-bonus:<id>`. */
  payBusBonus(trip: BusTrip, requestId?: string): Promise<void>;
}

/** Leva a viagem que já desceu até o fim: paga o bônus (se houver) e marca `done`. Pode repetir. */
export async function settleTrip(deps: { trips: BusTripStore; payer: BusPayer }, trip: BusTrip, requestId?: string): Promise<BusTrip> {
  if (trip.status !== 'arrived') return trip;
  if (trip.bonusCents > 0n) await deps.payer.payBusBonus(trip, requestId);
  await deps.trips.transition(trip.id, 'arrived', 'done');
  return { ...trip, status: 'done' };
}

/** Desde quando uma viagem vale como a ida ao trabalho. */
export const commuteSince = (now: Date) => new Date(now.getTime() - BUS_COMMUTE_WINDOW_MS);

/** A viagem já desceu, ainda está na janela do deslocamento e não serviu a outro turno? */
export const fitsCommute = (t: BusTrip, avatarId: string, since: Date) =>
  t.avatarId === avatarId && t.status !== 'riding' && !t.commuteShiftId && !!t.arrivedAt && t.arrivedAt >= since;

export function tripDto(t: BusTrip) {
  return {
    id: t.id,
    avatar_id: t.avatarId,
    line: t.line,
    from_stop: t.fromStop,
    to_stop: t.toStop,
    fare_cents: t.fareCents.toString(),
    bonus_cents: t.bonusCents.toString(),
    status: t.status,
    boarded_at: t.boardedAt.toISOString(),
    arrived_at: t.arrivedAt?.toISOString() ?? null,
    commute_shift_id: t.commuteShiftId,
  };
}
