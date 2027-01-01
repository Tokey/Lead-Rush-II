using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using LR2.World.Detail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Moon
{
    public enum MoonMat
    {
        Regolith,
        Basalt,
        SinteredPad,
        HullWhite,
        HullGrey,
        HullDark,
        FoilGold,
        SafetyAmber,
        SolarCell,
        GlassClean,
        GlassCracked,
        AirlockCyan,
        LampCool,
        LampWarm,
        LampRed,
        LampCyan,
        HydroPlant,
        EarthSurface,
        EarthHalo,
        Count
    }

    /// <summary>
    /// B434: clones existing HDRP/Lit templates from <see cref="LR2DetailSet"/> plus clean/cracked glass
    /// so shader keywords always exist in builds. Generates a procedural spiderweb crack map for damaged domes.
    /// </summary>
    public static class MoonMaterials
    {
        public static string Folder;

        private struct Spec
        {
            public string template;
            public string texBase;
            public float metres;
            public Color tint;
            public float smooth;
            public float metal;
            public Color glow;
        }

        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>(48);
        private static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>(32);
        private static Material s_plain, s_tri, s_uv, s_glassClean, s_glassCrack;
        private static Texture2D s_crackTex;

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Spec Of(MoonMat m)
        {
            switch (m)
            {
                case MoonMat.Regolith:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "gravel", metres = 3.0f, tint = C(124, 126, 130), smooth = 0.14f };
                case MoonMat.Basalt:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "rubble", metres = 2.8f, tint = C(78, 80, 86), smooth = 0.18f };
                case MoonMat.SinteredPad:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "concrete", metres = 2.6f, tint = C(148, 150, 154), smooth = 0.34f };
                case MoonMat.HullWhite:
                    return new Spec { template = "M_LR2_RS_SteelGrey", texBase = "tin", metres = 1.6f, tint = C(214, 218, 222), smooth = 0.56f, metal = 0.45f };
                case MoonMat.HullGrey:
                    return new Spec { template = "M_LR2_RS_SteelGrey", texBase = "steel", metres = 2.0f, tint = C(132, 138, 146), smooth = 0.60f, metal = 0.65f };
                case MoonMat.HullDark:
                    return new Spec { template = "M_LR2_DarkMetal", texBase = "steel", metres = 1.8f, tint = C(46, 50, 56), smooth = 0.55f, metal = 0.80f };
                case MoonMat.FoilGold:
                    return new Spec { template = "M_LR2_DarkMetal", texBase = "tin", metres = 0.9f, tint = C(214, 162, 54), smooth = 0.84f, metal = 0.94f };
                case MoonMat.SafetyAmber:
                    return new Spec { template = "M_LR2_TR_RustPaint", texBase = "paint", metres = 1.2f, tint = C(222, 156, 36), smooth = 0.48f, metal = 0.28f };
                case MoonMat.SolarCell:
                    return new Spec { template = "M_LR2_DarkMetal", texBase = "tile", metres = 1.2f, tint = C(22, 38, 72), smooth = 0.88f, metal = 0.78f };
                case MoonMat.GlassClean:
                    return new Spec { template = "glass_clean", tint = new Color(0.76f, 0.88f, 0.96f, 0.20f), smooth = 0.92f };
                case MoonMat.GlassCracked:
                    return new Spec { template = "glass_cracked", tint = new Color(0.84f, 0.92f, 0.98f, 0.58f), smooth = 0.62f };
                case MoonMat.AirlockCyan:
                    return new Spec { template = "plain", tint = C(96, 224, 240), smooth = 0.4f, glow = new Color(0.28f, 0.86f, 1f) * 6000f };
                case MoonMat.LampCool:
                    return new Spec { template = "plain", tint = C(236, 244, 255), smooth = 0.4f, glow = new Color(0.90f, 0.95f, 1f) * 11000f };
                case MoonMat.LampWarm:
                    return new Spec { template = "plain", tint = C(255, 222, 178), smooth = 0.4f, glow = new Color(1f, 0.78f, 0.52f) * 8500f };
                case MoonMat.LampRed:
                    return new Spec { template = "plain", tint = C(255, 64, 48), smooth = 0.4f, glow = new Color(1f, 0.10f, 0.05f) * 9500f };
                case MoonMat.LampCyan:
                    return new Spec { template = "plain", tint = C(140, 232, 255), smooth = 0.4f, glow = new Color(0.38f, 0.84f, 1f) * 7500f };
                case MoonMat.HydroPlant:
                    return new Spec { template = "M_LR2_RS_PalletWood", texBase = "linen", metres = 0.8f, tint = C(74, 134, 72), smooth = 0.25f };
                case MoonMat.EarthSurface:
                    return new Spec { template = "plain", tint = Color.white, smooth = 0.35f, glow = Color.white * 0.42f };
                case MoonMat.EarthHalo:
                    return new Spec { template = "glass_clean", tint = new Color(0.32f, 0.66f, 1f, 0.28f), smooth = 0.8f, glow = new Color(0.22f, 0.58f, 1f) * 2.5f };
                default:
                    return new Spec { template = "plain", tint = C(120, 122, 128), smooth = 0.2f };
            }
        }

        public static IEnumerable<Material> AllMaterials => s_mats.Values;
        public static IEnumerable<Texture2D> AllTextures => s_tex.Values;

        public static Material Get(MoonMat m) => GetOrMake(m, false);
        public static Material World(MoonMat m) => GetOrMake(m, true);

        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
                foreach (var t in s_tex.Values) if (t != null) Object.Destroy(t);
                if (s_crackTex != null) Object.Destroy(s_crackTex);
            }
            s_mats.Clear();
            s_tex.Clear();
            s_crackTex = null;
            s_plain = s_tri = s_uv = s_glassClean = s_glassCrack = null;
        }

        private static void EnsureSources()
        {
            if (s_plain != null) return;
            var set = LR2DetailSet.Load();
            Material Find(string name)
            {
                if (set != null && set.materials != null)
                    foreach (var m in set.materials) if (m != null && m.name == name) return m;
                return null;
            }
            s_tri = Find("M_LR2_TR_WornConcrete");
            s_uv = Find("M_LR2_RS_PalletWood") ?? s_tri;
            s_glassClean = Find("M_LR2_Glass_Dirty");
            s_glassCrack = s_glassClean;
            var lit = Shader.Find("HDRP/Lit");
            s_plain = new Material(lit != null ? lit : (s_tri != null ? s_tri.shader : null)) { name = "M_Moon_Plain", renderQueue = 2225 };
            if (Application.isPlaying) s_plain.hideFlags = HideFlags.DontSave;
        }

        private static Material GetOrMake(MoonMat m, bool world)
        {
            string key = m.ToString() + (world ? "_W" : "_U");
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            EnsureSources();
            var sp = Of(m);

            Material src = s_plain;
            if (sp.template == "glass_clean" && s_glassClean != null) src = s_glassClean;
            else if (sp.template == "glass_cracked" && s_glassCrack != null) src = s_glassCrack;
            else if (sp.template != "plain")
            {
                var set = LR2DetailSet.Load();
                if (set != null && set.materials != null)
                    foreach (var sm in set.materials)
                        if (sm != null && sm.name == sp.template) { src = sm; break; }
                if (src == s_plain) src = world ? (s_tri ?? s_plain) : (s_uv ?? s_plain);
            }

            var mat = new Material(src) { name = "M_Moon_" + key, enableInstancing = true };
            if (Application.isPlaying) mat.hideFlags = HideFlags.DontSave;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sp.tint);
            Set(mat, "_Smoothness", sp.smooth);
            Set(mat, "_SmoothnessRemapMin", 0f);
            Set(mat, "_SmoothnessRemapMax", sp.smooth);
            Set(mat, "_Metallic", sp.metal);
            if (sp.metal > 0.01f) { Set(mat, "_MetallicRemapMin", 0f); Set(mat, "_MetallicRemapMax", sp.metal); }

            if (sp.glow.maxColorComponent > 0f)
            {
                Set(mat, "_UseEmissiveIntensity", 0f);
                if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", sp.glow);
            }

            if (m == MoonMat.GlassCracked)
            {
                var tex = EnsureCrackTexture();
                if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", tex);
            }
            else if (!string.IsNullOrEmpty(sp.texBase))
            {
                var diff = LoadTex(sp.texBase + "_diff.jpg", false);
                var nor = diff != null ? LoadTex(sp.texBase + "_nor.jpg", true) : null;
                var det = diff != null ? LoadTex("stain_det.png", true) : null;
                if (diff != null)
                {
                    mat.SetTexture("_BaseColorMap", diff);
                    Vector2 sc = world ? Vector2.one : Vector2.one * (1f / Mathf.Max(0.2f, sp.metres));
                    mat.SetTextureScale("_BaseColorMap", sc);
                    Set(mat, "_TexWorldScale", 1f / Mathf.Max(0.2f, sp.metres));
                }
                if (nor != null && mat.HasProperty("_NormalMap"))
                {
                    mat.SetTexture("_NormalMap", nor);
                    mat.SetTextureScale("_NormalMap", world ? Vector2.one : Vector2.one * (1f / Mathf.Max(0.2f, sp.metres)));
                }
                if (det != null && mat.HasProperty("_DetailMap"))
                {
                    mat.SetTexture("_DetailMap", det);
                    mat.SetTextureScale("_DetailMap", Vector2.one * (world ? sp.metres / 9.1f : 1f / 9.1f));
                    Set(mat, "_DetailAlbedoScale", 0.7f);
                }
            }

            s_mats[key] = mat;
            return mat;
        }

        private static Texture2D EnsureCrackTexture()
        {
            if (s_crackTex != null) return s_crackTex;
            const int n = 256;
            s_crackTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "MoonDomeCracks", hideFlags = HideFlags.DontSave };
            var px = new Color32[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(205, 224, 240, 68);
            var rng = new System.Random(434);
            for (int ray = 0; ray < 14; ray++)
            {
                float ang = (ray / 14f) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.25f;
                float r = 0f;
                while (r < 120f)
                {
                    int x = Mathf.Clamp(Mathf.RoundToInt(128f + Mathf.Cos(ang) * r), 0, n - 1);
                    int y = Mathf.Clamp(Mathf.RoundToInt(128f + Mathf.Sin(ang) * r), 0, n - 1);
                    px[y * n + x] = new Color32(255, 255, 255, 240);
                    if (x + 1 < n) px[y * n + x + 1] = new Color32(235, 245, 255, 190);
                    r += 1f;
                    ang += (float)(rng.NextDouble() - 0.5) * 0.08f;
                }
            }
            s_crackTex.SetPixels32(px);
            s_crackTex.Apply(true, true);
            return s_crackTex;
        }

        private static string ResolveTexDir()
        {
            if (!string.IsNullOrEmpty(Folder) && Directory.Exists(Folder)) return Folder;
            string flag = LR2RunFlags.Text("-lr2MoonTex", "");
            if (flag.Length > 0 && Directory.Exists(flag)) return flag;
            string cityFlag = LR2RunFlags.Text("-lr2CityTex", "");
            if (cityFlag.Length > 0 && Directory.Exists(cityFlag)) return cityFlag;
            string projectTex = Path.Combine(Application.dataPath, "LR2/Textures/City");
            return Directory.Exists(projectTex) ? projectTex : "";
        }

        private static Texture2D LoadTex(string file, bool linear)
        {
            if (s_tex.TryGetValue(file, out var had)) return had;
            s_tex[file] = null;
            string dir = ResolveTexDir();
            if (dir.Length == 0) return null;
            string path = Path.Combine(dir, file);
            if (!File.Exists(path)) return null;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
                if (!tex.LoadImage(File.ReadAllBytes(path), false)) { Object.DestroyImmediate(tex); return null; }
                tex.name = "moon_" + Path.GetFileNameWithoutExtension(file);
                tex.wrapMode = TextureWrapMode.Repeat;
                tex.anisoLevel = 8;
                tex.Compress(true);
                tex.Apply(false, Folder == null && Application.isPlaying);
                if (Application.isPlaying) tex.hideFlags = HideFlags.DontSave;
                return s_tex[file] = tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LR2] MOON texture load skipped (" + file + "): " + e.Message);
                return null;
            }
        }

        private static void Set(Material m, string prop, float v)
        {
            if (m != null && m.HasProperty(prop)) m.SetFloat(prop, v);
        }
    }
}
