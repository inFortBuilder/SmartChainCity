import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';
import { SignJWT } from 'jose';
import { Pool } from 'pg';
import { afterAll, beforeEach, describe, expect, it } from 'vitest';

import { buildApp } from '../src/app.js';
import { loadConfig } from '../src/config.js';
import { newAvatar } from '../src/domain/avatar.js';
import { professions } from '../src/domain/catalog.js';
import {
  type EventGroup,
  type GamePassPayer,
  type GamePassStore,
  SEED_DATED_EVENTS,
  SEED_EVENT_GROUPS,
  SEED_SEASONS,
  MAX_EVENT_FACTOR,
  type DatedEvent,
  datedEventAt,
  datedEventJobs,
  datedFactor,
  replaceDatedEvents,
  validateDatedEvents,
  PASS_LEVEL_CAP,
  type Season,
  checkPassUpgrade,
  checkShopBuy,
  onSale,
  eventAt,
  eventFactor,
  eventGroups,
  eventOfWeek,
  eventsOrigin,
  perks,
  replaceEventGroups,
  replaceSeasons,
  seasonAt,
  seasonList,
  validateEventGroups,
  validateSeasons,
  weekOf,
} from '../src/domain/events.js';
import { fetchCmsDatedEvents, fetchCmsEventGroups, fetchCmsSeasons } from '../src/infra/cms-catalog.js';
import { DAMAGE_CHANCE, draw, settle, startShift } from '../src/domain/shift.js';
import { PostgresGamePassStore } from '../src/infra/db/postgres-gamepass-store.js';
import { MemoryAvatarStore } from '../src/infra/memory-store.js';
import { MemoryGamePassStore } from '../src/infra/memory-gamepass-store.js';

const SECRET = 'segredo-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const INTERNAL = 'chave-interna-de-teste-com-mais-de-32-caracteres'; // gitleaks:allow (só no teste)
const config = loadConfig({ NODE_ENV: 'test', JWT_SECRET: SECRET, INTERNAL_TOKEN: INTERNAL });
const WEEK = 7 * 86_400_000;
/** Sábado da semana 0 (16 a 22/11/2026): evento do grupo Comida. */
const t0 = new Date('2026-11-21T08:00:00Z');
const WEI = 10n ** 18n;
const code = (fn: () => unknown) => {
  try {
    fn();
  } catch (error) {
    return (error as { code?: string }).code;
  }
  return null;
};

describe('eventos semanais', () => {
  it('as 44 profissões estão num grupo só', () => {
    const all = eventGroups().flatMap((g) => [...g.jobs]);
    expect(all.sort()).toEqual(professions().map((p) => p.code).sort());
  });

  it('semana ISO desde 16/11/2026; os grupos se revezam e o nome gira', () => {
    expect(weekOf(t0)).toBe(0);
    expect(weekOf(new Date('2026-11-23T00:00:00Z'))).toBe(1);
    expect(weekOf(new Date('2026-11-15T23:59:59Z'))).toBe(-1);
    expect([0, 1, 2, 3, 4].map((w) => eventOfWeek(w).group)).toEqual(['comida', 'saude', 'lazer', 'cidade', 'comida']);
    expect(eventOfWeek(0).name).toBe('Evento gastronômico');
    expect(eventOfWeek(4).name).toBe('Agroweek');
    expect(eventOfWeek(-1).group).toBe('cidade');
    expect(eventAt(t0)).toMatchObject({ startsAt: new Date('2026-11-16T00:00:00Z'), endsAt: new Date('2026-11-23T00:00:00Z') });
    expect(eventFactor('padeiro', t0)).toBe(1.2);
    expect(eventFactor('medico', t0)).toBe(1);
    expect(eventFactor('medico', new Date(t0.getTime() + WEEK))).toBe(1.2);
  });

  it('o turno que começa na semana do evento ganha 1,2×; o GamePass corta a chance de dano', () => {
    const baker = newAvatar({ id: randomUUID(), accountId: randomUUID(), rarity: 'common', jobCode: 'padeiro' }, t0);
    const nurse = { ...baker, jobCode: 'enfermeira' };
    const seed = 'cd'.repeat(32);
    const id = randomUUID();
    const a = settle(startShift(baker, { id, hours: 6, hoursToday: 0, running: false, seed }, t0).shift);
    const b = settle(startShift(nurse, { id, hours: 6, hoursToday: 0, running: false, seed }, t0).shift);
    expect(a.factors.event).toBe(1.2);
    expect(b.factors.event).toBe(1);

    // Uma semente com sorteio de dano entre 2,5% e 5%: sem GamePass dá dano; com nível 5 (corte de 50%), não.
    let s = '';
    for (let i = 0; i < 20_000 && !s; i++) {
      const candidate = i.toString(16).padStart(64, '0');
      const d = draw(candidate, id, 'damage');
      if (d >= DAMAGE_CHANCE / 2 && d < DAMAGE_CHANCE) s = candidate;
    }
    const plain = settle(startShift(baker, { id, hours: 6, hoursToday: 0, running: false, seed: s }, t0).shift);
    const vip = settle(startShift(baker, { id, hours: 6, hoursToday: 0, running: false, seed: s, damageCut: perks(seasonAt(t0), 5).damageCut }, t0).shift);
    expect(plain.damaged).toBe(true);
    expect(vip.damaged).toBe(false);
    // Turno de antes dos eventos (sem o campo no retrato): fator 1.
    const old = startShift(baker, { id, hours: 6, hoursToday: 0, running: false, seed }, t0).shift;
    expect(settle({ ...old, snapshot: { ...old.snapshot, event: undefined } }).factors.event).toBe(1);
  });
});

