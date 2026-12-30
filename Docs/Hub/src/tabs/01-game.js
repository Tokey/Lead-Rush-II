/* Game zone. Weapons come from LR.data.weapons, which Tools/build_hub.py reads from Assets/LR2/Data/Weapons/WD_*.asset. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h, WEAP = (LR.data.weapons || []).slice();
  var ORDER = ['WD_AK12', 'WD_AK74N', 'WD_Mk18', 'WD_FAL', 'WD_SVD', 'WD_Mk23'], SER = ['s1', 's2', 's3', 's4', 's6', 's5'];
  WEAP.sort(function (a, b) { return ORDER.indexOf(a.id) - ORDER.indexOf(b.id); });
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function dmgAt(w, d) { for (var i = 0; i < w.steps.length; i++) if (d <= w.steps[i][0]) return w.steps[i][1]; return w.steps[w.steps.length - 1][1]; }
  function none(ctx) { ctx.stage.appendChild(h('p', { class: 'cap', text: 'This build of the page holds no weapon data.' })); }

  /* ---------- G1: flag zone ---------- */
  LR.ride('game-flag', function (ctx) {
    var OUT = 11.5, CORE = 2.6, BASE = 7.5;
    var tok = [{ n: 'Player', t: 'a', x: -6.5, y: 2.5 }, { n: 'Teammate', t: 'a', x: 14, y: -6 }, { n: 'Enemy', t: 'e', x: 13.5, y: 6.5 }];
    var prog = 0, state = 'Idle', drag = -1, sc = 10, cx = 0, cy = 0, flash = 0, flashTxt = '';
    function mult(d) { if (d > OUT) return 0; if (d <= CORE) return 2.25; var t = LR.clamp((d - CORE) / (OUT - CORE), 0, 1); return LR.lerp(2.25, 0.28, Math.pow(t, 0.65)); }
    function forces() {
      var f = 0, e = 0;
      tok.forEach(function (k) { var m = mult(Math.sqrt(k.x * k.x + k.y * k.y)); k.m = m; if (k.t === 'a') f += m; else e = Math.max(e, m); });
      return { f: f, e: e, diff: f - e, contested: f > 0.05 && e > 0.05 && Math.abs(f - e) < 0.65 };
    }
    var ro = ctx.readouts([{ k: 'f', label: 'Force of the team' }, { k: 'e', label: 'Force of the enemy' }, { k: 's', label: 'State', hot: true }, { k: 't', label: 'Full bar at this rate' }]);
    var V = ctx.canvas({ ratio: 0.6, min: 260, max: 420, drag: true, label: 'Top view of the flag zone with three soldiers' }, function (g, W, H) {
      sc = Math.min(W / 36, H / 26); cx = W / 2; cy = H / 2;
      g.fillStyle = LR.alpha(LR.c('s1'), 0.07); g.beginPath(); g.arc(cx, cy, OUT * sc, 0, 6.283); g.fill();
      g.strokeStyle = LR.c('axis'); g.lineWidth = 1.5; g.setLineDash([6, 5]); g.beginPath(); g.arc(cx, cy, OUT * sc, 0, 6.283); g.stroke(); g.setLineDash([]);
      g.fillStyle = LR.alpha(LR.c('s1'), 0.16); g.beginPath(); g.arc(cx, cy, CORE * sc, 0, 6.283); g.fill();
      g.strokeStyle = LR.c('axis'); g.beginPath(); g.arc(cx, cy, CORE * sc, 0, 6.283); g.stroke();
      LR.txt(g, 'core 2.6 m, force 2.25', cx, cy - CORE * sc - 6, { align: 'center', size: 11 });
      LR.txt(g, 'outer edge 11.5 m, force 0.28', cx, cy - OUT * sc + 15, { align: 'center', size: 11 });
      /* progress ring */
      g.lineWidth = 5; g.strokeStyle = LR.c('raised'); g.beginPath(); g.arc(cx, cy, 13, 0, 6.283); g.stroke();
      if (Math.abs(prog) > 0.004) { g.strokeStyle = LR.c(prog > 0 ? 's1' : 's2'); g.beginPath(); g.arc(cx, cy, 13, -1.5708, -1.5708 + 6.283 * Math.abs(prog)); g.stroke(); }
      tok.forEach(function (k, i) {
        var x = cx + k.x * sc, y = cy + k.y * sc;
        g.beginPath(); g.arc(x, y, 11, 0, 6.283); g.fillStyle = LR.c(k.t === 'a' ? 's1' : 's2'); g.fill();
        g.lineWidth = 2; g.strokeStyle = LR.c(drag === i ? 'ink' : 'panel'); g.stroke();
        LR.txt(g, k.n + (k.m ? '  ' + F(k.m) : ''), x, y - 16, { align: 'center', size: 12, w: 600, c: LR.c('ink') });
      });
      /* bar */
      var bw = Math.min(300, W - 40), bx = (W - bw) / 2, by = H - 20;
      g.fillStyle = LR.c('raised'); g.fillRect(bx, by, bw, 8);
      g.fillStyle = LR.c(prog >= 0 ? 's1' : 's2'); g.fillRect(bx + bw / 2, by, bw / 2 * prog, 8);
      g.fillStyle = LR.c('ink'); g.fillRect(bx + bw / 2 - 1, by - 3, 2, 14);
      LR.txt(g, 'enemy', bx, by - 6, { size: 11 }); LR.txt(g, 'team', bx + bw, by - 6, { size: 11, align: 'right' });
      if (flash > 0) LR.txt(g, flashTxt, cx, 22, { align: 'center', size: 14, w: 600, c: LR.c('ink') });
    });
    function refresh() {
      var f = forces();
      ro.set('f', F(f.f)); ro.set('e', F(f.e)); ro.set('s', state);
      ro.set('t', f.contested || Math.abs(f.diff) <= 0.05 ? 'never' : F(BASE / Math.abs(f.diff), 1) + ' s');
      V.redraw();
    }
    function step(dt) {
      var f = forces();
      if (flash > 0) flash -= dt;
      if (f.contested) state = 'Contested';
      else if (f.diff > 0.05) { state = 'Capturing'; prog = LR.clamp(prog + f.diff / BASE * dt, -1, 1); }
      else if (f.diff < -0.05) { state = 'Losing'; prog = LR.clamp(prog + f.diff / BASE * dt, -1, 1); }
      else { state = 'Idle'; var d = 0.22 / BASE * dt; prog = Math.abs(prog) <= d ? 0 : prog - (prog > 0 ? d : -d); }
      if (prog >= 0.999) { prog = 0; flash = 2.2; flashTxt = 'Captured: 3 match points and 300 score. The zone moves on.'; }
      if (prog <= -0.999) { prog = 0; flash = 2.2; flashTxt = 'The enemy captured the zone. It moves on.'; }
      refresh();
    }
    V.pointer({
      down: function (p) { drag = -1; var best = 28; tok.forEach(function (k, i) { var d = Math.hypot(cx + k.x * sc - p.x, cy + k.y * sc - p.y); if (d < best) { best = d; drag = i; } }); refresh(); },
      move: function (p, e, down) { if (down && drag >= 0) { tok[drag].x = LR.clamp((p.x - cx) / sc, -17, 17); tok[drag].y = LR.clamp((p.y - cy) / sc, -12, 12); refresh(); } },
      up: function () { drag = -1; refresh(); }
    });
    function place(i, x, y) { tok[i].x = x; tok[i].y = y; refresh(); }
    ctx.button('Player into the core', function () { place(0, -1.2, 0.8); });
    ctx.button('Teammate into the zone', function () { place(1, 6.5, -3); });
    ctx.button('Enemy into the core', function () { place(2, 1.4, 1.2); });
    ctx.button('Everyone out', function () { place(0, -15, 3); place(1, 14, -8); place(2, 14.5, 8); });
    ctx.legend([{ c: 's1', label: 'Team of the player' }, { c: 's2', label: 'Enemy' }]);
    ctx.loop(step);
    refresh();
  });

  /* ---------- G2: hits to kill ---------- */
  LR.ride('game-ttk', function (ctx) {
    if (!WEAP.length) return none(ctx);
    var st = { g: WEAP[0].id, d: 15, zone: 'upper', armour: true }, MAXD = 80;
    var ZN = { head: 'head', neck: 'neck', upper: 'upper torso', lower: 'lower torso', limb: 'arm or leg' };
    function gun() { return WEAP.filter(function (w) { return w.id === st.g; })[0]; }
    function calc(w) { var per = dmgAt(w, st.d) * w[st.zone], pool = 100 + (st.armour ? 50 : 0), n = Math.ceil(pool / per - 1e-9); return { per: per, n: n, ttk: (n - 1) * 60 / w.rpm }; }
    var ro = ctx.readouts([{ k: 'per', label: 'Damage per hit' }, { k: 'n', label: 'Hits to kill', hot: true }, { k: 'ttk', label: 'Time to kill' }, { k: 'mag', label: 'Share of one magazine' }]);
    var dSlider;
    var V = ctx.svg({ ratio: 0.46, min: 240, max: 330 }, function (svg, W, Hh) {
      var top = 60, yt = []; WEAP.forEach(function (w) { w.steps.forEach(function (q) { top = Math.max(top, Math.ceil(q[1] / 10) * 10); }); });
      for (var v = 0; v <= top; v += top > 60 ? 20 : 10) yt.push(v);
      var A = LR.axes(svg, W, Hh, { m: [14, 16, 40, 44], x: { d: [0, MAXD], ticks: [0, 10, 20, 30, 40, 50, 60, 70, 80], label: 'Distance to the target (m)' }, y: { d: [0, top], ticks: yt, label: 'Damage of one body hit' } });
      var sel = gun(), draw = WEAP.filter(function (w) { return w !== sel; }).concat([sel]);
      draw.forEach(function (w) {
        var pts = [], prev = 0;
        w.steps.forEach(function (s) { if (prev >= MAXD) return; pts.push([A.X(prev), A.Y(s[1])]); pts.push([A.X(Math.min(MAXD, s[0])), A.Y(s[1])]); prev = s[0]; });
        svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-' + SER[WEAP.indexOf(w)], style: w === sel ? 'stroke-width:3.5' : 'opacity:.5' }));
      });
      var c = calc(sel);
      LR.vline(svg, A.X(st.d), A.y1, A.y0, 'st-ref');
      LR.label(svg, A.X(st.d) + (st.d > 60 ? -6 : 6), A.y1 + 11, F(st.d, 0) + ' m', 't-ink', st.d > 60 ? 'end' : 'start');
      LR.dot(svg, A.X(st.d), A.Y(dmgAt(sel, st.d)), 6, 'f-' + SER[WEAP.indexOf(sel)]);
      LR.label(svg, A.x1, A.Y(dmgAt(sel, MAXD)) - 8, sel.name, 't-b', 'end');
      var hit = LR.hit(svg, A.x0, A.y1, A.x1 - A.x0, A.y0 - A.y1, function () { return [sel.name + ' at ' + F(st.d, 0) + ' m', F(dmgAt(sel, st.d), 1) + ' damage to the body', F(c.per, 2) + ' to the ' + ZN[st.zone]]; }, function (e) {
        if (e && e.clientX != null && !isNaN(e.clientX)) { var r = svg.getBoundingClientRect(); var d = (LR.clamp((e.clientX - r.left) * (W / r.width), A.x0, A.x1) - A.x0) / (A.x1 - A.x0) * MAXD; if (dSlider) dSlider.set(Math.max(1, Math.round(d))); }
      }, 'Damage chart. Press to set the distance.');
      hit.style.cursor = 'crosshair';
      ro.set('per', F(c.per, 2)); ro.set('n', String(c.n)); ro.set('ttk', c.n > 1 ? F(c.ttk * 1000, 0) + ' ms' : 'one hit');
      ro.set('mag', F(100 * c.n / sel.mag, 0) + ' %');
      ctx.say(sel.name + ' at ' + F(st.d, 0) + ' m, every bullet in the ' + ZN[st.zone] + ': ' + c.n + (c.n === 1 ? ' hit' : ' hits') + (c.n > 1 ? ', ' + F(c.ttk * 1000, 0) + ' ms from the first hit to the last' : '') + '. Past ' + F(sel.range, 0) + ' m the gun is outside its effective range.');
    });
    ctx.seg({ label: 'Gun', options: WEAP.map(function (w) { return [w.id, w.name]; }), value: st.g, on: function (v) { st.g = v; V.redraw(); } });
    dSlider = ctx.slider({ label: 'Distance', min: 1, max: MAXD, step: 1, value: st.d, unit: 'm', on: function (v) { st.d = v; V.redraw(); } });
    ctx.seg({ label: 'Hit zone', options: [['head', 'Head'], ['neck', 'Neck'], ['upper', 'Upper torso'], ['lower', 'Lower torso'], ['limb', 'Arm or leg']], value: st.zone, on: function (v) { st.zone = v; V.redraw(); } });
    ctx.toggle({ label: 'Target has 50 armour', value: true, on: function (v) { st.armour = v; V.redraw(); } });
    ctx.legend(WEAP.map(function (w, i) { return { c: SER[i], label: w.name, kind: 'ln' }; }));
    ctx.table([{ label: 'Gun' }, { label: 'Damage per hit', r: 1 }, { label: 'Hits to kill', r: 1 }, { label: 'Time to kill (ms)', r: 1 }, { label: 'Rounds per minute', r: 1 }, { label: 'Magazine', r: 1 }], function () {
      return WEAP.map(function (w) { var c = calc(w); return [w.name, F(c.per, 2), String(c.n), F(c.ttk * 1000, 0), F(w.rpm, 0), F(w.mag, 0)]; });
    });
  });

  /* ---------- G3: ADS race ---------- */
  LR.ride('game-ads', function (ctx) {
    if (!WEAP.length) return none(ctx);
    var st = { key: 'ads', slow: 5, t: 0, run: false }, SPAN = 0.26, OLD_AK12 = 0.21;
    var V = ctx.svg({ ratio: 0.4, min: 230, max: 300 }, function (svg, W, Hh) {
      var x0 = W > 480 ? 86 : 64, x1 = W - 58, top = 20, bot = Hh - 34, rowH = (bot - top) / WEAP.length, X = function (s) { return x0 + (x1 - x0) * s / SPAN; };
      for (var t = 0; t <= 0.2501; t += 0.05) { LR.vline(svg, X(t), top, bot, 'st-grid'); LR.label(svg, X(t), bot + 16, F(t * 1000, 0), '', 'middle'); }
      LR.label(svg, (x0 + x1) / 2, Hh - 4, 'Time after the press (ms)', '', 'middle');
      if (st.key === 'ads') { LR.vline(svg, X(OLD_AK12), top - 6, bot, 'st-ref'); LR.label(svg, X(OLD_AK12) + 5, top + 2, 'AK-12 before 11-27: 210 ms', 't-ink', W - X(OLD_AK12) < 190 ? 'end' : 'start'); }
      WEAP.forEach(function (w, i) {
        var y = top + rowH * (i + 0.5), dur = w[st.key], done = st.t >= dur;
        LR.label(svg, 4, y + 4, w.name, 't-ink');
        svg.appendChild(h('rect', { x: x0, y: y - 6, width: x1 - x0, height: 12, class: 'f-raised', rx: 3 }));
        svg.appendChild(h('rect', { x: x0, y: y - 6, width: Math.max(0, X(Math.min(st.t, dur)) - x0), height: 12, class: 'f-' + SER[i], rx: 3 }));
        LR.vline(svg, X(dur), y - 10, y + 10, 'st-ink');
        LR.label(svg, X(dur) + 6, y + 4, F(dur * 1000, 0) + ' ms' + (done ? '  ready' : ''), done ? 't-b' : '', 'start');
        LR.hit(svg, x0, y - rowH / 2, x1 - x0, rowH, function () { return [w.name, 'Sight raised in ' + F(w.ads * 1000, 0) + ' ms', 'Sprint to first shot ' + F(w.s2f * 1000, 0) + ' ms']; }, null, w.name);
      });
    });
    var L = ctx.loop(function (dt) {
      if (!st.run) return;
      st.t += dt / st.slow;
      if (st.t >= SPAN) { st.t = SPAN; st.run = false; L.pause(); btn.textContent = 'Restart'; }
      V.redraw();
    }, { auto: false });
    var btn = ctx.button('Start', function () { st.t = 0; st.run = true; btn.textContent = 'Running'; L.play(); }, 'go');
    ctx.seg({ label: 'Clock', options: [[1, 'Real time'], [5, '5 times slower'], [20, '20 times slower']], value: st.slow, on: function (v) { st.slow = v; } });
    ctx.seg({ label: 'Timed', options: [['ads', 'Raising the sight'], ['s2f', 'Sprint to first shot']], value: st.key, on: function (v) { st.key = v; st.t = 0; st.run = false; btn.textContent = 'Start'; V.redraw(); } });
    ctx.table([{ label: 'Gun' }, { label: 'Sight raised (ms)', r: 1 }, { label: 'Sprint to first shot (ms)', r: 1 }], function () { return WEAP.map(function (w) { return [w.name, F(w.ads * 1000, 0), F(w.s2f * 1000, 0)]; }); });
  });

  /* ---------- G4: health and armour ---------- */
  LR.ride('game-health', function (ctx) {
    var WIN = 24, s = { hp: 100, ar: 50, last: -99, t: 0, deadUntil: 0, hist: [], marks: [] };
    var ro = ctx.readouts([{ k: 'hp', label: 'Health', hot: true }, { k: 'ar', label: 'Armour' }, { k: 'rg', label: 'Regeneration' }]);
    function hurt(amount, bypass, name) {
      if (s.deadUntil) return;
      var inc = amount;
      if (!bypass && s.ar > 0) { var a = Math.min(s.ar, inc); s.ar -= a; inc -= a; }
      s.hp = Math.max(0, s.hp - inc); s.last = s.t; s.marks.push([s.t, name]);
      if (s.hp <= 0) { s.deadUntil = s.t + 3; ctx.say('Down. The soldier respawns after 3 s with full health and armour.'); }
      else ctx.say(name + ': ' + F(amount, 1) + ' damage. ' + (bypass ? 'Fire ignores the armour.' : s.ar > 0 ? 'The armour took all of it.' : 'The armour is gone, the rest went into health.'));
    }
    var V = ctx.canvas({ ratio: 0.42, min: 220, max: 300, label: 'Health and armour over the last 24 seconds' }, function (g, W, H) {
      var x0 = 40, x1 = W - 12, y0 = H - 26, y1 = 12, X = function (t) { return x1 - (s.t - t) / WIN * (x1 - x0); }, Y = function (v) { return y0 - v / 100 * (y0 - y1); };
      g.lineWidth = 1; g.strokeStyle = LR.c('grid');
      [0, 25, 50, 75, 100].forEach(function (v) { g.beginPath(); g.moveTo(x0, Y(v)); g.lineTo(x1, Y(v)); g.stroke(); LR.txt(g, String(v), x0 - 6, Y(v) + 4, { align: 'right', size: 11 }); });
      for (var k = 0; k <= WIN; k += 4) LR.txt(g, k === 0 ? 'now' : '-' + k + ' s', x1 - k / WIN * (x1 - x0), H - 8, { align: 'center', size: 11 });
      s.marks.forEach(function (m) { if (s.t - m[0] < WIN) { g.strokeStyle = LR.c('axis'); g.setLineDash([3, 3]); g.beginPath(); g.moveTo(X(m[0]), y0); g.lineTo(X(m[0]), y1); g.stroke(); g.setLineDash([]); } });
      [['ar', 's3'], ['hp', 's1']].forEach(function (p) {
        g.strokeStyle = LR.c(p[1]); g.lineWidth = 2.2; g.beginPath();
        s.hist.forEach(function (r, i) { var x = X(r[0]), y = Y(p[0] === 'hp' ? r[1] : r[2]); if (i) g.lineTo(x, y); else g.moveTo(x, y); });
        g.stroke();
      });
      if (s.hist.length) { var r = s.hist[s.hist.length - 1]; LR.txt(g, 'health', x1 - 4, Y(r[1]) - 6, { align: 'right', size: 11, c: LR.c('ink') }); LR.txt(g, 'armour', x1 - 4, Y(r[2]) + 14, { align: 'right', size: 11, c: LR.c('ink') }); }
    });
    function show() {
      ro.set('hp', F(s.hp, 0)); ro.set('ar', F(s.ar, 0));
      var wait = 4 - (s.t - s.last);
      ro.set('rg', s.deadUntil ? 'respawn in ' + F(Math.max(0, s.deadUntil - s.t), 1) + ' s' : s.hp >= 100 ? 'full' : wait > 0 ? 'starts in ' + F(wait, 1) + ' s' : 'running, 55 per second');
      V.redraw();
    }
    ctx.loop(function (dt) {
      s.t += dt;
      if (s.deadUntil && s.t >= s.deadUntil) { s.deadUntil = 0; s.hp = 100; s.ar = 50; s.last = -99; ctx.say('Respawned. For 1.5 s no damage counts, unless the soldier fires.'); }
      if (!s.deadUntil && s.hp < 100 && s.t - s.last >= 4) s.hp = Math.min(100, s.hp + 55 * dt);
      s.hist.push([s.t, s.hp, s.ar]);
      while (s.hist.length && s.t - s.hist[0][0] > WIN) s.hist.shift();
      while (s.marks.length && s.t - s.marks[0][0] > WIN) s.marks.shift();
      show();
    });
    ctx.button('Rifle hit to the chest, 41.25', function () { hurt(41.25, false, 'Chest hit'); show(); });
    ctx.button('Headshot, 56.25', function () { hurt(56.25, false, 'Headshot'); show(); });
    ctx.button('Fire, 15', function () { hurt(15, true, 'Fire'); show(); });
    ctx.button('Ammo crate', function () { if (!s.deadUntil) { s.ar = 50; ctx.say('The crate refilled the armour. It rests for 20 s now.'); show(); } });
    ctx.legend([{ c: 's1', label: 'Health', kind: 'ln' }, { c: 's3', label: 'Armour', kind: 'ln' }]);
    s.hist.push([0, 100, 50]); show();
    ctx.say('Health 100 and armour 50. Press a button to hurt the soldier.');
  });

  /* ---------- G5: points and medals ---------- */
  LR.ride('game-score', function (ctx) {
    var st = { hs: false, wall: false, first: false, rev: false, come: false, dist: 12, multi: 1, streak: 1 };
    var out = h('div', { class: 'detail', 'aria-live': 'polite' });
    var ro = ctx.readouts([{ k: 'pts', label: 'Points for this kill', hot: true }, { k: 'n', label: 'Medals' }]);
    function calc() {
      var rows = [['Kill', 100]];
      if (st.first) rows.push(['First blood', 50]);
      if (st.hs) rows.push(['Headshot', 50]);
      if (st.wall) rows.push(['Wallbang', 50]);
      if (st.dist >= 30) rows.push(['Longshot, 30 m or more', 50]); else if (st.dist <= 3) rows.push(['Point blank, 3 m or less', 25]);
      if (st.rev) rows.push(['Revenge', 50]);
      if (st.come) rows.push(['Comeback', 75]);
      if (st.multi === 2) rows.push(['Double kill', 50]); else if (st.multi === 3) rows.push(['Triple kill', 100]); else if (st.multi >= 4) rows.push(['Multi kill', 150]);
      var sm = { 3: ['Rampage', 75], 5: ['Unstoppable', 125], 7: ['Relentless', 175], 10: ['Untouchable', 250] }[st.streak];
      if (sm) rows.push([sm[0] + ', streak of ' + st.streak, sm[1]]);
      var total = rows.reduce(function (a, r) { return a + r[1]; }, 0);
      LR.clear(out); out.appendChild(h('h5', { text: 'Score popups' }));
      out.appendChild(h('dl', { class: 'kv' }, rows.map(function (r) { return [h('dt', { text: r[0] }), h('dd', { class: 'num', text: '+' + r[1] })]; })));
      if (!sm && st.streak > 1) out.appendChild(h('p', { class: 'cap', text: 'A streak medal is given at exactly 3, 5, 7 and 10 kills without dying.' }));
      ro.set('pts', String(total)); ro.set('n', String(rows.length - 1));
    }
    var chips = h('div', { class: 'chips' }, [['hs', 'Headshot'], ['wall', 'Through a wall'], ['first', 'First kill of the match'], ['rev', 'The victim was the last killer of this soldier'], ['come', 'After 3 or more deaths in a row']].map(function (c) {
      var b = h('button', { type: 'button', class: 'chip', 'aria-pressed': 'false', text: c[1], onclick: function () { st[c[0]] = !st[c[0]]; b.setAttribute('aria-pressed', st[c[0]] ? 'true' : 'false'); ctx.touch(); calc(); } });
      return b;
    }));
    ctx.stage.appendChild(h('div', { class: 'two' }, h('div', { class: 'stack' }, h('p', { class: 'cap', text: 'What was true for this kill:' }), chips), out));
    ctx.slider({ label: 'Distance of the shot', min: 1, max: 60, step: 1, value: st.dist, unit: 'm', on: function (v) { st.dist = v; calc(); } });
    ctx.seg({ label: 'Kills within 4 s of each other', options: [[1, '1'], [2, '2'], [3, '3'], [4, '4 or more']], value: 1, on: function (v) { st.multi = v; calc(); } });
    ctx.slider({ label: 'Kills in a row without dying', min: 1, max: 12, step: 1, value: st.streak, on: function (v) { st.streak = v; calc(); } });
    calc();
  });

  /* ---------- G6: after a death ---------- */
  LR.ride('game-killcam', function (ctx) {
    var st = { head: false, t: -0.5, run: false };
    var detail = h('div', { class: 'say', 'aria-live': 'polite' });
    function phases() { var p = [[0, 1.7, 'Death view', 'The soldier falls as a ragdoll. The memory of the killer keeps recording for 0.95 s more.'], [1.7, 4.9, 'Killcam, 3.2 s', 'The last 2.0 s before the kill and 0.95 s after it, through the eyes of the killer, with the sight, the recoil and the hit markers as the killer saw them.']]; if (st.head) p.push([4.9, 7.4, 'Bullet cam, 2.5 s', 'The camera follows the bullet in four beats: launch, chase, swing and impact.']); return p; }
    function end() { return st.head ? 7.4 : 4.9; }
    var V = ctx.svg({ ratio: 0.34, min: 210, max: 250 }, function (svg, W, Hh) {
      var x0 = 14, x1 = W - 14, T0 = -5.5, T1 = 8.6, X = function (t) { return x0 + (x1 - x0) * (t - T0) / (T1 - T0); }, yA = 34, yB = 122;
      LR.label(svg, x0, 14, 'Ring memory of the killer: always the last 5.5 s (330 samples at 60 per second)', 't-ink');
      svg.appendChild(h('rect', { x: X(-5.5), y: yA, width: X(0.95) - X(-5.5), height: 22, class: 'f-raised', rx: 3 }));
      svg.appendChild(h('rect', { x: X(-2.0), y: yA, width: X(0.95) - X(-2.0), height: 22, class: 'f-s1', rx: 3 }));
      LR.label(svg, (X(-2.0) + X(0.95)) / 2, yA + 38, 'replayed: -2.0 to +0.95 s', '', 'middle');
      LR.label(svg, X(-5.5), yA + 38, '5.5 s before', '', 'start');
      LR.label(svg, x0, yB - 12, 'What the victim sees', 't-ink');
      phases().forEach(function (p, i) {
        var on = st.t >= p[0] && st.t < p[1];
        svg.appendChild(h('rect', { x: X(p[0]) + 1, y: yB, width: X(p[1]) - X(p[0]) - 2, height: 30, class: 'box' + (on ? ' on' : ''), rx: 4 }));
        if (X(p[1]) - X(p[0]) > 70) LR.label(svg, (X(p[0]) + X(p[1])) / 2, yB + 19, p[2], on ? 't-b' : 't-ink', 'middle');
        LR.hit(svg, X(p[0]), yB, X(p[1]) - X(p[0]), 30, function () { return [p[2], p[3]]; }, function () { st.t = p[0] + 0.01; st.run = false; show(); }, p[2]);
      });
      svg.appendChild(h('rect', { x: X(end()) + 1, y: yB, width: x1 - X(end()) - 1, height: 30, class: 'f-raised', rx: 4 }));
      if (x1 - X(end()) > 60) LR.label(svg, (X(end()) + x1) / 2, yB + 19, 'Respawn', 't-ink', 'middle');
      svg.appendChild(h('rect', { x: X(-5.5), y: yB, width: X(0) - X(-5.5) - 1, height: 30, class: 'f-raised', rx: 4 }));
      LR.label(svg, (X(-5.5) + X(0)) / 2, yB + 19, 'Live play', 't-ink', 'middle');
      LR.vline(svg, X(0), yA - 6, yB + 44, 'st-ref'); LR.label(svg, X(0), yB + 58, 'death', 't-ink', 'middle');
      for (var t = -4; t <= 8; t += 2) if (t !== 0) LR.label(svg, X(t), yB + 58, (t > 0 ? '+' : '') + t + ' s', '', 'middle');
      var px = X(LR.clamp(st.t, T0, T1));
      svg.appendChild(h('line', { x1: px, x2: px, y1: yA - 8, y2: yB + 38, class: 'st-accent', 'stroke-width': 2.5 }));
    });
    function show() {
      var txt = st.t < 0 ? 'Live play. Every soldier is recorded into its ring memory all the time.' : st.t >= end() ? 'The clips are over and the soldier respawns. The respawn delay is stretched when the clips take longer than the delay.' : '';
      phases().forEach(function (p) { if (st.t >= p[0] && st.t < p[1]) txt = p[2] + '. ' + p[3]; });
      detail.textContent = txt; V.redraw();
    }
    ctx.stage.appendChild(detail);
    var L = ctx.loop(function (dt) { if (!st.run) return; st.t += dt * 1.6; if (st.t > end() + 0.9) { st.run = false; L.pause(); } show(); }, { auto: false });
    ctx.button('Play', function () { st.t = -1.2; st.run = true; L.play(); }, 'go');
    ctx.seg({ label: 'Kind of kill', options: [[0, 'Body shot'], [1, 'Headshot']], value: 0, on: function (v) { st.head = !!v; show(); } });
    show();
  });

  /* ---------- G7: keyboard ---------- */
  LR.ride('game-keys', function (ctx) {
    var KEYS = {
      Esc: ['Pause or back', 'Opens the pause menu: Resume, Settings, Restart Match, Main Menu, Quit.'], F3: ['Bot debug view', 'In matches of bots against bots: cycles the debug view between the followed bot, all bots and off.'],
      '1': ['Rifle', 'Selects the primary weapon.'], '2': ['Pistol', 'Selects the MK23 sidearm.'], '3': ['Knife', '150 damage within 1.9 m.'], '4': ['Torch', 'A hand torch for dark corners.'],
      Tab: ['Scoreboard', 'Shown while held.'], Q: ['Lean left', 'Leans the body around a corner.'], W: ['Forward', 'Move forward.'], E: ['Lean right', 'Leans the body around a corner.'], R: ['Reload', 'Reloads the gun. A reload with rounds left ends sooner than a reload from empty.'], T: ['Chat', 'Type an order for the team bots (flank, hold, push, regroup), then Enter.'], I: ['Inspect', 'Raises the weapon into the inspect pose. In that pose 1 changes the barrel attachment, 2 the grip and 3 the sight.'],
      Shift: ['Sprint', 'Held, or a toggle if set so in the settings.'], A: ['Left', 'Strafe left.'], S: ['Back', 'Move backward.'], D: ['Right', 'Strafe right.'], F: ['Knife stab, resupply', 'Stabs once with the knife and raises the gun again. At an ammo crate within 3.0 m, F also takes ammunition and armour.'], G: ['Grenade', 'Throws a frag grenade with a fuse of 2.8 s.'], L: ['Laser', 'Switches the weapon laser on or off.'],
      Ctrl: ['Crouch', 'Same as C.'], Z: ['Prone', 'Lies down or gets up.'], X: ['Hold crouch, slide', 'Hold to crouch; press twice while running to slide.'], C: ['Crouch', 'Toggles crouching.'], V: ['Order wheel', 'Opens a wheel with orders for the team bots, or changes the camera in spectator view.'], B: ['Fire mode', 'Switches between automatic and single fire.'], N: ['Next sight', 'Switches to the next sight while aiming.'], M: ['Full map', 'Shows the full map while held.'], Space: ['Jump', 'Jump, climb over an obstacle, or stand up.'],
      'Left mouse': ['Fire', 'Fires the weapon.'], 'Right mouse': ['Aim', 'Raises the sight (ADS).'], Wheel: ['Swap weapon', 'Switches between the carried weapons.'], Mouse: ['Look', 'Turns the view. Sensitivity 0.1 to 5.0, with its own factor while aiming.']
    };
    var ROWS = [['Esc', 'F3', '1', '2', '3', '4'], ['Tab', 'Q', 'W', 'E', 'R', 'T', 'I'], ['Shift', 'A', 'S', 'D', 'F', 'G', 'L'], ['Ctrl', 'Z', 'X', 'C', 'V', 'B', 'N', 'M', 'Space'], ['Mouse', 'Left mouse', 'Right mouse', 'Wheel']];
    var WIDE = { Tab: 'w2', Shift: 'w2', Ctrl: 'w2', Esc: 'w2', Space: 'w3', Mouse: 'w2', 'Left mouse': 'w3', 'Right mouse': 'w3', Wheel: 'w2' };
    var detail = h('div', { class: 'detail', 'aria-live': 'polite' }), btns = {};
    function pick(k) {
      Object.keys(btns).forEach(function (n) { btns[n].setAttribute('aria-pressed', n === k ? 'true' : 'false'); });
      LR.clear(detail); detail.appendChild(h('h5', { text: k + ': ' + KEYS[k][0] })); detail.appendChild(h('p', { text: KEYS[k][1] }));
    }
    var board = h('div', { class: 'keys scroll-x', tabindex: 0, role: 'group', 'aria-label': 'Keyboard. Press a key to see its action.' }, ROWS.map(function (r) {
      return h('div', { class: 'row' }, r.map(function (k) { var b = h('button', { type: 'button', class: 'key ' + (WIDE[k] || ''), 'aria-pressed': 'false', text: k, onclick: function () { pick(k); ctx.touch(); } }); btns[k] = b; return b; }));
    }));
    ctx.root.addEventListener('keydown', function (e) {
      var map = { ' ': 'Space', Escape: 'Esc', Control: 'Ctrl' }, k = map[e.key] || (e.key.length === 1 ? e.key.toUpperCase() : e.key);
      if (KEYS[k] && k !== 'Tab' && !(e.target && e.target.tagName === 'INPUT')) { if (k === 'Space') e.preventDefault(); pick(k); }
    });
    ctx.stage.appendChild(h('div', { class: 'two' }, board, detail));
    pick('W');
  });

  /* ---------- G8: field of view ---------- */
  LR.ride('game-fov', function (ctx) {
    var st = { h: 90, asp: 16 / 9 }, R = Math.PI / 180;
    var ro = ctx.readouts([{ k: 'v', label: 'Vertical angle, kept' }, { k: 'h', label: 'Horizontal angle on this screen', hot: true }]);
    var V = ctx.svg({ ratio: 0.5, min: 230, max: 300 }, function (svg, W, Hh) {
      var v = 2 * Math.atan(Math.tan(st.h * R / 2) * 9 / 16), ha = 2 * Math.atan(Math.tan(v / 2) * st.asp), ref = 2 * Math.atan(Math.tan(v / 2) * 16 / 9);
      var cx = W * 0.27, cy = Hh - 30, rad = Math.min(W * 0.24, Hh - 60);
      function wedge(a, cls, op) { var x1 = cx - rad * Math.sin(a / 2), x2 = cx + rad * Math.sin(a / 2), y = cy - rad * Math.cos(a / 2); svg.appendChild(h('path', { d: 'M' + cx + ' ' + cy + 'L' + x1.toFixed(1) + ' ' + y.toFixed(1) + 'A' + rad + ' ' + rad + ' 0 ' + (a > Math.PI ? 1 : 0) + ' 1 ' + x2.toFixed(1) + ' ' + y.toFixed(1) + 'Z', class: cls, opacity: op })); }
      wedge(ha, 'f-s1', 0.28); wedge(ref, 'f-ink', 0.10);
      LR.dot(svg, cx, cy, 5, 'f-ink'); LR.label(svg, cx, cy + 18, 'seen from above', '', 'middle');
      LR.label(svg, cx, cy - rad - 8, F(ha / R, 1) + ' deg', 't-b', 'middle');
      var bw = Math.min(W * 0.4, 260), bh0 = bw * 9 / 16, sx = W * 0.56, sy = (Hh - bh0) / 2 - 6, w = bh0 * st.asp, maxW = W - sx - 10, k = w > maxW ? maxW / w : 1;
      svg.appendChild(h('rect', { x: sx, y: sy + bh0 * (1 - k) / 2, width: w * k, height: bh0 * k, class: 'box on', rx: 3 }));
      var rw = bh0 * 16 / 9 * k; svg.appendChild(h('rect', { x: sx + (w * k - rw) / 2, y: sy + bh0 * (1 - k) / 2, width: rw, height: bh0 * k, class: 'st-ref', fill: 'none' }));
      LR.label(svg, sx + w * k / 2, sy + bh0 * (1 - k) / 2 + bh0 * k + 18, 'the screen, with the 16:9 picture dashed', '', 'middle');
      ro.set('v', F(v / R, 1) + ' deg'); ro.set('h', F(ha / R, 1) + ' deg');
    });
    ctx.slider({ label: 'FOV setting (horizontal, 16:9)', min: 65, max: 120, step: 1, value: st.h, unit: 'deg', on: function (v) { st.h = v; V.redraw(); } });
    ctx.seg({ label: 'Screen', options: [[4 / 3, '4:3'], [16 / 10, '16:10'], [16 / 9, '16:9'], [21 / 9, '21:9'], [32 / 9, '32:9']], value: st.asp, on: function (v) { st.asp = v; V.redraw(); } });
  });

  /* ---------- G6: a foot that stands, and one that slides (toy) ---------- */
  LR.ride('game-legs', function (ctx) {
    var CLIP = 1.6, DUTY = 0.6, THIGH = 0.45, SHIN = 0.45, HIP = 0.86;
    var st = { v: 2.6, hold: true, go: true }, now = 0, x = 0, ph = 0, marks = [], feet = [{ o: 0 }, { o: 0.5 }], slid = 0, slideV = 0;
    feet.forEach(function (f) { f.x = 0; f.y = 0; f.down = false; f.px = 0; });
    function cadence() { return st.hold ? 0.55 + 0.32 * Math.max(0.3, now) : 0.55 + 0.32 * CLIP; }   /* steps of one leg per second */
    function stride() { return (st.hold ? now : CLIP) / cadence(); }                                  /* way of the body in one cycle */
    var ro = ctx.readouts([{ k: 'v', label: 'Pace of the body' }, { k: 's', label: 'Speed of the standing foot', hot: true }, { k: 'd', label: 'Slid in the last 10 m' }]);
    var V = ctx.canvas({ ratio: 0.52, min: 220, max: 330, label: 'Side view of a walking figure with marks of its feet on the floor' }, function (g, W, H) {
      var sc = H * 0.46, fy = H - 44, ox = W * 0.45, X = function (w) { return ox + (w - x) * sc; }, Y = function (m) { return fy - m * sc; }, i;
      g.strokeStyle = LR.c('grid'); g.lineWidth = 1;
      for (i = Math.floor(x - W / sc); i < x + W / sc; i++) { g.beginPath(); g.moveTo(X(i), fy); g.lineTo(X(i) - 14, fy + 22); g.stroke(); }
      g.strokeStyle = LR.c('axis'); g.lineWidth = 1.5; g.beginPath(); g.moveTo(0, fy); g.lineTo(W, fy); g.stroke();
      marks.forEach(function (m) { g.fillStyle = LR.alpha(LR.c(m.b - m.a > 0.06 ? 's2' : 's3'), 0.85); g.fillRect(X(m.a) - 3, fy + 4 + m.i * 8, Math.max(6, (m.b - m.a) * sc + 6), 5); });
      var bob = now > 0.2 ? 0.02 * Math.cos(ph * 12.566) : 0, hx = X(x), hy = Y(HIP + bob);
      feet.forEach(function (f, n) {
        var fx = X(f.x), fyy = Y(f.y + 0.06), dx = (fx - hx) / sc, dy = (fyy - hy) / sc, d = LR.clamp(Math.sqrt(dx * dx + dy * dy), 0.2, THIGH + SHIN - 0.004);
        var a = Math.atan2(dy, dx), k = Math.acos(LR.clamp((THIGH * THIGH + d * d - SHIN * SHIN) / (2 * THIGH * d), -1, 1)), kx = hx + Math.cos(a - k) * THIGH * sc, ky = hy + Math.sin(a - k) * THIGH * sc;
        g.strokeStyle = LR.c(n ? 'muted' : 'ink'); g.lineWidth = 7; g.lineCap = 'round'; g.lineJoin = 'round';
        g.beginPath(); g.moveTo(hx, hy); g.lineTo(kx, ky); g.lineTo(fx, fyy); g.stroke();
        g.lineWidth = 6; g.strokeStyle = f.down ? LR.c(st.hold || Math.abs(now - CLIP) < 0.05 ? 's3' : 's2') : LR.c(n ? 'muted' : 'ink'); g.beginPath(); g.moveTo(fx - 3, fyy + 3); g.lineTo(fx + 0.17 * sc, fyy + (f.down ? 3 : 7)); g.stroke();
      });
      g.strokeStyle = LR.c('ink'); g.lineWidth = 13; g.beginPath(); g.moveTo(hx, hy); g.lineTo(hx + now * 2.2, Y(HIP + 0.5 + bob)); g.stroke();
      g.fillStyle = LR.c('ink'); g.beginPath(); g.arc(hx + now * 2.6 + 2, Y(HIP + 0.72 + bob), 0.115 * sc, 0, 6.283); g.fill();
    });
    function step(dt) {
      var want = st.go ? st.v : 0; now += LR.clamp(want - now, -6 * dt, 6 * dt);
      x += now * dt;
      var moving = now > 0.15 || !st.hold && st.go; if (moving) ph = (ph + cadence() * dt) % 1;
      var S = stride(), sv = 0, any = false;
      feet.forEach(function (f, n) {
        var p = (ph + f.o) % 1, was = f.down, old = f.x; f.down = p < DUTY || !moving;
        if (f.down) {
          if (!was) { if (st.hold) f.x = x + S * DUTY / 2; else f.x = x + CLIP / cadence() * (DUTY / 2 - p); marks.push({ a: f.x, b: f.x, i: n }); old = f.x; }
          else if (!st.hold && moving) f.x = x + CLIP / cadence() * (DUTY / 2 - p);
          f.y = 0; var m = marks.filter(function (q) { return q.i === n; }).pop();
          if (m) { m.a = Math.min(m.a, f.x); m.b = Math.max(m.b, f.x); }
          if (!any && was) { sv = Math.abs(f.x - old) / dt; any = true; slid += Math.abs(f.x - old); }
          f.px = f.x;
        } else {
          var q = (p - DUTY) / (1 - DUTY), e = q * q * (3 - 2 * q), to = st.hold ? x + S * (DUTY / 2 + (1 - DUTY) * (1 - q)) : x + S * DUTY / 2;
          f.x = LR.lerp(st.hold ? f.px : x - S * DUTY / 2, to, e); f.y = 0.12 * Math.sin(q * 3.1416);
        }
      });
      slideV += (sv - slideV) * Math.min(1, dt * 8);
      marks = marks.filter(function (m) { return m.b > x - 9; });
      slid *= Math.exp(-now * dt / 10);
      ro.set('v', F(now, 1) + ' m/s'); ro.set('s', F(slideV, 2) + ' m/s'); ro.set('d', F(slid, 1) + ' m');
      V.redraw();
    }
    ctx.seg({ label: 'Feet', options: [[1, 'Held in place'], [0, 'Old blend']], value: 1, on: function (v) { st.hold = !!v; } });
    ctx.slider({ label: 'Pace', min: 0.6, max: 5, step: 0.1, dec: 1, unit: 'm/s', value: st.v, on: function (v) { st.v = v; } });
    ctx.toggle({ label: 'Stand still', value: false, on: function (v) { st.go = !v; } });
    ctx.legend([{ c: 's3', label: 'Foot in place' }, { c: 's2', label: 'Foot slides' }]);
    ctx.loop(step);
    step(0.016);
  });

  /* ---------- G7: speed of a standing foot, before and after (measured, specs/B354.md) ---------- */
  LR.ride('game-slide', function (ctx) {
    var D = [['Start ahead', 1.35, 0.17], ['Step left', 5.61, 0.12], ['Back', 2.73, 0.15], ['Ahead and left', 2.05, 0.02], ['Ahead and right', 2.12, 0.38], ['Sprint', 13.4, 0.49], ['Crouched ahead', 6.66, 0.77], ['Walk and turn', 0.73, 0.48], ['Walk, aiming', 0.14, 0.21]], on = -1;
    var ro = ctx.readouts([{ k: 'n', label: 'Way' }, { k: 'b', label: 'Before' }, { k: 'a', label: 'Now', hot: true }]);
    var LO = Math.log(0.01), HI = Math.log(20);
    var V = ctx.svg({ ratio: 0.62, min: 300, max: 400, label: 'Speed of a standing foot before and after, by direction' }, function (svg, W, Hh) {
      var L = 112, R = W - 16, T = 10, B = Hh - 40, rowH = (B - T) / D.length, X = function (v) { return L + (R - L) * (Math.log(v) - LO) / (HI - LO); };
      [0.01, 0.1, 1, 10].forEach(function (t) { LR.vline(svg, X(t), T, B, 'st-grid'); LR.label(svg, X(t), B + 16, String(t), '', 'middle'); });
      LR.label(svg, (L + R) / 2, Hh - 6, 'Speed of a standing foot (m/s)', '', 'middle');
      D.forEach(function (d, i) {
        var y = T + rowH * (i + 0.5), g = LR.h('g', { onmouseenter: function () { pick(i); }, onclick: function () { pick(i); } });
        g.appendChild(LR.h('rect', { x: 0, y: y - rowH / 2, width: W, height: rowH, class: 'f-raised', opacity: i === on ? 0.7 : 0 }));
        svg.appendChild(g);
        LR.label(g, L - 8, y + 4, d[0], i === on ? 't-ink' : '', 'end');
        g.appendChild(LR.h('line', { x1: X(d[1]), x2: X(d[2]), y1: y, y2: y, class: 'st-axis', 'stroke-width': 2 }));
        LR.dot(g, X(d[1]), y, 5, 'f-s2'); LR.dot(g, X(d[2]), y, 5, 'f-s1');
      });
    });
    function pick(i) { if (i === on) return; on = i; var d = D[i]; ro.set('n', d[0]); ro.set('b', F(d[1]) + ' m/s'); ro.set('a', F(d[2]) + ' m/s'); V.redraw(); }
    ctx.legend([{ c: 's2', label: 'Before' }, { c: 's1', label: 'Now' }]);
    ctx.button('Next way', function () { pick((on + 1) % D.length); });
    ctx.table([{ label: 'Way' }, { label: 'Before (m/s)', r: 1 }, { label: 'Now (m/s)', r: 1 }], function () { return D.map(function (d) { return [d[0], F(d[1]), F(d[2])]; }); });
    pick(5);
  });
})();
