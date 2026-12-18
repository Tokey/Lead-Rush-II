// LR2FxTextures: procedural effect textures (muzzle flash, smoke, debris, decals) for Lead Rush II.
// Pure math on arrays: only UnityEngine value types (Color32, Mathf). Deterministic (integer hash noise).
// All images: row 0 at the BOTTOM (Texture2D.SetPixels32 order). Atlas "row A" is the TOP row of the image,
// so frame index = rowFromTop * cols + col matches the Shuriken Texture Sheet Animation order.
using UnityEngine;

namespace LR2.EditorTools
{
    public struct FxImage
    {
        public int Width, Height;
        public Color32[] Pixels;
        public FxImage(int w, int h) { Width = w; Height = h; Pixels = new Color32[w * h]; }
    }

    public struct FxHoleImage
    {
        public int Width, Height;
        public Color32[] Color;   // sRGB colour + alpha
        public Color32[] Normal;  // tangent space, flat = (128,128,255), A = 255
    }

    public static class LR2FxTextures
    {
        // ------------------------------------------------------------------ public API

        /// <summary>1024x1024, 4x4 of 256 px. Rows from top: A side flash, B front star, C weak round, D suppressed puff.</summary>
        public static FxImage MuzzleFlashAtlas(int seed = 1)
        {
            var img = new FxImage(1024, 1024);
            var f = new Color32[256 * 256];
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 4; col++)
                {
                    int s = seed * 1000 + row * 50 + col * 7 + 3;
                    System.Array.Clear(f, 0, f.Length);
                    if (row == 0) FlashSide(f, s);
                    else if (row == 1) FlashStar(f, s);
                    else if (row == 2) FlashRound(f, s);
                    else FlashPuff(f, s);
                    Blit(img, f, 256, col, row, 4);
                }
            return img;
        }

        /// <summary>1024x1024, 8x8 of 128 px, frame 0 at top-left. RGB = lit from right/top/front, A = density.</summary>
        public static FxImage SmokeAtlas(int seed = 2)
        {
            var img = new FxImage(1024, 1024);
            RenderLitAtlas(img, 8, 8, 64, seed, SmokeP());
            return img;
        }

