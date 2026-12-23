using System;

namespace LR2.Score
{
    // The guitars: what a listener remembers of a match. Every match invents eight riffs of four bars (say it, answer it, say it again, turn around)
    // and five wide parts of ringing or struck power chords. A riff is written in straight eighths and sixteenths on the open low string: muted
    // strokes keep the time, accents carry the figure. The same riff plays at every heat of the match: one quiet muted guitar when it is calm,
    // two takes left and right when it warms up, full power chords in a fight.
    public sealed partial class ScoreComposer
    {
        /// <summary>One stroke of the pick: the muted string, one open note, a power chord.</summary>
        internal enum Stroke : byte { Rest, Mute, Note, Chord }

        private const int RiffGrid = 64, WideRiffs = 5, RiffsMade = GroovesMade + WideRiffs;

        private sealed class Riff
        {
            public readonly Stroke[] stroke = new Stroke[RiffGrid];
            public readonly sbyte[] semi = new sbyte[RiffGrid];     // semitones above the root of the chord
            public readonly float[] vel = new float[RiffGrid], need = new float[RiffGrid], len = new float[RiffGrid];
            public RiffKind kind;
            public int id;
            public bool Wide => kind >= RiffKind.Ring;
            public void Clear() { Array.Clear(stroke, 0, RiffGrid); Array.Clear(semi, 0, RiffGrid); Array.Clear(vel, 0, RiffGrid); Array.Clear(need, 0, RiffGrid); Array.Clear(len, 0, RiffGrid); }
            public void Set(int s, Stroke k, int semis, float v, float n, float l) { stroke[s] = k; semi[s] = (sbyte)semis; vel[s] = v; need[s] = n; len[s] = l; }
            public void Drop(int s) { stroke[s] = Stroke.Rest; semi[s] = 0; vel[s] = need[s] = len[s] = 0f; }
            public bool Accent(int s) => stroke[s] >= Stroke.Note;
            public void CopyFrom(Riff o)
            {
                Array.Copy(o.stroke, stroke, RiffGrid); Array.Copy(o.semi, semi, RiffGrid); Array.Copy(o.vel, vel, RiffGrid); Array.Copy(o.need, need, RiffGrid); Array.Copy(o.len, len, RiffGrid);
                kind = o.kind; id = o.id;
            }
        }

        private readonly Riff[] _riffs = new Riff[RiffsMade];
        private Riff _tryRiff;

        // where the accents of a bar stand, in eighths
        private static readonly byte[][] AccentCells =
        {
            new byte[] { 0, 3, 6 }, new byte[] { 0, 3, 5 }, new byte[] { 0, 4, 7 }, new byte[] { 0, 2, 5 }, new byte[] { 0, 3, 4, 7 }, new byte[] { 0, 5, 6 }, new byte[] { 0, 2, 3, 6 },
            new byte[] { 0, 3, 7 }, new byte[] { 0, 4, 5, 7 }, new byte[] { 0, 6, 7 }, new byte[] { 0, 3, 6, 7 }, new byte[] { 0, 2, 4, 7 }, new byte[] { 0, 4, 6 }
        };
        private static readonly byte[][] PedalCells =
        {
            new byte[] { 1, 3, 5, 7 }, new byte[] { 1, 3, 6 }, new byte[] { 2, 3, 6, 7 }, new byte[] { 1, 4, 7 }, new byte[] { 1, 2, 5, 6 }, new byte[] { 2, 5, 7 }, new byte[] { 1, 3, 4, 6 }, new byte[] { 2, 4, 5, 7 }
        };
        private static readonly byte[][] StompCells =
        {
            new byte[] { 0, 1, 4 }, new byte[] { 0, 3, 4 }, new byte[] { 0, 1, 6 }, new byte[] { 0, 4, 5 }, new byte[] { 0, 3 }, new byte[] { 0, 2, 3 }, new byte[] { 0, 4, 6 }, new byte[] { 0, 1, 5 }
        };
        // steps at which the chords of a wide bar are struck
        private static readonly byte[][] RingBars =
        {
            new byte[] { 0 }, new byte[] { 0, 6 }, new byte[] { 0, 12 }, new byte[] { 0, 8 }, new byte[] { 0, 14 }, new byte[] { 0, 6, 12 }, new byte[] { 0, 8, 12 }, new byte[] { 0, 10 }
        };

