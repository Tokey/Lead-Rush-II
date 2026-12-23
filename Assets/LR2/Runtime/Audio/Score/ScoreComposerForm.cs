using System;

namespace LR2.Score
{
    // The large form: opening, build, drives, turning points with a new key, the last 30 seconds, the end; and inside a drive the order of the
    // phrases (state, add, contrast, vary, strip, lift, full). The game bends it: a fight pulls the drive forward, a long quiet makes room and suspense.
    public sealed partial class ScoreComposer
    {
        /// <summary>What a phrase is for.</summary>
        private enum Role : byte
        {
            Countdown, Open, Build,
            State, Vary, Add, Contrast, Strip, Lift, Full,          // drive
            Pulse, Space, Creep,                                    // long quiet
            Break, Turn,                                            // on the way to a new key: slow, or straight through a fight
            FinalLift, FinalDrive, LastTen, Sudden,
            End, After, Count
        }

        private enum FormPart : byte { Opening, Building, Driving, Turning, Final, Over }

        private static readonly Role[][] Blocks =
        {
            new[] { Role.State, Role.Add, Role.Contrast, Role.Full },
            new[] { Role.State, Role.Vary, Role.Strip, Role.Full },
            new[] { Role.Add, Role.Contrast, Role.Lift, Role.Full },
            new[] { Role.State, Role.Contrast, Role.Strip, Role.Lift, Role.Full },
            new[] { Role.Strip, Role.Add, Role.Vary, Role.Lift, Role.Full },
            new[] { Role.Vary, Role.Contrast, Role.Add, Role.Strip },
            new[] { Role.State, Role.Vary, Role.Contrast, Role.Strip, Role.Add }
        };
        private static readonly Role[] MenuOrder = { Role.Open, Role.State, Role.Add, Role.Contrast, Role.Strip, Role.Full, Role.Space, Role.Creep, Role.Vary, Role.Lift, Role.Full, Role.Break };

        // a network match may wait long for its players, and the end screen may stay open for minutes: both go through a small form of their own
        private static readonly Role[] WaitOrder = { Role.Countdown, Role.Countdown, Role.Pulse, Role.Space, Role.Creep, Role.Strip };
        private static readonly Role[] OverOrder = { Role.After, Role.Pulse, Role.Contrast, Role.Space, Role.After, Role.Creep, Role.State, Role.Strip };

        // energy the role adds at its start and its end
        private static readonly float[] RoleFrom = new float[(int)Role.Count], RoleTo = new float[(int)Role.Count];

        static ScoreComposer()
        {
            void Set(Role r, float a, float b) { RoleFrom[(int)r] = a; RoleTo[(int)r] = b; }
            Set(Role.Countdown, -0.10f, 0.02f); Set(Role.Open, -0.05f, 0.05f); Set(Role.Build, -0.02f, 0.08f);
            Set(Role.State, 0f, 0f); Set(Role.Vary, 0f, 0.02f); Set(Role.Add, 0.01f, 0.04f); Set(Role.Contrast, -0.03f, 0.03f);
            Set(Role.Strip, -0.08f, -0.02f); Set(Role.Lift, -0.04f, 0.10f); Set(Role.Full, 0.07f, 0.09f);
            Set(Role.Pulse, 0f, 0f); Set(Role.Space, -0.05f, -0.03f); Set(Role.Creep, -0.03f, 0.07f);
            Set(Role.Break, -0.12f, 0.02f); Set(Role.Turn, 0f, 0.10f);
            Set(Role.FinalLift, 0f, 0.10f); Set(Role.FinalDrive, 0.06f, 0.10f); Set(Role.LastTen, 0.06f, 0.14f); Set(Role.Sudden, 0f, 0.05f);
        }

        // ---------- what the composer knows of the match
        private ScoreState _state;
        private float _hot, _hotSlow, _quiet, _dark, _boost, _leadSlow, _lean, _push;
        private double _followed;
        private bool _following;
        private float _disagree;            // seconds the state says something else than the last death or return

        // ---------- form
        private FormPart _formPart;
        private int _stage;                 // which key
        private int _turns, _turnsDone;
        private readonly float[] _turnAt = new float[8];
        private int _openBars, _driveBars;  // bars since the drive began
        private int _block, _blockStep, _lastBlock;
        private int _phraseNo, _menuStep, _afterCount, _waitCount;
        private PhrasePlan _phrase;
        private bool _cut;                  // the next bar begins a new phrase
        private int _cutAt = -1;            // or this one does (a phrase that is cut keeps an even number of bars)
        private Role _wanted; private bool _wantedSet;
        private bool _final, _lastTen, _over;
        private ScorePhase _plannedPhase;   // phase of the match the phrase was written for
        private int _keyStage;              // stage the phrase before was written in
        private readonly sbyte[] _padLast = new sbyte[4];

        // ---------- figures in use
        private int _groove, _bass, _ostA, _ostB, _arp;
        private Part _colours;
        private readonly int[] _partAge = new int[16];
        private LeadForm _lastForm, _formBefore;
        private int _climb;

        // ---------- tempo
        private float _bpm, _bpmHome, _bpmWish;

        private void PlanForm(ref ScoreRandom r)
        {
            _bpmHome = r.Range(_style.bpmLow, _style.bpmHigh);
            _bpm = _bpmHome; _bpmWish = _bpmHome;
            bool endless = _matchSeconds < 45f || _matchSeconds > 1500f;
            _turns = endless ? 99 : Math.Min(6, Math.Max(1, (int)Math.Round(_matchSeconds / 165f)));
            for (int i = 0; i < _turnAt.Length; i++) _turnAt[i] = endless || i >= _turns ? 2f : 0.07f + 0.87f * (i + 1f) / (_turns + 1f) + r.Range(-0.035f, 0.035f);
            _openBars = _matchSeconds > 240f || endless ? 8 : 4;
            _formPart = FormPart.Opening; _stage = 0; _keyStage = 0; _turnsDone = 0; _driveBars = 0;
            _lastBlock = -1; _block = PickBlock(ref r); _blockStep = 0; _phraseNo = 0; _menuStep = 0; _afterCount = 0; _waitCount = 0;
            _phrase = null; _cut = false; _cutAt = -1; _wantedSet = false; _tunesInRow = 0; _sinceTheme = 0; _altScene = 0UL; _final = _lastTen = _over = false;
            _groove = 0; _bass = 0; _ostA = 0; _ostB = 1; _arp = 0; _colours = Part.None; Array.Clear(_partAge, 0, _partAge.Length);
            _lastForm = _formBefore = LeadForm.Rest; _climb = 0; _lastCycle = null; _stringsLast = 0;
            Array.Clear(_padLast, 0, 4); Array.Clear(_lastFills, 0, _lastFills.Length);
            Array.Clear(_grooveHeard, 0, GroovesMade); _grooveHeard[0] = 1; Array.Clear(_ostHeard, 0, OstinatosMade);
            _sceneBars = 0; _back = false; _leadSlow = 0f; _lean = 0f;
            _push = 0.5f; _hot = _hotSlow = 0f; _quiet = 0f; _dark = 0f; _boost = 0f; _followed = 0.0; _following = false; _crashBar = -99;
        }

        private int PickBlock(ref ScoreRandom r)
        {
            int b = r.Int(Blocks.Length);
            if (b == _lastBlock) b = (b + 1 + r.Int(Blocks.Length - 1)) % Blocks.Length;
            _lastBlock = b;
            return b;
        }

        private float NextTempo(int bar)
        {
            // the tempo leans by a few beats a minute with the way the player plays; never faster than the ear follows
            float step = 0.0045f * _bpm;
            _bpm += Math.Max(-step, Math.Min(step, _bpmWish - _bpm));
            return _bpm;
        }

        // ---------------------------------------------------------------- the state, smoothed

