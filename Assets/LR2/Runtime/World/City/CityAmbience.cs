using System.Collections;
using System.Threading.Tasks;
using LR2.Audio;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// What Manhattan sounds like (B426, lane E), made in code at load, nothing recorded and nothing downloaded: wind that pushes
    /// through the street canyons and whistles at their corners, sirens far off, and fighting some blocks away (single shots, bursts
    /// and their echoes off the fronts). The thump of far artillery, rain and thunder come from the parts the other maps already have
    /// (<see cref="AmbientOneShots"/>, the weather system). Local and random: it takes no part in a match.
    /// </summary>
    public sealed class CityAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private AudioSource _wind, _whistle;
        private AudioLowPassFilter _windLow, _whistleLow;
        private AudioClip _windClip, _whistleClip, _siren, _wail, _shot, _heavy;
        private float _nextSiren, _nextFight, _nextCheck, _inside, _insideWant;
        private readonly System.Random _rnd = new System.Random();

        /// <summary>For checks: how many of each were played.</summary>
        public static int Sirens, Fights;

        private float Range(float a, float b) => a + (float)_rnd.NextDouble() * (b - a);

        private IEnumerator Start()
        {
            Sirens = Fights = 0;
            _nextSiren = Time.time + Range(6f, 14f);
            _nextFight = Time.time + Range(3f, 8f);
            // the sounds are worked out beside the game (nothing may stall a frame), the clips are made here when the numbers are there
            float cpu = 0f;
            var work = Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var made = new[]
                {
                    Wind(14f, 380f, 0.55f, 7), Wind(17f, 900f, 0.06f, 11), Siren(9f, 380f, 620f, 4.5f), Siren(5f, 620f, 920f, 0.55f),
                    Shot(1.4f, 900f, 9f, 3), Shot(1.8f, 420f, 6f, 5),
                };
                cpu = clock.ElapsedMilliseconds;
                return made;
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted) { Debug.LogWarning("[LR2] CITY ambience failed: " + work.Exception); yield break; }
            var d = work.Result;
            _windClip = Make("LR2 city wind", d[0]);
            _whistleClip = Make("LR2 city whistle", d[1]);
            _siren = Make("LR2 city wail", d[2]);
            _wail = Make("LR2 city yelp", d[3]);
            _shot = Make("LR2 city far rifle", d[4]);
            _heavy = Make("LR2 city far gun", d[5]);
            _wind = Loop(_windClip, out _windLow);
            _whistle = Loop(_whistleClip, out _whistleLow);
            Debug.Log($"[LR2] CITY ambience: wind, sirens and far fire made beside the game in {cpu:0} ms");
        }

        private AudioSource Loop(AudioClip clip, out AudioLowPassFilter low)
        {
            var go = new GameObject(clip.name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.spatialBlend = 0f;
            s.priority = 228;
            s.bypassReverbZones = true;
            s.volume = 0f;
            s.playOnAwake = false;
            s.time = Range(0f, clip.length - 1f);
            low = go.AddComponent<AudioLowPassFilter>();
            s.Play();
            return s;
        }

        private void Update()
        {
            if (_wind == null) return;
            Vector3 l = LR2Audio.ListenerPosition;
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.3f;
                _insideWant = l.y < -1f ? 1f : LR2Audio.IsIndoors(l) ? 0.7f : 0f;
            }
            _inside = Mathf.MoveTowards(_inside, _insideWant, Time.deltaTime * 1.5f);
            float mix = LR2Audio.CategoryVolume(AudioCategory.Ambience) / 0.68f;
            float blow = WeatherSystem.Wind;                          // gusts and the storm
            float high = Mathf.InverseLerp(2f, 10f, l.y);             // more of it on the floors above the street
            _wind.volume = mix * Mathf.Lerp(0.10f, 0.34f, blow) * (1f + 0.3f * high) * (1f - 0.65f * _inside);
            _wind.pitch = Mathf.Lerp(0.85f, 1.15f, blow);
            _windLow.cutoffFrequency = Mathf.Lerp(3200f, 550f, _inside);
            _whistle.volume = mix * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.85f, blow)) * (0.10f + 0.10f * high) * (1f - 0.8f * _inside);
            _whistle.pitch = 0.9f + 0.2f * Mathf.PerlinNoise(Time.time * 0.17f, 0.4f);
            _whistleLow.cutoffFrequency = Mathf.Lerp(5000f, 700f, _inside);

            if (Time.time >= _nextSiren)
            {
                _nextSiren = Time.time + Range(22f, 55f);
                Far(_rnd.NextDouble() < 0.65 ? _siren : _wail, l, Range(70f, 110f), 30f, 0.30f, Range(0.92f, 1.05f), 208);
                Sirens++;
                Debug.Log($"[LR2] CITY ambience: siren {Sirens}");
            }
            if (Time.time >= _nextFight)
            {
                _nextFight = Time.time + Range(4f, 13f);
                StartCoroutine(Fight(l));
                Fights++;
                if (Fights <= 3) Debug.Log($"[LR2] CITY ambience: far fight {Fights}");
            }
        }

        /// <summary>One exchange some blocks away: a few bursts of one rifle, sometimes a heavier gun answering from the same side.</summary>
        private IEnumerator Fight(Vector3 l)
        {
            float toward = Range(0f, 360f), dist = Range(55f, 100f), gap = Range(0.085f, 0.13f);
            int bursts = 1 + _rnd.Next(4);
            bool answer = _rnd.NextDouble() < 0.5;
            for (int b = 0; b < bursts; b++)
            {
                bool heavy = answer && (b & 1) == 1;
                int shots = heavy ? 3 + _rnd.Next(8) : 1 + _rnd.Next(5);
                for (int i = 0; i < shots; i++)
                {
                    Far(heavy ? _heavy : _shot, LR2Audio.ListenerPosition, dist * (heavy ? 1.15f : 1f), 14f, Range(0.34f, 0.48f), Range(0.93f, 1.07f), 212, toward + (heavy ? 25f : 0f));
                    yield return new WaitForSeconds(heavy ? gap * 1.3f : i == shots - 1 ? 0f : gap);
                }
                yield return new WaitForSeconds(Range(0.25f, 1.4f));
            }
        }

        private void Far(AudioClip clip, Vector3 l, float dist, float up, float volume, float pitch, int priority, float toward = -1f)
        {
            if (clip == null) return;
            var way = Quaternion.Euler(0f, toward >= 0f ? toward : Range(0f, 360f), 0f) * Vector3.forward;
            LR2Audio.PlayClip(clip, l + way * dist + Vector3.up * up, volume, pitch, 45f, 420f, 0.85f, AudioCategory.Ambience, priority, ignoreOcclusion: true);
        }

        /// <summary>Filtered noise that rises and falls; the last second is laid over the first, so it loops without a seam.</summary>
        private static float[] Wind(float seconds, float cut, float ring, int seed)
        {
            int n = (int)(Rate * seconds), over = Rate;
            var raw = new float[n + over];
            var rng = new System.Random(seed);
            float low = 0f, band = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float swell = 0.55f * Mathf.PerlinNoise(t * 0.35f, seed) + 0.45f * Mathf.PerlinNoise(t * 1.1f, seed + 5f);
                // a resonant filter whose note wanders with the gust
                float f = 2f * Mathf.Sin(Mathf.PI * cut * (0.7f + 0.7f * Mathf.PerlinNoise(t * 0.22f, seed + 9f)) / Rate);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float damp = Mathf.Lerp(1.4f, 0.05f, 1f - ring);
                if (ring < 0.1f) damp = 0.06f;
                low += f * band;
                float high = white - low - damp * band;
                band += f * high;
                raw[i] = (ring < 0.1f ? band * 0.12f : low + band * 0.5f) * Mathf.Clamp01(swell * swell * 2.2f);
            }
            var data = new float[n];
            System.Array.Copy(raw, data, n);
            for (int i = 0; i < over; i++) { float k = i / (float)over; data[i] = raw[i] * Mathf.Sqrt(k) + raw[n + i] * Mathf.Sqrt(1f - k); }
            return Level(data, 0.6f);
        }

        /// <summary>A siren going up and down, with its echo off the buildings, dull with distance.</summary>
        private static float[] Siren(float seconds, float lowHz, float highHz, float turn)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            float phase = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float k = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / turn);
                phase += 2f * Mathf.PI * Mathf.Lerp(lowHz, highHz, k) / Rate;
                float tone = Mathf.Sin(phase) + 0.4f * Mathf.Sin(2f * phase) + 0.2f * Mathf.Sin(3f * phase);
                float env = Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01((seconds - t - 0.9f) / 1.5f);
                lp += 0.30f * (tone * env - lp);
                data[i] = lp;
            }
            Echo(data, 0.31f, 0.45f);
            Echo(data, 0.53f, 0.3f);
            return Level(data, 0.55f);
        }

        /// <summary>A shot heard from far: a dull crack, its low thud, and the slaps of the fronts coming back one after another.</summary>
        private static float[] Shot(float seconds, float cut, float decay, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var rng = new System.Random(seed);
            float a = Mathf.Clamp01(2f * Mathf.PI * cut / Rate), l1 = 0f, l2 = 0f;
            float[] at = { 0f, 0.11f, 0.23f, 0.41f, 0.66f, 0.95f }, loud = { 1f, 0.42f, 0.30f, 0.22f, 0.13f, 0.08f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, raw = 0f;
                for (int e = 0; e < at.Length; e++)
                {
                    float d = t - at[e];
                    if (d < 0f) continue;
                    raw += ((float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-d * decay * (e == 0 ? 3f : 1.4f))
                        + 0.5f * Mathf.Sin(2f * Mathf.PI * 75f * d) * Mathf.Exp(-d * decay * 1.6f)) * loud[e];
                }
                l1 += a * (raw - l1);
                l2 += a * (l1 - l2);
                data[i] = l2 * Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((seconds - t) / 0.3f);
            }
            return Level(data, 0.7f);
        }

        private static void Echo(float[] data, float after, float gain)
        {
            int d = (int)(after * Rate);
            for (int i = data.Length - 1; i >= d; i--) data[i] += data[i - d] * gain;
        }

        private static float[] Level(float[] data, float peak)
        {
            float top = 1e-4f;
            foreach (var v in data) top = Mathf.Max(top, Mathf.Abs(v));
            for (int i = 0; i < data.Length; i++) data[i] *= peak / top;
            return data;
        }

        private static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (var c in new[] { _windClip, _whistleClip, _siren, _wail, _shot, _heavy }) if (c != null) Destroy(c);
        }
    }
}
