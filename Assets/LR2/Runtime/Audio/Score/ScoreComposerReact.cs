using System;
using System.Collections.Generic;

namespace LR2.Score
{
    // Answers within one beat. Two ways: an accent the band itself would play (on the grid, in the chord of the moment), or the plan is taken back from the
    // next eighth on and written new with what is true now (StopGroup, StopFrom, ReleaseGroup). Never a tune as a reward, never a joke.
    public sealed partial class ScoreComposer
    {
        private const double Early = 0.02;      // human timing may lie a little before the grid
        private const short Accent = 1024;      // answers to an event: a plan that is taken back a moment later leaves them alone
        private const short Held = ScoreLayer.Bass | ScoreLayer.Ostinato | ScoreLayer.Harmony | ScoreLayer.Lead | ScoreLayer.Fx;

        private readonly double[] _lastTime = new double[(int)ScoreEventKind.PhaseChanged + 1];
        private int _deaths, _killAccent, _lastCut, _fillBar, _fillFrom;
        private Fill _fillKind;
        private bool _deadNow, _wasSprint, _wasAim;
        private int _deadKind, _deadKindBefore, _deadBar;
        private double _lastRenew, _lastGrind;

        private void ResetReact()
        {
            for (int i = 0; i < _lastTime.Length; i++) _lastTime[i] = -99.0;
            _deaths = 0; _killAccent = 0; _lastCut = -99; _fillBar = -99; _fillFrom = 16; _fillKind = Fill.None;
            _deadNow = false; _deadKind = _deadKindBefore = -1; _deadBar = 0; _wasSprint = _wasAim = false; _lastRenew = _lastGrind = -99.0;
        }

        /// <summary>True when enough time went by since the last answer to this kind.</summary>
        private bool Ready(ScoreEventKind kind, double now, double pause)
        {
            if (now - _lastTime[(int)kind] < pause && now >= _lastTime[(int)kind]) return false;
            _lastTime[(int)kind] = now;
            return true;
        }

        private BarPlan BarAt(double time)
        {
            BarPlan first = null;
            for (int i = 0; i < Ring; i++)
            {
                BarPlan b = _bars[i];
                if (b.bar < 0 || b.phrase == null) continue;
                if (time >= b.start - 0.001 && time < b.End - 0.001) return b;
                if (b.start > time && (first == null || b.start < first.start)) first = b;
            }
            return first;
        }

        /// <summary>The next point of a grid of so many 16ths; 16 is the bar line.</summary>
        private double NextGrid(BarPlan b, double now, int steps, out int step)
        {
            step = (int)Math.Ceiling((now + 0.004 - b.start) / (b.spb * 0.25) / steps) * steps;
            if (step < 0) step = 0;
            if (step > 16) step = 16;
            return At(b, step);
        }

