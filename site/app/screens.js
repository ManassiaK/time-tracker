// The four screens, from model.js's numbers to views.js's elements. Each gives what stands under the header, as a list; what
// a tap does comes from app.js.
import * as m from './model.js';
import { card, chips, el, empty, icon, note, paint, seg, track, whole } from './views.js';

// ---- a day
/** One day, top to bottom. `state`: how its month is (feed.js's blob), `age`: of an older copy of it. `whole`: with all its apps. */
export function day({ data, day, state = 'ok', age = 0, whole: all, show, more }) {
  const { head } = data, isToday = day === head.today, sum = m.summary(data, day, day), chip = m.chip(m.comparison(data, day, day), sum.cats);
  const step = (n, label, image, there) => el('button', { class: 'round', type: 'button', id: 'day' + n, 'aria-label': label, disabled: !there, tap: () => show(m.addDays(day, n)) }, icon(image));
  const here = state !== 'missing' && state !== 'version' && state !== 'loading', any = here && sum.total > 0;
  const words = here ? m.nothingText(head, day) : state === 'loading' ? 'Opening…' : state === 'version' ? 'This month is from a newer Time Tracker. Update this page to see it.' : 'This month hasn\'t arrived yet.';
  return [
    card(null,
      el('div', { class: 'day' }, step(-1, 'The day before', 'back', head.first && day > head.first), el('span', null, m.longDay(day, head.today)), step(1, 'The day after', 'on', !isToday)),
      any ? el('p', { class: 'total' }, m.dur(sum.total)) : el('p', { class: 'nothing' }, words),
      here && chip && chipOf(chip),
      any && el('div', { class: 'split', 'aria-hidden': 'true' }, m.split(data, sum).map(c => el('i', { style: { 'flex-grow': c.s, 'flex-basis': '0', ...paint(c.colour) } }))),
      any && el('ul', { class: 'legend' }, m.split(data, sum).map(c => el('li', null, el('i', { 'aria-hidden': 'true', style: paint(c.colour) }), c.name + ' ', el('b', null, whole(c.text)))))),
    state === 'old' && note(`An earlier copy of this month${age < 60 ? '' : ', ' + m.dur(age) + ' old'}. The newest hasn't arrived yet.`, null, null, true),
    any && card('By hour', bars(data, sum)),
    any && tiles(m.dayTiles(data, sum)),
    isToday && head.game && streak(head.game),
    any && top(data, sum, isToday, all, more),
    isToday && head.limits.length > 0 && limits(data),
  ].filter(Boolean);
}

const tiles = list => el('dl', { class: 'tiles' }, list.map(([label, value]) => el('div', { class: 'tile' }, el('dt', { class: 'cap' }, label), el('dd', null, whole(value)))));
const chipOf = ({ text, tone }) => el('p', { class: 'chip' + (tone > 0 ? ' good' : tone < 0 ? ' bad' : '') },
  /^[▲▼]/.test(text) && icon(text[0] === '▲' ? 'up' : 'down'), el('span', null, whole(text.replace(/^[▲▼] /, ''))));

/** Bars with what stands under them, and the same as text for whoever cannot see them. An hour's bar is a part of the hour,
 *  a day's or a week's a part of the biggest one. */
function bars(data, sum) {
  const { today } = data.head, hour = sum.kind === 'hour', most = hour ? 3600 : Math.max(1, ...sum.bars.map(b => b.s)), n = sum.bars.length;
  const colours = sum.cats.map(c => [c.name, m.colour(data, c.name)]);
  return [
    el('div', { class: 'bars' + (hour ? '' : n <= 7 ? ' few' : n <= 45 ? ' high' : ' high many'), 'aria-hidden': 'true' }, sum.bars.map(b => el('span', { class: n <= 7 && b.key === today ? 'now' : null, style: b.s > 0 ? { height: Math.min(100, Math.max(hour ? 6 : 2, b.s / most * 100)) + '%' } : {} },
      colours.filter(([name]) => b.cats.get(name) > 0).map(([name, colour]) => el('i', { style: { 'flex-grow': b.cats.get(name), 'flex-basis': '0', ...paint(colour) } }))))),
    el('p', { class: 'axis' + (n <= 7 ? ' few' : ''), 'aria-hidden': 'true' }, m.axis(sum, today).map(x => el('span', { style: { 'flex-grow': x.n } }, x.text))),
    el('ul', { class: 'sr' }, m.barTexts(sum, today).map(text => el('li', null, text))),
  ];
}

