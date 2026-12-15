/* QA zone. Ledger rows come from Docs/AI_Collaboration/data (bugs.csv, qa_defects_by_method.csv, qa_pose_runs.csv) through
   Tools/build_hub.py; the lock rule is rule 2 of Docs/AI_Collaboration/PROTOCOL.md; the period rates are those of
   Docs/AI_Collaboration/figures/protocol_periods.md. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function rng(seed) { var a = seed >>> 0; return function () { a = (a + 0x6D2B79F5) >>> 0; var t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
  function led() { return (LR.data && LR.data.ledgers) || {}; }
  function bugs() { return (led().bugs && led().bugs.dots) || []; }
  var FINDER = { 'user': 'the developer, playing', 'claude-review': 'Claude, reviewing', 'claude-self': 'Claude, checking its own work', 'agent': 'an agent at work', 'gemini-review': 'Gemini, reviewing', 'copilot-review': 'Copilot, reviewing',
    'runtime-check': 'an automated runtime check', 'codex-review': 'Codex, reviewing', 'qa-bot': 'the QA bot', 'gemini-self': 'Gemini, checking its own work', 'push-check': 'the push gate' };

  /* ---------- Q1: who caught it ---------- */
  LR.ride('qa-sort', function (ctx) {
    var M = [['gate', 'Compile and push gate', 'Compile'], ['rev', 'Agent reading code', 'Agent reading'], ['run', 'Automated runtime check', 'Automated'], ['dev', 'Developer playing', 'Developer']];
    function key(m) { for (var i = 0; i < M.length; i++) if (m.indexOf(M[i][2]) === 0) return M[i][0]; return ''; }
    var all = bugs().filter(function (d) { return d[7]; }), R = rng(77), order = all.map(function (d, i) { return i; }), i, j, t;
    for (i = order.length - 1; i > 0; i--) { j = Math.floor(R() * (i + 1)); t = order[i]; order[i] = order[j]; order[j] = t; }
    var tot = { gate: 0, rev: 0, run: 0, dev: 0 }; all.forEach(function (d) { tot[key(d[7])]++; });
    var s = { k: 0, done: false, pick: '', right: 0, n: 0 };
    var card = h('div', { class: 'detail', 'aria-live': 'polite' }), ro = ctx.readouts([{ k: 'sc', label: 'Right so far', hot: true }, { k: 'left', label: 'Defects left' }]), btns = {};
    function cur() { return all[order[s.k % Math.max(1, order.length)]]; }
    function show() {
      var d = cur(); LR.clear(card);
      if (!d) { card.appendChild(h('p', { text: 'The ledger rows are not part of this build.' })); return; }
      card.appendChild(h('h5', { text: s.done ? d[0] + ', found ' + d[1] : 'Defect ' + (s.n + 1) }));
      card.appendChild(h('p', { text: d[6] }));
      if (s.done) {
        var k = key(d[7]), ok = k === s.pick;
        card.appendChild(h('p', { style: 'margin-top:8px' }, h('b', { text: ok ? 'Right. ' : 'No. ' }), 'It was found by ' + (FINDER[d[2]] || d[2]) + '. Method: ' + d[7].replace(/ \(.*/, '').toLowerCase() + '.' + (d[4] ? ' The task that caused it belonged to ' + d[4] + '.' : '') + (d[8] ? ' Here the check itself had measured the wrong thing.' : '')));
      }
      M.forEach(function (m) { var b = btns[m[0]]; if (!b) return; b.disabled = s.done; b.setAttribute('aria-pressed', s.done && key((d || [])[7] || '') === m[0] ? 'true' : 'false'); });
      ro.set('sc', s.right + ' of ' + s.n); ro.set('left', Math.max(0, all.length - s.n));
      if (V) V.redraw();
    }
    ctx.stage.appendChild(card);
    var V = ctx.svg({ ratio: 0.32, min: 150, max: 190, label: 'Bars: number of the first 55 defects found by each method' }, function (svg, W, H) {
      var max = Math.max(1, tot.dev, tot.rev, tot.run, tot.gate), x0 = 8, x1 = W - 50, rh = (H - 8) / 4, d = cur(), k = d && s.done ? key(d[7]) : '';
      M.forEach(function (m, r) {
        var y = 4 + r * rh, w = (x1 - x0) * tot[m[0]] / max;
        LR.label(svg, x0, y + 11, m[1], m[0] === k ? 't-ink t-b' : 't-ink');
        svg.appendChild(h('rect', { x: x0, y: y + 16, width: Math.max(2, w), height: Math.min(11, rh - 20), rx: 3, class: m[0] === k ? 'f-accent' : 'f-s1' }));
        LR.label(svg, x0 + w + 6, y + 26, String(tot[m[0]]), 't-b');
        LR.hit(svg, x0, y, x1 - x0 + 40, rh - 2, function () { return [m[1], tot[m[0]] + ' of ' + all.length + ' defects']; }, null, m[1] + ': ' + tot[m[0]] + ' defects');
      });
    });
    M.forEach(function (m) {
      btns[m[0]] = ctx.button(m[1], function () { if (s.done || !cur()) return; s.pick = m[0]; s.done = true; s.n++; if (key(cur()[7]) === m[0]) s.right++; show(); });
    });
    ctx.button('Next defect', function () { if (!s.done) { s.n++; } s.done = false; s.pick = ''; s.k++; show(); }, 'go');
    ctx.table([{ label: 'Method' }, { label: 'Defects', r: true }], function () { return M.map(function (m) { return [m[1], String(tot[m[0]])]; }); });
    show();
  });

  /* ---------- Q2: the editor lock ---------- */
  LR.ride('qa-lock', function (ctx) {
    var AG = ['Claude', 'Gemini'], T0 = 9 * 60, RUN = 10;
    var s = { rule: true, forget: false, t: 0, line: null, proc: [], runs: [], lost: 0, done: 0, log: [] };
    function hm(t) { var m = T0 + t; return ('0' + Math.floor(m / 60)).slice(-2) + ':' + ('0' + (m % 60)).slice(-2); }
    function reset() { s.t = 0; s.line = null; s.proc = []; s.runs = []; s.lost = 0; s.done = 0; s.log = ['09:00  The editor is free.']; }
    function say(x) { s.log.push(hm(s.t) + '  ' + x); if (s.log.length > 7) s.log.shift(); }
    function launch(who) { s.proc.push({ who: who, end: s.t + RUN }); s.runs.push({ who: who, a: s.t, b: s.t + RUN, ok: true }); }
    function start(who) {
      var other = s.proc.filter(function (p) { return p.who !== who; })[0], own = s.proc.filter(function (p) { return p.who === who; })[0];
      if (own) { say(who + ' is already running.'); return; }
      if (!s.rule) {
        if (other) { s.lost++; s.runs.push({ who: who, a: s.t, b: s.t + 1.5, ok: false }); say(who + ' starts Unity while the run of ' + other.who + ' is open. The launch fails with a licensing error.'); }
        else { launch(who); say(who + ' starts Unity. Nothing tells the other agent.'); }
        return;
      }
      if (s.line && s.line.who !== who) {
        if (other) { say(who + ' reads the line: claimed by ' + s.line.who + ' until ' + hm(s.line.eta) + ', and Unity.exe is running. ' + who + ' waits.'); return; }
        if (s.t > s.line.eta + 15) { say('[LOCK] The claim of ' + s.line.who + ' is more than 15 min past its end and no editor runs. ' + who + ' logs this and takes the lock.'); }
        else { say(who + ' reads the line: claimed by ' + s.line.who + ' until ' + hm(s.line.eta) + '. No editor runs, but the claim is not yet 15 min past its end. ' + who + ' waits.'); return; }
      }
      s.line = { who: who, at: s.t, eta: s.t + RUN }; launch(who);
      say(who + ' writes the claim, finds no Unity.exe in the process list, and starts the visible run.');
    }
    function advance() {
      s.t += 5;
      s.proc = s.proc.filter(function (p) {
        if (p.end > s.t) return true;
        s.done++;
        if (s.rule && s.line && s.line.who === p.who) { if (s.forget) say('The run of ' + p.who + ' ends. The line is not set to free.'); else { s.line = null; say('The run of ' + p.who + ' ends. ' + p.who + ' sets the line to free.'); } }
        else say('The run of ' + p.who + ' ends.');
        return false;
      });
      if (s.t >= 60) { say('One hour is over. Press Reset to start again.'); }
    }
    var wire = h('div', { class: 'wire' }), logEl = h('div', { class: 'wire', 'aria-live': 'polite', style: 'margin-top:8px' });
    var ro = ctx.readouts([{ k: 't', label: 'Clock' }, { k: 'd', label: 'Runs finished', hot: true }, { k: 'l', label: 'Launches lost' }]);
    function show() {
      wire.textContent = (s.rule ? 'UNITY: ' + (s.line ? s.line.who + ' ' + hm(s.line.at) + ' visible pose check (ETA ' + hm(s.line.eta) + ')' : 'free') : '(no lock line on the board)') +
        '\nprocess list: ' + (s.proc.length ? s.proc.map(function (p) { return 'Unity.exe (' + p.who + ')'; }).join(', ') : 'no Unity.exe');
      logEl.textContent = s.log.join('\n');
      ro.set('t', hm(s.t)); ro.set('d', String(s.done)); ro.set('l', String(s.lost));
      if (V) V.redraw();
    }
    reset();
    var V = ctx.svg({ ratio: 0.26, min: 120, max: 150, label: 'Timeline of one hour with the runs of the two agents' }, function (svg, W, H) {
      var A = LR.axes(svg, W, H, { m: [8, 12, 26, 62], x: { d: [0, 60], ticks: [0, 15, 30, 45, 60], fmt: hm, grid: true }, y: { d: [0, 2], ticks: [] } });
      AG.forEach(function (n, i) { LR.label(svg, 6, A.Y(1.5 - i) + 4, n, 't-ink'); });
      s.runs.forEach(function (r) {
        var i = AG.indexOf(r.who), y = A.Y(1.5 - i) - 8, x = A.X(Math.min(60, r.a)), w = Math.max(3, A.X(Math.min(60, r.b)) - x);
        svg.appendChild(h('rect', { x: x, y: y, width: w, height: 16, rx: 3, class: r.ok ? (i ? 'f-s2' : 'f-s1') : 'f-bad' }));
        LR.hit(svg, x - 3, y - 3, w + 6, 22, function () { return [r.who + ', ' + hm(r.a), r.ok ? 'run of ' + RUN + ' min' : 'launch failed: the editor was in use']; }, null, r.who + ' ' + hm(r.a));
      });
      LR.vline(svg, A.X(Math.min(60, s.t)), A.y1, A.y0, 'st-ink');
    });
    ctx.stage.appendChild(wire); ctx.stage.appendChild(logEl);
    ctx.stage.appendChild(ctx.legend([{ c: 's1', label: 'Run of Claude' }, { c: 's2', label: 'Run of Gemini' }, { c: 'bad', label: 'Failed launch' }]));
    ctx.seg({ label: 'Board', options: [[1, 'With the lock rule'], [0, 'Without it']], value: 1, on: function (v) { s.rule = !!v; reset(); show(); } });
    ctx.button('Claude starts a run', function () { start('Claude'); show(); });
    ctx.button('Gemini starts a run', function () { start('Gemini'); show(); });
    ctx.button('Advance 5 min', function () { if (s.t < 60) advance(); show(); }, 'go');
    ctx.toggle({ label: 'Runs end without freeing the line', on: function (v) { s.forget = v; } });
    ctx.button('Reset', function () { reset(); show(); });
    show();
  });

  /* ---------- Q3: ten centimetres ---------- */
  LR.ride('qa-killcam', function (ctx) {
    var s = { h: 10.4 }, EYE = 1.49, DR = 0.25, DF = 0.62;
    var ro = ctx.readouts([{ k: 'cam', label: 'Height of the camera', hot: true }, { k: 'r', label: 'Rear sight below the centre of the view' }, { k: 'f', label: 'Front sight below the centre' }, { k: 'v', label: 'What the replay shows' }]);
    var line = h('div', { class: 'wire' });
    function deg(d) { return Math.atan2(s.h / 100, d) * 180 / Math.PI; }
    function show() {
      ro.set('cam', F(EYE + s.h / 100, 2) + ' m'); ro.set('r', F(deg(DR), 1) + ' deg'); ro.set('f', F(deg(DF), 1) + ' deg');
      ro.set('v', s.h < 0.8 ? 'The sight picture of the player' : s.h < 4 ? 'The sight sits low in the frame' : 'A view over the gun, as in hip fire');
      line.textContent = 'KILLCAM-EYE driverCam.y=' + F(EYE + s.h / 100, 2) + ' eyeSocket.y=' + F(EYE, 2) + ' |d|=' + F(s.h / 100, 3) + ' m';
      if (V) V.redraw();
    }
    var V = ctx.canvas({ ratio: 0.5, min: 230, max: 320, label: 'Left: side view of head, camera and rifle. Right: the view through the replay camera.' }, function (g, W, H) {
      var ink = LR.c('ink'), mu = LR.c('muted'), ac = LR.c('accent'), half = Math.min(W * 0.5, W - 190), sc = half / 1.05, ex = 46, ey = H * 0.56;
      /* side view */
      g.strokeStyle = LR.c('line'); g.lineWidth = 1; g.strokeRect(0.5, 0.5, W - 1, H - 1); g.beginPath(); g.moveTo(half, 0); g.lineTo(half, H); g.stroke();
      g.fillStyle = LR.alpha(mu, 0.25); g.beginPath(); g.arc(ex - 16, ey + 2, 30, 0, 6.3); g.fill();
      g.fillStyle = mu; g.fillRect(ex + DR * sc - 30, ey + 10, (DF - DR) * sc + 60, 7); g.fillRect(ex + DR * sc - 30, ey + 17, 14, 22);
      g.fillStyle = ink; g.fillRect(ex + DR * sc - 2, ey - 4, 4, 14); g.fillRect(ex + DF * sc - 2, ey - 4, 4, 14);
      g.strokeStyle = LR.c('s1'); g.lineWidth = 1.5; g.setLineDash([]); g.beginPath(); g.moveTo(ex, ey); g.lineTo(half - 6, ey); g.stroke();
      g.fillStyle = LR.c('s1'); g.beginPath(); g.arc(ex, ey, 4, 0, 6.3); g.fill();
      var cy = ey - s.h / 100 * sc;
      g.strokeStyle = ac; g.setLineDash([5, 4]); g.beginPath(); g.moveTo(ex, cy); g.lineTo(half - 6, cy); g.stroke(); g.setLineDash([]);
      g.fillStyle = ac; g.fillRect(ex - 9, cy - 5, 14, 10); g.beginPath(); g.moveTo(ex + 5, cy); g.lineTo(ex + 12, cy - 5); g.lineTo(ex + 12, cy + 5); g.fill();
      LR.txt(g, 'eye socket', 8, ey + 52, { size: 11, c: mu }); LR.txt(g, 'replay camera', ex + 16, Math.max(30, cy - 9), { size: 11, c: ink });
      LR.txt(g, 'side view', 8, 15, { size: 11, c: mu });
      /* view through the camera */
      var vx = half + (W - half) / 2, vy = H / 2, pxDeg = (H * 0.5) / 30, yr = vy + deg(DR) * pxDeg, yf = vy + deg(DF) * pxDeg, rr = Math.min(52, (W - half) * 0.2);
      g.save(); g.beginPath(); g.rect(half + 1, 1, W - half - 2, H - 2); g.clip();
      g.fillStyle = LR.alpha(mu, 0.12); g.fillRect(half, vy + 14, W - half, H);
      g.fillStyle = LR.c('s8'); g.fillRect(vx - 5, vy - 14, 10, 28); g.beginPath(); g.arc(vx, vy - 20, 6, 0, 6.3); g.fill();
      g.fillStyle = ink; g.fillRect(vx - 3, yf, 6, 60); g.fillRect(vx - 14, yf + 26, 28, 60);
      g.strokeStyle = mu; g.lineWidth = 7; g.beginPath(); g.arc(vx, yr, rr, 0, 6.3); g.stroke();
      g.fillStyle = mu; g.fillRect(vx - 9, yr + rr, 18, 80);
      g.restore();
      g.strokeStyle = LR.alpha(ink, 0.5); g.lineWidth = 1; g.beginPath(); g.moveTo(vx - 8, vy); g.lineTo(vx + 8, vy); g.moveTo(vx, vy - 8); g.lineTo(vx, vy + 8); g.stroke();
      LR.txt(g, 'view of the replay camera', half + 8, 15, { size: 11, c: mu });
    });
    ctx.stage.appendChild(line);
    var sl = ctx.slider({ label: 'Camera above the eye socket', min: 0, max: 12, step: 0.2, value: s.h, unit: 'cm', dec: 1, on: function (v) { s.h = v; show(); } });
    ctx.button('Run C9: before the fix', function () { sl.set(10.4); });
    ctx.button('Run C10: after the fix', function () { sl.set(0); });
    show();
  });

  /* ---------- Q4: foot slide over the pose checks ---------- */
  LR.ride('qa-footslide', function (ctx) {
    var runs = (led().pose || []).filter(function (r) { return r[3] != null; }).map(function (r) { return { run: r[0], at: r[1], who: r[2], v: Math.abs(r[3]), raw: r[3], shots: r[8] }; });
    if (!runs.length) runs = [{ run: 'PoseCheck', at: '11-17 14:01', who: 'unattributed', v: 4.25, raw: 4.25 }, { run: 'PoseCheck_C10_mk18', at: '11-18 09:37', who: 'Claude', v: 0.36, raw: 0.36 }];
    var WHO = { unattributed: 's1', Claude: 's2', Copilot: 's3' }, s = { i: 0, t: 0 }, WALK = 3.5;
    var ro = ctx.readouts([{ k: 'run', label: 'Run' }, { k: 'v', label: 'Foot slide while walking', hot: true }, { k: 'p', label: 'Share of the walking speed' }]);
    function show() { var r = runs[s.i]; ro.set('run', r.run + ', ' + r.at + (r.who === 'unattributed' ? '' : ', ' + r.who)); ro.set('v', F(r.v, 2) + ' m/s'); ro.set('p', F(100 * r.v / WALK, 0) + ' %'); if (V) V.redraw(); if (C) C.redraw(); }
    var V = ctx.svg({ ratio: 0.46, min: 220, max: 280, label: 'Walk foot slide in each pose check, in order of time' }, function (svg, W, H) {
      var A = LR.axes(svg, W, H, { m: [12, 14, 38, 44], x: { d: [-0.6, runs.length - 0.4], ticks: [], label: 'Pose checks in order of time (' + runs[0].at + ' to ' + runs[runs.length - 1].at + ')' }, y: { d: [0, 4.5], ticks: [0, 1, 2, 3, 4], label: 'Foot slide (m/s)' } });
      svg.appendChild(h('path', { d: LR.path(runs.map(function (r, i) { return [A.X(i), A.Y(r.v)]; })), class: 'ln st-muted', style: 'stroke-width:1' }));
      runs.forEach(function (r, i) {
        LR.dot(svg, A.X(i), A.Y(r.v), i === s.i ? 6.5 : 4.5, 'f-' + (WHO[r.who] || 's1'), i === s.i ? { stroke: LR.c('ink'), 'stroke-width': 2 } : null);
        LR.hit(svg, A.X(i) - 9, A.y1, 18, A.y0 - A.y1, function () { return [r.run, r.at + (r.who === 'unattributed' ? '' : ', run by ' + r.who), 'foot slide ' + F(r.v, 2) + ' m/s' + (r.raw < 0 ? ' (measured ' + F(r.raw, 2) + ')' : '')]; }, function () { s.i = i; ctx.touch(); show(); }, r.run + ': ' + F(r.v, 2) + ' m/s');
      });
    });
    ctx.stage.appendChild(ctx.legend([{ c: 's1', label: 'Runner not recorded' }, { c: 's2', label: 'Run by Claude' }, { c: 's3', label: 'Run by Copilot' }]));
    var C = ctx.canvas({ ratio: 0.3, min: 150, max: 180, label: 'A walking figure whose planted foot slides over the ground at the chosen speed' }, function (g, W, H) {
      var r = runs[s.i], ink = LR.c('ink'), mu = LR.c('muted'), gy = H - 26, sc = 46, cx = W * 0.5, T = 0.9, ph = (s.t % T) / T, off = (s.t * WALK * sc) % sc, x, k;
      g.strokeStyle = LR.c('line'); g.lineWidth = 1; g.strokeRect(0.5, 0.5, W - 1, H - 1);
      g.strokeStyle = mu; g.beginPath(); g.moveTo(0, gy); g.lineTo(W, gy); g.stroke();
      for (x = -off; x < W; x += sc) { g.beginPath(); g.moveTo(x, gy); g.lineTo(x, gy + 6); g.stroke(); }
      var stride = (WALK - r.v) * (T / 2) * sc, hip = [cx, gy - 46];
      for (k = 0; k < 2; k++) {
        var p = (ph + k * 0.5) % 1, stance = p < 0.5, u = stance ? p / 0.5 : (p - 0.5) / 0.5, fx = stance ? cx + stride / 2 - stride * u : cx - stride / 2 + stride * u, fy = stance ? gy : gy - 9 * Math.sin(Math.PI * u);
        if (stance) {
          var plant = cx + stride / 2 - (WALK * (T / 2) * sc) * u;
          g.strokeStyle = LR.c('bad'); g.lineWidth = 3; g.beginPath(); g.moveTo(plant, gy + 10); g.lineTo(fx, gy + 10); g.stroke();
          g.fillStyle = mu; g.beginPath(); g.arc(plant, gy + 10, 3, 0, 6.3); g.fill();
        }
        var kx = (hip[0] + fx) / 2 + 7, ky = (hip[1] + fy) / 2;
        g.strokeStyle = k ? mu : ink; g.lineWidth = 4; g.lineCap = 'round'; g.beginPath(); g.moveTo(hip[0], hip[1]); g.lineTo(kx, ky); g.lineTo(fx, fy); g.lineTo(fx + 9, fy); g.stroke();
      }
      g.strokeStyle = ink; g.lineWidth = 5; g.beginPath(); g.moveTo(hip[0], hip[1]); g.lineTo(hip[0] + 3, hip[1] - 30); g.stroke();
      g.fillStyle = ink; g.beginPath(); g.arc(hip[0] + 4, hip[1] - 39, 7, 0, 6.3); g.fill();
      LR.txt(g, 'grey dot: where the foot was planted', 8, 15, { size: 11, c: mu }); LR.txt(g, 'red: how far it has slid since', 8, 29, { size: 11, c: mu });
    });
    var L = ctx.loop(function (dt) { s.t += dt * 0.6; C.redraw(); });
    ctx.button('First run', function () { s.i = 0; show(); });
    ctx.button('Last run', function () { s.i = runs.length - 1; show(); });
    ctx.button('Next run', function () { s.i = (s.i + 1) % runs.length; show(); }, 'go');
    ctx.table([{ label: 'Run' }, { label: 'Finished' }, { label: 'Runner' }, { label: 'Foot slide (m/s)', r: true }], function () { return runs.map(function (r) { return [r.run, r.at, r.who, F(r.raw, 2)]; }); });
    show(); if (L && LR.reduced) C.redraw();
  });

  /* ---------- Q5: check the check ---------- */
  LR.ride('qa-checkthecheck', function (ctx) {
    var CASES = {
      d22: { name: 'D22: hands on the gun', unit: 'cm', max: 20, broke: 'Distance between hand and grip', lim: 3,
        old: ['Error of the IK solver', function () { return 0.2; }, 1.0, 'The solver reaches its own target exactly, so its error stays near 0. The target itself was in the wrong place.'],
        fix: ['Distance from hand to grip', function (b) { return b; }, 3, 'The probe measures what the eye would see: the gap between the hand and the grip.'] },
      d17: { name: 'D17: rifle flips in a reload', unit: 'deg', max: 90, broke: 'Tilt of the rifle on screen', lim: 25,
        old: ['Angle between gun and hand bone', function () { return 4; }, 25, 'The gun stays fixed to the hand, so this angle does not change when hand and gun tip over together.'],
        fix: ['Angle between gun and camera', function (b) { return b; }, 25, 'The probe measures the rifle against the view. A rifle that stands vertical on screen now fails.'] },
      d43: { name: 'D43: magazine in a reload', unit: 'cm', max: 43, broke: 'Travel of the real magazine', lim: 5, inverse: true,
        old: ['Travel of the first object named Mag', function () { return 0; }, 5, 'The first match was a hidden duplicate inside an inactive copy of the gun. It never moves, so the check raised a false alarm.'],
        fix: ['Travel of the magazine of the active gun', function (b) { return b; }, 5, 'The probe skips inactive objects and follows the magazine that is drawn.'] }
    };
    var s = { c: 'd22', b: 0, fixture: false }, box = h('div', { class: 'two' }), note = h('p', { class: 'cap' });
    function verdict(c, pr, b) { var v = pr[1](b), pass = c.inverse ? v >= pr[2] : v <= pr[2]; return { v: v, pass: pass }; }
    function show() {
      var c = CASES[s.c], broken = c.inverse ? s.b < c.lim : s.b > c.lim; LR.clear(box);
      [['As first written', c.old], ['After the fix', c.fix]].forEach(function (p) {
        var r = verdict(c, p[1], s.b), wrong = r.pass === broken;
        box.appendChild(h('div', { class: 'detail' }, h('h5', { text: p[0] }), h('dl', { class: 'kv' }, h('dt', { text: 'Reads' }), h('dd', { text: p[1][0] }), h('dt', { text: 'Value' }), h('dd', { text: F(r.v, 1) + ' ' + c.unit }), h('dt', { text: 'Verdict' }),
          h('dd', null, h('b', { style: 'color:var(--' + (r.pass ? 'good' : 'bad') + ')', text: r.pass ? 'PASS' : 'FAIL' }), wrong ? ' (wrong: the game is ' + (broken ? 'broken' : 'fine') + ')' : ' (as it should)')), h('p', { class: 'cap', text: p[1][3] })));
      });
      note.textContent = 'The game is ' + (broken ? 'broken' : 'fine') + ' here: ' + c.broke.toLowerCase() + ' is ' + F(s.b, 1) + ' ' + c.unit + (c.inverse ? ', and a working reload moves it by more than ' : ', and the limit is ') + c.lim + ' ' + c.unit + '.';
      if (V) V.redraw();
    }
    var V = ctx.canvas({ ratio: 0.36, min: 170, max: 230, label: 'Sketch of the chosen case' }, function (g, W, H) {
      var c = CASES[s.c], ink = LR.c('ink'), mu = LR.c('muted'), cx = W / 2, cy = H / 2 + 6, k = s.b / c.max;
      g.strokeStyle = LR.c('line'); g.lineWidth = 1; g.strokeRect(0.5, 0.5, W - 1, H - 1);
      function gun(x, y, rot, a) {
        g.save(); g.translate(x, y); g.rotate(rot); g.globalAlpha = a == null ? 1 : a; g.fillStyle = mu;
        g.fillRect(-90, -8, 180, 14); g.fillRect(-120, -6, 34, 20); g.fillRect(-30, 6, 14, 26); g.fillRect(88, -4, 46, 6); g.restore();
      }
      if (s.c === 'd22') {
        gun(cx, cy, 0);
        var hx = cx - 23 - k * 70, hy = cy + 20 + k * 34;
        g.strokeStyle = LR.c('bad'); g.lineWidth = 2; g.setLineDash([4, 3]); g.beginPath(); g.moveTo(cx - 23, cy + 20); g.lineTo(hx, hy); g.stroke(); g.setLineDash([]);
        g.fillStyle = LR.c('s2'); g.beginPath(); g.arc(hx, hy, 12, 0, 6.3); g.fill();
        g.strokeStyle = LR.c('s1'); g.lineWidth = 2; g.beginPath(); g.arc(hx, hy, 17, 0, 6.3); g.stroke();
        LR.txt(g, 'hand', hx - 50, hy + 4, { size: 11, c: ink }); LR.txt(g, 'grip', cx - 8, cy + 44, { size: 11, c: mu });
        LR.txt(g, 'blue ring: the target of the IK solver, which moved with the hand', 8, 15, { size: 11, c: mu });
      } else if (s.c === 'd17') {
        var rot = -k * Math.PI / 2; gun(cx, cy, rot);
        g.save(); g.translate(cx, cy); g.rotate(rot); g.fillStyle = LR.c('s2'); g.beginPath(); g.arc(-23, 20, 12, 0, 6.3); g.fill(); g.restore();
        g.strokeStyle = LR.alpha(ink, 0.5); g.setLineDash([5, 4]); g.beginPath(); g.moveTo(cx - 140, cy); g.lineTo(cx + 150, cy); g.stroke(); g.setLineDash([]);
        LR.txt(g, 'dashed: the direction of the view. The hand tips over with the gun.', 8, 15, { size: 11, c: mu });
      } else {
        gun(cx - W * 0.2, cy - 10, 0); gun(cx + W * 0.24, cy - 10, 0, 0.3);
        g.fillStyle = LR.c('s2'); g.fillRect(cx - W * 0.2 - 30, cy - 4 + k * 44, 14, 26);
        g.globalAlpha = 0.35; g.fillStyle = LR.c('s1'); g.fillRect(cx + W * 0.24 - 30, cy - 4, 14, 26); g.globalAlpha = 1;
        LR.txt(g, 'active gun', cx - W * 0.2 - 40, H - 10, { size: 11, c: ink }); LR.txt(g, 'inactive copy, hidden in the game', cx + W * 0.24 - 90, H - 10, { size: 11, c: mu });
      }
    });
    ctx.stage.appendChild(note); ctx.stage.appendChild(box);
    var sl = ctx.slider({ label: 'Hand away from the grip', min: 0, max: 20, step: 0.5, value: 0, dec: 1, unit: 'cm', on: function (v) { s.b = v; show(); } });
    function relabel() {
      var c = CASES[s.c], top = sl.el && sl.el.closest ? sl.el.closest('.fld') : null, sp = top ? top.querySelector('.top span') : null;
      if (sp) sp.textContent = c.broke; if (sl.el) { sl.el.max = c.max; sl.el.step = c.max / 40; }
    }
    ctx.seg({ label: 'Case', options: [['d22', 'D22 hands'], ['d17', 'D17 flip'], ['d43', 'D43 magazine']], value: s.c, on: function (v) { s.c = v; s.b = v === 'd43' ? 43 : 0; relabel(); sl.set(s.b, true); show(); } });
    ctx.button('Run the known-bad fixture', function () { var c = CASES[s.c]; s.b = c.inverse ? 0 : c.max; sl.set(s.b, true); show(); ctx.say('The fixture is a case that is known to be broken. A check that still passes here cannot fail, so the check is the defect.'); }, 'go');
    ctx.button('Healthy game', function () { var c = CASES[s.c]; s.b = c.inverse ? c.max : 0; sl.set(s.b, true); show(); });
    relabel(); show();
  });

  /* ---------- Q6: the wall of defects ---------- */
  LR.ride('qa-wall', function (ctx) {
    var D = bugs(), ST = { review: ['s1', 'Found in review'], 'pre-push': ['s3', 'Caught at the push gate'], escaped: ['s2', 'Escaped to the developer or a build'] };
    var s = { stage: 'all', who: 'all', cause: 'all', i: -1 }, det = h('div', { class: 'detail', 'aria-live': 'polite' }), ro = ctx.readouts([{ k: 'n', label: 'Defects shown', hot: true }, { k: 'o', label: 'Of these still open' }]);
    function grp(f) { return f === 'user' ? 'dev' : /review|self|agent/.test(f) ? 'agent' : 'auto'; }
    function vis(d) { return (s.stage === 'all' || d[3] === s.stage) && (s.who === 'all' || grp(d[2]) === s.who) && (s.cause === 'all' || d[4] === s.cause); }
    function detail() {
      LR.clear(det); var d = D[s.i];
      if (!d) { det.appendChild(h('p', { text: 'Press a square to read the defect.' })); return; }
      det.appendChild(h('h5', { text: d[0] + ', found ' + d[1] }));
      det.appendChild(h('p', { text: d[6] + (d[6].length >= 190 ? ' ...' : '') }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Found by' }), h('dd', { text: FINDER[d[2]] || d[2] }), h('dt', { text: 'Stage' }), h('dd', { text: (ST[d[3]] || ['', d[3]])[1] }), h('dt', { text: 'Caused by a task of' }), h('dd', { text: d[4] || 'not assigned' }), h('dt', { text: 'Status' }), h('dd', { text: d[5] })));
    }
    var V = ctx.svg({ ratio: 0.5, min: 230, max: 330, label: 'One square per defect in order of discovery, coloured by stage' }, function (svg, W, H) {
      var n = D.length || 1, cols = Math.max(12, Math.floor((W - 8) / 24)), rows = Math.ceil(n / cols), cell = Math.min((W - 8) / cols, (H - 8) / rows), shown = 0, open = 0;
      D.forEach(function (d, i) {
        var x = 4 + (i % cols) * cell, y = 4 + Math.floor(i / cols) * cell, on = vis(d), c = (ST[d[3]] || ['s4'])[0], sz = cell - 4;
        if (on) { shown++; if (d[5] !== 'fixed') open++; }
        svg.appendChild(h('rect', { x: x + 2, y: y + 2, width: sz, height: sz, rx: 3, class: 'f-' + c, opacity: on ? 1 : 0.12 }));
        if (on && d[5] !== 'fixed') svg.appendChild(h('rect', { x: x + 4.5, y: y + 4.5, width: sz - 5, height: sz - 5, rx: 2, fill: 'none', stroke: LR.c('bg'), 'stroke-width': 2 }));
        if (i === s.i) svg.appendChild(h('rect', { x: x + 0.5, y: y + 0.5, width: sz + 3, height: sz + 3, rx: 4, fill: 'none', class: 'st-ink', 'stroke-width': 2 }));
        if (on) LR.hit(svg, x, y, cell, cell, function () { return [d[0] + ', ' + d[1], d[6].slice(0, 90) + (d[6].length > 90 ? ' ...' : ''), 'found by ' + (FINDER[d[2]] || d[2])]; }, function () { s.i = i; ctx.touch(); detail(); V.redraw(); }, d[0]);
      });
      ro.set('n', shown + ' of ' + D.length); ro.set('o', String(open));
    });
    ctx.stage.appendChild(ctx.legend([{ c: 's1', label: ST.review[1] }, { c: 's3', label: ST['pre-push'][1] }, { c: 's2', label: ST.escaped[1] }]));
    ctx.stage.appendChild(det);
    ctx.seg({ label: 'Stage', options: [['all', 'All'], ['review', 'Review'], ['pre-push', 'Push gate'], ['escaped', 'Escaped']], value: 'all', on: function (v) { s.stage = v; V.redraw(); } });
    ctx.seg({ label: 'Found by', options: [['all', 'Anyone'], ['dev', 'Developer'], ['agent', 'An agent'], ['auto', 'A program']], value: 'all', on: function (v) { s.who = v; V.redraw(); } });
    ctx.select({ label: 'Caused by a task of', options: [['all', 'Any agent'], ['Claude', 'Claude'], ['Gemini', 'Gemini'], ['Copilot', 'Copilot'], ['Codex', 'Codex']], value: 'all', on: function (v) { s.cause = v; V.redraw(); } });
    ctx.table([{ label: 'Stage' }, { label: 'Defects', r: true }], function () { return ['review', 'pre-push', 'escaped'].map(function (k) { return [ST[k][1], String(D.filter(function (d) { return d[3] === k; }).length)]; }); });
    detail();
  });

  /* ---------- Q7: protocol periods ---------- */
  LR.ride('qa-protocol', function (ctx) {
    var P = [
      { n: 'v1', span: 'before 2026-11-17 23:25', tasks: 23, esc: 6.5, caught: 0.4, rules: ['A coordination board with a lock line for the editor, a split of tasks, requests and a log.', 'Agents are named by tool, not by model.', 'A handoff with exact files, values and checks before a usage limit.', 'Each agent marks its own work as done.'] },
      { n: 'v2', span: '2026-11-17 23:25 to 2026-11-18 00:05', tasks: 15, esc: 1.3, caught: 5.3, rules: ['Board v2 with a tracker: owner, reviewer, model and "caused by" for every row.', 'Cross-review: the builder sets READY FOR REVIEW, another agent sets VERIFIED or REOPENED.', 'Every defect gets a row with its cause.', 'Process events carry tags such as [LOCK] and [HANDOFF].'] },
      { n: 'v3', span: 'after 2026-11-18 00:05', tasks: 284, esc: 1.2, caught: 3.6, rules: ['Check the check: a new check must fail on a known-bad case.', 'Compile before save, before Unity starts and before a push.', 'At most two tasks in progress per agent.', 'Times come from the system clock.', 'The lock is checked against the process list.', 'The ledgers are checked for integrity.'] }
    ];
    var s = { i: 2 }, det = h('div', { class: 'detail', 'aria-live': 'polite' });
    function show() {
      var p = P[s.i]; LR.clear(det);
      det.appendChild(h('h5', { text: 'Protocol ' + p.n + ', ' + p.span }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Tasks' }), h('dd', { text: String(p.tasks) }), h('dt', { text: 'Escaped per 10 tasks' }), h('dd', { text: F(p.esc, 1) }), h('dt', { text: 'Caught first per 10 tasks' }), h('dd', { text: F(p.caught, 1) })));
      det.appendChild(h('ul', { style: 'margin:8px 0 0 18px;padding:0;font-size:13.5px' }, p.rules.map(function (r) { return h('li', { text: r }); })));
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 0.5, min: 230, max: 290, label: 'Two bar charts: escaped defects per 10 tasks and defects caught before the developer per 10 tasks, for three protocol periods' }, function (svg, W, H) {
      var gap = 26, pw = (W - gap) / 2;
      [['esc', 'Escaped defects per 10 tasks', 's2'], ['caught', 'Caught before the developer per 10 tasks', 's1']].forEach(function (m, k) {
        var g = h('g', { transform: 'translate(' + (k * (pw + gap)) + ' 0)' }); svg.appendChild(g);
        var A = LR.axes(g, pw, H, { m: [28, 8, 30, 30], x: { d: [-0.5, 2.5], ticks: [0, 1, 2], fmt: function (t) { return P[t].n; } }, y: { d: [0, 7], ticks: [0, 2, 4, 6] } });
        LR.label(g, 2, 13, m[1], 't-ink');
        P.forEach(function (p, i) {
          var bw = Math.min(46, (A.x1 - A.x0) / 5), x = A.X(i) - bw / 2, y = A.Y(p[m[0]]);
          g.appendChild(h('rect', { x: x, y: y, width: bw, height: Math.max(1, A.y0 - y), rx: 3, class: 'f-' + m[2], opacity: i === s.i ? 1 : 0.45 }));
          LR.label(g, A.X(i), y - 5, F(p[m[0]], 1), 't-b', 'middle');
          LR.hit(g, A.X(i) - (A.x1 - A.x0) / 6, A.y1, (A.x1 - A.x0) / 3, A.y0 - A.y1 + 20, function () { return ['Protocol ' + p.n + ' (' + p.tasks + ' tasks)', m[1] + ': ' + F(p[m[0]], 1)]; }, function () { s.i = i; ctx.touch(); show(); }, 'Protocol ' + p.n + ': ' + F(p[m[0]], 1));
        });
      });
    });
    ctx.stage.appendChild(det);
    ctx.seg({ label: 'Period', options: [[0, 'v1'], [1, 'v2'], [2, 'v3']], value: 2, on: function (v) { s.i = v; show(); } });
    ctx.table([{ label: 'Period' }, { label: 'Tasks', r: true }, { label: 'Escaped per 10 tasks', r: true }, { label: 'Caught first per 10 tasks', r: true }], function () { return P.map(function (p) { return [p.n + ', ' + p.span, String(p.tasks), F(p.esc, 1), F(p.caught, 1)]; }); });
    show();
  });
})();
