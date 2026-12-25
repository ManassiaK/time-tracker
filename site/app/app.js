// The page: what is on show, and when to ask for more. The feed is feed.js, the numbers model.js, the screens screens.js.
import { HAS_RELAY, RELAY } from './config.js';
import { unb64url } from './crypto.js';
import { browserStore, codeId, codeIn, createFeed, createSample } from './feed.js';
import * as m from './model.js';
import * as s from './screens.js';
import * as v from './views.js';

const ROUND = 60, TICK = 15;                       // seconds: how often to ask, how often the age is written again
// The ids of the last codes this phone met or made itself: none is met again. An id opens nothing.
const MET = 'time-tracker-phone-code';
const met = () => { try { return (localStorage.getItem(MET) || '').split(' '); } catch { return []; } };
const remember = id => { try { localStorage.setItem(MET, [id, ...met().filter(x => x && x !== id)].slice(0, 20).join(' ')); } catch { /* then it is asked again */ } };
// On an iPhone or iPad the Home Screen app has a storage of its own: a Safari tab (TAB) pairs and hands over to it (HOME).
const APPLE = typeof navigator.standalone === 'boolean', TAB = APPLE && !navigator.standalone, HOME = APPLE && navigator.standalone;

let feed, source;                                  // the paired feed, and what is on show: it or the sample
let frame = null;                                  // views.js's frame while numbers are on show, null on the first start
/** Where the user is. day, month: null is today's, whatever day that becomes; span: History's period, period: that of Apps; app: the
 *  one whose page is open; rows: how much of a long list. A copy lies with each step in the browser's history, for "back". */
const START = { screen: 'today', day: null, whole: false, span: '7', month: null, kind: 'apps', period: '7', app: null, rows: 40 };
let at = START;
let data = null, months = {}, drawn = [];          // model.js's data, how each month is, and what the screen was drawn from
let busy = false, turn = 0;
let pictures = new Map(), shelves = {};            // the icons, see `fetchPictures`, and the blobs they came in
let install = null, worker = null;                 // the browser's own offer to install, and the service worker's registration
let hint = null;                                   // what the hand-over has to say

// ---- drawing
const dayShown = () => at.day || data.head.today, monthShown = () => at.month || data.head.today.slice(0, 7);

/** The months the screen needs: '2026-11'. */
function needed(head) {
  if (at.screen === 'today') return m.monthsOf(head, ...m.around(at.day || head.today));
  if (at.screen === 'apps') return m.monthsOf(head, ...m.needs(head, at.period));
  if (at.screen !== 'history') return [];
  const months = m.monthsOf(head, ...m.needs(head, at.span)), { month } = at;
  return month && (head.months || {})[month] && !months.includes(month) ? [month, ...months] : months;
}

/** Gets what the screen needs, then draws it. What takes a moment is not waited for with an empty page. */
async function load() {
  const mine = ++turn, from = source, { head } = from;
  if (!head) { data = null; draw(); return; }
  const before = data, wanted = needed(head);
  /** Draws with what is here. Names not here yet are undefined, names that did not come null. */
  const drawWith = (names, states) => {
    data = { head: from.head, names, months: {}, pictures }; months = states;
    for (const ym of Object.keys(states)) if (states[ym].json) data.months[ym] = states[ym].json;
    draw();
  };
  const slow = setTimeout(() => { if (mine === turn) drawWith(before ? before.names : undefined, Object.fromEntries(wanted.map(ym => [ym, months[ym] || { state: 'loading' }]))); }, 150);
  const [names, ...got] = await Promise.all([from.names(), ...wanted.map(ym => from.month(ym))]);
  clearTimeout(slow);
  if (mine !== turn || from !== source) return;
  drawWith(names.json || null, Object.fromEntries(wanted.map((ym, i) => [ym, got[i]])));
  fetchPictures();
}

