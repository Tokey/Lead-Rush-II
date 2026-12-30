using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// The vehicles of the street: cab, sedan, off-road car, van, box truck, city bus; shot up, crashed or burnt out. One skin of sheet metal over cross
    /// sections, with wheel arches, panes that are whole, crazed or out, gaps between the panels, lamps, bumpers, mirrors, wheels, seats.
    /// Space of a vehicle: x to the nose, y up from the ground, z to its left and right. No brand, no real company.
    /// </summary>
    internal static class DressCars
    {
        public enum Kind { Cab, Sedan, Suv, Van }

        internal sealed class Shape
        {
            public float Half, HalfW, Front, Rear, R, Sill, Belt;
            public Vector2[] Top;
            /// <summary>Foot of the rear pane, rear and front end of the roof, foot of the windscreen, end of the bonnet, front end of the boot.</summary>
            public float Tail, RoofBack, RoofFront, Cowl, Hood;
            public float[] Posts;
            public float Closed = -99f;
            public float Tumble = 0.76f;
        }

        private static Shape ShapeOf(Kind k)
        {
            switch (k)
            {
                case Kind.Suv:
                    return new Shape { Half = 2.38f, HalfW = 0.94f, Front = 1.46f, Rear = -1.42f, R = 0.37f, Sill = 0.36f, Belt = 1.08f, Tumble = 0.81f,
                        Top = new[] { new Vector2(-2.38f, 0.98f), new Vector2(-2.33f, 1.12f), new Vector2(-2.12f, 1.60f), new Vector2(-1.9f, 1.70f), new Vector2(-0.8f, 1.76f), new Vector2(0.30f, 1.73f), new Vector2(0.52f, 1.68f), new Vector2(1.18f, 1.14f), new Vector2(1.9f, 1.06f), new Vector2(2.25f, 0.97f), new Vector2(2.38f, 0.80f) },
                        Tail = -2.33f, RoofBack = -2.05f, RoofFront = 0.44f, Cowl = 1.18f, Hood = 2.26f, Posts = new[] { -0.10f, -1.04f, -1.72f } };
                case Kind.Van:
                    return new Shape { Half = 2.28f, HalfW = 0.98f, Front = 1.46f, Rear = -1.40f, R = 0.34f, Sill = 0.32f, Belt = 1.20f, Tumble = 0.90f,
                        Top = new[] { new Vector2(-2.28f, 1.98f), new Vector2(-2.26f, 2.10f), new Vector2(-2.16f, 2.24f), new Vector2(-0.6f, 2.28f), new Vector2(0.72f, 2.23f), new Vector2(0.95f, 2.12f), new Vector2(1.62f, 1.28f), new Vector2(2.02f, 1.13f), new Vector2(2.2f, 0.98f), new Vector2(2.28f, 0.80f) },
                        Tail = -2.26f, RoofBack = -2.16f, RoofFront = 0.86f, Cowl = 1.62f, Hood = 2.16f, Posts = new[] { 0.52f }, Closed = 0.52f };
                case Kind.Sedan:
                    return new Shape { Half = 2.36f, HalfW = 0.92f, Front = 1.44f, Rear = -1.36f, R = 0.325f, Sill = 0.24f, Belt = 0.94f,
                        Top = new[] { new Vector2(-2.36f, 0.86f), new Vector2(-2.30f, 0.99f), new Vector2(-2.05f, 1.03f), new Vector2(-1.72f, 1.05f), new Vector2(-1.02f, 1.38f), new Vector2(-0.72f, 1.44f), new Vector2(-0.2f, 1.46f), new Vector2(0.16f, 1.44f), new Vector2(0.38f, 1.38f), new Vector2(1.10f, 0.99f), new Vector2(1.7f, 0.93f), new Vector2(2.18f, 0.83f), new Vector2(2.36f, 0.66f) },
                        Tail = -1.72f, RoofBack = -0.98f, RoofFront = 0.32f, Cowl = 1.10f, Hood = 2.20f, Posts = new[] { -0.22f, -1.06f } };
                default:        // the cab: long, square shoulders, a boot like a table
                    return new Shape { Half = 2.39f, HalfW = 0.945f, Front = 1.46f, Rear = -1.42f, R = 0.335f, Sill = 0.25f, Belt = 0.95f,
                        Top = new[] { new Vector2(-2.39f, 0.88f), new Vector2(-2.34f, 1.00f), new Vector2(-2.1f, 1.03f), new Vector2(-1.55f, 1.05f), new Vector2(-1.02f, 1.36f), new Vector2(-0.78f, 1.43f), new Vector2(-0.3f, 1.46f), new Vector2(0.18f, 1.44f), new Vector2(0.42f, 1.37f), new Vector2(1.02f, 1.01f), new Vector2(1.6f, 0.97f), new Vector2(2.2f, 0.88f), new Vector2(2.39f, 0.72f) },
                        Tail = -1.55f, RoofBack = -0.99f, RoofFront = 0.36f, Cowl = 1.02f, Hood = 2.24f, Posts = new[] { -0.26f, -1.08f } };
            }
        }

        /// <summary>What happened to one car.</summary>
        internal sealed class State
        {
            public int Seed;
            public bool Burnt;
            /// <summary>Metres the nose or the tail is pressed in; how far the roof hangs through; how low it sits.</summary>
            public float Nose, TailIn, Sag, Low;
            /// <summary>Panes: chance that one is out, chance that a standing one is crazed.</summary>
            public float Out = 0.4f, Crazed = 0.5f;
            public bool HoodUp, HoodGone;
            public int Holes = 20;
            public DressMat Paint = DressMat.Cab;
            public bool TaxiSign;
            public int[] Flat = { 0, 0, 0, 0 };
            public float Steer;
        }

        private static float LineAt(Vector2[] l, float x)
        {
            if (x <= l[0].x) return l[0].y;
            for (int i = 1; i < l.Length; i++)
                if (x <= l[i].x) return Mathf.Lerp(l[i - 1].y, l[i].y, (x - l[i - 1].x) / (l[i].x - l[i - 1].x));
            return l[l.Length - 1].y;
        }

        internal static float Noise(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float H(int i, int j, int k)
            {
                unchecked
                {
                    uint h = (uint)(x + i) * 374761393u + (uint)(y + j) * 668265263u + (uint)(z + k) * 2246822519u + (uint)seed * 3266489917u;
                    h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                    return (h & 0xffff) / 32767.5f - 1f;
                }
            }
            float a = Mathf.Lerp(Mathf.Lerp(H(0, 0, 0), H(1, 0, 0), fx), Mathf.Lerp(H(0, 1, 0), H(1, 1, 0), fx), fy);
            float b = Mathf.Lerp(Mathf.Lerp(H(0, 0, 1), H(1, 0, 1), fx), Mathf.Lerp(H(0, 1, 1), H(1, 1, 1), fx), fy);
            return Mathf.Lerp(a, b, fz);
        }

        // ------------------------------------------------------------------------------------------------ the skin

        /// <summary>A closed skin over stations along x. The section gives (y, z) of one side from the middle of the floor to the middle of the roof.</summary>
        internal sealed class Skin
        {
            public readonly List<float> X = new List<float>();
            public Func<float, Vector2[]> Section;
            public Func<Vector3, Vector3> Bend = p => p;
            /// <summary>Material of the cell: side (+1, -1; 0 the ends), middle of it along x, number of its lower point. Null: a hole.</summary>
            public Func<int, float, int, DressMat?> Cell;
            public bool Lined = true;
            public DressMat Lining = DressMat.Rubber;

            public void At(params float[] xs) { foreach (float x in xs) if (!X.Exists(o => Mathf.Abs(o - x) < 0.008f)) X.Add(x); }
            public void Fill(float a, float b, float step)
            {
                X.Sort();
                var all = new List<float>(X);
                for (int i = 0; i + 1 < all.Count; i++)
                {
                    float d = all[i + 1] - all[i];
                    int n = Mathf.CeilToInt(d / step - 0.05f);
                    for (int k = 1; k < n; k++) X.Add(all[i] + d * k / n);
                }
                X.Sort();
            }
            public Vector3 On(float x, int j, float side) { var q = Section(x)[j]; return Bend(new Vector3(x, q.x, q.y * side)); }
            /// <summary>Between two points of the section.</summary>
            public Vector3 On(float x, float j, float side)
            {
                var s = Section(x); int i = Mathf.Clamp((int)j, 0, s.Length - 2); var q = Vector2.Lerp(s[i], s[i + 1], j - i);
                return Bend(new Vector3(x, q.x, q.y * side));
            }

            public void Draw(DressKit k)
            {
                X.Sort();
                int nx = X.Count, ny = Section(X[0]).Length;
                for (int side = -1; side <= 1; side += 2)
                {
                    var p = new Vector3[nx, ny];
                    var f = new Vector3[nx - 1, ny - 1];
                    var m = new DressMat?[nx - 1, ny - 1];
                    for (int i = 0; i < nx; i++) { var s = Section(X[i]); for (int j = 0; j < ny; j++) p[i, j] = Bend(new Vector3(X[i], s[j].x, s[j].y * side)); }
                    for (int i = 0; i + 1 < nx; i++)
                        for (int j = 0; j + 1 < ny; j++)
                        {
                            f[i, j] = (Vector3.Cross(p[i + 1, j + 1] - p[i, j], p[i, j + 1] - p[i + 1, j]) * side).normalized;
                            m[i, j] = Cell(side, (X[i] + X[i + 1]) * 0.5f, j);
                        }
                    Vector3 N(int i, int j, Vector3 face, float sharp)
                    {
                        Vector3 sum = Vector3.zero;
                        for (int a = i - 1; a <= i; a++) for (int b = j - 1; b <= j; b++)
                            if (a >= 0 && b >= 0 && a < nx - 1 && b < ny - 1 && Vector3.Dot(f[a, b], face) > sharp) sum += f[a, b];
                        return sum.sqrMagnitude > 1e-8f ? sum.normalized : face;
                    }
                    for (int i = 0; i + 1 < nx; i++)
                        for (int j = 0; j + 1 < ny; j++)
                        {
                            Vector3 a = p[i, j], b = p[i + 1, j], c = p[i + 1, j + 1], d = p[i, j + 1], o = f[i, j];
                            if (o == Vector3.zero) continue;
                            if (!(m[i, j] is DressMat mat)) continue;
                            Vector3 na = N(i, j, o, 0.8f), nb = N(i + 1, j, o, 0.8f), nc = N(i + 1, j + 1, o, 0.8f), nd = N(i, j + 1, o, 0.8f);
                            // a pane sits a little deeper than the metal round it
                            float back = mat == DressMat.Pane ? 0.012f : 0f;
                            k.Mat(mat);
                            k.Quad(a - na * back, b - nb * back, c - nc * back, d - nd * back, na, nb, nc, nd);
                            if (Lined && mat != DressMat.Pane)
                            {
                                k.Mat(Lining);
                                const float T = 0.028f;
                                k.Quad(a - na * T, b - nb * T, c - nc * T, d - nd * T, -na, -nb, -nc, -nd);
                            }
                            // the thickness of the sheet where the neighbour is open or glass
                            bool Open(int u, int v) => u >= 0 && v >= 0 && u < nx - 1 && v < ny - 1 && (m[u, v] == null || m[u, v] == DressMat.Pane) && mat != DressMat.Pane;
                            k.Mat(mat == DressMat.Pane ? DressMat.Rubber : mat);
                            const float E = 0.03f;
                            if (Open(i - 1, j)) k.Quad(a, d, d - nd * E, a - na * E, a - b);
                            if (Open(i + 1, j)) k.Quad(b, c, c - nc * E, b - nb * E, b - a);
                            if (Open(i, j - 1)) k.Quad(a, b, b - nb * E, a - na * E, a - d);
                            if (Open(i, j + 1)) k.Quad(d, c, c - nc * E, d - nd * E, d - a);
                        }
                }
                for (int e = 0; e < 2; e++)
                {
                    float x = X[e == 0 ? 0 : nx - 1]; var s = Section(x); Vector3 o = e == 0 ? Vector3.left : Vector3.right;
                    for (int j = 0; j + 1 < ny; j++)
                    {
                        if (!(Cell(0, x, j) is DressMat mat)) continue;
                        k.Mat(mat);
                        k.Quad(Bend(new Vector3(x, s[j].x, s[j].y)), Bend(new Vector3(x, s[j + 1].x, s[j + 1].y)), Bend(new Vector3(x, s[j + 1].x, -s[j + 1].y)), Bend(new Vector3(x, s[j].x, -s[j].y)), o);
                    }
                }
            }

            /// <summary>A gap between panels: a dark line that lies on the skin, along the section at x.</summary>
            public void Across(DressKit k, float x, float j0, float j1, float side, float wide = 0.009f)
            {
                k.Mat(DressMat.Rubber);
                Vector3 pa = default, pb = default; bool had = false;
                int n = Mathf.Max(2, Mathf.CeilToInt((j1 - j0) * 2f));
                for (int i = 0; i <= n; i++)
                {
                    float j = Mathf.Lerp(j0, j1, i / (float)n);
                    Vector3 c = On(x, j, side), up = (On(x, Mathf.Min(j + 0.1f, j1), side) - On(x, Mathf.Max(j - 0.1f, j0), side)).normalized, fore = (On(x + 0.03f, j, side) - On(x - 0.03f, j, side)).normalized;
                    Vector3 o = Vector3.Cross(fore, up) * side; if (Vector3.Dot(o, c - Bend(new Vector3(x, 0.75f, 0f))) < 0f) o = -o;
                    Vector3 a = c - fore * wide * 0.5f + o * 0.0035f, b = c + fore * wide * 0.5f + o * 0.0035f;
                    if (had) k.Quad(pa, pb, b, a, o);
                    pa = a; pb = b; had = true;
                }
            }
            public void Along(DressKit k, float x0, float x1, float j, float side, float wide = 0.009f, DressMat mat = DressMat.Rubber, float proud = 0.0035f)
            {
                k.Mat(mat);
                Vector3 pa = default, pb = default; bool had = false;
                int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(x1 - x0) / 0.14f));
                for (int i = 0; i <= n; i++)
                {
                    float x = Mathf.Lerp(x0, x1, i / (float)n);
                    Vector3 c = On(x, j, side), up = (On(x, j + 0.12f, side) - On(x, Mathf.Max(0f, j - 0.12f), side)).normalized, fore = (On(x + 0.03f, j, side) - On(x - 0.03f, j, side)).normalized;
                    Vector3 o = Vector3.Cross(fore, up); if (Vector3.Dot(o, c - Bend(new Vector3(x, 0.75f, 0f))) < 0f) o = -o;
                    Vector3 a = c - up * wide * 0.5f + o * proud, b = c + up * wide * 0.5f + o * proud;
                    if (had) k.Quad(pa, pb, b, a, o);
                    pa = a; pb = b; had = true;
                }
            }

            /// <summary>Bullet holes: bright torn rim, dark middle.</summary>
            public void Shot(DressKit k, int many, float j0, float j1, float x0, float x1, bool burnt)
            {
                for (int i = 0; i < many; i++)
                {
                    float x = k.R(x0, x1), j = k.R(j0, j1), side = k.Chance(0.5f) ? 1f : -1f;
                    // a burst: a few close together
                    if (i % 4 != 0) { x = Mathf.Clamp(_lx + k.R(-0.3f, 0.3f), x0, x1); j = Mathf.Clamp(_lj + k.R(-0.7f, 0.7f), j0, j1); side = _ls; } else { _lx = x; _lj = j; _ls = side; }
                    if (!(Cell(side > 0f ? 1 : -1, x, (int)j) is DressMat m) || m == DressMat.Pane) continue;
                    Vector3 c = On(x, j, side), up = (On(x, j + 0.1f, side) - On(x, j - 0.1f, side)).normalized, fore = (On(x + 0.03f, j, side) - On(x - 0.03f, j, side)).normalized, o = Vector3.Cross(fore, up);
                    if (Vector3.Dot(o, c - Bend(new Vector3(x, 0.75f, 0f))) < 0f) o = -o;
                    float r = k.R(0.010f, 0.017f);
                    if (!burnt) { k.Sign(DressSheet.Sign.Silver, 0.4f); Disc(k, c + o * 0.004f, fore, up, o, r * 1.9f, 7); }
                    k.Sign(DressSheet.Sign.Black, 0.4f); Disc(k, c + o * 0.0055f, fore, up, o, r, 7);
                }
            }
            private float _lx, _lj, _ls = 1f;
        }

        internal static void Disc(DressKit k, Vector3 c, Vector3 u, Vector3 v, Vector3 o, float r, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
                k.Tri(c, c + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r, c + (u * Mathf.Cos(b) + v * Mathf.Sin(b)) * r, o);
            }
        }

        // ------------------------------------------------------------------------------------------------ cars and vans

        private static float Width(Shape s, float x)
        {
            float t = Mathf.Clamp01((Mathf.Abs(x) - (s.Half - 0.62f)) / 0.62f);
            return s.HalfW * (1f - (x > 0f ? 0.15f : 0.11f) * t * t);
        }

        private static float Arch(Shape s, float x)
        {
            float a = s.R + 0.065f, y = s.Sill;
            foreach (float w in new[] { s.Front, s.Rear })
            {
                float d = Mathf.Abs(x - w);
                if (d < a) y = Mathf.Max(y, s.R - 0.01f + Mathf.Sqrt(a * a - d * d));
            }
            return y;
        }

        private const int Pane0 = 7, Pane1 = 8;

        private static Vector2[] Section(Shape s, float x)
        {
            float top = LineAt(s.Top, x), w = Width(s, x), sill = Arch(s, x);
            bool cabin = x > s.Tail - 0.001f && x < s.Cowl + 0.001f;
            float belt = Mathf.Max(Mathf.Min(s.Belt, top - 0.07f), sill + 0.09f), open = cabin ? Mathf.Clamp01((top - belt - 0.07f) / 0.2f) : 0f;
            float low = Mathf.Max(s.Sill + 0.11f, sill + 0.02f), mid = Mathf.Max(Mathf.Lerp(s.Sill, belt, 0.60f), sill + 0.045f), high = Mathf.Lerp(mid, belt, 0.62f);
            float F(float shut, float o) => Mathf.Lerp(Mathf.Lerp(belt, top, shut), o, open);
            return new[]
            {
                new Vector2(sill, 0f), new Vector2(sill, w * 0.80f), new Vector2(Mathf.Max(sill, s.Sill + 0.03f), w * 0.945f), new Vector2(low, w * 0.985f), new Vector2(mid, w), new Vector2(high, w * 0.985f),
                new Vector2(belt, w * 0.945f), new Vector2(F(0.35f, belt + 0.018f), w * Mathf.Lerp(0.895f, 0.915f, open)), new Vector2(F(0.72f, top - 0.085f), w * Mathf.Lerp(0.78f, s.Tumble, open)),
                new Vector2(F(0.88f, top - 0.03f), w * Mathf.Lerp(0.64f, s.Tumble - 0.085f, open)), new Vector2(F(0.97f, top - 0.006f), w * 0.36f), new Vector2(top, 0f)
            };
        }

        /// <summary>A car with its middle at the place of the kit, wheels on y = 0, nose to +x.</summary>
        public static void Car(DressKit k, Kind kind, State c, bool far = false)
        {
            var s = ShapeOf(kind);
            bool van = kind == Kind.Van;
            float rideL = c.Low + 0.02f * c.Flat[0] + 0.02f * c.Flat[1];
            Vector3 hit = new Vector3(s.Half, 0.6f, k.R(-0.5f, 0.5f)), side0 = new Vector3(k.R(-1.6f, 1.6f), k.R(0.5f, 0.9f), s.HalfW * (k.Chance(0.5f) ? 1f : -1f));
            float sideDeep = c.Burnt ? 0.03f : k.R(0.04f, 0.11f);
            Vector3 Bend(Vector3 q)
            {
                float over = q.y - s.Belt * 0.95f;
                if (over > 0f && c.Sag > 0f)
                {
                    float kx = (q.x - (s.RoofFront + s.RoofBack) * 0.5f - 0.15f) / 0.8f;
                    q.y -= c.Sag * Mathf.Clamp01(over / 0.4f) * Mathf.Exp(-kx * kx) * (1f - 0.35f * Mathf.Abs(q.z) / s.HalfW) * (1f + 0.4f * Noise(q * 2.2f, c.Seed + 41));
                }
                float n = Mathf.Clamp01((q.x - (s.Half - 0.95f)) / 0.95f);
                if (c.Nose > 0f && n > 0f)
                {
                    float kz = 1.1f - 0.75f * Mathf.Abs(q.z - hit.z) + 0.25f * Noise(new Vector3(q.z * 3.1f, q.y * 2.5f, 1f), c.Seed);
                    q.x -= c.Nose * n * n * Mathf.Clamp(kz, 0.1f, 1.25f);
                    q.y += (Noise(q * 4.6f, c.Seed + 3) * 0.05f + 0.10f * Mathf.Sin(n * Mathf.PI) * c.Nose) * Mathf.Min(1f, c.Nose * 5f);
                }
                float t = Mathf.Clamp01((-q.x - (s.Half - 0.8f)) / 0.8f);
                if (c.TailIn > 0f && t > 0f) { q.x += c.TailIn * t * t * (0.8f + 0.4f * Noise(new Vector3(q.z * 2.7f, q.y * 2.2f, 5f), c.Seed + 9)); q.y += Noise(q * 4.4f, c.Seed + 5) * 0.03f * t; }
                float d = (q - side0).magnitude;
                q.z -= Mathf.Sign(side0.z) * sideDeep * Mathf.Exp(-d * d / 0.16f);
                float m = c.Burnt ? 0.020f : 0.006f;
                q += new Vector3(0f, Noise(q * 1.9f, c.Seed + 23) * m, Noise(q * 2.7f, c.Seed + 37) * m);
                q.y -= rideL;
                return q;
            }
            if (!far && (kind == Kind.Cab || van) && CityVehicles.Has(kind == Kind.Cab ? "cab" : "van")) { c.Steer = k.R(-18f, 18f); CityVehicles.Draw(k, kind == Kind.Cab ? "cab" : "van", c, Bend); return; }
            var f = new Skin { Section = x => Section(s, x), Bend = Bend, Lined = !far, Lining = c.Burnt ? DressMat.Burnt : DressMat.Rubber };
            foreach (var v in s.Top) f.At(v.x);
            f.At(s.Tail, s.RoofBack, s.RoofFront, s.Cowl, s.Hood);
            foreach (float p in s.Posts) f.At(p - 0.05f, p + 0.05f);
            foreach (float w in new[] { s.Front, s.Rear })
            {
                float a = s.R + 0.065f;
                foreach (float q in far ? new[] { -0.999f, -0.6f, 0f, 0.6f, 0.999f } : new[] { -1.02f, -0.999f, -0.93f, -0.78f, -0.55f, -0.28f, 0f, 0.28f, 0.55f, 0.78f, 0.93f, 0.999f, 1.02f }) f.At(Mathf.Clamp(w + a * q, -s.Half, s.Half));
            }
            f.Fill(-s.Half, s.Half, far ? 0.4f : 0.15f);
            var paint = c.Burnt ? DressMat.Burnt : c.Paint;
            // the state of each pane: 0 windscreen, 1 rear, then each side by the posts
            var pane = new Dictionary<int, int>();
            int StateOf(int id) { if (!pane.TryGetValue(id, out int st)) pane[id] = st = c.Burnt || k.Chance(c.Out) ? 2 : k.Chance(c.Crazed) ? 1 : 0; return st; }
            for (int i = 0; i < 12; i++) StateOf(i);
            f.Cell = (side, x, j) =>
            {
                if (side == 0) return j < 3 || x > 0f && j < 5 && !van ? DressMat.Rubber : paint;
                if (j <= 1) return DressMat.Rubber;
                if (x <= s.Tail || x >= s.Cowl)
                {
                    if (x > s.Cowl && x < s.Hood && j >= 8 && (c.HoodGone || c.HoodUp)) return null;
                    return paint;
                }
                if (j == Pane0)
                {
                    if (x < s.Closed || x < s.Tail + 0.12f || x > s.Cowl - 0.10f) return paint;
                    int part = 0;
                    foreach (float p in s.Posts) { if (Mathf.Abs(x - p) < 0.051f) return paint; if (x < p) part++; }
                    return StateOf(2 + part * 2 + (side > 0 ? 1 : 0)) == 2 ? (DressMat?)null : DressMat.Pane;
                }
                if (j > Pane1 && x > s.RoofFront && x < s.Cowl - 0.04f) return StateOf(0) == 2 ? (DressMat?)null : DressMat.Pane;
                if (j > Pane1 && x < s.RoofBack && !van) return StateOf(1) == 2 ? (DressMat?)null : DressMat.Pane;
                return paint;
            };
            f.Draw(k);
            Vector3 B(float x, float y, float z) => Bend(new Vector3(x, y, z));

            // wheels and what is behind them
            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? s.Front : s.Rear, side = i % 2 == 0 ? 1f : -1f;
                Wheel(k, new Vector3(x, 0f, side * (s.HalfW - 0.125f)), side, s.R, c.Burnt ? 2 : c.Flat[i], i < 2 ? k.R(-16f, 16f) : 0f, far ? 9 : 18, 0.2f);
            }
            if (far) { Lamps(k, s, c, f, van, true); return; }

            // gaps of the panels, handles, lip of the arches
            foreach (float side in new[] { -1f, 1f })
            {
                float front = s.Cowl - 0.05f, b = s.Posts[0], r = s.Posts.Length > 1 ? s.Posts[1] : b;
                if (!c.Burnt || true)
                {
                    f.Across(k, front, 2f, 7f, side); f.Across(k, b, 2f, 7f, side);
                    if (!van) { f.Across(k, r + 0.02f, 3.9f, 7f, side); f.Along(k, s.Rear + s.R + 0.1f, front, 2.2f, side); f.Across(k, s.Rear + s.R + 0.1f, 2.2f, 3.9f, side); }
                    else { f.Along(k, b, front, 2.2f, side); f.Across(k, -0.62f, 2.2f, 7.6f, side); f.Along(k, -0.62f, b, 7.6f, side); f.Along(k, -2.0f, b, 5f, side, 0.03f, DressMat.Rubber, 0.008f); }
                    if (!c.HoodGone && !c.HoodUp) f.Along(k, s.Cowl, s.Hood, 8f, side, 0.011f);
                    if (!van) f.Along(k, -s.Half + 0.07f, s.Tail, 8f, side);
                    if (!c.Burnt) f.Along(k, -s.Half + 0.35f, s.Half - 0.35f, 4f, side, 0.032f, DressMat.Rubber, 0.010f);      // rub strip
                    foreach (float hx in van ? new[] { b + 0.14f, -0.5f } : new[] { b + 0.16f, r + 0.18f })
                    {
                        k.Mat(c.Burnt ? DressMat.Burnt : DressMat.Rubber);
                        Vector3 h = f.On(hx, 5.55f, side);
                        k.Box(h + new Vector3(0f, 0f, side * 0.018f), new Vector3(0.17f, 0.032f, 0.026f), 0.008f);
                    }
                }
                foreach (float w in new[] { s.Front, s.Rear })
                {
                    float a = s.R + 0.068f; var path = new List<Vector3>();
                    for (int i = 0; i <= 14; i++)
                    {
                        float g = Mathf.Lerp(-0.12f, Mathf.PI + 0.12f, i / 14f), x = w + a * Mathf.Cos(g), y = s.R - 0.01f + a * Mathf.Sin(g);
                        if (y < s.Sill + 0.03f) continue;
                        path.Add(B(x, y, side * (Width(s, x) * 0.985f + 0.003f)));
                    }
                    k.Mat(paint); k.Tube(path, 0.013f, 5, false);
                    // the well: dark, so that nobody looks through the car
                    k.Mat(DressMat.Rubber);
                    k.Lathe(B(w, s.R, side * (s.HalfW - 0.34f)), Vector3.forward * side, new[] { new Vector2(0f, 0f), new Vector2(a, 0.0f), new Vector2(a + 0.004f, 0.24f) }, 16);
                }
                // mirror
                if (!c.Burnt || k.Chance(0.4f))
                {
                    Vector3 m = f.On(front - 0.14f, 6.7f, side);
                    k.Mat(c.Burnt ? DressMat.Burnt : van ? DressMat.Rubber : paint);
                    k.Box(m + new Vector3(0.02f, 0.05f, side * 0.13f), new Vector3(0.10f, van ? 0.24f : 0.13f, 0.21f), 0.035f);
                    k.Mat(DressMat.Rubber); k.Beam(m, m + new Vector3(0f, 0.02f, side * 0.07f), 0.05f, 0.03f);
                }
                // wiper and the rubber round the windscreen
                k.Mat(DressMat.Rubber);
                var w0 = f.On(s.Cowl - 0.05f, 9.2f, side); var w1 = f.On(s.RoofFront + 0.34f, 10.2f, side);
                if (StateOf(0) != 2) k.Tube(0.008f, 4, w0 + Vector3.up * 0.012f, Vector3.Lerp(w0, w1, 0.5f) + Vector3.up * 0.03f, w1 + Vector3.up * 0.015f);
            }
            Crazing(k, s, f, StateOf);
            Shards(k, s, f, StateOf, c);
            Lamps(k, s, c, f, van, false);
            Inside(k, s, c, B, van);
            if (c.HoodUp) Hood(k, s, c, B, paint);
            if (c.HoodUp || c.HoodGone) Engine(k, s, B);
            f.Shot(k, c.Holes, 2.6f, 6.6f, -s.Half + 0.1f, s.Half - 0.15f, c.Burnt);
            f.Shot(k, c.Holes / 4, 8.6f, 10.6f, s.Cowl + 0.1f, s.Half - 0.2f, c.Burnt);
            if (c.TaxiSign)
            {
                float y = LineAt(s.Top, 0.05f);
                Vector3 t = B(0.02f, y, 0f);
                k.Mat(DressMat.Rubber); k.Box(t + Vector3.up * 0.015f, new Vector3(0.24f, 0.03f, 0.62f), 0.01f);
                k.Sign(DressSheet.Sign.White, 1f); k.Box(t + Vector3.up * 0.10f, new Vector3(0.18f, 0.15f, 0.54f), 0.03f);
                k.Picture(t + new Vector3(0.093f, 0.10f, 0f), new Vector2(0.48f, 0.12f), Quaternion.LookRotation(Vector3.right), DressSheet.Sign.Taxi);
                k.Picture(t + new Vector3(-0.093f, 0.10f, 0f), new Vector2(0.48f, 0.12f), Quaternion.LookRotation(Vector3.left), DressSheet.Sign.Taxi);
            }
        }

        /// <summary>Cracked panes: a net of thin pale lines round one or two hits.</summary>
        private static void Crazing(DressKit k, Shape s, Skin f, Func<int, int> state)
        {
            void Star(Func<Vector2, Vector3> on, Vector3 o)
            {
                k.Sign(DressSheet.Sign.White, 2f);
                for (int h = 0; h < 2; h++)
                {
                    var c = new Vector2(k.R(0.2f, 0.8f), k.R(0.25f, 0.75f));
                    var ends = new Vector2[11];
                    for (int i = 0; i < ends.Length; i++) { float a = (i + k.R(-0.3f, 0.3f)) * Mathf.PI * 2f / ends.Length; ends[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * k.R(0.18f, 0.5f); ends[i] = new Vector2(Mathf.Clamp01(ends[i].x), Mathf.Clamp01(ends[i].y)); }
                    void Line(Vector2 p, Vector2 q, float w)
                    {
                        Vector3 a = on(p) + o * 0.002f, b = on(q) + o * 0.002f, side = Vector3.Cross(b - a, o).normalized * w;
                        k.Quad(a - side, b - side * 0.3f, b + side * 0.3f, a + side, o);
                    }
                    for (int i = 0; i < ends.Length; i++) { Line(c, ends[i], 0.0022f); foreach (float r in new[] { 0.22f, 0.5f }) Line(Vector2.Lerp(c, ends[i], r), Vector2.Lerp(c, ends[(i + 1) % ends.Length], r * k.R(0.8f, 1.2f)), 0.0014f); }
                }
            }
            if (state(0) == 1) Star(p => { float side = p.x * 2f - 1f; return f.On(Mathf.Lerp(s.Cowl - 0.08f, s.RoofFront + 0.04f, p.y), 11f - 1.9f * Mathf.Abs(side), side < 0f ? -1f : 1f); }, new Vector3(0.55f, 0.83f, 0f));
            if (state(3) == 1) Star(p => f.On(Mathf.Lerp(s.Posts[0] + 0.1f, s.Cowl - 0.35f, p.x), Mathf.Lerp(7.08f, 7.9f, p.y), 1f), new Vector3(0f, 0.3f, 0.95f));
            if (state(2) == 1) Star(p => f.On(Mathf.Lerp(s.Posts[0] + 0.1f, s.Cowl - 0.35f, p.x), Mathf.Lerp(7.08f, 7.9f, p.y), -1f), new Vector3(0f, 0.3f, -0.95f));
        }

        /// <summary>What is left of a pane in its frame.</summary>
        private static void Shards(DressKit k, Shape s, Skin f, Func<int, int> state, State c)
        {
            if (c.Burnt) return;
            k.Mat(DressMat.Pane);
            for (int side = -1; side <= 1; side += 2)
            {
                if (state(side > 0 ? 3 : 2) == 2)
                    for (int i = 0; i < 9; i++)
                    {
                        float x = Mathf.Lerp(s.Posts[0] + 0.07f, s.Cowl - 0.3f, (i + k.R(0f, 0.8f)) / 9f), w = k.R(0.03f, 0.08f);
                        k.Tri(f.On(x - w, 7.02f, side), f.On(x + w, 7.02f, side), f.On(x + k.R(-0.03f, 0.03f), 7f + k.R(0.1f, 0.42f), side), new Vector3(0f, 0.2f, side));
                    }
            }
            if (state(0) == 2)
                for (int i = 0; i < 12; i++)
                {
                    float z = (i + k.R(0f, 0.8f)) / 6f - 1f, w = 0.12f; float J(float q) => 11f - 1.9f * Mathf.Min(1f, Mathf.Abs(q));
                    k.Tri(f.On(s.Cowl - 0.05f, J(z - w), z - w < 0f ? -1f : 1f), f.On(s.Cowl - 0.05f, J(z + w), z + w < 0f ? -1f : 1f), f.On(s.Cowl - 0.05f - k.R(0.05f, 0.24f), J(z), z < 0f ? -1f : 1f), new Vector3(0.5f, 0.8f, 0f));
                }
        }

        private static void Lamps(DressKit k, Shape s, State c, Skin f, bool van, bool far)
        {
            float yl = s.Top[s.Top.Length - 1].y - 0.07f;
            foreach (float side in new[] { -1f, 1f })
            {
                float w = Width(s, s.Half);
                Vector3 h = f.Bend(new Vector3(s.Half - 0.02f, yl, side * w * 0.70f)), t = f.Bend(new Vector3(-s.Half + 0.02f, s.Top[0].y - (van ? 0.95f : 0.13f), side * w * 0.74f));
                if (c.Burnt) { k.Mat(DressMat.Rubber); k.Box(h, new Vector3(0.05f, 0.13f, 0.34f), 0.01f); k.Box(t, new Vector3(0.05f, van ? 0.42f : 0.16f, van ? 0.16f : 0.32f), 0.01f); continue; }
                k.Mat(DressMat.Rubber); k.Box(h, new Vector3(0.07f, 0.17f, 0.40f), Quaternion.Euler(0f, side * 9f, 0f), 0.015f);
                k.Picture(h + new Vector3(0.037f, 0f, side * -0.006f), new Vector2(0.37f, 0.14f), Quaternion.Euler(0f, 90f + side * 9f, 0f), DressSheet.Sign.HeadLamp);
                k.Mat(DressMat.Rubber); k.Box(t, new Vector3(0.06f, van ? 0.44f : 0.18f, van ? 0.17f : 0.40f), Quaternion.Euler(0f, side * -7f, 0f), 0.012f);
                k.Picture(t + new Vector3(-0.032f, 0f, 0f), van ? new Vector2(0.15f, 0.41f) : new Vector2(0.37f, 0.15f), Quaternion.Euler(0f, -90f + side * -7f, 0f), DressSheet.Sign.TailLamp);
            }
            Vector3 g = f.Bend(new Vector3(s.Half + 0.005f, yl - 0.01f, 0f));
            if (c.Burnt) { k.Mat(DressMat.Rubber); k.Box(g, new Vector3(0.02f, 0.13f, 0.72f)); }
            else k.Picture(g + Vector3.right * 0.012f, new Vector2(0.74f, 0.15f), Quaternion.Euler(0f, 90f, 0f), DressSheet.Sign.Grille);
            // bumpers: a bowed bar, one end may hang
            for (int e = 0; e < 2; e++)
            {
                bool front = e == 0; float x0 = front ? s.Half : -s.Half, dir = front ? 1f : -1f, droop = k.Chance(0.35f) ? k.R(0.05f, 0.2f) : 0f; int down = k.Chance(0.5f) ? 1 : -1;
                if (c.Burnt && k.Chance(0.3f)) continue;
                k.Mat(c.Burnt ? DressMat.Burnt : c.Paint == DressMat.Cab || van ? DressMat.Rubber : c.Paint);
                var bar = new List<Vector3>();
                for (int i = 0; i <= 10; i++)
                {
                    float u = i / 5f - 1f, w = Width(s, s.Half) * 1.02f;
                    Vector3 p = f.Bend(new Vector3(x0, s.Sill + 0.19f, 0f)); p.y = s.Sill + 0.17f - c.Low - droop * Mathf.Clamp01(u * down); p.z = u * w;
                    p.x = f.Bend(new Vector3(x0, s.Sill + 0.19f, u * w)).x + dir * (0.05f - 0.22f * Mathf.Pow(Mathf.Abs(u), 5f));
                    bar.Add(p);
                }
                k.Strip(bar, 0.10f, 0.21f);
                if (!c.Burnt) k.Picture(f.Bend(new Vector3(x0, s.Sill + (front ? 0.18f : van ? 0.5f : 0.42f), 0f)) + new Vector3(dir * (front ? 0.11f : 0.02f), -0f, 0f), new Vector2(0.31f, 0.155f), Quaternion.Euler(0f, 90f * dir, 0f), front ? DressSheet.Sign.PlateB : DressSheet.Sign.PlateA);
            }
            if (!van || far) return;
            k.Mat(DressMat.Rubber);
            k.Box(new Vector3(-s.Half - 0.004f + c.TailIn, 1.15f, 0f), new Vector3(0.008f, 1.55f, 0.014f));
            foreach (float side in new[] { -1f, 1f }) k.Box(new Vector3(-s.Half - 0.02f + c.TailIn, 1.05f, side * 0.11f), new Vector3(0.04f, 0.16f, 0.035f), 0.01f);
        }

        /// <summary>State 0: a tyre; 1: a flat one; 2: burnt, the bare rim.</summary>
        internal static void Wheel(DressKit k, Vector3 ground, float side, float r, int state, float steer, int sides, float wide)
        {
            float rim = r * 0.66f, y = state == 2 ? rim : state == 1 ? r * 0.9f : r;
            Vector3 c = ground + Vector3.up * y, ax = Quaternion.Euler(0f, steer, 0f) * new Vector3(0f, 0f, side);
            float h = wide * 0.5f;
            if (state != 2)
            {
                k.Mat(DressMat.Rubber);
                k.Lathe(c, ax, new[] { new Vector2(rim * 0.97f, -h * 0.8f), new Vector2(r * 0.86f, -h), new Vector2(r * 0.985f, -h * 0.8f), new Vector2(r, -h * 0.4f), new Vector2(r, h * 0.4f), new Vector2(r * 0.985f, h * 0.8f), new Vector2(r * 0.86f, h), new Vector2(rim * 0.97f, h * 0.82f) }, sides, state == 1 ? 0.14f : 0.03f);
            }
            else
            {
                // what is left of the tyre: wires and a flat black cake
                k.Mat(DressMat.Rubber);
                k.Lathe(ground, Vector3.up, new[] { new Vector2(r * 0.85f, 0.004f), new Vector2(r * 0.6f, 0.03f), new Vector2(0f, 0.035f) }, 11);
                var loop = new Vector3[12]; var q = Quaternion.LookRotation(ax);
                for (int i = 0; i < loop.Length; i++) { float a = i * Mathf.PI * 2f / loop.Length, rr = r * k.R(0.8f, 1.05f); loop[i] = c + q * new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, k.R(-0.06f, 0.06f)); loop[i].y = Mathf.Max(loop[i].y, ground.y + 0.012f); }
                k.Mat(DressMat.Burnt); k.Tube(loop, 0.006f, 3, true);
            }
            if (state == 2) k.Mat(DressMat.Burnt); else k.Sign(DressSheet.Sign.Silver, 0.7f);
            k.Lathe(c, ax, new[] { new Vector2(rim, -h * 0.8f), new Vector2(rim * 0.9f, -h * 0.4f), new Vector2(rim * 0.9f, h * 0.45f), new Vector2(rim * 1.0f, h * 0.84f), new Vector2(rim * 0.92f, h * 0.86f), new Vector2(rim * 0.80f, h * 0.35f), new Vector2(rim * 0.45f, h * 0.42f), new Vector2(rim * 0.26f, h * 0.7f), new Vector2(0f, h * 0.72f) }, sides);
            if (sides < 12) return;
            k.Mat(DressMat.Rubber);
            var t = Quaternion.LookRotation(ax);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f;
                Vector3 p = c + t * new Vector3(Mathf.Cos(a) * rim * 0.63f, Mathf.Sin(a) * rim * 0.63f, h * 0.41f);
                Disc(k, p, t * Vector3.right, t * Vector3.up, ax, rim * 0.10f, 6);
            }
        }

        private static void Inside(DressKit k, Shape s, State c, Func<float, float, float, Vector3> B, bool van)
        {
            float floor = s.Sill + 0.02f - c.Low, w = s.HalfW;
            k.Mat(DressMat.Rubber);
            k.Box(new Vector3(s.Cowl - 0.22f, s.Belt - 0.12f - c.Low, 0f), new Vector3(0.38f, 0.20f, w * 1.66f), 0.05f);
            k.Box(new Vector3(s.Cowl - 0.02f, (floor + s.Belt) * 0.5f - 0.1f, 0f), new Vector3(0.05f, s.Belt - floor - 0.2f, w * 1.7f));
            void Seat(float x, float z, float wide)
            {
                Vector3 foot = new Vector3(x, floor + (van ? 0.34f : 0.20f), z); var lean = Quaternion.Euler(0f, 0f, 14f);
                if (c.Burnt)
                {
                    k.Mat(DressMat.Burnt); Vector3 a = foot + new Vector3(-0.22f, 0f, -wide * 0.5f), b = a + lean * Vector3.up * 0.62f, d = b + Vector3.forward * wide, e = a + Vector3.forward * wide;
                    k.Tube(0.016f, 5, a, b, d, e); for (int i = 1; i < 4; i++) k.Tube(0.007f, 3, Vector3.Lerp(a, b, i / 4f), Vector3.Lerp(e, d, i / 4f));
                    k.Tube(0.016f, 5, a, a + Vector3.right * 0.48f, e + Vector3.right * 0.48f, e); return;
                }
                k.Sign(DressSheet.Sign.Seat, 0.8f);
                k.Box(foot + new Vector3(0f, 0.02f, 0f), new Vector3(0.50f, 0.15f, wide), 0.05f);
                k.Box(foot + new Vector3(-0.27f, 0.34f, 0f), new Vector3(0.14f, 0.60f, wide), lean, 0.05f);
                k.Box(foot + new Vector3(-0.38f, 0.72f, 0f), new Vector3(0.09f, 0.15f, Mathf.Min(0.28f, wide)), lean, 0.035f);
            }
            float seat = van ? s.Posts[0] + 0.38f : s.Posts[0] + 0.32f;
            Seat(seat, w * 0.45f, 0.5f); Seat(seat, -w * 0.45f, 0.5f);
            if (!van) Seat(s.Posts[1] + 0.22f, 0f, w * 1.5f);
            k.Mat(DressMat.Rubber);
            var ring = new Vector3[12]; Vector3 hub = new Vector3(s.Cowl - 0.50f, s.Belt - 0.03f - c.Low, w * 0.45f), tilt = Quaternion.Euler(0f, 0f, -65f) * Vector3.up, over = Vector3.Cross(tilt, Vector3.forward);
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; ring[i] = hub + (Vector3.forward * Mathf.Cos(a) + over * Mathf.Sin(a)) * 0.185f; }
            k.Tube(ring, 0.014f, 5, true); k.Beam(hub - Vector3.forward * 0.18f, hub + Vector3.forward * 0.18f, 0.04f, 0.02f); k.Beam(hub, hub + new Vector3(0.3f, -0.12f, 0f), 0.05f, 0.05f);
        }

        private static void Hood(DressKit k, Shape s, State c, Func<float, float, float, Vector3> B, DressMat paint)
        {
            float open = k.R(34f, 52f) * Mathf.Deg2Rad, len = s.Hood - s.Cowl;
            Vector3 hinge = B(s.Cowl + 0.02f, LineAt(s.Top, s.Cowl) - 0.01f, 0f);
            k.Mat(paint);
            k.Cloth((u, v) =>
            {
                float along = u * len, z = (v * 2f - 1f) * Width(s, s.Cowl + along) * Mathf.Lerp(0.80f, 0.72f, u), past = Mathf.Max(0f, along - len * 0.5f), rise = Mathf.Sin(open) * along - past * 0.35f;
                return hinge + new Vector3(Mathf.Cos(open) * along, rise + 0.05f * (1f - (v * 2f - 1f) * (v * 2f - 1f)) + Noise(new Vector3(u * 4f, v * 3f, 0f), c.Seed + 71) * 0.03f, z);
            }, 7, 6);
        }

        private static void Engine(DressKit k, Shape s, Func<float, float, float, Vector3> B)
        {
            Vector3 c = B((s.Cowl + s.Hood) * 0.5f, s.Sill + 0.34f, 0f);
            k.Mat(CityMat.MetalDark); k.Box(c, new Vector3(0.55f, 0.36f, 0.56f), 0.04f);
            k.Mat(CityMat.MetalRust); k.Box(c + new Vector3(0f, 0.22f, 0f), new Vector3(0.40f, 0.10f, 0.24f), 0.03f);
            for (int i = 0; i < 4; i++) k.Tube(0.024f, 6, c + new Vector3(-0.16f + i * 0.11f, 0.16f, 0.14f), c + new Vector3(-0.16f + i * 0.11f, 0.20f, 0.34f), c + new Vector3(-0.16f + i * 0.11f, -0.1f, 0.40f));
            k.Mat(DressMat.Rubber); k.Drum(c + new Vector3(-0.05f, 0.10f, -0.52f), Vector3.up, 0.14f, 0.2f, 12, 0.02f); k.Box(c + new Vector3(0.12f, 0.06f, 0.58f), new Vector3(0.26f, 0.2f, 0.18f), 0.02f);
            k.Tube(0.02f, 5, c + new Vector3(0.1f, 0.2f, -0.2f), c + new Vector3(0.36f, 0.26f, -0.1f), c + new Vector3(0.5f, 0.1f, 0.1f));
            k.Box(c + new Vector3(0.5f, 0f, 0f), new Vector3(0.06f, 0.36f, 1.1f), 0.01f);
        }

        // ------------------------------------------------------------------------------------------------ bus

        private static readonly Vector2[] s_bus = { new Vector2(0.34f, 0f), new Vector2(0.34f, 1.14f), new Vector2(0.46f, 1.25f), new Vector2(0.84f, 1.28f), new Vector2(1.28f, 1.28f), new Vector2(1.36f, 1.275f), new Vector2(2.42f, 1.235f), new Vector2(2.52f, 1.225f), new Vector2(2.76f, 1.17f), new Vector2(2.88f, 1.02f), new Vector2(2.94f, 0.6f), new Vector2(2.96f, 0f) };

        private static bool Near(DressKit k) { Vector3 p = k.At.GetColumn(3); return Mathf.Abs(p.x) < 62f && Mathf.Abs(p.z) < 66f; }

        /// <summary>A city bus of 9.9 m, middle at the place of the kit, nose to +x.</summary>
        public static void Bus(DressKit k, bool burnt, int seed)
        {
            const float Half = 4.93f, R = 0.47f; float[] axle = { 2.95f, -2.65f };
            float[] posts = { -3.95f, -2.7f, -1.45f, -0.2f, 1.05f, 2.3f, 3.5f };
            float sag = burnt ? 0.20f : 0.02f;
            Vector2[] Sec(float x)
            {
                float t = Mathf.Clamp01((Mathf.Abs(x) - (Half - 0.38f)) / 0.38f), w = 1f - 0.10f * t * t, arch = 0f, a = R + 0.09f;
                foreach (float q in axle) { float d = Mathf.Abs(x - q); if (d < a) arch = R + Mathf.Sqrt(a * a - d * d); }
                var o = new Vector2[s_bus.Length];
                for (int i = 0; i < o.Length; i++) { var p = s_bus[i]; o[i] = new Vector2(i >= 8 ? p.x - 0.10f * t * t : p.x, p.y * w); if (i < 5) o[i].x = Mathf.Max(o[i].x, Mathf.Min(arch, 1.28f + 0.004f * i)); }
                return o;
            }
            Vector3 Bend(Vector3 q)
            {
                if (q.y > 1.4f) { float e = q.x / 3.2f; q.y -= sag * Mathf.Exp(-e * e) * Mathf.Clamp01((q.y - 1.4f) / 1.2f) * (1f + 0.5f * Noise(q * 0.9f, seed)); }
                float m = burnt ? 0.03f : 0.008f, d = Mathf.Exp(-(q - new Vector3(-1.2f, 0.9f, -1.28f)).sqrMagnitude / 0.5f) + Mathf.Exp(-(q - new Vector3(1.9f, 0.8f, 1.28f)).sqrMagnitude / 0.4f);
                q.z -= Mathf.Sign(q.z) * 0.12f * d;
                return q + new Vector3(0f, Noise(q * 1.1f, seed + 3) * m * 0.6f, Noise(q * 1.6f, seed + 7) * m);
            }
            if (Near(k) && CityVehicles.Has(burnt ? "busburnt" : "bus"))
            {
                CityVehicles.Draw(k, "bus", new State { Burnt = burnt, Paint = DressMat.White, Out = 0.45f, Crazed = 0.55f, Steer = 7f, Flat = new[] { 1, 0, 0, k.Chance(0.5f) ? 1 : 0 } }, Bend);
                return;
            }
            var f = new Skin { Section = Sec, Bend = Bend, Lining = burnt ? DressMat.Burnt : DressMat.Rubber };
            f.At(-Half, Half, Half - 0.38f, Half - 0.2f, Half - 0.08f, -Half + 0.38f, -Half + 0.2f, -Half + 0.08f);
            foreach (float p in posts) f.At(p - 0.055f, p + 0.055f);
            foreach (float q in axle) foreach (float a in new[] { -1.01f, -0.999f, -0.9f, -0.7f, -0.4f, 0f, 0.4f, 0.7f, 0.9f, 0.999f, 1.01f }) f.At(q + a * (R + 0.09f));
            f.Fill(-Half, Half, 0.3f);
            var paint = burnt ? DressMat.Burnt : DressMat.White;
            var gone = new HashSet<int>(); for (int i = 0; i < 20; i++) if (burnt || k.Chance(0.45f)) gone.Add(i);
            bool Door(int side, float x) => side < 0 && (x > 3.72f && x < 4.72f || x > -0.72f && x < 0.62f);
            f.At(3.72f, 4.72f, -0.72f, 0.62f);
            f.Cell = (side, x, j) =>
            {
                if (side == 0)
                {
                    if (x > 0f) return j >= 5 && j < 8 ? burnt ? (DressMat?)null : DressMat.Pane : j < 2 ? DressMat.Rubber : paint;
                    return j == 5 ? burnt ? (DressMat?)null : DressMat.Pane : j < 2 ? DressMat.Rubber : paint;
                }
                if (j < 1) return DressMat.Rubber;
                if (Door(side, x) && j >= 1 && j <= 5) return burnt ? (DressMat?)null : DressMat.Pane;
                if (j == 5 && Mathf.Abs(x) < Half - 0.2f)
                {
                    int part = 0; foreach (float p in posts) { if (Mathf.Abs(x - p) < 0.056f) return burnt ? DressMat.Burnt : DressMat.Rubber; if (x > p) part++; }
                    return gone.Contains(part * 2 + (side > 0 ? 1 : 0)) ? (DressMat?)null : DressMat.Pane;
                }
                if (!burnt && (j == 2 || j == 3)) return DressMat.Dark;
                return paint;
            };
            f.Draw(k);
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float q in axle) { Wheel(k, new Vector3(q, 0f, side * 1.08f), side, R, burnt ? 2 : k.Chance(0.5f) ? 1 : 0, 0f, 20, 0.29f);
                    k.Mat(DressMat.Rubber); k.Lathe(new Vector3(q, R, side * 0.80f), Vector3.forward * side, new[] { new Vector2(0f, 0f), new Vector2(R + 0.09f, 0f), new Vector2(R + 0.095f, 0.42f) }, 18); }
                foreach (float p in posts) f.Across(k, p, 1.5f, 4.9f, side, 0.012f);
                f.Along(k, -Half + 0.1f, Half - 0.1f, 7.5f, side, 0.025f); f.Along(k, -Half + 0.1f, Half - 0.1f, 2.05f, side, 0.03f, DressMat.Rubber, 0.012f);
                if (burnt) continue;
                k.Picture(Bend(new Vector3(-1.0f, 1.02f, side * 1.28f)) + new Vector3(0f, 0f, side * 0.03f), new Vector2(2.5f, 0.6f), Quaternion.LookRotation(new Vector3(0f, 0f, side)), DressSheet.Sign.BusSide);
            }
            // door leaves
            foreach (float x in new[] { 3.72f, 4.22f, 4.72f, -0.72f, -0.05f, 0.62f }) f.Across(k, x, 1.2f, 6f, -1f, 0.05f);
            // front and rear: sign, lamps, mirrors, the big bumper
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 o = new Vector3(e, 0f, 0f);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 l = new Vector3(e * (Half + 0.012f), 0.86f, side * 0.92f);
                    if (burnt) { k.Mat(DressMat.Rubber); k.Drum(l, o, 0.10f, 0.02f, 12); }
                    else k.Picture(l, new Vector2(0.36f, 0.19f), Quaternion.LookRotation(o), e > 0 ? DressSheet.Sign.HeadLamp : DressSheet.Sign.TailLamp);
                    if (e > 0 && (!burnt || side > 0f)) { k.Mat(DressMat.Rubber); k.Tube(0.018f, 6, new Vector3(Half - 0.2f, 2.72f, side * 1.12f), new Vector3(Half + 0.16f, 2.62f, side * 1.20f), new Vector3(Half + 0.17f, 2.3f, side * 1.20f)); k.Box(new Vector3(Half + 0.17f, 2.12f, side * 1.20f), new Vector3(0.08f, 0.40f, 0.17f), 0.03f); }
                }
                k.Mat(burnt ? DressMat.Burnt : DressMat.Rubber); k.Box(new Vector3(e * (Half + 0.03f), 0.52f, 0f), new Vector3(0.13f, 0.27f, 2.3f), 0.05f);
                k.Mat(DressMat.Rubber); k.Box(new Vector3(e * (Half + 0.002f), 2.62f, 0f), new Vector3(0.03f, 0.27f, 1.7f), 0.01f);
                if (!burnt) k.Picture(new Vector3(e * (Half + 0.02f), 2.62f, 0f), new Vector2(1.5f, 0.24f), Quaternion.LookRotation(o), DressSheet.Sign.BusSign);
                if (e > 0) { k.Mat(DressMat.Rubber); k.Box(new Vector3(Half - 0.005f, 1.95f, 0f), new Vector3(0.03f, 1.1f, 0.06f)); }
                else k.Picture(new Vector3(-Half - 0.014f, 0.98f, 0f), new Vector2(1.2f, 0.42f), Quaternion.LookRotation(o), DressSheet.Sign.Vent);
            }
            // floor, seats, poles
            k.Mat(burnt ? DressMat.Burnt : DressMat.Rubber); k.Box(new Vector3(0f, 0.42f, 0f), new Vector3(9.4f, 0.06f, 2.3f));
            for (int i = 0; i < 8; i++)
                foreach (float side in new[] { -1f, 1f })
                {
                    if (side < 0f && Door(-1, -4f + i * 0.92f + 0.3f)) continue;
                    float x = -4.1f + i * 0.92f; Vector3 p = new Vector3(x, 0.86f, side * 0.78f);
                    if (burnt) { k.Mat(DressMat.Burnt); k.Tube(0.014f, 4, p + new Vector3(-0.2f, -0.4f, -0.36f), p + new Vector3(-0.28f, 0.5f, -0.36f), p + new Vector3(-0.28f, 0.5f, 0.36f), p + new Vector3(-0.2f, -0.4f, 0.36f)); }
                    else { k.Sign(DressSheet.Sign.ClothBlue, 0.7f); k.Box(p, new Vector3(0.42f, 0.08f, 0.82f), 0.03f); k.Box(p + new Vector3(-0.22f, 0.36f, 0f), new Vector3(0.07f, 0.66f, 0.82f), Quaternion.Euler(0f, 0f, 9f), 0.03f); }
                    if (i % 2 == 0) { if (burnt) k.Mat(DressMat.Burnt); else k.Sign(DressSheet.Sign.Orange, 1f); k.Tube(0.017f, 6, new Vector3(x + 0.3f, 0.45f, side * 0.36f), new Vector3(x + 0.3f, 2.8f - sag, side * 0.36f)); }
                }
            // on the roof
            k.Mat(burnt ? DressMat.Burnt : DressMat.White);
            if (!burnt) { k.Box(new Vector3(-2.7f, 3.0f, 0f), new Vector3(2.2f, 0.15f, 1.7f), 0.05f); k.Picture(new Vector3(-2.7f, 3.077f, 0f), new Vector2(1.5f, 1.2f), Quaternion.Euler(-90f, 0f, 0f), DressSheet.Sign.Vent); }
            f.Shot(k, burnt ? 40 : 64, 1.3f, 4.8f, -4.6f, 4.6f, burnt);
        }

        // ------------------------------------------------------------------------------------------------ box truck

        /// <summary>A delivery truck of 6 m, middle at the place of the kit, nose to +x; high 2.88 m.</summary>
        public static void Truck(DressKit k, DressMat cab, bool guard, int seed)
        {
            const float Half = 3.0f, W = 1.13f, R = 0.40f;
            if (Near(k) && CityVehicles.Has("truck"))
            {
                Vector3 Hit(Vector3 q) => q + new Vector3(-0.12f * Mathf.Clamp01((q.x - 2.5f) * 2f) * (0.6f + 0.6f * Noise(q * 2f, seed)), 0f, Noise(q * 1.8f, seed + 2) * 0.012f);
                CityVehicles.Draw(k, "truck", new State { Paint = cab, Out = 0.4f, Crazed = 0.5f, Steer = 8f, Flat = new[] { k.Chance(0.4f) ? 1 : 0, 0, 0, 0 } }, Hit);
                return;
            }
            // chassis
            k.Mat(CityMat.MetalDark);
            foreach (float z in new[] { -0.42f, 0.42f }) k.Beam(new Vector3(-Half + 0.05f, 0.62f, z), new Vector3(Half - 0.5f, 0.62f, z), 0.09f, 0.2f);
            foreach (float side in new[] { -1f, 1f })
            {
                Wheel(k, new Vector3(2.1f, 0f, side * 0.95f), side, R, k.Chance(0.4f) ? 1 : 0, 8f, 18, 0.24f); Wheel(k, new Vector3(-1.75f, 0f, side * 0.92f), side, R, 0, 0f, 18, 0.34f);
                k.Mat(CityMat.MetalDark); k.Drum(new Vector3(0.15f, 0.55f, side * 0.86f), Vector3.right, 0.21f, 0.95f, 14, 0.02f);
                k.Mat(DressMat.Rubber); k.Box(new Vector3(-2.32f, 0.36f, side * 0.92f), new Vector3(0.02f, 0.5f, 0.38f));
            }
            // cab
            Vector2[] top = { new Vector2(1.18f, 2.34f), new Vector2(1.3f, 2.42f), new Vector2(1.9f, 2.44f), new Vector2(2.12f, 2.36f), new Vector2(2.62f, 1.46f), new Vector2(2.9f, 1.32f), new Vector2(2.98f, 1.1f) };
            Vector2[] Sec(float x)
            {
                float t = LineAt(top, x), a = R + 0.08f, d = Mathf.Abs(x - 2.1f), sill = d < a ? Mathf.Max(0.5f, R + Mathf.Sqrt(a * a - d * d)) : 0.5f, n = Mathf.Clamp01((x - 2.45f) / 0.55f), w = 1.03f * (1f - 0.09f * n * n), belt = Mathf.Min(1.42f, t - 0.08f), open = Mathf.Clamp01((t - belt - 0.08f) / 0.25f);
                float F(float shut, float o) => Mathf.Lerp(Mathf.Lerp(belt, t, shut), o, open);
                return new[] { new Vector2(sill, 0f), new Vector2(sill, w * 0.86f), new Vector2(Mathf.Max(sill, 0.56f), w * 0.97f), new Vector2(Mathf.Max(sill + 0.02f, 0.95f), w), new Vector2(belt, w * 0.975f), new Vector2(F(0.4f, belt + 0.02f), w * 0.95f), new Vector2(F(0.75f, t - 0.12f), w * 0.87f), new Vector2(F(0.9f, t - 0.03f), w * 0.77f), new Vector2(t, 0f) };
            }
            Vector3 Bend(Vector3 q) => q + new Vector3(-0.12f * Mathf.Clamp01((q.x - 2.5f) * 2f) * (0.6f + 0.6f * Noise(q * 2f, seed)), 0f, Noise(q * 1.8f, seed + 2) * 0.012f);
            var f = new Skin { Section = Sec, Bend = Bend };
            foreach (var v in top) f.At(v.x);
            foreach (float a in new[] { -0.999f, -0.8f, -0.45f, 0f, 0.45f, 0.8f, 0.999f }) f.At(Mathf.Min(2.98f, 2.1f + a * (R + 0.08f)));
            f.At(1.34f, 1.42f, 2.3f); f.Fill(1.18f, 2.98f, 0.16f);
            bool out0 = k.Chance(0.6f);
            f.Cell = (side, x, j) => side == 0 ? (x > 2f && j < 3 ? DressMat.Rubber : cab) : j <= 1 ? DressMat.Rubber : j == 5 && x > 1.42f && x < 2.4f ? (side > 0 && out0 ? (DressMat?)null : DressMat.Pane) : j >= 7 && x > 2.12f && x < 2.6f ? DressMat.Pane : cab;
            f.Draw(k);
            foreach (float side in new[] { -1f, 1f })
            {
                f.Across(k, 1.38f, 2f, 7f, side); f.Across(k, 2.44f, 3.2f, 4.8f, side);
                k.Mat(DressMat.Rubber); k.Box(f.On(1.56f, 3.7f, side) + new Vector3(0f, 0f, side * 0.02f), new Vector3(0.16f, 0.035f, 0.03f), 0.008f);
                k.Tube(0.014f, 5, new Vector3(2.35f, 1.95f, side * 0.98f), new Vector3(2.5f, 1.95f, side * 1.16f), new Vector3(2.5f, 1.5f, side * 1.16f)); k.Box(new Vector3(2.5f, 1.74f, side * 1.165f), new Vector3(0.05f, 0.42f, 0.17f), 0.02f);
                k.Picture(new Vector3(2.885f, 1.0f, side * 0.74f), new Vector2(0.38f, 0.19f), Quaternion.Euler(0f, 90f + 5f * side, 0f), DressSheet.Sign.HeadLamp);
                k.Mat(DressMat.Rubber); k.Box(new Vector3(1.55f, 0.42f, side * 0.98f), new Vector3(0.5f, 0.05f, 0.2f), 0.01f);
            }
            k.Picture(new Vector3(2.90f, 1.0f, 0f), new Vector2(0.95f, 0.30f), Quaternion.Euler(0f, 90f, 0f), DressSheet.Sign.Grille);
            k.Mat(guard ? DressMat.Olive : DressMat.Rubber); k.Box(new Vector3(2.93f, 0.62f, 0f), new Vector3(0.14f, 0.26f, 2.1f), 0.03f);
            if (guard) foreach (float z in new[] { -0.7f, -0.25f, 0.25f, 0.7f }) { k.Mat(CityMat.MetalDark); k.Tube(0.03f, 7, new Vector3(2.98f, 0.6f, z), new Vector3(3.02f, 1.2f, z), new Vector3(2.9f, 1.42f, z)); }
            // the box: panels with seams and ribs, a dent, a roller door
            DressMat side1 = guard ? DressMat.Olive : DressMat.White;
            Vector3 Dent(Vector3 q) { float d = (q - new Vector3(-1.3f, 1.7f, W)).sqrMagnitude; q.z -= Mathf.Sign(q.z) * 0.16f * Mathf.Exp(-d / 0.35f); return q + new Vector3(0f, 0f, Noise(q * 1.3f, seed + 5) * 0.012f); }
            foreach (float s in new[] { -1f, 1f })
            {
                k.Mat(side1);
                for (int i = 0; i < 16; i++)
                    for (int j = 0; j < 8; j++)
                    {
                        Vector3 P(int a, int b) => Dent(new Vector3(-2.93f + a * 3.98f / 16f, 0.84f + b * 1.98f / 8f, s * W));
                        k.Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), new Vector3(0f, 0f, s));
                    }
                for (int i = 0; i <= 8; i++) { float x = -2.9f + i * 0.49f; k.Mat(CityMat.Tin); k.Beam(Dent(new Vector3(x, 0.86f, s * W)), Dent(new Vector3(x, 2.8f, s * W)), 0.035f, 0.02f); }
                k.Mat(CityMat.MetalDark); k.Box(new Vector3(-0.94f, 0.82f, s * W), new Vector3(4.06f, 0.10f, 0.05f), 0.01f); k.Box(new Vector3(-0.94f, 2.83f, s * (W - 0.01f)), new Vector3(4.06f, 0.09f, 0.07f), 0.02f);
                k.Picture(new Vector3(-0.75f, 1.75f, s * (W + 0.022f)), guard ? new Vector2(1.5f, 1.0f) : new Vector2(2.9f, 0.83f), Quaternion.LookRotation(new Vector3(0f, 0f, s)), guard ? DressSheet.Sign.Evac : DressSheet.Sign.BusSide);
            }
            k.Mat(side1); k.Quad(new Vector3(1.05f, 0.84f, -W), new Vector3(1.05f, 2.82f, -W), new Vector3(1.05f, 2.82f, W), new Vector3(1.05f, 0.84f, W), Vector3.right);
            k.Quad(new Vector3(-2.93f, 2.86f, -W), new Vector3(1.05f, 2.86f, -W), new Vector3(1.05f, 2.86f, W), new Vector3(-2.93f, 2.86f, W), Vector3.up);
            k.Mat(CityMat.MetalDark); k.Quad(new Vector3(-2.93f, 0.8f, -W), new Vector3(1.05f, 0.8f, -W), new Vector3(1.05f, 0.8f, W), new Vector3(-2.93f, 0.8f, W), Vector3.down);
            k.Mat(CityMat.Tin); for (int i = 0; i < 9; i++) k.Box(new Vector3(-2.945f, 0.97f + i * 0.215f, 0f), new Vector3(0.03f, 0.205f, 2f * W - 0.16f), Quaternion.Euler(0f, 0f, 3f), 0.008f);
            k.Mat(CityMat.MetalDark); foreach (float z in new[] { -W + 0.04f, W - 0.04f }) k.Box(new Vector3(-2.95f, 1.83f, z), new Vector3(0.07f, 2.0f, 0.08f), 0.01f); k.Box(new Vector3(-3.0f, 0.55f, 0f), new Vector3(0.12f, 0.12f, 2.1f), 0.02f);
            foreach (float z in new[] { -0.85f, 0.85f }) k.Picture(new Vector3(-3.066f, 0.55f, z), new Vector2(0.2f, 0.1f), Quaternion.Euler(0f, -90f, 0f), DressSheet.Sign.TailLamp);
            // holes in the box
            for (int i = 0; i < 46; i++)
            {
                if (i % 5 == 0) { _bx = k.R(-2.7f, 0.8f); _by = k.R(1.0f, 2.6f); _bz = k.Chance(0.5f) ? 1f : -1f; }
                Vector3 p = Dent(new Vector3(Mathf.Clamp(_bx + k.R(-0.4f, 0.4f), -2.8f, 0.95f), Mathf.Clamp(_by + k.R(-0.3f, 0.3f), 0.95f, 2.75f), _bz * W)), o = new Vector3(0f, 0f, _bz); float r = k.R(0.011f, 0.018f);
                k.Sign(DressSheet.Sign.Silver, 0.4f); Disc(k, p + o * 0.024f, Vector3.right, Vector3.up, o, r * 1.9f, 7); k.Sign(DressSheet.Sign.Black, 0.4f); Disc(k, p + o * 0.026f, Vector3.right, Vector3.up, o, r, 7);
            }
        }
        private static float _bx, _by, _bz;
    }
}
