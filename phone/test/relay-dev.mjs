// Starts the relay as it will run, in Cloudflare's own runtime on this PC (`wrangler dev --local`): no login, nothing
// deployed, a database in a folder of its own. For the test on the wire and for the end-to-end tests.
import { execFileSync, spawn } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const at = path => fileURLToPath(new URL(path, import.meta.url)), windows = process.platform === 'win32';

/** { url, stop }. `vars` are the Worker's variables: limits, OPEN, OFF, NOW. */
export async function startRelay(vars = {}) {
  const data = mkdtempSync(join(tmpdir(), 'relay-'));
  const args = [at('../node_modules/wrangler/bin/wrangler.js'), 'dev', '--local', '--ip', '127.0.0.1', '--port', '0', '--config', at('../relay/wrangler.jsonc'),
    '--persist-to', data, ...Object.entries(vars).flatMap(([name, value]) => ['--var', `${name}:${value}`])];
  const child = spawn(process.execPath, args, { stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true, detached: !windows,
    env: { ...process.env, WRANGLER_SEND_METRICS: 'false', CI: '1', NO_COLOR: '1' } });
  let said = '';
  const stop = () => {   // wrangler has the runtime as a child of its own: both have to go
    if (child.exitCode === null) try { windows ? execFileSync('taskkill', ['/pid', child.pid, '/t', '/f'], { stdio: 'ignore', windowsHide: true }) : process.kill(-child.pid, 'SIGKILL'); } catch { }
    try { rmSync(data, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 }); } catch { }
  };
  const url = await new Promise((done, failed) => {
    const listen = chunk => { said += chunk; const m = /Ready on (http:\/\/[\d.]+:\d+)/.exec(said); if (m) done(m[1]); };
    child.stdout.on('data', listen); child.stderr.on('data', listen);
    child.on('exit', () => failed(new Error('wrangler dev ended:\n' + said)));
    setTimeout(() => failed(new Error('wrangler dev is not ready:\n' + said)), 45000).unref();
  }).catch(e => { stop(); throw e; });
  return { url, stop };
}
