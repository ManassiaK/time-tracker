// The whole way, over a real connection (server.mjs), so that the browser itself holds the relay to its answers: a visit from
// the first tap to the last, an iPhone's two halves, phones that are turned away and come back, and a feed that is hostile in
// every word. `close` fails on anything in the console, on any address but the page's and the relay's, and on any OPTIONS.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { APP, launch } from './browser.mjs';
import { FEED, HEAD, PC, phone, relayOf, stop } from './page-kit.mjs';
import { serve } from './server.mjs';
import { hostile } from '../../tools/fakepc.mjs';

let browser, relay, server;
before(async () => { server = await serve(); browser = await launch(server); });
after(async () => { await browser.close(); await server.close(); await stop(); });
const OTHER = { key: Buffer.alloc(32, 9).toString('base64url'), token: Buffer.alloc(32, 8).toString('base64url') };
const start = async (feed = FEED) => { relay = await relayOf(); await relay.send(feed); };
const button = (p, name) => p.page.getByRole('button', { name, exact: true }), tap = (p, name) => button(p, name).click();
const says = (p, text) => p.page.getByText(text).first().waitFor();
const to = async (p, tab) => { await p.page.locator('.nav').getByRole('button', { name: tab, exact: true }).click(); await p.page.locator('.nav [aria-current=page]', { hasText: tab }).waitFor(); await p.page.locator('main[aria-busy=false]').waitFor(); };
const refresh = async p => { await tap(p, 'Refresh'); await p.page.locator('[aria-label=Refresh][aria-busy=false]').waitFor(); };
const total = async p => (await p.page.locator('.total').first().innerText()).replace(/\u00a0/g, ' ');
const lines = async p => (await p.page.locator('.two b').allInnerTexts()).map(t => t.replace(/\u00a0/g, ' '));

test('one visit: pair, every screen, news, offline, back, unpair', async () => {
  await start();
  const p = await (await phone(browser, { relay, server })).paired(), of = key => PC.periods.find(x => x.key === key);
  assert.equal(p.page.url(), APP, 'no code left in the address');
  assert.equal(await total(p), PC.glance.total);
  await to(p, 'History'); assert.deepEqual(await lines(p), [of('7').totalText, of('7').avgText]);
  await tap(p, 'All time'); await p.page.waitForFunction(want => document.querySelector('.two b').textContent.replace(/\u00a0/g, ' ') === want, of('all').totalText);
  await to(p, 'Apps'); assert.equal((await p.page.locator('.rows .name').first().innerText()), PC.glance.top[0].name);
  await to(p, 'Progress'); await says(p, HEAD.game.title);
  await to(p, 'Today'); await relay.head({ at: HEAD.at + 60, state: 'idle' }); await p.pass(61); await p.page.locator('.fresh', { hasText: 'you\'re away' }).waitFor();
  await p.page.evaluate(() => navigator.serviceWorker.ready.then(() => 0));
  await p.context.setOffline(true); p.wasCut = true; p.cut = 'internetdisconnected';
  await p.open(); await p.page.locator('.fresh', { hasText: 'Offline' }).waitFor(); assert.equal(await total(p), PC.glance.total);
  await to(p, 'History'); assert.deepEqual(await lines(p), [of('7').totalText, of('7').avgText], 'the months it had');
  await p.context.setOffline(false); p.cut = null;
  await refresh(p); await p.page.locator('.fresh', { hasText: 'you\'re away' }).waitFor();
  await tap(p, 'Phone and PC'); await tap(p, 'Unpair this phone…'); await tap(p, 'Unpair'); await p.page.locator('.steps').waitFor();
  const n = p.asked.length; await p.pass(61); await p.page.waitForTimeout(200); assert.equal(p.asked.length, n);
  await p.close();
});

test('an iPhone: the tab stores a code of its own without asking for leave, and the app takes it', async () => {
  await start();
  const p = await (await phone(browser, { relay, server, standalone: false })).paired();
  await tap(p, 'Copy code'); await says(p, 'Copied. It works once, for ten minutes.');
  assert.deepEqual(p.asked.filter(a => a.startsWith('POST')), ['POST /v1/p/ID/take', 'POST /v1/p/ID']);
  const a = await phone(browser, { relay, server, standalone: true }); a.board = p.board;
  await a.open(); await tap(a, 'Paste'); await a.page.locator('.total').waitFor(); assert.equal(await total(a), PC.glance.total);
  await a.close(); await p.close();
});

