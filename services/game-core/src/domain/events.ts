import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

import { AppError } from '@scc/shared';

import { profession } from './catalog.js';

/**
 * Eventos semanais por profissão e GamePass da temporada (E3.10; GDD §8, doc 04 §4 e §8).
 *
 * Do GDD e do doc 04:
 * - Toda semana um grupo de profissões recebe bônus, para equilibrar o valor das raridades.
 * - O bônus entra no ganho do turno como `fator_evento_semanal`.
 * - GamePass sazonal com níveis, pago em SCITY (sink): reduz o risco de desastre e dá itens exclusivos.
 *
 * Os grupos de evento e as temporadas moram no Strapi (tipos `event-group` e `season`), com o seed em
 * `cms-strapi/seed/eventos.json` e `temporadas.json`. O seed vale até o Strapi responder, e se ele cair; a
 * publicação no CMS chega pelo webhook, sem deploy. Dado quebrado não entra: o jogo segue com o anterior.
 *
 * Regras fixas do jogo (o CMS não muda):
 * - A semana é a ISO (segunda a domingo, UTC), contada de 16/11/2026. Os grupos se revezam pela ordem, um
 *   por semana, e o nome do evento gira na lista do grupo. O fator vale para o turno que começa na semana.
 * - Itens sazonais (os do GamePass) valem só na temporada: `earn` soma ao ganho do turno, `damage` corta
 *   mais a chance de dano, `cosmetic` só aparece. Tetos: +15% de ganho e 60% de corte de dano.
 * - Loja da temporada: itens sazonais comprados em SCITY (queima, `burn/season_shop`), fora dos níveis do
 *   GamePass. Valem só na temporada, com os mesmos efeitos e os mesmos tetos dos itens do GamePass (os dois
 *   somados). Um item com `event` só é vendido durante aquele evento de data marcada (o gorro no Natal).
 *   Cada item é comprado uma vez por temporada.
 * - Eventos de data marcada (Natal, Carnaval): datas fixas da cidade, no Strapi (tipo `dated-event`) com o
 *   seed em `cms-strapi/seed/datas.json`. O fator vale para as profissões do evento (as de `jobs` mais as dos
 *   `groups`; as duas vazias = todas) no turno que começa dentro das datas, e multiplica o da semana. Os dois
 *   juntos ficam em até ×1,5 (`MAX_EVENT_FACTOR`, premissa). Um evento de data por vez.
 */
const WEEK = 7 * 86_400_000;
/** Segunda-feira, 00:00 UTC, de uma semana de referência: as semanas contam a partir dela. */
const EPOCH = Date.UTC(2026, 10, 16);
const WEI = 10n ** 18n;
export const MAX_EARN_BONUS = 0.15;
export const MAX_DAMAGE_CUT = 0.6;
/** Maior nível que uma temporada pode ter (o banco confere o mesmo teto em `game_pass`). */
export const PASS_LEVEL_CAP = 10;
/** Teto do evento da semana × o de data marcada, no turno (premissa). */
export const MAX_EVENT_FACTOR = 1.5;

export interface EventGroup {
  code: string;
  label: string;
  order: number;
  factor: number;
  jobs: string[];
  events: string[];
}

export type ItemEffect = 'cosmetic' | 'earn' | 'damage';

export interface SeasonItem {
  level: number;
  code: string;
  label: string;
  effect: ItemEffect;
  value: number;
}

/** Item da loja da temporada: comprado em SCITY, vale até o fim da temporada. */
export interface SeasonShopItem {
  code: string;
  label: string;
  effect: ItemEffect;
  value: number;
  /** SCITY (inteiro). */
  priceScity: number;
  /** Evento de data marcada em que o item está à venda (null: a temporada toda). */
  event: string | null;
}