        /// <summary>Takes the newest state in. The events of death and return are quicker than the state: they win until the state has disagreed for a while.</summary>
        private void Follow(ref ScoreState st, double now)
        {
            double dt = _following ? now - _followed : 0.1;
            if (dt < 0.0) dt = 0.0; else _followed = now;
            if (dt > 4.0) dt = 4.0;
            _following = true;
            _disagree = st.alive == _deadNow ? _disagree + (float)dt : 0f;
            if (_disagree > 0.7f) { _deadNow = !st.alive; _disagree = 0f; }
            if (st.alive == _deadNow && !_deadNow) st.health = 1f;      // back already, the old wounds are not
            st.alive = !_deadNow;
            _state = st;
            _hot = Clamp01(Math.Max(st.intensity, Math.Max(0.40f * st.contact, 0.60f * st.danger)));
            _hotSlow += (_hot - _hotSlow) * (1f - (float)Math.Exp(-dt / 10.0));
            _quiet = _hot > 0.26f ? 0f : _quiet + (float)dt;
            _boost = Math.Max(0f, _boost - 0.012f * (float)dt);
            // a change of the lead counts more than a lead that has stood for minutes
            _leadSlow += (st.lead - _leadSlow) * (1f - (float)Math.Exp(-dt / 35.0));
            _lean = Math.Max(-1f, Math.Min(1f, 0.55f * st.lead + 0.8f * (st.lead - _leadSlow)));
            _dark += (st.dark - _dark) * (1f - (float)Math.Exp(-dt / 6.0));
            _push += (st.aggression - _push) * (1f - (float)Math.Exp(-dt / 15.0));
            _climb = Math.Min(5, Math.Max(0, st.streak));
            bool play = st.phase == ScorePhase.Play || st.phase == ScorePhase.SuddenDeath;
            _bpmWish = _bpmHome * (1f + (play ? 0.020f * (st.aggression - 0.5f) + 0.008f * st.progress + 0.008f * _hotSlow : 0f) + (_final ? 0.028f : 0f) + (_lastTen ? 0.008f : 0f));
        }

        private bool Playing => _state.phase == ScorePhase.Play || _state.phase == ScorePhase.SuddenDeath;
        private bool Ended => _state.phase == ScorePhase.Won || _state.phase == ScorePhase.Lost || _state.phase == ScorePhase.Draw;

        /// <summary>How much of the orchestra may play, 0..1: the form gives the floor, the fight gives the rest.</summary>
        private float Energy(Role role, in ScoreState st)
        {
            if (st.phase == ScorePhase.Menu)
            {
                switch (role)
                {
                    case Role.Open: return 0.32f; case Role.State: return 0.46f; case Role.Add: return 0.54f; case Role.Contrast: return 0.50f; case Role.Strip: return 0.42f;
                    case Role.Full: return 0.66f; case Role.Space: return 0.22f; case Role.Creep: return 0.34f; case Role.Vary: return 0.54f; case Role.Lift: return 0.48f; default: return 0.20f;
                }
            }
            if (Ended)
            {
                switch (role) { case Role.End: return 0.28f; case Role.Pulse: case Role.Strip: return 0.32f; case Role.Creep: return 0.34f; case Role.Contrast: return 0.38f; case Role.State: return 0.40f; default: return 0.22f; }
            }
            float floor;
            switch (role)
            {
                case Role.Countdown: floor = 0.20f; break;
                case Role.Open: floor = 0.24f; break;
                case Role.Build: floor = 0.27f; break;
                case Role.FinalLift: case Role.FinalDrive: floor = 0.66f; break;
                case Role.LastTen: floor = 0.74f; break;
                case Role.Sudden: floor = 0.52f; break;
                case Role.Break: floor = 0.16f; break;
                default: floor = 0.23f + 0.08f * st.progress; break;
            }
            if (_formPart == FormPart.Driving)
            {
                // a long quiet takes the floor down to suspense, and after a while the piece starts to climb by itself
                float q = Clamp01((_quiet - 6f) / 10f) * (1f - Clamp01((_quiet - 46f) / 20f));
                floor -= 0.12f * q;
            }
            float e = floor + (1f - floor) * 0.95f * (float)Math.Pow(_hot, 1.25);
            e += 0.06f * (st.aggression - 0.5f) + 0.03f * st.flow;
            e += _boost * (1f - e);
            return Math.Min(1f, Math.Max(0.06f, e));
        }

        // ---------------------------------------------------------------- phrases

        private Role NextRole(int bar, in ScoreState st, out int bars)
        {
            bars = 8;
            if (_wantedSet)
            {
                _wantedSet = false;
                if (Playing && !_final && !_lastTen)
                {
                    if (_formPart < FormPart.Driving) { _formPart = FormPart.Driving; _driveBars = 0; }
                    bars = RoleBars(_wanted, st);
                    return _wanted;
                }
            }
            if (st.phase == ScorePhase.Menu)
            {
                Role m = MenuOrder[_menuStep++ % MenuOrder.Length];
                bars = RoleBars(m, st);
                return m;
            }
            if (st.phase == ScorePhase.Countdown) { Role w = WaitOrder[_waitCount++ % WaitOrder.Length]; bars = w == Role.Countdown ? 4 : RoleBars(w, st); return w; }
            if (Ended)
            {
                if (_formPart != FormPart.Over) { _formPart = FormPart.Over; _afterCount = 0; bars = 4; return Role.End; }
                Role a = OverOrder[_afterCount++ % OverOrder.Length];
                if (a == Role.After && _afterCount > 1) { ChooseKey(); NextKey(); }
                bars = RoleBars(a, st);
                return a;
            }
            if (st.phase == ScorePhase.SuddenDeath) { bars = 8; return Role.Sudden; }
            if (_lastTen || (st.secondsLeft < 11f && _final)) { bars = 8; return Role.LastTen; }
            if (_final || (st.secondsLeft < 31f && _matchSeconds > 60f))
            {
                bool first = _formPart != FormPart.Final;
                _formPart = FormPart.Final; _final = true;
                if (first) { bars = 4; ChooseKey(); NextKey(); return Role.FinalLift; }
                return Role.FinalDrive;
            }
            switch (_formPart)
            {
                case FormPart.Opening:
                    if (_phraseNo == 0 || _phrase == null || _plannedPhase == ScorePhase.Countdown) { bars = _hot > 0.5f ? 4 : _openBars; _formPart = FormPart.Building; return Role.Open; }
                    _formPart = FormPart.Building; bars = 4; return Role.Build;
                case FormPart.Building:
                    if (_hot > 0.55f || _phrase.role == Role.Build) { _formPart = FormPart.Driving; _driveBars = 0; break; }
                    bars = _openBars; return Role.Build;
                case FormPart.Turning:
                    _formPart = FormPart.Driving; _driveBars = 0; _block = PickBlock(ref _rng); _blockStep = 0;
                    bars = 8; return _hot > 0.35f ? Role.Full : Role.State;
            }
            // a drive: is it time for the turning point?
            bool due = _turnsDone < _turns && (_turns > 90 ? _driveBars >= 72 : st.progress >= _turnAt[Math.Min(_turnAt.Length - 1, _turnsDone)]) && _driveBars >= 24;
            if (due && (_hotSlow < 0.55f || _driveBars > 40))
            {
                _formPart = FormPart.Turning; _turnsDone++;
                if (_hot < 0.55f) { bars = _matchSeconds > 240f || _turns > 90 ? 8 : 4; return Role.Break; }
                bars = 4; return Role.Turn;
            }
            if (_quiet > 7f && _quiet < 60f && _hot < 0.26f)
            {
                Role q = _phrase.role == Role.Pulse ? Role.Space : _phrase.role == Role.Space ? Role.Creep : Role.Pulse;
                bars = q == Role.Space ? 4 : 8;
                _blockStep = 0;
                return q;
            }
            Role role = Step(false);
            if (role == Role.Strip && _phrase.role == Role.Strip) role = Role.Add;
            bars = RoleBars(role, st);
            return role;
        }

