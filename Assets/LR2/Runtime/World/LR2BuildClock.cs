using System.Diagnostics;
using System.Text;

namespace LR2.World
{
    /// <summary>What the building of a map costs, step by step, in one line of the log (<c>-lr2BuildClock</c>).</summary>
    internal static class LR2BuildClock
    {
        private static Stopwatch s_clock;
        private static StringBuilder s_line;
        private static double s_last;

        public static void Begin(string map)
        {
            if (!LR2.Core.LR2RunFlags.HasFlag("-lr2BuildClock")) { s_line = null; return; }
            s_clock = Stopwatch.StartNew();
            s_line = new StringBuilder("[LR2] BUILD CLOCK ").Append(map);
            s_last = 0;
        }

        /// <summary>The time since the last mark goes to <paramref name="step"/>.</summary>
        public static void Mark(string step)
        {
            if (s_line == null) return;
            double now = s_clock.Elapsed.TotalMilliseconds;
            s_line.Append(" | ").Append(step).Append(' ').Append((now - s_last).ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
            s_last = now;
        }

        public static void End()
        {
            if (s_line == null) return;
            UnityEngine.Debug.Log(s_line.Append(" | all ").Append(s_clock.ElapsedMilliseconds).ToString());
            s_line = null;
        }
    }
}