export interface Season {
  code: string;
  label: string;
  startsAt: Date;
  endsAt: Date;
  maxLevel: number;
  /** SCITY por nível (inteiro). */
  levelPriceScity: number;
  damageCutPerLevel: number;
  items: SeasonItem[];
  /** Loja da temporada (pode ser vazia). */
  shop: SeasonShopItem[];
}

export interface DatedEvent {
  code: string;
  label: string;
  description: string | null;
  startsAt: Date;
  endsAt: Date;
  factor: number;
  /** Profissões do evento; com `groups`, a soma das duas. As duas vazias: todas as profissões. */
  jobs: string[];
  /** Grupos de evento (eventos.json) cujas profissões entram. */
  groups: string[];
}

// ---------------------------------------------------------------- conferência

const bad = (what: string) => new Error(`Eventos: ${what}`);

/** Confere os grupos: códigos e ordens únicos, fator de 1 a 2, profissões que existem e em um grupo só. */
export function validateEventGroups(list: EventGroup[]): EventGroup[] {
  if (!list.length) throw bad('nenhum grupo de evento');
  const codes = new Set<string>();
  const orders = new Set<number>();
  const jobs = new Map<string, string>();
  for (const g of list) {
    if (codes.has(g.code)) throw bad(`grupo repetido ${g.code}`);
    if (orders.has(g.order)) throw bad(`ordem repetida ${g.order} em ${g.code}`);
    codes.add(g.code);
    orders.add(g.order);
    if (!(g.factor >= 1 && g.factor <= 2)) throw bad(`${g.code}: fator ${g.factor} fora de 1 a 2`);
    if (!g.events.length || g.events.some((e) => typeof e !== 'string' || !e.trim())) throw bad(`${g.code}: sem nomes de evento`);
    if (!g.jobs.length) throw bad(`${g.code}: sem profissões`);
    for (const j of g.jobs) {
      if (!profession(j)) throw bad(`${g.code}: profissão desconhecida ${j}`);
      if (jobs.has(j)) throw bad(`${j} está em ${jobs.get(j)} e em ${g.code}`);
      jobs.set(j, g.code);
    }
  }
  return [...list].sort((a, b) => a.order - b.order);
}

/** Confere as temporadas: datas sem sobreposição, níveis, itens e os tetos dos efeitos. */
export function validateSeasons(list: Season[]): Season[] {
  const sorted = [...list].sort((a, b) => a.startsAt.getTime() - b.startsAt.getTime());
  const codes = new Set<string>();
  for (const [i, s] of sorted.entries()) {
    if (codes.has(s.code)) throw bad(`temporada repetida ${s.code}`);
    codes.add(s.code);
    if (Number.isNaN(s.startsAt.getTime()) || Number.isNaN(s.endsAt.getTime()) || s.endsAt <= s.startsAt) {
      throw bad(`${s.code}: datas inválidas`);
    }
    const prev = sorted[i - 1];
    if (prev && s.startsAt < prev.endsAt) throw bad(`${s.code} começa antes de ${prev.code} acabar`);
    if (!Number.isInteger(s.maxLevel) || s.maxLevel < 1 || s.maxLevel > PASS_LEVEL_CAP) throw bad(`${s.code}: nível máximo inválido`);
    if (!Number.isInteger(s.levelPriceScity) || s.levelPriceScity < 1) throw bad(`${s.code}: preço por nível inválido`);
    if (!(s.damageCutPerLevel >= 0 && s.damageCutPerLevel <= 0.1)) throw bad(`${s.code}: corte por nível fora de 0 a 0,1`);
    const items = new Set<string>();
    for (const it of s.items) {
      if (items.has(it.code)) throw bad(`${s.code}: item repetido ${it.code}`);
      items.add(it.code);
      if (!Number.isInteger(it.level) || it.level < 1 || it.level > s.maxLevel) throw bad(`${s.code}: ${it.code} fora dos níveis`);
      if (!['cosmetic', 'earn', 'damage'].includes(it.effect)) throw bad(`${s.code}: efeito desconhecido em ${it.code}`);
      if (!(it.value >= 0 && it.value <= MAX_EARN_BONUS)) throw bad(`${s.code}: valor de ${it.code} fora de 0 a 0,15`);
    }
    for (const it of s.shop) {
      if (items.has(it.code)) throw bad(`${s.code}: item repetido ${it.code}`);
      items.add(it.code);
      if (!it.label?.trim()) throw bad(`${s.code}: ${it.code} sem nome`);
      if (!['cosmetic', 'earn', 'damage'].includes(it.effect)) throw bad(`${s.code}: efeito desconhecido em ${it.code}`);
      if (!(it.value >= 0 && it.value <= MAX_EARN_BONUS)) throw bad(`${s.code}: valor de ${it.code} fora de 0 a 0,15`);
      if (!Number.isInteger(it.priceScity) || it.priceScity < 1 || it.priceScity > 1000) throw bad(`${s.code}: preço de ${it.code} fora de 1 a 1000 SCITY`);
    }
    // Sem os tetos de `perks`: a soma crua de tudo no nível máximo.
    const total = (effect: ItemEffect) => s.items.filter((i) => i.effect === effect).reduce((sum, i) => sum + i.value, 0);
    if (total('earn') > MAX_EARN_BONUS + 1e-9) throw bad(`${s.code}: itens somam mais de 15% de ganho`);
    if (s.maxLevel * s.damageCutPerLevel + total('damage') > MAX_DAMAGE_CUT + 1e-9) {
      throw bad(`${s.code}: corte de dano passa de 60%`);
    }
  }
  return sorted;
}

