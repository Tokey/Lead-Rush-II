using System;

namespace LR2.Score
{
    // Harmony of the live score: keys of the match, paths of chords through a weighted graph, voice leading.
    // A path is not walked at random: many are drawn from the graph, each is judged (where does it start, does it pull back to its start, does the
    // tension grow, does the bass move by step, has this match heard it already) and the best one is kept. All of it happens in Begin.
    public sealed partial class ScoreComposer
    {
        /// <summary>A chord, measured from the tonic of its phrase.</summary>
        internal struct Chord
        {
            public sbyte root;       // semitones above the tonic, 0..11
            public sbyte bass;       // the note under it: the root, an inversion or the held tonic
            public ushort mask;      // pitch classes above the tonic
            public byte type;        // row of ChordTones
            public float tension;    // 0 rest .. 1 pulls away
            public float light;      // -1 dark .. 1 open
            public bool Has(int semis) => ((mask >> Pc(semis)) & 1) != 0;
        }

        private enum CycleUse : byte { Main, Contrast, Light, Dark, Suspense, Break, Lift, Final }

        /// <summary>A path of chords over 4 or 8 bars, counted in half bars.</summary>
        private sealed class Cycle
        {
            public readonly Chord[] chord = new Chord[8];
            public readonly byte[] halves = new byte[8];
            public int count, total;
            public CycleUse use;
            public float light, score;
            public bool pedal;
            public int id, heard;
            public void CopyFrom(Cycle o)
            {
                Array.Copy(o.chord, chord, 8); Array.Copy(o.halves, halves, 8);
                count = o.count; total = o.total; use = o.use; light = o.light; score = o.score; pedal = o.pedal; id = o.id;
            }
            /// <summary>Chord that sounds in this half bar since the start of the phrase.</summary>
            public Chord At(int half)
            {
                int h = half % Math.Max(1, total);
                for (int i = 0; i < count; i++) { if (h < halves[i]) return chord[i]; h -= halves[i]; }
                return chord[0];
            }
        }

        private struct KeyStage { public int tonic; public ScoreScale mode; }

        private const int Stages = 8, CyclesPerStage = 14;
        private readonly KeyStage[] _keys = new KeyStage[Stages];
        private readonly Cycle[] _cycles = new Cycle[Stages * CyclesPerStage];
        private int _cyclesMade;
        private Cycle _tryCycle, _bestCycle;
        private readonly float[] _w = new float[16];

        internal static int Pc(int semis) { int m = semis % 12; return m < 0 ? m + 12 : m; }

        private static readonly int[][] Scales =
        {
            new[] { 0, 2, 3, 5, 7, 8, 10 },     // aeolian
            new[] { 0, 2, 3, 5, 7, 9, 10 },     // dorian
            new[] { 0, 1, 3, 5, 7, 8, 10 },     // phrygian
            new[] { 0, 2, 3, 5, 7, 8, 10 }      // harmonic: aeolian, with the leading tone only over its fifth chord
        };

        private static readonly int[][] ChordTones =
        {
            new[] { 0, 3, 7 },          // 0 minor
            new[] { 0, 3, 7, 10 },      // 1 minor seventh
            new[] { 0, 2, 3, 7 },       // 2 minor with ninth
            new[] { 0, 4, 7 },          // 3 major
            new[] { 0, 4, 7, 11 },      // 4 major seventh
            new[] { 0, 2, 4, 7 },       // 5 major with ninth
            new[] { 0, 2, 7 },          // 6 second instead of the third
            new[] { 0, 5, 7 },          // 7 fourth instead of the third
            new[] { 0, 7 },             // 8 open fifth
            new[] { 0, 3, 7, 9 },       // 9 minor sixth
            new[] { 0, 3, 6, 10 },      // 10 half diminished
            new[] { 0, 5, 7, 10 },      // 11 fourths with the flat seventh
            new[] { 0, 2, 7, 10 }       // 12 ninth and flat seventh without a third
        };
        // How often each type is taken where the mode allows it. Plain major triads are rare on purpose: the open ones keep the piece serious.
        private static readonly float[] TypeWeight = { 3.0f, 1.8f, 1.8f, 1.2f, 0.9f, 1.8f, 1.6f, 0.9f, 0.5f, 0.5f, 0.8f, 0.7f, 0.9f };

