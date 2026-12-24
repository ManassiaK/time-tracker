// model.js: the rules that the PC's answers (samples.test.mjs) do not hold, from the cases of PLAN-COMPANION.md, step 2.
import test from 'node:test';
import assert from 'node:assert/strict';
import * as m from '../app/model.js';

const HOUR = 3600, same = assert.deepEqual;
const NAMES = { v: 1, cats: ['Games', 'Work', 'Browsing', 'Social', 'Entertainment', 'System', 'Other', 'Deep work', 'Reading', 'A third'],
  apps: { code: ['Code', 'Work', 0], web: ['Firefox', 'Browsing', 0], chat: ['Chat', 'Social', 0], miner: ['Star Miner', 'Games', 0], shop: ['Game shop', 'Games', 2], quiet: ['Quiet', 'Other', 1] } };
const APPS = Object.keys(NAMES.apps);
/** Days as [day, [[hour, app, seconds, rule category]…]], today's among them, at 16:30 on the PC. */
function data(days, more = {}) {
  const today = '2026-12-23', cats = ['Games', 'Work'], months = {};
  const day = ([d, rows, rest]) => ({ d, r: rows.map(([h, app, s, c]) => [h, APPS.indexOf(app), c ? cats.indexOf(c) : -1, s]), ...rest });
  for (const x of days) if (x[0] !== today) (months[x[0].slice(0, 7)] ||= { v: 1, month: x[0].slice(0, 7), apps: APPS, cats, days: [] }).days.push(day(x));
  const now = days.find(x => x[0] === today), at = Date.UTC(2026, 11, 23, 15, 30) / 1000;
  return { names: NAMES, months, head: { v: 1, at, off: 60, dayStart: 4, today, first: days.map(x => x[0]).sort()[0], state: 'active', now: 0, until: 0, apps: APPS, cats,
    day: now ? day(now) : null, months: Object.fromEntries(Object.keys(months).map(k => [k, 'x'])), ...more } };
}

test('dates and clock times in the phone\'s own form, whatever the phone\'s language and time zone', () => {
  same(['2026-12-20', '2025-01-05', '2026-01-05'].map(d => m.shortDay(d, '2026-12-23')), ['20 Dec', '5 Jan 2025', '5 Jan']);
  same(['2026-12-23', '2025-03-01'].map(d => m.longDay(d, '2026-12-23')), ['Wednesday, 23 December', 'Saturday, 1 March 2025']);
  same([0, 59, 60, 11.99 * HOUR, 12 * HOUR, 15 * HOUR + 40 * 60 + 59.9, 23 * HOUR, 24 * HOUR, 25.5 * HOUR].map(m.clock),
    ['12:00 AM', '12:00 AM', '12:01 AM', '11:59 AM', '12:00 PM', '3:40 PM', '11:00 PM', '12:00 AM', '1:30 AM']);
  same([m.addDays('2028-02-28', 1), m.addDays('2026-03-01', -1), m.addDays('2026-12-31', 1)], ['2028-02-29', '2026-02-28', '2027-01-01']);
  same(['2026-12-21', '2026-12-23', '2026-12-27'].map(m.mondayOf), ['2026-12-21', '2026-12-21', '2026-12-21']);
  const { head } = data([]);
  same([m.madeAt(head), m.madeAt(head, true)], ['4:30 PM', '23 Dec, 4:30 PM']);
});

test('shares: a half goes to the even number, as on the PC', () => {
  same([0.125, 0.135, 0.005, 0.015, 0.999, 1, 0.0049].map(m.shareText), ['12%', '14%', '0%', '2%', '100%', '100%', '0%']);
});

test('changes: a new app has an empty cell, less than a minute is a dash', () => {
  same([m.changeText(60, 0.9), m.changeText(100, 1), m.changeText(59, 0), m.changeText(3000, 600), m.changeText(600, 2100), m.changeText(659, 600), m.changeText(660, 600)], ['', '▲ 1m', '–', '▲ 40m', '▼ 25m', '–', '▲ 1m']);
});

test('an app the names do not have yet, and colours by the PC\'s own order', () => {
  const d = data([['2026-12-23', [[9, 'code', 600]]]]);
  same([m.appName(d, 'code'), m.appName(d, 'nobody'), m.appCategory(d, 'nobody'), m.appName({ ...d, names: null }, 'code')], ['Code', 'Unknown app', 'Other', 'Unknown app']);
  same(['Work', 'Games', 'Browsing', 'Social', 'Entertainment', 'System', 'Other', 'Deep work', 'Reading', 'A third', 'nowhere', 'constructor'].map(c => m.colour(d, c)),
    ['work', 'games', 'browsing', 'social', 'fun', 'system', 'other', 'cyan', 'purple', 'other', 'other', 'other']);
});

