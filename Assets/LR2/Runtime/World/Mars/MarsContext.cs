using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.World.Detail;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: deterministic build context for Redrock Pit. Mirrors <c>CityContext</c>:
    /// Core meshes merged by 24 m ground square, Middle Ring by 8 angular sectors, Far by 4.
    /// All merged meshes stay readable (<c>UploadMeshData(false)</c>) for ray-tracing merge.
    /// </summary>
    public sealed class MarsContext
    {
        public Transform Root, Structures, Props, Background, Gameplay;
        public bool Editor;
        public readonly List<Mesh> MergedMeshes = new List<Mesh>();
        public Texture Minimap;
        public readonly List<Light> StaticLights = new List<Light>();

        public int Solids { get; private set; }
        public int Merged { get; private set; }
        public int BadNormals { get; private set; }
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

        /// <summary>Renderers that get their surface at the end: the maps are still being drawn on worker threads meanwhile.</summary>
        private readonly List<(Renderer r, MarsMat m)> _late = new List<(Renderer, MarsMat)>();
        public void Later(Renderer r, MarsMat m) => _late.Add((r, m));

        public Material Mat(MarsMat m) => MarsMaterials.Get(m);
        public Material WorldMat(MarsMat m) => MarsMaterials.World(m);

        public System.Random Rng(string part)
        {
            unchecked
            {
                int h = 433;
                foreach (char ch in part) h = h * 31 + ch;
                return new System.Random(h);
            }
        }

        public BoxCollider Solid(Transform parent, string name, Vector3 center, Vector3 size, SurfaceType s, MarsMat? look = null) =>
            Solid(parent, name, center, size, Quaternion.identity, s, look, false);

        public BoxCollider Solid(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rot, SurfaceType s, MarsMat? look, bool own = false)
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
                go.AddComponent<MeshFilter>().sharedMesh = MarsShape.UnitCube;
                Later(go.AddComponent<MeshRenderer>(), look.Value);
            }
            else
            {
                DrawBox(look.Value, center, size, rot);
            }
            return box;
        }

        public void Draw(MarsMat m, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri, List<Color32> col = null, int zoneOverride = -1)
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

        public void DrawBox(MarsMat m, Vector3 center, Vector3 size, Quaternion rot, Color32? tint = null, int zone = -1)
        {
            var shape = new MarsShape();
            shape.Bevel(m, center, size, rot, Mathf.Min(0.045f, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.2f));
            shape.FlushTo(this, zone);
        }

        public void DrawMesh(MarsMat m, Mesh mesh, Matrix4x4 at, int zone = -1)
        {
            if (mesh == null) return;
            var mv = mesh.vertices;
            var mn = mesh.normals;
            var muv = mesh.uv;
            var mc = mesh.colors32;
            var mt = mesh.triangles;
            var b = BatchOf(m, at.MultiplyPoint3x4(mesh.bounds.center), zone);
            int first = b.v.Count;
            var normMat = at.inverse.transpose;
            bool flip = at.determinant < 0f;
            for (int i = 0; i < mv.Length; i++)
            {
                b.v.Add(at.MultiplyPoint3x4(mv[i]));
                b.n.Add(i < mn.Length ? normMat.MultiplyVector(mn[i]).normalized : Vector3.up);
                b.uv.Add(i < muv.Length ? muv[i] : Vector2.zero);
            }
            if (mc != null && mc.Length == mv.Length)
            {
                while (b.c.Count < first) b.c.Add(new Color32(255, 255, 255, 255));
                b.c.AddRange(mc);
            }
            else if (b.c.Count > 0)
            {
                while (b.c.Count < b.v.Count) b.c.Add(new Color32(255, 255, 255, 255));
            }
            for (int i = 0; i < mt.Length; i += 3)
            {
                b.tri.Add(first + mt[i]);
                b.tri.Add(first + mt[flip ? i + 2 : i + 1]);
                b.tri.Add(first + mt[flip ? i + 1 : i + 2]);
            }
        }

        public bool PlaceDetailModel(Transform parent, string id, Vector3 pos, Quaternion rot, float scale = 1f, bool castShadow = false)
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
            r.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return true;
        }

        private Batch BatchOf(MarsMat m, Vector3 at, int zoneOverride)
        {
            int zone = zoneOverride >= 0 ? zoneOverride
                : (Mathf.Abs(at.x) > 52f || Mathf.Abs(at.z) > 50f) ? (Mathf.Max(Mathf.Abs(at.x), Mathf.Abs(at.z)) > 190f ? 2 : 1) : 0;
            // zones 3 and 4 are small things: culled far off, left out of ray tracing (3 also casts no shadow)
            const float cell = 48f;
            (int, int, int, int) key = zone == 0 || zone >= 3
                ? ((int)m, zone, Mathf.FloorToInt(at.x / cell), Mathf.FloorToInt(at.z / cell))
                : ((int)m, zone, Sector(at, zone == 1 ? 8 : 4), 0);
            if (!_batches.TryGetValue(key, out var b)) _batches[key] = b = new Batch();
            return b;
        }

        private static int Sector(Vector3 at, int n) =>
            Mathf.Clamp((int)((Mathf.Atan2(at.z, at.x) / (2f * Mathf.PI) + 0.5f) * n), 0, n - 1);

        public void Finish()
        {
            string[] zones = { "Core", "Ring", "Far", "Grit", "Small" };
            var homes = new Transform[5];
            for (int i = 0; i < 5; i++) homes[i] = Child(i == 1 || i == 2 ? Background : Structures, "Merged" + zones[i]);
            foreach (var kv in _batches)
            {
                var b = kv.Value;
                if (b.tri.Count == 0) continue;
                var matEnum = (MarsMat)kv.Key.mat;
                string name = $"{zones[kv.Key.zone]}_{matEnum}_{kv.Key.a}_{kv.Key.b}";
                var mesh = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(b.v);
                // the last net: no zero or broken normal reaches the card
                for (int i = 0; i < b.n.Count; i++) if (!(b.n[i].sqrMagnitude > 0.5f)) { b.n[i] = Vector3.up; BadNormals++; }
                mesh.SetNormals(b.n);
                mesh.SetUVs(0, b.uv);
                if (b.c.Count == b.v.Count) mesh.SetColors(b.c);
                mesh.SetTriangles(b.tri, 0);
                mesh.RecalculateBounds();
                if (kv.Key.zone != 2) mesh.RecalculateTangents();
                if (!Editor) mesh.UploadMeshData(false);
                MergedMeshes.Add(mesh);

                var go = new GameObject(name);
                go.transform.SetParent(homes[kv.Key.zone], false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Mat(matEnum);
                if (kv.Key.zone == 2 || kv.Key.zone == 3 || matEnum == MarsMat.GlassDirty || matEnum == MarsMat.GlassGrow)
                    r.shadowCastingMode = ShadowCastingMode.Off;
                if (kv.Key.zone == 1 || kv.Key.zone == 2) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                if (kv.Key.zone >= 3)
                {
                    r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(0.22f, new Renderer[] { r }) });
                    lod.RecalculateBounds();
                }
                Merged++;
                Triangles += b.tri.Count / 3;
            }
            _batches.Clear();
            foreach (var (r, m) in _late) if (r != null) r.sharedMaterial = WorldMat(m);
            _late.Clear();
        }

        public static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }

    /// <summary>Procedural faceted shape builder for Redrock Pit: avoids plain boxes in view.</summary>
    public sealed partial class MarsShape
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

        public static void ForgetUnitCube()
        {
            if (s_unitCube != null && Application.isPlaying) Object.Destroy(s_unitCube);
            s_unitCube = null;
        }

        public static Mesh UnitCube
        {
            get
            {
                if (s_unitCube != null) return s_unitCube;
                var s = new MarsShape();
                s.Box(MarsMat.Concrete, Vector3.zero, Vector3.one, Quaternion.identity);
                s_unitCube = s.ToMesh(MarsMat.Concrete, "MarsUnitCube");
                return s_unitCube;
            }
        }

        private Part Of(MarsMat m)
        {
            if (!_parts.TryGetValue((int)m, out var p)) _parts[(int)m] = p = new Part();
            return p;
        }

        public void Quad(MarsMat m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color32? col = null)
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

        public void Box(MarsMat m, Vector3 center, Vector3 size, Quaternion rot, Color32? col = null)
        {
            Vector3 h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 d = Faces[f], up = f == 2 || f == 3 ? Vector3.forward : Vector3.up, side = Vector3.Cross(d, up);
                Vector3 a = center + rot * Vector3.Scale(d - side - up, h);
                Vector3 b = center + rot * Vector3.Scale(d + side - up, h);
                Vector3 c = center + rot * Vector3.Scale(d + side + up, h);
                Vector3 dd = center + rot * Vector3.Scale(d - side + up, h);
                Quad(m, a, b, c, dd, rot * d, col);
            }
        }

        public void Strut(MarsMat m, Vector3 a, Vector3 b, float width, float height = 0f, Color32? col = null)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var q = Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.94f * len ? Vector3.right : Vector3.up);
            Box(m, (a + b) * 0.5f, new Vector3(width, height > 0f ? height : width, len), q, col);
        }

        public void Cylinder(MarsMat m, Vector3 a, Vector3 b, float r0, float r1, int sides = 10, bool cap = true, Color32? col = null)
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
                float slope = (r0 - r1) / len;
                Vector3 n0 = (d0 + ax * slope).normalized, n1 = (d1 + ax * slope).normalized;
                int s0 = p.v.Count;
                Quad(m, p0, p1, p2, p3, (n0 + n1).normalized, cc);
                p.n[s0] = n0; p.n[s0 + 1] = n1; p.n[s0 + 2] = n1; p.n[s0 + 3] = n0;
                if (cap && i >= 0)
                {
                    int o = p.v.Count;
                    p.v.Add(b); p.n.Add(ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.v.Add(p3); p.n.Add(ax); p.uv.Add(new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)) * r1); p.c.Add(cc);
                    p.v.Add(p2); p.n.Add(ax); p.uv.Add(new Vector2(Mathf.Cos(t1), Mathf.Sin(t1)) * r1); p.c.Add(cc);
                    p.tri.Add(o); p.tri.Add(o + 1); p.tri.Add(o + 2);
                    int o2 = p.v.Count;
                    p.v.Add(a); p.n.Add(-ax); p.uv.Add(Vector2.zero); p.c.Add(cc);
                    p.v.Add(p1); p.n.Add(-ax); p.uv.Add(new Vector2(Mathf.Cos(t1), Mathf.Sin(t1)) * r0); p.c.Add(cc);
                    p.v.Add(p0); p.n.Add(-ax); p.uv.Add(new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)) * r0); p.c.Add(cc);
                    p.tri.Add(o2); p.tri.Add(o2 + 1); p.tri.Add(o2 + 2);
                }
            }
        }

        /// <summary>Flanged industrial pipe run with bolted collars every ~3.2 m.</summary>
        public void FlangedPipe(MarsMat pipeMat, MarsMat flangeMat, Vector3 a, Vector3 b, float radius, int sides = 10)
        {
            Cylinder(pipeMat, a, b, radius, radius, sides, true);
            float len = Vector3.Distance(a, b);
            int rings = Mathf.Max(2, Mathf.FloorToInt(len / 3.2f) + 1);
            Vector3 dir = (b - a).normalized;
            for (int i = 0; i < rings; i++)
            {
                float t = rings == 1 ? 0.5f : i / (float)(rings - 1);
                Vector3 c = Vector3.Lerp(a + dir * 0.15f, b - dir * 0.15f, t);
                Cylinder(flangeMat, c - dir * 0.06f, c + dir * 0.06f, radius * 1.28f, radius * 1.28f, sides, true);
            }
        }

        /// <summary>Displaced stratified Martian boulder sunk below ground so edges read as fractured ironstone.</summary>
        public void Boulder(MarsMat m, Vector3 baseCenter, float radius, float heightScale, System.Random rng, int rings = 4, int segs = 9)
        {
            var p = Of(m);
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
                    float strata = 0.86f + 0.14f * Mathf.Sin(v * 14f + phase);
                    float lump = 0.80f + 0.34f * (float)rng.NextDouble();
                    float rr = radius * cr * strata * lump;
                    float x = Mathf.Cos(a) * rr;
                    float z = Mathf.Sin(a) * rr;
                    float y = sy * radius * (0.85f + 0.18f * (float)rng.NextDouble());
                    grid[r, s] = baseCenter + new Vector3(x, y, z);
                }
            }
            for (int r = 0; r < rings; r++)
            {
                float ao = Mathf.Lerp(0.62f, 1.0f, r / (float)rings);
                var col = new Color32((byte)(255 * ao), (byte)(240 * ao), (byte)(228 * ao), 255);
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

        /// <summary>Sagged white tarpaulin canopy suspended between four corner anchors.</summary>
        public void CatenaryTarp(MarsMat m, Vector3 p00, Vector3 p10, Vector3 p11, Vector3 p01, float sag, int nx = 6, int nz = 6)
        {
            Vector3 At(float u, float v)
            {
                Vector3 a = Vector3.Lerp(p00, p10, u);
                Vector3 b = Vector3.Lerp(p01, p11, u);
                Vector3 q = Vector3.Lerp(a, b, v);
                float drop = sag * Mathf.Sin(u * Mathf.PI) * (0.35f + 0.65f * Mathf.Sin(v * Mathf.PI));
                q.y -= drop;
                return q;
            }
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    float u0 = x / (float)nx, u1 = (x + 1) / (float)nx;
                    float v0 = z / (float)nz, v1 = (z + 1) / (float)nz;
                    Vector3 a = At(u0, v0), b = At(u1, v0), c = At(u1, v1), d = At(u0, v1);
                    Vector3 n = Vector3.Cross(b - a, d - a).normalized;
                    if (n.y < 0f) n = -n;
                    Quad(m, a, b, c, d, n);
                    Quad(m, d, c, b, a, -n);
                }
        }

        public void FlushTo(MarsContext ctx, int zone = -1)
        {
            foreach (var kv in _parts)
            {
                var p = kv.Value;
                ctx.Draw((MarsMat)kv.Key, p.v, p.n, p.uv, p.tri, p.c, zone);
            }
        }

        public Mesh ToMesh(MarsMat m, string name)
        {
            var p = Of(m);
            var mesh = new Mesh { name = name, indexFormat = p.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(p.v);
            mesh.SetNormals(p.n);
            mesh.SetUVs(0, p.uv);
            if (p.c.Count == p.v.Count) mesh.SetColors(p.c);
            mesh.SetTriangles(p.tri, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
