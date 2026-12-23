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

        private enum Fill : byte { None, Snare16, TomRun, Stop, KickOut, Metal, Triplets, Flam, BigPickup, Count }

        private const int GroovesMade = 8;
        private readonly Groove[] _grooves = new Groove[GroovesMade];

        // where the free kicks like to stand, in eighths of a bar (one and the backbeats are set by the grammar)
        private static readonly float[] PushRock = { 0f, .3f, 0f, 1.2f, .8f, 1.6f, 0f, .8f };
        private static readonly byte[][] TomGroups =
        {
            new byte[] { 0, 3, 4, 6 }, new byte[] { 0, 2, 3, 6 }, new byte[] { 0, 3, 5, 6 }, new byte[] { 0, 2, 5, 6 }, new byte[] { 0, 3, 4, 7 }
        };

        // ---------------------------------------------------------------- grooves of the match

        private void PlanGrooves(ref ScoreRandom r)
        {
            // eight grooves: the first four are the ones of the first drive, the others come after the turning point
            GrooveKind last = GrooveKind.Count, before = GrooveKind.Count;
            for (int i = 0; i < GroovesMade; i++)
            {
                GrooveKind kind = GrooveKind.Rock;
                for (int t = 0; t < 12; t++)
                {
                    kind = (GrooveKind)r.Pick(_style.grooves, (int)GrooveKind.Count);
                    if (i == 0 && (kind == GrooveKind.HalfTime || kind == GrooveKind.Toms) && r.Chance(0.8f)) continue;    // the piece opens with drive
                    if (kind != last && (kind != before || t > 5)) break;
                }
                before = last; last = kind;
                if (_riffs[i].kind == RiffKind.Gallop && r.Chance(0.6f) && _style.grooves[(int)GrooveKind.Gallop] > 0f) kind = GrooveKind.Gallop;      // hand and feet run together
                MakeGroove(_grooves[i], kind, _riffs[i], ref r);
                _grooves[i].id = i;
            }
        }

        /// <summary>A beat for one riff of the match: the grammar gives the backbeat, the riff says where the foot goes.</summary>
        private void MakeGroove(Groove g, GrooveKind kind, Riff riff, ref ScoreRandom r)
        {
            g.Clear();
            g.kind = kind; g.change = 0;
            bool heavy = kind == GrooveKind.HalfTime || kind == GrooveKind.Toms || kind == GrooveKind.Stomp;
            g.kick2 = r.Chance(heavy ? 0.6f : 0.2f);
            g.snare2 = r.Chance(heavy ? 0.45f : 0.2f);
            g.lag = heavy ? 0.003f : kind == GrooveKind.Punk || kind == GrooveKind.Drive ? -0.002f : 0f;
            for (int bar = 0; bar < 2; bar++)
            {
                int o = bar * 16;
                g.Set(Lane.Kick, o, 1f, KickNeed);
                switch (kind)
                {
                    case GrooveKind.Rock:
                        Backbeat(g, o, 4, 12);
                        g.Set(Lane.Kick, o + 8, 0.95f, 0.38f);
                        break;
                    case GrooveKind.Drive:
                        // the foot on one, the push before three, three: it runs and runs
                        Backbeat(g, o, 4, 12);
                        g.Set(Lane.Kick, o + 6, 0.88f, 0.42f); g.Set(Lane.Kick, o + 8, 0.95f, 0.38f); g.Set(Lane.Kick, o + 14, 0.86f, 0.52f);
                        break;
                    case GrooveKind.Gallop:
                        // two feet: the gallop of the hand under every beat that has no snare
                        Backbeat(g, o, 4, 12);
                        g.Set(Lane.Kick, o + 8, 0.96f, 0.38f);
                        g.Set(Lane.Kick, o + 2, 0.80f, 0.50f); g.Set(Lane.Kick, o + 3, 0.84f, 0.50f); g.Set(Lane.Kick, o + 10, 0.80f, 0.48f); g.Set(Lane.Kick, o + 11, 0.84f, 0.48f);
                        g.Set(Lane.Kick, o + 6, 0.76f, 0.74f); g.Set(Lane.Kick, o + 7, 0.80f, 0.74f);
                        break;
                    case GrooveKind.HalfTime:
                        Backbeat(g, o, 8, -1);
                        g.Set(Lane.Kick, o + (bar == 0 ? 6 : 4), 0.90f, 0.42f);
                        break;
                    case GrooveKind.Punk:
                        // snare on two and four, the foot twice between them
                        Backbeat(g, o, 4, 12);
                        g.Set(Lane.Kick, o + 2, 0.84f, 0.50f); g.Set(Lane.Kick, o + 8, 0.96f, 0.38f); g.Set(Lane.Kick, o + 10, 0.86f, 0.44f);
                        break;
                    case GrooveKind.Stomp:
                        Backbeat(g, o, 4, 12);
                        for (int q = 4; q < 16; q += 4) g.Set(Lane.Kick, o + q, q == 8 ? 0.96f : 0.86f, q == 8 ? 0.38f : 0.46f);
                        break;
                }
            }
            if (kind == GrooveKind.Toms) TomFigure(g, ref r);
            else FootOnRiff(g, riff, ref r);
            int closed = kind == GrooveKind.Stomp || kind == GrooveKind.HalfTime ? (r.Chance(0.3f) ? 1 : 0) : 0;
            Tops(g, closed, r.Int(4), r.Chance(kind == GrooveKind.Stomp || kind == GrooveKind.HalfTime ? 0.6f : 0.25f) ? 0 : 1);
            Ghosts(g, r.Int(3), ref r);
            Percussion(g, ref r);
        }
        private const float KickNeed = 0.345f;

        /// <summary>The foot stands under the accents of the riff; a riff without low accents gets one or two free kicks.</summary>
        private void FootOnRiff(Groove g, Riff riff, ref ScoreRandom r)
        {
            int free = 0;
            for (int s = 0; s < Grid; s++)
            {
                if (riff.kind == RiffKind.Pedal || riff.kind == RiffKind.Run || !riff.Accent(s) || g.Vel(Lane.Snare, s) > 0f || g.Vel(Lane.Kick, s) > 0f) continue;
                g.Set(Lane.Kick, s, 0.90f, 0.42f + 0.02f * (free++ % 5));
            }
            if (free >= 2) return;
            for (int e = 0; e < 8; e++) _w[e] = g.Vel(Lane.Kick, e * 2) > 0f || g.Vel(Lane.Snare, e * 2) > 0f ? 0f : PushRock[e];
            for (int n = 0; n < 2; n++)
            {
                int e = r.Pick(_w, 8);
                if (_w[e] <= 0f) return;
                _w[e] = 0f;
                g.Set(Lane.Kick, e * 2, 0.88f, 0.44f + 0.08f * n);
                if (n == 0 || r.Chance(0.6f)) g.Set(Lane.Kick, 16 + e * 2, 0.88f, 0.44f + 0.08f * n);
            }
        }

        private static void Backbeat(Groove g, int o, int a, int b)
        {
            g.Set(Lane.Snare, o + a, 0.95f, 0.38f);
            if (b >= 0) g.Set(Lane.Snare, o + b, 0.98f, 0.38f);
        }

        /// <summary>Cymbals of a rock drummer. Closed: eighths or quarters. Open: none, before the bar line, half open on the beats, before three and one. Ride: quarters on the bell, eighths.</summary>
        private static void Tops(Groove g, int closed, int open, int ride)
        {
            g.closed = closed; g.open = open; g.ride = ride;
            g.ClearLane(Lane.HatC); g.ClearLane(Lane.HatO); g.ClearLane(Lane.Ride); g.ClearLane(Lane.Shaker);
            for (int s = 0; s < Grid; s += 2)
            {
                int q = s % 4, b = s % 16;
                if (closed == 0 || q == 0) g.Set(Lane.HatC, s, q == 0 ? 0.72f : 0.52f, q == 0 ? 0.12f : 0.20f);
                bool o = open == 1 ? s == 30 : open == 2 ? q == 0 : open == 3 && (b == 6 || b == 14) && s > 16;
                if (o) g.Set(Lane.HatO, s, open == 2 ? 0.66f : 0.70f, open == 2 ? 0.64f : 0.50f);
                if (ride == 1 || q == 0) g.Set(Lane.Ride, s, q == 0 ? 0.70f : 0.50f, 0.78f);
            }
        }

        /// <summary>A few soft strokes of the left hand before the backbeat, only in the thick of it.</summary>
        private void Ghosts(Groove g, int count, ref ScoreRandom r)
        {
            g.ClearLane(Lane.Ghost);
            for (int n = 0; n < count; n++)
            {
                int s = 16 * r.Int(2) + (r.Chance(0.5f) ? 10 : r.Chance(0.5f) ? 15 : 7);
                if (g.Vel(Lane.Snare, s) <= 0f && g.Vel(Lane.Kick, s) <= 0f) g.Set(Lane.Ghost, s, r.Range(0.20f, 0.32f), 0.70f + 0.06f * n);
            }
        }

        private void Percussion(Groove g, ref ScoreRandom r)
        {
            float metal = _style.metal, toms = _style.toms;
            g.ClearLane(Lane.Perc1); g.ClearLane(Lane.Perc2); g.ClearLane(Lane.MetalA); g.ClearLane(Lane.MetalB);
            // hammer and anvil with the snare where the map is made of steel
            if (r.Chance(0.75f * metal)) for (int s = 0; s < Grid; s++) if (g.Vel(Lane.Snare, s) > 0f && s % 16 >= 8) g.Set(Lane.MetalA, s, 0.70f, 0.62f - 0.14f * metal);
            if (r.Chance(0.5f * metal)) { int s = r.Chance(0.5f) ? 6 : 10; g.Set(Lane.MetalB, 16 + s, 0.46f, 0.50f); }
            if (g.kind == GrooveKind.Toms) return;
            if (r.Chance(0.55f * toms + 0.1f))
            {
                // the toms answer at the end of the second bar
                int from = r.Chance(0.5f) ? 26 : 28;
                for (int s = from; s < 32; s += from == 26 ? 2 : 1) g.Set(s < 28 ? Lane.TomH : s < 30 ? Lane.TomM : Lane.TomL, s, 0.62f + 0.04f * (s - from), Math.Max(0.50f, 0.82f - 0.20f * toms));
            }
            g.Set(Lane.Big, 0, 0.80f, Math.Max(0.46f, 0.80f - 0.24f * toms));
        }

        /// <summary>The floor of toms: eighths on the big ones, accents that turn, the snare only on four.</summary>
        private void TomFigure(Groove g, ref ScoreRandom r)
        {
            byte[] accents = TomGroups[r.Int(TomGroups.Length)];
            for (int bar = 0; bar < 2; bar++)
            {
                int o = bar * 16;
                for (int e = 0; e < 8; e++)
                {
                    bool a = Array.IndexOf(accents, (byte)e) >= 0;
                    g.Set(a && e > 0 ? Lane.TomM : Lane.TomL, o + e * 2, a ? 0.90f : 0.58f, a ? 0.36f : 0.42f);
                    if (a) g.Set(Lane.Kick, o + e * 2, e == 0 ? 1f : 0.88f, e == 0 ? KickNeed : 0.44f);
                }
                g.Set(Lane.Snare, o + 12, 0.95f, 0.50f);
                g.Set(Lane.Big, o, 0.92f, 0.40f);
            }
            for (int s = 28; s < 32; s++) if (r.Chance(0.8f)) g.Set(s < 30 ? Lane.TomH : Lane.TomM, s, 0.60f + 0.06f * (s - 28), 0.56f);
        }

        // ---------------------------------------------------------------- one change per phrase

        private const int GrooveChanges = 7;

        private void VaryGroove(Groove g, int change, ref ScoreRandom r)
        {
            g.change = change;
            switch (change)
            {
                case 1:     // one more kick on a free eighth
                    for (int t = 0; t < 16; t++)
                    {
                        int s = 2 * (1 + r.Int(15));
                        if (g.Vel(Lane.Kick, s) > 0f || g.Vel(Lane.Snare, s) > 0f) continue;
                        g.Set(Lane.Kick, s, 0.86f, 0.46f); break;
                    }
                    break;
                case 2:     // thin out: everything between the beats needs more
                    for (int s = 0; s < Grid; s++) if (s % 4 != 0 && g.need[s] > 0f) g.need[s] += 0.16f;
                    break;
                case 3:     // the foot doubles into the next bar
                    if (g.Vel(Lane.Snare, 14) <= 0f) { g.Set(Lane.Kick, 30, 0.84f, 0.52f); g.Set(Lane.Kick, 31, 0.88f, 0.52f); }
                    break;
                case 4:     // answer: the feet of both bars change places
                    for (int s = 1; s < 16; s++)
                    {
                        if (g.Vel(Lane.Snare, s) > 0f || g.Vel(Lane.Snare, s + 16) > 0f) continue;
                        float v = g.vel[s]; g.vel[s] = g.vel[s + 16]; g.vel[s + 16] = v;
                        float n = g.need[s]; g.need[s] = g.need[s + 16]; g.need[s + 16] = n;
                    }
                    break;
                case 5:     // other cymbals
                    Tops(g, r.Chance(0.8f) ? 0 : 1, (g.open + 1 + r.Int(3)) % 4, 1 - g.ride);
                    break;
                case 6:     // another answer of toms and metal
                    if (g.kind != GrooveKind.Toms) { g.ClearLane(Lane.TomL); g.ClearLane(Lane.TomM); g.ClearLane(Lane.TomH); }
                    Percussion(g, ref r); Ghosts(g, 2, ref r);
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
                    double at = At(b, s) + LaneJitter[lane] * jitter + (lane >= (int)Lane.Snare && lane <= (int)Lane.Ghost ? g.lag : 0f);
                    Add(layer, ins, at, 0.25f, 60f, v, LanePan[lane]);
                }
            }
            if (b.run && (_mask & ScoreLayer.Tops) != 0)
            {
                // the player runs: a quiet shaker runs along, in straight eighths
                ScoreRandom r = ScoreRandom.For(_seed, b.bar, 60);
                for (int s = 0; s < 16; s++)
                {
                    float human = r.Bell(), jitter = r.Bell();
                    if (s >= b.fillStep && hush) break;
                    if ((s & 1) != 0) continue;
                    Add(ScoreLayer.Tops, Ins.Shaker, At(b, s) + 0.004 * jitter, 0.1f, 60f, (s % 4 == 2 ? 0.46f : s % 4 == 0 ? 0.36f : 0.26f) * (0.80f + 0.20f * b.EnergyAt(s)) * (1f + 0.08f * human), -0.30f);
                }
            }
            if (b.crash > 0f && (_mask & ScoreLayer.Perc) != 0) Add(ScoreLayer.Perc, Ins.Crash, At(b, 0), 2f, 60f, b.crash, 0.1f);
            else if (b.wash && (_mask & ScoreLayer.Perc) != 0) Add(ScoreLayer.Perc, Ins.Crash, At(b, 0), 2f, 60f, 0.46f + 0.10f * b.energy, -0.2f);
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
            }
        }

        private readonly float[] _fillWeights = new float[(int)Fill.Count];

        /// <summary>A fill that was not used lately, fitting the grammar and the size wanted (0 small, 1 before a new part).</summary>
        private Fill PickFill(Groove g, float size, ref ScoreRandom r)
        {
            float toms = _style.toms, metal = _style.metal;
            _fillWeights[(int)Fill.None] = 0f;
            _fillWeights[(int)Fill.Snare16] = 0.7f + 0.8f * size;
            _fillWeights[(int)Fill.TomRun] = 0.9f * toms + 0.9f * size;
            _fillWeights[(int)Fill.Stop] = 0.5f + 0.4f * size;
            _fillWeights[(int)Fill.KickOut] = 1.3f - 0.8f * size;
            _fillWeights[(int)Fill.Metal] = 0.7f * metal * (1f - 0.4f * size);
            _fillWeights[(int)Fill.Triplets] = 0.12f * toms + 0.2f * size;
            _fillWeights[(int)Fill.Flam] = 0.5f + 0.3f * size;
            _fillWeights[(int)Fill.BigPickup] = 0.7f * toms + 0.3f * size;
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