/** The icons of apps ('a' and the id) and websites ('s' and the name in small letters): { image, plate }. An extra: the numbers are
 *  on show before they are asked for, and what has none shows its letter. They are kept unpacked, because a canvas is drawn at
 *  once: an image element would flicker at every new drawing, and need an address that the page's policy forbids. */
async function fetchPictures() {
  const from = source, keys = Object.keys((from.head && from.head.icons) || {});
  const got = await Promise.all(keys.map(key => from.icons(key))), next = {};
  await Promise.all(keys.map(async (key, i) => {
    const { json } = got[i], was = shelves[key];
    next[key] = !json || (was && was.json === json) ? was : { json, pictures: await unpacked(json) };
  }));
  if (from !== source || (keys.length === Object.keys(shelves).length && keys.every(key => next[key] === shelves[key]))) return;
  shelves = next; pictures = new Map();
  for (const shelf of Object.values(next)) if (shelf) for (const [key, picture] of shelf.pictures) pictures.set(key, picture);
  if (data) { data = { ...data, pictures }; draw(); }
}
async function unpacked(json) {
  const all = [...Object.entries(json.apps || {}).map(([id, icon]) => ['a' + id, icon]), ...Object.entries(json.sites || {}).map(([name, icon]) => ['s' + name.toLowerCase(), icon])];
  const some = await Promise.all(all.map(async ([key, icon]) => {
    try { return [key, { image: await createImageBitmap(new Blob([unb64url(icon[1])], { type: 'image/png' })), plate: icon[0] }]; } catch { return null; }
  }));
  return some.filter(Boolean);
}
/** Another PC, or the sample: its icons are not the last one's. */
function noPictures() { pictures = new Map(); shelves = {}; }

function draw() {
  if (!frame) {
    frame = v.frame({ refresh: () => refresh(true), settings, go: tab, back: () => history.back() });
    drawn = [];
    show(frame.root);
  }
  line();
  const now = [JSON.stringify(at), hint, source.hand, !!install, source, source.problem, data && data.head, data && data.names, pictures, ...Object.keys(months).flatMap(ym => [months[ym].state, months[ym].json])];
  if (now.length === drawn.length && now.every((x, i) => x === drawn[i])) return;      // nothing new: leave the page alone
  drawn = now;
  const { activeElement: held } = document, focus = held && held.id, inside = frame.main.contains(held);
  frame.main.setAttribute('aria-busy', String(data ? data.names === undefined || Object.values(months).some(x => x.state === 'loading') : !source.problem));
  frame.main.textContent = '';
  frame.main.append(...notes(), ...content());
  const again = focus && document.getElementById(focus);
  if (again || inside) (again && !again.disabled ? again : frame.title).focus({ preventScroll: true });
}

/** The top line, written again as time passes. */
function line() {
  if (!frame) return;                                    // a code can come before the first drawing
  const { problem, age, sample } = source, { head } = source;
  const top = m.topLine({ head, names: data && data.names }, { problem, age, sample });
  const fresh = head && !problem && (sample || !/^No update/.test(top.text));
  const { screen } = at, inner = screen === 'apps' && at.app;
  frame.set({ screen, top, busy, inner, news: !!(worker && worker.waiting), mood: !fresh ? '' : head.state === 'active' ? 'on' : head.state === 'idle' || head.state === 'paused' ? 'away' : '',
    name: screen === 'today' && data ? m.dayTitle(data.head, dayShown()) : inner && data && data.names ? m.appName(data, at.app) : v.SCREENS.find(([key]) => key === screen)[1] });
  const left = document.getElementById('left');
  if (left && data && data.head.game) left.textContent = v.whole(questsLeft() || '');
}
const questsLeft = () => m.questsLeft(data.head.game.left, source.sinceStored || 0);

