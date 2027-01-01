using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>
    /// Where the cover stands. Two broken screens keep each team's camp out of the other's sight, the machines hold the middle
    /// ground, and whatever open patch is left gets something to get behind.
    /// </summary>
    public static class MarsLayout
    {
        public static void Build(MarsContext c)
        {
            var home = MarsContext.Child(c.Props, "Cover");
            Screens(c, home);
            Machines(c, home);
            Boulders(c, home);
            Fill(c, home);
        }

        /// <summary>Set down on the lowest ground of its footprint (half width, half length), so no side hangs.</summary>
        private static MarsSpot Seated(float x, float z, float yaw, float hx, float hz)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            float low = MarsPlan.GroundY(x, z);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    var p = q * new Vector3(sx * hx, 0f, sz * hz);
                    low = Mathf.Min(low, MarsPlan.GroundY(x + p.x, z + p.z));
                }
            return new MarsSpot(x, z, yaw, low - MarsPlan.GroundY(x, z) - 0.04f);
        }

        private static void Screens(MarsContext c, Transform home)
        {
            var rng = c.Rng("screens");
            var s = new MarsShape();
            // south camp: gaps at x 0..3 and 8.5..10.5
            MarsMachines.Container(c, home, s, new MarsSpot(-14.6f, -24f, 3f), 6.4f, MarsMat.PaintRust, 3f);
            MarsMachines.BlockWall(c, home, s, new MarsSpot(-5.7f, -23.6f, -4f), 11.2f, 2.9f, rng);
            MarsMachines.Tank(c, home, s, Seated(5.8f, -24.2f, 5f, 1.8f, 1.1f), 5.2f, 1.3f, MarsMat.PaintWhite);
            MarsMachines.Container(c, home, s, new MarsSpot(13.6f, -23.6f, -6f), 6.2f, MarsMat.PaintWhite, 3f);
            // north camp: gaps at x -10.5..-8.5 and -3..0
            MarsMachines.Container(c, home, s, new MarsSpot(14.6f, 24f, 183f), 6.4f, MarsMat.PaintRust, 3f);
            MarsMachines.BlockWall(c, home, s, new MarsSpot(5.7f, 23.6f, 176f), 11.2f, 2.9f, rng);
            MarsMachines.Tank(c, home, s, new MarsSpot(-5.8f, 24.2f, 185f), 5.2f, 1.3f, MarsMat.PaintRust);
            MarsMachines.Container(c, home, s, new MarsSpot(-13.6f, 23.6f, 174f), 6.2f, MarsMat.PaintWhite, 3f);
            s.FlushTo(c, 0);
        }

        private static void Machines(MarsContext c, Transform home)
        {
            var rng = c.Rng("machines");
            var s = new MarsShape();
            MarsMachines.Truck(c, home, s, new MarsSpot(17.6f, -16.5f, -9f));
            MarsMachines.Rover(c, home, s, Seated(-11.5f, 1.5f, 34f, 0.9f, 1.3f));
            MarsMachines.Excavator(c, home, s, Seated(10.8f, 6.8f, 205f, 1.4f, 2.1f));
            MarsMachines.Conveyor(c, home, s, MarsPlan.OnGround(30f, 26f, 0.9f), MarsPlan.OnGround(20f, 16.5f, 3.2f));
            MarsMachines.Pod(c, home, s, new MarsSpot(24f, 19f, 40f), MarsMat.PaintRust);
            MarsMachines.Cases(c, home, s, new MarsSpot(29f, 20f, -15f), rng);
            s.FlushTo(c, 0);

            var s2 = new MarsShape();
            MarsMachines.Sphere(c, home, s2, new MarsSpot(38f, -5f, 0f), 2.3f);
            MarsMachines.Sphere(c, home, s2, new MarsSpot(38f, 2.5f, 20f), 2.3f);
            MarsMachines.Tank(c, home, s2, new MarsSpot(38f, 10f, 90f), 4.6f, 1.1f, MarsMat.PaintRust);
            MarsMachines.Solar(c, home, s2, new MarsSpot(-36f, 29f, 140f), 3);
            MarsMachines.Solar(c, home, s2, new MarsSpot(-37f, 35f, 140f), 2);
            MarsMachines.Solar(c, home, s2, new MarsSpot(34f, -31f, -40f), 3);
            MarsMachines.Solar(c, home, s2, new MarsSpot(37f, -36f, -40f), 2);
            MarsMachines.Dish(c, home, s2, new MarsSpot(-36f, -35f, 40f), 1.8f);
            MarsMachines.Mast(c, home, s2, new MarsSpot(36f, 34f, 0f), 11f);
            MarsMachines.Mast(c, home, s2, new MarsSpot(-37f, -9f, 30f), 8f);
            MarsMachines.Container(c, home, s2, new MarsSpot(33f, 30f, -38f), 5.2f, MarsMat.PaintRust);
            MarsMachines.Container(c, home, s2, new MarsSpot(-31f, -36f, 24f), 5.2f, MarsMat.PaintWhite);
            foreach (var at in new[] { new Vector3(-38f, -24f, 90f), new Vector3(38f, 28f, 250f), new Vector3(-20f, -37f, 0f), new Vector3(20f, 37f, 180f), new Vector3(-16f, 9f, 110f), new Vector3(16f, -34f, 300f), new Vector3(-9f, -30f, 20f), new Vector3(9f, 30f, 200f) })
                MarsMachines.LampPost(c, home, s2, new MarsSpot(at.x, at.y, at.z));
            float[] drums = { -33f, -23f, -32.2f, -23.5f, -32.6f, -22.4f, 22f, -28f, 22.8f, -27.5f, -23f, 27f, 31f, -12f, 31.8f, -12.6f, 14.5f, 20f };
            for (int i = 0; i < drums.Length; i += 2)
                MarsMachines.Drum(c, home, s2, new MarsSpot(drums[i], drums[i + 1], i * 37f), i % 4 == 0 ? MarsMat.PipeOrange : MarsMat.RustMetal, i == 6);
            s2.FlushTo(c, 0);
        }

        private static void Boulders(MarsContext c, Transform home)
        {
            var rng = c.Rng("cover_boulders");
            var s = new MarsShape();
            foreach (var b in MarsPlan.Boulders)
                if (MarsScatter.Free(b.x, b.y, b.z * 0.6f) && MarsScatter.Open(b.x, b.y, b.z * 0.8f))
                    MarsRocks.Boulder(c, home, s, MarsPlan.OnGround(b.x, b.y), b.z, Mathf.Max(1.3f, b.z * b.w * 1.15f), rng);
            s.FlushTo(c, 0);
        }

        /// <summary>No open ground wider than about 7 m: each bare spot of a loose grid gets a piece.</summary>
        private static void Fill(MarsContext c, Transform home)
        {
            var rng = c.Rng("cover_fill");
            float R() => (float)rng.NextDouble();
            var s = new MarsShape();
            int made = 0;
            Physics.SyncTransforms();
            for (float gx = -36f; gx <= 37f; gx += 7.2f)
                for (float gz = -36f; gz <= 37f; gz += 7.2f)
                {
                    if (!MarsScatter.Open(gx, gz, 3.3f)) continue;
                    for (int t = 0; t < 10; t++)
                    {
                        float x = gx + R() * 4f - 2f, z = gz + R() * 4f - 2f;
                        if (!MarsScatter.Free(x, z, 1.2f) || !MarsScatter.Open(x, z, 1.8f)) continue;
                        var spot = new MarsSpot(x, z, R() * 360f);
                        switch (made % 5)
                        {
                            case 0: MarsRocks.Boulder(c, home, s, MarsPlan.OnGround(x, z), 1f + R() * 0.45f, 1.25f + R() * 0.5f, rng); break;
                            case 1: MarsMachines.Cases(c, home, s, spot, rng); break;
                            case 2: MarsRocks.Boulder(c, home, s, MarsPlan.OnGround(x, z), 0.9f + R() * 0.3f, 1.15f + R() * 0.3f, rng); break;
                            case 3: MarsMachines.Pod(c, home, s, spot, R() < 0.5f ? MarsMat.PaintRust : MarsMat.LanderHull); break;
                            default: MarsMachines.BlockWall(c, home, s, spot, 2.8f + R(), 1.25f, rng); break;
                        }
                        made++;
                        Physics.SyncTransforms();
                        break;
                    }
                }
            s.FlushTo(c, 0);
        }
    }
}