/** Confere os eventos de data: códigos únicos, datas válidas e sem sobreposição, fator de 1 a 2, profissões e grupos que existem. */
export function validateDatedEvents(list: DatedEvent[], groupCodes: readonly string[]): DatedEvent[] {
  const sorted = [...list].sort((a, b) => a.startsAt.getTime() - b.startsAt.getTime());
  const codes = new Set<string>();
  for (const [i, e] of sorted.entries()) {
    if (codes.has(e.code)) throw bad(`evento de data repetido ${e.code}`);
    codes.add(e.code);
    if (!e.label?.trim()) throw bad(`${e.code}: sem nome`);
    if (Number.isNaN(e.startsAt.getTime()) || Number.isNaN(e.endsAt.getTime()) || e.endsAt <= e.startsAt) throw bad(`${e.code}: datas inválidas`);
    const prev = sorted[i - 1];
    if (prev && e.startsAt < prev.endsAt) throw bad(`${e.code} começa antes de ${prev.code} acabar`);
    if (!(e.factor >= 1 && e.factor <= 2)) throw bad(`${e.code}: fator ${e.factor} fora de 1 a 2`);
    for (const j of e.jobs) if (!profession(j)) throw bad(`${e.code}: profissão desconhecida ${j}`);
    for (const g of e.groups) if (!groupCodes.includes(g)) throw bad(`${e.code}: grupo desconhecido ${g}`);
  }
  return sorted;
}

// ---------------------------------------------------------------- seed e troca

const seedFile = (name: string) => new URL(`../../../../cms-strapi/seed/${name}`, import.meta.url);

type RawSeason = Omit<Season, 'startsAt' | 'endsAt' | 'shop'> & { startsAt: string; endsAt: string; shop?: SeasonShopItem[] | null };
export const parseSeasons = (raw: RawSeason[]): Season[] =>
  raw.map((s) => ({
    code: s.code,
    label: s.label,
    startsAt: new Date(s.startsAt),
    endsAt: new Date(s.endsAt),
    maxLevel: Number(s.maxLevel),
    levelPriceScity: Number(s.levelPriceScity),
    damageCutPerLevel: Number(s.damageCutPerLevel),
    items: (s.items ?? []).map((i) => ({ level: Number(i.level), code: i.code, label: i.label, effect: i.effect, value: Number(i.value) })),
    shop: (s.shop ?? []).map((i) => ({
      code: i.code,
      label: i.label,
      effect: i.effect,
      value: Number(i.value),
      priceScity: Number(i.priceScity),
      event: i.event || null,
    })),
  }));

