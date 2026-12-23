using System;

namespace LR2.Score
{
    // The tune of the match: a motif of 3 to 7 notes, invented by rules (singable: mostly steps, one leap that is answered, one high point;
    // serious: minor colours, a long note, no fanfare, no scale exercise) and then worked on: stated, answered, sequenced, broken up, turned over,
    // stretched, doubled in octaves, given to the bass.
    public sealed partial class ScoreComposer
    {
        private sealed class Motif
        {
            public readonly sbyte[] deg = new sbyte[8];     // steps of the scale above the tonic
            public readonly short[] pos = new short[8], len = new short[8];     // in 16ths
            public int count, span;
            public float score;
            public void CopyFrom(Motif o) { Array.Copy(o.deg, deg, 8); Array.Copy(o.pos, pos, 8); Array.Copy(o.len, len, 8); count = o.count; span = o.span; score = o.score; }
        }

        private enum Voice : byte { LeadA, LeadB, Brass, Strings, BassTune, OstB }

        private struct TuneNote
        {
            public short at;            // 16ths since the start of the phrase
            public float len;           // 16ths
            public float midi, vel, need, cut, slide, attack, pan;
            public Voice voice;
        }

        private enum LeadForm : byte { Rest, Hint, Statement, Sequence, Fragment, Augment, BassTune, Octaves, Call, Invert, Counter, Count }

        private readonly Motif _motif = new Motif(), _motif2 = new Motif();
        private readonly Motif _tryMotif = new Motif();
        private readonly int[] _formHeard = new int[(int)LeadForm.Count];

        private static readonly short[] NoteLens = { 2, 3, 4, 6, 8, 12 };
        private static readonly float[] NoteLenWeight = { 2.6f, 2.4f, 2.4f, 2.6f, 2.0f, 0.8f };
        private static readonly short[] StartAt = { 0, 2, 4, 3, 6 };
        private static readonly float[] StartWeight = { 3f, 1.6f, 1.2f, 0.7f, 0.7f };

        // heads of tunes that everybody knows, as semitone steps: the motif may not begin like one of them
        private static readonly int[][] KnownHeads =
        {
            new[] { -1, 1, -3 }, new[] { 0, 0, -4 }, new[] { 3, 2, -5 }, new[] { 3, 2, 1 }, new[] { 0, 3, -3 }, new[] { -7, 3, 2 }, new[] { 0, 0, 0, -4 }, new[] { -2, 2, -2 }, new[] { 1, -1, 1 }, new[] { 3, -3, 0 },
            new[] { 7, -2, -2 }, new[] { 2, 1, 2 }, new[] { 1, 1, -1 }
        };

        private void PlanMotifs(ref ScoreRandom r)
        {
            InventMotif(_motif, _keys[0].mode, _style.motifColour, r.Chance(0.62f) ? 32 : 16, 4 + r.Int(3), ref r);
            InventMotif(_motif2, _keys[0].mode, _style.motifColour, 16, 3 + r.Int(2), ref r);
            Array.Clear(_formHeard, 0, _formHeard.Length);
        }

        // The shape is drawn before the notes, so that two matches do not end at the same best tune: where it starts, which leap it has and where, which way it leans.
        private static readonly sbyte[] FirstTone = { 0, 4, 2, -3, 6, 1, 3 };
        private static readonly float[] FirstToneWeight = { 3.4f, 2.0f, 1.8f, 1.2f, 0.7f, 0.5f, 0.5f };
        private static readonly sbyte[] LeapBy = { 0, 3, 4, 5, -3, -4, -5, 2, -2 };
        private static readonly float[] LeapWeight = { 1.4f, 1.6f, 1.3f, 0.7f, 1.6f, 1.2f, 0.5f, 1.0f, 1.0f };

