using System;
using System.Runtime.CompilerServices;
using LR2.Weapons;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.Audio
{
    /// <summary>
    /// The shot of the pistol WITHOUT its suppressor (user 12-22: "the pistol currently without a surpressor, sounds surpressed.
    /// change the sound to be not surpressed as surpressor is not equipped", and "by default make it equip surpressior and the current
    /// sound is great"). With the suppressor on, the pistol plays the clips the bare one had until now (LR2GunAudio).
    /// <para>
    /// The old open clips were a thump and a lot of hiss: 57 % of the first 50 ms over 2 kHz and 3 % between 150 and 500 Hz, because
    /// half of them was the recording of the suppressed 1911. That is what a suppressor leaves of a shot, and a test that knows 1173
    /// labelled recordings calls them suppressed too. An open .45 is one hard front, a bark between 300 and 2000 Hz, a push near
    /// 100 Hz and a roll. The project has no such recording, so the clips are made here, once, while the map loads:
    /// </para>
    /// <para>
    /// the front out of the AK-12's shot from close by and the roll out of the FAL's (both are in the profiles, nothing played
    /// them), a pressure wave of 0.7 ms with its return from the ground 7 ms later, and a push of about five half waves. The echo
    /// is the recorded one of the rifles, played 12 % faster. Four versions: at the gun, 22 to 35 m, 35 to 70 m, farther. No asset
    /// is written and no content has to be built again. Settings and measurements: Tools/pistol_shot_check.py, Docs/TOOLING.md.
    /// </para>
    /// </summary>
    public static class LR2PistolShot
    {
        /// <summary>The slide is heard this long after the front, not on top of it (seconds).</summary>
        public const float SlideAt = 0.010f;

        internal const int Rate = 48000;
        private const int NearTakes = 6, FarTakes = 4;
        private const float EchoPitch = 1.12f;
        private const string OpenName = "WA_Pistol_Open45";

        private static WeaponAudioProfile s_open, s_from;
        private static bool s_failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_open = null; s_from = null; s_failed = false; }

        public static bool IsOpen(WeaponAudioProfile a) => a != null && a == s_open;

        /// <summary>The profile with the open shot, made out of the pistol's own. The one that came in when it could not be made.</summary>
        public static WeaponAudioProfile Open(WeaponAudioProfile pistol)
        {
            if (pistol == null || pistol == s_open) return pistol;
            if (s_open != null && s_from == pistol && s_open.firePlayer.clips[0] != null) return s_open;
            if (s_failed) return pistol;
            try { s_open = Build(pistol); s_from = pistol; }
            catch (Exception e)
            {
                s_failed = true;
                Debug.LogError($"[LR2] the open pistol shot could not be made, the old one plays: {e}");
                return pistol;
            }
            return s_open;
        }

        /// <summary>Makes the clips while a map loads (about 50 ms); without this the first open shot of a match would wait for them.</summary>
        public static void Prepare()
        {
            var pistol = Loaded("Pistol");
            if (pistol != null) Open(pistol);
        }

        private static WeaponAudioProfile Loaded(string part)
        {
            foreach (var p in Resources.FindObjectsOfTypeAll<WeaponAudioProfile>())
                if (p != null && p.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0 && p.name != OpenName) return p;   // one made in an earlier run of the editor may still be there
            return null;
        }

        private static WeaponAudioProfile Build(WeaponAudioProfile pistol)
        {
            LR2.Core.LR2HitchLog.Mark("open pistol shot made");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var ak = Loaded("AK12");
            var fal = Loaded("FAL");
            Recording[] fronts = Read(ak != null ? ak.fireNpcClose : null, out int real);
            Recording[] rolls = Read(fal != null ? fal.fireNpcClose : null, out int realRolls);
            if (fronts.Length == 0) fronts = Made(true);
            if (rolls.Length == 0) rolls = Made(false);

            var open = Object.Instantiate(pistol);
            open.name = OpenName;
            open.firePlayer = Set(pistol.firePlayer, Clips("Near", Near, NearTakes, 2, fronts, rolls), 1f);
            open.fireFirstShot = new SoundSet(AudioCategory.Weapons, 1f, 40f, 0.15f);      // the first round is the same shot
            open.fireNpcClose = Set(pistol.fireNpcClose, open.firePlayer.clips, 1f);
            open.fireNpcMed = Set(pistol.fireNpcMed, Clips("Mid", Mid, FarTakes, 1, fronts, rolls), 1f);
            open.fireNpcFar = Set(pistol.fireNpcFar, Clips("Far", Far, FarTakes, 1, fronts, rolls), 0.88f);
            open.fireNpcDistant = Set(pistol.fireNpcDistant, Clips("Distant", Distant, FarTakes, 1, fronts, rolls), 0.52f);
            open.fireMech.volume *= 0.73f;
            open.fireMechAds.volume *= 0.73f;
            bool echo = ak != null && ak.fireTail.IsValid, room = ak != null && ak.fireTailInterior.IsValid;
            open.fireTail = echo ? Echo(ak.fireTail, 0.60f) : Set(pistol.fireTail, pistol.fireTail.clips, 0.80f);
            open.fireTailInterior = room ? Echo(ak.fireTailInterior, 0.70f) : Set(pistol.fireTailInterior, pistol.fireTailInterior.clips, 0.90f);

            Debug.Log(FormattableString.Invariant($"[LR2] open pistol shot: {NearTakes + 3 * FarTakes} clips out of {real} + {realRolls} recordings, echo recorded {echo}, room {room}, {clock.Elapsed.TotalMilliseconds:0} ms"));
            return open;
        }

        private static SoundSet Set(SoundSet like, AudioClip[] clips, float volume) =>
            new SoundSet(like.category, volume, like.maxDistance, like.spatialBlend) { clips = clips, pitch = like.pitch, minDistance = like.minDistance, priority = like.priority };

        private static SoundSet Echo(SoundSet rifle, float volume)
        {
            var s = Set(rifle, rifle.clips, volume);
            s.pitch = new Vector2(EchoPitch - 0.05f, EchoPitch + 0.05f);
            return s;
        }

        private static AudioClip[] Clips(string name, in Recipe r, int takes, int channels, Recording[] fronts, Recording[] rolls)
        {
            var clips = new AudioClip[takes];
            for (int i = 0; i < takes; i++)
            {
                float[] data = Make(r, fronts[i % fronts.Length], rolls[i % rolls.Length], rolls[(i + 3) % rolls.Length], Vary[i % Vary.Length], channels);
                clips[i] = AudioClip.Create($"LR2_Open45_{name}{i + 1}", data.Length / channels, channels, Rate, false);
                clips[i].SetData(data, 0);
            }
            return clips;
        }

        // ------------------------------------------------------------------------------------------------ the recordings
        /// <summary>One shot as the engine holds it, in one channel, with the sample where it starts (10 % of its peak).</summary>
        internal sealed class Recording
        {
            private readonly float[] _d;
            private readonly double _rate;
            private readonly int _on;

            public Recording(float[] mono, int rate)
            {
                _d = mono;
                _rate = rate;
                float peak = 0f;
                for (int i = 0; i < mono.Length; i++) peak = Math.Max(peak, Math.Abs(mono[i]));
                while (_on < mono.Length - 1 && Math.Abs(mono[_on]) < 0.1f * peak) _on++;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double At(double secondsFromStart)
            {
                double x = _on + secondsFromStart * _rate;
                if (x < 0.0) return 0.0;
                int i = (int)x;
                if (i >= _d.Length - 1) return 0.0;
                double f = x - i;
                return _d[i] * (1.0 - f) + _d[i + 1] * f;
            }
        }

        private static Recording[] Read(SoundSet set, out int real)
        {
            var list = new System.Collections.Generic.List<Recording>(6);
            if (set != null && set.IsValid)
                foreach (var clip in set.clips)
                {
                    if (clip == null || clip.loadType != AudioClipLoadType.DecompressOnLoad) continue;
                    if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData()) continue;
                    if (clip.loadState != AudioDataLoadState.Loaded) continue;
                    int ch = clip.channels;
                    var all = new float[clip.samples * ch];
                    if (!clip.GetData(all, 0)) continue;
                    var mono = new float[clip.samples];
                    for (int i = 0; i < mono.Length; i++)
                    {
                        float s = 0f;
                        for (int c = 0; c < ch; c++) s += all[i * ch + c];
                        mono[i] = s / ch;
                    }
                    list.Add(new Recording(mono, clip.frequency));
                }
            real = list.Count;
            return list.ToArray();
        }

        /// <summary>When the recordings cannot be read: noise with the run of a shot. Plainer, but still an open gun.</summary>
        internal static Recording[] Made(bool front)
        {
            var made = new Recording[NearTakes];
            for (int k = 0; k < made.Length; k++)
            {
                var rng = new System.Random((front ? 4501 : 4521) + k);
                var d = new float[(int)(Rate * (front ? 0.12f : 0.6f))];
                double low = 0.0;
                for (int i = 0; i < d.Length; i++)
                {
                    double t = i / (double)Rate, w = rng.NextDouble() * 2.0 - 1.0;
                    low += (front ? 0.30 : 0.10) * (w - low);
                    double run = front ? 0.9 * Math.Exp(-t / 0.004) + 0.12 * Math.Exp(-t / 0.030) : 0.5 * Math.Exp(-t / 0.006) + 0.16 * Math.Exp(-t / 0.160);
                    d[i] = (float)Math.Tanh((front ? low * 1.6 + w * 0.4 : low * 3.0) * run * 1.6);
                }
                made[k] = new Recording(d, Rate);
            }
            return made;
        }

        // ------------------------------------------------------------------------------------------------ the shot
        /// <summary>How the takes of one version differ: speed of the front, the roll and the push.</summary>
        private static readonly float[] Vary = { 0f, 0.013f, -0.011f, 0.019f, -0.017f, 0.007f };

        /// <summary>What one version is made of. Seconds, Hz, dB; the rest are factors.</summary>
        internal struct Recipe
        {
            public float length, air;                       // of the clip; the highest frequency the distance lets through, 0 = all
            public float bark, barkDb, hissDb, hold, fall;  // the front: the middle raised, the top raised, full for hold, then gone in fall
            public float roll, rollFall, rollTop;
            public float push;
            public float drive, press;                      // how dense the front is, and all of it together
        }

        internal static readonly Recipe Near = new Recipe { length = 0.52f, air = 0f, bark = 840f, barkDb = 6f, hissDb = 5.2f, hold = 0.013f, fall = 0.050f, roll = 1.05f, rollFall = 0.14f, rollTop = 5200f, push = 1.25f, drive = 2.9f, press = 1.5f };
        internal static readonly Recipe Mid = new Recipe { length = 0.52f, air = 7500f, bark = 840f, barkDb = 6f, hissDb = 4f, hold = 0.010f, fall = 0.050f, roll = 0.70f, rollFall = 0.12f, rollTop = 5200f, push = 1.0f, drive = 2.9f, press = 1.5f };
        internal static readonly Recipe Far = new Recipe { length = 0.60f, air = 5000f, bark = 700f, barkDb = 5f, hissDb = 1f, hold = 0.005f, fall = 0.045f, roll = 1.50f, rollFall = 0.15f, rollTop = 5000f, push = 0.9f, drive = 2.0f, press = 1.2f };
        internal static readonly Recipe Distant = new Recipe { length = 0.70f, air = 2300f, bark = 600f, barkDb = 4f, hissDb = 0f, hold = 0.006f, fall = 0.050f, roll = 1.30f, rollFall = 0.20f, rollTop = 2600f, push = 0.7f, drive = 1.6f, press = 1.1f };

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal static float[] Make(in Recipe r, Recording front, Recording rollLeft, Recording rollRight, float vary, int channels)
        {
            const double Speed = 1.12, Cut = 110.0, WaveLevel = 0.5, WaveSeconds = 0.0007, Start = 0.0006, Ground = 0.0071;
            const double PushAt = 0.0065, PushFrom = 138.0, PushTo = 79.0, PushDrop = 0.0095, PushRise = 0.0022, PushFall = 0.017;
            int n = (int)(r.length * (double)Rate + 0.5);
            var y = new float[n * channels];
            double loudest = 1e-9, step = 1.0 / Rate;
            double fallStep = Math.Exp(-step / r.fall), rollStep = Math.Exp(-step / r.rollFall);
            double back = Start + Ground * (1.0 + vary), turn = 2.0 * Math.PI * (1.0 + 1.6 * vary);
            for (int c = 0; c < channels; c++)
            {
                Recording roll = c == 0 ? rollLeft : rollRight;      // two different shots left and right: the width of the open air; the front stays in the middle
                Biquad cut = Biquad.HighPass(Cut), bark = Biquad.Peak(r.bark, 0.8, r.barkDb), hiss = Biquad.HighShelf(3000.0, r.hissDb);
                Biquad rollCut = Biquad.HighPass(Cut), rollTop = Biquad.LowPass(r.rollTop), air = Biquad.LowPass(r.air > 0f ? r.air : 20000.0);
                double fall = 1.0, rollFall = 1.0;
                for (int i = 0; i < n; i++)
                {
                    double t = i * step;
                    double f = hiss.Run(bark.Run(cut.Run(front.At(t * Speed * (1.0 + vary) - Start))));
                    fall = t > r.hold ? (fall == 1.0 ? Math.Exp((r.hold - t) / r.fall) : fall * fallStep) : 1.0;
                    double g = rollTop.Run(rollCut.Run(roll.At(0.010 + t * (1.0 - vary)))) * r.roll * rollFall * Math.Min(1.0, Math.Max(0.0, (t - 0.012) / 0.020));
                    rollFall *= rollStep;
                    double x = f * fall + g + WaveLevel * (Wave((t - Start) / WaveSeconds) + 0.35 * Wave((t - back) / (WaveSeconds * 1.6)));
                    if (r.air > 0f) x = air.Run(x);
                    double u = t - PushAt, push = 0.0;
                    if (u > 0.0 && u < 0.25)
                        push = r.push * Math.Sin(turn * (PushTo * u + (PushFrom - PushTo) * PushDrop * (1.0 - Math.Exp(-u / PushDrop)))) * (1.0 - Math.Exp(-u / PushRise)) * Math.Exp(-u / PushFall);
                    x = Math.Tanh(r.press * (Math.Tanh(r.drive * x) + push));
                    if (Math.Abs(x) > loudest) loudest = Math.Abs(x);
                    y[i * channels + c] = (float)x;
                }
            }
            double level = 0.89 / loudest;
            for (int i = 0; i < n; i++)
            {
                float k = (float)(level * Math.Min(1.0, (r.length - i * step) / 0.06));
                for (int c = 0; c < channels; c++) y[i * channels + c] *= k;
            }
            return y;
        }

        /// <summary>The pressure of a blast: a sharp push and a longer, weaker pull. x = time over the length of the push.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Wave(double x) => x < 0.0 || x >= 12.0 ? 0.0 : (1.0 - x) * Math.Exp(-0.9 * x);

        /// <summary>The usual second order filters (R. Bristow-Johnson's formulas).</summary>
        private struct Biquad
        {
            private double _b0, _b1, _b2, _a1, _a2, _z1, _z2;

            private Biquad(double b0, double b1, double b2, double a0, double a1, double a2)
            {
                _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
                _z1 = 0.0; _z2 = 0.0;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double Run(double x)
            {
                double y = _b0 * x + _z1;
                _z1 = _b1 * x - _a1 * y + _z2;
                _z2 = _b2 * x - _a2 * y;
                return y;
            }

            private const double Flat = 0.707;

            private static void Turn(double f, double q, out double c, out double a)
            {
                double w = 2.0 * Math.PI * f / Rate;
                c = Math.Cos(w);
                a = Math.Sin(w) / (2.0 * q);
            }

            public static Biquad HighPass(double f) { Turn(f, Flat, out double c, out double a); return new Biquad((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a); }
            public static Biquad LowPass(double f) { Turn(f, Flat, out double c, out double a); return new Biquad((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a); }
            public static Biquad Peak(double f, double q, double db)
            {
                Turn(f, q, out double c, out double a);
                double g = Math.Pow(10.0, db / 40.0);
                return new Biquad(1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g);
            }
            public static Biquad HighShelf(double f, double db)
            {
                Turn(f, Flat, out double c, out double a);
                double g = Math.Pow(10.0, db / 40.0), k = 2.0 * Math.Sqrt(g) * a;
                return new Biquad(g * (g + 1 + (g - 1) * c + k), -2 * g * (g - 1 + (g + 1) * c), g * (g + 1 + (g - 1) * c - k),
                    g + 1 - (g - 1) * c + k, 2 * (g - 1 - (g + 1) * c), g + 1 - (g - 1) * c - k);
            }
        }
    }
}
