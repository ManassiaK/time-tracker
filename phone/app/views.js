// The screens, as elements. Names from the feed (apps, sites, quests, badges) are other people's text: they get in as text
// and never as markup, so nothing here, or anywhere in this folder, builds markup out of strings (a test looks).
import * as m from './model.js';

const SVG = 'http://www.w3.org/2000/svg';
const ICONS = {   // Google's Material icons
  refresh: 'M17.65 6.35A7.958 7.958 0 0 0 12 4c-4.42 0-7.99 3.58-7.99 8s3.57 8 7.99 8c3.73 0 6.84-2.55 7.73-6h-2.08A5.99 5.99 0 0 1 12 18c-3.31 0-6-2.69-6-6s2.69-6 6-6c1.66 0 3.14.69 4.22 1.78L13 11h7V4l-2.35 2.35z',
  cog: 'M19.43 12.98c.04-.32.07-.64.07-.98 0-.34-.03-.66-.07-.98l2.11-1.65c.19-.15.24-.42.12-.64l-2-3.46c-.09-.16-.26-.25-.44-.25-.06 0-.12.01-.17.03l-2.49 1c-.52-.4-1.08-.73-1.69-.98l-.38-2.65C14.46 2.18 14.25 2 14 2h-4c-.25 0-.46.18-.49.42l-.38 2.65c-.61.25-1.17.59-1.69.98l-2.49-1c-.06-.02-.12-.03-.18-.03-.17 0-.34.09-.43.25l-2 3.46c-.13.22-.07.49.12.64l2.11 1.65c-.04.32-.07.65-.07.98 0 .33.03.66.07.98l-2.11 1.65c-.19.15-.24.42-.12.64l2 3.46c.09.16.26.25.44.25.06 0 .12-.01.17-.03l2.49-1c.52.4 1.08.73 1.69.98l.38 2.65c.03.24.24.42.49.42h4c.25 0 .46-.18.49-.42l.38-2.65c.61-.25 1.17-.59 1.69-.98l2.49 1c.06.02.12.03.18.03.17 0 .34-.09.43-.25l2-3.46c.12-.22.07-.49-.12-.64l-2.11-1.65zm-1.98-1.71c.04.31.05.52.05.73 0 .21-.02.43-.05.73l-.14 1.13.89.7 1.08.84-.7 1.21-1.27-.51-1.04-.42-.9.68c-.43.32-.84.56-1.25.73l-1.06.43-.16 1.13-.2 1.35h-1.4l-.19-1.35-.16-1.13-1.06-.43c-.43-.18-.83-.41-1.23-.71l-.91-.7-1.06.43-1.27.51-.7-1.21 1.08-.84.89-.7-.14-1.13c-.03-.31-.05-.54-.05-.74s.02-.43.05-.73l.14-1.13-.89-.7-1.08-.84.7-1.21 1.27.51 1.04.42.9-.68c.43-.32.84-.56 1.25-.73l1.06-.43.16-1.13.2-1.35h1.39l.19 1.35.16 1.13 1.06.43c.43.18.83.41 1.23.71l.91.7 1.06-.43 1.27-.51.7 1.21-1.07.85-.89.7.14 1.13zM12 8c-2.21 0-4 1.79-4 4s1.79 4 4 4 4-1.79 4-4-1.79-4-4-4zm0 6c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2z',
  back: 'M15.41 7.41 14 6l-6 6 6 6 1.41-1.41L10.83 12z', on: 'M10 6 8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z',
  up: 'M4 12l1.41 1.41L11 7.83V20h2V7.83l5.58 5.59L20 12l-8-8-8 8z', down: 'M20 12l-1.41-1.41L13 16.17V4h-2v12.17l-5.58-5.59L4 12l8 8 8-8z',
  flame: 'M12 12.9l-2.13 2.09c-.56.56-.87 1.29-.87 2.07C9 18.68 10.35 20 12 20s3-1.32 3-2.94c0-.78-.31-1.52-.87-2.07L12 12.9zM16 6l-.44.55C14.38 8.02 12 7.19 12 5.3V2S4 6 4 13c0 2.92 1.56 5.47 3.89 6.86-.56-.79-.89-1.76-.89-2.8 0-1.32.52-2.56 1.47-3.5L12 10.1l3.53 3.47c.95.93 1.47 2.17 1.47 3.5 0 1.02-.31 1.96-.85 2.75 1.89-1.15 3.29-3.06 3.71-5.3.66-3.55-1.07-6.9-3.86-8.52z',
  tick: 'M9 16.17 4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z', cross: 'M19 6.41 17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z',
  today: 'M10 20v-6h4v6h5v-8h3L12 3 2 12h3v8z', history: 'M5 9.2h3V19H5zM10.6 5h2.8v14h-2.8zm5.6 8H19v6h-2.8z',
  apps: 'M4 8h4V4H4v4zm6 12h4v-4h-4v4zm-6 0h4v-4H4v4zm0-6h4v-4H4v4zm6 0h4v-4h-4v4zm6-10v4h4V4h-4zm-6 4h4V4h-4v4zm6 6h4v-4h-4v4zm0 6h4v-4h-4v4z',
  progress: 'M19 5h-2V3H7v2H5c-1.1 0-2 .9-2 2v1c0 2.55 1.92 4.63 4.39 4.94.63 1.5 1.98 2.63 3.61 2.96V19H7v2h10v-2h-4v-3.1c1.63-.33 2.98-1.46 3.61-2.96C19.08 12.63 21 10.55 21 8V7c0-1.1-.9-2-2-2zM5 8V7h2v3.82C5.84 10.4 5 9.3 5 8zm14 0c0 1.3-.84 2.4-2 2.82V7h2v1z',
  clock: 'M11.99 2C6.47 2 2 6.48 2 12s4.47 10 9.99 10C17.52 22 22 17.52 22 12S17.52 2 11.99 2zM12 20c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.5-13H11v6l5.25 3.15.75-1.23-4.5-2.67z',
  lock: 'M18 8h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm-6 9c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2zm3.1-9H8.9V6c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2z',
};

