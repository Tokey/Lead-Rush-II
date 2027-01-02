using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // B420, third round (every container showed the same large bright number): each container gets a made-up number of its own
        // at the size and place real ones have, letter by letter from a sheet of stencil letters, faded and chipped, some painted
        // over, some bare. The marks are cut into the ribs with the rest (-lr2NoLetters brings the old one number back).

        private const string Letters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-.";
        private const int GlyphAcross = 16, GlyphCell = 128, InkWhite = 0, InkFaded = 1, InkDark = 2, InkYellow = 3;

        private static Material GlyphMaterial(Scene_ map, Material plain)
        {
            var m = new Material(plain) { name = "LR2 plain letters", hideFlags = HideFlags.DontSave };
            m.SetFloat("_Smoothness", 0.16f);
            map.owned.Add(m);
            WarArt.BeginGlyphs();
            return m;
        }

        /// <summary>A stamp as a projector, for runs without the bake.</summary>
        private static void Project(Transform home, Stamp s)
        {
            var go = new GameObject("LR2 plain letter");
            go.SetActive(false);
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(s.centre, s.turn);
            var d = go.AddComponent<DecalProjector>();
            d.scaleMode = DecalScaleMode.ScaleInvariant;
            d.material = s.mat;
            d.size = s.size;
            d.pivot = Vector3.zero;
            d.uvScale = s.scale;
            d.uvBias = s.bias;
            d.fadeFactor = s.strength == 0 ? 0.65f : 0.95f;
            d.drawDistance = 40f;
            go.SetActive(true);
        }

        private sealed partial class Plain
        {
            private Material _glyphs;
            private readonly List<Stamp> _lettering = new List<Stamp>(1024);
            private int _coded;

            /// <summary>A line of letters, its right end at <paramref name="right"/> along the face.</summary>
            private void Line(Side f, string text, float right, float y, float high, int ink, int strength)
            {
                float cell = high / 0.78f, step = high * 0.82f;
                float x = right - step * (text.Length - 1) - high * 0.4f;
                if (x - cell * 0.5f < -f.wide * 0.5f + 0.02f) return;
                foreach (char ch in text)
                {
                    int g = Letters.IndexOf(ch);
                    if (g >= 0)
                    {
                        const float Size = GlyphAcross * GlyphCell;
                        int k = ink * Letters.Length + g;
                        var centre = f.mid + f.right * x;
                        centre.y = y;
                        var s = new Stamp
                        {
                            centre = centre + f.normal * -0.03f, turn = Quaternion.LookRotation(-f.normal, Vector3.up),
                            size = new Vector3(cell, cell, 0.24f), mat = _glyphs, strength = strength,
                            scale = new Vector2((GlyphCell - 2f) / Size, (GlyphCell - 2f) / Size),
                            bias = new Vector2((k % GlyphAcross * GlyphCell + 1f) / Size, (k / GlyphAcross * GlyphCell + 1f) / Size)
                        };
                        _lettering.Add(s);
                    }
                    x += step;
                }
            }

            private string Code()
            {
                // owner marks nobody has: they begin with letters that are rare
                const string first = "QXZJV", any = "ABCDEFGHKLMNPRSTVWXYZ";
                var t = new System.Text.StringBuilder();
                t.Append(first[I(first.Length)]).Append(any[I(any.Length)]).Append(any[I(any.Length)]).Append("U ");
                for (int k = 0; k < 6; k++) t.Append((char)('0' + I(10)));
                t.Append(' ').Append((char)('0' + I(10)));
                return t.ToString();
            }

            private void Letter(Side f, bool longSide)
            {
                _coded++;
                float roll = R(0f, 1f);
                if (roll < 0.2f) return;                               // never lettered, or long gone
                float half = f.wide * 0.5f;
                int ink = Chance(0.05f) ? InkDark : Chance(0.6f) ? InkFaded : InkWhite;
                int strength = Chance(0.5f) ? 0 : 1;
                float high = longSide ? 0.155f : 0.125f;
                float right = half - R(0.22f, 0.45f), top = f.top - R(0.3f, 0.42f);
                string[] types = { "22G1", "22G1", "45G1", "22U1", "25G1", "22R1" };
                string code = Code(), type = types[I(types.Length)];
                if (roll < 0.33f)
                {
                    // painted out with whatever was in the pot, now and then a yard number sprayed on the fresh paint
                    float w = longSide ? R(1.8f, 2.4f) : R(1.1f, 1.5f), h = high * 4f;
                    Put(f, right - w * 0.42f, top - high, w, h, WarArt.PPatch + I(3), R(0.85f, 1f), R(-3f, 3f));
                    if (Chance(0.5f)) Line(f, ((char)('A' + I(6))) + "-" + (10 + I(80)), right - R(0.1f, 0.5f), top - high * 1.1f, 0.2f, Chance(0.5f) ? InkYellow : InkWhite, 1);
                    return;
                }
                Line(f, code, right, top, high, ink, strength);
                Line(f, type, right, top - high * 1.75f, high * 0.9f, ink, strength);
                if (!longSide)
                {
                    // the weights on the doors
                    int gross = Chance(0.5f) ? 30480 : 32500, tare = 2180 + 10 * I(40);
                    string[] lines = { "MAX GROSS " + gross + " KG", "TARE " + tare + " KG", "PAYLOAD " + (gross - tare) + " KG", "CU.CAP. 33." + I(9) + " M3" };
                    float small = 0.065f, at = top - high * 3.6f, edge = half - R(0.14f, 0.22f);
                    if (Chance(0.75f))
                        for (int k = 0; k < lines.Length; k++) Line(f, lines[k], edge, at - k * small * 1.7f, small, ink, strength);
                }
                // a yard tag sprayed by hand on some sides
                if (longSide && Chance(0.14f)) Line(f, ((char)('A' + I(6))) + "-" + (10 + I(80)), R(-half * 0.3f, half * 0.1f), f.bottom + R(0.9f, 1.4f), R(0.24f, 0.34f), Chance(0.6f) ? InkYellow : InkWhite, strength);
            }

            /// <summary>The letters go to the bake, or stand as projectors.</summary>
            private void SendLettering()
            {
                foreach (var s in _lettering)
                    if (Bake.On) _map.bake.Add(s);
                    else Project(_home, s);
                _lettering.Clear();
            }

            // ------------------------------------------------------------------ the floor: one tone no longer

            /// <summary>The floor under the marks of war was one sand-tan sheet: slabs of other ages and tones, asphalt patched
            /// over breaks, a painted line or two worn away. Test Range, a bare court, gets the most of it.</summary>
            private void FloorTones()
            {
                var faces = WarFaces(_map);
                if (faces.Count == 0) return;
                var box = new Bounds(faces[0].mid, Vector3.zero);
                foreach (var f in faces) box.Encapsulate(f.mid);
                box.Expand(4f);
                bool range = _map.name == "LR2_TestRange";
                var down = new System.Random(WallBreach.StableHash(_map.name + " floor tones"));
                float D(float a, float b) => a + (b - a) * (float)down.NextDouble();
                bool Floor(Vector3 at, out Vector3 point)
                {
                    point = default;
                    if (!Physics.Raycast(new Vector3(at.x, 1.4f, at.z), Vector3.down, out var hit, 2.4f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.95f || hit.point.y > 0.5f) return false;
                    point = hit.point;
                    return true;
                }
                void Lay(Vector3 at, float wide, float long_, float yaw, int cell, float strength)
                {
                    if (!Floor(at, out var p)) return;
                    // not out over a step or a pit
                    var q = Quaternion.Euler(0f, yaw, 0f);
                    for (int k = 0; k < 4; k++)
                        if (!Floor(at + q * new Vector3((k & 1) == 0 ? wide * 0.42f : -wide * 0.42f, 0f, k > 1 ? long_ * 0.42f : -long_ * 0.42f), out var c) || Mathf.Abs(c.y - p.y) > 0.06f) return;
                    var go = new GameObject("LR2 floor tone");
                    go.SetActive(false);
                    go.transform.SetParent(_home, false);
                    go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(Vector3.down, q * Vector3.forward));
                    var d = go.AddComponent<DecalProjector>();
                    d.scaleMode = DecalScaleMode.ScaleInvariant;
                    d.material = _mat;
                    d.size = new Vector3(wide, long_, 0.08f);
                    d.pivot = Vector3.zero;
                    const float Step = 1f / WarArt.PlainAcross, Pad = 1.5f / (WarArt.PlainAcross * WarArt.Cell);
                    d.uvScale = new Vector2(Step - Pad * 2f, Step - Pad * 2f);
                    d.uvBias = new Vector2(cell % WarArt.PlainAcross * Step + Pad, cell / WarArt.PlainAcross * Step + Pad);
                    d.fadeFactor = strength;
                    d.drawDistance = 60f;
                    _made.Add(d);
                }
                // slabs cast at other times: squares on the joints' grid, some dark, some bleached
                const float Slab = 3.6f;
                for (float x = Mathf.Floor(box.min.x / Slab) * Slab; x < box.max.x; x += Slab)
                    for (float z = Mathf.Floor(box.min.z / Slab) * Slab; z < box.max.z; z += Slab)
                    {
                        float roll = D(0f, 1f);
                        if (roll > (range ? 0.55f : 0.22f)) continue;
                        bool wide = down.Next(4) == 0;
                        Lay(new Vector3(x + (wide ? Slab : Slab * 0.5f), 0f, z + Slab * 0.5f), wide ? Slab * 2f : Slab, Slab, 0f,
                            down.Next(2) == 0 ? WarArt.PSlab : WarArt.PSlabDark, D(0.55f, 1f));
                    }
                // asphalt thrown over what broke
                int patches = Mathf.RoundToInt(box.size.x * box.size.z / (range ? 190f : 420f));
                for (int k = 0; k < patches; k++)
                {
                    var at = new Vector3(D(box.min.x, box.max.x), 0f, D(box.min.z, box.max.z));
                    float w = D(1.4f, 4.2f);
                    Lay(at, w, w * D(0.5f, 1.3f), down.Next(3) == 0 ? D(0f, 180f) : down.Next(2) * 90f + D(-4f, 4f), WarArt.PAsphalt, D(0.75f, 1f));
                }
                // the range's own lane lines and box marks, what is left of them
                if (range)
                    for (int k = 0; k < 46; k++)
                    {
                        var at = new Vector3(D(box.min.x, box.max.x), 0f, Mathf.Round(D(box.min.z, box.max.z) / 7.2f) * 7.2f);
                        float len = D(2.5f, 6f);
                        Lay(at, len, D(0.5f, 0.7f), D(-0.6f, 0.6f), WarArt.PLine, D(0.6f, 1f));
                        if (down.Next(4) == 0) Lay(at + new Vector3(len * 0.5f, 0f, 1.1f), 2.2f, 0.6f, 90f, WarArt.PLine, D(0.6f, 1f));
                    }
            }
        }

        private static partial class WarArt
        {
            private static Task<Color32[][]> s_glyphTask;
            private static Color32[][] s_glyphPixels;
            private static Texture2D s_glyphSheet, s_flat;

            public static void BeginGlyphs()
            {
                if (s_glyphSheet == null && s_glyphTask == null && s_glyphPixels == null) s_glyphTask = Task.Run(DrawGlyphs);
            }

            public static bool GlyphsReady(Material mat)
            {
                if (s_glyphSheet == null)
                {
                    BeginGlyphs();
                    if (s_glyphPixels == null)
                    {
                        if (s_glyphTask == null || !s_glyphTask.IsCompleted) return false;
                        s_glyphPixels = s_glyphTask.Result;
                        s_glyphTask = null;
                    }
                    var t = new Texture2D(GlyphAcross * GlyphCell, GlyphAcross * GlyphCell, TextureFormat.RGBA32, s_glyphPixels.Length, false) { name = "LR2 plain letters", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
                    for (int i = 0; i < s_glyphPixels.Length; i++) t.SetPixelData(s_glyphPixels[i], i);
                    t.Apply(false, true);
                    s_glyphSheet = t;
                    s_glyphPixels = null;
                    // no relief: flat as HDRP unpacks it
                    s_flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "LR2 flat", hideFlags = HideFlags.DontSave };
                    var flat = new Color32[16];
                    for (int i = 0; i < 16; i++) flat[i] = new Color32(255, 128, 255, 128);
                    s_flat.SetPixels32(flat);
                    s_flat.Apply(false, true);
                }
                mat.SetTexture("_BaseColorMap", s_glyphSheet);
                mat.SetTexture("_NormalMap", s_flat);
                return true;
            }

            /// <summary>Every letter once, as stencils cut them, then in four paints: fresh, faded and chipped, black, yellow.</summary>
            private static Color32[][] DrawGlyphs()
            {
                const int Side = GlyphAcross * GlyphCell, Down = Cell / GlyphCell;
                var px = new Color32[Side * Side];
                var mask = new float[GlyphCell * GlyphCell];
                var k = new Canvas();
                Color[] inks = { Rgb(202, 198, 184), Rgb(178, 172, 156), Rgb(26, 24, 22), Rgb(196, 154, 40) };
                for (int g = 0; g < Letters.Length; g++)
                {
                    k.Start(7100 + g);
                    Write(k, Letters.Substring(g, 1), 0.5f, 0.5f, 0.78f, WhiteC, 1f, 0.11f, 0f, false, 0.9f);
                    for (int y = 0; y < GlyphCell; y++)
                        for (int x = 0; x < GlyphCell; x++)
                        {
                            float a = 0f;
                            for (int j = 0; j < Down; j++)
                                for (int i = 0; i < Down; i++) a += k.c[(y * Down + j) * Cell + x * Down + i].a;
                            mask[y * GlyphCell + x] = a / (Down * Down);
                        }
                    for (int ink = 0; ink < inks.Length; ink++)
                    {
                        int cell = ink * Letters.Length + g;
                        int ox = cell % GlyphAcross * GlyphCell, oy = cell / GlyphAcross * GlyphCell;
                        int s = 300 + cell * 7;
                        for (int y = 0; y < GlyphCell; y++)
                            for (int x = 0; x < GlyphCell; x++)
                            {
                                float u = x / (float)GlyphCell, v = y / (float)GlyphCell;
                                // flaked in small bites, thinner in places
                                float bite = Fbm(u * 11f, v * 11f, s), thin = Fbm(u * 3f, v * 3f, s + 1);
                                float worn = Step(ink == InkFaded ? 0.34f : 0.25f, ink == InkFaded ? 0.46f : 0.35f, bite);
                                float a = mask[y * GlyphCell + x] * worn * (ink == InkFaded ? 0.45f + 0.5f * thin : 0.72f + 0.28f * thin);
                                Color c = inks[ink] * (0.85f + 0.3f * Noise(u * 40f, v * 40f, s + 2));
                                c.a = a;
                                px[(oy + y) * Side + ox + x] = c;
                            }
                    }
                }
                var all = new List<Color32[]> { px };
                for (int size = Side / 2; all.Count < 7; size /= 2)
                {
                    var from = all[all.Count - 1];
                    var to = new Color32[size * size];
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            int i = y * 4 * size + x * 2;
                            Color32 a = from[i], b = from[i + 1], c = from[i + size * 2], d = from[i + size * 2 + 1];
                            // the colour of what is there, not of the empty round it
                            int w = a.a + b.a + c.a + d.a;
                            to[y * size + x] = w == 0 ? a : new Color32((byte)((a.r * a.a + b.r * b.a + c.r * c.a + d.r * d.a) / w), (byte)((a.g * a.a + b.g * b.a + c.g * c.a + d.g * d.a) / w),
                                (byte)((a.b * a.a + b.b * b.a + c.b * c.a + d.b * d.a) / w), (byte)(w / 4));
                        }
                    all.Add(to);
                }
                return all.ToArray();
            }

            // ------------------------------------------------------------------ coats of paint, slabs, asphalt

            /// <summary>Noise that meets itself left and right, so that squares set side by side run on.</summary>
            private static float Round(float u, float v, float fu, float fv, int seed) => Mathf.Lerp(Fbm(u * fu, v * fv, seed), Fbm((u - 1f) * fu, v * fv, seed), u);

            private static void Coat(Canvas k, int cell)
            {
                // oxide red, a green of offices and schools, ochre, old lime, the black of a fire
                Color coat = cell == PCoatRed ? Rgb(128, 64, 50) : cell == PCoatGreen ? Rgb(94, 112, 92) : cell == PCoatOchre ? Rgb(160, 122, 66)
                    : cell == PCoatLime ? Rgb(186, 182, 170) : Rgb(34, 29, 25);
                bool soot = cell == PCoatSoot;
                int s = 640 + cell * 13;
                k.Each((i, u, v) =>
                {
                    float tone = Round(u, v, 3f, 3f, s), fine = Round(u, v, 22f, 22f, s + 1), g = Noise(u * 150f, v * 150f, s + 2);
                    // flaked in ragged islands, more towards the foot where the damp is; the top edge is where the brush stopped
                    float gone = Round(u, v, 5f, 5f, s + 3) * 0.72f + fine * 0.28f;
                    float cover = soot ? Sat(0.85f - (gone - 0.35f) * 1.3f) * (0.45f + 0.5f * tone)
                        : Step(-0.02f, 0.02f, gone - 0.42f - Sat(0.35f - v) * 0.45f);
                    float top = 0.985f - (Round(u, v, 9f, 1f, s + 4)) * 0.07f;
                    cover *= 1f - Step(top - 0.01f, top + 0.01f, v);
                    Color col = coat * (0.82f + 0.34f * tone + 0.16f * (g - 0.5f));
                    // the pale edge where it lifts, the dirt that runs down over it
                    if (!soot) col = Color.Lerp(col, Rgb(150, 140, 120), Step(0.46f, 0.42f, gone - Sat(0.35f - v) * 0.45f) * 0.5f);
                    col = Color.Lerp(col, Rgb(62, 50, 38), Sat((Round(u, v, 24f, 1.6f, s + 5) - 0.55f) * 2.4f) * 0.55f);
                    col.a = 1f;
                    k.Over(i, col, cover * (soot ? 0.8f : 0.9f));
                    k.h[i] = soot ? 0f : cover * 0.25f;
                });
            }

            /// <summary>Below zero inside a mend of no particular shape: lobes, bites and a crumbled rim round (0.5, 0.5),
            /// wide and high from the middle. It never reaches the sides of its cell, so no side of it is ruled.</summary>
            private static float Ragged(float u, float v, float wide, float high, int s)
            {
                float x = (u - 0.5f) / wide, y = (v - 0.5f) / high;
                float d = Mathf.Sqrt(x * x + y * y) - 1f + (0.5f - Fbm(u * 4f, v * 4f, s + 21)) * 1.2f + (0.5f - Fbm(u * 13f, v * 13f, s + 22)) * 0.5f
                          + (0.5f - Noise(u * 55f, v * 55f, s + 23)) * 0.16f;
                float out_ = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                return Mathf.Max(d * Mathf.Min(wide, high), out_ - 0.47f + (0.5f - Fbm(u * 17f, v * 17f, s + 24)) * 0.05f);
            }

            private static void Slab(Canvas k, bool dark)
            {
                int s = dark ? 910 : 930;
                k.Each((i, u, v) =>
                {
                    float tone = Fbm(u * 3f, v * 3f, s), fine = Fbm(u * 19f, v * 19f, s + 1), g = Noise(u * 190f, v * 190f, s + 2);
                    float e = -Ragged(u, v, 0.4f, 0.36f, s);
                    if (!Mends) e = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)) + (fine - 0.5f) * 0.012f;
                    float inside = Mends ? Step(-0.012f, dark ? 0.045f : 0.11f, e) : Step(0.001f, 0.009f, e);
                    // poured at another time: a little paler or darker than what is round it, stained, its stones showing. The pale one is
                    // only a few steps above the floor: at (150, 154, 154) and 0.62 it read as a white patch of cloth, two metres across
                    Color col = (dark ? Rgb(72, 74, 76) : Rgb(122, 114, 100)) * (0.84f + 0.32f * tone + 0.22f * (g - 0.5f));
                    col = Color.Lerp(col, Rgb(56, 48, 38), Sat((Fbm(u * 6f, v * 6f, s + 3) - 0.57f) * 3f) * 0.6f);
                    float cover = (dark ? 0.72f : 0.34f) * (0.8f + 0.4f * fine) * (1f - (dark ? 0.5f : 0.2f) * Step(0.55f, 0.7f, Fbm(u * 7f, v * 7f, s + 4)));
                    col.a = 1f;
                    k.Over(i, col, inside * cover);
                    if (!Mends) { k.Over(i, Rgb(32, 28, 24), Step(0f, 0.004f, e) * (1f - inside) * 0.8f); return; }
                    // the dirt that has gathered in its broken rim, and crumbs off it
                    float rim = Step(-0.035f, 0f, e) * (1f - Step(0f, 0.025f, e));
                    k.Over(i, Rgb(52, 44, 34), rim * Sat(fine * 2.4f - 0.7f) * 0.55f);
                    k.Over(i, Rgb(70, 64, 56), Step(-0.08f, -0.02f, e) * Step(0.74f, 0.84f, Noise(u * 85f, v * 85f, s + 5)) * (dark ? 0.8f : 0.4f));
                });
            }

            private static void Asphalt(Canvas k)
            {
                const int s = 955;
                k.Each((i, u, v) =>
                {
                    float e = -Ragged(u, v, 0.4f, 0.34f, s);
                    if (!Mends)
                    {
                        float wu = u + (Fbm(u * 7f, v * 7f, s + 1) - 0.5f) * 0.14f, wv = v + (Fbm(u * 7f, v * 7f, s + 2) - 0.5f) * 0.14f;
                        e = Mathf.Min(Mathf.Min(wu - 0.08f, 0.92f - wu), Mathf.Min(wv - 0.08f, 0.92f - wv));
                    }
                    float g = Noise(u * 170f, v * 170f, s + 3), stone = Noise(u * 75f, v * 75f, s + 4), tone = Fbm(u * 4f, v * 4f, s + 5);
                    Color col = Rgb(40, 44, 50) * (0.8f + 0.4f * tone + 0.3f * (g - 0.5f));
                    if (stone > 0.7f) col = Color.Lerp(col, Rgb(110, 114, 118), (stone - 0.7f) * 2f);
                    // dust lies on it and in its hollows
                    col = Color.Lerp(col, Rgb(126, 114, 94), Sat((Fbm(u * 9f, v * 9f, s + 6) - 0.6f) * 2.5f) * 0.55f);
                    col.a = 1f;
                    float cover = Step(-0.006f, 0.012f, e);
                    k.Over(i, col, cover * 0.94f);
                    k.h[i] = cover * (0.3f + 0.25f * stone);
                    // thrown grit round the edge of the patch
                    k.Over(i, Rgb(50, 46, 42), Step(-0.07f, -0.01f, e) * (1f - cover) * Step(0.62f, 0.75f, stone) * 0.85f);
                });
            }
        }
    }
}