        public void React(in ScoreEvent what, in ScoreClock clock, in ScoreState state, List<NoteEvent> notes, ref ScoreMix mix)
        {
            StopGroup = 0; ReleaseGroup = 0; StopFrom = 0d;
            ScoreState st = state;
            if (what.kind == ScoreEventKind.Death) { _deadNow = true; _disagree = 0f; }
            if (what.kind == ScoreEventKind.Respawn) { _deadNow = false; _disagree = 0f; }
            double now = what.time;
            Follow(ref st, now);
            BarPlan cur = BarAt(now);
            if (cur == null) return;
            _altNow = cur.phrase.alt;
            BarPlan next = _bars[(cur.bar + 1) & (Ring - 1)];
            float size = Clamp01(what.size), e = cur.energy;

            switch (what.kind)
            {
                case ScoreEventKind.None: Tick(cur, st, now, notes); break;

                case ScoreEventKind.Kill:
                case ScoreEventKind.Headshot:
                    _boost = Math.Min(0.22f, _boost + 0.06f);
                    if (Ready(ScoreEventKind.Kill, now, 0.35)) KillAccent(cur, now, what.kind == ScoreEventKind.Headshot, notes);
                    Lift(cur, st, now, notes);
                    break;

                case ScoreEventKind.MultiKill:
                    _boost = Math.Min(0.28f, _boost + 0.11f);
                    if (cur.floor && !_final && cur.bar - _lastCut >= 4 && cur.inPhrase >= 1) { _wanted = Role.Full; _wantedSet = true; CutNext(cur, st, now, true, notes); }
                    else Lift(cur, st, now, notes);
                    break;

                case ScoreEventKind.Death: Die(cur, st, now, notes); break;
                case ScoreEventKind.Respawn: Return(cur, st, now, notes); break;

                case ScoreEventKind.HitTaken:
                    if (Ready(what.kind, now, 0.30)) HitTaken(cur, now, size, notes);
                    mix = cur.mix; mix.cutoff = Math.Min(mix.cutoff, 0.80f - 0.14f * size); mix.width *= 0.80f; mix.hold = 0.22f + 0.25f * size;
                    Lift(cur, st, now, notes);
                    break;

                case ScoreEventKind.HitDealt:
                    if (cur.floor && Ready(what.kind, now, 0.22)) Say(cur, now, 1, notes, (_killAccent & 1) == 0 ? Ins.Perc1 : Ins.MetalB, 0.34f + 0.22f * size, Accent, 0.3f);
                    Lift(cur, st, now, notes);
                    break;

                case ScoreEventKind.NearMiss:
                    if (cur.floor && Ready(what.kind, now, 1.1)) Ruffle(cur, now, size, notes);
                    Lift(cur, st, now, notes);
                    break;

                case ScoreEventKind.Explosion: Blast(cur, st, now, size, notes, ref mix); break;

                case ScoreEventKind.WallCollapse:
                    if (cur.floor && size > 0.15f && Ready(what.kind, now, 2.5)) Rubble(cur, now, size, notes);
                    break;

                case ScoreEventKind.GrenadeThrown:
                    if (cur.floor && e > 0.22f && Ready(what.kind, now, 4.0)) Fuse(cur, next, now, notes);
                    break;

                case ScoreEventKind.LastRound:
                    if (cur.floor && Ready(what.kind, now, 4.0)) { Gap(cur, st, now, (short)(ScoreLayer.Tops), 4, notes); Say(cur, now, 2, notes, Ins.MetalB, 0.40f, Accent, -0.2f); }
                    break;

                case ScoreEventKind.Reload:
                    if (cur.floor && e > 0.40f && cur.fill == Fill.None && Ready(what.kind, now, 9.0)) Gap(cur, st, now, (short)(ScoreLayer.Kick | ScoreLayer.Bass), 4, notes);
                    break;

                case ScoreEventKind.LeadTaken:
                case ScoreEventKind.LeadLost:
                case ScoreEventKind.Objective:
                    if (what.kind == ScoreEventKind.LeadTaken) _boost = Math.Min(0.24f, _boost + 0.05f);
                    if (cur.floor && Ready(what.kind, now, 6.0))
                    {
                        if (!_final && cur.bar - _lastCut >= 4 && cur.inPhrase >= 1 && !Leaves(cur.phrase.role))
                        {
                            _wanted = what.kind == ScoreEventKind.LeadLost ? Role.Contrast : e > 0.5f ? Role.Full : Step(true); _wantedSet = true;
                            CutNext(cur, st, now, false, notes);
                        }
                        Swell(cur, now, what.kind == ScoreEventKind.LeadLost, notes);
                    }
                    break;

                case ScoreEventKind.LastThirtySeconds:
                    if (!_final) { _final = true; if (cur.floor) CutNext(cur, st, now, true, notes, true); else _cut = true; }
                    break;
                case ScoreEventKind.LastTenSeconds:
                    if (!_lastTen) { _final = true; _lastTen = true; if (_formPart != FormPart.Final) _formPart = FormPart.Final; if (cur.floor) CutNext(cur, st, now, true, notes, true); else _cut = true; }
                    break;

                case ScoreEventKind.PhaseChanged: NewPhase(cur, st, now, notes); break;
                case ScoreEventKind.PlayerCustom: Lift(cur, st, now, notes); break;
            }
        }

        // ---------------------------------------------------------------- the plan taken back

        /// <summary>Drops what is planned from a moment on and writes it new: the rest of this bar and every later bar that is planned. With cut the next bar begins a new phrase.</summary>
        private void Renew(BarPlan cur, in ScoreState st, double from, short mask, bool cut, List<NoteEvent> notes)
        {
            bool planned = _lastBar > cur.bar;
            short again = (short)(mask & (ScoreLayer.Bass | ScoreLayer.Ostinato));
            if (cut) _lastCut = cur.bar + 1;
            if (cut && planned) { mask = ScoreLayer.All; again = Held; cur.padAgain = true; }
            if (cut && !planned) _cut = true;
            StopGroup = mask; StopFrom = from - Early; ReleaseGroup = again;
            FillBar(cur, st);
            cur.limit = cut || (planned && _bars[(cur.bar + 1) & (Ring - 1)].phrase != cur.phrase) ? cur.End : double.MaxValue;
            Write(cur, mask, notes, from - Early, again);
            for (int i = cur.bar + 1; i <= _lastBar; i++)
            {
                BarPlan n = _bars[i & (Ring - 1)];
                if (n.bar != i) continue;
                bool begins = i == _cutAt;
                if ((cut && i == cur.bar + 1) || begins) { _cut = false; StartPhrase(i, st); n.padAgain = false; }
                if (cut || begins) { n.phrase = _phrase; n.inPhrase = i - _phrase.startBar; n.limit = double.MaxValue; }
                FillBar(n, st);
                Write(n, mask, notes, from - Early, 0);
            }
            _lastRenew = from;
        }

