using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.City
{
    /// <summary>Lane D: a shape out of boxes, broken lumps and plates, one part per material, UV0 in metres (see <see cref="CityContext.Mat"/>). For the
    /// things that move or appear in an event: the context's own merging is for what stands still.</summary>
    internal sealed class CityShape
    {
        private sealed class Part { public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>(); }
        private readonly SortedDictionary<int, Part> _parts = new SortedDictionary<int, Part>();
        public int Triangles { get { int k = 0; foreach (var p in _parts.Values) k += p.t.Count / 3; return k; } }

        /// <summary>What it is made of, for <see cref="CityBones"/>.</summary>
        public void Each(Action<CityMat, List<Vector3>, List<Vector3>, List<Vector2>, List<int>> what) { foreach (var kv in _parts) what((CityMat)kv.Key, kv.Value.v, kv.Value.n, kv.Value.uv, kv.Value.t); }

        private Part Of(CityMat m) { if (!_parts.TryGetValue((int)m, out var p)) _parts[(int)m] = p = new Part(); return p; }

        /// <summary>A flat plate; the corners go round it, <paramref name="n"/> says which side is out.</summary>
        public void Plate(CityMat m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            var p = Of(m);
            int o = p.v.Count;
            p.v.Add(a); p.v.Add(b); p.v.Add(c); p.v.Add(d);
            Vector3 side = (b - a).normalized, up = Vector3.Cross(n, side).normalized;
            for (int i = 0; i < 4; i++)
            {
                p.n.Add(n);
                Vector3 q = p.v[o + i];
                p.uv.Add(new Vector2(Vector3.Dot(q, side), Vector3.Dot(q, up)));
            }
            bool right = Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f;
            p.t.Add(o); p.t.Add(o + (right ? 1 : 2)); p.t.Add(o + (right ? 2 : 1));
            p.t.Add(o); p.t.Add(o + (right ? 2 : 3)); p.t.Add(o + (right ? 3 : 2));
        }

        private readonly Vector3[] _k = new Vector3[8];
        private static readonly int[] s_faces = { 1, 3, 7, 5, 0, 2, 6, 4, 2, 3, 7, 6, 0, 1, 5, 4, 4, 5, 7, 6, 0, 1, 3, 2 };

        private void Hull(CityMat m, Vector3 middle)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 a = _k[s_faces[f * 4]], b = _k[s_faces[f * 4 + 1]], c = _k[s_faces[f * 4 + 2]], d = _k[s_faces[f * 4 + 3]];
                Vector3 n = Vector3.Cross(c - a, d - b);
                if (n.sqrMagnitude < 1e-10f) continue;
                n.Normalize();
                if (Vector3.Dot(n, (a + b + c + d) * 0.25f - middle) < 0f) n = -n;
                Plate(m, a, b, c, d, n);
            }
        }

        public void Box(CityMat m, Vector3 at, Vector3 size, Quaternion turn)
        {
            for (int i = 0; i < 8; i++) _k[i] = at + turn * new Vector3((i & 1) == 0 ? -size.x * 0.5f : size.x * 0.5f, (i & 2) == 0 ? -size.y * 0.5f : size.y * 0.5f, (i & 4) == 0 ? -size.z * 0.5f : size.z * 0.5f);
            Hull(m, at);
        }
        public void Box(CityMat m, Vector3 at, Vector3 size) => Box(m, at, size, Quaternion.identity);

        /// <summary>A lump: a box whose corners broke off by up to <paramref name="rough"/> of its size.</summary>
        public void Lump(CityMat m, Vector3 at, Vector3 size, Quaternion turn, System.Random r, float rough)
        {
            for (int i = 0; i < 8; i++)
            {
                float R() => 1f - rough * (float)r.NextDouble();
                _k[i] = at + turn * new Vector3(((i & 1) == 0 ? -size.x : size.x) * 0.5f * R(), ((i & 2) == 0 ? -size.y : size.y) * 0.5f * R(), ((i & 4) == 0 ? -size.z : size.z) * 0.5f * R());
            }
            Hull(m, at);
        }

        public void Bar(CityMat m, Vector3 a, Vector3 b, float thick, float high = 0f)
        {
            Vector3 d = b - a;
            float l = d.magnitude;
            if (l < 0.01f) return;
            Box(m, (a + b) * 0.5f, new Vector3(thick, high > 0f ? high : thick, l), Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.95f * l ? Vector3.right : Vector3.up));
        }

        /// <summary>A rolled steel beam: two flanges and a web.</summary>
        public void Beam(CityMat m, Vector3 a, Vector3 b, float wide, float high, float roll = 0f)
        {
            Vector3 d = b - a;
            float l = d.magnitude;
            if (l < 0.05f) return;
            var q = Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.95f * l ? Vector3.right : Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            Vector3 c = (a + b) * 0.5f, up = q * Vector3.up * (high * 0.5f - 0.012f);
            Box(m, c + up, new Vector3(wide, 0.026f, l), q);
            Box(m, c - up, new Vector3(wide, 0.026f, l), q);
            Box(m, c, new Vector3(0.018f, high - 0.05f, l), q);
        }

        /// <summary>A bent steel bar out of <paramref name="n"/> pieces.</summary>
        public void Bent(CityMat m, Vector3 a, Vector3 dir, float length, float thick, float bend, System.Random r, int n = 4)
        {
            Vector3 axis = Vector3.Cross(dir, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(dir, Vector3.up).normalized : Vector3.right;
            axis = Quaternion.AngleAxis(360f * (float)r.NextDouble(), dir) * axis;
            for (int i = 0; i < n; i++)
            {
                Vector3 b = a + dir * (length / n);
                Bar(m, a, b, thick);
                a = b;
                dir = Quaternion.AngleAxis(bend / n * (0.5f + (float)r.NextDouble()), axis) * dir;
            }
        }

        /// <summary>A surface over a grid with one height a corner.</summary>
        public void Field(CityMat m, Vector3 corner, float step, int nx, int nz, float[] h)
        {
            var p = Of(m);
            int o = p.v.Count;
            float H(int x, int z) => h[Mathf.Clamp(z, 0, nz) * (nx + 1) + Mathf.Clamp(x, 0, nx)];
            for (int z = 0; z <= nz; z++)
                for (int x = 0; x <= nx; x++)
                {
                    p.v.Add(corner + new Vector3(x * step, H(x, z), z * step));
                    p.n.Add(new Vector3(H(x - 1, z) - H(x + 1, z), 2f * step, H(x, z - 1) - H(x, z + 1)).normalized);
                    p.uv.Add(new Vector2(x * step, z * step + H(x, z)));
                }
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    int a = o + z * (nx + 1) + x, b = a + 1, c = a + nx + 1, d = c + 1;
                    p.t.Add(a); p.t.Add(c); p.t.Add(b);
                    p.t.Add(b); p.t.Add(c); p.t.Add(d);
                }
        }

        public GameObject Make(string name, Transform parent, Func<CityMat, Material> look, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            var mats = new List<Material>();
            var mesh = new Mesh { name = "LR2 " + name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            foreach (var kv in _parts) { v.AddRange(kv.Value.v); n.AddRange(kv.Value.n); uv.AddRange(kv.Value.uv); mats.Add(look((CityMat)kv.Key)); }
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.subMeshCount = _parts.Count;
            int sub = 0, first = 0;
            foreach (var kv in _parts) { mesh.SetTriangles(kv.Value.t, sub++, false, first); first += kv.Value.v.Count; }
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats.ToArray();
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }
    }
}
