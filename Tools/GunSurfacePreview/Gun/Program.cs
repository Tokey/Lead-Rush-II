// gun.exe: see gun.py and USAGE.md.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using LR2.EditorTools;

namespace Gun
{
    internal struct View { public string name; public Vector3 eye, look; public float fov; }

    internal static class Program
    {
        private static Dictionary<string, string> _opt = new Dictionary<string, string>();
        private static string Opt(string k, string d) => _opt.TryGetValue(k, out var v) ? v : d;
        private static float Num(string k, float d) => float.Parse(Opt(k, d.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        private static Vector3 Vec(string s) { var a = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return new Vector3(a[0], a[1], a[2]); }

        private static int Main(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i += 2) _opt[args[i].TrimStart('-')] = args[i + 1];
            var clock = Stopwatch.StartNew();
            string outDir = Opt("out", "."), cache = Opt("cache", Path.Combine(outDir, "cache")), stamp = Opt("stamp", "0"), gun = Opt("gun", "Mk18");
            Directory.CreateDirectory(outDir); Directory.CreateDirectory(cache);
            var data = GunData.Load(Opt("mesh", null));

            // which renderers: what the prefab shows, minus --hide, plus --show (parts of names, comma separated)
            var hide = Opt("hide", "Suppressor,Supperssor").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var show = Opt("show", "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            bool Has(string[] list, Inst i) => list.Any(x => i.name.Contains(x, StringComparison.OrdinalIgnoreCase));
            var shown = data.insts.Where((i, k) => k == 0 || Has(show, i) || (i.active && !Has(hide, i))).ToList();

            // the body's box places the cameras, as LR2GunSurfaceShots does
            Vector3 lo = Vector3.one * 1e9f, hi = -Vector3.one * 1e9f;
            foreach (var p in shown[0].p) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            Vector3 lc = (lo + hi) * 0.5f;
            float len = MathF.Max(0.2f, hi.z - lo.z), up = 0.05f;
            float side = len * 0.5f / MathF.Tan(14f * Mathf.Deg2Rad) / 1.6f;
            View V(string n, float ex, float ey, float ez, float lx, float ly, float lz, float fov) => new View { name = n, eye = lc + new Vector3(ex, ey, ez), look = lc + new Vector3(lx, ly, lz), fov = fov };
            var views = new List<View>
            {
                V("right", side, 0.05f, 0f, 0f, 0f, 0f, 30f),
                V("left", -side, 0.05f, 0f, 0f, 0f, 0f, 30f),
                V("hip", -0.09f, up + 0.13f, -len * 0.30f, 0.03f, up - 0.02f, len * 0.5f, 68f),
                V("aim", 0f, up + 0.075f, -len * 0.42f, 0f, up + 0.05f, len * 0.5f, 45f),
                V("receiver", 0.30f, up + 0.07f, -len * 0.10f, 0f, up, -len * 0.06f, 30f),
                V("receiver_left", -0.30f, up + 0.08f, -len * 0.02f, 0f, up, -len * 0.08f, 30f),
                V("front", 0.18f, up + 0.07f, len * 0.5f + 0.12f, 0f, up, len * 0.28f, 30f),
                V("mag", 0.24f, -0.10f, len * 0.06f, 0f, -0.07f, -len * 0.02f, 30f),
                V("macro", 0.10f, up + 0.045f, -len * 0.09f, 0f, up + 0.005f, -len * 0.07f, 26f),
                V("top", 0.04f, up + 0.30f, -len * 0.15f, 0f, up, 0f, 40f),
            };
            var sight = shown.FirstOrDefault(i => i.name.Contains("Holosight", StringComparison.OrdinalIgnoreCase));
            if (sight != null)
            {
                Vector3 a = Vector3.one * 1e9f, b = -Vector3.one * 1e9f;
                foreach (var p in sight.p) { a = Vector3.Min(a, p); b = Vector3.Max(b, p); }
                Vector3 c = (a + b) * 0.5f;
                views.Add(new View { name = "holo", eye = c + new Vector3(0.14f, 0.075f, -0.17f), look = c, fov = 28f });
                views.Add(new View { name = "holo_macro", eye = c + new Vector3(0.075f, 0.045f, -0.08f), look = c + new Vector3(0.012f, 0.012f, -0.012f), fov = 22f });
            }
            var want = Opt("views", "right,left,hip,aim,receiver,front,macro,holo").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var chosen = new List<View>();
            foreach (var w in want)
            {
                if (w == "all") { chosen.AddRange(views); continue; }
                var v = views.FirstOrDefault(x => x.name == w);
                if (v.name == null) { Console.WriteLine($"no view '{w}' for {gun}"); continue; }
                chosen.Add(v);
            }
            if (_opt.TryGetValue("cam", out var cam))
            {
                var s = cam.Split(':');
                chosen = new List<View> { new View { name = s.Length > 3 ? s[3] : "cam", eye = Vec(s[0]), look = Vec(s[1]), fov = float.Parse(s[2], CultureInfo.InvariantCulture) } };
            }

            // one flat triangle list
            var P = new List<Vector3>(); var N = new List<Vector3>(); var owner = new List<(Inst inst, int tri)>();
            foreach (var it in shown)
                for (int t = 0; t < it.map.Length; t++)
                {
                    for (int c = 0; c < 3; c++) { P.Add(it.p[3 * t + c]); N.Add(it.n[3 * t + c]); }
                    owner.Add((it, t));
                }
            var accel = new Accel(P.ToArray(), N.ToArray());
            var env = new Env(Opt("env", "field"));

            bool baked = Opt("baked", "0") == "1";
            foreach (var s in shown.Select(i => i.set).Distinct())
            {
                if (baked) s.LoadBaked(cache);
                else { var t0 = clock.Elapsed; s.Prepare(cache, stamp); if (s == data.sets[0]) Console.WriteLine($"body: {s.R} px, {s.bake.texel * 1000f:0.000} mm per texel, shape ready in {(clock.Elapsed - t0).TotalSeconds:0.0} s"); }
            }

            float scale = Num("scale", 1f);
            int W = (int)(Num("width", 1920) * scale), H = (int)(Num("height", 1080) * scale);
            int grid = Math.Max(1, (int)Math.Round(Math.Sqrt(Num("spp", 4))));
            float exposure = Num("exposure", 1.0f);
            var crop = _opt.TryGetValue("crop", out var cr) ? cr.Split(',').Select(int.Parse).ToArray() : null;
            string mode = Opt("debug", "");

            foreach (var view in chosen)
            {
                var t0 = clock.Elapsed;
                Vector3 f = view.look - view.eye; f = f / f.magnitude;
                Vector3 r = Vector3.Cross(Vector3.up, f); r = r / r.magnitude;
                Vector3 u = Vector3.Cross(f, r);
                float th = MathF.Tan(view.fov * 0.5f * Mathf.Deg2Rad);
                Vector3 Ray(float px, float py)
                {
                    Vector3 d = f + r * ((2f * px / W - 1f) * th * W / H) + u * ((1f - 2f * py / H) * th);
                    return d / d.magnitude;
                }
                int cx = 0, cy = 0, cw = W, ch = H;
                if (crop != null) { cx = crop[0]; cy = crop[1]; cw = crop[2]; ch = crop[3]; }

                // ---- geometry buffer: where each sample lands and whether the sun reaches it
                string key = $"g3_{gun}_{view.name}_{W}x{H}_{grid}_{cx}.{cy}.{cw}.{ch}_{Opt("env", "field")}_{stamp}_{Hash(view.eye, view.look, view.fov, string.Join("|", shown.Select(i => i.name)))}.bin";
                string gpath = Path.Combine(cache, key);
                Hit[] hits = File.Exists(gpath) ? ReadHits(gpath) : null;
                bool cached = hits != null;
                if (hits == null)
                {
                    var rows = new List<Hit>[ch];
                    Parallel.For(0, ch, () => new int[128], (y, state, stack) =>
                    {
                        var list = new List<Hit>();
                        for (int x = 0; x < cw; x++)
                            for (int s = 0; s < grid * grid; s++)
                            {
                                Vector3 d = Ray(cx + x + (s % grid + 0.5f) / grid, cy + y + (s / grid + 0.5f) / grid);
                                if (!accel.Trace(view.eye, d, false, stack, out int tri, out float b1, out float b2, out float dist)) continue;
                                // a small sun disc: soft shadow edges from the samples
                                uint h = LR2SurfNoise.Hash(x, y, s, 991u);
                                Vector3 jit = new Vector3((h & 1023u) / 1023f - 0.5f, ((h >> 10) & 1023u) / 1023f - 0.5f, ((h >> 20) & 1023u) / 1023f - 0.5f) * 0.02f;
                                Vector3 toSun = env.sun + jit; toSun = toSun / toSun.magnitude;
                                Vector3 from = view.eye + d * dist + accel.ng[tri] * 1.5e-4f;
                                float lit = accel.Trace(from, toSun, true, stack, out _, out _, out _, out _) ? 0f : 1f;
                                list.Add(new Hit { sample = (y * cw + x) * grid * grid + s, tri = tri, b1 = b1, b2 = b2, lit = lit });
                            }
                        rows[y] = list;
                        return stack;
                    }, _ => { });
                    hits = rows.SelectMany(a => a).ToArray();
                    WriteHits(gpath, hits);
                }
                var tg = clock.Elapsed;

                // ---- shade
                var img = new float[cw * ch * 3];
                var count = new int[cw * ch];
                int spp = grid * grid;
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, hits.Length, 2048), range =>
                {
                    for (int h = range.Item1; h < range.Item2; h++)
                    {
                        Hit q = hits[h];
                        int pix = q.sample / spp;
                        int x = pix % cw, y = pix / cw, s = q.sample % spp;
                        var (it, t) = owner[q.tri];
                        float b0 = 1f - q.b1 - q.b2;
                        Vector3 pos = it.p[3 * t] * b0 + it.p[3 * t + 1] * q.b1 + it.p[3 * t + 2] * q.b2;
                        Vector2 uv = it.uv[3 * t] * b0 + it.uv[3 * t + 1] * q.b1 + it.uv[3 * t + 2] * q.b2;
                        Vector3 v = view.eye - pos; float dist = v.magnitude; v = v / dist;
                        float pixel = 2f * th * dist / H;
                        int st = it.map[t];
                        Vector3 alb, n; float metal, smooth, ao;
                        Set set = it.set;
                        if (st < 0)
                        {
                            // keeps a material of its own in the game (glass, marks): a dull dark stand-in
                            alb = new Vector3(0.03f, 0.03f, 0.032f); metal = 0f; smooth = 0.5f; ao = 1f;
                            n = it.n[3 * t] * b0 + it.n[3 * t + 1] * q.b1 + it.n[3 * t + 2] * q.b2; n = n / n.magnitude;
                        }
                        else if (baked)
                        {
                            Vector3 nn = it.n[3 * t] * b0 + it.n[3 * t + 1] * q.b1 + it.n[3 * t + 2] * q.b2;
                            Vector3 tt = (Vector3)it.tan[3 * t] * b0 + (Vector3)it.tan[3 * t + 1] * q.b1 + (Vector3)it.tan[3 * t + 2] * q.b2;
                            Sample(set, uv, out alb, out metal, out smooth, out ao, out Vector3 ts);
                            Vector3 bt = Vector3.Cross(nn, tt) * it.tan[3 * t].w;
                            n = tt * ts.x + bt * ts.y + nn * ts.z; n = n / n.magnitude;
                        }
                        else
                        {
                            float texel = set.bake.texel;
                            int R = set.R;
                            float fx = uv.x * R - 0.5f, fy = uv.y * R - 0.5f;
                            if (pixel < texel * 1.4f)
                            {
                                // magnified: blend the four texels, as the graphics card does
                                int x0 = Mathf.Clamp((int)MathF.Floor(fx), 0, R - 2), y0 = Mathf.Clamp((int)MathF.Floor(fy), 0, R - 2);
                                float ax = Mathf.Clamp01(fx - x0), ay = Mathf.Clamp01(fy - y0);
                                alb = default; n = default; metal = smooth = ao = 0f;
                                for (int k = 0; k < 4; k++)
                                {
                                    Texel a = set.Get(x0 + (k & 1), y0 + (k >> 1), st, true);
                                    float w = ((k & 1) == 1 ? ax : 1f - ax) * ((k >> 1) == 1 ? ay : 1f - ay);
                                    alb += new Vector3(a.r, a.g, a.b) * w; metal += a.metal * w; smooth += a.smooth * w; ao += a.ao * w; n += a.n * w;
                                }
                            }
                            else
                            {
                                Texel a = set.Get(Mathf.Clamp(Mathf.RoundToInt(fx), 0, R - 1), Mathf.Clamp(Mathf.RoundToInt(fy), 0, R - 1), st, false);
                                alb = new Vector3(a.r, a.g, a.b); metal = a.metal; smooth = a.smooth; ao = a.ao; n = a.n;
                            }
                            n = it.Turn(n); n = n / n.magnitude;
                        }
                        // a normal that looks away from the eye would go black at the rim
                        float nv = Vector3.Dot(n, v);
                        if (nv < 0.02f) { n += v * (0.02f - nv); n = n / n.magnitude; }
                        Vector3 col;
                        if (mode == "mask") col = Vector3.one;
                        else if (mode == "albedo") col = alb;
                        else if (mode == "metal") col = Vector3.one * metal;
                        else if (mode == "smooth") col = Vector3.one * smooth;
                        else if (mode == "normal") col = n * 0.5f + Vector3.one * 0.5f;
                        else col = env.Shade(n, v, alb, metal, smooth, ao, q.lit);
                        float cr0, cg, cb;
                        if (mode.Length > 0) { cr0 = Srgb(col.x); cg = Srgb(col.y); cb = Srgb(col.z); }
                        else { cr0 = Env.Display(col.x, exposure); cg = Env.Display(col.y, exposure); cb = Env.Display(col.z, exposure); }
                        // the samples of one pixel may sit in two chunks
                        lock (Locks[pix % Locks.Length]) { img[pix * 3] += cr0; img[pix * 3 + 1] += cg; img[pix * 3 + 2] += cb; count[pix]++; }
                    }
                });

                var bytes = new byte[cw * ch * 3];
                Parallel.For(0, ch, y =>
                {
                    for (int x = 0; x < cw; x++)
                    {
                        int pix = y * cw + x;
                        var back = mode == "mask" ? Vector3.zero : env.Glossy(Ray(cx + x + 0.5f, cy + y + 0.5f), 0.55f) * 0.55f;
                        for (int k = 0; k < 3; k++)
                        {
                            float c = img[pix * 3 + k] + (spp - count[pix]) * Env.Display(back[k], exposure);
                            bytes[pix * 3 + k] = (byte)(Mathf.Clamp01(c / spp) * 255f + 0.5f);
                        }
                    }
                });
                string path = Path.Combine(outDir, $"{gun}_{view.name}{Opt("suffix", "")}.png");
                Png.Write(path, bytes, cw, ch);
                Console.WriteLine($"{path}  ({(tg - t0).TotalSeconds:0.0} s geometry{(cached ? " from cache" : "")}, {(clock.Elapsed - tg).TotalSeconds:0.0} s look)");
            }
            Console.WriteLine($"done in {clock.Elapsed.TotalSeconds:0.0} s");
            return 0;
        }

