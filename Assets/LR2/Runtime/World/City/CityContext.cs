using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.City
{
    /// <summary>The materials of the city. At most 24: every one more is another draw per square and another ray tracing record.</summary>
    public enum CityMat
    {
        Brick, BrickDark, Limestone, Brownstone, Concrete, Asphalt, Sidewalk, Glass, GlassLit, WindowFar,
        MetalDark, MetalRust, PaintYellow, Wood, Tin, Rubble, Screen, LampWarm, LampRed,
        /// <summary>Inner walls and ceilings.</summary>
        Plaster,
        /// <summary>Tiles of the station.</summary>
        Tile,
        /// <summary>Old asphalt between houses, which sees little of the sky; dirty water a hand deep on the floor of the station.</summary>
        YardAsphalt, Flood,
        Count
    }

    /// <summary>What a lane builds with. Same calls, same names and the same order in every run: network ids and replays hang on them.</summary>
    public sealed class CityContext
    {
        public Transform Root, Structures, Props, Background, Gameplay;
        /// <summary>True in the editor bake: no DontSave, no Destroy, no coroutines.</summary>
        public bool Editor;

        /// <summary>For drawn meshes: reads UV0 in METRES (the material knows how large its picture is).</summary>
        public Material Mat(CityMat m) => CityMaterials.Get(m);
        /// <summary>For scaled unit cubes: the same surface laid out in world metres (triplanar), so nothing stretches and a broken wall keeps
        /// its picture.</summary>
        public Material WorldMat(CityMat m) => CityMaterials.World(m);

        /// <summary>A random row of its own for every part, so that a change in one part does not move another.</summary>
        public System.Random Rng(string part)
        {
            unchecked
            {
                int h = 426;
                foreach (char c in part) h = h * 31 + c;
                return new System.Random(h);
            }
        }

        /// <summary>
        /// Something that stops feet and rounds: a unit cube with a BoxCollider, scaled. Upright boxes up to 0.65 m thick are walls to
        /// <see cref="WallBreach"/> (they take holes), so they keep a renderer of their own; everything else is drawn merged.
        /// <paramref name="look"/> null: no picture, the architecture draws it.
        /// </summary>
        public BoxCollider Solid(Transform parent, string name, Vector3 centre, Vector3 size, SurfaceType s, CityMat? look) =>
            Solid(parent, name, centre, size, Quaternion.identity, s, look, false);

        /// <param name="own">Its own renderer in any case (a sheet panel, a piece an event takes away).</param>
        /// <param name="lining">Another surface on the face that looks to <paramref name="inside"/> (an axis): plaster in the room, brick on the
        /// street. One box, one collider. When the wall breaks it is drawn with its first material alone: the plaster has come off.</param>
        public BoxCollider Solid(Transform parent, string name, Vector3 centre, Vector3 size, Quaternion turn, SurfaceType s, CityMat? look, bool own,
            CityMat? lining = null, Vector3 inside = default)
        {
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
                bool two = lining != null && lining != look;
                go.AddComponent<MeshFilter>().sharedMesh = two ? CityMeshes.LinedCube(inside) : CityMeshes.UnitCube;
                var r = go.AddComponent<MeshRenderer>();
                if (two) r.sharedMaterials = new[] { WorldMat(look.Value), WorldMat(lining.Value) };
                else r.sharedMaterial = WorldMat(look.Value);
                OwnRenderers++;
            }
            else Draw(look.Value, CityMeshes.Box(size, centre), Matrix4x4.TRS(centre, turn, Vector3.one));
            return box;
        }

        public int Solids { get; private set; }
        public int OwnRenderers { get; private set; }
        public int Merged { get; private set; }
        public long Triangles { get; private set; }

        // ------------------------------------------------------------------------------------------------ merging

        private sealed class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>(4096), n = new List<Vector3>(4096);
            public readonly List<Vector2> uv = new List<Vector2>(4096);
            public readonly List<Color32> c = new List<Color32>();
            public readonly List<int> tri = new List<int>(8192);
        }
        private sealed class Read
        {
            public Vector3[] v, n; public Vector2[] uv; public Color32[] c; public int[] tri;
        }
        private readonly SortedDictionary<(int mat, int zone, int a, int b), Batch> _batches = new SortedDictionary<(int, int, int, int), Batch>();
        private readonly Dictionary<Mesh, Read> _read = new Dictionary<Mesh, Read>();
        private const float Square = 24f;

        /// <summary>Visual only, merged at <see cref="Finish"/>: near things by ground squares of 24 m, the ring round the play area by 8
        /// directions, the far city by 4, each with one mesh per material. The mesh needs readable vertices, normals and UV0 in metres; vertex
        /// colours are kept. A mesh may be used many times.</summary>
        public void Draw(CityMat m, Mesh mesh, Matrix4x4 at, bool far = false)
        {
            if (mesh == null) return;
            if (!_read.TryGetValue(mesh, out var r))
            {
                r = new Read { v = mesh.vertices, n = mesh.normals, uv = mesh.uv, c = mesh.colors32, tri = mesh.triangles };
                if (r.n.Length != r.v.Length) { mesh.RecalculateNormals(); r.n = mesh.normals; }
                _read[mesh] = r;
            }
            Add(BatchOf(m, at.MultiplyPoint3x4(mesh.bounds.center), far), r.v, r.n, r.uv, r.c, r.tri, at);
        }

        /// <summary>The same for geometry that is made in place, in world metres, without a Mesh in between.</summary>
        public void Draw(CityMat m, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri, bool far = false)
        {
            if (v.Count == 0) return;
            Vector3 lo = v[0], hi = v[0];
            foreach (var p in v) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            var b = BatchOf(m, (lo + hi) * 0.5f, far);
            int first = b.v.Count;
            b.v.AddRange(v); b.n.AddRange(n); b.uv.AddRange(uv);
            if (b.c.Count > 0) while (b.c.Count < b.v.Count) b.c.Add(new Color32(255, 255, 255, 255));
            foreach (int i in tri) b.tri.Add(first + i);
        }

        private Batch BatchOf(CityMat m, Vector3 at, bool far)
        {
            (int, int, int, int) key;
            if (far) key = ((int)m, 2, Sector(at, 4), 0);
            else if (Mathf.Abs(at.x) > 62f || Mathf.Abs(at.z) > 66f) key = ((int)m, 1, Sector(at, 8), 0);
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

        /// <summary>Makes the merged meshes. In the bake the editor saves <see cref="MergedMeshes"/> as assets.</summary>
        public readonly List<Mesh> MergedMeshes = new List<Mesh>();

        public void Finish()
        {
            string[] zones = { "Core", "Ring", "Far" };
            var homes = new Transform[3];
            for (int i = 0; i < 3; i++) homes[i] = Child(i == 0 ? Structures : Background, "Merged" + zones[i]);
            foreach (var kv in _batches)
            {
                var b = kv.Value;
                if (b.tri.Count == 0) continue;
                string name = $"{zones[kv.Key.zone]}_{(CityMat)kv.Key.mat}_{kv.Key.a}_{kv.Key.b}";
                var mesh = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(b.v);
                mesh.SetNormals(b.n);
                mesh.SetUVs(0, b.uv);
                if (b.c.Count == b.v.Count) mesh.SetColors(b.c);
                mesh.SetTriangles(b.tri, 0);
                mesh.RecalculateBounds();
                if (kv.Key.zone < 2) mesh.RecalculateTangents();
                if (!Editor) mesh.UploadMeshData(false);      // stays readable: the ray tracing merge reads it
                MergedMeshes.Add(mesh);
                var go = new GameObject(name);
                go.transform.SetParent(homes[kv.Key.zone], false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Mat((CityMat)kv.Key.mat);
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

    /// <summary>Small meshes everybody needs.</summary>
    public static class CityMeshes
    {
        private static Mesh s_cube;
        /// <summary>Unity's own cube: 24 corners, 1 m.</summary>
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

        private static readonly Mesh[] s_lined = new Mesh[4];
        /// <summary>The unit cube with the face towards <paramref name="inside"/> as a second part.</summary>
        public static Mesh LinedCube(Vector3 inside)
        {
            int k = inside.x > 0.5f ? 0 : inside.x < -0.5f ? 1 : inside.z > 0.5f ? 2 : 3;
            if (s_lined[k] != null) return s_lined[k];
            var m = Box(Vector3.one, Vector3.zero);
            var t = m.triangles;
            var n = m.normals;
            List<int> outer = new List<int>(30), inner = new List<int>(6);
            for (int i = 0; i < t.Length; i++) (Vector3.Dot(n[t[i]], inside) > 0.9f ? inner : outer).Add(t[i]);
            m.name = "lined wall " + k;
            m.subMeshCount = 2;
            m.SetTriangles(outer, 0);
            m.SetTriangles(inner, 1);
            m.RecalculateTangents();
            return s_lined[k] = m;
        }

        private static readonly Vector3[] Faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        /// <summary>A box round the origin with UV0 in metres. <paramref name="world"/> (its later place) shifts the picture, so that two boxes
        /// side by side do not show the same piece of it.</summary>
        public static Mesh Box(Vector3 size, Vector3 world)
        {
            var v = new Vector3[24]; var n = new Vector3[24]; var uv = new Vector2[24]; var tri = new int[36];
            Vector3 h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 d = Faces[f], up = f == 2 || f == 3 ? Vector3.forward : Vector3.up, side = Vector3.Cross(d, up);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 p = d + side * (k == 1 || k == 2 ? 1f : -1f) + up * (k >= 2 ? 1f : -1f);
                    p = Vector3.Scale(p, h);
                    v[f * 4 + k] = p; n[f * 4 + k] = d;
                    Vector3 w = p + world;
                    uv[f * 4 + k] = new Vector2(Vector3.Dot(w, side), Vector3.Dot(w, up));
                }
                int i = f * 6, a = f * 4;
                tri[i] = a; tri[i + 1] = a + 2; tri[i + 2] = a + 1; tri[i + 3] = a; tri[i + 4] = a + 3; tri[i + 5] = a + 2;
            }
            var m = new Mesh { name = "box" };
            m.vertices = v; m.normals = n; m.uv = uv; m.triangles = tri;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>True when the first triangle's winding agrees with its normal (Unity: clockwise seen from outside).</summary>
        public static bool WoundRight(Mesh m)
        {
            var v = m.vertices; var t = m.triangles; var n = m.normals;
            return Vector3.Dot(Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]), n[t[0]]) > 0f;
        }
    }
}
