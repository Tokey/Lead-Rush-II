using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>The broken railway bridge: stone abutments, riveted girders, a plank deck with bent rails, trestle piers in the river,
    /// the fallen middle and what hangs from the torn ends. The walkable ways are those of the first draft.</summary>
    internal sealed partial class Ruin
    {
        private const float By = JunglePlan.BridgeY;

        public void Bridge()
        {
            Rng = C.Rng("bridge");
            K.World();
            foreach (float x in new[] { -11.8f, 11.4f }) Abutment(x);
            Ramp(new Vector3(-17.8f, Ground(-17.8f, 0f), 0f), new Vector3(-13.8f, By, 0f), 4.8f);
            Ramp(new Vector3(17.2f, Ground(17.2f, 0f), 0f), new Vector3(13.4f, By, 0f), 4.8f);

            Solid("Deck_W", new Vector3(-7f, By - 0.25f, 0f), new Vector3(5.8f, 0.5f, 5.6f), SurfaceType.Wood);
            Solid("Deck_E", new Vector3(7.4f, By - 0.25f, 0f), new Vector3(4.8f, 0.5f, 5.6f), SurfaceType.Wood);
            Deck(-9.65f, -4.1f, 5.6f);
            Deck(5.0f, 9.65f, 5.6f);
            foreach (float z in new[] { -2.55f, -0.95f, 0.95f, 2.55f })
            {
                Girder(new Vector3(-9.8f, By - 0.33f, z), new Vector3(-4.1f - F(0f, 0.3f), By - 0.33f, z), 0.4f);
                Girder(new Vector3(9.6f, By - 0.33f, z), new Vector3(5.0f + F(0f, 0.3f), By - 0.33f, z), 0.4f);
            }
            // rails: flat on what stands, torn up and down at the break
            foreach (float z in new[] { -0.75f, 0.75f })
            {
                Rail(new Vector3(-13.6f, By + 0.04f, z), new Vector3(-4.6f, By + 0.04f, z), new Vector3(-3.3f, By - 0.25f, z * 1.25f), new Vector3(-2.5f, By - 1.2f, z * 1.7f));
                Rail(new Vector3(13.3f, By + 0.04f, z), new Vector3(5.4f, By + 0.04f, z), new Vector3(4.2f, By + 0.3f, z * 1.15f), new Vector3(3.2f, By + 0.15f + z * 0.3f, z * 2f));
            }

            // the fallen middle
            var tilt = Quaternion.Euler(0f, 0f, -20.5f);
            var mid = new Vector3(-0.6f, 0.78f, 0f);
            Solid("Deck_Fallen", mid, new Vector3(8.5f, 0.45f, 4.6f), tilt, SurfaceType.Wood);
            K.Space(mid, tilt);
            float a = -4.25f;
            while (a < 4.2f)
            {
                float w = F(0.22f, 0.3f);
                K.Use(Chance(0.35f) ? RM.Wood : RM.WoodDark);
                Block(new Vector3(a + w * 0.5f, 0.165f, F(-0.06f, 0.06f)), new Vector3(w - 0.025f, 0.11f, 4.6f + F(-0.1f, 0.25f)), Quaternion.Euler(0f, F(-1.5f, 1.5f), F(-1f, 1f)), 0.012f, 0.2f);
                a += w;
            }
            foreach (float z in new[] { -2.05f, -0.75f, 0.75f, 2.05f }) Girder(new Vector3(-4.2f, -0.05f, z), new Vector3(4.2f, -0.05f, z), 0.3f);
            foreach (float z in new[] { -0.75f, 0.75f })
            {
                Rail(new Vector3(-4.1f, 0.27f, z), new Vector3(0.6f, 0.27f, z), new Vector3(2.6f, 0.5f, z * 1.3f), new Vector3(3.5f, 1.1f, z * 1.9f));
            }
            K.World();

            // the low cover along the edges: riveted box girders
            PlateGirder(-7.4f, -2.5f, 4.8f);
            PlateGirder(-6.8f, 2.5f, 3.6f);
            PlateGirder(7.4f, -2.5f, 4.2f);
            PlateGirder(7.8f, 2.5f, 3.2f);

            Pier(-5.0f, true);
            Pier(5.6f, true);
            Pier(1.3f, false);
            TornTruss();

            // hanging wires and straps
            K.Use(RM.Iron, true);
            K.Cable(new Vector3(-4.2f, By + 1.0f, -2.5f), new Vector3(0.6f, -0.4f, -4.1f), 0.6f, 0.022f);
            K.Cable(new Vector3(-4.3f, By + 0.9f, 2.6f), new Vector3(-1.4f, -0.5f, 3.4f), 0.35f, 0.022f);
            K.Cable(new Vector3(5.1f, By + 1.0f, -2.5f), new Vector3(1.8f, -0.45f, -3.2f), 0.9f, 0.022f);
            K.Cable(new Vector3(-9.6f, By + 1.05f, -2.5f), new Vector3(-4.6f, By + 1.05f, -2.5f), 0.55f, 0.012f);
            K.Cable(new Vector3(5.2f, By - 0.5f, 2.0f), new Vector3(4.4f, -0.5f, 0.6f), 0.1f, 0.018f);

            // a sandbagged post at each bridgehead and what was dropped there
            Sandbags(new Vector3(-12.6f, By, -2.0f), 90f, 2.6f, 4);
            Sandbags(new Vector3(12.4f, By, 2.0f), -90f, 2.6f, 4);
            AmmoTin(new Vector3(-12f, By, -2.7f), 40f);
            AmmoTin(new Vector3(-11.7f, By, -2.5f), 70f, true);
            Jerrycan(new Vector3(11.8f, By, 3.0f), 15f);
            Litter(new Vector3(-11.6f, By + 0.005f, -1.8f), 1.3f, 16);
            Litter(new Vector3(11.4f, By + 0.005f, 1.7f), 1.3f, 14);
            Crate(new Vector3(-10.4f, By, 3.0f), 8f, new Vector3(0.85f, 0.6f, 0.65f));
        }

        private void Abutment(float x)
        {
            const float W = 4.4f, D = 7.2f, H = 3.0f;
            Solid("Abutment", new Vector3(x, By - H * 0.5f, 0f), new Vector3(W, H, D), SurfaceType.Concrete);
            Masonry(new Vector3(x - W * 0.5f, By - H, -D * 0.5f), Vector3.right, Vector3.back, W, H);
            Masonry(new Vector3(x + W * 0.5f, By - H, D * 0.5f), Vector3.left, Vector3.forward, W, H);
            Masonry(new Vector3(x - W * 0.5f, By - H, D * 0.5f), Vector3.back, Vector3.left, D, H);
            Masonry(new Vector3(x + W * 0.5f, By - H, -D * 0.5f), Vector3.forward, Vector3.right, D, H);
            // flags on top
            for (float z = -D * 0.5f; z < D * 0.5f - 0.1f; z += 0.9f)
                for (float u = -W * 0.5f; u < W * 0.5f - 0.1f; u += 1.1f)
                {
                    K.Use(Chance(0.35f) ? RM.StoneDark : RM.Stone);
                    Block(new Vector3(x + u + 0.55f, By - 0.09f + F(-0.006f, 0.008f), z + 0.45f), new Vector3(1.075f, 0.18f, 0.875f), Yaw(F(-1f, 1f)), 0.02f, 0.2f);
                    if (Chance(0.12f)) Moss(new Vector3(x + u, By + 0.005f, z + F(0f, 0.9f)), Vector3.up, F(0.15f, 0.35f), F(0.1f, 0.25f));
                }
        }

        // a face of dressed stones, courses of 0.5 m
        private void Masonry(Vector3 foot, Vector3 along, Vector3 outN, float len, float height)
        {
            var q = Quaternion.LookRotation(outN, Vector3.up);
            int courses = Mathf.RoundToInt(height / 0.5f);
            float ch = height / courses;
            for (int c = 0; c < courses; c++)
            {
                float a = 0f;
                while (a < len - 0.02f)
                {
                    float w = F(0.55f, 1.25f);
                    if (len - a - w < 0.4f) w = len - a;
                    Vector3 p = foot + along * (a + w * 0.5f) + Vector3.up * (ch * (c + 0.5f));
                    a += w;
                    if (p.y + ch < Ground(p.x, p.z)) continue;
                    bool low = p.y < Ground(p.x, p.z) + 0.6f;
                    K.Use(low || Chance(0.25f) ? RM.StoneDark : RM.Stone);
                    Block(p - outN * (0.14f - F(-0.015f, 0.04f)), new Vector3(w - 0.02f, ch - 0.02f, 0.32f), q * Yaw(F(-0.8f, 0.8f)), 0.035f, 0.2f);
                    if (low && Chance(0.5f)) Moss(p + outN * 0.045f, outN, F(0.2f, 0.5f), F(0.12f, 0.25f));
                    if (c == courses - 2 && Chance(0.18f)) Burst(p + outN * 0.045f, outN, 0.4f, 5);
                }
            }
        }

        // planks on the slope, timber curbs, stone under the sides
        private void Ramp(Vector3 foot, Vector3 head, float width)
        {
            Vector3 run = head - foot, flat = new Vector3(run.x, 0f, run.z);
            Vector3 fwd = flat.normalized, right = Vector3.Cross(Vector3.up, fwd);
            var slope = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, right).normalized);
            Solid("Ramp", (foot + head) * 0.5f - slope * Vector3.up * 0.16f, new Vector3(width, 0.32f, run.magnitude), slope, SurfaceType.Wood);
            for (int i = 1; i < 4; i++)
            {
                float h = run.y * i * 0.25f - 0.2f;
                if (h > 0.15f) Solid("Ramp_Fill", foot + flat * (i * 0.25f + 0.125f) + Vector3.up * (h * 0.5f - 0.1f), new Vector3(width, h + 0.2f, flat.magnitude * 0.25f), Quaternion.LookRotation(fwd), SurfaceType.Concrete);
            }
            float len = run.magnitude, a = 0f;
            while (a < len - 0.05f)
            {
                float w = Mathf.Min(F(0.22f, 0.32f), len - a);
                K.Use(Chance(0.4f) ? RM.Wood : RM.WoodDark);
                Vector3 p = foot + run.normalized * (a + w * 0.5f) - slope * Vector3.up * 0.045f + right * F(-0.07f, 0.07f);
                Block(p, new Vector3(width + F(-0.2f, 0.12f), 0.1f, w - 0.02f), slope * Quaternion.Euler(0f, F(-1.5f, 1.5f), 0f), 0.012f, 0.2f);
                K.Use(RM.Iron, true);
                foreach (float s in new[] { -0.36f, 0.36f }) K.Rivet(p + right * (s * width) + slope * Vector3.up * 0.05f, slope * Vector3.up, 0.018f);
                a += w;
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 off = right * (s * (width * 0.5f - 0.1f));
                K.Use(RM.WoodDark);
                Block((foot + head) * 0.5f + off + Vector3.up * 0.07f, new Vector3(0.18f, 0.14f, len), slope, 0.02f, 0.1f);
                for (float u = 0.15f; u < 1f; u += 0.19f)
                {
                    float h = run.y * u - 0.1f;
                    if (h < 0.08f) continue;
                    K.Use(RM.StoneDark);
                    Vector3 p = foot + flat * u + right * (s * (width * 0.5f - 0.2f));
                    Block(p + Vector3.up * (h * 0.5f - 0.08f), new Vector3(0.36f, h + 0.1f, flat.magnitude * 0.19f - 0.02f), Quaternion.LookRotation(fwd) * Yaw(F(-3f, 3f)), 0.05f, 0.25f);
                }
            }
        }

        private void Deck(float x0, float x1, float wide)
        {
            float x = x0;
            while (x < x1 - 0.05f)
            {
                float w = Mathf.Min(F(0.22f, 0.3f), x1 - x);
                bool end = x < x0 + 0.01f || x + w > x1 - 0.05f;
                K.Use(Chance(0.3f) ? RM.Wood : RM.WoodDark);
                Block(new Vector3(x + w * 0.5f, By - 0.056f + F(-0.006f, 0.004f), F(-0.08f, 0.08f)), new Vector3(w - 0.024f, 0.11f, wide + F(-0.15f, end ? 0.5f : 0.2f)), Yaw(F(-1f, 1f)), 0.012f, 0.25f);
                K.Use(RM.Iron, true);
                foreach (float z in new[] { -0.75f, 0.75f }) K.Box(new Vector3(x + w * 0.5f, By + 0.004f, z), new Vector3(0.15f, 0.012f, 0.19f));
                x += w;
            }
        }

        // an I beam with stiffeners and two rows of rivets
        private void Girder(Vector3 a, Vector3 b, float high)
        {
            Vector3 d = b - a, f = d.normalized;
            var q = Quaternion.LookRotation(f, Vector3.up);
            Vector3 side = q * Vector3.right, up = q * Vector3.up;
            K.Use(RM.Rust);
            K.Box((a + b) * 0.5f, new Vector3(0.035f, high - 0.05f, d.magnitude), q);
            foreach (float s in new[] { -0.5f, 0.5f }) K.Box((a + b) * 0.5f + up * (s * (high - 0.03f)), new Vector3(0.17f, 0.03f, d.magnitude), q);
            for (float u = 0.2f; u < d.magnitude; u += 0.8f)
                foreach (float s in new[] { -0.045f, 0.045f }) K.Box(a + f * u + side * s, new Vector3(0.06f, high - 0.06f, 0.04f), q);
            K.Use(RM.Iron, true);
            for (float u = 0.08f; u < d.magnitude; u += 0.34f)
                foreach (float s in new[] { -1f, 1f })
                    foreach (float v in new[] { -0.34f, 0.34f })
                        K.Rivet(a + f * u + side * (s * 0.019f) + up * (v * high), side * s, 0.014f);
        }

        // cover 1.1 m high and 0.45 m thick: two riveted plates between flange angles, ends torn
        private void PlateGirder(float x, float z, float len)
        {
            Solid("Parapet", new Vector3(x, By + 0.46f, z), new Vector3(len, 1.28f, 0.45f), SurfaceType.Metal);
            float x0 = x - len * 0.5f, x1 = x + len * 0.5f;
            K.Use(RM.Rust);
            for (float side = -1f; side <= 1f; side += 2f)
            {
                float s = side;
                K.Sheet((u, v) => new Vector3(Mathf.Lerp(x0 + 0.03f, x1 - 0.03f, u), By - 0.18f + v * (1.24f - (u < 0.02f || u > 0.98f ? Mathf.PingPong(v * 5f, 0.3f) : 0f)), z + s * (0.19f + 0.012f * Mathf.Sin(u * len * 2.3f + s) * Mathf.Sin(v * 3f))),
                    Mathf.CeilToInt(len * 3f), 6, 0.02f);
            }
            foreach (float y in new[] { By + 0.015f, By + 1.075f }) Block(new Vector3(x, y, z), new Vector3(len - 0.05f, 0.055f, 0.45f), Quaternion.identity, 0.008f, 0.1f);
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.85f));
            for (int i = 0; i <= n; i++)
            {
                float px = Mathf.Lerp(x0 + 0.07f, x1 - 0.07f, i / (float)n);
                K.Use(RM.Rust);
                foreach (float s in new[] { -1f, 1f }) K.Box(new Vector3(px, By + 0.55f, z + s * 0.212f), new Vector3(0.09f, 1.03f, 0.025f));
                K.Use(RM.Iron, true);
                foreach (float s in new[] { -1f, 1f })
                    for (float y = 0.12f; y < 1.05f; y += 0.15f) K.Rivet(new Vector3(px, By + y, z + s * 0.225f), new Vector3(0f, 0f, s), 0.018f);
            }
            K.Use(RM.Iron, true);
            for (float px = x0 + 0.1f; px < x1 - 0.05f; px += 0.22f)
                foreach (float s in new[] { -1f, 1f })
                    foreach (float y in new[] { 0.09f, 1.0f }) K.Rivet(new Vector3(px, By + y, z + s * 0.205f), new Vector3(0f, 0f, s), 0.015f);
            for (int i = 0; i < 3; i++) Burst(new Vector3(F(x0 + 0.4f, x1 - 0.4f), By + F(0.3f, 0.9f), z + (Chance(0.5f) ? -0.215f : 0.215f)), new Vector3(0f, 0f, 1f) * (Chance(0.5f) ? -1f : 1f), 0.18f, 3, RM.Alloy);
        }

        private void Rail(params Vector3[] p)
        {
            K.Use(RM.Iron);
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector3 a = p[i], b = p[i + 1], f = (b - a).normalized;
                var q = Quaternion.LookRotation(f, Vector3.up);
                Vector3 m = (a + b) * 0.5f;
                float l = (b - a).magnitude + 0.04f;
                K.Box(m + q * new Vector3(0f, 0.045f, 0f), new Vector3(0.065f, 0.035f, l), q);
                K.Box(m + q * new Vector3(0f, 0.012f, 0f), new Vector3(0.022f, 0.06f, l), q);
                K.Box(m - q * new Vector3(0f, 0.022f, 0f), new Vector3(0.11f, 0.016f, l), q);
            }
        }

        // two battered legs, braced; broken: only stumps and leaning steel
        private void Pier(float x, bool stands)
        {
            float bed = Ground(x, 0f) - 0.3f, top = By - 0.5f;
            var feet = new List<Vector3>(); var heads = new List<Vector3>();
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 f = new Vector3(x, bed, s * 2.75f), t = new Vector3(x + (stands ? 0f : F(0.5f, 1.2f)), stands ? top : F(0.5f, 1.1f), s * 2.15f);
                feet.Add(f); heads.Add(t);
                K.Use(RM.StoneDark);
                Block(new Vector3(x, Ground(x, s * 2.75f) + 0.15f, s * 2.75f), new Vector3(0.95f, 0.8f, 0.95f), Yaw(F(-12f, 12f)), 0.09f, 0.4f);
                Solid("Pier_Foot", new Vector3(x, Ground(x, s * 2.75f) + 0.12f, s * 2.75f), new Vector3(0.9f, 0.75f, 0.9f), SurfaceType.Concrete);
                Vector3 d = t - f;
                Solid("Pier_Leg", (f + t) * 0.5f, new Vector3(0.24f, d.magnitude, 0.24f), Quaternion.FromToRotation(Vector3.up, d.normalized), SurfaceType.Metal);
                Girder2(f, t);
            }
            K.Use(RM.Rust);
            if (stands)
            {
                K.Beam(Vector3.Lerp(feet[0], heads[0], 0.25f), Vector3.Lerp(feet[1], heads[1], 0.75f), 0.09f, 0.09f);
                K.Beam(Vector3.Lerp(feet[1], heads[1], 0.25f), Vector3.Lerp(feet[0], heads[0], 0.75f), 0.09f, 0.09f);
                K.Beam(heads[0], heads[1], 0.22f, 0.2f);
                K.Beam(Vector3.Lerp(feet[0], heads[0], 0.5f), Vector3.Lerp(feet[1], heads[1], 0.5f), 0.1f, 0.1f);
            }
            else
            {
                K.Beam(Vector3.Lerp(feet[0], heads[0], 0.7f), Vector3.Lerp(feet[1], heads[1], 0.2f) + Vector3.right * 0.6f, 0.09f, 0.09f);
                K.Beam(heads[1], heads[1] + new Vector3(1.4f, -0.7f, -1.1f), 0.1f, 0.1f);
            }
        }

        private void Girder2(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            var q = Quaternion.FromToRotation(Vector3.up, d.normalized);
            K.Use(RM.Rust);
            K.Box((a + b) * 0.5f, new Vector3(0.04f, d.magnitude, 0.18f), q);
            foreach (float s in new[] { -0.1f, 0.1f }) K.Box((a + b) * 0.5f + q * new Vector3(s, 0f, 0f), new Vector3(0.035f, d.magnitude, 0.22f), q);
            K.Use(RM.Iron, true);
            for (float u = 0.4f; u < d.magnitude - 0.1f; u += 0.34f)
                foreach (float s in new[] { -1f, 1f })
                    foreach (float z in new[] { -0.07f, 0.07f }) K.Rivet(a + q * new Vector3(s * 0.118f, u, z), q * new Vector3(s, 0f, 0f), 0.014f);
        }

        // a piece of side truss that went down with the span and lies half in the river
        private void TornTruss()
        {
            Vector3 a = new Vector3(-3.6f, 1.6f, -3.25f), b = new Vector3(3.4f, -0.55f, -3.9f);
            Vector3 up = new Vector3(0.28f, 0.95f, 0f) * 1.25f;
            var q = Quaternion.LookRotation((b - a).normalized);
            Solid("Truss_Low", (a + b) * 0.5f, new Vector3(0.22f, 0.36f, (b - a).magnitude), q, SurfaceType.Metal);
            Girder(a, b, 0.38f);
            Girder(a + up, Vector3.Lerp(a + up, b + up, 0.72f), 0.3f);
            // the torn end: plates bent open
            K.Use(RM.Rust);
            for (int i = 0; i < 6; i++)
            {
                Vector3 from = Vector3.Lerp(a + up, b + up, 0.72f) + new Vector3(0f, F(-0.14f, 0.14f), F(-0.08f, 0.08f));
                K.Beam(from, from + new Vector3(F(0.15f, 0.5f), F(-0.35f, 0.15f), F(-0.2f, 0.2f)), F(0.03f, 0.1f), 0.014f);
            }
            K.Use(RM.Rust);
            for (int i = 0; i < 5; i++)
            {
                float u = i * 0.18f;
                Vector3 lo = Vector3.Lerp(a, b, u), hi = Vector3.Lerp(a, b, u) + up;
                K.Beam(lo, hi, 0.1f, 0.08f);
                if (i < 4) K.Beam(i % 2 == 0 ? lo : hi, Vector3.Lerp(a, b, u + 0.18f) + (i % 2 == 0 ? up : Vector3.zero), 0.08f, 0.05f);
                K.Use(RM.Iron, true);
                K.Box(lo + Vector3.back * 0.06f, new Vector3(0.28f, 0.28f, 0.02f), q);
                K.Use(RM.Rust);
            }
        }
    }
}
