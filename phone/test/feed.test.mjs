// feed.js against PROTOCOL.md, section 6: a relay of its own with a clock of its own, and a phone whose clock the test sets.
import test from 'node:test';
import assert from 'node:assert/strict';
import { codeId, codeIn, createFeed, createSample, isCode } from '../../site/app/feed.js';
import { clock, topLine } from '../../site/app/model.js';
import { KEY, folder, iconBlobs, pairing, plainBlobs, sealed, stamped } from '../tools/fakepc.mjs';

const FEED = plainBlobs(folder('fixtures')), AT = JSON.parse(FEED.head).at, HOUR = 3600;
const OTHER = 'QEFCQ0RFRkdISUpLTE1OT1BRUlNUVVZXWFlaW1xdXl8';

/** The browser's storage, without a browser: it copies on the way in, as IndexedDB does. */
function memory() {
  let all = new Map();
  const copy = v => v && v.body ? { ...v } : v && v.id ? { ...v, refused: v.refused && { ...v.refused }, hand: v.hand && { ...v.hand } } : v;
  return {
    get all() { return all; }, fails: false,
    async load() { return new Map([...all].map(([k, v]) => [k, copy(v)])); },
    async write(puts, drops = []) { if (this.fails) throw new Error('full'); for (const k of drops) all.delete(k); for (const [k, v] of Object.entries(puts)) all.set(k, copy(v)); },
    async replace(puts) { if (this.fails) throw new Error('full'); all = new Map(); await this.write(puts); },
  };
}

/** A relay, a PC that sends to it, and a phone. Everything starts two minutes after the PC made its head. */
async function world({ blobs = FEED, key = KEY, paired = true, tab = false } = {}) {
  const w = {
    now: AT + 120, relayAhead: 0, online: true, answer: null, asked: [], blobs: new Map(), codes: new Map(), gone: false, store: memory(),
    /** The PC sends these blobs: texts are sealed. */
    async send(texts, as = key) { for (const [name, text] of Object.entries(texts)) w.blobs.set(name, { body: await sealed(as, name, text), stored: Math.floor(w.now + w.relayAhead), text }); },
    /** The PC sends a head that differs from the sample's in `change`. */
    head: change => w.send({ head: JSON.stringify({ ...JSON.parse(FEED.head), ...change }) }),
    async code(as = key) { const p = await pairing(as); w.codes.set(p.id, p.envelope); return p.code; },
    async fetch(url, init = {}) {
      const { pathname, search } = new URL(url), method = init.method || 'GET';
      assert.deepEqual(Object.keys(init).filter(k => !['method', 'signal', ...method === 'POST' && init.body ? ['body'] : []].includes(k)), [], 'no headers, a body only when handing over: nothing a browser would ask leave for');
      w.asked.push(method + ' ' + pathname.replace(/[0-9a-f]{32}/, 'ID') + (search ? '?if' : ''));
      if (!w.online || w.answer === 'cut') throw new TypeError('Failed to fetch');
      if (typeof w.answer === 'number') return new Response(null, { status: w.answer });
      const reply = (status, body, headers = {}) => new Response(body, { status, headers });
      const [, , kind, id, name] = pathname.split('/');
      if (kind === 'p' && init.body) { if (w.codes.has(id)) return reply(409); w.codes.set(id, init.body); return reply(201); }
      if (kind === 'p') { const got = w.codes.get(id); if (got) w.codes.set(id, 'used'); return got === 'used' ? reply(410) : got ? reply(200, got) : reply(404); }
      if (w.gone) return reply(410);
      const blob = w.blobs.get(name);
      if (!blob) return reply(404);
      const xhash = (blob.xhash ||= Buffer.from(blob.body.subarray(4, 12)).toString('hex'));
      const times = { 'X-Stored': String(blob.stored), 'X-Now': String(Math.floor(w.now + w.relayAhead)) };
      return search === '?if=' + xhash ? reply(204, null, times) : reply(200, blob.body, { 'X-Hash': xhash, ...times });
    },
    /** The page is opened (again): a new feed.js over the same storage. */
    async open() { w.feed = createFeed({ relay: 'https://relay.test', store: w.store, fetch: w.fetch, now: () => w.now, online: () => w.online, persist: () => null, tab }); return w.feed.start(); },
    async line() {
      const { feed } = w, { state, json } = await feed.names().catch(() => ({}));
      return topLine({ head: feed.head, names: state === 'ok' || state === 'old' ? json : null }, { problem: feed.problem, age: feed.age }).text;
    },
    count: () => { const n = w.asked.length; w.asked.length = 0; return n; },
  };
  await w.send(blobs);
  await w.open();
  if (paired) { assert.deepEqual(await w.feed.pair(await w.code()), { ok: true }); await w.feed.refresh(); w.count(); }
  return w;
}