        // from, to, weight times ten; roots in semitones above the tonic
        private static readonly int[][] Edges =
        {
            new[] { 0,8,30, 0,10,24, 0,5,22, 0,3,14, 0,7,16, 0,2,4,  3,10,20, 3,5,15, 3,8,20, 3,0,10, 3,7,8,  5,0,20, 5,7,18, 5,10,14, 5,8,12, 5,3,10,
                    7,8,20, 7,0,22, 7,5,10, 7,10,6, 7,3,8,  8,10,24, 8,0,14, 8,5,14, 8,7,14, 8,3,8,  10,0,24, 10,8,14, 10,5,12, 10,3,10, 10,7,8,  2,7,20, 2,0,10, 2,5,6 },
            new[] { 0,5,30, 0,10,20, 0,2,16, 0,7,15, 0,3,15,  2,0,10, 2,5,12, 2,7,14, 2,3,14, 2,10,8,  3,5,20, 3,0,10, 3,10,15, 3,2,10,
                    5,0,20, 5,10,18, 5,7,10, 5,3,10, 5,2,6,  7,5,14, 7,0,20, 7,10,10, 7,3,10,  10,0,22, 10,5,15, 10,7,8, 10,3,12 },
            new[] { 0,1,30, 0,3,15, 0,10,15, 0,8,15, 0,5,10,  1,0,26, 1,3,18, 1,10,10, 1,8,8,  3,1,24, 3,0,10, 3,5,10, 3,8,8,
                    5,3,14, 5,0,12, 5,1,14, 5,8,8,  8,1,15, 8,10,14, 8,0,10, 8,5,8,  10,0,20, 10,1,10, 10,8,12, 10,3,8 },
            new[] { 0,8,26, 0,5,26, 0,10,12, 0,3,12, 0,7,18, 0,2,6,  3,8,20, 3,5,16, 3,7,10,  5,7,26, 5,0,14, 5,8,10,
                    7,0,34, 7,8,18, 7,5,6,  8,7,22, 8,5,16, 8,0,10, 8,2,6,  10,3,14, 10,0,14, 10,8,10,  2,7,24, 2,0,6 }
        };
        // by root above the tonic, one row per mode; -1 = no chord there
        private static readonly float[][] NodeTension =
        {
            new[] { 0f, -1f, .80f, .25f, -1f, .45f, -1f, .60f, .40f, -1f, .55f, -1f },
            new[] { 0f, -1f, .50f, .25f, -1f, .40f, -1f, .55f, -1f, -1f, .50f, -1f },
            new[] { 0f, .75f, -1f, .35f, -1f, .45f, -1f, -1f, .45f, -1f, .50f, -1f },
            new[] { 0f, -1f, .80f, .25f, -1f, .45f, -1f, .95f, .40f, -1f, .50f, -1f }
        };
        private static readonly float[][] NodeLight =
        {
            new[] { 0f, 0f, -.60f, .50f, 0f, -.30f, 0f, -.10f, .25f, 0f, .40f, 0f },
            new[] { .05f, 0f, .20f, .50f, 0f, .75f, 0f, 0f, 0f, 0f, .40f, 0f },
            new[] { -.20f, -.50f, 0f, .20f, 0f, -.40f, 0f, 0f, 0f, 0f, -.35f, 0f },
            new[] { -.05f, 0f, -.60f, .40f, 0f, -.35f, 0f, -.20f, .20f, 0f, .30f, 0f }
        };

        // half bars per chord, by use; the first number is the length of the cycle in half bars
        private static readonly byte[][] MainSteps =
        {
            new byte[] { 8, 4, 4 }, new byte[] { 8, 4, 2, 2 }, new byte[] { 8, 2, 2, 2, 2 }, new byte[] { 8, 6, 2 }, new byte[] { 8, 2, 2, 4 }, new byte[] { 8, 3, 3, 2 },
            new byte[] { 16, 8, 4, 4 }, new byte[] { 16, 4, 4, 4, 4 }, new byte[] { 16, 6, 6, 4 }, new byte[] { 16, 6, 2, 6, 2 }, new byte[] { 16, 8, 6, 2 }, new byte[] { 16, 4, 4, 6, 2 }
        };
        private static readonly byte[][] SlowSteps = { new byte[] { 16, 16 }, new byte[] { 16, 8, 8 }, new byte[] { 16, 12, 4 }, new byte[] { 16, 8, 4, 4 }, new byte[] { 8, 8 } };
        private static readonly byte[][] LiftSteps = { new byte[] { 8, 4, 4 }, new byte[] { 8, 2, 2, 2, 2 }, new byte[] { 8, 4, 2, 2 }, new byte[] { 8, 3, 3, 2 } };
        private static readonly byte[][] FinalSteps = { new byte[] { 8, 4, 4 }, new byte[] { 8, 2, 2, 2, 2 }, new byte[] { 8, 4, 2, 2 }, new byte[] { 16, 4, 4, 4, 4 }, new byte[] { 8, 2, 2, 4 } };

