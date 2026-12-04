import { existsSync } from 'node:fs';
import { setTimeout as sleep } from 'node:timers/promises';

export function loadDemoConfig() {
  process.loadEnvFile(existsSync('.env') ? '.env' : '.env.example');
}

export function apiClient(base) {
  const cookies = new Map();
  let csrf = '';

  async function request(path, { method = 'GET', body, headers = {}, expected = [200] } = {}) {
    const response = await fetch(base + path, {
      method,
      headers: {
        ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
        ...(cookies.size ? { Cookie: [...cookies].map(([name, value]) => name + '=' + value).join('; ') } : {}),
        ...(csrf ? { 'X-Orderflow-XSRF': csrf } : {}),
        ...headers,
      },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      signal: AbortSignal.timeout(5_000),
    });
    for (const cookie of response.headers.getSetCookie()) {
      const [pair] = cookie.split(';', 1);
      const divider = pair.indexOf('=');
      const name = pair.slice(0, divider);
      const value = pair.slice(divider + 1);
      if (value) cookies.set(name, value);
      else cookies.delete(name);
    }
    if (cookies.has('Orderflow-XSRF')) csrf = cookies.get('Orderflow-XSRF');
    const text = await response.text();
    let value;
    if (text) {
      try { value = JSON.parse(text); }
      catch { value = text; }
    }
    if (!expected.includes(response.status))
      throw new Error(method + ' ' + path + ' → ' + response.status + ' ' + text);
    return { status: response.status, value };
  }

  const post = (path, body = {}, expected = [200]) => request(path, { method: 'POST', body, expected });

  return {
    request,
    post,
    async login() {
      await request('/api/v1/session/csrf', { expected: [204] });
      await post('/api/v1/session/login', {
        username: process.env.Operator__Username ?? 'operator',
        password: process.env.Operator__Password,
      });
      await request('/api/v1/session/csrf', { expected: [204] });
    },
    async intake(channel, body, expected = [201]) {
      return request('/api/v1/intake/' + channel + '/orders', {
        method: 'POST', body, expected,
        headers: { 'X-Channel-Key': channel === 'web' ? process.env.Intake__WebKey : process.env.Intake__MarketplaceKey },
      });
    },
    async inventory(sku) {
      return (await request('/api/v1/inventory')).value.find((item) => item.sku === sku);
    },
  };
}

export async function waitFor(description, probe, timeoutMs = 15_000) {
  const deadline = Date.now() + timeoutMs;
  let lastError;
  do {
    try {
      const result = await probe();
      if (result) return result;
    } catch (error) {
      lastError = error;
    }
    await sleep(150);
  } while (Date.now() < deadline);
  throw new Error(description + ' zamanında tamamlanmadı.', { cause: lastError });
}
