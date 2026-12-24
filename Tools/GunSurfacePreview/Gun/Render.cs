// A small ray caster: primary rays and a soft sun, GGX with HDRP's metal and smoothness, a prefiltered sky, ACES, PNG.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;

namespace Gun
{
    internal struct Hit { public int sample, tri; public float b1, b2, lit; }

    internal sealed class Accel
    {
        public Vector3[] v0, e1, e2, ng;
        private readonly List<float> _box = new List<float>();
        private readonly List<int> _a = new List<int>(), _n = new List<int>();
        private int[] _order; private Vector3[] _c;

        public Accel(Vector3[] p, Vector3[] n)
        {
            int count = p.Length / 3;
            v0 = new Vector3[count]; e1 = new Vector3[count]; e2 = new Vector3[count]; ng = new Vector3[count]; _c = new Vector3[count];
            _order = new int[count];
            for (int t = 0; t < count; t++)
            {
                v0[t] = p[3 * t]; e1[t] = p[3 * t + 1] - v0[t]; e2[t] = p[3 * t + 2] - v0[t];
                ng[t] = LR2.EditorTools.LR2SurfNoise.Unit(Vector3.Cross(e1[t], e2[t]));
                if (Vector3.Dot(ng[t], n[3 * t] + n[3 * t + 1] + n[3 * t + 2]) < 0f) ng[t] = -ng[t];
                _c[t] = v0[t] + (e1[t] + e2[t]) / 3f; _order[t] = t;
            }
            Build(0, count);
        }

        private int Build(int a, int b)
        {
            int node = _a.Count; _a.Add(a); _n.Add(0);
            Vector3 lo = Vector3.one * 1e9f, hi = -Vector3.one * 1e9f, clo = lo, chi = hi;
            for (int i = a; i < b; i++)
            {
                int t = _order[i]; Vector3 p = v0[t], q = p + e1[t], r = p + e2[t];
                lo = Vector3.Min(lo, Vector3.Min(p, Vector3.Min(q, r))); hi = Vector3.Max(hi, Vector3.Max(p, Vector3.Max(q, r)));
                clo = Vector3.Min(clo, _c[t]); chi = Vector3.Max(chi, _c[t]);
            }
            _box.Add(lo.x - 1e-6f); _box.Add(lo.y - 1e-6f); _box.Add(lo.z - 1e-6f); _box.Add(hi.x + 1e-6f); _box.Add(hi.y + 1e-6f); _box.Add(hi.z + 1e-6f);
            if (b - a <= 4) { _n[node] = b - a; return node; }
            Vector3 ext = chi - clo;
            int axis = ext.x > ext.y ? (ext.x > ext.z ? 0 : 2) : (ext.y > ext.z ? 1 : 2);
            Array.Sort(_order, a, b - a, Comparer<int>.Create((x, y) => _c[x][axis].CompareTo(_c[y][axis])));
            int mid = (a + b) / 2;
            Build(a, mid);
            _a[node] = Build(mid, b);
            return node;
        }