test('two phones and one code: the second reads that it was used; a code of its own pairs it too', async () => {
  await start();
  const { link } = await relay.code(), p = await phone(browser, { relay, server });
  await p.open(link); await p.page.locator('.total').waitFor(); await p.close();
  const q = await phone(browser, { relay, server });
  await q.open(link); await says(q, 'This code was already used. If that wasn\'t a phone of yours, choose Disconnect phones… on the PC, then Show code.');
  await q.open((await relay.code()).link); await q.page.locator('.total').waitFor();
  await q.close();
});

test('the PC stops sharing: said, the last numbers stay, nothing asks by itself; it shares again: the numbers are back', async () => {
  await start();
  const p = await (await phone(browser, { relay, server })).paired();
  await relay.drop(); await refresh(p); await says(p, 'This PC no longer shares with this phone.'); await says(p, 'Pair again?'); assert.equal(await total(p), PC.glance.total);
  const n = p.asked.length; await p.pass(61); await p.pass(61); await p.page.waitForTimeout(200); assert.equal(p.asked.length, n, 'not on the timer');
  await p.open(); await says(p, 'Pair again?'); assert.equal(await total(p), PC.glance.total, 'also after a new start');
  relay.now += 60; await relay.send({ ...FEED, head: JSON.stringify({ ...HEAD, at: HEAD.at + 300, state: 'idle' }) });
  await refresh(p); await p.page.locator('.fresh', { hasText: 'you\'re away' }).waitFor(); assert.equal(await p.page.getByText('Pair again?').count(), 0);
  // cut off for good, and paired with the PC's new feed
  await relay.drop(); await refresh(p); await relay.send(FEED, OTHER.key, OTHER.token);
  await tap(p, 'Paste a code'); await p.page.getByLabel('Code or link').fill((await relay.code(OTHER.key)).link); await tap(p, 'Pair');
  await p.page.locator('.fresh', { hasText: 'Tracking' }).waitFor(); assert.equal(await p.page.getByText('Pair again?').count(), 0);
  await p.close();
});

test('a feed that is hostile in every word stays text, on every screen', async () => {
  await start(await hostile(FEED));
  const p = await (await phone(browser, { relay, server })).paired();
  const seen = [];
  /** Nothing that was in a name has become part of the page. */
  const clean = async where => {
    const got = await p.page.evaluate(() => ({
      url: location.href, wide: document.documentElement.scrollWidth > innerWidth, metas: document.querySelectorAll('meta[http-equiv]').length, title: document.title,
      made: [...document.querySelectorAll('form, img, iframe, object, embed, base, a, body script, #page style')].map(e => e.outerHTML.slice(0, 80)),
      on: [...document.querySelectorAll('*')].flatMap(e => e.getAttributeNames().filter(n => /^on/i.test(n) || /javascript:/i.test(e.getAttribute(n)))),
      text: document.body.innerText,
    }));
    assert.deepEqual({ ...got, text: 0 }, { url: APP, wide: false, metas: 1, title: 'Time Tracker', made: [], on: [], text: 0 }, where);
    seen.push([where, got.text]);
  };
  await clean('Today'); assert.equal(await total(p), PC.glance.total);
  await tap(p, 'Phone and PC'); await p.page.locator('dialog').waitFor(); await clean('the sheet'); await p.page.keyboard.press('Escape'); await p.page.locator('dialog').waitFor({ state: 'detached' });
  await p.page.locator('#day-1').click(); await says(p, 'Tuesday, 22 December'); await p.page.locator('main[aria-busy=false]').waitFor(); await clean('another day');
  await to(p, 'History'); await clean('History');
  await to(p, 'Apps');
  for (const kind of ['Categories', 'Sites', 'Games', 'Apps']) { await p.page.locator('main').getByRole('button', { name: kind, exact: true }).click(); await p.page.locator('[aria-pressed=true]', { hasText: kind }).waitFor(); await p.page.locator('main[aria-busy=false]').waitFor(); await clean(kind); }
  await p.page.locator('.rows button').first().click(); await button(p, 'Back').waitFor(); await clean('an app');
  await to(p, 'Progress'); await clean('Progress');
  await p.page.locator('.medals button').first().click(); await p.page.locator('dialog').waitFor(); await clean('a badge');
  for (const [where, text] of seen) assert.match(text, /<(img|meta|form|a|\/script)[^\n]*>/, where + ' shows them as they are');
  await p.close();
});
