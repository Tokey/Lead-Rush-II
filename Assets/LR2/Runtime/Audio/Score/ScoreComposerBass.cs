using System;

namespace LR2.Score
{
    // Everything that repeats and moves the piece forward under the tune: bass, ostinato, arpeggio, chord stabs.
    // The bass is written onto the kick of its groove and names the chord; the ostinato keeps a cell for 4 or 8 bars and then changes by rule.
    public sealed partial class ScoreComposer
    {
        /// <summary>What a note of the bass is, so that one figure fits every chord.</summary>
        private enum Tone : byte { Root, Octave, Fifth, Seventh, Third, Above, Below, Approach, Fourth }

        private sealed class BassFigure
        {
            public readonly Tone[] tone = new Tone[Grid];
            public readonly float[] vel = new float[Grid], need = new float[Grid], len = new float[Grid];
            public readonly bool[] slide = new bool[Grid];
            public BassKind kind;
            public int id, change;
            public void Clear() { Array.Clear(vel, 0, Grid); Array.Clear(need, 0, Grid); Array.Clear(len, 0, Grid); Array.Clear(slide, 0, Grid); Array.Clear(tone, 0, Grid); }
            public void Set(int s, Tone t, float v, float n, float l) { tone[s] = t; vel[s] = v; need[s] = n; len[s] = l; slide[s] = false; }
            public void CopyFrom(BassFigure o)
            {
                Array.Copy(o.tone, tone, Grid); Array.Copy(o.vel, vel, Grid); Array.Copy(o.need, need, Grid); Array.Copy(o.len, len, Grid); Array.Copy(o.slide, slide, Grid);
                kind = o.kind; id = o.id; change = o.change;
            }
        }

        /// <summary>A repeating line in steps of the scale above the root of the chord.</summary>
        private sealed class Figure
        {
            public readonly sbyte[] deg = new sbyte[Grid];
            public readonly float[] vel = new float[Grid], need = new float[Grid], len = new float[Grid];
            public readonly bool[] accent = new bool[Grid];
            public int cell = 16;           // steps until it comes again (12 or 6 run across the bar line)
            public OstinatoKind kind;
            public bool pedal;              // the low note stays on the tonic
            public int id, change;
            public void Clear() { Array.Clear(deg, 0, Grid); Array.Clear(vel, 0, Grid); Array.Clear(need, 0, Grid); Array.Clear(len, 0, Grid); Array.Clear(accent, 0, Grid); cell = 16; pedal = false; }
            public void Set(int s, int d, float v, float n, float l, bool a) { deg[s] = (sbyte)d; vel[s] = v; need[s] = n; len[s] = l; accent[s] = a; }
            public void CopyFrom(Figure o)
            {
                Array.Copy(o.deg, deg, Grid); Array.Copy(o.vel, vel, Grid); Array.Copy(o.need, need, Grid); Array.Copy(o.len, len, Grid); Array.Copy(o.accent, accent, Grid);
                cell = o.cell; kind = o.kind; pedal = o.pedal; id = o.id; change = o.change;
            }
        }

        private const int BassesPerGroove = 2, OstinatosMade = 8, ArpsMade = 5, StabsMade = GroovesMade * 2;
        private readonly BassFigure[] _basses = new BassFigure[GroovesMade * BassesPerGroove];
        private readonly Figure[] _ostinatos = new Figure[OstinatosMade];
        private readonly Figure[] _arps = new Figure[ArpsMade];
        private readonly Figure[] _stabs = new Figure[StabsMade];
        private BassFigure _tryBass;

        private static readonly float[] RiffAt = { 1f, .12f, .45f, .50f, .10f, .25f, .60f, .55f, .30f, .28f, .65f, .55f, .08f, .30f, .62f, .40f };
        private static readonly float[] StabAt = { .5f, .1f, .4f, 1f, .2f, .3f, 1.2f, .7f, .3f, .3f, .9f, .8f, .2f, .4f, 1f, .3f };

        // which basses suit which grammar (rows GrooveKind, columns BassKind: rolling offbeat gallop riff long eighths pulse)
        private static readonly float[][] BassFit =
        {
            new[] { 1.6f, 1.4f, 0.8f, 0.7f, 0.2f, 0.8f, 1.1f },
            new[] { 0.2f, 0.1f, 0.3f, 1.5f, 2.0f, 0.5f, 0.8f },
            new[] { 0.4f, 0.4f, 0.3f, 2.0f, 0.7f, 0.6f, 0.9f },
            new[] { 0.3f, 0.2f, 1.2f, 0.6f, 1.6f, 1.2f, 1.2f },
            new[] { 0.8f, 0.6f, 1.3f, 0.7f, 0.6f, 1.2f, 1.8f },
            new[] { 0.4f, 0.4f, 0.5f, 2.2f, 0.4f, 0.7f, 1.1f },
            new[] { 0.4f, 0.3f, 1.5f, 1.1f, 0.2f, 2.0f, 0.9f }
        };

