// Using the page: pairing, days, refreshing, the look, and names that try to be markup.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { APP, launch } from './browser.mjs';
import { FEED, HEAD, NOW, PC, phone, relayOf, stop } from './page-kit.mjs';
import { back } from './states.mjs';
import { b64url, hashOf } from '../../../site/app/crypto.js';

let browser, relay;
before(async () => { browser = await launch(); });
after(async () => { await browser.close(); await stop(); });
const plain = text => text.replace(/\u00a0/g, ' ');
const texts = async list => (await list.allInnerTexts()).map(t => plain(t).replace(/\s*\n\s*/g, ' '));
const button = (p, name) => p.page.getByRole('button', { name, exact: true });
/** A relay with the fixtures' feed on it, and a phone. */
const both = async options => { relay = await relayOf(); await relay.send(FEED); return phone(browser, { relay, ...options }); };
/** Another PC: its key and its token. */
const OTHER = { key: b64url(new Uint8Array(32).fill(9)), token: b64url(new Uint8Array(32).fill(8)) };
const heads = p => p.asked.filter(a => /GET .*\/head/.test(a)).length;
const until = async (what, wanted) => { for (let i = 0; i < 100; i++) { if (await wanted()) return; await new Promise(r => setTimeout(r, 20)); } assert.fail('never: ' + what); };

test('today says what the PC says, number for number', async () => {
  const p = await (await both()).paired(), today = PC.periods.find(x => x.key === 'today'), in_ = s => p.page.locator(s);
  assert.equal(await in_('.total').innerText(), PC.glance.total);
  assert.deepEqual(await texts(in_('.chip')), [today.chip.text.replace(/^[▲▼] /, '')]);
  assert.ok(await in_('.chip').evaluate((e, tone) => e.classList.contains('bad') === tone < 0 && e.classList.contains('good') === tone > 0, today.chip.tone));
  assert.deepEqual(await texts(in_('.legend li')), today.cats.map(c => c.name + ' ' + c.text));
  assert.equal(await in_('.split i').count(), today.cats.length);
  assert.deepEqual(await in_('.tile').evaluateAll(all => all.map(t => [...t.children].map(x => x.textContent.replace(/\u00a0/g, ' ')))), PC.dayTiles.find(d => d.d === HEAD.today).tiles);
  assert.deepEqual(await in_('.rows li').evaluateAll(all => all.map(r => [r.querySelector('.name').textContent, r.querySelector('.time').textContent])), PC.glance.top.map(a => [a.name, a.text]));
  assert.equal(await in_('.more').innerText(), PC.glance.more);
  assert.deepEqual(await texts(in_('.limit b')), PC.limits.map(l => l.text));
  assert.deepEqual(await in_('.quests li').evaluateAll(all => all.map(q => q.querySelector('.how').textContent.replace(/\u00a0/g, ' '))), HEAD.game.quests.map(q => q.progress));
  // the bars: 24 of them, as high as their hours, and the same as text
  const bars = await in_('.bars > span').evaluateAll(all => all.map(b => b.getBoundingClientRect().height / b.parentNode.getBoundingClientRect().height));
  today.bars.forEach(([, s], i) => assert.ok(s ? Math.abs(bars[i] - Math.max(.06, s / 3600)) < .02 : bars[i] < .05, `bar ${i}: ${bars[i]} for ${s}`));
  assert.equal(await in_('.sr li').count(), today.bars.filter(b => b[1] > 0).length);
  await p.close();
});

test('the code leaves the address, and the same link pairs or asks no second time', async () => {
  const p = await both(), { link } = await relay.code();
  await p.open(link); await p.page.locator('.total').waitFor();
  assert.equal(p.page.url(), APP);
  await p.page.goBack(); await p.page.goForward(); await p.page.locator('.total').waitFor();
  assert.equal(p.page.url(), APP);
  await p.open(link); await p.page.locator('.total').waitFor(); await p.page.waitForTimeout(150);
  assert.equal(await p.page.locator('dialog').count(), 0);
  assert.equal(p.asked.filter(a => a.startsWith('POST')).length, 1, 'one code, used once');
  await p.close();
});

