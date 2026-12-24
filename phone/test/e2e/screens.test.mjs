// History, Apps, Progress and the sheet: their numbers against the PC's own answers, and finding one's way.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { launch } from './browser.mjs';
import { FEED, HEAD, PC, phone, relayOf, stop } from './page-kit.mjs';

let browser, relay;
before(async () => { browser = await launch(); });
after(async () => { await browser.close(); await stop(); });
const plain = text => text.replace(/\u00a0/g, ' ');
/** A paired phone on a tab. */
const on = async (tab, options) => {
  relay = await relayOf(); await relay.send(FEED); if (options && options.first) await options.first(relay);
  const p = await (await phone(browser, { relay, ...options })).paired();
  if (tab) await to(p, tab);
  return p;
};
const to = async (p, tab) => { await p.page.locator('.nav').getByRole('button', { name: tab, exact: true }).click(); await title(p, tab); };
const title = (p, text) => p.page.locator('h1', { hasText: text }).waitFor();
const tap = (p, name) => p.page.locator('main').getByRole('button', { name, exact: true }).click();
const pick = async (p, name) => { await tap(p, name); await p.page.locator('[aria-pressed=true]', { hasText: name }).waitFor(); await p.page.locator('main[aria-busy=false]').waitFor(); };
const rows = p => p.page.locator('.rows .row').evaluateAll(all => all.map(r => ['.name', '.time', '.sub > span:first-child', '.change'].map(s => { const e = r.querySelector(s); return e ? e.textContent.replace(/\u00a0/g, ' ') : null; })));
const LABEL = { today: 'Today', 7: '7 days', 30: '30 days', all: 'All time' };
/** "Dec 18" is the PC's, "18 Dec" the phone's. */
const phoneDate = text => text.replace(/^([A-Z][a-z]{2}) (\d{1,2}) · /, '$2 $1 · ');

test('History says what the PC says: totals, averages, chips, tiles and bars of each period', async () => {
  const p = await on('History');
  for (const w of PC.periods.filter(x => x.key !== 'today')) {
    await pick(p, LABEL[w.key]);
    assert.deepEqual((await p.page.locator('.two b').allInnerTexts()).map(plain), [w.totalText, w.avgText], w.key);
    assert.deepEqual((await p.page.locator('.chip').allInnerTexts()).map(plain), w.chip ? [w.chip.text.replace(/^[▲▼] /, '')] : [], w.key);
    assert.deepEqual(await p.page.locator('.tile dd').evaluateAll(all => all.map(e => e.textContent.replace(/\u00a0/g, ' '))), w.tiles.filter(([l]) => /Busiest|Most/.test(l)).map(([, v]) => phoneDate(v)), w.key);
    const bars = await p.page.locator('.bars > span').evaluateAll(all => all.map(b => { const box = b.parentNode, pad = parseFloat(getComputedStyle(box).paddingTop); return b.getBoundingClientRect().height / (box.getBoundingClientRect().height - pad); }));
    const most = Math.max(...w.bars.map(b => b[1]));
    assert.equal(bars.length, w.bars.length);
    w.bars.forEach(([key, s], i) => assert.ok(Math.abs(bars[i] - Math.max(s ? .02 : 0, s / most)) < .03, `${w.key} ${key}: ${bars[i]} for ${s / most}`));
    assert.equal(await p.page.locator('.sr li').count(), w.bars.filter(b => b[1] > 0).length);
  }
  await p.close();
});

test('Apps says what the PC says: every row of every list and period', async () => {
  const p = await on('Apps');
  for (const w of PC.periods) {
    for (const [kind, list] of [['Apps', w.apps], ['Categories', w.cats], ['Sites', w.sites], ['Games', w.games]]) {
      await pick(p, kind); await pick(p, LABEL[w.key]);
      const got = await rows(p), what = `${kind}, ${w.key}`;
      assert.deepEqual(got.map(r => r.slice(0, 2)), list.map(a => [a.name + (a.ignored ? ' (not tracked)' : ''), a.text]), what);
      if (kind === 'Apps') assert.deepEqual(got.map(r => [r[2].split(' · ')[1], r[3]]), list.map(a => [a.share, a.change || '']), what);
      if (kind === 'Categories') assert.ok(got.every(r => /^\d+%$/.test(r[2])), what);
      if (kind === 'Sites' || kind === 'Games') assert.ok(got.every(r => r[2] === null && r[3] === null), what + ': name and time only');
    }
  }
  await p.close();
});

