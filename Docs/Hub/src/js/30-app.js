/* App shell: zones (tabs) routed on the hash, passport, depth switch, glossary popover, quizzes, section index. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h, $ = LR.$, $$ = LR.$$;

  /* ---------- passport: which rides were tried ---------- */
  var tried = {};
  (LR.store.get('tried', []) || []).forEach(function (id) { tried[id] = 1; });
  var quizDone = LR.store.get('quiz', {}) || {};
  LR.passport = {
    has: function (id) { return !!tried[id]; },
    mark: function (id) {
      if (tried[id]) return; tried[id] = 1; LR.store.set('tried', Object.keys(tried)); paintPassport();
      var z = zoneOfRide(id);
      if (z) { var c = countZone(z); if (c.done === c.all) toast('Zone complete: ' + zoneTitle(z) + '. All ' + c.all + ' rides tried.'); }
    },
    reset: function () { tried = {}; quizDone = {}; LR.store.set('tried', []); LR.store.set('quiz', {}); $$('.ride.tried').forEach(function (f) { f.classList.remove('tried'); }); paintPassport(); }
  };
  function zoneOfRide(id) { var r = (LR.rideIndex || []).filter(function (x) { return x.id === id; })[0]; return r ? r.zone : null; }
  function zoneTitle(z) { var t = (LR.data.tabs || []).filter(function (x) { return x.id === z; })[0]; return t ? t.title : z; }
  function countZone(z) { var rs = (LR.rideIndex || []).filter(function (x) { return x.zone === z; }); return { all: rs.length, done: rs.filter(function (x) { return tried[x.id]; }).length }; }
  function paintPassport() {
    var all = (LR.rideIndex || []).length, done = (LR.rideIndex || []).filter(function (x) { return tried[x.id]; }).length;
    var b = $('#ppCount'); if (b) b.textContent = done + ' / ' + all;
    $$('.tab-b').forEach(function (a) {
      var c = countZone(a.getAttribute('data-tab')), i = a.querySelector('.n i');
      if (i) i.textContent = c.all ? ' ' + c.done + '/' + c.all : '';
    });
    var box = $('#passport'); if (!box) return;
    LR.clear(box);
    (LR.data.tabs || []).forEach(function (t) {
      var c = countZone(t.id); if (!c.all) return;
      box.appendChild(h('div', { class: 'pp-row' }, h('a', { href: '#' + t.id, text: t.title }),
        h('div', { class: 'pp-bar' }, h('i', { style: { width: (100 * c.done / c.all) + '%' } })), h('span', { class: 'c', text: c.done + ' of ' + c.all })));
    });
  }
  var toastEl;
  function toast(msg) {
    if (!toastEl) { toastEl = h('div', { class: 'toast', role: 'status' }); document.body.appendChild(toastEl); }
    toastEl.textContent = msg; toastEl.classList.add('on');
    clearTimeout(toast.t); toast.t = setTimeout(function () { toastEl.classList.remove('on'); }, 4200);
  }
  LR.toast = toast;

  /* ---------- zones and hash routing ---------- */
  function route() {
    var id = decodeURIComponent(location.hash.replace(/^#/, '')), zones = $$('.zone'), target = null, zone = null;
    if (id === 'ask') { if (LR.guide) LR.guide.open(); id = ''; }
    if (id) {
      target = document.getElementById(id);
      if (!target && id.slice(0, 3) === 'gl-') { var gs = $('#glossarySearch'); if (gs && gs.value) { gs.value = ''; gs.dispatchEvent(new Event('input')); target = document.getElementById(id); } }
      zone = target ? target.closest('.zone') : document.getElementById(id.split('-')[0]);
      if (zone && !zone.classList.contains('zone')) zone = null;
    }
    if (!zone) { zone = $('.zone.on') || zones[0]; if (id) target = null; }
    var changed = !zone.classList.contains('on');
    zones.forEach(function (z) { z.classList.toggle('on', z === zone); });
    $$('.tab-b').forEach(function (a) {
      var on = a.getAttribute('data-tab') === zone.id;
      if (on) { a.setAttribute('aria-current', 'page'); if (a.scrollIntoView && changed) a.scrollIntoView({ block: 'nearest', inline: 'center' }); } else a.removeAttribute('aria-current');
    });
    if (target && target !== zone) {
      if (target.tagName === 'DETAILS') target.open = true;
      setTimeout(function () { target.scrollIntoView({ block: 'start' }); if (target.classList.contains('gl-item')) flash(target); }, 30);
    } else if (changed) window.scrollTo(0, 0);
    LR.emit('zone', zone.id);
  }
  function flash(el) { el.classList.add('flash'); setTimeout(function () { el.classList.remove('flash'); }, 1600); }
  LR.go = function (id) { if (location.hash === '#' + id) route(); else location.hash = id; };

  /* ---------- glossary popover ---------- */
  var pop = null;
  function closePop() { if (pop) { pop.remove(); pop = null; } }
  function openPop(btn) {
    closePop();
    var key = btn.getAttribute('data-g'), e = (LR.data.glossary || {})[key];
    if (!e) return;
    pop = h('div', { class: 'pop', role: 'dialog', 'aria-label': e.t }, h('b', { text: e.t }), h('span', { text: e.d }),
      h('button', { type: 'button', text: 'Open in the glossary', onclick: function () { closePop(); LR.go('gl-' + key); } }));
    document.body.appendChild(pop);
    var r = btn.getBoundingClientRect(), w = pop.offsetWidth, ph = pop.offsetHeight, vw = document.documentElement.clientWidth;
    var top = r.bottom + window.scrollY + 8;
    if (r.bottom + ph + 16 > window.innerHeight && r.top > ph + 16) top = r.top + window.scrollY - ph - 8;
    pop.style.left = Math.max(8, Math.min(vw - w - 8, r.left + window.scrollX)) + 'px'; pop.style.top = top + 'px';
  }
  document.addEventListener('click', function (e) {
    var g = e.target.closest ? e.target.closest('.g') : null;
    if (g) { e.preventDefault(); openPop(g); return; }
    if (pop && !pop.contains(e.target)) closePop();
    var a = e.target.closest ? e.target.closest('.ask') : null;
    if (a && LR.guide) LR.guide.open(a.getAttribute('data-q'));
  });
  document.addEventListener('keydown', function (e) { if (e.key === 'Escape') { closePop(); if (LR.guide) LR.guide.close(); } });

  /* ---------- glossary zone ---------- */
  function buildGlossary() {
    var box = $('#glossaryList'); if (!box) return;
    var G = LR.data.glossary || {}, keys = Object.keys(G).sort(function (a, b) { return G[a].t.toLowerCase() < G[b].t.toLowerCase() ? -1 : 1; });
    var inp = $('#glossarySearch'), count = $('#glossaryCount');
    function paint() {
      var q = (inp && inp.value || '').trim().toLowerCase(), n = 0;
      LR.clear(box);
      keys.forEach(function (k) {
        var e = G[k], hay = (e.t + ' ' + e.d + ' ' + (e.more || '')).toLowerCase();
        if (q && hay.indexOf(q) < 0) return; n++;
        box.appendChild(h('div', { class: 'gl-item', id: 'gl-' + k },
          h('h4', { text: e.t }), h('p', { text: e.d }), e.more ? h('p', { class: 'cap', text: e.more }) : null,
          e.tab ? h('a', { class: 'src', href: '#' + e.tab, text: 'Explained in: ' + (e.where || zoneTitle(e.tab.split('-')[0])) }) : null));
      });
      if (count) count.textContent = n + ' of ' + keys.length + ' terms';
    }
    if (inp) inp.addEventListener('input', paint);
    paint();
  }

  /* ---------- quizzes ---------- */
  function buildQuizzes() {
    $$('.quiz[data-quiz]').forEach(function (box) {
      var qs; try { qs = JSON.parse(box.getAttribute('data-quiz')); } catch (e) { return; }
      var zone = (box.closest('.zone') || {}).id, right = 0, answered = 0;
      var score = h('div', { class: 'score', 'aria-live': 'polite', text: quizDone[zone] ? 'Finished before: ' + quizDone[zone] : '' });
      box.appendChild(h('h3', { text: 'Check the idea' }));
      qs.forEach(function (q, qi) {
        var why = h('div', { class: 'why' }), done = false;
        var opts = q.a.map(function (t, i) {
          return h('button', { type: 'button', text: t, onclick: function () {
            if (done) return; done = true; answered++;
            opts.forEach(function (b, j) { if (j === q.ok) b.classList.add('ok'); else if (j === i) b.classList.add('no'); b.disabled = j !== q.ok && j !== i; });
            if (i === q.ok) right++;
            why.textContent = (i === q.ok ? 'Correct. ' : 'Not quite. ') + q.why;
            if (answered === qs.length) { var s = right + ' of ' + qs.length + ' correct'; score.textContent = s; quizDone[zone] = s; LR.store.set('quiz', quizDone); }
          } });
        });
        box.appendChild(h('div', { class: 'q' }, h('b', { text: (qi + 1) + '. ' + q.q }), h('div', { class: 'opts' }, opts), why));
      });
      box.appendChild(score);
    });
  }

  /* ---------- per-zone section index and Ask buttons ---------- */
  function buildIndex() {
    $$('.zone').forEach(function (z) {
      var toc = z.querySelector('.toc'), secs = $$('.sec[id]', z);
      secs.forEach(function (s) {
        var h2 = s.querySelector('h2'); if (!h2) return;
        var title = h2.textContent.trim();
        if (toc) toc.appendChild(h('a', { href: '#' + s.id, text: title }));
        h2.appendChild(h('button', { type: 'button', class: 'ask', 'data-q': 'Explain "' + title + '" (' + zoneTitle(z.id) + ' tab) in simple words.', text: 'Ask about this' }));
      });
    });
  }

  /* ---------- header tools ---------- */
  function wireTools() {
    var depth = $('#depthBtn');
    function setDepth(on) { depth.setAttribute('aria-pressed', on ? 'true' : 'false'); $$('details.exact').forEach(function (d) { d.open = on; }); LR.store.set('exact', on); }
    if (depth) { depth.addEventListener('click', function () { setDepth(depth.getAttribute('aria-pressed') !== 'true'); }); if (LR.store.get('exact', false)) setDepth(true); }
    var th = $('#themeBtn');
    if (th) th.addEventListener('click', function () {
      var r = document.documentElement, cur = r.getAttribute('data-theme') || (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
      r.setAttribute('data-theme', cur === 'dark' ? 'light' : 'dark');
    });
    var ask = $('#askBtn'); if (ask) ask.addEventListener('click', function () { if (LR.guide) LR.guide.toggle(); });
    var pr = $('#ppReset'); if (pr) pr.addEventListener('click', function () { LR.passport.reset(); toast('Passport cleared.'); });
    var gate = $('.gate');
    function gateH() { if (gate) document.documentElement.style.setProperty('--gate-h', gate.offsetHeight + 'px'); }
    gateH(); window.addEventListener('resize', gateH);
  }

  function start() {
    buildIndex(); buildGlossary(); buildQuizzes(); wireTools();
    LR.mountRides(); paintPassport();
    window.addEventListener('hashchange', route); route();
    LR.emit('ready');
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
})();
