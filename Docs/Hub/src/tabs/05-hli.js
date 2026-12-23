/* HLI zone. Every ride reads LR.data.hli, which Tools/build_hub.py fills from Docs/Research/HLI_v3/iterations/*.json. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h, H = LR.data.hli || {}, D = H.detail || {}, RUNS = H.runs || [];
  var K = D.constants || {}, FIN = D.final || {};
  var AUC_REF = FIN.auc_ref || 0.548, W_C = K.omega_c2st || 0.15;
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function cOf(auc) { return LR.clamp((1 - auc) / (1 - AUC_REF), 0.02, 1); }
  function hliOf(seg, auc) { return 100 * Math.pow(seg / 100, 1 - W_C) * Math.pow(cOf(auc), W_C); }
  function runOf(tag) { for (var i = 0; i < RUNS.length; i++) if (RUNS[i].tag === tag) return RUNS[i]; return null; }
  function runOptions(filter) { return RUNS.filter(filter || function () { return true; }).slice().reverse().map(function (r) { return [r.tag, r.tag + '  ·  ' + F(r.hli) + (r.bad ? '  (not valid)' : '')]; }); }
  var POOL_CLS = { base: 's1', N: 's2', P: 's3' };

  /* ---------- H1: where the score stands ---------- */
  LR.ride('hli-now', function (ctx) {
    var N = H.now, me = N.shipped, view = 'now', size = { now: 250, judges: 250, tried: 30 + 19 * N.arms.length };
    var NAMES = { b0h: 'In the game now', b0: 'Before the hearing fix', al: 'Gun and sprint fixes only', alh: 'Gun and sprint fixes', t0: 'Same fixes, less pull', t1: 'Mouse settings', t2: 'Gun and key settings', t3: 'Mouse, gun, key settings', m0: 'Changing mood',
      m1: 'Changing mood, mouse', m2: 'Changing mood, mouse, gun', p1: 'Mouse settings, milder', c2k: 'New rules: keys (2 forms)', c2v: 'New rules: mouse', c2: 'New rules: all', cL: 'First rules: mouse', cK: 'First rules: keys', cG: 'First rules: gun', c1a: 'First rules: all' };
    function axis(svg, X, y, from, to, step, d) {
      svg.appendChild(h('line', { x1: X(from), x2: X(to), y1: y, y2: y, class: 'st-axis' }));
      for (var i = 0, n = Math.round((to - from) / step); i <= n; i++) {
        var t = from + i * step;
        svg.appendChild(h('line', { x1: X(t), x2: X(t), y1: y, y2: y + 5, class: 'st-axis' })); LR.label(svg, X(t), y + 19, F(t, d), '', 'middle');
      }
    }
    function range(svg, X, y, m, cls) { if (m.n > 1) svg.appendChild(h('line', { x1: X(m.lo), x2: X(m.hi), y1: y, y2: y, class: 'st-' + cls, style: 'stroke-width:4;stroke-linecap:round;opacity:.45' })); }
    var draw = {
      now: function (svg, W, Hh) {
        var x0 = 14, x1 = W - 22, y = Hh - 30, X = function (v) { return x0 + (x1 - x0) * v / 100; };
        LR.vline(svg, X(N.target), 66, y, 'st-ref'); LR.label(svg, X(N.target) - 6, 76, 'Target ' + N.target, 't-ink', 'end');
        axis(svg, X, y, 0, 100, 20, 0);
        [['The player', N.player.hli, null, 'ink', 'detector part counted as perfect'], ['TOKEY FIT, the bot in the game', me.hli, me, 's1', me.n + ' test runs'],
          ['RESEARCH bots', N.research.hli, N.research, 'muted', N.research.n + ' test runs'], ['DUMB bots', N.dumb.hli, N.dumb, 'muted', N.dumb.n + ' test run']].forEach(function (r, i) {
          var yy = 40 + i * (y - 52) / 3, right = r[1] < 50;
          LR.label(svg, right ? X(r[2] ? r[2].hi : r[1]) + 12 : X(r[2] ? r[2].lo : r[1]) - 12, yy + 4, r[0] + '  ' + F(r[1], 1), r[3] === 's1' ? 't-b' : 't-ink', right ? 'start' : 'end');
          if (r[2]) range(svg, X, yy, r[2], r[3]);
          if (r[3] === 's1') me.scores.forEach(function (v) { LR.dot(svg, X(v), yy, 2.5, 'f-s1'); });
          LR.hover(LR.dot(svg, X(r[1]), yy, 7, 'f-' + r[3]), function () { return [r[0] + ': ' + F(r[1], 1), r[4]].concat(r[2] && r[2].n > 1 ? ['from ' + F(r[2].lo, 1) + ' to ' + F(r[2].hi, 1)] : []); });
        });
      },
      judges: function (svg, W) {
        var x0 = 14, x1 = W - 22;
        function part(y, title, X, from, to, step, d, marks) {
          LR.label(svg, x0, y - 62, title, 't-b', 'start');
          axis(svg, X, y, from, to, step, d);
          marks.forEach(function (m) { LR.vline(svg, X(m[1]), y - m[3], y, m[2] === 'ref' ? 'st-ref' : 'st-axis'); LR.label(svg, X(m[1]) + (m[4] === 'end' ? -5 : 5), y - m[3] + 9, m[0] + ' ' + F(m[1], m[5]), m[2] === 's1' ? 't-b' : 't-ink', m[4]); if (m[2] !== 'ref') LR.dot(svg, X(m[1]), y, 6, 'f-' + m[2]); });
        }
        part(86, 'Habits: the player\'s own matches reach ' + F(N.player.seg, 1), function (v) { return x0 + (x1 - x0) * (v - 60) / 40; }, 60, 100, 10, 0,
          [['The player', N.player.seg, 'ink', 48, 'end', 1], ['The bot', me.seg, 's1', 30, 'end', 1], ['RESEARCH', N.research.seg, 'muted', 14, 'end', 1]]);
        part(206, W < 520 ? 'Detector (AUC): the bot must move right' : 'Detector (AUC): how well it spots the bot. The bot must move to the right', function (v) { return x0 + (x1 - x0) * (1 - v) / 0.5; }, 1, 0.5, -0.1, 1,
          [['Only guessing', N.player.auc, 'ink', 48, 'end', 2], ['Needed', N.need_auc, 'ref', 30, 'end', 2], ['The bot', me.auc, 's1', 14, 'end', 2], ['RESEARCH', N.research.auc, 'muted', 48, 'start', 2]]);
      },
      tried: function (svg, W, Hh) {
        var x0 = Math.min(200, W * 0.46), x1 = W - 46, y = Hh - 26, X = function (v) { return x0 + (x1 - x0) * (v - 70) / 20; };
        axis(svg, X, y, 70, 90, 5, 0);
        LR.vline(svg, X(me.hli), 4, y, 'st-axis'); LR.vline(svg, X(N.target), 4, y, 'st-ref');
        N.arms.slice().sort(function (a, b) { return b.hli - a.hli; }).forEach(function (a, i) {
          var yy = 12 + i * (y - 16) / N.arms.length, mine = a.arm === me.arm, cls = mine ? 's1' : 'muted';
          LR.label(svg, x0 - 12, yy + 4, NAMES[a.arm] || a.arm, mine ? 't-b' : '', 'end');
          range(svg, X, yy, a, cls);
          LR.hover(LR.dot(svg, X(a.hli), yy, mine ? 6 : 4.5, 'f-' + cls), function () { return [(NAMES[a.arm] || a.arm) + ': ' + F(a.hli, 1), a.n + (a.n > 1 ? ' test runs, ' + F(a.lo, 1) + ' to ' + F(a.hi, 1) : ' test run'), 'Detector AUC ' + F(a.auc)]; });
          LR.label(svg, X(a.hi) + 10, yy + 4, F(a.hli, 1), mine ? 't-b' : '', 'start');
        });
      }
    };
    var SAY = {
      now: 'The bot in the game is far above the RESEARCH bots and still short of the target line.',
      judges: 'In its habits the bot is almost at the level of the player. The detector is what still gives it away: it reads ' + F(me.auc) + ', and ' + F(N.target, 0) + ' points need ' + F(N.need_auc) + '.',
      tried: 'Versions with one test run can be lucky: single runs of the bot in the game went from ' + F(me.lo, 1) + ' to ' + F(me.hi, 1) + '. The vertical lines mark the bot in the game and the target.'
    };
    var o = { ratio: 0, min: size[view], max: size[view] }, V = ctx.svg(o, function (svg, W, Hh) { draw[view](svg, W, Hh); });
    ctx.say(SAY[view]);
    ctx.seg({ label: 'Show', options: [['now', 'The scores'], ['judges', 'The two judges'], ['tried', 'What was tried']], value: view, on: function (v) { view = v; o.min = o.max = V.H = size[v]; V.redraw(); ctx.say(SAY[v]); } });
  });

  /* ---------- H2: the scoring line ---------- */
  LR.ride('hli-pipeline', function (ctx) {
    var L = H.latest, segs = D.segs || [], G = D.gate || {}, doms = (D.domains || []).slice().sort(function (a, b) { return a.S - b.S; });
    var top = (D.features || [])[0] || [];
    var nCut = Math.round((G.gate_lt1_share || 0) * segs.length);
    function kv(rows) { return h('dl', { class: 'kv' }, rows.map(function (r) { return [h('dt', { text: r[0] }), h('dd', { class: 'num', text: r[1] })]; })); }
    var steps = [
      ['Record and resample', 'Every log goes onto one 40 Hz grid.', function () {
        return [h('p', { text: 'The bench plays 120 s on each of ' + (D.maps || []).length + ' maps with 3 fitted bots, so one run gives ' + segs.length + ' bot segments. The game logged ' + (L.hz || []).join(', ') + ' samples per second on the four maps. All of it is resampled to 40 Hz, so a faster machine cannot look more human.' }),
          kv([['Maps', (D.maps || []).map(function (m) { return m === 'TestRange' ? 'Blackline' : m; }).join(', ')], ['Bot segments', String(segs.length)], ['Player segments in the reference', String((D.hsegs || []).length)], ['Calibration', String(D.calibration)]])];
      }],
      ['Measure', (D.features || []).length + ' measures per segment.', function () {
        return [h('p', { text: 'Each segment is described by ' + (D.features || []).length + ' numbers in ' + (D.domains || []).length + ' domains. A number can be a share of time, a rate per minute, a duration or a size. Shares are put through a logit and rates through a logarithm, so that "twice as often" counts the same at any level.' })];
      }],
      ['Compare with the player', 'A z-score and a similarity for every measure.', function () {
        return [h('p', { text: 'For each measure the distance from the player\'s median is divided by the tolerance. Inside one tolerance the similarity is 1. The measure that cost this run the most is shown here.' }),
          kv([['Costliest measure', String(top[0])], ['What it is', String(top[8] || '')], ['Bot, median', F(top[5], 3)], ['Player, median', F(top[6], 3)], ['Mean similarity', F(top[3], 3)], ['Share of the score lost', F(100 * top[4], 1) + ' %']])];
      }],
      ['Score the domains', 'A weighted mean per domain, with a joint check.', function () {
        return [h('p', { text: 'The similarities of a domain are averaged with category weights (biomechanics 1.5, skill 1.0, style 1.0, context 0.7, rare events 0.5). A joint term checks whether the combination of the measures is one the player produces.' }),
          kv([['Weakest domain', doms[0] ? doms[0].d + ' ' + doms[0].name + ': ' + F(doms[0].S, 3) : ''], ['Strongest domain', doms.length ? doms[doms.length - 1].d + ' ' + doms[doms.length - 1].name + ': ' + F(doms[doms.length - 1].S, 3) : '']])];
      }],
      ['Apply the gate', 'Implausible motion costs the whole segment.', function () {
        return [h('p', { text: 'Each of the ' + G.n_biomech + ' biomechanics measures beyond 3 tolerances multiplies the segment by exp(−0.25) per unit of excess.' }),
          kv([['Mean gate of this run', F(G.gate_mean, 3)], ['Segments cut by the gate', nCut + ' of ' + segs.length], ['Mean gate of the player', F(G.gate_human_mean, 3)]])];
      }],
      ['Score each segment', '100 × gate × the weighted product of the domains.', function () {
        return [h('p', { text: 'The ' + segs.length + ' segment scores of this run, in the order of the bench:' }), h('p', { class: 'mono', text: segs.map(function (s) { return F(s, 1); }).join('   ') }),
          kv([['Mean', F(FIN.seg_mean)], ['Lowest', F(Math.min.apply(null, segs), 1)], ['Highest', F(Math.max.apply(null, segs), 1)], ['The player, mean of held-out segments', F(H.human_mean)]])];
      }],
      ['Ask the detector', 'A classifier tries to tell 10 s windows apart.', function () {
        return [h('p', { text: 'A LightGBM model is trained on bot windows against player windows, and tested on matches it has not seen. Its AUC is compared with a control in which it splits the matches of the player into two halves.' }),
          kv([['AUC, bots against the player', F(FIN.auc, 3)], ['Control, player against player', F(FIN.auc_ctrl, 3) + ' ± ' + F(FIN.auc_ctrl_sd, 3)], ['Reference AUC', F(FIN.auc_ref, 3)], ['Factor C = (1 − AUC) / (1 − reference)', F(FIN.C, 3)]])];
      }],
      ['Join both judges', 'Segment mean to the power 0.85, detector to the power 0.15.', function () {
        return [h('p', { class: 'mono', text: '100 × (' + F(FIN.seg_mean) + ' / 100)^0.85 × ' + F(FIN.C, 3) + '^0.15  =  100 × ' + F(FIN.seg_term, 3) + ' × ' + F(FIN.C_term, 3) + '  =  ' + F(FIN.hli) }),
          h('p', { text: 'The detector term alone takes ' + F(100 * (1 - FIN.C_term), 0) + ' % of the score in this run, and the segment term ' + F(100 * (1 - FIN.seg_term), 0) + ' %.' })];
      }]
    ];
    var detail = h('div', { class: 'detail', 'aria-live': 'polite' }), btns = [];
    function pick(i) {
      btns.forEach(function (b, j) { b.setAttribute('aria-pressed', i === j ? 'true' : 'false'); });
      LR.clear(detail); detail.appendChild(h('h5', { text: 'Step ' + (i + 1) + ': ' + steps[i][0] })); steps[i][2]().forEach(function (n) { detail.appendChild(n); });
    }
    var list = h('div', { class: 'pipeline' }, steps.map(function (s, i) {
      var b = h('button', { type: 'button', class: 'pstep', 'aria-pressed': 'false', onclick: function () { ctx.touch(); pick(i); } }, h('span', { class: 'n', text: String(i + 1) }), h('span', { class: 'b' }, h('b', { text: s[0] }), h('span', { text: s[1] })));
      btns.push(b); return b;
    }));
    ctx.stage.appendChild(h('div', { class: 'two' }, list, detail));
    pick(0);
  });

  /* ---------- H3: tolerance curve ---------- */
  LR.ride('hli-similarity', function (ctx) {
    var KAP = K.kappa || { biomech: 0.1, skill: 0.35, context: 0.35, style: 0.55, rare: 0.9 };
    var st = { d: 0.9, s: 0.3, cat: 'style' };
    var ro = ctx.readouts([{ k: 'tol', label: 'Tolerance σ_eff' }, { k: 'z', label: 'z-score' }, { k: 's', label: 'Similarity', hot: true }]);
    var V = ctx.svg({ ratio: 0.5, min: 230, max: 330 }, function (svg, W, Hh) {
      var tol = Math.sqrt(st.s * st.s + KAP[st.cat] * KAP[st.cat]);
      var A = LR.axes(svg, W, Hh, { m: [14, 14, 40, 40], x: { d: [-3, 3], ticks: [-3, -2, -1, 0, 1, 2, 3], label: 'Bot minus player median (transformed units)' }, y: { d: [0, 1.05], ticks: [0, 0.25, 0.5, 0.75, 1], label: 'Similarity' } });
      var bx0 = A.X(Math.max(-3, -tol)), bx1 = A.X(Math.min(3, tol));
      svg.insertBefore(h('rect', { x: bx0, y: A.y1, width: bx1 - bx0, height: A.y0 - A.y1, class: 'f-s3', opacity: 0.16 }), svg.firstChild);
      if (bx1 - bx0 > 34) LR.label(svg, (bx0 + bx1) / 2, A.y1 + 14, 'free', 't-ink', 'middle');
      var pts = [];
      for (var i = 0; i <= 240; i++) { var d = -3 + 6 * i / 240, z = Math.abs(d) / tol; pts.push([A.X(d), A.Y(Math.exp(-0.5 * Math.pow(Math.max(0, z - 1), 2)))]); }
      svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-s1' }));
      var z0 = st.d / tol, s0 = Math.exp(-0.5 * Math.pow(Math.max(0, Math.abs(z0) - 1), 2));
      LR.vline(svg, A.X(st.d), A.Y(s0), A.y0, 'st-axis');
      LR.dot(svg, A.X(st.d), A.Y(s0), 7, 'f-s1');
      ro.set('tol', F(tol, 3)); ro.set('z', F(z0, 2)); ro.set('s', F(s0, 3));
      ctx.say(Math.abs(z0) <= 1 ? 'Inside one tolerance, this measure incurs no penalty.' : s0 > 0.5 ? 'Outside the free zone, the measure begins to reduce similarity.' : 'Far outside the free zone, this measure strongly distinguishes the bot.');
    });
    ctx.slider({ label: 'Bot minus player', min: -3, max: 3, step: 0.05, value: st.d, dec: 2, on: function (v) { st.d = v; V.redraw(); } });
    ctx.slider({ label: 'The player\'s own spread σ', min: 0.05, max: 1, step: 0.05, value: st.s, dec: 2, on: function (v) { st.s = v; V.redraw(); } });
    ctx.seg({ label: 'Kind of measure (sets κ)', options: [['biomech', 'Biomechanics 0.10'], ['skill', 'Skill 0.35'], ['style', 'Style 0.55'], ['rare', 'Rare event 0.90']], value: st.cat, on: function (v) { st.cat = v; V.redraw(); } });
  });

  /* ---------- H4: domain scores of any run ---------- */
  LR.ride('hli-domains', function (ctx) {
    var doms = D.domains || [], feats = D.features || [], cur = H.latest.tag, sel = null;
    var detail = h('div', { class: 'detail', 'aria-live': 'polite' });
    function showDetail() {
      LR.clear(detail);
      if (!sel) { detail.appendChild(h('p', { class: 'cap', text: 'Press a domain row to see its weakest measures in the last run on HLI v3.' })); return; }
      var d = doms.filter(function (x) { return x.d === sel; })[0], r = runOf(cur);
      detail.appendChild(h('h5', { text: d.d + '  ' + d.name }));
      detail.appendChild(h('dl', { class: 'kv' }, [h('dt', { text: 'Weight' }), h('dd', { text: F(d.w, 2) }), h('dt', { text: 'Measures' }), h('dd', { text: String(d.n) }),
        h('dt', { text: 'Score in ' + cur }), h('dd', { text: F(r.dom[sel], 3) }), h('dt', { text: 'Player, held out' }), h('dd', { text: F(d.Sh, 3) })]));
      detail.appendChild(h('p', { class: 'cap', text: 'Weakest measures in ' + D.tag + ' (lowest similarity first):' }));
      feats.filter(function (f) { return f[1] === sel; }).sort(function (a, b) { return a[3] - b[3]; }).slice(0, 5).forEach(function (f) {
        detail.appendChild(h('div', null, h('code', { text: f[0] }), ' ', h('span', { text: (f[8] || '') + '. Similarity ' + F(f[3], 2) + ', bot ' + F(f[5], 3) + ', player ' + F(f[6], 3) + (f[9] ? ' (' + f[9] + ')' : '') + '.' })));
      });
    }
    var V = ctx.svg({ ratio: 0.62, min: 380, max: 460 }, function (svg, W, Hh) {
      var r = runOf(cur), vals = doms.map(function (d) { return r.dom[d.d]; }).filter(function (v) { return v != null; });
      var lo = Math.max(0, Math.floor((Math.min.apply(null, vals.concat([0.9])) - 0.03) * 10) / 10), wide = W > 560;
      var x0 = wide ? 214 : 78, x1 = W - 50, top = 8, bot = Hh - 30, rowH = (bot - top) / doms.length;
      var X = function (v) { return x0 + (x1 - x0) * (v - lo) / (1 - lo); };
      for (var t = lo; t <= 1.0001; t += (1 - lo) > 0.25 ? 0.1 : 0.05) { LR.vline(svg, X(t), top, bot, 'st-grid'); LR.label(svg, X(t), bot + 16, F(t, 2), '', 'middle'); }
      doms.forEach(function (d, i) {
        var y = top + rowH * (i + 0.5), v = r.dom[d.d];
        if (sel === d.d) svg.appendChild(h('rect', { x: 0, y: y - rowH / 2, width: W, height: rowH, class: 'f-raised' }));
        LR.label(svg, 6, y + 4, wide ? d.d + '  ' + d.name : d.d + '  ' + d.name.split(' ')[0], 't-ink');
        svg.appendChild(h('line', { x1: x0, x2: x1, y1: y, y2: y, class: 'st-grid' }));
        if (r.fv === 'f3') svg.appendChild(h('line', { x1: X(d.Sh), x2: X(d.Sh), y1: y - 8, y2: y + 8, class: 'st-ink', 'stroke-width': 2 }));
        if (v != null) { LR.dot(svg, X(Math.max(lo, v)), y, 6, 'f-s1'); LR.label(svg, W - 6, y + 4, F(v, 3), 't-ink', 'end'); }
        LR.hit(svg, 0, y - rowH / 2, W, rowH, function () { return [d.d + '  ' + d.name, ['Score in ' + cur, F(v, 3)], ['Player, held out', F(d.Sh, 3)], ['Weight', F(d.w, 2)]]; }, function () { sel = d.d; V.redraw(); showDetail(); }, d.name + ', score ' + F(v, 3));
      });
    });
    ctx.legend([{ c: 's1', label: 'Bots in the selected run' }, { c: 'ink', label: 'Player, held out (tick, f3 runs only)', kind: 'ln' }]);
    ctx.stage.appendChild(detail);
    ctx.select({ label: 'Bench run', options: runOptions(), value: cur, on: function (v) { cur = v; V.redraw(); showDetail(); } });
    showDetail();
  });

  /* ---------- H5: measure explorer ---------- */
  LR.ride('hli-measures', function (ctx) {
    var feats = D.features || [], doms = D.domains || [], st = { dom: '', cat: '', q: '', sort: 'loss' }, picked = null;
    var count = h('p', { class: 'cap' }), list = h('div', { class: 'fx-list', role: 'list' }), detail = h('div', { class: 'detail', 'aria-live': 'polite' });
    var maxLoss = Math.max.apply(null, feats.map(function (f) { return f[4] || 0; }).concat([1e-6]));
    function domName(k) { var d = doms.filter(function (x) { return x.d === k; })[0]; return d ? d.name : k; }
    function showDetail(f) {
      LR.clear(detail);
      if (!f) { detail.appendChild(h('p', { class: 'cap', text: 'Press a measure for its meaning and values.' })); return; }
      detail.appendChild(h('h5', { text: f[0] }));
      detail.appendChild(h('p', { text: f[8] || 'No description in FEATURES.md.' }));
      detail.appendChild(h('dl', { class: 'kv' }, [['Domain', f[1] + '  ' + domName(f[1])], ['Category', f[2]], ['Unit', f[9] || 'n/a'], ['Bots, median over segments', F(f[5], 4)], ['Player, median', F(f[6], 4)], ['z-score, median', F(f[7], 2)], ['Similarity, mean', F(f[3], 3)], ['Share of the score lost', F(100 * f[4], 2) + ' %']]
        .map(function (r) { return [h('dt', { text: r[0] }), h('dd', { class: 'num', text: r[1] })]; })));
    }
    function paint() {
      var q = st.q.trim().toLowerCase();
      var rows = feats.filter(function (f) { return (!st.dom || f[1] === st.dom) && (!st.cat || f[2] === st.cat) && (!q || (f[0] + ' ' + (f[8] || '')).toLowerCase().indexOf(q) >= 0); });
      rows.sort(st.sort === 'loss' ? function (a, b) { return b[4] - a[4]; } : st.sort === 'sim' ? function (a, b) { return a[3] - b[3]; } : function (a, b) { return a[0] < b[0] ? -1 : 1; });
      LR.clear(list);
      rows.forEach(function (f) {
        var b = h('button', { type: 'button', class: 'fx', role: 'listitem', 'aria-pressed': picked === f[0] ? 'true' : 'false', title: f[8] || '', onclick: function () { picked = f[0]; showDetail(f); paint(); } },
          h('code', { text: f[0] }), h('span', { class: 'track' }, h('i', { style: { width: (st.sort === 'loss' ? 100 * (f[4] || 0) / maxLoss : 100 * f[3]) + '%' } })), h('span', { class: 'v', text: st.sort === 'loss' ? F(100 * f[4], 2) : F(f[3], 2) }));
        list.appendChild(b);
      });
      count.textContent = rows.length + ' of ' + feats.length + ' measures. Bar and number: ' + (st.sort === 'loss' ? 'share of the score lost, in %.' : 'mean similarity, 0 to 1.');
    }
    ctx.stage.appendChild(h('div', { class: 'two' }, h('div', { class: 'stack' }, count, list), detail));
    ctx.select({ label: 'Domain', options: [['', 'All domains']].concat(doms.map(function (d) { return [d.d, d.d + '  ' + d.name]; })), value: '', on: function (v) { st.dom = v; paint(); } });
    ctx.select({ label: 'Category', options: [['', 'All categories'], ['biomech', 'Biomechanics'], ['skill', 'Skill'], ['style', 'Style'], ['context', 'Context'], ['rare', 'Rare events']], value: '', on: function (v) { st.cat = v; paint(); } });
    LR.textField(ctx, 'Search', 'tremor, sprint, reload ...', function (v) { st.q = v; paint(); });
    ctx.seg({ label: 'Order', options: [['loss', 'Costliest first'], ['sim', 'Least similar first'], ['name', 'By name']], value: 'loss', on: function (v) { st.sort = v; paint(); } });
    paint(); showDetail(null);
  });

  /* ---------- H6: gate calculator ---------- */
  LR.ride('hli-gate', function (ctx) {
    var st = { z1: 3, z2: 0, pre: 96 }, s1, s2, s3;
    var ro = ctx.readouts([{ k: 'ex', label: 'Excess beyond 3, summed' }, { k: 'g', label: 'Gate factor G' }, { k: 'seg', label: 'Segment after the gate', hot: true }]);
    var V = ctx.svg({ ratio: 0.5, min: 220, max: 300 }, function (svg, W, Hh) {
      var ex = Math.max(0, st.z1 - 3) + Math.max(0, st.z2 - 3), g = Math.exp(-0.25 * ex);
      var A = LR.axes(svg, W, Hh, { m: [14, 14, 40, 40], x: { d: [0, 12], ticks: [0, 2, 4, 6, 8, 10, 12], label: 'Sum of |z| beyond 3 over the biomechanics measures' }, y: { d: [0, 1.05], ticks: [0, 0.25, 0.5, 0.75, 1], label: 'Gate G' } });
      var pts = []; for (var i = 0; i <= 120; i++) { var e = 12 * i / 120; pts.push([A.X(e), A.Y(Math.exp(-0.25 * e))]); }
      svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-s1' }));
      LR.vline(svg, A.X(Math.min(12, ex)), A.Y(g), A.y0, 'st-axis');
      LR.dot(svg, A.X(Math.min(12, ex)), A.Y(g), 7, 'f-s1');
      ro.set('ex', F(ex, 1)); ro.set('g', F(g, 3)); ro.set('seg', F(st.pre * g, 1));
      ctx.say(ex === 0 ? 'No biomechanics measure exceeds 3, so the gate stays open and the segment keeps its score.' : 'The gate takes ' + F(100 * (1 - g), 0) + ' % of this segment, whatever the other measures say.');
    });
    s1 = ctx.slider({ label: 'First measure, |z|', min: 0, max: 10, step: 0.1, value: st.z1, dec: 1, on: function (v) { st.z1 = v; V.redraw(); } });
    s2 = ctx.slider({ label: 'Second measure, |z|', min: 0, max: 10, step: 0.1, value: st.z2, dec: 1, on: function (v) { st.z2 = v; V.redraw(); } });
    s3 = ctx.slider({ label: 'Segment score before the gate', min: 60, max: 100, step: 0.5, value: st.pre, dec: 1, on: function (v) { st.pre = v; V.redraw(); } });
    ctx.button('Load the v3i66 case', function () { s1.set(7.3, true); s2.set(0, true); s3.set(93.5, true); st.z1 = 7.3; st.z2 = 0; st.pre = 93.5; V.redraw(); }, 'go');
    ctx.button('Open the gate', function () { s1.set(3, true); s2.set(0, true); st.z1 = 3; st.z2 = 0; V.redraw(); });
  });

  /* ---------- H7: segments ---------- */
  LR.ride('hli-segments', function (ctx) {
    var hs = D.hsegs || [], withSegs = function (r) { return r.segs && r.segs.length; }, cur = H.latest.tag;
    var ro = ctx.readouts([{ k: 'mean', label: 'Bot segments, mean', hot: true }, { k: 'low', label: 'Below 80' }, { k: 'hum', label: 'Player segments, mean', v: F(LR.mean(hs)) }, { k: 'hlow', label: 'Player segments below 80', v: hs.filter(function (v) { return v < 80; }).length + ' of ' + hs.length }]);
    var V = ctx.svg({ ratio: 0.42, min: 250, max: 320 }, function (svg, W, Hh) {
      var r = runOf(cur), segs = r.segs || [], x0 = 24, x1 = W - 16, X = function (v) { return x0 + (x1 - x0) * v / 100; };
      var yH = Hh * 0.5, yB = Hh - 46, bins = {}, bw = 2, maxN = 1;
      hs.forEach(function (v) { var b = Math.min(49, Math.floor(v / bw)); bins[b] = (bins[b] || 0) + 1; if (bins[b] > maxN) maxN = bins[b]; });
      for (var t = 0; t <= 100; t += 10) { LR.vline(svg, X(t), 14, yB + 8, 'st-grid'); LR.label(svg, X(t), Hh - 6, String(t), '', 'middle'); }
      LR.label(svg, x0, 12, 'The player, ' + hs.length + ' held-out segments (bars count segments per 2 points)', 't-ink');
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: yH, y2: yH, class: 'st-axis' }));
      Object.keys(bins).forEach(function (b) {
        var n = bins[b], bh = (yH - 26) * n / maxN, bx = X(b * bw) + 1, bwid = Math.max(2, X(bw) - X(0) - 2);
        svg.appendChild(h('path', { d: 'M' + bx + ' ' + yH + 'V' + (yH - bh + 3) + 'q0 -3 3 -3H' + (bx + bwid - 3) + 'q3 0 3 3V' + yH + 'Z', class: 'f-ink', opacity: 0.55 }));
        LR.hit(svg, bx, yH - bh, bwid, bh, function () { return [n + ' player segments', ['Score', b * bw + ' to ' + (b * bw + bw)]]; }, null, n + ' player segments between ' + b * bw + ' and ' + (b * bw + bw));
      });
      LR.label(svg, x0, yH + 22, 'Fitted bots, ' + segs.length + ' segments of ' + cur, 't-ink');
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: yB, y2: yB, class: 'st-axis' }));
      var placed = [];
      segs.slice().sort(function (a, b) { return a - b; }).forEach(function (v) {
        var x = X(v), lvl = 0;
        while (placed.some(function (p) { return p[1] === lvl && Math.abs(p[0] - x) < 13; })) lvl++;
        placed.push([x, lvl]);
        var y = yB - 10 - lvl * 13;
        LR.dot(svg, x, y, 6, v < 80 ? 'f-s2' : 'f-s1');
        LR.hit(svg, x - 8, y - 8, 16, 16, function () { return ['Bot segment', ['Score', F(v, 1)], v < 80 ? 'Cut by the gate or a weak domain' : 'As high as the player\'s segments']; }, null, 'Bot segment, score ' + F(v, 1));
      });
      ro.set('mean', F(LR.mean(segs))); ro.set('low', segs.filter(function (v) { return v < 80; }).length + ' of ' + segs.length);
    });
    ctx.legend([{ c: 's1', label: 'Bot segment at 80 or above' }, { c: 's2', label: 'Bot segment below 80' }]);
    ctx.select({ label: 'Bench run', options: runOptions(withSegs), value: cur, on: function (v) { cur = v; V.redraw(); } });
    ctx.table([{ label: 'Run' }, { label: 'Segment scores, low to high' }, { label: 'Mean', r: 1 }], function () {
      return RUNS.filter(withSegs).slice().reverse().map(function (r) { return [r.tag, r.segs.slice().sort(function (a, b) { return a - b; }).map(function (s) { return F(s, 0); }).join('  '), F(r.seg)]; });
    });
  });

  /* ---------- H8: detector ---------- */
  LR.ride('hli-detector', function (ctx) {
    var st = { d: LR.nq(H.latest.auc) * Math.SQRT2 }, sl, SEG = 96.3;
    var ro = ctx.readouts([{ k: 'auc', label: 'AUC' }, { k: 'c', label: 'Factor C' }, { k: 'h', label: 'Score at a segment mean of 96.3', hot: true }, { k: 'h2', label: 'Score at ' + F(H.latest.seg, 1) + ' (' + H.latest.tag + ')' }]);
    var V = ctx.svg({ ratio: 0.42, min: 210, max: 290 }, function (svg, W, Hh) {
      var x0 = 14, x1 = W - 14, y0 = Hh - 34, y1 = 26, lo = -3.2, hi = 6.4;
      var X = function (v) { return x0 + (x1 - x0) * (v - lo) / (hi - lo); }, Y = function (p) { return y0 - (y0 - y1) * p / 0.42; };
      function curve(mu, cls, fillCls) {
        var pts = []; for (var i = 0; i <= 160; i++) { var x = lo + (hi - lo) * i / 160; pts.push([X(x), Y(Math.exp(-0.5 * (x - mu) * (x - mu)) / Math.sqrt(2 * Math.PI))]); }
        svg.appendChild(h('path', { d: LR.path(pts) + 'L' + X(hi) + ' ' + y0 + 'L' + X(lo) + ' ' + y0 + 'Z', class: fillCls, opacity: 0.16 }));
        svg.appendChild(h('path', { d: LR.path(pts), class: 'ln ' + cls }));
      }
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: y0, y2: y0, class: 'st-axis' }));
      curve(0, 'st-s1', 'f-s1'); curve(st.d, 'st-s2', 'f-s2');
      LR.label(svg, X(0), Y(0.4) - 8, 'Player windows', 't-ink', 'middle');
      LR.label(svg, X(st.d), Y(0.4) - (st.d < 1.9 ? 22 : 8), 'Bot windows', 't-ink', 'middle');
      LR.label(svg, x0, y0 + 18, 'One made-up window feature (illustration, not measured data)', '');
      var auc = LR.ncdf(st.d / Math.SQRT2);
      ro.set('auc', F(auc, 3)); ro.set('c', F(cOf(auc), 3)); ro.set('h', F(hliOf(SEG, auc), 1)); ro.set('h2', F(hliOf(H.latest.seg, auc), 1));
      ctx.say(auc <= AUC_REF ? 'At or below the reference of ' + F(AUC_REF, 3) + ', the detector incurs no penalty.' : hliOf(SEG, auc) >= H.target ? 'The detector separates the groups slightly, and 90 remains within reach.' : 'The detector separates the groups too well for a score of 90.');
    });
    sl = ctx.slider({ label: 'Distance between the groups', min: 0, max: 3.2, step: 0.01, value: st.d, dec: 2, on: function (v) { st.d = v; V.redraw(); } });
    function preset(auc) { var d = Math.max(0, LR.nq(auc) * Math.SQRT2); sl.set(d, true); st.d = d; V.redraw(); }
    ctx.button('Chance, 0.50', function () { preset(0.5); });
    ctx.button('Needed for 90, 0.72', function () { preset(0.72); });
    ctx.button('Last run on v3, ' + F(H.latest.auc, 3), function () { preset(H.latest.auc); }, 'go');
    ctx.button('First run, ' + F(RUNS[0].auc, 3), function () { preset(Math.min(0.988, RUNS[0].auc)); });
    ctx.table([{ label: 'Window feature the detector used' }, { label: 'Share of its gain', r: 1 }, { label: 'Player, median', r: 1 }, { label: 'Bots, median', r: 1 }], function () {
      return (D.det || []).map(function (t) { return [t[0], F(100 * t[1], 1) + ' %', F(t[2], 3), F(t[3], 3)]; });
    });
  });

  /* ---------- H9: calculator ---------- */
  LR.ride('hli-calc', function (ctx) {
    var L = H.latest, B = H.best, P = H.pools.P || {}, st = { seg: L.seg, auc: L.auc }, s1, s2;
    var ro = ctx.readouts([{ k: 'c', label: 'Detector factor C' }, { k: 'h', label: 'HLI v3', hot: true }, { k: 'need', label: 'AUC needed for 90' }]);
    var V = ctx.svg({ ratio: 0.46, min: 240, max: 340 }, function (svg, W, Hh) {
      var A = LR.axes(svg, W, Hh, { m: [16, 16, 40, 44], x: { d: [0.45, 1], ticks: [0.5, 0.6, 0.7, 0.8, 0.9, 1], fmt: function (t) { return F(t, 1); }, label: 'Detector AUC (0.5 = cannot tell, 1 = always tells)' }, y: { d: [0, 100], ticks: [0, 20, 40, 60, 80, 100], label: 'HLI v3' } });
      LR.refline(svg, A, H.target, 'Target ' + H.target);
      var pts = []; for (var i = 0; i <= 220; i++) { var a = 0.45 + 0.55 * i / 220; pts.push([A.X(a), A.Y(hliOf(st.seg, a))]); }
      svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-s1' }));
      LR.vline(svg, A.X(AUC_REF), A.y1, A.y0, 'st-grid'); LR.label(svg, A.X(AUC_REF) + 4, A.y0 - 6, 'reference ' + F(AUC_REF, 3), '');
      var v = hliOf(st.seg, st.auc);
      LR.dot(svg, A.X(st.auc), A.Y(v), 7, 'f-s1');
      LR.label(svg, A.X(st.auc) + (st.auc > 0.86 ? -10 : 10), A.Y(v) - 10, F(v, 1), 't-b', st.auc > 0.86 ? 'end' : 'start');
      var needC = Math.pow((H.target / 100) / Math.pow(st.seg / 100, 1 - W_C), 1 / W_C);
      ro.set('c', F(cOf(st.auc), 3)); ro.set('h', F(v, 2)); ro.set('need', needC > 1 ? 'out of reach' : F(1 - needC * (1 - AUC_REF), 3));
      ctx.say(needC > 1 ? 'At a segment mean of ' + F(st.seg, 1) + ' a score of 90 is out of reach even with a detector at chance.' : v >= H.target ? 'This combination reaches the target.' : 'For 90 at this segment mean the detector may reach at most ' + F(1 - needC * (1 - AUC_REF), 3) + '.');
    });
    s1 = ctx.slider({ label: 'Segment mean', min: 40, max: 100, step: 0.1, value: st.seg, dec: 1, on: function (v) { st.seg = v; V.redraw(); } });
    s2 = ctx.slider({ label: 'Detector AUC', min: 0.45, max: 1, step: 0.001, value: st.auc, dec: 3, on: function (v) { st.auc = v; V.redraw(); } });
    function load(seg, auc) { st.seg = seg; st.auc = auc; s1.set(seg, true); s2.set(auc, true); V.redraw(); }
    ctx.button('Last run on v3 ' + L.tag, function () { load(L.seg, L.auc); }, 'go');
    ctx.button('Best run ' + B.tag, function () { load(B.seg, B.auc); });
    if (P.seg) ctx.button('Shipped profile, pooled', function () { load(P.seg, P.auc); });
    ctx.button('No gate trips, 96.3', function () { load(96.3, st.auc); });
    ctx.button('The player', function () { load(H.human_mean, 0.5); });
  });

  /* ---------- H10: every run ---------- */
  LR.ride('hli-runs', function (ctx) {
    var M = { hli: { label: 'HLI v3', d: [20, 100], ticks: [20, 40, 60, 80, 100], dec: 2 }, seg: { label: 'Segment mean', d: [20, 100], ticks: [20, 40, 60, 80, 100], dec: 2 }, auc: { label: 'Detector AUC', d: [0.45, 1], ticks: [0.5, 0.6, 0.7, 0.8, 0.9, 1], dec: 3 }, gate: { label: 'Gate mean', d: [0.4, 1], ticks: [0.4, 0.6, 0.8, 1], dec: 3 } };
    var st = { m: 'hli', sel: RUNS.length - 1, hov: -1 }, n = RUNS.length, geom = null;
    var detail = h('div', { class: 'detail', 'aria-live': 'polite' });
    function showDetail() {
      var r = RUNS[st.sel]; LR.clear(detail);
      detail.appendChild(h('h5', { text: r.tag + '  ·  ' + r.time + (r.bad ? '  ·  not a valid run' : '') }));
      if (r.bad) detail.appendChild(h('p', { text: r.bad }));
      detail.appendChild(h('p', { text: r.note || 'No note in the record.' }));
      detail.appendChild(h('dl', { class: 'kv' }, [['HLI v3', F(r.hli) + (r.lo != null ? '  (80 % interval ' + F(r.lo, 1) + ' to ' + F(r.hi, 1) + ')' : '')], ['Segment mean', F(r.seg)], ['Detector AUC and factor C', F(r.auc, 3) + '  and  ' + F(r.C, 3)], ['Gate mean', F(r.gate, 3)],
        ['Samples per second on the 4 maps', (r.hz || []).join(', ')], ['Costliest measures', (r.tells || []).join(', ')], ['Kills per death, accuracy', F(r.kd) + ',  ' + F(100 * r.acc, 1) + ' %'], ['Pool', r.pool ? H.pools[r.pool].label : 'none']]
        .map(function (x) { return [h('dt', { text: x[0] }), h('dd', { class: 'num', text: x[1] })]; })));
    }
    var V = ctx.svg({ ratio: 0.5, min: 300, max: 430 }, function (svg, W, Hh) {
      var m = M[st.m], A = LR.axes(svg, W, Hh, { m: [18, 14, 42, 46], x: { d: [0.3, n + 0.7], ticks: [1].concat(RUNS.map(function (r, i) { return i + 1; }).filter(function (i) { return i % (W > 640 ? 10 : 20) === 0; })), fmt: function (t) { return 'v3i' + (t < 10 ? '0' : '') + t; }, label: 'Bench run, in order of time' }, y: { d: m.d, ticks: m.ticks, fmt: function (t) { return m.dec === 3 ? F(t, 1) : String(t); }, label: m.label } });
      geom = A;
      if (st.m === 'hli' || st.m === 'seg') { LR.refline(svg, A, H.target, 'Target ' + H.target); svg.appendChild(h('line', { x1: A.x0, x2: A.x1, y1: A.Y(H.human_mean), y2: A.Y(H.human_mean), class: 'st-axis' })); LR.label(svg, A.x0 + 4, A.Y(H.human_mean) - 5, 'The player ' + F(H.human_mean), 't-ink'); }
      if (st.m === 'auc') { LR.refline(svg, A, 0.72, 'Needed for 90 (about 0.72)'); svg.appendChild(h('line', { x1: A.x0, x2: A.x1, y1: A.Y(AUC_REF), y2: A.Y(AUC_REF), class: 'st-axis' })); LR.label(svg, A.x1, A.Y(AUC_REF) + 14, 'Reference ' + F(AUC_REF, 3) + ' (no cost below)', 't-ink', 'end'); }
      if (st.m === 'hli') {
        var best = -1, pts = [];
        RUNS.forEach(function (r, i) { if (!r.bad && r.hli > best) { if (pts.length) pts.push([A.X(i + 1), A.Y(best)]); best = r.hli; pts.push([A.X(i + 1), A.Y(best)]); } });
        pts.push([A.X(n), A.Y(best)]);
        svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-muted', style: 'stroke-width:1.5', opacity: 0.6 }));
        LR.label(svg, A.X(n) - 2, A.Y(best) - 7, 'best so far', '', 'end');
      }
      var selX = A.X(st.sel + 1); svg.appendChild(h('line', { x1: selX, x2: selX, y1: A.y1, y2: A.y0, class: 'st-accent', 'stroke-width': 1.5 }));
      RUNS.forEach(function (r, i) {
        var v = r[st.m]; if (v == null) return;
        var x = A.X(i + 1), y = A.Y(LR.clamp(v, m.d[0], m.d[1])), cls = r.pool ? POOL_CLS[r.pool] : null;
        if (st.m === 'hli' && r.lo != null) svg.appendChild(h('line', { x1: x, x2: x, y1: A.Y(Math.max(m.d[0], r.lo)), y2: A.Y(Math.min(m.d[1], r.hi)), class: cls ? 'st-' + cls : 'st-muted', 'stroke-width': 1.5, opacity: 0.55 }));
        if (r.bad) svg.appendChild(h('circle', { cx: x, cy: y, r: 4, class: 'f-panel st-muted', 'stroke-width': 1.6 }));
        else LR.dot(svg, x, y, i === st.sel || i === st.hov ? 6.5 : 4.5, cls ? 'f-' + cls : 'f-muted');
      });
    });
    function nearest(e) { var r = V.el.getBoundingClientRect(), x = (e.clientX - r.left) * (V.W / r.width), i = Math.round((x - geom.x0) / (geom.x1 - geom.x0) * (n + 0.4) + 0.3) - 1; return isNaN(i) ? st.sel : LR.clamp(i, 0, n - 1); }
    function tipFor(i) { var r = RUNS[i]; return [r.tag + '  ·  ' + r.time, ['HLI v3', F(r.hli)], ['Segment mean', F(r.seg)], ['Detector AUC', F(r.auc, 3)], ['Gate mean', F(r.gate, 3)], r.bad ? 'Not a valid run' : (r.pool ? H.pools[r.pool].label : 'Press to keep this run selected')]; }
    V.el.addEventListener('pointermove', function (e) { if (!geom) return; var i = nearest(e); if (i !== st.hov) { st.hov = i; V.redraw(); } LR.tip.show(e.clientX, e.clientY, tipFor(i)); });
    V.el.addEventListener('pointerleave', function () { st.hov = -1; V.redraw(); LR.tip.hide(); });
    V.el.addEventListener('click', function (e) { if (!geom) return; st.sel = nearest(e); V.redraw(); showDetail(); });
    V.el.setAttribute('tabindex', '0');
    V.el.addEventListener('keydown', function (e) { if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') { e.preventDefault(); st.sel = LR.clamp(st.sel + (e.key === 'ArrowLeft' ? -1 : 1), 0, n - 1); V.redraw(); showDetail(); } });
    ctx.legend([{ c: 'muted', label: 'Bench run' }, { c: 's1', label: 'Profile v3i27, benched again on 12-14' }, { c: 's2', label: 'Candidate N' }, { c: 's3', label: 'Candidate P (shipped)' }, { c: 'muted', label: 'Hollow: not a valid run', kind: 'ln' }]);
    ctx.stage.appendChild(detail);
    ctx.seg({ label: 'Measure', options: [['hli', 'HLI v3'], ['seg', 'Segment mean'], ['auc', 'Detector AUC'], ['gate', 'Gate mean']], value: 'hli', on: function (v) { st.m = v; V.redraw(); } });
    ctx.button('Previous run', function () { st.sel = Math.max(0, st.sel - 1); V.redraw(); showDetail(); });
    ctx.button('Next run', function () { st.sel = Math.min(n - 1, st.sel + 1); V.redraw(); showDetail(); });
    ctx.button('Best run', function () { st.sel = RUNS.indexOf(H.best); if (st.sel < 0) st.sel = RUNS.map(function (r) { return r.tag; }).indexOf(H.best.tag); V.redraw(); showDetail(); });
    ctx.table([{ label: 'Run' }, { label: 'Time' }, { label: 'HLI v3', r: 1 }, { label: '80 % interval', r: 1 }, { label: 'Segment mean', r: 1 }, { label: 'AUC', r: 1 }, { label: 'Gate', r: 1 }, { label: 'Note' }], function () {
      return RUNS.slice().reverse().map(function (r) { return [r.tag + (r.bad ? ' (not valid)' : ''), r.time, F(r.hli), r.lo != null ? F(r.lo, 1) + ' to ' + F(r.hi, 1) : '', F(r.seg), F(r.auc, 3), F(r.gate, 3), r.note || '']; });
    });
    showDetail();
  });

  /* ---------- H11: bench lottery ---------- */
  LR.ride('hli-noise', function (ctx) {
    var B = H.pools.base || { mean: 79, sd: 4.4, tags: [] }, real = (B.tags || []).map(function (t) { return runOf(t).hli; });
    var rnd = LR.rng(20261214), draws = [], st = { n: 1, gap: 2 };
    var ro = ctx.readouts([{ k: 'k', label: 'Simulated runs', v: '0' }, { k: 'm', label: 'Their mean', v: 'n/a' }, { k: 'rg', label: 'Lowest to highest', v: 'n/a' }, { k: 'w', label: 'Wrong call', hot: true }]);
    var V = ctx.svg({ ratio: 0.36, min: 220, max: 280 }, function (svg, W, Hh) {
      var x0 = 18, x1 = W - 18, lo = 62, hi = 98, y = Hh - 44, X = function (v) { return x0 + (x1 - x0) * (LR.clamp(v, lo, hi) - lo) / (hi - lo); };
      svg.appendChild(h('line', { x1: x0, x2: x1, y1: y, y2: y, class: 'st-axis' }));
      for (var t = 65; t <= 95; t += 5) { svg.appendChild(h('line', { x1: X(t), x2: X(t), y1: y, y2: y + 5, class: 'st-axis' })); LR.label(svg, X(t), y + 19, String(t), '', 'middle'); }
      LR.label(svg, x0, 12, 'Simulated draws (dots) and the ' + real.length + ' real baseline runs (ticks)', 't-ink');
      real.forEach(function (v) { svg.appendChild(h('line', { x1: X(v), x2: X(v), y1: y + 24, y2: y + 38, class: 'st-ink', 'stroke-width': 2.5 })); });
      LR.vline(svg, X(B.mean), 20, y, 'st-ref'); LR.label(svg, X(B.mean) + 5, 28, 'true mean ' + F(B.mean, 1), 't-ink');
      var lv = {};
      draws.forEach(function (v) { var b = Math.round(X(v) / 9); lv[b] = (lv[b] || 0) + 1; if (lv[b] * 9 < y - 30) LR.dot(svg, b * 9, y - 8 - (lv[b] - 1) * 9, 4, 'f-s1'); });
      var p = LR.ncdf(-st.gap * Math.sqrt(st.n) / (B.sd * Math.SQRT2));
      ro.set('k', String(draws.length)); ro.set('m', draws.length ? F(LR.mean(draws)) : 'n/a');
      ro.set('rg', draws.length ? F(Math.min.apply(null, draws), 1) + ' to ' + F(Math.max.apply(null, draws), 1) : 'n/a');
      ro.set('w', st.gap === 0 ? '50 %' : F(100 * p, 0) + ' %');
      ctx.say('For two profiles ' + F(st.gap, 1) + ' points apart with ' + st.n + (st.n === 1 ? ' run' : ' runs') + ' each, the worse profile ranks ahead in ' + (st.gap === 0 ? '50' : F(100 * p, 0)) + ' % of comparisons.');
    });
    function add(k) { for (var i = 0; i < k; i++) draws.push(B.mean + B.sd * LR.gauss(rnd)); V.redraw(); }
    ctx.button('Run one bench', function () { add(1); }, 'go');
    ctx.button('Run 20', function () { add(20); });
    ctx.button('Clear', function () { draws = []; V.redraw(); });
    ctx.slider({ label: 'True gap between two profiles', min: 0, max: 10, step: 0.5, value: st.gap, dec: 1, unit: 'points', on: function (v) { st.gap = v; V.redraw(); } });
    ctx.slider({ label: 'Runs per profile', min: 1, max: 10, step: 1, value: st.n, on: function (v) { st.n = v; V.redraw(); } });
  });

  /* ---------- H12: learning curve ---------- */
  LR.ride('hli-sufficiency', function (ctx) {
    var S = H.suff || [];
    ctx.svg({ ratio: 0.5, min: 260, max: 360 }, function (svg, W, Hh) {
      var A = LR.axes(svg, W, Hh, { m: [18, 16, 42, 44], x: { d: [1, 25], ticks: [2, 4, 6, 8, 10, 12, 16, 20, 24], label: 'Matches used to build the reference' }, y: { d: [0, 100], ticks: [0, 20, 40, 60, 80, 100], label: 'Score of unseen matches' } });
      svg.appendChild(h('rect', { x: A.X(1), y: A.y1, width: A.X(5) - A.X(1), height: A.y0 - A.y1, class: 'f-s8', opacity: 0.08 }));
      LR.label(svg, A.X(1) + 5, A.y1 + 14, 'too little play', 't-ink');
      [[2, 's1', 'PSI'], [4, 's2', 'HLI']].forEach(function (sr) {
        var pts = S.map(function (r) { return [A.X(r[0]), A.Y(r[sr[0]])]; });
        svg.appendChild(h('path', { d: LR.path(pts), class: 'ln st-' + sr[1] }));
        S.forEach(function (r) {
          var x = A.X(r[0]), m = r[sr[0]], sd = r[sr[0] + 1];
          svg.appendChild(h('line', { x1: x, x2: x, y1: A.Y(Math.min(100, m + sd)), y2: A.Y(Math.max(0, m - sd)), class: 'st-' + sr[1], 'stroke-width': 1.5, opacity: 0.6 }));
          LR.dot(svg, x, A.Y(m), 5, 'f-' + sr[1]);
          LR.hit(svg, x - 9, A.Y(m) - 9, 18, 18, function () { return [r[0] + ' matches, about ' + F(r[1], 0) + ' minutes alive', [sr[2] + ' on unseen matches', F(m, 1) + ' ± ' + F(sd, 1)]]; }, null, sr[2] + ' with ' + r[0] + ' matches: ' + F(m, 1));
        });
        var last = S[S.length - 1]; if (last) LR.label(svg, A.X(last[0]) - 6, A.Y(last[sr[0]]) + (sr[0] === 2 ? 18 : -10), sr[2], 't-b', 'end');
      });
    });
    ctx.legend([{ c: 's1', label: 'PSI (match to this player)' }, { c: 's2', label: 'HLI (match to a human)' }]);
    ctx.table([{ label: 'Matches', r: 1 }, { label: 'Minutes alive', r: 1 }, { label: 'PSI, mean', r: 1 }, { label: 'PSI, SD', r: 1 }, { label: 'HLI, mean', r: 1 }, { label: 'HLI, SD', r: 1 }], function () {
      return S.map(function (r) { return [String(r[0]), F(r[1], 1), F(r[2], 1), F(r[3], 1), F(r[4], 1), F(r[5], 1)]; });
    });
  });
})();
