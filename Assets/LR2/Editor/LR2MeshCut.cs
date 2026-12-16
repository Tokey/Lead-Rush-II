using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// B246 (user 12-15: "visual glitch here. fix"): takes a gun's own old sights off its mesh. The first version pressed the
    /// vertices of the old sight down to the rail; the squashed sight stayed as a flat sheet on the receiver cover, stuck out
    /// past both sides and flickered against the cover. Now the mesh is split into its connected parts, and for each part
    /// that rises over the cut inside the sight's box:
    /// <list type="bullet">
    /// <item>it is deleted whole when it belongs to the sight only: it lies inside the box and starts at most 8 mm under the
    /// cut (the rail under such a part is complete on all four rifles);</item>
    /// <item>it is left alone when it stands no more than 1.6 mm over the cut, or no more than 5.3 mm while it reaches 20 mm
    /// under it (the rail, the gas tube and its clamp: not part of the sight);</item>
    /// <item>everything else (a sight tower in one piece with the gas block) is cut along the plane y = cut and the opening
    /// is closed with a flat cap.</item>
    /// </list>
    /// Unused vertices are dropped, so later measurements over the vertices do not see the old sight any more.
    /// </summary>
    internal static class LR2MeshCut
    {
        public struct Box
        {
            public string name;
            public float zMin, zMax, yCut, halfX;
        }

        private const float WeldSize = 2e-5f;       // 0.02 mm: the same point of the model
        private const float SightDepth = 0.008f;    // a sight-only part starts at most this far under the cut
        private const float LevelTolerance = 0.0016f;
        private const float BigPartTolerance = 0.0053f, BigPartDepth = 0.020f;
        private const float BoxMarginZ = 0.004f, BoxMarginX = 0.006f;

        private sealed class Work
        {
            public List<Vector3> pos, nrm, wp;
            public List<Vector4> tan;
            public List<Color32> col;
            public List<Vector2> uv;
            public List<BoneWeight> bw;
            public bool hasNrm, hasTan, hasCol, hasUv, hasBw;
        }

        /// <summary>
        /// Cuts the boxes out of a copy of <paramref name="mesh"/>. <paramref name="toWeapon"/> gives for a vertex the matrix
        /// from mesh space to the weapon-root frame in which the boxes are given. Returns a line for the log.
        /// </summary>
        public static string Cut(Mesh mesh, System.Func<int, Matrix4x4> toWeapon, IList<Box> boxes, out Mesh result)
        {
            int n = mesh.vertexCount;
            var w = new Work
            {
                pos = new List<Vector3>(mesh.vertices),
                nrm = new List<Vector3>(mesh.normals),
                tan = new List<Vector4>(mesh.tangents),
                col = new List<Color32>(mesh.colors32),
                uv = new List<Vector2>(mesh.uv),
                bw = new List<BoneWeight>(mesh.boneWeights),
                wp = new List<Vector3>(n)
            };
            w.hasNrm = w.nrm.Count == n;
            w.hasTan = w.tan.Count == n;
            w.hasCol = w.col.Count == n;
            w.hasUv = w.uv.Count == n;
            w.hasBw = w.bw.Count == n;
            var mats = new Matrix4x4[n];
            for (int i = 0; i < n; i++)
            {
                mats[i] = toWeapon(i);
                w.wp.Add(mats[i].MultiplyPoint3x4(w.pos[i]));
            }

            int subCount = mesh.subMeshCount;
            var tris = new List<int>[subCount];
            for (int s = 0; s < subCount; s++) tris[s] = new List<int>(mesh.GetTriangles(s));

            // connected parts: triangles that share a point of the model (the mesh repeats points along hard edges and UV seams)
            var weld = new Dictionary<Vector3Int, int>(n);
            var id = new int[n];
            for (int i = 0; i < n; i++)
            {
                var key = Key(w.wp[i], WeldSize);
                if (!weld.TryGetValue(key, out int k)) { k = weld.Count; weld.Add(key, k); }
                id[i] = k;
            }
            var parent = new int[weld.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            foreach (var t in tris)
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    Union(parent, id[t[i]], id[t[i + 1]]);
                    Union(parent, id[t[i]], id[t[i + 2]]);
                }
            var partOf = new int[n];
            var lo = new Dictionary<int, Vector3>();
            var hi = new Dictionary<int, Vector3>();
            var used = new bool[n];
            foreach (var t in tris) foreach (int v in t) used[v] = true;
            for (int i = 0; i < n; i++)
            {
                int p = Find(parent, id[i]);
                partOf[i] = p;
                if (!used[i]) continue;
                lo[p] = lo.TryGetValue(p, out var a) ? Vector3.Min(a, w.wp[i]) : w.wp[i];
                hi[p] = hi.TryGetValue(p, out var b) ? Vector3.Max(b, w.wp[i]) : w.wp[i];
            }

            var log = new StringBuilder();
            var deleted = new HashSet<int>();
            foreach (var box in boxes)
            {
                var top = new Dictionary<int, float>(); // part -> its highest point inside this box
                for (int i = 0; i < n; i++)
                {
                    if (!used[i] || deleted.Contains(partOf[i]) || !InBox(w.wp[i], box)) continue;
                    top[partOf[i]] = top.TryGetValue(partOf[i], out float y) ? Mathf.Max(y, w.wp[i].y) : w.wp[i].y;
                }
                int gone = 0, left = 0;
                var clip = new HashSet<int>();
                foreach (var kv in top)
                {
                    float over = kv.Value - box.yCut;
                    Vector3 a = lo[kv.Key], b = hi[kv.Key];
                    if (over <= LevelTolerance || (over <= BigPartTolerance && a.y < box.yCut - BigPartDepth)) { left++; continue; }
                    bool inside = a.z >= box.zMin - BoxMarginZ && b.z <= box.zMax + BoxMarginZ &&
                                  Mathf.Max(-a.x, b.x) <= box.halfX + BoxMarginX;
                    if (inside && a.y >= box.yCut - SightDepth) { deleted.Add(kv.Key); gone++; }
                    else clip.Add(kv.Key);
                }
                int cutTris = 0, caps = 0, open = 0;
                if (clip.Count > 0) ClipParts(w, mats, tris, partOf, clip, box, ref cutTris, ref caps, ref open);
                log.Append($" {box.name}: {gone} parts of the sight deleted, {clip.Count} cut at y {box.yCut:0.0000} ({cutTris} triangles, {caps} caps{(open > 0 ? $", {open} OPEN CUTS" : "")}), {left} left alone;");
            }

            // rebuild without the deleted parts and without unused vertices
            var remap = new int[w.pos.Count];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            var order = new List<int>(w.pos.Count);
            int removedTris = 0, keptTris = 0;
            for (int s = 0; s < subCount; s++)
            {
                var src = tris[s];
                var dst = new List<int>(src.Count);
                for (int i = 0; i + 2 < src.Count; i += 3)
                {
                    int p = src[i] < n ? partOf[src[i]] : src[i + 1] < n ? partOf[src[i + 1]] : src[i + 2] < n ? partOf[src[i + 2]] : -1;
                    if (p >= 0 && deleted.Contains(p)) { removedTris++; continue; }
                    for (int k = 0; k < 3; k++)
                    {
                        int v = src[i + k];
                        if (remap[v] < 0) { remap[v] = order.Count; order.Add(v); }
                        dst.Add(remap[v]);
                    }
                    keptTris++;
                }
                tris[s] = dst;
            }
            // A new mesh, not the old one cleared and filled again: a copy of an imported mesh is not readable, and Unity then
            // refuses the new vertices (run b248_handling1: empty guns, "Invalid AABB").
            result = new Mesh { name = mesh.name, indexFormat = order.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            result.SetVertices(Pick(w.pos, order));
            if (w.hasNrm) result.SetNormals(Pick(w.nrm, order));
            if (w.hasTan) result.SetTangents(RepairTangents(Pick(w.tan, order), result.normals));
            if (w.hasCol) result.SetColors(Pick(w.col, order));
            if (w.hasUv) result.SetUVs(0, Pick(w.uv, order));
            if (w.hasBw) result.boneWeights = Pick(w.bw, order).ToArray();
            result.bindposes = mesh.bindposes;
            result.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++) result.SetTriangles(tris[s], s, false);
            result.RecalculateBounds();
            return $"{removedTris} triangles of the old sights removed, {keptTris} kept, {n} -> {order.Count} vertices;{log}";
        }

        /// <summary>
        /// Where a model has no texture coordinates the importer writes the tangent (1, 0, 0) everywhere. On faces that look to
        /// the side the tangent is then parallel to the normal, the tangent frame has no second axis, and the shading of the
        /// face goes wrong (12-15: the flat right side of the SVD's wooden handguard was drawn black; 10 to 30 % of the
        /// surface of every gun had it). Such tangents are replaced by one along the gun.
        /// </summary>
        public static List<Vector4> RepairTangents(List<Vector4> tangents, Vector3[] normals)
        {
            if (normals == null || normals.Length != tangents.Count) return tangents;
            for (int i = 0; i < tangents.Count; i++)
            {
                Vector3 n = normals[i], t = tangents[i];
                float len = t.magnitude;
                if (len > 0.5f && Mathf.Abs(Vector3.Dot(t / len, n)) < 0.9f) continue;
                Vector3 axis = Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.forward;
                t = (axis - n * Vector3.Dot(axis, n)).normalized;
                tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w >= 0f ? 1f : -1f);
            }
            return tangents;
        }

        /// <summary>
        /// Height of the highest surface (not only vertices) under a small footprint: the largest of 9 x 9 samples. NaN when
        /// nothing lies there between yMin and yMax.
        /// </summary>
        public static float TopSurface(Mesh mesh, System.Func<int, Matrix4x4> toWeapon, float xMin, float xMax, float zMin, float zMax, float yMin, float yMax)
        {
            var v = mesh.vertices;
            var wp = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) wp[i] = toWeapon(i).MultiplyPoint3x4(v[i]);
            float best = float.NaN;
            const int grid = 9;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = wp[t[i]], b = wp[t[i + 1]], c = wp[t[i + 2]];
                    if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < xMin || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > xMax ||
                        Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < zMin || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > zMax) continue;
                    float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(den) < 1e-12f) continue;
                    for (int gx = 0; gx < grid; gx++)
                        for (int gz = 0; gz < grid; gz++)
                        {
                            float x = Mathf.Lerp(xMin, xMax, gx / (grid - 1f)), z = Mathf.Lerp(zMin, zMax, gz / (grid - 1f));
                            float w0 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
                            float w1 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
                            float w2 = 1f - w0 - w1;
                            if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                            float y = w0 * a.y + w1 * b.y + w2 * c.y;
                            if (y < yMin || y > yMax) continue;
                            if (float.IsNaN(best) || y > best) best = y;
                        }
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ cutting

        private struct Segment { public int a, b; } // two new vertices on the cut plane

        private static void ClipParts(Work w, Matrix4x4[] mats, List<int>[] tris, int[] partOf, HashSet<int> parts, Box box,
                                      ref int cutTris, ref int caps, ref int open)
        {
            for (int s = 0; s < tris.Length; s++)
            {
                var src = tris[s];
                var dst = new List<int>(src.Count);
                var segs = new Dictionary<int, List<Segment>>();
                var made = new Dictionary<long, int>(); // edge -> new vertex
                for (int i = 0; i + 2 < src.Count; i += 3)
                {
                    int ia = src[i], ib = src[i + 1], ic = src[i + 2];
                    bool candidate = ia < partOf.Length && parts.Contains(partOf[ia]) &&
                                     (InBox(w.wp[ia], box) || InBox(w.wp[ib], box) || InBox(w.wp[ic], box));
                    if (!candidate) { dst.Add(ia); dst.Add(ib); dst.Add(ic); continue; }
                    cutTris++;
                    var poly = new int[3] { ia, ib, ic };
                    var keep = new List<int>(4);
                    int cutOut = -1, cutIn = -1;
                    for (int k = 0; k < 3; k++)
                    {
                        int p = poly[k], q = poly[(k + 1) % 3];
                        float dp = w.wp[p].y - box.yCut, dq = w.wp[q].y - box.yCut;
                        if (dp <= 0f) keep.Add(p);
                        if ((dp <= 0f) == (dq <= 0f)) continue;
                        int x = OnEdge(w, made, p, q, dp / (dp - dq));
                        keep.Add(x);
                        if (dp <= 0f) cutOut = x; else cutIn = x;
                    }
                    for (int k = 1; k + 1 < keep.Count; k++) { dst.Add(keep[0]); dst.Add(keep[k]); dst.Add(keep[k + 1]); }
                    if (cutOut < 0 || cutIn < 0) continue;
                    if (!segs.TryGetValue(partOf[ia], out var list)) segs.Add(partOf[ia], list = new List<Segment>());
                    list.Add(new Segment { a = cutOut, b = cutIn });
                }
                tris[s] = dst;
                foreach (var kv in segs) Cap(w, mats, dst, kv.Value, ref caps, ref open);
            }
        }

        /// <summary>The vertex where the edge p-q meets the plane; the two triangles of an edge share it.</summary>
        private static int OnEdge(Work w, Dictionary<long, int> made, int p, int q, float t)
        {
            int lo = Mathf.Min(p, q), hi = Mathf.Max(p, q);
            long key = ((long)lo << 32) | (uint)hi;
            if (made.TryGetValue(key, out int v)) return v;
            v = w.pos.Count;
            w.pos.Add(Vector3.Lerp(w.pos[p], w.pos[q], t));
            w.wp.Add(Vector3.Lerp(w.wp[p], w.wp[q], t));
            if (w.hasNrm) w.nrm.Add(Vector3.Lerp(w.nrm[p], w.nrm[q], t).normalized);
            if (w.hasTan)
            {
                Vector4 a = w.tan[p], b = w.tan[q];
                Vector3 d = Vector3.Lerp(a, b, t).normalized;
                w.tan.Add(new Vector4(d.x, d.y, d.z, a.w));
            }
            if (w.hasCol) w.col.Add(Color32.Lerp(w.col[p], w.col[q], t));
            if (w.hasUv) w.uv.Add(Vector2.Lerp(w.uv[p], w.uv[q], t));
            if (w.hasBw) w.bw.Add(w.bw[p]);
            made.Add(key, v);
            return v;
        }

        /// <summary>Closes the cut of one part: links the cut segments to loops and fills each outer loop with a flat face.</summary>
        private static void Cap(Work w, Matrix4x4[] mats, List<int> dst, List<Segment> segs, ref int caps, ref int open)
        {
            var next = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                AddEnd(next, Key(w.wp[segs[i].a], WeldSize), i);
                AddEnd(next, Key(w.wp[segs[i].b], WeldSize), i);
            }
            var done = new bool[segs.Count];
            var loops = new List<List<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                if (done[i]) continue;
                done[i] = true;
                var loop = new List<int> { segs[i].a };
                var start = Key(w.wp[segs[i].a], WeldSize);
                int at = segs[i].b;
                bool closed = start == Key(w.wp[at], WeldSize);
                while (!closed)
                {
                    loop.Add(at);
                    int found = -1, other = -1;
                    foreach (int j in next[Key(w.wp[at], WeldSize)])
                    {
                        if (done[j]) continue;
                        found = j;
                        other = Key(w.wp[segs[j].a], WeldSize) == Key(w.wp[at], WeldSize) ? segs[j].b : segs[j].a;
                        break;
                    }
                    if (found < 0) break;
                    done[found] = true;
                    at = other;
                    closed = Key(w.wp[at], WeldSize) == start;
                }
                if (loop.Count < 3) { if (!closed) open++; continue; }
                if (!closed) open++;
                loops.Add(loop);
            }
            foreach (var loop in loops)
            {
                bool inner = false;
                foreach (var other in loops)
                    if (other != loop && Mathf.Abs(Area(w, other)) > Mathf.Abs(Area(w, loop)) && Contains(w, other, w.wp[loop[0]])) { inner = true; break; }
                if (inner) continue; // the outer loop's face covers it
                Fill(w, mats, dst, loop);
                caps++;
            }
        }

        private static void Fill(Work w, Matrix4x4[] mats, List<int> dst, List<int> loop)
        {
            // own vertices for the cap: flat normal, one texel of the part's own texture
            int src = loop[0];
            Matrix4x4 m = mats[OriginalOf(w, mats.Length, src)];
            Matrix4x4 inv = m.inverse;
            Vector3 up = inv.MultiplyVector(Vector3.up).normalized;
            Vector3 right = inv.MultiplyVector(Vector3.right).normalized;
            bool mirrored = m.determinant < 0f;
            var ring = new List<int>(loop.Count);
            foreach (int v in loop)
            {
                if (ring.Count > 0 && (w.wp[v] - w.wp[ring[ring.Count - 1]]).sqrMagnitude < WeldSize * WeldSize) continue;
                int c = w.pos.Count;
                w.pos.Add(w.pos[v]);
                w.wp.Add(w.wp[v]);
                if (w.hasNrm) w.nrm.Add(up);
                if (w.hasTan) w.tan.Add(new Vector4(right.x, right.y, right.z, 1f));
                if (w.hasCol) w.col.Add(w.col[v]);
                if (w.hasUv) w.uv.Add(w.uv[src]);
                if (w.hasBw) w.bw.Add(w.bw[v]);
                ring.Add(c);
            }
            if (ring.Count < 3) return;
            if (Area(w, ring) < 0f) ring.Reverse();
            // ear clipping in the plane (x, z), counter-clockwise seen with x to the right and z up
            int guard = ring.Count * ring.Count + 8;
            while (ring.Count > 3 && guard-- > 0)
            {
                bool cut = false;
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[(i + ring.Count - 1) % ring.Count], b = ring[i], c = ring[(i + 1) % ring.Count];
                    Vector3 pa = w.wp[a], pb = w.wp[b], pc = w.wp[c];
                    float cross = (pb.x - pa.x) * (pc.z - pa.z) - (pb.z - pa.z) * (pc.x - pa.x);
                    if (cross <= 1e-12f) continue;
                    bool free = true;
                    for (int j = 0; j < ring.Count && free; j++)
                    {
                        int v = ring[j];
                        if (v == a || v == b || v == c) continue;
                        if (InTriangle(w.wp[v], pa, pb, pc)) free = false;
                    }
                    if (!free) continue;
                    AddFace(dst, a, b, c, mirrored);
                    ring.RemoveAt(i);
                    cut = true;
                    break;
                }
                if (!cut) ring.RemoveAt(0); // points on one line: drop one and go on
            }
            if (ring.Count == 3) AddFace(dst, ring[0], ring[1], ring[2], mirrored);
        }

        /// <summary>Counter-clockwise in (x, z) has its cross product down in Unity's axes, so it is turned to face up.</summary>
        private static void AddFace(List<int> dst, int a, int b, int c, bool mirrored)
        {
            dst.Add(a);
            if (mirrored) { dst.Add(b); dst.Add(c); }
            else { dst.Add(c); dst.Add(b); }
        }

        /// <summary>A cut vertex carries the bone weights of an original vertex; any original vertex of that bone has its matrix.</summary>
        private static int OriginalOf(Work w, int count, int v)
        {
            if (v < count) return v;
            if (!w.hasBw) return 0;
            int bone = w.bw[v].boneIndex0;
            for (int i = 0; i < count; i++) if (w.bw[i].boneIndex0 == bone) return i;
            return 0;
        }

        // ------------------------------------------------------------------ helpers

        private static bool InBox(Vector3 p, Box b) =>
            Mathf.Abs(p.x) <= b.halfX && p.z >= b.zMin && p.z <= b.zMax && p.y > b.yCut;

        private static Vector3Int Key(Vector3 p, float size) =>
            new Vector3Int(Mathf.RoundToInt(p.x / size), Mathf.RoundToInt(p.y / size), Mathf.RoundToInt(p.z / size));

        private static int Find(int[] parent, int a)
        {
            while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; }
            return a;
        }

        private static void Union(int[] parent, int a, int b)
        {
            a = Find(parent, a);
            b = Find(parent, b);
            if (a != b) parent[b] = a;
        }

        private static void AddEnd(Dictionary<Vector3Int, List<int>> map, Vector3Int key, int segment)
        {
            if (!map.TryGetValue(key, out var list)) map.Add(key, list = new List<int>(2));
            list.Add(segment);
        }

        private static float Area(Work w, List<int> loop)
        {
            float sum = 0f;
            for (int i = 0; i < loop.Count; i++)
            {
                Vector3 a = w.wp[loop[i]], b = w.wp[loop[(i + 1) % loop.Count]];
                sum += a.x * b.z - b.x * a.z;
            }
            return sum * 0.5f;
        }

        private static bool Contains(Work w, List<int> loop, Vector3 p)
        {
            bool inside = false;
            for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
            {
                Vector3 a = w.wp[loop[i]], b = w.wp[loop[j]];
                if ((a.z > p.z) != (b.z > p.z) && p.x < (b.x - a.x) * (p.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
            }
            return inside;
        }

        private static bool InTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            float d0 = (b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x);
            float d1 = (c.x - b.x) * (p.z - b.z) - (c.z - b.z) * (p.x - b.x);
            float d2 = (a.x - c.x) * (p.z - c.z) - (a.z - c.z) * (p.x - c.x);
            return d0 > 1e-12f && d1 > 1e-12f && d2 > 1e-12f;
        }

        private static List<T> Pick<T>(List<T> src, List<int> order)
        {
            var dst = new List<T>(order.Count);
            foreach (int i in order) dst.Add(src[i]);
            return dst;
        }
    }
}
