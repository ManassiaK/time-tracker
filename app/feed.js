// The phone's end of the feed: pairing, what is kept on the phone, and asking the relay. The rules are PROTOCOL.md,
// section 6. No screens and no sentences here but the two a code can be refused with; the numbers are model.js.
import { b64url, derive, gunzip, gzip, hashOf, open, seal, unb64url } from './crypto.js';

const READS = 1;                     // the newest `v` this page understands
const HOUR = 3600, PATIENCE = 20;    // seconds an answer may take
const CLOCK_WRONG = 10 * 60, LONG_AGO = 36 * HOUR;
const HAND_LAST = 24 * HOUR, HAND_COPIED = 10 * 60;      // how long a Safari tab may keep the key itself, see `hand`

const REFUSED = {
  bad: 'That is not a code. It is the link from the PC, or the 22 characters at its end.',
  ranOut: 'This code has run out. On the PC, choose Show code for a new one.',
  used: 'This code was already used. If that wasn\'t a phone of yours, choose Disconnect phones… on the PC, then Show code.',
  version: 'This page is too old for that PC. Update this page, then choose Show code on the PC for a new code.',
  offline: 'This phone is offline.',
  relay: 'Can\'t reach the relay.',
};
const NOT_STORED = 'That code will not work: it could not be stored online. Tap Copy code again for a new one.';

/**
 * One phone's feed. `store` keeps things (browserStore below); fetch, now (seconds), online and persist are the browser's
 * own unless a test gives others. `tab`: a Safari tab on an iPhone or iPad, which has to hand its key to the Home Screen app.
 *
 * `problem` is what went wrong last, or null:
 *   offline, relay   nothing came back
 *   waiting          paired, and the PC's first copy isn't there yet
 *   gone             the PC no longer shares (410); not final: a later answer ends it
 *   clock            a head older than one seen was refused
 *   unread           the newest head does not open
 *   version          the newest head is from a PC that is too new for this page
 */
