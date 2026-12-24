// The page: what is on show, and when to ask for more. The feed is feed.js, the numbers model.js, the elements views.js.
import { HAS_RELAY, RELAY } from './config.js';
import { browserStore, codeId, codeIn, createFeed, createSample } from './feed.js';
import * as m from './model.js';
import * as v from './views.js';

const ROUND = 60, TICK = 15;                       // seconds: how often to ask, how often the age is written again
const MET = 'time-tracker-phone-code';             // the id of the last code met at a start; ids of used codes open nothing

let feed, source;                                  // the paired feed, and what is on show: it or the sample
let frame = null;                                  // views.js's frame while numbers are on show, null on the first start
let screen = 'today', shown = null;                // the tab, and the day on it (null: today, whatever day that becomes)
let data = null, months = {}, drawn = [];          // model.js's data, how each month is, and what the screen was drawn from
let busy = false, turn = 0;

// ---- drawing
const dayShown = () => shown || data.head.today;

/** Gets what the screen needs, then draws it. What takes a moment is not waited for with an empty page. */
async function load() {
  const mine = ++turn, from = source, { head } = from;
  if (!head) { data = null; draw(); return; }
  const before = data, wanted = m.monthsOf(head, ...m.around(shown || head.today));
  /** Draws with what is here. Names not here yet are undefined, names that did not come null. */
  const drawWith = (names, states) => {
    data = { head: from.head, names, months: {} }; months = states;
    for (const ym of Object.keys(states)) if (states[ym].json) data.months[ym] = states[ym].json;
    draw();
  };
  const slow = setTimeout(() => { if (mine === turn) drawWith(before ? before.names : undefined, Object.fromEntries(wanted.map(ym => [ym, months[ym] || { state: 'loading' }]))); }, 150);
  const [names, ...got] = await Promise.all([from.names(), ...wanted.map(ym => from.month(ym))]);
  clearTimeout(slow);
  if (mine === turn && from === source) drawWith(names.json || null, Object.fromEntries(wanted.map((ym, i) => [ym, got[i]])));
}

function draw() {
  if (!frame) {
    frame = v.frame({ refresh: () => refresh(true), settings: () => v.sheet(self.look), go });
    drawn = [];
    show(frame.root);
  }
  line();
  const now = [screen, data && dayShown(), source, source.problem, data && data.head, data && data.names, ...Object.keys(months).flatMap(ym => [months[ym].state, months[ym].json])];
  if (now.length === drawn.length && now.every((x, i) => x === drawn[i])) return;      // nothing new: leave the page alone
  drawn = now;
  const focus = document.activeElement && document.activeElement.id;
  frame.main.setAttribute('aria-busy', String(data ? data.names === undefined || Object.values(months).some(x => x.state === 'loading') : !source.problem));
  frame.main.textContent = '';
  frame.main.append(...notes(), ...content());
  const again = focus && document.getElementById(focus);
  if (again) (again.disabled ? frame.title : again).focus({ preventScroll: true });
}

/** The top line, written again as time passes. */
function line() {
  if (!frame) return;                                    // a code can come before the first drawing
  const { problem, age, sample } = source, { head } = source;
  const top = m.topLine({ head, names: data && data.names }, { problem, age, sample });
  const fresh = head && !problem && (sample || !/^No update/.test(top.text));
  frame.set({ screen, top, busy, mood: !fresh ? '' : head.state === 'active' ? 'on' : head.state === 'idle' || head.state === 'paused' ? 'away' : '',
    name: screen === 'today' && data ? m.dayTitle(data.head, dayShown()) : v.SCREENS.find(s => s[0] === screen)[1] });
}

function notes() {
  if (source.sample) return [v.note('Sample data: a made-up PC, not yours.', HAS_RELAY ? 'Pair this phone' : 'Close', first)];
  if (source.problem === 'gone') return [v.empty('Pair again?', 'To see this PC again, choose Show code on it (Tools > Phone), then open that code here.', 'Paste a code', paste)];
  if (source.problem === 'version') return [v.empty('Update this page', 'Time Tracker on the PC is newer than this page.', 'Update', () => location.reload())];
  return [];
}