/** An element. `props`: class, tap (a click), style ({ property: value }), anything else is an attribute; false leaves it
 *  out. Children that are text stay text; null and false are left out. */
export function el(tag, props, ...children) {
  const e = document.createElement(tag);
  for (const [name, value] of Object.entries(props || {})) {
    if (value === false || value === null || value === undefined) continue;
    if (name === 'class') e.className = value;
    else if (name === 'tap') e.addEventListener('click', value);
    else if (name === 'style') for (const [property, v] of Object.entries(value)) e.style.setProperty(property, v);
    else e.setAttribute(name, value === true ? '' : value);
  }
  e.append(...children.flat().filter(c => c !== null && c !== false && c !== undefined));
  return e;
}
export function icon(name) {
  const svg = document.createElementNS(SVG, 'svg'), path = document.createElementNS(SVG, 'path');
  svg.setAttribute('viewBox', '0 0 24 24'); svg.setAttribute('aria-hidden', 'true');
  path.setAttribute('d', ICONS[name]); svg.append(path);
  return svg;
}
const paint = name => ({ background: `var(--${name})` });
/** A time never breaks inside: "9:10 AM", "1h 05m". */
const whole = text => text.replace(/(\d) (AM|PM)/g, '$1\u00a0$2').replace(/(\dh) (\d)/g, '$1\u00a0$2');
const card = (title, ...inside) => el('section', { class: 'card' }, title && el('h2', null, title), ...inside);
const track = (part, colour, more) => el('span', { class: 'track' + (more ? ' ' + more : ''), 'aria-hidden': 'true' },
  el('i', { style: { width: Math.max(0, Math.min(1, part)) * 100 + '%', ...(colour ? paint(colour) : {}) } }));

// ---- the frame around the screens
export const SCREENS = [['today', 'Today'], ['history', 'History'], ['apps', 'Apps'], ['progress', 'Progress']];

/** The header, the place for a screen and the bar at the bottom, made once: { root, set }. */
export function frame({ refresh, settings, go }) {
  const title = el('h1', { tabindex: '-1' }), dot = el('i', { class: 'dot', 'aria-hidden': 'true' }), line = el('span'), under = el('small');
  const again = el('button', { class: 'round', type: 'button', 'aria-label': 'Refresh', tap: refresh }, icon('refresh'));
  const main = el('main'), tabs = SCREENS.map(([key, name]) => el('button', { type: 'button', tap: () => go(key) }, el('span', { class: 'pill' }, icon(key)), name));
  const root = el('div', { class: 'app' },
    el('header', { class: 'bar' },
      el('div', { class: 'row' }, title, again, el('button', { class: 'round', type: 'button', 'aria-label': 'Phone and PC', tap: settings }, icon('cog'))),
      el('p', { class: 'fresh' }, dot, el('span', null, line, ' ', under))),
    main, el('nav', { class: 'nav', 'aria-label': 'Screens' }, el('div', null, tabs)));
  return {
    root, main, title,
    /** `top`: model.js's topLine. `mood`: on, away or empty, the dot's colour; the line says the same in words. */
    set({ screen, name, top, mood, busy }) {
      title.textContent = name; line.textContent = top.text; under.textContent = top.under || '';
      dot.className = 'dot' + (mood ? ' ' + mood : '');
      again.classList.toggle('busy', busy); again.setAttribute('aria-busy', String(busy));
      SCREENS.forEach(([key], i) => key === screen ? tabs[i].setAttribute('aria-current', 'page') : tabs[i].removeAttribute('aria-current'));
    },
  };
}

