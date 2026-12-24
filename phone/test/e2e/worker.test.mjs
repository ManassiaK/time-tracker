// The service worker: a start without a connection, a newer version of the page, and what it must leave alone.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { APP, launch } from './browser.mjs';
import { FEED, HEAD, phone, relayOf, stop } from './page-kit.mjs';
import { serve } from './server.mjs';
import { lists } from '../../tools/version.mjs';

let browser, relay, server;
before(async () => { server = await serve(); browser = await launch(server); });
after(async () => { await browser.close(); await server.close(); await stop(); });
const tap = (p, name) => p.page.getByRole('button', { name, exact: true }).click();
/** A paired phone whose service worker has kept the page. */
const kept = async options => {
  relay = await relayOf(); await relay.send(FEED);
  const p = await (await phone(browser, { relay, server, ...options })).paired();
  await p.page.evaluate(() => navigator.serviceWorker.ready.then(() => 0));
  return p;
};
/** Opened again: from the second time on the page comes from the worker, and a newer one has to wait for it. */
const controlled = async options => { const p = await kept(options); await p.open(); await p.page.locator('.total').waitFor(); assert.ok(await p.page.evaluate(() => !!navigator.serviceWorker.controller)); return p; };
const cut = async p => { p.cut = 'internetdisconnected'; p.wasCut = true; await p.context.setOffline(true); };
/** Every address in every cache, by cache. */
const caches_ = p => p.page.evaluate(async () => { const all = {}; for (const name of await caches.keys()) all[name] = (await (await caches.open(name)).keys()).map(r => r.url); return all; });
/** What the page's own file says from its cache. */
const text = (p, file) => p.page.evaluate(async file => { const c = (await caches.keys()).filter(n => n.startsWith('time-tracker-phone-')); return [c.length, await (await (await caches.open(c[c.length - 1])).match(file)).text()]; }, file);
const newer = { 'app.css': t => t + '\n.of-the-newer-page { color: red; }\n', 'files.js': t => t + '\nself.NEWER = true;\n' };
const isNew = p => p.page.evaluate(() => [...document.styleSheets[0].cssRules].some(r => r.selectorText === '.of-the-newer-page'));
/** The browser looks for a newer page. Gives what became of it: 'installed', 'redundant' when it was not kept, or null. */
const look = p => p.page.evaluate(async () => {
  const r = await navigator.serviceWorker.ready, next = (await r.update(), r.installing || r.waiting);
  return next && new Promise(done => { const told = () => { if (next.state !== 'installing') done(next.state); }; next.addEventListener('statechange', told); told(); });
});

test('after one visit the page starts without a connection, with its last numbers', async () => {
  const p = await kept();
  await cut(p); p.asked.length = 0;
  await p.open(); await p.page.locator('.total').waitFor();
  assert.equal((await p.page.locator('.total').innerText()).replace(/\u00a0/g, ' '), '2h 40m');
  await p.page.locator('.fresh', { hasText: 'Offline' }).waitFor();
  assert.equal(await p.line(), 'Offline · as of 4:05 PM');
  assert.equal(await p.page.evaluate(() => document.fonts.ready.then(f => [...f].filter(x => x.status === 'loaded').length > 0)), true, 'with its own letters');
  await p.close();
});

test('it keeps every file of the page, asked for past the browser\'s cache, and nothing of the relay\'s', async () => {
  const p = await kept(), { FILES } = lists();
  await p.open(); await p.page.locator('.total').waitFor(); await tap(p, 'History'); await p.page.locator('.day-row').first().waitFor();
  const [[name, addresses], ...others] = Object.entries(await caches_(p));
  assert.match(name, /^time-tracker-phone-[0-9a-f]{8}$/); assert.deepEqual(others, []);
  assert.deepEqual(addresses.sort(), FILES.map(f => APP + f).sort());
  assert.deepEqual(p.files.filter(([file, how]) => how === 'no-cache' && FILES.includes(file)).map(([file]) => file).sort(), [...FILES].sort());
  assert.ok(p.asked.some(a => a.startsWith('GET')), 'the relay was asked by the page itself');
  await p.close();
});

test('a newer page waits for the user\'s tap, then all of it is new', async () => {
  const p = await controlled();
  await p.page.evaluate(() => caches.open('somebody-elses').then(() => 0));
  p.change = newer; await look(p);
  await p.page.locator('.news').waitFor();
  await p.page.reload(); await p.page.locator('.news').waitFor();
  assert.equal(await isNew(p), false, 'still the old one');
  await tap(p, 'Phone and PC, update ready'); await p.page.locator('dialog', { hasText: 'A new version of this page is here.' }).waitFor();
  await Promise.all([p.page.waitForEvent('load'), tap(p, 'Update')]);
  await p.page.locator('.total').waitFor();
  assert.equal(await isNew(p), true);
  assert.equal(await p.page.locator('.news').count(), 0);
  const [caches, css] = await text(p, 'app.css');
  assert.equal(caches, 1, 'the old version is gone'); assert.match(css, /of-the-newer-page/);
  assert.ok('somebody-elses' in await caches_(p), 'the host\'s other caches are not ours');
  await p.close();
});

test('without a tap it comes when the page was closed and is opened again', async () => {
  const p = await controlled();
  p.change = newer; await look(p); await p.page.locator('.news').waitFor();
  await p.open(); await p.page.locator('.total').waitFor();
  assert.equal(await isNew(p), true); assert.equal(await p.page.locator('.news').count(), 0);
  await p.close();
});

test('files that do not belong together are not kept: the old page stays, whole', async () => {
  const p = await controlled();
  p.change = newer; p.spoil = 'model.js'; assert.equal(await look(p), 'redundant');
  const [caches, css] = await text(p, 'app.css');
  assert.equal(caches, 1); assert.doesNotMatch(css, /of-the-newer-page/);
  assert.equal(await p.page.locator('.news').count(), 0);
  p.spoil = null; assert.equal(await look(p), 'installed'); await p.page.locator('.news').waitFor();
  await p.close();
});

test('a PC newer than the page: Update finds the newer page, or says that there is none yet', async () => {
  const p = await controlled();
  await relay.head({ v: 2, at: HEAD.at + 60 }); await tap(p, 'Refresh');
  await p.page.getByText('Time Tracker on the PC is newer than this page.').first().waitFor();
  await tap(p, 'Update'); await p.page.locator('dialog', { hasText: 'No newer page yet' }).waitFor(); await tap(p, 'Close');
  p.change = newer;
  await Promise.all([p.page.waitForEvent('load'), tap(p, 'Update')]);
  await p.page.locator('main[aria-busy=false]').waitFor();
  assert.match((await text(p, 'app.css'))[1], /of-the-newer-page/);
  await p.close();
});