function notes() {
  if (source.sample) return [v.note('Sample data: a made-up PC, not yours.', HAS_RELAY ? 'Pair this phone' : 'Close', first)];
  if (source.problem === 'gone') return [HOME ? v.empty('Pair again?', 'To see this PC again, choose Show code on it (Tools > Phone) and open the code with the camera. It opens in Safari: tap Copy code there, then Paste here.', 'Paste', pasteHere)
    : v.empty('Pair again?', 'To see this PC again, choose Show code on it (Tools > Phone), then open that code here.', 'Paste a code', paste)];
  if (source.problem === 'version') return [v.empty('Update this page', 'Time Tracker on the PC is newer than this page.', 'Update', renew)];
  if (at.screen !== 'today') return [];
  if (source.hand) return [v.handOver({ how: source.hand, hint, copy: copyCode, forget: leaveSafari, stay: () => { hint = null; feed.stay(); addressed(); draw(); } })];
  if (install && at.fresh) return [v.note('Put it on your Home Screen, like any other app.', 'Install', installIt)];
  return [];
}

function content() {
  if (!data) return [waiting()].filter(Boolean);
  const { screen, app } = at, { head } = data;
  if (screen === 'progress') return s.progress({ data, left: head.game && questsLeft(), tell: b => v.badge(s.medal(b), b.name, b.text, m.badgeText(b, head.today)) });
  if (screen === 'history') return s.history({ data, months, key: at.span, ym: monthShown(), shown: at.rows, more, pick: span => go({ span, rows: START.rows }, false),
    turn: month => go({ month }, false), open: day => go({ screen: 'today', day: day === head.today ? null : day, whole: false }) });
  if (screen === 'apps' && app) return s.app({ data, months, id: app, key: at.period, pick: period => go({ period, rows: START.rows }, false) });
  if (screen === 'apps') return s.apps({ data, months, kind: at.kind, key: at.period, shown: at.rows, more, pickKind: kind => go({ kind, rows: START.rows }, false), pick: period => go({ period, rows: START.rows }, false),
    open: id => go({ app: id }) });
  if (data.names === undefined) return [v.empty('Opening…', 'Getting the names of your apps.')];
  const day = dayShown(), ym = day.slice(0, 7), month = months[ym], isToday = day === head.today;
  const older = !isToday && !month && head.more;                             // not named by the PC yet: it sends the newest first
  return [older && v.note('Older months are still arriving.', null, null, true),
    ...s.day({ data, day, whole: at.whole, show: d => go({ day: d >= head.today ? null : d, whole: false }, false), more: isToday ? () => go({ screen: 'apps', kind: 'apps', period: 'today', app: null, rows: START.rows }) : () => go({ whole: true }, false),
      state: isToday ? 'ok' : month ? month.state : older ? 'missing' : 'ok', age: month && month.age })].filter(Boolean);
}

/** Paired, and not one copy yet. */
function waiting() {
  const { problem } = source;
  if (problem === 'gone' || problem === 'version') return null;               // the note has said it
  if (problem === 'offline') return v.empty('Paired', 'The numbers show here as soon as this phone is online.');
  if (problem === 'relay') return v.empty('Paired', 'The numbers show here as soon as the relay answers. This page asks again every minute.');
  if (problem === 'unread') return v.empty('That copy doesn\'t open', 'The PC\'s copy arrived, but this phone can\'t read it. The next one may do better; if not, choose Show code on the PC and pair again.');
  if (problem === 'waiting') return v.empty('Paired', 'Your PC sends its first copy within a few minutes. Leave Time Tracker running there; this page looks again every minute.');
  return v.empty('Paired', 'Looking for the PC\'s copy…');
}

/** The page itself. Dialogs lie beside it, so one that is open stays when the page behind it changes. */
function show(root) { const page = document.getElementById('page'); page.textContent = ''; page.append(root); }

