using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // B420, third round: a map carried up to 2700 decal projectors, each culled and written out again every frame by a
        // processor that is already the limit. The marks on walls and things are now cut out of the very triangles they lie on and
        // drawn as a few meshes (the look of a projector, down into every rib). The projectors stay, switched off: when what a
        // mark lies on is broken or swapped, its triangles go and its projector takes over as before. -lr2NoBake keeps projectors.

        /// <summary>One mark to lay on whatever is inside its box.</summary>
        private struct Stamp
        {
            public Vector3 centre;
            public Quaternion turn;
            public Vector3 size;
            public Vector2 scale, bias;
            public Material mat;
            public int strength;                // 0 faint, 1 full
            public DecalProjector stand;        // takes over if the surface changes; none for lettering
        }

        /// <summary>The queue of one map's marks, baked once all steps have added theirs.</summary>
        private sealed class Bake
        {
            public static bool On => Part("-lr2NoBake");
            private readonly List<Stamp> _stamps = new List<Stamp>(4096);

            public void Add(DecalProjector d)
            {
                var t = d.transform;
                _stamps.Add(new Stamp
                {
                    centre = t.position + t.rotation * d.pivot, turn = t.rotation, size = d.size, scale = d.uvScale, bias = d.uvBias,
                    mat = d.material, strength = d.fadeFactor < 0.76f ? 0 : 1, stand = d
                });
            }

            public void Add(Stamp s) => _stamps.Add(s);
            public int Count => _stamps.Count;

            private sealed class Receiver
            {
                public MeshRenderer r;
                public MeshFilter filter;
                public Mesh mesh;
                public Matrix4x4 at;
                public Bounds bounds;
                public int sub0, subs, geo;
                // world space, filled off the main thread
                public Vector3[] v;
                public int[] idx;
                public Vector3[] w;
                public Vector3[] lo, hi;
                public bool gone;
                public readonly List<Laid> marks = new List<Laid>();
            }

            /// <summary>What one projector stands in for, on however many surfaces: it goes and comes back as a whole.</summary>
            private sealed class Laid
            {
                public DecalProjector stand;        // none for lettering: then one surface only
                public int broken;                  // how many of its surfaces are gone
                public readonly List<(Piece piece, int from, int count)> spans = new List<(Piece, int, int)>(1);
            }

            /// <summary>One mesh: one material in one quarter of the map.</summary>
            private sealed class Piece
            {
                public Material src;
                public int strength, quarter;
                public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
                public readonly List<Vector4> tan = new List<Vector4>();
                public readonly List<Vector2> uv = new List<Vector2>();
                public readonly List<int> t = new List<int>();
                public int[] whole;
                public Mesh mesh;
            }

            /// <summary>One mesh's triangles, as read back and then as taken apart.</summary>
            private sealed class Geometry
            {
                public byte[] raw, bytes;
                public int stride, offset, count;
                public bool wide;
                public SubMeshDescriptor[] parts;
                public Vector3[] v;
                public int[][] subs;
            }

            private const float Cell = 6f;

            private static void Cells(Bounds b, float margin, System.Action<int, int> at)
            {
                for (int x = Mathf.FloorToInt((b.min.x - margin) / Cell); x <= Mathf.FloorToInt((b.max.x + margin) / Cell); x++)
                    for (int z = Mathf.FloorToInt((b.min.z - margin) / Cell); z <= Mathf.FloorToInt((b.max.z + margin) / Cell); z++) at(x, z);
            }

            /// <summary>Off the main thread: bytes to points and corners, each thing its own list, and where each lies.</summary>
            private static void Unpack(List<Receiver> receivers, List<Geometry> geo, Dictionary<(int, int), List<int>> grid)
            {
                foreach (var g in geo)
                {
                    if (g.raw == null || g.bytes == null) continue;
                    var v = new Vector3[g.count];
                    for (int i = 0; i < v.Length; i++)
                    {
                        int at = i * g.stride + g.offset;
                        v[i] = new Vector3(System.BitConverter.ToSingle(g.raw, at), System.BitConverter.ToSingle(g.raw, at + 4), System.BitConverter.ToSingle(g.raw, at + 8));
                    }
                    var subs = new int[g.parts.Length][];
                    for (int s = 0; s < subs.Length; s++)
                    {
                        var d = g.parts[s];
                        var idx = subs[s] = new int[d.indexCount];
                        for (int i = 0; i < idx.Length; i++)
                        {
                            int j = d.indexStart + i;
                            idx[i] = d.baseVertex + (g.wide ? System.BitConverter.ToInt32(g.bytes, j * 4) : System.BitConverter.ToUInt16(g.bytes, j * 2));
                        }
                    }
                    g.v = v;
                    g.subs = subs;
                    g.raw = g.bytes = null;
                }
                for (int k = receivers.Count - 1; k >= 0; k--)
                {
                    var rc = receivers[k];
                    var g = rc.geo >= 0 ? geo[rc.geo] : null;
                    if (g == null || g.v == null) { receivers.RemoveAt(k); continue; }
                    rc.v = g.v;
                    int n = 0;
                    for (int s = rc.sub0; s < rc.sub0 + rc.subs && s < g.subs.Length; s++) n += g.subs[s].Length;
                    rc.idx = new int[n];
                    n = 0;
                    for (int s = rc.sub0; s < rc.sub0 + rc.subs && s < g.subs.Length; s++) { g.subs[s].CopyTo(rc.idx, n); n += g.subs[s].Length; }
                }
                for (int k = 0; k < receivers.Count; k++)
                {
                    int i = k;
                    Cells(receivers[k].bounds, 0.3f, (x, z) =>
                    {
                        if (!grid.TryGetValue((x, z), out var list)) grid[(x, z)] = list = new List<int>();
                        list.Add(i);
                    });
                }
            }

            /// <summary>Starts over the next frames: gathers what can be painted on, asks back the meshes, cuts off the main
            /// thread, uploads one mesh a frame.</summary>
            public void Run(Scene_ map)
            {
                if (_stamps.Count == 0) return;
                var host = map.home.gameObject.GetComponent<Runner>();
                host.StartCoroutine(Work(map, host));
            }

            private System.Collections.IEnumerator Work(Scene_ map, Runner host)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var receivers = new List<Receiver>(1024);
                var grid = new Dictionary<(int, int), List<int>>();
                Bounds all = new Bounds(_stamps[0].centre, Vector3.zero);
                var boxes = new Bounds[_stamps.Count];
                for (int i = 0; i < _stamps.Count; i++)
                {
                    var s = _stamps[i];
                    Vector3 h = s.size * 0.5f, x = s.turn * new Vector3(h.x, 0f, 0f), y = s.turn * new Vector3(0f, h.y, 0f), z = s.turn * new Vector3(0f, 0f, h.z);
                    var e = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
                    boxes[i] = new Bounds(s.centre, e * 2f);
                    all.Encapsulate(s.centre);
                }
                // the finer models stand in for many of the map's things a little after the start: the marks go on what is seen
                while (!Detail.LR2Detail.Ready) yield return null;
                for (float until = Time.realtimeSinceStartup + 20f; map.tearing && Time.realtimeSinceStartup < until;) yield return null;   // the marks copy the torn masks
                // only the first level of detail of anything, and nothing that moves or is see-through
                var lower = new HashSet<Renderer>();
                var seenNow = new List<MeshRenderer>(4096);
                foreach (var root in map.scene.GetRootGameObjects())
                {
                    foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
                    {
                        var lods = group.GetLODs();
                        for (int k = 1; k < lods.Length; k++)
                            foreach (var r in lods[k].renderers) if (r != null) lower.Add(r);
                    }
                    seenNow.AddRange(root.GetComponentsInChildren<MeshRenderer>(false));
                }
                // which marks lie near where, so that each thing is asked only of those
                var marked = new Dictionary<(int, int), List<int>>();
                for (int i = 0; i < boxes.Length; i++)
                    Cells(boxes[i], 0f, (x, z) =>
                    {
                        if (!marked.TryGetValue((x, z), out var list)) marked[(x, z)] = list = new List<int>();
                        list.Add(i);
                    });
                yield return null;
                // a few milliseconds a frame for all that only the main thread may do
                var slice = System.Diagnostics.Stopwatch.StartNew();
                double worst = 0;
                bool Spent()
                {
                    if (slice.Elapsed.TotalMilliseconds < 4.0) return false;
                    worst = System.Math.Max(worst, slice.Elapsed.TotalMilliseconds);
                    return true;
                }
                foreach (var r in seenNow)
                {
                    if (Spent()) { yield return null; slice.Restart(); }
                    if (r == null || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || lower.Contains(r)) continue;
                    // not what only casts a shadow, not a soldier or what he holds, not what we laid out ourselves
                    int layer = r.gameObject.layer;
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || layer != LR2Layers.Default && layer != LR2Layers.Obstacle) continue;
                    if (r.GetComponentInParent<Animator>() != null || r.transform.IsChildOf(map.home)) continue;
                    var m = r.sharedMaterial;
                    if (m == null || m.renderQueue > 2500 || !r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                    if (r.GetComponentInParent<Rigidbody>() != null) continue;
                    var b = r.bounds;
                    var near = b;
                    near.Expand(0.3f);
                    bool any = false;
                    Cells(near, 0f, (x, z) =>
                    {
                        if (any || !marked.TryGetValue((x, z), out var list)) return;
                        foreach (int i in list) if (near.Intersects(boxes[i])) { any = true; return; }
                    });
                    if (!any) continue;
                    var mesh = mf.sharedMesh;
                    bool batched = r.isPartOfStaticBatch;
                    receivers.Add(new Receiver
                    {
                        r = r, filter = mf, mesh = mesh, bounds = b,
                        at = batched ? Matrix4x4.identity : r.transform.localToWorldMatrix,
                        sub0 = batched ? r.subMeshStartIndex : 0, subs = batched ? r.sharedMaterials.Length : mesh.subMeshCount
                    });
                }
                yield return null;
                slice.Restart();

                // the meshes, read back without waiting for the card: a dozen asked a frame, each copied the frame it arrives
                // (it lasts no longer), and taken apart off the main thread
                const VertexAttribute Pos = VertexAttribute.Position;
                var geo = new List<Geometry>(receivers.Count);
                var known = new Dictionary<Mesh, int>();
                var asked = new List<(Geometry g, Mesh m, GraphicsBuffer vb, GraphicsBuffer ib, AsyncGPUReadbackRequest v, AsyncGPUReadbackRequest i)>(16);
                int next = 0;
                while (next < receivers.Count || asked.Count > 0)
                {
                    for (int q = asked.Count - 1; q >= 0; q--)
                    {
                        var a = asked[q];
                        if (!a.v.done || !a.i.done) continue;
                        if (a.m != null && !a.v.hasError && !a.i.hasError) { a.g.raw = a.v.GetData<byte>().ToArray(); a.g.bytes = a.i.GetData<byte>().ToArray(); }
                        a.vb.Dispose(); a.ib.Dispose(); map.buffers.Remove(a.vb); map.buffers.Remove(a.ib);
                        asked.RemoveAt(q);
                    }
                    for (int sent = 0; sent < 12 && asked.Count < 24 && next < receivers.Count && !Spent(); next++)
                    {
                        var rc = receivers[next];
                        var m = rc.mesh;
                        if (m == null) { rc.geo = -1; continue; }
                        if (known.TryGetValue(m, out rc.geo)) continue;
                        known[m] = rc.geo = geo.Count;
                        var g = new Geometry();
                        geo.Add(g);
                        if (m.isReadable)
                        {
                            g.subs = new int[m.subMeshCount][];
                            for (int k = 0; k < g.subs.Length; k++) g.subs[k] = m.GetTriangles(k);
                            g.v = m.vertices;
                            continue;
                        }
                        // no positions, or nothing in it: there is nothing to read back
                        if (m.vertexCount == 0 || m.subMeshCount == 0 || !m.HasVertexAttribute(Pos) || m.GetVertexAttributeFormat(Pos) != VertexAttributeFormat.Float32) continue;
                        var vb = m.GetVertexBuffer(m.GetVertexAttributeStream(Pos));
                        var ib = m.GetIndexBuffer();
                        if (vb == null || ib == null) { vb?.Dispose(); ib?.Dispose(); continue; }
                        map.buffers.Add(vb);
                        map.buffers.Add(ib);
                        g.stride = vb.stride;
                        g.offset = m.GetVertexAttributeOffset(Pos);
                        g.count = m.vertexCount;
                        g.wide = m.indexFormat == IndexFormat.UInt32;
                        g.parts = new SubMeshDescriptor[m.subMeshCount];
                        for (int k = 0; k < g.parts.Length; k++) g.parts[k] = m.GetSubMesh(k);
                        asked.Add((g, m, vb, ib, AsyncGPUReadback.Request(vb), AsyncGPUReadback.Request(ib)));
                        sent++;
                    }
                    worst = System.Math.Max(worst, slice.Elapsed.TotalMilliseconds);
                    yield return null;
                    slice.Restart();
                }

                var pieces = new Dictionary<(Material, int, int), Piece>();
                var empty = new List<int>();
                Vector3 middle = all.center;
                var task = Task.Run(() => { Unpack(receivers, geo, grid); Cut(receivers, grid, boxes, pieces, empty, middle); });
                while (!task.IsCompleted) yield return null;
                if (task.IsFaulted) { Debug.LogWarning("[LR2] Mark bake failed: " + task.Exception); Stand(_stamps); yield break; }

                var clones = new Dictionary<(Material, int), Material>();
                var follow = new List<(Material src, Material to, float share)>();
                int tris = 0, meshes = 0;
                foreach (var p in pieces.Values)
                {
                    if (p.t.Count == 0) continue;
                    if (!clones.TryGetValue((p.src, p.strength), out var mat))
                    {
                        mat = clones[(p.src, p.strength)] = new Material(p.src) { name = p.src.name + " baked", hideFlags = HideFlags.DontSave };
                        float share = p.strength == 0 ? 0.64f : 0.94f;
                        if (mat.HasProperty("_DecalMeshBiasType")) mat.SetFloat("_DecalMeshBiasType", 1f);
                        if (mat.HasProperty("_DecalMeshViewBias")) mat.SetFloat("_DecalMeshViewBias", 0.012f);
                        var c = mat.GetColor("_BaseColor");
                        mat.SetColor("_BaseColor", new Color(c.r, c.g, c.b, c.a * share));
                        map.owned.Add(mat);
                        follow.Add((p.src, mat, share));
                    }
                    var mesh = p.mesh = new Mesh { name = "LR2 places baked marks", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(p.v);
                    mesh.SetNormals(p.n);
                    mesh.SetTangents(p.tan);
                    mesh.SetUVs(0, p.uv);
                    mesh.SetTriangles(p.t, 0);
                    mesh.RecalculateBounds();
                    if (Part("-lr2NoSlimMeshes")) Slim(mesh);     // stays readable: the watch takes triangles out
                    p.whole = p.t.ToArray();
                    map.owned.Add(mesh);
                    var go = Draw(map.home, "baked marks", mesh, new[] { mat }, false);
                    go.GetComponent<MeshRenderer>().receiveShadows = false;
                    tris += p.t.Count / 3;
                    meshes++;
                    // the projectors of what is on this mesh go now
                    foreach (var rc in receivers)
                        foreach (var m in rc.marks)
                        {
                            if (m.stand == null) continue;
                            foreach (var on in m.spans) if (on.piece == p) { m.stand.gameObject.SetActive(false); break; }
                        }
                    yield return null;
                }
                // marks that found no triangle stay as projectors
                var kept = new List<Stamp>();
                foreach (int i in empty) if (_stamps[i].stand != null) kept.Add(_stamps[i]);
                Stand(kept);
                // what the cutting worked with is not kept for the match: the watch needs the triangles only
                foreach (var rc in receivers) { rc.v = rc.w = rc.lo = rc.hi = null; rc.idx = null; }
                foreach (var p in pieces.Values)
                {
                    p.v.Clear(); p.n.Clear(); p.tan.Clear(); p.uv.Clear();
                    p.v.TrimExcess(); p.n.TrimExcess(); p.tan.TrimExcess(); p.uv.TrimExcess();
                }
                var watch = map.home.gameObject.AddComponent<Watch>();
                watch.all = receivers;
                watch.follow = follow;
                Debug.Log($"[LR2] Baked marks ({map.name}): {_stamps.Count} marks, {_stamps.Count - empty.Count} in {meshes} meshes ({tris} triangles) on {receivers.Count} surfaces, {kept.Count} stay projectors, {sw.ElapsedMilliseconds} ms after the steps, longest frame {worst:0.0} ms");
            }

            private static void Stand(List<Stamp> list)
            {
                foreach (var s in list) if (s.stand != null) s.stand.gameObject.SetActive(true);
            }

            private void Cut(List<Receiver> receivers, Dictionary<(int, int), List<int>> grid, Bounds[] boxes, Dictionary<(Material, int, int), Piece> pieces, List<int> empty, Vector3 middle)
            {
                var near = new List<int>();
                var poly = new Vector3[16];
                var next = new Vector3[16];
                for (int i = 0; i < _stamps.Count; i++)
                {
                    var s = _stamps[i];
                    var box = boxes[i];
                    near.Clear();
                    for (int x = Mathf.FloorToInt(box.min.x / Cell); x <= Mathf.FloorToInt(box.max.x / Cell); x++)
                        for (int z = Mathf.FloorToInt(box.min.z / Cell); z <= Mathf.FloorToInt(box.max.z / Cell); z++)
                            if (grid.TryGetValue((x, z), out var list))
                                foreach (int k in list) if (!near.Contains(k)) near.Add(k);
                    int quarter = (s.centre.x > middle.x ? 1 : 0) + (s.centre.z > middle.z ? 2 : 0);
                    var key = (s.mat, s.strength, quarter);
                    Quaternion back = Quaternion.Inverse(s.turn);
                    Vector3 forward = s.turn * Vector3.forward, right = s.turn * Vector3.right, h = s.size * 0.5f;
                    bool placed = false;
                    Laid shared = null;
                    foreach (int k in near)
                    {
                        var rc = receivers[k];
                        if (!rc.bounds.Intersects(box)) continue;
                        if (rc.w == null) Spread(rc);
                        if (!pieces.TryGetValue(key, out var p)) pieces[key] = p = new Piece { src = s.mat, strength = s.strength, quarter = quarter };
                        int from = p.t.Count;
                        for (int t = 0, tri = 0; t + 2 < rc.idx.Length; t += 3, tri++)
                        {
                            Vector3 lo = rc.lo[tri], hi = rc.hi[tri];
                            if (lo.x > box.max.x || hi.x < box.min.x || lo.y > box.max.y || hi.y < box.min.y || lo.z > box.max.z || hi.z < box.min.z) continue;
                            Vector3 a = rc.w[rc.idx[t]], b = rc.w[rc.idx[t + 1]], c = rc.w[rc.idx[t + 2]];
                            Vector3 n = Vector3.Cross(b - a, c - a);
                            float len = n.magnitude;
                            if (len < 1e-9f) continue;
                            n /= len;
                            if (rc.at.determinant < 0f) n = -n;
                            // only what faces the one who paints
                            if (Vector3.Dot(n, forward) > -0.12f) continue;
                            poly[0] = back * (a - s.centre); poly[1] = back * (b - s.centre); poly[2] = back * (c - s.centre);
                            int count = 3;
                            for (int axis = 0; axis < 3 && count > 0; axis++)
                                for (int sign = -1; sign < 2 && count > 0; sign += 2)
                                {
                                    int made = 0;
                                    for (int e = 0; e < count; e++)
                                    {
                                        Vector3 u = poly[e], v = poly[(e + 1) % count];
                                        float du = h[axis] - sign * u[axis], dv = h[axis] - sign * v[axis];
                                        if (du >= 0f) next[made++] = u;
                                        if (du >= 0f != dv >= 0f) next[made++] = Vector3.Lerp(u, v, du / (du - dv));
                                    }
                                    System.Array.Copy(next, poly, made);
                                    count = made;
                                }
                            if (count < 3) continue;
                            Vector3 tangent = right - n * Vector3.Dot(right, n);
                            if (tangent.sqrMagnitude < 1e-6f) continue;
                            tangent = tangent.normalized * Mathf.Sign(s.scale.x);
                            var tan = new Vector4(tangent.x, tangent.y, tangent.z, -Mathf.Sign(s.scale.x) * Mathf.Sign(s.scale.y));
                            int at0 = p.v.Count;
                            for (int e = 0; e < count; e++)
                            {
                                Vector3 q = poly[e];
                                p.v.Add(s.centre + s.turn * q + n * 0.004f);
                                p.n.Add(n);
                                p.tan.Add(tan);
                                p.uv.Add(new Vector2((q.x / s.size.x + 0.5f) * s.scale.x + s.bias.x, (q.y / s.size.y + 0.5f) * s.scale.y + s.bias.y));
                            }
                            for (int e = 1; e + 1 < count; e++)
                            {
                                p.t.Add(at0); p.t.Add(at0 + (rc.at.determinant < 0f ? e + 1 : e)); p.t.Add(at0 + (rc.at.determinant < 0f ? e : e + 1));
                            }
                        }
                        if (p.t.Count > from)
                        {
                            var laid = shared ?? new Laid { stand = s.stand };
                            if (!ReferenceEquals(s.stand, null)) shared = laid;
                            laid.spans.Add((p, from, p.t.Count - from));
                            rc.marks.Add(laid);
                            placed = true;
                        }
                    }
                    if (!placed) empty.Add(i);
                }
            }

            private static void Spread(Receiver rc)
            {
                rc.w = new Vector3[rc.v.Length];
                for (int i = 0; i < rc.v.Length; i++) rc.w[i] = rc.at.MultiplyPoint3x4(rc.v[i]);
                int n = rc.idx.Length / 3;
                rc.lo = new Vector3[n];
                rc.hi = new Vector3[n];
                for (int t = 0; t < n; t++)
                {
                    Vector3 a = rc.w[rc.idx[t * 3]], b = rc.w[rc.idx[t * 3 + 1]], c = rc.w[rc.idx[t * 3 + 2]];
                    rc.lo[t] = Vector3.Min(a, Vector3.Min(b, c));
                    rc.hi[t] = Vector3.Max(a, Vector3.Max(b, c));
                }
            }

            /// <summary>Four times a second: a surface that broke, went or came back takes its marks with it.</summary>
            private sealed class Watch : MonoBehaviour
            {
                internal List<Receiver> all;
                internal List<(Material src, Material to, float share)> follow;
                private float _next;
                private readonly HashSet<Piece> _touched = new HashSet<Piece>();

                private void Update()
                {
                    if (Time.unscaledTime < _next) return;
                    _next = Time.unscaledTime + 0.25f;
                    foreach (var rc in all)
                    {
                        if (rc.marks.Count == 0) continue;
                        bool gone = rc.r == null || !rc.r.enabled || !rc.r.gameObject.activeInHierarchy || rc.filter.sharedMesh != rc.mesh;
                        if (gone == rc.gone) continue;
                        rc.gone = gone;
                        foreach (var m in rc.marks)
                        {
                            bool was = m.broken > 0;
                            m.broken += gone ? 1 : -1;
                            bool down = m.broken > 0;
                            // one surface of several breaks: the projector takes over from all of them, until all are back
                            if (down == was) continue;
                            foreach (var on in m.spans)
                            {
                                var t = on.piece.t;
                                for (int i = on.from; i < on.from + on.count; i++) t[i] = down ? on.piece.whole[on.from] : on.piece.whole[i];
                                _touched.Add(on.piece);
                            }
                            if (m.stand != null) m.stand.gameObject.SetActive(down);
                        }
                    }
                    foreach (var p in _touched) if (p.mesh != null) p.mesh.SetTriangles(p.t, 0, false);
                    _touched.Clear();
                    foreach (var (src, to, share) in follow)
                    {
                        // the rain changes the sheet the marks were made from: keep step
                        if (src == null || to == null || !src.HasProperty("_BaseColor")) continue;
                        Color c = src.GetColor("_BaseColor");
                        to.SetColor("_BaseColor", new Color(c.r, c.g, c.b, c.a * share));
                        if (src.HasProperty("_Smoothness")) to.SetFloat("_Smoothness", src.GetFloat("_Smoothness"));
                    }
                }
            }
        }
    }
}
