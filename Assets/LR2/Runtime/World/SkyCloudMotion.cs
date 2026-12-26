using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B138: Drives real HDRP PhysicallyBasedSky + VolumetricClouds that continuously drift with dynamic wind and react
    /// physically to WeatherSystem presets (DuskClear sculpted cumulus -> Overcast deck -> Drizzle -> dark towering Thunderstorm
    /// illuminated by lightning flashes). Replaces HDRI procedural pinch distortion (explicitly disables HDRISky distortion if found).
    /// </summary>
    public class SkyCloudMotion : MonoBehaviour
    {
        private VolumetricClouds _clouds;
        private CloudLayer _cloudLayer;
        private PhysicallyBasedSky _physSky;
        private HDRISky _hdriSky;
        private float _speed = -1f;
        private float _storm;
        private float _baseDensity = 0.84f;
        private float _baseShape = 0.875f;
        private float _baseErosion = 0.72f;
        private float _baseMultiScatter = 0.50f;
        private float _baseShadow = -1f;
        private const float CellClouds = 0.65f;
        // the share of the soft cloud deck in the heart of a storm: it read as blurred blobs in front of the photo (-lr2StormDeck 0.5 to compare)
        private static float? s_stormDeck;
        private static float StormDeck => s_stormDeck ??= LR2.Core.LR2RunFlags.Number("-lr2StormDeck", 0f);
        private float _seed;

        public bool HasVolumetricClouds => _clouds != null;
        // B281: what the storm deck takes from the sun and from the sky (numbers after the flags, for picture runs)
        private static float? s_cloudSun, s_cloudSky;
        private static float CloudSun => s_cloudSun ??= LR2.Core.LR2RunFlags.Number("-lr2StormCloudSun", 1f);
        private static float CloudSky => s_cloudSky ??= LR2.Core.LR2RunFlags.Number("-lr2StormCloudSky", 1f);
        private static float? s_deckDensity, s_deckShape, s_deckGrey;
        private static float DeckDensity => s_deckDensity ??= LR2.Core.LR2RunFlags.Number("-lr2StormDeckDensity", 0.25f);
        private static float DeckShape => s_deckShape ??= LR2.Core.LR2RunFlags.Number("-lr2StormDeckShape", 0f);
        private static float DeckGrey => s_deckGrey ??= LR2.Core.LR2RunFlags.Number("-lr2StormDeckGrey", 1f);
        public bool HasCloudLayer => _cloudLayer != null && _cloudLayer.active;
        public bool VolumetricCloudsEnabled => _clouds != null && _clouds.enable.value;
        public bool HasPinchedHdriDistortion => _hdriSky != null && _hdriSky.active && _hdriSky.distortionMode.value != HDRISky.DistortionMode.None;
        public float CurrentWindSpeed => Mathf.Max(0f, _speed);
        public float CurrentCloudDensity => _clouds != null ? _clouds.densityMultiplier.value : 0f;

        public static void Ensure()
        {
            if (FindAnyObjectByType<SkyCloudMotion>() == null) new GameObject("[LR2 SkyMotion]").AddComponent<SkyCloudMotion>();
        }

        private void Start()
        {
            _seed = LR2FilmStage.Active ? 50f - Time.time : Random.value * 100f;
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v == null || v.sharedProfile == null) continue;
                // only a volume with a sky or clouds: .profile clones a shared profile, and a clone of anyone else's volume takes
                // that volume's later changes away from the picture (B300: the death view)
                var seen = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                if (!seen.Has<HDRISky>() && !seen.Has<PhysicallyBasedSky>() && !seen.Has<CloudLayer>() && !seen.Has<VolumetricClouds>()) continue;
                var prof = v.profile;
                if (prof == null) continue;

                if (prof.TryGet(out HDRISky h))
                {
                    _hdriSky = h;
                    _hdriSky.distortionMode.Override(HDRISky.DistortionMode.None);
                }
                if (prof.TryGet(out PhysicallyBasedSky p)) _physSky = p;
                if (prof.TryGet(out CloudLayer cl)) _cloudLayer = cl;
                if (prof.TryGet(out VolumetricClouds vc))
                {
                    _clouds = vc;
                    _baseDensity = vc.densityMultiplier.value > 0.05f ? vc.densityMultiplier.value : 0.84f;
                    // In HDRP VolumetricClouds, 0.82-0.88 keeps distinct sculpted cumulus islands. B281: at 0.63 the clouds were gone altogether (bare sky), so a storm keeps the shape and adds density.
                    _baseShape = vc.shapeFactor.value >= 0.72f && vc.shapeFactor.value <= 0.94f ? vc.shapeFactor.value : 0.875f;
                    _baseErosion = vc.erosionFactor.value > 0.05f ? vc.erosionFactor.value : 0.72f;
                    _baseMultiScatter = vc.multiScattering.value > 0.05f ? vc.multiScattering.value : 0.50f;
                }
                if (_clouds != null && v.isGlobal) break;
            }

            if (_clouds == null && _cloudLayer == null)
            {
                enabled = false;
                return;
            }

            if (_clouds != null)
            {
                // B213: an HDRI sky has its own clouds; the controller turns the volumetric ones off for it
                _clouds.enable.Override(!LR2.Core.LR2RayTracingController.HdriSkyActive);
                _clouds.globalWindSpeed.overrideState = true;
                _clouds.orientation.overrideState = true;
                _clouds.verticalShapeWindSpeed.overrideState = true;
                _clouds.verticalErosionWindSpeed.overrideState = true;
                _clouds.densityMultiplier.overrideState = true;
                _clouds.shapeFactor.overrideState = true;
                _clouds.erosionFactor.overrideState = true;
                _clouds.multiScattering.overrideState = true;
                _clouds.sunLightDimmer.overrideState = true;
                _clouds.ambientLightProbeDimmer.overrideState = true;
                _clouds.scatteringTint.overrideState = true;
            }
            if (_cloudLayer != null)
            {
                _cloudLayer.opacity.overrideState = true;
                _cloudLayer.layerA.scrollOrientation.overrideState = true;
                _cloudLayer.layerA.scrollSpeed.overrideState = true;
                _cloudLayer.layerB.scrollOrientation.overrideState = true;
                _cloudLayer.layerB.scrollSpeed.overrideState = true;
            }
        }

        private static WindParameter.WindParamaterValue CustomWind(float v) =>
            new WindParameter.WindParamaterValue { mode = WindParameter.WindOverrideMode.Custom, customValue = v, additiveValue = 0f, multiplyValue = 1f };

        private void Update()
        {
            var w = WeatherSystem.Instance;
            float rain = w != null ? Mathf.Clamp01(w.EffectiveRain) : 0f;
            float windFactor = WeatherSystem.Wind;
            float flash = w != null ? w.LightningFlash : 0f;
            float stormTarget = w != null ? w.CloudStormWeight : Mathf.Clamp01(rain * 0.85f);
            // 12-23, the storm cell of the match: the clouds one sees grow, the light on the ground does not follow (their shadow gets thinner)
            float cell = WeatherSystem.StormCell;
            stormTarget = Mathf.Max(stormTarget, CellClouds * cell);
            // a clip of a replay begins in the middle of a match: its sky stands as it was, it does not close in the first 7 s
            var replay = TelemetryMatchReplayer.Instance;
            bool begins = replay != null && replay.Holding || LR2FilmStage.Active;     // and so does a film shot: every take has the same sky
            _storm = begins ? stormTarget : Mathf.MoveTowards(_storm, stormTarget, Time.deltaTime * 0.14f);
            // B281: a thunderstorm closes the sky: a thick dark deck without a gap
            float deep = w != null ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(w.StormDeep / 0.7f)) : 0f;

            float t = Time.time + _seed;
            float gust = 1f + (Mathf.PerlinNoise(t * 0.08f, 3.1f) - 0.5f) * (0.42f + 0.55f * _storm)
                            + (Mathf.PerlinNoise(t * 0.25f, 5.7f) - 0.5f) * 0.25f * _storm;
            float baseWind = Mathf.Lerp(LR2LightLook.Sky ? 15f : 42f, LR2LightLook.Sky ? 55f : 185f, Mathf.Clamp01(Mathf.Max(_storm, windFactor * 0.65f)));   // km/h: real cloud creeps
            float targetSpeed = baseWind * Mathf.Max(0.4f, gust);
            _speed = begins || _speed < 0f ? targetSpeed : Mathf.Lerp(_speed, targetSpeed, 1f - Mathf.Exp(-Time.deltaTime * 0.7f));
            float dir = 232f + (Mathf.PerlinNoise(t * 0.012f, 7.7f) - 0.5f) * (24f + 42f * _storm);

            if (_clouds != null)
            {
                if (cell > 0f || _baseShadow >= 0f)
                {
                    if (_baseShadow < 0f) _baseShadow = _clouds.shadowOpacity.value;
                    _clouds.shadowOpacity.Override(_baseShadow * (1f - 0.7f * cell));
                }
                _clouds.globalWindSpeed.value = CustomWind(_speed);
                _clouds.orientation.value = CustomWind(Mathf.Repeat(dir, 360f));
                _clouds.verticalShapeWindSpeed.value = Mathf.Lerp(3f, 18f, _storm);
                _clouds.verticalErosionWindSpeed.value = Mathf.Lerp(4.5f, 22f, _storm);

                // Morph sculpted cumulus into dramatic storm clouds while keeping 3D edge contrast and blue sky gaps.
                float pulse = (Mathf.PerlinNoise(t * 0.03f, 1.4f) - 0.5f) * 0.06f;
                _clouds.densityMultiplier.value = Mathf.Clamp(Mathf.Lerp(_baseDensity, 0.82f, _storm) + pulse, 0.30f, 0.90f + (DeckDensity - 0.25f) * deep);
                _clouds.shapeFactor.value = Mathf.Clamp(_baseShape - 0.085f * _storm - DeckShape * deep, 0.74f - DeckShape * deep, 0.92f);
                _clouds.erosionFactor.value = Mathf.Clamp(Mathf.Lerp(_baseErosion, 0.70f, _storm), 0.60f, 0.94f);
                _clouds.multiScattering.value = Mathf.Clamp01(Mathf.Lerp(_baseMultiScatter, 0.34f, _storm) + flash * 0.45f);
                _clouds.sunLightDimmer.value = Mathf.Clamp(Mathf.Lerp(Mathf.Lerp(1.0f, 0.58f, _storm), CloudSun, deep) + flash * 0.42f, 0.10f, 1.0f);
                _clouds.ambientLightProbeDimmer.value = Mathf.Clamp(Mathf.Lerp(0.95f, 0.84f, _storm) * Mathf.Lerp(1f, CloudSky, deep) + flash * 0.15f, 0.84f * Mathf.Lerp(1f, CloudSky, deep), 1.0f);
                _clouds.scatteringTint.value = Color.Lerp(Color.black, new Color(0.20f, 0.16f, 0.10f, 1f), _storm * (1f - flash * 0.85f));
                // B281: the deck takes its light from a blue sky; under a thunderstorm it is grey, not blue
                if (deep > 0f) _clouds.scatteringTint.Override(Color.Lerp(_clouds.scatteringTint.value, new Color(0.05f, 0.40f, 0.70f, 1f), DeckGrey * deep * (1f - flash * 0.85f)));
                // B213: under an HDRI sky (its own fair-weather clouds) the volumetric deck only builds up with a storm, so rain
                // never falls from a clear blue sky; the ramp avoids a pop when the weather turns
                if (LR2.Core.LR2RayTracingController.HdriSkyActive)
                {
                    float deck = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.5f, _storm));
                    // the grey weathers are a photo now (LR2WeatherSky): the deck is left for the heart of a storm and for the cell
                    if (LR2LightLook.Sky)
                    {
                        deck = Mathf.Max(StormDeck * deep, Mathf.Clamp01(cell * 1.5f));
                        _clouds.scatteringTint.value = new Color(0.05f, 0.40f, 0.70f, 1f);
                        _clouds.bottomAltitude.Override(1500f);
                    }
                    bool on = deck > 0.001f;
                    if (_clouds.enable.value != on) _clouds.enable.Override(on);
                    _clouds.densityMultiplier.value *= deck;
                }
            }

            if (_cloudLayer != null)
            {
                // B213: under an HDRI sky the layer is off in fair weather (the HDRI has its own clouds) and closes the sky in a storm
                _cloudLayer.opacity.value = LR2.Core.LR2RayTracingController.HdriSkyActive
                    ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.5f, _storm)) * Mathf.Lerp(0.42f, 0.85f, _storm)
                    : Mathf.Clamp01(Mathf.Lerp(0.42f, 0.65f, _storm));
                // the computed high-cloud map smears into swirls over a photo, which has its own high cloud
                if (LR2LightLook.Sky && LR2.Core.LR2RayTracingController.HdriSkyActive) _cloudLayer.opacity.value = 0f;
                else if (deep > 0f) _cloudLayer.opacity.value = Mathf.Lerp(_cloudLayer.opacity.value, 1f, 0.9f * deep);
                _cloudLayer.layerA.scrollOrientation.value = CustomWind(Mathf.Repeat(dir - 12f, 360f));
                _cloudLayer.layerA.scrollSpeed.value = CustomWind(_speed * 0.35f);
                _cloudLayer.layerB.scrollOrientation.value = CustomWind(Mathf.Repeat(dir + 18f, 360f));
                _cloudLayer.layerB.scrollSpeed.value = CustomWind(_speed * 0.20f);
            }
            if (_clouds != null) ApplyShotClouds();
        }

        /// <summary>The clouds of one film shot, "shapeFactor=0.8, erosionScale=120": any number, whole number or yes/no (1/0) of VolumetricClouds,
        /// over what weather and wind make of them; "sky.groundTint=0.2/0.2/0.25" reaches the sky, "layer." the thin high clouds. Empty: the map's own.</summary>
        public static string ShotClouds = "";
        private string _shotClouds = "";
        private readonly System.Collections.Generic.List<(VolumeParameter p, Vector4 set, Vector4 before)> _shot = new();

        private void ApplyShotClouds()
        {
            if (_shotClouds != ShotClouds)
            {
                foreach (var (p, _, before) in _shot) Put(p, before);
                _shot.Clear();
                _shotClouds = ShotClouds;
                foreach (var part in _shotClouds.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = part.IndexOf('=');
                    string key = eq > 0 ? part.Substring(0, eq).Trim() : "";
                    VolumeComponent of = key.StartsWith("sky.") ? _physSky : key.StartsWith("layer.") ? _cloudLayer : _clouds;
                    key = key.Substring(key.IndexOf('.') + 1);
                    if (of != null && of.GetType().GetField(key)?.GetValue(of) is VolumeParameter p && Get(p, out var before) && Numbers(part.Substring(eq + 1), out var v)) _shot.Add((p, v, before));
                    else Debug.LogWarning("[LR2Film] PROBLEM clouds: '" + part.Trim() + "' is not a number of the clouds");
                }
            }
            foreach (var (p, set, _) in _shot) Put(p, set);
        }

        private static bool Numbers(string s, out Vector4 v)
        {
            v = new Vector4(0f, 0f, 0f, 1f);
            var parts = s.Split('/');
            for (int i = 0; i < parts.Length && i < 4; i++)
            {
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n)) return false;
                v[i] = n;
            }
            return true;
        }

        private static bool Get(VolumeParameter p, out Vector4 v)
        {
            v = p is FloatParameter f ? new Vector4(f.value, 0f) : p is IntParameter i ? new Vector4(i.value, 0f) : p is BoolParameter b ? new Vector4(b.value ? 1f : 0f, 0f)
                : p is ColorParameter c ? (Vector4)c.value : default;
            return p is FloatParameter || p is IntParameter || p is BoolParameter || p is ColorParameter;
        }

        private static void Put(VolumeParameter p, Vector4 v)
        {
            p.overrideState = true;
            if (p is FloatParameter f) f.value = v.x;
            else if (p is IntParameter i) i.value = Mathf.RoundToInt(v.x);
            else if (p is BoolParameter b) b.value = v.x > 0.5f;
            else if (p is ColorParameter c) c.value = v;
        }
    }
}
