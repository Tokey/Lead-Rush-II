using System;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B213: command-line graphics pins. They override the saved settings for this run only and are never written to
    /// PlayerPrefs, so a bench can fix its rendering without touching the player's choices.
    /// <list type="bullet">
    /// <item><c>-lr2Quality &lt;name|index&gt;</c>: HDRP quality level by name (Performant, Balanced, High Fidelity) or index.</item>
    /// <item><c>-lr2NoRayTracing</c>: DXR off whatever the setting says.</item>
    /// <item><c>-lr2Sky Physical|Hdri</c>: sky mode for this run.</item>
    /// <item><c>-lr2LegacyLighting</c>: the pre-B213 lighting controller (SSR/GI/AO only, GI off without DXR, sky untouched);
    /// the HLI bench uses it so iterations stay comparable with the ones before the lighting revamp.</item>
    /// <item><c>-lr2LightShots</c>: capture lighting comparison screenshots (see LR2.World.LightingShots).</item>
    /// </list>
    /// </summary>
    public static class LR2GraphicsCli
    {
        private static bool _parsed;
        private static int _qualityIndex = -1;
        private static bool _noRayTracing, _legacyLighting, _lightShots;
        private static int _sky = -1;
        private static string _qualityName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _parsed = false; _qualityIndex = -1; _sky = -1; _qualityName = null; }

        private static void Parse()
        {
            if (_parsed) return;
            _parsed = true;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (Eq(a, "-lr2NoRayTracing")) _noRayTracing = true;
                else if (Eq(a, "-lr2LegacyLighting")) _legacyLighting = true;
                else if (Eq(a, "-lr2LightShots")) _lightShots = true;
                else if (Eq(a, "-lr2Quality") && next != null) _qualityName = next;
                else if (Eq(a, "-lr2Sky") && next != null)
                    _sky = next.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? 1 : next.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? 0 : -1;
            }
        }

        private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Quality index pinned on the command line, or -1.</summary>
        public static int QualityIndex
        {
            get
            {
                Parse();
                if (_qualityIndex >= 0 || string.IsNullOrEmpty(_qualityName)) return _qualityIndex;
                var names = QualitySettings.names;
                if (names == null || names.Length == 0) return -1;
                if (int.TryParse(_qualityName, out int idx)) _qualityIndex = Mathf.Clamp(idx, 0, names.Length - 1);
                else
                    for (int i = 0; i < names.Length; i++)
                        if (Eq(names[i], _qualityName) || Eq(names[i].Replace(" ", ""), _qualityName.Replace(" ", ""))) { _qualityIndex = i; break; }
                if (_qualityIndex < 0) Debug.LogWarning($"[LR2] -lr2Quality {_qualityName}: no such quality level ({string.Join(", ", names)})");
                return _qualityIndex;
            }
        }

        public static bool NoRayTracing { get { Parse(); return _noRayTracing; } }
        public static bool LegacyLighting { get { Parse(); return _legacyLighting; } }
        public static bool LightShots { get { Parse(); return _lightShots; } }

        /// <summary>Sky mode pinned for this run (-1 none, 0 physical, 1 HDRI). LightingShots also sets it while capturing.</summary>
        public static int SkyOverride { get { Parse(); return _sky; } set { Parse(); _sky = value; } }
    }
}
