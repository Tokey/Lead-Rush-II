using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// What the cable spool of the pack lacks: rods between its outer nuts, a leftover of cable on the bare core with a loose end, and two
    /// wooden chocks. An add on only: the pack mesh stays and nothing covers its faces. Axle along x.
    /// </summary>
    internal sealed partial class DetailCrates
    {
        private static bool Spool(DetailHost h) => h.Kind == HostKind.Other && h.Name.StartsWith("SM_Cablespool", System.StringComparison.Ordinal)
            && h.Size.x < h.Size.y && h.Size.x < h.Size.z;

        // inner face of a flange, radius of the core, pitch and radius of the cable
        private const float Inner = 0.444f, CoreR = 0.286f, Pitch = 0.040f, Wire0 = 0.019f, RodAt = 0.270f;

        private static void SpoolOn(DetailHost h, DetailSink s)
        {
            var r = new DetailRng(h.Seed, 7);
            float ground = -h.Size.y * 0.5f;
            Rods(h, s);

            if (r.Chance(0.8f))
            {
                float side = r.Chance(0.5f) ? -1f : 1f, sz = r.Chance(0.5f) ? -1f : 1f;
                int turns = r.Int(7, 11), over = r.Chance(0.4f) ? r.Int(3, 5) : 0;
                over = Mathf.Min(over, 13 - turns);
                // the last turn runs downward where the loose end leaves it
                float way = -sz, leaves = Mathf.Atan2(-0.150f, sz * 0.272f), x0 = side * 0.4230f;
                s.Begin(DetailMat.Rubber);
                Coil(s, h.Seed, x0, -side, turns, 0.311f, CoreR, leaves, way, true);
                if (over >= 2) Coil(s, h.Seed + 1, x0 - side * Pitch * 0.5f, -side, over, 0.344f, 0.316f, r.Range(0f, 6.28f), way, false);
                if (r.Chance(0.7f))
                {
                    float last = x0 - side * Pitch * turns, d = -side, end = r.Range(-0.05f, 0.05f);
                    Vector3 P(float along, float y, float z) => new Vector3(Mathf.Clamp(last + d * along, -0.42f, 0.42f), y, sz * z);
                    float lie = ground + Wire0;
                    DetailKit.Tube(s, new[] { P(0f, -0.150f, 0.272f), P(0.015f, -0.310f, 0.335f), P(0.03f, -0.500f, 0.360f), P(0.055f, lie + 0.040f, 0.405f), P(0.11f, lie, 0.480f),
                        P(0.21f, lie, 0.530f), P(0.29f + end, lie, 0.490f), P(0.31f + end, lie, 0.410f) }, Wire0, 0.07f, true, 6);
                }
                s.End();
            }

            Chocks(h, s, r.Chance(0.5f) ? 1f : -1f, r.Chance(0.25f) ? r.Int(0, 1) * 2 - 1 : 0, ground);
        }

        // the four rods that hold the outer nuts of both flanges together, with a square washer and a nut inside each flange
        private static void Rods(DetailHost h, DetailSink s)
        {
            s.Begin(DetailMat.Rust);
            for (int i = 0; i < 4; i++)
            {
                float y = ((i & 1) * 2 - 1) * RodAt, z = ((i >> 1) * 2 - 1) * RodAt;
                DetailKit.Rod(s, new Vector3(-Inner - 0.002f, y, z), new Vector3(Inner + 0.002f, y, z), 0.010f, false, 8);
            }
            s.End();
            var r = new DetailRng(h.Seed, 8);
            s.Begin(DetailMat.Rust, endsAt: 18f);
            for (int i = 0; i < 8; i++)
            {
                float x = (i >> 2) * 2 - 1, y = ((i & 1) * 2 - 1) * RodAt, z = (((i >> 1) & 1) * 2 - 1) * RodAt;
                DetailKit.Box(s, new Vector3(x * (Inner - 0.0025f), y, z), new Vector3(0.005f, 0.062f, 0.062f), Quaternion.Euler(r.Range(-14f, 14f), 0f, 0f), 0f, x > 0f ? Faces.Right : Faces.Left);
                DetailKit.Bolt(s, new Vector3(x * (Inner - 0.005f), y, z), new Vector3(-x, 0f, 0f), 0.022f, false, 0f, r.Range(0f, 1f));
            }
            s.End();
        }

        // Turns lying side by side, as one skin over the outer half of the cable: theta goes round the axle, x moves one pitch each turn.
        // Far away it is a plain sleeve.
        private static void Coil(DetailSink s, int seed, float x0, float d, int turns, float radius, float floor, float endAt, float way, bool tail)
        {
            var r = new DetailRng(seed, 31);
            var shift = new float[turns + 1]; var lift = new float[turns + 1];
            for (int i = 0; i <= turns; i++) { shift[i] = r.Bell() * 0.0016f; lift[i] = r.Range(0f, 0.003f); }
            // across one turn: x from the middle of the cable, height from its axis, and the normal
            Vector4[] near = { new Vector4(-0.0222f, -0.006f, -0.93f, 0.37f), new Vector4(-0.0140f, 0.0130f, -0.70f, 0.71f), new Vector4(0f, Wire0, 0f, 1f), new Vector4(0.0140f, 0.0130f, 0.70f, 0.71f), new Vector4(0.0222f, -0.006f, 0.93f, 0.37f) };
            Vector4[] mid = { near[0], new Vector4(0f, Wire0, 0f, 1f), near[4] };
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || l > 3) continue;
                if (l > 1) { Sleeve(s, x0 - d * 0.02f, x0 + d * (Pitch * turns + 0.012f), radius + 0.014f, floor, l == 2 ? 10 : 8); continue; }
                var p = l == 0 ? near : mid;
                int per = l == 0 ? 14 : 10, n = per * turns, m = p.Length;
                var last = new int[m]; var now = new int[m];
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)per, th = endAt - way * (turns - t) * 2f * Mathf.PI;
                    int i = Mathf.Min((int)t, turns - 1);
                    float x = x0 + d * Pitch * t + Mathf.Lerp(shift[i], shift[i + 1], t - i), rc = radius + Mathf.Lerp(lift[i], lift[i + 1], t - i);
                    if (k == n && tail) { x = x0 + d * Pitch * t; rc = radius; }
                    Vector3 out_ = new Vector3(0f, Mathf.Sin(th), Mathf.Cos(th));
                    for (int j = 0; j < m; j++)
                        now[j] = s.V(new Vector3(x + p[j].x, 0f, 0f) + out_ * (rc + p[j].y), new Vector3(p[j].z, 0f, 0f) + out_ * p[j].w, new Vector2(th * rc, p[j].x));
                    if (k > 0) for (int j = 0; j + 1 < m; j++) s.Q(last[j], last[j + 1], now[j + 1], now[j]);
                    var swap = last; last = now; now = swap;

                    // the two open sides of the winding go down to what it lies on
                    if (k < per) Skirt(k, -d);
                    if (k >= n - per && k < n) Skirt(k, d);
                    if (k == 0 || k == n)
                    {
                        Vector3 face = new Vector3(0f, Mathf.Cos(th), -Mathf.Sin(th)) * (way * (k == 0 ? -1f : 1f));
                        Vector3 At(int j) => new Vector3(x + p[j].x, 0f, 0f) + out_ * (rc + p[j].y);
                        Vector3 foot = new Vector3(x, 0f, 0f) + out_ * floor;
                        for (int j = 0; j + 1 < m; j++) s.Tri(foot, At(j), At(j + 1), face);
                        s.Tri(foot, At(0), new Vector3(x + p[0].x, 0f, 0f) + out_ * floor, face);
                        s.Tri(foot, At(m - 1), new Vector3(x + p[m - 1].x, 0f, 0f) + out_ * floor, face);
                    }
                }

                void Skirt(int k, float toward)
                {
                    int edge = toward < 0f ? 0 : m - 1;
                    Vector3 a = default, b = default;
                    for (int e = 0; e < 2; e++)
                    {
                        float t = (k + e) / (float)per, th = endAt - way * (turns - t) * 2f * Mathf.PI;
                        int i = Mathf.Min((int)t, turns - 1);
                        float x = x0 + d * Pitch * t + Mathf.Lerp(shift[i], shift[i + 1], t - i), rc = radius + Mathf.Lerp(lift[i], lift[i + 1], t - i);
                        if (k + e == n && tail) { x = x0 + d * Pitch * t; rc = radius; }
                        var v = new Vector3(x + p[edge].x, Mathf.Sin(th) * (rc + p[edge].y), Mathf.Cos(th) * (rc + p[edge].y));
                        if (e == 0) a = v; else b = v;
                    }
                    Vector3 down(Vector3 v) { var o = new Vector2(v.y, v.z).normalized * floor; return new Vector3(v.x, o.x, o.y); }
                    s.Quad(a, b, down(b), down(a), new Vector3(toward, 0f, 0f));
                }
            }
        }

        private static void Sleeve(DetailSink s, float from, float to, float radius, float floor, int sides)
        {
            float toward = Mathf.Sign(to - from);
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2f / sides, b = (k + 1) * Mathf.PI * 2f / sides;
                Vector3 u = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a)), v = new Vector3(0f, Mathf.Sin(b), Mathf.Cos(b)), e0 = Vector3.right * from, e1 = Vector3.right * to;
                s.Q(s.V(e0 + u * radius, u, new Vector2(a * radius, 0f)), s.V(e1 + u * radius, u, new Vector2(a * radius, to - from)),
                    s.V(e1 + v * radius, v, new Vector2(b * radius, to - from)), s.V(e0 + v * radius, v, new Vector2(b * radius, 0f)));
                s.Quad(e1 + u * radius, e1 + v * radius, e1 + v * floor, e1 + u * floor, new Vector3(toward, 0f, 0f));
            }
        }

        // a wedge under each flange, on one side; its slope touches the disc at 25 degrees
        private static void Chocks(DetailHost h, DetailSink s, float cz, int missing, float ground)
        {
            var r = new DetailRng(h.Seed, 9);
            for (int side = -1; side <= 1; side += 2)
            {
                if (side == missing) continue;
                const float half = 0.098f, high = 0.091f, wide = 0.055f;
                float yaw = r.Range(-5f, 5f);
                Quaternion q = Quaternion.Euler(0f, yaw + (cz > 0f ? 0f : 180f), 0f);
                Vector3 c = new Vector3(side * 0.4890f, ground, cz * (0.262f + 0.004f));
                // local: z from the thin edge to the thick end, the thin edge toward the spool
                Vector3 a0 = new Vector3(-wide, 0f, -half), a1 = new Vector3(wide, 0f, -half), b0 = new Vector3(-wide, 0f, half), b1 = new Vector3(wide, 0f, half);
                Vector3 t0 = new Vector3(-wide, high, half), t1 = new Vector3(wide, high, half);
                Vector3 slope = new Vector3(0f, half * 2f, -high).normalized;
                s.Begin(DetailMat.Wood);
                for (int l = 0; l < s.Levels && l < 4; l++)
                {
                    if (!s.Level(l)) continue;
                    DetailKit.Grain(s, h.Seed + side, 0.11f, 0.11f, 0.09f, false);
                    int V(Vector3 p, Vector3 n, float u, float v) => s.V(c + q * p, q * n, new Vector2(u, v));
                    s.Q(V(a0, slope, a0.x, -half), V(a1, slope, a1.x, -half), V(t1, slope, t1.x, half), V(t0, slope, t0.x, half));
                    s.Q(V(b0, Vector3.forward, b0.x, 0f), V(b1, Vector3.forward, b1.x, 0f), V(t1, Vector3.forward, t1.x, high), V(t0, Vector3.forward, t0.x, high));
                    s.T(V(a0, Vector3.left, -half, 0f), V(b0, Vector3.left, half, 0f), V(t0, Vector3.left, half, high));
                    s.T(V(a1, Vector3.right, -half, 0f), V(b1, Vector3.right, half, 0f), V(t1, Vector3.right, half, high));
                }
                s.Mat(DetailMat.Rust);
                if (s.Level(0))
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Vector3 at = new Vector3(i * 0.026f + r.Range(-0.008f, 0.008f), high * 0.72f + r.Range(-0.006f, 0.006f), 0f);
                        at.z = -half + at.y / high * half * 2f;
                        DetailWood.Nail(s, c + q * at, q * Quaternion.LookRotation(slope, Vector3.forward), 0.012f);
                    }
                s.End();
            }
        }
    }
}
