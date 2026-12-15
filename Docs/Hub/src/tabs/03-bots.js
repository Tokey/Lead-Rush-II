/* Bots zone. Constants are those of BotPerception.cs, TacticalBotBrain.cs, BotController.cs and AdaptiveDifficultyTracker.cs
   (see Docs/AI_Collaboration/specs/B210_facts_bots.md); profile values come from LR.data.profile (the shipped profile file). */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h, PR = LR.data.profile || {}, P = {};
  (PR.knobs || []).forEach(function (k) { P[k[0]] = k[1]; });
  function pv(k, d) { return typeof P[k] === 'number' ? P[k] : d; }
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  var LEVELS = ['Recruit', 'Regular', 'Hardened', 'Veteran', 'God'], LEVEL_OPTS = LEVELS.map(function (n, i) { return [i, n]; });
  var TIER_SCALE = PR.tierScale || [0.48, 0.8, 0.95, 1.0, 1.42];
  var RAD = Math.PI / 180;

  /* ---------- B1: detection ---------- */
  LR.ride('bots-cone', function (ctx) {
    var DET = [0.72, 1.13, 1.45, 1.9, 2.35];
    var s = { x: 9, y: 22, mov: false, shot: false, crouch: false, cover: false, lvl: 1, m: 0, drag: false }, sc = 6, bx = 0, by = 0;
    var ro = ctx.readouts([{ k: 'd', label: 'Distance, angle from the view centre' }, { k: 'r', label: 'Meter fills at' }, { k: 't', label: 'Time to be seen from zero' }, { k: 's', label: 'State', hot: true }]);
    function calc() {
      var d = Math.sqrt(s.x * s.x + s.y * s.y), ang = Math.abs(Math.atan2(s.x, s.y)) / RAD;
      var inView = d <= 75 && (ang <= 55 || (d <= 6 && ang <= 100)) && !s.cover;
      var rate = inView ? DET[s.lvl] * (0.9 + 9 / Math.max(d, 1.5)) * (s.mov ? 1.35 : 1) * (s.shot ? 2.2 : 1) * (ang <= 12 ? 1.4 : 1) * (s.crouch ? 0.7 : 1) : 0;
      return { d: d, ang: ang, inView: inView, rate: rate };
    }
    var V = ctx.canvas({ ratio: 0.72, min: 280, max: 440, drag: true, label: 'Top view of the view cone of a bot with one enemy' }, function (g, W, H) {
      sc = (H - 46) / 42; bx = W / 2; by = H - 26;
      function wedge(r, half, fill) { g.beginPath(); g.moveTo(bx, by); g.arc(bx, by, r * sc, -Math.PI / 2 - half * RAD, -Math.PI / 2 + half * RAD); g.closePath(); g.fillStyle = fill; g.fill(); }
      wedge(60, 55, LR.alpha(LR.c('s1'), 0.10)); wedge(6, 100, LR.alpha(LR.c('s1'), 0.16)); wedge(60, 12, LR.alpha(LR.c('s1'), 0.10));
      g.strokeStyle = LR.c('grid'); g.lineWidth = 1;
      [10, 20, 30, 40].forEach(function (r) { g.beginPath(); g.arc(bx, by, r * sc, -Math.PI, 0); g.stroke(); LR.txt(g, r + ' m', bx + 4, by - r * sc - 3, { size: 10.5 }); });
      LR.txt(g, 'view centre, 12 deg', bx, 14, { size: 11, align: 'center' }); LR.txt(g, 'close range, 6 m', bx + 6 * sc + 6, by - 4, { size: 11 });
      g.beginPath(); g.arc(bx, by, 9, 0, 6.283); g.fillStyle = LR.c('s1'); g.fill(); LR.txt(g, 'bot', bx, by + 22, { size: 11, align: 'center', c: LR.c('ink') });
      var ex = bx + s.x * sc, ey = by - s.y * sc, c = calc();
      if (s.cover) { g.fillStyle = LR.c('ink'); g.fillRect(ex - 22, ey + 16, 44, 6); }
      g.lineWidth = 5; g.strokeStyle = LR.c('raised'); g.beginPath(); g.arc(ex, ey, 17, 0, 6.283); g.stroke();
      g.strokeStyle = LR.c(s.m >= 1 ? 'bad' : 'warn'); g.beginPath(); g.arc(ex, ey, 17, -Math.PI / 2, -Math.PI / 2 + 6.283 * Math.min(1, s.m)); g.stroke();
      g.beginPath(); g.arc(ex, ey, 10, 0, 6.283); g.fillStyle = LR.c('s2'); g.fill(); g.lineWidth = 2; g.strokeStyle = LR.c(s.drag ? 'ink' : 'panel'); g.stroke();
      LR.txt(g, s.m >= 1 ? 'seen' : c.inView ? 'noticing' : 'unseen', ex, ey - 26, { size: 12, w: 600, align: 'center', c: LR.c('ink') });
    });
    function show() {
      var c = calc();
      ro.set('d', F(c.d, 1) + ' m, ' + F(c.ang, 0) + ' deg'); ro.set('r', c.rate ? F(c.rate, 2) + ' per second' : 'not at all'); ro.set('t', c.rate ? F(1 / c.rate, 2) + ' s' : 'never');
      ro.set('s', s.m >= 1 ? 'Seen' : c.inView ? 'Noticing' : s.cover ? 'Behind cover' : 'Outside the cone'); V.redraw();
    }
    ctx.loop(function (dt) { var c = calc(); s.m = c.inView ? Math.min(1.25, s.m + c.rate * dt) : Math.max(0, s.m - 0.5 * dt); show(); });
    V.pointer({ down: function (p) { s.drag = true; move(p); }, move: function (p, e, down) { if (down) move(p); }, up: function () { s.drag = false; } });
    function move(p) { s.x = LR.clamp((p.x - bx) / sc, -32, 32); s.y = LR.clamp((by - p.y) / sc, -3, 41); show(); }
    ctx.seg({ label: 'Skill of the bot', options: LEVEL_OPTS, value: s.lvl, on: function (v) { s.lvl = v; s.m = 0; show(); } });
    ctx.toggle({ label: 'Enemy is running', on: function (v) { s.mov = v; } }); ctx.toggle({ label: 'Enemy just fired', on: function (v) { s.shot = v; } });
    ctx.toggle({ label: 'Enemy crouches', on: function (v) { s.crouch = v; } }); ctx.toggle({ label: 'Enemy behind cover', on: function (v) { s.cover = v; } });
    ctx.button('Enemy to 30 m, off centre', function () { s.x = 14; s.y = 26; s.m = 0; show(); }); ctx.button('Enemy beside the bot, 4 m', function () { s.x = 3.9; s.y = 0.6; s.m = 0; show(); });
    show();
  });

  /* ---------- B2: priority ladder ---------- */
  LR.ride('bots-brain', function (ctx) {
    var s = { hp: 100, fire: false, order: 'none', vis: false, dist: 18, seen: 20, reload: false, camp: 0, noise: false, flag: false, ctf: false, lead: false, low: false, type: 'std' };
    var out = h('div', { class: 'pipeline' }), verdict = h('div', { class: 'detail', 'aria-live': 'polite' });
    function decide() {
      var rows = [], goal = null, why = '';
      function row(name, cond, g, note) { var hit = !goal && cond; rows.push([name, note, hit, cond]); if (hit) { goal = g; why = note; } }
      if (s.type === 'dumb') {
        row('Enemy visible', s.vis, 'Engage', 'Shoot at what is visible. No cover, no strafing.');
        row('Enemy seen in the last 8 s', !s.vis && s.seen < 8, 'Hunt', 'Walk to the place where the enemy was last seen.');
        row('A flag exists', s.ctf, 'Move To', 'Walk to the flag.'); row('Otherwise', true, 'Patrol', 'Walk between patrol points, without sprinting.');
      } else {
        var campT = s.type === 'fit' ? 3.2 : 6.0, inFight = s.vis || s.seen < 0.7;
        row('1  Health below ' + (s.vis ? 22 : 32) + ' % and under fire', s.hp < (s.vis ? 22 : 32) && s.fire, 'Retreat', 'Break off to cover within 20 m, for up to 5.5 s or until health is above 72 %.');
        row('2  An order is active', s.order !== 'none', { hold: 'Hold Position', move: 'Move To', attack: s.vis ? 'Engage' : 'Hunt', flank: 'Flank', follow: 'Follow Leader' }[s.order], 'Orders come from the chat of the player or from a language model, and expire after a few seconds.');
        row('3  The enemy is taking the flag', s.ctf && s.flag && (!s.vis || s.dist > 14), 'Move To', 'Contest the flag: no enemy in view, or the visible one is more than 14 m away.');
        row('4a  In a fight, reloading, cover within 10 m', inFight && s.reload, 'Take Cover', 'Reload behind cover (with the cover chance of the skill level).');
        row('4b  In a fight, target in one spot for more than ' + F(campT, 1) + ' s', inFight && s.camp > campT, 'Flank', 'Leave the lane and come from the side for 9 s. The fitted bots wait 3.2 s, the standard bots 6.0 s.');
        row('4c  Enemy visible, or seen less than 0.7 s ago', inFight, 'Engage', 'Fight: aim, fire, strafe.');
        row('5  Enemy seen in the last 10 s', s.seen < 10, 'Hunt', 'Go after the last known position. Press a weak target, or slice the corner step by step.');
        row('6  A noise in the last 8 s', s.noise, 'Investigate', 'Walk to the sound, sprinting when it is more than 10 m away.');
        row('7  A flag exists', s.ctf, 'Move To', 'Take a role at the flag: into the core while fewer than 2 teammates are there, otherwise watch the approaches.');
        row('8  A team leader exists', s.lead, 'Follow Leader', 'Stay 2.5 to 5 m to the side and 4 to 8 m behind the leader, and watch the flank.');
        row('9  Otherwise', true, 'Patrol', 'Roam between points of the map.');
        var calm = !s.fire && !s.vis && s.seen > 2.5;
        if (s.low && calm && ['Patrol', 'Follow Leader', 'Move To'].indexOf(goal) >= 0 && !(s.ctf && s.flag)) { rows.push(['After the ladder: armour broken or ammunition low', 'Out of the fight for more than 2.5 s, so the errand is safe.', true, true]); goal = 'Resupply'; why = 'Walk to a ready ammo crate within 85 m. The errand is dropped the moment a fight starts.'; rows.forEach(function (r, i) { if (i < rows.length - 1) r[2] = false; }); }
      }
      LR.clear(out);
      rows.forEach(function (r) { out.appendChild(h('div', { class: 'pstep', 'aria-pressed': r[2] ? 'true' : 'false', style: r[3] ? null : 'opacity:.55' }, h('span', { class: 'n', text: r[2] ? '>' : r[3] ? '·' : 'no' }), h('span', { class: 'b' }, h('b', { text: r[0] }), r[2] ? h('span', { text: r[1] }) : null))); });
      LR.clear(verdict); verdict.appendChild(h('h5', { text: 'Goal: ' + goal })); verdict.appendChild(h('p', { text: why }));
    }
    ctx.stage.appendChild(h('div', { class: 'two' }, out, verdict));
    function T(label, key) { ctx.toggle({ label: label, on: function (v) { s[key] = v; decide(); } }); }
    ctx.seg({ label: 'Kind of bot', options: [['std', 'Standard'], ['fit', 'Fitted'], ['dumb', 'Dumb']], value: 'std', on: function (v) { s.type = v; decide(); } });
    ctx.slider({ label: 'Health', min: 1, max: 100, step: 1, value: 100, unit: '%', on: function (v) { s.hp = v; decide(); } });
    T('Under fire', 'fire'); T('Enemy visible', 'vis');
    ctx.slider({ label: 'Enemy last seen', min: 0, max: 20, step: 0.5, value: 20, dec: 1, unit: 's ago', on: function (v) { s.seen = v; decide(); } });
    ctx.slider({ label: 'Distance to the enemy', min: 2, max: 50, step: 1, value: 18, unit: 'm', on: function (v) { s.dist = v; decide(); } });
    ctx.slider({ label: 'Enemy has stayed in one spot for', min: 0, max: 8, step: 0.2, value: 0, dec: 1, unit: 's', on: function (v) { s.camp = v; decide(); } });
    T('Reloading near cover', 'reload'); T('Heard a noise', 'noise'); T('Mode with a flag', 'ctf'); T('Enemy is taking the flag', 'flag'); T('Has a team leader', 'lead'); T('Armour broken or ammunition low', 'low');
    ctx.seg({ label: 'Order', options: [['none', 'None'], ['hold', 'Hold'], ['move', 'Push'], ['attack', 'Attack'], ['flank', 'Flank'], ['follow', 'Regroup']], value: 'none', on: function (v) { s.order = v; decide(); } });
    decide();
  });

  /* ---------- B3: reaction time ---------- */
  LR.ride('bots-react', function (ctx) {
    var MULT = [2.35, 1.42, 1.10, 1.00, 0.44], DUMB = [0.68, 0.46, 0.34, 0.24, 0.22];
    var mu = pv('reactMu', -0.58), sg = pv('reactSigma', 0.44), floor = pv('reactionFloorSec', 0.175);
    var s = { lvl: 3, ecc: 20, primed: false, mine: null, phase: 'idle', t0: 0, timer: 0 };
    function scale() { return MULT[s.lvl] * LR.lerp(0.85, 1.28, s.ecc / 115) * (s.primed ? 0.82 : 1); }
    function cdf(t) { return t <= 0 ? 0 : LR.ncdf((Math.log(t / scale()) - mu) / sg); }
    var ro = ctx.readouts([{ k: 'med', label: 'Middle reaction of the bot', hot: true }, { k: 'rng', label: '8 of 10 reactions fall between' }, { k: 'dumb', label: 'Dumb bot at this level, always' }, { k: 'me', label: 'Measured by hand' }]);
    var pad = h('button', { type: 'button', class: 'btn', style: 'width:100%;min-height:64px;font-size:15px', text: 'Reaction test: press to start' });
    var V = ctx.svg({ ratio: 0.36, min: 200, max: 270 }, function (svg, W, Hh) {
      var k = scale(), hi = s.primed ? 0.65 : 1.08, XM = 1.6, pts = [], ymax = 0, i;
      for (i = 1; i <= 240; i++) { var t = XM * i / 240, z = (Math.log(t / k) - mu) / sg, d = Math.exp(-0.5 * z * z) / (t * sg * 2.5066); pts.push([t, d]); if (d > ymax) ymax = d; }
      var A = LR.axes(svg, W, Hh, { m: [12, 14, 40, 14], x: { d: [0, XM], ticks: [0, 0.2, 0.4, 0.6, 0.8, 1.0, 1.2, 1.4, 1.6], fmt: function (v) { return F(v, 1); }, label: 'Reaction time (s)' }, y: { d: [0, ymax * 1.12], ticks: [] } });
      svg.appendChild(h('path', { d: LR.path(pts.map(function (p) { return [A.X(p[0]), A.Y(p[1])]; })) + 'L' + A.X(XM) + ' ' + A.y0 + 'L' + A.X(0) + ' ' + A.y0 + 'Z', class: 'f-s1', opacity: 0.18 }));
      svg.appendChild(h('path', { d: LR.path(pts.map(function (p) { return [A.X(p[0]), A.Y(p[1])]; })), class: 'ln st-s1' }));
      LR.vline(svg, A.X(floor), A.y1, A.y0, 'st-ref'); LR.label(svg, A.X(floor) - 4, A.y1 + 10, 'never below ' + F(floor, 3) + ' s', 't-ink', 'end');
      LR.vline(svg, A.X(hi), A.y1, A.y0, 'st-ref'); LR.label(svg, A.X(hi) + 4, A.y1 + 10, 'never above ' + F(hi, 2) + ' s', 't-ink', 'start');
      LR.vline(svg, A.X(DUMB[s.lvl]), A.y1 + 24, A.y0, 'st-s2'); LR.label(svg, A.X(DUMB[s.lvl]) + 4, A.y1 + 34, 'dumb bot', 't-ink', 'start');
      if (s.mine != null) { LR.vline(svg, A.X(Math.min(XM, s.mine)), A.y1 + 44, A.y0, 'st-accent'); LR.dot(svg, A.X(Math.min(XM, s.mine)), A.y0, 6, 'f-accent'); LR.label(svg, A.X(Math.min(XM, s.mine)) + 6, A.y1 + 56, 'hand: ' + F(s.mine * 1000, 0) + ' ms', 't-b', 'start'); }
      var med = LR.clamp(k * Math.exp(mu), floor, hi);
      ro.set('med', F(med, 2) + ' s'); ro.set('rng', F(LR.clamp(k * Math.exp(mu - 1.2816 * sg), floor, hi), 2) + ' and ' + F(LR.clamp(k * Math.exp(mu + 1.2816 * sg), floor, hi), 2) + ' s');
      ro.set('dumb', F(DUMB[s.lvl], 2) + ' s'); ro.set('me', s.mine == null ? 'not yet' : F(s.mine * 1000, 0) + ' ms, faster than ' + F(100 * (1 - cdf(s.mine)), 0) + ' % of the bot');
    });
    pad.addEventListener('click', function () {
      ctx.touch();
      if (s.phase === 'idle' || s.phase === 'done') { s.phase = 'wait'; pad.textContent = 'Wait for the signal'; pad.className = 'btn'; s.timer = setTimeout(function () { s.phase = 'go'; s.t0 = performance.now(); pad.textContent = 'NOW: press'; pad.className = 'btn go'; }, 900 + Math.random() * 2200); }
      else if (s.phase === 'wait') { clearTimeout(s.timer); s.phase = 'idle'; pad.textContent = 'Too early. Press to try again'; }
      else if (s.phase === 'go') { s.mine = (performance.now() - s.t0) / 1000; s.phase = 'done'; pad.className = 'btn'; pad.textContent = F(s.mine * 1000, 0) + ' ms. Press to try again'; V.redraw(); }
    });
    ctx.stage.appendChild(pad);
    ctx.seg({ label: 'Skill level', options: LEVEL_OPTS, value: s.lvl, on: function (v) { s.lvl = v; V.redraw(); } });
    ctx.slider({ label: 'Enemy appears off the view centre by', min: 0, max: 115, step: 1, value: s.ecc, unit: 'deg', on: function (v) { s.ecc = v; V.redraw(); } });
    ctx.toggle({ label: 'The bot expects the enemy', on: function (v) { s.primed = v; V.redraw(); } });
  });

  /* ---------- B4: Fitts' law ---------- */
  LR.ride('bots-flick', function (ctx) {
    var a = pv('fittsA', 0.06), b = pv('fittsB', 0.048), ba = pv('betaA', 2.0), bb = pv('betaB', 3.3), SLEW = [110, 165, 210, 265, 295];
    var s = { D: 40, dist: 15, rad: 0.34, lvl: 3 };
    var ro = ctx.readouts([{ k: 'w', label: 'Size of the target' }, { k: 'id', label: 'Index of difficulty' }, { k: 't', label: 'Flick of the fitted bot', hot: true }, { k: 'pk', label: 'Peak speed' }, { k: 'dumb', label: 'Dumb bot, same turn' }]);
    function fit() { var w = Math.atan(s.rad / s.dist) / RAD, id = Math.log(1 + s.D / w) / Math.LN2; return { w: w, id: id, T: LR.clamp((a + b * id) / TIER_SCALE[s.lvl], 0.058, 0.44) }; }
    var V = ctx.svg({ ratio: 0.42, min: 220, max: 300 }, function (svg, W, Hh) {
      var f = fit(), Td = s.D / SLEW[s.lvl], XM = Math.max(0.5, Math.ceil(Math.max(f.T, Td) * 10) / 10), n = 120, shape = [], sum = 0, i;
      for (i = 0; i <= n; i++) { var u = i / n, v = u <= 0 || u >= 1 ? 0 : Math.pow(u, ba - 1) * Math.pow(1 - u, bb - 1); shape.push(v); sum += v; }
      var pts = shape.map(function (v, k) { return [f.T * k / n, s.D * v / (sum / n) / f.T]; }), peak = Math.max.apply(null, pts.map(function (p) { return p[1]; }));
      var ym = Math.max(peak, SLEW[s.lvl]) * 1.15, ticksX = []; for (i = 0; i <= XM * 10 + 0.01; i += XM > 0.7 ? 2 : 1) ticksX.push(i / 10);
      var A = LR.axes(svg, W, Hh, { m: [12, 14, 40, 50], x: { d: [0, XM], ticks: ticksX, fmt: function (v) { return F(v * 1000, 0); }, label: 'Time since the start of the turn (ms)' }, y: { d: [0, ym], ticks: [0, Math.round(ym / 3 / 50) * 50, Math.round(ym * 2 / 3 / 50) * 50], label: 'Turn speed (deg/s)' } });
      svg.appendChild(h('path', { d: 'M' + A.X(0) + ' ' + A.Y(0) + 'L' + A.X(0) + ' ' + A.Y(SLEW[s.lvl]) + 'L' + A.X(Td) + ' ' + A.Y(SLEW[s.lvl]) + 'L' + A.X(Td) + ' ' + A.Y(0), class: 'ln st-s2' }));
      svg.appendChild(h('path', { d: LR.path(pts.map(function (p) { return [A.X(p[0]), A.Y(p[1])]; })), class: 'ln st-s1', style: 'stroke-width:3' }));
      LR.hit(svg, A.x0, A.y1, A.x1 - A.x0, A.y0 - A.y1, function () { return ['Turn of ' + F(s.D, 0) + ' deg', 'Fitted bot: ' + F(f.T * 1000, 0) + ' ms, peak ' + F(peak, 0) + ' deg/s', 'Dumb bot: ' + F(Td * 1000, 0) + ' ms at ' + SLEW[s.lvl] + ' deg/s']; }, null, 'Speed curves of the two bots');
      ro.set('w', F(f.w, 2) + ' deg'); ro.set('id', F(f.id, 2) + ' bits'); ro.set('t', F(f.T * 1000, 0) + ' ms'); ro.set('pk', F(peak, 0) + ' deg/s'); ro.set('dumb', F(Td * 1000, 0) + ' ms');
    });
    ctx.legend([{ c: 's1', label: 'Fitted bot: speeds up, peaks, slows down', kind: 'ln' }, { c: 's2', label: 'Dumb bot: constant speed', kind: 'ln' }]);
    ctx.slider({ label: 'Angle to turn', min: 2, max: 110, step: 1, value: s.D, unit: 'deg', on: function (v) { s.D = v; V.redraw(); } });
    ctx.slider({ label: 'Distance of the target', min: 3, max: 60, step: 1, value: s.dist, unit: 'm', on: function (v) { s.dist = v; V.redraw(); } });
    ctx.seg({ label: 'Aim point', options: [[0.34, 'Chest'], [0.16, 'Head']], value: s.rad, on: function (v) { s.rad = v; V.redraw(); } });
    ctx.seg({ label: 'Skill level', options: LEVEL_OPTS, value: s.lvl, on: function (v) { s.lvl = v; V.redraw(); } });
    /* a small hand test: time real clicks against the same law */
    var game = { n: 0, last: 0, px: 0, py: 0, rows: [] }, arena = h('div', { style: 'position:relative;height:170px;border:1px dashed var(--line);border-radius:8px;overflow:hidden;touch-action:manipulation' });
    var dotb = h('button', { type: 'button', 'aria-label': 'Target', style: 'position:absolute;border-radius:50%;border:2px solid var(--ink);background:var(--accent);padding:0;display:none' }), res = h('p', { class: 'cap', text: 'Hand test: 8 targets appear one after the other. Each press is timed.' });
    function place() { var w = arena.clientWidth || 300, size = 16 + Math.floor(Math.random() * 30), x = 6 + Math.random() * (w - size - 12), y = 6 + Math.random() * (170 - size - 12); dotb.style.width = dotb.style.height = size + 'px'; dotb.style.left = x + 'px'; dotb.style.top = y + 'px'; dotb.style.display = 'block'; var d = Math.hypot(x - game.px, y - game.py); game.cur = { id: Math.log(1 + d / size) / Math.LN2 }; game.px = x; game.py = y; game.last = performance.now(); }
    dotb.addEventListener('click', function () {
      ctx.touch(); var dt = (performance.now() - game.last) / 1000; if (game.n > 0) game.rows.push([game.cur.id, dt]); game.n++;
      if (game.n > 8) { dotb.style.display = 'none'; var mt = LR.mean(game.rows.map(function (r) { return r[1]; })), law = LR.mean(game.rows.map(function (r) { return a + b * r[0]; })); res.textContent = 'Measured: ' + F(mt * 1000, 0) + ' ms per target on average, at a mean difficulty of ' + F(LR.mean(game.rows.map(function (r) { return r[0]; })), 1) + ' bits. The law of the fitted bot gives ' + F(law * 1000, 0) + ' ms for the same targets. A click on a screen includes finding the target, so the hand is usually slower.'; game.n = 0; game.rows = []; } else place();
    });
    arena.appendChild(dotb); ctx.stage.appendChild(arena); ctx.stage.appendChild(res);
    ctx.button('Start the hand test', function () { game.n = 0; game.rows = []; game.px = 0; game.py = 0; res.textContent = 'Press each target as fast as possible.'; place(); }, 'go');
  });

  /* ---------- B5: staircase (toy) ---------- */
  LR.ride('bots-track', function (ctx) {
    var s = { speed: 41, fix: false }, velMatch = pv('trackingVelMatch', 0.7), lag = Math.max(0.05, pv('trackingLagSec', 0.1)), kTrig = pv('flickTrigPerDegS', 0.15);
    var ro = ctx.readouts([{ k: 'n', label: 'Flicks per second', hot: true }, { k: 'still', label: 'Share of time the view stands still' }, { k: 'err', label: 'Mean aim error' }, { k: 'trig', label: 'Flick threshold' }]);
    function sim() {
      var dt = 1 / 120, T = 3, aim = 0, v = 0, t = 0, out = [], flicks = 0, still = 0, pause = 0, fl = null, errSum = 0, trig = s.fix ? 5.2 + s.speed * kTrig : 5.2;
      for (; t < T; t += dt) {
        var tgt = s.speed * t, moved = 0;
        if (fl) { var stepA = fl.amt * dt / 0.06; aim += stepA; moved = stepA; fl.left -= dt; if (fl.left <= 0) { fl = null; if (!s.fix) { pause = 0.022; v = 0; } } if (s.fix) { v += (s.speed * velMatch - v) * dt / (lag + dt); aim += v * dt; } }
        else if (pause > 0) { pause -= dt; }
        else { v += (s.speed * velMatch - v) * dt / (lag + dt); aim += v * dt; moved = v * dt; if (tgt - aim > trig) { fl = { amt: (tgt - aim) * 0.96, left: 0.06 }; flicks++; } }
        if (Math.abs(moved) < 0.02) still += dt; errSum += Math.abs(tgt - aim) * dt; out.push([t, tgt, aim]);
      }
      return { pts: out, flicks: flicks / T, still: still / T, err: errSum / T, trig: trig };
    }
    var V = ctx.svg({ ratio: 0.5, min: 260, max: 340 }, function (svg, W, Hh) {
      var r = sim(), top = 12, mid = Hh * 0.6, bot = Hh - 36, x0 = 44, x1 = W - 12, X = function (t) { return x0 + (x1 - x0) * t / 3; }, ym = s.speed * 3, Y = function (v) { return mid - 8 - (mid - 8 - top) * v / ym; }, em = Math.max(8, r.trig * 1.25), E = function (v) { return bot - (bot - mid - 8) * Math.max(0, v) / em; };
      [0, 1, 2, 3].forEach(function (t) { LR.vline(svg, X(t), top, bot, 'st-grid'); LR.label(svg, X(t), bot + 15, t + ' s', '', 'middle'); });
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: mid - 8, y2: mid - 8, class: 'st-axis' })); svg.appendChild(h('line', { x1: x0, x2: x1, y1: bot, y2: bot, class: 'st-axis' }));
      svg.appendChild(h('path', { d: LR.path(r.pts.map(function (p) { return [X(p[0]), Y(p[1])]; })), class: 'ln st-ink', style: 'stroke-width:1.5;stroke-dasharray:5 4' }));
      svg.appendChild(h('path', { d: LR.path(r.pts.map(function (p) { return [X(p[0]), Y(p[2])]; })), class: 'ln st-s1', style: 'stroke-width:2.4' }));
      svg.appendChild(h('path', { d: LR.path(r.pts.map(function (p) { return [X(p[0]), E(p[1] - p[2])]; })), class: 'ln st-s2' }));
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: E(r.trig), y2: E(r.trig), class: 'st-ref' })); LR.label(svg, x1, E(r.trig) - 4, 'flick threshold ' + F(r.trig, 1) + ' deg', 't-ink', 'end');
      LR.label(svg, x0 + 6, top + 10, 'direction: target (dashed) and aim', 't-ink'); LR.label(svg, x0 + 6, mid + 6, 'aim error (deg)', 't-ink');
      LR.label(svg, x0 - 6, Y(ym) + 4, F(ym, 0), '', 'end'); LR.label(svg, x0 - 6, Y(0) + 4, '0', '', 'end'); LR.label(svg, x0 - 6, E(em) + 4, F(em, 0), '', 'end'); LR.label(svg, x0 - 6, E(0) + 4, '0', '', 'end');
      ro.set('n', F(r.flicks, 1)); ro.set('still', F(100 * r.still, 0) + ' %'); ro.set('err', F(r.err, 1) + ' deg'); ro.set('trig', F(r.trig, 1) + ' deg');
      ctx.say(s.fix ? 'With the fix the pursuit keeps running and flicks are rare. The aim follows the target in one line.' : 'Without the fix the aim stops after every flick and has to speed up again. The trace is a staircase.');
    });
    ctx.toggle({ label: 'Fix of 12-14 (candidate P)', value: false, on: function (v) { s.fix = v; V.redraw(); } });
    ctx.slider({ label: 'Speed of the target across the view', min: 5, max: 90, step: 1, value: s.speed, unit: 'deg/s', on: function (v) { s.speed = v; V.redraw(); } });
    ctx.button('Strafing enemy at 4.7 m (41 deg/s)', function () { s.speed = 41; V.redraw(); });
    ctx.legend([{ c: 'ink', label: 'Target', kind: 'dash' }, { c: 's1', label: 'Aim of the bot', kind: 'ln' }, { c: 's2', label: 'Aim error', kind: 'ln' }]);
  });

  /* ---------- B6: recoil (toy) ---------- */
  LR.ride('bots-recoil', function (ctx) {
    var s = { lag: pv('recoilLagSec', 0.115), gain: pv('recoilCompGain', 1.02) }, KICK = 0.5, GAP = 0.1, N = 12;
    var ro = ctx.readouts([{ k: 'pk', label: 'Highest climb', hot: true }, { k: 'end', label: 'Aim after the last shot' }, { k: 'n', label: 'Shots before the pull starts' }]);
    var V = ctx.svg({ ratio: 0.42, min: 220, max: 300 }, function (svg, W, Hh) {
      var T = N * GAP + 0.1, pts = [], dt = 0.004, off = 0, peak = 0, shots = [], t, next = 0, fired = 0;
      for (t = 0; t <= T; t += dt) { if (fired < N && t >= next) { off += KICK; shots.push([t, off]); fired++; next += GAP; } if (t > s.lag && t < N * GAP) off -= s.gain * (KICK / GAP) * dt; peak = Math.max(peak, off); pts.push([t, off]); }
      var lo = Math.min(0, Math.min.apply(null, pts.map(function (p) { return p[1]; }))), hi = Math.max(1.5, peak * 1.15);
      var A = LR.axes(svg, W, Hh, { m: [12, 14, 40, 46], x: { d: [0, T], ticks: [0, 0.2, 0.4, 0.6, 0.8, 1.0, 1.2], fmt: function (v) { return F(v, 1); }, label: 'Time since the first shot (s)' }, y: { d: [lo - 0.2, hi], ticks: [0, Math.round(hi / 2 * 10) / 10, Math.round(hi * 10) / 10], label: 'Aim above the target (deg)' } });
      svg.appendChild(h('line', { x1: A.x0, x2: A.x1, y1: A.Y(0), y2: A.Y(0), class: 'st-axis' }));
      LR.vline(svg, A.X(s.lag), A.y1, A.y0, 'st-ref'); LR.label(svg, A.X(s.lag) + 5, A.y1 + 10, 'the pull starts', 't-ink', 'start');
      svg.appendChild(h('path', { d: LR.path(pts.map(function (p) { return [A.X(p[0]), A.Y(p[1])]; })), class: 'ln st-s1' }));
      shots.forEach(function (p, i) { LR.dot(svg, A.X(p[0]), A.Y(p[1]), 4, 'f-s1'); LR.hit(svg, A.X(p[0]) - 9, A.y1, 18, A.y0 - A.y1, function () { return ['Shot ' + (i + 1), F(p[1], 2) + ' deg above the target']; }, null, 'Shot ' + (i + 1)); });
      ro.set('pk', F(peak, 2) + ' deg'); ro.set('end', F(pts[pts.length - 1][1], 2) + ' deg'); ro.set('n', String(Math.min(N, Math.floor(s.lag / GAP) + 1)));
    });
    var sl = ctx.slider({ label: 'Delay before the pull', min: 0, max: 0.3, step: 0.005, value: s.lag, dec: 3, unit: 's', on: function (v) { s.lag = v; V.redraw(); } });
    var sg = ctx.slider({ label: 'Strength of the pull (share of the climb)', min: 0, max: 1.3, step: 0.01, value: s.gain, dec: 2, on: function (v) { s.gain = v; V.redraw(); } });
    ctx.button('Fitted bot', function () { sl.set(pv('recoilLagSec', 0.115)); sg.set(pv('recoilCompGain', 1.02)); });
    ctx.button('Research bot', function () { sl.set(0.095); sg.set(0.56); });
    ctx.button('No control at all', function () { sg.set(0); });
  });

  /* ---------- B7: eight directions ---------- */
  LR.ride('bots-keys', function (ctx) {
    var HYS = pv('keyHysteresisDeg', 12), s = { ang: 20, sec: 0 }, NAMES = ['W', 'W + D', 'D', 'S + D', 'S', 'S + A', 'A', 'W + A'];
    var ro = ctx.readouts([{ k: 'a', label: 'Wanted direction' }, { k: 'k', label: 'Keys held', hot: true }, { k: 'm', label: 'Until the keys change' }]);
    function upd() { var c = s.sec * 45, diff = ((s.ang - c + 540) % 360) - 180; if (Math.abs(diff) > 22.5 + HYS) s.sec = Math.round(s.ang / 45) % 8; return 22.5 + HYS - Math.abs(((s.ang - s.sec * 45 + 540) % 360) - 180); }
    var cx = 0, cy = 0, R = 60;
    var V = ctx.canvas({ ratio: 0.5, min: 220, max: 280, drag: true, label: 'Direction dial of a bot with the WASD keys' }, function (g, W, H) {
      cx = W * 0.3; cy = H / 2; R = Math.min(W * 0.24, H * 0.4);
      for (var i = 0; i < 8; i++) { g.beginPath(); g.moveTo(cx, cy); g.arc(cx, cy, R, (i * 45 - 22.5 - 90) * RAD, (i * 45 + 22.5 - 90) * RAD); g.closePath(); g.fillStyle = i === s.sec ? LR.alpha(LR.c('s1'), 0.28) : LR.alpha(LR.c('ink'), i % 2 ? 0.03 : 0.07); g.fill(); }
      g.strokeStyle = LR.c('axis'); g.setLineDash([4, 4]); [-1, 1].forEach(function (k) { var a = (s.sec * 45 + k * (22.5 + HYS) - 90) * RAD; g.beginPath(); g.moveTo(cx, cy); g.lineTo(cx + R * 1.12 * Math.cos(a), cy + R * 1.12 * Math.sin(a)); g.stroke(); }); g.setLineDash([]);
      var a = (s.ang - 90) * RAD; g.strokeStyle = LR.c('ink'); g.lineWidth = 3; g.beginPath(); g.moveTo(cx, cy); g.lineTo(cx + R * Math.cos(a), cy + R * Math.sin(a)); g.stroke();
      g.beginPath(); g.arc(cx + R * Math.cos(a), cy + R * Math.sin(a), 8, 0, 6.283); g.fillStyle = LR.c('accent'); g.fill(); g.beginPath(); g.arc(cx, cy, 6, 0, 6.283); g.fillStyle = LR.c('s1'); g.fill();
      LR.txt(g, 'forward', cx, cy - R - 8, { size: 11, align: 'center' });
      var kx = W * 0.72, ky = H / 2, ks = Math.min(46, W * 0.11), held = NAMES[s.sec];
      [['W', 0, -1], ['A', -1, 0], ['S', 0, 0], ['D', 1, 0]].forEach(function (k) {
        var x = kx + k[1] * (ks + 6) - ks / 2, y = ky + k[2] * (ks + 6), on = held.indexOf(k[0]) >= 0;
        g.fillStyle = on ? LR.c('accent') : LR.c('panel'); g.strokeStyle = LR.c(on ? 'ink' : 'line'); g.lineWidth = 1.5; g.beginPath(); g.rect(x, y, ks, ks); g.fill(); g.stroke();
        LR.txt(g, k[0], x + ks / 2, y + ks / 2 + 6, { size: 16, w: 700, align: 'center', mono: true, c: on ? '#111' : LR.c('ink') });
      });
    });
    function show() { var m = upd(); ro.set('a', F(s.ang, 0) + ' deg'); ro.set('k', NAMES[s.sec]); ro.set('m', F(Math.max(0, m), 0) + ' deg more'); V.redraw(); }
    var sl = ctx.slider({ label: 'Wanted direction (0 is forward, 90 is right)', min: 0, max: 359, step: 1, value: s.ang, unit: 'deg', on: function (v) { s.ang = v; show(); } });
    function drag(p) { var a = Math.atan2(p.y - cy, p.x - cx) / RAD + 90; sl.set(Math.round((a + 360) % 360)); }
    V.pointer({ down: drag, move: function (p, e, down) { if (down) drag(p); } });
    show();
  });

  /* ---------- B8: the bots side by side ---------- */
  LR.ride('bots-types', function (ctx) {
    var BOTS = { res: 'RESEARCH', fit: 'TOKEY FIT', pro: 'PRO STYLE', dumb: 'DUMB' };
    var rm = pv('reactMu', -0.58);
    var ROWS = [
      ['Middle reaction time', { res: F(Math.exp(-0.92), 2) + ' s, varies', fit: F(Math.exp(rm), 2) + ' s, varies', pro: F(Math.exp(-1.28), 2) + ' s, varies', dumb: '0.24 s, always' }, 'The centre of the log-normal curve before the skill level is applied. The dumb bot has one fixed time per level.'],
      ['Start time of a flick (Fitts a)', { res: '0.088 s', fit: F(pv('fittsA', 0.06), 3) + ' s', pro: '0.056 s', dumb: 'no flick' }, 'The part of the flick time that does not depend on the target. The dumb bot turns at a constant 265 deg/s.'],
      ['Recoil pull, share of the climb', { res: '0.56', fit: F(pv('recoilCompGain', 1.02), 2), pro: '0.90', dumb: 'no recoil delay' }, 'How much of the expected climb the bot pulls down while aiming.'],
      ['Grenades per minute, base rate', { res: '0', fit: F(pv('grenadeRatePerMin', 6.45), 2), pro: '4.5', dumb: 'none' }, 'The fitted bot scales this rate by the state of the fight.'],
      ['Aims for the head', { res: 'by level, 6 to 34 %', fit: F(100 * pv('headshotProb', 0.05), 0) + ' %', pro: '26 %', dumb: 'by level' }, 'The player aims at the body almost always, and the fitted bot copies that.'],
      ['Trigger', { res: 'bursts by count', fit: 'timed taps and sprays by distance', pro: 'stops to shoot in 68 % of fights', dumb: 'bursts of 6, pause 0.19 s' }, 'The fitted bot holds the trigger for a time drawn from the player, and does not count bullets.'],
      ['Looking around', { res: 'smooth turns toward threats', fit: 'mouse-like pans in four measured styles', pro: 'as set in its preset', dumb: 'turns only toward targets' }, 'Outside a fight the fitted bot moves its view in separate pans, with pauses, toward the best sightline.'],
      ['Cover, flanking, sprint', { res: 'yes', fit: 'yes, flank after 3.2 s', pro: 'yes', dumb: 'none' }, 'The dumb bot walks straight at its target.'],
      ['Where the numbers come from', { res: 'published research', fit: 'recordings of the developer', pro: 'set by hand', dumb: 'constants in the code' }, 'Only TOKEY FIT is fitted to a person.']
    ];
    var st = { a: 'res', b: 'fit', row: 0 }, box = h('div', { class: 'tablewrap' }), note = h('div', { class: 'say', 'aria-live': 'polite' });
    function draw() {
      LR.clear(box);
      box.appendChild(h('table', null, h('thead', null, h('tr', null, h('th', { text: 'Trait' }), h('th', { text: BOTS[st.a] }), h('th', { text: BOTS[st.b] }))),
        h('tbody', null, ROWS.map(function (r, i) { return h('tr', { tabindex: 0, style: 'cursor:pointer' + (i === st.row ? ';background:var(--raised)' : ''), onclick: function () { st.row = i; ctx.touch(); draw(); }, onkeydown: function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); st.row = i; draw(); } } }, h('td', { text: r[0] }), h('td', { text: r[1][st.a] }), h('td', { text: r[1][st.b] })); }))));
      note.textContent = ROWS[st.row][0] + '. ' + ROWS[st.row][2];
    }
    ctx.stage.appendChild(box); ctx.stage.appendChild(note);
    var opts = Object.keys(BOTS).map(function (k) { return [k, BOTS[k]]; });
    ctx.seg({ label: 'Left column', options: opts, value: st.a, on: function (v) { st.a = v; draw(); } });
    ctx.seg({ label: 'Right column', options: opts, value: st.b, on: function (v) { st.b = v; draw(); } });
    draw();
  });

  /* ---------- B9: adaptive level ---------- */
  LR.ride('bots-adaptive', function (ctx) {
    var s = { tier: 2, win: 0, loss: 0, hist: [2], log: 'The level starts at 2.00, Hardened.' };
    var ro = ctx.readouts([{ k: 't', label: 'Level', hot: true }, { k: 'n', label: 'Closest fixed level' }, { k: 'st', label: 'Streak' }]);
    function bump(d, msg) { s.tier = LR.clamp(s.tier + d, 0, 4); s.hist.push(s.tier); if (s.hist.length > 40) s.hist.shift(); s.log = msg + ': ' + (d >= 0 ? '+' : '') + F(d, 3); V.redraw(); }
    var V = ctx.svg({ ratio: 0.34, min: 190, max: 240 }, function (svg, W, Hh) {
      var x0 = 16, x1 = W - 16, y = 46, X = function (v) { return x0 + (x1 - x0) * v / 4; };
      svg.appendChild(h('rect', { x: x0, y: y - 5, width: x1 - x0, height: 10, class: 'f-raised', rx: 5 }));
      LEVELS.forEach(function (n, i) { LR.vline(svg, X(i), y - 12, y + 12, 'st-axis'); LR.label(svg, X(i), y + 28, W > 460 ? n : n.slice(0, 3), '', i === 0 ? 'start' : i === 4 ? 'end' : 'middle'); });
      LR.dot(svg, X(s.tier), y, 9, 'f-s1'); LR.label(svg, X(s.tier), y - 18, F(s.tier, 2), 't-b', 'middle');
      var hy0 = Hh - 14, hy1 = y + 46, HX = function (i) { return x0 + (x1 - x0) * i / 39; }, HY = function (v) { return hy0 - (hy0 - hy1) * v / 4; };
      [0, 2, 4].forEach(function (v) { svg.appendChild(h('line', { x1: x0, x2: x1, y1: HY(v), y2: HY(v), class: 'st-grid' })); });
      svg.appendChild(h('path', { d: LR.path(s.hist.map(function (v, i) { return [HX(i), HY(v)]; })), class: 'ln st-s1' }));
      LR.dot(svg, HX(s.hist.length - 1), HY(s.tier), 4, 'f-s1'); LR.label(svg, x0, hy1 - 6, 'level after each event', '', 'start');
      ro.set('t', F(s.tier, 2)); ro.set('n', LEVELS[Math.round(s.tier)]); ro.set('st', s.win >= 2 ? s.win + ' kills in a row' : s.loss >= 2 ? s.loss + ' deaths in a row' : 'none');
      ctx.say(s.log);
    });
    ctx.button('Player kills a bot', function () { s.win++; s.loss = 0; bump(0.18 + (s.win >= 2 ? 0.10 : 0), 'Kill' + (s.win >= 2 ? ' in a streak' : '')); });
    ctx.button('Kill with a headshot', function () { s.win++; s.loss = 0; bump(0.18 + 0.09 + (s.win >= 2 ? 0.10 : 0), 'Headshot kill'); });
    ctx.button('Kill in under 0.75 s', function () { s.win++; s.loss = 0; bump(0.18 + 0.08 + (s.win >= 2 ? 0.10 : 0), 'Fast kill'); });
    ctx.button('Player dies', function () { s.loss++; s.win = 0; bump(-0.15 - (s.loss >= 2 ? 0.11 : 0), 'Death' + (s.loss >= 2 ? ' in a streak' : '')); });
    ctx.button('Dies after dealing under 35 damage', function () { s.loss++; s.win = 0; bump(-0.15 - 0.06 - (s.loss >= 2 ? 0.11 : 0), 'Death without a fight'); });
    ctx.button('Headshot that does not kill', function () { bump(0.055, 'Headshot hit'); });
    ctx.button('75 damage without a kill', function () { bump(0.04, 'Damage dealt'); });
    ctx.button('Accuracy under 13 %', function () { bump(-0.045, 'Low accuracy'); });
    ctx.button('Start over', function () { s.tier = 2; s.win = s.loss = 0; s.hist = [2]; s.log = 'The level starts at 2.00, Hardened.'; V.redraw(); });
  });

  /* ---------- B10: habits by event ---------- */
  var HABITS = [
    ['First view turn after a respawn', 's', 0.42, 0.12, 0.12, 0.40, 0.42], ['First step after a respawn', 's', 0.70, 0.22, 0.25, 0.70, 0.77], ['Throws per minute alive', '', 6.11, 3.90, 4.71, 5.82, 6.40],
    ['Throws per minute while firing at a visible enemy', '', 2.54, 4.74, 5.43, 2.49, 3.11], ['Throws per minute 0.5 to 1.5 s after the last shot', '', 12.86, 3.50, 6.17, 15.48, 10.15],
    ['Throws per minute in the first second after losing sight', '', 7.14, 3.00, 3.05, 6.07, 9.32], ['Share of throws with a second throw within 1.5 s', '', 0.39, 0, 0, 0.12, 0.18]
  ];
  LR.ride('bots-habits', function (ctx) {
    var sel = 0;
    var V = ctx.svg({ ratio: 0.9, min: 380, max: 460 }, function (svg, W, Hh) {
      var x0 = 14, x1 = W - 14, top = 8, rowH = (Hh - top - 6) / HABITS.length;
      HABITS.forEach(function (r, i) {
        var y = top + rowH * i, mx = Math.max(r[2], r[4], r[5], r[6]) * 1.12, X = function (v) { return x0 + (x1 - x0) * v / mx; }, ly = y + rowH * 0.66, u = r[1] ? ' ' + r[1] : '';
        if (i === sel) svg.appendChild(h('rect', { x: 0, y: y, width: W, height: rowH - 2, class: 'f-raised', rx: 4 }));
        LR.label(svg, x0, y + 15, r[0], 't-ink');
        svg.appendChild(h('line', { x1: x0, x2: x1, y1: ly, y2: ly, class: 'st-grid' }));
        svg.appendChild(h('line', { x1: X(r[3]) - (r[3] === r[4] ? 3 : 0), x2: X(r[4]) + (r[3] === r[4] ? 3 : 0), y1: ly, y2: ly, class: 'st-s2', style: 'stroke-width:7;stroke-linecap:round' }));
        LR.dot(svg, X(r[5]), ly, 5.5, 'f-s1'); LR.dot(svg, X(r[6]), ly, 5.5, 'f-s1');
        svg.appendChild(h('line', { x1: X(r[2]), x2: X(r[2]), y1: ly - 11, y2: ly + 11, class: 'st-ink', 'stroke-width': 2.5 }));
        LR.hit(svg, 0, y, W, rowH - 2, function () { return [r[0], 'Player: ' + F(r[2], 2) + u, 'Old profile: ' + (r[3] === r[4] ? F(r[3], 2) : F(r[3], 2) + ' to ' + F(r[4], 2)) + u, 'Candidate P: ' + F(r[5], 2) + ' and ' + F(r[6], 2) + u]; }, function () { sel = i; V.redraw(); }, r[0]);
      });
      var r = HABITS[sel], gapOld = Math.abs((r[3] + r[4]) / 2 - r[2]), gapNew = Math.abs((r[5] + r[6]) / 2 - r[2]);
      ctx.say(r[0] + ': the player ' + F(r[2], 2) + (r[1] ? ' ' + r[1] : '') + ', the old profile ' + (r[3] === r[4] ? F(r[3], 2) : F(r[3], 2) + ' to ' + F(r[4], 2)) + ', candidate P ' + F(r[5], 2) + ' and ' + F(r[6], 2) + '. The gap to the player went from ' + F(gapOld, 2) + ' to ' + F(gapNew, 2) + '.');
    });
    ctx.legend([{ c: 'ink', label: 'Player' }, { c: 's2', label: 'Bots with the old profile (range of benches)' }, { c: 's1', label: 'Candidate P (two benches)' }]);
    ctx.button('Next habit', function () { sel = (sel + 1) % HABITS.length; V.redraw(); });
    ctx.table([{ label: 'Habit' }, { label: 'Player', r: 1 }, { label: 'Old profile', r: 1 }, { label: 'Candidate P', r: 1 }], function () { return HABITS.map(function (r) { return [r[0], F(r[2], 2), r[3] === r[4] ? F(r[3], 2) : F(r[3], 2) + ' to ' + F(r[4], 2), F(r[5], 2) + ' and ' + F(r[6], 2)]; }); });
  });

  /* ---------- B11: grenade rate by state ---------- */
  LR.ride('bots-grenade', function (ctx) {
    var base = pv('grenadeRatePerMin', 6.45), lvl = 3;
    var ST = [['Firing at a visible enemy', pv('grenadeFiringScale', 0.33), 2.54], ['0.5 to 1.5 s after the last shot, enemy visible', pv('grenadeAfterShotScale', 3.5), 12.86], ['Enemy lost less than 1 s ago', pv('grenadeLostFreshScale', 2.6), 7.14], ['Enemy lost 1 to 3 s ago', pv('grenadeLostScale', 2.0), null], ['Sprinting', pv('grenadeSprintScale', 0.15), null], ['Any other moment', 1, null]];
    var ro = ctx.readouts([{ k: 'b', label: 'Base rate at this level', hot: true }, { k: 'p', label: 'Chance per check (every 0.45 s) in the busiest state' }]);
    var V = ctx.svg({ ratio: 0.6, min: 300, max: 360 }, function (svg, W, Hh) {
      var b = LR.clamp(base * LR.lerp(0.35, 1.45, lvl / 4), 0.2, 11.5), mx = Math.max(16, b * 3.6), x0 = 14, x1 = W - 60, top = 6, rowH = (Hh - top - 26) / ST.length, X = function (v) { return x0 + (x1 - x0) * Math.min(v, mx) / mx; };
      ST.forEach(function (r, i) {
        var y = top + rowH * i, by = y + rowH * 0.62, v = b * r[1];
        LR.label(svg, x0, y + 14, r[0] + '  (x ' + F(r[1], 2) + ')', 't-ink');
        svg.appendChild(h('rect', { x: x0, y: by - 6, width: Math.max(2, X(v) - x0), height: 12, class: 'f-s1', rx: 3 }));
        LR.label(svg, X(v) + 6, by + 4, F(v, 1), 't-b', 'start');
        if (r[2] != null) { svg.appendChild(h('line', { x1: X(r[2]), x2: X(r[2]), y1: by - 11, y2: by + 11, class: 'st-ink', 'stroke-width': 2.5 })); }
        LR.hit(svg, 0, y, W, rowH, function () { return [r[0], 'Bot: ' + F(v, 2) + ' throws per minute', r[2] != null ? 'Player, measured: ' + F(r[2], 2) : 'No measured value of the player for this state']; }, null, r[0]);
      });
      LR.label(svg, (x0 + x1) / 2, Hh - 6, 'Throws per minute while in this state', '', 'middle');
      ro.set('b', F(b, 2) + ' per minute'); ro.set('p', F(100 * b * Math.max.apply(null, ST.map(function (r) { return r[1]; })) * 0.45 / 60, 1) + ' %');
    });
    ctx.seg({ label: 'Skill level', options: LEVEL_OPTS, value: lvl, on: function (v) { lvl = v; V.redraw(); } });
    ctx.legend([{ c: 's1', label: 'Fitted bot, rule' }, { c: 'ink', label: 'Player, measured (tick)' }]);
  });

  /* ---------- B12: profile explorer ---------- */
  LR.ride('bots-knobs', function (ctx) {
    var knobs = (PR.knobs || []).slice().sort(function (a, b) { return a[0] < b[0] ? -1 : 1; }), q = '', mode = 'all';
    var box = h('div', { class: 'tablewrap', style: 'max-height:340px;overflow-y:auto' }), ro = ctx.readouts([{ k: 'n', label: 'Entries shown', hot: true }, { k: 'c', label: 'Changed since v3i27' }, { k: 'nw', label: 'New since v3i27' }]);
    function draw() {
      var rows = knobs.filter(function (k) { return (!q || k[0].toLowerCase().indexOf(q) >= 0) && (mode === 'all' || (mode === 'chg' && k[2] != null) || (mode === 'new' && k[3])); });
      LR.clear(box);
      box.appendChild(h('table', null, h('thead', null, h('tr', null, h('th', { text: 'Entry' }), h('th', { class: 'r', text: 'Value' }), h('th', { class: 'r', text: 'In v3i27' }))),
        h('tbody', null, rows.map(function (k) { return h('tr', null, h('td', null, h('code', { text: k[0] })), h('td', { class: 'r', text: String(k[1]) }), h('td', { class: 'r', text: k[3] ? 'new' : k[2] != null ? String(k[2]) : 'same' })); }))));
      if (!rows.length) box.appendChild(h('p', { class: 'cap', style: 'padding:10px', text: 'No entry matches.' }));
      ro.set('n', rows.length + ' of ' + knobs.length); ro.set('c', String(knobs.filter(function (k) { return k[2] != null; }).length)); ro.set('nw', String(knobs.filter(function (k) { return k[3]; }).length));
    }
    ctx.stage.appendChild(box);
    LR.textField(ctx, 'Search by name', 'for example grenade, flick, spawn', function (v) { q = v.trim().toLowerCase(); draw(); });
    ctx.seg({ label: 'Show', options: [['all', 'All'], ['chg', 'Changed'], ['new', 'New']], value: mode, on: function (v) { mode = v; draw(); } });
    draw();
  });
})();
