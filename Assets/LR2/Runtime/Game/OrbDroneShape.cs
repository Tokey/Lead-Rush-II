using System;
using System.Collections.Generic;
using LR2.World;
using UnityEngine;
using Sheet = LR2.World.LR2BigDetail.Sheet;

namespace LR2.Game
{
    /// <summary>
    /// The drone's shapes and its paint, in the drone's own metres (+Z is where the eye looks). Numbers only, so that both can be
    /// worked out on another thread. All of it lies in a picture <see cref="Atlas"/> metres square: the armour plates unrolled round
    /// the ball in the upper half, and below them strips of bare metal, dark inner metal, painted steel and the glass of the eye.
    /// Parts of a mesh: 0 the armour (the range target tints it), 1 everything else, 2 what glows.
    /// </summary>
    internal sealed class OrbDroneShape
    {
        internal const float Atlas = 1.6f;
        private const float R = 0.248f, Core = 0.212f, Thick = 0.016f;
        /// <summary>The body is drawn this much larger than the shapes are made: the plates then are as wide as the ball of the
        /// prefab (radius 0.275), so that what a player aims at keeps its size. Ring, antennae, shroud and brow stay close to the
        /// collider's 0.32.</summary>
        internal const float Drawn = 0.275f / R;
        // the rotor and its shroud sit this much down into the top of the body
        private const float Sink = 0.018f;
        private const int Armour = 0, Metal = 1, Glow = 2;
        // strips of the picture: lower edge and height, metres
        private static readonly Vector2 Edge = new Vector2(0.7f, 0.08f), Dark = new Vector2(0.45f, 0.22f), Steel = new Vector2(0.25f, 0.18f);
        private static readonly Vector2 Glass = new Vector2(0.1f, 0.1f);

        public readonly LR2SteelShape near = new LR2SteelShape(3), far = new LR2SteelShape(3), rotor = new LR2SteelShape(3), slits = new LR2SteelShape(3);

        private enum Kind { Painted, Patch, Louvres, Missing, Dented }

        private readonly struct Plate
        {
            public readonly float lat0, lat1, lon0, lon1;
            public readonly Kind kind;
            public Plate(float lat0, float lat1, float lon0, float lon1, Kind kind) { this.lat0 = lat0; this.lat1 = lat1; this.lon0 = lon0; this.lon1 = lon1; this.kind = kind; }
        }

        private static List<Plate> Plates()
        {
            var all = new List<Plate>();
            void Row(float lat0, float lat1, int count, float first, Func<int, Kind> kind)
            {
                float gap = Mathf.Rad2Deg * 0.0035f / (R * Mathf.Cos((lat0 + lat1) * 0.5f * Mathf.Deg2Rad));
                for (int i = 0; i < count; i++)
                    all.Add(new Plate(lat0, lat1, first + i * 360f / count + gap, first + (i + 1) * 360f / count - gap, kind(i)));
            }
            Row(8f, 39f, 6, 30f, i => i == 1 ? Kind.Patch : i == 4 ? Kind.Dented : Kind.Painted);
            Row(40.8f, 66f, 4, 0f, i => Kind.Painted);
            Row(-35f, -8f, 6, 0f, i => i == 1 || i == 4 ? Kind.Louvres : Kind.Painted);
            Row(-64f, -36.8f, 5, 20f, i => i == 2 ? Kind.Missing : i == 0 ? Kind.Dented : Kind.Painted);
            return all;
        }

        private static Vector3 Dir(float lat, float lon)
        {
            float a = lat * Mathf.Deg2Rad, b = lon * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Sin(a), Mathf.Cos(b) * Mathf.Cos(a));
        }

        // where a direction lies in the picture (u runs to the viewer's right seen from outside)
        private static float U(float lon) => -lon / 360f * Atlas;
        private static float V(float lat) => Atlas * 0.5f + (lat + 90f) / 180f * Atlas * 0.5f;

        /// <summary>The plates sink behind the housing of the eye.</summary>
        private static float Sunk(Vector3 d, float r)
        {
            float t = Mathf.Clamp01((24f - Mathf.Acos(Mathf.Clamp(d.z, -1f, 1f)) * Mathf.Rad2Deg) / 5f);
            return r - t * (R - Core + 0.006f);
        }