        // Beginnings that everybody knows from other bands (accents in semitones above the root, repeats left out): never ours.
        private static readonly int[][] KnownRiffs =
        {
            new[] { 0, 3, 5 }, new[] { 0, 12, 6 }, new[] { 0, 10, 6 }, new[] { 0, 7, 10, 6 }, new[] { 0, 3, 0, 10, 8, 7 }, new[] { 0, 3, 5, 7, 5 }, new[] { 0, 6, 5 }, new[] { 0, 12, 10, 7, 5 }, new[] { 0, 1, 0, 1 },
            new[] { 0, 2, 3, 2 }, new[] { 0, 10, 12 }
        };

        private void PlanRiffs(ref ScoreRandom r)
        {
            ScoreScale mode = _keys[0].mode;
            RiffKind last = RiffKind.Count, before = RiffKind.Count;
            for (int i = 0; i < GroovesMade; i++)
            {
                var kind = RiffKind.Chug;
                for (int t = 0; t < 12; t++) { kind = (RiffKind)r.Pick(_style.riffs, _style.riffs.Length); if (kind != last && (kind != before || t > 4)) break; }
                before = last; last = kind;
                MakeRiff(_riffs[i], kind, mode, i, ref r);
                _riffs[i].id = i;
            }
            for (int i = GroovesMade; i < RiffsMade; i++)
            {
                MakeWide(_riffs[i], i > GroovesMade && r.Chance(_style.down) ? RiffKind.Down : RiffKind.Ring, mode, ref r);
                _riffs[i].id = i;
            }
        }

        // ---------------------------------------------------------------- inventing

        private readonly int[] _cellSemi = new int[8], _tailSemi = new int[8], _riffLine = new int[RiffGrid];

        /// <summary>How gladly an accent stands on a note above the root.</summary>
        private float RiffTone(ScoreScale mode, int semis)
        {
            int pc = Pc(semis);
            bool inside = ((ModeMask(mode) >> pc) & 1) != 0;
            if (!inside && !(pc == 6 && _style.light < 0f)) return 0f;
            float w = pc == 0 ? 0.9f : pc == 3 ? 2.0f : pc == 5 ? 1.7f : pc == 7 ? 1.2f : pc == 10 ? 1.7f : pc == 8 ? 0.9f : pc == 1 ? 1.5f : pc == 6 ? 0.6f : 0.4f;
            return pc == _style.motifColour ? w * 1.8f + 0.5f : w;
        }

        private int PickTone(ScoreScale mode, int from, int to, int not, ref ScoreRandom r)
        {
            int n = Math.Min(16, to - from + 1);
            for (int i = 0; i < n; i++)
            {
                int semis = from + i;
                _w[i] = semis == not ? 0f : RiffTone(mode, semis) * (float)Math.Exp(-0.10 * Math.Abs(semis - (not < 0 ? from : not)));
            }
            return from + r.Pick(_w, n);
        }

        /// <summary>Many are drawn, the one with the clearest figure is kept.</summary>
        private void MakeRiff(Riff best, RiffKind kind, ScoreScale mode, int index, ref ScoreRandom r)
        {
            float top = -99f;
            for (int t = 0; t < 80; t++)
            {
                DrawRiff(_tryRiff, kind, mode, ref r);
                float s = JudgeRiff(_tryRiff, index) + 1.1f * r.Value;
                if (s > top) { top = s; best.CopyFrom(_tryRiff); }
            }
        }

