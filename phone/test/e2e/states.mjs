// Every state of the page that PLAN-COMPANION.md, step 3, asks for: how a phone gets there, and what it must say then.
// The tests check them and tools/shots.mjs takes their pictures, so neither can miss one.
import { FEED, HEAD, PICTURED } from './page-kit.mjs';
import { opened } from '../answers.mjs';
import * as m from '../../../site/app/model.js';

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
/** To a tab, then what to tap there. */
const on = (tab, ...taps) => async p => { await p.paired(); await tap(p, tab); await p.page.locator('h1', { hasText: tab }).waitFor(); for (const t of taps) { await p.page.locator('main').getByRole('button', { name: t, exact: true }).click(); await p.page.locator('[aria-pressed=true]', { hasText: t }).waitFor(); } await p.page.locator('main[aria-busy=false]').waitFor(); };
/** The icons come after the numbers. */
const pictured = go => async p => { await go(p); await p.page.locator('.face canvas').first().waitFor(); };
const offline = async p => { p.cut = 'internetdisconnected'; p.wasCut = true; await p.context.setOffline(true); };

const copied = async p => { await p.paired(); await tap(p, 'Copy code'); await p.page.getByText('Copied. It works once').waitFor(); };
/** The browser's offer to install, as Chrome on Android makes it. */
const offered = p => p.page.evaluate(() => { const e = new Event('beforeinstallprompt', { cancelable: true }); e.prompt = () => {}; e.userChoice = Promise.resolve({}); dispatchEvent(e); });

