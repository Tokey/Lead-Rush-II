using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        private sealed partial class War
        {
            private static Quaternion Yaw(float y) => Quaternion.Euler(0f, y, 0f);

            // ------------------------------------------------------------------------------------------- sandbags

            /// <summary>One filled bag, about 55 x 30 x 15 cm: no two alike. The sand has settled to one end, one end is gathered
            /// and tied with twine, the other sewn flat, a seam runs round it, creases at the ends, some are slit and spill.</summary>
            private void Bag(Item it, Vector3 c, Quaternion q, float high = 0.2f, bool mayTear = true)
            {
                float lx = R(0.56f, 0.68f) * 0.5f, lz = R(0.25f, 0.31f) * 0.5f, ly = high * R(0.9f, 1.25f) * 0.5f, phase = R(0f, 6.3f), sag = R(-0.02f, 0.025f);
                float shift = R(-0.35f, 0.35f), bend = R(-0.045f, 0.045f), droop = R(0f, 0.03f), flat = R(0.5f, 0.75f), round = R(0.45f, 0.7f);
                float tie = Chance(0.5f) ? 1f : -1f, side = Chance(0.5f) ? 1f : -1f, tx = R(-0.4f, 0.4f) * lx;
                bool torn = mayTear && Chance(0.09f);
                float S(float v, float e) => Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), e);
                Vector3 Shape(float u, float w)
                {
                    // round the other way: so the faces of the cloth look outwards
                    float a = -u * Mathf.PI * 2f, b = (w - 0.5f) * Mathf.PI;
                    float cb = S(Mathf.Cos(b), round);
                    var p = new Vector3(lx * cb * S(Mathf.Cos(a), 0.3f), ly * S(Mathf.Sin(b), 0.8f), lz * cb * S(Mathf.Sin(a), 0.4f));
                    float k = p.x / lx, end = Mathf.Abs(k);
                    p.y *= 1f + shift * k; p.z *= 1f + shift * 0.35f * k;
                    float neck = Ramp(0.74f, 1f, end);
                    // the belly: the sand has run to the middle and pushes the sides out, the cloth is drawn in towards the ends
                    p.z *= 1f + 0.14f * Mathf.Max(0f, 1f - 2.2f * (k - shift * 0.5f) * (k - shift * 0.5f));
                    p.y *= 1f - 0.22f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(k * 9f + phase)), 6f);
                    if (k * tie > 0f) { p.y *= 1f - 0.68f * neck; p.z *= 1f - 0.62f * neck; }      // gathered by the twine
                    else { p.y *= 1f - 0.82f * neck * neck; p.z *= 1f + 0.05f * neck; }          // sewn flat
                    float crease = Mathf.Sin(Mathf.Atan2(p.y, p.z) * 7f + phase + k * 3f) * Ramp(0.4f, 0.85f, end) * (k * tie > 0f ? 0.014f : 0.008f);
                    p.y += crease; p.z += crease * 0.7f;
                    if (p.y < 0f) p.y *= flat;
                    p.y += sag * (end * end - 0.4f) - droop * k * k + 0.014f * Mathf.Sin(p.x * 23f + phase) * Mathf.Sin(p.z * 31f + phase) + 0.006f * Mathf.Sin(p.x * 61f - p.z * 47f + phase * 2f);
                    p.z *= 1f + 0.09f * Mathf.Sin(p.x * 14f + phase * 3f);
                    p.z += bend * (k * k - 0.33f);
                    if (torn && p.z * side > 0f)
                    {
                        float near = Mathf.Max(0f, 1f - Mathf.Abs(p.x - tx) / 0.1f) * Mathf.Max(0f, 1f - Mathf.Abs(p.y) / (ly + 0.001f));
                        p.z -= side * 0.075f * near;
                    }
                    return c + q * p;
                }
                var buf = it.Of(M.Burlap);
                int from = buf.uv.Count;
                it.Sheet(M.Burlap, 16, 9, Shape, new Vector2(1.5f, 0.28f));
                // each its own cloth: one of the four bands of the picture, anywhere along it
                Vector2 cloth = new Vector2(R(0f, 1.2f), rng.Next(4) * 0.3f + 0.008f);
                for (int i = from; i < buf.uv.Count; i++) buf.uv[i] += cloth;
                // the stitched seam
                var seam = new Vector3[17];
                for (int i = 0; i < seam.Length; i++) { Vector3 p = Shape(i / 16f, 0.5f); seam[i] = p + (p - c).normalized * 0.002f; }
                it.Tube(M.Burlap, seam, 0.004f, 0.004f, 3, false);
                // the tied mouth: a frill beyond the twine
                Vector3 mouth = new Vector3(tie * (lx - 0.012f), -droop + sag * 0.6f, bend * 0.67f);
                float frill = R(0.04f, 0.085f);
                it.Sheet(M.Burlap, 10, 2, (u, w) =>
                {
                    float a = u * Mathf.PI * 2f, r = Mathf.Lerp(0.02f, 0.052f, w) * (1f + 0.35f * w * Mathf.Sin(a * 5f + phase));
                    return c + q * (mouth + new Vector3(tie * w * frill * (1f + 0.3f * Mathf.Sin(a * 3f + phase)), Mathf.Cos(a) * r * 0.6f - w * w * 0.015f, Mathf.Sin(a) * r * 1.2f));
                }, new Vector2(0.2f, 0.08f), null, true);
                var twine = new Vector3[9];
                for (int i = 0; i < twine.Length; i++) { float a = i * Mathf.PI / 4f; twine[i] = c + q * (mouth + new Vector3(tie * 0.008f, Mathf.Cos(a) * 0.022f, Mathf.Sin(a) * 0.034f)); }
                it.Paint(Swatch.Tan, () => it.Tube(M.Paints, twine, 0.006f, 0.006f, 4, false));
                if (torn) Spill(it, c, q, new Vector3(tx, 0f, side * (lz - 0.05f)), side, ly * flat);
            }

            /// <summary>Sand out of a slit: a tongue down the side and a small heap under it.</summary>
            private void Spill(Item it, Vector3 c, Quaternion q, Vector3 slit, float side, float under)
            {
                float phase = R(0f, 6f);
                it.Paint(Swatch.Black, () => it.Sheet(M.Paints, 6, 1, (u, v) =>
                    c + q * (slit + new Vector3((u - 0.5f) * 0.14f, (v - 0.5f) * 0.035f * Mathf.Sin(u * Mathf.PI), side * 0.028f)), Vector2.one, null, true));
                it.Paint(Swatch.Sand, () =>
                {
                    it.Sheet(M.Paints, 6, 6, (u, v) =>
                    {
                        float wide = (0.04f + 0.13f * v) * (1f + 0.3f * Mathf.Sin(v * 9f + phase));
                        return c + q * (slit + new Vector3((u - 0.5f) * wide, -v * (under + slit.y), side * (0.022f + 0.075f * v * v + 0.014f * Mathf.Sin(u * Mathf.PI))));
                    }, Vector2.one, null, true);
                    Vector3 foot = c + q * (slit + new Vector3(0f, -under, side * 0.09f));
                    it.Turned(M.Paints, foot, Quaternion.identity, 14, new Vector2(0.11f, -0.004f), new Vector2(0.075f, 0.022f), new Vector2(0.03f, 0.048f), new Vector2(0f, 0.055f));
                    for (int k = 0; k < 14; k++)
                        it.Lump(M.Paints, foot + new Vector3(R(-0.16f, 0.16f), 0.006f, R(-0.16f, 0.16f)), Vector3.one * R(0.01f, 0.028f), rng);
                });
            }

            /// <summary>Courses of bags laid like bricks along <paramref name="along"/> from <paramref name="from"/> (the middle of the
            /// foot of the row), now and then one end on.</summary>
            private void BagRow(Item it, Vector3 from, Vector3 along, float length, int courses, float high = 0.19f)
            {
                var face = Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up);
                for (int c = 0; c < courses; c++)
                {
                    float start = c * 0.27f, end = length - c * R(0.1f, 0.5f);
                    for (float x = start + 0.27f; x < end - 0.2f;)
                    {
                        bool header = Chance(0.14f);
                        float at = header ? x - 0.11f : x;
                        x += header ? 0.33f : 0.53f;
                        if (c == courses - 1 && c > 0 && Chance(0.22f)) continue;
                        // the top course has slipped about, the lower ones are pressed in line
                        float loose = c == courses - 1 ? 2f : 1f;
                        Bag(it, from + along * at + Vector3.up * (high * 0.42f + c * high * 0.82f) + Vector3.Cross(along, Vector3.up) * R(-0.035f, 0.035f) * loose,
                            face * Quaternion.Euler(R(-6f, 6f) * loose, R(-9f, 9f) * loose + (header ? 90f : 0f), R(-6f, 6f) * loose), high);
                    }
                }
            }

            // ------------------------------------------------------------------------------------------- wire and iron

            /// <summary>Concertina wire along a line: turns of one size in bright steel, each leaning against the next so that they
            /// cross and are clipped, flat blades all along it, sagging between the stakes.</summary>
            private void Concertina(Item it, Vector3 a, Vector3 b, float radius)
            {
                Vector3 along = (b - a).normalized, side = Vector3.Cross(Vector3.up, along).normalized;
                float length = (b - a).magnitude;
                int turns = Mathf.CeilToInt(length / 0.21f), steps = 14;
                var p = new List<Vector3>(turns * steps + 1);
                float r = radius, next = radius, phase = R(0f, 6f);
                for (int i = 0; i <= turns * steps; i++)
                {
                    float t = i / (float)(turns * steps), ang = i * Mathf.PI * 2f / steps;
                    if (i % steps == 0) { r = next; next = radius * R(0.93f, 1.07f); }
                    float now = Mathf.Lerp(r, next, (i % steps) / (float)steps);
                    float sag = 0.07f * Mathf.Abs(Mathf.Sin(t * length * 2.1f + phase));
                    // the turns lean one way and the other by turns: seen from the side they cross into diamonds
                    float slant = Mathf.Sin(ang) * 0.12f * Mathf.Cos(i * Mathf.PI / steps);
                    p.Add(a + along * (t * length + slant) + side * (Mathf.Cos(ang) * now * 0.85f) + Vector3.up * (Mathf.Sin(ang) * now - sag));
                }
                it.Paint(Swatch.Steel, () =>
                {
                    it.Tube(M.Paints, p, 0.0075f, 0.0075f, 4, false);
                    for (int i = 1; i + 1 < p.Count; i += 2)
                    {
                        Vector3 d = (p[i + 1] - p[i - 1]).normalized, n = Vector3.Cross(d, side).normalized;
                        if (n.sqrMagnitude < 0.5f) n = Vector3.up;
                        // a blade: two barbs a side
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Vector3 tip0 = p[i] + n * (s * 0.028f) - d * 0.024f, tip1 = p[i] + n * (s * 0.028f) + d * 0.024f;
                            it.Quad(M.Paints, p[i] - d * 0.008f, tip0, p[i] + n * (s * 0.01f), p[i] + d * 0.008f);
                            it.Quad(M.Paints, p[i] + d * 0.008f, p[i] + n * (s * 0.01f), tip1, p[i] - d * 0.008f);
                        }
                    }
                });
            }

            private void Picket(Item it, Vector3 foot, float high)
            {
                var lean = Quaternion.Euler(R(-14f, 14f), R(0f, 360f), R(-14f, 14f));
                it.Box(M.Rust, foot + lean * new Vector3(0f, high * 0.5f, 0f), new Vector3(0.035f, high, 0.012f), lean, 0.003f);
                it.Box(M.Rust, foot + lean * new Vector3(0f, high * 0.5f, 0.012f), new Vector3(0.012f, high, 0.028f), lean, 0.003f);
                for (int k = 0; k < 3; k++)
                    it.Box(M.Rust, foot + lean * new Vector3(0f, high * (0.45f + 0.22f * k), 0.035f), new Vector3(0.05f, 0.012f, 0.02f), lean, 0.003f);
            }

            /// <summary>Bent reinforcement out of a broken edge, going the way of <paramref name="way"/>.</summary>
            private void Rebar(Item it, Vector3 at, Vector3 way, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = at + new Vector3(R(-0.25f, 0.25f), R(-0.04f, 0.04f), R(-0.25f, 0.25f)), d = (way + Random3(0.5f)).normalized;
                    var pts = new List<Vector3> { p };
                    for (int k = 0; k < 4; k++)
                    {
                        d = (d + Random3(0.35f) + Vector3.down * (0.12f * k)).normalized;
                        p += d * R(0.1f, 0.2f);
                        pts.Add(p);
                    }
                    it.Tube(M.Rust, pts, 0.009f, 0.009f, 4);
                }
            }

            private Vector3 Random3(float a) => new Vector3(R(-a, a), R(-a, a), R(-a, a));

            /// <summary>A rolled steel beam, its ends torn.</summary>
            private void Beam(Item it, M m, Vector3 a, Vector3 b, float deep)
            {
                var q = Quaternion.LookRotation(b - a, Vector3.up);
                float len = (b - a).magnitude;
                Vector3 mid = (a + b) * 0.5f;
                if (m == M.Wood)
                {
                    it.Box(m, mid, new Vector3(deep * 0.7f, deep, len), q, 0.012f);
                    foreach (var end in new[] { a, b })
                        for (int k = 0; k < 4; k++)
                        {
                            Vector3 o = q * new Vector3(R(-0.3f, 0.3f) * deep, R(-0.4f, 0.4f) * deep, 0f), way = (end - mid).normalized;
                            it.Tri(M.Wood, end + o + q * new Vector3(0.02f, 0f, 0f), end + o - q * new Vector3(0.02f, 0f, 0f), end + o + way * R(0.08f, 0.3f));
                            it.Tri(M.Wood, end + o - q * new Vector3(0.02f, 0f, 0f), end + o + q * new Vector3(0.02f, 0f, 0f), end + o + way * R(0.08f, 0.3f));
                        }
                    return;
                }
                it.Box(m, mid, new Vector3(0.014f, deep, len), q, 0.003f);
                for (int s = -1; s <= 1; s += 2) it.Box(m, mid + q * Vector3.up * (s * deep * 0.5f), new Vector3(deep * 0.55f, 0.018f, len - R(0f, 0.15f)), q, 0.004f);
            }

            /// <summary>Corrugated tin, w by h metres in the x and y of q round c, one corner bent.</summary>
            private void Tin(Item it, Vector3 c, Quaternion q, float w, float h, float bend)
            {
                float phase = R(0f, 6f);
                it.Sheet(M.Rust, Mathf.CeilToInt(w / 0.019f), 6, (u, v) =>
                {
                    float x = (u - 0.5f) * w, y = (v - 0.5f) * h;
                    float wave = Mathf.Sin(x * 82.7f) * 0.012f;
                    float corner = Mathf.Max(0f, u - 0.55f) * Mathf.Max(0f, v - 0.55f) * 5f;
                    float ragged = v > 0.99f ? Mathf.Sin(u * 19f + phase) * 0.05f : 0f;
                    return c + q * new Vector3(x, y + ragged, wave + corner * bend + Mathf.Sin(v * 3f + u * 2f + phase) * 0.008f);
                }, new Vector2(w, h), null, true);
            }

            private void Plank(Item it, Vector3 c, Quaternion q, float len)
            {
                it.Box(M.Wood, c, new Vector3(len, R(0.11f, 0.17f), 0.03f), q, 0.006f);
                for (int s = -1; s <= 1; s += 2)
                    it.Turned(M.Rust, c + q * new Vector3(s * (len * 0.5f - 0.07f), R(-0.03f, 0.03f), -0.016f), q * Quaternion.Euler(-90f, 0f, 0f), 6, new Vector2(0.009f, 0f), new Vector2(0.007f, 0.006f), new Vector2(0f, 0.007f));
            }

            // ------------------------------------------------------------------------------------------- poles and lines

            /// <summary>A wooden pole with a cross-arm and insulators; the ends of the arm come back.</summary>
            private (Vector3, Vector3) Pole(Item it, Vector3 foot, float high, float leanDeg, float yaw)
            {
                var lean = Quaternion.AngleAxis(leanDeg, Yaw(yaw) * Vector3.forward);
                Vector3 up = lean * Vector3.up, top = foot + up * high;
                // it goes on into the ground: the foot of a leaning pole showed its open edge
                it.Tube(M.Wood, new[] { foot - up * 0.35f, foot + up * (high * 0.5f), top }, 0.15f, 0.095f, 12);
                var q = lean * Yaw(yaw);
                Vector3 arm = top - up * 0.3f;
                it.Box(M.Wood, arm, new Vector3(1.7f, 0.11f, 0.09f), q, 0.012f);
                it.Box(M.Wood, arm - up * 0.45f, new Vector3(1.15f, 0.09f, 0.07f), q, 0.01f);
                for (int s = -1; s <= 1; s += 2)
                {
                    it.Rod(M.Rust, arm + q * new Vector3(s * 0.6f, -0.02f, 0.05f), top - up * 1.2f + q * new Vector3(0f, 0f, 0.1f), 0.012f);
                    for (int k = 0; k < 2; k++)
                        it.Turned(M.Rubber, arm + q * new Vector3(s * (0.75f - k * 0.38f), 0.05f, 0f), lean, 8,
                            new Vector2(0.015f, 0f), new Vector2(0.045f, 0.02f), new Vector2(0.025f, 0.05f), new Vector2(0.038f, 0.07f), new Vector2(0f, 0.1f));
                }
                return (arm + q * new Vector3(-0.75f, 0.13f, 0f), arm + q * new Vector3(0.75f, 0.13f, 0f));
            }

            private void Wire(Item it, Vector3 a, Vector3 b, float sag, float r = 0.011f)
            {
                int n = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude), 6, 28);
                var p = new Vector3[n + 1];
                for (int i = 0; i <= n; i++) { float t = i / (float)n; p[i] = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t)); }
                it.Tube(M.Rubber, p, r, r, 4, false);
            }

            /// <summary>A torn line that hangs from <paramref name="a"/> down to the height <paramref name="low"/>, curling at its end.</summary>
            private void TornWire(Item it, Vector3 a, float low, Vector3 drift)
            {
                var p = new List<Vector3> { a };
                float fall = a.y - low;
                for (int i = 1; i <= 10; i++)
                {
                    float t = i / 10f;
                    Vector3 at = a + drift * (t * t) + Vector3.down * (fall * Mathf.Sin(t * Mathf.PI * 0.5f));
                    at += new Vector3(Mathf.Sin(t * 9f), 0f, Mathf.Cos(t * 7f)) * (0.06f * t);
                    p.Add(at);
                }
                it.Tube(M.Rubber, p, 0.011f, 0.011f, 4);
                for (int k = 0; k < 4; k++) it.Rod(M.Rust, p[p.Count - 1], p[p.Count - 1] + new Vector3(R(-0.05f, 0.05f), R(-0.08f, 0.01f), R(-0.05f, 0.05f)), 0.003f, 3);
            }

            // ------------------------------------------------------------------------------------------- roof things

            private void Antenna(Item it, Vector3 foot, float high)
            {
                var lean = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f));
                Vector3 P(int leg, float y) { float a = leg * 2.094f, r = Mathf.Lerp(0.17f, 0.07f, y / high); return foot + lean * new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
                for (int leg = 0; leg < 3; leg++)
                {
                    it.Rod(M.Rust, P(leg, 0f), P(leg, high), 0.014f, 5);
                    for (float y = 0f; y + 0.3f < high; y += 0.3f)
                    {
                        it.Rod(M.Rust, P(leg, y), P((leg + 1) % 3, y + 0.3f), 0.006f, 3);
                        it.Rod(M.Rust, P(leg, y), P((leg + 1) % 3, y), 0.006f, 3);
                    }
                }
                // the top broken off and hanging by a strap, its aerials bent
                Vector3 top = foot + lean * new Vector3(0f, high, 0f), hang = lean * new Vector3(0.55f, -0.35f, 0.1f);
                it.Rod(M.Rust, top, top + hang, 0.022f);
                for (int k = 0; k < 3; k++) { Vector3 at = top + hang * (0.35f + 0.3f * k); it.Rod(M.Rust, at + lean * new Vector3(0f, 0f, -0.3f), at + lean * new Vector3(R(-0.1f, 0.1f), R(-0.1f, 0.1f), 0.3f), 0.008f, 4); }
                for (int k = 0; k < 3; k++) Wire(it, top, foot + Yaw(k * 120f + 30f) * new Vector3(0.9f, 0.02f, 0f), 0.08f, 0.004f);
            }

            private void Dish(Item it, Vector3 foot, float radius)
            {
                var turn = Yaw(R(0f, 360f)) * Quaternion.Euler(R(40f, 75f), 0f, 0f);
                Vector3 hub = foot + Vector3.up * (radius + 0.25f);
                it.Rod(M.Rust, foot, hub, 0.035f, 8);
                it.Box(M.Rust, foot + Vector3.up * 0.015f, new Vector3(0.3f, 0.03f, 0.3f), Quaternion.identity);
                float d = radius * 0.22f, bite = R(0f, 6.28f);
                it.Sheet(M.Army, 24, 5, (u, v) =>
                {
                    float a = u * Mathf.PI * 2f;
                    float torn = 1f - 0.4f * Mathf.Max(0f, Mathf.Cos(a - bite) - 0.75f) * 4f;
                    float r = radius * Mathf.Max(0.02f, v * torn);
                    return hub + turn * new Vector3(Mathf.Cos(a) * r, d * (r * r) / (radius * radius), Mathf.Sin(a) * r);
                }, new Vector2(radius * 6f, radius), null, true);
                Vector3 feed = hub + turn * new Vector3(0f, radius * 0.75f, 0f);
                for (int k = 0; k < 3; k++) it.Rod(M.Rust, hub + turn * (Yaw(k * 120f) * new Vector3(radius * 0.9f, d * 0.8f, 0f)), feed, 0.007f, 4);
                it.Turned(M.Rubber, feed, turn, 8, new Vector2(0.02f, -0.04f), new Vector2(0.05f, 0f), new Vector2(0.03f, 0.06f), new Vector2(0f, 0.07f));
            }

            // ------------------------------------------------------------------------------------------- cloth

            /// <summary>A sheet of cloth hung from the line a-b, down by <paramref name="drop"/> and a little off the wall along
            /// <paramref name="off"/>; it swells and tears, and moves the more the farther it is from the line.</summary>
            private void Hung(Item it, M m, Vector3 a, Vector3 b, float drop, Vector3 off, Rect uv)
            {
                float phase = R(0f, 6f), len = (b - a).magnitude, full = m == M.Canvas ? 1f : 0.85f, curl = R(-0.5f, 0.5f);
                var buf = it.Of(m);
                int from = buf.uv.Count;
                it.Sheet(m, Mathf.Max(10, Mathf.CeilToInt(len * 14f)), Mathf.Max(8, Mathf.CeilToInt(drop * 11f)), (u, v) =>
                {
                    // tied at both ends and the middle: it gathers there and hangs in a bay between
                    float bay = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f));
                    float sag = bay * 0.11f * (1f - v) * full;
                    // pleats fan out from the ties, broad folds below, small creases all over
                    float tied = 1f - bay;
                    float fold = Mathf.Sin(u * len * 21f + phase + v * 2f * Mathf.Sin(u * 7f)) * 0.075f * tied * tied * (1f - 0.5f * v)
                        + Mathf.Sin(u * len * 7.5f + phase * 2f + v * 2.5f) * 0.13f * Mathf.Sqrt(v)
                        + Mathf.Sin((u * len * 0.8f + v * drop) * 19f + phase) * 0.022f + Mathf.Sin((u * len - v * drop * 1.7f) * 31f) * 0.012f;
                    float deep = drop * (1f + 0.2f * Mathf.Sin(u * 5f + phase) * v);
                    // a corner has come loose and curls up
                    float corner = Mathf.Max(0f, (curl > 0f ? u : 1f - u) - 0.65f) / 0.35f * v * v * Mathf.Abs(curl) * full;
                    return Vector3.Lerp(a, b, u) + Vector3.down * (v * deep * (1f - 0.55f * corner) + sag) + off * ((m == M.Wash ? 0.075f : 0.045f) + Mathf.Max(m == M.Wash ? -0.06f : -0.04f, fold * full) + 0.07f * v + 0.22f * corner);
                }, new Vector2(1f, 1f), (u, v) => v * v);
                for (int i = from; i < buf.uv.Count; i++) buf.uv[i] = new Vector2(uv.x + buf.uv[i].x * uv.width, uv.y + (1f - buf.uv[i].y) * uv.height);
            }

            /// <summary>A washing line with what was left on it.</summary>
            private void Washing(Item line, Item cloth, Vector3 a, Vector3 b)
            {
                Wire(line, a, b, 0.1f, 0.005f);
                Vector3 along = (b - a) / (b - a).magnitude;
                float len = (b - a).magnitude;
                for (float x = R(0.3f, 0.8f); x < len - 0.8f;)
                {
                    float w = R(0.3f, 0.85f), drop = R(0.35f, 0.75f);
                    float t0 = x / len, t1 = (x + w) / len;
                    Vector3 p0 = Vector3.Lerp(a, b, t0) + Vector3.down * (0.4f * t0 * (1f - t0) + 0.01f), p1 = Vector3.Lerp(a, b, t1) + Vector3.down * (0.4f * t1 * (1f - t1) + 0.01f);
                    Hung(cloth, M.Wash, p0, p1, drop, Vector3.Cross(along, Vector3.up), new Rect(rng.Next(6) / 6f + 0.005f, 0f, 1f / 6f - 0.01f, 1f));
                    x += w + R(0.1f, 0.5f);
                }
            }

            // ------------------------------------------------------------------------------------------- floor litter (all under 15 cm)

            private void Helmet(Item it, Vector3 ground, float yaw)
            {
                var q = Yaw(yaw) * Quaternion.Euler(R(-8f, 8f), 0f, R(-8f, 8f));
                it.Turned(M.Army, ground + Vector3.up * -0.005f, q, 20,
                    new Vector2(0.15f, 0.012f), new Vector2(0.138f, 0.028f), new Vector2(0.132f, 0.07f), new Vector2(0.112f, 0.11f), new Vector2(0.072f, 0.134f), new Vector2(0f, 0.143f));
                it.Turned(M.Army, ground, q, 20, new Vector2(0.138f, 0.01f), new Vector2(0.15f, 0.012f));
                it.Turned(M.Army, ground, q, 20, new Vector2(0.118f, 0.012f), new Vector2(0.138f, 0.01f));
                it.Paint(Swatch.Black, () => it.Turned(M.Paints, ground, q, 16, new Vector2(0f, 0.015f), new Vector2(0.118f, 0.012f)));
                it.Paint(Swatch.Khaki, () => Wire3(it, M.Paints, ground + q * new Vector3(0.12f, 0.012f, 0.03f), ground + new Vector3(R(0.18f, 0.3f), 0.008f, R(-0.2f, 0.2f)), 0.008f));
            }

            private void Wire3(Item it, M m, Vector3 a, Vector3 b, float r)
            {
                Vector3 mid = (a + b) * 0.5f + new Vector3(R(-0.08f, 0.08f), 0f, R(-0.08f, 0.08f));
                mid.y = Mathf.Min(a.y, b.y);
                it.Tube(m, new[] { a, (a + mid) * 0.5f, mid, (mid + b) * 0.5f, b }, r, r, 5);
            }

            private void Boot(Item it, Vector3 ground, float yaw)
            {
                var q = Yaw(yaw);
                Vector3 P(float x, float y, float z) => ground + q * new Vector3(x, y, z);
                // lying on its side: sole, foot and the empty shaft
                it.Box(M.Rubber, P(0f, 0.052f, -0.058f), new Vector3(0.29f, 0.104f, 0.028f), q, 0.012f);
                it.Paint(Swatch.Tan, () =>
                {
                    it.Tube(M.Paints, new[] { P(0.14f, 0.045f, -0.02f), P(0.08f, 0.052f, -0.008f), P(-0.02f, 0.056f, -0.006f), P(-0.11f, 0.058f, 0f) }, 0.038f, 0.056f, 10);
                    it.Tube(M.Paints, new[] { P(-0.085f, 0.055f, -0.02f), P(-0.11f, 0.058f, 0.07f), P(-0.12f, 0.056f, 0.16f) }, 0.055f, 0.06f, 10, false);
                });
                it.Paint(Swatch.Black, () =>
                {
                    it.Turned(M.Paints, P(-0.121f, 0.056f, 0.163f), q * Quaternion.Euler(90f, 0f, 0f), 10, new Vector2(0.06f, 0f), new Vector2(0f, -0.01f));
                    for (int k = 0; k < 4; k++) Wire3(it, M.Paints, P(0.03f - k * 0.03f, 0.108f, -0.02f), P(0.02f - k * 0.03f, 0.108f, 0.025f), 0.004f);
                });
            }

            private void Stretcher(Item it, Vector3 ground, Quaternion q)
            {
                Vector3 P(float x, float y, float z) => ground + q * new Vector3(x, y, z);
                for (int s = -1; s <= 1; s += 2)
                {
                    it.Rod(M.Wood, P(-1.15f, 0.045f, s * 0.28f), P(1.15f, 0.045f, s * 0.28f), 0.022f, 8);
                    for (int e = -1; e <= 1; e += 2) it.Box(M.Rust, P(e * 0.8f, 0.02f, s * 0.29f), new Vector3(0.05f, 0.075f, 0.02f), q, 0.004f);
                }
                for (int e = -1; e <= 1; e += 2) it.Rod(M.Rust, P(e * 0.85f, 0.035f, -0.28f), P(e * 0.85f, 0.035f, 0.28f), 0.012f, 6);
                float phase = R(0f, 6f);
                it.Paint(Swatch.Olive, () => it.Sheet(M.Paints, 20, 8, (u, v) => P((u - 0.5f) * 1.85f, 0.058f - 0.03f * Mathf.Sin(v * Mathf.PI) + 0.004f * Mathf.Sin(u * 31f + v * 9f + phase), (v - 0.5f) * 0.56f), new Vector2(1.8f, 0.6f), null, true));
                // what was left of the one who lay on it
                Stain(it, P(R(-0.4f, 0.4f), 0.055f, R(-0.08f, 0.08f)), R(0.12f, 0.22f));
            }

            private void Stain(Item it, Vector3 c, float r)
            {
                float phase = R(0f, 6f);
                it.Paint(Swatch.Red, () => it.Sheet(M.Paints, 14, 1, (u, v) =>
                {
                    float a = u * Mathf.PI * 2f, rr = v <= 0f ? 0f : r * (0.7f + 0.3f * Mathf.Sin(a * 3f + phase) + 0.2f * Mathf.Sin(a * 7f));
                    return c + new Vector3(Mathf.Cos(a) * rr, 0f, -Mathf.Sin(a) * rr);
                }, new Vector2(1f, 1f)));
            }

            private void Bandages(Item it, Vector3 ground, int n)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = ground + new Vector3(R(-0.5f, 0.5f), 0f, R(-0.5f, 0.5f));
                    float yaw = R(0f, 360f), len = R(0.2f, 0.55f), phase = R(0f, 6f);
                    it.Paint(Swatch.White, () => it.Sheet(M.Paints, 10, 1, (u, v) => p + Yaw(yaw) * new Vector3((u - 0.5f) * len, 0.008f + 0.012f * Mathf.Abs(Mathf.Sin(u * 7f + phase)), (v - 0.5f) * 0.07f + 0.05f * Mathf.Sin(u * 5f + phase)), new Vector2(len, 0.07f), null, true));
                    if (i % 3 == 0) Stain(it, p + Vector3.up * 0.02f, R(0.03f, 0.07f));
                    if (i % 4 == 1) it.Paint(Swatch.White, () => it.Box(M.Paints, p + new Vector3(0.15f, 0.025f, 0.1f), new Vector3(0.14f, 0.05f, 0.09f), Yaw(yaw + 40f), 0.012f));
                    if (i % 4 == 1) it.Paint(Swatch.Red, () => it.Box(M.Paints, p + new Vector3(0.15f, 0.051f, 0.1f), new Vector3(0.05f, 0.004f, 0.016f), Yaw(yaw + 40f), 0.001f));
                }
            }

            private void Casings(Item it, Vector3 ground, int n, float spread)
            {
                it.Paint(Swatch.Brass, () =>
                {
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 p = ground + new Vector3(R(-1f, 1f) * spread, 0.009f, R(-1f, 1f) * spread), d = Yaw(R(0f, 360f)) * Vector3.right;
                        it.Rod(M.Paints, p, p + d * 0.055f, 0.009f, 5);
                    }
                });
            }

            /// <summary>A flat ammunition tin lying open, its lid beside it.</summary>
            /// <summary>A 20 litre can: pressed cross on both faces, three handles, a capped neck. <paramref name="lying"/>: on its side; on the floor only so, it stays under 0.15 m.</summary>
            private void Jerrycan(Item it, Vector3 ground, float yaw, M m = M.Army, bool lying = true)
            {
                var q = Yaw(yaw) * (lying ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity);
                Vector3 c = ground + Vector3.up * (lying ? 0.067f : 0.21f);
                Vector3 P(float x, float y, float z) => c + q * new Vector3(x, y, z);
                it.Box(m, c, new Vector3(0.33f, 0.41f, 0.15f), q, 0.035f);
                for (int side = -1; side <= 1; side += 2)
                    for (int d = -1; d <= 1; d += 2)
                        it.Box(m, P(0f, -0.03f, side * 0.074f), new Vector3(0.34f, 0.035f, 0.012f), q * Quaternion.Euler(0f, 0f, d * 46f), 0.005f);
                // the welded seam round it
                it.Box(m, c, new Vector3(0.342f, 0.422f, 0.012f), q, 0.003f);
                for (int k = -1; k <= 1; k++) it.Rod(m, P(-0.1f, 0.245f, k * 0.042f), P(0.07f, 0.245f, k * 0.042f), 0.009f, 6);
                for (int k = -1; k <= 1; k += 2) it.Box(m, P(k < 0 ? -0.1f : 0.07f, 0.225f, 0f), new Vector3(0.02f, 0.05f, 0.1f), q, 0.004f);
                it.Rod(m, P(0.12f, 0.19f, 0f), P(0.15f, 0.245f, 0f), 0.028f, 8);
                it.Rod(M.Rust, P(0.148f, 0.24f, 0f), P(0.158f, 0.262f, 0f), 0.034f, 8);
            }

            private void AmmoTin(Item it, Vector3 ground, float yaw)
            {
                var q = Yaw(yaw);
                Vector3 P(float x, float y, float z) => ground + q * new Vector3(x, y, z);
                it.Box(M.Army, P(0f, 0.012f, 0f), new Vector3(0.3f, 0.016f, 0.16f), q, 0.004f);
                for (int s = -1; s <= 1; s += 2)
                {
                    it.Box(M.Army, P(0f, 0.07f, s * 0.078f), new Vector3(0.3f, 0.13f, 0.008f), q, 0.002f);
                    it.Box(M.Army, P(s * 0.147f, 0.07f, 0f), new Vector3(0.008f, 0.13f, 0.16f), q, 0.002f);
                }
                it.Paint(Swatch.Yellow, () => it.Box(M.Paints, P(0f, 0.085f, 0.083f), new Vector3(0.18f, 0.012f, 0.002f), q, 0f));
                it.Box(M.Army, P(R(0.1f, 0.25f), 0.012f, 0.24f), new Vector3(0.31f, 0.018f, 0.17f), Yaw(yaw + R(-30f, 30f)), 0.004f);
                Casings(it, ground, 7, 0.35f);
            }

            private void Blanket(Item it, Vector3 ground, float yaw, float w, float d)
            {
                float phase = R(0f, 6f);
                it.Sheet(M.Burlap, 16, 10, (u, v) =>
                {
                    float x = (u - 0.5f) * w, z = (v - 0.5f) * d;
                    float crumple = Mathf.Abs(Mathf.Sin(x * 6f + phase + z * 3f) * Mathf.Sin(z * 8f - x * 2f)) * 0.07f;
                    return ground + Yaw(yaw) * new Vector3(x + 0.05f * Mathf.Sin(v * 9f), 0.008f + crumple, z + 0.05f * Mathf.Sin(u * 11f + phase));
                }, new Vector2(w, d), null, true);
            }

            private void Papers(Item it, Vector3 ground, int n)
            {
                it.Paint(Swatch.White, () =>
                {
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 p = ground + new Vector3(R(-0.8f, 0.8f), 0.006f + R(0f, 0.012f), R(-0.8f, 0.8f));
                        var q = Yaw(R(0f, 360f)) * Quaternion.Euler(R(-5f, 5f), 0f, R(-5f, 5f));
                        it.Box(M.Paints, p, new Vector3(0.21f, 0.002f, 0.29f), q, 0f);
                    }
                });
            }
        }
    }
}
