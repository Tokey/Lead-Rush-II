using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Shapes of the plants: every leaf and twig is real geometry, no cut-out pictures.</summary>
    public static class DesertLifePlants
    {
        private static float R(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

        /// <summary>A date palm in parts. Trunk: scarred by old leaf stubs; crown: arched fronds with single leaflets.</summary>
        public static void Palm(System.Random r, float high, float lean, bool broken, bool burnt, LifeShape trunk, LifeShape live, LifeShape dry, out Vector3 top)
        {
            const int Sides = 8;
            int rings = Mathf.Max(6, Mathf.RoundToInt(high * 3.2f));
            lean = lean * 1.6f + 0.2f;
            var path = new List<Vector3>(); var rad = new List<float>();
            Vector3 bend = Quaternion.Euler(0f, R(r, 0f, 360f), 0f) * Vector3.forward * lean;
            for (int i = 0; i <= rings; i++)
            {
                float f = i / (float)rings;
                path.Add(new Vector3(0f, f * high - 0.25f, 0f) + bend * (f * f));
                float scar = (i & 1) == 0 ? 1.05f : 0.95f;
                rad.Add((Mathf.Lerp(0.23f, 0.17f, f) + Mathf.Max(0f, 0.14f - f * 1.3f)) * scar);
            }
            trunk.Tube(path, rad, Sides, false, 1.1f);
            top = path[rings];
            // old leaf bases: flat scales that hug the trunk, in a spiral, tips up
            int stubs = (int)(high * 13f);
            for (int i = 0; i < stubs; i++)
            {
                float f = 0.04f + 0.92f * i / stubs, a = i * 137.5f * Mathf.Deg2Rad;
                float g = f * rings; int k = Mathf.Min((int)g, rings - 1);
                Vector3 at = Vector3.Lerp(path[k], path[k + 1], g - k);
                float thick = Mathf.Lerp(rad[k], rad[k + 1], g - k);
                Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = Vector3.Cross(Vector3.up, o) * (thick * R(r, 0.45f, 0.62f));
                Vector3 root = at + o * (thick * 0.96f), mid = at + o * (thick + 0.035f) + Vector3.up * 0.045f;
                Vector3 tip = at + o * (thick + R(r, 0.02f, 0.06f)) + Vector3.up * R(r, 0.13f, 0.2f);
                trunk.Tri(root - side, root + side, mid, o - Vector3.up);
                trunk.Tri(root - side, mid, tip, o - side * 4f);
                trunk.Tri(root + side, tip, mid, o + side * 4f);
            }
            if (broken)
            {
                // the head is gone: splinters round the break
                for (int i = 0; i < 11; i++)
                {
                    float a = i / 11f * Mathf.PI * 2f;
                    Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = Vector3.Cross(Vector3.up, o) * 0.05f;
                    Vector3 root = top + o * 0.15f, tip = top + o * R(r, 0.02f, 0.2f) + Vector3.up * R(r, 0.1f, 0.65f);
                    trunk.Tri(root - side, root + side, tip, o); trunk.Tri(root + side, root - side, tip, -o);
                }
                return;
            }
            trunk.Stone(top + Vector3.up * 0.1f, new Vector3(0.34f, 0.42f, 0.34f), 1, 0.35f, r, Quaternion.identity);
            int fronds = burnt ? 7 : 23;
            live.upward = 0.3f; dry.upward = 0.4f;
            for (int i = 0; i < fronds; i++)
            {
                float a = i * 137.5f + R(r, -12f, 12f);
                float up = Mathf.Lerp(62f, -22f, i / (float)fronds) + R(r, -12f, 12f);
                Frond(live, r, top + Vector3.up * 0.2f, a, up, burnt ? R(r, 1.2f, 2.2f) : R(r, 2.8f, 3.9f), burnt ? 0.25f : 1.15f);
            }
            // the dead skirt under the crown
            for (int i = 0; i < (burnt ? 3 : 10); i++)
                Frond(dry, r, top - Vector3.up * (0.15f + 0.05f * i), i * 71f + R(r, 0f, 30f), R(r, -76f, -40f), R(r, 1.6f, 2.8f), 0.85f);
        }

        /// <summary>One palm leaf: an arched rib with leaflets to both sides in a shallow V.</summary>
        public static void Frond(LifeShape s, System.Random r, Vector3 root, float yaw, float up, float len, float full)
        {
            const int Parts = 7;
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            var path = new List<Vector3>(); var rad = new List<float>();
            Vector3 at = root;
            float pitch = up;
            for (int i = 0; i <= Parts; i++)
            {
                path.Add(at); rad.Add(Mathf.Lerp(0.038f, 0.006f, i / (float)Parts));
                at += q * (Quaternion.Euler(-pitch, 0f, 0f) * Vector3.forward) * (len / Parts);
                pitch -= 95f / Parts * (0.5f + i / (float)Parts);
            }
            s.Tube(path, rad, 3);
            Vector3 side = q * Vector3.right;
            int leaves = Mathf.RoundToInt(21 * full);
            for (int i = 0; i < leaves; i++)
            {
                float f = (i + 0.6f) / leaves * 0.95f + 0.05f;
                float g = f * Parts; int k = Mathf.Min((int)g, Parts - 1);
                Vector3 p = Vector3.Lerp(path[k], path[k + 1], g - k), along = (path[k + 1] - path[k]).normalized;
                float l = len * 0.3f * Mathf.Sin(Mathf.PI * Mathf.Min(0.93f, f * 0.85f + 0.1f)) * R(r, 0.85f, 1.15f);
                for (int m = -1; m <= 1; m += 2)
                {
                    Vector3 d = (side * m * R(r, 0.75f, 1f) + along * R(r, 0.45f, 0.75f) + Vector3.up * R(r, -0.05f, 0.28f)).normalized;
                    Vector3 mid = p + d * (l * 0.55f) + Vector3.down * (l * 0.04f), tip = p + d * l + Vector3.down * (l * R(r, 0.14f, 0.34f));
                    Vector3 w = along * 0.095f;
                    s.Leaf(p - w * 0.5f, mid + w, p + w * 0.5f, new Vector2(0.2f, f), new Vector2(0.8f, f + 0.05f), new Vector2(0.5f, f));
                    s.Leaf(mid - w * 0.6f, tip, mid + w, new Vector2(0.2f, f), new Vector2(0.5f, f + 0.1f), new Vector2(0.8f, f));
                }
            }
        }

        private static void Twigs(LifeShape wood, LifeShape leaf, System.Random r, Vector3 root, Vector3 dir, float len, float thick, int depth)
        {
            Vector3 mid = root + dir * (len * 0.5f) + new Vector3(LifeShape.Signed(r), LifeShape.Signed(r) * 0.5f, LifeShape.Signed(r)) * (len * 0.14f);
            Vector3 end = root + dir * len + new Vector3(LifeShape.Signed(r), LifeShape.Signed(r) * 0.5f, LifeShape.Signed(r)) * (len * 0.2f);
            wood.Tube(new[] { root, mid, end }, new[] { thick, thick * 0.75f, thick * 0.45f }, 3);
            if (leaf != null && depth <= 1)
                for (int i = 0; i < 5; i++)
                {
                    Vector3 p = Vector3.Lerp(mid, end, R(r, 0f, 1.1f));
                    Vector3 d = new Vector3(LifeShape.Signed(r), LifeShape.Signed(r), LifeShape.Signed(r)).normalized;
                    Vector3 w = Vector3.Cross(d, Vector3.up).normalized * 0.015f;
                    leaf.Leaf(p - w, p + d * R(r, 0.03f, 0.055f), p + w, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(1f, 0f));
                }
            if (depth <= 0) return;
            int n = depth >= 2 ? 3 : 2;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = (dir + new Vector3(LifeShape.Signed(r), R(r, -0.3f, 0.8f), LifeShape.Signed(r)) * 0.85f).normalized;
                Twigs(wood, leaf, r, Vector3.Lerp(mid, end, R(r, 0f, 1f)), d, len * R(r, 0.55f, 0.75f), thick * 0.55f, depth - 1);
            }
        }

        /// <summary>A thorny shrub (with small leaves) or, without the leaf shape, a dead bush. About 0.8 m at scale 1; open, one sees through.</summary>
        public static void Shrub(System.Random r, LifeShape wood, LifeShape leaf)
        {
            int stems = 5 + r.Next(3);
            for (int i = 0; i < stems; i++)
            {
                float a = i / (float)stems * Mathf.PI * 2f + R(r, -0.4f, 0.4f);
                var d = new Vector3(Mathf.Cos(a) * R(r, 0.45f, 1f), R(r, 0.55f, 1.2f), Mathf.Sin(a) * R(r, 0.45f, 1f)).normalized;
                Twigs(wood, leaf, r, new Vector3(Mathf.Cos(a) * 0.05f, -0.05f, Mathf.Sin(a) * 0.05f), d, R(r, 0.34f, 0.52f), 0.017f, 2);
            }
        }

        /// <summary>A tuft of dry grass: thin bent blades from one root.</summary>
        public static void Grass(System.Random r, LifeShape s, int blades, float high, float spread)
        {
            for (int i = 0; i < blades; i++)
            {
                float a = R(r, 0f, Mathf.PI * 2f), out_ = Mathf.Sqrt((float)r.NextDouble());
                var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 root = o * (out_ * spread * 0.3f) + Vector3.down * 0.03f;
                Vector3 d = (Vector3.up + o * (out_ * R(r, 0.3f, 1.1f))).normalized;
                float l = high * R(r, 0.55f, 1.15f);
                s.Blade(root, d, l, R(r, 0.005f, 0.009f), l * R(r, 0.08f, 0.5f) * (0.4f + out_), 2);
            }
        }

        /// <summary>A low cushion plant: a tight dome of tiny leaves over dry wood.</summary>
        public static void Cushion(System.Random r, LifeShape wood, LifeShape leaf)
        {
            for (int i = 0; i < 90; i++)
            {
                float a = R(r, 0f, Mathf.PI * 2f), e = Mathf.Asin((float)r.NextDouble());
                var d = new Vector3(Mathf.Cos(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Sin(a) * Mathf.Cos(e));
                Vector3 p = Vector3.Scale(d, new Vector3(0.34f, 0.21f, 0.34f)) * R(r, 0.82f, 1.05f);
                Vector3 w = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized * 0.028f;
                leaf.Leaf(p - w, p + (d + new Vector3(LifeShape.Signed(r), 0.3f, LifeShape.Signed(r)) * 0.6f).normalized * 0.05f, p + w,
                    new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(1f, 0f));
                if (i % 9 == 0) wood.Tube(new[] { Vector3.zero, p * 0.6f + Vector3.up * 0.03f, p * 0.97f }, new[] { 0.012f, 0.008f, 0.004f }, 3);
            }
        }

        /// <summary>A clump of dry reeds: a few stems with heads and long leaves; thin, one sees through.</summary>
        public static void Reeds(System.Random r, LifeShape s)
        {
            for (int i = 0; i < 12; i++)
            {
                float a = R(r, 0f, Mathf.PI * 2f), k = R(r, 0f, 0.32f);
                var root = new Vector3(Mathf.Cos(a) * k, -0.05f, Mathf.Sin(a) * k);
                Vector3 d = (Vector3.up + new Vector3(LifeShape.Signed(r), 0f, LifeShape.Signed(r)) * 0.16f).normalized;
                float l = R(r, 0.7f, 1.35f);
                Vector3 end = root + d * l;
                s.Tube(new[] { root, root + d * (l * 0.5f), end }, new[] { 0.008f, 0.006f, 0.003f }, 3);
                if (i % 3 == 0) s.Tube(new[] { end - d * 0.04f, end + d * 0.05f, end + d * 0.14f }, new[] { 0.004f, 0.019f, 0.003f }, 5);
                for (int j = 0; j < 2; j++)
                {
                    Vector3 ld = (d * 1.2f + Quaternion.Euler(0f, R(r, 0f, 360f), 0f) * Vector3.forward).normalized;
                    s.Blade(root + d * (l * R(r, 0.15f, 0.55f)), ld, R(r, 0.3f, 0.55f), 0.011f, R(r, 0.08f, 0.25f), 2);
                }
            }
        }

        /// <summary>A tumbleweed: a ball of bent dry twigs, radius 0.3.</summary>
        public static void Tumbleweed(System.Random r, LifeShape s)
        {
            for (int i = 0; i < 55; i++)
            {
                var p = new Vector3[4];
                Vector3 d = new Vector3(LifeShape.Signed(r), LifeShape.Signed(r), LifeShape.Signed(r)).normalized;
                Vector3 axis = Vector3.Cross(d, new Vector3(LifeShape.Signed(r), LifeShape.Signed(r), LifeShape.Signed(r))).normalized;
                float rad = R(r, 0.2f, 0.32f);
                for (int k = 0; k < 4; k++) p[k] = Quaternion.AngleAxis(k * R(r, 22f, 40f), axis) * d * (rad * R(r, 0.85f, 1.1f));
                s.Tube(p, new[] { 0.006f, 0.0048f, 0.0036f, 0.0022f }, 3);
            }
        }
    }
}
