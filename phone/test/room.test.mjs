// The room the phone view lives in: what PLAN-COMPANION.md, step 0, asks of the folder itself.
import test from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { join, relative } from 'node:path';

const phone = fileURLToPath(new URL('../', import.meta.url)), repo = fileURLToPath(new URL('../../', import.meta.url));
const json = name => JSON.parse(readFileSync(join(phone, name), 'utf8'));

/** Every file of phone/ that is ours: not the packages, wrangler's database or the tests' pictures. */
function* files(dir = phone) {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, e.name), name = relative(phone, path).replaceAll('\\', '/');
    if (['node_modules', '.wrangler'].includes(e.name) || name === 'test/out') continue;
    if (e.isDirectory()) yield* files(path); else yield { path, name };
  }
}

test('the packages are for developing only, at exact versions the lock file agrees with', () => {
  const p = json('package.json'), lock = json('package-lock.json').packages;
  assert.equal(p.private, true);
  assert.equal(p.dependencies, undefined, 'what is served uses no library');
  for (const [name, version] of Object.entries(p.devDependencies)) {
    assert.match(version, /^\d+\.\d+\.\d+$/, name);
    assert.equal(lock['node_modules/' + name].version, version, name);
  }
  assert.equal(p.devDependencies.playwright, '1.63.0', 'the version whose browser the cloud image has');
});

test('text files have LF line ends and no BOM', () => {
  for (const { path, name } of files()) {
    if (/\.(woff2|png|ico)$/.test(name) || name === 'app/fonts/OFL.txt') continue;       // the licence stays as its publisher wrote it
    const b = readFileSync(path);
    assert.ok(!b.includes(13), name + ' has a CR');
    assert.ok(!(b[0] === 0xef && b[1] === 0xbb && b[2] === 0xbf), name + ' has a BOM');
  }
});

// The repository is public: what tools leave behind holds this PC's folders, and with them the Windows user's name.
test('nothing a tool left behind is in git, and no file holds a path of somebody\'s PC', () => {
  const git = (...args) => execFileSync('git', args, { cwd: phone, encoding: 'utf8', windowsHide: true }).split('\0').filter(Boolean);
  const names = git('ls-files', '-z', '--cached', '--others', '--exclude-standard');
  assert.ok(names.includes('package.json'));
  assert.deepEqual(names.filter(n => /(^|\/)(node_modules|\.wrangler|out)\/|\.(map|pid|log)$/.test(n)), []);
  for (const name of names.filter(n => existsSync(join(phone, n))))
    assert.doesNotMatch(readFileSync(join(phone, name), 'latin1'), /[a-z]:[\\/]+users[\\/]+\w|[\\/](home|Users)[\\/]+(?!runner)\w+[\\/]/i, name);
});

// Every routine push of site/ to gh-pages publishes all of it. Goes away when the app moves there (step 7).
test('nothing of the phone view is under site/ before it goes live', () => {
  assert.ok(!existsSync(join(repo, 'site', 'app')));
});