// ---- pairing
test('a code gives the link, and every blob opens and is the PC\'s own', async () => {
  const w = await world();
  assert.deepEqual(w.feed.head, JSON.parse(FEED.head));
  assert.deepEqual(await w.feed.names(), { state: 'ok', json: JSON.parse(FEED.names) });
  for (const ym of ['2026-11', '2026-12']) assert.deepEqual(await w.feed.month(ym), { state: 'ok', json: JSON.parse(FEED['m-' + ym]) });
  assert.deepEqual(await w.feed.month('2026-10'), { state: 'none' });
  assert.deepEqual([w.feed.problem, w.feed.paired], [null, AT + 120]);
  assert.equal(await w.line(), 'Tracking · Code · updated just now');
});

test('a code that ran out and one that was used say what PROTOCOL says, word for word', async () => {
  const w = await world({ paired: false }), code = await w.code(), never = (await pairing(KEY)).code;
  assert.deepEqual(await w.feed.pair(never), { ok: false, why: 'ranOut', text: 'This code has run out. On the PC, choose Show code for a new one.' });
  assert.deepEqual(await w.feed.pair(code), { ok: true });
  await w.open();
  assert.deepEqual(await w.feed.pair(code), { ok: false, why: 'used',
    text: 'This code was already used. If that wasn\'t a phone of yours, choose Disconnect phones… on the PC, then Show code.' });
  assert.equal(w.feed.paired, AT + 120, 'a refused code changes nothing');
});

test('a code\'s blob that the code does not open reads as run out; what is no code is never sent', async () => {
  const w = await world({ paired: false }), a = await pairing(KEY), b = await pairing(KEY);
  w.codes.set(a.id, b.envelope);
  assert.equal((await w.feed.pair(a.code)).why, 'ranOut');
  w.count();
  for (const bad of ['', 'x', a.code + 'A', a.code.slice(1), a.code.slice(1) + '=', null, undefined, { }]) { assert.equal(isCode(bad), false); assert.equal((await w.feed.pair(bad)).why, 'bad'); }
  assert.equal(w.count(), 0);
  w.online = false; assert.equal((await w.feed.pair(b.code)).why, 'offline');
  w.online = true; w.answer = 'cut'; assert.equal((await w.feed.pair(b.code)).why, 'relay');
  for (w.answer of [403, 429, 503]) assert.equal((await w.feed.pair(b.code)).why, 'relay');
  assert.equal(w.feed.paired, null);
});

test('what is stored: keys that only open and cannot be taken out, sealed blobs, and K nowhere', async () => {
  const w = await world();
  await w.feed.names(); await w.feed.month('2026-11');
  const { id, enc, mac, ...rest } = w.store.all.get('link');
  assert.match(id, /^[0-9a-f]{32}$/);
  assert.deepEqual([enc.extractable, enc.usages, mac.extractable, mac.usages], [false, ['decrypt'], false, ['verify']]);
  assert.deepEqual(rest, { paired: AT + 120, top: AT, refused: null, gone: false, hand: null });
  assert.deepEqual([...w.store.all.keys()].sort(), ['blob:head', 'blob:m-2026-11', 'blob:names', 'link']);
  assert.deepEqual(w.store.all.get('blob:names').body, w.blobs.get('names').body, 'as it came');
  const text = JSON.stringify([...w.store.all], (k, v) => v instanceof Uint8Array ? Buffer.from(v).toString('latin1') : v);
  for (const secret of [KEY, Buffer.from(KEY, 'base64url').toString('latin1'), 'Google Chrome', 'YouTube']) assert.ok(!text.includes(secret), secret);
});