        /// <summary>The next step of the drive; one that must arrive with weight (after a death, out of a quiet) skips the thin ones.</summary>
        private Role Step(bool strong)
        {
            for (int i = 0; ; i++)
            {
                if (_blockStep >= Blocks[_block].Length) { _block = PickBlock(ref _rng); _blockStep = 0; }
                Role role = Blocks[_block][_blockStep++];
                if (strong && i < 3 && (role == Role.Strip || role == Role.Lift)) continue;
                return role == Role.Full && _hot < 0.30f ? Role.Vary : role;
            }
        }

        private static int RoleBars(Role role, in ScoreState st)
        {
            switch (role) { case Role.Strip: case Role.Lift: case Role.Turn: case Role.Space: case Role.End: case Role.FinalLift: return 4; default: return 8; }
        }

        private static readonly float[] ModeLight = { 0f, 1f, -1f, -0.6f };      // by ScoreScale
        private int _nextStage;

        /// <summary>Which key comes next: of the next two of the match the one whose mode fits how it stands (ahead dorian, behind phrygian or harmonic).</summary>
        private void ChooseKey()
        {
            int a = _stage < Stages - 1 ? _stage + 1 : 1, b = a < Stages - 1 ? a + 1 : 1;
            _nextStage = a;
            if (b != _stage && _keys[b].tonic != _keys[_stage].tonic && Playing && _lean * (ModeLight[(int)_keys[b].mode] - ModeLight[(int)_keys[a].mode]) > 0.15f) _nextStage = b;
        }

        private void NextKey() { _stage = _nextStage; }

        /// <summary>Whether the phrase ends on a chord that belongs to the next key.</summary>
        private static bool Leaves(Role role) => role == Role.Break || role == Role.Turn;

        private void StartPhrase(int bar, in ScoreState st)
        {
            PhrasePlan last = _phrase;
            if (last != null) Array.Copy(last.pad, last.Slot(Math.Max(0, Math.Min(last.bars, bar - last.startBar) - 1), 8) * 4 + 4, _padLast, 0, 4);
            _cutAt = -1;
            Role role = NextRole(bar, st, out int bars);
            PhrasePlan p = _phrases[_phraseNo & (Ring - 1)];
            _plannedPhase = st.phase;
            p.number = _phraseNo++; p.startBar = bar; p.bars = bars; p.role = role;
            p.tunes = 0; p.tuneInBass = 0; p.strip = -1; p.crash = 0f; p.riser = false; p.softStart = false; p.fillMid = p.fillEnd = Fill.None; p.fillMidStep = p.fillEndStep = 16; p.fillEndSize = 0.7f;
            if (_formPart == FormPart.Driving) _driveBars += bars;
            float e = Energy(role, st);
            if (Leaves(role)) ChooseKey();
            p.stage = _stage; p.tonic = _keys[_stage].tonic; p.mode = _keys[_stage].mode;
            ChooseHarmony(p, role, st, e);
            ChooseFigures(p, role, last, e);
            ChooseParts(p, role, last, st, e);
            ChooseTune(p, role, st, e);
            ChooseFills(p, role, last, e, bar);
            if (_stage != _keyStage) { _keyStage = _stage; }
            if (Leaves(role)) NextKey();        // the next phrase is written in the new key
            _phrase = p; _back = false;
            if (Trace != null) TracePhrase(p);
        }

        private void TracePlan()
        {
            string Text(Motif m) { string s = ""; for (int i = 0; i < m.count; i++) s += $" {m.deg[i]}@{m.pos[i]}+{m.len[i]}"; return FormattableString.Invariant($"{m.span}:{s} ({m.score:F2})"); }
            Trace("motif," + Text(_motif)); Trace("motif2," + Text(_motif2));
            for (int i = 0; i < Stages; i++) Trace($"key,{i},{_keys[i].tonic},{_keys[i].mode}");
            foreach (Riff f in _riffs)
            {
                string t = "";
                for (int s = 0; s < RiffGrid; s++) t += (s % 16 == 0 ? " |" : s % 4 == 0 ? " " : "") + (f.stroke[s] == Stroke.Rest ? "." : f.stroke[s] == Stroke.Mute ? "x" : (f.stroke[s] == Stroke.Chord ? "" : "'") + f.semi[s]);
                Trace($"riff,{f.id},{f.kind},{t}");
            }
            foreach (Groove g in _grooves)
            {
                Trace($"groove,{g.id},{g.kind},{_basses[g.id * 2]},{_basses[g.id * 2 + 1]}");
                for (int l = 0; l < Lanes; l++)
                {
                    string t = "";
                    for (int s = 0; s < Grid; s++) { float v = g.vel[l * Grid + s]; t += (s % 16 == 0 ? "|" : s % 4 == 0 ? " " : "") + (v <= 0f ? "." : ((int)(g.need[l * Grid + s] * 9.99f)).ToString()); }
                    Trace($"lane,{g.id},{(Lane)l},{t}");
                }
            }
        }
        private void TraceBar(BarPlan b) => Trace(FormattableString.Invariant($"bar,{b.bar},{b.start:F3},{b.spb:F4},{b.phrase.number},{b.inPhrase},{b.phrase.role},{b.energy:F3},{b.energyEnd:F3},{(b.floor ? 1 : 0)},{(b.dead ? 1 : 0)},{b.fill},{b.climb},{_hot:F3},{_boost:F3}"));
        private void TracePhrase(PhrasePlan p)
        {
            string chords = "";
            for (int h = 0; h < p.bars * 2; h++) if (!p.sameAs[h]) chords += (chords == "" ? "" : " ") + h + ":" + p.chord[h].root + "/" + p.chord[h].bass + "t" + p.chord[h].type;
            Half a = p.half[0], z = p.half[1];
            Trace(FormattableString.Invariant($"phrase,{p.number},{p.startBar},{p.bars},{p.role},{_formPart},{p.tonic},{p.mode},{chords},{a.groove.kind}#{a.groove.id}v{a.groove.change}>{z.groove.change},{a.bass}>{z.bass},{a.riff.kind}#{a.riff.id},{a.ostA.kind}#{a.ostA.id}v{a.ostA.change}>{z.ostA.change},{((p.parts | p.partsLate) & ~Part.Bass).ToString().Replace(", ", "+")},{p.form},{p.fillMid}/{p.fillEnd},{p.crash:F2},{_bpm:F2}"));
        }

