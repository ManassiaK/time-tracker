// Keeps the page itself on the phone, so that it starts without a connection. The feed is not its business: what goes to the
// relay goes past it, untouched.
importScripts('files.js');

// The first 8 hex digits of SHA-256 over all the files of files.js, one after the other: another version whenever one of them
// changed. The page's tests say what it has to be.
const VERSION = 'dbc3acb5';
const OURS = 'time-tracker-phone-', CACHE = OURS + VERSION, HOME = new URL('./', self.location.href).href;
const read = async name => {
  // past the browser's own cache, which may hold files of the version before for ten minutes
  const answer = await fetch(new Request(HOME + name, { cache: 'reload' }));
  if (!answer.ok) throw new Error(name + ': ' + answer.status);
  return answer;
};

/** All the files or none. Files that are not this version's, because some are still the old ones on their way here or a hotel's
 *  network answered instead, are not kept: the browser tries again. */
async function keep() {
  const answers = await Promise.all(self.FILES.map(read)), bodies = await Promise.all(answers.map(a => a.clone().arrayBuffer()));
  const all = new Uint8Array(bodies.reduce((sum, b) => sum + b.byteLength, 0));
  let at = 0;
  for (const b of bodies) { all.set(new Uint8Array(b), at); at += b.byteLength; }
  const hash = [...new Uint8Array(await crypto.subtle.digest('SHA-256', all))].map(x => x.toString(16).padStart(2, '0')).join('').slice(0, 8);
  if (hash !== VERSION) throw new Error('these files are not version ' + VERSION);
  const cache = await caches.open(CACHE);
  await Promise.all(self.FILES.map((name, i) => cache.put(HOME + name, answers[i])));
}
self.addEventListener('install', e => e.waitUntil(keep()));

/** A new version waits until the page says so, or until the page of the old one is closed. */
self.addEventListener('message', e => { if (e.data === 'update') self.skipWaiting(); });

// The storage belongs to the whole host: only what is ours goes.
self.addEventListener('activate', e => e.waitUntil(caches.keys().then(names => Promise.all(names.filter(n => n.startsWith(OURS) && n !== CACHE).map(n => caches.delete(n))))));

self.addEventListener('fetch', e => {
  const { request } = e, name = request.url.startsWith(HOME) && request.url.slice(HOME.length).replace(/[?#].*$/, '');
  if (request.method !== 'GET' || name === false) return;
  const file = name || 'index.html';
  if (self.FILES.includes(file)) e.respondWith(caches.open(CACHE).then(c => c.match(HOME + file)).then(kept => kept || fetch(request)));
});
