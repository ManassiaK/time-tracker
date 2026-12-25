// Putting the page on a Home Screen: Android's own offer, and on an iPhone, where the app has a storage of its own, the
// hand-over from the Safari tab. Two browser contexts are the two storages; what a real iPhone does is for a real iPhone.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { APP, launch } from './browser.mjs';
import { FEED, phone, relayOf, stop } from './page-kit.mjs';
import { isCode } from '../../../site/app/feed.js';
import { KEY } from '../../tools/fakepc.mjs';

let browser, relay;
before(async () => { browser = await launch(); });
after(async () => { await browser.close(); await stop(); });
const button = (p, name) => p.page.getByRole('button', { name, exact: true }), tap = (p, name) => button(p, name).click();
const posts = p => p.asked.filter(a => a.startsWith('POST')).length;
const says = (p, text) => p.page.getByText(text).first().waitFor();
const start = async () => { relay = await relayOf(); await relay.send(FEED); };
const safari = async options => (await phone(browser, { relay, standalone: false, ...options })).paired();
const app = options => phone(browser, { relay, standalone: true, ...options });
/** All that the page has stored, as text; keys show as {}. */
const stored = p => p.page.evaluate(async () => {
  const db = await new Promise((done, failed) => { const r = indexedDB.open('time-tracker-phone', 1); r.onsuccess = () => done(r.result); r.onerror = failed; });
  const all = await new Promise(done => { const r = db.transaction('feed').objectStore('feed').getAll(); r.onsuccess = () => done(r.result); });
  db.close();
  return JSON.stringify(all.map(x => ({ ...x, body: undefined }))) + JSON.stringify({ ...localStorage }) + document.cookie;
});
/** Copy code, until the relay has it. Gives the code. */
const copy = async p => { await tap(p, 'Copy code'); await says(p, 'Copied. It works once, for ten minutes.'); return p.board; };

test('from Safari to the Home Screen app by Copy code and Paste; then Safari forgets', async () => {
  await start();
  const p = await safari();
  await says(p, 'Put it on your Home Screen'); assert.equal(await button(p, 'Forget the key here').count(), 0);
  const code = await copy(p);
  assert.ok(isCode(code)); assert.notEqual(code, KEY);
  const a = await app(); a.board = code;
  await a.open(); await says(a, 'It opens in Safari'); await tap(a, 'Paste');
  await a.page.locator('.total').waitFor();
  assert.equal(await a.page.locator('.hand').count(), 0); assert.ok(!(await stored(a)).includes(KEY));
  await tap(a, 'Phone and PC'); await tap(a, 'Unpair this phone…'); await says(a, 'Safari may still hold this pairing. Open the page in Safari and choose Forget the key here.'); await tap(a, 'Cancel');
  assert.ok((await stored(p)).includes(KEY), 'until it is told to forget, or its time is over');
  await tap(p, 'Forget the key here'); await tap(p, 'Forget'); await says(p, 'Safari has forgotten the key.');
  assert.deepEqual([p.page.url(), (await stored(p)).startsWith('[]')], [APP, true]);
  await a.close(); await p.close();
});

test('an app that starts at the tab\'s address pairs by itself, once; the tab never takes its own code', async () => {
  await start();
  const p = await safari(), first = await copy(p); assert.equal(p.page.url(), APP + '#p=' + first);
  const code = await copy(p), link = APP + '#p=' + code, n = posts(p); assert.notEqual(first, code); assert.equal(p.page.url(), link);
  for (const own of [link, APP + '#p=' + first]) { await p.open(own); await p.page.locator('.total').waitFor(); await p.page.waitForTimeout(150); assert.equal(await p.page.locator('dialog').count(), 0); assert.equal(p.page.url(), APP); }
  assert.equal(posts(p), n);
  const a = await app();
  for (let i = 0; i < 2; i++) { await a.open(link); await a.page.locator('.total').waitFor(); }
  await a.page.waitForTimeout(150);
  assert.deepEqual([posts(a), a.page.url(), await a.page.locator('dialog').count()], [1, APP, 0]);
  await a.close(); await p.close();
});

test('an app whose address holds a dead code: refused once, then quiet, also after a paste', async () => {
  await start();
  const p = await safari(), dead = APP + '#p=' + await copy(p);
  relay.now += 700;
  const a = await app({ expect: [404] });
  await a.open(dead); await says(a, 'This code has run out.');
  await a.open(dead); await says(a, 'It opens in Safari'); assert.equal(await a.page.locator('[role=alert]').count(), 0);
  a.board = await copy(p); await tap(a, 'Paste'); await a.page.locator('.total').waitFor();
  const n = posts(a);
  await a.open(dead); await a.page.locator('.total').waitFor(); await a.page.waitForTimeout(150);
  assert.deepEqual([posts(a), await a.page.locator('dialog').count()], [n, 0]);
  await a.close(); await p.close();
});

test('a code pasted before the address was ever met: the address stays quiet after it', async () => {
  await start();
  const p = await safari(), link = APP + '#p=' + await copy(p), a = await app();
  a.wasCut = true; a.cut = 'connectionrefused'; await a.open(link); await says(a, 'Can\'t reach the relay.');
  a.cut = null; a.board = await copy(p); await tap(a, 'Paste'); await a.page.locator('.total').waitFor();
  await a.open(link); await a.page.locator('.total').waitFor(); await a.page.waitForTimeout(150);
  assert.equal(await a.page.locator('dialog').count(), 0);
  await a.close(); await p.close();
});