        private void ChooseHarmony(PhrasePlan p, Role role, in ScoreState st, float e)
        {
            CycleUse use;
            switch (role)
            {
                case Role.Contrast: case Role.Full: use = CycleUse.Contrast; break;       // the wide part has a path of its own
                case Role.Pulse: case Role.Space: case Role.Creep: case Role.Open: case Role.Countdown: case Role.Sudden: use = CycleUse.Suspense; break;
                case Role.Break: case Role.End: case Role.After: use = CycleUse.Break; break;
                case Role.Lift: case Role.Turn: case Role.FinalLift: case Role.LastTen: use = CycleUse.Lift; break;
                case Role.FinalDrive: use = CycleUse.Final; break;
                default: use = CycleUse.Main; break;
            }
            // ahead the chords open, behind they darken
            float lean = Playing ? _lean : 0f, want = _style.light + 0.75f * lean - 0.12f * _dark;
            if (st.phase == ScorePhase.Won) want = 0.5f; else if (st.phase == ScorePhase.Lost) want = -0.6f;
            if (use == CycleUse.Main)
            {
                if (lean > 0.2f && _rng.Chance(0.35f + lean)) use = CycleUse.Light;
                else if (lean < -0.2f && _rng.Chance(0.35f - lean)) use = CycleUse.Dark;
            }
            Cycle c;
            // a path of chords belongs to its scene: it comes again with other figures before the next one is opened
            bool same = _lastCycle != null && _lastCycle.id / CyclesPerStage == _stage && _phraseNo > 1 && _lastCycle.use != CycleUse.Suspense && _lastCycle.use != CycleUse.Break && _lastCycle.use != CycleUse.Lift;
            bool keep = same && (use == CycleUse.Contrast) == (_lastCycle.use == CycleUse.Contrast) && ((role == Role.Vary || role == Role.Add || role == Role.Strip) && _lastCycle.heard < 4 || (role == Role.Full || role == Role.State) && _back && _lastCycle.heard < 5 && Math.Abs(_lastCycle.light - want) < 0.45f);
            c = keep ? _lastCycle : PickCycle(use, want, ref _rng);
            c.heard++; _lastCycle = c; p.cycle = c;
            for (int h = 0; h < p.bars * 2; h++)
            {
                p.chord[h] = c.At(h);
                p.sameAs[h] = h > 0 && p.chord[h].root == p.chord[h - 1].root && p.chord[h].mask == p.chord[h - 1].mask && p.chord[h].bass == p.chord[h - 1].bass;
            }
            if (Leaves(role)) Pivot(p);
            if (role == Role.End && Ended)
            {
                // the room after the last chord still holds that chord
                bool lost = st.phase == ScorePhase.Lost;
                var last = new Chord { root = (sbyte)(lost ? 8 : 0), bass = (sbyte)(lost ? 8 : 0), type = (byte)(st.phase == ScorePhase.Draw ? 7 : 8), light = lost ? -0.4f : 0.3f };
                foreach (int t in ChordTones[last.type]) last.mask |= (ushort)(1 << Pc(last.root + t));
                for (int h = 0; h < 4 && h < p.bars * 2; h++) { p.chord[h] = last; p.sameAs[h] = h > 0; }
                if (p.bars > 2) p.sameAs[4] = false;
            }
            // voices, each chord from the one before
            Array.Copy(_padLast, 0, p.pad, 0, 4);
            float centre = 57f + 5f * e + 1.2f * _climb - 3f * _dark;
            int low = (int)centre - 11, high = (int)centre + 13;
            for (int h = 0; h < p.bars * 2; h++)
                if (p.sameAs[h]) Array.Copy(p.pad, h * 4, p.pad, h * 4 + 4, 4);
                else Lead(p.chord[h], p.tonic, low, high, p.pad, h * 4, h * 4 + 4);
        }

        /// <summary>The last bar before a new key stands on a chord that pulls into it: its flat seventh, its fifth held open, or its flat second.</summary>
        private void Pivot(PhrasePlan p)
        {
            int shift = Pc(_keys[_nextStage].tonic - p.tonic);
            int bass = p.chord[p.bars * 2 - 3].bass, best = 10, bestCost = 99;
            for (int k = 0; k < 3; k++)
            {
                int root = k == 0 ? 10 : k == 1 ? 7 : 1;
                int cost = Distance(Pc(shift + root), bass) + (k == 2 ? 2 : 0);
                if (Pc(shift + root) == bass) cost += 3;
                if (cost < bestCost) { bestCost = cost; best = root; }
            }
            int at = Pc(shift + best);
            int[] tones = ChordTones[8];
            var c = new Chord { root = (sbyte)at, bass = (sbyte)at, tension = 0.9f, light = 0.2f };
            foreach (int t in tones) c.mask |= (ushort)(1 << Pc(at + t));
            int from = p.bars * 2 - (p.bars > 4 ? 4 : 2);
            for (int h = from; h < p.bars * 2; h++) { p.chord[h] = c; p.sameAs[h] = h > from; }
        }

        private void ChooseFigures(PhrasePlan p, Role role, PhrasePlan last, float e)
        {
            // a scene is one riff with its beat and its bass: verse and wide part, 16 to 32 bars; the next verse may open another one
            if (last != null) _sceneBars += Math.Max(0, p.startBar - last.startBar);
            bool verse = role == Role.State || role == Role.Vary || role == Role.Add || role == Role.Contrast;
            bool fresh = last == null || role == Role.FinalLift || Leaves(last.role) || (role == Role.Sudden && last.role != Role.Sudden) || _sceneBars >= 40
                || (_sceneBars >= 16 && !_back && (role == Role.State || (verse && last.role == Role.Full)));
            if (fresh) _sceneBars = 0;
            if (fresh && last != null)
            {
                // the first riff is the one of the match: it comes back between the others, and the end belongs to it
                int g = 0;
                if (role != Role.FinalLift || _groove == 0)
                {
                    int half = _turnsDone % 2 == 0 ? 0 : 4;
                    for (int i = 0; i < GroovesMade; i++)
                        _w[i] = i == _groove ? 0f : (i / 4 == half / 4 ? 1f : 0.22f) * (_grooves[i].kind == _grooves[_groove].kind ? 0.3f : 1f) / (1f + 1.5f * _grooveHeard[i]) * Suits(_grooves[i].kind);
                    if (_groove != 0) _w[0] = Math.Max(_w[0], 0.9f);
                    g = _rng.Pick(_w, GroovesMade);
                }
                _groove = g; _bass = PickBass(g);
                _grooveHeard[g]++;
                // another scene, another band: some instruments take the sound of the other palette
                for (int i = 0; i < (int)Ins.Count; i++)
                    if (_insAlt[i] != _ins[i] && _rng.Chance(0.5f)) _altScene ^= 1UL << i;
            }
            p.alt = _altScene;
            if (last != null && !fresh && role == Role.Add && _rng.Chance(0.4f)) _bass = _groove * BassesPerGroove + (_bass % BassesPerGroove + 1) % BassesPerGroove;
            if (last == null || fresh || role == Role.Contrast || role == Role.Creep)
            {
                _ostA = PickOstinato(_ostA, -1);
                _ostB = PickOstinato(_ostB, (int)_ostinatos[_ostA].kind);
                _arp = (_arp + 1 + _rng.Int(ArpsMade - 1)) % ArpsMade;
            }
            Half a = p.half[0], b = p.half[1];
            bool changed = !fresh && last != null;
            int change = changed ? 1 + _rng.Int(GrooveChanges - 1) : 0;
            if (changed && change == _grooveChange) change = 1 + change % (GrooveChanges - 1);
            _grooveChange = change;
            bool wide = role == Role.Full || role == Role.FinalDrive || (role == Role.Contrast && _rng.Chance(0.6f));
            a.riff = b.riff = wide ? _riffs[GroovesMade + (_groove + _turnsDone) % WideRiffs] : _riffs[_groove];
            a.groove.CopyFrom(_grooves[_groove]);
            if (change > 0) VaryGroove(a.groove, change, ref _rng);
            if (wide) Tops(a.groove, 0, a.groove.open == 0 ? 2 : a.groove.open, 1);
            a.bass = _basses[_bass]; b.bass = p.bars > 4 && _rng.Chance(0.25f) ? _basses[_bass ^ 1] : a.bass;
            a.ostA.CopyFrom(_ostinatos[_ostA]); a.ostB.CopyFrom(_ostinatos[_ostB]); a.arp.CopyFrom(_arps[_arp]);
            if (changed) { VaryFigure(a.ostA, _rng.Int(FigureChanges), ref _rng); VaryFigure(a.ostB, _rng.Int(FigureChanges), ref _rng); if (_rng.Chance(0.4f)) VaryFigure(a.arp, 5, ref _rng); }
            if (role == Role.LastTen || role == Role.Sudden) a.ostA.pedal = true;
            // the second half says the same with one thing changed
            b.groove.CopyFrom(a.groove);
            if (p.bars > 4) VaryGroove(b.groove, 1 + _rng.Int(GrooveChanges - 1), ref _rng);
            b.ostA.CopyFrom(a.ostA); if (p.bars > 4 && _rng.Chance(0.5f)) VaryFigure(b.ostA, 1 + _rng.Int(FigureChanges - 1), ref _rng);
            b.ostB.CopyFrom(a.ostB); if (p.bars > 4 && _rng.Chance(0.5f)) VaryFigure(b.ostB, 1 + _rng.Int(FigureChanges - 1), ref _rng);
            b.arp.CopyFrom(a.arp);
        }
        /// <summary>Who pushes gets the grammars that run, who holds the ones that wait and weigh.</summary>
        private float Suits(GrooveKind kind)
        {
            bool runs = kind == GrooveKind.Rock || kind == GrooveKind.Drive || kind == GrooveKind.Gallop || kind == GrooveKind.Punk;
            return Playing ? (float)Math.Exp((runs ? 1.8 : -1.8) * (_push - 0.5f)) : 1f;
        }