test('a code that is refused is told of once; the next start is a first start again', async () => {
  const p = await both({ expect: [404] }), { link } = await relay.code();
  relay.now += 700;
  await p.open(link); await p.page.locator('[role=alert]').waitFor();
  await p.open(link); await p.page.locator('.steps').waitFor(); await p.page.waitForTimeout(150);
  assert.equal(await p.page.locator('[role=alert]').count(), 0);
  await p.close();
});

test('a code met while the relay cannot be reached is as good as before: by Try again, and by its link', async () => {
  for (const next of [(p, link) => button(p, 'Try again').click(), (p, link) => p.open(link)]) {
    const p = await both(), { link } = await relay.code();
    p.wasCut = true; p.cut = 'connectionrefused';
    await p.open(link); await p.page.locator('[role=alert]').waitFor();
    p.cut = null; await next(p, link);
    await p.page.locator('.total').waitFor();
    await p.close();
  }
});

test('a pasted link pairs, and so do its last 22 characters', async () => {
  for (const what of ['link', 'code']) {
    const p = await both(), made = await relay.code();
    await p.open(); await button(p, 'Paste a code instead').click();
    await p.page.getByLabel('Code or link').fill('  ' + made[what] + ' '); await p.page.keyboard.press('Enter');
    await p.page.locator('.total').waitFor(); assert.equal(await p.page.locator('dialog').count(), 0);
    await p.close();
  }
});

test('another code while paired: No leaves it unused, Pair takes the other PC', async () => {
  const p = await (await both()).paired();
  await relay.send({ ...FEED, head: JSON.stringify({ ...HEAD, state: 'idle' }) }, OTHER.key, OTHER.token);
  await p.open((await relay.code(OTHER.key)).link); await button(p, 'No').click();
  assert.equal(p.asked.filter(a => a.startsWith('POST')).length, 1); assert.match(await p.line(), /^Tracking/);
  await p.open((await relay.code(OTHER.key)).link); await button(p, 'Pair').click();
  await p.page.locator('.fresh', { hasText: 'you\'re away' }).waitFor();
  assert.equal(p.asked.filter(a => a.startsWith('POST')).length, 2);
  await p.close();
});

test('a PC that no longer shares: a new code pairs without a question', async () => {
  const p = await (await both({ expect: [410] })).paired();
  await relay.drop(); await button(p, 'Refresh').click(); await p.page.getByText('Pair again?').waitFor();
  await relay.send(FEED, OTHER.key, OTHER.token);
  await p.open((await relay.code(OTHER.key)).link); await p.page.locator('.fresh', { hasText: 'Tracking' }).waitFor();
  assert.equal(await p.page.getByText('Pair again?').count(), 0);
  await p.close();
});

test('it asks for news by itself: every minute while it can be seen, and at once when it comes back', async () => {
  const p = await (await both()).paired(), see = state => p.page.evaluate(s => { Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => s }); document.dispatchEvent(new Event('visibilitychange')); }, state);
  let n = heads(p);
  await p.pass(61); await until('the minute\'s question', () => heads(p) === n + 1);
  await see('hidden'); await p.pass(61); await p.pass(61); await p.page.waitForTimeout(100); assert.equal(heads(p), n + 1, 'hidden');
  await see('visible'); await until('back in front', () => heads(p) > n + 1);
  await p.close();
});

test('news changes the numbers in place; no news changes nothing on the page', async () => {
  const p = await (await both()).paired(), mark = () => p.page.evaluate(() => { document.querySelector('.total').id = 'mark'; scrollTo(0, 300); });
  await mark(); await button(p, 'Refresh').click(); await p.page.locator('[aria-label=Refresh][aria-busy=false]').waitFor(); await p.pass(61);
  assert.deepEqual(await p.page.evaluate(() => [!!document.getElementById('mark'), scrollY]), [true, 300]);
  await relay.head({ at: HEAD.at + 60, state: 'idle', limits: [] }); await p.pass(61);
  await p.page.locator('.fresh', { hasText: 'you\'re away' }).waitFor();
  await until('the limits are gone', async () => await p.page.locator('.limits').count() === 0);
  assert.equal(await p.page.evaluate(() => scrollY), 300);
  await p.close();
});