test('opened again: the last numbers are there at once, without the relay', async () => {
  const w = await world();
  await w.feed.names();
  w.online = false; w.now += 600;
  assert.equal(await w.open(), true);
  assert.deepEqual(w.feed.head, JSON.parse(FEED.head));
  await w.feed.refresh();
  assert.equal(await w.line(), 'Offline · as of 4:05 PM');
  w.online = true; w.answer = 'cut'; await w.feed.refresh();
  assert.equal(await w.line(), 'Can\'t reach the relay · as of 4:05 PM');
  for (w.answer of [500, 503, 403]) { await w.feed.refresh(); assert.equal(w.feed.problem, 'relay'); }
  w.answer = null; await w.feed.refresh();
  assert.equal(w.feed.problem, null);
});

test('storage that fails: the phone goes on, and only forgets sooner', async () => {
  const w = await world({ paired: false });
  w.store.fails = true;
  assert.deepEqual(await w.feed.pair(await w.code()), { ok: true });
  await w.feed.refresh();
  assert.equal((await w.feed.names()).state, 'ok');
  assert.equal(await w.open(), false);
});

test('unpairing forgets everything', async () => {
  const w = await world();
  await w.feed.names(); await w.feed.forget();
  assert.deepEqual([w.feed.head, w.feed.paired, w.feed.age, w.store.all.size], [null, null, null, 0]);
  await w.feed.refresh();
  assert.equal(w.count(), 1, 'only the names of before');
  assert.equal(await w.open(), false);
});

// ---- refresh
test('a head that did not change is not sent again; only the age changes', async () => {
  const w = await world();
  w.now += 240; await w.feed.refresh(false);
  assert.deepEqual(w.asked, ['GET /v1/f/ID/head?if']);
  assert.equal(await w.line(), 'Tracking · Code · updated 4 min ago');
});

test('before the PC\'s first copy: waiting; a copy that is there stays when the relay has none', async () => {
  const w = await world({ paired: false, blobs: {} });
  await w.feed.pair(await w.code()); await w.feed.refresh();
  assert.deepEqual([w.feed.problem, w.feed.head, await w.line()], ['waiting', null, 'Waiting for the PC\'s first copy']);
  await w.send(FEED); await w.feed.refresh();
  assert.deepEqual([w.feed.problem, await w.line()], [null, 'Tracking · Code · updated just now']);
  w.blobs.clear(); w.now += 300; await w.feed.refresh();
  assert.deepEqual([w.feed.problem, await w.line()], [null, 'Tracking · Code · updated 5 min ago']);
});

test('a head that does not open: the numbers stay, and a line says so', async () => {
  const w = await world();
  for (const spoil of [b => { b[60] ^= 1; }, b => { b[0] = 0; }]) {
    await w.head({ at: AT + 60 }); spoil(w.blobs.get('head').body);
    await w.feed.refresh();
    assert.deepEqual([w.feed.problem, w.feed.head.at, await w.line()], ['unread', AT, 'The newest copy could not be read · as of 4:05 PM']);
  }
  await w.send({ head: FEED.head }, OTHER); await w.feed.refresh();
  assert.equal(w.feed.problem, 'unread', 'another feed\'s head');
  w.blobs.set('head', { body: await sealed(KEY, 'names', FEED.names), stored: w.now }); await w.feed.refresh();
  assert.equal(w.feed.problem, 'unread', 'one blob for another');
  await w.send({ head: 'not json' }); await w.feed.refresh();
  assert.equal(w.feed.problem, 'unread');
});

test('a `v` from the future shows "Update this page", in head and in the others', async () => {
  const w = await world();
  await w.head({ v: 2, at: AT + 60 }); await w.feed.refresh();
  assert.deepEqual([w.feed.problem, await w.line(), w.feed.head.v], ['version', 'Update this page', 1]);
  const later = await world({ blobs: await stamped({ ...FEED, names: FEED.names.replace('"v":1', '"v":2') }) });
  assert.deepEqual(await later.feed.names(), { state: 'version' });
  later.count(); assert.deepEqual([await later.feed.names(), later.count()], [{ state: 'version' }, 0]);
});

