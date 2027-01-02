using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Desert
{
    /// <summary>
    /// Desert materials cloned from <see cref="Detail.LR2DetailSet"/> templates so shaders are never stripped.
    /// Loads optional CC0 PBR triplets from <c>-lr2DesertTex</c> / <see cref="Folder"/> and builds crisp procedural PBR
    /// fallbacks (wind-rippled sand, adobe mud-brick, stratified sandstone, oil-stained steel, woven striped market cloth).
    /// </summary>
    public static class DesertMaterials
    {
        private struct Spec
        {
            public string file; public float metres, smooth, metal, normal; public Color a, b; public bool striped, rippled, doubleSided; public int seed;
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static Spec Of(DesertMat m)
        {
            switch (m)
            {
                case DesertMat.Sand: return new Spec { file = "gravel", metres = 4.0f, a = C(204, 172, 126), b = C(164, 132, 92), smooth = 0.16f, normal = 0.9f, rippled = true, seed = 201 };
                case DesertMat.SandPacked: return new Spec { file = "gravel", metres = 3.6f, a = C(176, 146, 108), b = C(138, 112, 82), smooth = 0.20f, normal = 0.95f, seed = 202 };
                case DesertMat.WadiSilt: return new Spec { file = "rubble", metres = 3.2f, a = C(152, 128, 96), b = C(110, 90, 68), smooth = 0.18f, normal = 1.25f, seed = 203 };
                case DesertMat.Sandstone: return new Spec { file = "limestone", metres = 3.0f, a = C(166, 132, 96), b = C(116, 86, 62), smooth = 0.18f, normal = 1.3f, seed = 204 };
                case DesertMat.AdobeWall: return new Spec { file = "stucco", metres = 2.6f, a = C(178, 156, 128), b = C(140, 120, 96), smooth = 0.14f, normal = 1.15f, seed = 205 };
                case DesertMat.AdobePlaster: return new Spec { file = "plaster", metres = 2.8f, a = C(194, 176, 148), b = C(154, 137, 112), smooth = 0.16f, normal = 0.95f, seed = 206 };
                case DesertMat.AdobeDark: return new Spec { file = "stucco", metres = 2.4f, a = C(132, 112, 94), b = C(96, 81, 66), smooth = 0.15f, normal = 1.2f, seed = 207 };
                case DesertMat.Concrete: return new Spec { file = "concrete", metres = 2.8f, a = C(154, 144, 128), b = C(112, 104, 92), smooth = 0.24f, normal = 1.0f, seed = 208 };
                case DesertMat.AsphaltWorn: return new Spec { file = "asphalt", metres = 3.6f, a = C(92, 84, 74), b = C(62, 56, 48), smooth = 0.22f, normal = 0.95f, seed = 209 };
                case DesertMat.Timber: return new Spec { file = "wood", metres = 1.8f, a = C(118, 92, 62), b = C(80, 62, 42), smooth = 0.16f, normal = 1.1f, seed = 210 };
                case DesertMat.SteelRust: return new Spec { file = "rust", metres = 1.9f, a = C(124, 82, 56), b = C(78, 54, 40), smooth = 0.36f, metal = 0.65f, normal = 1.0f, seed = 211 };
                case DesertMat.SteelDark: return new Spec { file = "paint", metres = 1.8f, a = C(62, 60, 56), b = C(38, 36, 34), smooth = 0.44f, metal = 0.78f, normal = 0.65f, seed = 212 };
                case DesertMat.OilTank: return new Spec { file = "paint", metres = 3.0f, a = C(168, 160, 142), b = C(116, 104, 88), smooth = 0.38f, metal = 0.62f, normal = 0.8f, seed = 213 };
                case DesertMat.Corrugated: return new Spec { file = "tin", metres = 1.5f, a = C(138, 126, 108), b = C(96, 84, 68), smooth = 0.42f, metal = 0.68f, normal = 1.1f, seed = 214 };
                case DesertMat.BurntMetal: return new Spec { file = "rust", metres = 1.8f, a = C(46, 38, 32), b = C(24, 20, 18), smooth = 0.18f, metal = 0.30f, normal = 1.2f, seed = 215 };
                case DesertMat.Rubber: return new Spec { metres = 1.0f, a = C(36, 34, 32), b = C(22, 20, 20), smooth = 0.22f, seed = 216 };
                case DesertMat.ClothOchre: return new Spec { file = "linen", metres = 1.2f, a = C(188, 128, 62), b = C(134, 88, 44), smooth = 0.10f, striped = true, doubleSided = true, seed = 217 };
                case DesertMat.ClothIndigo: return new Spec { file = "linen", metres = 1.2f, a = C(82, 92, 106), b = C(58, 64, 74), smooth = 0.10f, striped = true, doubleSided = true, seed = 218 };
                case DesertMat.ClothCream: return new Spec { file = "linen", metres = 1.2f, a = C(206, 186, 150), b = C(164, 142, 110), smooth = 0.10f, striped = true, doubleSided = true, seed = 219 };
                case DesertMat.Sandbag: return new Spec { file = "linen", metres = 1.0f, a = C(164, 142, 106), b = C(124, 104, 76), smooth = 0.12f, normal = 0.9f, seed = 220 };
                case DesertMat.LampWarm: return new Spec { metres = 1.0f, a = C(255, 206, 134), b = C(255, 168, 86), smooth = 0.25f, seed = 221 };
                case DesertMat.LampRed: return new Spec { metres = 1.0f, a = C(255, 58, 36), b = C(196, 24, 16), smooth = 0.25f, seed = 222 };
                default: return new Spec { metres = 2f, a = Color.gray, b = Color.black, smooth = 0.2f, seed = 299 };
            }
        }

        public static string Folder;
        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>();
        private static readonly List<Texture2D> s_tex = new List<Texture2D>();
        private static readonly Dictionary<string, Texture2D> s_fileCache = new Dictionary<string, Texture2D>();
        private static Material s_uv, s_tri, s_plain, s_cloth;

        public static IEnumerable<Texture2D> Textures { get { foreach (var t in s_tex) if (t != null) yield return t; } }
        public static IEnumerable<Material> Materials { get { foreach (var m in s_mats.Values) if (m != null) yield return m; } }

        public static Material Get(DesertMat m) => Obtain(m, false);
        public static Material World(DesertMat m) => Obtain(m, true);

        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
                foreach (var t in s_tex) if (t != null) Object.Destroy(t);
                foreach (var t in s_fileCache.Values) if (t != null) Object.Destroy(t);
            }
            s_mats.Clear(); s_tex.Clear(); s_fileCache.Clear();
            s_uv = s_tri = s_plain = s_cloth = null;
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
            if (fx != null && fx.clothSheet != null) s_cloth = fx.clothSheet;
            s_plain = new Material(Shader.Find("HDRP/Lit")) { name = "LR2 desert plain", renderQueue = 2225 };
            if (s_uv == null) s_uv = s_tri ?? s_plain;
            if (s_tri == null) s_tri = s_uv;
        }

        private static Material Obtain(DesertMat dm, bool world)
        {
            string key = dm + (world ? "_W" : "_U");
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            EnsureTemplates();
            var sp = Of(dm);
            if (sp.doubleSided || dm == DesertMat.LampWarm || dm == DesertMat.LampRed) world = false;

            Material template = sp.doubleSided && s_cloth != null ? s_cloth : (world ? s_tri : s_uv);
            var m = new Material(template) { name = "M_Desert_" + key, enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;

            if (dm == DesertMat.LampWarm || dm == DesertMat.LampRed)
            {
                m.SetColor("_BaseColor", sp.a);
                Set(m, "_Smoothness", 0.3f);
                Set(m, "_UseEmissiveIntensity", 0f);
                m.SetColor("_EmissiveColor", dm == DesertMat.LampWarm ? new Color(1f, 0.72f, 0.34f) * 4800f : new Color(1f, 0.10f, 0.04f) * 3800f);
                return s_mats[key] = m;
            }

            Texture2D diff = null, nor = null, mask = null;
            if (!sp.striped && !sp.rippled && sp.file != null)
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
                m.SetColor("_BaseColor", Color.Lerp(sp.a, sp.b, 0.35f) * 1.45f);
            }

            m.SetTexture("_BaseColorMap", diff);
            m.SetTexture("_NormalMap", nor);
            m.SetTexture("_MaskMap", mask);
            Set(m, "_NormalScale", sp.normal);
            Set(m, "_Metallic", sp.metal);
            Set(m, "_Smoothness", 1f);
            Set(m, "_MetallicRemapMin", 0f);
            Set(m, "_MetallicRemapMax", Mathf.Max(0.05f, sp.metal));
            Set(m, "_SmoothnessRemapMin", 0f);
            Set(m, "_SmoothnessRemapMax", sp.smooth);
            Set(m, "_AORemapMin", 0f);
            Set(m, "_AORemapMax", 1f);
            Set(m, "_UVBase", world ? 5f : 0f);
            Set(m, "_TexWorldScale", 1f / sp.metres);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            m.SetTextureScale("_BaseColorMap", Vector2.one * (world || sp.striped ? 1f : 1f / sp.metres));
            if (sp.doubleSided)
            {
                m.EnableKeyword("_DOUBLESIDED_ON");
                Set(m, "_DoubleSidedEnable", 1f);
                Set(m, "_CullMode", 0f);
            }
            m.DisableKeyword("_DETAIL_MAP");
            return s_mats[key] = m;
        }

        private static Texture2D TryLoadFile(string file, bool linear)
        {
            if (s_fileCache.TryGetValue(file, out var had)) return had;
            string dir = Folder ?? LR2RunFlags.Text("-lr2DesertTex", "");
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
                diff = Late("d_d_" + sp.seed, paint, 0, false);
                nor = Late("d_n_" + sp.seed, paint, 1, true);
                mask = Late("d_m_" + sp.seed, paint, 2, true);
                return;
            }
            var px = PaintPbr(sp);
            diff = MakeTex("d_d_" + sp.seed, S, px[0], false);
            nor = MakeTex("d_n_" + sp.seed, S, px[1], true);
            mask = MakeTex("d_m_" + sp.seed, S, px[2], true);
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
            float ox = sp.seed * 0.67f, oy = sp.seed * 1.29f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float n = TileNoise(u, v, 4f, ox, oy) * 0.50f + TileNoise(u, v, 10f, ox + 4f, oy + 6f) * 0.30f + TileNoise(u, v, 24f, ox + 9f, oy + 3f) * 0.20f;
                    if (sp.rippled)
                    {
                        float r = Mathf.Sin((u * 12f + n * 1.2f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                        n = Mathf.Lerp(n, r, 0.55f);
                    }
                    h[y * S + x] = n;
                    Color c = Color.Lerp(sp.b, sp.a, Mathf.Clamp01(n * 1.1f - 0.05f));
                    if (sp.striped)
                    {
                        float band = Mathf.Sin(u * Mathf.PI * 8f);
                        if (band > 0.45f) c = Color.Lerp(c, C(218, 198, 160), 0.55f);
                        else if (band < -0.55f) c = Color.Lerp(c, sp.b * 0.72f, 0.5f);
                    }
                    dPx[y * S + x] = c;
                    byte ao = (byte)Mathf.Clamp(Mathf.RoundToInt((0.72f + 0.28f * n) * 255f), 0, 255);
                    byte sm = (byte)Mathf.Clamp(Mathf.RoundToInt((0.35f + 0.4f * (1f - n)) * 255f), 0, 255);
                    byte mt = (byte)Mathf.Clamp(Mathf.RoundToInt(sp.metal * 255f), 0, 255);
                    mPx[y * S + x] = new Color32(mt, ao, 255, sm);
                }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (h[y * S + ((x + 1) % S)] - h[y * S + ((x + S - 1) % S)]) * 2.2f;
                    float dy = (h[((y + 1) % S) * S + x] - h[((y + S - 1) % S) * S + x]) * 2.2f;
                    var nv = new Vector3(-dx, -dy, 1f).normalized;
                    nPx[y * S + x] = new Color32(255, (byte)((nv.y * 0.5f + 0.5f) * 255f), 255, (byte)((nv.x * 0.5f + 0.5f) * 255f));
                }
            return new[] { dPx, nPx, mPx };
        }

        private static Texture2D MakeTex(string name, int size, Color32[] px, bool linear)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true, false); t.Compress(true);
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