describe('eventos de data marcada', () => {
  const natal = new Date('2026-12-22T15:00:00Z');
  const carnaval = new Date('2027-02-08T15:00:00Z');
  const group = (code: string) => SEED_EVENT_GROUPS.find((g) => g.code === code)!;

  it('o seed traz o Natal de 2026 (todas as profissões) e o Carnaval de 2027 (comida e lazer)', () => {
    expect(SEED_DATED_EVENTS.map((e) => e.code)).toEqual(['natal-2026', 'carnaval-2027']);
    expect(datedEventAt(natal)?.code).toBe('natal-2026');
    expect(datedEventAt(new Date('2026-12-27T03:00:00Z'))).toBeNull(); // o fim fica fora
    expect(datedEventAt(new Date('2026-12-20T02:59:59Z'))).toBeNull(); // 23:59 de 19/12 em Brasília
    expect(datedEventJobs(datedEventAt(natal)!)).toBe('all');
    const jobs = datedEventJobs(datedEventAt(carnaval)!) as string[];
    expect(new Set(jobs)).toEqual(new Set([...group('comida').jobs, ...group('lazer').jobs]));
  });

  it('o fator vale para as profissões do evento e multiplica o da semana, até ×1,5', () => {
    expect(datedFactor('pedreiro', natal)).toBe(1.1);
    expect(datedFactor('pedreiro', carnaval)).toBe(1);
    expect(datedFactor('padeiro', carnaval)).toBe(1.15);
    // Fora de evento de data, o de sempre (o da semana).
    expect(datedFactor('padeiro', t0)).toBe(1);
    expect(eventFactor('padeiro', t0)).toBe(1.2);
    // No Natal, a profissão do grupo da semana ganha os dois: 1,2 × 1,1 = 1,32; a de fora, só o Natal.
    const w = eventAt(natal);
    const inWeek = w.jobs[0]!;
    const outWeek = professions().find((p) => !w.jobs.includes(p.code))!.code;
    expect(eventFactor(inWeek, natal)).toBe(Math.round(w.factor * 1.1 * 10_000) / 10_000);
    expect(eventFactor(outWeek, natal)).toBe(1.1);
    // O teto: um evento de data de ×1,5 com a semana de ×1,2 fica em ×1,5.
    const big: DatedEvent = { ...SEED_DATED_EVENTS[0]!, factor: 1.5 };
    try {
      replaceDatedEvents([big], 'cms');
      expect(eventFactor(inWeek, natal)).toBe(MAX_EVENT_FACTOR);
    } finally {
      replaceDatedEvents(SEED_DATED_EVENTS, 'seed');
    }
  });

  it('dado quebrado não entra: sobreposição, datas, fator, profissão e grupo desconhecidos; a lista vazia vale', () => {
    const groups = SEED_EVENT_GROUPS.map((g) => g.code);
    const base = SEED_DATED_EVENTS[0]!;
    const msg = (list: DatedEvent[]) => {
      try {
        validateDatedEvents(list, groups);
        return null;
      } catch (e) {
        return (e as Error).message;
      }
    };
    expect(msg([base, { ...base, code: 'outro', startsAt: new Date('2026-12-25T00:00:00Z') }])).toMatch(/começa antes/);
    expect(msg([{ ...base, endsAt: base.startsAt }])).toMatch(/datas/);
    expect(msg([{ ...base, factor: 2.5 }])).toMatch(/fator/);
    expect(msg([{ ...base, jobs: ['astronauta-lunar'] }])).toMatch(/profissão/);
    expect(msg([{ ...base, groups: ['praia'] }])).toMatch(/grupo/);
    expect(msg([base, { ...base }])).toMatch(/repetido/);
    expect(msg([])).toBeNull();
  });

  it('lê o que o Strapi publica', async () => {
    const respond = (data: unknown) => (async () => new Response(JSON.stringify({ data }), { status: 200 })) as unknown as typeof fetch;
    const list = await fetchCmsDatedEvents(
      'http://cms.test/',
      respond(SEED_DATED_EVENTS.map((e) => ({ ...e, startsAt: e.startsAt.toISOString(), endsAt: e.endsAt.toISOString(), factor: '1.2', jobs: null }))),
    );
    expect(list[0]).toMatchObject({ code: 'natal-2026', factor: 1.2, jobs: [] });
    await expect(fetchCmsDatedEvents('http://cms.test', (async () => new Response('', { status: 500 })) as unknown as typeof fetch)).rejects.toThrow(/500/);
  });

  it('o calendário público traz o evento de data e o fator da profissão', async () => {
    const app = await buildApp(config, new MemoryAvatarStore(), () => natal);
    const r = (await app.inject({ method: 'GET', url: '/v1/events?job=pedreiro' })).json();
    expect(r.dated.current).toMatchObject({ code: 'natal-2026', label: 'Natal na cidade', factor: 1.1, all_jobs: true });
    expect(r.dated.next.map((e: { code: string }) => e.code)).toEqual(['carnaval-2027']);
    expect(r.job).toMatchObject({ code: 'pedreiro', dated: 1.1 });
    const before = (await (await buildApp(config, new MemoryAvatarStore(), () => t0)).inject({ method: 'GET', url: '/v1/events' })).json();
    expect(before.dated).toMatchObject({ current: null, origin: 'seed' });
    expect(before.dated.next.map((e: { code: string }) => e.code)).toEqual(['natal-2026', 'carnaval-2027']);
  });
});