test('a pull down from the top asks, a small one does not', async () => {
  const p = await (await both()).paired(), touch = await p.context.newCDPSession(p.page), n = heads(p);
  const pull = async (from, to) => {
    await touch.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: 180, y: from }] });
    for (let i = 1; i <= 6; i++) await touch.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: 180, y: from + (to - from) * i / 6 }] });
    await touch.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  };
  await pull(200, 260); await p.page.waitForTimeout(120); assert.equal(heads(p), n);
  await pull(200, 520); await until('the question', () => heads(p) === n + 1);
  await p.page.evaluate(() => scrollTo(0, 400)); await pull(200, 520); await p.page.waitForTimeout(120); assert.equal(heads(p), n + 1, 'not from further down');
  await p.close();
});

test('the days: from the first one to today, and back by the tab', async () => {
  relay = await relayOf(); await relay.send(FEED); await relay.head({ first: '2026-12-21' });
  const p = await (await phone(browser, { relay })).paired();
  assert.ok(await p.page.locator('#day1').isDisabled());
  await back(p, 2);
  assert.equal(await p.page.locator('h1').innerText(), '21 Dec'); assert.ok(await p.page.locator('#day-1').isDisabled());
  assert.equal(await p.page.evaluate(() => document.activeElement.tagName), 'H1', 'the arrow went dead: the focus is on the title');
  await p.page.locator('#day1').click(); await p.page.locator('h1', { hasText: 'Yesterday' }).waitFor();
  assert.equal(await p.page.evaluate(() => document.activeElement.id), 'day1');
  await button(p, 'Today').click(); await p.page.locator('h1', { hasText: 'Today' }).waitFor(); assert.ok(await p.page.locator('#day1').isDisabled());
  await p.close();
});

test('when the PC\'s day turns, the page goes along', async () => {
  const p = await (await both()).paired();
  await back(p, 1); await p.page.locator('#day1').click(); await p.page.locator('h1', { hasText: 'Today' }).waitFor();      // today by the arrow is today too
  relay.now += 43200; await p.page.clock.fastForward(43200 * 1000);
  await relay.head({ at: HEAD.at + 43200, today: '2026-12-24', day: { d: '2026-12-24', r: [], on: 0 } });
  await button(p, 'Refresh').click();
  await p.page.getByText('Thursday, 24 December').waitFor(); assert.match(await p.main(), /Nothing recorded yet today\./); assert.equal(await p.page.locator('h1').innerText(), 'Today');
  await p.close();
});

