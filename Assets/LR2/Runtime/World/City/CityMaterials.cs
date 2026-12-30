using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// Placeholder of lane A0; lane B replaces the inside. Flat colours, and a photographed surface where the folder of <c>-lr2CityTex</c>
    /// has one (<c>&lt;name&gt;_diff.jpg</c>, <c>_nor.jpg</c> OpenGL, <c>_arm.jpg</c>: occlusion, roughness, metal, as Poly Haven gives them).
    /// The materials are copies of a material the build already has, with keywords it already has: a set of keywords that no
    /// material of the build uses has no shader and draws pink.
    /// </summary>
    public static class CityMaterials
    {
        private struct Look
        {
            public Color colour, glow; public float smooth, metal, metres; public string file;
            public Look(Color c, float smooth, float metal, string file = null, float metres = 2f, Color glow = default)
            { colour = c; this.smooth = smooth; this.metal = metal; this.file = file; this.metres = metres; this.glow = glow; }
        }
        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Look Of(CityMat m)
        {
            switch (m)
            {
                case CityMat.Brick: return new Look(C(128, 72, 54), 0.15f, 0f, "brick", 2f);
                case CityMat.BrickDark: return new Look(C(74, 50, 42), 0.15f, 0f, "brick", 2f);
                case CityMat.Limestone: return new Look(C(170, 160, 142), 0.2f, 0f, "concrete", 3f);
                case CityMat.Brownstone: return new Look(C(96, 66, 50), 0.15f, 0f, "concrete", 3f);
                case CityMat.Concrete: return new Look(C(128, 124, 116), 0.2f, 0f, "concrete", 3f);
                case CityMat.Asphalt: return new Look(C(52, 51, 50), 0.35f, 0f, "asphalt", 3f);
                case CityMat.Sidewalk: return new Look(C(128, 124, 118), 0.25f, 0f, "sidewalk", 3f);
                case CityMat.Glass: return new Look(C(20, 24, 27), 0.92f, 0f);
                case CityMat.GlassLit: return new Look(C(60, 48, 30), 0.8f, 0f, null, 1f, new Color(1f, 0.62f, 0.28f) * 900f);
                case CityMat.WindowFar: return new Look(C(48, 46, 44), 0.5f, 0f);
                case CityMat.MetalDark: return new Look(C(46, 46, 46), 0.4f, 0.7f);
                case CityMat.MetalRust: return new Look(C(96, 58, 38), 0.2f, 0.2f);
                case CityMat.PaintYellow: return new Look(C(186, 140, 28), 0.45f, 0f);
                case CityMat.Wood: return new Look(C(116, 90, 62), 0.15f, 0f);
                case CityMat.Tin: return new Look(C(132, 134, 132), 0.45f, 0.8f);
                case CityMat.Rubble: return new Look(C(112, 106, 98), 0.1f, 0f, "concrete", 3f);
                case CityMat.Screen: return new Look(C(12, 12, 14), 0.8f, 0f, null, 1f, new Color(1f, 0.5f, 0.25f) * 400f);
                case CityMat.LampWarm: return new Look(C(255, 214, 160), 0.3f, 0f, null, 1f, new Color(1f, 0.72f, 0.42f) * 6000f);
                case CityMat.LampRed: return new Look(C(255, 60, 40), 0.3f, 0f, null, 1f, new Color(1f, 0.08f, 0.04f) * 4000f);
                case CityMat.Plaster: return new Look(C(168, 160, 146), 0.15f, 0f, "concrete", 3f);
                case CityMat.Tile: return new Look(C(186, 184, 172), 0.3f, 0f);
                default: return new Look(Color.gray, 0.2f, 0f);
            }
        }

        private static readonly Material[] s_mesh = new Material[(int)CityMat.Count], s_world = new Material[(int)CityMat.Count];
        private static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>();
        private static Material s_plain, s_photo;

        /// <summary>For meshes with UV0 in metres.</summary>
        public static Material Get(CityMat m) => s_mesh[(int)m] != null ? s_mesh[(int)m] : s_mesh[(int)m] = Make(m, false);
        /// <summary>For scaled cubes: world metres on all three axes.</summary>
        public static Material World(CityMat m) => s_world[(int)m] != null ? s_world[(int)m] : s_world[(int)m] = Make(m, true);

        /// <summary>A new city: nothing of the last scene is kept.</summary>
        public static void Forget()
        {
            foreach (var set in new[] { s_mesh, s_world })
                for (int i = 0; i < set.Length; i++) { if (set[i] != null && Application.isPlaying) Object.Destroy(set[i]); set[i] = null; }
            foreach (var t in s_tex.Values) if (t != null && Application.isPlaying) Object.Destroy(t);
            s_tex.Clear();
            s_mean.Clear();
            s_plain = s_photo = null;
        }

        /// <summary>Lines for the log: which materials of the build could be copied, and their keywords.</summary>
        public static string Describe()
        {
            Sources();
            string K(Material m) => m == null ? "none" : m.name + " (" + m.shader.name + ": " + string.Join(" ", m.shaderKeywords) + ")";
            return "plain " + K(s_plain) + " | photo " + K(s_photo);
        }

        private static void Sources()
        {
            if (s_photo != null) return;
            var lit = Shader.Find("HDRP/Lit");
            var set = Detail.LR2DetailSet.Load();
            // a surface with a normal and a mask map, laid out in world metres
            foreach (string want in new[] { "M_LR2_TR_WornConcrete", "M_LR2_TR_RustPaint", "M_LR2_Rust", "M_LR2_DarkMetal" })
            {
                if (set != null) foreach (var m in set.materials) if (m != null && m.name == want && m.IsKeywordEnabled("_NORMALMAP") && m.IsKeywordEnabled("_MASKMAP")) { s_photo = m; break; }
                if (s_photo != null) break;
            }
            s_plain = new Material(lit) { name = "LR2 city plain" };
            if (s_photo == null) s_photo = s_plain;
        }

        private static Material Make(CityMat what, bool world)
        {
            Sources();
            var look = Of(what);
            Texture2D diff = look.file != null ? Load(look.file + "_diff", false, false) : null;
            Texture2D nor = diff != null ? Load(look.file + "_nor", true, false) : null, mask = diff != null ? Load(look.file + "_arm", true, true) : null;
            bool photo = diff != null && nor != null && mask != null && s_photo != s_plain;
            var m = new Material(photo ? s_photo : s_plain) { name = "M_City_" + what + (world ? "_World" : ""), enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            if (photo)
            {
                m.SetTexture("_BaseColorMap", diff);
                m.SetTexture("_NormalMap", nor);
                m.SetTexture("_MaskMap", mask);
                // the photograph has its own colour; the colour of the list only pulls it, so that light and dark brick can share one
                Color mean = Mean(diff), tint = look.colour;
                m.SetColor("_BaseColor", new Color(Ratio(tint.r, mean.r), Ratio(tint.g, mean.g), Ratio(tint.b, mean.b)));
                Set(m, "_NormalScale", 1f); Set(m, "_Metallic", 1f); Set(m, "_Smoothness", 1f);
                Set(m, "_MetallicRemapMin", 0f); Set(m, "_MetallicRemapMax", 1f);
                Set(m, "_SmoothnessRemapMin", 0f); Set(m, "_SmoothnessRemapMax", 0.85f);
                Set(m, "_AORemapMin", 0f); Set(m, "_AORemapMax", 1f);
                foreach (string k in new[] { "_DETAIL_MAP", "_HEIGHTMAP" }) if (m.IsKeywordEnabled(k)) m.DisableKeyword(k);
                Set(m, "_UVBase", world ? 5f : 0f);
                Set(m, "_TexWorldScale", 1f / look.metres);
                if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
                Vector2 tiles = Vector2.one * (world ? 1f : 1f / look.metres);
                m.SetTextureScale("_BaseColorMap", tiles);
                if (world) m.EnableKeyword("_MAPPING_TRIPLANAR"); else { m.DisableKeyword("_MAPPING_TRIPLANAR"); m.DisableKeyword("_MAPPING_PLANAR"); }
            }
            else
            {
                m.SetColor("_BaseColor", look.colour);
                Set(m, "_Metallic", look.metal);
                Set(m, "_Smoothness", look.smooth);
                if (look.glow.maxColorComponent > 0f)
                {
                    Set(m, "_UseEmissiveIntensity", 0f);
                    m.SetColor("_EmissiveColor", look.glow);
                }
            }
            return m;
        }

        private static float Ratio(float want, float have) =>
            Mathf.LinearToGammaSpace(Mathf.Clamp(Mathf.GammaToLinearSpace(want) / Mathf.Max(0.02f, Mathf.GammaToLinearSpace(have)), 0f, 1.6f));
        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

        private static readonly Dictionary<Texture2D, Color> s_mean = new Dictionary<Texture2D, Color>();
        private static Color Mean(Texture2D t) => t != null && s_mean.TryGetValue(t, out var c) ? c : Color.grey;

        /// <summary>A picture from the folder of <c>-lr2CityTex</c>, with mip maps and compressed on the way in. <paramref name="arm"/>: Poly Haven's
        /// occlusion, roughness, metal becomes HDRP's mask (metal, occlusion, detail, smoothness).</summary>
        private static Texture2D Load(string name, bool linear, bool arm)
        {
            if (s_tex.TryGetValue(name, out var had)) return had;
            s_tex[name] = null;
            string dir = LR2RunFlags.Text("-lr2CityTex", "");
            string file = Path.Combine(dir, name + ".jpg");
            if (dir.Length == 0 || !File.Exists(file)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            t.LoadImage(File.ReadAllBytes(file), false);
            var px = t.GetPixels32();
            int w = t.width, h = t.height;
            Object.DestroyImmediate(t);
            if (arm) for (int i = 0; i < px.Length; i++) { var p = px[i]; px[i] = new Color32(p.b, p.r, 255, (byte)(255 - p.g)); }
            // as HDRP unpacks it: x from alpha times red, y from green
            else if (linear) for (int i = 0; i < px.Length; i++) { var p = px[i]; px[i] = new Color32(255, p.g, 255, p.r); }
            t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = "city " + name, anisoLevel = 8, wrapMode = TextureWrapMode.Repeat };
            t.SetPixels32(px);
            t.Apply(true, false);
            t.Compress(true);
            t.Apply(false, false);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            if (!linear)
            {
                long r = 0, g = 0, b = 0;
                foreach (var p in px) { r += p.r; g += p.g; b += p.b; }
                s_mean[t] = new Color(r / (255f * px.Length), g / (255f * px.Length), b / (255f * px.Length));
            }
            return s_tex[name] = t;
        }
    }
}
