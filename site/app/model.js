// From the feed's blobs to what the screens say. Pure functions, no DOM. The rules are the PC's (which one comes from
// where: docs/phone/PLAN-COMPANION.md, step 2) and are tested against the PC's own answers, so change them there first.
//
// `data` is { head, names, months }: the opened blobs, months by '2026-11'. The time is the PC's everywhere: "now" is
// head.at + head.off and "today" is head.today; the phone's own clock only ever says how old that is.
// Seconds are added up as they come and rounded once, when they become a text.
const HOUR = 3600, DAY = 86400;

// ---- days ('2026-12-23') and clock times
const at = day => Date.UTC(+day.slice(0, 4), +day.slice(5, 7) - 1, +day.slice(8, 10)) / 1000;
const iso = seconds => new Date(seconds * 1000).toISOString().slice(0, 10);
const between = (from, to) => Math.round((at(to) - at(from)) / DAY);
const weekday = day => (new Date(at(day) * 1000).getUTCDay() + 6) % 7;   // 0 = Monday
export const addDays = (day, n) => iso(at(day) + n * DAY);
export const mondayOf = day => addDays(day, -weekday(day));

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const WEEKDAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
export const monthName = day => MONTHS[+day.slice(5, 7) - 1];
export const weekdayShort = day => WEEKDAYS[weekday(day)].slice(0, 3);
/** "20 Dec", or "5 Jan 2025" in another year than today's. */
export const shortDay = (day, today) => +day.slice(8) + ' ' + monthName(day).slice(0, 3) + (day.slice(0, 4) === today.slice(0, 4) ? '' : ' ' + day.slice(0, 4));
/** "Wednesday, 23 December", with the year in another one than today's. */
export const longDay = (day, today) => WEEKDAYS[weekday(day)] + ', ' + +day.slice(8) + ' ' + monthName(day) + (day.slice(0, 4) === today.slice(0, 4) ? '' : ' ' + day.slice(0, 4));

/** "4:05 PM" of seconds since a midnight; they may pass 24 hours. Seconds are cut. */
export function clock(seconds) {
  const minutes = Math.floor((((seconds % DAY) + DAY) % DAY) / 60), h = Math.floor(minutes / 60);
  return (h % 12 || 12) + ':' + String(minutes % 60).padStart(2, '0') + (h < 12 ? ' AM' : ' PM');
}
/** A moment (Unix seconds) as the PC's clock had it. */
const local = (head, unix) => unix + head.off * 60;
/** "4:05 PM" or, with `dated`, "20 Dec, 4:05 PM": when the PC made this head. */
export const madeAt = (head, dated) => { const t = local(head, head.at); return (dated ? shortDay(iso(t), head.today) + ', ' : '') + clock(t); };

// ---- texts of numbers
const thousands = n => String(n).replace(/\B(?=(\d{3})+$)/g, ',');
/** To the whole number; a half goes to the even one, as C#'s Math.Round does. */
function even(x) { const low = Math.floor(x), rest = x - low; return rest < 0.5 ? low : rest > 0.5 ? low + 1 : low % 2 ? low + 1 : low; }

/** "45s", "12m", "3h 05m", "2,031h 05m". */
export function dur(seconds) {
  const s = Math.max(0, Math.round(seconds)), h = Math.floor(s / HOUR), m = Math.floor(s % HOUR / 60);
  return s < 60 ? s + 's' : h ? thousands(h) + 'h ' + String(m).padStart(2, '0') + 'm' : m + 'm';
}
/** The compact form: "20m", "1h", "1h 5m". */
export function durShort(seconds) {
  const s = Math.max(0, Math.round(seconds)), h = Math.floor(s / HOUR), m = Math.floor(s % HOUR / 60);
  return s < 60 ? s + 's' : !h ? m + 'm' : thousands(h) + 'h' + (m ? ' ' + m + 'm' : '');
}
/** "12 AM", "9 AM", "3 PM"; short: "12a", "9a", "3p". */
export function hourLabel(h, short) { return (h % 12 || 12) + (short ? (h < 12 ? 'a' : 'p') : (h < 12 ? ' AM' : ' PM')); }
export const clip = (text, max) => text.length <= max ? text : text.slice(0, max - 1) + '…';
/** "12,340". */
export const num = n => thousands(Math.floor(n + 1e-9));
/** Hours tracked: "2,031h" from 10 hours on; under that "4h" on the hour, else "1h 12m". */
export function span(seconds) {
  if (seconds >= 10 * HOUR) return num(seconds / HOUR) + 'h';
  const s = even(seconds);
  return s >= HOUR && s % HOUR < 60 ? Math.floor(s / HOUR) + 'h' : dur(seconds);
}
/** An app's part of the whole (0 to 1): "12%". */
export const shareText = share => even(share * 100) + '%';
/** How an app's time changed: "" for one that is new, "–" under a minute, else "▲ 40m" or "▼ 25m". */
export function changeText(now, before) {
  const change = now - before;
  return before < 1 && now >= 60 ? '' : Math.abs(change) < 60 ? '–' : (change > 0 ? '▲ ' : '▼ ') + dur(Math.abs(change));
}
export const daysText = n => num(n) + (n === 1 ? ' day' : ' days');

