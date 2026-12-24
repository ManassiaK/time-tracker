// The browser the end-to-end tests drive, never shown on a screen: Playwright's own Chromium where it is installed (the
// cloud image has it), else the PC's Chrome or Edge, with an empty profile of its own.
import { existsSync } from 'node:fs';
import { chromium } from 'playwright';

/** Where the page will live. The relay answers this origin alone, so the tests serve the page under it (step 6). */
export const APP = 'https://manassiak.github.io/time-tracker/app/';

export async function launch() {
  if (existsSync(chromium.executablePath())) return chromium.launch();
  try { return await chromium.launch({ channel: 'chrome' }); }
  catch { return chromium.launch({ channel: 'msedge' }); }
}