type RawDatedEvent = Omit<DatedEvent, 'startsAt' | 'endsAt' | 'description' | 'factor' | 'jobs' | 'groups'> & {
  startsAt: string;
  endsAt: string;
  description?: string | null;
  factor: number | string;
  jobs?: unknown;
  groups?: unknown;
};
const strings = (v: unknown) => (Array.isArray(v) ? v.filter((x): x is string => typeof x === 'string') : []);
export const parseDatedEvents = (raw: RawDatedEvent[]): DatedEvent[] =>
  raw.map((e) => ({
    code: e.code,
    label: e.label,
    description: e.description ?? null,
    startsAt: new Date(e.startsAt),
    endsAt: new Date(e.endsAt),
    factor: Number(e.factor),
    jobs: strings(e.jobs),
    groups: strings(e.groups),
  }));

export const SEED_EVENT_GROUPS = validateEventGroups(
  (JSON.parse(readFileSync(process.env.EVENTS_FILE ?? seedFile('eventos.json'), 'utf8')) as { grupos: EventGroup[] }).grupos,
);
export const SEED_SEASONS = validateSeasons(
  parseSeasons(
    (JSON.parse(readFileSync(process.env.SEASONS_FILE ?? seedFile('temporadas.json'), 'utf8')) as { temporadas: RawSeason[] }).temporadas,
  ),
);

export const SEED_DATED_EVENTS = validateDatedEvents(
  parseDatedEvents(
    (JSON.parse(readFileSync(process.env.DATED_EVENTS_FILE ?? seedFile('datas.json'), 'utf8')) as { datas: RawDatedEvent[] }).datas,
  ),
  SEED_EVENT_GROUPS.map((g) => g.code),
);

let groups = SEED_EVENT_GROUPS;
let dated = SEED_DATED_EVENTS;
let datedFrom: 'seed' | 'cms' = 'seed';
let seasons = SEED_SEASONS;
let groupsFrom: 'seed' | 'cms' = 'seed';
let seasonsFrom: 'seed' | 'cms' = 'seed';

export function replaceEventGroups(list: EventGroup[], from: 'seed' | 'cms') {
  groups = validateEventGroups(list);
  groupsFrom = from;
}

/** Temporada aberta não some nem muda de código: quem pagou o GamePass dela perderia o nível. */
export function replaceSeasons(list: Season[], from: 'seed' | 'cms', now: Date = new Date()) {
  const next = validateSeasons(list);
  const open = seasonAt(now);
  if (open && !next.some((s) => s.code === open.code && s.startsAt <= now && now < s.endsAt)) {
    throw bad(`a temporada aberta ${open.code} sumiu ou mudou de datas`);
  }
  seasons = next;
  seasonsFrom = from;
}

/** Troca os eventos de data (lista vazia vale: a cidade pode não ter nenhum marcado). */
export function replaceDatedEvents(list: DatedEvent[], from: 'seed' | 'cms') {
  dated = validateDatedEvents(list, groups.map((g) => g.code));
  datedFrom = from;
}

export const datedEvents = () => dated;
export const eventGroups = () => groups;
export const seasonList = () => seasons;
export const eventsOrigin = () => ({ groups: groupsFrom, seasons: seasonsFrom, dated: datedFrom });

// ---------------------------------------------------------------- evento da semana

export interface WeeklyEvent {
  /** Semana desde a referência (0 = 16/11/2026). */
  week: number;
  group: string;
  groupLabel: string;
  name: string;
  jobs: readonly string[];
  factor: number;
  startsAt: Date;
  endsAt: Date;
}

export const weekOf = (now: Date) => Math.floor((now.getTime() - EPOCH) / WEEK);

