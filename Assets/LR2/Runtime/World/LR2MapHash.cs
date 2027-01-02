using System;
using System.Globalization;
using System.Text;
using LR2.Combat;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// What a map that is built at load came out as, in one line of the log: two PCs in one match must write the same numbers. Solids are the
    /// colliders in the order they were made (kind, layer, place to a millimetre, size), look the drawn meshes, starts the spawn and flag
    /// places, walk the nav mesh. <c>Tools/compare_map_hash.py</c> compares the logs.
    /// </summary>
    internal static class LR2MapHash
    {
        private static uint s_hash;

        internal static void Log(string map, Transform root)
        {
            if (root == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var line = new StringBuilder("[LR2] MAP HASH ").Append(map);

            s_hash = 2166136261u;
            var solids = root.GetComponentsInChildren<Collider>(true);
            foreach (var c in solids)
            {
                Add(c.GetType().Name);
                Add(c.gameObject.layer * 4 + (c.isTrigger ? 2 : 0) + (c.enabled ? 1 : 0));
                Add(c.transform.localToWorldMatrix);
                if (c is BoxCollider b) { Add(b.center); Add(b.size); }
                else if (c is SphereCollider s) { Add(s.center); Add(s.radius); }
                else if (c is CapsuleCollider p) { Add(p.center); Add(p.radius); Add(p.height); Add(p.direction); }
                else if (c is MeshCollider m && m.sharedMesh != null) Add(m.sharedMesh);
            }
            End(line, "solids", solids.Length);

            int drawn = 0;
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null) { drawn++; Add(f.transform.localToWorldMatrix); Add(f.sharedMesh); }
            End(line, "look", drawn);

            var starts = root.GetComponentsInChildren<SpawnPoint>(true);
            foreach (var s in starts) { Add((int)s.team); Add(s.transform.localToWorldMatrix); }
            var flags = root.GetComponentsInChildren<FlagAnchor>(true);
            foreach (var f in flags) { Add(f.sectorName); Add(f.transform.position); }
            End(line, "starts", starts.Length + flags.Length);

            var walk = NavMesh.CalculateTriangulation();
            foreach (var v in walk.vertices) Add(v);
            foreach (int i in walk.indices) Add(i);
            End(line, "walk", walk.indices.Length / 3);
            Debug.Log(line.Append(" in ").Append(clock.ElapsedMilliseconds).Append(" ms").ToString());
        }

        private static void End(StringBuilder line, string what, int count)
        {
            line.Append(' ').Append(what).Append(' ').Append(count.ToString(CultureInfo.InvariantCulture)).Append(':').Append(s_hash.ToString("x8", CultureInfo.InvariantCulture));
            s_hash = 2166136261u;
        }

        private static void Add(Mesh m) { Add(m.vertexCount); Add(m.subMeshCount); Add(m.bounds.center); Add(m.bounds.size); }
        private static void Add(Matrix4x4 m) { for (int i = 0; i < 16; i++) Add(m[i]); }
        private static void Add(Vector3 v) { Add(v.x); Add(v.y); Add(v.z); }
        private static void Add(float f) => Add(Mathf.RoundToInt(f * 1000f));
        private static void Add(string s) { if (s != null) foreach (char c in s) Add((int)c); }
        private static void Add(int v) { unchecked { for (int i = 0; i < 4; i++) { s_hash = (s_hash ^ (uint)((v >> (i * 8)) & 255)) * 16777619u; } } }
    }
}
