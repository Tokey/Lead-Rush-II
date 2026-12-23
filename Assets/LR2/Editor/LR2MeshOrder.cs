using System;
using System.Collections.Generic;

namespace LR2.EditorTools
{
    /// <summary>
    /// The order of triangles and vertices in a mesh (12-23). The card keeps the last vertices it has worked out: triangles that share corners
    /// should follow each other, and the vertices should lie in memory in the order of their use. Numbers only, always the same result.
    /// Every level is put in order alone, because the levels lie one after the other in one index buffer.
    /// </summary>
    internal static class LR2MeshOrder
    {
        private const int Cache = 24;

        /// <summary>The same triangles in an order that suits the vertex cache (Tom Forsyth, "Linear-Speed Vertex Cache Optimisation", 2006).</summary>
        internal static int[] Triangles(int[] t)
        {
            int count = t.Length / 3;
            if (count < 3) return t;
            // own numbers for the vertices in use: a level uses a small part of them
            var number = new Dictionary<int, int>(count);
            var c = new int[t.Length];
            for (int i = 0; i < t.Length; i++)
            {
                if (!number.TryGetValue(t[i], out int n)) number[t[i]] = n = number.Count;
                c[i] = n;
            }
            int vertices = number.Count;
            var open = new int[vertices];
            foreach (int v in c) open[v]++;
            var first = new int[vertices + 1];
            for (int v = 0; v < vertices; v++) first[v + 1] = first[v] + open[v];
            var fill = (int[])first.Clone();
            var around = new int[t.Length];
            for (int i = 0; i < t.Length; i++) around[fill[c[i]]++] = i / 3;

            var place = new int[vertices];
            Array.Fill(place, -1);
            var score = new float[vertices];
            for (int v = 0; v < vertices; v++) score[v] = Score(-1, open[v]);
            var done = new bool[count];
            var cache = new List<int>(Cache + 3);
            var result = new int[t.Length];
            int next = 0, written = 0, best = -1;
            while (written < count)
            {
                if (best < 0)
                {
                    while (done[next]) next++;
                    best = next;
                }
                done[best] = true;
                for (int k = 0; k < 3; k++)
                {
                    int v = c[3 * best + k];
                    result[3 * written + k] = t[3 * best + k];
                    open[v]--;
                    cache.Remove(v);
                    cache.Insert(0, v);
                }
                written++;
                for (int i = 0; i < cache.Count; i++) { place[cache[i]] = i < Cache ? i : -1; score[cache[i]] = Score(place[cache[i]], open[cache[i]]); }
                if (cache.Count > Cache) cache.RemoveRange(Cache, cache.Count - Cache);
                best = -1;
                float top = -1f;
                foreach (int v in cache)
                    for (int i = first[v]; i < first[v + 1]; i++)
                    {
                        int x = around[i];
                        if (done[x]) continue;
                        float s = score[c[3 * x]] + score[c[3 * x + 1]] + score[c[3 * x + 2]];
                        if (s > top || s == top && x < best) { top = s; best = x; }
                    }
            }
            return result;
        }

        private static float Score(int place, int open)
        {
            if (open == 0) return -1f;
            float s = 0f;
            if (place >= 0) s = place < 3 ? 0.75f : (float)Math.Pow(1.0 - (place - 3) / (double)(Cache - 3), 1.5);
            return s + 2f / (float)Math.Sqrt(open);
        }

        /// <summary>Vertices worked out for each triangle, with a cache of 16: 3 is the worst, about 0.7 is good.</summary>
        internal static float Misses(int[] t)
        {
            if (t.Length < 3) return 0f;
            var cache = new Queue<int>();
            int missed = 0;
            foreach (int v in t)
            {
                if (cache.Contains(v)) continue;
                missed++;
                cache.Enqueue(v);
                if (cache.Count > 16) cache.Dequeue();
            }
            return missed / (t.Length / 3f);
        }

        /// <summary>For each vertex its new place, in the order of use, or -1 when no triangle needs it. <paramref name="keep"/> says which are in use, in their new order.</summary>
        internal static int[] Vertices(IEnumerable<int[]> lists, int count, List<int> keep)
        {
            var to = new int[count];
            Array.Fill(to, -1);
            keep.Clear();
            foreach (var t in lists)
                foreach (int v in t)
                    if (to[v] < 0) { to[v] = keep.Count; keep.Add(v); }
            return to;
        }
    }
}