/** A line beside the numbers, with a button or without. */
export const note = (text, button, tap, plain) => el('div', { class: 'note' + (plain ? ' plain' : '') }, el('p', null, text), button && el('button', { type: 'button', tap }, button));
/** A card instead of numbers. */
export const empty = (title, text, button, tap) => el('section', { class: 'card empty' }, el('h2', null, title), el('p', null, text), button && el('button', { class: 'btn tonal', type: 'button', tap }, button));

// ---- a day
/** One day, top to bottom. `state`: how its month is (feed.js's blob), `age`: of an older copy of it. */
export function day({ data, day, state = 'ok', age = 0, show, go }) {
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
    any && hours(data, sum),
    any && el('dl', { class: 'tiles' }, m.dayTiles(data, sum).map(([label, value]) => el('div', { class: 'tile' }, el('dt', { class: 'cap' }, label), el('dd', null, whole(value))))),
    isToday && head.game && streak(head.game),
    any && top(data, sum, isToday, go),
    isToday && head.limits.length > 0 && limits(data),
  ].filter(Boolean);
}

const chipOf = ({ text, tone }) => el('p', { class: 'chip' + (tone > 0 ? ' good' : tone < 0 ? ' bad' : '') },
  /^[▲▼]/.test(text) && icon(text[0] === '▲' ? 'up' : 'down'), el('span', null, whole(text.replace(/^[▲▼] /, ''))));

function hours(data, sum) {
  const colours = sum.cats.map(c => [c.name, m.colour(data, c.name)]);
  return card('By hour',
    el('div', { class: 'hours', 'aria-hidden': 'true' }, sum.bars.map(b => el('span', { style: b.s > 0 ? { height: Math.min(100, Math.max(6, b.s / 36)) + '%' } : {} },
      colours.filter(([name]) => b.cats.get(name) > 0).map(([name, colour]) => el('i', { style: { 'flex-grow': b.cats.get(name), 'flex-basis': '0', ...paint(colour) } }))))),
    el('p', { class: 'axis', 'aria-hidden': 'true' }, sum.bars.filter((b, i) => i % 4 === 0).map(b => el('span', null, m.hourLabel(+b.key)))),
    el('ul', { class: 'sr' }, m.hourTexts(sum).map(text => el('li', null, text))));
}

const streak = game => el('section', { class: 'card' },
  el('div', { class: 'streak' }, icon('flame'), el('b', null, m.streakLine(game)), el('span', { class: 'level' }, 'Lv ' + game.level), track(m.levelPart(game), null, 'thick'), el('span', { class: 'sr' }, m.xpLine(game))),
  quests(game));

/** Today's quests. The feed's own words, so the page knows no quest by name. */
export const quests = game => el('ul', { class: 'quests' }, game.quests.map(q => el('li', { class: q.done ? 'done' : q.missed ? 'missed' : false },
  el('span', { class: 'tick', 'aria-hidden': 'true' }, q.done ? icon('tick') : q.missed && icon('cross')),
  el('span', { class: 'what' }, q.bonus && el('span', { class: 'tag' }, 'Bonus'), q.bonus && ' ', q.text), el('span', { class: 'how' }, whole(q.progress)))));

function top(data, sum, isToday, go) {
  const { top, more } = m.topApps(sum);
  return top.length > 0 && card(isToday ? 'Top apps today' : 'Top apps',
    el('ul', { class: 'rows' }, top.map(a => el('li', null, letter(a.name), el('span', { class: 'name' }, a.name), el('span', { class: 'time' }, m.dur(a.s)), track(a.s / sum.total, m.colour(data, m.appCategory(data, a.id)))))),
    more && el('button', { class: 'more', type: 'button', tap: () => go('apps') }, more));
}
const letter = name => el('span', { class: 'letter', 'aria-hidden': 'true' }, (Array.from(name.trim())[0] || '?').toUpperCase());

const limits = data => card('Limits', el('ul', { class: 'limits' }, data.head.limits.map(l => {
  const bar = m.limitBar(data, l);
  return el('li', { class: l.over ? 'over' : false }, el('p', { class: 'limit' }, el('span', { class: 'name' }, l.name + ' ', el('span', { class: 'cap' }, m.limitKind(l))), el('b', null, whole(m.limitText(l)))), track(bar.part, l.over ? null : bar.colour, 'thick'));
})));

