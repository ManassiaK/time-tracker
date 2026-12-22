// Everything here is an extra: without it the page still reads, shows its pictures and downloads.
(function () {
  'use strict';
  var root = document.documentElement, $ = function (s) { return document.querySelector(s); }, all = function (s, f) { [].forEach.call(document.querySelectorAll(s), f); };
  var calm = matchMedia('(prefers-reduced-motion: reduce)');

  // light or dark: the system's until the visitor picks
  function theme(t) { root.setAttribute('data-theme', t); }
  all('.theme', function (b) {
    b.addEventListener('click', function () {
      var t = root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
      theme(t);
      try { localStorage.setItem('theme', t); } catch (e) { }
    });
  });
  matchMedia('(prefers-color-scheme: light)').addEventListener('change', function (e) {
    var own = null;
    try { own = localStorage.getItem('theme'); } catch (x) { }
    if (!own) theme(e.matches ? 'light' : 'dark');
  });

  // Google's ripple: from where the button is pressed, gone once it is let go
  all('.btn, .round, .tabs button, summary, .dest .pill', function (el) {
    (el.classList.contains('pill') ? el.parentNode : el).addEventListener('pointerdown', function (e) {
      if (e.button || calm.matches) return;
      var r = el.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top;
      if (y > r.height) y = r.height / 2;
      var d = 2 * Math.hypot(Math.max(x, r.width - x), Math.max(y, r.height - y)), s = document.createElement('span'), t0 = performance.now();
      s.className = 'ripple';
      s.style.cssText = 'width:' + d + 'px;height:' + d + 'px;left:' + (x - d / 2) + 'px;top:' + (y - d / 2) + 'px';
      el.appendChild(s);
      s.offsetWidth;
      s.classList.add('go');
      function end() {
        removeEventListener('pointerup', end); removeEventListener('pointercancel', end);
        setTimeout(function () { s.classList.add('out'); setTimeout(function () { s.remove(); }, 400); }, Math.max(0, 225 - (performance.now() - t0)));
      }
      addEventListener('pointerup', end); addEventListener('pointercancel', end);
    });
  });

  // the rail shows where you are
  var spots = [].slice.call(document.querySelectorAll('[data-spy]'));
  function spy() {
    var at = spots[0], line = innerHeight * 0.4;
    spots.forEach(function (s) { if (s.getBoundingClientRect().top < line) at = s; });
    if (innerHeight + scrollY >= document.body.scrollHeight - 4) at = spots[spots.length - 1];
    all('.dest[data-for]', function (d) {
      var on = d.getAttribute('data-for') === at.getAttribute('data-spy');
      d.classList.toggle('on', on);
      if (on) d.setAttribute('aria-current', 'true'); else d.removeAttribute('aria-current');
    });
  }
  addEventListener('scroll', spy, { passive: true }); addEventListener('resize', spy); spy();

  // this page counts itself as the app counts a window: only while it is in front
  var time = $('#live-time'), chip = $('#live-chip'), track = $('#live-track'), start = performance.now(), parts = [], on = false;
  function front() { return !document.hidden && document.hasFocus(); }
  function dur(s) {
    s = Math.floor(s);
    var h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, two = function (n) { return (n < 10 ? '0' : '') + n; };
    return h ? h + 'h ' + two(m) + 'm' : m ? m + 'm ' + two(s % 60) + 's' : s + 's';
  }
  function count() {
    var now = performance.now(), f = front(), sum = 0;
    if (f && !on) parts.push({ a: now, b: now, el: track.appendChild(document.createElement('i')) });
    if (on) parts[parts.length - 1].b = now;
    if (f !== on || !count.said) {
      chip.classList.toggle('good', f);
      chip.lastElementChild.textContent = f ? 'Counting this page' : 'Paused: something else is in front';
      count.said = true;
    }
    on = f;
    var whole = Math.max(now - start, 60000);   // the strip is a minute long, then grows with the visit
    parts.forEach(function (p) {
      sum += p.b - p.a;
      p.el.style.left = (p.a - start) / whole * 100 + '%';
      p.el.style.width = (p.b - p.a) / whole * 100 + '%';
    });
    time.textContent = dur(sum / 1000);
  }
  addEventListener('focus', count); addEventListener('blur', count); document.addEventListener('visibilitychange', count);
  setInterval(count, 250); count();

  // the category bar grows from the left the first time it is seen
  var split = $('#split');
  if ('IntersectionObserver' in window && !calm.matches) {
    split.classList.add('wait');
    new IntersectionObserver(function (es, o) {
      if (!es.some(function (e) { return e.isIntersecting; })) return;
      o.disconnect();
      split.classList.remove('wait');
    }, { threshold: 0.6 }).observe(split.parentNode);
  }

  // the app's hover card
  var tip = $('#tip'), gone;
  function show(el) {
    var t = el.getAttribute('data-tip').split('|');
    clearTimeout(gone);
    tip.textContent = '';
    t.forEach(function (s, i) { tip.appendChild(document.createElement(i ? 'span' : 'b')).textContent = s; });
    tip.style.setProperty('--c', getComputedStyle(el).getPropertyValue('--c') || getComputedStyle(el).getPropertyValue('--t'));
    tip.hidden = false;
    var r = el.getBoundingClientRect(), w = tip.offsetWidth, h = tip.offsetHeight, y = r.top - h - 10;
    tip.style.left = Math.max(8, Math.min(innerWidth - w - 8, r.left + r.width / 2 - w / 2)) + 'px';
    tip.style.top = (y < 8 ? r.bottom + 10 : y) + 'px';
    tip.classList.add('on');
  }
  function hide() { tip.classList.remove('on'); gone = setTimeout(function () { tip.hidden = true; }, 200); }
  all('[data-tip]', function (el) {
    el.setAttribute('aria-label', el.getAttribute('data-tip').split('|').join(', '));
    el.addEventListener('pointerenter', function () { show(el); }); el.addEventListener('pointerleave', hide);
    el.addEventListener('focus', function () { show(el); }); el.addEventListener('blur', hide);
  });
  addEventListener('scroll', function () { if (tip.classList.contains('on')) hide(); }, { passive: true });

  // the tour: tabs with the arrow keys
  var tabs = [].slice.call(document.querySelectorAll('[role=tab]')), shots = $('#shots'), said = $('#said');
  function pick(i, focus) {
    tabs.forEach(function (t, n) {
      t.setAttribute('aria-selected', n === i); t.tabIndex = n === i ? 0 : -1;
      shots.children[n].classList.toggle('on', n === i);
    });
    shots.setAttribute('aria-labelledby', tabs[i].id);
    said.textContent = tabs[i].querySelector('b + span').textContent;   // on a narrow screen the tabs are names only
    var row = tabs[i].parentNode, t = tabs[i];
    if (row.scrollWidth > row.clientWidth) row.scrollTo({ left: t.offsetLeft - row.offsetLeft - (row.clientWidth - t.offsetWidth) / 2, behavior: calm.matches ? 'auto' : 'smooth' });
    if (focus) tabs[i].focus();
  }
  tabs.forEach(function (t, i) {
    t.addEventListener('click', function () { pick(i); });
    t.addEventListener('keydown', function (e) {
      var to = { ArrowDown: i + 1, ArrowRight: i + 1, ArrowUp: i - 1, ArrowLeft: i - 1, Home: 0, End: tabs.length - 1 }[e.key];
      if (to === undefined) return;
      e.preventDefault(); pick((to + tabs.length) % tabs.length, true);
    });
  });

  pick(0);

  $('#watch').addEventListener('click', function () { var p = $('video').play(); if (p) p.catch(function () { }); });

  // which version the button gives: asked of GitHub, so it is right without touching this page
  fetch('https://api.github.com/repos/ManassiaK/time-tracker/releases/latest').then(function (r) { return r.ok ? r.json() : null; }).then(function (r) {
    var f = r && (r.assets || []).filter(function (a) { return a.name === 'TimeTrackerSetup.exe'; })[0];
    if (!f || !/^v[\d.]+$/.test(r.tag_name)) return;
    all('.version', function (v) { v.textContent = 'Version ' + r.tag_name.slice(1) + ', ' + (f.size / 1048576).toFixed(1) + ' MB.'; });
  }).catch(function () { });

  // after a click on Download: what to do next; and a word for phones and Macs
  var snack = $('#snack'), later;
  all('.get', function (b) {
    b.addEventListener('click', function () {
      snack.classList.add('away'); snack.hidden = false; snack.offsetWidth; snack.classList.remove('away');
      clearTimeout(later);
      later = setTimeout(function () { snack.classList.add('away'); setTimeout(function () { snack.hidden = true; }, 500); }, 12000);
    });
  });
  if (!/Windows/.test(navigator.userAgent)) $('.elsewhere').hidden = false;
})();