        private void PlanFigures(ref ScoreRandom r)
        {
            for (int g = 0; g < GroovesMade; g++)
            {
                BassKind first = BassKind.Count;
                for (int k = 0; k < BassesPerGroove; k++)
                {
                    BassKind kind = BassKind.Riff;
                    for (int t = 0; t < 8; t++)
                    {
                        for (int i = 0; i < (int)BassKind.Count; i++) _w[i] = _style.basses[i] * BassFit[(int)_grooves[g].kind][i];
                        kind = (BassKind)r.Pick(_w, (int)BassKind.Count);
                        if (kind != first) break;
                    }
                    first = kind;
                    BassFigure f = _basses[g * BassesPerGroove + k];
                    MakeBass(f, kind, _grooves[g], ref r);
                    f.id = g * BassesPerGroove + k;
                }
            }
            for (int i = 0; i < OstinatosMade; i++)
            {
                var kind = OstinatoKind.PedalLine;
                for (int t = 0; t < 6; t++) { kind = (OstinatoKind)r.Pick(_style.ostinatos, (int)OstinatoKind.Count); if (i == 0 || kind != _ostinatos[i - 1].kind) break; }
                MakeOstinato(_ostinatos[i], kind, ref r); _ostinatos[i].id = i;
            }
            for (int i = 0; i < ArpsMade; i++) { MakeArp(_arps[i], ref r); _arps[i].id = i; }
            for (int i = 0; i < StabsMade; i++) { MakeStab(_stabs[i], _grooves[i / 2], ref r); _stabs[i].id = i; }
        }

        // ---------------------------------------------------------------- bass

        private void MakeBass(BassFigure f, BassKind kind, Groove g, ref ScoreRandom r)
        {
            f.Clear(); f.kind = kind; f.change = 0;
            switch (kind)
            {
                case BassKind.Rolling:
                {
                    bool three = r.Chance(0.65f);
                    int octaves = r.Chance(0.6f) ? 1 << r.Int(4) | 1 << r.Int(4) : 0;
                    for (int s = 0; s < Grid; s++)
                    {
                        int q = s % 4;
                        if (q == 0 || (q == 1 && !three)) continue;
                        Tone t = q == 2 && ((octaves >> (s / 4 % 4)) & 1) != 0 ? Tone.Octave : Tone.Root;
                        f.Set(s, t, q == 2 ? 0.92f : q == 3 ? 0.74f : 0.62f, q == 2 ? 0.05f : q == 3 ? 0.14f : 0.32f, 0.82f);
                    }
                    Turn(f, ref r);
                    break;
                }
                case BassKind.OffBeat:
                {
                    bool up = r.Chance(0.5f);
                    for (int s = 0; s < Grid; s++)
                    {
                        if (s % 4 == 2) f.Set(s, up && s % 8 == 6 ? Tone.Octave : Tone.Root, 0.94f, 0.04f, 1.7f);
                        else if (s % 8 == 7 || (s % 16 == 11 && up)) f.Set(s, Tone.Root, 0.62f, 0.48f, 0.8f);
                    }
                    Turn(f, ref r);
                    break;
                }
                case BassKind.Gallop:
                {
                    for (int s = 0; s < Grid; s++)
                    {
                        int q = s % 4;
                        if (q == 1) continue;
                        f.Set(s, Tone.Root, q == 0 ? 0.95f : q == 2 ? 0.64f : 0.74f, q == 0 ? 0.04f : q == 2 ? 0.18f : 0.12f, q == 0 ? 1.5f : 0.85f);
                    }
                    if (r.Chance(0.6f)) { f.tone[12] = r.Chance(0.5f) ? Tone.Third : Tone.Below; f.tone[14] = f.tone[12]; f.tone[15] = f.tone[12]; }
                    Turn(f, ref r);
                    break;
                }
                case BassKind.Eighths:
                {
                    for (int s = 0; s < Grid; s += 2)
                    {
                        int a = s % 16;
                        bool accent = a == 0 || a == 6 || a == 12;
                        f.Set(s, Tone.Root, accent ? 0.95f : 0.72f, s % 4 == 0 ? 0.04f : 0.10f, accent ? 1.8f : 1.4f);
                    }
                    if (r.Chance(0.5f)) f.tone[14] = r.Chance(0.5f) ? Tone.Below : Tone.Third;
                    if (r.Chance(0.5f)) f.tone[22] = Tone.Octave;
                    Turn(f, ref r);
                    break;
                }
                case BassKind.Pulse:
                {
                    byte[] groups = Groups[r.Int(Groups.Length)];
                    Tone color = r.Chance(0.5f) ? Tone.Octave : r.Chance(0.5f) ? Tone.Fifth : Tone.Root;
                    for (int bar = 0; bar < 2; bar++)
                    {
                        int s = bar * 16, i = 0;
                        while (s < bar * 16 + 16)
                        {
                            int n = groups[i % groups.Length];
                            for (int k = 0; k < n && s < bar * 16 + 16; k++, s++)
                                f.Set(s, k == 0 && i > 0 && i % 2 == 0 ? color : Tone.Root, k == 0 ? 0.94f : k == 2 ? 0.62f : 0.54f, k == 0 ? 0.04f : s % 2 == 0 ? 0.10f : 0.24f, 0.72f);
                            i++;
                        }
                    }
                    Turn(f, ref r);
                    break;
                }
                case BassKind.Long:
                {
                    for (int bar = 0; bar < 2; bar++)
                    {
                        int o = bar * 16, tail = 10 + r.Int(5);
                        f.Set(o, Tone.Root, 0.92f, 0f, tail - 1.2f);
                        f.Set(o + tail, bar == 1 ? Tone.Approach : r.Chance(0.5f) ? Tone.Root : Tone.Below, 0.78f, 0.24f, Math.Min(3f, 15.4f - tail));
                        if (tail <= 12 && r.Chance(0.6f)) f.Set(o + 14, bar == 1 ? Tone.Approach : Tone.Seventh, 0.70f, 0.40f, 1.6f);
                        if (r.Chance(0.4f)) f.slide[o + tail] = true;
                    }
                    break;
                }
                default: MakeRiff(f, g, ref r); break;
            }
            f.kind = kind;
        }