        // ---------------------------------------------------------------- plan of the match

        private void PlanHarmony(ref ScoreRandom r)
        {
            _keys[0].tonic = _style.rootLow + r.Int(12);
            _keys[0].mode = (ScoreScale)r.Pick(_style.modes, (int)ScoreScale.Count);
            for (int i = 1; i < Stages; i++)
            {
                // a real change of key: up a third, down a third, a fourth, a step; never back to where the piece was just before
                int best = 0; float bestW = -1f; ScoreScale mode = _keys[i - 1].mode;
                for (int t = 0; t < KeySteps.Length; t += 2)
                {
                    int to = Fold(_keys[i - 1].tonic + KeySteps[t], _style.rootLow, _style.rootLow + 11);
                    float w = KeySteps[t + 1] * (0.35f + r.Value);
                    for (int k = 0; k < i; k++) if (_keys[k].tonic == to) w *= k == i - 2 ? 0.1f : 0.5f;
                    if (w > bestW) { bestW = w; best = to; }
                }
                for (int t = 0; t < 4; t++)
                {
                    mode = (ScoreScale)r.Pick(_style.modes, (int)ScoreScale.Count);
                    if (mode != _keys[i - 1].mode || r.Chance(0.35f)) break;
                }
                _keys[i].tonic = best; _keys[i].mode = mode;
            }
            _cyclesMade = 0;
            for (int s = 0; s < Stages; s++)
            {
                float l = _style.light;
                MakeCycle(s, CycleUse.Main, l, ref r); MakeCycle(s, CycleUse.Main, l, ref r); MakeCycle(s, CycleUse.Main, l - 0.1f, ref r);
                MakeCycle(s, CycleUse.Contrast, l + 0.1f, ref r); MakeCycle(s, CycleUse.Contrast, l, ref r);
                MakeCycle(s, CycleUse.Light, 0.55f, ref r); MakeCycle(s, CycleUse.Light, 0.45f, ref r);
                MakeCycle(s, CycleUse.Dark, -0.55f, ref r); MakeCycle(s, CycleUse.Dark, -0.45f, ref r);
                MakeCycle(s, CycleUse.Suspense, l - 0.3f, ref r); MakeCycle(s, CycleUse.Break, l, ref r);
                MakeCycle(s, CycleUse.Lift, l, ref r); MakeCycle(s, CycleUse.Final, l, ref r); MakeCycle(s, CycleUse.Final, l, ref r);
            }
        }

        private static readonly int[] KeySteps = { 3, 30, -4, 22, 5, 22, 2, 16, -2, 14, 7, 8, 1, 7, -3, 8 };

        private void MakeCycle(int stage, CycleUse use, float light, ref ScoreRandom r)
        {
            ScoreScale mode = _keys[stage].mode;
            _bestCycle.score = -999f;
            for (int t = 0; t < 90; t++)
            {
                DrawCycle(_tryCycle, mode, use, light, ref r);
                _tryCycle.score = JudgeCycle(_tryCycle, stage, mode, use, light) + r.Value * 0.9f;
                if (_tryCycle.score > _bestCycle.score) _bestCycle.CopyFrom(_tryCycle);
            }
            int index = stage * CyclesPerStage + _cyclesMade % CyclesPerStage;
            Cycle c = _cycles[index];
            c.CopyFrom(_bestCycle); c.id = index; c.heard = 0;
            _cyclesMade++;
        }

