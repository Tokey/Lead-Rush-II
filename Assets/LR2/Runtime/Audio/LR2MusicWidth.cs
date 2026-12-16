using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// B211: stereo width for one music source. Runs on the audio thread (mid/side: the side signal is scaled).
    /// 1 leaves the music untouched, below 1 narrows it toward mono, above 1 widens it. The conductor writes
    /// <see cref="Shared"/> from the main thread; each source ramps to it inside every audio buffer so there are no steps.
    /// Costs a few multiplications per sample and does nothing when the width is exactly 1.
    /// </summary>
    public sealed class LR2MusicWidth : MonoBehaviour
    {
        /// <summary>Target width for all music sources (written by the main thread, read by the audio thread).</summary>
        public static volatile float Shared = 1f;

        private float _w = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Shared = 1f;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (channels < 2) return;
            float target = Shared;
            if (target == 1f && _w == 1f) return;

            int frames = data.Length / channels;
            float step = frames > 0 ? (target - _w) / frames : 0f;
            float w = _w;
            for (int f = 0; f < frames; f++)
            {
                w += step;
                int i = f * channels;
                float l = data[i];
                float r = data[i + 1];
                float mid = (l + r) * 0.5f;
                float side = (l - r) * 0.5f * w;
                data[i] = mid + side;
                data[i + 1] = mid - side;
            }
            _w = target;
        }
    }
}