        /// <summary>The last notes of the second bar walk to the next chord.</summary>
        private void Turn(BassFigure f, ref ScoreRandom r)
        {
            int how = r.Int(4);
            int last = 31; while (last > 24 && f.vel[last] <= 0f) last--;
            int before = last - 1; while (before > 23 && f.vel[before] <= 0f) before--;
            if (how == 0) { f.tone[last] = Tone.Approach; }
            else if (how == 1) { f.tone[before] = Tone.Seventh; f.tone[last] = Tone.Approach; }
            else if (how == 2) { f.tone[before] = Tone.Fifth; f.tone[last] = Tone.Seventh; }
            else { f.tone[before] = Tone.Third; f.tone[last] = Tone.Above; }
        }

        /// <summary>A two bar riff on the kick: many are drawn, the one with the best balance of weight, holes and pitches is kept.</summary>
        private void MakeRiff(BassFigure f, Groove g, ref ScoreRandom r)
        {
            float best = -99f;
            for (int t = 0; t < 70; t++)
            {
                BassFigure c = _tryBass;
                c.Clear(); c.kind = BassKind.Riff;
                bool same = r.Chance(0.65f);
                for (int bar = 0; bar < 2; bar++)
                    for (int s = 0; s < 16; s++)
                    {
                        int i = bar * 16 + s;
                        bool kick = g.Vel(Lane.Kick, i) > 0f, snare = g.Vel(Lane.Snare, i) > 0f;
                        float p = kick ? 0.86f : RiffAt[s] * 0.62f;
                        if (snare) p *= 0.25f;
                        bool on = s == 0 && bar == 0 || (bar == 1 && same && s < 9 ? c.vel[s] > 0f : r.Chance(p));
                        if (on) c.Set(i, Tone.Root, kick || s % 4 == 0 ? 0.92f : 0.76f, kick ? Math.Min(0.30f, g.need[i]) : 0.12f + 0.42f * r.Value, 1f);
                    }
                Tone last = Tone.Root;
                int roots = 0, all = 0, kinds = 0, sync = 0, gapMax = 0, prev = -1, seen = 0, fast = 0;
                for (int i = 0; i < Grid; i++)
                {
                    if (c.vel[i] <= 0f) continue;
                    if (prev >= 0) { int gap = i - prev; c.len[prev] = gap >= 4 ? gap * 0.80f : gap * r.Range(0.58f, 0.92f); gapMax = Math.Max(gapMax, gap); if (gap == 1) fast++; }
                    prev = i;
                    bool strong = i % 4 == 0 || g.Vel(Lane.Kick, i) > 0f;
                    Tone tone;
                    if (i == 0 || i == 16) tone = Tone.Root;
                    else if (i >= 16 && i % 16 < 9 && same) tone = c.tone[i - 16];
                    else if (last != Tone.Root && r.Chance(0.62f)) tone = Tone.Root;
                    else
                    {
                        float v = r.Value;
                        float root = strong ? 0.70f : 0.42f;
                        tone = v < root ? Tone.Root : v < root + 0.14f ? Tone.Octave : v < root + 0.26f ? Tone.Seventh : v < root + 0.34f ? Tone.Fifth : v < root + 0.44f ? Tone.Third : v < root + 0.50f ? Tone.Below : Tone.Fourth;
                    }
                    c.tone[i] = tone; last = tone;
                    all++; if (tone == Tone.Root) roots++; else if ((seen >> (int)tone & 1) == 0) { seen |= 1 << (int)tone; kinds++; }
                    if (i % 2 == 1 || i % 4 == 2) sync++;
                }
                if (prev >= 0) c.len[prev] = Math.Min(4f, (32 - prev) * 0.8f);
                if (prev >= 28 && r.Chance(0.6f)) c.tone[prev] = Tone.Approach;
                float share = roots / (float)Math.Max(1, all);
                float score = -0.25f * Math.Abs(all - 14.5f) - 3f * Math.Abs(share - 0.62f) - 0.5f * Math.Abs(kinds - 2.6f) - 2f * Math.Abs(sync / (float)Math.Max(1, all) - 0.52f) - (gapMax > 6 ? 1.5f : 0f) - (gapMax < 3 ? 1f : 0f) - 0.16f * Math.Max(0, fast - 4) + 0.7f * r.Value;
                if (score > best) { best = score; f.CopyFrom(c); }
            }
            // one long note may slide
            for (int i = 0; i < Grid; i++) if (f.vel[i] > 0f && f.len[i] >= 3f && r.Chance(0.3f)) { f.slide[i] = true; break; }
        }

