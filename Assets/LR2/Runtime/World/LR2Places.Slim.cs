using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // Memory (B420), the picture stays: the large meshes of the places hold millions of corners, each with a normal and a tangent in
        // full numbers. Both are directions, and in 16-bit numbers they turn by less than a hundredth of a degree: a corner goes from 48
        // to 36 bytes on the card. Places and the mapping stay as they were. -lr2NoSlimMeshes keeps the full numbers.

        private struct FullCorner { public Vector3 p, n; public Vector4 t; public Vector2 uv; }
        private struct SlimCorner { public Vector3 p; public short nx, ny, nz, nw, tx, ty, tz, tw; public Vector2 uv; }

        private const int SlimFrom = 8000;      // below this there is nothing to win, and small meshes stay alike for the ray tracing merge

        /// <summary>The mesh goes to the card and is not kept beside it, its normals and tangents in the smaller form.</summary>
        internal static void Upload(Mesh m)
        {
            if (m.vertexCount >= SlimFrom && Part("-lr2NoSlimMeshes")) Slim(m);
            m.UploadMeshData(true);
        }

        private static short Short(float v) => (short)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f);

        private static void Slim(Mesh m)
        {
            // only the one layout our own builders make
            if (m.vertexBufferCount != 1 || m.GetVertexBufferStride(0) != 48 || m.GetVertexAttributes().Length != 4
                || !m.HasVertexAttribute(VertexAttribute.Normal) || !m.HasVertexAttribute(VertexAttribute.Tangent) || !m.HasVertexAttribute(VertexAttribute.TexCoord0)
                || m.GetVertexAttributeOffset(VertexAttribute.Tangent) != 24 || m.GetVertexAttributeOffset(VertexAttribute.TexCoord0) != 40) return;
            int count = m.vertexCount;
            var bounds = m.bounds;
            var format = m.indexFormat;
            var parts = new SubMeshDescriptor[m.subMeshCount];
            for (int i = 0; i < parts.Length; i++) parts[i] = m.GetSubMesh(i);
            var small = new NativeArray<SlimCorner>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            NativeArray<byte> corners;
            using (var held = Mesh.AcquireReadOnlyMeshData(m))
            {
                var full = held[0].GetVertexData<FullCorner>(0);
                for (int i = 0; i < count; i++)
                {
                    FullCorner f = full[i];
                    small[i] = new SlimCorner
                    {
                        p = f.p, uv = f.uv,
                        nx = Short(f.n.x), ny = Short(f.n.y), nz = Short(f.n.z),
                        tx = Short(f.t.x), ty = Short(f.t.y), tz = Short(f.t.z), tw = Short(f.t.w),
                    };
                }
                var index = held[0].GetIndexData<byte>();
                corners = new NativeArray<byte>(index.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
                index.CopyTo(corners);
            }
            // emptied first: a new layout on a filled mesh asks the engine to turn the numbers over, which it cannot do
            m.Clear(false);
            m.SetVertexBufferParams(count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm16, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            m.SetVertexBufferData(small, 0, 0, count);
            m.SetIndexBufferParams(corners.Length / (format == IndexFormat.UInt32 ? 4 : 2), format);
            m.SetIndexBufferData(corners, 0, 0, corners.Length);
            m.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++) m.SetSubMesh(i, parts[i], MeshUpdateFlags.DontRecalculateBounds);
            m.bounds = bounds;
            small.Dispose();
            corners.Dispose();
        }
    }
}
