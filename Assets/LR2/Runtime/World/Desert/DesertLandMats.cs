using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Materials of the land: cloned from the desert's own Lit materials, with pictures painted here.</summary>
    public static class DesertLandMats
    {
        private static readonly List<Object> s_made = new List<Object>();
        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>();

        public static void Forget()
        {
            foreach (var o in s_made) if (o != null) Object.Destroy(o);
            s_made.Clear(); s_mats.Clear();
        }

        public static Texture2D Upload(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = "land_" + name, wrapMode = wrap, anisoLevel = 8 };
            t.SetPixels32(px);
            t.Apply(true, false);
            t.Apply(false, true);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            s_made.Add(t);
            return t;
        }

        public static Texture2D Flat(float smooth)
        {
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(0, 255, 255, (byte)(smooth * 255f));
            return Upload("flat", 4, 4, px, true, TextureWrapMode.Repeat);
        }

        private static Material Clone(Material from, string name)
        {
            var m = new Material(from) { name = "M_DesertLand_" + name };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            s_made.Add(m);
            return m;
        }

        /// <summary>A material that shows these pictures as the mesh's own coordinates say.</summary>
        public static Material Painted(string name, Texture2D albedo, Texture2D normal, Texture2D mask, float metal = 0f)
        {
            var m = Clone(DesertMaterials.Get(DesertMat.SandPacked), name);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", albedo);
            m.SetTextureScale("_BaseColorMap", Vector2.one);
            m.SetTexture("_NormalMap", normal);
            m.SetTexture("_MaskMap", mask);
            Set(m, "_NormalScale", 1f);
            Set(m, "_Metallic", metal);
            Set(m, "_MetallicRemapMax", Mathf.Max(0.05f, metal));
            Set(m, "_Smoothness", 1f);
            Set(m, "_SmoothnessRemapMin", 0f);
            Set(m, "_SmoothnessRemapMax", 0.25f);
            Set(m, "_MaterialID", 4f);
            m.EnableKeyword("_MATERIAL_FEATURE_SPECULAR_COLOR");
            if (m.HasProperty("_SpecularColor")) m.SetColor("_SpecularColor", new Color(0.009f, 0.008f, 0.007f));
            Set(m, "_UVBase", 0f);
            m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); m.EnableKeyword("_MASKMAP");
            return m;
        }

        public static void Detail(Material m, Texture2D grain, Vector2 tiles)
        {
            m.EnableKeyword("_DETAIL_MAP");
            m.SetTexture("_DetailMap", grain);
            m.SetTextureScale("_DetailMap", tiles);
            Set(m, "_LinkDetailsWithBase", 1f);
            Set(m, "_UVDetail", 0f);
            if (m.HasProperty("_UVDetailsMappingMask")) m.SetColor("_UVDetailsMappingMask", new Color(1f, 0f, 0f, 0f));
            Set(m, "_DetailAlbedoScale", 0.5f);
            Set(m, "_DetailNormalScale", 0.4f);
            Set(m, "_DetailSmoothnessScale", 0f);
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

        private struct Px { public float r, g, b, h, s, ao; }

        private static Baked Paint(int w, int h, System.Func<float, float, Px> at, float bump, float metres)
        {
            var col = new Color32[w * h]; var hs = new float[w * h]; var mask = new Color32[w * h]; var nm = new Color32[w * h];
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    var p = at((x + 0.5f) / w, (y + 0.5f) / h);
                    int i = y * w + x;
                    col[i] = new Color32((byte)Mathf.Clamp(p.r, 0f, 255f), (byte)Mathf.Clamp(p.g, 0f, 255f), (byte)Mathf.Clamp(p.b, 0f, 255f), 255);
                    hs[i] = p.h;
                    mask[i] = new Color32(0, (byte)(Mathf.Clamp01(p.ao) * 255f), 255, (byte)(Mathf.Clamp01(p.s) * 255f));
                }
            });
            float k2 = bump * w / (2f * metres);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (hs[y * w + (x + 1) % w] - hs[y * w + (x + w - 1) % w]) * k2;
                    float dy = (hs[(y + 1) % h * w + x] - hs[(y + h - 1) % h * w + x]) * k2;
                    float inv = 1f / Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    nm[y * w + x] = new Color32(255, (byte)((-dy * inv * 0.5f + 0.5f) * 255f), 255, (byte)((-dx * inv * 0.5f + 0.5f) * 255f));
                }
            return new Baked { w = w, h = h, col = col, nm = nm, mask = mask };
        }

        private sealed class Baked { public int w, h; public Color32[] col, nm, mask; }
        private static readonly Dictionary<string, Task<Baked>> s_early = new Dictionary<string, Task<Baked>>();

        /// <summary>Paints the pictures beside the building of the map; each is taken up when its material is first asked for.</summary>
        public static void Prepaint()
        {
            s_early.Clear();
            foreach (var (name, paint) in new (string, System.Func<Baked>)[] { ("rock", PixRock), ("concrete", PixConcrete), ("adobe_brick", () => PixAdobe(false)),
                ("adobe_plaster", () => PixAdobe(true)), ("road", PixRoad), ("strata", PixStrata) })
                s_early[name] = Task.Run(paint);
        }

        public static void Abort() { s_early.Clear(); s_fill.Clear(); }

        private static readonly List<(Texture2D a, Texture2D n, Texture2D k, Task<Baked> paint)> s_fill = new List<(Texture2D, Texture2D, Texture2D, Task<Baked>)>();

        /// <summary>The painted pictures go into their textures at the very end, so the build does not wait for them.</summary>
        public static void FillIn()
        {
            foreach (var (a, n, k, paint) in s_fill)
            {
                var p = paint.Result;
                Fill(a, p.col); Fill(n, p.nm); Fill(k, p.mask);
            }
            s_fill.Clear();
        }

        private static void Fill(Texture2D t, Color32[] px)
        {
            if (t == null) return;
            t.SetPixels32(px);
            t.Apply(true, true);
        }

        private static Texture2D Empty(string name, int w, int h, bool linear)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = "land_" + name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            s_made.Add(t);
            return t;
        }

        private static void Bake(string name, int w, int h, System.Func<Baked> paint, out Texture2D a, out Texture2D n, out Texture2D k)
        {
            if (s_early.TryGetValue(name, out var early))
            {
                s_early.Remove(name);
                a = Empty(name + "_a", w, h, false); n = Empty(name + "_n", w, h, true); k = Empty(name + "_m", w, h, true);
                s_fill.Add((a, n, k, early));
                return;
            }
            var p = paint();
            a = Upload(name + "_a", p.w, p.h, p.col, false, TextureWrapMode.Repeat);
            n = Upload(name + "_n", p.w, p.h, p.nm, true, TextureWrapMode.Repeat);
            k = Upload(name + "_m", p.w, p.h, p.mask, true, TextureWrapMode.Repeat);
        }

        private static Baked PixRock() => Paint(512, 512, (u, v) =>
            {
                float warp = LandNoise.Tile(u, v, 4, 90) * 1.6f + LandNoise.Tile(u, v, 13, 91) * 0.5f;
                float y = v * 11f + warp;
                int bed = Mathf.FloorToInt(y);
                float f = y - bed, tone = LandNoise.Hash(((bed % 11) + 11) % 11, 1, 92);
                float grain = LandNoise.Tile(u, v, 128, 93) - 0.5f, blot = LandNoise.Tile(u, v, 9, 94) - 0.5f, pit = LandNoise.Tile(u, v, 48, 95);
                LandNoise.Cells(u * 7f + warp * 0.4f, v * 7f, 96, out float f1, out float f2, out float id);
                float crack = LandNoise.Step(0.07f, 0.01f, f2 - f1) * LandNoise.Step(0.35f, 0.6f, LandNoise.Tile(u, v, 5, 97));
                float k = 1f + grain * 0.22f + blot * 0.28f - crack * 0.45f - LandNoise.Step(0.12f, 0f, f) * 0.22f;
                return new Px
                {
                    r = (150f + 46f * tone) * k, g = (114f + 36f * tone) * k, b = (82f + 26f * tone) * k,
                    h = LandNoise.Step(0f, 0.22f, f) * (0.03f + 0.03f * tone) + blot * 0.05f + grain * 0.012f - crack * 0.04f - LandNoise.Step(0.7f, 0.85f, pit) * 0.015f,
                    s = 0.09f, ao = 1f - crack * 0.5f - LandNoise.Step(0.15f, 0f, f) * 0.25f
                };
            }, 1.6f, 3.2f);
        private static Baked PixConcrete() => Paint(256, 256, (u, v) =>
            {
                float grain = LandNoise.Tile(u, v, 110, 101) - 0.5f, blot = LandNoise.Tile(u, v, 6, 102) - 0.5f;
                float run = LandNoise.Step(0.45f, 0.8f, LandNoise.Tile(u, v * 0.12f, 34, 103)) * LandNoise.Tile(u, v, 3, 104);
                float spall = LandNoise.Step(0.70f, 0.76f, LandNoise.Tile(u, v, 14, 105) * 0.7f + LandNoise.Tile(u, v, 40, 106) * 0.3f);
                float line = LandNoise.Step(0.012f, 0.003f, Mathf.Abs(Mathf.Repeat(v * 4f, 1f) - 0.5f) * 0.25f);
                float k = 1f + grain * 0.18f + blot * 0.24f - run * 0.28f - line * 0.2f;
                float r = 164f * k, g = 150f * k, b = 130f * k;
                if (spall > 0f) { r = Mathf.Lerp(r, 120f + grain * 90f, spall); g = Mathf.Lerp(g, 104f + grain * 80f, spall); b = Mathf.Lerp(b, 88f + grain * 60f, spall); }
                return new Px { r = r, g = g, b = b, h = grain * 0.008f - spall * 0.03f - line * 0.01f + blot * 0.01f, s = 0.14f - spall * 0.08f, ao = 1f - spall * 0.25f - line * 0.3f };
            }, 1f, 2.6f);
        private static Baked PixAdobe(bool plaster) => Paint(384, 384, (u, v) =>
            {
                float grain = LandNoise.Tile(u, v, 120, 171) - 0.5f, blot = LandNoise.Tile(u, v, 5, 172) - 0.5f, straw = LandNoise.Tile(u, v * 0.25f, 90, 173) - 0.5f;
                // 20 courses of bricks on 2.4 m
                float row = v * 20f + (LandNoise.Tile(u, v, 17, 174) - 0.5f) * 0.3f;
                int r = Mathf.FloorToInt(row);
                float col = u * 8f + (r & 1) * 0.5f + (LandNoise.Tile(u, v, 23, 175) - 0.5f) * 0.16f;
                int q = Mathf.FloorToInt(col);
                float tone = LandNoise.Hash(((q % 8) + 8) % 8, ((r % 20) + 20) % 20, 176);
                float joint = Mathf.Max(LandNoise.Step(0.16f, 0.04f, Mathf.Min(row - r, 1f - (row - r))), LandNoise.Step(0.07f, 0.02f, Mathf.Min(col - q, 1f - (col - q))));
                float bare = plaster ? LandNoise.Step(0.62f, 0.66f, LandNoise.Tile(u, v, 4, 177) * 0.7f + LandNoise.Tile(u, v, 19, 178) * 0.3f) : 1f;
                LandNoise.Cells(u * 5f + blot, v * 5f, 179, out float f1, out float f2, out _);
                float crack = plaster ? LandNoise.Step(0.025f, 0.004f, f2 - f1) * LandNoise.Step(0.52f, 0.75f, LandNoise.Tile(u, v, 6, 180)) : 0f;
                float k = 1f + grain * 0.2f + blot * 0.22f + straw * 0.12f;
                float br = (150f + 32f * tone) * k, bg = (122f + 27f * tone) * k, bb = (94f + 21f * tone) * k;
                br = Mathf.Lerp(br, 176f * k, joint * 0.45f); bg = Mathf.Lerp(bg, 150f * k, joint * 0.45f); bb = Mathf.Lerp(bb, 120f * k, joint * 0.45f);
                float pr = 178f * k, pg = 156f * k, pb = 127f * k, cr = 1f - crack * 0.25f;
                return new Px
                {
                    r = Mathf.Lerp(pr * cr, br, bare), g = Mathf.Lerp(pg * cr, bg, bare), b = Mathf.Lerp(pb * cr, bb, bare),
                    h = Mathf.Lerp(0.02f + blot * 0.02f - crack * 0.012f, -joint * 0.02f + tone * 0.006f, bare) + grain * 0.006f, s = 0.03f,
                    ao = 1f - joint * bare * 0.3f - crack * 0.3f
                };
            }, 1f, 2.4f);
        private static Baked PixRoad() => Paint(384, 768, (u, v) =>
            {
                float grain = LandNoise.Tile(u, v * 2f, 140, 111) - 0.5f, blot = LandNoise.Tile(u, v * 2f, 7, 112) - 0.5f;
                LandNoise.Cells(u * 16f + LandNoise.Tile(u, v, 24, 113), v * 32f, 114, out float f1, out float f2, out _);
                float crack = LandNoise.Step(0.06f, 0.012f, f2 - f1) * LandNoise.Step(0.5f, 0.75f, LandNoise.Tile(u, v, 5, 115)) * 0.6f;
                float x = u * 7.2f;
                float wheel = Mathf.Max(Mathf.Max(LandNoise.Step(0.45f, 0.1f, Mathf.Abs(x - 1.2f)), LandNoise.Step(0.45f, 0.1f, Mathf.Abs(x - 2.9f))),
                    Mathf.Max(LandNoise.Step(0.45f, 0.1f, Mathf.Abs(x - 4.3f)), LandNoise.Step(0.45f, 0.1f, Mathf.Abs(x - 6f))));
                float hole = LandNoise.Step(0.74f, 0.80f, LandNoise.Tile(u, v, 9, 116) * 0.75f + LandNoise.Tile(u, v, 30, 117) * 0.25f);
                float edge = Mathf.Min(x, 7.2f - x);
                float sand = LandNoise.Step(0.9f, 0.2f, edge + (LandNoise.Tile(u, v, 16, 118) - 0.5f) * 1.8f);
                sand = Mathf.Max(sand, LandNoise.Step(0.62f, 0.78f, LandNoise.Tile(u * 0.6f, v, 8, 119)) * 0.85f);
                float k = 1f + grain * 0.35f + blot * 0.22f - wheel * 0.12f - crack * 0.4f;
                float r = 84f * k, g = 75f * k, b = 65f * k;
                if (hole > 0f) { r = Mathf.Lerp(r, 132f + grain * 110f, hole); g = Mathf.Lerp(g, 108f + grain * 90f, hole); b = Mathf.Lerp(b, 82f + grain * 70f, hole); }
                r = Mathf.Lerp(r, 172f + grain * 50f, sand); g = Mathf.Lerp(g, 140f + grain * 40f, sand); b = Mathf.Lerp(b, 101f + grain * 30f, sand);
                return new Px { r = r, g = g, b = b, h = (grain * 0.01f - crack * 0.015f - hole * 0.04f) * (1f - sand) + sand * 0.012f, s = 0.2f * (1f - sand) + wheel * 0.08f, ao = 1f - crack * 0.4f - hole * 0.2f };
            }, 0.9f, 7.2f);
        private static Baked PixStrata() => Paint(512, 512, (u, v) =>
            {
                // beds of uneven thickness that wander, and no evenly spaced columns: from far off those read as brickwork
                float warp = LandNoise.Tile(u, v, 5, 121) * 2.2f + LandNoise.Tile(u, v, 17, 127) * 0.8f;
                float y = v * 22f + warp;
                int bed = Mathf.FloorToInt(y);
                float f = y - bed, tone = LandNoise.Hash(bed, 2, 122), hard = LandNoise.Hash(bed, 7, 123);
                float gully = LandNoise.Tile(u + LandNoise.Tile(u, v, 7, 128) * 0.07f, v * 0.15f, 23, 124), fine = LandNoise.Tile(u, v, 90, 125) - 0.5f, blot = LandNoise.Tile(u, v, 11, 126) - 0.5f;
                float k = 1f + fine * 0.18f + blot * 0.3f - LandNoise.Step(0.6f, 0.9f, gully) * 0.07f - LandNoise.Step(0.16f, 0f, f) * 0.1f;
                return new Px
                {
                    r = (134f + 56f * tone) * k, g = (102f + 48f * tone) * k, b = (80f + 40f * tone) * k,
                    h = hard * LandNoise.Step(0f, 0.3f, f) * 0.6f - LandNoise.Step(0.6f, 0.9f, gully) * 0.4f + blot * 0.5f + fine * 0.2f, s = 0.05f, ao = 1f - LandNoise.Step(0.2f, 0f, f) * 0.2f
                };
            }, 1f, 60f);

        /// <summary>Layered sandstone laid on from three sides in world space, so the beds run level over every rock.</summary>
        public static Material Rock(DesertContext c, bool dark = false)
        {
            string key = dark ? "rock_dark" : "rock";
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            if (dark)
            {
                var d = Clone(Rock(c), key);   // one set of pictures for both
                d.SetColor("_BaseColor", new Color(0.70f, 0.62f, 0.56f));
                return s_mats[key] = d;
            }
            Bake("rock", 512, 512, PixRock, out var a, out var n, out var mk);
            var m = Clone(DesertMaterials.World(DesertMat.Sandstone), key);
            Tri(m, a, n, mk, 3.2f);
            return s_mats[key] = m;
        }

        /// <summary>Old cast concrete: stains run down, form lines, spalls.</summary>
        public static Material Concrete(DesertContext c)
        {
            if (s_mats.TryGetValue("concrete", out var had) && had != null) return had;
            Bake("concrete", 256, 256, PixConcrete, out var a, out var n, out var mk);
            var m = Clone(DesertMaterials.World(DesertMat.Concrete), "concrete");
            Tri(m, a, n, mk, 2.6f);
            return s_mats["concrete"] = m;
        }

        /// <summary>Mud brick in courses (plaster false) or old mud plaster with cracks where brick shows through (true).</summary>
        public static Material Adobe(DesertContext c, bool plaster)
        {
            string key = plaster ? "adobe_plaster" : "adobe_brick";
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            Bake(key, 384, 384, () => PixAdobe(plaster), out var a, out var n, out var mk);
            var m = Clone(DesertMaterials.World(DesertMat.AdobeWall), key);
            Tri(m, a, n, mk, 2.4f);
            return s_mats[key] = m;
        }

        /// <summary>Two more coats for the old quarters, so neighbours differ.</summary>
        public static Material AdobeTint(DesertContext c, bool pale)
        {
            string key = pale ? "adobe_pale" : "adobe_rose";
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            var m = Clone(Adobe(c, true), key);
            m.SetColor("_BaseColor", pale ? new Color(1f, 0.97f, 0.86f) : new Color(0.80f, 0.66f, 0.60f));
            return s_mats[key] = m;
        }

        private static void Tri(Material m, Texture2D a, Texture2D n, Texture2D mk, float metres)
        {
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", a);
            m.SetTexture("_NormalMap", n);
            m.SetTexture("_MaskMap", mk);
            Set(m, "_NormalScale", 1f);
            Set(m, "_Smoothness", 1f);
            Set(m, "_SmoothnessRemapMin", 0f);
            Set(m, "_SmoothnessRemapMax", 1f);
            Set(m, "_TexWorldScale", 1f / metres);
        }

        /// <summary>One picture across the whole width of the road, 14.4 m long: wheel paths, cracks, holes, sand blown over the edges.</summary>
        public static Material Road(DesertContext c)
        {
            if (s_mats.TryGetValue("road", out var had) && had != null) return had;
            Bake("road", 384, 768, PixRoad, out var a, out var n, out var mk);
            var m = Painted("road", a, n, mk);
            return s_mats["road"] = m;
        }

        /// <summary>Banded cliff rock for mesas: across repeats every 60 m, up the picture is 80 m of height.</summary>
        public static Material Strata(DesertContext c)
        {
            if (s_mats.TryGetValue("strata", out var had) && had != null) return had;
            Bake("strata", 512, 512, PixStrata, out var a, out var n, out var mk);
            var m = Painted("strata", a, n, mk);
            return s_mats["strata"] = m;
        }

        /// <summary>The dead black inside a house or a pit: no shine at all.</summary>
        public static Material Black(DesertContext c)
        {
            if (s_mats.TryGetValue("black", out var had) && had != null) return had;
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(18, 13, 9, 255);
            var m = Painted("black", Upload("black_a", 4, 4, px, false, TextureWrapMode.Repeat), null, Flat(0f));
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_NORMALMAP_TANGENT_SPACE");
            return s_mats["black"] = m;
        }

        /// <summary>The strata of the mesas in three tones, so no two neighbours are alike.</summary>
        public static Material StrataTint(DesertContext c, int which)
        {
            if (which == 0) return Strata(c);
            string key = "strata" + which;
            if (s_mats.TryGetValue(key, out var had) && had != null) return had;
            var m = Clone(Strata(c), key);
            m.SetColor("_BaseColor", which == 1 ? new Color(0.80f, 0.70f, 0.66f) : new Color(0.84f, 0.74f, 0.62f));
            return s_mats[key] = m;
        }

        /// <summary>Glowing gas of a flare stack.</summary>
        public static Material Flame(DesertContext c)
        {
            if (s_mats.TryGetValue("flame", out var had) && had != null) return had;
            var m = Clone(c.Mat(DesertMat.LampWarm), "flame");
            m.SetColor("_EmissiveColor", new Color(1f, 0.46f, 0.12f) * 9000f);
            return s_mats["flame"] = m;
        }
    }
}
