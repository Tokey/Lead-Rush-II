using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Moon
{
    /// <summary>Wheel tracks, boot prints and blast scorches in the dust, as projected decals.</summary>
    public static class MoonDecals
    {
        private static Material s_track, s_boots, s_scorch;
        private static readonly List<Object> s_made = new List<Object>();

        public static void Forget()
        {
            if (Application.isPlaying) foreach (var o in s_made) if (o != null) Object.Destroy(o);
            s_made.Clear();
            s_track = s_boots = s_scorch = null;
        }

        public static void Build(MoonContext c)
        {
            var src = Resources.Load<Material>("LR2/FX/M_FX_FuelScorch");
            if (src == null) return;
            s_track = Make(src, "MoonTrack", TrackPicture());
            s_boots = Make(src, "MoonBoots", BootPicture());
            s_scorch = Make(src, "MoonScorch", ScorchPicture());
            var home = MoonContext.Child(c.Props, "Decals");
            var rng = c.Rng("decals");

            // the rovers' ways
            Way(home, s_track, 2.3f, 4f, new[] { V(-42, -34), V(-30, -30), V(-22, -20), V(-23, -8), V(-24.5f, -4) });
            Way(home, s_track, 2.3f, 4f, new[] { V(-24.5f, -3), V(-21, 6), V(-27, 17), V(-34, 27), V(-30, 37) });
            Way(home, s_track, 2.3f, 4f, new[] { V(13, 33), V(20, 27), V(34, 24), V(40, 30) });
            Way(home, s_track, 2.3f, 4f, new[] { V(-8, -36), V(6, -34), V(20, -28), V(34, -30), V(42, -36) });
            // boots from the locks outwards
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(-16.5f, 0), V(-20, -1), V(-23, -3) });
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(-16.5f, 1), V(-24, 9), V(-27, 17), V(-32, 20) });
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(-10, -30), V(-18, -24), V(-27, -19), V(-30, -22) });
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(4, -31), V(1, -24), V(-4, -16), V(-7, -10) });
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(-4, 31), V(1, 24), V(4, 16), V(7, 10) });
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(27, -16), V(27, -20), V(15, -26), V(14, -31) });
            Way(home, s_boots, 0.75f, 2.4f, new[] { V(27, 16), V(29, 25), V(22, 28) });
            for (int i = 0; i < 50; i++)
            {
                float x = -40f + 80f * (float)rng.NextDouble(), z = -36f + 72f * (float)rng.NextDouble();
                if (MoonPlan.InBase(x, z, 1f)) continue;
                float a = (float)rng.NextDouble() * 360f;
                Vector2 to = V(x + Mathf.Sin(a) * 3f, z + Mathf.Cos(a) * 3f);
                Way(home, s_boots, 0.7f, 2.4f, new[] { V(x, z), to });
            }
            foreach (var p in new[] { V(-15, -22), V(14.5f, 18), V(-28, 2), V(36, -26), V(-6, 30), V(16, -4), V(-35, 27), V(7, -34), V(13, 33), V(-19, 12), V(24, -34) })
                Put(home, s_scorch, MoonPlan.OnGround(p.x, p.y), (float)rng.NextDouble() * 360f, new Vector3(5f, 5f, 1.6f), 0.85f);
            Put(home, s_scorch, new Vector3(26f, 0f, 5f), 40f, new Vector3(6f, 6f, 1f), 0.7f);
            Put(home, s_scorch, new Vector3(-33.5f, 0f, -31.5f), 0f, new Vector3(9f, 9f, 1f), 0.7f);
        }

        private static Vector2 V(float x, float z) => new Vector2(x, z);

        private static void Way(Transform home, Material m, float width, float piece, Vector2[] pts)
        {
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                Vector2 d = pts[i + 1] - pts[i];
                float len = d.magnitude, yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / piece));
                for (int k = 0; k < n; k++)
                {
                    Vector2 p = pts[i] + d * ((k + 0.5f) / n);
                    if (MoonPlan.InBase(p.x, p.y, 0.2f)) continue;
                    Put(home, m, MoonPlan.OnGround(p.x, p.y), yaw, new Vector3(width, len / n * 1.04f, 0.9f), 1f);
                }
            }
        }

        private static void Put(Transform home, Material m, Vector3 at, float yaw, Vector3 size, float fade)
        {
            var go = new GameObject("MoonDecal");
            go.SetActive(false);
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(at + Vector3.up * 0.15f, Quaternion.Euler(90f, yaw, 0f));
            var dp = go.AddComponent<DecalProjector>();
            dp.material = m;
            dp.size = size;
            dp.pivot = new Vector3(0f, 0f, 0.15f);
            dp.fadeFactor = fade;
            dp.drawDistance = 55f;
            go.SetActive(true);
        }

        private static Material Make(Material src, string name, Texture2D tex)
        {
            var m = new Material(src) { name = name, hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
            s_made.Add(m);
            s_made.Add(tex);
            return m;
        }

        private static Texture2D Tex(string name, int w, int h, System.Func<float, float, Color> at)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) px[y * w + x] = at((x + 0.5f) / w, (y + 0.5f) / h);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        // two ruts with chevron bars
        private static Texture2D TrackPicture() => Tex("moon_track", 256, 512, (u, v) =>
        {
            float side = Mathf.Min(Mathf.Abs(u - 0.17f), Mathf.Abs(u - 0.83f));
            float inside = Mathf.Clamp01((0.11f - side) * 40f);
            float local = u < 0.5f ? u - 0.17f : 0.83f - u;
            bool bar = Mathf.Repeat(v * 26f + Mathf.Abs(local) * 30f, 1f) < 0.5f;
            float noise = Mathf.PerlinNoise(u * 40f, v * 80f);
            float tone = bar ? 0.075f : 0.2f;
            float edge = Mathf.Clamp01(1f - Mathf.Abs(side - 0.12f) * 60f);
            if (edge > 0f && inside < 0.5f) return new Color(0.5f, 0.49f, 0.47f, edge * 0.55f * noise);
            return new Color(tone, tone * 0.98f, tone * 0.95f, inside * (0.55f + noise * 0.3f));
        });

        // a line of boot soles, left and right
        private static Texture2D BootPicture() => Tex("moon_boots", 128, 512, (u, v) =>
        {
            float a = 0f, tone = 0.12f;
            for (int i = 0; i < 4; i++)
            {
                float cu = i % 2 == 0 ? 0.3f : 0.7f, cv = 0.125f + i * 0.25f;
                float dx = (u - cu) / 0.17f, dy = (v - cv) / 0.085f;
                float d = dx * dx * dx * dx + dy * dy;
                if (d > 1.5f) continue;
                if (d < 1f)
                {
                    a = 0.85f;
                    tone = Mathf.Repeat((v - cv) * 75f, 1f) < 0.45f ? 0.06f : 0.19f;
                }
                else if (a < 0.1f) { a = (1.5f - d) * 0.7f; tone = 0.45f; }
            }
            return new Color(tone, tone * 0.98f, tone * 0.95f, a * (0.7f + 0.5f * Mathf.PerlinNoise(u * 30f, v * 100f)));
        });

        // a blast: dark heart, rays of thrown soil
        private static Texture2D ScorchPicture() => Tex("moon_scorch", 256, 256, (u, v) =>
        {
            float x = u * 2f - 1f, y = v * 2f - 1f, r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
            float ray = Mathf.PerlinNoise(a * 9f + 40f, r * 1.5f), grain = Mathf.PerlinNoise(u * 36f, v * 36f);
            float core = Mathf.Clamp01((0.34f - r + (grain - 0.5f) * 0.25f) * 6f);
            float rays = Mathf.Clamp01((ray - 0.45f) * 5f) * Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 4f);
            float alpha = Mathf.Clamp01(core * 0.92f + rays * 0.75f + Mathf.Clamp01(0.55f - r) * grain);
            float tone = core > 0.3f ? 0.035f : 0.11f;
            return new Color(tone, tone, tone, alpha * Mathf.Clamp01((1f - r) * 5f));
        });
    }
}