        private void DrawRiff(Riff f, RiffKind kind, ScoreScale mode, ref ScoreRandom r)
        {
            f.Clear(); f.kind = kind;
            byte[][] cells = kind == RiffKind.Pedal ? PedalCells : kind == RiffKind.Stomp ? StompCells : AccentCells;
            byte[] cell = cells[r.Int(cells.Length)], other = cells[r.Int(cells.Length)];
            bool high = kind == RiffKind.Pedal;
            int low = high ? 7 : 0, up = high ? 15 : 12, walk = -1;
            for (int k = 0; k < cell.Length; k++) { walk = !high && cell[k] == 0 ? 0 : k > 1 && !high && r.Chance(0.25f) ? 0 : PickTone(mode, low, up, walk, ref r); _cellSemi[k] = walk; }
            for (int k = 0; k < other.Length; k++) { walk = PickTone(mode, low, up, walk, ref r); _tailSemi[k] = walk; }
            int split = r.Chance(0.6f) ? 4 : 5;                  // the answer leaves the figure here
            bool gallopBack = r.Chance(0.3f), breathe = r.Chance(0.4f);
            int turn = r.Int(4);
            for (int bar = 0; bar < 4; bar++)
            {
                int o = bar * 16;
                if (kind == RiffKind.Run)
                {
                    // one line of single notes, bass and guitars together: the first bar is drawn, the others follow it
                    if (bar == 0 || bar == 3)
                    {
                        int at = 0;
                        for (int e = bar == 0 ? 0 : 4; e < 8; e++)
                        {
                            bool home = e == 0 || (e == 4 && r.Chance(0.4f)) || r.Chance(0.22f);
                            at = home ? 0 : PickTone(mode, 0, 12, at, ref r);
                            _riffLine[bar * 8 + e] = e > 0 && r.Chance(0.2f) ? -1 : at;
                        }
                        if (bar == 3) for (int e = 0; e < 4; e++) _riffLine[24 + e] = _riffLine[e];
                    }
                    else for (int e = 0; e < 8; e++) _riffLine[bar * 8 + e] = bar == 1 && e >= split ? (r.Chance(0.15f) ? -1 : PickTone(mode, 0, 12, 5, ref r)) : _riffLine[e];
                    for (int e = 0; e < 8; e++)
                    {
                        int v = _riffLine[bar * 8 + e];
                        if (v < 0) continue;
                        int n = 1; while (e + n < 8 && _riffLine[bar * 8 + e + n] < 0) n++;
                        f.Set(o + e * 2, v == 0 && e % 2 == 1 ? Stroke.Mute : Stroke.Note, v, e % 2 == 0 ? 0.90f : 0.80f, e % 2 == 0 ? 0f : 0.10f, n * 2f - 0.15f);
                    }
                    continue;
                }
                // the hand that keeps time
                if (kind != RiffKind.Stomp)
                    for (int s = 0; s < 16; s++)
                    {
                        int q = s % 4;
                        if (q % 2 == 0) f.Set(o + s, Stroke.Mute, 0, q == 0 ? 0.82f : 0.70f, q == 0 ? 0f : 0.05f, kind == RiffKind.Gallop ? 1.5f : 1.7f);
                        else if (kind == RiffKind.Gallop && q == (gallopBack ? 1 : 3) && !(breathe && s > 12 && bar % 2 == 1)) f.Set(o + s, Stroke.Mute, 0, 0.62f, 0.44f, 0.95f);
                    }
                // the figure
                for (int e = 0; e < 8; e++)
                {
                    bool tail = (bar == 1 || bar == 3) && e >= split;
                    byte[] c = tail ? other : cell;
                    int k = Array.IndexOf(c, (byte)e);
                    if (k < 0) continue;
                    int semis = tail ? _tailSemi[k] : _cellSemi[k];
                    int next = 8; for (int n = e + 1; n < 8; n++) if (Array.IndexOf((bar == 1 || bar == 3) && n >= split ? other : cell, (byte)n) >= 0) { next = n; break; }
                    float len = kind == RiffKind.Stomp ? Math.Min((next - e) * 2f, 6f) - 0.3f : breathe && e == 0 && next > 1 ? 3.6f : 1.85f;
                    f.Set(o + e * 2, high ? Stroke.Note : Stroke.Chord, semis, e == 0 ? 0.96f : 0.90f, 0f, len);
                    if (len > 2f) for (int s = 1; s < len; s++) f.Drop(o + e * 2 + s);
                    else if (kind == RiffKind.Gallop) f.Drop(o + e * 2 + 1);
                }
                if (kind == RiffKind.Stomp)
                    for (int s = 6; s < 16; s++)
                    {
                        // muted strokes that run into the next hit
                        bool hit = s < 15 ? f.stroke[o + s] == Stroke.Rest && (f.Accent(o + s + 1) || (s % 2 == 0 && f.Accent(o + s + 2 > o + 15 ? o + 15 : o + s + 2))) : true;
                        bool busy = false; for (int b = 1; b < 6; b++) if (s - b >= 0 && f.stroke[o + s - b] == Stroke.Chord && f.len[o + s - b] > b) busy = true;
                        if (s >= 12 && !busy && f.stroke[o + s] == Stroke.Rest && (s % 2 == 0 || breathe)) f.Set(o + s, Stroke.Mute, 0, 0.72f, s % 2 == 0 ? 0.08f : 0.42f, 0.95f);
                        else if (hit && !busy && f.stroke[o + s] == Stroke.Rest) f.Set(o + s, Stroke.Mute, 0, 0.70f, s % 2 == 0 ? 0.08f : 0.44f, 0.95f);
                    }
            }
            if (kind == RiffKind.Stomp)
            {
                // in the thick of it the hand fills the holes with muted eighths
                float held = 0f;
                for (int s = 0; s < RiffGrid; s++)
                {
                    held -= 1f;
                    if (f.stroke[s] != Stroke.Rest) held = f.Accent(s) ? Math.Min(f.len[s], 3.7f) : 1f;
                    else if (s % 2 == 0 && held <= 0f) f.Set(s, Stroke.Mute, 0, s % 4 == 0 ? 0.74f : 0.66f, 0.54f, 1.6f);
                }
            }
            // the turnaround: how the four bars go back to their beginning
            int t0 = 48 + 8;
            if (turn == 0)
            {
                // four chords that walk home
                int at = PickTone(mode, 3, 10, 7, ref r);
                for (int k = 0; k < 4; k++) { f.Drop(t0 + k * 2 + 1); f.Set(t0 + k * 2, Stroke.Chord, at, 0.92f, 0f, 1.8f); at = at <= 1 ? 3 : Down(mode, at); }
            }
            else if (turn == 1)
            {
                // a run of single notes
                int at = PickTone(mode, 7, 12, 10, ref r);
                for (int k = 0; k < 4; k++) { f.Drop(t0 + k * 2 + 1); f.Set(t0 + k * 2, Stroke.Note, at, k % 2 == 0 ? 0.92f : 0.84f, 0f, 1.85f); at = r.Chance(0.8f) ? Down(mode, at) : 0; }
            }
            else if (turn == 2)
            {
                // one chord, a hole, and a push
                for (int s = 0; s < 8; s++) f.Drop(t0 + s);
                f.Set(t0, Stroke.Chord, PickTone(mode, 1, 10, -1, ref r), 0.96f, 0f, 3.6f);
                f.Set(t0 + 6, Stroke.Chord, PickTone(mode, 1, 10, -1, ref r), 0.90f, 0f, 1.8f);
            }
        }

