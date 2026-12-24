// What the page's own tests and pictures share: the page under its real address, the relay's real code behind it (in this
// process, its database in memory), a PC that sends the fixtures, and a browser that must never complain.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { getPlatformProxy } from 'wrangler';
import worker, { schema } from '../../relay/worker.js';
import { KEY, TOKEN, folder, pairing, plainBlobs, sealed } from '../../tools/fakepc.mjs';
import { derive, unb64url } from '../../app/crypto.js';
import { APP } from './browser.mjs';

export const FEED = plainBlobs(folder('fixtures')), HEAD = JSON.parse(FEED.head), PC = JSON.parse(readFileSync(folder('fixtures') + 'expected.json', 'utf8'));
/** The clock of every run: two minutes after the PC made the fixtures. */
export const NOW = HEAD.at + 120;
const RELAY = 'https://relay.test', TYPES = { html: 'text/html', js: 'text/javascript', css: 'text/css', json: 'application/json', woff2: 'font/woff2', svg: 'image/svg+xml', png: 'image/png', webmanifest: 'application/manifest+json' };

/** The relay and a PC: { call, send, head, code, drop, stop }. One database for all, emptied by each `relayOf`. */
let proxy;
export async function relayOf() {
  proxy ||= await getPlatformProxy({ configPath: fileURLToPath(new URL('../../relay/wrangler.jsonc', import.meta.url)), persist: false });
  const db = proxy.env.DB;
  await db.batch(schema().map(s => db.prepare(s)));
  await db.batch(['feeds', 'blobs', 'codes', 'counts'].map(t => db.prepare('DELETE FROM ' + t)));
  const r = {
    now: NOW,
    call: (method, path, { body, headers = {} } = {}) => worker.fetch(new Request(RELAY + path, { method, body, headers: { 'CF-Connecting-IP': '203.0.113.7', ...headers } }), { DB: db, NOW: Math.floor(r.now) }),
    async put(path, options, wanted) { const got = await r.call(...path, options); assert.ok(wanted.includes(got.status), path.join(' ') + ' -> ' + got.status); },
    /** The PC sends these blobs, head last. */
    async send(blobs, key = KEY, token = TOKEN) {
      const { id } = await derive(unb64url(key));
      for (const name of Object.keys(blobs).sort((a, b) => (a === 'head') - (b === 'head')))
        await r.put(['PUT', `/v1/f/${id}/${name}`], { body: await sealed(key, name, blobs[name]), headers: { Authorization: 'Bearer ' + token } }, [200, 201]);
    },
    /** A head that differs from the fixtures' in `change`. */
    head: change => r.send({ head: JSON.stringify({ ...HEAD, ...change }) }),
    async code(key = KEY) { const p = await pairing(key); await r.put(['POST', '/v1/p/' + p.id], { body: p.envelope }, [201]); return p; },
    async drop(name, key = KEY, token = TOKEN) { const { id } = await derive(unb64url(key)); await r.put(['DELETE', `/v1/f/${id}${name ? '/' + name : ''}`], { headers: { Authorization: 'Bearer ' + token } }, [204]); },
  };
  return r;
}
export const stop = async () => { if (proxy) await proxy.dispose(); proxy = null; };

/**
 * A phone: a browser context with storage of its own. `relay`: relayOf's, or null for a page that has none yet.
 * `close` at the end checks that nothing was in the console but Chromium's own lines about the relay's refusals (`expect`: the
 * statuses of more of them), and that nothing was asked for but the app's folder and the relay.
 */
export async function phone(browser, { relay = null, look = 'dark', size = { width: 390, height: 844 }, now = NOW, touch = true, expect = [], ...more } = {}) {
  const context = await browser.newContext({ viewport: size, colorScheme: look, deviceScaleFactor: 2, hasTouch: touch, isMobile: true, locale: 'en-GB', timezoneId: 'America/New_York', serviceWorkers: 'block', ...more });
  const p = { context, cut: null, asked: [], strange: [], console: [], refused: [] };
  await context.route('**/*', async route => {
    const request = route.request(), url = new URL(request.url());
    if (url.origin === RELAY && relay) {
      p.asked.push(request.method() + ' ' + url.pathname.replace(/[0-9a-f]{32}/, 'ID') + (url.search && '?if'));
      if (request.method() === 'OPTIONS' || Object.keys(request.headers()).some(h => /^(authorization|x-)/.test(h))) p.strange.push('asks for leave: ' + request.method() + ' ' + request.url());
      if (p.cut) return route.abort(p.cut);
      const got = await relay.call(request.method(), url.pathname + url.search, { headers: { Origin: new URL(APP).origin } });
      if (got.status >= 400) p.refused.push(got.status);
      return route.fulfill({ status: got.status, headers: Object.fromEntries(got.headers), body: Buffer.from(await got.arrayBuffer()) });
    }
    if (!url.href.startsWith(APP)) { p.strange.push(url.href); return route.abort(); }
    const file = url.pathname.slice(new URL(APP).pathname.length) || 'index.html', path = folder('app') + file;
    if (!existsSync(path)) { p.strange.push('not there: ' + file); return route.fulfill({ status: 404, body: '' }); }
    let body = readFileSync(path);
    if (relay && (file === 'index.html' || file === 'config.js')) body = body.toString('utf8').replaceAll('https://relay.invalid', RELAY);
    return route.fulfill({ contentType: TYPES[file.split('.').pop()], body });
  });
  context.setDefaultTimeout(8000);
  p.page = await context.newPage();
  p.page.on('console', m => p.console.push(m.type() + ': ' + m.text())); p.page.on('pageerror', e => p.console.push('error: ' + e));
  await p.page.clock.install({ time: now * 1000 });
  Object.assign(p, {
    /** Opens the page, with a code in its address or without. */
    open: async (link = APP) => { await p.page.goto('about:blank'); await p.page.goto(link); return p; },
    /** Lets time pass on the phone and at the relay: a jump, in which a timer that is due fires once. */
    async pass(seconds) { if (relay) relay.now += seconds; await p.page.clock.fastForward(seconds * 1000); },
    paired: async () => { await p.open((await relay.code()).link); await p.page.locator('main[aria-busy=false]').waitFor(); return p; },
    line: () => p.page.locator('.fresh span').first().innerText(),
    main: () => p.page.locator('main').innerText(),
    async close() {
      await context.close();
      const allowed = p.refused.concat(expect);
      const left = p.console.filter(text => !allowed.some(status => text.includes('status of ' + status)) && !(p.wasCut && /ERR_/.test(text)));
      assert.deepEqual([left, p.strange], [[], []], 'the console, and what was asked for');
    },
  });
  return p;
}
