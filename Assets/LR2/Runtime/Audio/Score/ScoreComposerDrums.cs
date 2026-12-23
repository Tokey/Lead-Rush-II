using System;

namespace LR2.Score
{
    // Drums of the live score. A groove is two bars of hits; every hit knows how much energy it needs, so the same figure thins out and fills up with
    // the fight and stays recognisable. Each match writes its own grooves inside the rules of a grammar; a phrase plays one of them with one change
    // (shift, thin out, double, answer, other cymbals); the last beat or two of a phrase may be a fill that leads into the next one.
    public sealed partial class ScoreComposer
    {
        internal enum Lane : byte { Kick, Snare, Clap, Snare2, Ghost, HatC, HatO, Ride, Shaker, Perc1, Perc2, TomL, TomM, TomH, Big, MetalA, MetalB, Count }

        private const int Lanes = (int)Lane.Count, Grid = 32;

        private sealed class Groove
        {
            public readonly float[] vel = new float[Lanes * Grid];
            public readonly float[] need = new float[Lanes * Grid];
            public GrooveKind kind;
            public int id, change;          // which groove of the match, which variation of it
            public bool kick2, snare2;      // the heavier drum of the kit
            public float lag;               // seconds the backbeat leans back
            public int closed, open, ride;  // which cymbal figures
            public void Clear() { Array.Clear(vel, 0, vel.Length); Array.Clear(need, 0, need.Length); }
            public void CopyFrom(Groove o)
            {
                Array.Copy(o.vel, vel, vel.Length); Array.Copy(o.need, need, need.Length);
                kind = o.kind; id = o.id; change = o.change; kick2 = o.kick2; snare2 = o.snare2; lag = o.lag; closed = o.closed; open = o.open; ride = o.ride;
            }
            public void Set(Lane lane, int step, float v, float n) { int i = (int)lane * Grid + step; vel[i] = v; need[i] = n; }
            public float Vel(Lane lane, int step) => vel[(int)lane * Grid + step];
            public void ClearLane(Lane lane) { Array.Clear(vel, (int)lane * Grid, Grid); Array.Clear(need, (int)lane * Grid, Grid); }
        }

        private enum Fill : byte { None, Snare16, TomRun, Stop, KickOut, Metal, Triplets, Flam, BigPickup, Ratchet, Count }

        private const int GroovesMade = 8;
        private readonly Groove[] _grooves = new Groove[GroovesMade];

        // where the free kicks like to stand (the first beat is always set), by grammar
        private static readonly float[] PushFour = { 0f, .1f, .3f, .6f, 0f, .1f, .5f, .9f, 0f, .2f, .9f, .9f, 0f, .3f, 1.4f, .8f };
        private static readonly float[] PushHalf = { 0f, .1f, .5f, 1f, .15f, .4f, 1f, .9f, 0f, .4f, 1.2f, .9f, .2f, .5f, .5f, .3f };
        private static readonly float[] PushBroken = { 0f, .1f, .6f, 1f, 0f, .25f, 1.1f, .9f, .3f, .5f, 1.8f, .8f, 0f, .5f, .6f, .35f };
        private static readonly float[] PushElectro = { 0f, .05f, .3f, 1.4f, 0f, .3f, 1.4f, .7f, .5f, .3f, 1.4f, .8f, 0f, .3f, .7f, .3f };
        private static readonly float[] PushStraight = { 0f, .05f, 1.2f, .2f, 0f, .1f, 1f, .4f, 1.8f, .1f, 1.6f, .3f, 0f, .1f, .5f, .2f };
        private static readonly float[] GhostAt = { 0f, .3f, .2f, .5f, 0f, .2f, .3f, 1f, .2f, 1f, .4f, .6f, 0f, .3f, .5f, 1f };
        private static readonly float[] MetalAt = { .1f, .1f, .2f, .7f, .1f, .2f, .8f, .9f, .1f, .3f, .7f, .9f, .1f, .5f, .8f, .8f };

        private static readonly byte[][] Groups =
        {
            new byte[] { 3, 3, 2, 3, 3, 2 }, new byte[] { 3, 3, 4, 3, 3 }, new byte[] { 4, 3, 3, 3, 3 }, new byte[] { 3, 3, 3, 3, 4 },
            new byte[] { 3, 2, 3, 3, 2, 3 }, new byte[] { 2, 3, 3, 2, 3, 3 }, new byte[] { 6, 4, 3, 3 }, new byte[] { 4, 4, 3, 3, 2 }
        };

        // ---------------------------------------------------------------- grooves of the match

