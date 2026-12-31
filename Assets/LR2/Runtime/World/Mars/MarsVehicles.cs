using LR2.Combat;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>The heavy machines: a burnt ore truck, a survey rover, a bucket excavator, a belt conveyor.</summary>
    public static partial class MarsMachines
    {
        /// <summary>A mesh-spoked wheel with lugs; the axle runs along local x.</summary>
        public static void Tyre(MarsShape s, Vector3 at, Quaternion rot, float r, float w)
        {
            var lay = rot * Quaternion.Euler(0f, 0f, 90f);
            float h = w * 0.5f;
            s.Lathe(MarsMat.Rubber, at, lay, 24, new(r * 0.62f, -h * 0.8f), new(r * 0.9f, -h), new(r, -h * 0.72f), new(r, h * 0.72f), new(r * 0.9f, h), new(r * 0.62f, h * 0.8f));
            s.Lathe(MarsMat.DarkSteel, at, lay, 16, new(0.02f, -h * 0.9f), new(r * 0.2f, -h * 0.86f), new(r * 0.24f, -h * 0.55f), new(r * 0.62f, -h * 0.66f),
                new(r * 0.64f, h * 0.66f), new(r * 0.24f, h * 0.55f), new(r * 0.2f, h * 0.86f), new(0.02f, h * 0.9f));
            for (int i = 0; i < 20; i++)
            {
                var q = rot * Quaternion.Euler(i * 18f, 0f, 0f);
                s.Bevel(MarsMat.Rubber, at + q * new Vector3(0f, r * 1.01f, 0f), new Vector3(w * 0.92f, r * 0.09f, r * 0.13f), q, r * 0.025f);
            }
            for (int i = 0; i < 6; i++)
            {
                var q = rot * Quaternion.Euler(i * 60f, 0f, 0f);
                for (int x = -1; x <= 1; x += 2)
                    s.Bevel(MarsMat.RustMetal, at + q * new Vector3(x * h * 0.82f, r * 0.42f, 0f), new Vector3(0.05f, r * 0.4f, r * 0.1f), q, 0.012f);
            }
        }

        /// <summary>A shot-up ore haulier, burnt at the front, one wheel off.</summary>
        public static void Truck(MarsContext c, Transform home, MarsShape s, MarsSpot p)
        {
            Hit(c, home, p, 0f, 1.45f, 2.35f, 2.7f, 2.3f, 1.9f);
            Hit(c, home, p, 0f, 1.55f, -1.05f, 2.9f, 1.9f, 4.6f);
            for (int x = -1; x <= 1; x += 2)
            {
                s.Bevel(MarsMat.Char, p.P(x * 0.75f, 0.85f, 0f), new Vector3(0.18f, 0.32f, 6.4f), p.rot, 0.03f);
                foreach (float z in new[] { 2.3f, -0.9f, -2.5f })
                {
                    if (x > 0 && z > 2f) continue;
                    Tyre(s, p.P(x * 1.32f, 0.66f, z), p.rot, 0.7f, 0.5f);
                    Hit(c, home, p, x * 1.32f, 0.66f, z, 0.5f, 1.3f, 1.25f);
                    s.Tube(MarsMat.DarkSteel, 0.09f, 8, p.P(x * 0.75f, 0.66f, z), p.P(x * 1.2f, 0.66f, z));
                    s.Bevel(MarsMat.PaintRust, p.P(x * 1.3f, 1.45f, z), new Vector3(0.62f, 0.07f, 1.05f), p.rot, 0.02f);
                }
                // cab side: pillars round the broken window
                s.Bevel(MarsMat.PaintRust, p.P(x * 1.18f, 1.5f, 2.35f), new Vector3(0.12f, 0.9f, 1.75f), p.rot, 0.04f);
                foreach (float z in new[] { 1.52f, 2.35f, 3.1f })
                    s.Bevel(MarsMat.Char, p.P(x * 1.18f, 2.25f, z), new Vector3(0.11f, 0.68f, 0.1f), p.rot, 0.025f);
                s.Bevel(MarsMat.SafetyYellow, p.P(x * 1.245f, 1.7f, 2.3f), new Vector3(0.012f, 0.16f, 1.5f), p.rot, 0.004f);
                s.Tri(MarsMat.GlassDirty, p.P(x * 1.18f, 1.95f, 1.57f), p.P(x * 1.18f, 2.55f, 1.57f), p.P(x * 1.18f, 1.95f, 2.1f), p.rot * new Vector3(x, 0f, 0f));
                s.Bevel(MarsMat.LampRed, p.P(x * 0.9f, 1f, -3.38f), new Vector3(0.22f, 0.12f, 0.05f), p.rot, 0.02f);
            }
            // the wheel that came off
            Tyre(s, p.P(2.6f, 0.24f, 3.1f), p.R(0f, 25f, 84f), 0.7f, 0.5f);
            s.Bevel(MarsMat.Char, p.P(0f, 2.66f, 2.3f), new Vector3(2.5f, 0.14f, 1.85f), p.R(0f, 0f, 2f), 0.06f);
            s.Bevel(MarsMat.Char, p.P(0f, 1.35f, 3.24f), new Vector3(2.4f, 0.75f, 0.14f), p.R(-6f), 0.05f);
            s.Bevel(MarsMat.PaintRust, p.P(0f, 1.95f, 1.45f), new Vector3(2.4f, 1.3f, 0.12f), p.rot, 0.04f);
            for (int i = 0; i < 6; i++) s.Bevel(MarsMat.DarkSteel, p.P(0f, 1.08f + i * 0.11f, 3.34f), new Vector3(1.5f, 0.035f, 0.05f), p.rot, 0.008f);
            s.Bevel(MarsMat.DarkSteel, p.P(0.12f, 0.75f, 3.42f), new Vector3(2.75f, 0.28f, 0.2f), p.R(0f, 0f, -5f), 0.06f);
            s.Bevel(MarsMat.DarkSteel, p.P(-0.45f, 1.4f, 2.2f), new Vector3(0.6f, 0.9f, 0.5f), p.R(-12f), 0.1f);
            // the tipping bed with ribs
            s.Bevel(MarsMat.RustMetal, p.P(0f, 1.15f, -1.05f), new Vector3(2.65f, 0.14f, 4.5f), p.rot, 0.04f);
            for (int x = -1; x <= 1; x += 2)
            {
                s.Bevel(MarsMat.PaintRust, p.P(x * 1.36f, 1.85f, -1.05f), new Vector3(0.1f, 1.35f, 4.5f), p.R(0f, 0f, -x * 5f), 0.03f);
                for (float z = -3.1f; z <= 1.1f; z += 0.7f)
                    s.Bevel(MarsMat.RustMetal, p.P(x * 1.45f, 1.8f, z), new Vector3(0.09f, 1.4f, 0.11f), p.R(0f, 0f, -x * 5f), 0.02f);
                s.Tube(MarsMat.DarkSteel, 0.055f, 8, p.P(x * 1.43f, 2.52f, -3.3f), p.P(x * 1.43f, 2.52f, 1.2f));
            }
            s.Bevel(MarsMat.PaintRust, p.P(0f, 1.9f, 1.18f), new Vector3(2.75f, 1.55f, 0.1f), p.R(8f), 0.03f);
            s.Bevel(MarsMat.PaintRust, p.P(0f, 1.45f, -3.45f), new Vector3(2.7f, 0.75f, 0.09f), p.R(-22f), 0.03f);
            var rng = c.Rng("truck_load");
            for (int i = 0; i < 34; i++)
            {
                float r = 0.16f + (float)rng.NextDouble() * 0.3f;
                MarsRocks.Add(s, 1, i, p.P((float)rng.NextDouble() * 2f - 1f, 1.3f + (float)rng.NextDouble() * 0.45f, (float)rng.NextDouble() * 3.4f - 2.8f),
                    new Vector3(r, r * 0.8f, r), Quaternion.Euler(rng.Next(360), rng.Next(360), 0f), MarsMat.Basalt, false);
            }
            for (int i = 0; i < 14; i++)
                MarsScatter.Pock(s, p.P(1.425f, 1.45f + (float)rng.NextDouble(), (float)rng.NextDouble() * 3.8f - 2.9f), p.rot * Vector3.right, 0.02f + (float)rng.NextDouble() * 0.02f);
            MarsScatter.Drift(s, p.P(-1.6f, 0f, -0.8f), 1.3f, 3.4f, 0.3f, p.rot.eulerAngles.y);
        }

        /// <summary>A six-wheeled survey rover with a camera mast and an arm.</summary>
        public static void Rover(MarsContext c, Transform home, MarsShape s, MarsSpot p)
        {
            Hit(c, home, p, 0f, 0.85f, 0f, 1.9f, 1.15f, 2.6f);
            s.Bevel(MarsMat.PaintWhite, p.P(0f, 0.98f, 0f), new Vector3(1.35f, 0.5f, 2.2f), p.rot, 0.12f);
            s.Bevel(MarsMat.LanderGold, p.P(0f, 0.7f, 0.05f), new Vector3(1.1f, 0.18f, 1.9f), p.rot, 0.05f);
            s.Bevel(MarsMat.SolarCell, p.P(0f, 1.27f, -0.35f), new Vector3(1.6f, 0.04f, 1.3f), p.rot, 0.008f);
            s.Bevel(MarsMat.DarkSteel, p.P(0f, 1.24f, -0.35f), new Vector3(1.7f, 0.04f, 1.4f), p.rot, 0.012f);
            for (int x = -1; x <= 1; x += 2)
            {
                Vector3 pivot = p.P(x * 0.74f, 0.85f, -0.1f);
                s.Tube(MarsMat.DarkSteel, 0.055f, 8, p.P(x * 0.95f, 0.34f, 1.15f), p.P(x * 0.86f, 0.75f, 0.7f), pivot, p.P(x * 0.86f, 0.55f, -0.65f), p.P(x * 0.95f, 0.34f, -1.1f));
                s.Tube(MarsMat.DarkSteel, 0.05f, 8, p.P(x * 0.86f, 0.55f, -0.65f), p.P(x * 0.95f, 0.34f, 0.02f));
                foreach (float z in new[] { 1.15f, 0.02f, -1.1f }) Tyre(s, p.P(x * 1.02f, 0.33f, z), p.rot, 0.34f, 0.26f);
            }
            s.Tube(MarsMat.PaintWhite, 0.055f, 8, p.P(0.35f, 1.2f, 0.75f), p.P(0.35f, 2.15f, 0.8f));
            s.Bevel(MarsMat.PaintWhite, p.P(0.35f, 2.24f, 0.82f), new Vector3(0.5f, 0.2f, 0.2f), p.R(8f), 0.05f);
            for (int x = -1; x <= 1; x += 2)
                s.Lathe(MarsMat.Char, p.P(0.35f + x * 0.13f, 2.23f, 0.9f), p.R(98f), 10, new(0.055f, 0f), new(0.055f, 0.08f), new(0.03f, 0.08f), new(0f, 0.05f));
            s.Tube(MarsMat.DarkSteel, 0.05f, 8, p.P(-0.4f, 0.95f, 1.1f), p.P(-0.45f, 1.45f, 1.55f), p.P(-0.35f, 0.75f, 2f));
            s.Bevel(MarsMat.DarkSteel, p.P(-0.35f, 0.66f, 2.02f), new Vector3(0.24f, 0.2f, 0.24f), p.R(20f), 0.06f);
            s.Tube(MarsMat.DarkSteel, 0.012f, 4, p.P(-0.55f, 1.2f, -0.95f), p.P(-0.55f, 2.3f, -1.05f));
            Dishlet(s, p.P(-0.2f, 1.55f, -0.85f), p.R(-35f, 20f, 0f), 0.28f);
            s.Bevel(MarsMat.LampWarm, p.P(0.4f, 1f, 1.11f), new Vector3(0.14f, 0.07f, 0.02f), p.rot, 0.006f);
        }

        private static void Dishlet(MarsShape s, Vector3 at, Quaternion rot, float r)
        {
            s.Lathe(MarsMat.PaintWhite, at, rot, 14, new(0.03f, 0f), new(r * 0.6f, r * 0.09f), new(r, r * 0.28f));
            s.Tube(MarsMat.DarkSteel, 0.02f, 5, at, at - Vector3.up * 0.35f);
        }

        /// <summary>A tracked excavator with a boom and a toothed bucket resting on the ground.</summary>
        public static void Excavator(MarsContext c, Transform home, MarsShape s, MarsSpot p)
        {
            Hit(c, home, p, 0f, 0.55f, 0f, 3.1f, 1.2f, 4.2f);
            Hit(c, home, p, -0.2f, 1.95f, -0.5f, 2.4f, 1.6f, 2.6f);
            for (int x = -1; x <= 1; x += 2)
            {
                var belt = new[] { new Vector2(-2.1f, 0.25f), new Vector2(-1.75f, -0.06f), new Vector2(1.75f, -0.06f), new Vector2(2.15f, 0.35f), new Vector2(1.8f, 0.82f), new Vector2(-1.75f, 0.82f) };
                s.Plate(MarsMat.Rubber, p.P(x * 1.15f, 0f, 0f), p.R(0f, -90f, 0f), 0.6f, belt);
                for (float z = -1.85f; z <= 1.9f; z += 0.26f)
                {
                    s.Bevel(MarsMat.DarkSteel, p.P(x * 1.15f, 0.84f, z), new Vector3(0.66f, 0.07f, 0.13f), p.rot, 0.018f);
                    s.Bevel(MarsMat.DarkSteel, p.P(x * 1.15f, -0.06f, z), new Vector3(0.66f, 0.07f, 0.13f), p.rot, 0.018f);
                }
                for (float z = -1.55f; z <= 1.6f; z += 0.78f)
                    s.Lathe(MarsMat.RustMetal, p.P(x * 1.47f, 0.37f, z), p.R(0f, 0f, -x * 90f), 14, new(0.33f, -0.04f), new(0.34f, 0.05f), new(0.14f, 0.07f), new(0.1f, 0.14f), new(0f, 0.14f));
            }
            s.Bevel(MarsMat.DarkSteel, p.P(0f, 0.75f, 0f), new Vector3(1.8f, 0.35f, 3f), p.rot, 0.08f);
            s.Lathe(MarsMat.DarkSteel, p.P(0f, 0.9f, -0.2f), p.rot, 24, new(1f, 0f), new(1f, 0.25f), new(0f, 0.25f));
            s.Bevel(MarsMat.SafetyYellow, p.P(-0.2f, 1.62f, -0.75f), new Vector3(2.45f, 0.9f, 2.3f), p.rot, 0.18f);
            s.Bevel(MarsMat.DarkSteel, p.P(-0.2f, 1.5f, -2f), new Vector3(2.35f, 0.75f, 0.35f), p.rot, 0.14f);
            for (int i = 0; i < 7; i++) s.Bevel(MarsMat.Char, p.P(0.5f, 2.09f, -1.55f + i * 0.14f), new Vector3(0.8f, 0.03f, 0.07f), p.rot, 0.008f);
            // cab
            s.Bevel(MarsMat.SafetyYellow, p.P(-0.85f, 2.82f, 0f), new Vector3(1.05f, 0.14f, 1.3f), p.rot, 0.05f);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    s.Tube(MarsMat.DarkSteel, 0.045f, 6, p.P(-0.85f + x * 0.48f, 2.05f, z * 0.6f), p.P(-0.85f + x * 0.46f, 2.8f, z * 0.58f));
            s.Bevel(MarsMat.GlassDirty, p.P(-0.85f, 2.42f, 0.6f), new Vector3(0.9f, 0.7f, 0.02f), p.rot, 0.004f);
            s.Bevel(MarsMat.DarkSteel, p.P(-0.85f, 2.2f, -0.2f), new Vector3(0.45f, 0.6f, 0.4f), p.rot, 0.1f);
            // boom, stick, rams and bucket
            Vector3 a = p.P(0.55f, 1.7f, 0.2f), b = p.P(0.55f, 3.6f, 2.1f), d = p.P(0.55f, 1.1f, 4f);
            s.Bevel(MarsMat.SafetyYellow, (a + b) * 0.5f, new Vector3(0.34f, 0.42f, Vector3.Distance(a, b) + 0.3f), Quaternion.LookRotation(b - a), 0.1f);
            s.Bevel(MarsMat.SafetyYellow, (b + d) * 0.5f, new Vector3(0.28f, 0.32f, Vector3.Distance(b, d) + 0.2f), Quaternion.LookRotation(d - b), 0.08f);
            s.Tube(MarsMat.DarkSteel, 0.1f, 10, p.P(0.55f, 1.2f, 1.1f), Vector3.Lerp(a, b, 0.55f) - Vector3.up * 0.2f);
            s.Tube(MarsMat.PaintWhite, 0.06f, 10, Vector3.Lerp(a, b, 0.6f) + Vector3.up * 0.35f, Vector3.Lerp(b, d, 0.35f) + Vector3.up * 0.2f);
            s.Cable(MarsMat.Rubber, a + Vector3.up * 0.3f, b + Vector3.up * 0.25f, 0.15f, 0.03f);
            s.Cable(MarsMat.Rubber, b + Vector3.up * 0.2f, d + Vector3.up * 0.2f, 0.2f, 0.03f);
            var bucket = new[] { new Vector2(-0.6f, 0.7f), new Vector2(-0.75f, 0.1f), new Vector2(-0.3f, -0.4f), new Vector2(0.65f, -0.42f), new Vector2(0.2f, 0.15f), new Vector2(0.1f, 0.65f) };
            s.Plate(MarsMat.RustMetal, p.P(0.55f, 0.45f, 4.2f), p.R(0f, -90f, 0f), 1.3f, bucket);
            for (int i = -2; i <= 2; i++) s.Bevel(MarsMat.DarkSteel, p.P(0.55f + i * 0.26f, 0.05f, 4.98f), new Vector3(0.09f, 0.09f, 0.3f), p.R(8f), 0.02f);
            Hit(c, home, p, 0.55f, 0.55f, 4.2f, 1.3f, 1.2f, 1.2f);
            MarsScatter.Drift(s, p.at, 2.3f, 2.8f, 0.2f, p.rot.eulerAngles.y);
        }

        /// <summary>An ore belt on trestles, loaded with broken rock.</summary>
        public static void Conveyor(MarsContext c, Transform home, MarsShape s, Vector3 from, Vector3 to)
        {
            Vector3 run = to - from;
            var q = Quaternion.LookRotation(run);
            float len = run.magnitude;
            c.Solid(home, "Belt", (from + to) * 0.5f, new Vector3(1.2f, 0.4f, len), q, SurfaceType.Metal, null);
            s.Bevel(MarsMat.Rubber, (from + to) * 0.5f + q * new Vector3(0f, 0.06f, 0f), new Vector3(0.9f, 0.08f, len), q, 0.03f);
            for (int x = -1; x <= 1; x += 2)
                s.Bevel(MarsMat.SafetyYellow, (from + to) * 0.5f + q * new Vector3(x * 0.55f, -0.04f, 0f), new Vector3(0.09f, 0.24f, len + 0.2f), q, 0.02f);
            for (float t = 0.2f; t < len; t += 0.55f)
                s.Tube(MarsMat.DarkSteel, 0.09f, 8, from + q * new Vector3(-0.52f, -0.08f, t), from + q * new Vector3(0.52f, -0.08f, t));
            var rng = c.Rng("belt");
            for (float t = 0.3f; t < len - 0.3f; t += 0.3f)
            {
                float r = 0.08f + (float)rng.NextDouble() * 0.14f;
                MarsRocks.Add(s, 0, rng.Next(7), from + q * new Vector3((float)rng.NextDouble() * 0.5f - 0.25f, 0.1f + r * 0.5f, t), new Vector3(r, r * 0.8f, r), Quaternion.Euler(rng.Next(360), rng.Next(360), 0f), MarsMat.Basalt, false);
            }
            for (float t = 0.6f; t <= len; t += 2.4f)
            {
                Vector3 p = from + q * new Vector3(0f, -0.2f, t);
                for (int x = -1; x <= 1; x += 2)
                {
                    Vector3 foot = new Vector3(p.x, MarsPlan.GroundY(p.x, p.z) - 0.2f, p.z) + q * new Vector3(x * 0.75f, 0f, 0f);
                    Vector3 top = p + q * new Vector3(x * 0.5f, 0f, 0f);
                    s.Tube(MarsMat.DarkSteel, 0.06f, 6, foot, top);
                    c.Solid(home, "Leg", (foot + top) * 0.5f, new Vector3(0.14f, Vector3.Distance(foot, top), 0.14f), Quaternion.FromToRotation(Vector3.up, top - foot), SurfaceType.Metal, null);
                }
            }
        }
    }
}
