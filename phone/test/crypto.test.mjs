// The served crypto.js against the vectors that the C# side passes too (docs/phone/reference/vectors.json).
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { MAX_PLAIN, b64url, derive, gunzip, gzip, hashOf, hex, open, seal, unb64url } from '../../site/app/crypto.js';

const v = JSON.parse(readFileSync(new URL('../../docs/phone/reference/vectors.json', import.meta.url), 'utf8'));
const unhex = s => new Uint8Array(Buffer.from(s, 'hex')), te = new TextEncoder(), text = b => new TextDecoder().decode(b);
const refuses = promise => promise.then(() => false, () => true);

test('the id comes out of the link key, and what is sealed under it has the bytes of the C# side', async () => {
  const k = await derive(unb64url(v.key), true);
  assert.equal(k.id, v.id);
  assert.equal(b64url(unb64url(v.key)), v.key);
  assert.equal(hex(await seal(k, v.seal.name, te.encode(v.seal.body), unhex(v.seal.iv))), v.seal.envelope);
});

test('a blob gzipped by either side opens and has the hash the index names', async () => {
  const k = await derive(unb64url(v.key));
  for (const blob of [v.open, v.openFromBrowser]) assert.equal(text(await gunzip(await open(k, blob.name, unhex(blob.envelope)))), blob.json);
  assert.equal(await hashOf(te.encode(v.open.json)), v.open.hash);
});

test('the keys a phone keeps open, and can neither seal nor be taken out', async () => {
  const k = await derive(unb64url(v.key));
  assert.equal(text(await open(k, v.seal.name, unhex(v.seal.envelope))), v.seal.body);
  assert.ok(await refuses(seal(k, 'head', te.encode('x'), unhex(v.seal.iv))));
  assert.ok(await refuses(crypto.subtle.sign('HMAC', k.mac, te.encode('x'))));
  for (const key of [k.enc, k.mac]) {
    assert.equal(key.extractable, false);
    for (const form of ['raw', 'jwk']) assert.ok(await refuses(crypto.subtle.exportKey(form, key)));
  }
});

test('a code the phone made itself seals and opens', async () => {
  const p = await derive(crypto.getRandomValues(new Uint8Array(16)), true), iv = crypto.getRandomValues(new Uint8Array(16));
  assert.equal(text(await gunzip(await open(p, 'pair', await seal(p, 'pair', await gzip(te.encode(v.pair.json)), iv)))), v.pair.json);
});

test('refused: another name, a flipped bit, cut short, not ours, too short, no whole blocks', async () => {
  const k = await derive(unb64url(v.key)), whole = unhex(v.seal.envelope);
  for (const [what, r] of Object.entries(v.refuse)) if (what !== 'about') assert.equal(await open(k, r.name, unhex(r.envelope)), null, what);
  for (let at = 0; at < whole.length; at++) { const b = whole.slice(); b[at] ^= 1; assert.equal(await open(k, v.seal.name, b), null, 'byte ' + at); }
  for (const b of [new Uint8Array(), whole.slice(0, 67), whole.slice(0, -1), new Uint8Array(68)]) assert.equal(await open(k, v.seal.name, b), null);
});

test('a pairing code opens its blob, which holds the link key; the link key does not open it', async () => {
  const p = await derive(unb64url(v.pair.code)), k = await derive(unb64url(v.key)), blob = unhex(v.pair.envelope);
  assert.equal(p.id, v.pair.id);
  assert.deepEqual(JSON.parse(text(await gunzip(await open(p, 'pair', blob)))), { v: 1, k: v.key });
  assert.equal(await open(k, 'pair', blob), null);
  assert.equal(v.pair.link, 'https://manassiak.github.io/time-tracker/app/#p=' + v.pair.code);
});

test('unpacking stops at 4 MB', async () => {
  assert.equal((await gunzip(await gzip(new Uint8Array(MAX_PLAIN)))).length, MAX_PLAIN);
  assert.ok(await gunzip(await gzip(new Uint8Array(MAX_PLAIN + 1))) === null);
});