        private void PlanGrooves(ref ScoreRandom r)
        {
            // eight grooves: the first four are the ones of the first drive, the others come after the turning point
            GrooveKind last = GrooveKind.Count, before = GrooveKind.Count;
            for (int i = 0; i < GroovesMade; i++)
            {
                GrooveKind kind = GrooveKind.FourFloor;
                for (int t = 0; t < 12; t++)
                {
                    kind = (GrooveKind)r.Pick(_style.grooves, (int)GrooveKind.Count);
                    if (i == 0 && (kind == GrooveKind.HalfTime || kind == GrooveKind.Toms) && r.Chance(0.7f)) continue;    // the piece opens with drive
                    if (kind != last && (kind != before || t > 5)) break;
                }
                before = last; last = kind;
                MakeGroove(_grooves[i], kind, ref r);
                _grooves[i].id = i;
            }
        }

        private void MakeGroove(Groove g, GrooveKind kind, ref ScoreRandom r)
        {
            g.Clear();
            g.kind = kind; g.change = 0;
            g.kick2 = kind == GrooveKind.HalfTime || kind == GrooveKind.Toms || kind == GrooveKind.Industrial ? r.Chance(0.65f) : r.Chance(0.25f);
            g.snare2 = r.Chance(kind == GrooveKind.Industrial || kind == GrooveKind.HalfTime ? 0.45f : 0.25f);
            g.lag = kind == GrooveKind.HalfTime ? 0.009f : kind == GrooveKind.Broken || kind == GrooveKind.Electro ? 0.005f : kind == GrooveKind.Straight ? -0.002f : 0.001f;
            switch (kind)
            {
                case GrooveKind.FourFloor:
                    for (int q = 0; q < 8; q++) g.Set(Lane.Kick, q * 4, q % 4 == 0 ? 1f : q % 4 == 2 ? 0.95f : 0.90f, q % 4 == 0 ? 0.02f : q % 4 == 2 ? 0.08f : 0.16f);
                    Kicks(g, PushFour, 1 + r.Int(2), 0.50f, 0.78f, 0.66f, ref r);
                    Backbeat(g, 4, 12, 0.34f, ref r);
                    Tops(g, r.Int(3), r.Chance(0.6f) ? 0 : 2, r.Int(4), ref r);
                    break;
                case GrooveKind.HalfTime:
                    g.Set(Lane.Kick, 0, 1f, 0.02f); g.Set(Lane.Kick, 16, 1f, 0.02f);
                    Kicks(g, PushHalf, 2 + r.Int(2), 0.18f, 0.62f, 0.88f, ref r);
                    Backbeat(g, 8, -1, 0.30f, ref r);
                    Tops(g, r.Chance(0.5f) ? 0 : 1 + r.Int(3), 1 + r.Int(3), r.Int(4), ref r);
                    break;
                case GrooveKind.Broken:
                    g.Set(Lane.Kick, 0, 1f, 0.02f); g.Set(Lane.Kick, 16, 1f, 0.02f);
                    Kicks(g, PushBroken, 2 + r.Int(2), 0.14f, 0.60f, 0.88f, ref r);
                    Backbeat(g, 4, 12, 0.32f, ref r);
                    Tops(g, r.Int(4), 1 + r.Int(3), r.Int(4), ref r);
                    break;
                case GrooveKind.Electro:
                    g.Set(Lane.Kick, 0, 1f, 0.02f); g.Set(Lane.Kick, 16, 1f, 0.02f);
                    Kicks(g, PushElectro, 3 + r.Int(2), 0.12f, 0.58f, 0.90f, ref r);
                    Backbeat(g, 4, 12, 0.32f, ref r);
                    Tops(g, 1 + r.Int(3), 1 + r.Int(3), 1 + r.Int(3), ref r);
                    break;
                case GrooveKind.Straight:
                    g.Set(Lane.Kick, 0, 1f, 0.02f); g.Set(Lane.Kick, 16, 1f, 0.02f);
                    Kicks(g, PushStraight, 2 + r.Int(2), 0.10f, 0.52f, 0.92f, ref r);
                    Backbeat(g, 4, 12, 0.32f, ref r);
                    Tops(g, r.Chance(0.6f) ? 0 : 4, r.Chance(0.5f) ? 0 : 1, 1, ref r);
                    break;
                case GrooveKind.Industrial:
                    if (r.Chance(0.6f)) for (int q = 0; q < 8; q++) g.Set(Lane.Kick, q * 4, q % 2 == 0 ? 1f : 0.88f, q % 4 == 0 ? 0.02f : q % 2 == 0 ? 0.08f : 0.18f);
                    else { g.Set(Lane.Kick, 0, 1f, 0.02f); g.Set(Lane.Kick, 16, 1f, 0.02f); g.Set(Lane.Kick, 8, 0.95f, 0.08f); g.Set(Lane.Kick, 24, 0.95f, 0.08f); Kicks(g, PushElectro, 2, 0.2f, 0.5f, 0.85f, ref r); }
                    for (int b = 0; b < 2; b++) { g.Set(Lane.MetalA, b * 16 + 4, 0.74f, 0.32f); g.Set(Lane.MetalA, b * 16 + 12, 0.80f, 0.32f); }
                    Backbeat(g, r.Chance(0.5f) ? 4 : 12, 12, 0.50f, ref r);
                    Tops(g, r.Chance(0.5f) ? 0 : 3, 1 + r.Int(3), r.Int(4), ref r);
                    break;
                case GrooveKind.Toms:
                    TomFigure(g, ref r);
                    Backbeat(g, r.Chance(0.5f) ? 12 : 4, 12, 0.56f, ref r);
                    Tops(g, r.Chance(0.5f) ? 0 : 3, 1 + r.Int(2), r.Int(4), ref r);
                    break;
            }
            Ghosts(g, 2 + r.Int(3), ref r);
            Percussion(g, ref r);
        }