/** O evento de uma semana: os grupos se revezam pela ordem; o nome gira na lista do grupo. */
export function eventOfWeek(week: number): WeeklyEvent {
  const n = groups.length;
  const g = groups[((week % n) + n) % n]!;
  const round = Math.floor(week / n);
  const names = g.events;
  return {
    week,
    group: g.code,
    groupLabel: g.label,
    name: names[((round % names.length) + names.length) % names.length]!,
    jobs: g.jobs,
    factor: g.factor,
    startsAt: new Date(EPOCH + week * WEEK),
    endsAt: new Date(EPOCH + (week + 1) * WEEK),
  };
}

export const eventAt = (now: Date) => eventOfWeek(weekOf(now));

/** O evento de data em curso, ou null. */
export const datedEventAt = (now: Date) => dated.find((e) => e.startsAt <= now && now < e.endsAt) ?? null;

/** As profissões do evento de data: as de `jobs` mais as dos grupos; vazio quer dizer todas. */
export function datedEventJobs(e: DatedEvent): string[] | 'all' {
  if (!e.jobs.length && !e.groups.length) return 'all';
  const fromGroups = groups.filter((g) => e.groups.includes(g.code)).flatMap((g) => g.jobs);
  return [...new Set([...e.jobs, ...fromGroups])];
}

/** Fator do evento de data para a profissão agora (1 fora dele). */
export const datedFactor = (jobCode: string, now: Date) => {
  const e = datedEventAt(now);
  if (!e) return 1;
  const jobs = datedEventJobs(e);
  return jobs === 'all' || jobs.includes(jobCode) ? e.factor : 1;
};

/** Fator dos eventos para a profissão agora: o da semana × o de data marcada, até `MAX_EVENT_FACTOR` (1 fora). */
export const eventFactor = (jobCode: string, now: Date) => {
  const e = eventAt(now);
  const weekly = e.jobs.includes(jobCode) ? e.factor : 1;
  return Math.round(Math.min(MAX_EVENT_FACTOR, weekly * datedFactor(jobCode, now)) * 10_000) / 10_000;
};

export const datedEventDto = (e: DatedEvent) => {
  const jobs = datedEventJobs(e);
  return {
    code: e.code,
    label: e.label,
    description: e.description,
    factor: e.factor,
    all_jobs: jobs === 'all',
    jobs: jobs === 'all' ? [] : jobs,
    groups: e.groups,
    starts_at: e.startsAt.toISOString(),
    ends_at: e.endsAt.toISOString(),
  };
};

export const eventDto = (e: WeeklyEvent) => ({
  week: e.week,
  group: e.group,
  group_label: e.groupLabel,
  name: e.name,
  jobs: e.jobs,
  factor: e.factor,
  starts_at: e.startsAt.toISOString(),
  ends_at: e.endsAt.toISOString(),
});

// ---------------------------------------------------------------- GamePass

export const seasonAt = (now: Date) => seasons.find((s) => s.startsAt <= now && now < s.endsAt) ?? null;

export const passPriceWei = (season: Season, level: number) => BigInt(level) * BigInt(season.levelPriceScity) * WEI;

/**
 * O que o nível e os itens comprados na loja (`owned`, os códigos) dão na temporada: corte de dano (níveis +
 * itens) e bônus de ganho dos itens, com os tetos dos dois somados.
 */
export function perks(season: Season | null, level: number, owned: readonly string[] = []) {
  if (!season) return { damageCut: 0, earnBonus: 0, items: [] as SeasonItem[], shop: [] as SeasonShopItem[] };
  const lvl = Math.max(0, Math.min(season.maxLevel, level));
  const items = season.items.filter((i) => i.level <= lvl);
  const shop = season.shop.filter((i) => owned.includes(i.code));
  const all: { effect: ItemEffect; value: number }[] = [...items, ...shop];
  const sum = (effect: ItemEffect) => all.filter((i) => i.effect === effect).reduce((s, i) => s + i.value, 0);
  const round = (x: number) => Math.round(x * 10_000) / 10_000;
  return {
    damageCut: round(Math.min(MAX_DAMAGE_CUT, lvl * season.damageCutPerLevel + sum('damage'))),
    earnBonus: round(Math.min(MAX_EARN_BONUS, sum('earn'))),
    items,
    shop,
  };
}