test('an app\'s page adds up to what the list says, in every period, and "back" leads to the same place in the list', async () => {
  const p = await on('Apps', { size: { width: 360, height: 640 } }), code = PC.periods[1].apps[0], last = PC.periods[1].apps[13];
  await p.page.locator('#a' + code.id).click(); await title(p, 'Code');
  assert.equal(await p.page.evaluate(() => document.activeElement.tagName), 'H1');
  for (const w of PC.periods) { await pick(p, LABEL[w.key]); assert.equal(plain(await p.page.locator('.total').innerText()), w.apps.find(a => a.id === code.id).text, w.key); assert.equal(await p.page.locator('.bars > span').count(), w.bars.length); }
  await p.page.getByRole('button', { name: 'Back', exact: true }).click(); await title(p, 'Apps');
  await p.page.locator('#a' + last.id).scrollIntoViewIfNeeded(); const y = await p.page.evaluate(() => scrollY); assert.ok(y > 100);
  await p.page.locator('#a' + last.id).click(); await title(p, 'Calculator'); assert.equal(await p.page.evaluate(() => scrollY), 0);
  await p.page.goBack(); await title(p, 'Apps'); await p.page.waitForFunction(id => document.activeElement.id === id, 'a' + last.id);
  assert.ok(Math.abs(await p.page.evaluate(() => scrollY) - y) < 2, 'as far down as before');
  assert.equal(await p.page.getByRole('button', { name: 'Back', exact: true }).count(), 0);
  await p.close();
});

test('a day opens from the list and from the calendar, and "back" leads to the same period', async () => {
  const p = await on('History');
  await pick(p, '30 days');
  await p.page.locator('#d2026-12-18').click(); await title(p, '18 Dec');
  assert.equal(plain(await p.page.locator('.total').innerText()), '8h 02m');
  await p.page.goBack(); await title(p, 'History'); await p.page.locator('[aria-pressed=true]', { hasText: '30 days' }).waitFor();
  await tap(p, 'The month before'); await p.page.getByRole('button', { name: 'Monday, 30 November: 7h 22m', exact: true }).click(); await title(p, '30 Nov');
  await p.page.goBack(); await title(p, 'History'); await p.page.locator('.month', { hasText: 'November' }).waitFor();
  await tap(p, 'The month after'); await p.page.getByRole('button', { name: /^Wednesday, 23 December/ }).click(); await title(p, 'Today');
  assert.equal(await p.page.locator('#day1').isDisabled(), true);
  await p.close();
});

test('the calendar goes from the first month to today\'s; days that cannot have anything are not buttons', async () => {
  const p = await on('History');
  assert.ok(await p.page.locator('#month1').isDisabled());
  assert.equal(await p.page.locator('.heat button').count(), 23);
  for (const name of ['November', 'October', 'September', 'August']) { await p.page.locator('#month-1').click(); await p.page.locator('.month', { hasText: name }).waitFor(); }
  assert.ok(await p.page.locator('#month-1').isDisabled());
  await p.page.locator('main[aria-busy=false]').waitFor(); assert.equal(await p.page.locator('.heat button').count(), 12, 'from the 20th');
  await p.page.getByRole('button', { name: 'Friday, 21 August: 8h 30m', exact: true }).waitFor();
  await p.close();
});

