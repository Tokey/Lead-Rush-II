using System.Threading.Tasks;
using LR2.Audio;
using LR2.Characters;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B440: Self-contained procedural audio for hissing barrels, screeching gas bottles,
    /// great tank warning siren, and the speed-of-sound delayed shockwave crack, roll, and echoes.
    /// Clips synthesize off the main thread on <see cref="Warm"/> and upload lazily once ready.
    /// </summary>
    public static class LR2GreatBlastAudio
    {
        private const int Rate = 32000;
        public const float SpeedOfSound = 340f;

        private static float[] s_barrelHissData, s_gasHissData, s_sirenData;
        private static float[] s_crackData, s_rollData, s_echoData;
        private static AudioClip s_barrelHiss, s_gasHiss, s_siren;
        private static AudioClip s_crack, s_roll, s_echo;
        private static Task s_work;
        private static uint s_seed = 4401u;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_work = null;
            s_barrelHissData = s_gasHissData = s_sirenData = null;
            s_crackData = s_rollData = s_echoData = null;
            s_barrelHiss = s_gasHiss = s_siren = null;
            s_crack = s_roll = s_echo = null;
            s_seed = 4401u;
        }

        private static float Next01()
        {
            s_seed = s_seed * 1664525u + 1013904223u;
            return (s_seed >> 8) * (1f / 16777216f);
        }

        /// <summary>Begins background synthesis of all B440 clips.</summary>
        public static void Warm()
        {
            if (s_work != null || Application.isBatchMode || !LR2GreatBlastGate.Enabled) return;
            s_work = Task.Run(() =>
            {
                s_barrelHissData = MakeBarrelHiss(2.4f, 44011);
                s_gasHissData = MakeGasHiss(2.0f, 44017);
                s_sirenData = MakeTankSiren(3.2f, 44029);
                s_crackData = MakeShockCrack(1.6f, 44041);
                s_rollData = MakeShockRoll(6.5f, 44053);
                s_echoData = MakeShockEcho(3.2f, 44069);
            });
        }

        /// <summary>True when all synthesized clips are uploaded and ready to play.</summary>
        public static bool Ready
        {
            get
            {
                if (s_echo != null) return true;
                if (s_work == null) { Warm(); return false; }
                if (!s_work.IsCompleted) return false;
                if (s_work.IsFaulted || s_echoData == null) return false;
                s_barrelHiss = MakeClip(s_barrelHissData, "LR2_BarrelHiss");
                s_gasHiss = MakeClip(s_gasHissData, "LR2_GasHiss");
                s_siren = MakeClip(s_sirenData, "LR2_TankSiren");
                s_crack = MakeClip(s_crackData, "LR2_ShockCrack");
                s_roll = MakeClip(s_rollData, "LR2_ShockRoll");
                s_echo = MakeClip(s_echoData, "LR2_ShockEcho");
                s_barrelHissData = s_gasHissData = s_sirenData = null;
                s_crackData = s_rollData = s_echoData = null;
                return true;
            }
        }

        public static AudioClip BarrelHiss => Ready ? s_barrelHiss : null;
        public static AudioClip GasHiss => Ready ? s_gasHiss : null;
        public static AudioClip TankSiren => Ready ? s_siren : null;
        public static AudioClip ShockCrack => Ready ? s_crack : null;
        public static AudioClip ShockRoll => Ready ? s_roll : null;
        public static AudioClip ShockEcho => Ready ? s_echo : null;

        /// <summary>Attaches a looping 3D audio source for hissing barrels, gas bottles, or the warning siren.</summary>
        public static AudioSource AttachLoop(Transform parent, AudioClip clip, float volume, float minDist, float maxDist, int priority = 90)
        {
            if (parent == null || clip == null) return null;
            var go = new GameObject("LR2B440_Loop");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.4f;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.priority = priority;
            src.volume = Mathf.Clamp01(volume * LR2Audio.CategoryVolume(AudioCategory.Sfx));
            src.Play();
            return src;
        }

        /// <summary>
        /// Schedules the crack, long roll, and echoes of a great blast delayed by distance / 340 m/s
        /// so the sound arrives with the shock front and never before it.
        /// </summary>
        public static void PlayGreatBlast(Vector3 at, float scale, bool isShip)
        {
            if (!Ready) return;
            float dist = LR2Audio.HasActiveListener ? Vector3.Distance(at, LR2Audio.ListenerPosition) : 0f;
            float delay = dist / SpeedOfSound;
            float sizeGain = isShip ? 1.0f : Mathf.Clamp(0.78f + 0.16f * scale, 0.72f, 1.0f);
            float distCut = Mathf.Lerp(18000f, 3200f, Mathf.Clamp01(dist / 160f));

            var crack = LR2Audio.PlayClip(s_crack, at, sizeGain, 0.94f + Next01() * 0.10f, 30f, 420f, 0.85f, AudioCategory.Sfx, 8, delay, null, true);
            if (crack != null) LR2Audio.LimitCutoff(crack, distCut);

            var roll = LR2Audio.PlayClip(s_roll, at, sizeGain * 0.95f, isShip ? 0.86f : 0.96f, 35f, 460f, 0.75f, AudioCategory.Sfx, 12, delay + 0.04f, null, true);
            if (roll != null) LR2Audio.LimitCutoff(roll, Mathf.Min(distCut, 6500f));

            // Three echoing reflections rolling back off walls / harbour / hills
            PlayEcho(at, sizeGain * 0.56f, 0.98f, delay + 0.55f, 1400f);
            PlayEcho(at, sizeGain * 0.36f, 0.88f, delay + 1.25f, 850f);
            PlayEcho(at, sizeGain * 0.22f, 0.78f, delay + 2.20f, 520f);
        }

        private static void PlayEcho(Vector3 at, float vol, float pitch, float delay, float cutoff)
        {
            var src = LR2Audio.PlayClip(s_echo, at, vol, pitch, 40f, 460f, 0.5f, AudioCategory.Sfx, 32, delay, null, true);
            if (src != null) LR2Audio.LimitCutoff(src, cutoff);
        }

        /// <summary>Called on the exact frame the 340 m/s shock front reaches the listener.</summary>
        public static void OnFrontArrivedAtListener(Vector3 at, float dist, float scale)
        {
            if (LR2Audio.HasActiveListener)
            {
                LR2Audio.Duck(Mathf.Lerp(0.95f, 0.30f, Mathf.Clamp01(dist / 100f)));
                float muffleReach = scale > 1.3f ? 42f : 26f;
                if (dist <= muffleReach)
                {
                    float strength = Mathf.Lerp(0.35f, 1.0f, 1f - dist / muffleReach);
                    LR2Audio.TriggerExplosionMuffle(strength, LR2GunAudio.GetExplosionRingClip());
                }
            }
            float rumbleReach = scale > 1.3f ? 110f : 75f;
            float rumble = Mathf.Clamp01(1.35f - dist / rumbleReach);
            if (rumble > 0.02f) CameraShake.AddRumble(rumble);
        }

        /// <summary>Higher-pitched distinct pop when a rocketing gas bottle detonates.</summary>
        public static void PlayGasPop(Vector3 at)
        {
            if (!Ready || s_crack == null) return;
            float dist = LR2Audio.HasActiveListener ? Vector3.Distance(at, LR2Audio.ListenerPosition) : 0f;
            float delay = dist / SpeedOfSound;
            var src = LR2Audio.PlayClip(s_crack, at, 0.72f, 1.48f + Next01() * 0.14f, 10f, 140f, 1f, AudioCategory.Sfx, 28, delay, null, false);
            if (src != null) LR2Audio.LimitCutoff(src, Mathf.Lerp(16000f, 3800f, Mathf.Clamp01(dist / 90f)));
        }

        // ------------------------------------------------------------------------------------------------ synthesis

        private static AudioClip MakeClip(float[] data, string name)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float[] MakeBarrelHiss(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            int over = Rate / 4;
            var d = new float[n + over];
            var rng = new System.Random(seed);
            float hp = 0f, bp1 = 0f, bp2 = 0f, slow = 0.5f;
            for (int i = 0; i < d.Length; i++)
            {
                if ((i & 63) == 0) slow += ((float)rng.NextDouble() - slow) * 0.08f;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                hp += (w - hp) * 0.25f;
                float high = w - hp;
                // Band-pass shimmer around 2.4 kHz for pressurized fuel vapor
                bp1 += (high - bp1) * 0.42f;
                bp2 += (bp1 - bp2) * 0.18f;
                float swell = 0.65f + 0.55f * slow;
                d[i] = (bp1 - bp2) * 1.9f * swell + high * 0.28f;
            }
            // Irregular boiling sputter pops
            for (int k = 0; k < 28; k++)
            {
                float t0 = (float)rng.NextDouble() * (seconds + 0.15f);
                Band(d, t0, 0.004f, 0.35f + 0.45f * (float)rng.NextDouble(), 1100f + 1900f * (float)rng.NextDouble(), 1.6f, 0.014f, rng);
            }
            return FinishLoop(d, n, over, 0.65f);
        }

        private static float[] MakeGasHiss(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            int over = Rate / 4;
            var d = new float[n + over];
            var rng = new System.Random(seed);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (w - lp) * 0.36f;
                float jet = w - lp;
                float wobble = 3900f + 650f * Mathf.Sin(t * 9.5f) + 280f * Mathf.Sin(t * 23f);
                phase += 2f * Mathf.PI * wobble / Rate;
                d[i] = jet * 0.72f + 0.32f * Mathf.Sin(phase) * (0.7f + 0.3f * Mathf.Sin(t * 17f));
            }
            // Narrow resonant whistle sweep
            Band(d, 0.2f, 0.5f, 0.25f, 4800f, 5f, 0.25f, rng);
            Band(d, 1.1f, 0.5f, 0.25f, 4200f, 5f, 0.25f, rng);
            return FinishLoop(d, n, over, 0.72f);
        }

        private static float[] MakeTankSiren(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                // Classic industrial klaxon sweep: fast rise, sharp hold, steady fall
                float sweep = u < 0.35f ? u / 0.35f : u < 0.52f ? 1f : 1f - (u - 0.52f) / 0.48f;
                sweep = sweep * sweep * (3f - 2f * sweep);
                float f = Mathf.Lerp(430f, 740f, sweep);
                p1 += 2f * Mathf.PI * f / Rate;
                p2 += 2f * Mathf.PI * (f * 1.498f) / Rate; // metallic tritone warning overtone
                float raw = Mathf.Sin(p1) * 0.62f + Mathf.Sin(p1 * 2f) * 0.30f + Mathf.Sin(p1 * 3f) * 0.16f + Mathf.Sin(p2) * 0.14f;
                // Grit of an old dockyard horn
                float grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.03f;
                float shaped = raw / (1f + Mathf.Abs(raw) * 0.65f) + grit;
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Min(u / 0.04f, (1f - u) / 0.04f));
                d[i] = shaped * (0.45f + 0.55f * env);
            }
            return Finish(d, 0.85f, 0.03f);
        }

        private static float[] MakeShockCrack(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            // Sub-bass N-wave pressure punch
            Ring(d, 0f, 1.4f, 34f, 0.34f);
            Ring(d, 0.008f, 0.9f, 52f, 0.24f);
            Ring(d, 0.018f, 0.55f, 88f, 0.16f);
            // Violent supersonic snap
            Band(d, 0f, 0.014f, 1.9f, 1650f, 0.65f, 0.035f, rng);
            Band(d, 0f, 0.025f, 1.5f, 620f, 0.7f, 0.08f, rng);
            Band(d, 0f, 0.08f, 1.3f, 140f, 0.6f, 0.28f, rng);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (w - lp) * Mathf.Lerp(0.45f, 0.04f, Mathf.Clamp01(t / 0.8f));
                float blast = Mathf.Exp(-t / 0.09f) * 1.15f + Mathf.Exp(-t / 0.42f) * 0.42f;
                d[i] += lp * blast;
            }
            return Finish(d, 0.98f, 0.08f);
        }

        private static float[] MakeShockRoll(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float l1 = 0f, l2 = 0f, swell = 0.5f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                if ((i & 127) == 0) swell += ((float)rng.NextDouble() - swell) * 0.14f;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                l1 += (w - l1) * 0.011f; // deep 55 Hz thunder
                l2 += (w - l2) * 0.055f; // mid 260 Hz roar
                float atk = Mathf.Clamp01(t / 0.04f);
                float dec = Mathf.Exp(-t / 2.25f) * (0.68f + 0.52f * swell);
                d[i] = (l1 * 5.2f + (l2 - l1) * 2.1f) * atk * dec;
            }
            // Distant structural pops & debris patter inside the roll
            for (int k = 0; k < 42; k++)
            {
                float t0 = 0.15f + Mathf.Pow((float)rng.NextDouble(), 1.8f) * 4.2f;
                float amp = (0.08f + 0.24f * (float)rng.NextDouble()) * Mathf.Exp(-t0 / 2.2f);
                Band(d, t0, 0.008f, amp, 220f + 1600f * (float)rng.NextDouble(), 1.8f, 0.03f, rng);
            }
            return Finish(d, 0.92f, 0.35f);
        }

        private static float[] MakeShockEcho(float seconds, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float l1 = 0f, l2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                l1 += (w - l1) * 0.025f;
                l2 += (w - l2) * 0.11f;
                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.16f)) * Mathf.Exp(-t / 1.05f);
                d[i] = (l1 * 3.0f + (l2 - l1) * 1.4f) * env;
            }
            return Finish(d, 0.78f, 0.25f);
        }

        private static void Ring(float[] d, float t0, float amp, float freq, float tau)
        {
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length) return;
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt(tau * 7f * Rate));
            float w = 2f * Mathf.PI * freq / Rate;
            float k = Mathf.Exp(-1f / (tau * Rate));
            float env = amp;
            for (int i = 0; i < len; i++)
            {
                d[s0 + i] += env * Mathf.Sin(w * i);
                env *= k;
            }
        }

        private static void Band(float[] d, float t0, float dur, float amp, float centre, float q, float tau, System.Random rng)
        {
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length) return;
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt((dur + tau * 5f) * Rate));
            int body = Mathf.RoundToInt(dur * Rate);
            float r = Mathf.Exp(-Mathf.PI * centre / Mathf.Max(0.3f, q) / Rate);
            float c = 2f * r * Mathf.Cos(2f * Mathf.PI * centre / Rate);
            float gain = (1f - r) * 2f;
            float y1 = 0f, y2 = 0f, fall = Mathf.Exp(-1f / (tau * Rate)), env = 1f;
            for (int i = 0; i < len; i++)
            {
                float y = gain * (float)(rng.NextDouble() * 2.0 - 1.0) + c * y1 - r * r * y2;
                y2 = y1;
                y1 = y;
                if (i >= body) env *= fall;
                d[s0 + i] += y * amp * env * 2.6f * (i < 24 ? i / 24f : 1f);
            }
        }

        private static float[] FinishLoop(float[] raw, int n, int over, float targetPeak)
        {
            var outBuf = new float[n];
            for (int i = 0; i < n; i++) outBuf[i] = raw[i];
            for (int i = 0; i < over && i < n; i++)
            {
                float t = i / (float)over;
                outBuf[i] = raw[i] * t + raw[n + i] * (1f - t);
            }
            return Finish(outBuf, targetPeak, 0f);
        }

        private static float[] Finish(float[] d, float targetPeak, float tailFadeSec)
        {
            float peak = 1e-4f;
            for (int i = 0; i < d.Length; i++)
            {
                float a = Mathf.Abs(d[i]);
                if (a > peak) peak = a;
            }
            int fade = Mathf.RoundToInt(tailFadeSec * Rate);
            int n = d.Length;
            float scale = 1.6f / peak;
            for (int i = 0; i < n; i++)
            {
                float v = d[i] * scale;
                v = (v / (1f + Mathf.Abs(v))) * targetPeak * 1.35f;
                if (fade > 0 && i >= n - fade) v *= (n - i) / (float)fade;
                d[i] = Mathf.Clamp(v, -1f, 1f);
            }
            return d;
        }
    }
}
