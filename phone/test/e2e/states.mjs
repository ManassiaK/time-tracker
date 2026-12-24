// Every state of the page that PLAN-COMPANION.md, step 3, asks for: how a phone gets there, and what it must say then.
// The tests check them and tools/shots.mjs takes their pictures, so neither can miss one.
import { FEED, HEAD } from './page-kit.mjs';
import { opened } from '../answers.mjs';
import * as m from '../../app/model.js';

const DATA = opened(FEED), DAY_BACK = '#day-1';
const tap = (p, name) => p.page.getByRole('button', { name, exact: true }).click();
/** The days before today that have nothing: how many taps back the first of them is. */
const EMPTY = (() => { let n = 1; while (m.dayOf(DATA, m.addDays(HEAD.today, -n))) n++; return n; })();
/** Goes back day by day. */
export async function back(p, n) {
  for (let i = 1; i <= n; i++) {
    await p.page.locator(DAY_BACK).click();
    await p.page.locator('.day', { hasText: m.longDay(m.addDays(HEAD.today, -i), HEAD.today) }).waitFor();
  }
}
const refresh = async p => { await tap(p, 'Refresh'); await p.page.locator('[aria-label=Refresh][aria-busy=false]').waitFor(); };
/** The PC sends a head that differs, and the phone looks. */
const changed = change => async (p, r) => { await p.paired(); await r.head({ at: HEAD.at + 60, ...change }); await refresh(p); };
const offline = async p => { p.cut = 'internetdisconnected'; p.wasCut = true; await p.context.setOffline(true); };

/** name, go(phone, relay), then what is said: `line` at the top (exact), `main` (each somewhere), `not` (nowhere).
 *  `feed` false: the PC has sent nothing. `relay` false: a page that has none yet. `tall`: the picture shows it all. */
