using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22: a wall of some thickness laid over a grid of cells (a round shaft, a flat roof), from which any cells may be missing.
    /// The missing cells leave ragged edges: the corners of the grid are moved a little, in the same way for every mesh made from the
    /// same grid, so that broken pieces fit each other. Numbers only, no scene objects: <see cref="ToMesh"/> makes the mesh.
    /// Part 0 is the skin (both faces, or the outer one only), part 1 the inside of the wall.
    /// </summary>
    internal sealed class LR2ShellMesh
    {
        public struct Node { public Vector3 outer, inner, normal; public Vector2 uv; }
        /// <summary>The grid corner (i, j); i runs to nu, j to nv.</summary>
        public delegate Node NodeAt(int i, int j);

        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector4> T = new List<Vector4>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<int> Skin = new List<int>(), Core = new List<int>();

        // the frame the mesh is written in
        private Vector3 _o, _x = Vector3.right, _y = Vector3.up, _z = Vector3.forward;

        public void Frame(Vector3 origin, Vector3 x, Vector3 y, Vector3 z) { _o = origin; _x = x; _y = y; _z = z; }

        private Vector3 P(Vector3 p) { p -= _o; return new Vector3(Vector3.Dot(p, _x), Vector3.Dot(p, _y), Vector3.Dot(p, _z)); }
        private Vector3 D(Vector3 d) => new Vector3(Vector3.Dot(d, _x), Vector3.Dot(d, _y), Vector3.Dot(d, _z));

        /// <summary>The cells for which <paramref name="there"/> holds. <paramref name="round"/>: column nu is column 0 again.
        /// <paramref name="innerSkin"/>: the inner face is drawn with the skin too.</summary>
        public void Add(int nu, int nv, bool round, Func<int, int, bool> there, NodeAt node, bool innerSkin)
        {
            var nodes = new Node[(nu + 1) * (nv + 1)];
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++) nodes[j * (nu + 1) + i] = node(i, j);
            bool Has(int i, int j)
            {
                if (j < 0 || j >= nv) return false;
                if (round) i = (i + nu) % nu;
                return i >= 0 && i < nu && there(i, j);
            }
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    if (!there(i, j)) continue;
                    Node a = nodes[j * (nu + 1) + i], b = nodes[j * (nu + 1) + i + 1], c = nodes[(j + 1) * (nu + 1) + i + 1], d = nodes[(j + 1) * (nu + 1) + i];
                    Face(Skin, a.outer, b.outer, c.outer, d.outer, a.normal, b.normal, c.normal, d.normal, a.uv, b.uv, c.uv, d.uv);
                    Face(innerSkin ? Skin : Core, a.inner, b.inner, c.inner, d.inner, -a.normal, -b.normal, -c.normal, -d.normal, a.uv, b.uv, c.uv, d.uv);
                    Vector3 mid = (a.outer + b.outer + c.outer + d.outer + a.inner + b.inner + c.inner + d.inner) * 0.125f;
                    if (!Has(i, j - 1)) Edge(a, b, mid);
                    if (!Has(i, j + 1)) Edge(d, c, mid);
                    if (!Has(i - 1, j)) Edge(a, d, mid);
                    if (!Has(i + 1, j)) Edge(b, c, mid);
                }
        }

        /// <summary>A flat ring round the y axis: a band, or the wider rim at a chimney's top.</summary>
        public void Ring(Vector3 centre, float inner, float outer, float height, int sides, Func<float, float> wave, List<int> into)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 lo = centre - Vector3.up * height * 0.5f, hi = centre + Vector3.up * height * 0.5f;
                Vector3 h0 = hi + Vector3.up * wave(a0), h1 = hi + Vector3.up * wave(i + 1 == sides ? 0f : a1);
                float u0 = a0 * outer, u1 = a1 * outer;
                Face(into, lo + n0 * outer, lo + n1 * outer, h1 + n1 * outer, h0 + n0 * outer, n0, n1, n1, n0,
                    new Vector2(u0, lo.y), new Vector2(u1, lo.y), new Vector2(u1, h1.y), new Vector2(u0, h0.y));
                Face(into, lo + n0 * inner, lo + n1 * inner, h1 + n1 * inner, h0 + n0 * inner, -n0, -n1, -n1, -n0,
                    new Vector2(u0, lo.y), new Vector2(u1, lo.y), new Vector2(u1, h1.y), new Vector2(u0, h0.y));
                Face(into, h0 + n0 * inner, h1 + n1 * inner, h1 + n1 * outer, h0 + n0 * outer, Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, outer - inner), new Vector2(u0, outer - inner));
                Face(into, lo + n0 * inner, lo + n1 * inner, lo + n1 * outer, lo + n0 * outer, Vector3.down, Vector3.down, Vector3.down, Vector3.down,
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, outer - inner), new Vector2(u0, outer - inner));
            }
        }

        /// <summary>The broken side of a cell between two corners, looking away from the middle of the cell.</summary>
        private void Edge(Node a, Node b, Vector3 mid)
        {
            Vector3 n = Vector3.Cross(b.outer - a.outer, a.inner - a.outer).normalized;
            Vector3 way = (a.outer + b.outer + a.inner + b.inner) * 0.25f - mid;
            if (Vector3.Dot(n, way) < 0f) n = -n;
            float l = Vector3.Distance(a.outer, b.outer), th = Vector3.Distance(a.outer, a.inner);
            float u = a.uv.x + a.uv.y;
            Face(Core, a.outer, b.outer, b.inner, a.inner, n, n, n, n, new Vector2(u, 0f), new Vector2(u + l, 0f), new Vector2(u + l, th), new Vector2(u, th));
        }

        /// <summary>Four corners in order round the face; turned the right way by the normals.</summary>
        private void Face(List<int> into, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 cross = Vector3.Cross(c - a, d - b);      // half of it is the face's own area and direction
            bool keep = Vector3.Dot(cross, na + nb + nc + nd) >= 0f;
            int k = V.Count;
            V.Add(P(a)); V.Add(P(b)); V.Add(P(c)); V.Add(P(d));
            N.Add(D(na)); N.Add(D(nb)); N.Add(D(nc)); N.Add(D(nd));
            Uv.Add(ua); Uv.Add(ub); Uv.Add(uc); Uv.Add(ud);
            // the direction in which u grows on the face
            Vector2 e1 = ub - ua, e2 = ud - ua;
            float det = e1.x * e2.y - e1.y * e2.x;
            Vector3 along = Mathf.Abs(det) > 1e-9f ? ((b - a) * e2.y - (d - a) * e1.y) / det : b - a;
            Vector3 up = Mathf.Abs(det) > 1e-9f ? ((d - a) * e1.x - (b - a) * e2.x) / det : d - a;
            for (int q = 0; q < 4; q++)
            {
                Vector3 n = q == 0 ? na : q == 1 ? nb : q == 2 ? nc : nd;
                Vector3 t = (along - n * Vector3.Dot(along, n)).normalized;
                if (t.sqrMagnitude < 0.5f) t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 tl = D(t);
                T.Add(new Vector4(tl.x, tl.y, tl.z, Vector3.Dot(Vector3.Cross(n, t), up) >= 0f ? 1f : -1f));
            }
            if (keep) { into.Add(k); into.Add(k + 1); into.Add(k + 2); into.Add(k); into.Add(k + 2); into.Add(k + 3); }
            else { into.Add(k); into.Add(k + 2); into.Add(k + 1); into.Add(k); into.Add(k + 3); into.Add(k + 2); }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(V);
            m.SetNormals(N);
            m.SetTangents(T);
            m.SetUVs(0, Uv);
            m.subMeshCount = 2;
            m.SetTriangles(Skin, 0);
            m.SetTriangles(Core, 1);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------------------------------------ chance without a state

        /// <summary>0..1, always the same for the same numbers.</summary>
        public static float Rnd(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2147483647u + 974711u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                h *= 2246822519u;
                h ^= h >> 13;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>To which of <paramref name="count"/> pieces each cell belongs: the nearest of so many scattered middles. Cells for
        /// which <paramref name="there"/> does not hold get -1.</summary>
        public static int[] Pieces(int nu, int nv, bool round, float cu, float cv, int count, int seed, Func<int, int, bool> there)
        {
            var of = new int[nu * nv];
            var mid = new List<Vector2>();
            for (int k = 0, tries = 0; k < count && tries < count * 30; tries++)
            {
                int i = Mathf.Min(nu - 1, (int)(Rnd(seed, tries, 1) * nu)), j = Mathf.Min(nv - 1, (int)(Rnd(seed, tries, 2) * nv));
                if (!there(i, j)) continue;
                mid.Add(new Vector2((i + 0.5f) * cu, (j + 0.5f) * cv));
                k++;
            }
            float all = nu * cu;
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    of[j * nu + i] = -1;
                    if (!there(i, j)) continue;
                    float best = float.MaxValue;
                    for (int k = 0; k < mid.Count; k++)
                    {
                        float dx = Mathf.Abs((i + 0.5f) * cu - mid[k].x), dy = (j + 0.5f) * cv - mid[k].y;
                        if (round && dx > all * 0.5f) dx = all - dx;
                        float d = dx * dx + dy * dy;
                        if (d < best) { best = d; of[j * nu + i] = k; }
                    }
                }
            return of;
        }
    }
}