        private const int BassChanges = 5;

        private void VaryBass(BassFigure f, int change, ref ScoreRandom r)
        {
            f.change = change;
            switch (change)
            {
                case 1: Turn(f, ref r); break;                                                                    // another way out
                case 2: for (int s = 0; s < Grid; s++) if (s % 4 != 0 && f.need[s] > 0.05f) f.need[s] += 0.18f; break;   // thinner
                case 3:                                                                                            // one beat an octave up
                {
                    int at = 4 * (1 + r.Int(7));
                    for (int s = at; s < at + 4 && s < Grid; s++) if (f.tone[s] == Tone.Root) f.tone[s] = Tone.Octave;
                    break;
                }
                case 4:                                                                                            // answer: the second halves change places
                    for (int s = 8; s < 16; s++)
                    {
                        int o = s + 16;
                        Tone t = f.tone[s]; f.tone[s] = f.tone[o] == Tone.Approach ? Tone.Below : f.tone[o]; f.tone[o] = t;
                        float v = f.vel[s]; f.vel[s] = f.vel[o]; f.vel[o] = v;
                        float n = f.need[s]; f.need[s] = f.need[o]; f.need[o] = n;
                        float l = f.len[s]; f.len[s] = f.len[o]; f.len[o] = l;
                    }
                    break;
            }
        }

        /// <summary>Midi note of the bass for a tone of the figure over a chord; the register is one octave from the lowest note of the style.</summary>
        private int BassNote(Tone tone, in Chord c, in Chord next, int tonic, ScoreScale mode)
        {
            int root = Fold(tonic + c.bass, _style.rootLow, _style.rootLow + 11), semis = root - tonic;
            switch (tone)
            {
                case Tone.Octave: return root + 12;
                case Tone.Fifth: return tonic + NearestTone(c, semis + 7, -1);
                case Tone.Third: return tonic + NearestTone(c, semis + 3, 1);
                case Tone.Seventh: return tonic + ScaleNear(mode, c, semis + 10);
                case Tone.Fourth: return tonic + ScaleNear(mode, c, semis + 5);
                case Tone.Above: return tonic + ScaleNear(mode, c, semis + 2);
                case Tone.Below: return tonic + ScaleNear(mode, c, semis - 2);
                case Tone.Approach:
                {
                    int to = Fold(tonic + next.bass, _style.rootLow, _style.rootLow + 11);
                    if (to == root) return tonic + ScaleNear(mode, c, semis - 2);
                    return to > root ? tonic + ScaleNear(mode, next, to - tonic - 2) : tonic + ScaleNear(mode, next, to - tonic + 2);
                }
                default: return root;
            }
        }

        /// <summary>The nearest note of the scale (semitones above the tonic).</summary>
        private static int ScaleNear(ScoreScale mode, in Chord c, int semis)
        {
            int m = ModeMask(mode);
            if (mode == ScoreScale.Harmonic && c.Has(11) && !c.Has(10)) m = m & ~(1 << 10) | (1 << 11);
            for (int d = 0; d < 6; d++)
            {
                if (((m >> Pc(semis + d)) & 1) != 0) return semis + d;
                if (((m >> Pc(semis - d)) & 1) != 0) return semis - d;
            }
            return semis;
        }

        private void WriteBass(BarPlan b)
        {
            if ((_mask & ScoreLayer.Bass) == 0) return;
            PhrasePlan p = b.phrase;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 40);
            if ((b.parts & Part.Sub) != 0) WriteSub(b);
            if (!(b.floor || b.quietBass) || (b.parts & Part.Bass) == 0 || b.tuneInBass) return;
            BassFigure f = p.Half(b.inPhrase).bass;
            int offset = (b.inPhrase & 1) * 16;
            bool grit = (b.parts & Part.Grit) != 0, turns = p.ChangesAt(b.inPhrase, 8);
            for (int s = 0; s < 16; s++)
            {
                float human = r.Bell(), jitter = r.Bell();
                int i = offset + s;
                float v = f.vel[i];
                float e = b.EnergyAt(s), over = e + b.bassLift - f.need[i];
                // the chord changes in the middle of the bar and the figure has nothing to say there: the new root is struck
                bool strike = turns && s == 8 && !Speaks(b, f, i) && !Speaks(b, f, i + 1) && !Speaks(b, f, i + 2);
                if (strike) { v = 0.88f; over = 0.2f; }
                if (v <= 0f || over < 0f) continue;
                if (s >= b.fillStep && (b.fill == Fill.Stop || (b.fill == Fill.KickOut && s >= 12))) continue;
                Chord c = p.At(b.inPhrase, s), next = p.At(b.inPhrase, 16);
                int midi = BassNote(strike ? Tone.Root : f.tone[i], c, next, p.tonic, p.mode);
                float len = Math.Min(f.len[i], 16f - s + (f.kind == BassKind.Long ? 0f : 0.5f));
                if (strike) { int n = 1; while (s + n < 16 && !Speaks(b, f, i + n)) n++; len = f.kind == BassKind.Long ? n * 0.9f : Math.Min(3f, n * 0.8f); }
                if (turns && s < 8) len = Math.Min(len, 8f - s);
                if (b.dry > 0f && f.kind != BassKind.Long) len *= 1f - 0.35f * b.dry;
                bool accent = v >= 0.85f;
                bool held = f.kind == BassKind.Long || len >= 5f;
                Ins ins = held && !grit ? Ins.BassSus : grit ? Ins.BassGrit : Ins.BassPluck;
                float cut = Clamp01(b.bassCut + (accent ? 0.05f : -0.02f) + 0.02f * human);
                v *= (0.66f + 0.36f * e) * Math.Min(1f, 0.70f + 3f * over) * (1f + 0.04f * human) * b.bassGain;
                float slide = f.slide[i] && !strike && !(turns && s < 8) ? BassNote(Tone.Root, next, next, p.tonic, p.mode) : 0f;
                if (slide == midi) slide = 0f;
                double at = At(b, s) + SwingAt(b, s, 0.6f) + 0.0018 * jitter;
                Add(ScoreLayer.Bass, ins, at, len * StepSeconds(b), midi, v, 0f, cut, slide);
                // the plucked string stays under the distorted one, so that the note keeps its floor
                if (grit && !held && accent) Add(ScoreLayer.Bass, Ins.BassPluck, at, len * StepSeconds(b), midi, v * 0.62f, 0f, Clamp01(cut - 0.10f));
            }
        }