// ---- moving about
/** To another place. `step` false: the same page changed, which "back" doesn't undo. */
function go(change, step = true) {
  if (step) history.replaceState({ ...at, y: scrollY }, '');
  at = { ...at, ...change };
  history[step ? 'pushState' : 'replaceState'](at, '');
  if (step) scrollTo(0, 0);
  return load();
}
/** The bar at the bottom. The tab one is on leads to its beginning. */
function tab(screen) {
  const change = { screen, day: null, whole: false, month: null, app: null, rows: START.rows };
  if (screen === at.screen && !at.app) { scrollTo(0, 0); go(change, false); } else go(change);
}
const more = () => go({ rows: at.rows + 100 }, false);

/** Back, or forward: to the place that was left, as far down as it was, with the focus on what had led away from it. */
async function returned({ state }) {
  if (!frame || !state || !state.screen) return;
  const open = document.querySelector('dialog'), left = at, { y = 0, ...place } = state;
  if (open) open.close();
  at = { ...START, ...place };
  await load();
  scrollTo(0, y);
  const from = document.getElementById(at.screen === 'history' ? 'd' + left.day : 'a' + left.app);
  if (from) from.focus({ preventScroll: true });
}

// ---- installing, and a newer version of the page
async function installIt() { const offer = install; install = null; if (offer) { offer.prompt(); await offer.userChoice.catch(() => null); } draw(); }

/** The service worker keeps the page for a start without a connection. Its address is the only one this page ever makes a
 *  script address of, whatever it is asked for. */
async function keepPage() {
  if (!navigator.serviceWorker) return;
  const name = './sw.js', only = window.trustedTypes && trustedTypes.createPolicy('worker', { createScriptURL: () => name });
  worker = await navigator.serviceWorker.register(only ? only.createScriptURL(name) : name, { updateViaCache: 'none' }).catch(() => null);
  if (!worker) return;
  const watch = next => { if (next) next.addEventListener('statechange', line); };
  watch(worker.installing); worker.addEventListener('updatefound', () => watch(worker.installing));
  line();
}
/** Looks for a newer page: the browser does so by itself when the page is opened, which an app that stays open never is. */
let looked = Date.now();
function lookForNewer() { if (worker && Date.now() - looked > 3600 * 1000) { looked = Date.now(); worker.update().catch(() => null); } }

/** To the newer page. */
async function renew() {
  if (!worker) { location.reload(); return; }
  if (!worker.waiting) await worker.update().catch(() => null);
  const coming = worker.waiting || worker.installing, STEPS = ['installing', 'installed', 'activating', 'activated'];
  const until = step => new Promise(done => { const look = () => { if (coming.state === 'redundant') done(false); else if (STEPS.indexOf(coming.state) >= STEPS.indexOf(step)) done(true); }; coming.addEventListener('statechange', look); look(); });
  if (!coming || (coming === worker.installing && !await until('installed'))) { await v.ask('No newer page yet', 'This is the newest one there is right now. A new one can take a few minutes to get here.', 'Close'); return; }
  const there = until('activated');
  coming.postMessage('update');
  if (await there) location.reload();
}

// ---- from Safari to the Home Screen app
/** A code of this phone's own on the clipboard, for the Home Screen app to paste. It also goes into the address, which the
 *  app may start with; the page itself never takes it. */
async function copyCode() {
  const made = feed.offer();
  if (!made) { hint = null; draw(); return; }
  const { code, done } = made, copied = navigator.clipboard ? navigator.clipboard.writeText(code).then(() => true, () => false) : Promise.resolve(false);
  history.replaceState(history.state, '', '#p=' + code);
  hint = 'Making a code…'; draw();
  remember(await codeId(code));
  const got = await done;
  hint = !got.ok ? got.text : await copied ? 'Copied. It works once, for ten minutes.' : 'The code could not be copied. Mark and copy it yourself: ' + code;
  draw();
}
async function leaveSafari() {
  if (!await v.ask('Forget the key here?', 'Do this once the Home Screen app shows your numbers. Safari then forgets this PC; the app keeps it.', 'Forget', 'Cancel')) return;
  await forget('Safari has forgotten the key. Open Time Tracker from your Home Screen.');
}
const forget = async calm => { hint = null; await feed.forget(); addressed(); first({ calm }); };

