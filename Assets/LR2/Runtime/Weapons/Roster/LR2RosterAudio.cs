using System;
using System.Collections.Generic;
using LR2.Audio;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// Voices of the roster guns, each cut from the recordings the project has: a gun's own shot played faster or slower, with a
    /// second gun's recording laid under it for weight or over it for snap, shortened or let ring. Made once, then kept.
    /// </summary>
    public static class LR2RosterAudio
    {
        private static readonly Dictionary<int, WeaponAudioProfile> s_profiles = new Dictionary<int, WeaponAudioProfile>(6);
        private static readonly List<AudioClip> s_made = new List<AudioClip>(96);
        private static readonly Dictionary<string, AudioClip> s_mixed = new Dictionary<string, AudioClip>(96);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var p in s_profiles.Values) if (p != null) Object.Destroy(p);
            foreach (var c in s_made) if (c != null) Object.Destroy(c);
            s_profiles.Clear();
            s_made.Clear();
            s_mixed.Clear();
        }

        /// <summary>Base recording, its speed; a second recording under it, its speed and share; decay per second added (0 = as it is);
        /// the low end lifted (0..1).</summary>
        private readonly struct Voice
        {
            public readonly string main, under;
            public readonly float rate, underRate, underGain, decay, low, gain;
            public Voice(string main, float rate, string under, float underRate, float underGain, float decay, float low, float gain)
            { this.main = main; this.rate = rate; this.under = under; this.underRate = underRate; this.underGain = underGain; this.decay = decay; this.low = low; this.gain = gain; }
        }

        private static Voice VoiceOf(RosterGun gun)
        {
            switch (gun)
            {
                case RosterGun.Smg: return new Voice("WA_Pistol", 0.93f, "WA_M4", 1.45f, 0.45f, 11f, 0.1f, 0.95f);
                case RosterGun.Shotgun: return new Voice("WA_FAL", 0.68f, "WA_SVD", 0.60f, 0.8f, 0f, 0.55f, 1.15f);
                case RosterGun.BoltRifle: return new Voice("WA_SVD", 0.80f, "WA_FAL", 0.55f, 0.65f, 0f, 0.4f, 1.15f);
                case RosterGun.Lmg: return new Voice("WA_AK12", 0.83f, "WA_FAL", 0.92f, 0.4f, 4f, 0.35f, 1.05f);
                case RosterGun.Revolver: return new Voice("WA_SVD", 1.22f, "WA_Pistol", 0.72f, 0.75f, 3f, 0.3f, 1.1f);
                default: return new Voice("WA_FAL", 1.1f, "WA_M4", 0.82f, 0.6f, 2f, 0.2f, 1.05f);
            }
        }

        public static WeaponAudioProfile GetProfile(RosterGun gun)
        {
            if (s_profiles.TryGetValue((int)gun, out var cached) && cached != null) return cached;
            Voice v = VoiceOf(gun);
            var main = Find(v.main) ?? Find("WA_AK12");
            var under = Find(v.under) ?? main;
            if (main == null) return null;                      // no gun of the pack is loaded yet: asked again with the next one

            var p = Object.Instantiate(main);
            p.name = "WA_Roster_" + gun;
            p.hideFlags = HideFlags.HideAndDontSave;
            p.firePlayer = Cut(main.firePlayer, under.firePlayer, v);
            p.fireFirstShot = Cut(main.fireFirstShot, under.fireFirstShot, v);
            p.fireNpcClose = Cut(main.fireNpcClose, under.fireNpcClose, v);
            p.fireNpcMed = Cut(main.fireNpcMed, under.fireNpcMed, v);
            p.fireNpcFar = Cut(main.fireNpcFar, under.fireNpcFar, v);
            p.fireNpcDistant = Cut(main.fireNpcDistant, under.fireNpcDistant, v);
            float tail = gun == RosterGun.Shotgun ? 0.82f : gun == RosterGun.BoltRifle ? 0.76f : gun == RosterGun.Lmg ? 0.88f : gun == RosterGun.Smg ? 1.18f : gun == RosterGun.BattleRifle ? 0.9f : 0.95f;
            p.fireTail = Pitched(main.fireTail, tail);
            p.fireTailInterior = Pitched(main.fireTailInterior, tail);
            // suppressed: the same cut of the suppressed recordings, so the two differ as the pack's do
            p.firePlayerSuppressed = Pitched(main.firePlayerSuppressed, v.rate);
            p.fireNpcSuppressed = Pitched(main.fireNpcSuppressed, v.rate);
            float metal = gun == RosterGun.Smg ? 1.18f : gun == RosterGun.Lmg ? 0.78f : gun == RosterGun.Revolver ? 1.3f : gun == RosterGun.Shotgun ? 0.84f : gun == RosterGun.BoltRifle ? 0.9f : 0.93f;
            p.fireMech = Pitched(main.fireMech, metal);
            p.fireMechAds = Pitched(main.fireMechAds, metal);
            p.magOut = Pitched(main.magOut, metal);
            p.magIn = Pitched(main.magIn, metal);
            p.boltCharge = Pitched(main.boltCharge, metal);
            p.equip = Pitched(main.equip, metal);
            p.dryFire = Pitched(main.dryFire, metal);
            var shot = p.firePlayer != null && p.firePlayer.IsValid ? p.firePlayer.clips[0] : null;
            Debug.Log($"[LR2] roster voice {gun}: {main.name} + {under.name}, own shot {(shot != null ? shot.name + " " + shot.length.ToString("F2") + " s" : "none")}");
            s_profiles[(int)gun] = p;
            return p;
        }

        private static WeaponAudioProfile Find(string name)
        {
            foreach (var p in Resources.FindObjectsOfTypeAll<WeaponAudioProfile>())
                if (p != null && p.name == name) return p;
            return null;
        }

        private static SoundSet Copy(SoundSet s) => new SoundSet(s.category, s.volume, s.maxDistance, s.spatialBlend)
        { clips = s.clips, pitch = s.pitch, minDistance = s.minDistance, priority = s.priority };

        private static SoundSet Pitched(SoundSet s, float rate)
        {
            if (s == null || !s.IsValid) return s;
            var c = Copy(s);
            c.pitch = s.pitch * rate;
            return c;
        }

        private static SoundSet Cut(SoundSet main, SoundSet under, Voice v)
        {
            if (main == null || !main.IsValid) return main;
            var set = Copy(main);
            var clips = new AudioClip[main.clips.Length];
            bool all = true;
            for (int i = 0; i < clips.Length; i++)
            {
                var u = under != null && under.IsValid ? under.clips[i % under.clips.Length] : null;
                clips[i] = Mix(main.clips[i], u, v);
                all &= clips[i] != null;
            }
            // a recording that cannot be read (streamed) is played at the gun's speed instead
            if (!all) return Pitched(main, v.rate);
            set.clips = clips;
            set.volume = Mathf.Min(2f, main.volume * v.gain);
            return set;
        }

        private static float[] Read(AudioClip clip, out int channels)
        {
            channels = 0;
            if (clip == null) return null;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return null;
            channels = clip.channels;
            return data;
        }

        private static AudioClip Mix(AudioClip main, AudioClip under, Voice v)
        {
            if (main == null) return null;
            string key = main.GetHashCode() + "/" + (under != null ? under.GetHashCode() : 0) + "/" + v.rate + "/" + v.underRate;
            if (s_mixed.TryGetValue(key, out var made) && made != null) return made;
            var a = Read(main, out int ac);
            if (a == null) return null;
            var b = Read(under, out int bc);
            int rate = main.frequency;
            double stepA = v.rate, stepB = b != null ? v.underRate * under.frequency / (double)rate : 1.0;
            int frames = (int)(a.Length / ac / stepA);
            if (b != null) frames = Math.Max(frames, (int)(b.Length / bc / stepB));
            frames = Math.Min(frames, rate * 3);
            var o = new float[frames * ac];
            var lp = new float[ac];
            float peak = 0f;
            for (int i = 0; i < frames; i++)
            {
                float t = i / (float)rate;
                float fade = v.decay > 0f ? Mathf.Exp(-v.decay * Mathf.Max(0f, t - 0.05f)) : 1f;
                for (int c = 0; c < ac; c++)
                {
                    float s = At(a, ac, c, i * stepA);
                    if (b != null) s += At(b, bc, Math.Min(c, bc - 1), i * stepB) * v.underGain;
                    lp[c] += 0.035f * (s - lp[c]);             // about 250 Hz
                    s = (s + lp[c] * v.low * 1.6f) * fade;
                    o[i * ac + c] = s;
                    peak = Mathf.Max(peak, Mathf.Abs(s));
                }
            }
            // as loud at its peak as the base recording; a soft knee where the two add up
            float basePeak = 0f;
            for (int i = 0; i < a.Length; i++) basePeak = Mathf.Max(basePeak, Mathf.Abs(a[i]));
            float scale = peak > 1e-4f ? Mathf.Min(0.98f, basePeak * 1.12f) / peak : 1f;
            int out_ = Math.Min(frames, rate / 100);
            for (int i = 0; i < frames; i++)
            {
                float end = i >= frames - out_ ? (frames - i) / (float)out_ : 1f;
                for (int c = 0; c < ac; c++)
                {
                    float s = o[i * ac + c] * scale * 1.15f;
                    o[i * ac + c] = Mathf.Clamp(s / (1f + 0.15f * Mathf.Abs(s)), -1f, 1f) * end;
                }
            }
            var clip = AudioClip.Create("LR2_Roster_" + main.name, frames, ac, rate, false);
            clip.SetData(o, 0);
            s_made.Add(clip);
            s_mixed[key] = clip;
            return clip;
        }

        private static float At(float[] d, int channels, int c, double frame)
        {
            int i = (int)frame, n = d.Length / channels;
            if (i >= n) return 0f;
            float t = (float)(frame - i);
            float x = d[i * channels + c], y = i + 1 < n ? d[(i + 1) * channels + c] : 0f;
            return x + (y - x) * t;
        }
    }
}
