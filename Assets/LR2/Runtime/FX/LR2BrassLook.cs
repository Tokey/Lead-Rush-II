using System.Collections.Generic;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// Fired brass as it comes out of a rifle: duller and browner than new polished brass, with blotches of soot and scratches.
    /// The case's bright material is swapped for one copy of it (made once, shared by every case, and by the cases that stay on
    /// the floor, which take the materials of the flying one). Since 12-27 only with <c>-lr2NewBrass</c>.
    /// </summary>
    public static class LR2BrassLook
    {
        private static readonly Dictionary<Material, Material> Swap = new Dictionary<Material, Material>();
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static Texture2D s_map;

        public static void Dress(GameObject shell)
        {
            if (Done.Count > 2048) Done.Clear();
            if (!Done.Add(shell.GetHashCode())) return;       // pooled: each copy once
            var r = shell.GetComponent<MeshRenderer>();
            if (r == null) return;
            var mats = r.sharedMaterials;
            if (mats.Length == 0 || mats[0] == null || !mats[0].name.Contains("Brass")) return;
            if (!Swap.TryGetValue(mats[0], out var dull) || dull == null)
            {
                if (s_map == null) s_map = Map(128);
                dull = new Material(mats[0]) { name = mats[0].name + " (fired)", hideFlags = HideFlags.DontSave };
                if (dull.HasProperty("_BaseColor")) dull.SetColor("_BaseColor", new Color(0.56f, 0.43f, 0.23f, 1f));
                if (dull.HasProperty("_Smoothness")) dull.SetFloat("_Smoothness", 0.40f);
                if (dull.HasProperty("_BaseColorMap"))
                {
                    dull.SetTexture("_BaseColorMap", s_map);
                    dull.EnableKeyword("_COLORMAP");
                }
                Swap[mats[0]] = dull;
                Done.Add(dull.GetHashCode());
            }
            mats[0] = dull;
            r.sharedMaterials = mats;
            // a case is a few pixels in a mirror, and forty of them were in every ray traced pass
            if (r.rayTracingMode != UnityEngine.Experimental.Rendering.RayTracingMode.Off) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
        }

        private static Texture2D Map(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float soot = Mathf.Clamp01((Mathf.PerlinNoise(u * 5f + 11f, v * 4f + 3f) - 0.45f) * 2.6f);
                    float scratch = Mathf.PerlinNoise(u * 60f, v * 5f) > 0.72f ? 1.12f : 1f;
                    float k = Mathf.Lerp(1f, 0.42f, soot) * scratch * Mathf.Lerp(0.88f, 1f, Mathf.PerlinNoise(u * 23f, v * 23f));
                    px[y * size + x] = new Color(Mathf.Clamp01(k), Mathf.Clamp01(k * (1f - 0.04f * soot)), Mathf.Clamp01(k * (1f - 0.02f * soot)), 1f);
                }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "LR2 fired brass", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
