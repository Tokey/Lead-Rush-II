using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B220 (user 12-18: "Glass breaking sound needs to be added in saltworks and proving ground"): the sound of a pane that
    /// breaks. Until now a breaking prop played only its bullet impact at 0.6 of its volume, through the gate that lets one
    /// impact sound through every 33 ms, so a window that broke under a burst was often silent.
    /// <para>
    /// The crack is one of the recorded glass impacts at full volume. The rest is made here: a bright burst of noise that
    /// falls away in about 0.1 s, then about 55 shards, each two to four inharmonic partials between 2.2 and 9 kHz that ring
    /// for 6 to 45 ms, dense at first and thinning out over 1.2 s, some of them hitting the floor a second time. Three
    /// variants from fixed seeds (System.Random, so the game's own random numbers are not touched), made when the first
    /// glass prop of a map wakes.
    /// </para>
    /// Live play only; <c>-lr2BreakSound</c> turns it on in automated runs, <c>-lr2NoBreakSound</c> off everywhere.
    /// </summary>
    public static class LR2BreakSounds
    {
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoBreakSound") &&
                                                    (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BreakSound"));
        private static bool? s_enabled;

        private const int Rate = 44100, Variants = 3;
        private const float Length = 1.6f;
        private static Takes s_glass, s_wood, s_metal, s_plastic;

        /// <summary>The variants of one break. They are worked out on other threads when the first such prop wakes (a quarter of a second of
        /// a map's loading when it was done there); a clip is made of them when it is first played.</summary>
        private sealed class Takes
        {
            private readonly System.Threading.Tasks.Task<(float[] d, string name)>[] _work = new System.Threading.Tasks.Task<(float[], string)>[Variants];
            private readonly AudioClip[] _clips = new AudioClip[Variants];
            public Takes(System.Func<int, (float[], string)> make, int seed, int step)
            {
                for (int i = 0; i < Variants; i++) { int own = seed + step * i; _work[i] = System.Threading.Tasks.Task.Run(() => make(own)); }
            }
            public AudioClip this[int i]
            {
                get
                {
                    if (_clips[i] != null) return _clips[i];
                    var (d, name) = _work[i].Result;
                    _clips[i] = AudioClip.Create(name, d.Length, 1, Rate, false);
                    _clips[i].SetData(d, 0);
                    return _clips[i];
                }
            }
        }


        /// <summary>Breaks heard so far (checks).</summary>
        public static int Played { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Played = 0; s_glass = s_wood = s_metal = s_plastic = null; s_crumble = null; }

        /// <summary>Makes the clips ahead of the first break (about 10 ms each).</summary>
        public static void Warm()
        {
            if (!Enabled || s_glass != null) return;
            s_glass = new Takes(MakeGlass, 22001, 977);
        }

        /// <summary>B220: the wood and metal clips, made when the first such prop wakes (live play with the new break pieces).</summary>
        public static void Warm(SurfaceType surface)
        {
            if (!Enabled) return;
            if (surface == SurfaceType.Glass) { Warm(); return; }
            if (LR2Tweaks.On("BreakSolid"))
            {
                if (surface == SurfaceType.Concrete) { WarmCrumble(); return; }
                if (surface == SurfaceType.Plastic) { WarmPlastic(); return; }
            }
            if (!LR2BreakHull.Enabled) return;
            if (surface == SurfaceType.Wood && s_wood == null)
                s_wood = new Takes(MakeWood, 31007, 613);
            if (surface == SurfaceType.Metal && s_metal == null)
                s_metal = new Takes(MakeMetal, 41011, 389);
        }

        /// <summary>A prop of <paramref name="surface"/> and about <paramref name="size"/> broke at <paramref name="at"/>.</summary>
        public static void Play(SurfaceType surface, Vector3 at, Vector3 size, bool blast = false)
        {
            if (!Enabled) return;
            if (surface == SurfaceType.Wood || surface == SurfaceType.Metal) { PlayOther(surface, at, size, blast); return; }
            if ((surface == SurfaceType.Concrete || surface == SurfaceType.Plastic) && LR2Tweaks.On("BreakSolid")) { PlaySolid(surface, at, size); return; }
            if (surface != SurfaceType.Glass) return;
            Warm();
            // a big pane is louder and lower than a small one
            float big = Mathf.Clamp01((Mathf.Max(size.x, Mathf.Max(size.y, size.z)) - 0.3f) / 1.5f);
            var fx = SurfaceLibrary.Instance != null ? SurfaceLibrary.Instance.Get(SurfaceType.Glass) : null;
            if (fx != null && fx.impactSound != null && fx.impactSound.IsValid) LR2Audio.PlayAt(fx.impactSound, at, 1.3f);
            var clip = s_glass[Played % Variants];
            float pitch = Mathf.Lerp(1.06f, 0.92f, big) * (0.97f + 0.06f * ((Played * 7919) % 101) / 100f);
            LR2Audio.PlayClip(clip, at, Mathf.Lerp(0.8f, 1.05f, big), pitch, 2f, 48f, 1f, AudioCategory.Sfx, 90, 0.01f);
            Played++;
        }

        // 23: concrete and plastic props broke with only the hit of the round
        private static void PlaySolid(SurfaceType surface, Vector3 at, Vector3 size)
        {
            float big = Mathf.Clamp01((Mathf.Max(size.x, Mathf.Max(size.y, size.z)) - 0.3f) / 1.5f);
            float jitter = 0.96f + 0.08f * ((Played * 7919) % 101) / 100f;
            if (surface == SurfaceType.Concrete)
            {
                WarmCrumble();
                LR2Audio.PlayClip(s_crumble[Played % Variants], at, Mathf.Lerp(0.45f, 0.8f, big), Mathf.Lerp(1.55f, 1.1f, big) * jitter, 2f, 50f, 1f, AudioCategory.Sfx, 90, 0.01f);
            }
            else
            {
                WarmPlastic();
                LR2Audio.PlayClip(s_plastic[Played % Variants], at, Mathf.Lerp(0.6f, 0.85f, big), Mathf.Lerp(1.15f, 0.88f, big) * jitter, 2f, 35f, 1f, AudioCategory.Sfx, 90, 0.01f);
            }
            var fx = SurfaceLibrary.Instance != null ? SurfaceLibrary.Instance.Get(surface) : null;
            if (fx != null && fx.impactSound != null && fx.impactSound.IsValid) LR2Audio.PlayAt(fx.impactSound, at, 1.2f);
            Played++;
            LR2Tweaks.Log("BreakSolid", surface.ToString());
        }

        private static void WarmPlastic()
        {
            if (s_plastic != null) return;
            s_plastic = new Takes(MakePlastic, 52003, 433);
        }

        // a dull split, a few short hollow knocks, small pieces
        private static (float[], string) MakePlastic(int seed)
        {
            var d = new float[Mathf.RoundToInt(0.9f * Rate)];
            var rng = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            Band(d, 0f, 0.03f, 0.5f, 1500f, 1.4f, 0.008f, rng);
            Ring(d, 0.002f, 0.4f, Rnd(220f, 330f), 0.03f);
            Ring(d, 0.003f, 0.22f, Rnd(640f, 880f), 0.018f);
            for (int g = 0; g < 18; g++)
            {
                float t0 = 0.3f * Mathf.Pow(Rnd(0f, 1f), 1.5f);
                Band(d, t0, Rnd(0.001f, 0.004f), Rnd(0.1f, 0.3f) * Mathf.Exp(-t0 / 0.15f), Rnd(900f, 3200f), Rnd(3f, 6f), 0.003f, rng);
            }
            for (int k = 0; k < 4; k++) Ring(d, Rnd(0.2f, 0.6f), Rnd(0.1f, 0.22f), Rnd(500f, 1100f), 0.012f);
            return Finish(d, "LR2 plastic break " + seed);
        }

        // B220: a crate or table splitting (crack, splinters, the box's thump, planks landing); a drum's hull and sheet landing
        // after its blast (the blast itself is the fuel blast's sound)
        private static void PlayOther(SurfaceType surface, Vector3 at, Vector3 size, bool blast)
        {
            if (!LR2BreakHull.Enabled) return;
            Warm(surface);
            // metal that breaks without a blast of its own: the crunch of the hit first, from the recorded metal impacts
            if (surface == SurfaceType.Metal && !blast)
            {
                var fx = SurfaceLibrary.Instance != null ? SurfaceLibrary.Instance.Get(SurfaceType.Metal) : null;
                if (fx != null && fx.impactSound != null && fx.impactSound.IsValid) LR2Audio.PlayAt(fx.impactSound, at, 1.2f);
            }
            var set = surface == SurfaceType.Wood ? s_wood : s_metal;
            if (set == null) return;
            float big = Mathf.Clamp01((Mathf.Max(size.x, Mathf.Max(size.y, size.z)) - 0.4f) / 1.6f);
            float pitch = Mathf.Lerp(1.08f, 0.9f, big) * (0.96f + 0.08f * ((Played * 7919) % 101) / 100f);
            float volume = surface == SurfaceType.Wood ? Mathf.Lerp(0.75f, 1f, big) : 0.85f;
            LR2Audio.PlayClip(set[Played % Variants], at, volume, pitch, 2.5f, surface == SurfaceType.Wood ? 45f : 60f, 1f, AudioCategory.Sfx, 90, 0.01f);
            Played++;
        }

        private static Takes s_crumble;

        /// <summary>B329: makes the crumble sounds before the first wall falls (about 370,000 samples, a hitch if made at the fall).</summary>
        public static void WarmCrumble()
        {
            if (!Enabled || s_crumble != null) return;
            s_crumble = new Takes(MakeCrumble, 32909, 701);
        }

        /// <summary>B329: a piece of a building's wall comes down: a crack, a heavy thump, masonry breaking up and pieces landing.</summary>
        public static void Crumble(Vector3 at, float area, SurfaceType surface)
        {
            if (!Enabled) return;
            WarmCrumble();
            float big = Mathf.Clamp01((area - 0.3f) / 3f);
            float pitch = Mathf.Lerp(1.1f, 0.82f, big) * (surface == SurfaceType.Metal ? 1.25f : surface == SurfaceType.Wood ? 1.15f : 1f) * (0.96f + 0.08f * ((Played * 7919) % 101) / 100f);
            LR2Audio.PlayClip(s_crumble[Played % Variants], at, Mathf.Lerp(0.8f, 1.1f, big), pitch, 3f, 80f, 1f, AudioCategory.Sfx, 80, 0.01f);
            var fx = SurfaceLibrary.Instance != null ? SurfaceLibrary.Instance.Get(surface) : null;
            if (fx != null && fx.impactSound != null && fx.impactSound.IsValid) LR2Audio.PlayAt(fx.impactSound, at, 1.4f);
            Played++;
        }

        /// <summary>B329: one chunk breaks off a wall under fire: the material's own impact, louder, and a short quiet crumble.</summary>
        public static void ChunkOff(Vector3 at, SurfaceType surface)
        {
            if (!Enabled) return;
            WarmCrumble();
            float pitch = (surface == SurfaceType.Metal ? 1.7f : surface == SurfaceType.Wood ? 1.55f : 1.4f) * (0.94f + 0.12f * ((Played * 7919) % 101) / 100f);
            LR2Audio.PlayClip(s_crumble[Played % Variants], at, 0.28f, pitch, 2f, 45f, 1f, AudioCategory.Sfx, 90, 0.01f);
            var fx = SurfaceLibrary.Instance != null ? SurfaceLibrary.Instance.Get(surface) : null;
            if (fx != null && fx.impactSound != null && fx.impactSound.IsValid) LR2Audio.PlayAt(fx.impactSound, at, 1.1f);
            Played++;
        }

        /// <summary>12-22: a loose brick or clump lands: the material's own impact, quiet for one brick, lower and louder for a clump.</summary>
        public static void BrickDown(Vector3 at, SurfaceType surface, float mass, float speed)
        {
            if (!Enabled) return;
            var fx = SurfaceLibrary.Instance != null ? SurfaceLibrary.Instance.Get(surface) : null;
            if (fx == null || fx.impactSound == null || !fx.impactSound.IsValid) return;
            float big = Mathf.Clamp01((mass - 2f) / 20f);
            LR2Audio.PlayAt(fx.impactSound, at, Mathf.Lerp(0.22f, 0.6f, big) * Mathf.Clamp(speed / 4f, 0.5f, 1.3f), 0f, false, Mathf.Lerp(0.95f, 0.62f, big) * (0.93f + 0.14f * ((Played * 7919 + Time.frameCount * 31) % 101) / 100f));
        }

        private static (float[], string) MakeCrumble(int seed)
        {
            const float length = 2.8f;
            int n = Mathf.RoundToInt(length * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            // the crack where the piece tears off
            Band(d, 0f, 0.06f, 0.5f, 1200f, 1.0f, 0.015f, rng);
            Band(d, 0f, 0.01f, 0.4f, 3500f, 0.8f, 0.003f, rng);
            // the heavy thump when it lands, and the floor ringing under it
            float land = Rnd(0.35f, 0.5f);
            Ring(d, land, 0.75f, Rnd(42f, 60f), 0.22f);
            Ring(d, land, 0.45f, Rnd(85f, 120f), 0.12f);
            Band(d, land, 0.12f, 0.55f, 260f, 0.9f, 0.05f, rng);
            // it breaks up: many grains of masonry through bands from 300 Hz to 3 kHz, thinning out
            for (int g = 0; g < 140; g++)
            {
                float t0 = land + 1.6f * Mathf.Pow(Rnd(0f, 1f), 1.8f);
                float a = Rnd(0.08f, 0.3f) * Mathf.Exp(-(t0 - land) / 0.5f);
                Band(d, t0, Rnd(0.003f, 0.012f), a, Mathf.Exp(Rnd(Mathf.Log(300f), Mathf.Log(3000f))), Rnd(2f, 6f), 0.006f, rng);
            }
            // chunks landing after
            for (int k = 0; k < 10; k++)
            {
                float t0 = land + Rnd(0.1f, 1.6f), a = Rnd(0.12f, 0.3f) * Mathf.Exp(-(t0 - land) / 0.8f);
                Ring(d, t0, a, Rnd(140f, 380f), Rnd(0.02f, 0.045f));
                Band(d, t0, 0.008f, a * 0.7f, Rnd(900f, 2200f), 1.2f, 0.004f, rng);
            }
            return Finish(d, "LR2 wall crumble " + seed);
        }

        private static (float[], string) MakeWood(int seed)
        {
            const float length = 1.5f;
            int n = Mathf.RoundToInt(length * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            // the crack: a broad band of noise round 1.8 kHz, gone in about 30 ms, with a sharper click at the front
            Band(d, 0f, 0.09f, 0.55f, 1800f, 1.2f, 0.012f, rng);
            Band(d, 0f, 0.012f, 0.45f, 4200f, 0.8f, 0.003f, rng);
            // splinters: short grains through narrow bands from 0.5 to 3 kHz, many at first
            for (int g = 0; g < 46; g++)
            {
                float t0 = 0.32f * Mathf.Pow(Rnd(0f, 1f), 1.5f);
                Band(d, t0, Rnd(0.0015f, 0.005f), Rnd(0.12f, 0.42f) * Mathf.Exp(-t0 / 0.18f), Mathf.Exp(Rnd(Mathf.Log(500f), Mathf.Log(3000f))), Rnd(4f, 9f), 0.004f, rng);
            }
            // the box itself: low modes of boards and frame
            Ring(d, 0.002f, 0.5f, Rnd(110f, 170f), 0.06f);
            Ring(d, 0.002f, 0.34f, Rnd(260f, 420f), 0.04f);
            Ring(d, 0.003f, 0.2f, Rnd(600f, 900f), 0.025f);
            // planks and pieces landing
            for (int k = 0; k < 6; k++)
            {
                float t0 = Rnd(0.25f, 1.0f), a = Rnd(0.14f, 0.32f) * (1f - 0.4f * t0);
                Ring(d, t0, a, Rnd(350f, 900f), Rnd(0.014f, 0.026f));
                Ring(d, t0, a * 0.8f, Rnd(120f, 220f), 0.035f);
                Band(d, t0, 0.004f, a * 0.6f, 2500f, 1f, 0.002f, rng);
            }
            return Finish(d, "LR2 wood break " + seed);
        }

        private static (float[], string) MakeMetal(int seed)
        {
            const float length = 2.4f;
            int n = Mathf.RoundToInt(length * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            // the hull lands after the blast: a shell's inharmonic modes over a dull thump
            float land = Rnd(0.38f, 0.55f), f0 = Rnd(170f, 250f);
            // the modes of a clamped circular plate (the drum's ends; Leissa 1969): 10.22, 21.26, 34.88, 39.77, 51.04
            float[] shell = { 1f, 2.08f, 3.41f, 3.89f, 4.99f };
            for (int m = 0; m < shell.Length; m++) Ring(d, land, 0.42f / (1f + 0.5f * m), f0 * shell[m] * Rnd(0.98f, 1.02f), Rnd(0.25f, 0.6f) / (1f + 0.3f * m));
            Band(d, land, 0.05f, 0.5f, 140f, 0.9f, 0.02f, rng);
            // it rocks and lands again, softer
            float again = land + Rnd(0.22f, 0.35f);
            for (int m = 0; m < 3; m++) Ring(d, again, 0.18f / (1f + 0.5f * m), f0 * shell[m] * Rnd(0.98f, 1.02f), 0.2f);
            // pieces of sheet: plate modes, higher and shorter
            float[] plate = { 1f, 2.32f, 4.25f, 6.63f };
            for (int k = 0; k < 5; k++)
            {
                float t0 = Rnd(0.5f, 1.7f), b0 = Rnd(420f, 1200f), a = Rnd(0.12f, 0.26f);
                for (int m = 0; m < plate.Length; m++) Ring(d, t0, a / (1f + 0.7f * m), b0 * plate[m] * Rnd(0.97f, 1.03f), Rnd(0.08f, 0.25f) / (1f + 0.4f * m));
                Band(d, t0, 0.003f, a * 0.7f, 3500f, 1f, 0.0015f, rng);
            }
            return Finish(d, "LR2 metal break " + seed);
        }

        // an exponentially decaying sine
        private static void Ring(float[] d, float t0, float amp, float f, float tau)
        {
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length || f > 18000f) return;
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt(tau * 7f * Rate));
            float w = 2f * Mathf.PI * f / Rate, k = Mathf.Exp(-1f / (tau * Rate)), env = amp;
            for (int i = 0; i < len; i++) { d[s0 + i] += env * Mathf.Sin(w * i); env *= k; }
        }

        // noise through a two-pole resonator at centre (q: higher is narrower), shaped by a fall of time constant tau
        private static void Band(float[] d, float t0, float dur, float amp, float centre, float q, float tau, System.Random rng)
        {
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length) return;
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt((dur + tau * 5f) * Rate));
            float bw = centre / Mathf.Max(0.3f, q), r = Mathf.Exp(-Mathf.PI * bw / Rate), c = 2f * r * Mathf.Cos(2f * Mathf.PI * centre / Rate);
            float gain = (1f - r) * 2f, y1 = 0f, y2 = 0f;
            int body = Mathf.RoundToInt(dur * Rate);
            for (int i = 0; i < len; i++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0);
                float y = gain * x + c * y1 - r * r * y2;
                y2 = y1; y1 = y;
                float env = i < body ? 1f : Mathf.Exp(-(i - body) / (tau * Rate));
                if (i < 40) env *= i / 40f;
                d[s0 + i] += y * amp * env * 3f;
            }
        }

        private static (float[], string) Finish(float[] d, string name)
        {
            int n = d.Length;
            float peak = 1e-4f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            float scale = 0.9f / peak;
            int fade = Mathf.RoundToInt(0.05f * Rate);
            for (int i = 0; i < n; i++)
            {
                d[i] *= scale;
                if (i > n - fade) d[i] *= (float)(n - i) / fade;
            }
            return (d, name);
        }

        private static (float[], string) MakeGlass(int seed)
        {
            int n = Mathf.RoundToInt(Length * Rate);
            var d = new float[n];
            var rng = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            const float dt = 1f / Rate;

            // the burst: bright noise (one-pole high pass at 2.5 kHz), a 2 ms rise and a fall over about 0.1 s
            float rc = 1f / (2f * Mathf.PI * 2500f), hpA = rc / (rc + dt), hp = 0f, prev = 0f;
            int burst = Mathf.Min(n, Mathf.RoundToInt(0.6f * Rate));
            for (int i = 0; i < burst; i++)
            {
                float t = i * dt;
                float x = Rnd(-1f, 1f);
                hp = hpA * (hp + x - prev);
                prev = x;
                float env = (t < 0.002f ? t / 0.002f : 1f) * (0.85f * Mathf.Exp(-t / 0.11f) + 0.45f * Mathf.Exp(-t / 0.018f));
                d[i] += hp * env * 0.5f;
            }
            // crackle inside the burst: short grains of noise, fewer as it goes
            for (int g = 0; g < 70; g++)
            {
                float t0 = 0.25f * Mathf.Pow(Rnd(0f, 1f), 1.6f);
                int s0 = Mathf.RoundToInt(t0 * Rate), len = Mathf.RoundToInt(Rnd(0.0005f, 0.002f) * Rate);
                float a = Rnd(0.15f, 0.45f) * Mathf.Exp(-t0 / 0.12f);
                for (int i = 0; i < len && s0 + i < n; i++) d[s0 + i] += Rnd(-1f, 1f) * a * (1f - (float)i / len);
            }
            // the shards
            for (int s = 0; s < 55; s++)
            {
                float t0 = 0.008f + 1.2f * Mathf.Pow(Rnd(0f, 1f), 1.8f);
                float amp = Rnd(0.12f, 0.5f) * (0.25f + 0.75f * Mathf.Exp(-t0 / 0.45f));
                float f0 = Mathf.Exp(Rnd(Mathf.Log(2200f), Mathf.Log(9000f)));
                Shard(d, t0, amp, f0, rng);
                if (Rnd(0f, 1f) < 0.35f) Shard(d, t0 + Rnd(0.05f, 0.16f), amp * Rnd(0.25f, 0.45f), f0 * Rnd(0.97f, 1.03f), rng);
            }
            // a few duller clinks of bigger pieces on the floor
            for (int s = 0; s < 6; s++)
                Shard(d, Rnd(0.22f, 0.7f), Rnd(0.18f, 0.32f), Rnd(1300f, 2400f), rng);

            float peak = 1e-4f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            float scale = 0.9f / peak;
            int fade = Mathf.RoundToInt(0.05f * Rate);
            for (int i = 0; i < n; i++)
            {
                d[i] *= scale;
                if (i > n - fade) d[i] *= (float)(n - i) / fade;
            }
            return (d, "LR2 glass break " + seed);
        }

        private static void Shard(float[] d, float t0, float amp, float f0, System.Random rng)
        {
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length) return;
            int partials = 2 + rng.Next(3);
            // higher shards ring for a shorter time
            float tau = Mathf.Lerp(0.045f, 0.006f, Mathf.InverseLerp(1300f, 9000f, f0)) * Rnd(0.7f, 1.3f);
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt(tau * 6f * Rate));
            for (int p = 0; p < partials; p++)
            {
                float f = p == 0 ? f0 : f0 * Rnd(1.3f, 3.4f);
                if (f > 16000f) continue;
                float a = amp * (p == 0 ? 1f : Rnd(0.2f, 0.6f));
                float ph = Rnd(0f, Mathf.PI * 2f), w = 2f * Mathf.PI * f / Rate, k = Mathf.Exp(-1f / (tau * (p == 0 ? 1f : 0.6f) * Rate));
                float env = a;
                for (int i = 0; i < len; i++)
                {
                    d[s0 + i] += env * Mathf.Sin(ph + w * i);
                    env *= k;
                }
            }
            // the tick of the hit itself
            int click = Mathf.Min(d.Length - s0, Mathf.RoundToInt(0.0004f * Rate));
            for (int i = 0; i < click; i++) d[s0 + i] += Rnd(-1f, 1f) * amp * 0.8f * (1f - (float)i / click);
        }
    }
}
