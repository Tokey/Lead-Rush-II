using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    internal static partial class LR2BigDetail
    {
        /// <summary>
        /// A riveted round tank: courses of plate that lap like shingles, each plate a little buckled, a conical roof, a bottom; with
        /// <see cref="holeR"/> a shell hole with its torn steel bent back. Its picture is one sheet: the wall below, the roof above
        /// it, the bottom on top, each in metres as the mesh lays it, so seams, runs and holes sit where the steel is.
        /// </summary>
        internal sealed class Vessel
        {
            public Vector3 foot;                    // the middle of its bottom edge
            public float r = 2.15f, high = 3.6f, roof = 0.95f, apex = 0.12f;
            public int courses = 4, plates = 9, perPlate = 12, rows = 6, roofSides = 72;
            public float lap = 0.016f, buckle = 0.022f;
            public int seed = 1;
            public float holeAt, holeY, holeR;      // angle (radians from +x towards +z), height on the wall, radius
            public float burntAt = float.NaN, numberAt = 0.3f, numberY = -1f;
            public float limeAt = float.NaN, gaugeAt = float.NaN;
            public string number = "";
            public Color paint = new Color(0.35f, 0.47f, 0.45f);
            public float rusted = 0.22f;
            public int bullets = 26;
            public bool rivets = true, open;      // open: a basin, no roof

            public float Round => r * Mathf.PI * 2f;
            public float Slant => Mathf.Sqrt(Sq(r - apex) + Sq(roof));
            public float Tall => high + Slant + r;
            private static float Sq(float x) => x * x;
            public Vector3 Out(float a) => new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            public float Seam(int course) => -0.0f + course * high / courses;
            private float Joint(int course, int plate) => (plate + (course & 1) * 0.5f) * Mathf.PI * 2f / plates + Hash(course, 7, seed) * 0.15f;

            /// <summary>The wall where no plate is bent: radius of course <paramref name="k"/> at height t 0..1 of it.</summary>
            private float Lapped(float t) => r + lap * (1f - t) + 0.001f;

            private float Radius(int course, int plate, float s, float t)
            {
                float amp = (Hash(course, plate, seed + 3) - 0.62f) * 2f * buckle;
                float bend = Mathf.Sin(Mathf.PI * s) * Mathf.Sin(Mathf.PI * t);
                float a = Joint(course, plate) + s * Mathf.PI * 2f / plates, y = (course + t) * high / courses;
                float wave = (Noise(a / (Mathf.PI * 2f), y / high, 22, 8, seed + 5) - 0.5f) * buckle * 0.9f * Mathf.Sin(Mathf.PI * t);
                float dent = 0f;
                if (holeR > 0f)
                {
                    float du = Mathf.DeltaAngle(a * Mathf.Rad2Deg, holeAt * Mathf.Rad2Deg) * Mathf.Deg2Rad * r, dv = y - holeY;
                    float d = Mathf.Sqrt(du * du + dv * dv) / (holeR * 2.6f);
                    if (d < 1f) dent = -0.11f * Sq(1f - d);
                }
                return Lapped(t) + amp * bend + wave + dent;
            }

            /// <summary>The ragged edge of the hole, radius at direction <paramref name="f"/>.</summary>
            private float Ragged(float f)
            {
                float u = f / (Mathf.PI * 2f);
                return holeR * (0.66f + 0.7f * Noise(u, 0.3f, 7, 1, seed + 8) + 0.24f * Noise(u, 0.6f, 23, 1, seed + 9) + 0.12f * Noise(u, 0.8f, 61, 1, seed + 10));
            }

            private static Vector2 UvOf(float a, float metres, float tall) => new Vector2(a / (Mathf.PI * 2f), metres / tall);

            /// <summary>The wall, the roof and the bottom in part <paramref name="skin"/>; the dark inside (seen through the hole) in
            /// <paramref name="inside"/>; torn petals and bare edges in <paramref name="torn"/>.</summary>
            public void Build(LR2SteelShape s, int skin, int inside, int torn)
            {
                float tall = Tall, step = Mathf.PI * 2f / (plates * perPlate);
                for (int course = 0; course < courses; course++)
                {
                    float y0 = course * high / courses, y1 = (course + 1) * high / courses;
                    for (int plate = 0; plate < plates; plate++)
                    {
                        float a0 = Joint(course, plate);
                        int n = perPlate, m = rows;
                        var p = new Vector3[(n + 1) * (m + 1)];
                        var at = new Vector2[p.Length];     // arc metres from the hole, height
                        var gone = new bool[p.Length];
                        var nrm = new Vector3[p.Length];
                        var tan = new Vector3[p.Length];
                        var uv = new Vector2[p.Length];
                        for (int j = 0; j <= m; j++)
                            for (int i = 0; i <= n; i++)
                            {
                                int q = j * (n + 1) + i;
                                float sa = i / (float)n, t = j / (float)m, a = a0 + sa * Mathf.PI * 2f / plates, y = Mathf.Lerp(y0, y1, t), rr = Radius(course, plate, sa, t);
                                if (holeR > 0f)
                                {
                                    float du = Mathf.DeltaAngle(holeAt * Mathf.Rad2Deg, a * Mathf.Rad2Deg) * Mathf.Deg2Rad * r, dv = y - holeY;
                                    float d = Mathf.Sqrt(du * du + dv * dv), edge = Ragged(Mathf.Atan2(dv, du));
                                    if (d < edge)
                                    {
                                        gone[q] = true;
                                        float push = edge / Mathf.Max(0.001f, d);
                                        a += du * (push - 1f) / r;
                                        y = Mathf.Clamp(holeY + dv * push, y0, y1);
                                    }
                                }
                                p[q] = foot + Out(a) * rr + Vector3.up * y;
                                uv[q] = UvOf(a, y, tall);
                                tan[q] = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                                // the slope of the bent plate, from the plate itself
                                float e = 0.04f;
                                float ds = (Radius(course, plate, Mathf.Clamp01(sa + e), t) - Radius(course, plate, Mathf.Clamp01(sa - e), t)) / ((Mathf.Clamp01(sa + e) - Mathf.Clamp01(sa - e)) * Round / plates);
                                float dt = (Radius(course, plate, sa, Mathf.Clamp01(t + e)) - Radius(course, plate, sa, Mathf.Clamp01(t - e))) / ((Mathf.Clamp01(t + e) - Mathf.Clamp01(t - e)) * (y1 - y0));
                                nrm[q] = (Out(a) - tan[q] * ds - Vector3.up * dt).normalized;
                            }
                        for (int j = 0; j < m; j++)
                            for (int i = 0; i < n; i++)
                            {
                                int q = j * (n + 1) + i, b = q + 1, c = q + n + 2, d = q + n + 1;
                                if (gone[q] && gone[b] && gone[c] && gone[d]) continue;
                                s.Patch(skin, p[q], p[b], p[c], p[d], nrm[q], nrm[b], nrm[c], nrm[d], uv[q], uv[b], uv[c], uv[d], tan[q], tan[b]);
                            }
                        // the edge that laps over the course below, seen from under
                        for (int i = 0; i < n; i++)
                        {
                            float aa = a0 + i * step, ab = aa + step, under = course == 0 ? r - 0.02f : r - 0.003f;
                            if (holeR > 0f && Mathf.Abs(y0 - holeY) < holeR && Mathf.Abs(Mathf.DeltaAngle(holeAt * Mathf.Rad2Deg, aa * Mathf.Rad2Deg)) * Mathf.Deg2Rad * r < holeR) continue;
                            Vector3 o0 = foot + Out(aa) * Lapped(0f) + Vector3.up * y0, o1 = foot + Out(ab) * Lapped(0f) + Vector3.up * y0;
                            s.Quad(skin, o0, o1, foot + Out(ab) * under + Vector3.up * y0, foot + Out(aa) * under + Vector3.up * y0, Vector3.down);
                        }
                        // the butt strap over the joint beside it, and its rivets
                        float ja = a0;
                        float yc = (y0 + y1) * 0.5f;
                        bool holed = holeR > 0f && Mathf.Abs(Mathf.DeltaAngle(holeAt * Mathf.Rad2Deg, ja * Mathf.Rad2Deg)) * Mathf.Deg2Rad * r < holeR * 1.15f && Mathf.Abs(yc - holeY) < holeR + (y1 - y0) * 0.5f;
                        if (!holed)
                        {
                            Vector3 t = new Vector3(-Mathf.Sin(ja), 0f, Mathf.Cos(ja));
                            s.Flat(skin, foot + Out(ja) * (r + 0.015f) + Vector3.up * (y0 + 0.03f), foot + Out(ja) * (r + 0.009f) + Vector3.up * (y1 - 0.02f), t, 0.13f, 0.012f);
                            if (rivets)
                                for (float y = y0 + 0.11f; y < y1 - 0.05f; y += 0.12f)
                                    for (int side = -1; side <= 1; side += 2)
                                        s.Stud(skin, foot + Out(ja) * (r + 0.02f) + t * (side * 0.038f) + Vector3.up * y, Out(ja), 0.016f, 0.012f);
                        }
                    }
                    if (rivets)
                    {
                        int count = Mathf.RoundToInt(Round / 0.125f);
                        for (int i = 0; i < count; i++)
                        {
                            float a = i * Mathf.PI * 2f / count, y = y0 + 0.055f;
                            if (holeR > 0f && Mathf.Sqrt(Sq(Mathf.DeltaAngle(holeAt * Mathf.Rad2Deg, a * Mathf.Rad2Deg) * Mathf.Deg2Rad * r) + Sq(y - holeY)) < holeR * 1.3f) continue;
                            s.Stud(skin, foot + Out(a) * (Lapped(0.06f) - 0.002f) + Vector3.up * y, Out(a), 0.017f, 0.012f);
                        }
                    }
                }
                if (!open) { Roof(s, skin); Bottom(s, skin); }
                else
                {
                    // the inner wall, and the foul water left in it
                    for (int i = 0; i < roofSides; i++)
                    {
                        float a = i * Mathf.PI * 2f / roofSides, b = (i + 1) * Mathf.PI * 2f / roofSides;
                        Vector3 p = foot + Out(a) * (r - 0.14f), q = foot + Out(b) * (r - 0.14f), up = Vector3.up * high;
                        s.Quad(inside, p, q, q + up, p + up, -Out((a + b) * 0.5f));
                        s.Quad(skin, p + up, q + up, foot + Out(b) * (r + 0.02f) + up, foot + Out(a) * (r + 0.02f) + up, Vector3.up);
                        s.Level(inside, foot + Vector3.up * (high * 0.45f), p + Vector3.up * (high * 0.45f), q + Vector3.up * (high * 0.45f));
                    }
                }
                if (holeR <= 0f) return;
                // ---- the inside, seen through the hole
                const int Around = 40;
                for (int i = 0; i < Around; i++)
                {
                    float a = i * Mathf.PI * 2f / Around, b = a + Mathf.PI * 2f / Around;
                    if (Mathf.Abs(Mathf.DeltaAngle(holeAt * Mathf.Rad2Deg, (a + b) * 0.5f * Mathf.Rad2Deg)) * Mathf.Deg2Rad * r < holeR * 1.6f) continue;
                    Vector3 p = foot + Out(a) * (r - 0.05f), q = foot + Out(b) * (r - 0.05f), up = Vector3.up * high;
                    s.Patch(inside, p, q, q + up, p + up, -Out(a), -Out(b), -Out(b), -Out(a), new Vector2(a * r, 0f), new Vector2(b * r, 0f), new Vector2(b * r, high), new Vector2(a * r, high), Out(a), Out(b));
                    // water and muck in the bottom of it
                    s.Level(inside, foot + Vector3.up * 0.05f, p + Vector3.up * 0.05f, q + Vector3.up * 0.05f);
                }
                // the roof from inside: without it the sky stands in the hole
                if (!open)
                    for (int i = 0; i < Around; i++)
                    {
                        float a = i * Mathf.PI * 2f / Around, b = a + Mathf.PI * 2f / Around;
                        Vector3 p = foot + Out(a) * (r - 0.05f) + Vector3.up * high, q = foot + Out(b) * (r - 0.05f) + Vector3.up * high;
                        Vector3 n = Vector3.Cross(q - p, foot + Vector3.up * (high + roof - 0.08f) - p).normalized;
                        if (n.y > 0f) n = -n;
                        s.Tri(inside, p, q, foot + Vector3.up * (high + roof - 0.08f), n);
                    }
                // ---- the torn steel: no two tears alike. A few long flaps, curled and twisted and forked at the end, many short
                // splinters between them, and stretches where the plate broke off clean.
                var rnd = new System.Random(seed * 31 + 5);
                float Next(float from, float to) => from + (to - from) * (float)rnd.NextDouble();
                float big = Mathf.Min(holeR / 0.45f, 1.5f);
                Vector3 front = Out(holeAt);
                for (float round = Next(0f, 1f); round < 6.7f;)
                {
                    float kind = Next(0f, 1f);
                    float wide = kind < 0.22f ? Next(0.55f, 1.15f) : kind < 0.82f ? Next(0.12f, 0.45f) : Next(0.2f, 0.6f);
                    float f0 = round, f1 = round + wide * Next(0.85f, 1.05f);
                    round += wide;
                    if (kind >= 0.82f) continue;      // nothing left standing here
                    bool flap = kind < 0.22f;
                    float len = flap ? Next(0.55f, 1.05f) : Next(0.12f, 0.42f);
                    float inward = rnd.Next(4) == 0 ? -1f : 1f;
                    float curl = (flap ? Next(0.14f, 0.42f) : Next(0.02f, 0.14f)) * big * inward;
                    float skew = Next(-0.55f, 0.55f) * (f1 - f0), twist = Next(-0.09f, 0.09f) * big;
                    float mid = (f0 + f1) * 0.5f;
                    Vector3 On(float f, float share, float lift)
                    {
                        float e = Ragged(f) * share, a = holeAt + Mathf.Cos(f) * e / r;
                        return foot + Out(a) * (r + 0.008f + lift) + Vector3.up * Mathf.Clamp(holeY + Mathf.Sin(f) * e, 0.02f, high - 0.02f);
                    }
                    const int Lengths = 4;
                    var left = new Vector3[Lengths];
                    var right = new Vector3[Lengths];
                    for (int j = 0; j < Lengths; j++)
                    {
                        float t = j / (float)Lengths, share = 1.03f - len * t;
                        // it bends more the further out, in one or two sharp creases
                        float lift = curl * Mathf.Pow(t, Next(1.2f, 2.3f)) * 1.3f;
                        float narrow = t * 0.72f;
                        left[j] = On(Mathf.Lerp(f0, mid, narrow) + skew * t + (j > 0 ? Next(-0.09f, 0.09f) * (f1 - f0) : 0f), share + (j > 0 ? Next(-0.07f, 0.07f) : 0f), lift + twist * t);
                        right[j] = On(Mathf.Lerp(f1, mid, narrow) + skew * t + (j > 0 ? Next(-0.09f, 0.09f) * (f1 - f0) : 0f), share + (j > 0 ? Next(-0.07f, 0.07f) : 0f), lift - twist * t);
                    }
                    for (int j = 0; j + 1 < Lengths; j++)
                    {
                        TwoSided(s, torn, left[j], right[j], right[j + 1], front);
                        TwoSided(s, torn, left[j], right[j + 1], left[j + 1], front);
                    }
                    // the end: split into two points of unequal length, or one that leans
                    Vector3 last0 = left[Lengths - 1], last1 = right[Lengths - 1], notch = Vector3.Lerp(last0, last1, Next(0.3f, 0.7f));
                    float end = 1.03f - len * Next(0.95f, 1.3f), past = curl * Next(1.2f, 2.1f);
                    if (flap || rnd.Next(2) == 0)
                    {
                        TwoSided(s, torn, last0, notch, On(mid + skew - wide * Next(0.05f, 0.25f), end, past + twist), front);
                        TwoSided(s, torn, notch, last1, On(mid + skew + wide * Next(0.05f, 0.25f), end + Next(0f, 0.2f), past * Next(0.4f, 1f) - twist), front);
                    }
                    else TwoSided(s, torn, last0, last1, On(mid + skew * 1.4f, end, past), front);
                }
                // slivers of the edge itself
                for (int k = 0; k < 60; k++)
                {
                    float f = Next(0f, 6.283f), w = Next(0.02f, 0.09f);
                    Vector3 On(float g, float share, float lift)
                    {
                        float e = Ragged(g) * share, a = holeAt + Mathf.Cos(g) * e / r;
                        return foot + Out(a) * (r + 0.012f + lift) + Vector3.up * Mathf.Clamp(holeY + Mathf.Sin(g) * e, 0.02f, high - 0.02f);
                    }
                    TwoSided(s, torn, On(f - w, 1.04f, 0f), On(f + w, 1.04f, 0f), On(f + Next(-0.12f, 0.12f), Next(0.72f, 0.96f), Next(-0.02f, 0.08f) * big), front);
                }
            }

            private static void TwoSided(LR2SteelShape s, int part, Vector3 a, Vector3 b, Vector3 c, Vector3 front)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (n.sqrMagnitude < 0.5f) return;
                if (Vector3.Dot(n, front) < 0f) n = -n;
                s.Tri(part, a + n * 0.006f, b + n * 0.006f, c + n * 0.006f, n);
                s.Tri(part, a - n * 0.006f, b - n * 0.006f, c - n * 0.006f, -n);
            }

            private void Roof(LR2SteelShape s, int skin)
            {
                float tall = Tall, slant = Slant, eave = r + 0.09f;
                const int Rings = 5;
                Vector3 P(float a, float t)
                {
                    float sag = -0.03f * Mathf.Sin(Mathf.PI * t) * (0.4f + 1.2f * Noise(a / (Mathf.PI * 2f), t, 16, 4, seed + 11));
                    return foot + Out(a) * Mathf.Lerp(eave, apex, t) + Vector3.up * (high + roof * t + sag);
                }
                Vector3 Nr(float a) => (Out(a) * roof + Vector3.up * (eave - apex)).normalized;
                for (int i = 0; i < roofSides; i++)
                {
                    float a = i * Mathf.PI * 2f / roofSides, b = (i + 1) * Mathf.PI * 2f / roofSides;
                    for (int j = 0; j < Rings; j++)
                    {
                        float t0 = j / (float)Rings, t1 = (j + 1) / (float)Rings;
                        s.Patch(skin, P(a, t0), P(b, t0), P(b, t1), P(a, t1), Nr(a), Nr(b), Nr(b), Nr(a),
                            UvOf(a, high + slant * t0, tall), UvOf(b, high + slant * t0, tall), UvOf(b, high + slant * t1, tall), UvOf(a, high + slant * t1, tall),
                            new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), new Vector3(-Mathf.Sin(b), 0f, Mathf.Cos(b)));
                    }
                    // the drip edge
                    s.Quad(skin, P(a, 0f), P(b, 0f), P(b, 0f) - Vector3.up * 0.07f, P(a, 0f) - Vector3.up * 0.07f, Out((a + b) * 0.5f));
                    s.Quad(skin, P(a, 0f) - Vector3.up * 0.07f, P(b, 0f) - Vector3.up * 0.07f, foot + Out(b) * r + Vector3.up * high, foot + Out(a) * r + Vector3.up * high, Vector3.down);
                }
                // the standing seams of the roof sheets
                int ribs = Mathf.Max(8, plates * 2);
                for (int k = 0; k < ribs; k++)
                {
                    float a = (k + 0.5f) * Mathf.PI * 2f / ribs;
                    s.Flat(skin, P(a, 0.02f) + Vector3.up * 0.022f, P(a, 0.96f) + Vector3.up * 0.022f, Vector3.up, 0.05f, 0.03f);
                }
            }

            private void Bottom(LR2SteelShape s, int skin)
            {
                float tall = Tall;
                for (int i = 0; i < roofSides; i++)
                {
                    float a = i * Mathf.PI * 2f / roofSides, b = (i + 1) * Mathf.PI * 2f / roofSides;
                    Vector3 p = foot + Out(a) * (r - 0.005f), q = foot + Out(b) * (r - 0.005f), c = foot - Vector3.up * 0.16f;
                    s.Patch(skin, p, q, c, c, Vector3.down, Vector3.down, Vector3.down, Vector3.down,
                        UvOf(a, high + Slant + r, tall), UvOf(b, high + Slant + r, tall), UvOf(b, high + Slant, tall), UvOf(a, high + Slant, tall), Out(a), Out(b));
                }
            }

            /// <summary>Its picture, to go on a material that covers (1, 1).</summary>
            public Sheet NewSheet(int w) => new Sheet(w, Mathf.Clamp(Mathf.RoundToInt(w * Tall / Round / 64f) * 64, 256, 2048), Round, Tall);

            public void Paint(Sheet s, Photo rust)
            {
                float round = Round, slant = Slant, wallTop = high;
                var rnd = new System.Random(seed * 977);
                float R() => (float)rnd.NextDouble();
                float X(float angle) => Mathf.Repeat(angle / (Mathf.PI * 2f), 1f) * round;
                Coat(s, rust, paint, rusted, seed, (u, v) =>
                {
                    if (v > high + slant) return 0.32f;      // the bottom never dries
                    if (v > high) return 0.12f;
                    float seam = v / (high / courses) % 1f;
                    float more = Mathf.Max(0f, 0.16f - seam) * 1.6f + Mathf.Max(0f, 0.22f - v / high) * 1.1f;
                    if (holeR > 0f)
                    {
                        float du = Mathf.Abs(u - X(holeAt)); du = Mathf.Min(du, round - du);
                        more += Mathf.Max(0f, 1f - Mathf.Sqrt(du * du + Sq(v - holeY)) / (holeR * 2.4f)) * 0.7f;
                    }
                    return more;
                });
                // every plate a shade of its own: some were replaced, some painted over
                for (int course = 0; course < courses; course++)
                    for (int plate = 0; plate < plates; plate++)
                    {
                        float a0 = Joint(course, plate), x0 = X(a0), w = round / plates, h = high / courses;
                        float shade = R();
                        Color tone = shade < 0.14f ? new Color(0.5f, 0.2f, 0.12f) : shade < 0.24f ? new Color(0.62f, 0.62f, 0.56f) : shade < 0.62f ? new Color(0.05f, 0.04f, 0.035f) : new Color(0.75f, 0.73f, 0.66f);
                        float amount = shade < 0.14f ? 0.5f : shade < 0.24f ? 0.4f : 0.04f + 0.18f * R();
                        s.Around(x0 + w * 0.5f, (course + 0.5f) * h, w * 0.5f, h * 0.5f, (i, x, y) => s.Blend(i, tone, amount));
                        // the butt strap and the line of dirt beside it
                        s.Around(x0, (course + 0.5f) * h, 0.11f, h * 0.5f, (i, x, y) =>
                        {
                            float d = Mathf.Abs(x);
                            if (d > 0.065f) { float a = Mathf.Clamp01(1f - (d - 0.065f) / 0.045f); s.Blend(i, new Color(0.09f, 0.06f, 0.045f), a * 0.7f); }
                        });
                        if (!open)
                            for (float y = course * h + 0.11f; y < (course + 1) * h - 0.05f; y += 0.12f)
                                for (int side = -1; side <= 1; side += 2)
                                {
                                    s.Bead(x0 + side * 0.038f, y, 0.024f, 0.006f);
                                    if (R() < 0.25f) s.Run(x0 + side * 0.038f, y - 0.015f, 0.012f, 0.1f + R() * R() * 0.7f, new Color(0.45f, 0.18f, 0.05f), 0.9f, rnd.Next(999));
                                }
                    }
                // under every seam: the dark line where the lap holds the wet, rust running from it
                for (int course = 0; course <= courses; course++)
                {
                    float v = course * high / courses;
                    for (float u = 0f; u < round; u += s.Px)
                    {
                        float rough = Noise(u / round, 0.4f, 60, 1, seed + course);
                        s.Around(u, v - 0.03f, 0f, 0.05f, (i, x, y) => s.Blend(i, new Color(0.11f, 0.065f, 0.04f), Mathf.Clamp01(1f - Mathf.Abs(y) / 0.05f) * (0.35f + rough * 0.75f)));
                        s.Around(u, v + 0.02f, 0f, 0.015f, (i, x, y) => s.Blend(i, new Color(0.42f, 0.19f, 0.08f), rough * 0.9f));
                    }
                    if (!open)
                        for (float u = 0f; u < round - 0.06f; u += Round / Mathf.RoundToInt(Round / 0.125f)) s.Bead(u, v + 0.055f, 0.025f, 0.006f);
                    int runs = Mathf.RoundToInt(round * 3.2f);
                    for (int k = 0; k < runs; k++)
                    {
                        float len = 0.08f + R() * R() * R() * 1.4f;
                        s.Run(R() * round, v - 0.01f - R() * 0.03f, 0.006f + R() * R() * 0.05f, len, R() < 0.22f ? new Color(0.1f, 0.075f, 0.06f) : new Color(0.46f, 0.19f, 0.05f), 0.5f + R() * 0.5f, rnd.Next(9999));
                    }
                }
                // the roof: seams down it, streaks
                int ribs = Mathf.Max(8, plates * 2);
                for (int k = 0; k < ribs; k++)
                {
                    float u = (k + 0.5f) / ribs * round;
                    for (int j = 0; j < 3; j++) s.Run(u + (R() - 0.5f) * 0.2f, high + slant * (0.4f + 0.55f * R()), 0.02f + 0.04f * R(), slant * 0.5f, new Color(0.38f, 0.16f, 0.05f), 0.8f, rnd.Next(999));
                }
                // dirt washed to the bottom edge, pale lime where it dried
                for (float u = 0f; u < round; u += s.Px)
                {
                    float tide = 0.1f + 0.3f * Noise(u / round, 0.2f, 24, 1, seed + 40) * Noise(u / round, 0.8f, 90, 1, seed + 41);
                    s.Around(u, tide * 0.5f, 0f, tide * 0.5f, (i, x, y) => s.Blend(i, new Color(0.13f, 0.1f, 0.075f), Mathf.Clamp01(0.5f - y / tide) * 0.85f));
                }
                if (!float.IsNaN(burntAt)) Scorch(s, X(burntAt), 0.1f, 1.7f, high * 1.05f, seed + 50);
                // dents: knocks and splinter strikes, seen by the light that slides over them
                var knock = new System.Random(seed * 613);
                for (int k = 0; k < (int)(round * 3f); k++)
                {
                    float u = (float)knock.NextDouble() * round, v = 0.2f + (float)knock.NextDouble() * (high - 0.4f);
                    float rx = 0.04f + 0.2f * (float)(knock.NextDouble() * knock.NextDouble()), ry = rx * (0.5f + (float)knock.NextDouble());
                    float deep = rx * (0.1f + 0.14f * (float)knock.NextDouble());
                    s.Around(u, v, rx, ry, (i, x, y) =>
                    {
                        float d = x * x / (rx * rx) + y * y / (ry * ry);
                        if (d < 1f) s.high[i] -= deep * (1f - d) * (1f - d);
                    });
                }
                if (holeR > 0f)
                {
                    float hx = X(holeAt);
                    Scorch(s, hx, holeY - holeR * 0.9f, holeR * 2.1f, holeR * 3.4f, seed + 51);
                    // the flash itself: soot all round, further in some directions than in others
                    s.Around(hx, holeY, holeR * 3f, holeR * 3f, (i, x, y) =>
                    {
                        float d = Mathf.Sqrt(x * x + y * y) / holeR, way = Mathf.Atan2(y, x) / 6.2832f + 0.5f;
                        float reach = 1.35f + 1.5f * Noise(way, 0.2f, 9, 1, seed + 52) * Noise(way, 0.7f, 31, 1, seed + 53) * 2f;
                        float a = Step(reach, reach * 0.55f, d) * (0.65f + 0.35f * Noise(x * 0.4f, y * 0.4f, 8, 8, seed + 54));
                        if (a <= 0f) return;
                        s.Blend(i, new Color(0.03f, 0.026f, 0.022f), a * 0.88f);
                        s.smooth[i] = Mathf.Lerp(s.smooth[i], 0.12f, a); s.metal[i] *= 1f - a;
                    });
                    // cracks: they run out from the torn edge, step this way and that, and fork
                    var split = new System.Random(seed * 419);
                    float N() => (float)split.NextDouble();
                    void Crack(float u, float v, float way, float length, float wide)
                    {
                        for (float done = 0f; done < length; done += 0.045f)
                        {
                            float w = wide * (1f - done / length), turn = way + (N() - 0.5f) * 1.5f;
                            float nu = u + Mathf.Cos(turn) * 0.045f, nv = v + Mathf.Sin(turn) * 0.045f;
                            float reach = w + s.Px * 1.5f;
                            for (float t = 0f; t < 1f; t += 0.12f)
                                s.Around(Mathf.Lerp(u, nu, t), Mathf.Lerp(v, nv, t), reach, reach, (i, x, y) =>
                                {
                                    // soft at its edge over a texel or two: a hard one shows as steps from near by
                                    float cover = Mathf.Clamp01((reach - Mathf.Sqrt(x * x + y * y)) / (s.Px * 1.8f));
                                    if (cover <= 0f) return;
                                    Color32 c = s.colour[i];
                                    if (c.r + c.g + c.b > 60) s.Blend(i, new Color(0.03f, 0.022f, 0.018f), cover * 0.3f);
                                    s.high[i] = Mathf.Min(s.high[i], -0.004f * cover); s.smooth[i] = Mathf.Lerp(s.smooth[i], 0.1f, cover); s.ao[i] = Mathf.Min(s.ao[i], 1f - 0.5f * cover);
                                });
                            u = nu; v = nv;
                            if (N() < 0.07f && length - done > 0.2f) Crack(u, v, way + (N() < 0.5f ? 0.9f : -0.9f), (length - done) * 0.45f, w * 0.7f);
                        }
                    }
                    for (int k = 0; k < 9; k++)
                    {
                        float way = k * 0.7f + N() * 0.5f, from = Ragged(way) * 0.97f;
                        Crack(hx + Mathf.Cos(way) * from, holeY + Mathf.Sin(way) * from, way, 0.2f + N() * N() * holeR * 2.2f, 0.002f + 0.006f * N());
                    }
                    // the bright broken edge and the splinters round it
                    s.Around(hx, holeY, holeR * 1.7f, holeR * 1.7f, (i, x, y) =>
                    {
                        float d = Mathf.Sqrt(x * x + y * y), e = Ragged(Mathf.Atan2(y, x));
                        float a = Mathf.Clamp01(1f - Mathf.Abs(d - e) / 0.05f);
                        if (a <= 0f) return;
                        s.Blend(i, new Color(0.4f, 0.33f, 0.28f), a * 0.85f);
                        s.metal[i] = Mathf.Lerp(s.metal[i], 0.8f, a); s.smooth[i] = Mathf.Lerp(s.smooth[i], 0.5f, a);
                    });
                    for (int k = 0; k < 34; k++)
                    {
                        float f = R() * 6.283f, d = holeR * (1.25f + R() * R() * 2.6f);
                        float u = hx + Mathf.Cos(f) * d, v = holeY + Mathf.Sin(f) * d;
                        if (v < 0.05f || v > high - 0.05f) continue;
                        s.BulletHole(u, v, 0.009f + 0.02f * R() * R(), rust, rnd.Next(9999));
                    }
                    for (int k = -3; k <= 3; k++) s.Run(hx + k * holeR * 0.24f, holeY - holeR * 0.85f, 0.03f + 0.05f * R(), 0.6f + R() * 1.3f, R() < 0.5f ? new Color(0.09f, 0.06f, 0.045f) : new Color(0.4f, 0.16f, 0.05f), 0.85f, rnd.Next(999));
                }
                for (int k = 0; k < bullets; k++)
                {
                    // in bursts
                    float u = R() * round, v = 0.2f + R() * (high - 0.45f);
                    int shots = 1 + rnd.Next(5);
                    for (int j = 0; j < shots && k < bullets; j++, k++)
                        s.BulletHole(u + j * (0.09f + 0.08f * R()), v + (R() - 0.5f) * 0.14f, 0.016f + 0.014f * R(), rust, rnd.Next(9999));
                }
                if (!float.IsNaN(limeAt))
                {
                    float x = X(limeAt);
                    for (int k = 0; k < 26; k++)
                        s.Run(x + (R() - 0.5f) * 0.5f * R(), high - 0.05f - R() * 0.3f, 0.01f + 0.04f * R(), 0.5f + R() * 2.6f, new Color(0.8f, 0.78f, 0.69f), 0.3f + 0.5f * R(), rnd.Next(999));
                }
                if (!float.IsNaN(gaugeAt))
                {
                    float x = X(gaugeAt);
                    for (int k = 0; k <= 30; k++)
                    {
                        float y = 0.3f + k * (high - 0.6f) / 30f, len = k % 5 == 0 ? 0.13f : 0.07f;
                        s.Around(x + 0.1f + len * 0.5f, y, len * 0.5f, 0.008f, (i, a, b) => s.Blend(i, new Color(0.82f, 0.8f, 0.72f), 0.85f));
                        if (k % 10 == 0) Stencil(s, (k / 10).ToString(), x + 0.33f, y, 0.11f, 0f, new Color(0.82f, 0.8f, 0.72f), seed + k);
                    }
                }
                if (number.Length > 0) Stencil(s, number, X(numberAt), numberY > 0f ? numberY : high * 0.56f, Mathf.Min(0.82f, high * 0.22f), 0.075f, new Color(0.74f, 0.71f, 0.62f), seed + 60);
                // the hole is not drawn; the last word on what is bare metal stays in the mask
                for (int i = 0; i < s.ao.Length; i++) if (s.ao[i] <= 0f) s.ao[i] = 1f;
            }
        }
    }
}