test('only the months a view needs are fetched, and each of them once', async () => {
  const p = await on(), months = () => p.asked.filter(a => /\/m-/.test(a)).map(a => a.slice(-7)).sort();
  assert.deepEqual(months(), ['2026-12']);
  await to(p, 'History'); assert.deepEqual(months(), ['2026-12']);
  await to(p, 'Progress'); assert.deepEqual(months(), ['2026-12']);
  await to(p, 'History'); await pick(p, '30 days'); assert.deepEqual(months(), ['2026-11', '2026-12']);
  await to(p, 'Apps'); await pick(p, 'All time'); assert.deepEqual(months(), ['2026-08', '2026-09', '2026-11', '2026-12']);
  await to(p, 'Today'); await to(p, 'History'); await pick(p, 'All time'); await p.pass(61); assert.equal(months().length, 4);
  await p.close();
});

test('a long list comes in parts, and "back" finds as much of it as there was', async () => {
  const p = await on('History');
  await pick(p, 'All time'); assert.equal(await p.page.locator('.rows .row').count(), 40);
  await tap(p, 'Show more days'); await p.page.locator('#d2026-08-20').waitFor();
  assert.equal(await p.page.locator('.rows .row').count(), 86); assert.equal(await p.page.getByRole('button', { name: 'Show more days' }).count(), 0);
  await p.page.locator('#d2026-08-20').click(); await title(p, '20 Aug'); await p.page.goBack(); await p.page.locator('#d2026-08-20').waitFor();
  await p.close();
});

test('the tab one is on leads to its beginning; "more apps" leads on today to Apps, on another day to that day\'s own', async () => {
  const p = await on('Apps');
  await p.page.locator('.rows button').first().click(); await title(p, 'Code'); await to(p, 'Apps');
  await to(p, 'Today'); await tap(p, '+1 more app'); await title(p, 'Apps');
  assert.equal(await p.page.locator('.chips [aria-pressed=true]').innerText(), 'Today'); assert.equal((await rows(p)).length, PC.periods[0].apps.length);
  await to(p, 'Today'); await p.page.locator('#day-1').click(); await title(p, 'Yesterday');
  assert.equal(await p.page.locator('.rows .row').count(), 5); await p.page.locator('.more').click(); await p.page.locator('.rows .row').nth(5).waitFor(); await title(p, 'Yesterday'); assert.equal(await p.page.locator('.more').count(), 0);
  await p.page.locator('#day-1').click(); await title(p, '21 Dec'); assert.equal(await p.page.locator('.rows .row').count(), 5);
  await p.close();
});

test('a page that is loaded again is where it was; a new pairing begins with today', async () => {
  const p = await on('History');
  await pick(p, '30 days'); await p.page.reload(); await title(p, 'History'); await p.page.locator('[aria-pressed=true]', { hasText: '30 days' }).waitFor();
  await p.page.evaluate(h => { location.hash = h; }, '#p=' + (await relay.code()).code); await p.page.getByRole('button', { name: 'Pair', exact: true }).click(); await title(p, 'Today');
  await p.close();
});

test('Progress: the feed\'s own words, medals with a picture where the page has one, and a clock that goes on', async () => {
  const p = await on('Progress'), { game } = HEAD;
  assert.deepEqual(await p.page.locator('.medals li').evaluateAll(all => all.map(e => e.querySelector('button').lastChild.previousSibling.textContent)), game.recent.map(b => b.name));
  assert.deepEqual(await p.page.locator('.medal').evaluateAll(all => all.map(e => e.querySelector('img') ? new URL(e.querySelector('img').src).pathname.split('/').pop() : e.textContent)), game.recent.map(b => b.art === 'levelup' ? 'levelup.svg' : b.name[0]));
  assert.deepEqual(await p.page.locator('.quests .what').allInnerTexts(), game.quests.map(q => (q.bonus ? 'Bonus ' : '') + q.text));
  assert.equal(plain(await p.page.locator('#left').innerText()), 'New quests in 11h 55m');
  await p.pass(120); await p.page.locator('#left', { hasText: '11h\u00a053m' }).waitFor();
  assert.ok(Math.abs(await p.page.locator('.level-ring').evaluate(e => parseFloat(e.style.getPropertyValue('--part'))) - 100 * (game.xp - game.levelStart) / (game.nextLevel - game.levelStart)) < .01);
  await p.page.locator('.medals button').first().click(); await p.page.locator('dialog', { hasText: 'Use your PC on December 21' }).waitFor(); await p.page.keyboard.press('Escape');
  await p.close();
});