const streak = game => el('section', { class: 'card' },
  el('div', { class: 'streak' }, icon('flame'), el('b', null, m.streakLine(game)), el('span', { class: 'level' }, 'Lv ' + game.level), track(m.levelPart(game), null, 'thick'), el('span', { class: 'sr' }, m.xpLine(game))),
  quests(game));

/** Today's quests. The feed's own words, so the page knows no quest by name. */
const quests = game => el('ul', { class: 'quests' }, game.quests.map(q => el('li', { class: q.done ? 'done' : q.missed ? 'missed' : false },
  el('span', { class: 'tick', 'aria-hidden': 'true' }, q.done ? icon('tick') : q.missed && icon('cross')),
  el('span', { class: 'what' }, q.bonus && el('span', { class: 'tag' }, 'Bonus'), q.bonus && ' ', q.text), el('span', { class: 'how' }, whole(q.progress)))));

function top(data, sum, isToday, all, tap) {
  const { top, more, rest } = m.topApps(sum), rows = all ? top.concat(rest) : top;
  return top.length > 0 && card(isToday ? 'Top apps today' : 'Top apps',
    el('ul', { class: 'rows' }, rows.map(a => el('li', { class: 'row' }, face(data, 'a' + a.id, a.name), el('span', { class: 'name' }, a.name), el('span', { class: 'time' }, m.dur(a.s)), track(a.s / sum.total, m.colour(data, m.appCategory(data, a.id)))))),
    more && !all && el('button', { class: 'more', type: 'button', tap }, more));
}
const first = name => (Array.from(name.trim())[0] || '?').toUpperCase();
const letter = (name, alone) => el('span', { class: 'letter' + (alone ? ' alone' : ''), 'aria-hidden': 'true' }, first(name));
/** An app's or a website's icon, or its letter. `key`: as in app.js's pictures. */
function face(data, key, name, alone) {
  const picture = data.pictures && data.pictures.get(key);
  if (!picture) return letter(name, alone);
  const { image, plate } = picture, canvas = el('canvas', { width: image.width, height: image.height });
  canvas.getContext('2d').drawImage(image, 0, 0);
  return el('span', { class: 'face' + (plate === 1 ? ' on-pale' : plate === 2 ? ' on-dark' : '') + (alone ? ' alone' : ''), 'aria-hidden': 'true' }, canvas);
}

const limits = data => card('Limits', el('ul', { class: 'limits' }, data.head.limits.map(l => {
  const bar = m.limitBar(data, l);
  return el('li', { class: l.over ? 'over' : false }, el('p', { class: 'limit' }, el('span', { class: 'name' }, l.name + ' ', el('span', { class: 'cap' }, m.limitKind(l))), el('b', null, whole(m.limitText(l)))), track(bar.part, l.over ? null : bar.colour, 'thick'));
})));

// ---- History
/** Whether something a period needs is still on its way. */
const opening = (data, months, ...range) => data.names === undefined || m.monthsOf(data.head, ...range).some(ym => !months[ym] || months[ym].state === 'loading');
const OPENING = () => empty('Opening…', 'Getting the days of this period.');
/** What the numbers of a period are missing, in words. */
const about = (data, months, start, end, all) => [
  all && data.head.more && note('Older months are still arriving.', null, null, true),
  m.monthsText(data.head, months, start, end) && note(m.monthsText(data.head, months, start, end), null, null, true)];
const change = ({ change, tone }) => el('span', { class: 'change' + (tone > 0 ? ' good' : tone < 0 ? ' bad' : '') }, whole(change || ''));

