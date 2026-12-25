// feed.js in a real browser, with its own storage (IndexedDB) and the relay as it will run: what Node has no part of.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { APP, launch } from './browser.mjs';
import { startRelay } from '../relay-dev.mjs';
import { KEY, TOKEN, folder, pairing, plainBlobs, send } from '../../tools/fakepc.mjs';
import { derive, unb64url } from '../../../site/app/crypto.js';

const RELAY = 'https://relay.invalid', FEED = plainBlobs(folder('fixtures'));

test('pair, close, open again without a connection, unpair', async () => {
  const [relay, browser] = await Promise.all([startRelay({ OPEN: '1' }), launch()]);
  try {
    assert.deepEqual(await send(relay.url, KEY, TOKEN, FEED), Object.keys(FEED).map((_, i) => i ? 200 : 201));
    const { id } = await derive(unb64url(KEY)), p = await pairing(KEY);
    assert.equal((await fetch(`${relay.url}/v1/p/${p.id}`, { method: 'POST', body: p.envelope })).status, 201);

    const context = await browser.newContext({ timezoneId: 'Pacific/Auckland', locale: 'de-DE' }), logged = [];
    await context.route('**/*', async route => {
      const url = new URL(route.request().url()), file = folder('../site/app') + url.pathname.slice(new URL(APP).pathname.length);
      if (url.origin === RELAY) {
        if (context.cut) return route.abort();
        const got = await route.fetch({ url: relay.url + url.pathname + url.search });
        return route.fulfill({ response: got });
      }
      if (url.pathname.endsWith('.js') && existsSync(file)) return route.fulfill({ contentType: 'text/javascript', body: readFileSync(file) });
      return route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>feed</title>' });
    });
    /** The page anew, as after closing the app; the feed is `window.feed`. */
    const open = async () => {
      const page = await context.newPage();
      page.on('console', m => logged.push(m.text())); page.on('pageerror', e => logged.push(String(e)));
      await page.goto(APP);
      const paired = await page.evaluate(async RELAY => {
        const { createFeed, browserStore } = await import('./feed.js');
        window.feed = createFeed({ relay: RELAY, store: browserStore() });
        return window.feed.start();
      }, RELAY);
      return { page, paired };
    };

    let { page, paired } = await open();
    assert.equal(paired, false);
    assert.deepEqual(await page.evaluate(code => feed.pair(code), p.code), { ok: true });
    const seen = await page.evaluate(async () => { await feed.refresh(); return { problem: feed.problem, head: feed.head, names: await feed.names(), month: await feed.month('2026-12') }; });
    assert.deepEqual(seen, { problem: null, head: JSON.parse(FEED.head), names: { state: 'ok', json: JSON.parse(FEED.names) }, month: { state: 'ok', json: JSON.parse(FEED['m-2026-12']) } });
    assert.equal((await page.evaluate(code => feed.pair(code), p.code)).why, 'used');
    await page.close();

    context.cut = true;
    ({ page, paired } = await open());
    assert.equal(paired, true);
    const kept = await page.evaluate(async () => { await feed.refresh(); return { problem: feed.problem, at: feed.head.at, names: (await feed.names()).state, month: (await feed.month('2026-12')).state, other: (await feed.month('2026-11')).state }; });
    assert.deepEqual(kept, { problem: 'relay', at: JSON.parse(FEED.head).at, names: 'ok', month: 'ok', other: 'missing' });
    const keys = await page.evaluate(async () => {
      const db = await new Promise(done => { const r = indexedDB.open('time-tracker-phone'); r.onsuccess = () => done(r.result); });
      const link = await new Promise(done => { const r = db.transaction('feed').objectStore('feed').get('link'); r.onsuccess = () => done(r.result); });
      db.close();
      const out = [];
      for (const k of [link.enc, link.mac]) out.push(k.extractable, ...k.usages, await crypto.subtle.exportKey('raw', k).then(() => 'taken out', () => 'stays'));
      return out;
    });
    assert.deepEqual(keys, [false, 'decrypt', 'stays', false, 'verify', 'stays']);

    context.cut = false;
    await page.evaluate(async () => { await feed.refresh(); await feed.forget(); });
    await page.close();
    ({ page, paired } = await open());
    assert.equal(paired, false);
    assert.equal(await page.evaluate(() => feed.head), null);
    assert.deepEqual(logged.filter(text => !/Failed to load resource/.test(text)), []);
    for (const secret of [KEY, p.code, id]) assert.ok(!logged.join('\n').includes(secret), 'nothing of the link in the console');
  } finally { relay.stop(); await browser.close(); }
});
