// What the page's own tests and pictures share: the page under its real address, the relay's real code behind it (in this
// process, its database in memory), a PC that sends the fixtures, and a browser that must never complain.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { getPlatformProxy } from 'wrangler';
import worker, { schema } from '../../relay/worker.js';
import { KEY, TOKEN, folder, iconBlobs, pairing, plainBlobs, sealed, stamped } from '../../tools/fakepc.mjs';
import { derive, unb64url } from '../../../site/app/crypto.js';
import { versionOf } from '../../tools/version.mjs';
import { RELAY as OWN } from '../../../site/app/config.js';
import { APP, RELAY } from './browser.mjs';

export const FEED = plainBlobs(folder('fixtures')), HEAD = JSON.parse(FEED.head), PC = JSON.parse(readFileSync(folder('fixtures') + 'expected.json', 'utf8'));
/** The same feed with the made-up icons: some of its apps and sites have one, and its head names their blobs. */
export const PICTURED = await stamped({ ...FEED, ...iconBlobs(folder('fixtures')) });
/** The clock of every run: two minutes after the PC made the fixtures. */
export const NOW = HEAD.at + 120;
const TYPES = { html: 'text/html', js: 'text/javascript', css: 'text/css', json: 'application/json', woff2: 'font/woff2', svg: 'image/svg+xml', png: 'image/png', webmanifest: 'application/manifest+json' };

/** A file as it is served: with a relay or, for the state before there was one, without; and sw.js with the version of
 *  what is served then. `change`: { file: text => text }, for a newer version of the page. */
function served(file, relay, change = {}) {
  let body = readFileSync(folder('../site/app') + file);
  if (file === 'index.html' || file === 'config.js') body = Buffer.from(body.toString('utf8').replaceAll(OWN, relay ? RELAY : 'https://relay.invalid'));
  if (change[file]) body = Buffer.from(change[file](body.toString('utf8')));
  if (file === 'sw.js') body = Buffer.from(body.toString('utf8').replace(/const VERSION = '[0-9a-f]{8}'/, `const VERSION = '${versionOf(f => served(f, relay, change))}'`));
  return body;
}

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
 * `server`: server.mjs's, with the service worker, which the other tests do without; `change` (see served) is what a newer page
 * differs in.
 * `standalone`: an iPhone, false in a Safari tab and true in the Home Screen app, with `p.board` for its clipboard: never the
 * PC's own (null: it may not be used). `spoil`: a file that comes with one byte too many.
 * `close` at the end checks that nothing was in the console but Chromium's own lines about the relay's refusals (`expect`: the
 * statuses of more of them), and that nothing was asked for but the app's folder and the relay.
 */
export async function phone(browser, { relay = null, look = 'dark', size = { width: 390, height: 844 }, now = NOW, touch = true, expect = [], server = null, standalone, ...more } = {}) {
  const context = await browser.newContext({ viewport: size, colorScheme: look, deviceScaleFactor: 2, hasTouch: touch, isMobile: true, locale: 'en-GB', timezoneId: 'America/New_York', serviceWorkers: server ? 'allow' : 'block', ...more });
  const p = { context, cut: null, asked: [], files: [], change: {}, spoil: null, board: '', strange: [], console: [], refused: [] };
  /** What the page's address and the relay's answer: { status, headers, body }, or { abort } for no answer. */
  const answer = async ({ method, url, headers, body }) => {
    if (url.origin === RELAY && relay) {
      p.asked.push(method + ' ' + url.pathname.replace(/[0-9a-f]{32}/, 'ID') + (url.search && '?if'));
      if (method === 'OPTIONS' || Object.keys(headers).some(h => /^(authorization|x-)/.test(h))) p.strange.push('asks for leave: ' + method + ' ' + url);
      if (p.cut) return { abort: p.cut };
      const got = await relay.call(method, url.pathname + url.search, { body, headers: { Origin: new URL(APP).origin } });
      if (got.status >= 400) p.refused.push(got.status);
      return { status: got.status, headers: Object.fromEntries(got.headers), body: Buffer.from(await got.arrayBuffer()) };
    }
    if (!url.href.startsWith(APP)) { p.strange.push(url.href); return { abort: 'failed' }; }
    const file = url.pathname.slice(new URL(APP).pathname.length) || 'index.html';
    if (!existsSync(folder('../site/app') + file)) { p.strange.push('not there: ' + file); return { status: 404, body: '' }; }
    p.files.push([file, headers['cache-control']]);
    if (p.cut === 'internetdisconnected') return { abort: p.cut };
    return { status: 200, headers: { 'Content-Type': TYPES[file.split('.').pop()], 'Cache-Control': 'max-age=600' }, body: Buffer.concat([served(file, relay, p.change), Buffer.from(p.spoil === file ? ' ' : '')]) };
  };
  if (server) { server.answer = answer; context.on('request', r => { if (![APP, RELAY + '/'].some(ours => r.url().startsWith(ours))) p.strange.push(r.url()); }); }
  else await context.route('**/*', async route => {
    const r = route.request(), got = await answer({ method: r.method(), url: new URL(r.url()), headers: r.headers(), body: r.postDataBuffer() || undefined });
    return got.abort ? route.abort(got.abort) : route.fulfill(got);
  });
  context.setDefaultTimeout(8000);
  if (standalone !== undefined) {
    await context.exposeFunction('boardWrite', (text, inTap) => { if (p.board === null || !inTap) return false; p.board = text; return true; });
    await context.exposeFunction('boardRead', inTap => inTap ? p.board : null);
    await context.addInitScript(standalone => {
      Object.defineProperty(navigator, 'standalone', { value: standalone });
      const refused = () => { throw new DOMException('not allowed', 'NotAllowedError'); }, tapped = () => navigator.userActivation.isActive;
      Object.defineProperty(navigator, 'clipboard', { value: { writeText: async text => { if (!await window.boardWrite(text, tapped())) refused(); }, readText: async () => { const text = await window.boardRead(tapped()); return text === null ? refused() : text; } } });
    }, standalone);
  }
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
      const left = p.console.filter(text => (server || text !== 'warning: Service Worker registration blocked by Playwright') && !allowed.some(status => text.includes('status of ' + status)) && !(p.wasCut && /ERR_/.test(text)));
      assert.deepEqual([left, p.strange], [[], []], 'the console, and what was asked for');
    },
  });
  return p;
}