        /// <summary>Free kicks: drawn by weight, never three 16ths in a row, never on the backbeat; the second bar is the first one with a change.</summary>
        private void Kicks(Groove g, float[] at, int count, float needLow, float needHigh, float vel, ref ScoreRandom r)
        {
            for (int i = 0; i < 16; i++) _w[i] = g.Vel(Lane.Kick, i) > 0f ? 0f : at[i];
            for (int n = 0; n < count; n++)
            {
                int s = r.Pick(_w, 16);
                if (_w[s] <= 0f) break;
                _w[s] = 0f;
                if (s > 0) _w[s - 1] *= 0.35f;
                if (s < 15) _w[s + 1] *= 0.35f;
                float need = count < 2 ? needLow : needLow + (needHigh - needLow) * n / (count - 1);
                g.Set(Lane.Kick, s, vel * r.Range(0.9f, 1.02f), need);
            }
            int moved = 0;
            for (int i = 1; i < 16; i++)
            {
                if (g.Vel(Lane.Kick, 16 + i) > 0f) continue;
                float v = g.Vel(Lane.Kick, i);
                if (v <= 0f) continue;
                int to = i;
                if (moved == 0 && r.Chance(0.45f)) { to = Math.Min(15, Math.Max(1, i + (r.Chance(0.5f) ? 1 : -1) * (1 + r.Int(2)))); moved++; }
                if (at[to] <= 0f) to = i;
                g.Set(Lane.Kick, 16 + to, v, g.need[i]);
            }
        }

        private void Backbeat(Groove g, int a, int b, float need, ref ScoreRandom r)
        {
            for (int bar = 0; bar < 2; bar++)
            {
                g.Set(Lane.Snare, bar * 16 + a, 0.92f, need);
                g.Set(Lane.Clap, bar * 16 + a, 0.70f, need + 0.32f);
                if (b < 0 || b == a) continue;
                g.Set(Lane.Snare, bar * 16 + b, 0.96f, need);
                g.Set(Lane.Clap, bar * 16 + b, 0.74f, need + 0.32f);
            }
            if (r.Chance(0.45f)) g.Set(Lane.Snare2, 16 + (r.Chance(0.5f) ? 15 : 14), 0.55f, need + 0.38f);          // a push into the first bar again
            if (b < 0 && r.Chance(0.5f)) g.Set(Lane.Snare2, 16 + 14, 0.62f, need + 0.24f);
        }

