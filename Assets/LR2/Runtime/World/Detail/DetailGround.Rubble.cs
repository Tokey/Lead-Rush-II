using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Rubble lumps: a broken piece of floor slab round the points of its old mesh, with flat breaks, stones in them, spalls and steel
    /// that sticks out. The berms stay as they are: what was added to them was not seen and cost many draws.
    /// </summary>
    internal sealed partial class DetailGround
    {
        // ------------------------------------------------------------------------------------------------ the old meshes

        private static readonly Vector3[] RubbleC =
        {
            new Vector3(-0.042190f, -0.050073f, 0.024276f), new Vector3(-0.036575f, -0.065556f, 0.043310f), new Vector3(0.000451f, -0.043168f, 0.023393f)
        };
        private static readonly Vector3[] RubbleS =
        {
            new Vector3(1.043341f, 1.056124f, 1.079170f), new Vector3(1.016481f, 1.004900f, 1.065419f), new Vector3(1.043179f, 0.997933f, 1.148998f)
        };

        /// <summary>Which of the three meshes this is, or -1 if it cannot be told (a lump that is batched has another box).</summary>
        private static int RubbleVariant(DetailHost h)
        {
            if (Is(h, "RubbleChunk"))
            {
                int best = -1; float least = 0.01f;
                for (int v = 0; v < 3; v++)
                {
                    float e = Mathf.Abs(h.Size.z / RubbleS[v].z - (0.36f + 0.45f * (h.Size.y / RubbleS[v].y - 0.24f) / 0.26f));
                    if (e <= least) { least = e; best = v; }
                }
                return best;
            }
            int n = 0, k = h.Path.StartsWith("Deadsector", StringComparison.Ordinal) ? 0 : h.Path.StartsWith("Saltworks", StringComparison.Ordinal) ? 2 : 1;
            foreach (char c in h.Name) if (c >= '0' && c <= '9') n = n * 10 + (c - '0');
            return ((n - k) % 3 + 3) % 3;
        }

        /// <summary>The points of a lump in host space. Faces 0 to 3 are the sides (+z, -z, +x, -x), 5 columns of 4 rows from the foot
        /// up; face 4 is the top, 5 by 5.</summary>
        private sealed class Lump
        {
            public readonly Vector3[] P = new Vector3[105];
            public Vector3 Half;
            private readonly float _a, _b, _c;

            public Lump(DetailHost h, int v)
            {
                var src = v == 0 ? Rubble0 : v == 1 ? Rubble1 : Rubble2;
                for (int i = 0; i < P.Length; i++)
                {
                    var u = new Vector3(src[i * 3], src[i * 3 + 1], src[i * 3 + 2]) - RubbleC[v];
                    P[i] = new Vector3(u.x / RubbleS[v].x * h.Size.x, u.y / RubbleS[v].y * h.Size.y, u.z / RubbleS[v].z * h.Size.z);
                }
                Half = h.Size * 0.5f;
                // the ground is at zero in the world, which is a tilted plane here
                Vector4 x = h.ToWorld.GetColumn(0), y = h.ToWorld.GetColumn(1), z = h.ToWorld.GetColumn(2), o = h.ToWorld.GetColumn(3);
                _a = -x.y / y.y; _b = -z.y / y.y; _c = -o.y / y.y;
            }

            public float Ground(float x, float z) => _a * x + _b * z + _c;
            public float Over(Vector3 p) => p.y - Ground(p.x, p.z);

            public static int Rows(int face) => face == 4 ? 5 : 4;
            public Vector3 At(int face, int col, int row) => P[face * 20 + row * 5 + col];

            /// <summary>A point on a face: s along the columns and t up the rows, both 0 to 1.</summary>
            public Vector3 Point(int face, float s, float t)
            {
                int rows = Rows(face);
                float x = Mathf.Clamp01(s) * 4f, y = Mathf.Clamp01(t) * (rows - 1);
                int c = Mathf.Min((int)x, 3), r = Mathf.Min((int)y, rows - 2);
                x -= c; y -= r;
                return Vector3.Lerp(Vector3.Lerp(At(face, c, r), At(face, c + 1, r), x), Vector3.Lerp(At(face, c, r + 1), At(face, c + 1, r + 1), x), y);
            }

            /// <summary>The point of a side face at height y (host), on the line up the face at s. Over the top: the top row.</summary>
            public Vector3 AtHeight(int face, float s, float y)
            {
                Vector3 a = Point(face, s, 0f);
                for (int i = 1; i <= 12; i++)
                {
                    Vector3 b = Point(face, s, i / 12f);
                    if (b.y >= y) return Vector3.Lerp(a, b, Mathf.InverseLerp(a.y, b.y, y));
                    a = b;
                }
                return a;
            }

            public Vector3 Inside(Vector3 p, float over = 0.024f) => new Vector3(Mathf.Clamp(p.x, -Half.x - over, Half.x + over), Mathf.Min(p.y, Half.y + over), Mathf.Clamp(p.z, -Half.z - over, Half.z + over));
        }

        /// <summary>A flat triangle that faces away from <paramref name="away"/>.</summary>
        private static void Facet(DetailSink s, Vector3 a, Vector3 b, Vector3 c, Vector3 away)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n = n.normalized;
            if (Vector3.Dot(n, away) < 0f) n = -n;
            s.Tri(a, b, c, n);
        }

        /// <summary>A bar through the points. The first end is in concrete and stays open; at the far levels it has fewer sides.</summary>
        private static void Bar(DetailSink s, IReadOnlyList<Vector3> path, float radius, int sides, int last)
        {
            for (int l = 0; l <= last && l < s.Levels; l++)
            {
                if (!s.Level(l) || radius * 2f < s.Error(l) * 0.7f) continue;
                int n = l == 0 ? sides : l == 1 && sides > 4 ? 4 : 3, m = path.Count;
                int[] before = null;
                Vector3 x = Vector3.zero;
                for (int i = 0; i < m; i++)
                {
                    Vector3 d = ((i + 1 < m ? (path[i + 1] - path[i]).normalized : Vector3.zero) + (i > 0 ? (path[i] - path[i - 1]).normalized : Vector3.zero)).normalized;
                    if (i == 0) x = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    else x = (x - d * Vector3.Dot(x, d)).normalized;
                    Vector3 y = Vector3.Cross(d, x);
                    var ring = new int[n + 1];
                    for (int k = 0; k <= n; k++)
                    {
                        float w = (k % n) * Mathf.PI * 2f / n;
                        Vector3 o = x * Mathf.Cos(w) + y * Mathf.Sin(w);
                        ring[k] = s.V(path[i] + o * radius, o, new Vector2(k * radius * 2f, i * 0.1f));
                    }
                    if (before != null) for (int k = 0; k < n; k++) s.Q(before[k], before[k + 1], ring[k + 1], ring[k]);
                    before = ring;
                    if (i < m - 1) continue;
                    // the cut end
                    Vector3 Rim(int k) { float w = k * Mathf.PI * 2f / n; return path[i] + (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * radius; }
                    for (int k = 1; k + 1 < n; k++) s.Tri(Rim(0), Rim(k), Rim(k + 1), d);
                }
            }
        }

        /// <summary>A broken block: eight corners out of true, no bottom.</summary>
        private static void Block(DetailSink s, Vector3 c, Vector3 size, Quaternion q, float jitter, ref DetailRng r, int last, float roof = 1e9f)
        {
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                var o = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                float jx = Mathf.Min(jitter, size.x * 0.2f), jy = Mathf.Min(jitter, size.y * 0.28f), jz = Mathf.Min(jitter, size.z * 0.2f);
                p[i] = c + q * (Vector3.Scale(o, size) + new Vector3(r.Range(-jx, jx), (i & 2) == 0 ? -0.006f : r.Range(-jy, jy * 0.5f), r.Range(-jz, jz)));
                p[i].y = Mathf.Min(p[i].y, roof);
            }
            Vector3 mid = Vector3.zero;
            foreach (var v in p) mid += v * 0.125f;
            for (int l = 0; l <= last && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                void Face(int a, int b, int d, int e) { Vector3 away = (p[a] + p[b] + p[d] + p[e]) * 0.25f - mid; Facet(s, p[a], p[b], p[d], away); Facet(s, p[a], p[d], p[e], away); }
                Face(2, 3, 7, 6); Face(0, 1, 3, 2); Face(5, 4, 6, 7); Face(1, 5, 7, 3); Face(4, 0, 2, 6);
            }
        }

        // ------------------------------------------------------------------------------------------------ a lump

        /// <summary>A convex piece cut by flat planes: the formed face of the slab, a few clean breaks and the ground.
        /// Every plane lies on or outside the old mesh, so its shadow stays behind the new skin.</summary>
        private sealed class Cut
        {
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<float> D = new List<float>();
            /// <summary>One outline for each plane, empty where the plane cuts nothing.</summary>
            public readonly List<Vector3[]> Face = new List<Vector3[]>();

            public void Add(Vector3 n, float d) { N.Add(n); D.Add(d); }

            /// <summary>The plane with this normal that touches the outermost of the points.</summary>
            public void Touch(Vector3 n, List<Vector3> points)
            {
                float d = -1e9f;
                foreach (var p in points) d = Mathf.Max(d, Vector3.Dot(n, p));
                Add(n, d + 0.001f);
            }

            public void Build()
            {
                var corners = new List<Vector3>();
                for (int i = 0; i < N.Count; i++)
                {
                    Vector3 n = N[i], u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(n, u), c = n * D[i];
                    var poly = new List<Vector3> { c - u * 3f - v * 3f, c + u * 3f - v * 3f, c + u * 3f + v * 3f, c - u * 3f + v * 3f };
                    for (int j = 0; j < N.Count && poly.Count > 2; j++)
                    {
                        if (j == i) continue;
                        var next = new List<Vector3>(poly.Count + 1);
                        for (int k = 0; k < poly.Count; k++)
                        {
                            Vector3 a = poly[k], b = poly[(k + 1) % poly.Count];
                            float da = Vector3.Dot(N[j], a) - D[j], db = Vector3.Dot(N[j], b) - D[j];
                            if (da <= 0f) next.Add(a);
                            if (da < 0f && db > 0f || da > 0f && db < 0f) next.Add(Vector3.Lerp(a, b, da / (da - db)));
                        }
                        poly = next;
                    }
                    // corners that nearly meet become one, the same one for every face, so no gap and no sliver
                    var kept = new List<Vector3>(poly.Count);
                    foreach (var p in poly)
                    {
                        Vector3 q = p;
                        bool had = false;
                        foreach (var o in corners) if ((o - p).sqrMagnitude < 0.008f * 0.008f) { q = o; had = true; break; }
                        if (!had) corners.Add(p);
                        if (!kept.Contains(q)) kept.Add(q);
                    }
                    Face.Add(kept.Count > 2 ? kept.ToArray() : Array.Empty<Vector3>());
                }
            }

            public Vector3 Middle(int i)
            {
                Vector3 m = Vector3.zero;
                foreach (var p in Face[i]) m += p / Face[i].Length;
                return m;
            }

            public float Area(int i)
            {
                float a = 0f;
                for (int k = 1; k + 1 < Face[i].Length; k++) a += Vector3.Cross(Face[i][k] - Face[i][0], Face[i][k + 1] - Face[i][0]).magnitude * 0.5f;
                return a;
            }

            /// <summary>How far from the point of a face to the nearest of its edges; below zero outside it.</summary>
            public float Room(int i, Vector3 p)
            {
                var f = Face[i];
                Vector3 mid = Middle(i);
                float room = 1e9f;
                for (int k = 0; k < f.Length; k++)
                {
                    Vector3 e = f[(k + 1) % f.Length] - f[k], inward = Vector3.Cross(N[i], e).normalized;
                    if (Vector3.Dot(inward, mid - f[k]) < 0f) inward = -inward;
                    room = Mathf.Min(room, Vector3.Dot(p - f[k], inward));
                }
                return room;
            }

            /// <summary>How far the piece reaches in a level direction at the height y.</summary>
            public float Reach(Vector3 dir, float y, int sides)
            {
                float t = 3f;
                for (int i = 1; i < sides; i++)
                {
                    float along = Vector3.Dot(N[i], dir);
                    if (along > 0.05f) t = Mathf.Min(t, (D[i] - N[i].y * y) / along);
                }
                return Mathf.Max(0f, t);
            }
        }

        /// <summary>The piece round the old mesh. Plane 0 is the ground, 1 the formed face, then the breaks, then the box of the host.</summary>
        private static Cut Lay(Lump g, int seed, bool arris)
        {
            var points = new List<Vector3>(160);
            for (int i = 0; i < g.P.Length; i++) if (g.Over(g.P[i]) > -0.02f) points.Add(g.P[i]);
            for (int f = 0; f < 4; f++)
                for (int k = 0; k <= 8; k++)
                {
                    Vector3 p = g.Point(f, k / 8f, 0f);
                    points.Add(g.AtHeight(f, k / 8f, g.Ground(p.x, p.z) - 0.02f));
                }
            var r = new DetailRng(seed, 210);
            var cut = new Cut();
            float gx = g.Ground(1f, 0f) - g.Ground(0f, 0f), gz = g.Ground(0f, 1f) - g.Ground(0f, 0f);
            Vector3 low = new Vector3(gx, -1f, gz);
            cut.Add(low / low.magnitude, -(g.Ground(0f, 0f) - 0.012f) / low.magnitude);
            // the formed face follows the lie of the old top
            float xy = 0f, xx = 0f, zy = 0f, zz = 0f;
            Vector3 mean = Vector3.zero;
            for (int i = 80; i < 105; i++) mean += g.P[i] / 25f;
            for (int i = 80; i < 105; i++) { Vector3 p = g.P[i] - mean; xy += p.x * p.y; xx += p.x * p.x; zy += p.z * p.y; zz += p.z * p.z; }
            cut.Touch(new Vector3(-Mathf.Clamp(xy / Mathf.Max(1e-4f, xx), -0.3f, 0.3f), 1f, -Mathf.Clamp(zy / Mathf.Max(1e-4f, zz), -0.3f, 0.3f)).normalized, points);
            // the breaks: one along each old side, turned a little and leaning as that side does, so that it lies close on it
            for (int f = 0; f < 4; f++)
            {
                Vector3 along = g.At(f, 4, 0) - g.At(f, 0, 0), h = Vector3.Cross(along, Vector3.up).normalized;
                if (Vector3.Dot(h, g.At(f, 2, 0)) < 0f) h = -h;
                h = Quaternion.AngleAxis(r.Range(-9f, 9f), Vector3.up) * h;
                float best = 1e9f, lean = 0f;
                for (int k = 0; k <= 7; k++)
                {
                    float a = k * 0.12f;
                    Vector3 n = h * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    float far = -1e9f, sum = 0f;
                    foreach (var p in points) far = Mathf.Max(far, Vector3.Dot(n, p));
                    for (int row = 0; row < 4; row++)
                        for (int col = 0; col < 5; col++) sum += far - Vector3.Dot(n, g.At(f, col, row));
                    if (sum < best) { best = sum; lean = a; }
                }
                cut.Touch(h * Mathf.Cos(lean) + Vector3.up * Mathf.Sin(lean), points);
            }
            // and one that took the edge off the formed face, where a corner broke away
            if (arris)
            {
                float w = r.Range(0f, 6.28f), a = r.Range(0.65f, 0.95f);
                cut.Touch(new Vector3(Mathf.Cos(w) * Mathf.Cos(a), Mathf.Sin(a), Mathf.Sin(w) * Mathf.Cos(a)), points);
            }
            // never past the box of the host
            Vector3 half = g.Half + Vector3.one * 0.018f;
            cut.Add(Vector3.right, half.x); cut.Add(Vector3.left, half.x); cut.Add(Vector3.forward, half.z); cut.Add(Vector3.back, half.z); cut.Add(Vector3.up, half.y);
            cut.Build();
            return cut;
        }

        /// <summary>A flat face, or one with a shallow spall of radius round the point.</summary>
        private static void Break(DetailSink s, Cut c, int f, Vector3 at, float radius, float depth, int seed)
        {
            var p = c.Face[f];
            Vector3 n = c.N[f];
            if (radius <= 0f)
            {
                for (int k = 1; k + 1 < p.Length; k++) Facet(s, p[0], p[k], p[k + 1], n);
                return;
            }
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(n, u);
            float Angle(Vector3 q) => Mathf.Atan2(Vector3.Dot(q - at, v), Vector3.Dot(q - at, u));
            // rays from the middle of the spall: through every corner of the face and a few more for the ragged rim
            var rays = new List<float>(16);
            foreach (var q in p) rays.Add(Angle(q));
            int corners = rays.Count;
            for (int k = 0; k < 7; k++)
            {
                float a = -Mathf.PI + (k + 0.37f) * Mathf.PI * 2f / 7f;
                bool near = false;
                for (int j = 0; j < corners; j++) near |= Mathf.Abs(Mathf.Atan2(Mathf.Sin(a - rays[j]), Mathf.Cos(a - rays[j]))) < 0.21f;
                if (!near) rays.Add(a);
            }
            rays.Sort();
            Vector3 Edge(float a)
            {
                Vector3 d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                float t = 3f;
                for (int k = 0; k < p.Length; k++)
                {
                    Vector3 e = p[(k + 1) % p.Length] - p[k], inward = Vector3.Cross(n, e).normalized;
                    if (Vector3.Dot(inward, c.Middle(f) - p[k]) < 0f) inward = -inward;
                    float towards = -Vector3.Dot(d, inward);
                    if (towards > 1e-4f) t = Mathf.Min(t, Mathf.Max(0f, Vector3.Dot(at - p[k], inward)) / towards);
                }
                return at + d * t;
            }
            int m = rays.Count;
            var outer = new Vector3[m]; var rim = new Vector3[m]; var bed = new Vector3[m];
            for (int i = 0; i < m; i++)
            {
                var q = new DetailRng(seed, i);
                Vector3 d = u * Mathf.Cos(rays[i]) + v * Mathf.Sin(rays[i]);
                outer[i] = Edge(rays[i]);
                // long one way and ragged, so it reads as a flake that came away and not as a drilled hole
                float off = rays[i] - seed % 31 * 0.2f, narrow = 1f - 0.55f * Mathf.Abs(Mathf.Sin(off));
                rim[i] = at + d * radius * narrow * q.Range(0.6f, 1.25f);
                if ((rim[i] - at).sqrMagnitude > (outer[i] - at).sqrMagnitude * 0.8f) rim[i] = Vector3.Lerp(at, outer[i], 0.88f);
                bed[i] = Vector3.Lerp(at, rim[i], q.Range(0.55f, 0.75f)) - n * depth * q.Range(0.7f, 1f);
            }
            Vector3 floor = at - n * depth;
            for (int i = 0; i < m; i++)
            {
                int j = (i + 1) % m;
                Facet(s, outer[i], outer[j], rim[j], n); Facet(s, outer[i], rim[j], rim[i], n);
                Facet(s, rim[i], rim[j], bed[j], n); Facet(s, rim[i], bed[j], bed[i], n);
                Facet(s, bed[i], bed[j], floor, n);
            }
        }

        /// <summary>A broken piece of slab 150 to 200 mm thick where the old warped box was, and what broke off round it.</summary>
        private static void Chunk(DetailHost h, int variant, DetailSink s)
        {
            var g = new Lump(h, variant);
            var r = new DetailRng(h.Seed, 201);
            const int Sides = 5;
            Cut cut = Lay(g, h.Seed, true), plain = Lay(g, h.Seed, false);
            // the breaks that have a face worth the name, the largest first
            var breaks = new List<int>();
            for (int i = 2; i < 2 + Sides; i++) if (cut.Face[i].Length > 2 && cut.Area(i) > 0.012f) breaks.Add(i);
            breaks.Sort((a, b) => cut.Area(b).CompareTo(cut.Area(a)));

            // far away the four-sided piece, but only where it is the lighter one
            static int Tris(Cut c) { int n = 0; for (int f = 1; f < c.Face.Count; f++) n += Math.Max(0, c.Face[f].Length - 2); return n; }
            if (Tris(plain) > Tris(cut)) plain = cut;
            // furthest: a low box, ten triangles; from there nothing of the shape is left to see
            Vector3 low = plain.Middle(1);

            // one or two spalls
            var spallAt = new Vector3[cut.Face.Count];
            var spallR = new float[cut.Face.Count];
            var spallDeep = new float[cut.Face.Count];
            int spalls = 1 + (h.Seed >> 5 & 1);
            for (int i = 0; i < breaks.Count && spalls > 0; i += 2)
            {
                int f = breaks[i];
                var p = cut.Face[f];
                Vector3 at = Vector3.Lerp(cut.Middle(f), p[r.Int(0, p.Length)], r.Range(0.15f, 0.4f));
                float radius = Mathf.Min(r.Range(0.075f, 0.11f), cut.Room(f, at) * 0.85f);
                if (radius < 0.025f) continue;
                spallAt[f] = at; spallR[f] = radius; spallDeep[f] = r.Range(0.01f, 0.012f); spalls--;
            }

            s.Begin(DetailMat.Host);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 4)
                {
                    float up = low.y, down = g.Ground(0f, 0f) - 0.01f;
                    DetailKit.One(s, l, new Vector3(0f, (up + down) * 0.5f, 0f), new Vector3(h.Size.x * 0.82f, up - down, h.Size.z * 0.82f), Quaternion.identity, DetailKit.Faces.Bottom);
                    continue;
                }
                var c = l < 3 ? cut : plain;
                // plane 0 is the ground and is never seen
                for (int f = 1; f < c.Face.Count; f++)
                    if (c.Face[f].Length > 2) Break(s, c, f, l == 0 ? spallAt[f] : default, l == 0 ? spallR[f] : 0f, l == 0 ? spallDeep[f] : 0f, h.Seed + f);
            }
            s.End();

            // stones of the aggregate in the breaks
            s.Begin(DetailMat.Host, false, 25f);
            if (s.Level(0) && breaks.Count > 0)
                for (int i = 0, set = 0; i < 90 && set < 22; i++)
                {
                    int f = breaks[r.Int(0, breaks.Count)];
                    var p = cut.Face[f];
                    int k = r.Int(0, p.Length);
                    float a = r.Next(), b = r.Next();
                    if (a + b > 1f) { a = 1f - a; b = 1f - b; }
                    Vector3 mid = cut.Middle(f), at = mid + (p[k] - mid) * a + (p[(k + 1) % p.Length] - mid) * b, n = cut.N[f];
                    float size = r.Range(0.01f, 0.019f), turn = r.Range(0f, 6.28f);
                    if (g.Over(at) < 0.025f || cut.Room(f, at) < size * 1.4f || spallR[f] > 0f && (at - spallAt[f]).magnitude < spallR[f] + size) continue;
                    set++;
                    Vector3 x = Vector3.Cross(n, Vector3.up).normalized, y = Vector3.Cross(n, x);
                    var ring = new Vector3[3];
                    for (int j = 0; j < 3; j++) { float w = turn + j * 2.09f + r.Range(-0.4f, 0.4f); ring[j] = at - n * 0.001f + (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * size * r.Range(0.8f, 1.25f); }
                    Vector3 tip = at + n * r.Range(0.004f, 0.008f) + (x * r.Bell() + y * r.Bell()) * size * 0.4f;
                    for (int j = 0; j < 3; j++) Facet(s, ring[j], ring[(j + 1) % 3], tip, (ring[j] + ring[(j + 1) % 3]) * 0.5f - at + n * 0.01f);
                }
            s.End();

            // the steel of the slab, out of one break: the one that stands furthest inside the box has the most room for it
            int barFace = -1;
            float best = -1e9f;
            foreach (int f in breaks)
            {
                Vector3 n = cut.N[f], m = cut.Middle(f);
                float room = Vector3.Dot(g.Half, new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.z))) - Vector3.Dot(m, new Vector3(n.x, 0f, n.z));
                float score = Mathf.Min(0.1f, room) * 3f + cut.Area(f) + Mathf.Min(0.15f, g.Over(m)) + r.Range(0f, 0.1f);
                if (score > best) { best = score; barFace = f; }
            }
            if (barFace >= 0 && r.Next() > 0.45f)
            {
                Vector3 n = cut.N[barFace], mid = cut.Middle(barFace);
                Vector3 away = new Vector3(n.x, 0f, n.z).normalized, side = Vector3.Cross(Vector3.up, away);
                // up the face, towards the formed face of the slab
                Vector3 up = (Vector3.up - n * n.y).normalized;
                float top = -1e9f;
                foreach (var p in cut.Face[barFace]) top = Mathf.Max(top, Vector3.Dot(p - mid, up));
                float high = Mathf.Max(0f, top - r.Range(0.05f, 0.065f));
                int count = r.Chance(0.4f) ? 3 : 2;
                s.Begin(DetailMat.Rust, false, 40f);
                for (int i = 0; i < count; i++)
                {
                    Vector3 root = mid + up * high + side * ((i - (count - 1) * 0.5f) * 0.13f + r.Range(-0.02f, 0.02f));
                    // the root has to lie in the face itself
                    for (int k = 0; k < 8 && cut.Room(barFace, root) < 0.012f; k++) root = Vector3.Lerp(root, mid, 0.3f);
                    float stick = r.Range(0.05f, 0.1f), total = r.Range(0.12f, 0.2f), bend = r.Range(25f, 70f) * Mathf.Deg2Rad;
                    Vector3 b = root + away * stick;
                    Vector3 c = b + (away * Mathf.Cos(bend) + Vector3.down * Mathf.Sin(bend) + side * r.Range(-0.3f, 0.3f)).normalized * Mathf.Max(0.05f, total - stick);
                    c.y = Mathf.Max(c.y, g.Ground(c.x, c.z) + 0.008f);
                    Bar(s, new[] { root - away * 0.03f, g.Inside(b), g.Inside(c) }, 0.0065f, 5, 2);
                }
                s.End();
            }

            // a thinner piece of slab that leans on another break
            int lean = breaks.Count > 0 ? breaks[r.Int(0, breaks.Count)] : -1;
            if ((h.Seed & 8) != 0 && lean >= 0 && lean != barFace)
            {
                Vector3 n = cut.N[lean], mid = cut.Middle(lean), outward = new Vector3(n.x, 0f, n.z).normalized, rise = (Vector3.up - n * n.y).normalized;
                float half = r.Range(0.11f, 0.17f), thick = r.Range(0.045f, 0.065f), tilt = r.Range(22f, 40f) * Mathf.Deg2Rad;
                float top = -1e9f, foot = g.Ground(mid.x, mid.z);
                foreach (var p in cut.Face[lean]) top = Mathf.Max(top, p.y);
                Vector3 hold = mid + rise * ((Mathf.Min(top - 0.02f, foot + 2f * half * Mathf.Sin(tilt)) - mid.y) / rise.y);
                tilt = Mathf.Asin(Mathf.Clamp((hold.y - foot) / (2f * half), 0.2f, 0.75f));
                Vector3 down = outward * Mathf.Cos(tilt) + Vector3.down * Mathf.Sin(tilt), up = outward * Mathf.Sin(tilt) + Vector3.up * Mathf.Cos(tilt);
                Vector3 at = hold + up * (thick * 0.55f) + down * half * 0.92f;
                var o = new List<Vector2>();
                float wide = r.Range(0.08f, 0.13f);
                // two square-cut corners and a torn end
                o.Add(new Vector2(-half * r.Range(0.9f, 1.05f), -wide * r.Range(0.8f, 1f)));
                o.Add(new Vector2(half * r.Range(0.1f, 0.5f), -wide * r.Range(0.85f, 1.15f)));
                o.Add(new Vector2(half * r.Range(0.95f, 1.15f), -wide * r.Range(0.3f, 0.8f)));
                o.Add(new Vector2(half * r.Range(0.5f, 0.75f), wide * r.Range(-0.1f, 0.3f)));
                o.Add(new Vector2(half * r.Range(0.8f, 1f), wide * r.Range(0.75f, 1.05f)));
                o.Add(new Vector2(-half * r.Range(0.1f, 0.4f), wide * r.Range(0.55f, 0.85f)));
                o.Add(new Vector2(-half * r.Range(0.9f, 1.1f), wide * r.Range(0.8f, 1.1f)));
                // what is high stays within the box (fair play): the whole piece moves in until it does
                var q = Quaternion.LookRotation(up, Vector3.Cross(up, down));
                Vector3 over = Vector3.zero, under = Vector3.zero;
                foreach (var c in o)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p = at + q * new Vector3(c.x, c.y, thick * 0.5f * side);
                        if (g.Over(p) < 0.14f) continue;
                        over = Vector3.Max(over, p - g.Half - Vector3.one * 0.022f);
                        under = Vector3.Max(under, -p - g.Half - Vector3.one * 0.022f);
                    }
                at += new Vector3(under.x - over.x, -over.y, under.z - over.z);
                s.Begin(DetailMat.Host, false, 60f);
                DetailKit.Slab(s, o, thick, at, q, 0f, false);
                s.End();
            }

            // blocks that broke off: two against the lump, one a step away
            float turn0 = r.Range(0f, 6.28f);
            int blocks = 2 + (h.Seed >> 4 & 1);
            float Reach(Vector3 d) => cut.Reach(d, g.Ground(0f, 0f), 2 + Sides + 4);
            s.Begin(DetailMat.Host, false, 60f);
            for (int i = 0; i < blocks; i++)
            {
                float w = turn0 + i * 6.28f / blocks + r.Range(-0.5f, 0.5f);
                var d = new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w));
                bool brick = i == 1 && r.Chance(0.4f);
                var size = brick ? new Vector3(0.105f, 0.065f, 0.102f) : new Vector3(r.Range(0.09f, 0.215f), r.Range(0.045f, 0.075f), r.Range(0.06f, 0.105f));
                float far = Reach(d) + (i < 2 ? size.z * 0.3f : r.Range(0.1f, 0.18f));
                Vector3 c = d * far;
                c.y = g.Ground(c.x, c.z) + size.y * 0.42f;
                // lying across the way to the lump
                var q = Quaternion.AngleAxis(90f - w * Mathf.Rad2Deg + r.Range(-30f, 30f), Vector3.up) * Quaternion.AngleAxis(r.Range(-9f, 9f), Vector3.right) * Quaternion.AngleAxis(r.Range(-7f, 7f), Vector3.forward);
                Block(s, c, size, q, brick ? 0.004f : 0.018f, ref r, 2);
            }
            s.End();

            // a few thick splinters close to the foot
            s.Begin(DetailMat.Host, false, 25f);
            float heap = turn0 + 1.6f;
            for (int i = 0; i < 5; i++)
            {
                float w = i < 3 ? heap + r.Range(-0.3f, 0.3f) : r.Range(0f, 6.28f);
                var d = new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w));
                float size = r.Range(0.018f, 0.038f);
                Vector3 p = d * (Reach(d) + r.Range(0.01f, 0.1f));
                p.y = g.Ground(p.x, p.z) - 0.002f;
                Splinter(s, p, size, w + i, ref r);
            }
            s.End();
        }

        /// <summary>A thick chip of concrete: four steep sides and a top that lies askew.</summary>
        private static void Splinter(DetailSink s, Vector3 p, float size, float turn, ref DetailRng r)
        {
            float thin = r.Range(0.55f, 0.8f), high = size * thin * r.Range(1.1f, 1.5f);
            var ring = new Vector3[4]; var top = new Vector3[4];
            Quaternion q = Quaternion.AngleAxis(turn * 57f, Vector3.up);
            for (int k = 0; k < 4; k++)
            {
                float t = (k + r.Range(-0.3f, 0.3f)) * 1.57f;
                ring[k] = p + q * new Vector3(Mathf.Cos(t) * 1.25f, 0f, Mathf.Sin(t) * thin) * (size * r.Range(0.75f, 1f));
            }
            for (int k = 0; k < 4; k++) top[k] = Vector3.Lerp(p, ring[k], 0.75f) + Vector3.up * (high * (k < 2 ? 1f : 0.7f));
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l) || size < (l == 0 ? 0f : 0.03f)) continue;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 a = ring[k], b = ring[(k + 1) & 3], away = (a + b) * 0.5f - p + Vector3.up * 0.01f;
                    Facet(s, a, b, top[k], away); Facet(s, b, top[(k + 1) & 3], top[k], away);
                }
                Facet(s, top[0], top[1], top[2], Vector3.up); Facet(s, top[0], top[2], top[3], Vector3.up);
            }
        }

        // ------------------------------------------------------------------------------------------------ the old meshes, as they are
        // Unit space, asset order. Faces +z, -z, +x, -x of 5 by 4 points, then +y of 5 by 5 (the bottom is left out).

        private static readonly float[] Rubble0 =
        {
            -0.564f, -0.500f, 0.564f, -0.217f, -0.500f, 0.434f, 0.000f, -0.500f, 0.517f, 0.242f, -0.500f, 0.483f, 0.382f, -0.500f, 0.382f,
            -0.425f, -0.225f, 0.510f, -0.217f, -0.117f, 0.434f, 0.000f, -0.150f, 0.517f, 0.242f, -0.136f, 0.483f, 0.382f, -0.096f, 0.382f,
            -0.242f, -0.008f, 0.413f, -0.138f, 0.069f, 0.446f, 0.000f, 0.150f, 0.517f, 0.242f, 0.136f, 0.483f, 0.382f, 0.096f, 0.382f,
            -0.125f, 0.171f, 0.401f, -0.016f, 0.281f, 0.463f, 0.099f, 0.341f, 0.461f, 0.242f, 0.409f, 0.483f, 0.382f, 0.287f, 0.382f,
            0.400f, -0.500f, -0.400f, 0.200f, -0.500f, -0.401f, 0.000f, -0.500f, -0.427f, -0.246f, -0.513f, -0.515f, -0.333f, -0.578f, -0.350f,
            0.400f, -0.103f, -0.400f, 0.200f, -0.103f, -0.401f, 0.006f, -0.116f, -0.421f, -0.144f, -0.204f, -0.412f, -0.269f, -0.302f, -0.299f,
            0.400f, 0.103f, -0.400f, 0.200f, 0.103f, -0.401f, 0.085f, 0.078f, -0.381f, -0.050f, 0.029f, -0.303f, -0.141f, -0.066f, -0.329f,
            0.400f, 0.309f, -0.400f, 0.263f, 0.271f, -0.342f, 0.164f, 0.277f, -0.313f, 0.091f, 0.214f, -0.341f, 0.004f, 0.105f, -0.318f,
            0.382f, -0.500f, 0.382f, 0.404f, -0.500f, 0.202f, 0.453f, -0.500f, 0.000f, 0.479f, -0.500f, -0.240f, 0.400f, -0.500f, -0.400f,
            0.382f, -0.096f, 0.382f, 0.404f, -0.104f, 0.202f, 0.453f, -0.124f, 0.000f, 0.479f, -0.135f, -0.240f, 0.400f, -0.103f, -0.400f,
            0.382f, 0.096f, 0.382f, 0.404f, 0.104f, 0.202f, 0.453f, 0.124f, 0.000f, 0.479f, 0.135f, -0.240f, 0.400f, 0.103f, -0.400f,
            0.382f, 0.287f, 0.382f, 0.404f, 0.313f, 0.202f, 0.453f, 0.373f, 0.000f, 0.479f, 0.404f, -0.240f, 0.400f, 0.309f, -0.400f,
            -0.333f, -0.578f, -0.350f, -0.440f, -0.523f, -0.209f, -0.442f, -0.500f, 0.000f, -0.458f, -0.500f, 0.229f, -0.564f, -0.500f, 0.564f,
            -0.269f, -0.302f, -0.299f, -0.308f, -0.172f, -0.137f, -0.371f, -0.143f, 0.002f, -0.430f, -0.193f, 0.238f, -0.425f, -0.225f, 0.510f,
            -0.141f, -0.066f, -0.329f, -0.200f, -0.027f, -0.161f, -0.260f, 0.006f, -0.009f, -0.302f, 0.008f, 0.218f, -0.242f, -0.008f, 0.413f,
            0.004f, 0.105f, -0.318f, -0.057f, 0.126f, -0.159f, -0.115f, 0.149f, -0.019f, -0.156f, 0.201f, 0.182f, -0.125f, 0.171f, 0.401f,
            -0.125f, 0.171f, 0.401f, -0.016f, 0.281f, 0.463f, 0.099f, 0.341f, 0.461f, 0.242f, 0.409f, 0.483f, 0.382f, 0.287f, 0.382f,
            -0.156f, 0.201f, 0.182f, -0.041f, 0.298f, 0.213f, 0.077f, 0.370f, 0.232f, 0.270f, 0.478f, 0.270f, 0.404f, 0.313f, 0.202f,
            -0.115f, 0.149f, -0.019f, -0.041f, 0.222f, -0.018f, 0.050f, 0.355f, -0.009f, 0.260f, 0.453f, 0.000f, 0.453f, 0.373f, 0.000f,
            -0.057f, 0.126f, -0.159f, 0.019f, 0.222f, -0.166f, 0.108f, 0.352f, -0.182f, 0.233f, 0.389f, -0.233f, 0.479f, 0.404f, -0.240f,
            0.004f, 0.105f, -0.318f, 0.091f, 0.214f, -0.341f, 0.164f, 0.277f, -0.313f, 0.263f, 0.271f, -0.342f, 0.400f, 0.309f, -0.400f };

        private static readonly float[] Rubble1 =
        {
            -0.545f, -0.500f, 0.545f, -0.270f, -0.500f, 0.540f, 0.000f, -0.500f, 0.515f, 0.205f, -0.500f, 0.410f, 0.418f, -0.500f, 0.418f,
            -0.532f, -0.177f, 0.554f, -0.270f, -0.159f, 0.540f, 0.000f, -0.149f, 0.515f, 0.205f, -0.107f, 0.410f, 0.418f, -0.110f, 0.418f,
            -0.386f, 0.051f, 0.576f, -0.247f, 0.144f, 0.536f, 0.000f, 0.149f, 0.515f, 0.205f, 0.107f, 0.410f, 0.418f, 0.110f, 0.418f,
            -0.220f, 0.255f, 0.555f, -0.096f, 0.328f, 0.518f, 0.020f, 0.437f, 0.520f, 0.205f, 0.321f, 0.410f, 0.418f, 0.330f, 0.418f,
            0.412f, -0.500f, -0.412f, 0.233f, -0.500f, -0.466f, 0.000f, -0.500f, -0.472f, -0.245f, -0.500f, -0.489f, -0.411f, -0.568f, -0.477f,
            0.412f, -0.107f, -0.412f, 0.233f, -0.129f, -0.466f, 0.000f, -0.132f, -0.472f, -0.149f, -0.163f, -0.419f, -0.245f, -0.317f, -0.386f,
            0.412f, 0.107f, -0.412f, 0.233f, 0.129f, -0.466f, 0.049f, 0.108f, -0.444f, -0.044f, 0.029f, -0.414f, -0.127f, -0.065f, -0.378f,
            0.412f, 0.322f, -0.412f, 0.250f, 0.384f, -0.461f, 0.158f, 0.303f, -0.418f, 0.073f, 0.199f, -0.373f, -0.007f, 0.124f, -0.366f,
            0.418f, -0.500f, 0.418f, 0.456f, -0.500f, 0.228f, 0.472f, -0.500f, 0.000f, 0.450f, -0.500f, -0.225f, 0.412f, -0.500f, -0.412f,
            0.418f, -0.110f, 0.418f, 0.456f, -0.125f, 0.228f, 0.472f, -0.132f, 0.000f, 0.450f, -0.123f, -0.225f, 0.412f, -0.107f, -0.412f,
            0.418f, 0.110f, 0.418f, 0.456f, 0.125f, 0.228f, 0.472f, 0.132f, 0.000f, 0.450f, 0.123f, -0.225f, 0.412f, 0.107f, -0.412f,
            0.418f, 0.330f, 0.418f, 0.456f, 0.376f, 0.228f, 0.472f, 0.395f, 0.000f, 0.450f, 0.369f, -0.225f, 0.412f, 0.322f, -0.412f,
            -0.411f, -0.568f, -0.477f, -0.498f, -0.530f, -0.249f, -0.472f, -0.500f, 0.000f, -0.511f, -0.500f, 0.255f, -0.545f, -0.500f, 0.545f,
            -0.245f, -0.317f, -0.386f, -0.345f, -0.247f, -0.198f, -0.370f, -0.174f, 0.026f, -0.488f, -0.176f, 0.267f, -0.532f, -0.177f, 0.554f,
            -0.127f, -0.065f, -0.378f, -0.204f, -0.032f, -0.177f, -0.249f, 0.004f, 0.038f, -0.307f, 0.030f, 0.253f, -0.386f, 0.051f, 0.576f,
            -0.007f, 0.124f, -0.366f, -0.080f, 0.174f, -0.167f, -0.149f, 0.203f, 0.054f, -0.172f, 0.191f, 0.253f, -0.220f, 0.255f, 0.555f,
            -0.220f, 0.255f, 0.555f, -0.096f, 0.328f, 0.518f, 0.020f, 0.437f, 0.520f, 0.205f, 0.321f, 0.410f, 0.418f, 0.330f, 0.418f,
            -0.172f, 0.191f, 0.253f, -0.078f, 0.311f, 0.268f, 0.033f, 0.351f, 0.230f, 0.246f, 0.418f, 0.246f, 0.456f, 0.376f, 0.228f,
            -0.149f, 0.203f, 0.054f, -0.063f, 0.310f, 0.024f, 0.048f, 0.331f, 0.006f, 0.234f, 0.391f, 0.000f, 0.472f, 0.395f, 0.000f,
            -0.080f, 0.174f, -0.167f, 0.008f, 0.245f, -0.183f, 0.083f, 0.292f, -0.193f, 0.222f, 0.363f, -0.222f, 0.450f, 0.369f, -0.225f,
            -0.007f, 0.124f, -0.366f, 0.073f, 0.199f, -0.373f, 0.158f, 0.303f, -0.418f, 0.250f, 0.384f, -0.461f, 0.412f, 0.322f, -0.412f };

        private static readonly float[] Rubble2 =
        {
            -0.435f, -0.500f, 0.435f, -0.231f, -0.500f, 0.461f, 0.000f, -0.500f, 0.503f, 0.247f, -0.500f, 0.495f, 0.479f, -0.500f, 0.479f,
            -0.417f, -0.121f, 0.434f, -0.231f, -0.127f, 0.461f, 0.000f, -0.144f, 0.503f, 0.247f, -0.141f, 0.495f, 0.479f, -0.135f, 0.479f,
            -0.326f, 0.057f, 0.482f, -0.231f, 0.127f, 0.461f, 0.000f, 0.144f, 0.503f, 0.247f, 0.141f, 0.495f, 0.479f, 0.135f, 0.479f,
            -0.247f, 0.266f, 0.598f, -0.144f, 0.338f, 0.506f, 0.000f, 0.433f, 0.503f, 0.247f, 0.423f, 0.495f, 0.479f, 0.404f, 0.479f,
            0.401f, -0.500f, -0.401f, 0.276f, -0.500f, -0.551f, 0.000f, -0.500f, -0.522f, -0.237f, -0.500f, -0.473f, -0.465f, -0.542f, -0.518f,
            0.401f, -0.103f, -0.401f, 0.276f, -0.164f, -0.551f, 0.000f, -0.152f, -0.522f, -0.199f, -0.148f, -0.450f, -0.309f, -0.309f, -0.418f,
            0.401f, 0.103f, -0.401f, 0.276f, 0.164f, -0.551f, 0.034f, 0.130f, -0.512f, -0.094f, 0.035f, -0.423f, -0.166f, -0.053f, -0.315f,
            0.401f, 0.310f, -0.401f, 0.319f, 0.447f, -0.521f, 0.159f, 0.331f, -0.438f, 0.023f, 0.222f, -0.356f, -0.064f, 0.113f, -0.271f,
            0.479f, -0.500f, 0.479f, 0.448f, -0.500f, 0.224f, 0.427f, -0.500f, 0.000f, 0.522f, -0.500f, -0.261f, 0.401f, -0.500f, -0.401f,
            0.479f, -0.135f, 0.479f, 0.448f, -0.122f, 0.224f, 0.427f, -0.114f, 0.000f, 0.522f, -0.152f, -0.261f, 0.401f, -0.103f, -0.401f,
            0.479f, 0.135f, 0.479f, 0.448f, 0.122f, 0.224f, 0.427f, 0.114f, 0.000f, 0.522f, 0.152f, -0.261f, 0.401f, 0.103f, -0.401f,
            0.479f, 0.404f, 0.479f, 0.448f, 0.366f, 0.224f, 0.427f, 0.341f, 0.000f, 0.522f, 0.456f, -0.261f, 0.401f, 0.310f, -0.401f,
            -0.465f, -0.542f, -0.518f, -0.413f, -0.515f, -0.211f, -0.521f, -0.500f, 0.000f, -0.496f, -0.500f, 0.248f, -0.435f, -0.500f, 0.435f,
            -0.309f, -0.309f, -0.418f, -0.341f, -0.218f, -0.186f, -0.374f, -0.181f, 0.031f, -0.460f, -0.181f, 0.277f, -0.417f, -0.121f, 0.434f,
            -0.166f, -0.053f, -0.315f, -0.229f, -0.030f, -0.133f, -0.254f, 0.002f, 0.083f, -0.297f, 0.031f, 0.291f, -0.326f, 0.057f, 0.482f,
            -0.064f, 0.113f, -0.271f, -0.115f, 0.165f, -0.078f, -0.166f, 0.212f, 0.153f, -0.164f, 0.170f, 0.301f, -0.247f, 0.266f, 0.598f,
            -0.247f, 0.266f, 0.598f, -0.144f, 0.338f, 0.506f, 0.000f, 0.433f, 0.503f, 0.247f, 0.423f, 0.495f, 0.479f, 0.404f, 0.479f,
            -0.164f, 0.170f, 0.301f, -0.097f, 0.286f, 0.278f, 0.000f, 0.420f, 0.246f, 0.243f, 0.412f, 0.243f, 0.448f, 0.366f, 0.224f,
            -0.166f, 0.212f, 0.153f, -0.071f, 0.348f, 0.092f, 0.046f, 0.357f, 0.022f, 0.244f, 0.416f, 0.000f, 0.427f, 0.341f, 0.000f,
            -0.115f, 0.165f, -0.078f, -0.016f, 0.194f, -0.115f, 0.076f, 0.227f, -0.150f, 0.204f, 0.318f, -0.204f, 0.522f, 0.456f, -0.261f,
            -0.064f, 0.113f, -0.271f, 0.023f, 0.222f, -0.356f, 0.159f, 0.331f, -0.438f, 0.319f, 0.447f, -0.521f, 0.401f, 0.310f, -0.401f };
    }
}