        /// <summary>Of the basses written for a groove the busier one for a player who pushes, the sparer one for a player who holds.</summary>
        private int PickBass(int groove)
        {
            int first = groove * BassesPerGroove;
            bool turned = Busy[(int)_basses[first]] < Busy[(int)_basses[first + 1]];
            int busy = turned ? first + 1 : first, spare = turned ? first : first + 1;
            if (Playing && _push > 0.62f && _rng.Chance(0.75f)) return busy;
            if (Playing && _push < 0.38f && _rng.Chance(0.75f)) return spare;
            return first + (_grooveHeard[groove] + _rng.Int(2)) % BassesPerGroove;
        }

        private static readonly int[] Busy = { 2, 1, 0, 3 };     // by BassKind

        private int _grooveChange, _sceneBars;
        private ulong _altScene;
        private readonly byte[] _grooveHeard = new byte[GroovesMade];
        private bool _back;                 // this phrase picks up what a death has interrupted

        // ---------------------------------------------------------------- who plays

        private static readonly Part[] Colours = { Part.OstA, Part.OstB, Part.Arp, Part.PadWarm, Part.Strings, Part.Brass };
        private static readonly float[] ColourNeed = { 0.10f, 0.52f, 0.10f, 0.20f, 0.36f, 0.66f };

        private float ColourWeight(int i)
        {
            switch (i) { case 0: return 1.5f * _style.ostinato; case 1: return 0.7f * _style.ostinato; case 2: return _style.arp; case 3: return _style.warm; case 4: return _style.strings; default: return _style.brass; }
        }

        /// <summary>The set of colours changes by one or two voices per phrase: what has played longest leaves, what was silent longest comes in.</summary>
        private void ChooseParts(PhrasePlan p, Role role, PhrasePlan last, in ScoreState st, float e)
        {
            float level = e + 0.5f * (RoleFrom[(int)role] + RoleTo[(int)role]);
            int count = 0;
            for (int i = 0; i < Colours.Length; i++)
            {
                if ((_colours & Colours[i]) != 0 && ColourNeed[i] > level + 0.06f) { _colours &= ~Colours[i]; _partAge[i] = -1; }
                if ((_colours & Colours[i]) != 0) { count++; _partAge[i]++; } else _partAge[i]--;
            }
            int want = (int)Math.Round(0.7f + 2.2f * level + (Playing ? 0.6f * st.progress + 0.6f * (st.flow - 0.4f) : 0f)) + (role == Role.Full || role == Role.FinalDrive ? 1 : role == Role.Space || role == Role.Break ? -1 : 0);
            want = Math.Max(1, Math.Min(4, want));       // the guitars are the band, these are the colours behind it
            if (count >= want || (count > 1 && _rng.Chance(0.55f)))
            {
                int oldest = -1;
                for (int i = 0; i < Colours.Length; i++) if ((_colours & Colours[i]) != 0 && _partAge[i] >= 2 && (oldest < 0 || _partAge[i] > _partAge[oldest])) oldest = i;
                if (oldest < 0 && count > want) for (int i = 0; i < Colours.Length; i++) if ((_colours & Colours[i]) != 0) oldest = i;
                if (oldest >= 0) { _colours &= ~Colours[oldest]; _partAge[oldest] = -1; count--; }
            }
            int adds = role == Role.Full || last == null ? 3 : 2;
            while (count < want && adds-- > 0)
            {
                for (int i = 0; i < Colours.Length; i++)
                    _w[i] = (_colours & Colours[i]) != 0 || ColourNeed[i] > level + 0.02f ? 0f : ColourWeight(i) * (_partAge[i] >= -1 && last != null ? 0.15f : Math.Min(2f, 0.6f - 0.25f * _partAge[i]));
                int add = _rng.Pick(_w, Colours.Length);
                if (_w[add] <= 0f) break;
                _colours |= Colours[add]; _partAge[add] = 1; count++;
            }
            Part parts = Part.Bass | Part.Riff | _colours;
            if (level > 0.55f) parts &= ~Part.Arp;      // the clean guitar has no place beside the loud ones
            int room = level > 0.42f ? 1 : 2, moving = 0;
            for (int i = 0; i < 3; i++) if ((parts & Colours[i]) != 0) moving++;
            while (moving > room)
            {
                int drop = -1;
                for (int i = 0; i < 3; i++) if ((parts & Colours[i]) != 0 && (drop < 0 || _partAge[i] > _partAge[drop])) drop = i;
                parts &= ~Colours[drop]; moving--;
            }
            bool grit = e > 0.50f ? _rng.Chance(0.40f + 0.60f * _style.grit) : e > 0.38f && _rng.Chance(0.5f * _style.grit);
            if (grit) parts |= Part.Grit;
            if ((parts & Part.PadWarm) == 0 || e < 0.34f || _dark > 0.6f) parts |= Part.PadDark;
            if (e < 0.30f) parts |= Part.Sub;
            if (e < 0.42f || role == Role.Break || role == Role.Space) parts |= Part.Tex1;
            if (st.storm > 0.35f || (role == Role.Creep || role == Role.Sudden) && _rng.Chance(0.7f)) parts |= Part.Tex2;
            switch (role)
            {
                case Role.Strip:
                    // less is a change too: drums and bass alone, guitars without the foot, the riff bare, toms under it
                    p.strip = _rng.Int(4);
                    if (p.strip == _lastStrip) p.strip = (p.strip + 1) % 4;
                    _lastStrip = p.strip;
                    if (p.strip == 0) parts &= Part.Bass | Part.Grit | Part.OstA;
                    else if (p.strip == 1) parts &= ~(Part.Brass | Part.Strings | Part.OstB);
                    else if (p.strip == 2) parts = (parts & (Part.Bass | Part.Grit | Part.Riff)) | Part.Tex1;
                    else parts &= ~(Part.Arp | Part.OstB | Part.PadWarm | Part.Brass);
                    break;
                case Role.Space: parts = (parts & ~(Part.Grit | Part.Brass | Part.Riff)) | Part.Arp | Part.Tex1 | Part.PadDark | Part.Sub; break;
                case Role.Break: parts = (parts & ~(Part.Grit | Part.Brass | Part.OstB)) | Part.Arp | Part.PadDark | Part.Sub | Part.Tex1; break;
                case Role.End: case Role.After: parts = Part.PadDark | Part.PadWarm | Part.Sub | Part.Tex1 | (role == Role.After ? Part.Strings | Part.Arp : 0); break;
                case Role.Countdown: parts = Part.Bass | Part.Riff | Part.PadDark | Part.Sub | Part.Tex1; break;
                case Role.FinalDrive: parts |= Part.OstA; break;
                case Role.LastTen: parts |= Part.OstA | Part.OstB; parts &= ~Part.PadWarm; break;
                case Role.Sudden: parts = (parts & ~(Part.PadWarm | Part.Arp | Part.Strings)) | Part.OstA | Part.PadDark; break;
            }
            p.parts = parts;
            // one more voice from the middle of the phrase on
            p.partsLate = Part.None;
            if (role == Role.Add || role == Role.Lift || role == Role.Build || role == Role.Creep || role == Role.FinalLift)
            {
                for (int i = 0; i < Colours.Length; i++) _w[i] = (parts & Colours[i]) != 0 || ColourNeed[i] > level + 0.10f ? 0f : ColourWeight(i);
                int add = _rng.Pick(_w, Colours.Length);
                if (_w[add] > 0f) { p.partsLate = Colours[add]; if (role == Role.Add) { _colours |= Colours[add]; _partAge[add] = 1; } }
            }
        }
        private int _lastStrip = -1;

