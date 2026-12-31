using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.World.Detail;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: deterministic build context for Selena Base. Core merged by 24 m squares,
    /// Middle Ring by 8 angular sectors, Far by 4 sectors; readable meshes for ray-tracing merge.
    /// </summary>
    public sealed class MoonContext
    {
        public Transform Root, Structures, Props, Background, Gameplay;
        public bool Editor;
        public readonly List<Mesh> MergedMeshes = new List<Mesh>();
        public readonly List<Light> StaticLights = new List<Light>();

        public int Solids { get; private set; }
        public int Merged { get; private set; }
        public long Triangles { get; private set; }

        private sealed class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>(2048);
            public readonly List<Vector3> n = new List<Vector3>(2048);
            public readonly List<Vector2> uv = new List<Vector2>(2048);
            public readonly List<Color32> c = new List<Color32>();
            public readonly List<int> tri = new List<int>(4096);
        }

        private readonly SortedDictionary<(int mat, int zone, int a, int b), Batch> _batches =
            new SortedDictionary<(int, int, int, int), Batch>();
        private LR2DetailModelSet _detailModels;
        private bool _detailTried;

        public Material Mat(MoonMat m) => MoonMaterials.Get(m);
        public Material WorldMat(MoonMat m) => MoonMaterials.World(m);

        public System.Random Rng(string part)
        {
            unchecked
            {
                int h = 434;
                foreach (char ch in part) h = h * 31 + ch;
                return new System.Random(h);
            }
        }

        public BoxCollider Solid(Transform parent, string name, Vector3 center, Vector3 size, SurfaceType s, MoonMat? look = null) =>
            Solid(parent, name, center, size, Quaternion.identity, s, look, false);

        public BoxCollider Solid(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rot, SurfaceType s, MoonMat? look, bool own = false)
        {
            var go = new GameObject(name);
            var t = go.transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(center, rot);
            t.localScale = size;
            go.layer = LR2Layers.Default;
            var box = go.AddComponent<BoxCollider>();
            go.AddComponent<SurfaceIdentifier>().surface = s;
            Solids++;
            if (look == null) return box;
            if (own)
            {
                go.AddComponent<MeshFilter>().sharedMesh = MoonShape.UnitCube;
                go.AddComponent<MeshRenderer>().sharedMaterial = WorldMat(look.Value);
            }
            else
            {
                var sh = new MoonShape();
                sh.Box(look.Value, center, size, rot);
                sh.FlushTo(this, -1);
            }
            return box;
        }

        public void Draw(MoonMat m, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri, List<Color32> col = null, int zoneOverride = -1)
        {
            if (v.Count == 0 || tri.Count == 0) return;
            Vector3 lo = v[0], hi = v[0];
            for (int i = 1; i < v.Count; i++) { lo = Vector3.Min(lo, v[i]); hi = Vector3.Max(hi, v[i]); }
            var b = BatchOf(m, (lo + hi) * 0.5f, zoneOverride);
            int first = b.v.Count;
            b.v.AddRange(v);
            b.n.AddRange(n);
            b.uv.AddRange(uv);
            if (col != null && col.Count == v.Count)
            {
                while (b.c.Count < first) b.c.Add(new Color32(255, 255, 255, 255));
                b.c.AddRange(col);
            }
            else if (b.c.Count > 0)
            {
                while (b.c.Count < b.v.Count) b.c.Add(new Color32(255, 255, 255, 255));
            }
            for (int i = 0; i < tri.Count; i++) b.tri.Add(first + tri[i]);
        }

        public bool PlaceDetailModel(Transform parent, string id, Vector3 pos, Quaternion rot, float scale = 1f)
        {
            if (!_detailTried) { _detailTried = true; _detailModels = Resources.Load<LR2DetailModelSet>(LR2DetailModelSet.Path); }
            if (_detailModels == null) return false;
            var e = _detailModels.Of(id);
            if (e == null || e.mesh == null) return false;
            var go = new GameObject("Prop_" + id);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = e.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = e.materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return true;
        }

        private Batch BatchOf(MoonMat m, Vector3 at, int zoneOverride)
        {
            int zone = zoneOverride >= 0 ? zoneOverride
                : (Mathf.Abs(at.x) > 52f || Mathf.Abs(at.z) > 48f) ? (Mathf.Max(Mathf.Abs(at.x), Mathf.Abs(at.z)) > 190f ? 2 : 1) : 0;
            (int, int, int, int) key = zone == 0
                ? ((int)m, 0, Mathf.FloorToInt(at.x / 24f), Mathf.FloorToInt(at.z / 24f))
                : ((int)m, zone, Sector(at, zone == 1 ? 8 : 4), 0);
            if (!_batches.TryGetValue(key, out var b)) _batches[key] = b = new Batch();
            return b;
        }

        private static int Sector(Vector3 at, int n) =>
            Mathf.Clamp((int)((Mathf.Atan2(at.z, at.x) / (2f * Mathf.PI) + 0.5f) * n), 0, n - 1);

        public void Finish()
        {
            string[] zones = { "Core", "Ring", "Far" };
            var homes = new Transform[3];
            for (int i = 0; i < 3; i++) homes[i] = Child(i == 0 ? Structures : Background, "Merged" + zones[i]);
            foreach (var kv in _batches)
            {
                var b = kv.Value;
                if (b.tri.Count == 0) continue;
                var matEnum = (MoonMat)kv.Key.mat;
                string name = $"{zones[kv.Key.zone]}_{matEnum}_{kv.Key.a}_{kv.Key.b}";
                var mesh = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(b.v);
                mesh.SetNormals(b.n);
                mesh.SetUVs(0, b.uv);
                if (b.c.Count == b.v.Count) mesh.SetColors(b.c);
                mesh.SetTriangles(b.tri, 0);
                mesh.RecalculateBounds();
                if (kv.Key.zone < 2) mesh.RecalculateTangents();
                if (!Editor) mesh.UploadMeshData(false);
                MergedMeshes.Add(mesh);

                var go = new GameObject(name);
                go.transform.SetParent(homes[kv.Key.zone], false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Mat(matEnum);
                if (kv.Key.zone == 2 || matEnum == MoonMat.GlassClean || matEnum == MoonMat.GlassCracked)
                    r.shadowCastingMode = ShadowCastingMode.Off;
                Merged++;
                Triangles += b.tri.Count / 3;
            }
            _batches.Clear();
        }

        public static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }

    public sealed class MoonShape
    {
        private sealed class Part
        {
            public readonly List<Vector3> v = new List<Vector3>(256);
            public readonly List<Vector3> n = new List<Vector3>(256);
            public readonly List<Vector2> uv = new List<Vector2>(256);
            public readonly List<Color32> c = new List<Color32>(256);
            public readonly List<int> tri = new List<int>(512);
        }

        private readonly SortedDictionary<int, Part> _parts = new SortedDictionary<int, Part>();
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Vector3[] Faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        private static Mesh s_unitCube;

        public static Mesh UnitCube
        {
            get
            {
                if (s_unitCube != null) return s_unitCube;
                var s = new MoonShape();
                s.Box(MoonMat.HullGrey, Vector3.zero, Vector3.one, Quaternion.identity);
                s_unitCube = s.ToMesh(MoonMat.HullGrey, "MoonUnitCube");
                return s_unitCube;
            }
        }

        private Part Of(MoonMat m)
        {
            if (!_parts.TryGetValue((int)m, out var p)) _parts[(int)m] = p = new Part();
            return p;
        }

        public void Quad(MoonMat m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color32? col = null)
        {
            var p = Of(m);
            int o = p.v.Count;
            Color32 cc = col ?? White;
            Vector3 side = (b - a).sqrMagnitude > 1e-6f ? (b - a).normalized : Vector3.right;
            Vector3 up = Vector3.Cross(n, side).normalized;
            p.v.Add(a); p.v.Add(b); p.v.Add(c); p.v.Add(d);
            for (int i = 0; i < 4; i++)
            {
                p.n.Add(n);
                p.c.Add(cc);
                Vector3 q = p.v[o + i];
                p.uv.Add(new Vector2(Vector3.Dot(q, side), Vector3.Dot(q, up)));
            }
            bool cw = Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f;
            p.tri.Add(o); p.tri.Add(o + (cw ? 1 : 2)); p.tri.Add(o + (cw ? 2 : 1));
            p.tri.Add(o); p.tri.Add(o + (cw ? 2 : 3)); p.tri.Add(o + (cw ? 3 : 2));
        }

        public void Box(MoonMat m, Vector3 center, Vector3 size, Quaternion rot, Color32? col = null)
        {
            Vector3 h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 d = Faces[f], up = f == 2 || f == 3 ? Vector3.forward : Vector3.up, side = Vector3.Cross(d, up);
                Quad(m,
                    center + rot * Vector3.Scale(d - side - up, h),
                    center + rot * Vector3.Scale(d + side - up, h),
                    center + rot * Vector3.Scale(d + side + up, h),
                    center + rot * Vector3.Scale(d - side + up, h),
                    rot * d, col);
            }
        }

        public void Strut(MoonMat m, Vector3 a, Vector3 b, float w, float h = 0f, Color32? col = null)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var q = Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.94f * len ? Vector3.right : Vector3.up);
            Box(m, (a + b) * 0.5f, new Vector3(w, h > 0f ? h : w, len), q, col);
        }

        public void Cylinder(MoonMat m, Vector3 a, Vector3 b, float r0, float r1, int sides = 10, bool cap = true, Color32? col = null)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            Vector3 ax = d / len;
            Vector3 u = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 w = Vector3.Cross(ax, u);
            var p = Of(m);
            Color32 cc = col ?? White;
            for (int i = 0; i < sides; i++)
            {
                float t0 = (i / (float)sides) * Mathf.PI * 2f;
                float t1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                Vector3 d0 = u * Mathf.Cos(t0) + w * Mathf.Sin(t0);
                Vector3 d1 = u * Mathf.Cos(t1) + w * Mathf.Sin(t1);
                Vector3 p0 = a + d0 * r0, p1 = a + d1 * r0, p2 = b + d1 * r1, p3 = b + d0 * r1;
                Vector3 n = Vector3.Cross(p1 - p0, p3 - p0).normalized;
                if (Vector3.Dot(n, d0 + d1) < 0f) n = -n;
                Quad(m, p0, p1, p2, p3, n, cc);
                if (cap)
                {
                    int o = p.v.Count;
                    p.v.Add(b); p.n.Add(ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.v.Add(p3); p.n.Add(ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.v.Add(p2); p.n.Add(ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.tri.Add(o); p.tri.Add(o + 1); p.tri.Add(o + 2);
                    int o2 = p.v.Count;
                    p.v.Add(a); p.n.Add(-ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.v.Add(p1); p.n.Add(-ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.v.Add(p0); p.n.Add(-ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.tri.Add(o2); p.tri.Add(o2 + 1); p.tri.Add(o2 + 2);
                }
            }
        }

        public void Boulder(MoonMat m, Vector3 baseCenter, float radius, float heightScale, System.Random rng, int rings = 4, int segs = 8)
        {
            float phase = (float)rng.NextDouble() * 6.28f;
            var grid = new Vector3[rings + 1, segs];
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float lat = Mathf.Lerp(-0.35f * Mathf.PI, 0.48f * Mathf.PI, v);
                float cr = Mathf.Cos(lat);
                float sy = Mathf.Sin(lat) * heightScale;
                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f;
                    float facet = 0.80f + 0.34f * (float)rng.NextDouble() + 0.08f * Mathf.Sin(a * 3f + phase);
                    float rr = radius * cr * facet;
                    grid[r, s] = baseCenter + new Vector3(Mathf.Cos(a) * rr, sy * radius, Mathf.Sin(a) * rr);
                }
            }
            for (int r = 0; r < rings; r++)
            {
                float ao = Mathf.Lerp(0.55f, 1f, r / (float)rings);
                var col = new Color32((byte)(255 * ao), (byte)(255 * ao), (byte)(255 * ao), 255);
                for (int s = 0; s < segs; s++)
                {
                    int sn = (s + 1) % segs;
                    Vector3 a = grid[r, s], b = grid[r, sn], c = grid[r + 1, sn], d = grid[r + 1, s];
                    Vector3 n = Vector3.Cross(b - a, d - a).normalized;
                    if (Vector3.Dot(n, (a + b + c + d) * 0.25f - baseCenter) < 0f) n = -n;
                    Quad(m, a, b, c, d, n, col);
                }
            }
        }

        public static Mesh BuildSphere(string name, float radius, int latSegs, int lonSegs)
        {
            var v = new List<Vector3>((latSegs + 1) * (lonSegs + 1));
            var n = new List<Vector3>((latSegs + 1) * (lonSegs + 1));
            var uv = new List<Vector2>((latSegs + 1) * (lonSegs + 1));
            var tri = new List<int>(latSegs * lonSegs * 6);
            for (int lat = 0; lat <= latSegs; lat++)
            {
                float vf = lat / (float)latSegs;
                float phi = vf * Mathf.PI;
                for (int lon = 0; lon <= lonSegs; lon++)
                {
                    float uf = lon / (float)lonSegs;
                    float theta = uf * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    v.Add(dir * radius);
                    n.Add(dir);
                    uv.Add(new Vector2(uf, 1f - vf));
                }
            }
            for (int lat = 0; lat < latSegs; lat++)
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    int a = lat * (lonSegs + 1) + lon;
                    int b = a + 1;
                    int c = a + lonSegs + 1;
                    int d = c + 1;
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        public void FlushTo(MoonContext ctx, int zone = -1)
        {
            foreach (var kv in _parts)
            {
                var p = kv.Value;
                ctx.Draw((MoonMat)kv.Key, p.v, p.n, p.uv, p.tri, p.c, zone);
            }
        }

        public Mesh ToMesh(MoonMat m, string name)
        {
            var p = Of(m);
            var mesh = new Mesh { name = name, indexFormat = p.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(p.v); mesh.SetNormals(p.n); mesh.SetUVs(0, p.uv);
            if (p.c.Count == p.v.Count) mesh.SetColors(p.c);
            mesh.SetTriangles(p.tri, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
