using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.City
{
    /// <summary>The materials of the dressing, over those of <see cref="CityMat"/>. Few, and each merged over 48 m squares.</summary>
    internal enum DressMat
    {
        /// <summary>Yellow paint of the cabs, white paint, dark paint, olive paint.</summary>
        Cab, White, Dark, Olive,
        /// <summary>Sheet metal out of a fire.</summary>
        Burnt,
        Rubber,
        /// <summary>Panes of vehicles and lamps: dark and glossy.</summary>
        Pane,
        /// <summary>The sheet of signs, papers and plain colours (<see cref="DressSheet.Sign"/>).</summary>
        Sign,
        Burlap,
        Rubble,
        /// <summary>Display walls: drawn unlit, black is off.</summary>
        Screen,
        /// <summary>Road paint, stencils, soot: decals.</summary>
        Mark,
        /// <summary>What lies on a floor and runs down a wall: wheel paths, oil, rust, soot, dirt, chips (<see cref="DressSheet.Wear"/>): decals too.</summary>
        Wear,
        /// <summary>Lamps that burn: head lamps, tubes, bulbs.</summary>
        Lamp, LampRed, LampGreen,
        /// <summary>The sheets of the vehicles of <see cref="CityVehicles"/>: UV0 over the whole sheet.</summary>
        VCab, VCabBurnt, VBus, VBusBurnt, VVan, VVanDark, VVanOlive, VVanBurnt, VTruck, VTruckOlive,
        /// <summary>Inside of vehicles: plastic, seat covers, tyres; safety glass in crumbs, its broken edge, whole panes; pits.</summary>
        Trim, Cloth, Tyre, Craze, Edge, Glass, Black,
        /// <summary>Barriers and tubs with a picture for each face; sacks and sand.</summary>
        VWall, VBag,
        Count
    }

    public static class DressSkins
    {
        private static readonly Material[] s_all = new Material[(int)DressMat.Count];
        private static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>();
        /// <summary>What the pictures of the dressing weigh on the card, for the log.</summary>
        internal static string Weight()
        {
            long b = 0; int n = 0;
            foreach (var t in s_tex.Values)
            {
                if (t == null) continue; n++; float per = t.format == TextureFormat.DXT1 ? 0.5f : t.format == TextureFormat.DXT5 || t.format == TextureFormat.BC7 || t.format == TextureFormat.BC5 ? 1f : 4f;
                b += (long)(t.width * (float)t.height * per * 1.333f);
            }
            return $"{n} pictures {b / 1048576} MB";
        }
        private static Material s_photo, s_plain;
        private static bool s_read;

        /// <summary>The bake sets this and gives the imported pictures by name (c_cab_diff, ...; second: normals or numbers, not colours).
        /// Without it they are read from the folder of <c>-lr2CityTex</c>.</summary>
        public static Func<string, bool, Texture2D> Source;

        /// <summary>For the bake: what must be saved as assets with the scene.</summary>
        public static IEnumerable<Material> All { get { foreach (var m in s_all) if (m != null) yield return m; } }

        public static void Forget()
        {
            for (int i = 0; i < s_all.Length; i++) { if (s_all[i] != null && Application.isPlaying) UnityEngine.Object.Destroy(s_all[i]); s_all[i] = null; }
            if (Source == null) foreach (var t in s_tex.Values) if (t != null && Application.isPlaying) UnityEngine.Object.Destroy(t);
            s_tex.Clear();
            s_photo = s_plain = null;
            CityVehicles.Forget();
            s_read = false;
        }

        internal static Material Get(DressMat m)
        {
            var have = s_all[(int)m];
            if (have != null) return have;
            Sources();
            Material made;
            switch (m)
            {
                case DressMat.Cab: made = Photo(m, "c_cab", 2.4f, Color.white, 0.92f); break;
                case DressMat.White: made = Photo(m, "c_paint", 2.4f, new Color(0.94f, 0.93f, 0.90f), 0.9f); break;
                case DressMat.Dark: made = Photo(m, "c_paint", 2.4f, new Color(0.27f, 0.28f, 0.30f), 0.95f); break;
                case DressMat.Olive: made = Photo(m, "c_paint", 2.4f, new Color(0.47f, 0.47f, 0.37f), 0.7f); break;
                case DressMat.Burnt: made = Photo(m, "c_burnt", 2.2f, new Color(0.88f, 0.86f, 0.84f), 0.6f); break;
                case DressMat.Burlap: made = Photo(m, "c_burlap", 0.55f, new Color(0.95f, 0.94f, 0.92f), 0.5f); break;
                case DressMat.Rubble: made = Photo(m, "c_rubble", 1.7f, new Color(0.80f, 0.81f, 0.83f), 0.6f); break;
                case DressMat.Rubber: made = Photo(m, "c_rubber", 0.6f, Color.white, 0.8f); break;
                case DressMat.Trim: made = Photo(m, "c_trim", 1f, Color.white, 0.9f); break;
                case DressMat.Cloth: made = Photo(m, "c_cloth", 1f, Color.white, 0.6f); break;       // its parts come in half metres
                case DressMat.Tyre: made = Photo(m, "c_tyre", 1f, Color.white, 0.8f); break;
                case DressMat.Craze: made = Photo(m, "c_craze", 1f, Color.white, 1f); break;
                case DressMat.Edge: made = Plain(m, new Color(0.42f, 0.55f, 0.50f), 0.8f, 0f); break;
                case DressMat.Black: made = Plain(m, new Color(0.045f, 0.043f, 0.041f), 0.2f, 0f); break;
                case DressMat.Glass: made = new Material(CityMaterials.Get(CityMaterials.Shard)); break;
                case DressMat.VCab: made = Sheet(m, "v_cab", Color.white); break;
                case DressMat.VCabBurnt: made = Sheet(m, "v_cabburnt", Color.white); break;
                case DressMat.VBus: made = Sheet(m, "v_bus", Color.white); break;
                case DressMat.VBusBurnt: made = Sheet(m, "v_busburnt", Color.white); break;
                case DressMat.VVan: made = Sheet(m, "v_van", Color.white); break;
                case DressMat.VVanDark: made = Sheet(m, "v_van", new Color(0.36f, 0.37f, 0.39f)); break;
                case DressMat.VVanOlive: made = Sheet(m, "v_van", new Color(0.56f, 0.56f, 0.42f)); break;
                case DressMat.VVanBurnt: made = Sheet(m, "v_vanburnt", Color.white); break;
                case DressMat.VWall: made = Sheet(m, "v_wall", Color.white); break;
                case DressMat.VBag: made = Photo(m, "v_bag", 1f, Color.white, 0.5f); break;
                case DressMat.VTruck: made = Sheet(m, "v_truck", Color.white); break;
                case DressMat.VTruckOlive: made = Sheet(m, "v_truck", new Color(0.56f, 0.56f, 0.42f)); break;
                case DressMat.Pane: made = Plain(m, new Color(0.05f, 0.058f, 0.06f), 0.86f, 0f); break;
                case DressMat.Sign:
                    made = Plain(m, Color.white, 0.32f, 0f);
                    Colour(made, "_BaseColorMap", "c_signs_diff");
                    break;
                case DressMat.Lamp: made = Glow(m, new Color(1f, 0.93f, 0.80f), new Color(1f, 0.78f, 0.52f) * 5200f); break;
                case DressMat.LampRed: made = Glow(m, new Color(0.9f, 0.16f, 0.10f), new Color(1f, 0.07f, 0.03f) * 3600f); break;
                case DressMat.LampGreen: made = Glow(m, new Color(0.35f, 0.75f, 0.45f), new Color(0.12f, 1f, 0.42f) * 1700f); break;
                case DressMat.Screen:
                    made = new Material(Shader.Find("HDRP/Unlit"));
                    Colour(made, "_UnlitColorMap", "c_screens_diff");
                    made.SetColor("_UnlitColor", Color.white * 1.5f);
                    break;
                case DressMat.Wear: made = Decal("c_wear_diff", -5, 0.22f); break;
                default: made = Decal("c_marks_diff", -4, 0.34f); break;
            }
            made.name = "M_City_Dress_" + m;
            made.enableInstancing = true;
            if (Application.isPlaying) made.hideFlags = HideFlags.DontSave;
            return s_all[(int)m] = made;
        }

        private static void Sources()
        {
            if (s_read) return;
            s_read = true;
            var set = Detail.LR2DetailSet.Load();
            foreach (string want in new[] { "M_LR2_TR_WornConcrete", "M_LR2_TR_RustPaint", "M_LR2_Rust", "M_LR2_DarkMetal" })
            {
                if (set != null) foreach (var m in set.materials) if (m != null && m.name == want && m.IsKeywordEnabled("_NORMALMAP") && m.IsKeywordEnabled("_MASKMAP")) { s_photo = m; break; }
                if (s_photo != null) break;
            }
            s_plain = new Material(Shader.Find("HDRP/Lit")) { name = "LR2 city dress plain" };
            // a material made by code lies in the queue of things that take no decals: those are missing from the depth the decals are tested with,
            // and road paint shows through them. The queue and the stencil of a checked material put that right
            if (s_photo != null)
            {
                if (LR2RunFlags.HasFlag("-lr2CityCheck")) Debug.Log($"[LR2] CITY dressing: queue of a plain material {s_plain.renderQueue}, of a photo material {s_photo.renderQueue}");
                s_plain.renderQueue = s_photo.renderQueue;
                foreach (string p in new[] { "_SupportDecals", "_StencilRef", "_StencilWriteMask", "_StencilRefDepth", "_StencilWriteMaskDepth", "_StencilRefMV", "_StencilWriteMaskMV", "_StencilRefGBuffer", "_StencilWriteMaskGBuffer", "_ZTestGBuffer", "_ZTestDepthEqualForOpaque" })
                    if (s_plain.HasProperty(p) && s_photo.HasProperty(p)) s_plain.SetFloat(p, s_photo.GetFloat(p));
            }
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

        private static Material Plain(DressMat what, Color c, float smooth, float metal)
        {
            var m = new Material(s_plain);
            m.SetColor("_BaseColor", c);
            Set(m, "_Metallic", metal);
            Set(m, "_Smoothness", smooth);
            return m;
        }

        private static Material Glow(DressMat what, Color c, Color light)
        {
            var m = Plain(what, c, 0.5f, 0f);
            Set(m, "_UseEmissiveIntensity", 0f);
            m.SetColor("_EmissiveColor", light);
            return m;
        }

        private static void Colour(Material m, string slot, string name)
        {
            var t = Load(name, false, 0);
            if (t != null) m.SetTexture(slot, t);
        }

        /// <summary>A photographed or painted surface; UV0 is in metres and the picture covers <paramref name="metres"/>.</summary>
        private static Material Photo(DressMat what, string file, float metres, Color tint, float gloss)
        {
            Texture2D diff = Load(file + "_diff", false, 0), nor = Load(file + "_nor", true, 1), mask = Load(file + "_arm", true, 2);
            if (diff == null || nor == null || mask == null || s_photo == null)
                return Plain(what, what == DressMat.Cab ? new Color(0.72f, 0.5f, 0.09f) : what == DressMat.Burnt ? new Color(0.3f, 0.2f, 0.15f) : new Color(0.6f * tint.r, 0.6f * tint.g, 0.58f * tint.b), 0.3f, 0f);
            var m = new Material(s_photo);
            m.SetTexture("_BaseColorMap", diff);
            m.SetTexture("_NormalMap", nor);
            m.SetTexture("_MaskMap", mask);
            m.SetColor("_BaseColor", tint);
            Set(m, "_NormalScale", 1f); Set(m, "_Metallic", 1f); Set(m, "_Smoothness", 1f);
            Set(m, "_MetallicRemapMin", 0f); Set(m, "_MetallicRemapMax", 1f);
            Set(m, "_SmoothnessRemapMin", 0f); Set(m, "_SmoothnessRemapMax", gloss);
            Set(m, "_AORemapMin", 0f); Set(m, "_AORemapMax", 1f);
            foreach (string k in new[] { "_DETAIL_MAP", "_HEIGHTMAP", "_MAPPING_TRIPLANAR", "_MAPPING_PLANAR" }) if (m.IsKeywordEnabled(k)) m.DisableKeyword(k);
            Set(m, "_UVBase", 0f);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            m.SetTextureScale("_BaseColorMap", Vector2.one / metres);
            return m;
        }

        /// <summary>The painted sheet of a vehicle, with a fine grain over it for the last half metre.</summary>
        private static Material Sheet(DressMat what, string file, Color tint)
        {
            var m = Photo(what, file, 1f, tint, 1f);
            var det = m.HasProperty("_DetailMap") && m.IsKeywordEnabled("_NORMALMAP") ? Load("v_det", true, 3) : null;
            if (det == null) return m;
            m.EnableKeyword("_DETAIL_MAP");
            m.SetTexture("_DetailMap", det);
            Set(m, "_LinkDetailsWithBase", 0f); Set(m, "_DetailAlbedoScale", 0.8f); Set(m, "_DetailNormalScale", 0.16f); Set(m, "_DetailSmoothnessScale", 0.7f); Set(m, "_UVDetail", 0f);
            if (m.HasProperty("_UVDetailsMappingMask")) m.SetColor("_UVDetailsMappingMask", new Color(1f, 0f, 0f, 0f));
            m.SetTextureScale("_DetailMap", new Vector2(10f, 12.5f));
            return m;
        }

        private static Texture2D s_flat;

        /// <summary>From the crater decal of the build: the same keywords, another picture, no bumps.</summary>
        private static Material Decal(string picture, int order, float smooth)
        {
            var lib = LR2FxLibrary.Instance;
            var from = lib != null ? lib.blastCrater : null;
            var m = from != null ? new Material(from) : new Material(Shader.Find("HDRP/Decal"));
            Colour(m, "_BaseColorMap", picture);
            if (s_flat == null)
            {
                s_flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "city flat normal" };
                var px = new Color32[16];
                for (int i = 0; i < 16; i++) px[i] = new Color32(255, 128, 255, 128);
                s_flat.SetPixels32(px);
                s_flat.Apply(false, false);
                if (Application.isPlaying) s_flat.hideFlags = HideFlags.DontSave;
            }
            if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", s_flat);
            m.SetColor("_BaseColor", Color.white);
            Set(m, "_Smoothness", smooth);
            if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", order);
            Set(m, "_DecalMeshBiasType", 1f);
            Set(m, "_DecalMeshViewBias", 0.014f);
            m.renderQueue = 2000 + order;
            return m;
        }

        /// <summary>A picture as it was packed the last time, or null.</summary>
        private static Texture2D Kept(string keep, bool linear)
        {
            try
            {
                if (!File.Exists(keep)) return null;
                var all = File.ReadAllBytes(keep);
                var t = new Texture2D(BitConverter.ToInt32(all, 0), BitConverter.ToInt32(all, 4), (TextureFormat)BitConverter.ToInt32(all, 8), true, linear);
                var raw = t.GetRawTextureData<byte>();
                if (raw.Length == all.Length - 12) { Unity.Collections.NativeArray<byte>.Copy(all, 12, raw, 0, raw.Length); return t; }
                UnityEngine.Object.DestroyImmediate(t);
            }
            catch (Exception e) { Debug.LogWarning("[LR2] CITY dressing kept picture not read: " + e.Message); }
            return null;
        }

        /// <param name="kind">0 colour, 1 normal (OpenGL), 2 occlusion, roughness, metal.</param>
        private static Texture2D Load(string name, bool linear, int kind)
        {
            if (s_tex.TryGetValue(name, out var had)) return had;
            s_tex[name] = null;
            if (Source != null) return s_tex[name] = Source(name, linear);
            string dir = CityMaterials.Folder ?? LR2RunFlags.Text("-lr2CityTex", "");
            if (dir.Length == 0) return null;
            string file = Path.Combine(dir, name + ".jpg");
            if (!File.Exists(file)) file = Path.Combine(dir, name + ".png");
            if (!File.Exists(file)) { Debug.LogWarning("[LR2] CITY dressing: no picture " + name); return null; }
            // the unpacking and packing cost 1.2 s of the load: the packed bytes are kept, as CityMaterials does
            string keep = Path.Combine(Application.temporaryCachePath, "citydress_" + name + "_" + File.GetLastWriteTimeUtc(file).Ticks.ToString("x") + "_1.raw");
            Texture2D t = Kept(keep, linear);
            if (t == null)
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
                t.LoadImage(File.ReadAllBytes(file), false);
                if (kind == 1 || kind == 2)
                {
                    var px = t.GetPixels32();
                    int w = t.width, h = t.height;
                    UnityEngine.Object.DestroyImmediate(t);
                    if (kind == 2) for (int i = 0; i < px.Length; i++) { var p = px[i]; px[i] = new Color32(p.b, p.r, 255, (byte)(255 - p.g)); }
                    else for (int i = 0; i < px.Length; i++) { var p = px[i]; px[i] = new Color32(255, p.g, 255, p.r); }
                    t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
                    t.SetPixels32(px);
                    t.Apply(true, false);
                }
                t.Compress(false);
                try
                {
                    using (var f = new BinaryWriter(File.Create(keep)))
                    {
                        f.Write(t.width); f.Write(t.height); f.Write((int)t.format);
                        f.Write(t.GetRawTextureData());
                    }
                }
                catch (Exception e) { Debug.LogWarning("[LR2] CITY dressing picture not kept: " + e.Message); }
            }
            t.name = "city " + name;
            t.anisoLevel = 8;
            t.wrapMode = kind == 0 && (name.StartsWith("c_signs") || name.StartsWith("c_screens") || name.StartsWith("c_marks") || name.StartsWith("c_wear")) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.Apply(false, Application.isPlaying);       // the bake saves it as an asset: it must stay readable
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            return s_tex[name] = t;
        }
    }
}
