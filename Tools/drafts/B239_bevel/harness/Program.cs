using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using LR2.EditorTools;

static class Program
{
    static int pass, fail;
    static StringBuilder log = new StringBuilder();
    static void Report(string cs, string check, bool ok, string detail)
    {
        if (ok) pass++; else fail++;
        string line = (ok ? "PASS " : "FAIL ") + cs + " | " + check + (detail.Length > 0 ? " | " + detail : "");
        Console.WriteLine(line); log.AppendLine(line);
    }
    static double[] W(Vector3 u, double[] S) { return new double[] { u.x * S[0], u.y * S[1], u.z * S[2] }; }
    static double[] Cross(double[] a, double[] b) { return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }
    static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
    static double Len(double[] a) { return Math.Sqrt(Dot(a, a)); }

    static void Main(string[] args)
    {
        float[][] sizes = { new[] { 1f, 1f, 1f }, new[] { 0.25f, 3f, 10f }, new[] { 10f, 0.2f, 8f }, new[] { 0.3f, 2.6f, 0.3f }, new[] { 0.12f, 0.12f, 4f }, new[] { 6f, 3f, 0.25f } };
        float[] radii = { 0.025f, 0.06f };
        int[] segs = { 1, 2, 3 };
        var counts = new SortedDictionary<string, int>();
        foreach (var sz in sizes)
            foreach (var rad in radii)
                foreach (int n in segs)
                    for (int chip = 0; chip < 2; chip++)
                    {
                        var d = LR2BevelBox.Build(sz[0], sz[1], sz[2], rad, n, 12345, chip == 1 ? 0.5f : 0f);
                        string cs = string.Format(CultureInfo.InvariantCulture, "size=({0},{1},{2}) r={3} n={4} chips={5}", sz[0], sz[1], sz[2], rad, n, chip);
                        Check(cs, d, chip == 1);
                        counts[string.Format(CultureInfo.InvariantCulture, "n={0} chips={1} size=({2},{3},{4}) r={5}", n, chip, sz[0], sz[1], sz[2], rad)] = d.VertexCount;
                    }
        Console.WriteLine("---- vertex counts");
        foreach (var kv in counts) Console.WriteLine(kv.Key + " -> " + kv.Value);
        for (int nn = 1; nn <= 8; nn++) Console.WriteLine("V(n=" + nn + ")=" + LR2BevelBox.Build(1, 1, 1, 0.05f, nn, 0, 0f).VertexCount + " tris=" + LR2BevelBox.Build(1, 1, 1, 0.05f, nn, 0, 0f).TriangleCount);
        // key helper
        var k1 = LR2BevelBox.MakeKey(1.01f, 2.99f, 10f, 0.05f, 2, 0, 0f);
        var k2 = LR2BevelBox.MakeKey(1.02f, 3.01f, 10.02f, 0.05f, 2, 77, 0f);
        Report("keys", "equal sizes inside one quantisation cell (1 cm <1 m, 5 cm >=1 m) share key", k1.Equals(k2) && k1.GetHashCode() == k2.GetHashCode(), k1.ToString());
        var k3 = LR2BevelBox.MakeKey(1.2f, 3f, 10f, 0.05f, 2, 0, 0f);
        Report("keys", "different size gives different key", !k1.Equals(k3), k3.ToString());
        // determinism
        var a1 = LR2BevelBox.Build(6, 3, 0.25f, 0.06f, 3, 99, 0.5f); var a2 = LR2BevelBox.Build(6, 3, 0.25f, 0.06f, 3, 99, 0.5f);
        bool same = a1.vertices.Length == a2.vertices.Length;
        for (int i = 0; same && i < a1.vertices.Length; i++) same = a1.vertices[i] == a2.vertices[i] && a1.normals[i] == a2.normals[i];
        Report("determinism", "same inputs same output", same, "");
        string dir = args.Length > 0 ? args[0] : ".";
        WriteObj(Path.Combine(dir, "case_tall_pillar_0.3x2.6x0.3_r0.06_n2.obj"), LR2BevelBox.Build(0.3f, 2.6f, 0.3f, 0.06f, 2, 0, 0f));
        WriteObj(Path.Combine(dir, "case_wall_6x3x0.25_r0.06_n3_chips.obj"), LR2BevelBox.Build(6f, 3f, 0.25f, 0.06f, 3, 4242, 0.6f));
        Console.WriteLine("SUMMARY pass=" + pass + " fail=" + fail);
        log.AppendLine("SUMMARY pass=" + pass + " fail=" + fail);
        File.WriteAllText(Path.Combine(dir, "harness_output.txt"), log.ToString());
        Environment.Exit(fail == 0 ? 0 : 1);
    }