        /// <summary>A new phrase at the next bar line, with a fill over what is left of this bar.</summary>
        private void CutNext(BarPlan cur, in ScoreState st, double now, bool fill, List<NoteEvent> notes, bool urgent = false)
        {
            double from = NextGrid(cur, now, 2, out int step);
            _fillBar = -99;
            if (!urgent && cur.floor && (cur.inPhrase & 1) == 0 && cur.inPhrase + 2 < cur.phrase.bars)
            {
                // a phrase that is cut keeps an even number of bars: one bar more, with more in it at once, and the fill at its end
                _cutAt = cur.bar + 2; _lastCut = _cutAt;
                if (fill)
                {
                    _fillBar = cur.bar + 1; _fillFrom = _rng.Chance(0.5f) ? 8 : 12;
                    _fillKind = PickFill(cur.phrase.Half(cur.inPhrase).groove, 0.9f, ref _rng);
                    if (_fillKind == Fill.KickOut || _fillKind == Fill.None) _fillKind = Fill.Snare16;
                }
                Renew(cur, st, from, ScoreLayer.Floor, false, notes);
                return;
            }
            if (fill && step <= 13 && cur.floor)
            {
                _fillBar = cur.bar; _fillFrom = Math.Max(step, step <= 8 ? 8 : 12);
                _fillKind = PickFill(cur.phrase.Half(cur.inPhrase).groove, 0.9f, ref _rng);
                if (_fillKind == Fill.KickOut || _fillKind == Fill.None) _fillKind = Fill.Snare16;
            }
            Renew(cur, st, from, ScoreLayer.Floor | ScoreLayer.Lead, true, notes);
        }

        /// <summary>The fight got hotter than the bar was planned for: more of the same figures from the next eighth on, and out of a quiet part a new phrase.</summary>
        private void Lift(BarPlan cur, in ScoreState st, double now, List<NoteEvent> notes)
        {
            if (cur.dead || !Playing || now - _lastRenew < cur.spb * 0.9) return;
            Role role = cur.phrase.role;
            float at = (cur.inPhrase + 0.5f) / cur.phrase.bars;
            float want = Clamp01(Energy(role, st) + Lerp(RoleFrom[(int)role], RoleTo[(int)role], at));
            float have = cur.EnergyAt((float)((now - cur.start) / (cur.spb * 0.25)));
            if (want < have + 0.09f) return;
            bool quiet = role == Role.Pulse || role == Role.Space || role == Role.Creep || role == Role.Break || (role == Role.Open && cur.inPhrase >= 1) || (role == Role.Strip && want > 0.7f);
            if (quiet && _hot > 0.50f && cur.bar - _lastCut >= 2)
            {
                if (role != Role.Break && role != Role.Open) { _wanted = _hot > 0.72f ? Role.Full : Step(true); _wantedSet = true; }
                CutNext(cur, st, now, true, notes);
                return;
            }
            double from = NextGrid(cur, now, 2, out _);
            Renew(cur, st, from, ScoreLayer.Floor, false, notes);
        }

        /// <summary>Once per beat: sprint, aim and the drift of the fight without an event of their own.</summary>
        private void Tick(BarPlan cur, in ScoreState st, double now, List<NoteEvent> notes)
        {
            if (!Playing || cur.dead) return;
            Lift(cur, st, now, notes);
            if (StopGroup != 0) { _wasSprint = st.sprinting; _wasAim = st.aiming; return; }
            if ((st.sprinting != _wasSprint || st.aiming != _wasAim) && cur.floor && now - _lastRenew > cur.spb * 1.8)
            {
                double from = NextGrid(cur, now, 2, out int step);
                if (step < 14) Renew(cur, st, from, ScoreLayer.Tops, false, notes);
                _wasSprint = st.sprinting; _wasAim = st.aiming;
            }
        }

