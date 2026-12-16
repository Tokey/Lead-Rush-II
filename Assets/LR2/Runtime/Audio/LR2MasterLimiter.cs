using System;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// Soft-knee master bus brickwall limiter attached to the active AudioListener.
    /// Prevents summed gunfire + tails + explosions from hard-clipping above -1.0 dBFS.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2MasterLimiter : MonoBehaviour
    {
        private const float CeilingLinear = 0.8912509f; // -1.0 dBFS
        private const float KneeStartLinear = 0.7079458f; // -3.0 dBFS

        private static LR2MasterLimiter _instance;
        private static float _lastPeakBeforeLimit;
        private static float _lastGainReductionDb;

        private float _envelope = 1f;

        public static bool IsActive => _instance != null && _instance.isActiveAndEnabled;
        public static float LastPeakBeforeLimit => _lastPeakBeforeLimit;
        public static float LastGainReductionDb => _lastGainReductionDb;

        public static void EnsureAttached(AudioListener listener)
        {
            if (listener == null) return;
            var existing = listener.GetComponent<LR2MasterLimiter>();
            if (existing == null)
                existing = listener.gameObject.AddComponent<LR2MasterLimiter>();
            existing.enabled = true;
            _instance = existing;
        }

        private void OnEnable()
        {
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (data == null || data.Length == 0 || channels <= 0)
                return;

            int frames = data.Length / channels;
            float blockPeak = 0f;
            float minGain = 1f;
            const float releaseCoeff = 0.996f;

            for (int f = 0; f < frames; f++)
            {
                int baseIdx = f * channels;
                float framePeak = 0f;
                for (int c = 0; c < channels; c++)
                {
                    float abs = Math.Abs(data[baseIdx + c]);
                    if (abs > framePeak) framePeak = abs;
                }

                if (framePeak > blockPeak) blockPeak = framePeak;

                float targetGain = 1f;
                if (framePeak > KneeStartLinear)
                {
                    // Soft-knee compression into -1.0 dBFS ceiling.
                    float excess = framePeak - KneeStartLinear;
                    float compressed = KneeStartLinear + (CeilingLinear - KneeStartLinear) * (excess / (excess + (CeilingLinear - KneeStartLinear)));
                    if (compressed > CeilingLinear) compressed = CeilingLinear;
                    targetGain = compressed / framePeak;
                }

                if (targetGain < _envelope)
                    _envelope = targetGain; // Instant attack
                else
                    _envelope = _envelope * releaseCoeff + targetGain * (1f - releaseCoeff);

                if (_envelope < minGain) minGain = _envelope;

                for (int c = 0; c < channels; c++)
                {
                    float s = data[baseIdx + c] * _envelope;
                    if (s > CeilingLinear) s = CeilingLinear;
                    else if (s < -CeilingLinear) s = -CeilingLinear;
                    data[baseIdx + c] = s;
                }
            }

            _lastPeakBeforeLimit = blockPeak;
            _lastGainReductionDb = minGain < 0.9999f ? 20f * (float)Math.Log10(Math.Max(minGain, 1e-4f)) : 0f;
        }
    }
}
