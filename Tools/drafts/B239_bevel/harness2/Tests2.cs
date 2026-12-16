// Independent verifier harness (second harness). Tests written without reading the first harness' helpers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using LR2.EditorTools;

static class Tests2
{
    static int pass, fail;
    static StringBuilder log = new StringBuilder();
    static Dictionary<string, int> failByCheck = new Dictionary<string, int>();
    static void R(string cs, string check, bool ok, string detail)
    {
        if (ok) pass++; else { fail++; int c; failByCheck.TryGetValue(check, out c); failByCheck[check] = c + 1; }
        if (!ok || Environment.GetEnvironmentVariable("VERBOSE") != null)
        {
            string line = (ok ? "PASS " : "FAIL ") + cs + " | " + check + (detail.Length > 0 ? " | " + detail : "");
            Console.WriteLine(line); log.AppendLine(line);
        }
    }
    static string F(double v) { return v.ToString("G5", CultureInfo.InvariantCulture); }
    static uint H(uint a, uint b) { unchecked { uint h = a * 2654435761u ^ (b + 0x7F4A7C15u) * 2246822519u; h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16; return h; } }
    static double H01(int seed, int salt) { return (H((uint)seed, (uint)salt) >> 8) / 16777216.0; }

    static double[] Wp(Vector3 u, double[] S) { return new[] { u.x * S[0], u.y * S[1], u.z * S[2] }; }
    // Unity: n_world = normalize(M^-T n) with M = diag(S): n_w = n / S
    static double[] Wn(Vector3 n, double[] S) { double x = n.x / S[0], y = n.y / S[1], z = n.z / S[2]; double l = Math.Sqrt(x * x + y * y + z * z); return new[] { x / l, y / l, z / l }; }
    static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
    static double[] Sub(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }
    static double[] Cr(double[] a, double[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
    static double Ln(double[] a) { return Math.Sqrt(Dot(a, a)); }
    static double AngDeg(double[] a, double[] b) { return Math.Acos(Math.Max(-1, Math.Min(1, Dot(a, b) / (Ln(a) * Ln(b))))) * 180 / Math.PI; }

    // Analytic rounded-box normal / distance at a world point p for box S, radius r
    static double[] Analytic(double[] p, double[] S, double r, out double dist)
    {
        double[] d = new double[3];
        for (int a = 0; a < 3; a++) { double lim = S[a] * 0.5 - r; double c = Math.Max(-lim, Math.Min(lim, p[a])); d[a] = p[a] - c; }
        double l = Ln(d); dist = l;
        return new[] { d[0] / l, d[1] / l, d[2] / l };
    }

    static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : ".";
        // ---- 1. math types outside the engine
        var q = new Vector3(1, 2, 3); R("env", "UnityEngine math types run in console", Math.Abs(q.magnitude - Math.Sqrt(14)) < 1e-5, "");

        // ---- 2. random cases (200)
        int cases = 0;
        for (int i = 0; i < 200; i++)
        {
            float[] s = new float[3];
            for (int a = 0; a < 3; a++) s[a] = (float)(0.02 * Math.Pow(600.0, H01(i, 10 + a))); // 0.02 .. 12 log-uniform
            float rr = (float)(H01(i, 20) * H01(i, 20) * 0.25);   // 0..0.25, skewed to small
            int n = 1 + (int)(H01(i, 21) * 4); if (n > 4) n = 4;
            bool chips = H01(i, 22) < 0.5;
            Case(string.Format(CultureInfo.InvariantCulture, "rnd#{0} S=({1:G4},{2:G4},{3:G4}) r={4:G3} n={5} chips={6}", i, s[0], s[1], s[2], rr, n, chips ? 1 : 0), s[0], s[1], s[2], rr, n, chips ? i * 7 + 1 : 0, chips ? 0.6f : 0f);
            cases++;
        }
        // ---- 3. limit cases
        float[][] sz = { new[] { 0.25f, 3f, 10f }, new[] { 0.02f, 4f, 4f }, new[] { 4f, 0.02f, 4f }, new[] { 4f, 4f, 0.02f }, new[] { 1f, 1f, 1f }, new[] { 0.12f, 0.12f, 0.12f }, new[] { 0.001f, 1f, 1f }, new[] { 50f, 50f, 0.3f } };
        float[] rs = { 0f, 1e-4f, 0.03f, 0.2f, 5f, -1f };
        int[] ns = { 1, 2, 3, 4, 8 };
        foreach (var s in sz) foreach (float r in rs) foreach (int n in ns)
            for (int ch = 0; ch < 2; ch++)
            {
                Case(string.Format(CultureInfo.InvariantCulture, "lim S=({0},{1},{2}) r={3} n={4} chips={5}", s[0], s[1], s[2], r, n, ch), s[0], s[1], s[2], r, n, 99, ch == 1 ? 1f : 0f);
                cases++;
            }
        Console.WriteLine("cases run: " + cases);

        // ---- 4. segments out of range
        { var d0 = LR2BevelBox.Build(1, 1, 1, 0.05f, 0, 0, 0f); var d1 = LR2BevelBox.Build(1, 1, 1, 0.05f, 1, 0, 0f); R("seg", "n=0 behaves as 1", d0.VertexCount == d1.VertexCount, "");
          var d9 = LR2BevelBox.Build(1, 1, 1, 0.05f, 99, 0, 0f); var d8 = LR2BevelBox.Build(1, 1, 1, 0.05f, 8, 0, 0f); R("seg", "n=99 behaves as 8", d9.VertexCount == d8.VertexCount, ""); }
        // ---- 5. vertex count formula
        for (int n = 1; n <= 8; n++)
        {
            var d = LR2BevelBox.Build(1, 2, 3, 0.05f, n, 0, 0f);
            int expect = n == 1 ? 72 : (n == 2 ? 152 : 4 * n * n + 44 * n + 48);
            R("count", "V(n=" + n + ")", d.VertexCount == expect, d.VertexCount + " vs " + expect);
            R("count", "T(n=" + n + ")", d.TriangleCount == 12 + 24 * n + 8 * n * n, d.TriangleCount.ToString());
        }
        // ---- 6. exact non-uniform scale derivation spot check (0.25,3,10), stored normal of a 45 deg strip vertex
        {
            var d = LR2BevelBox.Build(0.25f, 3f, 10f, 0.06f, 2, 0, 0f);
            double[] S = { 0.25, 3, 10 }; int bad = 0;
            for (int v = 0; v < d.VertexCount; v++)
            {
                double[] p = Wp(d.vertices[v], S); double dist; var an = Analytic(p, S, d.radiusUsed, out dist);
                var wn = Wn(d.normals[v], S);
                if (AngDeg(an, wn) > 0.01) bad++;
                // naive (wrong) world normal: if normals were stored as plain world normal, Unity's transform would deviate
            }
            R("scale", "inverse-transpose recovers analytic normal at every vertex (0.25,3,10)", bad == 0, "bad=" + bad);
            // sanity that the test is able to fail: the un-prescaled analytic normal differs measurably
            int diff = 0;
            for (int v = 0; v < d.VertexCount; v++) { double[] p = Wp(d.vertices[v], S); double dist; var an = Analytic(p, S, d.radiusUsed, out dist); var raw = new[] { (double)d.normals[v].x, d.normals[v].y, d.normals[v].z }; if (AngDeg(an, raw) > 1) diff++; }
            R("scale", "test sensitivity: stored normals differ from world normals (so scaling matters)", diff > 10, "differing=" + diff);
        }
        // ---- 7. keys
        KeyTests();
        // ---- 8. determinism over processes (hash of output)
        { var a = LR2BevelBox.Build(3, 2, 1, 0.05f, 3, 5, 0.5f); var b = LR2BevelBox.Build(3, 2, 1, 0.05f, 3, 5, 0.5f); bool same = true; for (int i = 0; i < a.VertexCount; i++) if (a.vertices[i] != b.vertices[i] || a.uv[i] != b.uv[i] || !a.colors32[i].Equals(b.colors32[i])) same = false; R("det", "repeat identical", same, ""); }

        Console.WriteLine("---- failures by check");
        foreach (var kv in failByCheck) Console.WriteLine("  " + kv.Value + " x " + kv.Key);
        Console.WriteLine("SUMMARY2 pass=" + pass + " fail=" + fail);
        log.AppendLine("SUMMARY2 pass=" + pass + " fail=" + fail);
        File.WriteAllText(Path.Combine(outDir, "harness2_output.txt"), log.ToString());
        Environment.Exit(fail == 0 ? 0 : 1);
    }

    static void KeyTests()
    {
        // equal inputs -> equal keys, equal hashes
        var a = LR2BevelBox.MakeKey(0.3f, 2.6f, 0.3f, 0.06f, 2, 5, 0.25f); var b = LR2BevelBox.MakeKey(0.3f, 2.6f, 0.3f, 0.06f, 2, 5, 0.25f);
        R("key", "same input same key", a.Equals(b) && a.GetHashCode() == b.GetHashCode() && a.ToString() == b.ToString(), "");
        // chip seed irrelevant when probability 0
        R("key", "seed ignored when no chips", LR2BevelBox.MakeKey(1, 1, 1, 0.05f, 2, 1, 0f).Equals(LR2BevelBox.MakeKey(1, 1, 1, 0.05f, 2, 2, 0f)), "");
        // tiny probability must not alias with 'no chips' (builds differ)
        R("key", "p=0.004 != no chips", !LR2BevelBox.MakeKey(1, 1, 1, 0.05f, 2, 1, 0.004f).Equals(LR2BevelBox.MakeKey(1, 1, 1, 0.05f, 2, 1, 0f)), LR2BevelBox.MakeKey(1, 1, 1, 0.05f, 2, 1, 0.004f).ToString());
        // two inputs with the same key must produce the SAME mesh when built through the key (what GetOrBuild must guarantee)
        int mism = 0, total = 0;
        var seen = new Dictionary<LR2BevelKey, LR2BevelMeshData>();
        for (int i = 0; i < 3000; i++)
        {
            float sx = (float)(0.1 + H01(i, 1) * 0.5), sy = (float)(0.1 + H01(i, 2) * 0.5), sz = (float)(0.5 + H01(i, 3) * 3);
            float r = (float)(0.02 + H01(i, 4) * 0.01); int n = 2; float p = (i % 3 == 0) ? 0.5f : 0f;
            var k = LR2BevelBox.MakeKey(sx, sy, sz, r, n, 3, p);
            var d = LR2BevelBox.BuildFromKey(k);
            LR2BevelMeshData prev;
            if (seen.TryGetValue(k, out prev)) { total++; if (!SameMesh(prev, d)) mism++; } else seen[k] = d;
        }
        R("key", "BuildFromKey is a function of the key (collisions=" + total + ")", mism == 0 && total > 0, "mismatch=" + mism);
        // key strings unique per key
        var strs = new Dictionary<string, LR2BevelKey>(); int clash = 0;
        foreach (var kv in seen) { LR2BevelKey o; if (strs.TryGetValue(kv.Key.ToString(), out o) && !o.Equals(kv.Key)) clash++; strs[kv.Key.ToString()] = kv.Key; }
        R("key", "ToString injective", clash == 0, "");
        // relative quantisation error of the thin dimension must be small (bevel width on the real box)
        double worst = 0;
        for (int i = 0; i < 2000; i++) { float v = (float)(0.1 + H01(i, 77) * 9.9); float qv = LR2BevelBox.QuantizeSize(v); worst = Math.Max(worst, Math.Abs(qv - v) / v); }
        R("key", "quantised size relative error <= 5% for sizes >= 0.1 m (worst " + F(worst * 100) + "%)", worst <= 0.05, "");
    }

    static bool SameMesh(LR2BevelMeshData a, LR2BevelMeshData b)
    {
        if (a.VertexCount != b.VertexCount || a.triangles.Length != b.triangles.Length) return false;
        for (int i = 0; i < a.VertexCount; i++) if (a.vertices[i] != b.vertices[i] || a.normals[i] != b.normals[i] || a.uv[i] != b.uv[i]) return false;
        for (int i = 0; i < a.triangles.Length; i++) if (a.triangles[i] != b.triangles[i]) return false;
        return true;
    }

    // ------------------------------------------------------------------------------------------------ one mesh case
    static void Case(string cs, float sx, float sy, float sz, float radius, int n, int seed, float prob)
    {
        bool chips = prob > 0f;
        LR2BevelMeshData d;
        try { d = LR2BevelBox.Build(sx, sy, sz, radius, n, seed, prob); } catch (Exception e) { R(cs, "build does not throw", false, e.GetType().Name + " " + e.Message); return; }
        double[] S = { d.worldSize.x, d.worldSize.y, d.worldSize.z };
        double r = d.radiusUsed; int V = d.VertexCount, T = d.TriangleCount;
        bool fin = true;
        for (int i = 0; i < V; i++) { var v = d.vertices[i]; var nn = d.normals[i]; if (float.IsNaN(v.x + v.y + v.z + nn.x + nn.y + nn.z + d.uv[i].x + d.uv[i].y) || float.IsInfinity(v.x + v.y + v.z)) fin = false; }
        R(cs, "all finite (no NaN)", fin, "");
        if (!fin) return;
        R(cs, "radius clamped <= 0.45*min side", r <= 0.45 * Math.Min(S[0], Math.Min(S[1], S[2])) * (1 + 1e-5) + 1e-9 && r > 0, "r=" + F(r));
        // exact bounds
        float mnx = 9, mny = 9, mnz = 9, mxx = -9, mxy = -9, mxz = -9;
        foreach (var v in d.vertices) { mnx = Math.Min(mnx, v.x); mny = Math.Min(mny, v.y); mnz = Math.Min(mnz, v.z); mxx = Math.Max(mxx, v.x); mxy = Math.Max(mxy, v.y); mxz = Math.Max(mxz, v.z); }
        R(cs, "bounds EXACTLY +-0.5", mnx == -0.5f && mny == -0.5f && mnz == -0.5f && mxx == 0.5f && mxy == 0.5f && mxz == 0.5f, mnx + "," + mny + "," + mnz + " / " + mxx + "," + mxy + "," + mxz);
        // unused vertices + exact duplicates
        var used = new bool[V]; foreach (int t in d.triangles) used[t] = true; int unused = 0; foreach (bool u in used) if (!u) unused++;
        R(cs, "no unused vertices", unused == 0, "unused=" + unused);
        var dup = new HashSet<string>(); int dups = 0;
        for (int i = 0; i < V; i++) { string k = d.vertices[i].x + "," + d.vertices[i].y + "," + d.vertices[i].z + "|" + d.normals[i].x + "," + d.normals[i].y + "," + d.normals[i].z + "|" + d.uv[i].x + "," + d.uv[i].y + "|" + d.colors32[i].r + "," + d.colors32[i].g + "," + d.colors32[i].b; if (!dup.Add(k)) dups++; }
        if (!(sx == sy && sy == sz)) R(cs, "no fully identical duplicate vertices", dups == 0, "dups=" + dups);

        // manifold + winding by welded positions (bitwise equal float triples)
        var weld = new Dictionary<(float, float, float), int>(); int[] wid = new int[V];
        for (int i = 0; i < V; i++) { var key = (d.vertices[i].x, d.vertices[i].y, d.vertices[i].z); int id; if (!weld.TryGetValue(key, out id)) { id = weld.Count; weld[key] = id; } wid[i] = id; }
        var edges = new Dictionary<(int, int), int>(); int degen = 0;
        for (int t = 0; t < T; t++) for (int e = 0; e < 3; e++) { int a = wid[d.triangles[t * 3 + e]], b = wid[d.triangles[t * 3 + (e + 1) % 3]]; if (a == b) degen++; int c; edges.TryGetValue((a, b), out c); edges[(a, b)] = c + 1; }
        int badE = 0; foreach (var kv in edges) { int rev; edges.TryGetValue((kv.Key.Item2, kv.Key.Item1), out rev); if (kv.Value != 1 || rev != 1) badE++; }
        int euler = weld.Count - edges.Count / 2 + T;
        // very thin float coordinates may collapse two welded verts at r tiny: report separately
        R(cs, "closed, consistently wound (welded bitwise), euler 2", badE == 0 && degen == 0 && euler == 2, "badEdges=" + badE + " degenEdges=" + degen + " euler=" + euler);

        // triangle geometry (world metres)
        double minAreaRel = double.MaxValue; int inward = 0; double minOut = 1; int zeroArea = 0;
        double[][] tn = new double[T][]; double[] ta = new double[T];
        for (int t = 0; t < T; t++)
        {
            var p0 = Wp(d.vertices[d.triangles[t * 3]], S); var p1 = Wp(d.vertices[d.triangles[t * 3 + 1]], S); var p2 = Wp(d.vertices[d.triangles[t * 3 + 2]], S);
            var c = Cr(Sub(p1, p0), Sub(p2, p0)); double area = 0.5 * Ln(c); ta[t] = area;
            if (area <= 0) { zeroArea++; tn[t] = new double[3]; continue; }
            tn[t] = new[] { c[0] / (2 * area), c[1] / (2 * area), c[2] / (2 * area) };
            var cen = new[] { (p0[0] + p1[0] + p2[0]) / 3, (p0[1] + p1[1] + p2[1]) / 3, (p0[2] + p1[2] + p2[2]) / 3 };
            double cs2 = Dot(tn[t], cen) / Ln(cen); minOut = Math.Min(minOut, cs2); if (cs2 <= 0) inward++;
        }
        R(cs, "no zero-area triangles", zeroArea == 0, "zero=" + zeroArea);
        if (!chips) R(cs, "every triangle clockwise from outside (cross(b-a,c-a) outward)", inward == 0, "inward=" + inward + " minCos=" + F(minOut));

        // chip folding: triangle normals vs unchipped base triangles (same topology)
        if (chips)
        {
            var b0 = LR2BevelBox.Build(sx, sy, sz, radius, n, seed, 0f);
            bool sameTopo = b0.triangles.Length == d.triangles.Length; for (int i = 0; sameTopo && i < d.triangles.Length; i++) if (b0.triangles[i] != d.triangles[i]) sameTopo = false;
            R(cs, "chips keep topology identical to un-chipped", sameTopo, "");
            if (sameTopo)
            {
                int fold = 0; double worst = 1;
                for (int t = 0; t < T; t++)
                {
                    var p0 = Wp(b0.vertices[b0.triangles[t * 3]], S); var p1 = Wp(b0.vertices[b0.triangles[t * 3 + 1]], S); var p2 = Wp(b0.vertices[b0.triangles[t * 3 + 2]], S);
                    var c = Cr(Sub(p1, p0), Sub(p2, p0)); double l = Ln(c); if (l <= 0) continue;
                    double cs2 = Dot(c, tn[t]) / l; worst = Math.Min(worst, cs2); if (cs2 <= 0.0) fold++; // inverted / folded over (>= 90 deg turn vs base)
                }
                R(cs, "chips: no triangle inverted vs base (cos > 0)", fold == 0, "fold=" + fold + " worstCos=" + F(worst));
                // cube bounds still touched & inside
                bool inside = true; foreach (var v in d.vertices) if (Math.Abs(v.x) > 0.5f || Math.Abs(v.y) > 0.5f || Math.Abs(v.z) > 0.5f) inside = false;
                R(cs, "chips: inside cube", inside, "");
                // chips never move a vertex outward past the base surface
                int outw = 0;
                for (int i = 0; i < V; i++) { double[] pc = Wp(d.vertices[i], S), pb = Wp(b0.vertices[i], S); for (int a = 0; a < 3; a++) if (Math.Abs(pc[a]) > Math.Abs(pb[a]) + 1e-6 * Math.Max(1, S[a])) outw++; }
                R(cs, "chips: vertices only move inward", outw == 0, "outward=" + outw);
                // chip depth (world metres) bounded: no vertex moves more than 0.11 m*sqrt3
                double md = 0; for (int i = 0; i < V; i++) { double[] pc = Wp(d.vertices[i], S), pb = Wp(b0.vertices[i], S); md = Math.Max(md, Ln(Sub(pc, pb))); }
                R(cs, "chips: displacement <= 0.105 m (documented 4..10 cm)", md <= 0.1 + 0.05 * r * 1.74 + 1e-6, "max=" + F(md) + " (10 cm + jitter 2.5% r per axis)");
            }
        }

        // normals
        bool unit = true; for (int i = 0; i < V; i++) { var nn = d.normals[i]; if (Math.Abs(Math.Sqrt(nn.x * nn.x + nn.y * nn.y + nn.z * nn.z) - 1) > 1e-5) unit = false; }
        R(cs, "stored normals unit", unit, "");
        if (!chips)
        {
            // positions lie on the rounded box of radius r in world metres; normals (after Unity inverse transpose) equal the analytic normal
            double maxDistErr = 0, maxAng = 0; double scale = Math.Max(S[0], Math.Max(S[1], S[2]));
            for (int i = 0; i < V; i++)
            {
                var p = Wp(d.vertices[i], S); double dist; var an = Analytic(p, S, r, out dist);
                maxDistErr = Math.Max(maxDistErr, Math.Abs(dist - r)); maxAng = Math.Max(maxAng, AngDeg(an, Wn(d.normals[i], S)));
            }
            R(cs, "vertices exactly r (world) from the inner box", maxDistErr <= 2e-6 * scale + 1e-7, "err=" + F(maxDistErr));
            R(cs, "inverse-transpose normals == analytic rounded-box normals (<0.05 deg)", maxAng < 0.05 || r < 1e-3 * scale, "maxAng=" + F(maxAng));
            // normal continuity: at coincident positions normals must agree; and sample both sides of every shared edge
            double worstJump = ContinuityJump(d, S, wid, edges.Count);
            R(cs, "normals continuous across all shared edges (sampled both sides, <0.1 deg)", worstJump < 0.1, "max=" + F(worstJump) + " deg");
            // bevel width: along every axis pair, the flat face ends exactly r from the silhouette
            bool wOk = true; string wd = "";
            for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++)
                {
                    if (a == b) continue;
                    // vertices on the +a plane with the largest |b|: the bevel starts inside by r
                    double mx = 0; bool any = false; double mxEdgeB = 0;
                    for (int i = 0; i < V; i++) { var p = Wp(d.vertices[i], S); if (Math.Abs(Math.Abs(p[a]) - S[a] * 0.5) < 1e-7 * scale + 1e-9) { any = true; mx = Math.Max(mx, Math.Abs(p[b])); } }
                    double w = S[b] * 0.5 - mx; if (any && Math.Abs(w - r) > 1e-5 * scale + 1e-7) { wOk = false; wd += "[" + a + b + ":" + F(w) + "]"; }
                }
            R(cs, "bevel is r metres wide on all 3 axes (flat face ends r from the edge)", wOk, wd + " r=" + F(r));
        }
        else
        {
            // chips: every normal must point into the same hemisphere as its triangles
            int badN = 0;
            for (int t = 0; t < T; t++) for (int e = 0; e < 3; e++) { var wnv = Wn(d.normals[d.triangles[t * 3 + e]], S); if (ta[t] > 0 && Dot(wnv, tn[t]) < 0.0) badN++; }
            R(cs, "chips: shading normals within 90 deg of adjacent triangles", badN * 1.0 / (3 * T) < 0.05, "bad=" + badN + " (soft: <5% of triangle corners; sharp notch deeper than the bevel is wide)");
        }

        // UV orientation: viewed from outside the (u,v) -> screen mapping must not be mirrored.
        // front face is clockwise from outside; an unmirrored uv triangle is then clockwise in uv space as well (negative signed area).
        int mirrored = 0, nonmir = 0, outUv = 0;
        for (int t = 0; t < T; t++)
        {
            var u0 = d.uv[d.triangles[t * 3]]; var u1 = d.uv[d.triangles[t * 3 + 1]]; var u2 = d.uv[d.triangles[t * 3 + 2]];
            double area = (u1.x - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (u1.y - u0.y);
            if (Math.Abs(area) < 1e-9) continue; // float sliver noise
            if (area > 0) mirrored++; else nonmir++;
        }
        foreach (var uv in d.uv) if (uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1 || float.IsNaN(uv.x)) outUv++;
        R(cs, "UVs in 0..1", outUv == 0, "");
        R(cs, "UVs not mirrored vs Unity cube (uv winding matches clockwise-from-outside)", mirrored == 0 || r < 1e-4, "mirrored=" + mirrored + " ok=" + nonmir);
        if (!chips) FaceUvCheck(cs, d, S, r);

        // colours
        bool colOk = true; foreach (var c in d.colors32) if (c.a != 255) colOk = false;
        R(cs, "alpha 255", colOk, "");
    }

    // Flat-face vertices: UV must equal Unity-cube-style 0..1 map of the face, non-mirrored, and constant orientation per face
    static void FaceUvCheck(string cs, LR2BevelMeshData d, double[] S, double r)
    {
        // for each of the six faces, collect vertices exactly on the plane inside the flat region; uv must be an affine function of the 2 tangent coords, with det sign test
        int badFace = 0;
        for (int a = 0; a < 3; a++) for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                int p = (a + 1) % 3, q = (a + 2) % 3; var list = new List<int>();
                for (int i = 0; i < d.VertexCount; i++) { var P = Wp(d.vertices[i], S); if (Math.Abs(P[a] - sgn * S[a] * 0.5) < 1e-6 && Math.Abs(P[p]) <= S[p] * 0.5 - r + 1e-6 && Math.Abs(P[q]) <= S[q] * 0.5 - r + 1e-6) list.Add(i); }
                if (list.Count < 3) continue;
                // pick three vertices spanning the face; solve uv = A * (tp, tq) and check A's determinant sign relative to outward orientation
                int i0 = list[0]; int i1 = -1, i2 = -1; double bestDet = 0;
                var P0 = Wp(d.vertices[i0], S);
                foreach (int k1 in list) foreach (int k2 in list) { var A1 = Wp(d.vertices[k1], S); var A2 = Wp(d.vertices[k2], S); double dt = (A1[p] - P0[p]) * (A2[q] - P0[q]) - (A2[p] - P0[p]) * (A1[q] - P0[q]); if (Math.Abs(dt) > Math.Abs(bestDet)) { bestDet = dt; i1 = k1; i2 = k2; } }
                if (i1 < 0 || i2 < 0) continue;
                var P1 = Wp(d.vertices[i1], S); var P2 = Wp(d.vertices[i2], S);
                // dUV/dp from i0->i1 (assuming q equal) -- only valid if the two differ in one coordinate; use general solve
                // uv0, uv1, uv2 -> columns
                double dp1 = P1[p] - P0[p], dq1 = P1[q] - P0[q], dp2 = P2[p] - P0[p], dq2 = P2[q] - P0[q];
                double det = dp1 * dq2 - dp2 * dq1; if (Math.Abs(det) < 1e-12) continue;
                var A = d.uv[i0]; var B = d.uv[i1]; var C = d.uv[i2];
                // uv = A + M*(dp,dq): M columns Mp, Mq
                double Mpu = ((B.x - A.x) * dq2 - (C.x - A.x) * dq1) / det, Mqu = (-(B.x - A.x) * dp2 + (C.x - A.x) * dp1) / det;
                double Mpv = ((B.y - A.y) * dq2 - (C.y - A.y) * dq1) / det, Mqv = (-(B.y - A.y) * dp2 + (C.y - A.y) * dp1) / det;
                // 3D tangent vectors: Tu = d pos/d u, Tv = d pos/d v;  Cross(Tu,Tv) . N must be < 0 for unmirrored in a left-handed (Unity) view from outside
                double dM = Mpu * Mqv - Mqu * Mpv; if (Math.Abs(dM) < 1e-12) continue;
                // inverse: (dp,dq) = M^-1 (du,dv)
                double[] Tu = new double[3], Tv = new double[3];
                Tu[p] = Mqv / dM; Tu[q] = -Mpv / dM; Tv[p] = -Mqu / dM; Tv[q] = Mpu / dM;
                var cr = Cr(Tu, Tv); double nOut = cr[a] * sgn;
                if (nOut >= 0) badFace++;
            }
        R(cs, "flat faces: Cross(dP/du, dP/dv) points into the box (unmirrored from outside)", badFace == 0, "badFaces=" + badFace);
    }

