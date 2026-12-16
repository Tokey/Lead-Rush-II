// LR2BevelBox.Unity.cs - THIN UNITY WRAPPER. NOT compiled by the console harness (it needs UnityEngine.Mesh).
// Paste next to LR2BevelBox.cs inside Assets/LR2/Editor (namespace LR2.EditorTools, C# 9).
using UnityEngine;

namespace LR2.EditorTools
{
    public static class LR2BevelBoxUnity
    {
        /// <summary>Builds a Mesh from generator data. Never calls RecalculateNormals (that would destroy the
        /// pre-transformed normals). Bounds are set explicitly to the unit cube so PropAudit / minimap stay identical.</summary>
        public static Mesh ToMesh(LR2BevelMeshData d, string name)
        {
            var m = new Mesh();
            m.name = name;
            m.indexFormat = d.vertices.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = d.vertices;
            m.normals = d.normals;
            m.uv = d.uv;
            m.colors32 = d.colors32;
            m.triangles = d.triangles;
            m.bounds = new Bounds(Vector3.zero, Vector3.one);   // exactly the unit cube, same as the primitive cube
            // Tangents for the HDRP normal map (triplanar materials ignore them, UV materials need them). Safe: does not touch normals.
            m.RecalculateTangents();
            return m;
        }

        /// <summary>Convenience: build + cache by key. Pass the dictionary the builder already keeps for procedural meshes.</summary>
        public static Mesh GetOrBuild(System.Collections.Generic.Dictionary<LR2BevelKey, Mesh> cache, Vector3 size, float radius, int segments, int chipSeed, float chipProbability)
        {
            var key = LR2BevelBox.MakeKey(size.x, size.y, size.z, radius, segments, chipSeed, chipProbability);
            Mesh m;
            if (cache.TryGetValue(key, out m) && m != null) return m;
            // BuildFromKey is a pure function of the key: every box that maps to this key gets the identical mesh
            // (built for the quantised size, so the bevel on the real scaled box is within ~5 % of r).
            var d = LR2BevelBox.BuildFromKey(key);
            m = ToMesh(d, key.ToString());
            cache[key] = m;
            return m;
        }
    }
}
