// The relay of Time Tracker's phone view: it keeps sealed blobs it cannot read and hands them out again.
// What it answers, and when, is docs/phone/PROTOCOL.md, section 4. How to deploy it: README.md beside this file.
// It never writes to a log: ids, tokens and addresses stay out of there.

/** Every limit, with PROTOCOL's values. A variable of the same name in the Worker's settings overrides one. */
const LIMITS = {
  BLOB: 65536, FEED_BLOBS: 200, FEED_BYTES: 3145728, FEED_WRITES: 400, WRITES: 30000,
  NEW_PER_ADDRESS: 20, NEW: 200, LIVE_FEEDS: 500, HELD_BYTES: 419430400,
  CODES_PER_ADDRESS: 30, CODES: 3000, CODE_BYTES: 1024, CODE_SECONDS: 600,
  FEED_DAYS: 90, EVERY: 300,
};

const PAGE = 'https://manassiak.github.io', DAY = 86400;
const HEADERS = {
  'Access-Control-Allow-Origin': PAGE,
  'Access-Control-Expose-Headers': 'X-Hash, X-Stored, X-Now, Retry-After',
  'Cache-Control': 'no-store',
  'X-Content-Type-Options': 'nosniff',
  'Content-Type': 'application/octet-stream',
};

/** The tables, made by the first request that misses them. schema.sql is the same text for reading. (A function: the
 *  runtime takes every other kind of export for a service of its own.) */
export function schema() {
  return [
`CREATE TABLE IF NOT EXISTS feeds (
  id      TEXT PRIMARY KEY,             -- 32 hex digits
  token   TEXT NOT NULL,                -- hex SHA-256 of the bearer token as sent
  made    INTEGER NOT NULL,             -- Unix seconds
  written INTEGER NOT NULL,             -- the last accepted write: the 90 days count from here
  dead    INTEGER NOT NULL DEFAULT 0,   -- 0 = live; else the Unix seconds since which it is a tombstone
  blobs   INTEGER NOT NULL DEFAULT 0,
  bytes   INTEGER NOT NULL DEFAULT 0,   -- of its blobs' bodies
  day     TEXT NOT NULL DEFAULT '',     -- the UTC day that writes counts
  writes  INTEGER NOT NULL DEFAULT 0    -- never 0 once the batch that made the feed is through
) WITHOUT ROWID`,
// so that counting the live feeds never reads the tombstones, which only ever grow in number
`CREATE INDEX IF NOT EXISTS feeds_dead ON feeds (dead)`,
`CREATE TABLE IF NOT EXISTS blobs (
  feed   TEXT NOT NULL,
  name   TEXT NOT NULL,
  size   INTEGER NOT NULL,
  hash   TEXT NOT NULL,                 -- X-Hash: the first 16 hex digits of SHA-256 over body
  stored INTEGER NOT NULL,              -- X-Stored
  body   BLOB NOT NULL,                 -- last, so that the columns before it are read without it
  PRIMARY KEY (feed, name)
) WITHOUT ROWID`,
`CREATE TABLE IF NOT EXISTS codes (     -- pairing codes; a used one keeps its row, body emptied, until the cron
  id   TEXT PRIMARY KEY,
  made INTEGER NOT NULL,
  used INTEGER NOT NULL DEFAULT 0,
  body BLOB NOT NULL
) WITHOUT ROWID`,
`CREATE TABLE IF NOT EXISTS counts (    -- the day's counters, and the day's salt
  day  TEXT NOT NULL,
  what TEXT NOT NULL,                   -- writes, feeds, codes, feeds:<address>, codes:<address>, salt
  n    INTEGER NOT NULL DEFAULT 0,
  salt TEXT,
  PRIMARY KEY (day, what)
) WITHOUT ROWID`,
  ];
}

export default {
  async fetch(request, env) {
    const origin = request.headers.get('Origin');
    if (origin !== null && origin !== PAGE) return reply(403);
    if (isSet(env.OFF, '1')) return reply(503, null, { 'Retry-After': 3600 });
    try {
      const work = await route(request, env);   // an answer, or what is left to do in the database
      return work instanceof Response ? work : await withTables(env.DB, work);
    } catch { return reply(503, null, { 'Retry-After': 600 }); }
  },

  /** Once a day: old codes, old counters (and with them the salt and the scrambled addresses), feeds nobody writes to. */
  async scheduled(controller, env) {
    const now = Math.floor(controller.scheduledTime / 1000), db = env.DB;
    const old = now - limit(env, 'FEED_DAYS') * DAY;
    await withTables(db, () => db.batch([
      db.prepare('DELETE FROM codes WHERE made <= ?').bind(now - limit(env, 'CODE_SECONDS')),
      db.prepare('DELETE FROM counts WHERE day < ?').bind(dayOf(now)),
      db.prepare('DELETE FROM blobs WHERE feed IN (SELECT id FROM feeds WHERE dead = 0 AND written < ?)').bind(old),
      db.prepare('UPDATE feeds SET dead = ?, blobs = 0, bytes = 0 WHERE dead = 0 AND written < ?').bind(now, old),
    ]));
  },
};