        private static bool Speaks(BarPlan b, BassFigure f, int i) => f.vel[i] > 0f && b.EnergyAt(i & 15) + b.bassLift >= f.need[i];

        /// <summary>One low held note per chord: the floor of the quiet parts, a second floor under half time.</summary>
        private void WriteSub(BarPlan b)
        {
            PhrasePlan p = b.phrase;
            for (int s = 0; s < 16; s += 8)
            {
                Chord c = p.At(b.inPhrase, s);
                bool begins = s == 0 && b.inPhrase == 0 || p.ChangesAt(b.inPhrase, s);
                if (!begins && s == 0 && (b.inPhrase & 1) == 0 && b.bar != b.phrase.startBar) begins = true;     // again every two bars, a long note dies away
                if (!begins) continue;
                int steps = p.StepsLeft(b.inPhrase, s, 32 - (b.inPhrase & 1) * 16 - s);
                int midi = Fold(p.tonic + c.bass, _style.rootLow - 2, _style.rootLow + 9);
                float e = b.EnergyAt(s);
                Add(ScoreLayer.Bass, Ins.Sub, At(b, s), steps * StepSeconds(b) * 0.98, midi, (0.46f + 0.12f * (1f - e)) * b.bassGain * (b.dead ? 0.70f : 1f), 0f, 1f, 0f, 0.05f, 0.25f);
            }
        }

        // ---------------------------------------------------------------- ostinato

        private static readonly sbyte[][] Lines =
        {
            new sbyte[] { 4, 5, 4, 2, 3, 2 }, new sbyte[] { 7, 6, 4, 5, 4, 2 }, new sbyte[] { 2, 3, 4, 3, 2, 1 }, new sbyte[] { 4, 3, 2, 1, 2, 3 },
            new sbyte[] { 5, 4, 2, 4, 1, 2 }, new sbyte[] { 7, 4, 5, 4, 2, 4 }, new sbyte[] { 2, 4, 6, 5, 4, 2 }, new sbyte[] { 1, 2, 4, 2, 1, -1 }
        };

