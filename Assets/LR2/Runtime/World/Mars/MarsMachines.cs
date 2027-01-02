using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>A thing standing on the ground: local positions are turned and set down with it.</summary>
    public readonly struct MarsSpot
    {
        public readonly Vector3 at;
        public readonly Quaternion rot;
        public MarsSpot(Vector3 ground, float yaw) { at = ground; rot = Quaternion.Euler(0f, yaw, 0f); }
        public MarsSpot(float x, float z, float yaw, float up = 0f) : this(MarsPlan.OnGround(x, z, up), yaw) { }
        public Vector3 P(float x, float y, float z) => at + rot * new Vector3(x, y, z);
        public Quaternion R(float x = 0f, float y = 0f, float z = 0f) => rot * Quaternion.Euler(x, y, z);
    }

    /// <summary>Stores and fittings of the outpost: containers, block walls, tanks, pods, crates, barrels, panels, masts, lamps.</summary>
    public static partial class MarsMachines
    {
        private static BoxCollider Hit(MarsContext c, Transform home, MarsSpot p, float x, float y, float z, float w, float h, float d, SurfaceType surface = SurfaceType.Metal) =>
            c.Solid(home, "Hit", p.P(x, y, z), new Vector3(w, h, d), p.rot, surface, null);

        private static readonly Vector2[] Octagon =
        {
            new(-0.5f, -0.25f), new(-0.25f, -0.5f), new(0.25f, -0.5f), new(0.5f, -0.25f),
            new(0.5f, 0.25f), new(0.25f, 0.5f), new(-0.25f, 0.5f), new(-0.5f, 0.25f),
        };

        /// <summary>A pressure container: corrugated sides, corner fittings, locking bars, dust on top.</summary>
        public static void Container(MarsContext c, Transform home, MarsShape s, MarsSpot p, float length, MarsMat mat, float height = 2.75f)
        {
            const float w = 2.3f;
            float h = height;
            Hit(c, home, p, 0f, h * 0.5f - 0.1f, 0f, length, h + 0.2f, w);
            s.Bevel(mat, p.P(0f, h * 0.5f, 0f), new Vector3(length - 0.16f, h - 0.12f, w - 0.16f), p.rot, 0.04f);
            for (float x = -length * 0.5f + 0.32f; x < length * 0.5f - 0.2f; x += 0.34f)
                for (int z = -1; z <= 1; z += 2)
                    s.Bevel(mat, p.P(x, h * 0.5f, z * (w * 0.5f - 0.06f)), new Vector3(0.17f, h - 0.34f, 0.06f), p.rot, 0.025f);
            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    s.Bevel(MarsMat.DarkSteel, p.P(x * (length * 0.5f - 0.08f), h * 0.5f, z * (w * 0.5f - 0.08f)), new Vector3(0.16f, h, 0.16f), p.rot, 0.03f);
                    foreach (float y in new[] { 0.1f, h - 0.08f })
                        s.Bevel(MarsMat.Char, p.P(x * (length * 0.5f - 0.08f), y, z * (w * 0.5f - 0.08f)), new Vector3(0.22f, 0.18f, 0.22f), p.rot, 0.03f);
                }
                for (int z = -3; z <= 3; z += 2)
                {
                    s.Tube(MarsMat.DarkSteel, 0.025f, 6, p.P(x * (length * 0.5f - 0.04f), 0.2f, z * 0.24f), p.P(x * (length * 0.5f - 0.04f), h - 0.2f, z * 0.24f));
                    s.Bevel(MarsMat.DarkSteel, p.P(x * (length * 0.5f - 0.02f), 1.1f, z * 0.24f + 0.09f), new Vector3(0.05f, 0.05f, 0.2f), p.rot, 0.01f);
                }
            }
            foreach (float y in new[] { 0.1f, h - 0.07f })
                for (int z = -1; z <= 1; z += 2)
                    s.Bevel(MarsMat.DarkSteel, p.P(0f, y, z * (w * 0.5f - 0.07f)), new Vector3(length - 0.2f, 0.14f, 0.14f), p.rot, 0.03f);
            s.Bevel(MarsMat.SafetyYellow, p.P(length * 0.22f, h * 0.72f, 0f), new Vector3(0.9f, 0.22f, w - 0.02f), p.rot, 0.01f);
            s.Bevel(MarsMat.Regolith, p.P(0.2f, h - 0.03f, 0f), new Vector3(length - 0.7f, 0.035f, w - 0.5f), p.rot, 0.012f);
            MarsScatter.Drift(s, p.at, length * 0.62f, w * 1.1f, 0.22f, p.rot.eulerAngles.y);
        }

        /// <summary>A wall of sintered regolith blocks, fused and chipped, in a steel frame with dust banked at the foot.</summary>
        public static void BlockWall(MarsContext c, Transform home, MarsShape s, MarsSpot p, float length, float height, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            Hit(c, home, p, 0f, height * 0.5f - 0.1f, 0f, length, height + 0.2f, 0.66f, SurfaceType.Concrete);
            // big pressed blocks, not bricks: courses about 0.6 m, each block its own length, lean and wear
            int rows = Mathf.Max(2, Mathf.RoundToInt(height / 0.6f));
            float bh = (height - 0.08f) / rows;
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / 2.8f));
            float bay = length / bays;
            var blocks = new MarsShape();
            s.Bevel(MarsMat.Char, p.P(0f, height * 0.5f - 0.08f, 0f), new Vector3(length - 0.06f, height - 0.14f, 0.4f), p.rot, 0.02f);
            for (int b = 0; b < bays; b++)
            {
                float left = -length * 0.5f + b * bay;
                for (int r = 0; r < rows; r++)
                {
                    float y = r * bh + bh * 0.5f - 0.02f;
                    float cut = (r + b) % 2 == 0 ? 0.36f + R() * 0.16f : 0.6f + R() * 0.1f;
                    for (int half = 0; half < 2; half++)
                    {
                        float x0 = left + (half == 0 ? 0f : bay * cut), x1 = left + (half == 0 ? bay * cut : bay);
                        var mat = R() < 0.3f ? MarsMat.SinterDark : R() < 0.08f ? MarsMat.Concrete : MarsMat.Sinter;
                        // here and there the top course has lost a block: a stump of it is left
                        if (r == rows - 1 && R() < 0.07f)
                        {
                            MarsRocks.Add(s, 2, b + half, p.P((x0 + x1) * 0.5f, r * bh, 0f), new Vector3((x1 - x0) * 0.42f, bh * 0.4f, 0.24f), p.R(0f, R() * 12f - 6f, R() * 16f - 8f), mat, false);
                            continue;
                        }
                        blocks.Chipped(mat, p.P((x0 + x1) * 0.5f, y, (R() - 0.5f) * 0.05f), new Vector3(x1 - x0 - 0.035f, bh - 0.03f, 0.58f + R() * 0.07f),
                            p.R((R() - 0.5f) * 0.8f, (R() - 0.5f) * 1.2f, (R() - 0.5f) * 0.5f), rng);
                    }
                }
            }
            blocks.Smooth(24f);
            blocks.FlushTo(c, 0);
            // the frame: a post between the bays, bolted, with a channel along the top
            for (int b = 0; b <= bays; b++)
            {
                float x = Mathf.Clamp(-length * 0.5f + b * bay, -length * 0.5f + 0.07f, length * 0.5f - 0.07f);
                for (int z = -1; z <= 1; z += 2)
                {
                    s.Bevel(MarsMat.RustMetal, p.P(x, height * 0.5f - 0.05f, z * 0.34f), new Vector3(0.14f, height - 0.06f, 0.06f), p.rot, 0.015f);
                    s.Bevel(MarsMat.DarkSteel, p.P(x, 0.06f, z * 0.38f), new Vector3(0.3f, 0.14f, 0.16f), p.rot, 0.02f);
                    for (float y = 0.3f; y < height - 0.1f; y += 0.58f)
                        s.Bevel(MarsMat.DarkSteel, p.P(x, y, z * 0.378f), new Vector3(0.055f, 0.055f, 0.03f), p.rot, 0.012f);
                }
                s.Bevel(MarsMat.DarkSteel, p.P(x, height - 0.04f, 0f), new Vector3(0.18f, 0.13f, 0.76f), p.rot, 0.025f);
            }
            s.Bevel(MarsMat.DarkSteel, p.P(0f, height - 0.045f, 0f), new Vector3(length, 0.08f, 0.68f), p.rot, 0.02f);
            s.Bevel(MarsMat.Regolith, p.P((R() - 0.5f) * 0.2f, height + 0.002f, 0f), new Vector3(length * 0.92f, 0.018f, 0.5f), p.rot, 0.007f);
            // fallen chips and banked dust on both sides
            for (int i = 0; i < 16; i++)
            {
                float r = 0.04f + R() * R() * 0.18f;
                MarsRocks.Add(s, 1, i, p.P((R() - 0.5f) * length, r * 0.3f, (R() < 0.5f ? -1f : 1f) * (0.38f + R() * R() * 0.8f)), new Vector3(r * 1.5f, r * 0.8f, r),
                    p.R(R() * 40f, R() * 360f, R() * 40f), MarsMat.SinterDark);
            }
            Vector3 right = p.rot * Vector3.right, fwd = p.rot * Vector3.forward;
            for (float x = -length * 0.5f + 0.8f; x < length * 0.5f; x += 1.6f)
                for (int z = -1; z <= 1; z += 2)
                    if (R() < 0.75f) MarsScatter.Drift(s, p.at + right * (x + R() * 0.6f - 0.3f) + fwd * (z * 0.36f), 0.7f + R() * 0.8f, 0.4f + R() * 0.5f, 0.1f + R() * 0.2f, p.rot.eulerAngles.y);
        }

        /// <summary>A lying pressure tank on two saddles with a valve and a ladder.</summary>
        public static void Tank(MarsContext c, Transform home, MarsShape s, MarsSpot p, float length, float r, MarsMat mat)
        {
            Hit(c, home, p, 0f, r + 0.2f, 0f, length, r * 2f + 0.5f, r * 1.75f);
            var lay = p.R(0f, 0f, -90f);
            float half = length * 0.5f, cy = r + 0.45f;
            s.Lathe(mat, p.P(0f, cy, 0f), lay, 24, new(0.02f, -half), new(r * 0.55f, -half + 0.12f), new(r * 0.86f, -half + 0.34f), new(r, -half + 0.7f),
                new(r, half - 0.7f), new(r * 0.86f, half - 0.34f), new(r * 0.55f, half - 0.12f), new(0.02f, half));
            for (float x = -half + 0.75f; x <= half - 0.6f; x += (length - 1.4f) / 3f)
                s.Lathe(MarsMat.DarkSteel, p.P(x, cy, 0f), lay, 24, new(r, -0.06f), new(r + 0.035f, -0.04f), new(r + 0.035f, 0.04f), new(r, 0.06f));
            foreach (float x in new[] { -half * 0.55f, half * 0.55f })
            {
                s.Bevel(MarsMat.Concrete, p.P(x, 0.2f, 0f), new Vector3(0.5f, 0.6f, r * 1.9f), p.rot, 0.06f);
                for (int z = -1; z <= 1; z += 2)
                    s.Bevel(MarsMat.DarkSteel, p.P(x, 0.75f, z * r * 0.62f), new Vector3(0.14f, 0.85f, 0.3f), p.R(z * 28f), 0.02f);
            }
            s.Lathe(MarsMat.DarkSteel, p.P(half * 0.2f, cy + r - 0.05f, 0f), p.rot, 10, new(0.2f, 0f), new(0.2f, 0.22f), new(0.28f, 0.24f), new(0.28f, 0.3f), new(0f, 0.3f));
            Wheel(s, p.P(half * 0.2f, cy + r + 0.42f, 0f), p.rot, 0.2f, MarsMat.SafetyYellow);
            for (int z = -1; z <= 1; z += 2)
                s.Tube(MarsMat.DarkSteel, 0.025f, 5, p.P(-half * 0.2f + z * 0.22f, 0f, r + 0.08f), p.P(-half * 0.2f + z * 0.22f, cy + r * 0.3f, r + 0.08f),
                    p.P(-half * 0.2f + z * 0.22f, cy + r + 0.1f, r * 0.35f));
            for (float y = 0.35f; y < cy + r * 0.3f; y += 0.3f)
                s.Tube(MarsMat.DarkSteel, 0.018f, 5, p.P(-half * 0.2f - 0.22f, y, r + 0.08f), p.P(-half * 0.2f + 0.22f, y, r + 0.08f));
            MarsScatter.Drift(s, p.at, half + 0.4f, r * 1.4f, 0.25f, p.rot.eulerAngles.y);
        }

        /// <summary>A hand wheel lying flat round its stem (axis = local y of rot).</summary>
        public static void Wheel(MarsShape s, Vector3 at, Quaternion rot, float r, MarsMat mat)
        {
            var ring = new Vector3[17];
            for (int i = 0; i <= 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2f;
                ring[i] = at + rot * new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            }
            s.Tube(mat, r * 0.11f, 6, ring);
            for (int i = 0; i < 3; i++)
                s.Tube(mat, r * 0.07f, 4, ring[i * 16 / 6], ring[i * 16 / 6 + 8]);
            s.Tube(MarsMat.DarkSteel, r * 0.14f, 6, at, at - rot * Vector3.up * r);
        }

        /// <summary>A sphere tank on legs.</summary>
        public static void Sphere(MarsContext c, Transform home, MarsShape s, MarsSpot p, float r)
        {
            float cy = r + 1.1f;
            Hit(c, home, p, 0f, cy, 0f, r * 1.55f, r * 1.55f, r * 1.55f);
            var prof = new Vector2[13];
            for (int i = 0; i <= 12; i++)
            {
                float a = -Mathf.PI * 0.5f + i / 12f * Mathf.PI;
                prof[i] = new Vector2(Mathf.Max(0.02f, Mathf.Cos(a) * r), Mathf.Sin(a) * r);
            }
            s.Lathe(MarsMat.PaintWhite, p.P(0f, cy, 0f), p.rot, 28, prof);
            s.Lathe(MarsMat.SafetyYellow, p.P(0f, cy, 0f), p.rot, 28, new(r, -0.14f), new(r + 0.04f, -0.1f), new(r + 0.04f, 0.1f), new(r, 0.14f));
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f, b = (i + 1) / 6f * Mathf.PI * 2f;
                Vector3 top = p.P(Mathf.Cos(a) * r * 0.9f, cy, Mathf.Sin(a) * r * 0.9f);
                Vector3 foot = p.P(Mathf.Cos(a) * r * 1.04f, -0.2f, Mathf.Sin(a) * r * 1.04f);
                s.Tube(MarsMat.DarkSteel, 0.09f, 8, foot, top);
                s.Tube(MarsMat.DarkSteel, 0.03f, 5, foot + Vector3.up * 0.3f, p.P(Mathf.Cos(b) * r * 0.93f, cy - 0.3f, Mathf.Sin(b) * r * 0.93f));
                Hit(c, home, p, Mathf.Cos(a) * r, cy * 0.5f, Mathf.Sin(a) * r, 0.2f, cy, 0.2f);
                s.Bevel(MarsMat.Concrete, foot + Vector3.up * 0.2f, new Vector3(0.45f, 0.3f, 0.45f), p.rot, 0.05f);
            }
            s.Tube(MarsMat.PipeOrange, 0.13f, 10, p.P(0f, cy - r, 0f), p.P(0f, 0.55f, 0f), p.P(0.15f, 0.35f, 0f), p.P(r + 0.8f, 0.3f, 0f));
            Wheel(s, p.P(r + 0.2f, 0.7f, 0f), p.rot, 0.2f, MarsMat.SafetyYellow);
            MarsScatter.Drift(s, p.at, r * 1.6f, r * 1.6f, 0.2f, 0f);
        }

        /// <summary>A dropped cargo pod: eight-sided, strapped, on skids.</summary>
        public static void Pod(MarsContext c, Transform home, MarsShape s, MarsSpot p, MarsMat mat, float length = 2.3f)
        {
            const float w = 1.45f, h = 1.3f;
            Hit(c, home, p, 0f, h * 0.5f + 0.05f, 0f, length, h + 0.15f, w);
            var lay = p.R(0f, 90f, 0f);
            var outline = new Vector2[8];
            for (int i = 0; i < 8; i++) outline[i] = new Vector2(Octagon[i].x * w, Octagon[i].y * h);
            s.Plate(mat, p.P(0f, h * 0.5f + 0.12f, 0f), lay, length - 0.12f, outline);
            for (int i = 0; i < 8; i++) outline[i] *= 1.05f;
            foreach (float x in new[] { -length * 0.5f + 0.07f, -length * 0.18f, length * 0.18f, length * 0.5f - 0.07f })
                s.Plate(MarsMat.DarkSteel, p.P(x, h * 0.5f + 0.12f, 0f), lay, 0.11f, outline);
            for (int z = -1; z <= 1; z += 2)
            {
                s.Tube(MarsMat.DarkSteel, 0.06f, 8, p.P(-length * 0.55f, 0.16f, z * 0.45f), p.P(-length * 0.45f, 0.05f, z * 0.45f), p.P(length * 0.45f, 0.05f, z * 0.45f), p.P(length * 0.55f, 0.16f, z * 0.45f));
                s.Bevel(MarsMat.SafetyYellow, p.P(0f, h * 0.62f, z * (w * 0.5f)), new Vector3(0.5f, 0.28f, 0.035f), p.rot, 0.01f);
                s.Bevel(MarsMat.LampRed, p.P(length * 0.34f, h * 0.62f, z * (w * 0.5f + 0.01f)), new Vector3(0.07f, 0.05f, 0.03f), p.rot, 0.01f);
            }
            MarsScatter.Drift(s, p.at, length * 0.7f, w * 0.9f, 0.14f, p.rot.eulerAngles.y);
        }

        /// <summary>Hard cases stacked: the cover that stands about the camps.</summary>
        public static void Cases(MarsContext c, Transform home, MarsShape s, MarsSpot p, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            void Case(float x, float y, float z, float w, float h, float d, float yaw)
            {
                var q = p.R(0f, yaw, 0f);
                Vector3 at = p.P(x, y + h * 0.5f, z);
                var mat = R() < 0.35f ? MarsMat.PaintRust : R() < 0.5f ? MarsMat.PaintWhite : MarsMat.LanderHull;
                c.Solid(home, "Case", at, new Vector3(w, h, d), q, SurfaceType.Metal, null);
                s.Bevel(mat, at, new Vector3(w - 0.06f, h - 0.04f, d - 0.06f), q, 0.06f);
                s.Bevel(MarsMat.DarkSteel, at + Vector3.up * (h * 0.22f), new Vector3(w, 0.05f, d), q, 0.015f);
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    s.Bevel(MarsMat.DarkSteel, at + q * new Vector3(sx * (w * 0.5f - 0.1f), 0f, 0f), new Vector3(0.09f, h, d), q, 0.02f);
                    s.Bevel(MarsMat.Char, at + q * new Vector3(sx * w * 0.2f, h * 0.22f, -d * 0.5f), new Vector3(0.09f, 0.13f, 0.04f), q, 0.01f);
                }
            }
            Case(-0.62f, -0.04f, 0f, 1.2f, 0.72f, 0.85f, (R() - 0.5f) * 10f);
            Case(0.62f, -0.04f, 0.05f, 1.15f, 0.72f, 0.85f, (R() - 0.5f) * 10f);
            Case(-0.3f + R() * 0.5f, 0.68f, 0f, 1.15f, 0.62f, 0.75f, (R() - 0.5f) * 16f);
            if (R() < 0.5f) Case(1.6f, -0.04f, -0.5f, 0.75f, 0.5f, 0.6f, R() * 70f);
            MarsScatter.Drift(s, p.at, 1.7f, 1f, 0.12f, p.rot.eulerAngles.y);
        }

        public static void Drum(MarsContext c, Transform home, MarsShape s, MarsSpot p, MarsMat mat, bool lying = false)
        {
            const float r = 0.31f, h = 0.92f;
            var rot = lying ? p.R(0f, 0f, 90f) : p.rot;
            Vector3 foot = lying ? p.P(h * 0.5f, r - 0.03f, 0f) : p.P(0f, -0.03f, 0f);
            s.Lathe(mat, foot, rot, 16, new(0f, 0f), new(r, 0f), new(r + 0.02f, 0.04f), new(r, 0.07f), new(r, 0.3f), new(r + 0.02f, 0.32f), new(r, 0.35f),
                new(r, 0.6f), new(r + 0.02f, 0.62f), new(r, 0.65f), new(r, h - 0.05f), new(r + 0.02f, h), new(r - 0.04f, h), new(0f, h - 0.02f));
            if (lying) Hit(c, home, p, 0f, r, 0f, h, r * 2f, r * 2f);
            else Hit(c, home, p, 0f, h * 0.5f, 0f, r * 1.8f, h, r * 1.8f);
        }

        /// <summary>A row of dusty solar panels on frames with their cables.</summary>
        public static void Solar(MarsContext c, Transform home, MarsShape s, MarsSpot p, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = (i - (count - 1) * 0.5f) * 2.35f;
                var tilt = p.R(-32f);
                Vector3 mid = p.P(x, 1.35f, 0f);
                c.Solid(home, "Panel", mid, new Vector3(2.2f, 0.1f, 1.7f), tilt, SurfaceType.Metal, null);
                s.Bevel(MarsMat.SolarCell, mid, new Vector3(2.12f, 0.04f, 1.62f), tilt, 0.008f);
                for (int k = -1; k <= 1; k += 2)
                {
                    s.Bevel(MarsMat.PaintWhite, mid + tilt * new Vector3(0f, 0.01f, k * 0.83f), new Vector3(2.22f, 0.07f, 0.06f), tilt, 0.012f);
                    s.Bevel(MarsMat.PaintWhite, mid + tilt * new Vector3(k * 1.09f, 0.01f, 0f), new Vector3(0.06f, 0.07f, 1.72f), tilt, 0.012f);
                    s.Tube(MarsMat.DarkSteel, 0.035f, 6, p.P(x + k * 0.8f, -0.1f, 0.1f), mid + tilt * new Vector3(k * 0.8f, -0.05f, 0.1f));
                    s.Tube(MarsMat.DarkSteel, 0.022f, 5, p.P(x + k * 0.8f, -0.1f, 0.65f), mid + tilt * new Vector3(k * 0.8f, -0.05f, -0.45f));
                }
                s.Bevel(MarsMat.DarkSteel, p.P(x, 0.1f, 0.35f), new Vector3(1.9f, 0.08f, 0.1f), p.rot, 0.015f);
                Hit(c, home, p, x, 0.5f, 0.2f, 1.7f, 1f, 0.12f);
                s.Cable(MarsMat.Rubber, p.P(x - 0.6f, 1f, 0.3f), p.P(x + 1.7f, 0.1f, 0.7f), 0.25f, 0.018f);
                MarsScatter.Drift(s, p.P(x, 0f, 0.3f), 1.2f, 0.8f, 0.12f, p.rot.eulerAngles.y);
            }
            s.Bevel(MarsMat.PaintRust, p.P(count * 1.2f + 0.3f, 0.45f, 0.3f), new Vector3(0.7f, 1f, 0.5f), p.rot, 0.05f);
            Hit(c, home, p, count * 1.2f + 0.3f, 0.45f, 0.3f, 0.7f, 1f, 0.5f);
        }

        /// <summary>A relay dish on a short tower.</summary>
        public static void Dish(MarsContext c, Transform home, MarsShape s, MarsSpot p, float r)
        {
            Hit(c, home, p, 0f, 0.5f, 0f, 1.3f, 1.2f, 1.3f);
            s.Bevel(MarsMat.Concrete, p.P(0f, 0.2f, 0f), new Vector3(1.4f, 0.6f, 1.4f), p.rot, 0.08f);
            s.Lathe(MarsMat.DarkSteel, p.at, p.rot, 12, new(0.32f, 0.45f), new(0.18f, 0.8f), new(0.16f, 2.4f), new(0.26f, 2.5f), new(0f, 2.55f));
            var aim = p.R(-48f);
            Vector3 hub = p.P(0f, 2.75f, 0f);
            var prof = new Vector2[8];
            for (int i = 0; i < 8; i++) { float t = i / 7f; prof[i] = new Vector2(Mathf.Max(0.05f, r * t), r * 0.34f * t * t); }
            var tip = aim * Quaternion.Euler(90f, 0f, 0f);
            s.Lathe(MarsMat.PaintWhite, hub, tip, 28, prof);
            for (int i = 0; i < 3; i++)
            {
                float a = i / 3f * Mathf.PI * 2f;
                s.Tube(MarsMat.DarkSteel, 0.018f, 5, hub + tip * new Vector3(Mathf.Cos(a) * r * 0.9f, r * 0.28f, Mathf.Sin(a) * r * 0.9f), hub + tip * new Vector3(0f, r * 0.75f, 0f));
            }
            s.Lathe(MarsMat.DarkSteel, hub + tip * new Vector3(0f, r * 0.72f, 0f), tip, 8, new(0.1f, 0f), new(0.1f, 0.14f), new(0f, 0.18f));
            s.Cable(MarsMat.Rubber, hub, p.P(1.6f, 0.05f, 0.4f), 0.4f, 0.03f);
        }

        /// <summary>A guyed antenna mast with a red warning light.</summary>
        public static void Mast(MarsContext c, Transform home, MarsShape s, MarsSpot p, float h)
        {
            Hit(c, home, p, 0f, 1f, 0f, 0.5f, 2.2f, 0.5f);
            for (int k = 0; k < 3; k++)
            {
                float a = k / 3f * Mathf.PI * 2f;
                Vector3 off = p.rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.22f;
                s.Tube(MarsMat.PaintWhite, 0.035f, 6, p.at + off + Vector3.down * 0.2f, p.at + off * 0.5f + Vector3.up * h);
                s.Tube(MarsMat.DarkSteel, 0.008f, 4, p.at + Vector3.up * (h * 0.8f), p.at + off * 14f);
                for (float y = 0.4f; y < h - 0.6f; y += 0.7f)
                {
                    float b = (k + 1) / 3f * Mathf.PI * 2f;
                    Vector3 next = p.rot * new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * 0.22f;
                    float f = 1f - y / h * 0.5f;
                    s.Tube(MarsMat.DarkSteel, 0.012f, 4, p.at + off * f + Vector3.up * y, p.at + next * (f - 0.04f) + Vector3.up * (y + 0.7f));
                }
            }
            s.Bevel(MarsMat.LampRed, p.P(0f, h + 0.1f, 0f), new Vector3(0.16f, 0.2f, 0.16f), p.rot, 0.06f);
            for (int i = 0; i < 3; i++)
                s.Bevel(MarsMat.PaintWhite, p.P(0.25f, h * 0.55f + i * 0.7f, 0f), new Vector3(0.08f, 0.55f, 0.3f), p.R(0f, i * 40f, 0f), 0.02f);
        }

        /// <summary>A work lamp on a post: the lit face only, no real light.</summary>
        public static void LampPost(MarsContext c, Transform home, MarsShape s, MarsSpot p, MarsMat lamp = MarsMat.LampWarm)
        {
            Hit(c, home, p, 0f, 1.2f, 0f, 0.16f, 2.6f, 0.16f);
            s.Lathe(MarsMat.DarkSteel, p.at, p.rot, 8, new(0.2f, -0.1f), new(0.18f, 0.12f), new(0.06f, 0.16f), new(0.045f, 2.8f));
            s.Tube(MarsMat.DarkSteel, 0.035f, 6, p.P(0f, 2.75f, 0f), p.P(0f, 3f, 0.12f), p.P(0f, 3.02f, 0.45f));
            s.Bevel(MarsMat.DarkSteel, p.P(0f, 3f, 0.6f), new Vector3(0.34f, 0.14f, 0.42f), p.R(12f), 0.04f);
            s.Bevel(lamp, p.P(0f, 2.925f, 0.6f), new Vector3(0.26f, 0.03f, 0.32f), p.R(12f), 0.008f);
        }
    }
}