test('an answer without the relay\'s headers is not the relay\'s', async () => {
  const w = await world(), real = w.fetch;
  w.fetch = async (...a) => { const r = await real(...a); return new Response(r.body, { status: r.status }); };
  await w.open(); await w.feed.refresh();
  assert.equal(w.feed.problem, 'relay');
});

// ---- months and names by their hashes
/** A month as the PC would have it after an edit. */
const changed = text => { const month = JSON.parse(text); month.days[0].r[0][3] += 60; return JSON.stringify(month); };

test('a month that is not the one head names is never shown and never kept', async () => {
  const w = await world(), other = changed(FEED['m-2026-12']);
  await w.send({ 'm-2026-12': other });
  assert.deepEqual(await w.feed.month('2026-12'), { state: 'missing' });
  assert.deepEqual(w.asked, ['GET /v1/f/ID/m-2026-12', 'GET /v1/f/ID/head?if'], 'head once more, then not');
  assert.ok(!w.store.all.has('blob:m-2026-12'));
  w.count(); assert.deepEqual([await w.feed.month('2026-12'), w.count()], [{ state: 'missing' }, 0], 'the next head tries again, not the next look');
  await w.send(await stamped({ ...FEED, 'm-2026-12': other })); await w.feed.refresh();
  assert.deepEqual(await w.feed.month('2026-12'), { state: 'ok', json: JSON.parse(other) });
});

test('a month the PC sent a moment before its head: asking for head once more is enough', async () => {
  const w = await world(), other = changed(FEED['m-2026-12']);
  await w.send(await stamped({ ...FEED, 'm-2026-12': other }));
  assert.deepEqual(await w.feed.month('2026-12'), { state: 'ok', json: JSON.parse(other) });
});

test('with a copy from before, that one stays, with its age', async () => {
  const w = await world();
  await w.feed.month('2026-12'); w.now += 500;
  const wrong = JSON.parse(FEED.head); wrong.months['2026-12'] = '00000000'; wrong.at += 60;
  await w.send({ head: JSON.stringify(wrong) }); await w.feed.refresh(); w.now += 10;
  assert.deepEqual(await w.feed.month('2026-12'), { state: 'old', json: JSON.parse(FEED['m-2026-12']), age: 510 });
});

test('a listed month that answers 404 is not here yet; one that is not listed has no data', async () => {
  const w = await world();
  w.blobs.delete('m-2026-11');
  assert.deepEqual(await w.feed.month('2026-11'), { state: 'missing' });
  await w.feed.month('2026-12');
  const less = JSON.parse(FEED.head); delete less.months['2026-12']; less.at += 60;
  await w.send({ head: JSON.stringify({ ...less, more: true }) }); await w.feed.refresh();
  assert.deepEqual(await w.feed.month('2026-12'), { state: 'none' });
  assert.ok(w.store.all.has('blob:m-2026-12'), 'while older months still arrive nothing is thrown away');
  await w.send({ head: JSON.stringify({ ...less, at: AT + 90 }) }); await w.feed.refresh();
  assert.ok(!w.store.all.has('blob:m-2026-12'));
});

test('offline or a busy relay: a month is asked for again at the next look', async () => {
  const w = await world();
  for (const wrong of [{ online: false }, { online: true, answer: 503 }]) { Object.assign(w, wrong); assert.deepEqual(await w.feed.month('2026-11'), { state: 'missing' }); }
  w.answer = null;
  assert.equal((await w.feed.month('2026-11')).state, 'ok');
});

test('two looks at once ask once', async () => {
  const w = await world();
  await Promise.all([w.feed.month('2026-11'), w.feed.month('2026-11'), w.feed.refresh(), w.feed.refresh(false)]);
  assert.deepEqual(w.asked.sort(), ['GET /v1/f/ID/head?if', 'GET /v1/f/ID/m-2026-11']);
});