describe('loja da temporada', () => {
  const s1 = SEED_SEASONS[0]!;
  const natal = new Date('2026-12-22T15:00:00Z');

  it('o seed traz as luvas (a temporada toda), o gorro (Natal) e o confete (Carnaval)', () => {
    expect(s1.shop.map((i) => [i.code, i.event])).toEqual([
      ['luvas-t1', null],
      ['gorro-natal-2026', 'natal-2026'],
      ['confete-carnaval-2027', 'carnaval-2027'],
    ]);
    const gorro = s1.shop[1]!;
    expect(onSale(s1.shop[0]!, t0)).toBe(true);
    expect(onSale(gorro, t0)).toBe(false);
    expect(onSale(gorro, natal)).toBe(true);
  });

  it('compra: temporada aberta, item que existe, uma vez, e o de evento só no evento', () => {
    expect(checkShopBuy(s1, 'luvas-t1', [], t0).wei).toBe(3n * WEI);
    expect(code(() => checkShopBuy(null, 'luvas-t1', [], t0))).toBe('no_season');
    expect(code(() => checkShopBuy(s1, 'nada', [], t0))).toBe('not_found');
    expect(code(() => checkShopBuy(s1, 'luvas-t1', ['luvas-t1'], t0))).toBe('item_owned');
    expect(code(() => checkShopBuy(s1, 'gorro-natal-2026', [], t0))).toBe('not_on_sale');
    expect(checkShopBuy(s1, 'gorro-natal-2026', [], natal).wei).toBe(2n * WEI);
  });

  it('os itens comprados somam aos do GamePass, com os tetos; sem nível também valem', () => {
    expect(perks(s1, 0, ['luvas-t1'])).toMatchObject({ damageCut: 0.03, earnBonus: 0 });
    expect(perks(s1, 0, ['gorro-natal-2026']).earnBonus).toBe(0.01);
    // Nível 5: −55% de dano e +10%; com as luvas e o gorro, −58% e +11%.
    expect(perks(s1, 5, ['luvas-t1', 'gorro-natal-2026'])).toMatchObject({ damageCut: 0.58, earnBonus: 0.11 });
    // Os tetos: com itens a mais, fica em 60% e 15%.
    const big = { ...s1, shop: [...s1.shop, { code: 'x', label: 'X', effect: 'damage' as const, value: 0.1, priceScity: 1, event: null }, { code: 'y', label: 'Y', effect: 'earn' as const, value: 0.1, priceScity: 1, event: null }] };
    expect(perks(big, 5, ['x', 'y', 'luvas-t1'])).toMatchObject({ damageCut: 0.6, earnBonus: 0.15 });
    expect(perks(null, 5, ['luvas-t1'])).toMatchObject({ damageCut: 0, earnBonus: 0 });
  });

  it('dado quebrado na loja não entra', () => {
    const msg = (shop: Season['shop']) => {
      try {
        validateSeasons([{ ...s1, shop }]);
        return null;
      } catch (e) {
        return (e as Error).message;
      }
    };
    const ok = s1.shop[0]!;
    expect(msg([{ ...ok, code: 'adesivo-t1' }])).toMatch(/repetido/); // o mesmo código de um item do GamePass
    expect(msg([{ ...ok, priceScity: 0 }])).toMatch(/preço/);
    expect(msg([{ ...ok, value: 0.5 }])).toMatch(/valor/);
    expect(msg([{ ...ok, effect: 'voar' as never }])).toMatch(/efeito/);
    expect(msg([])).toBeNull();
  });
});