        /// <summary>Cymbal figures: closed (8ths, 16ths, with gaps, dotted, off beats), open (off beats, last eighth, two, one), ride.</summary>
        private void Tops(Groove g, int closed, int open, int ride, ref ScoreRandom r)
        {
            g.closed = closed; g.open = open; g.ride = ride;
            g.ClearLane(Lane.HatC); g.ClearLane(Lane.HatO); g.ClearLane(Lane.Ride); g.ClearLane(Lane.Shaker);
            int pulses = 10 + r.Int(4), turn = r.Int(16);
            for (int s = 0; s < Grid; s++)
            {
                int q = s % 4, b = s % 16;
                bool even = q % 2 == 0;
                float v = 0f, n = 1f;
                switch (closed)
                {
                    case 0: v = q == 2 ? 0.70f : q == 0 ? 0.50f : 0.28f; n = even ? 0.22f : 0.64f; break;
                    case 1: v = q == 0 ? 0.62f : q == 2 ? 0.50f : 0.27f; n = even ? 0.22f : 0.46f; break;
                    case 2: if (Euclid(b, pulses, 16, turn)) { v = q == 0 ? 0.60f : q == 2 ? 0.52f : 0.34f; n = even ? 0.24f : 0.44f; } break;
                    case 3: if (b % 3 == 0 && b < 15 || b == 14) { v = b == 0 ? 0.66f : 0.56f; n = 0.26f; } else { v = 0.24f; n = 0.60f; } break;
                    case 4: v = q == 2 ? 0.74f : 0.28f; n = q == 2 ? 0.20f : 0.58f; break;
                }
                if (v > 0f) g.Set(Lane.HatC, s, v, n);
                bool o = open == 0 ? q == 2 : open == 1 ? b == 14 : open == 2 ? b == 6 || b == 14 : open == 3 && b == 10;
                if (o) g.Set(Lane.HatO, s, open == 0 ? 0.62f : 0.66f, open == 0 ? 0.56f : 0.44f);
                bool d = ride == 0 ? q == 0 : ride == 1 ? even : ride == 2 ? q == 2 : b % 8 == 0 || b % 8 == 3 || b % 8 == 6;
                if (d) g.Set(Lane.Ride, s, q == 0 ? 0.62f : 0.50f, 0.78f);
                // one line of 16ths is enough: where the shaker runs, the closed hat stays with its eighths
                if (closed == 0 || closed == 4)
                {
                    g.Set(Lane.Shaker, s, q == 2 ? 0.44f : q == 0 ? 0.30f : 0.22f, 0.54f);
                    if (!even) g.Set(Lane.HatC, s, 0f, 0f);
                }
            }
        }

        private void Ghosts(Groove g, int count, ref ScoreRandom r)
        {
            g.ClearLane(Lane.Ghost);
            for (int bar = 0; bar < 2; bar++)
            {
                for (int i = 0; i < 16; i++) { int s = bar * 16 + i; _w[i] = g.Vel(Lane.Kick, s) > 0f || g.Vel(Lane.Snare, s) > 0f ? 0f : GhostAt[i]; }
                for (int n = 0; n < count; n++)
                {
                    int s = r.Pick(_w, 16);
                    if (_w[s] <= 0f) break;
                    _w[s] = 0f;
                    g.Set(Lane.Ghost, bar * 16 + s, r.Range(0.16f, 0.32f), 0.48f + 0.09f * n);
                }
            }
        }

        private void Percussion(Groove g, ref ScoreRandom r)
        {
            int k1 = r.Chance(0.5f) ? 5 : r.Chance(0.5f) ? 7 : 3, t1 = r.Int(16), k2 = r.Chance(0.5f) ? 3 : 5, t2 = r.Int(16);
            float metal = _style.metal, toms = _style.toms;
            g.ClearLane(Lane.Perc1); g.ClearLane(Lane.Perc2); g.ClearLane(Lane.MetalB);
            for (int s = 0; s < Grid; s++)
            {
                bool snare = g.Vel(Lane.Snare, s) > 0f;
                if (Euclid(s % 16, k1, 16, t1) && !snare) g.Set(Lane.Perc1, s, s % 4 == 0 ? 0.52f : 0.40f, 0.47f + 0.02f * (s % 5));
                if (Euclid(s, k2 + 2, 32, t2) && !snare) g.Set(Lane.Perc2, s, 0.44f, 0.60f);
            }
            int hits = 1 + r.Int(3);
            for (int i = 0; i < 16; i++) _w[i] = MetalAt[i];
            for (int n = 0; n < hits; n++)
            {
                int s = r.Pick(_w, 16); _w[s] = 0f;
                g.Set(Lane.MetalB, (r.Chance(0.5f) ? 16 : 0) + s, r.Range(0.36f, 0.58f), Math.Max(0.30f, 0.74f - 0.28f * metal + 0.08f * n));
            }
            if (g.kind != GrooveKind.Industrial && r.Chance(0.35f * metal + 0.1f)) g.Set(Lane.MetalA, 16 + (r.Chance(0.5f) ? 8 : 12), 0.6f, 0.82f - 0.25f * metal);
            if (g.kind != GrooveKind.Toms)
            {
                // a short answer of the toms at the end of the second bar, a big drum under the first beat
                int from = 16 + 10 + r.Int(4), left = 32 - from;
                for (int s = from; s < 32; s++)
                    if (r.Chance(0.62f)) g.Set(s - from < left / 3 ? Lane.TomH : s - from < 2 * left / 3 ? Lane.TomM : Lane.TomL, s, r.Range(0.5f, 0.74f), Math.Max(0.42f, 0.84f - 0.26f * toms));
                g.Set(Lane.Big, 0, 0.80f, Math.Max(0.36f, 0.74f - 0.24f * toms));
                if (r.Chance(0.5f)) g.Set(Lane.Big, 16 + (r.Chance(0.5f) ? 10 : 6), 0.66f, Math.Max(0.5f, 0.90f - 0.22f * toms));
            }
        }

