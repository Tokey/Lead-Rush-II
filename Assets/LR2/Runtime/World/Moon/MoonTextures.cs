using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>The surfaces of the moon map, painted at run time (no asset files): regolith with craterlets, hull plates, cloth,
    /// tread plate, foil, solar cells, hazard stripes, signs, screens and the face of the Earth.</summary>
    internal static class MoonTextures
    {
        private static readonly Dictionary<string, Texture2D> s_made = new Dictionary<string, Texture2D>();
        // painted on worker threads, made into textures on the main thread
        private static readonly System.Collections.Concurrent.ConcurrentQueue<(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)> s_painted =
            new System.Collections.Concurrent.ConcurrentQueue<(string, int, int, Color32[], bool, TextureWrapMode)>();

        private static Task<List<(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)>> s_work;

        /// <summary>Starts the painting (or the reading of what an earlier start painted) on worker threads; the map is built
        /// meanwhile and <see cref="PaintAll"/> takes the result.</summary>
        public static void Begin()
        {
            if (s_made.Count > 0 || s_work != null) return;
            string file = CacheFile();      // the path is asked for on the main thread
            s_work = Task.Run(() =>
            {
                var had = ReadCache(file);
                if (had != null) return had;
                Parallel.Invoke(Regolith, Hull, Cloth, Rock, Tread, Foil, Soil, Solar, Hazard, Signs, Screens, LeafPicture, EarthFace);
                var order = new List<(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)>(s_painted);
                while (s_painted.TryDequeue(out _)) { }
                order.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                WriteCache(file, order);
                return order;
            });
        }

        /// <summary>Every surface as a texture; waits for the painting when it is not done.</summary>
        public static void PaintAll()
        {
            if (s_made.Count > 0) return;
            var w = System.Diagnostics.Stopwatch.StartNew();
            Begin();
            var all = s_work.Result;
            s_work = null;
            long waited = w.ElapsedMilliseconds;
            foreach (var p in all) Upload(p.name, p.w, p.h, p.px, p.linear, p.wrap);
            Debug.Log($"[LR2] MOON textures (ms): waited {waited} uploaded {w.ElapsedMilliseconds - waited}");
        }

        public static void Forget()
        {
            if (Application.isPlaying) foreach (var t in s_made.Values) if (t != null) UnityEngine.Object.Destroy(t);
            s_made.Clear();
        }

        // ---------------------------------------------------------------------------------------------- noise

        private static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        /// <summary>Value noise that repeats after per cells.</summary>
        private static float Noise(float x, float y, int per, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((ix % per) + per) % per, y0 = ((iy % per) + per) % per, x1 = (x0 + 1) % per, y1 = (y0 + 1) % per;
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        private static float Fbm(float u, float v, int cells, int oct, int seed)
        {
            float s = 0f, a = 0.5f, sum = 0f;
            for (int o = 0; o < oct; o++)
            {
                s += a * Noise(u * cells, v * cells, cells, seed + o);
                sum += a; a *= 0.55f; cells *= 2;
            }
            return s / sum;
        }

        // ---------------------------------------------------------------------------------------------- upload

        // the painted surfaces kept on disk, one file for this very build of the code (a new build paints anew)
        private static string CacheFile() =>
            System.IO.Path.Combine(Application.temporaryCachePath, "lr2moon_" + typeof(MoonTextures).Module.ModuleVersionId.ToString("N") + ".tex");

        private static List<(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)> ReadCache(string file)
        {
            var all = new List<(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)>();
            try
            {
                if (!System.IO.File.Exists(file)) return null;
                using var r = new System.IO.BinaryReader(System.IO.File.OpenRead(file));
                int count = r.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    string name = r.ReadString();
                    int tw = r.ReadInt32(), th = r.ReadInt32();
                    bool linear = r.ReadBoolean();
                    var wrap = (TextureWrapMode)r.ReadInt32();
                    var px = new Color32[tw * th];
                    var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<Color32>(px));
                    int got = 0;
                    while (got < bytes.Length)
                    {
                        int n = r.BaseStream.Read(bytes.Slice(got));
                        if (n <= 0) return null;
                        got += n;
                    }
                    all.Add((name, tw, th, px, linear, wrap));
                }
            }
            catch (Exception e) { Debug.LogWarning("[LR2] MOON texture cache: " + e.Message); return null; }
            return all;
        }

        private static void WriteCache(string file, List<(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)> all)
        {
            Task.Run(() =>
            {
                try
                {
                    foreach (var old in System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(file), "lr2moon_*.tex")) System.IO.File.Delete(old);
                    using (var w = new System.IO.BinaryWriter(System.IO.File.Create(file + ".part")))
                    {
                        w.Write(all.Count);
                        foreach (var p in all)
                        {
                            w.Write(p.name); w.Write(p.w); w.Write(p.h); w.Write(p.linear); w.Write((int)p.wrap);
                            w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<Color32>(p.px)));
                        }
                    }
                    System.IO.File.Move(file + ".part", file);
                }
                catch (Exception e) { Debug.LogWarning("[LR2] MOON texture cache: " + e.Message); }
            });
        }

        private static void Make(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap = TextureWrapMode.Repeat) =>
            s_painted.Enqueue((name, w, h, px, linear, wrap));

        private static void Upload(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = "moon_" + name, wrapMode = wrap, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(true, false);
            t.Apply(false, true);
            s_made[name] = t;
        }

        private static Color32 Rgb(float r, float g, float b, float a = 1f) =>
            new Color32((byte)(Mathf.Clamp01(r) * 255f), (byte)(Mathf.Clamp01(g) * 255f), (byte)(Mathf.Clamp01(b) * 255f), (byte)(Mathf.Clamp01(a) * 255f));

        private static Color32 Grey(float v, float warm = 0f) => Rgb(v + warm, v + warm * 0.4f, v - warm * 0.4f);

        /// <summary>Normal map out of a repeating height field; strength is height in texels.</summary>
        private static Color32[] Normals(float[] h, int n, float strength)
        {
            var px = new Color32[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n]) * 0.5f * strength;
                    float dy = (h[((y + 1) % n) * n + x] - h[((y + n - 1) % n) * n + x]) * 0.5f * strength;
                    float inv = 1f / Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    px[y * n + x] = Rgb(0.5f - dx * inv * 0.5f, 0.5f - dy * inv * 0.5f, 0.5f + inv * 0.5f);
                }
            });
            return px;
        }

        public static Texture2D Get(string key)
        {
            PaintAll();
            return s_made.TryGetValue(key, out var t) ? t : null;
        }

        // ---------------------------------------------------------------------------------------------- surfaces

        private static void Regolith()
        {
            const int n = 1024;
            var h = new float[n * n];
            var tone = new float[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float grain = Hash(x, y, 7);
                    float clod = Fbm(u, v, 170, 2, 11), broad = Fbm(u, v, 5, 4, 23);
                    // powder: all the relief is small; anything broad and regular reads as ripples in wet sand
                    h[y * n + x] = clod * 2.6f + grain * 0.7f;
                    tone[y * n + x] = 0.40f + (broad - 0.5f) * 0.13f + (clod - 0.5f) * 0.11f + (grain - 0.5f) * 0.13f;
                }
            });
            var rng = new System.Random(77);
            // craterlets of all sizes (many small, few large), with a raised rim and paler thrown-out dust
            for (int i = 0; i < 2600; i++)
            {
                float r = 2f + 48f * Mathf.Pow((float)rng.NextDouble(), 7f);
                int cx = rng.Next(n), cy = rng.Next(n);
                float depth = r * (0.16f + 0.2f * (float)rng.NextDouble()), fresh = (float)rng.NextDouble();
                int R = (int)(r * 1.7f) + 1;
                for (int dy = -R; dy <= R; dy++)
                    for (int dx = -R; dx <= R; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                        if (d > 1.7f) continue;
                        int k = (((cy + dy) % n + n) % n) * n + ((cx + dx) % n + n) % n;
                        float rim = Mathf.Exp(-(d - 1.05f) * (d - 1.05f) * 14f);
                        h[k] += (d < 1f ? -depth * 0.8f * (1f - d * d) : 0f) + depth * 0.3f * rim;
                        tone[k] += rim * 0.06f * fresh * fresh - (d < 0.8f ? 0.025f * (1f - fresh) : 0f);
                    }
            }
            // small stones
            for (int i = 0; i < 9000; i++)
            {
                float r = 0.8f + 4.6f * Mathf.Pow((float)rng.NextDouble(), 6f);
                int cx = rng.Next(n), cy = rng.Next(n), R = (int)r + 1;
                float lift = ((float)rng.NextDouble() - 0.55f) * 0.2f;
                for (int dy = -R; dy <= R; dy++)
                    for (int dx = -R; dx <= R; dx++)
                    {
                        float d2 = (dx * dx + dy * dy) / (r * r);
                        if (d2 > 1f) continue;
                        int k = (((cy + dy) % n + n) % n) * n + ((cx + dx) % n + n) % n;
                        h[k] += r * 0.9f * Mathf.Sqrt(1f - d2);
                        tone[k] += lift;
                    }
            }
            var px = new Color32[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = Grey(tone[i], 0.006f);
            Make("regolith", n, n, px, false);
            Make("regolith_n", n, n, Normals(h, n, 0.5f), true);
        }

        private static void Rock()
        {
            const int n = 512;
            var h = new float[n * n];
            var px = new Color32[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float broad = Fbm(u, v, 4, 5, 33), ridge = 1f - Mathf.Abs(Fbm(u, v, 9, 4, 35) - 0.5f) * 2f, grain = Hash(x, y, 13);
                    float crack = Mathf.Clamp01((ridge - 0.93f) * 16f) * Mathf.Clamp01((broad - 0.4f) * 5f);
                    h[y * n + x] = broad * 34f + ridge * ridge * 10f - crack * 3f + grain * 0.8f;
                    px[y * n + x] = Grey(0.42f + (broad - 0.5f) * 0.46f + (grain - 0.5f) * 0.18f + (grain > 0.985f ? 0.2f : 0f) - crack * 0.14f, 0.006f);
                }
            });
            Make("rock", n, n, px, false);
            Make("rock_n", n, n, Normals(h, n, 0.95f), true);
        }

        private static void Hull()
        {
            const int n = 512;                       // 2.4 m of wall: plates 1.2 x 0.8 m
            var h = new float[n * n];
            var px = new Color32[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    int row = (int)(v * 3f);
                    float cu = (u * 2f + (row % 2) * 0.5f) % 1f, cv = (v * 3f) % 1f;
                    int col = (int)(u * 2f + (row % 2) * 0.5f) % 2;
                    float ex = Mathf.Min(cu, 1f - cu) * n / 2f, ey = Mathf.Min(cv, 1f - cv) * n / 3f;
                    float edge = Mathf.Min(ex, ey);
                    float seam = edge < 1.8f ? 1f : 0f;
                    // bolts along the edges of the plates
                    float bx = Mathf.Abs((x % 32) - 16f), by = Mathf.Abs((y % 32) - 16f);
                    float bolt = 0f;
                    if (Mathf.Abs(ey - 9f) < 4f && bx < 4f) bolt = Mathf.Max(0f, 1f - (bx * bx + (ey - 9f) * (ey - 9f)) / 14f);
                    if (Mathf.Abs(ex - 9f) < 4f && by < 4f) bolt = Mathf.Max(bolt, 1f - (by * by + (ex - 9f) * (ex - 9f)) / 14f);
                    float dirt = Fbm(u, v, 5, 5, 41), streak = Fbm(u * 8f, v, 8, 3, 43), scratch = Noise(u * 256f + v * 40f, v * 24f, 256, 9);
                    float plate = Hash(col, row, 3);
                    float t = 0.80f + (plate - 0.5f) * 0.10f - Mathf.Max(0f, dirt - 0.5f) * 0.55f - Mathf.Max(0f, streak - 0.6f) * 0.3f
                              - seam * 0.42f - Mathf.Clamp01(1f - edge / 14f) * 0.10f * dirt + (scratch > 0.86f ? 0.10f : 0f) + bolt * 0.08f + (Hash(x, y, 5) - 0.5f) * 0.05f;
                    px[y * n + x] = Grey(t, dirt > 0.62f ? (dirt - 0.62f) * 0.12f : 0f);
                    h[y * n + x] = -seam * 2.2f + bolt * 2f + Mathf.Clamp01(edge / 7f) * 1.2f + dirt * 0.8f - (scratch > 0.9f ? 0.4f : 0f);
                }
            });
            Make("hull", n, n, px, false);
            Make("hull_n", n, n, Normals(h, n, 0.9f), true);
        }

        private static void Cloth()
        {
            // 1.8 mm a texel on the bags: the weave is 7 mm from thread to thread and faint. At 256 texels and threads of 1 cm it stood
            // on a bag at arm's length as a coarse chequer
            const int n = 512;
            var h = new float[n * n];
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float weave = ((x / 2 + y / 2) % 2 == 0 ? 1f : 0f), wr = Fbm(u, v, 5, 4, 51), stain = Fbm(u, v, 3, 4, 53);
                    px[y * n + x] = Grey(0.715f + (wr - 0.5f) * 0.3f + weave * 0.03f - Mathf.Max(0f, stain - 0.55f) * 0.6f, 0.02f);
                    h[y * n + x] = wr * 32f + weave * 0.45f;      // twice the height for twice the texels: the folds slope as before
                }
            Make("cloth", n, n, px, false);
            Make("cloth_n", n, n, Normals(h, n, 0.8f), true);
        }

        private static void Tread()
        {
            const int n = 256;                       // 1 m of floor
            var h = new float[n * n];
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int cx = x / 32, cy = y / 32;
                    float lx = (x % 32) - 16f, ly = (y % 32) - 16f;
                    float a = ((cx + cy) % 2 == 0) ? (lx + ly) * 0.707f : (lx - ly) * 0.707f, b = ((cx + cy) % 2 == 0) ? (lx - ly) * 0.707f : (lx + ly) * 0.707f;
                    float bar = Mathf.Clamp01(1.6f - (a * a / 110f + b * b / 9f));
                    bool seam = x % 256 < 3 || y % 256 < 3;
                    float wear = Fbm(x / (float)n, y / (float)n, 4, 5, 61);
                    px[y * n + x] = Grey((seam ? 0.25f : 0.62f) + bar * 0.16f * wear * 1.6f - Mathf.Max(0f, wear - 0.5f) * 0.4f + (Hash(x, y, 8) - 0.5f) * 0.05f);
                    h[y * n + x] = seam ? -3f : bar * 2.5f + wear;
                }
            Make("tread", n, n, px, false);
            Make("tread_n", n, n, Normals(h, n, 1f), true);
        }

        private static void Foil()
        {
            const int n = 256;
            var h = new float[n * n];
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float a = Mathf.Abs(Fbm(u, v, 7, 3, 71) - 0.5f), b = Mathf.Abs(Fbm(u, v, 13, 3, 73) - 0.5f);
                    px[y * n + x] = Grey(0.80f + a * 0.5f);
                    h[y * n + x] = a * 60f + b * 30f;
                }
            Make("foil", n, n, px, false);
            Make("foil_n", n, n, Normals(h, n, 0.8f), true);
        }

        private static void Soil()
        {
            const int n = 256;
            var h = new float[n * n];
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float f = Fbm(u, v, 24, 4, 81);
                    float t = 0.14f + (f - 0.5f) * 0.3f + (Hash(x, y, 2) > 0.97f ? 0.25f : 0f);
                    px[y * n + x] = Rgb(t * 1.35f, t, t * 0.68f);
                    h[y * n + x] = f * 18f + Hash(x, y, 4);
                }
            Make("soil", n, n, px, false);
            Make("soil_n", n, n, Normals(h, n, 0.8f), true);
        }

        private static void Solar()
        {
            const int n = 512;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int cx = x % 64, cy = y % 64;
                    bool gap = cx < 3 || cy < 3;
                    bool wire = !gap && (cx % 16 == 8);
                    bool corner = !gap && Mathf.Min(cx - 3, 63 - cx) + Mathf.Min(cy - 3, 63 - cy) < 7;
                    float v = Hash(x / 64, y / 64, 6) * 0.06f + Fbm(x / (float)n, y / (float)n, 4, 4, 91) * 0.08f;
                    px[y * n + x] = gap || corner ? Grey(0.55f) : wire ? Grey(0.42f) : Rgb(0.03f + v * 0.5f, 0.05f + v * 0.7f, 0.13f + v);
                }
            Make("solar", n, n, px, false);
        }

        private static void Hazard()
        {
            const int n = 256;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float wear = Fbm(x / (float)n, y / (float)n, 6, 5, 95);
                    bool yellow = ((x + y) / 32) % 2 == 0;
                    Color c = yellow ? new Color(0.80f, 0.56f, 0.06f) : new Color(0.05f, 0.05f, 0.05f);
                    if (wear > 0.62f) c = Color.Lerp(c, new Color(0.35f, 0.34f, 0.33f), (wear - 0.62f) * 6f);
                    px[y * n + x] = c * (0.8f + wear * 0.35f);
                }
            Make("hazard", n, n, px, false);
        }

        // the leaves of the beds side by side, the stalk at the bottom; what is not leaf is transparent but has the leaf's colour (no pale rims)
        private static void LeafPicture()
        {
            const int w = 1024, h = 512;
            var px = new Color32[w * h];
            var from = new[] { 0, 192, 384, 640, 704, 768, 928, 1024 };
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int k = 0;
                    while (x >= from[k + 1]) k++;
                    float u = (x - from[k] + 0.5f) / (from[k + 1] - from[k]) * 2f - 1f, v = (y + 0.5f) / h;
                    px[y * w + x] = LeafDot(k, u, v, x / (float)w, v, Hash(x, y, 17));
                }
            });
            Make("leaf", w, h, px, false, TextureWrapMode.Clamp);
        }

        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // u across from -1 to 1, v along from 0 to 1; gu and gv carry the noise
        private static Color32 LeafDot(int kind, float u, float v, float gu, float gv, float grain)
        {
            float off = Mathf.Abs(u), blot = Fbm(gu * 2f, gv, 9, 4, 131), fine = Fbm(gu * 2f, gv, 46, 3, 137);
            float inside, rib, vein;            // how far within the edge (in parts of the half width), main rib, side veins
            Color deep, pale, line;
            if (kind == 2)                      // a compound leaf: toothed leaflets in pairs on a stalk and one at the end
            {
                float px = u * 0.42f, py = v;
                inside = 0.035f - Mathf.Abs(px) * 2.4f;
                if (v > 0.66f) inside = -1f;
                rib = Mathf.Clamp01(1f - Mathf.Abs(px) * 70f) * (v < 0.66f ? 1f : 0f);
                vein = 0f;
                float shade = 0f;
                for (int i = 0; i < 9; i++)
                {
                    bool end = i == 8;
                    int pair = i / 2;
                    float sg = i % 2 == 0 ? -1f : 1f, y0 = end ? 0.60f : 0.13f + pair * 0.135f + (sg > 0f ? 0.022f : 0f);
                    float ang = end ? 0f : sg * (1.18f - pair * 0.13f), size = end ? 0.395f : pair == 0 ? 0.24f : pair == 1 ? 0.36f : pair == 2 ? 0.37f : 0.30f;
                    float dx = px, dy = py - y0, s = Mathf.Sin(ang), c = Mathf.Cos(ang);
                    float al = (dx * s + dy * c) / size, ac = (dx * c - dy * s) / size;
                    if (al < 0f || al > 1f) continue;
                    float tooth = Mathf.Repeat(al * 5.5f - Mathf.Abs(ac) * 2.2f, 1f);
                    float half = 0.29f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(al, 0.72f)), 0.85f) * (0.76f + 0.34f * tooth) + 0.006f;
                    float into = (half - Mathf.Abs(ac)) * size;
                    if (into <= inside) continue;
                    inside = into;
                    rib = Mathf.Clamp01(1f - Mathf.Abs(ac) * 42f);
                    vein = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(al * 5.5f - Mathf.Abs(ac) * 2.2f + 0.5f, 1f) - 0.5f) * 10f);
                    shade = (i * 0.37f) % 1f - 0.5f;
                }
                inside *= 16f;
                deep = new Color(0.17f, 0.34f, 0.09f) * (1f + shade * 0.25f); pale = new Color(0.30f, 0.50f, 0.15f); line = new Color(0.46f, 0.60f, 0.28f);
            }
            else if (kind == 3 || kind == 4)    // a blade: lines along it
            {
                float half = Mathf.Min(0.97f, 0.55f + v * 3f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Pow(v, 2.6f)), 0.8f);
                inside = (half - off) * 2f;
                rib = Mathf.Clamp01(1f - off * 7f) * 0.7f;
                vein = 0.5f + 0.5f * Mathf.Sin(u * 34f);
                bool straw = kind == 4;
                deep = straw ? new Color(0.46f, 0.42f, 0.18f) : new Color(0.22f, 0.38f, 0.11f); pale = straw ? new Color(0.66f, 0.58f, 0.29f) : new Color(0.34f, 0.52f, 0.17f);
                line = straw ? new Color(0.74f, 0.68f, 0.42f) : new Color(0.44f, 0.60f, 0.27f);
                float dry = Smooth(0.72f, 0.98f, v + (blot - 0.5f) * 0.3f);
                deep = Color.Lerp(deep, new Color(0.50f, 0.40f, 0.18f), dry); pale = Color.Lerp(pale, new Color(0.62f, 0.52f, 0.26f), dry);
            }
            else if (kind == 6)                 // a young leaf: a plain oval on a short stalk
            {
                float half = v < 0.1f ? 0.1f : 0.1f + 0.85f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01((v - 0.1f) / 0.9f)), 0.62f) * (1f - (v - 0.5f) * 0.25f);
                inside = half - off;
                rib = Mathf.Clamp01(1f - off * 16f) * (1f - v * 0.5f);
                vein = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(v * 6f - off * 1.6f, 1f) - 0.5f) * 9f) * 0.7f;
                deep = new Color(0.25f, 0.45f, 0.12f); pale = new Color(0.38f, 0.58f, 0.19f); line = new Color(0.52f, 0.68f, 0.34f);
            }
            else                                // lettuce, fresh and pale, and a wilted one
            {
                bool dead = kind == 5;
                float round = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01(v), 1.35f))), 0.55f);
                float edge = Mathf.Sin(v * 47f + Mathf.Sign(u) * 1.3f + blot * 6f) * 0.035f + Mathf.Sin(v * 101f + blot * 9f) * 0.018f + (fine - 0.5f) * 0.06f;
                float half = Mathf.Lerp(0.15f, 0.9f, Smooth(0.04f, 0.5f, v)) * Mathf.Lerp(1f, round, Smooth(0.45f, 0.75f, v)) + edge * Smooth(0.12f, 0.35f, v);
                if (dead) half -= Mathf.Max(0f, Fbm(gu * 2f, gv, 13, 3, 151) - 0.55f) * 1.6f;
                inside = half - off;
                float wide = 0.13f * (1f - v) + 0.012f;
                rib = Mathf.Clamp01((wide - off) / (wide * 0.45f));
                // side veins leave the rib at a slant, bend towards the tip and fork into a net
                float run = v * 7.5f - off * 2.6f + off * off * 0.9f + (blot - 0.5f) * 0.7f;
                vein = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(run + (u > 0f ? 0.4f : 0f), 1f) - 0.5f) * (9f + off * 14f));
                vein = Mathf.Max(vein, Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(run * 2.7f + off * 11f, 1f) - 0.5f) * 11f) * 0.45f);
                float heart = Smooth(0.5f, 0.05f, v) * 0.75f;
                if (dead) { deep = new Color(0.36f, 0.31f, 0.10f); pale = new Color(0.58f, 0.50f, 0.20f); line = new Color(0.68f, 0.60f, 0.36f); }
                else
                {
                    deep = kind == 0 ? new Color(0.19f, 0.40f, 0.09f) : new Color(0.34f, 0.53f, 0.15f);
                    pale = kind == 0 ? new Color(0.33f, 0.56f, 0.17f) : new Color(0.50f, 0.68f, 0.27f);
                    line = new Color(0.66f, 0.77f, 0.46f);
                    deep = Color.Lerp(deep, line * 0.9f, heart); pale = Color.Lerp(pale, line, heart);
                }
            }
            // between the veins the leaf stands up in small cushions: light on top, dark in the seams
            Color col = Color.Lerp(deep, pale, Mathf.Clamp01(0.5f + (blot - 0.5f) * 1.5f + (fine - 0.5f) * 0.9f));
            col = Color.Lerp(col, line, Mathf.Clamp01(rib * 0.85f + vein * 0.34f));
            float rim = 1f - Smooth(0.0f, 0.12f, inside);
            if (kind == 5) col = Color.Lerp(col, new Color(0.26f, 0.16f, 0.07f), rim * 0.8f + Mathf.Clamp01((blot - 0.56f) * 6f) * 0.7f);
            else col = Color.Lerp(col, deep * 0.85f, rim * 0.4f);
            col *= 0.95f + (grain - 0.5f) * 0.1f;
            return Rgb(col.r, col.g, col.b, Mathf.Clamp01(0.5f + inside * (kind == 2 ? 9f : 14f)));
        }

        // ---------------------------------------------------------------------------------------------- signs and screens

        private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-!.:%/";
        private static readonly string[] Glyphs =
        {
            "0E11111F111111", "1E11111E11111E", "0E11101010110E", "1E11111111111E", "1F10101E10101F", "1F10101E101010", "0E11101713110F",
            "1111111F111111", "0E04040404040E", "0702020202120C", "11121418141211", "1010101010101F", "111B1515111111", "11111915131111",
            "0E11111111110E", "1E11111E101010", "0E11111115120D", "1E11111E141211", "0F10100E01011E", "1F040404040404", "1111111111110E",
            "11111111110A04", "1111111515150A", "11110A040A1111", "1111110A040404", "1F01020408101F",
            "0E11131519110E", "040C040404040E", "0E11010204081F", "1F02040201110E", "02060A121F0202", "1F101E0101110E", "0608101E11110E",
            "1F010204080808", "0E11110E11110E", "0E11110F01020C", "0000001F000000", "04040404040004",
            "00000000000C0C", "000C0C000C0C00", "18190204081303", "01010204081010",
        };

        public static readonly string[] SignText =
        {
            "DANGER VACUUM", "AIRLOCK 1", "AIRLOCK 2", "CHECK SUIT SEAL", "HAB A - GROW BAY", "OPS B - COMMAND", "HANGAR - LIFT 3", "HIGH VOLTAGE!",
        };

        /// <summary>Row i of the sign atlas (eight rows).</summary>
        public static Rect SignRect(int i) => new Rect(0f, 1f - (i + 1) / 8f + 0.004f, 1f, 1f / 8f - 0.008f);

        private static void Signs()
        {
            const int w = 512, h = 512, rh = 64;
            var px = new Color32[w * h];
            for (int row = 0; row < 8; row++)
            {
                bool warn = row == 0 || row == 7 || row == 3;
                Color32 back = warn ? Rgb(0.78f, 0.55f, 0.05f) : Rgb(0.72f, 0.72f, 0.69f), ink = Rgb(0.05f, 0.05f, 0.05f);
                int y0 = h - (row + 1) * rh;
                for (int y = 0; y < rh; y++)
                    for (int x = 0; x < w; x++)
                    {
                        bool rim = y < 5 || y >= rh - 5 || x < 5 || x >= w - 5;
                        float wear = Fbm(x / (float)w, y / (float)w + row, 16, 4, 97);
                        Color32 c = rim ? ink : back;
                        if (wear > 0.64f) c = Color32.Lerp(c, Grey(0.3f), (wear - 0.64f) * 5f);
                        px[(y0 + y) * w + x] = c;
                    }
                string s = SignText[row];
                int sc = Mathf.Min(5, (w - 30) / (s.Length * 6));
                int left = (w - s.Length * 6 * sc) / 2, top = y0 + (rh + 7 * sc) / 2;
                for (int i = 0; i < s.Length; i++)
                {
                    int g = Letters.IndexOf(s[i]);
                    if (g < 0) continue;
                    for (int gy = 0; gy < 7; gy++)
                    {
                        int bits = Convert.ToInt32(Glyphs[g].Substring(gy * 2, 2), 16);
                        for (int gx = 0; gx < 5; gx++)
                            if ((bits & (16 >> gx)) != 0)
                                for (int a = 0; a < sc; a++)
                                    for (int b = 0; b < sc; b++)
                                        px[(top - gy * sc - a - 1) * w + left + (i * 6 + gx) * sc + b] = ink;
                    }
                }
            }
            Make("signs", w, h, px, false, TextureWrapMode.Clamp);
        }

        private static void Text(Color32[] px, int w, int h, int x, int top, int sc, string s, Color32 ink)
        {
            for (int i = 0; i < s.Length; i++)
            {
                int g = Letters.IndexOf(s[i]);
                if (g < 0) continue;
                for (int gy = 0; gy < 7; gy++)
                {
                    int bits = Convert.ToInt32(Glyphs[g].Substring(gy * 2, 2), 16);
                    for (int gx = 0; gx < 5; gx++)
                        if ((bits & (16 >> gx)) != 0)
                            for (int a = 0; a < sc; a++)
                                for (int b = 0; b < sc; b++)
                                {
                                    int X = x + (i * 6 + gx) * sc + b, Y = top - gy * sc - a - 1;
                                    if (X >= 0 && X < w && Y >= 0 && Y < h) px[Y * w + X] = ink;
                                }
                }
            }
        }

        // two panels side by side: life support readings (left), the plan of the base (right)
        private static void Screens()
        {
            const int w = 512, h = 256;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) px[y * w + x] = y % 4 == 0 || x % 32 == 0 || y % 32 == 0 ? Rgb(0.012f, 0.055f, 0.06f) : Rgb(0.004f, 0.022f, 0.028f);
            void Fill(int x0, int y0, int bw, int bh, Color32 c)
            {
                for (int y = Mathf.Max(0, y0); y < y0 + bh && y < h; y++)
                    for (int x = Mathf.Max(0, x0); x < x0 + bw && x < w; x++) px[y * w + x] = c;
            }
            void Frame(int x0, int y0, int bw, int bh, Color32 c) { Fill(x0, y0, bw, 2, c); Fill(x0, y0 + bh - 2, bw, 2, c); Fill(x0, y0, 2, bh, c); Fill(x0 + bw - 2, y0, 2, bh, c); }
            var teal = Rgb(0.30f, 0.92f, 0.80f); var dim = Rgb(0.10f, 0.36f, 0.34f); var amber = Rgb(0.98f, 0.66f, 0.12f); var red = Rgb(0.95f, 0.18f, 0.10f);

            Frame(4, 4, 248, 248, dim);
            Fill(8, 220, 240, 28, dim);
            Text(px, w, h, 16, 244, 3, "LIFE SUPPORT", Rgb(0.85f, 1f, 0.96f));
            var rows = new (string name, string val, float bar)[] { ("O2", "20.9%", 0.82f), ("CO2", "0.6%", 0.34f), ("KPA", "101.3", 0.90f), ("TEMP", "20.5", 0.55f), ("H2O", "64%", 0.64f), ("PWR", "38%", 0.38f) };
            for (int i = 0; i < rows.Length; i++)
            {
                int y = 204 - i * 28;
                var c = i == 5 ? amber : teal;
                Text(px, w, h, 14, y, 2, rows[i].name, c);
                Frame(70, y - 14, 104, 14, dim);
                for (int k = 0; k < (int)(rows[i].bar * 14); k++) Fill(73 + k * 7, y - 11, 5, 8, c);
                Text(px, w, h, 182, y, 2, rows[i].val, c);
            }
            Fill(12, 14, 232, 22, red);
            Text(px, w, h, 20, 32, 2, "SEAL B-2 LEAKING", Rgb(1f, 0.92f, 0.85f));

            Frame(260, 4, 248, 248, dim);
            Text(px, w, h, 272, 244, 3, "SELENA BASE", teal);
            // plan: x east to the right, z north up
            int Mx(float x) => 376 + (int)(x * 2.9f);
            int My(float z) => 120 + (int)(z * 2.9f);
            void Ring(float cx, float cz, float r, Color32 c)
            {
                for (float a = 0f; a < 6.29f; a += 0.02f) Fill(Mx(cx + Mathf.Cos(a) * r), My(cz + Mathf.Sin(a) * r), 2, 2, c);
            }
            void Line(float x0, float z0, float x1, float z1, Color32 c)
            {
                for (float t = 0f; t <= 1f; t += 0.01f) Fill(Mx(Mathf.Lerp(x0, x1, t)), My(Mathf.Lerp(z0, z1, t)), 3, 3, c);
            }
            Ring(0f, 0f, 10.5f, teal); Ring(-10f, 21f, 7.5f, teal); Ring(10f, -21f, 7.5f, amber);
            Line(-4.4f, 9.3f, -6.9f, 14.5f, teal); Line(4.4f, -9.3f, 6.9f, -14.5f, teal); Line(-16f, 0f, -10.5f, 0f, teal); Line(10.5f, 0f, 18f, 0f, teal);
            Line(18f, -15f, 37f, -15f, teal); Line(37f, -15f, 37f, 15f, teal); Line(37f, 15f, 18f, 15f, teal); Line(18f, 15f, 18f, -15f, teal);
            Fill(Mx(-2f), My(-2f), 12, 12, amber);
            Text(px, w, h, 272, 34, 2, "SECTOR 2  LOCKDOWN", amber);
            Make("screens", w, h, px, false, TextureWrapMode.Clamp);
        }

        // ---------------------------------------------------------------------------------------------- the Earth

        /// <summary>The face of the Earth (equirectangular): oceans, continents, deserts, ice and swirled clouds. The sun and the
        /// sphere make the day and night side.</summary>
        public static Texture2D Earth() => Get("earth");

        private static void EarthFace()
        {
            const int w = 512, h = 256;
            var px = new Color32[w * h];
            Parallel.For(0, h, y =>
            {
                float lat = (y / (float)(h - 1) - 0.5f) * Mathf.PI;
                float cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
                for (int x = 0; x < w; x++)
                {
                    float lon = x / (float)w * Mathf.PI * 2f;
                    var p = new Vector3(cl * Mathf.Cos(lon), sl, cl * Mathf.Sin(lon));
                    var warp = new Vector3(Fbm3(p * 2.2f, 4, 1), Fbm3(p * 2.2f, 4, 2), Fbm3(p * 2.2f, 4, 3)) - Vector3.one * 0.5f;
                    float land = Fbm3(p * 1.7f + warp * 1.6f, 6, 4);
                    float dry = Fbm3(p * 3.1f + warp, 5, 8), ridge = Fbm3(p * 9f, 4, 12);
                    Color c;
                    if (land > 0.535f)
                    {
                        float arid = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Abs(lat) - 0.42f) * 2.6f + (dry - 0.5f) * 3f);
                        c = Color.Lerp(new Color(0.07f, 0.17f, 0.06f), new Color(0.55f, 0.40f, 0.20f), arid);
                        c = Color.Lerp(c, new Color(0.22f, 0.17f, 0.11f), Mathf.Clamp01((ridge - 0.55f) * 5f));
                        c = Color.Lerp(new Color(0.30f, 0.32f, 0.22f), c, Mathf.Clamp01((land - 0.535f) * 40f));
                    }
                    else c = Color.Lerp(new Color(0.015f, 0.055f, 0.16f), new Color(0.04f, 0.22f, 0.34f), Mathf.Clamp01((land - 0.49f) * 22f));
                    float ice = Mathf.Clamp01((Mathf.Abs(sl) - 0.86f + (ridge - 0.5f) * 0.25f) * 14f);
                    c = Color.Lerp(c, new Color(0.86f, 0.89f, 0.92f), ice);
                    // clouds: stretched along the latitudes, curled by a second warp
                    var cw = new Vector3(Fbm3(p * 3.4f, 4, 21), Fbm3(p * 3.4f, 4, 22), Fbm3(p * 3.4f, 4, 23)) - Vector3.one * 0.5f;
                    var q = new Vector3(p.x, p.y * 2.4f, p.z) * 2.6f + cw * 3.4f;
                    float cloud = Mathf.Clamp01((Fbm3(q, 6, 30) - 0.47f) * 4.2f + (Mathf.Exp(-lat * lat * 40f) + Mathf.Exp(-(Mathf.Abs(lat) - 0.95f) * (Mathf.Abs(lat) - 0.95f) * 14f)) * 0.22f - 0.08f);
                    c = Color.Lerp(c, new Color(0.92f, 0.93f, 0.94f), cloud * 0.95f);
                    c.a = 1f;
                    px[y * w + x] = c;
                }
            });
            Make("earth", w, h, px, false, TextureWrapMode.Repeat);
        }

        private static float Noise3(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float At(int k) => Mathf.LerpUnclamped(
                Mathf.LerpUnclamped(Hash(x, y + k * 57, seed), Hash(x + 1, y + k * 57, seed), fx),
                Mathf.LerpUnclamped(Hash(x, y + 1 + k * 57, seed), Hash(x + 1, y + 1 + k * 57, seed), fx), fy);
            return Mathf.LerpUnclamped(At(z), At(z + 1), fz);
        }

        private static float Fbm3(Vector3 p, int oct, int seed)
        {
            float s = 0f, a = 0.5f, sum = 0f;
            for (int o = 0; o < oct; o++)
            {
                s += a * Noise3(p, seed * 13 + o);
                sum += a; a *= 0.55f; p *= 2.03f;
            }
            return s / sum;
        }
    }
}
