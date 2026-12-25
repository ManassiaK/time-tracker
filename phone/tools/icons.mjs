// The page's icons, from icons.html into site/app/icons: `node tools/icons.mjs`. Then the service worker's version changes too.
import { launch } from '../test/e2e/browser.mjs';
import { folder } from './fakepc.mjs';

const browser = await launch(), page = await browser.newPage();
for (const [name, which, size] of [['192', 'tile', 192], ['512', 'tile', 512], ['maskable-512', 'full', 512], ['apple-touch-icon', 'full', 180]]) {
  await page.setViewportSize({ width: size, height: size });
  await page.goto('about:blank'); await page.goto(new URL('icons.html#' + which, import.meta.url).href);
  await page.screenshot({ path: folder('../site/app/icons') + name + '.png', omitBackground: true });
}
await browser.close();
