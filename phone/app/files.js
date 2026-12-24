// The lists that the page and its service worker both read (a plain script, as the worker cannot import a module everywhere).
// The badge families the page has a picture for, badges/<name>.svg; the others show their letter. A test compares the folder.
self.BADGES = [
  'bookworm', 'catday', 'deepdiver', 'earlybird', 'hibernation', 'levelup', 'lunch', 'marathon', 'nightowl',
  'olympian', 'piday', 'quickdraw', 'settle', 'siesta', 'space', 'tacotuesday', 'touchgrass', 'workhorse',
];
