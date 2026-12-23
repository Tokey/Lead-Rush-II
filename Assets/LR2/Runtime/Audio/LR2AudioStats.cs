using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// Runtime lookup for derived per-clip audio metrics exported to
    /// Resources/LR2/weapon_audio_stats.json by Tools/audio_weapon_repair.py.
    /// </summary>
    public static class LR2AudioStats
    {
        public readonly struct ClipStats
        {
            public readonly float LeadMs;
            public readonly float TransientMs;
            public readonly float TailAudibleSeconds;
            public readonly float ActiveRmsDbfs;
            public readonly float PeakDbfs;

            public ClipStats(float leadMs, float transientMs, float tailAudibleSeconds, float activeRmsDbfs, float peakDbfs)
            {
                LeadMs = leadMs;
                TransientMs = transientMs;
                TailAudibleSeconds = tailAudibleSeconds;
                ActiveRmsDbfs = activeRmsDbfs;
                PeakDbfs = peakDbfs;
            }
        }

        private static Dictionary<string, ClipStats> _stats;
        private static bool _loaded;

        private static readonly Regex EntryRegex = new Regex(
            "\"(?<key>[^\"]+)\"\\s*:\\s*\\{(?<body>[^\\}]*)\\}");

        private static readonly Regex FieldRegex = new Regex(
            "\"(?<name>[A-Za-z0-9_]+)\"\\s*:\\s*(?<val>-?\\d+(?:\\.\\d+)?)");

        public static int Count
        {
            get
            {
                EnsureLoaded();
                return _stats.Count;
            }
        }

        public static void Reload()
        {
            _loaded = false;
            EnsureLoaded();
        }

        public static bool TryGetClipStats(string clipName, out ClipStats stats)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(clipName))
            {
                stats = default;
                return false;
            }
            return _stats.TryGetValue(clipName, out stats);
        }

        public static float GetAudibleTailSeconds(AudioClip clip, float fallback = 0.85f)
        {
            if (clip == null) return fallback;
            if (TryGetClipStats(clip.name, out ClipStats stats) && stats.TailAudibleSeconds > 0.05f)
                return Mathf.Clamp(stats.TailAudibleSeconds, 0.12f, 1.25f);
            return Mathf.Clamp(clip.length, 0.15f, fallback);
        }

        public static float GetTransientSeconds(AudioClip clip, float fallback = 0f)
        {
            if (clip == null) return fallback;
            if (TryGetClipStats(clip.name, out ClipStats stats))
                return Mathf.Clamp(stats.TransientMs * 0.001f, 0f, 0.5f);
            return fallback;
        }

        // at the start of the program: the first shot of a match waited 50 ms for this table (most of it for compiling the two patterns)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            _stats = new Dictionary<string, ClipStats>(StringComparer.OrdinalIgnoreCase);

            var asset = Resources.Load<TextAsset>("LR2/weapon_audio_stats");
            if (asset == null || string.IsNullOrEmpty(asset.text))
                return;

            MatchCollection entries = EntryRegex.Matches(asset.text);
            for (int i = 0; i < entries.Count; i++)
            {
                string key = entries[i].Groups["key"].Value;
                string body = entries[i].Groups["body"].Value;
                if (string.IsNullOrEmpty(key) || !body.Contains("tailAudibleSeconds"))
                    continue;

                float leadMs = 0f;
                float transientMs = 0f;
                float tailSec = 0.85f;
                float rmsDbfs = -20f;
                float peakDbfs = -1f;

                MatchCollection fields = FieldRegex.Matches(body);
                for (int j = 0; j < fields.Count; j++)
                {
                    string name = fields[j].Groups["name"].Value;
                    if (!float.TryParse(fields[j].Groups["val"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
                        continue;
                    switch (name)
                    {
                        case "leadMs": leadMs = val; break;
                        case "transientMs": transientMs = val; break;
                        case "tailAudibleSeconds": tailSec = val; break;
                        case "activeRmsDbfs": rmsDbfs = val; break;
                        case "peakDbfs": peakDbfs = val; break;
                    }
                }

                _stats[key] = new ClipStats(leadMs, transientMs, tailSec, rmsDbfs, peakDbfs);
            }
        }
    }
}
