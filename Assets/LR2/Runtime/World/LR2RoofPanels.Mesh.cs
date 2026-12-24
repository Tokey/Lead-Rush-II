using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B329: the shapes of a large roof's panels. A panel is eight points round its middle: the corners of its grid cell and a point
    /// halfway along each side, pushed about so that a break is not ruler straight. Neighbours share their points, so what stands is one
    /// surface without cracks.
    /// </summary>
    internal sealed partial class LR2RoofPanels
    {
        private const float CornerPush = 0.3f, EdgePush = 0.07f;

        /// <summary>The corners and the middles of the sides, in the roof's own metres (x, z). The outline of the roof stays straight.</summary>
        private sealed class Cut
        {
            public Vector2[] corners, alongX, alongZ;
            public readonly Vector2[] ring = new Vector2[8];
        }

        private static Cut CutOf(Roof r, int seed)
        {
            var rnd = new System.Random(seed);
            float F(float most) => (float)(rnd.NextDouble() * 2.0 - 1.0) * most;
            int nx = r.nx, nz = r.nz;
            float pushX = Mathf.Min(CornerPush, r.dx * 0.2f), pushZ = Mathf.Min(CornerPush, r.dz * 0.2f);
            var c = new Cut { corners = new Vector2[(nx + 1) * (nz + 1)], alongX = new Vector2[nx * (nz + 1)], alongZ = new Vector2[(nx + 1) * nz] };
            for (int j = 0; j <= nz; j++)
                for (int i = 0; i <= nx; i++)
                {
                    bool inside = i > 0 && i < nx && j > 0 && j < nz;
                    c.corners[j * (nx + 1) + i] = new Vector2(i * r.dx - r.size.x * 0.5f + (inside ? F(pushX) : 0f), j * r.dz - r.size.z * 0.5f + (inside ? F(pushZ) : 0f));
                }
            for (int j = 0; j <= nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    Vector2 m = (c.corners[j * (nx + 1) + i] + c.corners[j * (nx + 1) + i + 1]) * 0.5f;
                    if (j > 0 && j < nz) m.y += F(EdgePush);
                    c.alongX[j * nx + i] = m;
                }
            for (int j = 0; j < nz; j++)
                for (int i = 0; i <= nx; i++)
                {
                    Vector2 m = (c.corners[j * (nx + 1) + i] + c.corners[(j + 1) * (nx + 1) + i]) * 0.5f;
                    if (i > 0 && i < nx) m.x += F(EdgePush);
                    c.alongZ[j * (nx + 1) + i] = m;
                }
            return c;
        }

        /// <summary>The outline of one panel, counter-clockwise seen from above, from its corner at low x and z.</summary>
        private static Vector2[] Ring(Roof r, int i, int j)
        {
            var c = r.cut;
            int nx = r.nx, w = nx + 1;
            var p = c.ring;
            p[0] = c.corners[j * w + i]; p[1] = c.alongX[j * nx + i];
            p[2] = c.corners[j * w + i + 1]; p[3] = c.alongZ[j * w + i + 1];
            p[4] = c.corners[(j + 1) * w + i + 1]; p[5] = c.alongX[(j + 1) * nx + i];
            p[6] = c.corners[(j + 1) * w + i]; p[7] = c.alongZ[j * w + i];
            return p;
        }

        private static readonly List<Vector3> s_v = new List<Vector3>(), s_n = new List<Vector3>();
        private static readonly List<Vector4> s_tan = new List<Vector4>();
        private static readonly List<Vector2> s_uv = new List<Vector2>();
        private static readonly List<int> s_skin = new List<int>(), s_core = new List<int>();

        private static void MeshBegin() { s_v.Clear(); s_n.Clear(); s_tan.Clear(); s_uv.Clear(); s_skin.Clear(); s_core.Clear(); }

        /// <summary>
        /// Adds one panel. A side towards a neighbour in <paramref name="open"/> is a break (second material), a side on the roof's edge
        /// is the roof's own, a side towards any other neighbour is left out. <paramref name="from"/>: the mesh's origin, roof coordinates.
        /// </summary>
        private static void AddPanel(Roof r, int panel, ulong open, Vector3 from)
        {
            int i = panel % r.nx, j = panel / r.nx;
            var ring = Ring(r, i, j);
            float h = r.size.y * 0.5f;
            Vector2 mid = default;
            for (int k = 0; k < 8; k++) mid += ring[k] / 8f;
            for (int side = 1; side >= -1; side -= 2)
            {
                Vector3 up = new Vector3(0f, side, 0f);
                int first = s_v.Count;
                Vertex(r, new Vector3(mid.x, h * side, mid.y), up, from);
                for (int k = 0; k < 8; k++) Vertex(r, new Vector3(ring[k].x, h * side, ring[k].y), up, from);
                for (int k = 0; k < 8; k++)
                {
                    int a = first + 1 + k, b = first + 1 + (k + 1) % 8;
                    s_skin.Add(first); s_skin.Add(side > 0 ? b : a); s_skin.Add(side > 0 ? a : b);
                }
            }
            for (int k = 0; k < 8; k++)
            {
                int ni = i + (k / 2 == 1 ? 1 : k / 2 == 3 ? -1 : 0), nj = j + (k / 2 == 0 ? -1 : k / 2 == 2 ? 1 : 0);
                bool edge = ni < 0 || ni >= r.nx || nj < 0 || nj >= r.nz;
                if (!edge && (open >> (nj * r.nx + ni) & 1UL) == 0) continue;
                Vector2 p = ring[k], q = ring[(k + 1) % 8];
                Vector3 n = new Vector3(q.y - p.y, 0f, p.x - q.x).normalized;
                int a = s_v.Count;
                Vertex(r, new Vector3(p.x, h, p.y), n, from);
                Vertex(r, new Vector3(q.x, h, q.y), n, from);
                Vertex(r, new Vector3(q.x, -h, q.y), n, from);
                Vertex(r, new Vector3(p.x, -h, p.y), n, from);
                var to = edge ? s_skin : s_core;
                to.Add(a); to.Add(a + 1); to.Add(a + 2); to.Add(a); to.Add(a + 2); to.Add(a + 3);
            }
        }

        // picture coordinates in world metres, as the walls' pieces carry them (CellWall.WorldUv): a falling slab keeps its picture
        private static void Vertex(Roof r, Vector3 local, Vector3 normal, Vector3 from)
        {
            Vector3 w = r.origin + r.turn * local, wn = r.turn * normal;
            float x = Mathf.Abs(wn.x), y = Mathf.Abs(wn.y), z = Mathf.Abs(wn.z);
            Vector3 du, dv;
            if (y >= x && y >= z) { s_uv.Add(new Vector2(w.x, w.z)); du = Vector3.right; dv = Vector3.forward; }
            else if (z >= x) { s_uv.Add(new Vector2(w.x, w.y)); du = Vector3.right; dv = Vector3.up; }
            else { s_uv.Add(new Vector2(w.z, w.y)); du = Vector3.forward; dv = Vector3.up; }
            Vector3 tan = Quaternion.Inverse(r.turn) * du;
            s_v.Add(local - from);
            s_n.Add(normal);
            s_tan.Add(new Vector4(tan.x, tan.y, tan.z, Vector3.Dot(Vector3.Cross(wn, du), dv) >= 0f ? 1f : -1f));
        }

        private static Mesh MeshEnd(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(s_v);
            m.SetNormals(s_n);
            m.SetTangents(s_tan);
            m.SetUVs(0, s_uv);
            m.subMeshCount = 2;
            m.SetTriangles(s_skin, 0);
            m.SetTriangles(s_core, 1);
            m.RecalculateBounds();
            return m;
        }
    }
}
