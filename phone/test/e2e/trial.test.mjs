// tools/trial.mjs against the relay in Cloudflare's own runtime on this PC, read by the page's own reader.
import test from 'node:test';
import assert from 'node:assert/strict';
import { startRelay } from '../relay-dev.mjs';
import { code, news, remove, start } from '../../tools/trial.mjs';
import { codeIn, createFeed } from '../../../site/app/feed.js';

test('the trial: a made-up feed, a code, news, and gone', async () => {
  const relay = await startRelay();
  try {
    const trial = await start(relay.url), all = new Map();
    const store = { load: async () => new Map(all), write: async (puts, drops = []) => { drops.forEach(k => all.delete(k)); Object.entries(puts).forEach(([k, v]) => all.set(k, v)); }, replace: async puts => { all.clear(); Object.entries(puts).forEach(([k, v]) => all.set(k, v)); } };
    const phone = createFeed({ relay: relay.url, store, online: () => true, persist: () => null });
    await phone.start();
    assert.deepEqual(await phone.pair(codeIn(await code(trial))), { ok: true });
    await phone.refresh();
    assert.deepEqual([phone.problem, phone.head.state, phone.age.seconds < 60, (await phone.names()).state, (await phone.month('2026-12')).state], [null, 'active', true, 'ok', 'ok']);
    await new Promise(done => setTimeout(done, 1100));                    // a head of the same second is no news
    await news(trial); await phone.refresh(); assert.equal(phone.head.state, 'idle');
    await remove(trial); await phone.refresh(); assert.equal(phone.problem, 'gone');
    await assert.rejects(start('https://relay.example/'), /without a slash/);
  } finally { relay.stop(); }
});
