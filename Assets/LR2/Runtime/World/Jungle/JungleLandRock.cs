using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Rocks: a ball of small triangles, lumped by noise and then broken off along a few flat planes, so that each has
    /// round backs and sharp fresh faces. Unit size (radius 1); UVs in metres for the size it is meant for.
    /// </summary>
    public static class JungleLandRock
    {
        private static readonly Dictionary<int, (Vector3[] v, int[] t)> s_balls = new Dictionary<int, (Vector3[], int[])>();

        private static (Vector3[] v, int[] t) Ball(int level)
        {
            if (s_balls.TryGetValue(level, out var had)) return had;
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new List<Vector3>
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var t = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int l = 0; l < level; l++)
            {
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
                    if (mid.TryGetValue(key, out int m)) return m;
                    v.Add((v[a] + v[b]).normalized);
                    return mid[key] = v.Count - 1;
                }
                var next = new List<int>(t.Count * 4);
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = next;
            }
            return s_balls[level] = (v.ToArray(), t.ToArray());
        }

        private static float N(Vector3 p, float scale, int seed) =>
            (JungleLandHeight.Noise(p.x * scale + seed * 0.37f, p.y * scale + p.z * scale * 0.7f) + JungleLandHeight.Noise(p.z * scale - seed * 0.53f, p.x * scale * 0.6f - p.y * scale)) - 1f;

        /// <summary>The corners of one rock of unit radius and its triangles; <paramref name="broken"/> 0 = river-worn.</summary>
        public static void Shape(int level, int seed, float broken, out Vector3[] v, out int[] t)
        {
            var ball = Ball(level);
            t = ball.t;
            v = new Vector3[ball.v.Length];
            var rng = new System.Random(seed * 7919 + 13);
            var cut = new Vector4[6];
            for (int i = 0; i < cut.Length; i++)
            {
                var n = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.35f, (float)rng.NextDouble() - 0.5f).normalized;
                cut[i] = new Vector4(n.x, n.y, n.z, 0.95f - broken * (i < 3 ? 0.18f + 0.22f * (float)rng.NextDouble() : 0.24f * (float)rng.NextDouble()));
            }
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 d = ball.v[i];
                var p = d * (1f + N(d, 1.3f, seed) * 0.34f + N(d, 3.1f, seed + 5) * 0.14f);
                foreach (var q in cut)
                {
                    float over = Vector3.Dot(p, new Vector3(q.x, q.y, q.z)) - q.w;
                    if (over > 0f) p -= new Vector3(q.x, q.y, q.z) * (over * 0.93f);
                }
                p += d * (N(d, 7.5f, seed + 11) * 0.03f);
                // bedding: shallow ledges across the stone
                p += d * (Mathf.Abs(N(new Vector3(d.x * 0.4f, d.y * 2.6f, d.z * 0.4f), 2.2f, seed + 17)) * -0.09f);   // (finer pits belong in the picture: on this mesh they became dents)
                if (p.y < -0.45f) p.y = -0.45f + (p.y + 0.45f) * 0.25f;
                v[i] = p;
            }
            if (level < 2 || broken < 0.3f) return;
            // fresh breaks: small planes that bite a corner off here and there, so the back of the stone is not one smooth curve
            int bites = level >= 3 ? 16 : 7;
            for (int k = 0; k < bites; k++)
            {
                var n = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() * 0.9f - 0.3f, (float)rng.NextDouble() - 0.5f).normalized;
                float most = 0f;
                for (int i = 0; i < v.Length; i++) most = Mathf.Max(most, Vector3.Dot(v[i], n));
                float to = most - (0.05f + 0.10f * (float)rng.NextDouble()) * (0.6f + 0.6f * broken);
                for (int i = 0; i < v.Length; i++)
                {
                    float over = Vector3.Dot(v[i], n) - to;
                    if (over > 0f) v[i] -= n * (over * 0.96f);
                }
            }
        }

        private sealed class Unit { public Vector3[] v, n; }
        private static readonly Dictionary<int, Unit> s_units = new Dictionary<int, Unit>();

        // a few shapes of each kind, turned and stretched; making every rock anew cost seconds
        private static Unit Cached(int level, int seed, float broken)
        {
            int variant = ((seed % 9) + 9) % 9, rough = Mathf.Clamp(Mathf.RoundToInt(broken * 3f), 0, 3);
            int key = level * 1000 + variant * 10 + rough;
            if (s_units.TryGetValue(key, out var had)) return had;
            Shape(level, variant * 131 + rough, rough / 3f, out var u, out var t);
            var smooth = new Vector3[u.Length];
            for (int i = 0; i < t.Length; i += 3)
            {
                var f = Vector3.Cross(u[t[i + 1]] - u[t[i]], u[t[i + 2]] - u[t[i]]);
                smooth[t[i]] += f; smooth[t[i + 1]] += f; smooth[t[i + 2]] += f;
            }
            var unit = new Unit { v = new Vector3[t.Length], n = new Vector3[t.Length] };
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 face = Vector3.Cross(u[t[i + 1]] - u[t[i]], u[t[i + 2]] - u[t[i]]).normalized;
                for (int k = 0; k < 3; k++)
                {
                    unit.v[i + k] = u[t[i + k]];
                    var round = smooth[t[i + k]].normalized;
                    // a face that turns far from its neighbours keeps its own normal: a hard edge
                    unit.n[i + k] = Vector3.Angle(round, face) > 12f ? face : Vector3.Slerp(round, face, level >= 3 ? 0.25f : 0.4f);
                }
            }
            return s_units[key] = unit;
        }

        private static Vector2 UV(Vector3 p, Vector3 face)
        {
            float x = Mathf.Abs(face.x), y = Mathf.Abs(face.y), z = Mathf.Abs(face.z);
            return y >= x && y >= z ? new Vector2(p.x, p.z) : x >= z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
        }

        /// <summary>A rock of the given half sizes as a mesh with flat-ish shading and UVs in metres.</summary>
        public static Mesh Boulder(float rx, float ry, float rz, int seed, int level = 3, float broken = 0.7f)
        {
            var b = new Batch();
            Add(b, null, Vector3.zero, new Vector3(rx, ry, rz), Quaternion.identity, seed, level, broken);
            var m = new Mesh { name = "jungle rock" };
            m.SetVertices(b.v); m.SetNormals(b.n); m.SetUVs(0, b.uv); m.SetTriangles(b.t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A rock into a merged batch; its upper faces go to the moss list where asked.</summary>
        public static void Add(Batch rock, Batch moss, Vector3 at, Vector3 size, Quaternion turn, int seed, int level, float broken)
        {
            var unit = Cached(level, seed, broken);
            var inv = new Vector3(1f / size.x, 1f / size.y, 1f / size.z);
            for (int i = 0; i < unit.v.Length; i += 3)
            {
                Vector3 a = Vector3.Scale(unit.v[i], size), b2 = Vector3.Scale(unit.v[i + 1], size), c = Vector3.Scale(unit.v[i + 2], size);
                Vector3 face = Vector3.Cross(b2 - a, c - a).normalized;
                Vector3 up = turn * face, p = turn * a + at;
                bool green = moss != null && up.y > 0.66f + (JungleLandHeight.Noise(p.x * 3f, p.z * 3f) - 0.5f) * 0.55f;
                var into = green ? moss : rock;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 q = k == 0 ? a : k == 1 ? b2 : c, n = turn * Vector3.Scale(unit.n[i + k], inv).normalized;
                    into.t.Add(into.v.Count);
                    into.v.Add(turn * q + at + (green ? n * 0.012f : Vector3.zero));
                    into.n.Add(n);
                    into.uv.Add(UV(q, face));
                }
            }
        }

        public sealed class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }
    }
}
