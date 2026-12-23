using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using LR2.Core;

namespace LR2.World
{
    /// <summary>12-23: how long the own steps of a large fall take on the main thread. Every step goes to <see cref="LR2HitchLog"/> (with
    /// <c>-lr2HitchLog</c>), and the longest of each kind is kept here for the line of the picture runs. No memory after the first call of a kind.</summary>
    internal static class LR2LevoClock
    {
        private static readonly Dictionary<string, double> s_most = new Dictionary<string, double>(24);

        public static long Begin => Stopwatch.GetTimestamp();

        /// <param name="what">A constant text.</param>
        public static void Took(string what, long from)
        {
            double ms = (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
            if (!s_most.TryGetValue(what, out double most) || ms > most) s_most[what] = ms;
            if (LR2HitchLog.On) LR2HitchLog.Took(what, from);
        }

        public static void Clear() => s_most.Clear();

        /// <summary>The longest of each kind, the longest first.</summary>
        public static string Describe()
        {
            var all = new List<KeyValuePair<string, double>>(s_most);
            all.Sort((a, b) => b.Value.CompareTo(a.Value));
            var s = new StringBuilder();
            foreach (var one in all) if (one.Value >= 0.1) s.Append(s.Length > 0 ? ", " : "").Append(one.Key).Append(' ').Append(one.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            return "longest own steps (ms): " + (s.Length > 0 ? s.ToString() : "none");
        }
    }
}
