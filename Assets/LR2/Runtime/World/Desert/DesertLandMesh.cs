using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Desert
{
    /// <summary>Builds the land's own shapes: flat shaded faces with metre coordinates, rocks, slabs, tubes.</summary>
    public sealed class LandMesh
    {
        public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<int> T = new List<int>();

        public int Triangles => T.Count / 3;

        private static Vector2 Flat(Vector3 p, Vector3 n)
        {
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            return y > x && y > z ? new Vector2(p.x, p.z) : x > z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) return;
            n.Normalize();
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            N.Add(n); N.Add(n); N.Add(n);
            Uv.Add(Flat(a, n)); Uv.Add(Flat(b, n)); Uv.Add(Flat(c, n));
            T.Add(i); T.Add(i + 1); T.Add(i + 2);
        }

        /// <summary>Corners in clockwise order seen from the front.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            if (n == Vector3.zero) n = Vector3.up;
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            for (int k = 0; k < 4; k++) N.Add(n);
            Uv.Add(ua); Uv.Add(ub); Uv.Add(uc); Uv.Add(ud);
            T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
        }

        /// <summary>Rings of the same number of points, each running with rising angle round the up axis, from the lowest one.</summary>
        public void Stack(Vector3[][] rings, bool bottom, bool top)
        {
            int n = rings[0].Length;
            for (int r = 0; r + 1 < rings.Length; r++)
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Quad(rings[r][i], rings[r + 1][i], rings[r + 1][j], rings[r][j]);
                }
            void Cap(Vector3[] ring, bool up)
            {
                Vector3 m = Vector3.zero;
                foreach (var p in ring) m += p;
                m /= n;
                for (int i = 0; i < n; i++)
                    if (up) Tri(m, ring[(i + 1) % n], ring[i]);
                    else Tri(m, ring[i], ring[(i + 1) % n]);
            }
            if (top) Cap(rings[rings.Length - 1], true);
            if (bottom) Cap(rings[0], false);
        }

        /// <summary>A box with broken corners; <paramref name="rough"/> moves each corner by up to this.</summary>
        public void Box(Vector3 at, Vector3 size, Quaternion q, float rough = 0f, int seed = 0, float bevel = 0f)
        {
            Vector3 h = size * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.45f);
            var off = new Vector2[4];
            for (int i = 0; i < 4; i++) off[i] = rough > 0f ? new Vector2(LandNoise.Hash(seed, i, 131) - 0.5f, LandNoise.Hash(seed, i, 132) - 0.5f) * rough : Vector2.zero;
            var rings = new Vector3[b > 0f ? 4 : 2][];
            for (int r = 0; r < rings.Length; r++)
            {
                float y, inset = 0f;
                if (rings.Length == 2) y = r == 0 ? -h.y : h.y;
                else { y = r == 0 ? -h.y : r == 1 ? -h.y + b : r == 2 ? h.y - b : h.y; inset = r == 0 || r == 3 ? b : 0f; }
                var ring = new Vector3[b > 0f ? 8 : 4];
                for (int i = 0; i < 4; i++)
                {
                    float sx = i == 0 || i == 3 ? 1f : -1f, sz = i < 2 ? 1f : -1f;
                    float cx = sx * (h.x - inset) + off[i].x, cz = sz * (h.z - inset) + off[i].y;
                    float wob = rough > 0f ? (LandNoise.Hash(seed, i + r * 7, 133) - 0.5f) * rough * 0.5f : 0f;
                    if (b > 0f)
                    {
                        // two points at each corner: the upright edge is cut off too
                        bool xFirst = i == 0 || i == 2;
                        var one = new Vector3(cx, y + wob, cz - sz * b);
                        var two = new Vector3(cx - sx * b, y + wob, cz);
                        ring[i * 2] = at + q * (xFirst ? one : two);
                        ring[i * 2 + 1] = at + q * (xFirst ? two : one);
                    }
                    else ring[i] = at + q * new Vector3(cx, y + wob, cz);
                }
                rings[r] = ring;
            }
            Stack(rings, true, true);
        }

        /// <summary>A round bar or pipe along the points.</summary>
        public void Tube(IList<Vector3> path, float radius, int sides, bool caps = true)
        {
            var rings = new Vector3[path.Count][];
            Vector3 u = Vector3.zero;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 axis = (path[Mathf.Min(path.Count - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
                if (i == 0) u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                u = Vector3.ProjectOnPlane(u, axis).normalized;
                Vector3 w = Vector3.Cross(u, axis);
                rings[i] = new Vector3[sides];
                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    rings[i][s] = path[i] + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * radius;
                }
            }
            for (int r = 0; r + 1 < rings.Length; r++)
                for (int i = 0; i < sides; i++) { int j = (i + 1) % sides; Quad(rings[r][i], rings[r + 1][i], rings[r + 1][j], rings[r][j]); }
            if (!caps) return;
            for (int e = 0; e < 2; e++)
            {
                var ring = rings[e == 0 ? 0 : rings.Length - 1];
                Vector3 m = path[e == 0 ? 0 : path.Count - 1];
                for (int i = 0; i < sides; i++)
                    if (e == 0) Tri(m, ring[i], ring[(i + 1) % sides]);
                    else Tri(m, ring[(i + 1) % sides], ring[i]);
            }
        }

        public void Bar(Vector3 a, Vector3 b, float radius, int sides = 3, bool caps = false) => Tube(new[] { a, b }, radius, sides, caps);

        /// <summary>A bedded sandstone block: layers with their own broken outline, ledges between them.</summary>
        public void Slab(Vector3 foot, Vector3 size, Quaternion q, int seed, int layers)
        {
            const int Sides = 11;
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var outline = new Vector2[Sides];
            for (int i = 0; i < Sides; i++)
            {
                float a = (i + (R() - 0.5f) * 0.6f) / Sides * Mathf.PI * 2f, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                float sq = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(cs), 4f) + Mathf.Pow(Mathf.Abs(sn), 4f), 0.25f);
                outline[i] = new Vector2(cs, sn) * sq * (0.82f + 0.24f * R());
            }
            float y = 0f;
            var shift = Vector2.zero;
            for (int l = 0; l < layers; l++)
            {
                float t = size.y / layers * (0.6f + 0.8f * R()), wide = (1f - 0.11f * l) * (0.86f + 0.2f * R());
                if (l == layers - 1) t = Mathf.Max(0.12f, size.y - y);
                shift += new Vector2((R() - 0.5f) * 0.16f, (R() - 0.5f) * 0.16f);
                var rings = new Vector3[4][];
                var jag = new float[Sides];
                for (int i = 0; i < Sides; i++) jag[i] = 0.92f + 0.16f * R();
                for (int r = 0; r < 4; r++)
                {
                    float h = r == 0 ? 0f : r == 1 ? t * 0.18f : r == 2 ? t * 0.82f : t;
                    float k = (r == 0 ? 0.9f : r == 1 ? 1.01f : r == 2 ? 0.98f : 0.9f) * wide;
                    rings[r] = new Vector3[Sides];
                    for (int i = 0; i < Sides; i++)
                        rings[r][i] = foot + q * new Vector3((outline[i].x * jag[i] * k + shift.x) * size.x * 0.5f, y + h + (r >= 2 ? (jag[(i + 3) % Sides] - 1f) * t * 0.4f : 0f),
                            (outline[i].y * jag[i] * k + shift.y) * size.z * 0.5f);
                }
                Stack(rings, l == 0, true);
                y += t * 0.96f;
            }
        }

        /// <summary>A broken boulder: a ball cut by random planes until it has faces and edges.</summary>
        public void Boulder(Vector3 at, Vector3 radius, Quaternion q, int seed, int fine = 2)
        {
            Ico(fine, out var v, out var t);
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var p = new Vector3[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 d = v[i];
                p[i] = d * (0.9f + 0.34f * (LandNoise.Value(d.x * 2.1f + seed, d.y * 2.1f + d.z * 1.3f, 134) - 0.3f));
            }
            int cuts = 7;
            for (int c = 0; c < cuts; c++)
            {
                var n = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f).normalized;
                if (c == 0) n = Vector3.up;
                float far = 0.56f + 0.3f * R();
                for (int i = 0; i < p.Length; i++) { float over = Vector3.Dot(p[i], n) - far; if (over > 0f) p[i] -= n * over; }
            }
            // weathering: pits and knobs over the broken faces too
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 d = v[i];
                float n = LandNoise.Value(d.x * 4.3f + seed, d.y * 4.3f - d.z * 3.1f, 135) + 0.5f * LandNoise.Value(d.z * 8.7f + seed, d.x * 8.1f + d.y * 6.3f, 136);
                p[i] *= 1f + (n - 0.75f) * 0.13f;
                // the finest stones are seen close: a second grain breaks up the flat cut faces
                if (fine >= 4) p[i] *= 1f + (LandNoise.Value(d.x * 13f + seed, d.y * 13f + d.z * 11f, 137) - 0.5f) * 0.075f + (LandNoise.Value(d.z * 27f + seed, d.x * 23f - d.y * 19f, 138) - 0.5f) * 0.035f;
            }
            for (int i = 0; i < p.Length; i++) p[i] = at + q * Vector3.Scale(p[i], radius);
            Creased(p, t);
        }

        /// <summary>Faces that meet at a small angle share their light, so a stone does not look cut from card; sharp breaks stay sharp.</summary>
        private void Creased(Vector3[] p, List<int> t)
        {
            int faces = t.Count / 3;
            var n = new Vector3[faces];
            var at = new List<int>[p.Length];
            for (int f = 0; f < faces; f++)
            {
                int a = t[f * 3], b = t[f * 3 + 1], c = t[f * 3 + 2];
                n[f] = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
                (at[a] ??= new List<int>(6)).Add(f); (at[b] ??= new List<int>(6)).Add(f); (at[c] ??= new List<int>(6)).Add(f);
            }
            var u = new Vector3[faces];
            for (int f = 0; f < faces; f++) u[f] = n[f].normalized;
            for (int f = 0; f < faces; f++)
            {
                if (n[f].sqrMagnitude < 1e-10f) continue;
                Vector3 face = u[f];
                int first = V.Count;
                for (int e = 0; e < 3; e++)
                {
                    int k = t[f * 3 + e];
                    Vector3 sum = Vector3.zero;
                    foreach (int g in at[k]) if (Vector3.Dot(u[g], face) > 0.74f) sum += n[g];
                    V.Add(p[k]); N.Add(sum.normalized); Uv.Add(Flat(p[k], face));
                    T.Add(first + e);
                }
            }
        }

        private static readonly Dictionary<int, (List<Vector3>, List<int>)> s_ico = new Dictionary<int, (List<Vector3>, List<int>)>();

        private static void Ico(int depth, out List<Vector3> v, out List<int> t)
        {
            lock (s_ico) Shared(depth, out v, out t);
        }

        private static void Shared(int depth, out List<Vector3> v, out List<int> t)
        {
            if (s_ico.TryGetValue(depth, out var had)) { v = had.Item1; t = had.Item2; return; }
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var pts = new List<Vector3>
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            for (int i = 0; i < pts.Count; i++) pts[i] = pts[i].normalized;
            var tri = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            for (int d = 0; d < depth; d++)
            {
                var next = new List<int>();
                var mids = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mids.TryGetValue(key, out int m)) return m;
                    pts.Add((pts[a] + pts[b]).normalized);
                    return mids[key] = pts.Count - 1;
                }
                for (int i = 0; i < tri.Count; i += 3)
                {
                    int a = tri[i], b = tri[i + 1], c = tri[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tri = next;
            }
            // every face looks outwards
            for (int i = 0; i < tri.Count; i += 3)
            {
                Vector3 a = pts[tri[i]], b = pts[tri[i + 1]], c = pts[tri[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) { int s = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = s; }
            }
            s_ico[depth] = (pts, tri);
            v = pts; t = tri;
        }

        private Mesh ToMesh(string name, int from = 0, int tfrom = 0)
        {
            var mesh = new Mesh { name = name, indexFormat = V.Count - from > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            var tri = new int[T.Count - tfrom];
            for (int i = 0; i < tri.Length; i++) tri[i] = T[tfrom + i] - from;
            mesh.SetVertices(V.GetRange(from, V.Count - from));
            mesh.SetNormals(N.GetRange(from, N.Count - from));
            mesh.SetUVs(0, Uv.GetRange(from, Uv.Count - from));
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A collider over what was added since <see cref="Mark"/> was taken: it fits what is seen.</summary>
        public void Solid(DesertContext c, Transform home, (int v, int t) mark, SurfaceType s, bool convex = true)
        {
            var v = V.GetRange(mark.v, V.Count - mark.v);
            var t = new int[T.Count - mark.t];
            for (int i = 0; i < t.Length; i++) t[i] = T[mark.t + i] - mark.v;
            LR2Later.Do(() => Solid(c, home, v, t, s, convex));
        }

        private static void Solid(DesertContext c, Transform home, List<Vector3> v, int[] t, SurfaceType s, bool convex)
        {
            var mesh = new Mesh { name = "land collider", indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("LandSolid");
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Default;
            var col = go.AddComponent<MeshCollider>();
            c.Cook.Add(col, mesh, convex);
            go.AddComponent<SurfaceIdentifier>().surface = s;
            c.MergedMeshes.Add(mesh);
            DesertLand.Solids++;
        }

        public (int v, int t) Mark => (V.Count, T.Count);

        public void Make(DesertContext c, Transform home, string name, Material mat, bool shadows, bool traced = true)
        {
            if (T.Count == 0) return;
            DesertLand.Tris += Triangles;
            // what lies on the map goes in squares; the land outside is always equally far
            if (!name.StartsWith("Far_") && !name.StartsWith("Town_") && !name.StartsWith("Convoy_"))
            {
                c.Cells.Add(home, name, mat, () => new LR2MapCells.Shape { v = V.ToArray(), n = N.ToArray(), uv = Uv.ToArray(), t = T.ToArray() }, LR2MapCells.Kind.Solid, shadows, traced);
                return;
            }
            var mesh = ToMesh(name);
            mesh.RecalculateTangents();
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (!traced) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            if (!c.Editor) mesh.UploadMeshData(false);
            c.MergedMeshes.Add(mesh);
            DesertLand.Renderers++;
        }
    }
}
