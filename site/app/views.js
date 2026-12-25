// The screens, as elements. Names from the feed (apps, sites, quests, badges) are other people's text: they get in as text
// and never as markup, so nothing here, or anywhere in this folder, builds markup out of strings (a test looks).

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
export const paint = name => ({ background: `var(--${name})` });
/** A time never breaks inside: "9:10 AM", "1h 05m". */
export const whole = text => text.replace(/(\d) (AM|PM)/g, '$1\u00a0$2').replace(/(\dh) (\d)/g, '$1\u00a0$2');
export const card = (title, ...inside) => el('section', { class: 'card' }, title && el('h2', null, title), ...inside);
export const track = (part, colour, more) => el('span', { class: 'track' + (more ? ' ' + more : ''), 'aria-hidden': 'true' },
  el('i', { style: { width: Math.max(0, Math.min(1, part)) * 100 + '%', ...(colour ? paint(colour) : {}) } }));

/** Buttons of which one is on. `options`: [{ key, label }]. */
const choice = className => (label, options, chosen, pick) => el('div', { class: className, role: 'group', 'aria-label': label }, options.map(o =>
  el('button', { type: 'button', id: label.toLowerCase() + '-' + o.key, 'aria-pressed': String(o.key === chosen), tap: () => pick(o.key) }, o.label)));
export const chips = choice('chips'), seg = choice('seg');

// ---- the frame around the screens
export const SCREENS = [['today', 'Today'], ['history', 'History'], ['apps', 'Apps'], ['progress', 'Progress']];

