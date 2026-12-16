using System.Collections.Generic;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// B248: the moment of the loud click inside a handling recording (magazine out, magazine in, bolt). The recordings start
    /// 4 to 360 ms before their click, so a sound started at the moment a part clicks on the gun was heard that much late (user
    /// 12-15: "some of the reload anims are not synced"). Measured once per clip, when the gun is drawn, and kept.
    /// </summary>
    public static class LR2ClipClick
    {
        private const float WindowSeconds = 0.004f;
        private const float Share = 0.75f;    // of the loudest window: what counts as a click

        private static readonly Dictionary<AudioClip, Vector2> Known = new Dictionary<AudioClip, Vector2>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Known.Clear();

        /// <summary>Seconds from the start of the clip to its first loud click, or to its last one. 0 when it cannot be read.</summary>
        public static float Seconds(AudioClip clip, bool last)
        {
            if (clip == null) return 0f;
            if (!Known.TryGetValue(clip, out var v)) Known[clip] = v = Measure(clip);
            return last ? v.y : v.x;
        }

        public static void Prepare(SoundSet set)
        {
            if (set == null || set.clips == null) return;
            foreach (var clip in set.clips) Seconds(clip, false);
        }

        private static Vector2 Measure(AudioClip clip)
        {
            if (clip.loadType != AudioClipLoadType.DecompressOnLoad || clip.loadState != AudioDataLoadState.Loaded) return Vector2.zero;
            int channels = clip.channels;
            var data = new float[clip.samples * channels];
            if (!clip.GetData(data, 0)) return Vector2.zero;
            int step = Mathf.Max(1, Mathf.RoundToInt(clip.frequency * WindowSeconds * 0.5f)) * channels;
            int windows = data.Length / step - 1;
            if (windows < 2) return Vector2.zero;
            var energy = new float[windows];
            float max = 0f;
            for (int w = 0; w < windows; w++)
            {
                float sum = 0f;
                for (int i = w * step; i < (w + 2) * step; i++) sum += data[i] * data[i];
                energy[w] = sum;
                if (sum > max) max = sum;
            }
            if (max <= 0f) return Vector2.zero;
            float need = max * Share * Share; // energy goes with the square of the level
            int first = -1, end = -1;
            for (int w = 0; w < windows; w++)
            {
                if (energy[w] < need) continue;
                bool peak = (w == 0 || energy[w] >= energy[w - 1]) && (w == windows - 1 || energy[w] >= energy[w + 1]);
                if (!peak) continue;
                if (first < 0) first = w;
                end = w;
            }
            if (first < 0) return Vector2.zero;
            float seconds = step / (float)(channels * clip.frequency);
            return new Vector2((first + 1) * seconds, (end + 1) * seconds);
        }
    }
}