        private static readonly object[] Locks = Enumerable.Range(0, 1024).Select(_ => new object()).ToArray();

        private static float Srgb(float c) { c = Mathf.Clamp01(c); return c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f; }
        private static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

        private static readonly float[] ToLinear = Enumerable.Range(0, 256).Select(i => Linear(i / 255f)).ToArray();

        /// <summary>Bilinear read of the game's baked maps (rows stored bottom row first, as the textures are).</summary>
        private static void Sample(Set s, Vector2 uv, out Vector3 alb, out float metal, out float smooth, out float ao, out Vector3 ts)
        {
            int R = s.mapSize;
            float fx = uv.x * R - 0.5f, fy = uv.y * R - 0.5f;
            int x0 = Mathf.Clamp((int)MathF.Floor(fx), 0, R - 2), y0 = Mathf.Clamp((int)MathF.Floor(fy), 0, R - 2);
            float ax = Mathf.Clamp01(fx - x0), ay = Mathf.Clamp01(fy - y0);
            alb = default; ts = default; metal = smooth = ao = 0f;
            for (int k = 0; k < 4; k++)
            {
                int i = (y0 + (k >> 1)) * R + x0 + (k & 1);
                float w = ((k & 1) == 1 ? ax : 1f - ax) * ((k >> 1) == 1 ? ay : 1f - ay);
                alb += new Vector3(ToLinear[s.baseMap[i * 3]], ToLinear[s.baseMap[i * 3 + 1]], ToLinear[s.baseMap[i * 3 + 2]]) * w;
                metal += s.maskMap[i * 4] / 255f * w; ao += s.maskMap[i * 4 + 1] / 255f * w; smooth += s.maskMap[i * 4 + 3] / 255f * w;
                ts += new Vector3(s.normalMap[i * 3] / 127.5f - 1f, s.normalMap[i * 3 + 1] / 127.5f - 1f, s.normalMap[i * 3 + 2] / 127.5f - 1f) * w;
            }
        }