/** The header, the place for a screen and the bar at the bottom, made once: { root, set }. */
export function frame({ refresh, settings, go, back }) {
  const title = el('h1', { tabindex: '-1' }), dot = el('i', { class: 'dot', 'aria-hidden': 'true' }), line = el('span'), under = el('small');
  const again = el('button', { class: 'round', type: 'button', 'aria-label': 'Refresh', tap: refresh }, icon('refresh'));
  const arrow = el('button', { class: 'round', type: 'button', 'aria-label': 'Back', hidden: true, tap: back }, icon('back'));
  const main = el('main'), tabs = SCREENS.map(([key, name]) => el('button', { type: 'button', tap: () => go(key) }, el('span', { class: 'pill' }, icon(key)), name));
  const cog = el('button', { class: 'round', type: 'button', tap: settings }, icon('cog'));
  const root = el('div', { class: 'app' },
    el('header', { class: 'bar' },
      el('div', { class: 'top' }, arrow, title, again, cog),
      el('p', { class: 'fresh' }, dot, el('span', null, line, ' ', under))),
    main, el('nav', { class: 'nav', 'aria-label': 'Screens' }, el('div', null, tabs)));
  return {
    root, main, title,
    /** `top`: model.js's topLine. `mood`: on, away or empty, the dot's colour; the line says the same in words.
     *  `inner`: a page inside a screen, with a way back. `news`: a newer version of the page waits. */
    set({ screen, name, top, mood, busy, inner, news }) {
      arrow.hidden = !inner;
      cog.classList.toggle('news', news); cog.setAttribute('aria-label', 'Phone and PC' + (news ? ', update ready' : ''));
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

/** In a Safari tab that is paired: how the Home Screen app gets the key. `how`: feed.js's `hand`; `hint`: what came of a tap. */
export const handOver = ({ how, hint, copy, forget, stay }) => el('section', { class: 'card hand' }, el('h2', null, 'Put it on your Home Screen'),
  el('p', null, how === 'over' ? 'The time for that is over. Choose Show code on the PC and open the new code here to start again.' : 'In Safari a pairing can be gone after a week without a visit. The app on your Home Screen keeps it.'),
  how !== 'over' && steps([['Tap ', el('b', null, 'Copy code'), ' below.'], ['Tap Safari\'s Share button, then ', el('b', null, 'Add to Home Screen'), '.'], ['Open Time Tracker there. If it asks for a code, tap ', el('b', null, 'Paste'), '. The code works once, for ten minutes.']]),
  how !== 'over' && hint && el('p', { class: 'hint', role: 'status' }, hint),
  how !== 'over' && el('button', { class: 'btn', type: 'button', id: 'copy', tap: copy }, 'Copy code'),
  how !== 'ready' && el('button', { class: 'btn tonal', type: 'button', id: 'forget', tap: forget }, 'Forget the key here'),
  el('button', { class: 'btn text', type: 'button', id: 'stay', tap: stay }, 'Stay in Safari'));

// ---- before there are numbers
const steps = list => el('ol', { class: 'steps' }, list.map((step, i) => el('li', null, el('i', { 'aria-hidden': 'true' }, String(i + 1)), el('span', null, step))));
const HERE = () => [['On your PC, open Time Tracker and choose ', el('b', null, 'Tools > Phone'), '.'], ['Choose ', el('b', null, 'Set up'), ', then ', el('b', null, 'Show code'), '.'], ['Point this phone\'s camera at the code and open the link.']];
const THERE = () => [['On your PC, open Time Tracker, choose ', el('b', null, 'Tools > Phone'), ', then ', el('b', null, 'Show code'), '.'], ['Open the code with the camera. It opens in Safari: tap ', el('b', null, 'Copy code'), ' there.'], ['Come back here and tap ', el('b', null, 'Paste'), '.']];
/** The first start. `trouble`: why a code did not work, `retry`: tries it again, `calm`: something to say that is no trouble;
 *  `home`: the Home Screen app of an iPhone, which cannot be opened by a code and has to paste it; `canPair` is false until
 *  there is a relay. */
export const pair = ({ canPair, home, busy, trouble, calm, retry, paste, byHand, sample }) => el('main', { class: 'pair' },
  el('p', { class: 'logo' }, icon('clock')),
  el('h1', { tabindex: '-1' }, 'Your PC\'s time, on your phone'),
  el('p', null, 'Time Tracker on your PC sends an encrypted copy of your totals here. Only this phone can read it.'),
  trouble && el('p', { class: 'trouble', role: 'alert' }, trouble),
  calm && el('p', { class: 'trouble calm', role: 'status' }, calm),
  canPair ? steps(home ? THERE() : HERE())
    : el('p', { class: 'trouble calm' }, 'Pairing isn\'t open yet. Until it is, this page shows sample data only.'),
  el('div', { class: 'gap' }),
  canPair && retry && el('button', { class: 'btn', type: 'button', disabled: busy, tap: retry }, 'Try again'),
  canPair && el('button', { class: 'btn' + (retry ? ' tonal' : ''), type: 'button', disabled: busy, tap: paste }, busy ? 'Pairing…' : home ? 'Paste' : 'Paste a code instead'),
  canPair && home && el('button', { class: 'btn text', type: 'button', disabled: busy, tap: byHand }, 'Type or paste it yourself'),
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

/** The sheet behind the cog. `rows`: [label, value], `more`: { key, text, button }, `unpair`: what that button says, or false.
 *  Gives the key of what was tapped, 'unpair' for the last one. */
export const sheet = ({ look, rows, more, unpair }) => over('sheet', close => {
  const looks = seg('Look', [{ key: 'system', label: 'System' }, { key: 'dark', label: 'Dark' }, { key: 'light', label: 'Light' }], look.get(), key => {
    look.set(key);
    for (const b of looks.children) b.setAttribute('aria-pressed', String(b.id === 'look-' + key));
  });
  return [el('p', { class: 'grab' }), el('h2', { id: 'over' }, 'Phone and PC'),
    el('dl', { class: 'about' }, rows.map(([label, value]) => el('div', null, el('dt', null, label), el('dd', null, whole(value))))),
    el('p', null, 'Look'), looks,
    ...more.map(({ key, text, button }) => el('div', { class: 'offer' }, el('p', null, text), button && el('button', { class: 'btn tonal', type: 'button', tap: () => close(key) }, button))),
    unpair && el('button', { class: 'btn text away', type: 'button', tap: () => close('unpair') }, unpair)];
});
/** What a badge is for. */
export const badge = (picture, name, text, when) => over('badge', close => [picture, el('h2', { id: 'over' }, name), el('p', null, text), el('p', { class: 'cap' }, when),
  el('button', { class: 'btn tonal', type: 'button', tap: () => close(null) }, 'Close')]);