/** `key`: the period, `ym`: the month on the calendar, `months`: how each month is, `shown`: how many days the list has. */
export function history({ data, key, ym, months, shown, pick, turn, open, more }) {
  const { head } = data, p = m.period(head, key), choose = chips('Period', m.PERIODS.slice(1), key, pick);
  if (opening(data, months, ...m.needs(head, key))) return [choose, OPENING()];
  const sum = m.summary(data, p.start, p.end), chip = m.chip(m.comparison(data, p.start, p.end, p.all), sum.cats), any = sum.total > 0, rows = m.dayRows(data, p.start, p.end);
  return [
    choose, ...about(data, months, p.start, p.end, p.all),
    card(null,
      el('p', { class: 'cap' }, m.rangeText(p.start, p.end, head.today)),
      any ? el('div', { class: 'two' }, [[sum.total, 'in total'], [sum.avg, 'a day']].map(([s, what]) => el('p', null, el('b', null, whole(m.dur(s))), ' ', el('span', { class: 'cap' }, what)))) : el('p', { class: 'nothing' }, m.nothingIn(head)),
      chip && chipOf(chip),
      any && el('div', { class: 'plot' }, bars(data, sum))),
    any && tiles(m.barTiles(data, sum)),
    head.first && month(data, ym, months[ym], turn, open),
    any && card('Days',
      el('ul', { class: 'rows' }, rows.slice(0, shown).map(d => el('li', null, el('button', { class: 'row day-row', type: 'button', id: 'd' + d.day, tap: () => open(d.day) },
        el('span', { class: 'letter', 'aria-hidden': 'true' }, String(d.number)), el('span', { class: 'name' }, d.name), el('span', { class: 'time' }, whole(d.text)), track(d.part, null, 'half'), el('span', { class: 'change' }, whole(d.change)))))),
      rows.length > shown && el('button', { class: 'more', type: 'button', tap: more }, 'Show more days')),
  ].filter(Boolean);
}

/** The month as a calendar: the more time, the stronger a day's colour. */
function month(data, ym, state, turn, open) {
  const { head } = data, listed = (head.months || {})[ym], known = ym === head.today.slice(0, 7) || !head.more || !!listed, how = state ? state.state : listed ? 'loading' : 'ok';
  const { title, before, days } = m.calendar(data, ym), there = known && (how === 'ok' || how === 'old');
  const step = (n, label, image, on) => el('button', { class: 'round', type: 'button', id: 'month' + n, 'aria-label': label, disabled: !on, tap: () => turn(m.nextMonth(ym, n)) }, icon(image));
  return el('section', { class: 'card' },
    el('div', { class: 'month' }, el('h2', null, title), step(-1, 'The month before', 'back', ym > head.first.slice(0, 7)), step(1, 'The month after', 'on', ym < head.today.slice(0, 7))),
    !there && how !== 'loading' && el('p', { class: 'cap' }, !known ? 'Older months are still arriving.' : how === 'version' ? 'This month is from a newer Time Tracker. Update this page to see it.' : 'This month hasn\'t arrived yet.'),
    el('ul', { class: 'heat' }, 'MTWTFSS'.split('').map(d => el('li', { class: 'cap', 'aria-hidden': 'true' }, d)),
      days.map((d, i) => el('li', i ? null : { style: { 'grid-column-start': before + 1 } }, d.open
        ? el('button', { class: 'l' + d.level, type: 'button', id: 'c' + d.day, 'aria-label': there ? d.text : m.longDay(d.day, head.today), 'aria-current': d.day === head.today && 'date', tap: () => open(d.day) }, el('span', null, String(d.number)))
        : el('span', { class: 'out', 'aria-hidden': 'true' }, el('span', null, String(d.number)))))));
}

// ---- Apps
export const KINDS = [{ key: 'apps', label: 'Apps' }, { key: 'cats', label: 'Categories' }, { key: 'sites', label: 'Sites' }, { key: 'games', label: 'Games' }];
const NONE = { sites: 'No websites in this period.', games: 'No games in this period.' };
const named = a => a.ignored ? [a.name + ' ', el('span', { class: 'cap' }, '(not tracked)')] : a.name;
const dot = colour => el('i', { class: 'spot', 'aria-hidden': 'true', style: paint(colour) });

