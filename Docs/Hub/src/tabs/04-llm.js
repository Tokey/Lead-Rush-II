/* LLM zone. Constants are those of LLMCommander.cs and GroqClient.cs (see Docs/AI_Collaboration/specs/B210_facts_llm_bots.md);
   results are those of Docs/AI_Collaboration/LLM_BOT_STUDY.md, sections 2 and 3. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h, RAD = Math.PI / 180;
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function along(pts, u) {
    var len = [], tot = 0, i;
    for (i = 1; i < pts.length; i++) { len.push(Math.sqrt(Math.pow(pts[i][0] - pts[i - 1][0], 2) + Math.pow(pts[i][1] - pts[i - 1][1], 2))); tot += len[i - 1]; }
    var d = LR.clamp(u, 0, 1) * tot;
    for (i = 0; i < len.length; i++) { if (d <= len[i] || i === len.length - 1) { var k = len[i] ? Math.min(1, d / len[i]) : 0; return [LR.lerp(pts[i][0], pts[i + 1][0], k), LR.lerp(pts[i][1], pts[i + 1][1], k)]; } d -= len[i]; }
    return pts[0];
  }
  function cross(svg, x, y, r, cls) { svg.appendChild(h('path', { d: 'M' + (x - r) + ' ' + (y - r) + 'L' + (x + r) + ' ' + (y + r) + 'M' + (x - r) + ' ' + (y + r) + 'L' + (x + r) + ' ' + (y - r), class: 'ln ' + (cls || 'st-bad') })); }

  /* ---------- L1: slow loop and fast loop ---------- */
  LR.ride('llm-loop', function (ctx) {
    var CAP = { cmd: 60, micro: 8, pilot: 5.5 }, T = 60;
    var s = { I: 8, rtt: 0.4, mode: 'cmd', fail: 'none', at: 20 };
    var ro = ctx.readouts([{ k: 'i', label: 'Interval in use' }, { k: 'c', label: 'Calls answered' }, { k: 'cov', label: 'Time under an order', hot: true }, { k: 'age', label: 'Oldest advice still followed' }, { k: 'm', label: 'A sprinting enemy moves during the round trip' }]);
    function sim() {
      var I = Math.min(s.I, CAP[s.mode]), calls = [], k, t;
      for (k = 0, t = 0; t < T; k++, t += I) calls.push({ t: t, ok: s.fail === 'none' ? true : s.fail === 'third' ? k % 3 !== 2 : k % 3 === 0, arr: t + s.rtt });
      var good = calls.filter(function (c) { return c.ok && c.arr < T; }), orders = [], cov = 0, age = 0;
      good.forEach(function (c, i) { var end = Math.min(c.arr + 1.6 * I, i + 1 < good.length ? good[i + 1].arr : T, T); orders.push({ a: c.arr, b: end, sent: c.t }); cov += end - c.arr; age = Math.max(age, end - c.t); });
      return { I: I, calls: calls, good: good.length, orders: orders, cov: cov / T, age: age };
    }
    var V = ctx.svg({ ratio: 0.44, min: 240, max: 300, label: 'Timeline of one minute: the local bot, the calls to the model and the orders in force' }, function (svg, W, H) {
      var r = sim(), A = LR.axes(svg, W, H, { m: [8, 14, 40, 14], x: { d: [0, T], ticks: [0, 10, 20, 30, 40, 50, 60], grid: true, label: 'Time in the match (s)' }, y: { d: [0, 1], ticks: [] } });
      var rh = (A.y0 - A.y1) / 3, names = ['The bot plays by itself, 60 steps per second', 'Calls: sent, waiting, answered or refused', 'An order of the model is in force'];
      names.forEach(function (n, i) { LR.label(svg, A.x0 + 2, A.y1 + i * rh + 14, n, 't-ink'); });
      svg.appendChild(h('rect', { x: A.x0, y: A.y1 + 22, width: A.x1 - A.x0, height: rh - 32, rx: 3, class: 'f-s1', opacity: 0.6 }));
      var yc = A.y1 + rh + 22 + (rh - 32) / 2;
      r.calls.forEach(function (c) {
        svg.appendChild(h('line', { x1: A.X(c.t), x2: A.X(Math.min(T, c.arr)), y1: yc, y2: yc, class: 'ln st-muted' }));
        svg.appendChild(h('line', { x1: A.X(c.t), x2: A.X(c.t), y1: yc - 7, y2: yc + 7, class: 'ln st-muted' }));
        if (c.arr < T) { if (c.ok) LR.dot(svg, A.X(c.arr), yc, 5, 'f-good'); else cross(svg, A.X(c.arr), yc, 5); }
      });
      r.orders.forEach(function (o) { svg.appendChild(h('rect', { x: A.X(o.a), y: A.y1 + 2 * rh + 22, width: Math.max(1, A.X(o.b) - A.X(o.a) - 2), height: rh - 32, rx: 3, class: 'f-s2' })); });
      LR.vline(svg, A.X(s.at), A.y1, A.y0, 'st-accent');
      ro.set('i', F(r.I, 1) + ' s' + (r.I < s.I ? ' (capped by the mode)' : '')); ro.set('c', r.good + ' of ' + r.calls.length);
      ro.set('cov', F(100 * r.cov, 0) + ' %'); ro.set('age', r.orders.length ? F(r.age, 1) + ' s' : 'no order'); ro.set('m', F(6.1 * s.rtt, 1) + ' m');
      var cur = null; r.orders.forEach(function (o) { if (s.at >= o.a && s.at < o.b) cur = o; });
      ctx.say(cur ? 'At ' + F(s.at, 1) + ' s the bot follows an order that was asked for at ' + F(cur.sent, 1) + ' s. The report behind it is ' + F(s.at - cur.sent, 1) + ' s old.'
        : 'At ' + F(s.at, 1) + ' s no order is in force. The bot follows its own rules and loses nothing but the advice.');
    });
    ctx.legend([{ c: 's1', label: 'Local bot' }, { c: 'good', label: 'Answer arrives' }, { c: 'bad', label: 'Call refused' }, { c: 's2', label: 'Order in force' }]);
    ctx.seg({ label: 'Mode', options: [['cmd', 'Commander'], ['micro', 'Tactical Micro'], ['pilot', 'Avatar Pilot']], value: s.mode, on: function (v) { s.mode = v; V.redraw(); } });
    ctx.seg({ label: 'Interval between calls', options: [[5, '5 s'], [8, '8 s'], [12, '12 s'], [18, '18 s']], value: s.I, on: function (v) { s.I = v; V.redraw(); } });
    ctx.slider({ label: 'Round trip of one call', min: 0.2, max: 3, step: 0.05, value: s.rtt, dec: 2, unit: 's', on: function (v) { s.rtt = v; V.redraw(); } });
    ctx.seg({ label: 'Service', options: [['none', 'Answers every call'], ['third', 'Refuses 1 of 3'], ['two', 'Refuses 2 of 3']], value: s.fail, on: function (v) { s.fail = v; V.redraw(); } });
    ctx.slider({ label: 'Look at the moment', min: 0, max: 60, step: 0.5, value: s.at, dec: 1, unit: 's', on: function (v) { s.at = v; V.redraw(); } });
  });

  /* ---------- L2: the wire ---------- */
  LR.ride('llm-wire', function (ctx) {
    var SENT = '{"map":"Deadsector",\n"score":{"us":5,"bestEnemy":7,"limit":30},\n"timeLeft":48,\n"squad":[{"id":"A1","x":4,"z":-6,"hp":88,\n"ammo":73,"doing":"Engage","sees":"E1"}],\n"enemies":[\n{"id":"E1","x":22,"z":-10,"seenAgo":0.0,"by":"A1"},\n{"id":"E2","x":12,"z":-30,"seenAgo":1.4,"by":"A2"}]}';
    var E1 = [22, -10], E2 = [12, -30], A2 = [23, -27];
    var M = {
      off: { dur: 4, sent: 'Nothing is sent. No call is made.', recv: 'Nothing comes back.',
        does: 'A1 keeps fighting E1 by its own rules. It fights standing, and it thinks about a flank only after its target has stayed in one spot for 6 s.' },
      cmd: { dur: 4, sent: SENT, recv: '{"plan":"Flank E2",\n"orders":[{"bot":"A1","order":"flank",\n"x":12,"z":-30,"target":"E2"}]}',
        does: 'The model names a place and an intent. A1 leaves its duel and flanks to (12, -30), where a teammate saw E2. Stance, peeks and bursts stay with the bot.' },
      micro: { dur: 4, sent: SENT, recv: '{"plan":"Pressure E1 from cover",\n"orders":[{"bot":"A1","order":"attack",\n"target":"E1","stance":"crouch",\n"peek":"jiggle","burst":"burst",\n"utility":"frag","aggression":0.5}]}',
        does: 'The model also says how to fight. A1 walks toward the place where E1 was last seen, crouches, throws a frag, and then peeks in short steps and fires in bursts.' },
      pilot: { dur: 3.4, sent: SENT, recv: '{"plan":"Close in on the right",\n"orders":[{"bot":"A1","order":"flank",\n"x":10,"z":-14,"stance":"crouch",\n"peek":"wideswing","burst":"burst",\n"actions":[\n{"cmd":"sprint_to","x":10,"z":-14,\n"dur":1.8,"ads":false},\n{"cmd":"crouch_peek","dir":1,\n"dur":1.6,"ads":true}]}]}',
        does: 'The model adds a script. A1 sprints to (10, -14) for 1.8 s, then crouches and peeks to the right with the sight raised for 1.6 s. The aim during both steps is still the aim of the bot.' }
    };
    var s = { m: 'cmd', t: 0 }, L = null;
    var sent = h('div', { class: 'wire' }), recv = h('div', { class: 'wire' }), does = h('div', { class: 'detail', 'aria-live': 'polite' });
    function pose() {
      var t = s.t, p, k;
      if (s.m === 'off') return { x: 4 + Math.sin(t * 3) * 1.3, z: -6, fire: E1, label: 'Engage E1, own decision' };
      if (s.m === 'cmd') { p = along([[4, -6], [0, -16], [3, -27], [10, -30]], t / 3.6); return { x: p[0], z: p[1], fire: t > 3.6 ? E2 : null, label: t < 3.6 ? 'Order: flank to (12, -30)' : 'Arrived. The fight is the business of the bot' }; }
      if (s.m === 'micro') { p = along([[4, -6], [11, -8]], t / 1.6); k = t > 2.6 ? Math.sin((t - 2.6) * 10) * 0.8 : 0; return { x: p[0], z: p[1] + k, crouch: t > 1.6, fire: t > 2.6 && k > 0 ? E1 : null, frag: t > 1.8 && t < 2.6 ? (t - 1.8) / 0.8 : null, label: t < 1.6 ? 'Order: attack E1' : t < 2.6 ? 'Crouch and throw a frag' : 'Jiggle peek, bursts' }; }
      p = along([[4, -6], [10, -14]], t / 1.8); k = t > 1.8 ? Math.max(0, Math.sin((t - 1.8) * 5.9)) * 1.5 : 0;
      return { x: p[0] + k, z: p[1], crouch: t > 1.8, fire: k > 1 ? E1 : null, label: t < 1.8 ? 'Step 1: sprint_to (10, -14)' : 'Step 2: crouch_peek to the right, sight raised' };
    }
    var V = ctx.canvas({ ratio: 0.66, min: 250, max: 380, label: 'Top view: the bot A1 carries out the answer of the model' }, function (g, W, H) {
      var x0 = -14, x1 = 40, z0 = -36, z1 = 2, sc = Math.min(W / (x1 - x0), (H - 34) / (z1 - z0)), ox = (W - (x1 - x0) * sc) / 2;
      function X(x) { return ox + (x - x0) * sc; } function Y(z) { return 4 + (z1 - z) * sc; }
      g.fillStyle = LR.c('bg'); g.fillRect(X(x0), Y(z1), (x1 - x0) * sc, (z1 - z0) * sc); g.strokeStyle = LR.c('line'); g.lineWidth = 1; g.strokeRect(X(x0) + 0.5, Y(z1) + 0.5, (x1 - x0) * sc - 1, (z1 - z0) * sc - 1);
      g.fillStyle = LR.c('line'); [[13, -3, 5, 9], [-2, -22, 9, 3], [15, -22, 3, 10], [22, -20, 6, 3]].forEach(function (w) { g.fillRect(X(w[0]), Y(w[1]), w[2] * sc, w[3] * sc); });
      var p = pose();
      function who(x, z, name, col, r, below) { g.beginPath(); g.arc(X(x), Y(z), r || 8, 0, 6.283); g.fillStyle = LR.c(col); g.fill(); g.lineWidth = 2; g.strokeStyle = LR.c('panel'); g.stroke(); LR.txt(g, name, X(x), Y(z) + (below ? 22 : -12), { size: 11.5, w: 600, align: 'center', c: LR.c('ink') }); }
      if (s.m !== 'off') { g.setLineDash([4, 4]); g.strokeStyle = LR.c('muted'); g.lineWidth = 1.2; g.beginPath(); var tgt = s.m === 'cmd' ? [12, -30] : s.m === 'micro' ? E1 : [10, -14]; g.moveTo(X(4), Y(-6)); g.lineTo(X(tgt[0]), Y(tgt[1])); g.stroke(); g.setLineDash([]); }
      if (p.fire) { g.strokeStyle = LR.c('accent'); g.lineWidth = 2; g.beginPath(); g.moveTo(X(p.x), Y(p.z)); g.lineTo(X(p.fire[0]), Y(p.fire[1])); g.stroke(); }
      if (p.frag != null) { var fx = LR.lerp(p.x, E1[0], p.frag), fz = LR.lerp(p.z, E1[1], p.frag); g.beginPath(); g.arc(X(fx), Y(fz) - Math.sin(p.frag * Math.PI) * 26, 4, 0, 6.283); g.fillStyle = LR.c('ink'); g.fill(); }
      who(E1[0], E1[1], 'E1', 's2'); who(E2[0], E2[1], 'E2, seen 1.4 s ago', 's2', 8, true); who(A2[0], A2[1], 'A2', 's1');
      who(p.x, p.z, p.crouch ? 'A1 (crouched)' : 'A1', 's1', p.crouch ? 6 : 9);
      var by = H - 22, bw = W - 16;
      if (s.m === 'pilot') {
        var w1 = bw * 1.8 / 3.4; g.fillStyle = LR.alpha(LR.c('s1'), 0.3); g.fillRect(8, by, w1 - 2, 14); g.fillStyle = LR.alpha(LR.c('s3'), 0.35); g.fillRect(8 + w1, by, bw - w1, 14);
        LR.txt(g, 'sprint_to 1.8 s', 12, by + 11, { size: 10.5, c: LR.c('ink') }); LR.txt(g, 'crouch_peek 1.6 s', 12 + w1, by + 11, { size: 10.5, c: LR.c('ink') });
        g.fillStyle = LR.c('accent'); g.fillRect(8 + bw * s.t / 3.4 - 1, by - 3, 2, 20);
      } else LR.txt(g, p.label + (s.m === 'off' ? '' : '. The order holds for 12.8 s at an interval of 8 s'), 8, by + 11, { size: 11.5, c: LR.c('ink') });
      if (s.m === 'pilot') LR.txt(g, p.label, 8, by - 8, { size: 11.5, c: LR.c('ink') });
    });
    ctx.stage.appendChild(h('div', { class: 'two' }, h('div', { class: 'stack' }, h('b', { text: 'Sent to the model' }), sent), h('div', { class: 'stack' }, h('b', { text: 'Received from the model' }), recv)));
    ctx.stage.appendChild(does);
    function show(play) {
      var m = M[s.m]; sent.textContent = m.sent; recv.textContent = m.recv; LR.clear(does); does.appendChild(h('p', { text: m.does }));
      if (play) { s.t = 0; L.play(); } V.redraw();
    }
    L = ctx.loop(function (dt) { s.t += dt; if (s.t >= M[s.m].dur) { s.t = M[s.m].dur; L.pause(); } V.redraw(); }, { auto: false });
    ctx.seg({ label: 'Mode', options: [['off', 'Off'], ['cmd', 'Commander'], ['micro', 'Tactical Micro'], ['pilot', 'Avatar Pilot']], value: s.m, on: function (v) { s.m = v; show(true); } });
    ctx.button('Play the answer', function () { show(true); });
    show(false);
  });

  /* ---------- L3: fog of war ---------- */
  LR.ride('llm-fog', function (ctx) {
    var MW = 40, MH = 28, MEM = 20;
    var ALLY = [{ id: 'A1', x: 6, y: 20, dir: -15 }, { id: 'A2', x: 30, y: 5, dir: 120 }], WALLS = [[16, 12, 2, 14], [22, 12, 12, 2]];
    var START = [[13, 17], [26, 20], [20, 7]];
    var EN = START.map(function (p, i) { return { id: 'E' + (i + 1), x: p[0], y: p[1], seen: null }; });
    var s = { now: 0, speed: 1, drag: null }, sc = 10, ox = 0;
    var ro = ctx.readouts([{ k: 'n', label: 'Enemies in the report', hot: true }, { k: 'h', label: 'Left out' }]);
    var wire = h('div', { class: 'wire', 'aria-live': 'off' });
    function blocked(ax, ay, bx, by) {
      for (var i = 1; i < 60; i++) { var x = LR.lerp(ax, bx, i / 60), y = LR.lerp(ay, by, i / 60); for (var w = 0; w < WALLS.length; w++) { var r = WALLS[w]; if (x >= r[0] && x <= r[0] + r[2] && y >= r[1] && y <= r[1] + r[3]) return true; } }
      return false;
    }
    function seer(e) {
      for (var i = 0; i < ALLY.length; i++) {
        var a = ALLY[i], d = Math.atan2(e.y - a.y, e.x - a.x) / RAD - a.dir; d = ((d + 540) % 360) - 180;
        if (Math.abs(d) <= 55 && !blocked(a.x, a.y, e.x, e.y)) return a.id;
      }
      return null;
    }
    function update() {
      EN.forEach(function (e) { var by = seer(e); e.vis = by; if (by) e.seen = { x: e.x, y: e.y, t: s.now, by: by }; else if (e.seen && s.now - e.seen.t >= MEM) e.seen = null; });
      var rows = EN.filter(function (e) { return e.seen; }).map(function (e) { return '{"id":"' + e.id + '","x":' + Math.round(e.seen.x) + ',"z":' + Math.round(e.seen.y) + ',"seenAgo":' + F(s.now - e.seen.t, 1) + ',"by":"' + e.seen.by + '"}'; });
      wire.textContent = '"enemies":[' + (rows.length ? '\n' + rows.join(',\n') + '\n' : '') + ']';
      ro.set('n', rows.length + ' of ' + EN.length);
      var out = EN.filter(function (e) { return !e.seen; }).map(function (e) { return e.id; });
      ro.set('h', out.length ? out.join(', ') + ' (not seen in the last 20 s)' : 'nobody');
    }
    update();
    var V = ctx.canvas({ ratio: 0.7, min: 250, max: 400, drag: true, label: 'Top view of two squad bots with view cones, two walls and three enemies that can be dragged' }, function (g, W, H) {
      sc = Math.min(W / MW, H / MH); ox = (W - MW * sc) / 2;
      function X(x) { return ox + x * sc; } function Y(y) { return (MH - y) * sc; }
      g.fillStyle = LR.c('bg'); g.fillRect(X(0), Y(MH), MW * sc, MH * sc);
      g.save(); g.beginPath(); g.rect(X(0), Y(MH), MW * sc, MH * sc); g.clip();
      ALLY.forEach(function (a) { g.beginPath(); g.moveTo(X(a.x), Y(a.y)); g.arc(X(a.x), Y(a.y), 60 * sc, -(a.dir + 55) * RAD, -(a.dir - 55) * RAD); g.closePath(); g.fillStyle = LR.alpha(LR.c('s1'), 0.11); g.fill(); });
      g.restore();
      g.fillStyle = LR.c('muted'); WALLS.forEach(function (w) { g.fillRect(X(w[0]), Y(w[1] + w[3]), w[2] * sc, w[3] * sc); });
      ALLY.forEach(function (a) { g.beginPath(); g.arc(X(a.x), Y(a.y), 8, 0, 6.283); g.fillStyle = LR.c('s1'); g.fill(); LR.txt(g, a.id, X(a.x), Y(a.y) + 21, { size: 11.5, w: 600, align: 'center', c: LR.c('ink') }); });
      EN.forEach(function (e) {
        if (e.seen && !e.vis) {
          var gx = X(e.seen.x), gy = Y(e.seen.y);
          g.setLineDash([3, 3]); g.strokeStyle = LR.c('s2'); g.lineWidth = 1.5; g.beginPath(); g.arc(gx, gy, 9, 0, 6.283); g.stroke();
          g.beginPath(); g.moveTo(gx, gy); g.lineTo(X(e.x), Y(e.y)); g.strokeStyle = LR.c('grid'); g.stroke(); g.setLineDash([]);
          LR.txt(g, e.id + ' was here ' + F(s.now - e.seen.t, 0) + ' s ago', gx, gy - 14, { size: 11, align: 'center', c: LR.c('ink') });
        }
        g.beginPath(); g.arc(X(e.x), Y(e.y), 9, 0, 6.283);
        if (e.vis) { g.fillStyle = LR.c('s2'); g.fill(); } else { g.fillStyle = LR.c('panel'); g.fill(); g.lineWidth = 2; g.strokeStyle = LR.c('s2'); g.stroke(); }
        g.lineWidth = 2; g.strokeStyle = LR.c(s.drag === e ? 'ink' : e.vis ? 'panel' : 's2'); g.stroke();
        LR.txt(g, e.id + (e.vis ? ', seen by ' + e.vis : ', unseen'), X(e.x), Y(e.y) + 22, { size: 11, align: 'center', c: LR.c('ink') });
      });
    });
    ctx.stage.appendChild(wire);
    function move(p) { if (!s.drag) return; s.drag.x = LR.clamp((p.x - ox) / sc, 1, MW - 1); s.drag.y = LR.clamp(MH - p.y / sc, 1, MH - 1); update(); V.redraw(); }
    V.pointer({
      down: function (p) { var best = null, bd = 26; EN.forEach(function (e) { var d = Math.sqrt(Math.pow(ox + e.x * sc - p.x, 2) + Math.pow((MH - e.y) * sc - p.y, 2)); if (d < bd) { bd = d; best = e; } }); s.drag = best; move(p); },
      move: function (p, e, down) { if (down) move(p); }, up: function () { s.drag = null; V.redraw(); }
    });
    ctx.loop(function (dt) { s.now += dt * s.speed; update(); V.redraw(); });
    ctx.seg({ label: 'Clock', options: [[1, 'Real time'], [5, '5 times faster']], value: 1, on: function (v) { s.speed = v; } });
    ctx.button('Hide E1 behind the wall', function () { EN[0].x = 24; EN[0].y = 22; update(); V.redraw(); });
    ctx.button('Walk E2 into view', function () { EN[1].x = 12; EN[1].y = 9; update(); V.redraw(); });
    ctx.button('Reset', function () { EN.forEach(function (e, i) { e.x = START[i][0]; e.y = START[i][1]; e.seen = null; }); s.now = 0; update(); V.redraw(); });
  });

  /* ---------- L4: order checker ---------- */
  LR.ride('llm-order', function (ctx) {
    var s = { bot: 'A1', verb: 'flank', place: 'on', target: 'none' }, found = {}, TOTAL = 9, DUR = 12.8;
    var PLACE = { none: null, near: [9, -12], on: [12, -30], off: [400, 9] };
    var wire = h('div', { class: 'wire' }), verdict = h('div', { class: 'detail', 'aria-live': 'polite' });
    var ro = ctx.readouts([{ k: 'v', label: 'Verdict', hot: true }, { k: 'f', label: 'Kinds of rejection found' }]);
    function check() {
      if (!s.bot || s.verb === 'none') return [false, 'incomplete'];
      if (s.bot === 'A3') return [false, 'unknown bot'];
      if (s.bot === 'A4') return [false, 'not managed by this LLM'];
      var p = PLACE[s.place], onMap = s.place === 'on' || s.place === 'near', known = s.target === 'E1', xy = p ? '(' + p[0] + ', ' + p[1] + ')' : '';
      switch (s.verb) {
        case 'hold': return [true, 'Hold Position', s.place === 'near' ? 'at ' + xy + ', which is 7.8 m away' : 'at its own position' + (s.place === 'on' ? ', since the given place is more than 15 m away' : '')];
        case 'move': if (!p) return [false, 'move without x,z']; if (!onMap) return [false, 'x,z off the map']; return [true, 'Move To', xy];
        case 'attack': if (known) return [true, 'Move To', 'the place where the team last saw E1, at (22, -10). The position of E1 itself is not used']; if (onMap) return [true, 'Move To', xy]; return [false, 'attack without a known enemy'];
        case 'flank': if (onMap) return [true, 'Flank', xy + ', then fight']; if (known) return [true, 'Flank', 'a point 11 m to the side of E1 and 4 m short of it, then fight']; return [false, 'flank without x,z or target'];
        case 'retreat': return [true, 'Retreat', onMap ? 'to ' + xy : 'to cover that the bot picks'];
        case 'regroup': if (s.target !== 'A2') return [false, 'regroup without an ally']; return [true, 'Move To', 'a spot within 2.2 m of A2, for at most 8 s'];
        case 'free': return [true, 'Free Roam', 'the order is cleared and the bot decides'];
        default: return [false, 'unknown order ' + s.verb];
      }
    }
    function show() {
      var o = [], p = PLACE[s.place];
      if (s.bot) o.push('"bot":"' + s.bot + '"'); if (s.verb !== 'none') o.push('"order":"' + s.verb + '"');
      if (p) o.push('"x":' + p[0] + ',"z":' + p[1]); if (s.target !== 'none') o.push('"target":"' + s.target + '"');
      wire.textContent = '{"plan":"...","orders":[{' + o.join(',') + '}]}';
      var r = check(); LR.clear(verdict);
      if (r[0]) { verdict.appendChild(h('h5', { text: 'Issued: ' + r[1] })); verdict.appendChild(h('p', { text: 'A1 gets the goal ' + r[1] + ': ' + r[2] + '.' + (r[1] === 'Free Roam' ? '' : ' The order holds for ' + (s.verb === 'regroup' ? '8.0' : F(DUR, 1)) + ' s unless a new one replaces it.') })); ro.set('v', 'Issued'); }
      else { found[r[1].indexOf('unknown order') === 0 ? 'unknown order' : r[1]] = 1; verdict.appendChild(h('h5', { text: 'Rejected' })); verdict.appendChild(h('p', { text: 'Reason in the log: "' + r[1] + '". The bot keeps what it had.' })); ro.set('v', 'Rejected'); }
      ro.set('f', Object.keys(found).length + ' of ' + TOTAL);
    }
    ctx.stage.appendChild(h('div', { class: 'two' }, h('div', { class: 'stack' }, h('b', { text: 'The answer of the model' }), wire), verdict));
    ctx.seg({ label: 'Bot', options: [['A1', 'A1, own bot'], ['A3', 'A3, dead'], ['A4', 'A4, the player'], ['', 'left out']], value: s.bot, on: function (v) { s.bot = v; show(); } });
    ctx.seg({ label: 'Verb', options: [['hold', 'hold'], ['move', 'move'], ['attack', 'attack'], ['flank', 'flank'], ['retreat', 'retreat'], ['regroup', 'regroup'], ['free', 'free'], ['dance', 'dance'], ['none', 'left out']], value: s.verb, on: function (v) { s.verb = v; show(); } });
    ctx.seg({ label: 'Place', options: [['none', 'none'], ['near', '(9, -12) near'], ['on', '(12, -30) far'], ['off', '(400, 9) off the map']], value: s.place, on: function (v) { s.place = v; show(); } });
    ctx.seg({ label: 'Target', options: [['none', 'none'], ['E1', 'E1, in sight'], ['E3', 'E3, never seen'], ['A2', 'A2, teammate']], value: s.target, on: function (v) { s.target = v; show(); } });
    show();
  });

  /* ---------- L5: rate limit (toy) ---------- */
  LR.ride('llm-rate', function (ctx) {
    var T = 180, GAP = 2.5;
    var s = { n: 4, I: 8, cost: 538, limit: 8000 };
    var ro = ctx.readouts([{ k: 'want', label: 'Tokens wanted per minute' }, { k: 'ok', label: 'Calls answered', hot: true }, { k: 'no', label: 'Refused (HTTP 429)' }, { k: 'gap', label: 'Mean time between two answers for one bot' }]);
    function sim() {
      var due = [], okT = [], calls = [], use = [], last = -99, i, t;
      for (i = 0; i < s.n; i++) due.push(i * s.I / s.n);
      for (t = 0; t <= T; t = Math.round((t + 0.1) * 10) / 10) {
        while (okT.length && okT[0] <= t - 60) okT.shift();
        for (i = 0; i < s.n; i++) {
          if (t >= due[i] && t - last >= GAP) {
            var ok = (okT.length + 1) * s.cost <= s.limit; last = t; due[i] = t + s.I;
            if (ok) okT.push(t); calls.push({ t: t, c: i, ok: ok });
          }
        }
        use.push([t, okT.length * s.cost]);
      }
      return { calls: calls, use: use };
    }
    var V = ctx.svg({ ratio: 0.5, min: 260, max: 330, label: 'Tokens used in the last 60 seconds against the limit, and every call as answered or refused' }, function (svg, W, H) {
      var r = sim(), top = Math.max(s.limit, s.cost) * 1.18, strip = 12 + s.n * 7;
      var A = LR.axes(svg, W, H, { m: [12, 14, 46 + strip, 66], x: { d: [0, T], ticks: [0, 30, 60, 90, 120, 150, 180], grid: true }, y: { d: [0, top], ticks: [0, s.limit / 2, s.limit], fmt: function (v) { return F(v, 0); }, label: 'Tokens in the last 60 s' } });
      LR.label(svg, (A.x0 + A.x1) / 2, H - 4, 'Time (s)', '', 'middle');
      svg.appendChild(h('path', { d: LR.path(r.use.map(function (p) { return [A.X(p[0]), A.Y(p[1])]; })), class: 'ln st-s1' }));
      LR.refline(svg, A, s.limit, 'limit ' + F(s.limit, 0) + ' tokens per minute');
      var y0 = A.y0 + 30;
      r.calls.forEach(function (c) { var x = A.X(c.t), y = y0 + c.c * 7; if (c.ok) svg.appendChild(h('circle', { cx: x, cy: y, r: 2.6, class: 'f-good' })); else cross(svg, x, y, 2.6); });
      LR.label(svg, A.x0 - 6, y0 + 4, 'calls', '', 'end');
      var st = r.calls.filter(function (c) { return c.t >= 60; }), ok = st.filter(function (c) { return c.ok; }).length;
      ro.set('want', F(60 / Math.max(s.I, GAP * s.n) * s.n * s.cost, 0)); ro.set('ok', st.length ? F(100 * ok / st.length, 0) + ' % of ' + st.length : 'none');
      ro.set('no', st.length ? F(100 * (st.length - ok) / st.length, 0) + ' %' : 'none'); ro.set('gap', ok ? F(120 * s.n / ok, 1) + ' s' : 'no answer');
    });
    ctx.legend([{ c: 's1', label: 'Tokens used in the last 60 s', kind: 'ln' }, { c: 'good', label: 'Call answered' }, { c: 'bad', label: 'Call refused' }]);
    var cost = null;
    ctx.slider({ label: 'Commanders that share the key', min: 1, max: 8, step: 1, value: s.n, on: function (v) { s.n = v; V.redraw(); } });
    ctx.seg({ label: 'Interval', options: [[5, '5 s'], [8, '8 s'], [12, '12 s'], [18, '18 s']], value: s.I, on: function (v) { s.I = v; V.redraw(); } });
    cost = ctx.slider({ label: 'Tokens per call', min: 300, max: 1600, step: 2, value: s.cost, on: function (v) { s.cost = v; V.redraw(); } });
    ctx.slider({ label: 'Limit of the service', min: 4000, max: 30000, step: 1000, value: s.limit, unit: 'tokens per minute', on: function (v) { s.limit = v; V.redraw(); } });
    ctx.button('Commander, 538 tokens', function () { cost.set(538); }); ctx.button('Tactical Micro, 696 tokens', function () { cost.set(696); }); ctx.button('Avatar Pilot, 794 tokens', function () { cost.set(794); });
    ctx.say('The numbers below the chart describe the second and third minute, after the window has filled.');
  });

  /* ---------- L6: results ---------- */
  LR.ride('llm-results', function (ctx) {
    var G = ['Player', 'Standard bot', 'LLM Commander', 'LLM Tactical Micro', 'LLM Avatar Pilot', 'Dumb bot'];
    var A = {
      rating: ['Rating by the player (0 to 100)', [null, 68, 61, 68, 65, 0], 0, ''],
      kd: ['Kills per death', [1.57, 0.97, 0.81, 0.73, 0.72, 1.10], 2, ''],
      acc: ['Shots that hit (%)', [17.8, 24.8, 19.7, 21.0, 20.0, 41.3], 1, ' %'],
      crouch: ['Time crouched (%)', [0.9, 1.7, 0.6, 28.2, 40.6, 0.0], 1, ' %'],
      idle: ['Time standing still (%)', [21.0, 11.4, 37.3, 29.7, 22.6, 5.1], 1, ' %'],
      still: ['Time with the mouse at rest (%)', [35.2, 2.8, 2.9, 2.7, 2.6, 0.3], 1, ' %'],
      burst: ['Mean shots per burst', [13.8, 4.9, 5.0, 5.0, 5.7, 5.3], 1, ''],
      speed: ['Mean speed (m/s)', [2.41, 2.55, 1.59, 1.65, 1.97, 2.95], 2, ' m/s'],
      ok: ['Calls answered (%)', [null, null, 80.0, 69.7, 71.2, null], 1, ' %'],
      rtt: ['Mean round trip (s)', [null, null, 0.33, 0.40, 0.45, null], 2, ' s'],
      tok: ['Tokens used', [null, null, 25825, 31999, 37301, null], 0, ''],
      rej: ['Orders rejected (of those issued and rejected)', [null, null, 8, 12, 4, null], 0, '']
    };
    var MM = [['M1', 'Commander', 'mixed levels', 22, 20, 4, 9, 10, 2, 4422, 905], ['M2', 'Commander', 'Regular against Recruit', 20, 11, 7, 9, 16, 4, 7993, 967], ['M3', 'Commander', 'Regular against Regular', 16, 14, 4, 9, 13, 0, 4454, 945],
      ['M4', 'Commander', 'Regular against Hardened', 18, 16, 6, 9, 15, 0, 6711, 823], ['M5', 'Commander', 'Regular against Veteran', 15, 18, 4, 9, 12, 1, 4101, 830], ['M6', 'Commander', 'mixed levels, capture the flag', 35, 26, 4, 9, 10, 0, 4666, 928],
      ['M7', 'Tactical Micro', 'Regular against Regular', 14, 21, 2, 20, 5, 0, 1746, 710], ['M8', 'Avatar Pilot', 'Regular against Regular', 19, 18, 1, 18, 1, 0, 1347, 940]];
    var B = {
      kills: ['Kills of the LLM team and of the rule team', null, 0, ''],
      ok: ['Calls answered (%)', MM.map(function (m) { return 100 * m[5] / m[6]; }), 0, ' %'],
      orders: ['Orders issued', MM.map(function (m) { return m[7]; }), 0, ''],
      tok: ['Tokens used', MM.map(function (m) { return m[9]; }), 0, ''],
      rtt: ['Mean round trip (ms)', MM.map(function (m) { return m[10]; }), 0, ' ms']
    };
    var s = { set: 'a', ma: 'crouch', mb: 'kills' }, selA = null, selB = null, leg = null;
    function rows() {
      if (s.set === 'a') { var d = A[s.ma]; return G.map(function (n, i) { return { label: n, vals: [d[1][i]], txt: d[1][i] == null ? (i === 0 && s.ma === 'rating' ? 'the rater' : 'no calls') : F(d[1][i], d[2]) + d[3] }; }); }
      var b = B[s.mb];
      return MM.map(function (m, i) { return { label: m[0] + ', ' + m[1] + ', ' + m[2], vals: s.mb === 'kills' ? [m[3], m[4]] : [b[1][i]], txt: s.mb === 'kills' ? m[3] + ' against ' + m[4] : s.mb === 'ok' ? m[5] + ' of ' + m[6] + ' (' + F(b[1][i], 0) + ' %)' : F(b[1][i], b[2]) + b[3] }; });
    }
    var V = ctx.svg({ ratio: 0.7, min: 300, max: 400, label: 'Bar chart of the chosen measure for each kind of opponent or each match' }, function (svg, W, H) {
      var R = rows(), max = 0, two = s.set === 'b' && s.mb === 'kills', x0 = 10, x1 = W - 96, rh = (H - 30) / R.length, bh = two ? Math.min(7, (rh - 18) / 2) : Math.min(11, rh - 19);
      R.forEach(function (r) { r.vals.forEach(function (v) { if (v != null && v > max) max = v; }); }); max = max || 1;
      if ((s.set === 'a' && s.ma === 'ok') || (s.set === 'b' && s.mb === 'ok')) max = 100;
      function X(v) { return x0 + (x1 - x0) * v / max; }
      R.forEach(function (r, i) {
        var y = 6 + i * rh;
        LR.label(svg, x0, y + 11, r.label, 't-ink');
        r.vals.forEach(function (v, j) { if (v != null) svg.appendChild(h('rect', { x: x0, y: y + 16 + j * (bh + 2), width: Math.max(2, X(v) - x0), height: bh, rx: 3, class: j ? 'f-s2' : 'f-s1' })); });
        var end = Math.max.apply(null, r.vals.map(function (v) { return v == null ? 0 : v; }));
        LR.label(svg, X(end) + 6, y + 16 + (two ? bh + 5 : bh - 1), r.txt, r.vals[0] == null ? '' : 't-b');
        LR.hit(svg, 0, y, W, rh, function () { return [r.label, (s.set === 'a' ? A[s.ma][0] : B[s.mb][0]) + ': ' + r.txt]; }, null, r.label + ': ' + r.txt);
      });
      if (s.set === 'a' && A[s.ma][1][0] != null) { var px = X(A[s.ma][1][0]); LR.vline(svg, px, 20, H - 26, 'st-ref'); LR.label(svg, px, H - 10, 'the player', 't-ink', px > W - 120 ? 'end' : 'middle'); }
      svg.appendChild(h('line', { x1: x0, x2: x0, y1: 6, y2: H - 26, class: 'st-axis' }));
    });
    leg = ctx.legend([{ c: 's1', label: 'LLM team (Alpha)' }, { c: 's2', label: 'Rule team (Bravo)' }]);
    function sync() { selA.el.style.display = s.set === 'a' ? '' : 'none'; selB.el.style.display = s.set === 'b' ? '' : 'none'; leg.style.display = s.set === 'b' && s.mb === 'kills' ? '' : 'none'; V.redraw(); }
    ctx.seg({ label: 'Study', options: [['a', 'Session 2_bqnq (11-29)'], ['b', 'Series M1 to M8 (11-23)']], value: s.set, on: function (v) { s.set = v; sync(); } });
    selA = ctx.select({ label: 'Measure', options: Object.keys(A).map(function (k) { return [k, A[k][0]]; }), value: s.ma, on: function (v) { s.ma = v; sync(); } });
    selB = ctx.select({ label: 'Measure of the series', options: Object.keys(B).map(function (k) { return [k, B[k][0]]; }), value: s.mb, on: function (v) { s.mb = v; sync(); } });
    ctx.table([{ label: 'Row' }, { label: 'Value', r: true }], function () { return rows().map(function (r) { return [r.label, r.txt]; }); });
    sync();
  });
})();
