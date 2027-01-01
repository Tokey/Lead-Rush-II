using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Visceral physical hit, guaranteed tactical death audio, and health-recovery cues for soldiers.
    /// Attached to every soldier in <see cref="SoldierController"/> (Awake) so both Robot and SWAT rigs share it.
    /// Avoids fake pitched vocal pain/death grunts in favour of weighty impact thuds, deep tactical death sub-drops,
    /// and clean health-recovery confirmation chimes.
    /// <para>
    /// B288 (user 12-18): one voice on death after all, the meme groan the user picked (<c>LR2CommonSounds.deathGrunt</c>, private
    /// build audio). The own soldier hears it in full and right in the ear, and the dying view goes dark grey with it
    /// (<see cref="OwnDeathVoiceSeconds"/>); a bot gives it from where it falls. User 12-18 00:2x: "Change the pitch tone style of
    /// the grunt everytime a bit so it sounds novel everytime": six tone versions of the clip (deeper and lighter throat, warmer,
    /// rougher, shaky) and a pitch of its own for every death, never the same version twice in a row. The chance comes from a
    /// generator of this class, so that scripted runs draw no extra numbers from Unity's.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PainVoice : MonoBehaviour
    {
        private SoldierController _soldier;
        private Health _health;
        private LR2CommonSounds _common;
        private SurfaceLibrary _surfaces;
        private float _nextHitAudioAt;
        private float _nextRegenSfxAt;
        private float _nextReplenishSfxAt;

        private static AudioClip _hitThudClip;
        private static AudioClip _playerDeathClip;
        private static AudioClip _regenStartClip;
        private static AudioClip _healthReplenishedClip;

        public static bool HasDeathImpactClip
        {
            get
            {
                EnsureClips();
                return _playerDeathClip != null;
            }
        }

        public static bool HasHealthReplenishedClip
        {
            get
            {
                EnsureClips();
                return _healthReplenishedClip != null;
            }
        }

        public static int DeathAudioCount { get; private set; }

        /// <summary>B288: length of the groan of the own soldier's last death in seconds (0 without one).</summary>
        public static float OwnDeathVoiceSeconds { get; private set; }

        /// <summary>B288: length of the longest clip of the death voice (0 without one), for the time before the killcam.</summary>
        public static float DeathVoiceSeconds
        {
            get
            {
                var set = LR2CommonSounds.Instance != null ? LR2CommonSounds.Instance.deathGrunt : null;
                if (set == null || !set.IsValid) return 0f;
                float longest = 0f;
                foreach (var c in set.clips) if (c != null) longest = Mathf.Max(longest, c.length);
                return longest / Mathf.Max(0.5f, Mathf.Min(set.pitch.x, set.pitch.y));
            }
        }

        private static int _lastVoice = -1;
        private static System.Random _voiceDice;
        public static int HealthReplenishedCount { get; private set; }
        private static bool? s_hitCueFix;
        public static bool HitCueFixEnabled => s_hitCueFix ??= !LR2RunFlags.HasFlag("-lr2NoHitCueFix");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_hitCueFix = null;
            DeathAudioCount = 0;
            HealthReplenishedCount = 0;
            OwnDeathVoiceSeconds = 0f;
            _lastVoice = -1;
            _voiceDice = null;
            _hitThudClip = null;
            _playerDeathClip = null;
            _regenStartClip = null;
            _healthReplenishedClip = null;
        }

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _health = _soldier != null ? _soldier.Health : GetComponent<Health>();
            EnsureLibs();
            EnsureClips();
        }

        private void OnEnable()
        {
            if (_health == null) return;
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            _health.RegenStarted += OnRegenStarted;
            _health.HealthReplenished += OnHealthReplenished;
            _health.SpawnShieldBlocked += OnShieldBlocked;
        }

        private void OnDisable()
        {
            if (_health == null) return;
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
            _health.RegenStarted -= OnRegenStarted;
            _health.HealthReplenished -= OnHealthReplenished;
            _health.SpawnShieldBlocked -= OnShieldBlocked;
        }

        private void EnsureLibs()
        {
            if (_common == null) _common = LR2CommonSounds.Instance;
            if (_surfaces == null) _surfaces = SurfaceLibrary.Instance;
        }

        /// <summary>21: in the eye view of a spectator the watched soldier is heard like the own one.</summary>
        private bool Heard => LR2Tweaks.On("EyeViewSounds") ? _soldier.IsHeardFirstPerson : _soldier.IsLocalPlayer;
        // for a watched bot the sounds use their own dice: the game's random numbers are not touched
        private float Roll(float a, float b) => _soldier.IsLocalPlayer ? Random.Range(a, b) : Mathf.Lerp(a, b, LR2QolAudio.Next());
        private float _nextShieldAt;

        /// <summary>15: a round that spawn protection stops is heard (a dull plate knock) and seen on the health bar.</summary>
        private void OnShieldBlocked(DamageInfo info)
        {
            if (!LR2Tweaks.On("ShieldCue") || _soldier == null || !_soldier.IsHeardFirstPerson || Time.unscaledTime < _nextShieldAt) return;
            _nextShieldAt = Time.unscaledTime + 0.18f;
            LR2Tweaks.ShieldHitAt = Time.unscaledTime;
            EnsureLibs();
            if (_common != null && _common.hitmarkerArmor != null && _common.hitmarkerArmor.IsValid)
                LR2QolAudio.Play2D(_common.hitmarkerArmor, 0.55f, 0.52f, 0f, 32, AudioCategory.Weapons);
            LR2Tweaks.Log("ShieldCue", "amount=" + info.amount);
        }

        private void OnDamaged(DamageInfo info)
        {
            if (_soldier == null || _health == null || !_health.IsAlive) return;
            if (!Heard) return; // Bots rely on crisp 3D bullet/armor impacts, no fake vocal grunts
            if (Time.unscaledTime < _nextHitAudioAt) return;

            EnsureLibs();
            EnsureClips();

            float severity = Mathf.Clamp01(info.amount / 45f + (1f - _health.Normalized) * 0.35f);
            float thudVol = Mathf.Lerp(0.42f, 0.80f, severity);
            if (HitCueFixEnabled)
            {
                float thudPitch = Mathf.Lerp(0.95f, 1.05f, LR2QolAudio.Next());
                if (info.type == DamageType.Fall)
                {
                    if (_hitThudClip != null)
                        LR2Audio.PlayClip(_hitThudClip, Vector3.zero, thudVol, thudPitch, 1f, 500f, 0f, AudioCategory.Weapons, 16, 0f, null, true);
                    var fl = FoleyLibrary.Instance;
                    if (fl != null && fl.breathLandHard != null && fl.breathLandHard.IsValid)
                        LR2QolAudio.Play2D(fl.breathLandHard, 0.75f, 0.96f, 0f, 24);
                    _nextHitAudioAt = Time.unscaledTime + 0.14f;
                    return;
                }
                if (info.type == DamageType.Environment)
                {
                    if (_hitThudClip != null)
                        LR2Audio.PlayClip(_hitThudClip, Vector3.zero, thudVol * 0.65f, thudPitch, 1f, 500f, 0f, AudioCategory.Weapons, 16, 0f, null, true);
                    _nextHitAudioAt = Time.unscaledTime + 0.14f;
                    return;
                }
                if (_health.LastHitArmorOnly)
                {
                    if (_hitThudClip != null)
                        LR2Audio.PlayClip(_hitThudClip, Vector3.zero, thudVol * 0.85f, thudPitch, 1f, 500f, 0f, AudioCategory.Weapons, 16, 0f, null, true);
                    if (_common != null && _common.hitmarkerArmor != null && _common.hitmarkerArmor.IsValid)
                        LR2QolAudio.Play2D(_common.hitmarkerArmor, Mathf.Lerp(0.45f, 0.72f, severity), 0.80f, 0f, 24, AudioCategory.Weapons);
                    _nextHitAudioAt = Time.unscaledTime + 0.14f;
                    return;
                }
            }
            if (_hitThudClip != null)
            {
                if (!_soldier.IsLocalPlayer) LR2Tweaks.Log("EyeViewSounds", "hit thud " + _soldier.name);
                LR2Audio.PlayClip(_hitThudClip, Vector3.zero, thudVol, Roll(0.95f, 1.05f),
                    1f, 500f, 0f, AudioCategory.Weapons, 16, 0f, null, true);
            }

            if (_surfaces != null && _surfaces.fleshImpact != null && _surfaces.fleshImpact.IsValid)
            {
                AudioClip flesh = _soldier.IsLocalPlayer ? _surfaces.fleshImpact.Pick() : LR2QolAudio.Pick(_surfaces.fleshImpact);
                if (flesh != null)
                {
                    LR2Audio.PlayClip(flesh, Vector3.zero, Mathf.Lerp(0.45f, 0.75f, severity),
                        Roll(0.94f, 1.05f), 1f, 500f, 0f, AudioCategory.Weapons, 24, 0f, null, true);
                }
            }

            _nextHitAudioAt = Time.unscaledTime + 0.14f;
        }

        private void OnRegenStarted()
        {
            if (_soldier == null || _health == null || !Heard || !_health.IsAlive) return;
            if (_health.Normalized >= 0.85f || Time.unscaledTime < _nextRegenSfxAt) return;
            EnsureClips();
            if (_regenStartClip != null)
            {
                LR2Audio.PlayClip(_regenStartClip, Vector3.zero, 0.32f, 1.0f,
                    1f, 500f, 0f, AudioCategory.UI, 32, 0f, null, true);
            }
            _nextRegenSfxAt = Time.unscaledTime + 1.5f;
        }

        private void OnHealthReplenished()
        {
            if (_soldier == null || _health == null || !Heard || !_health.IsAlive) return;
            if (Time.unscaledTime < _nextReplenishSfxAt) return;
            EnsureClips();
            if (_healthReplenishedClip != null)
            {
                LR2Audio.PlayClip(_healthReplenishedClip, Vector3.zero, 0.56f, 1.0f,
                    1f, 500f, 0f, AudioCategory.UI, 20, 0f, null, true);
                HealthReplenishedCount++;
            }
            _nextReplenishSfxAt = Time.unscaledTime + 1.5f;
        }

        private void OnDied(DamageInfo info)
        {
            if (_soldier == null) return;
            if (LR2Execution.IsVictim(_soldier)) return;     // B442: execution plays its own choked breath, blade and fall audio
            EnsureLibs();
            EnsureClips();

            AudioClip voice = DeathVoiceClip(out float voicePitch);
            if (_soldier.IsLocalPlayer)
            {
                // B288: the groan, whole and in the ear. Category Sfx: the voice category is cut above 3.2 kHz (grunts behind a mask)
                OwnDeathVoiceSeconds = 0f;
                if (voice != null && LR2Audio.PlayClip(voice, Vector3.zero, _common.deathGrunt.volume, voicePitch, 1f, 500f, 0f,
                        AudioCategory.Sfx, 0, 0f, null, true) != null)
                    OwnDeathVoiceSeconds = voice.length / voicePitch;
                // Guaranteed tactical local death: crisp fatal punch + deep sub-bass drop + unmuffled 2D bodyFall
                if (_playerDeathClip != null)
                {
                    LR2Audio.PlayClip(_playerDeathClip, Vector3.zero, voice != null ? 0.6f : 0.95f, 1.0f,
                        1f, 500f, 0f, AudioCategory.UI, 0, 0f, null, true);
                }
                if (!(LR2DropAudio.Enabled && _soldier.GetComponent<SoldierRagdoll>() != null) && _common != null && _common.bodyFall != null && _common.bodyFall.IsValid)
                {
                    AudioClip fallClip = _common.bodyFall.Pick();
                    if (fallClip != null)
                    {
                        LR2Audio.PlayClip(fallClip, Vector3.zero, 1.0f, Random.Range(0.95f, 1.03f),
                            1f, 500f, 0f, AudioCategory.Sfx, 16, 0.22f, null, true);
                    }
                }
                DeathAudioCount++;
                return;
            }

            // B288: the same groan from where the soldier falls (full band, so not the masked voice category)
            if (voice != null)
            {
                var set = _common.deathGrunt;
                LR2Audio.PlayClip(voice, transform.position + Vector3.up * 1.2f, set.volume, voicePitch, set.minDistance, set.maxDistance,
                    set.spatialBlend, AudioCategory.Sfx, set.priority);
            }
            // Bot death: crisp 3D flesh impact + 3D concrete body fall
            if (_surfaces != null && _surfaces.fleshImpact != null && _surfaces.fleshImpact.IsValid)
                LR2Audio.PlayAt(_surfaces.fleshImpact, transform.position + Vector3.up * 1.25f, 0.85f);
            if (!(LR2DropAudio.Enabled && _soldier.GetComponent<SoldierRagdoll>() != null) && _common != null && _common.bodyFall != null && _common.bodyFall.IsValid)
                LR2Audio.PlayAt(_common.bodyFall, transform.position, 1.0f, 0.28f);
            DeathAudioCount++;
        }

        /// <summary>B288: a tone version of the death voice, never the last one again, and a pitch of its own (null without a voice).</summary>
        private AudioClip DeathVoiceClip(out float pitch)
        {
            pitch = 1f;
            var set = _common != null ? _common.deathGrunt : null;
            if (set == null || !set.IsValid) return null;
            _voiceDice ??= new System.Random(LR2RunFlags.IsAutomatedRun ? 288 : System.Environment.TickCount);
            int n = set.clips.Length;
            int i = _voiceDice.Next(n);
            if (n > 1 && i == _lastVoice) i = (i + 1 + _voiceDice.Next(n - 1)) % n;
            _lastVoice = i;
            float lo = Mathf.Min(set.pitch.x, set.pitch.y), hi = Mathf.Max(set.pitch.x, set.pitch.y);
            pitch = Mathf.Lerp(lo, hi, (float)_voiceDice.NextDouble());
            return set.clips[i];
        }

        private static void EnsureClips()
        {
            if (_hitThudClip == null) _hitThudClip = CreateHitThudClip();
            if (_playerDeathClip == null) _playerDeathClip = CreatePlayerDeathClip();
            if (_regenStartClip == null) _regenStartClip = CreateRegenStartClip();
            if (_healthReplenishedClip == null) _healthReplenishedClip = CreateHealthReplenishedClip();
        }

        private static AudioClip CreateHitThudClip()
        {
            const int sr = 44100;
            const float dur = 0.12f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(211);
            float lp = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 34f) * Mathf.Clamp01(t * 260f);
                float f = Mathf.Lerp(135f, 44f, Mathf.Clamp01(t * 14f));
                phase += 2f * Mathf.PI * f / sr;
                float thump = Mathf.Sin(phase) * env * 0.78f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 60f) * 0.28f;
                lp += 0.18f * ((thump + noise) - lp);
                data[i] = Mathf.Clamp((float)System.Math.Tanh(lp * 1.4f) * 0.88f, -0.95f, 0.95f);
            }
            var c = AudioClip.Create("LR2_LocalHitThud", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreatePlayerDeathClip()
        {
            const int sr = 44100;
            const float dur = 1.45f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(409);
            float lp = 0f;
            float lpAir = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // Fatal ballistic impact punch at t=0
                float impactEnv = Mathf.Exp(-t * 28f) * Mathf.Clamp01(t * 320f);
                float impact = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 48f, Mathf.Clamp01(t * 16f)) * t) * impactEnv * 0.65f;
                float crackNoise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 45f) * 0.35f;

                // Deep cinematic sub-bass drop (108 Hz -> 32 Hz)
                float subF = Mathf.Lerp(108f, 32f, Mathf.Pow(Mathf.Clamp01(t / 1.05f), 0.55f));
                phase += 2f * Mathf.PI * subF / sr;
                float subEnv = Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 2.15f);
                float sub = (Mathf.Sin(phase) * 0.82f + Mathf.Sin(phase * 1.5f) * 0.14f) * subEnv * 0.72f;

                // Muffled low-pass air wash fading into silence
                float airRaw = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 2.6f) * 0.25f;
                lpAir += 0.045f * (airRaw - lpAir);

                float combined = impact + crackNoise + sub + lpAir;
                lp += 0.24f * (combined - lp);
                float tail = Mathf.Clamp01((dur - t) / 0.22f);
                data[i] = Mathf.Clamp((float)System.Math.Tanh(lp * 1.35f) * 0.90f * tail, -0.96f, 0.96f);
            }
            var c = AudioClip.Create("LR2_PlayerDeathImpact", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateRegenStartClip()
        {
            const int sr = 44100;
            const float dur = 0.40f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(719);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / dur));
                float air = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.22f;
                lp += 0.07f * (air - lp);
                float warmPad = (Mathf.Sin(2f * Mathf.PI * 196f * t) * 0.4f + Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.25f) * 0.35f;
                data[i] = Mathf.Clamp((lp + warmPad) * env * 0.52f, -0.8f, 0.8f);
            }
            var c = AudioClip.Create("LR2_RegenStart", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateHealthReplenishedClip()
        {
            const int sr = 44100;
            const float dur = 0.62f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float lp = 0f;
            // Clean tactile two-note ascending resolve (D5 -> A5 + gentle fifth shimmer)
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float n1 = Mathf.Clamp01(t / 0.014f) * Mathf.Exp(-t * 8.5f);
                float t2 = Mathf.Max(0f, t - 0.11f);
                float n2 = t >= 0.11f ? Mathf.Clamp01(t2 / 0.014f) * Mathf.Exp(-t2 * 5.2f) : 0f;

                float sig1 = (Mathf.Sin(2f * Mathf.PI * 587.33f * t) * 0.72f + Mathf.Sin(2f * Mathf.PI * 1174.66f * t) * 0.18f) * n1;
                float sig2 = (Mathf.Sin(2f * Mathf.PI * 880.00f * t) * 0.70f + Mathf.Sin(2f * Mathf.PI * 1318.51f * t) * 0.20f) * n2;
                float raw = (sig1 * 0.45f + sig2 * 0.58f);
                lp += 0.28f * (raw - lp);
                float tail = Mathf.Clamp01((dur - t) / 0.10f);
                data[i] = Mathf.Clamp(lp * tail * 0.78f, -0.85f, 0.85f);
            }
            var c = AudioClip.Create("LR2_HealthReplenished", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
