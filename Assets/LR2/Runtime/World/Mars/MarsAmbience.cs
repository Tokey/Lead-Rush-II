using System.Collections;
using System.Threading.Tasks;
using LR2.Audio;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: procedural Martian soundscape synthesized off-thread: thin canyon wind, white tarpaulin flutter,
    /// low drill rig hum, storm squall and barometric drop warning klaxon. Respects <see cref="LR2Audio.ListenerAirSound"/>
    /// so pressurized rooms (Greenhouse &amp; Assay Lab) stay calm and muffled.
    /// </summary>
    public sealed class MarsAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private AudioSource _wind, _tarp, _vent;
        private AudioLowPassFilter _windLow;
        private AudioClip _windClip, _tarpClip, _ventClip, _klaxonClip;
        private bool _klaxonPlayed;
        private float _inside, _nextCheck;

        private IEnumerator Start()
        {
            var work = Task.Run(() => new[]
            {
                SynthWind(12f, 260f, 19),
                SynthTarp(6f, 43),
                SynthVent(8f, 108f),
                SynthKlaxon(3.2f)
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted)
            {
                Debug.LogWarning("[LR2] MARS ambience failed: " + work.Exception);
                yield break;
            }
            var data = work.Result;
            _windClip = MakeClip("MarsWind", data[0]);
            _tarpClip = MakeClip("MarsTarp", data[1]);
            _ventClip = MakeClip("MarsVent", data[2]);
            _klaxonClip = MakeClip("MarsKlaxon", data[3]);

            _wind = CreateLoop(_windClip, out _windLow);
            _tarp = CreateLoop(_tarpClip, out _);
            _vent = CreateLoop(_ventClip, out _);
        }

        private AudioSource CreateLoop(AudioClip clip, out AudioLowPassFilter lp)
        {
            var go = new GameObject(clip.name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.spatialBlend = 0f;
            s.priority = 220;
            s.bypassReverbZones = true;
            s.volume = 0f;
            s.playOnAwake = false;
            lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 2400f;
            s.Play();
            return s;
        }

        private void Update()
        {
            if (_wind == null) return;
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.25f;
                bool indoors = LR2AirVolume.HasAny && LR2AirVolume.BreathableAt(LR2Audio.ListenerPosition);
                _inside = Mathf.MoveTowards(_inside, indoors ? 1f : 0f, 0.4f);
            }

            float storm = MarsStorm.Intensity;
            float mix = LR2Audio.CategoryVolume(AudioCategory.Ambience) / 0.68f;
            float air = Mathf.Lerp(0.45f, 1.0f, LR2Audio.ListenerAirSound);

            _wind.volume = mix * Mathf.Lerp(0.16f, 0.52f, storm) * Mathf.Lerp(1f, 0.20f, _inside) * air;
            _wind.pitch = Mathf.Lerp(0.82f, 1.28f, storm);
            _windLow.cutoffFrequency = Mathf.Lerp(Mathf.Lerp(950f, 2200f, storm), 340f, _inside);

            _tarp.volume = mix * Mathf.Lerp(0.04f, 0.24f, storm) * (1f - _inside) * air;
            _vent.volume = mix * 0.14f * _inside;

            if (MarsStorm.WarningActive && !_klaxonPlayed && _klaxonClip != null)
            {
                _klaxonPlayed = true;
                LR2Audio.PlayClip(_klaxonClip, LR2Audio.ListenerPosition, 0.45f, 1f, 5f, 40f, 0f, AudioCategory.Ambience, 180, ignoreOcclusion: true);
            }
        }

        private static float[] SynthWind(float seconds, float cutoff, int seed)
        {
            int n = (int)(Rate * seconds);
            var outBuf = new float[n];
            var rng = new System.Random(seed);
            float lp = 0f, bp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float swell = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f / seconds);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float f = 2f * Mathf.Sin(Mathf.PI * (cutoff + 120f * swell) / Rate);
                lp += f * bp;
                float hp = white - lp - 0.5f * bp;
                bp += f * hp;
                outBuf[i] = (lp * 0.7f + bp * 0.4f) * (0.45f + 0.55f * swell);
            }
            return Normalize(outBuf, 0.65f);
        }

        private static float[] SynthTarp(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var outBuf = new float[n];
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float flap = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 11f + Mathf.Sin(t * 2.3f) * 1.4f)), 4f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.14f * (white - lp);
                outBuf[i] = lp * flap;
            }
            return Normalize(outBuf, 0.55f);
        }

        private static float[] SynthVent(float seconds, float freq)
        {
            int n = (int)(Rate * seconds);
            var outBuf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                outBuf[i] = 0.65f * Mathf.Sin(2f * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t);
            }
            return Normalize(outBuf, 0.45f);
        }

        private static float[] SynthKlaxon(float seconds)
        {
            int n = (int)(Rate * seconds);
            var outBuf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float cyc = t % 0.8f;
                float env = cyc < 0.55f ? Mathf.Clamp01(cyc / 0.04f) * Mathf.Clamp01((0.55f - cyc) / 0.08f) : 0f;
                float hz = Mathf.Lerp(420f, 610f, Mathf.Clamp01(cyc / 0.55f));
                outBuf[i] = (Mathf.Sin(2f * Mathf.PI * hz * t) + 0.35f * Mathf.Sin(4f * Mathf.PI * hz * t)) * env;
            }
            return Normalize(outBuf, 0.72f);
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
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (_windClip != null) Destroy(_windClip);
            if (_tarpClip != null) Destroy(_tarpClip);
            if (_ventClip != null) Destroy(_ventClip);
            if (_klaxonClip != null) Destroy(_klaxonClip);
        }
    }
}
