// the theme before anything is drawn: the visitor's own pick, else the system's
(function () {
  var t = null;
  try { t = localStorage.getItem('theme'); } catch (e) { }
  if (t !== 'dark' && t !== 'light') t = matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
  document.documentElement.setAttribute('data-theme', t);
})();