test('names are text, whatever they say', async () => {
  const bad = '<img src=x onerror=alert(1)>', worse = '</script><script>alert(2)</script>{{7*7}}\u202e', names = JSON.parse(FEED.names), head = JSON.parse(FEED.head);
  const app = Object.values(names.apps)[0];
  for (const a of Object.values(names.apps)) { if (Array.isArray(a)) a[0] = bad; else a.name = bad; }
  assert.ok(app);
  const list = JSON.stringify(names);
  Object.assign(head, { at: HEAD.at + 60, names: await hashOf(new TextEncoder().encode(list)) });
  head.now = Object.assign(head.now && typeof head.now === 'object' ? head.now : {}, {}); if (typeof HEAD.now === 'number') head.now = HEAD.now;
  head.limits = head.limits.map(l => ({ ...l, name: worse })); head.game.quests = head.game.quests.map(q => ({ ...q, text: bad, progress: worse }));
  relay = await relayOf(); await relay.send({ ...FEED, names: list, head: JSON.stringify(head) });
  const p = await (await phone(browser, { relay })).paired(), text = await p.page.locator('body').innerText();
  assert.ok(text.split(bad).length > 6 && text.includes('</script><script>alert(2)</script>{{7*7}}'), text);
  assert.equal(await p.page.locator('img, #page script, iframe').count(), 0);
  assert.ok(await p.page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await p.close();
});

test('the look is the system\'s until one is chosen, and the choice stays', async () => {
  const p = await (await both({ look: 'light' })).paired(), look = () => p.page.evaluate(() => [document.documentElement.dataset.theme, document.querySelector('meta[name=theme-color]').content, getComputedStyle(document.body).backgroundColor]);
  const LIGHT = ['light', '#f8fafd', 'rgb(248, 250, 253)'], DARK = ['dark', '#131314', 'rgb(19, 19, 20)'];
  assert.deepEqual(await look(), LIGHT);
  await p.page.emulateMedia({ colorScheme: 'dark' }); await until('dark', async () => (await look())[0] === 'dark'); assert.deepEqual(await look(), DARK);
  await button(p, 'Phone and PC').click(); await button(p, 'Light').click(); assert.deepEqual(await look(), LIGHT);
  assert.equal(await button(p, 'Light').getAttribute('aria-pressed'), 'true'); await p.page.keyboard.press('Escape'); await until('the sheet is gone', async () => await p.page.locator('dialog').count() === 0);
  await p.open(); await p.page.locator('.total').waitFor(); assert.deepEqual(await look(), LIGHT);
  await button(p, 'Phone and PC').click(); await button(p, 'System').click(); assert.deepEqual(await look(), DARK);
  await p.close();
});

test('the sample asks the relay for nothing, and leads back', async () => {
  const p = await both();
  await p.open(); await button(p, 'Look around with sample data').click(); await p.page.locator('.total').waitFor();
  await button(p, 'Refresh').click(); await p.pass(61); await back(p, 1);
  assert.deepEqual(p.asked, []); assert.doesNotMatch(await p.line(), /ago|since|just now/);
  await button(p, 'Pair this phone').click(); await p.page.locator('.steps').waitFor();
  await p.close();
});

test('everything can be tapped, read and enlarged', async () => {
  const p = await (await both({ size: { width: 320, height: 640 } })).paired();
  const small = () => p.page.evaluate(() => [...document.querySelectorAll('button:not([hidden])')].filter(b => { const r = b.getBoundingClientRect(); return r.height < 44 || r.width < 44 || !(b.getAttribute('aria-label') || b.textContent).trim(); }).map(b => b.outerHTML.slice(0, 80)));
  assert.deepEqual(await small(), []);
  // twice the text size: nothing sticks out at the side, nothing is cut off
  await p.page.addStyleTag({ url: 'app.css' }).catch(() => {}); await p.page.evaluate(() => { document.documentElement.style.fontSize = '200%'; });
  assert.deepEqual(await p.page.evaluate(() => [document.documentElement.scrollWidth <= innerWidth, [...document.querySelectorAll('.card *, .tile *, .bar *')].filter(e => !e.closest('.sr, svg, .rows, .axis') && !e.matches('.sr') && e.getBoundingClientRect().right > innerWidth + 1).map(e => e.className + ' ' + e.textContent.slice(0, 40))]), [true, []]);
  assert.deepEqual(await small(), []);
  await p.close();
});

test('nothing moves for those who asked for that', async () => {
  const p = await (await both({ reducedMotion: 'reduce' })).paired();
  assert.deepEqual(await p.page.evaluate(() => { document.querySelector('[aria-label=Refresh]').classList.add('busy'); return [getComputedStyle(document.querySelector('.busy svg')).animationName, getComputedStyle(document.querySelector('.pull')).transitionDuration]; }), ['none', '0s']);
  await p.close();
});

test('inside another page there is nothing to see', async () => {
  const p = await both();
  await p.context.route(APP + 'outer', r => r.fulfill({ contentType: 'text/html', body: '<iframe src="./"></iframe>' }));
  await p.page.goto(APP + 'outer');
  const inner = p.page.frames()[1]; await inner.waitForFunction(() => document.body && !document.body.textContent.trim());
  await p.page.waitForTimeout(150); assert.equal(await inner.evaluate(() => document.body.textContent.trim()), ''); assert.deepEqual(p.asked, []);
  await p.close();
});

test('without scripts the page says so', async () => {
  const p = await both({ javaScriptEnabled: false });
  await p.page.goto(APP); assert.equal(await p.page.locator('.late').isVisible(), false);
  await p.page.locator('.late').waitFor({ state: 'visible' }); assert.match(await p.page.locator('.late').innerText(), /needs a newer browser/);
  await p.close();
});
