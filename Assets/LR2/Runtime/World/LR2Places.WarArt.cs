using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// The pictures of the war marks (B420), drawn once a session on other threads: one sheet of 8 x 8 marks in colour with
        /// its own alpha, and a height for each that becomes the normal sheet (holes, lips of broken plaster, brick courses).
        /// </summary>
        private static partial class WarArt
        {
            public const int Across = 8, Cell = 512, Size = Across * Cell;

            // the cells of the sheet: first one of a kind, the variants follow it
            public const int Crater = 0, Star = 4, Soot = 8, Strafe = 12, Holes = 14, Plaster = 16, Tyre = 20, Mud = 22, Oil = 24, Drag = 26, Drops = 27,
                Ash = 28, Crack = 30, Spall = 7, Poster = 32, Warn = 36, Stencil = 44, Repair = 48, Dust = 50, BrickDust = 51, Black = 52, Rust = 53,
                GreenPaint = 54, BluePaint = 55, Lime = 56, Salt = 57, Sand = 58, Runs = 59, Damp = 60, Boots = 61, Water = 62, Glass = 63;

            private static Task<(Color32[] col, Color32[] nor)> s_task;
            private static (Color32[] col, Color32[] nor) s_drawn;
            private static Texture2D s_small, s_smallBumps;
            private static int s_next, s_frame = -1;
            public static RenderTexture Colour, Normal;
            private static bool s_done;

            private const int Mips = 10, PerFrame = 4;      // the smallest picture of a cell is one dot

            private static bool s_plainMarks;     // the newer burst marks and floor breaks (off with -lr2NoPlain)

            /// <summary>The city draws three kinds its own way (no rays in its craters and bursts, no pale rim round fallen render); every other map keeps its sheet.</summary>
            public static bool City;
            private static bool s_city;     // what the sheet at hand, or the one being drawn, was drawn for

            public static void Begin()
            {
                if (s_task == null && s_city != City) { s_done = false; s_drawn = default; }
                s_plainMarks = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoPlain");
                if (s_task == null && s_drawn.col == null && !Whole()) { s_city = City; s_task = Task.Run(Draw); }
            }

            private static bool Whole() => s_done && Colour != null && Colour.IsCreated() && Normal != null && Normal.IsCreated();

            /// <summary>True when the sheets are there. Handed to the graphics card a few cells a frame: all at once took
            /// a tenth of a second.</summary>
            public static bool Ready()
            {
                if (Whole() && s_city == City) return true;
                Begin();
                if (s_drawn.col == null)
                {
                    if (!s_task.IsCompleted) return false;
                    if (s_city != City) { s_task = null; return false; }
                    s_drawn = s_task.Result;
                    s_task = null;
                    s_next = 0;
                    s_done = false;
                    Colour = Sheet(Colour, Size, "LR2 war marks", UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, 8);
                    Normal = Sheet(Normal, Size / 2, "LR2 war normals", UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, 4);
                    s_small = new Texture2D(Cell, Cell, TextureFormat.RGBA32, Mips, false) { hideFlags = HideFlags.DontSave };
                    s_smallBumps = new Texture2D(Cell / 2, Cell / 2, TextureFormat.RGBA32, Mips - 1, true) { hideFlags = HideFlags.DontSave };
                }
                if (s_frame == Time.frameCount) return false;
                s_frame = Time.frameCount;
                for (int k = 0; k < PerFrame && s_next < Across * Across; k++, s_next++)
                {
                    int cx = s_next % Across, cy = s_next / Across;
                    Hand(s_drawn.col, Size, s_small, Colour, cx, cy);
                    Hand(s_drawn.nor, Size / 2, s_smallBumps, Normal, cx, cy);
                }
                if (s_next < Across * Across) return false;
                s_done = true;
                s_drawn = default;
                Object.Destroy(s_small);
                Object.Destroy(s_smallBumps);
                string dir = LR2.Core.LR2RunFlags.Text("-lr2WarSheet", "");
                if (dir.Length > 0) Save(dir);
                return true;
            }

            /// <summary>For the check (-lr2WarSheet folder): the colour sheet as the graphics card holds it, laid on grey.</summary>
            private static void Save(string dir)
            {
                var was = RenderTexture.active;
                RenderTexture.active = Colour;
                var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                t.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                RenderTexture.active = was;
                var px = t.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i];
                    float k = c.a / 255f;
                    px[i] = new Color32((byte)(c.r * k + 128f * (1f - k)), (byte)(c.g * k + 128f * (1f - k)), (byte)(c.b * k + 128f * (1f - k)), 255);
                }
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "war_sheet.raw"), System.Runtime.InteropServices.MemoryMarshal.AsBytes<Color32>(px).ToArray());
                Object.Destroy(t);
            }

            private static RenderTexture Sheet(RenderTexture was, int size, string name, UnityEngine.Experimental.Rendering.GraphicsFormat format, int aniso)
            {
                if (was != null) Object.Destroy(was);
                var t = new RenderTexture(new RenderTextureDescriptor(size, size, format, 0, Mips - (size < Size ? 1 : 0)) { useMipMap = true, autoGenerateMips = false })
                { name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = aniso };
                t.Create();
                return t;
            }

            private static void Hand(Color32[] from, int size, Texture2D small, RenderTexture to, int cx, int cy)
            {
                int side = small.width;
                var px = small.GetPixelData<Color32>(0);
                for (int y = 0; y < side; y++) Unity.Collections.NativeArray<Color32>.Copy(from, (cy * side + y) * size + cx * side, px, y * side, side);
                small.Apply(true, false);
                for (int m = 0; m < small.mipmapCount; m++)
                    Graphics.CopyTexture(small, 0, m, 0, 0, side >> m, side >> m, to, 0, m, cx * side >> m, cy * side >> m);
            }

            // ------------------------------------------------------------------ noise of its own (no engine calls off the main thread)

            private static float Hash(int x, int y, int s)
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
                h = (h ^ (h >> 13)) * 1103515245u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }

            private static float Noise(float x, float y, int s)
            {
                int ix = (int)System.Math.Floor(x), iy = (int)System.Math.Floor(y);
                float fx = x - ix, fy = y - iy;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                float a = Hash(ix, iy, s), b = Hash(ix + 1, iy, s), c = Hash(ix, iy + 1, s), d = Hash(ix + 1, iy + 1, s);
                return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
            }

            private static float Fbm(float x, float y, int s) => Noise(x, y, s) * 0.55f + Noise(x * 2.3f, y * 2.3f, s + 1) * 0.28f + Noise(x * 5.3f, y * 5.3f, s + 2) * 0.17f;

            private static float Step(float a, float b, float x)
            {
                float t = (x - a) / (b - a);
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                return t * t * (3f - 2f * t);
            }

            private static float Sat(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

            private static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

            // ------------------------------------------------------------------ one cell being painted

            private sealed class Canvas
            {
                public readonly Color[] c = new Color[Cell * Cell];   // alpha is the cover
                public readonly float[] h = new float[Cell * Cell];
                public System.Random rnd;
                public int seed;

                /// <summary>One canvas a thread, wiped for each cell: a new one each time stalled the game to clear them away.</summary>
                public Canvas Start(int of)
                {
                    seed = of;
                    rnd = new System.Random(of * 7919 + 13);
                    System.Array.Clear(c, 0, c.Length);
                    System.Array.Clear(h, 0, h.Length);
                    return this;
                }
                public float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();

                public void Over(int i, Color col, float a)
                {
                    if (a <= 0f) return;
                    if (a > 1f) a = 1f;
                    var was = c[i];
                    float na = a + was.a * (1f - a);
                    float k = a / na;
                    c[i] = new Color(was.r + (col.r - was.r) * k, was.g + (col.g - was.g) * k, was.b + (col.b - was.b) * k, na);
                }

                /// <summary>Every dot of the cell: u, v from 0 to 1.</summary>
                public delegate void Dot(int i, float u, float v);
                public void Each(Dot d)
                {
                    for (int y = 0; y < Cell; y++)
                        for (int x = 0; x < Cell; x++) d(y * Cell + x, (x + 0.5f) / Cell, (y + 0.5f) / Cell);
                }

                private void Around(float u, float v, float r, System.Action<int, float> f)
                {
                    int x0 = Mathf.Max(0, (int)((u - r) * Cell)), x1 = Mathf.Min(Cell - 1, (int)((u + r) * Cell) + 1);
                    int y0 = Mathf.Max(0, (int)((v - r) * Cell)), y1 = Mathf.Min(Cell - 1, (int)((v + r) * Cell) + 1);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float dx = (x + 0.5f) / Cell - u, dy = (y + 0.5f) / Cell - v;
                            float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                            if (d < 1.4f) f(y * Cell + x, d);
                        }
                }

                /// <summary>A round blot with a ragged rim.</summary>
                public void Blot(float u, float v, float r, Color col, float a, float soft = 0.25f, float rag = 0.3f, float height = 0f)
                {
                    int s = rnd.Next(100000);
                    Around(u, v, r, (i, d) =>
                    {
                        int x = i % Cell, y = i / Cell;
                        float dd = d + (Noise(x * 0.06f, y * 0.06f, s) - 0.5f) * rag * 2f + (Noise(x * 0.2f, y * 0.2f, s + 1) - 0.5f) * rag;
                        float k = 1f - Step(1f - soft, 1f, dd);
                        if (k <= 0f) return;
                        Over(i, col, a * k);
                        if (height != 0f) h[i] += height * k;
                    });
                }

                /// <summary>A stroke from point to point, its width and strength wandering.</summary>
                public void Line(Vector2 p, Vector2 q, float width, Color col, float a, float wobble = 0f, float height = 0f)
                {
                    float len = (q - p).magnitude;
                    int n = Mathf.Max(1, (int)(len * Cell / Mathf.Max(1f, width * Cell * 0.35f)));
                    Vector2 side = new Vector2(-(q - p).y, (q - p).x).normalized;
                    float phase = R(0f, 100f);
                    for (int k = 0; k <= n; k++)
                    {
                        float t = k / (float)n;
                        var at = Vector2.Lerp(p, q, t) + side * ((Noise(phase + t * len * 14f, 0.5f, seed) - 0.5f) * wobble);
                        float w = width * (0.75f + 0.5f * Noise(phase + t * len * 30f, 2.5f, seed + 3));
                        Around(at.x, at.y, w * 0.5f, (i, d) =>
                        {
                            float cover = 1f - Step(0.7f, 1.05f, d);
                            if (cover <= 0f) return;
                            // one stroke does not add to itself
                            if (c[i].a < a * cover) Over(i, col, (a * cover - c[i].a) / Mathf.Max(0.02f, 1f - c[i].a));
                            else if (cover > 0.8f) Over(i, col, a * 0.5f);
                            if (height != 0f) h[i] = height < 0f ? Mathf.Min(h[i], height * cover) : Mathf.Max(h[i], height * cover);
                        });
                    }
                }

                /// <summary>Fades everything out towards the sides of the cell.</summary>
                public void Frame(float inset)
                {
                    Each((i, u, v) =>
                    {
                        float e = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                        if (e < inset) { c[i].a *= Step(0.006f, inset, e); h[i] *= Step(0.006f, inset, e); }
                    });
                }
            }

            // ------------------------------------------------------------------ stroke letters on a 4 x 6 grid

            private static readonly Dictionary<char, string> s_glyph = new Dictionary<char, string>
            {
                ['A'] = "00 04 26 44 40;02 42", ['B'] = "00 06 36 45 44 33 03;33 42 41 30 00", ['C'] = "45 36 16 05 01 10 30 41",
                ['D'] = "00 06 26 44 42 20 00", ['E'] = "46 06 00 40;03 33", ['F'] = "46 06 00;03 33", ['G'] = "45 36 16 05 01 10 30 41 43 23",
                ['H'] = "00 06;40 46;03 43", ['I'] = "16 36;26 20;10 30", ['J'] = "46 41 30 10 01", ['K'] = "00 06;46 03 40", ['L'] = "06 00 40",
                ['M'] = "00 06 23 46 40", ['N'] = "00 06 40 46", ['O'] = "10 01 05 16 36 45 41 30 10", ['P'] = "00 06 36 45 44 33 03",
                ['Q'] = "10 01 05 16 36 45 41 30 10;22 40", ['R'] = "00 06 36 45 44 33 03;23 40", ['S'] = "45 36 16 05 04 13 33 42 41 30 10 01",
                ['T'] = "06 46;26 20", ['U'] = "06 01 10 30 41 46", ['V'] = "06 20 46", ['W'] = "06 10 23 30 46", ['X'] = "00 46;06 40",
                ['Y'] = "06 23 46;23 20", ['Z'] = "06 46 00 40",
                ['0'] = "10 01 05 16 36 45 41 30 10;01 45", ['1'] = "15 26 20;10 30", ['2'] = "05 16 36 45 44 00 40", ['3'] = "06 46 23 33 42 41 30 10 01",
                ['4'] = "30 36 02 42", ['5'] = "46 06 03 33 42 41 30 10 01", ['6'] = "36 14 01 10 30 41 42 33 03", ['7'] = "06 46 10",
                ['8'] = "13 04 05 16 36 45 44 33 13 02 01 10 30 41 42 33", ['9'] = "43 13 04 05 16 36 45 42 20", ['-'] = "13 33", ['>'] = "03 43;25 43 21",
                ['<'] = "43 03;25 03 21", ['!'] = "26 22;20 21", ['.'] = "20 21",
            };

            /// <summary>Writes a word centred at (u, v), <paramref name="tall"/> high, in cell units.</summary>
            private static void Write(Canvas k, string text, float u, float v, float tall, Color col, float a, float stroke, float wobble, bool stencil = false, float maxWide = 0.88f)
            {
                float unit = tall / 6f, adv = 5.6f * unit;
                float wide = adv * text.Length - 1.6f * unit;
                if (wide > maxWide) { float f = maxWide / wide; unit *= f; adv *= f; wide = maxWide; tall *= f; stroke *= Mathf.Sqrt(f); }
                float x = u - wide * 0.5f, y = v - tall * 0.5f;
                foreach (char ch in text)
                {
                    if (s_glyph.TryGetValue(ch, out var g))
                    {
                        float jy = k.R(-1f, 1f) * wobble * 0.7f;
                        foreach (var s in g.Split(';'))
                        {
                            var pts = s.Split(' ');
                            for (int i = 0; i + 1 < pts.Length; i++)
                            {
                                Vector2 p = new Vector2(x + (pts[i][0] - '0') * unit, y + jy + (pts[i][1] - '0') * unit);
                                Vector2 q = new Vector2(x + (pts[i + 1][0] - '0') * unit, y + jy + (pts[i + 1][1] - '0') * unit);
                                // a stencil has gaps at its joints
                                if (stencil) { var d = (q - p); p += d * 0.1f; q -= d * 0.1f; }
                                k.Line(p, q, stroke, col, a, wobble);
                            }
                        }
                    }
                    x += adv;
                }
            }

            // ------------------------------------------------------------------ the marks

            private static readonly Color Black0 = Rgb(12, 10, 9), Sooty = Rgb(30, 26, 23), Char = Rgb(46, 39, 33), PaleDust = Rgb(176, 166, 148),
                Cement = Rgb(150, 146, 138), BrickRed = Rgb(146, 66, 45), BrickDeep = Rgb(100, 45, 33), Mortar = Rgb(158, 146, 128), RustC = Rgb(108, 82, 62),
                RustDeep = Rgb(68, 52, 40), WhiteC = Rgb(222, 218, 204), SandC = Rgb(142, 122, 94), MudC = Rgb(72, 52, 34), MudWet = Rgb(46, 34, 24),
                BloodC = Rgb(58, 9, 7), GreenC = Rgb(58, 112, 82), BlueC = Rgb(46, 92, 140);

            private static void Paint(Canvas k, int cell)
            {
                int s = k.seed;
                if (cell < Star) CraterMark(k);
                else if (cell == Spall) SpallMark(k);
                else if (cell < Soot) StarMark(k);
                else if (cell < Strafe) SootFan(k);
                else if (cell < Holes) Bullets(k, true);
                else if (cell < Plaster) Bullets(k, false);
                else if (cell < Tyre) { if (s_city) RenderGone(k); else PlasterFallen(k); }
                else if (cell < Mud) TyreTrack(k);
                else if (cell < Oil)
                {
                    // mud carried and dried: clots, splashes, a smeared heart
                    k.Each((i, u, v) =>
                    {
                        float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
                        float n = Fbm(u * 6f, v * 6f, s), f = Fbm(u * 30f, v * 30f, s + 7);
                        float cover = Step(0.1f, -0.15f, r - 0.8f + (0.5f - n) * 1.5f);
                        k.Over(i, Color.Lerp(MudWet, MudC, Sat(f * 2f - 0.5f)), cover * (0.72f + 0.28f * f));
                        k.h[i] = cover * (f * 0.6f);
                    });
                    for (int n = 0; n < 260; n++)
                    {
                        float a = k.R(0f, 6.283f), r = Mathf.Sqrt(k.R(0f, 1f)) * 0.46f;
                        k.Blot(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r, k.R(0.003f, 0.02f), MudWet, k.R(0.5f, 0.95f), 0.4f, 0.5f, 0.5f);
                    }
                }
                else if (cell < Drag)
                {
                    // oil and fuel: a black pool with a brown thin rim and drops round it
                    for (int n = 0; n < 6; n++)
                    {
                        float a = k.R(0f, 6.283f), r = k.R(0f, 0.16f);
                        float u = 0.5f + Mathf.Cos(a) * r, v = 0.5f + Mathf.Sin(a) * r, size = k.R(0.09f, 0.24f);
                        k.Blot(u, v, size * 1.25f, Rgb(46, 34, 22), 0.55f, 0.5f, 0.35f);
                        k.Blot(u, v, size, Black0, 0.88f, 0.15f, 0.25f);
                    }
                    for (int n = 0; n < 90; n++)
                    {
                        float a = k.R(0f, 6.283f), r = k.R(0.15f, 0.47f);
                        k.Blot(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r, k.R(0.003f, 0.016f), Black0, k.R(0.5f, 0.9f), 0.3f, 0.2f);
                    }
                }
                else if (cell == Drag)
                {
                    // something hauled across the floor: broken parallel smears that thin out, dark and dried
                    for (int n = 0; n < 26; n++)
                    {
                        float x = 0.5f + k.R(-0.11f, 0.11f), y0 = k.R(0.04f, 0.6f), y1 = y0 + k.R(0.1f, 0.5f);
                        float bend = Mathf.Sin(y0 * 4f) * 0.04f;
                        k.Line(new Vector2(x + bend, y0), new Vector2(x + Mathf.Sin(y1 * 4f) * 0.04f, Mathf.Min(0.96f, y1)), k.R(0.008f, 0.04f), BloodC, k.R(0.3f, 0.8f), 0.03f);
                    }
                    k.Blot(0.5f, 0.12f, 0.13f, BloodC, 0.9f, 0.2f, 0.4f);
                    k.Each((i, u, v) => k.c[i].a *= Sat(0.35f + Fbm(u * 18f, v * 5f, s) * 1.3f) * (1f - v * 0.45f));
                }
                else if (cell == Drops)
                {
                    for (int n = 0; n < 70; n++)
                    {
                        float t = k.R(0f, 1f);
                        k.Blot(0.5f + Mathf.Sin(t * 4f) * 0.2f + k.R(-0.08f, 0.08f), 0.08f + t * 0.84f, k.R(0.004f, 0.022f), BloodC, k.R(0.6f, 0.9f), 0.2f, 0.35f);
                    }
                }
                else if (cell < Crack)
                {
                    // burnt ground: black heart, grey and white ash in drifts, charred flecks
                    k.Each((i, u, v) =>
                    {
                        float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
                        float n = Fbm(u * 5f, v * 5f, s), m = Fbm(u * 14f, v * 14f, s + 3), f = Noise(u * 90f, v * 90f, s + 5);
                        float cover = Step(0.15f, -0.25f, r - 0.75f + (0.5f - n) * 1.1f);
                        Color col = Color.Lerp(Black0, Char, Sat(m * 2f - 0.6f));
                        col = Color.Lerp(col, Rgb(150, 146, 138), Step(0.55f, 0.72f, Fbm(u * 9f, v * 9f, s + 9)) * (0.5f + f * 0.5f));
                        col = Color.Lerp(col, Rgb(170, 166, 156), Step(0.84f, 0.96f, f) * Step(0.55f, 0.7f, m) * 0.6f);
                        k.Over(i, col, cover * (0.78f + 0.22f * f));
                        k.h[i] = cover * (m * 0.5f + f * 0.2f);
                    });
                }
                else if (cell < Poster && s_plainMarks)
                    Break(k);
                else if (cell < Poster)
                {
                    var from = new Vector2(0.5f, 0.5f);
                    for (int leg = 0; leg < 7; leg++)
                    {
                        float a = leg * 0.9f + k.R(-0.4f, 0.4f);
                        var at = from;
                        float w = 0.014f;
                        for (int j = 0; j < 9 && at.x > 0.08f && at.x < 0.92f && at.y > 0.08f && at.y < 0.92f; j++)
                        {
                            a += k.R(-0.6f, 0.6f);
                            var to = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * k.R(0.02f, 0.07f);
                            k.Line(at, to, w, Black0, 0.85f, 0.01f, -1f);
                            if (k.rnd.Next(5) == 0) k.Line(to, to + new Vector2(k.R(-0.08f, 0.08f), k.R(-0.08f, 0.08f)), w * 0.5f, Black0, 0.7f, 0.02f, -0.5f);
                            at = to;
                            w *= 0.85f;
                        }
                    }
                }
                else if (cell < Warn) Posters(k, cell - Poster);
                else if (cell < Stencil) Warnings(k, cell - Warn);
                else if (cell < Repair)
                {
                    string[] words = { "07", "B-14", "BLOCK 3", "300" };
                    Color col = cell == Stencil || cell == Stencil + 2 ? WhiteC : cell == Stencil + 1 ? Rgb(206, 168, 46) : Black0;
                    Write(k, words[cell - Stencil], 0.5f, 0.5f, 0.42f, col, 0.95f, 0.06f, 0.002f, true);
                    k.Each((i, u, v) => k.c[i].a *= Sat(Fbm(u * 26f, v * 26f, s) * 3.2f - 0.85f));
                }
                else if (cell < Dust)
                {
                    // a repair of fresh mortar thrown into a break: the break's own outline, trowel strokes, thin at the rim
                    bool second = cell != Repair;
                    k.Each((i, u, v) =>
                    {
                        float e = -Ragged(u, v, 0.37f, 0.3f, s);
                        if (!Mends) e = Mathf.Min(Mathf.Min(u - 0.12f, 0.88f - u), Mathf.Min(v - 0.2f, 0.8f - v)) + (Fbm(u * 9f, v * 9f, s) - 0.5f) * 0.09f;
                        float cover = Step(-0.006f, Mends ? 0.02f : 0.012f, e);
                        float n = Fbm(u * 8f + v * 6f, v * 40f, s + 2), f = Noise(u * 120f, v * 120f, s + 4);
                        Color col = Color.Lerp(second ? Rgb(128, 122, 112) : Rgb(172, 166, 154), second ? Rgb(160, 154, 142) : Rgb(196, 188, 172), n);
                        // smeared out past the break, and what fell off the trowel
                        float smear = Mends ? Step(-0.07f, 0f, e) * Sat(Fbm(u * 24f, v * 24f, s + 6) * 3f - 1.3f) : 0f;
                        k.Over(i, col * (0.93f + f * 0.14f), Mathf.Max(cover * (Mends ? 0.72f + 0.24f * Step(0f, 0.05f, e) : 0.96f), smear * 0.55f));
                        k.h[i] = cover * ((Mends ? 0.3f + 0.4f * Step(0f, 0.06f, e) : 0.7f) + n * 0.5f);
                    });
                }
                else if (cell == Dust) Grain(k, PaleDust, Rgb(118, 112, 102), 0.62f);
                else if (cell == BrickDust)
                {
                    Grain(k, Rgb(104, 88, 76), Rgb(78, 70, 62), 0.5f);
                    // crumbs of brick in it
                    for (int n = 0; n < 260; n++)
                    {
                        float a = k.R(0f, 6.283f), r = Mathf.Pow(k.R(0f, 1f), 0.7f) * 0.4f;
                        float x = 0.5f + Mathf.Cos(a) * r, y = 0.5f + Mathf.Sin(a) * r, size = k.R(0.001f, 0.004f);
                        var at = new Vector2(x, y);
                        var way = new Vector2(k.R(-1f, 1f), k.R(-1f, 1f)).normalized * size * k.R(1f, 2.6f);
                        k.Line(at, at + way, size * 1.6f, Color.Lerp(Rgb(58, 44, 38), Rgb(116, 86, 70), k.R(0f, 1f)), 0.9f, 0f, 1.2f);
                    }
                }
                else if (cell == Black) Grain(k, Sooty, Black0, 0.85f);
                else if (cell == Rust) Grain(k, Rgb(92, 74, 60), RustDeep, 0.55f);
                else if (cell == GreenPaint) Flakes(k, GreenC);
                else if (cell == BluePaint) Flakes(k, BlueC);
                else if (cell == Lime)
                {
                    Grain(k, Rgb(196, 190, 176), Rgb(160, 154, 142), 0.5f);
                    // trodden about: thin streaks of it
                    for (int n = 0; n < 160; n++)
                    {
                        float a = k.R(0f, 6.283f), r = Mathf.Sqrt(k.R(0f, 1f)) * 0.4f, t = k.R(-0.4f, 0.4f) + 0.6f;
                        var c = new Vector2(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r);
                        k.Line(c, c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * k.R(0.006f, 0.04f), k.R(0.002f, 0.007f), WhiteC, k.R(0.25f, 0.6f), 0.01f);
                    }
                }
                else if (cell == Salt)
                {
                    // dried sea water: a white crust with tide rings
                    k.Each((i, u, v) =>
                    {
                        float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f + (Fbm(u * 5f, v * 5f, s) - 0.5f) * 0.9f;
                        float ring = 0f;
                        for (int n = 0; n < 3; n++) ring = Mathf.Max(ring, 1f - Step(0.008f, 0.045f, Mathf.Abs(r - 0.34f - n * 0.2f)));
                        float crust = Step(0.5f, 0.72f, Fbm(u * 24f, v * 24f, s + 3));
                        float inside = 1f - Step(0.7f, 0.82f, r);
                        float grain = Step(0.45f, 0.75f, Noise(u * 150f, v * 150f, s + 7));
                        k.Over(i, Rgb(188, 184, 172), inside * crust * grain * 0.75f + ring * 0.6f * grain * Step(0.45f, 0.7f, Noise(u * 17f, v * 17f, s + 6)));
                        k.h[i] = inside * crust * 0.4f;
                    });
                }
                else if (cell == Sand)
                {
                    k.Each((i, u, v) =>
                    {
                        float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2.6f;
                        float r = Mathf.Sqrt(x * x + y * y) + (Fbm(u * 4f, v * 7f, s) - 0.5f) * 1.2f;
                        float cover = 1f - Step(0.25f, 0.95f, r);
                        float ripple = Mathf.Sin(v * 70f + Fbm(u * 5f, v * 5f, s + 2) * 14f) * 0.5f + 0.5f;
                        float f = Noise(u * 200f, v * 200f, s + 4);
                        k.Over(i, SandC * (0.9f + 0.07f * ripple + 0.3f * (f - 0.5f)), cover * (0.5f + 0.35f * Fbm(u * 19f, v * 19f, s + 6)));
                        k.h[i] = cover * (ripple * 0.12f + f * 0.2f);
                    });
                }
                else if (cell == Runs)
                {
                    // rust and dirt washed down from the top
                    for (int n = 0; n < 34; n++)
                    {
                        float x = 0.5f + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.2f, len = k.R(0.15f, 0.85f);
                        Color col = Color.Lerp(RustDeep, RustC, k.R(0f, 1f));
                        k.Line(new Vector2(x, 0.95f), new Vector2(x + k.R(-0.02f, 0.02f), 0.95f - len), k.R(0.006f, 0.035f), col, k.R(0.4f, 0.8f), 0.012f);
                    }
                    k.Blot(0.5f, 0.93f, 0.16f, RustDeep, 0.85f, 0.5f, 0.5f);
                    k.Each((i, u, v) => k.c[i].a *= Sat(v * 1.25f - 0.02f) * Sat(0.4f + Fbm(u * 40f, v * 6f, s) * 1.2f));
                }
                else if (cell == Damp)
                {
                    // rising damp: dark at the foot with a tide line, green where it stays wet
                    k.Each((i, u, v) =>
                    {
                        float top = 0.3f + Fbm(u * 6f, 0.5f, s) * 0.55f;
                        float cover = Step(0.04f, -0.06f, v - top);
                        float line = 1f - Step(0.005f, 0.03f, Mathf.Abs(v - top));
                        Color col = Color.Lerp(Rgb(28, 30, 22), Rgb(52, 66, 34), Step(0.5f, 0.7f, Fbm(u * 11f, v * 11f, s + 3)) * Sat(1f - v * 1.6f));
                        k.Over(i, col, cover * (0.45f + 0.4f * Sat(1f - v * 1.8f)));
                        k.Over(i, Rgb(188, 180, 160), line * 0.45f * Noise(u * 50f, v * 50f, s + 5));
                        float side = Mathf.Min(u, 1f - u);
                        k.c[i].a *= Step(0f, 0.18f, side + (Fbm(u * 8f, v * 8f, s + 8) - 0.5f) * 0.2f);
                    });
                }
                else if (cell == Boots) BootPrints(k);
                else if (cell == Water)
                {
                    k.Each((i, u, v) =>
                    {
                        float x = (u - 0.5f) * 2.2f, y = (v - 0.5f) * 2.6f;
                        float r = Mathf.Sqrt(x * x + y * y) + (Fbm(u * 4f, v * 4f, s) - 0.5f) * 1.7f + (Noise(u * 19f, v * 19f, s + 4) - 0.5f) * 0.4f + (Noise(u * 61f, v * 61f, s + 8) - 0.5f) * 0.14f;
                        // the water itself, then wet ground soaking out from it unevenly
                        k.Over(i, Rgb(24, 22, 19), (1f - Step(0.55f, 0.69f, r)) * 0.82f);
                        k.Over(i, MudWet, (1f - Step(0.6f, 1.1f, r + (Fbm(u * 13f, v * 13f, s + 9) - 0.5f) * 0.8f)) * 0.38f);
                    });
                    for (int n = 0; n < 12; n++)
                    {
                        float a = k.R(0f, 6.283f), r = k.R(0.3f, 0.45f);
                        k.Blot(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r * 0.85f, k.R(0.004f, 0.011f), Rgb(24, 22, 19), k.R(0.3f, 0.6f), 0f, 0.3f);
                    }
                }
                else
                {
                    // broken glass: a scatter of small pale facets, thick in places
                    for (int n = 0; n < 380; n++)
                    {
                        float a = k.R(0f, 6.283f), r = Mathf.Pow(k.R(0f, 1f), 0.8f) * 0.46f;
                        var c = new Vector2(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r);
                        var d = new Vector2(k.R(-1f, 1f), k.R(-1f, 1f)) * k.R(0.004f, 0.02f);
                        k.Line(c, c + d, k.R(0.002f, 0.007f), k.rnd.Next(5) == 0 ? Rgb(200, 216, 212) : Rgb(88, 112, 106), k.R(0.6f, 1f), 0f, k.R(-1f, 1f));
                    }
                }
                k.Frame(0.035f);
            }

            private static void Sheet(Canvas k, Vector2 c, Vector2 x, Vector2 y, float w, float d, Color col)
            {
                int s = k.rnd.Next(10000);
                float r = Mathf.Sqrt(w * w + d * d);
                int x0 = Mathf.Max(0, (int)((c.x - r) * Cell)), x1 = Mathf.Min(Cell - 1, (int)((c.x + r) * Cell));
                int y0 = Mathf.Max(0, (int)((c.y - r) * Cell)), y1 = Mathf.Min(Cell - 1, (int)((c.y + r) * Cell));
                for (int py = y0; py <= y1; py++)
                    for (int px = x0; px <= x1; px++)
                    {
                        var p = new Vector2((px + 0.5f) / Cell, (py + 0.5f) / Cell) - c;
                        float a = Vector2.Dot(p, x), b = Vector2.Dot(p, y);
                        float e = Mathf.Min(w - Mathf.Abs(a), d - Mathf.Abs(b)) + (Noise(px * 0.08f, py * 0.08f, s) - 0.5f) * w * 0.5f;
                        if (e <= 0f) continue;
                        int i = py * Cell + px;
                        // lines of print, and the crease across
                        float ink = (b / d * 9f % 1f + 1f) % 1f < 0.35f && Mathf.Abs(a) < w * 0.78f && Noise(a * 260f, b * 40f, s + 1) > 0.42f ? 0.55f : 0f;
                        Color cc = Color.Lerp(col, Sooty, ink) * (0.74f + 0.3f * Noise(px * 0.02f, py * 0.02f, s + 2));
                        cc = Color.Lerp(cc, MudC, Step(0.45f, 0.75f, Fbm(px * 0.015f, py * 0.015f, s + 4)) * 0.75f);      // boots
                        cc.a = 1f;
                        k.Over(i, cc, Sat(e * Cell * 0.7f));
                        k.h[i] = 0.3f + (a / w) * 0.3f;
                    }
            }

            private static void Patch(Canvas k, Color a, Color b, float cover)
            {
                int s = k.seed;
                k.Each((i, u, v) =>
                {
                    float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
                    float n = Fbm(u * 4f, v * 4f, s), m = Fbm(u * 12f, v * 12f, s + 3), f = Noise(u * 96f, v * 96f, s + 6);
                    float body = Sat(1f - Step(0.35f, 1f, r + (0.5f - n) * 1.3f));
                    body *= Sat(0.25f + m * 1.6f - 0.15f);
                    // grain: the surface under it shows through in specks
                    k.Over(i, Color.Lerp(a, b, Sat(m * 2.4f - 0.7f)), body * cover * (0.7f + 0.6f * f));
                });
            }

            /// <summary>Dust of one kind or another lying thin: grains with the floor showing between them, cut by cracks, its
            /// outline broken up. No soft cloud of colour.</summary>
            private static void Grain(Canvas k, Color a, Color b, float cover)
            {
                int s = k.seed;
                k.Each((i, u, v) =>
                {
                    float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
                    float n = Fbm(u * 4f, v * 4f, s), m = Fbm(u * 13f, v * 13f, s + 3);
                    float body = 1f - Step(0.3f, 0.95f, r + (0.5f - n) * 1.7f + (0.5f - m) * 0.5f);
                    if (body <= 0f) return;
                    float g = Noise(u * 70f, v * 70f, s + 5), f = Noise(u * 170f, v * 170f, s + 6);
                    float speck = Step(0.42f, 0.72f, g * 0.55f + f * 0.45f + (m - 0.5f) * 0.55f);
                    float crack = Step(0.004f, 0.02f, Mathf.Abs(Fbm(u * 8f, v * 8f, s + 9) - 0.5f));
                    float seam = Step(0.004f, 0.015f, Mathf.Abs(Fbm(u * 3.5f, v * 3.5f, s + 11) - 0.47f));
                    float al = body * cover * (0.16f + 0.84f * speck) * (0.1f + 0.9f * crack * seam);
                    k.Over(i, Color.Lerp(a, b, Sat(m * 2.4f - 0.7f)) * (0.82f + 0.36f * f), al);
                    k.h[i] = body * speck * f * 0.35f;
                });
                // grit in it
                for (int n = 0; n < 150; n++)
                {
                    float at = k.R(0f, 6.283f), r = Mathf.Sqrt(k.R(0f, 1f)) * 0.42f;
                    k.Blot(0.5f + Mathf.Cos(at) * r, 0.5f + Mathf.Sin(at) * r, k.R(0.0015f, 0.006f), k.rnd.Next(2) == 0 ? a : Char, k.R(0.5f, 0.9f), 0.25f, 0.5f, 0.8f);
                }
            }

            /// <summary>Concrete knocked out of the floor: a shallow break with a sharp ragged edge, the stones of it bare in the
            /// bottom, cracks running off.</summary>
            private static void SpallMark(Canvas k)
            {
                int s = k.seed;
                for (int leg = 0; leg < 6; leg++)
                {
                    float a = leg * 1.05f + k.R(-0.4f, 0.4f), w = 0.007f;
                    var at = new Vector2(0.5f, 0.5f) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.17f;
                    for (int j = 0; j < 6; j++)
                    {
                        a += k.R(-0.55f, 0.55f);
                        var to = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * k.R(0.02f, 0.06f);
                        k.Line(at, to, w, Char, 0.85f, 0.008f, -1f);
                        at = to;
                        w *= 0.82f;
                    }
                }
                k.Each((i, u, v) =>
                {
                    float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
                    float n = Fbm(u * 6f, v * 6f, s), m = Fbm(u * 19f, v * 19f, s + 3), f = Noise(u * 110f, v * 110f, s + 4);
                    float d = Mathf.Sqrt(x * x + y * y) + (n - 0.5f) * 0.85f + (m - 0.5f) * 0.3f - 0.42f;
                    float hole = Step(0.008f, -0.008f, d);
                    float stone = Noise(u * 38f, v * 38f, s + 7);
                    Color inside = Color.Lerp(Rgb(96, 90, 80), Rgb(46, 41, 35), Sat(m * 2f - 0.5f));
                    if (stone > 0.66f) inside = Color.Lerp(Rgb(150, 142, 126), Rgb(112, 88, 70), Noise(u * 17f, v * 17f, s + 8));
                    else if (stone < 0.27f) inside = Rgb(42, 37, 32);
                    k.Over(i, inside * (0.8f + 0.4f * f), hole * 0.96f);
                    // shadow under one side of the break, a pale lip on the other
                    float lip = Step(0.1f, 0.012f, d) * (1f - hole);
                    k.Over(i, Rgb(188, 182, 166), lip * (0.45f + 0.5f * Sat(0.4f - y * 1.2f)) * (0.6f + 0.6f * f));
                    float shade = hole * Step(-0.13f, -0.01f, d);
                    k.Over(i, Black0, shade * Sat(y * 1.4f + 0.4f) * 0.75f);
                    if (hole > 0f) k.h[i] = -hole * (2.2f - stone * 1.6f);
                    else if (lip > 0f) k.h[i] = lip * 0.9f;
                });
                for (int n = 0; n < 190; n++)
                {
                    float a = k.R(0f, 6.283f), r = k.R(0.18f, 0.46f);
                    k.Blot(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r, k.R(0.002f, 0.01f), k.rnd.Next(3) == 0 ? Rgb(158, 150, 134) : Char, 0.95f, 0.2f, 0.5f, 1.2f);
                }
            }

            /// <summary>Boot prints in mud and ash: two or three who walked the same way, the picture long along v
            /// (1.1 m across, 2.6 m along).</summary>
            private static void BootPrints(Canvas k)
            {
                int walkers = 2;
                for (int w = 0; w < walkers; w++)
                {
                    float x = 0.2f + 0.6f * (w + k.R(0.2f, 0.8f)) / walkers, drift = k.R(-0.07f, 0.07f), v = k.R(0.06f, 0.16f);
                    for (int step = 0; v < 0.92f; step++, v += k.R(0.13f, 0.17f))
                    {
                        float side = (step & 1) == 0 ? -1f : 1f;
                        if (k.rnd.Next(4) != 0) Print(k, new Vector2(x + drift * v + side * 0.075f, v), side * k.R(0.03f, 0.2f) + drift, k.R(0.35f, 0.75f));
                    }
                }
            }

            private static void Print(Canvas k, Vector2 at, float turn, float press)
            {
                int s = k.rnd.Next(10000);
                float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
                int x0 = Mathf.Max(0, (int)((at.x - 0.11f) * Cell)), x1 = Mathf.Min(Cell - 1, (int)((at.x + 0.11f) * Cell));
                int y0 = Mathf.Max(0, (int)((at.y - 0.09f) * Cell)), y1 = Mathf.Min(Cell - 1, (int)((at.y + 0.09f) * Cell));
                for (int py = y0; py <= y1; py++)
                    for (int px = x0; px <= x1; px++)
                    {
                        // in metres of the floor, the toe towards +y
                        float mx = ((px + 0.5f) / Cell - at.x) * 1.1f, my = ((py + 0.5f) / Cell - at.y) * 2.6f;
                        float x = mx * cs - my * sn, y = mx * sn + my * cs;
                        float rough = (Noise(px * 0.09f, py * 0.09f, s) - 0.5f) * 0.35f;
                        float toe = Mathf.Sqrt(x * x / (0.062f * 0.062f) + (y - 0.05f) * (y - 0.05f) / (0.098f * 0.098f)) + rough;
                        float heel = Mathf.Sqrt(x * x / (0.049f * 0.049f) + (y + 0.1f) * (y + 0.1f) / (0.052f * 0.052f)) + rough;
                        float d = Mathf.Min(toe, heel);
                        if (d > 1.45f) continue;
                        int i = py * Cell + px;
                        float inside = 1f - Step(0.88f, 1.04f, d);
                        float bar = Step(0.16f, 0.3f, ((y + Mathf.Abs(x) * 0.5f) / 0.034f + 40f) % 1f);
                        float worn = Sat(Noise(px * 0.035f, py * 0.035f, s + 2) * 2.8f - 0.8f);
                        float ridge = (1f - inside) * (1f - Step(1.05f, 1.4f, d));
                        k.Over(i, Color.Lerp(Sooty, MudWet, Noise(px * 0.2f, py * 0.2f, s + 3)), press * (inside * (0.55f + 0.45f * bar) * Sat(worn + 0.3f) + ridge * 0.5f * worn));
                        k.h[i] = -inside * bar * 1.6f * worn + ridge * 1.1f * worn;
                    }
            }

            private static void Flakes(Canvas k, Color paint)
            {
                int s = k.seed;
                k.Each((i, u, v) =>
                {
                    float n = Fbm(u * 7f, v * 7f, s), m = Fbm(u * 23f, v * 23f, s + 3), f = Noise(u * 130f, v * 130f, s + 4);
                    float top = 0.7f + (Fbm(u * 5f, 0.3f, s + 8) - 0.5f) * 0.45f;
                    float band = Step(0.012f, -0.012f, v - top + (m - 0.5f) * 0.16f);
                    float sides = Step(0.02f, 0.3f, Mathf.Min(u, 1f - u) + (n - 0.5f) * 0.3f);
                    float kept = Step(0.37f, 0.395f, n * 0.6f + m * 0.4f + (f - 0.5f) * 0.05f);
                    float here = band * sides * kept;
                    Color col = Color.Lerp(paint, Rgb(122, 116, 102), Sat(m * 1.8f - 0.45f)) * (0.78f + 0.28f * Noise(u * 40f, v * 3f, s + 5) + 0.16f * f);
                    col.a = 1f;
                    k.Over(i, col, here * (0.72f + 0.25f * m));
                    k.h[i] = here * 0.3f;
                });
            }

            private static void CraterMark(Canvas k)
            {
                int s = k.seed;
                float e0 = k.R(0.37f, 0.44f);
                k.Each((i, u, v) =>
                {
                    float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
                    float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
                    float n = Fbm(u * 8f, v * 8f, s), m = Fbm(u * 24f, v * 24f, s + 3), f = Noise(u * 120f, v * 120f, s + 6);
                    float cx = x / (r + 1e-4f), cy = y / (r + 1e-4f);      // round the ring, so nothing jumps where the angle does
                    float rr = r * (1f + 0.22f * Mathf.Cos(2f * a + s)) + (Noise(cx * 1.6f + 4f, cy * 1.6f, s + 17) - 0.5f) * 0.2f + (n - 0.5f) * 0.34f + (m - 0.5f) * 0.16f;
                    // thrown earth in tongues beyond the rim
                    float tongue = s_city ? Fbm(u * 6.5f, v * 6.5f, s + 9) * 0.75f + Fbm(u * 15f, v * 15f, s + 11) * 0.25f : Noise(cx * 4f + 9f, cy * 4f, s + 9) * 0.6f + Noise(cx * 11f, cy * 11f + 9f, s + 11) * 0.4f;
                    float eject = Step(0.99f, 0.55f, rr - (tongue - 0.45f) * 0.9f) * Step(e0, e0 + 0.14f, rr) * Step(0.99f, 0.74f, r + (n - 0.5f) * 0.2f);
                    k.Over(i, Color.Lerp(Char, Rgb(116, 96, 74), Sat(m * 2.2f - 0.6f)), eject * (0.35f + 0.6f * m));
                    // the rim of broken stuff, pale on top
                    float rim = 1f - Step(0.03f, 0.13f, Mathf.Abs(rr - e0 - 0.08f));
                    rim *= Sat(Fbm(u * 13f, v * 13f, s + 21) * 3.4f - 1.05f);      // thrown up on one side, gone on another
                    k.Over(i, Color.Lerp(Rgb(92, 82, 68), Rgb(134, 124, 106), Sat(m * 2.2f - 0.6f)) * (0.8f + 0.4f * f), rim * (0.55f + 0.3f * n));
                    // the bowl: black on one side of its bottom, raw earth and stone on its walls
                    float bowl = 1f - Step(e0 - 0.04f, e0 + 0.05f, rr);
                    float deep = 1f - Step(0f, e0, rr);
                    Color inside = Color.Lerp(Rgb(78, 58, 40), Black0, Sat(deep * 1.5f - 0.25f + (n - 0.5f)));
                    inside = Color.Lerp(inside, Rgb(112, 100, 84), Step(0.76f, 0.9f, f) * (1f - deep));
                    k.Over(i, inside, bowl * 0.97f);
                    k.h[i] = -bowl * deep * 7f - bowl * 1.5f + rim * (2.4f + m * 3.2f) + eject * m * 0.7f + (bowl + rim) * (f - 0.5f) * 0.9f;
                    // seen from eye height a steep relief on so few points per metre draws out into streaks: low swells and grit instead
                    if (s_city) k.h[i] = -bowl * deep * 2.6f - bowl * 0.5f + rim * (0.7f + m * 0.6f) + eject * m * 0.25f + (bowl + rim + eject * 0.6f) * (f - 0.5f) * 0.3f;
                });
                for (int n = 0; n < 120; n++)
                {
                    float a = k.R(0f, 6.283f), r = k.R(0.22f, 0.47f);
                    k.Blot(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r, k.R(0.002f, 0.012f), k.rnd.Next(7) == 0 ? Rgb(106, 96, 80) : Char, 0.9f, 0.3f, 0.4f, s_city ? 0.25f : 1.4f);
                }
            }

            /// <summary>A break across the floor: one wandering crack, thin branches off it, hairlines off those, crumbs along it.</summary>
            private static void Break(Canvas k)
            {
                // the edges first, pale and broken, then the dark of the gap over them
                var path = new List<(Vector2 a, Vector2 b, float w)>(160);
                void Walk(Vector2 at, float way, float length, float w, int depth)
                {
                    float gone = 0f, a = way;
                    while (gone < length && at.x > 0.04f && at.x < 0.96f && at.y > 0.04f && at.y < 0.96f)
                    {
                        float step = k.R(0.012f, 0.04f);
                        a = Mathf.Lerp(a, way, 0.45f) + k.R(-0.75f, 0.75f);
                        var to = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * step;
                        float thin = w * (1f - 0.75f * gone / length);
                        path.Add((at, to, thin));
                        if (depth < 2 && k.rnd.Next(depth == 0 ? 6 : 9) == 0)
                            Walk(to, way + (k.rnd.Next(2) == 0 ? 1f : -1f) * k.R(0.6f, 1.4f), length * k.R(0.18f, 0.45f), thin * 0.6f, depth + 1);
                        at = to; gone += step;
                    }
                }
                float main = k.R(-0.35f, 0.35f);
                var start = new Vector2(0.06f, 0.5f - Mathf.Sin(main) * 0.35f + k.R(-0.08f, 0.08f));
                Walk(start, main, k.R(0.75f, 0.95f), 0.011f, 0);
                foreach (var (a, b, w) in path) if (w > 0.005f) k.Line(a + new Vector2(0f, -w * 0.6f), b + new Vector2(0f, -w * 0.6f), w * 1.2f, Cement, 0.4f, 0.004f, 0.3f);
                foreach (var (a, b, w) in path) k.Line(a, b, Mathf.Max(0.0028f, w), Rgb(34, 28, 22), Mathf.Clamp01(0.4f + w * 80f), 0.003f, -0.9f);
                for (int n = 0; n < 90; n++)
                {
                    var (a, b, w) = path[k.rnd.Next(path.Count)];
                    var p = Vector2.Lerp(a, b, k.R(0f, 1f)) + new Vector2(k.R(-0.02f, 0.02f), k.R(-0.02f, 0.02f));
                    k.Blot(p.x, p.y, k.R(0.002f, 0.008f) * (0.4f + w * 80f), k.rnd.Next(3) == 0 ? Rgb(44, 36, 28) : PaleDust, k.R(0.35f, 0.75f), 0.4f, 0.8f, 0.4f);
                }
            }

            /// <summary>Where something burst against it: soot in a ragged blot with tongues mostly to one side, the burst's grit
            /// flung out in short streaks. No even rays.</summary>
            private static void Burst(Canvas k)
            {
                int s = k.seed;
                float lean = k.R(0f, 6.283f);
                k.Each((i, u, v) =>
                {
                    float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
                    float n = Fbm(u * 9f, v * 9f, s + 1), f = Noise(u * 90f, v * 90f, s + 2);
                    x += (n - 0.5f) * 0.35f; y += (Fbm(u * 8f, v * 8f, s + 3) - 0.5f) * 0.35f;
                    float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
                    float side = Mathf.Max(0f, Mathf.Cos(a - lean));
                    float reach = 0.22f + 0.42f * Fbm(Mathf.Cos(a) * 2.2f + 3f, Mathf.Sin(a) * 2.2f + 3f, s + 4) + 0.3f * side * side * Fbm(Mathf.Cos(a) * 5f + 9f, Mathf.Sin(a) * 5f, s + 6);
                    if (s_city) reach = 0.20f + 0.75f * Fbm(x * 1.7f + 3f, y * 1.7f + 3f, s + 4) + 0.2f * side * side;
                    float soot = 1f - Step(reach * 0.25f, reach, r);
                    float dark = Sat(soot * (0.45f + 0.9f * Fbm(u * 17f, v * 17f, s + 7)) + (f - 0.6f) * soot);
                    k.Over(i, Color.Lerp(Black0, Char, Sat(r / Mathf.Max(0.1f, reach))), dark * 0.93f);
                    k.h[i] = -(1f - Step(0.04f, 0.1f, r)) * 1.5f;
                });
                for (int n = 0; n < 240; n++)
                {
                    float a = lean + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 1.9f, r = k.R(0.1f, 0.44f), len = k.R(0.004f, 0.03f) * (1f - r);
                    var way = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var p = new Vector2(0.5f, 0.5f) + way * r;
                    k.Line(p, p + way * len, k.R(0.003f, 0.011f) * (1.2f - r * 2f) + 0.002f, k.rnd.Next(6) == 0 ? Cement : Black0, k.R(0.35f, 0.9f), 0.003f);
                }
                k.Blot(0.5f, 0.5f, 0.035f, Cement, 0.55f, 0.4f, 1f, -1f);
                k.Blot(0.5f + k.R(-0.01f, 0.01f), 0.5f, 0.016f, Black0, 0.9f, 0.3f, 0.9f, -1.5f);
            }

            private static void StarMark(Canvas k)
            {
                if (s_plainMarks) { Burst(k); return; }
                int s = k.seed;
                int cells = 23 + k.rnd.Next(14);
                k.Each((i, u, v) =>
                {
                    float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
                    float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x) + (Fbm(u * 7f, v * 7f, s) - 0.5f) * 0.75f;
                    float n = Fbm(u * 11f, v * 11f, s + 1), f = Noise(u * 110f, v * 110f, s + 2);
                    float core = 1f - Step(0.08f, 0.34f, r + (n - 0.5f) * 0.35f);
                    float ray = 0f;
                    for (int j = 0; j < 2; j++)
                    {
                        float q = (a + 3.14159f) / 6.28318f * (j == 0 ? cells : cells * 2.6f);
                        int c = (int)q;
                        float t = q - c;
                        float on = Hash(c, j, s + 5) > 0.45f ? 1f : 0f;
                        float reach = 0.35f + 0.62f * Hash(c, j + 7, s + 6);
                        float thin = 1f - Mathf.Abs(t - 0.5f) * 2f;
                        ray = Mathf.Max(ray, on * Step(0.1f, 0.5f + r * 0.4f, thin) * Step(reach, reach * 0.35f, r) * (j == 0 ? 1f : 0.7f));
                    }
                    float halo = (1f - Step(0.2f, 0.9f, r + (n - 0.5f) * 0.9f)) * 0.6f;
                    ray *= Sat(Fbm(u * 15f, v * 15f, s + 8) * 3f - 0.85f);      // gaps: soot does not lie in clean strokes
                    float dark = Sat(Mathf.Max(core * 0.97f, ray * (0.6f + 0.6f * f)));
                    k.Over(i, Char, halo * (0.6f + 0.6f * n));
                    k.Over(i, Color.Lerp(Black0, Sooty, r * 1.5f), dark);
                    k.Over(i, Cement, (1f - Step(0.02f, 0.05f, r + (n - 0.5f) * 0.12f)) * 0.35f);
                    k.h[i] = -(1f - Step(0.05f, 0.12f, r)) * 2f;
                });
                for (int n = 0; n < 130; n++)
                {
                    float a = k.R(0f, 6.283f), r = k.R(0.06f, 0.42f);
                    var c = new Vector2(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r);
                    var way = new Vector2(Mathf.Cos(a + k.R(-0.9f, 0.9f)), Mathf.Sin(a + k.R(-0.9f, 0.9f))) * k.R(0.002f, 0.012f);
                    k.Line(c, c + way, k.R(0.002f, 0.006f), Black0, k.R(0.6f, 0.95f), 0.004f, -1f);
                }
            }

            /// <summary>Soot that rose from a fire or a blast: narrow at the foot of the cell, spreading upward, tongues at the top.</summary>
            private static void SootFan(Canvas k)
            {
                int s = k.seed;
                float lean = k.R(-0.14f, 0.14f);
                k.Each((i, u, v) =>
                {
                    float wide = 0.14f + v * 0.3f;
                    float x = (u - 0.5f - lean * v * v) / wide;
                    float n = Fbm(u * 7f, v * 4f, s), m = Fbm(u * 21f, v * 9f, s + 3), tongues = Fbm(u * 13f, v * 1.7f, s + 5);
                    float side = 1f - Step(0.35f, 1.15f, Mathf.Abs(x) + (0.5f - n) * 1.1f);
                    float up = 1f - Step(0.45f, 0.98f, v + (0.5f - tongues) * 0.75f);
                    float foot = Step(0.02f, 0.16f, v);
                    float cover = side * up * foot;
                    k.Over(i, Color.Lerp(Char, Black0, Sat((n + side) - 0.6f)), Sat(cover * (0.75f + 0.55f * m) * (1.05f - v * 0.35f)));
                });
            }

            private static void Hole(Canvas k, Vector2 at, float r)
            {
                // the spall round it: a pale broken saucer of uneven shape, then the hole, black, and its cracks
                k.Blot(at.x, at.y, r * k.R(1.7f, 3.2f), Color.Lerp(Rgb(140, 128, 108), Rgb(108, 102, 92), k.R(0f, 1f)), k.R(0.6f, 0.9f), 0.25f, 0.6f, -0.7f);
                k.Blot(at.x + k.R(-r, r) * 0.5f, at.y - r * 0.6f, r * 1.5f, Rgb(92, 82, 68), 0.75f, 0.3f, 0.6f, -0.6f);
                // in the city lamps stand close to the walls: the edge of a deep hole glinted there like a bead
                k.Blot(at.x, at.y, r, Black0, 1f, 0.2f, 0.25f, s_city ? -1f : -3.5f);
                for (int c = k.rnd.Next(4); c > 0; c--)
                {
                    float a = k.R(0f, 6.283f);
                    var p = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    k.Line(p, p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * k.R(1.5f, 4.5f), r * 0.22f, Char, 0.8f, r, s_city ? -0.3f : -0.8f);
                }
            }

            private static void Bullets(Canvas k, bool row)
            {
                if (row)
                {
                    // a burst walked along the wall: uneven spacing, rising or falling
                    float y = k.R(0.35f, 0.65f), slope = k.R(-0.28f, 0.28f);
                    int n = 9 + k.rnd.Next(7);
                    for (int i = 0; i < n; i++)
                    {
                        float x = 0.07f + 0.86f * (i + k.R(-0.3f, 0.3f)) / n;
                        Hole(k, new Vector2(x, y + (x - 0.5f) * slope + k.R(-0.035f, 0.035f)), k.R(0.008f, 0.017f));
                    }
                }
                else
                {
                    int n = 14 + k.rnd.Next(18);
                    for (int i = 0; i < n; i++)
                        Hole(k, new Vector2(0.5f + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.21f, 0.5f + (k.R(-1f, 1f) + k.R(-1f, 1f)) * 0.18f), k.R(0.006f, 0.019f));
                }
            }

            /// <summary>The render has come off: the brickwork stands bare, the plaster's broken edge proud round it.</summary>
            private static void PlasterFallen(Canvas k)
            {
                int s = k.seed;
                k.Each((i, u, v) =>
                {
                    float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
                    float r = Mathf.Sqrt(x * x * 0.9f + y * y * 1.25f);
                    float n = Fbm(u * 5f, v * 5f, s), m = Fbm(u * 17f, v * 17f, s + 3);
                    float d = r + (n - 0.5f) * 1.25f + (m - 0.5f) * 0.3f - 0.62f;      // below zero: bare
                    float bare = Step(0.012f, -0.012f, d);
                    // the cell is taken for a metre and a half: bricks of 22 by 7.5 cm
                    float row = v * 19f, col = u * 6.6f + (((int)row) & 1) * 0.5f;
                    int bx = (int)col, by = (int)row;
                    float ex = Mathf.Min(col - bx, 1f - (col - bx)) * 0.227f, ey = Mathf.Min(row - by, 1f - (row - by)) * 0.079f;
                    float joint = Step(0.003f, 0.012f, Mathf.Min(ex, ey) + (m - 0.5f) * 0.02f + (Noise(u * 70f, v * 70f, s + 13) - 0.5f) * 0.012f);
                    float tone = Hash(bx, by, s);
                    Color brick = Color.Lerp(Rgb(86, 46, 38), Rgb(130, 74, 58), tone);
                    if (tone > 0.86f) brick = Rgb(136, 90, 70);
                    if (Hash(bx, by, s + 1) > 0.9f) brick = Rgb(76, 40, 35);
                    brick *= 0.62f + 0.5f * Noise(u * 90f, v * 90f, s + 8) + 0.3f * Noise(u * 210f, v * 210f, s + 9);
                    brick = Color.Lerp(brick, Rgb(126, 116, 100), Step(0.62f, 0.8f, Fbm(u * 26f, v * 26f, s + 12)) * 0.55f);      // mortar still on it
                    brick.a = 1f;
                    Color wall = Color.Lerp((Mends ? Rgb(58, 50, 42) : Rgb(128, 116, 98)) * (0.75f + 0.4f * m), brick, joint);
                    wall.a = 1f;
                    k.Over(i, wall, bare);
                    // the broken edge of the render: a pale lip, its shadow on the brick under the top side
                    float lip = Step(0.075f, 0.01f, d) * Step(-0.012f, 0.012f, d);
                    k.Over(i, Color.Lerp(Mends ? Rgb(118, 108, 92) : Rgb(156, 148, 132), Rgb(112, 106, 94), m), lip * (Mends ? 0.4f : 0.75f));
                    float shade = bare * Step(-0.11f, -0.01f, d) * Sat(y * 1.6f + 0.35f);
                    k.Over(i, Black0, shade * 0.65f);
                    // cracked render round it
                    float crack = (1f - Step(0.004f, 0.018f, Mathf.Abs(Fbm(u * 9f, v * 9f, s + 11) - 0.5f))) * Step(0.34f, 0.05f, d) * (1f - bare);
                    k.Over(i, Char, crack * 0.75f);
                    // shallow: steps of a brick's depth turned every joint into a white wire where a lamp grazed the wall
                    k.h[i] = Mends ? bare * (-0.6f + joint * (0.2f + tone * 0.12f)) + lip * 0.15f - crack * 0.3f
                                   : bare * (-3f + joint * (1.2f + tone * 0.7f)) + lip * 1.2f - crack * 0.6f;
                });
            }

            /// <summary>The same in the city, after months of rain: the render thins out to a ragged edge a few millimetres high, its grey undercoat still hangs
            /// here and there, dust runs down from it. Nothing pale or raised round it.</summary>
            private static void RenderGone(Canvas k)
            {
                int s = k.seed;
                k.Each((i, u, v) =>
                {
                    float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f, r = Mathf.Sqrt(x * x * 0.9f + y * y * 1.25f);
                    float n = Fbm(u * 5f, v * 5f, s), m = Fbm(u * 17f, v * 17f, s + 3), g = Fbm(u * 55f, v * 55f, s + 21), f = Noise(u * 210f, v * 210f, s + 9);
                    float d = r + (n - 0.5f) * 1.25f + (m - 0.5f) * 0.42f + (g - 0.5f) * 0.16f - 0.62f;
                    float open = Step(0.006f, -0.010f, d), under = open * (1f - Step(-0.02f, -0.05f, d + (Fbm(u * 11f, v * 11f, s + 31) - 0.5f) * 0.55f)), bare = open - under;
                    float row = v * 19f, col = u * 6.6f + (((int)row) & 1) * 0.5f;
                    int bx = (int)col, by = (int)row;
                    float ex = Mathf.Min(col - bx, 1f - (col - bx)) * 0.227f, ey = Mathf.Min(row - by, 1f - (row - by)) * 0.079f;
                    float joint = Step(0.003f, 0.012f, Mathf.Min(ex, ey) + (m - 0.5f) * 0.02f + (Noise(u * 70f, v * 70f, s + 13) - 0.5f) * 0.012f), tone = Hash(bx, by, s);
                    Color brick = Color.Lerp(Rgb(74, 46, 38), Rgb(112, 72, 56), tone);
                    if (tone > 0.86f) brick = Rgb(112, 86, 66);
                    if (Hash(bx, by, s + 1) > 0.9f) brick = Rgb(66, 44, 38);
                    brick *= 0.62f + 0.5f * Noise(u * 90f, v * 90f, s + 8) + 0.3f * f;
                    brick = Color.Lerp(brick, Rgb(112, 103, 90), Step(0.50f, 0.78f, Fbm(u * 26f, v * 26f, s + 12)) * 0.8f);
                    // the joints lie in the shade of the bricks: as pale as the render they became a white net wherever a lamp grazed the wall
                    Color wall = Color.Lerp(Rgb(72, 64, 54) * (0.75f + 0.4f * m), brick, joint); wall.a = 1f;
                    k.Over(i, wall, open);
                    Color coat = Rgb(118, 111, 99) * (0.70f + 0.35f * m + 0.22f * f); coat.a = 1f;
                    k.Over(i, coat, under * 0.96f);
                    // under the upper side of the hole lies its shadow; the thickness of the render itself is a dark line that breaks off
                    k.Over(i, Black0, open * Step(-0.055f, -0.004f, d) * (0.18f + 0.34f * Sat(y * 1.6f + 0.35f)) * Sat(g * 2.6f - 0.55f));
                    k.Over(i, Black0, under * Step(0.52f, 0.62f, g) * 0.16f);
                    // dust and rain below it
                    float run = (1f - open) * Step(0.42f, 0.02f, d) * Sat(0.35f - y) * Sat(Noise(u * 38f, v * 2.2f, s + 41) * 2.2f - 0.7f);
                    k.Over(i, Rgb(92, 82, 68), run * 0.34f);
                    float crack = (1f - Step(0.003f, 0.012f, Mathf.Abs(Fbm(u * 9f, v * 9f, s + 11) - 0.5f))) * Step(0.30f, 0.03f, d) * (1f - open);
                    k.Over(i, Char, crack * 0.6f);
                    k.h[i] = -open * 0.4f - bare * (0.24f - joint * (0.24f + tone * 0.12f)) + (g - 0.5f) * open * 0.4f - crack * 0.3f;
                });
            }

            private static void TyreTrack(Canvas k)
            {
                int s = k.seed;
                bool chevron = s % 2 == 0;
                k.Each((i, u, v) =>
                {
                    float wob = (Noise(v * 3f, 0.2f, s) - 0.5f) * 0.07f;
                    float cover = 0f, height = 0f;
                    for (int w = -1; w <= 1; w += 2)
                    {
                        float x = (u - 0.5f - w * 0.3f - wob) / 0.11f;
                        if (Mathf.Abs(x) > 1.2f) continue;
                        float tread = chevron ? (v * 26f + Mathf.Abs(x) * 0.8f) % 1f : (v * 34f + (x > 0f ? 0.5f : 0f)) % 1f;
                        float block = Step(0.05f, 0.18f, tread) * Step(0.7f, 0.55f, tread) * (Mathf.Abs(x) > 0.08f ? 1f : 0f) * Sat(Noise(u * 23f, v * 17f, s + 11) * 2.2f - 0.55f);
                        float inside = 1f - Step(0.85f, 1.1f, Mathf.Abs(x) + (Noise(u * 40f, v * 40f, s + 2) - 0.5f) * 0.4f);
                        float ridge = 1f - Step(0.1f, 0.35f, Mathf.Abs(Mathf.Abs(x) - 1.1f));
                        cover = Mathf.Max(cover, inside * (0.45f + 0.35f * block) + ridge * 0.35f);
                        height += -inside * block * 0.8f + ridge * 0.6f;
                    }
                    float broken = Sat(Fbm(u * 9f, v * 11f, s + 4) * 3.4f - 1.25f);
                    float ends = Step(0f, 0.2f, v) * Step(1f, 0.8f, v);
                    k.Over(i, Color.Lerp(MudWet, MudC, Fbm(u * 30f, v * 30f, s + 6)), cover * broken * ends);
                    k.h[i] = height * broken * ends;
                });
            }

            private static void Posters(Canvas k, int which)
            {
                // two or three sheets pasted over each other, torn, the old ones under
                for (int old = 0; old < 3; old++)
                {
                    float w = k.R(0.2f, 0.3f), d = k.R(0.27f, 0.36f), turn = k.R(-0.12f, 0.12f);
                    var c = new Vector2(0.5f + k.R(-0.18f, 0.18f), 0.5f + k.R(-0.1f, 0.1f));
                    Color col = old == 0 ? Rgb(150, 138, 110) : old == 1 ? Rgb(178, 160, 122) : Rgb(212, 204, 182);
                    if (old == 2) { c = new Vector2(0.5f, 0.5f); w = 0.29f; d = 0.4f; turn = k.R(-0.05f, 0.05f); }
                    var x = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
                    int s = k.rnd.Next(10000);
                    k.Each((i, u, v) =>
                    {
                        var p = new Vector2(u, v) - c;
                        float a = Vector2.Dot(p, x), b = Vector2.Dot(p, new Vector2(-x.y, x.x));
                        float e = Mathf.Min(w - Mathf.Abs(a), d - Mathf.Abs(b)) + (Fbm(u * 30f, v * 30f, s) - 0.5f) * 0.05f;
                        if (e <= 0f) return;
                        // torn corners and a strip pulled off
                        if (Fbm(u * 4f, v * 4f, s + 3) + (Mathf.Abs(a) / w + Mathf.Abs(b) / d) * 0.14f > 0.86f) return;
                        Color cc = col * (0.8f + 0.35f * Fbm(u * 7f, v * 18f, s + 5));
                        cc.a = 1f;
                        k.Over(i, cc, Sat(e * 180f) * 0.97f);
                        k.h[i] = 0.3f * (old + 1) * Sat(e * 120f) + Noise(u * 8f, v * 26f, s + 6) * 0.3f;
                        // print
                        float line = b / d * 15f;
                        if (old == 2 && b / d < 0.05f && b / d > -0.82f && ((line % 1f) + 1f) % 1f < 0.34f && Mathf.Abs(a) < w * 0.8f && Noise(a * 220f, (int)(line + 20) * 7.3f, s + 7) > 0.4f)
                            k.Over(i, Sooty, 0.7f);
                    });
                }
                string[] head = { "MISSING", "CURFEW", "RATIONS", "NOTICE" };
                string[] sub = { "HAVE YOU SEEN", "DARK TO DAWN", "FRIDAY ONLY", "BOIL ALL WATER" };
                Color ink = which == 1 || which == 2 ? Rgb(140, 30, 22) : Black0;
                Write(k, head[which], 0.5f, 0.77f, 0.11f, ink, 0.95f, 0.022f, 0f, false, 0.5f);
                Write(k, sub[which], 0.5f, 0.62f, 0.055f, Black0, 0.9f, 0.01f, 0f, false, 0.48f);
                if (which == 0)
                {
                    k.Blot(0.5f, 0.45f, 0.085f, Rgb(92, 84, 70), 0.9f, 0.1f, 0.1f);
                    k.Blot(0.5f, 0.32f, 0.12f, Rgb(92, 84, 70), 0.85f, 0.2f, 0.25f);
                }
            }

            private static void Warnings(Canvas k, int which)
            {
                string[] one = { "DANGER", "KEEP OUT", ">>>", "SHELTER", "NO WATER", "SNIPER", "<<<", "PEOPLE" };
                string[] two = { "MINES", "", "EXIT", ">", "", "!", "WAY OUT", "INSIDE" };
                Color[] col = { Rgb(170, 34, 24), WhiteC, Rgb(214, 172, 40), WhiteC, Rgb(30, 26, 22), Rgb(170, 34, 24), WhiteC, Rgb(214, 208, 190) };
                bool alone = two[which].Length == 0;
                Write(k, one[which], 0.5f, alone ? 0.53f : 0.64f, alone ? 0.26f : 0.22f, col[which], 0.95f, 0.042f, 0.016f);
                if (!alone) Write(k, two[which], 0.5f, 0.34f, 0.19f, col[which], 0.95f, 0.04f, 0.016f);
                if (which == 3) k.Line(new Vector2(0.12f, 0.14f), new Vector2(0.88f, 0.16f), 0.035f, col[which], 0.9f, 0.02f);
                // runs of paint from the letters, and the wall showing through where the brush was dry
                for (int n = 0; n < 26; n++)
                {
                    int x = 30 + k.rnd.Next(Cell - 60);
                    for (int y = 60; y < Cell - 40; y++)
                        if (k.c[y * Cell + x].a > 0.8f)
                        {
                            k.Line(new Vector2(x / (float)Cell, y / (float)Cell), new Vector2(x / (float)Cell, (y - k.R(10f, 60f)) / Cell), k.R(0.005f, 0.011f), col[which], 0.85f, 0.003f);
                            break;
                        }
                }
                int s = k.seed;
                k.Each((i, u, v) => k.c[i].a *= Sat(Fbm(u * 60f, v * 22f, s) * 2.4f - 0.35f));
            }

            // ------------------------------------------------------------------ the two sheets

            private static (Color32[] col, Color32[] nor) Draw()
            {
                var colour = new Color32[Size * Size];
                const int Half = Cell / 2, HalfSize = Size / 2;
                var normal = new Color32[HalfSize * HalfSize];
                Parallel.For(0, Across * Across, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Clamp(System.Environment.ProcessorCount / 3, 1, 4) }, () => new Canvas(), (cell, _, canvas) =>
                {
                    var k = canvas.Start(1000 + cell * 17);
                    Paint(k, cell);
                    int ox = cell % Across * Cell, oy = cell / Across * Cell;
                    // where nothing is, the mean colour of what is: the smaller pictures get no dark rim from it
                    float r = 0f, g = 0f, b = 0f, w = 0f;
                    foreach (var c in k.c) { r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; w += c.a; }
                    var mean = w > 0f ? new Color(r / w, g / w, b / w) : Color.gray;
                    for (int y = 0; y < Cell; y++)
                        for (int x = 0; x < Cell; x++)
                        {
                            var c = k.c[y * Cell + x];
                            if (c.a <= 0.01f) c = new Color(mean.r, mean.g, mean.b, c.a);
                            colour[(oy + y) * Size + ox + x] = c;
                        }
                    for (int y = 0; y < Half; y++)
                        for (int x = 0; x < Half; x++)
                        {
                            float H(int xx, int yy) => k.h[Mathf.Clamp(yy, 0, Cell - 1) * Cell + Mathf.Clamp(xx, 0, Cell - 1)];
                            int px = x * 2 + 1, py = y * 2 + 1;
                            var n = new Vector3((H(px - 2, py) - H(px + 2, py)) * 0.42f, (H(px, py - 2) - H(px, py + 2)) * 0.42f, 1f).normalized;
                            // the layout HDRP unpacks: x in alpha, y in green
                            normal[(oy / 2 + y) * HalfSize + ox / 2 + x] = new Color32(255, (byte)(127.5f + n.y * 127f), 255, (byte)(127.5f + n.x * 127f));
                        }
                    return canvas;
                }, _ => { });
                return (colour, normal);
            }
        }
    }
}
