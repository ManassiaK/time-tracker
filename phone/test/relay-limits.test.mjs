// The relay's limits (PROTOCOL.md, section 4) with its own numbers, requests that come at once, and what they cost the database.
import test from 'node:test';
import assert from 'node:assert/strict';
import { DAY, REQUESTS, T0, atOnce, call, count, cron, db, envelope, get, id, put, sql, status, token } from './relay-kit.mjs';

// ---- limits, with the relay's own numbers
test('a blob of 64 KB, no more', async () => {
  const feed = id(), as = token(), body = envelope(65536);
  assert.equal(await put(feed, as, 'head', { body }), 201);
  assert.deepEqual((await get(feed)).bytes, body);
  assert.equal(await put(feed, as, 'head', { body: new Uint8Array(65536) }), 400, 'the limit itself is no length an envelope can have');
  assert.equal(await put(feed, as, 'head', { body: new Uint8Array(65537) }), 413);
  assert.equal(await put(feed, as, 'head', { body: envelope(), headers: { 'Content-Length': '65537' } }), 413, 'said so before it is read');
  assert.equal(await put(feed, as, 'head', { body: envelope(84), BLOB: '84' }), 200);
  assert.equal(await put(feed, as, 'head', { body: envelope(100), BLOB: '99' }), 413);
});

test('a code of 1 KB, no more', async () => {
  assert.equal(await status('POST', '/v1/p/' + id(), { body: envelope(1024) }), 201);
  assert.equal(await status('POST', '/v1/p/' + id(), { body: new Uint8Array(1025) }), 413);
});

const month = i => `m-${2000 + Math.floor(i / 12)}-${String(i % 12 + 1).padStart(2, '0')}`;
/** Gives a feed `n` more months of `size` bytes each, as if they had been PUT. */
async function fill(feed, n, size = 84) {
  await db.batch(Array.from({ length: n }, (_, i) => db.prepare("INSERT INTO blobs (feed, name, size, hash, stored, body) VALUES (?, ?, ?, 'x', ?, x'00')").bind(feed, month(i), size, T0)));
  await sql('UPDATE feeds SET blobs = blobs + ?, bytes = bytes + ? WHERE id = ?', n, n * size, feed);
}
const sums = async () => { const [row] = await sql('SELECT blobs, bytes FROM feeds'), [real] = await sql('SELECT COUNT(*) AS blobs, SUM(size) AS bytes FROM blobs'); assert.deepEqual(row, real); };

test('a feed of 200 blobs', async () => {
  const feed = id(), as = token();
  await put(feed, as, month(198)); await fill(feed, 198);
  assert.equal(await put(feed, as, month(199)), 200, 'the 200th');
  assert.equal(await put(feed, as, 'head'), 413, 'one name too many');
  assert.equal(await put(feed, as, month(7)), 200, 'a name that is there is no new one');
  await status('DELETE', `/v1/f/${feed}/${month(7)}`, { as });
  assert.equal(await put(feed, as, 'head'), 200);
  await sums();
});

test('a feed of 2 MB', async () => {
  const feed = id(), as = token(), big = envelope(65536).length;
  await put(feed, as, 'head', { body: envelope(65536) }); await fill(feed, 31, big);
  assert.equal(await put(feed, as, 'head', { body: envelope(65536) }), 200, 'the old size is given back');
  assert.equal(await put(feed, as, 'names', { body: envelope(384) }), 200, '32 of the biggest and this are 12 bytes under');
  assert.equal(await put(feed, as, month(40), { body: envelope(68) }), 413);
  assert.equal(await put(feed, as, 'names', { body: envelope(400) }), 413);
  await sums();
});

