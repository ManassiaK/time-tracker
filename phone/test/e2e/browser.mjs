// The browser the end-to-end tests drive, never shown on a screen: Playwright's own Chromium where it is installed (the
// cloud image has it), else the PC's Chrome or Edge, with an empty profile of its own.
import { existsSync } from 'node:fs';
import { chromium } from 'playwright';
import { HAS_RELAY, RELAY as OWN } from '../../../site/app/config.js';

/** Where the page will live. The relay answers this origin alone, so the tests serve the page under it (step 6). */
export const APP = 'https://manassiak.github.io/time-tracker/app/';

/** The relay's address in the tests: the page's own, or a stand-in while it has none. No test ever reaches it. */
export const RELAY = HAS_RELAY ? OWN : 'https://relay.test';

/** No address exists for it, so nothing can leave this PC; with `server` (server.mjs) the page's and the relay's lead there. */
export async function launch(server) {
  const there = server ? [APP, RELAY].map(a => new URL(a).host).map(host => `MAP ${host} 127.0.0.1:${server.port}, `).join('') : '';
  const how = { args: [`--host-resolver-rules=${there}MAP * ~NOTFOUND`, ...server ? ['--ignore-certificate-errors'] : []] };
  if (existsSync(chromium.executablePath())) return chromium.launch(how);
  try { return await chromium.launch({ ...how, channel: 'chrome' }); }
  catch { return chromium.launch({ ...how, channel: 'msedge' }); }
}