export function createFeed({ relay, store, fetch = (...a) => globalThis.fetch(...a), now = () => Date.now() / 1000,
  online = () => navigator.onLine, persist = () => navigator.storage && navigator.storage.persist && navigator.storage.persist(), tab = false }) {
  let link = null;               // { id, enc, mac, paired, top, refused, gone, hand }
  let copies = new Map();        // blob name -> { body (sealed), xhash, stored, answered, fetched, hash }
  let plain = new Map();         // blob name -> { hash, json }: what has been opened
  let tried = new Map();         // blob name -> { under, state }: the head it did not fit; the next head tries again
  let problem = null, turn = 0;  // `turn` changes with the link: an answer for an earlier one is dropped
  let asking = null;
  const fetching = new Map();

  // ---- the relay
  /** The relay's answer, or null: no connection, or an answer that isn't the relay's. */
  async function ask(path, init) {
    const patience = new AbortController(), timer = setTimeout(() => patience.abort(), PATIENCE * 1000);
    try {
      const res = await fetch(relay + path, { ...init, signal: patience.signal });
      const body = new Uint8Array(await res.arrayBuffer()), number = name => Number(res.headers.get(name) || NaN);
      return { status: res.status, body, xhash: res.headers.get('X-Hash'), stored: number('X-Stored'), answered: number('X-Now') };
    } catch { return null; } finally { clearTimeout(timer); }
  }
  const askBlob = async (name, query = '') => {
    const a = await ask(`/v1/f/${link.id}/${name}${query}`);
    const whole = a && Number.isFinite(a.stored) && Number.isFinite(a.answered) && (a.status === 204 || a.xhash);
    return a && (a.status === 200 || a.status === 204) && !whole ? null : a;
  };
  const noAnswer = () => online() ? 'relay' : 'offline';

  /** { json, hash, tooNew } of a sealed blob, or null when it does not open. */
  async function read(keys, name, body) {
    try {
      const packed = await open(keys, name, body), bytes = packed && await gunzip(packed);
      if (!bytes) return null;
      const json = JSON.parse(new TextDecoder().decode(bytes));
      if (!json || !Number.isInteger(json.v) || json.v < 1) return null;
      return { json, hash: await hashOf(bytes), tooNew: json.v > READS };
    } catch { return null; }
  }

  // ---- what the phone keeps
  // Memory changes at once and storage follows, one write after the other, so what a new pairing clears stays cleared.
  // Storage that fails (full, switched off) only means that the phone forgets sooner.
  let writing = Promise.resolve();
  const write = work => writing = writing.then(work).catch(() => null);
  const save = (puts, drops) => write(() => store.write(puts, drops));

  function keep(name, answer, got) {
    const copy = { body: answer.body, xhash: answer.xhash, stored: answer.stored, answered: answer.answered, fetched: now(), hash: got.hash };
    copies.set(name, copy); plain.set(name, { hash: got.hash, json: got.json });
    return { ['blob:' + name]: copy };
  }

  /** What is in the phone's copy of a blob, opened when first asked for; null without one. */
  async function opened(name) {
    const copy = copies.get(name), mine = turn;
    if (!copy) return null;
    const known = plain.get(name);
    if (known && known.hash === copy.hash) return known.json;
    const got = await read(link, name, copy.body);
    if (mine !== turn) return null;
    if (!got || got.tooNew) { copies.delete(name); plain.delete(name); return null; }
    plain.set(name, { hash: copy.hash, json: got.json });
    return got.json;
  }

  const head = () => { const h = plain.get('head'); return h ? h.json : null; };
  /** The relay's own reckoning: how old the copy was when it was fetched, and the phone's time since. */
  const ageOf = copy => Math.max(0, copy.answered - copy.stored) + Math.max(0, now() - copy.fetched);

  // ---- head
  async function askHead() {
    const mine = turn, copy = copies.get('head');
    const a = await askBlob('head', copy ? '?if=' + copy.xhash : '');
    const got = mine === turn && a && a.status === 200 ? await read(link, 'head', a.body) : null;
    if (mine !== turn) return;                // from here on nothing waits until all is changed
    if (!a) { problem = noAnswer(); return; }
    if (a.status === 410) { problem = 'gone'; link.gone = true; await save({ link }); return; }
    if (a.status === 404) { problem = link.gone ? 'gone' : copy ? null : 'waiting'; return; }
    if (a.status === 204 && copy) {           // the relay still has the head the phone has
      Object.assign(copy, { stored: a.stored, answered: a.answered, fetched: now() });
      await accept(link.top, { 'blob:head': copy });
      return;
    }
    if (a.status !== 200) { problem = 'relay'; return; }
    if (!got || (!got.tooNew && !Number.isFinite(got.json.at))) { problem = 'unread'; return; }
    if (got.tooNew) { problem = 'version'; return; }
    if (got.json.at < link.top && !believed(got.hash)) { problem = 'clock'; await save({ link }); return; }
    const gone = [...copies.keys()].filter(n => (n.startsWith('i-') || (n.startsWith('m-') && !got.json.more)) && !listed(got.json, n));
    for (const name of gone) { copies.delete(name); plain.delete(name); }
    await accept(got.json.at, keep('head', a, got), gone.map(n => 'blob:' + n));
  }

  function accept(at, puts, drops) {
    problem = null;
    Object.assign(link, { top: at, refused: null, gone: false });
    return save({ link, ...puts }, drops);
  }

  /** A head that is older than one seen is refused: the relay could hand out an old one again. Only when refused heads that
   *  differ from each other have kept coming for an hour was the PC's clock really put back. They are told apart by what is
   *  in them, not by the relay's X-Hash, which it could make up. */
  function believed(hash) {
    const t = now(), row = link.refused;
    if (row && row.last !== hash && t - row.since >= HOUR) return true;
    link.refused = { since: row && row.since <= t ? row.since : t, last: hash };
    return false;
  }

  /** Asks for the newest head. `asked` is false for the timer's round, which leaves a PC alone that no longer shares. */
  function refresh(asked = true) {
    tidy();
    if (!link || (link.gone && !asked)) return Promise.resolve();
    if (!asking) { const mine = asking = askHead().finally(() => { if (asking === mine) asking = null; }); }
    return asking;
  }

  // ---- names, months and icons
  const listed = (h, name) => name === 'names' ? h.names : ((name[0] === 'i' ? h.icons : h.months) || {})[name.slice(2)];
  const wanted = name => { const h = head(); return h ? listed(h, name) : undefined; };

  /**
   * A blob as the newest head names it. `state`:
   *   ok        it is `json`
   *   none      the PC has no such month or icons
   *   old       the newest one could not be had: `json` is the copy from before, `age` seconds old
   *   missing   not here yet
   *   version   from a PC that is too new for this page
   */
  function blob(name) {
    if (!fetching.has(name)) {
      const mine = findBlob(name).finally(() => { if (fetching.get(name) === mine) fetching.delete(name); });
      fetching.set(name, mine);
    }
    return fetching.get(name);
  }

  async function findBlob(name) {
    const mine = turn;
    if (!link || !wanted(name)) return { state: 'none' };
    const fits = () => { const c = copies.get(name); return c && c.hash === wanted(name); };
    if (fits()) { const json = await opened(name); if (json) return { state: 'ok', json }; }
    if (mine !== turn) return { state: 'none' };
    const under = () => (copies.get('head') || {}).hash, last = tried.get(name);
    if (!link.gone && !(last && last.under === under())) {
      const a = await askBlob(name);
      const got = mine === turn && a && a.status === 200 ? await read(link, name, a.body) : null;
      if (mine !== turn) return { state: 'none' };
      if (a && [200, 404, 410].includes(a.status)) {          // anything else is no answer: the next look asks again
        const right = () => got && got.hash === wanted(name);
        if (!right()) await refresh();                        // the PC may have sent more just now: once more, then not
        if (mine !== turn || !wanted(name)) return { state: 'none' };
        if (right() && !got.tooNew) { await save(keep(name, a, got)); return { state: 'ok', json: got.json }; }
        tried.set(name, { under: under(), state: right() ? 'version' : 'missing' });
      }
    }
    const no = tried.get(name);
    if (no && no.state === 'version' && no.under === under()) return { state: 'version' };
    const json = await opened(name);
    return json ? { state: 'old', json, age: ageOf(copies.get(name)) } : { state: 'missing' };
  }

  // ---- pairing
  /** Takes a one-time code: { ok: true } or { ok: false, why, text }. `text` is the sentence for the user. A link that was
   *  there before is replaced, with all its copies and the newest time seen. */
  async function pair(code) {
    const no = why => ({ ok: false, why, text: REFUSED[why] });
    if (!isCode(code)) return no('bad');
    const p = await derive(unb64url(code)), a = await ask(`/v1/p/${p.id}/take`, { method: 'POST' });
    if (!a) return no(noAnswer());
    if (a.status === 410) return no('used');
    if (a.status !== 200 && a.status !== 404) return no('relay');
    const got = a.status === 200 ? await read(p, 'pair', a.body) : null;
    if (got && got.tooNew) return no('version');
    if (!got || typeof got.json.k !== 'string' || !/^[A-Za-z0-9_-]{43}$/.test(got.json.k)) return no('ranOut');
    const root = unb64url(got.json.k), { id, enc, mac } = await derive(root);
    root.fill(0);
    reset({ id, enc, mac, paired: now(), top: 0, refused: null, gone: false, hand: tab ? { k: got.json.k, since: now(), until: now() + HAND_LAST, copied: false } : null });
    await write(() => store.replace({ link }));
    Promise.resolve().then(persist).catch(() => null);         // only a wish
    return { ok: true };
  }

  // ---- handing over
  // An iPhone's Home Screen app has a storage of its own. For it a Safari tab keeps the link key itself for a while: `hand` is
  // { k, since, until, copied }, { over: true } when its time has run out, or null. It is the one key that a script on this host
  // could carry away, so it goes by itself: ten minutes after the last code, a day after pairing at the latest.
  function tidy() {
    const hand = link && link.hand;
    if (!hand || hand.over || (now() >= hand.since && now() < hand.until)) return;
    link.hand = { over: true };
    save({ link });
  }

  /** A one-time code of this phone's own: { code, done }, or null when the key is gone. The code is there at once, so that the
   *  tap can copy it; `done` is { ok } or { ok: false, text } when the relay has it or not. */
  function offer() {
    tidy();
    const hand = link && link.hand;
    if (!hand || hand.over) return null;
    const p = crypto.getRandomValues(new Uint8Array(16)), iv = crypto.getRandomValues(new Uint8Array(16)), code = b64url(p);
    Object.assign(hand, { copied: true, until: Math.min(hand.since + HAND_LAST, now() + HAND_COPIED) });
    save({ link });
    const store = async () => {
      const keys = await derive(p, true), text = new TextEncoder().encode(JSON.stringify({ v: 1, k: hand.k }));
      const a = await ask('/v1/p/' + keys.id, { method: 'POST', body: await seal(keys, 'pair', await gzip(text), iv) });
      return a && a.status === 201 ? { ok: true } : { ok: false, text: (a ? '' : REFUSED[noAnswer()] + ' ') + NOT_STORED };
    };
    return { code, done: store().catch(() => ({ ok: false, text: NOT_STORED })) };
  }

  function reset(to) {
    turn++; link = to; problem = null; asking = null;
    copies = new Map(); plain = new Map(); tried = new Map(); fetching.clear();
  }

  return {
    /** Reads what the phone kept. True when it is paired. */
    async start() {
      const all = await store.load().catch(() => new Map());
      reset(all.get('link') || null);
      if (!link) return false;
      for (const [key, value] of all) if (key.startsWith('blob:')) copies.set(key.slice(5), value);
      await opened('head');
      problem = link.gone ? 'gone' : null;
      tidy();
      return true;
    },
    pair, refresh, offer,
    /** The key itself goes now; the pairing stays. */
    stay() { if (link && link.hand) { link.hand = null; save({ link }); } },
    /** Whether a Safari tab can still hand its key over: 'ready', 'copied' (a code was made), 'over' (its time ran out), or null. */
    get hand() { const h = link && link.hand; return !h ? null : h.over ? 'over' : h.copied ? 'copied' : 'ready'; },
    /** Forgets the keys and every copy, on this phone only. */
    forget() { reset(null); return write(() => store.replace({})); },
    names: () => blob('names'),
    /** One month of past days: '2026-11'. */
    month: ym => blob('m-' + ym),
    /** One of the blobs with icons, by its place in head's `icons`. */
    icons: key => blob('i-' + key),
    get head() { return head(); },
    get problem() { return problem; },
    get paired() { return link ? link.paired : null; },
    /** Seconds since the PC's copy arrived at the relay, by the relay's clock and the phone's time since. */
    get sinceStored() { const c = copies.get('head'); return c && head() ? ageOf(c) : null; },
    /** How old the numbers are: { seconds, longAgo }. A head cannot pass for newer than it is: when the phone's clock says it
     *  is older (by more than a clock is usually wrong, and by less than 36 hours), that is its age. longAgo: show the date. */
    get age() {
      const c = copies.get('head'), h = head();
      if (!c || !h) return null;
      const byRelay = ageOf(c), byClock = now() - h.at;
      return { seconds: byClock >= CLOCK_WRONG && byClock <= LONG_AGO ? Math.max(byRelay, byClock) : byRelay, longAgo: byClock > LONG_AGO };
    },
  };
}

