// The relay from outside, in Cloudflare's own runtime: what is really on the wire, and that the cron reaches it.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { startRelay } from './relay-dev.mjs';

let relay;
before(async () => { relay = await startRelay(); });
after(() => relay?.stop());

const HEADERS = { 'access-control-allow-origin': 'https://manassiak.github.io', 'access-control-expose-headers': 'X-Hash, X-Stored, X-Now, Retry-After',
  'cache-control': 'no-store', 'x-content-type-options': 'nosniff' };
async function call(method, path, { as, headers, ...more } = {}) {
  const res = await fetch(relay.url + path, { method, headers: { 'User-Agent': 'TimeTracker/test', ...(as && { Authorization: 'Bearer ' + as }), ...headers }, ...more });
  const body = new Uint8Array(await res.arrayBuffer());
  for (const [name, value] of Object.entries(HEADERS)) assert.equal(res.headers.get(name), value, `${method} ${path} -> ${res.status}: ${name}`);
  return { status: res.status, type: res.headers.get('content-type'), headers: res.headers, body };
}
const envelope = () => { const b = new Uint8Array(randomBytes(84)); b.set([0x54, 0x54, 0x46, 1]); return b; };
/** The cron as if `seconds` from now. */
const cron = seconds => fetch(`${relay.url}/cdn-cgi/handler/scheduled?cron=17+3+*+*+*&time=${Date.now() + seconds * 1000}`).then(r => r.status);

test('on the wire: a feed from its first PUT to its tombstone', async () => {
  const feed = '/v1/f/' + randomBytes(16).toString('hex'), as = randomBytes(32).toString('base64url'), body = envelope();
  const there = await call('GET', '/v1/');
  assert.deepEqual([there.status, there.type, new TextDecoder().decode(there.body)], [200, 'application/json', '{"ok":true}']);
  const made = await call('PUT', feed + '/head', { as, body });
  assert.deepEqual([made.status, made.type, new TextDecoder().decode(made.body)], [201, 'application/json', '{"every":300}']);
  const got = await call('GET', feed + '/head');
  assert.deepEqual([got.status, got.type], [200, 'application/octet-stream']);
  assert.deepEqual(got.body, body);
  assert.match(got.headers.get('x-hash'), /^[0-9a-f]{16}$/);
  assert.ok(Math.abs(got.headers.get('x-now') - Date.now() / 1000) < 60 && got.headers.get('x-stored') <= got.headers.get('x-now'));
  const same = await call('GET', feed + '/head?if=' + got.headers.get('x-hash'));
  assert.deepEqual([same.status, same.body.length], [204, 0]);
  assert.equal((await call('GET', feed + '/head', { headers: { Origin: 'https://example.com' } })).status, 403);
  assert.equal((await call('PUT', feed + '/head', { as, body: new Uint8Array(70000) })).status, 413);
  assert.equal((await call('PUT', feed + '/names', { body })).status, 401);
  assert.equal((await call('GET', '/')).status, 404);
  assert.equal((await call('DELETE', feed, { as })).status, 204);
  assert.equal((await call('GET', feed + '/head')).status, 410);
});

test('on the wire: a code once, and what the cron clears away', async () => {
  const code = '/v1/p/' + randomBytes(16).toString('hex'), body = envelope();
  assert.equal((await call('POST', code, { body })).status, 201);
  const taken = await call('POST', code + '/take');
  assert.equal(taken.status, 200);
  assert.deepEqual(taken.body, body);
  assert.equal((await call('POST', code + '/take')).status, 410);
  assert.equal(await cron(0), 200);
  assert.equal((await call('POST', code, { body })).status, 409, 'a used code under ten minutes stays');
  assert.equal(await cron(601), 200);
  assert.equal((await call('POST', code + '/take')).status, 404, 'then its row is gone');
  const feed = '/v1/f/' + randomBytes(16).toString('hex');
  assert.equal((await call('PUT', feed + '/head', { as: randomBytes(32).toString('base64url'), body })).status, 201);
  await cron(89 * 86400);
  assert.equal((await call('GET', feed + '/head')).status, 200);
  await cron(91 * 86400);
  assert.equal((await call('GET', feed + '/head')).status, 410);
});
