using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>The cells of the leaf sheet: 4 x 4, row by row from the bottom left.</summary>
    public enum Leaf
    {
        Dark, Young, Old, Dead,
        Blade, BladeBrown, Banana, Ear,
        Fern, ClumpDark, ClumpMid, ClumpBright,
        Bark, Stem, Moss, Petal,
    }

    /// <summary>
    /// One painted sheet for everything that grows: real leaf outlines, midribs and veins, holes and brown tips in the alpha and colour.
    /// One material for all plants, so a kind of plant is one draw call. The mips keep the share of covered texels of each cell,
    /// or far leaves thin away to nothing.
    /// </summary>
    public static class JungleGreenAtlas
    {
        private const int Size = 1024, Cells = 4, Cell = Size / Cells;
        private const float Cut = 0.45f;
        private static Material s_mat;
        private static Texture2D s_tex;

        public static Rect Uv(Leaf l)
        {
            int i = (int)l;
            const float pad = 2.5f / Size;
            return new Rect((i % Cells) * 0.25f + pad, (i / Cells) * 0.25f + pad, 0.25f - pad * 2f, 0.25f - pad * 2f);
        }

        public static void Forget()
        {
            if (s_mat != null) Object.Destroy(s_mat);
            if (s_tex != null) Object.Destroy(s_tex);
            s_mat = null; s_tex = null;
        }

        public static Material Get(JungleContext c)
        {
            if (s_mat != null) return s_mat;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            s_tex = Upload();
            Debug.Log($"[LR2] JUNGLE green sheet: waited and uploaded in {clock.ElapsedMilliseconds} ms");
            // the leaf template of the jungle: cut out and two sided in a shader variant the player build holds
            var m = new Material(c.Mat(JungleMat.FoliageLeaf)) { name = "M_Jungle_Green", enableInstancing = true, hideFlags = HideFlags.DontSave };
            m.SetTexture("_BaseColorMap", s_tex);
            m.SetTextureScale("_BaseColorMap", Vector2.one);
            m.SetTexture("_NormalMap", null);
            m.DisableKeyword("_NORMALMAP");
            m.SetColor("_BaseColor", new Color(0.86f, 0.87f, 0.82f));
            Set(m, "_AlphaCutoff", Cut);
            Set(m, "_Smoothness", 0.4f);
            // the template's mask drives the gloss: held low, or the leaves shine like plastic
            Set(m, "_SmoothnessRemapMin", 0.03f); Set(m, "_SmoothnessRemapMax", 0.22f);   // dull: rain on them, no plastic
            Set(m, "_Metallic", 0f);
            // the back of a leaf is lit as its front: against the sun it glows through, without a new shader (but see OwnBacks)
            Set(m, "_DoubleSidedNormalMode", 2f);
            if (m.HasProperty("_DoubleSidedConstants")) m.SetVector("_DoubleSidedConstants", new Vector4(1f, 1f, 1f, 0f));
            m.renderQueue = 2450;
            return s_mat = m;
        }

        /// <summary>
        /// For the big fronds: their backs get their own normal. Lit as the front, a frond between the eye and the low sun was seen
        /// from under its normal: full mirror glare, a whole slope of white ferns. The renderer's glow lets the light through instead.
        /// </summary>
        public static void OwnBacks(Material m)
        {
            Set(m, "_DoubleSidedNormalMode", 1f);
            if (m.HasProperty("_DoubleSidedConstants")) m.SetVector("_DoubleSidedConstants", new Vector4(1f, 1f, -1f, 0f));
        }

        private static void Set(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }

        private static System.Threading.Tasks.Task<Color32[]> s_painting;

        /// <summary>Starts the painting on other threads while the ground and the ruins are built; the texture is made when asked for.</summary>
        public static void PaintAhead()
        {
            if (s_painting == null && s_mat == null) s_painting = System.Threading.Tasks.Task.Run(Paint);
        }

        private static Color32[] Paint()
        {
            var px = new Color32[Size * Size];
            System.Threading.Tasks.Parallel.For(0, 16, cell =>
            {
                int ox = (cell % Cells) * Cell, oy = (cell / Cells) * Cell;
                for (int y = 0; y < Cell; y++)
                    for (int x = 0; x < Cell; x++)
                    {
                        var t = Texel((Leaf)cell, (x + 0.5f) / Cell * 2f - 1f, (y + 0.5f) / Cell);
                        if ((Leaf)cell != Leaf.Bark)
                        {
                            // blotches of older and younger green inside every leaf
                            float n = Mathf.PerlinNoise(x * 0.045f + cell * 7.3f, y * 0.045f) - 0.5f;
                            float m = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.11f, y * 0.11f + cell * 3.1f) - 0.62f) * 4f);
                            float shade = 1f + n * 0.55f;
                            t = new Color32((byte)Mathf.Min(255f, t.r * shade * (1f + 0.35f * m)), (byte)Mathf.Min(255f, t.g * shade), (byte)Mathf.Min(255f, t.b * shade * (1f - 0.3f * m)), t.a);
                        }
                        px[(oy + y) * Size + ox + x] = t;
                    }
            });
            return px;
        }

        private static Texture2D Upload()
        {
            PaintAhead();
            var px = s_painting.Result;
            s_painting = null;
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, false)
            { name = "j_green_sheet", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px, 0);
            Mips(t, px);
            t.Apply(false, true);
            return t;
        }

        private static void Mips(Texture2D t, Color32[] src)
        {
            var cover = new float[16];
            for (int c = 0; c < 16; c++) cover[c] = Cover(src, Size, c, 1f);
            int size = Size;
            for (int mip = 1; mip < t.mipmapCount; mip++)
            {
                int half = Mathf.Max(1, size / 2);
                var dst = new Color32[half * half];
                for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++)
                    {
                        int r = 0, g = 0, b = 0, a = 0, w = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            var s = src[Mathf.Min(size - 1, y * 2 + k / 2) * size + Mathf.Min(size - 1, x * 2 + k % 2)];
                            int ww = s.a + 1;
                            r += s.r * ww; g += s.g * ww; b += s.b * ww; a += s.a; w += ww;
                        }
                        dst[y * half + x] = new Color32((byte)(r / w), (byte)(g / w), (byte)(b / w), (byte)(a / 4));
                    }
                var shown = (Color32[])dst.Clone();
                if (half >= 8)
                    for (int c = 0; c < 16; c++)
                    {
                        if (cover[c] > 0.99f) continue;
                        float lo = 0.6f, hi = 4f;
                        for (int i = 0; i < 7; i++)
                        {
                            float mid = (lo + hi) * 0.5f;
                            if (Cover(dst, half, c, mid) < cover[c]) lo = mid; else hi = mid;
                        }
                        int n = half / Cells, ox = (c % Cells) * n, oy = (c / Cells) * n;
                        for (int y = oy; y < oy + n; y++)
                            for (int x = ox; x < ox + n; x++) shown[y * half + x].a = (byte)Mathf.Min(255f, dst[y * half + x].a * lo);
                    }
                t.SetPixels32(shown, mip);
                src = dst; size = half;
            }
        }

        private static float Cover(Color32[] px, int size, int cell, float scale)
        {
            int n = size / Cells, ox = (cell % Cells) * n, oy = (cell / Cells) * n, hit = 0;
            for (int y = oy; y < oy + n; y++)
                for (int x = ox; x < ox + n; x++) if (px[y * size + x].a * scale > Cut * 255f) hit++;
            return hit / (float)(n * n);
        }

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
        private static float Noise(float x, float y) => Mathf.PerlinNoise(x + 17.3f, y + 5.1f);
        private static float Hash(float a, float b) { float s = Mathf.Sin(a * 127.1f + b * 311.7f) * 43758.5453f; return s - Mathf.Floor(s); }

        /// <summary>u -1..1 across the leaf, v 0..1 from the stalk to the tip.</summary>
        private static Color32 Texel(Leaf l, float u, float v)
        {
            float n = Noise(u * 5f, v * 9f), fine = Noise(u * 31f, v * 47f), au = Mathf.Abs(u);
            switch (l)
            {
                case Leaf.Dark: return Broad(u, v, C(30, 66, 22), C(52, 96, 30), 0.92f, 0.10f, false, n, fine);
                case Leaf.Young: return Broad(u, v, C(86, 138, 34), C(142, 184, 52), 0.90f, 0.04f, false, n, fine);
                case Leaf.Old: return Broad(u, v, C(56, 84, 28), C(112, 126, 40), 0.94f, 0.55f, true, n, fine);
                case Leaf.Dead: return Broad(u, v, C(58, 45, 30), C(104, 86, 56), 0.82f, 0.8f, true, n, fine);
                case Leaf.Blade:
                case Leaf.BladeBrown:
                    {
                        float w = 0.9f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(v * 0.92f + 0.07f)), 0.6f) * (1f - v * v * 0.35f);
                        Color c = Color.Lerp(C(40, 82, 24), C(104, 150, 40), Mathf.Clamp01(n * 1.3f - 0.2f + (1f - au) * 0.1f));
                        if (au < 0.07f) c = C(132, 158, 62);
                        c *= 0.92f + 0.16f * Noise(u * 26f, v * 1.5f);
                        float tip = l == Leaf.BladeBrown ? 0.48f : 0.92f;
                        float brown = Mathf.Clamp01((v + (fine - 0.5f) * 0.14f - tip) * 6f);
                        c = Color.Lerp(c, Color.Lerp(C(150, 118, 52), C(92, 62, 32), fine), brown);
                        return A(c, au < w ? 1f : 0f);
                    }
                case Leaf.Banana:
                    {
                        float w = 0.96f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(v * 0.9f + 0.06f)), 0.42f);
                        // the splits run along the side veins
                        float s = v * 13f - au * 1.7f + (u > 0f ? 0.5f : 0f), k = Mathf.Floor(s);
                        bool split = Hash(k, u > 0f ? 1f : 2f) > 0.56f && s - k < 0.16f && au > 0.2f + Hash(k, 7f) * 0.5f;
                        Color c = Color.Lerp(C(48, 98, 30), C(116, 164, 44), Mathf.Clamp01(n * 1.4f - 0.3f));
                        // side veins: thin, wandering, barely lighter; no regular bands
                        float vn = Mathf.Repeat(v * 17f - au * 3.1f + (Noise(u * 3f + 7f, v * 5f) - 0.5f) * 1.7f, 1f);
                        if (vn < 0.09f) c = Color.Lerp(c, C(134, 166, 62), 0.3f * Noise(u * 4f, v * 8f + 3f) + 0.08f);
                        c *= 0.86f + 0.28f * Noise(u * 2.3f + 11f, v * 3.1f) * (0.9f + 0.2f * fine);
                        // dead spots with a yellow ring, and a wet sheen in streaks
                        float spot = Noise(u * 8f + 21f, v * 15f);
                        if (spot > 0.7f) c = Color.Lerp(c, spot > 0.76f ? C(92, 66, 30) : C(150, 148, 50), Mathf.Clamp01((spot - 0.7f) * 14f));
                        c = Color.Lerp(c, C(150, 172, 140), Mathf.Clamp01((Noise(u * 3f + 31f, v * 4f) - 0.66f) * 3f) * 0.4f);
                        if (au < 0.04f * (1.2f - v)) c = C(138, 158, 74);
                        float edge = Mathf.Clamp01((au / Mathf.Max(0.05f, w) - 0.8f + (Noise(u * 6f, v * 11f) - 0.5f) * 0.55f + Mathf.Max(0f, v - 0.8f)) * 6f);
                        c = Color.Lerp(c, C(122, 92, 40), edge);
                        return A(c, au < w && !split ? 1f : 0f);
                    }
                case Leaf.Ear:
                    {
                        // heart shape: two round lobes at the stalk, a point at the far end
                        float w = v < 0.45f ? 0.95f * Mathf.Sqrt(Mathf.Clamp01(1f - Mathf.Pow((0.4f - v) / 0.4f, 2f))) + 0.02f
                                            : 0.955f * Mathf.Pow(Mathf.Clamp01((1f - v) / 0.55f), 0.8f);
                        bool notch = v < 0.2f && au < (0.2f - v) * 1.5f;
                        Color c = Color.Lerp(C(34, 80, 28), C(80, 132, 40), Mathf.Clamp01(n * 1.3f - 0.2f));
                        float a = Mathf.Atan2(au, v - 0.2f), rib = Mathf.Abs(Mathf.Sin(a * 6.5f));
                        if (au < 0.026f || (rib < 0.045f + (n - 0.5f) * 0.05f && au < w * 0.8f)) c = Color.Lerp(c, C(112, 146, 72), 0.35f);
                        if (Noise(u * 7f + 2f, v * 9f) > 0.72f) c = Color.Lerp(c, C(118, 96, 36), 0.7f);
                        c *= 0.86f + 0.28f * Noise(u * 2f + 5f, v * 2.6f);
                        c *= 0.94f + fine * 0.12f;
                        if (au > w - 0.07f) c = Color.Lerp(c, C(110, 104, 40), n);
                        return A(c, au < w && !notch ? 1f : 0f);
                    }
                case Leaf.Fern:
                    {
                        // a whole frond: pinnae in pairs, slanting to the tip, each with a toothed edge
                        float taper = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(v * 0.86f + 0.1f)), 0.7f) * (1f - v * 0.25f);
                        float s = (v - au * 0.1f) * 19f, f = s - Mathf.Floor(s);
                        float along = au / Mathf.Max(0.02f, taper);
                        float blade = 0.46f * (1f - along * along * 0.7f) - 0.07f * Mathf.Abs(Mathf.Sin(au * 34f));
                        bool leaf = along < 0.97f && Mathf.Abs(f - 0.5f) < blade && v > 0.04f;
                        bool stem = au < 0.035f * (1.1f - v) + 0.006f;
                        Color c = Color.Lerp(C(34, 78, 22), C(98, 148, 38), Mathf.Clamp01(n * 0.9f + v * 0.35f - 0.2f));
                        if (Mathf.Abs(f - 0.5f) < 0.05f) c = Color.Lerp(c, C(130, 160, 62), 0.6f);
                        c = Color.Lerp(c, C(128, 92, 40), Mathf.Clamp01((along - 0.82f + (n - 0.6f)) * 3f));
                        if (stem) c = C(84, 88, 40);
                        return A(c, leaf || stem ? 1f : 0f);
                    }
                case Leaf.ClumpDark: return Clump(u, v, C(22, 50, 18), C(56, 92, 30), 3);
                case Leaf.ClumpMid: return Clump(u, v, C(40, 76, 22), C(94, 128, 38), 11);
                case Leaf.ClumpBright: return Clump(u, v, C(70, 104, 26), C(146, 164, 52), 23);
                case Leaf.Bark:
                    {
                        float furrow = Noise(u * 7f + Noise(u * 2f, v * 5f), v * 2.2f);
                        Color c = Color.Lerp(C(40, 30, 20), C(142, 122, 94), Mathf.Clamp01((furrow - 0.3f) * 2.4f + (fine - 0.4f) * 0.5f));
                        if (Noise(u * 4f, v * 17f) > 0.66f) c *= 0.66f;
                        c = Color.Lerp(c, C(158, 160, 134), Mathf.Clamp01((Noise(u * 5f + 3f, v * 6f) - 0.63f) * 5f));
                        c = Color.Lerp(c, C(72, 92, 40), Mathf.Clamp01((Noise(u * 3f + 9f, v * 4f) - 0.56f) * 4f));
                        return A(c, 1f);
                    }
                case Leaf.Stem:
                    {
                        Color c = Color.Lerp(C(78, 108, 36), C(140, 152, 62), Noise(u * 14f, v * 1.3f));
                        float node = Mathf.Min(Mathf.Abs(v - 0.05f), Mathf.Abs(v - 0.55f));
                        if (node < 0.012f) c = Color.Lerp(c, C(150, 140, 90), 0.4f); else if (node < 0.03f) c *= 0.82f;
                        c = Color.Lerp(c, C(120, 100, 52), Mathf.Clamp01((n - 0.62f) * 4f));
                        return A(c, 1f);
                    }
                case Leaf.Moss:
                    {
                        Color c = Color.Lerp(C(30, 52, 16), C(104, 128, 34), Mathf.Clamp01((Noise(u * 11f, v * 22f) - 0.3f) * 1.7f + (fine - 0.5f) * 0.7f));
                        return A(c, 1f);
                    }
                default:
                    {
                        float w = 0.85f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(v * 0.9f + 0.04f)), 0.75f) * (1f - v * 0.3f);
                        Color c = Color.Lerp(C(170, 26, 16), C(244, 116, 24), Mathf.Clamp01(v * 0.8f + n - 0.5f));
                        if (v > 0.86f) c = C(236, 190, 40);
                        return A(c, au < w ? 1f : 0f);
                    }
            }
        }

        private static Color32 A(Color c, float a) { c.a = a; return c; }

        private static Color32 Broad(float u, float v, Color dark, Color light, float wide, float wear, bool holes, float n, float fine)
        {
            float au = Mathf.Abs(u);
            // drip tip
            float w = wide * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(v * 0.86f + 0.05f)), 0.75f) * (v > 0.8f ? 1f - (v - 0.8f) * 3.6f : 1f);
            w = Mathf.Max(w, v > 0.04f && v < 0.985f ? 0.035f : 0f);
            bool inside = au < w * (1f + (n - 0.5f) * 0.07f);
            Color c = Color.Lerp(dark, light, Mathf.Clamp01(n * 1.3f - 0.25f + (1f - au) * 0.12f));
            float vein = Mathf.Abs(Mathf.Repeat(v * 7.5f - au * 2.6f, 1f) - 0.5f);
            if (vein < 0.035f && au > 0.04f) c = Color.Lerp(c, light * 1.2f, 0.25f * Noise(u * 9f, v * 6f + 2f) + 0.08f);
            if (au < 0.045f * (1.15f - v)) c = Color.Lerp(light, C(176, 186, 96), 0.55f);
            c *= 0.93f + fine * 0.14f;
            // brown from the edge and the tip
            float edge = au / Mathf.Max(0.05f, w);
            float brown = Mathf.Clamp01((Mathf.Max(edge - 0.78f, v - 0.86f) + (Noise(u * 3f + 4f, v * 5f) - 0.62f) * 0.9f + wear * 0.2f - 0.1f) * 6f);
            c = Color.Lerp(c, Color.Lerp(C(150, 112, 46), C(84, 56, 28), fine), brown * Mathf.Clamp01(wear * 2f));
            if (holes && inside && au > 0.1f)
            {
                float h = Noise(u * 6.5f + wear * 40f, v * 11f);
                if (h > 0.73f) inside = false; else if (h > 0.69f) c = C(104, 76, 34);
            }
            return A(c, inside ? 1f : 0f);
        }

        /// <summary>A spray of small leaves round a twig, for crowns.</summary>
        private static Color32 Clump(float u, float v, Color dark, Color light, int seed)
        {
            float x = u, y = v * 2f - 1f;
            Color c = dark; float a = 0f;
            const float step = 0.21f;
            int cx = Mathf.FloorToInt(x / step), cy = Mathf.FloorToInt(y / step);
            float best = -1f;
            for (int j = cy - 1; j <= cy + 1; j++)
                for (int i = cx - 1; i <= cx + 1; i++)
                {
                    float h0 = Hash(i + seed, j), h1 = Hash(j, i + seed * 3);
                    float px = (i + h0) * step, py = (j + h1) * step;
                    float rim = Mathf.Sqrt(px * px + py * py);
                    if (rim > 0.83f + Hash(i, j * 7 + seed) * 0.1f || Hash(i * 5, j + seed) < 0.12f) continue;
                    float ang = Mathf.Atan2(py, px) + (h0 - 0.5f) * 2.4f;
                    float dx = x - px, dy = y - py;
                    float al = (dx * Mathf.Cos(ang) + dy * Mathf.Sin(ang)) / 0.17f, ac = (-dx * Mathf.Sin(ang) + dy * Mathf.Cos(ang)) / 0.085f;
                    if (al * al + Mathf.Abs(ac) * ac * ac * Mathf.Sign(ac) > 1f || al * al + ac * ac > 1f) continue;
                    float order = Hash(i * 3 + seed, j * 11);
                    if (order <= best) continue;
                    best = order; a = 1f;
                    c = Color.Lerp(dark, light, order);
                    if (Mathf.Abs(ac) < 0.14f) c *= 1.3f; else if (ac < 0f) c *= 0.82f;
                }
            if (a == 0f && Mathf.Abs(x - 0.12f * Mathf.Sin(y * 3f)) < 0.02f && y < 0.4f) { a = 1f; c = C(58, 48, 30); }
            return A(c, a);
        }
    }
}