        private void DrawCycle(Cycle c, ScoreScale mode, CycleUse use, float light, ref ScoreRandom r)
        {
            byte[][] steps = use == CycleUse.Suspense || use == CycleUse.Break ? SlowSteps : use == CycleUse.Lift ? LiftSteps : use == CycleUse.Final ? FinalSteps : MainSteps;
            byte[] step = steps[r.Int(steps.Length)];
            c.use = use; c.total = step[0]; c.count = step.Length - 1;
            for (int i = 0; i < c.count; i++) c.halves[i] = step[i + 1];

            int root = 0;
            if (use == CycleUse.Contrast || use == CycleUse.Lift || (use == CycleUse.Break && r.Chance(0.6f)))
            {
                // away from home: start on a chord that leads somewhere
                for (int i = 0; i < 12; i++) _w[i] = NodeTension[(int)mode][i] > 0f ? 1f - 0.6f * Math.Abs(NodeTension[(int)mode][i] - 0.42f) + 0.5f * light * NodeLight[(int)mode][i] : 0f;
                root = r.Pick(_w, 12);
            }
            c.pedal = r.Chance(use == CycleUse.Suspense ? 0.85f : use == CycleUse.Break ? 0.5f : use == CycleUse.Lift ? 0.25f : use == CycleUse.Contrast ? 0.2f : _style.pedal);
            float sum = 0f;
            for (int i = 0; i < c.count; i++)
            {
                if (i > 0) root = NextRoot(mode, root, light, ref r);
                c.chord[i] = MakeChord(mode, root, use, i == 0, ref r);
                if (c.pedal) c.chord[i].bass = 0;
                sum += c.chord[i].light * c.halves[i];
            }
            c.light = sum / Math.Max(1, c.total);
            if (!c.pedal)
            {
                // an inversion where it makes the bass walk
                for (int i = 1; i < c.count; i++)
                {
                    int from = c.chord[i - 1].bass, to = c.chord[i].root;
                    if (Distance(from, to) <= 2 || !r.Chance(0.35f)) continue;
                    int third = Pc(c.chord[i].root + (c.chord[i].Has(c.chord[i].root + 3) ? 3 : 4)), fifth = Pc(c.chord[i].root + 7);
                    if (c.chord[i].Has(third) && Distance(from, third) <= 2 && third != from) c.chord[i].bass = (sbyte)third;
                    else if (c.chord[i].Has(fifth) && Distance(from, fifth) <= 2 && fifth != from) c.chord[i].bass = (sbyte)fifth;
                }
            }
        }

        private int NextRoot(ScoreScale mode, int root, float light, ref ScoreRandom r)
        {
            int[] e = Edges[(int)mode];
            for (int i = 0; i < 12; i++) _w[i] = 0f;
            for (int i = 0; i < e.Length; i += 3)
                if (e[i] == root) _w[e[i + 1]] = e[i + 2] * (float)Math.Exp(1.7 * light * NodeLight[(int)mode][e[i + 1]]);
            return r.Pick(_w, 12);
        }

        private static float EdgeWeight(ScoreScale mode, int from, int to)
        {
            int[] e = Edges[(int)mode];
            for (int i = 0; i < e.Length; i += 3) if (e[i] == from && e[i + 1] == to) return e[i + 2] * 0.1f;
            return 0f;
        }

        private Chord MakeChord(ScoreScale mode, int root, CycleUse use, bool first, ref ScoreRandom r)
        {
            int scale = ModeMask(mode);
            if (mode == ScoreScale.Harmonic && root == 7) scale = scale & ~(1 << 10) | (1 << 11);
            for (int t = 0; t < ChordTones.Length; t++)
            {
                bool fits = true;
                foreach (int s in ChordTones[t]) if (((scale >> Pc(root + s)) & 1) == 0) { fits = false; break; }
                float w = fits ? TypeWeight[t] : 0f;
                if (use == CycleUse.Break || use == CycleUse.Suspense) w *= t == 2 || t == 5 || t == 6 || t == 12 || t == 11 ? 1.9f : t == 0 || t == 3 ? 0.6f : 1f;
                if (use == CycleUse.Final) w *= t == 0 || t == 8 || t == 6 || t == 3 ? 1.6f : 0.6f;
                if (first && root == 0 && (t == 7 || t == 11 || t == 8)) w *= 0.3f;
                _w2[t] = w;
            }
            int type = r.Pick(_w2, ChordTones.Length);
            var c = new Chord { root = (sbyte)root, bass = (sbyte)root, type = (byte)type, tension = Math.Max(0f, NodeTension[(int)mode][root]), light = NodeLight[(int)mode][root] };
            foreach (int s in ChordTones[type]) c.mask |= (ushort)(1 << Pc(root + s));
            if (type == 5 || type == 6 || type == 2) c.light += 0.08f;
            if (type == 7 || type == 11) c.tension += 0.1f;
            return c;
        }
        private readonly float[] _w2 = new float[16];

