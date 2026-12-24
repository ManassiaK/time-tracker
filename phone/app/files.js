// The lists that the page and its service worker both read (a plain script, as the worker cannot import a module everywhere).
// The badge families the page has a picture for, badges/<name>.svg; the others show their letter. A test compares the folder.
self.BADGES = [
  'bookworm', 'catday', 'deepdiver', 'earlybird', 'hibernation', 'levelup', 'lunch', 'marathon', 'nightowl',
  'olympian', 'piday', 'quickdraw', 'settle', 'siesta', 'space', 'tacotuesday', 'touchgrass', 'workhorse',
];
// All of the page: what the service worker keeps for a start without a connection.
self.FILES = [
  'index.html', 'app.css', 'early.js', 'files.js', 'app.js', 'config.js', 'crypto.js', 'feed.js', 'model.js', 'screens.js', 'views.js',
  'fonts/GoogleSansFlex-Regular.woff2', 'fonts/GoogleSansFlex-Medium.woff2',
  'manifest.webmanifest', 'manifest-ios.webmanifest', 'icons/192.png', 'icons/512.png', 'icons/maskable-512.png', 'icons/apple-touch-icon.png',
  'demo/head.json', 'demo/names.json', 'demo/m-2026-08.json', 'demo/m-2026-09.json', 'demo/m-2026-11.json', 'demo/m-2026-12.json',
].concat(self.BADGES.map(function (name) { return 'badges/' + name + '.svg'; }));
