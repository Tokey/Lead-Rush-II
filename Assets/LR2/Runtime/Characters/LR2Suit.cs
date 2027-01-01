using System;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B430: smart pressure suit worn on unbreathable worlds (Mars, Moon, or <c>-lr2Air</c> overrides).
    /// <list type="bullet">
    /// <item>Air supply stays full during normal play; taking a bullet, blast or melee hit outside pressurized air
    /// opens a micro-leak that drains air for a few seconds and seals itself automatically (never a slow boring death).</item>
    /// <item>Close-mic helmet breath follows <see cref="LR2Stress"/> and sprinting, played inside the helmet even in vacuum.</item>
    /// <item>Samples ambient pressure and temperature smoothly across <see cref="LR2AirVolume"/> airlocks and drives
    /// visor-edge condensation for <see cref="LR2.UI.LR2SuitHud"/>.</item>
    /// </list>
    /// Completely dormant on Earth maps (<see cref="LR2World.Breathable"/> true): zero per-frame allocations or sounds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2Suit : MonoBehaviour
    {
        private const float LeakDrainPerSec = 6.5f;
        private const float SealedRechargePerSec = 4.5f;
        private const float PressurizedRechargePerSec = 14f;
        private const float MinLeakSeconds = 3.5f;
        private const float MaxLeakSeconds = 5.5f;
        private const float MaxStackedLeakSeconds = 6.5f;
        private const float EmptyAirHealthFloor = 10f;
        private const float EmptyAirChipPerSec = 3f;
        private const float EmergencyReservePct = 20f;

        /// <summary>True when the world requires a sealed suit (false on all five Earth maps without overrides).</summary>
        public bool SuitActive => !LR2World.Breathable;
        /// <summary>Suit air reserve, 0..100.</summary>
        public float AirSupply { get; private set; } = 100f;
        /// <summary>True while a combat puncture is actively venting before the auto-seal closes.</summary>
        public bool IsLeaking => _leakRemaining > 0f;
        /// <summary>Seconds left until the current leak finishes sealing.</summary>
        public float LeakRemaining => _leakRemaining;
        /// <summary>0..1 progress of the current self-seal cycle.</summary>
        public float SealProgress => _leakDuration > 0.01f ? 1f - Mathf.Clamp01(_leakRemaining / _leakDuration) : 1f;
        /// <summary>Smoothed outside pressure at the soldier's helmet (kPa).</summary>
        public float AmbientPressureKpa { get; private set; } = 101.3f;
        /// <summary>Smoothed outside temperature at the soldier's helmet (C).</summary>
        public float AmbientTemperatureC { get; private set; } = 16f;
        /// <summary>True when currently standing inside a pressurized LR2AirVolume.</summary>
        public bool InPressurizedAir { get; private set; }
        /// <summary>0..1 current helmet breath effort (stress, sprint, leak).</summary>
        public float BreathIntensity { get; private set; }
        /// <summary>0..1 condensation drive for visor-edge drops (heavy breath + airlock temperature change).</summary>
        public float VisorFog { get; private set; }

        private SoldierController _soldier;
        private Health _health;
        private float _leakRemaining;
        private float _leakDuration;
        private float _nextHissAt;
        private float _lastBreathPhase = -1f;
        private float _fallbackPhase;
        private float _prevTempC;
        private float _tempShock;
        private bool _envInit;
        private bool _wasLeaking;

        private static AudioClip _inhaleClip;
        private static AudioClip _exhaleClip;
        private static AudioClip _leakHissClip;
        private static AudioClip _sealClickClip;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _inhaleClip = null;
            _exhaleClip = null;
            _leakHissClip = null;
            _sealClickClip = null;
        }

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _health = GetComponent<Health>();
            if (_health != null) _health.Damaged += OnDamaged;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Damaged -= OnDamaged;
        }

        /// <summary>Called by <see cref="SoldierController.Respawn"/> on a new life.</summary>
        public void ResetForRespawn()
        {
            AirSupply = 100f;
            _leakRemaining = 0f;
            _leakDuration = 0f;
            _wasLeaking = false;
            _nextHissAt = 0f;
            _lastBreathPhase = -1f;
            _tempShock = 0f;
            _envInit = false;
            BreathIntensity = 0f;
            VisorFog = 0f;
        }

        private void OnDamaged(DamageInfo info)
        {
            if (!SuitActive || _soldier == null || _soldier.IsDead) return;
            if (info.amount <= 1f) return;
            if (info.type == DamageType.Fall || info.type == DamageType.Environment) return;

            // Inside a pressurized room there is no pressure differential to vent suit air.
            if (InPressurizedAir) return;

            float severity = Mathf.Clamp01(info.amount / 45f);
            float addSec = Mathf.Lerp(MinLeakSeconds, MaxLeakSeconds, severity);
            bool freshLeak = _leakRemaining <= 0f;
            _leakRemaining = Mathf.Min(MaxStackedLeakSeconds, Mathf.Max(_leakRemaining + addSec * 0.45f, addSec));
            _leakDuration = Mathf.Max(_leakDuration, _leakRemaining);
            _wasLeaking = true;

            if (freshLeak && _soldier.IsHeardFirstPerson)
            {
                PlayLeakHiss(0.42f);
                _nextHissAt = Time.time + 0.55f;
            }
        }

        private void Update()
        {
            if (!SuitActive || _soldier == null || !_soldier.IsInitialized) return;
            if (_soldier.IsDead)
            {
                _leakRemaining = 0f;
                _wasLeaking = false;
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            SampleEnvironment(dt);
            UpdateAirSupply(dt);
            UpdateBreathingAndVisor(dt);
        }

        private void SampleEnvironment(float dt)
        {
            Vector3 head = _soldier.EyeTransform != null ? _soldier.EyeTransform.position : transform.position + Vector3.up * 1.6f;
            LR2AirVolume.SampleAt(head, out float air, out _, out bool breathable, out float kpa, out float tempC);
            InPressurizedAir = breathable || air >= 0.35f;

            if (!_envInit)
            {
                AmbientPressureKpa = kpa;
                AmbientTemperatureC = tempC;
                _prevTempC = tempC;
                _envInit = true;
                return;
            }

            float k = 1f - Mathf.Exp(-dt * 4.5f);
            AmbientPressureKpa = Mathf.Lerp(AmbientPressureKpa, kpa, k);
            AmbientTemperatureC = Mathf.Lerp(AmbientTemperatureC, tempC, k);

            // Walking from cold outside into a warm airlock briefly condenses on the visor rim.
            float tempDelta = AmbientTemperatureC - _prevTempC;
            _prevTempC = AmbientTemperatureC;
            if (tempDelta > 0.05f) _tempShock = Mathf.Clamp01(_tempShock + tempDelta * 0.014f);
            else _tempShock = Mathf.MoveTowards(_tempShock, 0f, dt * 0.14f);
        }

        private void UpdateAirSupply(float dt)
        {
            if (_leakRemaining > 0f)
            {
                // Entering a pressurized airlock stops the leak immediately.
                if (InPressurizedAir)
                {
                    FinishSeal();
                }
                else
                {
                    _leakRemaining = Mathf.Max(0f, _leakRemaining - dt);
                    AirSupply = Mathf.Max(0f, AirSupply - LeakDrainPerSec * dt);

                    if (_soldier.IsHeardFirstPerson && Time.time >= _nextHissAt && _leakRemaining > 0.25f)
                    {
                        float fade = Mathf.Clamp01(_leakRemaining / Mathf.Max(0.5f, _leakDuration));
                        PlayLeakHiss(0.20f + 0.22f * fade);
                        _nextHissAt = Time.time + 0.52f;
                    }

                    // Never a slow boring suffocation death: at 0% air apply light chip pressure down to 10 HP floor only.
                    if (AirSupply <= 0.01f && _health != null && _health.IsAlive)
                        _health.Burn(EmptyAirChipPerSec * dt, EmptyAirHealthFloor);

                    if (_leakRemaining <= 0f) FinishSeal();
                }
            }
            else if (AirSupply < 100f)
            {
                float rate = InPressurizedAir ? PressurizedRechargePerSec : SealedRechargePerSec;
                AirSupply = Mathf.Min(100f, AirSupply + rate * dt);
            }
        }

        private void FinishSeal()
        {
            _leakRemaining = 0f;
            _leakDuration = 0f;
            if (_wasLeaking)
            {
                _wasLeaking = false;
                if (AirSupply < EmergencyReservePct) AirSupply = EmergencyReservePct;
                if (_soldier.IsHeardFirstPerson)
                    LR2Audio.PlaySuitOwn(GetSealClickClip(), 0.55f, 1f);
            }
        }

        private void UpdateBreathingAndVisor(float dt)
        {
            var stress = _soldier.Stress;
            float stressLevel = stress != null && LR2Stress.Enabled ? stress.Level : 0f;
            float winded = stress != null && LR2Stress.Enabled ? stress.Winded : (_soldier.IsSprinting ? 0.8f : 0f);
            float sprintBoost = _soldier.IsSprinting ? 0.28f : 0f;
            float leakBoost = IsLeaking ? 0.26f : (AirSupply < 35f ? 0.22f : 0f);
            float hpBoost = _health != null ? Mathf.Clamp01((0.45f - _health.Normalized) / 0.45f) * 0.25f : 0f;

            float targetEffort = Mathf.Clamp01(0.16f + 0.42f * winded + 0.30f * stressLevel + sprintBoost + leakBoost + hpBoost);
            BreathIntensity = Mathf.MoveTowards(BreathIntensity, targetEffort, dt * 1.6f);

            // Visor-edge condensation follows heavy breath and airlock temperature shifts.
            float targetFog = Mathf.Clamp01((BreathIntensity - 0.14f) * 0.9f + _tempShock * 0.85f);
            VisorFog = Mathf.MoveTowards(VisorFog, targetFog, dt * (targetFog > VisorFog ? 0.35f : 0.18f));

            if (!_soldier.IsHeardFirstPerson || LR2Audio.MenuQuiet || AudioListener.pause || Time.timeScale < 0.01f)
            {
                _lastBreathPhase = -1f;
                return;
            }

            float phase;
            if (stress != null && LR2Stress.Enabled)
            {
                phase = stress.Breath;
            }
            else
            {
                float hz = Mathf.Lerp(0.27f, 0.72f, BreathIntensity);
                _fallbackPhase = Mathf.Repeat(_fallbackPhase + dt * (2f * Mathf.PI) * hz, 2f * Mathf.PI);
                phase = _fallbackPhase;
            }

            if (_lastBreathPhase >= 0f)
            {
                // Inhale when phase wraps through 0; exhale when phase crosses PI.
                bool wrappedInhale = _lastBreathPhase > 4.5f && phase < 1.8f;
                bool crossedExhale = _lastBreathPhase < Mathf.PI && phase >= Mathf.PI;
                if (wrappedInhale)
                {
                    float vol = Mathf.Lerp(0.12f, 0.44f, BreathIntensity);
                    float pitch = Mathf.Lerp(0.94f, 1.14f, BreathIntensity);
                    LR2Audio.PlaySuitOwn(GetInhaleClip(), vol, pitch);
                }
                else if (crossedExhale)
                {
                    float vol = Mathf.Lerp(0.11f, 0.40f, BreathIntensity);
                    float pitch = Mathf.Lerp(0.92f, 1.10f, BreathIntensity);
                    LR2Audio.PlaySuitOwn(GetExhaleClip(), vol, pitch);
                }
            }
            _lastBreathPhase = phase;
        }

        private static void PlayLeakHiss(float volume)
        {
            LR2Audio.PlaySuitOwn(GetLeakHissClip(), volume, 1f);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetInhaleClip()
        {
            if (_inhaleClip != null) return _inhaleClip;
            const int sr = 22050;
            const float dur = 0.42f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(43001);
            float lp1 = 0f, lp2 = 0f, hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = t / dur;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Band-pass around 550-1650 Hz (helmet regulator draw) + tiny valve open click at start
                hp = 0.92f * (hp + w - prev);
                prev = w;
                lp1 += 0.28f * (hp - lp1);
                lp2 += 0.22f * (lp1 - lp2);
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u));
                env = Mathf.Pow(env, 0.75f);
                float valve = t < 0.014f ? Mathf.Sin(2f * Mathf.PI * 1900f * t) * Mathf.Exp(-t * 240f) * 0.14f : 0f;
                data[i] = Mathf.Clamp((lp2 * 1.45f * env + valve) * 0.72f, -0.85f, 0.85f);
            }
            _inhaleClip = AudioClip.Create("LR2_SuitBreathIn", n, 1, sr, false);
            _inhaleClip.SetData(data, 0);
            return _inhaleClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetExhaleClip()
        {
            if (_exhaleClip != null) return _exhaleClip;
            const int sr = 22050;
            const float dur = 0.50f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(43002);
            float lp1 = 0f, lp2 = 0f, hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = t / dur;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Warmer, slightly lower band (320-1250 Hz) for close visor exhale
                hp = 0.95f * (hp + w - prev);
                prev = w;
                lp1 += 0.19f * (hp - lp1);
                lp2 += 0.16f * (lp1 - lp2);
                float env = Mathf.Clamp01(u / 0.18f) * Mathf.Pow(Mathf.Clamp01(1f - (u - 0.18f) / 0.82f), 1.25f);
                data[i] = Mathf.Clamp(lp2 * 1.55f * env * 0.68f, -0.85f, 0.85f);
            }
            _exhaleClip = AudioClip.Create("LR2_SuitBreathOut", n, 1, sr, false);
            _exhaleClip.SetData(data, 0);
            return _exhaleClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetLeakHissClip()
        {
            if (_leakHissClip != null) return _leakHissClip;
            const int sr = 22050;
            const float dur = 0.58f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(43003);
            float hp = 0f, prev = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                hp = 0.72f * (hp + w - prev);
                prev = w;
                lp += 0.58f * (hp - lp);
                float env = Mathf.Clamp01(t / 0.04f) * Mathf.Clamp01((dur - t) / 0.08f);
                float whistle = Mathf.Sin(2f * Mathf.PI * (3400f + 160f * Mathf.Sin(t * 14f)) * t) * 0.10f;
                data[i] = Mathf.Clamp((lp * 0.65f + whistle) * env * 0.75f, -0.85f, 0.85f);
            }
            _leakHissClip = AudioClip.Create("LR2_SuitLeakHiss", n, 1, sr, false);
            _leakHissClip.SetData(data, 0);
            return _leakHissClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetSealClickClip()
        {
            if (_sealClickClip != null) return _sealClickClip;
            const int sr = 22050;
            const float dur = 0.16f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float click = Mathf.Sin(2f * Mathf.PI * 1120f * t) * Mathf.Exp(-t * 55f) * 0.45f;
                float t2 = t - 0.055f;
                float chime = t2 > 0f ? Mathf.Sin(2f * Mathf.PI * 1680f * t2) * Mathf.Exp(-t2 * 32f) * 0.42f : 0f;
                data[i] = Mathf.Clamp((click + chime) * 0.85f, -0.85f, 0.85f);
            }
            _sealClickClip = AudioClip.Create("LR2_SuitSeal", n, 1, sr, false);
            _sealClickClip.SetData(data, 0);
            return _sealClickClip;
        }
    }
}
