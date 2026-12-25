import { AppError } from '@scc/shared';

import type { BuildingStore } from './buildings.js';
import type { HouseRentStore } from './house-rent.js';
import { type PropertyStore, phaseOf } from './properties.js';
import { type Unit, type UnitLease, type UnitStore, controllerOf, unitCode } from './units.js';

/**
 * Visitas: entrar no interior de um imóvel pelo street view.
 *
 * - Residência: o imóvel do lote (a Casa T1 e os próximos tipos residenciais).
 * - Escritório: o prédio de construtor aprovado no lote (E2.11).
 *
 * No prédio dividido em unidades (units.ts) entra também o morador: quem controla ou aluga uma unidade. Cada um abre só
 * as portas que pode (`unitAccess`).
 *
 * Entra o dono, o inquilino da casa alugada (house-rent.ts, como morador) e quem o dono convidou. O convite vale só enquanto quem convidou
 * ainda é o dono: se o imóvel ou o prédio muda de dono (venda na blockchain,
 * leilão), os convites antigos param de valer sem precisar apagar nada.
 */
export type PlaceKind = 'property' | 'building';
export type Interior = 'home' | 'office';
export const MAX_GUESTS = 20; // PREMISSA

export interface Guest {
  kind: PlaceKind;
  placeId: string;
  guestAccountId: string;
  invitedBy: string;
  createdAt: Date;
}

export interface GuestStore {
  /** Grava ou renova o convite; `guest_limit` (409) se o lugar já tem `max` convidados de `invitedBy`. */
  addGuest(g: Guest, max: number): Promise<void>;
  removeGuest(kind: PlaceKind, placeId: string, guestAccountId: string): Promise<boolean>;
  guestsOf(kind: PlaceKind, placeId: string, invitedBy: string): Promise<Guest[]>;
  isGuest(kind: PlaceKind, placeId: string, guestAccountId: string, invitedBy: string): Promise<boolean>;
  invitationsOf(guestAccountId: string): Promise<Guest[]>;
}

export interface Place {
  kind: PlaceKind;
  id: string;
  city: string;
  lotId: number;
  ownerAccountId: string;
  interior: Interior;
  label: string;
}

interface Deps {
  properties: PropertyStore | null;
  buildings: BuildingStore | null;
}

/** O lugar visitável do lote: o prédio aprovado ou o imóvel pronto. */
export async function placeOnLot(deps: Deps, city: string, lotId: number, now: Date): Promise<Place> {
  const b = await deps.buildings?.buildingOnLot(city, lotId);
  if (b && b.status === 'approved') {
    return { kind: 'building', id: b.id, city, lotId, ownerAccountId: b.ownerAccountId, interior: 'office', label: 'Escritório' };
  }
  const p = await deps.properties?.propertyOnLot(city, lotId);
  if (p && p.status === 'active') {
    if (phaseOf(p, now) !== 'ready') throw new AppError('under_construction', 'Este imóvel ainda está em obra.', 409);
    return { kind: 'property', id: p.id, city, lotId, ownerAccountId: p.ownerAccountId, interior: 'home', label: 'Residência' };
  }
  throw new AppError('nothing_to_visit', 'Não há imóvel para visitar neste lote.', 404);
}

export async function placeById(deps: Deps, kind: PlaceKind, id: string, now: Date): Promise<Place> {
  const where = kind === 'building' ? await deps.buildings?.getBuilding(id) : await deps.properties?.getProperty(id);
  const place = where ? await placeOnLot(deps, where.city, where.lotId, now).catch(() => null) : null;
  // O lugar precisa ser o visitável do lote (prédio aprovado ou imóvel pronto).
  if (!place || place.id !== id || place.kind !== kind) throw new AppError('not_found', 'Imóvel não encontrado.', 404);
  return place;
}

export type UnitAccess = 'owner' | 'tenant' | 'guest';

/**
 * Quem abre a porta da unidade: alugada, só o inquilino (PREMISSA: nem o dono entra durante o aluguel); livre, quem a
 * controla (o dono, ou o construtor enquanto não vendeu) e, nas do dono do prédio, os convidados dele.
 */
