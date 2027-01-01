using System.Collections.Generic;
using LR2.World.Detail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Moon
{
    public enum MoonMat
    {
        Regolith, Rock, Bag, Pad, HullWhite, HullGrey, HullDark, Floor, Rubber, FoilGold, SafetyAmber, RedPaint, Suit,
        Hazard, Solar, Sign, Screen, GlassClean, GlassCracked, AirlockCyan, LampCool, LampWarm, LampRed, LampCyan, LampGrow,
        Soil, LeafA, LeafB, EarthSurface, Grit, Gravel, Stem, Count
    }

    /// <summary>
    /// Copies of the game's HDRP/Lit templates (so the shader variants exist in a build) with the painted surfaces of
    /// <see cref="MoonTextures"/>. Templates map by world position; picture materials (signs, screens) map by the mesh UV.
    /// </summary>
    public static class MoonMaterials
    {
        private struct Spec
        {
            public string template, tex;
            public float metres, smooth, metal;
            public Color tint, glow;
        }

        private static readonly Dictionary<MoonMat, Material> s_mats = new Dictionary<MoonMat, Material>(32);
        private static Material s_plain, s_glass;
        private static Texture2D s_crackTex;
        private const string Tri = "M_LR2_TR_WornConcrete";

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
        private static Spec S(string template, string tex, float metres, Color tint, float smooth, float metal = 0f, Color glow = default) =>
            new Spec { template = template, tex = tex, metres = metres, tint = tint, smooth = smooth, metal = metal, glow = glow };

        private static Spec Of(MoonMat m)
        {
            switch (m)
            {
                case MoonMat.Regolith: return S(Tri, "regolith", 7f, C(178, 176, 172), 0f);
                case MoonMat.Grit:
                case MoonMat.Rock: return S(Tri, "rock", 2.0f, C(150, 147, 142), 0.07f);
                case MoonMat.Bag: return S(Tri, "cloth", 0.9f, C(150, 145, 134), 0.03f);
                case MoonMat.Pad: return S(Tri, "regolith", 4f, C(150, 148, 146), 0.20f);
                case MoonMat.HullWhite: return S(Tri, "hull", 2.4f, C(198, 196, 190), 0.40f, 0.15f);
                case MoonMat.HullGrey: return S(Tri, "hull", 2.4f, C(140, 142, 146), 0.46f, 0.45f);
                case MoonMat.HullDark: return S(Tri, "hull", 1.2f, C(66, 68, 72), 0.45f, 0.55f);
                case MoonMat.Floor: return S(Tri, "tread", 1f, C(150, 150, 152), 0.40f, 0.55f);
                case MoonMat.Rubber: return S("plain", null, 1f, C(24, 24, 26), 0.28f);
                case MoonMat.FoilGold: return S(Tri, "foil", 1.3f, C(188, 146, 72), 0.56f, 0.85f);
                case MoonMat.SafetyAmber: return S(Tri, "hull", 1.6f, C(226, 148, 30), 0.40f, 0.10f);
                case MoonMat.RedPaint: return S(Tri, "hull", 1.6f, C(170, 42, 30), 0.44f, 0.10f);
                case MoonMat.Suit: return S(Tri, "cloth", 0.5f, C(222, 220, 214), 0.20f);
                case MoonMat.Hazard: return S("plain", "hazard", 1f, Color.white, 0.35f);
                case MoonMat.Solar: return S("plain", "solar", 1f, Color.white, 0.82f, 0.35f);
                case MoonMat.Sign: return S("plain", "signs", 1f, Color.white, 0.30f);
                case MoonMat.Screen: return S("plain", "screens", 1f, C(30, 30, 30), 0.55f, 0f, Color.white * 230f);
                case MoonMat.GlassClean: return S("glass", null, 1f, new Color(0.62f, 0.64f, 0.67f, 0.028f), 0.82f);
                case MoonMat.GlassCracked: return S("glass", null, 1f, new Color(0.9f, 0.94f, 0.96f, 0.85f), 0.6f);
                case MoonMat.AirlockCyan: return S("plain", null, 1f, C(96, 224, 240), 0.4f, 0f, new Color(0.28f, 0.86f, 1f) * 2500f);
                case MoonMat.LampCool: return S("plain", null, 1f, C(236, 240, 244), 0.4f, 0f, new Color(1f, 0.97f, 0.93f) * 5000f);
                case MoonMat.LampWarm: return S("plain", null, 1f, C(255, 222, 178), 0.4f, 0f, new Color(1f, 0.72f, 0.42f) * 4000f);
                case MoonMat.LampRed: return S("plain", null, 1f, C(255, 64, 48), 0.4f, 0f, new Color(1f, 0.08f, 0.04f) * 3500f);
                case MoonMat.LampCyan: return S("plain", null, 1f, C(140, 232, 255), 0.4f, 0f, new Color(0.38f, 0.84f, 1f) * 3000f);
                case MoonMat.LampGrow: return S("plain", null, 1f, C(255, 150, 220), 0.4f, 0f, new Color(1f, 0.42f, 0.75f) * 900f);
                case MoonMat.Soil: return S(Tri, "soil", 0.8f, C(230, 220, 210), 0.06f);
                case MoonMat.Gravel: return S(Tri, "rock", 0.35f, C(196, 186, 170), 0.04f);
                case MoonMat.LeafA: return S("leaf", "leaf", 1f, Color.white, 0.36f);
                case MoonMat.LeafB: return S("leaf", "leaf", 1f, new Color(0.74f, 0.70f, 0.36f), 0.18f);      // the under side: light that came through
                case MoonMat.Stem: return S("plain", null, 1f, C(104, 138, 62), 0.3f);
                case MoonMat.EarthSurface: return S("plain", null, 1f, Color.white, 0.16f);
                default: return S("plain", null, 1f, C(128, 128, 128), 0.2f);
            }
        }

        public static bool Small(MoonMat m) => m == MoonMat.Grit || m == MoonMat.LeafA || m == MoonMat.LeafB || m == MoonMat.Stem || m == MoonMat.GlassClean || m == MoonMat.GlassCracked;

        public static bool NoShadow(MoonMat m) => m == MoonMat.GlassClean || m == MoonMat.GlassCracked || m == MoonMat.Sign
            || m == MoonMat.Screen || (m >= MoonMat.AirlockCyan && m <= MoonMat.LampGrow);

        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
                if (s_crackTex != null) Object.Destroy(s_crackTex);
                if (s_plain != null) Object.Destroy(s_plain);     // made here; the others are the game's
            }
            s_mats.Clear();
            MoonTextures.Forget();
            s_crackTex = null;
            s_plain = s_glass = null;
        }

        private static Material Template(string name)
        {
            var set = LR2DetailSet.Load();
            if (set != null && set.materials != null)
                foreach (var m in set.materials) if (m != null && m.name == name) return m;
            return null;
        }

        /// <summary>The game's canvas is the one surface of every build with a cut-out edge that stands by itself.</summary>
        private static Material LeafSource()
        {
            var fx = FX.LR2FxLibrary.Instance;
            return fx != null && fx.clothCanvas != null ? fx.clothCanvas : s_plain;
        }

        private static void EnsureSources()
        {
            if (s_plain != null) return;
            s_glass = Template("M_LR2_Glass_Dirty");
            var lit = Shader.Find("HDRP/Lit");
            s_plain = new Material(lit != null ? lit : Template(Tri).shader) { name = "M_Moon_Plain", renderQueue = 2225 };
            if (Application.isPlaying) s_plain.hideFlags = HideFlags.DontSave;
        }

        /// <summary>Between <see cref="Later"/> and <see cref="Dress"/> materials are made without their painted pictures.</summary>
        private static List<(Material mat, MoonMat m)> s_wait;

        public static void Later() { MoonTextures.Begin(); s_wait = new List<(Material, MoonMat)>(32); }

        public static void Dress()
        {
            var wait = s_wait;
            s_wait = null;
            if (wait == null) return;
            MoonTextures.PaintAll();
            foreach (var (mat, m) in wait) Pictures(mat, m, Of(m));
        }

        public static Material World(MoonMat m) => Get(m);

        public static Material Get(MoonMat m)
        {
            if (s_mats.TryGetValue(m, out var had) && had != null) return had;
            EnsureSources();
            var sp = Of(m);
            Material src = sp.template == "plain" ? s_plain : sp.template == "leaf" ? LeafSource() : sp.template == "glass" ? (s_glass != null ? s_glass : s_plain) : (Template(sp.template) ?? s_plain);
            // the only material of the game whose build carries a glowing picture is a soldier's face mask: screens are copies of it
            if (m == MoonMat.Screen) src = Resources.Load<Material>("LR2/Soldiers/M_FaceMask_Allied_Plain") ?? src;
            var mat = new Material(src) { name = "M_Moon_" + m, enableInstancing = true };
            if (Application.isPlaying) mat.hideFlags = HideFlags.DontSave;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sp.tint);
            Set(mat, "_Smoothness", sp.smooth);
            Set(mat, "_SmoothnessRemapMin", 0f);
            Set(mat, "_SmoothnessRemapMax", sp.smooth);
            Set(mat, "_Metallic", sp.metal);
            Set(mat, "_MetallicRemapMin", 0f);
            Set(mat, "_MetallicRemapMax", sp.metal);
            if (mat.HasProperty("_EmissiveColor"))
            {
                Set(mat, "_UseEmissiveIntensity", 0f);
                mat.SetColor("_EmissiveColor", sp.glow);
            }

            if (s_wait != null) s_wait.Add((mat, m));
            else Pictures(mat, m, sp);
            s_mats[m] = mat;
            return mat;
        }

        private static void Pictures(Material mat, MoonMat m, Spec sp)
        {
            if (sp.template == "glass")
            {
                Set(mat, "_RefractionModel", 0f);
                foreach (var k in new[] { "_REFRACTION_PLANE", "_REFRACTION_SPHERE", "_REFRACTION_THIN" }) mat.DisableKeyword(k);
                if (mat.HasProperty("_TransmittanceColor")) mat.SetColor("_TransmittanceColor", Color.white);
                if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", m == MoonMat.GlassCracked ? CrackTexture() : null);
            }
            else if (sp.template == "leaf")
            {
                mat.SetTexture("_BaseColorMap", MoonTextures.Get(sp.tex));
                mat.SetTextureScale("_BaseColorMap", Vector2.one);
                mat.SetTextureOffset("_BaseColorMap", Vector2.zero);
                foreach (var other in new[] { "_NormalMap", "_MaskMap", "_DetailMap" }) if (mat.HasProperty(other)) mat.SetTexture(other, null);
                // both sides have a sheet of their own, so each shows only its face
                Set(mat, "_CullMode", 2f);
                Set(mat, "_CullModeForward", 2f);
                Set(mat, "_AlphaCutoff", 0.42f);
                Set(mat, "_AlphaCutoffPrepass", 0.42f);
            }
            else if (sp.template == "plain")
            {
                if (sp.tex != null) mat.SetTexture("_BaseColorMap", MoonTextures.Get(sp.tex));
                // a screen lights up in its own picture, not as a flat sheet of one colour
                if (m == MoonMat.Screen && mat.HasProperty("_EmissiveColorMap"))
                {
                    mat.SetTexture("_EmissiveColorMap", MoonTextures.Get(sp.tex));
                    mat.SetTextureScale("_BaseColorMap", Vector2.one);
                    mat.SetTextureOffset("_BaseColorMap", Vector2.zero);
                    mat.SetTextureScale("_EmissiveColorMap", Vector2.one);
                    foreach (var other in new[] { "_NormalMap", "_MaskMap", "_DetailMap" }) if (mat.HasProperty(other)) mat.SetTexture(other, null);
                }
            }
            else
            {
                mat.SetTexture("_BaseColorMap", MoonTextures.Get(sp.tex));
                mat.SetTextureScale("_BaseColorMap", Vector2.one);
                Set(mat, "_TexWorldScale", 1f / sp.metres);
                if (mat.HasProperty("_NormalMap"))
                {
                    var nor = MoonTextures.Get(sp.tex + "_n");
                    if (nor != null) { mat.SetTexture("_NormalMap", nor); mat.SetTextureScale("_NormalMap", Vector2.one); mat.EnableKeyword("_NORMALMAP"); }
                    Set(mat, "_NormalScale", 1f);
                }
                if (mat.HasProperty("_DetailMap")) { mat.SetTexture("_DetailMap", null); Set(mat, "_DetailAlbedoScale", 0f); Set(mat, "_DetailNormalScale", 0f); Set(mat, "_DetailSmoothnessScale", 0f); }
                if (mat.HasProperty("_MaskMap")) mat.SetTexture("_MaskMap", null);
            }
        }

        private static Texture2D CrackTexture()
        {
            if (s_crackTex != null) return s_crackTex;
            const int n = 512;
            s_crackTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "MoonDomeCracks", hideFlags = HideFlags.DontSave };
            var px = new Color32[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(205, 224, 240, 16);
            var rng = new System.Random(434);
            void Dot(float x, float y, byte a)
            {
                int ix = ((int)x % n + n) % n, iy = ((int)y % n + n) % n;
                px[iy * n + ix] = new Color32(245, 250, 255, a);
            }
            for (int c = 0; c < 3; c++)
            {
                float cx = rng.Next(n), cy = rng.Next(n);
                for (int ray = 0; ray < 16; ray++)
                {
                    float ang = ray / 16f * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.3f, len = 60f + rng.Next(190);
                    for (float r = 0f; r < len; r++)
                    {
                        Dot(cx + Mathf.Cos(ang) * r, cy + Mathf.Sin(ang) * r, 230);
                        ang += (float)(rng.NextDouble() - 0.5) * 0.09f;
                    }
                }
                for (int ring = 1; ring < 5; ring++)
                    for (float a = 0f; a < 6.28f; a += 0.01f)
                        if (Mathf.Sin(a * 7f + ring) > -0.4f) Dot(cx + Mathf.Cos(a) * ring * 17f, cy + Mathf.Sin(a) * ring * 17f, 170);
            }
            s_crackTex.SetPixels32(px);
            s_crackTex.Apply(true, true);
            return s_crackTex;
        }

        private static void Set(Material m, string prop, float v)
        {
            if (m != null && m.HasProperty(prop)) m.SetFloat(prop, v);
        }
    }
}
