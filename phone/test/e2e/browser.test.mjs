import test from 'node:test';
import assert from 'node:assert/strict';
import { APP, launch } from './browser.mjs';

test('the browser starts, and a page served under the real address has what the app needs', async () => {
  const browser = await launch();
  try {
    const context = await browser.newContext(), asked = [];
    await context.route('**/*', route => {
      asked.push(route.request().url());
      return route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>empty</title>' });
    });
    const page = await context.newPage();
    await page.goto(APP);
    const has = await page.evaluate(() => ({ at: location.href, crypto: !!crypto.subtle, gzip: typeof DecompressionStream, worker: 'serviceWorker' in navigator }));
    assert.deepEqual(has, { at: APP, crypto: true, gzip: 'function', worker: true });
    assert.ok(asked.length > 0 && asked.every(url => new URL(url).origin === new URL(APP).origin), asked.join(' '));
  } finally { await browser.close(); }
});
