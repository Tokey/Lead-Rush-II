using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// The bent sheet metal of the vehicles: a loft over cross sections. A section is a line of points from the middle of the floor over
    /// one side to the middle of the roof, the other side is its mirror. Each cell of the grid gets a material or stays a hole, and a
    /// dent function moves all points, so windows, missing doors and crushed roofs are all the same thing. Seen from outside and inside.
    /// Space of a vehicle: x to the nose, y up, z to the sides, metres, y = 0 on the ground.
    /// </summary>
    internal sealed partial class DetailWrecks
    {
        /// <summary>A station of the loft: kept at all levels up to <see cref="Keep"/>.</summary>
        private struct Station { public float x; public int keep; }

        private sealed class Loft
        {
            public readonly List<Station> Stations = new List<Station>();
            /// <summary>Points of the section at x: (y, z) with z of one side, from the floor middle to the roof middle.</summary>
            public Func<float, Vector2[]> Section;
            /// <summary>The highest level that still has each point of the section.</summary>
            public int[] Keep;
            /// <summary>Material of a cell: side +1 or -1, 0 for the end faces; x and j are its station and its lower point, m its middle.
            /// Null: a hole.</summary>
            public Func<int, float, int, Vector3, DetailMat?> Cell;
            public Func<Vector3, Vector3> Bend = p => p;
            public float Thick = 0.025f;
            public DetailMat Inside = DetailMat.DarkMetal;
            /// <summary>The highest level that still has the inner side.</summary>
            public int InsideTo = 4;
            /// <summary>Close the first and the last station.</summary>
            public bool CapBack = true, CapFront = true;

            public void At(float x, int keep)
            {
                for (int i = 0; i < Stations.Count; i++)
                    if (Mathf.Abs(Stations[i].x - x) < 0.012f) { if (keep > Stations[i].keep) Stations[i] = new Station { x = Stations[i].x, keep = keep }; return; }
                int k = 0; while (k < Stations.Count && Stations[k].x < x) k++;
                Stations.Insert(k, new Station { x = x, keep = keep });
            }
            /// <summary>Stations between a and b no more than step apart.</summary>
            public void Fill(float a, float b, float step, int keep)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt((b - a) / step - 0.01f));
                for (int i = 0; i <= n; i++) At(Mathf.Lerp(a, b, i / (float)n), keep);
            }
        }

        private static void DrawLoft(DetailSink s, Loft f, int level)
        {
            var xs = new List<float>();
            foreach (var t in f.Stations) if (t.keep >= level) xs.Add(t.x);
            var js = new List<int>();
            for (int j = 0; j < f.Keep.Length; j++) if (f.Keep[j] >= level) js.Add(j);
            int nx = xs.Count, ny = js.Count;
            var p = new Vector3[nx, ny, 2];
            for (int i = 0; i < nx; i++)
            {
                var sec = f.Section(xs[i]);
                for (int j = 0; j < ny; j++)
                {
                    Vector2 q = sec[js[j]];
                    p[i, j, 0] = f.Bend(new Vector3(xs[i], q.x, q.y));
                    p[i, j, 1] = f.Bend(new Vector3(xs[i], q.x, -q.y));
                }
            }
            bool inner = level <= f.InsideTo;
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? 1 : -1;
                // face normals of the cells, outward
                var fn = new Vector3[nx - 1, ny - 1];
                var kind = new DetailMat?[nx - 1, ny - 1];
                for (int i = 0; i + 1 < nx; i++)
                    for (int j = 0; j + 1 < ny; j++)
                    {
                        Vector3 a = p[i, j, k], b = p[i + 1, j, k], c = p[i + 1, j + 1, k], d = p[i, j + 1, k];
                        Vector3 n = Vector3.Cross(c - a, d - b);
                        Vector3 mid = (a + b + c + d) * 0.25f;
                        // outward: x grows along the loft and j goes from the floor over the side to the roof
                        fn[i, j] = (n * side).normalized;
                        float xm = (xs[i] + xs[i + 1]) * 0.5f;
                        kind[i, j] = f.Cell(side, xm, js[j], mid);
                    }
                // one direction per corner for the inner side, so it stays closed and inside the outer one
                Vector3 G(int i, int j)
                {
                    Vector3 sum = Vector3.zero;
                    for (int u = i - 1; u <= i; u++)
                        for (int v = j - 1; v <= j; v++)
                            if (u >= 0 && v >= 0 && u < nx - 1 && v < ny - 1) sum += fn[u, v];
                    return sum.sqrMagnitude > 1e-9f ? sum.normalized : Vector3.up;
                }
                Vector3 Smooth(int i, int j, Vector3 face)
                {
                    Vector3 sum = Vector3.zero;
                    for (int u = i - 1; u <= i; u++)
                        for (int v = j - 1; v <= j; v++)
                            if (u >= 0 && v >= 0 && u < nx - 1 && v < ny - 1 && Vector3.Dot(fn[u, v], face) > 0.82f) sum += fn[u, v];
                    return sum.sqrMagnitude > 1e-9f ? sum.normalized : face;
                }
                for (int i = 0; i + 1 < nx; i++)
                    for (int j = 0; j + 1 < ny; j++)
                    {
                        if (!(kind[i, j] is DetailMat mat)) continue;
                        Vector3 face = fn[i, j];
                        Vector3 a = p[i, j, k], b = p[i + 1, j, k], c = p[i + 1, j + 1, k], d = p[i, j + 1, k];
                        Vector3 na = Smooth(i, j, face), nb = Smooth(i + 1, j, face), nc = Smooth(i + 1, j + 1, face), nd = Smooth(i, j + 1, face);
                        s.Mat(mat);
                        Quad(s, a, b, c, d, na, nb, nc, nd);
                        float t = f.Thick;
                        if (inner)
                        {
                            s.Mat(f.Inside);
                            Quad(s, a - G(i, j) * t, b - G(i + 1, j) * t, c - G(i + 1, j + 1) * t, d - G(i, j + 1) * t, -na, -nb, -nc, -nd);
                        }
                        if (level > 3) continue;
                        // the edge of the sheet where the neighbour is a hole
                        s.Mat(mat);
                        if (i > 0 && kind[i - 1, j] == null) Rim(s, a, d, G(i, j), G(i, j + 1), t, a - b);
                        if (i + 2 < nx && kind[i + 1, j] == null) Rim(s, b, c, G(i + 1, j), G(i + 1, j + 1), t, b - a);
                        if (j > 0 && kind[i, j - 1] == null) Rim(s, a, b, G(i, j), G(i + 1, j), t, a - d);
                        if (j + 2 < ny && kind[i, j + 1] == null) Rim(s, d, c, G(i, j + 1), G(i + 1, j + 1), t, d - a);
                        if (i == 0) Rim(s, a, d, G(i, j), G(i, j + 1), t, Vector3.left);
                        if (i + 2 == nx) Rim(s, b, c, G(i + 1, j), G(i + 1, j + 1), t, Vector3.right);
                    }
            }
            for (int e = 0; e < 2; e++)
            {
                if (e == 0 ? !f.CapBack : !f.CapFront) continue;
                int i = e == 0 ? 0 : nx - 1;
                Vector3 to = new Vector3(e == 0 ? -1f : 1f, 0f, 0f);
                for (int j = 0; j + 1 < ny; j++)
                {
                    Vector3 a = p[i, j, 0], b = p[i, j + 1, 0], c = p[i, j + 1, 1], d = p[i, j, 1], mid = (a + b + c + d) * 0.25f;
                    if (!(f.Cell(0, xs[i], js[j], mid) is DetailMat mat)) continue;
                    Vector3 n = Vector3.Cross(c - a, d - b);
                    if (n.sqrMagnitude < 1e-12f) continue;
                    n = n.normalized; if (Vector3.Dot(n, to) < 0f) n = -n;
                    s.Mat(mat);
                    Quad(s, a, b, c, d, n, n, n, n);
                    if (inner) { s.Mat(f.Inside); Vector3 o = n * -f.Thick, m = (a + b + c + d) * 0.25f;
                        Vector3 In(Vector3 v) => v + o + (m - v) * 0.05f;
                        Quad(s, In(a), In(b), In(c), In(d), -n, -n, -n, -n); }
                }
            }
        }

        private static void Quad(DetailSink s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
        {
            int va = s.V(a, na, new Vector2(a.x, a.y)), vb = s.V(b, nb, new Vector2(b.x, b.y)), vc = s.V(c, nc, new Vector2(c.x, c.y)), vd = s.V(d, nd, new Vector2(d.x, d.y));
            s.T(va, vb, vc); s.T(va, vc, vd);
        }

        private static void Rim(DetailSink s, Vector3 a, Vector3 b, Vector3 na, Vector3 nb, float t, Vector3 outward)
        {
            Vector3 c = b - nb * t, d = a - na * t, n = Vector3.Cross(b - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n = n.normalized; if (Vector3.Dot(n, outward) < 0f) n = -n;
            Quad(s, a, b, c, d, n, n, n, n);
        }

        // ------------------------------------------------------------------------------------------------ dents and patches

        /// <summary>Smooth random number -1 to 1 over space.</summary>
        private static float Noise(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float H(int i, int j, int k) { int h = DetailRng.Hash(DetailRng.Hash(x + i, y + j), DetailRng.Hash(z + k, seed)); return (h & 0xffff) / 32767.5f - 1f; }
            float a = Mathf.Lerp(Mathf.Lerp(H(0, 0, 0), H(1, 0, 0), fx), Mathf.Lerp(H(0, 1, 0), H(1, 1, 0), fx), fy);
            float b = Mathf.Lerp(Mathf.Lerp(H(0, 0, 1), H(1, 0, 1), fx), Mathf.Lerp(H(0, 1, 1), H(1, 1, 1), fx), fy);
            return Mathf.Lerp(a, b, fz);
        }

        /// <summary>Burnt paint: blotches of rust over soot, more rust high up where the fire was hottest.</summary>
        private static DetailMat Burnt(Vector3 p, int seed, float rusty)
        {
            float n = Noise(p * 0.85f, seed) + 0.35f * Noise(p * 2.6f, seed + 5);
            if (n + rusty > 0.05f) return DetailMat.Rust;
            // grey ash where the metal was hottest
            return Noise(p * 1.2f, seed + 9) + rusty > 0.62f ? DetailMat.Sheet : DetailMat.DarkMetal;
        }

        /// <summary>Uneven dents in a sheet, at most about depth metres.</summary>
        private static Vector3 Dents(Vector3 p, int seed, float depth)
            => p + new Vector3(Noise(p * 2.3f, seed + 11) * depth * 0.5f, Noise(p * 1.9f, seed + 23) * depth * 0.6f, Noise(p * 2.7f, seed + 37) * depth);
    }
}
