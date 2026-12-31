using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B442: Runtime gate for knife executions (from behind or against an off-guard target).
    /// Restores the exact previous stab-only behavior when <c>-lr2NoExecutions</c> is set.
    /// </summary>
    public static class LR2ExecutionGate
    {
        public const string OffFlag = "-lr2NoExecutions";

        private static bool? s_netSetting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_netSetting = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HostDefaults()
        {
            LR2.Net.NetSettings.OwnExecutions = OwnDefault;
        }

        /// <summary>True when the command-line kill-switch is set.</summary>
        public static bool FlagOff => LR2RunFlags.HasFlag(OffFlag);

        /// <summary>Default wish for this PC (used when hosting a network match).</summary>
        public static bool OwnDefault => !LR2RunFlags.HasFlag(OffFlag);

        /// <summary>Called by NetGame when lobby/match settings apply.</summary>
        public static void TakeMatch(bool on) => s_netSetting = on;

        /// <summary>Called by NetGame when leaving a network match.</summary>
        public static void LeaveMatch() => s_netSetting = null;

        /// <summary>Master gate for B442 executions.</summary>
        public static bool Enabled
        {
            get
            {
                if (LR2RunFlags.HasFlag(OffFlag)) return false;
                if (s_netSetting.HasValue) return s_netSetting.Value;
                var settings = LR2.Game.LR2Session.ActiveSettings ?? LR2.Game.LR2Session.PendingSettings;
                if (settings != null && !settings.executions) return false;
                return true;
            }
        }
    }
}