        private void TomFigure(Groove g, ref ScoreRandom r)
        {
            byte[] groups = Groups[r.Int(Groups.Length)];
            for (int bar = 0; bar < 2; bar++)
            {
                int s = 0;
                for (int i = 0; i < groups.Length && s < 16; i++)
                {
                    int at = bar * 16 + s;
                    bool lead = i == 0;
                    g.Set(lead ? Lane.Big : i % 2 == 0 ? Lane.TomL : Lane.TomM, at, lead ? 0.95f : 0.84f, lead ? 0.10f : 0.16f + 0.03f * i);
                    if (lead || i == groups.Length / 2) g.Set(Lane.Kick, at, lead ? 1f : 0.86f, lead ? 0.02f : 0.12f);
                    for (int k = 1; k < groups[i] && s + k < 16; k++)
                        if (r.Chance(k == groups[i] - 1 ? 0.75f : 0.45f)) g.Set(r.Chance(0.55f) ? Lane.TomH : Lane.TomM, at + k, r.Range(0.34f, 0.54f), 0.42f + 0.10f * r.Value + 0.05f * k);
                    s += groups[i];
                }
            }
            // the second bar ends lower than it began
            for (int i = 0; i < 4; i++) if (r.Chance(0.8f)) { g.Set(i < 1 ? Lane.TomH : i < 2 ? Lane.TomM : Lane.TomL, 28 + i, 0.55f + 0.09f * i, 0.46f); }
        }

        /// <summary>Even spread of k hits over n steps (Bjorklund), turned by some steps.</summary>
        private static bool Euclid(int step, int k, int n, int turn) => k > 0 && ((step + turn) % n * k) % n < k;

        // ---------------------------------------------------------------- one change per phrase

        private const int GrooveChanges = 7;

        private void VaryGroove(Groove g, int change, ref ScoreRandom r)
        {
            g.change = change;
            switch (change)
            {
                case 1:     // shift: one free kick moves by a 16th
                    for (int t = 0; t < 24; t++)
                    {
                        int s = 1 + r.Int(31), to = s + (r.Chance(0.5f) ? 1 : -1);
                        if (s % 4 == 0 || to >= 32 || to % 16 == 0) continue;
                        if (g.Vel(Lane.Kick, s) <= 0f || g.Vel(Lane.Kick, to) > 0f || g.Vel(Lane.Snare, to) > 0f) continue;
                        g.Set(Lane.Kick, to, g.Vel(Lane.Kick, s), g.need[s]); g.Set(Lane.Kick, s, 0f, 0f); break;
                    }
                    break;
                case 2:     // thin out: everything between the beats needs more, the cymbals go to one figure
                    for (int s = 0; s < 32; s++) if (s % 4 != 0 && g.need[s] > 0f) g.need[s] += 0.20f;
                    Tops(g, g.closed == 4 ? 0 : 4, 1, 0, ref r);
                    break;
                case 3:     // double: 16th pairs in the last beat of each half
                    for (int k = 0; k < 2; k++)
                    {
                        int s = 16 * r.Int(2) + (r.Chance(0.5f) ? 7 : 11 + r.Int(4));
                        if (g.Vel(Lane.Kick, s) <= 0f && g.Vel(Lane.Snare, s) <= 0f) g.Set(Lane.Kick, s, 0.62f, 0.50f + 0.1f * k);
                    }
                    Ghosts(g, 4, ref r);
                    break;
                case 4:     // answer: the free hits of both bars change places
                    for (int lane = 0; lane < Lanes; lane++)
                    {
                        if (lane != (int)Lane.Kick && lane != (int)Lane.Ghost && lane != (int)Lane.Perc1 && lane != (int)Lane.MetalB) continue;
                        for (int s = 0; s < 16; s++)
                        {
                            if (s % 4 == 0) continue;
                            int a = lane * Grid + s, b = a + 16;
                            float v = g.vel[a]; g.vel[a] = g.vel[b]; g.vel[b] = v;
                            float n = g.need[a]; g.need[a] = g.need[b]; g.need[b] = n;
                        }
                    }
                    break;
                case 5:     // other cymbals
                    Tops(g, (g.closed + 1 + r.Int(4)) % 5, (g.open + 1 + r.Int(3)) % 4, (g.ride + 1 + r.Int(3)) % 4, ref r);
                    break;
                case 6:     // other small percussion and ghosts
                    if (g.kind != GrooveKind.Toms) { g.ClearLane(Lane.TomL); g.ClearLane(Lane.TomM); g.ClearLane(Lane.TomH); }
                    Percussion(g, ref r); Ghosts(g, 3, ref r);
                    break;
            }
        }

