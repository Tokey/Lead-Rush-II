using System.Collections.Generic;
using LR2.World.Detail;
using UnityEngine;
using Object = UnityEngine.Object;
using Canvas = LR2.World.Jungle.JungleLandCanvas;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The land materials, cloned from materials the build already has (so no shader variant is missing): tiled ground
    /// and rock from HDRP/Lit, water and foam from the dirty glass, soft marks from the blast crater decal.
    /// Their names start with M_JLand: the weather leaves them alone, their wetness is painted in.
    /// </summary>
    public static class JungleLandMaterials
    {
        private static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>();
        private static Material s_uv, s_tri, s_glass;

        public static void Forget()
        {
            if (Application.isPlaying) foreach (var m in s_mats.Values) if (m != null) Object.Destroy(m);
            s_mats.Clear();
            s_uv = s_tri = s_glass = null;
            s_rock = null;
            s_rockCanvas = null;
            Canvas.Forget();
        }

        private static void Templates()
        {
            if (s_uv != null) return;
            var set = LR2DetailSet.Load();
            if (set != null)
                foreach (var m in set.materials)
                {
                    if (m == null) continue;
                    if (m.name == "M_LR2_RS_PalletWood") s_uv = m;
                    if (m.name == "M_LR2_TR_WornConcrete") s_tri = m;
                    if (m.name == "M_LR2_Glass_Dirty") s_glass = m;
                }
            if (s_uv == null) s_uv = new Material(Shader.Find("HDRP/Lit"));
            if (s_tri == null) s_tri = s_uv;
        }

        private static void F(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
        private static void T(Material m, string p, Texture t) { if (m.HasProperty(p)) m.SetTexture(p, t); }

        private static Material Lit(string name, Texture2D d, Texture2D n, Texture2D mask, float metres, bool world, float normal)
        {
            var m = new Material(world ? s_tri : s_uv) { name = "M_JLand_" + name, enableInstancing = true };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            T(m, "_BaseColorMap", d); T(m, "_NormalMap", n); T(m, "_MaskMap", mask);
            m.SetColor("_BaseColor", Color.white);
            F(m, "_NormalScale", normal); F(m, "_Metallic", 0f); F(m, "_Smoothness", 1f);
            F(m, "_MetallicRemapMin", 0f); F(m, "_MetallicRemapMax", 0f);
            F(m, "_SmoothnessRemapMin", 0f); F(m, "_SmoothnessRemapMax", 1f);
            F(m, "_AORemapMin", 0f); F(m, "_AORemapMax", 1f);
            F(m, "_UVBase", world ? 5f : 0f);
            F(m, "_TexWorldScale", 1f / metres);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            m.SetTextureScale("_BaseColorMap", Vector2.one * (world ? 1f : 1f / metres));
            m.SetTextureOffset("_BaseColorMap", Vector2.zero);
            m.DisableKeyword("_DETAIL_MAP");
            T(m, "_DetailMap", null);
            return m;
        }

        /// <summary>Large soft patches of light, dark and damp over a tiled ground, so that it does not repeat.</summary>
        private static void Macro(Material m, float metres)
        {
            if (!s_mats.TryGetValue("macro", out var holder))
            {
                Color32[] Patches()
                {
                    var c = new Canvas(512, 512).Fill((u, v) =>
                    {
                        float light = Mathf.Clamp01(0.5f + (Canvas.Fbm(u, v, 4, 5, 901) - 0.5f) * 1.5f);
                        float damp = Mathf.Clamp01(0.5f + (Canvas.Fbm(u, v, 5, 4, 933) - 0.55f) * 1.9f);
                        return (new Color(light, 0.5f, damp, 0.5f), 0f);
                    });
                    var px = new Color32[512 * 512];
                    for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)(c.r[i] * 255f), 128, (byte)(c.b[i] * 255f), 128);
                    return px;
                }
                holder = new Material(s_uv) { name = "M_JLand_macro_holder" };
                holder.SetTexture("_DetailMap", Canvas.Make("macro", Patches, true, false));
                s_mats["macro"] = holder;
            }
            if (!m.HasProperty("_DetailMap")) return;
            m.SetTexture("_DetailMap", holder.GetTexture("_DetailMap"));
            m.SetTextureScale("_DetailMap", Vector2.one / metres);
            F(m, "_LinkDetailsWithBase", 0f); F(m, "_UVDetail", 0f);
            if (m.HasProperty("_UVDetailsMappingMask")) m.SetColor("_UVDetailsMappingMask", new Color(1f, 0f, 0f, 0f));
            F(m, "_DetailAlbedoScale", 0.85f); F(m, "_DetailSmoothnessScale", 0.8f); F(m, "_DetailNormalScale", 0f);
            m.EnableKeyword("_DETAIL_MAP");
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        private static readonly Color[] DeadLeaves = { C(96, 66, 36), C(118, 88, 44), C(72, 50, 30), C(84, 76, 34), C(56, 68, 28), C(132, 108, 62), C(60, 42, 28) };
        private static readonly Color[] Pebbles = { C(112, 106, 94), C(88, 82, 72), C(134, 124, 104), C(70, 68, 62), C(108, 90, 68) };

        /// <summary>Forest floor: dark earth with a few stones, twigs and fallen leaves.</summary>
        public static Material Floor => Get("floor", () =>
        {
            var c = Canvas.Take("floor", PaintFloor);
            var m = Lit("floor", c.Albedo("floor_d"), c.Normal("floor_n", 3.2f), c.Mask("floor_m", 0.27f, 0.1f), 3.1f, false, 1.25f);
            Macro(m, 23f);
            return m;
        });

        /// <summary>Wet clay of the river banks.</summary>
        public static Material Bank => Get("bank", () =>
        {
            var c = Canvas.Take("bank", PaintBank);
            var m = Lit("bank", c.Albedo("bank_d"), c.Normal("bank_n", 4f), c.Mask("bank_m", 0.34f, 0.12f), 2.4f, false, 1.2f);
            Macro(m, 13f);
            return m;
        });

        /// <summary>River bed: rounded stones in silt, seen through the water at the fords.</summary>
        public static Material Bed => Get("bed", () =>
        {
            var c = Canvas.Take("bed", PaintBed);
            return Lit("bed", c.Albedo("bed_d"), c.Normal("bed_n", 4.5f), c.Mask("bed_m", 0.35f, 0.5f), 2.6f, false, 1.1f);
        });

        /// <summary>The deep channel: dark brown silt, so that the river looks deep and muddy there.</summary>
        public static Material Silt => Get("silt", () =>
        {
            var c = Canvas.Take("silt", PaintSilt);
            return Lit("silt", c.Albedo("silt_d"), c.Normal("silt_n", 2f), c.Mask("silt_m", 0.2f, 0.3f), 3f, false, 0.7f);
        });

        /// <summary>Weathered limestone and river rock: pale grey with dark streaks, cracks and lichen. Triplanar.</summary>
        public static Material Rock(bool world) => Get(world ? "rockW" : "rock", () =>
        {
            var c = RockCanvas();
            return Lit(world ? "rockW" : "rock", RockTex(c, 0), RockTex(c, 1), RockTex(c, 2), 2.3f, world, 1.25f);
        });

        private static Texture2D[] s_rock;
        private static Canvas s_rockCanvas;
        private static Canvas RockCanvas()
        {
            if (s_rockCanvas != null && s_rock != null && s_rock[0] != null) return s_rockCanvas;
            s_rock = new Texture2D[3];
            return s_rockCanvas = Canvas.Take("rock", PaintRock);
        }

        private static Canvas PaintRock()
        {
            return new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 5, 6, 91), pits = Canvas.Fbm(u, v, 40, 3, 93), grain = Canvas.Noise(u, v, 230, 230, 94), big = Canvas.Fbm(u, v, 3, 3, 95);
                float warp = Canvas.Fbm(u, v, 6, 3, 97);
                float crack = 1f - Mathf.Clamp01(Mathf.Abs(Canvas.Noise(u + warp * 0.22f, v + n * 0.22f, 6, 6, 99) - 0.5f) * 22f);
                var col = Color.Lerp(C(48, 46, 39), C(112, 106, 90), Mathf.Clamp01((n - 0.3f) * 2.1f));
                col = Color.Lerp(col, C(44, 42, 34), Mathf.Clamp01((big - 0.52f) * 3.5f));
                col = Color.Lerp(col, C(70, 82, 38), Mathf.Clamp01((Canvas.Fbm(u, v, 9, 4, 101) - 0.6f) * 5f) * 0.85f);
                col *= 0.62f + 0.5f * pits + 0.34f * grain;
                float broke = Mathf.Clamp01((Canvas.Fbm(u, v, 7, 3, 103) - 0.52f) * 5f);
                crack *= broke;
                col *= 1f - 0.62f * crack;
                col.a = 1f;
                // creases with sharp floors and a fine grain: round dents of plain noise looked like a golf ball
                float crease = Mathf.Abs(Canvas.Fbm(u, v, 8, 4, 105) - 0.5f) * 3.2f;
                return (col * (0.84f + 0.3f * Mathf.Clamp01(crease)), 0.42f + 0.10f * big + 0.16f * Mathf.Clamp01(crease) + 0.13f * grain - 0.34f * crack);
            });
        }

        private static Texture2D RockTex(Canvas c, int which)
        {
            if (s_rock[which] == null)
                s_rock[which] = which == 0 ? c.Albedo("rock_d") : which == 1 ? c.Normal("rock_n", 6f) : c.Mask("rock_m", 0.34f, 0.18f);
            return s_rock[which];
        }

        /// <summary>Bleached driftwood and washed-out roots: long grain, splits, silt in them.</summary>
        public static Material Wood => Get("wood", () =>
        {
            var c = Canvas.Take("wood", PaintWood);
            return Lit("wood", c.Albedo("wood_d"), c.Normal("wood_n", 5f), c.Mask("wood_m", 0.14f, 0.24f), 1.1f, false, 1.2f);
        });

        private static Canvas PaintWood()
        {
            return new Canvas(256, 256).Fill((u, v) =>
            {
                float warp = Canvas.Fbm(u, v, 4, 3, 161);
                float grain = Canvas.Noise(u + warp * 0.18f, v, 34, 3, 163), fine = Canvas.Noise(u + warp * 0.12f, v, 96, 9, 165), n = Canvas.Fbm(u, v, 6, 4, 167);
                var col = Color.Lerp(C(52, 40, 28), C(122, 106, 84), Mathf.Clamp01((grain * 0.6f + n * 0.7f - 0.35f) * 1.7f)) * (0.8f + 0.4f * fine);
                col *= 1f - 0.5f * Mathf.Clamp01((0.3f - grain) * 5f);
                col.a = 1f;
                return (col, grain * 0.7f + fine * 0.3f);
            });
        }

        /// <summary>What floats on the river: the wood's picture, yellowed.</summary>
        public static Material Drift => Get("drift", () =>
        {
            var w = Wood;
            var m = new Material(w) { name = "M_JLand_drift", hideFlags = w.hideFlags };
            m.SetColor("_BaseColor", new Color(1f, 0.86f, 0.42f));
            return m;
        });

        /// <summary>Thick moss, for the tops of rocks.</summary>
        public static Material Moss => Get("moss", () =>
        {
            var c = Canvas.Take("moss", PaintMoss);
            return Lit("moss", c.Albedo("moss_d"), c.Normal("moss_n", 3f), c.Mask("moss_m", 0.1f, 0.25f), 1.3f, true, 1f);
        });

        /// <summary>The cliffs of the hills: limestone beds with ledges and dark water streaks.</summary>
        public static Material Cliff => Get("cliff", () =>
        {
            var c = Canvas.Take("cliff", PaintCliff);
            // mapped from the world's three sides: nothing to smear on the slopes, whichever way a face turns
            var rock = Lit("cliff", c.Albedo("cliff_d"), c.Normal("cliff_n", 6f), c.Mask("cliff_m", 0.02f, 0.05f), 15f, true, 1.1f);
            // wet stone under a forest: seen through the mist anything lighter stood there like a white sheet
            rock.SetColor("_BaseColor", new Color(0.46f, 0.48f, 0.38f));
            return rock;
        });

        /// <summary>The forest on the far slopes seen from across the valley: crown beside crown.</summary>
        public static Material Canopy => Get("canopy", () =>
        {
            var c = Canvas.Take("canopy", PaintCanopy);
            var m = Lit("canopy", c.Albedo("canopy_d"), c.Normal("canopy_n", 5.5f), c.Mask("canopy_m", 0f, 0.02f), 46f, false, 0.85f);
            Macro(m, 190f);
            m.SetColor("_BaseColor", new Color(0.78f, 0.8f, 0.75f));
            return m;
        });

        // ------------------------------------------------------------ water

        private static Material Glass(string name, Texture2D d, Texture2D n, Color tint, float smooth, int queue)
        {
            var m = new Material(s_glass != null ? s_glass : s_uv) { name = "M_JLand_" + name };
            if (Application.isPlaying) m.hideFlags = HideFlags.DontSave;
            T(m, "_BaseColorMap", d); T(m, "_NormalMap", n); T(m, "_MaskMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", tint);
            F(m, "_Metallic", 0f); F(m, "_Smoothness", smooth);
            F(m, "_MetallicRemapMin", 0f); F(m, "_MetallicRemapMax", 0f);
            F(m, "_SmoothnessRemapMin", smooth); F(m, "_SmoothnessRemapMax", smooth);
            F(m, "_AORemapMin", 1f); F(m, "_AORemapMax", 1f);
            F(m, "_Ior", 1.1f);
            F(m, "_NormalScale", 1f);
            m.SetTextureScale("_BaseColorMap", Vector2.one);
            m.SetTextureOffset("_BaseColorMap", Vector2.zero);
            m.renderQueue = queue;
            return m;
        }

        public static Material Water => Get("water", () =>
        {
            var white = new Color32[16];
            for (int i = 0; i < 16; i++) white[i] = new Color32(255, 255, 255, 255);
            var c = Canvas.Take("water", PaintWater);
            var w = Glass("water", Canvas.Make("water_d", white, false, false), c.Normal("water_n", 1.6f), new Color(0.3f, 0.21f, 0.055f, 0.76f), 0.93f, 3000);
            Murk(w, "water_m", 0.3f, 0.75f, 0.86f, 0.95f);
            return w;
        });

        /// <summary>
        /// The mask of a water: drawn-out patches in which the sky shows less or more (dark banks and trees standing in the
        /// river, slicks, ruffled stretches). Without it a flat sheet mirrors the bright sky evenly and reads as a road.
        /// </summary>
        private static void Murk(Material m, string name, float dark, float open, float rough, float slick)
        {
            T(m, "_MaskMap", Canvas.Make(name, () => MurkPx(dark, open, rough, slick), true, false));
            F(m, "_SmoothnessRemapMin", 0f); F(m, "_SmoothnessRemapMax", 1f);
            F(m, "_AORemapMin", 0f); F(m, "_AORemapMax", 1f);
        }

        private static Color32[] MurkPx(float dark, float open, float rough, float slick)
        {
            const int N = 256;
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    float warp = Canvas.Fbm(u, v, 3, 3, 171) * 0.3f;
                    float patch = Mathf.Clamp01((Canvas.Noise(u + warp, v, 7, 2, 173) * 0.65f + Canvas.Noise(u + warp * 0.5f, v, 17, 5, 175) * 0.35f - 0.5f) * 2.6f + 0.5f);
                    float ruffle = Canvas.Fbm(u, v + warp, 5, 3, 177);
                    px[y * N + x] = new Color32(0, (byte)(255f * Mathf.Lerp(dark, open, patch)), 255, (byte)(255f * Mathf.Lerp(rough, slick, Mathf.Clamp01((ruffle - 0.35f) * 2.5f))));
                }
            return px;
        }

        public static Material FarWater => Get("waterFar", () =>
        {
            var w = Water;
            var m = new Material(w) { name = "M_JLand_waterFar", hideFlags = w.hideFlags };
            m.SetColor("_BaseColor", new Color(0.32f, 0.25f, 0.07f, 0.92f));
            Murk(m, "water_mf", 0.25f, 0.7f, 0.76f, 0.93f);
            F(m, "_NormalScale", 1.9f);   // ripples that still read 50 m off
            return m;
        });

        public static Material Puddle => Get("puddle", () =>
        {
            var w = Water;
            var m = new Material(w) { name = "M_JLand_puddle", hideFlags = w.hideFlags };
            m.SetColor("_BaseColor", new Color(0.17f, 0.11f, 0.045f, 0.62f));   // muddy, not a pane of glass
            Murk(m, "water_mp", 0.65f, 1f, 0.9f, 0.96f);
            F(m, "_NormalScale", 0.35f);
            return m;
        });

        /// <summary>White water: torn streaks and bubbles.</summary>
        public static Material Foam => Get("foam", () =>
        {
            var c = Canvas.Take("foam", PaintFoam);
            var m = Glass("foam", c.Albedo("foam_d"), c.Normal("foam_n", 2f), new Color(0.86f, 0.84f, 0.76f, 0.62f), 0.45f, 3001);
            F(m, "_Ior", 1f);
            return m;
        });

        /// <summary>The materials are still there from an earlier match.</summary>
        public static bool Painted => s_mats.TryGetValue("floor", out var m) && m != null;

        /// <summary>All pictures of the land at once, on worker threads.</summary>
        public static void Prepaint()
        {
            Canvas.Start("floor", PaintFloor); Canvas.Start("bank", PaintBank); Canvas.Start("bed", PaintBed); Canvas.Start("silt", PaintSilt);
            Canvas.Start("moss", PaintMoss); Canvas.Start("cliff", PaintCliff); Canvas.Start("canopy", PaintCanopy);
            Canvas.Start("water", PaintWater); Canvas.Start("foam", PaintFoam); Canvas.Start("rock", PaintRock); Canvas.Start("wood", PaintWood);
        }

        private static Canvas PaintFloor()
        {
            var c = new Canvas(768, 768).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 6, 6, 11), clod = Canvas.Fbm(u, v, 34, 3, 29), grain = Canvas.Noise(u, v, 420, 420, 5);
                var col = Color.Lerp(C(34, 26, 18), C(78, 60, 40), Mathf.Clamp01((n - 0.3f) * 2f));
                col *= 0.72f + 0.45f * clod + 0.3f * (grain - 0.5f);
                col.a = 1f;
                return (col, 0.18f + 0.3f * n + 0.22f * clod + 0.06f * grain);
            });
            c.Scatter(Canvas.Shape.Stone, 900, 1.9f, 9.8f, 0.75f, 0.75f, Pebbles, 41);
            c.Scatter(Canvas.Shape.Leaf, 1500, 6.8f, 22.5f, 0.46f, 0.11f, DeadLeaves, 42);
            c.Scatter(Canvas.Shape.Twig, 170, 12f, 39f, 0.07f, 0.16f, new[] { C(66, 50, 34), C(46, 36, 26) }, 43);
            c.Scatter(Canvas.Shape.Leaf, 130, 4.5f, 10.5f, 0.45f, 0.08f, new[] { C(62, 92, 30), C(88, 104, 34) }, 44);
            return c;
        }

        private static Canvas PaintBank()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 5, 6, 61), grain = Canvas.Noise(u, v, 210, 210, 7), lump = Canvas.Fbm(u, v, 16, 3, 63);
                var col = Color.Lerp(C(34, 27, 18), C(78, 62, 42), Mathf.Clamp01((n - 0.32f) * 2.2f)) * (0.82f + 0.36f * lump + 0.2f * (grain - 0.5f));
                col.a = 1f;
                return (col, 0.15f + 0.45f * n + 0.3f * lump);
            });
            c.Scatter(Canvas.Shape.Stone, 260, 2f, 16f, 0.7f, 0.85f, Pebbles, 64);
            c.Scatter(Canvas.Shape.Twig, 60, 14f, 46f, 0.09f, 0.2f, new[] { C(70, 52, 36) }, 65);
            return c;
        }

        private static Canvas PaintBed()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 7, 5, 71), grain = Canvas.Noise(u, v, 256, 256, 9);
                var col = Color.Lerp(C(62, 50, 32), C(128, 108, 70), n) * (0.85f + 0.3f * grain);
                col.a = 1f;
                return (col, 0.1f + 0.12f * n);
            });
            c.Scatter(Canvas.Shape.Stone, 2600 / 3, 4f, 30f, 0.72f, 0.8f, new[] { C(150, 138, 108), C(118, 106, 82), C(172, 160, 126), C(92, 84, 66), C(136, 100, 66) }, 72);
            c.Scatter(Canvas.Shape.Leaf, 30, 4f, 10f, 0.46f, 0.05f, DeadLeaves, 73);
            return c;
        }

        private static Canvas PaintSilt()
        {
            var c = new Canvas(256, 256).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 4, 5, 81);
                var col = Color.Lerp(C(26, 20, 11), C(56, 43, 22), n); col.a = 1f;
                return (col, 0.3f * n);
            });
            return c;
        }

        private static Canvas PaintMoss()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 9, 4, 111), tuft = Canvas.Fbm(u, v, 60, 2, 113);
                var col = Color.Lerp(C(26, 40, 12), C(88, 108, 32), Mathf.Clamp01((n * 0.5f + tuft * 0.5f - 0.3f) * 2.2f)); col.a = 1f;
                return (col, 0.4f * n + 0.6f * tuft);
            });
            return c;
        }

        private static Canvas PaintCliff()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 6, 6, 121), warp = Canvas.Fbm(u, v, 5, 3, 123) * 0.07f;
                float bed = Canvas.Noise(0.5f, v + warp, 1, 22, 125);
                float ledge = Mathf.Clamp01((Canvas.Noise(0.3f, v + warp - 0.012f, 1, 22, 125) - bed) * 4f);
                float streak = Mathf.Clamp01((Canvas.Noise(u + n * 0.02f, v, 46, 2, 127) - 0.55f) * 3.5f);
                float green = Mathf.Clamp01((Canvas.Fbm(u, v, 11, 4, 129) - 0.42f) * 4.5f + ledge * 1.1f);
                var col = Color.Lerp(C(56, 54, 44), C(122, 116, 94), Mathf.Clamp01((n * 0.6f + bed * 0.6f - 0.4f) * 1.8f));
                col = Color.Lerp(col, C(34, 32, 24), streak * 0.75f);
                col = Color.Lerp(col, C(44, 62, 26), green * 0.9f);
                col *= 1f - 0.35f * ledge;
                col.a = 1f;
                return (col, bed * 0.6f + n * 0.4f);
            });
            return c;
        }

        private static Canvas PaintCanopy()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float n = Canvas.Fbm(u, v, 24, 3, 131);
                var col = Color.Lerp(C(12, 18, 8), C(48, 38, 22), Mathf.Clamp01((n - 0.55f) * 4f)); col.a = 1f;
                return (col, 0f);
            });
            c.Scatter(Canvas.Shape.Crown, 2100, 7.5f, 28f, 0.95f, 1f, new[] { C(32, 60, 24), C(46, 76, 28), C(66, 90, 34), C(24, 48, 28), C(52, 70, 28), C(70, 72, 34) }, 132);
            return c;
        }

        private static Canvas PaintWater()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float warp = Canvas.Fbm(u, v, 4, 3, 141);
                // long swells too: they still show far off, where the small ripples have melted into a flat sheet
                float h = Canvas.Noise(u + warp * 0.25f, v, 3, 4, 149) * 0.75f + Canvas.Noise(u + warp * 0.12f, v, 7, 11, 143) * 0.5f
                    + Canvas.Noise(u - warp * 0.1f, v + warp * 0.07f, 19, 27, 145) * 0.27f + Canvas.Noise(u, v, 53, 61, 147) * 0.13f;
                return (Color.white, h);
            });
            return c;
        }

        private static Canvas PaintFoam()
        {
            var c = new Canvas(512, 512).Fill((u, v) =>
            {
                float warp = Canvas.Fbm(u, v, 5, 3, 151);
                float streak = Canvas.Noise(u + warp * 0.25f, v, 26, 5, 153) * 0.55f + Canvas.Fbm(u, v + warp * 0.1f, 40, 3, 155) * 0.6f;
                var col = new Color(0.82f, 0.84f, 0.80f, Mathf.Clamp01((streak - 0.55f) * 4f));
                return (col, streak);
            });
            return c;
        }

        public static Material Get(string key, System.Func<Material> make)
        {
            if (s_mats.TryGetValue(key, out var m) && m != null) return m;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Templates();
            long found = clock.ElapsedMilliseconds;
            m = s_mats[key] = make();
            if (LR2BuildClock.On && clock.ElapsedMilliseconds > 14) Debug.Log($"[LR2] BUILD CLOCK material {key}: templates {found} ms, made {clock.ElapsedMilliseconds - found} ms");
            return m;
        }
    }
}
