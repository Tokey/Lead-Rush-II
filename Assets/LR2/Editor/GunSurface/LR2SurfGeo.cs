#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: the geometry side of the gun surfaces. Reads the meshes of a gun in gun space (metres, rest pose), joins the
    /// variants of a body (with and without iron sights) into one surface, lays that surface out in the texture without
    /// overlap, and writes copies of the meshes that carry the new texture coordinates.
    /// </summary>
    internal static class LR2SurfGeo
    {
        internal sealed class Variant
        {
            public string name;
            public Mesh mesh;
            public Vector3[] meshPos, meshNrm;   // as stored
            public Vector2[] meshUv;             // as stored: parts that keep their own material keep these
            public Vector3[] pos, nrm;           // gun space
            public Matrix4x4[] toGun;            // per vertex
            public int[] tri;                    // all submeshes, one after the other
            public int[] subStart;               // first index of each submesh in tri, plus the end
            public byte[] subFinish;
            public byte[] vertTag;               // per vertex: which moving part it belongs to (TagSafety ...), 0 = none
            public int[] unionTri;               // per triangle: the triangle of the joined surface it lies on
            public Vector2[] uv;                 // per corner
            public Mesh result;
        }

        internal sealed class Group
        {
            public string name;
            public readonly List<Variant> variants = new List<Variant>();
        }

        /// <summary>The joined surface: three corners per triangle.</summary>
        internal sealed class Soup
        {
            public readonly List<Vector3> p = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<byte> finish = new List<byte>();
            public readonly List<int> group = new List<int>();
            public readonly List<byte> tag = new List<byte>();
            public Vector2[] uv;
            public Vector4[] tan;
            public int[] chart;
            public int charts;
            public double area;
            public int Tris => finish.Count;
        }

        // ------------------------------------------------------------------ reading

        public const byte TagSafety = 1, TagMag = 2, TagMover = 3;

        /// <summary>Which moving part each vertex belongs to, from the name of its strongest bone.</summary>
        public static byte[] Tags(SkinnedMeshRenderer smr, Mesh mesh)
        {
            var weights = mesh.boneWeights; var bones = smr.bones;
            var tags = new byte[mesh.vertexCount];
            if (weights == null || weights.Length != tags.Length) return tags;
            var ofBone = new byte[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                string n = bones[b] != null ? bones[b].name.ToLowerInvariant() : "";
                ofBone[b] = n.Contains("safety") ? TagSafety : n.Contains("mag") ? TagMag : n.Contains("charge") || n.Contains("bolt") || n.Contains("slider") ? TagMover : (byte)0;
            }
            for (int i = 0; i < tags.Length; i++)
            {
                var w = weights[i];
                int b = w.boneIndex0; float best = w.weight0;
                if (w.weight1 > best) { b = w.boneIndex1; best = w.weight1; }
                if (w.weight2 > best) { b = w.boneIndex2; best = w.weight2; }
                if (w.weight3 > best) b = w.boneIndex3;
                if (b >= 0 && b < ofBone.Length) tags[i] = ofBone[b];
            }
            return tags;
        }

        public static Variant Read(Mesh mesh, Func<int, Matrix4x4> toGun, byte[] subFinish)
        {
            var v = new Variant { name = mesh.name, mesh = mesh, meshPos = mesh.vertices, meshNrm = mesh.normals, meshUv = mesh.uv, subFinish = subFinish };
            int n = v.meshPos.Length;
            if (v.meshNrm == null || v.meshNrm.Length != n)
            {
                var copy = UnityEngine.Object.Instantiate(mesh);
                copy.RecalculateNormals();
                v.meshNrm = copy.normals;
                UnityEngine.Object.DestroyImmediate(copy);
            }
            v.pos = new Vector3[n]; v.nrm = new Vector3[n]; v.toGun = new Matrix4x4[n];
            for (int i = 0; i < n; i++)
            {
                var m = toGun(i);
                v.toGun[i] = m;
                v.pos[i] = m.MultiplyPoint3x4(v.meshPos[i]);
                v.nrm[i] = LR2SurfNoise.Unit(m.MultiplyVector(v.meshNrm[i]));
            }
            var all = new List<int>();
            v.subStart = new int[mesh.subMeshCount + 1];
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                v.subStart[s] = all.Count;
                if (mesh.GetTopology(s) == MeshTopology.Triangles) all.AddRange(mesh.GetTriangles(s));
            }
            v.subStart[mesh.subMeshCount] = all.Count;
            v.tri = all.ToArray();
            return v;
        }

        /// <summary>For each vertex the matrix from mesh space to the gun's root, in the pose the bones have now.</summary>
        public static Func<int, Matrix4x4> SkinToGun(Transform gun, SkinnedMeshRenderer smr, Mesh mesh)
        {
            var bones = smr.bones;
            var binds = mesh.bindposes;
            var weights = mesh.boneWeights;
            var mats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                Transform bt = bones[b] != null ? bones[b] : smr.transform;
                mats[b] = gun.worldToLocalMatrix * bt.localToWorldMatrix * (b < binds.Length ? binds[b] : Matrix4x4.identity);
            }
            var whole = gun.worldToLocalMatrix * smr.transform.localToWorldMatrix;
            return i =>
            {
                if (weights == null || i >= weights.Length || mats.Length == 0) return whole;
                var w = weights[i];
                // the parts of a gun are rigid: the strongest bone carries the vertex
                int b = w.boneIndex0; float best = w.weight0;
                if (w.weight1 > best) { b = w.boneIndex1; best = w.weight1; }
                if (w.weight2 > best) { b = w.boneIndex2; best = w.weight2; }
                if (w.weight3 > best) { b = w.boneIndex3; }
                return b >= 0 && b < mats.Length ? mats[b] : whole;
            };
        }

        // ------------------------------------------------------------------ joining the variants

        private const float CellSize = 0.004f;
        /// <summary>Finish of a part that keeps the material it has (glass, marks that glow, labels).</summary>
        public const byte Keep = 255;

        private static long CellKey(int x, int y, int z) => ((long)(x + 100000) << 42) | ((long)(y + 100000) << 21) | (long)(z + 100000);

        private static int Cell(float v) => Mathf.FloorToInt(v / CellSize);

        private static void Insert(Dictionary<long, List<int>> grid, int tri, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
            for (int z = Cell(lo.z); z <= Cell(hi.z); z++)
                for (int y = Cell(lo.y); y <= Cell(hi.y); y++)
                    for (int x = Cell(lo.x); x <= Cell(hi.x); x++)
                    {
                        long k = CellKey(x, y, z);
                        if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>(4);
                        list.Add(tri);
                    }
        }

        /// <summary>The share of each corner of ABC at point q, q taken on the plane of the triangle.</summary>
        public static Vector3 Bary(Vector3 a, Vector3 b, Vector3 c, Vector3 q)
        {
            Vector3 e1 = b - a, e2 = c - a, d = q - a;
            float d11 = Vector3.Dot(e1, e1), d12 = Vector3.Dot(e1, e2), d22 = Vector3.Dot(e2, e2);
            float p1 = Vector3.Dot(d, e1), p2 = Vector3.Dot(d, e2);
            float det = d11 * d22 - d12 * d12;
            if (Mathf.Abs(det) < 1e-24f) return new Vector3(1f, 0f, 0f);
            float v = (d22 * p1 - d12 * p2) / det, w = (d11 * p2 - d12 * p1) / det;
            return new Vector3(1f - v - w, v, w);
        }

        private static int Find(Dictionary<long, List<int>> grid, Soup soup, Vector3 a, Vector3 b, Vector3 c, Vector3 unit)
        {
            Vector3 g = (a + b + c) / 3f;
            if (!grid.TryGetValue(CellKey(Cell(g.x), Cell(g.y), Cell(g.z)), out var list)) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                int t = list[i];
                Vector3 A = soup.p[3 * t], B = soup.p[3 * t + 1], C = soup.p[3 * t + 2];
                Vector3 N = Vector3.Cross(B - A, C - A);
                float len = N.magnitude;
                if (len < 1e-13f) continue;
                N /= len;
                if (Vector3.Dot(N, unit) < 0.999f || Mathf.Abs(Vector3.Dot(g - A, N)) > 2e-5f) continue;
                Vector3 w = Bary(A, B, C, g);
                if (w.x < -1e-3f || w.y < -1e-3f || w.z < -1e-3f) continue;
                Vector3 wa = Bary(A, B, C, a), wb = Bary(A, B, C, b), wc = Bary(A, B, C, c);
                const float lim = -0.02f;
                if (wa.x < lim || wa.y < lim || wa.z < lim || wb.x < lim || wb.y < lim || wb.z < lim || wc.x < lim || wc.y < lim || wc.z < lim) continue;
                return t;
            }
            return -1;
        }

        /// <summary>Joins all variants of all groups into one surface. A triangle of a later variant that lies on a triangle already there shares it.</summary>
        public static Soup Join(List<Group> groups, out string report)
        {
            var soup = new Soup();
            var log = new System.Text.StringBuilder();
            for (int gi = 0; gi < groups.Count; gi++)
            {
                var grid = new Dictionary<long, List<int>>();
                var g = groups[gi];
                for (int k = 0; k < g.variants.Count; k++)
                {
                    var v = g.variants[k];
                    int nTri = v.tri.Length / 3, shared = 0;
                    v.unionTri = new int[nTri];
                    int sub = 0;
                    for (int t = 0; t < nTri; t++)
                    {
                        while (sub + 1 < v.subStart.Length - 1 && 3 * t >= v.subStart[sub + 1]) sub++;
                        int ia = v.tri[3 * t], ib = v.tri[3 * t + 1], ic = v.tri[3 * t + 2];
                        Vector3 a = v.pos[ia], b = v.pos[ib], c = v.pos[ic];
                        Vector3 N = Vector3.Cross(b - a, c - a);
                        float len = N.magnitude;
                        int found = -1;
                        if (sub < v.subFinish.Length && v.subFinish[sub] == Keep) { v.unionTri[t] = -1; continue; }
                        if (k > 0 && len > 1e-13f) found = Find(grid, soup, a, b, c, N / len);
                        if (found < 0)
                        {
                            found = soup.Tris;
                            soup.p.Add(a); soup.p.Add(b); soup.p.Add(c);
                            soup.n.Add(v.nrm[ia]); soup.n.Add(v.nrm[ib]); soup.n.Add(v.nrm[ic]);
                            soup.finish.Add(sub < v.subFinish.Length ? v.subFinish[sub] : (byte)0);
                            soup.group.Add(gi);
                            soup.tag.Add(v.vertTag != null ? v.vertTag[ia] : (byte)0);
                            if (len > 1e-13f) Insert(grid, found, a, b, c);
                            soup.area += len * 0.5;
                        }
                        else shared++;
                        v.unionTri[t] = found;
                    }
                    log.Append($" {g.name}/{v.name}: {nTri} triangles, {shared} shared;");
                }
            }
            report = log.ToString();
            return soup;
        }

        // ------------------------------------------------------------------ layout in the texture

        private static long PosKey(Vector3 p, float step)
        {
            long x = Mathf.RoundToInt(p.x / step) + 1000000, y = Mathf.RoundToInt(p.y / step) + 1000000, z = Mathf.RoundToInt(p.z / step) + 1000000;
            return (x << 42) | (y << 21) | z;
        }

        /// <summary>Gives every triangle of the joined surface its own place in the texture. Returns a line for the log.</summary>
        public static string Unwrap(Soup soup, float hardAngle, float packMargin)
        {
            int n = soup.Tris;
            var weld = new Dictionary<long, int>();
            var verts = new List<Vector3>();
            var idx = new List<int>(n * 3);
            var valid = new List<int>(n);
            for (int t = 0; t < n; t++)
            {
                Vector3 a = soup.p[3 * t], b = soup.p[3 * t + 1], c = soup.p[3 * t + 2];
                if (Vector3.Cross(b - a, c - a).magnitude < 2e-12f) continue;
                int i0 = Weld(weld, verts, a), i1 = Weld(weld, verts, b), i2 = Weld(weld, verts, c);
                if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                idx.Add(i0); idx.Add(i1); idx.Add(i2);
                valid.Add(t);
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = "LR2SurfUnwrap" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(idx, 0, true);
            mesh.RecalculateNormals();
            UnwrapParam.SetDefaults(out UnwrapParam param);
            param.hardAngle = hardAngle;
            param.packMargin = packMargin;
            param.angleError = 0.08f;
            param.areaError = 0.15f;
            Vector2[] got = Unwrapping.GeneratePerTriangleUV(mesh, param);
            UnityEngine.Object.DestroyImmediate(mesh);
            if (got == null || got.Length != idx.Count)
                throw new InvalidOperationException($"The unwrap returned {(got == null ? 0 : got.Length)} coordinates for {idx.Count} corners.");

            Vector2 lo = new Vector2(1e9f, 1e9f), hi = new Vector2(-1e9f, -1e9f);
            foreach (var q in got) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            const float pad = 0.003f;
            Vector2 size = hi - lo;
            soup.uv = new Vector2[n * 3];
            var known = new Dictionary<long, Vector2>();
            double uvArea = 0, worst = 0, stretchSum = 0;
            for (int k = 0; k < valid.Count; k++)
            {
                int t = valid[k];
                for (int c = 0; c < 3; c++)
                {
                    Vector2 q = got[3 * k + c];
                    // one scale for both axes: the pieces keep their shape whatever the shape of the unwrap's box is
                    float span = Mathf.Max(size.x, size.y, 1e-6f);
                    q = new Vector2(pad + (q.x - lo.x) / span * (1f - 2f * pad), pad + (q.y - lo.y) / span * (1f - 2f * pad));
                    soup.uv[3 * t + c] = q;
                    known[PosKey(soup.p[3 * t + c], 2e-6f)] = q;
                }
                Vector2 e1 = soup.uv[3 * t + 1] - soup.uv[3 * t], e2 = soup.uv[3 * t + 2] - soup.uv[3 * t];
                uvArea += Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5;
                // how far from a plain scaled copy the triangle is: longest against shortest edge ratio, texture to gun
                float r0 = (soup.uv[3 * t + 1] - soup.uv[3 * t]).magnitude / Mathf.Max(1e-9f, (soup.p[3 * t + 1] - soup.p[3 * t]).magnitude);
                float r1 = (soup.uv[3 * t + 2] - soup.uv[3 * t + 1]).magnitude / Mathf.Max(1e-9f, (soup.p[3 * t + 2] - soup.p[3 * t + 1]).magnitude);
                float r2 = (soup.uv[3 * t] - soup.uv[3 * t + 2]).magnitude / Mathf.Max(1e-9f, (soup.p[3 * t] - soup.p[3 * t + 2]).magnitude);
                double st = Mathf.Max(r0, Mathf.Max(r1, r2)) / Mathf.Max(1e-9f, Mathf.Min(r0, Mathf.Min(r1, r2)));
                stretchSum += st; if (st > worst) worst = st;
            }
            var isValid = new bool[n];
            foreach (int t in valid) isValid[t] = true;
            int lost = 0;
            for (int t = 0; t < n; t++)
            {
                if (isValid[t]) continue;
                lost++;
                for (int c = 0; c < 3; c++)
                    soup.uv[3 * t + c] = known.TryGetValue(PosKey(soup.p[3 * t + c], 2e-6f), out var q) ? q : new Vector2(0.5f, 0.5f);
            }
            Charts(soup);
            return $"{valid.Count} triangles laid out in {soup.charts} pieces, {lost} without area, {uvArea * 100:0.0} % of the texture used, " +
                   $"edge stretch mean {stretchSum / Math.Max(1, valid.Count):0.00} worst {worst:0.0}, surface {soup.area * 1e4:0} cm2";
        }

        private static int Weld(Dictionary<long, int> weld, List<Vector3> verts, Vector3 p)
        {
            long k = PosKey(p, 2e-6f);
            if (weld.TryGetValue(k, out int i)) return i;
            i = verts.Count;
            verts.Add(p * 100f);   // the unwrap works in centimetres: metres are too small for its tolerances
            weld[k] = i;
            return i;
        }

        private struct CornerKey : IEquatable<CornerKey>
        {
            public long a, b;
            public bool Equals(CornerKey o) => a == o.a && b == o.b;
            public override bool Equals(object o) => o is CornerKey k && Equals(k);
            public override int GetHashCode() => (a * 486187739L + b).GetHashCode();
        }

        private static CornerKey Key(Vector3 p, Vector2 uv, Vector3 n, bool withNormal)
        {
            long u = Mathf.RoundToInt(uv.x * 131071f), v = Mathf.RoundToInt(uv.y * 131071f);
            long b = ((u & 0x1ffffL) << 17) | (v & 0x1ffffL);   // parts that keep their material may have coordinates outside 0..1
            if (withNormal)
            {
                long nx = Mathf.RoundToInt(n.x * 255f) + 256, ny = Mathf.RoundToInt(n.y * 255f) + 256, nz = Mathf.RoundToInt(n.z * 255f) + 256;
                b |= ((nx << 20) | (ny << 10) | nz) << 34;
            }
            return new CornerKey { a = PosKey(p, 1e-5f), b = b };
        }

        /// <summary>Pieces of the layout: triangles that meet in a corner with the same place in the texture belong together.</summary>
        private static void Charts(Soup soup)
        {
            int n = soup.Tris;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            var first = new Dictionary<CornerKey, int>();
            for (int t = 0; t < n; t++)
                for (int c = 0; c < 3 && Vector3.Cross(soup.p[3 * t + 1] - soup.p[3 * t], soup.p[3 * t + 2] - soup.p[3 * t]).magnitude >= 2e-12f; c++)
                {
                    var k = Key(soup.p[3 * t + c], soup.uv[3 * t + c], Vector3.zero, false);
                    if (first.TryGetValue(k, out int o)) { int ra = Root(t), rb = Root(o); if (ra != rb) parent[ra] = rb; }
                    else first[k] = t;
                }
            soup.chart = new int[n];
            var ids = new Dictionary<int, int>();
            for (int t = 0; t < n; t++)
            {
                int r = Root(t);
                if (!ids.TryGetValue(r, out int id)) ids[r] = id = ids.Count;
                soup.chart[t] = id;
            }
            soup.charts = ids.Count;
        }

        // ------------------------------------------------------------------ tangents

        /// <summary>
        /// Tangents per corner from positions, normals and texture coordinates. Corners at the same place with the same
        /// normal and the same texture coordinate share one tangent, whatever the vertex numbering is: the joined surface
        /// and each variant get the same frame at the same place, which the baked normals rely on.
        /// </summary>
        public static Vector4[] Tangents(IList<Vector3> p, IList<Vector3> nrm, IList<Vector2> uv)
        {
            int corners = p.Count;
            var slot = new Dictionary<CornerKey, int>(corners);
            var sumT = new List<Vector3>(); var sumB = new List<Vector3>();
            var of = new int[corners];
            for (int i = 0; i < corners; i++)
            {
                var k = Key(p[i], uv[i], nrm[i], true);
                if (!slot.TryGetValue(k, out int s)) { slot[k] = s = sumT.Count; sumT.Add(Vector3.zero); sumB.Add(Vector3.zero); }
                of[i] = s;
            }
            for (int t = 0; t + 2 < corners; t += 3)
            {
                Vector3 e1 = p[t + 1] - p[t], e2 = p[t + 2] - p[t];
                Vector2 d1 = uv[t + 1] - uv[t], d2 = uv[t + 2] - uv[t];
                float det = d1.x * d2.y - d1.y * d2.x;
                if (Mathf.Abs(det) < 1e-14f) continue;
                Vector3 T = (e1 * d2.y - e2 * d1.y) / det, B = (e2 * d1.x - e1 * d2.x) / det;
                float area = Vector3.Cross(e1, e2).magnitude;
                T = LR2SurfNoise.Unit(T) * area; B = LR2SurfNoise.Unit(B) * area;
                for (int c = 0; c < 3; c++) { sumT[of[t + c]] += T; sumB[of[t + c]] += B; }
            }
            var result = new Vector4[corners];
            for (int i = 0; i < corners; i++)
            {
                Vector3 n = nrm[i], T = sumT[of[i]], B = sumB[of[i]];
                T -= n * Vector3.Dot(n, T);
                // the sums are in square metres: a corner between small triangles has a very short one, and it still counts
                if (T.sqrMagnitude < 1e-26f)
                {
                    T = Vector3.Cross(n, Mathf.Abs(n.z) < 0.9f ? Vector3.forward : Vector3.right);
                    B = Vector3.Cross(n, T);
                }
                T = LR2SurfNoise.Unit(T);
                float w = Vector3.Dot(Vector3.Cross(n, T), B) < 0f ? -1f : 1f;
                result[i] = new Vector4(T.x, T.y, T.z, w);
            }
            return result;
        }

        // ------------------------------------------------------------------ writing the meshes

        /// <summary>Texture coordinates for every corner of a variant, taken from the triangle of the joined surface it lies on.</summary>
        public static void Assign(Variant v, Soup soup)
        {
            int nTri = v.tri.Length / 3;
            v.uv = new Vector2[nTri * 3];
            for (int t = 0; t < nTri; t++)
            {
                int u = v.unionTri[t];
                if (u < 0)
                {
                    for (int c = 0; c < 3; c++) v.uv[3 * t + c] = v.meshUv != null && v.meshUv.Length == v.meshPos.Length ? v.meshUv[v.tri[3 * t + c]] : Vector2.zero;
                    continue;
                }
                Vector3 A = soup.p[3 * u], B = soup.p[3 * u + 1], C = soup.p[3 * u + 2];
                bool flat = Vector3.Cross(B - A, C - A).magnitude < 2e-12f;
                for (int c = 0; c < 3; c++)
                {
                    if (flat) { v.uv[3 * t + c] = soup.uv[3 * u + c]; continue; }
                    Vector3 w = Bary(A, B, C, v.pos[v.tri[3 * t + c]]);
                    v.uv[3 * t + c] = soup.uv[3 * u] * w.x + soup.uv[3 * u + 1] * w.y + soup.uv[3 * u + 2] * w.z;
                }
            }
        }

        /// <summary>A copy of the variant's mesh with the new texture coordinates. Vertices are split where one vertex needs two coordinates.</summary>
        public static Mesh Rebuild(Variant v)
        {
            Mesh src = v.mesh;
            int corners = v.tri.Length;
            var cp = new Vector3[corners]; var cn = new Vector3[corners];
            for (int i = 0; i < corners; i++) { cp[i] = v.pos[v.tri[i]]; cn[i] = v.nrm[v.tri[i]]; }
            Vector4[] tan = Tangents(cp, cn, v.uv);

            var map = new Dictionary<CornerKey, int>(corners);
            var from = new List<int>(); var uvs = new List<Vector2>(); var tans = new List<Vector4>();
            var tri = new int[corners];
            for (int i = 0; i < corners; i++)
            {
                int o = v.tri[i];
                long u = Mathf.RoundToInt(v.uv[i].x * 1048575f), w = Mathf.RoundToInt(v.uv[i].y * 1048575f);
                var k = new CornerKey { a = o, b = (u << 32) ^ (w & 0xffffffffL) };
                if (!map.TryGetValue(k, out int ni))
                {
                    map[k] = ni = from.Count;
                    from.Add(o); uvs.Add(v.uv[i]);
                    Vector3 tg = LR2SurfNoise.Unit(v.toGun[o].inverse.MultiplyVector(new Vector3(tan[i].x, tan[i].y, tan[i].z)));
                    if (tg.sqrMagnitude < 0.5f)
                    {
                        // never a zero tangent: ray tracing divides by its length
                        Vector3 mn = v.meshNrm[o];
                        tg = LR2SurfNoise.Unit(Vector3.Cross(mn, Mathf.Abs(mn.z) < 0.9f ? Vector3.forward : Vector3.right));
                        if (tg.sqrMagnitude < 0.5f) tg = Vector3.right;
                    }
                    tans.Add(new Vector4(tg.x, tg.y, tg.z, tan[i].w));
                }
                tri[i] = ni;
            }
            int n = from.Count;
            T[] Pick<T>(T[] a) { if (a == null || a.Length != v.meshPos.Length) return null; var r = new T[n]; for (int i = 0; i < n; i++) r[i] = a[from[i]]; return r; }

            var mesh = new Mesh { name = src.name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(Pick(v.meshPos));
            mesh.SetNormals(Pick(v.meshNrm));
            mesh.SetTangents(tans);
            mesh.SetUVs(0, uvs);
            var col = Pick(src.colors32); if (col != null) mesh.colors32 = col;
            var bw = Pick(src.boneWeights); if (bw != null) { mesh.boneWeights = bw; mesh.bindposes = src.bindposes; }
            mesh.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                int a = v.subStart[s], b = v.subStart[s + 1];
                var part = new int[b - a];
                Array.Copy(tri, a, part, 0, b - a);
                mesh.SetTriangles(part, s, true);   // with bounds: LR2Firearm reads the box of a submesh
            }
            mesh.bounds = src.bounds;
            mesh.RecalculateUVDistributionMetrics();
            v.result = mesh;
            return mesh;
        }
    }
}
#endif