        // ---------------------------------------------------------------- tune, fills

        private readonly float[] _formWeight = new float[(int)LeadForm.Count];

        private void ChooseTune(PhrasePlan p, Role role, in ScoreState st, float e)
        {
            Array.Clear(_formWeight, 0, _formWeight.Length);
            void W(LeadForm f, float w) { _formWeight[(int)f] = w; }
            float rest = _style.leadSpace * 2.2f;
            switch (role)
            {
                case Role.Countdown: case Role.End: W(LeadForm.Rest, 1f); break;
                case Role.Open: W(LeadForm.Hint, 1f); break;
                case Role.Build: W(LeadForm.Hint, 0.5f); W(LeadForm.Counter, 0.5f); W(LeadForm.Rest, 0.6f); break;
                case Role.State: W(LeadForm.Statement, _formHeard[(int)LeadForm.Statement] == 0 ? 6f : 1.4f); W(LeadForm.Call, 0.9f); W(LeadForm.Counter, 0.7f); W(LeadForm.Rest, rest * 0.7f); break;
                case Role.Vary: W(LeadForm.Rest, rest); W(LeadForm.Fragment, 0.8f); W(LeadForm.Counter, 0.8f); W(LeadForm.Invert, 0.6f); W(LeadForm.BassTune, 0.4f); break;
                case Role.Add: W(LeadForm.Rest, rest * 1.4f); W(LeadForm.Counter, 0.8f); W(LeadForm.Statement, 0.4f); W(LeadForm.Hint, 0.3f); break;
                case Role.Contrast: W(LeadForm.Sequence, 1.1f); W(LeadForm.Invert, 0.7f); W(LeadForm.Call, 0.8f); W(LeadForm.Fragment, 0.6f); W(LeadForm.Rest, rest * 0.6f); break;
                case Role.Strip: W(LeadForm.BassTune, p.strip == 2 ? 3f : 0.7f); W(LeadForm.Rest, rest * 1.2f); W(LeadForm.Hint, 0.4f); break;
                case Role.Lift: case Role.Turn: W(LeadForm.Fragment, 1f); W(LeadForm.Sequence, 1f); W(LeadForm.Augment, 0.6f); W(LeadForm.Rest, rest * 0.4f); break;
                case Role.Full: W(LeadForm.Octaves, 1.8f); W(LeadForm.Augment, 0.5f); W(LeadForm.Sequence, 0.7f); W(LeadForm.Statement, 0.5f); W(LeadForm.Rest, rest * 0.4f); break;
                case Role.Pulse: W(LeadForm.Rest, 1.4f); W(LeadForm.Hint, 0.6f); break;
                case Role.Space: W(LeadForm.Hint, 1f); W(LeadForm.Augment, 0.6f); W(LeadForm.Rest, 0.3f); break;
                case Role.Creep: W(LeadForm.Rest, 0.8f); W(LeadForm.Invert, 0.8f); W(LeadForm.BassTune, 0.3f); break;
                case Role.Break: W(LeadForm.Augment, 1.6f); W(LeadForm.Hint, 0.6f); break;
                case Role.FinalLift: W(LeadForm.Fragment, 1f); W(LeadForm.Sequence, 1f); break;
                case Role.FinalDrive: W(LeadForm.Octaves, 1.4f); W(LeadForm.Augment, 0.9f); break;
                case Role.LastTen: W(LeadForm.Fragment, 0.8f); W(LeadForm.Rest, 0.6f); break;
                case Role.Sudden: W(LeadForm.Rest, 1f); W(LeadForm.Invert, 0.6f); W(LeadForm.Fragment, 0.5f); break;
                case Role.After: W(LeadForm.Augment, 1f); W(LeadForm.Hint, 0.8f); W(LeadForm.Rest, 0.5f); break;
            }
            for (int i = 0; i < _formWeight.Length; i++)
            {
                if (_formWeight[i] <= 0f) continue;
                if (i != (int)LeadForm.Rest) _formWeight[i] *= _style.lead / (1f + 0.45f * _formHeard[i]);
                if (i == (int)_lastForm) _formWeight[i] *= 0.12f; else if (i == (int)_formBefore) _formWeight[i] *= 0.5f;
            }
            // room for the ear: after two phrases with a tune one without gets likely; and the plain tune comes back before it is forgotten
            if (_formWeight[0] > 0f) _formWeight[0] *= _tunesInRow == 0 ? (_formBefore == LeadForm.Rest ? 0.4f : 2.2f) : _tunesInRow == 1 ? 1.6f : 3.2f;
            _formWeight[(int)LeadForm.Statement] *= 1f + 0.35f * _sinceTheme; _formWeight[(int)LeadForm.Octaves] *= 1f + 0.20f * _sinceTheme;
            LeadForm form = (LeadForm)_rng.Pick(_formWeight, (int)LeadForm.Count);
            if (form == LeadForm.BassTune && (p.parts & Part.Bass) == 0) form = LeadForm.Rest;
            PlanLead(p, form, e, ref _rng);
            OneVoice(p);
            _formBefore = _lastForm; _lastForm = form;
            _tunesInRow = form == LeadForm.Rest || form == LeadForm.Hint ? 0 : _tunesInRow + 1;
            _sinceTheme = form == LeadForm.Statement || form == LeadForm.Octaves ? 0 : _sinceTheme + 1;
            if (((p.parts | p.partsLate) & Part.Strings) != 0) PlanStrings(p, 0.62f, (p.parts & Part.Strings) != 0 ? 0.10f : 0.2f, e > 0.7f, ref _rng);
            if (((p.parts | p.partsLate) & Part.Brass) != 0 && form != LeadForm.Augment) PlanBrass(p, role == Role.Lift || role == Role.Turn || role == Role.FinalLift || _rng.Chance(0.5f), 0.74f, 0.52f, ref _rng);
        }

        private int _tunesInRow, _sinceTheme;
        private int _crashBar;