// ---- icons
test('icons: each blob that head names, asked for once, kept, and gone when head names it no more', async () => {
  const icons = iconBlobs(folder('fixtures')), blobs = await stamped({ ...FEED, ...icons }), keys = Object.keys(JSON.parse(blobs.head).icons), w = await world({ blobs });
  assert.deepEqual(keys.map(k => 'i-' + k), Object.keys(icons));
  for (const k of keys) assert.deepEqual(await w.feed.icons(k), { state: 'ok', json: JSON.parse(icons['i-' + k]) });
  assert.equal(w.count(), keys.length);
  await w.open(); w.online = false;
  assert.deepEqual([(await w.feed.icons(keys[0])).state, w.count()], ['ok', 0], 'opened again, without a connection');
  w.online = true;
  assert.deepEqual([await w.feed.icons('5'), w.count()], [{ state: 'none' }, 0], 'one that head does not name is not asked for');
  const { [Object.keys(icons)[0]]: first, ...rest } = icons, less = await stamped({ ...FEED, ...rest });
  await w.send({ head: JSON.stringify({ ...JSON.parse(less.head), at: AT + 60, more: true }) }); await w.feed.refresh();
  assert.ok(!w.store.all.has('blob:i-' + keys[0]) && w.store.all.has('blob:i-' + keys[1]), 'older months on their way keep nothing of the icons');
  await w.send({ head: JSON.stringify({ ...JSON.parse(FEED.head), at: AT + 90 }) }); await w.feed.refresh();
  assert.deepEqual([...w.store.all.keys()].filter(k => k.startsWith('blob:i-')), [], 'a PC that sends none any more');
});

test('icons that are not the ones head names are never shown; the ones from before stay', async () => {
  const icons = iconBlobs(folder('fixtures')), blobs = await stamped({ ...FEED, ...icons }), w = await world({ blobs }), [name] = Object.keys(icons), key = name.slice(2);
  await w.feed.icons(key);
  const head = JSON.parse(blobs.head); head.icons[key] = '00000000'; head.at += 60;
  await w.send({ head: JSON.stringify(head) }); await w.feed.refresh();
  const got = await w.feed.icons(key);
  assert.deepEqual([got.state, got.json], ['old', JSON.parse(icons[name])]);
});

// ---- never backwards
test('a head older than one seen is refused, and the numbers stay', async () => {
  const w = await world();
  await w.head({ at: AT + 300 }); await w.feed.refresh();
  await w.send({ head: FEED.head }); w.now += 60; await w.feed.refresh();
  assert.deepEqual([w.feed.problem, w.feed.head.at, await w.line()], ['clock', AT + 300, 'The PC\'s clock went back · as of 4:10 PM']);
  await w.open();
  await w.feed.refresh();
  assert.equal(w.feed.problem, 'clock', 'also after a restart');
  await w.head({ at: AT + 300 }); await w.feed.refresh();
  assert.equal(w.feed.problem, null, 'the same time is not older');
});

test('a PC\'s clock that was put right: refused heads that differ are believed after an hour', async () => {
  const w = await world();
  await w.head({ at: AT + 5 * HOUR }); await w.feed.refresh();
  for (let minute = 0; minute < 60; minute++) {
    w.now = AT + 200 + minute * 60; await w.head({ at: AT + 200 + minute * 60 }); await w.feed.refresh(false);
    assert.equal(w.feed.problem, 'clock', 'minute ' + minute);
    if (minute === 30) await w.open();
  }
  w.now += 60; await w.head({ at: AT + 200 + HOUR }); await w.feed.refresh(false);
  assert.deepEqual([w.feed.problem, w.feed.head.at], [null, AT + 200 + HOUR]);
  w.now += 60; await w.head({ at: AT + 260 + HOUR }); await w.feed.refresh(false);
  assert.equal(w.feed.problem, null);
  assert.equal(await w.line(), 'Tracking · Code · updated just now');
});

test('one old head handed out again and again is never believed, whatever the relay calls it', async () => {
  const w = await world();
  await w.head({ at: AT + 300 }); await w.feed.refresh();
  await w.send({ head: FEED.head });
  for (let i = 0; i < 24 * 4; i++) {
    w.now += 900; Object.assign(w.blobs.get('head'), { stored: w.now - 5, xhash: String(i).padStart(16, '0') });   // fresh times, a new name each time
    if (i % 7 === 0) await w.send({ head: FEED.head });                                                             // or sealed anew
    await w.feed.refresh(false);
    assert.deepEqual([w.feed.problem, w.feed.head.at], ['clock', AT + 300]);
  }
});

