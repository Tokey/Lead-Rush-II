using System;
using System.Collections.Generic;
using LR2.World.Detail;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Desert
{
    /// <summary>Surfaces of the oil field: the game's photographed detail materials and tinted copies of them.</summary>
    internal enum Oil { Rust, Steel, Dark, Tin, Concrete, Wood, Rubber, Yellow, Cream, Olive, Red, Soot, Canvas, Sack, Blue, Glass, Lamp, Render, Count }

    internal static class OilMats
    {
        private static readonly Material[] s_mats = new Material[(int)Oil.Count];
        private static readonly Material[] s_moving = new Material[(int)Oil.Count];

        public static void Forget()
        {
            System.Array.Clear(s_mats, 0, s_mats.Length);
            System.Array.Clear(s_moving, 0, s_moving.Length);
        }

        public static Material Get(DesertContext c, Oil m)
        {
            var had = s_mats[(int)m];
            if (had != null) return had;
            Material made;
            switch (m)
            {
                case Oil.Rust: made = Shared("M_LR2_TR_RustPaint"); break;
                case Oil.Steel: made = Dull(Tint("M_LR2_RS_SteelGrey", new Color(0.50f, 0.47f, 0.42f))); break;
                case Oil.Dark: made = Tint("M_LR2_DarkMetal", new Color(0.24f, 0.22f, 0.20f)); break;
                case Oil.Tin: made = Dull(Tint("M_LR2_RS_SteelGrey", new Color(0.50f, 0.45f, 0.36f))); break;
                case Oil.Concrete: made = Tint("M_LR2_TR_WornConcrete", new Color(0.66f, 0.58f, 0.47f)); break;
                case Oil.Wood: made = Shared("M_LR2_RS_PalletWood"); break;
                case Oil.Rubber: made = Shared("M_LR2_RS_Rubber"); break;
                case Oil.Yellow: made = Tint("M_LR2_RS_SteelGrey", new Color(0.66f, 0.40f, 0.09f)); break;
                case Oil.Cream: made = Painted(Tint("M_LR2_RS_SteelGrey", new Color(0.80f, 0.68f, 0.47f))); break;
                case Oil.Render: made = TownMats.Get(TM.PlasterPale); break;
                case Oil.Olive: made = Tint("M_LR2_RS_SteelGrey", new Color(0.23f, 0.24f, 0.13f)); break;
                case Oil.Red: made = Tint("M_LR2_RS_SteelGrey", new Color(0.52f, 0.06f, 0.035f)); break;
                case Oil.Soot: made = Tint("M_LR2_TR_RustPaint", new Color(0.17f, 0.14f, 0.12f)); break;
                case Oil.Blue: made = Tint("M_LR2_RS_SteelGrey", new Color(0.17f, 0.30f, 0.32f)); break;
                case Oil.Canvas: made = Cloth(c); break;
                case Oil.Sack: made = Matte(Tint("M_LR2_TR_WornConcrete", new Color(0.62f, 0.49f, 0.30f))); break;
                case Oil.Glass: made = Shared("M_LR2_Glass_Dirty"); break;
                default: made = c.Mat(DesertMat.LampWarm); break;
            }
            if (made == null) made = c.Mat(DesertMat.SteelRust);
            return s_mats[(int)m] = made;
        }

        /// <summary>For parts that move: the same pictures laid by the mesh, not by the world, so they do not swim.</summary>
        public static Material Moving(DesertContext c, Oil m)
        {
            if (s_moving[(int)m] != null) return s_moving[(int)m];
            var from = Get(c, m);
            var wood = Shared("M_LR2_RS_PalletWood");
            if (wood == null) return from;
            var made = new Material(wood) { name = "M_DesertOil_moving_" + m };
            foreach (var p in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" })
                if (from.HasProperty(p)) { made.SetTexture(p, from.GetTexture(p)); made.SetTextureScale(p, Vector2.one * 0.6f); }
            made.SetColor("_BaseColor", from.GetColor("_BaseColor"));
            return s_moving[(int)m] = made;
        }

        private static Material Shared(string name)
        {
            var set = LR2DetailSet.Load();
            if (set != null) foreach (var m in set.materials) if (m != null && m.name == name) return m;
            return null;
        }

        private static Material Tint(string name, Color colour)
        {
            var from = Shared(name);
            if (from == null) return null;
            var m = new Material(from) { name = "M_DesertOil_" + name + "_tint" };
            m.SetColor("_BaseColor", colour);
            return m;
        }

        // old paint over steel: no mirror of the sky
        private static Material Painted(Material m)
        {
            if (m == null) return null;
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_MetallicRemapMax", 0.05f);
            m.SetFloat("_SmoothnessRemapMax", 0.22f);
            return m;
        }

        private static Material Dull(Material m)
        {
            if (m == null) return null;
            m.SetFloat("_SmoothnessRemapMax", 0.42f);
            m.SetFloat("_NormalScale", 0.7f);
            return m;
        }

        // hessian takes no shine
        private static Material Matte(Material from)
        {
            if (from == null) return null;
            from.name = "M_DesertOil_sack";
            from.SetFloat("_SmoothnessRemapMax", 0.08f);
            from.SetFloat("_TexWorldScale", 1.6f);
            return from;
        }

        private static Material Cloth(DesertContext c)
        {
            var from = Resources.Load<Material>("LR2/FX/M_Cloth_Canvas");
            if (from == null) return c.Mat(DesertMat.ClothCream);
            var m = new Material(from) { name = "M_DesertOil_canvas" };
            m.SetColor("_BaseColor", new Color(0.33f, 0.30f, 0.17f));
            return m;
        }
    }

    /// <summary>A pencil for one thing of the oil field: wraps a detail sink. Only numbers, so pens may draw on worker threads.</summary>
    internal sealed class OilPen
    {
        private static readonly DetailLod s_lod = new DetailLod(0f, 16f);
        public readonly DetailSink S = new DetailSink();
        /// <summary>Which shape of the detail builders goes into the mesh: 0 the near one, 1 the far one.</summary>
        public int Level = 1;

        public OilPen()
        {
            S.Start(new DetailHost { ToWorld = Matrix4x4.identity, Name = "oil", Path = "oil", Size = Vector3.one }, "oil", s_lod);
        }

        public void At(Vector3 p, float yaw = 0f, float pitch = 0f, float roll = 0f) => S.At = DetailSink.Matrix(p, Quaternion.Euler(pitch, yaw, roll));
        public void At(Vector3 p, Quaternion q) => S.At = DetailSink.Matrix(p, q);

        /// <summary>Begins a piece in this surface. Small things are seen only near and throw no shadow.</summary>
        public void Use(Oil m, bool small = false)
        {
            S.Begin(DetailMat.Host, !small);
            S.Group(1 + (int)m + (small ? 100 : 0));
        }

        public void Box(float x, float y, float z, float sx, float sy, float sz, float bevel = 0.012f) =>
            DetailKit.Box(S, new Vector3(x, y, z), new Vector3(sx, sy, sz), bevel);
        public void Box(Vector3 c, Vector3 size, Quaternion q, float bevel = 0.012f) => DetailKit.Box(S, c, size, q, bevel);
        public void Rod(Vector3 a, Vector3 b, float r, int sides = 8, bool caps = true) => DetailKit.Rod(S, a, b, r, caps, sides);
        public void Tube(float r, float bend, int sides, params Vector3[] path) => DetailKit.Tube(S, path, r, bend, true, sides);
        public void Lathe(Vector3 at, Vector3 axis, int sides, params Vector2[] profile) => DetailKit.Lathe(S, at, axis, profile, sides);
        public void Disc(Vector3 at, Vector3 axis, float r, float thick, int sides = 16) => DetailKit.Drum(S, at, axis, r, thick, Mathf.Min(0.012f, thick * 0.3f), sides);
        public void Slab(Vector3 c, Quaternion q, float thick, params Vector2[] outline) => DetailKit.Slab(S, outline, thick, c, q, 0.01f);
        public void Sheet(Vector3 c, float w, float h, Quaternion q, float pitch = 0.2f, float depth = 0.035f, Func<Vector2, Vector3> warp = null, bool back = true) =>
            DetailKit.Sheet(S, c, new Vector2(w, h), q, pitch, depth, back, 0.35f, 0.15f, warp);
        public void Torn(Vector3 foot, float w, float h, Quaternion q, float tear, float bend, int seed, float thick = 0.02f) =>
            DetailKit.TornPlate(S, foot, new Vector2(w, h), q, thick, tear, bend, seed);
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            for (int l = 0; l < S.Levels; l++) if (S.Level(l)) S.Quad(a, b, c, d, n);
        }

        /// <summary>A skin over rings of points (all of one length, each ring closed). Normals smooth, pointing away from each ring's middle.</summary>
        public void Loft(List<Vector3[]> rings, bool capA = true, bool capB = true, bool inward = false)
        {
            int n = rings[0].Length, m = rings.Count;
            var mid = new Vector3[m];
            for (int r = 0; r < m; r++) { var s = Vector3.zero; foreach (var p in rings[r]) s += p; mid[r] = s / n; }
            var normals = new Vector3[m * n];
            for (int r = 0; r < m; r++)
                for (int k = 0; k < n; k++)
                {
                    Vector3 around = rings[r][(k + 1) % n] - rings[r][(k + n - 1) % n];
                    Vector3 along = rings[Mathf.Min(m - 1, r + 1)][k] - rings[Mathf.Max(0, r - 1)][k];
                    Vector3 nn = Vector3.Cross(around, along);
                    if (nn.sqrMagnitude < 1e-10f) nn = rings[r][k] - mid[r];
                    if (Vector3.Dot(nn, rings[r][k] - mid[r]) < 0f) nn = -nn;
                    normals[r * n + k] = inward ? -nn.normalized : nn.normalized;
                }
            var index = new int[m * (n + 1)];
            for (int l = 0; l < S.Levels; l++)
            {
                if (!S.Level(l)) continue;
                for (int r = 0; r < m; r++)
                    for (int k = 0; k <= n; k++)
                        index[r * (n + 1) + k] = S.V(rings[r][k % n], normals[r * n + k % n], new Vector2(k * 0.2f, r * 0.5f));
                for (int r = 0; r + 1 < m; r++)
                    for (int k = 0; k < n; k++)
                    {
                        int a = r * (n + 1) + k, b = a + 1, d = a + n + 1, e = d + 1;
                        S.Q(index[a], index[b], index[e], index[d]);
                    }
                for (int end = 0; end < 2; end++)
                {
                    if (end == 0 ? !capA : !capB) continue;
                    int r = end == 0 ? 0 : m - 1;
                    Vector3 nn = (mid[r] - mid[end == 0 ? 1 : m - 2]).normalized;
                    for (int k = 0; k < n; k++) S.Tri(mid[r], rings[r][k], rings[r][(k + 1) % n], nn);
                }
            }
        }

        /// <summary>A sandbag: a soft pillow, long side along <paramref name="q"/>'s x.</summary>
        public void Bag(Vector3 c, Quaternion q, float w, float h, float d, float slump)
        {
            var rings = new List<Vector3[]>(5);
            float[] xs = { -0.5f, -0.4f, 0f, 0.4f, 0.5f }, fat = { 0.35f, 0.86f, 1f, 0.9f, 0.4f };
            for (int r = 0; r < xs.Length; r++)
            {
                var ring = new Vector3[8];
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4f + Mathf.PI / 8f, cy = Mathf.Cos(a), sz = Mathf.Sin(a);
                    var p = new Vector3(xs[r] * w, Mathf.Sign(cy) * Mathf.Pow(Mathf.Abs(cy), 0.6f) * h * 0.55f * fat[r], Mathf.Sign(sz) * Mathf.Pow(Mathf.Abs(sz), 0.6f) * d * 0.55f * fat[r]);
                    if (r == 2) p.y -= slump;
                    ring[k] = c + q * p;
                }
                rings.Add(ring);
            }
            Loft(rings);
        }
    }

    /// <summary>Puts what the pens drew into as few meshes as possible.</summary>
    internal static class OilEmit
    {
        private sealed class Buf
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Vector4> tan = new List<Vector4>();
            public readonly List<int> t = new List<int>();
        }

        public static int Triangles, Renderers;

        private static Oil SlotOf(DetailMat m, int code)
        {
            switch (m)
            {
                case DetailMat.Host: return code >= 0 ? (Oil)(code % 100) : Oil.Rust;
                case DetailMat.DarkMetal: return Oil.Dark;
                case DetailMat.Paint: return Oil.Steel;
                case DetailMat.Sheet: return Oil.Tin;
                case DetailMat.Concrete: return Oil.Concrete;
                case DetailMat.Wood: return Oil.Wood;
                case DetailMat.Rubber: return Oil.Rubber;
                case DetailMat.Glass: return Oil.Glass;
                default: return Oil.Rust;
            }
        }

        private static void Add(Buf b, DetailSink.Part part, int level)
        {
            var index = part.Index[Math.Min(level, part.Index.Length - 1)];
            var to = new int[part.P.Count];
            for (int i = 0; i < to.Length; i++) to[i] = -1;
            foreach (int i in index)
            {
                if (to[i] < 0)
                {
                    to[i] = b.v.Count;
                    b.v.Add(part.P[i]); b.n.Add(part.N[i]); b.uv.Add(part.Uv[i]);
                    b.tan.Add(i < part.Tan.Count ? part.Tan[i] : new Vector4(1f, 0f, 0f, 1f));
                }
                b.t.Add(to[i]);
            }
        }

        private static void Join(SortedDictionary<int, Buf> bufs, int into, int from)
        {
            if (!bufs.TryGetValue(from, out var b)) return;
            bufs.Remove(from);
            if (!bufs.TryGetValue(into, out var a)) { bufs[into] = b; return; }
            int first = a.v.Count;
            a.v.AddRange(b.v); a.n.AddRange(b.n); a.uv.AddRange(b.uv); a.tan.AddRange(b.tan);
            foreach (int i in b.t) a.t.Add(i + first);
        }

        private static Mesh MeshOf(Buf b, string name)
        {
            var mesh = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv); mesh.SetTangents(b.tan);
            mesh.SetTriangles(b.t, 0);
            mesh.RecalculateBounds();
            Triangles += b.t.Count / 3;
            return mesh;
        }

        private static MeshRenderer Put(Transform home, string name, Mesh mesh, Material mat, bool shadow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (!shadow || name == "Beam" || name == "Cranks" || name == "Arms") r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            Renderers++;
            return r;
        }

        /// <summary>All static pens of the field. Small pieces come back in <paramref name="near"/>, to be shown only near the eye.</summary>
        public static void Field(DesertContext c, Transform home, List<OilPen> pens, List<Renderer> near)
        {
            var bufs = new SortedDictionary<int, Buf>();
            foreach (var pen in pens)
            {
                pen.S.End();
                foreach (var piece in pen.S.Pieces)
                {
                    int code = piece.Group - 1;
                    bool small = code >= 100;
                    float z = (piece.Min.z + piece.Max.z) * 0.5f;
                    int cell = z < -4f ? 0 : 1;
                    // rods, wires, rails and little fittings: seen, but their shadows are not worth drawing
                    Vector3 size = piece.Max - piece.Min;
                    float most = Mathf.Max(size.x, Mathf.Max(size.y, size.z)), least = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
                    bool thin = !small && (most < 0.5f || size.x + size.y + size.z - most - least < 0.13f);
                    foreach (var part in piece.Parts)
                    {
                        int key = (small ? 1000 : thin ? 2000 : 0) + (int)SlotOf(part.Mat, code) * 10 + cell;
                        if (!bufs.TryGetValue(key, out var b)) bufs[key] = b = new Buf();
                        Add(b, part, pen.Level);
                    }
                }
            }
            // a surface with little on it is not worth more meshes: small things join the big ones, halves join
            for (int m = 0; m < (int)Oil.Count; m++)
            {
                int near0 = 1000 + m * 10, have = 0;
                for (int cell = 0; cell < 2; cell++) if (bufs.TryGetValue(near0 + cell, out var s)) have += s.t.Count;
                if (have < 15000) { Join(bufs, m * 10, near0); Join(bufs, m * 10 + 1, near0 + 1); }
                int big = 0;
                for (int cell = 0; cell < 2; cell++) if (bufs.TryGetValue(m * 10 + cell, out var b)) big += b.t.Count;
                if (big < 75000) Join(bufs, m * 10, m * 10 + 1);
            }
            foreach (var kv in bufs)
            {
                if (kv.Value.t.Count == 0) continue;
                bool small = kv.Key >= 1000 && kv.Key < 2000, thin = kv.Key >= 2000;
                var slot = (Oil)(kv.Key % 1000 / 10);
                string name = $"Oil{(small ? "Small" : thin ? "Thin" : "")}_{slot}_{kv.Key % 10}";
                var r = Put(home, name, MeshOf(kv.Value, name), OilMats.Get(c, slot), !small && !thin);
                // reflections need only the big bodies
                if (slot != Oil.Concrete && slot != Oil.Tin && slot != Oil.Cream && slot != Oil.Sack && slot != Oil.Olive) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                if (small) near.Add(r);
            }
        }

        /// <summary>One mesh of one surface from a pen, in the pen's own space: for what moves or repeats.</summary>
        public static Mesh One(OilPen pen, string name)
        {
            var b = new Buf();
            pen.S.End();
            foreach (var piece in pen.S.Pieces) foreach (var part in piece.Parts) Add(b, part, 1);
            return MeshOf(b, name);
        }

        public static MeshRenderer Thing(Transform home, string name, OilPen pen, Material mat, bool shadow = true) => Put(home, name, One(pen, name), mat, shadow);

        public static MeshRenderer Copy(Transform home, string name, Mesh mesh, Material mat)
        {
            Triangles += (int)mesh.GetIndexCount(0) / 3;
            return Put(home, name, mesh, mat, true);
        }
    }
}