        /// <summary>What makes a path worth hearing for four minutes. Higher is better.</summary>
        private float JudgeCycle(Cycle c, int stage, ScoreScale mode, CycleUse use, float light)
        {
            float s = 0f;
            int n = c.count;
            // home, away, and a last chord that wants to go back
            if (n > 1)
            {
                float pull = EdgeWeight(mode, c.chord[n - 1].root, c.chord[0].root);
                s += Math.Min(1.4f, 0.6f * pull);
                if (c.chord[n - 1].root == c.chord[0].root) s -= 1.6f;
                s += 0.7f * (c.chord[n - 1].tension - c.chord[0].tension);
            }
            for (int i = 1; i < n; i++)
            {
                if (c.chord[i].root == c.chord[i - 1].root) s -= 2f;
                int common = BitCount(c.chord[i].mask & c.chord[i - 1].mask);
                s += common == 0 ? -0.6f : common == 1 ? 0.15f : 0.3f;
                int step = Distance(c.chord[i].bass, c.chord[i - 1].bass);
                if (!c.pedal) s += step <= 2 ? 0.35f : step == 5 ? 0.2f : 0f;
            }
            if (n >= 4 && c.chord[0].root == c.chord[2].root && c.chord[1].root == c.chord[3].root) s -= 1.2f;
            // the four chords that everybody knows are not our piece
            for (int rot = 0; rot < 4 && n == 4; rot++)
                foreach (int[] known in WellWorn)
                    if (c.chord[rot % 4].root == known[0] && c.chord[(rot + 1) % 4].root == known[1] && c.chord[(rot + 2) % 4].root == known[2] && c.chord[(rot + 3) % 4].root == known[3]) s -= rot == 0 ? 4f : 2.5f;
            // colour of the mode: dorian sixth, phrygian second, aeolian sixth
            int colour = mode == ScoreScale.Dorian ? 9 : mode == ScoreScale.Phrygian ? 1 : 8;
            bool has = false;
            for (int i = 0; i < n; i++) has |= c.chord[i].Has(colour);
            if (has) s += 0.7f;
            s -= (use == CycleUse.Light || use == CycleUse.Dark ? 3.2f : 1.6f) * Math.Abs(c.light - light);
            if (use == CycleUse.Lift || use == CycleUse.Final) s += 0.8f * c.chord[n - 1].tension;
            if (use == CycleUse.Lift && n > 1)
                for (int i = 1; i < n; i++) if (Pc(c.chord[i].bass - c.chord[i - 1].bass) <= 5 && c.chord[i].bass != c.chord[i - 1].bass) s += 0.3f;   // the bass climbs
            if (use == CycleUse.Break && c.chord[0].tension > 0.7f) s -= 0.8f;
            // not what this match already has
            int made = Math.Min(_cyclesMade, _cycles.Length);
            for (int k = Math.Max(0, made - CyclesPerStage * 2); k < made; k++)
            {
                Cycle o = _cycles[k];
                int same = 0, m = Math.Min(n, o.count);
                for (int i = 0; i < m; i++) if (o.chord[i].root == c.chord[i].root) same++;
                if (same == n && n == o.count) s -= k / CyclesPerStage == stage ? 2.2f : 1.0f;
                else if (same >= 2 && k / CyclesPerStage == stage) s -= 0.35f * same;
            }
            return s;
        }

        // i VI III VII; i VII VI VII; i VII VI v; i VI iv v; i III VII iv
        private static readonly int[][] WellWorn = { new[] { 0, 8, 3, 10 }, new[] { 0, 10, 8, 10 }, new[] { 0, 10, 8, 7 }, new[] { 0, 8, 5, 7 }, new[] { 0, 3, 10, 5 } };

