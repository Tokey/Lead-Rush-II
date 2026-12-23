using System;

namespace LR2.Score
{
    // Everything that repeats and moves the piece forward beside the guitars: picked bass, synth pulse, second muted guitar, clean guitar, drones.
    // The bass is picked and locks with the riff and the kick; the synth pulse keeps a cell for 4 or 8 bars and then changes by rule.
    public sealed partial class ScoreComposer
    {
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

        private const int BassesPerGroove = 2, OstinatosMade = 8, ArpsMade = 5;
        private readonly BassKind[] _basses = new BassKind[GroovesMade * BassesPerGroove];
        private readonly Figure[] _ostinatos = new Figure[OstinatosMade];
        private readonly Figure[] _arps = new Figure[ArpsMade];

        // which basses suit which riff (rows RiffKind, columns BassKind: eighths lock root gallop)
        private static readonly float[][] BassFit =
        {
            new[] { 1.4f, 1.4f, 0.5f, 0.3f },
            new[] { 0.9f, 1.4f, 0.3f, 2.0f },
            new[] { 2.0f, 0.5f, 0.6f, 0.2f },
            new[] { 0.5f, 2.4f, 0.7f, 0.1f },
            new[] { 0.6f, 2.4f, 0.1f, 0.0f }
        };

        private void PlanFigures(ref ScoreRandom r)
        {
            for (int g = 0; g < GroovesMade; g++)
            {
                BassKind first = BassKind.Count;
                for (int k = 0; k < BassesPerGroove; k++)
                {
                    for (int i = 0; i < (int)BassKind.Count; i++) _w[i] = (BassKind)i == first ? 0f : _style.basses[i] * BassFit[(int)_riffs[g].kind][i];
                    first = _basses[g * BassesPerGroove + k] = (BassKind)r.Pick(_w, (int)BassKind.Count);
                }
            }
            for (int i = 0; i < OstinatosMade; i++)
            {
                var kind = OstinatoKind.Eighths;
                for (int t = 0; t < 6; t++) { kind = (OstinatoKind)r.Pick(_style.ostinatos, (int)OstinatoKind.Count); if (i == 0 || kind != _ostinatos[i - 1].kind) break; }
                MakeOstinato(_ostinatos[i], kind, ref r); _ostinatos[i].id = i;
            }
            for (int i = 0; i < ArpsMade; i++) { MakeArp(_arps[i], ref r); _arps[i].id = i; }
        }

        // ---------------------------------------------------------------- bass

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

        private const float BassNeed = 0.35f;

        /// <summary>What the bass plays on one 16th: straight eighths that lean on the accents of the riff, the riff itself, long roots or the gallop.</summary>
        private static bool BassStroke(BassKind kind, Riff f, int i, out int semis, out float vel, out float need, out float len)
        {
            int s = i & 15, q = s & 3;
            semis = 0; vel = 0f; need = BassNeed; len = 1.8f;
            switch (kind)
            {
                case BassKind.Lock:
                    if (f.stroke[i] == Stroke.Rest) return false;
                    semis = f.semi[i]; vel = f.Accent(i) ? 0.95f : q == 0 ? 0.82f : 0.72f; need = Math.Max(BassNeed, f.need[i] + 0.06f); len = f.Accent(i) ? f.len[i] : Math.Min(1.6f, f.len[i]);
                    return true;
                case BassKind.Root:
                    if (s != 0 && !(f.Accent(i) && s >= 6 && q % 2 == 0)) return false;
                    semis = s == 0 ? 0 : f.semi[i]; vel = s == 0 ? 0.94f : 0.82f; need = s == 0 ? BassNeed - 0.05f : 0.42f; len = 15f;
                    return true;
                case BassKind.Gallop:
                    if (q == 1) return false;
                    vel = q == 0 ? 0.94f : q == 2 ? 0.76f : 0.70f; need = q == 3 ? 0.52f : BassNeed; len = q == 2 ? 0.95f : q == 3 ? 0.9f : 1.7f;
                    if (f.Accent(i)) semis = f.semi[i];
                    return true;
                default:
                    if (q % 2 != 0) return false;
                    vel = s % 8 == 0 ? 0.95f : q == 0 ? 0.86f : 0.76f; need = q == 0 ? BassNeed : BassNeed + 0.02f;
                    if (f.kind != RiffKind.Pedal && f.Accent(i)) { semis = f.semi[i]; vel = 0.94f; }
                    return true;
            }
        }