        /// <summary>The next note of the scale below.</summary>
        private static int Down(ScoreScale mode, int semis)
        {
            int m = ModeMask(mode);
            for (int d = 1; d < 4; d++) if (((m >> Pc(semis - d)) & 1) != 0) return Math.Max(0, semis - d);
            return Math.Max(0, semis - 2);
        }

        private float JudgeRiff(Riff f, int index)
        {
            int accents = 0, kinds = 0, seen = 0, roots = 0, wide = 0, last = -1, n = 0, jumps = 0;
            for (int s = 0; s < RiffGrid; s++)
            {
                if (!f.Accent(s)) continue;
                int v = f.semi[s];
                accents++;
                if (v == 0) roots++; else if (((seen >> v) & 1) == 0) { seen |= 1 << v; kinds++; }
                if (last >= 0) { int d = Math.Abs(v - last); if (d > 7) wide++; if (d == 1 || d == 2 || d == 3 || d == 5) jumps++; }
                if (v != last) _riffLine[n++] = v;
                last = v;
            }
            float score = -0.55f * Math.Abs(kinds - (f.kind == RiffKind.Run || f.kind == RiffKind.Pedal ? 4.2f : 3.2f)) - 0.35f * wide + 0.10f * Math.Min(6, jumps);
            if (f.kind != RiffKind.Pedal) score -= 2.2f * Math.Abs(roots / (float)Math.Max(1, accents) - 0.42f);
            score -= 0.10f * Math.Abs(accents - (f.kind == RiffKind.Run ? 24f : f.kind == RiffKind.Stomp ? 12f : 13f));
            foreach (int[] known in KnownRiffs)
            {
                bool same = n >= known.Length;
                for (int i = 0; i < known.Length && same; i++) same = _riffLine[i] == known[i];
                if (same) score -= 8f;
            }
            // not the figure of another riff of this match
            for (int k = 0; k < index; k++)
            {
                int alike = 0; Riff o = _riffs[k];
                for (int s = 0; s < 32; s++) if (f.Accent(s) && o.Accent(s) && f.semi[s] == o.semi[s]) alike++;
                score -= 0.22f * alike;
            }
            return score;
        }

