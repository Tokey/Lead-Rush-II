using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// 12-31: the two sleeves (and more of the uniform) use the very same place of its picture, so a stain for the left arm was either
    /// drawn over by the clean right one or showed on both. For single wounds a body wears a copy of its mesh with every submesh parted in
    /// two, left and right, and each part gets a picture of its own. The meshes are not readable: the copy is made from their buffers on
    /// the graphics card, once per mesh.
    /// </summary>
    public static partial class LR2Dismember
    {
        private static readonly Dictionary<Mesh, Mesh> s_sides = new Dictionary<Mesh, Mesh>(16);

        /// <summary>The parted copy (submesh i becomes 2i left and 2i+1 right), or null when this mesh cannot be copied.</summary>
        private static Mesh SidesOf(SkinnedMeshRenderer smr)
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) return null;
            if (s_sides.TryGetValue(mesh, out var made)) return made;
            Mesh sides = null;
            try { sides = Part(smr, mesh); }
            catch (Exception e) { Debug.LogWarning($"[LR2] WOUND: no parted copy of {mesh.name}: {e.Message}"); }
            s_sides[mesh] = sides;
            return sides;
        }

        private static Mesh Part(SkinnedMeshRenderer smr, Mesh mesh)
        {
            if (mesh.blendShapeCount > 0 || !mesh.HasVertexAttribute(VertexAttribute.BlendIndices)) return null;
            if (mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32) return null;
            // which way is left: where the left arm or leg rests
            float left = -1f;
            var bones = smr.bones;
            var binds = mesh.bindposes;
            for (int i = 0; i < bones.Length && i < binds.Length; i++)
            {
                if (bones[i] == null || !(bones[i].name.EndsWith("LeftArm", StringComparison.Ordinal) || bones[i].name.EndsWith("LeftUpLeg", StringComparison.Ordinal))) continue;
                left = Mathf.Sign(binds[i].inverse.MultiplyPoint3x4(Vector3.zero).x);
                break;
            }

            var copy = new Mesh { name = mesh.name + " (sides)", hideFlags = HideFlags.HideAndDontSave };
            copy.SetVertexBufferParams(mesh.vertexCount, mesh.GetVertexAttributes());
            byte[] places = null;
            int placeStream = mesh.GetVertexAttributeStream(VertexAttribute.Position);
            for (int s = 0; s < mesh.vertexBufferCount; s++)
            {
                using var buffer = mesh.GetVertexBuffer(s);
                var bytes = new byte[buffer.count * buffer.stride];
                buffer.GetData(bytes);
                copy.SetVertexBufferData(bytes, 0, 0, bytes.Length, s);
                if (s == placeStream) places = bytes;
            }
            int stride = mesh.GetVertexBufferStride(placeStream), offset = mesh.GetVertexAttributeOffset(VertexAttribute.Position);

            int[] indices;
            bool wide = mesh.indexFormat == IndexFormat.UInt32;
            using (var buffer = mesh.GetIndexBuffer())
            {
                indices = new int[buffer.count];
                if (wide) buffer.GetData(indices);
                else
                {
                    var narrow = new ushort[buffer.count];
                    buffer.GetData(narrow);
                    for (int i = 0; i < narrow.Length; i++) indices[i] = narrow[i];
                }
            }

            var parted = new int[indices.Length];
            var subs = new SubMeshDescriptor[mesh.subMeshCount * 2];
            var right = new List<int>(indices.Length);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var sub = mesh.GetSubMesh(s);
                if (sub.topology != MeshTopology.Triangles) return null;
                int at = sub.indexStart;
                right.Clear();
                for (int t = sub.indexStart; t < sub.indexStart + sub.indexCount; t += 3)
                {
                    float x = 0f;
                    for (int k = 0; k < 3; k++) x += BitConverter.ToSingle(places, (indices[t + k] + sub.baseVertex) * stride + offset);
                    if (x * left >= 0f) { parted[at++] = indices[t]; parted[at++] = indices[t + 1]; parted[at++] = indices[t + 2]; }
                    else { right.Add(indices[t]); right.Add(indices[t + 1]); right.Add(indices[t + 2]); }
                }
                subs[s * 2] = new SubMeshDescriptor(sub.indexStart, at - sub.indexStart) { baseVertex = sub.baseVertex };
                subs[s * 2 + 1] = new SubMeshDescriptor(at, right.Count) { baseVertex = sub.baseVertex };
                right.CopyTo(parted, at);
            }

            copy.SetIndexBufferParams(parted.Length, mesh.indexFormat);
            if (wide) copy.SetIndexBufferData(parted, 0, 0, parted.Length);
            else
            {
                var narrow = new ushort[parted.Length];
                for (int i = 0; i < parted.Length; i++) narrow[i] = (ushort)parted[i];
                copy.SetIndexBufferData(narrow, 0, 0, narrow.Length);
            }
            copy.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) copy.SetSubMesh(s, subs[s], MeshUpdateFlags.DontRecalculateBounds);
            copy.bindposes = binds;
            copy.bounds = mesh.bounds;
            copy.UploadMeshData(false);
            return copy;
        }
    }
}
