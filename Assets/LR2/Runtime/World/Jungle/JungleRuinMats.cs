using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Jungle
{
    internal enum RM { Stone, StoneDark, StoneNew, Moss, Earth, Rust, Olive, Alloy, Iron, Black, Tin, Wood, WoodDark, Canvas, Tarp, Paper, Lamp, Skin, Sack, SackDamp, Patch, SackTan, SackOlive }

    /// <summary>The photographed materials the game already ships (LR2DetailSet), tinted for the jungle; cloth is made here.</summary>
    internal static partial class RuinMats
    {
        private static readonly Dictionary<RM, Material> s_mats = new Dictionary<RM, Material>();
        private static Texture2D s_weave, s_weaveNormal, s_matte;

        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
                foreach (var t in new[] { s_weave, s_weaveNormal, s_matte, s_hessian, s_hessianNormal, s_waxed })
                    if (t != null) Object.Destroy(t);
            }
            s_mats.Clear();
            s_weave = s_weaveNormal = s_matte = s_hessian = s_hessianNormal = s_waxed = null;
        }

        public static Material Get(JungleContext c, RM m)
        {
            if (s_mats.TryGetValue(m, out var had) && had != null) return had;
            Material r;
            switch (m)
            {
                case RM.Stone: r = From("M_LR2_TR_WornConcrete", new Color(0.47f, 0.44f, 0.35f), 0.55f, 0.35f, 2.0f); break;
                case RM.StoneDark: r = From("M_LR2_TR_WornConcrete", new Color(0.27f, 0.28f, 0.19f), 0.8f, 0.4f, 2.2f); break;
                case RM.StoneNew: r = From("M_LR2_TR_WornConcrete", new Color(0.70f, 0.63f, 0.47f), 0.9f, 0.25f, 1.4f); break;
                case RM.Moss: r = From("M_LR2_TR_WornConcrete", new Color(0.15f, 0.23f, 0.05f), 1.9f, 0.25f, 2.2f); break;
                case RM.Earth: r = From("M_LR2_TR_WornConcrete", new Color(0.20f, 0.14f, 0.085f), 0.7f, 0.3f, 2.0f); break;
                case RM.Rust: r = From("M_LR2_TR_RustPaint", new Color(0.56f, 0.46f, 0.40f), 0.55f, 0.8f, 1.2f); break;
                case RM.Olive: r = From("M_LR2_RS_SteelGrey", new Color(0.27f, 0.31f, 0.17f), 0.8f, 0.7f, 1.3f); break;
                case RM.Alloy: r = From("M_LR2_RS_SteelGrey", new Color(0.56f, 0.58f, 0.55f), 0.55f, 0.85f, 1.1f, 0.55f); break;
                case RM.Iron: r = From("M_LR2_DarkMetal", new Color(0.36f, 0.34f, 0.31f), 0.9f, 0.7f, 1.2f, 0.4f); break;
                case RM.Black: r = From("M_LR2_DarkMetal", new Color(0.05f, 0.045f, 0.04f), 1.1f, 0.35f, 1f); break;
                case RM.Tin: r = From("M_LR2_WT_Sheet", new Color(0.78f, 0.74f, 0.68f), 0.5f, 0.8f, 1.2f, 0.35f); break;
                case RM.Wood: r = Planks(new Color(0.62f, 0.50f, 0.36f)); break;
                case RM.WoodDark: r = Planks(new Color(0.34f, 0.27f, 0.19f)); break;
                case RM.Canvas: r = Cloth(new Color(0.46f, 0.42f, 0.28f)); break;
                case RM.Tarp: r = Waxed(new Color(0.21f, 0.24f, 0.13f), 0.34f); break;
                case RM.Patch: r = Waxed(new Color(0.27f, 0.25f, 0.16f), 0.22f); break;
                case RM.Sack: r = Hessian(new Color(0.37f, 0.32f, 0.22f), 0.12f); break;
                case RM.SackTan: r = Hessian(new Color(0.52f, 0.46f, 0.31f), 0.08f); break;
                case RM.SackOlive: r = Hessian(new Color(0.24f, 0.27f, 0.16f), 0.12f); break;
                case RM.SackDamp: r = Hessian(new Color(0.17f, 0.13f, 0.08f), 0.34f); break;
                case RM.Paper: r = Cloth(new Color(0.42f, 0.42f, 0.33f)); break;
                case RM.Skin: r = From("M_LR2_RS_SteelGrey", new Color(0.4f, 0.43f, 0.32f), 0.45f, 0.75f, 0.1f, 0.45f); break;   // smooth aircraft skin, no ribs
                default: return c.Mat(JungleMat.LampWarm);
            }
            r.name = "M_JungleRuin_" + m;
            if (Application.isPlaying) r.hideFlags = HideFlags.DontSave;
            return s_mats[m] = r;
        }

        private static Material Find(string name)
        {
            var set = Detail.LR2DetailSet.Load();
            if (set != null) foreach (var m in set.materials) if (m != null && m.name == name) return m;
            return null;
        }

        private static Material From(string name, Color tint, float perMetre, float smooth, float normal, float metal = 0f)
        {
            var src = Find(name);
            var m = src != null ? new Material(src) : new Material(Shader.Find("HDRP/Lit"));
            m.enableInstancing = true;
            m.SetColor("_BaseColor", tint);
            Set(m, "_TexWorldScale", perMetre);
            Set(m, "_SmoothnessRemapMax", smooth);
            Set(m, "_NormalScale", normal);
            if (metal > 0f) { Set(m, "_Metallic", 1f); Set(m, "_MetallicRemapMin", metal); Set(m, "_MetallicRemapMax", metal); }
            return m;
        }

        private static Material Planks(Color tint)
        {
            var m = From("M_LR2_RS_PalletWood", tint, 1f, 0.35f, 1.4f);
            m.SetTextureScale("_BaseColorMap", new Vector2(0.6f, 1.1f));
            return m;
        }

        private static Material Cloth(Color tint)
        {
            var m = From("M_LR2_RS_PalletWood", tint, 1f, 0.16f, 1.2f);
            Weave();
            m.SetTexture("_BaseColorMap", s_weave);
            m.SetTexture("_NormalMap", s_weaveNormal);
            // an own matt mask: without one the variant samples white, and the cloth shines like painted metal
            m.SetTexture("_MaskMap", s_matte);
            m.EnableKeyword("_MASKMAP");
            m.DisableKeyword("_DETAIL_MAP");
            m.SetTextureScale("_BaseColorMap", Vector2.one * 1.6f);
            Set(m, "_Smoothness", 0.06f);
            Set(m, "_SmoothnessRemapMin", 0f); Set(m, "_SmoothnessRemapMax", 1f);
            Set(m, "_Metallic", 0f); Set(m, "_MetallicRemapMin", 0f); Set(m, "_MetallicRemapMax", 0f);
            Set(m, "_AORemapMin", 0f); Set(m, "_AORemapMax", 1f);
            return m;
        }

        // coarse woven cloth with stains, tiles every 62 cm
        private static void Weave()
        {
            if (s_weave != null) return;
            const int S = 256;
            var d = new Color32[S * S];
            var n = new Color32[S * S];
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float thread = ((x / 3 + y / 3) & 1) == 0 ? Mathf.Sin((x % 3 + 0.5f) / 3f * Mathf.PI) : Mathf.Sin((y % 3 + 0.5f) / 3f * Mathf.PI);
                    float u = x / (float)S * Mathf.PI * 2f, v = y / (float)S * Mathf.PI * 2f;
                    float fold = Mathf.PerlinNoise(Mathf.Cos(u) * 1.7f + 5f, Mathf.Sin(u) * 1.7f + v) * 0.5f + Mathf.PerlinNoise(Mathf.Cos(v) * 3f + 9f, Mathf.Sin(v) * 3f + u * 2f) * 0.5f;
                    float stain = Mathf.Clamp01(0.45f + fold * 0.9f + thread * 0.18f);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(stain * 255f), 0, 255);
                    d[y * S + x] = new Color32(g, g, (byte)(g * 0.95f), 255);
                    h[y * S + x] = thread * 0.35f + fold * 1.4f;
                }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    var nv = new Vector3(h[y * S + (x + S - 1) % S] - h[y * S + (x + 1) % S], h[(y + S - 1) % S * S + x] - h[(y + 1) % S * S + x], 1f).normalized;
                    n[y * S + x] = new Color32(255, (byte)((nv.y * 0.5f + 0.5f) * 255f), 255, (byte)((nv.x * 0.5f + 0.5f) * 255f));
                }
            s_weave = Tex("jr_weave", S, d, false);
            s_weaveNormal = Tex("jr_weave_n", S, n, true);
            var matte = new Color32[16];
            for (int i = 0; i < 16; i++) matte[i] = new Color32(0, 255, 255, 16);
            s_matte = Tex("jr_matte", 4, matte, true);
        }

        private static Texture2D Tex(string name, int size, Color32[] px, bool linear)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, false);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            return t;
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
    }
}