        private void ChooseFills(PhrasePlan p, Role role, PhrasePlan last, float e, int bar)
        {
            Groove g = p.half[1].groove;
            bool big = p.bars >= 8 && role != Role.Space && role != Role.Pulse && role != Role.Break;
            bool leads = role == Role.Lift || role == Role.Turn || role == Role.FinalLift || role == Role.Build || role == Role.Strip || role == Role.Open;
            if (e > 0.24f && role != Role.Space && role != Role.End && role != Role.After && role != Role.LastTen)
            {
                if (p.bars >= 8 && _rng.Chance(0.55f)) { p.fillMid = PickFill(p.half[0].groove, 0.2f, ref _rng); p.fillMidStep = 12 + (_rng.Chance(0.4f) ? 2 : 0); }
                float size = leads ? 1f : big ? 0.6f : 0.4f;
                if (leads || _rng.Chance(0.85f))
                {
                    p.fillEnd = PickFill(g, size, ref _rng);
                    p.fillEndStep = size > 0.9f && _rng.Chance(0.6f) ? 8 : size > 0.5f && _rng.Chance(0.35f) ? 10 : 12;
                    if (p.fillEnd == Fill.Stop) p.fillEndStep = _rng.Chance(0.6f) ? 12 : 8;
                    if (p.fillEnd == Fill.KickOut) p.fillEndStep = 8;
                    p.fillEndSize = 0.72f + 0.28f * size;
                }
            }
            if (role == Role.Break || role == Role.Creep) { p.fillEnd = _rng.Chance(0.5f) ? Fill.TomRun : Fill.Snare16; p.fillEndStep = 8; p.fillEndSize = 0.9f; p.riser = role == Role.Break; }
            if (role == Role.LastTen) { p.fillEnd = Fill.None; }
            bool arrives = role == Role.Full || role == Role.FinalLift || role == Role.FinalDrive || role == Role.Contrast || (role == Role.State && last != null && (Leaves(last.role) || last.role == Role.Build));
            if (e > 0.40f && role != Role.Strip && role != Role.Break && role != Role.Space && bar - _crashBar >= 4) { p.crash = (arrives ? 0.54f : 0.42f) + 0.34f * e; _crashBar = bar; }
            p.softStart = role == Role.Open || role == Role.Space || role == Role.Break || role == Role.Countdown;
            p.sweepFrom = role == Role.Strip || role == Role.Creep || role == Role.Build || role == Role.Break ? -0.14f : role == Role.Lift || role == Role.Turn ? -0.06f : 0f;
            p.sweepTo = role == Role.Strip || role == Role.Creep || role == Role.Build || role == Role.Lift || role == Role.Turn ? 0.06f : 0f;
        }

        // ---------------------------------------------------------------- a bar of the phrase

        private void PlanBar(BarPlan b, in ScoreState st)
        {
            if (_phrase == null || _cut || b.bar == _cutAt || b.bar >= _phrase.startBar + _phrase.bars) { _cut = false; StartPhrase(b.bar, st); b.padAgain = false; }
            PhrasePlan p = _phrase;
            b.phrase = p;
            b.inPhrase = Math.Max(0, b.bar - p.startBar);
            FillBar(b, st);
        }

        /// <summary>Everything about a bar that follows from its phrase and from how the player plays; may be asked again for the same bar.</summary>
        private void FillBar(BarPlan b, in ScoreState st)
        {
            PhrasePlan p = b.phrase;
            Role role = p.role;
            float at = b.inPhrase / (float)p.bars, to = (b.inPhrase + 1f) / p.bars;
            float e = Energy(role, st);
            b.energy = Clamp01(e + Lerp(RoleFrom[(int)role], RoleTo[(int)role], at));
            b.energyEnd = Clamp01(e + Lerp(RoleFrom[(int)role], RoleTo[(int)role], to));
            b.climb = _climb;
            b.dead = Playing && !st.alive;
            b.floor = !b.dead && role != Role.Space && role != Role.End && role != Role.After;
            b.quietPulse = role == Role.Space || (b.dead && _deadKind == 0);
            b.quietBass = b.dead && _deadKind == 4;
            b.tuneWithoutFloor = !b.dead;
            b.parts = p.parts | (b.inPhrase >= p.bars / 2 ? p.partsLate : Part.None);
            b.tuneInBass = ((p.tuneInBass >> b.inPhrase) & 1) != 0;
            Array.Clear(b.mute, 0, Lanes);
            Array.Clear(b.lift, 0, Lanes);
            // fills
            b.fill = Fill.None; b.fillStep = 16; b.fillSize = 0.7f;
            if (b.inPhrase == p.bars - 1) { b.fill = p.fillEnd; b.fillStep = p.fillEnd == Fill.None ? 16 : p.fillEndStep; b.fillSize = p.fillEndSize; }
            else if (p.bars >= 8 && b.inPhrase == 3) { b.fill = p.fillMid; b.fillStep = p.fillMid == Fill.None ? 16 : p.fillMidStep; b.fillSize = 0.62f; }
            if (b.bar == _fillBar) { b.fill = _fillKind; b.fillStep = _fillFrom; b.fillSize = 1f; }
            b.crash = b.inPhrase == 0 ? p.crash : 0f;
            b.wash = p.Half(b.inPhrase).riff.Wide && b.energy > 0.70f && (b.inPhrase == 4 || (b.inPhrase % 2 == 0 && b.inPhrase > 0 && b.energy > 0.86f));

            // how the player plays: pushing makes it dense, holding makes a dry pulse
            float push = Playing ? st.aggression - 0.5f : 0f, hold = Playing ? Clamp01(1f - st.aggression * 2.2f) * Clamp01(1f - _hot * 1.3f) : 0f;
            float tops = 0.10f * push + (st.sprinting ? 0.08f : 0f) - (st.aiming ? 0.10f : 0f);
            float weight = 0.14f * st.storm + 0.05f * st.dark;
            for (int l = (int)Lane.HatC; l <= (int)Lane.Shaker; l++) b.lift[l] = tops - 0.05f * st.storm;
            b.lift[(int)Lane.HatC] = tops + 0.04f;
            b.lift[(int)Lane.Ghost] = 0.24f * push;
            for (int l = (int)Lane.Perc1; l <= (int)Lane.MetalB; l++) b.lift[l] = 0.12f * push - 0.20f * hold;
            for (int l = (int)Lane.TomL; l <= (int)Lane.Big; l++) b.lift[l] += weight;
            if (st.indoors > 0.5f) { b.lift[(int)Lane.Ride] -= 0.10f; b.lift[(int)Lane.MetalB] += 0.06f; }
            if (hold > 0.6f) b.mute[(int)Lane.HatO] = b.mute[(int)Lane.Ride] = b.mute[(int)Lane.Shaker] = true;
            b.dry = hold;
            b.run = b.floor && Playing && st.sprinting;

            if (b.dead)
            {
                b.parts = Part.PadDark | Part.Tex1 | (p.parts & Part.PadWarm) | (_deadKind == 0 ? Part.OstA | Part.Sub : _deadKind == 4 ? Part.Bass : _deadKind == 1 ? Part.None : Part.Sub);
                b.fill = Fill.None; b.fillStep = 16; b.tuneInBass = false;
                b.energy = 0.30f + 0.06f * Math.Max(0, b.bar - _deadBar); b.energyEnd = b.energy + 0.06f;
            }

            // roles
            switch (role)
            {
                case Role.Strip:
                    if (p.strip == 0) { b.mute[(int)Lane.Perc1] = b.mute[(int)Lane.Perc2] = b.mute[(int)Lane.HatO] = b.mute[(int)Lane.Ride] = true; }
                    else if (p.strip == 1) { b.mute[(int)Lane.Kick] = b.mute[(int)Lane.Big] = true; if (b.inPhrase < 2) b.mute[(int)Lane.Snare] = b.mute[(int)Lane.Clap] = true; }
                    else if (p.strip == 2) { for (int l = (int)Lane.HatC; l <= (int)Lane.MetalB; l++) if (l != (int)Lane.Big && b.inPhrase < 3) b.mute[l] = true; }
                    else { b.mute[(int)Lane.Snare] = b.mute[(int)Lane.Clap] = b.mute[(int)Lane.HatC] = b.mute[(int)Lane.HatO] = true; b.lift[(int)Lane.TomL] += 0.3f; b.lift[(int)Lane.TomM] += 0.3f; b.lift[(int)Lane.TomH] += 0.3f; b.lift[(int)Lane.Perc1] += 0.2f; }
                    break;
                case Role.Break:
                    for (int l = 0; l < Lanes; l++) b.mute[l] = l != (int)Lane.HatC && l != (int)Lane.Perc1 && l != (int)Lane.Shaker && (l != (int)Lane.Kick || b.inPhrase < p.bars / 2);
                    b.parts &= b.inPhrase < p.bars / 2 ? ~(Part.Bass | Part.Riff) : ~Part.None;       // the muted guitar comes in under the clean one
                    break;
                case Role.Countdown:
                    b.mute[(int)Lane.Snare] = b.mute[(int)Lane.Clap] = b.mute[(int)Lane.HatO] = b.mute[(int)Lane.Ghost] = true;
                    break;
                case Role.Open:
                    if (b.inPhrase < 2 && _hot < 0.4f) { b.mute[(int)Lane.Snare] = b.mute[(int)Lane.Clap] = true; for (int l = (int)Lane.Perc1; l < Lanes; l++) b.mute[l] = true; }
                    break;
                case Role.Pulse: case Role.Creep:
                    b.mute[(int)Lane.HatO] = b.mute[(int)Lane.Ride] = b.mute[(int)Lane.Clap] = true;
                    break;
                case Role.LastTen:
                    b.lift[(int)Lane.TomL] += 0.2f; b.lift[(int)Lane.Big] += 0.2f;
                    break;
            }

            // colour and loudness of the layers follow the energy
            float x = b.energy, sweep = Lerp(p.sweepFrom, p.sweepTo, (at + to) * 0.5f), night = 0.05f * _dark + (Playing ? 0.08f * Clamp01(-_lean) - 0.03f * Clamp01(_lean) : 0f);
            b.drumGain = 0.80f + 0.20f * x;
            b.bassLift = 0.05f * push; b.bassGain = 0.80f + 0.16f * x; b.bassCut = 0.50f + 0.30f * x + sweep - night;
            b.ostLift = 0.04f * push; b.ostGain = 0.74f + 0.16f * x; b.ostCut = 0.62f + 0.26f * x + sweep - night;
            b.padGain = 0.94f - 0.22f * x + 0.16f * Stillness(role);       // drones step back when the guitars open up
             b.padCut = 0.56f + 0.24f * x + 0.5f * sweep - night;
            b.gtrGain = 0.72f + 0.30f * x; b.gtrCut = Clamp01(0.44f + 0.72f * x + 0.8f * sweep - night);
            // a firefight at arm's length keeps its place in the middle of the sound: the tune steps back a little there
            b.leadGain = (0.92f + 0.08f * x) * (1f - 0.16f * Clamp01((st.contact - 0.7f) * 3f)); b.leadCut = -night + 0.06f * (x - 0.6f);
            b.brassGain = 0.84f + 0.16f * x; b.stringsGain = 0.84f + 0.14f * x;
            if (b.dead) { b.padCut = 0.52f; b.padGain = 1.10f; b.ostCut = 0.56f; b.ostGain = 1.05f; b.bassCut = 0.42f + 0.04f * Math.Min(3, b.bar - _deadBar); b.bassGain = 1.05f; b.bassLift = 0f; }
            b.mix = MixOf(b, st);
        }