// ---- apps and categories
const app = (data, id) => (data.names && data.names.apps && data.names.apps[id]) || ['Unknown app', 'Other', 0];
export const appName = (data, id) => app(data, id)[0];
export const isIgnored = (data, id) => (app(data, id)[2] & 1) !== 0;
const isLauncher = (data, id) => (app(data, id)[2] & 2) !== 0;
export const appCategory = (data, id) => app(data, id)[1];

/** +1: more of it is good news. -1: less of it is. 0: neither. */
export function tone(category) { const c = category.toLowerCase(); return c === 'work' ? 1 : c === 'social' || c === 'entertainment' ? -1 : 0; }

const BUILT_IN = { Work: 'work', Games: 'games', Browsing: 'browsing', Social: 'social', Entertainment: 'fun', System: 'system', Other: 'other' };
/** The name of a category's colour in app.css. The user's own go by the order the PC gives them: cyan, purple, then grey. */
export function colour(data, category) {
  if (Object.prototype.hasOwnProperty.call(BUILT_IN, category)) return BUILT_IN[category];
  const own = ((data.names && data.names.cats) || []).filter(c => !Object.prototype.hasOwnProperty.call(BUILT_IN, c)).indexOf(category);
  return own === 0 ? 'cyan' : own === 1 ? 'purple' : 'other';
}