        /// <summary>1024x1024, 4x4 of 256 px: sixteen different soft puffs of gas, for jets and muzzle smoke. Same channels as the
        /// smoke atlas (RGB = lit from right/top/front, A = density), but every frame is a puff of its own and fills most of its
        /// cell. The smoke atlas is one puff that grows over 64 frames; a jet of many particles then shows the same small star
        /// shape over and over (runs b252_smoke1 and 2), instead of one cloud.</summary>
        public static FxImage GasAtlas(int seed = 5)
        {
            const int S = 256;
            var img = new FxImage(1024, 1024);
            var f = new Color32[S * S];
            var dens = new float[S * S];
            var hgt = new float[S * S];
            var soft = new float[S * S];
            for (int i = 0; i < 16; i++)
            {
                int s = seed * 1013 + i * 37;
                Gas(dens, S, s);
                System.Array.Copy(dens, hgt, dens.Length);
                SoftBlur(hgt, soft, S, 8);
                for (int k = 0; k < hgt.Length; k++) hgt[k] = hgt[k] * 1.0f + dens[k] * 0.2f;
                SoftBlur(dens, soft, S, 1);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        int x0 = x > 0 ? x - 1 : x, x1 = x < S - 1 ? x + 1 : x, y0 = y > 0 ? y - 1 : y, y1 = y < S - 1 ? y + 1 : y;
                        float gx = (hgt[y * S + x1] - hgt[y * S + x0]) * 0.5f * S * 0.16f;
                        float gy = (hgt[y1 * S + x] - hgt[y0 * S + x]) * 0.5f * S * 0.16f;
                        float inv = 1f / Mathf.Sqrt(gx * gx + gy * gy + 1f);
                        float dn = dens[y * S + x], thick = 1f - 0.25f * dn;
                        f[y * S + x] = C(Mathf.Clamp01(0.62f - 0.38f * gx * inv) * thick, Mathf.Clamp01(0.62f - 0.38f * gy * inv) * thick,
                            Mathf.Clamp01(0.45f + 0.5f * inv) * (1f - 0.15f * dn), dn);
                    }
                Blit(img, f, S, i % 4, i / 4, 4);
            }
            return img;
        }

        /// <summary>Density of one gas puff: seven soft lobes, bent and thinned out by noise.</summary>
        static void Gas(float[] dens, int S, int seed)
        {
            const int Lobes = 7;
            var lx = new float[Lobes]; var ly = new float[Lobes]; var lr = new float[Lobes];
            for (int i = 0; i < Lobes; i++)
            {
                float a = 6.2831853f * R(seed, 300 + i), d = 0.19f * Mathf.Sqrt(R(seed, 320 + i));
                lx[i] = 0.5f + d * Mathf.Cos(a); ly[i] = 0.5f + d * Mathf.Sin(a);
                lr[i] = (0.17f + 0.12f * R(seed, 340 + i)) * 0.62f;
            }
            float max = 1e-4f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    float px = u + (Fbm3(u * 3f, v * 3f, 0.5f, 3, seed + 100) - 0.5f) * 0.18f;
                    float py = v + (Fbm3(u * 3f, v * 3f, 0.5f, 3, seed + 200) - 0.5f) * 0.18f;
                    float env = 0f;
                    for (int i = 0; i < Lobes; i++)
                    {
                        float dx = px - lx[i], dy = py - ly[i];
                        env += Mathf.Exp(-(dx * dx + dy * dy) / (2f * lr[i] * lr[i]));
                    }
                    dens[y * S + x] = env;
                    if (env > max) max = env;
                }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S, env = dens[y * S + x] / max;
                    float n = Fbm3(u * 5f, v * 5f, 0.5f, 5, seed + 300);
                    float dn = Mathf.Clamp(env * (0.35f + 1.1f * n) - (1f - env) * 0.35f * (1f - n), 0f, 1f);
                    float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                    dens[y * S + x] = Mathf.Pow(dn, 1.15f) * (1f - Sstep(0.38f, 0.49f, r));
                }
        }

        /// <summary>Three passes of a running box blur in x and y (close to a Gaussian), radius in pixels.</summary>
        static void SoftBlur(float[] a, float[] tmp, int S, int radius)
        {
            float inv = 1f / (2 * radius + 1);
            for (int pass = 0; pass < 3; pass++)
            {
                for (int y = 0; y < S; y++)
                {
                    float sum = 0f;
                    for (int k = -radius; k <= radius; k++) sum += a[y * S + Mathf.Clamp(k, 0, S - 1)];
                    for (int x = 0; x < S; x++)
                    {
                        tmp[y * S + x] = sum * inv;
                        sum += a[y * S + Mathf.Min(x + radius + 1, S - 1)] - a[y * S + Mathf.Max(x - radius, 0)];
                    }
                }
                for (int x = 0; x < S; x++)
                {
                    float sum = 0f;
                    for (int k = -radius; k <= radius; k++) sum += tmp[Mathf.Clamp(k, 0, S - 1) * S + x];
                    for (int y = 0; y < S; y++)
                    {
                        a[y * S + x] = sum * inv;
                        sum += tmp[Mathf.Min(y + radius + 1, S - 1) * S + x] - tmp[Mathf.Max(y - radius, 0) * S + x];
                    }
                }
            }
        }

        /// <summary>512x512, 4x4 of 128 px: thin rising strand, alpha only (white RGB).</summary>
        public static FxImage WispAtlas(int seed = 3)
        {
            var img = new FxImage(512, 512);
            var f = new Color32[128 * 128];
            for (int i = 0; i < 16; i++)
            {
                System.Array.Clear(f, 0, f.Length);
                Wisp(f, seed * 977 + i * 31 + 5);
                Blit(img, f, 128, i % 4, i / 4, 4);
            }
            return img;
        }

        /// <summary>64x16. Head (white) at the right edge (+x), orange tail at the left.</summary>
        public static FxImage SparkStreak()
        {
            const int W = 64, Hh = 16;
            var img = new FxImage(W, Hh);
            for (int y = 0; y < Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float a = (x + 0.5f) / W;
                    float v = Mathf.Abs((y + 0.5f) / Hh * 2f - 1f);
                    float taper = Lerp(0.15f, 1f, Mathf.Pow(a, 1.6f));
                    float ht = (a - 0.84f) / 0.16f; float head = a > 0.84f ? Mathf.Sqrt(Mathf.Max(0f, 1f - ht * ht)) : 1f;
                    float across = Mathf.Clamp01(1f - v / (taper * head + 0.001f));
                    float core = across * across * (3f - 2f * across);
                    float alpha = core * Mathf.Clamp01(Mathf.Pow(a, 0.7f) * 1.25f) * Sstep(0f, 0.08f, a) * Sstep(1f, 0.94f, a);
                    float hot = Sstep(0.55f, 0.97f, a) * Mathf.Clamp01(across * 1.6f);
                    img.Pixels[y * W + x] = C(1f, Lerp(0.38f, 0.98f, hot), Lerp(0.04f, 0.88f, hot * hot), alpha);
                }
            return img;
        }

        /// <summary>256x256 = 4x4 of 64 px. Rows from top: concrete chips, wood splinters, dirt clods, pale plaster chips.</summary>
        public static FxImage DebrisAtlas(int seed = 4)
        {
            var img = new FxImage(256, 256);
            var f = new Color32[64 * 64];
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 4; col++)
                {
                    System.Array.Clear(f, 0, f.Length);
                    Debris(f, seed * 4001 + row * 101 + col * 13, row);
                    Blit(img, f, 64, col, row, 4);
                }
            return img;
        }

        /// <summary>512x512 = 4x4 of 128 px: billowing ground dust, channel layout as SmokeAtlas.</summary>
        public static FxImage DustAtlas(int seed = 5)
        {
            var img = new FxImage(512, 512);
            RenderLitAtlas(img, 4, 4, 16, seed, DustP());
            return img;
        }

        /// <summary>256x256 = 2x2 of 128 px. Frames from top-left: concrete, metal, wood, plaster/generic.</summary>
        public static FxHoleImage BulletHoleAtlas(int seed = 6)
        {
            var res = new FxHoleImage { Width = 256, Height = 256, Color = new Color32[256 * 256], Normal = new Color32[256 * 256] };
            var col = new Color32[128 * 128];
            var nor = new Color32[128 * 128];
            var h = new float[128 * 128];
            for (int k = 0; k < 4; k++)
            {
                System.Array.Clear(col, 0, col.Length);
                System.Array.Clear(h, 0, h.Length);
                HoleFrame(col, h, 128, k, seed * 313 + k * 17);
                HeightToNormal(h, nor, 128, k == 1 ? 7f : (k == 0 ? 9f : 6f));
                BlitRaw(res.Color, 256, col, 128, k % 2, k / 2, 2);
                BlitRaw(res.Normal, 256, nor, 128, k % 2, k / 2, 2);
            }
            return res;
        }

        /// <summary>256x256 irregular soot with radial streaks; dark colour, alpha = opacity.</summary>
        public static FxImage ScorchDecal(int seed = 7)
        {
            const int S = 256;
            var img = new FxImage(S, S);
            float ox = H01(1, 2, 3, seed) * 50f, oy = H01(4, 5, 6, seed) * 50f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = ((x + 0.5f) / S) * 2f - 1f, py = ((y + 0.5f) / S) * 2f - 1f;
                    float wx = px + (Fbm2(px * 2f + ox, py * 2f, 3, seed) - 0.5f) * 0.25f;
                    float wy = py + (Fbm2(px * 2f, py * 2f + oy, 3, seed + 1) - 0.5f) * 0.25f;
                    float r = Mathf.Sqrt(wx * wx + wy * wy) + 1e-5f;
                    float cx = wx / r, cy = wy / r;
                    float big = Fbm2(cx * 2.2f + ox, cy * 2.2f + oy, 3, seed + 2);
                    float streak = Fbm2(cx * 4.5f + oy, cy * 4.5f + ox, 3, seed + 3);
                    float R0 = 0.40f + (big - 0.5f) * 0.40f + (streak - 0.5f) * 0.10f;
                    R0 = Mathf.Min(R0, 0.88f);
                    float q = r / Mathf.Max(R0, 0.05f);
                    float tex = Fbm2(px * 9f, py * 9f, 4, seed + 4);
                    float a = Sstep(0f, 0.9f, Mathf.Clamp01((1f - q) * 1.5f + (tex - 0.5f) * 0.8f)) * (0.92f + 0.16f * streak) * (0.85f + 0.3f * tex);
                    float edge = Mathf.Clamp01(q * 1.3f);
                    edge *= edge;
                    float m = EdgeMask(x, y, S, 6, 14);
                    img.Pixels[y * S + x] = C(Lerp(0.03f, 0.16f, edge), Lerp(0.028f, 0.11f, edge), Lerp(0.025f, 0.075f, edge), a * 0.96f * m);
                }
            return img;
        }

        /// <summary>
        /// B289: where lightning met the ground, 512x512, two images. soot: a fused black core, thrown soot around it and branching
        /// burnt streaks (a Lichtenberg figure, the mark a strike leaves), dark colour, alpha = opacity. glow: the hot core and the
        /// first part of the streaks, white-yellow to orange-red, for an emissive decal that cools within seconds.
        /// </summary>
        public static (FxImage soot, FxImage glow) LightningScorch(int seed = 289)
        {
            const int S = 512;
            float[] line = new float[S * S], heat = new float[S * S];
            int rc = 0;
            float Rnd() => H01(rc++, 91, 7, seed);
            void Stamp(float cx, float cy, float rad, float v, float hv)
            {
                int x0 = Mathf.Max(0, (int)(cx - rad - 1f)), x1 = Mathf.Min(S - 1, (int)(cx + rad + 1f));
                int y0 = Mathf.Max(0, (int)(cy - rad - 1f)), y1 = Mathf.Min(S - 1, (int)(cy + rad + 1f));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / Mathf.Max(rad, 0.5f);
                        if (d >= 1f) continue;
                        float f = 1f - Sstep(0.3f, 1f, d);
                        int k = y * S + x;
                        line[k] = Mathf.Max(line[k], v * f);
                        heat[k] = Mathf.Max(heat[k], hv * f);
                    }
            }
            void Branch(float x, float y, float ang, float len, float width, int depth)
            {
                // the step follows the width, so thin tips stay a line and do not fall apart into dots
                float bend = (Rnd() - 0.5f) * 0.04f, gone = 0f;
                while (gone < len)
                {
                    float t = gone / len;
                    float w = width * (1f - 0.75f * t);
                    float step = Mathf.Clamp(w * 0.6f, 0.5f, 2f), share = step * 0.5f;
                    ang += bend * share + (Rnd() - 0.5f) * 0.5f * Mathf.Sqrt(share);
                    // a pull outward: the streaks of a strike run away from where it hit and do not curl back
                    float outAng = Mathf.Atan2(y - S * 0.5f, x - S * 0.5f);
                    ang += Wrap(outAng - ang) * 0.06f * share;
                    x += Mathf.Cos(ang) * step;
                    y += Mathf.Sin(ang) * step;
                    gone += step;
                    float r = Mathf.Sqrt((x - S * 0.5f) * (x - S * 0.5f) + (y - S * 0.5f) * (y - S * 0.5f)) / (S * 0.5f);
                    if (r > 0.93f) return;
                    Stamp(x, y, w, (1f - 0.55f * t) * (depth == 0 ? 1f : 0.85f), Mathf.Exp(-r * 6f) * (1f - t));
                    if (depth < 4 && len - gone > 16f && Rnd() < share * 0.05f / (1f + depth * 0.3f))
                        Branch(x, y, ang + (Rnd() < 0.5f ? -1f : 1f) * (0.35f + 0.6f * Rnd()), (len - gone) * (0.45f + 0.35f * Rnd()), w * 0.72f, depth + 1);
                }
            }
            int mains = 8 + (int)(Rnd() * 4f);
            for (int m = 0; m < mains; m++)
            {
                float a0 = (m + 0.35f * Rnd()) / mains * Mathf.PI * 2f, r0 = S * 0.05f;
                Branch(S * 0.5f + Mathf.Cos(a0) * r0, S * 0.5f + Mathf.Sin(a0) * r0, a0, S * (0.26f + 0.2f * Rnd()), 8f, 0);
            }
            var soot = new FxImage(S, S);
            var glow = new FxImage(S, S);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int k = y * S + x;
                    float px = ((x + 0.5f) / S) * 2f - 1f, py = ((y + 0.5f) / S) * 2f - 1f;
                    float wob = (Fbm2(px * 3f, py * 3f, 3, seed + 1) - 0.5f) * 0.12f;
                    float r = Mathf.Sqrt(px * px + py * py) + wob;
                    float tex = Fbm2(px * 14f, py * 14f, 4, seed + 2);
                    float edge = EdgeMask(x, y, S, 8, 24);
                    // 12-18: the first mark (core to 0.2, soot 0.45 strong, streaks 5.5 wide) could not be told from the cracks and stains of
                    // a concrete floor in the pictures; now the burnt middle is half as wide again and the soot reaches most of the way out
                    float core = 1f - Sstep(0.10f, 0.30f, r);               // fused, black
                    float halo = (1f - Sstep(0.15f, 0.78f, r)) * 0.8f;      // soot thrown around it
                    float ln = line[k];
                    float a = Mathf.Max(Mathf.Max(core, halo * (0.6f + 0.8f * tex)), ln * (0.85f + 0.3f * tex));
                    a = Mathf.Clamp01(a) * edge;
                    float e = 1f - Mathf.Max(core, ln);                       // the core and the streaks are burnt deepest
                    soot.Pixels[k] = C(Lerp(0.015f, 0.13f, e), Lerp(0.013f, 0.095f, e), Lerp(0.012f, 0.07f, e), a * 0.95f);
                    float h = Mathf.Clamp01(Mathf.Max((1f - Sstep(0f, 0.12f, r)) * (0.75f + 0.25f * tex), heat[k] * 0.9f)) * edge;
                    glow.Pixels[k] = C(h, 0.22f * h + 0.7f * h * h, 0.05f * h + 0.55f * h * h * h, h);
                }
            return (soot, glow);
        }

        /// <summary>
        /// B294: the two images of the glass of a scope lens, both 256x256 over the lens plane (the middle of the lens in the
        /// middle of the image). <c>disc</c>: white, alpha = 1 - r / 0.75 with r the distance from the middle in parts of the
        /// plane; a cutoff of 1 - R / 0.75 keeps the round lens of radius R. <c>dome</c>: the normals of a lens that bulges
        /// toward the eye, 26 degrees at r = 0.48, so the glass mirrors a wide, small picture of the place and not a flat window.
        /// </summary>
        public static (FxImage disc, FxImage dome) ScopeGlass()
        {
            const int S = 256;
            var disc = new FxImage(S, S);
            var dome = new FxImage(S, S);
            float slope = Mathf.Tan(26f * Mathf.Deg2Rad) / 0.48f;   // 16 degrees in hud17 mirrored little but the shooter
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = (x + 0.5f) / S - 0.5f, py = (y + 0.5f) / S - 0.5f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    disc.Pixels[y * S + x] = C(1f, 1f, 1f, Mathf.Clamp01(1f - r / 0.75f));
                    float nx = px * slope, ny = py * slope;
                    float inv = 1f / Mathf.Sqrt(nx * nx + ny * ny + 1f);
                    dome.Pixels[y * S + x] = C(0.5f + 0.5f * nx * inv, 0.5f + 0.5f * ny * inv, 0.5f + 0.5f * inv, 1f);
                }
            return (disc, dome);
        }

        /// <summary>256x256 tangent-space normal map of a thin ring (flat = 128,128,255). A = 255.</summary>
        public static FxImage ShockRing(int seed = 8)
        {
            const int S = 256;
            var img = new FxImage(S, S);
            float ox = H01(7, 7, 7, seed) * 40f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = ((x + 0.5f) / S) * 2f - 1f, py = ((y + 0.5f) / S) * 2f - 1f;
                    float r = Mathf.Sqrt(px * px + py * py) + 1e-5f;
                    float cx = px / r, cy = py / r;
                    float r0 = 0.70f + (Noise2(cx * 2f + ox, cy * 2f, seed) - 0.5f) * 0.03f;
                    float w = 0.055f * (1f + (Noise2(cx * 3f, cy * 3f + ox, seed + 1) - 0.5f) * 0.4f);
                    float d = (r - r0) / w;
                    float slope = 2f * d * Mathf.Exp(-d * d) * 0.85f;   // ridge: outer wall tilts outward (n.xy = -dh/dr * radial)
                    slope *= 1f - Sstep(0.9f, 0.98f, r);
                    float nx = cx * slope, ny = cy * slope;
                    float len = Mathf.Sqrt(nx * nx + ny * ny + 1f);
                    img.Pixels[y * S + x] = NormC(nx / len, ny / len, 1f / len);
                }
            return img;
        }

        /// <summary>256x1: black, deep red, orange, yellow-white (steel ~500 to 1100 C), u=0 cold.</summary>
        public static FxImage HeatGlowRamp()
        {
            var img = new FxImage(256, 1);
            float[] u = { 0f, 0.17f, 0.34f, 0.5f, 0.66f, 0.83f, 1f };
            float[] rr = { 0.00f, 0.30f, 0.62f, 0.84f, 1.00f, 1.00f, 1.00f };
            float[] gg = { 0.00f, 0.01f, 0.04f, 0.15f, 0.37f, 0.62f, 0.90f };
            float[] bb = { 0.00f, 0.00f, 0.00f, 0.00f, 0.02f, 0.14f, 0.58f };
            for (int x = 0; x < 256; x++)
            {
                float t = x / 255f;
                int i = 0;
                while (i < u.Length - 2 && t > u[i + 1]) i++;
                float k = Mathf.Clamp01((t - u[i]) / (u[i + 1] - u[i]));
                img.Pixels[x] = C(Lerp(rr[i], rr[i + 1], k), Lerp(gg[i], gg[i + 1], k), Lerp(bb[i], bb[i + 1], k), 1f);
            }
            return img;
        }

        // ------------------------------------------------------------------ noise / helpers
        static uint Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u ^ (uint)x * 668265263u ^ (uint)y * 2246822519u ^ (uint)z * 3266489917u;
                h = (h ^ (h >> 15)) * 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
                return h;
            }
        }
        static float H01(int x, int y, int z, int seed) { return (Hash(x, y, z, seed) >> 8) * (1f / 16777216f); }
        static float R(int seed, int i) { return H01(i, 17, 91, seed); }
        static float Quint(float t) { return t * t * t * (t * (t * 6f - 15f) + 10f); }
        static float Sstep(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }
        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

        static float Noise2(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = Quint(x - xi), fy = Quint(y - yi);
            float a = H01(xi, yi, 0, seed), b = H01(xi + 1, yi, 0, seed), c = H01(xi, yi + 1, 0, seed), d = H01(xi + 1, yi + 1, 0, seed);
            return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
        }
        static float Noise3(float x, float y, float z, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
            float fx = Quint(x - xi), fy = Quint(y - yi), fz = Quint(z - zi);
            float a0 = Lerp(H01(xi, yi, zi, seed), H01(xi + 1, yi, zi, seed), fx);
            float b0 = Lerp(H01(xi, yi + 1, zi, seed), H01(xi + 1, yi + 1, zi, seed), fx);
            float a1 = Lerp(H01(xi, yi, zi + 1, seed), H01(xi + 1, yi, zi + 1, seed), fx);
            float b1 = Lerp(H01(xi, yi + 1, zi + 1, seed), H01(xi + 1, yi + 1, zi + 1, seed), fx);
            return Lerp(Lerp(a0, b0, fy), Lerp(a1, b1, fy), fz);
        }
        // fractal sums, result roughly 0..1 centred 0.5, contrast stretched a little
        static float Fbm2(float x, float y, int oct, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                sum += amp * Noise2(x + i * 17.3f, y - i * 9.1f, seed + i * 131);
                norm += amp; amp *= 0.5f; x *= 2.03f; y *= 2.03f;
            }
            return Mathf.Clamp01((sum / norm - 0.5f) * 1.5f + 0.5f);
        }
        static float Fbm3(float x, float y, float z, int oct, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                sum += amp * Noise3(x + i * 17.3f, y - i * 9.1f, z + i * 5.7f, seed + i * 131);
                norm += amp; amp *= 0.5f; x *= 2.03f; y *= 2.03f; z *= 2.03f;
            }
            return Mathf.Clamp01((sum / norm - 0.5f) * 1.5f + 0.5f);
        }
        static byte B(float v) { return (byte)(Mathf.Clamp01(v) * 255f + 0.5f); }
        static Color32 C(float r, float g, float b, float a) { return new Color32(B(r), B(g), B(b), B(a)); }
        static Color32 NormC(float nx, float ny, float nz) { return new Color32(B(nx * 0.5f + 0.5f), B(ny * 0.5f + 0.5f), B(nz * 0.5f + 0.5f), 255); }
        static float EdgeMask(int x, int y, int S, int margin, int fade)
        {
            int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(S - 1 - x, S - 1 - y));
            return Sstep(margin - 1, margin + fade, d);
        }
        static float Wrap(float a)
        {
            while (a > 3.14159265f) a -= 6.2831853f;
            while (a < -3.14159265f) a += 6.2831853f;
            return a;
        }
        static void Blit(FxImage img, Color32[] f, int fs, int col, int rowFromTop, int rows)
        {
            BlitRaw(img.Pixels, img.Width, f, fs, col, rowFromTop, rows);
        }
        static void BlitRaw(Color32[] dst, int dw, Color32[] f, int fs, int col, int rowFromTop, int rows)
        {
            int y0 = (rows - 1 - rowFromTop) * fs, x0 = col * fs;
            for (int y = 0; y < fs; y++)
                System.Array.Copy(f, y * fs, dst, (y0 + y) * dw + x0, fs);
        }
        static Color32 Mask(Color32 c, float m)
        {
            if (m >= 0.999f) return c;
            return new Color32((byte)(c.r * m), (byte)(c.g * m), (byte)(c.b * m), (byte)(c.a * m));
        }

        // ------------------------------------------------------------------ muzzle flash
        static readonly float[] FlHeat = { 0f, 0.18f, 0.45f, 0.75f, 1.0f, 1.35f };
        // Pale gold edges and a white middle. The first version went down to dark red and saturated orange, which read as a
        // painted flame in daylight; burning powder gas is nearly white and only its thin rim is yellow-orange.
        static readonly float[] FlR = { 0.80f, 0.96f, 1.00f, 1.00f, 1.00f, 1.00f };
        static readonly float[] FlG = { 0.36f, 0.52f, 0.72f, 0.88f, 0.96f, 1.00f };
        static readonly float[] FlB = { 0.12f, 0.20f, 0.38f, 0.64f, 0.84f, 0.96f };

        // heat -> colour. heat>1 is white-hot. RGB is softly premultiplied (faint edge pixels add little light).
        static Color32 FlashColor(float heat, float alphaGain, float blueMix)
        {
            if (heat < 0f) heat = 0f;
            int i = 0;
            while (i < FlHeat.Length - 2 && heat > FlHeat[i + 1]) i++;
            float k = Mathf.Clamp01((heat - FlHeat[i]) / (FlHeat[i + 1] - FlHeat[i]));
            float r = Lerp(FlR[i], FlR[i + 1], k), g = Lerp(FlG[i], FlG[i + 1], k), b = Lerp(FlB[i], FlB[i + 1], k);
            if (blueMix > 0f) { r = Lerp(r, 0.62f, blueMix); g = Lerp(g, 0.70f, blueMix); b = Lerp(b, 0.95f, blueMix); }
            float a = Sstep(0.02f, 0.68f, heat) * alphaGain;    // wide ramp: the tongues thin out instead of ending in a hard edge
            float pm = Mathf.Pow(Mathf.Clamp01(a), 0.55f);
            return C(r * pm, g * pm, b * pm, a);
        }

        static void FlashSide(Color32[] f, int seed)
        {
            const int S = 256; const float mx = 40f, my = 128f;
            float L = Lerp(150f, 186f, R(seed, 1));
            float ratio = Lerp(2.5f, 3.0f, R(seed, 2));
            float hw = L / ratio * 0.5f;
            int np = R(seed, 3) < 0.5f ? 2 : 3;
            float[] pa = new float[3], pl = new float[3], pw = new float[3];
            pa[0] = Lerp(0.50f, 0.82f, R(seed, 4)); pa[1] = -Lerp(0.50f, 0.82f, R(seed, 5));
            pa[2] = (R(seed, 6) < 0.5f ? 1f : -1f) * Lerp(1.0f, 1.2f, R(seed, 7));
            for (int k = 0; k < 3; k++) { pl[k] = L * Lerp(0.34f, 0.52f, R(seed, 8 + k)); pw[k] = Lerp(8f, 12f, R(seed, 12 + k)); }
            pl[2] *= 0.7f;
            float ox = R(seed, 20) * 100f, oy = R(seed, 21) * 100f;
            float br = Lerp(0.9f, 1.12f, R(seed, 22));
            float pOff = Lerp(8f, 22f, R(seed, 23));
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = x + 0.5f - mx, py = y + 0.5f - my;
                    float rr = Mathf.Sqrt(px * px + py * py);
                    float ws = Mathf.Clamp01(rr / 60f) * 15f;
                    float wx = px + (Fbm2(x * 0.021f + ox, y * 0.021f, 3, seed) - 0.5f) * ws;
                    float wy = py + (Fbm2(x * 0.021f, y * 0.021f + oy, 3, seed + 1) - 0.5f) * ws;
                    float rag = Fbm2(x * 0.085f + ox, y * 0.085f + oy, 3, seed + 2) - 0.5f;
                    float tex = Fbm2(wx * 0.05f + ox, wy * 0.07f, 4, seed + 3);
                    float t = wx / L;
                    float dj = 0f;
                    if (t > -0.05f && t < 1f)
                    {
                        float tt = Mathf.Max(t, 0f);
                        float w = hw * 1.12f * Mathf.Sqrt(Mathf.Clamp01(tt / 0.24f)) * Mathf.Pow(1f - tt, 1.05f) * (1f + rag * 0.5f);
                        if (w > 0.8f) dj = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(wy) / w), 0.72f);
                        float ridge = 1f - Mathf.Abs(2f * Noise2(wx * 0.03f + ox, wy * 0.07f, seed + 7) - 1f);
                        float gap = Sstep(0.55f, 0.98f, ridge) * Sstep(0.18f, 0.5f, t);
                        dj *= (0.7f + 0.8f * tex) * (1f - 0.28f * gap);
                    }
                    float rear = Mathf.Exp(-((wx + 4f) * (wx + 4f) / 160f + wy * wy / 200f)) * (0.5f + 0.7f * tex);
                    float d = Mathf.Clamp01(dj);
                    for (int k = 0; k < np; k++)
                    {
                        float c = Mathf.Cos(pa[k]), s = Mathf.Sin(pa[k]);
                        float qx0 = px + (wx - px) * 0.35f - pOff, qy0 = py + (wy - py) * 0.35f;
                        float u = qx0 * c + qy0 * s, v = -qx0 * s + qy0 * c;
                        if (u > 0f && u < pl[k])
                        {
                            float w = pw[k] * Mathf.Sqrt(Mathf.Clamp01(u / (0.14f * pl[k]))) * Mathf.Pow(1f - u / pl[k], 0.8f) * (1f + rag * 0.9f);
                            if (w > 0.6f)
                            {
                                float dp = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v) / w), 0.75f) * (0.85f + 0.5f * tex) * 1.0f;
                                d = 1f - (1f - d) * (1f - Mathf.Clamp01(dp));
                            }
                        }
                    }
                    d = 1f - (1f - d) * (1f - Mathf.Clamp01(rear));
                    float core = Mathf.Exp(-(rr * rr) / (9f * 9f)) * 1.2f + Mathf.Exp(-((px - 22f) * (px - 22f) / 1400f + py * py / 60f)) * 0.5f;
                    float axis = Mathf.Exp(-(wy * wy) / (hw * hw * 0.12f)) * Mathf.Clamp01(1f - t) * Sstep(0f, 0.1f, t) * dj;
                    float heat = (d * (0.85f - 0.4f * Mathf.Clamp01(rr / L)) + core + axis * 0.55f) * br;
                    f[y * S + x] = Mask(FlashColor(heat, 1f, 0f), EdgeMask(x, y, S, 6, 12));
                }
        }

        static void FlashStar(Color32[] f, int seed)
        {
            const int S = 256;
            int n = 3 + (int)(R(seed, 1) * 2.999f);
            float[] la = new float[5], ll = new float[5], lw = new float[5];
            float a0 = R(seed, 2) * 6.2831853f;
            float baseR = Lerp(20f, 30f, R(seed, 3));
            float step = 6.2831853f / n;
            for (int k = 0; k < n; k++)
            {
                la[k] = a0 + k * step + (R(seed, 10 + k) - 0.5f) * 0.6f * step;
                ll[k] = Lerp(48f, 92f, R(seed, 20 + k));
                lw[k] = Lerp(0.26f, 0.40f, R(seed, 30 + k));
            }
            float cxo = 128f + (R(seed, 4) - 0.5f) * 10f, cyo = 128f + (R(seed, 5) - 0.5f) * 10f;
            float ox = R(seed, 6) * 100f, oy = R(seed, 7) * 100f;
            float br = Lerp(0.92f, 1.1f, R(seed, 8));
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = x + 0.5f - cxo, py = y + 0.5f - cyo;
                    float rr = Mathf.Sqrt(px * px + py * py);
                    float ws = Mathf.Clamp01(rr / 50f) * 16f;
                    float wx = px + (Fbm2(x * 0.024f + ox, y * 0.024f, 3, seed) - 0.5f) * ws;
                    float wy = py + (Fbm2(x * 0.024f, y * 0.024f + oy, 3, seed + 1) - 0.5f) * ws;
                    float r2 = Mathf.Sqrt(wx * wx + wy * wy) + 1e-4f;
                    float th = Mathf.Atan2(wy, wx);
                    float rag = Fbm2(x * 0.09f + ox, y * 0.09f + oy, 3, seed + 2) - 0.5f;
                    float tex = Fbm2(wx * 0.06f + ox, wy * 0.06f, 4, seed + 3);
                    float Rt = baseR * (1f + rag * 0.7f);
                    for (int k = 0; k < n; k++)
                    {
                        float dth = Wrap(th - la[k]);
                        float prof = Mathf.Exp(-(dth * dth) / (lw[k] * lw[k]));
                        Rt = Mathf.Max(Rt, baseR + ll[k] * prof * (1f + rag * 0.6f));
                    }
                    float q = r2 / Rt;
                    float d = Mathf.Pow(Mathf.Clamp01(1f - q), 0.6f) * (0.7f + 0.7f * tex);
                    float ridge = 1f - Mathf.Abs(2f * Noise2(Mathf.Cos(th) * 3f + ox, Mathf.Sin(th) * 3f + oy, seed + 9) - 1f);
                    d *= 1f - 0.30f * Sstep(0.55f, 0.98f, ridge) * Sstep(0.3f, 0.6f, q);
                    float core = Mathf.Exp(-(rr * rr) / (26f * 26f)) * 1.25f;
                    float heat = (d * 1.0f + core) * br;
                    f[y * S + x] = Mask(FlashColor(heat, 1f, 0f), EdgeMask(x, y, S, 6, 12));
                }
        }

        static void FlashRound(Color32[] f, int seed)
        {
            const int S = 256; const float mx = 56f, my = 128f;
            float rx = Lerp(46f, 62f, R(seed, 1)), ry = Lerp(36f, 48f, R(seed, 2));
            float L = Lerp(70f, 96f, R(seed, 3)), hw = Lerp(11f, 17f, R(seed, 4));
            float ox = R(seed, 6) * 100f, oy = R(seed, 7) * 100f;
            float br = Lerp(0.72f, 0.92f, R(seed, 8));
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = x + 0.5f - mx, py = y + 0.5f - my;
                    float rr = Mathf.Sqrt(px * px + py * py);
                    float ws = Mathf.Clamp01(rr / 40f) * 30f;
                    float wx = px + (Fbm2(x * 0.027f + ox, y * 0.027f, 3, seed) - 0.5f) * ws;
                    float wy = py + (Fbm2(x * 0.027f, y * 0.027f + oy, 3, seed + 1) - 0.5f) * ws;
                    float rag = Fbm2(x * 0.09f + ox, y * 0.09f + oy, 3, seed + 2) - 0.5f;
                    float tex = Fbm2(wx * 0.06f + ox, wy * 0.06f, 4, seed + 3);
                    float ex = (wx - 30f) / rx, ey = wy / ry;
                    float e = 1f - (ex * ex + ey * ey) * (1f + rag * 0.9f);
                    float d = Mathf.Pow(Mathf.Clamp01(e), 0.85f) * (0.5f + 1.0f * tex);
                    float t = wx / L;
                    if (t > 0f && t < 1f)
                    {
                        float w = hw * Mathf.Sqrt(Mathf.Clamp01(t / 0.2f)) * Mathf.Pow(1f - t, 0.9f) * (1f + rag * 1.4f);
                        if (w > 0.8f)
                        {
                            float dj = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(wy) / w), 0.8f) * (0.5f + 0.9f * tex) * 0.8f;
                            d = 1f - (1f - Mathf.Clamp01(d)) * (1f - Mathf.Clamp01(dj));
                        }
                    }
                    float core = Mathf.Exp(-(rr * rr) / (12f * 12f)) * 0.85f;
                    float heat = (d * 0.62f + core) * br;
                    f[y * S + x] = Mask(FlashColor(heat, 0.92f, 0f), EdgeMask(x, y, S, 6, 12));
                }
        }

        static void FlashPuff(Color32[] f, int seed)
        {
            const int S = 256; const float mx = 56f, my = 128f;
            float rx = Lerp(22f, 32f, R(seed, 1)), ry = Lerp(14f, 21f, R(seed, 2));
            float ox = R(seed, 6) * 100f, oy = R(seed, 7) * 100f;
            float br = Lerp(0.7f, 1f, R(seed, 8));
            float cx = Lerp(14f, 26f, R(seed, 9));
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = x + 0.5f - mx, py = y + 0.5f - my;
                    float rr = Mathf.Sqrt(px * px + py * py);
                    float ws = Mathf.Clamp01(rr / 30f) * 16f;
                    float wx = px + (Fbm2(x * 0.04f + ox, y * 0.04f, 3, seed) - 0.5f) * ws;
                    float wy = py + (Fbm2(x * 0.04f, y * 0.04f + oy, 3, seed + 1) - 0.5f) * ws;
                    float rag = Fbm2(x * 0.1f + ox, y * 0.1f + oy, 3, seed + 2) - 0.5f;
                    float tex = Fbm2(wx * 0.09f + ox, wy * 0.09f, 3, seed + 3);
                    float ex = (wx - cx) / rx, ey = wy / ry;
                    float e = 1f - (ex * ex + ey * ey) * (1f + rag * 1.0f);
                    float d = Mathf.Pow(Mathf.Clamp01(e), 0.9f) * (0.45f + 0.9f * tex);
                    float core = Mathf.Exp(-(rr * rr) / (8f * 8f)) * 0.28f;
                    float heat = (d * 0.42f + core) * br;
                    f[y * S + x] = Mask(FlashColor(heat, 0.55f, 0.35f), EdgeMask(x, y, S, 6, 12));
                }
        }

        // ------------------------------------------------------------------ smoke / dust
        // Billowing puff built from N soft spheres that drift out from a common origin, grow and dissolve.
        // Height H = sum of sphere caps (gives rolling lobes with creases); density = smoothstep(threshold, H + detail noise);
        // the threshold and the detail amplitude rise over time, so the late frames fray into wisps. The sphere set
        // is fixed per seed and all parameters are smooth in t, so consecutive frames evolve without popping.
        sealed class SmokeParams
        {
            public int n;
            public float wisp = 1f; public float cx, cy0, rise, spreadX, spreadY, rMin, rMax, r0, s0, warp, freq, thr0, thr1, soft, det0, det1, alpha0, alpha1, zScale, lightK, groundY, swirl, flatten;
            public bool ground;
        }
        static SmokeParams SmokeP()
        {
            return new SmokeParams { n = 16, cx = 0.5f, cy0 = 0.40f, rise = 0.10f, spreadX = 0.25f, spreadY = 0.24f, rMin = 0.085f, rMax = 0.145f, r0 = 1.0f, s0 = 0.06f,
                warp = 0.07f, freq = 4.0f, thr0 = 0.0f, thr1 = 1.6f, soft = 0.5f, det0 = 0.7f, det1 = 1.15f, alpha0 = 0.88f, alpha1 = 0.34f, zScale = 2.0f, lightK = 2.4f, swirl = 0.55f, flatten = 1f };
        }
        static SmokeParams DustP()
        {
            return new SmokeParams { n = 20, cx = 0.5f, cy0 = 0.25f, rise = 0.04f, spreadX = 0.36f, spreadY = 0.28f, rMin = 0.09f, rMax = 0.16f, r0 = 0.55f, s0 = 0.18f,
                warp = 0.06f, freq = 4.0f, thr0 = 0.0f, thr1 = 1.0f, soft = 0.5f, det0 = 0.6f, det1 = 1.0f, alpha0 = 0.85f, alpha1 = 0.30f, zScale = 1.6f, lightK = 2.6f, swirl = 0.0f, flatten = 0.8f, wisp = 0f, ground = true, groundY = 0.13f };
        }

        static void RenderLitAtlas(FxImage img, int cols, int rows, int count, int seed, SmokeParams p)
        {
            const int S = 128;
            var dens = new float[S * S];
            var hgt = new float[S * S];
            var f = new Color32[S * S];
            var tmp = new float[S * S];
            var pa = new float[p.n]; var pr = new float[p.n]; var pdx = new float[p.n]; var pdy = new float[p.n]; var psp = new float[p.n]; var pdl = new float[p.n];
            var prad = new float[p.n]; var qx = new float[p.n]; var qy = new float[p.n]; var qr = new float[p.n];
            for (int i = 0; i < p.n; i++)
            {
                // stratified angles keep the cluster centred; jitter keeps it organic
                float a = 6.2831853f * (i + (R(seed, 100 + i) - 0.5f) * 0.8f) / p.n + R(seed, 99) * 6.28f;
                pa[i] = a; pdx[i] = Mathf.Cos(a); pdy[i] = Mathf.Sin(a) * p.flatten;
                pr[i] = Lerp(p.rMin, p.rMax, R(seed, 120 + i)); prad[i] = i == 0 ? 0f : Mathf.Sqrt(0.10f + 0.90f * R(seed, 180 + i)); if (i == 0) pr[i] = p.rMax * 1.25f;
                psp[i] = Lerp(0.35f, 1f, R(seed, 140 + i));
                pdl[i] = R(seed, 160 + i);
                if (p.ground)
                {
                    // ground cloud: puffs spread along x, tallest in the middle, all resting near the ground
                    float xs = ((i + 0.5f + (R(seed, 100 + i) - 0.5f) * 0.8f) / p.n) * 2f - 1f;
                    float arch = 1f - xs * xs;
                    pdx[i] = xs; pdy[i] = arch * Lerp(0.15f, 1f, R(seed, 200 + i)) * p.flatten; prad[i] = 1f;
                    pr[i] *= 0.65f + 0.55f * arch; psp[i] = Lerp(0.75f, 1f, R(seed, 140 + i));
                }
            }
            for (int fr = 0; fr < count; fr++)
            {
                float t = count > 1 ? fr / (float)(count - 1) : 0f;
                float ease = 1f - Mathf.Pow(1f - t, 2.2f);
                float cy = p.cy0 + p.rise * ease;
                for (int i = 0; i < p.n; i++)
                {
                    float sw = p.swirl * t * (0.4f + 0.6f * psp[i]);
                    float cs = Mathf.Cos(sw), sn = Mathf.Sin(sw);
                    float ddx = pdx[i], ddy = pdy[i] / p.flatten;
                    float rx = ddx * cs - ddy * sn, ry = (ddx * sn + ddy * cs) * p.flatten;
                    float sp = Lerp(p.s0, 1f, ease) * psp[i];
                    qx[i] = p.cx + rx * p.spreadX * sp * prad[i];
                    qy[i] = cy + ry * p.spreadY * sp * prad[i] + (p.ground ? 0f : 0.04f * t * ry * prad[i]);
                    float bloom = 0.6f + 0.4f * Sstep(pdl[i] * 0.45f, pdl[i] * 0.45f + 0.30f, t);
                    qr[i] = pr[i] * Lerp(p.r0, 1f, ease) * bloom;
                }
                SmokeField(dens, hgt, S, t, seed, p, qx, qy, qr);
                Blur(hgt, tmp, S); Blur(dens, tmp, S);
                LightFromHeight(f, dens, hgt, S, p.lightK * (0.55f + 0.45f * t));
                Blit(img, f, S, fr % cols, fr / cols, rows);
            }
        }

        static void SmokeField(float[] dens, float[] hgt, int S, float t, int seed, SmokeParams p, float[] qx, float[] qy, float[] qr)
        {
            float thr = Lerp(p.thr0, p.thr1, t * 0.65f + t * t * 0.35f);
            float det = Lerp(p.det0, p.det1, t);
            float alphaScale = Lerp(p.alpha0, p.alpha1, Mathf.Pow(t, 0.8f));
            float z = t * p.zScale + (seed % 97) * 0.37f;
            float wa = p.warp * (0.5f + 0.9f * t);
            float wispAmt = Sstep(0.12f, 0.6f, t) * 0.45f * p.wisp;
            int n = p.n;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int idx = y * S + x;
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    float w1 = Fbm3(u * 3f, v * 3f, z * 0.5f, 2, seed) - 0.5f;
                    float w2 = Fbm3(u * 3f + 7.1f, v * 3f + 3.3f, z * 0.5f, 2, seed + 11) - 0.5f;
                    float sx = u + w1 * wa * 2f, sy = v + w2 * wa * 2f;
                    float H = 0f, env = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float dx = sx - qx[i], dy = sy - qy[i];
                        float d2 = (dx * dx + dy * dy) / (qr[i] * qr[i]);
                        if (d2 < 1f) H += Mathf.Pow(1f - d2, 1.6f);
                        if (d2 < 2.89f) { float e = 1f - d2 * (1f / 2.89f); env += e * e; }
                    }
                    if (env < 0.002f) { dens[idx] = 0f; hgt[idx] = 0f; continue; }
                    float ay = sy - t * 0.10f;
                    float nb = Fbm3(sx * p.freq, ay * p.freq * 0.65f, z, 4, seed + 23);
                    float nf = Fbm3(sx * p.freq * 2.6f, ay * p.freq * 1.5f, z * 1.3f + 5f, 3, seed + 31);
                    float Hn = H + (nb - 0.5f) * det * 1.5f + (nf - 0.5f) * det * 1.2f;
                    float a = 1f - Mathf.Exp(-p.soft * Mathf.Max(0f, Hn - thr));
                    // wisps: thin vertical strands that hang around the cluster, growing over time
                    float nw = Fbm3(sx * p.freq * 2.2f, ay * p.freq * 0.55f, z * 0.8f + 9f, 3, seed + 41);
                    float wisp = Sstep(0.58f, 0.86f, nw) * Sstep(0.08f, 0.9f, env) * wispAmt;
                    float dn = Mathf.Clamp01(Mathf.Pow(a, 1.15f) * 0.95f * Mathf.Clamp01(0.30f + 0.95f * nb + 0.5f * (nf - 0.5f)));
                    dn = Mathf.Max(dn, wisp * 0.5f);
                    if (p.ground) dn *= Sstep(p.groundY - 0.02f, p.groundY + 0.06f, v);
                    float m = EdgeMask(x, y, S, 6, 10);
                    dens[idx] = dn * alphaScale * m;
                    hgt[idx] = ((1.6f * (1f - Mathf.Exp(-0.8f * Mathf.Max(0f, Hn))) + 0.55f * (nb - 0.5f) + 0.3f * (nf - 0.5f)) * a + wisp * 0.3f) * m;
                }
        }

        static void Blur(float[] a, float[] tmp, int S)
        {
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int x0 = x > 0 ? x - 1 : x, x1 = x < S - 1 ? x + 1 : x, y0 = y > 0 ? y - 1 : y, y1 = y < S - 1 ? y + 1 : y;
                    tmp[y * S + x] = (a[y0 * S + x0] + a[y0 * S + x] + a[y0 * S + x1] + a[y * S + x0] + a[y * S + x] + a[y * S + x1] + a[y1 * S + x0] + a[y1 * S + x] + a[y1 * S + x1]) * (1f / 9f);
                }
            System.Array.Copy(tmp, a, a.Length);
        }

        static void LightFromHeight(Color32[] f, float[] dens, float[] hgt, int S, float k)
        {
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int x0 = x > 0 ? x - 1 : x, x1 = x < S - 1 ? x + 1 : x, y0 = y > 0 ? y - 1 : y, y1 = y < S - 1 ? y + 1 : y;
                    float gx = (hgt[y * S + x1] - hgt[y * S + x0]) * 0.5f * k;
                    float gy = (hgt[y1 * S + x] - hgt[y0 * S + x]) * 0.5f * k;
                    float inv = 1f / Mathf.Sqrt(gx * gx + gy * gy + 1f);
                    float nx = -gx * inv, ny = -gy * inv, nz = inv;
                    float dn = dens[y * S + x];
                    float thick = 1f - 0.3f * dn;
                    float lr = Mathf.Clamp01(0.55f + 0.8f * nx) * thick;
                    float lg = Mathf.Clamp01(0.55f + 0.8f * ny) * thick;
                    float lb = Mathf.Clamp01(0.25f + 0.75f * nz) * (1f - 0.22f * dn);
                    f[y * S + x] = C(lr, lg, lb, dn);
                }
        }

        // ------------------------------------------------------------------ wisps
        static void Wisp(Color32[] f, int seed)
        {
            const int S = 128;
            float ph = R(seed, 1) * 6.28f, fr = Lerp(0.9f, 1.8f, R(seed, 2)), amp = Lerp(0.05f, 0.11f, R(seed, 3));
            float baseX = 0.5f + (R(seed, 4) - 0.5f) * 0.12f;
            float ox = R(seed, 5) * 90f;
            float w0 = Lerp(0.010f, 0.016f, R(seed, 6)), w1 = Lerp(0.035f, 0.055f, R(seed, 7));
            float top = Lerp(0.78f, 0.92f, R(seed, 8));
            float lean = (R(seed, 9) - 0.5f) * 0.14f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    float vt = v / top;
                    float cx = baseX + lean * vt + amp * Mathf.Sin(6.2831f * (vt * fr) + ph) * (0.15f + vt)
                             + (Fbm2(vt * 3f + ox, 1.7f, 3, seed) - 0.5f) * 0.14f * vt;
                    float wob = (Fbm2(u * 9f + ox, v * 9f, 3, seed + 1) - 0.5f) * 0.045f * (0.3f + vt);
                    float dx = u - cx + wob;
                    float hw = Lerp(w0, w1, Mathf.Pow(Mathf.Clamp01(vt), 1.3f)) * (0.8f + 0.5f * Noise2(vt * 6f + ox, 3.3f, seed + 2));
                    float prof = Mathf.Exp(-(dx * dx) / (hw * hw));
                    float fade = Sstep(0.02f, 0.2f, v) * (1f - Sstep(0.55f, 1f, vt));
                    float brk = Sstep(0.25f, 0.6f, Fbm2(vt * 5f + ox, dx * 20f, 3, seed + 3));
                    float stripe = 0.7f + 0.5f * Fbm2(u * 30f + ox, v * 6f, 3, seed + 4);
                    float a = Mathf.Clamp01(prof * fade * brk * stripe * 0.9f) * EdgeMask(x, y, S, 6, 8);
                    f[y * S + x] = C(1f, 1f, 1f, a);
                }
        }

        // ------------------------------------------------------------------ debris
        static void Debris(Color32[] f, int seed, int kind)
        {
            const int S = 64;
            int nv = kind == 1 ? 10 : (kind == 2 ? 7 + (int)(R(seed, 1) * 5.99f) : 5 + (int)(R(seed, 1) * 3.99f));
            float[] ang = new float[14], rad = new float[14];
            float rot = R(seed, 2) * 6.2831853f;
            float sx, sy;
            if (kind == 1) { sx = Lerp(18f, 23f, R(seed, 3)); sy = Lerp(3.6f, 6.4f, R(seed, 4)); }
            else if (kind == 2) { sx = Lerp(12f, 19f, R(seed, 3)); sy = sx * Lerp(0.7f, 1f, R(seed, 4)); }
            else { sx = Lerp(13f, 21f, R(seed, 3)); sy = sx * Lerp(0.45f, 0.95f, R(seed, 4)); }
            for (int i = 0; i < nv; i++)
            {
                float a = 6.2831853f * (i + (R(seed, 10 + i) - 0.5f) * (kind == 1 ? 0.5f : 0.7f)) / nv;
                ang[i] = a;
                float r = Lerp(0.62f, 1f, R(seed, 30 + i));
                if (kind == 1) { float c = Mathf.Abs(Mathf.Cos(a)); r = Mathf.Max(Lerp(0.55f, 1f, R(seed, 30 + i)) * (0.35f + 0.65f * Mathf.Pow(c, 1.5f)), 0.18f); }
                if (kind == 2) r = Lerp(0.66f, 1f, R(seed, 30 + i));
                rad[i] = r;
            }
            ang[nv] = ang[0] + 6.2831853f; rad[nv] = rad[0];
            float[] tilt = new float[14], tdir = new float[14];
            for (int i = 0; i < nv; i++) { tilt[i] = Lerp(0.25f, 0.9f, R(seed, 50 + i)); tdir[i] = R(seed, 70 + i) * 6.2831853f; }
            float cr = Mathf.Cos(rot), sr = Mathf.Sin(rot);
            float shadeSeed = R(seed, 90);
            float br = Lerp(0.85f, 1.12f, R(seed, 91));
            float bR, bG, bB;
            if (kind == 0) { bR = 0.64f; bG = 0.62f; bB = 0.58f; }
            else if (kind == 1) { bR = 0.80f; bG = 0.60f; bB = 0.36f; }
            else if (kind == 2) { bR = 0.36f; bG = 0.25f; bB = 0.16f; }
            else { bR = 0.86f; bG = 0.84f; bB = 0.78f; }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x + 0.5f - S * 0.5f, dy = y + 0.5f - S * 0.5f;
                    float lx = (dx * cr + dy * sr) / sx, ly = (-dx * sr + dy * cr) / sy;
                    float r = Mathf.Sqrt(lx * lx + ly * ly);
                    if (r < 1e-4f) r = 1e-4f;
                    float th = Mathf.Atan2(ly, lx); if (th < ang[0]) th += 6.2831853f;
                    int s = 0;
                    while (s < nv - 1 && th > ang[s + 1]) s++;
                    float p0x = rad[s] * Mathf.Cos(ang[s]), p0y = rad[s] * Mathf.Sin(ang[s]);
                    float p1x = rad[s + 1] * Mathf.Cos(ang[s + 1]), p1y = rad[s + 1] * Mathf.Sin(ang[s + 1]);
                    float ex = p1x - p0x, ey = p1y - p0y;
                    float dxr = lx / r, dyr = ly / r;
                    float den = dxr * ey - dyr * ex;
                    float Rh = Mathf.Abs(den) > 1e-6f ? (p0x * ey - p0y * ex) / den : 1f;
                    float depth = (Rh - r) * Mathf.Min(sx, sy);
                    float a = Mathf.Clamp01(depth + 0.5f);
                    if (a <= 0f) continue;
                    float tx = Mathf.Cos(tdir[s]) * tilt[s], ty = Mathf.Sin(tdir[s]) * tilt[s];
                    if (kind == 2) { tx = tx * 0.25f + lx * 0.8f; ty = ty * 0.25f + ly * 0.8f; }
                    float ndl = (tx * -0.5f + ty * 0.6f + 0.62f) / Mathf.Sqrt(tx * tx + ty * ty + 1f);
                    float shade = 0.45f + 0.75f * Mathf.Clamp01(ndl);
                    if (depth < 2.5f) shade *= 0.8f + 0.08f * depth;
                    float grain = Fbm2(x * 0.3f + shadeSeed * 50f, y * 0.3f, 3, seed);
                    if (kind == 1)
                    {
                        shade *= 0.72f + 0.55f * Noise2(ly * 6f + shadeSeed * 30f, lx * 0.5f, seed + 5);
                        grain = 0.5f + (grain - 0.5f) * 0.4f;
                    }
                    float gm = (0.7f + 0.6f * grain) * shade * br;
                    if (kind == 2) gm *= 0.8f + 0.5f * Noise2(x * 0.7f, y * 0.7f, seed + 8);
                    f[y * S + x] = C(bR * gm, bG * gm, bB * gm, a);
                }
        }

        // ------------------------------------------------------------------ bullet holes
        static void HeightToNormal(float[] h, Color32[] nor, int S, float k)
        {
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int x0 = x > 0 ? x - 1 : x, x1 = x < S - 1 ? x + 1 : x, y0 = y > 0 ? y - 1 : y, y1 = y < S - 1 ? y + 1 : y;
                    float gx = (h[y * S + x1] - h[y * S + x0]) * 0.5f * k;
                    float gy = (h[y1 * S + x] - h[y0 * S + x]) * 0.5f * k;
                    float inv = 1f / Mathf.Sqrt(gx * gx + gy * gy + 1f);
                    nor[y * S + x] = NormC(-gx * inv, -gy * inv, inv);
                }
        }

        static void HoleFrame(Color32[] col, float[] h, int S, int kind, int seed)
        {
            float ox = R(seed, 1) * 80f, oy = R(seed, 2) * 80f;
            int nc = 4 + (int)(R(seed, 3) * 2.99f);
            float[] ca = new float[10], cl = new float[10];
            for (int i = 0; i < nc; i++) { ca[i] = R(seed, 10 + i) * 6.2831853f; cl[i] = Lerp(0.50f, 0.78f, R(seed, 30 + i)); }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px = ((x + 0.5f) / S) * 2f - 1f, py = ((y + 0.5f) / S) * 2f - 1f;
                    float r = Mathf.Sqrt(px * px + py * py) + 1e-5f;
                    float cx = px / r, cy = py / r;
                    float th = Mathf.Atan2(py, px);
                    float ang = Fbm2(cx * 2f + ox, cy * 2f + oy, 3, seed) - 0.5f;
                    float m = EdgeMask(x, y, S, 6, 6);
                    float cr = 0f, cg = 0f, cb = 0f, ca_ = 0f, hh = 0f;
                    if (kind == 0) // concrete crater with radial cracks and a pale chipped rim
                    {
                        float rim = 0.50f + ang * 0.28f;
                        float tex = Fbm2(px * 7f + ox, py * 7f, 4, seed + 3);
                        float inside = Sstep(rim + 0.05f, rim - 0.12f, r + (tex - 0.5f) * 0.18f);
                        float hole = 0.10f + ang * 0.1f;
                        float crack = 0f;
                        for (int i = 0; i < nc; i++)
                        {
                            float dth = Wrap(th - ca[i] + (Noise2(r * 7f + i * 5f, ox, seed + 6) - 0.5f) * 0.28f);
                            float wid = 0.022f * (1f - 0.7f * r / cl[i]);
                            if (r < cl[i] && r > 0.06f)
                                crack = Mathf.Max(crack, Mathf.Exp(-(dth * dth * r * r) / (wid * wid + 1e-5f)) * (1f - Sstep(cl[i] * 0.55f, cl[i], r)));
                        }
                        float hm = Sstep(hole + 0.03f, hole - 0.02f, r);
                        hh = -0.55f * inside * (1f - r / (rim + 0.05f)) - 0.9f * hm + 0.12f * Mathf.Exp(-((r - rim) * (r - rim)) / 0.0025f) - 0.22f * crack;
                        hh += (tex - 0.5f) * 0.1f * inside;
                        float pale = 0.62f + 0.35f * tex;
                        float dark = (1f - Sstep(rim * 0.2f, rim, r)) * 0.75f;
                        cr = Lerp(pale * 0.95f, 0.28f, dark); cg = Lerp(pale * 0.93f, 0.27f, dark); cb = Lerp(pale * 0.88f, 0.26f, dark);
                        cr = Lerp(cr, 0.02f, hm); cg = Lerp(cg, 0.02f, hm); cb = Lerp(cb, 0.02f, hm);
                        float ck = crack * (1f - inside);
                        cr = Lerp(cr, 0.12f, ck); cg = Lerp(cg, 0.12f, ck); cb = Lerp(cb, 0.12f, ck);
                        ca_ = Mathf.Max(inside * 0.95f, crack * 0.7f);
                    }
                    else if (kind == 1) // metal dent: dark hole, bright scraped ring
                    {
                        float hole = 0.085f;
                        float dent = Mathf.Exp(-(r * r) / (0.28f * 0.28f));
                        float lip = Mathf.Exp(-((r - 0.145f) * (r - 0.145f)) / 0.0016f);
                        float scr = Fbm2(th * 3.2f + ox, r * 7f, 3, seed + 2);
                        float scr2 = Noise2(cx * 14f + ox, cy * 14f + oy, seed + 4);
                        float ringM = Sstep(0.075f, 0.1f, r) * (1f - Sstep(0.2f + ang * 0.1f, 0.3f + ang * 0.12f, r));
                        float hm = Sstep(hole + 0.02f, hole - 0.01f, r);
                        hh = -0.35f * dent - 0.9f * hm + 0.25f * lip + (scr2 - 0.5f) * 0.1f * ringM;
                        float bright = 0.55f + 0.5f * scr2 * (0.6f + 0.6f * scr);
                        cr = Lerp(0.40f, bright * 0.95f, ringM); cg = Lerp(0.42f, bright * 0.96f, ringM); cb = Lerp(0.46f, bright, ringM);
                        cr = Lerp(cr, 0.02f, hm); cg = Lerp(cg, 0.02f, hm); cb = Lerp(cb, 0.025f, hm);
                        ca_ = Mathf.Max(Mathf.Max(ringM * 0.95f, dent * 0.55f * (1f - Sstep(0.35f, 0.5f, r))), hm);
                    }
                    else if (kind == 2) // wood: splinter streaks along x
                    {
                        float ex = px / 0.62f, ey = py / 0.20f;
                        float rag = Fbm2(px * 5f + ox, py * 5f, 3, seed + 1) - 0.5f;
                        float e = 1f - (ex * ex + ey * ey) * (1f + rag * 1.1f);
                        float str = Noise2(px * 2.4f + ox, py * 38f, seed + 3);
                        float str2 = Noise2(px * 5.5f + oy, py * 70f, seed + 5);
                        float lenMask = Sstep(0.0f, 0.5f, e + (str - 0.5f) * 0.9f * (0.4f + Mathf.Abs(ex)));
                        float hx = px / 0.13f, hy = py / 0.10f;
                        float hole = Sstep(1f, 0.7f, hx * hx + hy * hy + rag * 0.5f);
                        hh = (str - 0.5f) * 0.35f * lenMask + (str2 - 0.5f) * 0.12f * lenMask - 0.7f * hole - 0.25f * lenMask;
                        float lite = 0.55f + 0.75f * str2;
                        cr = Lerp(0.30f * lite, 0.86f * lite, str); cg = Lerp(0.18f * lite, 0.64f * lite, str); cb = Lerp(0.09f * lite, 0.38f * lite, str);
                        cr = Lerp(cr, 0.03f, hole); cg = Lerp(cg, 0.02f, hole); cb = Lerp(cb, 0.015f, hole);
                        ca_ = Mathf.Max(lenMask * 0.95f, hole);
                    }
                    else // plaster / generic with soot ring
                    {
                        float hole = 0.10f + ang * 0.08f;
                        float tex = Fbm2(px * 6f + ox, py * 6f, 4, seed + 3);
                        float chip = Sstep(0.34f + ang * 0.35f, 0.18f, r + (tex - 0.5f) * 0.14f);
                        float soot = Mathf.Pow(Mathf.Clamp01(1f - r / (0.78f + ang * 0.4f)), 1.6f) * (0.55f + 0.7f * tex);
                        float hm = Sstep(hole + 0.03f, hole - 0.02f, r);
                        hh = -0.35f * chip - 0.9f * hm + (tex - 0.5f) * 0.12f * chip;
                        float pale = 0.78f + 0.2f * tex;
                        float cw = chip * 0.85f * (1f - hm);
                        cr = Lerp(0.04f, pale, cw); cg = Lerp(0.04f, pale * 0.97f, cw); cb = Lerp(0.04f, pale * 0.9f, cw);
                        cr = Lerp(cr, 0.015f, hm); cg = Lerp(cg, 0.015f, hm); cb = Lerp(cb, 0.015f, hm);
                        ca_ = Mathf.Max(Mathf.Clamp01(soot * 0.85f), Mathf.Max(chip * 0.95f, hm));
                    }
                    ca_ *= m; hh *= m;
                    col[y * S + x] = C(cr, cg, cb, ca_);
                    h[y * S + x] = hh;
                }
        }
    }
}