test('400 writes a day to one feed, deletes too; switching off is never refused', async () => {
  const feed = id(), as = token(), next = { now: DAY - T0 % DAY };
  await put(feed, as);
  await sql('UPDATE feeds SET writes = 398');
  assert.equal(await put(feed, as), 200);
  assert.equal(await status('DELETE', `/v1/f/${feed}/names`, { as }), 204, 'the 400th');
  assert.equal(await put(feed, as), 429);
  assert.equal(await status('DELETE', `/v1/f/${feed}/head`, { as }), 429);
  assert.equal(await status('DELETE', `/v1/f/${feed}`, { as }), 204);
  assert.equal(await put(feed, as), 429, 'and coming back is a write');
  assert.equal(await put(feed, as, 'head', next), 201, 'the next UTC day counts from nothing');
  assert.equal((await sql('SELECT writes FROM feeds'))[0].writes, 1);
});

test('30,000 writes a day in all', async () => {
  const feed = id(), as = token();
  await put(feed, as);
  await sql("UPDATE counts SET n = 29999 WHERE what = 'writes'");
  assert.equal(await put(feed, as), 200);
  assert.equal(await put(feed, as), 429);
  assert.equal(await put(id(), token()), 429, 'a new feed too');
  assert.equal(await count('writes'), 30000);
  assert.equal(await put(feed, as, 'head', { now: DAY }), 200);
});

test('20 new feeds a day from one address, 200 in all; feeds that are there go on', async () => {
  const feed = id(), as = token();
  await put(feed, as);
  for (let i = 0; i < 19; i++) assert.equal(await put(id(), token()), 201);
  assert.equal(await put(id(), token()), 429);
  assert.equal(await put(feed, as), 200);
  assert.equal(await put(id(), token(), 'head', { ip: '203.0.113.8' }), 201, 'another address');
  assert.equal(await put(id(), token(), 'head', { now: DAY }), 201, 'the next day');
  await sql("UPDATE counts SET n = 199 WHERE what = 'feeds'");
  assert.equal(await put(id(), token(), 'head', { ip: '203.0.113.9' }), 201);
  assert.equal(await put(id(), token(), 'head', { ip: '203.0.113.10' }), 429);
  assert.equal(await put(feed, as), 200);
});

test('30 codes a day from one address, 3,000 in all; a refused one is not counted', async () => {
  const twice = '/v1/p/' + id(), body = envelope();
  await status('POST', twice, { body });
  assert.equal(await status('POST', twice, { body, now: 1 }), 409);
  for (let i = 0; i < 29; i++) assert.equal(await status('POST', '/v1/p/' + id(), { body }), 201);
  assert.equal(await status('POST', '/v1/p/' + id(), { body }), 429);
  assert.equal(await status('POST', twice + '/take'), 200, 'taking is not counted');
  assert.equal(await status('POST', '/v1/p/' + id(), { body, now: DAY }), 201);
  await sql("UPDATE counts SET n = 2999 WHERE what = 'codes'");
  assert.equal(await status('POST', '/v1/p/' + id(), { body, ip: '203.0.113.8' }), 201);
  assert.equal(await status('POST', '/v1/p/' + id(), { body, ip: '203.0.113.9' }), 429);
});

const crowd = (n, bytes) => sql(`WITH RECURSIVE i(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM i WHERE n < ?1)
  INSERT INTO feeds (id, token, made, written, blobs, bytes, day, writes) SELECT printf('%032x', n), 'x', ?2, ?2, 1, ?3, '2026-12-23', 1 FROM i`, n, T0, bytes);

test('no new feed past 500 live ones; a tombstone has its place', async () => {
  const feed = id(), as = token();
  await put(feed, as); await status('DELETE', `/v1/f/${feed}`, { as });
  await crowd(499, 84);
  assert.equal(await put(id(), token()), 201, 'the 500th');
  assert.equal(await put(id(), token()), 403);
  assert.equal(await put(feed, as), 201);
});

