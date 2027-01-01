using System;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Kinds of plants; each has its own shapes at three distances.</summary>
    public enum Plant
    {
        Fern, FernB, Shrub, ShrubOld, Banana, Ear, Grass, GrassDry, Reeds, Heliconia,
        Fan, Palm, PalmB, TreeFern, Sapling, Bamboo, Thicket, ThicketB,
        Crown, CrownB, Tree, TreeB, Ivy, Hang, Litter, Moss, Mushrooms, BananaB, BananaC,
        Count
    }

    /// <summary>The plants near the ground and on walls. Feet at the origin, y up; lod 0 near, 1 middle, 2 far.</summary>
    internal static partial class JungleGreenShapes
    {
        private const float Tau = Mathf.PI * 2f;

        private static float R(System.Random g, float a, float b) => a + (float)g.NextDouble() * (b - a);

        private static Vector3 Heading(float yaw, float pitch)
        {
            float c = Mathf.Cos(pitch);
            return new Vector3(Mathf.Sin(yaw) * c, Mathf.Sin(pitch), Mathf.Cos(yaw) * c);
        }

        public static void Build(GreenMesh m, Plant p, int lod)
        {
            var g = new System.Random(9100 + (int)p * 97);
            switch (p)
            {
                case Plant.Fern: Fern(m, g, lod, 13, 1.15f); break;
                case Plant.FernB: Fern(m, g, lod, 9, 0.75f); break;
                case Plant.Shrub: Shrub(m, g, lod, false); break;
                case Plant.ShrubOld: Shrub(m, g, lod, true); break;
                case Plant.Banana: Banana(m, g, lod, 0); break;
                case Plant.BananaB: Banana(m, g, lod, 1); break;
                case Plant.BananaC: Banana(m, g, lod, 2); break;
                case Plant.Ear: Ear(m, g, lod); break;
                case Plant.Grass: Grass(m, g, lod, false); break;
                case Plant.GrassDry: Grass(m, g, lod, true); break;
                case Plant.Reeds: Reeds(m, g, lod); break;
                case Plant.Heliconia: Heliconia(m, g, lod); break;
                case Plant.Ivy: Ivy(m, g, lod); break;
                case Plant.Hang: Hang(m, g, lod); break;
                case Plant.Litter: Litter(m, g, lod); break;
                case Plant.Moss: Moss(m, g, lod); break;
                case Plant.Mushrooms: Mushrooms(m, g, lod); break;
                default: Tall(m, g, p, lod); break;
            }
        }

        private static void Fern(GreenMesh m, System.Random g, int lod, int fronds, float len)
        {
            int n = lod == 0 ? fronds : lod == 1 ? fronds * 2 / 3 : 5;
            float wide = lod == 0 ? 1f : lod == 1 ? 1.25f : 1.7f;
            for (int i = 0; i < n; i++)
            {
                float yaw = i * 2.399f + R(g, -0.25f, 0.25f), age = R(g, 0f, 1f);
                // young fronds stand, old ones lie and go brown
                float pitch = Mathf.Lerp(1.25f, 0.35f, age), l = len * R(g, 0.7f, 1.15f) * Mathf.Lerp(0.8f, 1f, age);
                m.Blade(new Vector3(0f, 0.04f, 0f), Heading(yaw, pitch), l, l * 0.36f * wide, Mathf.Lerp(1.1f, 1.7f, age), 0.22f,
                    lod == 0 ? 6 : lod == 1 ? 3 : 2, age > 0.9f ? Leaf.Dead : Leaf.Fern, R(g, -12f, 12f), lod == 2);
            }
        }

        private static void Shrub(GreenMesh m, System.Random g, int lod, bool old)
        {
            const int Stems = 7;
            for (int i = 0; i < Stems; i++)
            {
                float yaw = i * 2.399f + R(g, -0.3f, 0.3f), reach = R(g, 0.55f, 1.25f);
                var pts = GreenMesh.Arc(new Vector3(0f, -0.05f, 0f), Heading(yaw, R(g, 0.9f, 1.45f)), reach, Heading(yaw, 0f), R(g, 0.4f, 0.9f), 4);
                if (lod == 0) m.Tube(pts, 0.018f, 0.006f, 4, Leaf.Stem, 0.4f);
                int leaves = lod == 0 ? 8 : lod == 1 ? 4 : 2;
                float grow = lod == 0 ? 1f : lod == 1 ? 1.55f : 2.3f;
                for (int k = 0; k < leaves; k++)
                {
                    float s = (k + 1f) / leaves;
                    int a = Mathf.Min(3, (int)(s * 3.99f));
                    Vector3 at = Vector3.Lerp(pts[a], pts[a + 1], Mathf.Clamp01(s * 4f - a));
                    float ly = yaw + (k % 2 == 0 ? 1.4f : -1.4f) * (k == leaves - 1 ? 0f : 1f) + R(g, -0.5f, 0.5f);
                    float l = R(g, 0.2f, 0.36f) * grow;
                    Leaf cell = k == leaves - 1 ? Leaf.Young : old && g.NextDouble() < 0.45 ? Leaf.Old : g.NextDouble() < 0.06 ? Leaf.Old : Leaf.Dark;
                    m.Blade(at, Heading(ly, R(g, -0.1f, 0.6f)), l, l * R(g, 0.46f, 0.6f), R(g, 0.5f, 1.2f), R(g, 0.18f, 0.4f),
                        lod == 0 ? 3 : lod == 1 ? 2 : 1, cell, R(g, -30f, 30f), lod == 2);
                }
            }
        }

        // a fibrous brown-green false stem with peeling sheaths, torn leaves at many heights; three builds of the plant
        private static void Banana(GreenMesh m, System.Random g, int lod, int variant)
        {
            float tall = variant == 0 ? 1.5f : variant == 1 ? 2.15f : 0.95f;
            var trunk = GreenMesh.Arc(new Vector3(0f, -0.1f, 0f), new Vector3(variant == 2 ? 0.2f : 0.07f, 1f, variant == 1 ? -0.1f : 0.02f), tall, Vector3.up, 0.2f, 3);
            m.Tube(trunk, 0.12f, 0.05f, lod == 0 ? 9 : 4, Leaf.Bark, 0.7f);
            if (lod == 0)
                for (int i = 0; i < 9; i++)
                {
                    float yaw = i * 2.1f + variant, h = R(g, 0.05f, 0.8f);
                    Vector3 at = Vector3.Lerp(trunk[0], trunk[3], h) + Heading(yaw, 0f) * Mathf.Lerp(0.125f, 0.07f, h);
                    bool hang = i % 3 == 0;
                    m.Blade(at, hang ? Heading(yaw, -1.2f) : Heading(yaw, 1.5f), R(g, 0.3f, 0.65f), R(g, 0.09f, 0.16f), hang ? 0.2f : -0.25f, -0.35f, 2, Leaf.Dead);
                }
            int n = variant == 0 ? 10 : variant == 1 ? 12 : 7;
            for (int i = 0; i < n; i++)
            {
                if (lod == 2 && i % 2 == 1) continue;
                float yaw = i * 2.399f + R(g, -0.5f, 0.5f), age = i / (float)(n - 1);
                Vector3 from = Vector3.Lerp(trunk[3], trunk[2], age);
                float pitch = Mathf.Lerp(1.35f, 0.15f, age) + R(g, -0.25f, 0.2f);
                var stalk = GreenMesh.Arc(from, Heading(yaw, pitch + 0.15f), R(g, 0.3f, 0.65f), Heading(yaw, 0f), 0.25f, 2);
                if (lod < 2) m.Tube(stalk, 0.028f, 0.016f, 4, Leaf.Stem, 0.3f);
                float l = R(g, 0.8f, 1.6f) * (variant == 2 ? 0.8f : 1f);
                bool dead = i == n - 1 || (variant == 1 && i == n - 2);
                m.Blade(stalk[2], Heading(yaw, dead ? -1.1f : pitch), l, l * (dead ? 0.2f : R(g, 0.28f, 0.4f)), Mathf.Lerp(0.6f, 2.1f, age), R(g, 0.1f, 0.45f),
                    lod == 0 ? 8 : lod == 1 ? 4 : 2, dead ? Leaf.Dead : i == n - 3 ? Leaf.Old : Leaf.Banana, R(g, -45f, 45f), lod == 2);
            }
        }

        private static void Ear(GreenMesh m, System.Random g, int lod)
        {
            for (int i = 0; i < 9; i++)
            {
                float yaw = i * 2.399f + R(g, -0.3f, 0.3f), h = R(g, 0.45f, 1.15f);
                var stalk = GreenMesh.Arc(new Vector3(0f, -0.05f, 0f), Heading(yaw, 1.4f), h, Heading(yaw, 0.2f), R(g, 0.4f, 0.8f), 3);
                if (lod < 2) m.Tube(stalk, 0.022f, 0.012f, lod == 0 ? 5 : 3, Leaf.Stem, 0.3f);
                float l = R(g, 0.45f, 0.82f);
                // the blade hangs from the top of its stalk, lobes behind it, point down and out
                Vector3 dir = Heading(yaw, R(g, -0.5f, 0.25f));
                m.Blade(stalk[3] - dir * (l * 0.24f), dir, l, l * 0.8f, R(g, 0.35f, 0.9f), R(g, 0.2f, 0.42f),
                    lod == 0 ? 6 : lod == 1 ? 3 : 2, i == 8 ? Leaf.Old : Leaf.Ear, R(g, -20f, 20f), lod == 2);
            }
        }

        private static void Grass(GreenMesh m, System.Random g, int lod, bool dry)
        {
            int n = lod == 0 ? 30 : lod == 1 ? 16 : 7;
            float wide = lod == 0 ? 1f : lod == 1 ? 2f : 4f;
            for (int i = 0; i < n; i++)
            {
                float yaw = R(g, 0f, Tau), r = R(g, 0f, 0.22f), l = R(g, 0.25f, 0.62f);
                m.Blade(Heading(yaw, 0f) * r, Heading(yaw + R(g, -0.4f, 0.4f), R(g, 0.85f, 1.45f)), l, 0.034f * wide, R(g, 0.4f, 1.6f), 0.3f,
                    lod == 0 ? 3 : lod == 1 ? 2 : 1, dry && i % 3 != 0 ? Leaf.BladeBrown : Leaf.Blade, R(g, -30f, 30f), true);
            }
        }

        private static void Reeds(GreenMesh m, System.Random g, int lod)
        {
            int n = lod == 0 ? 34 : lod == 1 ? 14 : 7;
            float wide = lod == 0 ? 1f : lod == 1 ? 1.9f : 3.4f;
            for (int i = 0; i < n; i++)
            {
                float yaw = R(g, 0f, Tau), r = R(g, 0f, 0.4f), l = R(g, 0.9f, 1.9f);
                var at = Heading(yaw, 0f) * r + Vector3.down * 0.1f;
                m.Blade(at, Heading(yaw, R(g, 1.2f, 1.52f)), l, 0.045f * wide, R(g, 0.1f, 0.9f), 0.35f,
                    lod == 0 ? 5 : 2, i % 4 == 0 ? Leaf.BladeBrown : Leaf.Blade, R(g, -40f, 40f), lod > 0);
                if (i % 7 == 0 && lod == 0)
                {
                    var top = at + new Vector3(0f, l * 0.95f, 0f);
                    m.Tube(new[] { at, top }, 0.013f, 0.01f, 3, Leaf.Stem, 0.2f);
                    m.Tube(new[] { top, top + Vector3.up * 0.15f }, 0.019f, 0.012f, 5, Leaf.Bark, 1f);
                }
            }
        }

        private static void Heliconia(GreenMesh m, System.Random g, int lod)
        {
            for (int i = 0; i < 7; i++)
            {
                float yaw = i * 2.399f, l = R(g, 0.6f, 0.95f);
                var stalk = GreenMesh.Arc(new Vector3(0f, -0.05f, 0f), Heading(yaw, 1.35f), R(g, 0.4f, 0.9f), Vector3.up, 0.2f, 2);
                if (lod == 0) m.Tube(stalk, 0.016f, 0.01f, 4, Leaf.Stem, 0.3f);
                m.Blade(stalk[2], Heading(yaw, R(g, 0.4f, 1.1f)), l, l * 0.3f, R(g, 0.6f, 1.3f), 0.3f, lod == 0 ? 5 : 2, Leaf.Banana, R(g, -25f, 25f), lod == 2);
            }
            for (int f = 0; f < 3; f++)
            {
                float yaw = f * 2.1f + 0.6f, h = R(g, 0.9f, 1.35f);
                var at = Heading(yaw, 0f) * 0.12f;
                var top = at + new Vector3(0f, h, 0f);
                if (lod < 2) m.Tube(new[] { at, top }, 0.012f, 0.008f, 4, Leaf.Stem, 0.3f);
                for (int b = 0; b < (lod == 0 ? 6 : 3); b++)
                    m.Blade(top - Vector3.up * (b * 0.055f), Heading(yaw + (b % 2) * Mathf.PI, 0.55f), 0.19f - b * 0.012f, 0.085f, 0.3f, 0.6f, 2, Leaf.Petal);
            }
        }

        private static void Ivy(GreenMesh m, System.Random g, int lod)
        {
            // a patch on a wall: the wall is the xy plane, +z away from it. Every leaf sits on one of five vines: loose leaves read as litter in the air
            int n = lod == 0 ? 9 : lod == 1 ? 3 : 1;
            float grow = lod == 0 ? 1f : lod == 1 ? 1.8f : 3f;
            for (int i = 0; i < 5; i++)
            {
                var a = new Vector3(R(g, -0.25f, 0.25f), R(g, -0.55f, -0.3f), 0.012f);
                var c = new Vector3(a.x + R(g, -0.4f, 0.4f), R(g, 0.25f, 0.55f), 0.012f);
                var b = Vector3.Lerp(a, c, 0.5f) + new Vector3(R(g, -0.2f, 0.2f), R(g, -0.1f, 0.1f), 0.02f);
                if (lod < 2) m.Tube(new[] { a, b, c }, 0.011f, 0.004f, 3, Leaf.Bark, 0.3f);
                for (int k = 0; k < n; k++)
                {
                    float t = (k + R(g, 0.1f, 0.9f)) / n;
                    var at = t < 0.5f ? Vector3.Lerp(a, b, t * 2f) : Vector3.Lerp(b, c, t * 2f - 1f);
                    float side = k % 2 == 0 ? 1f : -1f;
                    var dir = new Vector3(side * R(g, 0.4f, 1f), R(g, -0.9f, 0.1f), R(g, 0.1f, 0.45f));
                    float l = R(g, 0.07f, 0.17f) * grow;
                    Flat(m, at, dir, Vector3.forward, l, l * R(g, 0.55f, 0.85f), g.NextDouble() < 0.12 ? Leaf.Young : g.NextDouble() < 0.18 ? Leaf.Old : Leaf.Dark);
                }
            }
        }

        /// <summary>A leaf of two halves folded along its rib, lying near the plane with normal <paramref name="up"/>; the outline is in the sheet.</summary>
        private static void Flat(GreenMesh m, Vector3 at, Vector3 dir, Vector3 up, float length, float width, Leaf cell)
        {
            var r = JungleGreenAtlas.Uv(cell);
            dir.Normalize();
            var side = Vector3.Cross(up, dir).normalized * (width * 0.55f);
            var lift = up * (width * 0.2f);
            var tip = at + dir * length - up * (length * 0.08f);
            var nm = (up + Vector3.up * 0.6f).normalized;
            int f = m.v.Count;
            void V(Vector3 p, float u, float w) { m.v.Add(p); m.n.Add(nm); m.uv.Add(new Vector2(r.xMin + r.width * u, r.yMin + r.height * w)); }
            V(at - side + lift, 0f, 0f); V(at, 0.5f, 0f); V(at + side + lift, 1f, 0f);
            V(tip - side + lift, 0f, 1f); V(tip, 0.5f, 1f); V(tip + side + lift, 1f, 1f);
            for (int k = 0; k < 2; k++)
            {
                int i = f + k;
                m.t.Add(i); m.t.Add(i + 3); m.t.Add(i + 1);
                m.t.Add(i + 1); m.t.Add(i + 3); m.t.Add(i + 4);
            }
        }

        private static void Hang(GreenMesh m, System.Random g, int lod)
        {
            // hangs from the origin, about 2.6 m
            for (int s = 0; s < 3; s++)
            {
                var from = new Vector3(R(g, -0.25f, 0.25f), 0.05f, R(g, -0.1f, 0.1f));
                float len = s == 0 ? 2.6f : R(g, 0.9f, 1.9f);
                var pts = new Vector3[5];
                for (int i = 0; i < 5; i++)
                    pts[i] = from + new Vector3(Mathf.Sin(i * 1.7f + s * 2f) * 0.07f, -len * i / 4f, Mathf.Cos(i * 1.3f + s) * 0.05f);
                if (lod < 2) m.Tube(pts, 0.014f, 0.004f, 3, Leaf.Bark, 0.3f);
                int n = lod == 0 ? (int)(len * 11f) : lod == 1 ? (int)(len * 4f) : (int)(len * 2f);
                float grow = lod == 0 ? 1f : lod == 1 ? 1.6f : 2.4f;
                for (int k = 0; k < n; k++)
                {
                    float t = (k + R(g, 0f, 0.8f)) / n * 3.99f;
                    var at = Vector3.Lerp(pts[(int)t], pts[(int)t + 1], t - (int)t);
                    float a = R(g, 0f, Tau), l = R(g, 0.05f, 0.2f) * grow;
                    if ((k / 3 + s) % 4 == 2) continue;
                    Flat(m, at, new Vector3(Mathf.Cos(a), R(g, -1.4f, -0.2f), Mathf.Sin(a)), Heading(a, 0.6f), l, l * 0.65f, k % 9 == 0 ? Leaf.Young : Leaf.Dark);
                }
            }
        }

        private static void Litter(GreenMesh m, System.Random g, int lod)
        {
            int n = lod == 0 ? 60 : 20;
            for (int i = 0; i < n; i++)
            {
                float a = R(g, 0f, Tau), r = Mathf.Sqrt(R(g, 0f, 1f)) * 1.15f;
                var at = new Vector3(Mathf.Cos(a) * r, R(g, 0.012f, 0.045f), Mathf.Sin(a) * r);
                float l = R(g, 0.1f, 0.3f) * (lod == 0 ? 1f : 1.7f), y = R(g, 0f, Tau);
                Flat(m, at, Heading(y, R(g, -0.1f, 0.15f)), Vector3.up, l, l * 0.5f, i % 5 == 0 ? Leaf.Old : Leaf.Dead);
                if (lod == 0 && i % 12 == 0) m.Tube(new[] { at, at + Heading(y + 1.3f, 0.05f) * R(g, 0.3f, 0.7f) }, 0.012f, 0.006f, 3, Leaf.Bark, 0.4f);
            }
        }

        private static void Moss(GreenMesh m, System.Random g, int lod)
        {
            int n = lod == 0 ? 5 : 3;
            for (int i = 0; i < n; i++)
            {
                var at = new Vector3(R(g, -0.4f, 0.4f), -0.03f, R(g, -0.4f, 0.4f));
                m.Dome(at, R(g, 0.14f, 0.36f), R(g, 0.05f, 0.11f), R(g, 0.14f, 0.36f), lod == 0 ? 9 : 5, lod == 0 ? 3 : 1, Leaf.Moss, g);
            }
        }

        private static void Mushrooms(GreenMesh m, System.Random g, int lod)
        {
            for (int i = 0; i < (lod == 0 ? 11 : 5); i++)
            {
                var at = new Vector3(R(g, -0.25f, 0.25f), 0f, R(g, -0.18f, 0.18f));
                float h = R(g, 0.035f, 0.1f), rad = R(g, 0.022f, 0.055f);
                var top = at + new Vector3(R(g, -0.015f, 0.015f), h, R(g, -0.015f, 0.015f));
                if (lod == 0) m.Tube(new[] { at, top }, rad * 0.25f, rad * 0.18f, 5, Leaf.Stem, 0.2f);
                m.Dome(top - Vector3.up * 0.006f, rad, rad * 0.55f, rad, lod == 0 ? 9 : 5, 2, i % 4 == 0 ? Leaf.Petal : Leaf.Dead, g);
            }
        }
    }
}
