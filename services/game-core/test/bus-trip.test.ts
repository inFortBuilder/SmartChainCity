import { randomUUID } from "node:crypto";

import { AppError } from "@scc/shared";
import { SignJWT } from "jose";
import { Pool } from "pg";
import { afterAll, beforeEach, describe, expect, it } from "vitest";

import { buildApp } from "../src/app.js";
import { loadConfig } from "../src/config.js";
import { newAvatar } from "../src/domain/avatar.js";
import { type BusPayer, type BusTrip, type BusTripStore, newTrip } from "../src/domain/bus.js";
import type { VehiclePayer } from "../src/domain/vehicle.js";
import { PostgresBusTripStore } from "../src/infra/db/postgres-bus-store.js";
import { MemoryBusTripStore } from "../src/infra/memory-bus-store.js";
import { MemoryAvatarStore } from "../src/infra/memory-store.js";
import { MemoryVehicleStore } from "../src/infra/memory-vehicle-store.js";

const SECRET = "segredo-de-teste-com-mais-de-32-caracteres"; // gitleaks:allow (só no teste)
const INTERNAL = "chave-interna-de-teste-com-mais-de-32-caracteres"; // gitleaks:allow (só no teste)
const config = loadConfig({ NODE_ENV: "test", JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL });
const t0 = new Date("2026-12-08T10:00:00Z");
const SEC = 1000;

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 10 }) : null;
afterAll(() => pool?.end());

/** Ledger falso: saldo por conta, o pool P2E e as chaves já lançadas. */
class FakeLedger implements VehiclePayer, BusPayer {
  balances = new Map<string, bigint>();
  pool = 1_000_00n;
  keys = new Set<string>();
  entries: { kind: string; cents: bigint }[] = [];
  async chargeMeal() {}
  async chargeVehicle() {}
  async chargeFuel() {}
  async payPrize() {}
  async payBuyback() {}
  async chargeBusFare(trip: BusTrip) {
    const key = `bus-fare:${trip.id}`;
    if (this.keys.has(key)) return;
    const b = this.balances.get(trip.accountId) ?? 0n;
    if (b < trip.fareCents) throw new AppError("insufficient_thaler", "THALER insuficiente para a passagem.", 409);
    this.balances.set(trip.accountId, b - trip.fareCents);
    this.keys.add(key);
    this.entries.push({ kind: "bus_fare", cents: trip.fareCents });
  }
  async payBusBonus(trip: BusTrip) {
    const key = `bus-bonus:${trip.id}`;
    if (trip.bonusCents <= 0n || this.keys.has(key)) return;
    if (this.pool < trip.bonusCents) throw new AppError("pool_empty", "O pool P2E está sem saldo para o bônus.", 503);
    this.pool -= trip.bonusCents;
    this.balances.set(trip.accountId, (this.balances.get(trip.accountId) ?? 0n) + trip.bonusCents);
    this.keys.add(key);
    this.entries.push({ kind: "bus_bonus", cents: trip.bonusCents });
  }
}

