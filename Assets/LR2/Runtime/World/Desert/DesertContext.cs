using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Desert
{
    /// <summary>Material slots for the Desert map (22 entries, matching the Manhattan budget).</summary>
    public enum DesertMat
    {
        Sand, SandPacked, WadiSilt, Sandstone,
        AdobeWall, AdobePlaster, AdobeDark,
        Concrete, AsphaltWorn, Timber,
        SteelRust, SteelDark, OilTank, Corrugated,
        BurntMetal, Rubber, ClothOchre, ClothIndigo,
        ClothCream, Sandbag, LampWarm, LampRed,
        Count
    }

    public sealed class DesertContext
    {
        public Transform Root, Structures, Props, Background, Gameplay;
        public bool Editor;

        public Material Mat(DesertMat m) => DesertMaterials.Get(m);
        public Material WorldMat(DesertMat m) => DesertMaterials.World(m);

        public System.Random Rng(string part)
        {
            unchecked
            {
                int h = 432;
                foreach (char ch in part) h = h * 31 + ch;
                return new System.Random(h);
            }
        }

        public BoxCollider Solid(Transform parent, string name, Vector3 centre, Vector3 size, SurfaceType s, DesertMat? look) =>
            Solid(parent, name, centre, size, Quaternion.identity, s, look, false);

        public BoxCollider Solid(Transform parent, string name, Vector3 centre, Vector3 size, Quaternion turn, SurfaceType s, DesertMat? look, bool own = false)
        {
            if (DesertLand.Owns(parent, name)) return null;   // the land builds these itself (culvert, rocks of the riverbed)
            var go = new GameObject(name);
            var t = go.transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(centre, turn);
            t.localScale = size;
            go.layer = LR2Layers.Default;
            var box = go.AddComponent<BoxCollider>();
            go.AddComponent<SurfaceIdentifier>().surface = s;
            Solids++;
            if (look == null) return box;
            float thin = Mathf.Min(size.x, size.z), len = Mathf.Max(size.x, size.z);
            bool wall = turn == Quaternion.identity && thin <= 0.65f && len >= 0.8f && size.y >= 0.8f;
            if (own || wall)
            {
                go.AddComponent<MeshFilter>().sharedMesh = DesertMeshes.UnitCube;
                go.AddComponent<MeshRenderer>().sharedMaterial = WorldMat(look.Value);
                OwnRenderers++;
            }
            else
            {
                Draw(look.Value, DesertMeshes.Box(size, centre), Matrix4x4.TRS(centre, turn, Vector3.one));
            }
            return box;
        }

        public int Solids { get; private set; }
        public int OwnRenderers { get; private set; }
        public int Merged { get; private set; }
        public long Triangles { get; private set; }
        public readonly List<Mesh> MergedMeshes = new List<Mesh>();
        /// <summary>Still things in squares with distance steps.</summary>
        public readonly LR2MapCells Cells = new LR2MapCells(30f, 38f, 68f);
        public readonly LR2MeshCook Cook = new LR2MeshCook();

        private sealed class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>(4096), n = new List<Vector3>(4096);
            public readonly List<Vector2> uv = new List<Vector2>(4096);
            public readonly List<Color32> c = new List<Color32>();
            public readonly List<int> tri = new List<int>(8192);
        }
        private sealed class Read { public Vector3[] v, n; public Vector2[] uv; public Color32[] c; public int[] tri; }

        private readonly SortedDictionary<(int mat, int zone, int a, int b), Batch> _batches = new SortedDictionary<(int, int, int, int), Batch>();
        private readonly Dictionary<Mesh, Read> _read = new Dictionary<Mesh, Read>();
        private const float Square = 24f;

        public void Draw(DesertMat m, Mesh mesh, Matrix4x4 at, bool far = false)
        {
            if (DesertLand.Owns(m, mesh, at)) return;
            if (mesh == null) return;
            if (!_read.TryGetValue(mesh, out var r))
            {
                r = new Read { v = mesh.vertices, n = mesh.normals, uv = mesh.uv, c = mesh.colors32, tri = mesh.triangles };
                if (r.n.Length != r.v.Length) { mesh.RecalculateNormals(); r.n = mesh.normals; }
                _read[mesh] = r;
            }
            Add(BatchOf(m, at.MultiplyPoint3x4(mesh.bounds.center), far), r.v, r.n, r.uv, r.c, r.tri, at);
        }

        public void DrawRaw(DesertMat m, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri, List<Color32> col = null, bool far = false)
        {
            if (v.Count == 0 || tri.Count == 0) return;
            Vector3 lo = v[0], hi = v[0];
            for (int i = 1; i < v.Count; i++) { lo = Vector3.Min(lo, v[i]); hi = Vector3.Max(hi, v[i]); }
            var b = BatchOf(m, (lo + hi) * 0.5f, far);
            int first = b.v.Count;
            b.v.AddRange(v); b.n.AddRange(n); b.uv.AddRange(uv);
            if (col != null && col.Count == v.Count)
            {
                while (b.c.Count < first) b.c.Add(new Color32(255, 255, 255, 255));
                b.c.AddRange(col);
            }
            else if (b.c.Count > 0) while (b.c.Count < b.v.Count) b.c.Add(new Color32(255, 255, 255, 255));
            for (int i = 0; i < tri.Count; i++) b.tri.Add(first + tri[i]);
        }

        private Batch BatchOf(DesertMat m, Vector3 at, bool far)
        {
            (int, int, int, int) key;
            if (far) key = ((int)m, 2, Sector(at, 4), 0);
            else if (Mathf.Abs(at.x) > 56f || Mathf.Abs(at.z) > 52f) key = ((int)m, 1, Sector(at, 8), 0);
            else key = ((int)m, 0, Mathf.FloorToInt(at.x / Square), Mathf.FloorToInt(at.z / Square));
            if (!_batches.TryGetValue(key, out var b)) _batches[key] = b = new Batch();
            return b;
        }

        private static int Sector(Vector3 at, int n) => Mathf.Clamp((int)((Mathf.Atan2(at.z, at.x) / (2f * Mathf.PI) + 0.5f) * n), 0, n - 1);

        private static void Add(Batch b, Vector3[] v, Vector3[] n, Vector2[] uv, Color32[] c, int[] tri, Matrix4x4 at)
        {
            int first = b.v.Count;
            var turn = at.inverse.transpose;
            bool flip = at.determinant < 0f;
            for (int i = 0; i < v.Length; i++)
            {
                b.v.Add(at.MultiplyPoint3x4(v[i]));
                b.n.Add(turn.MultiplyVector(n[i]).normalized);
                b.uv.Add(i < uv.Length ? uv[i] : Vector2.zero);
            }
            if (c != null && c.Length == v.Length)
            {
                while (b.c.Count < first) b.c.Add(new Color32(255, 255, 255, 255));
                b.c.AddRange(c);
            }
            else if (b.c.Count > 0) while (b.c.Count < b.v.Count) b.c.Add(new Color32(255, 255, 255, 255));
            for (int i = 0; i < tri.Length; i += 3)
            {
                b.tri.Add(first + tri[i]);
                b.tri.Add(first + tri[flip ? i + 2 : i + 1]);
                b.tri.Add(first + tri[flip ? i + 1 : i + 2]);
            }
        }

        public void Finish()
        {
            string[] zones = { "Core", "Ring", "Far" };
            var homes = new Transform[3];
            for (int i = 0; i < 3; i++) homes[i] = Child(i == 0 ? Structures : Background, "Merged" + zones[i]);
            foreach (var kv in _batches)
            {
                var b = kv.Value;
                if (b.tri.Count == 0) continue;
                var matEnum = (DesertMat)kv.Key.mat;
                string name = $"{zones[kv.Key.zone]}_{matEnum}_{kv.Key.a}_{kv.Key.b}";
                var mesh = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv);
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
                if (kv.Key.zone == 2) r.shadowCastingMode = ShadowCastingMode.Off;
                Merged++;
                Triangles += b.tri.Count / 3;
            }
            _batches.Clear();
            _read.Clear();
        }

        public static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }

    public static class DesertMeshes
    {
        private static Mesh s_cube;
        public static Mesh UnitCube
        {
            get
            {
                if (s_cube != null) return s_cube;
                s_cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                if (s_cube == null) s_cube = Box(Vector3.one, Vector3.zero);
                return s_cube;
            }
        }

        private static readonly Vector3[] Faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        public static Mesh Box(Vector3 size, Vector3 world)
        {
            var v = new Vector3[24]; var n = new Vector3[24]; var uv = new Vector2[24]; var tri = new int[36];
            Vector3 h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 d = Faces[f], up = f == 2 || f == 3 ? Vector3.forward : Vector3.up, side = Vector3.Cross(d, up);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 p = Vector3.Scale(d + side * (k == 1 || k == 2 ? 1f : -1f) + up * (k >= 2 ? 1f : -1f), h);
                    v[f * 4 + k] = p; n[f * 4 + k] = d;
                    Vector3 w = p + world;
                    uv[f * 4 + k] = new Vector2(Vector3.Dot(w, side), Vector3.Dot(w, up));
                }
                int i = f * 6, a = f * 4;
                tri[i] = a; tri[i + 1] = a + 2; tri[i + 2] = a + 1; tri[i + 3] = a; tri[i + 4] = a + 3; tri[i + 5] = a + 2;
            }
            var m = new Mesh { name = "desert box" };
            m.vertices = v; m.normals = n; m.uv = uv; m.triangles = tri;
            m.RecalculateBounds();
            return m;
        }

        public static Mesh WornBlock(Vector3 size, float chip, int seed)
        {
            var m = Box(size, new Vector3(seed * 0.41f, seed * 0.23f, seed * 0.57f));
            var v = m.vertices;
            var rng = new System.Random(seed);
            var offs = new Vector3[8];
            for (int i = 0; i < 8; i++)
                offs[i] = new Vector3(((float)rng.NextDouble() - 0.5f) * chip, ((float)rng.NextDouble() - 0.5f) * chip * 0.5f, ((float)rng.NextDouble() - 0.5f) * chip);
            for (int i = 0; i < v.Length; i++)
            {
                int corner = (v[i].x > 0f ? 1 : 0) | (v[i].y > 0f ? 2 : 0) | (v[i].z > 0f ? 4 : 0);
                v[i] += offs[corner];
            }
            m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        public static Mesh Cylinder(float rBottom, float rTop, float height, int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int r = 0; r <= 1; r++)
            {
                float y = r * height, rad = r == 0 ? rBottom : rTop;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                    v.Add(new Vector3(cx * rad, y, cz * rad));
                    n.Add(new Vector3(cx, 0f, cz));
                    uv.Add(new Vector2(s / (float)sides * Mathf.PI * (rBottom + rTop), y));
                }
            }
            int st = sides + 1;
            for (int s = 0; s < sides; s++)
            {
                t.Add(s); t.Add(s + st); t.Add(s + 1);
                t.Add(s + 1); t.Add(s + st); t.Add(s + st + 1);
            }
            int tc = v.Count;
            v.Add(new Vector3(0f, height, 0f)); n.Add(Vector3.up); uv.Add(new Vector2(0.5f, 0.5f));
            for (int s = 0; s < sides; s++) { t.Add(tc); t.Add(st + s + 1); t.Add(st + s); }
            var m = new Mesh { name = "desert cyl" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh Boulder(float rx, float ry, float rz, int seed)
        {
            const int Rings = 4, Sides = 8;
            var rng = new System.Random(seed);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int r = 0; r <= Rings; r++)
            {
                float phi = Mathf.PI * r / Rings, sp = Mathf.Sin(phi), cp = Mathf.Cos(phi);
                for (int s = 0; s <= Sides; s++)
                {
                    float th = 2f * Mathf.PI * s / Sides;
                    float j = r == 0 || r == Rings ? 1f : 0.78f + (float)rng.NextDouble() * 0.4f;
                    v.Add(new Vector3(Mathf.Cos(th) * sp * rx * j, cp * ry * (cp < 0f ? 0.55f : 1f) * j, Mathf.Sin(th) * sp * rz * j));
                    uv.Add(new Vector2(s / (float)Sides * 2f, r / (float)Rings * 2f));
                }
            }
            int st = Sides + 1;
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Sides; s++)
                {
                    int i0 = r * st + s, i1 = i0 + 1, i2 = i0 + st, i3 = i2 + 1;
                    t.Add(i0); t.Add(i1); t.Add(i2);
                    t.Add(i1); t.Add(i3); t.Add(i2);
                }
            var m = new Mesh { name = "desert rock" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Sagging cloth canopy strip spanning width (x) and length (z) for the market street roof.</summary>
        public static Mesh ClothStrip(float width, float length, float sag, string name)
        {
            const int NX = 6, NZ = 4;
            var v = new Vector3[(NX + 1) * (NZ + 1)];
            var uv = new Vector2[v.Length];
            var t = new List<int>(NX * NZ * 6);
            for (int z = 0; z <= NZ; z++)
                for (int x = 0; x <= NX; x++)
                {
                    float fx = x / (float)NX, fz = z / (float)NZ;
                    float drop = Mathf.Sin(fx * Mathf.PI) * sag + Mathf.Sin(fz * Mathf.PI) * sag * 0.35f;
                    int i = z * (NX + 1) + x;
                    v[i] = new Vector3((fx - 0.5f) * width, -drop, (fz - 0.5f) * length);
                    uv[i] = new Vector2(fx, fz);
                }
            for (int z = 0; z < NZ; z++)
                for (int x = 0; x < NX; x++)
                {
                    int i0 = z * (NX + 1) + x, i1 = i0 + 1, i2 = i0 + NX + 1, i3 = i2 + 1;
                    t.Add(i0); t.Add(i2); t.Add(i1);
                    t.Add(i1); t.Add(i2); t.Add(i3);
                }
            var m = new Mesh { name = name };
            m.vertices = v; m.uv = uv; m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