        // ---------------------------------------------------------------- writing a bar

        private static readonly Ins[] LaneSound =
        {
            Ins.Kick, Ins.Snare, Ins.Clap, Ins.Snare2, Ins.Snare2, Ins.HatC, Ins.HatO, Ins.Ride, Ins.Shaker, Ins.Perc1, Ins.Perc2, Ins.TomL, Ins.TomM, Ins.TomH, Ins.BigDrum, Ins.MetalA, Ins.MetalB
        };
        private static readonly short[] LaneLayer =
        {
            ScoreLayer.Kick, ScoreLayer.Snare, ScoreLayer.Snare, ScoreLayer.Snare, ScoreLayer.Snare, ScoreLayer.Tops, ScoreLayer.Tops, ScoreLayer.Tops, ScoreLayer.Tops,
            ScoreLayer.Perc, ScoreLayer.Perc, ScoreLayer.Perc, ScoreLayer.Perc, ScoreLayer.Perc, ScoreLayer.Perc, ScoreLayer.Perc, ScoreLayer.Perc
        };
        private static readonly float[] LanePan = { 0f, 0f, .06f, -.08f, -.05f, .16f, .18f, .30f, -.30f, -.36f, .38f, .26f, 0f, -.26f, 0f, -.30f, .42f };
        private static readonly float[] LaneJitter = { .0014f, .002f, .003f, .003f, .004f, .0035f, .003f, .004f, .005f, .005f, .005f, .004f, .004f, .004f, .003f, .004f, .005f };

        private void WriteDrums(BarPlan b)
        {
            if (!b.floor) return;
            Groove g = b.phrase.Half(b.inPhrase).groove;
            int offset = (b.inPhrase & 1) * 16;
            bool hush = b.fill == Fill.Stop;
            // the ride takes the place of the closed hat, which only fills the holes then
            bool ride = !b.mute[(int)Lane.Ride] && Math.Min(b.EnergyAt(8) + b.lift[(int)Lane.Ride], _style.topsCap) >= 0.78f;
            for (int lane = 0; lane < Lanes; lane++)
            {
                short layer = LaneLayer[lane];
                if ((layer & _mask) == 0) continue;
                if (b.mute[lane]) continue;
                ScoreRandom r = ScoreRandom.For(_seed, b.bar, 100 + lane);
                float lift = b.lift[lane];
                Ins ins = LaneSound[lane];
                if (lane == (int)Lane.Kick && g.kick2) ins = Ins.Kick2;
                if (lane == (int)Lane.Snare && g.snare2) ins = Ins.Snare2;
                if ((lane == (int)Lane.Snare2 || lane == (int)Lane.Ghost) && g.snare2) ins = Ins.Snare;
                for (int s = 0; s < 16; s++)
                {
                    float jitter = r.Bell(), human = r.Bell();
                    int i = lane * Grid + offset + s;
                    float v = g.vel[i];
                    if (v <= 0f) continue;
                    float e = b.EnergyAt(s) + lift;
                    if (lane >= (int)Lane.HatC && lane <= (int)Lane.Shaker) e = Math.Min(e, _style.topsCap);
                    float over = e - g.need[i];
                    if (over < 0f) continue;
                    if (s >= b.fillStep && FillTakes(b.fill, (Lane)lane, s)) continue;
                    if (ride && lane == (int)Lane.HatC && (s & 1) == 0) continue;
                    if (lane == (int)Lane.HatC && g.vel[(int)Lane.HatO * Grid + offset + s] > 0f && e >= g.need[(int)Lane.HatO * Grid + offset + s] && !b.mute[(int)Lane.HatO]) continue;
                    v *= Math.Min(1f, 0.62f + over * 3.8f) * (0.66f + 0.38f * b.EnergyAt(s)) * b.drumGain;
                    v *= 1f + 0.055f * human;
                    double at = At(b, s) + SwingAt(b, s, lane >= (int)Lane.Ghost ? 1f : 0.4f) + LaneJitter[lane] * jitter + (lane >= (int)Lane.Snare && lane <= (int)Lane.Ghost ? g.lag : 0f);
                    Add(layer, ins, at, 0.25f, 60f, v, LanePan[lane]);
                }
            }
            if (b.run && (_mask & ScoreLayer.Tops) != 0 && !(g.vel[(int)Lane.Shaker * Grid + offset + 2] > 0f && b.EnergyAt(8) + b.lift[(int)Lane.Shaker] >= g.need[(int)Lane.Shaker * Grid + offset + 2]))
            {
                // the player runs: a quiet shaker runs with him
                ScoreRandom r = ScoreRandom.For(_seed, b.bar, 60);
                for (int s = 0; s < 16; s++)
                {
                    float human = r.Bell(), jitter = r.Bell();
                    if (s >= b.fillStep && hush) break;
                    Add(ScoreLayer.Tops, Ins.Shaker, At(b, s) + SwingAt(b, s, 1f) + 0.004 * jitter, 0.1f, 60f, (s % 4 == 2 ? 0.46f : s % 4 == 0 ? 0.36f : 0.26f) * (0.80f + 0.20f * b.EnergyAt(s)) * (1f + 0.08f * human), -0.30f);
                }
            }
            if (b.crash > 0f && (_mask & ScoreLayer.Perc) != 0) Add(ScoreLayer.Perc, Ins.Crash, At(b, 0), 2f, 60f, b.crash, 0.1f);
            if (b.fill != Fill.None && b.fill != Fill.KickOut) WriteFill(b, hush);
        }