// ---- what is asked for

async function route(request, env) {
  const url = new URL(request.url), method = request.method;
  if (method === 'OPTIONS') return reply(204, null, { 'Access-Control-Allow-Methods': 'GET, POST' });
  if (url.pathname === '/v1/' && method === 'GET') return json(200, { ok: true });
  const m = /^\/v1\/([fp])\/([^/]+)(?:\/([^/]+))?$/.exec(url.pathname);
  if (!m) return reply(404);
  const [, kind, id, name] = m;
  const acts = kind === 'f'
    ? (name === undefined ? { DELETE: dropFeed } : { PUT: putBlob, DELETE: dropBlob, GET: getBlob })
    : (name === undefined ? { POST: storeCode } : name === 'take' ? { POST: takeCode } : {});
  if (!Object.hasOwn(acts, method)) return reply(404);
  if (!/^[0-9a-f]{32}$/.test(id)) return reply(400);
  if (kind === 'f' && name !== undefined && !/^(head|names|i-[0-9a-f]|m-\d{4}-\d{2})$/.test(name)) return reply(400);
  const now = env.NOW === undefined ? Math.floor(Date.now() / 1000) : Number(env.NOW);   // NOW: tests only
  return acts[method]({ request, env, db: env.DB, url, id, name, now, day: dayOf(now) });
}

async function putBlob(at) {
  const body = await envelope(at.request, limit(at.env, 'BLOB'));
  if (body instanceof Response) return body;
  const token = await tokenOf(at.request);
  if (!token) return reply(401);
  const blob = { body, size: body.length, hash: (await sha256(body)).slice(0, 16) };
  return () => untilItHolds(async () => {
    const { feed, had, writes } = await look(at);
    if (feed && feed.token !== token) return reply(401);
    const address = feed ? null : 'feeds:' + await scrambled(at);
    const no = feed ? feed.dead && await isFull(at, false) && reply(403) : await refuseNew(at, address);
    if (no) return no;
    if (tooManyWrites(at, feed, writes)) return tomorrow(at);
    const blobs = (feed ? feed.blobs : 0) + (had === undefined ? 1 : 0), bytes = (feed ? feed.bytes : 0) - (had || 0) + blob.size;
    if ((had === undefined && blobs > limit(at.env, 'FEED_BLOBS')) || bytes > limit(at.env, 'FEED_BYTES')) return reply(413);
    const done = feed ? await write(at, feed, [putInto(at, blob, SAME, same(at, feed))], blobs, bytes) : await create(at, token, address, blob);
    return done && json(feed && !feed.dead ? 200 : 201, { every: limit(at.env, 'EVERY') });
  });
}

async function dropBlob(at) {
  const token = await tokenOf(at.request);
  if (!token) return reply(401);
  return () => untilItHolds(async () => {
    const { feed, had, writes } = await look(at);
    if (!feed) return reply(404);
    if (feed.token !== token) return reply(401);
    if (feed.dead) return reply(204);
    if (tooManyWrites(at, feed, writes)) return tomorrow(at);
    const drop = at.db.prepare(`DELETE FROM blobs WHERE feed = ?1 AND name = ?6 AND ${SAME}`).bind(...same(at, feed), at.name);
    return await write(at, feed, [drop], feed.blobs - (had === undefined ? 0 : 1), feed.bytes - (had || 0)) && reply(204);
  });
}

/** Never counted and never refused for a limit: switching off has to work on a busy day too. */
async function dropFeed(at) {
  const token = await tokenOf(at.request);
  if (!token) return reply(401);
  return async () => {
    const [feed] = await at.db.batch([
      at.db.prepare('SELECT token FROM feeds WHERE id = ?').bind(at.id),
      at.db.prepare('DELETE FROM blobs WHERE feed = ?1 AND EXISTS (SELECT 1 FROM feeds WHERE id = ?1 AND token = ?2)').bind(at.id, token),
      at.db.prepare('UPDATE feeds SET dead = ?3, blobs = 0, bytes = 0 WHERE id = ?1 AND token = ?2 AND dead = 0').bind(at.id, token, at.now),
    ]);
    if (!feed.results.length) return reply(404);
    return reply(feed.results[0].token === token ? 204 : 401);
  };
}