test('an accepted head ends the row: an old one that comes later starts a new hour', async () => {
  const w = await world();
  await w.head({ at: AT + 300 }); await w.feed.refresh();
  await w.send({ head: FEED.head }); await w.feed.refresh();
  assert.equal(w.feed.problem, 'clock');
  w.now += 60; await w.head({ at: AT + 360 }); await w.feed.refresh();
  w.now += 2 * HOUR; await w.head({ at: AT + 10 }); await w.feed.refresh();
  assert.deepEqual([w.feed.problem, w.feed.head.at], ['clock', AT + 360]);
});

test('pairing again starts from nothing', async () => {
  const w = await world();
  await w.head({ at: AT + 5 * HOUR }); await w.feed.refresh();
  await w.send({ head: FEED.head }); await w.feed.refresh();
  assert.equal(w.feed.problem, 'clock');
  assert.deepEqual(await w.feed.pair(await w.code()), { ok: true });
  await w.feed.refresh();
  assert.deepEqual([w.feed.problem, w.feed.head.at], [null, AT]);
});

// ---- the age
test('a head cannot pass for newer than it is', async () => {
  const w = await world(), at = async behind => { w.now = AT + behind; w.blobs.get('head').stored = w.now - 120; await w.open(); await w.feed.refresh(); return w.feed.age; };
  assert.deepEqual(await at(3 * HOUR), { seconds: 3 * HOUR, longAgo: false }, 'two minutes old by the relay, three hours by its own time');
  assert.equal(await w.line(), 'No update since 4:05 PM');
  assert.deepEqual(await at(300), { seconds: 120, longAgo: false }, 'a clock can be five minutes wrong');
  assert.deepEqual(await at(-HOUR), { seconds: 120, longAgo: false }, 'or behind');
  assert.deepEqual(await at(48 * HOUR), { seconds: 120, longAgo: true }, 'two days: the date says it');
  assert.equal(await w.line(), 'Tracking · Code · as of 23 Dec, 4:05 PM');
  assert.equal(clock(16 * HOUR + 5 * 60 + 11), '4:05 PM');
});

test('no new head: 15 minutes while tracking, 45 in any other state; the phone\'s own time counts on', async () => {
  const w = await world(), after = async minutes => { w.now = AT + 5 + minutes * 60; return w.line(); };
  w.now = AT + 5; await w.send({ head: FEED.head }); await w.feed.refresh();
  assert.equal(await after(14), 'Tracking · Code · updated 14 min ago');
  assert.equal(await after(15), 'No update since 4:05 PM');
  w.now = AT + 5; await w.head({ state: 'idle', now: -1, at: AT + 1 }); await w.feed.refresh();
  assert.equal(await after(44), 'Paused · you\'re away · updated 44 min ago');
  assert.equal(await after(45), 'No update since 4:05 PM');
  assert.equal(await after(3 * 24 * 60), 'No update since 23 Dec, 4:05 PM');
});

test('the relay\'s clock and the phone\'s may differ: the age does not', async () => {
  const w = await world({ paired: false });
  w.relayAhead = 5 * HOUR; await w.send(FEED); w.now += 180;
  await w.feed.pair(await w.code()); await w.feed.refresh();
  assert.deepEqual([w.feed.age, w.feed.sinceStored], [{ seconds: 180, longAgo: false }, 180]);
});

// ---- 410
test('a PC that no longer shares: keys and numbers stay, the timer leaves it alone, an answer ends it', async () => {
  const w = await world();
  await w.feed.names(); w.count();
  w.gone = true; w.now += 60; await w.feed.refresh(false);
  const said = topLine({ head: w.feed.head, names: null }, { problem: w.feed.problem, age: w.feed.age });
  assert.deepEqual(said, { text: 'This PC no longer shares with this phone.', under: 'as of 4:05 PM' });
  w.count();
  for (let i = 0; i < 5; i++) await w.feed.refresh(false);
  assert.equal(w.count(), 0, 'nothing on the timer');
  assert.equal((await w.feed.names()).state, 'ok');
  await w.open();
  assert.equal(w.feed.problem, 'gone');
  await w.feed.refresh(); assert.equal(w.count(), 1, 'opened: once');
  w.answer = 'cut'; await w.feed.refresh(); w.answer = null; w.count();
  await w.feed.refresh(false); assert.equal(w.count(), 0, 'a failure in between changes nothing about that');
  w.gone = false; await w.feed.refresh();
  assert.equal(w.feed.problem, null);
  await w.feed.refresh(false); assert.equal(w.count(), 2);
});