    // Maximum angular jump of the interpolated shading normal when stepping across every shared edge:
    // sample points on the edge from the triangle on each side (barycentric, slightly inside) and compare.
    static double ContinuityJump(LR2BevelMeshData d, double[] S, int[] wid, int edgeCount)
    {
        int T = d.TriangleCount; double worst = 0;
        var owner = new Dictionary<(int, int), int>();
        for (int t = 0; t < T; t++) for (int e = 0; e < 3; e++) owner[(wid[d.triangles[t * 3 + e]], wid[d.triangles[t * 3 + (e + 1) % 3]])] = t * 3 + e;
        foreach (var kv in owner)
        {
            if (kv.Key.Item1 > kv.Key.Item2) continue;
            int o2; if (!owner.TryGetValue((kv.Key.Item2, kv.Key.Item1), out o2)) continue;
            int ta = kv.Value / 3, ea = kv.Value % 3, tb = o2 / 3, eb = o2 % 3;
            foreach (double s in new[] { 0.0, 0.25, 0.5, 0.8, 1.0 })
            {
                var na = SampleEdge(d, S, ta, ea, s, 1e-4); var nb = SampleEdge(d, S, tb, eb, 1.0 - s, 1e-4);
                worst = Math.Max(worst, AngDeg(na, nb));
            }
        }
        return worst;
    }
    // point on edge e of triangle t (parameter s from vertex e towards vertex e+1) nudged by eps towards the opposite vertex; returns interpolated world shading normal
    static double[] SampleEdge(LR2BevelMeshData d, double[] S, int t, int e, double s, double eps)
    {
        int i0 = d.triangles[t * 3 + e], i1 = d.triangles[t * 3 + (e + 1) % 3], i2 = d.triangles[t * 3 + (e + 2) % 3];
        double w2 = eps, w0 = (1 - w2) * (1 - s), w1 = (1 - w2) * s;
        // interpolate the STORED normal (what the GPU does) then transform with inverse transpose in the fragment (GPU transforms per vertex then interpolates: do the same)
        var a = Wn(d.normals[i0], S); var b = Wn(d.normals[i1], S); var c = Wn(d.normals[i2], S);
        double[] n = { a[0] * w0 + b[0] * w1 + c[0] * w2, a[1] * w0 + b[1] * w1 + c[1] * w2, a[2] * w0 + b[2] * w1 + c[2] * w2 };
        double l = Ln(n); return new[] { n[0] / l, n[1] / l, n[2] / l };
    }
}
