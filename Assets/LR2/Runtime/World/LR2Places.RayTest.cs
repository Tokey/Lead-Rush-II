using System.Collections;
using System.Collections.Generic;
using System.Text;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // the check needs the corners of what is made here to stay readable
        private static bool RayTesting => s_rayTesting ??= LR2RunFlags.HasFlag("-lr2PlacesRayTest");
        private static bool? s_rayTesting;

        /// <summary>
        /// The check of <c>-lr2PlacesRayTest &lt;dir&gt;</c>: does a round stop where something is drawn? Rows of parallel rays go at
        /// every rubble heap, edge block and outer wall from where one can stand, level and 25 degrees down. Each ray is cast at
        /// the colliders and at the drawn triangles (front faces only, as they are seen). "air": the collider stops it 10 cm or
        /// more before anything drawn. "through": it meets something drawn on that object and goes on for 10 cm or more.
        /// Writes places_rays_&lt;map&gt;.tsv, then loads the next map of the four and quits after the last. Changes nothing.
        /// </summary>
        private static class RayTest
        {
            private const float Spacing = 0.1f, Gap = 0.1f, Back = 2.5f;
            private static readonly string[] Maps = { "LR2_TestRange", "LR2_Saltworks", "LR2_Deadsector", "LR2_Foundry" };
            private static readonly HashSet<string> Done = new HashSet<string>();

            private sealed class Target
            {
                public Transform t;
                public string kind;
                public Bounds box;
                public readonly List<(Vector3 a, Vector3 b, Vector3 c, bool own)> tris = new List<(Vector3, Vector3, Vector3, bool)>();
                public int rays, air, through, lowAir, lowThrough, topAir, wideAir, gone;
                public float worstAir, worstThrough;
                public Vector3 atAir, atThrough;
            }

            public static IEnumerator Run(Scene scene)
            {
                yield return new WaitForSeconds(LR2RunFlags.Number("-lr2PlacesRayWait", 12f));      // the detail pass and the walls settle
                var cache = new Dictionary<Mesh, (Vector3[] v, int[][] sub)>();
                Pixels(scene.name, cache);
                var targets = Targets(scene);
                int unread = 0, meshes = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>())
                {
                    if (r == null || !r.enabled || r.forceRenderingOff || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                    if (r.name == "far" || !r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                    var lod = r.GetComponentInParent<LODGroup>();
                    if (lod != null && lod.enabled && !InFirstLevel(lod, r)) continue;
                    Bounds rb = r.bounds;
                    var near = targets.FindAll(t => t.box.Intersects(rb));
                    if (near.Count == 0) continue;
                    var m = mf.sharedMesh;
                    if (!cache.TryGetValue(m, out var geo)) cache[m] = geo = Read(m);
                    if (geo.v == null) { unread++; continue; }
                    meshes++;
                    bool batched = r.isPartOfStaticBatch;
                    int first = batched ? r.subMeshStartIndex : 0, count = batched ? r.sharedMaterials.Length : geo.sub.Length;
                    var at = batched ? Matrix4x4.identity : r.localToWorldMatrix;
                    bool flipped = at.determinant < 0f;
                    for (int s = first; s < first + count && s < geo.sub.Length; s++)
                    {
                        var idx = geo.sub[s];
                        for (int i = 0; i + 2 < idx.Length; i += 3)
                        {
                            Vector3 a = at.MultiplyPoint3x4(geo.v[idx[i]]), b = at.MultiplyPoint3x4(geo.v[idx[i + 1]]), c = at.MultiplyPoint3x4(geo.v[idx[i + 2]]);
                            if (flipped) { var x = b; b = c; c = x; }
                            var tb = new Bounds(a, Vector3.zero);
                            tb.Encapsulate(b); tb.Encapsulate(c);
                            foreach (var t in near)
                                if (t.box.Intersects(tb))
                                {
                                    bool own = r.transform.IsChildOf(t.t) || r.name == "crest" && (r.transform.position - t.t.position).sqrMagnitude < 0.01f;
                                    t.tris.Add((a, b, c, own));
                                }
                        }
                    }
                }
                yield return null;
                Physics.SyncTransforms();
                if (scene.name == "LR2_Foundry") CatStair();
                var file = new StringBuilder("kind\tpath\trays\tair\tlowAir\tworstAirM\tairAt\tthrough\tlowThrough\tworstThroughM\tthroughAt\ttopAir\tairOver25\tthroughNeverStopped\n");
                var sums = new Dictionary<string, int[]>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var t in targets)
                {
                    Cast(t);
                    if (!sums.TryGetValue(t.kind, out var k)) sums[t.kind] = k = new int[9];
                    k[0]++; k[1] += t.rays; k[2] += t.air; k[3] += t.through; k[4] += t.lowAir; k[5] += t.lowThrough; k[6] += t.topAir; k[7] += t.wideAir; k[8] += t.gone;
                    file.Append($"{t.kind}\t{PathOf(t.t)}\t{t.rays}\t{t.air}\t{t.lowAir}\t{t.worstAir:F2}\t{t.atAir:F2}\t{t.through}\t{t.lowThrough}\t{t.worstThrough:F2}\t{t.atThrough:F2}\t{t.topAir}\t{t.wideAir}\t{t.gone}\n");
                    t.tris.Clear();
                    if (clock.ElapsedMilliseconds > 200) { yield return null; clock.Restart(); }
                }
                string dir = LR2RunFlags.Text("-lr2PlacesRayTest", ".");
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "places_rays_" + scene.name + ".tsv"), file.ToString());
                var text = new StringBuilder($"[LR2] Places rays ({scene.name}): {meshes} meshes, {unread} not read;");
                foreach (var p in sums) text.Append($" {p.Key}: {p.Value[0]} things, {p.Value[1]} rays, air {p.Value[2]} (below 0.4 m {p.Value[4]}, within 0.5 m of the top {p.Value[6]}, above 0.4 m and over 25 cm {p.Value[7]}), through {p.Value[3]} (below 0.4 m {p.Value[5]}, above it and never stopped {p.Value[8]});");
                Debug.Log(text.ToString());
                Done.Add(scene.name);
                foreach (var next in Maps)
                    if (!Done.Contains(next)) { SceneManager.LoadScene(next); yield break; }
                Application.Quit();
            }

            /// <summary>What a soldier walking down Foundry's north catwalk stair stands on, past its foot too (z 10 to 18).</summary>
            private static void CatStair()
            {
                int mask = ~((1 << LR2Layers.Character) | (1 << LR2Layers.Hitbox) | (1 << LR2Layers.Ragdoll) | (1 << LR2Layers.Rewind));
                string Say(Collider c)
                {
                    Bounds b = c.bounds;
                    string size = c is BoxCollider box ? Vector3.Scale(box.size, box.transform.lossyScale).ToString("F2") : c.GetType().Name;
                    return $"{PathOf(c.transform)} layer {c.gameObject.layer} size {size} at {b.center:F2} from {b.min:F2} to {b.max:F2}";
                }
                foreach (float x in new[] { 16.6f, 17.5f, 18.4f })
                    for (float z = 10f; z <= 18.01f; z += 0.25f)
                        if (Physics.Raycast(new Vector3(x, 4.4f, z), Vector3.down, out var hit, 6f, mask, QueryTriggerInteraction.Ignore))
                            Debug.Log($"[LR2] CatStair x {x:F1} z {z:F2}: top {hit.point.y:F2} {Say(hit.collider)}");
                foreach (var c in Physics.OverlapBox(new Vector3(17.5f, 1.9f, 16.5f), new Vector3(1.4f, 1.6f, 2.2f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore))
                    Debug.Log("[LR2] CatStair in the way: " + Say(c));
            }

            /// <summary><c>-lr2PlacesPixels &lt;file&gt;</c>: what is drawn under given points of a picture, for tracing a hairline.
            /// One line each: map, x and y in a 1280 x 720 picture, the camera's place, the point it looks at, its field of view.
            /// Nine rays across three pixels; each answers with the first and second surface there ("back": a face seen from behind).</summary>
            private static void Pixels(string map, Dictionary<Mesh, (Vector3[] v, int[][] sub)> cache)
            {
                string file = LR2RunFlags.Text("-lr2PlacesPixels", null);
                if (file == null || !System.IO.File.Exists(file)) return;
                var all = Object.FindObjectsByType<MeshRenderer>();
                foreach (var line in System.IO.File.ReadAllLines(file))
                {
                    var f = line.Split(' ');
                    if (f.Length < 10 || f[0] != map) continue;
                    float N(int i) => float.Parse(f[i], System.Globalization.CultureInfo.InvariantCulture);
                    // heights as the film stage takes them: above the ground under the point
                    Vector3 Placed(Vector3 p) => p + Vector3.up * (Physics.Raycast(new Vector3(p.x, 2.5f, p.z), Vector3.down, out var g, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? g.point.y : 0f);
                    var from = Placed(new Vector3(N(3), N(4), N(5)));
                    var turn = Quaternion.LookRotation(Placed(new Vector3(N(6), N(7), N(8))) - from);
                    float fov = N(9);
                    // a field of view of 0: the game's own camera as it stands now
                    if (fov <= 0f)
                    {
                        var eye = Camera.main;
                        if (eye == null) continue;
                        from = eye.transform.position; turn = eye.transform.rotation; fov = eye.fieldOfView;
                        Debug.Log($"[LR2] Pixel camera {from:F2} forward {eye.transform.forward:F2} fov {fov:F0}");
                    }
                    float tan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                    for (int step = -4; step <= 4; step++)
                    {
                        float px = N(1) + step * 0.375f, py = N(2);
                        var ray = new Ray(from, turn * new Vector3((px - 640f) / 360f * tan, (360f - py) / 360f * tan, 1f).normalized);
                        var hits = new List<(float d, string what)>();
                        if (step == 0)
                        {
                            foreach (var o in Object.FindObjectsByType<MeshRenderer>())
                                if (o.bounds.IntersectRay(ray, out float near) && near < 1.5f && o.bounds.size.magnitude < 40f)
                                    Debug.Log($"[LR2] Pixel also near: {PathOf(o.transform)} at {near:F2} enabled {o.enabled} off {o.forceRenderingOff} static {o.isPartOfStaticBatch} shadows {o.shadowCastingMode} mesh {(o.TryGetComponent(out MeshFilter q) && q.sharedMesh != null ? q.sharedMesh.name : "-")} {o.bounds.min:F1}..{o.bounds.max:F1}");
                            foreach (var c in Physics.OverlapSphere(from, 1.2f, ~0, QueryTriggerInteraction.Collide))
                                Debug.Log($"[LR2] Pixel also round the camera: {PathOf(c.transform)} {c.GetType().Name} layer {c.gameObject.layer}");
                        }
                        // what stands in the ray and is no plain mesh, or cannot be read: once for each point
                        if (step == 0)
                            foreach (var o in Object.FindObjectsByType<Renderer>())
                            {
                                if (o == null || !o.enabled || o.forceRenderingOff || !o.bounds.IntersectRay(ray, out float near) || near > 6f) continue;
                                var mesh = o.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                                bool unreadable = mesh != null && !mesh.isReadable && Read(mesh).v == null;
                                if (o is MeshRenderer && !unreadable && mesh != null) continue;
                                Debug.Log($"[LR2] Pixel ({px:F0}, {py:F0}) also in the way: {o.GetType().Name} {PathOf(o.transform)} at {near:F2} m, {(unreadable ? "mesh not read" : mesh == null ? "no mesh filter" : "")}");
                            }
                        foreach (var r in all)
                        {
                            if (r == null || !r.enabled || r.forceRenderingOff || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                            if (!r.bounds.IntersectRay(ray) || !r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                            var lod = r.GetComponentInParent<LODGroup>();
                            if (lod != null && lod.enabled && !InFirstLevel(lod, r)) continue;
                            var m = mf.sharedMesh;
                            if (!cache.TryGetValue(m, out var geo)) cache[m] = geo = Read(m);
                            if (geo.v == null) continue;
                            bool batched = r.isPartOfStaticBatch;
                            int first = batched ? r.subMeshStartIndex : 0, count = batched ? r.sharedMaterials.Length : geo.sub.Length;
                            var at = batched ? Matrix4x4.identity : r.localToWorldMatrix;
                            for (int s = first; s < first + count && s < geo.sub.Length; s++)
                                for (int i = 0; i + 2 < geo.sub[s].Length; i += 3)
                                {
                                    Vector3 a = at.MultiplyPoint3x4(geo.v[geo.sub[s][i]]), b = at.MultiplyPoint3x4(geo.v[geo.sub[s][i + 1]]), c = at.MultiplyPoint3x4(geo.v[geo.sub[s][i + 2]]);
                                    Vector3 e1 = b - a, e2 = c - a, q = Vector3.Cross(ray.direction, e2);
                                    float det = Vector3.Dot(e1, q);
                                    if (Mathf.Abs(det) < 1e-10f) continue;
                                    bool back = Vector3.Dot(Vector3.Cross(e1, e2), ray.direction) * (at.determinant < 0f ? -1f : 1f) >= 0f;
                                    Vector3 to = ray.origin - a, k = Vector3.Cross(to, e1);
                                    float u = Vector3.Dot(to, q) / det, w = Vector3.Dot(ray.direction, k) / det, d = Vector3.Dot(e2, k) / det;
                                    if (u < 0f || w < 0f || u + w > 1f || d <= 0.01f) continue;
                                    hits.Add((d, PathOf(r.transform) + " [" + m.name + "]" + (back ? " back" : "")));
                                }
                        }
                        hits.Sort((x, y) => x.d.CompareTo(y.d));
                        string said = "nothing";
                        if (hits.Count > 0) said = $"{hits[0].d:F3} {hits[0].what}";
                        int next = hits.Count == 0 ? -1 : hits.FindIndex(h => h.d > hits[0].d + 0.003f);
                        if (next > 0) said += $" | then {hits[next].d:F3} {hits[next].what}";
                        if (Physics.Raycast(ray, out var solid, 200f, ~0, QueryTriggerInteraction.Ignore)) said += $" | collider {solid.distance:F3} {PathOf(solid.collider.transform)}";
                        Debug.Log($"[LR2] Pixel ({px:F2}, {py:F0}): {said}");
                    }
                }
            }

            /// <summary>The picture points alone, for a run that goes its own way (a film: the blast site's walls stand only in
            /// live play, not under the QA bot).</summary>
            public static IEnumerator Trace(Scene scene)
            {
                yield return new WaitForSeconds(LR2RunFlags.Number("-lr2PlacesRayWait", 4f));
                var cache = new Dictionary<Mesh, (Vector3[] v, int[][] sub)>();
                for (int i = 0; i < (int)LR2RunFlags.Number("-lr2PlacesRayTimes", 1f); i++)
                {
                    Physics.SyncTransforms();
                    Pixels(scene.name, cache);
                    yield return new WaitForSeconds(1f);
                }
            }

            private static bool InFirstLevel(LODGroup lod, Renderer r)
            {
                var levels = lod.GetLODs();
                return levels.Length == 0 || System.Array.IndexOf(levels[0].renderers, r) >= 0;
            }

            private static List<Target> Targets(Scene scene)
            {
                var found = new Dictionary<Transform, Target>();
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var c in root.GetComponentsInChildren<Collider>(false))
                    {
                        if (c.isTrigger || !c.enabled) continue;
                        var t = c.transform;
                        while (t != null && !(t.name.StartsWith("Berm", System.StringComparison.Ordinal) || t.name == "RubbleChunk" || t.name.StartsWith("ConcreteBlock_Edge", System.StringComparison.Ordinal)
                            || t.name.StartsWith("Wall", System.StringComparison.Ordinal) && t.parent != null && t.parent.name == "Boundary")) t = t.parent;
                        if (t == null || ((1 << c.gameObject.layer) & LR2Layers.EnvironmentMask) == 0) continue;
                        if (!found.TryGetValue(t, out var tg))
                            found[t] = tg = new Target { t = t, box = c.bounds, kind = t.name.StartsWith("Berm", System.StringComparison.Ordinal) ? "heap" : t.name.StartsWith("Wall", System.StringComparison.Ordinal) ? "wall" : t.name == "RubbleChunk" ? "chunk" : "block" };
                        else tg.box.Encapsulate(c.bounds);
                    }
                var list = new List<Target>(found.Values);
                list.Sort((a, b) => string.CompareOrdinal(PathOf(a.t), PathOf(b.t)));
                foreach (var tg in list) tg.box.Expand(1f);
                return list;
            }

            private static (Vector3[] v, int[][] sub) Read(Mesh m)
            {
                const UnityEngine.Rendering.VertexAttribute Pos = UnityEngine.Rendering.VertexAttribute.Position;
                var sub = new int[m.subMeshCount][];
                if (m.isReadable)
                {
                    for (int s = 0; s < sub.Length; s++) sub[s] = m.GetTopology(s) == MeshTopology.Triangles ? m.GetIndices(s) : new int[0];
                    return (m.vertices, sub);
                }
                if (!m.HasVertexAttribute(Pos) || m.GetVertexAttributeFormat(Pos) != UnityEngine.Rendering.VertexAttributeFormat.Float32) return (null, null);
                using var vb = m.GetVertexBuffer(m.GetVertexAttributeStream(Pos));
                using var ib = m.GetIndexBuffer();
                var vr = UnityEngine.Rendering.AsyncGPUReadback.Request(vb);
                var ir = UnityEngine.Rendering.AsyncGPUReadback.Request(ib);
                vr.WaitForCompletion();
                ir.WaitForCompletion();
                if (vr.hasError || ir.hasError) return (null, null);
                var raw = vr.GetData<byte>();
                var bytes = ir.GetData<byte>();
                int stride = vb.stride, offset = m.GetVertexAttributeOffset(Pos);
                var v = new Vector3[m.vertexCount];
                for (int i = 0; i < v.Length; i++) v[i] = raw.ReinterpretLoad<Vector3>(i * stride + offset);
                bool wide = m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32;
                for (int s = 0; s < sub.Length; s++)
                {
                    var d = m.GetSubMesh(s);
                    sub[s] = new int[d.topology == MeshTopology.Triangles ? d.indexCount : 0];
                    for (int i = 0; i < sub[s].Length; i++)
                        sub[s][i] = d.baseVertex + (wide ? bytes.ReinterpretLoad<int>((d.indexStart + i) * 4) : bytes.ReinterpretLoad<ushort>((d.indexStart + i) * 2));
                }
                return (v, sub);
            }

            /// <summary>Rows of parallel rays at one thing from its four sides: the drawn depth is rasterised, the colliders are cast.</summary>
            private static void Cast(Target t)
            {
                Bounds core = t.box;
                core.Expand(-1f);
                float floor = core.min.y;
                Vector3 fwd = Vector3.ProjectOnPlane(t.t.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, fwd);
                foreach (var side in new[] { fwd, -fwd, right, -right })
                    foreach (float down in new[] { 0f, 25f })
                    {
                        Vector3 u = Vector3.Cross(Vector3.up, side);
                        Vector3 dir = Quaternion.AngleAxis(down, u) * -side;
                        if (dir.y > 0.01f) dir = Quaternion.AngleAxis(-down, u) * -side;
                        Vector3 v = Vector3.Cross(dir, u).normalized;
                        if (v.y < 0f) v = -v;
                        // how far the thing reaches along the three ways
                        Vector3 e = core.extents;
                        float Reach(Vector3 w) => Mathf.Abs(w.x) * e.x + Mathf.Abs(w.y) * e.y + Mathf.Abs(w.z) * e.z;
                        float wide = Reach(u) + 0.15f, high = Reach(v) + 0.25f, deep = Reach(dir);
                        Vector3 origin = core.center - dir * (deep + Back);
                        int nu = Mathf.CeilToInt(wide * 2f / Spacing), nv = Mathf.CeilToInt(high * 2f / Spacing);
                        if (nu * nv > 200000 || nu < 1 || nv < 1) continue;
                        var depth = new float[nu, nv];
                        var mine = new bool[nu, nv];
                        for (int i = 0; i < nu; i++) for (int j = 0; j < nv; j++) depth[i, j] = 1e9f;
                        foreach (var tri in t.tris)
                        {
                            if (Vector3.Dot(Vector3.Cross(tri.b - tri.a, tri.c - tri.a), dir) >= 0f) continue;
                            Vector3 To(Vector3 p) { p -= origin; return new Vector3((Vector3.Dot(p, u) + wide) / Spacing - 0.5f, (Vector3.Dot(p, v) + high) / Spacing - 0.5f, Vector3.Dot(p, dir)); }
                            Vector3 a = To(tri.a), b = To(tri.b), c = To(tri.c);
                            float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                            if (Mathf.Abs(area) < 1e-9f) continue;
                            int i0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), i1 = Mathf.Min(nu - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                            int j0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), j1 = Mathf.Min(nv - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                            for (int i = i0; i <= i1; i++)
                                for (int j = j0; j <= j1; j++)
                                {
                                    float wb = ((i - a.x) * (c.y - a.y) - (j - a.y) * (c.x - a.x)) / area, wc = ((b.x - a.x) * (j - a.y) - (b.y - a.y) * (i - a.x)) / area;
                                    if (wb < -1e-4f || wc < -1e-4f || wb + wc > 1.0001f) continue;
                                    float z = a.z + (b.z - a.z) * wb + (c.z - a.z) * wc;
                                    if (z > 0f && z < depth[i, j]) { depth[i, j] = z; mine[i, j] = tri.own; }
                                }
                        }
                        float far = deep * 2f + Back + 1f;
                        for (int i = 0; i < nu; i++)
                        {
                            // only from a side one can stand on
                            Vector3 column = origin + u * ((i + 0.5f) * Spacing - wide);
                            if (!UnityEngine.AI.NavMesh.SamplePosition(new Vector3(column.x, floor, column.z), out var stand, 1.5f, UnityEngine.AI.NavMesh.AllAreas) || Mathf.Abs(stand.position.y - floor) > 1.5f) continue;
                            for (int j = 0; j < nv; j++)
                            {
                                Vector3 from = column + v * ((j + 0.5f) * Spacing - high);
                                if (from.y < stand.position.y + 0.05f) continue;
                                bool solid = Physics.Raycast(from, dir, out var hit, far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                                float dc = solid ? hit.distance : 1e9f, dm = depth[i, j];
                                bool onIt = solid && hit.collider.transform.IsChildOf(t.t);
                                if (!onIt && !mine[i, j]) continue;
                                t.rays++;
                                if (onIt && dm - dc > Gap)
                                {
                                    float g = Mathf.Min(dm, far) - dc;
                                    t.air++;
                                    if (hit.point.y >= stand.position.y + 0.4f && g > 0.25f) t.wideAir++;
                                    if (hit.point.y < stand.position.y + 0.4f) t.lowAir++;
                                    else
                                    {
                                        if (hit.point.y > core.max.y - 0.5f) t.topAir++;
                                        if (g > t.worstAir) { t.worstAir = g; t.atAir = hit.point; }
                                    }
                                }
                                else if (mine[i, j] && dc - dm > Gap)
                                {
                                    float g = Mathf.Min(dc, far) - dm;
                                    Vector3 p = from + dir * dm;
                                    t.through++;
                                    if (!solid && p.y >= stand.position.y + 0.4f) t.gone++;
                                    if (p.y < stand.position.y + 0.4f) t.lowThrough++;
                                    else if (g > t.worstThrough) { t.worstThrough = g; t.atThrough = p; }
                                }
                            }
                        }
                    }
            }
        }
    }
}
