using LR2.Audio;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// 12-23: the sound of the burning rubble, own synthesis (no recordings): a low uneven roar that breathes with the flames, crackle of small
    /// cracks with now and then a snap, single pops with a jet of gas, the hiss of rain in the embers, and the soft roar close to the ear of
    /// somebody who burns. Made on a worker thread; the clips are set when they are done. <see cref="Loop"/> is damped behind walls as every other
    /// sound of the game (LR2Audio).
    /// </summary>
    public static class LR2FireSounds
    {
        private const int Rate = 32000;
        private static float[] s_fireData, s_hissData, s_nearData;
        private static float[][] s_popData;
        private static AudioClip s_fire, s_hiss, s_near;
        private static AudioClip[] s_pops;
        private static System.Threading.Tasks.Task s_work;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_fire = s_hiss = s_near = null; s_pops = null; s_work = null; s_fireData = s_hissData = s_nearData = null; s_popData = null; }

        /// <summary>Starts the work; call it while the map loads.</summary>
        public static void Warm()
        {
            if (s_work != null || Application.isBatchMode) return;
            s_work = System.Threading.Tasks.Task.Run(() =>
            {
                s_fireData = Fire(7.0f, 41, 1f);
                s_nearData = Near(3.6f, 43);
                s_hissData = Hiss(2.8f, 47);
                var p = new float[4][];
                for (int i = 0; i < p.Length; i++) p[i] = Pop(53 + i * 6, i);
                s_popData = p;
            });
        }

        /// <summary>True when the clips can be used. The first call after the work makes them (four small copies).</summary>
        public static bool Ready
        {
            get
            {
                if (s_pops != null) return true;
                if (s_work == null || !s_work.IsCompleted) return false;
                if (s_work.IsFaulted || s_popData == null) { return false; }
                s_fire = Clip(s_fireData, "LR2 fire");
                s_near = Clip(s_nearData, "LR2 fire near");
                s_hiss = Clip(s_hissData, "LR2 fire hiss");
                var pops = new AudioClip[s_popData.Length];
                for (int i = 0; i < pops.Length; i++) pops[i] = Clip(s_popData[i], "LR2 fire pop " + i);
                s_fireData = s_hissData = s_nearData = null;
                s_popData = null;
                s_pops = pops;
                return true;
            }
        }
        public static AudioClip FireLoop => Ready ? s_fire : null;
        public static AudioClip NearLoop => Ready ? s_near : null;
        public static AudioClip HissLoop => Ready ? s_hiss : null;

        public static void Pop(Vector3 at, float volume)
        {
            if (Ready) LR2Audio.PlayClip(s_pops[(int)LR2FireKit.Any(0f, s_pops.Length - 0.01f)], at, volume, LR2FireKit.Any(0.88f, 1.14f), 2.5f, 45f, 1f, AudioCategory.Sfx, 150);
        }

        private static AudioClip Clip(float[] d, string name)
        {
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        /// <summary>A sound that goes on and on at a place, damped behind walls.</summary>
        public sealed class Loop
        {
            private readonly AudioSource _source;
            private readonly AudioLowPassFilter _low;
            private float _next, _wall = 1f, _wallNow = 1f, _cut = 22000f, _cutNow = 22000f;

            public Loop(Transform parent, Vector3 local, float near, float far, float space = 1f)
            {
                var go = new GameObject("Fire sound");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = local;
                _source = go.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.loop = true;
                _source.spatialBlend = space;
                _source.dopplerLevel = 0f;
                _source.rolloffMode = AudioRolloffMode.Logarithmic;
                _source.minDistance = near;
                _source.maxDistance = far;
                _source.priority = 140;
                _source.volume = 0f;
                _low = go.AddComponent<AudioLowPassFilter>();
                _low.cutoffFrequency = 22000f;
            }

            /// <param name="volume">0 stops it.</param>
            /// <param name="cut">Nothing above this is heard (a fire in the rain).</param>
            public void Tick(AudioClip clip, float volume, float pitch = 1f, bool walls = true, float cut = 22000f)
            {
                if (clip == null || _source == null) return;
                float far = _source.maxDistance * 1.05f;
                if (volume <= 0.001f || walls && (LR2Audio.ListenerPosition - _source.transform.position).sqrMagnitude > far * far)
                {
                    if (_source.isPlaying) _source.Stop();
                    return;
                }
                if (walls && Time.unscaledTime >= _next)
                {
                    _next = Time.unscaledTime + 0.3f;
                    Vector3 ear = LR2Audio.ListenerPosition, at = _source.transform.position + Vector3.up * 0.5f;
                    _wall = 1f;
                    _cut = Mathf.Lerp(22000f, 6500f, Mathf.Clamp01((ear - at).magnitude / 45f));
                    if (Physics.Linecast(ear, at, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    {
                        // sound comes over a low piece of rubble nearly whole, round a wall it does not
                        bool high = Physics.Linecast(ear + Vector3.up * 0.6f, at + Vector3.up * 1.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                        _wall = high ? LR2Audio.OcclusionVolume : Mathf.Lerp(LR2Audio.OcclusionVolume, 1f, 0.55f);
                        _cut = Mathf.Min(_cut, high ? LR2Audio.OcclusionCutoff : LR2Audio.PartialOcclusionCutoff);
                    }
                }
                float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 5f);
                _wallNow = Mathf.Lerp(_wallNow, _wall, k);
                _cutNow = Mathf.Lerp(_cutNow, _cut, k);
                _low.cutoffFrequency = Mathf.Min(_cutNow, cut);
                _source.volume = Mathf.Clamp01(volume * _wallNow * LR2Audio.CategoryVolume(AudioCategory.Sfx));
                _source.pitch = pitch;
                if (!_source.isPlaying)
                {
                    _source.clip = clip;
                    _source.time = LR2FireKit.Any(0f, clip.length * 0.9f);
                    _source.Play();
                }
            }

            public void Stop() { if (_source != null && _source.isPlaying) _source.Stop(); }
        }

        // ------------------------------------------------------------------------------------------------ synthesis
        private static float Slow(System.Random r, ref float a, ref float b, float speed)
        {
            // a wandering number from 0 to 1
            a += ((float)r.NextDouble() - a) * speed;
            b += (a - b) * speed;
            return b;
        }

        /// <summary>Roar and crackle. The end runs into the beginning.</summary>
        private static float[] Fire(float seconds, int seed, float gain)
        {
            int over = Rate / 2, n = Mathf.RoundToInt(seconds * Rate), all = n + over;
            var d = new float[all];
            var r = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)r.NextDouble();
            // the roar: brown noise in three bands, each with its own slow swell (the flame breathes about 1.7 times a second)
            float l1 = 0f, l2 = 0f, l3 = 0f, h = 0f, sa = 0.5f, sb = 0.5f, ta = 0.5f, tb = 0.5f, w1 = 0.5f, w2 = 0.5f;
            float swell = 0.5f, flutter = 0.5f, whoosh = 0.5f;
            for (int i = 0; i < all; i++)
            {
                if ((i & 63) == 0) { swell = Slow(r, ref sa, ref sb, 0.020f); flutter = Slow(r, ref ta, ref tb, 0.09f); whoosh = Slow(r, ref w1, ref w2, 0.045f); }
                float white = (float)(r.NextDouble() * 2.0 - 1.0);
                l1 += (white - l1) * 0.012f;                    // about 60 Hz
                l2 += (white - l2) * 0.045f;                    // about 230 Hz
                l3 += (white - l3) * 0.16f;                     // about 900 Hz
                h += (l3 - h) * 0.05f;
                float breathe = 0.5f + 0.5f * Mathf.Sin(i * (2f * Mathf.PI * 1.68f / Rate) + 2f * swell);
                float loud = 0.55f + 0.9f * (swell - 0.5f) * 3f;
                d[i] = l1 * 5.0f * (loud + 0.35f * breathe) + (l2 - l1) * 2.0f * (0.45f + 1.5f * (flutter - 0.5f) + 0.3f * breathe) + (l3 - h) * 0.34f * Mathf.Max(0f, whoosh * 2f - 0.55f);
            }
            // crackle: tiny cracks that come in clusters, a few are close and hard
            float at = 0f;
            while (at < seconds + 0.45f)
            {
                int many = 1 + (int)(Rnd(0f, 1f) * Rnd(0f, 1f) * 9f);
                float t = at;
                for (int k = 0; k < many; k++)
                {
                    float loud = 0.05f + 0.55f * Mathf.Pow(Rnd(0f, 1f), 5f);
                    Crack(d, t, loud, Mathf.Exp(Rnd(Mathf.Log(900f), Mathf.Log(5200f))), r);
                    t += Rnd(0.004f, 0.07f);
                }
                at += -Mathf.Log(Mathf.Max(1e-3f, Rnd(0f, 1f))) * 0.105f;
            }
            return Round(d, n, over, 0.62f * gain);
        }

        /// <summary>One small crack: a click, a ring of the wood or stone, a little air after it.</summary>
        private static void Crack(float[] d, float t0, float loud, float f, System.Random r)
        {
            int o = Mathf.RoundToInt(t0 * Rate), len = Mathf.RoundToInt(Rate * 0.012f);
            float tau = 0.0006f + 0.0022f * (float)r.NextDouble(), env = 1f, fall = Mathf.Exp(-1f / (tau * Rate)), w = 2f * Mathf.PI * f / Rate, air = 0f;
            for (int i = 0; i < len && o + i < d.Length; i++)
            {
                float white = (float)(r.NextDouble() * 2.0 - 1.0);
                air += (white - air) * 0.5f;
                d[o + i] += loud * (env * (0.65f * Mathf.Sin(w * i) + 0.5f * white) + 0.05f * air * (1f - i / (float)len));
                env *= fall;
            }
        }

        /// <summary>Fire at one's own clothes: a soft flutter close to the ear, no crackle.</summary>
        private static float[] Near(float seconds, int seed)
        {
            int over = Rate / 2, n = Mathf.RoundToInt(seconds * Rate), all = n + over;
            var d = new float[all];
            var r = new System.Random(seed);
            float l1 = 0f, l2 = 0f, a = 0.5f, b = 0.5f, c = 0.5f, e = 0.5f, flap = 0.5f, swell = 0.5f;
            for (int i = 0; i < all; i++)
            {
                if ((i & 63) == 0) { flap = Slow(r, ref a, ref b, 0.16f); swell = Slow(r, ref c, ref e, 0.03f); }
                float white = (float)(r.NextDouble() * 2.0 - 1.0);
                l1 += (white - l1) * 0.018f;
                l2 += (white - l2) * 0.075f;
                d[i] = l1 * 4f * (0.5f + 2.2f * Mathf.Abs(flap - 0.5f) * 3f) + (l2 - l1) * 0.8f * (0.3f + swell);
            }
            return Round(d, n, over, 0.55f);
        }

        /// <summary>Drops in hot ash: many short breaths of steam over a thin steady one.</summary>
        private static float[] Hiss(float seconds, int seed)
        {
            int over = Rate / 2, n = Mathf.RoundToInt(seconds * Rate), all = n + over;
            var d = new float[all];
            var r = new System.Random(seed);
            float low = 0f;
            var env = new float[all];
            for (int k = 0; k < seconds * 26f; k++)
            {
                int o = (int)(r.NextDouble() * all), len = (int)(Rate * (0.03 + 0.16 * r.NextDouble() * r.NextDouble()));
                float loud = 0.15f + 0.85f * Mathf.Pow((float)r.NextDouble(), 3f);
                for (int i = 0; i < len && o + i < all; i++) env[o + i] += loud * Mathf.Min(1f, i / 90f) * Mathf.Exp(-4f * i / len);
            }
            for (int i = 0; i < all; i++)
            {
                float white = (float)(r.NextDouble() * 2.0 - 1.0);
                low += (white - low) * 0.42f;
                d[i] = (white - low) * (0.10f + env[i]);
            }
            return Round(d, n, over, 0.4f);
        }

        /// <summary>A pop: a dull knock in the wood, a hard crack, then a short jet of gas that flutters and dies, and grit that falls.</summary>
        private static float[] Pop(int seed, int kind)
        {
            var d = new float[Mathf.RoundToInt(Rate * 0.75f)];
            var r = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)r.NextDouble();
            float f = Rnd(110f, 210f), jet = kind % 2 == 0 ? 0.30f : 0.08f;
            for (int i = 0; i < Rate / 8; i++) d[i] += 0.75f * Mathf.Exp(-i / (0.012f * Rate)) * Mathf.Sin(2f * Mathf.PI * f * i / Rate * (1f - 0.35f * i / (Rate / 8f)));
            for (int k = 0; k < 4; k++) Crack(d, k == 0 ? 0f : Rnd(0.001f, 0.012f), k == 0 ? 1f : 0.5f, Rnd(1100f, 3400f), r);
            float a1 = 0f, a2 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, white = (float)(r.NextDouble() * 2.0 - 1.0);
                a1 += (white - a1) * 0.38f;
                a2 += (a1 - a2) * 0.10f;
                d[i] += (a1 - a2) * jet * Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t / 0.13f) * (0.7f + 0.5f * Mathf.Sin(t * 170f + 3f * Mathf.Sin(t * 41f)));
            }
            for (int k = 0; k < 7; k++) Crack(d, Rnd(0.09f, 0.6f), Rnd(0.02f, 0.09f), Rnd(1600f, 4800f), r);
            return Round(d, d.Length, 0, 0.8f);
        }

        /// <summary>Level, and for a loop the end laid over the beginning.</summary>
        private static float[] Round(float[] d, int n, int over, float peak)
        {
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float v = d[i];
                if (i < over) { float u = i / (float)over; v = v * Mathf.Sqrt(u) + d[n + i] * Mathf.Sqrt(1f - u); }
                o[i] = v;
            }
            float most = 1e-4f;
            for (int i = 0; i < n; i++) most = Mathf.Max(most, Mathf.Abs(o[i]));
            // the snaps are pressed down a little so the roar is not lost under them
            for (int i = 0; i < n; i++) { float v = o[i] / most * 2.2f; o[i] = v / (1f + Mathf.Abs(v)) * 1.45f * peak; if (over == 0 && i > n - 800) o[i] *= (n - i) / 800f; }
            return o;
        }
    }
}