        private void MakeOstinato(Figure f, OstinatoKind kind, ref ScoreRandom r)
        {
            f.Clear(); f.kind = kind; f.change = 0;
            f.pedal = r.Chance(0.35f);
            sbyte[] line = Lines[r.Int(Lines.Length)];
            int shift = r.Int(line.Length);
            switch (kind)
            {
                case OstinatoKind.PedalLine:
                {
                    // accents carry the line, the notes between them hold the pedal
                    byte[] groups = Groups[r.Int(Groups.Length)];
                    f.cell = r.Chance(0.6f) ? 16 : 32;
                    int n = 0;
                    for (int bar = 0; bar < f.cell / 16; bar++)
                    {
                        int s = 0;
                        for (int i = 0; i < groups.Length && s < 16; i++, n++)
                        {
                            f.Set(bar * 16 + s, line[(n + shift) % line.Length], 0.88f, 0.08f + 0.02f * i, 1.2f, true);
                            for (int k = 1; k < groups[i] && s + k < 16; k++)
                                if (r.Chance(0.88f)) f.Set(bar * 16 + s + k, 0, k == 2 ? 0.56f : 0.48f, (s + k) % 2 == 0 ? 0.18f : 0.32f, 0.8f, false);
                            s += groups[i];
                        }
                    }
                    break;
                }
                case OstinatoKind.Neighbour:
                {
                    // one note and the two beside it
                    f.cell = 16;
                    int up = r.Int(3), down = 4 + r.Int(3), far = 12 + r.Int(3);
                    for (int s = 0; s < 16; s++)
                    {
                        int d = s / 2 == up + 1 ? 1 : s / 2 == down ? -1 : s >= far && r.Chance(0.8f) ? 4 - (s - far) : 0;
                        bool a = d != 0 || s == 0 || s == 6;
                        if (s % 2 == 1 && !a && r.Chance(0.35f)) continue;
                        f.Set(s, d, a ? 0.84f : 0.54f, s % 2 == 0 ? 0.10f : 0.32f, a ? 1.4f : 0.8f, a);
                    }
                    break;
                }
                case OstinatoKind.Dotted:
                {
                    // three against four: accents every third 16th run across the bar line
                    f.cell = r.Chance(0.55f) ? 24 : r.Chance(0.5f) ? 12 : 16;
                    int n = 0;
                    for (int s = 0; s < f.cell; s++)
                    {
                        if (s % 3 == 0) f.Set(s, line[(n++ + shift) % line.Length] + (n % 4 == 0 ? 3 : 0), 0.86f, 0.10f, 1.6f, true);
                        else if (s % 3 == 2 && r.Chance(0.7f)) f.Set(s, 0, 0.46f, 0.36f, 0.8f, false);
                    }
                    break;
                }
                case OstinatoKind.Octaves:
                {
                    f.cell = 16;
                    for (int s = 0; s < 16; s++)
                    {
                        bool high = s % 4 == 2 || (s % 8 == 7);
                        int d = high ? (s >= 12 ? 6 : 7) : s >= 14 ? 4 : 0;
                        f.Set(s, d, high ? 0.82f : s % 4 == 0 ? 0.70f : 0.46f, s % 2 == 0 ? 0.10f : 0.34f, 0.9f, high || s == 0);
                    }
                    break;
                }
                default:
                {
                    // a line that comes down step by step, every tone repeated against the pedal
                    f.cell = 32;
                    int top = 5 + r.Int(4), step = r.Chance(0.5f) ? 4 : 8;
                    for (int s = 0; s < 32; s++)
                    {
                        int k = s / step, d = top - k;
                        bool a = s % step == 0 || s % 4 == (step == 4 ? 3 : 2);
                        if (!a && r.Chance(0.15f)) continue;
                        f.Set(s, a ? d : 0, a ? 0.84f : 0.48f, s % 2 == 0 ? 0.10f : 0.30f, a ? 1.3f : 0.8f, a);
                    }
                    break;
                }
            }
        }

        private const int FigureChanges = 6;

        private void VaryFigure(Figure f, int change, ref ScoreRandom r)
        {
            f.change = change;
            switch (change)
            {
                case 1:     // shift: the accents start two steps later
                {
                    int by = f.cell - 2;
                    for (int s = 0; s < f.cell; s++) { _fDeg[s] = f.deg[(s + by) % f.cell]; _fVel[s] = f.vel[(s + by) % f.cell]; _fNeed[s] = f.need[(s + by) % f.cell]; _fLen[s] = f.len[(s + by) % f.cell]; _fAcc[s] = f.accent[(s + by) % f.cell]; }
                    Back(f);
                    break;
                }
                case 2: for (int s = 0; s < Grid; s++) if (!f.accent[s]) f.need[s] += 0.24f; break;               // thin out
                case 3: for (int s = 0; s < f.cell; s++) if (f.vel[s] <= 0f) f.Set(s, 0, 0.42f, 0.30f, 0.8f, false); break;   // no holes
                case 4:     // answer: the second half turns the line upside down
                    for (int s = f.cell / 2; s < f.cell; s++) if (f.accent[s]) f.deg[s] = (sbyte)(6 - f.deg[s] > 7 ? 7 : Math.Max(-2, 6 - f.deg[s]));
                    break;
                case 5:     // backwards
                    for (int s = 0; s < f.cell; s++) { int o = (f.cell - s) % f.cell; _fDeg[s] = f.deg[o]; _fVel[s] = f.vel[o]; _fNeed[s] = f.need[o]; _fLen[s] = f.len[o]; _fAcc[s] = f.accent[o]; }
                    Back(f);
                    break;
            }
        }
        private readonly sbyte[] _fDeg = new sbyte[Grid];
        private readonly float[] _fVel = new float[Grid], _fNeed = new float[Grid], _fLen = new float[Grid];
        private readonly bool[] _fAcc = new bool[Grid];
        private void Back(Figure f)
        {
            Array.Copy(_fDeg, f.deg, f.cell); Array.Copy(_fVel, f.vel, f.cell); Array.Copy(_fNeed, f.need, f.cell); Array.Copy(_fLen, f.len, f.cell); Array.Copy(_fAcc, f.accent, f.cell);
        }

        /// <summary>Order of chord tones for the arpeggio: broken, with holes, never the plain ladder up or down.</summary>
        private void MakeArp(Figure f, ref ScoreRandom r)
        {
            f.Clear(); f.kind = OstinatoKind.Dotted;
            f.cell = r.Chance(0.4f) ? 12 : 16;
            int pulses = 8 + r.Int(4), turn = r.Int(16);
            int last = -1, before = -2;
            for (int s = 0; s < f.cell; s++)
            {
                if (!Euclid(s, pulses, f.cell, turn)) continue;
                int d = 0;
                for (int t = 0; t < 12; t++)
                {
                    d = r.Int(5);
                    bool ladder = d - last == last - before && Math.Abs(d - last) == 1;
                    if (d != last && !ladder) break;
                }
                before = last; last = d;
                bool a = s % 3 == 0;
                f.Set(s, d, a ? 0.72f : 0.50f, s % 2 == 0 ? 0.20f : 0.38f, 1.1f, a);
            }
        }

