// The relay against PROTOCOL.md, section 4: the request table, who may ask, and the files. Its limits: relay-limits.test.mjs.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { unstable_readConfig } from 'wrangler';
import { address, schema } from '../relay/worker.js';
import { DAY, PAGE, REQUESTS, T0, call, cron, envelope, everything, get, id, id0, put, relay, sha, sql, status, token } from './relay-kit.mjs';

// ---- the request table
test('GET /v1/ says it is there, without the database', async () => {
  const r = await call('GET', '/v1/', { DB: null });
  assert.deepEqual([r.status, r.text], [200, '{"ok":true}']);
});

test('PUT: 201 makes the feed, then 200; both say how often to come', async () => {
  const feed = id(), as = token();
  const first = await call('PUT', `/v1/f/${feed}/head`, { body: envelope(), as });
  assert.deepEqual([first.status, first.text], [201, '{"every":300}']);
  const next = await call('PUT', `/v1/f/${feed}/names`, { body: envelope(), as });
  assert.deepEqual([next.status, next.text], [200, '{"every":300}']);
  const [row] = await sql('SELECT * FROM feeds');
  assert.equal(row.token, sha(as), 'only the hash of the token is kept');
  assert.deepEqual([row.blobs, row.bytes, row.writes, row.made, row.written, row.dead], [2, 168, 2, T0, T0, 0]);
});

test('GET: the same bytes, with the hash and the two times; ?if= sends nothing twice', async () => {
  const feed = id(), as = token(), body = envelope(5000);
  await put(feed, as, 'head', { body });
  const r = await get(feed, 'head', { now: 90, origin: PAGE });
  assert.equal(r.status, 200);
  assert.deepEqual(r.bytes, body);
  assert.deepEqual(['X-Hash', 'X-Stored', 'X-Now'].map(h => r.headers.get(h)), [sha(body).slice(0, 16), String(T0), String(T0 + 90)]);
  const same = await get(feed, 'head?if=' + r.headers.get('X-Hash'), { now: 95 });
  assert.deepEqual([same.status, same.bytes.length, same.headers.get('X-Stored'), same.headers.get('X-Now')], [204, 0, String(T0), String(T0 + 95)]);
  assert.equal((await get(feed, 'head?if=0123456789abcdef')).status, 200);
  assert.equal((await get(feed, 'head?if=')).status, 200);
});

test('a real envelope of the shared vectors comes back as it went in', async () => {
  const v = JSON.parse(readFileSync(new URL('../../docs/phone/reference/vectors.json', import.meta.url), 'utf8'));
  const body = new Uint8Array(Buffer.from(v.open.envelope, 'hex'));
  assert.equal(await put(v.id, v.token, v.open.name, { body }), 201);
  assert.deepEqual((await get(v.id, v.open.name)).bytes, body);
});

test('DELETE of a blob: 204, also when it is gone, and the feed adds up again', async () => {
  const feed = id(), as = token();
  await put(feed, as); await put(feed, as, 'm-2026-11', { body: envelope(500) });
  for (let i = 0; i < 2; i++) assert.equal(await status('DELETE', `/v1/f/${feed}/m-2026-11`, { as }), 204);
  assert.equal((await get(feed, 'm-2026-11')).status, 404);
  assert.equal((await get(feed)).status, 200);
  const [row] = await sql('SELECT blobs, bytes, writes FROM feeds');
  assert.deepEqual(row, { blobs: 1, bytes: 84, writes: 4 });
  assert.equal(await status('DELETE', `/v1/f/${id()}/head`, { as }), 404);
  assert.equal(await status('DELETE', `/v1/f/${feed}/head`, { as: token() }), 401);
  assert.equal(await status('DELETE', `/v1/f/${feed}/head`), 401);
});

test('DELETE of a feed leaves a tombstone, which its own token alone can bring back', async () => {
  const feed = id(), as = token();
  await put(feed, as); await put(feed, as, 'names');
  assert.equal(await status('DELETE', `/v1/f/${feed}`), 401);
  assert.equal(await status('DELETE', `/v1/f/${feed}`, { as: token() }), 401);
  assert.equal((await get(feed)).status, 200, 'a wrong token deletes nothing');
  assert.equal(await status('DELETE', `/v1/f/${id()}`, { as }), 404);
  for (let i = 0; i < 2; i++) assert.equal(await status('DELETE', `/v1/f/${feed}`, { as, now: 5 + i }), 204);
  assert.deepEqual(await sql('SELECT blobs, bytes, dead FROM feeds'), [{ blobs: 0, bytes: 0, dead: T0 + 5 }]);
  assert.deepEqual(await sql('SELECT name FROM blobs'), []);
  for (const name of ['head', 'names', 'm-2026-01', 'i-a']) assert.equal((await get(feed, name)).status, 410);
  assert.equal(await status('DELETE', `/v1/f/${feed}/head`, { as }), 204, 'a blob of a tombstone counts as gone');
  assert.equal(await put(feed, token()), 401);
  assert.equal(await put(feed, as), 201);
  assert.equal(await put(feed, as), 200);
  assert.equal((await get(feed)).status, 200);
  assert.equal((await get(feed, 'names')).status, 404, 'the old blobs stay gone');
  assert.deepEqual(await sql('SELECT blobs, bytes, dead FROM feeds'), [{ blobs: 1, bytes: 84, dead: 0 }]);
});

