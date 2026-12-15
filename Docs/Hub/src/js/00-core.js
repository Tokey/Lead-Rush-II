/* Core helpers shared by every ride: DOM builder, theme colours, storage, maths, events. */
(function () {
  'use strict';
  var LR = window.LR = { rides: {}, data: {}, kb: null };
  try { LR.data = JSON.parse(document.getElementById('lr-data').textContent); } catch (e) { LR.data = {}; }

  var SVGNS = 'http://www.w3.org/2000/svg';
  var SVG_TAGS = { svg: 1, g: 1, path: 1, line: 1, rect: 1, circle: 1, ellipse: 1, text: 1, tspan: 1, polyline: 1, polygon: 1, defs: 1, marker: 1, clipPath: 1, title: 1 };
  LR.$ = function (s, r) { return (r || document).querySelector(s); };
  LR.$$ = function (s, r) { return Array.prototype.slice.call((r || document).querySelectorAll(s)); };
  /* h('div', {class:'x', onclick:fn}, 'text', child, [more]) : values are set as text or attributes, never as markup */
  LR.h = function (tag, attrs) {
    var e = SVG_TAGS[tag] ? document.createElementNS(SVGNS, tag) : document.createElement(tag);
    if (attrs) for (var k in attrs) {
      var v = attrs[k];
      if (v == null || v === false) continue;
      if (k === 'text') e.textContent = v;
      else if (k === 'style' && typeof v === 'object') for (var s in v) e.style.setProperty(s, v[s]);
      else if (k.slice(0, 2) === 'on' && typeof v === 'function') e.addEventListener(k.slice(2), v);
      else e.setAttribute(k, v === true ? '' : v);
    }
    for (var i = 2; i < arguments.length; i++) add(e, arguments[i]);
    return e;
  };
  function add(e, c) {
    if (c == null || c === false) return;
    if (Array.isArray(c)) { for (var i = 0; i < c.length; i++) add(e, c[i]); return; }
    e.appendChild(c.nodeType ? c : document.createTextNode(String(c)));
  }
  LR.clear = function (e) { while (e.firstChild) e.removeChild(e.firstChild); return e; };

  /* events */
  var subs = {};
  LR.on = function (t, f) { (subs[t] = subs[t] || []).push(f); };
  LR.emit = function (t, a) { (subs[t] || []).forEach(function (f) { try { f(a); } catch (e) { console.error(e); } }); };

  /* theme colours: read CSS tokens at draw time so canvases follow the theme */
  var ccache = {};
  LR.c = function (name) {
    if (!(name in ccache)) ccache[name] = getComputedStyle(document.documentElement).getPropertyValue('--' + name).trim() || '#888';
    return ccache[name];
  };
  LR.alpha = function (hex, a) {
    var m = /^#?([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})/i.exec(hex);
    return m ? 'rgba(' + parseInt(m[1], 16) + ',' + parseInt(m[2], 16) + ',' + parseInt(m[3], 16) + ',' + a + ')' : hex;
  };
  function themeChanged() { ccache = {}; LR.emit('theme'); }
  try {
    new MutationObserver(themeChanged).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    var mq = window.matchMedia('(prefers-color-scheme: dark)');
    if (mq.addEventListener) mq.addEventListener('change', themeChanged);
  } catch (e) { /* older browser: colours stay as first read */ }
  LR.reduced = false;
  try { LR.reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches; } catch (e) { /* keep false */ }

  /* storage that may be missing */
  var mem = {};
  LR.store = {
    get: function (k, d) {
      try { var v = localStorage.getItem('lr2x.' + k); return v == null ? (k in mem ? mem[k] : d) : JSON.parse(v); } catch (e) { return k in mem ? mem[k] : d; }
    },
    set: function (k, v) { mem[k] = v; try { localStorage.setItem('lr2x.' + k, JSON.stringify(v)); } catch (e) { /* memory only */ } }
  };

  /* maths */
  LR.clamp = function (v, a, b) { return v < a ? a : v > b ? b : v; };
  LR.lerp = function (a, b, t) { return a + (b - a) * t; };
  LR.rng = function (seed) { // mulberry32
    var a = seed >>> 0;
    return function () { a |= 0; a = a + 0x6D2B79F5 | 0; var t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
  };
  LR.gauss = function (r) { var u = 0, v = 0; while (u === 0) u = r(); v = r(); return Math.sqrt(-2 * Math.log(u)) * Math.cos(2 * Math.PI * v); };
  LR.ncdf = function (z) { // standard normal CDF (Abramowitz-Stegun 7.1.26)
    var t = 1 / (1 + 0.3275911 * Math.abs(z) / Math.SQRT2), y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.exp(-z * z / 2);
    return z >= 0 ? 0.5 * (1 + y) : 0.5 * (1 - y);
  };
  LR.fmt = function (v, d) {
    if (v == null || isNaN(v)) return 'n/a';
    return Number(v).toLocaleString('en-US', { minimumFractionDigits: d || 0, maximumFractionDigits: d || 0 });
  };
  LR.mean = function (a) { var s = 0; for (var i = 0; i < a.length; i++) s += a[i]; return a.length ? s / a.length : NaN; };
  LR.sd = function (a) { var m = LR.mean(a), s = 0; for (var i = 0; i < a.length; i++) s += (a[i] - m) * (a[i] - m); return a.length > 1 ? Math.sqrt(s / (a.length - 1)) : 0; };
  LR.quant = function (a, q) { var s = a.slice().sort(function (x, y) { return x - y; }), p = (s.length - 1) * q, i = Math.floor(p); return s[i] + (s[Math.min(i + 1, s.length - 1)] - s[i]) * (p - i); };

  /* one shared hover tooltip; content is built from text, never from markup */
  var tipEl = null;
  LR.tip = {
    show: function (x, y, lines) {
      if (!tipEl) { tipEl = LR.h('div', { class: 'tip', role: 'tooltip' }); document.body.appendChild(tipEl); }
      LR.clear(tipEl);
      lines.forEach(function (l, i) {
        var row = LR.h('div', null);
        if (Array.isArray(l)) { row.appendChild(LR.h('span', { class: 'k', text: l[0] + ' ' })); row.appendChild(LR.h('b', { text: l[1] })); }
        else row.appendChild(i === 0 ? LR.h('b', { text: l }) : document.createTextNode(l));
        tipEl.appendChild(row);
      });
      tipEl.style.display = 'block';
      var w = tipEl.offsetWidth, hh = tipEl.offsetHeight, vw = document.documentElement.clientWidth, vh = window.innerHeight;
      tipEl.style.left = Math.max(6, Math.min(vw - w - 6, x + 14)) + 'px';
      tipEl.style.top = (y + hh + 22 > vh ? Math.max(6, y - hh - 12) : y + 16) + 'px';
    },
    hide: function () { if (tipEl) tipEl.style.display = 'none'; }
  };
  /* hover and keyboard focus show the same content */
  LR.hover = function (el, linesFn) {
    el.addEventListener('pointerenter', function (e) { LR.tip.show(e.clientX, e.clientY, linesFn()); });
    el.addEventListener('pointermove', function (e) { LR.tip.show(e.clientX, e.clientY, linesFn()); });
    el.addEventListener('pointerleave', LR.tip.hide);
    el.addEventListener('focus', function () { var r = el.getBoundingClientRect(); LR.tip.show(r.left + r.width / 2, r.top, linesFn()); });
    el.addEventListener('blur', LR.tip.hide);
  };
  LR.repo = function (path) { return 'https://github.com/Tokey/Lead-Rush-II/blob/main/' + path.split('/').map(encodeURIComponent).join('/'); };
})();