// ---- before there are numbers
/** The first start. `trouble`: why a code did not work, `retry`: tries it again; `canPair` is false until there is a relay. */
export const pair = ({ canPair, busy, trouble, retry, paste, sample }) => el('main', { class: 'pair' },
  el('p', { class: 'logo' }, icon('clock')),
  el('h1', { tabindex: '-1' }, 'Your PC\'s time, on your phone'),
  el('p', null, 'Time Tracker on your PC sends an encrypted copy of your totals here. Only this phone can read it.'),
  trouble && el('p', { class: 'trouble', role: 'alert' }, trouble),
  canPair ? el('ol', { class: 'steps' }, [
    ['On your PC, open Time Tracker and choose ', el('b', null, 'Tools > Phone'), '.'], ['Choose ', el('b', null, 'Set up'), ', then ', el('b', null, 'Show code'), '.'],
    ['Point this phone\'s camera at the code and open the link.']].map((step, i) => el('li', null, el('i', { 'aria-hidden': 'true' }, String(i + 1)), el('span', null, step))))
    : el('p', { class: 'trouble calm' }, 'Pairing isn\'t open yet. Until it is, this page shows sample data only.'),
  el('div', { class: 'gap' }),
  canPair && retry && el('button', { class: 'btn', type: 'button', disabled: busy, tap: retry }, 'Try again'),
  canPair && el('button', { class: 'btn' + (retry ? ' tonal' : ''), type: 'button', disabled: busy, tap: paste }, busy ? 'Pairing…' : 'Paste a code instead'),
  el('button', { class: 'btn' + (canPair ? ' text' : ''), type: 'button', disabled: busy, tap: sample }, 'Look around with sample data'),
  el('p', { class: 'small' }, icon('lock'), el('span', null, 'No account. The copy online is locked with a key that exists only on your PC and this phone.')));

export const tooOld = () => el('main', { class: 'pair' }, el('p', { class: 'logo' }, icon('clock')), el('h1', null, 'This browser is too old'),
  el('p', null, 'Time Tracker\'s page unlocks its numbers on the phone itself, and this browser cannot do that yet. It takes iOS 16.4, Chrome 80, Firefox 113, or newer.'));

// ---- over the screen
/** Shows a dialog until it is closed: gives what `close(…)` was called with, null when it was dismissed. */
function over(className, make) {
  return new Promise(done => {
    let answer = null;
    const box = el('dialog', { class: className, 'aria-labelledby': 'over' }), close = value => { answer = value; box.close(); };
    box.append(...make(close));
    box.addEventListener('click', e => { if (e.target === box) box.close(); });          // beside it
    box.addEventListener('close', () => { box.remove(); done(answer); });
    document.body.append(box); box.showModal();
  });
}
export const ask = (title, text, yes, no) => over('', close => [el('h2', { id: 'over' }, title), el('p', null, text),
  el('button', { class: 'btn', type: 'button', tap: () => close(true) }, yes), no && el('button', { class: 'btn text', type: 'button', tap: () => close(false) }, no)]);

/** The box for a code: gives the code, or null. `codeIn` finds it in what was typed. */
export const askCode = codeIn => over('', close => {
  const wrong = el('p', { class: 'trouble', role: 'alert' });
  const box = el('input', { id: 'code', type: 'text', autocomplete: 'off', autocapitalize: 'off', autocorrect: 'off', spellcheck: 'false', enterkeyhint: 'go' });
  const take = () => { const code = codeIn(box.value); if (code) close(code); else { wrong.textContent = 'That is not a code. It is the link from the PC, or the 22 characters at its end.'; box.focus(); } };
  box.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); take(); } });      // else the button under the dialog gets the key too
  return [el('h2', { id: 'over' }, 'Paste a code'), el('p', null, 'The link the PC shows under Show code, or the 22 characters at its end. It works once.'),
    el('label', { for: 'code' }, 'Code or link'), box, wrong,
    el('button', { class: 'btn', type: 'button', tap: take }, 'Pair'), el('button', { class: 'btn text', type: 'button', tap: () => close(null) }, 'Cancel')];
});

/** The sheet behind the cog. */
export const sheet = look => over('sheet', () => {
  const choices = [['system', 'System'], ['dark', 'Dark'], ['light', 'Light']].map(([key, name]) => el('button', { type: 'button', tap: () => { look.set(key); mark(); }, 'data-look': key }, name));
  const mark = () => choices.forEach(b => b.setAttribute('aria-pressed', String(b.dataset.look === look.get())));
  mark();
  return [el('p', { class: 'grab' }), el('h2', { id: 'over' }, 'Phone and PC'), el('p', { id: 'looks' }, 'Look'), el('div', { class: 'seg', role: 'group', 'aria-labelledby': 'looks' }, choices)];
});