async function getBlob(at) {
  return async () => {
    const [feeds, blobs] = await at.db.batch([
      at.db.prepare('SELECT dead FROM feeds WHERE id = ?').bind(at.id),
      at.db.prepare('SELECT hash, stored, CASE WHEN hash = ?3 THEN NULL ELSE body END AS body FROM blobs WHERE feed = ?1 AND name = ?2')
        .bind(at.id, at.name, at.url.searchParams.get('if') || ''),
    ]);
    const feed = feeds.results[0], blob = blobs.results[0];
    if (feed && feed.dead) return reply(410);
    if (!feed || !blob) return reply(404);
    const times = { 'X-Stored': blob.stored, 'X-Now': at.now };
    // D1 gives a BLOB back as a plain array of numbers
    return blob.body === null ? reply(204, null, times) : reply(200, new Uint8Array(blob.body), { 'X-Hash': blob.hash, ...times });
  };
}

async function storeCode(at) {
  const body = await envelope(at.request, limit(at.env, 'CODE_BYTES'));
  if (body instanceof Response) return body;
  return async () => {
    const db = at.db, address = 'codes:' + await scrambled(at), over = at.now - limit(at.env, 'CODE_SECONDS');
    if (await isUsedUp(at, address, 'CODES_PER_ADDRESS', 'codes', 'CODES')) return tomorrow(at);
    // the counters go up only for a code that went in; the caps are looked at again inside, where nothing can come between
    const count = what => db.prepare(`INSERT INTO counts (day, what, n) SELECT ?1, ?2, 1
      WHERE EXISTS (SELECT 1 FROM codes WHERE id = ?3 AND made = ?4 AND used = 0 AND body = ?5)
      ON CONFLICT (day, what) DO UPDATE SET n = n + 1`).bind(at.day, what, at.id, at.now, body);
    const [stored] = await db.batch([
      db.prepare(`INSERT INTO codes (id, made, used, body) SELECT ?1, ?2, 0, ?3
        WHERE ${below('?5', '?6')} AND ${below("'codes'", '?7')}
        ON CONFLICT (id) DO UPDATE SET made = excluded.made, body = excluded.body WHERE used = 0 AND made <= ?8`)
        .bind(at.id, at.now, body, at.day, address, limit(at.env, 'CODES_PER_ADDRESS'), limit(at.env, 'CODES'), over),
      count('codes'), count(address),
    ]);
    if (stored.meta.changes === 1) return reply(201);
    return await isUsedUp(at, address, 'CODES_PER_ADDRESS', 'codes', 'CODES') ? tomorrow(at) : reply(409);
  };
}

/** Hands a code's envelope out once. Its row stays, emptied, until the cron: a used code cannot be put back. */
async function takeCode(at) {
  return async () => {
    const over = at.now - limit(at.env, 'CODE_SECONDS');
    const [read, taken] = await at.db.batch([
      at.db.prepare('SELECT body, used FROM codes WHERE id = ?').bind(at.id),
      at.db.prepare("UPDATE codes SET body = x'', used = 1 WHERE id = ? AND used = 0 AND made > ?").bind(at.id, over),
    ]);
    const code = read.results[0];
    if (taken.meta.changes === 1) return reply(200, new Uint8Array(code.body));
    return reply(code && code.used ? 410 : 404);
  };
}

// ---- writing to a feed

/** The feed's row, the size of the blob of that name if it is there, and the day's writes of all feeds. Three rows. */
async function look(at) {
  const [feed, blob, all] = await at.db.batch([
    at.db.prepare('SELECT token, dead, blobs, bytes, day, writes FROM feeds WHERE id = ?').bind(at.id),
    at.db.prepare('SELECT size FROM blobs WHERE feed = ? AND name = ?').bind(at.id, at.name),
    at.db.prepare("SELECT n FROM counts WHERE day = ? AND what = 'writes'").bind(at.day),
  ]);
  return { feed: feed.results[0], had: blob.results[0]?.size, writes: all.results[0]?.n || 0 };
}

