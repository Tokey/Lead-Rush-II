using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>The small things of the ground: drifts, stones of all sizes, bedrock plates, wheel tracks, footprints, litter of the fight.</summary>
    public static class MarsScatter
    {
        /// <summary>A low heap of blown dust against the foot of a thing; it follows the ground, no collider.</summary>
        public static void Drift(MarsShape s, Vector3 centre, float rx, float rz, float height, float yaw)
        {
            const int seg = 16, rings = 4;
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 At(int i, int r)
            {
                float a = i / (float)seg * Mathf.PI * 2f, t = r / (float)rings;
                float wob = 1f + 0.28f * MarsRocks.Noise3(new Vector3(centre.x + Mathf.Cos(a) * 2f, centre.z, Mathf.Sin(a) * 2f));
                Vector3 p = centre + q * new Vector3(Mathf.Cos(a) * rx * t * wob, 0f, Mathf.Sin(a) * rz * t * wob);
                p.y = MarsPlan.GroundY(p.x, p.z) + height * Mathf.Pow(1f - t * t, 1.6f) - 0.015f * t;
                return p;
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < seg; i++)
                    s.Face(MarsMat.Regolith, At(i, r), At(i + 1, r), At(i + 1, r + 1), At(i, r + 1), Vector3.up);
        }

        /// <summary>A bullet hole: a small dark pit with a bright lip.</summary>
        public static void Pock(MarsShape s, Vector3 at, Vector3 normal, float r)
        {
            var q = Quaternion.LookRotation(normal);
            var dark = new Vector2[7];
            var lip = new Vector2[7];
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f, w = i % 2 == 0 ? 1f : 0.7f;
                dark[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * w;
                lip[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * (2.4f - w);
            }
            s.Plate(MarsMat.LanderHull, at + normal * 0.003f, q, 0.003f, lip);
            s.Plate(MarsMat.Char, at + normal * 0.007f, q, 0.003f, dark);
        }

        private static readonly List<Vector3> s_keep = new List<Vector3>(128);

        /// <summary>Spawns, flags, crates and drop ends stay open.</summary>
        public static bool Free(float x, float z, float r)
        {
            if (s_keep.Count == 0)
            {
                foreach (var set in new[] { MarsPlan.TeamA, MarsPlan.TeamB, MarsPlan.BackA, MarsPlan.BackB, MarsPlan.FlankA, MarsPlan.FlankB, MarsPlan.Duel, MarsPlan.Ffa, MarsPlan.Flags, MarsPlan.Crates, MarsPlan.GrenadeStations, MarsPlan.Drops })
                    s_keep.AddRange(set);
            }
            float min = (r + 1.3f) * (r + 1.3f);
            foreach (var p in s_keep)
            {
                float dx = p.x - x, dz = p.z - z;
                if (dx * dx + dz * dz < min) return false;
            }
            return true;
        }

        /// <summary>Nothing solid stands here (the ground itself does not count).</summary>
        public static bool Open(float x, float z, float r)
        {
            float y = MarsPlan.GroundY(x, z);
            return !Physics.CheckBox(new Vector3(x, y + 1.1f, z), new Vector3(r, 0.75f, r), Quaternion.identity, LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle), QueryTriggerInteraction.Ignore);
        }

        private sealed class Cells
        {
            private readonly SortedDictionary<(int, int), MarsShape> _by = new SortedDictionary<(int, int), MarsShape>();
            public MarsShape At(float x, float z)
            {
                var key = (Mathf.FloorToInt(x / 24f), Mathf.FloorToInt(z / 24f));
                if (!_by.TryGetValue(key, out var s)) _by[key] = s = new MarsShape();
                return s;
            }
            public void Flush(MarsContext c, int zone, float smooth = 0f)
            {
                if (smooth > 0f) System.Threading.Tasks.Parallel.ForEach(_by.Values, s => s.Smooth(smooth));
                foreach (var s in _by.Values) s.FlushTo(c, zone);
            }
        }

        public static void Build(MarsContext c)
        {
            var rng = c.Rng("ground_scatter");
            float R() => (float)rng.NextDouble();
            Physics.SyncTransforms();
            Stones(c, rng);
            Plates(c);
            Tracks(c);
            Footprints(c);
            Debris(c);
        }

        private static bool Inside(float x, float z) => Mathf.Abs(x + 26f) < 7.3f && Mathf.Abs(z) < 12.3f || Mathf.Abs(x - 26f) < 7.8f && Mathf.Abs(z) < 11.4f;

        private static void Stones(MarsContext c, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            var grit = new Cells();
            var small = new Cells();
            var mats = new[] { MarsMat.RockTan, MarsMat.RockRust, MarsMat.Basalt, MarsMat.RegolithDark };
            void Put(Cells into, int level, float x, float z, float r, MarsMat mat)
            {
                if (Inside(x, z)) return;
                MarsRocks.Add(into.At(x, z), level, rng.Next(21), new Vector3(x, MarsPlan.GroundY(x, z) + r * 0.18f, z),
                    new Vector3(r * (0.8f + R() * 0.6f), r * (0.45f + R() * 0.45f), r), Quaternion.Euler(R() * 24f - 12f, R() * 360f, R() * 24f - 12f), mat, level > 0, true);
            }
            // fields of grit, thick in patches and swept bare between
            for (int i = 0; i < 850; i++)
            {
                float x = R() * 92f - 46f, z = R() * 88f - 44f;
                if (MarsRocks.Noise3(new Vector3(x * 0.12f, 0f, z * 0.12f)) < -0.08f) continue;
                var mat = mats[rng.Next(4)];
                for (int k = 0; k < 3; k++)
                    Put(grit, 0, x + R() * 1.6f - 0.8f, z + R() * 1.6f - 0.8f, 0.02f + Mathf.Pow(R(), 3f) * 0.07f, mat);
            }
            for (int i = 0; i < 620; i++)
            {
                float x = R() * 90f - 45f, z = R() * 86f - 43f;
                float r = 0.08f + Mathf.Pow(R(), 2.5f) * 0.2f;
                if (!Free(x, z, 0f)) r = Mathf.Min(r, 0.1f);
                var mat = mats[rng.Next(3)];
                Put(small, r > 0.2f ? 2 : r > 0.12f ? 1 : 0, x, z, r, mat);
                Put(grit, 0, x + r * 1.6f, z + r * 0.7f, r * 0.35f, mat);
            }
            grit.Flush(c, 3);
            small.Flush(c, 4, 50f);
        }

        /// <summary>Flat bedrock showing through the dust: cracked slabs a few centimetres proud.</summary>
        private static void Plates(MarsContext c)
        {
            var rng = c.Rng("bedrock");
            float R() => (float)rng.NextDouble();
            var cells = new Cells();
            for (int i = 0; i < 90; i++)
            {
                float x = R() * 80f - 40f, z = R() * 76f - 38f;
                if (Inside(x, z)) continue;
                var s = cells.At(x, z);
                var mat = R() < 0.4f ? MarsMat.RockRust : MarsMat.RockTan;
                int slabs = 3 + rng.Next(5);
                for (int k = 0; k < slabs; k++)
                {
                    float px = x + R() * 3.4f - 1.7f, pz = z + R() * 3.4f - 1.7f, r = 0.35f + R() * 0.7f, top = 0.012f + R() * 0.035f;
                    int n = 5 + rng.Next(3);
                    var rim = new Vector3[n];
                    for (int j = 0; j < n; j++)
                    {
                        float a = j / (float)n * Mathf.PI * 2f + R() * 0.6f, d = r * (0.6f + R() * 0.55f);
                        float qx = px + Mathf.Cos(a) * d, qz = pz + Mathf.Sin(a) * d;
                        rim[j] = new Vector3(qx, MarsPlan.GroundY(qx, qz) + top - R() * 0.055f, qz);     // some edges lie under the dust
                    }
                    var mid = new Vector3(px, MarsPlan.GroundY(px, pz) + top + 0.02f, pz);
                    for (int j = 0; j < n; j++)
                    {
                        Vector3 a = rim[j], b = rim[(j + 1) % n];
                        s.Tri(mat, mid, a, b, Vector3.up);
                        s.Face(mat, a, b, b + Vector3.down * 0.09f, a + Vector3.down * 0.09f, (a + b) * 0.5f - mid);
                    }
                }
            }
            cells.Flush(c, 4);
        }

        private static void Ribbon(Cells cells, Vector2[] path, float gauge, float width, System.Random rng)
        {
            float odd = 0f;
            for (int i = 0; i + 1 < path.Length; i++)
            {
                Vector2 a = path[i], b = path[i + 1], dir = (b - a).normalized, side = new Vector2(dir.y, -dir.x);
                float len = Vector2.Distance(a, b);
                for (float t = 0f; t < len; t += 0.17f)
                {
                    Vector2 m = a + dir * t + side * MarsRocks.Noise3(new Vector3((a.x + dir.x * t) * 0.2f, 0f, (a.y + dir.y * t) * 0.2f)) * 0.35f;
                    odd += 1f;
                    for (int w = -1; w <= 1; w += 2)
                    {
                        Vector2 q = m + side * (w * gauge * 0.5f);
                        if (Inside(q.x, q.y)) continue;
                        var s = cells.At(q.x, q.y);
                        Vector3 G(float along, float across, float up)
                        {
                            Vector2 p = q + dir * along + side * across;
                            return new Vector3(p.x, MarsPlan.GroundY(p.x, p.y) + up, p.y);
                        }
                        float h = width * 0.5f;
                        // the tread bar pressed into the dust, and the pushed up edges
                        s.Face(MarsMat.RegolithDark, G(-0.04f, -h, 0.006f), G(0.015f, -h, 0.006f), G(0.065f, 0f, 0.006f), G(0.01f, 0f, 0.006f), Vector3.up);
                        s.Face(MarsMat.RegolithDark, G(0.01f, 0f, 0.006f), G(0.065f, 0f, 0.006f), G(0.015f, h, 0.006f), G(-0.04f, h, 0.006f), Vector3.up);
                        foreach (float e in new[] { -h - 0.035f, h + 0.035f })
                        {
                            s.Face(MarsMat.Regolith, G(0f, e - 0.035f, 0f), G(0.17f, e - 0.035f, 0f), G(0.17f, e, 0.028f), G(0f, e, 0.028f), Vector3.up);
                            s.Face(MarsMat.Regolith, G(0f, e, 0.028f), G(0.17f, e, 0.028f), G(0.17f, e + 0.035f, 0f), G(0f, e + 0.035f, 0f), Vector3.up);
                        }
                    }
                }
            }
        }

        private static void Tracks(MarsContext c)
        {
            var rng = c.Rng("tracks");
            var cells = new Cells();
            Ribbon(cells, new Vector2[] { new(17.8f, -40f), new(18.6f, -26f), new(16.6f, -18f), new(17.5f, -13f), new(16.8f, 2f), new(18f, 16f), new(17f, 28f), new(19f, 40f) }, 2.4f, 0.48f, rng);
            Ribbon(cells, new Vector2[] { new(17.5f, -22f), new(8f, -27f), new(-6f, -28f), new(-18f, -18f), new(-14f, -4f), new(-12f, 2f) }, 1.9f, 0.3f, rng);
            Ribbon(cells, new Vector2[] { new(17f, 24f), new(6f, 27f), new(-8f, 25f), new(-20f, 17f), new(-34f, 18f), new(-42f, 6f) }, 2.2f, 0.44f, rng);
            Ribbon(cells, new Vector2[] { new(12f, -40f), new(15f, -30f), new(10f, -19f), new(11f, -8f), new(9.6f, 2f) }, 2.3f, 0.6f, rng);
            cells.Flush(c, 3);
        }

        private static void Footprints(MarsContext c)
        {
            var rng = c.Rng("bootprints");
            float R() => (float)rng.NextDouble();
            var cells = new Cells();
            var sole = new[] { new Vector2(-0.055f, -0.15f), new Vector2(0.055f, -0.15f), new Vector2(0.06f, -0.05f), new Vector2(0.045f, 0f), new Vector2(0.07f, 0.09f), new Vector2(0.04f, 0.155f), new Vector2(-0.04f, 0.155f), new Vector2(-0.07f, 0.09f), new Vector2(-0.045f, 0f), new Vector2(-0.06f, -0.05f) };
            for (int trail = 0; trail < 46; trail++)
            {
                var at = new Vector2(R() * 70f - 35f, R() * 66f - 33f);
                float yaw = R() * 360f;
                int steps = 8 + rng.Next(18);
                for (int i = 0; i < steps; i++)
                {
                    yaw += R() * 16f - 8f;
                    var q = Quaternion.Euler(0f, yaw, 0f);
                    Vector3 f = q * Vector3.forward, side = q * Vector3.right * (i % 2 == 0 ? 0.13f : -0.13f);
                    at += new Vector2(f.x, f.z) * 0.62f;
                    if (Inside(at.x, at.y)) continue;
                    var s = cells.At(at.x, at.y);
                    var mid = new Vector3(at.x + side.x, 0f, at.y + side.z);
                    Vector3 V(Vector2 p)
                    {
                        Vector3 w = mid + q * new Vector3(p.x, 0f, p.y);
                        w.y = MarsPlan.GroundY(w.x, w.z) + 0.007f;
                        return w;
                    }
                    Vector3 centre = V(Vector2.zero);
                    for (int k = 0; k < sole.Length; k++) s.Tri(MarsMat.RegolithDark, centre, V(sole[k]), V(sole[(k + 1) % sole.Length]), Vector3.up);
                }
            }
            cells.Flush(c, 3);
        }

        /// <summary>What the fight left: spent links of metal, torn plate, cable ends, blasted pits.</summary>
        private static void Debris(MarsContext c)
        {
            var rng = c.Rng("debris");
            float R() => (float)rng.NextDouble();
            var cells = new Cells();
            var mats = new[] { MarsMat.LanderHull, MarsMat.RustMetal, MarsMat.DarkSteel, MarsMat.PaintRust, MarsMat.PaintWhite, MarsMat.Char };
            for (int i = 0; i < 240; i++)
            {
                float x = R() * 76f - 38f, z = R() * 72f - 36f;
                if (Inside(x, z)) continue;
                var s = cells.At(x, z);
                var at = new Vector3(x, MarsPlan.GroundY(x, z) + 0.015f, z);
                var mat = mats[rng.Next(mats.Length)];
                float w = 0.05f + R() * R() * 0.4f;
                if (i % 4 == 0) s.Cable(MarsMat.Rubber, at, at + new Vector3(R() * 1.4f - 0.7f, 0.01f, R() * 1.4f - 0.7f), -0.03f, 0.014f);
                else s.Plate(mat, at, Quaternion.Euler(90f + R() * 16f - 8f, R() * 360f, R() * 16f - 8f), 0.018f,
                    new Vector2(-w, -w * 0.3f), new Vector2(w * 0.6f, -w * 0.5f), new Vector2(w, w * 0.2f), new Vector2(-w * 0.2f, w * 0.6f));
            }
            // shell pits: a low broken lip of the ground's own dust and the clods thrown out, no painted shapes
            for (int i = 0; i < 16; i++)
            {
                float x = R() * 66f - 33f, z = R() * 62f - 31f;
                if (Inside(x, z) || !Free(x, z, 0f)) continue;
                var s = cells.At(x, z);
                float r = 0.45f + R() * 0.55f, shift = R() * 40f;
                const int seg = 22;
                Vector3 P(int k, int ring)
                {
                    float a = k % seg / (float)seg * Mathf.PI * 2f;
                    float wob = 1f + MarsRocks.Noise3(new Vector3(Mathf.Cos(a) * 2.4f + shift, Mathf.Sin(a) * 2.4f, shift)) * 0.9f;
                    float high = Mathf.Max(0f, 0.075f + MarsRocks.Noise3(new Vector3(Mathf.Cos(a) * 4f, shift, Mathf.Sin(a) * 4f)) * 0.13f);
                    float d = r * wob * (ring == 0 ? 0.6f : ring == 1 ? 1f : 1.6f);
                    float px = x + Mathf.Cos(a) * d, pz = z + Mathf.Sin(a) * d;
                    return new Vector3(px, MarsPlan.GroundY(px, pz) + (ring == 1 ? high : -0.004f), pz);
                }
                for (int k = 0; k < seg; k++)
                    for (int ring = 0; ring < 2; ring++)
                        s.Face(MarsMat.Regolith, P(k, ring), P(k + 1, ring), P(k + 1, ring + 1), P(k, ring + 1), Vector3.up);
                for (int k = 0; k < 16; k++)
                {
                    float a = R() * 6.283f, d = r * (0.2f + R() * 2f), sr = 0.025f + R() * R() * 0.11f, px = x + Mathf.Cos(a) * d, pz = z + Mathf.Sin(a) * d;
                    MarsRocks.Add(s, sr > 0.07f ? 1 : 0, k, new Vector3(px, MarsPlan.GroundY(px, pz) + sr * 0.3f + (Mathf.Abs(d - r) < r * 0.2f ? 0.04f : 0f), pz), new Vector3(sr, sr * 0.65f, sr),
                        Quaternion.Euler(R() * 90f, R() * 360f, 0f), k % 3 == 0 ? MarsMat.Basalt : k % 3 == 1 ? MarsMat.RockRust : MarsMat.RegolithDark, false, true);
                }
            }
            cells.Flush(c, 4);
        }
    }
}
