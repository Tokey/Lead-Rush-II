using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Skin between lines that run side by side: each line keeps only the points it needs at a level, and two neighbours are joined from end
    /// to end. So a dent or a broken edge costs triangles only where it is, and there is no gap, because both sides use the same line.
    /// Containers and barriers use it.
    /// </summary>
    internal static class DetailLoft
    {
        /// <summary>The line without the points that make less than <paramref name="error"/> of difference; the ends stay.</summary>
        public static Vector3[] Thin(Vector3[] p, float error)
        {
            int n = p.Length;
            if (n < 3) return p;
            var keep = new bool[n];
            keep[0] = keep[n - 1] = true;
            Split(p, 0, n - 1, error, keep);
            var l = new List<Vector3>(n);
            for (int i = 0; i < n; i++) if (keep[i]) l.Add(p[i]);
            return l.ToArray();
        }
        private static void Split(Vector3[] p, int a, int b, float error, bool[] keep)
        {
            if (b - a < 2) return;
            Vector3 g = p[b] - p[a];
            float len = g.sqrMagnitude, best = -1f; int at = -1;
            for (int i = a + 1; i < b; i++)
            {
                Vector3 o = p[i] - p[a];
                float t = len > 1e-12f ? Mathf.Clamp01(Vector3.Dot(o, g) / len) : 0f, d = (o - g * t).sqrMagnitude;
                if (d > best) { best = d; at = i; }
            }
            if (best <= error * error) return;
            keep[at] = true;
            Split(p, a, at, error, keep); Split(p, at, b, error, keep);
        }

        /// <summary>Joins two lines that run the same way along <paramref name="axis"/> (0 x, 1 y, 2 z). <paramref name="outside"/>: which way it
        /// faces. Soft: light runs smoothly along the lines, with a crease at each line; else every triangle is flat, as broken concrete is.</summary>
        public static float Strip(DetailSink s, Vector3[] a, Vector3[] b, int axis, Vector3 outside, bool soft, float from = float.NaN)
        {
            int na = a.Length, nb = b.Length, i = 0, j = 0;
            // which way round: from the middle of both lines
            Vector3 along = a[na - 1] - a[0] + b[nb - 1] - b[0], across = b[0] + b[nb - 1] - a[0] - a[na - 1];
            float side = Vector3.Dot(Vector3.Cross(along, across), outside) >= 0f ? 1f : -1f, dir = along[axis] >= 0f ? 1f : -1f;
            Vector3 u = along.normalized, w = Vector3.Cross(outside, u).normalized;
            // with a start the texture runs on from strip to strip; the end comes back
            float turn = Vector3.Dot(b[0] - a[0], w) < 0f ? -1f : 1f, shift = float.IsNaN(from) ? 0f : from - Vector3.Dot(a[0], w) * turn;
            if (float.IsNaN(from)) turn = 1f;
            Vector2 Uv(Vector3 p) => new Vector2(Vector3.Dot(p, w) * turn + shift, Vector3.Dot(p, u));
            int[] ia = null, ib = null;
            if (soft)
            {
                ia = new int[na]; ib = new int[nb];
                for (int k = 0; k < na; k++) { Vector3 n = Normal(a, k, b, 1f); ia[k] = s.V(a[k], n, Uv(a[k])); }
                for (int k = 0; k < nb; k++) { Vector3 n = Normal(b, k, a, -1f); ib[k] = s.V(b[k], n, Uv(b[k])); }
            }
            Vector3 Normal(Vector3[] own, int k, Vector3[] other, float sign)
            {
                Vector3 t = own[Mathf.Min(k + 1, own.Length - 1)] - own[Mathf.Max(k - 1, 0)], n = Vector3.Cross(t, (At(other, own[k][axis], axis, dir) - own[k]) * sign) * side;
                return n.sqrMagnitude > 1e-14f && Vector3.Dot(n, outside) > -0.2f * n.magnitude ? n : outside;
            }
            while (i < na - 1 || j < nb - 1)
            {
                bool first = j >= nb - 1 || i < na - 1 && Next(i, j);
                Vector3 p = a[i], q = b[j], r = first ? a[i + 1] : b[j + 1];
                if (soft) s.T(ia[i], ib[j], first ? ia[i + 1] : ib[j + 1]);
                else
                {
                    Vector3 n = first ? Vector3.Cross(r - p, q - p) : Vector3.Cross(p - q, r - q);
                    if (n.sqrMagnitude > 1e-14f) { n *= side; s.T(s.V(p, n, Uv(p)), s.V(q, n, Uv(q)), s.V(r, n, Uv(r))); }
                }
                if (first) i++; else j++;
            }
            return shift + Vector3.Dot(b[0], w) * turn;
            // whoever lags behind goes on; at the same place the shorter of the two new sides
            bool Next(int x, int y)
            {
                float d = (a[x + 1][axis] - b[y + 1][axis]) * dir;
                return Mathf.Abs(d) > 0.004f ? d < 0f : (a[x + 1] - b[y]).sqrMagnitude <= (b[y + 1] - a[x]).sqrMagnitude;
            }
        }

        private static Vector3 At(Vector3[] l, float t, int axis, float dir)
        {
            for (int k = 0; k + 1 < l.Length; k++)
                if ((l[k + 1][axis] - t) * dir >= 0f || k + 2 == l.Length)
                {
                    float d = l[k + 1][axis] - l[k][axis];
                    return Mathf.Abs(d) < 1e-6f ? l[k] : Vector3.LerpUnclamped(l[k], l[k + 1], Mathf.Clamp((t - l[k][axis]) / d, 0f, 1f));
                }
            return l[0];
        }

        /// <summary>Closes an end: the corners in order round it, all seen from <paramref name="normal"/>.</summary>
        public static void Cap(DetailSink s, List<Vector3> p, Vector3 normal, bool flat = true)
        {
            Vector3 y = Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward, x = Vector3.Cross(y, normal).normalized;
            y = Vector3.Cross(normal, x);
            var q = new Vector2[p.Count];
            float area = 0f;
            for (int i = 0; i < q.Length; i++) q[i] = new Vector2(Vector3.Dot(p[i], x), Vector3.Dot(p[i], y));
            for (int i = 0, j = q.Length - 1; i < q.Length; j = i++) area += q[j].x * q[i].y - q[i].x * q[j].y;
            var o = p;
            if (area < 0f) { o = new List<Vector3>(p); o.Reverse(); Array.Reverse(q); }
            var t = DetailKit.Triangulate(q);
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 n = normal;
                if (!flat) { n = Vector3.Cross(o[t[i + 1]] - o[t[i]], o[t[i + 2]] - o[t[i]]); if (n.sqrMagnitude < 1e-14f) continue; if (Vector3.Dot(n, normal) < 0f) n = -n; }
                s.T(s.V(o[t[i]], n, q[t[i]]), s.V(o[t[i + 1]], n, q[t[i + 1]]), s.V(o[t[i + 2]], n, q[t[i + 2]]));
            }
        }

        /// <summary>A broken lump: a crooked box without its underside, ten triangles. One pixel rule as in the kit.</summary>
        public static void Stone(DetailSink s, Vector3 at, float big, ref DetailRng r)
        {
            var c = new Vector3[8];
            Quaternion q = Quaternion.Euler(r.Range(-16f, 16f), r.Range(0f, 360f), r.Range(-16f, 16f));
            float lx = r.Range(0.75f, 1.35f), ly = r.Range(0.5f, 0.85f);
            for (int i = 0; i < 8; i++)
            {
                float top = (i & 2) != 0 ? 1f : 0f, k = 0.5f - top * r.Range(0f, 0.26f);
                c[i] = at + q * new Vector3((i & 1) == 0 ? -k * lx : k * lx, (top - 0.5f) * ly - top * r.Range(0f, 0.22f), (i & 4) == 0 ? -k : k * r.Range(0.6f, 1f)) * big;
            }
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || big < s.Error(l) * 4f) continue;
                Face(0, 1, 3, 2); Face(4, 5, 7, 6); Face(0, 4, 6, 2); Face(1, 5, 7, 3); Face(2, 3, 7, 6);
            }
            void Face(int i, int j, int k, int m) { Half(i, j, k); Half(i, k, m); }
            void Half(int i, int j, int k)
            {
                Vector3 n = Vector3.Cross(c[j] - c[i], c[k] - c[i]);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, (c[i] + c[j] + c[k]) / 3f - at) < 0f) n = -n;
                s.Tri(c[i], c[j], c[k], n);
            }
        }
    }
}
