// Plays the PC for the tests: seals a folder of plain blobs under a link key, makes a pairing code, sends both to a relay.
// The blobs go out byte for byte as they lie there, because the hashes in `head` are over those bytes.
import { readFileSync, readdirSync } from 'node:fs';
import { randomBytes } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { b64url, derive, gzip, hashOf, seal, unb64url } from '../app/crypto.js';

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

/** `head` naming the other blobs as they are now: for data that a test changed. */
export async function stamped(blobs) {
  const head = JSON.parse(blobs.head), months = Object.keys(blobs).filter(n => n.startsWith('m-')).sort();
  head.names = await hashOf(bytes(blobs.names)); head.months = {};
  for (const name of months) head.months[name.slice(2)] = await hashOf(bytes(blobs[name]));
  return { ...blobs, head: JSON.stringify(head) };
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
