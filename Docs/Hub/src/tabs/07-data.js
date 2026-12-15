/* Data zone. File layout, headers and detector constants are those of ExperimentTelemetryRecorder.cs and
   Tools/validate_telemetry_schema.py; the resampling rule is that of Docs/Research/HLI_v3/HLI_V3_METHOD.md. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function rng(seed) { var a = seed >>> 0; return function () { a = (a + 0x6D2B79F5) >>> 0; var t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }

  /* ---------- D1: the folder ---------- */
  LR.ride('data-files', function (ctx) {
    var FILES = [
      ['Data/SessionState.csv', 0, '2 columns, one line', 'The counter of sessions. A number is used up only when its session was finished, so an abandoned start leaves no gap.', 'The game, when a session starts', 'nextSessionId,lastUpdatedIso\n6,2026-12-10T21:14:03'],
      ['SessionInfo_<session>_<run>.csv', 1, '2 columns (key, value)', 'A record of the machine and the settings: version of the game, processor, graphics card, screen and refresh rate, mouse, sensitivity, field of view, and a SHA-256 hash of the session settings.', 'Anyone who asks later under which conditions a session ran', 'key,value\nsystem.gpu,(name of the card)\ndisplay.refreshHz,240\nlr2.fov,90'],
      ['SessionLog_<session>_<run>.csv', 1, '21 columns, one row per finished match', 'The list of matches: map, mode, scores, kills and deaths of the player, hit rate, and the frame times of the match.', 'A first look at a session', 'match_index,map,mode,duration_s,human_kills,avg_frame_ms\n1,LR2_Saltworks,FFA,180.0,14,6.7'],
      ['Ratings_<session>_<run>.csv', 1, '8 columns, optional', 'The rating from 0 to 100 that the player gave after each match, with a note.', 'The comparison of ratings with the index', 'queue_idx,label,condition,rating_0_100,note\n3,MATCH 3,(hidden),68,'],
      ['match_01_<condition>/Ticks_*.csv', 2, '71 columns, one row per soldier and sample', 'The film of the match in numbers: position, view, turn steps of hand and recoil, keys, stance, weapon, target and aim error.', 'The index, the replay, the fitting of the bots', 'match_time,participant_id,yaw,pitch,raw_look_dx,recoil_dy\n12.407,1,84.31,2.10,0.42,-0.18'],
      ['match_01_<condition>/Events_*.csv', 2, '19 columns, one row per event', 'Shots, hits, kills, deaths, reloads, jumps, grenades, and the moment an enemy came into view.', 'Reaction times, the choice of moments, the replay of shots', 'match_time,event_type,actor_id,target_id,dist_m\n12.611,FIRST_SHOT_ON_TARGET,1,4,17.3'],
      ['match_01_<condition>/Flicks_*.csv', 2, '20 columns, one row per flick', 'Every fast jump of the view with duration, angle, peak speed, straightness and overshoot.', 'The flick measures of the index', 'duration_s,start_ang_deg,peak_ang_vel,time_to_peak_frac\n0.142,23.6,412.0,0.38'],
      ['match_01_<condition>/Recoil_*.csv', 2, '20 columns, one row per shot', 'For every shot of a burst: the kick, the pull-down of the hand, the drift that remained, and whether it hit.', 'The recoil measures of the index', 'burst_id,shot_idx,weapon,recoil_kick_pitch,raw_pulldown_pitch\n7,3,AK12,0.52,0.44'],
      ['match_01_<condition>/Targets_*.csv', 2, '19 columns, optional', 'Position, speed and health of Aim Lab targets and seeker drones.', 'Aim Lab results', 'match_time,target_id,target_type,alive,speed\n3.200,2,aimlab,1,2.5'],
      ['match_01_<condition>/Summary_*.csv', 2, '31 columns, one row per soldier', 'Totals of the match: kills, deaths, shots, hits, damage, reloads, shares of time crouched, aiming and sprinting.', 'Tables of results', 'display_name,kills,deaths,acc_pct,crouch_duty\n(name),14,9,18.2,0.01'],
      ['match_01_<condition>/Meta_*.json', 2, 'one JSON object', 'Schema version, the sample rate asked for and measured, the row counts of the other files, the input settings, the bounds of the map, and the frame times.', 'The checker, and every tool before it trusts a folder', '{"schemaVersion":5,"measuredSampleHz":151.3,\n "frameDelivery":{"avgFrameMs":6.6,"p99FrameMs":9.8}}'],
      ['match_01_<condition>/Pose_*.lr2p', 2, 'binary, about 1 KB per soldier and sample', 'The pose of every bone of every soldier, 60 times per second, without loss.', 'Replays that show the recorded animation', '(binary: "LR2P", version 2, blocks of 240 samples)'],
      ['match_01_<condition>/LlmCalls_*.jsonl', 2, 'one JSON line per call, optional', 'Every call to the language model: report, answer, status, time, tokens. No keys.', 'The LLM studies', '{"mode":"Commander","http":200,"rtt":0.33,"issued":2,"rejected":0}']
    ];
    var s = { i: 4 }, list = h('div', { class: 'pipeline' }), det = h('div', { class: 'detail', 'aria-live': 'polite' }), btns = [];
    function show() {
      var f = FILES[s.i]; btns.forEach(function (b, i) { b.setAttribute('aria-pressed', i === s.i ? 'true' : 'false'); });
      LR.clear(det); det.appendChild(h('h5', { text: f[0].replace('match_01_<condition>/', '') }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Size' }), h('dd', { text: f[2] }), h('dt', { text: 'Holds' }), h('dd', { text: f[3] }), h('dt', { text: 'Read by' }), h('dd', { text: f[4] })));
      det.appendChild(h('div', { class: 'wire', text: f[5] })); det.appendChild(h('p', { class: 'cap', text: 'Sample with made-up values and a selection of the columns.' }));
    }
    FILES.forEach(function (f, i) {
      var b = h('button', { type: 'button', class: 'pstep', style: 'text-align:left;cursor:pointer;box-sizing:border-box;width:calc(100% - ' + (f[1] * 14) + 'px);margin-left:' + (f[1] * 14) + 'px', onclick: function () { ctx.touch(); s.i = i; show(); } },
        h('span', { class: 'n', text: f[1] === 0 ? 'D' : f[1] === 1 ? 'S' : 'M' }), h('span', { class: 'b' }, h('b', { text: f[0], style: 'font-family:var(--mono);font-size:12.5px;overflow-wrap:anywhere' }), h('span', { text: f[2] })));
      btns.push(b); list.appendChild(b);
    });
    ctx.stage.appendChild(det); ctx.stage.appendChild(h('p', { class: 'cap', text: 'D: data root. S: one per session. M: one per match.' })); ctx.stage.appendChild(list);
    show();
  });

  /* ---------- D2: all tick columns ---------- */
  LR.ride('data-columns', function (ctx) {
    var G = { id: 'Identity', body: 'Body', view: 'View', input: 'Input', weapon: 'Weapon', state: 'State', target: 'Target', world: 'Surroundings', bot: 'Bot' };
    var C = [
      ['session_id', 'id', 'text', 'Number and name of the session.'], ['run_id', 'id', 'text', 'Four characters that make each run unique.'], ['match_index', 'id', 'count', 'Number of the match within the session.'],
      ['condition_tag', 'id', 'text', 'Who played: the player or bots only, and how many bots of each kind.'], ['match_time', 'id', 's', 'Seconds since the match began.'], ['participant_id', 'id', 'number', 'Number of the soldier in this match.'],
      ['display_name', 'id', 'text', 'Name shown in the game.'], ['is_human', 'id', '0 or 1', '1 for the player, 0 for a bot.'], ['archetype', 'id', 'text', 'Kind of bot: HumanLike, DumbRobotic, LlmEnhanced or HumanFitted.'],
      ['difficulty', 'id', '0 to 4', 'Skill level, Recruit to God.'], ['team', 'id', 'text', 'Team of the soldier.'], ['alive', 'state', '0 or 1', 'Whether the soldier is alive at this sample.'],
      ['pos_x', 'body', 'm', 'Position on the map, east and west.'], ['pos_y', 'body', 'm', 'Height.'], ['pos_z', 'body', 'm', 'Position on the map, north and south.'],
      ['vel_x', 'body', 'm/s', 'Velocity, east and west.'], ['vel_y', 'body', 'm/s', 'Velocity, up and down.'], ['vel_z', 'body', 'm/s', 'Velocity, north and south.'], ['speed', 'body', 'm/s', 'Speed of the soldier.'],
      ['yaw', 'view', 'deg', 'Direction of the view, left and right.'], ['pitch', 'view', 'deg', 'Direction of the view, up and down. Positive looks down.'],
      ['raw_look_dx', 'view', 'deg', 'Turn made by the hand since the last row. Positive turns right.'], ['raw_look_dy', 'view', 'deg', 'Turn made by the hand since the last row. Positive turns down.'],
      ['recoil_dx', 'view', 'deg', 'Turn made by the recoil since the last row, sideways.'], ['recoil_dy', 'view', 'deg', 'Turn made by the recoil since the last row. Negative is the upward kick.'],
      ['ang_vel_yaw', 'view', 'deg/s', 'Turning speed, left and right.'], ['ang_vel_pitch', 'view', 'deg/s', 'Turning speed, up and down.'],
      ['move_x', 'input', '-1 to 1', 'Smoothed movement input, left and right.'], ['move_y', 'input', '-1 to 1', 'Smoothed movement input, forward and back.'],
      ['is_sprinting', 'input', '0 or 1', 'Sprinting.'], ['is_crouching', 'input', '0 or 1', 'Crouched.'], ['is_proning', 'input', '0 or 1', 'Lying down.'], ['is_aiming', 'input', '0 or 1', 'The sight is raised.'],
      ['aim_blend', 'weapon', '0 to 1', 'How far the sight is raised, from hip (0) to fully aimed (1).'], ['lean', 'input', '-1 to 1', 'Lean to the left or right.'], ['is_firing', 'input', '0 or 1', 'The trigger is held.'], ['is_reloading', 'weapon', '0 or 1', 'A reload is running.'],
      ['weapon', 'weapon', 'text', 'Gun in the hands.'], ['ammo_mag', 'weapon', 'count', 'Rounds left in the magazine.'], ['hp', 'state', 'points', 'Health.'], ['armor', 'state', 'points', 'Armour.'],
      ['has_visible_enemy', 'target', '0 or 1', 'An enemy is inside the view with a free line of sight.'], ['nearest_enemy_dist', 'target', 'm', 'Distance to the nearest visible or tracked enemy.'],
      ['err_yaw_deg', 'target', 'deg', 'Aim error to the chest of the target, sideways. Positive: the crosshair is to the right.'], ['err_pitch_deg', 'target', 'deg', 'Aim error to the chest, up and down. Positive: the crosshair is above.'], ['err_total_deg', 'target', 'deg', 'Total aim error.'],
      ['enemy_vel_lat', 'target', 'm/s', 'Speed of the target across the view. Positive moves to the right.'], ['near_cover_dist', 'world', 'm', 'Distance to the nearest cover point.'],
      ['bot_goal', 'bot', 'text', 'Current goal of the bot brain, such as Engage or Flank.'], ['bot_order', 'bot', 'text', 'Active order from a language model or from the player.'], ['is_flicking', 'view', '0 or 1', 'The flick detector is inside a flick.'],
      ['has_los_360', 'target', '0 or 1', 'An enemy has a free line of sight to the soldier from any direction, also from behind.'], ['visible_enemy_count', 'target', 'count', 'Number of enemies in view.'],
      ['target_id', 'target', 'number', 'The enemy that the aim error refers to. 0 if there is none.'], ['target_in_fov', 'target', '0 or 1', 'That enemy is unobstructed and inside the view.'],
      ['is_grounded', 'body', '0 or 1', 'Feet on the ground.'], ['is_sliding', 'body', '0 or 1', 'Sliding.'], ['raw_wasd_x', 'input', '-1, 0, 1', 'The A and D keys as pressed, without smoothing.'], ['raw_wasd_y', 'input', '-1, 0, 1', 'The S and W keys as pressed, without smoothing.'],
      ['incoming_hit_rel_yaw', 'state', 'deg', 'Direction of the last hit taken, relative to the view.'], ['incoming_hit_age_s', 'state', 's', 'Seconds since that hit. -1 if there was none.'],
      ['optic', 'weapon', 'text', 'Sight on the gun, or Iron for iron sights.'], ['virtual_keymask', 'input', 'bit mask', 'The keys a bot is pressing, with the same bits as the keycaps of the debug view.'],
      ['bot_planned_action', 'bot', 'text', 'Goal of the bot and its current timed step.'], ['llm_mode', 'bot', 'text', 'LLM mode of the commander of this bot.'], ['llm_last_rtt_s', 'bot', 's', 'Round trip of the last call to the model.'],
      ['kills', 'state', 'count', 'Kills so far in the match.'], ['deaths', 'state', 'count', 'Deaths so far in the match.'],
      ['crosshair_ray_dist', 'world', 'm', 'Distance to whatever the crosshair points at.'], ['wall_clear_left', 'world', 'm', 'Free space to the left of the soldier.'], ['wall_clear_right', 'world', 'm', 'Free space to the right of the soldier.']
    ];
    var s = { g: 'all', q: '', i: 21 }, grid = h('div', { class: 'chips' }), det = h('div', { class: 'detail', 'aria-live': 'polite' });
    var ro = ctx.readouts([{ k: 'n', label: 'Columns shown', hot: true }]);
    function ver(i) { return i < 51 ? 2 : i < 61 ? 3 : i < 68 ? 4 : 5; }
    function show() {
      LR.clear(grid); var n = 0, q = s.q.toLowerCase();
      C.forEach(function (c, i) {
        if (s.g !== 'all' && c[1] !== s.g) return; if (q && (c[0] + ' ' + c[3]).toLowerCase().indexOf(q) < 0) return; n++;
        grid.appendChild(h('button', { type: 'button', class: 'chip', style: 'font-family:var(--mono);font-size:12px', 'aria-pressed': i === s.i ? 'true' : 'false', text: (i + 1) + ' ' + c[0], onclick: function () { s.i = i; show(); } }));
      });
      if (!n) grid.appendChild(h('p', { class: 'cap', text: 'No column matches.' }));
      ro.set('n', n + ' of ' + C.length);
      var c = C[s.i]; LR.clear(det); det.appendChild(h('h5', { text: 'Column ' + (s.i + 1) + ': ' + c[0] }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Group' }), h('dd', { text: G[c[1]] }), h('dt', { text: 'Unit' }), h('dd', { text: c[2] }), h('dt', { text: 'Meaning' }), h('dd', { text: c[3] }), h('dt', { text: 'In the file since' }), h('dd', { text: 'schema ' + ver(s.i) })));
    }
    ctx.stage.appendChild(det); ctx.stage.appendChild(grid);
    ctx.seg({ label: 'Group', options: [['all', 'All']].concat(Object.keys(G).map(function (k) { return [k, G[k]]; })), value: 'all', on: function (v) { s.g = v; show(); } });
    LR.textField(ctx, 'Search', 'for example recoil, enemy, key', function (v) { s.q = v; show(); });
    show();
  });

  /* ---------- D3: resampling ---------- */
  LR.ride('data-resample', function (ctx) {
    var T = 0.5, BIN = 0.025, s = { fps: 150 };
    var ro = ctx.readouts([{ k: 'r', label: 'Rows per 40 Hz bin' }, { k: 't', label: 'Total turn in the rows and in the bins' }, { k: 'p', label: 'Peak speed seen in the rows' }, { k: 'b', label: 'Peak speed seen in the bins', hot: true }, { k: 'x', label: 'Flick detector measures' }]);
    function yaw(t) { var u = LR.clamp((t - 0.13) / 0.15, 0, 1); return 30 * u * u * (3 - 2 * u) + 4 * t; }
    var V = ctx.svg({ ratio: 0.5, min: 240, max: 320, label: 'Turning speed of a view over half a second, as rows of a recording and as 40 Hz bins' }, function (svg, W, H) {
      var r = rng(77 + s.fps), rows = [], t = 0, prev = 0, i;
      while (t < T) { t += (1 / s.fps) * (0.85 + 0.3 * r()); if (t > T) break; rows.push([t, yaw(t) - yaw(prev), t - prev]); prev = t; }
      var bins = [], nb = Math.round(T / BIN); for (i = 0; i < nb; i++) bins.push(0);
      rows.forEach(function (w) { var b = Math.min(nb - 1, Math.floor(w[0] / BIN)); bins[b] += w[1]; });
      var pkR = 0, pkB = 0, sumR = 0, sumB = 0; rows.forEach(function (w) { pkR = Math.max(pkR, w[1] / w[2]); sumR += w[1]; }); bins.forEach(function (b) { pkB = Math.max(pkB, b / BIN); sumB += b; });
      var A = LR.axes(svg, W, H, { m: [12, 14, 40, 50], x: { d: [0, T], ticks: [0, 0.1, 0.2, 0.3, 0.4, 0.5], fmt: function (v) { return F(v, 1); }, label: 'Time (s)' }, y: { d: [0, 380], ticks: [0, 100, 200, 300], label: 'Turning speed (deg/s)' } });
      bins.forEach(function (b, k) { var x = A.X(k * BIN) + 1, w = A.X(BIN) - A.X(0) - 2; svg.appendChild(h('rect', { x: x, y: A.Y(Math.min(380, b / BIN)), width: Math.max(1, w), height: Math.max(0, A.y0 - A.Y(Math.min(380, b / BIN))), rx: 2, class: 'f-s2', opacity: 0.55 })); });
      var tr = []; for (i = 0; i <= 200; i++) { var tt = T * i / 200; tr.push([A.X(tt), A.Y((yaw(tt + 0.0005) - yaw(tt - 0.0005)) / 0.001)]); }
      svg.appendChild(h('path', { d: LR.path(tr), class: 'ln st-ink', 'stroke-width': 1.2 }));
      rows.forEach(function (w) { svg.appendChild(h('circle', { cx: A.X(w[0]), cy: A.Y(Math.min(380, w[1] / w[2])), r: 2.6, class: 'f-s1' })); });
      ro.set('r', F(rows.length / nb, 1)); ro.set('t', F(sumR, 1) + ' deg and ' + F(sumB, 1) + ' deg'); ro.set('p', F(pkR, 0) + ' deg/s'); ro.set('b', F(pkB, 0) + ' deg/s');
      ro.set('x', s.fps >= 100 ? 'used (100 Hz or more)' : 'left out (below 100 Hz)');
    });
    ctx.legend([{ c: 'ink', label: 'True speed', kind: 'ln' }, { c: 's1', label: 'Rows of the recording' }, { c: 's2', label: '40 Hz bins read by the index' }]);
    ctx.slider({ label: 'Frame rate of the recording', min: 30, max: 240, step: 1, value: s.fps, unit: 'f/s', on: function (v) { s.fps = v; V.redraw(); } });
    ctx.button('Old editor bench, 42 f/s', function () { s.fps = 42; V.redraw(); }); ctx.button('Bench in the play build, 80 f/s', function () { s.fps = 80; V.redraw(); }); ctx.button('Player session, 150 f/s', function () { s.fps = 150; V.redraw(); });
  });

  /* ---------- D4: flick detector ---------- */
  LR.ride('data-flick', function (ctx) {
    var d = { inF: false, t0: 0, x0: 0, y0: 0, peak: 0, tPeak: 0, path: 0, low: 0, lastT: 0, lastX: 0, lastY: 0 };
    var s = { x: null, y: null, t: 0, lastEv: 0, now: 0, speed: 0, hist: [], trail: [], rows: [], note: 'No movement yet.', scale: 1 };
    var ro = ctx.readouts([{ k: 'st', label: 'Detector', hot: true }, { k: 'n', label: 'Flicks recorded' }, { k: 'l', label: 'Last movement' }]);
    var wire = h('div', { class: 'wire' });
    function feed(x, y, dt, now) {
      var step = s.x == null ? 0 : Math.sqrt(Math.pow(x - s.x, 2) + Math.pow(y - s.y, 2)), v = dt > 0 ? step / dt : 0;
      s.x = x; s.y = y; s.speed = v; s.hist.push([now, v]); while (s.hist.length && s.hist[0][0] < now - 3) s.hist.shift();
      if (!d.inF) { if (v >= 95) { d.inF = true; d.t0 = now; d.x0 = x; d.y0 = y; d.peak = v; d.tPeak = now; d.path = step; d.low = 0; d.lastT = now; d.lastX = x; d.lastY = y; } return; }
      d.path += step; if (v > d.peak) { d.peak = v; d.tPeak = now; }
      if (v >= 35) { d.low = 0; d.lastT = now; d.lastX = x; d.lastY = y; } else d.low += dt;
      var dwell = d.low >= 0.035;
      if (dwell || now - d.t0 > 0.75) {
        d.inF = false;
        var endT = dwell ? d.lastT : now, ex = dwell ? d.lastX : x, ey = dwell ? d.lastY : y, el = Math.max(0.001, endT - d.t0), net = Math.sqrt(Math.pow(ex - d.x0, 2) + Math.pow(ey - d.y0, 2));
        if (el >= 0.04 && net >= 5.5) { s.rows.unshift([el, net, d.peak, LR.clamp((d.tPeak - d.t0) / Math.max(0.01, el), 0, 1), d.path, d.path > 0.01 ? Math.min(1, net / d.path) : 1]); if (s.rows.length > 5) s.rows.pop(); s.note = 'Recorded: ' + F(net, 1) + ' deg in ' + F(el * 1000, 0) + ' ms.'; s.total = (s.total || 0) + 1; }
        else s.note = 'Not kept: ' + (net < 5.5 ? 'the view turned only ' + F(net, 1) + ' deg (5.5 are needed).' : 'it lasted only ' + F(el * 1000, 0) + ' ms (40 are needed).');
        table();
      }
    }
    function table() {
      wire.textContent = s.rows.length ? s.rows.map(function (r) { return 'duration_s ' + F(r[0], 3) + ', start_ang_deg ' + F(r[1], 1) + ', peak_ang_vel ' + F(r[2], 0) + ', time_to_peak_frac ' + F(r[3], 2) + ', path_len_deg ' + F(r[4], 1) + ', straightness_ratio ' + F(r[5], 2); }).join('\n') : '(no flick yet: the rows of Flicks_*.csv appear here)';
      ro.set('n', String(s.total || 0)); ro.set('l', s.note);
    }
    var V = ctx.canvas({ ratio: 0.62, min: 260, max: 380, drag: true, label: 'A pad for fast pointer movements, with a chart of the turning speed below it' }, function (g, W, H) {
      var ph = Math.round(H * 0.6), i; s.scale = 90 / W;
      g.fillStyle = LR.c('bg'); g.fillRect(0, 0, W, ph); g.strokeStyle = LR.c(d.inF ? 'accent' : 'line'); g.lineWidth = d.inF ? 3 : 1; g.strokeRect(1, 1, W - 2, ph - 2);
      for (i = 10; i < 90; i += 10) { g.fillStyle = LR.c('grid'); g.fillRect(i / s.scale, ph - 8, 1, 8); }
      LR.txt(g, 'pad: 90 deg wide', 8, 16, { size: 11 }); LR.txt(g, d.inF ? 'IN A FLICK' : 'idle', W - 8, 16, { size: 12, w: 600, align: 'right', c: LR.c(d.inF ? 'accent' : 'muted') });
      g.strokeStyle = LR.c('s1'); g.lineWidth = 2; g.beginPath(); s.trail.forEach(function (p, k) { if (k) g.lineTo(p[0], p[1]); else g.moveTo(p[0], p[1]); }); g.stroke();
      if (s.trail.length) { var q = s.trail[s.trail.length - 1]; g.beginPath(); g.arc(q[0], q[1], 5, 0, 6.283); g.fillStyle = LR.c('s1'); g.fill(); }
      var y0 = H - 16, y1 = ph + 12, MAXV = 700;
      function Y(v) { return y0 - (y0 - y1) * Math.min(1, v / MAXV); }
      [[95, 'opens at 95 deg/s'], [35, 'closes below 35 deg/s']].forEach(function (th) { g.setLineDash([5, 4]); g.strokeStyle = LR.c('muted'); g.lineWidth = 1; g.beginPath(); g.moveTo(0, Y(th[0])); g.lineTo(W, Y(th[0])); g.stroke(); g.setLineDash([]); });
      LR.txt(g, 'opens at 95 deg/s', W - 6, Y(95) - 4, { size: 10.5, align: 'right' }); LR.txt(g, 'closes below 35', 6, y0 + 12, { size: 10.5 });
      g.strokeStyle = LR.c('s2'); g.lineWidth = 2; g.beginPath(); s.hist.forEach(function (p, k) { var x = W - (s.now - p[0]) / 3 * W; if (k) g.lineTo(x, Y(p[1])); else g.moveTo(x, Y(p[1])); }); g.stroke();
      LR.txt(g, 'turning speed, last 3 s: ' + F(s.speed, 0) + ' deg/s', 6, y1 - 1, { size: 11, c: LR.c('ink') });
      ro.set('st', d.inF ? 'In a flick' : 'Idle');
    });
    ctx.stage.appendChild(wire);
    V.pointer({ move: function (p) { var now = performance.now() / 1000, dt = LR.clamp(now - s.lastEv, 0.001, 0.1); s.lastEv = now; s.now = now; s.trail.push([p.x, p.y]); if (s.trail.length > 40) s.trail.shift(); feed(p.x * s.scale, p.y * s.scale, dt, now); ctx.touch(); } });
    ctx.loop(function (dt) { var now = performance.now() / 1000; s.now = now; if (now - s.lastEv > 0.03 && s.x != null) feed(s.x, s.y, dt, now); V.redraw(); });
    ctx.button('Clear the rows', function () { s.rows = []; s.total = 0; s.note = 'Cleared.'; table(); });
    ctx.button('Play a sample flick', function () {
      var t = performance.now() / 1000, k; s.x = 20; s.y = 20;
      for (k = 1; k <= 14; k++) { var u = k / 14, e = u * u * (3 - 2 * u); feed(20 + 28 * e, 20 + 3 * Math.sin(u * 3.1), 0.01, t + k * 0.01); }
      for (k = 1; k <= 6; k++) feed(48, 20, 0.01, t + 0.14 + k * 0.01);
    });
    table();
  });

  /* ---------- D5: kick and pull-down ---------- */
  LR.ride('data-recoil', function (ctx) {
    var s = { pitch: 0, rows: [], kick: 0, pull: 0 };
    var ro = ctx.readouts([{ k: 'p', label: 'pitch (positive looks down)', hot: true }, { k: 'k', label: 'Sum of recoil_dy' }, { k: 'h', label: 'Sum of raw_look_dy' }, { k: 'n', label: 'Where the view ended' }]);
    var wire = h('div', { class: 'wire' });
    function add(rec, hand) { s.pitch += rec + hand; s.kick += rec; s.pull += hand; s.rows.unshift([rec, hand, s.pitch]); if (s.rows.length > 6) s.rows.pop(); V.redraw(); }
    var V = ctx.svg({ ratio: 0.42, min: 210, max: 260, label: 'A target and a crosshair that rises with each kick and sinks when the hand pulls down' }, function (svg, W, H) {
      var cx = W * 0.3, cy = H * 0.6, sc = 16, y = cy + s.pitch * sc;
      svg.appendChild(h('rect', { x: cx - 26, y: cy - 34, width: 52, height: 84, rx: 12, class: 'f-raised' })); LR.dot(svg, cx, cy - 50, 15, 'f-raised'); LR.dot(svg, cx, cy, 4, 'f-muted');
      LR.label(svg, cx + 34, cy + 4, 'chest of the target', '');
      var yy = LR.clamp(y, 8, H - 8);
      svg.appendChild(h('path', { d: 'M' + (cx - 14) + ' ' + yy + 'H' + (cx - 4) + 'M' + (cx + 4) + ' ' + yy + 'H' + (cx + 14) + 'M' + cx + ' ' + (yy - 14) + 'V' + (yy - 4) + 'M' + cx + ' ' + (yy + 4) + 'V' + (yy + 14), class: 'ln st-accent' }));
      LR.label(svg, cx + 34, yy - 8, 'crosshair', 't-b');
      var x0 = W * 0.62; LR.label(svg, x0, 18, 'up: negative pitch', ''); LR.label(svg, x0, H - 10, 'down: positive pitch', '');
      svg.appendChild(h('line', { x1: x0 - 12, x2: x0 - 12, y1: 12, y2: H - 8, class: 'st-axis' })); svg.appendChild(h('line', { x1: x0 - 17, x2: x0 - 7, y1: cy, y2: cy, class: 'st-ink' })); LR.dot(svg, x0 - 12, yy, 5, 'f-accent');
      ro.set('p', F(s.pitch, 2) + ' deg'); ro.set('k', F(s.kick, 2) + ' deg'); ro.set('h', (s.pull > 0 ? '+' : '') + F(s.pull, 2) + ' deg');
      ro.set('n', Math.abs(s.pitch) < 0.005 ? 'on the chest' : F(Math.abs(s.pitch), 2) + ' deg ' + (s.pitch < 0 ? 'above the chest' : 'below the chest'));
      wire.textContent = 'recoil_dy   raw_look_dy   pitch\n' + (s.rows.length ? s.rows.map(function (r) { return (r[0] ? F(r[0], 2) : ' 0.00') + '       ' + (r[1] > 0 ? '+' : ' ') + F(r[1], 2) + '        ' + F(r[2], 2); }).join('\n') : '(no rows yet)');
    });
    ctx.stage.appendChild(wire);
    ctx.button('Fire one shot', function () { add(-0.5, 0); });
    ctx.button('Pull the hand down by 0.3 deg', function () { add(0, 0.3); });
    ctx.button('Burst of 5, hand answers 80 % of each kick', function () { for (var i = 0; i < 5; i++) add(-0.5, 0.4); });
    ctx.button('Burst of 5, hand does nothing', function () { for (var i = 0; i < 5; i++) add(-0.5, 0); });
    ctx.button('Reset', function () { s.pitch = 0; s.kick = 0; s.pull = 0; s.rows = []; V.redraw(); });
  });

  /* ---------- D6: volume ---------- */
  LR.ride('data-volume', function (ctx) {
    var s = { n: 8, len: 180, fps: 150, hz: 0 };
    var ro = ctx.readouts([{ k: 't', label: 'Rows in the tick file', hot: true }, { k: 'v', label: 'Numbers in the tick file' }, { k: 'g', label: 'Rows the index reads (40 Hz)' }, { k: 'p', label: 'Pose samples and size of the pose log' }]);
    var V = ctx.svg({ ratio: 0.3, min: 150, max: 190, label: 'Row counts of the tick file, the 40 Hz grid and the pose log' }, function (svg, W, H) {
      var rate = s.hz || s.fps, ticks = s.n * s.len * rate, grid = s.n * s.len * 40, pose = s.n * s.len * 60, rows = [['Tick rows, ' + (s.hz ? s.hz + ' Hz' : 'every frame at ' + s.fps + ' f/s'), ticks, 'f-s1'], ['Rows after resampling to 40 Hz', grid, 'f-s2'], ['Pose samples at 60 Hz', pose, 'f-s3']];
      var max = Math.max(ticks, grid, pose), x0 = 10, x1 = W - 90, rh = (H - 10) / 3;
      rows.forEach(function (r, i) { var y = 4 + i * rh, w = Math.max(2, (x1 - x0) * r[1] / max); LR.label(svg, x0, y + 12, r[0], 't-ink'); svg.appendChild(h('rect', { x: x0, y: y + 17, width: w, height: 12, rx: 3, class: r[2] })); LR.label(svg, x0 + w + 6, y + 28, F(r[1], 0), 't-b'); });
      ro.set('t', F(ticks, 0)); ro.set('v', F(ticks * 71, 0)); ro.set('g', F(grid, 0)); ro.set('p', F(pose, 0) + ' samples, ' + F(pose * 1058 / 1e6, 0) + ' MB');
    });
    ctx.slider({ label: 'Soldiers in the match', min: 2, max: 12, step: 1, value: s.n, on: function (v) { s.n = v; V.redraw(); } });
    ctx.slider({ label: 'Length of the match', min: 60, max: 900, step: 30, value: s.len, unit: 's', on: function (v) { s.len = v; V.redraw(); } });
    ctx.slider({ label: 'Frame rate of the machine', min: 30, max: 240, step: 5, value: s.fps, unit: 'f/s', on: function (v) { s.fps = v; V.redraw(); } });
    ctx.seg({ label: 'Tick rate', options: [[0, 'Every frame'], [60, '60 Hz'], [30, '30 Hz'], [20, '20 Hz']], value: 0, on: function (v) { s.hz = v; V.redraw(); } });
  });
})();