describe('GamePass', () => {
  it('temporada 1 aberta por 12 semanas; subir paga só a diferença; cada nível corta 10%', () => {
    expect(seasonAt(t0)!.code).toBe('s1');
    expect(seasonAt(new Date(seasonList()[0]!.endsAt.getTime()))).toBeNull();
    expect(checkPassUpgrade(0, 3, seasonAt(t0)).wei).toBe(15n * WEI);
    expect(checkPassUpgrade(3, 5, seasonAt(t0)).wei).toBe(10n * WEI);
    expect(code(() => checkPassUpgrade(3, 3, seasonAt(t0)))).toBe('level_owned');
    expect(code(() => checkPassUpgrade(0, 6, seasonAt(t0)))).toBe('invalid_level');
    expect(code(() => checkPassUpgrade(0, 1, null))).toBe('no_season');
    // O troféu (nível 4) corta mais 5%; os itens de ganho somam 2% + 3% + 5%.
    const s1 = seasonAt(t0);
    expect([0, 1, 3, 4, 5, 9].map((l) => perks(s1, l).damageCut)).toEqual([0, 0.1, 0.3, 0.45, 0.55, 0.55]);
    expect([0, 1, 2, 3, 5].map((l) => perks(s1, l).earnBonus)).toEqual([0, 0, 0.02, 0.05, 0.1]);
    expect(perks(null, 5)).toMatchObject({ damageCut: 0, earnBonus: 0 });
  });

  it('itens sazonais: o bônus de ganho entra no turno e some fora da temporada', () => {
    const baker = newAvatar({ id: randomUUID(), accountId: randomUUID(), rarity: 'common', jobCode: 'padeiro' }, t0);
    const id = randomUUID();
    const seed = 'ab'.repeat(32);
    const plain = settle(startShift(baker, { id, hours: 6, hoursToday: 0, running: false, seed }, t0).shift);
    const bonus = settle(startShift(baker, { id, hours: 6, hoursToday: 0, running: false, seed, earnBonus: 0.1 }, t0).shift);
    expect(bonus.factors.items).toBe(1.1);
    expect(Number(bonus.thalerCents)).toBeCloseTo(Number(plain.thalerCents) * 1.1, -1);
    // Depois da temporada 1, nada de itens.
    expect(perks(seasonAt(new Date('2027-03-01T00:00:00Z')), 5).earnBonus).toBe(0);
  });
});

const url = process.env.TEST_DATABASE_URL;
const pool = url ? new Pool({ connectionString: url, max: 5 }) : null;
afterAll(() => pool?.end());