        /// <summary>Some layers hold their breath for a few 16ths from the next eighth on.</summary>
        private void Gap(BarPlan cur, in ScoreState st, double now, short mask, int steps, List<NoteEvent> notes)
        {
            double from = NextGrid(cur, now, 2, out int step);
            StopGroup = mask; StopFrom = from - Early; ReleaseGroup = (short)(mask & ScoreLayer.Bass);
            double back = from + steps * StepSeconds(cur) - Early;
            for (int i = cur.bar; i <= _lastBar; i++)
            {
                BarPlan n = _bars[i & (Ring - 1)];
                if (n.bar == i) Write(n, mask, notes, back, 0);
            }
        }

        // ---------------------------------------------------------------- accents

        private void Open(List<NoteEvent> notes) { _out = notes; _mask = ScoreLayer.All | Accent; _from = double.MinValue; _again = 0; _alt = _altNow; }
        private void Close() { _out = null; _mask = 0; }

        private void Say(BarPlan cur, double now, int grid, List<NoteEvent> notes, Ins ins, float vel, short layer, float pan)
        {
            Open(notes);
            Add(layer, ins, NextGrid(cur, now, grid, out _), 0.3, 60f, vel, pan);
            Close();
        }

        /// <summary>One weighty hit of the band on the next eighth, a different pair of drums and chord every time.</summary>
        private void KillAccent(BarPlan cur, double now, bool head, List<NoteEvent> notes)
        {
            double at = NextGrid(cur, now, 2, out int step);
            float e = cur.energy, v = 0.66f + 0.26f * e;
            PhrasePlan p = cur.phrase;
            Chord c = p.At(cur.inPhrase, Math.Min(15, step));
            int chord = GuitarRoot(p.tonic, c);
            int root = Fold(p.tonic + c.bass, _style.rootLow, _style.rootLow + 11);
            Open(notes);
            switch (_killAccent++ % 5)
            {
                case 0:
                    Add(Accent, Ins.Snare2, at, 0.3, 60f, v); Add(Accent, Ins.BigDrum, at, 0.6, 60f, v * 0.9f);
                    break;
                case 1:
                    Add(Accent, Ins.Snare2, at, 0.3, 60f, v * 0.8f, 0.05f); Hit(cur, at, 2.4f, chord, v);
                    break;
                case 2:
                    Add(Accent, Ins.TomL, at, 0.5, 60f, v, 0.2f); Add(Accent, Ins.TomM, at - 0.022, 0.4, 60f, v * 0.6f, -0.15f); Add(Accent, Ins.MetalA, at, 0.6, 60f, v * 0.6f, -0.3f);
                    break;
                case 3:
                    Add(Accent, Ins.BassGrit, at, 3 * StepSeconds(cur), root + 12, v * 0.9f, 0f, 0.82f); Add(Accent, Ins.Snare2, at, 0.3, 60f, v * 0.8f);
                    break;
                default:
                    Add(Accent, Ins.BigDrum, at, 0.6, 60f, v); Hit(cur, at, 5f, chord, v * 0.95f);
                    break;
            }
            if (head) { Add(Accent, Ins.MetalB, at, 0.2, 60f, 0.62f, 0.25f); Add(Accent, Ins.Snare2, at - 0.028, 0.1, 60f, 0.42f, -0.1f); }
            if (e > 0.45f && step % 4 != 0) Add(Accent, Ins.HatO, at, 0.3, 60f, 0.5f, 0.18f);
            Close();
        }

        /// <summary>A power chord of both guitars.</summary>
        private void Hit(BarPlan cur, double at, float steps, int midi, float v)
        {
            Add(Accent, Ins.GtrChord, at, steps * StepSeconds(cur), midi, v * 0.86f, -0.7f, 0.94f);
            Add(Accent, Ins.GtrChord, at + 0.004, steps * StepSeconds(cur), midi, v * 0.86f, 0.7f, 0.94f);
        }

        private void HitTaken(BarPlan cur, double now, float size, List<NoteEvent> notes)
        {
            double at = NextGrid(cur, now, 1, out int step);
            PhrasePlan p = cur.phrase;
            Chord c = p.At(cur.inPhrase, Math.Min(15, step));
            Open(notes);
            Add(Accent, Ins.BigDrum, at, 0.6, 60f, 0.46f + 0.34f * size);
            Add(Accent, Ins.TomL, at + 0.012, 0.5, 60f, 0.36f + 0.30f * size, 0.2f);
            if (size > 0.45f && (now - _lastGrind > 2.5 || now < _lastGrind))
            {
                // a low semitone, gone after an eighth; only at the first hit of a burst
                _lastGrind = now;
                int root = GuitarRoot(p.tonic, c);
                Add(Accent, Ins.GtrNote, at, 1.9 * StepSeconds(cur), root, 0.62f + 0.20f * size, -0.7f, 0.80f, 0f, 0f, 0.06f);
                Add(Accent, Ins.GtrNote, at + 0.003, 1.9 * StepSeconds(cur), root + 1, 0.58f + 0.20f * size, 0.7f, 0.80f, 0f, 0f, 0.06f);
            }
            Close();
        }

