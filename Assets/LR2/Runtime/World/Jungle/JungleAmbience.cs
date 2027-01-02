using System.Collections;
using System.Threading.Tasks;
using LR2.Audio;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Procedural Jungle ambience synthesized on a background thread at load:
    /// rain-on-canopy hiss, river rushing water (attenuated by distance to <see cref="JunglePlan.RiverX"/>),
    /// tropical insects/birds (ducked in heavy rain), and sporadic bridge creaks. Zero per-frame allocations.
    /// </summary>
    public sealed class JungleAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private AudioSource _river, _insects, _canopy;
        private AudioClip _riverClip, _insectsClip, _canopyClip, _creakClip;
        private float _nextCreak, _inside, _insideWant, _nextCheck;
        private readonly System.Random _rng = new System.Random(431);

        private IEnumerator Start()
        {
            _nextCreak = Time.time + 14f;
            var work = Task.Run(() => new[]
            {
                River(10f, 3), Insects(12f, 7), CanopyRain(10f, 11), Creak(2.4f, 17),
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted) { Debug.LogWarning("[LR2] JUNGLE ambience failed: " + work.Exception); yield break; }
            var d = work.Result;
            _riverClip = Make("LR2 jungle river", d[0]);
            _insectsClip = Make("LR2 jungle insects", d[1]);
            _canopyClip = Make("LR2 jungle canopy rain", d[2]);
            _creakClip = Make("LR2 jungle creak", d[3]);
            _river = Loop(_riverClip);
            _insects = Loop(_insectsClip);
            _canopy = Loop(_canopyClip);
        }

        private AudioSource Loop(AudioClip clip)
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
            s.Play();
            return s;
        }

        private void Update()
        {
            if (_river == null) return;
            Vector3 l = LR2Audio.ListenerPosition;
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.35f;
                _insideWant = LR2Audio.IsIndoors(l) ? 0.65f : 0f;
            }
            _inside = Mathf.MoveTowards(_inside, _insideWant, Time.deltaTime * 1.5f);
            float mix = LR2Audio.CategoryVolume(AudioCategory.Ambience) / 0.68f;
            float rain = WeatherSystem.Instance != null ? WeatherSystem.Instance.EffectiveRain : 0f;
            float riverDist = Mathf.Abs(l.x - JunglePlan.RiverX(l.z));
            float riverGain = Mathf.Clamp01(1f - riverDist / 26f);

            _river.volume = mix * (0.06f + 0.28f * riverGain * riverGain) * (1f - 0.55f * _inside);
            _insects.volume = mix * 0.14f * Mathf.Clamp01(1f - rain * 1.6f) * (1f - 0.65f * _inside);
            _canopy.volume = mix * Mathf.Clamp01(rain * 1.2f) * 0.22f * (1f - 0.45f * _inside);

            if (Time.time >= _nextCreak)
            {
                _nextCreak = Time.time + 18f + (float)_rng.NextDouble() * 24f;
                LR2Audio.PlayClip(_creakClip, new Vector3(0f, JunglePlan.BridgeY, 0f), 0.26f, 0.92f + (float)_rng.NextDouble() * 0.18f, 12f, 65f, 0.7f, AudioCategory.Ambience, 210);
            }
        }

        private static float[] River(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var rng = new System.Random(seed);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float t = i / (float)Rate;
                float mod = 0.75f + 0.25f * Mathf.Sin(t * 1.7f) + 0.12f * Mathf.Sin(t * 4.3f);
                lp1 += 0.18f * (w - lp1);
                lp2 += 0.04f * (lp1 - lp2);
                data[i] = (lp1 - lp2 * 0.6f) * mod;
            }
            return SeamAndLevel(data, 0.55f);
        }

        private static float[] Insects(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var rng = new System.Random(seed);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float pulse = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 9.5f), 4f) * (0.4f + 0.6f * Mathf.PerlinNoise(t * 0.7f, seed));
                phase += 2f * Mathf.PI * (3950f + 120f * Mathf.Sin(t * 3.1f)) / Rate;
                float buzz = Mathf.Sin(phase) * 0.35f + (float)(rng.NextDouble() - 0.5) * 0.08f;
                data[i] = buzz * pulse;
            }
            return SeamAndLevel(data, 0.35f);
        }

        private static float[] CanopyRain(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.28f * (w - lp);
                float drip = rng.NextDouble() < 0.004 ? 0.9f : 0f;
                data[i] = lp * 0.7f + drip;
            }
            return SeamAndLevel(data, 0.5f);
        }

        private static float[] Creak(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            float p = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Sin(Mathf.Clamp01(t / seconds) * Mathf.PI);
                p += 2f * Mathf.PI * (92f + 18f * Mathf.Sin(t * 5f)) / Rate;
                data[i] = (Mathf.Sin(p) + 0.4f * Mathf.Sin(p * 2.3f)) * env * env;
            }
            return SeamAndLevel(data, 0.5f);
        }

        private static float[] SeamAndLevel(float[] data, float peak)
        {
            int fade = Mathf.Min(Rate, data.Length / 6);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                data[i] = data[i] * k + data[data.Length - fade + i] * (1f - k);
            }
            float max = 1e-4f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
            return data;
        }

        private static AudioClip Make(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        private void OnDestroy()
        {
            foreach (var c in new[] { _riverClip, _insectsClip, _canopyClip, _creakClip }) if (c != null) Destroy(c);
        }
    }
}