        /// <summary>Which part of the groove makes room for the fill.</summary>
        private static bool FillTakes(Fill fill, Lane lane, int step)
        {
            switch (fill)
            {
                case Fill.Stop: return true;
                case Fill.KickOut: return lane == Lane.Kick || lane == Lane.Big;
                case Fill.Snare16: case Fill.Flam: return lane == Lane.Snare || lane == Lane.Clap || lane == Lane.Snare2 || lane == Lane.Ghost || lane >= Lane.Perc1;
                case Fill.TomRun: case Fill.Triplets: return lane != Lane.Kick || step % 4 != 0;
                case Fill.BigPickup: return lane >= Lane.Perc1 || lane == Lane.Kick;
                case Fill.Metal: return lane >= Lane.HatC;
                case Fill.Ratchet: return lane >= Lane.HatC && lane <= Lane.Shaker;
                default: return false;
            }
        }

        private void WriteFill(BarPlan b, bool hush)
        {
            ScoreRandom r = ScoreRandom.For(_seed, b.bar, 77);
            int from = b.fillStep;
            float len = Math.Max(1f, 16f - from), g = (0.60f + 0.40f * b.EnergyAt(15)) * b.fillSize;
            switch (b.fill)
            {
                case Fill.Snare16:
                    for (int s = from; s < 16; s++)
                    {
                        float t = (s - from) / len;
                        if (t < 0.35f && s % 2 == 1) continue;
                        Add(ScoreLayer.Snare, s % 2 == 0 ? Ins.Snare : Ins.Snare2, At(b, s) + 0.002 * r.Bell(), 0.2f, 60f, g * (0.34f + 0.58f * t) * (s % 4 == 0 ? 1.08f : s % 2 == 0 ? 0.95f : 0.8f));
                    }
                    break;
                case Fill.TomRun:
                {
                    int skip = 1 + r.Int(3);
                    for (int s = from; s < 16; s++)
                    {
                        float t = (s - from) / len;
                        if ((s - from) % 4 == skip && t < 0.8f) continue;
                        Ins ins = t < 0.34f ? Ins.TomH : t < 0.67f ? Ins.TomM : Ins.TomL;
                        Add(ScoreLayer.Perc, ins, At(b, s) + 0.003 * r.Bell(), 0.4f, 60f, g * (0.62f + 0.32f * t) * (s % 2 == 0 ? 1f : 0.86f), -0.3f + 0.6f * t);
                    }
                    if (b.fillSize > 0.8f) Add(ScoreLayer.Perc, Ins.BigDrum, At(b, 15), 0.6f, 60f, 0.7f * g);
                    break;
                }
                case Fill.Stop:
                    // silence is the fill: one drum at its door, a short pick up into the next bar
                    Add(ScoreLayer.Snare, Ins.Snare, At(b, from), 0.3f, 60f, 0.9f * g);
                    Add(ScoreLayer.Perc, Ins.BigDrum, At(b, from), 0.6f, 60f, 0.75f * g);
                    if (from <= 12 && r.Chance(0.6f)) { Add(ScoreLayer.Snare, Ins.Snare2, At(b, 15), 0.2f, 60f, 0.55f * g); if (r.Chance(0.5f)) Add(ScoreLayer.Snare, Ins.Snare2, At(b, 14.5f), 0.2f, 60f, 0.4f * g); }
                    break;
                case Fill.Metal:
                    for (float s = from; s < 16f; s += 0.5f)
                    {
                        float t = (s - from) / len;
                        if (t < 0.5f && s != (float)Math.Floor(s)) continue;
                        Add(ScoreLayer.Perc, Ins.MetalB, At(b, s) + 0.002 * r.Bell(), 0.15f, 60f, g * (0.18f + 0.44f * t), 0.35f - 0.7f * t);
                    }
                    Add(ScoreLayer.Perc, Ins.MetalA, At(b, 14), 0.5f, 60f, 0.6f * g, -0.25f);
                    break;
                case Fill.Triplets:
                {
                    int n = 0, all = (int)Math.Round(len * 0.75f);
                    for (float s = from; s < 15.9f; s += 4f / 3f, n++)
                    {
                        float t = n / (float)Math.Max(1, all);
                        Add(ScoreLayer.Perc, t < 0.34f ? Ins.TomH : t < 0.67f ? Ins.TomM : Ins.TomL, At(b, s) + 0.003 * r.Bell(), 0.4f, 60f, g * (0.66f + 0.30f * t), -0.25f + 0.5f * t);
                    }
                    break;
                }
                case Fill.Flam:
                    for (int s = from; s < 16; s += s < 14 ? 2 : 1)
                    {
                        float v = g * (0.60f + 0.36f * (s - from) / len);
                        Add(ScoreLayer.Snare, Ins.Snare2, At(b, s) - 0.026, 0.1f, 60f, 0.42f * v, -0.1f);
                        Add(ScoreLayer.Snare, Ins.Snare, At(b, s), 0.2f, 60f, v, 0.05f);
                    }
                    break;
                case Fill.BigPickup:
                    for (int k = 0; k < 3; k++)
                    {
                        float s = from <= 10 ? 10 + 2 * k : 13 + k;
                        Add(ScoreLayer.Perc, Ins.BigDrum, At(b, s) + 0.003 * r.Bell(), 0.6f, 60f, g * (0.62f + 0.17f * k));
                        Add(ScoreLayer.Perc, Ins.TomL, At(b, s), 0.4f, 60f, g * (0.45f + 0.14f * k), 0.2f);
                    }
                    break;
                case Fill.Ratchet:
                    for (float s = from; s < 16f; s += 0.5f)
                    {
                        float t = (s - from) / len;
                        Add(ScoreLayer.Tops, Ins.HatC, At(b, s), 0.06f, 60f, g * (0.22f + 0.46f * t) * (s == (float)Math.Floor(s) ? 1f : 0.72f), 0.18f);
                    }
                    if (from <= 12) Add(ScoreLayer.Tops, Ins.HatO, At(b, 15.99f), 0.2f, 60f, 0.5f * g, 0.18f);
                    break;
            }
        }

