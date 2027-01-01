using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Palms, tree fern, bamboo, thickets and the crowns of the trees.</summary>
    internal static partial class JungleGreenShapes
    {
        private static void Tall(GreenMesh m, System.Random g, Plant p, int lod)
        {
            switch (p)
            {
                case Plant.Fan: PalmTree(m, g, lod, 1.5f, 2.1f, 11, 0.11f); break;
                case Plant.Palm: PalmTree(m, g, lod, 9.5f, 3.7f, 15, 0.21f); break;
                case Plant.PalmB: PalmTree(m, g, lod, 6.5f, 3.2f, 13, 0.18f); break;
                case Plant.TreeFern: TreeFern(m, g, lod); break;
                case Plant.Sapling: Sapling(m, g, lod); break;
                case Plant.Bamboo: Bamboo(m, g, lod); break;
                case Plant.Thicket: Thicket(m, g, lod, 1.5f, 2.3f, Leaf.ClumpDark, Leaf.ClumpMid); break;
                case Plant.ThicketB: Thicket(m, g, lod, 2.2f, 3.4f, Leaf.ClumpMid, Leaf.ClumpDark); break;
                case Plant.Crown: Crown(m, g, lod, 5.4f, 2.8f, 46, Leaf.ClumpDark, Leaf.ClumpMid); break;
                case Plant.CrownB: Crown(m, g, lod, 4.6f, 3.4f, 40, Leaf.ClumpMid, Leaf.ClumpBright); break;
                case Plant.Tree: Tree(m, g, lod, 7.5f, Leaf.ClumpMid, Leaf.ClumpDark); break;
                case Plant.TreeB: Tree(m, g, lod, 10f, Leaf.ClumpDark, Leaf.ClumpBright); break;
            }
        }

        /// <summary>One frond: a rib with its own leaflets near, one painted frond farther off.</summary>
        private static void Frond(GreenMesh m, System.Random g, int lod, Vector3 root, float yaw, float pitch, float len, float droop, bool dead)
        {
            if (lod > 0)
            {
                m.Blade(root, Heading(yaw, pitch), len, len * (lod == 1 ? 0.36f : 0.52f), droop, dead ? -0.3f : 0.18f,
                    lod == 1 ? 5 : 2, dead ? Leaf.Dead : Leaf.Fern, R(g, -15f, 15f), lod == 2);
                return;
            }
            var rib = GreenMesh.Arc(root, Heading(yaw, pitch), len, Vector3.down, droop, 8);
            m.Tube(rib, len * 0.012f, len * 0.002f, 4, Leaf.Stem, 0.2f);
            int pairs = 19;
            for (int i = 1; i <= pairs; i++)
            {
                float s = i / (pairs + 1f), t = s * 7.99f;
                int a = (int)t;
                var at = Vector3.Lerp(rib[a], rib[a + 1], t - a);
                var along = (rib[a + 1] - rib[a]).normalized;
                var side = Vector3.Cross(Vector3.up, along).normalized;
                float l = len * 0.24f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(s * 0.82f + 0.12f)) * R(g, 0.85f, 1.1f);
                for (int k = -1; k <= 1; k += 2)
                {
                    var dir = side * k + along * R(g, 0.45f, 0.8f) + Vector3.up * R(g, -0.05f, 0.3f);
                    m.Blade(at, dir, l, len * 0.033f, R(g, 0.45f, 1f), 0.45f, 2,
                        dead ? Leaf.Dead : g.NextDouble() < 0.14 ? Leaf.BladeBrown : Leaf.Blade, k * R(g, 0f, 25f), true);
                }
            }
        }

        private static void PalmTree(GreenMesh m, System.Random g, int lod, float height, float frond, int fronds, float rad)
        {
            float lean = R(g, 0.015f, 0.05f);   // the trunk stays on its upright collider
            var trunk = GreenMesh.Arc(new Vector3(0f, -0.3f, 0f), new Vector3(lean, 1f, 0.03f), height + 0.3f, Vector3.up, lean, lod == 2 ? 3 : 7);
            m.Tube(trunk, rad * 1.25f, rad * 0.72f, lod == 0 ? 9 : lod == 1 ? 6 : 4, Leaf.Bark, 0.6f);
            var top = trunk[trunk.Length - 1];
            if (lod == 0)
            {
                // the ring scars and the knot of old stalks under the crown
                m.Tube(new[] { top - Vector3.up * (height * 0.09f), top + Vector3.up * 0.15f }, rad * 1.05f, rad * 0.6f, 9, Leaf.Stem, 1f);
                for (int i = 0; i < 14; i++)
                    m.Blade(top - Vector3.up * R(g, 0.1f, 0.6f), Heading(i * 2.4f, R(g, 0.5f, 1.2f)), R(g, 0.35f, 0.7f), 0.11f, 0.5f, 0.4f, 2, Leaf.Dead);
            }
            int n = lod == 2 ? fronds * 2 / 3 : fronds;
            for (int i = 0; i < n; i++)
            {
                float age = i / (float)n, yaw = i * 2.399f + R(g, -0.2f, 0.2f);
                bool dead = i >= n - 2 && height > 3f;
                Frond(m, g, lod, top, yaw, dead ? -0.7f : Mathf.Lerp(1.25f, 0.05f, age), frond * R(g, 0.8f, 1.1f), dead ? 0.7f : Mathf.Lerp(0.9f, 1.7f, age), dead);
            }
        }

        private static void TreeFern(GreenMesh m, System.Random g, int lod)
        {
            var trunk = GreenMesh.Arc(new Vector3(0f, -0.2f, 0f), new Vector3(0.1f, 1f, 0f), 3.1f, Vector3.up, 0.12f, 4);
            m.Tube(trunk, 0.16f, 0.1f, lod == 0 ? 9 : 5, Leaf.Bark, 0.5f);
            int n = lod == 2 ? 8 : 15;
            for (int i = 0; i < n; i++)
            {
                float age = i / (float)n, yaw = i * 2.399f + R(g, -0.2f, 0.2f), l = R(g, 1.6f, 2.3f);
                m.Blade(trunk[4], Heading(yaw, Mathf.Lerp(1.1f, 0.1f, age)), l, l * 0.34f, Mathf.Lerp(1f, 1.8f, age), 0.2f,
                    lod == 0 ? 9 : lod == 1 ? 4 : 2, i == n - 1 ? Leaf.Dead : Leaf.Fern, R(g, -10f, 10f), lod == 2);
            }
        }

        private static void Sapling(GreenMesh m, System.Random g, int lod)
        {
            var trunk = GreenMesh.Arc(new Vector3(0f, -0.15f, 0f), new Vector3(0.12f, 1f, 0.05f), 3.4f, Vector3.up, 0.25f, 4);
            m.Tube(trunk, 0.05f, 0.015f, lod == 0 ? 6 : 4, Leaf.Bark, 0.4f);
            for (int i = 0; i < 16; i++)
            {
                float s = R(g, 0.35f, 1f) * 3.99f, yaw = i * 2.399f;
                var from = Vector3.Lerp(trunk[(int)s], trunk[(int)s + 1], s - (int)s);
                var twig = GreenMesh.Arc(from, Heading(yaw, R(g, 0.2f, 0.7f)), R(g, 0.4f, 0.9f), Heading(yaw, -0.2f), 0.5f, 2);
                if (lod == 0) m.Tube(twig, 0.01f, 0.004f, 3, Leaf.Stem, 0.3f);
                int leaves = lod == 0 ? 7 : lod == 1 ? 3 : 1;
                float grow = lod == 0 ? 1f : lod == 1 ? 1.6f : 3f;
                for (int k = 0; k < leaves; k++)
                {
                    var at = Vector3.Lerp(twig[1], twig[2], k / (float)leaves);
                    float l = R(g, 0.16f, 0.28f) * grow;
                    m.Blade(at, Heading(yaw + (k % 2 == 0 ? 1.2f : -1.2f) + R(g, -0.4f, 0.4f), R(g, -0.5f, 0.3f)), l, l * 0.5f, 0.6f, 0.25f,
                        lod == 0 ? 3 : 1, k % 5 == 0 ? Leaf.Young : Leaf.Dark, R(g, -25f, 25f), lod == 2);
                }
            }
        }

        private static void Bamboo(GreenMesh m, System.Random g, int lod)
        {
            const int Culms = 17;
            for (int i = 0; i < Culms; i++)
            {
                float yaw = i * 2.399f, r = R(g, 0.05f, 0.55f), h = R(g, 4.5f, 8.5f), lean = r * R(g, 0.1f, 0.32f);
                var at = Heading(yaw, 0f) * r + Vector3.down * 0.15f;
                var dir = Vector3.up + Heading(yaw, 0f) * lean;
                var pts = GreenMesh.Arc(at, dir, h, Heading(yaw, 0f), R(g, 0.15f, 0.55f), lod == 0 ? 8 : lod == 1 ? 4 : 2);
                if (lod < 2 || i % 2 == 0) m.Tube(pts, R(g, 0.03f, 0.05f) * (lod == 2 ? 1.6f : 1f), 0.008f, lod == 0 ? 6 : 3, Leaf.Stem, 1f);
                int sprays = lod == 0 ? 18 : lod == 1 ? 9 : 3;
                float grow = lod == 0 ? 1f : lod == 1 ? 1.8f : 3.2f;
                for (int k = 0; k < sprays; k++)
                {
                    float s = R(g, 0.3f, 1f) * (pts.Length - 1.01f);
                    var from = Vector3.Lerp(pts[(int)s], pts[(int)s + 1], s - (int)s);
                    float a = R(g, 0f, Tau), l = R(g, 0.24f, 0.42f) * grow;
                    from += Heading(a, 0f) * R(g, 0.03f, 0.3f);
                    m.Blade(from, Heading(a + R(g, -0.6f, 0.6f), R(g, -0.7f, 0.35f)), l, l * 0.17f, R(g, 0.3f, 1f), 0.4f,
                        1, k % 8 == 0 ? Leaf.BladeBrown : Leaf.Blade, R(g, -40f, 40f), true);
                }
            }
        }

        private static void Thicket(GreenMesh m, System.Random g, int lod, float radius, float height, Leaf a, Leaf b)
        {
            int n = lod == 0 ? 64 : lod == 1 ? 24 : 9;
            float size = lod == 0 ? 0.62f : lod == 1 ? 1.0f : 1.7f;
            for (int i = 0; i < n; i++)
            {
                float yaw = R(g, 0f, Tau), h = R(g, 0.05f, 1f), r = radius * Mathf.Sqrt(R(g, 0.05f, 1f)) * (1f - h * h * 0.5f);
                var at = Heading(yaw, 0f) * r + Vector3.up * (h * height);
                var outward = new Vector3(at.x, height * (h - 0.45f), at.z);
                var face = outward.normalized + new Vector3(R(g, -0.8f, 0.8f), R(g, -0.3f, 0.9f), R(g, -0.8f, 0.8f));
                float s = size * R(g, 0.75f, 1.3f);
                m.Card(at, face, s, s * R(g, 0.8f, 1.1f), R(g, -180f, 180f), outward, i % 4 == 0 ? b : a, lod < 2);
            }
            // leaves of their own shape stand out of the mass, so the near face is not all cards
            if (lod == 0)
                for (int i = 0; i < 34; i++)
                {
                    float yaw = R(g, 0f, Tau), h = R(g, 0.08f, 0.9f), r = radius * R(g, 0.8f, 1.12f) * (1f - h * h * 0.45f);
                    float l = R(g, 0.22f, 0.42f);
                    m.Blade(Heading(yaw, 0f) * r + Vector3.up * (h * height), Heading(yaw + R(g, -0.8f, 0.8f), R(g, -0.4f, 0.7f)), l, l * 0.52f,
                        R(g, 0.4f, 1.1f), 0.25f, 3, i % 6 == 0 ? Leaf.Young : Leaf.Dark, R(g, -35f, 35f), lod > 0);
                }
        }

        /// <summary>Leaf sprays in clusters round a centre at the origin, with the boughs that carry them.</summary>
        private static void Cluster(GreenMesh m, System.Random g, int lod, Vector3 centre, float radius, float depth, int cards, Leaf a, Leaf b)
        {
            int n = lod == 0 ? cards : lod == 1 ? Mathf.Max(2, cards / 3) : Mathf.Max(1, cards / 7);
            float size = radius * (lod == 0 ? 0.62f : lod == 1 ? 1.02f : 1.55f);
            for (int i = 0; i < n; i++)
            {
                var d = new Vector3(R(g, -1f, 1f), R(g, -0.7f, 1f), R(g, -1f, 1f)).normalized;
                var at = centre + Vector3.Scale(d, new Vector3(radius, depth, radius)) * R(g, 0.35f, 1f);
                var face = d * 0.5f + new Vector3(R(g, -0.5f, 0.5f), R(g, 0.2f, 1f), R(g, -0.5f, 0.5f));
                float s = size * R(g, 0.7f, 1.2f);
                m.Card(at, face, s, s * R(g, 0.75f, 1.05f), R(g, -180f, 180f), d, d.y > 0.35f ? b : a, lod == 0);
            }
        }

        /// <summary>The crown of a great tree; the origin is where its trunk splits.</summary>
        private static void Crown(GreenMesh m, System.Random g, int lod, float radius, float depth, int clumps, Leaf a, Leaf b)
        {
            const int Boughs = 7;
            for (int i = 0; i < Boughs; i++)
            {
                float yaw = i * 2.399f, reach = radius * R(g, 0.55f, 0.95f);
                var pts = GreenMesh.Arc(new Vector3(0f, -0.4f, 0f), Heading(yaw, R(g, 0.5f, 1.1f)), reach, Heading(yaw, 0.05f), 0.7f, lod == 2 ? 2 : 4);
                m.Tube(pts, 0.17f, 0.035f, lod == 0 ? 6 : 3, Leaf.Bark, 0.7f);
                var end = pts[pts.Length - 1];
                Cluster(m, g, lod, end, radius * 0.36f, depth * 0.34f, 13, a, b);
                Cluster(m, g, lod, Vector3.Lerp(pts[1], end, 0.5f) + new Vector3(R(g, -1f, 1f), R(g, 0.3f, 1.4f), R(g, -1f, 1f)), radius * 0.3f, depth * 0.3f, 9, b, a);
            }
            Cluster(m, g, lod, Vector3.up * (depth * 0.75f), radius * 0.5f, depth * 0.4f, clumps / 2, b, a);
            // strings of leaves hang from the rim
            if (lod == 0)
                for (int i = 0; i < 26; i++)
                {
                    float yaw = R(g, 0f, Tau), r = radius * R(g, 0.4f, 0.95f), len = R(g, 0.8f, 2.6f);
                    var from = Heading(yaw, 0f) * r + Vector3.up * R(g, 0.1f, 1.2f);
                    m.Blade(from, Vector3.down + Heading(yaw, 0f) * 0.12f, len, len * 0.24f, 0.2f, 0.1f, 3, Leaf.Fern, R(g, 0f, 180f), true);
                }
        }

        private static void Tree(GreenMesh m, System.Random g, int lod, float height, Leaf a, Leaf b)
        {
            var trunk = GreenMesh.Arc(new Vector3(0f, -0.4f, 0f), new Vector3(0.07f, 1f, 0.02f), height * 0.82f, Vector3.up, 0.15f, lod == 2 ? 2 : 5);
            m.Tube(trunk, height * 0.028f, height * 0.01f, lod == 0 ? 9 : lod == 1 ? 6 : 4, Leaf.Bark, 0.8f);
            var top = trunk[trunk.Length - 1];
            for (int i = 0; i < 6; i++)
            {
                float yaw = i * 2.399f, s = R(g, 0.55f, 0.95f) * (trunk.Length - 1.01f);
                var from = Vector3.Lerp(trunk[(int)s], trunk[(int)s + 1], s - (int)s);
                var pts = GreenMesh.Arc(from, Heading(yaw, R(g, 0.3f, 0.9f)), height * R(g, 0.2f, 0.34f), Heading(yaw, 0.1f), 0.5f, 2);
                if (lod < 2) m.Tube(pts, height * 0.009f, height * 0.002f, lod == 0 ? 5 : 3, Leaf.Bark, 0.5f);
                Cluster(m, g, lod, pts[2], height * 0.17f, height * 0.1f, 15, a, b);
            }
            Cluster(m, g, lod, top + Vector3.up * (height * 0.08f), height * 0.24f, height * 0.16f, 20, b, a);
            // growth lower down the trunk
            for (int i = 0; i < 4; i++)
            {
                float s = R(g, 0.25f, 0.6f) * (trunk.Length - 1.01f), yaw = i * 1.9f;
                Cluster(m, g, lod, Vector3.Lerp(trunk[(int)s], trunk[(int)s + 1], s - (int)s) + Heading(yaw, 0f) * (height * 0.09f),
                    height * 0.1f, height * 0.08f, 8, a, b);
            }
        }
    }
}
