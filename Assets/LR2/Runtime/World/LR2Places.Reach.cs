using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// Whether a way leads from the middle of the map to the walking mesh at a point. A way asked to a place that none
        /// leads to searches the whole mesh: asked once for each square of three metres that froze the load of the hill map
        /// for half a second. The mesh falls into a few connected pieces, so it is asked once for each piece.
        /// </summary>
        private sealed class Reach
        {
            private const float Cell = 2f;
            private readonly Vector3[] _v;
            private readonly int[] _idx, _root;
            private readonly Dictionary<(int, int), List<int>> _cells = new Dictionary<(int, int), List<int>>();
            private readonly Dictionary<int, bool> _leads = new Dictionary<int, bool>();
            private readonly NavMeshPath _path = new NavMeshPath();
            private readonly NavMeshHit _home;
            private readonly bool _from;

            public int Asked => _leads.Count;
            public int Pieces { get; }

            public Reach(Vector3 middle)
            {
                _from = NavMesh.SamplePosition(middle, out _home, 15f, NavMesh.AllAreas);
                var tri = NavMesh.CalculateTriangulation();
                _v = tri.vertices;
                _idx = tri.indices;
                // triangles with a corner in the same place are one piece
                var up = new int[_v.Length];
                var at = new Dictionary<(int, int, int), int>();
                for (int i = 0; i < up.Length; i++) up[i] = i;
                int Find(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
                void Join(int a, int b) { up[Find(a)] = Find(b); }
                for (int i = 0; i < _v.Length; i++)
                {
                    var key = (Mathf.RoundToInt(_v[i].x * 20f), Mathf.RoundToInt(_v[i].y * 20f), Mathf.RoundToInt(_v[i].z * 20f));
                    if (at.TryGetValue(key, out int other)) Join(i, other); else at[key] = i;
                }
                int n = _idx.Length / 3;
                for (int t = 0; t < n; t++) { Join(_idx[t * 3], _idx[t * 3 + 1]); Join(_idx[t * 3 + 1], _idx[t * 3 + 2]); }
                _root = new int[n];
                var pieces = new HashSet<int>();
                for (int t = 0; t < n; t++)
                {
                    pieces.Add(_root[t] = Find(_idx[t * 3]));
                    Vector3 a = _v[_idx[t * 3]], b = _v[_idx[t * 3 + 1]], c = _v[_idx[t * 3 + 2]];
                    var lo = Vector3.Min(a, Vector3.Min(b, c));
                    var hi = Vector3.Max(a, Vector3.Max(b, c));
                    for (int x = Mathf.FloorToInt(lo.x / Cell); x <= Mathf.FloorToInt(hi.x / Cell); x++)
                        for (int z = Mathf.FloorToInt(lo.z / Cell); z <= Mathf.FloorToInt(hi.z / Cell); z++)
                        {
                            if (!_cells.TryGetValue((x, z), out var list)) _cells[(x, z)] = list = new List<int>();
                            list.Add(t);
                        }
                }
                Pieces = pieces.Count;
            }

            /// <summary>The walking mesh is within 0.7 m and a way leads there.</summary>
            public bool Walked(Vector3 at)
            {
                if (!NavMesh.SamplePosition(at, out var near, 0.7f, NavMesh.AllAreas)) return false;
                if (!_from) return true;
                Vector3 p = near.position;
                if (!_cells.TryGetValue((Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var list)) return true;
                // the triangle the point lies on: over or under it, the nearest in height
                int best = -1;
                float off = 1f;
                foreach (int t in list)
                {
                    Vector3 a = _v[_idx[t * 3]], b = _v[_idx[t * 3 + 1]], c = _v[_idx[t * 3 + 2]];
                    float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(det) < 1e-6f) continue;
                    float u = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.z - c.z)) / det;
                    float w = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.z - c.z)) / det;
                    if (u < -0.02f || w < -0.02f || u + w > 1.02f) continue;
                    float d = Mathf.Abs(u * a.y + w * b.y + (1f - u - w) * c.y - p.y);
                    if (d < off) { off = d; best = t; }
                }
                // not found (never seen): taken as walked, so nothing is put there
                if (best < 0) return true;
                if (!_leads.TryGetValue(_root[best], out bool yes))
                    _leads[_root[best]] = yes = NavMesh.CalculatePath(_home.position, p, NavMesh.AllAreas, _path) && _path.status == NavMeshPathStatus.PathComplete;
                return yes;
            }
        }
    }
}