        public bool Trace(in Vector3 o, in Vector3 d, bool any, int[] stack, out int tri, out float u, out float v, out float dist)
        {
            tri = -1; u = v = 0f; dist = 1e9f;
            float ix = 1f / (MathF.Abs(d.x) < 1e-9f ? 1e-9f : d.x), iy = 1f / (MathF.Abs(d.y) < 1e-9f ? 1e-9f : d.y), iz = 1f / (MathF.Abs(d.z) < 1e-9f ? 1e-9f : d.z);
            var box = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_box);
            int sp = 0; stack[sp++] = 0;
            while (sp > 0)
            {
                int node = stack[--sp], k = node * 6;
                float t0 = (box[k] - o.x) * ix, t1 = (box[k + 3] - o.x) * ix;
                float lo = MathF.Min(t0, t1), hi = MathF.Max(t0, t1);
                t0 = (box[k + 1] - o.y) * iy; t1 = (box[k + 4] - o.y) * iy;
                lo = MathF.Max(lo, MathF.Min(t0, t1)); hi = MathF.Min(hi, MathF.Max(t0, t1));
                t0 = (box[k + 2] - o.z) * iz; t1 = (box[k + 5] - o.z) * iz;
                lo = MathF.Max(lo, MathF.Min(t0, t1)); hi = MathF.Min(hi, MathF.Max(t0, t1));
                if (hi < 0f || lo > hi || lo > dist) continue;
                int cnt = _n[node];
                if (cnt == 0) { stack[sp++] = _a[node]; stack[sp++] = node + 1; continue; }
                for (int i = _a[node]; i < _a[node] + cnt; i++)
                {
                    int t = _order[i];
                    // one-sided, as the engine draws it
                    if (!any && Vector3.Dot(ng[t], d) > 0f) continue;
                    Vector3 p = Vector3.Cross(d, e2[t]);
                    float det = Vector3.Dot(e1[t], p);
                    if (det > -1e-14f && det < 1e-14f) continue;
                    float inv = 1f / det;
                    Vector3 s = o - v0[t];
                    float uu = Vector3.Dot(s, p) * inv;
                    if (uu < -1e-6f || uu > 1.000001f) continue;
                    Vector3 q = Vector3.Cross(s, e1[t]);
                    float vv = Vector3.Dot(d, q) * inv;
                    if (vv < -1e-6f || uu + vv > 1.000001f) continue;
                    float tt = Vector3.Dot(e2[t], q) * inv;
                    if (tt <= 1e-5f || tt >= dist) continue;
                    dist = tt; tri = t; u = uu; v = vv;
                    if (any) return true;
                }
            }
            return tri >= 0;
        }
    }

    /// <summary>The light around the gun: sky, ground, sun glow and (studio) soft boxes, prefiltered for six roughnesses.</summary>
    internal sealed class Env
    {
        public Vector3 sun, sunColour;
        private const int W = 96, H = 48;
        private static readonly float[] Levels = { 0.12f, 0.25f, 0.4f, 0.6f, 1f };
        private readonly Vector3[][] _maps = new Vector3[Levels.Length][];
        private readonly Vector3[] _irr = new Vector3[W * H];
        private readonly string _kind;

        public Env(string kind)
        {
            _kind = kind;
            Cal = kind == "field" ? new[] { 0.32f, 1.25f, 1.6f, 0.02f, 0.18f } : new[] { 1f, 1f, 1f, 0f, 0f };
            float el = (kind == "overcast" ? 55f : kind == "dusk" ? 14f : 32f) * Mathf.Deg2Rad, az = 55f * Mathf.Deg2Rad;
            sun = new Vector3(MathF.Sin(az) * MathF.Cos(el), MathF.Sin(el), MathF.Cos(az) * MathF.Cos(el));
            sunColour = kind == "overcast" ? new Vector3(0.5f, 0.52f, 0.55f) : kind == "studio" ? new Vector3(2.2f, 2.15f, 2.05f)
                : kind == "dusk" ? new Vector3(3.0f, 1.7f, 0.8f) : new Vector3(3.4f, 3.0f, 2.45f);
            var src = new Vector3[256 * 128]; var dirs = new Vector3[256 * 128]; var area = new float[256 * 128];
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 256; x++)
                {
                    dirs[y * 256 + x] = Dir((x + 0.5f) / 256f, (y + 0.5f) / 128f);
                    src[y * 256 + x] = Sky(dirs[y * 256 + x]);
                    area[y * 256 + x] = MathF.Sin((y + 0.5f) / 128f * MathF.PI);
                }
            for (int l = 0; l <= Levels.Length; l++)
            {
                var dst = l == Levels.Length ? _irr : (_maps[l] = new Vector3[W * H]);
                // GGX lobe seen head on (the split-sum approximation); the last map is the cosine lobe
                float a = l < Levels.Length ? Levels[l] * Levels[l] : 0f;
                bool irr = l == Levels.Length;
                Parallel.For(0, H, y =>
                {
                    for (int x = 0; x < W; x++)
                    {
                        Vector3 n = Dir((x + 0.5f) / W, (y + 0.5f) / H), sum = default; float w = 0f;
                        for (int i = 0; i < src.Length; i++)
                        {
                            float c = Vector3.Dot(n, dirs[i]);
                            if (c <= 0f) continue;
                            float k;
                            if (irr) k = c * area[i];
                            else
                            {
                                float nh2 = (1f + c) * 0.5f, d = nh2 * (a * a - 1f) + 1f;
                                k = a * a / (d * d) * c * area[i];
                            }
                            sum += src[i] * k; w += k;
                        }
                        dst[y * W + x] = sum / MathF.Max(w, 1e-9f);
                    }
                });
            }
        }

        private static Vector3 Dir(float u, float v)
        {
            float phi = (u - 0.5f) * 2f * MathF.PI, th = v * MathF.PI;
            return new Vector3(MathF.Sin(th) * MathF.Sin(phi), MathF.Cos(th), MathF.Sin(th) * MathF.Cos(phi));
        }

        private static Vector3 Mix(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, t);

        public Vector3 Sky(Vector3 d)
        {
            float up = d.y;
            Vector3 zen, hor, gnd;
            if (_kind == "studio") { zen = new Vector3(0.45f, 0.45f, 0.46f); hor = new Vector3(0.22f, 0.22f, 0.23f); gnd = new Vector3(0.07f, 0.068f, 0.065f); }
            else if (_kind == "overcast") { zen = new Vector3(1.05f, 1.08f, 1.14f); hor = new Vector3(0.62f, 0.64f, 0.67f); gnd = new Vector3(0.14f, 0.135f, 0.125f); }
            else if (_kind == "dusk") { zen = new Vector3(0.22f, 0.24f, 0.32f); hor = new Vector3(0.85f, 0.48f, 0.26f); gnd = new Vector3(0.07f, 0.055f, 0.045f); }
            else { zen = new Vector3(0.42f, 0.55f, 0.82f); hor = new Vector3(0.90f, 0.89f, 0.86f); gnd = new Vector3(0.20f, 0.185f, 0.165f); }
            Vector3 c = up >= 0f ? Mix(hor, zen, MathF.Pow(MathF.Min(1f, up), 0.55f)) : Mix(hor * 0.45f, gnd, MathF.Min(1f, -up * 6f));
            // things on the horizon (walls, trees): breaks up the reflection on flat sides
            float az = MathF.Atan2(d.x, d.z);
            float wall = MathF.Max(0f, MathF.Sin(az * 3f + 1.3f) * MathF.Sin(az * 7f + 0.4f));
            if (up > -0.05f && up < 0.28f * wall) c = c * 0.35f;
            float s = MathF.Max(0f, Vector3.Dot(d, sun));
            c += sunColour * (0.12f * MathF.Pow(s, 24f));
            if (_kind == "studio")
            {
                // two long soft boxes and a top one
                float Box(Vector3 to, float wide, float tall)
                {
                    to = to / to.magnitude;
                    if (Vector3.Dot(d, to) < 0.3f) return 0f;
                    Vector3 rx = Vector3.Cross(Vector3.up, to); rx = rx / rx.magnitude; Vector3 ry = Vector3.Cross(to, rx);
                    float a = MathF.Abs(Vector3.Dot(d, rx)) / wide, b = MathF.Abs(Vector3.Dot(d, ry)) / tall;
                    return Mathf.Clamp01((1f - a) * 6f) * Mathf.Clamp01((1f - b) * 6f);
                }
                c += Vector3.one * (3.2f * Box(new Vector3(1f, 0.55f, 0.35f), 0.65f, 0.14f) + 2.0f * Box(new Vector3(-1f, 0.35f, -0.25f), 0.7f, 0.11f) + 1.4f * Box(new Vector3(0.05f, 1f, 0.1f), 0.4f, 0.4f));
            }
            return c;
        }

        private static Vector3 Look(Vector3[] map, Vector3 d)
        {
            float u = MathF.Atan2(d.x, d.z) / (2f * MathF.PI) + 0.5f, v = MathF.Acos(Mathf.Clamp(d.y, -1f, 1f)) / MathF.PI;
            float fx = u * W - 0.5f, fy = Mathf.Clamp(v * H - 0.5f, 0f, H - 1.001f);
            int x = (int)MathF.Floor(fx), y = (int)fy; float ax = fx - x, ay = fy - y;
            int x0 = (x + W) % W, x1 = (x + 1 + W) % W;
            return (map[y * W + x0] * (1 - ax) + map[y * W + x1] * ax) * (1 - ay) + (map[(y + 1) * W + x0] * (1 - ax) + map[(y + 1) * W + x1] * ax) * ay;
        }

        // "field" is fitted to the engine's pictures of LR2GunSurfaceShots (12-24): weak fill light, strong sun, crushed
        // shadows, a cool cast. Sky light, sky reflection, sun, toe, blue shift. The other skies are left as they are.
        public static float[] Cal = { 1f, 1f, 1f, 0f, 0f };

        public Vector3 Irradiance(Vector3 n) => Look(_irr, n);

        public Vector3 Glossy(Vector3 r, float rough)
        {
            if (rough <= Levels[0]) return Vector3.Lerp(Sky(r), Look(_maps[0], r), rough / Levels[0]);
            for (int i = 1; i < Levels.Length; i++)
                if (rough <= Levels[i]) return Vector3.Lerp(Look(_maps[i - 1], r), Look(_maps[i], r), (rough - Levels[i - 1]) / (Levels[i] - Levels[i - 1]));
            return Look(_maps[Levels.Length - 1], r);
        }

        public Vector3 Shade(Vector3 n, Vector3 v, Vector3 albedo, float metal, float smooth, float ao, float lit)
        {
            float rough = Mathf.Clamp((1f - smooth) * (1f - smooth), 0f, 1f);   // the lobe's alpha
            float perceptual = 1f - smooth;
            float nv = MathF.Max(Vector3.Dot(n, v), 0.02f);
            Vector3 f0 = Vector3.one * (0.04f * (1f - metal)) + albedo * metal;
            Vector3 diff = albedo * (1f - metal);
            Vector3 col = default;
            float nl = Vector3.Dot(n, sun);
            if (nl > 0f && lit > 0f)
            {
                Vector3 h = sun + v; h = h / h.magnitude;
                float nh = MathF.Max(0f, Vector3.Dot(n, h)), lh = MathF.Max(0f, Vector3.Dot(sun, h));
                float a = MathF.Max(rough, 0.012f), a2 = a * a, d = nh * nh * (a2 - 1f) + 1f;
                float D = a2 / (MathF.PI * d * d);
                float gv = nl * MathF.Sqrt(nv * nv * (1f - a2) + a2), gl = nv * MathF.Sqrt(nl * nl * (1f - a2) + a2);
                float G = 0.5f / MathF.Max(gv + gl, 1e-5f);
                float f5 = MathF.Pow(1f - lh, 5f);
                Vector3 F = f0 + (Vector3.one - f0) * f5;
                Vector3 spec = F * MathF.Min(D * G, 60f);
                col += new Vector3((diff.x / MathF.PI + spec.x) * sunColour.x, (diff.y / MathF.PI + spec.y) * sunColour.y, (diff.z / MathF.PI + spec.z) * sunColour.z) * (nl * lit * Cal[2]);
            }
            Vector3 tint = new Vector3(1f - Cal[4], 1f, 1f + Cal[4]);
            Vector3 irr = Irradiance(n);
            irr = new Vector3(irr.x * tint.x, irr.y, irr.z * tint.z) * Cal[0];
            col += new Vector3(diff.x * irr.x, diff.y * irr.y, diff.z * irr.z) * ao;
            Vector3 r = n * (2f * Vector3.Dot(n, v)) - v;
            Vector3 env = Glossy(r, perceptual);
            env = new Vector3(env.x * tint.x, env.y, env.z * tint.z) * Cal[1];
            // Karis' fit of the environment BRDF
            float r4x = perceptual * -1f + 1f, r4y = perceptual * -0.0275f + 0.0425f, r4z = perceptual * -0.572f + 1.04f, r4w = perceptual * 0.022f - 0.04f;
            float a004 = MathF.Min(r4x * r4x, MathF.Pow(2f, -9.28f * nv)) * r4x + r4y;
            float A = -1.04f * a004 + r4z, B = 1.04f * a004 + r4w;
            float so = Mathf.Clamp01(MathF.Pow(nv + ao, MathF.Pow(2f, -16f * rough - 1f)) - 1f + ao);
            Vector3 k = f0 * A + Vector3.one * MathF.Max(0f, B);
            col += new Vector3(k.x * env.x, k.y * env.y, k.z * env.z) * so;
            return col;
        }

        public static float Display(float c, float exposure)
        {
            float x = c * exposure * 0.6f;
            x = x * x / (x + Cal[3] + 1e-9f);
            x = Mathf.Clamp01((x * (2.51f * x + 0.03f)) / (x * (2.43f * x + 0.59f) + 0.14f));
            return x <= 0.0031308f ? x * 12.92f : 1.055f * MathF.Pow(x, 1f / 2.4f) - 0.055f;
        }
    }

    internal static class Png
    {
        private static readonly uint[] Table = Make();
        private static uint[] Make()
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1; t[n] = c; }
            return t;
        }

        public static void Write(string path, byte[] rgb, int w, int h)
        {
            var raw = new MemoryStream();
            using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
                for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgb, y * w * 3, w * 3); }
            using var f = File.Create(path);
            f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            void Chunk(string type, byte[] data)
            {
                var b = new byte[data.Length + 4];
                System.Text.Encoding.ASCII.GetBytes(type).CopyTo(b, 0); data.CopyTo(b, 4);
                uint c = 0xffffffffu; foreach (byte x in b) c = Table[(c ^ x) & 255] ^ (c >> 8);
                void Be(uint v) => f.Write(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });
                Be((uint)data.Length); f.Write(b); Be(c ^ 0xffffffffu);
            }
            var head = new byte[13];
            head[0] = (byte)(w >> 24); head[1] = (byte)(w >> 16); head[2] = (byte)(w >> 8); head[3] = (byte)w;
            head[4] = (byte)(h >> 24); head[5] = (byte)(h >> 16); head[6] = (byte)(h >> 8); head[7] = (byte)h;
            head[8] = 8; head[9] = 2;
            Chunk("IHDR", head); Chunk("IDAT", raw.ToArray()); Chunk("IEND", Array.Empty<byte>());
        }
    }
}
