using System.Collections.Generic;
using LR2.World.Detail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Mars
{
    /// <summary>Surface palette of Redrock Pit. Colours are tinted over a few surface kinds that are drawn at run time.</summary>
    public enum MarsMat
    {
        Regolith, RegolithDark, RockTan, RockRust, RockPale, Basalt,
        RustMetal, PaintRust, PaintWhite, DarkSteel, TarpWhite, Concrete, PipeOrange, SolarCell,
        GlassDirty, GlassGrow, HydroPlant, LanderHull, LanderGold, SafetyYellow, Rubber, Char,
        LampWarm, LampGrow, LampRed, LampCool, Screen, Sinter, SinterDark,
        StoneTan, StoneRust, StoneBasalt, Dust, Heap,
        Count
    }

    /// <summary>
    /// Clones of the triplanar HDRP/Lit template of <see cref="LR2DetailSet"/> (so the shader is in the build), with albedo,
    /// normal and mask maps made in code (<see cref="MarsTex"/>): the test build and the players have the same ground.
    /// </summary>
    public static class MarsMaterials
    {
        private struct Spec
        {
            public MarsTex.Kind kind;
            public float metres, smooth, metal, normal;
            public Color tint;
            public Color glow;
        }

        private static readonly Dictionary<int, Material> s_mats = new Dictionary<int, Material>(32);
        private static Material s_plain, s_tri, s_glass;

        private static Spec S(MarsTex.Kind k, int r, int g, int b, float metres, float smooth, float metal = 0f, float normal = 1f) =>
            new Spec { kind = k, tint = new Color(r / 255f, g / 255f, b / 255f), metres = metres, smooth = smooth, metal = metal, normal = normal };

        private static Spec Glow(float r, float g, float b, float nits) =>
            new Spec { kind = MarsTex.Kind.None, tint = new Color(r, g, b), smooth = 0.5f, glow = new Color(r, g, b) * nits };

        private static Spec Of(MarsMat m)
        {
            switch (m)
            {
                case MarsMat.Regolith: return S(MarsTex.Kind.Sand, 182, 136, 102, 3.6f, 0.14f, 0f, 1.1f);
                case MarsMat.RegolithDark: return S(MarsTex.Kind.Sand, 112, 82, 68, 2.4f, 0.16f, 0f, 1.3f);
                case MarsMat.RockTan: return S(MarsTex.Kind.Sandstone, 184, 138, 102, 4.6f, 0.2f, 0f, 1.5f);
                case MarsMat.RockRust: return S(MarsTex.Kind.Sandstone, 152, 101, 75, 4.0f, 0.2f, 0f, 1.5f);
                case MarsMat.RockPale: return S(MarsTex.Kind.Sandstone, 205, 176, 146, 5.0f, 0.18f, 0f, 1.3f);
                case MarsMat.Basalt: return S(MarsTex.Kind.Lava, 92, 82, 79, 2.6f, 0.3f, 0f, 1.6f);
                case MarsMat.StoneTan: return S(MarsTex.Kind.Sandstone, 186, 138, 102, 1.9f, 0.22f, 0f, 1.35f);
                case MarsMat.StoneRust: return S(MarsTex.Kind.Sandstone, 156, 101, 74, 1.7f, 0.22f, 0f, 1.35f);
                case MarsMat.StoneBasalt: return S(MarsTex.Kind.Lava, 96, 85, 81, 1.5f, 0.34f, 0f, 1.5f);
                case MarsMat.Dust: return S(MarsTex.Kind.Dust, 184, 136, 102, 1f, 0.14f);
                case MarsMat.Heap: return S(MarsTex.Kind.Sand, 184, 137, 102, 2.1f, 0.13f, 0f, 1.1f);       // sand blown together: finer than the ground
                case MarsMat.RustMetal: return S(MarsTex.Kind.Rust, 128, 84, 60, 1.8f, 0.42f, 0.55f);
                case MarsMat.PaintRust: return S(MarsTex.Kind.Paint, 170, 124, 82, 2.4f, 0.46f, 0.15f);
                case MarsMat.PaintWhite: return S(MarsTex.Kind.Paint, 216, 216, 210, 2.4f, 0.48f, 0.1f);
                case MarsMat.DarkSteel: return S(MarsTex.Kind.Plate, 74, 78, 82, 2.2f, 0.5f, 0.7f, 0.7f);
                case MarsMat.TarpWhite: return S(MarsTex.Kind.Cloth, 206, 188, 164, 1.2f, 0.2f);
                case MarsMat.Concrete: return S(MarsTex.Kind.Grain, 164, 142, 122, 2.6f, 0.22f);
                case MarsMat.PipeOrange: return S(MarsTex.Kind.Paint, 188, 104, 52, 1.6f, 0.5f, 0.3f);
                case MarsMat.SolarCell: return S(MarsTex.Kind.Solar, 58, 68, 92, 1.0f, 0.8f, 0.6f, 0.5f);
                case MarsMat.HydroPlant: return S(MarsTex.Kind.Cloth, 82, 126, 48, 0.4f, 0.34f);
                case MarsMat.LanderHull: return S(MarsTex.Kind.Plate, 198, 188, 176, 2.0f, 0.55f, 0.55f);
                case MarsMat.LanderGold: return S(MarsTex.Kind.Foil, 214, 160, 66, 1.1f, 0.78f, 0.95f, 1.6f);
                case MarsMat.SafetyYellow: return S(MarsTex.Kind.Paint, 206, 150, 40, 1.4f, 0.48f, 0.15f);
                case MarsMat.Rubber: return S(MarsTex.Kind.Grain, 52, 46, 42, 0.8f, 0.24f);
                case MarsMat.Char: return S(MarsTex.Kind.Rust, 56, 46, 40, 1.4f, 0.3f, 0.3f);
                case MarsMat.Sinter: return S(MarsTex.Kind.Grain, 142, 126, 116, 1.3f, 0.2f, 0f, 2.2f);
                case MarsMat.SinterDark: return S(MarsTex.Kind.Grain, 104, 88, 82, 1.1f, 0.3f, 0f, 2.2f);
                case MarsMat.GlassDirty: return new Spec { tint = new Color(0.62f, 0.52f, 0.42f, 0.30f), smooth = 0.82f };
                case MarsMat.GlassGrow: return new Spec { tint = new Color(0.70f, 0.66f, 0.54f, 0.16f), smooth = 0.9f };
                case MarsMat.LampWarm: return Glow(1f, 0.66f, 0.32f, 9000f);
                case MarsMat.LampGrow: return Glow(0.86f, 1f, 0.66f, 6000f);
                case MarsMat.LampRed: return Glow(1f, 0.10f, 0.04f, 9000f);
                case MarsMat.LampCool: return Glow(0.86f, 0.93f, 1f, 8000f);
                case MarsMat.Screen: return Glow(0.30f, 0.85f, 0.60f, 650f);
                default: return S(MarsTex.Kind.Grain, 150, 116, 96, 2f, 0.3f);
            }
        }

        public static IEnumerable<Material> AllMaterials => s_mats.Values;

        public static Material Get(MarsMat m) => Make(m);
        public static Material World(MarsMat m) => Make(m);

        public static void Forget()
        {
            if (Application.isPlaying)
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
            if (Application.isPlaying && s_plain != null) Object.Destroy(s_plain);     // made here; the others are the game's
            s_mats.Clear();
            MarsTex.Forget();
            MarsStones.Forget();
            s_plain = s_tri = s_glass = null;
        }

        private static void EnsureSources()
        {
            if (s_plain != null) return;
            var set = LR2DetailSet.Load();
            if (set != null && set.materials != null)
                foreach (var m in set.materials)
                {
                    if (m == null) continue;
                    if (m.name == "M_LR2_TR_WornConcrete") s_tri = m;
                    if (m.name == "M_LR2_Glass_Dirty") s_glass = m;
                }
            var lit = Shader.Find("HDRP/Lit");
            s_plain = new Material(lit != null ? lit : s_tri.shader) { name = "M_Mars_Plain", renderQueue = 2225 };
            if (Application.isPlaying) s_plain.hideFlags = HideFlags.DontSave;
            if (s_tri == null) s_tri = s_plain;
        }

        private static Material Make(MarsMat which)
        {
            if (s_mats.TryGetValue((int)which, out var had) && had != null) return had;
            EnsureSources();
            var sp = Of(which);
            bool glass = which == MarsMat.GlassDirty || which == MarsMat.GlassGrow;
            bool glow = sp.glow.maxColorComponent > 0f;
            var src = glow ? s_plain : glass && s_glass != null ? s_glass : s_tri;
            var fx = which == MarsMat.Dust ? FX.LR2FxLibrary.Instance : null;
            if (fx != null && fx.clothCanvas != null)
            {
                // the game's canvas: the one surface of every build whose picture cuts its own edge
                var d = new Material(fx.clothCanvas) { name = "M_Mars_Dust", enableInstancing = true };
                if (Application.isPlaying) d.hideFlags = HideFlags.DontSave;
                MarsTex.Get(MarsTex.Kind.Dust, out var grains, out _, out _);
                d.SetTexture("_BaseColorMap", grains);
                d.SetTextureScale("_BaseColorMap", Vector2.one);
                d.SetTextureOffset("_BaseColorMap", Vector2.zero);
                d.SetColor("_BaseColor", sp.tint);
                foreach (var other in new[] { "_NormalMap", "_MaskMap", "_DetailMap" }) if (d.HasProperty(other)) d.SetTexture(other, null);
                Set(d, "_Smoothness", sp.smooth);
                Set(d, "_Metallic", 0f);
                Set(d, "_AlphaCutoff", 0.45f);
                Set(d, "_AlphaCutoffPrepass", 0.45f);
                return s_mats[(int)which] = d;
            }
            if (which == MarsMat.Dust) return s_mats[(int)which] = Make(MarsMat.Regolith);
            var m = new Material(src) { name = "M_Mars_" + which, enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            m.SetColor("_BaseColor", sp.tint);
            if (glow)
            {
                Set(m, "_UseEmissiveIntensity", 0f);
                m.SetColor("_EmissiveColor", sp.glow);
                Set(m, "_Smoothness", sp.smooth);
            }
            else if (glass)
            {
                Set(m, "_Smoothness", sp.smooth);
                Set(m, "_SmoothnessRemapMax", sp.smooth);
            }
            else
            {
                MarsTex.Get(sp.kind, out var diff, out var nor, out var mask);
                m.SetTexture("_BaseColorMap", diff);
                m.SetTexture("_NormalMap", nor);
                m.SetTexture("_MaskMap", mask);
                m.SetTextureScale("_BaseColorMap", Vector2.one);
                m.SetTextureOffset("_BaseColorMap", Vector2.zero);
                Set(m, "_NormalScale", sp.normal);
                Set(m, "_Metallic", sp.metal);
                Set(m, "_Smoothness", 1f);
                Set(m, "_MetallicRemapMin", 0f);
                Set(m, "_MetallicRemapMax", Mathf.Max(0.02f, sp.metal));
                Set(m, "_SmoothnessRemapMin", 0f);
                Set(m, "_SmoothnessRemapMax", sp.smooth);
                Set(m, "_AORemapMin", 0f);
                Set(m, "_AORemapMax", 1f);
                Set(m, "_UVBase", 5f);
                Set(m, "_TexWorldScale", 1f / sp.metres);
                if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
                if ((which >= MarsMat.StoneTan && which <= MarsMat.StoneBasalt || which == MarsMat.Heap) && m.HasProperty("_DetailMap"))
                {
                    // grain that is still sharp with the nose against it
                    MarsTex.Get(MarsTex.Kind.Grit, out var grain, out _, out _);
                    m.SetTexture("_DetailMap", grain);
                    m.SetTextureScale("_DetailMap", Vector2.one * (sp.metres / 0.3f));
                    Set(m, "_LinkDetailsWithBase", 1f);
                    Set(m, "_DetailAlbedoScale", 0.55f);
                    Set(m, "_DetailNormalScale", 0.7f);
                    Set(m, "_DetailSmoothnessScale", 0.4f);
                    m.EnableKeyword("_DETAIL_MAP");
                }
                else m.DisableKeyword("_DETAIL_MAP");
            }
            return s_mats[(int)which] = m;
        }

        private static void Set(Material m, string prop, float v)
        {
            if (m != null && m.HasProperty(prop)) m.SetFloat(prop, v);
        }
    }
}
