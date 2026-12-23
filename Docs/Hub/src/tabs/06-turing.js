/* Turing zone. Rules and defaults are those of TuringTestSession.cs, TuringTestHUD.cs, TelemetryMatchReplayer.cs, ReplayStudio.cs,
   LR2PoseFormat.cs and ExperimentSession.cs (see Docs/AI_Collaboration/specs/B210_facts_turing_replay.md). */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function rng(seed) { var a = seed >>> 0; return function () { a = (a + 0x6D2B79F5) >>> 0; var t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
  function shuffle(a, r) { for (var i = a.length - 1; i > 0; i--) { var j = Math.floor(r() * (i + 1)), t = a[i]; a[i] = a[j]; a[j] = t; } return a; }
  var SRC = { H: 'Recorded person', HB: 'Human-like bot', LB: 'LLM bot', DB: 'Dumb bot' }, SRC_C = { H: 's1', HB: 's2', LB: 's3', DB: 's4' };

  /* ---------- T1: be the judge ---------- */
  LR.ride('turing-trial', function (ctx) {
    var R = rng(Date.now() & 0xffff), TAGS = ['AIM JITTER', 'FLICK ARCS', 'REACTION SPEED', 'STRAFE / MOVE', 'RECOIL CONTROL', 'TARGET SWITCH'];
    var s = { order: [], i: 0, ratings: [], done: false, watched: 0, pick: null, like: 50, conf: 3, tags: {} };
    var sim = null, trail = [];
    function gauss() { return Math.sqrt(-2 * Math.log(1 - R())) * Math.cos(6.283 * R()); }
    function newSim(kind) {
      trail = [];
      return { kind: kind, tx: 0.5, ty: 0.5, vx: 0.06, ax: 0.5, ay: 0.5, next: 0.8, mv: null, wait: null, rest: 0, ph: R() * 6 };
    }
    function step(dt) {
      var m = sim, k = m.kind; m.next -= dt; m.tx += m.vx * dt; if (m.tx < 0.12 || m.tx > 0.88) m.vx = -m.vx;
      if (m.next <= 0) {
        m.next = 1.3 + R() * 1.3; m.tx = 0.14 + R() * 0.72; m.ty = 0.2 + R() * 0.6; m.vx = (R() < 0.5 ? -1 : 1) * (0.03 + R() * 0.07);
        var delay = k === 'DB' ? 0.24 : k === 'H' ? Math.exp(-1.35 + 0.34 * gauss()) : k === 'HB' ? Math.exp(-1.4 + 0.22 * gauss()) : Math.exp(-1.3 + 0.12 * gauss());
        m.wait = { t: LR.clamp(delay, 0.15, 0.8) }; m.mv = null;
      }
      if (m.wait) {
        m.wait.t -= dt;
        if (m.wait.t <= 0) {
          var dx = m.tx - m.ax, dy = m.ty - m.ay, D = Math.sqrt(dx * dx + dy * dy), over = k === 'H' ? 1 + 0.11 * gauss() : k === 'HB' ? 1 + 0.06 * gauss() : 1;
          m.mv = { x0: m.ax, y0: m.ay, dx: dx * over, dy: dy * over, u: 0, dur: k === 'DB' ? D / 1.9 : 0.1 + 0.07 * Math.log(1 + D / 0.03) / Math.LN2 * (k === 'H' ? 1 + 0.15 * gauss() : 1), fix: k === 'H' ? 0.1 + R() * 0.14 : k === 'HB' ? 0.13 : 0 };
          m.mv.dur = Math.max(0.06, m.mv.dur); m.wait = null;
        }
      }
      if (m.mv) {
        m.mv.u += dt / m.mv.dur; var u = Math.min(1, m.mv.u), e = k === 'DB' ? u : k === 'LB' ? 1 - Math.pow(1 - u, 3) : u * u * (3 - 2 * u) * (0.85 + 0.15 * u);
        m.ax = m.mv.x0 + m.mv.dx * e; m.ay = m.mv.y0 + m.mv.dy * e;
        if (u >= 1) { m.rest = m.mv.fix; m.mv = null; }
      } else if (!m.wait) {
        if (m.rest > 0) m.rest -= dt;
        else if (k === 'DB') { m.ax = m.tx; m.ay = m.ty; }
        else {
          var gain = k === 'H' ? 7 : k === 'HB' ? 8 : 11, ex = m.tx - m.ax, ey = m.ty - m.ay;
          if (k === 'H' && Math.abs(ex) + Math.abs(ey) < 0.012 && R() < 0.6) { /* the hand rests while the error is small */ }
          else { m.ax += ex * Math.min(1, gain * dt); m.ay += ey * Math.min(1, gain * dt); }
        }
      }
      m.ph += dt;
      var trem = k === 'H' ? 0.0016 : k === 'HB' ? 0.0012 : k === 'LB' ? 0.0022 : 0;
      if (trem) { m.ax += trem * (k === 'LB' ? Math.sin(m.ph * 31) : gauss()); m.ay += trem * (k === 'LB' ? Math.cos(m.ph * 27) : gauss()); }
      trail.push([m.ax, m.ay]); if (trail.length > 46) trail.shift();
    }
    var card = h('div', { class: 'detail' }), board = h('div', { class: 'detail hide', 'aria-live': 'polite' });
    var V = ctx.canvas({ ratio: 0.5, min: 210, max: 320, label: 'A moving target and the crosshair of the subject that follows it' }, function (g, W, H) {
      g.fillStyle = LR.c('bg'); g.fillRect(0, 0, W, H);
      g.strokeStyle = LR.c('grid'); g.lineWidth = 1; for (var x = 0; x < W; x += 40) { g.beginPath(); g.moveTo(x, 0); g.lineTo(x, H); g.stroke(); }
      if (!sim) return;
      g.beginPath(); g.arc(sim.tx * W, sim.ty * H, 13, 0, 6.283); g.lineWidth = 3; g.strokeStyle = LR.c('s2'); g.stroke(); g.beginPath(); g.arc(sim.tx * W, sim.ty * H, 3, 0, 6.283); g.fillStyle = LR.c('s2'); g.fill();
      g.lineWidth = 1.5; g.strokeStyle = LR.alpha(LR.c('ink'), 0.45); g.beginPath(); trail.forEach(function (p, i) { if (i) g.lineTo(p[0] * W, p[1] * H); else g.moveTo(p[0] * W, p[1] * H); }); g.stroke();
      var cx = sim.ax * W, cy = sim.ay * H; g.strokeStyle = LR.c('ink'); g.lineWidth = 2; g.beginPath(); g.moveTo(cx - 9, cy); g.lineTo(cx - 3, cy); g.moveTo(cx + 3, cy); g.lineTo(cx + 9, cy); g.moveTo(cx, cy - 9); g.lineTo(cx, cy - 3); g.moveTo(cx, cy + 3); g.lineTo(cx, cy + 9); g.stroke();
      LR.txt(g, s.done ? 'Session finished' : 'SUBJECT ' + String.fromCharCode(65 + s.i) + '   trial ' + (s.i + 1) + ' of ' + s.order.length + '   watched ' + F(s.watched, 0) + ' s', 10, 18, { size: 12, w: 600, c: LR.c('ink') });
    });
    var bH = h('button', { type: 'button', class: 'btn', text: 'REAL HUMAN' }), bB = h('button', { type: 'button', class: 'btn', text: 'AI BOT' });
    var like = h('input', { type: 'range', min: 0, max: 100, step: 1, value: 50, 'aria-label': 'Human-likeness score' }), likeOut = h('output', { text: '50 %' });
    var confBox = h('div', { class: 'seg', role: 'group', 'aria-label': 'Confidence' }), tagBox = h('div', { class: 'chips' }), hint = h('p', { class: 'cap', text: '' });
    var submit = h('button', { type: 'button', class: 'btn go', text: 'Submit' });
    function paint() {
      bH.setAttribute('aria-pressed', s.pick === true ? 'true' : 'false'); bB.setAttribute('aria-pressed', s.pick === false ? 'true' : 'false');
      LR.$$('button', confBox).forEach(function (b, i) { b.setAttribute('aria-pressed', i + 1 === s.conf ? 'true' : 'false'); });
      LR.$$('button', tagBox).forEach(function (b) { b.setAttribute('aria-pressed', s.tags[b.textContent] ? 'true' : 'false'); });
    }
    bH.addEventListener('click', function () { s.pick = true; paint(); }); bB.addEventListener('click', function () { s.pick = false; paint(); });
    like.addEventListener('input', function () { s.like = +like.value; likeOut.textContent = s.like + ' %'; });
    ['1 guess', '2 low', '3 medium', '4 high', '5 sure'].forEach(function (t, i) { confBox.appendChild(h('button', { type: 'button', text: t, onclick: function () { s.conf = i + 1; paint(); } })); });
    TAGS.forEach(function (t) { tagBox.appendChild(h('button', { type: 'button', class: 'chip', text: t, onclick: function () { s.tags[t] = !s.tags[t]; paint(); } })); });
    card.appendChild(h('h5', { text: 'Verdict card' }));
    card.appendChild(h('div', { style: 'display:flex;gap:8px;flex-wrap:wrap' }, bH, bB));
    card.appendChild(h('label', { class: 'fld', style: 'max-width:none' }, h('span', { class: 'top' }, h('span', { text: 'Human-likeness score' }), likeOut), like));
    card.appendChild(h('div', null, h('span', { class: 'cap', text: 'Confidence' }), confBox));
    card.appendChild(h('div', null, h('span', { class: 'cap', text: 'What gave it away (optional)' }), tagBox));
    card.appendChild(h('div', { style: 'display:flex;gap:10px;align-items:center;flex-wrap:wrap' }, submit, hint));
    ctx.stage.appendChild(card); ctx.stage.appendChild(board);
    function start() {
      s.order = shuffle(['H', 'H', 'HB', 'HB', 'LB', 'DB'], R); s.i = 0; s.ratings = []; s.done = false; begin();
      board.classList.add('hide'); card.classList.remove('hide');
    }
    function begin() { sim = newSim(s.order[s.i]); s.watched = 0; s.pick = null; s.like = 50; like.value = 50; likeOut.textContent = '50 %'; s.conf = 3; s.tags = {}; hint.textContent = ''; paint(); }
    function score() {
      var n = { H: 0, HB: 0, LB: 0, DB: 0 }, asH = { H: 0, HB: 0, LB: 0, DB: 0 }, sum = { H: 0, HB: 0, LB: 0, DB: 0 }, ok = 0;
      s.ratings.forEach(function (r) { n[r.src]++; if (r.human) asH[r.src]++; sum[r.src] += r.like; if (r.human === (r.src === 'H')) ok++; });
      var bots = n.HB + n.LB + n.DB, det = bots - asH.HB - asH.LB - asH.DB;
      LR.clear(board); board.appendChild(h('h5', { text: 'Scorecard' }));
      board.appendChild(h('dl', { class: 'kv' },
        h('dt', { text: 'Overall accuracy' }), h('dd', { text: F(100 * ok / s.ratings.length, 0) + ' % (' + ok + ' of ' + s.ratings.length + ')' }),
        h('dt', { text: 'Human recall' }), h('dd', { text: F(100 * asH.H / n.H, 0) + ' % (' + asH.H + ' of ' + n.H + ' people called a person)' }),
        h('dt', { text: 'Bot detection' }), h('dd', { text: F(100 * det / bots, 0) + ' % (' + det + ' of ' + bots + ' bots called a bot)' }),
        h('dt', { text: 'Human-bot fool rate' }), h('dd', { text: F(100 * asH.HB / n.HB, 0) + ' % (' + asH.HB + ' of ' + n.HB + ' human-like bots called a person)' }),
        h('dt', { text: 'Mean human-likeness' }), h('dd', { text: ['H', 'HB', 'LB', 'DB'].map(function (k) { return SRC[k].toLowerCase() + ' ' + F(sum[k] / n[k], 0) + ' %'; }).join(', ') })));
      board.appendChild(h('p', { class: 'cap', text: 'Truth by trial: ' + s.ratings.map(function (r, i) { return String.fromCharCode(65 + i) + ' ' + SRC[r.src].toLowerCase() + (r.human === (r.src === 'H') ? ' (right)' : ' (wrong)'); }).join(', ') + '.' }));
      board.appendChild(h('p', { class: 'cap', text: 'Six trials are far too few for a conclusion. Guessing alone gives 3 right on average.' }));
      board.classList.remove('hide'); card.classList.add('hide');
    }
    submit.addEventListener('click', function () {
      if (s.done) return;
      if (s.pick == null) { hint.textContent = 'Choose REAL HUMAN or AI BOT first.'; return; }
      s.ratings.push({ src: s.order[s.i], human: s.pick, like: s.like, conf: s.conf });
      if (++s.i >= s.order.length) { s.done = true; sim = null; score(); V.redraw(); } else begin();
    });
    ctx.loop(function (dt) { if (!sim) return; step(dt); s.watched += dt; V.redraw(); });
    ctx.button('New session', start);
    start();
  });

  /* ---------- T2: build a session ---------- */
  LR.ride('turing-session', function (ctx) {
    var R = rng(4021), s = { H: 2, HB: 2, LB: 1, DB: 1, practice: true, len: 60, plen: 60, truth: false, rec: true, q: [] };
    var list = h('div', { class: 'chips', style: 'gap:8px' });
    var ro = ctx.readouts([{ k: 'n', label: 'Blind trials' }, { k: 't', label: 'Viewing time', hot: true }, { k: 'p', label: 'Share of trials that show a person' }, { k: 'm', label: 'Chosen moments and looping' }]);
    function build() {
      var q = [], k; ['H', 'HB', 'LB', 'DB'].forEach(function (key) { for (k = 0; k < s[key]; k++) q.push(key); });
      if (!q.length) q.push('HB');
      s.q = shuffle(q, R); show();
    }
    function show() {
      LR.clear(list);
      if (s.practice) [['PRACTICE 1 of 2', 'recorded person, labelled'], ['PRACTICE 2 of 2', 'dumb bot, labelled']].forEach(function (p) { list.appendChild(h('div', { class: 'card', style: 'padding:8px 10px;min-width:128px' }, h('span', { class: 'tag', text: p[0] }), h('p', { style: 'font-size:13px', text: p[1] }))); });
      s.q.forEach(function (key, i) {
        list.appendChild(h('div', { class: 'card', style: 'padding:8px 10px;min-width:128px;border-left:4px solid var(--' + (s.truth ? SRC_C[key] : 'line') + ')' }, h('span', { class: 'tag', text: 'SUBJECT ' + String.fromCharCode(65 + i) }), h('p', { style: 'font-size:13px', text: s.truth ? SRC[key] : 'identity hidden' })));
      });
      var n = s.q.length, people = s.q.filter(function (k) { return k === 'H'; }).length, sec = n * s.len + (s.practice ? 2 * s.plen : 0), forced = s.H + s.HB + s.LB + s.DB === 0;
      ro.set('n', n + (forced ? ' (all counts were 0, so one human-like bot is added)' : '')); ro.set('t', F(sec / 60, 1) + ' min');
      ro.set('p', F(100 * people / n, 0) + ' %'); ro.set('m', s.rec ? 'On: every trial is a replay' : 'Off for the whole session: a bot plays live');
    }
    ctx.stage.appendChild(list);
    [['H', 'Recorded person'], ['HB', 'Human-like bot'], ['LB', 'LLM bot'], ['DB', 'Dumb bot']].forEach(function (p) { ctx.slider({ label: p[1] + ' trials', min: 0, max: 6, step: 1, value: s[p[0]], on: function (v) { s[p[0]] = v; build(); } }); });
    ctx.slider({ label: 'Length of a trial', min: 15, max: 300, step: 15, value: s.len, unit: 's', on: function (v) { s.len = v; show(); } });
    ctx.toggle({ label: 'Two practice trials', value: true, on: function (v) { s.practice = v; show(); } });
    ctx.toggle({ label: 'A recording exists for every kind of bot', value: true, on: function (v) { s.rec = v; show(); } });
    ctx.button('Shuffle', build);
    ctx.toggle({ label: 'Show the truth', on: function (v) { s.truth = v; show(); } });
    build();
  });

  /* ---------- T3: moment windows ---------- */
  LR.ride('turing-moments', function (ctx) {
    var T = 180, TYPES = [['shot', 'Shots', 's1'], ['hit', 'Hits', 's2'], ['kill', 'Kills', 's3'], ['taken', 'Hits taken', 's4'], ['died', 'Deaths', 's5'], ['nade', 'Grenades', 's6']];
    var s = { seed: 7, kind: 'gun', L: 60, ev: null, sc: [], best: 0, thr: 0, pick: null, fallback: false }, R = rng(99);
    var ro = ctx.readouts([{ k: 'b', label: 'Best score' }, { k: 'e', label: 'Starts the game may draw from' }, { k: 'p', label: 'Drawn window', hot: true }, { k: 'c', label: 'Inside the window' }]);
    function gen() {
      var r = rng(s.seed), ev = { shot: [], hit: [], kill: [], taken: [], died: [], nade: [] }, n = 6 + Math.floor(r() * 3), i, t;
      for (i = 0; i < n; i++) {
        var t0 = 6 + r() * (T - 16), len = 1.5 + r() * 4.5;
        for (t = t0; t < t0 + len; t += 0.1 + r() * 0.12) { if (r() < 0.75) { ev.shot.push(t); if (r() < 0.22) ev.hit.push(t + 0.02); } }
        for (t = 0; t < Math.floor(r() * 4); t++) ev.taken.push(t0 + r() * len);
        if (r() < 0.55) ev.kill.push(t0 + len); else if (r() < 0.5) ev.died.push(t0 + len + 0.2);
      }
      for (i = 0; i < 3; i++) ev.nade.push(5 + r() * (T - 10));
      Object.keys(ev).forEach(function (k) { ev[k].sort(function (a, b) { return a - b; }); });
      s.ev = ev;
    }
    function cnt(a, lo, hi) { var c = 0; for (var i = 0; i < a.length; i++) if (a[i] >= lo && a[i] < hi) c++; return c; }
    function counts(t) { var o = {}; TYPES.forEach(function (ty) { o[ty[0]] = cnt(s.ev[ty[0]], t, t + s.L); }); return o; }
    function scoreAt(t) {
      var c = counts(t), e = s.ev;
      if (s.kind === 'int') return 0.15 * c.shot + c.hit + 3 * c.kill + c.nade;
      if (s.kind === 'calm') { var last = -99; e.died.forEach(function (d) { if (d < t) last = d; }); return cnt(e.shot, t - 2, t + s.L) === 0 && !c.hit && !c.kill && !c.taken && !c.died && t - last > 4 ? 1 : 0; }
      if (c.shot < 2 || c.hit + c.taken < 1) return 0;
      var first = 1e9; [e.shot, e.hit, e.taken].forEach(function (a) { for (var i = 0; i < a.length; i++) if (a[i] >= t) { if (a[i] < first) first = a[i]; break; } });
      var ff = first - t, lead = ff < 1 ? 0.4 : ff <= 6 ? 1 : ff <= 0.45 * s.L ? 0.6 : 0.2;
      return (1 + 0.15 * Math.min(c.hit + c.taken + 2 * c.kill, 10)) * lead;
    }
    function calc() {
      s.sc = []; s.best = 0; s.fallback = false;
      for (var t = 0; t <= T - s.L + 1e-6; t += 0.5) { var c = counts(t); s.sc.push([t, scoreAt(t), c.died, c.taken]); }
      // windows with the fewest deaths first, as the game does
      var fits = s.sc.filter(function (p) { return p[1] > 0; }), least = Math.min.apply(null, fits.map(function (p) { return p[2]; }));
      s.from = fits.filter(function (p) { return p[2] === least; });
      s.from.forEach(function (p) { if (p[1] > s.best) s.best = p[1]; });
      s.thr = s.kind === 'gun' ? 0.6 * s.best : s.kind === 'int' ? 0.85 * s.best : 1;
      if (s.best <= 0) s.fallback = true;
      s.pick = null;
    }
    function eligible() {
      if (s.fallback) return [];
      var good = s.from.filter(function (p) { return p[1] >= s.thr; }), least = Math.min.apply(null, good.map(function (p) { return p[3]; }));
      return good.filter(function (p) { return p[3] === least; });      // of those the ones with the fewest hits on him
    }
    function draw() {
      var el = eligible();
      if (el.length) s.pick = el[Math.floor(R() * el.length)][0];
      else { var bestT = 0, low = 1e9; s.sc.forEach(function (p) { var c = counts(p[0]), tot = c.shot + c.hit + c.kill + c.taken + c.died + c.nade; if (tot < low) { low = tot; bestT = p[0]; } }); s.pick = bestT; }
    }
    gen(); calc(); draw();
    var V = ctx.svg({ ratio: 0.62, min: 300, max: 380, label: 'Events of one soldier over a match and the score of every possible clip start' }, function (svg, W, H) {
      var rowH = 13, top = 8, evH = TYPES.length * rowH, ymax = Math.max(1, s.best) * 1.15;
      var A = LR.axes(svg, W, H, { m: [top + evH + 26, 14, 40, 64], x: { d: [0, T], ticks: [0, 30, 60, 90, 120, 150, 180], grid: true, label: 'Time in the match (s)' }, y: { d: [0, ymax], ticks: [0, s.best / 2, s.best].filter(function (v, i) { return i === 0 || v > 0; }), fmt: function (v) { return F(v, 1); }, label: 'Score of a clip that starts here' } });
      TYPES.forEach(function (ty, i) {
        var y = top + i * rowH; LR.label(svg, A.x0 - 6, y + 9, ty[1], '', 'end');
        s.ev[ty[0]].forEach(function (t) { svg.appendChild(h('line', { x1: A.X(t), x2: A.X(t), y1: y + 1, y2: y + rowH - 2, class: 'st-' + ty[2], 'stroke-width': ty[0] === 'shot' ? 1 : 2.4 })); });
      });
      var el = eligible(); el.forEach(function (p) { svg.appendChild(h('rect', { x: A.X(p[0]) - 1, y: A.y1, width: Math.max(2, A.X(0.5) - A.X(0)), height: A.y0 - A.y1, class: 'f-accent', opacity: 0.16 })); });
      svg.appendChild(h('path', { d: LR.path(s.sc.map(function (p) { return [A.X(p[0]), A.Y(p[1])]; })), class: 'ln st-ink' }));
      if (!s.fallback && s.kind !== 'calm') LR.refline(svg, A, s.thr, (s.kind === 'gun' ? '60' : '85') + ' % of the best');
      if (s.pick != null) {
        svg.appendChild(h('rect', { x: A.X(s.pick), y: top - 2, width: A.X(s.pick + s.L) - A.X(s.pick), height: evH + 4, rx: 3, fill: 'none', class: 'st-accent', 'stroke-width': 2 }));
        LR.vline(svg, A.X(s.pick), top + evH + 2, A.y0, 'st-accent'); LR.label(svg, Math.min(A.X(s.pick) + 5, A.x1 - 110), top + evH + 16, 'clip of ' + s.L + ' s starts at ' + F(s.pick, 1) + ' s', 't-b');
        var c = counts(s.pick);
        ro.set('p', F(s.pick, 1) + ' to ' + F(s.pick + s.L, 1) + ' s'); ro.set('c', c.shot + ' shots, ' + c.hit + ' hits, ' + c.kill + ' kills, ' + c.taken + ' hits taken, ' + c.died + ' deaths, ' + c.nade + ' grenades');
      }
      ro.set('b', s.fallback ? 'no window fits' : F(s.best, 2)); ro.set('e', s.fallback ? 'none, so the quietest window is taken' : el.length + ' of ' + s.sc.length);
    });
    ctx.seg({ label: 'Recipe', options: [['gun', 'Gunfight'], ['calm', 'Calm'], ['int', 'Intense']], value: s.kind, on: function (v) { s.kind = v; calc(); draw(); V.redraw(); } });
    ctx.slider({ label: 'Length of the clip', min: 15, max: 90, step: 5, value: s.L, unit: 's', on: function (v) { s.L = v; calc(); draw(); V.redraw(); } });
    ctx.button('Draw window', function () { draw(); V.redraw(); });
    ctx.button('New match', function () { s.seed++; gen(); calc(); draw(); V.redraw(); });
  });

  /* ---------- T4: better than guessing ---------- */
  LR.ride('turing-sxs', function (ctx) {
    var s = { n: 18, k: 11, len: 120 }, kS = null;
    var ro = ctx.readouts([{ k: 'a', label: 'Correct picks' }, { k: 'p', label: 'Chance of at least this many by guessing', hot: true }, { k: 'need', label: 'Needed for a chance below 5 %' }, { k: 't', label: 'Viewing time' }]);
    function pmf(n) { var p = [], c = 1, i; for (i = 0; i <= n; i++) { p.push(c * Math.pow(0.5, n)); c = c * (n - i) / (i + 1); } return p; }
    var V = ctx.svg({ ratio: 0.46, min: 230, max: 300, label: 'Chance of each number of correct picks for a viewer who guesses' }, function (svg, W, H) {
      var p = pmf(s.n), max = Math.max.apply(null, p), tail = 0, need = null, i, t = 0;
      for (i = s.n; i >= 0; i--) { t += p[i]; if (i === s.k) tail = t; if (t < 0.05) need = i; }
      var ticks = []; for (i = 0; i <= s.n; i += s.n > 20 ? 5 : s.n > 10 ? 2 : 1) ticks.push(i);
      var A = LR.axes(svg, W, H, { m: [12, 14, 40, 14], x: { d: [-0.6, s.n + 0.6], ticks: ticks, label: 'Correct picks out of ' + s.n }, y: { d: [0, max * 1.15], ticks: [] } });
      var bw = Math.max(2, (A.X(1) - A.X(0)) - 2);
      p.forEach(function (v, j) {
        svg.appendChild(h('rect', { x: A.X(j) - bw / 2, y: A.Y(v), width: bw, height: Math.max(1, A.y0 - A.Y(v)), rx: Math.min(3, bw / 2), class: j >= s.k ? 'f-s2' : 'f-s1' }));
        LR.hit(svg, A.X(j) - bw / 2 - 1, A.y1, bw + 2, A.y0 - A.y1, function () { return [j + ' of ' + s.n + ' correct', 'chance by guessing: ' + F(100 * v, 1) + ' %']; }, function () { kS.set(j); }, j + ' correct: ' + F(100 * v, 1) + ' %');
      });
      LR.vline(svg, A.X(s.n / 2), A.y1, A.y0, 'st-ref'); LR.label(svg, A.X(s.n / 2) + 5, A.y1 + 10, 'guessing: half', 't-ink');
      ro.set('a', s.k + ' of ' + s.n + ' (' + F(100 * s.k / s.n, 0) + ' %)'); ro.set('p', F(100 * tail, tail < 0.1 ? 1 : 0) + ' %');
      ro.set('need', need == null ? 'not reachable with so few pairs' : 'at least ' + need + ' of ' + s.n); ro.set('t', F(s.n * s.len / 60, 0) + ' min');
      ctx.say(tail < 0.05 ? 'A guesser reaches this result in fewer than 1 of 20 sessions. The viewer can probably tell the sides apart.' : 'A guesser reaches this result in about 1 of ' + Math.max(1, Math.round(1 / tail)) + ' sessions. It does not show that the viewer can tell the sides apart.');
    });
    ctx.legend([{ c: 's2', label: 'This many correct picks or more' }, { c: 's1', label: 'Fewer' }]);
    ctx.slider({ label: 'Pairs in the session', min: 1, max: 30, step: 1, value: s.n, on: function (v) { s.n = v; if (s.k > v) { s.k = v; kS.set(v, true); } V.redraw(); } });
    kS = ctx.slider({ label: 'Correct picks', min: 0, max: 30, step: 1, value: s.k, on: function (v) { s.k = Math.min(v, s.n); if (v > s.n) kS.set(s.n, true); V.redraw(); } });
    ctx.slider({ label: 'Length of one pair', min: 15, max: 300, step: 15, value: s.len, unit: 's', on: function (v) { s.len = v; V.redraw(); } });
  });

  /* ---------- T5: pose log size ---------- */
  LR.ride('turing-pose', function (ctx) {
    var V2 = 15.2e6 / (4 * 3591), V1 = 18.2e6 / (4 * 3591), RAW = V2 * 8.6;
    var s = { len: 180, n: 8, hz: 60 };
    var ro = ctx.readouts([{ k: 's', label: 'Samples stored' }, { k: 'v', label: 'Pose log, format version 2', hot: true }, { k: 'h', label: 'One hour of such matches' }, { k: 'b', label: 'One sample of one soldier' }]);
    function mb(b) { return b >= 1e9 ? F(b / 1e9, 2) + ' GB' : F(b / 1e6, 1) + ' MB'; }
    var V = ctx.svg({ ratio: 0.34, min: 170, max: 210, label: 'Size of the pose data as raw values, in format version 1 and in format version 2' }, function (svg, W, H) {
      var k = s.len * s.hz * s.n, rows = [['Raw values, uncompressed', RAW * k, 'f-s3'], ['Format version 1 (XOR of bits)', V1 * k, 'f-s2'], ['Format version 2 (differences)', V2 * k, 'f-s1']], x0 = 10, x1 = W - 92, rh = (H - 12) / 3;
      rows.forEach(function (r, i) {
        var y = 6 + i * rh, w = Math.max(2, (x1 - x0) * r[1] / rows[0][1]);
        LR.label(svg, x0, y + 12, r[0], 't-ink'); svg.appendChild(h('rect', { x: x0, y: y + 18, width: w, height: 13, rx: 3, class: r[2] })); LR.label(svg, x0 + w + 6, y + 29, mb(r[1]), 't-b');
        LR.hit(svg, 0, y, W, rh, function () { return [r[0], mb(r[1]) + ', ' + F(r[1] / k, 0) + ' bytes per soldier and sample']; }, null, r[0] + ': ' + mb(r[1]));
      });
      ro.set('s', F(k, 0)); ro.set('v', mb(V2 * k)); ro.set('h', mb(V2 * 3600 * s.hz * s.n)); ro.set('b', F(V2, 0) + ' bytes in place of ' + F(RAW, 0));
    });
    ctx.slider({ label: 'Length of the match', min: 30, max: 900, step: 30, value: s.len, unit: 's', on: function (v) { s.len = v; V.redraw(); } });
    ctx.slider({ label: 'Soldiers', min: 2, max: 12, step: 1, value: s.n, on: function (v) { s.n = v; V.redraw(); } });
    ctx.seg({ label: 'Samples per second', options: [[30, '30'], [60, '60'], [120, '120'], [240, '240']], value: s.hz, on: function (v) { s.hz = v; V.redraw(); } });
    ctx.button('Measured case (60 s, 4 soldiers)', function () { s.len = 60; s.n = 4; s.hz = 60; V.redraw(); });
  });

  /* ---------- T6: delta, planes, zeros ---------- */
  LR.ride('turing-delta', function (ctx) {
    var N = 24, s = { speed: 0.25, delta: true, planes: true };
    var ro = ctx.readouts([{ k: 'z', label: 'Zero bytes' }, { k: 'r', label: 'Longest run of zero bytes' }, { k: 'e', label: 'Bits needed per byte', hot: true }]);
    function bytes() {
      var f = new Float32Array(N), u = new Uint32Array(f.buffer), i, out = [], vals = [];
      for (i = 0; i < N; i++) f[i] = 0.4213 + 0.3 * Math.sin(i * s.speed * 0.9) + 0.0004 * s.speed * Math.sin(i * 12.9898);
      for (i = 0; i < N; i++) { var w = u[i]; if (s.delta && i > 0) { var d = (u[i] - u[i - 1]) | 0; w = ((d << 1) ^ (d >> 31)) >>> 0; } vals.push(w); }
      if (s.planes) { for (var b = 3; b >= 0; b--) for (i = 0; i < N; i++) out.push((vals[i] >>> (8 * b)) & 255); }
      else { for (i = 0; i < N; i++) for (var c = 3; c >= 0; c--) out.push((vals[i] >>> (8 * c)) & 255); }
      return { out: out, f: f };
    }
    var V = ctx.svg({ ratio: 0.5, min: 230, max: 300, label: 'The bytes of 24 samples of one coordinate, as a grid of cells' }, function (svg, W, H) {
      var B = bytes(), cw = (W - 20) / N, ch = Math.min(26, (H - 96) / 4), y0 = 70, i, zeros = 0, run = 0, best = 0, hist = {}, ent = 0;
      var pts = []; for (i = 0; i < N; i++) pts.push([10 + (i + 0.5) * cw, 44 - (B.f[i] - 0.4213) * 60]);
      LR.label(svg, 10, 12, 'The coordinate over 24 samples (0.4 s)', 't-ink'); svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-s1' })); pts.forEach(function (p) { LR.dot(svg, p[0], p[1], 2.6, 'f-s1'); });
      B.out.forEach(function (v, j) {
        var col = j % N, row = Math.floor(j / N), x = 10 + col * cw, y = y0 + row * (ch + 3);
        svg.appendChild(h('rect', { x: x + 1, y: y, width: Math.max(2, cw - 2), height: ch, rx: 2, class: v ? 'f-s2' : 'f-raised', opacity: v ? 0.25 + 0.75 * v / 255 : 1 }));
        if (v === 0) { zeros++; run++; if (run > best) best = run; } else run = 0; hist[v] = (hist[v] || 0) + 1;
      });
      Object.keys(hist).forEach(function (k) { var p = hist[k] / B.out.length; ent -= p * Math.log(p) / Math.LN2; });
      LR.label(svg, 10, y0 - 6, s.planes ? 'Rows are byte planes: all first bytes, then all second bytes, and so on' : 'Bytes in the order of the samples, four per sample', 't-ink');
      LR.label(svg, 10, y0 + 4 * (ch + 3) + 12, 'Empty cells hold zero; darker cells hold larger values.', '');
      ro.set('z', zeros + ' of ' + B.out.length); ro.set('r', String(best)); ro.set('e', F(ent, 1) + ' of 8');
    });
    ctx.slider({ label: 'Speed of the bone', min: 0, max: 1, step: 0.05, value: s.speed, dec: 2, on: function (v) { s.speed = v; V.redraw(); } });
    ctx.toggle({ label: 'Store differences', value: true, on: function (v) { s.delta = v; V.redraw(); } });
    ctx.toggle({ label: 'Sort into byte planes', value: true, on: function (v) { s.planes = v; V.redraw(); } });
    ctx.say('Step 3, the general compressor, works best on long runs of equal bytes. The first two steps create those runs.');
  });

  /* ---------- T7: experiment templates ---------- */
  LR.ride('turing-experiments', function (ctx) {
    var MAPS = ['Saltworks', 'Deadsector', 'Foundry', 'Blackline'], R = rng(1717), i;
    var TPL = [
      { name: '8 matches: 4 normal, 4 LLM', blind: false, shuffle: true, rate: true, m: [] },
      { name: '6 duels, blind', blind: true, shuffle: true, rate: true, m: [] },
      { name: '4 matches of bots', blind: false, shuffle: false, rate: false, m: [] },
      { name: 'Blank', blind: false, shuffle: false, rate: true, m: [{ label: 'MATCH 01', role: 'play', mode: 'Duel', map: MAPS[0], llm: 'Off', bots: '1 standard bot, Regular', kills: 10, sec: 180 }] }
    ];
    for (i = 0; i < 4; i++) {
      var lvl = i < 2 ? 'Regular' : 'Veteran';
      TPL[0].m.push({ label: 'NORMAL #' + (i + 1), role: 'play', mode: 'Team deathmatch', map: MAPS[i], llm: 'Off', bots: '3 standard bots, ' + lvl + ' (1 ally, 2 enemies)', kills: 15, sec: 180 });
      TPL[0].m.push({ label: 'LLM #' + (i + 1), role: 'play', mode: 'Team deathmatch', map: MAPS[i], llm: 'Commander', bots: '3 LLM bots, ' + lvl + ' (1 ally, 2 enemies)', kills: 15, sec: 180 });
      TPL[2].m.push({ label: i < 2 ? 'AIvsAI DUMB #' + (i + 1) : 'AIvsAI LLM #' + (i - 1), role: 'watch', mode: 'Team deathmatch', map: MAPS[i], llm: i < 2 ? 'Off' : 'Commander', bots: '4 ' + (i < 2 ? 'dumb' : 'LLM') + ' bots against 4 standard bots, Regular', kills: 25, sec: 120 });
    }
    ['HUMAN A', 'HUMAN B', 'DUMB A', 'DUMB B', 'LLM A', 'LLM B'].forEach(function (t, j) {
      TPL[1].m.push({ label: 'DUEL ' + t, role: 'play', mode: 'Duel', map: MAPS[j % 2], llm: j > 3 ? 'Commander' : 'Off', bots: '1 ' + (j < 2 ? 'standard' : j < 4 ? 'dumb' : 'LLM') + ' bot, ' + (j % 2 ? 'Veteran' : 'Regular'), kills: 10, sec: 150 });
    });
    var s = { t: 1, order: [], hide: true }, list = h('div', { class: 'tl' });
    var ro = ctx.readouts([{ k: 'n', label: 'Matches' }, { k: 't', label: 'Longest possible duration', hot: true }, { k: 'sw', label: 'Switches of the session' }]);
    function reset(sh) { var T = TPL[s.t]; s.order = T.m.map(function (m, j) { return j; }); if (sh && T.shuffle) shuffle(s.order, R); show(); }
    function show() {
      var T = TPL[s.t], sec = 0; LR.clear(list);
      s.order.forEach(function (j, pos) {
        var m = T.m[j]; sec += m.sec; var blind = T.blind && s.hide;
        list.appendChild(h('div', { class: 'tl-item' }, h('span', { class: 'd', text: (pos + 1) + ' of ' + T.m.length }), h('div', null,
          h('b', { text: blind ? 'MATCH ' + (pos + 1) + ' (opponent hidden)' : m.label }), h('p', { text: (m.role === 'play' ? 'The player plays. ' : 'The player watches. ') + m.mode + ' on ' + m.map + (blind ? '' : ', ' + m.bots + ', LLM mode ' + m.llm) + '.' }),
          h('span', { class: 'a', text: 'ends at ' + m.kills + ' kills or after ' + m.sec + ' s' }))));
      });
      ro.set('n', String(T.m.length)); ro.set('t', F(sec / 60, 1) + ' min');
      ro.set('sw', (T.blind ? 'opponent hidden' : 'opponent shown') + ', ' + (T.shuffle ? 'shuffled' : 'in order') + ', ' + (T.rate ? 'rating after each match' : 'no rating'));
    }
    ctx.stage.appendChild(list);
    ctx.seg({ label: 'Template', options: TPL.map(function (t, j) { return [j, t.name]; }), value: s.t, on: function (v) { s.t = v; reset(true); } });
    ctx.button('Shuffle', function () { reset(true); });
    ctx.toggle({ label: 'View of the player (blind templates hide the opponent)', value: true, on: function (v) { s.hide = v; show(); } });
    reset(true);
  });
})();
