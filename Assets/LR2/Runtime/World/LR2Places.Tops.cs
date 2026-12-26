using Unity.Collections;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        private const float Bin = 0.1f, Course = 0.1f;

        /// <summary>
        /// The tops of the outer walls ran in smooth waves like sand. A drawn crest fills the waves: brickwork ends in steps of
        /// whole courses with loose bricks, cast concrete in straight breaks with corners, steps and chipped edges, its bars bent
        /// over. It never rises over the wall's box (the collider) by more than loose pieces do, so what is drawn stops a round
        /// where the box does, and nothing is hidden that could be seen or shot before.
        /// </summary>
        private static void BuildTops(Scene_ map)
        {
            int walls = 0, tris = 0;
            var seen = new System.Collections.Generic.HashSet<Transform>();
            foreach (var r in map.renderers)
            {
                if (r == null) continue;
                var t = r.transform;
                if (t.parent != null && t.parent.name != "Boundary") t = t.parent;
                if (t.parent == null || t.parent.name != "Boundary" || !t.name.StartsWith("Wall", System.StringComparison.Ordinal) || !seen.Add(t)) continue;
                if (Vector3.Dot(t.up, Vector3.up) < 0.97f) continue;
                Vector3 s = t.lossyScale;
                bool onZ = s.z > s.x;
                float len = onZ ? s.z : s.x, thick = onZ ? s.x : s.z;
                if (len < 0.8f || thick > 1f || s.y < 1.2f) continue;

                // the top as it is drawn: the highest point of any triangle over each 10 cm of the length, in metres of the wall
                int n = Mathf.CeilToInt(len / Bin);
                var top = new float[n];
                for (int i = 0; i < n; i++) top[i] = -1e9f;
                Material mat = null;
                foreach (var part in t.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!part.enabled || part.isPartOfStaticBatch || !part.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                    if (!map.read.TryGetValue(mf.sharedMesh, out var geo)) continue;
                    var v = geo.v;
                    var idx = geo.idx;
                    if (v == null) continue;
                    var w = new Vector2[v.Length];
                    for (int i = 0; i < v.Length; i++)
                    {
                        Vector3 p = Vector3.Scale(t.InverseTransformPoint(part.transform.TransformPoint(v[i])), s);
                        w[i] = new Vector2((onZ ? p.z : p.x) + len * 0.5f, p.y);
                    }
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                        for (int e = 0; e < 3; e++)
                        {
                            Vector2 a = w[idx[i + e]], b = w[idx[i + (e + 1) % 3]];
                            if (a.x > b.x) { var c = a; a = b; b = c; }
                            int from = Mathf.Max(0, Mathf.CeilToInt(a.x / Bin - 0.5f)), to = Mathf.Min(n - 1, Mathf.FloorToInt(b.x / Bin - 0.5f));
                            for (int k = from; k <= to; k++)
                                top[k] = Mathf.Max(top[k], Mathf.Lerp(a.y, b.y, Mathf.InverseLerp(a.x, b.x, (k + 0.5f) * Bin)));
                        }
                    if (mat == null) mat = part.sharedMaterial;
                }
                if (mat == null) continue;
                float foot = -s.y * 0.5f;
                float Top(float x) => top[Mathf.Clamp((int)(x / Bin), 0, n - 1)];
                bool masonry = mat.name.Contains("Block") || mat.name.Contains("Brick");
                var g = new Builder(2, WallBreach.StableHash(PathOf(t)));
                Vector3 up = Vector3.up, along = onZ ? Vector3.forward : Vector3.right, across = onZ ? Vector3.right : Vector3.forward;
                Vector3 At(float x, float y, float z) => along * (x - len * 0.5f) + up * y + across * z;
                Quaternion face = onZ ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                float half = thick * 0.5f;
                bool Tall(float y) => y - foot > 1f;
                float crown = s.y * 0.5f;     // the top of the collider
                if (masonry)
                {
                    bool brick = mat.name.Contains("Brick");
                    float unit = brick ? 0.215f : 0.4f, high = brick ? 0.075f : 0.2f;
                    float x = 0f;
                    while (x < len - 0.1f)
                    {
                        float x1 = Mathf.Min(len, x + g.R(0.35f, 1.3f));
                        float lo = 1e9f, hi = -1e9f;
                        for (float u = x; u < x1; u += Bin) { float y = Top(u); if (y < -1e8f) continue; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                        if (hi > lo - 1f && Tall(lo))
                        {
                            // the step of this run: up to its highest point or a course or two over it, now and then lower
                            float level = Mathf.Min(crown, hi + g.R(-0.05f, 0.2f));
                            int course = 0;
                            for (float y = Mathf.Floor((lo - 0.06f) / high) * high; y < level; y += high, course++)
                            {
                                float shift = (course & 1) * unit * 0.5f;
                                // the upper courses stop short: the step is toothed
                                float a = x + (y > lo ? g.R(0f, unit * 0.6f) : 0f), end = x1 - (y > lo ? g.R(0f, unit * 0.6f) : 0f);
                                for (float u = a - shift; u < end; u += unit)
                                {
                                    float u0 = Mathf.Max(a, u), u1 = Mathf.Min(end, u + unit - 0.008f);
                                    if (u1 - u0 < 0.07f) continue;
                                    // buried where the wall already stands higher
                                    if (y + high < Mathf.Min(Top(u0), Top(u1)) - 0.02f) continue;
                                    float proud = g.R(0.004f, 0.016f);
                                    g.Box(0, At((u0 + u1) * 0.5f, y + high * 0.5f, 0f), new Vector3(u1 - u0, high - 0.008f, thick + proud * 2f), face, 0.012f);
                                }
                            }
                            // loose ones lying on the step
                            for (int k = g.rng.Next(3); k > 0; k--)
                                g.Box(0, At(g.R(x, x1), level + high * 0.35f, g.R(-half * 0.5f, half * 0.5f)), new Vector3(unit * g.R(0.45f, 1f), high * 0.8f, half * g.R(0.6f, 1.1f)),
                                    face * Quaternion.Euler(g.R(-8f, 8f), g.R(-35f, 35f), g.R(-14f, 14f)), 0.1f);
                        }
                        x = x1;
                    }
                }
                else
                {
                    // cast concrete: straight breaks, each just over the wave under it, stepping up or down at a corner
                    float x = 0.01f;
                    var line = new float[n + 1];
                    while (x < len - 0.12f)
                    {
                        float end = Mathf.Min(len - 0.01f, x + g.R(0.22f, 1.1f));
                        if (len - 0.01f - end < 0.2f) end = len - 0.01f;
                        float slope = g.rng.Next(3) == 0 ? g.R(-0.45f, 0.45f) : g.R(-0.07f, 0.07f);
                        float at = -1e9f;
                        int k0 = Mathf.Max(0, (int)(x / Bin)), k1 = Mathf.Min(n - 1, (int)((end - 0.001f) / Bin));
                        for (int k = k0; k <= k1; k++)
                            if (top[k] > -1e8f) at = Mathf.Max(at, top[k] - slope * ((k + 0.5f) * Bin - x));
                        if (at > -1e8f)
                        {
                            at += g.R(0f, 0.035f);
                            float depth = half * g.R(1.006f, 1.016f);   // a few millimetres proud: flush, with no ledge to shade
                            // its hidden lower edge runs level, well under the whole wave: an edge that followed it drew it
                            float under = 1e9f;
                            for (int k = k0; k <= k1; k++) if (top[k] > -1e8f) under = Mathf.Min(under, top[k]);
                            under -= 0.12f;
                            // cut into short lengths so the edge can be chipped
                            float u = x, yu = Mathf.Min(crown, at);
                            bool first = true;
                            while (u < end - 0.005f)
                            {
                                float u1 = Mathf.Min(end, u + g.R(0.07f, 0.2f));
                                if (end - u1 < 0.05f) u1 = end;
                                float chip = u1 < end && g.rng.Next(4) == 0 ? g.R(0.015f, 0.06f) : 0f;
                                float y1 = Mathf.Min(crown, at + slope * (u1 - x)) - chip;
                                float low0 = Mathf.Min(under, yu - 0.02f), low1 = Mathf.Min(under, y1 - 0.02f);
                                if (Tall(low0) && Tall(low1) && low0 > -1e8f && low1 > -1e8f)
                                {
                                    float back = g.R(0f, 0.035f);    // the break runs aslant through the wall
                                    Vector3 a0 = At(u, low0, -depth), a1 = At(u1, low1, -depth), b0 = At(u, yu, -depth), b1 = At(u1, y1, -depth);
                                    Vector3 c0 = At(u, low0, depth), c1 = At(u1, low1, depth), d0 = At(u, yu - back, depth), d1 = At(u1, y1 - back, depth);
                                    g.Out(0, a0, b0, b1, -across); g.Out(0, a0, b1, a1, -across);
                                    g.Out(0, c0, d0, d1, across); g.Out(0, c0, d1, c1, across);
                                    g.Out(0, b0, d0, d1, up); g.Out(0, b0, d1, b1, up);
                                    if (first) { g.Out(0, a0, b0, d0, -along); g.Out(0, a0, d0, c0, -along); }
                                    g.Out(0, a1, b1, d1, along); g.Out(0, a1, d1, c1, along);
                                    first = false;
                                }
                                u = u1;
                                yu = y1;
                            }
                            float py = Mathf.Min(crown, at + slope * (end - x) * 0.5f);
                            if (Tall(py))
                            {
                                // a bar out of the break, bent over; a piece lying on the ledge
                                if (g.rng.Next(3) == 0)
                                {
                                    Vector3 r0 = At(g.R(x, end), py - 0.18f, g.R(-half * 0.5f, half * 0.5f));
                                    Vector3 r1 = r0 + up * g.R(0.22f, 0.45f) + along * g.R(-0.1f, 0.1f) + across * g.R(-0.08f, 0.08f);
                                    g.Bar(1, 0.009f, r0, r1, r1 + along * g.R(-0.24f, 0.24f) + up * g.R(-0.12f, 0.08f) + across * g.R(-0.2f, 0.2f));
                                }
                                if (end - x > 0.3f && g.rng.Next(3) == 0)
                                {
                                    var sz = new Vector3(g.R(0.08f, 0.22f), g.R(0.05f, 0.1f), half * g.R(0.7f, 1.3f));
                                    g.Chunk(0, At(g.R(x + 0.1f, end - 0.1f), Mathf.Min(crown - sz.y * 0.5f, py + sz.y * 0.3f), 0f), sz, face * Quaternion.Euler(g.R(-8f, 8f), g.R(-25f, 25f), g.R(-12f, 12f)), sz.y * 0.25f);
                                }
                            }
                        }
                        x = end;
                    }
                }
                if (g.Verts == 0) continue;
                tris += g.Tris;
                var mesh = g.Make("LR2 places crest");
                map.owned.Add(mesh);
                var go = Draw(map.home, "crest", mesh, new[] { mat, map.Steel ?? mat }, true);
                go.transform.SetPositionAndRotation(t.position, t.rotation);
                // gone with its wall (the blast site swaps its walls)
                go.transform.SetParent(t.parent, true);
                map.extra.Add(go);
                walls++;
            }
            map.log.Append($" {walls} wall crests ({tris} triangles);");
        }

        /// <summary>The corners and triangles of the outer walls' meshes. Those that are not readable are asked back from the
        /// card, all at once and without waiting for it: a wait for each stalled the load by a third of a second.</summary>
        private static System.Collections.IEnumerator ReadWalls(Scene_ map)
        {
            const UnityEngine.Rendering.VertexAttribute Pos = UnityEngine.Rendering.VertexAttribute.Position;
            var asked = new System.Collections.Generic.List<(Mesh m, GraphicsBuffer vb, GraphicsBuffer ib, UnityEngine.Rendering.AsyncGPUReadbackRequest v, UnityEngine.Rendering.AsyncGPUReadbackRequest i)>();
            var seen = new System.Collections.Generic.HashSet<Mesh>();
            foreach (var r in map.renderers)
            {
                if (r == null || r.isPartOfStaticBatch || !r.TryGetComponent(out MeshFilter mf)) continue;
                var t = r.transform;
                if (t.parent != null && t.parent.name != "Boundary") t = t.parent;
                if (t.parent == null || t.parent.name != "Boundary" || !t.name.StartsWith("Wall", System.StringComparison.Ordinal)) continue;
                var m = mf.sharedMesh;
                if (m == null || !seen.Add(m)) continue;
                if (m.isReadable) { map.read[m] = (m.vertices, m.triangles); continue; }
                if (m.GetVertexAttributeFormat(Pos) != UnityEngine.Rendering.VertexAttributeFormat.Float32) continue;
                var vb = m.GetVertexBuffer(m.GetVertexAttributeStream(Pos));
                var ib = m.GetIndexBuffer();
                map.buffers.Add(vb);      // the map may go while this waits, and then nothing below runs
                map.buffers.Add(ib);
                asked.Add((m, vb, ib, UnityEngine.Rendering.AsyncGPUReadback.Request(vb), UnityEngine.Rendering.AsyncGPUReadback.Request(ib)));
            }
            try
            {
                foreach (var a in asked)
                {
                    while (!a.v.done || !a.i.done) yield return null;
                    if (a.m == null || a.v.hasError || a.i.hasError) continue;
                    var m = a.m;
                    var raw = a.v.GetData<byte>();
                    var bytes = a.i.GetData<byte>();
                    int stride = a.vb.stride, offset = m.GetVertexAttributeOffset(Pos);
                    var v = new Vector3[m.vertexCount];
                    for (int i = 0; i < v.Length; i++) v[i] = raw.ReinterpretLoad<Vector3>(i * stride + offset);
                    var idx = new System.Collections.Generic.List<int>(a.ib.count);
                    bool wide = m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32;
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var d = m.GetSubMesh(s);
                        for (int i = d.indexStart; i < d.indexStart + d.indexCount; i++)
                            idx.Add(d.baseVertex + (wide ? bytes.ReinterpretLoad<int>(i * 4) : bytes.ReinterpretLoad<ushort>(i * 2)));
                    }
                    map.read[m] = (v, idx.ToArray());
                }
            }
            finally
            {
                foreach (var a in asked) { a.vb?.Dispose(); a.ib?.Dispose(); }
                map.buffers.Clear();
            }
        }
    }
}
