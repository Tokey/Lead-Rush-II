using System.Collections;
using System.Threading.Tasks;
using LR2.Audio;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// Procedural Desert ambience synthesized on a background thread at load:
    /// dry desert wind + sandstorm grit hiss (scales with <see cref="DesertSandstorm.Strength"/>),
    /// rhythmic pumpjack clank/creak near the east oil field, and flapping market cloth. Zero per-frame allocations.
    /// </summary>
    public sealed class DesertAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private AudioSource _wind, _grit;
        private AudioLowPassFilter _windLp;
        private AudioClip _windClip, _gritClip, _clankClip;
        private float _nextClank, _inside, _insideWant, _nextCheck;

        private IEnumerator Start()
        {
            _nextClank = Time.time + 2.5f;
            var work = Task.Run(() => new[]
            {
                Wind(12f, 340f, 5), Grit(10f, 1900f, 9), Clank(0.65f, 13),
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted) { Debug.LogWarning("[LR2] DESERT ambience failed: " + work.Exception); yield break; }
            var d = work.Result;
            _windClip = Make("LR2 desert wind", d[0]);
            _gritClip = Make("LR2 desert sand grit", d[1]);
            _clankClip = Make("LR2 desert pumpjack", d[2]);
            _wind = Loop(_windClip, out _windLp);
            _grit = Loop(_gritClip, out _);
        }

        private AudioSource Loop(AudioClip clip, out AudioLowPassFilter lp)
        {
            var go = new GameObject(clip.name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.spatialBlend = 0f; s.priority = 228;
            s.bypassReverbZones = true; s.volume = 0f;
            lp = go.AddComponent<AudioLowPassFilter>();
            s.Play();
            return s;
        }

        private void Update()
        {
            if (_wind == null) return;
            Vector3 l = LR2Audio.ListenerPosition;
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.35f;
                _insideWant = LR2Audio.IsIndoors(l) ? 0.65f : 0f;
            }
            _inside = Mathf.MoveTowards(_inside, _insideWant, Time.deltaTime * 1.5f);
            float mix = LR2Audio.CategoryVolume(AudioCategory.Ambience) / 0.68f;
            float storm = DesertSandstorm.Strength;
            float blow = Mathf.Max(WeatherSystem.Wind, DesertSandstorm.WindBoost);

            _wind.volume = mix * Mathf.Lerp(0.10f, 0.42f, blow) * (1f - 0.55f * _inside);
            _wind.pitch = Mathf.Lerp(0.82f, 1.28f, storm);
            _windLp.cutoffFrequency = Mathf.Lerp(2800f, 650f, _inside);
            _grit.volume = mix * storm * 0.28f * (1f - 0.65f * _inside);

            if (Time.time >= _nextClank)
            {
                _nextClank = Time.time + 3.7f;
                LR2Audio.PlayClip(_clankClip, new Vector3(17f, 2.2f, -2f), 0.22f, 0.96f, 8f, 52f, 0.8f, AudioCategory.Ambience, 212);
            }
        }

        private static float[] Wind(float seconds, float cut, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var rng = new System.Random(seed);
            float lp = 0f, band = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float f = 2f * Mathf.Sin(Mathf.PI * cut * (0.65f + 0.7f * Mathf.PerlinNoise(t * 0.25f, seed)) / Rate);
                lp += f * band;
                band += f * (w - lp - 0.45f * band);
                data[i] = (lp + band * 0.4f) * (0.55f + 0.45f * Mathf.PerlinNoise(t * 0.6f, seed + 3f));
            }
            return SeamAndLevel(data, 0.55f);
        }

        private static float[] Grit(float seconds, float cut, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.35f * (w - lp);
                data[i] = w - lp; // dry high-frequency sand hiss
            }
            return SeamAndLevel(data, 0.45f);
        }

        private static float[] Clank(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 9f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * 112f * t) + 0.55f * Mathf.Sin(2f * Mathf.PI * 243f * t)) * env;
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
            foreach (var c in new[] { _windClip, _gritClip, _clankClip }) if (c != null) Destroy(c);
        }
    }
}
