// Whole feeds through crypto.js and model.js, held against the PC's own answers: the hand-written sample (its expected.json
// was written once by the PC's real code, from the same blobs), and the PC's fixtures once they are here (phone/fixtures,
// written by the Windows side's tool). The sample goes when they come.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import jsqr from 'jsqr';
import { derive, gunzip, hashOf, open, unb64url } from '../app/crypto.js';
import { KEY, folder, plainBlobs, sealed } from '../tools/fakepc.mjs';
import { compare, opened } from './answers.mjs';

const vectors = JSON.parse(readFileSync(new URL('../../docs/phone/reference/vectors.json', import.meta.url), 'utf8'));

for (const [name, dir] of [['the hand-written sample', folder('test/hand')], ['the PC\'s fixtures', folder('fixtures')]]) {
  const skip = !existsSync(dir) && 'phone/fixtures is not here yet: the Windows side writes it';

  test(name + ': every blob opens to its own bytes, and head names it by its hash', { skip }, async () => {
    const blobs = plainBlobs(dir), k = await derive(unb64url(KEY)), head = JSON.parse(blobs.head), months = [];
    for (const [blob, text] of Object.entries(blobs)) {
      const bytes = await gunzip(await open(k, blob, await sealed(KEY, blob, text)));
      assert.equal(new TextDecoder().decode(bytes), text);
      if (blob !== 'head') assert.equal(await hashOf(bytes), blob === 'names' ? head.names : head.months[blob.slice(2)], blob);
      if (blob.startsWith('m-')) { months.push(blob.slice(2)); assert.equal(JSON.parse(text).month, blob.slice(2)); }
    }
    assert.deepEqual(Object.keys(head.months).sort(), months.sort());
  });

  test(name + ': model.js gives the PC\'s answers', { skip }, () => {
    assert.ok(compare(opened(plainBlobs(dir)), JSON.parse(readFileSync(dir + '/expected.json', 'utf8'))) > 200);
  });

  test(name + ': its QR pictures hold what they should', { skip: skip || (!readdirSync(dir).some(f => f.startsWith('qr-')) && 'it has none') }, () => {
    const { qr } = JSON.parse(readFileSync(dir + '/expected.json', 'utf8')), files = readdirSync(dir).filter(f => f.startsWith('qr-')).sort();
    assert.deepEqual(files, Object.keys(qr).sort());
    for (const file of files) assert.equal(decoded(readFileSync(dir + '/' + file, 'utf8')), qr[file], file);
    assert.equal(qr['qr-link.txt'], vectors.pair.link);
    assert.deepEqual([qr['qr-v1.txt'], qr['qr-v10.txt']], ['TimeTracker', vectors.pair.link.repeat(3)]);
  });
}

/** Lines of # and . as a picture: each module 4 pixels wide, four white modules around, read by a decoder that isn't ours. */
function decoded(text) {
  const rows = text.trimEnd().split('\n'), size = (rows.length + 8) * 4, pixels = new Uint8ClampedArray(size * size * 4).fill(255);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++)
    if ((rows[Math.floor(y / 4) - 4] || '')[Math.floor(x / 4) - 4] === '#') pixels.fill(0, (y * size + x) * 4, (y * size + x) * 4 + 3);
  const got = (jsqr.default || jsqr)(pixels, size, size);
  return got && got.data;
}