        private void Ruffle(BarPlan cur, double now, float size, List<NoteEvent> notes)
        {
            // something flies past: the hand scratches over dead strings, twice or three times, from one side to the other
            double at = NextGrid(cur, now, 1, out int step);
            PhrasePlan p = cur.phrase;
            int root = GuitarRoot(p.tonic, p.At(cur.inPhrase, Math.Min(15, step))) + 12, n = size > 0.6f ? 3 : 2;
            float side = (_killAccent + (int)(now * 7.0)) % 2 == 0 ? -0.6f : 0.6f;
            Open(notes);
            for (int k = 0; k < n; k++) Add(Accent, Ins.GtrMute, at + k * StepSeconds(cur), 0.045, root, (0.34f + 0.22f * size) * (1f - 0.12f * k), side * (1f - k), 0.84f);
            Close();
        }

        private void Blast(BarPlan cur, in ScoreState st, double now, float size, List<NoteEvent> notes, ref ScoreMix mix)
        {
            bool near = size >= 0.45f;
            if (!Ready(ScoreEventKind.Explosion, now, near ? 0.9 : 0.5)) return;
            if (near && cur.floor)
            {
                // the ears close for a beat: no cymbals, no small percussion, no tune, everything dull, then back on the beat
                double beat = NextGrid(cur, now, 4, out _) + cur.spb;
                short mask = ScoreLayer.Tops | ScoreLayer.Perc | ScoreLayer.Lead;
                StopGroup = mask; StopFrom = now; ReleaseGroup = ScoreLayer.Tops | ScoreLayer.Lead;
                for (int i = cur.bar; i <= _lastBar; i++) { BarPlan n = _bars[i & (Ring - 1)]; if (n.bar == i) Write(n, mask, notes, beat - Early, 0); }
                mix = cur.mix; mix.cutoff = 0.62f - 0.10f * size; mix.width *= 0.7f; mix.hold = (float)(beat - now);
            }
            double at = NextGrid(cur, now, 1, out int step);
            int low = Fold(cur.phrase.tonic + cur.phrase.At(cur.inPhrase, Math.Min(15, step)).bass, _style.rootLow - 2, _style.rootLow + 9);
            Open(notes);
            Add(Accent, Ins.TomL, at, 0.6, 60f, 0.30f + 0.45f * size, 0.1f);
            if (near)
            {
                Add(Accent, Ins.BigDrum, at, 0.8, 60f, 0.50f + 0.40f * size);
                Add(Accent, Ins.Sub, at, cur.spb * 2.0, low + 5, 0.55f + 0.2f * size, 0f, 1f, low, 0f, 0.4f);
            }
            Close();
        }

