var __defProp = Object.defineProperty;
var __name = (target, value) => __defProp(target, "name", { value, configurable: true });

// worker.js
var LIMITS = {
  BLOB: 65536,
  FEED_BLOBS: 200,
  FEED_BYTES: 2097152,
  FEED_WRITES: 400,
  WRITES: 3e4,
  NEW_PER_ADDRESS: 5,
  NEW: 200,
  LIVE_FEEDS: 500,
  HELD_BYTES: 419430400,
  CODES_PER_ADDRESS: 30,
  CODES: 3e3,
  CODE_BYTES: 1024,
  CODE_SECONDS: 600,
  FEED_DAYS: 90,
  EVERY: 300
};
var PAGE = "https://manassiak.github.io";
var DAY = 86400;
var HEADERS = {
  "Access-Control-Allow-Origin": PAGE,
  "Access-Control-Expose-Headers": "X-Hash, X-Stored, X-Now, Retry-After",
  "Cache-Control": "no-store",
  "X-Content-Type-Options": "nosniff",
  "Content-Type": "application/octet-stream"
};
function schema() {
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
) WITHOUT ROWID`
  ];
}
__name(schema, "schema");
var worker_default = {
  async fetch(request, env) {
    const origin = request.headers.get("Origin");
    if (origin !== null && origin !== PAGE) return reply(403);
    if (isSet(env.OFF, "1")) return reply(503, null, { "Retry-After": 3600 });
    try {
      const work = await route(request, env);
      return work instanceof Response ? work : await withTables(env.DB, work);
    } catch {
      return reply(503, null, { "Retry-After": 600 });
    }
  },
  /** Once a day: old codes, old counters (and with them the salt and the scrambled addresses), feeds nobody writes to. */
  async scheduled(controller, env) {
    const now = Math.floor(controller.scheduledTime / 1e3), db = env.DB;
    const old = now - limit(env, "FEED_DAYS") * DAY;
    await withTables(db, () => db.batch([
      db.prepare("DELETE FROM codes WHERE made <= ?").bind(now - limit(env, "CODE_SECONDS")),
      db.prepare("DELETE FROM counts WHERE day < ?").bind(dayOf(now)),
      db.prepare("DELETE FROM blobs WHERE feed IN (SELECT id FROM feeds WHERE dead = 0 AND written < ?)").bind(old),
      db.prepare("UPDATE feeds SET dead = ?, blobs = 0, bytes = 0 WHERE dead = 0 AND written < ?").bind(now, old)
    ]));
  }
};
async function route(request, env) {
  const url = new URL(request.url), method = request.method;
  if (method === "OPTIONS") return reply(204, null, { "Access-Control-Allow-Methods": "GET, POST" });
  if (url.pathname === "/v1/" && method === "GET") return json(200, { ok: true });
  const m = /^\/v1\/([fp])\/([^/]+)(?:\/([^/]+))?$/.exec(url.pathname);
  if (!m) return reply(404);
  const [, kind, id, name] = m;
  const acts = kind === "f" ? name === void 0 ? { DELETE: dropFeed } : { PUT: putBlob, DELETE: dropBlob, GET: getBlob } : name === void 0 ? { POST: storeCode } : name === "take" ? { POST: takeCode } : {};
  if (!Object.hasOwn(acts, method)) return reply(404);
  if (!/^[0-9a-f]{32}$/.test(id)) return reply(400);
  if (kind === "f" && name !== void 0 && !/^(head|names|m-\d{4}-\d{2})$/.test(name)) return reply(400);
  const now = env.NOW === void 0 ? Math.floor(Date.now() / 1e3) : Number(env.NOW);
  return acts[method]({ request, env, db: env.DB, url, id, name, now, day: dayOf(now) });
}
__name(route, "route");
async function putBlob(at) {
  const body = await envelope(at.request, limit(at.env, "BLOB"));
  if (body instanceof Response) return body;
  const token = await tokenOf(at.request);
  if (!token) return reply(401);
  const blob = { body, size: body.length, hash: (await sha256(body)).slice(0, 16) };
  return () => untilItHolds(async () => {
    const { feed, had, writes } = await look(at);
    if (feed && feed.token !== token) return reply(401);
    const address2 = feed ? null : "feeds:" + await scrambled(at);
    const no = feed ? feed.dead && await isFull(at, false) && reply(403) : await refuseNew(at, address2);
    if (no) return no;
    if (tooManyWrites(at, feed, writes)) return tomorrow(at);
    const blobs = (feed ? feed.blobs : 0) + (had === void 0 ? 1 : 0), bytes = (feed ? feed.bytes : 0) - (had || 0) + blob.size;
    if (had === void 0 && blobs > limit(at.env, "FEED_BLOBS") || bytes > limit(at.env, "FEED_BYTES")) return reply(413);
    const done = feed ? await write(at, feed, [putInto(at, blob, SAME, same(at, feed))], blobs, bytes) : await create(at, token, address2, blob);
    return done && json(feed && !feed.dead ? 200 : 201, { every: limit(at.env, "EVERY") });
  });
}
__name(putBlob, "putBlob");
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
    return await write(at, feed, [drop], feed.blobs - (had === void 0 ? 0 : 1), feed.bytes - (had || 0)) && reply(204);
  });
}
__name(dropBlob, "dropBlob");
async function dropFeed(at) {
  const token = await tokenOf(at.request);
  if (!token) return reply(401);
  return async () => {
    const [feed] = await at.db.batch([
      at.db.prepare("SELECT token FROM feeds WHERE id = ?").bind(at.id),
      at.db.prepare("DELETE FROM blobs WHERE feed = ?1 AND EXISTS (SELECT 1 FROM feeds WHERE id = ?1 AND token = ?2)").bind(at.id, token),
      at.db.prepare("UPDATE feeds SET dead = ?3, blobs = 0, bytes = 0 WHERE id = ?1 AND token = ?2 AND dead = 0").bind(at.id, token, at.now)
    ]);
    if (!feed.results.length) return reply(404);
    return reply(feed.results[0].token === token ? 204 : 401);
  };
}
__name(dropFeed, "dropFeed");
async function getBlob(at) {
  return async () => {
    const [feeds, blobs] = await at.db.batch([
      at.db.prepare("SELECT dead FROM feeds WHERE id = ?").bind(at.id),
      at.db.prepare("SELECT hash, stored, CASE WHEN hash = ?3 THEN NULL ELSE body END AS body FROM blobs WHERE feed = ?1 AND name = ?2").bind(at.id, at.name, at.url.searchParams.get("if") || "")
    ]);
    const feed = feeds.results[0], blob = blobs.results[0];
    if (feed && feed.dead) return reply(410);
    if (!feed || !blob) return reply(404);
    const times = { "X-Stored": blob.stored, "X-Now": at.now };
    return blob.body === null ? reply(204, null, times) : reply(200, new Uint8Array(blob.body), { "X-Hash": blob.hash, ...times });
  };
}
__name(getBlob, "getBlob");
async function storeCode(at) {
  const body = await envelope(at.request, limit(at.env, "CODE_BYTES"));
  if (body instanceof Response) return body;
  return async () => {
    const db = at.db, address2 = "codes:" + await scrambled(at), over = at.now - limit(at.env, "CODE_SECONDS");
    if (await isUsedUp(at, address2, "CODES_PER_ADDRESS", "codes", "CODES")) return tomorrow(at);
    const count = /* @__PURE__ */ __name((what) => db.prepare(`INSERT INTO counts (day, what, n) SELECT ?1, ?2, 1
      WHERE EXISTS (SELECT 1 FROM codes WHERE id = ?3 AND made = ?4 AND used = 0 AND body = ?5)
      ON CONFLICT (day, what) DO UPDATE SET n = n + 1`).bind(at.day, what, at.id, at.now, body), "count");
    const [stored] = await db.batch([
      db.prepare(`INSERT INTO codes (id, made, used, body) SELECT ?1, ?2, 0, ?3
        WHERE ${below("?5", "?6")} AND ${below("'codes'", "?7")}
        ON CONFLICT (id) DO UPDATE SET made = excluded.made, body = excluded.body WHERE used = 0 AND made <= ?8`).bind(at.id, at.now, body, at.day, address2, limit(at.env, "CODES_PER_ADDRESS"), limit(at.env, "CODES"), over),
      count("codes"),
      count(address2)
    ]);
    if (stored.meta.changes === 1) return reply(201);
    return await isUsedUp(at, address2, "CODES_PER_ADDRESS", "codes", "CODES") ? tomorrow(at) : reply(409);
  };
}
__name(storeCode, "storeCode");
async function takeCode(at) {
  return async () => {
    const over = at.now - limit(at.env, "CODE_SECONDS");
    const [read, taken] = await at.db.batch([
      at.db.prepare("SELECT body, used FROM codes WHERE id = ?").bind(at.id),
      at.db.prepare("UPDATE codes SET body = x'', used = 1 WHERE id = ? AND used = 0 AND made > ?").bind(at.id, over)
    ]);
    const code = read.results[0];
    if (taken.meta.changes === 1) return reply(200, new Uint8Array(code.body));
    return reply(code && code.used ? 410 : 404);
  };
}
__name(takeCode, "takeCode");
async function look(at) {
  const [feed, blob, all] = await at.db.batch([
    at.db.prepare("SELECT token, dead, blobs, bytes, day, writes FROM feeds WHERE id = ?").bind(at.id),
    at.db.prepare("SELECT size FROM blobs WHERE feed = ? AND name = ?").bind(at.id, at.name),
    at.db.prepare("SELECT n FROM counts WHERE day = ? AND what = 'writes'").bind(at.day)
  ]);
  return { feed: feed.results[0], had: blob.results[0]?.size, writes: all.results[0]?.n || 0 };
}
__name(look, "look");
var SAME = "EXISTS (SELECT 1 FROM feeds WHERE id = ?1 AND token = ?2 AND dead = ?3 AND day = ?4 AND writes = ?5)";
var same = /* @__PURE__ */ __name((at, feed) => [at.id, feed.token, feed.dead, feed.day, feed.writes], "same");
async function untilItHolds(attempt) {
  for (let i = 0; i < 5; i++) {
    const answer = await attempt();
    if (answer) return answer;
  }
  return reply(503, null, { "Retry-After": 600 });
}
__name(untilItHolds, "untilItHolds");
async function write(at, feed, changes, blobs, bytes) {
  const seen = same(at, feed), writes = feed.day === at.day ? feed.writes + 1 : 1;
  const all = await at.db.batch([
    ...changes,
    at.db.prepare(`INSERT INTO counts (day, what, n) SELECT ?6, 'writes', 1 WHERE ${SAME} ON CONFLICT (day, what) DO UPDATE SET n = n + 1`).bind(...seen, at.day),
    // `dead` is named only when it changes: it has an index, and naming it costs a written row
    at.db.prepare(`UPDATE feeds SET ${feed.dead ? "dead = 0, " : ""}blobs = ?6, bytes = ?7, written = ?8, day = ?9, writes = ?10
      WHERE id = ?1 AND token = ?2 AND dead = ?3 AND day = ?4 AND writes = ?5`).bind(...seen, blobs, bytes, at.now, at.day, writes)
  ]);
  return all.at(-1).meta.changes === 1;
}
__name(write, "write");
async function create(at, token, address2, blob) {
  const db = at.db, MINE = "EXISTS (SELECT 1 FROM feeds WHERE id = ?1 AND token = ?2 AND writes = 0)";
  const count = /* @__PURE__ */ __name((what) => db.prepare(`INSERT INTO counts (day, what, n) SELECT ?3, ?4, 1 WHERE ${MINE} ON CONFLICT (day, what) DO UPDATE SET n = n + 1`).bind(at.id, token, at.day, what), "count");
  const all = await db.batch([
    db.prepare(`INSERT OR IGNORE INTO feeds (id, token, made, written, day) SELECT ?1, ?2, ?3, ?3, ?4
      WHERE ${below("?5", "?6")} AND ${below("'feeds'", "?7")}`).bind(at.id, token, at.now, at.day, address2, limit(at.env, "NEW_PER_ADDRESS"), limit(at.env, "NEW")),
    putInto(at, blob, MINE, [at.id, token, null, null, null]),
    count("writes"),
    count("feeds"),
    count(address2),
    db.prepare("UPDATE feeds SET writes = 1, blobs = 1, bytes = ?3 WHERE id = ?1 AND token = ?2 AND writes = 0").bind(at.id, token, blob.size)
  ]);
  return all.at(-1).meta.changes === 1;
}
__name(create, "create");
var putInto = /* @__PURE__ */ __name((at, blob, when, values) => at.db.prepare(`INSERT INTO blobs (feed, name, size, hash, stored, body)
  SELECT ?1, ?6, ?7, ?8, ?9, ?10 WHERE ${when} ON CONFLICT (feed, name) DO UPDATE
  SET size = excluded.size, hash = excluded.hash, stored = excluded.stored, body = excluded.body`).bind(...values, at.name, blob.size, blob.hash, at.now, blob.body), "putInto");
var below = /* @__PURE__ */ __name((what, cap) => `COALESCE((SELECT n FROM counts WHERE day = ?4 AND what = ${what}), 0) < ${cap}`, "below");
async function refuseNew(at, address2) {
  if (isSet(at.env.OPEN, "0")) return reply(403);
  if (await isUsedUp(at, address2, "NEW_PER_ADDRESS", "feeds", "NEW")) return tomorrow(at);
  return await isFull(at, true) ? reply(403) : null;
}
__name(refuseNew, "refuseNew");
async function isUsedUp(at, address2, perAddress, what, inAll) {
  const { results } = await at.db.prepare("SELECT what, n FROM counts WHERE day = ? AND what IN (?, ?)").bind(at.day, address2, what).all();
  const n = /* @__PURE__ */ __name((key) => results.find((r) => r.what === key)?.n || 0, "n");
  return n(address2) >= limit(at.env, perAddress) || n(what) >= limit(at.env, inAll);
}
__name(isUsedUp, "isUsedUp");
async function isFull(at, places) {
  const { n, held } = await at.db.prepare("SELECT COUNT(*) AS n, COALESCE(SUM(bytes), 0) AS held FROM feeds WHERE dead = 0").first();
  return held >= limit(at.env, "HELD_BYTES") || places && n >= limit(at.env, "LIVE_FEEDS");
}
__name(isFull, "isFull");
var tooManyWrites = /* @__PURE__ */ __name((at, feed, all) => feed && feed.day === at.day && feed.writes >= limit(at.env, "FEED_WRITES") || all >= limit(at.env, "WRITES"), "tooManyWrites");
function limit(env, name) {
  const text = String(env[name] ?? "").trim(), n = Number(text);
  return text !== "" && Number.isFinite(n) ? n : LIMITS[name];
}
__name(limit, "limit");
var isSet = /* @__PURE__ */ __name((variable, value) => String(variable ?? "").trim() === value, "isSet");
function address(ip) {
  const text = (ip || "").trim().toLowerCase();
  if (!text) return "none";
  const v4 = /^(?:::ffff:)?(\d+\.\d+\.\d+\.\d+)$/.exec(text);
  if (v4) return v4[1];
  const [left, right] = text.split("::").map((half) => half ? half.split(":") : []);
  const groups = right ? [...left, ...Array(Math.max(0, 8 - left.length - right.length)).fill("0"), ...right] : left;
  return groups.slice(0, 4).map((g) => g.replace(/^0+(?=.)/, "")).join(":") + "::/64";
}
__name(address, "address");
async function scrambled(at) {
  const salt = hex(crypto.getRandomValues(new Uint8Array(16)));
  const [, row] = await at.db.batch([
    at.db.prepare("INSERT OR IGNORE INTO counts (day, what, salt) VALUES (?, 'salt', ?)").bind(at.day, salt),
    at.db.prepare("SELECT salt FROM counts WHERE day = ? AND what = 'salt'").bind(at.day)
  ]);
  return (await sha256(row.results[0].salt + address(at.request.headers.get("CF-Connecting-IP")))).slice(0, 16);
}
__name(scrambled, "scrambled");
function reply(status, body = null, headers = {}) {
  return new Response(body, { status, headers: { ...HEADERS, ...headers } });
}
__name(reply, "reply");
var json = /* @__PURE__ */ __name((status, value) => reply(status, JSON.stringify(value), { "Content-Type": "application/json" }), "json");
var tomorrow = /* @__PURE__ */ __name((at) => reply(429, null, { "Retry-After": DAY - at.now % DAY }), "tomorrow");
var dayOf = /* @__PURE__ */ __name((seconds) => new Date(seconds * 1e3).toISOString().slice(0, 10), "dayOf");
async function envelope(request, max) {
  if (Number(request.headers.get("Content-Length")) > max) return reply(413);
  const parts = [];
  let n = 0;
  if (request.body) for (const reader = request.body.getReader(); ; ) {
    const { done, value } = await reader.read();
    if (done) break;
    n += value.length;
    if (n > max) {
      await reader.cancel();
      return reply(413);
    }
    parts.push(value);
  }
  const body = new Uint8Array(n);
  let o = 0;
  for (const part of parts) {
    body.set(part, o);
    o += part.length;
  }
  const ours = n >= 68 && (n - 52) % 16 === 0 && [84, 84, 70, 1].every((b, i) => body[i] === b);
  return ours ? body : reply(400);
}
__name(envelope, "envelope");
async function tokenOf(request) {
  const m = /^Bearer ([A-Za-z0-9_-]{43})$/.exec(request.headers.get("Authorization") || "");
  return m && sha256(m[1]);
}
__name(tokenOf, "tokenOf");
var hex = /* @__PURE__ */ __name((bytes) => [...new Uint8Array(bytes)].map((b) => b.toString(16).padStart(2, "0")).join(""), "hex");
var sha256 = /* @__PURE__ */ __name(async (data) => hex(await crypto.subtle.digest("SHA-256", typeof data === "string" ? new TextEncoder().encode(data) : data)), "sha256");
async function withTables(db, work) {
  try {
    return await work();
  } catch (e) {
    if (!/no such table/i.test(String(e?.message))) throw e;
    await db.batch(schema().map((statement) => db.prepare(statement)));
    return work();
  }
}
__name(withTables, "withTables");

// ../node_modules/wrangler/templates/middleware/middleware-ensure-req-body-drained.ts
var drainBody = /* @__PURE__ */ __name(async (request, env, _ctx, middlewareCtx) => {
  try {
    return await middlewareCtx.next(request, env);
  } finally {
    try {
      if (request.body !== null && !request.bodyUsed) {
        const reader = request.body.getReader();
        while (!(await reader.read()).done) {
        }
      }
    } catch (e) {
      console.error("Failed to drain the unused request body.", e);
    }
  }
}, "drainBody");
var middleware_ensure_req_body_drained_default = drainBody;

// ../node_modules/wrangler/templates/middleware/middleware-miniflare3-json-error.ts
function reduceError(e) {
  return {
    name: e?.name,
    message: e?.message ?? String(e),
    stack: e?.stack,
    cause: e?.cause === void 0 ? void 0 : reduceError(e.cause)
  };
}
__name(reduceError, "reduceError");
var jsonError = /* @__PURE__ */ __name(async (request, env, _ctx, middlewareCtx) => {
  try {
    return await middlewareCtx.next(request, env);
  } catch (e) {
    const error = reduceError(e);
    const body = JSON.stringify(error);
    const headers = {
      "Content-Type": "application/json",
      "MF-Experimental-Error-Stack": "true"
    };
    const encoded = encodeURIComponent(body);
    if (encoded.length <= 8192) {
      headers["MF-Experimental-Error-Stack-Payload"] = encoded;
    }
    return new Response(body, { status: 500, headers });
  }
}, "jsonError");
var middleware_miniflare3_json_error_default = jsonError;

// .wrangler/tmp/bundle-fgQ1B3/middleware-insertion-facade.js
var __INTERNAL_WRANGLER_MIDDLEWARE__ = [
  middleware_ensure_req_body_drained_default,
  middleware_miniflare3_json_error_default
];
var middleware_insertion_facade_default = worker_default;

// ../node_modules/wrangler/templates/middleware/common.ts
var __facade_middleware__ = [];
function __facade_register__(...args) {
  __facade_middleware__.push(...args.flat());
}
__name(__facade_register__, "__facade_register__");
function __facade_invokeChain__(request, env, ctx, dispatch, middlewareChain) {
  const [head, ...tail] = middlewareChain;
  const middlewareCtx = {
    dispatch,
    next(newRequest, newEnv) {
      return __facade_invokeChain__(newRequest, newEnv, ctx, dispatch, tail);
    }
  };
  return head(request, env, ctx, middlewareCtx);
}
__name(__facade_invokeChain__, "__facade_invokeChain__");
function __facade_invoke__(request, env, ctx, dispatch, finalMiddleware) {
  return __facade_invokeChain__(request, env, ctx, dispatch, [
    ...__facade_middleware__,
    finalMiddleware
  ]);
}
__name(__facade_invoke__, "__facade_invoke__");

// .wrangler/tmp/bundle-fgQ1B3/middleware-loader.entry.ts
var __Facade_ScheduledController__ = class ___Facade_ScheduledController__ {
  constructor(scheduledTime, cron, noRetry) {
    this.scheduledTime = scheduledTime;
    this.cron = cron;
    this.#noRetry = noRetry;
  }
  scheduledTime;
  cron;
  static {
    __name(this, "__Facade_ScheduledController__");
  }
  #noRetry;
  noRetry() {
    if (!(this instanceof ___Facade_ScheduledController__)) {
      throw new TypeError("Illegal invocation");
    }
    this.#noRetry();
  }
};
function wrapExportedHandler(worker) {
  if (__INTERNAL_WRANGLER_MIDDLEWARE__ === void 0 || __INTERNAL_WRANGLER_MIDDLEWARE__.length === 0) {
    return worker;
  }
  for (const middleware of __INTERNAL_WRANGLER_MIDDLEWARE__) {
    __facade_register__(middleware);
  }
  const fetchDispatcher = /* @__PURE__ */ __name(function(request, env, ctx) {
    if (worker.fetch === void 0) {
      throw new Error("Handler does not export a fetch() function.");
    }
    return worker.fetch(request, env, ctx);
  }, "fetchDispatcher");
  return {
    ...worker,
    fetch(request, env, ctx) {
      const dispatcher = /* @__PURE__ */ __name(function(type, init) {
        if (type === "scheduled" && worker.scheduled !== void 0) {
          const controller = new __Facade_ScheduledController__(
            Date.now(),
            init.cron ?? "",
            () => {
            }
          );
          return worker.scheduled(controller, env, ctx);
        }
      }, "dispatcher");
      return __facade_invoke__(request, env, ctx, dispatcher, fetchDispatcher);
    }
  };
}
__name(wrapExportedHandler, "wrapExportedHandler");
function wrapWorkerEntrypoint(klass) {
  if (__INTERNAL_WRANGLER_MIDDLEWARE__ === void 0 || __INTERNAL_WRANGLER_MIDDLEWARE__.length === 0) {
    return klass;
  }
  for (const middleware of __INTERNAL_WRANGLER_MIDDLEWARE__) {
    __facade_register__(middleware);
  }
  return class extends klass {
    #fetchDispatcher = /* @__PURE__ */ __name((request, env, ctx) => {
      this.env = env;
      this.ctx = ctx;
      if (super.fetch === void 0) {
        throw new Error("Entrypoint class does not define a fetch() function.");
      }
      return super.fetch(request);
    }, "#fetchDispatcher");
    #dispatcher = /* @__PURE__ */ __name((type, init) => {
      if (type === "scheduled" && super.scheduled !== void 0) {
        const controller = new __Facade_ScheduledController__(
          Date.now(),
          init.cron ?? "",
          () => {
          }
        );
        return super.scheduled(controller);
      }
    }, "#dispatcher");
    fetch(request) {
      return __facade_invoke__(
        request,
        this.env,
        this.ctx,
        this.#dispatcher,
        this.#fetchDispatcher
      );
    }
  };
}
__name(wrapWorkerEntrypoint, "wrapWorkerEntrypoint");
var WRAPPED_ENTRY;
if (typeof middleware_insertion_facade_default === "object") {
  WRAPPED_ENTRY = wrapExportedHandler(middleware_insertion_facade_default);
} else if (typeof middleware_insertion_facade_default === "function") {
  WRAPPED_ENTRY = wrapWorkerEntrypoint(middleware_insertion_facade_default);
}
var middleware_loader_entry_default = WRAPPED_ENTRY;
export {
  __INTERNAL_WRANGLER_MIDDLEWARE__,
  address,
  middleware_loader_entry_default as default,
  schema
};
//# sourceMappingURL=worker.js.map
