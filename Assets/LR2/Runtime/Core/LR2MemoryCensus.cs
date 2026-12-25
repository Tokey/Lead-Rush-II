using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace LR2.Core
{
    /// <summary>
    /// 12-25, for checks (<c>-lr2MemCensus</c> with <c>-lr2ExpRun</c>): what the game holds in memory after each match, by kind, and which
    /// names have grown most since the first census of the same map. Written to find what piles up over an evening.
    /// </summary>
    internal static class LR2MemoryCensus
    {
        public static bool Wanted => LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MemCensus");

        private static readonly Dictionary<string, Dictionary<string, (int n, long b)>> s_first = new Dictionary<string, Dictionary<string, (int, long)>>();

        public static void Take(string map, string label)
        {
            var names = new Dictionary<string, (int n, long b)>();
            var kinds = new Dictionary<string, (int n, long b)>();
            foreach (var o in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (o == null) continue;
                string kind = o is ScriptableObject ? "ScriptableObject" : o is MonoBehaviour ? "Script" : o.GetType().Name;
                long bytes = o is Component || o is GameObject ? 0 : Profiler.GetRuntimeMemorySizeLong(o);
                kinds.TryGetValue(kind, out var k);
                kinds[kind] = (k.n + 1, k.b + bytes);
                string key = o is MonoBehaviour || o is ScriptableObject ? o.GetType().Name : kind + " " + Plain(o.name);
                names.TryGetValue(key, out var e);
                names[key] = (e.n + 1, e.b + bytes);
            }
            const float MB = 1f / 1048576f;
            var sb = new StringBuilder();
            long process;
            using (var me = System.Diagnostics.Process.GetCurrentProcess()) process = me.PrivateMemorySize64;
            sb.Append(FormattableString.Invariant($"[LR2] MEMORY {label} {map}: process {process * MB:0} MB, used {Profiler.GetTotalAllocatedMemoryLong() * MB:0} MB, reserved {Profiler.GetTotalReservedMemoryLong() * MB:0} MB, graphics {Profiler.GetAllocatedMemoryForGraphicsDriver() * MB:0} MB, scripts {Profiler.GetMonoUsedSizeLong() * MB:0} of {Profiler.GetMonoHeapSizeLong() * MB:0} MB;"));
            foreach (var k in kinds.Where(k => k.Value.b > 1048576 || k.Value.n > 500).OrderByDescending(k => k.Value.b).Take(12))
                sb.Append(FormattableString.Invariant($" {k.Key} {k.Value.n}/{k.Value.b * MB:0.0} MB"));
            Debug.Log(sb.ToString());
            if (!s_first.TryGetValue(map, out var was)) { s_first[map] = names; return; }
            sb.Clear();
            sb.Append($"[LR2] MEMORY {label} {map}, more than the first time:");
            foreach (var d in names.Select(p => (p.Key, n: p.Value.n - (was.TryGetValue(p.Key, out var w) ? w.n : 0), b: p.Value.b - (was.TryGetValue(p.Key, out var v) ? v.b : 0)))
                         .Where(d => d.n > 4 || d.b > 200000).OrderByDescending(d => d.b).ThenByDescending(d => d.n).Take(26))
                sb.Append(FormattableString.Invariant($"\n    {d.Key}: {d.n:+0;-0;0}, {d.b * MB:0.00} MB"));
            Debug.Log(sb.ToString());
        }

        /// <summary>Without numbers, so that "Hole 17" and "Hole 18" are one name.</summary>
        private static string Plain(string name)
        {
            if (string.IsNullOrEmpty(name)) return "(no name)";
            var sb = new StringBuilder(name.Length);
            foreach (char c in name) if (!char.IsDigit(c) && c != '-') sb.Append(c);
            return sb.ToString();
        }
    }
}