        private void InventMotif(Motif m, ScoreScale mode, int colour, int span, int wanted, ref ScoreRandom r)
        {
            m.score = -999f;
            int first = FirstTone[r.Pick(FirstToneWeight, FirstTone.Length)], leap = LeapBy[r.Pick(LeapWeight, LeapBy.Length)], leapAt = 1 + r.Int(Math.Max(1, wanted - 1));
            float lean = r.Range(-0.24f, 0.24f);
            int start = StartAt[r.Pick(StartWeight, StartAt.Length)];
            for (int t = 0; t < 260; t++)
            {
                DrawMotif(_tryMotif, span, wanted, first, leap, leapAt, lean, start, ref r);
                _tryMotif.score = JudgeMotif(_tryMotif, mode, colour) + 1.2f * r.Value;
                if (_tryMotif.score > m.score) m.CopyFrom(_tryMotif);
            }
        }

        private void DrawMotif(Motif m, int span, int wanted, int first, int leap, int leapAt, float lean, int start, ref ScoreRandom r)
        {
            m.span = span; m.count = 0;
            int at = start, deg = first;
            int last = 0;
            while (m.count < wanted && at < span - 1)
            {
                int len = NoteLens[r.Pick(NoteLenWeight, NoteLens.Length)];
                if (span == 16 && len > 6) len = 4;
                if (m.count == wanted - 1) len = Math.Max(len, span == 32 ? 8 : 5);
                len = Math.Min(len, span - at);
                m.deg[m.count] = (sbyte)deg; m.pos[m.count] = (short)at; m.len[m.count] = (short)len; m.count++;
                at += len;
                int step;
                float v = r.Value + lean;
                if (m.count == leapAt && leap != 0) step = leap;
                else if (Math.Abs(last) >= 3 && r.Chance(0.75f)) step = last > 0 ? (r.Chance(0.75f) ? -1 : -2) : r.Chance(0.75f) ? 1 : 2;      // a leap is answered
                else step = v < 0.08f ? -2 : v < 0.45f ? -1 : v < 0.55f ? 0 : v < 0.92f ? 1 : 2;
                deg += step; last = step;
                if (deg > 9) deg -= 4;
                if (deg < -4) deg += 4;
            }
        }

        private static float JudgeMotif(Motif m, ScoreScale mode, int colour)
        {
            int n = m.count;
            if (n < 3) return -99f;
            float s = 0f;
            int[] scale = Scales[(int)mode];
            int min = 99, max = -99, top = 0, steps = 0, leaps = 0, repeats = 0, sync = 0, shorts = 0, run = 0, runMax = 0, equal = 1, equalMax = 1, longest = 0;
            bool hasColour = false;
            for (int i = 0; i < n; i++)
            {
                int p = Semi(scale, m.deg[i]);
                if (p < min) min = p;
                if (p > max) { max = p; top = i; }
                if (Pc(p) == colour) hasColour = true;
                if (m.pos[i] % 4 != 0) sync++;
                if (m.len[i] <= 2) shorts++;
                if (m.len[i] > m.len[longest]) longest = i;
                if (i == 0) continue;
                int d = m.deg[i] - m.deg[i - 1], semi = p - Semi(scale, m.deg[i - 1]);
                int a = Math.Abs(semi);
                if (d == 0) repeats++; else if (Math.Abs(d) == 1) steps++; else if (Math.Abs(d) >= 3) leaps++;
                if (a == 6 || a == 11 || a > 12) s -= 1.6f;
                if (a == 10) s -= 0.6f;
                if (i > 1)
                {
                    int d0 = m.deg[i - 1] - m.deg[i - 2];
                    run = Math.Sign(d) == Math.Sign(d0) && Math.Abs(d) == 1 && Math.Abs(d0) == 1 ? run + 1 : 0;
                    runMax = Math.Max(runMax, run);
                    // a plain broken triad is a bugle call
                    if (Math.Abs(d) == 2 && Math.Abs(d0) == 2 && Math.Sign(d) == Math.Sign(d0)) s -= 1.8f;
                    if (Math.Abs(d0) >= 3) s += Math.Sign(d) == -Math.Sign(d0) && Math.Abs(d) <= 2 ? 0.8f : -0.9f;
                }
                equal = m.len[i] == m.len[i - 1] ? equal + 1 : 1; equalMax = Math.Max(equalMax, equal);
            }
            int range = max - min;
            s -= range < 5 ? 1.4f : range > 13 ? 1.4f : 0f;
            s += steps >= 1 ? 0.5f : -1f;
            s -= 1.6f * Math.Abs(steps / (float)(n - 1) - 0.58f);
            s += leaps == 1 ? 0.5f : leaps == 0 ? 0f : -0.7f * (leaps - 1);
            s -= repeats > 1 ? 0.9f * (repeats - 1) : 0f;
            s -= runMax >= 2 ? 1.2f * (runMax - 1) : 0f;
            s += hasColour ? 0.8f : -0.2f;
            // one high point, not at the very start, best after the middle
            float when = m.pos[top] / (float)m.span;
            s += when > 0.12f && when < 0.8f ? 0.6f : -0.3f;
            int tops = 0; for (int i = 0; i < n; i++) if (Semi(scale, m.deg[i]) == max) tops++;
            if (tops > 1) s -= 0.5f;
            // it ends where the ear can rest, or on a tone that asks
            int end = Pc(Semi(scale, m.deg[n - 1]));
            s += end == 0 || end == 7 ? 0.7f : end == 3 || end == 2 || end == 10 ? 0.4f : -0.4f;
            // rhythm: some of it against the beat, one long note, not all alike, room to breathe at the end
            s += sync == 0 ? -1.4f : sync <= 3 ? 0.6f : -0.2f;
            s -= equalMax >= 4 ? 1.2f : equalMax == 3 ? 0.4f : 0f;
            s -= shorts > 2 ? 0.8f * (shorts - 2) : 0f;
            s += m.len[longest] >= 6 ? 0.7f : -0.6f;
            if (longest == n - 1) s += 0.3f;
            int stop = m.pos[n - 1] + m.len[n - 1];
            s += stop <= m.span - 2 ? 0.4f : 0f;
            if (stop < m.span * 0.55f) s -= 0.6f;
            foreach (int[] head in KnownHeads)
            {
                if (n <= head.Length) continue;
                bool same = true;
                for (int i = 0; i < head.Length && same; i++) same = Semi(scale, m.deg[i + 1]) - Semi(scale, m.deg[i]) == head[i];
                if (same) s -= 6f;
            }
            return s;
        }

