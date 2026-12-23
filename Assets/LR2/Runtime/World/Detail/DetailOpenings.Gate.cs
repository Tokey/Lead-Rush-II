using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Roller shutter gate: hood with beads and lips, shaped end brackets with bearing and shaft, guides of three angles with a groove,
    /// the last interlocking slats with a bottom bar and seal, and one of a side motor, a hand chain or a bare shaft stub.
    /// </summary>
    internal sealed partial class DetailOpenings
    {
        private sealed partial class Hole
        {
            private enum Drive { Motor, Chain, None }

            /// <summary>Knock in the jamb channel of each side: depth, where on the lowest length (0 to 1); the guide follows it.</summary>
            private float _dentL, _atL, _dentR, _atR;

            private static Vector2 Mm(float x, float y) => new Vector2(x * 0.001f, y * 0.001f);

            /// <summary>Hood, z from the wall out and y from its foot: groove lip below, two beads in front, flange on the wall.</summary>
            private static readonly Vector2[] s_hood =
            {
                Mm(0, 0), Mm(255, 0), Mm(255, 18), Mm(273, 18), Mm(273, 0), Mm(380, 92), Mm(380, 146), Mm(391, 155), Mm(391, 170), Mm(380, 179), Mm(380, 234),
                Mm(391, 243), Mm(391, 258), Mm(380, 267), Mm(380, 300), Mm(304, 380), Mm(14, 380), Mm(14, 420), Mm(0, 420)
            };
            private static readonly Vector2[] s_hoodFar = { Mm(0, 0), Mm(273, 0), Mm(380, 92), Mm(380, 300), Mm(304, 380), Mm(0, 380) };
            /// <summary>Guide: u from the edge of the opening into the wall side, v out from the face of the jamb channel. Groove 33 wide.</summary>
            private static readonly Vector2[] s_guide = { Mm(-13, 0), Mm(76, 0), Mm(76, 5), Mm(30, 5), Mm(30, 50), Mm(-13, 50), Mm(-13, 44), Mm(23, 44), Mm(23, 11), Mm(-13, 11) };
            private static readonly Vector2[] s_guideFar = { Mm(-13, 0), Mm(76, 0), Mm(76, 5), Mm(30, 50), Mm(-13, 50) };
            /// <summary>One slat, x out from its middle plane, y up: curved face, and at the top the hook that leaves a shadow line.</summary>
            private static readonly Vector2[] s_slat = { Mm(-6, 0), Mm(3, 2), Mm(8, 13), Mm(9, 36), Mm(8, 56), Mm(2, 64), Mm(-4, 68), Mm(6, 71), Mm(5, 78), Mm(-6, 76) };

            /// <summary>A section pushed through stations. <paramref name="at"/> places point p of the section at station i, so a length can be
            /// dented, sagged or cut at a slant. From level 2 on only the two ends are used. Written at the levels from..to.</summary>
            private void Prism(Vector2[] shape, int stations, System.Func<int, Vector2, Vector3> at, int from = 0, int to = 9, Vector2[] far = null, float recess = 0f, bool caps = true)
            {
                for (int l = from; l < s.Levels && l <= to; l++)
                {
                    if (!s.Level(l)) continue;
                    float e = s.Error(l);
                    var c = far != null && recess < e ? far : DetailKit.Simplify(shape, e * 0.5f, true);
                    float area = 0f;
                    for (int k = 0; k < c.Length; k++) { Vector2 p = c[k], q = c[(k + 1) % c.Length]; area += p.x * q.y - q.x * p.y; }
                    if (area < 0f) { c = (Vector2[])c.Clone(); System.Array.Reverse(c); }
                    int n = c.Length, step = l < 2 ? 1 : stations - 1;
                    float round = 0f;
                    for (int k = 0; k < n; k++)
                    {
                        Vector2 p = c[k], q = c[(k + 1) % n], g = q - p;
                        float gl = g.magnitude;
                        if (gl < 1e-6f) continue;
                        Vector2 mid = (p + q) * 0.5f, side = new Vector2(g.y, -g.x) / gl;
                        float run = 0f;
                        for (int i = 0; i + 1 < stations; i += step)
                        {
                            Vector3 A = at(i, p), B = at(i, q), C = at(i + step, q), D = at(i + step, p);
                            Vector3 nn = Vector3.Cross(C - A, D - B).normalized;
                            if (Vector3.Dot(nn, at(i, mid + side * 0.002f) - at(i, mid)) < 0f) nn = -nn;
                            float len = (D - A).magnitude;
                            s.Q(s.V(A, nn, new Vector2(round, run)), s.V(B, nn, new Vector2(round + gl, run)), s.V(C, nn, new Vector2(round + gl, run + len)), s.V(D, nn, new Vector2(round, run + len)));
                            run += len;
                        }
                        round += gl;
                    }
                    if (!caps) continue;
                    var t = DetailKit.Triangulate(c);
                    for (int end = 0; end < 2; end++)
                    {
                        int i = end == 0 ? 0 : stations - 1;
                        Vector3 outward = at(i, c[0]) - at(end == 0 ? 1 : stations - 2, c[0]);
                        for (int k = 0; k < t.Count; k += 3)
                        {
                            Vector3 A = at(i, c[t[k]]), B = at(i, c[t[k + 1]]), C = at(i, c[t[k + 2]]);
                            Vector3 nn = Vector3.Cross(B - A, C - A).normalized;
                            if (Vector3.Dot(nn, outward) < 0f) nn = -nn;
                            s.T(s.V(A, nn, c[t[k]]), s.V(B, nn, c[t[k + 1]]), s.V(C, nn, c[t[k + 2]]));
                        }
                    }
                }
            }

            /// <summary>Head of a screw, rivet or anchor, only near: a six-sided head close by, a small cone at the next level.</summary>
            private void Head(Vector3 at, Vector3 normal, float d, float high, int last = 1)
            {
                var q = DetailKit.Along(normal);
                Vector3 up = q * Vector3.up;
                for (int l = 0; l <= last && l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    Vector3 P(int k, float r, float y) { float a = k * Mathf.PI / 3f + at.x * 7f; return at + q * new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)); }
                    float rad = d * 0.5f;
                    for (int k = 0; k < 6; k++)
                    {
                        Vector3 n = (P(k, rad, 0f) + P(k + 1, rad, 0f)) * 0.5f - at;
                        n.Normalize();
                        if (l == 0)
                        {
                            s.Quad(P(k, rad, 0f), P(k + 1, rad, 0f), P(k + 1, rad * 0.8f, high), P(k, rad * 0.8f, high), (n + up * 0.2f).normalized);
                        }
                        else s.Tri(P(k, rad, 0f), P(k + 1, rad, 0f), at + up * high, (n + up).normalized);
                    }
                    if (l == 0) for (int k = 1; k < 5; k++) s.Tri(P(0, rad * 0.8f, high), P(k, rad * 0.8f, high), P(k + 1, rad * 0.8f, high), up);
                }
            }

            /// <summary>Box with a skip at one level range only.</summary>
            private void BoxAt(int from, int to, Vector3 c, Vector3 size, Quaternion q, DetailKit.Faces skip = DetailKit.Faces.None)
            {
                for (int l = from; l <= to && l < s.Levels; l++) DetailKit.One(s, l, c, size, q, skip);
            }

            /// <summary>Roller shutter. Everything stands outside: hood, brackets, guides on the jamb channels, the last slats, the drive.</summary>
            private void Shutter()
            {
                var r = new DetailRng(_o.Seed, 17);
                float a = Mathf.Max(0.02f, x0 - 0.13f), b = Mathf.Min(_w.Length - 0.02f, x1 + 0.13f), foot = y1 + 0.02f;
                float k = W > 2.6f ? 1f : 0.842f, high = 0.38f * k, deep = 0.38f * k;
                float axisY = foot + high * 0.5f, axisZ = F + deep * 0.46f;

                // which drive, on which side
                float pick = r.Next();
                int side0 = r.Chance(0.5f) ? 1 : -1, motorSide = 0;
                var drive = pick < 0.45f ? Drive.Motor : pick < 0.85f ? Drive.Chain : Drive.None;
                float Plate(int side) => side > 0 ? b + 0.008f : a - 0.008f;
                bool Room(int side, float reach, float above)
                {
                    float e = Plate(side), from = X(side) + side * 0.08f, p = Mathf.Min(from, e + side * reach), q = Mathf.Max(from, e + side * reach);
                    float low = y0 + above;
                    return (side > 0 ? _o.Right : _o.Left) != null && p > 0.02f && q < _w.Length - 0.02f && foot + high < _w.Height
                        && _w.Free(Rect.MinMaxRect(p, low, q, foot + high), 0.01f) && Free(_map, _w, p, low, F + 0.02f, q, foot + high, F + 0.33f);
                }
                if (drive == Drive.Motor)
                {
                    // the motor has its switch box under the chain
                    if (Room(side0, 0.37f, 0.92f)) motorSide = side0; else if (Room(-side0, 0.37f, 0.92f)) motorSide = -side0; else drive = Drive.Chain;
                }
                if (drive == Drive.Chain)
                {
                    if (Room(side0, 0.28f, 1.2f)) motorSide = side0; else if (Room(-side0, 0.28f, 1.2f)) motorSide = -side0; else drive = Drive.None;
                }

                int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 1.2f)), gone = r.Chance(0.5f) ? r.Int(0, n) : -1;
                // never the length next to the drive
                if (motorSide != 0 && gone == (motorSide > 0 ? n - 1 : 0)) gone = n > 1 ? (motorSide > 0 ? 0 : n - 1) : -1;

                Hood(r, a, b, foot, k, n, gone);
                if (gone >= 0) Roll(r, Mathf.Lerp(a, b, gone / (float)n), Mathf.Lerp(a, b, (gone + 1f) / n), foot, k);
                for (int side = -1; side <= 1; side += 2)
                {
                    Bracket(side, side > 0 ? b : a, foot, k, axisY, axisZ, drive == Drive.Motor && side == motorSide, drive == Drive.Chain && side == motorSide);
                    if ((side > 0 ? _o.Right : _o.Left) != null) Guide(r, side);
                }
                HeadAngle();
                Curtain(r, foot);
                if (drive != Drive.None) Works(r, drive, motorSide, Plate(motorSide), foot, axisY, axisZ);
            }

            private void Hood(DetailRng r, float a, float b, float foot, float k, int n, int gone)
            {
                var shape = new Vector2[s_hood.Length];
                var far = new Vector2[s_hoodFar.Length];
                float roof = _w.Height - 0.002f - foot;
                for (int i = 0; i < shape.Length; i++) shape[i] = new Vector2(s_hood[i].x * k, Mathf.Min(s_hood[i].y * k, roof));
                for (int i = 0; i < far.Length; i++) far[i] = s_hoodFar[i] * k;
                float sag = r.Range(0.004f, 0.01f), back = F + 0.002f, deep = 0.38f * k;
                float Sag(float x) => sag * Mathf.Sin(Mathf.PI * Mathf.Clamp01((x - a) / (b - a)));
                // each length sits a little higher or lower than the next, so the seams cast a line
                var step = new float[n + 1];
                for (int i = 0; i < n; i++) step[i] = r.Range(-0.004f, 0.004f);
                for (int i = 0; i < n; i++)
                {
                    float p = Mathf.Lerp(a, b, i / (float)n), q = Mathf.Lerp(a, b, (i + 1f) / n);
                    float dent = r.Chance(0.6f) ? r.Range(0.012f, 0.03f) : 0f, at = Mathf.Lerp(p, q, r.Range(0.35f, 0.65f)), lift = step[i];
                    if (i == gone) continue;
                    float[] x = dent > 0f ? new[] { p + 0.002f, at - 0.22f, at, at + 0.2f, q } : new[] { p + 0.002f, (p + q) * 0.5f, q };
                    float[] d = dent > 0f ? new[] { 0f, dent * 0.25f, dent, 0f, 0f } : new[] { 0f, 0f, 0f };
                    s.Begin(DetailMat.Sheet, true, indoor: false);
                    _w.Fix(s, Rect.MinMaxRect(p, foot, q, Mathf.Min(_w.Height, foot + deep)));
                    // the knock goes into the front only, the flange stays on the wall
                    Prism(shape, x.Length, (j, o) =>
                    {
                        float front = o.x / deep;
                        return new Vector3(x[j], foot + lift + o.y - Sag(x[j]) - d[j] * front * 0.4f, back + o.x - d[j] * front * front);
                    }, far: far, recess: 0.01f);
                    // joint strap over the seam
                    if (i > 0 && i - 1 != gone)
                    {
                        float yy = foot + Mathf.Max(lift, step[i - 1]) - Sag(p);
                        for (int l = 0; l < 3; l++)
                        {
                            if (!s.Level(l)) continue;
                            var line = l < 2
                                ? new[] { shape[4], shape[5], shape[6], shape[7], shape[8], shape[9], shape[10], shape[11], shape[12], shape[13], shape[14], shape[15], shape[16] }
                                : new[] { far[1], far[2], far[3], far[4], new Vector2(0.014f * k, 0.38f * k) };
                            var off = new Vector3[line.Length];
                            for (int j = 0; j < line.Length; j++)
                            {
                                Vector2 g = (line[Mathf.Min(j + 1, line.Length - 1)] - line[Mathf.Max(j - 1, 0)]).normalized, m = new Vector2(g.y, -g.x);
                                off[j] = new Vector3(0f, yy + line[j].y + m.y * 0.004f, back + line[j].x + m.x * 0.004f);
                            }
                            for (int j = 0; j + 1 < line.Length; j++)
                            {
                                Vector3 g = off[j + 1] - off[j], nn = new Vector3(0f, -g.z, g.y).normalized;
                                Vector3 P(int v, float xx) => off[v] + new Vector3(xx, 0f, 0f);
                                s.Quad(P(j, p - 0.025f), P(j, p + 0.025f), P(j + 1, p + 0.025f), P(j + 1, p - 0.025f), nn);
                            }
                        }
                        foreach (var at2 in new[] { new Vector3(p, yy + 0.046f * k, back + 0.327f * k + 0.004f), new Vector3(p, yy + 0.205f * k, back + 0.38f * k + 0.004f), new Vector3(p, yy + 0.34f * k, back + 0.343f * k + 0.003f) })
                            Head(at2, at2.y - yy < 0.1f ? new Vector3(0f, -0.76f, 0.65f) : at2.y - yy < 0.3f ? Out : new Vector3(0f, 0.7f, 0.72f), 0.014f, 0.005f);
                    }
                    // screws through the wall flange
                    if (foot + 0.4f * k < _w.Height)
                        for (int j = 0; j < 4; j++)
                        {
                            float sx = Mathf.Lerp(p, q, (j + 0.5f) / 4f);
                            Head(new Vector3(sx, foot + lift - Sag(sx) + 0.401f * k, back + 0.014f * k), Out, 0.014f, 0.006f, 0);
                        }
                    s.End();
                }
            }

            /// <summary>Where the hood is torn off: the barrel with two turns of curtain on it, what is left of back plate and lid.</summary>
            private void Roll(DetailRng r, float p, float q, float foot, float k)
            {
                float high = 0.38f * k, y = foot + high * 0.5f, z = F + high * 0.46f;
                s.Begin(DetailMat.Sheet, true, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(p, foot, q, Mathf.Min(_w.Height, foot + high)));
                // two turns of slats as a stepped spiral, the outer end at the back where the curtain leaves
                const int Turn = 11, Steps = Turn * 2;
                var shape = new List<Vector2>(Steps * 3 + 2);
                float spin = r.Range(-0.15f, 0.15f);
                Vector2 At(int i, float more) { float w = Mathf.PI + spin - (Steps - i) * Mathf.PI * 2f / Turn, rad = (0.095f + 0.045f * i / Steps + more) * k; return new Vector2(Mathf.Cos(w) * rad, Mathf.Sin(w) * rad); }
                for (int i = 0; i < Steps; i++) { shape.Add(At(i, 0.017f)); shape.Add(At(i + 1, -0.001f)); }
                for (int i = Steps; i >= 0; i--) shape.Add(At(i, -0.009f));
                // the curtain has run to one side: at the other the barrel and the end of the roll show
                bool left = r.Chance(0.5f);
                float u = p + (left ? 0.19f : 0.02f), v = q - (left ? 0.02f : 0.19f), off = r.Range(0.008f, 0.02f);
                Prism(shape.ToArray(), 2, (j, o) => new Vector3(j == 0 ? u : v, y + o.y - (j == 0 ? 0f : off), z + o.x), 0, 1);
                for (int l = 2; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    var ring = new Vector2[8];
                    for (int i = 0; i < 8; i++) ring[i] = new Vector2(Mathf.Cos(i * Mathf.PI / 4f), Mathf.Sin(i * Mathf.PI / 4f)) * (0.14f * k);
                    Prism(ring, 2, (j, o) => new Vector3(j == 0 ? u : v, y + o.y, z + o.x), l, l);
                }
                // end locks at both ends of the turns
                for (int i = 0; i < 5; i++)
                {
                    float w = Mathf.PI * (-0.45f + 0.2f * i) + spin, rad = 0.142f * k;
                    var d = new Vector3(0f, Mathf.Sin(w), Mathf.Cos(w));
                    float x = i % 2 == 0 ? u + 0.008f : v - 0.008f;
                    BoxAt(0, 1, new Vector3(x, y, z) + d * rad, new Vector3(0.016f, 0.05f, 0.022f), DetailKit.Facing(d, Right) * Quaternion.AngleAxis(90f, Out));
                }
                // back plate with its flange, three screws left, a bent strap, what is left of the lid
                float flange = Mathf.Min(_w.Height - 0.002f, foot + 0.42f * k);
                DetailKit.Box(s, new Vector3((p + q) * 0.5f, (foot + flange) * 0.5f, F + 0.004f), new Vector3(q - p, flange - foot, 0.004f), 0f, DetailKit.Faces.Back);
                for (int i = 0; i < 3; i++) Head(new Vector3(Mathf.Lerp(p, q, 0.14f + 0.33f * i), flange - 0.02f, F + 0.006f), Out, 0.016f, 0.008f, 0);
                DetailKit.TornPlate(s, new Vector3((p + q) * 0.5f, foot + high, F + 0.012f), new Vector2(q - p, high * 0.72f), DetailKit.Facing(Vector3.down, Out), 0.003f, high * 0.45f, 38f, _seed + 300, 0.15f);
                float sx = Mathf.Lerp(p, q, r.Range(0.25f, 0.75f));
                s.End();
                // barrel and the bent strap, near only
                s.Begin(DetailMat.Sheet, endsAt: 14f, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(p, foot, q, Mathf.Min(_w.Height, foot + high)));
                DetailKit.Lathe(s, new Vector3(p, y, z), Right, new[] { new Vector2(0f, 0f), new Vector2(0.084f * k, 0f), new Vector2(0.084f * k, q - p), new Vector2(0f, q - p) }, 16);
                DetailKit.Sweep(s, DetailSection.Box(0.04f, 0.004f), new[] { new Vector3(sx, foot + high, F + 0.01f), new Vector3(sx + 0.01f, foot + high - 0.04f, z + 0.15f * k), new Vector3(sx + 0.035f, y - 0.05f, z + 0.168f * k), new Vector3(sx + 0.06f, foot - 0.07f, z + 0.14f * k) }, Out);
                s.End();
            }

            /// <summary>End plate with its flanged edge, the angle that bolts it to the wall, bearing and square shaft end.</summary>
            private void Bracket(int side, float x, float foot, float k, float axisY, float axisZ, bool motor, bool wheel)
            {
                float high = 0.38f * k, roof = _w.Height - 0.002f, face = x + side * 0.008f;
                var n = new Vector3(side, 0f, 0f);
                s.Begin(DetailMat.Rust, true, indoor: false);
                _w.Fix(s, side > 0 ? Rect.MinMaxRect(x - 0.2f, foot, x, Mathf.Min(_w.Height, foot + high)) : Rect.MinMaxRect(x, foot, x + 0.2f, Mathf.Min(_w.Height, foot + high)));
                Vector2 P(float z, float y) => new Vector2(z * 0.001f * k, Mathf.Min(y * 0.001f * k, roof - foot));
                var outline = new[] { P(0, -45), P(280, -45), P(415, 92), P(415, 315), P(320, 418), P(0, 445) };
                var q = Quaternion.LookRotation(-Right, Up);
                DetailKit.Slab(s, outline, 0.008f, new Vector3(x + side * 0.004f, foot, F), q, 0.0015f);
                // edge turned outward along the bottom and the front
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p0 = new Vector3(face, foot + outline[i].y, F + outline[i].x), p1 = new Vector3(face, foot + outline[i + 1].y, F + outline[i + 1].x), d = p1 - p0;
                    Vector3 up = Vector3.Cross(d, Right).normalized;
                    if (Vector3.Dot(up, (p0 + p1) * 0.5f - new Vector3(face, axisY, axisZ - 0.05f)) < 0f) up = -up;
                    var rot = Quaternion.LookRotation(d.normalized, up);
                    BoxAt(0, 1, (p0 + p1) * 0.5f + n * 0.015f - up * 0.0025f, new Vector3(0.03f, 0.005f, d.magnitude), rot);
                }
                // wall angle behind, three bolts
                float a0 = foot - 0.045f * k, a1 = Mathf.Min(roof, foot + 0.445f * k);
                DetailKit.Box(s, new Vector3(face + side * 0.028f, (a0 + a1) * 0.5f, F + 0.004f), new Vector3(0.056f, a1 - a0, 0.008f), 0.0015f, DetailKit.Faces.Back);
                for (int i = 0; i < 3; i++) Head(new Vector3(face + side * 0.032f, Mathf.Lerp(a0 + 0.035f, a1 - 0.035f, i * 0.5f), F + 0.008f), Out, 0.026f, 0.013f);
                if (!motor)
                {
                    // bearing housing with four bolts, the shaft through it and its cotter
                    DetailKit.Box(s, new Vector3(face + side * 0.006f, axisY, axisZ), new Vector3(0.012f, 0.14f * k, 0.14f * k), 0.002f, side > 0 ? DetailKit.Faces.Left : DetailKit.Faces.Right);
                    for (int i = 0; i < 4; i++) Head(new Vector3(face + side * 0.012f, axisY + ((i >> 1) * 2 - 1) * 0.052f * k, axisZ + ((i & 1) * 2 - 1) * 0.052f * k), n, 0.022f, 0.012f);
                    DetailKit.Drum(s, new Vector3(face + side * 0.012f, axisY, axisZ), n, 0.052f * k, 0.024f, 0.005f, 16, false);
                    if (!wheel)
                    {
                        DetailKit.Box(s, new Vector3(face + side * 0.06f, axisY, axisZ), new Vector3(0.05f, 0.03f, 0.03f), Quaternion.AngleAxis(23f, Right), 0.003f);
                        DetailKit.Rod(s, new Vector3(face + side * 0.07f, axisY + 0.032f, axisZ), new Vector3(face + side * 0.07f, axisY - 0.034f, axisZ + 0.006f), 0.004f, true, 6);
                    }
                }
                s.End();
            }

            /// <summary>Guide of three angles on the jamb channel, anchor bolts, flared mouth at the top.</summary>
            private void Guide(DetailRng r, int side)
            {
                float edge = X(side), face = F + 0.007f, lo = y0 + 0.015f, hi = y1 + 0.02f;
                int m = Mathf.Max(2, Mathf.RoundToInt(H / 1.15f));
                bool off = r.Chance(0.3f);
                float torn = off ? Mathf.Lerp(lo, lo + (hi - lo) / m, 0.55f) : lo;
                float dent = side > 0 ? _dentR : _dentL, where = side > 0 ? _atR : _atL;
                for (int i = 0; i < m; i++)
                {
                    float p = lo + (hi - lo) * i / m + (i > 0 ? 0.002f : 0f), q = lo + (hi - lo) * (i + 1) / m - (i < m - 1 ? 0.002f : 0f);
                    if (i == 0 && off) p = torn;
                    s.Begin(DetailMat.Sheet, indoor: false);
                    FixSide(side, p, Mathf.Min(q, y1));
                    float[] y = { p, q }, d = { 0f, 0f };
                    // bent where the channel behind it is knocked in
                    if (i == 0 && dent > 0f)
                    {
                        float A = y0, B = y0 + H / m;
                        y = new[] { p, Mathf.Max(p + 0.02f, Mathf.Lerp(A, B, where - 0.22f)), Mathf.Max(p + 0.04f, Mathf.Lerp(A, B, where)), Mathf.Max(p + 0.06f, Mathf.Lerp(A, B, where + 0.18f)), q };
                        d = new[] { 0f, dent * 0.25f, dent, 0f, 0f };
                    }
                    bool slant = i == 0 && off;
                    Prism(s_guide, y.Length, (j, o) => new Vector3(edge + side * (o.x - d[j]), y[j] + (slant && j == 0 ? (o.x + 0.013f) * 0.9f : 0f), face + o.y), 0, 2, s_guideFar, 0.01f);
                    for (int l = 3; l < s.Levels; l++)
                        DetailKit.One(s, l, new Vector3(edge + side * 0.032f, (p + q) * 0.5f, face + 0.025f), new Vector3(0.088f, q - p, 0.05f), Quaternion.identity,
                            DetailKit.Faces.Back | DetailKit.Faces.Top | DetailKit.Faces.Bottom);
                    for (float ay = y0 + 0.15f; ay < hi - 0.2f; ay += 0.45f)
                        if (ay >= p + 0.05f && ay < q - 0.03f && r.Chance(0.92f)) Anchor(new Vector3(edge + side * 0.054f, ay, face + 0.005f));
                    if (i == m - 1)
                    {
                        // bell mouth: the lips flare open so the slats find the groove
                        float b0 = hi - 0.16f;
                        var lip = new[] { Mm(-13, 50), Mm(23, 50), Mm(23, 55), Mm(-13, 55) };
                        Prism(lip, 3, (j, o) => new Vector3(edge + side * (o.x - (j == 2 && o.x < 0f ? 0.014f : 0f)), j == 0 ? b0 : j == 1 ? b0 + 0.09f : hi - 0.004f, face + o.y + (j == 2 ? 0.014f : 0f)), 0, 1);
                    }
                    s.End();
                }
                if (!off) return;
                // the anchor that stayed when the lower end was torn away
                s.Begin(DetailMat.Rust, endsAt: 30f, indoor: false);
                FixSide(side, y0 + 0.1f, torn);
                Vector3 at = new Vector3(edge + side * 0.054f, y0 + 0.15f, face);
                DetailKit.Rod(s, at, at + new Vector3(side * 0.004f, -0.006f, 0.026f), 0.006f, true, 6);
                Anchor(at + new Vector3(side * 0.003f, -0.004f, 0.016f));
                s.End();
            }

            private void Anchor(Vector3 at)
            {
                Head(at, Out, 0.03f, 0.003f, 0);
                Head(at + Out * 0.003f, Out, 0.02f, 0.01f);
            }

            /// <summary>Angle that guards the lower edge of the lintel.</summary>
            private void HeadAngle()
            {
                float lo = y1 - 0.03f;
                s.Begin(DetailMat.Rust, endsAt: 14f, indoor: false);
                FixOver(x0, x1);
                DetailKit.Bar(s, DetailSection.L(0.05f, 0.05f, 0.006f), new Vector3(x0 + 0.014f, lo, F + 0.021f), new Vector3(x1 - 0.014f, lo, F + 0.021f), Up);
                s.End();
            }

            /// <summary>The last slats still out of the hood, the bottom bar of two angles, its seal, lift handle and stops.</summary>
            private void Curtain(DetailRng r, float foot)
            {
                float zc = F + 0.034f;
                // the bar stays over head height
                float drop = Mathf.Clamp(r.Range(0.13f, 0.21f), 0.05f, Mathf.Max(0.05f, foot - y0 - 2.29f));
                float tilt = Mathf.Tan(r.Range(-0.6f, 0.6f) * Mathf.Deg2Rad), bar = foot - drop, cx = (x0 + x1) * 0.5f;
                float xa = x0 + (_o.Left != null ? -0.015f : 0f), xb = x1 + (_o.Right != null ? 0.015f : 0f);
                // one end out of its guide, pulled forward
                int loose = r.Chance(0.25f) ? (r.Chance(0.5f) ? 1 : -1) : 0;
                int slats = Mathf.Max(1, Mathf.CeilToInt((drop + 0.025f) / 0.075f));
                var x = loose == 0 ? new[] { xa, cx + r.Range(-0.3f, 0.3f), xb }
                    : loose > 0 ? new[] { xa, cx, x1 - 0.42f, x1 - 0.032f } : new[] { x0 + 0.032f, x0 + 0.42f, cx, xb };
                int end = loose > 0 ? x.Length - 1 : loose < 0 ? 0 : -1;
                float Y(float at) => (at - cx) * tilt;
                s.Begin(DetailMat.Sheet, true, indoor: false);
                FixOver(x0, x1);
                for (int j = 0; j < slats; j++)
                {
                    float y = bar + j * 0.075f, sag = r.Range(0f, 0.007f), dz = r.Range(-0.001f, 0.005f);
                    bool pulled = loose != 0 && j == 0;
                    Prism(s_slat, x.Length, (i, o) =>
                    {
                        bool mid = i > 0 && i < x.Length - 1;
                        bool out_ = pulled && i == end;
                        return new Vector3(x[i], y + o.y + Y(x[i]) - (mid ? sag : 0f) - (out_ ? 0.028f : 0f), zc + o.x + (mid ? dz : 0f) + (out_ ? 0.034f : 0f));
                    }, 0, 1, caps: j == 0);
                }
                // further off the curtain is one plate
                for (int l = 2; l < s.Levels; l++)
                    DetailKit.One(s, l, new Vector3(cx, bar + (foot + 0.02f - bar) * 0.5f, zc), new Vector3(xb - xa, foot + 0.02f - bar, 0.014f), Quaternion.identity, DetailKit.Faces.Top);   // the back is seen from inside

                // bottom bar: two angles back to back
                s.Mat(DetailMat.Rust);
                float under = bar - 0.051f;
                var tee = new[] { Mm(-22, 0), Mm(22, 0), Mm(22, 6), Mm(5, 6), Mm(5, 51), Mm(-5, 51), Mm(-5, 6), Mm(-22, 6) };
                Vector3 OnBar(int i, Vector2 o) { bool out_ = i == end; return new Vector3(x[i], under + o.y + Y(x[i]) - (out_ ? 0.028f : 0f), zc + o.x + (out_ ? 0.034f : 0f)); }
                Prism(tee, x.Length, OnBar, 0, 2, new[] { Mm(-10, 0), Mm(10, 0), Mm(10, 51), Mm(-10, 51) }, 0.01f);
                for (int l = 3; l < s.Levels; l++) Prism(new[] { Mm(-16, -8), Mm(16, -8), Mm(16, 51), Mm(-16, 51) }, x.Length, OnBar, l, l);
                for (float bx = x[0] + 0.2f; bx < x[x.Length - 1] - 0.1f; bx += 0.42f) Head(new Vector3(bx, under + 0.03f + Y(bx), zc + 0.005f), Out, 0.018f, 0.008f, 0);
                // rubber seal in two lengths, one end come loose
                s.Mat(DetailMat.DarkMetal);
                float droop = r.Range(0.016f, 0.03f), cut = Mathf.Lerp(x0, x1, r.Range(0.35f, 0.65f));
                int hang = r.Chance(0.5f) ? 1 : 0;
                var seal = new[] { Mm(-12, 0), Mm(-10, -8), Mm(0, -13), Mm(10, -8), Mm(12, 0) };
                for (int h = 0; h < 2; h++)
                {
                    float u = h == 0 ? x[0] + 0.02f : cut + 0.008f, v = h == 0 ? cut - 0.008f : x[x.Length - 1] - 0.02f;
                    bool loosened = h == hang;
                    var sx = loosened ? (h == 0 ? new[] { u, u + 0.4f, v } : new[] { u, v - 0.4f, v }) : new[] { u, (u + v) * 0.5f, v };
                    float d0 = loosened && h == 0 ? droop : 0f, d2 = loosened && h == 1 ? droop : 0f;
                    float Pull(float at) => loose > 0 ? Mathf.InverseLerp(x1 - 0.42f, x1 - 0.032f, at) : loose < 0 ? Mathf.InverseLerp(x0 + 0.42f, x0 + 0.032f, at) : 0f;
                    Prism(seal, 3, (i, o) => new Vector3(sx[i], under + o.y + Y(sx[i]) - 0.028f * Pull(sx[i]) - (i == 0 ? d0 : i == 2 ? d2 : 0f), zc + o.x + 0.034f * Pull(sx[i])), 0, 1);
                }
                // lift handle and the two stops, near only
                s.End();
                s.Begin(DetailMat.DarkMetal, endsAt: 14f, indoor: false);
                FixOver(x0, x1);
                float hx = Mathf.Lerp(x0, x1, r.Chance(0.5f) ? 0.35f : 0.65f), hy = under + 0.03f + Y(hx);
                DetailKit.Tube(s, new[] { new Vector3(hx - 0.07f, hy, zc + 0.004f), new Vector3(hx - 0.066f, hy - 0.072f, zc + 0.019f), new Vector3(hx + 0.066f, hy - 0.072f, zc + 0.019f), new Vector3(hx + 0.07f, hy, zc + 0.004f) }, 0.0065f, 0.015f, false, 8);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (side == loose) continue;
                    float lx = X(side) - side * 0.06f;
                    DetailKit.Box(s, new Vector3(lx, under + 0.035f + Y(lx), zc + 0.014f), new Vector3(0.035f, 0.05f, 0.02f), 0.004f, DetailKit.Faces.Back);
                }
                if (loose != 0)
                {
                    // the end lock that came out with it
                    float ex = x[end];
                    DetailKit.Box(s, new Vector3(ex + loose * 0.006f, bar + 0.036f + Y(ex) - 0.028f, zc + 0.034f), new Vector3(0.016f, 0.064f, 0.026f), 0.003f);
                }
                s.End();
            }

            /// <summary>Side motor or chain wheel, the hand chain down to the hands, and for the motor its switch box and conduit.</summary>
            private void Works(DetailRng r, Drive drive, int side, float e, float foot, float axisY, float axisZ)
            {
                var n = new Vector3(side, 0f, 0f);
                bool motor = drive == Drive.Motor;
                Vector3 wheel;
                float radius;
                Rect held = side > 0 ? Rect.MinMaxRect(e - 0.02f, foot - 0.1f, e + 0.25f, Mathf.Min(_w.Height, foot + 0.34f)) : Rect.MinMaxRect(e - 0.25f, foot - 0.1f, e + 0.02f, Mathf.Min(_w.Height, foot + 0.34f));
                if (motor)
                {
                    float x = e + side * 0.077f;
                    s.Begin(DetailMat.Sheet, indoor: false);
                    _w.Fix(s, held);
                    // gear case with the joint of its two halves, a shaft cover, the motor hanging under it
                    DetailKit.Box(s, new Vector3(x, axisY, axisZ), new Vector3(0.15f, 0.19f, 0.17f), 0.022f);
                    DetailKit.Box(s, new Vector3(x, axisY, axisZ), new Vector3(0.022f, 0.214f, 0.194f), 0.006f);
                    DetailKit.Drum(s, new Vector3(x + side * 0.074f, axisY, axisZ), n, 0.052f, 0.02f, 0.006f, 16, false);
                    for (int i = 0; i < 4; i++) Head(new Vector3(x + side * 0.076f, axisY + ((i >> 1) * 2 - 1) * 0.066f, axisZ + ((i & 1) * 2 - 1) * 0.056f), n, 0.02f, 0.01f);
                    // further off the motor is one plain cylinder
                    var round = new Vector2[8];
                    for (int i = 0; i < 8; i++) round[i] = new Vector2(Mathf.Cos(i * Mathf.PI / 4f), Mathf.Sin(i * Mathf.PI / 4f)) * 0.064f;
                    Prism(round, 2, (j, o) => new Vector3(x + o.x, axisY - (j == 0 ? 0.092f : 0.342f), axisZ + o.y), 2, 2);
                    DetailKit.Box(s, new Vector3(x + side * 0.074f, axisY - 0.2f, axisZ), new Vector3(0.042f, 0.09f, 0.07f), 0.008f);
                    wheel = new Vector3(x, axisY, axisZ + 0.122f);
                    radius = 0.072f;
                }
                else
                {
                    // small worm gear on the shaft end
                    s.Begin(DetailMat.Sheet, indoor: false);
                    _w.Fix(s, held);
                    DetailKit.Box(s, new Vector3(e + side * 0.062f, axisY, axisZ), new Vector3(0.075f, 0.1f, 0.1f), 0.015f);
                    DetailKit.Drum(s, new Vector3(e + side * 0.098f, axisY, axisZ), n, 0.026f, 0.016f, 0.004f, 8, false);
                    wheel = new Vector3(e + side * 0.135f, axisY, axisZ + 0.082f);
                    radius = 0.105f;
                }
                // further off the wheel is one flat disc
                s.Mat(DetailMat.DarkMetal);
                for (int l = 2; l <= 3 && l < s.Levels; l++)
                {
                    var disc = new Vector2[6];
                    for (int i = 0; i < 6; i++) disc[i] = new Vector2(Mathf.Cos(i * Mathf.PI / 3f), Mathf.Sin(i * Mathf.PI / 3f)) * radius;
                    Prism(disc, 2, (j, o) => wheel + new Vector3(o.x, o.y, j == 0 ? -0.008f : 0.008f), l, l);
                }
                s.End();
                if (motor)
                {
                    s.Begin(DetailMat.Sheet, endsAt: 14f, indoor: false);
                    _w.Fix(s, held);
                    var pr = new[]
                    {
                        Mm(48, 0), Mm(48, 14), Mm(62, 20), Mm(62, 48), Mm(73, 50), Mm(73, 60), Mm(62, 62), Mm(62, 88), Mm(73, 90), Mm(73, 100), Mm(62, 102),
                        Mm(62, 128), Mm(73, 130), Mm(73, 140), Mm(62, 142), Mm(62, 196), Mm(56, 202), Mm(56, 242), Mm(46, 250), Mm(0, 250)
                    };
                    DetailKit.Lathe(s, new Vector3(wheel.x, axisY - 0.092f, axisZ), Vector3.down, pr, 12);
                    s.End();
                }
                // near: not drawn from the second switch of level on
                s.Begin(DetailMat.DarkMetal, endsAt: 14f, indoor: false);
                _w.Fix(s, held);
                if (!motor) DetailKit.Box(s, new Vector3((wheel.x + e + side * 0.062f) * 0.5f, axisY, axisZ + 0.052f), new Vector3(0.1f, 0.05f, 0.016f), 0.004f);
                // the chain wheel: grooved rim, four spokes, hub and a guard over the chain
                var rim = new Vector3[16];
                for (int i = 0; i < 16; i++) { float w = i * Mathf.PI / 8f; rim[i] = wheel + new Vector3(Mathf.Cos(w) * radius, Mathf.Sin(w) * radius, 0f); }
                DetailKit.Tube(s, rim, 0.01f, 0f, false, 8, true);
                for (int i = 0; i < 4; i++)
                {
                    var q = Quaternion.AngleAxis(45f + 90f * i, Out);
                    DetailKit.Box(s, wheel + q * new Vector3(radius * 0.5f, 0f, 0f), new Vector3(radius, 0.016f, 0.01f), q, 0f, DetailKit.Faces.Ends);
                }
                DetailKit.Drum(s, wheel - Out * 0.045f, Out, 0.02f, 0.062f, 0.004f, 10);
                var guard = new Vector3[9];
                for (int i = 0; i < 9; i++) { float w = i * Mathf.PI / 8f; guard[i] = wheel + new Vector3(Mathf.Cos(w) * (radius + 0.024f), Mathf.Sin(w) * (radius + 0.024f), 0f); }
                DetailKit.Tube(s, guard, 0.006f, 0f, true, 6);
                for (int i = 0; i < 9; i += 8) DetailKit.Rod(s, guard[i], guard[i] + new Vector3(-side * 0.03f, 0f, -0.075f), 0.005f, false, 6);
                s.End();
                Chain(r, side, wheel, radius);
                if (motor) Switch(r, side, e, wheel, axisY, axisZ);
            }

            private void Chain(DetailRng r, int side, Vector3 wheel, float radius)
            {
                float low = y0 + 1.22f, near = F + 0.04f, mid = Mathf.Min(y0 + 2.25f, wheel.y - 0.4f), bow = r.Range(0.004f, 0.016f) * side;
                // drawn over to the jamb: the brick piers begin 24 cm from the opening
                float jamb = X(side) + side * 0.128f;
                s.Begin(DetailMat.DarkMetal, endsAt: 40f, indoor: false);
                float xa = Mathf.Min(wheel.x - radius, jamb - 0.05f), xb = Mathf.Max(wheel.x + radius, jamb + 0.05f);
                _w.Fix(s, Rect.MinMaxRect(xa, low, xb, mid + 0.4f));
                for (int k = -1; k <= 1; k += 2)
                {
                    var path = new[]
                    {
                        new Vector3(wheel.x + k * radius, wheel.y, wheel.z), new Vector3(wheel.x + k * radius * 0.9f + bow * 0.3f, wheel.y - 0.22f, wheel.z - 0.01f),
                        new Vector3(jamb + k * 0.038f + bow, mid, near), new Vector3(jamb + k * 0.032f + bow * 0.4f, low + 0.06f, near), new Vector3(jamb + bow * 0.4f, low, near)
                    };
                    // links, every second one turned
                    float at = 0.01f, done = 0f;
                    int link = k > 0 ? 1 : 0;
                    for (int i = 0; i + 1 < path.Length; i++)
                    {
                        Vector3 d = path[i + 1] - path[i];
                        float len = d.magnitude;
                        d /= len;
                        var along = Quaternion.FromToRotation(Up, d);
                        for (; at < done + len; at += 0.05f, link++)
                            DetailKit.One(s, 0, path[i] + d * (at - done), new Vector3(0.022f, 0.056f, 0.009f), along * Quaternion.AngleAxis((link & 1) * 90f + 20f, Up));
                        done += len;
                        // one level further off the chain is a thin bar
                        DetailKit.One(s, 1, (path[i] + path[i + 1]) * 0.5f, new Vector3(0.011f, len, 0.011f), along, DetailKit.Faces.Bottom | DetailKit.Faces.Top);
                    }
                }
                s.End();
                // keeper on the wall that holds one side of the loop
                s.Begin(DetailMat.DarkMetal, endsAt: 14f, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(xa, low, xb, mid + 0.4f));
                float ky = y0 + r.Range(1.45f, 1.6f), kx = jamb + 0.034f * side + bow * 0.55f;
                DetailKit.Tube(s, new[] { new Vector3(kx - 0.022f * side, ky, F), new Vector3(kx - 0.022f * side, ky, near + 0.012f), new Vector3(kx + 0.022f * side, ky, near + 0.012f), new Vector3(kx + 0.022f * side, ky - 0.02f, near - 0.008f) }, 0.006f, 0.012f, true, 6);
                BoxAt(0, 1, new Vector3(kx - 0.022f * side, ky, F + 0.004f), new Vector3(0.035f, 0.07f, 0.008f), Quaternion.identity, DetailKit.Faces.Back);
                s.End();
            }

            private void Switch(DetailRng r, int side, float e, Vector3 wheel, float axisY, float axisZ)
            {
                float x = X(side) + side * 0.138f, y = y0 + 1.04f, z = F + 0.0225f;
                bool open = r.Chance(0.2f);
                s.Begin(DetailMat.Sheet, endsAt: 60f, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(x - 0.05f, y - 0.1f, x + 0.05f, y + 0.1f));
                DetailKit.Box(s, new Vector3(x, y, z), new Vector3(0.092f, 0.19f, 0.045f), 0.006f, DetailKit.Faces.Back);
                if (!open) DetailKit.Box(s, new Vector3(x, y, F + 0.047f), new Vector3(0.072f, 0.168f, 0.005f), 0.0015f, DetailKit.Faces.Back);
                s.Mat(DetailMat.DarkMetal);
                if (open)
                {
                    // the door is gone: what was behind it
                    BoxAt(0, 2, new Vector3(x, y, F + 0.046f), new Vector3(0.068f, 0.162f, 0.002f), Quaternion.identity, DetailKit.Faces.Back);
                    for (int i = 0; i < 3; i++)
                        DetailKit.Tube(s, new[] { new Vector3(x - 0.02f + 0.02f * i, y + 0.06f, F + 0.048f), new Vector3(x + r.Range(-0.025f, 0.025f), y - 0.02f, F + 0.055f), new Vector3(x + r.Range(-0.04f, 0.04f), y - 0.13f - 0.03f * i, F + 0.05f) }, 0.004f, 0.02f, true, 4);
                }
                else
                {
                    for (int i = 0; i < 2; i++) DetailKit.Drum(s, new Vector3(x, y + 0.035f - 0.07f * i, F + 0.049f), Out, 0.015f, 0.009f, 0.002f, 8, false);
                    for (int i = 0; i < 4; i++) Head(new Vector3(x + ((i & 1) * 2 - 1) * 0.026f, y + ((i >> 1) * 2 - 1) * 0.072f, F + 0.049f), Out, 0.009f, 0.003f, 0);
                }
                s.End();
                // conduit up the wall and across to the terminal box of the motor
                float cz = F + 0.014f, up = axisY - 0.2f, term = e + side * 0.165f;
                s.Begin(DetailMat.DarkMetal, endsAt: 14f, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(x - 0.03f, y + 0.09f, x + 0.03f, up));
                DetailKit.Tube(s, new[] { new Vector3(x, y + 0.092f, cz), new Vector3(x, up, cz), new Vector3(term + side * 0.035f, up, cz), new Vector3(term + side * 0.035f, up, axisZ), new Vector3(term - side * 0.012f, up, axisZ) }, 0.011f, 0.035f, true, 6);
                DetailKit.Drum(s, new Vector3(x, y + 0.093f, cz), Up, 0.015f, 0.022f, 0.003f, 8, false);
                for (int i = 0; i < 3; i++)
                {
                    float cy = Mathf.Lerp(y + 0.25f, up - 0.2f, i * 0.5f);
                    BoxAt(0, 1, new Vector3(x, cy, F + 0.014f), new Vector3(0.048f, 0.018f, 0.028f), Quaternion.identity, DetailKit.Faces.Back);
                }
                s.End();
            }
        }
    }
}
