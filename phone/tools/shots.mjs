// Pictures of every state of the page (test/e2e/states.mjs), headless, into test/out/shots: `node tools/shots.mjs [name…]`.
// Each at 390 x 844 and 360 x 740, dark and light, and sheets of them side by side to look at. A process for each kind, as
// each has a relay of its own.
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync, rmSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { launch } from '../test/e2e/browser.mjs';
import { phone, relayOf, stop } from '../test/e2e/page-kit.mjs';
import { STATES, enter } from '../test/e2e/states.mjs';
import { folder } from './fakepc.mjs';

const OUT = folder('test/out/shots'), KINDS = ['dark-390x844', 'light-390x844', 'dark-360x740', 'light-360x740'], args = process.argv.slice(2);
if (KINDS.includes(args[0])) await shoot(args[0], args.slice(1));
else {
  rmSync(OUT, { recursive: true, force: true }); mkdirSync(OUT, { recursive: true });
  const ends = await Promise.all(KINDS.map(kind => new Promise(done => spawn(process.execPath, [fileURLToPath(import.meta.url), kind, ...args], { stdio: 'inherit' }).on('close', done))));
  process.exitCode = Math.max(...ends);
}

async function shoot(kind, only) {
  const [look, size] = kind.split('-'), [width, height] = size.split('x').map(Number), browser = await launch(), made = [];
  for (const s of STATES.filter(s => !only.length || only.includes(s.name))) {
    const relay = s.relay === false ? null : await relayOf(), p = await phone(browser, { relay, look, standalone: s.standalone, size: { width, height } });
    try {
      await enter(s, relay, p);
      if (s.tall) await p.page.setViewportSize({ width, height: Math.max(height, await p.page.evaluate(() => document.documentElement.scrollHeight)) });
      await p.page.evaluate(() => document.fonts.ready.then(() => 0));
      made.push(s);
    } catch (e) { console.error(`${kind} ${s.name}: ${e}`); process.exitCode = 1; }
    await p.page.screenshot({ path: `${OUT}${look}-${width}-${s.name}.png`, animations: 'disabled' });
    await p.context.close();
  }
  await sheets(browser, look, width, made.filter(s => !s.tall), 7, ''); await sheets(browser, look, width, made.filter(s => s.tall), 4, '-tall');
  await browser.close(); await stop();
}

/** The pictures side by side, with their names. */
async function sheets(browser, look, width, list, columns, more) {
  const src = s => 'data:image/png;base64,' + readFileSync(`${OUT}${look}-${width}-${s.name}.png`).toString('base64');
  for (let i = 0; i < list.length; i += columns) {
    const page = await browser.newPage({ viewport: { width: columns * 280 + 20, height: 400 } });
    await page.setContent(`<body style="margin:10px;background:#777;font:13px sans-serif;display:flex;gap:10px;align-items:flex-start">${list.slice(i, i + columns).map(s => `<div style="width:270px">${s.name}<img style="width:270px;display:block" src="${src(s)}"></div>`).join('')}`);
    await page.screenshot({ path: `${OUT}sheet-${look}-${width}${more}-${i / columns + 1}.png`, fullPage: true }); await page.close();
  }
}