        private void MakeStab(Figure f, Groove g, ref ScoreRandom r)
        {
            f.Clear(); f.cell = 32;
            int hits = 3 + r.Int(4);
            for (int bar = 0; bar < 2; bar++)
            {
                for (int s = 0; s < 16; s++) _w[s] = StabAt[s] * (g.Vel(Lane.Snare, bar * 16 + s) > 0f ? 0.3f : 1f) * (g.Vel(Lane.Kick, bar * 16 + s) > 0f ? 1.5f : 1f);
                for (int n = 0; n < (bar == 0 ? hits / 2 : hits - hits / 2); n++)
                {
                    int s = r.Pick(_w, 16);
                    if (_w[s] <= 0f) break;
                    _w[s] = 0f; if (s > 0) _w[s - 1] = 0f; if (s < 15) _w[s + 1] = 0f;
                    f.Set(bar * 16 + s, 0, 0.82f, 0.46f + 0.07f * n, r.Chance(0.3f) ? 4.5f : r.Chance(0.5f) ? 2.4f : 1.2f, true);
                }
            }
        }

        /// <summary>Step of the scale the chord stands on, kept near the tonic so that the line does not jump with the chord.</summary>
        private static int RootDegree(ScoreScale mode, in Chord c)
        {
            int[] scale = Scales[(int)mode];
            int best = 0, d0 = 99;
            for (int i = 0; i < 7; i++) { int d = Distance(scale[i], c.root); if (d < d0) { d0 = d; best = i; } }
            return best > 3 ? best - 7 : best;
        }

        private readonly byte[] _ostHeard = new byte[OstinatosMade];

        /// <summary>How well the accents of a line sit on the drums and the bass of a scene. Three against four is welcome, a 16th beside the kick is not.</summary>
        private static float Fits(Figure f, Groove g, BassFigure b)
        {
            float s = 0f; int n = 0;
            for (int i = 0; i < Grid; i++)
            {
                int k = i % f.cell;
                if (f.vel[k] <= 0f || !f.accent[k]) continue;
                n++;
                if (Strong(g, b, i)) s += 1f; else if (Strong(g, b, (i + 31) % 32) || Strong(g, b, (i + 1) % 32)) s -= 0.35f; else s += 0.15f;
            }
            return s / Math.Max(1, n) + (f.cell % 16 != 0 ? 0.30f : 0f);
        }
        private static bool Strong(Groove g, BassFigure b, int i) => (g.Vel(Lane.Kick, i) > 0f && g.need[i] < 0.6f) || g.Vel(Lane.Snare, i) > 0f || (b.vel[i] >= 0.85f && b.need[i] < 0.6f);

        /// <summary>The line that suits the scene best among those heard least; never the one that plays now.</summary>
        private int PickOstinato(Groove g, BassFigure b, int not, int kindNot)
        {
            for (int i = 0; i < OstinatosMade; i++)
                _w[i] = i == not || i == _ostA ? 0f : (float)Math.Exp(2.6 * Fits(_ostinatos[i], g, b)) / (1f + 1.2f * _ostHeard[i]) * ((int)_ostinatos[i].kind == kindNot ? 0.3f : 1f);
            int k = _rng.Pick(_w, OstinatosMade);
            _ostHeard[k]++;
            return k;
        }

        private void WriteOstinato(BarPlan b)
        {
            if ((_mask & ScoreLayer.Ostinato) == 0) return;
            if ((b.parts & Part.OstA) != 0) WriteFigure(b, b.phrase.Half(b.inPhrase).ostA, Ins.OstA, 40, 0, 41);
            if ((b.parts & Part.OstB) != 0) WriteFigure(b, b.phrase.Half(b.inPhrase).ostB, Ins.OstB, 52, b.climb * 2, 42);
            if ((b.parts & Part.Arp) != 0) WriteArp(b);
        }