function content() {
  if (!data) return [waiting()].filter(Boolean);
  if (screen !== 'today') return [v.empty(v.SCREENS.find(s => s[0] === screen)[1], 'This screen is still being built.')];
  if (data.names === undefined) return [v.empty('Opening…', 'Getting the names of your apps.')];
  const day = dayShown(), ym = day.slice(0, 7), month = months[ym], isToday = day === data.head.today;
  const older = !isToday && !month && data.head.more;                         // not named by the PC yet: it sends the newest first
  return [older && v.note('Older months are still arriving.', null, null, true),
    ...v.day({ data, day, go, show: showDay, state: isToday ? 'ok' : month ? month.state : older ? 'missing' : 'ok', age: month && month.age })].filter(Boolean);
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
function go(to) {
  screen = to; if (to === 'today') shown = null;
  scrollTo(0, 0); load();
}
function showDay(day) { shown = day >= data.head.today ? null : day; load(); }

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
  source = null; frame = null; data = null; months = {}; shown = null; screen = 'today'; turn++;
  if (feed.paired) { use(feed); return; }
  show(v.pair({ canPair: HAS_RELAY, busy: false, paste, sample, ...(more instanceof Event ? {} : more) }));
}
const use = what => { source = what; frame = null; data = null; months = {}; shown = null; return load().then(() => refresh(true)); };

async function sample() {
  const made = createSample();
  try { await made.start(); } catch { first({ trouble: 'The sample data could not be loaded.' }); return; }
  await use(made);
}

async function paste() { const code = await v.askCode(codeIn); if (code) await take(code); }

/** A code that the page was opened with. The last one met is not met again: the address of a Home Screen app, or of a tab that
 *  comes back, can hold it for good. */
async function meet(code) {
  if (!HAS_RELAY || !code) return;
  const id = await codeId(code);
  let last = null; try { last = localStorage.getItem(MET); } catch { /* then it is asked again */ }
  if (id !== last) await take(code);
}

async function take(code) {
  const paired = feed.paired !== null, id = await codeId(code), met = () => { try { localStorage.setItem(MET, id); } catch { /* as above */ } };
  if (paired && feed.problem !== 'gone' && !await v.ask('Pair with this code?', 'This phone is already paired. A new pairing replaces the old one and the numbers kept here. If you choose No, the code stays unused.', 'Pair', 'No')) { met(); return; }
  if (!paired) first({ busy: true }); else { busy = true; line(); }
  const got = await feed.pair(code), again = got.why === 'offline' || got.why === 'relay';     // never got there: the code is as good as before
  if (!again) met();
  busy = false; line();
  if (got.ok) { screen = 'today'; await use(feed); return; }
  if (!paired) first({ trouble: got.text, retry: again ? () => take(code) : null });
  else if (await v.ask('Not paired', got.text, again ? 'Try again' : 'Close', again && 'Close') && again) await take(code);
}

/** The code in the address, taken out of it. */
function addressed() {
  const code = codeIn(location.hash.startsWith('#p=') ? location.hash : '');
  if (location.hash) history.replaceState(null, '', location.pathname + location.search);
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
  feed = createFeed({ relay: RELAY, store: browserStore() });
  let here = feed.start();
  addEventListener('hashchange', () => { const next = addressed(); here = here.then(() => meet(next)); });      // one code after the other
  await here;
  pulling();
  if (feed.paired !== null) use(feed); else first();
  await (here = here.then(() => meet(code)));
  const visible = () => document.visibilityState === 'visible';
  document.addEventListener('visibilitychange', () => { if (visible()) refresh(true); });
  setInterval(() => { if (visible()) refresh(false); }, ROUND * 1000);
  setInterval(() => { if (visible()) line(); }, TICK * 1000);
}
start();
