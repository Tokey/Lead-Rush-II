using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Mars
{
    /// <summary>Seamless surface maps made in code: albedo (to be tinted), normal from a height field, mask (metal, AO, smoothness).</summary>
    public static class MarsTex
    {
        public enum Kind { None, Sand, Rock, Rust, Paint, Cloth, Grain, Solar, Plate, Foil, Sandstone, Lava, Grit, Dust }

        private static readonly Dictionary<Kind, Texture2D[]> s_made = new Dictionary<Kind, Texture2D[]>();

        private struct Pixels { public int size, small; public Color32[] d, n, m; }
        private static readonly Dictionary<Kind, Task<Pixels>> s_jobs = new Dictionary<Kind, Task<Pixels>>();

        /// <summary>Starts drawing every surface on worker threads; <see cref="Get"/> waits for its own and uploads it.</summary>
        public static void Prewarm()
        {
            foreach (Kind k in System.Enum.GetValues(typeof(Kind)))
            {
                var kind = k;
                if (kind == Kind.Rock) continue;        // no material uses the painted one any more
                if (kind == Kind.Dust && !s_made.ContainsKey(kind) && Cover()) continue;
                if ((kind == Kind.Sandstone || kind == Kind.Lava) && !s_made.ContainsKey(kind) && Photo(kind)) continue;
                if (kind != Kind.None && !s_made.ContainsKey(kind) && !s_jobs.ContainsKey(kind)) s_jobs[kind] = Task.Run(() => Draw(kind));
            }
        }

        private static byte[] s_far;
        private static int s_farSize;

        /// <summary>The dust on the stones can be drawn (its file is there).</summary>
        public static bool HasDust => s_far != null;

        /// <summary>How deep a place on the picture of the dust lies within it: 0.5 at the edge, 1 from 12 cm inward.</summary>
        public static float Deep(Vector2 uv) =>
            s_far[Mathf.Clamp((int)(uv.y * s_farSize), 0, s_farSize - 1) * s_farSize + Mathf.Clamp((int)(uv.x * s_farSize), 0, s_farSize - 1)] / 255f;

        /// <summary>The dust seen from above, a field of 1.7 m for each of the fourteen stones, four to a row. The file says how far every
        /// point lies from the edge of its dust; the grains, all of their true size, are drawn here.</summary>
        private static bool Cover()
        {
            var file = MarsStones.File("rock_dust.jpg");
            if (file == null) return false;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(file, false);
            int s = t.width;
            var far = t.GetPixels32();
            if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
            var deep = new byte[far.Length];
            for (int i = 0; i < far.Length; i++) deep[i] = far[i].g;
            s_farSize = s;
            s_far = deep;
            s_jobs[Kind.Dust] = Task.Run(() =>
            {
                const int S = 2048, seed = 1313;
                var d = new Color32[S * S];
                var few = new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(2, System.Environment.ProcessorCount / 3) };
                Parallel.For(0, S, few, y =>
                {
                    float fy = Mathf.Clamp((y + 0.5f) / S * s - 0.5f, 0f, s - 1.001f);
                    int iy = (int)fy;
                    fy -= iy;
                    for (int x = 0; x < S; x++)
                    {
                        float fx = Mathf.Clamp((x + 0.5f) / S * s - 0.5f, 0f, s - 1.001f);
                        int ix = (int)fx, q = iy * s + ix;
                        fx -= ix;
                        float c = Mathf.Lerp(Mathf.Lerp(far[q].g, far[q + 1].g, fx), Mathf.Lerp(far[q + s].g, far[q + s + 1].g, fx), fy) / 255f;
                        if (c < 0.05f) { d[y * S + x] = new Color32(226, 226, 226, 0); continue; }
                        float u = x / (float)S, v = y / (float)S;
                        float grain = Hash(x, y, seed), crumb = N(u, v, 900, seed), lump = Fbm(u, v, 75, 3, seed + 3);
                        float col = 0.86f + (lump - 0.5f) * 0.55f + (crumb - 0.5f) * 0.2f + (grain - 0.5f) * 0.3f;
                        if (Cell(u, v, 300, seed + 7, out _, out float id) < 0.24f + (crumb - 0.5f) * 0.3f && id > 0.8f) col -= 0.3f;
                        // metres from the edge; tongues, lumps and single grains move it about
                        float edge = (c - 0.5f) * 0.36f - 0.014f + (Fbm(u, v, 25, 2, seed + 5) - 0.5f) * 0.09f + (lump - 0.5f) * 0.09f + (crumb - 0.5f) * 0.03f + (grain - 0.5f) * 0.075f;
                        col *= 0.66f + 0.34f * Step(-0.01f, 0.06f, edge);        // thin at the edge: the stone shows through
                        d[y * S + x] = new Color32(Byte(col), Byte(col), Byte(col), Byte(Mathf.Min(0.5f + edge * 16f, 0.5f + (0.71f - c + (grain - 0.5f) * 0.12f + (lump - 0.5f) * 0.1f) * 12f)));     // deep inside the sheet of sand below it shows
                    }
                });
                return new Pixels { size = S, d = d };
            });
            return true;
        }

        /// <summary>The photographed stone: both pictures are opened here, sorted into the three maps on a worker thread. False: no file.</summary>
        private static bool Photo(Kind kind)
        {
            int sort = kind == Kind.Sandstone ? 0 : 1;
            var a = MarsStones.File($"rock_{sort}_d.jpg");
            var b = MarsStones.File($"rock_{sort}_p.jpg");
            if (a == null || b == null) return false;
            Color32[] Open(byte[] jpg, out int size)
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                t.LoadImage(jpg, false);
                size = t.width;
                var px = t.GetPixels32();
                if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
                return px;
            }
            var d = Open(a, out int S);
            var p = Open(b, out int S2);
            if (S != S2) return false;
            s_jobs[kind] = Task.Run(() =>
            {
                var n = new Color32[d.Length];
                int h = S / 2;
                var m = new Color32[h * h];
                for (int i = 0; i < d.Length; i++) n[i] = new Color32(255, p[i].g, 255, p[i].r);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < h; x++)
                    {
                        int i = y * 2 * S + x * 2, ao = (p[i].b + p[i + 1].b + p[i + S].b + p[i + S + 1].b) / 4, lum = (d[i].g + d[i + S + 1].g) / 2;
                        // hollows are deeper than the scan gives them, and dull; the pale broken crystals shine a little
                        m[y * h + x] = new Color32(255, (byte)Mathf.Clamp(255 - (255 - ao) * 2, 40, 255), 255, (byte)Mathf.Clamp(70 + lum / 2 - (255 - ao), 20, 235));
                    }
                return new Pixels { size = S, d = d, n = n, m = m, small = h };
            });
            return true;
        }

        public static void Forget()
        {
            s_jobs.Clear();
            s_far = null;
            if (Application.isPlaying)
                foreach (var set in s_made.Values) foreach (var t in set) if (t != null) Object.Destroy(t);
            s_made.Clear();
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / 4294967295f;
            }
        }

        /// <summary>Value noise that repeats after <paramref name="p"/> cells.</summary>
        private static float N(float u, float v, int p, int seed)
        {
            float x = u * p, y = v * p;
            int ix = (int)Mathf.Floor(x), iy = (int)Mathf.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int ax = ((ix % p) + p) % p, ay = ((iy % p) + p) % p, bx = (ax + 1) % p, by = (ay + 1) % p;
            float a = Hash(ax, ay, seed), b = Hash(bx, ay, seed), c = Hash(ax, by, seed), d = Hash(bx, by, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        private static float Fbm(float u, float v, int p, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, total = 0f;
            for (int i = 0; i < octaves; i++) { sum += N(u, v, p << i, seed + i * 17) * amp; total += amp; amp *= 0.55f; }
            return sum / total;
        }

        /// <summary>Distance to the nearest and second nearest point of a jittered grid: stones and cracks.</summary>
        private static float Cell(float u, float v, int p, int seed, out float edge, out float id)
        {
            float x = u * p, y = v * p;
            int ix = (int)Mathf.Floor(x), iy = (int)Mathf.Floor(y);
            float d1 = 9f, d2 = 9f;
            id = 0f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int cx = ix + i, cy = iy + j, wx = ((cx % p) + p) % p, wy = ((cy % p) + p) % p;
                    float px = cx + Hash(wx, wy, seed) - x, py = cy + Hash(wx, wy, seed + 1) - y;
                    float d = px * px + py * py;
                    if (d < d1) { d2 = d1; d1 = d; id = Hash(wx, wy, seed + 2); }
                    else if (d < d2) d2 = d;
                }
            d1 = Mathf.Sqrt(d1);
            edge = Mathf.Sqrt(d2) - d1;
            return d1;
        }

        private static float Step(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        public static void Get(Kind kind, out Texture2D diff, out Texture2D nor, out Texture2D mask)
        {
            if (!s_made.TryGetValue(kind, out var set)) { s_made[kind] = set = Make(kind); s_jobs.Remove(kind); }
            diff = set[0]; nor = set[1]; mask = set[2];
        }

        private static Texture2D[] Make(Kind kind)
        {
            var p = s_jobs.TryGetValue(kind, out var job) ? job.Result : Draw(kind);
            if (kind == Kind.Dust)
            {
                var dust = Upload("mars_dust", p.size, p.d, false);
                return new[] { dust, null, null };
            }
            if (kind == Kind.Grit) return new[] { Upload("mars_grit", p.size, p.d, true), null, null };
            var set = new[] { Upload("mars_d_" + kind, p.size, p.d, false), Upload("mars_n_" + kind, p.size, p.n, true), Upload("mars_m_" + kind, p.small > 0 ? p.small : p.size, p.m, true) };
            return set;
        }

        private static Pixels Draw(Kind kind)
        {
            int S = kind == Kind.Sand || kind == Kind.Rock || kind == Kind.Sandstone || kind == Kind.Lava || kind == Kind.Grit || kind == Kind.Paint || kind == Kind.Plate ? 512 : 256;
            var h = new float[S * S];
            var d = new Color32[S * S];
            var n = new Color32[S * S];
            var m = new Color32[S * S];
            float relief = 3f;
            switch (kind)
            {
                case Kind.Sand: relief = 5f; break;
                case Kind.Rock: case Kind.Sandstone: case Kind.Lava: relief = 11f; break;
                case Kind.Grit: relief = 2.6f; break;
                case Kind.Rust: relief = 3f; break;
                case Kind.Foil: relief = 7f; break;
                case Kind.Plate: relief = 4f; break;
            }
            int seed = (int)kind * 101;
            var few = new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(2, System.Environment.ProcessorCount / 3) };   // the geometry is being made meanwhile
            Parallel.For(0, S, few, y =>
            {
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float r = 1f, g = 1f, b = 1f, ht = 0.5f, ao = 1f, sm = 0.4f, mt = 1f;
                    switch (kind)
                    {
                        case Kind.Sand:
                        {
                            float big = Fbm(u, v, 5, 4, seed);
                            float warp = Fbm(u, v, 7, 3, seed + 5);
                            float rip = Mathf.Sin((u * 9f + v * 4f + warp * 2.2f) * 6.2831853f);
                            rip = (rip * 0.5f + 0.5f) * Step(0.35f, 0.65f, big);
                            float grain = N(u, v, 340, seed + 9);
                            float d1 = Cell(u, v, 46, seed + 3, out _, out float id);
                            float stone = id > 0.62f ? Step(0.42f, 0.20f, d1 + (N(u, v, 190, seed + 4) - 0.5f) * 0.3f) : 0f;
                            float d2 = Cell(u, v, 130, seed + 7, out _, out float id2);
                            float grit = id2 > 0.7f ? Step(0.45f, 0.2f, d2) : 0f;
                            ht = big * 0.35f + rip * 0.16f + grain * 0.07f + stone * (0.18f + id * 0.12f) + grit * 0.08f;
                            float c = 0.86f + (big - 0.5f) * 0.3f + (grain - 0.5f) * 0.18f + rip * 0.06f;
                            r = c; g = c; b = c;
                            if (stone > 0.01f)
                            {
                                float sc = id > 0.85f ? 0.55f : 0.86f + (id - 0.62f);
                                r = Mathf.Lerp(r, sc, stone); g = Mathf.Lerp(g, sc * 0.99f, stone); b = Mathf.Lerp(b, sc * 1.02f, stone);
                            }
                            r *= 1f - grit * 0.18f; g *= 1f - grit * 0.18f; b *= 1f - grit * 0.14f;
                            sm = 0.25f + stone * 0.4f; ao = 0.85f + 0.15f * Mathf.Max(stone, rip);
                            break;
                        }
                        case Kind.Grit:       // grains, pin holes and hair scratches of 30 cm of stone, around middle grey
                        {
                            float d1 = Cell(u, v, 64, seed, out _, out float id), d2 = Cell(u, v, 27, seed + 3, out _, out float id2);
                            float fine = N(u, v, 256, seed + 5), mid = Fbm(u, v, 20, 4, seed + 7);
                            float crystal = Step(0.5f, 0.2f, d1) * (id - 0.35f), pin = id2 > 0.6f ? Step(0.34f, 0.12f, d2 + (mid - 0.5f) * 0.4f) : 0f;
                            ht = mid * 0.9f + crystal * 0.35f + fine * 0.22f - pin * 0.8f;
                            r = 0.5f + (mid - 0.5f) * 0.5f + crystal * 0.22f + (fine - 0.5f) * 0.16f - pin * 0.3f; g = b = r;
                            sm = 0.5f + crystal * 0.4f - pin * 0.3f;
                            break;
                        }
                        case Kind.Rock: case Kind.Sandstone: case Kind.Lava:      // the two photographed ones only without their files
                        {
                            float warp = Fbm(u, v, 6, 4, seed);
                            float bed = Fbm(u * 1f, (v + warp * 0.12f) * 4f, 6, 4, seed + 2);
                            Cell(u + warp * 0.11f, v + warp * 0.07f, 7, seed + 3, out float e1, out float id);
                            Cell(u + warp * 0.05f, v - warp * 0.09f, 23, seed + 4, out float e2, out _);
                            float crack = Step(0.05f, 0.0f, e1) * Step(0.55f, 0.8f, N(u, v, 11, seed + 8)) * 0.4f;
                            float fine = Step(0.08f, 0.0f, e2) * Step(0.5f, 0.75f, N(u, v, 17, seed + 9));
                            float pit = N(u, v, 96, seed + 6), grain = N(u, v, 260, seed + 7);
                            float body = Fbm(u, v, 9, 5, seed + 11);
                            ht = body * 0.65f + bed * 0.14f + id * 0.06f + pit * 0.05f + grain * 0.02f - crack * 0.22f - fine * 0.08f;
                            float c = 0.84f + (bed - 0.5f) * 0.2f + (body - 0.5f) * 0.38f + (grain - 0.5f) * 0.14f + (id - 0.5f) * 0.08f - crack * 0.17f - fine * 0.06f;
                            float dust = Step(0.5f, 0.75f, Fbm(u, v, 4, 4, seed + 13));
                            r = c * (1f + dust * 0.08f); g = c; b = c * (1f - dust * 0.06f);
                            ao = 1f - crack * 0.4f - fine * 0.15f; sm = 0.3f + (1f - dust) * 0.2f;
                            break;
                        }
                        case Kind.Rust:
                        {
                            float a = Fbm(u, v, 7, 5, seed), b2 = Fbm(u, v, 29, 3, seed + 3), grain = N(u, v, 220, seed + 5);
                            float scale = Step(0.48f, 0.56f, a);
                            float c = 0.75f + (b2 - 0.5f) * 0.6f + (grain - 0.5f) * 0.2f;
                            r = c * Mathf.Lerp(0.95f, 1.22f, scale); g = c * Mathf.Lerp(0.95f, 0.98f, scale); b = c * Mathf.Lerp(1.0f, 0.78f, scale);
                            ht = a * 0.3f + scale * 0.2f + grain * 0.12f + b2 * 0.2f;
                            sm = Mathf.Lerp(0.85f, 0.25f, scale); mt = 1f - scale * 0.7f;
                            break;
                        }
                        case Kind.Paint:
                        {
                            float a = Fbm(u, v, 6, 6, seed), grain = N(u, v, 200, seed + 5);
                            float chip = Step(0.725f, 0.742f, a + (grain - 0.5f) * 0.05f);
                            float streak = Fbm(u * 8f, v * 0.5f, 6, 3, seed + 7);
                            float dust = Step(0.45f, 0.8f, Fbm(u, v, 4, 4, seed + 9));
                            float c = 0.92f + (grain - 0.5f) * 0.08f - Step(0.55f, 0.8f, streak) * 0.2f;
                            r = c; g = c * (1f - dust * 0.06f); b = c * (1f - dust * 0.14f);
                            r = Mathf.Lerp(r, 0.60f, chip); g = Mathf.Lerp(g, 0.45f, chip); b = Mathf.Lerp(b, 0.38f, chip);
                            float seam = Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f));
                            float groove = Step(0.006f, 0.002f, seam);
                            r *= 1f - groove * 0.4f; g *= 1f - groove * 0.4f; b *= 1f - groove * 0.4f;
                            ht = 0.5f - chip * 0.12f - groove * 0.3f + grain * 0.02f;
                            sm = Mathf.Lerp(0.85f, 0.35f, Mathf.Max(chip, dust)); ao = 1f - groove * 0.5f; mt = 1f;
                            break;
                        }
                        case Kind.Plate:
                        {
                            float grain = N(u, v, 180, seed), a = Fbm(u, v, 5, 5, seed + 2);
                            float gx = Mathf.Abs(Mathf.Repeat(u * 2f, 1f) - 0.5f), gy = Mathf.Abs(Mathf.Repeat(v * 3f, 1f) - 0.5f);
                            float seam = Step(0.485f, 0.496f, Mathf.Max(gx, gy));
                            float rx = Mathf.Repeat(u * 24f, 1f) - 0.5f, ry = Mathf.Repeat(v * 24f, 1f) - 0.5f;
                            float rivet = Mathf.Max(gx, gy) > 0.44f && Mathf.Max(gx, gy) < 0.475f ? Step(0.24f, 0.14f, Mathf.Sqrt(rx * rx + ry * ry)) : 0f;
                            float soot = Step(0.56f, 0.78f, a);
                            float c = 0.93f + (grain - 0.5f) * 0.1f - seam * 0.45f - soot * 0.42f;
                            r = c; g = c * (1f - soot * 0.06f); b = c * (1f - soot * 0.1f);
                            ht = 0.5f - seam * 0.25f + rivet * 0.2f + a * 0.08f;
                            sm = 0.8f - soot * 0.5f - grain * 0.15f; ao = 1f - seam * 0.5f;
                            break;
                        }
                        case Kind.Foil:
                        {
                            Cell(u + Fbm(u, v, 8, 3, seed) * 0.1f, v, 11, seed + 1, out float e, out float id);
                            Cell(u, v + Fbm(u, v, 9, 3, seed + 3) * 0.1f, 29, seed + 2, out float e2, out float id2);
                            ht = id * 0.25f + Mathf.Min(e, 0.4f) * 0.7f + id2 * 0.1f + Mathf.Min(e2, 0.3f) * 0.35f;
                            float c = 0.78f + id * 0.26f + (id2 - 0.5f) * 0.12f;
                            r = c; g = c; b = c * 0.96f; sm = 0.7f + id * 0.25f;
                            break;
                        }
                        case Kind.Cloth:
                        {
                            float weave = (Mathf.Sin(u * S * 1.3f) * Mathf.Sin(v * S * 1.3f)) * 0.5f + 0.5f;
                            float a = Fbm(u, v, 5, 5, seed), fold = Fbm(u * 3f, v, 3, 3, seed + 4);
                            float c = 0.84f + (a - 0.5f) * 0.45f + weave * 0.08f;
                            r = c; g = c * 0.99f; b = c * 0.96f;
                            ht = fold * 0.7f + weave * 0.04f; sm = 0.3f; ao = 0.85f + fold * 0.15f;
                            break;
                        }
                        case Kind.Solar:
                        {
                            float cx = Mathf.Abs(Mathf.Repeat(u * 6f, 1f) - 0.5f), cy = Mathf.Abs(Mathf.Repeat(v * 6f, 1f) - 0.5f);
                            float line = Step(0.45f, 0.48f, Mathf.Max(cx, cy));
                            float wire = Step(0.04f, 0.0f, Mathf.Abs(Mathf.Repeat(u * 18f, 1f) - 0.5f) - 0.0f) * (1f - line);
                            float dust = Step(0.42f, 0.72f, Fbm(u, v, 3, 6, seed));
                            float c = 0.8f + line * 0.7f + wire * 0.35f;
                            r = Mathf.Lerp(c, 2.3f, dust * 0.75f); g = Mathf.Lerp(c, 1.45f, dust * 0.75f); b = Mathf.Lerp(c, 0.8f, dust * 0.75f);
                            ht = 0.5f - line * 0.1f; sm = Mathf.Lerp(0.95f, 0.15f, dust); mt = 1f - dust;
                            break;
                        }
                        default:
                        {
                            float a = Fbm(u, v, 6, 5, seed), grain = N(u, v, 240, seed + 3);
                            float d1 = Cell(u, v, 60, seed + 5, out _, out float id);
                            float pore = id > 0.88f ? Step(0.28f, 0.1f, d1) : 0f;
                            float c = 0.9f + (a - 0.5f) * 0.4f + (grain - 0.5f) * 0.2f - pore * 0.25f;
                            r = c; g = c; b = c * 0.98f;
                            ht = a * 0.4f + grain * 0.15f - pore * 0.2f; sm = 0.35f; ao = 1f - pore * 0.4f;
                            break;
                        }
                    }
                    int i = y * S + x;
                    h[i] = ht;
                    d[i] = new Color32(Byte(r), Byte(g), Byte(b), 255);
                    m[i] = new Color32(Byte(mt), Byte(ao), 255, Byte(sm));
                }
            });
            float slope = relief * S / 512f;
            Parallel.For(0, S, few, y =>
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = (h[y * S + (x + 1) % S] - h[y * S + (x + S - 1) % S]) * slope;
                    float dy = (h[(y + 1) % S * S + x] - h[(y + S - 1) % S * S + x]) * slope;
                    float len = Mathf.Sqrt(dx * dx + dy * dy + 1f);
                    n[y * S + x] = new Color32(255, Byte(-dy / len * 0.5f + 0.5f), 255, Byte(-dx / len * 0.5f + 0.5f));
                }
            });
            if (kind == Kind.Grit) for (int i = 0; i < d.Length; i++) d[i] = new Color32(d[i].r, n[i].g, m[i].a, n[i].a);
            return new Pixels { size = S, d = d, n = n, m = m };
        }

        private static byte Byte(float v) => (byte)(v <= 0f ? 0f : v >= 1f ? 255f : v * 255f + 0.5f);

        private static Texture2D Upload(string name, int size, Color32[] px, bool linear)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            t.SetPixels32(px);
            t.Apply(true, false);
            if (size <= 256) t.Compress(false);     // the large ones stay as they are: packing them cost a third of a second
            t.Apply(false, Application.isPlaying);
            if (Application.isPlaying) t.hideFlags = HideFlags.DontSave;
            return t;
        }
    }
}