        private void WriteFigure(BarPlan b, Figure f, Ins ins, int low, int up, int salt)
        {
            PhrasePlan p = b.phrase;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, salt);
            bool second = salt == 42 && (b.parts & (Part.OstA | Part.Arp)) != 0;     // beside another moving line only its accents
            int baseNote = Fold(p.tonic, low, low + 11);
            for (int s = 0; s < 16; s++)
            {
                float human = r.Bell(), jitter = r.Bell();
                int i = (b.inPhrase * 16 + s) % f.cell;
                float v = f.vel[i];
                if (v <= 0f) continue;
                float e = b.EnergyAt(s) + b.ostLift, over = e - f.need[i] - (f.accent[i] ? 0f : second ? 0.30f : 0.08f);
                if (over < 0f || (!b.floor && !b.quietPulse)) continue;
                if (s >= b.fillStep && b.fill == Fill.Stop) continue;
                Chord c = p.At(b.inPhrase, s);
                int root = f.pedal ? 0 : RootDegree(p.mode, c);
                int semis = ScaleStep(p.mode, root + f.deg[i] + up, c);
                if (f.accent[i] ? !c.Has(semis) && Rubs(c, semis) : Rubs(c, semis) && f.deg[i] == 0) semis = NearestTone(c, semis, -1);
                v *= (0.60f + 0.40f * e) * Math.Min(1f, 0.68f + 3f * over) * (1f + 0.05f * human) * b.ostGain;
                double at = At(b, s) + SwingAt(b, s, 0.6f) + 0.0032 * jitter;
                Add(ScoreLayer.Ostinato, ins, at, f.len[i] * StepSeconds(b), baseNote + semis, v, salt == 41 ? -0.18f : 0.22f, Clamp01(b.ostCut + (f.accent[i] ? 0.05f : -0.03f)));
            }
        }

        private void WriteArp(BarPlan b)
        {
            PhrasePlan p = b.phrase;
            Figure f = p.Half(b.inPhrase).arp;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 43);
            if (!b.floor) return;
            for (int s = 0; s < 16; s++)
            {
                float human = r.Bell(), jitter = r.Bell();
                int i = (b.inPhrase * 16 + s) % f.cell;
                float v = f.vel[i];
                if (v <= 0f) continue;
                float e = b.EnergyAt(s) + b.ostLift, over = e - f.need[i];
                if (over < 0f || (s >= b.fillStep && b.fill == Fill.Stop)) continue;
                int slot = p.Slot(b.inPhrase, s);
                // the ladder: the three upper voices of the pad, then the same an octave up
                int k = f.deg[i] + b.climb, midi = p.pad[slot * 4 + 4 + 1 + k % 3] + 12 * (k / 3);
                while (midi > 74) midi -= 12;
                while (midi < 52) midi += 12;
                v *= (0.56f + 0.36f * e) * (1f + 0.06f * human) * b.ostGain;
                float sweep = (float)Math.Sin((b.inPhrase * 16 + s) * Math.PI / (p.bars * 16));
                Add(ScoreLayer.Ostinato, Ins.Arp, At(b, s) + SwingAt(b, s, 0.8f) + 0.003 * jitter, f.len[i] * StepSeconds(b), midi, v, (s % 6 < 3 ? -0.32f : 0.32f), Clamp01(b.ostCut - 0.10f + 0.16f * sweep));
            }
        }

        // ---------------------------------------------------------------- chords

        private void WriteHarmony(BarPlan b)
        {
            if ((_mask & ScoreLayer.Harmony) == 0) return;
            PhrasePlan p = b.phrase;
            if ((b.parts & (Part.PadDark | Part.PadWarm)) != 0)
                for (int h = 0; h < 2; h++)
                {
                    if (!(p.ChangesAt(b.inPhrase, h * 8) || (h == 0 && (b.inPhrase == 0 || b.padAgain)))) continue;
                    int steps = p.StepsLeft(b.inPhrase, h * 8, 64);
                    int slot = p.Slot(b.inPhrase, h * 8);
                    WritePad(b, slot, At(b, h * 8), steps * StepSeconds(b), h == 0 && b.inPhrase == 0 && p.softStart ? 1.2f : 0.18f);
                }
            if ((b.parts & Part.Stab) != 0 && b.floor)
            {
                Figure f = p.Half(b.inPhrase).stab;
                int offset = (b.inPhrase & 1) * 16;
                ScoreRandom r = ScoreRandom.For(_seed, b.bar, 44);
                for (int s = 0; s < 16; s++)
                {
                    float human = r.Bell();
                    float v = f.vel[offset + s];
                    float e = b.EnergyAt(s);
                    if (v <= 0f || e < f.need[offset + s] || (s >= b.fillStep && b.fill == Fill.Stop)) continue;
                    int slot = p.Slot(b.inPhrase, s);
                    v *= (0.60f + 0.34f * e) * (1f + 0.04f * human);
                    float len = Math.Min(f.len[offset + s], p.StepsLeft(b.inPhrase, s, 64) - s % 8);        // not into the next chord
                    PadVoices(p, slot, b.parts);
                    for (int k = 1; k < 4; k++)
                    {
                        int midi = Settle(p.pad[slot * 4 + 4 + k], 48, 72, true);
                        if (midi > 0) Add(ScoreLayer.Harmony, Ins.Stab, At(b, s) + SwingAt(b, s, 0.5f) + 0.0015 * k, len * StepSeconds(b), midi, v * (k == 3 ? 0.86f : 0.74f), (k - 2) * 0.22f, Clamp01(b.stabCut));
                    }
                }
            }
        }

        private void WritePad(BarPlan b, int slot, double at, double seconds, float attack)
        {
            float v = (0.50f + 0.26f * b.energy) * b.padGain;
            bool warm = (b.parts & Part.PadWarm) != 0;
            PadVoices(b.phrase, slot, b.parts);
            for (int k = 0; k < 3; k++) if (_padNote[k] > 0) Add(ScoreLayer.Harmony, Ins.PadDark, at - 0.02, seconds + 0.12, _padNote[k], v * (warm ? 0.72f : 0.95f), (k - 1.5f) * 0.20f, Clamp01(b.padCut), 0f, attack, 0.6f);
            for (int k = 0; k < 3; k++) if (_padNote[3 + k] > 0) Add(ScoreLayer.Harmony, Ins.PadWarm, at - 0.02, seconds + 0.12, _padNote[3 + k], v * 0.88f, (0.5f - k) * 0.20f, Clamp01(b.padCut + 0.06f), 0f, attack, 0.6f);
        }
    }
}
