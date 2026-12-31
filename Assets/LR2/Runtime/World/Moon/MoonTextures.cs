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

        private static Texture2D Make(string name, int w, int h, Color32[] px, bool linear, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = "moon_" + name, wrapMode = wrap, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(true, false);
            t.Compress(false);
            t.Apply(false, true);
            s_made[name] = t;
            return t;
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
            if (s_made.TryGetValue(key, out var t) && t != null) return t;
            switch (key)
            {
                case "regolith": case "regolith_n": Regolith(); break;
                case "hull": case "hull_n": Hull(); break;
                case "cloth": case "cloth_n": Cloth(); break;
                case "rock": case "rock_n": Rock(); break;
                case "tread": case "tread_n": Tread(); break;
                case "foil": case "foil_n": Foil(); break;
                case "soil": case "soil_n": Soil(); break;
                case "solar": Solar(); break;
                case "hazard": Hazard(); break;
                case "signs": Signs(); break;
                case "screens": Screens(); break;
            }
            return s_made.TryGetValue(key, out t) ? t : null;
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
                    float fine = Fbm(u, v, 64, 3, 11), broad = Fbm(u, v, 6, 4, 23);
                    h[y * n + x] = fine * 5f + broad * 3.5f + grain * 0.9f;
                    tone[y * n + x] = 0.40f + (broad - 0.5f) * 0.16f + (fine - 0.5f) * 0.14f + (grain - 0.5f) * 0.14f;
                }
            });
            var rng = new System.Random(77);
            // craterlets of all sizes (many small, few large), with a raised rim and paler thrown-out dust
            for (int i = 0; i < 1500; i++)
            {
                float r = 2.2f + 60f * Mathf.Pow((float)rng.NextDouble(), 9f);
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
                        h[k] += (d < 1f ? -depth * (1f - d * d) : 0f) + depth * 0.38f * rim;
                        tone[k] += rim * 0.07f * fresh - (d < 0.8f ? 0.03f * (1f - fresh) : 0f);
                    }
            }
            // small stones
            for (int i = 0; i < 5200; i++)
            {
                float r = 1f + 4f * Mathf.Pow((float)rng.NextDouble(), 5f);
                int cx = rng.Next(n), cy = rng.Next(n), R = (int)r + 1;
                float lift = ((float)rng.NextDouble() - 0.35f) * 0.16f;
                for (int dy = -R; dy <= R; dy++)
                    for (int dx = -R; dx <= R; dx++)
                    {
                        float d2 = (dx * dx + dy * dy) / (r * r);
                        if (d2 > 1f) continue;
                        int k = (((cy + dy) % n + n) % n) * n + ((cx + dx) % n + n) % n;
                        h[k] += r * 1.1f * Mathf.Sqrt(1f - d2);
                        tone[k] += lift;
                    }
            }
            var px = new Color32[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = Grey(tone[i], 0.006f);
            Make("regolith", n, n, px, false);
            Make("regolith_n", n, n, Normals(h, n, 0.42f), true);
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
                    px[y * n + x] = Grey(0.42f + (broad - 0.5f) * 0.3f + (grain - 0.5f) * 0.14f + (grain > 0.985f ? 0.2f : 0f) - crack * 0.14f, 0.006f);
                }
            });
            Make("rock", n, n, px, false);
            Make("rock_n", n, n, Normals(h, n, 0.6f), true);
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
            const int n = 256;
            var h = new float[n * n];
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float weave = ((x / 3 + y / 3) % 2 == 0 ? 1f : 0f), wr = Fbm(u, v, 5, 4, 51), stain = Fbm(u, v, 3, 4, 53);
                    px[y * n + x] = Grey(0.70f + (wr - 0.5f) * 0.3f + weave * 0.06f - Mathf.Max(0f, stain - 0.55f) * 0.6f, 0.02f);
                    h[y * n + x] = wr * 16f + weave * 0.8f;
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

        // ---------------------------------------------------------------------------------------------- signs and screens

        private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-!";
        private static readonly string[] Glyphs =
        {
            "0E11111F111111", "1E11111E11111E", "0E11101010110E", "1E11111111111E", "1F10101E10101F", "1F10101E101010", "0E11101713110F",
            "1111111F111111", "0E04040404040E", "0702020202120C", "11121418141211", "1010101010101F", "111B1515111111", "11111915131111",
            "0E11111111110E", "1E11111E101010", "0E11111115120D", "1E11111E141211", "0F10100E01011E", "1F040404040404", "1111111111110E",
            "11111111110A04", "1111111515150A", "11110A040A1111", "1111110A040404", "1F01020408101F",
            "0E11131519110E", "040C040404040E", "0E11010204081F", "1F02040201110E", "02060A121F0202", "1F101E0101110E", "0608101E11110E",
            "1F010204080808", "0E11110E11110E", "0E11110F01020C", "0000001F000000", "04040404040004",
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

        private static void Screens()
        {
            const int w = 256, h = 128;
            var px = new Color32[w * h];
            var rng = new System.Random(12);
            for (int i = 0; i < px.Length; i++) px[i] = Rgb(0.01f, 0.05f, 0.06f);
            void Fill(int x0, int y0, int bw, int bh, Color32 c)
            {
                for (int y = y0; y < y0 + bh && y < h; y++)
                    for (int x = x0; x < x0 + bw && x < w; x++) px[y * w + x] = c;
            }
            var teal = Rgb(0.25f, 0.85f, 0.75f); var amber = Rgb(0.95f, 0.65f, 0.15f);
            for (int row = 0; row < 11; row++)
                for (int x = 8; x < 110; )
                {
                    int len = 4 + rng.Next(14);
                    Fill(x, 10 + row * 10, len, 3, row == 7 ? amber : teal);
                    x += len + 4;
                }
            float v = 40f;
            for (int x = 130; x < 248; x++)
            {
                v = Mathf.Clamp(v + rng.Next(-5, 6), 8f, 56f);
                Fill(x, 62 + (int)v, 2, 2, amber);
                if (x % 9 == 0) Fill(x, 12, 5, 6 + rng.Next(40), teal);
            }
            Fill(2, 2, w - 4, 1, teal); Fill(2, h - 3, w - 4, 1, teal);
            Make("screens", w, h, px, false, TextureWrapMode.Clamp);
        }

        // ---------------------------------------------------------------------------------------------- the Earth

        /// <summary>The face of the Earth (equirectangular): oceans, continents, deserts, ice and swirled clouds. The sun and the
        /// sphere make the day and night side.</summary>
        public static Texture2D Earth()
        {
            if (s_made.TryGetValue("earth", out var had) && had != null) return had;
            const int w = 768, h = 384;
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
            return Make("earth", w, h, px, false, TextureWrapMode.Repeat);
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