test('a feed nobody wrote to for 90 days becomes a tombstone, and a tombstone stays for good', async () => {
  const feed = id(), other = id(), as = token();
  await put(feed, as); await put(other, as, 'head', { now: 10 });
  await cron(90 * DAY);
  assert.equal((await get(feed)).status, 200, '90 days to the second are not over');
  await cron(90 * DAY + 1);
  assert.deepEqual([(await get(feed)).status, (await get(other)).status], [410, 200]);
  assert.equal(await put(feed, token(), 'head', { now: 91 * DAY }), 401);
  assert.equal(await put(feed, as, 'head', { now: 91 * DAY }), 201);
  assert.equal(await status('DELETE', `/v1/f/${feed}`, { as, now: 92 * DAY }), 204);
  for (let quarter = 2; quarter <= 41; quarter++) await cron(quarter * 90 * DAY);   // ten years
  assert.equal((await get(feed, 'head', { now: 3720 * DAY })).status, 410);
  assert.equal(await put(feed, token(), 'head', { now: 3720 * DAY }), 401);
  assert.equal(await put(feed, as, 'head', { now: 3720 * DAY }), 201);
});

test('a code: stored once, handed out once, never put back', async () => {
  const code = '/v1/p/' + id(), body = envelope(150);
  assert.equal(await status('POST', code + '/take'), 404, 'never there');
  assert.equal(await status('POST', code, { body, origin: PAGE }), 201);
  assert.equal(await status('POST', code, { body, now: 1 }), 409);
  const taken = await call('POST', code + '/take', { now: 599, origin: PAGE });
  assert.equal(taken.status, 200);
  assert.deepEqual(taken.bytes, body);
  assert.deepEqual(await sql('SELECT used, length(body) AS n FROM codes'), [{ used: 1, n: 0 }], 'the envelope is gone with the answer');
  assert.equal(await status('POST', code + '/take', { now: 600 }), 410);
  for (const now of [600, 5000]) assert.equal(await status('POST', code, { body, now }), 409, 'a used code cannot be put back');
  await cron(599);
  assert.equal(await status('POST', code + '/take', { now: 599 }), 410, 'the cron leaves a code of under ten minutes');
  await cron(DAY);
  assert.equal(await status('POST', code + '/take', { now: DAY }), 404);
});

test('a code runs out after ten minutes, and its id is free again', async () => {
  const code = '/v1/p/' + id(), again = envelope(200);
  assert.equal(await status('POST', code, { body: envelope() }), 201);
  assert.equal(await status('POST', code + '/take', { now: 600 }), 404);
  assert.equal(await status('POST', code, { body: again, now: 600 }), 201);
  assert.deepEqual((await call('POST', code + '/take', { now: 1199 })).bytes, again);
});

// ---- who may ask, and for what
const ask = ([method, path], more) => status(method, path, { as: 'A'.repeat(43), body: ['PUT', 'POST'].includes(method) ? envelope() : undefined, ...more });

test('another website is 403 before anything is counted or stored; the page and a program are not', async () => {
  const before = await everything();
  for (const origin of ['https://example.com', 'null', '', 'http://manassiak.github.io', 'https://manassiak.github.io.example.com', 'https://MANASSIAK.github.io'])
    for (const r of REQUESTS) assert.equal(await ask(r, { origin }), 403, `${r} from ${origin}`);
  assert.equal(await everything(), before);
  for (const r of REQUESTS) assert.notEqual(await ask(r, { origin: PAGE }), 403, `${r} from the page`);
  for (const r of REQUESTS) assert.notEqual(await ask(r), 403, `${r} from a program`);
});

test('OFF answers everything with 503 and touches nothing', async () => {
  for (const r of REQUESTS) assert.equal(await ask(r, { OFF: '1', DB: null }), 503);
  assert.equal((await call('GET', '/v1/', { OFF: ' 1 ' })).headers.get('Retry-After'), '3600');
  for (const OFF of ['0', '']) assert.equal(await status('GET', '/v1/', { OFF }), 200);
});

test('no path lists anything, and only the paths of the table exist', async () => {
  await put(id0, token()); await status('POST', '/v1/p/' + id0, { body: envelope() });
  for (const path of ['/', '/v1', '/v1/f', '/v1/f/', `/v1/f/${id0}`, `/v1/f/${id0}/`, '/v1/p', '/v1/p/', `/v1/p/${id0}`, `/v1/p/${id0}/take`, '/v2/', `/v2/f/${id0}/head`, `/v1/f/${id0}/head/x`])
    assert.equal(await status('GET', path), 404, path);
  for (const [method, path] of [['POST', `/v1/f/${id0}/head`], ['PUT', `/v1/f/${id0}`], ['PUT', `/v1/p/${id0}`], ['DELETE', `/v1/p/${id0}`], ['POST', `/v1/p/${id0}/drop`], ['HEAD', `/v1/f/${id0}/head`], ['POST', '/v1/']])
    assert.equal(await status(method, path), 404, method + ' ' + path);
  const r = await call('OPTIONS', `/v1/f/${id0}/head`, { origin: PAGE });
  assert.deepEqual([r.status, r.headers.get('Access-Control-Allow-Methods')], [204, 'GET, POST']);
});

