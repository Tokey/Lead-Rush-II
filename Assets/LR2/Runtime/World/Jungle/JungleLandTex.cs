using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The ground, rock and water pictures of the jungle, painted at run time: grain from tiling noise, and leaves,
    /// pebbles, twigs, tree crowns and prints stamped on top. A canvas holds colour, height and cover (alpha); it turns
    /// into an albedo, a normal map and a mask map.
    /// </summary>
    public sealed class JungleLandCanvas
    {
        public readonly int W, H;
        public readonly float[] r, g, b, a, h;

        private static readonly Dictionary<string, Task<JungleLandCanvas>> s_painting = new Dictionary<string, Task<JungleLandCanvas>>();

        /// <summary>Starts painting on a worker thread; the painters are pure math, each with its own seeds.</summary>
        public static void Start(string name, Func<JungleLandCanvas> paint)
        {
            if (!s_painting.ContainsKey(name)) s_painting[name] = Task.Run(paint);
        }

        /// <summary>The finished picture (painted now if nobody started it).</summary>
        public static JungleLandCanvas Take(string name, Func<JungleLandCanvas> paint)
        {
            Start(name, paint);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var done = s_painting[name].Result;
            WaitMs += clock.ElapsedMilliseconds;
            return done;
        }

        /// <summary>For the build report.</summary>
        public static long WaitMs, MakeMs;

        /// <summary>Drops the painted pictures once their textures are made.</summary>
        public static void Release() => s_painting.Clear();

        public JungleLandCanvas(int w, int hgt)
        {
            W = w; H = hgt;
            r = new float[w * hgt]; g = new float[w * hgt]; b = new float[w * hgt]; a = new float[w * hgt]; h = new float[w * hgt];
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int v = x * 374761393 + y * 668265263 + seed * 1442695041;
                v = (v ^ (v >> 13)) * 1274126177;
                return ((v ^ (v >> 16)) & 0xffffff) / 16777216f;
            }
        }

        /// <summary>Noise that repeats over the picture: px, py cells across it.</summary>
        public static float Noise(float u, float v, int px, int py, int seed)
        {
            float x = u * px, y = v * py;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((ix % px) + px) % px, y0 = ((iy % py) + py) % py, x1 = (x0 + 1) % px, y1 = (y0 + 1) % py;
            float p = Hash(x0, y0, seed), q = Hash(x1, y0, seed), s = Hash(x0, y1, seed), t = Hash(x1, y1, seed);
            return p + (q - p) * fx + (s - p + (p - q - s + t) * fx) * fy;
        }

        public static float Fbm(float u, float v, int cells, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, all = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise(u, v, cells << i, cells << i, seed + i * 17) * amp;
                all += amp; amp *= 0.55f;
            }
            return sum / all;
        }

        /// <summary>Fills every pixel: f(u, v) gives colour, height, cover.</summary>
        public JungleLandCanvas Fill(Func<float, float, (Color c, float h)> f)
        {
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    var s = f((x + 0.5f) / W, (y + 0.5f) / H);
                    int i = y * W + x;
                    r[i] = s.c.r; g[i] = s.c.g; b[i] = s.c.b; a[i] = s.c.a; h[i] = s.h;
                }
            });
            return this;
        }

        public enum Shape { Leaf, Stone, Twig, Crown, Print }

        /// <summary>One thing on the ground, wrapped round the picture's edges. rx, ry are half sizes in pixels.</summary>
        public void Stamp(Shape shape, float cx, float cy, float rx, float ry, float turn, Color colour, float height, int seed)
        {
            float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn), reach = Mathf.Max(rx, ry) * 1.3f;
            float under = h[Wrap(Mathf.RoundToInt(cx), Mathf.RoundToInt(cy))];
            for (int y = Mathf.FloorToInt(cy - reach); y <= cy + reach; y++)
                for (int x = Mathf.FloorToInt(cx - reach); x <= cx + reach; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float u = (dx * cs + dy * sn) / rx, v = (-dx * sn + dy * cs) / ry;
                    float cover, top, shade = 1f;
                    switch (shape)
                    {
                        case Shape.Leaf:
                        {
                            float wide = 1f - u * u;
                            if (wide <= 0f) continue;
                            wide = Mathf.Pow(wide, 0.8f) * (1f + 0.25f * u);
                            if (Mathf.Abs(v) >= wide) continue;
                            float vein = Mathf.Abs(v) < 0.09f ? 1f : 0f;
                            cover = 1f;
                            top = height * (0.55f + 0.45f * Mathf.Abs(v) / (wide + 0.01f)) + vein * height * 0.3f + under;
                            shade = 0.82f + 0.25f * Mathf.Abs(v) + vein * 0.25f + (v > 0f ? 0.07f : -0.07f);
                            break;
                        }
                        case Shape.Twig:
                        {
                            float bend = v - 1.6f * u * u + 0.5f;
                            if (Mathf.Abs(u) >= 1f || Mathf.Abs(bend) >= 1f) continue;
                            cover = 1f; top = under + height * (1f - bend * bend); shade = 0.8f + 0.3f * (1f - bend * bend);
                            break;
                        }
                        case Shape.Stone:
                        {
                            float wob = 1f + 0.28f * (Noise(u * 0.4f + 0.5f, v * 0.4f + 0.5f, 5, 5, seed) - 0.5f) * 2f;
                            float q = (u * u + v * v) / (wob * wob);
                            if (q >= 1f) continue;
                            float dome = Mathf.Sqrt(1f - q);
                            cover = 1f; top = under * 0.4f + height * dome;
                            shade = 0.62f + 0.45f * dome + 0.22f * (Noise(dx / W, dy / H, W / 5, H / 5, seed) - 0.5f);
                            break;
                        }
                        case Shape.Crown:
                        {
                            float wob = 1f + 0.55f * (Noise(dx / W, dy / H, W / 14, H / 14, seed) - 0.5f);
                            float q = (u * u + v * v) / (wob * wob);
                            if (q >= 1f) continue;
                            float leaves = Noise(dx / W, dy / H, W / 6, H / 6, seed + 3);
                            float dome = Mathf.Sqrt(1f - q) * (0.75f + 0.5f * leaves);
                            top = height * dome;
                            int i0 = Wrap(x, y);
                            if (top <= h[i0]) continue;
                            cover = 1f; shade = 0.35f + 0.55f * dome + 0.55f * (leaves - 0.5f);
                            break;
                        }
                        default: // boot print: a sole with bars and a heel
                        {
                            float sole = u * u / 1f + v * v / 1f;
                            if (sole >= 1f) continue;
                            if (u > -0.45f && u < -0.25f) continue;
                            bool bar = Mathf.Abs(Mathf.Sin(u * 11f + Mathf.Abs(v) * 2f)) > 0.45f;
                            cover = 0.9f; top = under - height * (bar ? 1f : 0.55f);
                            shade = bar ? 0.62f : 0.9f;
                            break;
                        }
                    }
                    int i = Wrap(x, y);
                    if (shape == Shape.Print) { r[i] *= shade; g[i] *= shade; b[i] *= shade; h[i] = top; a[i] = Mathf.Max(a[i], cover); continue; }
                    r[i] = colour.r * shade; g[i] = colour.g * shade; b[i] = colour.b * shade; a[i] = Mathf.Max(a[i], cover); h[i] = top;
                }
        }

        private int Wrap(int x, int y) => ((y % H + H) % H) * W + (x % W + W) % W;

        /// <summary>Many of the same kind at random places, with colours from a set.</summary>
        public void Scatter(Shape shape, int count, float minR, float maxR, float thin, float height, Color[] colours, int seed)
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float rr = Mathf.Lerp(minR, maxR, (float)(rng.NextDouble() * rng.NextDouble()));
                var c = colours[rng.Next(colours.Length)] * (0.82f + 0.36f * (float)rng.NextDouble());
                Stamp(shape, (float)rng.NextDouble() * W, (float)rng.NextDouble() * H, rr, rr * thin * (0.75f + 0.5f * (float)rng.NextDouble()),
                    (float)rng.NextDouble() * 6.2832f, c, height * (0.6f + 0.8f * (float)rng.NextDouble()), seed + i);
            }
        }

        private static byte B(float v) => (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));

        public Texture2D Albedo(string name, bool clampV = false)
        {
            var px = new Color32[W * H];
            Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { int i = y * W + x; px[i] = new Color32(B(r[i]), B(g[i]), B(b[i]), B(a[i])); } });
            return Make(name, px, false, clampV);
        }

        /// <summary>Normal map from the height, packed as HDRP reads it (x in alpha, y in green).</summary>
        public Texture2D Normal(string name, float strength, bool clampV = false)
        {
            var px = new Color32[W * H];
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    float dx = (h[y * W + (x + 1) % W] - h[y * W + (x + W - 1) % W]) * strength;
                    float dy = (h[((y + 1) % H) * W + x] - h[((y + H - 1) % H) * W + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1f);
                    float k = 1f / Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    px[y * W + x] = new Color32(255, B(n.y * k * 0.5f + 0.5f), 255, B(n.x * k * 0.5f + 0.5f));
                }
            });
            return Make(name, px, true, clampV);
        }

        /// <summary>HDRP mask map: no metal, occlusion in the hollows, smoothness rising in low places.</summary>
        public Texture2D Mask(string name, float low, float high)
        {
            var px = new Color32[W * H];
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float t = Mathf.Clamp01(h[i]);
                    px[i] = new Color32(0, B(0.45f + 0.75f * t), 255, B(Mathf.Lerp(low, high, t)));
                }
            });
            return Make(name, px, true, false);
        }

        public static readonly List<Texture2D> All = new List<Texture2D>();

        public static Texture2D Make(string name, Color32[] px, bool linear, bool clamp)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int w = px.Length > 0 ? Mathf.RoundToInt(Mathf.Sqrt(px.Length)) : 4;
            var t = new Texture2D(w, px.Length / w, TextureFormat.RGBA32, true, linear) { name = "JLand " + name, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            t.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.SetPixels32(px);
            // a running game keeps them as they are: packing them took a second of every build, the memory is some 60 MB
            t.Apply(true, false);
            if (!Application.isPlaying) t.Compress(false);
            t.Apply(false, Application.isPlaying);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            All.Add(t);
            MakeMs += clock.ElapsedMilliseconds;
            return t;
        }

        public static void Forget()
        {
            if (Application.isPlaying) foreach (var t in All) if (t != null) Object.Destroy(t);
            All.Clear();
            s_painting.Clear();
        }
    }
}
