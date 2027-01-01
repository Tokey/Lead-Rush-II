using Unity.Collections;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        private const float Bin = 0.1f, Course = 0.1f;

        /// <summary>The top of every outer wall as its crest leaves it, metres above the wall's middle, one value for each
        /// 10 cm along it: a wall turned into cells keeps this line (CellWall, drawing only).</summary>
        internal static readonly System.Collections.Generic.Dictionary<Transform, float[]> DrawnTops = new System.Collections.Generic.Dictionary<Transform, float[]>();

        /// <summary>
        /// The tops of the outer walls ran in smooth waves like sand. A drawn crest fills the waves: brickwork ends in steps of
        /// whole courses with loose bricks, cast concrete in straight breaks with corners, steps and chipped edges, its bars bent
        /// over. It never rises over the wall's box (the collider) by more than loose pieces do, so what is drawn stops a round
        /// where the box does, and nothing is hidden that could be seen or shot before.
        /// </summary>
        private static void BuildTops(Scene_ map)
        {
            int walls = 0, tris = 0;
            Material mortar = null;
            DrawnTops.Clear();
            var seen = new System.Collections.Generic.HashSet<Transform>();
            bool angled = Part("-lr2SquareBreaks");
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
                var faces = new System.Collections.Generic.List<float>();     // how far the drawn faces stand from the middle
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
                        float side = Mathf.Abs(onZ ? p.x : p.z);
                        if (side > thick * 0.25f) faces.Add(side);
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
                var g = new Builder(3, WallBreach.StableHash(PathOf(t)));
                Vector3 up = Vector3.up, along = onZ ? Vector3.forward : Vector3.right, across = onZ ? Vector3.right : Vector3.forward;
                Vector3 At(float x, float y, float z) => along * (x - len * 0.5f) + up * y + across * z;
                Quaternion face = onZ ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                float half = thick * 0.5f;
                // the wall as drawn is often thinner than its box: the crest is flush with what is drawn, else its lower edge is a ledge
                faces.Sort();
                if (faces.Count > 0) half = Mathf.Clamp(faces[faces.Count / 2], half * 0.6f, half);
                bool Tall(float y) => y - foot > 1f;
                float crown = s.y * 0.5f;     // the top of the collider

                // the line of the top: long runs that still stand to the full height, and between them a few deep bites with
                // slanting, broken sides, no two alike
                var xs = new System.Collections.Generic.List<float> { 0f };
                var ys = new System.Collections.Generic.List<float> { crown - g.R(0f, 0.03f) };
                var bites = new System.Collections.Generic.List<Vector2>();
                void Point(float px, float py) { if (px > xs[xs.Count - 1] + 0.001f) { xs.Add(Mathf.Min(len, px)); ys.Add(Mathf.Min(crown, py)); } }
                for (float x = g.R(0.2f, Mathf.Min(3f, len)); x < len - 0.5f;)
                {
                    float wide = Mathf.Min(len - x - 0.1f, g.R(0.45f, 1.7f)), deep = g.R(0.18f, 0.42f), stand = crown - g.R(0f, 0.045f);
                    Point(x, stand);
                    float low = g.R(0.15f, 0.85f);      // where the bite is deepest: one side steep, the other long
                    Point(x + wide * low * g.R(0.15f, 0.55f), stand - deep * g.R(0.45f, 0.8f));
                    Point(x + wide * low, stand - deep);
                    Point(x + wide * Mathf.Lerp(low, 1f, g.R(0.2f, 0.45f)), stand - deep * g.R(0.55f, 0.95f));
                    Point(x + wide * Mathf.Lerp(low, 1f, g.R(0.6f, 0.85f)), stand - deep * g.R(0.12f, 0.5f));
                    Point(x + wide, stand - g.R(0f, 0.04f));
                    bites.Add(new Vector2(x, x + wide));
                    x += wide + g.R(1.6f, 5f);
                }
                Point(len, crown - g.R(0f, 0.03f));
                // no side of a bite stands sheer: it runs out over at least as far as it drops
                if (angled)
                {
                    const float Slope = 1f;
                    for (int i = 1; i < xs.Count; i++) ys[i] = Mathf.Max(ys[i], ys[i - 1] - Slope * (xs[i] - xs[i - 1]));
                    for (int i = xs.Count - 2; i >= 0; i--) ys[i] = Mathf.Max(ys[i], ys[i + 1] - Slope * (xs[i + 1] - xs[i]));
                }
                float Line(float x)
                {
                    int i = 1;
                    while (i < xs.Count - 1 && x > xs[i]) i++;
                    return Mathf.Lerp(ys[i - 1], ys[i], Mathf.InverseLerp(xs[i - 1], xs[i], x));
                }
                float deepest = masonry ? 2.3f : 1.1f;
                // the lowest the drawn wall gets near here; nothing is filled where a real hole has been made
                float Under(float from, float to)
                {
                    float lo = 1e9f;
                    for (float u = from; u < to; u += Bin) { float y = Top(u); if (y > -1e8f) lo = Mathf.Min(lo, y); }
                    return lo < 1e8f && Tall(lo) && crown - lo < deepest ? lo - 0.12f : float.NaN;
                }

                // the slab up to that line, in short lengths so that the edge can be chipped
                void Broken(int sub, float depth, float drop, float rough, float span)
                {
                    float u = 0.01f, under = float.NaN, next = 0f, yu = Line(0f) - drop;
                    bool open = true;
                    while (u < len - 0.015f)
                    {
                        float u1 = Mathf.Min(len - 0.01f, u + g.R(0.06f, 0.18f));
                        if (len - 0.01f - u1 < 0.05f) u1 = len - 0.01f;
                        // a corner of the line is a corner of the slab: a straight piece across the foot of a bite stood over
                        // the cut bricks as a grey wedge
                        if (angled) foreach (float corner in xs) if (corner > u + 0.01f && corner < u1) { u1 = corner; break; }
                        // its hidden lower edge runs level for a stretch: an edge that followed the wave drew it
                        if (u >= next) { next = u + span; under = Under(u, Mathf.Min(len, u + span + 0.2f)); open = true; }
                        bool bitten = Line((u + u1) * 0.5f) < crown - 0.07f;
                        float chip = bitten ? g.R(-rough, rough) : g.rng.Next(9) == 0 ? g.R(0.01f, rough) : 0f;
                        if (angled) chip = Mathf.Abs(chip);
                        float y1 = Mathf.Min(crown, Line(u1) - drop - (u1 < len - 0.02f ? chip : 0f));
                        if (!float.IsNaN(under))
                        {
                            float low = Mathf.Min(under, Mathf.Min(yu, y1) - 0.02f), back = bitten ? g.R(0f, 0.06f) : g.R(0f, 0.008f);   // the break runs aslant
                            Vector3 a0 = At(u, low, -depth), a1 = At(u1, low, -depth), b0 = At(u, yu, -depth), b1 = At(u1, y1, -depth);
                            Vector3 c0 = At(u, low, depth), c1 = At(u1, low, depth), d0 = At(u, yu - back, depth), d1 = At(u1, y1 - back, depth);
                            g.Out(sub, a0, b0, b1, -across); g.Out(sub, a0, b1, a1, -across);
                            g.Out(sub, c0, d0, d1, across); g.Out(sub, c0, d1, c1, across);
                            g.Out(sub, b0, d0, d1, up); g.Out(sub, b0, d1, b1, up);
                            if (open) { g.Out(sub, a0, b0, d0, -along); g.Out(sub, a0, d0, c0, -along); }
                            if (u1 >= next || u1 >= len - 0.02f) { g.Out(sub, a1, b1, d1, along); g.Out(sub, a1, d1, c1, along); }
                            open = false;
                        }
                        u = u1;
                        yu = y1;
                    }
                }

                if (masonry)
                {
                    bool brick = mat.name.Contains("Brick");
                    float unit = brick ? 0.215f : 0.4f, high = brick ? 0.075f : 0.2f;
                    float proud = half + 0.006f;
                    // the mortar and core of the wall fill up to the slanting line, so the break is no staircase of black holes
                    if (angled) Broken(2, half - 0.022f, 0.01f, 0.016f, 0.3f);      // set in behind the cut bricks, up to the break: no lower, or rounds stop in clear air
                    else Broken(2, half - 0.012f, 0f, 0.075f, 0.3f);
                    // A brick the break runs through is broken off aslant along it, so the courses do not end as a staircase.
                    // Its profile is the brick cut by the line (ragged), its broken faces are the core's material.
                    void Cut(float u0, float u1, float y, float tall)
                    {
                        const int Parts = 3;
                        var tops = new float[Parts + 1];
                        int standing = 0;
                        for (int i = 0; i <= Parts; i++)
                        {
                            float ragged = i == 0 || i == Parts ? g.R(-0.018f, 0.018f) : g.R(-0.035f, 0.03f);
                            tops[i] = Mathf.Min(Mathf.Min(y + tall, crown), Line(Mathf.Lerp(u0, u1, i / (float)Parts)) + ragged);
                            if (tops[i] > y + 0.012f) standing++;
                        }
                        if (standing == 0) return;
                        float zf = -proud + g.R(0f, 0.007f), zb = proud - g.R(0f, 0.007f);
                        for (int i = 0; i < Parts; i++)
                        {
                            float a = Mathf.Lerp(u0, u1, i / (float)Parts), c = Mathf.Lerp(u0, u1, (i + 1f) / Parts), ya = tops[i], yc = tops[i + 1];
                            if (ya <= y + 0.012f && yc <= y + 0.012f) continue;
                            // where the break leaves the brick through its bed, the piece ends in a point
                            if (ya <= y) { a = Mathf.Lerp(a, c, Mathf.InverseLerp(ya, yc, y)); ya = y; }
                            if (yc <= y) { c = Mathf.Lerp(a, c, Mathf.InverseLerp(ya, yc, y)); yc = y; }
                            ya = Mathf.Max(ya, y + 0.002f); yc = Mathf.Max(yc, y + 0.002f);
                            float dip = g.R(0f, 0.03f);      // the break runs aslant through the wall too
                            float ya2 = Mathf.Max(y + 0.002f, ya - dip), yc2 = Mathf.Max(y + 0.002f, yc - dip);
                            Vector3 f0 = At(a, y, zf), f1 = At(c, y, zf), f2 = At(c, yc, zf), f3 = At(a, ya, zf);
                            Vector3 k0 = At(a, y, zb), k1 = At(c, y, zb), k2 = At(c, yc2, zb), k3 = At(a, ya2, zb);
                            g.Out(0, f0, f1, f2, -across); g.Out(0, f0, f2, f3, -across);
                            g.Out(0, k0, k1, k2, across); g.Out(0, k0, k2, k3, across);
                            g.Out(2, f3, f2, k2, up); g.Out(2, f3, k2, k3, up);
                            g.Out(0, f0, k0, k1, -up); g.Out(0, f0, k1, f1, -up);
                            g.Out(2, f0, f3, k3, -along); g.Out(2, f0, k3, k0, -along);
                            g.Out(2, f1, f2, k2, along); g.Out(2, f1, k2, k1, along);
                        }
                    }
                    int course = 0;
                    // courses counted down from the top, so an intact run ends flush with the collider
                    for (float y = crown - high; y > crown - 1.9f; y -= high, course++)
                        for (float u = -(course & 1) * unit * 0.5f; u < len - 0.05f;)
                        {
                            float u0 = Mathf.Max(0f, u), u1 = Mathf.Min(len, u + unit * g.R(0.82f, 1.12f));
                            u = u1 + (angled ? g.R(0.005f, 0.019f) : 0.008f);
                            if (u1 - u0 < 0.07f) continue;
                            float mid = (u0 + u1) * 0.5f, line = Line(mid), lo = Under(u0, u1);
                            // a course that reaches above the drawn wall is laid (angled): left out, the core showed over the wall as a grey wedge
                            if (float.IsNaN(lo) || y < (angled ? Mathf.Min(lo - 0.05f, lo + 0.1f - high) : lo - 0.05f)) continue;
                            // buried where the wall already stands higher
                            if (y + high < Mathf.Min(Top(u0), Top(u1)) - 0.02f) continue;
                            if (angled)
                            {
                                float l0 = Line(u0), l1 = Line(u1), low = Mathf.Min(l0, Mathf.Min(l1, line));
                                if (y > Mathf.Max(l0, Mathf.Max(l1, line)) - 0.015f) continue;
                                float bed = y + g.R(-0.004f, 0.004f), tall = high - g.R(0.005f, 0.015f);      // mortar of no one thickness
                                if (bed + tall < low - 0.01f) g.Box(0, At(mid, bed + tall * 0.5f, g.R(-0.006f, 0.006f)), new Vector3(u1 - u0, tall, proud * 2f), face, 0.02f);
                                else Cut(u0, u1, bed, tall);      // none left out: the core showed there as a grey wedge
                                continue;
                            }
                            if (y + high * 0.5f > line + g.R(-0.04f, 0.05f)) continue;
                            if (y + high * 1.6f > line)
                            {
                                if (g.rng.Next(9) == 0) continue;     // one gone here and there
                                float left = Line(u0), right = Line(u1);
                                // at a break the last one is often a half, or has worked loose and tipped with the slope
                                if (Mathf.Abs(right - left) > 0.05f)
                                {
                                    float w = (u1 - u0) * g.R(0.4f, 0.75f), x = left > right ? u0 + w * 0.5f : u1 - w * 0.5f;
                                    float tip = Mathf.Clamp(Mathf.Atan2(right - left, u1 - u0) * Mathf.Rad2Deg * g.R(0.2f, 0.8f), -28f, 28f);
                                    g.Box(0, At(x, y + high * 0.5f, g.R(-0.02f, 0.02f)), new Vector3(w, high - 0.012f, proud * 2f),
                                        face * Quaternion.Euler(0f, g.R(-5f, 5f), tip), 0.07f);
                                    // and the stump of the next one up, broken off
                                    if (g.rng.Next(2) == 0)
                                    {
                                        float w2 = w * g.R(0.3f, 0.6f), x2 = left > right ? u0 + w2 * 0.5f : u1 - w2 * 0.5f;
                                        float y2 = Mathf.Min(crown - high * 0.4f, y + high * 1.3f);
                                        if (y2 - high * 0.3f < Line(x2)) g.Chunk(0, At(x2, y2, 0f), new Vector3(w2, high * 0.75f, proud * 1.7f), face * Quaternion.Euler(0f, 0f, tip), high * 0.2f);
                                    }
                                    continue;
                                }
                            }
                            g.Box(0, At(mid, y + high * 0.5f, g.R(-0.006f, 0.006f)), new Vector3(u1 - u0, high - 0.008f, proud * 2f), face, 0.016f);
                        }
                    // the core laid open along the break: stones and lumps of mortar standing in it
                    if (angled)
                        foreach (var bite in bites)
                            for (float x = bite.x; x < bite.y; x += g.R(0.07f, 0.16f))
                            {
                                if (float.IsNaN(Under(x, x + Bin))) continue;
                                float s1 = g.R(0.025f, 0.065f), y1 = Mathf.Min(crown - s1, Mathf.Max(Top(x), Line(x) - 0.035f) - s1 * g.R(0f, 0.3f));
                                g.Chunk(g.rng.Next(4) == 0 ? 0 : 2, At(x, y1, g.R(-1f, 1f) * (half - s1)), new Vector3(s1 * g.R(1f, 1.8f), s1, s1 * g.R(0.8f, 1.5f)),
                                    face * Quaternion.Euler(g.R(-35f, 35f), g.R(0f, 180f), g.R(-35f, 35f)), s1 * 0.3f);
                            }
                    // what fell back into the bites and lies on their ledges
                    foreach (var bite in bites)
                        for (int k = g.rng.Next(3, 8); k > 0; k--)
                        {
                            float x = g.R(bite.x, bite.y);
                            if (angled)
                            {
                                // lying on the slope within the wall's thickness: turned far round, a corner stuck out of the face and
                                // hung there, black from below
                                var size = new Vector3(unit * g.R(0.22f, 0.5f), high * g.R(0.45f, 0.75f), half * g.R(0.5f, 1f));
                                float yaw = g.R(-10f, 10f), l = x - size.x * 0.5f, e = x + size.x * 0.5f;
                                float yl = Mathf.Max(Top(l), Line(l)), yr = Mathf.Max(Top(e), Line(e));
                                float reach = 0.5f * (size.x * Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)) + size.z * Mathf.Cos(yaw * Mathf.Deg2Rad));
                                float room = Mathf.Max(0f, half - reach - 0.012f);
                                // half sunk, and none across the foot of a V, where its dark underside hung in the air
                                float ym = Mathf.Max(Top(x), Line(x));
                                if (!float.IsNaN(Under(l, e)) && (yl + yr) * 0.5f - ym < 0.03f)
                                    g.Box(0, At(x, Mathf.Min(crown - size.y * 0.5f, Mathf.Min((yl + yr) * 0.5f, ym) + size.y * 0.15f), g.R(-room, room)), size,
                                        face * Quaternion.Euler(0f, yaw, Mathf.Atan2(yr - yl, e - l) * Mathf.Rad2Deg), 0.1f);
                                continue;
                            }
                            if (!float.IsNaN(Under(x, x + Bin)))
                                g.Box(0, At(x, Mathf.Min(crown - 0.05f, Mathf.Max(Top(x), Line(x))) + high * 0.12f, g.R(-half * 0.6f, half * 0.6f)),
                                    new Vector3(unit * g.R(0.22f, 0.8f), high * g.R(0.45f, 0.75f), half * g.R(0.5f, 1f)),
                                    face * Quaternion.Euler(g.R(-14f, 14f), g.R(-40f, 40f), g.R(-36f, 36f)), 0.18f);
                        }
                }
                else
                {
                    Broken(0, half + 0.003f, 0f, 0.035f, 2f);     // cast concrete: a few millimetres proud, flush, with no ledge to shade
                    // bars out of the breaks, bent over; a piece lying in one
                    foreach (var bite in bites)
                    {
                        float x = g.R(bite.x, bite.y), py = Mathf.Max(Top(x), Line(x));
                        if (float.IsNaN(Under(x, x + Bin))) continue;
                        for (int k = g.rng.Next(3); k > 0; k--)
                        {
                            Vector3 r0 = At(g.R(bite.x, bite.y), py - 0.14f, g.R(-half * 0.5f, half * 0.5f));
                            Vector3 r1 = r0 + up * g.R(0.22f, 0.45f) + along * g.R(-0.12f, 0.12f) + across * g.R(-0.08f, 0.08f);
                            g.Bar(1, 0.009f, r0, r1, r1 + along * g.R(-0.24f, 0.24f) + up * g.R(-0.12f, 0.08f) + across * g.R(-0.2f, 0.2f));
                        }
                        var sz = new Vector3(g.R(0.1f, 0.24f), g.R(0.06f, 0.11f), half * g.R(0.7f, 1.3f));
                        g.Chunk(0, At(x, py + sz.y * 0.25f, 0f), sz, face * Quaternion.Euler(g.R(-10f, 10f), g.R(-25f, 25f), g.R(-28f, 28f)), sz.y * 0.28f);
                    }
                }
                if (g.Verts == 0) continue;
                var drawn = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float line = Line((i + 0.5f) * Bin);
                    drawn[i] = top[i] < -1e8f ? line : Mathf.Max(top[i], float.IsNaN(Under(i * Bin, (i + 1) * Bin)) ? top[i] : line);
                }
                DrawnTops[t] = drawn;
                tris += g.Tris;
                var mesh = g.Make("LR2 places crest");
                map.owned.Add(mesh);
                if (mortar == null && map.Concrete != null) mortar = map.Tinted(map.Concrete, new Color(0.82f, 0.77f, 0.7f), 0.05f);
                var go = Draw(map.home, "crest", mesh, new[] { mat, map.Steel ?? mat, mortar ?? mat }, true);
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
