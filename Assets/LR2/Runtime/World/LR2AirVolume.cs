using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B430: an air-filled box inside an otherwise thin-air or vacuum world (colony rooms, corridors, airlocks).
    /// Inside the box sound, air density, pressure, temperature and combustion behave normally again;
    /// <see cref="transitionMargin"/> gives a smooth fade across airlock thresholds without any per-frame allocations.
    /// </summary>
    public class LR2AirVolume : MonoBehaviour
    {
        [Header("Box (local space; synced from BoxCollider if attached)")]
        public Vector3 center = Vector3.zero;
        public Vector3 size = new Vector3(10f, 4f, 10f);
        [Tooltip("Smooth transition band (m) at the outer edge of the box for airlock doorways.")]
        [Min(0f)] public float transitionMargin = 1.2f;

        [Tooltip("A standing cylinder of diameter size.x instead of a box (round domes).")]
        public bool round;

        [Header("Interior Atmosphere")]
        [Range(0f, 1f)] public float airDensity = 1f;
        [Range(0f, 1f)] public float soundFactor = 1f;
        public bool breathable = true;
        public float pressureKpa = 101.3f;
        public float temperatureC = 20f;

        [Header("Airlock State")]
        [Tooltip("Set false to depressurize an airlock chamber; blends smoothly in Update.")]
        public bool pressurized = true;
        [Tooltip("Seconds to pressurize or vent when pressurized changes.")]
        [Min(0.05f)] public float cycleSeconds = 1.8f;

        private static readonly List<LR2AirVolume> All = new List<LR2AirVolume>(16);
        private float _fill = 1f;
        private BoxCollider _box;

        /// <summary>True when at least one air volume is active in the scene (fast-path guard on Earth maps).</summary>
        public static bool HasAny => All.Count > 0;

        /// <summary>Current 0..1 pressurization state of this volume.</summary>
        public float Fill => _fill;

        public void SetPressurized(bool on) => pressurized = on;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private void Awake()
        {
            _box = GetComponent<BoxCollider>();
            if (_box != null)
            {
                center = _box.center;
                size = _box.size;
            }
            _fill = pressurized ? 1f : 0f;
        }

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable() => All.Remove(this);

        private void OnDestroy() => All.Remove(this);

        private void Update()
        {
            float target = pressurized ? 1f : 0f;
            if (Mathf.Approximately(_fill, target)) return;
            _fill = Mathf.MoveTowards(_fill, target, Time.deltaTime / Mathf.Max(0.05f, cycleSeconds));
        }

        /// <summary>Returns 0 outside the box+margin, 1 inside the box, smoothstep across the margin, scaled by fill.</summary>
        public float WeightAt(Vector3 worldPos)
        {
            if (_fill <= 0.001f) return 0f;
            Vector3 local = transform.InverseTransformPoint(worldPos) - center;
            Vector3 half = size * 0.5f;
            float ox = Mathf.Abs(local.x) - half.x;
            float oy = Mathf.Abs(local.y) - half.y;
            float oz = Mathf.Abs(local.z) - half.z;
            if (round) { ox = Mathf.Sqrt(local.x * local.x + local.z * local.z) - half.x; oz = ox; }
            float outside = Mathf.Max(ox, Mathf.Max(oy, oz));
            if (outside <= 0f) return _fill;
            if (transitionMargin <= 0.001f || outside >= transitionMargin) return 0f;
            float t = 1f - outside / transitionMargin;
            return t * t * (3f - 2f * t) * _fill;
        }

        /// <summary>Effective air density at <paramref name="worldPos"/> (world ambient blended with any containing air volume).</summary>
        public static float AirAt(Vector3 worldPos)
        {
            float air = LR2World.AirDensity;
            int n = All.Count;
            if (n == 0) return air;
            for (int i = 0; i < n; i++)
            {
                var v = All[i];
                if (v == null) continue;
                float w = v.WeightAt(worldPos);
                if (w > 0f) air = Mathf.Max(air, Mathf.Lerp(LR2World.AirDensity, v.airDensity, w));
            }
            return air;
        }

        /// <summary>Effective airborne sound factor (0..1) at <paramref name="worldPos"/>.</summary>
        public static float SoundAt(Vector3 worldPos)
        {
            float sound = LR2World.SoundFactor;
            int n = All.Count;
            if (n == 0) return sound;
            for (int i = 0; i < n; i++)
            {
                var v = All[i];
                if (v == null) continue;
                float w = v.WeightAt(worldPos);
                if (w > 0f) sound = Mathf.Max(sound, Mathf.Lerp(LR2World.SoundFactor, v.soundFactor, w));
            }
            return sound;
        }

        /// <summary>True when <paramref name="worldPos"/> has breathable air (Earth outside or a pressurized room).</summary>
        public static bool BreathableAt(Vector3 worldPos)
        {
            if (LR2World.Breathable) return true;
            int n = All.Count;
            for (int i = 0; i < n; i++)
            {
                var v = All[i];
                if (v != null && v.breathable && v.WeightAt(worldPos) >= 0.5f) return true;
            }
            return false;
        }

        /// <summary>Single-pass zero-allocation sample of atmosphere at <paramref name="worldPos"/>.</summary>
        public static void SampleAt(Vector3 worldPos, out float airDensity, out float soundFactor,
            out bool breathable, out float pressureKpa, out float temperatureC)
        {
            var r = LR2World.Current;
            airDensity = r.AirDensity;
            soundFactor = r.SoundFactor;
            breathable = r.Breathable;
            pressureKpa = r.PressureKpa;
            temperatureC = r.TemperatureC;

            int n = All.Count;
            if (n == 0) return;
            float bestWeight = 0f;
            for (int i = 0; i < n; i++)
            {
                var v = All[i];
                if (v == null) continue;
                float w = v.WeightAt(worldPos);
                if (w <= bestWeight) continue;
                bestWeight = w;
                airDensity = Mathf.Lerp(r.AirDensity, v.airDensity, w);
                soundFactor = Mathf.Lerp(r.SoundFactor, v.soundFactor, w);
                breathable = r.Breathable || (v.breathable && w >= 0.5f);
                pressureKpa = Mathf.Lerp(r.PressureKpa, v.pressureKpa, w);
                temperatureC = Mathf.Lerp(r.TemperatureC, v.temperatureC, w);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = pressurized ? new Color(0.25f, 0.78f, 1f, 0.22f) : new Color(1f, 0.45f, 0.2f, 0.18f);
            Gizmos.DrawCube(center, size);
            Gizmos.color = pressurized ? new Color(0.35f, 0.85f, 1f, 0.85f) : new Color(1f, 0.5f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(center, size);
            if (transitionMargin > 0.01f)
            {
                Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.3f);
                Gizmos.DrawWireCube(center, size + Vector3.one * (transitionMargin * 2f));
            }
        }
    }
}
