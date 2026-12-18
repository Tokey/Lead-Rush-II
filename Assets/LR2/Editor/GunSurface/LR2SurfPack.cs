#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: packs the pieces of a gun's texture layout tightly. The unwrap leaves two thirds of the texture empty; here
    /// every piece is brought to the same scale (texels per millimetre), turned to its narrowest box, and dropped onto a
    /// skyline like blocks in a well, tallest first. The scale is searched so the pieces just fill the square.
    /// </summary>
    internal static class LR2SurfPack
    {
        private sealed class Piece
        {
            public List<int> tris = new List<int>();
            public Vector2[] q;            // corners in metres, turned, from (0,0)
            public float w, h;
            public int[] lo, hi; public int cols, top;      // profile at the current cell size
            public int[] lo2, hi2; public int cols2, top2;  // the same turned a quarter
            public int x, y; public bool quarter;
        }

        public static string Repack(LR2SurfGeo.Soup soup, int grid, int margin)
        {
            var pieces = new Piece[soup.charts];
            for (int i = 0; i < pieces.Length; i++) pieces[i] = new Piece();
            for (int t = 0; t < soup.Tris; t++) pieces[soup.chart[t]].tris.Add(t);
            double total = 0;
            foreach (var pc in pieces)
            {
                // same scale everywhere: metres on the gun per unit of the unwrap
                double a3 = 0, a2 = 0;
                foreach (int t in pc.tris)
                {
                    a3 += Vector3.Cross(soup.p[3 * t + 1] - soup.p[3 * t], soup.p[3 * t + 2] - soup.p[3 * t]).magnitude * 0.5;
                    Vector2 e1 = soup.uv[3 * t + 1] - soup.uv[3 * t], e2 = soup.uv[3 * t + 2] - soup.uv[3 * t];
                    a2 += Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5;
                }
                float s = a2 > 1e-16 ? (float)Math.Sqrt(a3 / a2) : 0f;   // a collapsed piece: a point, not a metre
                total += a3;
                int n = pc.tris.Count * 3;
                var raw = new Vector2[n];
                for (int k = 0; k < pc.tris.Count; k++)
                    for (int c = 0; c < 3; c++) raw[3 * k + c] = soup.uv[3 * pc.tris[k] + c] * s;
                // the turn with the smallest box
                float bestArea = float.MaxValue, bestAngle = 0f;
                for (int step = 0; step < 12; step++)
                {
                    float ang = step * (Mathf.PI / 24f), cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
                    foreach (var v in raw)
                    {
                        float x = v.x * cs - v.y * sn, y = v.x * sn + v.y * cs;
                        if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                    }
                    float area = (x1 - x0) * (y1 - y0);
                    if (area < bestArea * 0.999f) { bestArea = area; bestAngle = ang; }
                }
                {
                    float cs = Mathf.Cos(bestAngle), sn = Mathf.Sin(bestAngle);
                    float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
                    pc.q = new Vector2[n];
                    for (int i = 0; i < n; i++)
                    {
                        pc.q[i] = new Vector2(raw[i].x * cs - raw[i].y * sn, raw[i].x * sn + raw[i].y * cs);
                        if (pc.q[i].x < x0) x0 = pc.q[i].x; if (pc.q[i].x > x1) x1 = pc.q[i].x; if (pc.q[i].y < y0) y0 = pc.q[i].y; if (pc.q[i].y > y1) y1 = pc.q[i].y;
                    }
                    for (int i = 0; i < n; i++) pc.q[i] -= new Vector2(x0, y0);
                    pc.w = x1 - x0; pc.h = y1 - y0;
                }
            }
            var order = new List<Piece>(pieces);
            order.Sort((a, b) => Mathf.Max(b.w, b.h).CompareTo(Mathf.Max(a.w, a.h)));

            // cell size: from "everything fits with room" down to the smallest that still fits
            float perfect = (float)Math.Sqrt(total) / grid;
            float lo = perfect, hi = perfect * 3f, cell = hi;
            if (!Place(order, hi, grid, margin)) throw new InvalidOperationException("The pieces of the layout do not fit the texture.");
            for (int it = 0; it < 9; it++)
            {
                float mid = (lo + hi) * 0.5f;
                if (Place(order, mid, grid, margin)) { hi = mid; cell = mid; } else lo = mid;
            }
            Place(order, cell, grid, margin);
            float side = cell * grid;
            foreach (var pc in pieces)
                for (int k = 0; k < pc.tris.Count; k++)
                    for (int c = 0; c < 3; c++)
                    {
                        Vector2 v = pc.q[3 * k + c];
                        if (pc.quarter) v = new Vector2(pc.h - v.y, v.x);
                        soup.uv[3 * pc.tris[k] + c] = new Vector2((pc.x * cell + v.x) / side, (pc.y * cell + v.y) / side);
                    }
            return $"packed again: {total / ((double)side * side) * 100:0.0} % of the texture used, {side * 1000f:0} mm across";
        }

        private static void Profile(Vector2[] q, bool quarter, float w, float h, float cell, int margin, out int[] lo, out int[] hi, out int cols, out int top)
        {
            float width = quarter ? h : w;
            int n = Mathf.Max(1, Mathf.CeilToInt(width / cell + 1e-4f));
            var a = new float[n]; var b = new float[n];
            for (int i = 0; i < n; i++) { a[i] = 1e9f; b[i] = -1e9f; }
            for (int t = 0; t + 2 < q.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector2 p0 = q[t + e], p1 = q[t + (e + 1) % 3];
                    if (quarter) { p0 = new Vector2(h - p0.y, p0.x); p1 = new Vector2(h - p1.y, p1.x); }
                    if (p0.x > p1.x) { var s = p0; p0 = p1; p1 = s; }
                    int c0 = Mathf.Clamp((int)(p0.x / cell), 0, n - 1), c1 = Mathf.Clamp((int)(p1.x / cell), 0, n - 1);
                    for (int c = c0; c <= c1; c++)
                    {
                        float xa = Mathf.Max(p0.x, c * cell), xb = Mathf.Min(p1.x, (c + 1) * cell);
                        float dx = p1.x - p0.x;
                        float ya = dx > 1e-9f ? p0.y + (p1.y - p0.y) * (xa - p0.x) / dx : Mathf.Min(p0.y, p1.y);
                        float yb = dx > 1e-9f ? p0.y + (p1.y - p0.y) * (xb - p0.x) / dx : Mathf.Max(p0.y, p1.y);
                        if (ya < a[c]) a[c] = ya; if (yb < a[c]) a[c] = yb; if (ya > b[c]) b[c] = ya; if (yb > b[c]) b[c] = yb;
                    }
                }
            cols = n + margin;
            lo = new int[cols]; hi = new int[cols]; top = 0;
            for (int i = 0; i < cols; i++)
            {
                int l = int.MaxValue, u = 0;
                for (int j = Mathf.Max(0, i - margin); j <= Mathf.Min(n - 1, i); j++)
                {
                    if (a[j] > b[j]) continue;
                    l = Mathf.Min(l, Mathf.FloorToInt(a[j] / cell)); u = Mathf.Max(u, Mathf.CeilToInt(b[j] / cell + 1e-4f));
                }
                if (l == int.MaxValue) l = 0;
                lo[i] = l; hi[i] = u + margin;
                if (hi[i] > top) top = hi[i];
            }
        }

        private static bool Place(List<Piece> order, float cell, int grid, int margin)
        {
            var sky = new int[grid];
            foreach (var pc in order)
            {
                Profile(pc.q, false, pc.w, pc.h, cell, margin, out pc.lo, out pc.hi, out pc.cols, out pc.top);
                Profile(pc.q, true, pc.w, pc.h, cell, margin, out pc.lo2, out pc.hi2, out pc.cols2, out pc.top2);
                int best = int.MaxValue; pc.x = -1;
                for (int turn = 0; turn < 2; turn++)
                {
                    int[] lo = turn == 0 ? pc.lo : pc.lo2, hi = turn == 0 ? pc.hi : pc.hi2;
                    int cols = turn == 0 ? pc.cols : pc.cols2, top = turn == 0 ? pc.top : pc.top2;
                    for (int x = 0; x + cols <= grid; x++)
                    {
                        int y = 0;
                        for (int i = 0; i < cols; i++)
                        {
                            int need = sky[x + i] - lo[i];
                            if (need > y) { y = need; if (y + top >= best) break; }
                        }
                        if (y + top < best) { best = y + top; pc.x = x; pc.y = y; pc.quarter = turn == 1; }
                    }
                }
                if (pc.x < 0 || best > grid) return false;
                {
                    int[] hi = pc.quarter ? pc.hi2 : pc.hi; int cols = pc.quarter ? pc.cols2 : pc.cols;
                    for (int i = 0; i < cols; i++) if (pc.y + hi[i] > sky[pc.x + i]) sky[pc.x + i] = pc.y + hi[i];
                }
            }
            return true;
        }
    }
}
#endif
