using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.City
{
    /// <summary>
    /// The surfaces of Manhattan: CC0 photographs (Poly Haven, ambientCG) and sheets that <c>Tools/city/make_textures.py</c> makes from them.
    /// The materials are copies of materials the build already has, with keywords it already has: a set of keywords that no material of the
    /// build uses has no shader. Two families: <see cref="Get"/> reads UV0 in metres and takes its dirt from UV1 (one cell of the dirt sheet per
    /// bay and storey; a mesh without UV1 gets clean), <see cref="World"/> lays the same picture out in world metres for scaled cubes.
    /// The trial loads the pictures from the folder of <c>-lr2CityTex</c>; the bake sets <see cref="Folder"/> to Assets/LR2/Textures/City
    /// and saves <see cref="Textures"/> and <see cref="Materials"/> as assets.
    /// </summary>
    public static class CityMaterials
    {
        public enum Dirt { None, Cells, Stains }

        private struct Look
        {
            public string file; public float metres, smooth, normal; public Color colour, glow; public Dirt dirt; public bool own, emit, alpha; public float metal, dim;
        }
        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
        /// <summary>A photograph pulled to a mean colour.</summary>
        private static Look P(string file, float metres, Color mean, float smooth = 0.7f, Dirt dirt = Dirt.Cells) =>
            new Look { file = file, metres = metres, colour = mean, smooth = smooth, dirt = dirt, normal = 1f };
        /// <summary>A sheet with cells: UV0 0..1, its own colours.</summary>
        private static Look Sheet(string file, float smooth, float glow, float metres = 1f) =>
            new Look { file = file, metres = metres, colour = Color.white, smooth = smooth, own = true, emit = glow > 0f, glow = Color.white * glow, normal = 1f };
        private static Look Plain(Color c, float smooth, float metal, Color glow = default) => new Look { colour = c, smooth = smooth, metal = metal, glow = glow };

        /// <summary>Beyond the list of <see cref="CityMat"/>, for the architecture only.</summary>
        public const string Buff = "Buff", White = "White", Window = "Window", Shop = "Shop", FarGlass = "FarGlass", Roof = "Roof", Shutter = "Shutter", Planks = "Planks",
            Floor = "Floor", Bronze = "Bronze", PaintWhite = "PaintWhite", Green = "Green", Peel = "Peel", Shard = "Shard", Cloth = "Cloth", ClothRed = "ClothRed",
            // rooms and station (Tools/city/room_textures.py, pack_models.py)
            Goods = "Goods", Wares = "Wares", Signs = "SubStuff", Paper = "Paper", PaperGreen = "PaperGreen", PaperBlue = "PaperBlue", PlasterGreen = "PlasterGreen", Ceiling = "Ceiling", Check = "Check", Lino = "Lino",
            Platform = "Platform", WallTile = "WallTile", Olive = "Olive", Blanket = "Blanket", Ribs = "Ribs", Steel = "Steel", Rail = "Rail", Enamel = "Enamel", Trim = "Trim", Olive2 = "Olive2", Dado = "Dado", GlassEdge = "GlassEdge", Water = "Water", Seat = "Seat";

        private static Look Of(string m)
        {
            switch (m)
            {
                case "Brick": return P("brick", 1.4f, C(112, 72, 58));
                case "BrickDark": return P("brickdark", 1.9f, C(84, 62, 54));
                case Buff: return P("brickbuff", 1.35f, C(150, 133, 106));
                case White: return P("brickbuff", 1.35f, C(160, 155, 144), 0.8f);
                case "Limestone": return P("limestone", 2.4f, C(158, 148, 130));
                case "Brownstone": return P("stucco", 2f, C(98, 70, 56));
                case "Concrete": return P("concrete", 2.2f, C(126, 121, 112));
                case "Asphalt": return P("asphalt", 3f, C(58, 56, 54), 0.85f);
                // houses stand round it: at a flat angle it would mirror a sky that is not there, white as snow
                case "YardAsphalt": { var l = P("asphalt", 3f, C(54, 52, 50), 0.6f); l.dim = 0.4f; return l; }
                case "Flood": { var l = P("platform", 4f, C(26, 24, 19), 0.96f, Dirt.None); l.normal = 0.12f; l.dim = 0.78f; return l; }
                case "Sidewalk": return P("sidewalk", 3f, C(100, 96, 90), 0.75f);
                case "MetalDark": return P("paint", 1.3f, C(42, 41, 40), 0.75f);
                case Bronze: return P("paint", 1.6f, C(66, 54, 44), 0.8f);
                case Green: return P("paint", 1.3f, C(64, 86, 74), 0.7f);
                case "MetalRust": return P("rust", 2.2f, C(98, 62, 46), 0.6f);
                case "PaintYellow": return P("paint", 1.3f, C(178, 132, 30), 0.8f);
                case PaintWhite: return P("concrete", 2.2f, C(176, 172, 160), 0.7f);
                // floors of rooms: little of the sky reaches them
                case "Wood": { var l = P("wood", 2f, C(92, 64, 42), 0.28f); l.dim = 0.65f; return l; }
                case Planks: return P("planks", 2f, C(112, 92, 70));
                case "Tin": return P("tin", 1.12f, C(124, 122, 116), 0.75f);
                case Shutter: return P("shutter", 2f, C(120, 120, 114), 0.75f);
                case "Rubble": return P("rubble", 2f, C(112, 103, 93));
                case Roof: return P("gravel", 1.6f, C(86, 82, 76));
                case "Plaster": { var l = P("plaster", 3.3f, C(158, 148, 130), 0.5f); l.normal = 0.6f; return l; }
                case PlasterGreen: { var l = P("plaster", 3.3f, C(120, 130, 112), 0.5f); l.normal = 0.6f; return l; }
                case Paper: return P("paper", 2.9f, C(148, 134, 106), 0.55f);
                case PaperGreen: return P("paper", 2.9f, C(116, 124, 98), 0.55f);
                case PaperBlue: return P("paper", 2.9f, C(112, 120, 122), 0.55f);
                case Ceiling: { var l = P("ceil", 3.7f, C(156, 150, 136), 0.3f); l.normal = 0.25f; return l; }
                case Check: { var l = P("check", 3f, C(128, 118, 104), 0.7f); l.dim = 0.4f; return l; }
                case Lino: { var l = P("lino", 2f, C(120, 96, 64), 0.38f); l.dim = 0.5f; return l; }
                case Platform: return P("platform", 4f, C(98, 94, 88), 0.8f);
                case WallTile: return P("wtile", 1.27f, C(170, 166, 150), 0.85f);
                case Olive: return P("linen", 0.34f, C(74, 74, 54), 0.25f);
                case Blanket: return P("linen", 0.34f, C(84, 82, 84), 0.25f);
                case Seat: return P("gloss", 1.3f, C(176, 96, 40), 0.85f);
                case Ribs: return P("flute", 0.32f, C(150, 150, 146), 0.8f);
                case Steel: return P("steel", 1.9f, C(146, 147, 144), 0.85f);
                case Enamel: return P("gloss", 1.7f, C(116, 36, 30), 0.9f);
                case Trim: return P("gloss", 1.9f, C(152, 146, 128), 0.7f);
                case Olive2: return P("gloss", 1.7f, C(78, 84, 66), 0.7f);
                case Dado: { var l = P("gloss", 2.3f, C(74, 92, 84), 0.55f); l.normal = 0.7f; return l; }
                case Goods: return Sheet("goods", 0.8f, 0f);
                case Wares: return Sheet("wares", 0.8f, 0f);
                case Signs: return Sheet("substuff", 0.8f, 0f);
                case Rail: return Plain(C(120, 116, 110), 0.5f, 0.8f);
                case GlassEdge: return Plain(C(126, 146, 140), 0.9f, 0f);
                case Water: return Plain(C(9, 9, 8), 0.93f, 0f);
                case Peel: return P("peel", 2.4f, C(146, 134, 114));
                case Cloth: return P("linen", 0.34f, C(132, 120, 96), 0.2f);
                case ClothRed: return P("linen", 0.34f, C(104, 50, 42), 0.2f);
                case "Tile": return P("tile", 1.2f, C(176, 170, 152), 0.9f);
                case Floor: { var l = P("floor", 3f, C(112, 101, 84), 0.45f); l.dim = 0.5f; return l; }
                case Window: return Sheet("window", 0.95f, 1400f);
                case Shop: return Sheet("shop", 0.95f, 0f);
                case "WindowFar": return Sheet("farmasonry", 0.9f, 1100f, 36f);
                case FarGlass: return Sheet("farglass", 0.95f, 1100f, 18f);
                case "Glass": return Plain(C(16, 18, 18), 0.94f, 0f);
                case "GlassLit": return Plain(C(60, 48, 30), 0.8f, 0f, new Color(1f, 0.62f, 0.28f) * 500f);
                case "Screen": return Plain(C(12, 12, 14), 0.8f, 0f, new Color(1f, 0.5f, 0.25f) * 400f);
                case "LampWarm": return Plain(C(255, 214, 160), 0.3f, 0f, new Color(1f, 0.72f, 0.42f) * 6000f);
                case "LampRed": return Plain(C(255, 60, 40), 0.3f, 0f, new Color(1f, 0.08f, 0.04f) * 4000f);
                default: return Plain(Color.gray, 0.2f, 0f);
            }
        }

        private static readonly Dictionary<string, Material> s_mesh = new Dictionary<string, Material>(), s_world = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<Texture2D, Color> s_mean = new Dictionary<Texture2D, Color>();
        private static Material s_plain, s_uv, s_tri, s_pane;
        private static long s_loadMs, s_bytes;

        /// <summary>Where the pictures lie; null: the folder of <c>-lr2CityTex</c>.</summary>
        public static string Folder;
        /// <summary>For the bake: everything that must become an asset.</summary>
        public static IEnumerable<Texture2D> Textures { get { foreach (var t in s_tex.Values) if (t != null) yield return t; } }
        public static IEnumerable<Material> Materials { get { foreach (var m in s_mesh.Values) yield return m; foreach (var m in s_world.Values) yield return m; } }

        /// <summary>For meshes with UV0 in metres.</summary>
        /// <summary>For meshes with UV0 only (<see cref="CityContext.Draw(CityMat, Mesh, Matrix4x4, bool)"/>): stains that repeat in metres instead of the cells of the dirt sheet.</summary>
        public static Material Get(CityMat m)
        {
            string k = m.ToString(), key = k + "_Uv0";
            if (!s_mesh.TryGetValue(key, out var r) || r == null) s_mesh[key] = r = Make(k, false, false);
            return r;
        }
        /// <summary>For meshes of <see cref="CityShell"/>: UV0 in metres, dirt from UV1.</summary>
        public static Material Get(string m) { if (!s_mesh.TryGetValue(m, out var r) || r == null) s_mesh[m] = r = Make(m, false); return r; }
        /// <summary>For scaled cubes: world metres on all three axes.</summary>
        public static Material World(CityMat m) => World(m.ToString());
        public static Material World(string m) { if (!s_world.TryGetValue(m, out var r) || r == null) s_world[m] = r = Make(m, true); return r; }

        /// <summary>A new city: nothing of the last scene is kept.</summary>
        public static void Forget()
        {
            if (Application.isPlaying)
            {
                foreach (var m in Materials) if (m != null) Object.Destroy(m);
                foreach (var t in s_tex.Values) if (t != null) Object.Destroy(t);
            }
            CityModels.Forget();
            s_mesh.Clear(); s_world.Clear(); s_tex.Clear(); s_mean.Clear();
            s_plain = s_uv = s_tri = s_pane = null;
            s_loadMs = s_bytes = 0;
        }

        /// <summary>Lines for the log: what was copied, how much was loaded.</summary>
        public static string Describe()
        {
            Sources();
            string K(Material m) => m == null ? "none" : m.name + " (" + string.Join(" ", m.shaderKeywords) + ")";
            int n = 0; foreach (var t in Textures) n++;
            return $"{s_mesh.Count} + {s_world.Count} materials, {n} pictures {s_bytes / 1048576} MB in {s_loadMs} ms | uv {K(s_uv)} | world {K(s_tri)}";
        }

        private static void Sources()
        {
            if (s_plain != null) return;
            var set = Detail.LR2DetailSet.Load();
            Material Find(string name) { if (set != null) foreach (var m in set.materials) if (m != null && m.name == name) return m; return null; }
            s_plain = new Material(Shader.Find("HDRP/Lit")) { name = "LR2 city plain", renderQueue = 2225 };     // the queue of what takes decals, or road marks show through it
            s_tri = Find("M_LR2_TR_WornConcrete");
            s_uv = Find("M_LR2_RS_PalletWood");
            s_pane = Find("M_LR2_Glass_Dirty");
            if (s_uv == null) s_uv = s_tri;
        }

        private static Material Make(string what, bool world, bool cells = true)
        {
            Sources();
            if (what == Shard && s_pane != null)
            {
                var g = new Material(s_pane) { name = "M_City_Shard" };
                // the glass of the old maps is green; what stands in these frames is thin, grey and dirty
                g.SetColor("_BaseColor", new Color(0.30f, 0.33f, 0.32f, 0.07f)); Set(g, "_Smoothness", 0.2f); Set(g, "_SmoothnessRemapMin", 0f); Set(g, "_SmoothnessRemapMax", 0.2f); Set(g, "_CoatMask", 0f); g.SetColor("_TransmittanceColor", new Color(0.86f, 0.9f, 0.89f));
                if (Application.isPlaying) g.hideFlags = HideFlags.DontSave;
                return g;
            }
            var look = Of(what);
            if (world && look.own) { world = false; }
            Texture2D diff = look.file != null ? Load(look.file + "_diff.jpg", 0) : null;
            Texture2D nor = diff != null ? Load(look.file + "_nor.jpg", 1) : null, mask = diff != null ? Load(look.file + "_arm.jpg", 2) : null;
            var from = world ? s_tri : s_uv;
            bool photo = diff != null && nor != null && mask != null && from != null;
            var m = new Material(photo ? from : s_plain) { name = "M_City_" + what + (world ? "_World" : cells ? "" : "_Uv0"), enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            if (!photo)
            {
                m.SetColor("_BaseColor", look.file != null ? look.colour : look.colour);
                Set(m, "_Metallic", look.metal);
                Set(m, "_Smoothness", Mathf.Min(look.smooth, look.file != null ? 0.3f : 1f));
                if (look.glow.maxColorComponent > 0f) { Set(m, "_UseEmissiveIntensity", 0f); m.SetColor("_EmissiveColor", look.glow); }
                return m;
            }
            m.SetTexture("_BaseColorMap", diff);
            m.SetTexture("_NormalMap", nor);
            m.SetTexture("_MaskMap", mask);
            if (look.own) m.SetColor("_BaseColor", Color.white);
            else
            {
                Color mean = s_mean.TryGetValue(diff, out var q) ? q : Color.grey, t = look.colour;
                m.SetColor("_BaseColor", new Color(Ratio(t.r, mean.r), Ratio(t.g, mean.g), Ratio(t.b, mean.b)));
            }
            Set(m, "_NormalScale", look.normal); Set(m, "_Metallic", 1f); Set(m, "_Smoothness", 1f);
            Set(m, "_MetallicRemapMin", 0f); Set(m, "_MetallicRemapMax", 1f);
            Set(m, "_SmoothnessRemapMin", what == "Flood" ? 0.84f : 0f); Set(m, "_SmoothnessRemapMax", look.smooth);      // water: what lies under it does not make it rough
            Set(m, "_AORemapMin", 0f); Set(m, "_AORemapMax", 1f - look.dim);
            Set(m, "_UVBase", world ? 5f : 0f);
            Set(m, "_TexWorldScale", 1f / look.metres);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            Vector2 tiles = Vector2.one * (world ? 1f : 1f / look.metres);
            m.SetTextureScale("_BaseColorMap", tiles);
            m.SetTextureOffset("_BaseColorMap", Vector2.zero);

            Texture2D det = look.dirt == Dirt.None || look.own ? null : Load(world || !cells ? "stain_det.png" : "dirt_det.png", 3);
            if (det != null)
            {
                m.EnableKeyword("_DETAIL_MAP");
                m.SetTexture("_DetailMap", det);
                m.SetTextureOffset("_DetailMap", Vector2.zero);
                Set(m, "_LinkDetailsWithBase", 0f);
                Set(m, "_DetailAlbedoScale", what.StartsWith("Plaster") || what.StartsWith("Paper") ? 0.75f : !cells || world ? 1.3f : 2f);
                Set(m, "_DetailNormalScale", !cells || world ? 0f : 1f);
                Set(m, "_DetailSmoothnessScale", !cells || world ? 0.8f : 1f);
                Set(m, "_UVDetail", !cells || world ? 0f : 1f);
                if (m.HasProperty("_UVDetailsMappingMask")) m.SetColor("_UVDetailsMappingMask", !cells || world ? new Color(1f, 0f, 0f, 0f) : new Color(0f, 1f, 0f, 0f));
                m.SetTextureScale("_DetailMap", Vector2.one * (world ? look.metres / 8.3f : !cells ? 1f / 8.3f : 1f));
            }
            else m.DisableKeyword("_DETAIL_MAP");
            if (look.emit)
            {
                var emi = Load(look.file + "_emi.jpg", 0);
                if (emi != null)
                {
                    m.EnableKeyword("_EMISSIVE_COLOR_MAP");
                    m.SetTexture("_EmissiveColorMap", emi);
                    m.SetTextureScale("_EmissiveColorMap", tiles);
                    Set(m, "_UseEmissiveIntensity", 0f);
                    Set(m, "_UVEmissive", 0f);
                    if (m.HasProperty("_UVMappingMaskEmissive")) m.SetColor("_UVMappingMaskEmissive", new Color(1f, 0f, 0f, 0f));
                    m.SetColor("_EmissiveColor", look.glow);
                }
            }
            return m;
        }

        private static float Ratio(float want, float have) =>
            Mathf.LinearToGammaSpace(Mathf.Clamp(Mathf.GammaToLinearSpace(want) / Mathf.Max(0.02f, Mathf.GammaToLinearSpace(have)), 0f, 1.8f));
        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

        /// <summary>A picture, compressed on the way in. kind 0: colour, 1: OpenGL normal, 2: occlusion/roughness/metal to HDRP's mask, 3: detail map as it
        /// is. The compressed bytes are kept in the temporary folder, so that only the first run after a change pays for the packing.</summary>
        private static Texture2D Load(string file, int kind)
        {
            if (s_tex.TryGetValue(file, out var had)) return had;
            s_tex[file] = null;
            string dir = Folder ?? LR2RunFlags.Text("-lr2CityTex", ""), path = Path.Combine(dir, file);
            if (dir.Length == 0 || !File.Exists(path)) return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool linear = kind != 0;
            Texture2D t = null;
            Color mean = Color.grey;
            string keep = Path.Combine(Application.temporaryCachePath, "city_" + Path.GetFileNameWithoutExtension(file) + "_" + File.GetLastWriteTimeUtc(path).Ticks.ToString("x") + "_2.raw");
            try
            {
                if (File.Exists(keep))
                {
                    var all = File.ReadAllBytes(keep);
                    int w = BitConverter.ToInt32(all, 0), h = BitConverter.ToInt32(all, 4);
                    mean = new Color(BitConverter.ToSingle(all, 8), BitConverter.ToSingle(all, 12), BitConverter.ToSingle(all, 16));
                    var fmt = (TextureFormat)BitConverter.ToInt32(all, 20);
                    t = new Texture2D(w, h, fmt, true, linear);
                    var raw = t.GetRawTextureData<byte>();
                    if (raw.Length == all.Length - 24) Unity.Collections.NativeArray<byte>.Copy(all, 24, raw, 0, raw.Length);
                    else { Object.DestroyImmediate(t); t = null; }
                }
            }
            catch (Exception e) { Debug.LogWarning("[LR2] CITY kept picture not read: " + e.Message); t = null; }
            if (t == null)
            {
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
                src.LoadImage(File.ReadAllBytes(path), false);
                var px = src.GetPixels32();
                int w = src.width, h = src.height;
                Object.DestroyImmediate(src);
                if (kind == 2) for (int i = 0; i < px.Length; i++) { var p = px[i]; px[i] = new Color32(p.b, p.r, 255, (byte)(255 - p.g)); }
                // as HDRP unpacks it: x from alpha times red, y from green
                else if (kind == 1) for (int i = 0; i < px.Length; i++) { var p = px[i]; px[i] = new Color32(255, p.g, 255, p.r); }
                else if (kind == 0)
                {
                    double r = 0, g = 0, b = 0;
                    foreach (var p in px) { r += p.r; g += p.g; b += p.b; }
                    mean = new Color((float)(r / (255.0 * px.Length)), (float)(g / (255.0 * px.Length)), (float)(b / (255.0 * px.Length)));
                }
                t = new Texture2D(w, h, kind == 0 ? TextureFormat.RGB24 : TextureFormat.RGBA32, true, linear);
                t.SetPixels32(px);
                t.Apply(true, false);
                t.Compress(true);
                try
                {
                    using (var f = new BinaryWriter(File.Create(keep)))
                    {
                        f.Write(w); f.Write(h); f.Write(mean.r); f.Write(mean.g); f.Write(mean.b); f.Write((int)t.format);
                        f.Write(t.GetRawTextureData());
                    }
                }
                catch (Exception e) { Debug.LogWarning("[LR2] CITY picture not kept: " + e.Message); }
            }
            t.name = "city " + Path.GetFileNameWithoutExtension(file);
            t.anisoLevel = 8;
            t.wrapMode = TextureWrapMode.Repeat;
            t.Apply(false, !(Folder != null) && Application.isPlaying);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            if (kind == 0) s_mean[t] = mean;
            s_bytes += (long)(t.width * t.height * (t.format == TextureFormat.DXT1 ? 0.5f : 1f) * 1.333f);
            s_loadMs += clock.ElapsedMilliseconds;
            return s_tex[file] = t;
        }
    }
}
