// The version in site/app/sw.js, which must change whenever a file of the page does: `node tools/version.mjs` writes it there.
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { Script } from 'node:vm';
import { folder } from './fakepc.mjs';

const read = name => readFileSync(folder('../site/app') + name);
/** What files.js says: { FILES, BADGES }. */
export function lists() { const self = {}; new Script(read('files.js').toString()).runInNewContext({ self }); return { FILES: [...self.FILES], BADGES: [...self.BADGES] }; }
/** As sw.js works it out: the first 8 hex digits of SHA-256 over all files in the order of the list. `bytes`: gives a file. */
export function versionOf(bytes = read) { const hash = createHash('sha256'); for (const name of lists().FILES) hash.update(bytes(name)); return hash.digest('hex').slice(0, 8); }

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const text = read('sw.js').toString(), next = text.replace(/const VERSION = '[0-9a-f]{8}';/, `const VERSION = '${versionOf()}';`);
  if (next !== text) writeFileSync(folder('../site/app') + 'sw.js', next);
  console.log(versionOf() + (next === text ? ', as before' : ', new'));
}