describe.each([
  ['memória', () => new MemoryGamePassStore(), true],
  ['postgres', () => new PostgresGamePassStore(pool!), pool !== null],
] as [string, () => GamePassStore, boolean][])('store do GamePass (%s)', (_n, make, enabled) => {
  it.skipIf(!enabled)('o nível sobe uma vez a partir do esperado', async () => {
    const s = make();
    const me = randomUUID();
    expect(await s.level(me, 's1')).toBe(0);
    const first = await Promise.all([s.setLevel(me, 's1', 0, 2, t0), s.setLevel(me, 's1', 0, 3, t0)]);
    expect(first.filter(Boolean)).toHaveLength(1);
    const now = await s.level(me, 's1');
    expect(await s.setLevel(me, 's1', now, 5, t0)).toBe(true);
    expect(await s.setLevel(me, 's1', now, 4, t0)).toBe(false);
    expect(await s.level(me, 's1')).toBe(5);
    expect(await s.level(me, 's2')).toBe(0);
  });

  it.skipIf(!enabled)('temporada do Strapi com mais níveis: o banco aceita até o teto (PASS_LEVEL_CAP)', async () => {
    const s = make();
    const me = randomUUID();
    expect(await s.setLevel(me, 's-longa', 0, 8, t0)).toBe(true);
    expect(await s.setLevel(me, 's-longa', 8, PASS_LEVEL_CAP, t0)).toBe(true);
    expect(await s.level(me, 's-longa')).toBe(PASS_LEVEL_CAP);
  });
});

class FakePayer implements GamePassPayer {
  scity = new Map<string, bigint>();
  keys = new Set<string>();
  async chargePass(i: { key: string; accountId: string; wei: bigint }) {
    if (this.keys.has(i.key)) return;
    const b = this.scity.get(i.accountId) ?? 0n;
    if (b < i.wei) throw new AppError('insufficient_scity', 'SCITY insuficiente.', 409);
    this.scity.set(i.accountId, b - i.wei);
    this.keys.add(i.key);
  }
  async chargeShopItem(i: { key: string; accountId: string; wei: bigint }) {
    return this.chargePass(i);
  }
}

