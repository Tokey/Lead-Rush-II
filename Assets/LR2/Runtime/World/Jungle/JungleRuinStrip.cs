using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>The landing ground: cracked slabs, the radio hut on its posts, the lattice mast, generator and fuel.</summary>
    internal sealed partial class Ruin
    {
        private const float HutY = 0.55f, DeckTop = JunglePlan.CommsDeckY + 0.14f;

        public void Strip()
        {
            Rng = C.Rng("strip");
            K.World();
            Runway();
            Hut();
            RadioRoom();
            Mast();
            Generator(On(33.6f, -23.2f), 12f);
            foreach (var p in new[] { new Vector2(29.9f, -23.2f), new Vector2(30.65f, -22.75f), new Vector2(33.5f, 5.8f), new Vector2(34.15f, 6.45f), new Vector2(19.6f, 11.2f), new Vector2(41.8f, -25f) })
                FuelDrum(On(p.x, p.y, -0.02f));
            // empty ones tipped over
            K.World();
            DrumShape(On(34.9f, 5.4f, 0.29f) + Vector3.left * 0.45f, new Vector3(1f, 0f, 0.3f), 0.3f, 0.9f, RM.Rust);
            DrumShape(On(31.6f, -23.9f, 0.29f), new Vector3(0.4f, 0f, 1f), 0.3f, 0.9f, RM.Olive);
            Solid("Drum_Down", On(34.9f, 5.55f, 0.3f), new Vector3(0.95f, 0.6f, 0.6f), Yaw(-17f), SurfaceType.Metal);
            Solid("Drum_Down", On(31.75f, -23.5f, 0.3f), new Vector3(0.6f, 0.6f, 0.95f), Yaw(22f), SurfaceType.Metal);
            Litter(On(30f, -22f), 2.0f, 20);
            Litter(On(33f, -20f), 2.2f, 18);
            Jerrycan(On(32.6f, -23.8f), 20f);
            Jerrycan(On(32.2f, -23.6f), 35f);
            Jerrycan(On(31.9f, -24.4f), 80f, true);
        }

        private void Runway()
        {
            float top = JunglePlan.AirstripY + 0.035f;
            const float W = 4.5f, L = 4f;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 17; j++)
                {
                    float x = 19.75f + W * (i + 0.5f), z = -35f + L * (j + 0.5f);
                    K.Use(RM.Iron);
                    bool split = Chance(0.3f);
                    for (int s = 0; s < (split ? 2 : 1); s++)
                    {
                        float w = split ? W * 0.5f : W;
                        float px = split ? x - W * 0.25f + s * W * 0.5f : x;
                        Block(new Vector3(px, top - 0.09f + F(-0.012f, 0.006f), z), new Vector3(w - F(0.04f, 0.1f), 0.18f, L - F(0.05f, 0.12f)), Quaternion.Euler(F(-0.25f, 0.25f), F(-0.8f, 0.8f), F(-0.25f, 0.25f)), 0.03f, 0.5f);
                    }
                    // weeds and earth in the joints
                    if (Chance(0.55f)) Moss(new Vector3(x + F(-2f, 2f), top, z - L * 0.5f), Vector3.up, F(0.3f, 1.0f), F(0.05f, 0.14f));
                    if (Chance(0.2f)) Moss(new Vector3(x - W * 0.5f, top, z + F(-1.5f, 1.5f)), Vector3.up, F(0.05f, 0.14f), F(0.3f, 0.9f));
                }
            // worn centre line
            K.Use(RM.Paper, true);
            for (int z = -30; z <= 28; z += 8)
                for (int i = 0; i < 6; i++)
                    if (!Chance(0.18f)) K.Box(new Vector3(26.5f + F(-0.02f, 0.02f), top + 0.004f, z - 1.6f + i * 0.62f), new Vector3(0.42f, 0.008f, F(0.4f, 0.6f)));
        }

        // a sheet of corrugated iron from a, along 'along', up 'up'
        private void Corrugated(Vector3 a, Vector3 along, Vector3 up, float len, float high, RM m, float ragged = 0.05f, System.Func<float, float, bool> open = null)
        {
            Vector3 n = Vector3.Cross(along, up).normalized;
            int nx = Mathf.Max(2, Mathf.CeilToInt(len / 0.06f)), ny = Mathf.Max(1, Mathf.CeilToInt(high / 0.8f));
            float ph = F(0f, 9f);
            K.Use(m);
            K.Sheet((u, v) => a + along * (u * len) + up * (v * high + (v > 0.999f ? Mathf.PerlinNoise(u * len * 2.2f, ph) * -ragged * 2f : 0f))
                + n * (Mathf.Sin(u * len * 43f) * 0.017f + 0.012f * Mathf.Sin(u * 5f + ph) * v), nx, ny, 0.006f,
                open == null ? null : (System.Func<int, int, bool>)((i, j) => open((i + 0.5f) / nx * len, (j + 0.5f) / ny * high)));
        }

        private void Timber(Vector3 a, Vector3 b, float w)
        {
            Vector3 d = b - a;
            var q = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.99f ? Vector3.right : Vector3.up);
            Block((a + b) * 0.5f, new Vector3(w, w, d.magnitude), q, 0.012f, 0.1f);
        }

        // a wall from a to b with windows given as (from, to) in metres, sill 1.0 and head 1.9 above the floor
        private void HutWall(Vector3 a, Vector3 b, Vector3 outN, params Vector2[] windows)
        {
            Vector3 along = (b - a).normalized;
            float len = (b - a).magnitude, high = DeckTop - 0.28f - HutY, sill = 1.0f, head = 1.9f;
            var q = Quaternion.LookRotation(outN);
            void Part(float from, float to, float y0, float y1)
            {
                if (to - from < 0.05f) return;
                Solid("Hut_Wall", a + along * ((from + to) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f), new Vector3(to - from, y1 - y0, 0.14f), q, SurfaceType.Wood);
            }
            float at = 0f;
            foreach (var w in windows)
            {
                Part(at, w.x, 0f, high);
                Part(w.x, w.y, 0f, sill);
                Part(w.x, w.y, head, high);
                at = w.y;
            }
            Part(at, len, 0f, high);
            for (float from = 0f; from < len - 0.01f; from += 0.9f)
            {
                float w = Mathf.Min(0.93f, len - from), f = from;
                Corrugated(a + along * from + outN * (0.05f + F(0f, 0.012f)), along, Vector3.up, w, high + F(-0.02f, 0.02f), Chance(0.45f) ? RM.Rust : RM.Tin, 0.015f,
                    (u, v) => { foreach (var o in windows) if (f + u > o.x && f + u < o.y && v > sill && v < head) return true; return false; });
            }
            K.Use(RM.WoodDark);
            for (float u = 0.08f; u < len; u += Mathf.Max(0.8f, (len - 0.16f) / Mathf.Max(1f, Mathf.Round(len / 1.2f))))
            {
                bool inWindow = false;
                foreach (var o in windows) if (u > o.x - 0.05f && u < o.y + 0.05f) inWindow = true;
                if (!inWindow) Timber(a + along * u - outN * 0.02f, a + along * u - outN * 0.02f + Vector3.up * high, 0.09f);
            }
            foreach (float y in new[] { 0.08f, sill, head + 0.06f, high - 0.05f })
            {
                if (y > 0.5f && y < high - 0.3f) continue;
                Timber(a - outN * 0.025f + Vector3.up * y, b - outN * 0.025f + Vector3.up * y, 0.08f);
            }
            foreach (var o in windows)
            {
                Vector3 l = a + along * o.x, r = a + along * o.y;
                K.Use(RM.Wood);
                Timber(l + Vector3.up * sill + outN * 0.03f, r + Vector3.up * sill + outN * 0.03f, 0.11f);
                Timber(l + Vector3.up * head, r + Vector3.up * head, 0.1f);
                Timber(l + Vector3.up * sill, l + Vector3.up * head, 0.085f);
                Timber(r + Vector3.up * sill, r + Vector3.up * head, 0.085f);
                Timber((l + r) * 0.5f + Vector3.up * sill, (l + r) * 0.5f + Vector3.up * (sill + 0.35f), 0.035f);
            }
            for (int i = 0; i < 2; i++)
                Burst(a + along * F(0.3f, Mathf.Max(0.4f, len - 0.3f)) + Vector3.up * F(0.4f, 1.0f) + outN * 0.085f, outN, 0.25f, 4, RM.Alloy);
        }

        private void Hut()
        {
            Solid("Hut_Slab", new Vector3(39.5f, HutY - 0.4f, -16f), new Vector3(7.6f, 0.8f, 11.4f), SurfaceType.Concrete);
            // kerb of the old footing and a plank floor
            for (float z = -21.7f; z < -10.4f; z += 0.95f)
                foreach (float x in new[] { 35.9f, 43.1f })
                {
                    K.Use(RM.StoneDark);
                    Block(new Vector3(x, HutY - 0.27f, z + 0.47f), new Vector3(0.45f, 0.5f, 0.92f), Yaw(F(-1f, 1f)), 0.03f, 0.3f);
                }
            for (float x = 35.95f; x < 43.1f; x += 0.75f)
            {
                K.Use(RM.StoneDark);
                Block(new Vector3(x + 0.34f, HutY - 0.27f, -21.55f), new Vector3(0.72f, 0.5f, 0.35f), Quaternion.identity, 0.03f, 0.3f);
                Block(new Vector3(x + 0.34f, HutY - 0.27f, -10.45f), new Vector3(0.72f, 0.5f, 0.35f), Quaternion.identity, 0.03f, 0.3f);
            }
            for (float x = 36.1f; x < 42.9f; x += 0.235f)
            {
                K.Use(Chance(0.4f) ? RM.Wood : RM.WoodDark);
                float split = F(-19f, -13f);
                Block(new Vector3(x + 0.11f, HutY - 0.03f, (-21.4f + split) * 0.5f), new Vector3(0.22f, 0.06f, split + 21.4f - 0.01f), Quaternion.identity, 0.006f, 0.1f);
                Block(new Vector3(x + 0.11f, HutY - 0.03f, (split - 10.6f) * 0.5f), new Vector3(0.22f, 0.06f, -10.6f - split - 0.01f), Quaternion.identity, 0.006f, 0.1f);
            }
            HutWall(new Vector3(43f, HutY, -21.3f), new Vector3(43f, HutY, -10.7f), Vector3.right, new Vector2(2.2f, 3.7f), new Vector2(7.0f, 8.5f));
            HutWall(new Vector3(36f, HutY, -10.8f), new Vector3(43f, HutY, -10.8f), Vector3.forward, new Vector2(2.6f, 4.2f));
            HutWall(new Vector3(36f, HutY, -21.1f), new Vector3(36f, HutY, -17.3f), Vector3.left, new Vector2(1.2f, 2.6f));
            HutWall(new Vector3(36f, HutY, -14.4f), new Vector3(36f, HutY, -10.8f), Vector3.left);

            // posts, joists and the deck over it
            Solid("Hut_Deck", new Vector3(39.5f, JunglePlan.CommsDeckY, -16f), new Vector3(7.8f, 0.28f, 11.4f), SurfaceType.Wood);
            K.Use(RM.WoodDark);
            foreach (float x in new[] { 35.75f, 43.2f })
                foreach (float z in new[] { -21.5f, -17.2f, -14.5f, -10.5f })
                {
                    float foot = Ground(x, z) - 0.2f, roof = DeckTop + 2.25f;
                    Solid("Hut_Post", new Vector3(x, (foot + roof) * 0.5f, z), new Vector3(0.18f, roof - foot, 0.18f), SurfaceType.Wood);
                    K.Use(RM.WoodDark);
                    Timber(new Vector3(x, foot, z), new Vector3(x, roof, z), 0.18f);
                    K.Use(RM.StoneDark);
                    Block(new Vector3(x, Ground(x, z) + 0.06f, z), new Vector3(0.4f, 0.2f, 0.4f), Yaw(F(-20f, 20f)), 0.04f, 0.4f);
                    K.Use(RM.WoodDark);
                    Timber(new Vector3(x, DeckTop - 0.9f, z), new Vector3(x + (x < 39f ? 0.6f : -0.6f), DeckTop - 0.32f, z), 0.08f);
                }
            K.Use(RM.WoodDark);
            foreach (float x in new[] { 35.75f, 39.5f, 43.2f }) Timber(new Vector3(x, DeckTop - 0.22f, -21.7f), new Vector3(x, DeckTop - 0.22f, -10.3f), 0.16f);
            for (float z = -21.6f; z < -10.3f; z += 0.95f) Timber(new Vector3(35.65f, DeckTop - 0.11f, z), new Vector3(43.35f, DeckTop - 0.11f, z), 0.1f);
            for (float z = -21.7f; z < -10.35f; z += 0.245f)
            {
                K.Use(Chance(0.4f) ? RM.Wood : RM.WoodDark);
                Block(new Vector3(39.5f + F(-0.06f, 0.06f), DeckTop - 0.035f, z + 0.12f), new Vector3(7.8f + F(-0.1f, 0.25f), 0.07f, 0.225f), Yaw(F(-0.3f, 0.3f)), 0.008f, 0.15f);
            }

            // veranda rails: west (as before), east and north; open at the stair and at the drop
            void Rail(Vector3 a, Vector3 b)
            {
                Vector3 d = b - a;
                var q = Quaternion.LookRotation(d.normalized);
                Solid("Hut_Rail", (a + b) * 0.5f + Vector3.up * 0.52f, new Vector3(0.14f, 1.04f, d.magnitude), q, SurfaceType.Wood);
                int n = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / 0.75f));
                K.Use(RM.WoodDark);
                for (int i = 0; i <= n; i++) Timber(a + d * (i / (float)n), a + d * (i / (float)n) + Vector3.up * 1.05f, 0.085f);
                foreach (float y in new[] { 0.14f, 0.56f, 1.02f }) { K.Use(y > 0.9f ? RM.Wood : RM.WoodDark); Timber(a + Vector3.up * y, b + Vector3.up * y, y > 0.9f ? 0.1f : 0.07f); }
            }
            Rail(new Vector3(35.8f, DeckTop, -20.6f), new Vector3(35.8f, DeckTop, -13.1f));
            Rail(new Vector3(43.2f, DeckTop, -21.6f), new Vector3(43.2f, DeckTop, -10.4f));
            Rail(new Vector3(35.8f, DeckTop, -10.45f), new Vector3(43.2f, DeckTop, -10.45f));
            Sandbags(new Vector3(36.35f, DeckTop, -18.9f), 90f, 2.2f, 4);

            // the iron roof, one sheet gone and one hanging
            float eave = DeckTop + 2.25f;
            K.Use(RM.WoodDark);
            foreach (float z in new[] { -21.5f, -17.2f, -14.5f, -10.5f }) { Timber(new Vector3(35.4f, eave, z), new Vector3(39.5f, eave + 0.75f, z), 0.11f); Timber(new Vector3(43.55f, eave, z), new Vector3(39.5f, eave + 0.75f, z), 0.11f); }
            Timber(new Vector3(39.5f, eave + 0.76f, -21.9f), new Vector3(39.5f, eave + 0.76f, -10.1f), 0.13f);
            int sheet = 0;
            for (float z = -21.9f; z < -10.2f; z += 0.9f, sheet++)
                foreach (float s in new[] { -1f, 1f })
                {
                    if (s < 0f && sheet == 4) continue;
                    var from = new Vector3(39.5f + s * 4.25f, eave + 0.04f + F(0f, 0.02f), z);
                    Vector3 up = new Vector3(-s * 4.25f, 0.78f, 0f);
                    if (s < 0f && sheet == 5) up = new Vector3(3.9f, 1.5f, 0f);
                    Corrugated(from, Vector3.forward, up.normalized, 0.94f, up.magnitude, Chance(0.5f) ? RM.Rust : RM.Tin, 0.07f,
                        sheet == 9 && s > 0f ? (System.Func<float, float, bool>)((u, v) => Mathf.PerlinNoise(u * 4f, v * 2f) > 0.62f) : null);
                }
            // stair up from the south
            Stairway(new Vector3(39.5f, HutY, -25.8f), new Vector3(39.5f, JunglePlan.CommsDeckY, -21.7f), 1.8f);
        }

        // open timber stair on two strings with a hand rail
        private void Stairway(Vector3 foot, Vector3 head, float width)
        {
            foot.y = Ground(foot.x, foot.z);
            Vector3 run = head - foot, flat = new Vector3(run.x, 0f, run.z);
            var slope = Quaternion.LookRotation(run.normalized);
            Solid("Hut_Stair", (foot + head) * 0.5f - slope * Vector3.up * 0.16f, new Vector3(width, 0.32f, run.magnitude), slope, SurfaceType.Wood);
            int n = Mathf.RoundToInt(run.y / 0.2f);
            for (int i = 0; i < n; i++)
            {
                K.Use(Chance(0.35f) ? RM.Wood : RM.WoodDark);
                Block(foot + flat * ((i + 0.5f) / n) + Vector3.up * (run.y * (i + 0.6f) / n - 0.04f), new Vector3(width - 0.08f, 0.06f, flat.magnitude / n + 0.05f), Yaw(F(-1f, 1f)), 0.008f, 0.15f);
            }
            K.Use(RM.WoodDark);
            foreach (float s in new[] { -0.5f, 0.5f })
            {
                Vector3 off = Vector3.right * (s * width);
                Block((foot + head) * 0.5f + off - slope * Vector3.up * 0.14f, new Vector3(0.08f, 0.28f, run.magnitude + 0.1f), slope, 0.012f, 0.1f);
                for (int i = 0; i <= 4; i++) Timber(foot + run * (i / 4f) + off, foot + run * (i / 4f) + off + Vector3.up * 1.0f, 0.07f);
                K.Use(RM.Wood);
                Timber(foot + off + Vector3.up, head + off + Vector3.up, 0.075f);
                K.Use(RM.WoodDark);
                Solid("Hut_StairRail", (foot + head) * 0.5f + off + Vector3.up * 0.55f, new Vector3(0.09f, 0.9f, run.magnitude), slope, SurfaceType.Wood);
            }
        }

        private void RadioRoom()
        {
            // table with the set against the north wall
            var t = new Vector3(41.6f, HutY, -11.35f);
            void Table(Vector3 at, float w, float d)
            {
                Solid("Table", at + Vector3.up * 0.4f, new Vector3(w, 0.8f, d), SurfaceType.Wood);
                K.Use(RM.Wood);
                for (int i = 0; i < 4; i++) Block(at + new Vector3(0f, 0.77f, -d * 0.5f + d * (i + 0.5f) / 4f), new Vector3(w, 0.05f, d / 4f - 0.008f), Quaternion.identity, 0.006f, 0.1f);
                K.Use(RM.WoodDark);
                foreach (float x in new[] { -0.5f, 0.5f })
                    foreach (float z in new[] { -0.5f, 0.5f }) Block(at + new Vector3(x * (w - 0.12f), 0.37f, z * (d - 0.12f)), new Vector3(0.07f, 0.75f, 0.07f), Quaternion.identity, 0.01f, 0f);
            }
            Table(t, 1.8f, 0.7f);
            Radio(t + new Vector3(-0.35f, 0.8f, 0.08f), 180f);
            Radio(t + new Vector3(0.45f, 0.8f, 0.1f), 165f);
            Lantern(t + new Vector3(0.05f, 0.795f, 0.12f));
            K.Use(RM.Paper, true);
            for (int i = 0; i < 6; i++) K.Box(t + new Vector3(F(-0.6f, 0.7f), 0.8f + i * 0.001f, F(-0.22f, 0.0f)), new Vector3(0.21f, 0.002f, 0.29f), Yaw(F(-60f, 60f)));
            // chair pushed back
            K.Use(RM.WoodDark);
            var c = new Vector3(41.2f, HutY, -12.15f);
            Block(c + Vector3.up * 0.45f, new Vector3(0.42f, 0.05f, 0.42f), Yaw(20f), 0.008f, 0f);
            foreach (float x in new[] { -0.17f, 0.17f })
                foreach (float z in new[] { -0.17f, 0.17f }) K.Box(c + Yaw(20f) * new Vector3(x, z < 0f ? 0.46f : 0.22f, z), new Vector3(0.045f, z < 0f ? 0.92f : 0.45f, 0.045f), Yaw(20f));
            for (int i = 0; i < 2; i++) Block(c + Yaw(20f) * new Vector3(0f, 0.68f + i * 0.17f, -0.18f), new Vector3(0.38f, 0.09f, 0.025f), Yaw(20f), 0.006f, 0f);
            // shelves with tins on the east wall
            var s = new Vector3(42.6f, HutY, -19.6f);
            Solid("Shelf", s + Vector3.up * 0.8f, new Vector3(0.45f, 1.6f, 1.4f), SurfaceType.Wood);
            K.Use(RM.WoodDark);
            foreach (float z in new[] { -0.7f, 0.7f }) Block(s + new Vector3(0f, 0.8f, z), new Vector3(0.44f, 1.6f, 0.05f), Quaternion.identity, 0.008f, 0.1f);
            for (int k = 0; k < 4; k++)
            {
                float y = 0.15f + k * 0.45f;
                K.Use(RM.Wood);
                Block(s + Vector3.up * y, new Vector3(0.46f, 0.04f, 1.42f), Quaternion.identity, 0.006f, 0.1f);
                if (k == 3) break;
                for (float z = -0.55f; z < 0.6f; z += 0.3f)
                {
                    if (Chance(0.55f)) AmmoTin(s + new Vector3(0f, y + 0.02f, z), 90f + F(-8f, 8f));
                    else if (Chance(0.6f)) { K.Use(RM.Alloy, true); K.Rod(s + new Vector3(F(-0.1f, 0.1f), y + 0.02f, z), s + new Vector3(0f, y + 0.16f, z), 0.055f, 9); }
                }
            }
            // a cot with blanket along the south west
            Cot(new Vector3(37.0f, HutY, -20.3f), 90f);
            // the map board
            K.Use(RM.WoodDark);
            Block(new Vector3(42.86f, HutY + 1.55f, -15.6f), new Vector3(0.05f, 1.0f, 1.5f), Quaternion.identity, 0.01f, 0f);
            K.Use(RM.Paper, true);
            K.Box(new Vector3(42.82f, HutY + 1.55f, -15.6f), new Vector3(0.012f, 0.82f, 1.3f));
            K.Use(RM.Black, true);
            for (int i = 0; i < 14; i++) K.Rod(new Vector3(42.81f, HutY + F(1.25f, 1.85f), F(-16.1f, -15.1f)), new Vector3(42.81f, HutY + F(1.25f, 1.85f), F(-16.1f, -15.1f)), 0.004f, 4, false);
            K.Cable(new Vector3(42f, HutY + 1.0f, -11f), new Vector3(42.9f, DeckTop - 0.3f, -14f), 0.25f, 0.012f);
            Litter(new Vector3(39.8f, HutY + 0.005f, -15.5f), 2.2f, 24);
        }

        private void Radio(Vector3 at, float yaw)
        {
            var q = Yaw(yaw);
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            K.Use(RM.Olive, true);
            Block(P(0f, 0.16f, 0f), new Vector3(0.56f, 0.32f, 0.26f), q, 0.015f, 0f);
            K.Use(RM.Black, true);
            K.Box(P(0f, 0.16f, 0.135f), new Vector3(0.5f, 0.26f, 0.008f), q);
            K.Use(RM.Alloy, true);
            for (int i = 0; i < 4; i++) K.Rod(P(-0.18f + i * 0.12f, 0.08f, 0.135f), P(-0.18f + i * 0.12f, 0.08f, 0.165f), 0.025f, 9);
            foreach (float x in new[] { -0.12f, 0.12f }) K.Rod(P(x, 0.22f, 0.135f), P(x, 0.22f, 0.148f), 0.052f, 12);
            K.Rod(P(0.24f, 0.32f, -0.08f), P(0.24f, 0.95f, -0.08f), 0.006f, 4);
            K.Use(RM.Black, true);
            K.Cable(P(-0.24f, 0.1f, 0.14f), P(-0.1f, 0.02f, 0.28f), 0.05f, 0.008f);
            K.Box(P(-0.08f, 0.03f, 0.29f), new Vector3(0.06f, 0.05f, 0.16f), q * Yaw(30f));
        }

        private void Cot(Vector3 foot, float yaw)
        {
            var q = Yaw(yaw);
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            K.World();
            Solid("Cot", P(0f, 0.22f, 0f), new Vector3(0.75f, 0.44f, 1.95f), q, SurfaceType.Fabric);
            K.Use(RM.Iron, true);
            foreach (float x in new[] { -0.36f, 0.36f })
            {
                K.Rod(P(x, 0.4f, -0.97f), P(x, 0.4f, 0.97f), 0.022f, 6);
                foreach (float z in new[] { -0.8f, 0f, 0.8f }) K.Rod(P(x, 0.4f, z - 0.12f), P(x, 0f, z + 0.12f), 0.018f, 5);
            }
            K.Use(RM.Tarp);
            K.Sheet((u, v) => P((u - 0.5f) * 0.72f, 0.41f - 0.06f * Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI), (v - 0.5f) * 1.9f), 6, 10, 0.012f);
            float ph = F(0f, 9f);
            K.Use(RM.Canvas);
            K.Sheet((u, v) => P((u - 0.5f) * 0.86f, 0.43f - (Mathf.Abs(u - 0.5f) > 0.4f ? (Mathf.Abs(u - 0.5f) - 0.4f) * 1.6f : 0f) + Mathf.PerlinNoise(u * 4f + ph, v * 6f) * 0.08f, -0.2f + v * 1.05f), 10, 12, 0.012f);
            K.Use(RM.Paper);
            Sack(P(0f, 0.45f, -0.74f), q * Yaw(90f), 0.5f, 0.11f, 0.3f);
        }

        private void Mast()
        {
            var at = new Vector3(40.2f, DeckTop, -16f);
            const float H = 5.75f;
            Solid("Mast", at + Vector3.up * (H * 0.5f), new Vector3(0.5f, H, 0.5f), SurfaceType.Metal);
            Vector3 Leg(int i, float u)
            {
                float a = i * 2.0944f + 0.5f, r = Mathf.Lerp(0.36f, 0.14f, u);
                return at + new Vector3(Mathf.Cos(a) * r, u * H, Mathf.Sin(a) * r);
            }
            K.Use(RM.Rust);
            for (int i = 0; i < 3; i++)
            {
                K.Rod(Leg(i, 0f), Leg(i, 1f), 0.028f, 6);
                for (int k = 0; k < 9; k++)
                {
                    K.Rod(Leg(i, k / 9f), Leg((i + 1) % 3, (k + 1) / 9f), 0.011f, 4, false);
                    K.Rod(Leg(i, (k + 1) / 9f), Leg((i + 1) % 3, (k + 1) / 9f), 0.013f, 4, false);
                }
            }
            K.Use(RM.Iron, true);
            for (float y = 0.3f; y < H - 0.3f; y += 0.3f) K.Rod(Vector3.Lerp(Leg(0, y / H), Leg(1, y / H), 0.15f) + Vector3.left * 0.06f, Vector3.Lerp(Leg(0, y / H), Leg(1, y / H), 0.85f) + Vector3.left * 0.06f, 0.012f, 4);
            foreach (float u in new[] { 0.72f, 0.95f })
                foreach (var end in new[] { new Vector2(45.6f, -10f), new Vector2(45.6f, -22.5f), new Vector2(41.5f, -7f), new Vector2(42f, -27f) })
                {
                    if (u < 0.9f && end.x < 45f) continue;
                    K.Cable(Leg(0, u), On(end.x, end.y, 0.15f), 0.08f, 0.008f, 6);
                }
            K.Use(RM.Alloy, true);
            K.Rod(Leg(0, 1f), at + Vector3.up * (H + 1.3f), 0.012f, 5);
            for (int i = 0; i < 4; i++) K.Rod(at + new Vector3(-0.45f + i * 0.04f, H - 0.3f - i * 0.22f, 0f), at + new Vector3(0.45f - i * 0.04f, H - 0.3f - i * 0.22f, 0f), 0.009f, 4);
        }

        private void Generator(Vector3 foot, float yaw)
        {
            var q = Yaw(yaw);
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            K.World();
            Solid("Generator", P(0f, 0.55f, 0f), new Vector3(1.7f, 1.1f, 0.95f), q, SurfaceType.Metal);
            K.Use(RM.Iron);
            foreach (float z in new[] { -0.44f, 0.44f })
            {
                K.Rod(P(-0.86f, 0.08f, z), P(0.86f, 0.08f, z), 0.04f, 7);
                K.Rod(P(-0.86f, 1.08f, z), P(0.86f, 1.08f, z), 0.028f, 7);
                foreach (float x in new[] { -0.82f, 0.82f }) K.Rod(P(x, 0f, z), P(x, 1.1f, z), 0.028f, 7);
            }
            K.Use(RM.Olive);
            Block(P(-0.35f, 0.56f, 0f), new Vector3(0.8f, 0.78f, 0.74f), q, 0.04f, 0f);
            Block(P(0.3f, 0.92f, 0f), new Vector3(0.52f, 0.2f, 0.7f), q, 0.06f, 0f);
            K.Use(RM.Iron);
            K.Rod(P(0.1f, 0.42f, 0f), P(0.72f, 0.42f, 0f), 0.25f, 14);
            for (float x = 0.16f; x < 0.5f; x += 0.055f) K.Box(P(x, 0.66f, 0f), new Vector3(0.022f, 0.24f, 0.42f), q);
            K.Use(RM.Black, true);
            for (float y = 0.28f; y < 0.9f; y += 0.075f) K.Box(P(-0.755f, y, 0f), new Vector3(0.015f, 0.04f, 0.6f), q);
            K.Box(P(-0.35f, 0.7f, 0.38f), new Vector3(0.46f, 0.3f, 0.02f), q);
            K.Use(RM.Alloy, true);
            for (int i = 0; i < 3; i++) K.Rod(P(-0.5f + i * 0.15f, 0.72f, 0.39f), P(-0.5f + i * 0.15f, 0.72f, 0.41f), 0.04f, 10);
            K.Use(RM.Rust);
            K.Tube(new[] { P(0.55f, 0.6f, -0.2f), P(0.68f, 0.85f, -0.36f), P(0.68f, 1.25f, -0.4f), P(0.82f, 1.4f, -0.42f) }, 0.05f, 0.05f, 9);
            K.Use(RM.Black, true);
            K.Tube(new[] { P(-0.6f, 0.4f, 0.4f), P(-0.9f, 0.04f, 0.8f), P(0.2f, 0.03f, 1.3f), new Vector3(35.8f, HutY - 0.4f, -20.4f), new Vector3(36.1f, HutY + 0.05f, -20.6f) }, 0.022f, 0.022f, 5);
        }

        private void FuelDrum(Vector3 foot)
        {
            var go = new GameObject("FuelDrum_" + _solids++);
            go.transform.SetParent(Home, false);
            go.transform.position = foot;
            go.SetActive(false);   // the prop reads its health when it wakes
            var k = new RuinKit();
            DrumOf(k, Chance(0.5f) ? RM.Rust : RM.Olive);
            var mesh = k.Bake(C, Vector3.one, out var mats);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            var box = go.AddComponent<CapsuleCollider>();
            box.center = new Vector3(0f, 0.45f, 0f);
            box.radius = 0.31f;
            box.height = 0.94f;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;
            var prop = go.AddComponent<DestructibleProp>();
            prop.explosive = true;
            prop.surface = SurfaceType.Metal;
            prop.maxHealth = 65f;
            prop.blastRadius = 5.5f;
            prop.blastDamage = 85f;
            go.SetActive(true);
        }

        private void DrumOf(RuinKit k, RM body)
        {
            var yaw = Yaw(F(0f, 360f));
            k.Use(body);
            k.Tube(new[] { Vector3.zero, Vector3.up * 0.9f }, 0.29f, 0.29f, 18, false);
            k.Tube(new[] { Vector3.up * 0.855f, Vector3.up * 0.865f }, 0.283f, 0.283f, 18, true);
            foreach (float y in new[] { 0.012f, 0.3f, 0.6f, 0.89f })
                k.Tube(new[] { Vector3.up * (y - 0.016f), Vector3.up * y, Vector3.up * (y + 0.016f) }, 0.305f, 0.305f, 18, false);
            k.Use(RM.Iron);
            k.Rod(yaw * new Vector3(0.18f, 0.86f, 0f), yaw * new Vector3(0.18f, 0.892f, 0f), 0.035f, 8);
            k.Use(RM.Rust);
            k.Tube(new[] { Vector3.up * 0.44f, Vector3.up * 0.47f }, 0.293f, 0.293f, 18, false);
        }
    }
}
