using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.City
{
    /// <summary>
    /// What the facades are written into: quads with UV0 in metres, a tangent along the front, and UV1 into the dirt sheet. One mesh per group
    /// (a block, a direction of the ring) and material, 40 bytes a corner.
    /// </summary>
    internal sealed class CityShell
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Corner
        {
            public Vector3 p; public short nx, ny, nz, nw, tx, ty, tz, tw; public Vector2 uv; public ushort u1, v1;
        }
        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm16, 2),
        };

        private sealed class Sheet { public readonly List<Corner> v = new List<Corner>(4096); public readonly List<int> t = new List<int>(6144); }
        private sealed class Group { public Transform home; public Vector3 origin; public bool shadows = true; public readonly SortedDictionary<string, Sheet> by = new SortedDictionary<string, Sheet>(System.StringComparer.Ordinal); }
        private readonly SortedDictionary<string, Group> _groups = new SortedDictionary<string, Group>(System.StringComparer.Ordinal);
        private Group _now;
        private Sheet _sheet;
        private string _mat;
        /// <summary>Leaning: metres sideways per metre of height above <see cref="LeanFrom"/>.</summary>
        public Vector2 Lean;
        public float LeanFrom;
        public long Quads;

        /// <summary>Everything drawn from now on goes there. <paramref name="origin"/>: the pivot, in the space of the city.</summary>
        public void Use(string group, Transform home, Vector3 origin = default, bool shadows = true)
        {
            if (!_groups.TryGetValue(group, out _now)) _groups[group] = _now = new Group { home = home, origin = origin, shadows = shadows };
            _mat = null;
            Lean = Vector2.zero;
        }

        private Sheet To(string mat)
        {
            if ((object)mat == (object)_mat) return _sheet;
            if (!_now.by.TryGetValue(mat, out _sheet)) _now.by[mat] = _sheet = new Sheet();
            _mat = mat;
            return _sheet;
        }
        private static short S(float f) => (short)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 32767f);

        /// <summary>Corners as seen from outside: bottom left, top left, top right, bottom right.</summary>
        public void Quad(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector3 t, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector2 da, Vector2 db, Vector2 dc, Vector2 dd)
        {
            var s = To(mat);
            int i = s.v.Count;
            Add(s, a, n, t, ua, da); Add(s, b, n, t, ub, db); Add(s, c, n, t, uc, dc); Add(s, d, n, t, ud, dd);
            s.t.Add(i); s.t.Add(i + 1); s.t.Add(i + 2); s.t.Add(i); s.t.Add(i + 2); s.t.Add(i + 3);
            Quads++;
        }
        public void Triangle(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 n, Vector3 t, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var s = To(mat);
            int i = s.v.Count;
            Vector2 d = Cell(56, 0.3f, 0.3f);
            Add(s, a, n, t, ua, d); Add(s, b, n, t, ub, d); Add(s, c, n, t, uc, d);
            s.t.Add(i); s.t.Add(i + 1); s.t.Add(i + 2);
        }
        private void Add(Sheet s, Vector3 p, Vector3 n, Vector3 t, Vector2 uv, Vector2 d)
        {
            if (p.y > LeanFrom) { float h = p.y - LeanFrom; p.x += Lean.x * h; p.z += Lean.y * h; }
            p -= _now.origin;
            s.v.Add(new Corner
            {
                p = p, nx = S(n.x), ny = S(n.y), nz = S(n.z), tx = S(t.x), ty = S(t.y), tz = S(t.z), tw = -32767, uv = uv,
                u1 = (ushort)Mathf.RoundToInt(Mathf.Clamp01(d.x) * 65535f), v1 = (ushort)Mathf.RoundToInt(Mathf.Clamp01(d.y) * 65535f)
            });
        }

        /// <summary>Where a point of a leaning front ends up.</summary>
        public Vector3 Placed(Vector3 p) { if (p.y > LeanFrom) { float h = p.y - LeanFrom; p.x += Lean.x * h; p.z += Lean.y * h; } return p; }

        /// <summary>A flat piece anywhere: corners as in <see cref="Quad"/>, picture in metres, one cell of dirt.</summary>
        public void Flat(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int cell = 56)
        {
            Vector3 r = d - a, u = b - a;
            Vector3 n = Vector3.Cross(u, r).normalized, t = r.normalized;
            float w = r.magnitude, h = u.magnitude, k = (a.x + a.z) * 0.37f, q = a.y * 0.61f;
            float Uo(Vector3 p) => Vector3.Dot(p - a, t) + k;
            Vector3 up = Vector3.Cross(t, n).normalized;
            if (Vector3.Dot(up, u) < 0f) up = -up;
            float Vo(Vector3 p) => Vector3.Dot(p - a, up) + q;
            Quad(mat, a, b, c, d, n, t, new Vector2(Uo(a), Vo(a)), new Vector2(Uo(b), Vo(b)), new Vector2(Uo(c), Vo(c)), new Vector2(Uo(d), Vo(d)),
                Cell(cell, 0, 0), Cell(cell, 0, 1), Cell(cell, 1, 1), Cell(cell, 1, 0));
        }

        /// <summary>A box, turned as one likes; all six sides.</summary>
        public void Box(string mat, Vector3 at, Vector3 size, Quaternion turn, int cell = 56)
        {
            Vector3 x = turn * Vector3.right * (size.x * 0.5f), y = turn * Vector3.up * (size.y * 0.5f), z = turn * Vector3.forward * (size.z * 0.5f);
            Flat(mat, at - x - y - z, at - x + y - z, at + x + y - z, at + x - y - z, cell);
            Flat(mat, at + x - y + z, at + x + y + z, at - x + y + z, at - x - y + z, cell);
            Flat(mat, at + x - y - z, at + x + y - z, at + x + y + z, at + x - y + z, cell);
            Flat(mat, at - x - y + z, at - x + y + z, at - x + y - z, at - x - y - z, cell);
            Flat(mat, at - x + y - z, at - x + y + z, at + x + y + z, at + x + y - z, cell);
            Flat(mat, at - x - y + z, at - x - y - z, at + x - y - z, at + x - y + z, cell);
        }
        public void Box(string mat, float x0, float y0, float z0, float x1, float y1, float z1, int cell = 56) =>
            Box(mat, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), Quaternion.identity, cell);

        /// <summary>A broken lump: a box whose corners came off by up to <paramref name="rough"/> of its size.</summary>
        public void Lump(string mat, Vector3 at, Vector3 size, Quaternion turn, System.Random rnd, float rough, int cell = 56)
        {
            var k = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float R() => 0.5f * (1f - rough * (float)rnd.NextDouble());
                k[i] = at + turn * new Vector3(((i & 1) == 0 ? -size.x : size.x) * R(), ((i & 2) == 0 ? -size.y : size.y) * R(), ((i & 4) == 0 ? -size.z : size.z) * R());
            }
            Flat(mat, k[0], k[2], k[3], k[1], cell); Flat(mat, k[5], k[7], k[6], k[4], cell); Flat(mat, k[1], k[3], k[7], k[5], cell);
            Flat(mat, k[4], k[6], k[2], k[0], cell); Flat(mat, k[2], k[6], k[7], k[3], cell); Flat(mat, k[4], k[0], k[1], k[5], cell);
        }

        /// <summary>A thin square bar from a to b, four sides.</summary>
        public void Bar(string mat, Vector3 a, Vector3 b, float thick, int cell = 56)
        {
            Vector3 d = b - a;
            var turn = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.98f ? Vector3.right : Vector3.up);
            Vector3 x = turn * Vector3.right * (thick * 0.5f), y = turn * Vector3.up * (thick * 0.5f);
            Flat(mat, a - x - y, a - x + y, b - x + y, b - x - y, cell); Flat(mat, b + x - y, b + x + y, a + x + y, a + x - y, cell);
            Flat(mat, a - x + y, a + x + y, b + x + y, b - x + y, cell); Flat(mat, a + x - y, a - x - y, b - x - y, b + x - y, cell);
        }

        /// <summary>A place in a cell of the dirt sheet (8 x 8), u and v 0..1 across a bay and a storey.</summary>
        public static Vector2 Cell(int cell, float u, float v) =>
            new Vector2((cell % 8 + 0.012f + 0.976f * Mathf.Clamp01(u)) * 0.125f, (7 - cell / 8 + 0.012f + 0.976f * Mathf.Clamp01(v)) * 0.125f);

        /// <summary>Makes the renderers. Returns their number.</summary>
        public int Finish(CityContext c, out long triangles)
        {
            int n = 0;
            triangles = 0;
            foreach (var g in _groups)
                foreach (var s in g.Value.by)
                {
                    if (s.Value.t.Count == 0) continue;
                    var v = s.Value.v; var t = s.Value.t;
                    var mesh = new Mesh { name = "City_" + g.Key + "_" + s.Key };
                    mesh.SetVertexBufferParams(v.Count, Layout);
                    mesh.SetVertexBufferData(v, 0, 0, v.Count, 0, MeshUpdateFlags.DontValidateIndices);
                    mesh.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                    mesh.SetTriangles(t, 0);
                    mesh.RecalculateBounds();
                    c.MergedMeshes.Add(mesh);
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(g.Value.home, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = CityMaterials.Get(s.Key);
                    if (!g.Value.shadows) r.shadowCastingMode = ShadowCastingMode.Off;
                    triangles += t.Count / 3;
                    n++;
                }
            _groups.Clear();
            return n;
        }
    }
}