        private static int Semi(int[] scale, int degree) { int oct = degree >= 0 ? degree / 7 : -((6 - degree) / 7); return scale[degree - oct * 7] + 12 * oct; }

        // ---------------------------------------------------------------- the motif in a phrase

        private const int TuneMax = 160;

        private struct Setting
        {
            public Voice voice;
            public int low;             // the tonic lies in the octave above this note
            public int up;              // steps of the scale (sequence)
            public int climb;           // steps a run of kills lifts the line, after the octave was chosen
            public float stretch;       // 2 = twice as slow
            public float vel, need, cut;
            public bool upside;         // inversion
            public int first, notes;    // which notes of the motif (notes 0 = all)
            public bool close;          // ends on the tonic
            public int top;             // highest midi note
            public int mean;            // the line lies around this note or higher (0 = where the tonic puts it)
            public float pan;
        }

        private void Place(PhrasePlan p, Motif m, int at, in Setting how, ref ScoreRandom r)
        {
            int end = p.bars * 16;
            int first = how.first, n = how.notes > 0 ? Math.Min(m.count, first + how.notes) : m.count;
            float stretch = how.stretch <= 0f ? 1f : how.stretch;
            int origin = first > 0 ? m.pos[first] : 0;
            int up = BestShift(p, m, at, how, first, n, origin, stretch), flat = up - how.climb;
            int tonic = Fold(p.tonic, how.low, how.low + 11);
            // the whole line goes down an octave rather than breaking when it is too high
            int high = -99, sum = 0;
            for (int i = first; i < n; i++) { int note = tonic + ScaleStep(p.mode, Turn(m.deg[i], how.upside) + flat, p.AtStep(0)); high = Math.Max(high, note); sum += note; }
            float mean = sum / (float)Math.Max(1, n - first);
            while (how.mean > 0 && mean < how.mean && high + 12 <= how.top) { tonic += 12; high += 12; mean += 12f; }
            while (how.top > 0 && high > how.top) { tonic -= 12; high -= 12; }
            if (high + how.climb * 2 > 86) tonic -= 12;
            int before = -99;
            for (int i = first; i < n; i++)
            {
                int pos = at + (int)Math.Round((m.pos[i] - origin) * stretch);
                if (pos >= end - 1) break;
                float len = m.len[i] * stretch;
                Chord c = p.AtStep(pos);
                int deg = Turn(m.deg[i], how.upside) + up;
                int semis = ScaleStep(p.mode, deg, c);
                bool heavy = len >= 4f || pos % 8 == 0;
                if (how.close && i == n - 1) semis = NearestTone(new Chord { mask = 1 }, semis, -1);
                if (heavy && Rubs(c, semis)) semis = NearestTone(c, semis, before == -99 || tonic + semis >= before ? 1 : -1);
                if (tonic + semis == before && heavy && i > first && m.deg[i] != m.deg[i - 1]) semis = tonic + semis > 0 ? NearestTone(c, semis + Math.Sign(m.deg[i] - m.deg[i - 1]) * 2, Math.Sign(m.deg[i] - m.deg[i - 1])) : semis;
                if (i == n - 1) len = Math.Max(len, 6f * Math.Min(1.5f, stretch));
                len = Math.Min(len, end - pos);
                bool strong = pos % 4 == 0;
                float v = how.vel * (i == first ? 1f : len >= 6f ? 1.02f : strong ? 0.95f : 0.86f);
                AddTune(p, new TuneNote { at = (short)pos, len = len * 0.96f, midi = tonic + semis, vel = v, need = how.need, cut = how.cut, voice = how.voice, pan = how.pan });
                before = tonic + semis;
            }
        }

