using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Desert
{
    /// <summary>
    /// Paints the ground: its own picture for every piece of the core (5 cm a point: sand, hardpack, drifts and wind ripples that fade in
    /// and out, gravel, tyre ruts, cracked mud in the bed, layered banks, scorched craters) and one picture for all that lies around.
    /// </summary>
    public static class DesertLandPaint
    {
        private const int Wide = 320, High = 384, Coarse = 8;      // 7 cm a point; finer cost a quarter second of build time

        private struct Px { public float r, g, b, h, s, ao; }

        private static Px Mix(Px a, float r, float g, float b, float k)
        {
            a.r += (r - a.r) * k; a.g += (g - a.g) * k; a.b += (b - a.b) * k;
            return a;
        }

        // tyre tracks: pairs of ruts along these lines
        private static readonly Vector2[][] Tracks =
        {
            new[] { new Vector2(-52f, -39f), new Vector2(-34f, -38f), new Vector2(-16f, -29f), new Vector2(-8f, -24f), new Vector2(0f, -23f), new Vector2(9f, -27f), new Vector2(21f, -30f), new Vector2(33f, -37f), new Vector2(52f, -41f) },
            new[] { new Vector2(-52f, 40f), new Vector2(-31f, 37f), new Vector2(-14f, 28f), new Vector2(-3f, 26f), new Vector2(8f, 29f), new Vector2(18f, 38f), new Vector2(40f, 40f), new Vector2(52f, 46f) },
            new[] { new Vector2(-4f, -48f), new Vector2(-5f, -34f), new Vector2(-2.6f, -20f), new Vector2(-1f, -8f), new Vector2(-2f, 6f), new Vector2(0.6f, 18f), new Vector2(1.2f, 30f), new Vector2(-3f, 48f) },
            new[] { new Vector2(24f, -12f), new Vector2(17f, -9f), new Vector2(12f, 0f), new Vector2(13f, 9f), new Vector2(23f, 20f), new Vector2(25f, 31f) },
            new[] { new Vector2(-12.5f, -46f), new Vector2(-13.5f, -30f), new Vector2(-12.8f, -12f), new Vector2(-13.6f, 8f), new Vector2(-12.6f, 24f), new Vector2(-14f, 46f) },
        };

        /// <summary>Distance to the nearest track and how far along it.</summary>
        private static float TrackAt(float x, float z, out float along)
        {
            float best = 9f; along = 0f;
            foreach (var line in Tracks)
            {
                float run = 0f;
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    Vector2 a = line[i], b = line[i + 1];
                    float dx = b.x - a.x, dz = b.y - a.y, len2 = dx * dx + dz * dz, len = Mathf.Sqrt(len2);
                    float t = Mathf.Clamp01(((x - a.x) * dx + (z - a.y) * dz) / len2);
                    float ex = x - a.x - dx * t, ez = z - a.y - dz * t, d = ex * ex + ez * ez;
                    if (d < best * best) { best = Mathf.Sqrt(d); along = run + t * len; }
                    run += len;
                }
            }
            return best;
        }

        /// <summary>What changes slowly over the ground: worked out every half metre and blended between.</summary>
        private struct Zone
        {
            public float loose, patch, warm, bed, bank, ramp, t, gravel, wind, phase, mud, pad, track, run, rutFade, burnt, thrown, ray, layer, oil;

            public static Zone Lerp(in Zone a, in Zone b, float k) => new Zone
            {
                loose = a.loose + (b.loose - a.loose) * k, patch = a.patch + (b.patch - a.patch) * k, warm = a.warm + (b.warm - a.warm) * k,
                bed = a.bed + (b.bed - a.bed) * k, bank = a.bank + (b.bank - a.bank) * k, ramp = a.ramp + (b.ramp - a.ramp) * k, t = a.t + (b.t - a.t) * k,
                gravel = a.gravel + (b.gravel - a.gravel) * k, wind = a.wind + (b.wind - a.wind) * k, phase = a.phase + (b.phase - a.phase) * k,
                mud = a.mud + (b.mud - a.mud) * k, pad = a.pad + (b.pad - a.pad) * k, track = a.track + (b.track - a.track) * k, run = a.run + (b.run - a.run) * k,
                rutFade = a.rutFade + (b.rutFade - a.rutFade) * k, burnt = a.burnt + (b.burnt - a.burnt) * k, thrown = a.thrown + (b.thrown - a.thrown) * k,
                ray = a.ray + (b.ray - a.ray) * k, layer = a.layer + (b.layer - a.layer) * k, oil = a.oil + (b.oil - a.oil) * k,
            };
        }

        private static Zone ZoneAt(float x, float z)
        {
            var o = new Zone { t = 9f };
            float pad = o.pad = DesertPlan.PadAt(x, z);
            float wx = x + (LandNoise.Fbm(x * 0.21f, z * 0.21f, 41) - 0.5f) * 5f, wz = z + (LandNoise.Fbm(x * 0.21f, z * 0.21f, 42) - 0.5f) * 5f;
            float loose = LandNoise.Step(0.40f, 0.66f, LandNoise.Fbm(wx * 0.11f, wz * 0.11f, 43)) * (1f - pad * 0.55f);
            o.patch = LandNoise.Step(0.52f, 0.72f, LandNoise.Fbm(wx * 0.06f, wz * 0.06f, 44));
            o.warm = LandNoise.Step(0.55f, 0.75f, LandNoise.Fbm(wx * 0.047f + 9f, wz * 0.047f, 45));
            float ad = Mathf.Abs(x - DesertPlan.WadiX(z));
            if (ad < 16f)
            {
                DesertPlan.Bank(x, z, out float foot, out float span, out float ramp);
                float t = o.t = (ad - foot) / span;
                o.ramp = ramp;
                o.bed = LandNoise.Step(0.18f, -0.05f, t);
                o.bank = LandNoise.Step(-0.02f, 0.08f, t) * LandNoise.Step(1.08f, 0.9f, t);
            }
            o.loose = loose * (1f - o.bed * 0.8f);
            o.gravel = LandNoise.Step(0.48f, 0.68f, LandNoise.Fbm(wx * 0.19f, wz * 0.13f, 50)) * (1f - loose * 0.9f) + pad * 0.25f;
            o.gravel *= 1f - o.bank * 0.92f * (1f - o.ramp);
            if (o.bed > 0f) o.gravel = Mathf.Max(o.gravel, o.bed * LandNoise.Step(0.46f, 0.62f, LandNoise.Fbm(wx * 0.5f, wz * 0.12f, 51)));
            o.wind = LandNoise.Step(0.50f, 0.70f, LandNoise.Fbm(wx * 0.085f + 3f, wz * 0.085f, 54)) * (0.35f + 0.65f * o.loose) * (1f - o.bed) * (1f - o.bank) * (1f - pad * 0.7f);
            float ang = (LandNoise.Value(x * 0.045f, z * 0.045f, 55) - 0.5f) * 0.42f + 0.09f;
            o.phase = (wx * Mathf.Cos(ang) + wz * Mathf.Sin(ang)) / 0.36f + (LandNoise.Fbm(x * 0.55f, z * 0.55f, 56) - 0.5f) * 3.4f + (LandNoise.Value(z * 0.2f, x * 0.2f, 57) - 0.5f) * 5f;
            if (o.bed > 0f)
            {
                float mud = o.bed * LandNoise.Step(0.50f, 0.60f, LandNoise.Fbm(wx * 0.16f, wz * 0.09f, 58));
                o.mud = Mathf.Max(mud, o.bed * LandNoise.Step(14f, 5f, Mathf.Abs(z - 1f)) * LandNoise.Step(0.35f, 0.55f, LandNoise.Fbm(wx * 0.4f, wz * 0.4f, 59)));
            }
            o.track = TrackAt(x, z, out o.run);
            o.rutFade = LandNoise.Step(0.25f, 0.55f, LandNoise.Fbm(x * 0.13f, z * 0.13f, 70)) * (1f - o.bank);
            o.layer = (LandNoise.Fbm(x * 0.4f, z * 0.4f, 65) - 0.5f) * 1.3f;
            // the oil field: salt from the wells has bleached its sand, spilt crude lies on it in black patches
            o.oil = DesertPlan.OilFieldAt(x, z) * (0.62f + 0.38f * LandNoise.Step(0.34f, 0.62f, LandNoise.Fbm(wx * 0.17f, wz * 0.17f, 73))) * (1f - o.bank) * (1f - o.bed)
                * LR2.Core.LR2RunFlags.Number("-lr2OilGround", 1f);
            foreach (var c in DesertPlan.Craters)
            {
                float ex = x - c.x, ez = z - c.y, reach = c.z * 2.9f;
                if (ex > reach || ex < -reach || ez > reach || ez < -reach) continue;
                float q = Mathf.Sqrt(ex * ex + ez * ez) / c.z;
                if (q > 2.8f) continue;
                o.burnt = Mathf.Max(o.burnt, LandNoise.Step(0.95f, 0.15f, q + (LandNoise.Fbm(x * 2.5f, z * 2.5f, 72) - 0.5f) * 0.8f));
                o.thrown = Mathf.Max(o.thrown, LandNoise.Step(0.7f, 1.05f, q) * LandNoise.Step(2.1f, 1.2f, q));
                o.ray = Mathf.Max(o.ray, LandNoise.Step(0.62f, 0.85f, LandNoise.Value(Mathf.Atan2(ez, ex) * 5.5f + c.x, q * 0.7f, 71)) * LandNoise.Step(2.7f, 1.1f, q) * LandNoise.Step(0.8f, 1.2f, q));
            }
            return o;
        }

        // patterns that repeat, painted once: loose noise, stones, cracked mud
        private const int Tile = 512, Mask = Tile - 1;
        private const float NoiseMetres = 9f, StoneMetres = 4.2f, CrackMetres = 3.1f;
        private static float[] s_noise, s_stone, s_stoneId, s_crack, s_plate;
        private static byte[] s_tone;

        private static void Patterns()
        {
            if (s_noise != null) return;
            var noise = new float[Tile * Tile]; var stone = new float[Tile * Tile]; var id = new float[Tile * Tile];
            var crack = new float[Tile * Tile]; var plate = new float[Tile * Tile]; var tone = new byte[Tile * Tile];
            Parallel.For(0, Tile, y =>
            {
                for (int x = 0; x < Tile; x++)
                {
                    int i = y * Tile + x;
                    float u = x / (float)Tile, v = y / (float)Tile;
                    noise[i] = LandNoise.Tile(u, v, 9, 46) * 0.45f + LandNoise.Tile(u, v, 27, 47) * 0.32f + LandNoise.Tile(u, v, 96, 48) * 0.23f;
                    // two sizes of stone; the cell points repeat with the picture
                    for (int size = 0; size < 2; size++)
                    {
                        int cells = size == 0 ? 25 : 56;
                        Cells(u, v, cells, 52 + size, out float f1, out _, out float n);
                        float wide = 0.18f + 0.34f * n;
                        if (f1 < wide && n > id[i])
                        {
                            id[i] = n;
                            stone[i] = Mathf.Sqrt(1f - f1 * f1 / (wide * wide)) * StoneMetres / cells;
                            tone[i] = (byte)(LandNoise.Hash((int)(n * 4095f), size, 53) * 255f);
                        }
                    }
                    float bx = u + (LandNoise.Tile(u, v, 24, 60) - 0.5f) * 0.03f, by = v + (LandNoise.Tile(u, v, 24, 63) - 0.5f) * 0.03f;
                    Cells(bx, by, 14, 64, out float a, out float b, out float cell);
                    crack[i] = b - a; plate[i] = cell;
                }
            });
            s_noise = noise; s_stone = stone; s_stoneId = id; s_crack = crack; s_plate = plate; s_tone = tone;
        }

        private static void Cells(float u, float v, int cells, int seed, out float f1, out float f2, out float id)
        {
            float x = u * cells, z = v * cells;
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
            float a = 9f, b = 9f; id = 0f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int cx = ix + i, cz = iz + j, mx = (cx + cells) % cells, mz = (cz + cells) % cells;
                    float dx = cx + LandNoise.Hash(mx, mz, seed) - x, dz = cz + LandNoise.Hash(mx, mz, seed + 9) - z, d = dx * dx + dz * dz;
                    if (d < a) { b = a; a = d; id = LandNoise.Hash(mx, mz, seed + 17); }
                    else if (d < b) b = d;
                }
            f1 = Mathf.Sqrt(a); f2 = Mathf.Sqrt(b);
        }

        private static int Spot(float x, float z, float metres)
        {
            float k = Tile / metres;
            return (((int)(z * k + 40960f)) & Mask) * Tile + (((int)(x * k + 40960f)) & Mask);
        }

        private static Px Ground(float x, float z, in Zone o, bool fine)
        {
            var p = new Px { r = 168f, g = 137f, b = 99f, s = 0.02f, ao = 1f };
            float loose = o.loose, bed = o.bed, bank = o.bank;
            p = Mix(p, 196f, 160f, 111f, loose);
            p = Mix(p, 140f, 112f, 84f, o.patch * (1f - loose) * 0.85f);
            p = Mix(p, 182f, 138f, 92f, o.warm * 0.5f);
            if (bed > 0f) p = Mix(p, 156f, 128f, 96f, bed);

            // grain and mottle
            float n1 = s_noise[Spot(x, z, NoiseMetres)], n2 = s_noise[Spot(z + 3.1f, x + 5.7f, NoiseMetres * 0.23f)];
            float m = 1f + (n1 - 0.5f) * 0.30f + (n2 - 0.5f) * 0.10f * (1f - bank); p.r *= m; p.g *= m; p.b *= m;
            p.h += ((n1 - 0.5f) * 0.025f + (n2 - 0.5f) * 0.012f) * (1f - bank * 0.8f);

            // gravel: in streaks, on the hard ground and in the bars of the bed
            if (fine && o.gravel > 0.02f)
            {
                int at = Spot(x, z, StoneMetres);
                float id = s_stoneId[at];
                if (id > 1f - 0.6f * o.gravel && s_stone[at] > 0f)
                {
                    float tone = s_tone[at] / 255f;
                    float r = tone < 0.25f ? 98f : tone < 0.7f ? 152f : tone < 0.88f ? 180f : 128f;
                    p = Mix(p, r, r * (tone < 0.25f ? 0.86f : 0.82f), r * (tone > 0.88f ? 0.5f : 0.64f), 0.7f);
                    p.h += s_stone[at] * 0.16f;
                }
            }

            // salt-pale ground with black spills: uniforms, tan ones too, stand dark before it (measured in a picture: trousers 80, sand 107 to 134 of 255; before 72 against 103)
            if (o.oil > 0.01f)
            {
                float wet = LandNoise.Step(0.62f, 0.72f, n1) * o.oil;
                float k = 0.86f + 0.28f * n1;
                p = Mix(p, 214f * k, 188f * k, 152f * k, o.oil * 0.62f);
                p = Mix(p, 46f, 36f, 29f, wet * 0.72f);
                p.s += 0.24f * wet;
            }

            // wind ripples: patches that fade in and out, the lines bent and broken
            if (o.wind > 0.01f)
            {
                float s = o.phase - Mathf.Floor(o.phase);
                float crest = s < 0.68f ? s / 0.68f : (1f - s) / 0.32f;
                crest *= crest * (3f - 2f * crest);
                p.h += crest * 0.022f * o.wind;
                float lit = 1f + (crest - 0.5f) * 0.15f * o.wind; p.r *= lit; p.g *= lit; p.b *= lit;
            }

            // cracked mud where the last water stood
            if (o.mud > 0.01f)
            {
                p = Mix(p, 172f, 138f, 101f, o.mud);
                if (fine)
                {
                    int at = Spot(x, z, CrackMetres);
                    float edge = s_crack[at];
                    float crack = LandNoise.Step(0.11f, 0.02f, edge) * o.mud * 0.7f;
                    float shade = 1f + (s_plate[at] - 0.5f) * 0.14f * o.mud; p.r *= shade; p.g *= shade; p.b *= shade;
                    p = Mix(p, 76f, 57f, 40f, crack);
                    p.h += LandNoise.Step(0f, 0.35f, edge) * 0.022f * o.mud - crack * 0.02f;
                    p.ao *= 1f - crack * 0.4f;
                }
            }

            // banks: the layers the water cut through
            if (bank > 0.01f)
            {
                float k = DesertPlan.GroundY(x, z) * 3.4f + o.layer;
                int layer = Mathf.FloorToInt(k);
                float tone = LandNoise.Hash(layer, 3, 66), inLayer = k - layer;
                float cut = bank * (1f - o.ramp * 0.85f);
                p = Mix(p, 120f + 74f * tone, 88f + 60f * tone, 60f + 44f * tone, cut);
                float streak = (n1 - 0.5f) * 0.3f * cut; p.r *= 1f + streak; p.g *= 1f + streak; p.b *= 1f + streak;
                p.h += LandNoise.Step(0.02f, 0.2f, inLayer) * 0.022f * cut;
                p.ao *= 1f - LandNoise.Step(0.22f, 0f, inLayer) * 0.3f * cut;
            }
            // gravel fans where the ramps run out into the bed
            if (o.ramp > 0.05f && o.t < 0.5f && o.t > -0.8f)
                p = Mix(p, 148f, 124f, 96f, o.ramp * LandNoise.Step(0.4f, 0.6f, n2) * 0.7f);

            // tyre ruts
            if (o.track < 1.3f)
            {
                float off = Mathf.Abs(o.track - 0.86f);
                if (off < 0.24f)
                {
                    float rut = LandNoise.Step(0.24f, 0.14f, off) * o.rutFade;
                    float tread = o.run / 0.21f + (o.track - 0.86f) * 2.2f;
                    tread = tread - Mathf.Floor(tread) < 0.5f ? 1f : 0f;
                    p.h -= rut * (0.035f + 0.014f * tread);
                    float dim = 1f - rut * (0.13f + 0.09f * tread); p.r *= dim; p.g *= dim; p.b *= dim;
                }
                else if (off < 0.42f)
                {
                    float ridge = Mathf.Max(0f, 1f - Mathf.Abs(off - 0.31f) / 0.11f) * o.rutFade;
                    p.h += 0.02f * ridge; p.r += 10f * ridge; p.g += 8f * ridge; p.b += 5f * ridge;
                }
            }

            // shell craters: burnt middle, pale thrown earth and rays
            if (o.thrown > 0.01f) p = Mix(p, 204f, 166f, 118f, o.thrown * 0.55f * LandNoise.Step(0.35f, 0.65f, n2));
            if (o.burnt > 0.01f) p = Mix(p, 52f, 42f, 33f, o.burnt * 0.82f);
            if (o.ray > 0.01f) p = Mix(p, 78f, 60f, 44f, o.ray * 0.7f);
            if (fine && (o.burnt > 0.01f || o.thrown > 0.01f)) p.h += (n2 - 0.5f) * 0.05f;

            // shade at the foot of the banks
            if (o.t > -0.35f && o.t < 0.12f) p.ao *= 1f - 0.18f * LandNoise.Step(0.35f, 0f, Mathf.Abs(o.t + 0.06f)) * (1f - o.ramp);
            return p;
        }

        private static Color32 Tone(in Px p) => new Color32((byte)Mathf.Clamp(p.r, 0f, 255f), (byte)Mathf.Clamp(p.g, 0f, 255f), (byte)Mathf.Clamp(p.b, 0f, 255f), 255);

        private sealed class CorePixels { public int chunks; public float w, d; public Color32[][] albedo, normal, mask; public long patterns, painted; }
        private sealed class OuterPixels { public Color32[] a, nm; }
        private static Task<(CorePixels, OuterPixels)> s_painting;
        private static readonly List<(Renderer r, int chunk)> s_waiting = new List<(Renderer, int)>();

        /// <summary>
        /// Paints all the ground beside the building of the map (plain arithmetic, no engine objects): the renderers get their
        /// materials in <see cref="Finish"/>. A chunk of -1 is the outer ground.
        /// </summary>
        public static void Begin(int chunksX, int chunksZ, float w, float d)
        {
            _ = DesertPlan.Grid;
            s_waiting.Clear();
            s_painting = Task.Run(() =>
            {
                Patterns();
                var core = PaintCore(chunksX, chunksZ, w, d);
                return (core, PaintOuter());
            });
        }

        public static void Wants(Renderer r, int chunk) => s_waiting.Add((r, chunk));

        public static void Abort() { s_painting = null; s_waiting.Clear(); }

        public static void Finish()
        {
            if (s_painting == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (core, outer) = s_painting.Result;
            s_painting = null;
            long waited = clock.ElapsedMilliseconds;
            var mats = CoreMats(core);
            var around = OuterMat(outer);
            foreach (var (r, chunk) in s_waiting) if (r != null) r.sharedMaterial = chunk < 0 ? around : mats[chunk];
            s_waiting.Clear();
            Debug.Log($"[LR2] DESERT land paint (beside the build): {core.painted} ms; waited for {waited} ms, textures {clock.ElapsedMilliseconds - waited} ms");
        }

        private static CorePixels PaintCore(int chunksX, int chunksZ, float w, float d)
        {
            int n = chunksX * chunksZ;
            var albedo = new Color32[n][]; var normal = new Color32[n][]; var mask = new Color32[n][];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Parallel.For(0, n, i =>
            {
                float x0 = -DesertPlan.CoreX + (i % chunksX) * w, z0 = -DesertPlan.CoreZ + (i / chunksX) * d;
                float sx = w / Wide, sz = d / High;
                // the slow things on a coarse net, one step beyond every edge
                int cw = Wide / Coarse + 3, ch = High / Coarse + 3;
                var zones = new Zone[cw * ch];
                for (int y = 0; y < ch; y++)
                    for (int x = 0; x < cw; x++) zones[y * cw + x] = ZoneAt(x0 + ((x - 1) * Coarse + 0.5f) * sx, z0 + ((y - 1) * Coarse + 0.5f) * sz);
                var a = albedo[i] = new Color32[Wide * High];
                var hs = new float[(Wide + 2) * (High + 2)];
                var ms = mask[i] = new Color32[Wide / 2 * (High / 2)];
                var row = new Zone[cw];
                for (int y = -1; y <= High; y++)
                {
                    float fy = (y + Coarse) / (float)Coarse;
                    int cy = (int)fy;
                    for (int x = 0; x < cw; x++) row[x] = Zone.Lerp(zones[cy * cw + x], zones[(cy + 1) * cw + x], fy - cy);
                    for (int x = -1; x <= Wide; x++)
                    {
                        float fx = (x + Coarse) / (float)Coarse;
                        int c = (int)fx;
                        var zone = Zone.Lerp(row[c], row[c + 1], fx - c);
                        var p = Ground(x0 + (x + 0.5f) * sx, z0 + (y + 0.5f) * sz, zone, true);
                        hs[(y + 1) * (Wide + 2) + x + 1] = p.h;
                        if (x < 0 || y < 0 || x >= Wide || y >= High) continue;
                        a[y * Wide + x] = Tone(p);
                        if ((x & 1) == 0 && (y & 1) == 0)
                            ms[y / 2 * (Wide / 2) + x / 2] = new Color32(0, (byte)(Mathf.Clamp01(p.ao) * 255f), 255, (byte)(Mathf.Clamp01(p.s) * 255f));
                    }
                }
                var nm = normal[i] = new Color32[Wide * High];
                for (int y = 0; y < High; y++)
                    for (int x = 0; x < Wide; x++)
                    {
                        int at = (y + 1) * (Wide + 2) + x + 1;
                        float dx = (hs[at + 1] - hs[at - 1]) / (2f * sx) * 0.75f, dz = (hs[at + Wide + 2] - hs[at - Wide - 2]) / (2f * sz) * 0.75f;
                        nm[y * Wide + x] = Pack(dx, dz);
                    }
            });
            return new CorePixels { chunks = n, w = w, d = d, albedo = albedo, normal = normal, mask = mask, painted = clock.ElapsedMilliseconds };
        }

        private static Material[] CoreMats(CorePixels p)
        {
            int n = p.chunks;
            float w = p.w, d = p.d;
            var albedo = p.albedo; var normal = p.normal; var mask = p.mask;
            var grain = Grain();
            var mats = new Material[n];
            for (int i = 0; i < n; i++)
            {
                mats[i] = DesertLandMats.Painted("ground_" + i,
                    DesertLandMats.Upload("ga" + i, Wide, High, albedo[i], false, TextureWrapMode.Clamp),
                    DesertLandMats.Upload("gn" + i, Wide, High, normal[i], true, TextureWrapMode.Clamp),
                    DesertLandMats.Upload("gm" + i, Wide / 2, High / 2, mask[i], true, TextureWrapMode.Clamp));
                DesertLandMats.Detail(mats[i], grain, new Vector2(w / 1.7f, d / 1.7f));
            }
            return mats;
        }

        private static Color32 Pack(float dx, float dz)
        {
            float inv = 1f / Mathf.Sqrt(dx * dx + dz * dz + 1f);
            return new Color32(255, (byte)((-dz * inv * 0.5f + 0.5f) * 255f), 255, (byte)((-dx * inv * 0.5f + 0.5f) * 255f));
        }

        private static Texture2D s_grain;

        /// <summary>Close grain that repeats: colour in red, normal in green and alpha.</summary>
        private static Texture2D Grain()
        {
            if (s_grain != null) return s_grain;
            const int S = 256;
            var h = new float[S * S];
            var px = new Color32[S * S];
            Parallel.For(0, S, y =>
            {
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    h[y * S + x] = LandNoise.Tile(u, v, 24, 81) * 0.3f + LandNoise.Tile(u, v, 64, 82) * 0.35f + LandNoise.Tile(u, v, 128, 83) * 0.35f;
                }
            });
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float c = h[y * S + x];
                    float dx = (h[y * S + (x + 1) % S] - h[y * S + (x + S - 1) % S]) * 2.2f;
                    float dy = (h[(y + 1) % S * S + x] - h[(y + S - 1) % S * S + x]) * 2.2f;
                    var n = Pack(dx, dy);
                    byte tone = (byte)Mathf.Clamp((0.5f + (c - 0.5f) * 1.5f) * 255f, 0f, 255f);
                    px[y * S + x] = new Color32(tone, n.g, 128, n.a);
                }
            return s_grain = DesertLandMats.Upload("grain", S, S, px, true, TextureWrapMode.Repeat);
        }

        private const float Span = 480f, Fine = 84f;

        /// <summary>Picture place of the outer ground: half of it goes to the first 84 m.</summary>
        public static float OuterU(float x)
        {
            float a = Mathf.Abs(x);
            float f = a < Fine ? a / Fine * 0.6f : 0.6f + (a - Fine) / (Span - Fine) * 0.4f;
            return 0.5f + Mathf.Sign(x) * Mathf.Min(1f, f) * 0.5f;
        }

        private static float OuterX(float u)
        {
            float f = Mathf.Abs(u - 0.5f) * 2f;
            float a = f < 0.6f ? f / 0.6f * Fine : Fine + (f - 0.6f) / 0.4f * (Span - Fine);
            return Mathf.Sign(u - 0.5f) * a;
        }

        private const int OuterSize = 768;

        private static OuterPixels PaintOuter()
        {
            const int S = OuterSize, Step = 4, C = S / Step + 1;
            var a = new Color32[S * S];
            var hs = new float[S * S];
            var xs = new float[S];
            for (int i = 0; i < S; i++) xs[i] = OuterX((i + 0.5f) / S);
            Patterns();
            var zones = new Zone[C * C];
            var heights = new float[C * C];
            Parallel.For(0, C, y =>
            {
                for (int i = 0; i < C; i++)
                {
                    float x = xs[Mathf.Min(S - 1, i * Step)], z = xs[Mathf.Min(S - 1, y * Step)];
                    if (Mathf.Abs(x) < 46f && Mathf.Abs(z) < 42f) continue;
                    zones[y * C + i] = ZoneAt(x, z);
                    heights[y * C + i] = DesertPlan.RawY(x, z);
                }
            });
            Parallel.For(0, S, y =>
            {
                float z = xs[y];
                int cy = y / Step, cy1 = Mathf.Min(C - 1, cy + 1);
                for (int i = 0; i < S; i++)
                {
                    float x = xs[i];
                    if (Mathf.Abs(x) < 49f && Mathf.Abs(z) < 45f) { a[y * S + i] = new Color32(168, 137, 99, 255); continue; }
                    int cx = i / Step, cx1 = Mathf.Min(C - 1, cx + 1);
                    float kx = (i % Step) / (float)Step, ky = (y % Step) / (float)Step;
                    var zone = Zone.Lerp(Zone.Lerp(zones[cy * C + cx], zones[cy * C + cx1], kx), Zone.Lerp(zones[cy1 * C + cx], zones[cy1 * C + cx1], kx), ky);
                    var p = Ground(x, z, zone, false);
                    float far = LandNoise.Step(70f, 200f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)));
                    if (far > 0f)
                    {
                        // dark gravel plains and pale dune backs far out
                        float h = Mathf.Lerp(Mathf.Lerp(heights[cy * C + cx], heights[cy * C + cx1], kx), Mathf.Lerp(heights[cy1 * C + cx], heights[cy1 * C + cx1], kx), ky);
                        float plain = LandNoise.Step(0.46f, 0.66f, LandNoise.Fbm(x * 0.019f, z * 0.019f, 84));
                        p = Mix(p, 132f, 102f, 76f, plain * far * 0.8f);
                        p = Mix(p, 206f, 168f, 117f, LandNoise.Step(1.5f, 6f, h) * far * 0.6f);
                    }
                    a[y * S + i] = Tone(p);
                    hs[y * S + i] = p.h;
                }
            });
            var nm = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int l = Mathf.Max(0, x - 1), r = Mathf.Min(S - 1, x + 1), d = Mathf.Max(0, y - 1), u = Mathf.Min(S - 1, y + 1);
                    float dx = (hs[y * S + r] - hs[y * S + l]) / Mathf.Max(0.1f, xs[r] - xs[l]);
                    float dz = (hs[u * S + x] - hs[d * S + x]) / Mathf.Max(0.1f, xs[u] - xs[d]);
                    nm[y * S + x] = Pack(dx, dz);
                }
            return new OuterPixels { a = a, nm = nm };
        }

        private static Material OuterMat(OuterPixels p)
        {
            const int S = OuterSize;
            var mat = DesertLandMats.Painted("outer",
                DesertLandMats.Upload("oa", S, S, p.a, false, TextureWrapMode.Clamp),
                DesertLandMats.Upload("on", S, S, p.nm, true, TextureWrapMode.Clamp),
                DesertLandMats.Flat(0.02f));
            DesertLandMats.Detail(mat, Grain(), new Vector2(260f, 260f));
            return mat;
        }
    }
}
