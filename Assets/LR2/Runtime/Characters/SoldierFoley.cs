using System.Collections;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Body + weapon foley for every soldier: kit and rifle rattle on each footstep (louder when sprinting), cloth on
    /// crouch/stand, effort breaths on jump / landing / mantle, sprint breathing with recovery afterwards, pain grunts,
    /// trigger-reset clicks after each shot (own gun) and the empty magazine clattering on the ground on empty reloads.
    /// Bots use the same sounds in 3D, so an enemy's gear can be heard around a corner.
    /// </summary>
    public class SoldierFoley : MonoBehaviour
    {
        [SerializeField, Range(0f, 2f)] private float volume = 1f;
        [Tooltip("Seconds of sprinting before heavy breathing starts.")]
        [SerializeField] private float breathAfterSprint = 1.2f;

        private SoldierController _s;
        private SoldierMovement _m;
        private FoleyLibrary _lib;
        private LR2Firearm _gun;
        private SoldierStance _lastStance;
        private float _sprintTime, _breathAt, _recoverUntil;
        private bool _inhale = true;
        private bool _firedSinceRelease;

        private static bool? s_triggerResetFix;
        private static bool TriggerResetFixEnabled => s_triggerResetFix ??= !LR2RunFlags.HasFlag("-lr2NoTriggerResetFix");
        private static bool? s_foleyFix;
        private static bool FoleyFixEnabled => s_foleyFix ??= !LR2RunFlags.HasFlag("-lr2NoFoleyFix");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_triggerResetFix = null;
            s_foleyFix = null;
        }

        private void Start()
        {
            _s = GetComponent<SoldierController>();
            _m = _s != null ? _s.Movement : null;
            _lib = FoleyLibrary.Instance;
            if (_lib == null || _m == null) { enabled = false; return; }
            _m.Footstep += OnStep;
            _m.Jumped += OnJump;
            _m.Landed += OnLand;
            _m.MantleStarted += OnMantle;
            _m.Mantled += OnMantled;
            _m.SlideStarted += OnSlideStart;
            _m.SlideEnded += OnSlideEnd;
            _m.Rolled += OnRoll;
            _s.Respawned += OnRespawn;
            GameEvents.ShotFired += OnShot;
            _lastStance = _m.Stance;
        }

        private void OnDestroy()
        {
            if (_m != null)
            {
                _m.Footstep -= OnStep;
                _m.Jumped -= OnJump;
                _m.Landed -= OnLand;
                _m.MantleStarted -= OnMantle;
                _m.Mantled -= OnMantled;
                _m.SlideStarted -= OnSlideStart;
                _m.SlideEnded -= OnSlideEnd;
                _m.Rolled -= OnRoll;
            }
            if (_s != null) _s.Respawned -= OnRespawn;
            GameEvents.ShotFired -= OnShot;
            if (_gun != null) _gun.ReloadStarted -= OnReload;
        }

        private void OnRespawn(SoldierController _)
        {
            if (!FoleyFixEnabled || _m == null) return;
            _lastStance = _m.Stance;
            _sprintTime = 0f;
            _recoverUntil = 0f;
            _firedSinceRelease = false;
        }

        private float Vol => volume * (_s != null && _s.IsLocalPlayer ? 1f : 0.9f);
        private Vector3 Chest => transform.position + Vector3.up * 1.2f;
        private Vector3 Head => transform.position + Vector3.up * 1.65f;

        private void Play(SoundSet set, Vector3 pos, float scale = 1f, float delay = 0f)
        {
            if (set == null || !set.IsValid) return;
            bool ownSuit = _s != null && _s.IsHeardFirstPerson && !LR2World.Breathable;
            if (ownSuit) LR2Audio.BeginSuitOwn();
            try { LR2Audio.PlayAt(set, pos, Vol * scale, delay); }
            finally { if (ownSuit) LR2Audio.EndSuitOwn(); }
        }

        private void OnStep(float speed)
        {
            // Keep per-step gear rattle subtle (-15 dB range under gunshots) so steps & footsteps stay crisp, not harsh
            bool sprint = _s.IsSprinting;
            float k = Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(speed / 6f)) * 0.28f;
            Play(sprint ? _lib.gearSprint : _lib.gearWalk, Chest, k);
            Play(_lib.weaponRattle, Chest, (sprint ? 0.8f : 0.4f) * 0.26f, 0.03f);
            if (FoleyFixEnabled && _m.Stance == SoldierStance.Prone) LR2QolAudio.PlaySet(_lib.clothWalk, Chest, Vol * 0.6f * 0.26f);
            else if (_m.Stance == SoldierStance.Crouching || Random.value < 0.35f) Play(_lib.clothWalk, Chest, 0.6f * 0.26f);
            if (Random.value < 0.15f) Play(_lib.accent, Chest, 0.5f * 0.25f, 0.06f);
        }

        private void OnJump()
        {
            Play(_lib.breathJump, Head, 0.9f);
            Play(_lib.clothWalk, Chest, 0.8f);
        }

        private void OnLand(float speed)
        {
            if (FoleyFixEnabled)
            {
                if (speed < 2.2f || _m.StepsDown) return;
                bool isHard = speed > 7f;
                LR2QolAudio.PlaySet(isHard ? _lib.breathLandHard : _lib.breathLandSoft, Head, Vol * (isHard ? 1f : 0.6f), 0.05f);
                LR2QolAudio.PlaySet(_lib.weaponLand, Chest, Vol * (Mathf.Clamp01(speed / 8f) + 0.35f));
                int mask = LR2Layers.GroundMask | (1 << LR2Layers.PlayerClip);
                SurfaceType surf = Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var groundHit, 0.9f, mask, QueryTriggerInteraction.Ignore)
                    ? SurfaceDetector.Detect(groundHit.collider)
                    : SurfaceType.Concrete;
                bool softSurf = surf == SurfaceType.Dirt || surf == SurfaceType.Fabric || surf == SurfaceType.Water;
                LR2QolAudio.PlaySet(softSurf ? _lib.landDirt : _lib.landConcrete, transform.position, Vol * (Mathf.Clamp01(speed / 9f) + 0.3f) * 0.5f);
                return;
            }
            bool hard = speed > 7f;
            Play(hard ? _lib.breathLandHard : _lib.breathLandSoft, Head, hard ? 1f : 0.6f, 0.05f);
            Play(_lib.weaponLand, Chest, Mathf.Clamp01(speed / 8f) + 0.35f);
            bool dirt = Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.8f, LR2Layers.EnvironmentMask)
                        && hit.collider is TerrainCollider;
            Play(dirt ? _lib.landDirt : _lib.landConcrete, transform.position, (Mathf.Clamp01(speed / 9f) + 0.3f) * 0.5f);
        }

        private void OnRoll()
        {
            if (!FoleyFixEnabled || _s == null || _s.IsDead) return;
            LR2QolAudio.PlaySet(_lib.clothWalk, Chest, Vol * 0.85f);
            LR2QolAudio.PlaySet(_lib.gearSprint, Chest, Vol * 0.65f, 0.05f);
            LR2QolAudio.PlaySet(_lib.weaponRattle, Chest, Vol * 0.55f, 0.08f);
            LR2QolAudio.PlaySet(_lib.breathMantle, Head, Vol * 0.65f);
        }

        private void OnSlideStart()
        {
            if (!FoleyFixEnabled || _s == null || _s.IsDead) return;
            LR2QolAudio.PlaySet(_lib.clothWalk, Chest, Vol * 0.75f);
            LR2QolAudio.PlaySet(_lib.gearSprint, Chest, Vol * 0.55f);
            LR2QolAudio.PlaySet(_lib.weaponRattle, Chest, Vol * 0.40f, 0.03f);
        }

        private void OnMantle()
        {
            Play(_lib.breathMantle, Head, 1f);
            Play(_lib.mantle, Chest, 1f);
        }

        /// <summary>25: the boots come down on the ledge and the kit settles.</summary>
        private void OnMantled()
        {
            if (!LR2Tweaks.On("MantleSettle") || _s == null || _s.IsDead) return;
            int mask = LR2Layers.GroundMask | (1 << LR2Layers.PlayerClip);
            SurfaceType surf = Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.9f, mask, QueryTriggerInteraction.Ignore)
                ? SurfaceDetector.Detect(hit.collider)
                : SurfaceType.Concrete;
            bool soft = surf == SurfaceType.Dirt || surf == SurfaceType.Fabric || surf == SurfaceType.Water;
            LR2QolAudio.PlaySet(soft ? _lib.landDirt : _lib.landConcrete, transform.position, Vol * 0.32f);
            LR2QolAudio.PlaySet(_lib.gearWalk, Chest, Vol * 0.55f, 0.03f);
            LR2QolAudio.PlaySet(_lib.weaponRattle, Chest, Vol * 0.45f, 0.06f);
            LR2Tweaks.Log("MantleSettle", _s.name + " " + surf);
        }

        // ---- 24: the breaths that are heard are the breaths of the chest and the camera
        private float _lastBreath;

        private bool Passed(float now, float mark)
        {
            const float Turn = 2f * Mathf.PI;
            float moved = Mathf.Repeat(now - _lastBreath, Turn);
            return moved > 0f && moved < Mathf.PI && Mathf.Repeat(mark - _lastBreath, Turn) <= moved;
        }

        private void BreatheWith(LR2Stress stress)
        {
            float phase = stress.Breath;
            bool filling = Passed(phase, Mathf.PI * 1.5f), emptying = Passed(phase, Mathf.PI * 0.5f);
            _lastBreath = phase;
            if (_s.IsSprinting)
            {
                _sprintTime += Time.deltaTime;
                if (_sprintTime <= breathAfterSprint || !(filling || emptying)) return;
                Play(filling ? _lib.breathSprintIn : _lib.breathSprintOut, Head, Mathf.Clamp01(0.5f + stress.Winded * 0.5f));
                LR2Tweaks.Log("BreathSync", (filling ? "in" : "out") + " sprint winded=" + stress.Winded.ToString("F2"));
                return;
            }
            _sprintTime = 0f;
            // a short slide or a vault does not end it: the breaths go on until he has his wind back
            if (filling && stress.Winded > 0.3f)
            {
                Play(_lib.breathRecover, Head, 0.55f * Mathf.Clamp01(stress.Winded * 1.3f));
                LR2Tweaks.Log("BreathSync", "recover winded=" + stress.Winded.ToString("F2"));
            }
        }

        /// <summary>Up out of the slide: the kit settles.</summary>
        private void OnSlideEnd()
        {
            if (!LR2MoveRules.SmoothSlide || _s.IsDead) return;
            Play(_lib.gearWalk, Chest, 0.45f);
            Play(_lib.weaponRattle, Chest, 0.25f, 0.04f);
        }

        /// <summary>
        /// The body knocks into something (LR2Contact): kit and cloth, and for a hard one the thing itself.
        /// </summary>
        /// <param name="k">0..1, how hard.</param>
        /// <param name="struck">what was run into, for its surface; null for a soldier.</param>
        public void Bump(float k, Vector3 point, Collider struck, bool hard)
        {
            if (_lib == null) return;
            Play(k > 0.5f ? _lib.gearSprint : _lib.gearWalk, Chest, 0.35f + 0.5f * k);
            Play(_lib.accent, Chest, 0.3f + 0.5f * k, 0.03f);
            Play(_lib.clothWalk, Chest, 0.4f + 0.4f * k);
            if (k > 0.3f) Play(_lib.weaponRattle, Chest, 0.5f * k, 0.05f);
            if (!hard || struck == null) return;
            var surfaces = SurfaceLibrary.Instance;
            if (surfaces == null) return;
            var fx = surfaces.Get(SurfaceDetector.Detect(struck));
            var set = fx.footstepSound.IsValid ? fx.footstepSound : surfaces.fallback.footstepSound;
            if (set.IsValid) LR2Audio.PlayAt(set, point, 0.5f + 0.5f * k);
        }

        private void OnShot(ShotEvent e)
        {
            if (TriggerResetFixEnabled)
            {
                if (_s == null || e.shooter != _s.Combatant || !_s.IsHeardFirstPerson) return;
                _firedSinceRelease = true;
                return;
            }
            if (_s == null || e.shooter != _s.Combatant || !_s.IsLocalPlayer) return;
            Play(_lib.triggerReset, Chest, 1f, 0.055f); // disconnector click as the trigger resets
        }

        private void OnReload()
        {
            if (_gun == null || _gun.AmmoInMagazine > 0 || LR2.FX.LR2MagDrop.Enabled) return;     // 12-30: the magazine itself makes the sound where it lands
            StartCoroutine(MagDrop(0.75f)); // empty mag hits the ground shortly after the mag-out
        }

        private IEnumerator MagDrop(float delay)
        {
            yield return new WaitForSeconds(delay);
            Vector3 p = transform.position + transform.right * 0.25f + transform.forward * 0.3f;
            Play(_lib.magDrop, p, 1f);
        }

        private void Update()
        {
            if (_s == null || _s.IsDead)
            {
                if (FoleyFixEnabled && _m != null)
                {
                    _lastStance = _m.Stance;
                    _sprintTime = 0f;
                    _recoverUntil = 0f;
                }
                _firedSinceRelease = false;
                return;
            }
            // follow weapon switches for reload events
            var gun = _s.ActiveFirearm;
            if (gun != _gun)
            {
                if (_gun != null) _gun.ReloadStarted -= OnReload;
                _gun = gun;
                if (_gun != null) _gun.ReloadStarted += OnReload;
                _firedSinceRelease = false;
            }
            if (TriggerResetFixEnabled && _firedSinceRelease && (_gun == null || !_gun.TriggerHeld))
            {
                _firedSinceRelease = false;
                if (_gun != null && _s.IsHeardFirstPerson)
                    LR2QolAudio.PlaySet(_lib.triggerReset, _s.AimOrigin, Vol, 0.02f, true, 1f, 0.2f, 48);
            }
            // cloth on stance changes
            var stance = _m.Stance;
            if (stance != _lastStance)
            {
                if (FoleyFixEnabled)
                {
                    bool down = (int)stance > (int)_lastStance;
                    LR2QolAudio.PlaySet(down ? _lib.stanceDown : _lib.stanceUp, Chest, Vol * 0.8f);
                    if (stance == SoldierStance.Prone)
                    {
                        LR2QolAudio.PlaySet(_lib.clothWalk, Chest, Vol * 0.50f, 0.14f);
                        LR2QolAudio.PlaySet(_lib.weaponRattle, Chest, Vol * 0.38f, 0.16f);
                    }
                }
                else
                {
                    Play(stance != SoldierStance.Standing ? _lib.stanceDown : _lib.stanceUp, Chest, 0.8f);
                }
                _lastStance = stance;
            }
            // sprint breathing, then recovery breaths afterwards (LR2Suit owns close-mic breathing on non-breathable worlds)
            if (_s.IsHeardFirstPerson && _s.Suit != null && _s.Suit.SuitActive)
            {
                _sprintTime = 0f;
                return;
            }
            var blown = LR2Stress.Enabled && LR2Tweaks.On("BreathSync") ? _s.Stress : null;
            if (blown != null) BreatheWith(blown);
            else if (_s.IsSprinting)
            {
                _sprintTime += Time.deltaTime;
                if (_sprintTime > breathAfterSprint && Time.time >= _breathAt)
                {
                    Play(_inhale ? _lib.breathSprintIn : _lib.breathSprintOut, Head, Mathf.Clamp01(0.5f + _sprintTime * 0.08f));
                    _breathAt = Time.time + (_inhale ? 0.38f : 0.52f);
                    _inhale = !_inhale;
                }
            }
            else if (_sprintTime > 0f)
            {
                if (_sprintTime > breathAfterSprint) _recoverUntil = Time.time + Mathf.Min(4.5f, _sprintTime * 0.7f);
                _sprintTime = 0f;
            }
            else if (Time.time < _recoverUntil && Time.time >= _breathAt)
            {
                Play(_lib.breathRecover, Head, 0.5f);
                _breathAt = Time.time + Random.Range(0.9f, 1.3f);
            }
        }
    }
}
