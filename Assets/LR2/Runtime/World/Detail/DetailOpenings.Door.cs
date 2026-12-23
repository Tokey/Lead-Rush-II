using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailOpenings
    {
        /// <summary>A door hole without a shutter. In this file u is metres from the jamb into the opening (negative: into the wall).</summary>
        private sealed partial class Hole
        {
            private enum Lining { Steel, Timber, Cast, Bare }

            private Vector3 At(int side, float u, float y, float z) => new Vector3(X(side) - side * u, y, z);
            private static Vector3 Into(int side) => new Vector3(-side, 0f, 0f);
            private bool Has(int side) => (side > 0 ? _o.Right : _o.Left) != null;

            private void Door(Jamb jamb)
            {
                var r = new DetailRng(_o.Seed, 7);
                var kind = jamb == Jamb.Cast ? Lining.Cast : jamb == Jamb.Bare ? Lining.Bare : Lining.Steel;
                // timber only where the wall already draws wood for a window
                if (kind == Lining.Steel && r.Chance(0.35f) && _w.Openings.Exists(q => q.Kind == OpeningKind.Window)) kind = Lining.Timber;
                // a wide door had two leaves and no strike
                bool pair = W >= 2f;
                int hung = r.Chance(0.5f) ? 1 : -1;
                bool forced = r.Chance(0.2f), split = r.Chance(0.5f);

                for (int side = -1; side <= 1; side += 2)
                {
                    if (!Has(side)) continue;
                    bool hinge = pair || side == hung, lockSide = !hinge;
                    switch (kind)
                    {
                        case Lining.Steel: SteelJamb(side, lockSide, lockSide && forced, ref r); break;
                        case Lining.Timber: TimberJamb(side, lockSide && split, ref r); break;
                        case Lining.Cast: CastDoor(side); break;
                        default: BareDoor(side); break;
                    }
                    // where the hinge and strike leaves lie
                    float face = kind == Lining.Steel ? 0.008f : kind == Lining.Timber ? 0.018f : 0.026f;
                    if (kind == Lining.Steel || kind == Lining.Timber)
                    {
                        if (hinge) DoorHinges(side, face, kind == Lining.Timber ? F + 0.024f : F + 0.019f);
                        else Strike(side, face, kind == Lining.Timber && split);
                    }
                    else if (kind == Lining.Cast)
                    {
                        if (hinge) { Mortise(side, face, y1 - 0.185f); Mortise(side, face, y0 + 0.31f); }
                        else Strike(side, face - 0.003f, false);
                    }
                }
                if (_o.Over != null)
                {
                    if (kind == Lining.Steel) SteelHead();
                    else if (kind == Lining.Timber) TimberHead(ref r);
                    DoorLintel(kind == Lining.Steel ? y1 + 0.043f : kind == Lining.Timber ? y1 + 0.059f : y1 - 0.024f);
                }
                DoorSill(kind == Lining.Steel || kind == Lining.Timber);
                if (kind == Lining.Steel && new DetailRng(_o.Seed, 8).Chance(0.25f)) TornLeaf(hung);
            }

            // -------------------------------------------------------------------------------------------- pressed steel

            /// <summary>Profile of the frame, x into the opening, y to the outside: face 50 mm and 14 mm proud, rebate 49 mm deep, stop, and a
            /// small step back to the wall on the far side.</summary>
            private DetailSection SteelSection()
            {
                Vector2 P(float u, float z) => new Vector2(u, z);
                return new DetailSection(new[]
                {
                    P(-0.042f, F + 0.002f), P(-0.042f, F + 0.014f), P(0.008f, F + 0.014f), P(0.008f, F - 0.035f), P(0.024f, F - 0.035f), P(0.024f, -F + 0.03f),
                    P(0.014f, -F + 0.03f), P(0.014f, -F - 0.012f), P(-0.042f, -F - 0.012f), P(-0.042f, -F - 0.002f), P(-0.002f, -F - 0.002f), P(-0.002f, F + 0.002f)
                }, new[] { P(-0.042f, -F - 0.012f), P(0.02f, -F - 0.012f), P(0.02f, F + 0.014f), P(-0.042f, F + 0.014f) }, 0.016f);
            }

            private void SteelJamb(int side, bool strikes, bool forced, ref DetailRng r)
            {
                var section = SteelSection();
                int n = Mathf.Max(2, Mathf.RoundToInt(H / 1.2f));
                bool foot = r.Chance(0.4f);
                float where = r.Range(0.35f, 0.65f);
                for (int i = 0; i < n; i++)
                {
                    float a = y0 + H * i / n, b = y0 + H * (i + 1) / n;
                    bool top = i == n - 1;
                    var p = new List<Vector3> { new Vector3(X(side), a, 0f) };
                    // kinked by a trolley at the foot, or by the bar that forced the lock
                    float kink = i == 0 && foot ? y0 + 0.1f : forced && a < y0 + 1.016f && b >= y0 + 1.016f ? y0 + 1.016f : 0f;
                    if (kink > 0f)
                    {
                        float k = Mathf.Clamp(kink, a + 0.09f, b - 0.09f);
                        p.Add(At(side, 0f, k - 0.07f, 0f)); p.Add(At(side, 0.006f, k, 0f)); p.Add(At(side, 0f, k + 0.05f + 0.03f * where, 0f));
                    }
                    p.Add(new Vector3(X(side), b, 0f));
                    // the corner is one piece with the start of the head, so the mitre is true
                    bool corner = top && _o.Over != null;
                    if (corner) p.Add(At(side, 0.25f, y1, 0f));
                    if (side < 0) p.Reverse();
                    s.Begin(DetailMat.Rust, indoor: false);
                    FixSide(side, a, b);
                    if (corner) FixOver(Mathf.Min(X(side), X(side) - side * 0.25f), Mathf.Max(X(side), X(side) - side * 0.25f));
                    DetailKit.Sweep(s, section, p, Out);
                    if (corner)
                        for (int f = 1; f >= -1; f -= 2)
                        {
                            float z = f > 0 ? F + 0.0145f : -F - 0.0125f;
                            DetailKit.Weld(s, At(side, -0.001f, y1 + 0.001f, z), At(side, -0.041f, y1 + 0.041f, z), Out * f, 0.007f, _seed + side + 2);
                        }
                    s.End();
                    Fillet(side, a, corner ? y1 + 0.043f : b, i);
                }
                // rubber silencers on the stop
                if (strikes)
                {
                    s.Begin(DetailMat.Rubber, endsAt: 25f, indoor: false);
                    FixSide(side, y0, y1);
                    for (int k = 0; k < 3; k++) DetailKit.Drum(s, At(side, 0.016f, y0 + 0.3f + k * 0.8f, F - 0.035f), Out, 0.006f, 0.004f, 0f, 8, false);
                    s.End();
                }
                if (foot && r.Chance(0.6f))
                {
                    // anchor of the frame on the floor
                    float z = -F + 0.09f;
                    s.Begin(DetailMat.Rust, endsAt: 25f, indoor: false);
                    FixSide(side, y0, y0 + 0.2f);
                    DetailKit.Box(s, At(side, 0.01f, y0 + 0.014f, z), new Vector3(0.04f, 0.004f, 0.05f), 0.001f, DetailKit.Faces.Bottom);
                    DetailKit.Bolt(s, At(side, 0.015f, y0 + 0.016f, z), Up, 0.01f, false);
                    s.End();
                }
            }

            /// <summary>Grout squeezed out between frame and wall on both faces; over one stretch of the front it has fallen out.</summary>
            private void Fillet(int side, float a, float b, int i)
            {
                var r = new DetailRng(_o.Seed, 11 + side);
                float g0 = y0 + r.Range(0.3f, 1.4f), g1 = g0 + r.Range(0.3f, 0.6f);
                if (r.Chance(0.4f)) g0 = g1 = -1e3f;
                for (int f = 1; f >= -1; f -= 2)
                {
                    void Run(float p, float q, int k)
                    {
                        if (q - p < 0.04f) return;
                        s.Begin(DetailMat.Concrete, endsAt: 18f, indoor: false);
                        FixSide(side, p, Mathf.Min(q, y1));
                        Grout(new Vector3(X(side), p, 0f), new Vector3(X(side), q, 0f), Into(side), f, _seed + 60 + side * 3 + i * 5 + f + k);
                        s.End();
                    }
                    if (f < 0 || g1 <= a || g0 >= b) Run(a, b, 0);
                    else { Run(a, g0, 1); Run(g1, b, 2); }
                }
            }

            private void Grout(Vector3 a, Vector3 b, Vector3 into, int f, int seed)
            {
                float z0 = F - 0.004f, z1 = F + 0.007f;
                var c = new[] { new Corner(-0.062f, z0), new Corner(-0.04f, z0), new Corner(-0.04f, z1, -0.004f, -0.002f, 2), new Corner(-0.061f, z1, 0.009f, -0.005f, 1) };
                Rough(s, a, b, into, Out * f, c, seed, 0.13f, Wear.Torn, 1 << 0);
            }

            private void SteelHead()
            {
                var section = SteelSection();
                float a = x0 + 0.25f, b = x1 - 0.25f;
                int n = W > 2f ? 2 : 1;
                if (b - a > 0.01f)
                    for (int i = 0; i < n; i++)
                    {
                        float p = Mathf.Lerp(a, b, i / (float)n), q = Mathf.Lerp(a, b, (i + 1f) / n);
                        s.Begin(DetailMat.Rust, indoor: false);
                        FixOver(p, q);
                        DetailKit.Sweep(s, section, new[] { new Vector3(q, y1, 0f), new Vector3(p, y1, 0f) }, Out, false, false);
                        s.End();
                    }
                for (int f = 1; f >= -1; f -= 2)
                {
                    s.Begin(DetailMat.Concrete, endsAt: 18f, indoor: false);
                    FixOver(x0, x1);
                    Grout(new Vector3(x0 - 0.06f, y1, 0f), new Vector3(x1 + 0.06f, y1, 0f), -Up, f, _seed + 90 + f);
                    s.End();
                }
            }

            // -------------------------------------------------------------------------------------------- timber

            private void TimberJamb(int side, bool split, ref DetailRng r)
            {
                Vector3 into = Into(side);
                float lockY = y0 + r.Range(0.98f, 1.04f);
                // lining boards through the wall
                s.Begin(DetailMat.Wood, indoor: false);
                FixSide(side, y0, y1);
                float wide = F * 2f + 0.004f;
                if (split)
                {
                    DetailKit.Board(s, At(side, 0.009f, y0, 0f), At(side, 0.009f, lockY, 0f), wide, 0.018f, into, _seed + 500 + side, 0.05f);
                    DetailKit.Board(s, At(side, 0.009f, lockY + 0.02f, 0f), At(side, 0.009f, y1, 0f), wide, 0.018f, into, _seed + 501 + side, 0.05f);
                }
                else DetailKit.Board(s, At(side, 0.009f, y0, 0f), At(side, 0.009f, y1, 0f), wide, 0.018f, into, _seed + 502 + side);
                // planted stop in three lengths, one may be gone
                int gone = r.Chance(0.5f) ? r.Int(0, 3) : -1;
                for (int k = 0; k < 3; k++)
                    if (k != gone) DetailKit.Board(s, At(side, 0.024f, y0 + H * k / 3f + 0.003f, F - 0.07f), At(side, 0.024f, y0 + H * (k + 1) / 3f - 0.014f, F - 0.07f), 0.038f, 0.012f, into, _seed + 510 + k + side, k == gone + 1 ? 0.04f : 0.004f);
                s.End();
                // architrave on both faces: whole, snapped or gone
                for (int f = 1; f >= -1; f -= 2)
                {
                    float z = f * (F + 0.0095f), lo = y0 + 0.004f, hi = y1 - 0.012f, pick = r.Next();
                    float keep = r.Range(0.3f, 0.7f);
                    bool fromTop = r.Chance(0.4f);
                    if (pick < 0.85f)
                    {
                        float a = lo, b = hi;
                        if (pick >= 0.6f) { if (fromTop) a = Mathf.Lerp(hi, lo, keep); else b = Mathf.Lerp(lo, hi, keep); }
                        s.Begin(DetailMat.Wood, indoor: false);
                        FixSide(side, a, b);
                        float rough = pick >= 0.6f ? 0.06f : 0.005f;
                        DetailKit.Board(s, At(side, -0.023f, a, z), At(side, -0.023f, b, z), 0.07f, 0.019f, Out * f, _seed + 520 + side * 3 + f, rough, 0.006f);
                        // the raised band along its outer edge
                        DetailKit.Board(s, At(side, -0.048f, a + 0.004f, z + f * 0.012f), At(side, -0.048f, b - 0.004f, z + f * 0.012f), 0.018f, 0.008f, Out * f, _seed + 525 + side * 3 + f, rough, 0.003f);
                        s.End();
                    }
                    if (pick < 0.6f) continue;
                    // the cramps that held the frame show
                    s.Begin(DetailMat.DarkMetal, endsAt: 30f, indoor: false);
                    FixSide(side, y0 + 0.3f, y1 - 0.3f);
                    for (int k = 0; k < 2; k++)
                    {
                        float y = k == 0 ? y0 + 0.45f : y1 - 0.45f;
                        DetailKit.Box(s, At(side, -0.05f, y, f * (F + 0.0035f)), new Vector3(0.12f, 0.03f, 0.003f), Quaternion.AngleAxis(r.Range(-8f, 8f), Out), 0.001f, f > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front);
                        DetailKit.Bolt(s, At(side, -0.08f, y, f * (F + 0.005f)), Out * f, 0.01f, false, 0f, k);
                    }
                    s.End();
                }
            }

            private void TimberHead(ref DetailRng r)
            {
                s.Begin(DetailMat.Wood, indoor: false);
                FixOver(x0, x1);
                DetailKit.Board(s, new Vector3(x0 + 0.018f, y1 - 0.009f, 0f), new Vector3(x1 - 0.018f, y1 - 0.009f, 0f), F * 2f + 0.002f, 0.018f, Up, _seed + 530);
                DetailKit.Board(s, new Vector3(x0 + 0.03f, y1 - 0.024f, F - 0.07f), new Vector3(x1 - 0.03f, y1 - 0.024f, F - 0.07f), 0.038f, 0.012f, Up, _seed + 531);
                s.End();
                for (int f = 1; f >= -1; f -= 2)
                {
                    float pick = r.Next(), keep = r.Range(0.35f, 0.75f);
                    if (pick >= 0.85f) continue;
                    float a = x0 - 0.058f, b = x1 + 0.058f;
                    if (pick >= 0.6f) b = Mathf.Lerp(a, b, keep);
                    s.Begin(DetailMat.Wood, indoor: false);
                    FixOver(a, b);
                    float z = f * (F + 0.0105f);
                    DetailKit.Board(s, new Vector3(a, y1 + 0.023f, z), new Vector3(b, y1 + 0.023f, z), 0.07f, 0.019f, Out * f, _seed + 540 + f, pick >= 0.6f ? 0.06f : 0.005f, 0.006f);
                    s.End();
                }
            }

            // -------------------------------------------------------------------------------------------- ironmongery

            /// <summary>Plate let into the jamb where a hinge was torn out, with its four holes.</summary>
            private void Mortise(int side, float face, float y)
            {
                s.Begin(DetailMat.DarkMetal, endsAt: 40f, indoor: false);
                FixSide(side, y - 0.07f, y + 0.07f);
                DetailKit.Box(s, At(side, face + 0.001f, y, F - 0.014f), new Vector3(0.002f, 0.114f, 0.042f), 0f, side > 0 ? DetailKit.Faces.Right : DetailKit.Faces.Left);
                for (int k = 0; k < 4; k++) DetailKit.Rivet(s, At(side, face + 0.002f, y + (k < 2 ? -0.038f : 0.038f), F - 0.014f + (k % 2 == 0 ? -0.01f : 0.01f)), Into(side), 0.009f);
                s.End();
            }

            private void Knuckle(float u, int side, float y, float z, float length) => DetailKit.Drum(s, At(side, u, y - length * 0.5f, z), Up, 0.009f, length, 0.0015f, 10);

            private void DoorHinges(int side, float face, float zk)
            {
                var r = new DetailRng(_o.Seed, 9 + side);
                var places = new[] { y0 + 0.31f, (y0 + y1) * 0.5f + 0.06f, y1 - 0.185f };
                float u = face - 0.004f;
                foreach (float y in places)
                {
                    float pick = r.Next();
                    if (pick >= 0.8f) { Mortise(side, face, y); continue; }
                    s.Begin(DetailMat.Rust, endsAt: 40f, indoor: false);
                    FixSide(side, y - 0.08f, y + 0.08f);
                    // the leaf in the frame, painted over with it, and its screws
                    DetailKit.Box(s, At(side, face + 0.0017f, y, F - 0.0125f), new Vector3(0.0034f, 0.114f, 0.045f), 0.001f, side > 0 ? DetailKit.Faces.Right : DetailKit.Faces.Left);
                    s.Mat(DetailMat.DarkMetal);
                    for (int k = 0; k < 4; k++)
                        DetailKit.Bolt(s, At(side, face + 0.0034f, y + (k < 2 ? -0.038f : 0.038f), F - (k % 2 == 0 ? 0.006f : 0.024f)), Into(side), 0.009f, false, 0f, k * 1.3f);
                    // the strap from the leaf to the pin
                    DetailKit.Box(s, At(side, u + 0.003f, y, (zk + F + 0.008f) * 0.5f), new Vector3(0.004f, 0.114f, zk - F - 0.006f), 0f, DetailKit.Faces.Front | DetailKit.Faces.Back);
                    if (pick < 0.45f)
                    {
                        // only the half in the frame: two knuckles and the bare pin
                        Knuckle(u, side, y - 0.038f, zk, 0.036f); Knuckle(u, side, y + 0.038f, zk, 0.036f);
                        DetailKit.Drum(s, At(side, u, y - 0.057f, zk), Up, 0.0045f, 0.14f, 0.001f, 8);
                    }
                    else
                    {
                        for (int k = -1; k <= 1; k++) Knuckle(u, side, y + k * 0.0385f, zk, 0.0365f);
                        DetailKit.Drum(s, At(side, u, y + 0.057f, zk), Up, 0.006f, 0.008f, 0.002f, 8, false);
                        // the other leaf, torn from the door and bent out
                        s.Mat(DetailMat.Rust);
                        var q = Quaternion.LookRotation(Out, new Vector3(side, 0f, 0f));
                        DetailKit.TornPlate(s, At(side, u, y, zk - 0.001f), new Vector2(0.1f, 0.055f), q, 0.0034f, 0.022f, r.Range(12f, 42f), _seed + 560 + side, 0.3f);
                    }
                    s.End();
                }
            }

            /// <summary>Strike plate with its lip and the holes for latch and bolt. Some are bent, one hangs by a screw from a split lining.</summary>
            private void Strike(int side, float face, bool hanging)
            {
                var r = new DetailRng(_o.Seed, 13);
                float y = y0 + 1.016f, pick = r.Next();
                bool bent = !hanging && pick < 0.3f;
                Vector3 into = Into(side), c = At(side, face + (hanging ? 0.006f : 0.0017f), y - (hanging ? 0.035f : 0f), F - 0.016f);
                var q = hanging ? Quaternion.AngleAxis(25f, into) : bent ? Quaternion.AngleAxis(-side * 12f, Up) : Quaternion.identity;
                s.Begin(DetailMat.Rust, endsAt: 40f, indoor: false);
                FixSide(side, y - 0.1f, y + 0.1f);
                DetailKit.Box(s, c, new Vector3(0.0034f, 0.124f, 0.034f), q, 0.001f, side > 0 ? DetailKit.Faces.Right : DetailKit.Faces.Left);
                // lip curled towards the face of the frame
                DetailKit.Box(s, c + q * new Vector3(side * 0.003f, -0.006f, 0.022f), new Vector3(0.0034f, 0.07f, 0.016f), q * Quaternion.AngleAxis(side * 30f, Up), 0.001f);
                for (int k = -1; k <= 1; k += 2)
                    if (k > 0 || !(bent || hanging)) DetailKit.Bolt(s, c + q * new Vector3(-side * 0.0017f, k * 0.05f, -0.002f), into, 0.008f, false, 0f, k);
                s.Mat(DetailMat.DarkMetal);
                DetailKit.Box(s, c + q * new Vector3(-side * 0.0022f, 0.016f, 0f), new Vector3(0.001f, 0.026f, 0.018f), q, 0f);
                DetailKit.Box(s, c + q * new Vector3(-side * 0.0022f, -0.022f, 0f), new Vector3(0.001f, 0.022f, 0.016f), q, 0f);
                s.End();
            }

            /// <summary>What is left of the steel leaf: a thin torn skin lying back over the frame and the wall beside its hinges, its folded edge
            /// screwed to them, the torn edge curled off the wall.</summary>
            private void TornLeaf(int side)
            {
                if (!Has(side) || !_w.Free(side > 0 ? Rect.MinMaxRect(x1 + 0.05f, y0, x1 + 0.5f, y1) : Rect.MinMaxRect(x0 - 0.5f, y0, x0 - 0.05f, y1), 0f)) return;
                var r = new DetailRng(_o.Seed, 15);
                float low = r.Chance(0.5f) ? 0.03f : H * 0.34f, high = r.Chance(0.5f) || low > 0.1f ? H - 0.03f : H * 0.72f;
                float wide = r.Range(0.22f, 0.38f), tall = high - low;
                const float thick = 0.005f;
                // the torn edge: rows at uneven heights, teeth and bites in turn, the curl changing along it
                var ys = new List<float>(); var us = new List<float>(); var lift = new List<float>();
                float v = 0.6f, curl = 0.02f;
                for (float y = low; ; )
                {
                    v = Mathf.Clamp(v + r.Bell() * 0.3f, 0.4f, 0.85f);
                    curl = Mathf.Clamp(curl + r.Bell() * 0.02f, 0.006f, 0.04f);
                    float pick = r.Next();
                    float u = wide * v + (pick < 0.2f ? r.Range(0.05f, 0.1f) : pick < 0.38f ? -r.Range(0.05f, 0.09f) : r.Range(-0.012f, 0.012f));
                    ys.Add(y); us.Add(Mathf.Max(0.11f, u)); lift.Add(curl);
                    if (y >= high) break;
                    y += r.Range(0.035f, 0.11f);
                    if (y > high - 0.03f) y = high;
                }
                // across: the edge on the frame, its step down to the wall, then free; z is the back of the skin over the face of the wall
                float[] across = { 0.012f, 0.042f, 0.064f, 0f, 0f, 0f };
                float[] back = { 0.0145f, 0.0145f, 0.0075f };
                const int cols = 6;
                Vector3 P(int i, int k)
                {
                    float u = k < 3 ? across[k] : Mathf.Lerp(across[2], us[i], (k - 2) / 3f);
                    float t = Mathf.Clamp01((k - 2) / 3f);
                    float z = F + (k < 3 ? back[k] : 0.0015f + lift[i] * t * t);
                    // the two ends are torn on a slant
                    int end = ys.Count - 1;
                    float y = ys[i] + (i == 0 ? t * 0.8f * Mathf.Min(0.08f, ys[1] - ys[0]) : i == end ? -t * 0.8f * Mathf.Min(0.11f, ys[i] - ys[i - 1]) : 0f);
                    return new Vector3(X(side) + side * u, y0 + y, z);
                }
                for (int first = 0; first < ys.Count - 1; )
                {
                    int last = first + 1;
                    while (last < ys.Count - 1 && ys[last] - ys[first] < 1.1f) last++;
                    s.Begin(DetailMat.Rust, indoor: false);
                    FixSide(side, y0 + ys[first], y0 + ys[last], wide);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        float e = s.Error(l);
                        int step = e < 0.008f ? 1 : e < 0.02f ? 3 : 6;
                        for (int i = first; i < last; i += step)
                        {
                            int j = Mathf.Min(last, i + step);
                            for (int k = 0; k + 1 < cols; k++)
                            {
                                if (e > 0.008f && (k == 0 || k == 1 || k == 3)) continue;
                                int m = e > 0.008f ? (k == 2 ? 5 : 2) : k + 1, from = e > 0.008f && k == 2 ? 2 : e > 0.008f ? 0 : k;
                                Sheet(P(i, from), P(i, m), P(j, m), P(j, from));
                            }
                            if (e > 0.004f) continue;
                            // the cut edges of the skin
                            Vector3 h = P(j, 0) - P(i, 0), g = P(j, cols - 1) - P(i, cols - 1);
                            Rim(P(i, 0), P(j, 0), new Vector3(-h.y, h.x, 0f) * side);
                            Rim(P(i, cols - 1), P(j, cols - 1), new Vector3(g.y, -g.x, 0f) * side);
                        }
                        if (e > 0.004f) continue;
                        for (int k = 0; k + 1 < cols; k++)
                        {
                            if (first == 0) Rim(P(first, k), P(first, k + 1), -Up);
                            if (last == ys.Count - 1) Rim(P(last, k), P(last, k + 1), Up);
                        }
                    }
                    s.End();
                    first = last;
                }
                // the hinge leaves that held it, still screwed through the folded edge
                foreach (float y in new[] { y0 + 0.31f, (y0 + y1) * 0.5f + 0.06f, y1 - 0.185f })
                {
                    if (y - y0 < low + 0.09f || y - y0 > high - 0.14f) continue;
                    s.Begin(DetailMat.Rust, endsAt: 40f, indoor: false);
                    FixSide(side, y - 0.08f, y + 0.08f, 0.2f);
                    DetailKit.Box(s, At(side, -0.033f, y, F + 0.0215f), new Vector3(0.07f, 0.095f, 0.004f), 0.001f, DetailKit.Faces.Back);
                    s.Mat(DetailMat.DarkMetal);
                    for (int k = 0; k < 3; k++) DetailKit.Bolt(s, At(side, k == 1 ? -0.028f : -0.05f, y + (k - 1) * 0.032f, F + 0.0235f), Out, 0.011f, false, 0f, k * 1.3f);
                    s.End();
                }

                // front and back of one field of the skin
                void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
                {
                    Vector3 up = Out * thick;
                    Tri(a + up, b + up, c + up, Out); Tri(a + up, c + up, d + up, Out);
                    Tri(a, b, c, -Out); Tri(a, c, d, -Out);
                }
                void Rim(Vector3 a, Vector3 b, Vector3 to)
                {
                    Vector3 up = Out * thick;
                    Tri(a, b, b + up, to); Tri(a, b + up, a + up, to);
                }
                void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 to)
                {
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    float m = n.magnitude;
                    if (m < 1e-7f) return;
                    n /= m;
                    s.Tri(a, b, c, Vector3.Dot(n, to) < 0f ? -n : n);
                }
            }

            // -------------------------------------------------------------------------------------------- cast surround and bare jambs

            private void CastDoor(int side)
            {
                const float into = 0.026f, back = 0.17f, proud = 0.032f, cut = 0.015f;
                int n = Mathf.Max(2, Mathf.RoundToInt(H / 1.1f));
                for (int i = 0; i < n; i++)
                {
                    float a = y0 + H * i / n + (i > 0 ? 0.004f : 0f), b = y0 + H * (i + 1) / n - (i < n - 1 ? 0.004f : 0f);
                    s.Begin(DetailMat.Concrete, indoor: false);
                    FixSide(side, a, b, 0.16f);
                    var c = new[]
                    {
                        new Corner(-back, -F - proud + cut), new Corner(-back + cut, -F - proud), new Corner(into, -F - proud, -0.012f, 0.012f, 1),
                        new Corner(into, F + proud, -0.012f, -0.012f, 2), new Corner(-back + cut, F + proud), new Corner(-back, F + proud - cut)
                    };
                    Rough(s, new Vector3(X(side), a, 0f), new Vector3(X(side), b, 0f), Into(side), Out, c, _seed + side * 7 + i * 31, 0.09f, i == 0 ? Wear.Torn : Wear.Chips);
                    s.End();
                }
                CornerAngle(side, into, proud);
            }

            private void BareDoor(int side)
            {
                float course = _stuff == Stuff.Render ? 0.2f : Course(_stuff);
                var mat = _stuff == Stuff.Render ? DetailMat.Concrete : DetailMat.Host;
                int n = Mathf.Max(2, Mathf.RoundToInt(H / 1.2f));
                var r = new DetailRng(_o.Seed, 17 + side);
                // height of one broken end: a brick, or a block
                float high = _stuff == Stuff.Brick ? 0.065f : 0.188f, joint = ToJoint(_w, y0, course);
                for (int i = 0; i < n; i++)
                {
                    float a = y0 + H * i / n, b = y0 + H * (i + 1) / n;
                    s.Begin(mat, indoor: false);
                    FixSide(side, a, b);
                    float p = 0.003f, m = 0.042f;
                    var c = new[]
                    {
                        new Corner(-0.16f, -F - p), new Corner(0.018f, -F - p, -m, 0.008f, 1), new Corner(0.018f, -0.012f, -m, 0f, 1), new Corner(0.018f, 0.012f, -m, 0f, 2), new Corner(0.018f, F + p, -m, -0.008f, 2), new Corner(-0.16f, F + p)
                    };
                    Rough(s, new Vector3(X(side), a, 0f), new Vector3(X(side), b, 0f), Into(side), Out, c, _seed + side * 5 + i * 37, course, Wear.Courses, 1 << 5, ToJoint(_w, a, course));
                    // ends of bricks that broke further out than their neighbours
                    int step = _stuff == Stuff.Brick ? 2 : 1;
                    for (int k = 0; y0 + joint + k * course + high < b; k += step)
                    {
                        float y = y0 + joint + k * course + 0.007f;
                        if (y < a) continue;
                        for (int f = -1; f <= 1; f += 2)
                        {
                            if (!r.Chance(0.45f)) continue;
                            float out_ = r.Range(0.008f, 0.028f);
                            DetailKit.Box(s, At(side, (out_ - 0.04f) * 0.5f, y + high * 0.5f, f * (F - 0.055f)), new Vector3(out_ + 0.04f, high, 0.102f),
                                Quaternion.AngleAxis(r.Range(-4f, 4f), Out), 0.005f, side > 0 ? DetailKit.Faces.Right : DetailKit.Faces.Left);
                        }
                    }
                    s.End();
                }
                // cramps of the old frame, left in a bed joint and bent
                s.Begin(DetailMat.Rust, endsAt: 40f, indoor: false);
                FixSide(side, y0 + 0.2f, y1 - 0.2f);
                for (int k = 0; k < 2; k++)
                {
                    if (k == 1 && r.Chance(0.4f)) continue;
                    float y = y0 + joint + Mathf.Round((k == 0 ? 0.45f : H - 0.55f) / course) * course;
                    float bend = r.Range(-25f, 25f), z = F - r.Range(0.05f, 0.09f);
                    DetailKit.Box(s, At(side, -0.035f, y, z), new Vector3(0.1f, 0.004f, 0.03f), 0.001f);
                    DetailKit.Box(s, At(side, 0.022f, y + Mathf.Sin(bend * Mathf.Deg2Rad) * 0.007f, z), new Vector3(0.015f, 0.004f, 0.03f), Quaternion.AngleAxis(-side * bend, Out), 0.001f);
                }
                s.End();
            }

            // -------------------------------------------------------------------------------------------- over and under

            private void DoorLintel(float lo)
            {
                var r = new DetailRng(_o.Seed, 19);
                float bear = W > 2.2f ? 0.2f : 0.15f, hi = Mathf.Min(y1 + (W > 2.6f ? 0.26f : 0.2f) + Mathf.Max(0f, lo - y1), _w.Height - 0.015f), front = 0.04f;
                float a = Mathf.Max(0.01f, x0 - bear), b = Mathf.Min(_w.Length - 0.01f, x1 + bear);
                foreach (var q in _w.Openings)
                {
                    if (q == _o || q.Rect.yMax < lo || q.Rect.yMin > hi) continue;
                    if (q.Rect.xMin > x1) b = Mathf.Min(b, q.Rect.xMin - 0.03f); else if (q.Rect.xMax < x0) a = Mathf.Max(a, q.Rect.xMax + 0.03f);
                }
                if (hi - lo < 0.08f) return;
                bool low = _map.FloorAt(_w.World((x0 + x1) * 0.5f, y0 + 0.2f, 0f)) + 2.2f > _w.World(0f, y1, 0f).y;
                bool broken = r.Chance(0.25f), left = r.Chance(0.5f), angle = _stuff == Stuff.Brick && r.Chance(0.5f);
                float spall = r.Range(0.12f, 0.22f);
                float s0 = left ? a : b - spall, s1 = s0 + spall;
                // bars show in the middle
                float g0 = Mathf.Lerp(a, b, r.Range(0.28f, 0.45f)), g1 = g0 + r.Range(0.3f, 0.6f);
                s.Begin(DetailMat.Concrete, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(a, y1, b, hi));
                void Beam(float p, float q, int k, float f, float chip, Wear wear)
                {
                    if (q - p < 0.04f) return;
                    var c = new[]
                    {
                        new Corner(-F - 0.03f, lo, 0.016f, 0.016f, 1), new Corner(F + f, lo, -chip * 0.6f, chip * 0.8f, 2), new Corner(F + f, hi - 0.006f, -chip * 0.4f, -chip * 0.5f, 3),
                        new Corner(F + f - 0.006f, hi), new Corner(-F - 0.03f, hi, 0.012f, -0.012f, 4)
                    };
                    Rough(s, new Vector3(p, 0f, 0f), new Vector3(q, 0f, 0f), Out, Up, c, _seed + 100 + k, wear == Wear.Torn ? 0.06f : 0.19f, wear);
                }
                void Span(float p, float q, int k)
                {
                    if (s1 > p && s0 < q) { Beam(p, Mathf.Max(p, s0), k, front, 0.011f, Wear.Chips); Beam(Mathf.Max(p, s0), Mathf.Min(q, s1), k + 1, front, 0.022f, Wear.Torn); Beam(Mathf.Min(q, s1), q, k + 2, front, 0.011f, Wear.Chips); }
                    else Beam(p, q, k, front, 0.011f, Wear.Chips);
                }
                if (broken)
                {
                    Span(a, g0, 0); Beam(g0, g1, 3, 0.004f, 0.003f, Wear.Chips); Span(g1, b, 4);
                    BrokenCover(g0, g1, lo, hi, front, low, _seed + 150);
                }
                else Span(a, b, 0);
                if (angle)
                {
                    // rusty angle that carries the outer course
                    s.Mat(DetailMat.Rust);
                    DetailKit.Bar(s, DetailSection.L(0.072f, 0.075f, 0.006f), new Vector3(a + 0.004f, lo - 0.006f, F + front + 0.007f), new Vector3(b - 0.004f, lo - 0.006f, F + front + 0.007f), Up);
                    for (int k = 0; k < 6; k++)
                    {
                        float x = k < 3 ? a + 0.03f + k * 0.045f : b - 0.03f - (k - 3) * 0.045f;
                        DetailKit.Rivet(s, new Vector3(x, lo + 0.04f, F + front + 0.007f), Out, 0.018f);
                    }
                }
                s.End();
                // mortar: a bed under each bearing and a ragged joint on top
                void Bed(float p, float q, float yLo, float yHi, float f, int k)
                {
                    if (q - p < 0.05f) return;
                    s.Begin(DetailMat.Concrete, endsAt: 36f, indoor: false);
                    _w.Fix(s, Rect.MinMaxRect(p, y1, q, hi));
                    var c = new[] { new Corner(F - 0.004f, yLo), new Corner(F + f, yLo, -0.008f, 0.004f, 1), new Corner(F + f, yHi, -0.008f, -0.006f, 2), new Corner(F - 0.004f, yHi) };
                    Rough(s, new Vector3(p, 0f, 0f), new Vector3(q, 0f, 0f), Out, Up, c, _seed + 130 + k, 0.08f, Wear.Torn, 1 << 3);
                    s.End();
                }
                if (!angle) { Bed(a + 0.008f, x0 - 0.004f, lo - 0.016f, lo, 0.02f, 0); Bed(x1 + 0.004f, b - 0.008f, lo - 0.016f, lo, 0.02f, 1); }
                if (hi + 0.016f < _w.Height)
                {
                    float m0 = Mathf.Lerp(a, b, r.Range(0.2f, 0.4f)), m1 = Mathf.Lerp(a, b, r.Range(0.6f, 0.8f));
                    Bed(a, m0, hi, hi + 0.015f, 0.012f, 2); Bed(m0 + 0.1f, m1, hi, hi + 0.015f, 0.012f, 3); Bed(m1 + 0.14f, b, hi, hi + 0.015f, 0.012f, 4);
                }
            }

            private void DoorSill(bool framed)
            {
                var r = new DetailRng(_o.Seed, 21);
                float reach = F + 0.04f, top = y0 + 0.012f;
                int n = Mathf.Max(1, Mathf.RoundToInt(W / 2f));
                int lifted = r.Chance(0.25f) ? (r.Chance(0.5f) ? 1 : -1) : 0;
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.Lerp(x0, x1, i / (float)n), b = Mathf.Lerp(x0, x1, (i + 1f) / n);
                    s.Begin(DetailMat.Concrete, indoor: false);
                    FixSide(-1, y0, y0 + 0.4f, 0.3f); FixSide(1, y0, y0 + 0.4f, 0.3f);
                    float foot = y0 - 0.06f;
                    var c = new[] { new Corner(-reach, foot), new Corner(reach, foot), new Corner(reach, top - 0.008f, -0.04f, -0.004f, 1), new Corner(reach - 0.02f, top, -0.04f, 0f, 1), new Corner(-reach + 0.02f, top, 0.04f, 0f, 2), new Corner(-reach, top - 0.008f, 0.04f, -0.004f, 2) };
                    Rough(s, new Vector3(a, 0f, 0f), new Vector3(b, 0f, 0f), Out, Up, c, _seed + 200 + i, 0.11f, framed ? Wear.Chips : Wear.Torn, 1, caps: false);
                    if (framed)
                    {
                        // grooved steel saddle under where the leaf shut; run towards -x, so x of the section is z of the wall
                        s.Mat(DetailMat.DarkMetal);
                        float z = F - 0.035f;
                        Vector2 P(float x, float y) => new Vector2(x, y);
                        // two ridges with a wide shallow trough between them
                        var saddle = new DetailSection(new[] { P(-0.063f, -0.002f), P(0.063f, -0.002f), P(0.063f, 0.002f), P(0.038f, 0.013f), P(0.022f, 0.013f), P(0.012f, 0.008f),
                            P(-0.012f, 0.008f), P(-0.022f, 0.013f), P(-0.038f, 0.013f), P(-0.063f, 0.002f) },
                            new[] { P(-0.063f, -0.002f), P(0.063f, -0.002f), P(0.038f, 0.013f), P(-0.038f, 0.013f) }, 0.004f);
                        float p = i == 0 ? a + 0.024f : a, q = i == n - 1 ? b - 0.024f : b;
                        float yp = top + (i == 0 && lifted < 0 ? 0.008f : 0f), yq = top + (i == n - 1 && lifted > 0 ? 0.008f : 0f);
                        DetailKit.Bar(s, saddle, new Vector3(q, yq, z), new Vector3(p, yp, z), Up);
                        for (int k = 0; k < 2; k++)
                        {
                            float t = k == 0 ? 0.08f : 0.92f;
                            DetailKit.Rivet(s, new Vector3(Mathf.Lerp(p, q, t), Mathf.Lerp(yp, yq, t) + 0.0125f, z + (k == 0 ? 0.028f : -0.028f)), Up, 0.012f);
                        }
                    }
                    else
                    {
                        // steel angle on the nose, broken in places, its last end bent out
                        s.Mat(DetailMat.Rust);
                        var nose = new DetailSection(new[] { new Vector2(0f, 0f), new Vector2(0.04f, 0f), new Vector2(0.04f, -0.004f), new Vector2(0.004f, -0.004f), new Vector2(0.004f, -0.04f), new Vector2(0f, -0.04f) },
                            new[] { new Vector2(0f, 0f), new Vector2(0f, -0.04f), new Vector2(0.04f, 0f) }, 0.006f);
                        float len = b - a, g0 = r.Range(0.25f, 0.4f), g1 = r.Range(0.62f, 0.75f);
                        Vector3 P(float t, float out_) => new Vector3(a + len * t, top + 0.002f - out_ * 0.3f, reach + 0.002f + out_);
                        DetailKit.Sweep(s, nose, new[] { P(0.02f, 0f), P(g0, 0f) }, Up);
                        DetailKit.Sweep(s, nose, new[] { P(g0 + 0.04f, 0f), P(g1, 0f) }, Up);
                        DetailKit.Sweep(s, nose, new[] { P(g1 + 0.07f, 0f), P(0.88f, 0f), P(0.98f, 0.014f) }, Up);
                    }
                    s.End();
                }
                // rubble at the feet of the jambs
                for (int side = -1; side <= 1; side += 2)
                {
                    if (!Has(side)) continue;
                    s.Begin(DetailMat.Concrete, endsAt: 25f, indoor: false);
                    FixSide(side, y0, y0 + 0.2f, 0.3f);
                    int count = r.Int(1, 4);
                    for (int k = 0; k < count; k++)
                    {
                        var size = new Vector3(r.Range(0.022f, 0.055f), r.Range(0.018f, 0.034f), r.Range(0.02f, 0.04f));
                        DetailKit.Box(s, At(side, r.Range(-0.22f, -0.01f), y0 + size.y * 0.4f, F + r.Range(0.022f, 0.028f)), size,
                            Quaternion.Euler(r.Range(-14f, 14f), r.Range(0f, 180f), r.Range(-14f, 14f)), 0.004f);
                    }
                    s.End();
                }
            }
        }
    }
}
