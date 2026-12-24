// Every state in states.mjs is reached on a phone, says what it must, and leaves the console empty. The states-<n> files run a
// part each, side by side: one after the other they take a minute.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { launch } from './browser.mjs';
import { phone, relayOf, stop } from './page-kit.mjs';
import { STATES, enter } from './states.mjs';

/** The tests of every `of`th state, from the `part`th on. */
export function check(part, of) {
  let browser;
  before(async () => { browser = await launch(); });
  after(async () => { await browser.close(); await stop(); });

  const plain = text => text.replace(/\u00a0/g, ' ');
  for (const s of STATES.filter((_, i) => i % of === part)) test(s.name, async () => {
    const relay = s.relay === false ? null : await relayOf(), p = await phone(browser, { relay, expect: s.expect, standalone: s.standalone, size: { width: 360, height: 740 } });
    await enter(s, relay, p);
    if (s.line) await assert.doesNotReject(p.page.waitForFunction(want => document.querySelector('.fresh > span').textContent.trim() === want, s.line), `the line reads "${await p.page.locator('.fresh > span').textContent()}"`);
    const main = plain(await p.page.locator('main').innerText()), all = plain(await p.page.locator('body').innerText());
    for (const text of s.main || []) assert.ok(main.includes(text), `"${text}" is missing in:\n${main}`);
    for (const text of s.not || []) assert.ok(!all.includes(text), `"${text}" should not be in:\n${all}`);
    const dialogs = (await p.page.locator('dialog').allInnerTexts()).map(plain);
    assert.equal(dialogs.length, s.dialog ? 1 : 0, 'dialogs open');
    for (const text of s.dialog || []) assert.ok(dialogs[0].includes(text), `"${text}" is missing in:\n${dialogs[0]}`);
    assert.ok(await p.page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'nothing sticks out at the side');
    await p.close();
  });
}