test('the split bar leaves out what is under a second', () => {
  const d = data([['2026-12-23', [[9, 'code', 8460.4], [10, 'web', 0.9], [11, 'chat', 1]]]]);
  same(m.split(d, m.summary(d, d.head.today, d.head.today)), [{ name: 'Work', s: 8460.4, text: '2h 21m', colour: 'work' }, { name: 'Social', s: 1, text: '1s', colour: 'social' }]);
});

test('equal totals go by name, the first of equal hours is the busiest', () => {
  const d = data([['2026-12-23', [[1, 'web', 600], [23, 'code', 600], [9, 'miner', 600]]]]), sum = m.summary(d, d.head.today, d.head.today);
  same(sum.apps.map(a => a.name), ['Code', 'Firefox', 'Star Miner']);
  same(m.busiest(sum).key, '9', '1 AM is late in a day that starts at 4');
});

test('websites: one name whatever its case, over all browsers; the first spelling stays', () => {
  const d = data([['2026-12-22', [[9, 'web', 900]], { s: [[1, 'youtube', 60], [0, 'GitHub', 100]] }], ['2026-12-23', [[9, 'web', 900]], { s: [[1, 'YouTube', 90], [2, 'YOUTUBE', 1]] }]]);
  same(m.sites(d, '2026-12-22', '2026-12-23'), [{ name: 'youtube', s: 151 }, { name: 'GitHub', s: 100 }]);
});

test('games: row by row, a rule\'s game counts, a game that a rule calls work does not, a launcher never', () => {
  const d = data([['2026-12-23', [[9, 'miner', 1000], [10, 'miner', 500, 'Work'], [11, 'web', 700, 'Games'], [12, 'web', 5000], [13, 'shop', 9000], [14, 'shop', 9000, 'Games']]]]);
  same(m.games(d, '2026-12-23', '2026-12-23'), [{ id: 'miner', name: 'Star Miner', s: 1000 }, { id: 'web', name: 'Firefox', s: 700 }]);
});

test('against before: today is cut at the same time, a past day is not', () => {
  const rows = [[3, 'code', 60], [9, 'code', 1000], [16, 'code', 2000], [17, 'code', 4000]];
  const d = data([['2026-12-21', rows], ['2026-12-22', rows], ['2026-12-23', [[9, 'code', 5000]]]]);
  const now = m.comparison(d, '2026-12-23', '2026-12-23'), past = m.comparison(d, '2026-12-22', '2026-12-22');
  same([now.label, now.current, now.previous], ['vs yesterday at this time', 5000, 2000], 'half of the hour from 4 PM, and nothing after it: 3 AM is late');
  same([past.label, past.previous], ['vs the day before', 7060]);
  same(m.chip(now, m.summary(d, '2026-12-23', '2026-12-23').cats), { text: '▲ 50m more than yesterday at this time', tone: 1 });
});

test('no comparison: for all time, when recording began too late, while a month is not here', () => {
  const late = first => data([[first, [[9, 'code', 100]]], ['2026-12-23', [[9, 'code', 100]]]]);
  same([m.comparison(late('2026-12-11'), '2026-12-17', '2026-12-23') !== null, m.comparison(late('2026-12-12'), '2026-12-17', '2026-12-23')], [true, null], 'one missing day of seven is fine, two are not');
  const d = data([['2026-10-30', [[9, 'code', 100]]], ['2026-11-28', [[9, 'code', 100]]], ['2026-12-23', [[9, 'code', 100]]]]);
  same(m.comparison(d, d.head.first, d.head.today, true), null);
  same(m.monthsOf(d.head, '2026-11-01', '2026-12-23'), ['2026-11']);
  same(m.comparison(d, '2026-11-24', '2026-12-23').previous, 100, 'October\'s day is one of the 30 before');
  delete d.months['2026-10'];
  same([m.missing(d, '2026-10-01', '2026-12-23'), m.comparison(d, '2026-11-24', '2026-12-23')], [['2026-10'], null]);
});