// A write acts only while the feed's row is still as `look` found it (every write changes `writes` or `day`, every
// deletion `dead`), and changes that row last. So sizes and counts are plain sums, never a count of the feed's blobs,
// and two requests at once cannot both work from the same numbers: one of them finds the row changed and looks again.
const SAME = 'EXISTS (SELECT 1 FROM feeds WHERE id = ?1 AND token = ?2 AND dead = ?3 AND day = ?4 AND writes = ?5)';
const same = (at, feed) => [at.id, feed.token, feed.dead, feed.day, feed.writes];

/** Runs `attempt` until it gives an answer; false means another write came between. */
async function untilItHolds(attempt) {
  for (let i = 0; i < 5; i++) { const answer = await attempt(); if (answer) return answer; }
  return reply(503, null, { 'Retry-After': 600 });
}

/** `changes` to the blobs, the day's counter and the feed's row, as one. False when the row was no longer the same. */
async function write(at, feed, changes, blobs, bytes) {
  const seen = same(at, feed), writes = feed.day === at.day ? feed.writes + 1 : 1;
  const all = await at.db.batch([
    ...changes,
    at.db.prepare(`INSERT INTO counts (day, what, n) SELECT ?6, 'writes', 1 WHERE ${SAME} ON CONFLICT (day, what) DO UPDATE SET n = n + 1`)
      .bind(...seen, at.day),
    // `dead` is named only when it changes: it has an index, and naming it costs a written row
    at.db.prepare(`UPDATE feeds SET ${feed.dead ? 'dead = 0, ' : ''}blobs = ?6, bytes = ?7, written = ?8, day = ?9, writes = ?10
      WHERE id = ?1 AND token = ?2 AND dead = ?3 AND day = ?4 AND writes = ?5`).bind(...seen, blobs, bytes, at.now, at.day, writes),
  ]);
  return all.at(-1).meta.changes === 1;
}

/** A new feed, in the same batch as its first blob: a failure in between cannot swallow the 201 the PC relies on. Inside
 *  the batch, and only there, its row has `writes` 0. False when another first PUT or a counter came between. */
async function create(at, token, address, blob) {
  const db = at.db, MINE = 'EXISTS (SELECT 1 FROM feeds WHERE id = ?1 AND token = ?2 AND writes = 0)';
  const count = what => db.prepare(`INSERT INTO counts (day, what, n) SELECT ?3, ?4, 1 WHERE ${MINE} ON CONFLICT (day, what) DO UPDATE SET n = n + 1`)
    .bind(at.id, token, at.day, what);
  const all = await db.batch([
    db.prepare(`INSERT OR IGNORE INTO feeds (id, token, made, written, day) SELECT ?1, ?2, ?3, ?3, ?4
      WHERE ${below('?5', '?6')} AND ${below("'feeds'", '?7')}`)
      .bind(at.id, token, at.now, at.day, address, limit(at.env, 'NEW_PER_ADDRESS'), limit(at.env, 'NEW')),
    putInto(at, blob, MINE, [at.id, token, null, null, null]),
    count('writes'), count('feeds'), count(address),
    db.prepare('UPDATE feeds SET writes = 1, blobs = 1, bytes = ?3 WHERE id = ?1 AND token = ?2 AND writes = 0').bind(at.id, token, blob.size),
  ]);
  return all.at(-1).meta.changes === 1;
}

/** The blob goes in, over an older one, if `when` holds. `when` has the first five values to itself. */
const putInto = (at, blob, when, values) => at.db.prepare(`INSERT INTO blobs (feed, name, size, hash, stored, body)
  SELECT ?1, ?6, ?7, ?8, ?9, ?10 WHERE ${when} ON CONFLICT (feed, name) DO UPDATE
  SET size = excluded.size, hash = excluded.hash, stored = excluded.stored, body = excluded.body`)
  .bind(...values, at.name, blob.size, blob.hash, at.now, blob.body);

// ---- limits

/** A counter of the day (?4) that is still under its cap, for a WHERE. */
const below = (what, cap) => `COALESCE((SELECT n FROM counts WHERE day = ?4 AND what = ${what}), 0) < ${cap}`;

/** Why there cannot be a new feed, or null. The counters come first: they are two rows, counting the feeds is many. */
async function refuseNew(at, address) {
  if (isSet(at.env.OPEN, '0')) return reply(403);
  if (await isUsedUp(at, address, 'NEW_PER_ADDRESS', 'feeds', 'NEW')) return tomorrow(at);
  return await isFull(at, true) ? reply(403) : null;
}