test('past 400 MB neither a new feed nor a tombstone; feeds that are there go on', async () => {
  const feed = id(), old = id(), as = token();
  await put(old, as); await put(feed, as); await status('DELETE', `/v1/f/${feed}`, { as });
  await crowd(200, 2097152);
  assert.equal(await put(id(), token()), 403);
  assert.equal(await put(feed, as), 403);
  assert.equal(await put(old, as), 200);
});

test('OPEN = 0 refuses new feeds, nothing else', async () => {
  const feed = id(), gone = id(), as = token(), closed = { OPEN: '0' };
  await put(feed, as); await put(gone, as); await status('DELETE', `/v1/f/${gone}`, { as });
  assert.equal(await put(id(), token(), 'head', closed), 403);
  assert.equal(await put(feed, as, 'head', closed), 200);
  assert.equal(await put(gone, as, 'head', closed), 201);
  assert.equal(await status('POST', '/v1/p/' + id(), { body: envelope(), ...closed }), 201);
  assert.equal(await put(id(), token(), 'head', { OPEN: '1' }), 201);
});

test('a limit can be changed by a variable, and nonsense in one is not a limit', async () => {
  const feed = id(), as = token();
  const every = async EVERY => (await call('PUT', `/v1/f/${feed}/head`, { body: envelope(), as, EVERY })).text;
  assert.deepEqual([await every('900'), await every(' 600 ')], ['{"every":900}', '{"every":600}']);
  for (const nonsense of ['', ' ', 'fast', undefined]) assert.equal(await every(nonsense), '{"every":300}');
  assert.equal(await put(feed, as, 'head', { FEED_WRITES: '6' }), 429);
  assert.equal(await put(feed, as, 'head', { FEED_WRITES: '7' }), 200);
});

// ---- at once
test('two first PUTs at once: one makes the feed, the other is refused', async () => {
  const feed = id(), DB = atOnce(2);
  assert.deepEqual((await Promise.all([put(feed, token(), 'head', { DB }), put(feed, token(), 'names', { DB })])).sort(), [201, 401]);
  assert.deepEqual(await sql('SELECT blobs, bytes, writes FROM feeds'), [{ blobs: 1, bytes: 84, writes: 1 }]);
  assert.equal((await sql('SELECT name FROM blobs')).length, 1, 'the loser left no blob');
  assert.deepEqual([await count('writes'), await count('feeds')], [1, 1]);
});

test('writes to one feed at once are each counted, and its sums stay right', async () => {
  const feed = id(), as = token();
  await put(feed, as);
  const DB = atOnce(3);
  assert.deepEqual(await Promise.all(['head', 'names', 'm-2026-11'].map(name => put(feed, as, name, { DB, body: envelope(500) }))), [200, 200, 200]);
  const [row] = await sql('SELECT blobs, bytes, writes FROM feeds'), [real] = await sql('SELECT COUNT(*) AS blobs, SUM(size) AS bytes FROM blobs');
  assert.deepEqual(row, { ...real, writes: 4 });
  assert.equal(await count('writes'), 4);
});

test('a burst from one address does not get past its caps', async () => {
  let DB = atOnce(27);
  const feeds = await Promise.all(Array.from({ length: 27 }, () => put(id(), token(), 'head', { DB })));
  assert.deepEqual([feeds.filter(s => s === 201).length, feeds.filter(s => s === 429).length], [20, 7]);
  DB = atOnce(40);
  const codes = await Promise.all(Array.from({ length: 40 }, () => status('POST', '/v1/p/' + id(), { DB, body: envelope() })));
  assert.deepEqual([codes.filter(s => s === 201).length, codes.filter(s => s === 429).length], [30, 10]);
  assert.equal((await sql('SELECT id FROM codes')).length, 30);
});

test('two takes at once: one gets the code', async () => {
  const code = '/v1/p/' + id();
  await status('POST', code, { body: envelope() });
  const got = await Promise.all(Array.from({ length: 4 }, () => status('POST', code + '/take')));
  assert.deepEqual(got.sort(), [200, 410, 410, 410]);
});

