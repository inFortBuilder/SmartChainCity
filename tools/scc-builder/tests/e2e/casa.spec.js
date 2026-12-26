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
