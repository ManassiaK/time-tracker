// The icons of apps and websites: where they are shown, what has a letter instead, and that nothing waits for them.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { iconBlobs, folder, stamped } from '../../tools/fakepc.mjs';
import { APP, launch } from './browser.mjs';
import { FEED, HEAD, PICTURED, phone, relayOf, stop } from './page-kit.mjs';

const ICONS = iconBlobs(folder('fixtures')), NAMES = JSON.parse(FEED.names).apps, shelves = Object.values(ICONS).map(JSON.parse);
/** What has an icon in the fixtures, by the name the page shows: its plate. */
const PLATES = new Map(shelves.flatMap(s => [...Object.entries(s.apps).map(([id, [plate]]) => [NAMES[id][0], plate]), ...Object.entries(s.sites).map(([name, [plate]]) => [name, plate])]));

let browser, relay;
before(async () => { browser = await launch(); });
after(async () => { await browser.close(); await stop(); });
const paired = async (blobs = PICTURED, options) => { relay = await relayOf(); await relay.send(blobs); return (await phone(browser, { relay, ...options })).paired(); };
const tap = (p, name) => p.page.getByRole('button', { name, exact: true }).click();
const icons = p => p.asked.filter(a => a.includes('/i-'));
const faces = p => p.page.locator('.face canvas').first().waitFor();
/** Each row: its name, its letter or none, and of an icon the plate and the colour in the middle. */
const rows = p => p.page.evaluate(() => [...document.querySelectorAll('.rows .row')].map(r => {   // all in one go: the page may be drawn again any time
  const face = r.querySelector('.face'), letter = r.querySelector('.letter'), canvas = face && face.querySelector('canvas');
  return { name: r.querySelector('.name').textContent.replace(' (not tracked)', ''), letter: letter && letter.textContent, plate: face ? (face.classList.contains('on-pale') ? 1 : face.classList.contains('on-dark') ? 2 : 0) : null,
    middle: canvas && [...canvas.getContext('2d').getImageData(canvas.width / 2, 8, 1, 1).data], wide: canvas && canvas.getBoundingClientRect().width, back: face && getComputedStyle(face).backgroundColor };
}));
/** Every row has the icon it should have, or its letter. Gives how many of each. */
const check = async p => {
  const all = await rows(p); let some = 0;
  for (const r of all) {
    const plate = PLATES.get(r.name);
    if (plate === undefined) { assert.deepEqual([r.letter, r.plate], [Array.from(r.name)[0].toUpperCase(), null], r.name); continue; }
    some++;
    assert.deepEqual([r.letter, r.plate, r.middle[3]], [null, plate, 255], r.name);
  }
  return [some, all.length - some];
};

test('today, a day, apps, sites and games: an icon where there is one, else the letter', async () => {
  const p = await paired(); await faces(p);
  assert.ok((await check(p))[0] >= 3);
  await p.page.locator('#day-1').click(); await p.page.locator('.day', { hasText: 'Tuesday, 22 December' }).waitFor();
  assert.ok((await check(p))[0] >= 3, 'a day before');
  await tap(p, 'Apps'); await p.page.locator('h1', { hasText: 'Apps' }).waitFor();
  const [with_, without] = await check(p); assert.ok(with_ >= 6 && without >= 2, `${with_} with an icon, ${without} without`);
  await tap(p, 'Sites'); await tap(p, '30 days'); await p.page.locator('.rows .name', { hasText: 'Wikipedia' }).waitFor();
  const [sites, letters] = await check(p); assert.ok(sites === 3 && letters >= 1, `${sites} sites with an icon`);
  await tap(p, 'Games'); await p.page.locator('.rows .name', { hasText: 'Star Miner' }).waitFor(); assert.deepEqual(await check(p), [2, 1]);
  await tap(p, 'Categories'); await p.page.locator('.rows .name', { hasText: 'Deep work' }).waitFor(); assert.equal(await p.page.locator('.face').count(), 0);
  await p.page.locator('#what-apps').click(); await faces(p); await p.page.locator('.rows button').first().click(); await p.page.locator('.whose .face canvas').waitFor();
  assert.equal(await p.page.locator('img').count(), 0, 'no image, so no address the policy would have to allow');
  await p.close();
});

test('a dark icon has a pale plate in the dark look only, a pale one a dark plate in the light look only', async () => {
  for (const look of ['dark', 'light']) {
    const p = await paired(PICTURED, { look }); await tap(p, 'Apps'); await faces(p); await tap(p, 'All time'); await p.page.locator('main[aria-busy=false]').waitFor();
    const all = await rows(p); await tap(p, 'Sites'); await p.page.locator('.rows .name', { hasText: 'GitHub' }).waitFor(); all.push(...await rows(p));
    const has = plate => new Set(all.filter(r => r.plate === plate).map(r => r.back + ' ' + Math.round(r.wide)));
    const none = 'rgba(0, 0, 0, 0) 32';
    assert.deepEqual([[...has(0)], [...has(1)], [...has(2)]], look === 'dark' ? [[none], ['rgb(236, 236, 240) 24'], [none]] : [[none], [none], ['rgb(56, 56, 62) 24']], look);
    await p.close();
  }
});

