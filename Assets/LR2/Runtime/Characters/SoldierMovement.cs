// Based on KINEMATION FPS Animation Framework demo FPSMovement (2025), adapted for LR2:
// input is pushed by SoldierController (human or bot), plus mantling, CoD-style speed modifiers, footsteps and noise.
using System;
using Demo.Scripts.Runtime.Character;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Input;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Characters
{
    [RequireComponent(typeof(CharacterController))]
    public class SoldierMovement : MonoBehaviour
    {
        public delegate bool ActionConditionDelegate();
        public delegate void OnActionCallback();

        [SerializeField] private FPSMovementSettings movementSettings;

        [Header("LR2 Speed Modifiers")]
        [Tooltip("Speed multiplier while aiming down sights.")]
        [SerializeField, Range(0.2f, 1f)] private float adsSpeedMultiplier = 0.58f;
        [Tooltip("Speed multiplier when moving backwards.")]
        [SerializeField, Range(0.4f, 1f)] private float backwardsMultiplier = 0.82f;
        [Tooltip("Global multiplier applied to all gaits (tune overall pace).")]
        [SerializeField, Range(0.5f, 1.5f)] private float paceMultiplier = 1f;

        [Header("Mantle")]
        [SerializeField] private bool enableMantle = true;
        [SerializeField] private float mantleMinHeight = 0.45f;
        [SerializeField] private float mantleMaxHeight = 1.85f;
        [SerializeField] private float mantleReach = 0.85f;
        [SerializeField] private float mantleDuration = 0.42f;

        [Header("Footsteps")]
        [SerializeField] private float strideWalk = 1.12f;
        [SerializeField] private float strideSprint = 1.48f;
        [SerializeField] private float strideCrouch = 0.85f;
        [SerializeField] private float strideProne = 0.65f;
        [SerializeField] private float noiseWalk = 9f;
        [SerializeField] private float noiseSprint = 18f;
        [SerializeField] private float noiseCrouch = 3f;
        [SerializeField] private float noiseProne = 1.5f;

        [Header("Falling")]
        [Tooltip("Landing speed (m/s) above which fall damage starts.")]
        [SerializeField] private float fallDamageSpeed = 13f;
        [SerializeField] private float fallDamagePerMs = 9f;

        public OnActionCallback onStartMoving;
        public OnActionCallback onStopMoving;
        public OnActionCallback onSprintStarted;
        public OnActionCallback onSprintEnded;
        public OnActionCallback onCrouch;
        public OnActionCallback onUncrouch;
        public OnActionCallback onProneStarted;
        public OnActionCallback onProneEnded;
        public OnActionCallback onJump;
        public OnActionCallback onLanded;
        public OnActionCallback onSlideStarted;
        public OnActionCallback onSlideEnded;

        public ActionConditionDelegate _slideActionCondition;
        public ActionConditionDelegate _proneActionCondition;
        public ActionConditionDelegate _sprintActionCondition;

        public event Action Jumped;
        public event Action<float> Landed;
        /// <summary>A landing from a height (LR2MoveRules.Falls): its grade and the metres he came down.</summary>
        public event Action<LandGrade, float> LandedGraded;

        // ---- falls (SPEC_FALLS): graded by the height, not the speed, so it is the same on server and client
        private float _apexY, _groundY, _landedAt = -10f, _tookOffAt, _crouchAskedAt = -10f;
        /// <summary>The grade of the last landing; None again as soon as he leaves the ground.</summary>
        public LandGrade LandGrade { get; private set; }
        /// <summary>Metres from the highest point of the last fall to where it ended.</summary>
        public float LandHeight { get; private set; }
        /// <summary>Landings so far (to tell a new one from the one before).</summary>
        public int LandCount { get; private set; }
        public float LandAge => Now - _landedAt;
        /// <summary>Seconds since he left the ground, 0 on it.</summary>
        public float AirSeconds => State == SoldierMoveState.InAir ? Now - _tookOffAt : 0f;
        private bool HeavyNow => LandGrade == LandGrade.Heavy && LR2MoveRules.Falls;
        /// <summary>In the pose of a heavy landing.</summary>
        public bool HeavyLanding => HeavyNow && LandAge < LR2FallCurves.Length(LandGrade, LandHeight);
        /// <summary>A heavy landing, roll, or blast knockdown/stumble has his hands: no sprint, fire, reload, knife or grenade.</summary>
        public bool GunBusy => State == SoldierMoveState.Rolling || HeavyNow && LandAge < LR2FallCurves.GunBusy(LandHeight) || Now < _blastBusyUntil;
        /// <summary>No sight: as <see cref="GunBusy"/>, but a roll gives it back before it is over.</summary>
        public bool SightBusy => State == SoldierMoveState.Rolling ? _rollT < LR2FallCurves.RollSightAt : (HeavyNow && LandAge < LR2FallCurves.GunBusy(LandHeight) || Now < _blastBusyUntil);
        /// <summary>B442: true while knocked down or stumbled by a blast shockwave.</summary>
        public bool IsBlastDazed => Now < _blastKnockUntil || Now < _blastStumbleUntil;

        // B440: shockwave knockdown/stumble state
        private float _blastKnockUntil, _blastStumbleUntil, _blastBusyUntil;
        private Vector3 _blastShoveVel;

        /// <summary>B440: Knocks down or stumbles a surviving soldier when a great explosion's shock front arrives.</summary>
        public void ApplyBlastKnock(Vector3 awayDir, bool knockdown, float strength)
        {
            if (!_initialized) return;
            StopSprint();
            awayDir.y = 0f;
            if (awayDir.sqrMagnitude < 1e-4f) awayDir = -transform.forward;
            else awayDir.Normalize();
            float k = Mathf.Clamp(strength, 0.4f, 1.3f);
            if (knockdown)
            {
                if (Stance == SoldierStance.Standing) Crouch();
                _blastKnockUntil = Mathf.Max(_blastKnockUntil, Now + 1.15f);
                _blastBusyUntil = Mathf.Max(_blastBusyUntil, Now + 0.85f);
                _blastShoveVel = awayDir * (5.2f * k);
            }
            else
            {
                _blastStumbleUntil = Mathf.Max(_blastStumbleUntil, Now + 0.65f);
                _blastBusyUntil = Mathf.Max(_blastBusyUntil, Now + 0.35f);
                _blastShoveVel = awayDir * (2.4f * k);
            }
        }

        // ---- the roll (SPEC_FALLS 6): its clock counts movement steps, so server and client have the same one
        private bool _rolling;
        private float _rollT, _rollSpeed;
        private Vector3 _rollDir;
        /// <summary>Seconds into the roll; keeps its last value after it.</summary>
        public float RollAge => _rollT;
        /// <summary>He goes into a roll (a running reload is over with it).</summary>
        public event Action Rolled;
        private bool _crouchKeyHeld;
        private Vector3 _landWay;                   // velocity over the ground at the last touch-down
        /// <summary>The crouch key: a press, or the moment the hold key goes down, asks for a roll at a landing. A key that was held
        /// all the way down does not.</summary>
        public void NoteCrouch(bool pressed, bool held)
        {
            if (pressed || held && !_crouchKeyHeld) _crouchAskedAt = Now;
            _crouchKeyHeld = held;
        }
        public float CrouchAskedAgo => Now - _crouchAskedAt;
        public event Action SlideStarted;
        /// <summary>Raised when a slide is over.</summary>
        public event Action SlideEnded;
        /// <summary>True in the last part of a slide, while the soldier is coming up: the legs may come in.</summary>
        public bool SlideRising => SmoothSliding && Now - _slideStartedAt >= SlideSeconds - SlideRiseSeconds;
        /// <summary>In a slide of the smooth kind (LR2MoveRules.SmoothSlide when it began).</summary>
        public bool SmoothSliding => State == SoldierMoveState.Sliding && _slideSmooth;
        /// <summary>A slide that ends now ends standing: the hold key is up and there is headroom.</summary>
        public bool SlideStandsUp => !CrouchHeld && CanUnCrouch();
        /// <summary>He was stopped by something he pushes against (LR2MoveRules.Blocked): the normal out of it and the speed into it,
        /// once for each time he is stopped.</summary>
        public event Action<Vector3, float> Bumped;
        public event Action MantleStarted;
        /// <summary>The climb over a ledge is done: he stands on top.</summary>
        public event Action Mantled;
        /// <summary>Raised on every footfall with the planar speed (foley, AI hearing).</summary>
        public event Action<float> Footstep;

        public SoldierMoveState State { get; private set; }
        public SoldierStance Stance { get; private set; }
        public Vector2 AnimatorVelocity { get; private set; }
        public Vector3 MoveVector { get; private set; }
        public Vector3 Velocity => DriveMode != Drive.Frame ? _netVelocity : _controller != null && _controller.enabled ? _controller.velocity : _velocity;
        public bool IsGrounded => DriveMode == Drive.External ? State != SoldierMoveState.InAir : _controller != null && _controller.isGrounded;
        public float Speed => new Vector3(_velocity.x, 0f, _velocity.z).magnitude;
        public float SpeedMultiplier { get; set; } = 1f;
        public bool IsAimingSlowdown { get; set; }
        public bool IsMoving => _inputDirection.sqrMagnitude > 0.01f;
        public FPSMovementSettings Settings => movementSettings;

        private CharacterController _controller;
        private UserInputController _inputController;
        private Animator _animator;
        private Combatant _combatant;
        private Health _health;

        private Vector2 _inputDirection;
        private bool _sprintRequested;
        private SoldierMoveState _cachedState;
        private Vector3 _velocity;
        private float _originalHeight;
        private Vector3 _originalCenter;
        private GaitSettings _desiredGait;
        private GaitSettings _cachedGait;
        private float _slideProgress;
        private Vector3 _slideVector;
        // B90 (user 00:13): hold-to-crouch and double-tap slide
        private bool _crouchFromHold, _standWhenClear;
        private float _lastSprintTime = -10f;
        /// <summary>True while the crouch-hold key (X) is down.</summary>
        public bool CrouchHeld { get; private set; }
        private float _gaitProgress;
        private bool _wasMoving;
        private float _strideAccum;
        private float _airborneTime;
        private float _lastFallSpeed;
        private bool _initialized;

        // 12-22 (LR2Anim.StateFlow): a small step down is not a fall. Half of the times the player left the ground in a sprint he was in the
        // air for less than 0.19 s, and each time the run ended, the gun came up, the pose of a fall played, he stood for one frame and ran
        // on. The state of the soldier (what he may do, the log) is as before; only his body goes on as on the ground for this long.
        private const float StepDownSeconds = 0.30f;
        private const float StopCountsAfter = 0.10f;    // half of the player's stops are gaps under 0.1 s between two keys: no stop
        public const float SprintInTau = 0.050f;
        private bool _stepDown, _ranOff;
        private float _airSince, _stillSince = -1f, _sprintBlendSpeed;
        private LR2Glide _walkSize, _walkWay;           // the walk as the body shows it: how much, and which way (degrees, 0 = ahead, plus = right)
        private float _walkGoal;
        private Vector2 _walkInput;                     // the walk as it was before; the sway of the gun still goes by it
        /// <summary>Time constant (s) in which the run leaves the body; SoldierController makes it shorter for a soldier who wants to fight.</summary>
        public float SprintOutTau { get; set; } = 0.045f;
        /// <summary>He went over an edge a moment ago and his body goes on as on the ground (never in a jump or a longer fall). Still true in the
        /// frame in which he lands.</summary>
        public bool StepsDown => _stepDown;
        /// <summary>The sprint as the body shows it: the state, and a step down in the middle of it.</summary>
        public bool BodySprint => State == SoldierMoveState.Sprinting ||
                                  (_stepDown && _ranOff && (_sprintRequested || DriveMode == Drive.External) && _inputDirection.y > 0.35f);

        // B354 follow-on: the smooth slide. Even brake from the peak to the speed it keeps; all of it counted in movement steps, so
        // the server and the predicting client get the same curve.
        public const float SlideSeconds = 0.81f;           // the slide clip leaves by itself at this time
        public const float SlideRiseSeconds = 0.18f;       // coming up starts so long before the end, still moving
        private const float SlideExitSpeed = 2.8f, SlideTurnDegrees = 25f, SlideExitSeconds = 0.25f, SlideExitSmoothing = 6f;
        private bool _slideSmooth;
        private float _slideT, _slideFrom = -1f, _slideEntry, _slidePeak, _slideRamp, _slideBrake, _slideSpeed, _slideMoved;
        private float _sprintSpeed, _slideExitUntil;

        // B354 follow-on: a soldier who is stopped by something does not go on running on the spot (LR2MoveRules.Blocked)
        private const float BlockedAfter = 0.08f, BlockedSprintAfter = 0.15f, BlockedSprintSpeed = 2f, BlockedSprintRecover = 2.4f;
        private const float BlockedForgets = 0.05f, ObstacleGone = 0.15f;    // a step without a touch is not yet the end of it
        private Vector3 _hitA, _hitB;                       // level normals of what the last move ran into
        private int _hits;
        private float _commanded, _movedSpeed, _blockedFor, _freeFor, _sprintStuck;
        private bool _sprintBlocked, _blocked, _grounded;

        // Mantle
        private Vector3 _mantleStart, _mantleEnd;
        private float _mantleT;

        private static readonly int InAirHash = Animator.StringToHash("InAir");
        private static readonly int JumpLoopHash = Animator.StringToHash("JumpLoop");
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int VelocityHash = Animator.StringToHash("Velocity");
        private static readonly int MovingHash = Animator.StringToHash("Moving");
        private static readonly int CrouchingHash = Animator.StringToHash("Crouching");
        private static readonly int ProningHash = Animator.StringToHash("Proning");
        private static readonly int SprintingHash = Animator.StringToHash("Sprinting");
        private static readonly int LocoSpeedHash = Animator.StringToHash("LocoSpeed");

        // Animation cadence: walkAnimReferenceSpeed (2.25) was replaced by stride matching below (11-18 04:25).
        [Header("Stride matching (B23/B50: feet must not skate)")]
        [Tooltip("Largest share of the sprint stride blended into standing walk at full walk speed (a jog). Pose checks at 3.5 m/s: 0.20 -> 1.92 m/s foot slide (C7), 0.35 -> 0.69 m/s (C8); playback is capped at 1.5x, so zero slide needs ~0.55.")]
        [SerializeField, Range(0f, 0.6f)] private float walkSprintBlendMax = 0.56f;
        // B354: ground speed of the feet at playback 1, from the foot curves of the clips (they share one step rhythm now, so a
        // blend covers the blend of their speeds). The table of before was measured on clips that beat against each other.
        private const float StrideForward = 2.11f, StrideSprint = 4.63f, StrideSide = 2.77f, StrideBack = 2.11f;

        private float WalkStrideAt(float blend)
        {
            float ahead = AnimatorVelocity.y >= 0f ? Mathf.Lerp(StrideForward, StrideSprint, Mathf.Clamp01(blend)) : StrideBack;
            float x = AnimatorVelocity.x * AnimatorVelocity.x, y = AnimatorVelocity.y * AnimatorVelocity.y;
            return x + y < 1e-4f ? ahead : (ahead * y + StrideSide * x) / (x + y);
        }
        // the crouched clips cover 1.07 m/s; faster than 1.5 times they look rushed, so a little sliding is left at 2 m/s
        private const float StrideCrouch = 1.33f;
        [SerializeField] private float proneAnimReferenceSpeed = 0.8f;
        private float _locoSpeed = 1f;
        private float _proneTransitionUntil;
        private Transform _leftFoot, _rightFoot;
        private bool _lFootLifted, _rFootLifted;
        private float _footGroundY = 0.14f;
        private float _lastStepAt = -10f;
        private SoldierController _soldier;
        private int _plantsHeard;

        // ------------------------------------------------------------------ B320: network drive modes
        /// <summary>
        /// Who moves this soldier. Frame: Unity's update with the frame time (single player, bots, a client's own predicted
        /// soldier). Commands: the server steps a remote player once for each command, with the command's own duration.
        /// External: the soldier is placed from network snapshots and only the animation and the footsteps run here.
        /// </summary>
        public enum Drive { Frame, Commands, External }
        public Drive DriveMode { get; private set; }
        /// <summary>Commands mode: called once in each frame; it calls <see cref="StepCommand"/> for every command to spend.</summary>
        public Action<SoldierMovement> CommandStepper;

        private float _stepDt = -1f, _ownTime;
        private bool _ownClock;
        private Vector3 _netVelocity;
        private float Dt => _stepDt >= 0f ? _stepDt : Time.deltaTime;
        private float Now => _ownClock ? _ownTime : Time.time;

        public void SetDrive(Drive mode)
        {
            if (mode == DriveMode) return;
            // timers that were stamped on the other clock would be far off
            DriveMode = mode;
            if (mode == Drive.Commands)
            {
                if (!_ownClock) { _ownClock = true; _ownTime = Time.time; }
            }
            else if (_ownClock)
            {
                float d = Time.time - _ownTime;
                _proneTransitionUntil += d; _lastSprintTime += d; _landedAt += d; _tookOffAt += d; _crouchAskedAt += d; _slideStartedAt += d; _lastStepAt += d; _airSince += d; _slideExitUntil += d;
                _stillSince = -1f;
                _ownClock = false;
            }
            if (_controller != null && State != SoldierMoveState.Mantling) _controller.enabled = mode != Drive.External;
            if (mode == Drive.External) _netVelocity = _velocity;
        }

        /// <summary>Commands mode: one whole step of movement with the duration and the move input of one command.</summary>
        public void StepCommand(Vector2 move, bool sprint, float seconds)
        {
            if (!_initialized) return;
            _stepDt = Mathf.Clamp(seconds, 0.001f, 0.1f);
            _inputDirection = Vector2.ClampMagnitude(move, 1f);
            SetSprintRequested(sprint);
            Vector3 before = transform.position;
            Simulate();
            LateSimulate();
            _netVelocity = (transform.position - before) / _stepDt;
            if (_combatant != null) _combatant.Velocity = _netVelocity;
            _ownTime += _stepDt;
            _stepDt = -1f;
        }

        /// <summary>External mode: the state from the network. Stance and state changes play the same animation hooks
        /// as real movement.</summary>
        public void SetExternalState(Vector3 velocity, SoldierMoveState state, SoldierStance stance, Vector2 localMove)
        {
            _netVelocity = velocity;
            _velocity = velocity;
            _inputDirection = Vector2.ClampMagnitude(localMove, 1f);
            _extState = state;
            _extStance = stance;
        }

        private SoldierMoveState _extState;
        private SoldierStance _extStance;
        private float _externalY;

        private float Gravity => LR2World.ScaleSoldierGravity(movementSettings != null ? movementSettings.gravity : 17f);

        private float _jumpFromY;

        private void TakeOff(float from)
        {
            _jumpFromY = from;
            _apexY = from;
            _tookOffAt = Now;
            LandGrade = LandGrade.None;
        }

        private void GradeLanding(float drop)
        {
            float effDrop = drop * LR2World.GravityScale;
            LandHeight = effDrop;
            LandGrade = LR2MoveRules.Falls ? LR2FallCurves.Grade(effDrop) : LandGrade.None;
            _landedAt = Now;
            LandCount++;
        }

        /// <summary>In the air and coming down: how long until the ground and how far he will have fallen there.</summary>
        public bool LandingAhead(out float seconds, out float drop)
        {
            seconds = drop = 0f;
            if (State != SoldierMoveState.InAir) return false;
            Vector3 v = Velocity, feet = transform.position;
            if (v.y > 0f) return false;
            Vector3 way = v.sqrMagnitude > 1f ? v.normalized : Vector3.down;
            if (!Physics.SphereCast(feet + Vector3.up * 0.45f, 0.2f, way, out var hit, 8.45f, GroundMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore)) return false;
            drop = (_apexY - hit.point.y) * LR2World.GravityScale;
            float below = Mathf.Max(0f, feet.y - hit.point.y), down = -v.y;
            seconds = (-down + Mathf.Sqrt(down * down + 2f * Gravity * below)) / Gravity;
            return true;
        }

        /// <summary>In the air: fast enough over the ground and forward enough for a roll. A crouch pressed for him without that would only
        /// change his stance, on the server and not here if the server's copy lands a command earlier.</summary>
        public bool RunsTheWayHeLooks
        {
            get
            {
                Vector3 way = Velocity, look = transform.forward;
                way.y = look.y = 0f;
                return way.magnitude >= LR2FallCurves.RollSpeed && Vector3.Angle(way, look) <= LR2FallCurves.RollAngle;
            }
        }

        /// <summary>A crouch at a touch-down from high enough, running the way he looks, is a roll.</summary>
        private bool RollFits()
        {
            if (!LR2MoveRules.Falls || Stance == SoldierStance.Prone || LandHeight < LR2FallCurves.RollFrom || !LR2FallData.Ready) return false;
            Vector3 way = _landWay, look = transform.forward;      // taken once: a heavy landing brakes him before a late key
            look.y = 0f;
            return way.magnitude >= LR2FallCurves.RollSpeed && Vector3.Angle(way, look) <= LR2FallCurves.RollAngle;
        }

        /// <summary>The crouch came just after the touch-down: still a roll.</summary>
        private bool TryLateRoll()
        {
            if (_rolling || DriveMode == Drive.External || LandAge > LR2FallCurves.RollLate || Now < _proneTransitionUntil) return false;
            if (State is not (SoldierMoveState.Idle or SoldierMoveState.Walking or SoldierMoveState.Sprinting) || !RollFits()) return false;
            StartRoll(0f);
            return true;
        }

        /// <summary>A server that spends the landing and the crouch just after it in one frame: the key came before the first of the two was
        /// stepped and did nothing, while the client rolled.</summary>
        public void RollIfJustAsked()
        {
            if (CrouchAskedAgo <= 0f) TryLateRoll();
        }

        /// <summary>A client's own soldier: the server rolls and this one does not, a moment after his landing.</summary>
        public void CatchUpRoll()
        {
            if (_rolling || DriveMode != Drive.Frame || LandAge >= 0.5f || !LR2MoveRules.Falls || Stance == SoldierStance.Prone) return;
            if (State is not (SoldierMoveState.Idle or SoldierMoveState.Walking or SoldierMoveState.Sprinting)) return;
            StartRoll(LandAge);
        }

        private void StartRoll(float age)
        {
            Vector3 way = _landWay;
            LandGrade = LandGrade.None;            // the roll takes the landing: no slow-down, no other pose
            float speed = way.magnitude;
            _rollDir = speed > 0.1f ? way / speed : transform.forward;
            _rollSpeed = Mathf.Min(speed, Gait(GaitKind.Sprint).velocity * SpeedScale());
            _velocity = _rollDir * _rollSpeed;
            _rollT = age;
            _rolling = true;
            _stepDown = false;
            State = SoldierMoveState.Rolling;
            SetCapsuleHeight(CrouchedHeight);      // the stance stays: the pose is the roll's, not the crouch of the Animator
            LeaveAirPose();
            Rolled?.Invoke();
        }

        /// <summary>The capsule back to what the stance says, however the roll ended.</summary>
        private void EndRollShape()
        {
            if (!_rolling) return;
            _rolling = false;
            if (Stance != SoldierStance.Standing) return;
            if (CanUnCrouch()) SetCapsuleHeight(_originalHeight);
            else
            {
                Crouch();                           // under something low: up again as soon as there is room
                _standWhenClear = true;
            }
        }

        /// <summary>The end of its time: into a slide, a crouch, the run or the walk.</summary>
        private void LeaveRoll()
        {
            bool held = CrouchHeld, ahead = _inputDirection.y > 0.35f;
            State = IsMoving ? SoldierMoveState.Walking : SoldierMoveState.Idle;
            EndRollShape();
            _gaitProgress = 10f;
            if (held)
            {
                _crouchFromHold = true;
                if (ahead && _rollSpeed >= 5f && LR2MoveRules.SmoothSlide && RequestSlideFrom(_rollSpeed)) return;
                if (Stance == SoldierStance.Standing) Crouch();
                _desiredGait = _cachedGait = Gait(GaitKind.Crouch);
            }
            else if (Stance == SoldierStance.Standing) _desiredGait = _cachedGait = Gait(IsMoving ? GaitKind.Walk : GaitKind.Idle);
        }

        private void UpdateRoll()
        {
            _velocity = _rollDir * _rollSpeed;
            bool slope = SlopeBelow(out var hit);
            float down = slope ? hit.normal.x * _rollDir.x + hit.normal.z * _rollDir.z : 0f;
            Vector3 desired = _velocity;
            desired.y = DownPush(slope, down, _rollSpeed);
            MoveVector = desired;
            _commanded = _rollSpeed;
            _rollT += Dt;
        }

        private void ExternalUpdate()
        {
            if (_extStance != Stance && _extState != SoldierMoveState.Sliding && State != SoldierMoveState.Sliding)
            {
                if (_extStance == SoldierStance.Prone) EnterProne();
                else if (Stance == SoldierStance.Prone) ExitProne(_extStance == SoldierStance.Crouching);
                else if (_extStance == SoldierStance.Crouching) Crouch();
                else UnCrouch();
            }
            float y = transform.position.y;
            if (Mathf.Abs(y - _externalY) > 1.5f) _groundY = _apexY = y;      // placed somewhere else (a new life)
            _externalY = y;
            if (_extState != State)
            {
                if (_extState == SoldierMoveState.InAir) TakeOff(Mathf.Max(_groundY, y));
                if (_extState == SoldierMoveState.InAir && !StepOff(_netVelocity.y)) Jumped?.Invoke();
                if (_extState == SoldierMoveState.Mantling) { MantleStarted?.Invoke(); onJump?.Invoke(); }
                bool fell = State == SoldierMoveState.InAir, climbed = State == SoldierMoveState.Mantling;
                State = _extState;
                if (State == SoldierMoveState.Rolling)
                {
                    _rollT = 0f;
                    _rolling = true;
                    SetCapsuleHeight(CrouchedHeight);
                }
                else EndRollShape();
                bool down = State != SoldierMoveState.InAir && State != SoldierMoveState.Mantling;
                if (fell && down) GradeLanding(Mathf.Max(0f, _apexY - y));      // before the hooks of the state ask for the grade
                if (State == SoldierMoveState.Rolling) { LandGrade = LandGrade.None; LeaveAirPose(); }
                if (_cachedState != State) OnMovementStateChanged();
                if (fell && down)
                {
                    // the body of another PC's soldier takes its landing too: the speed comes from the height he fell
                    Landed?.Invoke(Mathf.Sqrt(2f * Gravity * LandHeight));
                    if (LandGrade != LandGrade.None)
                    {
                        LeaveAirPose();
                        LandedGraded?.Invoke(LandGrade, LandHeight);
                    }
                }
                else if (climbed && down) { Landed?.Invoke(0f); Mantled?.Invoke(); }
            }
            if (State == SoldierMoveState.Rolling) _rollT += Time.deltaTime;
            if (State == SoldierMoveState.InAir) _apexY = Mathf.Max(_apexY, y);
            else if (State != SoldierMoveState.Mantling) _groundY = y;
            if (_stepDown && State != SoldierMoveState.InAir) _stepDown = false;
            else if (_stepDown && (_netVelocity.y > 1f || Now - _airSince > StepDownSeconds))
            {
                _stepDown = false;      // a jump whose speed came in a later packet, or a fall deeper than a step
                if (_netVelocity.y > 1f) { Jumped?.Invoke(); onJump?.Invoke(); }
                else FallPose();
            }
            if (State != SoldierMoveState.Sliding && State != SoldierMoveState.Mantling && State != SoldierMoveState.InAir)
            {
                if (Stance == SoldierStance.Prone) _desiredGait = Gait(GaitKind.Prone);
                else if (Stance == SoldierStance.Crouching) _desiredGait = Gait(GaitKind.Crouch);
            }
            bool moving = MovesOn();
            if (_wasMoving != moving)
            {
                if (moving) onStartMoving?.Invoke();
                else onStopMoving?.Invoke();
            }
            _wasMoving = moving;
            MoveVector = _netVelocity;
            UpdateAnimatorParams();
            UpdateFootsteps();
            if (_combatant != null) _combatant.Velocity = _netVelocity;
            _cachedState = State;
        }

        /// <summary>Moves the soldier by a correction from the server without touching velocity, state or look. The move
        /// collides with the world, so a correction cannot push the soldier into a wall.</summary>
        public void ShiftPosition(Vector3 delta)
        {
            CorrectedFrame = Time.frameCount;
            _apexY += delta.y; _groundY += delta.y;
            if (State == SoldierMoveState.Mantling)
            {
                _mantleStart += delta; _mantleEnd += delta;
                transform.position += delta;
                return;
            }
            if (_controller != null && _controller.enabled) _controller.Move(delta);
            else transform.position += delta;
        }

        /// <summary>Places the soldier exactly and keeps velocity, state and stance (a large correction from the server).</summary>
        public void PlaceKeepingState(Vector3 position, Vector3 velocity)
        {
            CorrectedFrame = Time.frameCount;
            bool was = _controller != null && _controller.enabled;
            if (was) _controller.enabled = false;
            _apexY += position.y - transform.position.y; _groundY += position.y - transform.position.y;
            transform.position = position;
            if (was) _controller.enabled = true;
            _velocity = velocity;
            if (State == SoldierMoveState.Mantling) { State = SoldierMoveState.Idle; if (_controller != null) _controller.enabled = DriveMode != Drive.External; }
        }

        /// <summary>The last frame in which the server moved him: the jump of speed in it is no knock.</summary>
        public int CorrectedFrame { get; private set; } = -1;

        /// <summary>The planar velocity the simulation holds (the input to the next step).</summary>
        public Vector3 SimVelocity => _velocity;

        // ------------------------------------------------------------------ API used by SoldierController
        public void SetMoveInput(Vector2 move) => _inputDirection = Vector2.ClampMagnitude(move, 1f);

        public void SetSprintRequested(bool sprint)
        {
            _sprintRequested = sprint;
            if (!sprint) _sprintBlocked = false;
            if (State is SoldierMoveState.InAir or SoldierMoveState.Sliding or SoldierMoveState.Mantling or SoldierMoveState.Rolling) return;

            bool canSprint = sprint && CanSprint() && _inputDirection.y > 0.35f;
            if (canSprint && State != SoldierMoveState.Sprinting) State = SoldierMoveState.Sprinting;
            else if (!canSprint && State == SoldierMoveState.Sprinting) State = SoldierMoveState.Walking;
        }

        public void StopSprint()
        {
            _sprintRequested = false;
            if (State == SoldierMoveState.Sprinting) State = SoldierMoveState.Walking;
        }

        public bool RequestJump()
        {
            if (Now < _proneTransitionUntil) return false;
            if (State is SoldierMoveState.Mantling or SoldierMoveState.Sliding) return false;
            if (State == SoldierMoveState.Rolling)
            {
                if (_rollT < LR2FallCurves.RollJumpAt || !CanUnCrouch()) return false;
                State = SoldierMoveState.Idle;
                EndRollShape();
            }
            if (HeavyNow && LandAge < LR2FallCurves.JumpAfter) return false;
            if (Stance == SoldierStance.Prone)
            {
                if (CanUnCrouch()) ExitProne(false);
                return false;
            }
            if (enableMantle && TryStartMantle()) return true;
            if (State == SoldierMoveState.InAir) return false;
            if (Stance == SoldierStance.Crouching)
            {
                if (CanUnCrouch()) UnCrouch();
                return false;
            }

            State = SoldierMoveState.InAir;
            _stepDown = false;
            _velocity.y = LR2World.ScaleJumpVelocity(movementSettings != null ? movementSettings.jumpHeight : 5.5f);
            TakeOff(transform.position.y);
            Jumped?.Invoke();
            return true;
        }

        /// <summary>Crouch toggle; while sprinting this becomes a slide (CoD style). From prone, transitions cleanly to crouch.</summary>
        public void RequestCrouchToggle()
        {
            if (Now < _proneTransitionUntil) return;
            if (TryLateRoll()) return;
            if (State == SoldierMoveState.Sprinting && CanSlide())
            {
                _slideProgress = 0f;
                _slideSmooth = false;
                State = SoldierMoveState.Sliding;
                return;
            }

            if (State is not (SoldierMoveState.Idle or SoldierMoveState.Walking)) return;

            if (Stance == SoldierStance.Prone)
            {
                if (HasHeadroom(CrouchedHeight)) ExitProne(true);   // B215: not under something lower than a crouch
                return;
            }

            if (Stance == SoldierStance.Standing)
            {
                Crouch();
                _desiredGait = Gait(GaitKind.Crouch);
                return;
            }

            if (!CanUnCrouch()) return;
            UnCrouch();
            _desiredGait = Gait(GaitKind.Walk);
        }

        /// <summary>Toggles prone stance (from standing or crouching). Cannot prone mid-air.</summary>
        public void RequestProneToggle()
        {
            if (Now < _proneTransitionUntil) return;
            if (State is SoldierMoveState.InAir or SoldierMoveState.Mantling or SoldierMoveState.Sliding or SoldierMoveState.Rolling) return;
            if (_proneActionCondition != null && !_proneActionCondition.Invoke()) return;

            if (Stance == SoldierStance.Prone)
            {
                if (CanUnCrouch()) ExitProne(false);
                return;
            }
            EnterProne();
        }

        /// <summary>B90: crouch while the hold key is down, stand again on release (once there is headroom).</summary>
        public void SetCrouchHeld(bool held)
        {
            if (held == CrouchHeld) return;
            CrouchHeld = held;
            if (held)
            {
                _standWhenClear = false;
                if (TryLateRoll()) { _crouchFromHold = true; return; }
                if (State is SoldierMoveState.InAir or SoldierMoveState.Mantling or SoldierMoveState.Sliding or SoldierMoveState.Rolling) { _crouchFromHold = true; return; }
                if (Stance == SoldierStance.Prone)
                {
                    if (Now >= _proneTransitionUntil && HasHeadroom(CrouchedHeight)) ExitProne(true);
                    _crouchFromHold = Stance == SoldierStance.Crouching;
                    return;
                }
                if (Stance == SoldierStance.Standing)
                {
                    if (State == SoldierMoveState.Sprinting) StopSprint();
                    Crouch();
                    _desiredGait = Gait(GaitKind.Crouch);
                    _crouchFromHold = true;
                }
                return;
            }
            if (!_crouchFromHold) return;
            _crouchFromHold = false;
            if (State == SoldierMoveState.Sliding) return; // the slide stands up by itself when it ends
            if (Stance != SoldierStance.Crouching) return;
            if (CanUnCrouch())
            {
                UnCrouch();
                _desiredGait = IsMoving ? Gait(GaitKind.Walk) : Gait(GaitKind.Idle);
            }
            else _standWhenClear = true; // under a low ceiling: stand as soon as there is room
        }

        /// <summary>
        /// B90: slide on a double tap of the crouch-hold key. Allowed while sprinting or within 0.45 s of a sprint (the first
        /// tap already crouched and slowed the player), moving forward, standing or crouched, on the ground.
        /// </summary>
        public bool RequestSlide()
        {
            if (Now < _proneTransitionUntil) return false;
            if (State is SoldierMoveState.InAir or SoldierMoveState.Mantling or SoldierMoveState.Sliding or SoldierMoveState.Rolling || GunBusy) return false;
            if (Stance == SoldierStance.Prone || _inputDirection.y <= 0.35f) return false;
            bool recentSprint = State == SoldierMoveState.Sprinting || Now - _lastSprintTime <= 0.45f;
            if (!recentSprint) return false;
            if (_slideActionCondition != null && !_slideActionCondition.Invoke()) return false;
            _slideProgress = 0f;
            _slideSmooth = false;
            State = SoldierMoveState.Sliding;
            return true;
        }

        /// <summary>A slide at this speed with no boost, without a sprint before it (out of a roll).</summary>
        public bool RequestSlideFrom(float speed)
        {
            if (Now < _proneTransitionUntil) return false;
            if (State is SoldierMoveState.InAir or SoldierMoveState.Mantling or SoldierMoveState.Sliding or SoldierMoveState.Rolling) return false;
            if (Stance == SoldierStance.Prone) return false;
            if (_slideActionCondition != null && !_slideActionCondition.Invoke()) return false;
            _slideFrom = speed;
            _slideProgress = 0f;
            _slideSmooth = false;
            State = SoldierMoveState.Sliding;
            return true;
        }

        public void ForceStand()
        {
            if (Stance == SoldierStance.Prone && CanUnCrouch()) ExitProne(false);
            else if (Stance == SoldierStance.Crouching && CanUnCrouch()) UnCrouch();
        }

        public void Teleport(Vector3 position)
        {
            bool wasEnabled = _controller.enabled;
            _controller.enabled = false;
            transform.position = position;
            _controller.enabled = wasEnabled;
            ResetState();
        }

        public void ResetState()
        {
            // D56: a death/teleport/respawn ends a sprint without a state change, so OnMovementStateChanged never fired the
            // sprint-end hooks: the next life kept Kinemation's sprint look/stabilisation weights (C17: look 0.80, stab 0.78
            // for the whole next life after dying mid-sprint) and the Animator kept the sprint blend.
            bool wasSprinting = _cachedState == SoldierMoveState.Sprinting || State == SoldierMoveState.Sprinting;
            _velocity = Vector3.zero;
            MoveVector = Vector3.zero;
            _inputDirection = Vector2.zero;
            // 11-27: dying on the move left this true, so the first frame of the next life fired onStopMoving and the
            // stop lurch replaced the equip motion (the gun swung 58 deg off the aim line right after respawn).
            _wasMoving = false;
            _stepDown = false;
            _stillSince = -1f;
            _sprintRequested = false;
            _airborneTime = 0f;
            _proneTransitionUntil = 0f;
            CrouchHeld = _crouchFromHold = _standWhenClear = false; // B90
            _lastSprintTime = -10f;
            _sprintSpeed = _slideExitUntil = _blockedFor = _freeFor = _sprintStuck = _slideSpeed = 0f;
            _slideFrom = -1f;
            _lastFallSpeed = 0f;             // a death in the air must not come down on the next life
            if (_rolling) { _rolling = false; SetCapsuleHeight(_originalHeight); }
            _rollT = 0f;
            _apexY = _groundY = _externalY = transform.position.y;
            _landedAt = _crouchAskedAt = -10f;
            _crouchKeyHeld = false;
            _landWay = Vector3.zero;
            LandGrade = LandGrade.None;
            LandHeight = 0f;
            _blastKnockUntil = _blastStumbleUntil = _blastBusyUntil = 0f;
            _blastShoveVel = Vector3.zero;
            _slideSmooth = _sprintBlocked = _blocked = _grounded = false;
            _hits = 0;
            if (_initialized && Stance != SoldierStance.Standing)
            {
                if (_animator != null) _animator.SetBool(ProningHash, false);
                UnCrouch();
            }
            _cachedState = State = SoldierMoveState.Idle;
            _desiredGait = _cachedGait = Gait(GaitKind.Idle);
            ResetAnimatorParams();
            if (wasSprinting) onSprintEnded?.Invoke();
        }

        /// <summary>D56: zero the locomotion parameters the Animator would otherwise carry through a death or teleport
        /// (sprint blend, move vector, playback speed), so the next frame starts from the standing idle.</summary>
        public void ResetAnimatorParams()
        {
            AnimatorVelocity = _walkInput = Vector2.zero;
            _walkSize = _walkWay = default;
            _sprintBlendSpeed = 0f;
            _locoSpeed = 1f;
            if (_inputController != null) _inputController.SetValue(FPSANames.MoveInput, Vector4.zero);
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null) return;
            _animator.SetFloat(MoveXHash, 0f);
            _animator.SetFloat(MoveYHash, 0f);
            _animator.SetFloat(VelocityHash, 0f);
            _animator.SetFloat(SprintingHash, 0f);
            _animator.SetFloat(LocoSpeedHash, 1f);
            _animator.SetBool(MovingHash, false);
            _animator.SetBool(InAirHash, false);
            if (Stance == SoldierStance.Standing)
            {
                _animator.SetBool(CrouchingHash, false);
                _animator.SetBool(ProningHash, false);
            }
        }

        // ------------------------------------------------------------------ internals
        private enum GaitKind { Idle, Walk, Sprint, Crouch, Prone }

        private GaitSettings Gait(GaitKind kind)
        {
            if (movementSettings == null) return new GaitSettings { velocity = kind == GaitKind.Sprint ? 7f : kind == GaitKind.Prone ? 0.6f : 4.5f, velocitySmoothing = 10f };
            switch (kind)
            {
                case GaitKind.Walk: return movementSettings.walking;
                case GaitKind.Sprint: return movementSettings.sprinting;
                case GaitKind.Crouch: return movementSettings.crouching;
                case GaitKind.Prone: return movementSettings.prone;
                default: return movementSettings.idle;
            }
        }

        private bool CanSlide()
        {
            return State == SoldierMoveState.Sprinting && Stance == SoldierStance.Standing
                && (_slideActionCondition == null || _slideActionCondition.Invoke());
        }

        private bool CanSprint()
        {
            bool condition = _sprintActionCondition == null || _sprintActionCondition.Invoke();
            return Stance == SoldierStance.Standing && condition && !IsAimingSlowdown && !_sprintBlocked && !GunBusy;
        }

        private bool CanUnCrouch() => HasHeadroom(_originalHeight);

        private float CrouchedHeight => _originalHeight * (movementSettings != null ? movementSettings.crouchRatio : 0.6f);

        /// <summary>
        /// B215: true when the capsule can grow from its present height to this one without entering geometry. The test
        /// used to be one sphere at head height (1.08 to 1.8 m above the feet), so getting up from prone under something
        /// 0.87 to 1.07 m high (a table, a pipe, a vehicle floor) put the capsule inside it, and prone to crouch had no
        /// test at all. A capsule inside a collider cannot move: that was one way to get stuck.
        /// </summary>
        private bool HasHeadroom(float targetHeight)
        {
            Vector3 bottom = transform.position + Vector3.up * (_originalCenter.y - _originalHeight * 0.5f);
            return HeadroomClear(bottom, _controller.radius, _controller.height, targetHeight, GroundMask | (1 << LR2Layers.PlayerClip));
        }

        /// <summary>The headroom rule itself, shared with the editor's stuck audit (LR2StuckAudit) so both use one rule.</summary>
        public static bool HeadroomClear(Vector3 capsuleBottom, float radius, float fromHeight, float toHeight, int mask)
        {
            if (toHeight <= fromHeight + 0.001f) return true;
            Vector3 a = capsuleBottom + Vector3.up * Mathf.Max(radius, fromHeight - radius);
            Vector3 b = capsuleBottom + Vector3.up * (toHeight - radius);
            return !Physics.CheckCapsule(a, b, radius * 0.95f, mask, QueryTriggerInteraction.Ignore);
        }

        private int GroundMask => movementSettings != null && movementSettings.groundMask.value != 0
            ? movementSettings.groundMask.value | LR2Layers.EnvironmentMask
            : LR2Layers.EnvironmentMask;

        private void Crouch()
        {
            SetCapsuleHeight(CrouchedHeight);
            Stance = SoldierStance.Crouching;
            if (_animator != null)
            {
                _animator.SetBool(ProningHash, false);
                _animator.SetBool(CrouchingHash, true);
            }
            onCrouch?.Invoke();
        }

        private void UnCrouch()
        {
            SetCapsuleHeight(_originalHeight);
            Stance = SoldierStance.Standing;
            if (_animator != null) _animator.SetBool(CrouchingHash, false);
            onUncrouch?.Invoke();
        }

        private void EnterProne()
        {
            StopSprint();
            float proneHeight = Mathf.Max(_controller.radius * 2f + 0.1f, _originalHeight * 0.48f);
            SetCapsuleHeight(proneHeight);
            Stance = SoldierStance.Prone;
            if (_animator != null)
            {
                _animator.SetBool(CrouchingHash, false);
                _animator.SetBool(ProningHash, true);
            }
            _desiredGait = Gait(GaitKind.Prone);
            float lockSec = movementSettings != null ? movementSettings.proneTransitionDuration : 0.32f;
            _proneTransitionUntil = Now + Mathf.Min(lockSec, 0.26f);
            onProneStarted?.Invoke();
        }

        private void ExitProne(bool toCrouch)
        {
            if (_animator != null) _animator.SetBool(ProningHash, false);
            if (toCrouch)
            {
                Crouch();
                _desiredGait = Gait(GaitKind.Crouch);
            }
            else
            {
                UnCrouch();
                _desiredGait = IsMoving ? Gait(GaitKind.Walk) : Gait(GaitKind.Idle);
            }
            float lockSec = movementSettings != null ? movementSettings.proneTransitionDuration : 0.32f;
            _proneTransitionUntil = Now + Mathf.Min(lockSec, 0.26f);
            onProneEnded?.Invoke();
        }

        private void SetCapsuleHeight(float height)
        {
            float diff = _originalHeight - height;
            _controller.height = height;
            Vector3 center = _originalCenter;
            center.y -= diff / 2f;
            _controller.center = center;
        }

        private void UpdateMovementState()
        {
            if (State is SoldierMoveState.Mantling or SoldierMoveState.Rolling) return;
            if (State == SoldierMoveState.Sliding && !Mathf.Approximately(_slideProgress, 1f)) return;
            if (State == SoldierMoveState.InAir) return;
            // out of a slide straight back into the sprint: he is still crouched here, so CanSprint would say no
            if (State == SoldierMoveState.Sliding && _slideSmooth && _sprintRequested && !_sprintBlocked && !IsAimingSlowdown
                && _inputDirection.y > 0.35f && (_sprintActionCondition == null || _sprintActionCondition.Invoke()) && SlideStandsUp)
            {
                State = SoldierMoveState.Sprinting;
                return;
            }

            if (State == SoldierMoveState.Sprinting && _inputDirection.y > 0.35f && Mathf.Abs(_inputDirection.x) < 0.75f
                && _sprintRequested && CanSprint())
                return;

            if (_sprintRequested && CanSprint() && _inputDirection.y > 0.35f)
            {
                State = SoldierMoveState.Sprinting;
                return;
            }

            State = IsMoving ? SoldierMoveState.Walking : SoldierMoveState.Idle;
        }

        private void OnMovementStateChanged()
        {
            if (_cachedState == SoldierMoveState.InAir) onLanded?.Invoke();
            if (_cachedState == SoldierMoveState.Sprinting) onSprintEnded?.Invoke();
            if (_cachedState == SoldierMoveState.Sliding)
            {
                onSlideEnded?.Invoke();
                SlideEnded?.Invoke();
                if (CrouchHeld) _crouchFromHold = true;          // B90: still holding X: stay crouched
                else if (CanUnCrouch()) UnCrouch();
                if (_slideSmooth)
                {
                    // the speed he has is kept: no new start of the gait, and a soft smoothing for a moment
                    _slideExitUntil = Now + SlideExitSeconds;
                    _gaitProgress = 10f;
                    // the key may have gone down after the body had already started to come up
                    if (Stance == SoldierStance.Crouching && _animator != null) _animator.SetBool(CrouchingHash, true);
                }
            }

            switch (State)
            {
                case SoldierMoveState.Idle:
                    _desiredGait = Gait(GaitKind.Idle);
                    return;
                case SoldierMoveState.InAir:
                    onJump?.Invoke();
                    return;
                case SoldierMoveState.Mantling:
                case SoldierMoveState.Rolling:
                    return;
                case SoldierMoveState.Sprinting:
                    _gaitProgress = _cachedState == SoldierMoveState.Sliding && _slideSmooth || _cachedState == SoldierMoveState.Rolling ? 10f : 0f;
                    _cachedGait = _desiredGait;
                    onSprintStarted?.Invoke();
                    _desiredGait = Gait(GaitKind.Sprint);
                    return;
                case SoldierMoveState.Sliding:
                    _slideStartedAt = Now;
                    _desiredGait.velocitySmoothing = movementSettings != null ? movementSettings.slideDirectionSmoothing : 2f;
                    _slideVector = _velocity.sqrMagnitude > 0.1f ? _velocity : transform.forward * Gait(GaitKind.Sprint).velocity;
                    _slideVector.y = 0f;
                    if (_slideVector.sqrMagnitude < 0.01f) _slideVector = transform.forward;
                    _slideProgress = 0f;
                    _slideSmooth = LR2MoveRules.SmoothSlide;
                    if (_slideSmooth) BeginSlide();
                    else _slideFrom = -1f;             // or it would wait for a later slide
                    onSlideStarted?.Invoke();
                    SlideStarted?.Invoke();
                    Crouch();
                    return;
            }

            if (Stance == SoldierStance.Prone)
            {
                _desiredGait = Gait(GaitKind.Prone);
                return;
            }

            if (Stance == SoldierStance.Crouching)
            {
                _desiredGait = Gait(GaitKind.Crouch);
                return;
            }

            if (_cachedState == SoldierMoveState.Idle)
            {
                _gaitProgress = 0f;
                _cachedGait = _desiredGait;
            }
            _desiredGait = Gait(GaitKind.Walk);
        }

        private float SpeedScale()
        {
            float scale = paceMultiplier * SpeedMultiplier;
            if (IsAimingSlowdown) scale *= adsSpeedMultiplier;
            if (_inputDirection.y < -0.1f) scale *= backwardsMultiplier;
            if (HeavyNow) scale *= LR2FallCurves.HeavySpeed(LandAge);
            if (Now < _blastKnockUntil) scale *= 0.25f;
            else if (Now < _blastStumbleUntil) scale *= 0.52f;
            return scale;
        }

        /// <summary>Entry speed, peak and brake of a smooth slide. The peak goes by the speed of the last sprinting step: after a
        /// double tap the first tap has already slowed him.</summary>
        private void BeginSlide()
        {
            float entry = new Vector2(_velocity.x, _velocity.z).magnitude;
            float sprint = Now - _lastSprintTime <= 0.5f ? Mathf.Max(_sprintSpeed, entry) : entry;
            _slidePeak = Mathf.Clamp(sprint + 1.1f, 6f, 7.2f);
            if (_slideFrom >= 0f) entry = _slidePeak = _slideFrom;
            _slideFrom = -1f;
            _slideEntry = _slideSpeed = _slideMoved = entry;
            _slideRamp = Mathf.Clamp(0.12f * (_slidePeak - entry) / 1.1f, 0.12f, 0.20f);
            _slideBrake = Mathf.Max(0f, _slidePeak - SlideExitSpeed) / (SlideSeconds - _slideRamp);
            _slideT = 0f;
        }

        /// <summary>A ramp, a stair or a slope under the feet (not flat ground).</summary>
        private bool SlopeBelow(out RaycastHit hit) =>
            Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out hit, 0.7f, GroundMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore)
            && hit.normal.y > 0.3f && hit.normal.y < 0.99f;

        /// <summary>The push down of a soldier on the ground. On the way down a ramp it grows with the speed, or he would leave it
        /// (LR2MoveRules.StairHold). <paramref name="down"/> is the normal's share along the way he goes: above 0 downhill.</summary>
        private float DownPush(bool slope, float down, float speed) =>
            LR2MoveRules.StairHold && slope && _grounded && speed > 0.1f && down > -0.05f ? -(2f + speed) : -2f;

        private void UpdateSmoothSliding()
        {
            float dt = Dt, from = _slideSpeed, t = _slideT + dt;
            Vector3 dir = _slideVector.normalized;
            Vector3 look = transform.forward;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) dir = Vector3.RotateTowards(dir, look.normalized, SlideTurnDegrees * Mathf.Deg2Rad * dt, 0f);
            _slideVector = dir;

            bool slope = SlopeBelow(out var hit);
            float down = slope ? hit.normal.x * dir.x + hit.normal.z * dir.z : 0f;   // sine of the slope, downhill above 0
            float speed;
            if (t <= _slideRamp) speed = Mathf.Lerp(_slideEntry, _slidePeak, Mathf.SmoothStep(0f, 1f, t / _slideRamp));
            else
            {
                float baseBrake = _slideBrake * LR2World.SlideFrictionScale;
                float brake = Mathf.Abs(down) > 0.01f ? Mathf.Max(LR2World.IsEarthDefault ? 3f : 2.2f, baseBrake - 8.5f * LR2World.GravityScale * down) : baseBrake;
                if (_slideT <= _slideRamp) from = _slidePeak;
                speed = Mathf.Max(0f, from - brake * Mathf.Max(0f, Mathf.Min(t, SlideSeconds) - Mathf.Max(_slideT, _slideRamp)));
            }
            // it ends on time, when it has run out, or when he has hit something (then he keeps what he really had)
            bool stopped = t > _slideRamp && _slideMoved < 1f;
            bool over = t >= SlideSeconds - 1e-4f || stopped || t > _slideRamp && speed < 1f;
            float mean = (_slideSpeed + speed) * 0.5f;                               // the same distance at every frame rate
            _slideT = t;
            _slideSpeed = speed;
            _velocity = dir * (stopped ? _slideMoved : speed);
            Vector3 desired = dir * mean;
            desired.y = DownPush(slope, down, speed);
            MoveVector = desired;
            _slideProgress = over ? 1f : 0f;
        }

        private void UpdateSliding()
        {
            if (_slideSmooth) { UpdateSmoothSliding(); return; }
            float curve = movementSettings != null ? movementSettings.slideCurve.Evaluate(_slideProgress) : 1f - _slideProgress;
            float speed = curve * (movementSettings != null ? movementSettings.slideSpeed : 9f);
            _velocity = _slideVector.normalized * speed;
            Vector3 desired = _velocity;
            RaycastHit hit = default;
            bool slope = LR2MoveRules.StairHold && SlopeBelow(out hit);
            desired.y = DownPush(slope, slope && speed > 0.01f ? (hit.normal.x * _velocity.x + hit.normal.z * _velocity.z) / speed : 0f, speed);
            MoveVector = desired;
            _slideProgress = Mathf.Clamp01(_slideProgress + Dt);
        }

        private void UpdateGrounded()
        {
            var normInput = Now < _proneTransitionUntil ? Vector2.zero : _inputDirection;
            var targetDirection = transform.right * normInput.x + transform.forward * normInput.y;

            float maxAccelTime = movementSettings != null ? movementSettings.accelerationCurve.keys[^1].time : 0.2f;
            _gaitProgress = Mathf.Min(_gaitProgress + Dt, Mathf.Max(maxAccelTime, 0.0001f));
            float t = movementSettings != null ? movementSettings.accelerationCurve.Evaluate(_gaitProgress) : 1f;
            float pace = Mathf.Lerp(_cachedGait.velocity, _desiredGait.velocity, t) * SpeedScale();
            targetDirection *= pace;
            _commanded = pace * normInput.magnitude;

            float smoothing = _desiredGait.velocitySmoothing;
            if (Now < _slideExitUntil) smoothing = Mathf.Min(smoothing, SlideExitSmoothing);
            targetDirection = Vector3.Lerp(_velocity, targetDirection, KMath.ExpDecayAlpha(smoothing, Dt));
            _velocity = targetDirection;
            if (_blastShoveVel.sqrMagnitude > 0.001f)
            {
                targetDirection += _blastShoveVel;
                _blastShoveVel = Vector3.MoveTowards(_blastShoveVel, Vector3.zero, 14f * Dt);
            }
            targetDirection.y = -2f;
            if (LR2MoveRules.StairHold && _grounded)
            {
                float speed = new Vector2(_velocity.x, _velocity.z).magnitude;
                if (speed > 0.1f && SlopeBelow(out var hit))
                    targetDirection.y = DownPush(true, (hit.normal.x * _velocity.x + hit.normal.z * _velocity.z) / speed, speed);
            }
            MoveVector = targetDirection;
        }

        private void UpdateInAir()
        {
            float gravity = LR2World.ScaleSoldierGravity(movementSettings != null ? movementSettings.gravity : 18f);
            float maxFall = movementSettings != null && movementSettings.maxFallVelocity > 0f ? movementSettings.maxFallVelocity : 40f;
            _velocity.y -= gravity * Dt;
            _velocity.y = Mathf.Max(-maxFall, _velocity.y);
            _lastFallSpeed = Mathf.Max(_lastFallSpeed, -_velocity.y);

            var desired = transform.right * _inputDirection.x + transform.forward * _inputDirection.y;
            desired *= _desiredGait.velocity * SpeedScale();
            float airFriction = movementSettings != null ? movementSettings.airFriction : 1f;
            float airVelocity = (movementSettings != null ? movementSettings.airVelocity : 2f) * LR2World.AirControlScale;
            desired = Vector3.Lerp(_velocity, desired * airFriction, KMath.ExpDecayAlpha(airVelocity, Dt));
            desired.y = _velocity.y;
            _velocity = desired;
            if (_blastShoveVel.sqrMagnitude > 0.001f)
            {
                desired += _blastShoveVel;
                _blastShoveVel = Vector3.MoveTowards(_blastShoveVel, Vector3.zero, 10f * Dt);
            }
            MoveVector = desired;
        }

        private bool TryStartMantle()
        {
            if (Stance != SoldierStance.Standing) return false;
            Vector3 fwd = transform.forward;
            Vector3 feet = transform.position;
            int mask = LR2Layers.EnvironmentMask;

            // 1) Something solid in front at knee/waist height?
            bool blocked = false;
            for (float h = mantleMinHeight; h <= mantleMaxHeight; h += 0.35f)
            {
                if (Physics.Raycast(feet + Vector3.up * h, fwd, mantleReach, mask, QueryTriggerInteraction.Ignore))
                {
                    blocked = true;
                    break;
                }
            }
            if (!blocked) return false;

            // 2) Find the ledge top.
            Vector3 probe = feet + fwd * (mantleReach * 0.9f) + Vector3.up * (mantleMaxHeight + 0.4f);
            if (!Physics.Raycast(probe, Vector3.down, out var top, mantleMaxHeight + 0.4f, mask, QueryTriggerInteraction.Ignore))
                return false;
            float ledge = top.point.y - feet.y;
            if (ledge < mantleMinHeight || ledge > mantleMaxHeight || top.normal.y < 0.7f) return false;
            // Mars and the moon: the high jump must not add to the climb, or every roof is a perch
            if (State == SoldierMoveState.InAir && LR2World.Gravity < 6f && top.point.y - _jumpFromY > mantleMaxHeight) return false;

            // 3) Room to stand on top?
            Vector3 target = top.point + Vector3.up * 0.05f;
            float r = _controller.radius;
            Vector3 p1 = target + Vector3.up * (r + 0.05f);
            Vector3 p2 = target + Vector3.up * (_originalHeight - r);
            if (Physics.CheckCapsule(p1, p2, r * 0.9f, mask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore))
                return false;

            _mantleStart = feet;
            _mantleEnd = target;
            _mantleT = 0f;
            _velocity = Vector3.zero;
            _lastFallSpeed = 0f;             // a ledge caught in the air ends that fall
            _airborneTime = 0f;
            LandGrade = LandGrade.None;
            State = SoldierMoveState.Mantling;
            _stepDown = false;
            _controller.enabled = false;
            MantleStarted?.Invoke();
            onJump?.Invoke();
            return true;
        }

        private void UpdateMantle()
        {
            _mantleT += Dt / Mathf.Max(0.05f, mantleDuration);
            float t = Mathf.Clamp01(_mantleT);
            // Rise first, then move over the ledge.
            float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.6f));
            float fwd = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.35f) / 0.65f));
            Vector3 pos = new Vector3(
                Mathf.Lerp(_mantleStart.x, _mantleEnd.x, fwd),
                Mathf.Lerp(_mantleStart.y, _mantleEnd.y + 0.02f, up),
                Mathf.Lerp(_mantleStart.z, _mantleEnd.z, fwd));
            transform.position = pos;
            MoveVector = Vector3.zero;
            if (t >= 1f)
            {
                _controller.enabled = true;
                State = SoldierMoveState.Idle;
                _groundY = transform.position.y;
                onLanded?.Invoke();
                Mantled?.Invoke();
            }
        }

        private float _slideStartedAt = -10f;

        private void UpdateAnimatorParams()
        {
            if (_animator == null) return;
            var animatorVelocity = Now < _proneTransitionUntil ? Vector2.zero : _inputDirection;
            bool flow = LR2Anim.StateFlow, inAir = State == SoldierMoveState.InAir && !_stepDown;
            animatorVelocity *= inAir || State == SoldierMoveState.Mantling ? 0f : 1f;
            // against a wall the walk goes down with the speed: no walking on the spot
            if (_blocked) animatorVelocity *= Mathf.Clamp01(Speed / Mathf.Max(0.5f, _commanded));
            _walkInput = Vector2.Lerp(_walkInput, animatorVelocity, KMath.ExpDecayAlpha(_desiredGait.velocitySmoothing, Dt));
            AnimatorVelocity = flow ? WalkOn(animatorVelocity) : _walkInput;

            _animator.SetFloat(MoveXHash, AnimatorVelocity.x);
            _animator.SetFloat(MoveYHash, AnimatorVelocity.y);
            _animator.SetFloat(VelocityHash, AnimatorVelocity.magnitude);
            _animator.SetBool(InAirHash, inAir);
            _animator.SetBool(MovingHash, IsMoving);

            float planar = new Vector3(_velocity.x, 0f, _velocity.z).magnitude;
            float sprintWeight = _animator.GetFloat(SprintingHash);
            float t = KMath.ExpDecayAlpha(_desiredGait.velocitySmoothing, Dt);
            // Gently blend forward walking partway toward the upright sprint clip (natural ~4.75 m/s) for a full stride
            // without pulling the rifle down off-screen into sprint carry.
            // out of a roll with the sprint key held the run comes into the body while he is still rising
            bool running = BodySprint || State == SoldierMoveState.Rolling && _rollT >= LR2FallCurves.RollSightAt && _sprintRequested && _inputDirection.y > 0.35f;
            float targetSprint = running ? 1f
                : (Stance == SoldierStance.Standing && _inputDirection.y > 0.35f && planar > 1.8f
                    ? Mathf.Clamp01((planar - 1.8f) / 1.7f) * walkSprintBlendMax
                    : 0f);
            // B233: the slide's own cross-fade takes the running pose out; dropping the blend weight as well doubled the speed
            // of the change and moved the gun 7 degrees in the first 10 ms.
            bool slideHolds = State == SoldierMoveState.Sliding && Now - _slideStartedAt < 0.30f;
            if (slideHolds) targetSprint = sprintWeight;
            if (flow)
            {
                // 12-22: this weight is the spine, the head and the share of the arms the run has. As an exponential it left at full speed in the
                // first frame of every end of a sprint: the eye was pulled back 25 cm in a tenth of a second and the gun was thrown out.
                if (slideHolds) _sprintBlendSpeed = 0f;
                else
                {
                    var glide = new LR2Glide { x = sprintWeight, v = _sprintBlendSpeed };
                    glide.Step(targetSprint, targetSprint > sprintWeight ? SprintInTau : SprintOutTau, Dt, 0.0005f);
                    sprintWeight = Mathf.Clamp01(glide.x);
                    _sprintBlendSpeed = glide.v;
                }
            }
            else
            {
                // B90: the sprint pose blends in about twice as fast as before (95 % in ~0.15 s) so sprint starts feel snappy
                float sprintT = targetSprint > sprintWeight ? KMath.ExpDecayAlpha(20f, Dt) : t;
                sprintWeight = Mathf.Lerp(sprintWeight, targetSprint, sprintT);
                if (targetSprint <= 0f && sprintWeight < 0.004f) sprintWeight = 0f;
            }
            _animator.SetFloat(SprintingHash, sprintWeight);

            float reference = Stance == SoldierStance.Prone ? proneAnimReferenceSpeed
                : Stance == SoldierStance.Crouching ? StrideCrouch
                : running ? StrideSprint
                : WalkStrideAt(sprintWeight); // measured stride of the walk+sprint blend (no skating)
            float targetLoco = planar > 0.3f ? Mathf.Clamp(planar / Mathf.Max(0.1f, reference), 0.72f, 1.50f) : 1f;
            _locoSpeed = Mathf.Lerp(_locoSpeed, targetLoco, KMath.ExpDecayAlpha(8f, Dt));
            _animator.SetFloat(LocoSpeedHash, _locoSpeed);

            if (_inputController != null)
                _inputController.SetValue(FPSANames.MoveInput, new Vector4(_walkInput.x, _walkInput.y));
        }

        /// <summary>
        /// 12-22: the walk as size and direction, each on its own glide. The middle of the blend is the soldier on the spot, and his hips are 8 to
        /// 11 cm higher than in the run (crouched: 29 cm lower than in the walk). A walk turned round went straight through it: seven times a
        /// minute the eye went up 9 cm and down again within a tenth of a second. Now the body goes round, over "ahead" where both ways are as
        /// long. The legs (LR2Legs) go by the real speed and see nothing of this.
        /// </summary>
        private Vector2 WalkOn(Vector2 goal)
        {
            float pace = 1f / Mathf.Max(0.5f, _desiredGait.velocitySmoothing), size = goal.magnitude;
            if (size > 0.05f) _walkGoal = Mathf.Atan2(goal.x, goal.y) * Mathf.Rad2Deg;
            float way = Mathf.DeltaAngle(0f, _walkWay.x), turn = _walkGoal - way;
            if (Mathf.Abs(turn) > 210f) turn -= Mathf.Sign(turn) * 360f;
            _walkWay.x = way;
            _walkWay.Step(way + turn, pace * Mathf.Clamp01(_walkSize.x), Dt);    // the smaller the walk, the sooner; out of the stand at once
            _walkSize.Step(size, 0.63f * pace, Dt);
            if (_walkSize.x < 0f) _walkSize = default;
            float r = _walkWay.x * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * _walkSize.x;
        }

        private void UpdateFootsteps()
        {
            if (State is SoldierMoveState.InAir or SoldierMoveState.Mantling or SoldierMoveState.Rolling) return;
            float planar = new Vector3(_velocity.x, 0f, _velocity.z).magnitude;
            float minSpeed = Stance == SoldierStance.Prone ? 0.25f : 0.55f;
            if (planar < minSpeed || State == SoldierMoveState.Sliding) return;
            _strideAccum += planar * Dt;

            float stride = State == SoldierMoveState.Sprinting ? strideSprint
                : Stance == SoldierStance.Prone ? strideProne
                : Stance == SoldierStance.Crouching ? strideCrouch : strideWalk;

            // Synchronize footsteps to actual Humanoid driver foot touchdowns within [0.48*stride .. 1.25*stride]
            bool plantedByAnim = false;
            // B354: with the captured legs the visible foot tells when it comes down (here the skeleton holds the pose of the clip)
            var legs = _soldier != null ? _soldier.Legs : null;
            if (legs != null && legs.Weight > 0.9f)
            {
                if (legs.Plants != _plantsHeard)
                {
                    _plantsHeard = legs.Plants;
                    // on a flight the feet take 4 to 7 steps a second: the sound and the noise keep nearer the stride
                    plantedByAnim = Now - _lastStepAt >= 0.20f && _strideAccum >= stride * (legs.OnFlight ? 0.8f : 0.48f);
                }
            }
            else if (Stance != SoldierStance.Prone && _leftFoot != null && _rightFoot != null && Now - _lastStepAt >= 0.20f)
            {
                float ly = _leftFoot.position.y - transform.position.y;
                float ry = _rightFoot.position.y - transform.position.y;
                float minNow = Mathf.Min(ly, ry);
                _footGroundY = Mathf.Lerp(_footGroundY, Mathf.Clamp(minNow, 0.04f, 0.22f), Dt * 4f);
                float liftH = _footGroundY + (State == SoldierMoveState.Sprinting ? 0.055f : 0.032f);
                float plantH = _footGroundY + 0.018f;
                if (ly > liftH) _lFootLifted = true;
                else if (_lFootLifted && ly <= plantH) { _lFootLifted = false; if (_strideAccum >= stride * 0.48f) plantedByAnim = true; }
                if (ry > liftH) _rFootLifted = true;
                else if (_rFootLifted && ry <= plantH) { _rFootLifted = false; if (_strideAccum >= stride * 0.48f) plantedByAnim = true; }
            }

            float fallbackCap = (_leftFoot != null && _rightFoot != null && Stance != SoldierStance.Prone) ? stride * 1.25f : stride;
            if (!plantedByAnim && _strideAccum < fallbackCap) return;
            _strideAccum = 0f;
            _lastStepAt = Now;
            Footstep?.Invoke(planar);

            float noise = State == SoldierMoveState.Sprinting ? noiseSprint
                : Stance == SoldierStance.Prone ? noiseProne
                : Stance == SoldierStance.Crouching ? noiseCrouch : noiseWalk;
            if (IsAimingSlowdown) noise *= 0.6f;
            float intensity = State == SoldierMoveState.Sprinting ? 0.92f
                : Stance == SoldierStance.Prone ? 0.2f
                : Stance == SoldierStance.Crouching ? 0.35f : 0.68f;
            PlayFootstep(intensity);
            GameEvents.RaiseNoise(_combatant, transform.position, noise, NoiseType.Footstep);
        }

        private void PlayFootstep(float intensity)
        {
            Vector3 origin = transform.position + Vector3.up * 0.3f;
            SurfaceType surface = SurfaceType.Concrete;
            // on a stair the ramp he walks on says what the steps are made of
            int mask = LR2Layers.GroundMask;
            if (LR2MoveRules.StairHold && LR2.World.LR2Stairs.On(transform.position, out _)) mask |= 1 << LR2Layers.PlayerClip;
            if (Physics.Raycast(origin, Vector3.down, out var hit, 1.2f, mask, QueryTriggerInteraction.Ignore))
                surface = SurfaceDetector.Detect(hit.collider);
            var sc = GetComponent<SoldierController>();
            bool local = sc != null ? sc.IsHeardFirstPerson : (_combatant != null && _combatant.IsLocalPlayer);
            ImpactSystem.PlayFootstep(transform.position, surface, intensity, local);
        }

        private void HandleLanding()
        {
            float impact = _lastFallSpeed;
            _lastFallSpeed = 0f;
            _landWay = new Vector3(_velocity.x, 0f, _velocity.z);
            GradeLanding(Mathf.Max(0f, _apexY - transform.position.y));
            if (CrouchAskedAgo <= LR2FallCurves.RollEarly && Now >= _proneTransitionUntil && RollFits()) StartRoll(0f);
            Landed?.Invoke(impact);
            if (LandGrade != LandGrade.None)
            {
                // the clip's own landing would put a second dip on top
                LeaveAirPose();
                LandedGraded?.Invoke(LandGrade, LandHeight);
            }
            if (_airborneTime > 0.25f)
            {
                PlayFootstep(Mathf.Clamp01(impact / 10f) + 0.4f);
                GameEvents.RaiseNoise(_combatant, transform.position, Mathf.Lerp(8f, 22f, impact / 15f), NoiseType.Footstep);
            }

            if (impact > fallDamageSpeed && _health != null)
            {
                var info = new DamageInfo
                {
                    amount = (impact - fallDamageSpeed) * fallDamagePerMs,
                    type = DamageType.Fall,
                    point = transform.position,
                    direction = Vector3.down,
                    weaponName = "Fall"
                };
                _health.ApplyDamage(ref info);
            }
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _inputController = GetComponent<UserInputController>();
            _animator = GetComponent<Animator>();
            _combatant = GetComponent<Combatant>();
            _health = GetComponent<Health>();
            _soldier = GetComponent<SoldierController>();
        }

        private void Start()
        {
            _originalHeight = _controller.height;
            _originalCenter = _controller.center;
            if (_animator != null)
            {
                // B136: LR2Bones also resolves the generic Kinemation robot's feet
                _leftFoot = LR2Bones.Get(_animator, HumanBodyBones.LeftFoot);
                _rightFoot = LR2Bones.Get(_animator, HumanBodyBones.RightFoot);
            }
            _cachedState = State = SoldierMoveState.Idle;
            Stance = SoldierStance.Standing;
            _desiredGait = _cachedGait = Gait(GaitKind.Idle);
            _apexY = _groundY = _externalY = transform.position.y;
            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized) return;
            if (DriveMode == Drive.External) { ExternalUpdate(); return; }
            if (DriveMode == Drive.Commands)
            {
                CommandStepper?.Invoke(this);
                return;
            }
            Simulate();
        }

        private void Simulate()
        {
            if (State == SoldierMoveState.Mantling)
            {
                UpdateMantle();
                UpdateAnimatorParams();
                _cachedState = State;
                return;
            }

            if (State == SoldierMoveState.Sprinting) _lastSprintTime = Now;
            if (_standWhenClear && !CrouchHeld && Stance == SoldierStance.Crouching && State != SoldierMoveState.Sliding && CanUnCrouch())
            {
                _standWhenClear = false;
                UnCrouch();
                _desiredGait = IsMoving ? Gait(GaitKind.Walk) : Gait(GaitKind.Idle);
            }

            if (_rolling && State != SoldierMoveState.Rolling) EndRollShape();        // over an edge
            if (State == SoldierMoveState.Rolling && _rollT >= LR2FallCurves.RollSeconds - 1e-4f) LeaveRoll();
            UpdateMovementState();
            if (_cachedState != State) OnMovementStateChanged();
            if (State != SoldierMoveState.InAir) _stepDown = false;

            bool moving = MovesOn() || State == SoldierMoveState.Rolling;      // no lurch of a stop in the middle of a roll
            if (_wasMoving != moving)
            {
                if (moving) onStartMoving?.Invoke();
                else onStopMoving?.Invoke();
            }
            _wasMoving = moving;

            if (State == SoldierMoveState.InAir) UpdateInAir();
            else if (State == SoldierMoveState.Rolling) UpdateRoll();
            else if (State == SoldierMoveState.Sliding) UpdateSliding();
            else UpdateGrounded();

            if (_controller.enabled)
            {
                _hits = 0;
                Vector3 before = transform.position;
                _controller.Move((MoveVector + OffSoldier()) * Dt);
                if (State != SoldierMoveState.InAir && transform.position.y - before.y > 0.06f && LiftedBySoldier()) StepAroundSoldier(before);
                _grounded = _controller.isGrounded;
                if (Dt > 1e-4f)
                {
                    Vector3 moved = transform.position - before;
                    _movedSpeed = new Vector2(moved.x, moved.z).magnitude / Dt;
                    if (State == SoldierMoveState.Sliding) { _slideMoved = _movedSpeed; ClearBlocked(); }
                    else if (State is SoldierMoveState.InAir or SoldierMoveState.Rolling) ClearBlocked();
                    else StepBlocked();
                }
            }
            if (State == SoldierMoveState.Sprinting) _sprintSpeed = Speed;
            UpdateAnimatorParams();
            UpdateFootsteps();

            if (_combatant != null) _combatant.Velocity = Velocity;
            _cachedState = State;
        }

        private void ClearBlocked()
        {
            _blockedFor = _sprintStuck = 0f;
            _blocked = false;
        }

        /// <summary>After the move of a step on the ground: a soldier who gets less than half of the speed he asks for, and touches
        /// something, loses the part of his velocity that goes into it (the part along it stays).</summary>
        private void StepBlocked()
        {
            if (!LR2MoveRules.Blocked) { ClearBlocked(); _sprintBlocked = false; return; }
            float dt = Dt;
            if (_hits == 0)
            {
                _freeFor += dt;
                if (_freeFor > BlockedForgets) ClearBlocked();
                if (_freeFor >= ObstacleGone) _sprintBlocked = false;
                return;
            }
            _freeFor = 0f;

            if (State == SoldierMoveState.Sprinting && _movedSpeed < BlockedSprintSpeed)
            {
                _sprintStuck += dt;
                // a latch and not StopSprint: with the key held the sprint would start again in the next step
                if (_sprintStuck >= BlockedSprintAfter) _sprintBlocked = true;
            }
            else _sprintStuck = 0f;
            if (_movedSpeed > BlockedSprintRecover) _sprintBlocked = false;

            if (_commanded < 0.5f || _movedSpeed >= _commanded * 0.5f) { _blockedFor = 0f; _blocked = false; return; }
            _blockedFor += dt;
            if (_blockedFor < BlockedAfter) return;
            float into = Mathf.Max(CutInto(_hitA), _hits > 1 ? CutInto(_hitB) : 0f);
            if (!_blocked && into > 0f) Bumped?.Invoke(_hitA, into);
            _blocked = true;
        }

        private float CutInto(Vector3 normal)
        {
            float into = -(_velocity.x * normal.x + _velocity.z * normal.z);
            if (into <= 0f) return 0f;
            _velocity += normal * into;
            return into;
        }

        /// <summary>Checks of the old behaviour only.</summary>
        private static readonly bool ClimbSoldiers = LR2RunFlags.HasFlag("-lr2ClimbSoldiers");
        private static readonly Collider[] s_under = new Collider[8];
        /// <summary>How often a step up onto another soldier was taken back (checks).</summary>
        public static int StepsOffSoldiers { get; private set; }

        /// <summary>The controller takes another soldier for a stair: a man who ran into someone's back stood half a body higher in the next
        /// frame and rode on him. True when the last step lifted him, no ground of the map is under his feet and a soldier is.</summary>
        private bool LiftedBySoldier()
        {
            if (ClimbSoldiers) return false;
            Vector3 c = transform.TransformPoint(_controller.center);
            float r = _controller.radius, half = Mathf.Max(0f, _controller.height * 0.5f - r);
            Vector3 low = c + Vector3.down * half, high = c + Vector3.up * half;
            if (Physics.SphereCast(low + Vector3.up * 0.1f, r * 0.9f, Vector3.down, out _, 0.1f + r * 0.1f + _controller.skinWidth + 0.06f, LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore)) return false;       // a real step
            int n = Physics.OverlapCapsuleNonAlloc(low + Vector3.down * 0.5f, high, r + 0.1f, s_under, LR2Layers.CharacterMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (s_under[i] != _controller) return true;
            return false;
        }

        // the other soldier, or the narrow unseen wall over a stair's rail, under his feet in the last step
        private Transform _underFoot;
        private bool _onGround;

        /// <summary>A bot that came down from a low-gravity jump on someone's head or shoulders (a crouching man is 1.3 m high) stood there
        /// for good: under him is no ground his path finder knows. So did one on the rail of a stair. He slides off to the side. Players
        /// are left alone.</summary>
        private Vector3 OffSoldier()
        {
            var under = _onGround ? null : _underFoot;
            _underFoot = null;
            _onGround = false;
            if (under == null || _combatant == null || !_combatant.IsBot || LR2World.Gravity >= 6f) return Vector3.zero;
            Vector3 away = transform.position - under.position;
            if (under.gameObject.layer == LR2Layers.PlayerClip) away = Vector3.Project(away, under.right);
            away.y = 0f;
            return (away.sqrMagnitude > 0.0025f ? away.normalized : transform.right) * 2.4f;
        }

        /// <summary>The same step again without climbing: he slides past the other or stays behind him.</summary>
        private void StepAroundSoldier(Vector3 from)
        {
            StepsOffSoldiers++;
            _controller.enabled = false;
            transform.position = from;
            _controller.enabled = true;
            float step = _controller.stepOffset;
            _controller.stepOffset = 0f;
            _hits = 0;
            _controller.Move(MoveVector * Dt);
            _controller.stepOffset = step;
            if (transform.position.y - from.y <= 0.06f || !LiftedBySoldier()) return;
            _controller.enabled = false;                                  // he was already inside the other: only the height is kept
            transform.position = new Vector3(transform.position.x, from.y, transform.position.z);
            _controller.enabled = true;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            Vector3 n = hit.normal;
            int layer = hit.collider.gameObject.layer;
            bool perch = layer == LR2Layers.Character || layer == LR2Layers.PlayerClip && hit.collider is BoxCollider rail && rail.size.x < 0.2f;
            if (perch && n.y > 0.1f) _underFoot = hit.collider.transform;       // also when he hangs on its edge
            if (n.y > 0.5f)                                  // the ground
            {
                if (!perch) _onGround = true;
                return;
            }
            n.y = 0f;
            float length = n.magnitude;
            if (length < 0.3f) return;                       // a ceiling
            n /= length;
            if (_hits == 0) { _hitA = n; _hits = 1; }
            else if (Vector3.Dot(n, _hitA) < 0.9f) { _hitB = n; _hits = 2; }
        }

        private void LateUpdate()
        {
            if (!_initialized || DriveMode != Drive.Frame) return;
            LateSimulate();
        }

        private int _airLayer = -2;

        private static readonly int EmptyHash = Animator.StringToHash("Empty");

        private void LeaveAirPose()
        {
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null) return;
            if (_airLayer == -2) _airLayer = _animator.GetLayerIndex("InAir");
            if (_airLayer < 0 || !_animator.HasState(_airLayer, EmptyHash)) return;
            _animator.SetBool(InAirHash, false);
            _animator.CrossFadeInFixedTime(EmptyHash, 0.08f, _airLayer);
        }

        /// <summary>B354: walking off a ledge played the push-off of a jump. The soldier goes straight into the pose of the air.</summary>
        private void FallPose()
        {
            if (_animator == null || !LR2.Core.LR2Anim.Enabled) return;
            if (_airLayer == -2) _airLayer = _animator.GetLayerIndex("InAir");
            if (_airLayer < 0 || !_animator.HasState(_airLayer, JumpLoopHash)) return;
            _animator.SetBool(InAirHash, true);
            _animator.CrossFadeInFixedTime(JumpLoopHash, 0.15f, _airLayer);
        }

        /// <summary>He leaves the ground out of a run or a walk and not in a jump: for as long as a step takes, his body goes on as on the ground.</summary>
        private bool StepOff(float up)
        {
            _ranOff = State == SoldierMoveState.Sprinting;
            _stepDown = LR2Anim.StateFlow && up < 1f && (_ranOff || State == SoldierMoveState.Walking);
            _airSince = Now;
            return _stepDown;
        }

        /// <summary>He moves, or he has let go of the keys only a moment ago: half of the player's stops are gaps between two keys.</summary>
        private bool MovesOn()
        {
            if (IsMoving) { _stillSince = -1f; return true; }
            if (_stillSince < 0f) _stillSince = Now;
            return LR2Anim.StateFlow && _wasMoving && Now - _stillSince < StopCountsAfter;
        }

        private void LateSimulate()
        {
            if (State == SoldierMoveState.Mantling || !_controller.enabled) return;
            bool grounded = _controller.isGrounded;
            if (!grounded) _airborneTime += Dt;

            if (State == SoldierMoveState.InAir) _apexY = Mathf.Max(_apexY, transform.position.y);
            else if (grounded) _groundY = transform.position.y;

            if (State != SoldierMoveState.InAir && !grounded && _airborneTime > 0.12f)
            {
                // the fall began where he last stood, not where the 0.12 s have taken him
                TakeOff(Mathf.Max(_groundY, transform.position.y));
                bool step = StepOff(0f);
                State = SoldierMoveState.InAir;
                if (_velocity.y > 0f) _velocity.y = 0f;
                if (!step) FallPose();
            }
            else if (State == SoldierMoveState.InAir && grounded && _velocity.y <= 0.01f)
            {
                State = SoldierMoveState.Idle;
                HandleLanding();
                _airborneTime = 0f;
            }
            else if (_stepDown && State == SoldierMoveState.InAir && Now - _airSince > StepDownSeconds * LR2World.StepDownScale)
            {
                _stepDown = false;      // deeper than a step: he falls
                FallPose();
            }

            if (grounded && State != SoldierMoveState.InAir) _airborneTime = 0f;
        }
    }
}