test('a code taken in that state replaces keys, copies and the newest time', async () => {
  const w = await world();
  await w.head({ at: AT + 5 * HOUR }); await w.feed.refresh(); await w.feed.names(); await w.feed.month('2026-11');
  w.gone = true; await w.feed.refresh();
  const old = w.store.all.get('link').id;
  assert.deepEqual(await w.feed.pair(await w.code(OTHER)), { ok: true });
  assert.deepEqual([...w.store.all.keys()], ['link']);
  assert.notEqual(w.store.all.get('link').id, old);
  assert.deepEqual([w.feed.head, w.feed.problem], [null, null]);
  w.gone = false; w.blobs.clear(); await w.send(FEED, OTHER); await w.feed.refresh();
  assert.deepEqual([w.feed.problem, w.feed.head.at], [null, AT], 'an earlier time than the old link had seen');
});

test('an answer for the old link that comes after a new code is dropped', async () => {
  const w = await world(), real = w.fetch;
  await w.head({ at: AT + 9 * HOUR });
  let let_go; const held = new Promise(r => { let_go = r; });
  w.fetch = async (url, init) => { const r = await real(url, init); if (url.includes('/head') || url.includes('/m-')) await held; return r; };
  await w.open(); const late = [w.feed.refresh(), w.feed.month('2026-11')];
  await new Promise(r => setTimeout(r, 20));
  await w.feed.pair(await w.code(OTHER));
  let_go(); assert.deepEqual((await Promise.all(late))[1], { state: 'none' });
  assert.deepEqual([...w.store.all.keys()], ['link']);
  assert.deepEqual([w.feed.head, w.feed.problem, w.store.all.get('link').top], [null, null, 0]);
});

test('"no longer shares" that was meant for the old link does not touch the new one', async () => {
  const w = await world(), real = w.fetch;
  let let_go; const held = new Promise(r => { let_go = r; });
  w.gone = true; w.fetch = async (url, init) => { const r = await real(url, init); if (url.includes('/head')) await held; return r; };
  await w.open(); const late = w.feed.refresh();
  await new Promise(r => setTimeout(r, 20));
  await w.feed.pair(await w.code(OTHER));
  let_go(); await late;
  assert.deepEqual([w.feed.problem, w.store.all.get('link').gone], [null, false]);
});

test('a slow write from before a new code does not bring the old link back', async () => {
  const w = await world(), write = w.store.write;
  let started; const writing = new Promise(r => { started = r; });
  w.store.write = async function (...a) { started(); await new Promise(r => setTimeout(r, 30)); return write.apply(this, a); };
  await w.head({ at: AT + 60 }); const late = w.feed.refresh();
  await writing; w.store.write = write;
  await w.feed.pair(await w.code(OTHER)); await late; await new Promise(r => setTimeout(r, 40));
  assert.deepEqual([...w.store.all.keys()], ['link']);
  assert.equal(w.store.all.get('link').top, 0);
});

test('the code in what was pasted: the link or its end, and nothing that only looks like one', async () => {
  const code = 'QEFCQ0RFRkdISUpLTE1OTw', link = 'https://manassiak.github.io/time-tracker/app/#p=' + code;
  for (const text of [code, link, '  ' + link + '\n', '#p=' + code]) assert.equal(codeIn(text), code, text);
  for (const text of ['', 'no code', code + 'x', code.slice(1), link + '&x=1', 'p=' + code, link.replace('#', '?')]) assert.equal(codeIn(text), null, text);
  const p = await pairing(KEY);
  assert.equal(await codeId(p.code), p.id);
});

// ---- from a Safari tab to the Home Screen app
const kept = w => JSON.stringify([...w.store.all], (k, v) => v instanceof Uint8Array ? Buffer.from(v).toString('latin1') : v).includes(KEY);

