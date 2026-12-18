/* Multiplayer zone. Rules and defaults are those of NetSettings.cs, AdaptiveDelay.cs (TimeWarpRules), NetClock.cs and
   NetGame.Server.cs (UpdateDelays); see Docs/AI_Collaboration/specs/B320.md. */
(function () {
  'use strict';
  var LR = window.LR;
  function F(v, d) { return LR.fmt(v, d == null ? 0 : d); }
  function rng(seed) { var a = seed >>> 0; return function () { a = (a + 0x6D2B79F5) >>> 0; var t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
  function font(g, px) { g.font = px + 'px ' + (window.getComputedStyle(document.body).fontFamily || 'sans-serif'); }

  /* ---------- N1: how another player is drawn ---------- */
  LR.ride('net-remote', function (ctx) {
    var LANE = 10, LAT = 0.04, LIMIT = 0.25, R = rng(20261218);
    var s = { mode: 'interp', hz: 20, loss: 0, mult: 2, t: 0, nextSnap: 0, snaps: [], errSum: 0, errN: 0, drawn: 0.5, age: 0, starved: false };
    function truth(t) { return 0.5 + 0.34 * Math.sin(t * 1.25) + 0.08 * Math.sin(t * 3.1 + 1); }
    function speed(t) { return 0.34 * 1.25 * Math.cos(t * 1.25) + 0.08 * 3.1 * Math.cos(t * 3.1 + 1); }
    function reset() { s.snaps = []; s.errSum = 0; s.errN = 0; }
    var ro = ctx.readouts([{ k: 'age', label: 'Age of the picture' }, { k: 'err', label: 'Mean error', hot: true }, { k: 'st', label: 'State' }]);
    ctx.legend([{ c: 's2', label: 'True position on the server', kind: 'ring' }, { c: 's1', label: 'Position the client draws' }, { c: 'muted', label: 'Snapshots that arrived' }]);
    var V = ctx.canvas({ ratio: 0.26, min: 130, max: 190, label: 'A lane with the true position of a running target and the position a client draws from snapshots' }, function (g, W, H) {
      g.fillStyle = LR.c('bg'); g.fillRect(0, 0, W, H);
      var y = H * 0.55, x0 = 24, x1 = W - 24, X = function (u) { return x0 + (x1 - x0) * u; };
      g.strokeStyle = LR.c('grid'); g.lineWidth = 1;
      for (var m = 0; m <= LANE; m++) { g.beginPath(); g.moveTo(X(m / LANE), y - 34); g.lineTo(X(m / LANE), y + 34); g.stroke(); }
      g.strokeStyle = LR.c('axis'); g.beginPath(); g.moveTo(x0, y + 34); g.lineTo(x1, y + 34); g.stroke();
      for (var i = 0; i < s.snaps.length; i++) {
        var a = 1 - (s.t - s.snaps[i].at) / 1.2; if (a <= 0) continue;
        g.globalAlpha = Math.min(1, a); g.fillStyle = LR.c('muted'); g.fillRect(X(s.snaps[i].x) - 1.5, y + 22, 3, 10);
      }
      g.globalAlpha = 1;
      g.beginPath(); g.arc(X(truth(s.t)), y, 13, 0, 6.283); g.lineWidth = 3; g.strokeStyle = LR.c('s2'); g.stroke();
      g.beginPath(); g.arc(X(s.drawn), y, 8, 0, 6.283); g.fillStyle = LR.c('s1'); g.fill();
    });
    function place() {
      var arrived = s.snaps, n = arrived.length, now = s.t;
      s.starved = false;
      if (!n) { s.drawn = truth(now); s.age = 0; return; }
      var last = arrived[n - 1];
      if (s.mode === 'latest') { s.drawn = last.x; s.age = now - last.t; return; }
      if (s.mode === 'extrap') {
        var ahead = Math.min(LIMIT, now - last.t);
        s.drawn = last.x + last.v * ahead; s.age = now - last.t - ahead; return;
      }
      var tr = now - LAT - s.mult / s.hz;
      for (var i = n - 1; i > 0; i--) {
        if (arrived[i - 1].t <= tr && arrived[i].t >= tr) {
          var u = (tr - arrived[i - 1].t) / Math.max(1e-6, arrived[i].t - arrived[i - 1].t);
          s.drawn = arrived[i - 1].x + (arrived[i].x - arrived[i - 1].x) * u; s.age = now - tr; return;
        }
      }
      /* no newer state: carry on along the last velocity, up to the limit */
      var over = Math.min(LIMIT, Math.max(0, tr - last.t));
      s.drawn = last.x + last.v * over; s.age = now - last.t - over; s.starved = tr > last.t;
    }
    ctx.loop(function (dt) {
      s.t += dt;
      while (s.t >= s.nextSnap) {
        var ts = s.nextSnap; s.nextSnap += 1 / s.hz;
        if (R() * 100 >= s.loss) s.snaps.push({ t: ts, at: ts + LAT, x: truth(ts), v: speed(ts), ok: false });
      }
      /* a snapshot counts only once it has arrived */
      var have = [];
      for (var i = 0; i < s.snaps.length; i++) if (s.snaps[i].at <= s.t && s.t - s.snaps[i].t < 3) have.push(s.snaps[i]);
      var all = s.snaps; s.snaps = have; place(); s.snaps = all.filter(function (p) { return s.t - p.t < 3; });
      var e = Math.abs(s.drawn - truth(s.t)) * LANE; s.errSum += e; s.errN++;
      if (s.errN > 600) { s.errSum *= 0.5; s.errN = Math.round(s.errN * 0.5); }
      ro.set('age', F(s.age * 1000) + ' ms'); ro.set('err', F(s.errSum / s.errN, 2) + ' m');
      ro.set('st', s.mode === 'interp' ? (s.starved ? 'No newer state: extrapolating' : 'Between two states') : s.mode === 'extrap' ? 'Guessing the present' : 'Newest state, no smoothing');
      V.redraw();
    });
    ctx.seg({ label: 'Method', value: 'interp', options: [['interp', 'Interpolation'], ['extrap', 'Extrapolation'], ['latest', 'Latest state']], on: function (v) { s.mode = v; reset(); } });
    ctx.slider({ label: 'Snapshots per second', min: 5, max: 60, step: 5, value: 20, on: function (v) { s.hz = v; s.nextSnap = s.t; reset(); ctx.touch(); } });
    ctx.slider({ label: 'Interpolation delay', min: 1, max: 4, step: 0.5, value: 2, fmt: function (v) { return F(v, 1) + ' intervals'; }, on: function (v) { s.mult = v; reset(); ctx.touch(); } });
    ctx.slider({ label: 'Packet loss', min: 0, max: 50, step: 5, value: 0, unit: '%', on: function (v) { s.loss = v; reset(); ctx.touch(); } });
    ctx.say('Interpolation is smooth but old. Extrapolation is current but overshoots at each turn. Latest state jumps from snapshot to snapshot.');
  });

  /* ---------- N2: one shot through time warp ---------- */
  LR.ride('net-warp', function (ctx) {
    var HALF = 0.25;
    var s = { on: true, rtt: 100, interp: 33, speed: 5, cap: 250, share: 1, minPing: 0, over: 'clamp' };
    function rule() {
      var asked = s.rtt + s.interp, rewind = 0, reason;
      if (!s.on) reason = 'Off';
      else if (s.rtt < s.minPing) reason = 'Ping too low';
      else {
        var want = asked * s.share;
        if (want > s.cap) { reason = 'Over the cap'; rewind = s.over === 'clamp' ? s.cap : 0; }
        else { reason = want > 0 ? 'Applied' : 'Not needed'; rewind = want; }
      }
      var moved = s.speed * asked / 1000, off = s.speed * (asked - rewind) / 1000;
      return { asked: asked, rewind: rewind, reason: reason, moved: moved, off: off, hit: off <= HALF + 1e-9 };
    }
    var ro = ctx.readouts([{ k: 'age', label: 'Age of the picture' }, { k: 'rw', label: 'Rewind applied' }, { k: 'rule', label: 'Rule' }, { k: 'off', label: 'Target tested at' }, { k: 'res', label: 'Result', hot: true }]);
    ctx.legend([{ c: 's1', label: 'Where the shooter saw the target (the aim)' }, { c: 's3', label: 'Where the server tests the shot' }, { c: 's2', label: 'Where the target is now', kind: 'ring' }]);
    var V = ctx.canvas({ ratio: 0.3, min: 150, max: 220, label: 'Top view of a shot: the target as seen by the shooter, as tested by the server, and as it is now' }, function (g, W, H) {
      var r = rule();
      g.fillStyle = LR.c('bg'); g.fillRect(0, 0, W, H);
      var span = Math.max(1.6, r.moved + 0.6), x0 = 40, sc = (W - 80) / span, y = H * 0.42, bw = HALF * 2 * sc, X = function (m) { return x0 + bw / 2 + m * sc; };
      g.strokeStyle = LR.c('grid'); g.lineWidth = 1;
      for (var m = 0; m <= span; m += 0.5) { g.beginPath(); g.moveTo(X(m), 12); g.lineTo(X(m), H - 26); g.stroke(); }
      font(g, 11); g.fillStyle = LR.c('muted'); g.textAlign = 'center';
      for (var k = 0; k <= span; k += 0.5) g.fillText(F(k, 1) + ' m', X(k), H - 10);
      /* the shot */
      g.strokeStyle = LR.c('ink'); g.setLineDash([5, 4]); g.beginPath(); g.moveTo(X(0), H - 28); g.lineTo(X(0), 14); g.stroke(); g.setLineDash([]);
      function box(m, col, fill, yy) {
        if (fill) { g.globalAlpha = 0.85; g.fillStyle = LR.c(col); g.fillRect(X(m) - bw / 2, yy - 13, bw, 26); g.globalAlpha = 1; }
        else { g.lineWidth = 2.5; g.strokeStyle = LR.c(col); g.strokeRect(X(m) - bw / 2, yy - 13, bw, 26); }
      }
      box(0, 's1', true, y - 30); box(r.off, 's3', true, y + 4); box(r.moved, 's2', false, y + 38);
    });
    function paint() {
      var r = rule();
      ro.set('age', F(r.asked) + ' ms'); ro.set('rw', F(r.rewind) + ' ms'); ro.set('rule', r.reason);
      ro.set('off', F(r.off, 2) + ' m from the aim'); ro.set('res', r.hit ? 'HIT' : 'MISS');
      ctx.say(r.hit
        ? 'The server tests the target ' + F(r.off, 2) + ' m from the aim, inside its half width of 0.25 m. The target has moved ' + F(r.moved, 2) + ' m since the picture and is hit where it stood ' + F(r.rewind) + ' ms ago.'
        : 'The server tests the target ' + F(r.off, 2) + ' m from the aim, outside its half width of 0.25 m. The shooter would have to lead the target to hit.');
      V.redraw();
    }
    function sl(label, key, min, max, step, unit, dec) { ctx.slider({ label: label, min: min, max: max, step: step, value: s[key], unit: unit, dec: dec || 0, on: function (v) { s[key] = v; ctx.touch(); paint(); } }); }
    ctx.seg({ label: 'Time warp', value: 'on', options: [['on', 'On'], ['off', 'Off']], on: function (v) { s.on = v === 'on'; paint(); } });
    sl('Round trip of the shooter', 'rtt', 0, 400, 10, 'ms');
    sl('Interpolation delay', 'interp', 0, 150, 1, 'ms');
    sl('Speed of the target', 'speed', 0, 7, 0.5, 'm/s', 1);
    sl('Largest rewind', 'cap', 0, 500, 10, 'ms');
    sl('Share for the shooter', 'share', 0, 1, 0.25, '', 2);
    sl('Only above this ping', 'minPing', 0, 200, 10, 'ms');
    ctx.seg({ label: 'Above the largest rewind', value: 'clamp', options: [['clamp', 'Clamp'], ['none', 'No rewind']], on: function (v) { s.over = v; paint(); } });
    paint();
  });

  /* ---------- N3: who waits, and how long ---------- */
  LR.ride('net-delay', function (ctx) {
    var NAMES = ['Player A', 'Player B', 'Player C'];
    var s = { lag: [20, 80, 150], mode: 'high', value: 100, cap: 200, sight: true };
    function delays() {
      var max = Math.max.apply(null, s.lag);
      return s.lag.map(function (l) {
        var d = 0;
        if (s.mode === 'fixed') d = s.value;
        else if (s.mode === 'high') d = max - l;
        else if (s.mode === 'target') d = s.value - l;
        else if (s.mode === 'adaptive') d = s.sight ? max - l : 0;
        return LR.clamp(d, 0, s.cap);
      });
    }
    var ro = ctx.readouts([{ k: 'lo', label: 'Lowest total' }, { k: 'hi', label: 'Highest total' }, { k: 'sp', label: 'Spread between players', hot: true }]);
    ctx.legend([{ c: 's1', label: 'Lag of the connection' }, { c: 's3', label: 'Delay added by the server' }]);
    var V = ctx.canvas({ ratio: 0.3, min: 150, max: 210, label: 'Bars of the connection lag and the added delay of three players' }, function (g, W, H) {
      var d = delays(), top = 400, x0 = 78, sc = (W - x0 - 54) / top, rowH = (H - 34) / 3;
      g.fillStyle = LR.c('bg'); g.fillRect(0, 0, W, H);
      g.strokeStyle = LR.c('grid'); g.lineWidth = 1; font(g, 11); g.textAlign = 'center'; g.fillStyle = LR.c('muted');
      for (var m = 0; m <= top; m += 100) { g.beginPath(); g.moveTo(x0 + m * sc, 6); g.lineTo(x0 + m * sc, H - 24); g.stroke(); g.fillText(m + ' ms', x0 + m * sc, H - 8); }
      for (var i = 0; i < 3; i++) {
        var y = 8 + i * rowH, h = rowH - 10;
        g.fillStyle = LR.c('ink'); g.textAlign = 'left'; font(g, 12); g.fillText(NAMES[i], 6, y + h / 2 + 4);
        g.fillStyle = LR.c('s1'); g.fillRect(x0, y, s.lag[i] * sc, h);
        g.fillStyle = LR.c('s3'); g.fillRect(x0 + s.lag[i] * sc, y, d[i] * sc, h);
        g.fillStyle = LR.c('ink'); g.fillText(F(s.lag[i] + d[i]) + ' ms', x0 + (s.lag[i] + d[i]) * sc + 6, y + h / 2 + 4);
      }
    });
    function paint() {
      var d = delays(), tot = s.lag.map(function (l, i) { return l + d[i]; }), lo = Math.min.apply(null, tot), hi = Math.max.apply(null, tot);
      ro.set('lo', F(lo) + ' ms'); ro.set('hi', F(hi) + ' ms'); ro.set('sp', F(hi - lo) + ' ms');
      var txt = { off: 'No delay is added. The player with the least lag acts first.',
        fixed: 'Every player waits the same ' + F(LR.clamp(s.value, 0, s.cap)) + ' ms. The spread between players stays as it was.',
        high: 'Players with less lag wait until all match the highest lag, up to the limit of ' + F(s.cap) + ' ms.',
        target: 'Players below ' + F(s.value) + ' ms are raised to that lag. A player above the target is not changed.',
        adaptive: s.sight ? 'The players can interact, so those with less lag are raised over a ramp of 1000 ms.' : 'Nobody can interact, so the delay ramps back to 0 ms over 1000 ms and each player keeps the full responsiveness of the connection.' };
      ctx.say(txt[s.mode]); V.redraw();
    }
    ctx.seg({ label: 'Incoming delay', value: 'high', options: [['off', 'Off'], ['fixed', 'Fixed'], ['high', 'Equalize to highest'], ['target', 'Equalize to target'], ['adaptive', 'Adaptive']], on: function (v) { s.mode = v; paint(); } });
    NAMES.forEach(function (n, i) { ctx.slider({ label: 'Lag of ' + n.toLowerCase().replace('player ', 'player ').replace(/ (.)$/, function (m, c) { return ' ' + c.toUpperCase(); }), min: 0, max: 300, step: 5, value: s.lag[i], unit: 'ms', on: function (v) { s.lag[i] = v; ctx.touch(); paint(); } }); });
    ctx.slider({ label: 'Delay value or target', min: 0, max: 300, step: 10, value: 100, unit: 'ms', on: function (v) { s.value = v; ctx.touch(); paint(); } });
    ctx.slider({ label: 'Delay limit', min: 0, max: 300, step: 10, value: 200, unit: 'ms', on: function (v) { s.cap = v; ctx.touch(); paint(); } });
    ctx.toggle({ label: 'Players in sight of each other', value: true, on: function (v) { s.sight = v; paint(); } });
    paint();
  });
}());
