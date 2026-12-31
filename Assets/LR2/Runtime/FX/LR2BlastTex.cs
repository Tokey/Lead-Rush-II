using System.Threading.Tasks;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B420: the pictures of the blasts, made while the map loads on other threads (no asset, no shader of its own).
    /// Smoke: 4 x 4 ragged puffs in the form "LR2/ParticleLit" reads (R, G, B = light from the right, above, the front; A = density),
    /// baked from a small volume of warped noise, so a puff has lit flanks and dark folds. Flame: 4 rows of 16 frames, colour from
    /// temperature (white-yellow cracks, orange, brown, black soot) and density in alpha. Flash: 4 torn stars.
    /// Own noise (no UnityEngine.Random). Until the pictures are ready the earlier ones are drawn.
    /// </summary>
    internal static class LR2BlastTex
    {
        public const int SmokeTiles = 4, SmokeTile = 256, FlameCols = 16, FlameRows = 4, FlameTile = 128, FlashTiles = 2, FlashTile = 256;
        private const int N = 64, Mask = N - 1;
        private static float[] s_noise;
        private static Task s_task;
        private static Color32[] s_smokePixels;
        private static Color[] s_flamePixels, s_flashPixels, s_blazePixels, s_lickPixels;
        private static byte[][] s_raw;
        private static Texture2D s_smoke, s_flame, s_flash;
        /// <summary>Burning fuel: the rolling flame of a drum, and the flames that stand on spilled liquid (there once <see cref="Get"/> says yes).</summary>
        public static Texture2D Blaze { get; private set; }
        public static Texture2D Lick { get; private set; }

        /// <summary>Starts the baking once.</summary>
        public static void Begin()
        {
            // no graphics device (a server): 40 MB of pictures that nothing would ever take
            if (s_task != null || s_smoke != null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            s_task = Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Lattice();
                var few = new ParallelOptions { MaxDegreeOfParallelism = 4 };
                s_smokePixels = new Color32[SmokeTiles * SmokeTile * SmokeTiles * SmokeTile];
                Parallel.For(0, SmokeTiles * SmokeTiles, few, Puff);
                s_flamePixels = new Color[FlameCols * FlameTile * FlameRows * FlameTile];
                Parallel.For(0, FlameCols * FlameRows, few, Flame);
                s_blazePixels = new Color[FlameCols * FlameTile * FlameRows * FlameTile];
                Parallel.For(0, FlameCols * FlameRows, few, BlazeFrame);
                s_lickPixels = new Color[FlameCols * FlameTile * FlameRows * FlameTile];
                Parallel.For(0, FlameCols * FlameRows, few, LickFrame);
                s_flashPixels = new Color[FlashTiles * FlashTile * FlashTiles * FlashTile];
                Parallel.For(0, FlashTiles * FlashTiles, few, Star);
                // as the card reads them, mips and all, so that the main thread only copies
                s_raw = new[]
                {
                    Bytes(s_smokePixels, SmokeTiles * SmokeTile, SmokeTiles * SmokeTile),
                    Halves(s_flamePixels, FlameCols * FlameTile, FlameRows * FlameTile), Halves(s_flashPixels, FlashTiles * FlashTile, FlashTiles * FlashTile),
                    Halves(s_blazePixels, FlameCols * FlameTile, FlameRows * FlameTile), Halves(s_lickPixels, FlameCols * FlameTile, FlameRows * FlameTile),
                };
                s_smokePixels = null; s_flamePixels = null; s_flashPixels = null; s_blazePixels = null; s_lickPixels = null; s_noise = null;
                Debug.Log($"[LR2] blast pictures baked in {clock.ElapsedMilliseconds} ms");
            });
        }

        /// <summary>Puts one more baked picture on the card (one a frame while a map starts). False when there is nothing left to do now.</summary>
        public static bool UploadOne()
        {
            if (s_task != null && s_task.IsFaulted) { Debug.LogError("[LR2] blast pictures: " + s_task.Exception.GetBaseException()); s_task = null; s_noise = null; }
            if (s_task == null || !s_task.IsCompleted || s_raw == null) return false;
            const int flame = FlameCols * FlameTile, tall = FlameRows * FlameTile, flash = FlashTiles * FlashTile;
            if (s_smoke == null) s_smoke = Upload(0, "LR2 blast smoke", SmokeTiles * SmokeTile, SmokeTiles * SmokeTile, TextureFormat.RGBA32);
            else if (s_flame == null) s_flame = Upload(1, "LR2 blast flame", flame, tall, TextureFormat.RGBAHalf);
            else if (s_flash == null) s_flash = Upload(2, "LR2 blast flash", flash, flash, TextureFormat.RGBAHalf);
            else if (Blaze == null) Blaze = Upload(3, "LR2 blast fuel fire", flame, tall, TextureFormat.RGBAHalf);
            else { Lick = Upload(4, "LR2 blast puddle fire", flame, tall, TextureFormat.RGBAHalf); s_raw = null; }
            return s_raw != null;
        }

        /// <summary>The pictures are still being baked.</summary>
        public static bool Baking => s_task != null && !s_task.IsCompleted;

        /// <summary>The textures, once they are baked.</summary>
        public static bool Get(out Texture2D smoke, out Texture2D flame, out Texture2D flash)
        {
            while (UploadOne()) { }
            bool all = Lick != null;
            smoke = all ? s_smoke : null; flame = all ? s_flame : null; flash = all ? s_flash : null;
            return all;
        }

        private static Texture2D Upload(int i, string name, int w, int h, TextureFormat format)
        {
            // not cleared first: every byte comes from the baked data
            var t = new Texture2D(w, h, format, Mips(w, h), true, true) { name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            t.LoadRawTextureData(s_raw[i]);
            s_raw[i] = null;
            t.Apply(false, true);
            return t;
        }

        private static int Mips(int w, int h)
        {
            int n = 1;
            while (w > 1 || h > 1) { w = Mathf.Max(1, w >> 1); h = Mathf.Max(1, h >> 1); n++; }
            return n;
        }

        private static int Total(int w, int h)
        {
            int all = 0;
            for (int m = Mips(w, h); m > 0; m--) { all += w * h; w = Mathf.Max(1, w >> 1); h = Mathf.Max(1, h >> 1); }
            return all;
        }

        private static byte[] Bytes(Color32[] px, int w, int h)
        {
            var raw = new byte[Total(w, h) * 4];
            int at = 0;
            while (true)
            {
                foreach (var c in px) { raw[at++] = c.r; raw[at++] = c.g; raw[at++] = c.b; raw[at++] = c.a; }
                if (w == 1 && h == 1) return raw;
                int nw = Mathf.Max(1, w >> 1), nh = Mathf.Max(1, h >> 1);
                var small = new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x0 = Mathf.Min(x * 2, w - 1), x1 = Mathf.Min(x * 2 + 1, w - 1), y0 = Mathf.Min(y * 2, h - 1) * w, y1 = Mathf.Min(y * 2 + 1, h - 1) * w;
                    Color32 a = px[y0 + x0], b = px[y0 + x1], c = px[y1 + x0], d = px[y1 + x1];
                    small[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2),
                        (byte)((a.b + b.b + c.b + d.b + 2) >> 2), (byte)((a.a + b.a + c.a + d.a + 2) >> 2));
                }
                px = small; w = nw; h = nh;
            }
        }

        private static byte[] Halves(Color[] px, int w, int h)
        {
            var raw = new byte[Total(w, h) * 8];
            int at = 0;
            void Put(float v) { ushort u = Mathf.FloatToHalf(v); raw[at++] = (byte)u; raw[at++] = (byte)(u >> 8); }
            while (true)
            {
                foreach (var c in px) { Put(c.r); Put(c.g); Put(c.b); Put(c.a); }
                if (w == 1 && h == 1) return raw;
                int nw = Mathf.Max(1, w >> 1), nh = Mathf.Max(1, h >> 1);
                var small = new Color[nw * nh];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x0 = Mathf.Min(x * 2, w - 1), x1 = Mathf.Min(x * 2 + 1, w - 1), y0 = Mathf.Min(y * 2, h - 1) * w, y1 = Mathf.Min(y * 2 + 1, h - 1) * w;
                    small[y * nw + x] = (px[y0 + x0] + px[y0 + x1] + px[y1 + x0] + px[y1 + x1]) * 0.25f;
                }
                px = small; w = nw; h = nh;
            }
        }

        // ------------------------------------------------------------------------------------------------ noise

        private static uint Hash(uint h)
        {
            h *= 0x9e3779b9u; h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; return h ^ (h >> 15);
        }

        private static void Lattice()
        {
            s_noise = new float[N * N * N];
            for (int i = 0; i < s_noise.Length; i++) s_noise[i] = (Hash((uint)i + 4242u) >> 8) * (1f / 16777216f);
        }

        private static float Noise(float x, float y, float z)
        {
            int ix = x >= 0f ? (int)x : (int)x - 1, iy = y >= 0f ? (int)y : (int)y - 1, iz = z >= 0f ? (int)z : (int)z - 1;
            float fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            var n = s_noise;
            int x0 = ix & Mask, x1 = (ix + 1) & Mask, y0 = (iy & Mask) * N, y1 = ((iy + 1) & Mask) * N, z0 = (iz & Mask) * N * N, z1 = ((iz + 1) & Mask) * N * N;
            float a = n[z0 + y0 + x0] + (n[z0 + y0 + x1] - n[z0 + y0 + x0]) * fx, b = n[z0 + y1 + x0] + (n[z0 + y1 + x1] - n[z0 + y1 + x0]) * fx;
            float c = n[z1 + y0 + x0] + (n[z1 + y0 + x1] - n[z1 + y0 + x0]) * fx, d = n[z1 + y1 + x0] + (n[z1 + y1 + x1] - n[z1 + y1 + x0]) * fx;
            float e = a + (b - a) * fy, f = c + (d - c) * fy;
            return e + (f - e) * fz;
        }

        private static float Fbm(float x, float y, float z, int octaves)
        {
            float sum = 0f, amp = 0.5f, all = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Noise(x, y, z); all += amp; amp *= 0.55f;
                x = x * 2.03f + 17.3f; y = y * 2.03f + 5.1f; z = z * 2.03f + 11.7f;
            }
            return sum / all;
        }

        private static float Smooth(float a, float b, float v)
        {
            float t = (v - a) / (b - a);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------------------------------------------------------ smoke

        private static void Puff(int tile)
        {
            const int G = 88, D = 40;
            var dens = new float[G * G * D];
            float ox = tile * 13.1f, oy = tile * 7.7f, oz = tile * 3.3f;
            for (int z = 0; z < D; z++)
            for (int y = 0; y < G; y++)
            for (int x = 0; x < G; x++)
            {
                float px = (x + 0.5f) / G * 2f - 1f, py = (y + 0.5f) / G * 2f - 1f, pz = (z + 0.5f) / D * 2f - 1f;
                float r = Mathf.Sqrt(px * px + py * py + pz * pz);
                if (r > 1.05f) continue;
                // the outline: bulges and bites, no ball
                float shape = r * (1f + (Noise(px * 2.4f + oy, py * 2.4f + oz, pz * 2.4f + ox) - 0.5f) * 1.5f);
                // warped, so the lumps curl into each other instead of standing as balls
                float wx = Fbm(px * 2.2f + ox, py * 2.2f + oy, pz * 2.2f + oz, 2) - 0.5f;
                float wy = Fbm(px * 2.2f + ox + 31f, py * 2.2f + oy, pz * 2.2f + oz, 2) - 0.5f;
                float n = Fbm((px + wx * 1.3f) * 3.1f + ox, (py + wy * 1.3f) * 3.1f + oy, (pz + wx) * 3.1f + oz, 4);
                float v = (n - 0.5f) * 3.8f + (0.6f - shape) * 1.6f;
                if (v <= 0f) continue;
                // where the puff stops is torn too: a cut at one radius drew a ring round every puff at the top of a column
                float torn = r * (1f + (Noise(px * 3.6f + oz, py * 3.6f + ox, pz * 3.6f + oy) - 0.5f) * 0.9f);
                dens[(z * G + y) * G + x] = Mathf.Min(1f, v * 1.6f) * (1f - Smooth(0.55f, 1f, torn)) * (1f - Smooth(0.86f, 1.04f, r));
            }
            // light that gets to each voxel from the right, from above and from the front (z = 0 is the side of the eye)
            var tr = new float[dens.Length]; var tu = new float[dens.Length]; var tf = new float[dens.Length];
            const float K = 0.22f;
            for (int z = 0; z < D; z++)
            for (int y = 0; y < G; y++)
            {
                float t = 0f;
                for (int x = G - 1; x >= 0; x--) { int i = (z * G + y) * G + x; t += dens[i] * K; tr[i] = t; }
            }
            for (int z = 0; z < D; z++)
            for (int x = 0; x < G; x++)
            {
                float t = 0f;
                for (int y = G - 1; y >= 0; y--) { int i = (z * G + y) * G + x; t += dens[i] * K; tu[i] = t; }
            }
            for (int y = 0; y < G; y++)
            for (int x = 0; x < G; x++)
            {
                float t = 0f;
                for (int z = 0; z < D; z++) { int i = (z * G + y) * G + x; t += dens[i] * K; tf[i] = t; }
            }
            var cr = new float[G * G]; var cg = new float[G * G]; var cb = new float[G * G]; var ca = new float[G * G];
            for (int y = 0; y < G; y++)
            for (int x = 0; x < G; x++)
            {
                float through = 1f, r = 0f, g = 0f, b = 0f, w = 0f;
                for (int z = 0; z < D; z++)
                {
                    int i = (z * G + y) * G + x;
                    float d = dens[i];
                    if (d <= 0f) continue;
                    float a = 1f - Mathf.Exp(-d * 0.6f), share = through * a;
                    r += share * Mathf.Exp(-tr[i] * 0.8f); g += share * Mathf.Exp(-tu[i] * 0.8f); b += share * Mathf.Exp(-tf[i] * 0.8f);
                    w += share; through *= 1f - a;
                }
                int p = y * G + x;
                ca[p] = 1f - through;
                if (w > 1e-5f) { cr[p] = r / w; cg[p] = g / w; cb[p] = b / w; }
                else { cr[p] = cg[p] = cb[p] = 0.6f; }
            }
            int tx = tile % SmokeTiles * SmokeTile, ty = tile / SmokeTiles * SmokeTile, width = SmokeTiles * SmokeTile;
            for (int y = 0; y < SmokeTile; y++)
            for (int x = 0; x < SmokeTile; x++)
            {
                float px = (x + 0.5f) / SmokeTile * 2f - 1f, py = (y + 0.5f) / SmokeTile * 2f - 1f;
                // the fine grain the volume is too coarse for: it frays the edge
                float fine = Fbm(px * 14f + ox, py * 14f + oy, oz, 3) - 0.5f;
                float gx = Mathf.Clamp((x + 0.5f + fine * 14f) / SmokeTile * G - 0.5f, 0f, G - 1.001f);
                float gy = Mathf.Clamp((y + 0.5f + (Fbm(px * 14f, py * 14f, oz + 9f, 3) - 0.5f) * 14f) / SmokeTile * G - 0.5f, 0f, G - 1.001f);
                int ix = (int)gx, iy = (int)gy, i = iy * G + ix;
                float fx = gx - ix, fy = gy - iy;
                float Lerp2(float[] m) => (m[i] * (1f - fx) + m[i + 1] * fx) * (1f - fy) + (m[i + G] * (1f - fx) + m[i + G + 1] * fx) * fy;
                float a = Lerp2(ca);
                a = Mathf.Clamp01(a * (1f + fine * 1.8f) - Mathf.Max(0f, -fine) * 0.25f) * (1f - Smooth(0.85f, 0.99f, Mathf.Max(Mathf.Abs(px), Mathf.Abs(py))));
                float grain = 1f + fine * 0.5f;
                s_smokePixels[(ty + y) * width + tx + x] = new Color32(Byte(0.08f + 0.9f * Lerp2(cr) * grain), Byte(0.08f + 0.92f * Lerp2(cg) * grain),
                    Byte(0.1f + 0.85f * Lerp2(cb) * grain), Byte(a));
            }
        }

        private static byte Byte(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);

        // ------------------------------------------------------------------------------------------------ flame

        private static Color Heat(float t)
        {
            // never a pure red: the dim end is brown-orange and then soot
            if (t < 0.3f) return Color.Lerp(new Color(0.012f, 0.009f, 0.008f), new Color(0.09f, 0.04f, 0.018f), t / 0.3f);
            if (t < 0.5f) return Color.Lerp(new Color(0.09f, 0.04f, 0.018f), new Color(0.85f, 0.3f, 0.045f), (t - 0.3f) / 0.2f);
            if (t < 0.72f) return Color.Lerp(new Color(0.85f, 0.3f, 0.045f), new Color(2.6f, 1.25f, 0.24f), (t - 0.5f) / 0.22f);
            return Color.Lerp(new Color(2.6f, 1.25f, 0.24f), new Color(8f, 5.6f, 2.5f), Mathf.Clamp01((t - 0.72f) / 0.28f));
        }

        private static void Flame(int tile)
        {
            int frame = tile % FlameCols, row = tile / FlameCols, width = FlameCols * FlameTile;
            float u = frame / (FlameCols - 1f), o = row * 19.7f;
            float grown = 0.55f + 0.45f * Mathf.Sqrt(u), churn = u * 1.6f;
            for (int y = 0; y < FlameTile; y++)
            for (int x = 0; x < FlameTile; x++)
            {
                float px = (x + 0.5f) / FlameTile * 2f - 1f, py = (y + 0.5f) / FlameTile * 2f - 1f;
                float edge = 1f - Smooth(0.82f, 0.99f, Mathf.Sqrt(px * px + py * py));
                float cr = 0f, cg = 0f, cb = 0f, through = 1f;
                if (edge > 0f)
                {
                    float qx = px / grown, qy = py / grown;
                    float wx = Fbm(qx * 2f + o, qy * 2f - churn, o + churn, 3) - 0.5f;
                    float wy = Fbm(qx * 2f + o + 23f, qy * 2f - churn, o + churn, 3) - 0.5f;
                    for (int s = 0; s < 7 && through > 0.02f; s++)
                    {
                        float pz = (s + 0.5f) / 7f * 2f - 1f;
                        float r = Mathf.Sqrt(qx * qx + qy * qy + pz * pz);
                        float n = Fbm((qx + wx * 1.4f) * 2.8f + o, (qy + wy * 1.4f) * 2.8f - churn * 1.5f, pz * 2f + churn + o, 4);
                        float d = Mathf.Clamp01(((n - 0.5f) * 3.6f + (0.66f - r) * 1.4f) * 1.8f);
                        if (d <= 0f) continue;
                        // hot veins between cooler lumps: the ridges of a second field
                        float m = Fbm((qx + wy) * 3.7f + o + 41f, (qy + wx) * 3.7f - churn * 2.2f, pz * 3f + churn, 3);
                        float ridge = 1f - Mathf.Abs(m - 0.5f) * 7f;
                        float temp = 0.78f - u * 0.58f + Mathf.Max(0f, ridge) * 0.32f * (1f - u * 0.6f) - Mathf.Max(0f, m - 0.53f) * 2.4f + (n - 0.55f) * 0.7f - r * 0.12f;
                        var c = Heat(Mathf.Clamp01(temp));
                        float a = (1f - Mathf.Exp(-d * 1.1f)) * (1f - Smooth(0.75f, 1f, u) * 0.6f);
                        float share = through * a;
                        cr += c.r * share; cg += c.g * share; cb += c.b * share; through *= 1f - a;
                    }
                }
                float alpha = (1f - through) * edge;
                float inv = through < 0.999f ? 1f / (1f - through) : 0f;
                s_flamePixels[(row * FlameTile + y) * width + frame * FlameTile + x] = new Color(cr * inv, cg * inv, cb * inv, alpha);
            }
        }

        // ------------------------------------------------------------------------------------------------ burning fuel

        /// <summary>Temperature to light, chosen by the finished picture: the grade turns a bright orange yellow, so the oranges
        /// here are redder than they look in the end. White only at the very top.</summary>
        private static Color Fuel(float t)
        {
            if (t < 0.24f) return new Color(0.012f, 0.006f, 0.004f);
            if (t < 0.42f) return Color.Lerp(new Color(0.012f, 0.006f, 0.004f), new Color(0.2f, 0.018f, 0.004f), (t - 0.24f) / 0.18f);
            if (t < 0.6f) return Color.Lerp(new Color(0.2f, 0.018f, 0.004f), new Color(0.72f, 0.085f, 0.006f), (t - 0.42f) / 0.18f);
            if (t < 0.8f) return Color.Lerp(new Color(0.72f, 0.085f, 0.006f), new Color(1.65f, 0.3f, 0.014f), (t - 0.6f) / 0.2f);
            return Color.Lerp(new Color(1.65f, 0.3f, 0.014f), new Color(7f, 3.8f, 1.3f), Mathf.Clamp01((t - 0.8f) / 0.2f));
        }

        /// <summary>A lump of rolling fuel fire: soft torn edge, folds of dark red and brown-black, white only in the first frames.</summary>
        private static void BlazeFrame(int tile)
        {
            int frame = tile % FlameCols, row = tile / FlameCols, width = FlameCols * FlameTile;
            float u = frame / (FlameCols - 1f), o = row * 23.3f + 7f;
            float grown = 0.6f + 0.4f * Mathf.Sqrt(u), churn = u * 1.7f;
            // hot for a tenth of its life, then orange, then dying
            float heat = u < 0.1f ? Mathf.Lerp(0.96f, 0.64f, u / 0.1f) : u < 0.55f ? Mathf.Lerp(0.64f, 0.5f, (u - 0.1f) / 0.45f) : Mathf.Lerp(0.5f, 0.27f, (u - 0.55f) / 0.45f);
            float most = u < 0.1f ? 1f : Mathf.Lerp(0.83f, 0.68f, u);    // no white after the first frames
            for (int y = 0; y < FlameTile; y++)
            for (int x = 0; x < FlameTile; x++)
            {
                float px = (x + 0.5f) / FlameTile * 2f - 1f, py = (y + 0.5f) / FlameTile * 2f - 1f;
                float edge = 1f - Smooth(0.7f, 0.99f, Mathf.Sqrt(px * px + py * py));
                float cr = 0f, cg = 0f, cb = 0f, through = 1f;
                if (edge > 0f)
                {
                    float qx = px / grown, qy = py / grown;
                    float wx = Fbm(qx * 1.8f + o, qy * 1.8f - churn, o + churn, 3) - 0.5f;
                    float wy = Fbm(qx * 1.8f + o + 23f, qy * 1.8f - churn, o + churn, 3) - 0.5f;
                    for (int s = 0; s < 8 && through > 0.02f; s++)
                    {
                        float pz = (s + 0.5f) / 8f * 2f - 1f;
                        float r = Mathf.Sqrt(qx * qx + qy * qy + pz * pz);
                        float n = Fbm((qx + wx * 1.9f) * 2f + o, (qy + wy * 1.9f) * 2f - churn * 1.3f, pz * 1.6f + churn + o, 4);
                        float d = Mathf.Clamp01((n - 0.5f) * 3.4f + (0.55f - r) * 1.1f);
                        if (d <= 0f) continue;
                        // folds: large cool patches between hot ones, and thin bright creases
                        float m = Fbm((qx + wy * 1.6f) * 1.6f + o + 41f, (qy + wx * 1.6f) * 1.6f - churn * 1.4f, pz * 1.8f + churn, 3);
                        float crease = Mathf.Max(0f, 1f - Mathf.Abs(n - m) * 9f);
                        float temp = heat + (m - 0.5f) * 2.4f + crease * 0.18f - r * 0.1f;
                        var c = Fuel(Mathf.Clamp(temp, 0f, most));
                        float a = (1f - Mathf.Exp(-d * 1.25f)) * (1f - Smooth(0.7f, 1f, u) * 0.45f);
                        float share = through * a;
                        cr += c.r * share; cg += c.g * share; cb += c.b * share; through *= 1f - a;
                    }
                }
                float inv = through < 0.999f ? 1f / (1f - through) : 0f;
                // the outline thins out with the fine grain of the flame instead of stopping
                float fray = Fbm(px * 5.5f + o, py * 5.5f - churn * 2f, o, 3);
                float alpha = Mathf.Clamp01((1f - through) * edge * (0.45f + 1.1f * fray));
                s_blazePixels[(row * FlameTile + y) * width + frame * FlameTile + x] = new Color(cr * inv, cg * inv, cb * inv, alpha);
            }
        }

        /// <summary>A flame that stands on burning liquid: broad at the foot, torn into tongues that leave it upward.</summary>
        private static void LickFrame(int tile)
        {
            int frame = tile % FlameCols, row = tile / FlameCols, width = FlameCols * FlameTile;
            float u = frame / (FlameCols - 1f), o = row * 31.7f + 3f;
            for (int y = 0; y < FlameTile; y++)
            for (int x = 0; x < FlameTile; x++)
            {
                float px = (x + 0.5f) / FlameTile * 2f - 1f, py = (y + 0.5f) / FlameTile * 2f - 1f;
                float up = (py + 1f) * 0.5f;                  // 0 at the foot, 1 at the top
                float wx = (Fbm(px * 2.2f + o, py * 1.6f - u * 2.6f, o, 4) - 0.5f) * (0.5f + up * 1.1f);
                float n = Fbm((px + wx) * 3.4f + o, py * 2f - u * 4.4f, u * 1.3f + o, 4);
                // room: wide below, narrow above; the noise eats it more the higher it is
                float half = 0.86f * (1f - Smooth(0.1f, 1f, up)) + 0.08f;
                float body = 1f - Mathf.Abs(px + wx * 0.7f) / half;
                float d = Mathf.Clamp01(body * 1.2f + (n - 0.55f) * (1.2f + up * 4.5f) - up * up * 0.5f);
                float edge = Smooth(0f, 0.16f, up) * (1f - Smooth(0.8f, 0.99f, up)) * (1f - Smooth(0.7f, 0.98f, Mathf.Abs(px)));
                // a bright foot, dark red folds up in the tongues
                float temp = 0.86f - up * 0.52f + (n - 0.55f) * 2.1f + d * 0.06f - u * 0.1f;
                var c = Fuel(Mathf.Clamp01(Mathf.Min(temp, 0.83f)));
                s_lickPixels[(row * FlameTile + y) * width + frame * FlameTile + x] = new Color(c.r, c.g, c.b, Mathf.Clamp01(d * 1.1f) * edge);
            }
        }

        // ------------------------------------------------------------------------------------------------ the flash

        private static void Star(int tile)
        {
            int tx = tile % FlashTiles * FlashTile, ty = tile / FlashTiles * FlashTile, width = FlashTiles * FlashTile;
            float o = tile * 9.3f;
            for (int y = 0; y < FlashTile; y++)
            for (int x = 0; x < FlashTile; x++)
            {
                float px = (x + 0.5f) / FlashTile * 2f - 1f, py = (y + 0.5f) / FlashTile * 2f - 1f;
                // bent about before it is measured: nothing of it runs straight out from the middle
                float bx = px + (Fbm(px * 3.1f + o, py * 3.1f, 5.5f, 3) - 0.5f) * 0.55f, by = py + (Fbm(px * 3.1f, py * 3.1f + o, 9.5f, 3) - 0.5f) * 0.55f;
                float r = Mathf.Sqrt(bx * bx + by * by), ux = r > 1e-4f ? bx / r : 1f, uy = r > 1e-4f ? by / r : 0f;
                // how far the light reaches in this direction: a few lumps of different size
                float big = Fbm(ux * 2.2f + o, uy * 2.2f + o, 1.5f, 3), teeth = Fbm(ux * 4.5f + o, uy * 4.5f, 7.5f, 3);
                float reach = 0.24f + 0.7f * Mathf.Pow(Mathf.Clamp01((big - 0.3f) * 2.2f), 2f) + 0.16f * Mathf.Clamp01((teeth - 0.4f) * 2.6f);
                float torn = Fbm(px * 5f + o, py * 5f, 3.5f, 4);
                float v = Mathf.Clamp01(1f - r / Mathf.Min(reach, 0.95f));
                v = Mathf.Clamp01(Mathf.Pow(v, 1.25f) * (0.45f + 1.8f * Smooth(0.3f, 0.72f, torn)));
                v = Mathf.Max(v, Mathf.Clamp01(1f - r / (0.04f + torn * 0.2f)) * 2f);
                v = Mathf.Clamp01(v) * (1f - Smooth(0.85f, 0.98f, r));
                float hot = Smooth(0.35f, 0.95f, v);
                s_flashPixels[(ty + y) * width + tx + x] = new Color(1f + hot * 2f, 0.62f + 0.33f * hot + hot * 1.9f, 0.3f + 0.45f * hot + hot * 1.4f, v);
            }
        }
    }
}
