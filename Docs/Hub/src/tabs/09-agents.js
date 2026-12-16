/* Agents zone. Ledger rows, score rows and token rows come from Docs/AI_Collaboration (data/*.csv, figures/summary.md,
   figures/energy_water_summary.md) through Tools/build_hub.py. Rules: Docs/AI_Collaboration/PROTOCOL.md. Score weights:
   analysis/analyze.py. Energy parameters: analysis/energy_water.py. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;
  function F(v, d) { return LR.fmt(v, d == null ? 2 : d); }
  function led() { return (LR.data && LR.data.ledgers) || {}; }
  function num(s) { var v = parseFloat(String(s).replace(/,/g, '')); return isNaN(v) ? 0 : v; }
  function big(v) { return v >= 1e9 ? F(v / 1e9, 2) + ' billion' : v >= 1e6 ? F(v / 1e6, 1) + ' million' : v >= 1e3 ? F(v / 1e3, 0) + ' thousand' : String(Math.round(v)); }
  var TOOLC = { Claude: 's1', Gemini: 's2', Copilot: 's3', Codex: 's4' };

  /* a wall of squares, one per row of a ledger */
  function wall(svg, W, H, o) {
    var n = o.items.length || 1, cols = Math.max(12, Math.floor((W - 8) / (o.size || 22))), rows = Math.ceil(n / cols), cell = Math.min((W - 8) / cols, (H - 8) / rows), shown = 0;
    o.items.forEach(function (d, i) {
      var x = 4 + (i % cols) * cell, y = 4 + Math.floor(i / cols) * cell, on = o.vis(d), sz = cell - 3;
      if (on) shown++;
      svg.appendChild(h('rect', { x: x + 1.5, y: y + 1.5, width: sz, height: sz, rx: 2.5, class: 'f-' + o.color(d), opacity: on ? 1 : 0.12 }));
      if (i === o.sel) svg.appendChild(h('rect', { x: x, y: y, width: sz + 3, height: sz + 3, rx: 3.5, fill: 'none', class: 'st-ink', 'stroke-width': 2 }));
      if (on) LR.hit(svg, x, y, cell, cell, function () { return o.tip(d); }, function () { o.click(i); }, o.tip(d)[0]);
    });
    return shown;
  }

  /* ---------- A1: tools and models over time ---------- */
  LR.ride('agents-models', function (ctx) {
    var D0 = Date.UTC(2026, 10, 16);
    function day(m, d, hh) { return (Date.UTC(2026, m - 1, d) - D0) / 864e5 + (hh || 0) / 24; }
    var ROWS = [
      ['Claude', 'claude-opus-5-5', [[day(11, 16), day(12, 13, 16.9)], [day(12, 14, 1.6), day(12, 14, 6.9)]], 'The main model of Claude Code from the first day to 2026-12-13 16:56, and again for five hours in the night of 2026-12-14.'],
      ['Claude', 'claude-fable-5-2', [[day(12, 13, 17.2), day(12, 13, 20.7)], [day(12, 14, 6.9), day(12, 16)]], 'In use since 2026-12-13 17:13, after 17 minutes on claude-fable-5-1. This page was written by it. Helper agents for reviews and research run claude-sonnet-5-5.'],
      ['Gemini', 'argon', [[day(11, 16), day(11, 19)]], 'The first model of the Antigravity agent, 2026-11-16 to 2026-11-18.'],
      ['Gemini', 'gemini-4-hydrogen and -high', [[day(11, 17), day(11, 19)], [day(11, 23), day(11, 24)]], 'A smaller, long-lasting model: 2026-11-17 to 2026-11-18 and 2026-11-23. The choice of the developer for the always-on orchestrator.'],
      ['Gemini', 'orchestrator-neon', [[day(11, 19), day(11, 23)]], 'An orchestrator that hands parts of a task to worker models, 2026-11-19 to 2026-11-22.'],
      ['Gemini', 'gemini-4-neon-xhigh', [[day(11, 19), day(12, 3)], [day(12, 7), day(12, 8)], [day(12, 13), day(12, 16)]], 'The main model of Gemini: 2026-11-19 to 2026-12-02, 2026-12-07, and as planner from 2026-12-13 to 2026-12-15. From 2026-12-14 17:01 the signature reads Gemini 4 Neon (High).'],
      ['Gemini', 'gemini-4-carbon-high', [[day(11, 24), day(11, 26)], [day(12, 2), day(12, 3)]], '2026-11-24 to 2026-11-25 and 2026-12-02.'],
      ['Gemini', 'gemini-4-hydrogen-xhigh', [[day(12, 7), day(12, 8)]], 'One day, 2026-12-07. Its six task rows drew 13 review defects.'],
      ['Gemini', 'gemini-4-hydrogen-medium', [[day(12, 13), day(12, 16)]], '2026-12-13 to 2026-12-15 (execution model under neon-xhigh plan). One batch was signed with the wrong model name and is logged with the tag [MISATTRIB].'],
      ['Copilot', 'gpt-5.6-luna', [[day(11, 17), day(11, 20)], [day(12, 2), day(12, 3)]], 'GitHub Copilot Chat, 2026-11-17 to 2026-11-19 and 2026-12-02. The SDK logs hold 653 requests.'],
      ['Codex', 'gpt-6', [[day(11, 18), day(11, 23)]], 'The Codex command line tool, 2026-11-18 to 2026-11-22: tasks X01 to X19, mostly reviews of code without running it.'],
      ['Codex', 'gpt-6-luna', [[day(12, 9), day(12, 10)]], 'One task (X20) on 2026-12-09.']
    ];
    var s = { i: 1 }, det = h('div', { class: 'detail', 'aria-live': 'polite' }), SC = led().score || [];
    function score(tool, model) { var key = tool + ' · ' + model.replace(' and -high', ''); for (var i = 0; i < SC.length; i++) if (SC[i][0] === key) return SC[i]; return null; }
    function show() {
      var r = ROWS[s.i], sc = score(r[0], r[1]); LR.clear(det);
      det.appendChild(h('h5', { text: r[0] + ' on ' + r[1] })); det.appendChild(h('p', { text: r[3] }));
      if (sc) det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Task rows' }), h('dd', { text: sc[3].split('/')[0].trim() }), h('dt', { text: 'Contribution score' }), h('dd', { text: sc[2] }), h('dt', { text: 'Escaped defects per 10 tasks' }), h('dd', { text: sc[9] })));
      else det.appendChild(h('p', { class: 'cap', text: 'No row of its own in the score table (ledger to 2026-12-15).' }));
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 0.9, min: 380, max: 420, label: 'Timeline: one row per tool and model from 2026-11-16 to 2026-12-15' }, function (svg, W, H) {
      var x0 = 8, x1 = W - 10, top = 6, rh = (H - 30 - top) / ROWS.length, T1 = day(12, 16);
      function X(d) { return x0 + (x1 - x0) * d / T1; }
      [[11, 16], [11, 23], [11, 30], [12, 7], [12, 14]].forEach(function (t) {
        var x = X(day(t[0], t[1])); LR.vline(svg, x, top, H - 22, 'st-grid'); LR.label(svg, x, H - 8, t[0] + '-' + (t[1] < 10 ? '0' : '') + t[1], '', x < 30 ? 'start' : x > W - 30 ? 'end' : 'middle');
      });
      ROWS.forEach(function (r, i) {
        var y = top + i * rh;
        LR.label(svg, x0, y + 11, r[0] + ' · ' + r[1], i === s.i ? 't-ink t-b' : 't-ink');
        r[2].forEach(function (seg) { svg.appendChild(h('rect', { x: X(seg[0]), y: y + 15, width: Math.max(3, X(seg[1]) - X(seg[0])), height: Math.min(9, rh - 18), rx: 3, class: 'f-' + TOOLC[r[0]], opacity: i === s.i ? 1 : 0.6 })); });
        LR.hit(svg, x0, y, x1 - x0, rh, function () { return [r[0] + ' · ' + r[1], r[3]]; }, function () { s.i = i; ctx.touch(); show(); }, r[0] + ' ' + r[1]);
      });
    });
    ctx.stage.appendChild(ctx.legend([{ c: 's1', label: 'Claude Code' }, { c: 's2', label: 'Antigravity agent ("Gemini")' }, { c: 's3', label: 'GitHub Copilot' }, { c: 's4', label: 'OpenAI Codex' }]));
    ctx.stage.appendChild(det);
    ctx.button('Next row', function () { s.i = (s.i + 1) % ROWS.length; show(); }, 'go');
    ctx.table([{ label: 'Tool' }, { label: 'Model' }, { label: 'Days' }], function () { return ROWS.map(function (r) { return [r[0], r[1], r[3]]; }); });
    show();
  });

  /* ---------- A2: the life of a tracker row ---------- */
  LR.ride('agents-review', function (ctx) {
    var MODEL = { Claude: 'claude-fable-5-2', Gemini: 'gemini-4-neon-xhigh', Copilot: 'gpt-5.6-luna' };
    var s, who = 'Claude';
    function reset() { s = { st: 'OPEN', owner: '', rev: '', compiled: false, pushed: false, rc: 0, log: ['The row is open. Nobody owns it.'] }; }
    function say(x) { s.log.push(x); if (s.log.length > 6) s.log.shift(); }
    var row = h('div', { class: 'wire' }), logEl = h('div', { class: 'wire', 'aria-live': 'polite', style: 'margin-top:8px' }), chips = h('div', { class: 'chips', style: 'margin-bottom:8px' });
    var ro = ctx.readouts([{ k: 'st', label: 'Status', hot: true }, { k: 'cr', label: 'Task credit in the score' }, { k: 'rc', label: 'Defects found in review' }]);
    function show() {
      LR.clear(chips);
      ['OPEN', 'IN PROGRESS', 'READY FOR REVIEW', 'VERIFIED'].forEach(function (k) { chips.appendChild(h('span', { class: 'chip', 'aria-pressed': s.st === k ? 'true' : 'false', style: 'cursor:default', text: k })); });
      if (s.st === 'REOPENED') chips.appendChild(h('span', { class: 'chip', 'aria-pressed': 'true', style: 'cursor:default', text: 'REOPENED' }));
      row.textContent = 'B300 | feature | Slide cancel | owner: ' + (s.owner ? s.owner + ' (' + MODEL[s.owner] + ')' : 'none') + ' | reviewer: ' + (s.rev || 'none') + ' | ' + s.st + (s.pushed ? ' | pushed' : '');
      logEl.textContent = s.log.join('\n');
      ro.set('st', s.st); ro.set('cr', s.st === 'VERIFIED' ? '1.0 × difficulty' : s.st === 'READY FOR REVIEW' ? '0.5 × difficulty' : '0'); ro.set('rc', String(s.rc));
    }
    function act(k) {
      if (k === 'take') {
        if (s.st === 'OPEN') { s.st = 'IN PROGRESS'; s.owner = who; s.compiled = false; say('[' + who + ' ' + MODEL[who] + '] takes B300 and sets IN PROGRESS.'); }
        else if (s.st === 'REOPENED' && who === s.owner) { s.st = 'IN PROGRESS'; s.compiled = false; say('[' + who + '] works on the reasons of the reviewer.'); }
        else say('Refused. The row belongs to ' + s.owner + '. Files have owners (rule 4).');
      } else if (k === 'compile') {
        if (s.st !== 'IN PROGRESS' || who !== s.owner) say('Refused. Only the owner compiles its own change while the row is IN PROGRESS.');
        else { s.compiled = true; say('dotnet build LR2.Runtime.csproj and LR2.Editor.csproj: 0 errors.'); }
      } else if (k === 'ready') {
        if (s.st !== 'IN PROGRESS' || who !== s.owner) say('Refused. Only the owner of a row IN PROGRESS can ask for a review.');
        else if (!s.compiled) say('Refused. The compile comes first. Run the build, then ask for a review.');
        else { s.st = 'READY FOR REVIEW'; say('[' + who + '] sets READY FOR REVIEW with the changed files and the evidence of a visible run.'); }
      } else if (k === 'verify' || k === 'reopen') {
        if (s.st !== 'READY FOR REVIEW') say('Refused. There is nothing to review yet.');
        else if (who === s.owner) say('Refused. The agent that builds something never marks it done (rule 6). Another agent must review.');
        else if (k === 'verify') { s.st = 'VERIFIED'; s.rev = who; say('[' + who + '] reads the diff, runs the test again and sets VERIFIED.'); }
        else { s.st = 'REOPENED'; s.rev = who; s.rc++; say('[REVIEW-CATCH] [' + who + '] sets REOPENED: the trigger is wired but never raised. A defect row with stage "review" goes into the ledger.'); }
      } else if (k === 'push') {
        if (s.st === 'IN PROGRESS') say('Refused. Nobody pushes while an agent is in the middle of an edit (rule 8).');
        else if (s.st === 'OPEN') say('Nothing to push.');
        else { s.pushed = true; say('[PUSH] Both assemblies compile and the latest QA run is clean. The hash goes on the PUSH line of the board.'); }
      }
      show();
    }
    reset();
    ctx.stage.appendChild(chips); ctx.stage.appendChild(row); ctx.stage.appendChild(logEl);
    ctx.seg({ label: 'Acting agent', options: [['Claude', 'Claude'], ['Gemini', 'Gemini'], ['Copilot', 'Copilot']], value: who, on: function (v) { who = v; } });
    ctx.button('Take row', function () { act('take'); });
    ctx.button('Compile', function () { act('compile'); });
    ctx.button('Ready for review', function () { act('ready'); });
    ctx.button('Verify', function () { act('verify'); }, 'go');
    ctx.button('Reopen', function () { act('reopen'); });
    ctx.button('Push', function () { act('push'); });
    ctx.button('Reset', function () { reset(); show(); });
    show();
  });

  /* ---------- A3: rules and reasons ---------- */
  LR.ride('agents-rules', function (ctx) {
    var R = [
      ['Names by tool', 'Agents are identified by tool, never by model. Every board edit is signed with name, model and the time from the clock.', 'Two tools running the same model both believed they were "Claude" and took tasks of the other (13:14 and 23:16). Estimated times put events in the wrong order (23:44 to 23:58).'],
      ['Editor lock', 'Before starting Unity an agent writes a claim with purpose and expected end, and checks that no Unity process of the project runs. A claim 15 minutes past its end with no process is stale.', 'Two agents started Unity on the same project four times. One launch failed with a licensing error that named the wrong cause, and claims were left behind after runs ended.'],
      ['Visible tests', 'Playtests, QA and pose checks run in a visible window. Hidden batch mode is only for silent builds.', 'The developer heard gunfire from a Unity window nobody could see (22:59) and wants to watch the tests.'],
      ['File owners', 'Each agent edits only its own files. Changes elsewhere are requested. If the owner is offline and something blocks, another agent may fix it and tags the entry [OWNERSHIP].', 'Silent edits in a file of another agent were reverted or broke assumptions (13:28, 18:13 to 23:00, 23:20).'],
      ['Heartbeat and handoff', 'An agent updates its status row when it starts or finishes a task. Before a usage limit it hands off: new owner, link to the specification, next step.', 'Usage limits stopped Claude Code five times. Handoffs with exact files, values and checks let work continue; a run that ended in the middle of an edit lost its results (18:13).'],
      ['Cross-review', 'The builder sets READY FOR REVIEW with files and evidence. Another agent sets VERIFIED or REOPENED. Work about feel also needs a playtest by the developer.', 'The developer asked for it (18:07). It has caught a fix that was wired but never triggered, a deprecated API in new code, and a QA check that passed while the defect was plain in the screenshot.'],
      ['A row for every defect', 'Anything an agent or the QA bot notices becomes a tracker row with the model that did the work and the task that caused the defect.', 'The developer wants to measure the quality of the work of each agent and model (23:09).'],
      ['Push at stable points', 'A push at least about every 2 hours of work, but only when both assemblies compile, the latest QA run has no real game errors and nobody is in the middle of an edit. Ignored files are never forced in.', 'The developer wants the public repository current, and two edits in progress broke the compile right before a planned push (23:41).'],
      ['A short board', 'Log entries are one or two lines. Long specifications go into separate files. Superseded text moves to the archive.', 'The first board grew to 361 lines with stale sections, which cost every agent time and tokens on every read.'],
      ['No idle agent', 'With an empty queue, an agent runs the QA bot on all maps, looks at every screenshot and files what it finds.', 'The developer wants all agents to work continuously, and some agents stop when their list runs out.'],
      ['Record the process', 'Process events get a tag in the log: [HANDOFF], [LOCK], [REVIEW-CATCH], [OWNERSHIP], [MISATTRIB], [LIMIT], [PUSH], [PROMPT], [USER], [BOARD].', 'The process itself is a subject of the research, so it must be countable later.']
    ];
    var s = { i: 0 }, list = h('div', { class: 'chips' }), det = h('div', { class: 'detail', 'aria-live': 'polite', style: 'margin-top:10px' }), btns = [];
    function show() {
      btns.forEach(function (b, i) { b.setAttribute('aria-pressed', i === s.i ? 'true' : 'false'); });
      var r = R[s.i]; LR.clear(det);
      det.appendChild(h('h5', { text: 'Rule ' + (s.i + 1) + ': ' + r[0] }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Rule' }), h('dd', { text: r[1] }), h('dt', { text: 'Reason' }), h('dd', { text: r[2] })));
    }
    R.forEach(function (r, i) { var b = h('button', { type: 'button', class: 'chip', text: (i + 1) + ' ' + r[0], onclick: function () { s.i = i; ctx.touch(); show(); } }); btns.push(b); list.appendChild(b); });
    ctx.stage.appendChild(list); ctx.stage.appendChild(det);
    ctx.button('Next rule', function () { s.i = (s.i + 1) % R.length; show(); }, 'go');
    show();
  });

  /* ---------- A4: a day of budgets (toy) ---------- */
  LR.ride('agents-limits', function (ctx) {
    var s = { handoff: true, wake: true, peer: true, dog: true }, AG = ['Claude', 'Gemini', 'Copilot'], STEP = 0.25, sim = null;
    var ro = ctx.readouts([{ k: 'cov', label: 'Hours with at least one agent at work', hot: true }, { k: 'ah', label: 'Agent-hours of work' }, { k: 'st', label: 'Tasks stalled at a limit' }]);
    function run() {
      var lanes = [[], [], []], stalled = 0, cov = 0, ah = 0, t, prompts = [0, 9, 18], cl = { on: false, used: 0 }, ge = { on: false, used: 0, out: 0 }, co = { left: 0, used: 0 }, was = [false, false, false];
      for (t = 0; t < 24; t += STEP) {
        var dev = prompts.some(function (p) { return Math.abs(t - p) < STEP / 2; }), w = t % 5, act = [false, false, false];
        /* Claude: 2.5 h of work in each window of 5 h; after a reset it needs a wake-up */
        if (w < STEP / 2) { cl.used = 0; if (s.wake) cl.on = true; }
        if (dev) cl.on = true;
        if (cl.on && cl.used < 2.5) { act[0] = true; cl.used += STEP; } else if (cl.on && cl.used >= 2.5) { cl.on = false; }
        /* Gemini: 6 h, then its model is out for 6 h; it needs a wake-up to come back */
        if (ge.out > 0) { ge.out -= STEP; if (ge.out <= 0) { ge.used = 0; ge.on = s.wake || s.dog; } }
        if (dev && ge.out <= 0) ge.on = true;
        if (t === 0) ge.on = true;
        if (ge.on && ge.out <= 0) { act[1] = true; ge.used += STEP; if (ge.used >= 6) { ge.on = false; ge.out = 6; } }
        /* Copilot: works 1.5 h after a prompt, at most 8 h per day */
        if (dev || s.dog || (s.peer && (act[0] || act[1]))) { if (co.left <= 0 && co.used < 8) co.left = 1.5; }
        if (co.left > 0 && co.used < 8) { act[2] = true; co.left -= STEP; co.used += STEP; }
        for (var i = 0; i < 3; i++) {
          if (act[i]) { ah += STEP; var L = lanes[i], last = L[L.length - 1]; if (last && Math.abs(last[1] - t) < 1e-6) last[1] = t + STEP; else L.push([t, t + STEP]); }
          if (was[i] && !act[i] && i < 2 && !s.handoff) stalled++;
          was[i] = act[i];
        }
        if (act[0] || act[1] || act[2]) cov += STEP;
      }
      sim = { lanes: lanes, cov: cov, ah: ah, stalled: stalled };
      ro.set('cov', F(cov, 1) + ' of 24'); ro.set('ah', F(ah, 1)); ro.set('st', String(stalled));
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 0.34, min: 150, max: 190, label: 'Timeline of 24 hours with the working periods of three agents' }, function (svg, W, H) {
      var A = LR.axes(svg, W, H, { m: [8, 12, 38, 64], x: { d: [0, 24], ticks: [0, 6, 12, 18, 24], fmt: function (t) { return ('0' + ((t + 22) % 24)).slice(-2) + ':00'; }, grid: true, label: 'The developer prompts at 22:00, 07:00 and 16:00' }, y: { d: [0, 3], ticks: [] } });
      AG.forEach(function (n, i) {
        LR.label(svg, 6, A.Y(2.5 - i) + 4, n, 't-ink');
        ((sim && sim.lanes[i]) || []).forEach(function (b) {
          svg.appendChild(h('rect', { x: A.X(b[0]), y: A.Y(2.5 - i) - 7, width: Math.max(2, A.X(b[1]) - A.X(b[0]) - 1), height: 14, rx: 3, class: 'f-' + TOOLC[n] }));
        });
      });
      [0, 9, 18].forEach(function (p) { LR.vline(svg, A.X(p), A.y1, A.y0, 'st-ink'); });
    });
    ctx.toggle({ label: '1 Handoff before a limit', value: true, on: function (v) { s.handoff = v; run(); } });
    ctx.toggle({ label: '2 Self-wake', value: true, on: function (v) { s.wake = v; run(); } });
    ctx.toggle({ label: '3 Agents prompt each other', value: true, on: function (v) { s.peer = v; run(); } });
    ctx.toggle({ label: '4 Watchdog', value: true, on: function (v) { s.dog = v; run(); } });
    run();
  });

  /* ---------- A5: the prompt log ---------- */
  LR.ride('agents-prompts', function (ctx) {
    var P = (led().prompts && led().prompts.rows) || [], PAT = { D: 'Directive', F: 'Feedback loop', I: 'Task iteration', V: 'Validation', L: 'Learning', P: 'Process' }, SPEC = { E: 'exact', G: 'goal', O: 'open', '-': '' };
    var s = { pat: 'all', page: 0 }, list = h('div', { class: 'stack', 'aria-live': 'polite', style: 'gap:6px' }), PER = 4;
    var ro = ctx.readouts([{ k: 'n', label: 'Prompts with this pattern', hot: true }, { k: 'w', label: 'Median length' }]);
    function rows() { return P.filter(function (r) { return s.pat === 'all' || r[4] === s.pat; }); }
    function show() {
      var R = rows(), pages = Math.max(1, Math.ceil(R.length / PER)); s.page = ((s.page % pages) + pages) % pages; LR.clear(list);
      R.slice(s.page * PER, s.page * PER + PER).forEach(function (r) {
        list.appendChild(h('div', { class: 'detail', style: 'padding:8px 10px' }, h('p', { class: 'cap', style: 'margin:0 0 2px', text: r[0] + ', ' + r[1] + ' ' + r[2] + ', to ' + (r[3] || 'any agent') + ', ' + (PAT[r[4]] || r[4]).toLowerCase() + (SPEC[r[5]] ? ', ' + SPEC[r[5]] : '') }), h('p', { style: 'margin:0;font-size:13.5px', text: '"' + r[7] + (r[7].length >= 150 ? ' ...' : '') + '"' })));
      });
      if (!R.length) list.appendChild(h('p', { text: 'The prompt rows are not part of this build.' }));
      var w = R.map(function (r) { return r[6] || 0; }).sort(function (a, b) { return a - b; });
      ro.set('n', R.length + ' of ' + P.length + ' (page ' + (s.page + 1) + ' of ' + pages + ')'); ro.set('w', w.length ? w[Math.floor(w.length / 2)] + ' words' : 'none');
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 0.3, min: 140, max: 180, label: 'Bars: verbatim prompts per day' }, function (svg, W, H) {
      var by = {}, days = [], R = rows(); P.forEach(function (r) { if (!(r[1] in by)) { by[r[1]] = 0; days.push(r[1]); } }); R.forEach(function (r) { by[r[1]]++; });
      days.sort(); var max = 1; days.forEach(function (d) { if (by[d] > max) max = by[d]; });
      var top = Math.ceil(max / 10) * 10, A = LR.axes(svg, W, H, { m: [10, 8, 30, 34], x: { d: [-0.6, Math.max(1, days.length) - 0.4], ticks: [] }, y: { d: [0, top], ticks: [0, top / 2, top], label: 'Prompts' } });
      var bw = Math.max(3, Math.min(18, (A.x1 - A.x0) / Math.max(1, days.length) - 2));
      days.forEach(function (d, i) {
        var y = A.Y(by[d]); svg.appendChild(h('rect', { x: A.X(i) - bw / 2, y: y, width: bw, height: Math.max(0, A.y0 - y), rx: 2, class: 'f-s1' }));
        LR.hit(svg, A.X(i) - (A.x1 - A.x0) / days.length / 2, A.y1, (A.x1 - A.x0) / days.length, A.y0 - A.y1, function () { return ['2026-' + d, by[d] + ' prompts']; }, null, d + ': ' + by[d] + ' prompts');
      });
      if (days.length) { LR.label(svg, A.x0, H - 8, days[0], '', 'start'); LR.label(svg, A.x1, H - 8, days[days.length - 1], '', 'end'); }
    });
    ctx.stage.appendChild(list);
    ctx.seg({ label: 'Pattern', options: [['all', 'All'], ['D', 'Directive'], ['F', 'Feedback'], ['I', 'Iteration'], ['V', 'Validation'], ['L', 'Learning'], ['P', 'Process']], value: 'all', on: function (v) { s.pat = v; s.page = 0; show(); } });
    ctx.button('Previous page', function () { s.page--; show(); });
    ctx.button('Next page', function () { s.page++; show(); }, 'go');
    show();
  });

  /* ---------- A6: provenance of features ---------- */
  LR.ride('agents-provenance', function (ctx) {
    var D = (led().features && led().features.dots) || [], OR = { dir: ['s1', 'Direct from a prompt'], ai: ['s2', 'Designed by an AI from a goal'], init: ['s3', 'Started by an AI'], dbug: ['s4', 'From a defect report of the developer'], qa: ['s5', 'From a QA finding of an agent'] };
    var s = { o: 'all', a: 'all', area: 'all', i: -1 }, det = h('div', { class: 'detail', 'aria-live': 'polite' }), areas = {};
    D.forEach(function (d) { areas[d[2]] = 1; });
    var ro = ctx.readouts([{ k: 'n', label: 'Features shown', hot: true }, { k: 'k', label: 'Kept as built, of those decided' }]);
    function vis(d) { return (s.o === 'all' || d[0] === s.o) && (s.a === 'all' || d[1] === s.a) && (s.area === 'all' || d[2] === s.area); }
    function detail() {
      LR.clear(det); var d = D[s.i];
      if (!d) { det.appendChild(h('p', { text: 'Press a square to read the feature.' })); return; }
      det.appendChild(h('h5', { text: d[5] }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Origin' }), h('dd', { text: (OR[d[0]] || ['', d[0]])[1] }), h('dt', { text: 'Built by' }), h('dd', { text: d[1] }), h('dt', { text: 'Area and date' }), h('dd', { text: d[2] + ', ' + d[4] }), h('dt', { text: 'Outcome' }), h('dd', { text: d[3] })));
    }
    var V = ctx.svg({ ratio: 0.55, min: 250, max: 360, label: 'One square per feature in order of date, coloured by origin' }, function (svg, W, H) {
      var kept = 0, n = wall(svg, W, H, { items: D, sel: s.i, vis: vis, color: function (d) { return (OR[d[0]] || ['s6'])[0]; }, tip: function (d) { return [d[5], (OR[d[0]] || ['', d[0]])[1], d[1] + ', ' + d[4] + ', ' + d[3]]; }, click: function (i) { s.i = i; ctx.touch(); detail(); V.redraw(); } });
      var closed = 0; D.forEach(function (d) { if (vis(d) && d[3] !== 'open') { closed++; if (d[3] === 'kept') kept++; } });
      ro.set('n', n + ' of ' + D.length); ro.set('k', closed ? F(100 * kept / closed, 1) + ' % of ' + closed : 'none');
    });
    ctx.stage.appendChild(ctx.legend(Object.keys(OR).map(function (k) { return { c: OR[k][0], label: OR[k][1] }; })));
    ctx.stage.appendChild(det);
    ctx.select({ label: 'Origin', options: [['all', 'All origins']].concat(Object.keys(OR).map(function (k) { return [k, OR[k][1]]; })), value: 'all', on: function (v) { s.o = v; V.redraw(); } });
    ctx.seg({ label: 'Built by', options: [['all', 'All'], ['Claude', 'Claude'], ['Gemini', 'Gemini'], ['Copilot', 'Copilot'], ['Codex', 'Codex']], value: 'all', on: function (v) { s.a = v; V.redraw(); } });
    ctx.select({ label: 'Area', options: [['all', 'All areas']].concat(Object.keys(areas).sort().map(function (k) { return [k, k]; })), value: 'all', on: function (v) { s.area = v; V.redraw(); } });
    ctx.table([{ label: 'Origin' }, { label: 'Features', r: true }, { label: 'Kept as built, of those decided', r: true }], function () {
      return Object.keys(OR).map(function (k) { var r = D.filter(function (d) { return d[0] === k; }), cl = r.filter(function (d) { return d[3] !== 'open'; }).length, kept = r.filter(function (d) { return d[3] === 'kept'; }).length; return [OR[k][1], String(r.length), cl ? F(100 * kept / cl, 1) + ' % of ' + cl : '']; });
    });
    detail();
  });

  /* ---------- A7: the contribution score ---------- */
  LR.ride('agents-score', function (ctx) {
    var SC = (led().score || []).map(function (r) { var f = r[6].split('/'), g = r[7].split('/'); return { name: r[0], score: num(r[2]), tasks: num(r[3]), v: { credit: num(r[5]), fo: num(f[0]), fown: num(f[1]), sy: num(g[0]), sp: num(g[1]), esc: num(r[8]), pre: num(r[11]), rev: num(r[10]) } }; });
    if (!SC.length) SC = [{ name: 'Claude · claude-opus-5-5', score: 267.1, tasks: 172, v: { credit: 51.25, fo: 65, fown: 27, sy: 10, sp: 2, esc: 21.8, pre: 8, rev: 27 } }];
    var K = [['credit', 'Task credit', 1, 60, 0.25, 2], ['fo', 'Defects found in the work of others', 3, 80, 1, 0], ['fown', 'Defects found in own work', 2, 40, 1, 0], ['sy', 'Suggestions adopted', 3, 12, 1, 0], ['sp', 'Suggestions pending', 1, 6, 1, 0],
      ['esc', 'Escaped defects, weighted', -2, 30, 0.1, 1], ['pre', 'Defects caught at the push gate', -1, 12, 1, 0], ['rev', 'Defects found in review of own work', -0.5, 30, 1, 0]];
    var s = { i: 0, v: {} }, sl = {}, k;
    for (k in SC[0].v) s.v[k] = SC[0].v[k];
    var ro = ctx.readouts([{ k: 'sc', label: 'Score', hot: true }, { k: 'pos', label: 'Points added' }, { k: 'neg', label: 'Points taken away' }, { k: 'who', label: 'Loaded row' }]);
    function parts() { return K.map(function (d) { return { label: d[1], w: d[2], n: s.v[d[0]], pts: d[2] * s.v[d[0]] }; }); }
    function show() {
      var P = parts(), pos = 0, neg = 0; P.forEach(function (p) { if (p.pts > 0) pos += p.pts; else neg += p.pts; });
      ro.set('sc', F(pos + neg, 1)); ro.set('pos', '+' + F(pos, 1)); ro.set('neg', F(neg, 1)); ro.set('who', SC[s.i].name + ' (' + SC[s.i].tasks + ' task rows)');
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 0.62, min: 300, max: 360, label: 'Bars: the points of each part of the score' }, function (svg, W, H) {
      var P = parts(), max = 1; P.forEach(function (p) { if (Math.abs(p.pts) > max) max = Math.abs(p.pts); });
      var x0 = 8, x1 = W - 58, zero = x0 + (x1 - x0) * 0.24, rh = (H - 6) / P.length, sc = Math.min((x1 - zero) / max, (zero - x0) / Math.max(1, Math.max.apply(null, P.map(function (p) { return p.pts < 0 ? -p.pts : 0; }))));
      LR.vline(svg, zero, 0, H, 'st-axis');
      P.forEach(function (p, i) {
        var y = 3 + i * rh, w = Math.abs(p.pts) * sc;
        LR.label(svg, x0, y + 11, p.label + ' (' + (p.w > 0 ? '+' : '−') + Math.abs(p.w) + ' each)', 't-ink');
        svg.appendChild(h('rect', { x: p.pts >= 0 ? zero : zero - w, y: y + 16, width: Math.max(1.5, w), height: Math.min(10, rh - 20), rx: 3, class: p.pts >= 0 ? 'f-s1' : 'f-s2' }));
        LR.label(svg, (p.pts >= 0 ? zero + w : zero) + 6, y + 25, (p.pts > 0 ? '+' : '') + F(p.pts, 1), 't-b');
        LR.hit(svg, x0, y, x1 - x0 + 50, rh, function () { return [p.label, F(p.n, p.n % 1 ? 2 : 0) + ' × ' + p.w + ' = ' + F(p.pts, 1) + ' points']; }, null, p.label + ': ' + F(p.pts, 1) + ' points');
      });
    });
    ctx.stage.appendChild(ctx.legend([{ c: 's1', label: 'Adds to the score' }, { c: 's2', label: 'Takes away' }]));
    function load(i) { s.i = i; for (var kk in SC[i].v) { s.v[kk] = SC[i].v[kk]; if (sl[kk]) sl[kk].set(Math.min(SC[i].v[kk], +sl[kk].max), true); } show(); }
    ctx.select({ label: 'Load the row of', options: SC.map(function (r, i) { return [String(i), r.name + ' (' + F(r.score, 1) + ')']; }), value: '0', on: function (v) { load(+v); } });
    K.forEach(function (d) {
      var mx = Math.max(d[3], Math.ceil(Math.max.apply(null, SC.map(function (r) { return r.v[d[0]]; }))));
      sl[d[0]] = ctx.slider({ label: d[1], min: 0, max: mx, step: d[4], value: s.v[d[0]], dec: d[5], on: function (v) { s.v[d[0]] = v; show(); } }); sl[d[0]].max = mx;
    });
    ctx.table([{ label: 'Agent and model' }, { label: 'Task rows', r: true }, { label: 'Score', r: true }], function () { return SC.map(function (r) { return [r.name, String(r.tasks), F(r.score, 1)]; }); });
    show();
  });

  /* ---------- A8 and A9 share the token rows ---------- */
  function tokenRows() {
    return (led().energy || []).filter(function (r) { return r[0].indexOf('TOTAL') < 0; }).map(function (r) {
      return { name: r[0], model: r[0].split(' · ')[1].replace('*', ''), est: r[0].indexOf('*') >= 0, fresh: num(r[1]), cache: num(r[2]), out: num(r[3]) };
    });
  }

  LR.ride('agents-tokens', function (ctx) {
    var T = tokenRows(), s = { m: 'all' }, KIND = [['fresh', 'Fresh input', 's1'], ['cache', 'Read from the cache', 's3'], ['out', 'Output', 's2']];
    var tot = { fresh: 0, cache: 0, out: 0 }; T.forEach(function (r) { tot.fresh += r.fresh; tot.cache += r.cache; tot.out += r.out; });
    var ro = ctx.readouts([{ k: 't', label: 'Tokens of this kind', hot: true }, { k: 's', label: 'Share of all tokens' }, { k: 'c', label: 'Cache reads among input tokens' }]);
    function val(r) { return s.m === 'all' ? r.fresh + r.cache + r.out : r[s.m]; }
    function show() {
      var all = tot.fresh + tot.cache + tot.out, t = s.m === 'all' ? all : tot[s.m];
      ro.set('t', big(t)); ro.set('s', all ? F(100 * t / all, 1) + ' %' : 'none'); ro.set('c', tot.fresh + tot.cache ? F(100 * tot.cache / (tot.fresh + tot.cache), 1) + ' %' : 'none');
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 1.0, min: 400, max: 470, label: 'Bars: tokens per tool and model, split into fresh input, cache reads and output' }, function (svg, W, H) {
      var R = T.slice().sort(function (a, b) { return val(b) - val(a); }), max = 1; R.forEach(function (r) { if (val(r) > max) max = val(r); });
      var x0 = 8, x1 = W - 92, rh = (H - 6) / Math.max(1, R.length);
      R.forEach(function (r, i) {
        var y = 3 + i * rh, x = x0;
        LR.label(svg, x0, y + 11, r.name, 't-ink');
        KIND.forEach(function (k) {
          if (s.m !== 'all' && s.m !== k[0]) return;
          var w = (x1 - x0) * r[k[0]] / max; if (w <= 0) return;
          svg.appendChild(h('rect', { x: x, y: y + 15, width: Math.max(1, w - 1), height: Math.min(9, rh - 18), rx: 2, class: 'f-' + k[2] })); x += w;
        });
        LR.label(svg, x + 5, y + 24, big(val(r)), 't-b');
        LR.hit(svg, x0, y, x1 - x0 + 80, rh, function () { return [r.name + (r.est ? ' (estimated)' : ' (exact logs)'), 'fresh input ' + big(r.fresh), 'cache reads ' + big(r.cache), 'output ' + big(r.out)]; }, null, r.name + ': ' + big(val(r)) + ' tokens');
      });
    });
    ctx.stage.appendChild(ctx.legend(KIND.map(function (k) { return { c: k[2], label: k[1] }; })));
    ctx.seg({ label: 'Kind of token', options: [['all', 'All'], ['fresh', 'Fresh input'], ['cache', 'Cache reads'], ['out', 'Output']], value: 'all', on: function (v) { s.m = v; show(); } });
    ctx.table([{ label: 'Tool and model' }, { label: 'Fresh input', r: true }, { label: 'Cache reads', r: true }, { label: 'Output', r: true }], function () { return T.map(function (r) { return [r.name, r.fresh.toLocaleString('en-US'), r.cache.toLocaleString('en-US'), r.out.toLocaleString('en-US')]; }); });
    show();
  });

  LR.ride('agents-energy', function (ctx) {
    var T = tokenRows(), MULT = { 'claude-opus-5-5-medium': 0.9, 'gemini-4-hydrogen': 0.75, 'orchestrator-neon': 0.75, 'argon': 0.75, 'argon/hydrogen': 0.75, 'openai/gpt-oss-20b': 0.15 };
    var CASE = { low: [0.40, 0.06, 0.008, 1.09, 0.30, 1.50], central: [1.0, 0.15, 0.020, 1.15, 1.10, 3.10], high: [2.5, 0.35, 0.050, 1.25, 1.80, 4.50] };
    var s = { c: 'central', nocache: false }, res = [];
    var ro = ctx.readouts([{ k: 'e', label: 'Electricity', hot: true }, { k: 'w1', label: 'Cooling water on site' }, { k: 'w2', label: 'With the water of the power plants' }, { k: 'h', label: 'Days of an average US home (29 kWh per day)' }]);
    function calc() {
      var p = CASE[s.c], wc = s.nocache ? 0 : p[2], tot = 0;
      res = T.map(function (r) { var m = MULT[r.model] == null ? 1 : MULT[r.model], k = (r.out * p[0] + r.fresh * p[1] + r.cache * wc) / 1000 * m * p[3] / 1000; tot += k; return { r: r, kwh: k, parts: [r.out * p[0], r.fresh * p[1], r.cache * wc].map(function (x) { return x / 1000 * m * p[3] / 1000; }) }; });
      res.sort(function (a, b) { return b.kwh - a.kwh; });
      ro.set('e', F(tot, 2) + ' kWh'); ro.set('w1', F(tot * p[4], 1) + ' L'); ro.set('w2', F(tot * (p[4] + p[5]), 1) + ' L'); ro.set('h', F(tot / 29, 2));
      if (V) V.redraw();
    }
    var V = ctx.svg({ ratio: 1.0, min: 400, max: 470, label: 'Bars: estimated electricity per tool and model, split by kind of token' }, function (svg, W, H) {
      var max = 0.001; res.forEach(function (e) { if (e.kwh > max) max = e.kwh; });
      var x0 = 8, x1 = W - 84, rh = (H - 6) / Math.max(1, res.length), C = ['s2', 's1', 's3'];
      res.forEach(function (e, i) {
        var y = 3 + i * rh, x = x0;
        LR.label(svg, x0, y + 11, e.r.name, 't-ink');
        e.parts.forEach(function (v, j) { var w = (x1 - x0) * v / max; if (w <= 0) return; svg.appendChild(h('rect', { x: x, y: y + 15, width: Math.max(1, w - 1), height: Math.min(9, rh - 18), rx: 2, class: 'f-' + C[j] })); x += w; });
        LR.label(svg, x + 5, y + 24, F(e.kwh, 2) + ' kWh', 't-b');
        LR.hit(svg, x0, y, x1 - x0 + 76, rh, function () { return [e.r.name, 'output ' + F(e.parts[0], 2) + ' kWh', 'fresh input ' + F(e.parts[1], 2) + ' kWh', 'cache reads ' + F(e.parts[2], 2) + ' kWh']; }, null, e.r.name + ': ' + F(e.kwh, 2) + ' kWh');
      });
    });
    ctx.stage.appendChild(ctx.legend([{ c: 's2', label: 'Output' }, { c: 's1', label: 'Fresh input' }, { c: 's3', label: 'Cache reads' }]));
    ctx.seg({ label: 'Case', options: [['low', 'Low'], ['central', 'Central'], ['high', 'High']], value: 'central', on: function (v) { s.c = v; calc(); } });
    ctx.toggle({ label: 'A cache read costs nothing', on: function (v) { s.nocache = v; calc(); } });
    ctx.table([{ label: 'Tool and model' }, { label: 'kWh', r: true }], function () { return res.map(function (e) { return [e.r.name, F(e.kwh, 2)]; }); });
    calc();
  });

  /* ---------- A10: the wall of tasks ---------- */
  LR.ride('agents-tasks', function (ctx) {
    var D = (led().tasks && led().tasks.dots) || [];
    var MODE = {
      tool: [function (d) { return TOOLC[d[2]] || 's7'; }, [['s1', 'Claude'], ['s2', 'Gemini'], ['s3', 'Copilot'], ['s4', 'Codex']]],
      outcome: [function (d) { return d[5] === 'verified' ? 's3' : d[5] === 'ready-for-review' ? 's1' : d[5] === 'delivered' ? 's4' : 's2'; }, [['s3', 'Verified by another agent'], ['s1', 'Ready for review'], ['s4', 'Delivered, not reviewed'], ['s2', 'Partial, reopened or other']]],
      kind: [function (d) { return ({ feature: 's1', fix: 's2', docs: 's3', tune: 's4', review: 's5', tooling: 's6' })[d[4]] || 's7'; }, [['s1', 'Feature'], ['s2', 'Fix'], ['s3', 'Documents'], ['s4', 'Tuning'], ['s5', 'Review'], ['s6', 'Tooling'], ['s7', 'Other']]]
    };
    var s = { m: 'tool', a: 'all', i: -1 }, det = h('div', { class: 'detail', 'aria-live': 'polite' }), leg = h('div', null), ro = ctx.readouts([{ k: 'n', label: 'Tasks shown', hot: true }, { k: 'v', label: 'Of these verified' }]);
    function vis(d) { return s.a === 'all' || d[2] === s.a; }
    function detail() {
      LR.clear(det); var d = D[s.i];
      if (!d) { det.appendChild(h('p', { text: 'Press a square to read the task.' })); return; }
      det.appendChild(h('h5', { text: d[0] + ', ' + d[1] })); det.appendChild(h('p', { text: d[7] }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Agent and model' }), h('dd', { text: d[2] + ' · ' + d[3] }), h('dt', { text: 'Kind' }), h('dd', { text: d[4] }), h('dt', { text: 'Outcome' }), h('dd', { text: d[5] }), h('dt', { text: 'Difficulty' }), h('dd', { text: d[6] })));
    }
    function legend() { LR.clear(leg); leg.appendChild(ctx.legend(MODE[s.m][1].map(function (p) { return { c: p[0], label: p[1] }; }))); }
    var V = ctx.svg({ ratio: 0.55, min: 250, max: 360, label: 'One square per task in order of time' }, function (svg, W, H) {
      var ver = 0, n = wall(svg, W, H, { items: D, sel: s.i, vis: vis, color: MODE[s.m][0], tip: function (d) { return [d[0] + ', ' + d[1], d[7], d[2] + ' · ' + d[3] + ', ' + d[5]]; }, click: function (i) { s.i = i; ctx.touch(); detail(); V.redraw(); } });
      D.forEach(function (d) { if (vis(d) && d[5] === 'verified') ver++; });
      ro.set('n', n + ' of ' + D.length); ro.set('v', n ? ver + ' (' + F(100 * ver / n, 0) + ' %)' : 'none');
    });
    ctx.stage.appendChild(leg); ctx.stage.appendChild(det);
    ctx.seg({ label: 'Colour by', options: [['tool', 'Tool'], ['outcome', 'Outcome'], ['kind', 'Kind']], value: 'tool', on: function (v) { s.m = v; legend(); V.redraw(); } });
    ctx.seg({ label: 'Show', options: [['all', 'All'], ['Claude', 'Claude'], ['Gemini', 'Gemini'], ['Copilot', 'Copilot'], ['Codex', 'Codex']], value: 'all', on: function (v) { s.a = v; V.redraw(); } });
    ctx.table([{ label: 'Outcome' }, { label: 'Tasks', r: true }], function () { var c = {}; D.forEach(function (d) { c[d[5]] = (c[d[5]] || 0) + 1; }); return Object.keys(c).sort(function (a, b) { return c[b] - c[a]; }).map(function (k) { return [k, String(c[k])]; }); });
    legend(); detail();
  });
})();