        private static int Turn(int deg, bool upside) => upside ? 4 - deg : deg;

        /// <summary>The shift nearest to the one asked for at which the long notes sit in the chords.</summary>
        private int BestShift(PhrasePlan p, Motif m, int at, in Setting how, int first, int n, int origin, float stretch)
        {
            int want = how.up + how.climb, best = want; float bestCost = 99f;
            for (int k = 0; k < 5; k++)
            {
                int up = want + (k == 0 ? 0 : k == 1 ? 1 : k == 2 ? -1 : k == 3 ? 2 : -2);
                float cost = 0.45f * Math.Abs(up - want), all = 0f;
                for (int i = first; i < n; i++)
                {
                    int pos = at + (int)((m.pos[i] - origin) * stretch);
                    Chord c = p.AtStep(Math.Min(pos, p.bars * 16 - 1));
                    int semis = ScaleStep(p.mode, Turn(m.deg[i], how.upside) + up, c);
                    float w = m.len[i];
                    all += w;
                    cost += w / 8f * (Rubs(c, semis) ? 1f : c.Has(semis) ? 0f : 0.3f);
                }
                if (cost < bestCost) { bestCost = cost; best = up; }
            }
            return best;
        }

        private static void AddTune(PhrasePlan p, in TuneNote t) { if (p.tunes < p.tune.Length && t.at >= 0) p.tune[p.tunes++] = t; }

