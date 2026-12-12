using System;
using UnityEngine;

namespace LR2.Core
{
    public enum LR2GraphicsPreset { Low, Medium, High, Ultra }

    /// <summary>
    /// Stable named preset contract; UI and benchmarks do not depend on project quality indices.
    /// B213: presets map to quality levels by NAME. Before, the preset index was used as the level index, and level 0 is
    /// High Fidelity, so LOW ran the richest level and HIGH/ULTRA the cheapest (Performant).
    /// LOW = Performant, MEDIUM = Balanced, HIGH = High Fidelity, ULTRA = High Fidelity with ray tracing switched on.
    /// </summary>
    public static class GraphicsPresetContract
    {
        public static string Label(LR2GraphicsPreset preset) => preset.ToString().ToUpperInvariant();

        private static readonly string[][] LevelNames =
        {
            new[] { "Performant", "Low" },
            new[] { "Balanced", "Medium" },
            new[] { "High Fidelity", "High" },
            new[] { "High Fidelity", "Ultra" },
        };

        public static int ResolveQualityIndex(LR2GraphicsPreset preset)
        {
            var names = QualitySettings.names;
            if (names == null || names.Length == 0) return -1;
            foreach (var want in LevelNames[Mathf.Clamp((int)preset, 0, 3)])
                for (int i = 0; i < names.Length; i++)
                    if (string.Equals(names[i], want, StringComparison.OrdinalIgnoreCase)) return i;
            // unknown project levels: assume they are ordered best first (Unity's HDRP template order)
            int fromTop = Mathf.Clamp(names.Length - 1 - Mathf.Min((int)preset, 2) * (names.Length - 1) / 2, 0, names.Length - 1);
            return fromTop;
        }

        /// <summary>The preset matching the running quality level (for labels when nothing is saved).</summary>
        public static LR2GraphicsPreset FromQualityIndex(int index)
        {
            for (int p = 0; p < 3; p++)
                if (ResolveQualityIndex((LR2GraphicsPreset)p) == index) return (LR2GraphicsPreset)p;
            return LR2GraphicsPreset.High;
        }

        public static bool SupportsRayTracing => SystemInfo.supportsRayTracing;
    }
}
