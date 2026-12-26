import { expect, test } from '@playwright/test';

/** Casas modulares: abrir uma casa pronta, pôr uma peça e ver o valor mudar, desfazer e trocar de modo. */

const valor = async (page) =>
  Number((await page.locator('#casa-total').textContent()).replace(/\D/g, ''));

test('monta a partir de uma casa pronta, com o valor de cada peça', async ({ page }) => {
  const erros = [];
  page.on('pageerror', (e) => erros.push(e.message));
  await page.goto('/scc-builder/?modo=casa');

  const cards = page.locator('.casa-card');
  await expect(cards).toHaveCount(6);
  await expect(cards.first()).toContainText('THALER');
  await page.locator('#casa-ver-alugar').click();
  await expect(cards.first()).toContainText('THALER por dia');
  await cards.first().getByRole('button', { name: 'Montar esta casa' }).click();
  await expect(page.locator('#casa-modelos')).toBeHidden();
  const antes = await valor(page);
  expect(antes).toBeGreaterThan(0);

  // Uma árvore no gramado, perto do canto da tela.
  await page.getByRole('button', { name: 'Área externa' }).click();
  await page.locator('[data-peca="arvore"]').click();
  const tela = await page.locator('#canvas-container canvas').boundingBox();
  await page.mouse.click(tela.x + tela.width * 0.5, tela.y + tela.height * 0.75);
  expect(await valor(page)).toBe(antes + 80);

  await page.keyboard.press('Escape');
  await page.keyboard.press('Control+z');
  expect(await valor(page)).toBe(antes);

  // A casa fica guardada no navegador, e o conversor volta inteiro.
  const nome = await page.locator('#casa-nome').inputValue();
  await page.reload();
  await expect(page.locator('#casa-nome')).toHaveValue(nome);
  await page.locator('#casa-modelos-fechar').click();
  await page.locator('#btn-modo-conversor').click();
  await expect(page.locator('#btn-export-main')).toBeVisible();
  await expect(page.locator('#casa-pecas')).toBeHidden();
  expect(erros).toEqual([]);
});

test('abre um lote, cerca as divisas e compra a casa', async ({ page }) => {
  // O world é de mentira: a compra não sai do teste.
  const poligono = [[0, 0], [16, 0], [16, 32], [0, 32]]; // prettier-ignore
  let house = null;
  const site = () => ({
    lot: { id: 7, zone: 'residential', area_m2: 512, polygon: poligono, mine: true },
    rules: { front_m: 4, side_m: 1.5, max_height_m: 15, far: 1.4 },
    street: [0, 1],
    can_build: true,
    reason: null,
    house,
  });
  const pedidos = [];
  await page.route('**/v1/world/**', async (rota) => {
    const caminho = new URL(rota.request().url()).pathname;
    const corpo = rota.request().postDataJSON();
    if (caminho.endsWith('/house/site')) return rota.fulfill({ json: site() });
    if (caminho.endsWith('/me/lots')) return rota.fulfill({ json: { lots: [] } });
    pedidos.push({ caminho, corpo });
    const total = { total_cents: 100_000, charge_cents: 100_000, fee_cents: 0 };
    if (caminho.endsWith('/house/quote'))
      return rota.fulfill({
        json: { valid: true, checks: [], reform: false, pieces: 1, area_m2: 54, ...total },
      });
    house = { lot_id: 7, version: 1, total_cents: 100_000, data: corpo };
    return rota.fulfill({ status: 201, json: { house, quote: total } });
  });
  await page.goto('/scc-builder/?modo=casa&lote=7#token=teste');
  await expect(page.locator('#casa-lote-info')).toContainText('PIT-000008');
  await expect(page).not.toHaveURL(/token/);

  const antes = await valor(page);
  await page.locator('#casa-lote-cercar').click();
  expect(await valor(page)).toBeGreaterThan(antes);
  await expect(page.locator('#casa-comprar')).toBeEnabled();

  // Fora do lote não compra.
  for (let i = 0; i < 4; i++) await page.locator('#casa-lote-direita').click();
  await expect(page.locator('#casa-comprar')).toBeDisabled();
  for (let i = 0; i < 4; i++) await page.locator('#casa-lote-esquerda').click();

  await page.locator('#casa-comprar').click();
  await expect(page.locator('#casa-compra')).toBeVisible();
  await page.locator('#casa-compra-sim').click();
  await expect(page.locator('#casa-comprar')).toHaveText('Reformar a casa');
  expect(pedidos.map((p) => p.caminho.split('/').at(-1))).toEqual(['quote', 'buy']);
  expect(pedidos[1].corpo.planta.lote).toBe(7);
  expect(pedidos[1].corpo.pecas.some((o) => o.r !== undefined)).toBe(true);
});

test('o botão do giro liga e desliga, e arrastar gira sem mexer na casa', async ({ page }) => {
  await page.goto('/scc-builder/?modo=casa');
  await page.locator('.casa-card button').first().click();
  const antes = await valor(page);
  const botao = page.locator('#girar-camera');
  await botao.click();
  await expect(botao).toHaveAttribute('aria-pressed', 'true');
  const tela = await page.locator('#canvas-container canvas').boundingBox();
  const [x, y] = [tela.x + tela.width / 2, tela.y + tela.height / 2];
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + 200, y, { steps: 5 });
  await page.mouse.up();
  await expect(page.locator('#casa-peca')).toBeHidden();
  expect(await valor(page)).toBe(antes);
  await page.keyboard.press('g');
  await expect(botao).toHaveAttribute('aria-pressed', 'false');
});
