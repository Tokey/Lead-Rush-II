using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>The outermost points of a gun as it is drawn, to tell how deep it would be in the ground. Measured once for each gun's mesh.</summary>
    internal static class LR2GunShape
    {
        private static readonly Dictionary<string, Vector3[]> s_points = new Dictionary<string, Vector3[]>();
        private static readonly List<Vector3> s_verts = new List<Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_points.Clear();

        /// <summary>The lowest point of the gun in the world. False = it has not been measured yet (<paramref name="whole"/> false: its
        /// parts are not in their places now, so it is not done now) or nothing of it can be.</summary>
        public static bool Lowest(Transform gun, bool whole, out Vector3 at)
        {
            at = default;
            if (gun == null) return false;
            if (!s_points.TryGetValue(gun.name, out var points))
            {
                if (!whole) return false;
                s_points[gun.name] = points = Measure(gun);
            }
            if (points.Length == 0) return false;
            float low = float.MaxValue;
            Matrix4x4 m = gun.localToWorldMatrix;
            foreach (var p in points)
            {
                float y = m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13;
                if (y < low) { low = y; at = m.MultiplyPoint3x4(p); }
            }
            return true;
        }

        private static Vector3[] Measure(Transform gun)
        {
            // the farthest point each way, 26 ways
            var ways = new List<Vector3>();
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if (x != 0 || y != 0 || z != 0) ways.Add(new Vector3(x, y, z).normalized);
            var best = new float[ways.Count]; var found = new Vector3[ways.Count];
            for (int i = 0; i < best.Length; i++) best[i] = float.MinValue;
            bool any = false;
            Matrix4x4 into = gun.worldToLocalMatrix;
            void Take(Vector3 p) { any = true; for (int i = 0; i < ways.Count; i++) { float d = Vector3.Dot(p, ways[i]); if (d > best[i]) { best[i] = d; found[i] = p; } } }
            void Box(Bounds b, Matrix4x4 m) { for (int i = 0; i < 8; i++) Take(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))); }
            foreach (var r in gun.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!r.enabled || r.sharedMesh == null) continue;
                var baked = new Mesh();
                r.BakeMesh(baked, true);
                baked.GetVertices(s_verts);
                Matrix4x4 m = into * r.transform.localToWorldMatrix;
                foreach (var v in s_verts) Take(m.MultiplyPoint3x4(v));
                UnityEngine.Object.Destroy(baked);
            }
            foreach (var r in gun.GetComponentsInChildren<MeshRenderer>(false))
                if (r.enabled && r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null && f.sharedMesh.bounds.size.magnitude < 3f) Box(f.sharedMesh.bounds, into * r.transform.localToWorldMatrix);
            return any ? found : Array.Empty<Vector3>();
        }
    }
}