        private static string Hash(Vector3 a, Vector3 b, float fov, string names)
        {
            ulong h = 1469598103934665603UL;
            foreach (char c in FormattableString.Invariant($"{a.x:R},{a.y:R},{a.z:R},{b.x:R},{b.y:R},{b.z:R},{fov:R},{names}")) h = (h ^ c) * 1099511628211UL;
            return h.ToString("x16");
        }

        // 12 bytes a hit: the sample, the triangle (top bit: the sun reaches it) and the two corner shares in 16 bits
        private static void WriteHits(string path, Hit[] hits)
        {
            var bytes = new byte[hits.Length * 12];
            for (int i = 0; i < hits.Length; i++)
            {
                var s = bytes.AsSpan(i * 12, 12);
                BitConverter.TryWriteBytes(s, hits[i].sample);
                BitConverter.TryWriteBytes(s.Slice(4), (uint)hits[i].tri | (hits[i].lit > 0.5f ? 0x80000000u : 0u));
                BitConverter.TryWriteBytes(s.Slice(8), (ushort)(Mathf.Clamp01(hits[i].b1) * 65535f + 0.5f));
                BitConverter.TryWriteBytes(s.Slice(10), (ushort)(Mathf.Clamp01(hits[i].b2) * 65535f + 0.5f));
            }
            string tmp = path + "." + Environment.ProcessId;
            File.WriteAllBytes(tmp, bytes);
            try { File.Move(tmp, path, true); } catch (IOException) { File.Delete(tmp); }
        }

        private static Hit[] ReadHits(string path)
        {
            var bytes = File.ReadAllBytes(path);
            var hits = new Hit[bytes.Length / 12];
            for (int i = 0; i < hits.Length; i++)
            {
                uint tri = BitConverter.ToUInt32(bytes, i * 12 + 4);
                hits[i] = new Hit { sample = BitConverter.ToInt32(bytes, i * 12), tri = (int)(tri & 0x7fffffffu), lit = tri >> 31, b1 = BitConverter.ToUInt16(bytes, i * 12 + 8) / 65535f, b2 = BitConverter.ToUInt16(bytes, i * 12 + 10) / 65535f };
            }
            return hits;
        }
    }
}
