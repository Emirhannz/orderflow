import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { closeSync, mkdtempSync, openSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { apiClient, loadDemoConfig, waitFor } from './demo-client.mjs';

const orderDb = process.env.ORDERFLOW_VERIFY_DB;
const warehouseDb = process.env.ORDERFLOW_VERIFY_WAREHOUSE_DB;
if (!orderDb || !warehouseDb || orderDb === warehouseDb) {
  throw new Error('Ayrı test veritabanları için ORDERFLOW_VERIFY_DB ve ORDERFLOW_VERIFY_WAREHOUSE_DB gerekir.');
}
loadDemoConfig();
const apiPort = process.env.ORDERFLOW_VERIFY_API_PORT ?? '5371';
const warehousePort = process.env.ORDERFLOW_VERIFY_WAREHOUSE_PORT ?? '5372';
const origin = (port) => 'http://127.0.0.1:' + port;
const apiUrl = origin(apiPort);
const warehouseUrl = origin(warehousePort);
const dotnet = process.env.DOTNET_BIN ?? 'dotnet';
const logs = process.env.ORDERFLOW_VERIFY_LOGS ?? mkdtempSync(join(tmpdir(), 'orderflow-verify-'));
const secret = process.env.Warehouse__Key;
const baseEnv = {
  ...process.env,
  ConnectionStrings__Orderflow: orderDb,
  ConnectionStrings__Warehouse: warehouseDb,
  Warehouse__BaseUrl: warehouseUrl,
  Warehouse__TimeoutMs: '5000',
  Warehouse__LeaseMs: '6200',
  Logging__LogLevel__Default: 'Warning',
};
const apps = new Set();

async function start(name, port, env = {}) {
  await new Promise((resolve, reject) => {
    const socket = createServer();
    socket.once('error', reject);
    socket.listen(Number(port), '127.0.0.1', () => socket.close(resolve));
  });
  const log = openSync(join(logs, name + '.log'), 'a');
  const directory = name === 'api' ? 'Orderflow.Api' : 'Orderflow.Warehouse';
  const dll = 'src/' + directory + '/bin/Debug/net11.0/' + directory + '.dll';
  const proc = spawn(dotnet, [dll, '--urls', origin(port)], {
    env: { ...baseEnv, ...env }, stdio: ['ignore', log, log],
  });
  closeSync(log);
  apps.add(proc);
  proc.finished = new Promise((resolve) => {
    proc.once('exit', (code) => resolve(code));
    proc.once('error', () => resolve(-1));
  });
  await waitFor(name + ' sağlık kontrolü', async () => {
    if (!proc.pid || proc.exitCode !== null || proc.signalCode !== null) throw new Error(name + ' durdu.');
    const route = name === 'api' ? '/api/health' : '/health';
    return (await fetch(origin(port) + route, { signal: AbortSignal.timeout(700) })).ok;
  });
  assert.equal(proc.exitCode, null);
  return proc;
}

async function stop(proc, signal = 'SIGTERM') {
  if (proc.exitCode === null && proc.signalCode === null) proc.kill(signal);
  const force = setTimeout(() => proc.kill('SIGKILL'), 3_000);
  try { await proc.finished; }
  finally { clearTimeout(force); apps.delete(proc); }
}

async function submitted(api, reference, quantity, sku) {
  const body = { orderNumber: reference, lines: [{ sku, quantity }] };
  const { value: order } = await api.intake('web', body);
  assert.equal(order.state, 'Reserved');
  const { value: dispatch } = await api.post('/api/v1/orders/' + order.id + '/dispatch', {}, [202]);
  return { order, dispatch };
}

const dispatchPath = (id) => '/api/v1/dispatches/' + id;
async function atState(api, id, state) {
  return waitFor('Gönderim ' + state, async () => {
    const { value } = await api.request(dispatchPath(id));
    return value.state === state ? value : null;
  }, 25_000);
}
const suffix = randomUUID().slice(0, 8);
let warehouse;
let server;
try {
  warehouse = await start('warehouse', warehousePort, { Simulator__FirstReplyDelayMs: '9000' });
  server = await start('api', apiPort);
  let api = apiClient(apiUrl);
  await api.login();
  const initial = await api.inventory('ELV-30');
  const { order, dispatch } = await submitted(api, 'RESTART-' + suffix, 2, 'ELV-30');
  const warehouseApi = apiClient(warehouseUrl);
  const headers = { 'X-Warehouse-Key': secret };
  const receipt = await waitFor('Depo kaydı', async () =>
    (await warehouseApi.request(dispatchPath(dispatch.id), { headers })).value, 4_500);
  assert.equal((await api.request('/api/v1/orders/' + order.id)).value.state, 'DispatchPending');
  assert.equal((await api.inventory('ELV-30')).reserved, initial.reserved + 2);

  await stop(server, 'SIGKILL');
  server = await start('api', apiPort);
  api = apiClient(apiUrl);
  await api.login();
  const completed = await atState(api, dispatch.id, 'Completed');
  assert.equal(completed.warehouseReference, receipt.warehouseReference);
  assert.ok(completed.attempts.some((attempt) => attempt.result === 'LeaseExpired'));
  assert.ok(completed.attempts.some((attempt) => attempt.result === 'Confirmed'));
  const repeated = await api.post('/api/v1/orders/' + order.id + '/dispatch');
  assert.equal(repeated.value.id, dispatch.id);
  const repeatedReceipt = await warehouseApi.request(dispatchPath(dispatch.id), {
    method: 'PUT', headers, body: { orderId: order.id, lines: [{ sku: 'ELV-30', quantity: 2 }] },
  });
  assert.deepEqual(repeatedReceipt.value, receipt);
  await warehouseApi.request(dispatchPath(dispatch.id), {
    method: 'PUT', headers, body: { orderId: order.id, lines: [{ sku: 'ELV-30', quantity: 3 }] }, expected: [409],
  });
  const after = await api.inventory('ELV-30');
  assert.equal(after.physical, initial.physical - 2);
  assert.equal(after.reserved, initial.reserved);
  const ledger = (await api.request('/api/v1/inventory/ELV-30/movements')).value;
  assert.equal(ledger.filter((entry) => entry.orderId === order.id && entry.kind === 'Ship').length, 1);
  console.log('Yeniden başlatma geçti · aynı depo referansı ve tek sevk hareketi');

  await stop(warehouse);
  const offline = await submitted(api, 'OFFLINE-' + suffix, 1, 'ELV-30');
  const review = await atState(api, offline.dispatch.id, 'NeedsReview');
  assert.equal(review.attempts.filter((attempt) => attempt.result === 'Network').length, 3);
  assert.equal((await api.inventory('ELV-30')).reserved, initial.reserved + 1);
  await api.post('/api/v1/orders/' + offline.order.id + '/ship', {}, [409]);
  await api.post('/api/v1/orders/' + offline.order.id + '/cancel', { reason: 'Belirsiz sevk' }, [409]);
  warehouse = await start('warehouse', warehousePort, { Simulator__FirstReplyDelayMs: '0' });
  const retry = await api.post(dispatchPath(offline.dispatch.id) + '/retry', {}, [202]);
  assert.equal(retry.value.id, offline.dispatch.id);
  await atState(api, offline.dispatch.id, 'Completed');
  const final = await api.inventory('ELV-30');
  assert.equal(final.reserved, initial.reserved);
  assert.equal(final.physical, initial.physical - 3);
  console.log('Depo kesintisi geçti · rezervasyon korundu, aynı referansla sevk tamamlandı');
} catch (error) {
  console.error('Doğrulama günlükleri', logs);
  throw error;
} finally {
  await Promise.all([...apps].map((proc) => stop(proc)));
}
