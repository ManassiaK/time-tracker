// Whole feeds through crypto.js and model.js: the blobs, answers and QR codes that the PC's own code wrote about a made-up
// history (phone/fixtures; how to write them again after a change on the PC: docs/TESTS.md).
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import jsqr from 'jsqr';
import { derive, gunzip, hashOf, open, unb64url } from '../../site/app/crypto.js';
import { KEY, folder, plainBlobs, sealed } from '../tools/fakepc.mjs';
import { compare, opened } from './answers.mjs';

const DIR = folder('fixtures'), BLOBS = plainBlobs(DIR), PC = JSON.parse(readFileSync(DIR + 'expected.json', 'utf8'));
const vectors = JSON.parse(readFileSync(new URL('../../docs/phone/reference/vectors.json', import.meta.url), 'utf8'));

test('every blob opens to its own bytes, and head names it by its hash', async () => {
  const k = await derive(unb64url(KEY)), head = JSON.parse(BLOBS.head), months = [];
  for (const [blob, text] of Object.entries(BLOBS)) {
    const bytes = await gunzip(await open(k, blob, await sealed(KEY, blob, text)));
    assert.equal(new TextDecoder().decode(bytes), text);
    if (blob !== 'head') assert.equal(await hashOf(bytes), blob === 'names' ? head.names : head.months[blob.slice(2)], blob);
    if (blob.startsWith('m-')) { months.push(blob.slice(2)); assert.equal(JSON.parse(text).month, blob.slice(2)); }
  }
  assert.deepEqual(Object.keys(head.months).sort(), months.sort());
});

test('model.js gives the PC\'s answers, every number and every text', () => assert.ok(compare(opened(BLOBS), PC) > 300));

test('the QR codes of the PC hold what they should', () => {
  const files = readdirSync(DIR).filter(f => f.startsWith('qr-')).sort();
  assert.deepEqual(files, Object.keys(PC.qr).sort());
  for (const file of files) assert.equal(decoded(readFileSync(DIR + file, 'utf8')), PC.qr[file], file);
  assert.deepEqual([PC.qr['qr-link.txt'], PC.qr['qr-v1.txt'], PC.qr['qr-v10.txt']], [vectors.pair.link, 'TimeTracker', vectors.pair.link.repeat(3)]);
});

/** Lines of # and . as a picture: each module 4 pixels wide, four white modules around, read by a decoder that isn't ours. */
function decoded(text) {
  const rows = text.trimEnd().split('\n'), size = (rows.length + 8) * 4, pixels = new Uint8ClampedArray(size * size * 4).fill(255);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++)
    if ((rows[Math.floor(y / 4) - 4] || '')[Math.floor(x / 4) - 4] === '#') pixels.fill(0, (y * size + x) * 4, (y * size + x) * 4 + 3);
  const got = (jsqr.default || jsqr)(pixels, size, size);
  return got && got.data;
}