        internal OrbDroneShape()
        {
            Ball(near, Metal, Core, -90f, 90f, 28, 16, Dark);
            Ball(near, Metal, R - 0.006f, 67.6f, 90f, 28, 4, Dark);
            Ball(near, Metal, R - 0.006f, -90f, -65.6f, 28, 4, Dark);
            var rnd = new System.Random(11);
            foreach (var p in Plates())
            {
                if (p.kind == Kind.Missing) { Wires(p); continue; }
                if (p.kind == Kind.Louvres)
                {
                    float step = (p.lat1 - p.lat0) / 4f;
                    for (int i = 0; i < 4; i++) Shell(new Plate(p.lat0 + i * step, p.lat0 + i * step + step * 0.62f, p.lon0, p.lon1, p.kind), R - (i & 1) * 0.001f, 2);
                }
                else Shell(p, p.kind == Kind.Patch ? R + 0.0035f : R, 5);
                // bolts in the corners, one of them gone here and there
                foreach (var (lat, lon) in Bolts(p))
                {
                    if (rnd.Next(11) == 0) continue;
                    Vector3 d = Dir(lat, lon);
                    Stud(near, d * (Sunk(d, R) + (p.kind == Kind.Patch ? 0.0035f : 0f) - 0.0012f), d, 0.0062f, 0.0042f);
                }
            }
            // the posts that stand across the light band
            for (int i = 0; i < 8; i++)
            {
                float lon = 22.5f + 45f * i;
                Vector3 d = Dir(0f, lon);
                Block(near, d * 0.228f, new Vector3(0.011f, 0.068f, 0.016f), Quaternion.LookRotation(d), 0.002f, Steel);
            }
            Eye(near, 28);
            foreach (float lon in new[] { -68f, 74f }) SideSensor(lon);
            Rotors();
            Guard(near, 48, 10, true);
            Pod();
            Antenna(Dir(56f, 148f), Vector3.up, 0.045f);
            Antenna(Dir(-52f, 196f), new Vector3(0f, -1f, -0.5f).normalized, 0.038f);
            for (int i = 0; i < 4; i++)
                Lathe(slits, Metal, Vector3.zero, Vector3.up, new[] { new Vector2(0.214f, -0.0105f), new Vector2(0.2265f, -0.0105f), new Vector2(0.2265f, 0.0105f), new Vector2(0.214f, 0.0105f) }, 9, Steel, false, i * 90f + 14f, 62f);
            FarBody();
        }

        public Mesh Mesh(LR2BigDetail.Owned by, LR2SteelShape s, string name, Vector3 origin)
        {
            var used = new List<int>();
            var m = s.ToMesh(name, origin, used);
            by.made.Add(m);
            return m;
        }

        private static IEnumerable<(float lat, float lon)> Bolts(Plate p)
        {
            float mid = (p.lat0 + p.lat1) * 0.5f * Mathf.Deg2Rad;
            float a = Mathf.Rad2Deg * 0.017f / R, b = Mathf.Rad2Deg * 0.017f / (R * Mathf.Cos(mid));
            yield return (p.lat0 + a, p.lon0 + b);
            yield return (p.lat0 + a, p.lon1 - b);
            yield return (p.lat1 - a, p.lon0 + b);
            yield return (p.lat1 - a, p.lon1 - b);
        }

        // ------------------------------------------------------------------------------------------------ pieces

