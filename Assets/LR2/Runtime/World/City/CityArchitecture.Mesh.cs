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
        public long Quads, NearTriangles;

        /// <summary>Everything drawn from now on goes there. <paramref name="origin"/>: the pivot, in the space of the city.</summary>
        public void Use(string group, Transform home, Vector3 origin = default, bool shadows = true)
        {
            if (!_groups.TryGetValue(group, out _now)) _groups[group] = _now = new Group { home = home, origin = origin, shadows = shadows };
            _nowName = group;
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
        /// <summary>What stands about in a room (furniture, goods, cloth, short pipes) goes into a cell of its own: nobody in the street needs it,
        /// so it is drawn only near by, throws no shadow and stays out of the ray traced scene (<see cref="Finish"/>).</summary>
        private Sheet ToNear(string mat, Vector3 at)
        {
            if (_now.home == null || !(_nowName.StartsWith("Rooms_", System.StringComparison.Ordinal) || _nowName.StartsWith("Station", System.StringComparison.Ordinal))) return To(mat);
            string key = Near + (_nowName[0] == 'S' ? "S" : "") + Mathf.FloorToInt(at.x / NearCell) + "_" + Mathf.FloorToInt((at.y + 0.6f) / 3.6f) + "_" + Mathf.FloorToInt(at.z / NearCell);
            if (!_groups.TryGetValue(key, out var g)) _groups[key] = g = new Group { home = _now.home, origin = _now.origin, shadows = false };
            if (!g.by.TryGetValue(mat, out var s)) g.by[mat] = s = new Sheet();
            return s;
        }
        private const string Near = "Near_";
        private const float NearCell = 12f, NearReach = 34f;
        private string _nowName = "";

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
            // a shader that normalizes nothing makes a black picture of the whole frame: no corner without a normal, a tangent and an angle between them
            if (!(n.sqrMagnitude > 0.1f)) n = Vector3.up;
            if (!(Vector3.Cross(n, t).sqrMagnitude > 0.02f * n.sqrMagnitude)) t = Vector3.Cross(n, Mathf.Abs(n.y) > 0.7f * n.magnitude ? Vector3.right : Vector3.up).normalized;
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

        /// <summary>A round bar with smooth sides, its ends open unless <paramref name="caps"/>.</summary>
        public void Tube(string mat, Vector3 a, Vector3 b, float r, int sides = 6, int cell = 57, bool caps = false)
        {
            Vector3 d = b - a; float l = d.magnitude;
            if (l < 1e-4f) return;
            var turn = Quaternion.LookRotation(d / l, Mathf.Abs(d.y) > 0.98f * l ? Vector3.right : Vector3.up);
            Vector3 x = turn * Vector3.right, y = turn * Vector3.up, t = d / l;
            var s = l < 2.5f ? ToNear(mat, a) : To(mat); int i0 = s.v.Count; Vector2 q = Cell(cell, 0.5f, 0.5f);
            for (int i = 0; i <= sides; i++)
            {
                float g = i * 2f * Mathf.PI / sides; Vector3 n = x * Mathf.Cos(g) + y * Mathf.Sin(g); float u = g * r + a.x + a.z;
                Add(s, a + n * r, n, t, new Vector2(a.y, u), q); Add(s, b + n * r, n, t, new Vector2(a.y + l, u), q);
            }
            for (int i = 0; i < sides; i++) { int k = i0 + i * 2; s.t.Add(k); s.t.Add(k + 2); s.t.Add(k + 1); s.t.Add(k + 1); s.t.Add(k + 2); s.t.Add(k + 3); }
            if (!caps) return;
            foreach (int e in new[] { -1, 1 })
            {
                Vector3 c = e < 0 ? a : b, n = t * e;
                for (int i = 1; i < sides - 1; i++)
                {
                    Vector3 P(int j) { float g = j * 2f * Mathf.PI / sides; return c + (x * Mathf.Cos(g) + y * Mathf.Sin(g)) * r; }
                    Vector3 p0 = P(0), p1 = P(e > 0 ? i : i + 1), p2 = P(e > 0 ? i + 1 : i);
                    Triangle(mat, p0, p1, p2, n, x, new Vector2(Vector3.Dot(p0, x), Vector3.Dot(p0, y)), new Vector2(Vector3.Dot(p1, x), Vector3.Dot(p1, y)), new Vector2(Vector3.Dot(p2, x), Vector3.Dot(p2, y)));
                }
            }
        }

        /// <summary>Something soft: a box with round sides (<paramref name="square"/> 1: a ball, 0.3: nearly a box), its foot pressed flat.</summary>
        public void Blob(string mat, Vector3 at, Vector3 size, Quaternion turn, float square = 0.5f, int nu = 14, int nv = 7, int cell = 57, float creases = 0.07f)
        {
            var s = ToNear(mat, at); int i0 = s.v.Count; Vector2 q = Cell(cell, 0.5f, 0.5f);
            float P(float f) => Mathf.Sign(f) * Mathf.Pow(Mathf.Abs(f), square);
            float ph = at.x * 7.3f + at.z * 3.1f, big = creases * Mathf.Clamp01((Mathf.Max(size.x, size.z) - 0.2f) * 3f);
            Vector3 At(float a, float b)
            {
                Vector3 v = new Vector3(P(Mathf.Max(0f, Mathf.Cos(b))) * P(Mathf.Cos(a)) * size.x, Mathf.Max(-0.36f, P(Mathf.Sin(b)) * 0.5f) * size.y * 2f, P(Mathf.Max(0f, Mathf.Cos(b))) * P(Mathf.Sin(a)) * size.z) * 0.5f;
                // creases: the cloth is never drawn tight
                if (big > 0f) v.y += big * Mathf.Min(size.y, 0.3f) * Mathf.Cos(b) * (Mathf.Sin(v.x * 23f + v.z * 9f + ph) + 0.7f * Mathf.Sin(v.z * 31f - v.x * 12f + ph * 1.7f));
                return v;
            }
            for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++)
            {
                float a = i * 2f * Mathf.PI / nu, b = (j / (float)nv - 0.5f) * Mathf.PI;
                Vector3 p = At(a, b), n = Vector3.Cross(At(a, b + 0.04f) - At(a, b - 0.04f), At(a + 0.04f, b) - At(a - 0.04f, b));
                n = n.sqrMagnitude < 1e-12f ? Vector3.up * Mathf.Sign(b) : n.normalized;
                if (Vector3.Dot(n, p) < 0f) n = -n;
                float gu = a * (size.x + size.z) * 0.32f, gv = b * (size.y + Mathf.Min(size.x, size.z)) * 0.4f;
                Add(s, at + turn * p, turn * n, turn * new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), new Vector2(gu + at.x, gv + at.z), q);
            }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++)
            {
                int k = i0 + j * (nu + 1) + i, l = k + nu + 1;
                s.t.Add(k); s.t.Add(l); s.t.Add(k + 1); s.t.Add(k + 1); s.t.Add(l); s.t.Add(l + 1);
            }
        }

        /// <summary>A model of <see cref="CityModels"/>: foot in the middle of its plan, front along z.</summary>
        public void Model(string name, Vector3 at, Quaternion turn, Vector3 scale)
        {
            var m = CityModels.Get(name);
            if (m == null) return;
            var s = ToNear(m.small ? CityMaterials.Wares : CityMaterials.Goods, at);
            int i0 = s.v.Count;
            Vector3 inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            for (int i = 0; i < m.p.Length; i++)
            {
                Vector3 n = turn * Vector3.Scale(m.n[i], inv).normalized, t = turn * Vector3.Scale(new Vector3(m.t[i].x, m.t[i].y, m.t[i].z), scale).normalized;
                Add(s, at + turn * Vector3.Scale(m.p[i], scale), n, t, m.uv[i], Vector2.zero);
                if (m.t[i].w > 0f) { var c = s.v[s.v.Count - 1]; c.tw = 32767; s.v[s.v.Count - 1] = c; }
            }
            foreach (ushort i in m.tri) s.t.Add(i0 + i);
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
            {
                bool near = g.Key.StartsWith(Near, System.StringComparison.Ordinal);
                var set = near ? new List<Renderer>() : null;
                Transform home = g.Value.home;
                if (near) { home = new GameObject(g.Key).transform; home.SetParent(g.Value.home, false); }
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
                    go.transform.SetParent(home, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = CityMaterials.Get(s.Key);
                    if (!g.Value.shadows) r.shadowCastingMode = ShadowCastingMode.Off;
                    triangles += t.Count / 3;
                    n++;
                    if (!near) continue;
                    r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    set.Add(r);
                    NearTriangles += t.Count / 3;
                }
                if (!near || set.Count == 0) continue;
                // an LODGroup and not a distance to one camera: scopes, films and the kill camera see what they come near to
                var lod = home.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.5f, set.ToArray()) });
                lod.RecalculateBounds();
                float cut = Mathf.Clamp(lod.size / (2f * NearReach * 0.6f) * QualitySettings.lodBias, 0.02f, 0.9f);
                lod.SetLODs(new[] { new LOD(cut, set.ToArray()) });
            }
            _groups.Clear();
            return n;
        }
    }
}
