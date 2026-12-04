import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { apiClient, loadDemoConfig, waitFor } from './demo-client.mjs';

const [scenario, option] = process.argv.slice(2);
if (!['stock', 'warehouse'].includes(scenario) || (option !== undefined && option !== '--auto')) {
  console.error('Kullanım: node scripts/demo.mjs {stock|warehouse} [--auto]');
  process.exit(2);
}
loadDemoConfig();
const base = process.env.ORDERFLOW_API_URL ?? 'http://127.0.0.1:5271';
const api = apiClient(base);
const sample = async (path) => JSON.parse(await readFile(new URL('../samples/' + path, import.meta.url), 'utf8'));
const suffix = randomUUID().slice(0, 6);
const orderRoute = (id) => '/api/v1/orders/' + id;

try {
  await api.login();
  if (scenario === 'stock') {
    const before = await api.inventory('UCL-10');
    assert.equal(before.physical, 10, 'Stok yarışı için UCL-10 fiziksel miktarı 10 olan temiz demo verisi gerekir.');
    assert.equal(before.reserved, 0, 'Stok yarışı için UCL-10 üzerinde açık rezervasyon bulunmamalı.');
    const web = await sample('web-order.json');
    const marketplace = await sample('marketplace-order.json');
    web.orderNumber += '-' + suffix;
    marketplace.orderId += '-' + suffix;
    const [{ value: first }, { value: second }] = await Promise.all([
      api.intake('web', web), api.intake('marketplace', marketplace),
    ]);
    const reserved = [first, second].find((order) => order.state === 'Reserved');
    const waiting = [first, second].find((order) => order.state === 'WaitingStock');
    assert.ok(reserved && waiting, 'Bir sipariş ayrılmalı, diğeri beklemeli.');
    console.log('Stok ayrıldı', reserved.externalOrderId);
    console.log('Stok bekliyor', waiting.externalOrderId, '· eksik', waiting.lines[0].shortage);

    const replay = waiting.channel === 'Web'
      ? await api.intake('web', web, [200]) : await api.intake('marketplace', marketplace, [200]);
    assert.equal(replay.value.id, waiting.id);
    console.log('Kanal tekrarı mevcut siparişi döndürdü.');
    if (option === '--auto') {
      await api.post(orderRoute(reserved.id) + '/cancel', { reason: 'Demo müşterisi sevk öncesi iptal etti.' });
      await api.post(orderRoute(waiting.id) + '/reserve');
      await api.post(orderRoute(waiting.id) + '/ship');
      const after = await api.inventory('UCL-10');
      assert.equal(after.physical, 10 - waiting.lines[0].quantity);
      assert.equal(after.reserved, 0);
      console.log('Sevk tamamlandı · fiziksel', after.physical, '· ayrılmış', after.reserved);
    } else {
      console.log('Panelde ayrılan siparişi iptal edin, bekleyen siparişi tekrar değerlendirip sevki onaylayın.');
    }
  } else {
    const stock = await api.inventory('ELV-30');
    assert.ok(stock.available >= 2, 'Depo demosu için ELV-30 üzerinde 2 kullanılabilir ürün gerekir.');
    const { value: order } = await api.intake('web', {
      orderNumber: 'DEPOT-' + suffix, lines: [{ sku: 'ELV-30', quantity: 2 }],
    });
    assert.equal(order.state, 'Reserved');
    console.log('Depo demosu için ayrılan sipariş', order.externalOrderId);
    if (option === '--auto') {
      const { value: dispatch } = await api.post(orderRoute(order.id) + '/dispatch', {}, [202, 200]);
      const complete = await waitFor('Depo onayı', async () => {
        const { value } = await api.request('/api/v1/dispatches/' + dispatch.id);
        return value.state === 'Completed' ? value : null;
      });
      assert.ok(complete.attempts.some((attempt) => attempt.result === 'Timeout'), 'İlk yanıt gecikmesi görülmedi.');
      console.log('Aynı gönderim referansıyla sevk doğrulandı', complete.id, complete.warehouseReference);
    } else {
      console.log('Panelden siparişi açın ve Depoya gönder düğmesine basın.');
    }
  }
} catch (error) {
  console.error(error.message);
  process.exitCode = 1;
}
