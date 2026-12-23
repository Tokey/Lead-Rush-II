using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>A mesh as plain numbers, and back again with levels: small vertices, each level in a good order for the card (12-23).</summary>
    internal sealed class LR2LodMesh
    {
        /// <summary>One pixel is the distance divided by this: 1440 lines, 60 degrees of view.</summary>
        internal const float PixelsPerMetre = 1247f;

        public string Name;
        public Vector3[] P, N;
        public Vector4[] T;          // null: none
        public Vector2[] Uv;         // null: none
        public Color32[] C;          // null: none
        public int[][] Tris;
        public Bounds Bounds;
        public bool Readable;
        public int Bytes;            // of the mesh as it was
        public bool MoreUv;          // it has more than one set of coordinates

        public int Count { get { int n = 0; foreach (var t in Tris) n += t.Length; return n / 3; } }

        /// <summary>Works for meshes that are not readable too. Null: something in it is not made of triangles.</summary>
        internal static LR2LodMesh Read(Mesh mesh)
        {
            var m = new LR2LodMesh { Name = mesh.name, Bounds = mesh.bounds, Readable = mesh.isReadable };
            using (var array = MeshUtility.AcquireReadOnlyMeshData(mesh))
            {
                var data = array[0];
                int n = data.vertexCount;
                if (n == 0 || !data.HasVertexAttribute(VertexAttribute.Normal)) return null;
                m.P = Get<Vector3>(n, data.GetVertices);
                m.N = Get<Vector3>(n, data.GetNormals);
                if (data.HasVertexAttribute(VertexAttribute.Tangent)) m.T = Get<Vector4>(n, data.GetTangents);
                if (data.HasVertexAttribute(VertexAttribute.Color)) m.C = Get<Color32>(n, data.GetColors);
                if (data.HasVertexAttribute(VertexAttribute.TexCoord0)) m.Uv = Get<Vector2>(n, a => data.GetUVs(0, a));
                m.MoreUv = data.HasVertexAttribute(VertexAttribute.TexCoord1) || data.HasVertexAttribute(VertexAttribute.TexCoord2) || data.HasVertexAttribute(VertexAttribute.TexCoord3);
                m.Tris = new int[data.subMeshCount][];
                int indices = 0;
                for (int s = 0; s < m.Tris.Length; s++)
                {
                    var sub = data.GetSubMesh(s);
                    if (sub.topology != MeshTopology.Triangles) return null;
                    m.Tris[s] = Get<int>(sub.indexCount, a => data.GetIndices(a, s, true));
                    indices += sub.indexCount;
                }
                for (int s = 0; s < data.vertexBufferCount; s++) m.Bytes += data.GetVertexBufferStride(s) * n;
                m.Bytes += indices * (data.indexFormat == IndexFormat.UInt16 ? 2 : 4);
            }
            return m;
        }

        private static V[] Get<V>(int n, Action<NativeArray<V>> read) where V : struct
        {
            using var a = new NativeArray<V>(n, Allocator.Temp);
            read(a);
            return a.ToArray();
        }

        /// <summary>Some of the triangles as a mesh of their own, for each material a list of the first corners (index of the triangle).</summary>
        internal LR2LodMesh Part(string name, List<int>[] triangles)
        {
            var lists = new int[Tris.Length][];
            for (int s = 0; s < lists.Length; s++)
            {
                var l = triangles[s];
                lists[s] = new int[l.Count * 3];
                for (int i = 0; i < l.Count; i++) for (int k = 0; k < 3; k++) lists[s][3 * i + k] = Tris[s][3 * l[i] + k];
            }
            var keep = new List<int>();
            var to = LR2MeshOrder.Vertices(lists, P.Length, keep);
            foreach (var l in lists) for (int i = 0; i < l.Length; i++) l[i] = to[l[i]];
            V[] Pick<V>(V[] from) { if (from == null) return null; var r = new V[keep.Count]; for (int i = 0; i < r.Length; i++) r[i] = from[keep[i]]; return r; }
            var m = new LR2LodMesh { Name = name, P = Pick(P), N = Pick(N), T = Pick(T), Uv = Pick(Uv), C = Pick(C), Tris = lists, Readable = Readable, MoreUv = MoreUv };
            Vector3 lo = m.P[0], hi = lo;
            foreach (var p in m.P) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            m.Bounds = new Bounds((lo + hi) * 0.5f, hi - lo);
            m.Bytes = (int)((long)Bytes * m.P.Length / P.Length);
            return m;
        }

        /// <summary>What the reducer works on: metres, so with the scale of the object in it.</summary>
        internal LR2MeshReduce.Source Metres(Vector3 scale, bool worldMapped)
        {
            var s = new LR2MeshReduce.Source { P = new Vector3[P.Length], N = new Vector3[P.Length], Uv = worldMapped ? null : Uv, Tris = Tris };
            for (int i = 0; i < P.Length; i++)
            {
                s.P[i] = Vector3.Scale(P[i], scale);
                s.N[i] = new Vector3(N[i].x / scale.x, N[i].y / scale.y, N[i].z / scale.z).normalized;
            }
            return s;
        }

        /// <summary>
        /// A mesh with these levels. They are ranges of one index buffer; which one is drawn follows from the size on the screen, the same for every
        /// zoom and every resolution. The first change comes at <paramref name="first"/> metres (1440 lines, 60 degrees), each further one at twice the distance.
        /// </summary>
        /// <param name="worldMapped">the materials do not read the coordinates, so the reducer did not look after them</param>
        /// <param name="diameter">of the box in metres, with the scale of the object</param>
        internal Mesh Write(LR2MeshReduce.Result r, Vector3 scale, bool worldMapped, IReadOnlyList<int> levels, float first, float diameter, bool readable, out int bytes)
        {
            int own = P.Length, subs = Tris.Length;
            var lists = new int[levels.Count * subs][];
            for (int l = 0; l < levels.Count; l++)
                for (int s = 0; s < subs; s++) lists[l * subs + s] = LR2MeshOrder.Triangles(r.Levels[levels[l]].Tris[s]);
            var keep = new List<int>();
            var to = LR2MeshOrder.Vertices(lists, own + r.Extra.Count, keep);

            var layout = new List<VertexAttributeDescriptor>
            {
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float16, 4)
            };
            int stride = 20, tangent = -1, colour = -1, uv = -1;
            if (T != null) { layout.Add(new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float16, 4)); tangent = stride; stride += 8; }
            if (C != null) { layout.Add(new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4)); colour = stride; stride += 4; }
            // half floats are too coarse here: the photo textures repeat over many metres and have 4096 pixels
            if (Uv != null) { layout.Add(new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)); uv = stride; stride += 8; }

            var v = new byte[keep.Count * stride];
            for (int i = 0; i < keep.Count; i++)
            {
                int from = keep[i], at = i * stride;
                Vector3 n;
                Vector2 c = default;
                if (from >= own)
                {
                    var e = r.Extra[from - own];
                    from = e.from;
                    n = Vector3.Scale(e.normal, scale).normalized;     // a normal goes back with the scale, not against it
                    c = e.uv;
                    if (Uv != null && worldMapped) c = Uv[from];
                }
                else { n = N[from]; if (Uv != null) c = Uv[from]; }
                Float(v, at, P[from].x); Float(v, at + 4, P[from].y); Float(v, at + 8, P[from].z);
                n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
                Half(v, at + 12, n.x); Half(v, at + 14, n.y); Half(v, at + 16, n.z);
                if (tangent >= 0)
                {
                    Vector3 t = T[from];
                    t -= n * Vector3.Dot(n, t);
                    // a corner whose normal turned towards its tangent: any direction in the face, never none (ray tracing makes a black picture of it)
                    t = t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    // half floats, as Unity stores its own combined meshes: ray tracing reads a direction of 8 signed bits as nothing, and one of 16 signed
                    // bits breaks when the mesh goes into a static batch (black patches in the ray traced light, 12-23)
                    Half(v, at + tangent, t.x); Half(v, at + tangent + 2, t.y); Half(v, at + tangent + 4, t.z); Half(v, at + tangent + 6, T[from].w < 0f ? -1f : 1f);
                }
                if (colour >= 0) { v[at + colour] = C[from].r; v[at + colour + 1] = C[from].g; v[at + colour + 2] = C[from].b; v[at + colour + 3] = C[from].a; }
                if (uv >= 0) { Float(v, at + uv, c.x); Float(v, at + uv + 4, c.y); }
            }

            var mesh = new Mesh { name = Name };
            mesh.SetVertexBufferParams(keep.Count, layout.ToArray());
            mesh.SetVertexBufferData(v, 0, 0, v.Length, 0, Quiet);

            foreach (var l in lists) for (int i = 0; i < l.Length; i++) l[i] = to[l[i]];
            var boxes = new Bounds[subs];
            Array.Fill(boxes, Bounds);
            int all = Levels(mesh, lists, subs, boxes, first, diameter);
            mesh.bounds = Bounds;       // the box of before, to the bit: other parts of the game measure things by it
            if (!readable)
            {
                // not by UploadMeshData: that would throw away the numbers which the build still has to store
                var o = new SerializedObject(mesh);
                var flag = o.FindProperty("m_IsReadable");
                if (flag != null) { flag.boolValue = false; o.ApplyModifiedPropertiesWithoutUndo(); }
            }
            bytes = v.Length + all * (keep.Count > 65535 ? 4 : 2);
            return mesh;
        }

        /// <summary>Puts index lists into a mesh as levels: for each level one list for each material. Its vertices must be there. Returns the number of indices.</summary>
        internal static int Levels(Mesh mesh, int[][] lists, int subs, Bounds[] boxes, float first, float diameter)
        {
            // the index format comes before the levels: a change of it sets them back to one. All levels of a material lie side by side.
            int levels = lists.Length / subs, all = 0, vertices = mesh.vertexCount, w = 0;
            foreach (var l in lists) all += l.Length;
            bool wide = vertices > 65535;
            mesh.SetIndexBufferParams(all, wide ? IndexFormat.UInt32 : IndexFormat.UInt16);
            var ranges = new MeshLodRange[subs][];
            var starts = new int[subs];
            var shorts = wide ? null : new ushort[all];
            var ints = wide ? new int[all] : null;
            for (int s = 0; s < subs; s++)
            {
                ranges[s] = new MeshLodRange[levels];
                starts[s] = w;
                for (int l = 0; l < levels; l++)
                {
                    var list = lists[l * subs + s];
                    ranges[s][l] = new MeshLodRange((uint)(w - starts[s]), (uint)list.Length);    // counted from the start of the part
                    foreach (int x in list) { if (wide) ints[w++] = x; else shorts[w++] = (ushort)x; }
                }
            }
            if (wide) mesh.SetIndexBufferData(ints, 0, 0, all, Quiet); else mesh.SetIndexBufferData(shorts, 0, 0, all, Quiet);
            mesh.subMeshCount = subs;
            // a part reaches over all its levels: Unity refuses levels that lie outside of it
            for (int s = 0; s < subs; s++)
                mesh.SetSubMesh(s, new SubMeshDescriptor(starts[s], (s + 1 < subs ? starts[s + 1] : all) - starts[s]) { bounds = boxes[s], firstVertex = 0, vertexCount = vertices }, Quiet);
            if (levels < 2) return all;
            mesh.lodCount = levels;
            for (int s = 0; s < subs; s++) mesh.SetLods(ranges[s], s, Quiet);
            mesh.lodSelectionCurve = new Mesh.LodSelectionCurve(1f, 1f - Mathf.Log(first / (PixelsPerMetre * diameter), 2f));
            return all;
        }

        internal const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds;

        private static void Float(byte[] to, int at, float f) => BitConverter.TryWriteBytes(new Span<byte>(to, at, 4), f);
        private static void Half(byte[] to, int at, float f) => BitConverter.TryWriteBytes(new Span<byte>(to, at, 2), Mathf.FloatToHalf(f));
    }
}
