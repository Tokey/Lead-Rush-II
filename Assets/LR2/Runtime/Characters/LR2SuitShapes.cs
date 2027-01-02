using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>B430: the few shapes a pressure suit is made of, as meshes.</summary>
    internal static class LR2SuitShapes
    {
        private static Mesh Make(string name, List<Vector3> v, List<Vector3> n, List<int> t)
        {
            var uv = new Vector2[v.Count];
            for (int i = 0; i < v.Count; i++) uv[i] = new Vector2(v[i].x + v[i].z * 0.37f, v[i].y + v[i].z * 0.61f) * 2f;
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            if (n != null) m.SetNormals(n);
            m.SetTriangles(t, 0);
            m.uv = uv;
            if (n == null) m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static void Grid(List<int> t, int start, int cols, int rows, bool flip)
        {
            for (int y = 0; y < rows - 1; y++)
                for (int x = 0; x < cols - 1; x++)
                {
                    int a = start + y * cols + x, b = a + 1, c = a + cols, d = c + 1;
                    if (flip) { t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c); }
                    else { t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
                }
        }

        /// <summary>A box of the given size with rounded edges (centre at the origin).</summary>
        public static Mesh RoundedBox(string name, Vector3 size, float radius, int seg = 2)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            Vector3 half = size * 0.5f;
            radius = Mathf.Min(radius, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) - 0.001f);
            Vector3 inner = half - Vector3.one * radius;
            var faces = new[] { (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.back, Vector3.up),
                                (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.right, Vector3.back),
                                (Vector3.forward, Vector3.left, Vector3.up), (Vector3.back, Vector3.right, Vector3.up) };
            foreach (var (nn, ax, ay) in faces)
            {
                int start = v.Count, cols = seg * 2 + 2;
                float ex = Mathf.Abs(Vector3.Dot(half, Abs(ax))), ey = Mathf.Abs(Vector3.Dot(half, Abs(ay))), en = Mathf.Abs(Vector3.Dot(half, Abs(nn)));
                for (int j = 0; j < cols; j++)
                    for (int i = 0; i < cols; i++)
                    {
                        Vector3 p = nn * en + ax * Coord(i, seg, ex, radius) + ay * Coord(j, seg, ey, radius);
                        Vector3 c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        Vector3 d = (p - c).normalized;
                        v.Add(c + d * radius); n.Add(d);
                    }
                Grid(t, start, cols, cols, Vector3.Dot(Vector3.Cross(ay, ax), nn) < 0f);
            }
            return Make(name, v, n, t);
        }

        private static Vector3 Abs(Vector3 a) => new Vector3(Mathf.Abs(a.x), Mathf.Abs(a.y), Mathf.Abs(a.z));

        // across one face: seg steps over each rounded edge, one flat step between
        private static float Coord(int i, int seg, float half, float r) =>
            i <= seg ? -half + r * i / seg : half - r + r * (i - seg - 1) / seg;

        /// <summary>A tube along <paramref name="path"/>; <paramref name="ribs"/> waves of its thickness make a corrugated hose or a
        /// bellows. A closed path makes a ring.</summary>
        public static Mesh Tube(string name, Vector3[] path, float radius, bool closed, int ribs = 0, float ribDepth = 0.18f, int sides = 7)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            int count = path.Length;
            int rows = closed ? count + 1 : count;
            Vector3 side = Vector3.zero;
            for (int i = 0; i < rows; i++)
            {
                int k = i % count;
                Vector3 next = closed ? path[(k + 1) % count] : path[Mathf.Min(k + 1, count - 1)];
                Vector3 prev = closed ? path[(k - 1 + count) % count] : path[Mathf.Max(k - 1, 0)];
                Vector3 dir = (next - prev).normalized;
                if (side == Vector3.zero) side = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                side = Vector3.ProjectOnPlane(side, dir).normalized;
                Vector3 other = Vector3.Cross(dir, side);
                float u = i / (float)(rows - 1);
                float r = radius * (ribs > 0 ? 1f + ribDepth * Mathf.Sin(u * ribs * 2f * Mathf.PI) : 1f);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * 2f * Mathf.PI / sides;
                    Vector3 d = side * Mathf.Cos(a) + other * Mathf.Sin(a);
                    v.Add(path[k] + d * r); n.Add(d);
                }
            }
            Grid(t, 0, sides + 1, rows, true);
            if (ribs == 0) return Make(name, v, n, t);
            return Make(name, v, null, t);
        }

        /// <summary>A shell turned round the y axis: at each step of <paramref name="profile"/> (t along the length, r off the surface) an
        /// ring whose radius all round goes from <paramref name="a"/> to <paramref name="b"/> (angle 0 along x, a quarter turn along z). Edges along the length stay sharp.</summary>
        public static Mesh Band(string name, float[] a, float[] b, float length, (float t, float r)[] profile)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                var (t0, r0) = profile[i]; var (t1, r1) = profile[i + 1];
                float dy = (t1 - t0) * length, dr = r1 - r0;
                float len = Mathf.Max(1e-5f, Mathf.Sqrt(dy * dy + dr * dr));
                int start = v.Count, sides = a.Length;
                for (int row = 0; row < 2; row++)
                {
                    float u = row == 0 ? t0 : t1, r = row == 0 ? r0 : r1;
                    for (int s = 0; s <= sides; s++)
                    {
                        float ang = s * 2f * Mathf.PI / sides, c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                        float out_ = Mathf.Lerp(a[s % sides], b[s % sides], u) + r;
                        v.Add(new Vector3(c * out_, (u - 0.5f) * length, sn * out_));
                        Vector3 radial = new Vector3(c, 0f, sn);
                        n.Add((radial * (dy / len) + Vector3.up * (-dr / len)).normalized);
                    }
                }
                Grid(t, start, sides + 1, 2, true);
            }
            return Make(name, v, n, t);
        }

        /// <summary>A flat card facing +z, its picture upright along +y as seen from that side.</summary>
        public static Mesh Plate(string name, float width, float height)
        {
            float w = width * 0.5f, h = height * 0.5f;
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.SetVertices(new[] { new Vector3(w, -h, 0f), new Vector3(-w, -h, 0f), new Vector3(w, h, 0f), new Vector3(-w, h, 0f) });
            m.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        public static Vector3[] Ellipse(float rx, float rz, float y, int points = 32)
        {
            var p = new Vector3[points];
            for (int i = 0; i < points; i++)
            {
                float a = i * 2f * Mathf.PI / points;
                p[i] = new Vector3(Mathf.Cos(a) * rx, y, Mathf.Sin(a) * rz);
            }
            return p;
        }

        public static Vector3[] Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int points = 28)
        {
            var p = new Vector3[points];
            for (int i = 0; i < points; i++)
            {
                float u = i / (points - 1f), w = 1f - u;
                p[i] = w * w * w * a + 3f * w * w * u * b + 3f * w * u * u * c + u * u * u * d;
            }
            return p;
        }

        // ------------------------------------------------------------------ the helmet

        private const float VisorAz = 1.18f, VisorEl = 0.72f, VisorLift = 0.02f;

        private static Vector3 Dir(float az, float el) => new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        private static Vector3 VisorDir(float r, float a) => Dir(VisorAz * r * Mathf.Cos(a), VisorLift + VisorEl * r * Mathf.Sin(a));

        private static Vector3 Scaled(Vector3 d, Vector3 radii) => Vector3.Scale(d, radii);
        private static Vector3 Normal(Vector3 d, Vector3 radii) => new Vector3(d.x / radii.x, d.y / radii.y, d.z / radii.z).normalized;

        /// <summary>The glass: a bulged oval cut out of an ellipsoid. UV = the oval seen from the front.</summary>
        public static Mesh Visor(Vector3 radii)
        {
            const int rings = 9, around = 36;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            for (int j = 0; j <= rings; j++)
                for (int i = 0; i <= around; i++)
                {
                    float r = j / (float)rings, a = i * 2f * Mathf.PI / around;
                    Vector3 d = VisorDir(r, a);
                    v.Add(Scaled(d, radii) * 1.004f); n.Add(Normal(d, radii));
                    uv.Add(new Vector2(0.5f + 0.5f * r * Mathf.Cos(a), 0.5f + 0.5f * r * Mathf.Sin(a)));
                }
            Grid(t, 0, around + 1, rings + 1, false);
            var m = Make("SuitVisor", v, n, t);
            m.SetUVs(0, uv);
            m.RecalculateTangents();
            return m;
        }

        /// <summary>The hard shell: from the visor's edge round to the back of the head.</summary>
        public static Mesh Shell(Vector3 radii)
        {
            const int rings = 10, around = 36;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int j = 0; j <= rings; j++)
                for (int i = 0; i <= around; i++)
                {
                    float a = i * 2f * Mathf.PI / around;
                    Vector3 d = Vector3.Slerp(VisorDir(1f, a), new Vector3(0.0001f, 0f, -1f).normalized, j / (float)rings).normalized;
                    v.Add(Scaled(d, radii)); n.Add(Normal(d, radii));
                }
            Grid(t, 0, around + 1, rings + 1, false);
            return Make("SuitShell", v, n, t);
        }

        public static Mesh VisorRim(Vector3 radii, float thick)
        {
            var p = new Vector3[48];
            for (int i = 0; i < p.Length; i++) p[i] = Scaled(VisorDir(1f, i * 2f * Mathf.PI / p.Length), radii) * 1.008f;
            return Tube("SuitVisorRim", p, thick, true, 0, 0f, 8);
        }

        /// <summary>A sun brim over the glass: a band that stands off the shell above the visor.</summary>
        public static Mesh Brim(Vector3 radii)
        {
            var p = new Vector3[25];
            for (int i = 0; i < p.Length; i++)
            {
                float a = Mathf.Lerp(0.12f, 0.88f, i / 24f) * Mathf.PI;
                float lift = Mathf.Sin(Mathf.Clamp01(i / 24f) * Mathf.PI);
                p[i] = Scaled(VisorDir(1.07f, a), radii) * (1.015f + 0.035f * lift);
            }
            return Tube("SuitBrim", p, 0.011f, false, 0, 0f, 8);
        }
    }
}
