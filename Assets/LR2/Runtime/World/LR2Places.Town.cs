using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // B420, third round (the houses round the map read as flat tan cut-outs and combs): a destroyed town. Outside the play area,
        // no collider. All of it in one painted sheet and one material, so a whole side of the town is one draw; soot, runs and
        // fallen render are decal meshes from the war sheet. -lr2NoTown brings the older houses back.
        internal static bool TownOn => Part("-lr2NoTown");

        // ------------------------------------------------------------------------------------------------ the painted sheet

        // surfaces of the sheet: 16 of them, in three depths of haze
        private const int TGrey = 0, TOchre = 1, TGreen = 2, TWhite = 3, TSalmon = 4, TSlate = 5, TBrick = 6, TConcrete = 7,
            TDark = 8, TTeal = 9, TSand = 10, TGlass = 11, TRust = 12, TBurnt = 13, TRoof = 14, TWood = 15;
        private const int SheetAcross = 8, SheetTile = 256, SheetSize = SheetAcross * SheetTile;
        private const float TileMetres = 4f;

        /// <summary>The photographs the sheet is painted over, asked back from the card.</summary>
        private sealed class TownSheet
        {
            public Material mat, marks;
            private Color32[] _plaster, _brick;
            private int _waiting;
            private Task<Color32[][]> _task;
            private Texture2D _texture;
            private const int Photo = 512;
            // the painted sheet stays for the session: a map with the same two photographs takes it as it is
            private static Texture2D s_painted;
            private static Texture s_plasterFrom, s_brickFrom;
            private readonly Texture _plasterOf, _brickOf;

            public TownSheet(Scene_ map)
            {
                var lit = Shader.Find("HDRP/Lit");
                mat = new Material(lit) { name = "LR2 town", hideFlags = HideFlags.DontSave, enableInstancing = true };
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Smoothness", 0.08f);
                mat.SetFloat("_Metallic", 0f);
                map.owned.Add(mat);
                _plasterOf = PhotoOf(map.Concrete ?? map.Ground);
                _brickOf = PhotoOf(map.Brick);
                if (s_painted != null && s_plasterFrom == _plasterOf && s_brickFrom == _brickOf)
                {
                    _texture = s_painted;
                    mat.SetTexture("_BaseColorMap", _texture);
                    return;
                }
                Read(_plasterOf, px => _plaster = px);
                Read(_brickOf, px => _brick = px);
            }

            private static Texture PhotoOf(Material from) => from != null && from.HasProperty("_BaseColorMap") ? from.GetTexture("_BaseColorMap") : null;

            private void Read(Texture tex, System.Action<Color32[]> got)
            {
                if (tex == null) return;
                _waiting++;
                var rt = RenderTexture.GetTemporary(Photo, Photo, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var was = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = was;
                AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, r =>
                {
                    RenderTexture.ReleaseTemporary(rt);
                    if (!r.hasError) got(r.GetData<Color32>().ToArray());
                    _waiting--;
                });
            }

            /// <summary>True once the sheet is on the material. Call once a frame.</summary>
            public bool Ready(Scene_ map)
            {
                if (_texture != null) return true;
                if (_waiting > 0) return false;
                if (_task == null)
                {
                    Color32[] plaster = _plaster, brick = _brick;
                    _task = Task.Run(() => Paint(plaster, brick));
                }
                if (!_task.IsCompleted) return false;
                if (_task.IsFaulted) { Debug.LogWarning("[LR2] Town sheet failed: " + _task.Exception); _texture = Texture2D.whiteTexture; return true; }
                var mips = _task.Result;
                _texture = new Texture2D(SheetSize, SheetSize, TextureFormat.RGBA32, mips.Length, false) { name = "LR2 town", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                for (int i = 0; i < mips.Length; i++) _texture.SetPixelData(mips[i], i);
                _texture.Apply(false, true);
                if (s_painted != null) Object.Destroy(s_painted);
                s_painted = _texture;
                s_plasterFrom = _plasterOf;
                s_brickFrom = _brickOf;
                mat.SetTexture("_BaseColorMap", _texture);
                _task = null;
                _plaster = _brick = null;
                return true;
            }

            private static Color32[][] Paint(Color32[] plaster, Color32[] brickPhoto)
            {
                var px = new Color32[SheetSize * SheetSize];
                // the grain of a photograph, as light and dark round one
                float[] Grain(Color32[] photo)
                {
                    var g = new float[Photo * Photo];
                    if (photo == null || photo.Length != g.Length) { for (int i = 0; i < g.Length; i++) g[i] = 1f; return g; }
                    float mean = 0f;
                    for (int i = 0; i < g.Length; i++) { g[i] = photo[i].r * 0.3f + photo[i].g * 0.59f + photo[i].b * 0.11f; mean += g[i]; }
                    mean /= g.Length;
                    float dev = 0f;
                    for (int i = 0; i < g.Length; i++) dev += (g[i] - mean) * (g[i] - mean);
                    dev = Mathf.Sqrt(dev / g.Length) + 1f;
                    for (int i = 0; i < g.Length; i++) g[i] = 1f + Mathf.Clamp((g[i] - mean) / dev, -2.2f, 2.2f) * 0.1f;
                    return g;
                }
                float[] grain = Grain(plaster), stone = Grain(brickPhoto ?? plaster);
                Color[] baseOf =
                {
                    Rgb(128, 132, 136), Rgb(178, 148, 92), Rgb(108, 142, 120), Rgb(204, 204, 198), Rgb(166, 142, 128), Rgb(104, 118, 136), Rgb(128, 66, 48), Rgb(122, 118, 108),
                    Rgb(21, 18, 16), Rgb(66, 98, 98), Rgb(140, 108, 66), Rgb(24, 30, 36), Rgb(102, 62, 40), Rgb(30, 26, 23), Rgb(122, 60, 42), Rgb(96, 70, 46),
                };
                Color haze = Rgb(142, 150, 164);
                Parallel.For(0, 48, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Clamp(System.Environment.ProcessorCount / 4, 1, 3) }, n =>
                {
                    int kind = n % 16, depth = n / 16;
                    int ox = kind % SheetAcross * SheetTile, oy = (kind / SheetAcross + depth * 2) * SheetTile;
                    float fade = depth == 0 ? 0f : depth == 1 ? 0.2f : 0.42f;
                    Color col = baseOf[kind];
                    int seed = 9100 + kind * 7;
                    for (int y = 0; y < SheetTile; y++)
                        for (int x = 0; x < SheetTile; x++)
                        {
                            float u = x / (float)SheetTile, v = y / (float)SheetTile;
                            float g = grain[(y * 2 & Photo - 1) * Photo + (x * 2 & Photo - 1)];
                            float blot = Mathf.PerlinNoise(u * 5f + seed % 13, v * 5f), fine = Mathf.PerlinNoise(u * 19f, v * 19f + seed % 7);
                            float streak = Mathf.PerlinNoise(u * 34f + seed % 11, v * 2.2f);
                            Color c = col;
                            float k = g * (0.82f + 0.36f * blot) * (0.92f + 0.16f * fine);
                            if (kind <= TSlate)
                            {
                                // plaster: old repairs in another tone, rain streaks, hairline cracks, dirt
                                float patch = Mathf.PerlinNoise(u * 3.1f + 31f, v * 3.7f + kind);
                                if (patch > 0.62f) c = Color.Lerp(c, Rgb(146, 138, 124), 0.45f);
                                else if (patch < 0.3f) c *= 0.82f;
                                float crack = Mathf.Abs(Mathf.PerlinNoise(u * 7f + 3f, v * 6f + kind * 2f) - 0.5f);
                                if (crack < 0.008f) k *= 0.6f;
                                k *= 1f - Mathf.Clamp01((streak - 0.55f) * 2.2f) * 0.3f;
                                c = Color.Lerp(c, Rgb(84, 72, 56), Mathf.Clamp01((Mathf.PerlinNoise(u * 9f, v * 9f + 40f) - 0.55f) * 2f) * 0.35f);
                            }
                            else if (kind == TBrick)
                            {
                                // courses of 7.5 cm, bricks of 25
                                float by = v * TileMetres / 0.085f;
                                int row = (int)by;
                                float bx = u * TileMetres / 0.26f + (row & 1) * 0.5f;
                                int brick = (int)bx;
                                float tone = Mathf.PerlinNoise(brick * 0.73f + row * 0.31f, row * 0.57f + 2f);
                                c = Color.Lerp(Rgb(94, 58, 48), Rgb(142, 96, 74), Mathf.Clamp01((tone - 0.3f) * 2.4f));
                                k = stone[(y * 2 & Photo - 1) * Photo + (x * 2 & Photo - 1)] * (0.85f + 0.3f * blot);
                                if (by - row < 0.18f || bx - brick < 0.07f) c = Rgb(142, 132, 116);
                                // soot and old lime over it
                                c = Color.Lerp(c, Rgb(58, 48, 40), Mathf.Clamp01((Mathf.PerlinNoise(u * 4f + 9f, v * 4f) - 0.55f) * 2.4f));
                            }
                            else if (kind == TConcrete)
                            {
                                k *= 1f - Mathf.Clamp01((streak - 0.55f) * 2f) * 0.25f;
                                if ((y & 63) < 2) k *= 0.82f;      // the joints of its forms
                            }
                            else if (kind == TGlass)
                            {
                                float sky = Mathf.Clamp01(1f - Mathf.Abs(u + v * 0.6f - 0.85f) * 4f);
                                c = Color.Lerp(c, Rgb(96, 112, 128), sky * 0.55f);
                                k = 0.9f + 0.2f * blot;
                            }
                            else if (kind == TRust) c = Color.Lerp(c, Rgb(60, 44, 36), Mathf.Clamp01((blot - 0.45f) * 3f));
                            else if (kind == TBurnt) c = Color.Lerp(c, Rgb(92, 88, 82), Mathf.Clamp01((Mathf.PerlinNoise(u * 11f, v * 11f) - 0.66f) * 4f));
                            else if (kind == TRoof)
                            {
                                float row = v * TileMetres / 0.3f, along = u * TileMetres / 0.2f + ((int)row & 1) * 0.5f;
                                k *= row - (int)row < 0.2f ? 0.6f : 1f;
                                k *= along - (int)along < 0.1f ? 0.75f : 0.85f + 0.3f * Mathf.PerlinNoise((int)along * 0.7f, (int)row * 0.9f);
                            }
                            else if (kind == TWood) k *= 0.8f + 0.4f * Mathf.PerlinNoise(u * 40f, v * 3f);
                            c *= k;
                            c = Color.Lerp(c, haze, fade);
                            px[(oy + y) * SheetSize + ox + x] = new Color32((byte)Mathf.Clamp(c.r * 255f, 0f, 255f), (byte)Mathf.Clamp(c.g * 255f, 0f, 255f), (byte)Mathf.Clamp(c.b * 255f, 0f, 255f), 255);
                        }
                });
                var all = new List<Color32[]> { px };
                for (int size = SheetSize / 2; all.Count < 7; size /= 2)
                {
                    var from = all[all.Count - 1];
                    var to = new Color32[size * size];
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            int i = y * 4 * size + x * 2;
                            Color32 a = from[i], b = from[i + 1], c = from[i + size * 2], d = from[i + size * 2 + 1];
                            to[y * size + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) / 4), (byte)((a.g + b.g + c.g + d.g + 2) / 4), (byte)((a.b + b.b + c.b + d.b + 2) / 4), 255);
                        }
                    all.Add(to);
                }
                return all.ToArray();
            }

            private static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
        }

        // ------------------------------------------------------------------------------------------------ one house

        private struct TownPlan
        {
            public int kind;            // 0 flats in a concrete frame, 1 old rendered house, 2 brick works, 3 office with long windows
            public float wide, deep;
            public int floors, colour, depth;   // depth: 0 near, 1 middle, 2 far
            public float damage;        // how much of it is gone, 0..1
            public int seed;
        }

        private sealed class TownHouse
        {
            private readonly List<Vector3> _v = new List<Vector3>(16384), _n = new List<Vector3>(16384);
            private readonly List<Vector2> _uv = new List<Vector2>(16384);
            private readonly List<int> _t = new List<int>(32768);
            private readonly Soup _marks = new Soup();
            private readonly System.Random _rnd;
            private readonly TownPlan _p;
            private readonly float _storey, _full, _bay;
            private readonly int _bx, _bz;
            private Vector2 _bite, _bite2;
            private float _biteSize, _biteSize2;

            // the side being built
            private Quaternion _turn;
            private float _len, _other;
            private readonly List<float> _xs = new List<float>(32), _hs = new List<float>(32), _bs = new List<float>(32);

            public TownHouse(TownPlan p)
            {
                _p = p;
                _rnd = new System.Random(p.seed);
                _storey = p.kind == 1 ? 3.45f : p.kind == 2 ? 3.9f : 3.1f;
                _bay = p.kind == 0 ? 3.2f : p.kind == 1 ? 2.5f : p.kind == 2 ? 3.7f : 3.1f;
                _bx = Mathf.Max(2, Mathf.RoundToInt(p.wide / _bay));
                _bz = Mathf.Max(2, Mathf.RoundToInt(p.deep / _bay));
                _full = p.floors * _storey;
                // one corner has been hit hardest, sometimes a second place
                _bite = new Vector2(R(-0.5f, 0.5f) < 0f ? -0.5f : 0.5f, R(-0.5f, 0.5f));
                _biteSize = p.damage * _full * R(0.7f, 1.15f);
                _bite2 = new Vector2(R(-0.4f, 0.4f), R(-0.5f, 0.5f) < 0f ? -0.5f : 0.5f);
                _biteSize2 = I(3) == 0 ? 0f : p.damage * _full * R(0.25f, 0.6f);
            }

            private float R(float a, float b) => a + (b - a) * (float)_rnd.NextDouble();
            private int I(int n) => _rnd.Next(n);
            private bool Chance(float f) => _rnd.NextDouble() < f;

            public int Tris => _t.Count / 3 + _marks.t.Count / 3;

            /// <summary>How high the walls still stand over the plan, u and w in -0.5..0.5.</summary>
            private float Top(float u, float w)
            {
                float lost = 0f;
                float d = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, w), _bite) * 1.35f);
                lost += _biteSize * Mathf.SmoothStep(0f, 1f, d * 1.2f);
                float e = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, w), _bite2) * 2.2f);
                lost += _biteSize2 * e;
                return Mathf.Max(_storey * 0.7f, _full + 0.7f - lost);
            }

            private bool Broken(float u, float w) => Top(u, w) < _full + 0.4f;

            // ---------------------------------------------------------------- faces

            private Vector3 P(float x, float y, float z) => _turn * new Vector3(x, y, z - _other * 0.5f);

            private void Uv(int tile, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                var an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                Vector2 Flat(Vector3 q) => an.y >= an.x && an.y >= an.z ? new Vector2(q.x, q.z) : an.x >= an.z ? new Vector2(q.z, q.y) : new Vector2(q.x, q.y);
                Vector2 a2 = Flat(a), b2 = Flat(b), c2 = Flat(c), d2 = Flat(d);
                Vector2 lo = Vector2.Min(Vector2.Min(a2, b2), Vector2.Min(c2, d2)), hi = Vector2.Max(Vector2.Max(a2, b2), Vector2.Max(c2, d2));
                float spanX = Mathf.Max(TileMetres, hi.x - lo.x), spanY = Mathf.Max(TileMetres, hi.y - lo.y);
                // where in the tile: by the place itself, so that neighbours do not repeat one another
                float ox = Mathf.Repeat(lo.x * 0.173f + lo.y * 0.091f, 1f) * (spanX - (hi.x - lo.x)) / spanX;
                float oy = Mathf.Repeat(lo.y * 0.137f + lo.x * 0.057f, 1f) * (spanY - (hi.y - lo.y)) / spanY;
                const float Step = 1f / SheetAcross, Pad = 3f / SheetSize;
                float tx = tile % SheetAcross * Step + Pad, ty = (tile / SheetAcross + _p.depth * 2) * Step + Pad, size = Step - Pad * 2f;
                Vector2 At(Vector2 q) => new Vector2(tx + (ox + (q.x - lo.x) / spanX) * size, ty + (oy + (q.y - lo.y) / spanY) * size);
                _uv.Add(At(a2)); _uv.Add(At(b2)); _uv.Add(At(c2)); _uv.Add(At(d2));
            }

            /// <summary>Clockwise seen from outside.</summary>
            private void Quad(int tile, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 n = Vector3.Cross(c - a, d - b);
                if (n.sqrMagnitude < 1e-10f) return;
                n.Normalize();
                int k = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
                _n.Add(n); _n.Add(n); _n.Add(n); _n.Add(n);
                Uv(tile, a, b, c, d, n);
                _t.Add(k); _t.Add(k + 1); _t.Add(k + 2); _t.Add(k); _t.Add(k + 2); _t.Add(k + 3);
            }

            /// <summary>A box turned any way; without its underside unless asked.</summary>
            private void Box(int tile, Vector3 c, Vector3 size, Quaternion q, bool under = false)
            {
                Vector3 h = size * 0.5f;
                Vector3 V(float x, float y, float z) => c + q * new Vector3(x * h.x, y * h.y, z * h.z);
                Quad(tile, V(-1, -1, -1), V(-1, 1, -1), V(1, 1, -1), V(1, -1, -1));
                Quad(tile, V(1, -1, 1), V(1, 1, 1), V(-1, 1, 1), V(-1, -1, 1));
                Quad(tile, V(-1, -1, 1), V(-1, 1, 1), V(-1, 1, -1), V(-1, -1, -1));
                Quad(tile, V(1, -1, -1), V(1, 1, -1), V(1, 1, 1), V(1, -1, 1));
                Quad(tile, V(-1, 1, -1), V(-1, 1, 1), V(1, 1, 1), V(1, 1, -1));
                if (under) Quad(tile, V(-1, -1, 1), V(-1, -1, -1), V(1, -1, -1), V(1, -1, 1));
            }

            /// <summary>A bar of three faces from one point to another.</summary>
            private void Bar(int tile, float radius, params Vector3[] pts)
            {
                for (int s = 1; s < pts.Length; s++)
                {
                    Vector3 dir = (pts[s] - pts[s - 1]).normalized;
                    Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized, up = Vector3.Cross(side, dir);
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * 2.0944f, b = (i + 1) * 2.0944f;
                        Vector3 r0 = (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius, r1 = (side * Mathf.Cos(b) + up * Mathf.Sin(b)) * radius;
                        Quad(tile, pts[s - 1] + r0, pts[s - 1] + r1, pts[s] + r1, pts[s] + r0);
                    }
                }
            }

            // ---------------------------------------------------------------- the broken top of one side

            private void Profile()
            {
                _xs.Clear(); _hs.Clear(); _bs.Clear();
                float x = -_len * 0.5f;
                while (true)
                {
                    bool end = x <= -_len * 0.5f + 0.01f || x >= _len * 0.5f - 0.01f;
                    Vector3 at = P(x, 0f, 0.2f);
                    float h = Top(at.x / _p.wide, at.z / _p.deep);
                    if (h < _full + 0.4f)
                    {
                        // broken: long ragged lines, here and there a deep notch where a whole piece of wall went
                        if (!end) h += R(-0.5f, 0.4f) - (I(9) == 0 ? R(0.7f, 1.7f) : 0f);
                    }
                    else h = _full + 0.7f;
                    _xs.Add(x); _hs.Add(Mathf.Max(_storey * 0.6f, h));
                    _bs.Add(R(0.12f, 0.75f));
                    if (x >= _len * 0.5f - 0.01f) break;
                    x += R(0.55f, 1.5f);
                    if (x > _len * 0.5f - 0.6f) x = _len * 0.5f;
                }
            }

            private float H(float x, List<float> v)
            {
                int n = _xs.Count;
                if (x <= _xs[0]) return v[0];
                for (int i = 1; i < n; i++)
                    if (x <= _xs[i]) return Mathf.Lerp(v[i - 1], v[i], (x - _xs[i - 1]) / (_xs[i] - _xs[i - 1]));
                return v[n - 1];
            }

            private const int Front = 1, Back = 2, Left = 4, Right = 8, Cap = 16, Under = 32;

            private static readonly float[] s_cuts = new float[64];

            /// <summary>A piece of the wall of this side, from z0 (outward of the face if below nought) to z1 inward, cut off by the
            /// broken top: where it is cut, the brick shows in a band under the break and in the break itself.</summary>
            private void Wall(int tile, float x0, float x1, float y0, float y1, float z0, float z1, int faces)
            {
                if (x1 - x0 < 0.02f || y1 - y0 < 0.02f) return;
                int n = 0;
                s_cuts[n++] = x0;
                for (int i = 0; i < _xs.Count && n < 60; i++) if (_xs[i] > x0 + 0.03f && _xs[i] < x1 - 0.03f) s_cuts[n++] = _xs[i];
                s_cuts[n++] = x1;
                for (int k = 0; k + 1 < n; k++)
                {
                    float p = s_cuts[k], q = s_cuts[k + 1];
                    float hp = H(p, _hs), hq = H(q, _hs);
                    if (hp >= y1 && hq >= y1) { Span(tile, p, q, y0, y1, y1, false, z0, z1, faces, k == 0, k + 2 == n); continue; }
                    if (hp <= y0 && hq <= y0) continue;
                    // the break crosses the floor or the head of the piece in between: cut there
                    float a = p, b = q;
                    if (hp < y0) a = Mathf.Lerp(p, q, (y0 - hp) / (hq - hp));
                    if (hq < y0) b = Mathf.Lerp(p, q, (y0 - hp) / (hq - hp));
                    float ha = H(a, _hs), hb = H(b, _hs);
                    if ((ha - y1) * (hb - y1) < 0f)
                    {
                        float m = Mathf.Lerp(a, b, (y1 - ha) / (hb - ha));
                        Span(tile, a, m, y0, Mathf.Min(y1, ha), y1, ha < y1, z0, z1, faces, k == 0 && a == p, false);
                        Span(tile, m, b, y0, y1, Mathf.Min(y1, hb), hb < y1, z0, z1, faces, false, k + 2 == n && b == q);
                    }
                    else Span(tile, a, b, y0, Mathf.Min(y1, ha), Mathf.Min(y1, hb), ha < y1 || hb < y1, z0, z1, faces, k == 0 && a == p, k + 2 == n && b == q);
                }
            }

            private void Span(int tile, float p, float q, float y0, float tp, float tq, bool broken, float z0, float z1, int faces, bool first, bool last)
            {
                if (q - p < 0.01f || tp - y0 < 0.005f && tq - y0 < 0.005f) return;
                if ((faces & Front) != 0)
                {
                    if (broken && tile <= TSlate)
                    {
                        float mp = Mathf.Max(y0, tp - H(p, _bs)), mq = Mathf.Max(y0, tq - H(q, _bs));
                        Quad(tile, P(p, y0, z0), P(p, mp, z0), P(q, mq, z0), P(q, y0, z0));
                        Quad(TBrick, P(p, mp, z0), P(p, tp, z0), P(q, tq, z0), P(q, mq, z0));
                    }
                    else Quad(tile, P(p, y0, z0), P(p, tp, z0), P(q, tq, z0), P(q, y0, z0));
                }
                if ((faces & Back) != 0) Quad(broken ? TBrick : TDark, P(q, y0, z1), P(q, tq, z1), P(p, tp, z1), P(p, y0, z1));
                if (broken || (faces & Cap) != 0) Quad(broken ? (tile == TConcrete || tile == TBurnt ? TConcrete : TBrick) : tile, P(p, tp, z0), P(p, tp, z1), P(q, tq, z1), P(q, tq, z0));
                if ((faces & Left) != 0 && first) Quad(tile, P(p, y0, z1), P(p, tp, z1), P(p, tp, z0), P(p, y0, z0));
                if ((faces & Right) != 0 && last) Quad(tile, P(q, y0, z0), P(q, tq, z0), P(q, tq, z1), P(q, y0, z1));
                if ((faces & Under) != 0) Quad(tile, P(p, y0, z1), P(p, y0, z0), P(q, y0, z0), P(q, y0, z1));
            }

            private bool Stands(float x0, float x1, float y) => H(x0, _hs) > y + 0.15f && H(x1, _hs) > y + 0.15f && H((x0 + x1) * 0.5f, _hs) > y + 0.15f;

            // ---------------------------------------------------------------- marks from the war sheet

            /// <summary>A mark on the face of this side, cut to what still stands.</summary>
            private void Mark(int cell, float x0, float x1, float y0, float y1, float z = -0.025f, bool flip = false)
            {
                x0 = Mathf.Max(x0, -_len * 0.5f); x1 = Mathf.Min(x1, _len * 0.5f);
                if (x1 - x0 < 0.15f || y1 - y0 < 0.15f) return;
                const float Step = 1f / 8f, Pad = 1.5f / (8f * 512f);
                float u0 = cell % 8 * Step + Pad, u1 = u0 + Step - Pad * 2f, v0 = cell / 8 * Step + Pad, v1 = v0 + Step - Pad * 2f;
                if (flip) (u0, u1) = (u1, u0);
                int parts = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 0.7f));
                Vector3 n = _turn * Vector3.back;
                for (int k = 0; k < parts; k++)
                {
                    float a = Mathf.Lerp(x0, x1, k / (float)parts), b = Mathf.Lerp(x0, x1, (k + 1f) / parts);
                    float ta = Mathf.Min(y1, H(a, _hs) - 0.06f), tb = Mathf.Min(y1, H(b, _hs) - 0.06f);
                    if (ta <= y0 + 0.05f || tb <= y0 + 0.05f) continue;
                    float ua = Mathf.Lerp(u0, u1, k / (float)parts), ub = Mathf.Lerp(u0, u1, (k + 1f) / parts);
                    float va = Mathf.Lerp(v0, v1, (ta - y0) / (y1 - y0)), vb = Mathf.Lerp(v0, v1, (tb - y0) / (y1 - y0));
                    _marks.Quad(P(a, y0, z), P(a, ta, z), P(b, tb, z), P(b, y0, z), n, new Vector2(ua, v0), new Vector2(ua, va), new Vector2(ub, vb), new Vector2(ub, v0));
                }
            }

            // ---------------------------------------------------------------- the whole house

            public (Mesh body, Mesh marks) Make(string name)
            {
                for (int side = 0; side < 4; side++) Side(side);
                Inside();
                Roof();
                Foot();
                var body = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                body.SetVertices(_v);
                body.SetNormals(_n);
                body.SetUVs(0, _uv);
                body.SetTriangles(_t, 0);
                body.RecalculateTangents();
                body.RecalculateBounds();
                Mesh marks = null;
                if (_marks.v.Count > 0)
                {
                    marks = new Mesh { name = name + " marks", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                    marks.SetVertices(_marks.v);
                    marks.SetNormals(_marks.n);
                    marks.SetUVs(0, _marks.uv);
                    marks.SetTriangles(_marks.t, 0);
                    marks.RecalculateTangents();
                    marks.RecalculateBounds();
                }
                return (body, marks);
            }

            private void Side(int side)
            {
                bool alongX = side < 2;
                _turn = Quaternion.Euler(0f, side == 0 ? 0f : side == 1 ? 180f : side == 2 ? 90f : 270f, 0f);
                _len = alongX ? _p.wide : _p.deep;
                _other = alongX ? _p.deep : _p.wide;
                Profile();
                int bays = alongX ? _bx : _bz;
                float bay = _len / bays;
                var front = new System.Random(_p.seed * 31 + side / 2);
                const float T = 0.34f;
                bool near = _p.depth == 0, far = _p.depth == 2;
                int skin = _p.kind == 2 && (_p.seed & 1) == 0 ? TBrick : _p.colour;
                // side walls of a terrace were never given windows
                bool blindSide = !alongX && front.Next(3) == 0 && _p.kind != 0;
                // the kind of each column of bays, the same all the way up
                var columns = new int[bays];
                for (int i = 0; i < bays; i++) columns[i] = front.Next(10);
                // where shells came through the face
                int hi = -9, hf = -9;
                if (_p.floors > 1 && Chance(0.25f + _p.damage * 0.5f)) { hi = I(bays); hf = 1 + I(_p.floors - 1); }
                int burntColumn = Chance(0.45f) ? I(bays) : -9, burntFrom = I(Mathf.Max(1, _p.floors - 1));

                for (int i = 0; i < bays; i++)
                {
                    float c0 = -_len * 0.5f + i * bay, c1 = c0 + bay, mid = (c0 + c1) * 0.5f;
                    bool firstBay = i == 0, lastBay = i == bays - 1;
                    for (int f = 0; f < _p.floors; f++)
                    {
                        float y0 = f * _storey, y1 = f == _p.floors - 1 ? _full + 0.7f : y0 + _storey;
                        if (H(c0, _hs) <= y0 && H(c1, _hs) <= y0 && H(mid, _hs) <= y0) continue;
                        int outer = (firstBay ? Left : 0) | (lastBay ? Right : 0);
                        int back = far ? 0 : Back;
                        // the colour of a floor built later, or a ground floor painted for a shop
                        int tile = f == 0 && _p.kind == 1 && (_p.seed & 1) == 0 ? TSlate : f == 0 && _p.kind == 0 ? TConcrete : skin;
                        if (i == hi && (f == hf || f == hf + 1 && (_p.seed & 2) == 0))
                        {
                            Hole(tile, c0, c1, y0, Mathf.Min(y1, y0 + _storey), y1, T);
                            continue;
                        }
                        Opening(columns[i], f, i, out float ow, out float sill, out float head, out float shift);
                        if (blindSide || ow <= 0f)
                        {
                            Wall(tile, c0, c1, y0, y1, 0f, T, Front | back | outer);
                            continue;
                        }
                        float o0 = mid + shift - ow * 0.5f, o1 = mid + shift + ow * 0.5f, oy0 = y0 + sill, oy1 = y0 + head;
                        Wall(tile, c0, o0, y0, y1, 0f, T, Front | back | Right | (firstBay ? Left : 0));
                        Wall(tile, o1, c1, y0, y1, 0f, T, Front | back | Left | (lastBay ? Right : 0));
                        Wall(tile, o0, o1, y0, oy0, 0f, T, Front | back | (sill > 0.1f ? Cap : 0));
                        Wall(tile, o0, o1, oy1, y1, 0f, T, Front | back | Under);
                        if (!Stands(o0, o1, oy1)) continue;
                        Window(o0, o1, oy0, oy1, y0, f, i == burntColumn && f >= burntFrom && f < burntFrom + 3, i);
                    }
                }

                // what runs across the whole face
                for (int f = 1; f <= _p.floors; f++)
                {
                    float y = f * _storey;
                    if (_p.kind == 0 || _p.kind == 3) Wall(TConcrete, -_len * 0.5f, _len * 0.5f, y - 0.2f, y + 0.02f, -0.09f, 0f, Front | Cap | Under);
                    else if (_p.kind == 1 && (f == 1 || f == _p.floors)) Wall(TWhite, -_len * 0.5f, _len * 0.5f, y - 0.14f, y + 0.08f, -0.14f, 0f, Front | Cap | Under);
                }
                if (_p.kind == 2 || _p.kind == 0)
                    for (int i = 0; i <= bays; i++)
                    {
                        float x = -_len * 0.5f + i * bay, w = _p.kind == 2 ? 0.5f : 0.36f;
                        Wall(_p.kind == 2 ? TBrick : TConcrete, Mathf.Max(-_len * 0.5f, x - w * 0.5f), Mathf.Min(_len * 0.5f, x + w * 0.5f), 0f, _full + 0.3f, _p.kind == 2 ? -0.14f : -0.04f, 0f, Front | Left | Right);
                    }
                // parapet coping along what is whole
                if (_p.kind != 1) Wall(TConcrete, -_len * 0.5f, _len * 0.5f, _full + 0.66f, _full + 0.76f, -0.07f, T, Front | Under);

                // the wear: dirt at the foot, render fallen to the brick, runs, bullet holes
                for (float x = -_len * 0.5f; x < _len * 0.5f - 0.5f; x += R(2f, 4.5f))
                    if (!far && Chance(0.75f)) Mark(WarArt.Damp, x, x + R(2f, 4f), -0.05f, R(0.9f, 2.6f), -0.025f, Chance(0.5f));
                int falls = far ? 0 : _p.kind == 2 ? 0 : (int)(_len * _p.floors * R(0.03f, 0.075f));
                for (int k = 0; k < falls; k++)
                {
                    float s = R(0.8f, 2.6f), x = R(-_len * 0.5f, _len * 0.5f), y = R(0.4f, _full);
                    Mark(WarArt.Plaster + I(4), x - s * 0.5f, x + s * 0.5f, y - s * 0.4f, y + s * 0.4f, -0.028f, Chance(0.5f));
                }
                int runs = far ? 1 : (int)(_len * 0.3f);
                for (int k = 0; k < runs; k++)
                {
                    float x = R(-_len * 0.5f, _len * 0.5f - 0.8f), top = H(x, _hs) - 0.05f, h = R(1.6f, 4f);
                    Mark(I(3) == 0 ? WarArt.Black : WarArt.Runs, x, x + R(0.7f, 1.7f), top - h, top, -0.03f, Chance(0.5f));
                }
                if (near)
                    for (int k = I(4); k >= 0; k--)
                    {
                        float s = R(1.2f, 2.4f), x = R(-_len * 0.5f, _len * 0.5f - s), y = R(0.3f, Mathf.Max(0.5f, _full - s));
                        Mark(WarArt.Holes + I(2), x, x + s, y, y + s, -0.032f, Chance(0.5f));
                    }
                // a pipe down the face, a piece missing
                if (!far && Chance(0.7f))
                {
                    float x = (Chance(0.5f) ? -1f : 1f) * (_len * 0.5f - R(0.3f, 0.7f));
                    int gap = I(_p.floors + 2);
                    for (int f = 0; f < _p.floors; f++)
                        if (f != gap && Stands(x - 0.05f, x + 0.05f, (f + 1) * _storey)) Box(TRust, P(x + (f == gap + 1 ? 0.12f : 0f), (f + 0.5f) * _storey, -0.13f), new Vector3(0.1f, _storey + 0.02f, 0.1f), _turn * Quaternion.Euler(0f, 0f, f == gap + 1 ? 4f : 0f));
                }
            }

            /// <summary>The opening of a bay: width nought for a blind wall.</summary>
            private void Opening(int column, int f, int i, out float wide, out float sill, out float head, out float shift)
            {
                shift = 0f;
                wide = 0f; sill = 0.9f; head = 2.35f;
                switch (_p.kind)
                {
                    case 0:     // flats: windows, balcony doors, a small window to a kitchen, a stair column
                        if (column < 4) { wide = 1.55f; sill = 0.9f; head = 2.35f; }
                        else if (column < 7) { wide = f == 0 ? 1.2f : 2.3f; sill = f == 0 ? 0.9f : 0.04f; head = 2.4f; }
                        else if (column < 9) { wide = 0.85f; sill = 1.3f; head = 2.25f; shift = column == 7 ? -0.6f : 0.6f; }
                        else { wide = 0.6f; sill = 0.35f; head = 1.5f; }
                        if (f == 0 && column < 3 && (i & 1) == 0) { wide = 1.25f; sill = 0.04f; head = 2.5f; }
                        break;
                    case 1:     // old house: tall narrow windows, doors and shop windows below
                        if (f == 0) { if (column < 3) { wide = 1.2f; sill = 0.04f; head = 2.75f; } else if (column < 8) { wide = 1.75f; sill = 0.5f; head = 2.7f; } }
                        else if (column < 9) { wide = 0.98f; sill = 0.75f; head = f == _p.floors - 1 ? 2.3f : 2.7f; }
                        break;
                    case 2:     // works: wide windows high up, gates below
                        if (f == 0) { if (column < 3) { wide = 2.7f; sill = 0.04f; head = 3.1f; } else if (column < 8) { wide = 2.1f; sill = 1.3f; head = 3f; } }
                        else if (column < 9) { wide = 2.1f; sill = 1f; head = 2.9f; }
                        break;
                    default:    // offices: long windows between thin columns, shop fronts below
                        wide = _bay - 0.45f;
                        if (f == 0) { sill = 0.04f; head = 2.7f; }
                        else { sill = 1.05f; head = 2.55f; }
                        if (column == 9 && f > 0) wide = 0f;
                        break;
                }
                wide = Mathf.Min(wide, _len / Mathf.Max(1, Mathf.RoundToInt(_len / _bay)) - 0.4f);
            }

            /// <summary>What is left in one opening.</summary>
            private void Window(float x0, float x1, float y0, float y1, float floor, int f, bool burnt, int i)
            {
                bool near = _p.depth == 0, far = _p.depth == 2;
                float w = x1 - x0, h = y1 - y0, mid = (x0 + x1) * 0.5f;
                const float T = 0.34f;
                if (burnt)
                {
                    Mark(WarArt.Soot + I(4), mid - w * R(0.75f, 1.1f), mid + w * R(0.75f, 1.1f), y1 - 0.35f, y1 + R(1.3f, 3.1f), -0.034f, Chance(0.5f));
                    Mark(WarArt.Black, x0 - 0.35f, x1 + 0.35f, y0 - 0.3f, y1 + 0.5f, -0.031f);
                }
                else if (Chance(0.13f)) Mark(WarArt.Soot + I(4), mid - w * 0.7f, mid + w * 0.7f, y1 - 0.3f, y1 + R(0.8f, 1.9f), -0.034f, Chance(0.5f));
                bool door = y0 - floor < 0.1f;
                // a long window has posts in it, or it reads as a black bar from far off
                if (w > 1.9f && _p.kind == 3)
                    for (int k = 1, posts = Mathf.CeilToInt(w / 1.1f); k < posts; k++)
                        if (Chance(0.8f)) Quad(burnt ? TBurnt : TWhite, P(x0 + w * k / posts - 0.07f, y0, 0.06f), P(x0 + w * k / posts - 0.07f, y1, 0.06f), P(x0 + w * k / posts + 0.07f, y1, 0.06f), P(x0 + w * k / posts + 0.07f, y0, 0.06f));
                // the sill and the stone over the head
                if (!door && !far)
                {
                    Wall(TConcrete, x0 - 0.1f, x1 + 0.1f, y0 - 0.1f, y0, -0.1f, 0.02f, Front | Cap | Under | Left | Right);
                    if (_p.kind == 1 || _p.kind == 2) Wall(_p.kind == 2 ? TConcrete : TWhite, x0 - 0.16f, x1 + 0.16f, y1, y1 + 0.2f, -0.06f, 0f, Front | Cap | Under);
                    if (Chance(0.4f)) Mark(WarArt.Runs, x0, x1, y0 - R(0.8f, 1.8f), y0 - 0.1f, -0.035f, Chance(0.5f));
                }
                float roll = R(0f, 1f);
                // the old frames: white, green or brown paint
                int paint = (_p.seed + (_p.kind == 0 ? 0 : i)) % 3 == 0 ? TWhite : (_p.seed % 3 == 1 ? TWood : TTeal);
                if (burnt) paint = TBurnt;
                void Plank(int tile, float x, float y, float bw, float bh, float z, float roll2 = 0f)
                {
                    var turned = _turn * Quaternion.Euler(0f, 0f, roll2);
                    if (near) { Box(tile, P(x, y, z), new Vector3(bw, bh, 0.05f), turned); return; }
                    Vector3 c = P(x, y, z - 0.025f), a = turned * new Vector3(bw * 0.5f, 0f, 0f), b = turned * new Vector3(0f, bh * 0.5f, 0f);
                    Quad(tile, c - a - b, c - a + b, c + a + b, c + a - b);
                }
                if (roll < 0.34f && !far)
                {
                    // frame and bars left, some glass in them
                    const float Z = 0.16f;
                    Plank(paint, x0 + 0.04f, y0 + h * 0.5f, 0.08f, h, Z);
                    Plank(paint, x1 - 0.04f, y0 + h * 0.5f, 0.08f, h, Z);
                    Plank(paint, mid, y1 - 0.04f, w, 0.08f, Z);
                    if (!door) Plank(paint, mid, y0 + 0.04f, w, 0.08f, Z);
                    int lights = w > 1.7f ? 3 : w > 0.8f ? 2 : 1;
                    for (int k = 1; k < lights; k++) Plank(paint, x0 + w * k / lights, y0 + h * 0.5f, 0.06f, h, Z);
                    Plank(paint, mid, y0 + h * 0.68f, w, 0.05f, Z);
                    for (int k = 0; k < lights; k++)
                    {
                        float a = x0 + w * k / lights + 0.05f, b = x0 + w * (k + 1f) / lights - 0.05f;
                        if (Chance(0.45f)) Quad(TGlass, P(a, y0 + 0.06f, Z + 0.02f), P(a, y0 + h * 0.66f, Z + 0.02f), P(b, y0 + h * 0.66f, Z + 0.02f), P(b, y0 + 0.06f, Z + 0.02f));
                        if (Chance(0.55f)) Quad(TGlass, P(a, y0 + h * 0.71f, Z + 0.02f), P(a, y1 - 0.06f, Z + 0.02f), P(b, y1 - 0.06f, Z + 0.02f), P(b, y0 + h * 0.71f, Z + 0.02f));
                    }
                }
                else if (roll < 0.43f && !far)
                {
                    // boarded up, or a sheet of iron nailed over it
                    if (Chance(0.6f))
                        for (float y = y0 + 0.16f; y < y1 - 0.1f; y += R(0.27f, 0.42f)) Plank(TWood, mid + R(-0.08f, 0.08f), y, w * R(0.9f, 1.12f), R(0.18f, 0.26f), -0.02f, R(-5f, 5f));
                    else Plank(TRust, mid, y0 + h * R(0.4f, 0.55f), w * 1.05f, h * R(0.65f, 1.02f), -0.02f, R(-3f, 3f));
                }
                else if (roll < 0.5f && !far)
                {
                    // one wing of the frame hanging by a hinge
                    float a = R(14f, 55f) * (Chance(0.5f) ? 1f : -1f);
                    var q = _turn * Quaternion.Euler(0f, 0f, a);
                    var c = P(mid - Mathf.Sign(a) * w * 0.2f, y0 + h * 0.35f, -0.04f);
                    foreach (int k in new[] { -1, 1 })
                    {
                        Box(paint, c + q * new Vector3(k * w * 0.22f, 0f, 0f), new Vector3(0.06f, h * 0.8f, 0.04f), q);
                        Box(paint, c + q * new Vector3(0f, k * h * 0.4f, 0f), new Vector3(w * 0.46f, 0.06f, 0.04f), q);
                    }
                }
                else if (roll < 0.56f && !far && !door)
                {
                    // a curtain nobody took in, torn and blown out
                    int cloth = Chance(0.5f) ? TSalmon : Chance(0.5f) ? TTeal : TWhite;
                    float from = Chance(0.5f) ? x0 : x1 - w * 0.45f, out_ = Chance(0.45f) ? R(-0.45f, -0.1f) : 0.1f;
                    const int Folds = 5;
                    float hem = y0 + R(-0.6f, 0.5f);
                    Vector3 lastT = default, lastB = default;
                    for (int k = 0; k <= Folds; k++)
                    {
                        float u = from + k * w * 0.45f / Folds, fold = (k & 1) == 0 ? 0f : 0.08f;
                        Vector3 top = P(u, y1, 0.1f + fold), bottom = P(u + R(-0.05f, 0.05f) + (out_ < 0f ? 0.3f : 0f), hem + R(-0.3f, 0.2f), out_ + fold);
                        if (k > 0) { Quad(cloth, lastB, lastT, top, bottom); Quad(cloth, bottom, top, lastT, lastB); }
                        lastT = top; lastB = bottom;
                    }
                }
                // a balcony: its slab, the rail or the panel, some tipped where a fixing went
                if (_p.kind == 0 && door && f > 0)
                {
                    float tip = Chance(0.2f) ? R(18f, 55f) : 0f;
                    var q = _turn * Quaternion.Euler(-tip, 0f, tip > 0f ? R(-8f, 8f) : 0f);
                    var root = P(mid, floor - 0.02f, 0f);
                    float bw = w + 0.55f, reach = 1.05f;
                    Box(TConcrete, root + q * new Vector3(0f, -0.07f, -reach * 0.5f), new Vector3(bw, 0.16f, reach), q, true);
                    int rail = (_p.seed + i) % 3;
                    if (rail == 0)
                    {
                        int panel = Chance(0.5f) ? _p.colour : Chance(0.5f) ? TRust : TTeal;
                        if (Chance(0.75f)) Box(panel, root + q * new Vector3(0f, 0.52f, -reach + 0.04f), new Vector3(bw, 0.95f, 0.07f), q, true);
                        Box(panel, root + q * new Vector3(-bw * 0.5f + 0.03f, 0.52f, -reach * 0.5f), new Vector3(0.06f, 0.95f, reach), q);
                    }
                    else if (!far)
                    {
                        for (float x = -bw * 0.5f + 0.05f; x <= bw * 0.5f; x += near ? 0.24f : 0.55f)
                        {
                            if (I(7) == 0) continue;
                            var foot = root + q * new Vector3(x, 0f, -reach + 0.04f);
                            Bar(TRust, 0.016f, foot, foot + q * new Vector3(R(-0.06f, 0.06f), 0.95f, R(-0.14f, 0.04f)));
                        }
                        Bar(TRust, 0.028f, root + q * new Vector3(-bw * 0.5f, 0.97f, -reach + 0.02f), root + q * new Vector3(R(-0.3f, 0.3f), 0.95f + R(-0.2f, 0.05f), -reach - R(0f, 0.15f)), root + q * new Vector3(bw * 0.5f, 0.96f, -reach + 0.02f));
                    }
                    Mark(WarArt.Black, mid - bw * 0.55f, mid + bw * 0.55f, floor - 0.9f, floor - 0.1f, -0.033f);
                }
                // a cooler on the wall under the window
                else if (near && !door && f > 0 && Chance(0.13f))
                {
                    var q = _turn * Quaternion.Euler(0f, 0f, Chance(0.3f) ? R(10f, 40f) : 0f);
                    Box(TWhite, P(mid + R(-0.3f, 0.3f), y0 - 0.42f, -0.16f), new Vector3(0.75f, 0.5f, 0.28f), q, true);
                }
            }

            /// <summary>A shell came through: a ragged hole with the brick round its edge.</summary>
            private void Hole(int tile, float x0, float x1, float y0, float y1, float cellTop, float thick)
            {
                if (!Stands(x0, x1, y1)) { Wall(tile, x0, x1, y0, Mathf.Min(y1, y0 + 0.7f), 0f, thick, Front | Back); return; }
                if (cellTop > y1) Wall(tile, x0, x1, y1, cellTop, 0f, thick, Front | Back);
                const int N = 16;
                var outer = new Vector2[N];
                var inner = new Vector2[N];
                var mid = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
                float hx = (x1 - x0) * 0.5f, hy = (y1 - y0) * 0.5f;
                float reach = R(0.6f, 0.92f);
                for (int k = 0; k < N; k++)
                {
                    // round the cell's edge, a quarter of the points to a side
                    float s = (k % 4) / 4f * 2f - 1f;
                    Vector2 o = k / 4 == 0 ? new Vector2(-1f, s) : k / 4 == 1 ? new Vector2(s, 1f) : k / 4 == 2 ? new Vector2(1f, -s) : new Vector2(-s, -1f);
                    outer[k] = mid + new Vector2(o.x * hx, o.y * hy);
                    float r = Mathf.Clamp(reach + R(-0.28f, 0.2f), 0.3f, 0.95f);
                    var d = o.normalized;
                    inner[k] = mid + new Vector2(d.x * hx * r * 1.1f, d.y * hy * r);
                    inner[k].y = Mathf.Max(inner[k].y, y0 + 0.02f);
                }
                for (int k = 0; k < N; k++)
                {
                    int j = (k + 1) % N;
                    Vector2 a = outer[k], b = outer[j], c = inner[j], d = inner[k];
                    var ring = new Vector2((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f);
                    Vector2 da = Vector2.Lerp(d, a, 0.28f), cb = Vector2.Lerp(c, b, 0.28f);
                    Quad(tile, P(a.x, a.y, 0f), P(b.x, b.y, 0f), P(cb.x, cb.y, 0f), P(da.x, da.y, 0f));
                    Quad(TBrick, P(da.x, da.y, 0f), P(cb.x, cb.y, 0f), P(c.x, c.y, 0.05f), P(d.x, d.y, 0.05f));
                    Quad(TBrick, P(d.x, d.y, 0.05f), P(c.x, c.y, 0.05f), P(c.x, c.y, thick), P(d.x, d.y, thick));
                    if (k % 5 == 0)
                    {
                        var p0 = P(d.x, d.y, thick * 0.5f);
                        var p1 = P(Mathf.Lerp(d.x, mid.x, R(0.2f, 0.6f)), d.y - R(0f, 0.5f), R(-0.2f, 0.2f));
                        Bar(TRust, 0.018f, p0, p1, p1 + new Vector3(R(-0.2f, 0.2f), -R(0.1f, 0.5f), R(-0.2f, 0.2f)));
                    }
                }
                Mark(WarArt.Black, x0 - 0.7f, x1 + 0.7f, y0 - 0.5f, y1 + 0.9f, -0.03f);
            }

            // ---------------------------------------------------------------- floors, rooms, stairs

            private void Inside()
            {
                const float T = 0.34f;
                float cw = (_p.wide - 2f * T) / _bx, cd = (_p.deep - 2f * T) / _bz;
                bool far = _p.depth == 2;
                for (int i = 0; i < _bx; i++)
                    for (int j = 0; j < _bz; j++)
                    {
                        float u = (i + 0.5f) / _bx - 0.5f, w = (j + 0.5f) / _bz - 0.5f;
                        float x = u * (_p.wide - 2f * T), z = w * (_p.deep - 2f * T);
                        float top = Top(u, w);
                        bool rim = i == 0 || j == 0 || i == _bx - 1 || j == _bz - 1;
                        for (int f = 0; f < _p.floors; f++)
                        {
                            float y = f * _storey;
                            if (top < y + 0.6f) break;
                            bool open = top < y + _storey + 0.3f || Top(u * 1.6f, w * 1.6f) < y + _storey;    // to the sky or the torn side
                            // the floor
                            if (f > 0)
                            {
                                if (open && Chance(0.3f))
                                {
                                    // fallen in on one side: it hangs
                                    var q = Quaternion.Euler(R(-38f, 38f), 0f, R(-38f, 38f));
                                    Box(TConcrete, new Vector3(x, y - 0.7f, z), new Vector3(cw * R(0.6f, 0.95f), 0.22f, cd * R(0.6f, 0.95f)), q, true);
                                    Rebar(new Vector3(x, y - 0.15f, z), 3, cw * 0.45f);
                                }
                                else
                                {
                                    Box(TConcrete, new Vector3(x, y - 0.11f, z), new Vector3(cw + 0.03f, 0.2f, cd + 0.03f), Quaternion.identity);
                                    if (open && !far && Chance(0.5f)) Rebar(new Vector3(x, y - 0.1f, z), 3, cw * 0.55f);
                                }
                            }
                            if (!rim && !open) continue;
                            if (!open)
                            {
                                // a room behind its windows: dark, one now and then showing its paint
                                int wall = Chance(0.2f) ? (Chance(0.5f) ? TTeal : TSand) : TDark;
                                float low = y + 0.1f, high = y + _storey - 0.1f;
                                void Across(float at, float from, float to) => Quad(wall, new Vector3(from, low, at), new Vector3(from, high, at), new Vector3(to, high, at), new Vector3(to, low, at));
                                void Along(float at, float from, float to) => Quad(wall, new Vector3(at, low, from), new Vector3(at, high, from), new Vector3(at, high, to), new Vector3(at, low, to));
                                if (i == 0) Along(x + cw * 0.32f, z + cd * 0.5f, z - cd * 0.5f);
                                if (i == _bx - 1) Along(x - cw * 0.32f, z - cd * 0.5f, z + cd * 0.5f);
                                if (j == 0) Across(z + cd * 0.32f, x - cw * 0.5f, x + cw * 0.5f);
                                if (j == _bz - 1) Across(z - cd * 0.32f, x + cw * 0.5f, x - cw * 0.5f);
                            }
                            else
                            {
                                // a room torn open: its walls in the colours somebody chose, broken off
                                int colour = I(6) == 0 ? TDark : I(5) == 0 ? TTeal : I(4) == 0 ? TSalmon : I(3) == 0 ? TSand : I(2) == 0 ? TWhite : TGreen;
                                float high = Mathf.Min(_storey - 0.22f, top - y) * (Chance(0.45f) ? R(0.3f, 0.9f) : 1f);
                                if (Chance(0.7f) && high > 0.4f)
                                {
                                    Box(colour, new Vector3(x, y + high * 0.5f, z - cd * 0.5f + 0.07f), new Vector3(cw * R(0.6f, 1f), high, 0.14f), Quaternion.identity);
                                    if (!far && Chance(0.6f)) Box(TBurnt, new Vector3(x + R(-0.6f, 0.6f), y + 0.4f, z + R(-0.5f, 0.5f)), new Vector3(R(0.5f, 1.3f), R(0.4f, 0.9f), R(0.4f, 0.7f)), Quaternion.Euler(R(-12f, 12f), R(0f, 90f), R(-12f, 12f)));
                                }
                                if (Chance(0.6f) && high > 0.4f) Box(colour, new Vector3(x - cw * 0.5f + 0.07f, y + high * 0.4f, z), new Vector3(0.14f, high * 0.8f, cd * R(0.5f, 1f)), Quaternion.identity);
                                // what slid down and lies on the floor
                                if (!far)
                                    for (int k = I(4); k > 0; k--)
                                        Box(I(3) == 0 ? TBrick : TConcrete, new Vector3(x + R(-0.4f, 0.4f) * cw, y + R(0.02f, 0.2f), z + R(-0.4f, 0.4f) * cd), new Vector3(R(0.3f, 1.4f), R(0.1f, 0.35f), R(0.3f, 1f)), Quaternion.Euler(R(-20f, 20f), R(0f, 180f), R(-20f, 20f)));
                            }
                        }
                    }
                // a stair core that stands when the rest is gone
                {
                    float x = R(-0.25f, 0.25f) * _p.wide, z = R(-0.2f, 0.2f) * _p.deep;
                    float high = Mathf.Min(_full + 0.9f, Mathf.Max(_storey * 1.2f, Top(x / _p.wide, z / _p.deep) + R(-0.4f, 1.6f)));
                    Box(TDark, new Vector3(x, high * 0.5f, z), new Vector3(2.4f, high, 0.22f), Quaternion.identity);
                    Box(TConcrete, new Vector3(x - 1.3f, high * 0.45f, z - 0.9f), new Vector3(0.22f, high * 0.9f, 2f), Quaternion.identity);
                    if (!far)
                        for (int f = 0; f < _p.floors && (f + 1) * _storey < high; f++)
                        {
                            float dir = f % 2 == 0 ? 1f : -1f;
                            for (int k = 0; k < 10; k++)
                                Box(TConcrete, new Vector3(x + dir * (-1.05f + k * 0.23f), f * _storey + (k + 0.5f) * _storey / 10f, z - 0.75f), new Vector3(0.27f, 0.18f, 1.1f), Quaternion.identity, true);
                        }
                }
            }

            private void Rebar(Vector3 at, int count, float reach)
            {
                for (int k = 0; k < count; k++)
                {
                    float a = R(0f, 6.283f);
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var p0 = at + dir * reach * R(0.7f, 1f);
                    var p1 = p0 + dir * R(0.25f, 0.7f) + Vector3.up * R(-0.2f, 0.1f);
                    Bar(TRust, 0.02f, p0, p1, p1 + dir * R(0f, 0.3f) + Vector3.down * R(0.15f, 0.8f));
                }
            }

            // ---------------------------------------------------------------- roof and foot

            private void Roof()
            {
                const float T = 0.34f;
                bool far = _p.depth == 2;
                float cw = (_p.wide - 2f * T) / _bx, cd = (_p.deep - 2f * T) / _bz;
                if (_p.kind == 1)
                {
                    // a pitched roof, part of it down to the rafters, part gone
                    float rise = Mathf.Min(2.6f, _p.deep * 0.28f), half = _p.deep * 0.5f;
                    int slices = _bx * 2;
                    for (int i = 0; i < slices; i++)
                    {
                        float x0 = -_p.wide * 0.5f + _p.wide * i / slices, x1 = -_p.wide * 0.5f + _p.wide * (i + 1) / slices;
                        float u = (x0 + x1) * 0.5f / _p.wide;
                        float top = Mathf.Min(Top(u, -0.5f), Top(u, 0.5f));
                        if (top < _full - 1.2f) continue;
                        bool tiles = top > _full + 0.35f && !Chance(0.18f);
                        foreach (int s in new[] { -1, 1 })
                        {
                            Vector3 e0 = new Vector3(x0, _full + 0.3f, s * (half + 0.25f)), r0 = new Vector3(x0, _full + 0.3f + rise, 0f);
                            Vector3 e1 = new Vector3(x1, _full + 0.3f, s * (half + 0.25f)), r1 = new Vector3(x1, _full + 0.3f + rise, 0f);
                            if (tiles)
                            {
                                if (s < 0) { Quad(TRoof, e0, r0, r1, e1); Quad(TWood, e1, r1, r0, e0); }
                                else { Quad(TRoof, e1, r1, r0, e0); Quad(TWood, e0, r0, r1, e1); }
                            }
                            else if (!far)
                            {
                                Bar(TWood, 0.07f, e0, r0);
                                for (int k = 1; k < 4; k++) if (!Chance(0.4f)) Bar(TWood, 0.035f, Vector3.Lerp(e0, r0, k / 4f), Vector3.Lerp(e1, r1, k / 4f) + Vector3.down * R(0f, 0.4f));
                            }
                        }
                    }
                    foreach (int end in new[] { -1, 1 })
                    {
                        if (Top(end * 0.5f, 0f) < _full + 0.2f) continue;
                        var x = end * (_p.wide * 0.5f - 0.02f);
                        Vector3 a = new Vector3(x, _full + 0.3f, -half), b = new Vector3(x, _full + 0.3f + rise, 0f), c = new Vector3(x, _full + 0.3f, half);
                        if (end < 0) Quad(_p.colour, c, b, b, a); else Quad(_p.colour, a, b, b, c);
                    }
                }
                else
                    for (int i = 0; i < _bx; i++)
                        for (int j = 0; j < _bz; j++)
                        {
                            float u = (i + 0.5f) / _bx - 0.5f, w = (j + 0.5f) / _bz - 0.5f;
                            if (Top(u, w) < _full + 0.3f || Chance(_p.damage * 0.12f)) continue;
                            Box(TConcrete, new Vector3(u * (_p.wide - 2f * T), _full - 0.08f, w * (_p.deep - 2f * T)), new Vector3(cw + 0.03f, 0.2f, cd + 0.03f), Quaternion.identity);
                        }
                // what stands on top
                for (int k = 2 + I(4); k > 0; k--)
                {
                    float u = R(-0.38f, 0.38f), w = R(-0.3f, 0.3f);
                    if (Top(u, w) < _full + 0.3f) continue;
                    var at = new Vector3(u * _p.wide, _full, w * _p.deep);
                    switch (I(_p.kind == 1 ? 2 : 5))
                    {
                        case 0:
                            Box(TBrick, at + Vector3.up * 1.1f, new Vector3(0.7f, 2.2f, 0.5f), Quaternion.identity);
                            Box(TConcrete, at + Vector3.up * 2.26f, new Vector3(0.85f, 0.14f, 0.65f), Quaternion.identity);
                            break;
                        case 1:
                            var lean = Quaternion.Euler(R(-9f, 9f), 0f, R(-9f, 9f));
                            Bar(TRust, 0.035f, at, at + lean * Vector3.up * R(2f, 3.8f));
                            for (int r = 0; r < 3; r++) Bar(TRust, 0.02f, at + lean * new Vector3(-0.6f, 2.1f + r * 0.3f, 0f), at + lean * new Vector3(0.6f, 2.1f + r * 0.3f + R(-0.2f, 0.2f), 0f));
                            break;
                        case 2:
                            Box(_p.colour, at + Vector3.up * 1.25f, new Vector3(2.6f, 2.5f, 2.2f), Quaternion.identity);
                            Box(TDark, at + new Vector3(0f, 0.95f, -1.11f), new Vector3(0.9f, 1.9f, 0.04f), Quaternion.identity);
                            break;
                        case 3:     // a water tank on legs
                            foreach (int lx in new[] { -1, 1 })
                                foreach (int lz in new[] { -1, 1 }) Bar(TRust, 0.05f, at + new Vector3(lx * 0.7f, 0f, lz * 0.6f), at + new Vector3(lx * 0.6f, 1.1f, lz * 0.5f));
                            for (int s = 0; s < 8; s++)
                            {
                                float a0 = s * 0.7854f, a1 = (s + 1) * 0.7854f;
                                Vector3 p0 = at + new Vector3(Mathf.Cos(a0) * 0.85f, 1.1f, Mathf.Sin(a0) * 0.85f), p1 = at + new Vector3(Mathf.Cos(a1) * 0.85f, 1.1f, Mathf.Sin(a1) * 0.85f);
                                Quad(TRust, p1, p1 + Vector3.up * 1.5f, p0 + Vector3.up * 1.5f, p0);
                                Quad(TRust, p0 + Vector3.up * 1.5f, p1 + Vector3.up * 1.5f, at + Vector3.up * 2.95f, at + Vector3.up * 2.95f);
                            }
                            break;
                        default:
                            Box(TWhite, at + Vector3.up * 0.3f, new Vector3(R(0.8f, 1.6f), 0.6f, R(0.6f, 1.1f)), Quaternion.Euler(0f, R(0f, 90f), 0f));
                            break;
                    }
                }
            }

            /// <summary>What came down lies against the foot: a slope of broken stuff where the house is torn, loose pieces round the
            /// rest.</summary>
            private void Foot()
            {
                bool far = _p.depth == 2;
                for (int side = 0; side < 4; side++)
                {
                    bool alongX = side < 2;
                    _turn = Quaternion.Euler(0f, side == 0 ? 0f : side == 1 ? 180f : side == 2 ? 90f : 270f, 0f);
                    _len = alongX ? _p.wide : _p.deep;
                    _other = alongX ? _p.deep : _p.wide;
                    int n = Mathf.Max(3, Mathf.RoundToInt(_len / 1.3f));
                    var height = new float[n + 1];
                    var reach = new float[n + 1];
                    for (int i = 0; i <= n; i++)
                    {
                        Vector3 at = P(-_len * 0.5f + _len * i / n, 0f, 0.3f);
                        float lost = _full + 0.7f - Top(at.x / _p.wide, at.z / _p.deep);
                        height[i] = 0.12f + Mathf.Clamp(lost * 0.28f, 0f, 2.6f) * R(0.6f, 1.25f);
                        reach[i] = 0.5f + height[i] * R(1.2f, 2f);
                    }
                    // the slope: three rows from the wall out
                    for (int i = 0; i < n; i++)
                    {
                        float x0 = -_len * 0.5f + _len * i / n, x1 = -_len * 0.5f + _len * (i + 1) / n;
                        Vector3 a0 = P(x0, height[i], 0.05f), a1 = P(x1, height[i + 1], 0.05f);
                        Vector3 m0 = P(x0 + R(-0.2f, 0.2f), height[i] * R(0.45f, 0.75f), -reach[i] * 0.45f), m1 = P(x1, height[i + 1] * R(0.45f, 0.75f), -reach[i + 1] * 0.45f);
                        Vector3 b0 = P(x0, -0.1f, -reach[i]), b1 = P(x1, -0.1f, -reach[i + 1]);
                        int t = I(3) == 0 ? TBrick : TConcrete;
                        Quad(t, m0, a0, a1, m1);
                        Quad(I(3) == 0 ? TBrick : TConcrete, b0, m0, m1, b1);
                    }
                    int pieces = (int)(_len * (far ? 0.7f : _p.depth == 1 ? 1.6f : 2.4f));
                    for (int k = 0; k < pieces; k++)
                    {
                        float t = R(0f, 1f), o = R(0f, 1f);
                        int i = Mathf.Min(n - 1, (int)(t * n));
                        float h = height[i] * (1f - o), x = (t - 0.5f) * _len;
                        float s = R(0.15f, 0.55f) * (I(8) == 0 ? 2.6f : 1f) * (1f - 0.4f * o);
                        Box(I(5) == 0 ? TBrick : I(9) == 0 ? _p.colour : I(12) == 0 ? TRust : TConcrete, P(x, h * 0.8f + s * 0.1f, -reach[i] * o * 1.1f),
                            new Vector3(s * R(1f, 2.2f), s * R(0.25f, 0.6f), s), _turn * Quaternion.Euler(R(-35f, 35f), R(0f, 180f), R(-35f, 35f)), true);
                        if (!far && I(9) == 0)
                        {
                            var p0 = P(x, h * 0.8f, -reach[i] * o);
                            Bar(TRust, 0.018f, p0, p0 + new Vector3(R(-0.4f, 0.4f), R(0.3f, 0.9f), R(-0.4f, 0.4f)), p0 + new Vector3(R(-0.8f, 0.8f), R(0.2f, 0.8f), R(-0.8f, 0.8f)));
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ the town

        private static TownPlan Plan(int kind, float wide, float deep, int floors, int depth, float damage) =>
            new TownPlan { kind = kind, wide = wide, deep = deep, floors = floors, depth = depth, damage = damage };

        /// <summary>The houses of the three belts; the first six are near, the next seven in the middle, the rest far.</summary>
        private static TownPlan[] TownPlans(string map)
        {
            var plans = new[]
            {
                Plan(0, 15f, 10f, 5, 0, 0.4f), Plan(1, 11f, 9f, 3, 0, 0.35f), Plan(3, 13f, 10f, 4, 0, 0.55f),
                Plan(2, 19f, 11f, 2, 0, 0.3f), Plan(1, 8f, 8f, 2, 0, 0.55f), Plan(0, 17f, 10f, 4, 0, 0.75f),

                Plan(0, 18f, 11f, 6, 1, 0.3f), Plan(0, 12f, 12f, 8, 1, 0.45f), Plan(3, 16f, 10f, 5, 1, 0.35f),
                Plan(1, 14f, 9f, 3, 1, 0.45f), Plan(2, 22f, 12f, 3, 1, 0.25f), Plan(1, 10f, 9f, 4, 1, 0.2f), Plan(0, 16f, 10f, 5, 1, 0.7f),

                Plan(0, 14f, 12f, 9, 2, 0.3f), Plan(0, 22f, 11f, 7, 2, 0.5f), Plan(3, 18f, 12f, 7, 2, 0.25f),
                Plan(1, 20f, 10f, 4, 2, 0.3f), Plan(0, 10f, 10f, 12, 2, 0.35f), Plan(3, 24f, 12f, 5, 2, 0.6f),
            };
            // each map its own mix of colours: no two neighbours of the list alike
            int[] colours = { TOchre, TGrey, TWhite, TSalmon, TGreen, TSlate };
            int from = WallBreach.StableHash(map + " town") % 6;
            if (from < 0) from += 6;
            for (int i = 0; i < plans.Length; i++)
            {
                plans[i].colour = colours[(from + i * (i % 2 == 0 ? 1 : 5) + i / 6) % 6];
                plans[i].seed = 5300 + i * 97 + from * 13;
            }
            return plans;
        }

        private static Material TownMarks(Scene_ map)
        {
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.blastCrater == null) return null;
            WarArt.Begin();
            var m = new Material(lib.blastCrater) { name = "LR2 town marks", hideFlags = HideFlags.DontSave, enableInstancing = true };
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.92f));
            m.SetFloat("_Smoothness", 0.08f);
            if (m.HasProperty("_DrawOrder")) m.SetInt("_DrawOrder", -2);
            if (m.HasProperty("_DecalMeshBiasType")) m.SetFloat("_DecalMeshBiasType", 1f);
            if (m.HasProperty("_DecalMeshViewBias")) m.SetFloat("_DecalMeshViewBias", 0.02f);
            m.renderQueue = 1998;
            map.owned.Add(m);
            return m;
        }

        /// <summary>Waits for the two sheets, a frame at a time, and puts them on.</summary>
        private static void TownPictures(Scene_ map, TownSheet sheet, System.Action then)
        {
            bool war = sheet.marks == null || WarArt.Ready();
            if (!sheet.Ready(map) || !war) { map.later.Add(() => TownPictures(map, sheet, then)); return; }
            if (sheet.marks != null)
            {
                sheet.marks.SetTexture("_BaseColorMap", WarArt.Colour);
                sheet.marks.SetTexture("_NormalMap", WarArt.Normal);
            }
            then();
        }

        /// <summary>The town in three belts round the map: blocks of two or three houses wall to wall, near ones low enough to
        /// leave the sky, far ones tall and pale, each belt its own depth of haze. Towers of the map's backdrop are rebuilt the
        /// same way. Meshes are made one a frame, drawn when the sheets are there.</summary>
        private static int TownRound(Scene_ map, Rect extent, float shore, bool hill, System.Func<float, float, float> height, System.Func<float, float, float> outside, List<Bounds> taken)
        {
            var sheet = new TownSheet(map) { };
            sheet.marks = TownMarks(map);
            var rnd = new System.Random(WallBreach.StableHash(map.name + " town belts"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var plans = TownPlans(map.name);
            var used = new bool[plans.Length];
            var places = new List<(int k, Vector3 at, Quaternion facing, Vector3 size, bool shadows)>();
            var ground = new Soup();      // the dark foot under the near houses, so that they stand on the ground
            var middle = new Vector3(extent.center.x, 0f, extent.center.y);
            bool Free(Vector3 at, float radius)
            {
                foreach (var t in taken)
                {
                    float dx = Mathf.Max(t.min.x - at.x, 0f, at.x - t.max.x), dz = Mathf.Max(t.min.z - at.z, 0f, at.z - t.max.z);
                    if (dx * dx + dz * dz < radius * radius) return false;
                }
                return true;
            }
            bool Fits(Vector3 at, float half) => at.z <= shore - half && outside(at.x, at.z) >= half + 2f;

            void Foot(Vector3 at, Quaternion facing, float wide, float deep)
            {
                const int N = 6;
                float w = wide * 1.7f, d = deep * 1.7f;
                const float Step = 1f / 8f, Pad = 1.5f / (8f * 512f);
                float u0 = WarArt.Black % 8 * Step + Pad, v0 = WarArt.Black / 8 * Step + Pad, sz = Step - Pad * 2f;
                Vector3 At(int i, int j)
                {
                    var q = at + facing * new Vector3((i / (float)N - 0.5f) * w, 0f, (j / (float)N - 0.5f) * d);
                    q.y = height(q.x, q.z) + (hill ? 0.2f : 0.04f);
                    return q;
                }
                for (int i = 0; i < N; i++)
                    for (int j = 0; j < N; j++)
                    {
                        Vector2 U(int x, int z) => new Vector2(u0 + sz * x / N, v0 + sz * z / N);
                        ground.Quad(At(i, j), At(i, j + 1), At(i + 1, j + 1), At(i + 1, j), Vector3.up, U(i, j), U(i, j + 1), U(i + 1, j + 1), U(i + 1, j));
                    }
            }

            void Put(int k, Vector3 at, Quaternion facing, int belt)
            {
                at.y = height(at.x, at.z) - (hill ? 1.2f : 0.05f);
                var size = new Vector3(1f, R(0.9f, 1.12f), 1f);
                // the odd far one has settled out of true
                if (belt == 2 && rnd.Next(8) == 0) { facing = Quaternion.Euler(R(-3.5f, 3.5f), 0f, R(-3.5f, 3.5f)) * facing; at.y -= 0.6f; }
                used[k] = true;
                places.Add((k, at, facing, size, belt == 0));
                float half = Mathf.Max(plans[k].wide, plans[k].deep) * 0.55f;
                taken.Add(new Bounds(at, new Vector3(half * 2f, 10f, half * 2f)));
                if (belt < 2) Foot(at, facing, plans[k].wide, plans[k].deep);
            }

            for (int belt = 0; belt < 3; belt++)
            {
                int first = belt == 0 ? 0 : belt == 1 ? 6 : 13, kinds = belt == 0 ? 6 : belt == 1 ? 7 : 6;
                int count = belt == 0 ? 15 : belt == 1 ? 20 : 24;
                float from = belt == 0 ? 10f : belt == 1 ? 36f : 82f, to = belt == 0 ? 25f : belt == 1 ? 68f : 180f;
                if (hill) { count = count * 2 / 5; from += 6f; to += 6f; }
                float around = 2f * (extent.width + extent.height) + 8f * from;
                float start = R(0f, around);
                int k = rnd.Next(kinds);
                for (int n = 0; n < count; n++)
                {
                    float s = (start + (n + R(-0.3f, 0.3f)) * around / count) % around;
                    Vector3 at = Ring(extent, s / around, R(from, to));
                    k = (k + 1 + rnd.Next(2)) % kinds;       // no house twice side by side
                    var plan = plans[first + k];
                    float half = Mathf.Max(plan.wide, plan.deep) * 0.55f;
                    if (!Fits(at, half) || !Free(at, half + 1f)) continue;
                    // square to the streets, a face to the map, not quite true
                    Vector3 to_ = middle - at;
                    float yaw = Mathf.Round(Mathf.Atan2(to_.x, to_.z) * Mathf.Rad2Deg / 90f) * 90f + (rnd.Next(4) == 0 ? 90f : 0f);
                    var facing = Quaternion.Euler(0f, yaw + R(-7f, 7f), 0f);
                    // its neighbour, wall to wall
                    int k2 = (k + 1 + rnd.Next(kinds - 1)) % kinds;
                    var other = plans[first + k2];
                    Vector3 next = at + facing * Vector3.right * ((rnd.Next(2) == 0 ? 1f : -1f) * ((plan.wide + other.wide) * 0.5f + R(-0.1f, 0.9f)))
                        + facing * Vector3.forward * R(-1.2f, 1.2f);
                    float half2 = Mathf.Max(other.wide, other.deep) * 0.5f;
                    bool pair = rnd.Next(5) < 3 && Fits(next, half2) && Free(next, half2 * 0.8f);
                    Put(first + k, at, facing, belt);
                    if (pair) Put(first + k2, next, facing, belt);
                }
            }

            // the towers of the backdrop (boxes with a picture of windows) come down and houses of the same size stand there
            var towers = new List<(TownPlan plan, Vector3 foot, float yaw)>();
            foreach (var r in map.renderers)
            {
                if (r == null || !r.enabled) continue;
                var t = r.transform;
                bool sky = t.name.StartsWith("SkyTower_", System.StringComparison.Ordinal);
                bool slots = t.name.StartsWith("SM_MainBuilding6_LOD", System.StringComparison.Ordinal);
                if (!sky && !slots) continue;
                if (r.GetComponent<Collider>() != null) continue;
                r.enabled = false;
                map.hidden.Add(r);
                if (sky && t.name.EndsWith("_Pent", System.StringComparison.Ordinal) || slots && !t.name.EndsWith("LOD0", System.StringComparison.Ordinal)) continue;
                Vector3 size, foot;
                float yaw;
                if (sky)
                {
                    size = t.lossyScale;
                    yaw = t.eulerAngles.y;
                    foot = new Vector3(t.position.x, 0f, t.position.z);
                    size.y *= 1.15f;
                }
                else
                {
                    var bb = r.bounds;
                    var lod = t.GetComponentInParent<LODGroup>();
                    if (lod != null) lod.enabled = false;
                    size = new Vector3(Mathf.Max(8f, bb.size.x * 1.35f), bb.size.y, Mathf.Max(8f, bb.size.z * 1.2f));
                    yaw = 0f;
                    foot = new Vector3(bb.center.x, 0f, bb.center.z);
                }
                int m = towers.Count;
                var plan = Plan(m % 3 == 1 ? 3 : 0, size.x, size.z, Mathf.Max(3, Mathf.RoundToInt(size.y / 3.1f)), 1, m % 2 == 0 ? 0.32f : 0.5f);
                plan.colour = m % 4 == 0 ? TGrey : m % 4 == 1 ? TWhite : m % 4 == 2 ? TOchre : TSlate;
                plan.seed = 7700 + m * 17;
                towers.Add((plan, foot, yaw));
            }

            // ---- the meshes, one a frame
            var bodies = new Mesh[plans.Length + towers.Count];
            var marks = new Mesh[bodies.Length];
            int tris = 0;
            double slowest = 0;
            void Build(int i, TownPlan plan)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var house = new TownHouse(plan);
                (bodies[i], marks[i]) = house.Make("LR2 places town " + i);
                map.owned.Add(bodies[i]);
                if (marks[i] != null) map.owned.Add(marks[i]);
                slowest = System.Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
            }
            for (int i = 0; i < plans.Length; i++)
                if (used[i]) { int j = i; map.later.Add(() => Build(j, plans[j])); }
            for (int i = 0; i < towers.Count; i++)
            {
                int j = i;
                map.later.Add(() => Build(plans.Length + j, towers[j].plan));
            }
            map.later.Add(() => TownPictures(map, sheet, () =>
            {
                var town = new Merge();
                var lit = new[] { sheet.mat };
                var soot = new[] { sheet.marks };
                void Add(int i, Matrix4x4 at, bool shadows)
                {
                    if (bodies[i] == null) return;
                    town.Add(middle, bodies[i], lit, at, shadows);
                    for (int s = 0; s < bodies[i].subMeshCount; s++) tris += (int)(bodies[i].GetIndexCount(s) / 3);
                    if (marks[i] == null || sheet.marks == null) return;
                    town.Add(middle, marks[i], soot, at, false);
                    tris += (int)(marks[i].GetIndexCount(0) / 3);
                }
                foreach (var p in places) Add(p.k, Matrix4x4.TRS(p.at, p.facing, p.size), p.shadows);
                for (int i = 0; i < towers.Count; i++) Add(plans.Length + i, Matrix4x4.TRS(towers[i].foot, Quaternion.Euler(0f, towers[i].yaw, 0f), Vector3.one), true);
                town.Draw(map, "ruin");
                if (ground.v.Count > 0 && sheet.marks != null)
                {
                    var mesh = ground.Make("LR2 places town ground");
                    map.owned.Add(mesh);
                    Draw(map.home, "town ground", mesh, new[] { sheet.marks }, false);
                }
                Debug.Log($"[LR2] Town ({map.name}): {places.Count} houses, {towers.Count} towers, {tris} triangles, slowest house {slowest:0.0} ms");
                map.later.Add(() => map.later.Add(() =>
                {
                    foreach (var m in bodies) if (m != null) Object.Destroy(m);
                    foreach (var m in marks) if (m != null) Object.Destroy(m);
                }));
            }));
            return places.Count;
        }
    }
}
