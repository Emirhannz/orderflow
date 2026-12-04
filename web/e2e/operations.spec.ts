import { APIRequestContext, expect, Page, test } from '@playwright/test';

async function login(page: Page) {
  await page.goto('/');
  await page.getByLabel('Kullanıcı adı').fill(process.env['Operator__Username'] ?? 'operator');
  await page.getByLabel('Parola').fill(process.env['Operator__Password'] ?? 'orderflow-local-operator');
  await page.getByRole('button', { name: 'Giriş yap' }).click();
  await expect(page.getByRole('heading', { name: 'Sipariş kuyruğu' })).toBeVisible();
}

async function order(request: APIRequestContext, kind: 'web' | 'marketplace', number: string, qty: number, sku: string) {
  const web = kind === 'web';
  const key = web ? process.env['Intake__WebKey'] ?? 'orderflow-local-web'
    : process.env['Intake__MarketplaceKey'] ?? 'orderflow-local-marketplace';
  const response = await request.post('/api/v1/intake/' + kind + '/orders', {
    headers: { 'X-Channel-Key': key },
    data: web ? { orderNumber: number, lines: [{ sku, quantity: qty }] }
      : { orderId: number, items: [{ merchantSku: sku, units: qty }] },
  });
  expect(response.status(), await response.text()).toBe(201);
  return await response.json() as { externalOrderId: string; id: string; state: string; lines: { quantity: number }[] };
}

test('operator resolves a stock collision and verifies the resulting inventory', async ({ page, request }) => {
  const submitted = await Promise.all([
    order(request, 'web', 'UI-WEB-7', 7, 'UCL-10'),
    order(request, 'marketplace', 'UI-MP-6', 6, 'UCL-10'),
  ]);
  const winner = submitted.find((item) => item.state === 'Reserved')!;
  const waiting = submitted.find((item) => item.state === 'WaitingStock')!;
  expect(winner).toBeTruthy();
  expect(waiting).toBeTruthy();
  await login(page);
  await page.getByLabel('Durum', { exact: true }).selectOption('WaitingStock');
  await page.getByRole('button', { name: 'Filtrele' }).click();
  await expect(page.getByRole('link', { name: winner.externalOrderId })).toHaveCount(0);
  await page.getByRole('link', { name: waiting.externalOrderId }).click();
  const line = page.getByRole('row', { name: /Matkap ucu seti/ });
  await expect(line.getByRole('cell').last()).toHaveText('3');

  await page.goto('/orders/' + winner.id);
  await page.getByRole('button', { name: 'Siparişi iptal et' }).click();
  await expect(page.getByText('İptal gerekçesini yazın.')).toBeVisible();
  await page.getByLabel('İptal gerekçesi').fill('Müşteri sevkten önce iptal etti.');
  await page.getByRole('button', { name: 'Siparişi iptal et' }).click();
  await expect(page.getByRole('status')).toHaveText('İptal edildi.');
  await expect(page.getByText('Müşteri sevkten önce iptal etti.')).toBeVisible();

  await page.goto('/orders/' + waiting.id);
  await page.getByRole('button', { name: 'Tekrar değerlendir' }).click();
  await page.getByRole('button', { name: 'Sevki onayla' }).click();
  await expect(page.getByRole('status')).toHaveText('Sevk edildi.');
  await page.getByRole('link', { name: 'Stok', exact: true }).click();
  const stock = page.getByRole('row', { name: /Matkap ucu seti/ });
  await expect(stock.getByRole('cell').nth(1)).toHaveText(String(10 - waiting.lines[0].quantity));
  await expect(stock.getByRole('cell').nth(2)).toHaveText('0');
});

test('operator selects a SKU by keyboard and records a stock receipt', async ({ page }) => {
  await login(page);
  await page.getByRole('link', { name: 'Stok', exact: true }).click();
  const product = page.getByRole('combobox', { name: 'Ürün' });
  await product.click();
  await product.fill('GZL');
  await expect(page.getByRole('option', { name: 'Koruyucu gözlük' })).toBeVisible();
  await product.press('ArrowDown');
  await product.press('Enter');
  await expect(product).toHaveValue('GZL-20');
  await page.getByLabel('Miktar').fill('4');
  await page.getByLabel('Teslimat referansı').fill('UI-RECEIPT');
  await page.getByRole('button', { name: 'Stok girişini kaydet' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Stok girişi kaydedildi.' })).toBeVisible();
  await expect(page.getByRole('row', { name: /Koruyucu gözlük/ }).getByRole('cell').nth(1)).toHaveText('4');
  await expect(page.getByText('UI-RECEIPT')).toBeVisible();
});

test('warehouse retry is visible and culminates in a confirmed shipment', async ({ page, request }) => {
  test.skip(process.env['ORDERFLOW_TEST_WAREHOUSE'] !== '1', 'Warehouse simulator must be running with delayed acknowledgement.');
  const shipment = await order(request, 'web', 'UI-DEPOT', 2, 'ELV-30');
  await login(page);
  await page.goto('/orders/' + shipment.id);
  await page.getByRole('button', { name: 'Depoya gönder' }).click();
  const panel = page.getByRole('region', { name: 'Depo gönderimi' });
  await expect(panel.getByText('Yanıt zaman aşımına uğradı', { exact: false })).toBeVisible();
  await expect(panel.getByText('Depoda doğrulandı', { exact: true })).toBeVisible();
  await expect(panel.getByText(/WH-/)).toBeVisible();
  await expect(page.getByText('Sevk depo tarafından doğrulandı.')).toBeVisible();
});

test('stale order screen reloads after a conflicting shipment action', async ({ page, request }) => {
  const created = await order(request, 'web', 'UI-STALE', 1, 'ELV-30');
  await login(page);
  await page.goto('/orders/' + created.id);
  await expect(page.getByRole('button', { name: 'Sevki onayla' })).toBeVisible();
  const anotherOperator = await page.context().newPage();
  try {
    await anotherOperator.goto('/orders/' + created.id);
    await anotherOperator.getByLabel('İptal gerekçesi').fill('Başka operatör iptal etti.');
    await anotherOperator.getByRole('button', { name: 'Siparişi iptal et' }).click();
    await expect(anotherOperator.getByRole('status')).toHaveText('İptal edildi.');
    await page.getByRole('button', { name: 'Sevki onayla' }).click();
    await expect(page.getByRole('alert')).toHaveText('Siparişin durumu bu işleme izin vermiyor.');
    await expect(page.getByText('Başka operatör iptal etti.')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Sevki onayla' })).toHaveCount(0);
  } finally {
    await anotherOperator.close();
  }
});
