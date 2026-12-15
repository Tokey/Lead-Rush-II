/* Ride framework. A ride is <figure class="ride" data-ride="id" data-basis="data|rule|toy" data-title=".." data-do="..">
   with a <figcaption>. LR.ride(id, init) registers its code; init(ctx) runs when the ride first comes near the viewport. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  var BASIS = {
    data: ['Real data', 'Uses numbers measured in the project. The caption names the source.'],
    rule: ['Game rule', 'A small copy of a rule or formula the game uses, with the constants of the game.'],
    toy: ['Toy model', 'An illustration of the idea. Its numbers are not measurements.']
  };
  function slug(s) { return String(s).toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, ''); }
  LR.ride = function (id, init) { LR.rides[id] = init; };

  function watchWidth(el, fn) {
    var last = -1;
    function check() { var w = el.clientWidth; if (w && w !== last) { last = w; fn(w); } }
    var raf = window.requestAnimationFrame || function (f) { return setTimeout(f, 16); };
    if (window.ResizeObserver) new ResizeObserver(function () { raf(check); }).observe(el); else window.addEventListener('resize', check);
    LR.on('zone', check); /* a ride that started inside a hidden zone gets its size when the zone opens */
    check();
  }

  function makeCtx(fig, id, title, stage, ctl) {
    var ctx = { id: id, root: fig, stage: stage, ctl: ctl, data: LR.data };
    ctx.touch = function () { if (!fig.classList.contains('tried')) { fig.classList.add('tried'); LR.passport.mark(id); } };
    function field(label, top, input) { var f = h('label', { class: 'fld' }, top, input); ctl.appendChild(f); return f; }

    ctx.slider = function (o) {
      var f = o.fmt || function (v) { return LR.fmt(v, o.dec || 0) + (o.unit ? ' ' + o.unit : ''); };
      var out = h('output', { text: f(o.value) });
      var inp = h('input', { type: 'range', min: o.min, max: o.max, step: o.step || 1, value: o.value, id: 'c-' + id + '-' + slug(o.label) });
      var api = { value: o.value, el: null, set: function (v, quiet) { api.value = v; inp.value = v; out.textContent = f(v); if (!quiet && o.on) o.on(v); } };
      inp.addEventListener('input', function () { api.value = +inp.value; out.textContent = f(api.value); if (o.on) o.on(api.value); });
      api.el = field(o.label, h('span', { class: 'top' }, h('span', { text: o.label }), out), inp);
      return api;
    };
    ctx.select = function (o) {
      var sel = h('select', { id: 'c-' + id + '-' + slug(o.label) }, o.options.map(function (p) { return h('option', { value: p[0], text: p[1], selected: p[0] === o.value }); }));
      var api = { value: o.value, set: function (v) { api.value = v; sel.value = v; if (o.on) o.on(v); } };
      sel.addEventListener('change', function () { api.value = sel.value; if (o.on) o.on(api.value); });
      api.el = field(o.label, h('span', { class: 'top' }, h('span', { text: o.label })), sel);
      return api;
    };
    ctx.seg = function (o) {
      var api = { value: o.value, set: function (v, quiet) { api.value = v; paint(); if (!quiet && o.on) o.on(v); } };
      var btns = o.options.map(function (p) { return h('button', { type: 'button', text: p[1], onclick: function () { api.set(p[0]); ctx.touch(); } }); });
      function paint() { btns.forEach(function (b, i) { b.setAttribute('aria-pressed', o.options[i][0] === api.value ? 'true' : 'false'); }); }
      paint();
      var box = h('div', { class: 'seg', role: 'group', 'aria-label': o.label }, btns);
      api.el = o.bare ? box : h('div', { class: 'fld', style: { 'max-width': 'none', flex: '0 1 auto' } }, h('span', { class: 'top' }, h('span', { text: o.label })), box);
      ctl.appendChild(api.el);
      return api;
    };
    ctx.button = function (label, fn, cls) {
      var b = h('button', { type: 'button', class: 'btn' + (cls ? ' ' + cls : ''), text: label, onclick: function (e) { ctx.touch(); fn(e, b); } });
      ctl.appendChild(b); return b;
    };
    ctx.toggle = function (o) {
      var api = { value: !!o.value, set: function (v) { api.value = !!v; b.setAttribute('aria-pressed', api.value ? 'true' : 'false'); if (o.on) o.on(api.value); } };
      var b = h('button', { type: 'button', class: 'btn', text: o.label, 'aria-pressed': api.value ? 'true' : 'false', onclick: function () { ctx.touch(); api.set(!api.value); } });
      ctl.appendChild(b); api.el = b; return api;
    };
    ctx.readouts = function (defs) {
      var map = {}, box = h('div', { class: 'readouts' }, defs.map(function (d) {
        var v = h('span', { class: 'v num', text: d.v == null ? '' : d.v }); map[d.k] = v;
        return h('div', { class: 'ro' + (d.hot ? ' hot' : '') }, h('span', { class: 'l', text: d.label }), v);
      }));
      fig.querySelector('.ride-main').insertBefore(box, ctl);
      return { set: function (k, t) { if (map[k]) map[k].textContent = t; }, el: box };
    };
    ctx.say = function (t) {
      if (!ctx._say) { ctx._say = h('div', { class: 'say', 'aria-live': 'polite' }); fig.querySelector('.ride-main').insertBefore(ctx._say, fig.querySelector('figcaption')); }
      ctx._say.textContent = t;
    };
    ctx.legend = function (items) {
      var box = h('div', { class: 'legend' }, items.map(function (it) {
        return h('span', null, h('i', { class: it.kind || '', style: it.kind ? { 'border-color': 'var(--' + it.c + ')' } : { background: 'var(--' + it.c + ')' } }), it.label);
      }));
      fig.querySelector('.ride-main').insertBefore(box, ctl); return box;
    };
    ctx.table = function (cols, rowsFn) {
      var wrap = h('div', { class: 'tablewrap hide', style: { 'max-height': '320px', 'overflow-y': 'auto' } });
      var btn = ctx.button('Show as table', function () {
        var open = wrap.classList.toggle('hide') === false;
        btn.textContent = open ? 'Hide table' : 'Show as table';
        if (open) {
          LR.clear(wrap).appendChild(h('table', null,
            h('thead', null, h('tr', null, cols.map(function (c) { return h('th', { class: c.r ? 'r' : null, text: c.label }); }))),
            h('tbody', null, rowsFn().map(function (r) { return h('tr', null, r.map(function (v, i) { return h('td', { class: cols[i].r ? 'r' : null, text: v }); })); }))));
        }
      });
      fig.querySelector('.ride-main').insertBefore(wrap, fig.querySelector('figcaption'));
      return wrap;
    };

    /* canvas view: draw(g, W, H) in CSS pixels; redrawn on resize and theme change */
    ctx.canvas = function (o, draw) {
      var cv = h('canvas', { role: 'img', 'aria-label': o.label || title, class: o.drag ? null : 'pan-y' });
      stage.appendChild(cv);
      var g = cv.getContext('2d'), V = { el: cv, g: g, W: 0, H: 0, down: false };
      function size(w) {
        var W = Math.max(240, w), H = LR.clamp(Math.round(W * (o.ratio || 0.5)), o.min || 180, o.max || 460), d = Math.min(2, window.devicePixelRatio || 1);
        cv.width = Math.round(W * d); cv.height = Math.round(H * d); cv.style.height = H + 'px'; g.setTransform(d, 0, 0, d, 0, 0); V.W = W; V.H = H;
      }
      V.redraw = function () { if (!V.W) return; g.clearRect(0, 0, V.W, V.H); draw(g, V.W, V.H, V); };
      V.pointer = function (hs) {
        function pos(e) { var r = cv.getBoundingClientRect(); return { x: (e.clientX - r.left) * (V.W / r.width), y: (e.clientY - r.top) * (V.H / r.height) }; }
        cv.addEventListener('pointerdown', function (e) { try { cv.setPointerCapture(e.pointerId); } catch (x) { /* no capture */ } V.down = true; ctx.touch(); if (hs.down) hs.down(pos(e), e); });
        cv.addEventListener('pointermove', function (e) { if (hs.move) hs.move(pos(e), e, V.down); });
        ['pointerup', 'pointercancel'].forEach(function (t) { cv.addEventListener(t, function (e) { var was = V.down; V.down = false; if (hs.up && was) hs.up(pos(e), e); }); });
        cv.addEventListener('pointerleave', function () { if (hs.leave) hs.leave(); });
      };
      watchWidth(stage, function (w) { size(w); V.redraw(); });
      LR.on('theme', V.redraw);
      return V;
    };
    /* svg view: draw(svg, W, H) rebuilds the drawing; colours come from CSS classes so themes need no redraw */
    ctx.svg = function (o, draw) {
      var svg = h('svg', { role: 'img', 'aria-label': o.label || title });
      stage.appendChild(svg);
      var V = { el: svg, W: 0, H: 0 };
      V.redraw = function () {
        if (!V.W) return;
        svg.setAttribute('viewBox', '0 0 ' + V.W + ' ' + V.H); svg.style.height = V.H + 'px';
        LR.clear(svg); draw(svg, V.W, V.H, V);
      };
      watchWidth(stage, function (w) { V.W = Math.max(240, w); V.H = LR.clamp(Math.round(V.W * (o.ratio || 0.5)), o.min || 200, o.max || 460); V.redraw(); });
      return V;
    };
    /* managed animation loop: runs only while the ride is on screen and the page is visible */
    ctx.loop = function (fn, o) {
      o = o || {};
      var L = { playing: o.auto !== false && !LR.reduced, t: 0, last: 0, vis: false, raf: 0 };
      function frame(ts) {
        L.raf = 0;
        if (!L.playing || !L.vis || document.hidden) return;
        var dt = L.last ? Math.min(0.05, (ts - L.last) / 1000) : 0.016; L.last = ts; L.t += dt;
        fn(dt, L.t);
        L.raf = requestAnimationFrame(frame);
      }
      function kick() { if (!L.raf && L.playing && L.vis && !document.hidden) { L.last = 0; L.raf = requestAnimationFrame(frame); } }
      L.play = function () { L.playing = true; kick(); };
      L.pause = function () { L.playing = false; };
      if (window.IntersectionObserver) new IntersectionObserver(function (es) { L.vis = es[es.length - 1].isIntersecting; kick(); }).observe(fig); else L.vis = true;
      document.addEventListener('visibilitychange', kick);
      if (LR.reduced && o.auto !== false) {
        var b = ctx.button('Play', function () { if (L.playing) { L.pause(); b.textContent = 'Play'; } else { L.play(); b.textContent = 'Pause'; } });
      }
      kick();
      return L;
    };
    return ctx;
  }

  var total = 0;
  function build(fig, n) {
    var id = fig.getAttribute('data-ride'), basis = BASIS[fig.getAttribute('data-basis')] ? fig.getAttribute('data-basis') : 'toy';
    var title = fig.getAttribute('data-title') || id, cap = fig.querySelector('figcaption');
    fig.id = 'ride-' + id;
    var stage = h('div', { class: 'stage' }), ctl = h('div', { class: 'ctl' });
    var main = h('div', { class: 'ride-main' },
      h('div', { class: 'ride-h' }, h('h4', { text: title }),
        h('span', { class: 'basis ' + basis, title: BASIS[basis][1], text: BASIS[basis][0] }),
        h('span', { class: 'do', text: fig.getAttribute('data-do') || '' })),
      stage, ctl);
    if (cap) main.appendChild(cap);
    var stub = h('div', { class: 'ride-stub', 'aria-hidden': 'true' }, h('span', { class: 'lbl', text: 'Ride' }), h('span', { class: 'no', text: (n < 10 ? '0' : '') + n }), h('span', { class: 'of', text: 'of ' + total }), h('span', { class: 'stamp', text: 'TRIED' }));
    fig.appendChild(stub); fig.appendChild(main);
    if (LR.passport.has(id)) fig.classList.add('tried');
    var ctx = makeCtx(fig, id, title, stage, ctl), started = false;
    ['pointerdown', 'input', 'change'].forEach(function (t) { main.addEventListener(t, function (e) { if (e.target.closest('.stage,.ctl')) ctx.touch(); }); });
    main.addEventListener('keydown', function (e) { if (e.key !== 'Tab' && e.target.closest('.stage,.ctl')) ctx.touch(); });
    function start() {
      if (started) return; started = true;
      var init = LR.rides[id];
      if (!init) { stage.appendChild(h('p', { class: 'cap', text: 'This ride is not built yet.' })); return; }
      try { init(ctx); } catch (e) { console.error('ride ' + id, e); stage.appendChild(h('p', { class: 'cap', text: 'This ride failed to start: ' + e.message })); }
    }
    if (window.IntersectionObserver) {
      var io = new IntersectionObserver(function (es) { if (es.some(function (x) { return x.isIntersecting; })) { io.disconnect(); start(); } }, { rootMargin: '500px 0px' });
      io.observe(fig);
    } else start();
  }
  LR.mountRides = function () {
    var figs = LR.$$('figure.ride[data-ride]'); total = figs.length;
    LR.rideIndex = figs.map(function (f, i) { return { id: f.getAttribute('data-ride'), n: i + 1, title: f.getAttribute('data-title'), zone: (f.closest('.zone') || {}).id }; });
    figs.forEach(function (f, i) { build(f, i + 1); });
  };

  /* SVG chart frame. o: {m:[t,r,b,l], x:{d:[a,b], ticks:[..], fmt, label}, y:{...}}. Returns scales X, Y and the inner box. */
  LR.axes = function (svg, W, H, o) {
    var m = o.m || [14, 16, 40, 46], x0 = m[3], x1 = W - m[1], y0 = H - m[2], y1 = m[0];
    var X = function (v) { return x0 + (v - o.x.d[0]) / (o.x.d[1] - o.x.d[0]) * (x1 - x0); };
    var Y = function (v) { return y0 + (v - o.y.d[0]) / (o.y.d[1] - o.y.d[0]) * (y1 - y0); };
    var g = h('g', null); svg.appendChild(g);
    (o.y.ticks || []).forEach(function (t) {
      g.appendChild(h('line', { x1: x0, x2: x1, y1: Y(t), y2: Y(t), class: 'st-grid' }));
      g.appendChild(h('text', { x: x0 - 7, y: Y(t) + 4, 'text-anchor': 'end', class: 't', text: o.y.fmt ? o.y.fmt(t) : t }));
    });
    (o.x.ticks || []).forEach(function (t) {
      if (o.x.grid) g.appendChild(h('line', { x1: X(t), x2: X(t), y1: y0, y2: y1, class: 'st-grid' }));
      g.appendChild(h('text', { x: X(t), y: y0 + 16, 'text-anchor': 'middle', class: 't', text: o.x.fmt ? o.x.fmt(t) : t }));
    });
    g.appendChild(h('line', { x1: x0, x2: x1, y1: y0, y2: y0, class: 'st-axis' }));
    if (o.x.label) g.appendChild(h('text', { x: (x0 + x1) / 2, y: H - 4, 'text-anchor': 'middle', class: 't', text: o.x.label }));
    if (o.y.label) g.appendChild(h('text', { x: 12, y: (y0 + y1) / 2, 'text-anchor': 'middle', transform: 'rotate(-90 12 ' + (y0 + y1) / 2 + ')', class: 't', text: o.y.label }));
    return { X: X, Y: Y, x0: x0, x1: x1, y0: y0, y1: y1, g: g };
  };
  /* reference line with its name and number at the right end */
  LR.refline = function (svg, A, yv, label) {
    svg.appendChild(h('line', { x1: A.x0, x2: A.x1, y1: A.Y(yv), y2: A.Y(yv), class: 'st-ref' }));
    svg.appendChild(h('text', { x: A.x1, y: A.Y(yv) - 5, 'text-anchor': 'end', class: 't t-ink', text: label }));
  };
  /* canvas text helper */
  LR.txt = function (g, s, x, y, o) {
    o = o || {};
    g.font = (o.w || 500) + ' ' + (o.size || 12) + 'px ' + (o.mono ? 'IBM Plex Mono, Consolas, monospace' : 'IBM Plex Sans, Segoe UI, sans-serif');
    g.fillStyle = o.c || LR.c('muted'); g.textAlign = o.align || 'left'; g.textBaseline = o.base || 'alphabetic';
    g.fillText(s, x, y);
  };
})();

