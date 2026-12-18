using LR2.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LR2.Rendering
{
    /// <summary>
    /// The clouds of bad weather: turns the numbers of the weather (<see cref="VolumetricClouds"/>) into those of LR2Clouds.hlsl, carries them
    /// with the wind and makes the noise they are cut from.
    /// </summary>
    internal sealed class LR2CloudSky
    {
        internal struct Values
        {
            public Vector4 shape, wind, light, sun, toSun;
            public bool On => shape.z > 0.001f && shape.w > 0f;
        }

        private static readonly int
            NoiseId = Shader.PropertyToID("_LR2CloudNoise"), OutId = Shader.PropertyToID("_Out"), SizeId = Shader.PropertyToID("_Size"),
            ShapeNow = Shader.PropertyToID("_LR2CloudShape"), WindNow = Shader.PropertyToID("_LR2CloudWind"), LightNow = Shader.PropertyToID("_LR2CloudLight"),
            SunNow = Shader.PropertyToID("_LR2CloudSun"), ToSunNow = Shader.PropertyToID("_LR2CloudToSun"),
            StrikeNow = Shader.PropertyToID("_LR2CloudStrike"), ExtraNow = Shader.PropertyToID("_LR2CloudExtra"),
            Shape = Shader.PropertyToID("_CloudShape"), Wind = Shader.PropertyToID("_CloudWind"), Light = Shader.PropertyToID("_CloudLight"),
            Sun = Shader.PropertyToID("_CloudSun"), ToSun = Shader.PropertyToID("_CloudToSun");

        private const int Size = 128;
        /// <summary>Clouds a kilometre up look slower than the wind of the weather's numbers, which were made for another sky.</summary>
        private const float WindShare = 0.6f;

        private readonly ComputeShader _make;
        private RenderTexture _noise;
        private Values _now;
        private Vector3 _carried;
        private Vector4 _sun;
        private int _frame = -1;
        private float _glow;

        internal LR2CloudSky(ComputeShader make) { _make = make; }

        internal Values Now => _now;

        /// <summary>Once per camera, before its sky is drawn.</summary>
        internal void Update(VolumeStack stack, Camera camera, bool left, bool smooths)
        {
            var c = stack.GetComponent<VolumetricClouds>();
            bool on = c != null && c.enable.value && c.deck.value > 0.001f && Noise();
            if (!on) _now = default;
            else
            {
                float storm = c.storm.value, deck = c.deck.value, k = Mathf.SmoothStep(0f, 1f, storm);
                float angle = WindAngle(c);
                if (_frame != Time.frameCount)
                {
                    _frame = Time.frameCount;
                    Blow(c, angle);
                }
                _now.shape = new Vector4(1100f, Mathf.Lerp(1500f, 2400f, storm), Mathf.Lerp(0.42f, 0.74f, k) * Mathf.Lerp(0.6f, 1f, deck), Mathf.Lerp(0.022f, 0.036f, storm) * deck);
                _now.wind = new Vector4(_carried.x, _carried.y, _carried.z, Mathf.Clamp01(c.erosionFactor.value));
                _now.light = new Vector4(Mathf.Lerp(1f, 0.42f, storm), Mathf.Lerp(1f, 0.62f, storm), Mathf.Lerp(0.45f, 0.75f, storm), angle);
                var sun = RenderSettings.sun;
                Vector3 to = sun != null ? -sun.transform.forward : Vector3.up;
                _now.sun = Cool(SunLight(sun), storm);
                _now.sun.w = deck * Mathf.Lerp(0.15f, 0.95f, storm);
                _now.toSun = new Vector4(to.x, to.y, to.z, c.curtains.value * deck * 0.00013f);
            }
            var shown = left ? default : _now;
            Shader.SetGlobalVector(ShapeNow, shown.shape);
            if (!shown.On) return;
            Shader.SetGlobalVector(WindNow, shown.wind);
            Shader.SetGlobalVector(LightNow, shown.light);
            Shader.SetGlobalVector(SunNow, shown.sun);
            Shader.SetGlobalVector(ToSunNow, shown.toSun);
            var weather = WeatherSystem.Instance;
            Vector3 place = weather != null ? weather.StrikePlace : Vector3.zero;
            Shader.SetGlobalVector(StrikeNow, new Vector4(place.x, place.y, place.z, _glow > 0.004f && place != Vector3.zero ? _glow : 0f));
            float pixel = 2f * Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad) / Mathf.Max(1, camera.pixelHeight);
            Shader.SetGlobalVector(ExtraNow, new Vector4(weather != null ? weather.StrikeSeed : 0f, smooths ? Time.frameCount % 64 : 0f, pixel, 0f));
        }

        /// <summary>The ambient light and the mirrored sky keep older numbers; true when those no longer fit.</summary>
        internal bool Differs(in Values held, float share)
        {
            if (held.On != _now.On) return true;
            if (!_now.On) return false;
            return Mathf.Abs(held.shape.z - _now.shape.z) > share * 0.5f || Mathf.Abs(held.shape.w - _now.shape.w) > share * 0.036f
                || Mathf.Abs(held.sun.x - _now.sun.x) > share * 2f * Mathf.Max(1f, held.sun.x) || Mathf.Abs(held.sun.w - _now.sun.w) > share;
        }

        internal static void Give(Material m, in Values v)
        {
            m.SetVector(Shape, v.shape);
            m.SetVector(Wind, v.wind);
            m.SetVector(Light, v.light);
            m.SetVector(Sun, v.sun);
            m.SetVector(ToSun, v.toSun);
        }

        private void Blow(VolumetricClouds c, float angle)
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0f;
            float speed = Mathf.Max(0f, c.globalWindSpeed.value.customValue) / 3.6f * WindShare;
            // the noise is moved against the way the clouds go
            _carried.x -= Mathf.Cos(angle) * speed * dt;
            _carried.z -= Mathf.Sin(angle) * speed * dt;
            _carried.y -= (1.5f + 2.5f * c.storm.value) * dt;
            // all the noise repeats after this way, so the numbers can stay small
            const float round = 31000f * 11000f / 1000f;
            if (Mathf.Abs(_carried.x) > round) _carried.x %= round;
            if (Mathf.Abs(_carried.z) > round) _carried.z %= round;
            var w = WeatherSystem.Instance;
            // the air of a stroke glows a moment longer than its light lasts
            _glow = Mathf.Max(w != null ? w.LightningFlash : 0f, _glow * Mathf.Exp(-9f * dt));
        }

        // the way the clouds go, the same as the rain's: the weather's numbers name the direction the wind comes from
        private static float WindAngle(VolumetricClouds c) => (c.orientation.value.customValue + 180f) * Mathf.Deg2Rad;

        private Vector4 SunLight(Light sun)
        {
            if (sun == null) return _sun;
            var w = WeatherSystem.Instance;
            // a flash of lightning borrows the sun light for the ground; the clouds have the glow of the stroke itself
            if (w != null && w.LightningFlash > 0.01f && _sun.x > 0f) return _sun;
            Color c = sun.color.linear * sun.intensity;
            if (sun.useColorTemperature && GraphicsSettings.lightsUseColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(sun.colorTemperature);
            return _sun = new Vector4(c.r, c.g, c.b, 0f);
        }

        /// <summary>A thunderhead is kilometres of water: what comes out below has lost the warm colour of the low sun.</summary>
        private static Vector4 Cool(Vector4 sun, float storm)
        {
            float grey = 0.2126f * sun.x + 0.7152f * sun.y + 0.0722f * sun.z;
            return Vector4.Lerp(sun, new Vector4(0.90f * grey, 0.99f * grey, 1.16f * grey, sun.w), 0.85f * storm);
        }

        private bool Noise()
        {
            if (_noise != null && _noise.IsCreated()) { Shader.SetGlobalTexture(NoiseId, _noise); return true; }
            if (_make == null || !SystemInfo.supportsComputeShaders || !SystemInfo.supports3DRenderTextures) return false;
            if (_noise == null)
                _noise = new RenderTexture(Size, Size, 0, GraphicsFormat.R8G8B8A8_UNorm, 8)
                {
                    name = "LR2 cloud noise", dimension = TextureDimension.Tex3D, volumeDepth = Size, enableRandomWrite = true, useMipMap = true, autoGenerateMips = false,
                    filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave
                };
            if (!_noise.Create()) return false;
            _make.SetTexture(0, OutId, _noise);
            _make.SetFloat(SizeId, Size);
            _make.Dispatch(0, Size / 4, Size / 4, Size / 4);
            _noise.GenerateMips();
            Shader.SetGlobalTexture(NoiseId, _noise);
            return true;
        }

        internal void Dispose()
        {
            if (_noise != null) { _noise.Release(); CoreUtils.Destroy(_noise); }
            _noise = null;
            Shader.SetGlobalVector(ShapeNow, Vector4.zero);
        }
    }
}
