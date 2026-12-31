using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Where people lived and dug in: the south camp, the post on the north ridge, the stores on the strip and the banks that
    /// keep one team's ground out of the other's sight.</summary>
    internal sealed partial class Ruin
    {
        public void Camps()
        {
            Rng = C.Rng("camps");
            K.World();
            Tent(-36.6f, -25.5f, 80f, 3.8f);
            Tent(-16.4f, -31.8f, 8f, 3.6f);
            Tent(-37.8f, -38.2f, 45f, 3.4f);
            Fly(-28.3f, -24.3f, 4f);
            Fire(On(-28.6f, -27.2f));
            Sandbags(On(-17.0f, -26.0f), 42f, 3.6f, 5, 0.7f);
            Sandbags(On(-33.6f, -23.4f), -30f, 3.0f, 5, 0.5f);
            Sandbags(On(-21f, -25.9f), 15f, 3.2f, 5, 0.35f);
            CrateStack(-24.6f, -29.6f, 12f, false);
            CrateStack(-14.6f, -24.2f, -30f, true);
            Litter(On(-28f, -27.5f), 2.4f, 40);
            Litter(On(-23f, -28.5f), 2.0f, 24);
            Litter(On(-16.5f, -30f), 1.8f, 20);
            Litter(On(-35.5f, -27f), 1.8f, 20);
            for (int i = 0; i < 4; i++) Jerrycan(On(-30.6f + i * 0.24f, -26.3f + F(-0.08f, 0.08f)), F(-12f, 12f), i == 3);
            NorthPost();
        }

        // two poles, a ridge line and a sagging canvas, cots under it, sides open
        private void Tent(float x, float z, float yaw, float len)
        {
            var q = Yaw(yaw);
            var foot = On(x, z);
            Vector3 P(float a, float y, float b) => foot + q * new Vector3(a, y, b);
            float half = len * 0.5f, ph = F(0f, 9f);
            K.World();
            K.Use(RM.Tarp);
            K.Sheet((u, v) =>
            {
                float side = (u - 0.5f) * 2f, along = (v - 0.5f) * len;
                float droop = 0.14f * Mathf.Sin(v * Mathf.PI) * (1f - Mathf.Abs(side) * 0.6f);
                float y = 2.15f - Mathf.Abs(side) * 1.3f - droop + 0.035f * Mathf.Sin(v * 23f + ph) * Mathf.Abs(side)
                    + (Mathf.PerlinNoise(u * 11f + ph, v * 7f) - 0.5f) * 0.13f * (0.3f + Mathf.Abs(side)) - 0.05f * Mathf.Abs(Mathf.Sin(v * Mathf.PI * 3f)) * Mathf.Abs(side);
                return P(side * (1.75f + 0.08f * Mathf.Sin(v * 31f) * Mathf.Abs(side)), y, along);
            }, 24, 22, 0.012f, (i, j) => i < 3 && j > 15 || Mathf.PerlinNoise(i * 0.55f + ph, j * 0.55f) > 0.8f);
            // patches sewn on and mud splashed up the hems
            K.Use(RM.Canvas, true);
            for (int i = 0; i < 4; i++)
            {
                float s = Chance(0.5f) ? -1f : 1f, a = F(0.25f, 0.8f), b = F(-half * 0.7f, half * 0.7f);
                K.Box(P(s * a * 1.75f, 2.215f - a * 1.3f - 0.14f * Mathf.Sin((b / len + 0.5f) * Mathf.PI) * (1f - a * 0.6f), b), new Vector3(F(0.2f, 0.4f), 0.008f, F(0.2f, 0.4f)), q * Quaternion.Euler(0f, F(-20f, 20f), -s * 36.5f));
            }
            K.Use(RM.WoodDark);
            foreach (float e in new[] { -half, half })
            {
                Solid("Tent_Pole", P(0f, 1.05f, e), new Vector3(0.09f, 2.2f, 0.09f), q, SurfaceType.Wood);
                K.Rod(P(0f, -0.15f, e), P(0f, 2.2f, e), 0.042f, 8);
                foreach (float s in new[] { -1f, 1f })
                {
                    K.Rod(P(s * 1.75f, -0.12f, e), P(s * 1.75f, 0.86f, e), 0.028f, 6);
                    K.Use(RM.Canvas, true);
                    K.Cable(P(s * 1.75f, 0.85f, e), P(s * 2.5f, 0.02f, e + Mathf.Sign(e) * 0.4f), 0.03f, 0.008f);
                    K.Box(P(s * 2.5f, 0.04f, e + Mathf.Sign(e) * 0.4f), new Vector3(0.05f, 0.16f, 0.05f), q);
                    K.Cable(P(0f, 2.15f, e), P(0f, 0.02f, e * 1.8f), 0.02f, 0.008f);
                    K.Use(RM.WoodDark);
                }
            }
            // the canvas stops bullets like the thin thing it is: a sloped panel on either side
            foreach (float s in new[] { -1f, 1f })
                Solid("Tent_Roof", P(s * 0.9f, 1.47f, 0f), new Vector3(2.2f, 0.05f, len), q * Quaternion.Euler(0f, 0f, -s * 36.5f), SurfaceType.Fabric);
            Cot(P(-0.85f, 0f, -0.3f), yaw);
            if (len > 3.5f) Cot(P(0.85f, 0f, 0.35f), yaw + 3f);
            Crate(P(0.9f, 0f, -half + 0.55f), yaw + 8f, new Vector3(0.85f, 0.45f, 0.55f));
            Lantern(P(0.9f, 0.43f, -half + 0.55f));
            Litter(foot, 1.3f, 14);
        }

        // a flat tarp on four poles over the mess table
        private void Fly(float x, float z, float yaw)
        {
            var q = Yaw(yaw);
            var foot = On(x, z);
            Vector3 P(float a, float y, float b) => foot + q * new Vector3(a, y, b);
            K.World();
            K.Use(RM.Tarp);
            K.Sheet((u, v) => P((u - 0.5f) * 3.4f, 2.3f - 0.2f * Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI) - 0.18f * u + 0.03f * Mathf.Sin(v * 19f), (v - 0.5f) * 2.6f), 14, 12, 0.012f,
                (i, j) => Mathf.PerlinNoise(i * 0.5f, j * 0.5f + 7f) > 0.75f);
            foreach (float a in new[] { -1.7f, 1.7f })
                foreach (float b in new[] { -1.3f, 1.3f })
                {
                    float high = 2.3f - (a > 0f ? 0.18f : 0f);
                    Solid("Fly_Pole", P(a, high * 0.5f, b), new Vector3(0.1f, high, 0.1f), q, SurfaceType.Wood);
                    K.Use(RM.WoodDark);
                    K.Rod(P(a, -0.15f, b), P(a, high + 0.05f, b), 0.045f, 8);
                    K.Use(RM.Canvas, true);
                    K.Cable(P(a, high, b), P(a * 1.45f, 0f, b * 1.45f), 0.02f, 0.008f);
                }
            Solid("Table", P(0f, 0.4f, 0f), new Vector3(1.9f, 0.8f, 0.8f), q, SurfaceType.Wood);
            for (int i = 0; i < 5; i++) { K.Use(i % 2 == 0 ? RM.Wood : RM.WoodDark); Block(P(F(-0.03f, 0.03f), 0.78f, -0.32f + i * 0.16f), new Vector3(1.9f, 0.04f, 0.152f), q, 0.006f, 0.15f); }
            K.Use(RM.WoodDark);
            foreach (float a in new[] { -0.85f, 0.85f })
            {
                Block(P(a, 0.38f, 0f), new Vector3(0.08f, 0.76f, 0.7f), q, 0.01f, 0.1f);
                Block(P(a, 0.22f, 0.75f), new Vector3(0.1f, 0.44f, 0.28f), q, 0.01f, 0.1f);
            }
            Block(P(0f, 0.46f, 0.75f), new Vector3(2.0f, 0.05f, 0.3f), q, 0.008f, 0.1f);
            for (int i = 0; i < 4; i++)
            {
                K.Use(RM.Alloy, true);
                Vector3 p = P(F(-0.8f, 0.8f), 0.8f, F(-0.28f, 0.28f));
                K.Tube(new[] { p, p + Vector3.up * 0.09f }, 0.045f, 0.05f, 10, false);
            }
            AmmoTin(P(0.5f, 0.8f, 0.1f), yaw + 15f, true);
            Radio(P(-0.6f, 0.8f, -0.05f), yaw + 10f);
            Lantern(P(0.05f, 0.8f, -0.12f));
        }

        // ring of stones, charred wood and embers, a pot on a tripod
        private void Fire(Vector3 at)
        {
            K.World();
            K.Use(RM.Black, true);
            for (int i = 0; i < 9; i++)
            {
                Vector3 d = Yaw(i * 41f) * Vector3.forward * F(0.1f, 0.35f);
                K.Rod(at + d + Vector3.up * 0.05f, at - d * F(0.2f, 0.8f) + Vector3.up * F(0.06f, 0.14f), F(0.025f, 0.05f), 7);
            }
            K.Use(RM.StoneDark);
            for (int i = 0; i < 11; i++) Block(at + Yaw(i * 33f) * Vector3.forward * 0.52f + Vector3.up * 0.07f, new Vector3(F(0.18f, 0.27f), F(0.14f, 0.2f), F(0.16f, 0.22f)), Yaw(i * 33f), 0.045f, 0.4f);
            K.Use(RM.Iron, true);
            for (int i = 0; i < 3; i++) K.Rod(at + Yaw(i * 120f) * Vector3.forward * 0.65f, at + Vector3.up * 1.15f, 0.016f, 5);
            K.Rod(at + Vector3.up * 1.14f, at + Vector3.up * 0.62f, 0.005f, 4, false);
            K.Use(RM.Black, true);
            K.Tube(new[] { at + Vector3.up * 0.3f, at + Vector3.up * 0.34f, at + Vector3.up * 0.55f }, 0.1f, 0.17f, 14, true);
            K.Use(RM.Lamp, true);
            for (int i = 0; i < 6; i++) K.Box(at + new Vector3(F(-0.2f, 0.2f), 0.015f, F(-0.2f, 0.2f)), new Vector3(0.035f, 0.02f, 0.05f), Yaw(F(0f, 360f)));
            Crate(On(at.x + 1.25f, at.z + 0.2f), 25f, new Vector3(0.6f, 0.45f, 0.45f));
            Solid("FireStones", at + Vector3.up * 0.08f, new Vector3(1.2f, 0.18f, 1.2f), SurfaceType.Concrete);
        }

        private void CrateStack(float x, float z, float yaw, bool olive)
        {
            var q = Yaw(yaw);
            var foot = On(x, z);
            Crate(foot, yaw + F(-4f, 4f), new Vector3(1.25f, 0.75f, 0.85f), true, olive);
            Crate(foot + q * new Vector3(1.1f, 0f, 0.05f), yaw + F(-12f, 12f), new Vector3(0.85f, 0.6f, 0.7f), true, !olive);
            Crate(foot + q * new Vector3(F(-0.15f, 0.2f), 0.72f, 0f), yaw + F(-15f, 15f), new Vector3(0.9f, 0.55f, 0.65f), true, olive);
            AmmoTin(foot + q * new Vector3(1.1f, 0.57f, 0.05f), yaw + F(-30f, 30f), Chance(0.5f));
            Litter(foot, 1.5f, 8);
        }

        // a cut bank of earth held by logs: cover, and it blocks the long look
        private void Bank(Vector3 a, Vector3 b, float high, float deep = 1.5f)
        {
            a.y = Ground(a.x, a.z); b.y = Ground(b.x, b.z);
            Vector3 d = b - a, f = new Vector3(d.x, 0f, d.z).normalized, n = Vector3.Cross(Vector3.up, f);
            float len = d.magnitude;
            var q = Quaternion.LookRotation(f);
            Vector3 mid = (a + b) * 0.5f;
            Solid("Bank", mid + Vector3.up * (high * 0.5f - 0.15f), new Vector3(deep * 0.66f, high + 0.3f, len), q, SurfaceType.Dirt);
            float ph = F(0f, 9f);
            K.World();
            K.Use(RM.Earth);
            K.Sheet((u, v) =>
            {
                float along = (v - 0.5f) * (len + 0.9f), s = (u - 0.5f) * 2f;
                float end = Mathf.Clamp01((len * 0.5f + 0.45f - Mathf.Abs(along)) / 0.7f);
                float shape = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(s), 4f)), 0.6f);
                float lump = (Mathf.PerlinNoise(u * 7f + ph, v * len * 2.2f) - 0.5f) * 0.3f;
                Vector3 p = mid + f * along + n * (s * deep * 0.5f * (1f + lump * 0.4f));
                p.y = Ground(p.x, p.z) - 0.08f + (high + 0.08f + lump) * shape * (0.35f + 0.65f * end);
                return p;
            }, 14, Mathf.CeilToInt(len * 3f), 0.02f);
            // log revetment on the sides and sacks along the top
            foreach (float s in new[] { -1f, 1f })
                for (float y = 0.14f; y < high * 0.62f; y += 0.24f)
                {
                    K.Use(RM.WoodDark);
                    Vector3 off = n * (s * (deep * 0.5f - 0.01f - y * 0.08f)) + Vector3.up * y;
                    K.Tube(new[] { a + off - f * F(0f, 0.25f), mid + off + n * F(-0.04f, 0.04f), b + off + f * F(0f, 0.25f) }, F(0.11f, 0.13f), F(0.09f, 0.12f), 9, true, 0.14f, (int)(y * 100f + s));
                }
            foreach (float s in new[] { -1f, 1f })
                for (float u = 0.08f; u < 1f; u += 1.2f / len)
                {
                    Vector3 p = Vector3.Lerp(a, b, u) + n * (s * (deep * 0.5f + 0.07f));
                    K.Use(RM.WoodDark);
                    K.Rod(p - Vector3.up * 0.2f, p + Vector3.up * (high * 0.68f), 0.065f, 8);
                }
            for (float u = 0.3f; u < len - 0.2f; u += 0.56f)
            {
                K.Use(RM.Canvas);
                Sack(a + f * u + Vector3.up * (high + 0.02f) + n * F(-0.1f, 0.1f), Quaternion.LookRotation(n) * Yaw(F(-8f, 8f)), 0.6f, 0.23f, 0.4f);
            }
            for (int i = 0; i < 16; i++)
            {
                float u = F(0f, 1f), s = Chance(0.5f) ? -1f : 1f;
                Vector3 p = Vector3.Lerp(a, b, u) + n * (s * F(deep * 0.55f, deep * 0.95f));
                Rubble(On(p.x, p.z, 0.02f), 0.2f, 2, 0.14f, RM.Earth);
            }
        }

        private void Wire(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a, f = d.normalized, n = Vector3.Cross(Vector3.up, f);
            var p = new List<Vector3>();
            float turns = d.magnitude / 0.28f;
            int count = Mathf.CeilToInt(turns * 9f);
            for (int i = 0; i <= count; i++)
            {
                float u = i / (float)count, ang = u * turns * Mathf.PI * 2f;
                Vector3 c = a + d * u;
                p.Add(On(c.x, c.z, 0.33f) + n * (Mathf.Cos(ang) * 0.32f) + Vector3.up * (Mathf.Sin(ang) * 0.32f) + f * (0.06f * Mathf.Sin(ang * 0.7f)));
            }
            K.World();
            K.Use(RM.Iron, true);
            K.Tube(p, 0.007f, 0.007f, 3, false);
            for (int i = 0; i < p.Count; i += 5) { K.Rod(p[i] - f * 0.03f, p[i] + f * 0.03f + Vector3.up * 0.02f, 0.004f, 3, false); }
            K.Use(RM.Rust, true);
            for (float u = 0f; u <= 1.001f; u += 0.25f) { Vector3 c = a + d * u; K.Rod(On(c.x, c.z, -0.1f), On(c.x, c.z, 0.75f), 0.02f, 5); }
            var mid = (a + b) * 0.5f;
            Solid("Wire", On(mid.x, mid.z, 0.3f), new Vector3(0.45f, 0.6f, d.magnitude), Quaternion.LookRotation(f), SurfaceType.Metal);
        }

        private void NorthPost()
        {
            // flag at (16, 29): banks to the south west and south east, the post behind them
            Bank(new Vector3(9.6f, 0f, 28.8f), new Vector3(13.6f, 0f, 26.6f), 1.25f);
            Bank(new Vector3(18.6f, 0f, 26.4f), new Vector3(23.2f, 0f, 28.2f), 1.25f);
            Sandbags(On(16.1f, 26.1f), 180f, 2.6f, 4, 0.3f);
            Wire(new Vector3(8.2f, 0f, 26.6f), new Vector3(13.2f, 0f, 24.6f));
            Wire(new Vector3(19.0f, 0f, 23.4f), new Vector3(24.5f, 0f, 26.0f));
            CrateStack(12.0f, 30.6f, 15f, true);
            Crate(On(19.7f, 29.4f), -8f, new Vector3(1.0f, 0.6f, 0.7f));
            Radio(On(19.55f, 29.4f, 0.57f), 200f);
            Lantern(On(20.05f, 29.45f, 0.57f));
            K.Use(RM.Black, true);
            K.Cable(On(19.7f, 29.6f, 0.6f), On(22.6f, 28.6f, 0.05f), 0.15f, 0.01f, 10);
            // logs piled for the next wall
            K.Use(RM.WoodDark);
            for (int i = 0; i < 6; i++)
            {
                int row = i < 3 ? 0 : i < 5 ? 1 : 2;
                float x = 21.9f + (i - (row == 0 ? 1f : row == 1 ? 3.5f : 5f)) * 0.3f;
                Vector3 p = On(x, 30.3f, 0.12f + row * 0.24f);
                K.Use(RM.WoodDark);
                K.Tube(new[] { p + Vector3.back * F(1.0f, 1.3f), p + Vector3.forward * F(0.9f, 1.2f) }, 0.145f, 0.13f, 10, true, 0.1f, i);
            }
            Solid("Logs", On(21.9f, 30.3f, 0.3f), new Vector3(0.9f, 0.6f, 2.2f), SurfaceType.Wood);
            Litter(On(16f, 27.6f), 1.8f, 24);
            Litter(On(19f, 29f), 1.5f, 12);
            for (int i = 0; i < 5; i++) AmmoTin(On(15.0f + i * 0.33f + F(-0.05f, 0.05f), 26.8f), F(-15f, 15f), i == 2);
            Jerrycan(On(13.3f, 29.2f), 70f);
            Jerrycan(On(13.55f, 29.4f), 55f);
        }

        // the crates and sandbags of the first draft, at its places, made properly
        public void Stores()
        {
            Rng = C.Rng("stores");
            K.World();
            Sandbags(new Vector3(26.5f, JunglePlan.AirstripY + 0.04f, -14.5f), 0f, 3.2f, 5);
            Sandbags(new Vector3(26.5f, JunglePlan.AirstripY + 0.04f, 18.5f), 180f, 3.2f, 5);
            Vector2[] at = { new Vector2(21.5f, -22f), new Vector2(31.5f, -20f), new Vector2(31.8f, -4f), new Vector2(21.2f, 12f), new Vector2(31.0f, 14f),
                new Vector2(29.5f, -29f), new Vector2(19.5f, -29f), new Vector2(19.5f, 29f), new Vector2(-17.5f, 29f), new Vector2(36.5f, -26.5f) };
            for (int i = 0; i < at.Length; i++)
            {
                float turned = F(-20f, 20f) + (i % 3 == 0 ? 90f : 0f);
                CrateStack(at[i].x - 0.3f, at[i].y, turned, i % 2 == 0);
                if (i < 6) StackExtra(i, at[i].x - 0.3f, at[i].y, turned);
            }
            // a net on poles over the stores by the strip
            var c = On(21.3f, 12f);
            foreach (float x in new[] { -1.6f, 1.9f })
                foreach (float z in new[] { -1.5f, 1.5f })
                {
                    K.Use(RM.WoodDark);
                    K.Rod(c + new Vector3(x, -0.2f, z), c + new Vector3(x, 2.2f, z), 0.04f, 7);
                    Solid("Net_Pole", c + new Vector3(x, 1.1f, z), new Vector3(0.09f, 2.2f, 0.09f), SurfaceType.Wood);
                }
            // a torn shelter cloth stretched between the poles (the open wire net read as one thin bar across the plane's nose)
            float ph = F(0f, 9f);
            K.Use(RM.Tarp);
            K.Sheet((u, v) =>
            {
                float x = Mathf.Lerp(-1.6f, 1.9f, u), z = Mathf.Lerp(-1.5f, 1.5f, v);
                float belly = Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI);
                float y = 2.2f - 0.32f * belly + (Mathf.PerlinNoise(u * 6f + ph, v * 5f) - 0.5f) * 0.14f;
                if (u > 0.999f) { y -= 0.5f * Mathf.PerlinNoise(v * 4f, ph); x += 0.12f; }
                return c + new Vector3(x, y, z);
            }, 48, 40, 0.012f, (i, j) => (i > 30 || j < 8) && Mathf.PerlinNoise(i * 0.19f + ph, j * 0.21f) + 0.35f * Mathf.PerlinNoise(i * 0.7f, j * 0.7f + ph) > 0.92f);
            // scorch under the burning engine
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib != null && lib.fuelScorch != null)
            {
                var go = new GameObject("EngineScorch");
                go.SetActive(false);
                go.transform.SetParent(Home, false);
                go.transform.SetPositionAndRotation(new Vector3(33.2f, JunglePlan.AirstripY + 0.25f, -10f), Quaternion.Euler(90f, 22f, 0f));
                var dp = go.AddComponent<UnityEngine.Rendering.HighDefinition.DecalProjector>();
                dp.material = lib.fuelScorch;
                dp.size = new Vector3(6.5f, 6.5f, 0.8f);
                go.SetActive(true);
            }
        }

        public void Blockers()
        {
            Rng = C.Rng("blockers");
            // a deep girder of the old span stands on its edge in the river south of the break
            const float Z = -3.52f, X0 = -5.0f, X1 = -1.2f, Lo = -0.9f;
            float Top(float x) => 2.95f - 0.12f * Mathf.PingPong(x * 2.3f, 1f) - Mathf.Max(0f, x + 1.8f) * 1.1f;
            K.World();
            for (float x = X0; x < X1 - 0.01f; x += 0.95f)
            {
                float t = Top(x + 0.47f);
                Solid("Girder_Down", new Vector3(x + 0.475f, (Lo + t) * 0.5f, Z), new Vector3(0.95f, t - Lo, 0.2f), SurfaceType.Metal);
            }
            K.Use(RM.Rust);
            foreach (float s in new[] { -0.05f, 0.05f })
                K.Sheet((u, v) => { float x = Mathf.Lerp(X0, X1, u); return new Vector3(x, Mathf.Lerp(Lo, Top(x), v), Z + s + 0.015f * Mathf.Sin(x * 4f) * Mathf.Sin(v * 5f)); }, 20, 6, 0.014f);
            foreach (float y in new[] { -0.2f, 0.9f }) Block(new Vector3((X0 + X1) * 0.5f, y, Z), new Vector3(X1 - X0, 0.09f, 0.24f), Quaternion.identity, 0.01f, 0.1f);
            for (float x = X0 + 0.06f; x < X1; x += 0.62f)
            {
                K.Use(RM.Rust);
                foreach (float s in new[] { -1f, 1f }) K.Box(new Vector3(x, (Lo + Top(x)) * 0.5f, Z + s * 0.085f), new Vector3(0.08f, Top(x) - Lo - 0.04f, 0.05f));
                K.Use(RM.Iron, true);
                foreach (float s in new[] { -1f, 1f })
                    for (float y = 0f; y < Top(x) - 0.1f; y += 0.24f) K.Rivet(new Vector3(x, y, Z + s * 0.112f), new Vector3(0f, 0f, s), 0.022f);
            }
            K.Use(RM.Rust);
            for (float x = X0; x < X1 - 0.3f; x += 0.45f) K.Beam(new Vector3(x, Top(x), Z), new Vector3(x + 0.45f, Top(x + 0.45f), Z), 0.2f, 0.06f);
            Burst(new Vector3(-3.4f, 2.0f, Z - 0.07f), Vector3.back, 0.6f, 7, RM.Alloy);
            Burst(new Vector3(-2.6f, 1.5f, Z + 0.07f), Vector3.forward, 0.5f, 5, RM.Alloy);
        }
    }
}
