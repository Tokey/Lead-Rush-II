using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Desert
{
    public enum LifeMat { Frond, Straw, Leaf, Twig, Bark, Rock, Pebble, Sand, Brick, Pale, Cloth, Metal, Rust, Brass, Rubber, Wood, Olive, Glass }

    /// <summary>
    /// Materials of the small things. Made from the photographed materials of the detail set where one fits (rock and brick from the
    /// worn concrete, wood, rust), else from a checked material with a small picture painted here.
    /// </summary>
    public static class DesertLifeMaterials
    {
        private static readonly Material[] s_all = new Material[32];
        private static readonly List<Object> s_made = new List<Object>();

        public static Material Get(LifeMat m)
        {
            // drifts are the ground's own sand
            if (m == LifeMat.Sand) return DesertMaterials.Get(DesertMat.Sand);
            if (s_all[(int)m] != null) return s_all[(int)m];
            Material made;
            switch (m)
            {
                case LifeMat.Frond: made = Painted(m, C(150, 134, 78), C(88, 80, 42), 0.14f, 9); break;
                case LifeMat.Straw: made = Painted(m, C(216, 180, 108), C(128, 96, 54), 0.14f, 14); break;
                case LifeMat.Leaf: made = Painted(m, C(128, 132, 84), C(78, 88, 52), 0.22f, 5); break;
                case LifeMat.Twig: made = Painted(m, C(128, 108, 84), C(66, 52, 38), 0.10f, 12); break;
                case LifeMat.Bark: made = Painted(m, C(128, 102, 74), C(56, 42, 30), 0.10f, 7); break;
                case LifeMat.Rock: made = Photo("M_LR2_TR_WornConcrete", new Color(0.72f, 0.63f, 0.53f), true); break;
                case LifeMat.Pebble: made = Painted(m, C(178, 144, 106), C(104, 82, 62), 0.16f, 3); break;
                case LifeMat.Brick: made = Painted(m, C(190, 130, 88), C(128, 86, 60), 0.10f, 6); break;
                case LifeMat.Pale: made = Painted(m, C(226, 214, 188), C(170, 154, 126), 0.20f, 5); break;
                case LifeMat.Cloth: made = Painted(m, C(142, 124, 94), C(88, 76, 56), 0.06f, 16); break;
                case LifeMat.Metal: made = Plain(C(64, 60, 54), 0.46f, 0.8f); break;
                case LifeMat.Rust: made = Photo("M_LR2_TR_RustPaint", Color.white, false); break;
                case LifeMat.Brass: made = Plain(C(186, 144, 70), 0.62f, 0.95f); break;
                case LifeMat.Rubber: made = Plain(C(30, 28, 26), 0.24f, 0f); break;
                case LifeMat.Wood: made = Photo("M_LR2_RS_PalletWood", new Color(1.35f, 1.15f, 0.90f), false); break;
                case LifeMat.Olive: made = Photo("M_LR2_RS_PalletWood", new Color(0.78f, 0.82f, 0.52f), false); break;
                default: made = Plain(C(46, 70, 44), 0.90f, 0.1f); break;
            }
            // leaves, blades and torn sheets are single faces: drawn from both sides (render state only, no shader variant)
            if (m == LifeMat.Frond || m == LifeMat.Straw || m == LifeMat.Leaf || m == LifeMat.Pale || m == LifeMat.Cloth)
                foreach (string cull in new[] { "_CullMode", "_CullModeForward", "_OpaqueCullMode" }) Set(made, cull, 0f);
            if (m == LifeMat.Frond || m == LifeMat.Straw || m == LifeMat.Leaf)
            {
                Set(made, "_MaterialID", 4f);
                made.EnableKeyword("_MATERIAL_FEATURE_SPECULAR_COLOR");
                if (made.HasProperty("_SpecularColor")) made.SetColor("_SpecularColor", new Color(0.006f, 0.005f, 0.004f));
            }
            made.name = "M_DesertLife_" + m;
            made.enableInstancing = true;
            if (Application.isPlaying) made.hideFlags = HideFlags.DontSave;
            s_made.Add(made);
            return s_all[(int)m] = made;
        }

        public static void Forget()
        {
            if (Application.isPlaying) foreach (var o in s_made) if (o != null) Object.Destroy(o);
            s_made.Clear();
            for (int i = 0; i < s_all.Length; i++) s_all[i] = null;
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Material Source(string name)
        {
            var set = Detail.LR2DetailSet.Load();
            if (set != null) foreach (var m in set.materials) if (m != null && m.name == name) return m;
            return null;
        }

        private static Material Plain(Color c, float smooth, float metal)
        {
            var m = new Material(Shader.Find("HDRP/Lit"));
            // the queue and stencil of a checked material, so decals lie on it (as the city does)
            var photo = Source("M_LR2_TR_WornConcrete");
            if (photo != null)
            {
                m.renderQueue = photo.renderQueue;
                foreach (string p in s_stencil) if (m.HasProperty(p) && photo.HasProperty(p)) m.SetFloat(p, photo.GetFloat(p));
            }
            m.SetColor("_BaseColor", c);
            Set(m, "_Metallic", metal);
            Set(m, "_Smoothness", smooth);
            return m;
        }

        private static readonly string[] s_stencil = { "_SupportDecals", "_StencilRef", "_StencilWriteMask", "_StencilRefDepth", "_StencilWriteMaskDepth", "_StencilRefMV", "_StencilWriteMaskMV", "_StencilRefGBuffer", "_StencilWriteMaskGBuffer", "_ZTestGBuffer", "_ZTestDepthEqualForOpaque" };

        private static Material Photo(string name, Color tint, bool world)
        {
            var from = Source(name);
            if (from == null) return Plain(tint * 0.6f, 0.2f, 0f);
            var m = new Material(from);
            m.SetColor("_BaseColor", tint);
            if (world)
            {
                Set(m, "_UVBase", 5f);
                Set(m, "_TexWorldScale", 1f / 1.6f);
                Set(m, "_Smoothness", 0.2f);
                Set(m, "_SmoothnessRemapMax", 0.25f);
                Set(m, "_Metallic", 0f);
            }
            return m;
        }

        /// <summary>Grain along v: <paramref name="streaks"/> says how many veins or fibres cross the picture.</summary>
        private static Material Painted(LifeMat what, Color light, Color dark, float smooth, int streaks)
        {
            const int S = 64;
            var px = new Color32[S * S];
            float o = (int)what * 7.31f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float a = Mathf.PerlinNoise(u * streaks + o, v * 3f + o), b = Mathf.PerlinNoise(u * 19f + o, v * 17f);
                    float k = Mathf.Clamp01((a * 0.65f + b * 0.55f - 0.25f) * 1.25f);
                    if (what == LifeMat.Bark && ((y + (x / 8 % 2) * 4) % 8) < 2) k *= 0.45f;
                    if (what == LifeMat.Frond && Mathf.Abs(u - 0.5f) < 0.07f) k = Mathf.Min(1f, k + 0.5f);
                    if (what == LifeMat.Frond) k = Mathf.Lerp(k, 1f, Mathf.Clamp01((v - 0.75f) * 2.5f));
                    px[y * S + x] = Color.Lerp(dark, light, k);
                }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "desert life " + what, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true, false); t.Compress(true); t.Apply(false, Application.isPlaying);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            s_made.Add(t);
            var m = Plain(Color.white, smooth, 0f);
            m.SetTexture("_BaseColorMap", t);
            return m;
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
    }
}
