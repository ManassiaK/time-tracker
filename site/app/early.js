// Runs before anything is drawn, so that the page never flashes in the wrong look: the user's choice, else the system's.
(function () {
  'use strict';
  var KEY = 'time-tracker-phone-look', light = matchMedia('(prefers-color-scheme: light)');
  function chosen() { try { return localStorage.getItem(KEY) || 'system'; } catch (e) { return 'system'; } }
  function apply() {
    var c = chosen(), look = c === 'dark' || c === 'light' ? c : light.matches ? 'light' : 'dark';
    document.documentElement.setAttribute('data-theme', look);
    document.querySelector('meta[name=theme-color]').setAttribute('content', look === 'dark' ? '#131314' : '#f8fafd');
  }
  self.look = {
    get: chosen,
    set: function (value) { try { localStorage.setItem(KEY, value); } catch (e) { /* for this visit only */ } apply(); }
  };
  if (light.addEventListener) light.addEventListener('change', apply);
  apply();
})();