// ---- rows
/** Biggest first; equal ones by name, ordinal. */
const biggest = list => list.sort((a, b) => b.s - a.s || (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
const add = (map, key, s) => map.set(key, (map.get(key) || 0) + s);

/** The days with data from `start` to `end`: today from head, the others from their months. */
function* daysOf(data, start, end) {
  const { head } = data;
  for (const ym of monthsOf(head, start, end)) {
    const blob = (data.months || {})[ym];
    if (blob) for (const day of blob.days) if (day.d >= start && day.d <= end && day.d < head.today) yield { day, blob };
  }
  if (head.day && head.day.d >= start && head.day.d <= end) yield { day: head.day, blob: head };
}
/** { day, hour, app, cat, s }: `cat` is the row's own category, else its app's. */
function* rowsOf(data, start, end) {
  for (const { day, blob } of daysOf(data, start, end))
    for (const [hour, a, c, s] of day.r) yield { day: day.d, hour, app: blob.apps[a], cat: c < 0 ? appCategory(data, blob.apps[a]) : blob.cats[c], s };
}
export const dayOf = (data, day) => { for (const d of daysOf(data, day, day)) return d.day; return null; };

/** The months of `start` to `end` that the PC has data for, oldest first: '2026-11'. Today's own month may be one. */
export function monthsOf(head, start, end) {
  return Object.keys(head.months || {}).filter(ym => ym >= start.slice(0, 7) && ym <= end.slice(0, 7)).sort();
}
/** Those of them that `data` does not hold: until they are there, the period's numbers are not whole. */
export const missing = (data, start, end) => monthsOf(data.head, start, end).filter(ym => !(data.months || {})[ym]);

// ---- periods
export const PERIODS = [{ key: 'today', label: 'Today', days: 1 }, { key: '7', label: '7 days', days: 7 }, { key: '30', label: '30 days', days: 30 }, { key: 'all', label: 'All time', days: 0 }];
/** The first and the last day of a period; `all`: from the first day there is. */
export function period(head, key) {
  const { days } = PERIODS.find(p => p.key === key);
  return { start: days ? addDays(head.today, 1 - days) : head.first || head.today, end: head.today, all: !days };
}
/** The period of the same length just before, which `comparison` looks at. */
export function before(start, end) { const n = between(start, end) + 1; return { start: addDays(start, -n), end: addDays(end, -n), n }; }

/**
 * Everything about a period: { start, end, kind, total, days, avg, bars, apps, cats }.
 * bars: { key, s, cats: Map } for each clock hour of one day, each day up to 92 of them, else each week by its Monday.
 * apps: { id, name, s, ignored }, cats: { name, s }, biggest first. With `only`, an app's id, just that app's time.
 */
export function summary(data, start, end, only) {
  const { head } = data, length = between(start, end) + 1, kind = length === 1 ? 'hour' : length <= 92 ? 'day' : 'week';
  const bars = new Map(), apps = new Map(), cats = new Map();
  const bar = key => { if (!bars.has(key)) bars.set(key, { key, s: 0, cats: new Map() }); return bars.get(key); };
  if (kind === 'hour') for (let i = 0; i < 24; i++) bar(String((i + head.dayStart) % 24));
  else if (kind === 'day') for (let i = 0; i < length; i++) bar(addDays(start, i));
  else for (let monday = mondayOf(start); monday <= end; monday = addDays(monday, 7)) bar(monday);
  let total = 0;
  for (const r of rowsOf(data, start, end)) {
    if (only !== undefined && r.app !== only) continue;
    const b = bar(kind === 'hour' ? String(r.hour) : kind === 'day' ? r.day : mondayOf(r.day));
    b.s += r.s; add(b.cats, r.cat, r.s);
    add(apps, r.app, r.s); add(cats, r.cat, r.s); total += r.s;
  }
  // the average is over the days there could have been something, not those before the first
  const from = head.first && head.first > start ? head.first : start, to = end < head.today ? end : head.today;
  const days = Math.max(1, between(from, to) + 1);
  return {
    start, end, kind, total, days, avg: total / days, bars: [...bars.values()],
    apps: biggest([...apps].map(([id, s]) => ({ id, name: appName(data, id), s, ignored: isIgnored(data, id) }))),
    cats: biggest([...cats].map(([name, s]) => ({ name, s }))),
  };
}

/**
 * The period against the same number of days just before: { label, current, previous, apps: Map, cats: Map } (the maps hold
 * the seconds before), or null: for all time, when recording began too late, or while a month of either is missing.
 * When the period ends today, the last day before is cut at the same time of day, and the hour of the cut counts in part.
 */
export function comparison(data, start, end, all) {
  const { head } = data;
  if (all || !head.first) return null;
  const was = before(start, end), late = between(was.start, head.first);
  if (late > 0 && !(late < was.n && late * 5 <= was.n)) return null;
  if (missing(data, was.start, end).length) return null;
  const live = end === head.today, cutoff = (local(head, head.at) - at(head.today)) / HOUR - head.dayStart;
  const c = { current: 0, previous: 0, apps: new Map(), cats: new Map() };
  for (const r of rowsOf(data, start, end)) c.current += r.s;
  for (const r of rowsOf(data, was.start, was.end)) {
    const slot = (r.hour - head.dayStart + 24) % 24;
    const s = !live || r.day !== was.end || slot + 1 <= cutoff ? r.s : slot < cutoff ? r.s * (cutoff - slot) : 0;
    if (s <= 0) continue;
    c.previous += s; add(c.apps, r.app, s); add(c.cats, r.cat, s);
  }
  c.label = was.n === 1 ? (live ? 'vs yesterday at this time' : 'vs the day before') : `vs the ${was.n} days before`;
  return c;
}

/** "▲ 1h 05m more than yesterday at this time" and its tone (1 good, -1 bad, 0 neither), or null: too little on both sides. */
export function chip(c, cats) {
  if (!c || (c.previous < 60 && c.current < 60)) return null;
  const change = c.current - c.previous, rest = c.label.slice(3);
  const text = Math.abs(change) < 60 ? 'About the same as ' + rest : (change > 0 ? '▲ ' : '▼ ') + dur(Math.abs(change)) + (change > 0 ? ' more than ' : ' less than ') + rest;
  let weighed = 0;
  for (const { name, s } of cats) weighed += tone(name) * (s - (c.cats.get(name) || 0));
  for (const [name, s] of c.cats) if (!cats.some(x => x.name === name)) weighed -= tone(name) * s;
  return { text, tone: Math.abs(weighed) < 5 * 60 ? 0 : Math.sign(weighed) };
}

/** The apps or categories of a summary as the list shows them: { …, text, share, change, tone }. No `change` without a comparison. */
export function list(data, sum, c, byCategory) {
  return (byCategory ? sum.cats : sum.apps).map(x => {
    const was = c && ((byCategory ? c.cats.get(x.name) : c.apps.get(x.id)) || 0);
    const category = byCategory ? x.name : appCategory(data, x.id);
    return { ...x, category, text: dur(x.s), share: shareText(x.s / sum.total),
      ...(c ? { change: changeText(x.s, was), tone: Math.abs(x.s - was) < 60 ? 0 : Math.sign(x.s - was) * tone(category) } : {}) };
  });
}

/** The split bar and its legend: one part per category with a second or more, biggest first. */
export const split = (data, sum) => sum.cats.filter(c => c.s >= 1).map(c => ({ ...c, text: dur(c.s), colour: colour(data, c.name) }));

/** Websites, over all browsers; upper and lower case are one name, the first spelling stays. */
export function sites(data, start, end) {
  const all = new Map();
  for (const { day } of daysOf(data, start, end)) for (const [, name, s] of day.s || []) {
    const key = name.toLowerCase();
    if (all.has(key)) all.get(key).s += s; else all.set(key, { name, s });
  }
  return biggest([...all.values()]);
}

/** Game time by app. Decided row by row: a launcher's never counts, a title rule's "Games" does. */
export function games(data, start, end) {
  const all = new Map();
  for (const r of rowsOf(data, start, end)) if (r.cat === 'Games' && !isLauncher(data, r.app)) add(all, r.app, r.s);
  return biggest([...all].map(([id, s]) => ({ id, name: appName(data, id), s })));
}

// ---- the tiles
/** The bar with the most time, the first of equals; null when there is nothing. */
export function busiest(sum) { let top = null; if (sum.total > 0) for (const b of sum.bars) if (!top || b.s > top.s) top = b; return top; }
const mostUsed = sum => sum.apps.length ? clip(sum.apps[0].name, 24) : '—';

/** A day's facts: [label, value]. */
export function dayTiles(data, sum) {
  const top = busiest(sum), day = dayOf(data, sum.start), on = (day && day.on) || 0;
  return [
    ...(top ? [['Busiest hour', hourLabel(+top.key) + ' · ' + dur(top.s)]] : []),
    ['Most used', mostUsed(sum)],
    ...(day && day.fl ? [['First – last', clock(day.fl[0]) + ' – ' + clock(day.fl[1])]] : []),
    on >= 60 ? ['PC on', dur(on)] : ['Apps', String(sum.apps.length)],
  ];
}
/** A longer period's facts. All time on the very first day is one day, and gets a day's. */
export function periodTiles(data, sum) {
  if (sum.kind === 'hour') return dayTiles(data, sum);
  const top = busiest(sum);
  return [
    ['Daily average', dur(sum.avg)],
    ...(top ? [[sum.kind === 'week' ? 'Busiest week' : 'Busiest day', shortDay(top.key, data.head.today) + ' · ' + dur(top.s)]] : []),
    ['Most used', mostUsed(sum)],
    ['Apps', String(sum.apps.length)],
  ];
}

/** The day's five biggest apps, "+2 more apps" (null when that was all) and those. Not-tracked apps and those under 30 s are out. */
export function topApps(sum) {
  const apps = sum.apps.filter(a => !a.ignored && a.s >= 30), more = apps.length - 5;
  return { top: apps.slice(0, 5), more: more > 0 ? `+${more} more app${more === 1 ? '' : 's'}` : null, rest: apps.slice(5) };
}

// ---- the state and the age
/** "Tracking · Code", "Paused until 3:40 PM", …: what the PC did when it made this head. */
export function stateLine(state, name, head) {
  if (state === 'active') return name ? 'Tracking · ' + clip(name, 28) : 'Tracking';
  if (state === 'idle') return 'Paused · you\'re away';
  if (state === 'ignored') return 'Not tracking · ignored app';
  if (state !== 'paused') return 'Waiting for a window';
  if (!head.until) return 'Paused';
  const end = local(head, head.until), days = between(iso(local(head, head.at)), iso(end));
  return 'Paused until ' + (days === 0 ? '' : days === 1 ? 'tomorrow, ' : weekdayShort(iso(end)) + ' ') + clock(end);
}

/**
 * The line that is always at the top: { text, under }. `problem` and `age` are feed.js's; `sample` is for made-up data,
 * which has no age. `under` is a second line, or null.
 */
export function topLine(data, { problem = null, age = null, sample = false } = {}) {
  const { head } = data, one = (text, under = null) => ({ text, under });
  if (problem === 'version') return one('Update this page', 'Time Tracker on the PC is newer than this page.');
  if (!head) return one(problem === 'offline' ? 'Offline' : problem === 'relay' ? 'Can\'t reach the relay' : problem === 'gone' ? 'This PC no longer shares with this phone.'
    : problem === 'unread' ? 'The PC\'s copy could not be read' : 'Waiting for the PC\'s first copy');
  const state = stateLine(head.state, data.names && head.now >= 0 ? appName(data, head.apps[head.now]) : '', head);
  if (sample) return one(state + ' · Sample data');
  const { seconds, longAgo } = age, asOf = 'as of ' + madeAt(head, longAgo);
  if (problem === 'gone') return one('This PC no longer shares with this phone.', asOf);
  const wrong = { offline: 'Offline', relay: 'Can\'t reach the relay', clock: 'The PC\'s clock went back', unread: 'The newest copy could not be read' }[problem];
  if (wrong) return one(wrong + ' · ' + asOf);
  if (seconds >= (head.state === 'active' ? 15 : 45) * 60) return one('No update since ' + madeAt(head, longAgo));
  if (longAgo) return one(state + ' · ' + asOf);
  return one(state + ' · updated ' + (seconds < 60 ? 'just now' : Math.floor(seconds / 60) + ' min ago'));
}

// ---- limits and the game
export const limitText = l => dur(l.used) + ' of ' + dur(l.limit) + (l.over ? ' · reached' : '');
export const limitKind = l => ({ cat: 'category', app: 'app', site: 'website' })[l.kind] || '';
export const streakLine = game => !game.streak && !game.todayCounts ? 'No streak yet' : game.streak + '-day streak';
/** How much of the level is done, 0 to 1. */
export const levelPart = g => g.nextLevel <= g.levelStart ? 0 : Math.max(0, Math.min(1, (g.xp - g.levelStart) / (g.nextLevel - g.levelStart)));
export const xpLine = g => `${num(g.xp)} of ${num(g.nextLevel)} XP · ${num(Math.max(0, g.nextLevel - g.xp))} to go`;
export const xpToday = g => `+${num(g.todayXp)} XP today`;
/** "New quests in 7h 12m". `passed`: seconds since the head came to the relay. Null when the quest clock isn't on. */
export const questsLeft = (left, passed = 0) => left < 0 ? null : 'New quests in ' + durShort(Math.max(60, Math.ceil((left - passed) / 60) * 60));

// ---- a day's page
/** "Today", "Yesterday", else "20 Dec". */
export const dayTitle = (head, day) => day === head.today ? 'Today' : day === addDays(head.today, -1) ? 'Yesterday' : shortDay(day, head.today);
/** A day and the one before it, which it is compared with: first and last. */
export const around = day => [addDays(day, -1), day];
/** What stands there when a day has nothing. */
export const nothingText = (head, day) => !head.first ? 'Nothing yet. Use your PC and apps will show up here.'
  : day === head.today ? 'Nothing recorded yet today.' : 'Nothing recorded on this day.';
/** The hours of a day as sentences, for whoever cannot see the bars: "9 AM: 25m. Work 17m, Social 6m". */
export const hourTexts = sum => sum.bars.filter(b => b.s > 0).map(b => hourLabel(+b.key) + ': ' + dur(b.s) + '. '
  + sum.cats.filter(c => b.cats.get(c.name)).map(c => c.name + ' ' + dur(b.cats.get(c.name))).join(', '));
/** A limit's bar: how much is used (0 to 1), and its category's colour if it is a category's. */
export const limitBar = (data, l) => ({ part: l.limit > 0 ? Math.min(1, l.used / l.limit) : 1, colour: l.kind === 'cat' ? colour(data, l.name) : null });

// ---- a period's page
/** The first and last day whose months a period's page needs: the days before it too, which it is compared with. */
export function needs(head, key) { const { start, end, all } = period(head, key); return [all ? start : before(start, end).start, end]; }
/** "17 – 23 December", "24 November – 23 December", "5 January 2025 – 23 December 2026": the year where one isn't today's. */
export function rangeText(start, end, today) {
  const years = start.slice(0, 4) !== today.slice(0, 4) || end.slice(0, 4) !== today.slice(0, 4);
  const long = d => +d.slice(8) + ' ' + monthName(d) + (years ? ' ' + d.slice(0, 4) : '');
  return start === end ? long(end) : (start.slice(0, 7) === end.slice(0, 7) ? String(+start.slice(8)) : long(start)) + ' – ' + long(end);
}
/** What stands there when a period has nothing. */
export const nothingIn = head => !head.first ? nothingText(head) : 'Nothing recorded in this period.';
/** The two tiles under a period's bars, which have no scale: what the highest one is, and the most used app. */
export const barTiles = (data, sum) => periodTiles(data, sum).filter(([label]) => /^(Busiest|Most used)/.test(label));

/** What stands under the bars: { text, n } for `n` bars from the left, at most six. Seven days have their weekdays. */
export function axis(sum, today) {
  const { bars, kind } = sum, n = bars.length;
  if (kind === 'hour') return bars.filter((b, i) => i % 4 === 0).map(b => ({ text: hourLabel(+b.key), n: 4 }));
  if (n <= 7) return bars.map(b => ({ text: weekdayShort(b.key), n: 1 }));
  const old = bars[0].key.slice(0, 4) !== today.slice(0, 4), step = Math.ceil(n / (old ? 4 : 6)), marks = [];
  for (let i = 0; i < n; i += step) {
    const { key } = bars[i], left = Math.min(step, n - i);
    marks.push({ text: left < step * 0.7 ? '' : old ? monthName(key).slice(0, 3) + ' ' + key.slice(0, 4) : shortDay(key, today), n: left });
  }
  return marks;
}
/** The bars of a period as sentences: "Thursday, 17 December: 5h 12m. Work 4h 02m, Social 1h 10m". */
export const barTexts = (sum, today) => sum.kind === 'hour' ? hourTexts(sum) : sum.bars.filter(b => b.s > 0).map(b => (sum.kind === 'week' ? 'Week of ' + shortDay(b.key, today) : longDay(b.key, today))
  + ': ' + dur(b.s) + '. ' + sum.cats.filter(c => b.cats.get(c.name)).map(c => c.name + ' ' + dur(b.cats.get(c.name))).join(', '));

/** The recorded days of a period, newest first: { day, number, name, text, part, change }. `part`: of the biggest one. */
export function dayRows(data, start, end) {
  const { today } = data.head, days = [];
  for (const { day } of daysOf(data, start, end)) { const s = day.r.reduce((sum, r) => sum + r[3], 0); if (s > 0) days.push({ day: day.d, s }); }
  const most = days.reduce((max, d) => Math.max(max, d.s), 0);
  return days.reverse().map(({ day, s }) => ({ day, s, number: +day.slice(8), text: dur(s), part: s / most,
    name: day.slice(0, 4) === today.slice(0, 4) ? WEEKDAYS[weekday(day)] + ', ' + shortDay(day, today) : weekdayShort(day) + ', ' + shortDay(day, today),
    /** Against the day before; worked out when it is shown, as all time can have thousands of days. */
    get change() { if (day === today) return 'so far'; const c = comparison(data, day, day); return c ? changeText(c.current, c.previous) : ''; } }));
}

/**
 * A month as a calendar: { title, before, days }. `before`: how many places stay empty in the first week, from Monday.
 * days: { day, number, text, level, open }. `level` is 0 to 6: nothing, then by sixths of the month's biggest day; `open`:
 * there can be something, from the first day there is to today.
 */
export function calendar(data, ym) {
  const { head } = data, first = ym + '-01', days = [], times = new Map();
  for (const { day } of daysOf(data, first, ym + '-31')) times.set(day.d, day.r.reduce((sum, r) => sum + r[3], 0));
  const most = Math.max(0, ...times.values());
  for (let day = first; day.slice(0, 7) === ym; day = addDays(day, 1)) {
    const s = times.get(day) || 0, open = !!head.first && day >= head.first && day <= head.today;
    days.push({ day, number: +day.slice(8), open, level: s > 0 ? Math.max(1, Math.ceil(s / most * 6)) : 0, text: longDay(day, head.today) + ': ' + (s > 0 ? dur(s) : 'nothing') });
  }
  return { title: monthName(first) + (ym.slice(0, 4) === head.today.slice(0, 4) ? '' : ' ' + ym.slice(0, 4)), before: weekday(first), days };
}
/** The month before or after: '2026-11'. */
export const nextMonth = (ym, n) => { const i = +ym.slice(0, 4) * 12 + +ym.slice(5, 7) - 1 + n; return Math.floor(i / 12) + '-' + String(i % 12 + 1).padStart(2, '0'); };

/** What a page of a period has to say about its months, how each is by '2026-11': sentences, or null when all is well. */
export function monthsText(head, states, start, end) {
  const those = state => monthsOf(head, start, end).filter(ym => states[ym] && states[ym].state === state);
  const names = list => list.map(ym => monthName(ym) + (ym.slice(0, 4) === head.today.slice(0, 4) ? '' : ' ' + ym.slice(0, 4)));
  const said = list => { const all = names(list); return all.length > 3 ? all.length + ' months' : all.length > 1 ? all.slice(0, -1).join(', ') + ' and ' + all[all.length - 1] : all[0]; };
  const missing = those('missing'), old = those('old'), version = those('version'), them = list => list.length > 1 ? 'them' : 'it';
  const have = list => list.length > 1 ? 'haven\'t' : 'hasn\'t';
  return [
    missing.length && `${said(missing)} ${have(missing)} arrived yet: the numbers here are without ${them(missing)}.`,
    old.length && `The newest copy of ${said(old)} hasn't arrived yet: the numbers here are from an earlier one.`,
    version.length && `${said(version)} ${version.length > 1 ? 'are' : 'is'} from a newer Time Tracker: the numbers here are without ${them(version)}. Update this page.`,
  ].filter(Boolean).join(' ') || null;
}

// ---- Progress and the sheet
/** The four facts at the end of Progress: [label, value]. */
export const facts = head => [
  ['Hours tracked', span(head.game.seconds)],
  ['Most used', head.game.top || '—'],
  ...(head.game.next ? [['Next reward', 'Lv ' + num(head.game.next.level)]] : []),
  ...(head.first ? [['Tracking since', shortDay(head.first, head.today)]] : []),
];
/** A badge in words, for whoever cannot see its colour: "Special · 21 Dec". */
export const badgeText = (b, today) => b.tierName + ' · ' + shortDay(b.day, today);
/** "4:05 PM, 2 min ago"; after an hour without "ago", after 36 hours with the date. `age`: feed.js's. */
export const updatedText = (head, { seconds, longAgo }) => madeAt(head, longAgo) + (longAgo || seconds >= HOUR ? '' : seconds < 60 ? ', just now' : `, ${Math.floor(seconds / 60)} min ago`);
/** When this phone was paired, by its own clock (the PC wasn't asked): "23 December 2026". `off`: minutes from UTC. */
export function pairedText(unix, off) { const day = iso(unix + off * 60); return +day.slice(8) + ' ' + monthName(day) + ' ' + day.slice(0, 4); }