        /// <summary>One armour plate: its face, a bright worn bevel all round and the sides down to the core.</summary>
        private void Shell(Plate p, float radius, int rows)
        {
            const int cols = 7;
            float mid = (p.lat0 + p.lat1) * 0.5f;
            float bl = Mathf.Rad2Deg * 0.0042f / R, bo = Mathf.Rad2Deg * 0.0042f / (R * Mathf.Cos(mid * Mathf.Deg2Rad));
            float Dent(float lat, float lon)
            {
                if (p.kind != Kind.Dented) return 0f;
                float x = (lon - Mathf.Lerp(p.lon0, p.lon1, 0.62f)) / 13f, y = (lat - Mathf.Lerp(p.lat0, p.lat1, 0.4f)) / 8f;
                return 0.012f * Mathf.Exp(-(x * x + y * y));
            }
            Vector3 At(float lat, float lon, float r) { var d = Dir(lat, lon); return d * (Sunk(d, r) - Dent(lat, lon)); }
            Vector3 East(float lon) { float b = lon * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(b), 0f, -Mathf.Sin(b)); }
            Vector3 Normal(float lat, float lon)
            {
                if (p.kind != Kind.Dented) return Dir(lat, lon);
                Vector3 n = Vector3.Cross(At(lat + 1f, lon, radius) - At(lat - 1f, lon, radius), At(lat, lon + 1f, radius) - At(lat, lon - 1f, radius)).normalized;
                return Vector3.Dot(n, Dir(lat, lon)) < 0f ? -n : n;
            }
            float a0 = p.lat0 + bl, a1 = p.lat1 - bl, o0 = p.lon0 + bo, o1 = p.lon1 - bo;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    float la = Mathf.Lerp(a0, a1, j / (float)rows), lb = Mathf.Lerp(a0, a1, (j + 1) / (float)rows);
                    float oa = Mathf.Lerp(o0, o1, i / (float)cols), ob = Mathf.Lerp(o0, o1, (i + 1) / (float)cols);
                    near.Patch(Armour, At(la, oa, radius), At(la, ob, radius), At(lb, ob, radius), At(lb, oa, radius),
                        Normal(la, oa), Normal(la, ob), Normal(lb, ob), Normal(lb, oa),
                        new Vector2(U(oa), V(la)), new Vector2(U(ob), V(la)), new Vector2(U(ob), V(lb)), new Vector2(U(oa), V(lb)), -East(oa), -East(ob));
                }
            // round the plate: (inner lat, lon), (outer lat, lon), and the way out of the plate
            void Rim(int count, Func<float, (float lat, float lon)> inner, Func<float, (float lat, float lon)> outer, bool alongLat, float sign)
            {
                for (int k = 0; k < count; k++)
                {
                    var i0 = inner(k / (float)count); var i1 = inner((k + 1) / (float)count);
                    var q0 = outer(k / (float)count); var q1 = outer((k + 1) / (float)count);
                    Vector3 Out((float lat, float lon) at) => sign * (alongLat ? Vector3.Cross(East(at.lon), -Dir(at.lat, at.lon)) : East(at.lon));
                    Vector3 n0 = (Dir(q0.lat, q0.lon) + Out(q0)).normalized, n1 = (Dir(q1.lat, q1.lon) + Out(q1)).normalized;
                    Vector3 a = At(i0.lat, i0.lon, radius), b = At(i1.lat, i1.lon, radius), c = At(q1.lat, q1.lon, radius - 0.0042f), d = At(q0.lat, q0.lon, radius - 0.0042f);
                    Vector3 t = (b - a).normalized;
                    float x = k * 0.021f, x1 = x + 0.021f;
                    near.Patch(Metal, a, b, c, d, n0, n1, n1, n0, new Vector2(x, Edge.x + 0.02f), new Vector2(x1, Edge.x + 0.02f), new Vector2(x1, Edge.x + 0.035f), new Vector2(x, Edge.x + 0.035f), t, t);
                    Vector3 e = At(q1.lat, q1.lon, radius - Thick), f = At(q0.lat, q0.lon, radius - Thick);
                    near.Patch(Metal, d, c, e, f, Out(q0), Out(q1), Out(q1), Out(q0), new Vector2(x, Dark.x + 0.02f), new Vector2(x1, Dark.x + 0.02f), new Vector2(x1, Dark.x + 0.035f), new Vector2(x, Dark.x + 0.035f), t, t);
                }
            }
            Rim(cols, s => (a0, Mathf.Lerp(o0, o1, s)), s => (p.lat0, Mathf.Lerp(p.lon0, p.lon1, s)), true, -1f);
            Rim(cols, s => (a1, Mathf.Lerp(o0, o1, s)), s => (p.lat1, Mathf.Lerp(p.lon0, p.lon1, s)), true, 1f);
            Rim(rows, s => (Mathf.Lerp(a0, a1, s), o0), s => (Mathf.Lerp(p.lat0, p.lat1, s), p.lon0), false, -1f);
            Rim(rows, s => (Mathf.Lerp(a0, a1, s), o1), s => (Mathf.Lerp(p.lat0, p.lat1, s), p.lon1), false, 1f);
        }

        /// <summary>Under the plate that was shot off: ribs and loose cables.</summary>
        private void Wires(Plate p)
        {
            for (int k = 1; k < 4; k++)
            {
                float lon = Mathf.Lerp(p.lon0, p.lon1, k / 4f);
                for (int i = 0; i < 4; i++)
                    near.Rod(Metal, Dir(Mathf.Lerp(p.lat0, p.lat1, i / 4f), lon) * (Core + 0.012f), Dir(Mathf.Lerp(p.lat0, p.lat1, (i + 1) / 4f), lon) * (Core + 0.012f), 0.004f, 5);
            }
            var r = new System.Random(5);
            for (int k = 0; k < 5; k++)
            {
                float la = Mathf.Lerp(p.lat0, p.lat1, (float)r.NextDouble()), lo = Mathf.Lerp(p.lon0, p.lon1, 0.1f * k);
                float lb = Mathf.Lerp(p.lat0, p.lat1, (float)r.NextDouble()), lp = Mathf.Lerp(p.lon0, p.lon1, 0.4f + 0.14f * k);
                Vector3 from = Dir(la, lo) * (Core + 0.004f);
                int from0 = near.Uv.Count;
                for (int i = 1; i <= 7; i++)
                {
                    float t = i / 7f;
                    Vector3 to = Dir(Mathf.Lerp(la, lb, t), Mathf.Lerp(lo, lp, t)) * (Core + 0.004f + 0.028f * Mathf.Sin(t * Mathf.PI));
                    near.Rod(Metal, from, to, 0.0034f, 4);
                    from = to;
                }
                Into(near, from0, k % 2 == 0 ? Edge : Dark);
            }
        }

        /// <summary>Lays the pieces made since <paramref name="first"/> into one strip of the picture.</summary>
        private static void Into(LR2SteelShape s, int first, Vector2 strip)
        {
            for (int i = first; i < s.Uv.Count; i++)
                s.Uv[i] = new Vector2(s.Uv[i].x, strip.x + 0.01f + Mathf.PingPong(s.Uv[i].y + 0.4f, strip.y - 0.02f));
        }

        private static void Stud(LR2SteelShape s, Vector3 at, Vector3 n, float r, float high)
        {
            int k = s.Uv.Count;
            s.Stud(Metal, at, n, r, high, 6);
            Into(s, k, Steel);
        }

        private static void Block(LR2SteelShape s, Vector3 c, Vector3 size, Quaternion q, float ease, Vector2 strip)
        {
            int k = s.Uv.Count;
            s.Eased(Metal, c, size, q, ease);
            Into(s, k, strip);
        }

        private static void Rod(LR2SteelShape s, Vector3 a, Vector3 b, float r, int sides = 6)
        {
            int k = s.Uv.Count;
            s.Rod(Metal, a, b, r, sides);
            Into(s, k, Steel);
        }

        /// <summary>A part of a ball, unrolled into a strip of the picture.</summary>
        private static void Ball(LR2SteelShape s, int part, float radius, float lat0, float lat1, int sides, int rows, Vector2 strip)
        {
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < sides; i++)
                {
                    float a = Mathf.Lerp(lat0, lat1, j / (float)rows), b = Mathf.Lerp(lat0, lat1, (j + 1) / (float)rows), c = i * 360f / sides, d = (i + 1) * 360f / sides;
                    float va = strip.x + 0.01f + (strip.y - 0.02f) * j / rows, vb = strip.x + 0.01f + (strip.y - 0.02f) * (j + 1) / rows;
                    float t = c * Mathf.Deg2Rad, t1 = d * Mathf.Deg2Rad;
                    s.Patch(part, Dir(a, c) * radius, Dir(a, d) * radius, Dir(b, d) * radius, Dir(b, c) * radius, Dir(a, c), Dir(a, d), Dir(b, d), Dir(b, c),
                        new Vector2(U(c), va), new Vector2(U(d), va), new Vector2(U(d), vb), new Vector2(U(c), vb),
                        -new Vector3(Mathf.Cos(t), 0f, -Mathf.Sin(t)), -new Vector3(Mathf.Cos(t1), 0f, -Mathf.Sin(t1)));
                }
        }

        /// <summary>A turned piece: <paramref name="profile"/> is (radius, way along the axis); its outer side lies to the right of its
        /// run. Round the axis it is lit round; along the profile only with <paramref name="soft"/>.</summary>
        private static void Lathe(LR2SteelShape s, int part, Vector3 o, Vector3 axis, Vector2[] profile, int sides, Vector2 strip, bool soft,
            float from = 0f, float sweep = 360f)
        {
            axis = axis.normalized;
            Vector3 u = Vector3.Cross(Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up, axis).normalized, v = Vector3.Cross(axis, u);
            Vector2 Side(int k) { Vector2 d = profile[k + 1] - profile[k]; return new Vector2(d.y, -d.x).normalized; }
            float along = 0f;
            for (int k = 0; k + 1 < profile.Length; k++)
            {
                Vector2 p = profile[k], q = profile[k + 1], n = Side(k), np = n, nq = n;
                if (soft)
                {
                    bool round = (profile[0] - profile[profile.Length - 1]).sqrMagnitude < 1e-8f;
                    if (k > 0 || round) np = (n + Side(k > 0 ? k - 1 : profile.Length - 2)).normalized;
                    if (k + 2 < profile.Length || round) nq = (n + Side(k + 2 < profile.Length ? k + 1 : 0)).normalized;
                }
                float long_ = (q - p).magnitude;
                float va = strip.x + 0.01f + Mathf.PingPong(along, strip.y - 0.02f), vb = strip.x + 0.01f + Mathf.PingPong(along + long_, strip.y - 0.02f);
                along += long_;
                for (int i = 0; i < sides; i++)
                {
                    float g = (from + sweep * i / sides) * Mathf.Deg2Rad, h = (from + sweep * (i + 1) / sides) * Mathf.Deg2Rad;
                    Vector3 a = u * Mathf.Cos(g) + v * Mathf.Sin(g), b = u * Mathf.Cos(h) + v * Mathf.Sin(h);
                    float x = g * Mathf.Max(p.x, q.x), x1 = h * Mathf.Max(p.x, q.x);
                    Vector3 ta = v * Mathf.Cos(g) - u * Mathf.Sin(g), tb = v * Mathf.Cos(h) - u * Mathf.Sin(h);
                    s.Patch(part, o + axis * p.y + a * p.x, o + axis * p.y + b * p.x, o + axis * q.y + b * q.x, o + axis * q.y + a * q.x,
                        a * np.x + axis * np.y, b * np.x + axis * np.y, b * nq.x + axis * nq.y, a * nq.x + axis * nq.y,
                        new Vector2(x, va), new Vector2(x1, va), new Vector2(x1, vb), new Vector2(x, vb), ta, tb);
                }
            }
        }

        private static Vector2[] Circle(float ring, float tube, float height, int n)
        {
            var p = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = (i % n) * Mathf.PI * 2f / n;
                p[i] = new Vector2(ring + tube * Mathf.Cos(t), height + tube * Mathf.Sin(t));
            }
            return p;
        }

        /// <summary>The sensor eye: a turned housing with a brow, a domed glass and a small lit iris in it.</summary>
        private static void Eye(LR2SteelShape s, int sides)
        {
            Vector3 z = Vector3.forward;
            Lathe(s, Metal, Vector3.zero, z, new[] { new Vector2(0.097f, 0.19f), new Vector2(0.097f, 0.238f), new Vector2(0.089f, 0.242f), new Vector2(0.089f, 0.262f) }, sides, Steel, false);
            // its front ring, worn bright, and the dark throat down to the glass
            Lathe(s, Metal, Vector3.zero, z, new[] { new Vector2(0.089f, 0.262f), new Vector2(0.082f, 0.274f), new Vector2(0.07f, 0.274f) }, sides, Edge, false);
            Lathe(s, Metal, Vector3.zero, z, new[] { new Vector2(0.07f, 0.274f), new Vector2(0.064f, 0.265f), new Vector2(0.061f, 0.242f) }, sides, Dark, false);
            // two leads from the eye into the body
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 a = new Vector3(side * 0.07f, -0.062f, 0.245f), b = new Vector3(side * 0.112f, -0.098f, 0.236f), c = Dir(-31f, side * 33f) * (R - 0.006f);
                Rod(s, a, b, 0.0055f, 5);
                Rod(s, b, c, 0.0055f, 5);
                Block(s, c, Vector3.one * 0.017f, Quaternion.LookRotation(c), 0.004f, Edge);
            }
            int k = s.Uv.Count;
            Lathe(s, Metal, Vector3.zero, z, new[] { new Vector2(0.061f, 0.243f), new Vector2(0.049f, 0.254f), new Vector2(0.034f, 0.261f), new Vector2(0.018f, 0.265f), new Vector2(0.0005f, 0.2665f) }, sides, Steel, true);
            for (int i = k; i < s.Uv.Count; i++) s.Uv[i] = Glass + new Vector2(s.V[i].x, s.V[i].y);
            Lathe(s, Glow, Vector3.zero, z, new[] { new Vector2(0.023f, 0.2652f), new Vector2(0.0165f, 0.2668f) }, sides, Steel, false);
            Lathe(s, Glow, Vector3.zero, z, new[] { new Vector2(0.0055f, 0.2674f), new Vector2(0.0005f, 0.2678f) }, 10, Steel, false);
            // the brow over it (the axis' own directions: 0 to the right, 90 up)
            Lathe(s, Metal, Vector3.zero, z, new[] { new Vector2(0.089f, 0.25f), new Vector2(0.102f, 0.252f), new Vector2(0.102f, 0.278f), new Vector2(0.095f, 0.281f), new Vector2(0.09f, 0.268f) },
                sides * 2 / 3, Steel, false, -14f, 208f);
            for (int i = 0; i < 6; i++)
            {
                float a = (30f + 60f * i) * Mathf.Deg2Rad;
                Stud(s, new Vector3(Mathf.Cos(a) * 0.0762f, Mathf.Sin(a) * 0.0762f, 0.273f), z, 0.0048f, 0.0035f);
            }
        }

        private void SideSensor(float lon)
        {
            Vector3 d = Dir(21f, lon);
            Lathe(near, Metal, Vector3.zero, d, new[] { new Vector2(0.03f, 0.23f), new Vector2(0.03f, 0.256f), new Vector2(0.024f, 0.265f), new Vector2(0.017f, 0.265f), new Vector2(0.015f, 0.257f) }, 14, Steel, false);
            Lathe(near, Metal, Vector3.zero, d, new[] { new Vector2(0.015f, 0.257f), new Vector2(0.009f, 0.262f), new Vector2(0.0005f, 0.264f) }, 14, Dark, true);
        }

        /// <summary>The rotor's shroud on top with its struts; the blades are their own mesh, which turns.</summary>
        private void Rotors()
        {
            Lathe(near, Metal, Vector3.zero, Vector3.up, Circle(0.116f, 0.0165f, 0.265f - Sink, 10), 36, Steel, true);
            for (int i = 0; i < 3; i++)
            {
                float lon = 60f + 120f * i;
                Vector3 flat = Dir(0f, lon);
                Rod(near, flat * 0.012f + Vector3.up * (0.254f - Sink), flat * 0.104f + Vector3.up * (0.256f - Sink), 0.0048f);
                Rod(near, Dir(64f, lon) * 0.238f, flat * 0.123f + Vector3.up * (0.258f - Sink), 0.0062f);
                Stud(near, flat * 0.116f + Vector3.up * (0.28f - Sink), Vector3.up, 0.0065f, 0.004f);
            }
            Lathe(near, Metal, Vector3.zero, Vector3.up, new[] { new Vector2(0.026f, 0.236f - Sink), new Vector2(0.024f, 0.262f - Sink), new Vector2(0.0005f, 0.264f - Sink) }, 12, Dark, false);
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0f, 90f * i, 0f);
                Block(rotor, q * new Vector3(0.056f, 0.27f - Sink, 0f), new Vector3(0.078f, 0.0035f, 0.027f), q * Quaternion.Euler(20f, 0f, 0f), 0.0014f, Steel);
            }
            Lathe(rotor, Metal, Vector3.zero, Vector3.up, new[] { new Vector2(0.019f, 0.264f - Sink), new Vector2(0.017f, 0.28f - Sink), new Vector2(0.009f, 0.288f - Sink), new Vector2(0.0005f, 0.29f - Sink) }, 12, Edge, true);
        }

        /// <summary>The guard ring below the middle, broken at one place, on four struts.</summary>
        private static void Guard(LR2SteelShape s, int sides, int tube, bool struts)
        {
            const float ring = 0.265f, y = -0.085f;
            Lathe(s, Metal, Vector3.zero, Vector3.up, Circle(ring, 0.0105f, y, tube), sides, Steel, true, 0f, struts ? 342f : 360f);
            if (!struts) return;
            // the ends of the break, one bent down
            Vector3 u = Vector3.Cross(Vector3.forward, Vector3.up).normalized, v = Vector3.Cross(Vector3.up, u);
            for (int e = 0; e < 2; e++)
            {
                float g = (e == 0 ? 0f : 342f) * Mathf.Deg2Rad;
                Vector3 a = (u * Mathf.Cos(g) + v * Mathf.Sin(g)) * ring + Vector3.up * y, t = (v * Mathf.Cos(g) - u * Mathf.Sin(g)) * (e == 0 ? -1f : 1f);
                Rod(s, a, a + t * 0.024f + Vector3.down * (e == 0 ? 0.022f : -0.004f), 0.0075f, 5);
            }
            for (int i = 0; i < 4; i++)
            {
                float lon = 45f + 90f * i;
                Vector3 flat = Dir(0f, lon), from = Dir(-19f, lon) * (R - 0.004f), to = flat * ring + Vector3.up * y;
                Rod(s, from, to, 0.0068f);
                Block(s, to, new Vector3(0.03f, 0.03f, 0.027f), Quaternion.LookRotation(flat), 0.005f, Steel);
                Stud(s, to + flat * 0.0135f, flat, 0.0068f, 0.0045f);
                Block(s, from, new Vector3(0.034f, 0.026f, 0.014f), Quaternion.LookRotation(Dir(-19f, lon)), 0.004f, Steel);
            }
        }

        /// <summary>The charge and sensor pod underneath.</summary>
        private void Pod()
        {
            Lathe(near, Metal, Vector3.zero, Vector3.down, new[] { new Vector2(0.066f, 0.228f), new Vector2(0.066f, 0.248f), new Vector2(0.055f, 0.252f), new Vector2(0.055f, 0.27f),
                new Vector2(0.044f, 0.282f), new Vector2(0.027f, 0.282f), new Vector2(0.023f, 0.272f) }, 22, Steel, false);
            Lathe(near, Metal, Vector3.zero, Vector3.down, new[] { new Vector2(0.023f, 0.272f), new Vector2(0.014f, 0.28f), new Vector2(0.0005f, 0.283f) }, 14, Dark, true);
            for (int i = 0; i < 4; i++)
            {
                Vector3 flat = Dir(0f, 45f + 90f * i);
                Block(near, flat * 0.06f + Vector3.down * 0.261f, new Vector3(0.012f, 0.03f, 0.014f), Quaternion.LookRotation(flat), 0.002f, Edge);
            }
        }

        private void Antenna(Vector3 at, Vector3 way, float length)
        {
            Vector3 foot = at * (R - 0.004f), tip = foot + way * length;
            Lathe(near, Metal, foot, at, new[] { new Vector2(0.012f, 0f), new Vector2(0.009f, 0.016f), new Vector2(0.0005f, 0.018f) }, 8, Dark, false);
            Rod(near, foot, tip, 0.0032f, 5);
            Block(near, tip, Vector3.one * 0.01f, Quaternion.identity, 0.003f, Edge);
        }

        private void FarBody()
        {
            foreach (var (lat0, lat1, rows) in new[] { (7f, 90f, 4), (-90f, -7f, 4) })
                for (int j = 0; j < rows; j++)
                    for (int i = 0; i < 16; i++)
                    {
                        float a = Mathf.Lerp(lat0, lat1, j / (float)rows), b = Mathf.Lerp(lat0, lat1, (j + 1) / (float)rows), c = i * 22.5f, d = c + 22.5f;
                        Vector3 At(float lat, float lon) { var p = Dir(lat, lon); return p * Sunk(p, R); }
                        float t = c * Mathf.Deg2Rad, t1 = d * Mathf.Deg2Rad;
                        far.Patch(Armour, At(a, c), At(a, d), At(b, d), At(b, c), Dir(a, c), Dir(a, d), Dir(b, d), Dir(b, c),
                            new Vector2(U(c), V(a)), new Vector2(U(d), V(a)), new Vector2(U(d), V(b)), new Vector2(U(c), V(b)),
                            -new Vector3(Mathf.Cos(t), 0f, -Mathf.Sin(t)), -new Vector3(Mathf.Cos(t1), 0f, -Mathf.Sin(t1)));
                    }
            Ball(far, Metal, Core, -14f, 14f, 16, 1, Dark);
            Lathe(far, Metal, Vector3.zero, Vector3.forward, new[] { new Vector2(0.097f, 0.2f), new Vector2(0.09f, 0.274f), new Vector2(0.06f, 0.27f), new Vector2(0.0005f, 0.27f) }, 10, Dark, false);
            Lathe(far, Glow, Vector3.zero, Vector3.forward, new[] { new Vector2(0.022f, 0.272f), new Vector2(0.0005f, 0.273f) }, 8, Steel, false);
            Guard(far, 20, 4, false);
            Lathe(far, Metal, Vector3.zero, Vector3.up, Circle(0.116f, 0.0165f, 0.265f - Sink, 4), 14, Steel, true);
        }

        // ------------------------------------------------------------------------------------------------ paint

        internal static void Paint(Sheet s, LR2BigDetail.Photo rust)
        {
            var paint = new Color(0.31f, 0.34f, 0.25f);      // faded olive drab
            LR2BigDetail.Coat(s, rust, paint, 0.03f, 37);
            var rnd = new System.Random(41);
            float N() => (float)rnd.NextDouble();
            var bare = new Color(0.56f, 0.53f, 0.49f);

            void Chip(int i, float a, Color c)
            {
                if (a <= 0f) return;
                s.Blend(i, c, a);
                s.metal[i] = Mathf.Lerp(s.metal[i], 0.9f, a);
                s.smooth[i] = Mathf.Lerp(s.smooth[i], 0.52f, a);
                s.high[i] -= 0.0007f * a;
            }
            // every pixel of a box of the picture: index, metres from its left and lower edge
            void Area(float u0, float u1, float v0, float v1, Action<int, float, float> at)
            {
                for (int y = Mathf.FloorToInt(v0 / s.Py); y < Mathf.CeilToInt(v1 / s.Py); y++)
                    for (int x = Mathf.FloorToInt(u0 / s.Px); x < Mathf.CeilToInt(u1 / s.Px); x++)
                        at((y % s.h + s.h) % s.h * s.w + (x % s.w + s.w) % s.w, (x + 0.5f) * s.Px, (y + 0.5f) * s.Py);
            }
            float Grit(float u, float v, int cells, int seed) => LR2BigDetail.Fbm(u / Atlas, v / Atlas, cells, cells, seed);

            // chips: the paint gone down to the metal in small ragged flakes, rust round some of them (the noise is bent, so that
            // no flake has a straight side)
            Area(0f, Atlas, Atlas * 0.5f - 0.01f, Atlas, (i, u, v) =>
            {
                float wu = u + (Grit(u, v, 60, 31) - 0.5f) * 0.045f, wv = v + (Grit(u, v, 60, 32) - 0.5f) * 0.045f;
                float f = Grit(wu, wv, 26, 33) * 0.75f + Grit(wv, wu, 100, 34) * 0.35f;
                float a = Mathf.Clamp01((f - 0.65f) * 30f), halo = Mathf.Clamp01((f - 0.615f) * 22f) * (1f - a);
                s.Blend(i, new Color(0.3f, 0.14f, 0.055f), halo * Grit(u, v, 14, 35));
                Chip(i, a, Color.Lerp(bare * 0.55f, bare, Grit(u, v, 170, 36)));
            });

            var plates = Plates();
            foreach (var p in plates)
            {
                float u0 = U(p.lon1), u1 = U(p.lon0), v0 = V(p.lat0), v1 = V(p.lat1);
                float tone = 0.82f + 0.34f * N();
                bool patch = p.kind == Kind.Patch;
                Area(u0, u1, v0, v1, (i, u, v) =>
                {
                    // a plate of its own shade; the one fitted later is sand coloured
                    var c = s.colour[i];
                    if (patch) s.Blend(i, new Color(0.46f, 0.38f, 0.24f) * (0.75f + 0.5f * Grit(u, v, 30, 3)), Grit(u, v, 60, 4) > 0.36f ? 0.92f : 0.25f);
                    else s.colour[i] = new Color32((byte)Mathf.Min(255f, c.r * tone), (byte)Mathf.Min(255f, c.g * tone), (byte)Mathf.Min(255f, c.b * tone), 255);
                    // paint rubbed off along the edges, in bites
                    float d = Mathf.Min(Mathf.Min(u - u0, u1 - u), Mathf.Min(v - v0, v1 - v));
                    float bite = Grit(u, v, 90, 7) * 0.7f + Grit(u, v, 24, 8) * 0.55f;
                    float a = Mathf.Clamp01((bite * 0.031f - 0.012f - d) / 0.0025f);
                    Chip(i, a, bare * (0.8f + 0.45f * Grit(u, v, 200, 9)));
                    // dirt along the seams
                    s.Blend(i, new Color(0.07f, 0.055f, 0.04f), (1f - a) * Mathf.Clamp01((0.024f - d) / 0.02f) * Grit(u, v, 40, 10) * 1.1f);
                });
                // the bolts sit in counterbores
                foreach (var (lat, lon) in Bolts(p))
                    s.Around(U(lon), V(lat), 0.017f, 0.017f, (i, x, y) =>
                    {
                        float d = Mathf.Sqrt(x * x + y * y);
                        if (d < 0.0105f) { s.Blend(i, new Color(0.05f, 0.04f, 0.035f), 0.85f); s.high[i] -= 0.003f; s.ao[i] = 0.5f; }
                        else if (d < 0.0145f) { Chip(i, 0.75f, bare); s.high[i] += 0.0008f; }
                    });
                for (int k = 0; k < 3; k++)
                    s.Run(Mathf.Lerp(u0, u1, 0.1f + 0.8f * N()), v1 - (v1 - v0) * 0.12f * N(), 0.002f + 0.006f * N(), 0.03f + 0.1f * N(),
                        N() < 0.5f ? new Color(0.3f, 0.14f, 0.05f) : new Color(0.06f, 0.05f, 0.04f), 0.6f, rnd.Next(999));
            }

            // hazard bars on one plate, the unit number on two
            Plate hazard = plates[2], marked = plates[0], other = plates[14];
            float hu = (U(hazard.lon0) + U(hazard.lon1)) * 0.5f, hv = V(hazard.lat0) + 0.035f;
            s.Around(hu, hv, 0.085f, 0.022f, (i, x, y) =>
            {
                if (Mathf.Abs(x) > 0.085f || Mathf.Abs(y) > 0.02f || Grit(hu + x, hv + y, 70, 12) < 0.4f) return;
                s.Blend(i, Mathf.Repeat(x + y, 0.034f) < 0.017f ? new Color(0.78f, 0.55f, 0.08f) : new Color(0.04f, 0.035f, 0.03f), 0.88f);
            });
            LR2BigDetail.Stencil(s, "07", (U(marked.lon0) + U(marked.lon1)) * 0.5f, (V(marked.lat0) + V(marked.lat1)) * 0.5f, 0.066f, -0.05f, new Color(0.72f, 0.7f, 0.62f), 13);
            LR2BigDetail.Stencil(s, "4186", (U(other.lon0) + U(other.lon1)) * 0.5f, V(other.lat0) + 0.05f, 0.028f, 0.03f, new Color(0.62f, 0.6f, 0.54f), 14);

            // scratches to the bare metal
            for (int k = 0; k < 330; k++)
            {
                float u = N() * Atlas, v = Atlas * (0.5f + 0.5f * N()), a = N() * 6.28f, len = 0.008f + 0.075f * N() * N();
                var line = Color.Lerp(bare, new Color(0.8f, 0.78f, 0.72f), N());
                float strength = 0.45f + 0.5f * N();
                for (float t = 0f; t < len; t += s.Px)
                    Chip(Mathf.FloorToInt((v + Mathf.Sin(a) * t) / s.Py) % s.h * s.w + (Mathf.FloorToInt((u + Mathf.Cos(a) * t) / s.Px) % s.w + s.w) % s.w, v + Mathf.Sin(a) * t < Atlas && v + Mathf.Sin(a) * t >= 0f ? strength * (1f - t / len) : 0f, line);
            }
            LR2BigDetail.Scorch(s, U(140f), V(-42f), 0.14f, 0.36f, 15);
            LR2BigDetail.Scorch(s, U(-118f), V(2f), 0.09f, 0.2f, 16);
            s.BulletHole(U(-28f), V(27f), 0.009f, rust, 17);
            s.BulletHole(U(52f), V(52f), 0.0075f, rust, 18);
            s.BulletHole(U(205f), V(20f), 0.01f, rust, 19);
            // thrown-up dirt on the underside, dust on top
            Area(0f, Atlas, Atlas * 0.5f, Atlas, (i, u, v) =>
            {
                float lat = (v - Atlas * 0.5f) / (Atlas * 0.5f) * 180f - 90f, g = Grit(u, v, 22, 20), fine = Grit(u, v, 130, 21);
                s.Blend(i, new Color(0.2f, 0.145f, 0.085f), Mathf.Clamp01((-lat - 8f) / 55f) * Mathf.Clamp01((g * 0.7f + fine * 0.5f - 0.42f) * 3.5f) * 0.75f);
                s.Blend(i, new Color(0.38f, 0.32f, 0.23f), Mathf.Clamp01((lat - 30f) / 45f) * Mathf.Clamp01((g - 0.42f) * 3f) * 0.45f);
            });

            // the strips
            void Strip(Vector2 strip, Color c, float metal, float smooth, float chips, int seed) =>
                Area(0f, Atlas, strip.x - 0.01f, strip.x + strip.y + 0.01f, (i, u, v) =>
                {
                    float wu = u + (Grit(u, v, 70, seed + 3) - 0.5f) * 0.03f;
                    float g = Grit(wu, v, 48, seed), fine = Grit(v, wu, 190, seed + 1);
                    s.colour[i] = (Color32)(c * (0.6f + 0.6f * g + 0.35f * fine));
                    s.metal[i] = metal; s.smooth[i] = smooth * (0.65f + 0.7f * g); s.high[i] = (fine - 0.5f) * 0.0009f; s.ao[i] = 1f;
                    Chip(i, Mathf.Clamp01((Grit(v, wu, 34, seed + 2) * 0.6f + fine * 0.5f - (1f - chips)) * 14f), bare * 0.85f);
                });
            Strip(Edge, new Color(0.34f, 0.31f, 0.27f), 0.85f, 0.5f, 0.45f, 50);
            Strip(Dark, new Color(0.072f, 0.062f, 0.052f), 0.45f, 0.36f, 0.3f, 60);
            Strip(Steel, new Color(0.24f, 0.235f, 0.21f), 0.6f, 0.42f, 0.22f, 70);

            // the glass of the eye: black, a ring or two of its coating deep inside
            s.Around(Glass.x, Glass.y, 0.075f, 0.075f, (i, x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                var c = new Color(0.012f, 0.014f, 0.018f);
                if (d > 0.043f && d < 0.048f) c = new Color(0.12f, 0.05f, 0.02f);
                if (d > 0.028f && d < 0.031f) c = new Color(0.02f, 0.07f, 0.1f);
                if (d < 0.015f) c = new Color(0.16f, 0.03f, 0.008f);
                s.colour[i] = (Color32)c;
                s.metal[i] = 0.1f; s.smooth[i] = 0.93f; s.high[i] = 0f; s.ao[i] = 1f;
            });
        }
    }
}
