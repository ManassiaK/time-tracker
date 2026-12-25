// What is served (site/app, and the web page beside it), looked at as files: the policy, the rules for strings from the feed, the copies, the colours.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { HAS_RELAY, RELAY } from '../../site/app/config.js';
import { folder } from '../tools/fakepc.mjs';
import { lists, versionOf } from '../tools/version.mjs';

const APP = folder('../site/app'), read = f => readFileSync(APP + f, 'utf8'), html = read('index.html'), css = read('app.css');
const scripts = readdirSync(APP).filter(f => f.endsWith('.js'));
/** A script without its comments and strings' insides that would say a forbidden word without using it. */
const code = f => read(f).replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|\s)\/\/.*$/gm, '$1');

test('the policy is the plan\'s, and lets the page talk to the relay of config.js and to nobody else', () => {
  const [, policy] = /<meta http-equiv="Content-Security-Policy" content="([^"]+)">/.exec(html);
  assert.equal(policy, `default-src 'none'; script-src https://manassiak.github.io/time-tracker/app/; style-src 'self'; img-src 'self'; font-src 'self'; manifest-src 'self'; connect-src 'self' ${RELAY}; base-uri 'none'; form-action 'none'; require-trusted-types-for 'script'; trusted-types worker`);
  assert.match(RELAY, /^https:\/\/[a-z0-9.-]+$/);
  assert.equal(HAS_RELAY, !RELAY.endsWith('.invalid'));
  assert.ok(html.indexOf('Content-Security-Policy') < html.search(/<(script|link|style)\b/), 'the policy comes before what it is for');
  assert.match(html, /<meta name="referrer" content="no-referrer">/); assert.match(html, /<meta name="robots" content="noindex">/);
});

