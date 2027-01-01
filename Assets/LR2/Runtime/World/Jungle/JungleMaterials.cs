using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Jungle materials. Clones HDRP/Lit templates already present in <see cref="Detail.LR2DetailSet"/> so shader variants
    /// are never stripped in player builds. Uses optional CC0 PBR triplets from <c>-lr2JungleTex</c> / <see cref="Folder"/>
    /// (e.g. Assets/LR2/Textures/City) when available, and deterministic packed procedural PBR textures otherwise.
    /// Zero pink or untextured flat faces.
    /// </summary>
    public static class JungleMaterials
    {
        private struct Spec
        {
            public string file; public float metres, smooth, metal, normal; public Color a, b; public bool alphaCut, water; public int seed;
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Spec Of(JungleMat m)
        {
            switch (m)
            {
                case JungleMat.Mud: return new Spec { file = "gravel", metres = 3.2f, a = C(66, 52, 38), b = C(42, 33, 24), smooth = 0.52f, normal = 1.0f, seed = 101 };
                case JungleMat.ForestFloor: return new Spec { file = "gravel", metres = 3.4f, a = C(62, 68, 42), b = C(46, 40, 29), smooth = 0.28f, normal = 1.1f, seed = 102 };
                case JungleMat.WetBank: return new Spec { file = "gravel", metres = 2.8f, a = C(54, 46, 36), b = C(36, 30, 24), smooth = 0.78f, normal = 0.9f, seed = 103 };
                case JungleMat.RiverBed: return new Spec { file = "rubble", metres = 2.6f, a = C(68, 63, 52), b = C(44, 41, 35), smooth = 0.45f, normal = 1.2f, seed = 104 };
                case JungleMat.Water: return new Spec { metres = 4.0f, a = C(24, 38, 32), b = C(16, 26, 22), smooth = 0.95f, normal = 0.25f, water = true, seed = 105 };
                case JungleMat.MossStone: return new Spec { file = "concrete", metres = 2.2f, a = C(96, 98, 80), b = C(58, 72, 46), smooth = 0.24f, normal = 1.15f, seed = 106 };
                case JungleMat.CarvedStone: return new Spec { file = "limestone", metres = 2.0f, a = C(124, 114, 96), b = C(88, 84, 68), smooth = 0.20f, normal = 1.25f, seed = 107 };
                case JungleMat.CrackedStone: return new Spec { file = "rubble", metres = 2.1f, a = C(102, 95, 80), b = C(64, 62, 50), smooth = 0.22f, normal = 1.2f, seed = 108 };
                case JungleMat.Rubble: return new Spec { file = "rubble", metres = 1.8f, a = C(88, 82, 68), b = C(54, 50, 42), smooth = 0.18f, normal = 1.25f, seed = 109 };
                case JungleMat.AirstripConcrete: return new Spec { file = "asphalt", metres = 3.5f, a = C(92, 89, 82), b = C(64, 64, 56), smooth = 0.44f, normal = 0.85f, seed = 110 };
                case JungleMat.BridgeConcrete: return new Spec { file = "concrete", metres = 2.6f, a = C(108, 104, 94), b = C(68, 70, 58), smooth = 0.30f, normal = 1.0f, seed = 111 };
                case JungleMat.Bark: return new Spec { file = "wood", metres = 1.6f, a = C(74, 58, 42), b = C(48, 38, 28), smooth = 0.16f, normal = 1.3f, seed = 112 };
                case JungleMat.RootBark: return new Spec { file = "wood", metres = 1.4f, a = C(86, 68, 48), b = C(56, 48, 34), smooth = 0.20f, normal = 1.25f, seed = 113 };
                case JungleMat.Wood: return new Spec { file = "planks", metres = 1.8f, a = C(104, 78, 52), b = C(68, 50, 34), smooth = 0.22f, normal = 1.0f, seed = 114 };
                case JungleMat.TinRust: return new Spec { file = "rust", metres = 1.6f, a = C(108, 76, 54), b = C(70, 54, 42), smooth = 0.48f, metal = 0.65f, normal = 1.0f, seed = 115 };
                case JungleMat.PlaneAlloy: return new Spec { file = "steel", metres = 2.0f, a = C(128, 130, 120), b = C(88, 92, 78), smooth = 0.56f, metal = 0.72f, normal = 0.75f, seed = 116 };
                case JungleMat.PlaneBurnt: return new Spec { file = "rust", metres = 1.8f, a = C(44, 38, 34), b = C(24, 22, 20), smooth = 0.24f, metal = 0.35f, normal = 1.1f, seed = 117 };
                case JungleMat.MetalDark: return new Spec { file = "paint", metres = 1.5f, a = C(52, 54, 50), b = C(34, 34, 32), smooth = 0.52f, metal = 0.75f, normal = 0.6f, seed = 118 };
                case JungleMat.Sandbag: return new Spec { file = "linen", metres = 0.9f, a = C(126, 114, 88), b = C(88, 78, 58), smooth = 0.14f, normal = 0.9f, seed = 119 };
                case JungleMat.FoliageLeaf: return new Spec { metres = 1.0f, a = C(64, 96, 42), b = C(36, 62, 26), smooth = 0.38f, normal = 0.6f, alphaCut = true, seed = 120 };
                case JungleMat.LampWarm: return new Spec { metres = 1.0f, a = C(255, 204, 136), b = C(255, 168, 86), smooth = 0.25f, seed = 121 };
                case JungleMat.LampRed: return new Spec { metres = 1.0f, a = C(255, 58, 36), b = C(200, 24, 14), smooth = 0.25f, seed = 122 };
                default: return new Spec { metres = 2f, a = Color.gray, b = Color.black, smooth = 0.2f, seed = 199 };
            }
        }

        public static string Folder;
        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>();
        private static readonly List<Texture2D> s_tex = new List<Texture2D>();
        private static readonly Dictionary<string, Texture2D> s_fileCache = new Dictionary<string, Texture2D>();
        private static Material s_uv, s_tri, s_plain, s_leafTemplate;

        public static IEnumerable<Texture2D> Textures { get { foreach (var t in s_tex) if (t != null) yield return t; } }
        public static IEnumerable<Material> Materials { get { foreach (var m in s_mats.Values) if (m != null) yield return m; } }

        public static Material Get(JungleMat m) => Obtain(m, false);
        public static Material World(JungleMat m) => Obtain(m, true);

        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
                foreach (var t in s_tex) if (t != null) Object.Destroy(t);
                foreach (var t in s_fileCache.Values) if (t != null) Object.Destroy(t);
            }
            s_mats.Clear(); s_tex.Clear(); s_fileCache.Clear();
            s_uv = s_tri = s_plain = s_leafTemplate = null;
        }

        public static string Describe() => $"{s_mats.Count} materials, {s_tex.Count + s_fileCache.Count} textures";

        private static void EnsureTemplates()
        {
            if (s_plain != null) return;
            var set = Detail.LR2DetailSet.Load();
            if (set != null)
                foreach (var m in set.materials)
                {
                    if (m == null) continue;
                    if (m.name == "M_LR2_TR_WornConcrete") s_tri = m;
                    if (m.name == "M_LR2_RS_PalletWood") s_uv = m;
                }
            var fx = FX.LR2FxLibrary.Instance;
            if (fx != null && fx.clothCanvas != null) s_leafTemplate = fx.clothCanvas;
            s_plain = new Material(Shader.Find("HDRP/Lit")) { name = "LR2 jungle plain", renderQueue = 2225 };
            if (s_uv == null) s_uv = s_tri ?? s_plain;
            if (s_tri == null) s_tri = s_uv;
        }

        private static Material Obtain(JungleMat jm, bool world)
        {
            string key = jm + (world ? "_W" : "_U");
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            EnsureTemplates();
            if (jm == JungleMat.MossStone) return s_mats[key] = new Material(JungleLandMaterials.Rock(world)) { enableInstancing = true };
            var sp = Of(jm);
            if (sp.alphaCut || sp.water || jm == JungleMat.LampWarm || jm == JungleMat.LampRed) world = false;

            Material template = sp.alphaCut && s_leafTemplate != null ? s_leafTemplate : (world ? s_tri : s_uv);
            var m = new Material(template) { name = "M_Jungle_" + key, enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;

            if (jm == JungleMat.LampWarm || jm == JungleMat.LampRed)
            {
                m.SetColor("_BaseColor", sp.a);
                Set(m, "_Smoothness", 0.3f);
                Set(m, "_UseEmissiveIntensity", 0f);
                m.SetColor("_EmissiveColor", (jm == JungleMat.LampWarm ? new Color(1f, 0.70f, 0.34f) * 4500f : new Color(1f, 0.10f, 0.04f) * 3500f));
                return s_mats[key] = m;
            }

            Texture2D diff = null, nor = null, mask = null;
            if (sp.alphaCut)
            {
                BuildFoliageTextures(sp, out diff, out nor);
                m.SetTexture("_BaseColorMap", diff);
                m.SetTexture("_NormalMap", nor);
                m.SetColor("_BaseColor", Color.white);
                Set(m, "_AlphaCutoffEnable", 1f);
                Set(m, "_AlphaCutoff", 0.42f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_DOUBLESIDED_ON");
                Set(m, "_DoubleSidedEnable", 1f);
                Set(m, "_CullMode", 0f);
                Set(m, "_Smoothness", sp.smooth);
                Set(m, "_Metallic", 0f);
                m.renderQueue = 2450;
                return s_mats[key] = m;
            }

            if (sp.file != null)
            {
                diff = TryLoadFile(sp.file + "_diff.jpg", false);
                if (diff != null)
                {
                    nor = TryLoadFile(sp.file + "_nor.jpg", true);
                    mask = TryLoadFile(sp.file + "_arm.jpg", true);
                }
            }
            if (diff == null || nor == null || mask == null)
            {
                BuildProceduralPbr(sp, out diff, out nor, out mask);
                m.SetColor("_BaseColor", Color.white);
            }
            else
            {
                m.SetColor("_BaseColor", Color.Lerp(sp.a, sp.b, 0.35f) * 1.35f);
            }

            m.SetTexture("_BaseColorMap", diff);
            m.SetTexture("_NormalMap", nor);
            m.SetTexture("_MaskMap", mask);
            Set(m, "_NormalScale", sp.normal);
            Set(m, "_Metallic", sp.metal);
            Set(m, "_Smoothness", 1f);
            Set(m, "_MetallicRemapMin", 0f);
            Set(m, "_MetallicRemapMax", Mathf.Max(0.05f, sp.metal));
            Set(m, "_SmoothnessRemapMin", sp.water ? 0.85f : 0f);
            Set(m, "_SmoothnessRemapMax", sp.smooth);
            Set(m, "_AORemapMin", 0f);
            Set(m, "_AORemapMax", 1f);
            Set(m, "_UVBase", world ? 5f : 0f);
            Set(m, "_TexWorldScale", 1f / sp.metres);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            m.SetTextureScale("_BaseColorMap", Vector2.one * (world ? 1f : 1f / sp.metres));
            m.DisableKeyword("_DETAIL_MAP");
            return s_mats[key] = m;
        }

        private static Texture2D TryLoadFile(string file, bool linear)
        {
            if (s_fileCache.TryGetValue(file, out var had)) return had;
            string dir = Folder ?? LR2RunFlags.Text("-lr2JungleTex", "");
            if (string.IsNullOrEmpty(dir)) { s_fileCache[file] = null; return null; }
            string path = Path.Combine(dir, file);
            if (!File.Exists(path)) { s_fileCache[file] = null; return null; }
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            t.LoadImage(File.ReadAllBytes(path), false);
            t.wrapMode = TextureWrapMode.Repeat;
            t.anisoLevel = 8;
            t.Compress(true);
            t.Apply(false, Application.isPlaying && Folder == null);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            return s_fileCache[file] = t;
        }

        private static void BuildProceduralPbr(Spec sp, out Texture2D diff, out Texture2D nor, out Texture2D mask)
        {
            if (LR2LatePictures.Open)
            {
                var paint = System.Threading.Tasks.Task.Run(() => PaintPbr(sp));
                diff = Late("j_d_" + sp.seed, paint, 0, false);
                nor = Late("j_n_" + sp.seed, paint, 1, true);
                mask = Late("j_m_" + sp.seed, paint, 2, true);
                return;
            }
            var px = PaintPbr(sp);
            diff = MakeTex("j_d_" + sp.seed, S, px[0], false);
            nor = MakeTex("j_n_" + sp.seed, S, px[1], true);
            mask = MakeTex("j_m_" + sp.seed, S, px[2], true);
        }

        private static Texture2D Late(string name, System.Threading.Tasks.Task<Color32[][]> paint, int which, bool linear)
        {
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            s_tex.Add(t);
            LR2LatePictures.Add(t, paint, which);
            return t;
        }

        private const int S = 128;

        private static Color32[][] PaintPbr(Spec sp)
        {
            var h = new float[S * S];
            var dPx = new Color32[S * S];
            var nPx = new Color32[S * S];
            var mPx = new Color32[S * S];
            float ox = sp.seed * 0.71f, oy = sp.seed * 1.13f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float n = TileNoise(u, v, 4f, ox, oy) * 0.50f + TileNoise(u, v, 10f, ox + 3f, oy + 7f) * 0.30f + TileNoise(u, v, 24f, ox + 11f, oy + 2f) * 0.20f;
                    if (sp.water) n = Mathf.Sin(u * Mathf.PI * 6f + n * 3f) * 0.25f + Mathf.Cos(v * Mathf.PI * 8f - n * 2f) * 0.25f + 0.5f;
                    h[y * S + x] = n;
                    Color c = Color.Lerp(sp.b, sp.a, Mathf.Clamp01(n * 1.15f - 0.08f));
                    dPx[y * S + x] = c;
                    byte ao = (byte)Mathf.Clamp(Mathf.RoundToInt((0.68f + 0.32f * n) * 255f), 0, 255);
                    byte sm = (byte)Mathf.Clamp(Mathf.RoundToInt((sp.water ? 0.96f : Mathf.Clamp01(0.45f + 0.45f * (1f - n))) * 255f), 0, 255);
                    byte mt = (byte)Mathf.Clamp(Mathf.RoundToInt(sp.metal * 255f), 0, 255);
                    mPx[y * S + x] = new Color32(mt, ao, 255, sm);
                }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (h[y * S + ((x + 1) % S)] - h[y * S + ((x + S - 1) % S)]) * 2.4f;
                    float dy = (h[((y + 1) % S) * S + x] - h[((y + S - 1) % S) * S + x]) * 2.4f;
                    var nv = new Vector3(-dx, -dy, 1f).normalized;
                    nPx[y * S + x] = new Color32(255, (byte)((nv.y * 0.5f + 0.5f) * 255f), 255, (byte)((nv.x * 0.5f + 0.5f) * 255f));
                }
            return new[] { dPx, nPx, mPx };
        }

        private static void BuildFoliageTextures(Spec sp, out Texture2D diff, out Texture2D nor)
        {
            var dPx = new Color32[S * S];
            var nPx = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)(S - 1) * 2f - 1f;
                    float v = y / (float)(S - 1);
                    // Serrated tropical fern frond silhouette
                    float rib = Mathf.Abs(u);
                    float lobe = 0.72f * Mathf.Sin(Mathf.Pow(v, 0.75f) * Mathf.PI) * (0.68f + 0.32f * Mathf.Sin(v * 38f));
                    bool stem = rib < 0.045f * (1f - v * 0.6f) && v < 0.96f;
                    bool leaf = rib < lobe && v > 0.06f && v < 0.98f;
                    float a = stem || leaf ? 1f : 0f;
                    float n = Mathf.PerlinNoise(u * 4f + 3f, v * 8f + 1.5f);
                    Color c = Color.Lerp(sp.b, sp.a, Mathf.Clamp01(0.25f + v * 0.55f + (n - 0.5f) * 0.3f));
                    if (stem) c = Color.Lerp(sp.b, C(92, 108, 52), 0.5f);
                    c.a = a;
                    dPx[y * S + x] = c;
                    float nx = Mathf.Clamp01(0.5f + u * 0.25f);
                    nPx[y * S + x] = new Color32(255, (byte)((0.5f + (n - 0.5f) * 0.2f) * 255f), 255, (byte)(nx * 255f));
                }
            diff = MakeTex("j_leaf_d", S, dPx, false, TextureWrapMode.Clamp);
            nor = MakeTex("j_leaf_n", S, nPx, true, TextureWrapMode.Clamp);
        }

        private static Texture2D MakeTex(string name, int size, Color32[] px, bool linear, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = wrap, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, false);
            t.Compress(true);
            t.Apply(false, Application.isPlaying && Folder == null);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            s_tex.Add(t);
            return t;
        }

        private static float TileNoise(float u, float v, float scale, float ox, float oy)
        {
            float x = u * scale, y = v * scale;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int p = Mathf.Max(1, Mathf.RoundToInt(scale));
            float H(int a, int b)
            {
                float s = Mathf.Sin(((a % p) + p) % p * 127.1f + ((b % p) + p) % p * 311.7f + ox * 13.3f + oy * 7.7f) * 43758.5453f;
                return s - Mathf.Floor(s);
            }
            return Mathf.Lerp(Mathf.Lerp(H(ix, iy), H(ix + 1, iy), fx), Mathf.Lerp(H(ix, iy + 1), H(ix + 1, iy + 1), fx), fy);
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
    }
}