export const STATES = [
  { name: 'first-start', go: p => p.open(), main: ['Your PC\'s time, on your phone', 'Tools > Phone', 'Show code', 'Paste a code instead', 'Look around with sample data'] },
  { name: 'no-relay-yet', relay: false, go: p => p.open(), main: ['Pairing isn\'t open yet', 'Look around with sample data'], not: ['Paste a code', 'Show code'] },
  { name: 'sample-data', relay: false, go: async p => { await p.open(); await tap(p, 'Look around with sample data'); await p.page.locator('.total').waitFor(); },
    line: 'Tracking · Code · Sample data', main: ['a made-up PC, not yours', '2h 40m'], not: ['ago', 'No update'] },
  { name: 'browser-too-old', init: () => { delete window.DecompressionStream; }, go: p => p.open(), main: ['This browser is too old', 'iOS 16.4'], not: ['Paste a code'] },
  { name: 'code-ran-out', go: async (p, r) => { const c = await r.code(); r.now += 700; await p.open(c.link); await p.page.locator('[role=alert]').waitFor(); }, expect: [404],
    main: ['This code has run out. On the PC, choose Show code for a new one.', 'Paste a code instead'], not: ['Try again'] },
  { name: 'code-already-used', go: async (p, r) => { const c = await r.code(); await r.call('POST', `/v1/p/${c.id}/take`); await p.open(c.link); await p.page.locator('[role=alert]').waitFor(); }, expect: [410],
    main: ['This code was already used. If that wasn\'t a phone of yours, choose Disconnect phones… on the PC, then Show code.'], not: ['Try again'] },
  { name: 'code-met-offline', go: async (p, r) => { const c = await r.code(); await p.open(); await offline(p); await p.page.evaluate(h => { location.hash = h; }, '#p=' + c.code); await p.page.locator('[role=alert]').waitFor(); },
    main: ['This phone is offline.', 'Try again'] },
  { name: 'paste-a-code', go: async p => { await p.open(); await tap(p, 'Paste a code instead'); await p.page.getByLabel('Code or link').fill('no code'); await tap(p, 'Pair'); }, dialog: ['Paste a code', 'It works once.', 'That is not a code.'] },
  { name: 'pair-again', go: async (p, r) => { await p.paired(); await p.open((await r.code()).link); await p.page.locator('dialog').waitFor(); }, dialog: ['Pair with this code?', 'already paired', 'If you choose No, the code stays unused.'] },
  { name: 'waiting-for-the-first-copy', feed: false, go: p => p.paired(), expect: [404], line: 'Waiting for the PC\'s first copy', main: ['Your PC sends its first copy within a few minutes.'] },
  { name: 'today', go: p => p.paired(), tall: true, line: 'Tracking · Code · updated just now', main: ['Wednesday, 23 December', '2h 40m', '58-day streak', 'Top apps today', '7m of 5m · reached'] },
  { name: 'day-before', go: async p => { await p.paired(); await back(p, 1); }, tall: true, main: ['Tuesday, 22 December', 'the day before', 'Top apps'], not: ['streak', 'Limits', 'Top apps today'] },
  { name: 'empty-day', go: async p => { await p.paired(); await back(p, EMPTY); }, main: ['Nothing recorded on this day.'], not: ['By hour', 'Most used'] },
  { name: 'nothing-yet-today', go: changed({ state: 'idle', now: -1, day: { d: HEAD.today, r: [], on: 0 } }), line: 'Paused · you\'re away · updated just now', main: ['Nothing recorded yet today.', '58-day streak'], not: ['By hour'] },
  { name: 'paused', go: changed({ state: 'paused', now: -1, until: HEAD.at + 3000 }), line: 'Paused until 4:55 PM · updated just now', main: ['2h 40m'] },
  { name: 'away', go: changed({ state: 'idle', now: -1 }), line: 'Paused · you\'re away · updated just now' },
  { name: 'without-the-game', go: changed({ game: null, limits: [] }), tall: true, main: ['Top apps today'], not: ['streak', 'Limits', 'Lv '] },
  { name: 'no-longer-shares', go: async (p, r) => { await p.paired(); await r.drop(); await refresh(p); }, expect: [410], line: 'This PC no longer shares with this phone. as of 4:05 PM', main: ['choose Show code on it', 'Paste a code', '2h 40m'] },
  { name: 'clock-went-back', go: changed({ at: HEAD.at - 600 }), line: 'The PC\'s clock went back · as of 4:05 PM', main: ['2h 40m'] },
  { name: 'offline', go: async p => { await p.paired(); await offline(p); await refresh(p); }, line: 'Offline · as of 4:05 PM', main: ['2h 40m'] },
  { name: 'no-relay-answer', go: async p => { await p.paired(); p.cut = 'connectionrefused'; p.wasCut = true; await refresh(p); }, line: 'Can\'t reach the relay · as of 4:05 PM', main: ['2h 40m'] },
  { name: 'newest-wont-open', go: async (p, r) => { await p.paired(); await r.send({ head: '{"v":1' }); await refresh(p); }, line: 'The newest copy could not be read · as of 4:05 PM', main: ['2h 40m'] },
  { name: 'pc-too-new', go: changed({ v: 2 }), line: 'Update this page Time Tracker on the PC is newer than this page.', main: ['Update', '2h 40m'] },
  { name: 'no-update-for-long', go: async p => { await p.paired(); await p.pass(16 * 60); await p.page.locator('.fresh', { hasText: 'No update' }).waitFor(); }, line: 'No update since 4:05 PM', main: ['2h 40m'] },
  { name: 'days-old', go: async p => { await p.paired(); p.cut = 'connectionrefused'; p.wasCut = true; await p.pass(2 * 86400); await refresh(p); }, line: 'Can\'t reach the relay · as of 23 Dec, 4:05 PM', main: ['2h 40m'] },
  { name: 'month-not-here-yet', go: async (p, r) => { await changed({ months: { ...HEAD.months, '2026-12': '00000000' } })(p, r); await back(p, 1); }, first: r => r.head({ months: { ...HEAD.months, '2026-12': '00000000' } }),
    main: ['This month hasn\'t arrived yet.'], not: ['By hour'] },
  { name: 'older-copy-of-a-month', go: async (p, r) => { await p.paired(); await back(p, 1); await r.head({ at: HEAD.at + 60, months: { ...HEAD.months, '2026-12': '00000000' } }); await refresh(p); await p.page.locator('.note').waitFor(); },
    main: ['An earlier copy of this month', 'Tuesday, 22 December', 'By hour'] },
  { name: 'older-months-arriving', first: r => r.head({ more: true, months: { '2026-12': HEAD.months['2026-12'] } }), go: async p => { await p.paired(); await back(p, 23); }, main: ['Older months are still arriving.', 'Monday, 30 November'], not: ['By hour'] },
  { name: 'the-sheet', go: async p => { await p.paired(); await tap(p, 'Phone and PC'); }, dialog: ['Phone and PC', 'System', 'Dark', 'Light'] },
];

/** Brings a fresh phone into a state. */
export async function enter(state, r, p) {
  if (r && state.feed !== false) { await r.send(FEED); if (state.first) await state.first(r); }
  if (state.init) await p.context.addInitScript(state.init);
  await state.go(p, r);
}