        private static int ModeMask(ScoreScale mode) { int m = 0; foreach (int s in Scales[(int)mode]) m |= 1 << s; return m; }
        private static int BitCount(int v) { int n = 0; while (v != 0) { v &= v - 1; n++; } return n; }
        /// <summary>Shortest way between two pitch classes, 0..6.</summary>
        private static int Distance(int a, int b) { int d = Pc(a - b); return d > 6 ? 12 - d : d; }
        private static int Fold(int midi, int low, int high) { while (midi < low) midi += 12; while (midi > high) midi -= 12; return midi; }
        private static float FoldF(float midi, float low, float high)
        {
            if (high - low < 12f) high = low + 12f;
            while (midi < low) midi += 12f;
            while (midi > high) midi -= 12f;
            return midi;
        }

        // ---------------------------------------------------------------- choice of a path for the next phrase

        private Cycle PickCycle(CycleUse use, float wantLight, ref ScoreRandom r)
        {
            int first = _stage * CyclesPerStage;
            Cycle best = null; float bestS = -999f;
            for (int i = 0; i < CyclesPerStage; i++)
            {
                Cycle c = _cycles[first + i];
                float s;
                if (c.use == use) s = 1.0f;
                else if ((use == CycleUse.Main || use == CycleUse.Contrast) && (c.use == CycleUse.Main || c.use == CycleUse.Contrast || c.use == CycleUse.Light || c.use == CycleUse.Dark)) s = 0.25f;
                else continue;
                s -= 1.1f * Math.Abs(c.light - wantLight);
                s -= 0.22f * c.heard;
                if (c == _lastCycle) s -= 0.25f;
                s += 0.5f * r.Value;
                if (s > bestS) { bestS = s; best = c; }
            }
            return best ?? _cycles[first];
        }
        private Cycle _lastCycle;

        // ---------------------------------------------------------------- scale and voices

        /// <summary>Semitones above the tonic of a step of the scale; 7 steps are an octave, negative steps go down. Over a chord with a borrowed tone the scale bends to it.</summary>
        private static int ScaleStep(ScoreScale mode, int degree, in Chord c)
        {
            int oct = degree >= 0 ? degree / 7 : -((6 - degree) / 7);
            int s = Scales[(int)mode][degree - oct * 7];
            if (mode == ScoreScale.Harmonic && s == 10 && c.Has(11) && !c.Has(10)) s = 11;
            return s + 12 * oct;
        }

        /// <summary>The nearest tone of the chord to a note (semitones above the tonic); ties go to the side given.</summary>
        private static int NearestTone(in Chord c, int semis, int side)
        {
            for (int d = 0; d < 12; d++)
            {
                if (c.Has(semis + (side >= 0 ? d : -d))) return semis + (side >= 0 ? d : -d);
                if (c.Has(semis + (side >= 0 ? -d : d))) return semis + (side >= 0 ? -d : d);
            }
            return semis;
        }

        /// <summary>True when the note lies a semitone beside a tone of the chord without being one itself.</summary>
        private static bool Rubs(in Chord c, int semis) => !c.Has(semis) && (c.Has(semis + 1) || c.Has(semis - 1));

        private readonly int[] _cand = new int[4 * 12];
        private readonly int[] _candN = new int[4];