        private readonly float[] _fillWeights = new float[(int)Fill.Count];

        /// <summary>A fill that was not used lately, fitting the grammar and the size wanted (0 small, 1 before a new part).</summary>
        private Fill PickFill(Groove g, float size, ref ScoreRandom r)
        {
            float toms = _style.toms, metal = _style.metal;
            _fillWeights[(int)Fill.None] = 0f;
            _fillWeights[(int)Fill.Snare16] = 0.4f + 0.8f * size;
            _fillWeights[(int)Fill.TomRun] = 0.6f * toms + 0.7f * size;
            _fillWeights[(int)Fill.Stop] = 0.5f + 0.4f * size;
            _fillWeights[(int)Fill.KickOut] = 1.3f - 0.8f * size;
            _fillWeights[(int)Fill.Metal] = 0.7f * metal * (1f - 0.4f * size);
            _fillWeights[(int)Fill.Triplets] = 0.35f * toms + 0.4f * size;
            _fillWeights[(int)Fill.Flam] = 0.5f + 0.3f * size;
            _fillWeights[(int)Fill.BigPickup] = 0.7f * toms + 0.3f * size;
            _fillWeights[(int)Fill.Ratchet] = 0.8f - 0.5f * size;
            if (g.kind == GrooveKind.Toms) { _fillWeights[(int)Fill.TomRun] *= 0.5f; _fillWeights[(int)Fill.Snare16] *= 1.4f; }
            for (int i = 0; i < _lastFills.Length; i++) _fillWeights[(int)_lastFills[i]] *= i == 0 ? 0.05f : 0.35f;
            var f = (Fill)r.Pick(_fillWeights, (int)Fill.Count);
            for (int i = _lastFills.Length - 1; i > 0; i--) _lastFills[i] = _lastFills[i - 1];
            _lastFills[0] = f;
            return f;
        }
        private readonly Fill[] _lastFills = new Fill[3];
    }
}
