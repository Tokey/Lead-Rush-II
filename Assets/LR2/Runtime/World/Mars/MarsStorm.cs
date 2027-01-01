using System.Collections.Generic;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: second-half Martian dust storm rolling from the west-northwest sun notch.
    /// Zero per-frame allocations: caches lights, drill head, fog volume, and no dust particles (they drew black half discs).
    /// Triggers at 50% match time or score limit, or via <c>-lr2MarsStormAt &lt;seconds&gt;</c>.
    /// </summary>
    public sealed class MarsStorm : MonoBehaviour
    {
        public static MarsStorm Instance { get; private set; }
        /// <summary>0 = clear evening dust, 1 = full storm wall engulfing the canyon.</summary>
        public static float Intensity { get; private set; }
        /// <summary>True during the 15 s warning before the wall hits.</summary>
        public static bool WarningActive { get; private set; }

        private const float WarnSeconds = 15f;
        private const float RollSeconds = 25f;
        private const float StormFogMfp = 28f;

        private bool _triggered;
        private float _triggeredAt = -1f;
        private float _forcedAt = -1f;
        private LocalVolumetricFog _wallFog;
        private readonly List<(Light light, float baseIntensity)> _floods = new List<(Light, float)>(8);
        private Light _beacon;
        private Transform _drillHead;

        private void Awake()
        {
            Instance = this;
            Intensity = 0f;
            WarningActive = false;
            _forcedAt = LR2RunFlags.Number("-lr2MarsStormAt", -1f);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Intensity = 0f;
                WarningActive = false;
            }
        }

        private void Start()
        {
            _drillHead = MarsStructures.DrillHead;
            // Cache floodlights and beacons once (zero FindObjectOfType in Update)
            var root = LR2Mars.Root;
            if (root != null)
            {
                foreach (var l in root.GetComponentsInChildren<Light>(true))
                {
                    if (l.name.StartsWith("MarsFlood_") || l.name.StartsWith("Drill_WorkLamp") || l.name.StartsWith("Bridge_Beacon"))
                        _floods.Add((l, l.intensity));
                    else if (l.name == "Lander_BeaconA")
                        _beacon = l;
                }
            }

            BuildDustWall();
        }

        private void BuildDustWall()
        {
            var go = new GameObject("MarsDustWall");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(-95f, 18f, 0f);
            _wallFog = go.AddComponent<LocalVolumetricFog>();
            _wallFog.parameters = new LocalVolumetricFogArtistParameters(new Color(0.84f, 0.44f, 0.24f), 14f, 0.35f)
            {
                size = new Vector3(48f, 44f, 150f),
                positiveFade = new Vector3(0.28f, 0.22f, 0.22f),
                negativeFade = new Vector3(0.28f, 0.12f, 0.22f),
                distanceFadeStart = 180f,
                distanceFadeEnd = 240f,
                blendingMode = LocalVolumetricFogBlendingMode.Additive,
                falloffMode = LocalVolumetricFogFalloffMode.Linear
            };
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // Ambient animated props: drill head rotation & lander distress beacon
            if (_drillHead != null) _drillHead.Rotate(0f, 38f * dt, 0f, Space.Self);
            if (_beacon != null)
            {
                float pulse = 0.25f + 0.75f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Time.time * 4.2f), 3f);
                _beacon.intensity = 7000f * pulse * Mathf.Lerp(1f, 2.8f, Intensity);
            }

            if (!_triggered)
            {
                var mm = MatchManager.Instance;
                float elapsed = mm != null ? mm.ElapsedPlayingSeconds : Time.timeSinceLevelLoad;
                bool start = false;
                if (_forcedAt >= 0f && elapsed >= _forcedAt) start = true;
                else if (mm != null && mm.State == MatchState.Playing && _forcedAt < 0f)
                {
                    float limit = mm.Settings != null ? mm.Settings.timeLimitSeconds : 600f;
                    float timeFrac = limit > 1f ? elapsed / limit : 0f;
                    float scoreFrac = 0f;
                    if (mm.ScoreLimit > 0)
                    {
                        float lead = 0f;
                        var who = mm.Participants;
                        for (int i = 0; i < who.Count; i++)
                            if (who[i] != null) lead = Mathf.Max(lead, mm.GetDisplayScore(who[i]));
                        scoreFrac = lead / mm.ScoreLimit;
                    }
                    if (timeFrac >= 0.5f || scoreFrac >= 0.5f) start = true;
                }
                if (start)
                {
                    _triggered = true;
                    _triggeredAt = Time.time;
                    WarningActive = true;
                    if (_wallFog != null) _wallFog.gameObject.SetActive(true);
                    Debug.Log("[LR2] MARS dust storm warning started");
                }
                return;
            }

            float since = Time.time - _triggeredAt;
            if (since < WarnSeconds)
            {
                WarningActive = true;
                Intensity = Mathf.SmoothStep(0f, 0.14f, since / WarnSeconds);
            }
            else
            {
                WarningActive = false;
                float rollT = Mathf.Clamp01((since - WarnSeconds) / RollSeconds);
                Intensity = Mathf.Lerp(0.14f, 1f, rollT * rollT * (3f - 2f * rollT));
            }

            // Sweep volumetric wall from west canyon notch across the pit
            if (_wallFog != null)
            {
                float wx = Mathf.Lerp(-86f, 44f, Mathf.Clamp01((since - WarnSeconds * 0.4f) / (RollSeconds + 8f)));
                _wallFog.transform.position = new Vector3(wx, 18f, 0f);
            }

            // Tighten global volumetric fog (cuts the 70 m East Haul Road sightline down to ~28 m)
            var fog = MarsAtmosphere.VolumeFog;
            if (fog != null)
            {
                fog.meanFreePath.Override(Mathf.Lerp(MarsAtmosphere.BaseFogMfp, StormFogMfp, Intensity));
                fog.albedo.Override(Color.Lerp(new Color(0.86f, 0.75f, 0.64f), new Color(0.78f, 0.54f, 0.36f), Intensity));
            }

            // Dim sun to burnt orange 22%
            var sun = MarsAtmosphere.Sun;
            if (sun != null)
            {
                sun.intensity = Mathf.Lerp(MarsAtmosphere.SunLux, MarsAtmosphere.SunLux * 0.22f, Intensity);
                sun.colorTemperature = Mathf.Lerp(MarsAtmosphere.SunKelvin, 2400f, Intensity);
            }

            // Boost floodlights and beacons so structures read clearly through the storm
            float boost = Mathf.Lerp(1f, 3.1f, Intensity);
            for (int i = 0; i < _floods.Count; i++)
            {
                var f = _floods[i];
                if (f.light != null) f.light.intensity = f.baseIntensity * boost;
            }
        }
    }
}