async function isUsedUp(at, address, perAddress, what, inAll) {
  const { results } = await at.db.prepare('SELECT what, n FROM counts WHERE day = ? AND what IN (?, ?)').bind(at.day, address, what).all();
  const n = key => results.find(r => r.what === key)?.n || 0;
  return n(address) >= limit(at.env, perAddress) || n(what) >= limit(at.env, inAll);
}

/** No place left: as many bytes as the relay may hold or, for a new feed, as many live feeds. */
async function isFull(at, places) {
  const { n, held } = await at.db.prepare('SELECT COUNT(*) AS n, COALESCE(SUM(bytes), 0) AS held FROM feeds WHERE dead = 0').first();
  return held >= limit(at.env, 'HELD_BYTES') || (places && n >= limit(at.env, 'LIVE_FEEDS'));
}

const tooManyWrites = (at, feed, all) =>
  (feed && feed.day === at.day && feed.writes >= limit(at.env, 'FEED_WRITES')) || all >= limit(at.env, 'WRITES');

function limit(env, name) {
  const text = String(env[name] ?? '').trim(), n = Number(text);
  return text !== '' && Number.isFinite(n) ? n : LIMITS[name];
}
const isSet = (variable, value) => String(variable ?? '').trim() === value;

// ---- addresses

/** What counts as one address: an IPv4 address, or the first 64 bits of an IPv6 one, which is one household's at most. */
export function address(ip) {
  const text = (ip || '').trim().toLowerCase();
  if (!text) return 'none';
  const v4 = /^(?:::ffff:)?(\d+\.\d+\.\d+\.\d+)$/.exec(text);
  if (v4) return v4[1];
  const [left, right] = text.split('::').map(half => half ? half.split(':') : []);
  const groups = right ? [...left, ...Array(Math.max(0, 8 - left.length - right.length)).fill('0'), ...right] : left;
  return groups.slice(0, 4).map(g => g.replace(/^0+(?=.)/, '')).join(':') + '::/64';
}

/** The address as the counters know it. Scrambled, not secret: the day's salt lies beside it until the next cron. */
async function scrambled(at) {
  const salt = hex(crypto.getRandomValues(new Uint8Array(16)));
  const [, row] = await at.db.batch([
    at.db.prepare("INSERT OR IGNORE INTO counts (day, what, salt) VALUES (?, 'salt', ?)").bind(at.day, salt),
    at.db.prepare("SELECT salt FROM counts WHERE day = ? AND what = 'salt'").bind(at.day),
  ]);
  return (await sha256(row.results[0].salt + address(at.request.headers.get('CF-Connecting-IP')))).slice(0, 16);
}

// ---- small things

function reply(status, body = null, headers = {}) { return new Response(body, { status, headers: { ...HEADERS, ...headers } }); }
const json = (status, value) => reply(status, JSON.stringify(value), { 'Content-Type': 'application/json' });
const tomorrow = at => reply(429, null, { 'Retry-After': DAY - at.now % DAY });
const dayOf = seconds => new Date(seconds * 1000).toISOString().slice(0, 10);

/** The body if it is an envelope (PROTOCOL, section 2) of at most `max` bytes, else the refusal. */
async function envelope(request, max) {
  if (Number(request.headers.get('Content-Length')) > max) return reply(413);
  const parts = []; let n = 0;
  if (request.body) for (const reader = request.body.getReader(); ;) {
    const { done, value } = await reader.read();
    if (done) break;
    n += value.length;
    if (n > max) { await reader.cancel(); return reply(413); }
    parts.push(value);
  }
  const body = new Uint8Array(n); let o = 0;
  for (const part of parts) { body.set(part, o); o += part.length; }
  const ours = n >= 68 && (n - 52) % 16 === 0 && [0x54, 0x54, 0x46, 1].every((b, i) => body[i] === b);
  return ours ? body : reply(400);
}

/** The write token's hash, the only form of it that is ever stored; null when the header is not a token. */
async function tokenOf(request) {
  const m = /^Bearer ([A-Za-z0-9_-]{43})$/.exec(request.headers.get('Authorization') || '');
  return m && sha256(m[1]);
}

const hex = bytes => [...new Uint8Array(bytes)].map(b => b.toString(16).padStart(2, '0')).join('');
const sha256 = async data => hex(await crypto.subtle.digest('SHA-256', typeof data === 'string' ? new TextEncoder().encode(data) : data));

/** Does the work; where the database is still empty, makes the tables and does it once more. */
async function withTables(db, work) {
  try { return await work(); }
  catch (e) {
    if (!/no such table/i.test(String(e?.message))) throw e;
    await db.batch(schema().map(statement => db.prepare(statement)));
    return work();
  }
}
