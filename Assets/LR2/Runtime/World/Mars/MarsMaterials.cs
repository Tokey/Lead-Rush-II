using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using LR2.World.Detail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Mars
{
    /// <summary>Surface palette for Redrock Pit. Kept small (&lt;= 20) to keep draw calls and ray-tracing records low.</summary>
    public enum MarsMat
    {
        Regolith,
        RockStrat,
        RockDark,
        RustMetal,
        PaintRust,
        DarkSteel,
        TarpWhite,
        Concrete,
        PipeOrange,
        SolarCell,
        GlassDirty,
        GlassGrow,
        HydroPlant,
        LanderHull,
        LanderGold,
        SafetyYellow,
        LampWarm,
        LampGrow,
        LampRed,
        LampCool,
        Count
    }

    /// <summary>
    /// B433: clones existing HDRP/Lit templates from <see cref="LR2DetailSet"/> so shader keywords are guaranteed
    /// to exist in the build (no pink materials). Optionally loads CC0 PBR maps from Assets/LR2/Textures/City
    /// (or <c>-lr2MarsTex</c>) when available, with world-space triplanar mapping and dirt/stain detail maps.
    /// </summary>
    public static class MarsMaterials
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
            public bool doubleSided;
        }

        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>(48);
        private static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>(32);
        private static Material s_plain, s_tri, s_uv, s_tarp, s_glass;

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Spec Of(MarsMat m)
        {
            switch (m)
            {
                case MarsMat.Regolith:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "gravel", metres = 3.2f, tint = C(224, 172, 136), smooth = 0.24f };
                case MarsMat.RockStrat:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "rubble", metres = 4.0f, tint = C(200, 148, 114), smooth = 0.22f };
                case MarsMat.RockDark:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "rubble", metres = 3.6f, tint = C(134, 100, 84), smooth = 0.28f };
                case MarsMat.RustMetal:
                    return new Spec { template = "M_LR2_TR_RustPaint", texBase = "rust", metres = 2.0f, tint = C(164, 94, 62), smooth = 0.42f, metal = 0.55f };
                case MarsMat.PaintRust:
                    return new Spec { template = "M_LR2_TR_RustPaint", texBase = "paint", metres = 1.8f, tint = C(186, 128, 84), smooth = 0.46f, metal = 0.35f };
                case MarsMat.DarkSteel:
                    return new Spec { template = "M_LR2_DarkMetal", texBase = "steel", metres = 1.8f, tint = C(68, 66, 68), smooth = 0.58f, metal = 0.80f };
                case MarsMat.TarpWhite:
                    return new Spec { template = "tarp", texBase = "linen", metres = 1.4f, tint = C(222, 206, 186), smooth = 0.22f, doubleSided = true };
                case MarsMat.Concrete:
                    return new Spec { template = "M_LR2_TR_WornConcrete", texBase = "concrete", metres = 2.6f, tint = C(156, 132, 114), smooth = 0.34f };
                case MarsMat.PipeOrange:
                    return new Spec { template = "M_LR2_TR_RustPaint", texBase = "paint", metres = 1.6f, tint = C(196, 102, 48), smooth = 0.50f, metal = 0.45f };
                case MarsMat.SolarCell:
                    return new Spec { template = "M_LR2_DarkMetal", texBase = "tile", metres = 1.2f, tint = C(28, 44, 72), smooth = 0.84f, metal = 0.72f };
                case MarsMat.GlassDirty:
                    return new Spec { template = "glass", tint = new Color(0.76f, 0.68f, 0.58f, 0.28f), smooth = 0.78f, doubleSided = true };
                case MarsMat.GlassGrow:
                    return new Spec { template = "glass", tint = new Color(0.84f, 0.90f, 0.82f, 0.22f), smooth = 0.82f, doubleSided = true };
                case MarsMat.HydroPlant:
                    return new Spec { template = "M_LR2_RS_PalletWood", texBase = "linen", metres = 0.8f, tint = C(68, 118, 56), smooth = 0.28f };
                case MarsMat.LanderHull:
                    return new Spec { template = "M_LR2_RS_SteelGrey", texBase = "tin", metres = 1.6f, tint = C(188, 178, 166), smooth = 0.56f, metal = 0.62f };
                case MarsMat.LanderGold:
                    return new Spec { template = "M_LR2_DarkMetal", texBase = "tin", metres = 0.9f, tint = C(208, 152, 54), smooth = 0.82f, metal = 0.92f };
                case MarsMat.SafetyYellow:
                    return new Spec { template = "M_LR2_TR_RustPaint", texBase = "paint", metres = 1.2f, tint = C(214, 158, 38), smooth = 0.52f, metal = 0.30f };
                case MarsMat.LampWarm:
                    return new Spec { template = "plain", tint = C(255, 210, 150), smooth = 0.4f, glow = new Color(1f, 0.68f, 0.34f) * 9000f };
                case MarsMat.LampGrow:
                    return new Spec { template = "plain", tint = C(220, 255, 210), smooth = 0.4f, glow = new Color(0.76f, 1f, 0.72f) * 6500f };
                case MarsMat.LampRed:
                    return new Spec { template = "plain", tint = C(255, 72, 48), smooth = 0.4f, glow = new Color(1f, 0.14f, 0.06f) * 7500f };
                case MarsMat.LampCool:
                    return new Spec { template = "plain", tint = C(228, 240, 255), smooth = 0.4f, glow = new Color(0.84f, 0.92f, 1f) * 8500f };
                default:
                    return new Spec { template = "plain", tint = C(150, 116, 96), smooth = 0.3f };
            }
        }

        public static IEnumerable<Material> AllMaterials => s_mats.Values;
        public static IEnumerable<Texture2D> AllTextures => s_tex.Values;

        public static Material Get(MarsMat m) => GetOrMake(m, false);
        public static Material World(MarsMat m) => GetOrMake(m, true);

        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
                foreach (var t in s_tex.Values) if (t != null) Object.Destroy(t);
            }
            s_mats.Clear();
            s_tex.Clear();
            s_plain = s_tri = s_uv = s_tarp = s_glass = null;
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
            s_glass = Find("M_LR2_Glass_Dirty");
            s_tarp = Resources.Load<Material>("LR2/FX/M_Cloth_Tarp") ?? Resources.Load<Material>("LR2/FX/M_Cloth_Canvas");
            var lit = Shader.Find("HDRP/Lit");
            s_plain = new Material(lit != null ? lit : (s_tri != null ? s_tri.shader : null)) { name = "M_Mars_Plain", renderQueue = 2225 };
            if (Application.isPlaying) s_plain.hideFlags = HideFlags.DontSave;
        }

        private static Material GetOrMake(MarsMat m, bool world)
        {
            string key = m.ToString() + (world ? "_W" : "_U");
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            EnsureSources();

            var sp = Of(m);
            Material src = s_plain;
            if (sp.template == "glass" && s_glass != null) src = s_glass;
            else if (sp.template == "tarp" && s_tarp != null) src = s_tarp;
            else if (sp.template != "plain")
            {
                var set = LR2DetailSet.Load();
                if (set != null && set.materials != null)
                    foreach (var sm in set.materials)
                        if (sm != null && sm.name == sp.template) { src = sm; break; }
                if (src == s_plain) src = world ? (s_tri ?? s_plain) : (s_uv ?? s_plain);
            }

            var mat = new Material(src) { name = "M_Mars_" + key, enableInstancing = true };
            if (Application.isPlaying) mat.hideFlags = HideFlags.DontSave;

            if (sp.glow.maxColorComponent > 0f)
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sp.tint);
                Set(mat, "_UseEmissiveIntensity", 0f);
                if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", sp.glow);
                Set(mat, "_Smoothness", sp.smooth);
                s_mats[key] = mat;
                return mat;
            }

            if (sp.template == "glass")
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sp.tint);
                Set(mat, "_Smoothness", sp.smooth);
                Set(mat, "_SmoothnessRemapMax", sp.smooth);
                s_mats[key] = mat;
                return mat;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sp.tint);
            Set(mat, "_Smoothness", sp.smooth);
            Set(mat, "_SmoothnessRemapMin", 0f);
            Set(mat, "_SmoothnessRemapMax", sp.smooth);
            Set(mat, "_Metallic", sp.metal);
            if (sp.metal > 0.01f) { Set(mat, "_MetallicRemapMin", 0f); Set(mat, "_MetallicRemapMax", sp.metal); }
            if (sp.doubleSided) mat.doubleSidedGI = true;

            // Optional photo-scanned CC0 textures (auto-discovered in Assets/LR2/Textures/City or -lr2MarsTex)
            if (!string.IsNullOrEmpty(sp.texBase))
            {
                var diff = LoadTex(sp.texBase + "_diff.jpg", false);
                var nor = diff != null ? LoadTex(sp.texBase + "_nor.jpg", true) : null;
                var det = diff != null ? LoadTex("stain_det.png", true) : null;
                if (diff != null)
                {
                    mat.SetTexture("_BaseColorMap", diff);
                    Vector2 scale = world ? Vector2.one : Vector2.one * (1f / Mathf.Max(0.2f, sp.metres));
                    mat.SetTextureScale("_BaseColorMap", scale);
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
                    Set(mat, "_DetailAlbedoScale", 0.9f);
                }
            }

            s_mats[key] = mat;
            return mat;
        }

        private static string ResolveTexDir()
        {
            if (!string.IsNullOrEmpty(Folder) && Directory.Exists(Folder)) return Folder;
            string flag = LR2RunFlags.Text("-lr2MarsTex", "");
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
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
                if (!tex.LoadImage(bytes, false)) { Object.DestroyImmediate(tex); return null; }
                tex.name = "mars_" + Path.GetFileNameWithoutExtension(file);
                tex.wrapMode = TextureWrapMode.Repeat;
                tex.anisoLevel = 8;
                tex.Compress(true);
                tex.Apply(false, Folder == null && Application.isPlaying);
                if (Application.isPlaying) tex.hideFlags = HideFlags.DontSave;
                return s_tex[file] = tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LR2] MARS texture load skipped (" + file + "): " + e.Message);
                return null;
            }
        }

        private static void Set(Material m, string prop, float v)
        {
            if (m != null && m.HasProperty(prop)) m.SetFloat(prop, v);
        }
    }
}