/** O item está à venda agora: na temporada aberta e, se for de evento, durante o evento de data. */
export const onSale = (item: SeasonShopItem, now: Date) => !item.event || datedEventAt(now)?.code === item.event;

/** Confere a compra na loja da temporada e devolve o item e o preço. */
export function checkShopBuy(season: Season | null, code: string, owned: readonly string[], now: Date) {
  if (!season) throw new AppError('no_season', 'Não há temporada aberta agora.', 409);
  const item = season.shop.find((i) => i.code === code);
  if (!item) throw new AppError('not_found', 'Item não encontrado na loja da temporada.', 404);
  if (owned.includes(code)) throw new AppError('item_owned', 'Você já tem este item nesta temporada.', 409);
  if (!onSale(item, now)) throw new AppError('not_on_sale', 'Este item só é vendido durante o evento dele.', 409);
  return { item, wei: BigInt(item.priceScity) * WEI };
}

export const shopKey = (season: string, accountId: string, item: string) =>
  `season-shop:${season}:${createHash('sha256').update(accountId).digest('hex').slice(0, 16)}:${item}`;

export const shopItemDto = (i: SeasonShopItem, owned: readonly string[], now: Date) => ({
  code: i.code,
  label: i.label,
  effect: i.effect,
  value: i.value,
  price_wei: (BigInt(i.priceScity) * WEI).toString(),
  event: i.event,
  on_sale: onSale(i, now),
  owned: owned.includes(i.code),
});

/** Confere a subida de nível e devolve quanto cobrar (só a diferença). */
export function checkPassUpgrade(current: number, target: number, season: Season | null) {
  if (!season) throw new AppError('no_season', 'Não há temporada aberta agora.', 409);
  if (!Number.isInteger(target) || target < 1 || target > season.maxLevel) {
    throw new AppError('invalid_level', `O GamePass vai do nível 1 ao ${season.maxLevel}.`, 400);
  }
  if (target <= current) throw new AppError('level_owned', `Você já tem o nível ${current}.`, 409);
  return { wei: passPriceWei(season, target) - passPriceWei(season, current) };
}

export const itemDto = (i: SeasonItem, level: number) => ({ ...i, unlocked: i.level <= level });

export interface GamePassStore {
  level(accountId: string, season: string): Promise<number>;
  /** Sobe para `level` se o atual ainda for `expected`. */
  setLevel(accountId: string, season: string, expected: number, level: number, now: Date): Promise<boolean>;
  /** Os itens da loja que a conta comprou na temporada (códigos). */
  itemsOf(accountId: string, season: string): Promise<string[]>;
  /** Grava o item comprado; repetir não duplica. */
  addItem(accountId: string, season: string, item: string, now: Date): Promise<void>;
}

/** Quem cobra o GamePass: SCITY do jogador para a queima. Chave `gamepass:<temporada>:<conta>:<nível>`. */
export interface GamePassPayer {
  chargePass(input: { key: string; accountId: string; wei: bigint; season: string }, requestId?: string): Promise<void>;
  /** Item da loja da temporada: SCITY do jogador para a queima. Chave `season-shop:<temporada>:<conta>:<item>`. */
  chargeShopItem(input: { key: string; accountId: string; wei: bigint; season: string; item: string }, requestId?: string): Promise<void>;
}

/** A chave do sorteio do dano não muda com o GamePass: só o limite da chance. */
export const passKey = (season: string, accountId: string, level: number) =>
  `gamepass:${season}:${createHash('sha256').update(accountId).digest('hex').slice(0, 16)}:${level}`;