test('unpairing asks, then leaves nothing on the phone and asks for nothing more', async () => {
  const p = await on('Progress'), sheet = async () => { await p.page.getByRole('button', { name: 'Phone and PC' }).click(); await p.page.getByRole('button', { name: 'Unpair this phone…' }).click(); };
  const kept = () => p.page.evaluate(async () => { const db = await new Promise(d => { const r = indexedDB.open('time-tracker-phone'); r.onsuccess = () => d(r.result); }); const n = await new Promise(d => { const r = db.transaction('feed').objectStore('feed').count(); r.onsuccess = () => d(r.result); }); db.close(); return n; });
  assert.ok(await kept() > 2);
  await sheet(); await p.page.getByRole('button', { name: 'Cancel' }).click(); await p.page.locator('dialog').waitFor({ state: 'detached' }); await title(p, 'Progress');
  await sheet(); await p.page.getByRole('button', { name: 'Unpair', exact: true }).click(); await p.page.locator('.steps').waitFor();
  assert.equal(await kept(), 0); const n = p.asked.length;
  await p.pass(61); await p.page.goBack(); await p.page.waitForTimeout(100); await p.open(); await p.page.locator('.steps').waitFor(); assert.equal(p.asked.length, n);
  await p.close();
});

test('the sample has all the screens, and nothing to unpair', async () => {
  const p = await phone(browser, { relay: null });
  await p.open(); await p.page.getByRole('button', { name: 'Look around with sample data' }).click(); await p.page.locator('.total').waitFor();
  await to(p, 'History'); await pick(p, 'All time'); assert.match(plain(await p.main()), /582h 53m/);
  await to(p, 'Apps'); await to(p, 'Progress'); assert.match(plain(await p.main()), /New quests in 11h 55m/);
  await p.page.getByRole('button', { name: 'Phone and PC' }).click(); const text = await p.page.locator('dialog').innerText();
  assert.match(text, /Sample data\s+a made-up PC/); assert.doesNotMatch(text, /Unpair|Paired|Last update/);
  await p.close();
});

test('every screen can be tapped, and read at twice the text size', async () => {
  const p = await on(null, { size: { width: 360, height: 740 } });
  /** `least`: how wide a day of the calendar must be; seven of them side by side cannot be 44 px with twice the text. */
  const small = (least = 43.9) => p.page.evaluate(least => [...document.querySelectorAll('button:not([hidden])')].filter(b => { const r = b.getBoundingClientRect(); return r.height < 43.9 || r.width < (b.closest('.heat') ? least : 43.9) || !(b.getAttribute('aria-label') || b.textContent).trim(); }).map(b => b.outerHTML.slice(0, 90)), least);
  const out = () => p.page.evaluate(() => [document.documentElement.scrollWidth <= innerWidth, [...document.querySelectorAll('main *, .bar *')].filter(e => !e.closest('.sr, svg, .rows, .axis, .chips, .medal') && e.getBoundingClientRect().right > innerWidth + 1).map(e => e.className + ' ' + e.textContent.slice(0, 40))]);
  const size = percent => p.page.evaluate(x => { document.documentElement.style.fontSize = x; }, percent);
  for (const tab of ['History', 'Apps', 'Progress']) {
    await size('100%'); await to(p, tab); await p.page.locator('main[aria-busy=false]').waitFor();
    assert.deepEqual(await small(), [], tab); assert.deepEqual(await out(), [true, []], tab);
    await size('200%'); assert.deepEqual(await out(), [true, []], tab + ', 200%'); assert.deepEqual(await small(40), [], tab + ', 200%');
  }
  await p.close();
});