/** What the cog shows. */
async function settings() {
  const { head, age, sample } = source, { paired } = feed, rows = [];
  if (sample) rows.push(['Sample data', 'a made-up PC']); else rows.push(['Paired since', m.pairedText(paired, -new Date(paired * 1000).getTimezoneOffset())]);
  if (head && age) rows.push(['Last update', m.updatedText(head, age)]);
  if (head) rows.push(['The PC\'s day starts at', m.hourLabel(head.dayStart)]);
  if (head && head.app) rows.push(['Time Tracker on the PC', head.app]);
  const standing = HOME || matchMedia('(display-mode: standalone)').matches, more = [];
  if (worker && worker.waiting) more.push({ key: 'renew', text: 'A new version of this page is here.', button: 'Update' });
  if (install) more.push({ key: 'install', text: 'Put it on your Home Screen, like any other app.', button: 'Install' });
  else if (TAB && !source.hand && !sample) more.push({ text: 'To have it on your Home Screen: choose Show code on the PC, open the code here, and follow the steps. In Safari a pairing can be gone after a week without a visit.' });
  else if (!standing && !APPLE && navigator.maxTouchPoints > 0) more.push({ text: 'To have it on your Home Screen, choose Add to Home screen in your browser\'s menu.' });
  const what = await v.sheet({ look: self.look, rows, more, unpair: !sample && (TAB ? 'Forget the key here…' : 'Unpair this phone…') });
  if (what === 'renew') await renew();
  if (what === 'install') await installIt();
  if (what === 'unpair') await unpair();
}
async function unpair() {
  if (!await v.ask(TAB ? 'Forget the key here?' : 'Unpair this phone?', 'Its key and the numbers kept here are deleted, on this phone only. The PC goes on as before: to cut every phone off choose Disconnect phones… there, and to stop sharing choose Turn off… (Tools > Phone).'
    + (HOME ? ' Safari may still hold this pairing. Open the page in Safari and choose Forget the key here.' : ''), TAB ? 'Forget' : 'Unpair', 'Cancel')) return;
  await forget();
}

async function refresh(asked) {
  if (!source || busy) return;
  const from = source;
  busy = asked; line();
  await from.refresh(asked);
  busy = false;
  if (from === source) await load();
}

// ---- pairing
/** The first start, and what became of a code on it. */
function first(more = {}) {
  source = null; frame = null; data = null; months = {}; at = START; turn++;
  if (feed.paired) { use(feed); return; }
  show(v.pair({ canPair: HAS_RELAY, home: HOME, busy: false, paste: HOME ? pasteHere : paste, byHand: paste, sample, ...(more instanceof Event ? {} : more) }));
}
const use = (what, place) => {
  source = what; frame = null; data = null; months = {}; at = { ...START, ...place }; noPictures();
  history.replaceState(at, '');
  return load().then(() => refresh(true));
};

async function sample() {
  const made = createSample();
  try { await made.start(); } catch { first({ trouble: 'The sample data could not be loaded.' }); return; }
  await use(made);
}

async function paste() { const code = await v.askCode(codeIn); if (code) await take(code); }
/** The code that Safari copied, on one tap; where the clipboard may not be read or holds something else, by hand. */
async function pasteHere() {
  const text = await (navigator.clipboard && navigator.clipboard.readText ? navigator.clipboard.readText() : Promise.reject()).catch(() => ''), code = codeIn(text);
  if (code) await take(code); else await paste();
}

/** A code that the page was opened with. One that was met before is not met again: the address of a Home Screen app, or of a tab
 *  that comes back, can hold it for good. */
