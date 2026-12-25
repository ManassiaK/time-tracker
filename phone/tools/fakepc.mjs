// Plays the PC for the tests: seals a folder of plain blobs under a link key, makes a pairing code, sends both to a relay.
// The blobs go out byte for byte as they lie there, because the hashes in `head` are over those bytes.
import { readFileSync, readdirSync } from 'node:fs';
import { randomBytes } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { b64url, derive, gzip, hashOf, seal, unb64url } from '../../site/app/crypto.js';

const bytes = text => new TextEncoder().encode(text), fresh = n => new Uint8Array(randomBytes(n));
const vectors = JSON.parse(readFileSync(new URL('../../docs/phone/reference/vectors.json', import.meta.url), 'utf8'));

/** The link key and the write token of the shared vectors: made up, public, for tests only. */
export const KEY = vectors.key, TOKEN = vectors.token;
export const folder = name => fileURLToPath(new URL('../' + name + '/', import.meta.url));

/** The plain blobs of a folder: { head: '{"v":1,…', names: …, 'm-2026-11': … }. */
export function plainBlobs(dir) {
  const names = readdirSync(dir).map(f => /^(head|names|m-\d{4}-\d{2})\.json$/.exec(f)).filter(Boolean).map(m => m[1]);
  return Object.fromEntries(names.map(name => [name, readFileSync(dir + '/' + name + '.json', 'utf8')]));
}

/** One blob as it goes out: gzipped and sealed under its name. */
export async function sealed(key, name, text) { return seal(await derive(unb64url(key), true), name, await gzip(bytes(text)), fresh(16)); }

/** The icon blobs of the shared fixtures, made up like the rest: { 'i-2': '{"v":1,…', … }. */
export const iconBlobs = dir => JSON.parse(readFileSync(dir + '/icons.json', 'utf8'));

/** `head` naming the other blobs as they are now: for data that a test changed. */
export async function stamped(blobs) {
  const head = JSON.parse(blobs.head), names = start => Object.keys(blobs).filter(n => n.startsWith(start)).sort();
  head.names = await hashOf(bytes(blobs.names)); head.months = {}; delete head.icons;
  for (const name of names('m-')) head.months[name.slice(2)] = await hashOf(bytes(blobs[name]));
  for (const name of names('i-')) (head.icons = head.icons || {})[name.slice(2)] = await hashOf(bytes(blobs[name]));
  return { ...blobs, head: JSON.stringify(head) };
}

const MARKUP = ['<img src=x onerror=alert(1)>', '<meta http-equiv="refresh" content="0;url=https://example.org/">', '<form action="https://example.org/"><button>Go</button></form>', '</script><script>alert(2)</script>{{7*7}}\u202e', '<a href="javascript:alert(3)">x</a>'];
/** The same feed with markup for every word in it that isn't a key, a date or a kind: the names of apps, sites, categories,
 *  limits, quests and badges, and the game's texts. Each name is another one, so the numbers stay what they were. */
export function hostile(blobs) {
  const names = new Map(), bad = was => { if (!names.has(was)) names.set(was, MARKUP[names.size % MARKUP.length] + ' ' + names.size); return names.get(was); };
  const all = Object.fromEntries(Object.entries(blobs).map(([name, text]) => [name, JSON.parse(text)])), { head } = all;
  all.names.cats = all.names.cats.map(bad);
  for (const a of Object.values(all.names.apps)) { a[0] = bad(a[0]); a[1] = bad(a[1]); }
  for (const blob of Object.values(all)) if (blob.cats) { if (blob !== all.names) blob.cats = blob.cats.map(bad); }
  for (const day of [head.day, ...Object.values(all).flatMap(b => b.days || [])]) for (const s of day.s || []) s[1] = bad(s[1]);
  head.app = bad('the version'); for (const l of head.limits) l.name = bad(l.name);
  const { game } = head; for (const key of ['title', 'top']) game[key] = bad(game[key]);
  game.next.name = bad(game.next.name);
  for (const q of game.quests) { q.text = bad(q.text); q.progress = bad(q.text + q.progress); }
  for (const b of game.recent) for (const key of ['name', 'text', 'tierName', 'art']) b[key] = bad(b[key]);
  return stamped(Object.fromEntries(Object.entries(all).map(([name, blob]) => [name, JSON.stringify(blob)])));
}

/** A new pairing code for a link key: { code, id, link, envelope }. */
export async function pairing(key) {
  const p = fresh(16), code = b64url(p), keys = await derive(p, true);
  return { code, id: keys.id, link: 'https://manassiak.github.io/time-tracker/app/#p=' + code, envelope: await seal(keys, 'pair', await gzip(bytes(`{"v":1,"k":"${key}"}`)), fresh(16)) };
}

/** Sends the blobs as a PC does: months, names, and head last. Gives the statuses. */
export async function send(relay, key, token, blobs) {
  const { id } = await derive(unb64url(key)), order = Object.keys(blobs).sort((a, b) => (a === 'head') - (b === 'head')), got = [];
  for (const name of order) got.push((await fetch(`${relay}/v1/f/${id}/${name}`, { method: 'PUT', headers: { Authorization: 'Bearer ' + token, 'User-Agent': 'TimeTracker/test' }, body: await sealed(key, name, blobs[name]) })).status);
  return got;
}