test('the page holds no script, style or handler of its own, and every file it names is there', () => {
  assert.doesNotMatch(html, /<style|\sstyle=|\son[a-z]+=|javascript:/i);
  for (const [, attributes, inside] of html.matchAll(/<script([^>]*)>([\s\S]*?)<\/script>/g)) { assert.match(attributes, /src="/); assert.equal(inside, ''); }
  const named = [...html.matchAll(/(?:src|href)="([^"]+)"/g)].map(m => m[1]).concat([...css.matchAll(/url\(([^)]+)\)/g)].map(m => m[1]));
  for (const f of scripts) named.push(...[...read(f).matchAll(/\bfrom '\.\/([^']+)'/g)].map(m => m[1]));
  assert.ok(named.length >= 8);
  for (const name of named) { assert.doesNotMatch(name, /^(https?:|\/|\.\.)/); assert.ok(existsSync(APP + name), name); }
});

/** What makes markup or code of a text. */
const forbidden = /innerHTML|outerHTML|insertAdjacentHTML|document\.write|\beval\b|new Function|\bFunction\(|DOMParser|createContextualFragment|setHTML|srcdoc|import\(|set(?:Timeout|Interval)\(\s*['"`]/;
test('no script can turn text into markup or into code', () => {
  for (const f of scripts) assert.doesNotMatch(code(f), forbidden, f);
  assert.match('x.innerHTML = y', forbidden);
  // one policy in all, for the service worker's address, and it can say nothing else
  const policies = scripts.flatMap(f => [...code(f).matchAll(/createPolicy\(.*?\}\)/g)].map(m => f + ' ' + m[0]));
  assert.deepEqual(policies, ["app.js createPolicy('worker', { createScriptURL: () => name })"]);
  assert.match(code('app.js'), /const name = '\.\/sw\.js', only = window\.trustedTypes/);
});

test('nothing newer than the browsers in PROTOCOL.md', () => {
  const newer = /replaceAll|\.at\(|\?\?=|\|\|=|&&=|structuredClone|replaceChildren|Object\.hasOwn|findLast|toSorted|Promise\.(?:any|withResolvers)|^await /m;
  for (const f of scripts) assert.doesNotMatch(code(f), newer, f);
  assert.doesNotMatch(css, /color-mix|\binset:(?!\()|:has\(|:is\(|@layer|@container|\baspect-ratio/);
  assert.doesNotMatch(read('early.js'), /=>|\b(?:let|const)\b|\?\./, 'the first script runs in any browser');
});

test('badges/ holds the download page\'s pictures, and files.js names each of them', () => {
  const there = readdirSync(APP + 'badges');
  assert.deepEqual(there.sort(), readdirSync(folder('../site/img/badges')).sort());
  assert.deepEqual(lists().BADGES.map(n => n + '.svg'), there.sort());
  for (const f of there) assert.ok(readFileSync(APP + 'badges/' + f).equals(readFileSync(folder('../site/img/badges') + f)), f);
});

test('demo/ is the made-up feed of fixtures/, and fonts/ the download page\'s fonts with their licence', () => {
  const same = (a, b, names) => { assert.deepEqual(readdirSync(a).sort(), names.sort()); for (const n of names) assert.ok(readFileSync(a + n).equals(readFileSync(b + n)), n); };
  const head = JSON.parse(read('demo/head.json'));
  same(APP + 'demo/', folder('fixtures'), ['head.json', 'names.json', ...Object.keys(head.months).map(m => `m-${m}.json`)]);
  same(APP + 'fonts/', folder('../site/fonts'), readdirSync(folder('../site/fonts')));
  assert.ok(existsSync(APP + 'fonts/OFL.txt'));
});

test('the service worker keeps every file of the page, and its version is that of the files', () => {
  const all = readdirSync(APP, { recursive: true, withFileTypes: true }).filter(e => e.isFile()).map(e => (e.parentPath + '/' + e.name).replaceAll('\\', '/').slice(APP.length).replace(/^\//, ''));
  assert.deepEqual(lists().FILES.sort(), all.filter(n => n !== 'sw.js' && n !== 'fonts/OFL.txt').sort());
  assert.equal(/const VERSION = '([0-9a-f]{8})'/.exec(read('sw.js'))[1], versionOf(), 'a file of the page changed: run node tools/version.mjs, or paste this into sw.js');
});

test('the manifests: the same but for the start address, which iOS must not get; every icon as big as it says', () => {
  const full = JSON.parse(read('manifest.webmanifest')), { start_url, id, ...rest } = full;
  assert.deepEqual([start_url, id, full.scope, full.display, full.name], ['./', './', './', 'standalone', 'Time Tracker']);
  assert.deepEqual(JSON.parse(read('manifest-ios.webmanifest')), rest);
  assert.equal(full.background_color, /--window: (#[0-9a-f]{6})/.exec(css)[1]);
  const size = f => { const b = readFileSync(APP + f); assert.equal(b.toString('latin1', 1, 4), 'PNG'); return b.readUInt32BE(16) + 'x' + b.readUInt32BE(20); };
  for (const icon of full.icons) assert.equal(size(icon.src), icon.sizes, icon.src);
  assert.equal(size('icons/apple-touch-icon.png'), '180x180'); assert.match(html, /<link rel="apple-touch-icon" href="icons\/apple-touch-icon\.png">/);
});

// The web page shares its host with the phone's page, and so its storage: it has a policy of its own and keeps the same rules.
test('the web page beside it runs its own scripts only, and makes no markup from text', () => {
  const home = f => readFileSync(folder('../site') + f, 'utf8'), page = home('index.html');
  assert.equal(/<meta http-equiv="Content-Security-Policy" content="([^"]+)">/.exec(page)[1], "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; media-src 'self'; font-src 'self'; connect-src https://api.github.com; base-uri 'none'; form-action 'none'");
  assert.ok(page.indexOf('Content-Security-Policy') < page.search(/<(script|link|style)\b/));
  assert.doesNotMatch(page, /<style|\sstyle=|\son[a-z]+=|javascript:/i);
  const own = [...page.matchAll(/<script([^>]*)>([\s\S]*?)<\/script>/g)].map(([, attributes, inside]) => { assert.equal(inside, ''); return /^ src="([a-z]+\.js)"$/.exec(attributes)[1]; });
  assert.deepEqual(own.sort(), readdirSync(folder('../site')).filter(f => f.endsWith('.js')).sort());
  for (const f of own) assert.doesNotMatch(home(f), forbidden, f);
});

test('the page stays small', () => {
  const size = scripts.concat('app.css', 'index.html').reduce((sum, f) => sum + statSync(APP + f).size, 0);
  assert.ok(size < 200 * 1024, size + ' bytes');
});

test('every text can be read in both looks', () => {
  const block = s => Object.fromEntries([...css.slice(css.indexOf(s), css.indexOf('}', css.indexOf(s))).matchAll(/--([a-z0-9-]+): (#[0-9a-f]{3,6})/g)].map(m => [m[1], m[2]]));
  const light = c => { const h = c.length === 4 ? c.replace(/\w/g, '$&$&') : c, [r, g, b] = [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16) / 255).map(x => x <= .04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4); return .2126 * r + .7152 * g + .0722 * b; };
  const contrast = (a, b) => { const [x, y] = [light(a), light(b)].sort((p, q) => q - p); return (x + .05) / (y + .05); };
  const texts = ['fg window', 'fg card', 'fg s1', 'fg s2', 'muted window', 'muted card', 'muted s1', 'accent card', 'accent window', 'accent s1', 'on-accent accent', 'on-soft soft', 'on-good-soft good-soft', 'on-bad-soft bad-soft', 'good card', 'bad card', 'bad s1', ...[1, 2, 3].map(n => 'on-heat heat' + n), 'on-heat4 heat4', 'on-heat5 heat5', 'on-heat5 heat6'];
  const shapes = ['work', 'games', 'browsing', 'fun', 'social', 'system', 'other', 'cyan', 'purple', 'flame', 'outline', 'accent', 'bad'];
  for (const [look, c] of [['dark', block(':root {')], ['light', block(':root[data-theme="light"] {')]]) {
    c.flame ||= block(':root {').flame;
    for (const pair of texts) { const [ink, back] = pair.split(' '); assert.ok(contrast(c[ink], c[back]) >= 4.5, `${look}: ${pair} ${contrast(c[ink], c[back]).toFixed(2)}`); }
    for (const s of shapes) assert.ok(contrast(c[s], c.card) >= 1.8, `${look}: ${s} ${contrast(c[s], c.card).toFixed(2)}`);
  }
});
