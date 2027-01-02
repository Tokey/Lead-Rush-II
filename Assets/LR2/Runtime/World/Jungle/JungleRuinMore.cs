using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>The second pass over the made things: broken slabs, the furnished radio house, the dressed passage, rusted steel and
    /// broken concrete at the bridge, the mess inside the wreck and the gear of the camp.</summary>
    internal sealed partial class Ruin
    {
        // ------------------------------------------------------------ broken stone

        /// <summary>A slab broken into three or four pieces with jagged faces, each settled its own way; fits the box of size at q.</summary>
        private void BrokenSlab(Vector3 at, Vector3 size, Quaternion q, RM m)
        {
            bool alongX = size.x >= size.z;
            float len = alongX ? size.x : size.z, wide = alongX ? size.z : size.x, half = size.y * 0.5f;
            var turn = alongX ? q : q * Yaw(-90f);
            int pieces = len > 2.6f ? 4 : 3;
            const int S = 5;
            var cut = new float[pieces + 1, S + 1];
            for (int i = 0; i <= pieces; i++)
            {
                float u = -len * 0.5f + len * i / pieces + (i > 0 && i < pieces ? F(-0.12f, 0.12f) : 0f), slant = i > 0 && i < pieces ? F(-0.22f, 0.22f) : 0f;
                for (int k = 0; k <= S; k++)
                    cut[i, k] = u + slant * (k / (float)S - 0.5f) + (i > 0 && i < pieces ? F(-0.09f, 0.09f) : F(-0.04f, 0.04f));
            }
            K.World();
            for (int i = 0; i < pieces; i++)
            {
                Vector3 mid = new Vector3(-len * 0.5f + len * (i + 0.5f) / pieces, F(-0.035f, 0.015f), F(-0.04f, 0.04f));
                var own = Quaternion.Euler(F(-4f, 4f), F(-4f, 4f), F(-5f, 5f));
                Vector3 P(float x, float y, float z) => at + turn * (mid + own * (new Vector3(x, y, z) - new Vector3(mid.x, 0f, 0f)));
                Vector3 up = turn * own * Vector3.up, right = turn * own * Vector3.right, fwd = turn * own * Vector3.forward;
                K.Use(Chance(0.3f) ? RM.Stone : m);
                Vector3 V(int side, int k, float y, float wob)
                {
                    float x = cut[i + side, k] + (side == 0 ? 0.022f : -0.022f) + wob, z = -wide * 0.5f + wide * k / S;
                    return P(x, y, z);
                }
                for (int k = 0; k < S; k++)
                {
                    foreach (float y in new[] { -half, half }) K.Quad(V(0, k, y, 0f), V(1, k, y, 0f), V(1, k + 1, y, 0f), V(0, k + 1, y, 0f), up * Mathf.Sign(y));
                    for (int side = 0; side < 2; side++)
                    {
                        float o = side == 0 ? -1f : 1f, w0 = o * (0.03f + 0.02f * Mathf.Sin(k * 2.7f + i)), w1 = o * (0.03f + 0.02f * Mathf.Sin((k + 1) * 2.7f + i));
                        K.Quad(V(side, k, half, 0f), V(side, k + 1, half, 0f), V(side, k + 1, 0f, w1), V(side, k, 0f, w0), right * o);
                        K.Quad(V(side, k, 0f, w0), V(side, k + 1, 0f, w1), V(side, k + 1, -half, -o * 0.03f), V(side, k, -half, -o * 0.03f), right * o);
                    }
                }
                foreach (int k in new[] { 0, S })
                    K.Quad(V(0, k, -half, 0f), V(1, k, -half, 0f), V(1, k, half, 0f), V(0, k, half, 0f), fwd * (k == 0 ? -1f : 1f));
                float cx = (cut[i, S / 2] + cut[i + 1, S / 2]) * 0.5f, w = cut[i + 1, S / 2] - cut[i, S / 2];
                if (i == 1 && w > 0.4f)
                {
                    Motif(Rng.Next(7), P(cx, -half - 0.005f, 0f), right, fwd, -up, w * 0.75f, wide * 0.55f);
                    Motif(5, P(cx, half + 0.005f, 0f), right, -fwd, up, w * 0.6f, wide * 0.4f);
                }
                if (Chance(0.7f)) Moss(P(cx, half + 0.004f, F(-0.2f, 0.2f)), up, w * 0.45f, wide * 0.25f);
            }
            Vector3 low = at, end = at;
            for (int s = -1; s <= 1; s += 2)
            {
                end = at + turn * new Vector3(s * len * 0.5f, 0f, 0f);
                if (s < 0 || end.y < low.y) low = end;
            }
            Rubble(new Vector3(low.x, low.y - half - 0.02f, low.z), 0.75f, 16, 0.26f, m);
            for (int i = 0; i < 3; i++)
            {
                Vector3 from = low + turn * new Vector3(0f, half, F(-wide, wide) * 0.45f);
                K.Use(RM.WoodDark, true);
                K.Tube(new[] { from, from + new Vector3(F(-0.3f, 0.3f), 0.06f, F(-0.3f, 0.3f)), from + new Vector3(F(-0.7f, 0.7f), -0.45f, F(-0.7f, 0.7f)) }, 0.022f, 0.006f, 4);
            }
        }

        // ------------------------------------------------------------ the radio house

        public void HutFill()
        {
            K.World();
            const float Y = HutY;
            // map table with papers, pins and a lamp
            var t = new Vector3(40.9f, Y, -15.7f);
            Solid("MapTable", t + Vector3.up * 0.4f, new Vector3(1.0f, 0.8f, 1.5f), Yaw(8f), SurfaceType.Wood);
            K.Use(RM.Wood);
            Block(t + Vector3.up * 0.78f, new Vector3(1.02f, 0.06f, 1.52f), Yaw(8f), 0.01f, 0.1f);
            K.Use(RM.WoodDark);
            foreach (float x in new[] { -0.42f, 0.42f })
                foreach (float z in new[] { -0.66f, 0.66f }) Block(t + Yaw(8f) * new Vector3(x, 0.38f, z), new Vector3(0.08f, 0.76f, 0.08f), Yaw(8f), 0.01f, 0f);
            K.Use(RM.Paper, true);
            K.Box(t + Vector3.up * 0.815f, new Vector3(0.78f, 0.004f, 1.1f), Yaw(14f));
            K.Use(RM.Black, true);
            for (int i = 0; i < 18; i++) { Vector3 p = t + new Vector3(F(-0.3f, 0.3f), 0.82f, F(-0.45f, 0.45f)); K.Rod(p, p + new Vector3(F(-0.14f, 0.14f), 0f, F(-0.14f, 0.14f)), 0.003f, 3, false); }
            // headphones left on it
            K.Cable(t + new Vector3(-0.18f, 0.83f, 0.3f), t + new Vector3(0.02f, 0.83f, 0.3f), -0.1f, 0.012f, 8);
            K.Rod(t + new Vector3(-0.18f, 0.81f, 0.3f), t + new Vector3(-0.18f, 0.86f, 0.3f), 0.045f, 9);
            K.Rod(t + new Vector3(0.02f, 0.81f, 0.3f), t + new Vector3(0.02f, 0.86f, 0.3f), 0.045f, 9);
            K.Cable(t + new Vector3(0.02f, 0.83f, 0.3f), new Vector3(41.5f, Y + 0.02f, -13f), 0.45f, 0.006f);
            Lantern(t + new Vector3(0.3f, 0.81f, -0.5f));
            // a chair on its side
            var cq = Quaternion.Euler(0f, 35f, 90f);
            var c = new Vector3(39.9f, Y + 0.22f, -16.9f);
            K.Use(RM.WoodDark);
            Block(c, new Vector3(0.44f, 0.05f, 0.44f), cq, 0.008f, 0f);
            foreach (float x in new[] { -0.18f, 0.18f })
                foreach (float z in new[] { -0.18f, 0.18f }) K.Box(c + cq * new Vector3(x, z < 0f ? 0.02f : -0.23f, z), new Vector3(0.045f, z < 0f ? 0.94f : 0.46f, 0.045f), cq);
            Block(c + cq * new Vector3(0f, 0.34f, -0.19f), new Vector3(0.4f, 0.12f, 0.03f), cq, 0.006f, 0f);
            // cots
            Cot(new Vector3(42.3f, Y, -17.3f), 3f);
            Cot(new Vector3(36.75f, Y, -12.1f - 0.05f), 178f);
            K.World();
            // steel locker, one door open
            var l = new Vector3(42.55f, Y, -12.9f);
            Solid("Locker", l + Vector3.up * 0.95f, new Vector3(0.55f, 1.9f, 1.0f), SurfaceType.Metal);
            K.Use(RM.Olive);
            Block(l + Vector3.up * 0.95f, new Vector3(0.52f, 1.9f, 1.0f), Quaternion.identity, 0.02f, 0.05f);
            K.Use(RM.Black, true);
            K.Box(l + new Vector3(-0.265f, 1.0f, 0.25f), new Vector3(0.008f, 1.7f, 0.42f));
            K.Use(RM.Olive);
            Block(l + new Vector3(-0.45f, 1.0f, 0.55f), new Vector3(0.42f, 1.72f, 0.02f), Yaw(-25f), 0.006f, 0f);
            K.Use(RM.Iron, true);
            for (int i = 0; i < 5; i++) K.Box(l + new Vector3(-0.27f, 1.55f + i * 0.05f, -0.25f), new Vector3(0.006f, 0.016f, 0.3f));
            // stacked stores by the south wall
            Crate(new Vector3(36.75f, Y, -20.4f), 92f, new Vector3(0.85f, 0.55f, 0.6f), true, true);
            Crate(new Vector3(36.75f, Y + 0.55f, -20.45f), 80f, new Vector3(0.7f, 0.45f, 0.5f), true, false);
            Crate(new Vector3(38.3f, Y, -20.6f), -6f, new Vector3(1.0f, 0.6f, 0.65f), true, false);
            for (int i = 0; i < 6; i++) AmmoTin(new Vector3(40.9f + (i % 3) * 0.32f, Y + (i / 3) * 0.21f, -20.75f), F(-6f, 6f));
            Jerrycan(new Vector3(42.4f, Y, -20.7f), 15f);
            Jerrycan(new Vector3(42.1f, Y, -20.75f), -8f);
            // paper, brass and the mud that boots brought in
            K.Use(RM.Paper, true);
            for (int i = 0; i < 46; i++) K.Box(new Vector3(F(37.6f, 42.3f), Y + 0.006f + i * 0.0001f, F(-19.5f, -11.6f)), new Vector3(F(0.09f, 0.2f), 0.002f, F(0.12f, 0.28f)), Yaw(F(0f, 180f)));
            K.Use(RM.Rust, true);
            for (int i = 0; i < 140; i++)
            {
                var p = new Vector3(F(39.4f, 42.7f), Y + 0.008f, F(-18.5f, -14.5f)) + (i % 2 == 0 ? Vector3.zero : new Vector3(0f, 0f, 3f));
                var d = Yaw(F(0f, 360f)) * Vector3.forward * 0.022f;
                K.Rod(p - d, p + d, 0.006f, 4);
            }
            K.Use(RM.Earth, true);
            for (int i = 0; i < 70; i++)
            {
                float u = F(0f, 1f) * F(0f, 1f);
                K.Box(new Vector3(36.15f + u * 4f, Y + 0.004f + i * 0.00005f, -15.85f + F(-1.3f, 1.3f) * (0.5f + u)), new Vector3(F(0.05f, 0.24f) * (1f - u * 0.6f), 0.003f, F(0.04f, 0.14f)), Yaw(F(0f, 180f)));
            }
            // shot through the walls
            Burst(new Vector3(42.9f, Y + 1.3f, -17.8f), Vector3.left, 0.7f, 9, RM.Alloy);
            Burst(new Vector3(39.2f, Y + 1.5f, -10.9f), Vector3.back, 0.9f, 11, RM.Alloy);
            Burst(new Vector3(36.1f, Y + 1.2f, -12.6f), Vector3.right, 0.5f, 7, RM.Alloy);
        }

        // ------------------------------------------------------------ the passage

        public void PassageDress()
        {
            float pm = (P0 + P1) * 0.5f;
            // water and silt along the middle
            K.World();
            K.Use(RM.Earth, true);
            K.Sheet((u, v) =>
            {
                float x = Mathf.Lerp(Wx + 0.4f, Ex - 0.4f, u), w = 0.18f + 0.34f * Mathf.PerlinNoise(x * 0.9f, 3f);
                return new Vector3(x, Cy + 0.033f + 0.004f * Mathf.Sin(v * 3.14f), pm + Mathf.Sin(x * 0.7f) * 0.2f + (v - 0.5f) * w * 2f);
            }, 60, 3, 0.002f);
            for (int i = 0; i < 70; i++)
            {
                bool north = i % 2 == 0;
                float x = F(Wx + 0.5f, Ex - 0.5f), z = north ? P1 - 0.012f : P0 + 0.012f;
                Moss(new Vector3(x, Cy + F(0.02f, 0.4f), z), north ? Vector3.back : Vector3.forward, F(0.15f, 0.45f), F(0.08f, 0.25f));
            }
            // drifts at both mouths, a few fallen and pushed out stones
            foreach (float x in new[] { Wx + 0.7f, Ex - 0.7f })
            {
                Litter(new Vector3(x, Cy + 0.03f, pm), 0.9f, 20);
                Rubble(new Vector3(x + F(-0.3f, 0.3f), Cy + 0.02f, P0 + 0.25f), 0.35f, 14, 0.24f, RM.StoneDark);
            }
            foreach (float x in new[] { -31.1f, -29.2f, -27.6f, -25.1f, -22.4f, -20.7f })
            {
                bool north = Chance(0.5f);
                K.Use(RM.Stone);
                Block(new Vector3(x, PassTop - 0.02f, pm + F(-0.3f, 0.3f)), new Vector3(F(0.4f, 0.6f), 0.3f, F(0.5f, 0.9f)), Quaternion.Euler(F(-9f, 9f), F(-25f, 25f), F(-12f, 12f)), 0.05f, 0.5f);
                Block(new Vector3(x + 0.9f, Cy + 0.12f, north ? P1 - 0.22f : P0 + 0.22f), new Vector3(0.55f, 0.28f, 0.36f), Quaternion.Euler(F(-14f, 14f), F(-20f, 20f), F(-10f, 10f)), 0.04f, 0.5f);
                // roots through the crack and a web in the corner
                K.Use(RM.WoodDark, true);
                for (int i = 0; i < 6; i++)
                {
                    var from = new Vector3(x + F(-0.25f, 0.25f), PassTop, i < 3 ? P0 + 0.08f : P1 - 0.08f);
                    K.Tube(new[] { from, from + new Vector3(F(-0.1f, 0.1f), -F(0.2f, 0.5f), F(-0.05f, 0.05f)), from + new Vector3(F(-0.2f, 0.2f), -F(0.5f, 1.3f), F(-0.08f, 0.08f)) }, 0.016f, 0.004f, 4);
                }
                K.Use(RM.Paper, true);
                var corner = new Vector3(x - 0.7f, PassTop - 0.02f, north ? P1 - 0.02f : P0 + 0.02f);
                float into = north ? -1f : 1f;
                for (int i = 0; i < 6; i++) K.Cable(corner + new Vector3(i * 0.09f - 0.25f, 0f, 0f), corner + new Vector3(F(-0.05f, 0.05f), -0.55f + i * 0.08f, into * (0.02f + i * 0.07f)), 0.03f, 0.0012f, 4);
            }
            // niches: a dark recess in a worn frame
            foreach (var (x, north) in new[] { (-27.3f, true), (-23.9f, false) })
            {
                float z = north ? P1 : P0, o = north ? -1f : 1f;
                K.Use(RM.Black, true);
                K.Box(new Vector3(x, Cy + 1.25f, z + o * 0.02f), new Vector3(0.44f, 0.55f, 0.012f));
                K.Use(RM.Stone, true);
                Block(new Vector3(x, Cy + 1.57f, z + o * 0.03f), new Vector3(0.66f, 0.12f, 0.12f), Yaw(F(-2f, 2f)), 0.025f, 0.6f);
                Block(new Vector3(x, Cy + 0.94f, z + o * 0.04f), new Vector3(0.6f, 0.09f, 0.14f), Yaw(F(-2f, 2f)), 0.02f, 0.6f);
                foreach (float s in new[] { -0.27f, 0.27f }) Block(new Vector3(x + s, Cy + 1.25f, z + o * 0.025f), new Vector3(0.11f, 0.56f, 0.09f), Quaternion.identity, 0.02f, 0.6f);
                Rubble(new Vector3(x, Cy + 1.0f, z + o * 0.06f), 0.1f, 3, 0.09f);
            }
        }

        // ------------------------------------------------------------ the bridge

        public void BridgeBreaks()
        {
            K.World();
            // broken concrete with bare bars at the foot of both abutments, by the water
            foreach (var (x, way) in new[] { (-9.45f, 1f), (9.05f, -1f) })
                for (int i = 0; i < 11; i++)
                {
                    float z = F(-3.5f, 3.5f), y = i < 6 ? F(1.6f, 2.0f) : F(-0.75f, -0.15f);
                    K.Use(RM.StoneNew);
                    Block(new Vector3(x + way * F(-0.05f, 0.25f), y, z), new Vector3(F(0.2f, 0.55f), F(0.18f, 0.4f), F(0.25f, 0.7f)), Quaternion.Euler(F(-30f, 30f), F(-40f, 40f), F(-30f, 30f)), 0.05f, 0.9f);
                    K.Use(RM.Rust, true);
                    var from = new Vector3(x, y, z + F(-0.2f, 0.2f));
                    K.Tube(new[] { from, from + new Vector3(way * F(0.25f, 0.55f), F(-0.1f, 0.15f), F(-0.15f, 0.15f)), from + new Vector3(way * F(0.4f, 0.8f), F(-0.5f, 0.1f), F(-0.3f, 0.3f)) }, 0.014f, 0.012f, 5);
                }
            // the wet dark band where stone and steel stand in the river
            foreach (var (x, way) in new[] { (-9.59f, 1f), (9.19f, -1f) })
                for (float z = -3.4f; z < 3.4f; z += 0.3f) Moss(new Vector3(x, JunglePlan.WaterY + F(0.02f, 0.22f), z), Vector3.right * way, F(0.2f, 0.35f), F(0.1f, 0.25f));
            // caught driftwood
            foreach (var p in new[] { new Vector3(-4.3f, -0.34f, -3.9f), new Vector3(2.9f, -0.36f, -4.3f), new Vector3(1.3f, -0.32f, -3.1f) })
                for (int i = 0; i < 5; i++)
                {
                    K.Use(RM.WoodDark, true);
                    var a = p + new Vector3(F(-0.5f, 0.5f), F(-0.05f, 0.1f), F(-0.4f, 0.4f));
                    var d = Yaw(F(50f, 130f)) * Vector3.forward * F(0.4f, 1.0f);
                    K.Tube(new[] { a - d * 0.5f, a + Vector3.up * F(-0.04f, 0.12f), a + d * 0.5f }, F(0.03f, 0.08f), 0.012f, 6, true, 0.2f, i);
                }
        }

        // ------------------------------------------------------------ the wreck

        public void WreckMess()
        {
            K.Space(_planeAt, _planeQ);
            // drifts of mud and leaves along the walls and at the break
            for (int i = 0; i < 26; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f, z = F(-5.2f, 5.2f), rx = F(0.2f, 0.55f), rz = F(0.3f, 0.9f), h = F(0.04f, 0.14f);
                if (i > 19) z = F(-1.1f, 1.1f);
                var c = new Vector3(side * F(0.9f, 1.3f), FloorTop, z);
                K.Use(RM.Earth, true);
                K.Sheet((u, v) =>
                {
                    float a = u * Mathf.PI * 2f, r = v * (0.75f + 0.45f * Mathf.PerlinNoise(u * 6f + i, 0.5f));
                    return c + new Vector3(Mathf.Cos(a) * rx * r, h * Mathf.Max(0f, 1f - v * v) + 0.004f, Mathf.Sin(a) * rz * r);
                }, 12, 3, 0.002f);
                K.Use(Chance(0.5f) ? RM.Tarp : RM.Canvas, true);
                for (int j = 0; j < 14; j++)
                {
                    var p = c + new Vector3(F(-rx, rx), h * 0.7f + 0.012f, F(-rz, rz));
                    var d = Yaw(F(0f, 360f)) * Vector3.forward * F(0.04f, 0.09f);
                    K.Tri(p - d, p + d, p + new Vector3(d.z, 0.01f, -d.x) * 0.6f, Vector3.up);
                }
            }
            // scorch
            K.Use(RM.Black, true);
            for (int i = 0; i < 40; i++) K.Box(new Vector3(F(-0.9f, 0.9f), FloorTop + 0.006f + i * 0.0001f, F(-1.3f, 2.2f)), new Vector3(F(0.08f, 0.4f), 0.002f, F(0.06f, 0.3f)), Yaw(F(0f, 180f)));
            // torn insulation hanging, loose wiring
            for (int i = 0; i < 5; i++)
            {
                float a = F(0.5f, 2.6f), z = F(-5f, 5.2f), w = F(0.25f, 0.55f), drop = F(0.15f, 0.45f), ph = F(0f, 9f);
                // torn across, not along: seen down the hull a strip along it was edge-on and read as a pointed flag
                Vector3 top = Skin(a, z, 0.12f), along = Yaw((i % 2 == 0 ? 1f : -1f) * F(55f, 85f)) * Vector3.forward * w;
                K.Use(Chance(0.5f) ? RM.Canvas : RM.Tarp, true);
                K.Sheet((u, v) => top + along * ((u - 0.5f) * (1f + 0.3f * Mathf.Sin(v * 4f + ph) * v)) + Vector3.down * (v * drop * (0.6f + 0.9f * Mathf.PerlinNoise(u * 5f, ph))) + new Vector3(0f, 0f, 0.07f * Mathf.Sin(u * 11f + ph) * v), 8, 5, 0.006f,
                    (x, y) => y > 2 && Mathf.PerlinNoise(x * 0.8f + ph, y * 0.8f) > 0.62f);
                K.Use(RM.Black, true);
                K.Cable(top, Skin(a + F(-0.5f, 0.5f), z + F(-0.9f, 0.9f), 0.14f), F(0.2f, 0.6f), 0.008f, 7);
            }
            // seats torn from the wall, cargo thrown about
            for (int i = 0; i < 5; i++)
            {
                var p = new Vector3(F(-1.0f, 1.0f), FloorTop + 0.09f, F(-4.6f, 4.6f));
                var q = Quaternion.Euler(F(-25f, 25f), F(0f, 360f), F(-18f, 18f));
                K.Use(RM.Tarp, true);
                Block(p, new Vector3(0.42f, 0.06f, 0.5f), q, 0.015f, 0.2f);
                K.Use(RM.Alloy, true);
                K.Cable(p, p + q * new Vector3(0.3f, 0.25f, 0.4f), -0.05f, 0.016f, 4);
                K.Use(RM.WoodDark, true);
                for (int j = 0; j < 4; j++) Block(new Vector3(p.x + F(-0.4f, 0.4f), FloorTop + 0.025f, p.z + F(-0.5f, 0.5f)), new Vector3(F(0.06f, 0.12f), 0.035f, F(0.3f, 0.7f)), Yaw(F(0f, 180f)), 0.008f, 0.5f);
            }
            K.World();
        }

        // ------------------------------------------------------------ the camp

        public void CampGear()
        {
            K.World();
            // tins stacked, a few rounds spilled beside them
            foreach (var p in new[] { new Vector2(-25.9f, -28.9f), new Vector2(-33.4f, -26.6f), new Vector2(-18.2f, -30.4f) })
            {
                float yaw = F(0f, 180f);
                var q = Yaw(yaw);
                for (int i = 0; i < 5; i++)
                    AmmoTin(On(p.x, p.y) + q * new Vector3(i < 3 ? (i - 1) * 0.31f : (i - 3.5f) * 0.31f, i < 3 ? 0f : 0.21f, F(-0.02f, 0.02f)), yaw + F(-7f, 7f), i == 4);
                K.Use(RM.Rust, true);
                for (int i = 0; i < 40; i++)
                {
                    var at = On(p.x + F(-0.2f, 0.9f), p.y + F(0.15f, 0.7f), 0.01f);
                    var d = Yaw(F(0f, 360f)) * Vector3.forward * 0.024f;
                    K.Rod(at - d, at + d, 0.007f, 4);
                }
            }
            // packs and rolled bedding
            foreach (var p in new[] { new Vector2(-35.2f, -24.2f), new Vector2(-35.0f, -23.6f), new Vector2(-17.9f, -33.2f), new Vector2(-29.6f, -25.1f), new Vector2(-27.0f, -23.0f) })
            {
                var q = Yaw(F(0f, 360f));
                var at = On(p.x, p.y, 0.19f);
                K.Use(Chance(0.5f) ? RM.Tarp : RM.Canvas);
                Sack(at, q * Quaternion.Euler(0f, 0f, F(72f, 90f)), 0.5f, 0.34f, 0.26f);
                Sack(at + q * new Vector3(0f, -0.02f, 0.17f), q * Quaternion.Euler(0f, 0f, 82f), 0.24f, 0.1f, 0.2f);
                K.Use(RM.Canvas);
                var roll = at + q * new Vector3(0f, 0.3f, 0f);
                K.Rod(roll - q * Vector3.right * 0.26f, roll + q * Vector3.right * 0.26f, 0.085f, 10);
                K.Use(RM.Black, true);
                foreach (float s in new[] { -0.13f, 0.13f }) K.Rod(roll + q * Vector3.right * (s - 0.015f), roll + q * Vector3.right * (s + 0.015f), 0.09f, 10, false);
            }
            // old ash round the fire, mess tins
            K.Use(RM.StoneNew, true);
            var fire = On(-28.6f, -27.2f);
            for (int i = 0; i < 60; i++)
            {
                var d = Yaw(F(0f, 360f)) * Vector3.forward * F(0f, 0.55f);
                K.Box(On(fire.x + d.x, fire.z + d.z, 0.006f), new Vector3(F(0.02f, 0.09f), 0.006f, F(0.02f, 0.07f)), Yaw(F(0f, 180f)));
            }
            K.Use(RM.Alloy, true);
            for (int i = 0; i < 6; i++)
            {
                var at = On(fire.x + F(-1.3f, 1.3f), fire.z + F(0.7f, 1.3f), 0.02f);
                K.Tube(new[] { at, at + Vector3.up * F(0.05f, 0.1f) }, 0.055f, 0.065f, 10, false);
                K.Rod(at + Vector3.up * 0.01f, at + Yaw(F(0f, 360f)) * Vector3.forward * 0.2f, 0.007f, 4);
            }
        }

        // ------------------------------------------------------------ the stores, each stack its own

        // canvas thrown over the back and top of a crate stack: it lies on what is under it, hangs in folds, and the front crates stay bare
        private void Cover(Vector3 foot, float yaw)
        {
            var q = Yaw(yaw);
            float ph = F(0f, 9f);
            // what carries the cloth: middle x, z, half width, half depth, top
            var load = new[] { new Vector4(0f, 0f, 0.64f, 0.44f), new Vector4(0.02f, 0f, 0.47f, 0.35f), new Vector4(1.1f, 0.05f, 0.44f, 0.37f) };
            var top = new[] { 0.775f, 1.3f, 0.66f };
            Vector3 P(float u, float v)
            {
                float a = Mathf.Lerp(-0.8f, 0.78f, u), b = Mathf.Lerp(-0.6f, 0.46f, v);   // the low crates and the second stack stay bare
                if (v > 0.999f) b += (Mathf.PerlinNoise(a * 1.3f + ph, 2f) - 0.5f) * 0.18f;
                if (u < 0.001f || u > 0.999f) a += (Mathf.PerlinNoise(b * 1.6f + ph, 5f) - 0.5f) * 0.14f;
                float y = 0f, off = 0f;
                for (int k = 0; k < 3; k++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(a - load[k].x) - load[k].z), dz = Mathf.Max(0f, Mathf.Abs(b - load[k].y) - load[k].w);
                    float d = Mathf.Sqrt(dx * dx + dz * dz), h = top[k] - d * 2.3f;
                    if (h > y) { y = h; off = d; }
                }
                float hang = Mathf.Clamp01(off * 4f);
                float fold = Mathf.Sin(a * 15f + Mathf.PerlinNoise(b * 3f, ph) * 4f) * Mathf.Sin(b * 4f + ph);
                y += (Mathf.PerlinNoise(a * 4.5f + ph, b * 4.5f) - 0.5f) * 0.09f + fold * 0.022f;
                b += hang * Mathf.Sin(a * 13f + ph) * 0.05f * Mathf.Sign(b);
                a += hang * Mathf.Sin(b * 17f + ph) * 0.045f;
                return foot + q * new Vector3(a, Mathf.Max(0.025f + Mathf.PerlinNoise(a * 2f, b * 2f) * 0.03f, y), b);
            }
            K.World();
            K.Use(RM.Tarp);
            K.Sheet(P, 34, 22, 0.012f);
            K.Use(RM.Black, true);
            foreach (var (u, v) in new[] { (0.03f, 0.04f), (0.97f, 0.04f), (0.03f, 0.96f), (0.97f, 0.96f) })
            {
                var from = P(u, v);
                var to = foot + q * new Vector3(Mathf.Lerp(-1.15f, 1.1f, u), 0.02f, Mathf.Lerp(-0.95f, 0.75f, v));
                K.Cable(from, to, 0.02f, 0.008f, 4);
                K.Rod(to + Vector3.down * 0.05f, to + Vector3.up * 0.09f, 0.014f, 5);
            }
        }

        private void StackExtra(int i, float x, float z, float yaw)
        {
            K.World();
            if (i % 3 == 0) Cover(On(x, z, 0f), yaw);
            else if (i % 3 == 1)
            {
                Solid("Stack_Drum", On(x - 1.15f, z, 0.45f), new Vector3(0.6f, 0.9f, 0.6f), SurfaceType.Metal);
                DrumShape(On(x - 1.15f, z, 0f), Vector3.up, 0.29f, 0.9f, Chance(0.5f) ? RM.Rust : RM.Olive);
            }
            else
                for (int k = 0; k < 7; k++)
                {
                    K.Use(RM.Wood, true);
                    Block(On(x + F(-1.1f, 1.6f), z + F(0.6f, 1.2f), 0.03f), new Vector3(F(0.08f, 0.16f), 0.03f, F(0.35f, 0.95f)), Yaw(F(0f, 180f)), 0.006f, 0.6f);
                }
        }
    }
}
