using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>The materials of a dome breach: a soft ragged puff of frozen air and a sliver of glass, on the game's particle
    /// shader (the library's mist drew here as ruled squares).</summary>
    internal static class MoonBreachFx
    {
        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>();

        public static Material Puff => Get("puff", 1.0f, (u, v) =>
        {
            float x = u * 2f - 1f, y = v * 2f - 1f;
            float n = Mathf.PerlinNoise(u * 5f + 3f, v * 5f + 9f) * 0.65f + Mathf.PerlinNoise(u * 13f, v * 13f) * 0.35f;
            float r = Mathf.Sqrt(x * x + y * y) + (n - 0.5f) * 0.7f;
            float a = Mathf.Clamp01(1f - r);
            return new Color(1f, 1f, 1f, a * a * (3f - 2f * a) * Mathf.Clamp01(n * 1.7f - 0.2f));
        });

        public static Material Sliver => Get("sliver", 1.6f, (u, v) =>
        {
            // an uneven triangle, brighter along its broken edges
            float e0 = v - 0.14f - u * 0.1f, e1 = (0.95f - v) * 0.55f - (u - 0.5f) * 0.9f + 0.05f, e2 = (0.95f - v) * 0.3f + (u - 0.42f) * 1.1f;
            float inside = Mathf.Min(e0, Mathf.Min(e1, e2));
            if (inside <= 0f) return new Color(1f, 1f, 1f, 0f);
            float edge = Mathf.Clamp01(1f - inside * 16f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(0.22f + edge * 0.78f));
        });

        public static void Forget()
        {
            if (Application.isPlaying)
                foreach (var m in s_mats.Values)
                {
                    if (m == null) continue;
                    var t = m.GetTexture("_MainTex");
                    if (t != null) Object.Destroy(t);
                    Object.Destroy(m);
                }
            s_mats.Clear();
        }

        private static Material Get(string name, float intensity, System.Func<float, float, Color> at)
        {
            if (s_mats.TryGetValue(name, out var had) && had != null) return had;
            var sh = Shader.Find("LR2/ParticleUnlit");
            if (sh == null) return null;
            const int n = 128;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) px[y * n + x] = at((x + 0.5f) / n, (y + 0.5f) / n);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "moon_fx_" + name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(true, true);
            var m = new Material(sh) { name = "M_Moon_" + name, hideFlags = HideFlags.DontSave, renderQueue = 3100 };
            m.SetTexture("_MainTex", t);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_SoftFade", 0.4f);
            s_mats[name] = m;
            return m;
        }

        /// <summary>Fades in quickly and out at the end of a particle's life.</summary>
        public static void Fade(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }
    }
}