    static void Check(string cs, LR2BevelMeshData d, bool chips)
    {
        int n_ = d.segments; Check2(cs, d, chips, n_);
    }
    static void Check2(string cs, LR2BevelMeshData d, bool chips, int n_)
    {
        double[] S = { d.worldSize.x, d.worldSize.y, d.worldSize.z };
        double r = d.radiusUsed;
        int V = d.VertexCount, T = d.TriangleCount;
        // 0 structure
        bool st = d.normals.Length == V && d.uv.Length == V && d.colors32.Length == V && d.triangles.Length % 3 == 0;
        foreach (int t in d.triangles) if (t < 0 || t >= V) st = false;
        Report(cs, "arrays", st, "verts=" + V + " tris=" + T);
        // 1 bounds
        Vector3 mn = d.vertices[0], mx = d.vertices[0];
        foreach (var v in d.vertices) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
        double bd = Math.Max(Math.Max(Math.Abs(mn.x + 0.5), Math.Abs(mn.y + 0.5)), Math.Max(Math.Abs(mn.z + 0.5), Math.Max(Math.Abs(mx.x - 0.5), Math.Max(Math.Abs(mx.y - 0.5), Math.Abs(mx.z - 0.5)))));
        Report(cs, "bounds==unit cube", bd < 1e-6, "dev=" + bd.ToString("E1", CultureInfo.InvariantCulture));
        // 2 inside
        bool inside = true;
        foreach (var v in d.vertices) if (Math.Abs(v.x) > 0.5 || Math.Abs(v.y) > 0.5 || Math.Abs(v.z) > 0.5) inside = false;
        Report(cs, "vertices inside cube", inside, "");
        // 3 manifold via welded positions
        var weld = new Dictionary<(long, long, long), int>();
        int[] wid = new int[V];
        for (int i = 0; i < V; i++)
        {
            var key = ((long)Math.Round(d.vertices[i].x * 1e7), (long)Math.Round(d.vertices[i].y * 1e7), (long)Math.Round(d.vertices[i].z * 1e7));
            int id; if (!weld.TryGetValue(key, out id)) { id = weld.Count; weld[key] = id; }
            wid[i] = id;
        }
        var edges = new Dictionary<(int, int), int>();
        bool degenIdx = false;
        for (int t = 0; t < T; t++)
            for (int e = 0; e < 3; e++)
            {
                int a = wid[d.triangles[t * 3 + e]], b = wid[d.triangles[t * 3 + (e + 1) % 3]];
                if (a == b) degenIdx = true;
                int c; edges.TryGetValue((a, b), out c); edges[(a, b)] = c + 1;
            }
        bool closed = !degenIdx; int bad = 0;
        foreach (var kv in edges)
        {
            int rev; edges.TryGetValue((kv.Key.Item2, kv.Key.Item1), out rev);
            if (kv.Value != 1 || rev != 1) { closed = false; bad++; }
        }
        int Vw = weld.Count, E = edges.Count / 2;
        Report(cs, "closed manifold, consistent winding", closed, "weldedV=" + Vw + " E=" + E + " F=" + T + " euler=" + (Vw - E + T) + (bad > 0 ? " badEdges=" + bad : ""));
        // 4 outward, 5 area
        int inward = 0; double minArea = double.MaxValue; double worstDot = 1;
        double[][] tn = new double[T][];
        for (int t = 0; t < T; t++)
        {
            var p0 = W(d.vertices[d.triangles[t * 3]], S); var p1 = W(d.vertices[d.triangles[t * 3 + 1]], S); var p2 = W(d.vertices[d.triangles[t * 3 + 2]], S);
            var u = new[] { p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2] }; var v = new[] { p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2] };
            var cr = Cross(u, v); double area = 0.5 * Len(cr); if (area < minArea) minArea = area;
            var n = area > 0 ? new[] { cr[0] / (2 * area), cr[1] / (2 * area), cr[2] / (2 * area) } : new double[3];
            tn[t] = n;
            var c = new[] { (p0[0] + p1[0] + p2[0]) / 3, (p0[1] + p1[1] + p2[1]) / 3, (p0[2] + p1[2] + p2[2]) / 3 };
            double dd = Dot(n, c) / Math.Max(Len(c), 1e-12);
            if (dd < worstDot) worstDot = dd;
            if (chips ? dd < -0.35 : dd <= 0) { inward++; if (Environment.GetEnvironmentVariable("DBG") != null && inward < 3) Console.WriteLine("  bad tri " + p0[0].ToString("F3") + "," + p0[1].ToString("F3") + "," + p0[2].ToString("F3") + " / " + p1[0].ToString("F3") + "," + p1[1].ToString("F3") + "," + p1[2].ToString("F3") + " / " + p2[0].ToString("F3") + "," + p2[1].ToString("F3") + "," + p2[2].ToString("F3")); }
        }
        Report(cs, "triangles face away from centre" + (chips ? " (notch tolerance cos>-0.35)" : ""), inward == 0, "bad=" + inward + " minCos=" + worstDot.ToString("F3", CultureInfo.InvariantCulture));
        Report(cs, "min triangle area >= 1e-10", minArea >= 1e-10, "min=" + minArea.ToString("E2", CultureInfo.InvariantCulture));
        // 6 normals
        bool unit = true; double maxAng = 0; int angBad = 0; double angLim = chips ? 90 : (n_ == 1 ? 55.0 : (n_ == 2 ? 36.0 : 35.0));
        var wn = new double[V][];
        for (int i = 0; i < V; i++)
        {
            var ns = d.normals[i];
            var m = new[] { ns.x / S[0], ns.y / S[1], ns.z / S[2] }; // normalize(S^-1 n), the way Unity transforms normals
            double l = Len(m); m = new[] { m[0] / l, m[1] / l, m[2] / l }; wn[i] = m;
            if (Math.Abs(Len(new double[] { ns.x, ns.y, ns.z }) - 1) > 1e-5) unit = false;
        }
        for (int t = 0; t < T; t++)
            for (int e = 0; e < 3; e++)
            {
                double c = Math.Max(-1, Math.Min(1, Dot(wn[d.triangles[t * 3 + e]], tn[t])));
                double ang = Math.Acos(c) * 180 / Math.PI; if (ang > maxAng) maxAng = ang; if (ang > angLim) { angBad++; if (Environment.GetEnvironmentVariable("DBG2") != null) { var q = W(d.vertices[d.triangles[t * 3 + e]], S); Console.WriteLine("  angbad v=" + q[0].ToString("F4") + "," + q[1].ToString("F4") + "," + q[2].ToString("F4") + " vn=" + wn[d.triangles[t * 3 + e]][0].ToString("F2") + "," + wn[d.triangles[t * 3 + e]][1].ToString("F2") + "," + wn[d.triangles[t * 3 + e]][2].ToString("F2") + " tn=" + tn[t][0].ToString("F2") + "," + tn[t][1].ToString("F2") + "," + tn[t][2].ToString("F2")); } }
            }
        Report(cs, "stored normals unit length", unit, "");
        Report(cs, "normals within " + angLim + " deg of adjacent triangles", angBad == 0, "max=" + maxAng.ToString("F1", CultureInfo.InvariantCulture) + " bad=" + angBad);
        // flat face vertices: exact axis
        int flatN = 0, flatBad = 0;
        for (int i = 0; i < V; i++)
        {
            var p = W(d.vertices[i], S);
            for (int a = 0; a < 3; a++)
            {
                if (Math.Abs(Math.Abs(p[a]) - S[a] / 2) > 1e-6) continue;
                int b = (a + 1) % 3, c2 = (a + 2) % 3;
                if (Math.Abs(p[b]) > S[b] / 2 - r + 1e-6 || Math.Abs(p[c2]) > S[c2] / 2 - r + 1e-6) continue;
                flatN++;
                double s = Math.Sign(p[a]);
                if (Math.Abs(wn[i][a] - s) > 1e-6 || Math.Abs(wn[i][b]) > 1e-6 || Math.Abs(wn[i][c2]) > 1e-6
                    || Math.Abs(d.normals[i][a] - s) > 1e-6) flatBad++;
            }
        }
        Report(cs, "flat-face vertices have exact axis normals", flatBad == 0, "checked=" + flatN);
        // bevel width
        string wd = ""; bool wOk = true;
        for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++)
            {
                if (a == b) continue;
                double mxp = -1; int cnt = 0;
                for (int i = 0; i < V; i++)
                {
                    var p = W(d.vertices[i], S);
                    if (Math.Abs(Math.Abs(p[a]) - S[a] / 2) > 1e-6) continue;
                    cnt++; mxp = Math.Max(mxp, Math.Abs(p[b]));
                }
                if (cnt == 0) { wd += "[" + a + b + " n/a]"; continue; }
                double w = S[b] / 2 - mxp;
                if (Math.Abs(w - r) / r > 0.02) wOk = false;
                wd += "[" + "xyz"[a] + "face," + "xyz"[b] + "edge " + (w / r).ToString("F3", CultureInfo.InvariantCulture) + "r]";
            }
        Report(cs, "bevel width == r (2%)", wOk, "r=" + r.ToString("F4", CultureInfo.InvariantCulture) + " " + wd);
        // uv + colour sanity
        bool uvOk = true; foreach (var uv in d.uv) if (uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1) uvOk = false;
        bool colOk = true; foreach (var c in d.colors32) if (c.a != 255) colOk = false;
        Report(cs, "uv in 0..1, alpha 255", uvOk && colOk, "");
    }

    static void WriteObj(string path, LR2BevelMeshData d)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("# LR2BevelBox world-space scaled, size " + d.worldSize + " r " + d.radiusUsed + " n " + d.segments);
        double[] S = { d.worldSize.x, d.worldSize.y, d.worldSize.z };
        for (int i = 0; i < d.VertexCount; i++) { var p = W(d.vertices[i], S); sb.AppendLine("v " + p[0].ToString("F5", ci) + " " + p[1].ToString("F5", ci) + " " + p[2].ToString("F5", ci)); }
        for (int i = 0; i < d.VertexCount; i++) { var n = d.normals[i]; double x = n.x / S[0], y = n.y / S[1], z = n.z / S[2]; double l = Math.Sqrt(x * x + y * y + z * z); sb.AppendLine("vn " + (x / l).ToString("F5", ci) + " " + (y / l).ToString("F5", ci) + " " + (z / l).ToString("F5", ci)); }
        for (int i = 0; i < d.VertexCount; i++) sb.AppendLine("vt " + d.uv[i].x.ToString("F5", ci) + " " + d.uv[i].y.ToString("F5", ci));
        // Unity is left-handed (clockwise front); OBJ readers expect counter-clockwise, so indices are written reversed
        for (int t = 0; t < d.TriangleCount; t++)
        {
            int a = d.triangles[t * 3] + 1, b = d.triangles[t * 3 + 1] + 1, c = d.triangles[t * 3 + 2] + 1;
            sb.AppendLine("f " + a + "/" + a + "/" + a + " " + c + "/" + c + "/" + c + " " + b + "/" + b + "/" + b);
        }
        File.WriteAllText(path, sb.ToString());
    }
}
