using System.Collections.Generic;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B216 / B269: the held gun as triangles, so that a drop can be laid on the metal that is really there and can run over it.
    /// <para>One entry per visible part (rigid part or the skinned main mesh, baked in the pose of the moment). Vertices stay in
    /// the part's own space, so a hit can be kept on the part (or, on the skinned mesh, on the bone that moves that triangle) and
    /// follows it when it moves. A coarse grid of 1 cm cells per part makes the short rays of a running drop cheap; long rays
    /// test every triangle of the parts whose box they cross.</para>
    /// Built once per gun (and again when its parts change); no random numbers, no physics colliders.
    /// </summary>
    public sealed class GunSurface
    {
        public sealed class Part
        {
            public Renderer renderer;
            public Transform t;                  // the space the vertices are in
            public Vector3[] v;
            public Vector3[] triNormal;          // per triangle, part space, not normalised for scale
            public int[] tri;
            public Bounds bounds;                // part space
            public Transform[] bones;            // skinned only
            public BoneWeight[] weights;         // skinned only
            public float cell;                   // grid cell, part units
            public Dictionary<long, List<int>> grid;
        }

        public struct Hit
        {
            public Part part;
            public int tri;
            public Vector3 point;                // world
            public Vector3 normal;               // world, facing the ray
            public float distance;
            public Transform anchor;             // the transform a drop should hang on
        }

        public readonly List<Part> parts = new List<Part>(40);
        public Transform Root { get; private set; }
        public int Triangles { get; private set; }
        public float BuildMs { get; private set; }
        private int _renderers;

        private static GunSurface s_last;
        private static readonly List<Renderer> s_rs = new List<Renderer>(48);
        private static readonly List<Vector3> s_v = new List<Vector3>();
        private static readonly List<int> s_t = new List<int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_last = null; }

        public static bool Skip(Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return true;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) return true;
            string n = r.gameObject.name;
            return n.Contains("[LR2_") || n.Contains("Laser") || n.Contains("Muzzle") || n.Contains("Crosshair") || n.Contains("Reticle")
                || n.Contains("Lens") || n.Contains("Glass") || n.Contains("Particle") || n.Contains("Flame") || n.Contains("Smoke")
                || n.Contains("Mirror") || n.Contains("Flash") || n.Contains("Tracer");
        }

        /// <summary>The surface of a gun; the last one is kept and built again only when the gun or the number of its parts changes.</summary>
        public static GunSurface For(Transform root, bool rebakeSkinned = false)
        {
            if (root == null) return null;
            root.GetComponentsInChildren(false, s_rs);
            int usable = 0;
            foreach (var r in s_rs) if (!Skip(r)) usable++;
            if (s_last != null && s_last.Root == root && s_last._renderers == usable)
            {
                if (rebakeSkinned) s_last.RebakeSkinned();
                return s_last;
            }
            var s = new GunSurface();
            s.Build(root, usable);
            s_last = s;
            return s;
        }

        public static void Forget() { s_last = null; }

        private void Build(Transform root, int usable)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Root = root;
            _renderers = usable;
            parts.Clear();
            Triangles = 0;
            foreach (var r in s_rs)
            {
                if (Skip(r)) continue;
                Part p = null;
                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null || !smr.sharedMesh.isReadable) continue;
                    p = new Part { renderer = r, t = r.transform, bones = smr.bones, weights = smr.sharedMesh.boneWeights };
                    if (!Bake(p, smr)) continue;
                }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null && mf.sharedMesh.isReadable)
                {
                    p = new Part { renderer = r, t = r.transform };
                    Read(p, mf.sharedMesh);
                }
                if (p == null || p.tri == null || p.tri.Length < 3) continue;
                Triangles += p.tri.Length / 3;
                parts.Add(p);
            }
            s_v.Clear(); s_t.Clear();
            BuildMs = (float)sw.Elapsed.TotalMilliseconds;
        }

        private static Mesh s_bake;

        private static bool Bake(Part p, SkinnedMeshRenderer smr)
        {
            if (s_bake == null) s_bake = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            // Without the renderer's scale: the vertices are then in the renderer's own space, as its localToWorldMatrix expects.
            smr.BakeMesh(s_bake, false);
            Read(p, s_bake);
            return true;
        }

        private void RebakeSkinned()
        {
            foreach (var p in parts)
                if (p.renderer is SkinnedMeshRenderer smr && smr != null) Bake(p, smr);
        }

        private static void Read(Part p, Mesh mesh)
        {
            mesh.GetVertices(s_v);
            p.v = s_v.ToArray();
            s_t.Clear();
            var all = new List<int>(mesh.triangles.Length);
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(s_t, sub);
                all.AddRange(s_t);
            }
            p.tri = all.ToArray();
            int nt = p.tri.Length / 3;
            p.triNormal = new Vector3[nt];
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (var x in p.v) { min = Vector3.Min(min, x); max = Vector3.Max(max, x); }
            p.bounds = new Bounds((min + max) * 0.5f, max - min);
            for (int i = 0; i < nt; i++)
            {
                Vector3 a = p.v[p.tri[i * 3]], b = p.v[p.tri[i * 3 + 1]], c = p.v[p.tri[i * 3 + 2]];
                p.triNormal[i] = Vector3.Cross(b - a, c - a);
            }
            // a 1 cm grid in the part's units (an FBX part can be scaled by 100)
            Vector3 ls = p.t.lossyScale;
            float scale = Mathf.Max(1e-5f, (Mathf.Abs(ls.x) + Mathf.Abs(ls.y) + Mathf.Abs(ls.z)) / 3f);
            p.cell = 0.01f / scale;
            p.grid = new Dictionary<long, List<int>>(nt);
            for (int i = 0; i < nt; i++)
            {
                Vector3 a = p.v[p.tri[i * 3]], b = p.v[p.tri[i * 3 + 1]], c = p.v[p.tri[i * 3 + 2]];
                Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                int x0 = Mathf.FloorToInt(lo.x / p.cell), x1 = Mathf.FloorToInt(hi.x / p.cell);
                int y0 = Mathf.FloorToInt(lo.y / p.cell), y1 = Mathf.FloorToInt(hi.y / p.cell);
                int z0 = Mathf.FloorToInt(lo.z / p.cell), z1 = Mathf.FloorToInt(hi.z / p.cell);
                if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) > 512) continue;   // a huge triangle: only long rays see it
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                        {
                            long k = Key(x, y, z);
                            if (!p.grid.TryGetValue(k, out var list)) p.grid[k] = list = new List<int>(4);
                            list.Add(i);
                        }
            }
        }

        private static long Key(int x, int y, int z) => ((long)(x & 0xFFFFF) << 40) | ((long)(y & 0xFFFFF) << 20) | (long)(z & 0xFFFFF);

        /// <summary>The nearest part of the gun along a ray (world space). Both faces count; the normal faces back along the ray.</summary>
        public bool Raycast(Vector3 origin, Vector3 dir, float maxDistance, out Hit hit, Part only = null)
        {
            hit = default;
            float best = maxDistance;
            bool any = false;
            bool shortRay = maxDistance <= 0.03f;
            foreach (var p in parts)
            {
                if (only != null && p != only) continue;
                if (p.t == null || p.renderer == null || !p.renderer.enabled || !p.renderer.gameObject.activeInHierarchy) continue;
                Matrix4x4 toPart = p.t.worldToLocalMatrix;
                Vector3 o = toPart.MultiplyPoint3x4(origin);
                Vector3 end = toPart.MultiplyPoint3x4(origin + dir * best);
                Vector3 d = end - o;
                float len = d.magnitude;
                if (len < 1e-9f) continue;
                Vector3 dn = d / len;
                Bounds b = p.bounds;
                b.Expand(p.cell * 0.1f);
                if (!b.IntersectRay(new Ray(o, dn), out float enter) || enter > len) continue;

                int bestTri = -1;
                float bestT = len;
                if (shortRay && p.grid != null)
                {
                    Vector3 lo = Vector3.Min(o, end), hi = Vector3.Max(o, end);
                    int x0 = Mathf.FloorToInt(lo.x / p.cell), x1 = Mathf.FloorToInt(hi.x / p.cell);
                    int y0 = Mathf.FloorToInt(lo.y / p.cell), y1 = Mathf.FloorToInt(hi.y / p.cell);
                    int z0 = Mathf.FloorToInt(lo.z / p.cell), z1 = Mathf.FloorToInt(hi.z / p.cell);
                    if ((x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) <= 64)
                    {
                        for (int x = x0; x <= x1; x++)
                            for (int y = y0; y <= y1; y++)
                                for (int z = z0; z <= z1; z++)
                                    if (p.grid.TryGetValue(Key(x, y, z), out var list))
                                        foreach (int i in list) TestTri(p, i, o, dn, ref bestT, ref bestTri);
                        goto Done;
                    }
                }
                {
                    int nt = p.tri.Length / 3;
                    for (int i = 0; i < nt; i++) TestTri(p, i, o, dn, ref bestT, ref bestTri);
                }
            Done:
                if (bestTri < 0) continue;
                Vector3 local = o + dn * bestT;
                Vector3 world = p.t.localToWorldMatrix.MultiplyPoint3x4(local);
                float dist = Vector3.Distance(origin, world);
                if (dist >= best) continue;
                best = dist;
                any = true;
                Vector3 n = p.t.localToWorldMatrix.inverse.transpose.MultiplyVector(p.triNormal[bestTri]).normalized;
                if (Vector3.Dot(n, dir) > 0f) n = -n;
                hit = new Hit { part = p, tri = bestTri, point = world, normal = n, distance = dist, anchor = AnchorFor(p, bestTri) };
            }
            return any;
        }

        private static void TestTri(Part p, int i, Vector3 o, Vector3 d, ref float bestT, ref int bestTri)
        {
            // Moller-Trumbore, both faces
            Vector3 a = p.v[p.tri[i * 3]], b = p.v[p.tri[i * 3 + 1]], c = p.v[p.tri[i * 3 + 2]];
            Vector3 e1 = b - a, e2 = c - a;
            Vector3 q = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, q);
            if (det > -1e-12f && det < 1e-12f) return;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, q) * inv;
            if (u < 0f || u > 1f) return;
            Vector3 r = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, r) * inv;
            if (v < 0f || u + v > 1f) return;
            float t = Vector3.Dot(e2, r) * inv;
            if (t <= 0f || t >= bestT) return;
            bestT = t;
            bestTri = i;
        }

        /// <summary>The transform that moves a triangle: the part itself, or on the skinned mesh the bone with the most weight.</summary>
        private static Transform AnchorFor(Part p, int tri)
        {
            if (p.bones == null || p.weights == null || p.weights.Length == 0) return p.t;
            int vi = p.tri[tri * 3];
            if (vi >= p.weights.Length) return p.t;
            var w = p.weights[vi];
            int bi = w.boneIndex0;
            float bw = w.weight0;
            if (w.weight1 > bw) { bi = w.boneIndex1; bw = w.weight1; }
            if (w.weight2 > bw) { bi = w.boneIndex2; bw = w.weight2; }
            if (w.weight3 > bw) { bi = w.boneIndex3; }
            return bi >= 0 && bi < p.bones.Length && p.bones[bi] != null ? p.bones[bi] : p.t;
        }
    }
}