test('400: a bad id, a bad name, a body that is no envelope', async () => {
  const as = token();
  for (const bad of ['x', id0.toUpperCase(), id0 + '0', id0.slice(1), '%2Fhead', "'%20OR%201=1"]) {
    assert.equal(await put(bad, as), 400, bad);
    assert.equal(await status('POST', '/v1/p/' + bad, { body: envelope() }), 400, bad);
    assert.equal(await status('DELETE', '/v1/f/' + bad, { as }), 400, bad);
  }
  for (const bad of ['Head', 'm-2026-1', 'm-26-11', 'm-2026-11x', 'i-', 'i-g', 'i-A', 'i-10', 'pair', 'head%20']) assert.equal(await put(id0, as, bad), 400, bad);
  const wrong = envelope(); wrong[3] = 2;
  for (const body of [undefined, new Uint8Array(), envelope().slice(0, 52), envelope().slice(0, 83), new Uint8Array([...envelope(), 1]), wrong]) {
    assert.equal(await put(id0, as, 'head', { body }), 400);
    assert.equal(await status('POST', '/v1/p/' + id0, { body }), 400);
  }
  assert.deepEqual(await sql('SELECT id FROM feeds'), []);
});

test('401: no token, half a token, somebody else\'s; it costs nothing', async () => {
  const feed = id(), as = token();
  for (const bad of [undefined, 'x', as + 'A', as.slice(1), as.slice(1) + '=']) assert.equal(await put(feed, bad), 401);
  assert.equal(await put(feed, as), 201);
  const before = await everything();
  assert.equal(await put(feed, token()), 401);
  assert.equal(await everything(), before);
});

// ---- the files
test('what counts as one address', () => {
  assert.equal(address('203.0.113.7'), '203.0.113.7');
  assert.equal(address('::ffff:203.0.113.7'), '203.0.113.7');
  for (const same of ['2001:db8:1:2:3:4:5:6', '2001:db8:1:2::1', '2001:0DB8:0001:0002:ffff::', '2001:db8:1:2::']) assert.equal(address(same), '2001:db8:1:2::/64', same);
  assert.equal(address('2001:db8::1'), '2001:db8:0:0::/64');
  assert.equal(address('2001:db8:0:1::1'), '2001:db8:0:1::/64');
  assert.equal(address('::1'), '0:0:0:0::/64');
  for (const none of [null, undefined, '']) assert.equal(address(none), 'none');
});

test('the counters go by that address', async () => {
  for (let i = 0; i < 20; i++) assert.equal(await put(id(), token(), 'head', { ip: `2001:db8:1:2::${i + 1}` }), 201);
  assert.equal(await put(id(), token(), 'head', { ip: '2001:db8:1:2:ffff::9' }), 429);
  assert.equal(await put(id(), token(), 'head', { ip: '2001:db8:1:3::1' }), 201);
  assert.equal(await put(id(), token(), 'head', { ip: null }), 201);
});

test('schema.sql is the Worker\'s own statements', () => {
  const text = readFileSync(relay('schema.sql'), 'utf8');
  assert.equal(text.slice(text.indexOf('\n') + 1), schema().join(';\n') + ';\n');
});

test('README.md: its SQL works on the relay\'s tables, and it names the Worker as the config does', async () => {
  const text = readFileSync(relay('README.md'), 'utf8'), statements = [...text.matchAll(/```sql\s+([^`]+?)\s*```/g)].map(m => m[1]);
  assert.equal(statements.length, 3);
  const burst = id(), real = id(), at = Number(/BETWEEN (\d+)/.exec(statements[1])[1]);
  await put(burst, token(), 'head', { now: at - T0 + 60 }); await put(real, token());
  assert.deepEqual((await sql(statements[0])).map(f => f.id), T0 > at ? [real, burst] : [burst, real]);
  await sql(statements[1]); await sql(statements[2]);
  assert.deepEqual([(await get(burst)).status, (await get(real)).status], [404, 200]);
  assert.deepEqual(await sql('SELECT feed FROM blobs'), [{ feed: real }]);
  const { name } = unstable_readConfig({ config: relay('wrangler.jsonc') });
  assert.ok(text.includes(`https://${name}.<your subdomain>.workers.dev/v1/`));
});

test('the Worker logs nothing, and its config is the one it was tested with', () => {
  assert.ok(!/console\s*\./.test(readFileSync(relay('worker.js'), 'utf8')));
  const c = unstable_readConfig({ config: relay('wrangler.jsonc') });
  assert.deepEqual([c.name, c.keep_vars, c.observability?.enabled, c.preview_urls, c.triggers.crons], ['time-tracker-relay', true, false, false, ['17 3 * * *']]);
  assert.deepEqual(c.vars, {}, 'OPEN, OFF and the limits are set in the dashboard, NOW nowhere');
});