test('the edges: one bar a day up to 92 days, weeks from the Monday before, a fifth of the days may be missing', () => {
  const d = data([['2026-08-20', [[9, 'code', 100]]], ['2026-12-23', [[9, 'code', 100]]]]), kind = start => m.summary(d, start, '2026-12-23').kind;
  same([kind('2026-09-23'), kind('2026-09-22')], ['day', 'week']);
  const all = m.summary(d, '2026-08-20', '2026-12-23');
  same([all.days, all.bars.length, all.bars[0].key, all.bars[0].s, all.bars.at(-1).key], [126, 19, '2026-08-17', 100, '2026-12-21']);
  const first = day => { const x = data([[day, [[9, 'code', 100]]], ['2026-12-23', [[9, 'code', 100]]]]), p = m.period(x.head, '30'); return [m.comparison(x, p.start, p.end) !== null, m.summary(x, p.start, p.end).days]; };
  same([first('2026-10-31'), first('2026-11-01'), first('2026-12-20')], [[true, 30], [false, 30], [false, 4]], 'six days of thirty, seven; and the average is over the days since the first');
});

test('today comes from head alone, even if a month had it too', () => {
  const d = data([['2026-12-22', [[9, 'code', 100]]], ['2026-12-23', [[9, 'code', 50]]]]);
  d.months['2026-12'].days.push({ d: '2026-12-23', r: [[9, 0, -1, 40]] });
  same(m.summary(d, '2026-12-22', '2026-12-23').total, 150);
});

test('the top apps: five, without what is not tracked or under 30 seconds', () => {
  const top = rows => { const d = data([['2026-12-23', rows]]), t = m.topApps(m.summary(d, '2026-12-23', '2026-12-23')); return [t.top.map(a => a.name), t.more]; };
  same(top([[9, 'code', 30], [9, 'web', 29.9], [9, 'quiet', 5000]]), [['Code'], null]);
  const names = Object.fromEntries('abcdefgh'.split('').map(x => [x, [x.toUpperCase(), 'Other', 0]])), many = n => {
    const d = { names: { v: 1, cats: [], apps: names }, months: {}, head: { ...data([]).head, first: '2026-12-23', apps: Object.keys(names), day: { d: '2026-12-23', r: Array.from({ length: n }, (_, i) => [9, i, -1, 900 - i]), on: 0 } } };
    const t = m.topApps(m.summary(d, '2026-12-23', '2026-12-23')); return [t.top.map(a => a.name).join(''), t.more];
  };
  same([many(5), many(6), many(8)], [['ABCDE', null], ['ABCDE', '+1 more app'], ['ABCDE', '+3 more apps']]);
});

test('the chip\'s tone: categories that only the time before had count too', () => {
  const chip = (now, was) => { const d = data([['2026-12-22', was], ['2026-12-23', now]]); return m.chip(m.comparison(d, '2026-12-23', '2026-12-23'), m.summary(d, '2026-12-23', '2026-12-23').cats); };
  same(chip([[9, 'web', 100]], [[9, 'chat', 3000]]), { text: '▼ 48m less than yesterday at this time', tone: 1 }, 'less Social is good news');
  same(chip([[9, 'chat', 3000]], [[9, 'web', 100]]).tone, -1);
  same(chip([[9, 'code', 1299]], [[9, 'code', 1000]]).tone, 0, 'under five minutes');
  same(chip([[9, 'code', 59]], [[9, 'code', 59]]), null);
  same(chip([[9, 'code', 100]], [[9, 'code', 59]]).text, 'About the same as yesterday at this time');
});

test('an app\'s own days: only its time, in the period\'s bars', () => {
  const d = data([['2026-12-20', [[9, 'code', 100], [9, 'web', 50]]], ['2026-12-23', [[9, 'code', 30], [10, 'code', 3]]]]), p = m.period(d.head, '30'), sum = m.summary(d, p.start, p.end, 'code');
  same([sum.total, sum.bars.length, sum.bars.filter(b => b.s).map(b => [b.key, b.s])], [133, 30, [['2026-12-20', 100], ['2026-12-23', 33]]]);
});

test('all time on the very first day is one day, and shows a day\'s tiles', () => {
  const d = data([['2026-12-23', [[9, 'code', 700]], { on: 30, fl: [32400, 33100] }]]), p = m.period(d.head, 'all'), sum = m.summary(d, p.start, p.end);
  same(m.periodTiles(d, sum), [['Busiest hour', '9 AM · 11m'], ['Most used', 'Code'], ['First – last', '9:00 AM – 9:11 AM'], ['Apps', '1']]);
});

