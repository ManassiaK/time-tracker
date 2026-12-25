// Holds model.js against a set of the PC's own answers: the file PLAN-DESKTOP.md describes as expected.json.
import assert from 'node:assert/strict';
import * as m from '../../site/app/model.js';

/** The blobs of a folder as model.js wants them. */
export function opened(blobs) {
  const months = {};
  for (const name of Object.keys(blobs)) if (name.startsWith('m-')) months[name.slice(2)] = JSON.parse(blobs[name]);
  return { head: JSON.parse(blobs.head), names: JSON.parse(blobs.names), months };
}

/** The PC writes "Dec 19" and "Dec 19, 2025" there; the phone's own form is "19 Dec" and "19 Dec 2025". */
const phoneDate = text => text.replace(/^([A-Z][a-z]{2}) (\d{1,2})(?:, (\d{4}))? · /, (_, month, day, year) => `${day} ${month}${year ? ' ' + year : ''} · `);
const same = (got, wanted, what) => assert.deepEqual(got, wanted, what);
/** The file has seconds with three decimals. */
const near = (got, wanted, what) => assert.ok(Math.abs(got - wanted) < 0.00051, `${what}: ${got}, the PC has ${wanted}`);

/** Every number and text of the PC's answers, one by one. Gives how many were compared. */
export function compare(data, pc) {
  let count = 0;
  const all = (got, wanted, what, one) => { same(got.length, wanted.length, what + ': how many'); wanted.forEach((w, i) => { one(got[i], w, `${what} ${i}`); count++; }); };
  const each = (list, what, one) => list.forEach((w, i) => { one(w, `${what} ${i}`); count++; });
  const time = (got, w, what) => { same(got.name, w.name, what); near(got.s, w.s, what); same(m.dur(got.s), w.text, what); if (w.id) same(got.id, w.id, what); };

  each(pc.dur, 'dur', w => { same(m.dur(w.s), w.dur); same(m.durShort(w.s), w.short); });
  each(pc.hourLabel, 'hourLabel', w => { same(m.hourLabel(w.h, false), w.long); same(m.hourLabel(w.h, true), w.short); });
  each(pc.clip, 'clip', w => same(m.clip(w.text, w.max), w.out));
  each(pc.span, 'span', w => same(m.span(w.s), w.text));
  each(pc.limits, 'limits', (w, what) => { same(m.limitText(w), w.text, what); same(m.dur(w.used), w.usedText); same(m.dur(w.limit), w.limitText); });
  each(pc.states, 'states', (w, what) => same(m.stateLine(w.state, w.name, w), w.line, what + ' ' + w.state));
  each(pc.game.streak, 'streak', w => same(m.streakLine(w), w.line));
  each(pc.game.countdown, 'countdown', w => same(m.questsLeft(w.left), w.text === undefined ? null : w.text));

  const { today } = data.head, day = m.summary(data, today, today), glance = m.topApps(day);
  same([pc.clock.today, pc.clock.dayStart, pc.clock.at, pc.clock.off], [today, data.head.dayStart, data.head.at, data.head.off], 'the clock');
  same(day.bars.map(b => +b.key), pc.hourOrder.map(Number), 'hourOrder');
  same([m.dur(day.total), glance.more], [pc.glance.total, pc.glance.more === undefined ? null : pc.glance.more], 'glance');
  all(glance.top, pc.glance.top, 'glance', time);
  each(pc.dayTiles, 'dayTiles', w => same(m.dayTiles(data, m.summary(data, w.d, w.d)), w.tiles, 'the tiles of ' + w.d));

  same(pc.periods.map(p => p.key), m.PERIODS.map(p => p.key), 'the periods');
  for (const w of pc.periods) {
    const p = m.period(data.head, w.key), what = 'period ' + w.key;
    same([p.start, p.end], [w.start, w.end], what);
    const sum = m.summary(data, p.start, p.end), c = m.comparison(data, p.start, p.end, p.all), chip = m.chip(c, sum.cats), top = m.busiest(sum);
    near(sum.total, w.total, what); near(sum.avg, w.avg, what + ', average');
    same([m.dur(sum.total), sum.days, m.dur(sum.avg), sum.kind], [w.totalText, w.days, w.avgText, w.kind], what);
    same(!!c, !!w.cmp, what + ': compared or not');
    if (c) { same(c.label, w.cmp.label, what); near(c.current, w.cmp.current, what); near(c.previous, w.cmp.previous, what + ', before'); }
    same(chip, w.chip || null, what + ': the chip');
    all(sum.bars, w.bars, what + ', bar', (got, [key, s], at) => { same(got.key, key, at); near(got.s, s, at); });
    same(top && [top.key, m.dur(top.s)], w.busiest ? [w.busiest.key, w.busiest.text] : null, what + ': the busiest');
    all(sum.cats, w.cats, what + ', category', time);
    if (w.tiles) same(m.periodTiles(data, sum), w.tiles.map(([label, value]) => [label, phoneDate(value)]), what + ': the tiles');
    all(m.list(data, sum, c, false), w.apps, what + ', app', (got, a, at) => { time(got, a, at); same([got.text, got.share, got.ignored, got.change], [a.text, a.share, a.ignored, a.change], at + ' ' + a.name); });
    all(m.sites(data, p.start, p.end), w.sites, what + ', website', time);
    all(m.games(data, p.start, p.end), w.games, what + ', game', time);
    count += 12;
  }
  return count;
}