        private void WriteBass(BarPlan b)
        {
            if ((_mask & ScoreLayer.Bass) == 0) return;
            PhrasePlan p = b.phrase;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 40);
            if ((b.parts & Part.Sub) != 0) WriteSub(b);
            if (!(b.floor || b.quietBass) || (b.parts & Part.Bass) == 0 || b.tuneInBass) return;
            Half half = p.Half(b.inPhrase);
            Riff f = half.riff;
            BassKind kind = b.dead ? BassKind.Root : f.Wide && half.bass != BassKind.Gallop ? BassKind.Eighths : half.bass;
            int from = (b.inPhrase & 3) * 16;
            bool grit = (b.parts & Part.Grit) != 0;
            for (int s = 0; s < 16; s++)
            {
                float human = r.Bell(), jitter = r.Bell();
                if (!BassStroke(kind, f, from + s, out int semis, out float v, out float need, out float len)) continue;
                float e = b.EnergyAt(s), over = b.dead ? 0.2f : e + b.bassLift - need;
                if (over < 0f) continue;
                if (s >= b.fillStep && (b.fill == Fill.Stop || (b.fill == Fill.KickOut && s >= 12))) continue;
                Chord c = p.At(b.inPhrase, s), next = p.At(b.inPhrase, 16);
                int left = 1;
                while (s + left < 16 && !(BassStroke(kind, f, from + s + left, out _, out _, out float n, out _) && (b.dead || b.EnergyAt(s + left) + b.bassLift >= n))) left++;
                len = Math.Min(len, left);
                if (b.fill == Fill.Stop && s < b.fillStep) len = Math.Min(len, b.fillStep - s);
                if (b.dry > 0f && kind != BassKind.Root) len *= 1f - 0.30f * b.dry;
                // the riff stands on the root of the chord; a plain eighth may hold the pedal under it
                int bottom = Fold(p.tonic + (semis == 0 && kind == BassKind.Eighths ? c.bass : c.root), _style.rootLow, _style.rootLow + 11);
                int midi = bottom + RiffStep(p.mode, c, semis);
                // the last stroke of the bar steps to a new root
                if (s >= 14 && semis == 0 && kind != BassKind.Root && next.bass != c.bass && (b.inPhrase & 1) == 1)
                {
                    int to = Fold(p.tonic + next.bass, _style.rootLow, _style.rootLow + 11);
                    if (Math.Abs(to - bottom) > 2) midi = p.tonic + ScaleNear(p.mode, next, to - p.tonic + (to > bottom ? -2 : 2));
                }
                while (midi > 48) midi -= 12;
                bool held = len >= 5f;
                Ins ins = grit ? Ins.BassGrit : held ? Ins.BassSus : Ins.BassPluck;
                float cut = Clamp01(b.bassCut + (v >= 0.85f ? 0.05f : -0.02f) + 0.02f * human);
                v *= (0.68f + 0.34f * e) * Math.Min(1f, 0.78f + 3f * over) * (1f + 0.045f * human) * b.bassGain;
                Add(ScoreLayer.Bass, ins, At(b, s) + 0.0022 * jitter, len * StepSeconds(b), midi, v, 0f, cut);
            }
        }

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
                case OstinatoKind.Eighths:
                case OstinatoKind.Sixteenths:
                {
                    // the pulse of a machine: one note, straight, a few of them move
                    f.cell = r.Chance(0.6f) ? 16 : 32;
                    int by = kind == OstinatoKind.Eighths ? 2 : 1, every = r.Chance(0.5f) ? 8 : 4, n = shift;
                    for (int s = 0; s < f.cell; s += by)
                    {
                        bool a = s % every == every - 2 && s % 16 >= 6 || s % 16 == 0;
                        f.Set(s, a && s % 16 != 0 ? line[n++ % line.Length] : 0, a ? 0.84f : s % 4 == 0 ? 0.66f : s % 2 == 0 ? 0.56f : 0.44f, s % 2 == 0 ? 0.06f : 0.24f, by == 2 ? 1.4f : 0.8f, a);
                    }
                    break;
                }
                case OstinatoKind.Neighbour:
                {
                    // one note and the two beside it, in eighths
                    f.cell = 16;
                    int up = 1 + r.Int(3), down = 4 + r.Int(3);
                    for (int s = 0; s < 16; s += 2)
                    {
                        int d = s / 2 == up ? 1 : s / 2 == down ? -1 : 0;
                        f.Set(s, d, d != 0 ? 0.84f : s % 4 == 0 ? 0.68f : 0.56f, 0.08f, 1.5f, d != 0 || s == 0);
                    }
                    break;
                }
                case OstinatoKind.Octaves:
                {
                    f.cell = 16;
                    for (int s = 0; s < 16; s += 2)
                    {
                        bool high = s % 4 == 2;
                        f.Set(s, high ? (s >= 12 ? 4 : 7) : 0, high ? 0.78f : 0.70f, 0.08f, 1.3f, high || s == 0);
                    }
                    break;
                }
                default:
                {
                    // a line that comes down step by step, every tone against the pedal
                    f.cell = 32;
                    int top = 5 + r.Int(4);
                    for (int s = 0; s < 32; s += 2)
                    {
                        bool a = s % 8 == 0 || s % 8 == 6;
                        f.Set(s, a ? top - s / 8 : 0, a ? 0.82f : 0.54f, 0.08f, 1.4f, a);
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
                case 3: for (int s = 0; s < f.cell; s++) if (f.vel[s] <= 0f) f.Set(s, 0, 0.42f, s % 2 == 0 ? 0.20f : 0.40f, 0.8f, false); break;   // no holes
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

        /// <summary>The clean guitar: a broken open chord in eighths with one tone of the mode that does not belong, let ring; its echo does the rest.</summary>
        private void MakeArp(Figure f, ref ScoreRandom r)
        {
            f.Clear(); f.kind = OstinatoKind.Eighths;
            f.cell = r.Chance(0.5f) ? 16 : 32;
            sbyte[] hand = Hands[r.Int(Hands.Length)];
            int colour = r.Chance(0.5f) ? 5 : r.Chance(0.5f) ? 2 : 1, at = 1 + r.Int(6), skip = r.Chance(0.5f) ? 7 : 3;
            for (int s = 0; s < f.cell; s += 2)
            {
                int e = s / 2 % 8;
                bool answer = s >= 16;
                if (e == skip && r.Chance(0.6f)) continue;
                int d = e == at && !answer || e == ((at + 3) & 7) && answer ? colour : hand[(e + (answer ? 2 : 0)) & 7];
                f.Set(s, d, e == 0 ? 0.78f : e % 2 == 0 ? 0.64f : 0.54f, e % 2 == 0 ? 0.08f : 0.16f, 5.5f, e == 0);
            }
        }
        // steps of the scale above the root: root 0 and 7, fifth 4 and 11
        private static readonly sbyte[][] Hands =
        {
            new sbyte[] { 0, 4, 7, 11, 7, 4, 7, 4 }, new sbyte[] { 0, 7, 4, 7, 11, 7, 4, 7 }, new sbyte[] { 0, 4, 11, 7, 0, 4, 7, 4 }, new sbyte[] { 0, 7, 11, 4, 7, 11, 4, 7 }, new sbyte[] { 0, 4, 7, 4, 0, 11, 7, 4 }
        };

        /// <summary>Step of the scale the chord stands on, kept near the tonic so that the line does not jump with the chord.</summary>
        private static int RootDegree(ScoreScale mode, in Chord c)
        {
            int[] scale = Scales[(int)mode];
            int best = 0, d0 = 99;
            for (int i = 0; i < 7; i++) { int d = Distance(scale[i], c.root); if (d < d0) { d0 = d; best = i; } }
            return best > 3 ? best - 7 : best;
        }

        private readonly byte[] _ostHeard = new byte[OstinatosMade];

        /// <summary>The next line for the pulse: those heard least first, never the one that plays now.</summary>
        private int PickOstinato(int not, int kindNot)
        {
            for (int i = 0; i < OstinatosMade; i++) _w[i] = i == not || i == _ostA ? 0f : 1f / (1f + 1.2f * _ostHeard[i]) * ((int)_ostinatos[i].kind == kindNot ? 0.3f : 1f);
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
                double at = At(b, s) + 0.0032 * jitter;
                Add(ScoreLayer.Ostinato, ins, at, f.len[i] * StepSeconds(b), baseNote + semis, v, salt == 41 ? -0.18f : 0.22f, Clamp01(b.ostCut + (f.accent[i] ? 0.05f : -0.03f)));
            }
        }

        private void WriteArp(BarPlan b)
        {
            PhrasePlan p = b.phrase;
            Figure f = p.Half(b.inPhrase).arp;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 43);
            if (!b.floor && !b.quietPulse) return;
            int home = Fold(p.tonic, 47, 58);
            for (int s = 0; s < 16; s++)
            {
                float human = r.Bell(), jitter = r.Bell();
                int i = (b.inPhrase * 16 + s) % f.cell;
                float v = f.vel[i];
                if (v <= 0f) continue;
                float e = b.EnergyAt(s) + b.ostLift, over = e - f.need[i];
                if (over < 0f || (s >= b.fillStep && b.fill == Fill.Stop)) continue;
                Chord c = p.At(b.inPhrase, s);
                int semis = ScaleStep(p.mode, RootDegree(p.mode, c) + f.deg[i], c), midi = home + semis;
                while (midi > 76) midi -= 12;
                while (midi < 47) midi += 12;
                v *= (0.56f + 0.36f * e) * (1f + 0.06f * human) * b.ostGain;
                float sweep = (float)Math.Sin((b.inPhrase * 16 + s) * Math.PI / (p.bars * 16));
                Add(ScoreLayer.Ostinato, Ins.Arp, At(b, s) + 0.003 * jitter, f.len[i] * StepSeconds(b), midi, v, 0.34f, Clamp01(b.ostCut + 0.06f + 0.08f * sweep));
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
