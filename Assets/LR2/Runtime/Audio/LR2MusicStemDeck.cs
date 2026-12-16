using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// B211: one music stem played by two AudioSources, A and B. Only one is audible at a time. A jump to another
    /// bar is made by starting the idle source at the new position with PlayScheduled and ending the playing one
    /// at the same dsp time, so the cut is sample accurate and needs no crossfade. Both sources always carry the
    /// same volume, because the director only writes source A.
    /// </summary>
    public sealed class LR2MusicStemDeck
    {
        public readonly AudioSource A;
        public readonly AudioSource B;
        private readonly AudioLowPassFilter _lpfA;
        private readonly AudioLowPassFilter _lpfB;
        private bool _aActive = true;

        public LR2MusicStemDeck(AudioSource a, AudioLowPassFilter lpfA, AudioSource b, AudioLowPassFilter lpfB)
        {
            A = a;
            B = b;
            _lpfA = lpfA;
            _lpfB = lpfB;
        }

        /// <summary>The source that is (or will be at the next jump time) the audible one.</summary>
        public AudioSource ActiveSource => _aActive ? A : B;
        public AudioClip Clip => A != null ? A.clip : null;

        public void SetClip(AudioClip clip)
        {
            if (A != null) A.clip = clip;
            if (B != null) B.clip = clip;
        }

        /// <summary>Stops both sources and makes A the active one again.</summary>
        public void Stop()
        {
            if (A != null) { if (A.isPlaying) A.Stop(); A.volume = 0f; A.pitch = 1f; }
            if (B != null) { if (B.isPlaying) B.Stop(); B.volume = 0f; B.pitch = 1f; }
            _aActive = true;
        }

        /// <summary>Starts the stem at <paramref name="startSample"/> at dsp time <paramref name="dsp"/>.</summary>
        public void Start(double dsp, int startSample)
        {
            var clip = Clip;
            if (clip == null || A == null) return;
            Stop();
            A.timeSamples = Mathf.Clamp(startSample, 0, Mathf.Max(0, clip.samples - 1));
            A.PlayScheduled(dsp);
        }

        /// <summary>At dsp time <paramref name="dsp"/> the audible source ends and the idle one starts at <paramref name="startSample"/>.</summary>
        public void Jump(double dsp, int startSample)
        {
            var clip = Clip;
            if (clip == null || A == null || B == null) return;
            AudioSource cur = _aActive ? A : B;
            AudioSource next = _aActive ? B : A;
            if (next.isPlaying) next.Stop();
            next.timeSamples = Mathf.Clamp(startSample, 0, Mathf.Max(0, clip.samples - 1));
            next.volume = cur.volume;
            next.PlayScheduled(dsp);
            cur.SetScheduledEndTime(dsp);
            _aActive = !_aActive;
        }

        /// <summary>Takes back a jump that has not happened yet: the queued source is stopped and the audible one plays on.</summary>
        public void CancelJump()
        {
            AudioSource queued = _aActive ? A : B, audible = _aActive ? B : A;
            if (queued == null || audible == null) return;
            queued.Stop();
            audible.SetScheduledEndTime(AudioSettings.dspTime + 36000.0);
            _aActive = !_aActive;
        }

        /// <summary>Copies the volume the director wrote on A to B.</summary>
        public void MirrorVolume()
        {
            if (B != null && A != null) B.volume = A.volume;
        }

        /// <summary>Sets the low-pass cutoff on both sources. The filter is switched off when it would do almost nothing.</summary>
        public void SetCutoff(float hz)
        {
            Apply(_lpfA, hz);
            Apply(_lpfB, hz);
        }

        private static void Apply(AudioLowPassFilter f, float hz)
        {
            if (f == null) return;
            bool want = hz < 19500f;
            if (f.enabled != want) f.enabled = want;
            if (want) f.cutoffFrequency = hz;
        }
    }
}