describe('API dos eventos e do GamePass', () => {
  let payer: FakePayer;
  let avatars: MemoryAvatarStore;
  let app: Awaited<ReturnType<typeof buildApp>>;

  beforeEach(async () => {
    payer = new FakePayer();
    avatars = new MemoryAvatarStore();
    app = await buildApp(config, avatars, () => t0, null, null, null, () => 0.5, null, null, null, null, { store: new MemoryGamePassStore(), payer });
  });

  const auth = async (accountId: string) => ({
    authorization: `Bearer ${await new SignJWT({})
      .setProtectedHeader({ alg: 'HS256' })
      .setSubject(accountId)
      .setIssuer('scc-gateway')
      .setAudience('scc-api')
      .setIssuedAt()
      .setExpirationTime('5m')
      .sign(new TextEncoder().encode(SECRET))}`,
  });

  it('temporada de 8 níveis (CMS): compra o nível 8 e recusa o 9', async () => {
    try {
      replaceSeasons([{ ...SEED_SEASONS[0]!, maxLevel: 8, damageCutPerLevel: 0.05 }], 'cms', t0);
      const me = randomUUID();
      const h = await auth(me);
      payer.scity.set(me, 100n * WEI);
      const eight = await app.inject({ method: 'POST', url: '/v1/gamepass', headers: h, payload: { level: 8 } });
      expect(eight.json()).toMatchObject({ level: 8, wei: (40n * WEI).toString() });
      const nine = await app.inject({ method: 'POST', url: '/v1/gamepass', headers: h, payload: { level: 9 } });
      expect(nine.json().error.code).toBe('invalid_level');
      expect((await app.inject({ url: '/v1/gamepass', headers: h })).json()).toMatchObject({ level: 8, max_level: 8 });
    } finally {
      replaceSeasons(SEED_SEASONS, 'seed', t0);
    }
  });

  it.skipIf(!pool)('nível 8 no Postgres pela API', async () => {
    const pg = await buildApp(config, avatars, () => t0, null, null, null, () => 0.5, null, null, null, null, { store: new PostgresGamePassStore(pool!), payer });
    try {
      replaceSeasons([{ ...SEED_SEASONS[0]!, maxLevel: 8, damageCutPerLevel: 0.05 }], 'cms', t0);
      const me = randomUUID();
      payer.scity.set(me, 100n * WEI);
      const r = await pg.inject({ method: 'POST', url: '/v1/gamepass', headers: await auth(me), payload: { level: 8 } });
      expect(r.statusCode).toBe(200);
      expect(r.json().level).toBe(8);
    } finally {
      replaceSeasons(SEED_SEASONS, 'seed', t0);
    }
  });

  it('calendário dos eventos, compra do GamePass em degraus e o corte de dano no turno', async () => {
    const ev = (await app.inject({ url: '/v1/events' })).json();
    expect(ev.current).toMatchObject({ group: 'comida', name: 'Evento gastronômico', factor: 1.2 });
    expect(ev.next.map((e: { group: string }) => e.group)).toEqual(['saude', 'lazer', 'cidade']);

    const me = randomUUID();
    const h = await auth(me);
    payer.scity.set(me, 30n * WEI);
    expect((await app.inject({ url: '/v1/gamepass', headers: h })).json()).toMatchObject({ season: { code: 's1' }, level: 0, damage_cut: 0 });
    const two = await app.inject({ method: 'POST', url: '/v1/gamepass', headers: h, payload: { level: 2 } });
    expect(two.json()).toMatchObject({ level: 2, wei: (10n * WEI).toString(), damage_cut: 0.2, earn_bonus: 0.02 });
    const five = await app.inject({ method: 'POST', url: '/v1/gamepass', headers: h, payload: { level: 5 } });
    expect(five.json()).toMatchObject({ level: 5, wei: (15n * WEI).toString() });
    expect(payer.scity.get(me)).toBe(5n * WEI);
    const view = (await app.inject({ url: '/v1/gamepass', headers: h })).json();
    expect(view.items.every((i: { unlocked: boolean }) => i.unlocked)).toBe(true);
    expect(view).toMatchObject({ origin: 'seed', max_level: 5, damage_cut: 0.55, earn_bonus: 0.1 });
    expect(view.items.find((i: { code: string }) => i.code === 'placa-t1')).toMatchObject({ effect: 'earn', value: 0.05 });
    expect((await app.inject({ method: 'POST', url: '/v1/gamepass', headers: h, payload: { level: 5 } })).json().error.code).toBe('level_owned');

    const poor = randomUUID();
    const nope = await app.inject({ method: 'POST', url: '/v1/gamepass', headers: await auth(poor), payload: { level: 1 } });
    expect(nope.json().error.code).toBe('insufficient_scity');

    // Loja da temporada: as luvas (3 SCITY) a qualquer hora; o gorro só no Natal.
    payer.scity.set(me, payer.scity.get(me)! + 3n * WEI);
    const gorro = await app.inject({ method: 'POST', url: '/v1/gamepass/shop/gorro-natal-2026', headers: h });
    expect(gorro.json().error.code).toBe('not_on_sale');
    const luvas = await app.inject({ method: 'POST', url: '/v1/gamepass/shop/luvas-t1', headers: h });
    expect(luvas.statusCode).toBe(201);
    expect(luvas.json()).toMatchObject({ item: { code: 'luvas-t1', owned: true }, wei: (3n * WEI).toString(), damage_cut: 0.58 });
    expect((await app.inject({ method: 'POST', url: '/v1/gamepass/shop/luvas-t1', headers: h })).json().error.code).toBe('item_owned');
    expect(payer.scity.get(me)).toBe(5n * WEI);
    const withShop = (await app.inject({ url: '/v1/gamepass', headers: h })).json();
    expect(withShop.damage_cut).toBe(0.58);
    expect(withShop.shop.find((i: { code: string }) => i.code === 'luvas-t1')).toMatchObject({ owned: true, on_sale: true, price_wei: (3n * WEI).toString() });
    expect(withShop.shop.find((i: { code: string }) => i.code === 'gorro-natal-2026')).toMatchObject({ owned: false, on_sale: false });

    // O turno de quem tem o nível 5 leva o corte no retrato.
    const a = await avatars.create(newAvatar({ id: randomUUID(), accountId: me, rarity: 'common', jobCode: 'padeiro' }, t0));
    const work = await app.inject({ method: 'POST', url: `/v1/avatars/${a.id}/work`, headers: h, payload: { shift: 6 } });
    expect(work.statusCode).toBe(201);
    const [shift] = await avatars.listShifts(a.id, 1);
    expect(shift!.snapshot).toMatchObject({ event: 1.2, damageCut: 0.58, items: 1.1 });
  });
});

