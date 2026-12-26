using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        private const float Bin = 0.1f, Course = 0.1f;

        /// <summary>
        /// The tops of the outer walls ran in smooth waves like sand. A drawn crest goes on them: brickwork ends in steps of whole
        /// courses with loose bricks, cast concrete breaks in narrow jagged teeth with its bars standing out. Only on walls far
        /// above eye height, so nothing is hidden that a player or a bot could see.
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
                if (len < 0.8f || thick > 1f) continue;

                // the top as it is drawn: the highest point of any triangle over each 10 cm of the length, in metres of the wall
                int n = Mathf.CeilToInt(len / Bin);
                var top = new float[n];
                for (int i = 0; i < n; i++) top[i] = -1e9f;
                Material mat = null;
                foreach (var part in t.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!part.enabled || !part.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                    var v = mf.sharedMesh.vertices;
                    var idx = mf.sharedMesh.triangles;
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
                bool Tall(float y) => y - foot > 2.3f;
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
                            float level = hi + g.R(-0.2f, 0.22f);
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
                    // runs of broken concrete: each ends near one height, filling the hollows of the wave, its edge jagged
                    float x = 0.02f, level = 0f, until = 0f;
                    while (x < len - 0.1f)
                    {
                        float w = Mathf.Min(len - x - 0.02f, g.R(0.08f, 0.36f));
                        if (x >= until)
                        {
                            until = x + g.R(0.35f, 1.4f);
                            float lo = 1e9f, hi = -1e9f;
                            for (float u = x; u < Mathf.Min(len, until); u += Bin) { float y = Top(u); if (y < -1e8f) continue; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                            level = hi < lo ? -1e9f : Mathf.Lerp(lo, hi, g.R(0.6f, 1.1f));
                        }
                        float a = Top(x), b = Top(x + w);
                        if (level > -1e8f && a > -1e8f && b > -1e8f && Tall(Mathf.Min(a, b)))
                        {
                            float spike = g.rng.Next(6) == 0 ? g.R(0.14f, 0.36f) : 0f;
                            float ya = Mathf.Max(a, level + g.R(-0.14f, 0.07f) + spike), yb = Mathf.Max(b, level + g.R(-0.14f, 0.07f));
                            float d = half * g.R(0.82f, 1.03f), off = g.R(-1f, 1f) * Mathf.Max(0f, half - d);
                            float da = d * g.R(0.45f, 0.9f), oa = off + g.R(-1f, 1f) * (d - da);
                            Vector3 p0 = At(x, a - 0.16f, off - d), p1 = At(x + w, b - 0.16f, off - d), p2 = At(x + w, b - 0.16f, off + d), p3 = At(x, a - 0.16f, off + d);
                            Vector3 q0 = At(x + g.R(0f, w * 0.3f), ya, oa - da), q1 = At(x + w - g.R(0f, w * 0.3f), yb, oa - da * g.R(0.6f, 1f));
                            Vector3 q2 = At(x + w - g.R(0f, w * 0.3f), yb - g.R(0f, 0.1f), oa + da), q3 = At(x + g.R(0f, w * 0.3f), ya - g.R(0f, 0.1f), oa + da * g.R(0.6f, 1f));
                            void Face(Vector3 i, Vector3 j, Vector3 k, Vector3 l)
                            {
                                if (onZ) { g.Tri(0, i, k, j); g.Tri(0, i, l, k); }
                                else { g.Tri(0, i, j, k); g.Tri(0, i, k, l); }
                            }
                            Face(p0, q0, q1, p1);   // front
                            Face(p2, q2, q3, p3);   // back
                            Face(p3, q3, q0, p0);
                            Face(p1, q1, q2, p2);
                            Face(q0, q3, q2, q1);   // top
                            if (g.rng.Next(6) == 0)
                            {
                                Vector3 r0 = At(x + w * 0.5f, Mathf.Min(ya, yb) - 0.12f, oa);
                                Vector3 r1 = r0 + up * g.R(0.25f, 0.6f) + along * g.R(-0.16f, 0.16f) + across * g.R(-0.12f, 0.12f);
                                g.Bar(1, 0.009f, r0, r1, r1 + along * g.R(-0.22f, 0.22f) + up * g.R(-0.14f, 0.1f) + across * g.R(-0.18f, 0.18f));
                            }
                        }
                        x += w * g.R(0.85f, 1f);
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
    }
}
