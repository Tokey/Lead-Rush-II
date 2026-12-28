using System.Threading.Tasks;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>The pictures and materials of the war things, made at load: weave, rust, soot, chipped paint, grain.
        /// Texture coordinates are metres (cloth: the piece).</summary>
        private sealed partial class War
        {
            private readonly Material[] skins = new Material[(int)M.Count];
            private Material lit;

            private Material Skin(M m) => skins[(int)m] != null ? skins[(int)m] : lit;

            // noise that repeats after `period` cells, so that a picture has no seam
            private static float Hash(int x, int y, int s)
            {
                unchecked
                {
                    uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 2246822519u;
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
                }
            }

            private static float Val(float u, float v, int period, int s)
            {
                float x = u * period, y = v * period;
                int ix = (int)x, iy = (int)y;
                float fx = x - ix, fy = y - iy;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                int a = ix % period, b = iy % period, c = (ix + 1) % period, d = (iy + 1) % period;
                return Mathf.Lerp(Mathf.Lerp(Hash(a, b, s), Hash(c, b, s), fx), Mathf.Lerp(Hash(a, d, s), Hash(c, d, s), fx), fy);
            }

            private static float Fbm(float u, float v, int period, int s, int octaves = 4)
            {
                float sum = 0f, w = 0.5f;
                for (int o = 0; o < octaves; o++) { sum += w * Val(u, v, period << o, s + o); w *= 0.5f; }
                return sum / (1f - w * 2f);
            }

            private static float Ramp(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

            private struct Px { public Color colour; public float height, smooth, metal; }

            /// <summary>Colour, normals (from the height) and mask of one surface that covers <paramref name="metres"/>.</summary>
            private Material Surface(string name, int size, float metres, float relief, System.Func<float, float, Px> f, int picture = 0)
            {
                var colour = new Color32[size * size];
                var normal = new Color32[size * size];
                var mask = new Color32[size * size];
                var painted = Task.Run(() =>
                {
                    var height = new float[size * size];
                    Parallel.For(0, size, y =>
                    {
                        for (int x = 0; x < size; x++)
                        {
                            Px p = f((x + 0.5f) / size, (y + 0.5f) / size);
                            int i = y * size + x;
                            colour[i] = p.colour;
                            height[i] = p.height;
                            mask[i] = new Color(p.metal, 1f - 0.35f * Mathf.Clamp01(0.5f - p.height), 1f, p.smooth);
                        }
                    });
                    float per = relief * size / metres;
                    Parallel.For(0, size, y =>
                    {
                        for (int x = 0; x < size; x++)
                        {
                            float dx = (height[y * size + (x + 1) % size] - height[y * size + (x + size - 1) % size]) * 0.5f * per;
                            float dy = (height[(y + 1) % size * size + x] - height[(y + size - 1) % size * size + x]) * 0.5f * per;
                            Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                            // as HDRP unpacks it: x from alpha times red, y from green
                            normal[y * size + x] = new Color(1f, n.y * 0.5f + 0.5f, 1f, n.x * 0.5f + 0.5f);
                        }
                    });
                });
                var m = new Material(lit) { name = "LR2 war " + name, hideFlags = HideFlags.DontSave };
                map.owned.Add(m);
                var scale = Vector2.one / metres;
                Texture2D Tex(Color32[] pixels, bool linear)
                {
                    var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = m.name, hideFlags = HideFlags.DontSave, anisoLevel = 8 };
                    t.SetPixels32(pixels);
                    t.Apply(true, true);
                    map.owned.Add(t);
                    return t;
                }
                Once(painted, () =>
                {
                    m.SetTexture("_BaseColorMap", Tex(colour, false));
                    m.SetTextureScale("_BaseColorMap", scale);
                    m.SetTexture("_NormalMap", Tex(normal, true));
                    m.SetTexture("_MaskMap", Tex(mask, true));
                    // the keywords again: they are read from the textures when they are set
                    m.EnableKeyword("_NORMALMAP");
                    m.EnableKeyword("_MASKMAP");
                });
                m.SetColor("_BaseColor", Color.white);
                Set(m, "_NormalScale", 1f); Set(m, "_Metallic", 1f); Set(m, "_Smoothness", 1f);
                Set(m, "_MetallicRemapMin", 0f); Set(m, "_MetallicRemapMax", 1f);
                Set(m, "_SmoothnessRemapMin", 0f); Set(m, "_SmoothnessRemapMax", 1f);
                Set(m, "_AORemapMin", 0f); Set(m, "_AORemapMax", 1f);
                Set(m, "_UVBase", 0f);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_MASKMAP");
                foreach (var k in new[] { "_DETAIL_MAP", "_MAPPING_PLANAR", "_MAPPING_TRIPLANAR", "_HEIGHTMAP" }) m.DisableKeyword(k);
                if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
                return m;
            }

            /// <summary>A job that waits for the painting.</summary>
            private void Once(Task painted, System.Action then) => Job(() =>
            {
                if (!painted.IsCompleted) { waiting = true; Once(painted, then); return; }
                if (painted.IsFaulted) Debug.LogWarning("[LR2] War things, painting: " + painted.Exception);
                else then();
            });

            private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

            /// <summary>A cloth (two-sided, cut out where the picture is clear), from the project's canvas.</summary>
            private Material Cloth(string name, int w, int h, Vector2 tiles, System.Func<float, float, Color> f)
            {
                var lib = LR2FxLibrary.Instance;
                if (lib == null || lib.clothCanvas == null) return null;
                var px = new Color32[w * h];
                var painted = Task.Run(() => Parallel.For(0, h, y => { for (int x = 0; x < w; x++) px[y * w + x] = f((x + 0.5f) / w, (y + 0.5f) / h); }));
                var m = new Material(lib.clothCanvas) { name = "LR2 war " + name, hideFlags = HideFlags.DontSave };
                Once(painted, () =>
                {
                    var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = m.name, hideFlags = HideFlags.DontSave, anisoLevel = 4 };
                    t.SetPixels32(px);
                    t.Apply(true, true);
                    map.owned.Add(t);
                    m.SetTexture("_BaseColorMap", t);
                });
                m.SetTextureScale("_BaseColorMap", tiles);
                m.SetColor("_BaseColor", Color.white);
                map.owned.Add(m);
                return m;
            }

            private static Color Mix(Color a, Color b, float t) => Color.LerpUnclamped(a, b, t);

            private void MakeSkins()
            {
                var set = Detail.LR2DetailSet.Load();
                if (set != null)
                    foreach (var want in new[] { "M_LR2_TR_RustPaint", "M_LR2_Rust", "M_LR2_DarkMetal", "M_LR2_TR_WornConcrete" })
                    {
                        foreach (var m in set.materials) if (m != null && m.name == want) { lit = m; break; }
                        if (lit != null) break;
                    }
                if (lit == null) lit = map.Concrete ?? map.Ground;
                if (lit == null) return;

                Job(() => skins[(int)M.Burlap] = Surface("burlap", 256, 0.6f, 0.006f, (u, v) =>
                {
                    // coarse sacking: threads of 13 mm, so the weave is still seen from 3 m
                    float x = u * 46f + 0.7f * Val(u, v, 16, 3), y = v * 46f + 0.7f * Val(u, v, 16, 4);
                    bool over = (Mathf.FloorToInt(x) + Mathf.FloorToInt(y)) % 2 == 0;
                    float weave = Mathf.Sin(Mathf.Repeat(over ? x : y, 1f) * Mathf.PI) * (0.6f + 0.4f * Mathf.Sin(Mathf.Repeat(over ? y : x, 1f) * Mathf.PI));
                    float big = Fbm(u, v, 4, 11), mud = Ramp(0.46f, 0.68f, Fbm(u, v, 6, 23)), crease = Fbm(u, v, 7, 31);
                    Color c = Mix(new Color(0.56f, 0.47f, 0.3f), new Color(0.4f, 0.39f, 0.25f), Ramp(0.4f, 0.65f, big));
                    c = Mix(c, new Color(0.13f, 0.095f, 0.06f), mud * 0.85f);
                    c *= 0.84f + 0.24f * weave + 0.34f * (Val(u, v, 128, 7) - 0.5f) + 0.3f * (crease - 0.5f);
                    c.a = 1f;
                    return new Px { colour = c, height = 0.22f * weave + 0.85f * crease + 0.15f * Val(u, v, 64, 9), smooth = 0.02f + 0.1f * mud };
                }));
                Job(() => skins[(int)M.Rust] = Surface("rust", 256, 0.8f, 0.006f, (u, v) =>
                {
                    float a = Fbm(u, v, 9, 41, 5), b = Fbm(u, v, 32, 43), pit = Val(u, v, 128, 47);
                    float run = Ramp(0.5f, 0.8f, Val(u, v * 0.1f, 40, 49));
                    Color c = Mix(new Color(0.075f, 0.055f, 0.045f), new Color(0.23f, 0.13f, 0.075f), Ramp(0.3f, 0.75f, a));
                    c = Mix(c, new Color(0.33f, 0.19f, 0.09f), Ramp(0.55f, 0.85f, b) * 0.55f);
                    float bare = Ramp(0.55f, 0.75f, Fbm(u, v, 7, 53));
                    c = Mix(c, new Color(0.2f, 0.2f, 0.195f), bare * 0.7f);
                    c = Mix(c, new Color(0.05f, 0.035f, 0.03f), run * 0.45f);
                    c *= 0.75f + 0.5f * pit; c.a = 1f;
                    return new Px { colour = c, height = 0.4f * a + 0.35f * b + 0.25f * pit, smooth = 0.2f + 0.25f * bare, metal = 0.2f + 0.45f * bare };
                }));
                Job(() => skins[(int)M.Burnt] = Surface("burnt", 256, 1.3f, 0.008f, (u, v) =>
                {
                    float a = Fbm(u, v, 8, 61, 5), ash = Ramp(0.5f, 0.78f, Fbm(u, v, 11, 67, 5)), rust = Ramp(0.46f, 0.72f, Fbm(u, v, 13, 71, 5)), grain = Val(u, v, 128, 73);
                    float run = Ramp(0.5f, 0.8f, Val(u, v * 0.08f, 56, 79));
                    Color c = Mix(new Color(0.022f, 0.02f, 0.019f), new Color(0.085f, 0.072f, 0.062f), a);
                    c = Mix(c, new Color(0.17f, 0.095f, 0.055f), rust * 0.8f);
                    c = Mix(c, new Color(0.25f, 0.235f, 0.215f), ash * 0.55f);
                    c = Mix(c, new Color(0.25f, 0.14f, 0.07f), run * rust * 0.5f);
                    c *= 0.7f + 0.6f * grain; c.a = 1f;
                    return new Px { colour = c, height = 0.45f * a + 0.25f * rust + 0.3f * grain, smooth = Mathf.Lerp(0.32f, 0.1f, Mathf.Max(ash, rust)), metal = 0.25f * (1f - ash) * (1f - rust) };
                }));
                Job(() => skins[(int)M.Army] = Surface("army paint", 256, 1.6f, 0.006f, (u, v) =>
                {
                    float fade = Fbm(u, v, 3, 83), chips = Ramp(0.66f, 0.69f, Fbm(u, v, 14, 89, 5)), dust = Ramp(0.45f, 0.75f, Fbm(u, v, 5, 97)), grain = Val(u, v, 180, 101);
                    float streak = Ramp(0.6f, 0.8f, Val(u, v * 0.06f, 64, 103));
                    Color c = Mix(new Color(0.075f, 0.09f, 0.055f), new Color(0.16f, 0.16f, 0.105f), fade);
                    c = Mix(c, new Color(0.27f, 0.22f, 0.15f), dust * 0.5f);
                    c = Mix(c, new Color(0.1f, 0.07f, 0.05f), streak * 0.5f);
                    c = Mix(c, new Color(0.14f, 0.075f, 0.045f), chips * 0.9f);
                    // fire has been over it
                    c = Mix(c, new Color(0.025f, 0.022f, 0.02f), Ramp(0.48f, 0.68f, Fbm(u, v, 4, 104, 5)) * 0.85f);
                    c *= 0.85f + 0.3f * grain; c.a = 1f;
                    return new Px { colour = c, height = 0.3f * fade + 0.12f * grain - 0.5f * chips, smooth = Mathf.Lerp(0.42f, 0.14f, Mathf.Max(dust, chips)), metal = 0.2f * chips };
                }));
                Job(() => skins[(int)M.Wood] = Surface("old wood", 256, 1.2f, 0.007f, (u, v) =>
                {
                    float wob = Val(u, v, 6, 107) * 0.5f + Val(u, v, 13, 108) * 0.25f;
                    // the grain runs both ways of the picture, finer across: beams and planks show it along themselves
                    float grain = Mathf.Abs(Mathf.Sin((v * 46f + wob * 6f) * Mathf.PI)), fine = Val(u * 0.12f, v, 128, 109), crack = Ramp(0.72f, 0.8f, Val(u * 0.08f, v, 96, 113));
                    float grey = Fbm(u, v, 4, 127), grime = Ramp(0.5f, 0.75f, Fbm(u, v, 6, 131));
                    Color c = Mix(new Color(0.24f, 0.175f, 0.115f), new Color(0.29f, 0.27f, 0.235f), Ramp(0.35f, 0.65f, grey));
                    c *= 0.82f + 0.14f * grain + 0.2f * fine;
                    c = Mix(c, new Color(0.05f, 0.035f, 0.025f), Mathf.Max(crack * 0.7f, grime * 0.5f)); c.a = 1f;
                    return new Px { colour = c, height = 0.35f * grain + 0.4f * fine - crack, smooth = 0.1f };
                }));
                Job(() => skins[(int)M.Concrete] = map.Concrete);
                Job(() => skins[(int)M.Rubber] = Surface("rubber", 256, 0.5f, 0.003f, (u, v) =>
                {
                    float a = Fbm(u, v, 8, 137), g = Val(u, v, 128, 139);
                    Color c = Mix(new Color(0.014f, 0.014f, 0.014f), new Color(0.085f, 0.075f, 0.062f), Ramp(0.45f, 0.75f, a)) * (0.8f + 0.4f * g); c.a = 1f;
                    return new Px { colour = c, height = a + 0.4f * g, smooth = 0.28f };
                }));
                Job(() => skins[(int)M.Paints] = Surface("paints", 256, 1f, 0.004f, (u, v) =>
                {
                    Color[] sw =
                    {
                        new Color(0.66f, 0.63f, 0.55f), new Color(0.30f, 0.018f, 0.012f), new Color(0.15f, 0.17f, 0.085f), new Color(0.72f, 0.5f, 0.16f),
                        new Color(0.022f, 0.022f, 0.022f), new Color(0.3f, 0.26f, 0.16f), new Color(0.06f, 0.15f, 0.3f), new Color(0.75f, 0.52f, 0.03f),
                        new Color(0.33f, 0.21f, 0.11f), new Color(0.22f, 0.22f, 0.21f),
                    };
                    int k = Mathf.Min(sw.Length - 1, (int)(u * 16f));
                    float dirt = Ramp(0.45f, 0.75f, Fbm(u, v, 24, 149)), g = Val(u, v, 256, 151);
                    Color c = Mix(sw[k], new Color(0.14f, 0.11f, 0.075f), dirt * 0.55f) * (0.85f + 0.3f * g); c.a = 1f;
                    return new Px { colour = c, height = Fbm(u, v, 64, 153) + 0.3f * g, smooth = k == 3 ? 0.55f : k == 1 ? 0.45f : 0.14f, metal = k == 3 ? 0.85f : 0f };
                }));
                Job(() => skins[(int)M.Canvas] = Cloth("tarp", 512, 256, Vector2.one, (u, v) =>
                {
                    // two tarpaulins side by side: blue plastic on the left half, brown canvas on the right
                    bool blue = u < 0.5f;
                    float a = Fbm(u, v, 6, 157), g = Val(u, v, 256, 163), crease = Fbm(u, v, 16, 167);
                    Color c = blue ? new Color(0.075f, 0.17f, 0.28f) : new Color(0.21f, 0.2f, 0.11f);
                    c = Mix(c, new Color(0.1f, 0.085f, 0.06f), Ramp(0.45f, 0.75f, a) * 0.7f) * (0.45f + 0.35f * g + 0.75f * crease) * (0.82f + 0.18f * Mathf.Abs(Mathf.Sin(u * 2f * Mathf.PI * 160f) * Mathf.Sin(v * 2f * Mathf.PI * 80f)));
                    float hem = Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Min(u, 1f - u));
                    if (hem < 0.012f) c *= 0.55f;
                    if (Mathf.Abs(Mathf.Repeat(v * 3f, 1f) - 0.5f) > 0.485f) c *= 0.75f;
                    float hole = Ramp(0.74f, 0.75f, Fbm(u, v, 9, 173, 5)) * Ramp(0.75f, 0.4f, v);
                    float ragged = v < 0.03f + 0.22f * Ramp(0.4f, 0.8f, Fbm(u, 0.3f, 14, 179, 5)) ? 1f : 0f;
                    c.a = hole > 0.5f || ragged > 0f ? 0f : 1f;
                    return c;
                }));
                Job(() => skins[(int)M.Net] = Cloth("camouflage net", 384, 384, new Vector2(1f, 1f), (u, v) =>
                {
                    // knotted cord in a grid, garnished in patches with scraps of four colours
                    float wu = u + 0.008f * Val(u, v, 9, 181), wv = v + 0.008f * Val(u, v, 9, 182);
                    bool cord = Mathf.Abs(Mathf.Repeat((wu + wv) * 22f, 1f) - 0.5f) > 0.43f || Mathf.Abs(Mathf.Repeat((wu - wv) * 22f, 1f) - 0.5f) > 0.43f;
                    // scraps: little cut leaves
                    float leaf = Val(u + 0.02f * Val(u, v, 40, 186), v + 0.02f * Val(u, v, 40, 187), 46, 191);
                    float patch = Fbm(u, v, 5, 193);
                    bool scrap = leaf > 0.52f - (patch - 0.5f) * 1.5f && patch > 0.36f;
                    float tone = Val(u, v, 11, 197), tone2 = Val(u, v, 17, 198);
                    Color c = tone < 0.38f ? new Color(0.11f, 0.15f, 0.055f) : tone < 0.54f ? new Color(0.27f, 0.22f, 0.1f) : tone2 < 0.5f ? new Color(0.19f, 0.12f, 0.06f) : new Color(0.06f, 0.07f, 0.035f);
                    c *= 0.7f + 0.6f * Val(u, v, 90, 199);
                    if (!scrap) c = new Color(0.1f, 0.085f, 0.055f);
                    c.a = scrap || cord ? 1f : 0f;
                    if (v < 0.25f * Ramp(0.35f, 0.75f, Fbm(u, 0.7f, 8, 211, 5))) c.a = 0f;
                    return c;
                }));
                Job(() => skins[(int)M.Wash] = Cloth("washing", 576, 192, Vector2.one, (u, v) =>
                {
                    Color[] sw = { new Color(0.62f, 0.6f, 0.54f), new Color(0.38f, 0.05f, 0.04f), new Color(0.07f, 0.14f, 0.3f), new Color(0.55f, 0.36f, 0.06f), new Color(0.12f, 0.22f, 0.16f), new Color(0.42f, 0.2f, 0.24f) };
                    int k = Mathf.Min(5, (int)(u * 6f));
                    float x = u * 6f - k, g = Val(u, v, 200, 223), dirt = Ramp(0.45f, 0.75f, Fbm(u, v, 8, 227));
                    Color c = sw[k];
                    if (k == 0 && Mathf.Repeat(x * 9f, 1f) < 0.25f) c = Mix(c, new Color(0.1f, 0.18f, 0.36f), 0.7f);
                    if (k == 3 && (Mathf.Repeat(x * 6f, 1f) < 0.3f || Mathf.Repeat(v * 9f, 1f) < 0.3f)) c *= 0.55f;
                    c = Mix(c, new Color(0.13f, 0.1f, 0.07f), dirt * 0.55f) * (0.8f + 0.3f * g + 0.15f * Mathf.Sin(x * 25f));
                    // torn hems, sleeves cut out of the shirts
                    bool cut = v < 0.05f + 0.1f * Ramp(0.45f, 0.75f, Fbm(u, 0.2f, 40, 229)) || (k % 2 == 1 && v < 0.55f && (x < 0.2f || x > 0.8f));
                    c.a = cut ? 0f : 1f;
                    return c;
                }));
            }
        }
    }
}
