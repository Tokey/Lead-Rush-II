/* Maps zone. Map sizes, seeds and suns are from LR2MapBuilder*.cs and SaltworksConfig.asset; the minimaps are the game's own textures. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  function F(v, d) { return LR.fmt(v, d == null ? 1 : d); }
  var MAPS = [
    { id: 'Saltworks', name: 'Saltworks', w: 54, d: 46, seed: 1717, sun: [14, 14000, 3900], sky: 'citrus_orchard_road_puresky' },
    { id: 'Deadsector', name: 'Deadsector', w: 56, d: 56, seed: 4021, sun: [25, 20000, 4300], sky: 'overcast_soil_puresky' },
    { id: 'Foundry', name: 'Foundry', w: 56, d: 56, seed: 7042, sun: [34, 24000, 4300], sky: 'autumn_field_puresky' },
    { id: 'TestRange', name: 'Blackline', w: 60, d: 60, seed: 1001, sun: [46, 28000, 6200], sky: 'kloofendal_48d_partly_cloudy_puresky' },
    { id: 'AimLab', name: 'Aim Lab', w: 32, d: 38, seed: 2026, sun: [52, 32000, 6200], sky: 'kloofendal_48d_partly_cloudy_puresky' }
  ];
  function mapOf(id) { return MAPS.filter(function (m) { return m.id === id; })[0]; }
  var MAP_OPTS = MAPS.map(function (m) { return [m.id, m.name]; });
  function rng(seed) { var a = seed >>> 0; return function () { a = (a + 0x6D2B79F5) >>> 0; var t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }

  /* ---------- M1: map explorer with a measuring line ---------- */
  LR.ride('maps-explorer', function (ctx) {
    var cur = 'Saltworks', A = null, B = null, geo = null;
    var ak = (LR.data.weapons || []).filter(function (w) { return w.id === 'WD_AK12'; })[0];
    function akDmg(d) { if (!ak) return null; for (var i = 0; i < ak.steps.length; i++) if (d <= ak.steps[i][0]) return ak.steps[i][1]; return null; }
    var ro = ctx.readouts([{ k: 'd', label: 'Length of the line', hot: true }, { k: 'run', label: 'On foot: walking, sprinting' }, { k: 'snd', label: 'A shot is heard after' }, { k: 'dmg', label: 'AK-12 body hit at this range' }]);
    var facts = h('p', { class: 'cap' });
    var V = ctx.canvas({ ratio: 0.82, min: 280, max: 560, drag: true, label: 'Minimap with a measuring line' }, function (g, W, H) {
      var m = mapOf(cur), img = document.getElementById('mm-' + cur), wm = m.w + 6, dm = m.d + 6;
      var s = Math.min((W - 16) / wm, (H - 16) / dm), ox = (W - wm * s) / 2, oy = (H - dm * s) / 2;
      geo = { s: s, ox: ox, oy: oy, wm: wm, dm: dm };
      g.fillStyle = '#14181a'; g.fillRect(ox, oy, wm * s, dm * s);
      if (img && img.complete && img.naturalWidth) g.drawImage(img, ox, oy, wm * s, dm * s); else if (img) img.addEventListener('load', V.redraw, { once: true });
      g.strokeStyle = LR.c('accent'); g.lineWidth = 1.5; g.setLineDash([7, 5]); g.strokeRect(ox + 3 * s, oy + 3 * s, m.w * s, m.d * s); g.setLineDash([]);
      /* scale bar */
      var bx = ox + 10, by = oy + dm * s - 12; g.strokeStyle = '#ffffff'; g.lineWidth = 3; g.beginPath(); g.moveTo(bx, by); g.lineTo(bx + 10 * s, by); g.stroke();
      LR.txt(g, '10 m', bx + 10 * s + 6, by + 4, { size: 12, w: 600, c: '#ffffff' });
      if (A && B) {
        var ax = ox + A.x * s, ay = oy + A.y * s, bx2 = ox + B.x * s, by2 = oy + B.y * s;
        g.strokeStyle = '#ffffff'; g.lineWidth = 4; g.beginPath(); g.moveTo(ax, ay); g.lineTo(bx2, by2); g.stroke();
        g.strokeStyle = LR.c('s1'); g.lineWidth = 2; g.beginPath(); g.moveTo(ax, ay); g.lineTo(bx2, by2); g.stroke();
        [[ax, ay], [bx2, by2]].forEach(function (p) { g.beginPath(); g.arc(p[0], p[1], 6, 0, 6.283); g.fillStyle = LR.c('s1'); g.fill(); g.lineWidth = 2; g.strokeStyle = '#ffffff'; g.stroke(); });
      }
    });
    function show() {
      var m = mapOf(cur);
      facts.textContent = m.name + ': playable area ' + m.w + ' m x ' + m.d + ' m, seed ' + m.seed + ', sun ' + m.sun[0] + ' deg above the horizon, sky photograph "' + m.sky + '".';
      if (A && B) {
        var d = Math.hypot(A.x - B.x, A.y - B.y), dm = akDmg(d);
        ro.set('d', F(d, 1) + ' m'); ro.set('run', F(d / 3.5, 1) + ' s, ' + F(d / 6.1, 1) + ' s'); ro.set('snd', F(d / 343 * 1000, 0) + ' ms' + (d > 70 ? ' (bots: not heard)' : ''));
        ro.set('dmg', dm == null ? 'n/a' : F(dm, 1));
      } else { ro.set('d', 'drag a line'); ro.set('run', ''); ro.set('snd', ''); ro.set('dmg', ''); }
      V.redraw();
    }
    function toWorld(p) { return { x: LR.clamp((p.x - geo.ox) / geo.s, 0, geo.wm), y: LR.clamp((p.y - geo.oy) / geo.s, 0, geo.dm) }; }
    V.pointer({ down: function (p) { if (!geo) return; A = toWorld(p); B = toWorld(p); show(); }, move: function (p, e, down) { if (down && geo && A) { B = toWorld(p); show(); } } });
    ctx.stage.appendChild(facts);
    ctx.seg({ label: 'Map', options: MAP_OPTS, value: cur, on: function (v) { cur = v; A = B = null; show(); } });
    ctx.button('Corner to corner', function () { var m = mapOf(cur); A = { x: 3, y: 3 }; B = { x: m.w + 3, y: m.d + 3 }; show(); });
    ctx.button('Across the middle', function () { var m = mapOf(cur); A = { x: 3, y: m.d / 2 + 3 }; B = { x: m.w + 3, y: m.d / 2 + 3 }; show(); });
    ctx.table([{ label: 'Map' }, { label: 'Width (m)', r: 1 }, { label: 'Depth (m)', r: 1 }, { label: 'Diagonal (m)', r: 1 }, { label: 'Seed', r: 1 }], function () { return MAPS.map(function (m) { return [m.name, String(m.w), String(m.d), F(Math.hypot(m.w, m.d), 1), String(m.seed)]; }); });
    show();
  });

  /* ---------- M2: seed and fingerprint (toy) ---------- */
  LR.ride('maps-seed', function (ctx) {
    var GW = 26, GH = 15, st = { seed: 1717, skin: 0, nudged: false }, blocks = [];
    function gen() {
      var r = rng(st.seed), out = [], tries = 0;
      while (out.length < 20 && tries++ < 400) {
        var w = 1 + Math.floor(r() * 4), hh = 1 + Math.floor(r() * 3), x = 1 + Math.floor(r() * (GW - w - 1)), y = 1 + Math.floor(r() * (GH - hh - 1)), tall = r() < 0.4;
        if ((x < 4 && y < 4) || (x + w > GW - 4 && y + hh > GH - 4)) continue;
        if (out.some(function (b) { return x < b[0] + b[2] + 1 && x + w + 1 > b[0] && y < b[1] + b[3] + 1 && y + hh + 1 > b[1]; })) continue;
        out.push([x, y, w, hh, tall ? 1 : 0]);
      }
      blocks = out; st.nudged = false;
    }
    function print() { var hsh = 2166136261; blocks.forEach(function (b) { b.forEach(function (v) { hsh ^= v + 31; hsh = Math.imul(hsh, 16777619) >>> 0; }); }); return ('0000000' + hsh.toString(16)).slice(-8).toUpperCase(); }
    var base = '';
    var ro = ctx.readouts([{ k: 'fp', label: 'Gameplay fingerprint', hot: true }, { k: 'same', label: 'Against the map as generated' }, { k: 'n', label: 'Pieces of cover' }]);
    var V = ctx.svg({ ratio: GH / GW, min: 200, max: 380 }, function (svg, W, Hh) {
      var c = Math.min(W / GW, Hh / GH), ox = (W - GW * c) / 2, oy = (Hh - GH * c) / 2;
      svg.appendChild(h('rect', { x: ox, y: oy, width: GW * c, height: GH * c, class: st.skin ? 'f-raised' : 'f-panel', rx: 4 }));
      for (var i = 1; i < GW; i++) LR.vline(svg, ox + i * c, oy, oy + GH * c, 'st-grid');
      blocks.forEach(function (b, i) {
        var r = h('rect', { x: ox + b[0] * c + 1, y: oy + b[1] * c + 1, width: b[2] * c - 2, height: b[3] * c - 2, rx: st.skin ? 1 : 5, class: st.skin ? (b[4] ? 'f-s6' : 'f-s1') : (b[4] ? 'f-s4' : 'f-s2'), opacity: b[4] ? 0.95 : 0.6 });
        if (st.skin) { r.setAttribute('stroke', 'currentColor'); r.setAttribute('stroke-width', 1.2); r.setAttribute('stroke-dasharray', '3 2'); }
        svg.appendChild(r);
        LR.hit(svg, ox + b[0] * c, oy + b[1] * c, b[2] * c, b[3] * c, function () { return ['Cover piece ' + (i + 1), b[2] + ' x ' + b[3] + ' cells, ' + (b[4] ? 'tall (blocks the view)' : 'low (crouch height)')]; }, null, 'Cover piece ' + (i + 1));
      });
      LR.dot(svg, ox + 2 * c, oy + 2 * c, 6, 'f-ink'); LR.label(svg, ox + 2 * c + 10, oy + 2 * c + 4, 'spawn A', 't-ink');
      LR.dot(svg, ox + (GW - 2) * c, oy + (GH - 2) * c, 6, 'f-ink'); LR.label(svg, ox + (GW - 2) * c - 10, oy + (GH - 2) * c + 4, 'spawn B', 't-ink', 'end');
    });
    function show() {
      var fp = print();
      ro.set('fp', fp); ro.set('same', fp === base ? '0 differing lines' : 'the layout differs'); ro.set('n', String(blocks.length));
      ctx.say(st.nudged ? 'One crate moved by one cell. The fingerprint changed, so matches on this map would no longer be comparable with earlier ones.' : st.skin ? 'New textures and shapes, same colliders. The fingerprint is unchanged.' : 'The seed decides where every piece of cover stands.');
      V.redraw();
    }
    function regen() { gen(); base = print(); show(); }
    var sl = ctx.slider({ label: 'Seed', min: 1, max: 9999, step: 1, value: st.seed, on: function (v) { st.seed = v; regen(); } });
    ctx.button('Next seed', function () { sl.set(st.seed % 9999 + 1); });
    ctx.toggle({ label: 'New look', value: false, on: function (v) { st.skin = v ? 1 : 0; show(); } });
    ctx.button('Nudge one crate', function () { if (!blocks.length) return; var b = blocks[st.seed % blocks.length]; b[0] = b[0] + 1 < GW - b[2] ? b[0] + 1 : b[0] - 1; st.nudged = true; show(); });
    ctx.button('Rebuild', function () { regen(); });
    regen();
  });

  /* ---------- M3: stuck-spot audit (toy with the game's move limits) ---------- */
  LR.ride('maps-stuck', function (ctx) {
    var GW = 16, GH = 10, SP = 1 * GW + 1, brush = 1.0, grid = [], res = null;
    var KIND = [[0, 'Floor'], [0.4, 'Step 0.4 m'], [1.0, 'Crate 1.0 m'], [2.5, 'Wall 2.5 m'], [-1.5, 'Pit 1.5 m'], [-2.5, 'Pit 2.5 m']];
    function blank() { grid = []; for (var i = 0; i < GW * GH; i++) grid.push(0); }
    function set(x, y, v) { if (x >= 0 && y >= 0 && x < GW && y < GH && y * GW + x !== SP) grid[y * GW + x] = v; }
    function preset(n) {
      blank();
      if (n === 'dumpster') { for (var x = 6; x <= 9; x++) for (var y = 3; y <= 6; y++) set(x, y, (x === 6 || x === 9 || y === 3 || y === 6) ? 1.0 : 0); set(12, 2, -2.5); set(12, 3, -2.5); set(3, 7, 0.4); set(4, 7, 1.0); }
      else if (n === 'trench') { for (var a = 2; a <= 13; a++) { set(a, 4, -1.5); set(a, 5, -1.5); } set(7, 4, -2.5); set(8, 4, -2.5); set(7, 5, -2.5); set(8, 5, -2.5); set(5, 8, 2.5); set(6, 8, 2.5); }
      else if (n === 'clean') { set(5, 3, 1.0); set(5, 4, 1.0); set(10, 6, 2.5); set(11, 6, 2.5); set(8, 2, 0.4); }
    }
    function audit() {
      var n = GW * GH, fwdAll = [], fwdWalk = [], i;
      for (i = 0; i < n; i++) { fwdAll.push([]); fwdWalk.push([]); }
      for (i = 0; i < n; i++) {
        var x = i % GW, y = (i - x) / GW;
        [[1, 0], [-1, 0], [0, 1], [0, -1]].forEach(function (d) {
          var nx = x + d[0], ny = y + d[1]; if (nx < 0 || ny < 0 || nx >= GW || ny >= GH) return;
          var j = ny * GW + nx, dh = grid[j] - grid[i];
          if (dh <= 0.42) { fwdAll[i].push(j); fwdWalk[i].push(j); } else if (dh <= 1.85) fwdAll[i].push(j);
        });
      }
      function bfs(adj, start) { var seen = {}, q = [start]; seen[start] = 1; while (q.length) { var c = q.shift(); adj[c].forEach(function (k) { if (!seen[k]) { seen[k] = 1; q.push(k); } }); } return seen; }
      function rev(adj) { var r = []; for (var k = 0; k < n; k++) r.push([]); adj.forEach(function (l, a) { l.forEach(function (b) { r[b].push(a); }); }); return r; }
      var reach = bfs(fwdAll, SP), backAll = bfs(rev(fwdAll), SP), backWalk = bfs(rev(fwdWalk), SP), out = { cls: [], traps: 0, jumps: 0, reach: 0 };
      for (i = 0; i < n; i++) {
        var c = 'none';
        if (reach[i]) { out.reach++; if (!backAll[i]) { c = 'trap'; out.traps++; } else if (!backWalk[i]) { c = 'jump'; out.jumps++; } else c = 'ok'; }
        out.cls.push(c);
      }
      res = out;
    }
    preset('dumpster'); audit();
    var ro = ctx.readouts([{ k: 'r', label: 'Places a soldier can reach' }, { k: 't', label: 'Traps', hot: true }, { k: 'j', label: 'Jump-outs' }]);
    var cell = 20, ox = 0, oy = 0;
    var V = ctx.canvas({ ratio: GH / GW, min: 200, max: 420, drag: true, label: 'Floor grid of the stuck-spot audit' }, function (g, W, H) {
      cell = Math.min(W / GW, H / GH); ox = (W - GW * cell) / 2; oy = (H - GH * cell) / 2;
      for (var i = 0; i < GW * GH; i++) {
        var x = i % GW, y = (i - x) / GW, v = grid[i], c = res.cls[i];
        g.fillStyle = c === 'trap' ? LR.c('bad') : c === 'jump' ? LR.c('warn') : c === 'ok' ? LR.c('raised') : LR.c('bg');
        g.fillRect(ox + x * cell + 1, oy + y * cell + 1, cell - 2, cell - 2);
        if (v !== 0) {
          g.strokeStyle = LR.c('ink'); g.lineWidth = v > 1.85 ? 3 : 1.4; if (v < 0) g.setLineDash([3, 3]);
          g.strokeRect(ox + x * cell + 3.5, oy + y * cell + 3.5, cell - 7, cell - 7); g.setLineDash([]);
          if (cell > 26) LR.txt(g, (v > 0 ? '+' : '') + v, ox + x * cell + cell / 2, oy + y * cell + cell / 2 + 4, { align: 'center', size: 10.5, mono: true, c: c === 'trap' || c === 'jump' ? '#101010' : LR.c('ink') });
        }
        if (i === SP) LR.txt(g, 'S', ox + x * cell + cell / 2, oy + y * cell + cell / 2 + 5, { align: 'center', size: 14, w: 700, c: LR.c('accent') });
      }
    });
    function show() { audit(); ro.set('r', String(res.reach)); ro.set('t', String(res.traps)); ro.set('j', String(res.jumps)); ctx.say(res.traps ? 'Red places can be entered and never left. In the game these were hollow props and deep gaps.' : res.jumps ? 'Yellow places need a climb on the way back. A person gets out, a bot does not.' : 'No trap and no jump-out: every reachable place has a walked way back to the spawn.'); V.redraw(); }
    function paint(p) { var x = Math.floor((p.x - ox) / cell), y = Math.floor((p.y - oy) / cell); if (x < 0 || y < 0 || x >= GW || y >= GH) return; set(x, y, brush); show(); }
    V.pointer({ down: paint, move: function (p, e, down) { if (down) paint(p); } });
    ctx.seg({ label: 'Brush', options: KIND, value: brush, on: function (v) { brush = v; } });
    ctx.button('Hollow prop and deep gap', function () { preset('dumpster'); show(); });
    ctx.button('Trench', function () { preset('trench'); show(); });
    ctx.button('Close traps', function () { for (var i = 0; i < grid.length; i++) if (res.cls[i] === 'trap' || res.cls[i] === 'jump') grid[i] = 2.5; show(); });
    ctx.button('Clear', function () { blank(); show(); });
    ctx.legend([{ c: 'raised', label: 'Reachable, with a walked way back' }, { c: 'warn', label: 'Jump-out (requires a climb)' }, { c: 'bad', label: 'Trap (no exit)' }]);
    preset('dumpster'); show();
  });

  /* ---------- M4: the sun of each map ---------- */
  LR.ride('maps-sun', function (ctx) {
    var cur = 'Saltworks';
    function kelvin(k) { var t = k / 100, r, g, b; r = t <= 66 ? 255 : 329.698727446 * Math.pow(t - 60, -0.1332047592); g = t <= 66 ? 99.4708025861 * Math.log(t) - 161.1195681661 : 288.1221695283 * Math.pow(t - 60, -0.0755148492); b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.log(t - 10) - 305.0447927307; function c(v) { return Math.round(LR.clamp(v, 0, 255)); } return 'rgb(' + c(r) + ',' + c(g) + ',' + c(b) + ')'; }
    var ro = ctx.readouts([{ k: 'e', label: 'Sun above the horizon' }, { k: 's', label: 'Shadow of a soldier 1.8 m tall', hot: true }, { k: 'l', label: 'Brightness' }, { k: 'k', label: 'Colour temperature' }]);
    var V = ctx.svg({ ratio: 0.42, min: 200, max: 260 }, function (svg, W, Hh) {
      var m = mapOf(cur), e = m.sun[0] * Math.PI / 180, gy = Hh - 34, px = W * 0.72, sc = Math.min((W * 0.66) / 8, (gy - 30) / 3.6), sh = 1.8 / Math.tan(e);
      svg.appendChild(h('line', { x1: 8, x2: W - 8, y1: gy, y2: gy, class: 'st-axis' }));
      svg.appendChild(h('rect', { x: px - sh * sc, y: gy + 2, width: sh * sc, height: 7, class: 'f-ink', opacity: 0.55, rx: 2 }));
      LR.label(svg, px - sh * sc / 2, gy + 26, F(sh, 1) + ' m', 't-b', 'middle');
      svg.appendChild(h('rect', { x: px - 5, y: gy - 1.8 * sc, width: 10, height: 1.8 * sc, class: 'f-s1', rx: 4 }));
      LR.label(svg, px + 12, gy - 1.8 * sc + 10, '1.8 m', 't-ink');
      var L = Math.min(W, 2 * Hh), sx = px + Math.cos(e) * L, sy = gy - 1.8 * sc - Math.sin(e) * L, k = 1;
      if (sx > W - 26) k = Math.min(k, (W - 26 - px) / (sx - px)); if (sy < 22) k = Math.min(k, (gy - 1.8 * sc - 22) / (gy - 1.8 * sc - sy));
      sx = px + (sx - px) * k; sy = gy - 1.8 * sc + (sy - (gy - 1.8 * sc)) * k;
      svg.appendChild(h('line', { x1: sx, y1: sy, x2: px - sh * sc, y2: gy, class: 'st-ref' }));
      var sun = h('circle', { cx: sx, cy: sy, r: 13, stroke: 'currentColor', 'stroke-width': 1 }); sun.style.fill = kelvin(m.sun[2]); svg.appendChild(sun);
      ro.set('e', m.sun[0] + ' deg'); ro.set('s', F(sh, 1) + ' m'); ro.set('l', F(m.sun[1], 0) + ' lux'); ro.set('k', F(m.sun[2], 0) + ' K');
    });
    ctx.seg({ label: 'Map', options: MAP_OPTS, value: cur, on: function (v) { cur = v; V.redraw(); } });
    ctx.table([{ label: 'Map' }, { label: 'Sun height (deg)', r: 1 }, { label: 'Shadow of 1.8 m (m)', r: 1 }, { label: 'Brightness (lux)', r: 1 }, { label: 'Colour (K)', r: 1 }], function () { return MAPS.map(function (m) { return [m.name, String(m.sun[0]), F(1.8 / Math.tan(m.sun[0] * Math.PI / 180), 1), F(m.sun[1], 0), F(m.sun[2], 0)]; }); });
  });

  /* ---------- M5: performance governor ---------- */
  LR.ride('maps-governor', function (ctx) {
    var WIN = 40, s = { load: 1.0, tier: 0, over: 0, under: 0, t: 0, hist: [], rt: true, off: false };
    var TH = [1.30, 1.50, 1.75], HOLD = [4.0, 4.5, 5.0];
    var ro = ctx.readouts([{ k: 'tier', label: 'Step', hot: true }, { k: 'rs', label: 'Render scale' }, { k: 'rt', label: 'Ray tracing' }, { k: 'q', label: 'Quality preset' }, { k: 'cnt', label: 'Timer' }]);
    function need() { return s.rt && !s.off ? (s.load > 1.6 ? 1.5 : 4.0) : HOLD[s.tier]; }
    function step(dt) {
      s.t += dt;
      var moved = false;
      var dxr = s.rt && !s.off, th = dxr ? TH[0] : TH[s.tier];
      if ((dxr || s.tier < 3) && s.load > th) { s.over += dt; s.under = 0; if (s.over >= need()) { s.over = 0; if (dxr) { s.off = true; ctx.say('Ray tracing is off and stays off.'); } else { s.tier++; moved = true; } } }
      else { s.over = 0; if (s.tier > 0 && s.load < 0.82) { s.under += dt; if (s.under >= 8) { s.under = 0; s.tier--; moved = true; } } else s.under = 0; }
      s.hist.push([s.t, s.load, s.tier]); while (s.hist.length && s.t - s.hist[0][0] > WIN) s.hist.shift();
      if (moved) ctx.say(s.tier === 0 ? 'Back to full quality.' : 'Step ' + s.tier + ' is active.');
    }
    var V = ctx.canvas({ ratio: 0.42, min: 220, max: 300, label: 'Frame time against the target over the last 40 seconds' }, function (g, W, H) {
      var x0 = 44, x1 = W - 12, y0 = H - 24, y1 = 10, X = function (t) { return x1 - (s.t - t) / WIN * (x1 - x0); }, Y = function (v) { return y0 - (v - 0.5) / 1.8 * (y0 - y1); };
      [[0.82, 'step back below 0.82'], [1.30, 'step 1 above 1.30'], [1.50, 'step 2 above 1.50'], [1.75, 'step 3 above 1.75']].forEach(function (r, i) {
        var act = (i === 0 && s.tier > 0) || i - 1 === s.tier;
        g.strokeStyle = LR.c(act ? 'ink' : 'axis'); g.lineWidth = act ? 1.6 : 1; g.setLineDash([5, 4]); g.beginPath(); g.moveTo(x0, Y(r[0])); g.lineTo(x1, Y(r[0])); g.stroke(); g.setLineDash([]);
        LR.txt(g, r[1], x0 + 4, Y(r[0]) - 4, { size: 11, c: LR.c(act ? 'ink' : 'muted') });
      });
      [0.5, 1.0, 1.5, 2.0].forEach(function (v) { LR.txt(g, F(v, 1) + ' x', x0 - 6, Y(v) + 4, { size: 11, align: 'right' }); });
      g.strokeStyle = LR.c('s1'); g.lineWidth = 2.2; g.beginPath(); s.hist.forEach(function (r, i) { if (i) g.lineTo(X(r[0]), Y(r[1])); else g.moveTo(X(r[0]), Y(r[1])); }); g.stroke();
      /* tier strip */
      s.hist.forEach(function (r, i) { if (!i) return; var a = X(s.hist[i - 1][0]); g.fillStyle = r[2] ? LR.alpha(LR.c('s2'), 0.25 + 0.22 * r[2]) : 'transparent'; g.fillRect(a, y0 + 4, Math.max(1, X(r[0]) - a + 0.5), 7); });
      LR.txt(g, 'steps taken', x0 - 6, y0 + 12, { size: 10.5, align: 'right' }); LR.txt(g, 'now', x1, H - 2, { size: 11, align: 'right' });
    });
    function show() {
      var scale = [1, 0.85, 0.75, 0.67][s.tier];
      ro.set('tier', String(s.tier)); ro.set('rs', F(scale, 2)); ro.set('rt', !s.rt ? 'not chosen' : s.off ? 'held off' : 'on');
      ro.set('q', s.tier >= 3 ? 'one step lower' : 'as set');
      ro.set('cnt', s.over > 0 ? 'over for ' + F(s.over, 1) + ' of ' + F(need(), 1) + ' s' : s.under > 0 ? 'under for ' + F(s.under, 1) + ' of 8.0 s' : 'idle');
      V.redraw();
    }
    ctx.loop(function (dt) { step(dt); show(); });
    var sl = ctx.slider({ label: 'Frame time as a multiple of the target', min: 0.6, max: 2.2, step: 0.01, value: s.load, dec: 2, unit: 'x', on: function (v) { s.load = v; } });
    ctx.button('Heavy scene (1.9 x)', function () { sl.set(1.9); });
    ctx.button('Slightly slow (1.4 x)', function () { sl.set(1.4); });
    ctx.button('Light scene (0.7 x)', function () { sl.set(0.7); });
    ctx.toggle({ label: 'Ray tracing is set to on', value: true, on: function (v) { s.rt = v; s.off = false; } });
    ctx.button('Skip 5 s', function () { for (var i = 0; i < 100; i++) step(0.05); show(); });
    show();
  });

  /* ---------- M6: weather cycle ---------- */
  LR.ride('maps-weather', function (ctx) {
    var P = [{ n: 'Clear dusk', sky: [228, 150, 96], rain: 0, fog: 0.06, bolt: 0 }, { n: 'Overcast', sky: [120, 128, 136], rain: 0, fog: 0.2, bolt: 0 }, { n: 'Drizzle', sky: [98, 108, 118], rain: 0.3, fog: 0.26, bolt: 0 }, { n: 'Thunderstorm', sky: [52, 58, 70], rain: 1, fog: 0.34, bolt: 1 }, { n: 'Fog', sky: [150, 154, 156], rain: 0, fog: 0.8, bolt: 0 }];
    var s = { from: 0, to: 0, blend: 1, next: 0, t: 0, flash: 0, speed: 20, drops: [] }, r = rng(77);
    function hold() { return 70 + r() * 80; }
    s.next = hold();
    for (var i = 0; i < 140; i++) s.drops.push([r(), r(), 0.7 + r() * 0.6]);
    function go(to) { s.from = s.blend >= 1 ? s.to : s.from; s.to = to; s.blend = 0; s.next = s.t + 30 + hold(); }
    function mix(k) { return LR.lerp(P[s.from][k], P[s.to][k], s.blend); }
    var ro = ctx.readouts([{ k: 'st', label: 'State', hot: true }, { k: 'nx', label: 'Next change in' }, { k: 'rain', label: 'Rain' }, { k: 't', label: 'Match time' }]);
    var V = ctx.canvas({ ratio: 0.42, min: 210, max: 300, label: 'Sketch of the weather over a map' }, function (g, W, H) {
      var c = [0, 1, 2].map(function (i) { return Math.round(LR.lerp(P[s.from].sky[i], P[s.to].sky[i], s.blend)); }), rain = mix('rain'), fog = mix('fog');
      var gr = g.createLinearGradient(0, 0, 0, H); gr.addColorStop(0, 'rgb(' + c.map(function (v) { return Math.round(v * 0.55); }).join(',') + ')'); gr.addColorStop(1, 'rgb(' + c.join(',') + ')');
      g.fillStyle = gr; g.fillRect(0, 0, W, H);
      g.fillStyle = 'rgba(18,22,24,0.92)'; var gy = H * 0.72; g.fillRect(0, gy, W, H - gy);
      [[0.06, 0.2, 0.3], [0.3, 0.12, 0.42], [0.46, 0.22, 0.2], [0.72, 0.16, 0.36], [0.9, 0.08, 0.26]].forEach(function (b) { g.fillRect(W * b[0], gy - H * b[2], W * b[1], H * b[2]); });
      if (rain > 0.01) { g.strokeStyle = 'rgba(210,225,235,' + (0.25 + 0.4 * rain) + ')'; g.lineWidth = 1; g.beginPath(); var n = Math.round(s.drops.length * rain); for (var i = 0; i < n; i++) { var d = s.drops[i], x = d[0] * W, y = ((d[1] + s.t * 1.7 * d[2] / s.speed * 4) % 1) * H; g.moveTo(x, y); g.lineTo(x - 3, y + 12); } g.stroke(); }
      g.fillStyle = 'rgba(200,205,208,' + (fog * 0.75) + ')'; g.fillRect(0, 0, W, H);
      if (s.flash > 0) { g.fillStyle = 'rgba(255,255,255,' + Math.min(0.8, s.flash * 3) + ')'; g.fillRect(0, 0, W, H); }
      /* timeline */
      var bx = 12, bw = W - 24, by = H - 14, left = Math.max(0, s.next - s.t), tot = s.blend < 1 ? 30 : 150;
      g.fillStyle = 'rgba(255,255,255,0.25)'; g.fillRect(bx, by, bw, 5); g.fillStyle = '#ffffff';
      g.fillRect(bx, by, bw * (s.blend < 1 ? s.blend : 1 - Math.min(1, left / tot)), 5);
      LR.txt(g, s.blend < 1 ? 'blending, 30 s' : 'holding', bx, by - 5, { size: 11, c: '#ffffff' });
    });
    function show() {
      ro.set('st', s.blend < 1 ? P[s.from].n + ' to ' + P[s.to].n : P[s.to].n); ro.set('nx', s.blend < 1 ? F((1 - s.blend) * 30, 0) + ' s of blend left' : F(Math.max(0, s.next - s.t), 0) + ' s');
      ro.set('rain', F(mix('rain') * 5000, 0) + ' particles per s'); ro.set('t', Math.floor(s.t / 60) + ' min ' + ('0' + Math.floor(s.t % 60)).slice(-2) + ' s');
      V.redraw();
    }
    ctx.loop(function (dt) {
      var d = dt * s.speed; s.t += d;
      if (s.blend < 1) s.blend = Math.min(1, s.blend + d / 30);
      else if (s.t >= s.next) { var n = s.to; while (n === s.to) n = Math.floor(r() * P.length); go(n); }
      if (s.flash > 0) s.flash -= dt; else if (mix('bolt') > 0.5 && r() < dt * 0.5) s.flash = 0.25;
      show();
    });
    ctx.seg({ label: 'Clock', options: [[1, 'Real time'], [20, '20 times faster'], [60, '60 times faster']], value: s.speed, on: function (v) { s.speed = v; } });
    P.forEach(function (p, i) { ctx.button(p.n, function () { go(i); show(); }); });
    show();
  });

  /* ---------- M7: a brick wall that breaks (toy) ---------- */
  LR.ride('maps-breach', function (ctx) {
    var C = 0.04, NX = 96, NY = 60, SPAN = 0.9, solid = new Uint8Array(NX * NY), mode = 1, shots = 0, fallen = 0, falling = [], dust = [], rnd = LR.rng(7), dirty = true, pic = null, sc = 1, ox = 0, oy = 0;
    /* half bricks: 3 cells wide, 2 high, every second course set over by half of one */
    function facet(i, j) { var b = Math.floor(j / 2), sh = b & 1 ? 3 : 0; return b * 1000 + Math.floor((i + sh) / 3); }
    function centre(id) { var b = Math.floor(id / 1000), a = id % 1000; return { x: (a * 3 + 1.5 - (b & 1 ? 3 : 0)) * C, y: (b * 2 + 1) * C }; }
    function shade(id) { var v = Math.sin(id * 12.9898) * 43758.5453; return v - Math.floor(v); }
    function dig(px, py, r) {
      var n = 0, seen = {};
      for (var j = 0; j < NY; j++) for (var i = 0; i < NX; i++) {
        if (!solid[j * NX + i]) continue;
        var x = (i + 0.5) * C, y = (j + 0.5) * C;
        if (mode) { var id = facet(i, j); if (!(id in seen)) { var c = centre(id); seen[id] = Math.hypot(c.x - px, c.y - py) < r * (0.8 + 0.4 * shade(id + 3)); } if (!seen[id]) continue; }
        else if (Math.hypot(x - px, y - py) > r) continue;
        solid[j * NX + i] = 0; n++;
      }
      for (var k = 0; k < 6 + r * 30; k++) dust.push({ x: px + (rnd() - 0.5) * r * 2, y: py + (rnd() - 0.5) * r * 2, r: 0.04 + rnd() * r * 0.5, t: 0, l: 0.8 + rnd() * 1.4 });
      return n;
    }
    function carry() {
      /* cheapest way through solid cells to the foot: up costs nothing, sideways and down cost their length */
      var D = new Float32Array(NX * NY).fill(99), q = [], i, h0 = 0;
      for (i = 0; i < NX; i++) if (solid[i]) { D[i] = 0; q.push(i); }
      while (h0 < q.length) {
        var c = q[h0++], x = c % NX, y = (c - x) / NX;
        [[1, 0, C], [-1, 0, C], [0, 1, 0], [0, -1, C]].forEach(function (s) {
          var a = x + s[0], b = y + s[1], n = b * NX + a; if (a < 0 || b < 0 || a >= NX || b >= NY || !solid[n]) return;
          var d = D[c] + s[2]; if (d < D[n] - 1e-5) { D[n] = d; q.push(n); }
        });
      }
      var out = []; for (i = 0; i < NX * NY; i++) if (solid[i] && D[i] > SPAN) out.push(i);
      if (mode && out.length) { var ids = {}; out.forEach(function (c) { ids[facet(c % NX, Math.floor(c / NX))] = 1; }); out = []; for (i = 0; i < NX * NY; i++) if (solid[i] && ids[facet(i % NX, Math.floor(i / NX))]) out.push(i); }
      if (out.length < 4) return;
      var mx = 0, my = 0; out.forEach(function (c) { solid[c] = 0; mx += c % NX; my += Math.floor(c / NX); }); mx = (mx / out.length + 0.5) * C; my = (my / out.length + 0.5) * C;
      fallen += out.length * C * C; falling.push({ cells: out, mx: mx, my: my, y: 0, v: 0, a: 0, w: (rnd() - 0.5) * 0.5, t: 0 });
      out.forEach(function (c) { var x = c % NX, y = Math.floor(c / NX); if (rnd() < 0.1) dust.push({ x: x * C, y: y * C, r: 0.05 + rnd() * 0.1, t: 0, l: 1 + rnd() * 1.6 }); });
    }
    function hole(i, j) { return i >= 0 && j >= 0 && i < NX && j < NY && !solid[j * NX + i]; }
    function cell(g, i, j, x, y, w, edge) { g.fillStyle = edge ? 'hsl(16,30%,' + (27 + 8 * shade(i * 7 + j * 131)) + '%)' : 'hsl(14,38%,' + (40 + 12 * shade(facet(i, j))) + '%)'; g.fillRect(x, y, w, w); }
    var V = ctx.canvas({ ratio: 0.66, min: 230, max: 420, drag: false, label: 'A brick wall that can be shot' }, function (g, W, H) {
      sc = Math.min((W - 16) / (NX * C), (H - 34) / (NY * C)); ox = (W - NX * C * sc) / 2; oy = H - 22;
      var w = C * sc, i, j;
      if (dirty || !pic || pic.W !== W || pic.H !== H) {
        var d = Math.min(2, window.devicePixelRatio || 1); if (!pic) pic = document.createElement('canvas');
        pic.width = W * d; pic.height = H * d; pic.W = W; pic.H = H; var p = pic.getContext('2d'); p.setTransform(d, 0, 0, d, 0, 0);
        for (j = 0; j < NY; j++) for (i = 0; i < NX; i++) if (solid[j * NX + i]) {
          var e = mode && (hole(i - 1, j) || hole(i + 1, j) || hole(i, j - 1) || hole(i, j + 1) || (shade(i + j * 97) < 0.35 && (hole(i - 2, j) || hole(i + 2, j) || hole(i, j + 2) || hole(i, j - 2))));
          cell(p, i, j, ox + i * w, oy - (j + 1) * w, w + 0.4, e);
          p.fillStyle = 'rgba(205,196,182,0.75)';
          if (!e && j % 2 === 0) p.fillRect(ox + i * w, oy - j * w - Math.max(1, w * 0.16), w + 0.4, Math.max(1, w * 0.16));
          if (!e && (i + (Math.floor(j / 2) & 1 ? 3 : 0)) % 6 === 0) p.fillRect(ox + i * w, oy - (j + 1) * w, Math.max(1, w * 0.16), w + 0.4);
        }
        dirty = false;
      }
      g.drawImage(pic, 0, 0, W, H);
      falling.forEach(function (f) {
        g.save(); g.globalAlpha = LR.clamp(2.2 - f.t, 0, 1); g.translate(ox + f.mx * sc, oy - (f.my + f.y) * sc); g.rotate(f.a);
        f.cells.forEach(function (c) { var a = c % NX, b = Math.floor(c / NX); cell(g, a, b, (a * C - f.mx) * sc, -((b + 1) * C - f.my) * sc, w + 0.4, false); });
        g.restore();
      });
      g.strokeStyle = LR.c('axis'); g.lineWidth = 1.5; g.beginPath(); g.moveTo(0, oy); g.lineTo(W, oy); g.stroke();
      dust.forEach(function (p) { var q = p.t / p.l; g.fillStyle = 'rgba(176,160,142,' + 0.34 * (1 - q) + ')'; g.beginPath(); g.arc(ox + p.x * sc, oy - p.y * sc, p.r * sc * (1 + q * 2.4), 0, 6.283); g.fill(); });
    });
    var ro = ctx.readouts([{ k: 'n', label: 'Shots and grenades' }, { k: 'o', label: 'Wall that is gone', hot: true }, { k: 'f', label: 'Fell as one part' }]);
    function show() { var n = 0; for (var i = 0; i < solid.length; i++) n += solid[i]; ro.set('n', String(shots)); ro.set('o', F((NX * NY - n) * C * C) + ' m\u00b2'); ro.set('f', F(fallen) + ' m\u00b2'); dirty = true; V.redraw(); }
    var L = ctx.loop(function (dt) {
      if (!falling.length && !dust.length) return;
      falling.forEach(function (f) { f.t += dt; f.v -= 9.8 * dt; f.y += f.v * dt; f.a += f.w * dt; if (f.y < -f.my + 0.15) { f.y = -f.my + 0.15; f.v = 0; f.w = 0; if (!f.hit) { f.hit = true; for (var k = 0; k < 26; k++) dust.push({ x: f.mx + (rnd() - 0.5) * 1.8, y: rnd() * 0.15, r: 0.1 + rnd() * 0.12, t: 0, l: 1.2 + rnd() * 1.8 }); } } });
      falling = falling.filter(function (f) { return f.t < 2.2; });
      dust.forEach(function (p) { p.t += dt; p.y = Math.max(0, p.y - 0.12 * dt); }); dust = dust.filter(function (p) { return p.t < p.l; });
      V.redraw();
    });
    function hit(x, y, r) { shots++; if (dig(x, y, r)) carry(); show(); }
    function reset() { solid.fill(1); shots = 0; fallen = 0; falling = []; dust = []; show(); }
    V.pointer({ down: function (p) { L.play(); hit((p.x - ox) / sc, (oy - p.y) / sc, 0.11); } });
    ctx.seg({ label: 'Edge', options: [[1, 'Along the bricks'], [0, 'Squares, as before']], value: 1, on: function (v) { mode = v; reset(); } });
    ctx.button('Fire 10 rounds', function () { L.play(); var x = 0.7 + rnd() * 2.4, y = 0.6 + rnd() * 1.2; for (var k = 0; k < 10; k++) hit(x + (rnd() - 0.5) * 0.5, y + (rnd() - 0.5) * 0.35, 0.1); }, 'go');
    ctx.button('Throw a grenade', function () { L.play(); hit(0.6 + rnd() * 2.6, 0.2 + rnd() * 0.5, 0.62); });
    ctx.button('New wall', reset);
    reset();
  });

  /* ---------- M8: sound delay and occlusion ---------- */
  LR.ride('maps-sound', function (ctx) {
    var s = { d: 70, occ: 0, src: 70, t: -1, ac: null };
    var CUT = [null, 3200, 1100], OCC = ['Open air', 'Partly blocked', 'Behind a wall'];
    var ro = ctx.readouts([{ k: 'dl', label: 'Delay after the flash', hot: true }, { k: 'cut', label: 'High frequencies cut above' }, { k: 'vol', label: 'Volume factor of the wall' }, { k: 'bot', label: 'A bot at this distance' }]);
    function cutoff() { var c = CUT[s.occ], air = s.d >= 160 ? 3800 : null; if (c && air) return Math.min(c, air); return c || air; }
    var V = ctx.svg({ ratio: 0.3, min: 170, max: 220 }, function (svg, W, Hh) {
      var x0 = 30, x1 = W - 30, y = Hh / 2 - 4, X = function (m) { return x0 + (x1 - x0) * m / 160; };
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: y + 34, y2: y + 34, class: 'st-axis' }));
      [0, 40, 80, 120, 160].forEach(function (m) { LR.vline(svg, X(m), y + 34, y + 39, 'st-axis'); LR.label(svg, X(m), y + 53, m + ' m', '', 'middle'); });
      LR.vline(svg, X(s.src), y - 44, y + 34, 'st-ref'); LR.label(svg, X(s.src) + (s.src > 120 ? -5 : 5), y - 36, 'heard up to ' + s.src + ' m', 't-ink', s.src > 120 ? 'end' : 'start');
      if (s.t >= 0) { var rr = Math.min(s.t * 343, 165); svg.appendChild(h('circle', { cx: X(0), cy: y, r: Math.max(0, X(rr) - X(0)), class: 'st-s1', fill: 'none', 'stroke-width': 2, opacity: 0.8 })); }
      if (s.occ) svg.appendChild(h('rect', { x: X(s.d / 2) - 4, y: y - 30, width: 8, height: s.occ === 2 ? 62 : 30, class: 'f-ink', opacity: 0.7, rx: 2 }));
      LR.dot(svg, X(0), y, 8, 'f-s2'); LR.label(svg, X(0), y - 14, 'shot', 't-ink', 'middle');
      LR.dot(svg, X(s.d), y, 8, s.t >= 0 && s.t * 343 >= s.d && s.d <= s.src ? 'f-s1' : 'f-muted'); LR.label(svg, X(s.d), y - 14, 'listener', 't-ink', 'middle');
    });
    function show() {
      var c = cutoff();
      ro.set('dl', F(s.d / 343 * 1000, 0) + ' ms'); ro.set('cut', c ? F(c, 0) + ' Hz' : 'nothing cut'); ro.set('vol', s.occ === 2 ? '0.45' : s.occ === 1 ? 'between 0.45 and 1' : '1.00');
      ro.set('bot', s.d <= s.src ? 'notices the sound' : 'hears nothing');
      V.redraw();
    }
    var L = ctx.loop(function (dt) { if (s.t < 0) return; s.t += dt; if (s.t * 343 > 175) { s.t = -1; L.pause(); } V.redraw(); }, { auto: false });
    function play() {
      s.t = 0; L.play();
      try {
        var AC = window.AudioContext || window.webkitAudioContext; if (!AC) { ctx.say('This browser has no audio output for web pages. The ring still shows the delay.'); return; }
        s.ac = s.ac || new AC(); var ac = s.ac; if (ac.state === 'suspended') ac.resume();
        var len = Math.floor(ac.sampleRate * 0.22), buf = ac.createBuffer(1, len, ac.sampleRate), ch = buf.getChannelData(0);
        for (var i = 0; i < len; i++) ch[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, 3.2);
        var src = ac.createBufferSource(); src.buffer = buf;
        var gain = ac.createGain(); gain.gain.value = (s.d > s.src ? 0 : 0.5) * (s.occ === 2 ? 0.45 : s.occ === 1 ? 0.7 : 1) * LR.clamp(1 - s.d / (s.src * 1.25), 0.06, 1);
        var node = src, c = cutoff();
        if (c) { var f = ac.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = c; node.connect(f); node = f; }
        node.connect(gain); gain.connect(ac.destination); src.start(ac.currentTime + s.d / 343);
        ctx.say(s.d > s.src ? 'Outside the audible radius: nothing is played.' : 'The noise burst plays ' + F(s.d / 343 * 1000, 0) + ' ms after the press' + (c ? ', filtered at ' + F(c, 0) + ' Hz.' : '.'));
      } catch (e) { ctx.say('The sound could not be played here. The ring still shows the delay.'); }
    }
    ctx.button('Fire', play, 'go');
    ctx.slider({ label: 'Distance of the listener', min: 1, max: 160, step: 1, value: s.d, unit: 'm', on: function (v) { s.d = v; show(); } });
    ctx.seg({ label: 'Path', options: [[0, OCC[0]], [1, OCC[1]], [2, OCC[2]]], value: 0, on: function (v) { s.occ = v; show(); } });
    ctx.seg({ label: 'Source', options: [[70, 'Rifle shot'], [140, 'Grenade']], value: 70, on: function (v) { s.src = v; show(); } });
    show();
  });
})();
