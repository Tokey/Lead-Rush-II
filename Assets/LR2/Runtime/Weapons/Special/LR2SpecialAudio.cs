using System;
using System.Collections.Generic;
using LR2.Audio;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: procedural sound synthesis for the 5 special weapons plus case pickup chime.
    /// Reuses loaded rifle tails when available so echoes match the rest of the game; every
    /// clip is synthesized once at 44.1 kHz PCM and cached until domain reload.
    /// </summary>
    public static class LR2SpecialAudio
    {
        private const int SampleRate = 44100;

        private static readonly Dictionary<SpecialWeaponKind, WeaponAudioProfile> s_profiles = new Dictionary<SpecialWeaponKind, WeaponAudioProfile>(6);
        private static AudioClip s_laserVent;
        private static AudioClip s_gatlingSpin;
        private static AudioClip s_gatlingSear;
        private static AudioClip s_railCharge;
        private static AudioClip s_drumIndex;
        private static AudioClip s_pickupChime;
        private static AudioClip s_dryClick;
        private static readonly List<AudioClip> s_muffled = new List<AudioClip>(30);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var kv in s_profiles)
                if (kv.Value != null) Object.Destroy(kv.Value);
            s_profiles.Clear();
            foreach (var c in s_muffled) if (c != null) Object.Destroy(c);
            s_muffled.Clear();
            DestroyClip(ref s_laserVent);
            DestroyClip(ref s_gatlingSpin);
            DestroyClip(ref s_gatlingSear);
            DestroyClip(ref s_railCharge);
            DestroyClip(ref s_drumIndex);
            DestroyClip(ref s_pickupChime);
            DestroyClip(ref s_dryClick);
        }

        private static void DestroyClip(ref AudioClip c)
        {
            if (c != null) Object.Destroy(c);
            c = null;
        }

        public static void Warmup()
        {
            for (int i = 1; i <= LR2SpecialWeapons.Count; i++)
                GetProfile((SpecialWeaponKind)i);
            GetLaserVentClip();
            GetGatlingSpinClip();
            GetGatlingSearClip();
            GetRailChargeClip();
            GetDrumIndexClip();
            GetPickupChimeClip();
        }

        public static WeaponAudioProfile GetProfile(SpecialWeaponKind kind)
        {
            if (kind == SpecialWeaponKind.None) return null;
            if (s_profiles.TryGetValue(kind, out var cached) && cached != null) return cached;

            var p = ScriptableObject.CreateInstance<WeaponAudioProfile>();
            p.name = "WA_Special_" + kind;
            p.hideFlags = HideFlags.HideAndDontSave;

            AudioClip shotA = BuildShotClip(kind, 1);
            AudioClip shotB = BuildShotClip(kind, 2);
            AudioClip[] shots = { shotA, shotB };

            var donor = FindLoadedProfile("FAL") ?? FindLoadedProfile("AK12");
            float tailVol = kind == SpecialWeaponKind.LaserRifle ? 0.32f
                          : kind == SpecialWeaponKind.ArcGun ? 0.28f
                          : kind == SpecialWeaponKind.RailRifle ? 0.90f
                          : 0.65f;

            p.firePlayer = MakeSet(shots, 0.95f, 40f, 0.15f, AudioCategory.Weapons, 24);
            p.fireFirstShot = MakeSet(shots, 0.98f, 40f, 0.15f, AudioCategory.Weapons, 24);
            // as loud as the AK-12's recordings at each range (peak x volume, measured), and duller the farther, as hers are
            p.fireNpcClose = MakeSet(shots, 0.70f, 55f, 1f, AudioCategory.Weapons, 56);
            p.fireNpcMed = MakeSet(new[] { Muffled(shotA, 3800f), Muffled(shotB, 3800f) }, 0.44f, 105f, 1f, AudioCategory.Weapons, 96);
            p.fireNpcFar = MakeSet(new[] { Muffled(shotA, 1600f), Muffled(shotB, 1600f) }, 0.28f, 175f, 1f, AudioCategory.Weapons, 144);
            p.fireNpcDistant = MakeSet(new[] { Muffled(shotA, 750f), Muffled(shotB, 750f) }, 0.16f, 260f, 1f, AudioCategory.Weapons, 184);
            p.npcDistanceBands = new Vector3(18f, 40f, 80f);
            p.dryFire = MakeSet(new[] { GetDryClickClip() }, 0.70f, 12f, 0.8f, AudioCategory.Weapons, 48);
            p.fireModeSwitch = MakeSet(new[] { GetDryClickClip() }, 0.50f, 8f, 0.7f, AudioCategory.Weapons, 64);
            p.equip = MakeSet(new[] { GetDryClickClip() }, 0.55f, 12f, 0.5f, AudioCategory.Weapons, 64);

            if (donor != null && donor.fireTail != null && donor.fireTail.IsValid)
            {
                p.fireTail = MakeSet(donor.fireTail.clips, tailVol, 120f, 0.35f, AudioCategory.Weapons, 80);
                p.fireTail.pitch = kind == SpecialWeaponKind.RailRifle ? new Vector2(0.72f, 0.82f)
                                 : kind == SpecialWeaponKind.GrenadeLauncher ? new Vector2(0.78f, 0.88f)
                                 : new Vector2(1.02f, 1.14f);
            }
            if (donor != null && donor.fireTailInterior != null && donor.fireTailInterior.IsValid)
            {
                p.fireTailInterior = MakeSet(donor.fireTailInterior.clips, tailVol * 1.1f, 85f, 0.35f, AudioCategory.Weapons, 80);
                p.fireTailInterior.pitch = p.fireTail.pitch;
            }
            if (donor != null && donor.magOut != null && donor.magOut.IsValid) p.magOut = donor.magOut;
            if (donor != null && donor.magIn != null && donor.magIn.IsValid) p.magIn = donor.magIn;
            if (donor != null && donor.boltCharge != null && donor.boltCharge.IsValid) p.boltCharge = donor.boltCharge;
            if (kind == SpecialWeaponKind.Gatling && donor != null && donor.shellCasings != null && donor.shellCasings.IsValid)
                p.shellCasings = donor.shellCasings;

            s_profiles[kind] = p;
            return p;
        }

        /// <summary>The same shot as it comes over a distance: the highs gone (two one-pole low-passes), the peak as before.</summary>
        private static AudioClip Muffled(AudioClip source, float hz)
        {
            var data = new float[source.samples];
            source.GetData(data, 0);
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * hz / SampleRate), y1 = 0f, y2 = 0f, was = 0f, now = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                was = Mathf.Max(was, Mathf.Abs(data[i]));
                y1 += a * (data[i] - y1);
                y2 += a * (y1 - y2);
                data[i] = y2;
                now = Mathf.Max(now, Mathf.Abs(y2));
            }
            if (now > 1e-4f)
                for (int i = 0; i < data.Length; i++) data[i] *= was / now;
            var clip = AudioClip.Create($"{source.name}_{hz:0}", data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            s_muffled.Add(clip);
            return clip;
        }

        private static SoundSet MakeSet(AudioClip[] clips, float vol, float maxDist, float spatial, AudioCategory cat, int priority)
        {
            var s = new SoundSet(cat, vol, maxDist, spatial)
            {
                clips = clips,
                pitch = new Vector2(0.96f, 1.04f),
                minDistance = 4f,
                priority = priority,
            };
            return s;
        }

        private static WeaponAudioProfile FindLoadedProfile(string token)
        {
            foreach (var p in Resources.FindObjectsOfTypeAll<WeaponAudioProfile>())
                if (p != null && !p.name.StartsWith("WA_Special_", StringComparison.Ordinal) &&
                    p.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return p;
            return null;
        }

        private static AudioClip BuildShotClip(SpecialWeaponKind kind, int variant)
        {
            var rng = new System.Random(42900 + (int)kind * 101 + variant * 17);
            float dur;
            switch (kind)
            {
                case SpecialWeaponKind.LaserRifle: dur = 0.22f; break;
                case SpecialWeaponKind.Gatling: dur = 0.14f; break;
                case SpecialWeaponKind.RailRifle: dur = 0.72f; break;
                case SpecialWeaponKind.GrenadeLauncher: dur = 0.36f; break;
                case SpecialWeaponKind.ArcGun: dur = 0.24f; break;
                default: dur = 0.18f; break;
            }
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            double phaseA = 0.0, phaseB = 0.0;
            float lp = 0f, prev = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = t / dur;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = w - prev * 0.86f;
                prev = w;
                lp += 0.10f * (w - lp);
                float sample = 0f;

                switch (kind)
                {
                    case SpecialWeaponKind.LaserRifle:
                    {
                        // High-voltage plasma chirp (3200 -> 420 Hz) + crisp air snap + light sub punch
                        float f = Mathf.Lerp(3200f + variant * 90f, 420f, Mathf.Pow(u, 0.38f));
                        phaseA += 2.0 * Math.PI * f / SampleRate;
                        float chirp = (float)Math.Sin(phaseA) * Mathf.Exp(-t * 21f) * 0.72f;
                        float snap = hp * Mathf.Exp(-t * 48f) * 0.58f;
                        float sub = Mathf.Sin(2f * Mathf.PI * 125f * t) * Mathf.Exp(-t * 28f) * 0.32f;
                        sample = (chirp + snap + sub) * Mathf.Clamp01(t / 0.001f);
                        break;
                    }
                    case SpecialWeaponKind.Gatling:
                    {
                        // Punchy short autocannon bark + metallic bolt clatter
                        float f = Mathf.Lerp(145f + variant * 8f, 52f, Mathf.Clamp01(t * 14f));
                        phaseA += 2.0 * Math.PI * f / SampleRate;
                        float bark = (float)Math.Sin(phaseA) * Mathf.Exp(-t * 26f) * 0.92f;
                        float blast = (lp * 1.8f + hp * 0.65f) * Mathf.Exp(-t * 36f);
                        float clack = Mathf.Sin(2f * Mathf.PI * 1480f * t) * Mathf.Exp(-Mathf.Max(0f, t - 0.018f) * 140f) * (t > 0.018f ? 0.25f : 0f);
                        sample = (bark + blast + clack) * Mathf.Clamp01(t / 0.0008f);
                        break;
                    }
                    case SpecialWeaponKind.RailRifle:
                    {
                        // Thunderous electromagnetic boom + supersonic crack + metallic rail ring
                        float subF = Mathf.Lerp(130f, 34f, Mathf.Clamp01(t * 3.8f));
                        phaseA += 2.0 * Math.PI * subF / SampleRate;
                        phaseB += 2.0 * Math.PI * (820f + variant * 24f) / SampleRate;
                        float crack = hp * Mathf.Exp(-t * 38f) * 1.15f;
                        float boom = (float)Math.Sin(phaseA) * Mathf.Exp(-t * 4.5f) * 1.10f;
                        float roar = lp * 2.4f * Mathf.Exp(-t * 5.2f);
                        float chime = (float)Math.Sin(phaseB) * Mathf.Exp(-t * 9.5f) * 0.28f;
                        sample = (crack + boom + roar + chime) * Mathf.Clamp01(t / 0.001f);
                        break;
                    }
                    case SpecialWeaponKind.GrenadeLauncher:
                    {
                        // Hollow 40mm breech tube "thoomp"
                        float f = Mathf.Lerp(185f + variant * 6f, 64f, Mathf.Clamp01(t * 7.5f));
                        phaseA += 2.0 * Math.PI * f / SampleRate;
                        float thoomp = (float)Math.Sin(phaseA) * Mathf.Exp(-t * 11f) * 1.05f;
                        float air = lp * 1.9f * Mathf.Exp(-t * 16f);
                        float puff = hp * Mathf.Exp(-t * 60f) * 0.35f;
                        sample = (thoomp + air + puff) * Mathf.Clamp01(t / 0.002f);
                        break;
                    }
                    case SpecialWeaponKind.ArcGun:
                    {
                        // Jagged 60/120 Hz buzz + high-frequency plasma crackles
                        phaseA += 2.0 * Math.PI * 118f / SampleRate;
                        float buzz = Mathf.Sign((float)Math.Sin(phaseA)) * 0.28f * Mathf.Exp(-t * 9f);
                        float crackle = (rng.NextDouble() < 0.08 ? w * 1.45f : hp * 0.45f) * Mathf.Exp(-t * 14f);
                        float zap = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(2100f, 680f, u) * t) * Mathf.Exp(-t * 22f) * 0.42f;
                        sample = (buzz + crackle + zap) * Mathf.Clamp01(t / 0.001f);
                        break;
                    }
                }

                float endFade = Mathf.Clamp01((dur - t) / 0.015f);
                data[i] = Mathf.Clamp((float)Math.Tanh(sample * 1.35f) * endFade, -0.95f, 0.95f);
            }

            var clip = AudioClip.Create($"LR2_Spec_{kind}_{variant}", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip GetLaserVentClip()
        {
            if (s_laserVent != null) return s_laserVent;
            const float dur = 1.15f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            var rng = new System.Random(42951);
            float prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = w - prev * 0.78f;
                prev = w;
                float env = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 2.8f);
                float beep = t < 0.14f ? Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.25f * Mathf.Exp(-t * 14f) : 0f;
                data[i] = Mathf.Clamp((hp * 0.55f * env) + beep, -0.9f, 0.9f);
            }
            s_laserVent = AudioClip.Create("LR2_Spec_LaserVent", n, 1, SampleRate, false);
            s_laserVent.SetData(data, 0);
            return s_laserVent;
        }

        public static AudioClip GetGatlingSpinClip()
        {
            if (s_gatlingSpin != null) return s_gatlingSpin;
            const float dur = 0.5f; // seamless loop
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float whine = Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.35f
                            + Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.22f
                            + Mathf.Sin(2f * Mathf.PI * 660f * t) * 0.10f;
                float mod = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 24f * t);
                data[i] = Mathf.Clamp(whine * mod, -0.8f, 0.8f);
            }
            s_gatlingSpin = AudioClip.Create("LR2_Spec_GatlingSpin", n, 1, SampleRate, false);
            s_gatlingSpin.SetData(data, 0);
            return s_gatlingSpin;
        }

        public static AudioClip GetGatlingSearClip()
        {
            if (s_gatlingSear != null) return s_gatlingSear;
            const float dur = 0.08f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            var rng = new System.Random(42953);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float ping = Mathf.Sin(2f * Mathf.PI * 980f * t) * Mathf.Exp(-t * 65f) * 0.55f;
                data[i] = Mathf.Clamp(ping + w * Mathf.Exp(-t * 120f) * 0.35f, -0.85f, 0.85f);
            }
            s_gatlingSear = AudioClip.Create("LR2_Spec_GatlingSear", n, 1, SampleRate, false);
            s_gatlingSear.SetData(data, 0);
            return s_gatlingSear;
        }

        public static AudioClip GetRailChargeClip()
        {
            if (s_railCharge != null) return s_railCharge;
            const float dur = 0.65f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = t / dur;
                float f = Mathf.Lerp(220f, 1680f, u * u);
                phase += 2.0 * Math.PI * f / SampleRate;
                float tone = (float)(Math.Sin(phase) * 0.55 + Math.Sin(phase * 2.0) * 0.22);
                float env = Mathf.SmoothStep(0.08f, 0.92f, u);
                data[i] = Mathf.Clamp(tone * env, -0.9f, 0.9f);
            }
            s_railCharge = AudioClip.Create("LR2_Spec_RailCharge", n, 1, SampleRate, false);
            s_railCharge.SetData(data, 0);
            return s_railCharge;
        }

        public static AudioClip GetDrumIndexClip()
        {
            if (s_drumIndex != null) return s_drumIndex;
            const float dur = 0.075f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float click = Mathf.Sin(2f * Mathf.PI * 1240f * t) * Mathf.Exp(-t * 95f) * 0.5f
                            + Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 60f) * 0.4f;
                data[i] = Mathf.Clamp(click, -0.8f, 0.8f);
            }
            s_drumIndex = AudioClip.Create("LR2_Spec_DrumIndex", n, 1, SampleRate, false);
            s_drumIndex.SetData(data, 0);
            return s_drumIndex;
        }

        public static AudioClip GetPickupChimeClip()
        {
            if (s_pickupChime != null) return s_pickupChime;
            const float dur = 0.34f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float latch = Mathf.Sin(2f * Mathf.PI * 480f * t) * Mathf.Exp(-t * 36f) * 0.45f;
                float a = t > 0.05f ? Mathf.Sin(2f * Mathf.PI * 740f * (t - 0.05f)) * Mathf.Exp(-(t - 0.05f) * 14f) * 0.45f : 0f;
                float b = t > 0.13f ? Mathf.Sin(2f * Mathf.PI * 1110f * (t - 0.13f)) * Mathf.Exp(-(t - 0.13f) * 12f) * 0.42f : 0f;
                data[i] = Mathf.Clamp(latch + a + b, -0.85f, 0.85f);
            }
            s_pickupChime = AudioClip.Create("LR2_Spec_PickupChime", n, 1, SampleRate, false);
            s_pickupChime.SetData(data, 0);
            return s_pickupChime;
        }

        private static AudioClip GetDryClickClip()
        {
            if (s_dryClick != null) return s_dryClick;
            const float dur = 0.045f;
            int n = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                data[i] = Mathf.Sin(2f * Mathf.PI * 1820f * t) * Mathf.Exp(-t * 140f) * 0.8f;
            }
            s_dryClick = AudioClip.Create("LR2_Spec_DryClick", n, 1, SampleRate, false);
            s_dryClick.SetData(data, 0);
            return s_dryClick;
        }
    }
}