        /// <summary>Writes the tune of a phrase in the form chosen. All notes know how much energy they need, so a tune can fall silent when the fight does.</summary>
        private void PlanLead(PhrasePlan p, LeadForm form, float energy, ref ScoreRandom r)
        {
            p.tunes = 0; p.form = form; p.tuneInBass = 0;
            _formHeard[(int)form]++;
            int steps = p.bars * 16, low = 57 + _style.leadShift - (int)(4f * _dark), climb = _climb;
            bool odd = (_formHeard[(int)form] & 1) == 0;
            Voice a = odd ? Voice.LeadB : Voice.LeadA;
            var how = new Setting { voice = a, low = low, climb = ClimbSteps(climb), stretch = 1f, vel = 0.80f, need = 0.30f, cut = 0.80f, top = 76, mean = 61 + _style.leadShift };
            switch (form)
            {
                case LeadForm.Hint:
                    how.voice = odd ? Voice.Strings : Voice.LeadB; how.vel = 0.52f; how.need = 0f; how.cut = 0.60f; how.notes = 2 + r.Int(2); how.up = 0;
                    Place(p, _motif, 16 * (p.bars >= 8 ? 2 : 1), how, ref r);
                    if (p.bars >= 8) { how.up = 1; how.notes = Math.Min(_motif.count, how.notes + 1); Place(p, _motif, 16 * 6, how, ref r); }
                    break;
                case LeadForm.Statement:
                    Place(p, _motif, 0, how, ref r);
                    if (_motif.span == 16 && steps >= 64) { Setting h = how; h.up += 1; Place(p, _motif, 32, h, ref r); }
                    if (steps >= 128)
                    {
                        Setting h = how; h.close = true; h.up += _motif.span == 16 ? 2 : r.Chance(0.5f) ? 2 : -1;
                        Place(p, _motif, 64, h, ref r);
                        if (_motif.span == 16) { h.up = how.up; Place(p, _motif, 96, h, ref r); }
                    }
                    break;
                case LeadForm.Sequence:
                {
                    int dir = r.Chance(0.72f) ? 1 : -1, by = r.Chance(0.6f) ? 1 : 2, k = 0;
                    for (int at = 0; at < steps - 16; at += Math.Max(16, _motif.span), k++)
                    {
                        Setting h = how; h.up += dir * by * k; h.vel += 0.03f * k;
                        if (k == 3) h.close = true;
                        Place(p, _motif, at, h, ref r);
                    }
                    break;
                }
                case LeadForm.Fragment:
                {
                    int notes = Math.Min(3, _motif.count - 1), each = 16, k = 0;
                    how.notes = notes;
                    for (int at = r.Chance(0.5f) ? 0 : 2; at < steps - 4; at += each, k++)
                    {
                        if (at >= steps / 2 && each == 16) { each = 8; }
                        if (each == 16 && k % 4 == 3 && r.Chance(0.6f)) continue;      // a hole keeps it from being a machine
                        Setting h = how; h.up += (k % 4 == 1 ? 1 : k % 4 == 2 ? 2 : 0) + (at >= steps / 2 ? 1 : 0); h.vel *= each == 8 ? 0.90f : 1f;
                        Place(p, _motif, at, h, ref r);
                    }
                    break;
                }
                case LeadForm.Augment:
                    how.voice = _style.brass >= _style.strings && energy > 0.5f || (odd && energy > 0.55f) ? Voice.Brass : Voice.Strings;
                    how.mean = 0; how.climb = Math.Min(2, how.climb); how.low = how.voice == Voice.Brass ? 46 : 58; how.stretch = steps / (float)_motif.span >= 4f ? 4f : 2f; how.vel = 0.78f; how.need = 0.10f; how.top = how.voice == Voice.Brass ? 67 : 79; how.up = 0;
                    if (_motif.span * how.stretch > steps) how.stretch = steps / (float)_motif.span;
                    Place(p, _motif, 0, how, ref r);
                    break;
                case LeadForm.BassTune:
                {
                    how.voice = Voice.BassTune; how.climb = 0; how.low = _style.rootLow + 4; how.vel = 0.92f; how.up = 0; how.top = 52; how.mean = 35; how.cut = 0.74f; how.need = 0.2f;
                    int span = Math.Max(32, _motif.span);
                    for (int at = 0; at < steps; at += span * 2)
                    {
                        Place(p, _motif, at, how, ref r);
                        for (int k = at / 16; k < (at + span) / 16 && k < 8; k++) p.tuneInBass |= 1 << k;
                    }
                    break;
                }
                case LeadForm.Octaves:
                {
                    Setting h = how; h.voice = a == Voice.LeadA ? Voice.LeadB : Voice.LeadA; h.low = low - 12; h.mean = 49 + _style.leadShift; h.top = 64; h.vel = 0.66f; h.need = 0.45f; h.pan = -0.12f;
                    how.pan = 0.12f;
                    for (int at = 0, k = 0; at < steps - 16; at += Math.Max(32, _motif.span) * (k == 1 && steps >= 128 ? 1 : 1), k++)
                    {
                        if (k == 1 && r.Chance(0.5f)) continue;
                        Setting x = how, y = h; x.up += k >= 2 ? 2 : k; y.up = x.up; x.close = y.close = k == 3;
                        Place(p, _motif, at, x, ref r); Place(p, _motif, at, y, ref r);
                    }
                    break;
                }
                case LeadForm.Call:
                {
                    int half = Math.Max(1, _motif.count / 2);
                    Setting h = how; h.voice = energy > 0.6f && _style.brass > 0.4f ? Voice.Brass : Voice.OstB; h.low = h.voice == Voice.Brass ? 46 : 55; h.top = h.voice == Voice.Brass ? 65 : 76; h.first = half; h.vel = 0.80f; h.up = 0; h.mean = 0;
                    how.notes = half + 1;
                    for (int at = 0, k = 0; at < steps - 16; at += 32, k++)
                    {
                        Setting x = how, y = h; x.up += k == 1 ? 1 : k == 2 ? 2 : 0; y.up = k % 2;
                        Place(p, _motif, at, x, ref r);
                        Place(p, _motif, at + 16, y, ref r);
                    }
                    break;
                }
                case LeadForm.Invert:
                    how.voice = r.Chance(0.5f) ? Voice.Strings : Voice.LeadB; how.low = low - 12; how.mean = 0; how.upside = true; how.vel = 0.70f; how.up = 2; how.top = 74;
                    Place(p, _motif, 0, how, ref r);
                    if (steps >= 128) { how.up = 0; Place(p, _motif, 64, how, ref r); }
                    break;
                case LeadForm.Counter:
                {
                    // the second figure of the match, low and rhythmic, two bars on, two bars off
                    how.voice = odd ? Voice.OstB : Voice.LeadB; how.low = low - 12; how.mean = 0; how.vel = 0.72f; how.need = 0.36f; how.top = 72; how.cut = 0.72f; how.up = 0;
                    for (int at = 0, k = 0; at < steps; at += 16, k++) if (k % 4 < 2) { Setting x = how; x.up = k % 2; Place(p, _motif2, at, x, ref r); }
                    break;
                }
            }
        }

