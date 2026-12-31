using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>More shapes for the builder: chamfered box, turned body, swept tube, thick plate.</summary>
    public sealed partial class MarsShape
    {
        public void Tri(MarsMat m, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            var p = Of(m);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, outward) < 0f) { var t = b; b = c; c = t; n = -n; }
            n.Normalize();
            int o = p.v.Count;
            p.v.Add(a); p.v.Add(b); p.v.Add(c);
            for (int i = 0; i < 3; i++) { p.n.Add(n); p.c.Add(White); p.uv.Add(Vector2.zero); }
            p.tri.Add(o); p.tri.Add(o + 1); p.tri.Add(o + 2);
        }

        /// <summary>Flat face with its own normal, wound to face outward.</summary>
        public void Face(MarsMat m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(c - a, d - b);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            if (Vector3.Dot(n, outward) < 0f) n = -n;
            Quad(m, a, b, c, d, n);
        }

        /// <summary>A box with all edges cut: catches the light as a real thing does.</summary>
        public void Bevel(MarsMat m, Vector3 center, Vector3 size, Quaternion rot, float bevel = 0.05f)
        {
            Vector3 h = size * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
            Vector3 P(float x, float y, float z, int axis)
            {
                var q = new Vector3(x * (axis == 0 ? h.x : h.x - b), y * (axis == 1 ? h.y : h.y - b), z * (axis == 2 ? h.z : h.z - b));
                return center + rot * q;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Face(m, P(s, -1, -1, 0), P(s, 1, -1, 0), P(s, 1, 1, 0), P(s, -1, 1, 0), rot * new Vector3(s, 0, 0));
                Face(m, P(-1, s, -1, 1), P(1, s, -1, 1), P(1, s, 1, 1), P(-1, s, 1, 1), rot * new Vector3(0, s, 0));
                Face(m, P(-1, -1, s, 2), P(1, -1, s, 2), P(1, 1, s, 2), P(-1, 1, s, 2), rot * new Vector3(0, 0, s));
                for (int t = -1; t <= 1; t += 2)
                {
                    Face(m, P(s, t, -1, 0), P(s, t, 1, 0), P(s, t, 1, 1), P(s, t, -1, 1), rot * new Vector3(s, t, 0));
                    Face(m, P(-1, s, t, 1), P(1, s, t, 1), P(1, s, t, 2), P(-1, s, t, 2), rot * new Vector3(0, s, t));
                    Face(m, P(s, -1, t, 0), P(s, 1, t, 0), P(s, 1, t, 2), P(s, -1, t, 2), rot * new Vector3(s, 0, t));
                    for (int u = -1; u <= 1; u += 2)
                        Tri(m, P(s, t, u, 0), P(s, t, u, 1), P(s, t, u, 2), rot * new Vector3(s, t, u));
                }
            }
        }

        /// <summary>A turned body: profile of (radius, height) round the local y axis, smooth round, hard between steps.</summary>
        public void Lathe(MarsMat m, Vector3 at, Quaternion rot, int sides, params Vector2[] profile)
        {
            var p = Of(m);
            for (int k = 0; k + 1 < profile.Length; k++)
            {
                Vector2 a = profile[k], b = profile[k + 1];
                Vector2 pn = new Vector2(b.y - a.y, -(b.x - a.x)).normalized;
                if (pn == Vector2.zero) continue;
                int o = p.v.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float t = i / (float)sides * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                    Vector3 n = rot * new Vector3(d.x * pn.x, pn.y, d.z * pn.x);
                    p.v.Add(at + rot * new Vector3(d.x * a.x, a.y, d.z * a.x)); p.n.Add(n);
                    p.v.Add(at + rot * new Vector3(d.x * b.x, b.y, d.z * b.x)); p.n.Add(n);
                    p.uv.Add(new Vector2(t, a.y)); p.uv.Add(new Vector2(t, b.y));
                    p.c.Add(White); p.c.Add(White);
                }
                for (int i = 0; i < sides; i++)
                {
                    int q = o + i * 2;
                    Index(p, q, q + 1, q + 3);
                    Index(p, q, q + 3, q + 2);
                }
            }
        }

        private static void Index(Part p, int a, int b, int c)
        {
            Vector3 n = Vector3.Cross(p.v[b] - p.v[a], p.v[c] - p.v[a]);
            if (n.sqrMagnitude < 1e-12f) return;
            bool flip = Vector3.Dot(n, p.n[a] + p.n[b] + p.n[c]) < 0f;
            p.tri.Add(a); p.tri.Add(flip ? c : b); p.tri.Add(flip ? b : c);
        }

        /// <summary>A tube through points (cables, hoses, bent pipes).</summary>
        public void Tube(MarsMat m, float radius, int sides, params Vector3[] pts)
        {
            var p = Of(m);
            int o = p.v.Count;
            Vector3 u = Vector3.zero;
            for (int k = 0; k < pts.Length; k++)
            {
                Vector3 dir = (pts[Mathf.Min(k + 1, pts.Length - 1)] - pts[Mathf.Max(k - 1, 0)]).normalized;
                if (k == 0) u = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                else u = Vector3.ProjectOnPlane(u, dir).normalized;
                Vector3 w = Vector3.Cross(dir, u);
                for (int i = 0; i <= sides; i++)
                {
                    float t = i / (float)sides * Mathf.PI * 2f;
                    Vector3 n = u * Mathf.Cos(t) + w * Mathf.Sin(t);
                    p.v.Add(pts[k] + n * radius); p.n.Add(n); p.uv.Add(new Vector2(t, k)); p.c.Add(White);
                }
            }
            int row = sides + 1;
            for (int k = 0; k + 1 < pts.Length; k++)
                for (int i = 0; i < sides; i++)
                {
                    int a = o + k * row + i;
                    Index(p, a, a + row, a + row + 1);
                    Index(p, a, a + row + 1, a + 1);
                }
        }

        /// <summary>A sagging cable or hose between two points.</summary>
        public void Cable(MarsMat m, Vector3 a, Vector3 b, float sag, float radius = 0.025f, int steps = 10)
        {
            var pts = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                pts[i] = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
            }
            Tube(m, radius, 5, pts);
        }

        /// <summary>A thick plate from an outline in the local xy plane (torn skin, rock slabs, braces).</summary>
        public void Plate(MarsMat m, Vector3 at, Quaternion rot, float thick, params Vector2[] outline)
        {
            Vector2 mid = Vector2.zero;
            foreach (var q in outline) mid += q;
            mid /= outline.Length;
            Vector3 front = rot * Vector3.forward * (thick * 0.5f);
            Vector3 W(Vector2 q) => at + rot * new Vector3(q.x, q.y, 0f);
            for (int i = 0; i < outline.Length; i++)
            {
                Vector3 a = W(outline[i]), b = W(outline[(i + 1) % outline.Length]), c = W(mid);
                Tri(m, c + front, a + front, b + front, front);
                Tri(m, c - front, a - front, b - front, -front);
                Face(m, a - front, b - front, b + front, a + front, (a + b) * 0.5f - c);
            }
        }
    }
}