        /// <summary>
        /// Four voices for the chord, as near as possible to the four before: common tones stay, no voice jumps or crosses, nothing rubs, low voices are kept apart.
        /// </summary>
        private void Lead(in Chord c, int tonic, int low, int high, sbyte[] v, int from, int to)
        {
            // candidates of each voice: chord tones within a third of its last place (wider when it has none)
            for (int k = 0; k < 4; k++)
            {
                int n = 0;
                int last = v[from + k];
                if (last <= 0) last = low + (high - low) * (1 + 2 * k) / 8;
                for (int reach = 4; reach <= 9 && n == 0; reach += 5)
                    for (int p = Math.Max(low, last - reach); p <= Math.Min(high, last + reach) && n < 12; p++)
                        if (c.Has(p - tonic)) _cand[k * 12 + n++] = p;
                if (n == 0) { int p = Math.Min(high, Math.Max(low, last)); _cand[k * 12] = tonic + NearestTone(c, p - tonic, 1); n = 1; }
                _candN[k] = n;
            }
            int bestCost = int.MaxValue, b0 = 0, b1 = 0, b2 = 0, b3 = 0;
            int tones = BitCount(c.mask);
            for (int i0 = 0; i0 < _candN[0]; i0++)
                for (int i1 = 0; i1 < _candN[1]; i1++)
                    for (int i2 = 0; i2 < _candN[2]; i2++)
                        for (int i3 = 0; i3 < _candN[3]; i3++)
                        {
                            int p0 = _cand[i0], p1 = _cand[12 + i1], p2 = _cand[24 + i2], p3 = _cand[36 + i3];
                            if (p1 <= p0 || p2 <= p1 || p3 <= p2) continue;
                            int cost = 0;
                            cost += Move(p0, v[from]) + Move(p1, v[from + 1]) + Move(p2, v[from + 2]) + Move(p3, v[from + 3]);
                            cost += Gap(p0, p1) + Gap(p1, p2) + Gap(p2, p3);
                            int mask = 1 << Pc(p0 - tonic) | 1 << Pc(p1 - tonic) | 1 << Pc(p2 - tonic) | 1 << Pc(p3 - tonic);
                            cost += 14 * (Math.Min(4, tones) - BitCount(mask));
                            cost += Ninth(p0, p2) + Ninth(p0, p3) + Ninth(p1, p2) + Ninth(p1, p3) + Ninth(p0, p1) + Ninth(p2, p3);
                            if (p3 - p0 > 24) cost += 6;
                            if (p3 - p0 < 9) cost += 8;
                            if (cost < bestCost) { bestCost = cost; b0 = p0; b1 = p1; b2 = p2; b3 = p3; }
                        }
            if (bestCost == int.MaxValue)
            {
                b0 = tonic + NearestTone(c, low + 2 - tonic, 1); b1 = tonic + NearestTone(c, b0 + 5 - tonic, 1); b2 = tonic + NearestTone(c, b1 + 4 - tonic, 1); b3 = tonic + NearestTone(c, b2 + 4 - tonic, 1);
            }
            v[to] = (sbyte)b0; v[to + 1] = (sbyte)b1; v[to + 2] = (sbyte)b2; v[to + 3] = (sbyte)b3;
        }

        private static int Move(int p, int last) { if (last <= 0) return 0; int d = Math.Abs(p - last); return d == 0 ? -2 : d <= 2 ? d : d * 2; }
        /// <summary>A minor ninth between two voices is the one wide interval that sounds like a mistake.</summary>
        private static int Ninth(int low, int high) => high - low == 13 ? 16 : 0;
        private static int Gap(int low, int high)
        {
            int d = high - low;
            if (d == 1) return 30;
            if (d == 2) return low < 55 ? 10 : 3;
            if (d <= 4) return low < 50 ? 8 : 0;
            return d > 12 ? 6 : 0;
        }

        private readonly int[] _used = new int[16];
        private readonly int[] _padNote = new int[6];
        private int _usedN;

        /// <summary>True when a note lies a semitone or a minor ninth beside one that is there already.</summary>
        private bool Grates(int midi)
        {
            for (int i = 0; i < _usedN; i++) { int d = Math.Abs(midi - _used[i]); if (d == 1 || d == 13) return true; }
            return false;
        }

        /// <summary>The octave inside a range in which a note does not grate with what is there already; 0 when there is none.</summary>
        private int Settle(int midi, int low, int high, bool twice)
        {
            while (midi > high) midi -= 12;
            while (midi < low) midi += 12;
            for (int t = 0; t < 3; t++)
            {
                int m = t == 0 ? midi : t == 1 ? midi + 12 : midi - 12;
                if (m < low || m > high || Grates(m)) continue;
                bool there = false;
                for (int i = 0; i < _usedN; i++) there |= _used[i] == m;
                if (there && !twice) continue;
                if (_usedN < _used.Length) _used[_usedN++] = m;
                return m;
            }
            return 0;
        }

        /// <summary>The notes of the pads in a half bar as they will sound: up to three of the dark one, then up to three of the warm one (0 = none).</summary>
        private void PadVoices(PhrasePlan p, int slot, Part parts)
        {
            _usedN = 0;
            for (int k = 0; k < 3; k++) _padNote[k] = (parts & Part.PadDark) == 0 ? 0 : Settle(p.pad[slot * 4 + 4 + k], 43, 64, false);
            for (int k = 0; k < 3; k++) _padNote[3 + k] = (parts & Part.PadWarm) == 0 ? 0 : Settle(p.pad[slot * 4 + 5 + k], 52, 76, true);
        }
    }
}