/** A pairing code as it stands in the link: 16 bytes as base64url. */
export const isCode = text => typeof text === 'string' && /^[A-Za-z0-9_-]{22}$/.test(text);

/** The phone's own storage (IndexedDB): the link with its keys, and the blobs as they came, still sealed. Opened anew each
 *  time: iOS drops the connection of an app that was in the background. */
export function browserStore(name = 'time-tracker-phone') {
  const connect = () => new Promise((done, failed) => {
    const r = indexedDB.open(name, 1);
    r.onupgradeneeded = () => r.result.createObjectStore('feed');
    r.onsuccess = () => done(r.result);
    r.onerror = r.onblocked = () => failed(r.error);
  });
  async function run(mode, work) {
    const db = await connect();
    try {
      return await new Promise((done, failed) => {
        const t = db.transaction('feed', mode), result = work(t.objectStore('feed'));
        t.oncomplete = () => done(result);
        t.onerror = t.onabort = () => failed(t.error);
      });
    } finally { db.close(); }
  }
  return {
    /** Everything there is: a Map. */
    async load() {
      const all = new Map();
      await run('readonly', s => { s.openCursor().onsuccess = e => { const c = e.target.result; if (c) { all.set(c.key, c.value); c.continue(); } }; });
      return all;
    },
    /** Puts and drops, all or none. */
    write: (puts, drops = []) => run('readwrite', s => { for (const key of drops) s.delete(key); for (const key of Object.keys(puts)) s.put(puts[key], key); }),
    /** The same with everything else gone. */
    replace: puts => run('readwrite', s => { s.clear(); for (const key of Object.keys(puts)) s.put(puts[key], key); }),
  };
}

/** The id of a pairing code: what the page remembers of a code it has met, never the code itself. */
export const codeId = async code => (await derive(unb64url(code))).id;

/** The code in what a user pasted: the PC's link or the 22 characters alone. Null when there is none. */
export function codeIn(text) { const m = /(?:^|#p=)([A-Za-z0-9_-]{22})$/.exec(text.trim()); return m && m[1]; }

/** Made-up data with the same face as a feed, from the page's own folder (demo/). It has no age and nothing goes wrong. */
export function createSample(fetch = (...a) => globalThis.fetch(...a)) {
  const get = async name => (await fetch('demo/' + name + '.json')).json(), kept = new Map();
  const blob = async name => { if (!kept.has(name)) kept.set(name, await get(name)); return { state: 'ok', json: kept.get(name) }; };
  let head = null;
  return {
    async start() { head = await get('head'); return true; },
    refresh: async () => {},
    names: () => blob('names'),
    month: async ym => head.months[ym] ? blob('m-' + ym) : { state: 'none' },
    icons: async () => ({ state: 'none' }),
    get head() { return head; },
    problem: null, paired: null, hand: null, sinceStored: null, age: null, sample: true,
  };
}