        private static float Stillness(Role role)
        {
            switch (role)
            {
                case Role.Space: case Role.Break: case Role.End: case Role.After: return 1f;
                case Role.Pulse: case Role.Creep: case Role.Countdown: return 0.6f;
                case Role.Open: case Role.Build: return 0.4f;
                default: return 0f;
            }
        }

        private ScoreMix MixOf(BarPlan b, in ScoreState st)
        {
            float x = b.energy, low = Playing && st.alive ? Clamp01((0.35f - st.health) / 0.35f) : 0f;
            ScoreMix m = ScoreMix.Unity;
            // few voices may speak up: quiet is a matter of how many play, not of a volume knob
            float still = Stillness(b.phrase.role);
            m.drums = 0.64f + 0.42f * x + 0.05f * st.storm + 0.12f * still;
            m.bass = 0.74f + 0.30f * x + 0.04f * st.storm + 0.14f * still;
            m.harmony = 0.84f + 0.16f * x + 0.34f * still;
            m.lead = 0.84f + 0.16f * x + 0.15f * still;
            m.fx = 0.90f + 0.10f * x + 0.20f * still;
            m.cutoff = Clamp01(0.86f + 0.16f * x - 0.05f * _dark - 0.10f * low - (st.aiming ? 0.02f : 0f) - 0.03f * st.indoors);
            m.sideChain = 0.10f + 0.06f * x;        // only room for the foot, nothing that pumps
            m.width = 0.88f + 0.20f * x + 0.10f * Clamp01(_lean) - 0.14f * st.indoors - (st.aiming ? 0.08f : 0f) - 0.12f * low;
            if (b.dead) { m.drums = 0.86f; m.bass = 0.90f; m.cutoff = 0.68f; m.width = 0.75f; m.harmony = 1f; }
            return m;
        }

        // ---------------------------------------------------------------- textures, heartbeat, risers

        private void WriteFx(BarPlan b)
        {
            PhrasePlan p = b.phrase;
            double bar = b.spb * b.beats;
            if (b.dead) WriteDead(b);
            if ((_mask & ScoreLayer.Fx) != 0)
            {
                if ((b.parts & Part.Tex1) != 0 && (b.inPhrase & 3) == 0) Add(ScoreLayer.Fx, Ins.Texture1, At(b, 0), bar * Math.Min(4, p.bars - b.inPhrase) + 0.3, 60f, 0.62f + 0.10f * _state.storm, 0f, 0.86f, 0f, 1.2f, 1.2f);
                if ((b.parts & Part.Tex2) != 0 && (b.inPhrase & 3) == 0) Add(ScoreLayer.Fx, Ins.Texture2, At(b, 0), bar * Math.Min(4, p.bars - b.inPhrase) + 0.3, 60f, 0.56f + 0.16f * _state.storm, 0f, 0.86f, 0f, 1.5f, 1.2f);
                if (p.riser && _riserSeconds > 0.5f && b.inPhrase == p.bars - 2)
                {
                    // the sweep ends on the bar line where the new key begins
                    double want = bar * 2.0;
                    float midi = 60f + 12f * (float)Math.Log(_riserSeconds / want, 2.0);
                    midi = Math.Max(53f, Math.Min(67f, midi));
                    double real = _riserSeconds * Math.Pow(2.0, (60.0 - midi) / 12.0);
                    double at = b.End + bar - real;
                    if (at >= b.start - 0.5) Add(ScoreLayer.Fx, Ins.Riser, Math.Max(b.start, at), real, midi, 0.62f, 0f, 0.92f);
                }
                if (b.crash > 0f && (p.role == Role.FinalLift || p.role == Role.FinalDrive || (p.number > 0 && p.softStart == false && Leaves(_phrases[(p.number - 1) & (Ring - 1)].role))))
                    Add(ScoreLayer.Fx, Ins.Impact, At(b, 0), 2.5, 60f, 0.66f);
                // the pick runs down the low string into the next part
                if (b.inPhrase == p.bars - 1 && b.EnergyAt(8) > 0.52f && (p.role == Role.Lift || p.role == Role.Turn || p.role == Role.FinalLift || p.role == Role.Break))
                    Add(ScoreLayer.Fx, Ins.Scrape, At(b, 8), bar * 0.5, 60f, 0.58f, (p.number & 1) == 0 ? -0.5f : 0.5f, 0.9f);
            }
            if ((_mask & ScoreLayer.Heart) != 0 && _state.alive && Playing && _state.health < 0.36f)
            {
                float low = Clamp01((0.36f - _state.health) / 0.36f);
                for (int s = 0; s < 16; s += low > 0.55f ? 4 : 8) Add(ScoreLayer.Heart, Ins.Heartbeat, At(b, s), 0.6, 60f, 0.55f + 0.35f * low);
            }
        }
    }
}
