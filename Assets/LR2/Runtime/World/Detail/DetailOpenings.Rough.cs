using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>Bars of masonry and concrete whose edges are broken: the shape behind lintels, sills, plinths, cornices and jambs.</summary>
    internal sealed partial class DetailOpenings
    {
        /// <summary>A corner of a cross-section. At full depth of a break it lies at <see cref="P"/> + <see cref="Give"/>; corners of one
        /// group break together, group 0 never breaks.</summary>
        private readonly struct Corner
        {
            public readonly Vector2 P, Give; public readonly int Group;
            public Corner(float x, float y) { P = new Vector2(x, y); Give = default; Group = 0; }
            public Corner(float x, float y, float gx, float gy, int group) { P = new Vector2(x, y); Give = new Vector2(gx, gy); Group = group; }
        }

        private enum Wear
        {
            /// <summary>Whole edge with chips here and there.</summary>
            Chips,
            /// <summary>The edge wanders: broken all along.</summary>
            Torn,
            /// <summary>Goes in steps with the courses of the wall, with open joints between them.</summary>
            Courses
        }

        /// <summary>Pushes a section (corners counter-clockwise in <paramref name="X"/> and <paramref name="Y"/>) from a to b and breaks its edges.
        /// <paramref name="skip"/>: bit k leaves out the side from corner k to the next one. <paramref name="step"/>: spacing of the points, or
        /// height of a course with <paramref name="phase"/> metres to the first joint. <paramref name="mitre"/>: bit 0 cuts the start, bit 1 the end
        /// at 45 degrees for an outer corner of a building, where <paramref name="pivot"/> is the x of the section that meets the corner.
        /// <paramref name="ends"/>: which ends get a cap (bit 0 start, bit 1 end). <paramref name="until"/>: gone at levels whose pixel is larger.</summary>
        private static void Rough(DetailSink s, Vector3 a, Vector3 b, Vector3 X, Vector3 Y, Corner[] c, int seed, float step, Wear wear = Wear.Chips, int skip = 0, float phase = 0f, bool caps = true, int mitre = 0, float pivot = 0f, int ends = 3, float until = 1f)
        {
            Vector3 D = b - a;
            float len = D.magnitude;
            if (len < 0.01f) return;
            D /= len;
            c = Guard(c, ref skip, out var guard);
            int groups = 0;
            float deepest = 0f;
            foreach (var k in c) { groups = Mathf.Max(groups, k.Group); deepest = Mathf.Max(deepest, k.Give.magnitude); }
            var r = new DetailRng(seed, 17);
            var at = new List<float>();
            var deep = new List<float[]>();
            var most = new float[groups + 1];
            foreach (var k in c) most[k.Group] = Mathf.Max(most[k.Group], k.Give.magnitude);
            if (wear == Wear.Courses)
            {
                float y = phase > 0.02f ? phase - step : phase;
                for (; y < len; y += step)
                {
                    float y0 = Mathf.Max(0f, y + 0.006f), y1 = Mathf.Min(len, y + step - 0.006f);
                    var d = new float[groups + 1];
                    for (int g = 1; g <= groups; g++) d[g] = r.Chance(0.16f) ? r.Range(0.55f, 1f) : r.Range(0f, 0.3f);
                    if (y1 - y0 < 0.012f) continue;
                    if (y0 > 0f && at.Count > 0) { at.Add(y0 - 0.001f); deep.Add(Joint(d)); }
                    at.Add(y0); deep.Add(d); at.Add(y1); deep.Add(d);
                    if (y1 < len - 0.01f) { at.Add(y1 + 0.001f); deep.Add(Joint(d)); }
                }
                float[] Joint(float[] d) { var j = new float[groups + 1]; for (int g = 1; g <= groups; g++) j[g] = Mathf.Min(1f, d[g] + 0.009f / Mathf.Max(0.009f, most[g])); return j; }
                if (at.Count < 2) return;
                at[0] = 0f; at[at.Count - 1] = len;
            }
            else
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(len / step), 1, 60);
                var walk = new float[groups + 1];
                for (int g = 1; g <= groups; g++) walk[g] = r.Range(0.1f, 0.8f);
                for (int i = 0; i <= n; i++)
                {
                    at.Add(len * (i == 0 || i == n ? i : i + r.Range(-0.3f, 0.3f)) / n);
                    var d = new float[groups + 1];
                    for (int g = 1; g <= groups; g++)
                    {
                        if (wear == Wear.Torn) { walk[g] = Mathf.Clamp01(walk[g] + r.Bell() * 0.5f); d[g] = Mathf.Clamp01(walk[g] + (r.Chance(0.15f) ? r.Range(-0.4f, 0.4f) : 0f)); }
                        else
                        {
                            // a chip: deep on one side, running out over the next point
                            float last = walk[g] > 1f ? walk[g] - 1f : 0f;
                            float now = i == 0 || i == n ? 0f : last > 0.3f && r.Chance(0.65f) ? last * r.Range(0.25f, 0.75f) : r.Chance(0.27f) ? Mathf.Lerp(0.25f, 1f, r.Next() * r.Next() * 1.4f) : 0f;
                            d[g] = now; walk[g] = 1f + now;
                        }
                    }
                    deep.Add(d);
                }
            }
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
            foreach (var k in c) { x0 = Mathf.Min(x0, k.P.x); x1 = Mathf.Max(x1, k.P.x); z0 = Mathf.Min(z0, k.P.y); z1 = Mathf.Max(z1, k.P.y); }
            float wide = Mathf.Max(x1 - x0, z1 - z0);

            var keep = new List<int>();
            var side = new List<int>();
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (e > until || wide < e * 0.9f || Mathf.Max(wide, len) < e * 3f) continue;
                bool worn = deepest > e * 1.1f;
                keep.Clear(); keep.Add(0);
                if (worn) Keep(0, at.Count - 1, e);
                keep.Add(at.Count - 1);
                // corners that make less than half a pixel go
                side.Clear();
                for (int k = 0; k < c.Length; k++) side.Add(k);
                for (int k = 0; k < side.Count && side.Count > 3; k++)
                {
                    int n = side.Count, ip = side[(k + n - 1) % n], ik = side[k], iq = side[(k + 1) % n];
                    if (worn && (guard[ik] || c[ik].Group > 0 && c[ik].Give.magnitude > e)) continue;
                    if (Skip(ip) != Skip(ik)) continue;
                    Vector2 p = c[ip].P, g = c[iq].P - p, o = c[ik].P - p;
                    float t = Mathf.Clamp01(Vector2.Dot(o, g) / Mathf.Max(1e-9f, g.sqrMagnitude));
                    if ((o - g * t).magnitude < e * 0.5f) { side.RemoveAt(k); k--; }
                }
                bool Skip(int k) => (skip >> k & 1) != 0;
                Vector2 Flat(int i, int k) => worn && c[k].Group > 0 ? c[k].P + c[k].Give * deep[i][c[k].Group] : c[k].P;
                Vector3 P(int i, int k) { Vector2 f = Flat(i, k); return a + D * (at[i] + Cut(i, f.x)) + X * f.x + Y * f.y; }
                // a mitred end runs out further the further the point stands from the wall
                float Cut(int i, float x) => i == 0 && (mitre & 1) != 0 ? pivot - x : i == at.Count - 1 && (mitre & 2) != 0 ? x - pivot : 0f;
                float run = 0f;
                for (int q = 0; q < side.Count; q++)
                {
                    int k = side[q], j = side[(q + 1) % side.Count];
                    Vector2 g = c[j].P - c[k].P;
                    float gl = g.magnitude;
                    if (Skip(k) || gl < 1e-5f) continue;
                    Vector3 n = X * (g.y / gl) - Y * (g.x / gl);
                    if (!(worn && (c[k].Group > 0 || c[j].Group > 0)))
                    {
                        int m = at.Count - 1;
                        s.Q(V(0, k, n, run), V(0, j, n, run + gl), V(m, j, n, run + gl), V(m, k, n, run));
                    }
                    else
                        for (int i = 0; i + 1 < keep.Count; i++)
                        {
                            int u = keep[i], w = keep[i + 1];
                            Vector3 p0 = P(u, k), p1 = P(u, j), p2 = P(w, j), p3 = P(w, k);
                            if ((p2 - p0).sqrMagnitude <= (p3 - p1).sqrMagnitude) { Facet(u, k, u, j, w, j); Facet(u, k, w, j, w, k); }
                            else { Facet(u, k, u, j, w, k); Facet(u, j, w, j, w, k); }
                        }
                    run += gl;

                    int V(int i, int kk, Vector3 nn, float uu) => s.V(P(i, kk), nn, new Vector2(uu, at[i]));
                    void Facet(int i0, int k0, int i1, int k1, int i2, int k2)
                    {
                        Vector3 o = P(i0, k0), f = Vector3.Cross(P(i1, k1) - o, P(i2, k2) - o);
                        float m = f.magnitude;
                        if (m < 1e-9f) return;
                        f /= m;
                        float d = Vector3.Dot(f, n);
                        if (d < 0f) { f = -f; d = -d; }
                        if (d > 0.998f) f = n;
                        s.T(V(i0, k0, f, k0 == k ? run : run + gl), V(i1, k1, f, k1 == k ? run : run + gl), V(i2, k2, f, k2 == k ? run : run + gl));
                    }
                }
                if (!caps) continue;
                for (int end = 0; end < 2; end++)
                {
                    if ((ends >> end & 1) == 0) continue;
                    int i = end == 0 ? 0 : at.Count - 1;
                    var poly = new Vector2[side.Count];
                    for (int q = 0; q < poly.Length; q++) poly[q] = Flat(i, side[q]);
                    var t = DetailKit.Triangulate(poly);
                    Vector3 n = D * (end * 2 - 1), o = a + D * at[i];
                    if ((mitre >> end & 1) != 0) n = (n - X).normalized;
                    for (int q = 0; q < t.Count; q += 3) s.T(C(t[q]), C(t[q + 1]), C(t[q + 2]));
                    int C(int q) => s.V(o + D * Cut(i, poly[q].x) + X * poly[q].x + Y * poly[q].y, n, poly[q]);
                }
            }

            void Keep(int i0, int i1, float tol)
            {
                if (i1 - i0 < 2) return;
                float worst = 0f; int far = -1;
                for (int i = i0 + 1; i < i1; i++)
                {
                    float t = (at[i] - at[i0]) / Mathf.Max(1e-6f, at[i1] - at[i0]);
                    for (int g = 1; g <= groups; g++)
                    {
                        float d = Mathf.Abs(deep[i][g] - Mathf.Lerp(deep[i0][g], deep[i1][g], t)) * most[g];
                        if (d > worst) { worst = d; far = i; }
                    }
                }
                if (far < 0 || worst <= tol) return;
                Keep(i0, far, tol); keep.Add(far); Keep(far, i1, tol);
            }
        }

        /// <summary>Puts a fixed corner on both sides of each one that breaks, so a chip ends there and the face behind it stays flat.</summary>
        private static Corner[] Guard(Corner[] c, ref int skip, out bool[] guard)
        {
            var o = new List<Corner>(c.Length * 2);
            var g = new List<bool>(c.Length * 2);
            int bits = 0;
            for (int k = 0; k < c.Length; k++)
            {
                Corner a = c[k], b = c[(k + 1) % c.Length];
                bool hidden = (skip >> k & 1) != 0;
                o.Add(a); g.Add(false);
                if (hidden) bits |= 1 << (o.Count - 1);
                if (hidden || a.Group > 0 && a.Group == b.Group) continue;
                Vector2 d = b.P - a.P;
                float len = d.magnitude;
                if (len < 0.02f) continue;
                d /= len;
                var n = new Vector2(d.y, -d.x);
                float room = a.Group > 0 && b.Group > 0 ? 0.45f : 0.85f;
                if (Bites(a, d, out float at) && at < len * 0.9f) { var p = a.P + d * Mathf.Min(at, len * room); o.Add(new Corner(p.x, p.y)); g.Add(true); }
                if (Bites(b, -d, out at) && at < len * 0.9f) { var p = b.P - d * Mathf.Min(at, len * room); o.Add(new Corner(p.x, p.y)); g.Add(true); }
                bool Bites(Corner q, Vector2 way, out float reach)
                {
                    reach = Mathf.Max(0f, Vector2.Dot(q.Give, way)) * 1.25f + Mathf.Abs(Vector2.Dot(q.Give, n)) * 0.4f + 0.004f;
                    return q.Group > 0 && Mathf.Abs(Vector2.Dot(q.Give, n)) > 0.003f;
                }
            }
            skip = bits; guard = g.ToArray();
            return o.ToArray();
        }

        /// <summary>A flat piece with a ragged outline, about w x h, for loose render and patches. Counter-clockwise.</summary>
        private static Vector2[] Ragged(float w, float h, int seed, int points)
        {
            var r = new DetailRng(seed, 23);
            var o = new Vector2[points];
            float a0 = r.Range(0f, 6.28f), wave = r.Range(0.10f, 0.2f), wave2 = r.Range(0.05f, 0.12f), p2 = r.Range(0f, 6.28f);
            for (int i = 0; i < points; i++)
            {
                float a = Mathf.PI * 2f * (i + r.Range(-0.3f, 0.3f)) / points;
                float k = 0.80f + wave * Mathf.Sin(a * 2f + a0) + wave2 * Mathf.Sin(a * 5f + p2) + r.Range(-0.08f, 0.08f);
                float cs = Mathf.Cos(a), sn = Mathf.Sin(a), box = 1f / Mathf.Max(Mathf.Abs(cs), Mathf.Abs(sn));
                box = Mathf.Lerp(1f, box, 0.55f);
                o[i] = new Vector2(cs * box * k * w * 0.5f, sn * box * k * h * 0.5f);
            }
            return o;
        }
    }
}
