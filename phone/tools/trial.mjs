// The made-up feed on the relay that is really online, for trying the page on a real phone before any exe can send
// (docs/phone/GO-LIVE.md, part 3). Nothing of anybody's is in it: the numbers are the fixtures', the key is made here.
//   node tools/trial.mjs start https://<the relay>   a new feed, and a code to open on the phone: once, for ten minutes
//   node tools/trial.mjs code                        another code
//   node tools/trial.mjs news                        the PC sends again: away, or tracking again
//   node tools/trial.mjs delete                      the feed goes; the phone then says that this PC no longer shares
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { randomBytes } from 'node:crypto';
import { pathToFileURL } from 'node:url';
import { b64url, derive, unb64url } from '../../site/app/crypto.js';
import { folder, pairing, plainBlobs, send } from './fakepc.mjs';

const FEED = plainBlobs(folder('fixtures')), AGENT = 'TimeTracker/trial';
const wanted = (what, status, ...ok) => { if (!ok.includes(status)) throw new Error(`${what}: ${status}, not ${ok.join(' or ')}`); };
/** The fixtures' head as if the PC had made it just now. The days in it stay in December 2026. */
const headNow = change => JSON.stringify({ ...JSON.parse(FEED.head), at: Math.floor(Date.now() / 1000), ...change });

/** A trial: { relay, key, token, away }, all of it needed to go on with it later. */
export async function start(relay) {
  if (!/^https?:\/\/[^/]+$/.test(relay || '')) throw new Error('The relay\'s address, without a slash at its end: https://…');
  const trial = { relay, key: b64url(randomBytes(32)), token: b64url(randomBytes(32)), away: false };
  (await send(relay, trial.key, trial.token, { ...FEED, head: headNow() })).forEach((status, i) => wanted('sending', status, i ? 200 : 201));
  return trial;
}
/** A code for it: the link to open on the phone. */
export async function code({ relay, key }) {
  const p = await pairing(key);
  wanted('storing the code', (await fetch(`${relay}/v1/p/${p.id}`, { method: 'POST', headers: { 'User-Agent': AGENT }, body: p.envelope })).status, 201);
  return p.link;
}
export async function news(trial) {
  trial.away = !trial.away;
  wanted('sending', (await send(trial.relay, trial.key, trial.token, { head: headNow(trial.away ? { state: 'idle', now: -1 } : {}) }))[0], 200);
}
export async function remove({ relay, key, token }) {
  const { id } = await derive(unb64url(key));
  wanted('deleting', (await fetch(`${relay}/v1/f/${id}`, { method: 'DELETE', headers: { Authorization: 'Bearer ' + token, 'User-Agent': AGENT } })).status, 204, 404);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [what, relay] = process.argv.slice(2), file = folder('test/out') + 'trial.json';      // in no commit: .gitignore
  const kept = () => { if (!existsSync(file)) throw new Error('There is no trial. Begin with: start https://…'); return JSON.parse(readFileSync(file, 'utf8')); };
  const keep = trial => { mkdirSync(folder('test/out'), { recursive: true }); writeFileSync(file, JSON.stringify(trial)); return trial; };
  const say = async trial => console.log('Open this on the phone within ten minutes:\n' + await code(trial));
  try {
    if (what === 'start') { if (existsSync(file)) throw new Error('There is a trial already. End it first: delete'); await say(keep(await start(relay))); }
    else if (what === 'code') await say(kept());
    else if (what === 'news') { const trial = kept(); await news(trial); keep(trial); console.log(trial.away ? 'Sent: the PC is away.' : 'Sent: the PC is tracking.'); }
    else if (what === 'delete') { await remove(kept()); rmSync(file); console.log('Deleted.'); }
    else throw new Error('start https://…, code, news or delete');
  } catch (e) { console.error(e.message); process.exitCode = 1; }
}