/** The lists. `kind`: one of KINDS, `shown`: how many rows, `open`: an app's own page. */
export function apps({ data, kind, key, months, shown, pickKind, pick, open, more }) {
  const { head } = data, p = m.period(head, key), choose = [seg('What', KINDS, kind, pickKind), chips('Period', m.PERIODS, key, pick)];
  if (opening(data, months, ...m.needs(head, key))) return [...choose, OPENING()];
  const own = kind === 'apps' || kind === 'cats', sum = own && m.summary(data, p.start, p.end), c = own && m.comparison(data, p.start, p.end, p.all);
  const list = kind === 'sites' ? m.sites(data, p.start, p.end) : kind === 'games' ? m.games(data, p.start, p.end) : m.list(data, sum, c, kind === 'cats');
  const top = el('p', { class: 'cap span' }, el('span', null, m.rangeText(p.start, p.end, head.today)), c && el('span', null, '▲▼ ' + c.label));
  const row = a => [
    kind === 'cats' ? el('span', { class: 'letter', 'aria-hidden': 'true' }, dot(m.colour(data, a.name))) : face(data, kind === 'sites' ? 's' + a.name.toLowerCase() : 'a' + a.id, a.name, !own),
    el('span', { class: 'name' }, named(a)), el('span', { class: 'time' }, whole(m.dur(a.s))),
    own && el('span', { class: 'sub' }, el('span', null, kind === 'apps' && [dot(m.colour(data, a.category)), a.category + ' · '], a.share), ' ', change(a))];
  return [
    ...choose, ...about(data, months, p.start, p.end, p.all),
    card(null, top, !list.length ? el('p', { class: 'nothing' }, (sum ? sum.total : head.first) && NONE[kind] || m.nothingIn(head)) : el('ul', { class: 'rows' }, list.slice(0, shown).map(a => kind === 'apps'
      ? el('li', null, el('button', { class: 'row', type: 'button', id: 'a' + a.id, tap: () => open(a.id) }, row(a))) : el('li', { class: 'row' }, row(a)))),
      list.length > shown && el('button', { class: 'more', type: 'button', tap: more }, 'Show more')),
  ].filter(Boolean);
}

/** One app: its total and its bars for the period. */
export function app({ data, id, key, months, pick }) {
  const { head } = data, p = m.period(head, key), choose = chips('Period', m.PERIODS, key, pick);
  if (opening(data, months, ...m.needs(head, key))) return [choose, OPENING()];
  const all = m.summary(data, p.start, p.end), row = m.list(data, all, m.comparison(data, p.start, p.end, p.all), false).find(a => a.id === id), sum = m.summary(data, p.start, p.end, id);
  return [
    choose, ...about(data, months, p.start, p.end, p.all),
    card(null,
      el('p', { class: 'cap' }, m.rangeText(p.start, p.end, head.today)),
      row ? el('div', { class: 'whose' }, el('p', { class: 'total' }, whole(row.text)), face(data, 'a' + id, row.name)) : el('p', { class: 'nothing' }, 'Not used in this period.'),
      row && el('p', { class: 'sub' }, el('span', null, dot(m.colour(data, row.category)), row.category + ' · ' + row.share + ' of the time'), ' ', change(row)),
      row && el('div', { class: 'plot' }, bars(data, sum))),
  ].filter(Boolean);
}

// ---- Progress
/** `left`: the quests' countdown, or null. `tell`: says what a badge is for. */
export function progress({ data, left, tell }) {
  const { head } = data, g = head.game;
  if (!g) return [empty('Not here right now', 'The PC couldn\'t say how its level and quests are. They come back with one of its next copies.')];
  return [
    card(null, el('div', { class: 'ring' }, el('p', { class: 'level-ring', style: { '--part': m.levelPart(g) * 100 + '%' } }, el('b', null, 'Lv ' + g.level)),
      el('div', null, el('h2', null, g.title), el('p', { class: 'cap' }, m.xpLine(g)), el('p', { class: 'cap' }, m.xpToday(g))))),
    tiles([['Streak', m.daysText(g.streak)], ['Best streak', m.daysText(g.best)]]),
    g.quests.length > 0 && card(['Today\'s quests', left && ' · ', left && el('span', { id: 'left' }, whole(left))], quests(g)),
    g.recent.length > 0 && card(`Latest badges · ${m.num(g.earned)} earned`, el('ul', { class: 'medals' }, g.recent.map(b => el('li', null, el('button', { type: 'button', tap: () => tell(b) }, medal(b), b.name, el('span', { class: 'sr' }, ', ' + b.tierName)))))),
    card(null, el('dl', { class: 'facts' }, m.facts(head).map(([label, value]) => el('div', null, el('dt', { class: 'cap' }, label), el('dd', null, whole(value)))))),
  ].filter(Boolean);
}
/** The page has pictures for some badge families; the others show their letter, as an app without an icon does. */
export const medal = b => el('span', { class: 'medal t' + b.tier, 'aria-hidden': 'true' }, self.BADGES.includes(b.art) ? el('img', { alt: '', src: 'badges/' + b.art + '.svg' }) : el('b', null, first(b.name)));