test('a PC with nothing yet: no first day, no rows, and nothing breaks', () => {
  const d = data([], { first: null, state: 'none', now: -1 });
  for (const { key, days } of m.PERIODS) {
    const p = m.period(d.head, key), sum = m.summary(d, p.start, p.end);
    same([sum.total, sum.days, m.comparison(d, p.start, p.end, p.all), m.busiest(sum), m.list(d, sum, null), m.games(d, p.start, p.end)], [0, days || 1, null, null, [], []], key);
  }
  same(m.dayTiles(d, m.summary(d, '2026-12-23', '2026-12-23')), [['Most used', '—'], ['Apps', '0']]);
});

test('level, XP, streak and quests', () => {
  const g = { level: 98, xp: 12340, levelStart: 12000, nextLevel: 13000, todayXp: 180, streak: 57, todayCounts: true };
  same([m.levelPart(g), m.xpLine(g), m.xpToday(g), m.streakLine(g)], [0.34, '12,340 of 13,000 XP · 660 to go', '+180 XP today', '57-day streak']);
  same([{ ...g, xp: 14000 }, { ...g, xp: 1 }, { ...g, nextLevel: 12000 }].map(m.levelPart), [1, 0, 0]);
  same(m.xpLine({ ...g, xp: 14000 }), '14,000 of 13,000 XP · 0 to go');
  same([m.daysText(57), m.daysText(1), m.daysText(0), m.daysText(1200)], ['57 days', '1 day', '0 days', '1,200 days']);
  same([m.questsLeft(42889, 600), m.questsLeft(500, 9000), m.questsLeft(-1, 5)], ['New quests in 11h 45m', 'New quests in 1m', null], 'the time since counts');
  same(['cat', 'app', 'site'].map(kind => m.limitKind({ kind })), ['category', 'app', 'website']);
});

test('the line at the top', () => {
  const d = data([['2026-12-23', [[9, 'code', 700]]]]), line = (o, head = {}) => m.topLine({ ...d, head: { ...d.head, ...head } }, { age: { seconds: 130, longAgo: false }, ...o });
  same(line({}), { text: 'Tracking · Code · updated 2 min ago', under: null });
  same(line({ sample: true, age: null }).text, 'Tracking · Code · Sample data');
  same(line({ age: { seconds: 130, longAgo: true } }).text, 'Tracking · Code · as of 23 Dec, 4:30 PM');
  same(m.topLine({ ...d, names: null }, { age: { seconds: 5, longAgo: false } }).text, 'Tracking · updated just now', 'the name comes with the names');
  same(line({}, { state: 'paused', now: -1, until: d.head.at + 600 }).text, 'Paused until 4:40 PM · updated 2 min ago');
  same([undefined, 'offline', 'relay', 'unread', 'waiting', 'gone', 'version'].map(problem => m.topLine({ head: null }, { problem }).text),
    ['Waiting for the PC\'s first copy', 'Offline', 'Can\'t reach the relay', 'The PC\'s copy could not be read', 'Waiting for the PC\'s first copy', 'This PC no longer shares with this phone.', 'Update this page']);
});

test('a day\'s page: its title, what stands there when it is empty, its hours as sentences, the limits\' bars', () => {
  const d = data([['2026-12-20', [[9, 'code', 60]]], ['2026-12-23', [[9, 'code', 1200], [9, 'web', 300], [15, 'miner', 30]]]]), { head } = d;
  same(['2026-12-23', '2026-12-22', '2026-12-20', '2025-12-20'].map(x => m.dayTitle(head, x)), ['Today', 'Yesterday', '20 Dec', '20 Dec 2025']);
  same(m.around('2026-12-01'), ['2026-11-30', '2026-12-01']);
  same([m.nothingText(head, head.today), m.nothingText(head, '2026-12-22'), m.nothingText({ ...head, first: null }, head.today)],
    ['Nothing recorded yet today.', 'Nothing recorded on this day.', 'Nothing yet. Use your PC and apps will show up here.']);
  same(m.hourTexts(m.summary(d, head.today, head.today)), ['9 AM: 25m. Work 20m, Browsing 5m', '3 PM: 30s. Games 30s']);
  same([{ kind: 'cat', name: 'Games', limit: 200, used: 50 }, { kind: 'app', name: 'Code', limit: 10, used: 50 }, { kind: 'site', name: 'x', limit: 0, used: 0 }].map(l => m.limitBar(d, l)),
    [{ part: .25, colour: 'games' }, { part: 1, colour: null }, { part: 1, colour: null }]);
});
