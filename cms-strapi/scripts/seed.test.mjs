import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

/** Confere os arquivos do seed antes de irem para o Strapi: o que quebraria a carga ou o jogo. */
const read = (file) => JSON.parse(readFileSync(new URL(`../seed/${file}`, import.meta.url), 'utf8'));
const unique = (list, key, what) => {
  const seen = new Set();
  for (const x of list) {
    const k = key(x);
    assert.ok(!seen.has(k), `${what} repetido: ${k}`);
    seen.add(k);
  }
};
const attribute = (n) => Number.isInteger(n) && n >= -10 && n <= 10;

test('raridades: as quatro, com a faixa de ganho que as profissões respeitam', () => {
  const rarities = read('raridades.json').raridades;
  assert.deepEqual(rarities.map((r) => r.code), ['common', 'rare', 'epic', 'legendary']);
  const range = Object.fromEntries(rarities.map((r) => [r.code, r]));
  for (const p of read('profissoes.json').profissoes) {
    const r = range[p.rarity];
    assert.ok(p.tokens >= r.baseMin && p.tokens <= r.baseMax, `${p.code} fora da faixa ${r.baseMin}–${r.baseMax}`);
  }
});

test('atividades: códigos únicos, grupo e efeitos dentro da escala dos atributos', () => {
  const list = read('atividades.json').atividades;
  assert.ok(list.length > 0);
  unique(list, (a) => a.code, 'atividade');
  for (const a of list) {
    for (const k of ['energy', 'health', 'happiness', 'food', 'hygiene']) assert.ok(attribute(a[k]), `${a.code}.${k}`);
  }
});

test('alimentos: códigos únicos, pacote e efeitos válidos', () => {
  const list = read('alimentos.json').alimentos;
  unique(list, (f) => f.code, 'alimento');
  for (const f of list) {
    assert.ok(attribute(f.energy) && attribute(f.health), f.code);
    assert.ok(Number.isInteger(f.pack) && f.pack >= 1, f.code);
    if (f.farmLevel !== undefined) assert.ok([1, 2, 3].includes(f.farmLevel), f.code);
  }
});

test('multiplicadores: um por atributo e nível, e não diminuem quando o nível sobe', () => {
  const list = read('multiplicadores.json').multiplicadores;
  unique(list, (m) => `${m.attribute}:${m.level}`, 'multiplicador');
  const by = Object.groupBy(list, (m) => m.attribute);
  assert.deepEqual(Object.keys(by).sort(), ['experience', 'happiness', 'health', 'pet']);
  for (const [attr, rows] of Object.entries(by)) {
    const sorted = rows.toSorted((a, b) => a.level - b.level);
    for (let k = 1; k < sorted.length; k++) assert.ok(sorted[k].factor >= sorted[k - 1].factor, `${attr} nível ${sorted[k].level}`);
  }
});

test('imóveis: códigos únicos, níveis 1–3 em ordem e upgrade de um tipo que existe', () => {
  const list = read('imoveis.json').imoveis;
  unique(list, (p) => p.code, 'imóvel');
  const codes = new Set(list.map((p) => p.code));
  for (const p of list) {
    assert.ok(['residential', 'commercial', 'industrial', 'rural'].includes(p.zone), p.code);
    assert.ok(['always', 'events'].includes(p.availability), p.code);
    assert.deepEqual(p.levels.map((l) => l.level), [1, 2, 3].slice(0, p.levels.length), p.code);
    if (p.upgradesFrom) assert.ok(codes.has(p.upgradesFrom), `${p.code} sobe de ${p.upgradesFrom}, que não existe`);
  }
});

test('grupos de evento: ordem e códigos únicos, e cada profissão em exatamente um grupo', () => {
  const groups = read('eventos.json').grupos;
  unique(groups, (g) => g.code, 'grupo');
  unique(groups, (g) => g.order, 'ordem');
  const jobs = groups.flatMap((g) => g.jobs);
  unique(jobs, (j) => j, 'profissão em mais de um grupo');
  assert.deepEqual([...jobs].sort(), read('profissoes.json').profissoes.map((p) => p.code).sort());
  for (const g of groups) {
    assert.ok(g.factor >= 1 && g.factor <= 2, `${g.code}: fator`);
    assert.ok(g.events.length > 0, `${g.code}: sem nomes de evento`);
  }
});

test('eventos de data: sem sobreposição, fator de 1 a 2 e grupos e profissões que existem', () => {
  const list = read('datas.json').datas.toSorted((a, b) => a.startsAt.localeCompare(b.startsAt));
  unique(list, (e) => e.code, 'evento de data');
  const groups = new Set(read('eventos.json').grupos.map((g) => g.code));
  const jobs = new Set(read('profissoes.json').profissoes.map((p) => p.code));
  list.forEach((e, i) => {
    assert.ok(new Date(e.endsAt) > new Date(e.startsAt), `${e.code}: datas`);
    if (i > 0) assert.ok(new Date(e.startsAt) >= new Date(list[i - 1].endsAt), `${e.code} sobrepõe o anterior`);
    assert.ok(e.factor >= 1 && e.factor <= 2, `${e.code}: fator`);
    for (const g of e.groups ?? []) assert.ok(groups.has(g), `${e.code}: grupo ${g}`);
    for (const j of e.jobs ?? []) assert.ok(jobs.has(j), `${e.code}: profissão ${j}`);
  });
});

test('temporadas: sem sobreposição, itens dentro dos níveis e efeitos dentro dos tetos', () => {
  const seasons = read('temporadas.json').temporadas.toSorted((a, b) => a.startsAt.localeCompare(b.startsAt));
  unique(seasons, (s) => s.code, 'temporada');
  seasons.forEach((s, i) => {
    assert.ok(new Date(s.endsAt) > new Date(s.startsAt), `${s.code}: datas`);
    if (i > 0) assert.ok(new Date(s.startsAt) >= new Date(seasons[i - 1].endsAt), `${s.code} sobrepõe a anterior`);
    unique(s.items, (it) => it.code, `item de ${s.code}`);
    for (const it of s.items) {
      assert.ok(it.level >= 1 && it.level <= s.maxLevel, `${it.code}: nível`);
      assert.ok(['cosmetic', 'earn', 'damage'].includes(it.effect), `${it.code}: efeito`);
    }
    const sum = (e) => s.items.filter((it) => it.effect === e).reduce((acc, it) => acc + it.value, 0);
    assert.ok(sum('earn') <= 0.15 + 1e-9, `${s.code}: ganho acima de 15%`);
    assert.ok(s.maxLevel * s.damageCutPerLevel + sum('damage') <= 0.6 + 1e-9, `${s.code}: corte acima de 60%`);
  });
});

test('loja da temporada: códigos únicos (com os do GamePass), preço inteiro e o evento de data que existe', () => {
  const dated = new Set(read('datas.json').datas.map((e) => e.code));
  for (const s of read('temporadas.json').temporadas) {
    const shop = s.shop ?? [];
    unique([...s.items, ...shop], (it) => it.code, `item de ${s.code}`);
    for (const it of shop) {
      assert.ok(['cosmetic', 'earn', 'damage'].includes(it.effect), `${it.code}: efeito`);
      assert.ok(it.value >= 0 && it.value <= 0.15, `${it.code}: valor`);
      assert.ok(Number.isInteger(it.priceScity) && it.priceScity >= 1 && it.priceScity <= 1000, `${it.code}: preço`);
      if (it.event) assert.ok(dated.has(it.event), `${it.code}: evento ${it.event} não está em datas.json`);
    }
  }
});
