using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B440: Runtime gate for extra explosive barrels, enhanced barrel/gas-bottle warning life,
    /// per-map great tank / tanker ship, and LR2GreatBlast shockwave explosions.
    /// Everything restores the exact previous behavior when <c>-lr2NoGreatBlast</c> is set.
    /// </summary>
    public static class LR2GreatBlastGate
    {
        private static bool? s_netSetting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_netSetting = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HostDefaults()
        {
            // A phone saves effects by switching the great explosions off for itself. As a host it must not switch them off for the
            // PCs that join: they bring barrels and a tank that are part of the match
            LR2.Net.NetSettings.OwnGreatExplosions = LR2.Net.NetCross.Phone ? RunAllows : OwnDefault;
        }

        /// <summary>Default wish for this PC (used when hosting a network match).</summary>
        public static bool OwnDefault => !LR2RunFlags.HasFlag("-lr2NoGreatBlast") && RunAllows;

        private static bool RunAllows => !LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2GreatBlast");

        /// <summary>Called by NetGame when lobby/match settings apply.</summary>
        public static void TakeMatch(bool on) => s_netSetting = on;

        /// <summary>Called by NetGame when leaving a network match.</summary>
        public static void LeaveMatch() => s_netSetting = null;

        /// <summary>Master gate for B440.</summary>
        public static bool Enabled
        {
            get
            {
                if (LR2.Game.ExperimentSessionRunner.PlainWorld) return false;
                // in a network match the host's word counts for all: these explosions bring barrels and a tank that stop
                // bullets and people, so nobody may be without them on his own
                if (s_netSetting.HasValue) return s_netSetting.Value;
                if (LR2RunFlags.HasFlag("-lr2NoGreatBlast")) return false;
                var settings = LR2.Game.LR2Session.ActiveSettings ?? LR2.Game.LR2Session.PendingSettings;
                if (settings != null && !settings.greatExplosions) return false;
                return OwnDefault;
            }
        }

        /// <summary>True when extra runtime explosive barrel pairs/groups should spawn on maps.</summary>
        public static bool ExtraBarrelsOn => Enabled && !LR2RunFlags.HasFlag("-lr2NoExtraBarrels");

        /// <summary>True when each map's single great tank or tanker ship should spawn.</summary>
        public static bool GreatTankOn => Enabled && !LR2RunFlags.HasFlag("-lr2NoGreatTank");
    }
}
