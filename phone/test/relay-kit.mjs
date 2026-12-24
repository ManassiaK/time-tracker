// What the relay's tests share: a real local D1 (wrangler's, in memory) and the relay's handlers called in Node, each call
// with a clock, an address and switches of its own. Every answer goes through `call`, which checks the headers it must have.
import { after, before, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createHash, randomBytes } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { getPlatformProxy } from 'wrangler';
import worker, { schema } from '../relay/worker.js';

export const relay = name => fileURLToPath(new URL('../relay/' + name, import.meta.url));
export const PAGE = 'https://manassiak.github.io', DAY = 86400, T0 = Date.UTC(2026, 11, 23, 15, 5, 11) / 1000;
export let db;
let proxy;
before(async () => { proxy = await getPlatformProxy({ configPath: relay('wrangler.jsonc'), persist: false }); db = proxy.env.DB; });
after(() => proxy.dispose());
beforeEach(async () => {
  await db.batch(schema().map(s => db.prepare(s)));
  await db.batch(['feeds', 'blobs', 'codes', 'counts'].map(t => db.prepare('DELETE FROM ' + t)));
});

// ---- helpers
export const id = () => randomBytes(16).toString('hex'), token = () => randomBytes(32).toString('base64url');
export const sha = data => createHash('sha256').update(data).digest('hex');
/** Bytes that look like an envelope; `size` is rounded down to a length an envelope can have. */
export function envelope(size = 84) {
  const b = new Uint8Array(randomBytes(52 + Math.floor((size - 52) / 16) * 16));
  b.set([0x54, 0x54, 0x46, 1]);
  return b;
}
export const sql = async (text, ...values) => (await db.prepare(text).bind(...values).all()).results;
export const count = async what => (await sql('SELECT n FROM counts WHERE what = ?', what))[0]?.n ?? 0;
export const everything = async () => JSON.stringify(await Promise.all(['feeds', 'blobs', 'codes', 'counts'].map(t => sql('SELECT * FROM ' + t))));

/** One request. `now`: seconds after T0. Gives { status, headers, bytes, text }. */
export async function call(method, path, { body, as, origin, ip = '203.0.113.7', now = 0, headers = {}, DB = db, ...env } = {}) {
  const h = { 'User-Agent': 'TimeTracker/test', ...headers };
  if (ip) h['CF-Connecting-IP'] = ip;
  if (as) h.Authorization = 'Bearer ' + as;
  if (origin !== undefined) h.Origin = origin;
  const res = await worker.fetch(new Request('https://relay.test' + path, { method, headers: h, body }), { DB, NOW: T0 + now, ...env });
  const bytes = new Uint8Array(await res.arrayBuffer()), text = new TextDecoder().decode(bytes);
  const what = `${method} ${path} -> ${res.status}`, is = (name, value) => assert.equal(res.headers.get(name), value, `${what}: ${name}`);
  is('Access-Control-Allow-Origin', PAGE);
  is('Access-Control-Expose-Headers', 'X-Hash, X-Stored, X-Now, Retry-After');
  is('Cache-Control', 'no-store');
  is('X-Content-Type-Options', 'nosniff');
  is('Content-Type', /^\{"(ok|every)":/.test(text) ? 'application/json' : 'application/octet-stream');
  if (res.status >= 400) assert.equal(bytes.length, 0, what + ': an error has no body');
  assert.equal(res.headers.has('Retry-After'), res.status === 429 || res.status === 503, what + ': Retry-After');
  if (res.status === 429) is('Retry-After', String(DAY - (T0 + now) % DAY));
  return { status: res.status, headers: res.headers, bytes, text };
}
export const status = async (...args) => (await call(...args)).status;
export const put = (feed, as, name = 'head', more = {}) => status('PUT', `/v1/f/${feed}/${name}`, { body: envelope(), as, ...more });
export const get = (feed, name = 'head', more = {}) => call('GET', `/v1/f/${feed}/${name}`, more);
export const cron = (now, env = {}) => worker.scheduled({ scheduledTime: (T0 + now) * 1000 }, { DB: db, ...env });

/** The database, with the first `n` reads held back until all of them are done: requests that truly come at once. */
export function atOnce(n) {
  let waiting = 0, open; const gate = new Promise(r => { open = r; });
  return new Proxy(db, { get: (target, key) => key !== 'batch' ? target[key].bind(target) : async list => {
    const mine = waiting < n && ++waiting, result = await target.batch(list);
    if (mine === n) open();
    if (mine) await gate;
    return result;
  } });
}

/** One request of every kind there is, and two there are not. */
export const id0 = 'c1502b736b38c16524cd84bb193a50e8';
export const REQUESTS = [['GET', '/v1/'], ['PUT', `/v1/f/${id0}/head`], ['GET', `/v1/f/${id0}/head`], ['DELETE', `/v1/f/${id0}/head`], ['DELETE', `/v1/f/${id0}`],
  ['POST', `/v1/p/${id0}`], ['POST', `/v1/p/${id0}/take`], ['OPTIONS', `/v1/f/${id0}/head`], ['GET', '/'], ['PATCH', '/v1/x']];
