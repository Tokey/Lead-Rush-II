using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22: collects boxes, bars, lattice girders and sheet metal into one mesh, one part for each material. Texture coordinates are
    /// metres on the surface. Numbers only, no scene objects (checked outside the game: closed parts, faces outwards).
    /// </summary>
    internal sealed partial class LR2SteelShape
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector4> T = new List<Vector4>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<int>[] Part;
        public LR2SteelShape(int parts) { Part = new List<int>[parts]; for (int i = 0; i < parts; i++) Part[i] = new List<int>(); }

        /// <summary>A flat face, corners in order round it, seen from the side <paramref name="n"/> points to.</summary>
        public void Quad(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            int k = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            Vector3 t = (b - a).normalized, up = d - a;
            float l = Vector3.Distance(a, b), h = Vector3.Dot(Vector3.Cross(n, t), up), shift = Vector3.Dot(a, t), lift = a.y;
            float side = h >= 0f ? 1f : -1f;
            for (int i = 0; i < 4; i++) { N.Add(n); T.Add(new Vector4(t.x, t.y, t.z, side)); }
            h = Mathf.Abs(h);
            Uv.Add(new Vector2(shift, lift)); Uv.Add(new Vector2(shift + l, lift)); Uv.Add(new Vector2(shift + l, lift + h)); Uv.Add(new Vector2(shift, lift + h));
            var into = Part[part];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f) { into.Add(k); into.Add(k + 1); into.Add(k + 2); into.Add(k); into.Add(k + 2); into.Add(k + 3); }
            else { into.Add(k); into.Add(k + 2); into.Add(k + 1); into.Add(k); into.Add(k + 3); into.Add(k + 2); }
        }

        public void Box(int part, Vector3 c, Vector3 size, Quaternion q)
        {
            float least = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            if (Fine && least > 0.045f) { Eased(part, c, size, q, Mathf.Min(0.022f, least * 0.16f)); return; }
            Vector3 x = q * Vector3.right * (size.x * 0.5f), y = q * Vector3.up * (size.y * 0.5f), z = q * Vector3.forward * (size.z * 0.5f);
            Sides(part, c, x, y, z);
        }

        public void Box(int part, Vector3 c, Vector3 size) => Box(part, c, size, Quaternion.identity);

        private void Sides(int part, Vector3 c, Vector3 x, Vector3 y, Vector3 z)
        {
            Side(part, c, x, y, z); Side(part, c, -x, y, z);
            Side(part, c, y, x, z); Side(part, c, -y, x, z);
            Side(part, c, z, x, y); Side(part, c, -z, x, y);
        }

        private void Side(int part, Vector3 c, Vector3 n, Vector3 u, Vector3 v) =>
            Quad(part, c + n - u - v, c + n + u - v, c + n + u + v, c + n - u + v, n.normalized);

        /// <summary>A square bar from a to b, <paramref name="t"/> thick.</summary>
        public void Bar(int part, Vector3 a, Vector3 b, float t)
        {
            Vector3 d = b - a;
            float l = d.magnitude;
            if (l < 1e-3f) return;
            d /= l;
            Vector3 u = Vector3.Cross(Mathf.Abs(d.y) > 0.95f ? Vector3.forward : Vector3.up, d).normalized, v = Vector3.Cross(d, u);
            Sides(part, (a + b) * 0.5f, u * (t * 0.5f), v * (t * 0.5f), d * (l * 0.5f));
        }

        /// <summary>A girder of four chords with a ring and a diagonal in every panel; the chords stand out over the last ring by
        /// <paramref name="torn"/>, for the places where it buckles.</summary>
        public void Lattice(int part, Vector3 a, Vector3 b, float w, float d, int panels, float chord, float brace, Vector3 upHint, float torn = 0f)
        {
            if (Fine) { Girder(part, a, b, w, d, panels, chord, brace, upHint, torn); return; }
            Vector3 ax = (b - a).normalized, side = Vector3.Cross(upHint, ax).normalized, up = Vector3.Cross(ax, side).normalized;
            var o = new[]
            {
                side * (w * 0.5f) + up * (d * 0.5f), -side * (w * 0.5f) + up * (d * 0.5f),
                -side * (w * 0.5f) - up * (d * 0.5f), side * (w * 0.5f) - up * (d * 0.5f)
            };
            for (int k = 0; k < 4; k++) Bar(part, a + o[k] - ax * torn, b + o[k] + ax * torn, chord);
            for (int i = 0; i <= panels; i++)
            {
                Vector3 p0 = Vector3.Lerp(a, b, i / (float)panels);
                for (int k = 0; k < 4; k++) Bar(part, p0 + o[k], p0 + o[(k + 1) % 4], brace);
                if (i == panels) break;
                Vector3 p1 = Vector3.Lerp(a, b, (i + 1) / (float)panels);
                for (int k = 0; k < 4; k++)
                {
                    int k2 = (k + 1) % 4;
                    if ((i & 1) == 0) Bar(part, p0 + o[k], p1 + o[k2], brace);
                    else Bar(part, p0 + o[k2], p1 + o[k], brace);
                }
            }
        }

        /// <summary>A round shell along <paramref name="axis"/> from r0 at a to r1 at a + axis; <paramref name="lid"/> closes both ends.
        /// <paramref name="dent"/> pushes a point of it in or out (angle, height share).</summary>
        public void Tube(int part, Vector3 a, Vector3 axis, float r0, float r1, int sides, int rows, bool lid, Func<float, float, float> dent = null)
        {
            Vector3 up = axis.normalized, u = Vector3.Cross(Mathf.Abs(up.y) > 0.9f ? Vector3.forward : Vector3.up, up).normalized, v = Vector3.Cross(up, u);
            Vector3 At(int i, int j)
            {
                float g = (i % sides) * Mathf.PI * 2f / sides, k = j / (float)rows, r = Mathf.Lerp(r0, r1, k) + (dent != null ? dent(g, k) : 0f);
                return a + axis * k + (u * Mathf.Cos(g) + v * Mathf.Sin(g)) * r;
            }
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < sides; i++)
                {
                    Vector3 p = At(i, j), q = At(i + 1, j), s = At(i + 1, j + 1), t = At(i, j + 1);
                    Vector3 n = Vector3.Cross(q - p, t - p) + Vector3.Cross(s - q, t - s);
                    if (n.sqrMagnitude < 1e-10f) continue;
                    n.Normalize();
                    Vector3 mid = (p + q + s + t) * 0.25f - a;
                    if (Vector3.Dot(n, mid - up * Vector3.Dot(mid, up)) < 0f) n = -n;
                    Quad(part, p, q, s, t, n);
                    if (dent != null || sides < 10) continue;
                    // a round thing is lit round
                    int k = N.Count - 4;
                    float slope = (r0 - r1) / Mathf.Max(0.01f, axis.magnitude);
                    N[k] = N[k + 3] = (Flat(p, a, up) + up * slope).normalized;
                    N[k + 1] = N[k + 2] = (Flat(q, a, up) + up * slope).normalized;
                }
            if (!lid) return;
            for (int end = 0; end < 2; end++)
            {
                int j = end * rows;
                Vector3 c = a + axis * end, n = end == 0 ? -up : up;
                for (int i = 0; i < sides; i += 2) Quad(part, c, At(i, j), At(i + 1, j), At(i + 2, j), n);
            }
        }

        private static Vector3 Flat(Vector3 p, Vector3 a, Vector3 up) { p -= a; return (p - up * Vector3.Dot(p, up)).normalized; }

        /// <summary>A sea container, long along <paramref name="x"/>: corrugated sides, corner posts, doors with bars. The dents are for one that
        /// fell: the lower edge bulges.</summary>
        public void Container(int skin, int frame, Vector3 c, Vector3 x, Vector3 up, float length, float high, float wide, float bulge)
        {
            Vector3 z = Vector3.Cross(x, up);
            float hl = length * 0.5f, hh = high * 0.5f, hw = wide * 0.5f;
            Quaternion q = Quaternion.LookRotation(z, up);
            Vector3 P(float l, float h, float w)
            {
                // it gives most a third of the way up, in the middle of its length
                float k = bulge * Mathf.Exp(-Sq((h / hh + 0.45f) / 0.35f)) * (1f - Sq(l / hl));
                return c + x * l + up * (h - bulge * 0.35f * (h / hh + 1f) * (1f - Sq(l / hl))) + z * (w + Mathf.Sign(w) * k);
            }
            int folds = Mathf.RoundToInt(length / 0.28f);
            const int rows = 5;
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < folds * 2; i++)
                    for (int j = 0; j < rows; j++)
                    {
                        float l0 = -hl + 0.1f + (length - 0.2f) * i / (folds * 2), l1 = -hl + 0.1f + (length - 0.2f) * (i + 1) / (folds * 2);
                        // out, slope, in, slope
                        float w0 = hw - (((i + 1) & 2) == 0 ? 0f : 0.036f) - 0.02f, w1 = hw - (((i + 2) & 2) == 0 ? 0f : 0.036f) - 0.02f;
                        float h0 = -hh + 0.12f + (high - 0.24f) * j / rows, h1 = -hh + 0.12f + (high - 0.24f) * (j + 1) / rows;
                        Vector3 a = P(l0, h0, s * w0), b = P(l1, h0, s * w1), d = P(l1, h1, s * w1), e = P(l0, h1, s * w0);
                        Vector3 n = Vector3.Cross(b - a, e - a).normalized;
                        if (Vector3.Dot(n, z * s) < 0f) n = -n;
                        Quad(skin, a, b, d, e, n);
                    }
            Quad(skin, P(-hl, hh - 0.02f, -hw), P(hl, hh - 0.02f, -hw), P(hl, hh - 0.02f, hw), P(-hl, hh - 0.02f, hw), up);
            Quad(frame, P(-hl, -hh + 0.05f, -hw), P(hl, -hh + 0.05f, -hw), P(hl, -hh + 0.05f, hw), P(-hl, -hh + 0.05f, hw), -up);
            for (int e = -1; e <= 1; e += 2)
            {
                Box(skin, c + x * (e * (hl - 0.06f)), new Vector3(0.05f, high - 0.2f, wide - 0.2f), q);
                for (int s = -1; s <= 1; s += 2)
                {
                    Box(frame, c + x * (e * (hl - 0.08f)) + z * (s * (hw - 0.08f)), new Vector3(0.16f, high, 0.16f), q);
                    if (e > 0) for (int b = 0; b < 2; b++) Box(frame, c + x * (hl - 0.01f) + z * (s * (0.28f + 0.5f * b)), new Vector3(0.045f, high - 0.3f, 0.045f), q);
                }
                Box(frame, c + x * (e * (hl - 0.06f)) + up * (hh - 0.06f), new Vector3(0.12f, 0.12f, wide), q);
                Box(frame, c + x * (e * (hl - 0.06f)) - up * (hh - 0.08f), new Vector3(0.12f, 0.16f, wide), q);
            }
            // the long rails follow the dent
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 6; i++)
                {
                    float l0 = -hl + length * i / 6f, l1 = -hl + length * (i + 1) / 6f;
                    Bar(frame, P(l0, hh - 0.05f, s * (hw - 0.05f)), P(l1, hh - 0.05f, s * (hw - 0.05f)), 0.1f);
                    Bar(frame, P(l0, -hh + 0.08f, s * (hw - 0.05f)), P(l1, -hh + 0.08f, s * (hw - 0.05f)), 0.15f);
                }
        }

        private static float Sq(float v) => v * v;

        /// <summary>The mesh, seen from <paramref name="origin"/>. Materials that nothing uses are left out: <paramref name="used"/> names the rest.</summary>
        public Mesh ToMesh(string name, Vector3 origin, List<int> used)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            var v = new List<Vector3>(V.Count);
            foreach (var p in V) v.Add(p - origin);
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetNormals(N);
            m.SetTangents(T);
            m.SetUVs(0, Uv);
            used.Clear();
            for (int i = 0; i < Part.Length; i++) if (Part[i].Count > 0) used.Add(i);
            m.subMeshCount = used.Count;
            for (int i = 0; i < used.Count; i++) m.SetTriangles(Part[used[i]], i);
            m.RecalculateBounds();
            return m;
        }
    }
}