/* small drawing helpers shared by the tabs */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  LR.path = function (pts) { var s = ''; for (var i = 0; i < pts.length; i++) s += (i ? 'L' : 'M') + pts[i][0].toFixed(1) + ' ' + pts[i][1].toFixed(1); return s; };
  LR.dot = function (svg, x, y, r, cls, extra) { var a = { cx: x, cy: y, r: r, class: 'dot ' + (cls || 'f-s1') }; if (extra) for (var k in extra) a[k] = extra[k]; var c = h('circle', a); svg.appendChild(c); return c; };
  LR.label = function (svg, x, y, s, cls, anchor) { var t = h('text', { x: x, y: y, class: 't ' + (cls || ''), 'text-anchor': anchor || 'start', text: s }); svg.appendChild(t); return t; };
  LR.vline = function (svg, x, y0, y1, cls) { var l = h('line', { x1: x, x2: x, y1: y0, y2: y1, class: cls || 'st-ref' }); svg.appendChild(l); return l; };
  /* inverse of the standard normal CDF by bisection (enough for sliders) */
  LR.nq = function (p) { var lo = -6, hi = 6; for (var i = 0; i < 48; i++) { var m = (lo + hi) / 2; if (LR.ncdf(m) < p) lo = m; else hi = m; } return (lo + hi) / 2; };
  /* a focusable, hoverable hit target with a tooltip */
  LR.hit = function (svg, x, y, w, hh, linesFn, onClick, label) {
    var r = h('rect', { x: x, y: y, width: Math.max(1, w), height: Math.max(1, hh), class: 'hit', tabindex: 0, role: onClick ? 'button' : 'img', 'aria-label': label || '' });
    LR.hover(r, linesFn);
    if (onClick) { r.addEventListener('click', onClick); r.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onClick(e); } }); }
    svg.appendChild(r); return r;
  };
  /* a text input that lives in a ride's control row */
  LR.textField = function (ctx, label, placeholder, on) {
    var inp = h('input', { type: 'search', placeholder: placeholder || '', 'aria-label': label });
    inp.addEventListener('input', function () { on(inp.value); });
    ctx.ctl.appendChild(h('label', { class: 'fld' }, h('span', { class: 'top' }, h('span', { text: label })), inp));
    return inp;
  };
})();