describe("viagem de ônibus na rua", () => {
  let ledger: FakeLedger;
  let avatars: MemoryAvatarStore;
  let clock: Date;
  let app: Awaited<ReturnType<typeof buildApp>>;

  beforeEach(async () => {
    ledger = new FakeLedger();
    avatars = new MemoryAvatarStore();
    clock = t0;
    app = await buildApp(config, avatars, () => clock, null, ledger, null, () => 0.5, null, null, null, {
      store: new MemoryVehicleStore(),
      payer: ledger,
      bus: { trips: new MemoryBusTripStore(), payer: ledger },
    });
  });

  const auth = async (accountId: string) => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: "HS256" })
      .setSubject(accountId)
      .setIssuer("scc-gateway")
      .setAudience("scc-api")
      .setIssuedAt()
      .setExpirationTime("5m")
      .sign(new TextEncoder().encode(SECRET))}`,
  });

  const setup = async (balance = 1_000n) => {
    const me = randomUUID();
    ledger.balances.set(me, balance);
    const a = await avatars.create({
      ...newAvatar({ id: randomUUID(), accountId: me, rarity: "common", jobCode: "padeiro" }, t0),
      awakeSince: null,
    });
    return { me, a, h: await auth(me) };
  };

  const board = (avatarId: string, headers: Record<string, string>, payload = { line: "L1", from: 2, to: 7 }) =>
    app.inject({ method: "POST", url: `/v1/avatars/${avatarId}/bus/trips`, headers, payload });
  const arrive = (id: string, headers: Record<string, string>) =>
    app.inject({ method: "POST", url: `/v1/bus/trips/${id}/arrive`, headers });

  it("paga 1 THALER no embarque e ganha 1 THALER de bônus ao descer; repetir não paga de novo", async () => {
    const { me, a, h } = await setup();
    const key = { ...h, "idempotency-key": randomUUID() };
    let r = await board(a.id, key);
    expect(r.statusCode).toBe(201);
    expect(r.json()).toMatchObject({ trip: { line: "L1", from_stop: 2, to_stop: 7, fare_cents: "100", status: "riding" }, bonus_left_today: 5 });
    const trip = r.json().trip.id;
    // A mesma chave é a mesma viagem: cobra uma vez.
    expect((await board(a.id, key)).json().trip.id).toBe(trip);
    expect(ledger.balances.get(me)).toBe(900n);

    // Desceu logo: não vale.
    clock = new Date(t0.getTime() + 10 * SEC);
    r = await arrive(trip, h);
    expect(r.statusCode).toBe(409);
    expect(r.json().error.code).toBe("trip_too_short");

    clock = new Date(t0.getTime() + 90 * SEC);
    r = await arrive(trip, h);
    expect(r.statusCode).toBe(200);
    expect(r.json()).toMatchObject({ trip: { status: "done", bonus_cents: "100" }, bonus_left_today: 4 });
    expect(ledger.balances.get(me)).toBe(1_000n);
    await arrive(trip, h);
    expect(ledger.balances.get(me)).toBe(1_000n);
    expect(ledger.entries.map((e) => e.kind)).toEqual(["bus_fare", "bus_bonus"]);
  });

  it("até 5 viagens com bônus por dia na conta; a sexta só paga a passagem", async () => {
    const { me, a, h } = await setup();
    for (let i = 0; i < 6; i++) {
      clock = new Date(t0.getTime() + i * 120 * SEC);
      const trip = (await board(a.id, h)).json().trip.id;
      clock = new Date(clock.getTime() + 60 * SEC);
      const r = await arrive(trip, h);
      expect(r.json().trip.bonus_cents).toBe(i < 5 ? "100" : "0");
    }
    expect(ledger.balances.get(me)).toBe(1_000n - 100n);
  });

  it("mesmo ponto é 400; sem THALER é 409; viagem de outra conta é 404; o catálogo mostra os valores", async () => {
    const { a, h } = await setup(50n);
    expect((await board(a.id, h, { line: "L1", from: 3, to: 3 })).json().error.code).toBe("same_stop");
    const poor = await board(a.id, h);
    expect(poor.statusCode).toBe(409);
    expect(poor.json().error.code).toBe("insufficient_thaler");

    const rich = await setup();
    const trip = (await board(rich.a.id, rich.h)).json().trip.id;
    clock = new Date(t0.getTime() + 60 * SEC);
    expect((await arrive(trip, h)).statusCode).toBe(404);

    const cat = await app.inject({ url: "/v1/catalog/routine" });
    expect(cat.json().bus_trip).toEqual({ fare_cents: "100", bonus_cents: "100", bonus_per_day: 5, min_ride_s: 30, commute_window_min: 60 });
  });

  const work = (avatarId: string, headers: Record<string, string>) =>
    app.inject({ method: "POST", url: `/v1/avatars/${avatarId}/work`, headers, payload: { shift: 6, commute: "onibus" } });
  const ready = (avatarId: string, headers: Record<string, string>) =>
    app.inject({ url: `/v1/avatars/${avatarId}/bus/commute`, headers });

  it("a viagem que desceu há pouco é a ida ao trabalho de ônibus: o turno não cobra a tarifa, e a viagem vale uma vez", async () => {
    const { a, h } = await setup();
    expect((await ready(a.id, h)).json()).toEqual({ trip: null, window_min: 60 });
    const trip = (await board(a.id, h)).json().trip.id;
    clock = new Date(t0.getTime() + 90 * SEC);
    await arrive(trip, h);
    expect((await ready(a.id, h)).json().trip).toMatchObject({ id: trip, commute_shift_id: null });

    clock = new Date(t0.getTime() + 20 * 60 * SEC);
    const r = await work(a.id, h);
    expect(r.statusCode).toBe(201);
    expect(r.json().commute_bus_trip).toMatchObject({ id: trip, commute_shift_id: r.json().shift.id });
    expect((await avatars.listShifts(a.id, 1))[0]!.snapshot).toMatchObject({ commuteMode: "onibus", commuteCostCents: 0 });
    // Já serviu a este turno.
    expect((await ready(a.id, h)).json().trip).toBeNull();
  });

  it("sem viagem na última hora, o turno de ônibus cobra a tarifa do deslocamento", async () => {
    const { a, h } = await setup();
    const trip = (await board(a.id, h)).json().trip.id;
    clock = new Date(t0.getTime() + 90 * SEC);
    await arrive(trip, h);
    clock = new Date(t0.getTime() + 2 * 3_600 * SEC);
    const r = await work(a.id, h);
    expect(r.statusCode).toBe(201);
    expect(r.json().commute_bus_trip).toBeUndefined();
    expect((await avatars.listShifts(a.id, 1))[0]!.snapshot).toMatchObject({ commuteMode: "onibus", commuteCostCents: 300 });
  });

  it("o turno que não começa devolve a viagem", async () => {
    const { a, h } = await setup();
    const trip = (await board(a.id, h)).json().trip.id;
    clock = new Date(t0.getTime() + 90 * SEC);
    await arrive(trip, h);
    expect((await work(a.id, h)).statusCode).toBe(201);
    // Segundo turno junto: recusado, e a viagem (já usada) não volta; uma nova viagem fica livre de novo.
    const t2 = (await board(a.id, h)).json().trip.id;
    clock = new Date(clock.getTime() + 90 * SEC);
    await arrive(t2, h);
    const again = await work(a.id, h);
    expect(again.statusCode).toBeGreaterThanOrEqual(400);
    expect((await ready(a.id, h)).json().trip).toMatchObject({ id: t2, commute_shift_id: null });
  });

  it("viagem com mais de 2 h expira", async () => {
    const { a, h } = await setup();
    const trip = (await board(a.id, h)).json().trip.id;
    clock = new Date(t0.getTime() + 3 * 3_600 * SEC);
    const r = await arrive(trip, h);
    expect(r.statusCode).toBe(409);
    expect(r.json().error.code).toBe("trip_expired");
  });
});

describe.each([
  ["memória", () => new MemoryBusTripStore(), true],
  ["postgres", () => new PostgresBusTripStore(pool!), pool !== null],
] as [string, () => BusTripStore, boolean][])("store das viagens de ônibus (%s)", (_n, make, enabled) => {
  it.skipIf(!enabled)("o limite do bônus é atômico por conta e a chegada vale uma vez", async () => {
    const trips = make();
    const accountId = randomUUID();
    const avatar = { ...newAvatar({ id: randomUUID(), accountId, rarity: "common", jobCode: "padeiro" }, t0), awakeSince: null };
    const many = Array.from({ length: 8 }, () => newTrip({ id: randomUUID(), avatar, line: "L2", fromStop: 1, toStop: 4 }, t0));
    for (const t of many) await trips.create(t);
    const at = new Date(t0.getTime() + 60 * SEC);
    const done = await Promise.all(many.map((t) => trips.arrive(t.id, at, 100n, 5)));
    expect(done.filter((t) => t && t.bonusCents > 0n)).toHaveLength(5);
    expect(await trips.bonusesToday(accountId, "2026-12-08")).toBe(5);
    expect(await trips.arrive(many[0]!.id, at, 100n, 5)).toBeNull();
    expect(await trips.transition(many[0]!.id, "arrived", "done")).toBe(true);
    expect(await trips.transition(many[0]!.id, "arrived", "done")).toBe(false);
  });

  it.skipIf(!enabled)("a viagem vale como deslocamento de um turno só, mesmo com dois turnos juntos", async () => {
    const trips = make();
    const accountId = randomUUID();
    const avatar = { ...newAvatar({ id: randomUUID(), accountId, rarity: "common", jobCode: "padeiro" }, t0), awakeSince: null };
    const since = new Date(t0.getTime() - 60 * SEC);
    const riding = newTrip({ id: randomUUID(), avatar, line: "L1", fromStop: 0, toStop: 1 }, t0);
    await trips.create(riding);
    // Ainda no ônibus: não vale.
    expect(await trips.commuteReady(avatar.id, since)).toBeNull();
    await trips.arrive(riding.id, new Date(t0.getTime() + 60 * SEC), 100n, 5);
    expect((await trips.commuteReady(avatar.id, since))?.id).toBe(riding.id);
    // Janela vencida: não vale.
    expect(await trips.commuteReady(avatar.id, new Date(t0.getTime() + 120 * SEC))).toBeNull();

    const [s1, s2] = [randomUUID(), randomUUID()];
    const got = await Promise.all([trips.claimForCommute(avatar.id, since, s1), trips.claimForCommute(avatar.id, since, s2)]);
    expect(got.filter(Boolean)).toHaveLength(1);
    const winner = got.find(Boolean)!.commuteShiftId!;
    expect(await trips.commuteReady(avatar.id, since)).toBeNull();
    await trips.releaseCommute(winner);
    expect((await trips.commuteReady(avatar.id, since))?.id).toBe(riding.id);
  });
});
