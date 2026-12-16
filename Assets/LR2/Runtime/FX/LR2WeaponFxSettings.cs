using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B242: one switch for the weapon effects v2 (flipbook muzzle flash, lit smoke, glowing barrel, hanging charm).
    /// It is off when the pinned benchmark look is requested (<c>-lr2LegacyLighting</c>) and in scripted runs, so captures and
    /// the human-likeness bench keep rendering exactly what they rendered before. <c>-lr2WeaponFxV2</c> turns it on for a
    /// scripted FX capture (it never beats LegacyLighting). A player can switch it off with the PlayerPrefs int
    /// <see cref="PrefKey"/> = 0.
    /// </summary>
    public static class LR2WeaponFxSettings
    {
        public const string PrefKey = "LR2_WeaponFxV2";
        public const string ForceFlag = "-lr2WeaponFxV2";

        private static int _state; // 0 = not read yet, 1 = on, 2 = off

        public static bool Enabled
        {
            get
            {
                if (_state == 0) _state = Compute() ? 1 : 2;
                return _state == 1;
            }
        }

        public static void SetEnabled(bool on)
        {
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            _state = 0;
        }

        private static bool Compute()
        {
            if (LR2GraphicsCli.LegacyLighting) return false;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag(ForceFlag)) return false;
            return PlayerPrefs.GetInt(PrefKey, 1) != 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _state = 0; }
    }
}