// ---- the database
test('an empty database: the first request makes the tables, whatever it is', async () => {
  const feed = id(), as = token();
  const first = [[() => put(feed, as), 201], [async () => (await get(feed)).status, 404], [() => status('DELETE', `/v1/f/${feed}`, { as }), 404],
    [() => status('DELETE', `/v1/f/${feed}/head`, { as }), 404], [() => status('POST', '/v1/p/' + feed, { body: envelope() }), 201], [() => status('POST', `/v1/p/${feed}/take`), 404], [() => cron(0), undefined]];
  for (const [request, answer] of first) {
    await db.batch(['feeds', 'blobs', 'codes', 'counts'].map(t => db.prepare('DROP TABLE ' + t)));
    assert.equal(await request(), answer);
    assert.equal((await sql("SELECT name FROM sqlite_master WHERE name IN ('feeds', 'feeds_dead', 'blobs', 'codes', 'counts')")).length, 5);
  }
});

test('a database that refuses is 503, never an error page', async () => {
  const no = async () => { throw new Error('D1_ERROR: too many rows written today'); };
  const statement = { bind: () => statement, all: no, first: no, run: no }, DB = { prepare: () => statement, batch: no };
  for (const r of REQUESTS.slice(1, 7)) {
    const res = await call(r[0], r[1], { as: token(), body: ['PUT', 'POST'].includes(r[0]) ? envelope() : undefined, DB });
    assert.deepEqual([res.status, res.headers.get('Retry-After')], [503, '600'], String(r));
  }
});

test('a routine PUT writes three rows and reads a handful, however big the feed is', async () => {
  const feed = id(), as = token();
  await put(feed, as); await fill(feed, 150);
  const cost = async request => {
    let read = 0, written = 0;
    const DB = new Proxy(db, { get: (target, key) => key !== 'batch' ? target[key].bind(target) : async list => {
      const all = await target.batch(list);
      for (const { meta } of all) { read += meta.rows_read; written += meta.rows_written; }
      return all;
    } });
    await request({ DB });
    return { read, written };
  };
  const routine = await cost(more => put(feed, as, 'head', more));
  assert.equal(routine.written, 3);
  assert.ok(routine.read <= 12, 'rows read: ' + routine.read);
  const look = await cost(more => get(feed, 'head', more));
  assert.equal(look.written, 0);
  assert.ok(look.read <= 3, 'rows read: ' + look.read);
  const code = '/v1/p/' + id();
  await status('POST', '/v1/p/' + id(), { body: envelope() });
  assert.equal((await cost(more => status('POST', code, { body: envelope(), ...more }))).written, 3, 'a code');
  assert.equal((await cost(more => status('POST', code + '/take', more))).written, 1, 'a take');
});

test('counting the live feeds does not read the tombstones', async () => {
  await crowd(300, 84);
  await sql('UPDATE feeds SET dead = 1, blobs = 0, bytes = 0');
  const { meta } = await db.prepare('SELECT COUNT(*) AS n, COALESCE(SUM(bytes), 0) AS held FROM feeds WHERE dead = 0').all();
  assert.ok(meta.rows_read <= 2, 'rows read: ' + meta.rows_read);
});

test('the cron takes the day\'s counters, the salt and the scrambled addresses with it', async () => {
  await put(id(), token()); await status('POST', '/v1/p/' + id(), { body: envelope() });
  const kept = await sql('SELECT what FROM counts ORDER BY what');
  assert.equal(kept.length, 6);
  assert.ok(!JSON.stringify(await sql('SELECT * FROM counts')).includes('203.0.113'), 'no address as it is');
  await cron(60);
  assert.equal((await sql('SELECT what FROM counts')).length, 6, 'today\'s stay');
  await cron(DAY);
  assert.deepEqual([await sql('SELECT * FROM counts'), await sql('SELECT * FROM codes')], [[], []]);
});
