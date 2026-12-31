using System.Collections.Generic;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// The small fixes of audit items 15 to 32 (B436). Each has its own switch <c>-lr2No&lt;name&gt;</c>.
    /// <c>-lr2TweakLog</c> writes one line whenever one of them does something.
    /// </summary>
    public static class LR2Tweaks
    {
        private static readonly Dictionary<string, bool> s_on = new Dictionary<string, bool>();
        private static bool? s_log;

        /// <summary>Unscaled time of the last round that spawn protection stopped on the soldier seen through his own eyes.</summary>
        public static float ShieldHitAt = -10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on.Clear(); s_log = null; ShieldHitAt = -10f; }

        public static bool On(string name)
        {
            if (!s_on.TryGetValue(name, out bool on)) s_on[name] = on = !LR2RunFlags.HasFlag("-lr2No" + name);
            return on;
        }

        public static bool Logging => s_log ??= LR2RunFlags.HasFlag("-lr2TweakLog");

        public static void Log(string name, string what = "")
        {
            if (Logging) Debug.Log($"[LR2] TWEAK {name} t={Time.time:F2} {what}");
        }
    }
}