/** name, go(phone, relay), then what is said: `line` at the top (exact), `main` (each somewhere), `not` (nowhere).
 *  `feed` false: the PC has sent nothing. `icons`: it sends icons, too. `relay` false: a page that has none yet. `standalone`: an iPhone, see page-kit.mjs. `tall`: the picture shows it all. */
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
  { name: 'today-with-icons', icons: true, go: pictured(p => p.paired()), tall: true, line: 'Tracking · Code · updated just now', main: ['2h 40m', 'Top apps today'] },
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
  { name: 'the-sheet', first: r => r.head({ app: '2026.12.23' }), go: async p => { await p.paired(); await tap(p, 'Phone and PC'); }, dialog: ['Phone and PC', 'Paired since\n23 December 2026', 'Last update\n4:05 PM, just now', 'The PC\'s day starts at\n4 AM', 'Time Tracker on the PC\n2026.12.23', 'System', 'Dark', 'Light', 'Unpair this phone…'] },
  { name: 'unpair', go: async p => { await p.paired(); await tap(p, 'Phone and PC'); await tap(p, 'Unpair this phone…'); }, dialog: ['Unpair this phone?', 'on this phone only', 'Disconnect phones…', 'Turn off…'] },
  { name: 'history-7-days', go: on('History'), tall: true, main: ['17 – 23 December', '36h 59m\nin total', '5h 17m\na day', '6h 03m less than the 7 days before', '18 Dec · 8h 02m', 'Wednesday, 23 Dec', 'so far'], not: ['Older months'] },
  { name: 'history-30-days', go: on('History', '30 days'), tall: true, main: ['24 November – 23 December', '176h 06m', '15h 41m more than the 30 days before', 'Tuesday, 24 Nov'] },
  { name: 'history-all-time', go: on('History', 'All time'), tall: true, main: ['20 August – 23 December', '582h 53m', '4h 37m\na day', '9 Nov · 51h 29m', 'Show more days'], not: ['before', 'more than', 'less than'] },
  { name: 'history-another-month', go: async p => { await on('History')(p); for (let i = 0; i < 2; i++) await tap(p, 'The month before'); await p.page.locator('.month', { hasText: 'October' }).waitFor(); await tap(p, 'The month before'); await p.page.locator('.month', { hasText: 'September' }).waitFor(); }, main: ['September'] },
  { name: 'history-older-months-arriving', first: r => r.head({ more: true, months: { '2026-12': HEAD.months['2026-12'] } }), go: async p => { await on('History', 'All time')(p); await tap(p, 'The month before'); }, main: ['Older months are still arriving.'] },
  { name: 'history-a-month-missing', first: r => r.head({ months: { ...HEAD.months, '2026-11': '00000000' } }), go: on('History', '30 days'), main: ['November hasn\'t arrived yet: the numbers here are without it.', '24 November – 23 December'], not: ['the 30 days before'] },
  { name: 'history-nothing-yet', first: r => r.head({ first: null, state: 'none', now: -1, months: {}, day: { d: HEAD.today, r: [], on: 0 }, game: null, limits: [] }), go: on('History'), main: ['Nothing yet. Use your PC and apps will show up here.'], not: ['Days', 'in total', 'M\nT\nW'] },
  { name: 'apps', go: on('Apps'), tall: true, main: ['17 – 23 December', 'vs the 7 days before', 'Work · 41%', '▼ 6h 18m', '(not tracked)'] },
  { name: 'apps-with-icons', icons: true, go: pictured(on('Apps')), tall: true, main: ['17 – 23 December', 'Work · 41%', '▼ 6h 18m', '(not tracked)'] },
  { name: 'sites-with-icons', icons: true, go: pictured(on('Apps', 'Sites', '30 days')), main: ['YouTube', 'GitHub', 'example.com'] },
  { name: 'games-with-icons', icons: true, go: pictured(on('Apps', 'Games')), main: ['Star Miner', 'Tidepool'] },
  { name: 'an-app-with-icons', icons: true, go: async p => { await pictured(on('Apps'))(p); await p.page.locator('.rows button').first().click(); await p.page.locator('.whose .face').waitFor(); }, main: ['15h 17m', 'Work · 41% of the time'] },
  { name: 'apps-all-time', go: on('Apps', 'All time'), tall: true, main: ['323h 00m', 'Work · 55%'], not: ['▲', '▼'] },
  { name: 'apps-categories', go: on('Apps', 'Categories'), main: ['Work', 'Deep work', 'Garden'], not: ['Google Chrome'] },
  { name: 'apps-sites', go: on('Apps', 'Sites', '30 days'), main: ['YouTube'], not: ['%', '▲', 'Work'] },
  { name: 'apps-games', go: on('Apps', 'Games'), main: ['Star Miner', 'Tidepool'], not: ['Steam', '%', '▲'] },
  { name: 'apps-no-sites', first: r => r.head({ day: { ...HEAD.day, s: undefined } }), go: on('Apps', 'Sites', 'Today'), main: ['No websites in this period.'] },
  { name: 'an-app', go: async p => { await on('Apps')(p); await p.page.locator('.rows button').first().click(); await p.page.locator('h1', { hasText: 'Code' }).waitFor(); }, tall: true, main: ['15h 17m', 'Work · 41% of the time', '▼ 6h 18m'], not: ['Google Chrome'] },
  { name: 'progress', go: on('Progress'), tall: true, main: ['Elite Code Wizard', '71,726 of 74,200 XP · 2,474 to go', '+502 XP today', '58 days', 'New quests in 11h 55m', 'Latest badges · 143 earned', 'Shortest Day', '582h', 'Lv 60', '20 Aug'] },
  { name: 'progress-every-tier', first: r => r.head({ game: { ...HEAD.game, left: -1, next: undefined, recent: HEAD.game.recent.map((b, i) => ({ ...b, tier: i + 1, name: ['Bronze', 'Silver', 'Gold', 'Platinum', 'Diamond', 'Master', 'Legend', 'Special'][i], art: ['nightowl', 'space', 'none', 'touchgrass', 'marathon', 'none', 'siesta', 'earlybird'][i] })) } }), go: on('Progress'), tall: true, main: ['Legend'], not: ['New quests', 'Next reward'] },
  { name: 'progress-a-badge', go: async p => { await on('Progress')(p); await p.page.locator('.medals button').nth(5).click(); }, dialog: ['Level Up', 'Reach level 50', 'Gold · 11 Dec'] },
  { name: 'iphone-hand-over', standalone: false, go: p => p.paired(), tall: true, main: ['Put it on your Home Screen', 'Copy code', 'then Add to Home Screen', 'works once, for ten minutes', 'Stay in Safari', '2h 40m'], not: ['Forget the key here'] },
  { name: 'iphone-code-copied', standalone: false, go: copied, main: ['Copied. It works once, for ten minutes.', 'Copy code', 'Forget the key here', 'Stay in Safari'] },
  { name: 'iphone-code-not-stored', standalone: false, go: async p => { await p.paired(); await offline(p); await tap(p, 'Copy code'); await p.page.getByText('That code will not work').waitFor(); }, main: ['This phone is offline. That code will not work: it could not be stored online.'] },
  { name: 'iphone-time-over', standalone: false, go: async p => { await copied(p); await p.pass(11 * 60); await p.page.getByText('Choose Show code on the PC').waitFor(); }, main: ['The time for that is over.', 'Forget the key here', 'Stay in Safari', '2h 40m'], not: ['Copy code', 'Copied'] },
  { name: 'iphone-forget', standalone: false, go: async p => { await copied(p); await tap(p, 'Forget the key here'); }, dialog: ['Forget the key here?', 'the app keeps it'] },
  { name: 'iphone-forgotten', standalone: false, go: async p => { await copied(p); await tap(p, 'Forget the key here'); await tap(p, 'Forget'); await p.page.locator('.calm').waitFor(); }, main: ['Safari has forgotten the key. Open Time Tracker from your Home Screen.'] },
  { name: 'iphone-app-first-start', standalone: true, go: p => p.open(), main: ['It opens in Safari: tap Copy code there.', 'Paste', 'Type or paste it yourself'], not: ['Paste a code instead'] },
  { name: 'iphone-app-pair-again', standalone: true, go: async (p, r) => { await p.paired(); await r.drop(); await refresh(p); }, expect: [410], main: ['tap Copy code there, then Paste here', '2h 40m'], not: ['Paste a code'] },
  { name: 'iphone-sheet', standalone: false, go: async p => { await p.paired(); await tap(p, 'Stay in Safari'); await tap(p, 'Phone and PC'); }, dialog: ['To have it on your Home Screen: choose Show code on the PC', 'gone after a week', 'Forget the key here…'] },
  { name: 'android-install', go: async p => { await p.paired(); await offered(p); await p.page.getByRole('button', { name: 'Install' }).waitFor(); }, main: ['Put it on your Home Screen, like any other app.', 'Install'] },
  { name: 'progress-without-the-game', first: r => r.head({ game: null }), go: on('Progress'), main: ['Not here right now'], not: ['Lv '] },
];

/** Brings a fresh phone into a state. */
export async function enter(state, r, p) {
  if (r && state.feed !== false) { await r.send(state.icons ? PICTURED : FEED); if (state.first) await state.first(r); }
  if (state.init) await p.context.addInitScript(state.init);
  await state.go(p, r);
}
