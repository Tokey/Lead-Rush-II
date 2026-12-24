using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Burnt out cars in three bodies: hatchback, estate and van. Real sizes (4.2, 4.6 and 5.1 m). The paint is gone to soot and
    /// rust, the panes are out, doors gape or are gone, the bonnet is bent up or torn off, the wheels stand on bare rims in the
    /// puddle of their own tyres, with soot and crumbs of glass on the ground.
    /// </summary>
    internal sealed partial class DetailWrecks
    {
        public enum CarBody { Hatch, Estate, Van }

        private sealed class CarSpec
        {
            public float Half, HalfW, XFront, XRear, R, Sill, Belt;
            /// <summary>Middle line of the top from the tail to the nose: (x, y).</summary>
            public Vector2[] Top;
            /// <summary>Stations: foot of the rear pane, rear and front end of the roof, foot of the windscreen, end of the bonnet.</summary>
            public float Tail, RoofBack, RoofFront, Cowl, Hood;
            /// <summary>The B and C posts.</summary>
            public float[] Posts;
            /// <summary>A panel van has no panes behind this station.</summary>
            public float Closed = -99f;
        }

        private static CarSpec Spec(CarBody b)
        {
            switch (b)
            {
                case CarBody.Hatch:
                    return new CarSpec
                    {
                        Half = 2.10f, HalfW = 0.885f, XFront = 1.30f, XRear = -1.32f, R = 0.31f, Sill = 0.27f, Belt = 0.94f,
                        Top = new[] { new Vector2(-2.10f, 0.78f), new Vector2(-1.98f, 0.99f), new Vector2(-1.52f, 1.41f), new Vector2(-0.75f, 1.47f), new Vector2(0.28f, 1.45f), new Vector2(1.04f, 0.99f), new Vector2(1.85f, 0.83f), new Vector2(2.10f, 0.70f) },
                        Tail = -1.98f, RoofBack = -1.52f, RoofFront = 0.28f, Cowl = 1.04f, Hood = 1.97f, Posts = new[] { -0.12f, -1.12f }
                    };
                case CarBody.Estate:
                    return new CarSpec
                    {
                        Half = 2.34f, HalfW = 0.90f, XFront = 1.50f, XRear = -1.25f, R = 0.32f, Sill = 0.27f, Belt = 0.95f,
                        Top = new[] { new Vector2(-2.34f, 0.92f), new Vector2(-2.27f, 1.03f), new Vector2(-2.02f, 1.44f), new Vector2(-0.7f, 1.50f), new Vector2(0.38f, 1.47f), new Vector2(1.18f, 0.99f), new Vector2(2.08f, 0.83f), new Vector2(2.34f, 0.68f) },
                        Tail = -2.27f, RoofBack = -2.02f, RoofFront = 0.38f, Cowl = 1.18f, Hood = 2.20f, Posts = new[] { -0.02f, -1.00f, -1.65f }
                    };
                default:
                    return new CarSpec
                    {
                        Half = 2.55f, HalfW = 0.99f, XFront = 1.70f, XRear = -1.50f, R = 0.34f, Sill = 0.34f, Belt = 1.22f,
                        Top = new[] { new Vector2(-2.55f, 1.95f), new Vector2(-2.53f, 2.05f), new Vector2(-2.45f, 2.18f), new Vector2(-0.6f, 2.24f), new Vector2(1.00f, 2.18f), new Vector2(1.86f, 1.28f), new Vector2(2.40f, 1.05f), new Vector2(2.55f, 0.80f) },
                        Tail = -2.53f, RoofBack = -2.45f, RoofFront = 1.00f, Cowl = 1.86f, Hood = 2.42f, Posts = new[] { 0.80f }, Closed = 0.80f
                    };
            }
        }

        private static float LineAt(Vector2[] l, float x)
        {
            if (x <= l[0].x) return l[0].y;
            for (int i = 1; i < l.Length; i++) if (x <= l[i].x) return Mathf.Lerp(l[i - 1].y, l[i].y, (x - l[i - 1].x) / (l[i].x - l[i - 1].x));
            return l[l.Length - 1].y;
        }

        /// <summary>What happened to one car.</summary>
        private sealed class CarState
        {
            public int Seed;
            public float Sag, Crash, Drop;
            /// <summary>Bonnet: 0 shut and bent, 1 sprung up, 2 gone.</summary>
            public int Bonnet;
            /// <summary>Front and rear door of each side: 0 shut, 1 ajar, 2 gone. Index: side (0 is +z) * 2 + door.</summary>
            public int[] Doors = new int[4];
            /// <summary>Per wheel (front +z, front -z, rear +z, rear -z): 0 bare rim in a puddle of rubber, 1 flat tyre, 2 no tyre.</summary>
            public int[] Wheels = new int[4];
        }

        private static CarState Burn(int seed, CarBody body)
        {
            var r = new DetailRng(seed, 3);
            var c = new CarState { Seed = seed, Sag = r.Range(0.03f, 0.13f), Crash = r.Chance(0.45f) ? r.Range(0.08f, 0.28f) : 0f, Bonnet = r.Int(0, 3) };
            if (body == CarBody.Van) c.Sag *= 0.6f;
            for (int i = 0; i < 4; i++) { float q = r.Next(); c.Doors[i] = q < 0.55f ? 0 : q < 0.82f ? 1 : 2; if (body == CarBody.Van && i % 2 == 1) c.Doors[i] = 0; }
            // at least one door is open or gone
            if (c.Doors[0] + c.Doors[1] + c.Doors[2] + c.Doors[3] == 0) c.Doors[r.Int(0, 2) * 2] = 1;
            for (int i = 0; i < 4; i++) { float q = r.Next(); c.Wheels[i] = q < 0.55f ? 0 : q < 0.82f ? 1 : 2; }
            c.Drop = 0.055f;
            return c;
        }

        private static float Arch(CarSpec p, float x)
        {
            float a = p.R + 0.075f, y = p.Sill;
            foreach (float xa in new[] { p.XFront, p.XRear })
            {
                float d = Mathf.Abs(x - xa);
                if (d < a) y = Mathf.Max(y, p.R - 0.02f + Mathf.Sqrt(a * a - d * d));
            }
            return y;
        }

        private static float WidthAt(CarSpec p, float x)
        {
            float t = Mathf.Clamp01((Mathf.Abs(x) - (p.Half - 0.55f)) / 0.55f);
            return p.HalfW * (1f - 0.13f * t * t);
        }

        private static Vector2[] CarSection(CarSpec p, float x)
        {
            float top = LineAt(p.Top, x), w = WidthAt(p, x), sill = Arch(p, x);
            bool cabin = x > p.Tail - 0.001f && x < p.Cowl + 0.001f;
            float belt = Mathf.Min(p.Belt, top - 0.075f);
            belt = Mathf.Max(belt, sill + 0.06f);
            float mid = Mathf.Clamp(Mathf.Lerp(p.Sill, belt, 0.55f), sill + 0.03f, belt - 0.02f);
            // on the bonnet the top points lie close together, in the cabin they are the panes and the roof
            float open = cabin ? Mathf.Clamp01((top - belt - 0.075f) / 0.2f) : 0f;
            float gy = Mathf.Lerp(Mathf.Lerp(belt, top, 0.55f), top - 0.085f, open), gz = Mathf.Lerp(0.86f, 0.80f, open);
            float ry = Mathf.Lerp(Mathf.Lerp(belt, top, 0.85f), top - 0.022f, open), rz = Mathf.Lerp(0.62f, 0.70f, open);
            return new[] { new Vector2(sill, 0f), new Vector2(sill, w * 0.93f), new Vector2(mid, w), new Vector2(belt, w * 0.955f), new Vector2(gy, w * gz), new Vector2(ry, w * rz), new Vector2(top, 0f) };
        }

        private static readonly int[] s_carKeep = { 4, 4, 2, 4, 4, 3, 4 };

        private static Loft CarLoft(CarSpec p, CarState c, CarBody body)
        {
            var f = new Loft { Keep = s_carKeep, Section = x => CarSection(p, x), InsideTo = 4 };
            foreach (var v in p.Top) f.At(v.x, 4);
            f.At(p.Tail, 4); f.At(p.RoofBack, 4); f.At(p.RoofFront, 4); f.At(p.Cowl, 4); f.At(p.Hood, 2);
            foreach (float x in p.Posts) { f.At(x - 0.045f, 3); f.At(x + 0.045f, 3); }
            foreach (float xa in new[] { p.XFront, p.XRear })
            {
                float a = p.R + 0.075f;
                foreach (float k in new[] { -1f, -0.72f, 0f, 0.72f, 1f }) f.At(Mathf.Clamp(xa + a * k, -p.Half, p.Half), Mathf.Abs(k) == 0.72f ? 2 : 3);
                f.At(Mathf.Clamp(xa - a * 0.92f, -p.Half, p.Half), 1); f.At(Mathf.Clamp(xa + a * 0.92f, -p.Half, p.Half), 1);
                f.At(Mathf.Clamp(xa - a * 0.4f, -p.Half, p.Half), 1); f.At(Mathf.Clamp(xa + a * 0.4f, -p.Half, p.Half), 1);
            }
            float front = p.Cowl - 0.04f, rear = p.Posts[0];
            f.At(front, 3);
            if (body != CarBody.Van) f.At(p.Posts[1] + 0.05f, 2);
            f.Fill(-p.Half, p.Half, 0.45f, 0);
            f.Fill(-p.Half, p.Half, 0.55f, 1);
            f.Fill(-p.Half, p.Half, 1.4f, 2);
            float[] doorFrom = { rear, body == CarBody.Van ? rear : p.Posts[1] + 0.05f }, doorTo = { front, rear };
            f.Cell = (side, x, j, m) =>
            {
                var mat = Burnt(m, c.Seed, j >= 3 ? 0.25f : j == 2 ? -0.05f : -0.25f);
                if (side == 0)
                {
                    bool nose = x > 0f;
                    if (nose) return j <= 2 ? DetailMat.DarkMetal : (DetailMat?)mat;
                    if (body == CarBody.Van) return j >= 1 && j <= 4 ? (DetailMat?)mat : mat;
                    return j <= 2 ? (DetailMat?)mat : null;
                }
                if (j == 0) return DetailMat.DarkMetal;
                bool cabin = x > p.Tail && x < p.Cowl;
                if (j <= 2)
                {
                    int s2 = side > 0 ? 0 : 2;
                    for (int d = 0; d < 2; d++) if (x > doorFrom[d] && x < doorTo[d] && c.Doors[s2 + d] != 0) return null;
                    return mat;
                }
                if (j == 3)
                {
                    if (!cabin || x < p.Closed) return mat;
                    foreach (float post in p.Posts) if (Mathf.Abs(x - post) < 0.046f) return mat;
                    return null;
                }
                // roof side and roof
                if (cabin && (x > p.RoofFront || x < p.RoofBack)) return null;
                if (x > p.Cowl && x < p.Hood && c.Bonnet != 0) return null;
                return mat;
            };
            f.Bend = q =>
            {
                float over = q.y - p.Belt * 0.9f;
                if (over > 0f)
                {
                    float k = Mathf.Clamp01(over / 0.4f), dx = (q.x - (p.RoofFront + p.RoofBack) * 0.5f - 0.2f) / 0.75f;
                    q.y -= c.Sag * k * Mathf.Exp(-dx * dx) * (1f - 0.35f * Mathf.Abs(q.z) / p.HalfW);
                }
                float n = Mathf.Clamp01((q.x - (p.Half - 0.75f)) / 0.75f);
                if (c.Crash > 0f && n > 0f)
                {
                    float kz = 1f - 0.3f * Mathf.Abs(q.z) / p.HalfW + 0.25f * Noise(new Vector3(q.z * 2.4f, q.y * 2f, 0f), c.Seed);
                    q.x -= c.Crash * n * n * Mathf.Clamp(kz, 0.3f, 1.2f);
                    q.y += Noise(q * 5f, c.Seed + 3) * 0.05f * n;
                }
                q = Dents(q, c.Seed, 0.022f);
                q.y -= c.Drop;
                return q;
            };
            return f;
        }

        /// <summary>One wreck at a place: world matrix with x to the nose and y up, 0 on what it stands on.</summary>
        private static void Car(DetailSink s, Matrix4x4 world, CarBody body, int seed, bool onGround)
        {
            var p = Spec(body);
            var c = Burn(seed, body);
            var r = new DetailRng(seed, 9);
            var f = CarLoft(p, c, body);
            s.AtWorld(world);
            s.Begin(DetailMat.Rust, true, 0f, false);
            for (int l = 0; l < s.Levels; l++) if (s.Level(l)) DrawLoft(s, f, l);
            Vector3 B(float x, float y, float z) => f.Bend(new Vector3(x, y, z));

            // the posts of the windscreen and the rear pane, and the frame over the screen
            var paint = Burnt(new Vector3(p.Cowl, 1.3f, 0f), c.Seed, 0.3f);
            s.Mat(paint);
            foreach (int side in new[] { -1, 1 })
            {
                var a0 = CarSection(p, p.Cowl); var a1 = CarSection(p, p.RoofFront);
                Strut(s, B(p.Cowl, a0[3].x, side * a0[3].y), B(p.RoofFront, a1[4].x, side * a1[4].y), 0.075f, 0.05f);
                var b0 = CarSection(p, p.Tail); var b1 = CarSection(p, p.RoofBack);
                if (body != CarBody.Van) Strut(s, B(p.Tail, b0[3].x, side * b0[3].y), B(p.RoofBack, b1[4].x, side * b1[4].y), 0.13f, 0.06f);
                // the B and C posts are bars as well, so they stay where the doors are gone
                foreach (float x in p.Posts)
                {
                    var q = CarSection(p, x);
                    Strut(s, B(x, q[1].x, side * q[1].y * 0.97f), B(x, q[3].x, side * q[3].y * 0.98f), 0.07f, 0.03f);
                    Strut(s, B(x, q[3].x, side * q[3].y), B(x, q[4].x, side * q[4].y), 0.065f, 0.04f);
                }
                // the cant rail and the sill
                var m = CarSection(p, (p.RoofFront + p.RoofBack) * 0.5f);
                Strut(s, B(p.RoofBack, a1[4].x - 0.02f, side * m[4].y), B((p.RoofFront + p.RoofBack) * 0.5f, m[4].x, side * m[4].y), 0.04f, 0.04f);
                Strut(s, B((p.RoofFront + p.RoofBack) * 0.5f, m[4].x, side * m[4].y), B(p.RoofFront, a1[4].x, side * a1[4].y), 0.04f, 0.04f);
                s.Mat(DetailMat.DarkMetal);
                Strut(s, B(p.XRear + p.R + 0.08f, p.Sill + 0.03f, side * p.HalfW * 0.94f), B(p.XFront - p.R - 0.08f, p.Sill + 0.03f, side * p.HalfW * 0.94f), 0.07f, 0.09f);
                s.Mat(paint);
            }

            Doors(s, p, c, f, body);
            Bonnet(s, p, c, f);
            Wheels(s, p, c);
            // what is small or inside is gone further off
            s.Begin(DetailMat.DarkMetal, true, Mid, false);
            Inside(s, p, c, f, body);
            s.Begin(DetailMat.Rust, true, Near, false);
            Ends(s, p, c, f, body);
            if (onGround) Litter(s, p.Half, p.HalfW, seed);
            s.End();
        }

        /// <summary>A square bar with worn edges from a to b.</summary>
        private static void Strut(DetailSink s, Vector3 a, Vector3 b, float wide, float thick)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            DetailKit.Box(s, (a + b) * 0.5f, new Vector3(wide, len, thick), Quaternion.FromToRotation(Vector3.up, d / len), 0f);
        }

        private static void Doors(DetailSink s, CarSpec p, CarState c, Loft f, CarBody body)
        {
            float front = p.Cowl - 0.04f, rear = p.Posts[0];
            for (int k = 0; k < 4; k++)
            {
                int door = k % 2, side = k < 2 ? 1 : -1;
                if (body == CarBody.Van && door == 1) continue;
                float x0 = door == 0 ? rear : p.Posts[1] + 0.05f, x1 = door == 0 ? front : rear;
                if (c.Doors[k] == 0)
                {
                    // shut: the gap round it
                    s.Mat(DetailMat.DarkMetal);
                    var a = CarSection(p, x0 + 0.015f); var b = CarSection(p, x1 - 0.015f);
                    foreach (var (x, q) in new[] { (x0 + 0.015f, a), (x1 - 0.015f, b) })
                    {
                        Seam(s, f.Bend(new Vector3(x, q[1].x + 0.04f, side * (q[1].y + 0.022f))), f.Bend(new Vector3(x, q[2].x, side * (q[2].y + 0.012f))));
                        Seam(s, f.Bend(new Vector3(x, q[2].x, side * (q[2].y + 0.012f))), f.Bend(new Vector3(x, q[3].x - 0.01f, side * (q[3].y + 0.012f))));
                    }
                    // the hole of the handle
                    var m = CarSection(p, x0 + 0.16f);
                    var h = f.Bend(new Vector3(x0 + 0.17f, m[3].x - 0.1f, side * (Mathf.Lerp(m[2].y, m[3].y, 0.7f) + 0.014f)));
                    DetailKit.Box(s, h, new Vector3(0.14f, 0.04f, 0.022f), 0.008f);
                    continue;
                }
                if (c.Doors[k] == 2) continue;
                // ajar: the door swings out on its front edge and hangs a little
                float ang = new DetailRng(c.Seed, 40 + k).Range(24f, 58f);
                var qf = CarSection(p, x1 - 0.02f);
                Vector3 hinge = f.Bend(new Vector3(x1 - 0.02f, qf[1].x, side * qf[3].y));
                Quaternion turn = Quaternion.AngleAxis(side * ang, Vector3.up) * Quaternion.AngleAxis(new DetailRng(c.Seed, 50 + k).Range(-2f, 4f), Vector3.forward);
                Vector3 Swing(Vector3 v) => hinge + turn * (v - hinge);
                var mat = Burnt(hinge + new Vector3(k, 0f, 0f), c.Seed, 0f);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    int n = l == 0 ? 5 : l == 1 ? 3 : 1;
                    Vector3 P(int i, int j)
                    {
                        float x = Mathf.Lerp(x0 + 0.02f, x1 - 0.02f, i / (float)n);
                        var q = CarSection(p, x);
                        // the foot of the door cuts into the arch like the body
                        return Swing(f.Bend(new Vector3(x, q[j].x, side * q[j].y)));
                    }
                    Vector3 face = turn * new Vector3(0f, 0f, side);
                    for (int i = 0; i < n; i++)
                        for (int j = 1; j < 3; j++)
                        {
                            Vector3 a = P(i, j), b = P(i + 1, j), cc = P(i + 1, j + 1), d = P(i, j + 1), nn = Vector3.Cross(cc - a, d - b).normalized;
                            if (Vector3.Dot(nn, face) < 0f) nn = -nn;
                            s.Mat(mat); Quad(s, a, b, cc, d, nn, nn, nn, nn);
                            Vector3 o = nn * -0.045f;
                            s.Mat(DetailMat.DarkMetal); Quad(s, a + o, b + o, cc + o, d + o, -nn, -nn, -nn, -nn);
                        }
                    s.Mat(mat);
                    foreach (int i in new[] { 0, n })
                        for (int j = 1; j < 3; j++)
                        {
                            Vector3 a = P(i, j), b = P(i, j + 1);
                            Rim(s, a, b, face, face, 0.045f, turn * new Vector3(i == 0 ? -1f : 1f, 0f, 0f));
                        }
                    for (int i = 0; i < n; i++)
                    {
                        Rim(s, P(i, 1), P(i + 1, 1), face, face, 0.045f, Vector3.down);
                        Rim(s, P(i, 3), P(i + 1, 3), face, face, 0.045f, Vector3.up);
                    }
                }
                // the window frame of the door
                s.Mat(mat);
                var qa = CarSection(p, x0 + 0.04f); var qb = CarSection(p, x1 - 0.02f);
                float xm = Mathf.Lerp(x0, Mathf.Min(x1, p.RoofFront), 0.99f);
                var qm = CarSection(p, xm);
                Vector3 t0 = Swing(f.Bend(new Vector3(x0 + 0.04f, qa[3].x, side * qa[3].y))), t1 = Swing(f.Bend(new Vector3(x0 + 0.04f, qa[4].x, side * qa[4].y))),
                        t2 = Swing(f.Bend(new Vector3(xm, qm[4].x, side * qm[4].y))), t3 = Swing(f.Bend(new Vector3(x1 - 0.02f, qb[3].x, side * qb[3].y)));
                Strut(s, t0, t1, 0.035f, 0.03f); Strut(s, t1, t2, 0.035f, 0.03f);
                if (door == 0) Strut(s, t2, t3, 0.035f, 0.03f);
                else Strut(s, t2, Swing(f.Bend(new Vector3(x1 - 0.02f, qb[3].x, side * qb[3].y))), 0.035f, 0.03f);
            }
        }

        private static void Seam(DetailSink s, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            for (int l = 0; l < 2; l++) if (s.Level(l)) DetailKit.One(s, l, (a + b) * 0.5f, new Vector3(0.018f, len, 0.022f), Quaternion.FromToRotation(Vector3.up, d / len));
        }

        private static void Bonnet(DetailSink s, CarSpec p, CarState c, Loft f)
        {
            if (c.Bonnet != 1) return;
            var r = new DetailRng(c.Seed, 61);
            float open = r.Range(26f, 52f), kink = r.Range(8f, 22f), len = p.Hood - p.Cowl;
            var q0 = CarSection(p, p.Cowl);
            Vector3 hinge = f.Bend(new Vector3(p.Cowl + 0.02f, q0[6].x - 0.02f, 0f));
            float slope = Mathf.Atan2(LineAt(p.Top, p.Hood) - LineAt(p.Top, p.Cowl), len) * Mathf.Rad2Deg;
            var mat = Burnt(hinge + new Vector3(0.6f, 0.3f, 0f), c.Seed, 0.4f);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int nx = l == 0 ? 8 : l == 1 ? 4 : 2, nz = l == 0 ? 6 : l == 1 ? 4 : 2;
                Vector3 P(int i, int j)
                {
                    float t = i / (float)nx, u = j / (float)nz * 2f - 1f;
                    float a = (open + slope) * Mathf.Deg2Rad, along = t * len * 0.97f;
                    float x = Mathf.Cos(a) * along, y = Mathf.Sin(a) * along;
                    // folded once in the middle
                    float past = Mathf.Max(0f, along - len * 0.55f);
                    y -= past * Mathf.Sin(kink * Mathf.Deg2Rad) * 1.6f; x += past * 0.1f;
                    float z = u * WidthAt(p, p.Cowl + along) * Mathf.Lerp(0.80f, 0.72f, t);
                    y += 0.05f * (1f - u * u) + Noise(new Vector3(t * 4f, u * 3f, 0f), c.Seed + 71) * 0.035f;
                    return hinge + new Vector3(x, y, z);
                }
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        Vector3 a = P(i, j), b = P(i + 1, j), cc = P(i + 1, j + 1), d = P(i, j + 1), n = Vector3.Cross(cc - a, d - b).normalized;
                        if (n.y < 0f) n = -n;
                        s.Mat(mat); Quad(s, a, b, cc, d, n, n, n, n);
                        Vector3 o = Quaternion.AngleAxis(open + slope, Vector3.forward) * new Vector3(0f, -0.035f, 0f);
                        s.Mat(DetailMat.DarkMetal); Quad(s, a + o, b + o, cc + o, d + o, -n, -n, -n, -n);
                        s.Mat(mat);
                        if (j == 0) Rim(s, a, b, n, n, 0.035f, new Vector3(0f, 0f, -1f));
                        if (j == nz - 1) Rim(s, d, cc, n, n, 0.035f, new Vector3(0f, 0f, 1f));
                        if (i == nx - 1) Rim(s, b, cc, n, n, 0.035f, new Vector3(1f, 0f, 0f));
                    }
            }
            // the stay that holds it
            s.Mat(DetailMat.DarkMetal);
            var at = hinge + Quaternion.AngleAxis(open + slope, Vector3.forward) * new Vector3(len * 0.5f, 0f, 0f);
            DetailKit.Rod(s, new Vector3(p.Cowl + len * 0.62f, at.y - 0.4f, p.HalfW * 0.55f), at + new Vector3(0f, 0f, p.HalfW * 0.55f), 0.009f, false, 6);
        }

        private static void Inside(DetailSink s, CarSpec p, CarState c, Loft f, CarBody body)
        {
            float floor = p.Sill - c.Drop, wz = p.HalfW;
            var r = new DetailRng(c.Seed, 80);
            s.Mat(DetailMat.DarkMetal);
            // firewall and dashboard
            DetailKit.Box(s, new Vector3(p.Cowl - 0.02f, (floor + p.Belt - 0.12f) * 0.5f, 0f), new Vector3(0.04f, p.Belt - 0.12f - floor, wz * 1.82f), 0.008f);
            DetailKit.Box(s, new Vector3(p.Cowl - 0.2f, p.Belt - 0.13f - c.Drop, 0f), new Vector3(0.34f, 0.17f, wz * 1.74f), 0.05f);
            float seat = body == CarBody.Van ? p.Posts[0] + 0.3f : p.Posts[0] + 0.28f;
            s.Mat(DetailMat.Rust);
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * wz * 0.43f, base_ = body == CarBody.Van ? floor + 0.34f : floor + 0.14f;
                float back = r.Range(10f, 32f);
                Vector3 foot = new Vector3(seat - 0.2f, base_ + 0.05f, z), up = Quaternion.AngleAxis(back, Vector3.forward) * Vector3.up;
                // tube frames of the seat, the cloth and foam burnt off
                Vector3 a = foot + new Vector3(0f, 0f, -0.2f), b = a + up * 0.58f, d = foot + new Vector3(0f, 0f, 0.2f), e = d + up * 0.58f;
                DetailKit.Tube(s, new[] { a, b, e, d }, 0.018f, 0f, true, 4);
                for (int k = 1; k <= 2; k++) DetailKit.Rod(s, a + up * (k * 0.18f), d + up * (k * 0.18f), 0.009f, false, 4);
                DetailKit.Tube(s, new[] { a, a + new Vector3(0.46f, 0.03f, 0f), d + new Vector3(0.46f, 0.03f, 0f), d }, 0.017f, 0f, false, 4);
                for (int k = 1; k <= 2; k++) DetailKit.Rod(s, a + new Vector3(k * 0.16f, 0f, 0f), d + new Vector3(k * 0.16f, 0f, 0f), 0.009f, false, 4);
                DetailKit.Box(s, new Vector3(seat, (floor + base_) * 0.5f, z), new Vector3(0.4f, Mathf.Max(0.06f, base_ - floor), 0.06f), 0.01f);
            }
            // rear bench springs
            if (body != CarBody.Van)
            {
                float x = p.XRear + 0.16f, y = floor + 0.3f;
                DetailKit.Tube(s, new[] { new Vector3(x, y, -wz * 0.72f), new Vector3(x - 0.14f, y + 0.5f, -wz * 0.66f), new Vector3(x - 0.14f, y + 0.5f, wz * 0.66f), new Vector3(x, y, wz * 0.72f) }, 0.018f, 0f, true, 4);
                for (int k = -2; k <= 2; k++) DetailKit.Rod(s, new Vector3(x, y, k * wz * 0.27f), new Vector3(x - 0.13f, y + 0.49f, k * wz * 0.25f), 0.009f, false, 4);
                s.Mat(DetailMat.DarkMetal);
                DetailKit.Box(s, new Vector3(x + 0.22f, floor + 0.24f, 0f), new Vector3(0.45f, 0.1f, wz * 1.6f), 0.03f);
            }
            // steering wheel without its rubber
            s.Mat(DetailMat.Rust);
            var ring = new Vector3[8];
            Vector3 wheel = new Vector3(p.Cowl - 0.46f, p.Belt - 0.06f - c.Drop, wz * 0.43f), tilt = new Vector3(0.42f, 0.9f, 0f).normalized, across = Vector3.forward, over = Vector3.Cross(tilt, across);
            for (int i = 0; i < ring.Length; i++) { float a = i * Mathf.PI * 2f / ring.Length; ring[i] = wheel + (across * Mathf.Cos(a) + over * Mathf.Sin(a)) * 0.18f; }
            DetailKit.Tube(s, ring, 0.014f, 0.05f, false, 8, true);
            DetailKit.Rod(s, wheel, new Vector3(p.Cowl - 0.2f, p.Belt - 0.14f - c.Drop, wz * 0.43f), 0.022f, true, 4);
            DetailKit.Rod(s, wheel + across * 0.17f, wheel - across * 0.17f, 0.012f, false, 4);
            // engine under an open or missing bonnet
            if (c.Bonnet != 0)
            {
                float x = (p.Cowl + p.Hood) * 0.5f - 0.05f, y = floor + 0.28f;
                s.Mat(DetailMat.DarkMetal);
                DetailKit.Box(s, new Vector3(x, y, -0.08f), new Vector3(0.5f, 0.4f, 0.62f), 0.04f);
                s.Mat(DetailMat.Rust);
                DetailKit.Box(s, new Vector3(x - 0.02f, y + 0.25f, -0.08f), new Vector3(0.24f, 0.11f, 0.56f), 0.045f);
                for (int k = 0; k < 4; k++) DetailKit.Tube(s, new[] { new Vector3(x - 0.08f, y + 0.24f, -0.3f + k * 0.14f), new Vector3(x - 0.24f, y + 0.3f, -0.3f + k * 0.14f), new Vector3(x - 0.3f, y - 0.05f, -0.3f + k * 0.14f) }, 0.026f, 0.08f, false, 6);
                DetailKit.Lathe(s, new Vector3(x + 0.05f, y + 0.1f, wz * 0.52f), Vector3.up, new[] { new Vector2(0f, 0f), new Vector2(0.14f, 0f), new Vector2(0.14f, 0.16f), new Vector2(0.11f, 0.2f), new Vector2(0f, 0.2f) }, 14);
                DetailKit.Box(s, new Vector3(p.Half - 0.3f - c.Crash, y + 0.04f, 0f), new Vector3(0.06f, 0.42f, wz * 1.2f), 0.01f);
                DetailKit.Cable(s, new Vector3(x, y + 0.2f, 0.2f), new Vector3(p.Hood - 0.05f, y + 0.12f, -0.4f), 0.14f, 0.014f, 8);
                for (int side = -1; side <= 1; side += 2) DetailKit.Box(s, new Vector3(x, floor + 0.36f, side * wz * 0.72f), new Vector3(p.Hood - p.Cowl, 0.14f, 0.16f), 0.04f);
            }
        }

        private static void Ends(DetailSink s, CarSpec p, CarState c, Loft f, CarBody body)
        {
            var r = new DetailRng(c.Seed, 90);
            // grille and the holes of the lamps
            float nose = p.Half + 0.004f - 0.0f, y = (p.Top[p.Top.Length - 1].y) - 0.16f;
            s.Mat(DetailMat.DarkMetal);
            for (int k = 0; k < 4; k++) Strut(s, f.Bend(new Vector3(nose, y - k * 0.055f + c.Drop, -0.34f)), f.Bend(new Vector3(nose, y - k * 0.055f + c.Drop, 0.34f)), 0.02f, 0.035f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 at = f.Bend(new Vector3(nose - 0.02f, y - 0.06f + c.Drop, side * p.HalfW * 0.6f));
                s.Mat(DetailMat.Rust);
                DetailKit.Lathe(s, at, Vector3.right, new[] { new Vector2(0.045f, -0.02f), new Vector2(0.075f, 0.015f), new Vector2(0.092f, 0.035f), new Vector2(0.1f, 0.01f), new Vector2(0.1f, -0.03f) }, 14);
                s.Mat(DetailMat.DarkMetal);
                DetailKit.Drum(s, at - new Vector3(0.035f, 0f, 0f), Vector3.right, 0.055f, 0.02f, 0f, 12, false);
                // rear lamps
                float ry = p.Top[0].y - (body == CarBody.Van ? 0.75f : 0.1f);
                var back = f.Bend(new Vector3(-p.Half - 0.005f, ry, side * p.HalfW * 0.68f));
                DetailKit.Box(s, back, new Vector3(0.03f, body == CarBody.Van ? 0.4f : 0.15f, 0.13f), 0.01f);
            }
            // bumpers: the plastic burnt away, the bar behind it left, one end down
            s.Mat(DetailMat.Rust);
            for (int e = 0; e < 2; e++)
            {
                float x = e == 0 ? p.Half + 0.07f - c.Crash : -p.Half - 0.06f, by = p.Sill + 0.17f - c.Drop;
                if (e == 1 && r.Chance(0.3f)) continue;
                float droop = r.Chance(0.5f) ? r.Range(0.1f, 0.28f) : 0f;
                int down = r.Chance(0.5f) ? 1 : -1;
                float w = WidthAt(p, p.Half) * 0.99f, dir = e == 0 ? -1f : 1f;
                var path = new[]
                {
                    new Vector3(x + dir * 0.24f, by - (down < 0 ? droop : 0f), -w), new Vector3(x, by - (down < 0 ? droop * 0.9f : 0f), -w * 0.78f),
                    new Vector3(x - dir * 0.02f, by - droop * 0.4f, 0f), new Vector3(x, by - (down > 0 ? droop * 0.9f : 0f), w * 0.78f), new Vector3(x + dir * 0.24f, by - (down > 0 ? droop : 0f), w)
                };
                DetailKit.Sweep(s, DetailSection.Box(0.05f, 0.11f), path, Vector3.up);
            }
            // exhaust
            s.Mat(DetailMat.DarkMetal);
            DetailKit.Tube(s, new[] { new Vector3(p.XRear + 0.45f, p.Sill - c.Drop - 0.02f, -0.45f), new Vector3(p.XRear - 0.3f, p.Sill - c.Drop - 0.03f, -0.5f), new Vector3(-p.Half - 0.02f, p.Sill - c.Drop - 0.06f, -0.52f) }, 0.028f, 0f, false, 4);
            if (body == CarBody.Van)
            {
                // rear doors: the middle gap, hinges and a locking bar
                float x = -p.Half - 0.008f;
                Seam(s, new Vector3(x, p.Sill, 0f), new Vector3(x, 1.96f, 0f));
                s.Mat(DetailMat.Rust);
                for (int side = -1; side <= 1; side += 2)
                {
                    foreach (float hy in new[] { 0.62f, 1.45f }) DetailKit.Box(s, new Vector3(x, hy, side * p.HalfW * 0.84f), new Vector3(0.035f, 0.1f, 0.16f), 0.01f);
                    DetailKit.Rod(s, new Vector3(x - 0.02f, 0.5f, side * 0.16f), new Vector3(x - 0.02f, 1.85f, side * 0.17f), 0.012f, true, 5);
                }
                // the ribs of the load side and the sliding door rail
                for (int side = -1; side <= 1; side += 2)
                {
                    s.Mat(DetailMat.DarkMetal);
                    DetailKit.Box(s, new Vector3(-1.2f, 1.08f, side * (p.HalfW + 0.008f)), new Vector3(1.8f, 0.035f, 0.025f), 0.006f);
                    foreach (float sx in new[] { -0.55f, 0.55f }) Seam(s, f.Bend(new Vector3(sx, p.Sill + 0.06f, side * (p.HalfW + 0.012f))), f.Bend(new Vector3(sx, 1.2f, side * (p.HalfW + 0.004f))));
                }
            }
        }

        private static void Wheels(DetailSink s, CarSpec p, CarState c)
        {
            for (int k = 0; k < 4; k++)
            {
                float x = k < 2 ? p.XFront : p.XRear, side = k % 2 == 0 ? 1f : -1f, z = side * (p.HalfW - 0.14f);
                var r = new DetailRng(c.Seed, 100 + k);
                Wheel(s, new Vector3(x, 0f, z), side, p.R, c.Wheels[k], r.Range(-7f, 7f) * (k < 2 ? 3f : 0.4f), c.Seed + k);
            }
        }

        /// <summary>A wheel at (x, ground, z), its outer face to side. 0: bare rim in a puddle of rubber, 1: flat burnt tyre, 2: rim.</summary>
        private static void Wheel(DetailSink s, Vector3 at, float side, float radius, int state, float steer, int seed)
        {
            float rim = radius * 0.68f, y = state == 1 ? radius * 0.86f : rim;
            Vector3 c = at + new Vector3(0f, y, 0f), axis = Quaternion.AngleAxis(steer, Vector3.up) * new Vector3(0f, 0f, side);
            var r = new DetailRng(seed, 5);
            s.Mat(DetailMat.Rust);
            DetailKit.Lathe(s, c, axis, new[]
            {
                new Vector2(0f, 0.075f), new Vector2(rim * 0.3f, 0.05f), new Vector2(rim * 0.45f, 0.012f), new Vector2(rim * 0.76f, 0.015f), new Vector2(rim * 0.93f, 0.085f),
                new Vector2(rim, 0.09f), new Vector2(rim * 0.87f, 0.03f), new Vector2(rim * 0.87f, -0.07f), new Vector2(rim * 0.98f, -0.1f), new Vector2(0f, -0.08f)
            }, 14);
            var q = Quaternion.LookRotation(axis, Vector3.up);
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 5; i++)
            {
                float a = (i + r.Next() * 0.05f) * Mathf.PI * 0.4f + 0.3f;
                Vector3 hole = c + q * new Vector3(Mathf.Cos(a) * rim * 0.52f, Mathf.Sin(a) * rim * 0.52f, 0.02f);
                Vector3 u = q * new Vector3(Mathf.Cos(a) * rim * 0.19f, Mathf.Sin(a) * rim * 0.19f, 0f), v = q * new Vector3(-Mathf.Sin(a) * rim * 0.12f, Mathf.Cos(a) * rim * 0.12f, 0f), o = axis * 0.01f;
                for (int l = 0; l < 3; l++) if (s.Level(l)) s.Quad(hole - u + o, hole - v + o, hole + u + o, hole + v + o, axis);
            }
            if (state == 1) Tyre(s, c, q, rim * 0.95f, radius, at.y, seed);
            if (state == 0)
            {
                Puddle(s, at + new Vector3(0f, 0.012f, side * 0.02f), radius * 1.35f, radius * 0.8f, seed, DetailMat.Rubber);
                // the steel cords of the tyre, a few loops left round the rim
                s.Mat(DetailMat.DarkMetal);
                var loop = new Vector3[9];
                for (int i = 0; i < loop.Length; i++)
                {
                    float a = i * Mathf.PI * 2f / loop.Length, rr = radius * r.Range(0.86f, 1.12f);
                    loop[i] = c + q * new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, r.Range(-0.07f, 0.06f));
                    loop[i].y = Mathf.Max(loop[i].y, at.y + 0.015f);
                }
                DetailKit.Tube(s, loop, 0.006f, 0.06f, false, 4, true);
            }
        }

        /// <summary>A sagging burnt tyre: flat and wide where it rests on the ground.</summary>
        private static void Tyre(DetailSink s, Vector3 c, Quaternion q, float inner, float outer, float ground, int seed, float wide = 1f)
        {
            Vector2[] sec = { new Vector2(inner, 0.075f), new Vector2(Mathf.Lerp(inner, outer, 0.45f), 0.115f), new Vector2(outer * 0.97f, 0.09f), new Vector2(outer, 0.04f), new Vector2(outer, -0.04f), new Vector2(outer * 0.97f, -0.09f), new Vector2(Mathf.Lerp(inner, outer, 0.45f), -0.115f), new Vector2(inner, -0.075f), new Vector2(inner, 0.075f) };
            s.Mat(DetailMat.Rubber);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int n = l == 0 ? 18 : l == 1 ? 12 : l == 2 ? 9 : 7, step = l >= 1 ? 2 : 1;
                var use = new List<Vector2>();
                for (int j = 0; j < sec.Length; j += step) use.Add(sec[j]);
                if ((use[use.Count - 1] - sec[sec.Length - 1]).sqrMagnitude > 1e-8f) use.Add(sec[sec.Length - 1]);
                Vector3 P(int i, int j)
                {
                    float a = (i % n) * Mathf.PI * 2f / n, rr = use[j].x * (1f + (use[j].x > inner * 1.02f ? Noise(new Vector3(Mathf.Cos(a) * 3f, Mathf.Sin(a) * 3f, 0f), seed) * 0.035f : 0f));
                    float z = use[j].y * wide;
                    Vector3 v = c + q * new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, z);
                    if (v.y < ground + 0.012f) { float under = ground + 0.012f - v.y; v.y = ground + 0.012f; v += q * new Vector3(0f, 0f, Mathf.Sign(z) * under * 0.9f); }
                    return v;
                }
                Vector3 N(int i, int j)
                {
                    float a = (i % n) * Mathf.PI * 2f / n;
                    int j0 = Math.Max(0, j - 1), j1 = Math.Min(use.Count - 1, j + 1);
                    Vector2 t = use[j1] - use[j0];
                    // across the section, to the outside
                    float nr = -t.y, nz = t.x;
                    if (nr * (use[j].x - (inner + outer) * 0.5f) + nz * use[j].y < -1e-6f) { nr = -nr; nz = -nz; }
                    return q * new Vector3(Mathf.Cos(a) * nr, Mathf.Sin(a) * nr, nz);
                }
                for (int i = 0; i < n; i++)
                    for (int j = 0; j + 1 < use.Count; j++)
                        Quad(s, P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), N(i, j), N(i + 1, j), N(i + 1, j + 1), N(i, j + 1));
            }
        }

        /// <summary>A flat irregular patch on the ground.</summary>
        private static void Puddle(DetailSink s, Vector3 c, float rx, float rz, int seed, DetailMat mat)
        {
            s.Mat(mat);
            for (int l = 0; l < s.Levels - 1; l++)
            {
                if (!s.Level(l)) continue;
                int n = l == 0 ? 18 : l == 1 ? 12 : 8;
                var r = new DetailRng(seed, 17);
                var rad = new float[18];
                for (int i = 0; i < 18; i++) rad[i] = r.Range(0.72f, 1.12f);
                Vector3 P(int i) { int k = (i % n) * 18 / n; float a = (i % n) * Mathf.PI * 2f / n; return c + new Vector3(Mathf.Cos(a) * rx * rad[k], 0f, Mathf.Sin(a) * rz * rad[k]); }
                for (int i = 0; i < n; i++) s.Tri(c + new Vector3(0f, 0.006f, 0f), P(i), P(i + 1), Vector3.up);
            }
        }

        /// <summary>Soot on the ground under a wreck, glass crumbs and small fallen parts round it.</summary>
        private static void Litter(DetailSink s, float half, float halfW, int seed)
        {
            var r = new DetailRng(seed, 33);
            Puddle(s, new Vector3(0f, 0.004f, 0f), half * 0.95f, halfW * 1.02f, seed + 1, DetailMat.DarkMetal);
            if (!s.Level(0)) return;
            s.Mat(DetailMat.Glass);
            for (int i = 0; i < 44; i++)
            {
                int side = r.Chance(0.5f) ? 1 : -1;
                var c = new Vector3(r.Range(-half, half * 0.7f) + r.Bell() * 0.3f, r.Range(0.008f, 0.018f), side * (halfW + Mathf.Abs(r.Bell()) * 0.8f));
                float a = r.Range(0f, 6.28f), size = r.Range(0.018f, 0.05f);
                Vector3 u = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * size, v = new Vector3(-u.z, r.Range(-0.4f, 0.4f) * size, u.x);
                s.Tri(c - u, c + u * 0.6f + v * 0.3f, c + v, Vector3.up);
            }
            s.Mat(DetailMat.Rust);
            for (int i = 0; i < 5; i++)
            {
                var c = new Vector3(r.Range(-half - 0.6f, half + 0.6f), 0.02f, (r.Chance(0.5f) ? 1f : -1f) * (halfW + r.Range(0.05f, 0.8f)));
                DetailKit.One(s, 0, c, new Vector3(r.Range(0.08f, 0.3f), r.Range(0.008f, 0.03f), r.Range(0.04f, 0.14f)), Quaternion.Euler(r.Range(-8f, 8f), r.Range(0f, 180f), r.Range(-8f, 8f)));
            }
        }
    }
}