export function unitAccess(u: Unit, lease: UnitLease | null, me: string, buildingOwner: string, guest: boolean): UnitAccess | null {
  if (lease) return lease.tenantAccountId === me ? 'tenant' : null;
  const controller = controllerOf(u);
  if (controller === me) return 'owner';
  return guest && controller === buildingOwner ? 'guest' : null;
}

/** O prédio por dentro para quem entrou: os andares e as unidades, com a porta que esta conta abre. */
export async function buildingInside(
  deps: Deps & { guests: GuestStore; units?: UnitStore | null },
  place: Place,
  accountId: string,
  now: Date,
) {
  if (place.kind !== 'building') return null;
  const b = await deps.buildings?.getBuilding(place.id);
  if (!b) return null;
  const units = (await deps.units?.unitsOfBuilding(b.id)) ?? [];
  const leases = new Map(units.length ? (await deps.units!.activeLeasesOfBuilding(b.id, now)).map((l) => [l.unitId, l]) : []);
  const guest = await deps.guests.isGuest('building', b.id, accountId, place.ownerAccountId);
  return {
    floors: Math.max(1, b.floors),
    units: units
      .sort((x, y) => x.floor - y.floor || x.number - y.number)
      .map((u) => ({
        code: unitCode(u),
        floor: u.floor,
        number: u.number,
        kind: u.kind,
        access: unitAccess(u, leases.get(u.id) ?? null, accountId, place.ownerAccountId, guest),
      })),
  };
}

/**
 * Quem pode entrar: o dono, o morador (o inquilino da casa ou, no prédio, quem controla ou aluga uma unidade) ou um
 * convidado do dono atual.
 */
export async function visit(
  deps: Deps & { guests: GuestStore; rents?: HouseRentStore | null; units?: UnitStore | null },
  city: string,
  lotId: number,
  accountId: string,
  now: Date,
) {
  const place = await placeOnLot(deps, city, lotId, now);
  if (place.ownerAccountId === accountId) return { place, role: 'owner' as const };
  if (place.kind === 'property' && deps.rents) {
    const lease = await deps.rents.activeLeaseOf(place.id, now);
    if (lease && lease.tenantAccountId === accountId && lease.startsAt <= now) return { place, role: 'tenant' as const };
  }
  if (place.kind === 'building' && deps.units) {
    const lives =
      (await deps.units.unitsOwnedBy(accountId)).some((u) => u.buildingId === place.id) ||
      (await deps.units.activeLeasesOfBuilding(place.id, now)).some((l) => l.tenantAccountId === accountId);
    if (lives) return { place, role: 'tenant' as const };
  }
  if (await deps.guests.isGuest(place.kind, place.id, accountId, place.ownerAccountId)) return { place, role: 'guest' as const };
  throw new AppError('not_invited', 'Só o dono, o morador e quem o dono convidou podem entrar.', 403);
}

export async function invite(
  deps: Deps & { guests: GuestStore },
  input: { kind: PlaceKind; placeId: string; ownerAccountId: string; guestAccountId: string },
  now: Date,
): Promise<Guest> {
  const place = await placeById(deps, input.kind, input.placeId, now);
  if (place.ownerAccountId !== input.ownerAccountId) throw new AppError('not_found', 'Imóvel não encontrado.', 404);
  if (input.guestAccountId === input.ownerAccountId) throw new AppError('self_invite', 'Você já pode entrar: o imóvel é seu.', 400);
  const g: Guest = { kind: input.kind, placeId: input.placeId, guestAccountId: input.guestAccountId, invitedBy: input.ownerAccountId, createdAt: now };
  await deps.guests.addGuest(g, MAX_GUESTS);
  return g;
}

export async function ownedPlace(deps: Deps, kind: PlaceKind, placeId: string, accountId: string, now: Date) {
  const place = await placeById(deps, kind, placeId, now);
  if (place.ownerAccountId !== accountId) throw new AppError('not_found', 'Imóvel não encontrado.', 404);
  return place;
}

export const guestDto = (g: Guest) => ({ kind: g.kind, place_id: g.placeId, account_id: g.guestAccountId, invited_at: g.createdAt.toISOString() });
export const placeDto = (p: Place) => ({ kind: p.kind, id: p.id, city: p.city, lot_id: p.lotId, interior: p.interior, label: p.label });