        private void Rubble(BarPlan cur, double now, float size, List<NoteEvent> notes)
        {
            double at = NextGrid(cur, now, 1, out _);
            ScoreRandom r = ScoreRandom.For(_seed, cur.bar, 500);
            int n = 4 + (int)(4f * size);
            Open(notes);
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)n;
                at += StepSeconds(cur) * (r.Chance(0.4f) ? 0.5 : r.Chance(0.6f) ? 1.0 : 1.5);
                Add(Accent, t < 0.4f ? Ins.TomM : r.Chance(0.3f) ? Ins.MetalA : Ins.TomL, at + 0.01 * r.Bell(), 0.4, 60f, (0.30f + 0.36f * size) * (1f - 0.55f * t) * r.Range(0.8f, 1.1f), r.Range(-0.5f, 0.5f));
            }
            Close();
        }

        /// <summary>A grenade is in the air: a very soft roll that grows for two beats.</summary>
        private void Fuse(BarPlan cur, BarPlan next, double now, List<NoteEvent> notes)
        {
            double at = NextGrid(cur, now, 2, out _), step = StepSeconds(cur);
            Open(notes);
            for (int k = 0; k < 8; k++) Add(Accent, Ins.Snare2, at + k * step, 0.12, 60f, 0.10f + 0.040f * k, 0.1f);
            Close();
        }

        /// <summary>The lead changes hands: feedback that opens upwards, or a low chord that swells and shuts.</summary>
        private void Swell(BarPlan cur, double now, bool lost, List<NoteEvent> notes)
        {
            double at = NextGrid(cur, now, 2, out int step), end = cur.End;
            if (end - at < cur.spb * 0.9) end += cur.spb * 4.0;
            PhrasePlan p = cur.phrase;
            Chord c = p.At(cur.inPhrase, Math.Min(15, step));
            double len = end - at;
            Open(notes);
            if (lost)
            {
                int root = GuitarRoot(p.tonic, c);
                Add(Accent, Ins.GtrChord, at, len, root, 0.60f, -0.5f, 0.76f, 0f, (float)(len * 0.7), 0.2f);
                Add(Accent, Ins.GtrChord, at, len, root, 0.60f, 0.5f, 0.76f, 0f, (float)(len * 0.7), 0.2f);
            }
            else
            {
                int a = p.tonic + NearestTone(c, 67 - p.tonic, 1), b = p.tonic + NearestTone(c, a + 5 - p.tonic, 1);
                Add(Accent, Ins.Strings, at, len, a, 0.60f, -0.25f, 0.9f, 0f, (float)(len * 0.7), 0.35f);
                Add(Accent, Ins.Strings, at, len, b, 0.56f, 0.25f, 0.9f, 0f, (float)(len * 0.7), 0.35f);
            }
            Close();
        }

        // ---------------------------------------------------------------- death and return

        private void Die(BarPlan cur, in ScoreState st, double now, List<NoteEvent> notes)
        {
            _deaths++;
            _boost = 0f; _climb = 0;
            int kind = _rng.Int(5);
            while (kind == _deadKind || kind == _deadKindBefore) kind = (kind + 1) % 5;
            _deadKindBefore = _deadKind; _deadKind = kind; _deadBar = cur.bar;
            if (!Playing) return;
            // the floor goes at once; the chord stays, darker
            cur.padAgain = true;
            short mask = ScoreLayer.All | Accent;
            StopGroup = mask; StopFrom = now; ReleaseGroup = Held | Accent;
            for (int i = cur.bar; i <= _lastBar; i++)
            {
                BarPlan n = _bars[i & (Ring - 1)];
                if (n.bar != i) continue;
                FillBar(n, st);
                Write(n, ScoreLayer.All, notes, i == cur.bar ? now + 0.01 : double.MinValue, i == cur.bar ? ScoreLayer.Harmony : (short)0);
            }
            PhrasePlan p = cur.phrase;
            double at = now + 0.01;
            int low = Fold(p.tonic + p.At(cur.inPhrase, 0).bass, _style.rootLow, _style.rootLow + 11);
            Open(notes);
            Add(ScoreLayer.Fx, Ins.BigDrum, at, 1.0, 60f, 0.80f);
            Add(ScoreLayer.Fx, Ins.Sub, at, cur.spb * 3.0, low + 7, 0.72f, 0f, 1f, low - 2, 0f, 0.5f);
            if (_deaths % 3 == 1 && _downSeconds > 0.3f) Add(ScoreLayer.Fx, Ins.Downlift, at, _downSeconds, 60f, 0.46f, 0f, 0.85f);
            Close();
            _lastRenew = now;
        }

        /// <summary>What still sounds while the player is dead: another picture every time.</summary>
        private void WriteDead(BarPlan b)
        {
            if ((_mask & ScoreLayer.Fx) == 0) return;
            PhrasePlan p = b.phrase;
            int age = Math.Max(0, b.bar - _deadBar);
            float grow = Math.Min(0.16f, 0.06f * age);
            switch (_deadKind)
            {
                case 0:     // the ostinato goes on alone (WriteOstinato), a hat keeps the time from the second bar on
                    if (age > 0) for (int s = 2; s < 16; s += 4) Add(ScoreLayer.Fx, Ins.HatC, At(b, s), 0.06, 60f, 0.34f + grow, 0.2f);
                    Behind(b, 0, 0.52f + grow);
                    break;
                case 1:     // the beat from behind a wall over one held note
                    for (int s = 0; s < 16; s += 4) Behind(b, s, (s % 8 == 0 ? 0.66f : 0.56f) + grow);
                    Add(ScoreLayer.Fx, Ins.BassSus, At(b, 0), 15.5 * StepSeconds(b), Fold(p.tonic + p.At(b.inPhrase, 0).bass, _style.rootLow, _style.rootLow + 11), 0.56f + grow, 0f, 0.46f + 0.05f * age, 0f, 0.1f, 0.3f);
                    break;
                case 3:     // time goes on
                    for (int s = 0; s < 16; s += age > 0 ? 2 : 4) Add(ScoreLayer.Fx, Ins.HatC, At(b, s), 0.06, 60f, (s % 8 == 0 ? 0.46f : s % 4 == 0 ? 0.38f : 0.28f) + grow, 0.2f);
                    Behind(b, 0, 0.60f + grow); Behind(b, 10, 0.48f + grow);
                    Add(ScoreLayer.Fx, Ins.TomL, At(b, 14), 0.4, 60f, 0.42f + grow, 0.2f, 0.62f);
                    break;
                case 2:     // the head of the tune, far away
                {
                    int tonic = Fold(p.tonic, 60 + _style.leadShift, 71 + _style.leadShift);
                    Behind(b, 0, 0.58f + grow); if (age > 0) Behind(b, 8, 0.50f + grow);
                    if ((age & 1) == 0)
                        for (int i = 0; i < Math.Min(3, _motif.count); i++)
                        {
                            float at = 2f + _motif.pos[i] - _motif.pos[0];
                            if (at > 14f) break;
                            Chord c = p.At(b.inPhrase, Math.Min(15, (int)at));
                            int s = ScaleStep(p.mode, _motif.deg[i], c);
                            if (Rubs(c, s)) s = NearestTone(c, s, -1);
                            Add(ScoreLayer.Fx, Ins.Strings, At(b, at), Math.Max(4f, _motif.len[i]) * StepSeconds(b), tonic + s, 0.56f, 0.2f, 0.76f, 0f, 0.15f, 0.6f);
                        }
                    break;
                }
                default:    // the bass goes on alone, dark (WriteBass), a piece of metal in the room
                    if (age == 0) Add(ScoreLayer.Fx, Ins.MetalB, At(b, 6), 0.5, 60f, 0.30f, -0.4f);
                    else for (int s = 4; s < 16; s += 8) Add(ScoreLayer.Fx, Ins.HatC, At(b, s), 0.06, 60f, 0.30f + grow, 0.2f);
                    break;
            }
        }

        /// <summary>A kick that is heard through a wall.</summary>
        private void Behind(BarPlan b, int step, float vel) => Add(ScoreLayer.Fx, Ins.Kick, At(b, step), 0.3, 60f, vel, 0f, 0.46f);

        private void Return(BarPlan cur, in ScoreState st, double now, List<NoteEvent> notes)
        {
            _boost = Math.Min(0.22f, _boost + 0.10f);
            _back = true;
            if (!Playing) return;
            double from = NextGrid(cur, now, 2, out int step);
            // the drums run into the next bar line and stand there stronger than before
            _fillBar = -99;
            if (step <= 14)
            {
                _fillBar = cur.bar; _fillFrom = step <= 8 && _rng.Chance(0.6f) ? 8 : step <= 12 ? 12 : 14;
                _fillKind = _rng.Chance(0.4f) ? Fill.TomRun : _rng.Chance(0.4f) ? Fill.Snare16 : _rng.Chance(0.5f) ? Fill.BigPickup : Fill.Flam;
                if (_fillKind == _lastFills[0]) _fillKind = _fillKind == Fill.TomRun ? Fill.Snare16 : Fill.TomRun;
            }
            if (!_final && st.phase == ScorePhase.Play && !Leaves(cur.phrase.role) && _formPart == FormPart.Driving) { _wanted = _hot > 0.66f ? Role.Full : Step(true); _wantedSet = true; }
            Renew(cur, st, from, ScoreLayer.All, true, notes);
            ReleaseGroup = Held;
        }

        // ---------------------------------------------------------------- start and end

        private void NewPhase(BarPlan cur, in ScoreState st, double now, List<NoteEvent> notes)
        {
            if (_plannedPhase == st.phase) return;      // the phrase that sounds was already written for it
            switch (st.phase)
            {
                case ScorePhase.Won: case ScorePhase.Lost: case ScorePhase.Draw:
                    if (!_over) Finish(cur, st, now, notes);
                    break;
                case ScorePhase.Silent:
                    StopGroup = ScoreLayer.All | Accent; StopFrom = now; ReleaseGroup = ScoreLayer.All | Accent;
                    break;
                case ScorePhase.SuddenDeath:
                case ScorePhase.Play:
                    CutNext(cur, st, now, true, notes, true);
                    break;
                default:
                    _cut = true;
                    break;
            }
        }

        /// <summary>The match is over: everything stops on the next beat, one last chord tells how it went.</summary>
        private void Finish(BarPlan cur, in ScoreState st, double now, List<NoteEvent> notes)
        {
            _over = true;
            _stage = cur.phrase.stage;      // a turn to another key that was under way is called off
            double at = NextGrid(cur, now, 4, out int step);
            if (at - now > cur.spb * 0.75) at = NextGrid(cur, now, 2, out step);
            StopGroup = ScoreLayer.All | Accent; StopFrom = at - Early; ReleaseGroup = ScoreLayer.All | Accent;
            int tonic = cur.phrase.tonic;
            ScoreScale mode = cur.phrase.mode;
            bool won = st.phase == ScorePhase.Won, lost = st.phase == ScorePhase.Lost;
            // won: home, open fifths; lost: the flat sixth; draw: a fourth that is not resolved
            int bassSemis = won ? 0 : lost ? 8 : 0;
            int[] tones = won ? WonTones : lost ? LostTones : DrawTones;
            int bass = Fold(tonic + bassSemis, _style.rootLow, _style.rootLow + 11), mid = Fold(tonic, 48, 59);
            double ring = cur.spb * (won ? 7.0 : 8.0);
            Open(notes);
            Add(ScoreLayer.Kick, Ins.Kick2, at, 0.5, 60f, 0.95f);
            Add(ScoreLayer.Perc, Ins.BigDrum, at, 1.5, 60f, 0.95f);
            Add(ScoreLayer.Fx, Ins.Impact, at, 3.0, 60f, lost ? 0.62f : 0.74f);
            if (!lost) Add(ScoreLayer.Perc, Ins.Crash, at, 3.0, 60f, 0.72f, 0.1f);
            Add(ScoreLayer.Bass, Ins.BassGrit, at, ring * 0.6, bass, 0.80f, 0f, 0.74f, 0f, 0f, 0.8f);
            Add(ScoreLayer.Bass, Ins.Sub, at, ring, bass, 0.66f, 0f, 1f, 0f, 0f, 1.2f);
            for (int k = 0; k < tones.Length; k++)
            {
                int m = mid + tones[k];
                Add(ScoreLayer.Harmony, Ins.PadDark, at, ring, m, 0.62f, (k - 1.5f) * 0.2f, 0.74f, 0f, 0.01f, 1.6f);
                Add(ScoreLayer.Harmony, Ins.Strings, at, ring, m + 12, 0.58f, (1.5f - k) * 0.25f, 0.84f, 0f, 0.05f, 1.8f);
            }
            var last = new Chord { root = (sbyte)bassSemis };
            int low = GuitarRoot(tonic, last);
            Add(ScoreLayer.Ostinato, Ins.GtrChord, at, ring, low, lost ? 0.80f : 0.94f, -0.84f, lost ? 0.86f : 1f, 0f, 0f, 1.2f);
            Add(ScoreLayer.Ostinato, Ins.GtrChord, at + 0.005, ring, low, lost ? 0.80f : 0.94f, 0.84f, lost ? 0.86f : 1f, 0f, 0f, 1.2f);
            // the tune closes on its last tone
            int end = Fold(tonic, 60 + _style.leadShift, 71 + _style.leadShift);
            Add(ScoreLayer.Lead, Ins.LeadA, at, ring * 0.7, lost ? end + 8 - 12 : won ? end : end + 5, 0.64f, 0f, 0.78f, 0f, 0f, 1.2f);
            Close();
            // nothing else in what is planned already; the next phrase is the room after the end
            for (int i = 0; i < Ring; i++) if (_bars[i].bar == cur.bar) _bars[i].limit = at;
            bool planned = _lastBar > cur.bar;
            if (planned)
                for (int i = cur.bar + 1; i <= _lastBar; i++)
                {
                    BarPlan n = _bars[i & (Ring - 1)];
                    if (n.bar != i) continue;
                    if (i == cur.bar + 1) { _cut = false; StartPhrase(i, st); }
                    n.phrase = _phrase; n.inPhrase = i - _phrase.startBar; n.limit = double.MaxValue; n.padAgain = false;
                    FillBar(n, st);
                    Write(n, ScoreLayer.All, notes, at + 0.05, 0);
                }
            else _cut = true;
        }
        private static readonly int[] WonTones = { 0, 7, 12, 19 }, LostTones = { 8, 15, 20 }, DrawTones = { 0, 5, 12, 17 };
    }
}