let opened = null;                                 // its id
async function meet(code) {
  if (!HAS_RELAY || !code) return;
  opened = await codeId(code);
  if (!met().includes(opened)) await take(code);
}

async function take(code) {
  const paired = feed.paired !== null, id = await codeId(code);
  if (paired && feed.problem !== 'gone' && !await v.ask('Pair with this code?', 'This phone is already paired. A new pairing replaces the old one and the numbers kept here. If you choose No, the code stays unused.', 'Pair', 'No')) { remember(id); return; }
  if (!paired) first({ busy: true }); else { busy = true; line(); }
  const got = await feed.pair(code), again = got.why === 'offline' || got.why === 'relay';     // never got there: the code is as good as before
  if (!again) remember(id);
  busy = false; line();
  if (got.ok) {
    if (opened) remember(opened);               // also when it was a pasted one that paired: the one in the address has no use any more
    hint = null; await use(feed, { fresh: true });
    return;
  }
  if (!paired) first({ trouble: got.text, retry: again ? () => take(code) : null });
  else if (await v.ask('Not paired', got.text, again ? 'Try again' : 'Close', again && 'Close') && again) await take(code);
}

/** The code in the address, taken out of it. */
function addressed() {
  const code = codeIn(location.hash.startsWith('#p=') ? location.hash : '');
  if (location.hash) history.replaceState(history.state, '', location.pathname + location.search);
  return code;
}

// ---- a pull down from the top
function pulling() {
  const NEEDED = 72;
  let from = null, pull = 0;
  const mark = v.el('div', { class: 'pull', 'aria-hidden': 'true' }, v.icon('refresh'));
  document.body.append(mark);
  const move = (px, held) => { pull = px; mark.classList.toggle('held', held); mark.style.transform = px > 0 ? `translateY(${Math.min(px, 1.4 * NEEDED) - 44}px) rotate(${px * 2}deg)` : ''; };
  addEventListener('touchstart', e => { from = frame && e.touches.length === 1 && !document.querySelector('dialog') ? e.touches[0].clientY : null; }, { passive: true });
  addEventListener('touchmove', e => {
    if (from === null) return;
    const px = (e.touches[0].clientY - from) / 2;
    if (px < 0 || scrollY > 0) { from = null; move(0, false); } else move(px, true);
  }, { passive: true });
  const end = () => { if (from !== null && pull >= NEEDED) refresh(true); from = null; move(0, false); };
  addEventListener('touchend', end); addEventListener('touchcancel', () => { from = null; move(0, false); });
}

// ---- start
async function start() {
  if (window.top !== window.self) { document.body.textContent = ''; return; }              // never inside another page
  if (typeof DecompressionStream !== 'function' || !globalThis.crypto || !crypto.subtle) { show(v.tooOld()); return; }
  const code = addressed();
  if (APPLE) document.querySelector('link[rel=manifest]').href = 'manifest-ios.webmanifest';      // without a start address: the app then starts at this one
  addEventListener('beforeinstallprompt', e => { e.preventDefault(); install = e; if (frame) draw(); });
  addEventListener('appinstalled', () => { install = null; if (frame) draw(); });
  feed = createFeed({ relay: RELAY, store: browserStore(), tab: TAB });
  let here = feed.start();
  addEventListener('hashchange', () => { const next = addressed(); here = here.then(() => meet(next)); });      // one code after the other
  await here;
  pulling();
  if (feed.paired !== null) use(feed, history.state); else first();
  await (here = here.then(() => meet(code)));
  keepPage();
  history.scrollRestoration = 'manual';
  addEventListener('popstate', returned);
  const visible = () => document.visibilityState === 'visible';
  document.addEventListener('visibilitychange', () => { if (visible()) { lookForNewer(); refresh(true); } });
  setInterval(() => { if (visible()) refresh(false); }, ROUND * 1000);
  setInterval(() => { if (visible()) line(); }, TICK * 1000);
}
start();