test('the key itself goes eleven minutes after Copy code; the pairing stays, and the PC has to show a new code', async () => {
  await start();
  const p = await safari(); await copy(p);
  await p.pass(9 * 60); await tap(p, 'Refresh'); await p.page.locator('[aria-label=Refresh][aria-busy=false]').waitFor(); assert.ok((await stored(p)).includes(KEY));
  await p.pass(2 * 60); await says(p, 'Choose Show code on the PC');
  assert.ok(!(await stored(p)).includes(KEY)); assert.equal(await button(p, 'Copy code').count(), 0);
  assert.equal(await p.page.locator('.total').count(), 1); await tap(p, 'Refresh'); assert.match(await p.line(), /^(Tracking|No update)/);
  await p.open((await relay.code()).link); await tap(p, 'Pair'); await button(p, 'Copy code').waitFor(); assert.ok((await stored(p)).includes(KEY));
  await p.close();
});

test('and 24 hours after pairing without a tap, at the next start', async () => {
  await start();
  const p = await safari();
  assert.ok((await stored(p)).includes(KEY));
  relay.now += 24 * 3600; await p.page.clock.setSystemTime((relay.now + 1) * 1000);
  await p.open(); await says(p, 'Choose Show code on the PC'); assert.ok(!(await stored(p)).includes(KEY)); assert.equal(await p.page.locator('.total').count(), 1);
  await p.close();
});

test('Stay in Safari ends it at once, for good', async () => {
  await start();
  const p = await safari(); await copy(p);
  await tap(p, 'Stay in Safari'); await p.page.locator('.hand').waitFor({ state: 'detached' });
  assert.ok(!(await stored(p)).includes(KEY)); assert.equal(p.page.url(), APP);
  await p.open(); await p.page.locator('.total').waitFor(); assert.equal(await p.page.locator('.hand').count(), 0);
  await tap(p, 'Phone and PC'); await says(p, 'To have it on your Home Screen: choose Show code on the PC');
  await p.close();
});

test('a code that could not be stored or copied says so', async () => {
  await start();
  const p = await safari();
  p.wasCut = true; p.cut = 'connectionrefused'; await tap(p, 'Copy code'); await says(p, 'Can\'t reach the relay. That code will not work');
  p.cut = null; p.board = null; await tap(p, 'Copy code'); await says(p, 'Mark and copy it yourself: ');
  const shown = (await p.page.locator('.hint').innerText()).split(': ')[1], a = await app();
  a.board = null; await a.open(); await tap(a, 'Paste');                       // it may not read the clipboard: by hand then
  await a.page.getByLabel('Code or link').fill(shown); await tap(a, 'Pair'); await a.page.locator('.total').waitFor();
  await a.close(); await p.close();
});

test('phones cut off by the PC: the app pairs again by Paste', async () => {
  await start();
  const p = await safari(), a = await app({ expect: [410] }); a.board = await copy(p);
  await a.open(); await tap(a, 'Paste'); await a.page.locator('.total').waitFor();
  const other = { key: Buffer.alloc(32, 9).toString('base64url'), token: Buffer.alloc(32, 8).toString('base64url') };
  await relay.drop(); await relay.send(FEED, other.key, other.token);
  await tap(a, 'Refresh'); await says(a, 'tap Copy code there, then Paste here');
  await p.open((await relay.code(other.key)).link); await tap(p, 'Pair'); await button(p, 'Copy code').waitFor();
  a.board = await copy(p); await tap(a, 'Paste'); await a.page.locator('.fresh', { hasText: 'Tracking' }).waitFor();
  assert.equal(await a.page.locator('.trouble, dialog').count(), 0);
  await a.close(); await p.close();
});

test('an iPhone gets the manifest without a start address, any other phone the full one', async () => {
  await start();
  for (const [standalone, wanted] of [[false, 'manifest-ios.webmanifest'], [true, 'manifest-ios.webmanifest'], [undefined, 'manifest.webmanifest']]) {
    const p = await phone(browser, { relay, standalone }); await p.open(); await p.page.locator('.steps').waitFor();
    assert.equal(await p.page.locator('link[rel=manifest]').getAttribute('href'), wanted); await p.close();
  }
});

test('Android: Install where the browser offers it, else a hint in the sheet; no key is kept', async () => {
  await start();
  const p = await (await phone(browser, { relay })).paired();
  assert.equal(await p.page.locator('.hand').count(), 0); assert.ok(!(await stored(p)).includes(KEY));
  await tap(p, 'Phone and PC'); await says(p, 'choose Add to Home screen in your browser\'s menu'); await tap(p, 'Dark'); await p.page.keyboard.press('Escape');
  await p.page.evaluate(() => { const e = new Event('beforeinstallprompt', { cancelable: true }); window.prompts = 0; e.prompt = () => { window.prompts++; }; e.userChoice = Promise.resolve({ outcome: 'accepted' }); dispatchEvent(e); window.held = e.defaultPrevented; });
  await tap(p, 'Install'); await button(p, 'Install').waitFor({ state: 'detached' });
  assert.deepEqual(await p.page.evaluate(() => [window.prompts, window.held]), [1, true]);
  await p.close();
});
