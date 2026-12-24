// The page: what is on show, and when to ask for more. The feed is feed.js, the numbers model.js, the screens screens.js.
import { HAS_RELAY, RELAY } from './config.js';
import { browserStore, codeId, codeIn, createFeed, createSample } from './feed.js';
import * as m from './model.js';
import * as s from './screens.js';
import * as v from './views.js';

const ROUND = 60, TICK = 15;                       // seconds: how often to ask, how often the age is written again
const MET = 'time-tracker-phone-code';             // the id of the last code met at a start; ids of used codes open nothing

let feed, source;                                  // the paired feed, and what is on show: it or the sample
let frame = null;                                  // views.js's frame while numbers are on show, null on the first start
/** Where the user is. day, month: null is today's, whatever day that becomes; span: History's period, period: that of Apps; app: the
 *  one whose page is open; rows: how much of a long list. A copy lies with each step in the browser's history, for "back". */
const START = { screen: 'today', day: null, whole: false, span: '7', month: null, kind: 'apps', period: '7', app: null, rows: 40 };
let at = START;
let data = null, months = {}, drawn = [];          // model.js's data, how each month is, and what the screen was drawn from
let busy = false, turn = 0;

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
    frame = v.frame({ refresh: () => refresh(true), settings, go: tab, back: () => history.back() });
    drawn = [];
    show(frame.root);
  }
  line();
  const now = [JSON.stringify(at), source, source.problem, data && data.head, data && data.names, ...Object.keys(months).flatMap(ym => [months[ym].state, months[ym].json])];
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
  frame.set({ screen, top, busy, inner, mood: !fresh ? '' : head.state === 'active' ? 'on' : head.state === 'idle' || head.state === 'paused' ? 'away' : '',
    name: screen === 'today' && data ? m.dayTitle(data.head, dayShown()) : inner && data && data.names ? m.appName(data, at.app) : v.SCREENS.find(([key]) => key === screen)[1] });
  const left = document.getElementById('left');
  if (left && data && data.head.game) left.textContent = v.whole(questsLeft() || '');
}
const questsLeft = () => m.questsLeft(data.head.game.left, source.sinceStored || 0);

function notes() {
  if (source.sample) return [v.note('Sample data: a made-up PC, not yours.', HAS_RELAY ? 'Pair this phone' : 'Close', first)];
  if (source.problem === 'gone') return [v.empty('Pair again?', 'To see this PC again, choose Show code on it (Tools > Phone), then open that code here.', 'Paste a code', paste)];
  if (source.problem === 'version') return [v.empty('Update this page', 'Time Tracker on the PC is newer than this page.', 'Update', () => location.reload())];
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

/** What the cog shows. */
async function settings() {
  const { head, age, sample } = source, { paired } = feed, rows = [];
  if (sample) rows.push(['Sample data', 'a made-up PC']); else rows.push(['Paired since', m.pairedText(paired, -new Date(paired * 1000).getTimezoneOffset())]);
  if (head && age) rows.push(['Last update', m.updatedText(head, age)]);
  if (head) rows.push(['The PC\'s day starts at', m.hourLabel(head.dayStart)]);
  if (head && head.app) rows.push(['Time Tracker on the PC', head.app]);
  if (await v.sheet({ look: self.look, rows, unpair: !sample }) === 'unpair') await unpair();
}
async function unpair() {
  if (!await v.ask('Unpair this phone?', 'Its key and the numbers kept here are deleted, on this phone only. The PC goes on as before: to cut every phone off choose Disconnect phones… there, and to stop sharing choose Turn off… (Tools > Phone).', 'Unpair', 'Cancel')) return;
  await feed.forget();
  first();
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
  show(v.pair({ canPair: HAS_RELAY, busy: false, paste, sample, ...(more instanceof Event ? {} : more) }));
}
const use = (what, place) => {
  source = what; frame = null; data = null; months = {}; at = { ...START, ...place };
  history.replaceState(at, '');
  return load().then(() => refresh(true));
};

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
  if (got.ok) { await use(feed); return; }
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
  feed = createFeed({ relay: RELAY, store: browserStore() });
  let here = feed.start();
  addEventListener('hashchange', () => { const next = addressed(); here = here.then(() => meet(next)); });      // one code after the other
  await here;
  pulling();
  if (feed.paired !== null) use(feed, history.state); else first();
  await (here = here.then(() => meet(code)));
  history.scrollRestoration = 'manual';
  addEventListener('popstate', returned);
  const visible = () => document.visibilityState === 'visible';
  document.addEventListener('visibilitychange', () => { if (visible()) refresh(true); });
  setInterval(() => { if (visible()) refresh(false); }, ROUND * 1000);
  setInterval(() => { if (visible()) line(); }, TICK * 1000);
}
start();
