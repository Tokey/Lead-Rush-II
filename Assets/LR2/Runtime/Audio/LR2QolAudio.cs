using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// Own-dice audio helper for small QoL sound additions and fixes so none of them draw from UnityEngine.Random
    /// (which perturbs bot behavior on scripted runs). Uses the same LCG constants as LR2MagDrop.
    /// </summary>
    public static class LR2QolAudio
    {
        private static uint s_seed = 918273645u;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_seed = 918273645u;
        }

        public static float Next()
        {
            s_seed = s_seed * 1664525u + 1013904223u;
            return (s_seed >> 8) / 16777216f;
        }

        public static AudioClip Pick(SoundSet set)
        {
            if (set == null || !set.IsValid) return null;
            if (set.clips.Length == 1) return set.clips[0];
            int idx = (int)(Next() * set.clips.Length) % set.clips.Length;
            return set.clips[idx];
        }

        public static float PickPitch(SoundSet set)
        {
            if (set == null) return 1f;
            float lo = Mathf.Min(set.pitch.x, set.pitch.y);
            float hi = Mathf.Max(set.pitch.x, set.pitch.y);
            return Mathf.Lerp(lo, hi, Next());
        }

        public static AudioSource PlaySet(
            SoundSet set,
            Vector3 pos,
            float volumeScale = 1f,
            float delay = 0f,
            bool ignoreOcclusion = false,
            float pitchMultiplier = 1f,
            float spatialOverride = -1f,
            int priorityOverride = -1,
            AudioCategory? categoryOverride = null)
        {
            if (set == null || !set.IsValid) return null;
            AudioClip clip = Pick(set);
            if (clip == null) return null;
            float pitch = PickPitch(set) * pitchMultiplier;
            float spatial = spatialOverride >= 0f ? spatialOverride : set.spatialBlend;
            int priority = priorityOverride >= 0 ? priorityOverride : set.priority;
            AudioCategory category = categoryOverride.HasValue ? categoryOverride.Value : set.category;
            return LR2Audio.PlayClip(
                clip, pos, set.volume * volumeScale, pitch,
                set.minDistance, set.maxDistance, spatial,
                category, priority, delay, null, ignoreOcclusion);
        }

        public static AudioSource Play2D(
            SoundSet set,
            float volumeScale = 1f,
            float pitchMultiplier = 1f,
            float delay = 0f,
            int priorityOverride = -1,
            AudioCategory? categoryOverride = null)
        {
            return PlaySet(
                set, Vector3.zero, volumeScale, delay,
                ignoreOcclusion: true, pitchMultiplier: pitchMultiplier,
                spatialOverride: 0f, priorityOverride: priorityOverride,
                categoryOverride: categoryOverride);
        }
    }
}
