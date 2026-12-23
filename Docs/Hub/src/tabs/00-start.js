/* Start zone: the research loop and the zone cards. */
(function () {
  'use strict';
  var LR = window.LR, h = LR.h;

  var ZONE_NAME = { start: 'Start', game: 'Game', net: 'Multiplayer', maps: 'Maps', bots: 'Bots', llm: 'LLM bots', hli: 'HLI', turing: 'Turing test', data: 'Data', qa: 'QA', agents: 'AI agents', timeline: 'Timeline' };
  var ZONE_TEXT = {
    game: 'Modes, weapons, damage, health, the soldier and its camera, controls.',
    net: 'The multiplayer mode: every latency compensation technique as a switch, network conditions, bots and the Turing test for two PCs.',
    maps: 'The five maps, breakable walls, lighting, weather, sound, and how the frame rate is protected.',
    bots: 'How a rule-based bot sees, decides, aims and moves, and how it is fitted to a person.',
    llm: 'Bots that take orders from a language model: three modes, their limits, the results.',
    hli: 'The Human-Likeness Index: every step of the formula and every bench run.',
    turing: 'The blind viewing test, the replay studio and the lossless pose log.',
    data: 'What a match writes to disk, column by column, and how it is checked.',
    qa: 'How defects are caught: gates, audits, the Unity lock, and the rule to check each check.',
    agents: 'Four AI agents on one board: protocol, scores, tokens, energy, and who decided what.',
    timeline: 'The project day by day, from the first commit to the newest bench.',
    glossary: 'Every term of the page in one searchable list.'
  };

  LR.on('ready', function () {
    var box = LR.$('#zoneCards'); if (!box) return;
    (LR.data.tabs || []).forEach(function (t, i) {
      if (t.id === 'start') return;
      var n = (LR.rideIndex || []).filter(function (r) { return r.zone === t.id; }).length;
      box.appendChild(h('a', { class: 'zonecard', href: '#' + t.id }, h('span', { class: 'zn', text: (i < 10 ? '0' : '') + i }), h('h3', { text: t.title }),
        h('p', { text: ZONE_TEXT[t.id] || '' }), h('span', { class: 'rc', text: n ? n + (n === 1 ? ' ride' : ' rides') : 'reference' })));
    });
  });

  LR.ride('start-loop', function (ctx) {
    var ST = [
      ['Play', 'matches are recorded', 'The developer plays blind matches against bots. One sitting is 12 matches of about 3 minutes. The reference holds 37 matches of four earlier sessions and 16 matches of 2026-12-22, and the newer ones count more. Another 8 matches of that day are held back for a last test.', 'data'],
      ['Measure', 'over 250 habits', 'Each match is cut into segments of about 120 s. For each segment more than 250 habits are measured, such as how fast the view pans or how long a spray lasts.', 'hli-pipeline'],
      ['Fit', 'about 200 bot knobs', 'The bot has a profile with about 200 numbers: reaction time, flick speed, pan rhythm, grenade timing. They are set so that the bot shows the same habits.', 'bots'],
      ['Bench', '4 maps, 120 s each', 'A build of the game plays by itself: 3 fitted bots on each of 4 maps for 120 s, with telemetry on.', 'hli-runs'],
      ['Score', 'HLI from 0 to 100', 'The bench logs are scored against the reference. The record names the habits that still differ, and those decide what is fitted next.', 'hli-idea']
    ];
    var cur = 0, auto = true, t0 = 0;
    var detail = h('div', { class: 'detail', 'aria-live': 'polite' });
    function show() {
      LR.clear(detail);
      var s = cur === 5 ? ['Viewing test', 'A human judge, blind', 'A viewer watches recorded play without labels and rates how human it looks. This is the check on the index itself: a score is only worth something if it agrees with human judgement.', 'turing'] : ST[cur];
      detail.appendChild(h('h5', { text: s[0] + ': ' + s[1] })); detail.appendChild(h('p', { text: s[2] }));
      detail.appendChild(h('div', null, h('a', { class: 'btn', href: '#' + s[3], text: 'Open section' })));
    }
    var V = ctx.svg({ ratio: 0.52, min: 300, max: 400 }, function (svg, W, Hh) {
      var cx = W / 2, cy = Hh / 2 - 6, rx = Math.min(W * 0.36, 300), ry = Hh * 0.33, bw = Math.min(176, W * 0.29), bh = 46;
      function pos(i) { var a = -Math.PI / 2 + i * 2 * Math.PI / 5; return [cx + rx * Math.cos(a), cy + ry * Math.sin(a)]; }
      for (var i = 0; i < 5; i++) {
        var p = pos(i), q = pos((i + 1) % 5);
        svg.appendChild(h('line', { x1: p[0], y1: p[1], x2: q[0], y2: q[1], class: 'flow' + (i === cur ? ' on' : '') }));
      }
      var sc = pos(4), tx = cx, ty = cy;
      svg.appendChild(h('line', { x1: sc[0], y1: sc[1], x2: tx, y2: ty, class: 'flow' + (cur === 5 ? ' on' : ''), 'stroke-dasharray': '5 4' }));
      function node(x, y, title, sub, on, onClick) {
        var g = h('g', { class: 'clk', tabindex: 0, role: 'button', 'aria-label': title + ': ' + sub });
        g.appendChild(h('rect', { x: x - bw / 2, y: y - bh / 2, width: bw, height: bh, rx: 8, class: 'box' + (on ? ' on' : '') }));
        g.appendChild(h('text', { x: x, y: y - 3, 'text-anchor': 'middle', class: 't t-big', text: title }));
        if (W > 520) g.appendChild(h('text', { x: x, y: y + 14, 'text-anchor': 'middle', class: 't', text: sub }));
        g.addEventListener('click', onClick);
        g.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onClick(); } });
        svg.appendChild(g);
      }
      if (auto && cur < 5) {
        var a = pos(cur), b = pos((cur + 1) % 5), f = Math.min(1, t0);
        svg.appendChild(h('circle', { cx: a[0] + (b[0] - a[0]) * f, cy: a[1] + (b[1] - a[1]) * f, r: 7, class: 'f-accent dot' }));
      }
      ST.forEach(function (s, i) { var p = pos(i); node(p[0], p[1], s[0], s[1], cur === i, function () { auto = false; cur = i; V.redraw(); show(); }); });
      node(tx, ty, 'Viewing test', 'a human judge', cur === 5, function () { auto = false; cur = 5; V.redraw(); show(); });
    });
    ctx.stage.appendChild(detail);
    var L = ctx.loop(function (dt) {
      if (!auto) return;
      t0 += dt / 2.6;
      if (t0 >= 1) { t0 = 0; cur = (cur + 1) % 5; show(); }
      V.redraw();
    });
    ctx.button('Start', function () { auto = true; if (cur === 5) cur = 0; L.play(); });
    ctx.button('Stop', function () { auto = false; V.redraw(); });
    show();
  });
  /* ---------- S2: a map of the repository ---------- */
  LR.ride('start-repo', function (ctx) {
    var T = [
      ['Lead_Rush_II_Explained.html', 0, 'This page as one file. It is generated; the sources are in Docs/Hub/src.', 'Tools/build_hub.py', 'start'],
      ['README.md', 0, 'The front page of the repository with screenshots, numbers and links.', 'The agents, after every finished feature', 'start'],
      ['AGENT_COORDINATION.md', 0, 'The board: the only state the agents share besides the code. Who works on what, who holds the editor, what needs review.', 'Every agent, in small signed edits', 'agents'],
      ['Assets/LR2/Runtime/', 0, 'The code of the game, by area: AI, Audio, Characters, Combat, Core, FX, Game, Net, UI, Weapons, World.', 'The agents', 'game'],
      ['Assets/LR2/Runtime/AI/', 1, 'Senses, brain and hands of the bots, the profile of human habits, and the LLM client.', 'The agents', 'bots'],
      ['Assets/LR2/Runtime/Net/', 1, 'Network play: the lobby, the server and the methods that hide network delay.', 'The agents', 'net'],
      ['Assets/LR2/Runtime/World/', 1, 'The recorder of matches, the killcam, weather, and the playtest robot.', 'The agents', 'data'],
      ['Assets/LR2/Editor/', 0, 'Builder scripts for maps, soldiers, weapons and menus, and the test tools of the QA zone.', 'The agents', 'qa'],
      ['Assets/LR2/Scenes/', 0, 'The generated scenes: main menu, Saltworks, Deadsector, Foundry, Blackline (file name TestRange) and Aim Lab, with their navigation meshes, and a small boot scene.', 'The builder scripts', 'maps'],
      ['Assets/LR2/Data/', 0, 'Definitions of weapons, sound profiles, difficulty levels of the bots and rules of the modes.', 'The builder scripts and the agents', 'game'],
      ['Data/Profiles/', 0, 'The fitted profile of the human bot, human_behavior_fit.json.', 'The fitting tools of the index', 'bots'],
      ['Data/Logs/', 0, 'Recorded matches. Recordings of the player are ignored by git and stay on the machine of the developer.', 'The game', 'data'],
      ['Docs/Research/', 0, 'The method of the index, the record of every bench, the columns of the recordings, and the replay studio.', 'The agents', 'hli'],
      ['Docs/AI_Collaboration/', 0, 'The study of the collaboration: protocol, research log, ledgers as CSV files, analysis scripts and figures.', 'The agents and the analysis scripts', 'agents'],
      ['Docs/Presentation/', 0, 'A deck of 57 slides for a talk of one hour, as a web page and as a PowerPoint file, with an appendix of the numbers behind the slides. The slides are from 12-02 and quote version 2 of the index.', 'Tools/build_presentation.py', 'start'],
      ['Docs/Hub/src/', 0, 'The sources of this page: one HTML file and one script per zone, the glossaries, the style sheets.', 'Claude', 'start'],
      ['Tools/', 0, 'Scripts outside Unity: the bench and scoring of the index, the checker of recordings, the map fingerprint comparison, the launcher of the public edition, and the builder of this page.', 'The agents', 'qa'],
      ['THIRD_PARTY_ASSETS.md', 0, 'The packages that are not in the repository, with their folders, and the licences of the fonts and skies that are.', 'The agents', 'start']
    ];
    var s = { i: 2 }, list = h('div', { class: 'pipeline' }), det = h('div', { class: 'detail', 'aria-live': 'polite' }), btns = [];
    function show() {
      var t = T[s.i]; btns.forEach(function (b, i) { b.setAttribute('aria-pressed', i === s.i ? 'true' : 'false'); });
      LR.clear(det); det.appendChild(h('h5', { text: t[0] })); det.appendChild(h('p', { text: t[2] }));
      det.appendChild(h('dl', { class: 'kv' }, h('dt', { text: 'Written by' }), h('dd', { text: t[3] }), h('dt', { text: 'Explained in' }), h('dd', null, h('a', { href: '#' + t[4], text: 'the zone ' + (ZONE_NAME[t[4]] || t[4]) }))));
    }
    T.forEach(function (t, i) {
      var b = h('button', { type: 'button', class: 'pstep', style: 'text-align:left;cursor:pointer;box-sizing:border-box;width:calc(100% - ' + (t[1] * 18) + 'px);margin-left:' + (t[1] * 18) + 'px', onclick: function () { s.i = i; ctx.touch(); show(); } },
        h('span', { class: 'n', text: /\/$/.test(t[0]) ? 'D' : 'F' }), h('span', { class: 'b' }, h('b', { text: t[0], style: 'font-family:var(--mono);font-size:12.5px;overflow-wrap:anywhere' })));
      btns.push(b); list.appendChild(b);
    });
    ctx.stage.appendChild(det); ctx.stage.appendChild(h('p', { class: 'cap', text: 'D marks a folder; F marks a file.' })); ctx.stage.appendChild(list);
    show();
  });
})();