test('the numbers do not wait for the icons', async () => {
  relay = await relayOf(); await relay.send(PICTURED);
  const { call } = relay; let release; const held = new Promise(done => { release = done; });
  relay.call = async (method, path, options) => { if (path.includes('/i-')) await held; return call(method, path, options); };
  const p = await (await phone(browser, { relay })).paired();
  assert.match(await p.page.locator('.total').innerText(), /^2h\s40m$/); assert.ok(await p.page.locator('.letter').count() >= 3); assert.equal(await p.page.locator('.face').count(), 0);
  await tap(p, 'Apps'); await p.page.locator('h1', { hasText: 'Apps' }).waitFor(); assert.equal(await p.page.locator('.face').count(), 0);
  release(); await faces(p); await check(p);
  await p.close();
});

test('each blob is fetched once; opened again without a connection they are there; a new one comes alone', async () => {
  const p = await paired(); await faces(p);
  const n = Object.keys(ICONS).length;
  assert.deepEqual(icons(p).sort(), Object.keys(ICONS).map(k => 'GET /v1/f/ID/' + k).sort());
  await relay.head({ at: HEAD.at + 60, icons: JSON.parse(PICTURED.head).icons }); await tap(p, 'Refresh'); await p.page.locator('[aria-label=Refresh][aria-busy=false]').waitFor();
  await check(p); assert.equal(icons(p).length, n, 'the same ones are not asked for again');
  p.wasCut = true; p.cut = 'connectionrefused'; await p.open(); await faces(p); await check(p); assert.equal(icons(p).length, n);
  p.cut = null;
  const [name] = Object.keys(ICONS).filter(k => Object.keys(JSON.parse(ICONS[k]).apps).length === 1), only = JSON.parse(ICONS[name]), [id] = Object.keys(only.apps);
  only.apps[id][0] = 1; const next = await stamped({ ...PICTURED, [name]: JSON.stringify(only) });
  await relay.send({ [name]: next[name], head: JSON.stringify({ ...JSON.parse(next.head), at: HEAD.at + 120 }) });
  await tap(p, 'Refresh'); await tap(p, 'Apps'); await tap(p, 'All time'); await p.page.locator('.rows .row', { hasText: NAMES[id][0] }).locator('.on-pale').waitFor();
  assert.deepEqual(icons(p).slice(n), ['GET /v1/f/ID/' + name]);
  await p.close();
});

test('an icon that is no picture, and a blob that says nothing, leave the letters', async () => {
  const [a, b, ...others] = Object.keys(ICONS), bad = JSON.parse(ICONS[a]); for (const id of Object.keys(bad.apps)) bad.apps[id] = [0, 'bm8gcGljdHVyZQ']; bad.apps.x = 7; bad.apps.y = [0, '<img src=x>'];
  const p = await paired(await stamped({ ...PICTURED, [a]: JSON.stringify(bad), [b]: '{"v":1}' })); await faces(p);
  await tap(p, 'Apps'); await tap(p, 'All time'); await p.page.locator('main[aria-busy=false]').waitFor();
  const lost = [a, b].flatMap(k => Object.keys(JSON.parse(ICONS[k]).apps)).map(id => NAMES[id][0]), all = await rows(p);
  for (const name of lost) assert.equal(all.find(r => r.name === name).letter, name[0], name);
  assert.ok(others.length > 3 && all.filter(r => r.plate !== null).length > 3);
  await p.close();
});

test('a feed without icons, and the sample after a PC that had some: letters', async () => {
  const p = await paired(); await faces(p);
  await relay.send({ head: JSON.stringify({ ...HEAD, at: HEAD.at + 60 }) }); await tap(p, 'Refresh');
  await p.page.waitForFunction(() => !document.querySelector('.face')); assert.ok(await p.page.locator('.letter').count() >= 3);
  await relay.send({ head: JSON.stringify({ ...JSON.parse(PICTURED.head), at: HEAD.at + 90 }) }); await tap(p, 'Refresh'); await faces(p);
  await tap(p, 'Phone and PC'); await tap(p, 'Unpair this phone…'); await tap(p, 'Unpair'); await tap(p, 'Look around with sample data'); await p.page.locator('.total').waitFor();
  await tap(p, 'Apps'); await tap(p, 'Sites'); await p.page.locator('.rows .name', { hasText: 'YouTube' }).waitFor(); assert.equal(await p.page.locator('.face').count(), 0);
  assert.equal(p.page.url(), APP);
  await p.close();
});