        /// <summary>The wide parts: ringing chords, or a chord on every eighth, always the chord of the moment with a few passing ones.</summary>
        private void MakeWide(Riff f, RiffKind kind, ScoreScale mode, ref ScoreRandom r)
        {
            f.Clear(); f.kind = kind;
            byte[] a = RingBars[r.Int(RingBars.Length)], b = RingBars[1 + r.Int(RingBars.Length - 1)], z = RingBars[5 + r.Int(2)];
            int pass = r.Chance(0.5f) ? PickTone(mode, 1, 10, 3, ref r) : 0;
            int hole = r.Chance(0.5f) ? 14 : r.Chance(0.5f) ? 6 : 99;
            for (int bar = 0; bar < 4; bar++)
            {
                int o = bar * 16;
                if (kind == RiffKind.Down)
                {
                    for (int s = 0; s < 16; s += 2)
                    {
                        if (s == hole && bar % 2 == 1) continue;
                        int semis = bar == 3 && s >= 12 ? pass : 0;
                        f.Set(o + s, Stroke.Chord, semis, s % 8 == 0 ? 0.96f : s % 4 == 0 ? 0.90f : 0.80f, s % 4 == 0 ? 0f : 0.20f, s + 2 == hole && bar % 2 == 1 ? 3.6f : 1.8f);
                    }
                    continue;
                }
                byte[] at = bar == 3 ? z : bar == 1 ? b : a;
                for (int k = 0; k < at.Length; k++)
                    f.Set(o + at[k], Stroke.Chord, bar % 2 == 1 && k == at.Length - 1 && at.Length > 1 ? pass : 0, k == 0 ? 0.96f : 0.88f, k == 0 ? 0f : 0.24f, (k + 1 < at.Length ? at[k + 1] : 16) - at[k]);
            }
        }

        // ---------------------------------------------------------------- playing

        /// <summary>The root of a chord on the neck: the tonic is the lowest string, everything else lies above it.</summary>
        private static int GuitarRoot(int tonic, in Chord c)
        {
            int n = Fold(tonic, 38, 49) + c.root;
            return c.root > 6 && n - 12 >= 38 ? n - 12 : n;
        }

        /// <summary>A step of the riff over another chord bends to the scale; fifth, octave and root never do.</summary>
        private static int RiffStep(ScoreScale mode, in Chord c, int semis)
        {
            int pc = Pc(semis);
            if (pc == 0 || c.root == 0 || pc == 7) return semis;
            return ScaleNear(mode, c, c.root + semis) - c.root;
        }

        private static bool Plays(BarPlan b, Riff f, int i) => f.stroke[i] != Stroke.Rest && b.EnergyAt(i & 15) >= f.need[i];

