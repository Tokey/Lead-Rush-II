using System.Collections;
using System.Threading.Tasks;
using LR2.Audio;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: Selena Base soundscape. Outside in vacuum = dead silence (only <c>LR2Suit</c> close-mic breath,
    /// own weapon conduction, and boots play). Inside pressurized domes/corridors/hangar: gentle life-support
    /// hum modulated by <see cref="LR2Audio.ListenerAirSound"/>. Also synthesizes dome crack and decompression roar.
    /// </summary>
    public sealed class MoonAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private static MoonAmbience s_it;

        private AudioSource _hum;
        private AudioClip _humClip, _crackClip, _rushClip;
        private float _nextCheck, _airBlend;

        private void Awake() => s_it = this;

        private IEnumerator Start()
        {
            var work = Task.Run(() => new[]
            {
                SynthHum(8f, 64f),
                SynthCrack(1.4f),
                SynthDecompression(3.8f)
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted)
            {
                Debug.LogWarning("[LR2] MOON ambience failed: " + work.Exception);
                yield break;
            }
            var data = work.Result;
            _humClip = MakeClip("MoonLifeSupport", data[0]);
            _crackClip = MakeClip("MoonGlassCrack", data[1]);
            _rushClip = MakeClip("MoonDecompress", data[2]);

            var go = new GameObject("LifeSupportHum");
            go.transform.SetParent(transform, false);
            _hum = go.AddComponent<AudioSource>();
            _hum.clip = _humClip;
            _hum.loop = true;
            _hum.spatialBlend = 0f;
            _hum.priority = 224;
            _hum.bypassReverbZones = true;
            _hum.volume = 0f;
            _hum.playOnAwake = false;
            _hum.Play();
        }

        private void Update()
        {
            if (_hum == null) return;
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.15f;
                float target = LR2Audio.ListenerAirSound;
                _airBlend = Mathf.MoveTowards(_airBlend, target, 0.35f);
            }
            float mix = LR2Audio.CategoryVolume(AudioCategory.Ambience) / 0.68f;
            // Pure silence outside in lunar vacuum; soft recycler hum inside pressurized air
            _hum.volume = mix * 0.16f * _airBlend;
        }

        public static void PlayCrack(Vector3 pos)
        {
            if (s_it == null || s_it._crackClip == null) return;
            LR2Audio.PlayClip(s_it._crackClip, pos, 0.65f, 1f, 4f, 28f, 0.8f, AudioCategory.Sfx, 140);
        }

        public static void PlayDecompression(Vector3 pos)
        {
            if (s_it == null || s_it._rushClip == null) return;
            LR2Audio.PlayClip(s_it._rushClip, pos, 0.85f, 1f, 6f, 36f, 0.5f, AudioCategory.Sfx, 128);
        }

        private static float[] SynthHum(float seconds, float freq)
        {
            int n = (int)(Rate * seconds);
            var b = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                b[i] = 0.6f * Mathf.Sin(2f * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t) + 0.15f * Mathf.Sin(2f * Mathf.PI * (freq * 3f + 0.2f) * t);
            }
            return Normalize(b, 0.45f);
        }

        private static float[] SynthCrack(float seconds)
        {
            int n = (int)(Rate * seconds);
            var b = new float[n];
            var rng = new System.Random(4341);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float snap = Mathf.Exp(-t * 18f) * (float)(rng.NextDouble() * 2.0 - 1.0);
                float whistle = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(2600f, 3400f, t / seconds) * t) * Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((seconds - t) / 0.4f) * 0.35f;
                b[i] = snap + whistle;
            }
            return Normalize(b, 0.72f);
        }

        private static float[] SynthDecompression(float seconds)
        {
            int n = (int)(Rate * seconds);
            var b = new float[n];
            var rng = new System.Random(4342);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 0.95f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += Mathf.Lerp(0.32f, 0.06f, t / seconds) * (white - lp);
                b[i] = lp * env;
            }
            return Normalize(b, 0.80f);
        }

        private static float[] Normalize(float[] data, float peak)
        {
            float max = 1e-4f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            float s = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= s;
            return data;
        }

        private static AudioClip MakeClip(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        private void OnDestroy()
        {
            if (s_it == this) s_it = null;
            if (_humClip != null) Destroy(_humClip);
            if (_crackClip != null) Destroy(_crackClip);
            if (_rushClip != null) Destroy(_rushClip);
        }
    }
}