describe('eventos e temporadas vindos do Strapi', () => {
  const group = (over: Partial<EventGroup> = {}): EventGroup => ({
    code: 'g',
    label: 'G',
    order: 0,
    factor: 1.2,
    jobs: ['padeiro'],
    events: ['Feira'],
    ...over,
  });
  const season = (over: Partial<Season> = {}): Season => ({
    ...SEED_SEASONS[0]!,
    ...over,
  });
  const restore = () => {
    replaceEventGroups(SEED_EVENT_GROUPS, 'seed');
    replaceSeasons(SEED_SEASONS, 'seed', t0);
    replaceDatedEvents(SEED_DATED_EVENTS, 'seed');
  };

  it('dado quebrado não entra', () => {
    const msg = (fn: () => unknown) => {
      try {
        fn();
      } catch (error) {
        return (error as Error).message;
      }
      return null;
    };
    expect(msg(() => validateEventGroups([group({ jobs: ['inexistente'] })]))).toMatch(/profissão desconhecida/);
    expect(msg(() => validateEventGroups([group(), group({ code: 'h', order: 1 })]))).toMatch(/padeiro está em g e em h/);
    expect(msg(() => validateEventGroups([group({ factor: 3 })]))).toMatch(/fator/);
    expect(msg(() => validateEventGroups([]))).toMatch(/nenhum grupo/);
    const s1 = season();
    const s2 = season({ code: 's2', startsAt: new Date(s1.endsAt.getTime() - 1000), endsAt: new Date(s1.endsAt.getTime() + 84 * 86_400_000) });
    expect(msg(() => validateSeasons([s1, s2]))).toMatch(/começa antes de s1 acabar/);
    const greedy = season({ items: [{ level: 1, code: 'x', label: 'X', effect: 'earn', value: 0.1 }, { level: 2, code: 'y', label: 'Y', effect: 'earn', value: 0.1 }] });
    expect(msg(() => validateSeasons([greedy]))).toMatch(/mais de 15%/);
    expect(msg(() => validateSeasons([season({ items: [{ level: 9, code: 'z', label: 'Z', effect: 'earn', value: 0.01 }] })]))).toMatch(/fora dos níveis/);
  });

  it('a temporada aberta não some nem muda de datas', () => {
    try {
      const later = season({ code: 's1', startsAt: new Date('2026-12-01T00:00:00Z'), endsAt: new Date('2027-03-01T00:00:00Z') });
      expect(() => replaceSeasons([later], 'cms', t0)).toThrow(/temporada aberta s1/);
      expect(() => replaceSeasons([season({ code: 'outra' })], 'cms', t0)).toThrow(/temporada aberta s1/);
      // Mudar preço e itens da temporada aberta pode (vale para quem subir de nível depois).
      replaceSeasons([season({ levelPriceScity: 7 })], 'cms', t0);
      expect(checkPassUpgrade(0, 1, seasonAt(t0)).wei).toBe(7n * WEI);
      expect(eventsOrigin().seasons).toBe('cms');
    } finally {
      restore();
    }
  });

  it('lê o que o Strapi publica e troca o calendário', async () => {
    const respond = (data: unknown) => (async () => new Response(JSON.stringify({ data }), { status: 200 })) as unknown as typeof fetch;
    const groups = await fetchCmsEventGroups(
      'http://cms.test/',
      respond(SEED_EVENT_GROUPS.map((g) => ({ ...g, factor: g.code === 'comida' ? '1.5' : String(g.factor) }))),
    );
    const seasons = await fetchCmsSeasons(
      'http://cms.test',
      respond(SEED_SEASONS.map((x) => ({ ...x, startsAt: x.startsAt.toISOString(), endsAt: x.endsAt.toISOString(), damageCutPerLevel: '0.08' }))),
    );
    try {
      replaceEventGroups(groups, 'cms');
      replaceSeasons(seasons, 'cms', t0);
      expect(eventFactor('padeiro', t0)).toBe(1.5);
      expect(perks(seasonAt(t0), 1).damageCut).toBe(0.08);
      expect(eventsOrigin()).toEqual({ groups: 'cms', seasons: 'cms', dated: 'seed' });
    } finally {
      restore();
    }
    await expect(fetchCmsSeasons('http://cms.test', (async () => new Response('', { status: 500 })) as unknown as typeof fetch)).rejects.toThrow(/500/);
  });
});