        private void WriteRiff(BarPlan b)
        {
            if ((_mask & ScoreLayer.Ostinato) == 0 || (b.parts & Part.Riff) == 0 || !b.floor) return;
            PhrasePlan p = b.phrase;
            Riff f = p.Half(b.inPhrase).riff;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 46);
            int from = (b.inPhrase & 3) * 16;
            int busy = 0;
            for (int s = 0; s < 16; s++)
            {
                float h1 = r.Bell(), h2 = r.Bell(), j1 = r.Bell(), j2 = r.Bell();
                int i = from + s;
                bool plays = Plays(b, f, i), strike = f.Wide && !plays && p.ChangesAt(b.inPhrase, s);
                float e = b.EnergyAt(s);
                bool quiet = e < 0.37f;
                Chord c = p.At(b.inPhrase, s);
                if (s >= b.fillStep && b.fill == Fill.Stop) continue;
                if (f.kind == RiffKind.Ring && e > 0.58f && (s & 1) == 0 && !(plays && s % 4 == 0))
                    // under the ringing chords a third guitar keeps the eighths
                    Add(ScoreLayer.Ostinato, Ins.GtrMute, At(b, s) + 0.003 * j2, 1.6 * StepSeconds(b), GuitarRoot(p.tonic, c), (s % 4 == 0 ? 0.66f : 0.58f) * b.gtrGain * (1f + 0.06f * h2), 0.30f, b.gtrCut);
                if (!plays && !strike)
                {
                    // without drums the hand keeps the eighths itself, very soft, in the holes of the riff
                    if (quiet && !f.Wide && (s & 1) == 0 && s >= busy)
                        Add(ScoreLayer.Ostinato, Ins.GtrMute, At(b, s) + 0.003 * j1, 1.5 * StepSeconds(b), GuitarRoot(p.tonic, c), (s % 4 == 0 ? 0.42f : 0.34f) * b.gtrGain * (1f + 0.08f * h1), -0.24f, Clamp01(b.gtrCut - 0.05f));
                    continue;
                }
                Stroke k = strike ? Stroke.Chord : f.stroke[i];
                int midi = GuitarRoot(p.tonic, c) + (strike ? 0 : RiffStep(p.mode, c, f.semi[i]));
                // a string sounds until the hand comes back to it
                int left = 1;
                while (s + left < 16 && !Plays(b, f, i + left) && !(f.Wide && p.ChangesAt(b.inPhrase, s + left))) left++;
                if (b.fill == Fill.Stop && s < b.fillStep) left = Math.Min(left, b.fillStep - s);
                float len = Math.Min(strike ? 16f : f.len[i], left);
                if (quiet && !f.Wide) len = Math.Min(len, 3.6f);
                busy = s + (int)Math.Ceiling(len);
                if (k == Stroke.Chord && e < 0.51f) k = Stroke.Note;        // one string where the band is still small
                if (b.dry > 0f && k == Stroke.Mute) len *= 1f - 0.3f * b.dry;
                Ins ins = k == Stroke.Mute ? Ins.GtrMute : k == Stroke.Note ? Ins.GtrNote : Ins.GtrChord;
                float v = (strike ? 0.92f : f.vel[i]) * (0.70f + 0.30f * e) * b.gtrGain, cut = Clamp01(b.gtrCut + (k == Stroke.Mute ? 0f : 0.03f));
                double at = At(b, s), step = StepSeconds(b);
                if (quiet)
                {
                    Add(ScoreLayer.Ostinato, ins, at + 0.003 * j1, len * step, midi, v * 0.74f * (1f + 0.06f * h1), -0.24f, cut);
                    continue;
                }
                // two takes: the right hand of the second one is never quite at the same place
                Add(ScoreLayer.Ostinato, ins, at + 0.0025 * j1, len * step, midi, v * (1f + 0.05f * h1), -0.84f, cut);
                Add(ScoreLayer.Ostinato, ins, at + 0.0035 + 0.0045 * j2, len * step, midi, v * (1f + 0.05f * h2), 0.84f, cut);
            }
        }
    }
}