        /// <summary>One voice sings one note at a time: a note ends where the next one of its voice begins.</summary>
        private static void OneVoice(PhrasePlan p)
        {
            for (int i = 0; i < p.tunes; i++)
            {
                if (p.tune[i].voice == Voice.Brass || p.tune[i].voice == Voice.Strings) continue;
                for (int k = 0; k < p.tunes; k++)
                    if (p.tune[k].voice == p.tune[i].voice && p.tune[k].at > p.tune[i].at)
                        p.tune[i].len = Math.Min(p.tune[i].len, p.tune[k].at - p.tune[i].at);
            }
        }

        private static int ClimbSteps(int climb) => climb <= 0 ? 0 : climb == 1 ? 1 : climb == 2 ? 2 : climb == 3 ? 4 : 5;

        /// <summary>Long notes above the harmony: one per chord, by step where possible, against the direction of the bass.</summary>
        private void PlanStrings(PhrasePlan p, float vel, float need, bool octave, ref ScoreRandom r)
        {
            int slots = p.bars * 2, last = _stringsLast > 0 ? _stringsLast : 67 + r.Int(5);
            int bass = 0;
            int lowS = 62 + Math.Min(4, _climb), highS = 79 + Math.Min(4, _climb) - (int)(4f * _dark);
            for (int h = 0; h < slots;)
            {
                int n = 1; while (h + n < slots && p.sameAs[h + n]) n++;
                Chord c = p.chord[h];
                PadVoices(p, h, p.parts | p.partsLate);
                int dir = c.bass > bass ? -1 : 1, best = last; float cost = 99f;
                for (int m = lowS; m <= highS; m++)
                {
                    if (!c.Has(m - p.tonic)) continue;
                    int rel = Pc(m - p.tonic - c.root);
                    float k = Math.Abs(m - last) * 0.5f + (m == last ? 0.8f : 0f) + (Math.Sign(m - last) == dir ? -0.3f : 0.2f) + (rel == 0 ? 0.8f : rel == 7 ? 0.4f : 0f) + (Grates(m) ? 4f : 0f) + (octave && Grates(m - 12) ? 1.5f : 0f) + 0.5f * r.Value;
                    if (k < cost) { cost = k; best = m; }
                }
                AddTune(p, new TuneNote { at = (short)(h * 8), len = n * 8f + 0.6f, midi = best, vel = vel, need = need, cut = 0.86f, voice = Voice.Strings, attack = 0.35f, pan = 0.15f });
                if (octave && !Grates(best - 12)) AddTune(p, new TuneNote { at = (short)(h * 8), len = n * 8f + 0.6f, midi = best - 12, vel = vel * 0.8f, need = need + 0.12f, cut = 0.80f, voice = Voice.Strings, attack = 0.45f, pan = -0.2f });
                last = best; bass = c.bass; h += n;
            }
            _stringsLast = last;
        }
        private int _stringsLast;