test('a Safari tab hands its key over by a code of its own, which pairs another phone once', async () => {
  const w = await world({ tab: true });
  assert.deepEqual([w.feed.hand, kept(w)], ['ready', true]);
  const { code, done } = w.feed.offer();
  assert.ok(isCode(code)); assert.notEqual(code, KEY);
  assert.deepEqual(await done, { ok: true });
  assert.equal(w.feed.hand, 'copied');
  assert.deepEqual(w.asked, ['POST /v1/p/ID']);
  const app = createFeed({ relay: 'https://relay.test', store: memory(), fetch: w.fetch, now: () => w.now, online: () => true, persist: () => null });
  await app.start();
  assert.deepEqual(await app.pair(code), { ok: true });
  await app.refresh();
  assert.deepEqual([app.head, app.hand], [JSON.parse(FEED.head), null]);
  assert.equal((await app.pair(code)).why, 'used');
});

test('two codes are never the same, and the key goes ten minutes after the last one', async () => {
  const w = await world({ tab: true }), first = w.feed.offer();
  await first.done; w.now += 9 * 60;
  const second = w.feed.offer(); await second.done;
  assert.notEqual(first.code, second.code);
  w.now += 9 * 60; await w.feed.refresh();
  assert.deepEqual([w.feed.hand, kept(w)], ['copied', true], 'counted from the last');
  w.now += 60; await w.feed.refresh();
  assert.deepEqual([w.feed.hand, kept(w), w.feed.offer()], ['over', false, null]);
  assert.deepEqual([w.feed.problem, w.feed.head.at], [null, AT], 'the pairing itself stays');
  await w.open(); assert.equal(w.feed.hand, 'over');
});

test('the key goes a day after pairing whatever happens, at a start without a connection too, and with a clock put back', async () => {
  const w = await world({ tab: true });
  w.now += 24 * HOUR - 1; await w.open(); assert.deepEqual([w.feed.hand, kept(w)], ['ready', true]);
  await w.feed.offer().done; w.now += 1; w.online = false;
  await w.open(); assert.deepEqual([w.feed.hand, kept(w)], ['over', false], 'a code just before does not add to the day');
  const back = await world({ tab: true });
  back.now -= HOUR; await back.open(); assert.deepEqual([back.feed.hand, kept(back)], ['over', false]);
});

test('no code without the relay: it says so, and a taken place is no code either', async () => {
  const w = await world({ tab: true }), bad = 'That code will not work: it could not be stored online. Tap Copy code again for a new one.';
  w.online = false; assert.deepEqual(await w.feed.offer().done, { ok: false, text: 'This phone is offline. ' + bad });
  w.online = true; w.answer = 'cut'; assert.deepEqual(await w.feed.offer().done, { ok: false, text: 'Can\'t reach the relay. ' + bad });
  for (const status of [409, 429, 503]) { w.answer = status; assert.deepEqual(await w.feed.offer().done, { ok: false, text: bad }, String(status)); }
  w.answer = null; assert.deepEqual(await w.feed.offer().done, { ok: true });
});

test('Stay in Safari and Forget take the key; a phone that is no Safari tab never has it', async () => {
  const w = await world({ tab: true });
  w.feed.stay(); await w.feed.refresh();
  assert.deepEqual([w.feed.hand, kept(w), w.feed.head.at, w.feed.offer()], [null, false, AT, null]);
  const gone = await world({ tab: true }); await gone.feed.forget(); assert.equal(gone.store.all.size, 0);
  const other = await world(); assert.deepEqual([other.feed.hand, kept(other), other.feed.offer()], [null, false, null]);
});

test('the sample has a feed\'s face, and asks for nothing twice', async () => {
  const asked = [], feed = createSample(async path => { asked.push(path); return { json: async () => JSON.parse(FEED[path.replace(/^demo\/|\.json$/g, '')]) }; });
  await feed.start(); await feed.refresh(true);
  assert.equal(feed.head.at, AT); assert.equal((await feed.names()).state, 'ok'); await feed.names();
  assert.equal((await feed.month('2026-11')).json.month, '2026-11'); assert.deepEqual(await feed.month('2026-10'), { state: 'none' });
  assert.deepEqual(asked, ['demo/head.json', 'demo/names.json', 'demo/m-2026-11.json']);
  const real = Object.keys(createFeed({ relay: '', store: memory() })).filter(k => !['pair', 'forget', 'offer', 'stay'].includes(k));
  assert.deepEqual(real.filter(k => !(k in feed)), []);
});
