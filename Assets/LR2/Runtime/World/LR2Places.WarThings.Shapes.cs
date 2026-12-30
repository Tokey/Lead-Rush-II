using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>The shapes. Points go in as metres of the thing; <see cref="Item.at"/> puts them in the world.</summary>
        private sealed partial class Item
        {
            private static Vector2 Planar(Vector3 p, Vector3 n)
            {
                float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
                return y >= x && y >= z ? new Vector2(p.x, p.z) : x >= z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }

            private int Add(Buf b, Vector3 p, Vector3 n, Vector2 uv, float loose = 0f)
            {
                b.v.Add(at.MultiplyPoint3x4(p));
                // never a normal of no length: one such point is not-a-number on the screen and the bloom spreads it in black blocks
                Vector3 turned = at.MultiplyVector(n).normalized;
                b.n.Add(turned.sqrMagnitude > 0.5f ? turned : Vector3.up);
                b.uv.Add(uv);
                b.loose.Add(loose);
                return b.v.Count - 1;
            }

            public void Tri(M m, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                var buf = Of(m);
                int i = Add(buf, a, n, Planar(a, n)), j = Add(buf, b, n, Planar(b, n)), k = Add(buf, c, n, Planar(c, n));
                buf.t.Add(i); buf.t.Add(j); buf.t.Add(k);
            }

            public void Quad(M m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(m, a, b, c); Tri(m, a, c, d); }

            private void Out(M m, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) Tri(m, a, c, b); else Tri(m, a, b, c);
            }

            /// <summary>A box with its edges cut off: the cut catches the light as a real edge does.</summary>
            public void Box(M m, Vector3 c, Vector3 size, Quaternion q, float bevel = 0.012f)
            {
                Vector3 h = size * 0.5f;
                float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.8f);
                // three points at each corner, one on each of its faces
                Vector3 P(int corner, int axis)
                {
                    var s = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    var l = new Vector3(s.x * (h.x - (axis == 0 ? 0f : b)), s.y * (h.y - (axis == 1 ? 0f : b)), s.z * (h.z - (axis == 2 ? 0f : b)));
                    return c + q * l;
                }
                for (int axis = 0; axis < 3; axis++)
                {
                    int u = 1 << (axis + 1) % 3, v = 1 << (axis + 2) % 3;
                    for (int end = 0; end < 2; end++)
                    {
                        int o = end << axis;
                        Vector3 way = Vector3.zero; way[axis] = end == 0 ? -1f : 1f; way = q * way;
                        Out(m, P(o, axis), P(o | u, axis), P(o | u | v, axis), way);
                        Out(m, P(o, axis), P(o | u | v, axis), P(o | v, axis), way);
                    }
                    // the four edges that run along this axis
                    int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3, along = 1 << axis;
                    for (int k = 0; k < 4; k++)
                    {
                        int o = ((k & 1) << a1) | ((k >> 1) << a2);
                        Vector3 way = Vector3.zero; way[a1] = (k & 1) == 0 ? -1f : 1f; way[a2] = (k >> 1) == 0 ? -1f : 1f; way = q * way;
                        Out(m, P(o, a1), P(o | along, a1), P(o | along, a2), way);
                        Out(m, P(o, a1), P(o | along, a2), P(o, a2), way);
                    }
                }
                for (int i = 0; i < 8; i++)
                {
                    var way = q * new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    Out(m, P(i, 0), P(i, 1), P(i, 2), way);
                }
            }

            /// <summary>A round bar or pipe through the points, smooth, its radius from r0 to r1, ends closed.</summary>
            public void Tube(M m, IList<Vector3> p, float r0, float r1, int sides = 5, bool caps = true)
            {
                var buf = Of(m);
                int n = p.Count, first = buf.v.Count;
                Vector3 side = Vector3.zero;
                float run = 0f;
                for (int s = 0; s < n; s++)
                {
                    Vector3 dir = (p[Mathf.Min(n - 1, s + 1)] - p[Mathf.Max(0, s - 1)]).normalized;
                    if (s == 0) side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                    else side = Vector3.ProjectOnPlane(side, dir).normalized;
                    Vector3 up = Vector3.Cross(side, dir);
                    float r = Mathf.Lerp(r0, r1, s / (float)(n - 1));
                    if (s > 0) run += (p[s] - p[s - 1]).magnitude;
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = i * Mathf.PI * 2f / sides;
                        Vector3 o = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                        // the grain of the wood runs along the picture, and along a pole
                        float round = i / (float)sides * r * 6.28f;
                        Add(buf, p[s] + o * r, o, m == M.Wood ? new Vector2(run, round) : new Vector2(round, run));
                    }
                }
                for (int s = 0; s + 1 < n; s++)
                    for (int i = 0; i < sides; i++)
                    {
                        int a = first + s * (sides + 1) + i, b = a + 1, c = a + sides + 1, d = c + 1;
                        buf.t.Add(a); buf.t.Add(b); buf.t.Add(c); buf.t.Add(b); buf.t.Add(d); buf.t.Add(c);
                    }
                if (!caps) return;
                for (int end = 0; end < 2; end++)
                {
                    Vector3 mid = p[end == 0 ? 0 : n - 1], way = (mid - p[end == 0 ? 1 : n - 2]).normalized;
                    int centre = Add(buf, mid, way, Vector2.zero);
                    int row = first + (end == 0 ? 0 : (n - 1) * (sides + 1));
                    for (int i = 0; i < sides; i++)
                    {
                        int a = Add(buf, at.inverse.MultiplyPoint3x4(buf.v[row + i]), way, Vector2.right);
                        int b = Add(buf, at.inverse.MultiplyPoint3x4(buf.v[row + i + 1]), way, Vector2.up);
                        buf.t.Add(centre);
                        if (end == 0) { buf.t.Add(a); buf.t.Add(b); } else { buf.t.Add(b); buf.t.Add(a); }
                    }
                }
            }

            public void Rod(M m, Vector3 a, Vector3 b, float r, int sides = 6) => Tube(m, new[] { a, b }, r, r, sides);

            /// <summary>A turned body round the y of <paramref name="q"/>: profile points are (radius, height), from low to high on
            /// the outside.</summary>
            public void Turned(M m, Vector3 c, Quaternion q, int sides, params Vector2[] profile)
            {
                var buf = Of(m);
                // one length round for every ring: with each ring its own the picture was wound into a spiral on discs
                float wide = 0f, run = 0f;
                foreach (var p in profile) wide = Mathf.Max(wide, p.x);
                for (int s = 0; s + 1 < profile.Length; s++)
                {
                    Vector2 a = profile[s], b = profile[s + 1], d = b - a;
                    var nn = new Vector2(d.y, -d.x).normalized;      // each band of its own, so that rims stay sharp
                    int first = buf.v.Count;
                    for (int i = 0; i <= sides; i++)
                    {
                        float ang = i * Mathf.PI * 2f / sides, cx = Mathf.Cos(ang), cz = Mathf.Sin(ang);
                        Vector3 nrm = q * new Vector3(cx * nn.x, nn.y, cz * nn.x);
                        Add(buf, c + q * new Vector3(cx * a.x, a.y, cz * a.x), nrm, new Vector2(ang * wide, run));
                        Add(buf, c + q * new Vector3(cx * b.x, b.y, cz * b.x), nrm, new Vector2(ang * wide, run + d.magnitude));
                    }
                    run += d.magnitude;
                    for (int i = 0; i < sides; i++)
                    {
                        int k = first + i * 2;
                        buf.t.Add(k); buf.t.Add(k + 1); buf.t.Add(k + 2); buf.t.Add(k + 2); buf.t.Add(k + 1); buf.t.Add(k + 3);
                    }
                }
            }

            /// <summary>A surface over (u, v) in 0..1, smooth. <paramref name="loose"/>: cloth, how far each point moves. Seen from both
            /// sides where the material does not do that itself.</summary>
            public void Sheet(M m, int nu, int nv, System.Func<float, float, Vector3> f, Vector2 uvSize, System.Func<float, float, float> loose = null, bool back = false)
            {
                var buf = Of(m);
                // every point worked out once; its normal from its neighbours
                int row = nu + 1;
                var p = new Vector3[row * (nv + 1)];
                var n = new Vector3[p.Length];
                for (int j = 0; j <= nv; j++)
                    for (int i = 0; i <= nu; i++) p[j * row + i] = f(i / (float)nu, j / (float)nv);
                for (int j = 0; j <= nv; j++)
                {
                    bool closed = (p[j * row] - p[j * row + nu]).sqrMagnitude < 1e-7f;      // round: the two ends are one
                    for (int i = 0; i <= nu; i++)
                    {
                        int right = i < nu ? i + 1 : closed ? 1 : nu, left = i > 0 ? i - 1 : closed ? nu - 1 : 0;
                        Vector3 du = p[j * row + right] - p[j * row + left], dv = p[Mathf.Min(nv, j + 1) * row + i] - p[Mathf.Max(0, j - 1) * row + i];
                        Vector3 way = Vector3.Cross(du, dv);
                        n[j * row + i] = way.sqrMagnitude > 1e-12f ? way / way.magnitude : Vector3.zero;
                    }
                }
                // a pole, where a whole row is one point: the mean of the row beside it
                for (int j = 0; j <= nv; j += Mathf.Max(1, nv))
                {
                    int by = j == 0 ? Mathf.Min(1, nv) : Mathf.Max(0, nv - 1);
                    Vector3 mean = Vector3.zero;
                    for (int i = 0; i <= nu; i++) mean += n[by * row + i];
                    mean = mean.sqrMagnitude > 1e-8f ? mean / mean.magnitude : Vector3.up;
                    for (int i = 0; i <= nu; i++) if (n[j * row + i] == Vector3.zero) n[j * row + i] = mean;
                }
                for (int pass = 0; pass < (back ? 2 : 1); pass++)
                {
                    int first = buf.v.Count;
                    for (int j = 0; j <= nv; j++)
                        for (int i = 0; i <= nu; i++)
                        {
                            float u = i / (float)nu, v = j / (float)nv;
                            Vector3 nn = n[j * row + i];
                            Add(buf, p[j * row + i], pass == 1 ? -nn : nn, new Vector2(u * uvSize.x, v * uvSize.y), loose != null ? loose(u, v) : 0f);
                        }
                    for (int j = 0; j < nv; j++)
                        for (int i = 0; i < nu; i++)
                        {
                            int a = first + j * row + i, b = a + 1, c = a + row, d = c + 1;
                            if (pass == 0) { buf.t.Add(a); buf.t.Add(b); buf.t.Add(c); buf.t.Add(b); buf.t.Add(d); buf.t.Add(c); }
                            else { buf.t.Add(a); buf.t.Add(c); buf.t.Add(b); buf.t.Add(b); buf.t.Add(c); buf.t.Add(d); }
                        }
                }
            }

            /// <summary>A plate of steel with a side profile (x, y), from z = -wide/2 to wide/2, narrower on top by
            /// <paramref name="taper"/> a side, its long edges cut.</summary>
            public void Hull(M m, Vector2[] side, float wide, float taper, float bevel)
            {
                int n = side.Length;
                float top = -1e9f, low = 1e9f;
                Vector2 mid = Vector2.zero;
                foreach (var s in side) { top = Mathf.Max(top, s.y); low = Mathf.Min(low, s.y); mid += s / n; }
                Vector3 P(int i, float z, float inset)
                {
                    Vector2 s = side[i] + (mid - side[i]).normalized * inset;
                    float half = wide * 0.5f - taper * Mathf.InverseLerp(low, top, s.y);
                    return new Vector3(s.x, s.y, z * (half - (inset > 0f ? 0f : bevel)));
                }
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector2 e = side[j] - side[i];
                    var way = new Vector2(e.y, -e.x);
                    if (Vector2.Dot(way, (side[i] + side[j]) * 0.5f - mid) < 0f) way = -way;
                    Vector3 o = new Vector3(way.x, way.y, 0f).normalized;
                    Out(m, P(i, -1f, 0f), P(j, -1f, 0f), P(j, 1f, 0f), o);
                    Out(m, P(i, -1f, 0f), P(j, 1f, 0f), P(i, 1f, 0f), o);
                    foreach (float z in new[] { -1f, 1f })
                    {
                        Vector3 sideway = new Vector3(o.x, o.y, z).normalized;
                        Out(m, P(i, z, 0f), P(j, z, 0f), P(j, z, bevel), sideway);
                        Out(m, P(i, z, 0f), P(j, z, bevel), P(i, z, bevel), sideway);
                        Out(m, new Vector3(mid.x, mid.y, z * (wide * 0.5f - taper * 0.5f)), P(i, z, bevel), P(j, z, bevel), new Vector3(0f, 0f, z));
                    }
                }
            }

            /// <summary>A broken lump.</summary>
            public void Lump(M m, Vector3 c, Vector3 size, System.Random r)
            {
                float t = 1.618f;
                Vector3[] ico =
                {
                    new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t),
                    new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
                };
                int[] f = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
                var p = new Vector3[12];
                for (int i = 0; i < 12; i++) p[i] = c + Vector3.Scale(ico[i].normalized * (0.6f + 0.55f * (float)r.NextDouble()), size * 0.5f);
                for (int i = 0; i < f.Length; i += 3) Out(m, p[f[i]], p[f[i + 1]], p[f[i + 2]], (p[f[i]] + p[f[i + 1]] + p[f[i + 2]]) / 3f - c);
            }

            /// <summary>A stone broken as rock breaks, one of a dozen shapes (<see cref="CutStones"/>).</summary>
            public void Cut(M m, Vector3 c, Vector3 size, Quaternion q, int which)
            {
                var one = (Mathf.Max(size.x, size.z) < 0.45f ? SmallStones : CutStones)[which % CutStones.Length];
                for (int i = 0; i < one.Length; i += 3)
                    Tri(m, c + q * Vector3.Scale(one[i], size), c + q * Vector3.Scale(one[i + 1], size), c + q * Vector3.Scale(one[i + 2], size));
            }

            /// <summary>A flat piece of one colour of the matte material.</summary>
            public void Paint(Swatch s, System.Action shape)
            {
                var b = Of(M.Paints);
                int from = b.uv.Count;
                shape();
                // there and back inside the colour's own strip: its dirt is seen, and no streak is drawn out
                for (int i = from; i < b.uv.Count; i++) b.uv[i] = new Vector2(((int)s + 0.15f + 0.7f * Mathf.PingPong(b.uv[i].x * 3f, 1f)) / 16f, b.uv[i].y * 2f);
            }
        }
    }
}