        /// <summary>Brass chords: open fifths that swell into the next bar line, or short ones on the first beats.</summary>
        private void PlanBrass(PhrasePlan p, bool swell, float vel, float need, ref ScoreRandom r)
        {
            int slots = p.bars * 2;
            for (int h = 0; h < slots;)
            {
                int n = 1; while (h + n < slots && p.sameAs[h + n]) n++;
                Chord c = p.chord[h];
                int root = Fold(p.tonic + c.root, 43, 54);
                int fifth = p.tonic + NearestTone(c, root - p.tonic + 7, -1), third = p.tonic + NearestTone(c, fifth - p.tonic + 5, 1);
                if (third <= fifth) third += 12;
                float at, len, attack;
                if (swell) { len = Math.Min(n * 8f, 16f); at = h * 8 + n * 8f - len; attack = len * 0.75f; }
                else { at = h * 8; len = r.Chance(0.5f) ? 3f : 6f; attack = 0f; }
                if (swell || r.Chance(0.75f))
                {
                    float sec = attack * 0.125f;
                    AddTune(p, new TuneNote { at = (short)at, len = len, midi = root, vel = vel, need = need, cut = 0.84f, voice = Voice.Brass, attack = sec, pan = -0.2f });
                    AddTune(p, new TuneNote { at = (short)at, len = len, midi = fifth, vel = vel * 0.92f, need = need, cut = 0.84f, voice = Voice.Brass, attack = sec, pan = 0.05f });
                    if (third <= 66) AddTune(p, new TuneNote { at = (short)at, len = len, midi = third, vel = vel * 0.84f, need = need + 0.05f, cut = 0.84f, voice = Voice.Brass, attack = sec, pan = 0.25f });
                }
                h += n;
            }
        }

        private void WriteLead(BarPlan b)
        {
            PhrasePlan p = b.phrase;
            if (p.tunes == 0 || (!b.floor && !b.tuneWithoutFloor)) return;
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 45);
            int from = b.inPhrase * 16;
            for (int i = 0; i < p.tunes; i++)
            {
                TuneNote t = p.tune[i];
                if (t.at < from || t.at >= from + 16) continue;
                float human = r.Bell(), jitter = r.Bell();
                int s = t.at - from;
                float e = b.EnergyAt(s);
                if (e < t.need) continue;
                if (s >= b.fillStep && b.fill == Fill.Stop) continue;
                short layer = t.voice == Voice.BassTune ? ScoreLayer.Bass : t.voice == Voice.Strings || t.voice == Voice.Brass ? ScoreLayer.Harmony : ScoreLayer.Lead;
                if ((layer & _mask) == 0) continue;
                float v = t.vel * (0.74f + 0.28f * e) * (1f + 0.035f * human);
                double at = At(b, s) + SwingAt(b, s, 0.5f) + (t.len >= 4f ? 0.006 : 0.0035) * jitter;
                double len = t.len * StepSeconds(b);
                Ins ins;
                switch (t.voice)
                {
                    case Voice.LeadA: ins = Ins.LeadA; v *= b.leadGain; break;
                    case Voice.LeadB: ins = Ins.LeadB; v *= b.leadGain; break;
                    case Voice.Brass: ins = Ins.Brass; v *= b.brassGain; break;
                    case Voice.Strings: ins = Ins.Strings; v *= b.stringsGain; break;
                    case Voice.OstB: ins = Ins.OstB; v *= b.leadGain; break;
                    default: ins = (b.parts & Part.Grit) != 0 || e > 0.5f ? Ins.BassGrit : Ins.BassSus; v *= b.bassGain; break;
                }
                Add(layer, ins, at, len, t.midi, v, t.pan, Clamp01(t.cut + b.leadCut), t.slide, t.attack);
            }
        }
    }
}
