// Based on KINEMATION FPS Animation Framework demo FPSController (2025). LR2 changes: input comes from an
// ISoldierInputSource (human or AI) so bots and the player share one character; CoD-style sprint-out, ADS,
// flinch, view kick, death (ragdoll + weapon drop + death cam) and respawn; first/third person setup by role.
using System;
using System.Collections.Generic;
using System.Reflection;
using Demo.Scripts.Runtime.Character;
using KINEMATION.FPSAnimationFramework.Runtime.Camera;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.IkMotionLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using KINEMATION.FPSAnimationFramework.Runtime.Recoil;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using KINEMATION.Shared.KAnimationCore.Runtime.Input;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Characters
{
    [RequireComponent(typeof(CharacterController), typeof(SoldierMovement))]
    [DefaultExecutionOrder(-50)]
    public class SoldierController : MonoBehaviour
    {
        [SerializeField] private FPSControllerSettings settings;

        [Header("Look")]
        [SerializeField] private float minPitch = -80f;
        [SerializeField] private float maxPitch = 80f;
        [Tooltip("Max turn rate (deg/s) when a bot steers with absolute aim angles.")]
        public float maxBotTurnSpeed = 720f;

        [Header("Feel")]
        [Tooltip("Aim punch when hit (degrees per 25 damage).")]
        [SerializeField] private float flinchStrength = 1.4f;
        [SerializeField] private float flinchRecovery = 10f;
        [Tooltip("View kick recovery speed (camera returns after shots).")]
        [SerializeField] private float kickRecovery = 9f;
        [SerializeField] private float weaponSwapCooldown = 0.35f;
        // 12-11 (user: "the weapon moves a LOT during crouch, slide etc"): Kinemation's demo IK motions are tuned for a showcase.
        // IKMotion_Crouch rolls the gun 16 deg on every crouch, uncrouch, prone and un-prone; IKMotion_MoveStop rolls it 9 deg at
        // the end of every slide and crouch-walk. The demo assets are shared and not ours (gitignored), so each soldier's own
        // copy of a motion is scaled once here (same pattern as the aiming motion), and a slide lets the slide clip carry
        // the arms only part way.
        [Tooltip("Size of the weapon's crouch / prone transition motion (1 = Kinemation demo asset, 16 deg roll).")]
        [SerializeField, Range(0f, 1f)] private float stanceMotionScale = 0.35f;
        [Tooltip("Size of the weapon's stop lurch at the end of a run, crouch-walk or slide (1 = demo asset, 9 deg roll).")]
        [SerializeField, Range(0f, 1f)] private float stopMotionScale = 0.45f;
        // 12-15 (user: "jump anim too much"): IKMotion_Jump plays on take-off and again on landing. At 0.7 of the demo asset
        // one hop pitched the gun 4.3 deg, rolled it 6.5 deg and dropped it 3.5 cm, twice, each over a full second (the jump
        // itself lasts 0.61 s). Each part has its own share now and the motion is over before the soldier lands.
        [Tooltip("Jump / landing motion of the gun: share of the demo asset's pitch (6.1 deg at 1).")]
        [SerializeField, Range(0f, 1f)] private float jumpMotionPitchScale = 0.33f;
        [Tooltip("Jump / landing motion of the gun: share of the demo asset's roll (9.3 deg at 1).")]
        [SerializeField, Range(0f, 1f)] private float jumpMotionRollScale = 0.2f;
        [Tooltip("Jump / landing motion of the gun: share of the demo asset's travel (5 cm down and 2 cm back at 1).")]
        [SerializeField, Range(0f, 1f)] private float jumpMotionTravelScale = 0.45f;
        [Tooltip("Jump / landing motion play rate (demo asset 1 = one second; the jump lasts 0.61 s).")]
        [SerializeField, Range(0.5f, 3f)] private float jumpMotionPlayRate = 1.6f;
        [Tooltip("Stop lurch play rate (demo asset 0.85; higher = shorter wobble).")]
        [SerializeField, Range(0.5f, 2f)] private float stopMotionPlayRate = 1.1f;
        [Tooltip("How far the slide animation clip may carry the arms and gun (1 = all the way, as before 12-11).")]
        [SerializeField, Range(0f, 1f)] private float slideFullBodyCap = 0.4f;

        [Header("View")]
        [Tooltip("Head renderers hidden (shadows only) in first person.")]
        [SerializeField] private Renderer[] firstPersonHidden = Array.Empty<Renderer>();
        [Tooltip("Eye socket used as aim origin for bots (falls back to the camera transform / head).")]
        [SerializeField] private Transform eyeSocket;

        [Header("Grenades (B136)")]
        [Tooltip("Frag grenades per life.")]
        [SerializeField, Range(0, 5)] private int grenadesPerLife = 2;
        [SerializeField] private GameObject grenadePrefab;
        // Dec 7 set this default to 0.28, but both soldier prefabs serialize 0.335, so 0.335 is what every run used (review G-F8).
        // The faster throw comes from the playback rate; an earlier release fraction needs a visual check against the hand whip.
        [Tooltip("Fraction of the throw animation at which the grenade leaves the hand (0.335 matches C_Grenade_Toss forward whip).")]
        [SerializeField, Range(0.1f, 0.9f)] private float grenadeReleaseAt = 0.335f;
        [SerializeField] private float grenadeThrowSpeed = 18.5f;

        [Header("Death")]
        [SerializeField] private float deathCamDistance = 3.4f;
        [SerializeField] private float deathCamHeight = 1.6f;
        [SerializeField] private float droppedWeaponLifetime = 12f;

        public event Action<LR2Item> ItemEquipped;
        public event Action<SoldierController> Respawned;
        public event Action<SoldierController, DamageInfo> Died;

        // ------------------------------------------------------------------ components
        public Combatant Combatant { get; private set; }
        public Health Health { get; private set; }
        public SoldierMovement Movement { get; private set; }
        public FPSAnimator FPSAnimator { get; private set; }
        public Animator Animator { get; private set; }
        public UserInputController UserInput { get; private set; }
        public IPlayablesController Playables { get; private set; }
        public FPSCameraController CameraController { get; private set; }
        public RecoilAnimation RecoilAnimation { get; private set; }
        public RecoilPattern RecoilPattern { get; private set; }
        public Camera ViewCamera { get; private set; }
        /// <summary>B274: the body that recoil, hits, landings and blasts push; null in scripted runs.</summary>
        public LR2BodyMotion Body { get; private set; }
        /// <summary>B354: legs and hips from captured motion, null when they are switched off.</summary>
        public LR2Legs Legs { get; private set; }
        /// <summary>Knocks against walls and soldiers, null when they are switched off.</summary>
        public LR2Contact Contact { get; private set; }
        /// <summary>Poses in the air and landings (LR2Anim.Falls), or null.</summary>
        public LR2Falls Falls { get; private set; }
        /// <summary>Keeps the eye out of walls (LR2Anim.EyeWall), or null.</summary>
        public LR2EyeWall EyeWall { get; private set; }
        /// <summary>B422: how hard a moment he is in (drawn only, never for bots or shots).</summary>
        public LR2Stress Stress { get; private set; }
        /// <summary>B430: smart pressure suit on non-breathable worlds (dormant on Earth).</summary>
        public LR2Suit Suit { get; private set; }
        /// <summary>The body is in a prone pose or on the way into or out of one (LR2Item.SwapController).</summary>
        internal bool DriverInProne => DriverInProneMotion();
        /// <summary>The trigger is held on a gun that may fire.</summary>
        public bool TriggerHeld => _firePressed;
        public FPSControllerSettings Settings => settings;

        public ISoldierInputSource InputSource { get; set; }
        public bool ControlsEnabled { get; set; } = true;
        public int? PrimaryWeaponOverride { get; set; }
        public int? PrimaryScopeOverride { get; set; }
        public bool ReplayPoseBypass { get; set; }

        // ------------------------------------------------------------------ state
        public float Yaw => transform.eulerAngles.y;
        public float Pitch => _pitch;
        /// <summary>Lowest and highest pitch (degrees, down is positive).</summary>
        public Vector2 PitchLimits => new Vector2(minPitch, maxPitch);
        public Transform ViewTransform => ViewCamera != null && ViewCamera.isActiveAndEnabled ? ViewCamera.transform : EyeTransform;
        public Transform EyeTransform => eyeSocket != null ? eyeSocket : transform;
        public Vector3 AimOrigin { get; private set; }
        public Vector3 AimDirection { get; private set; }
        public bool IsAiming => _isAiming;
        public float AimBlend { get; private set; }
        /// <summary>B233: the eased ADS value of the gun in hand (the pose of the sight), or AimBlend when there is no firearm.</summary>
        public float AimEased
        {
            get
            {
                var gun = ActiveFirearm;
                return gun != null ? gun.AdsEased : AimBlend;
            }
        }
        public bool IsSprinting => Movement != null && Movement.State == SoldierMoveState.Sprinting;
        public bool IsCrouching => Movement != null && Movement.Stance == SoldierStance.Crouching;
        public bool IsProning => Movement != null && Movement.Stance == SoldierStance.Prone;
        public bool IsReloading => ActiveFirearm != null && ActiveFirearm.IsReloading;
        public bool IsDead => Health != null && !Health.IsAlive;
        public bool IsLocalPlayer => Combatant != null && Combatant.IsLocalPlayer;
        /// <summary>B186: True when viewed in live first-person (local player or AI vs AI Spectator Eye View).</summary>
        public bool IsViewedFirstPerson =>
            !IsDead && !LR2.World.KillcamDirector.IsPlaying &&
            (IsLocalPlayer || LR2.Game.SideBySideView.IsEyeSubject(Combatant) ||
                              (LR2.Game.SpectatorCamera.Instance != null &&
                               LR2.Game.SpectatorCamera.Instance.CurrentView == LR2.Game.SpectatorCamera.ViewMode.Eye &&
                               LR2.Game.SpectatorCamera.Target == Combatant));
        /// <summary>His own sounds are at the viewer's ears: whoever is seen through his eyes, but side by side only the half that is heard.</summary>
        public bool IsHeardFirstPerson => IsViewedFirstPerson && !LR2.Game.SideBySideView.IsMutedSubject(Combatant);
        public bool IsHeadHidden => firstPersonHidden != null && firstPersonHidden.Length > 0 &&
            firstPersonHidden[0] != null && firstPersonHidden[0].shadowCastingMode == ShadowCastingMode.ShadowsOnly;
        public bool IsSwitchingWeapon => _switching;
        /// <summary>B421: the slot in his hands, or the one a change of guns is bringing up (the quick knife not counted): for the network.</summary>
        public int HeldSlot => _switching && _melee == MeleePhase.None && _pendingIndex >= 0 ? _pendingIndex : _activeIndex;
        /// <summary>The quick knife (F) is under way: from the press until the gun comes up again.</summary>
        public bool IsQuickMelee => _melee != MeleePhase.None;
        /// <summary>How much of the time for putting the old gun away has gone (0 when no change of guns is on).</summary>
        internal float SwitchShare => _switching ? Mathf.Clamp01(1f - (_switchAt - Time.time) / Mathf.Max(0.02f, _switchSeconds)) : 0f;
        private float _switchSeconds = 0.3f;
        /// <summary>What the quick knife gives way to again (read by the drawn pose only).</summary>
        internal LR2.Weapons.LR2Item MeleeReturnItem => _meleeReturn >= 0 && _meleeReturn < _items.Count ? _items[_meleeReturn] : null;
        /// <summary>A stab is being made, with F or with the knife in hand (for the network: other players see it).</summary>
        public bool IsStabbing => _melee == MeleePhase.Draw || _melee == MeleePhase.Stab || (_melee == MeleePhase.None && ActiveItem is LR2Melee knife && knife.IsBusy);
        public bool IsInitialized => _initialized;
        /// <summary>B136: the gun is held up in Kinemation's inspect pose; 1/2/3 cycle barrel / grip / sight.</summary>
        public bool IsEditingAttachments => _editingAttachments;
        /// <summary>B218: the gun is held up in the match-countdown intro inspect pose (never blocks ADS or firing).</summary>
        public bool IsIntroInspecting => _introInspecting;
        /// <summary>B136: a grenade throw animation is playing (hands busy).</summary>
        public bool IsThrowingGrenade => _throwing;
        /// <summary>The clock of a throw, for the drawn arm (LR2BodyLife).</summary>
        public float ThrowElapsed => Time.time - _throwStart;
        public float ThrowReleaseSeconds => _throwRelease - _throwStart;
        public float ThrowSeconds => _throwEnd - _throwStart;
        /// <summary>B136: frag grenades left this life.</summary>
        public int GrenadesLeft => _grenadesLeft;
        public bool InteractTriggeredFrame { get; private set; }
        public LR2Item ActiveItem => _items.Count > 0 ? _items[_activeIndex] : null;
        public LR2Firearm ActiveFirearm => ActiveItem as LR2Firearm;
        public IReadOnlyList<LR2Item> Items => _items;
        public int ActiveSlot => _activeIndex;
        public float ScopeSensitivity => UserInput != null && _sensIndex >= 0 ? Mathf.Max(0.05f, UserInput.GetValue<float>(_sensIndex)) : 1f;
        // B155 raw look / recoil split for zero-stutter experiment telemetry (schema v6 splits pattern, view kick, and flinch)
        public Vector2 LastRawLookDelta { get; private set; }
        public Vector2 LastRecoilKickDelta { get; private set; }
        public Vector2 LastPatternRecoilDelta { get; private set; }
        public Vector2 LastViewKickDelta { get; private set; }
        public Vector2 LastFlinchDelta { get; private set; }
        public bool IsSprintOutBlocked => Time.time < _sprintOutUntil;
        public Vector2 LastMoveInput { get; private set; }
        public float LastLeanInput { get; private set; }
        public bool LastFireInput { get; private set; }

        private readonly LR2WallGate _wallGate = new LR2WallGate();
        /// <summary>The soldier leans on a wall with a gun in his hands: no shot and no sight. The knife is not held back.</summary>
        public bool WallBlocked => _wallGate.Blocked && _melee == MeleePhase.None && ActiveItem is LR2Firearm;

        /// <summary>False while sprinting or during the sprint-out / swap window, and against a wall.</summary>
        public bool CanShootNow => !IsDead && !IsSprinting && Time.time >= _sprintOutUntil && !_switching && !_throwing && !_editingAttachments && !WallBlocked && !(Movement != null && Movement.GunBusy);

        private readonly List<LR2Item> _items = new List<LR2Item>();
        private CharacterController _controller;
        private SoldierRagdoll _ragdoll;
        private RetargetProxy _proxy;
        private LR2PlayablesController _lr2Playables;
        private float _fullBodyGate, _proneGate, _slideCapGate, _sprintPoseFade;
        private float _slideClock = -1f, _slideFromBody, _slideFromSprint;   // B233: seconds into the slide's blend, and what it blends from
        // D64: sprint start/end stepped Kinemation's look, stabilisation and playables weights in one frame (1 -> 0.8 / 0.78 /
        // 0.78 and back): about a fifth of the weapon pose snapped at every sprint start and end (C25: a sprint-interrupted
        // reload moved the gun 5.6 deg in the frame after the interrupt). The weights now ease toward their targets.
        private const float SprintWeightTau = 0.06f; // ~95 % in 0.18 s
        private float _lookWeight = 1f, _stabWeight = 1f, _playablesWeight = 1f;
        private float _lookTarget = 1f, _stabTarget = 1f;
        private float _playablesWeightVelocity;
        private const float PlayablesSmoothTime = 0.07f; // ~95 % in 0.17 s, like SprintWeightTau, from rest

        // 12-22 (LR2Anim.StateFlow): one curve for everything that changes when a sprint begins or ends. The run in the spine, the gate of the
        // arms, the hold pose of the gun, look, stabilisation and the place of the carried gun each faded at a pace of their own: at the end of a
        // sprint the gun first swung out by up to 40 degrees and only then came up, and the eye was pulled back 25 cm at full speed. 95 % of
        // the way are done after 0.24 s into a sprint, 0.21 s out of it, 0.18 s for a soldier who wants to fight; the gun is up sooner than before.
        private const float SprintOutTau = 0.045f, FightOutTau = 0.038f, StopTau = 0.065f;     // the walk goes on, he shoots or aims, he stands
        private const float WallAheadSeconds = 0.30f;   // about what the run takes to leave the arms
        private bool _wallInWay;
        private Vector3 _wallInWayAt;
        private const float SprintArms = 0.22f;     // share of the gun's hold pose a sprint takes out of the arms; a slide or prone takes all
        private const float LeanTau = 0.060f;       // 95 % in 0.28 s (before 0.43 s, but at full speed in the first frame)
        private LR2Glide _sprintGlide, _gateGlide, _armsGlide = new LR2Glide(1f), _leanGlide, _throwArms;
        private float _bodyArms = SprintArms, _slideFromArms;
        private DrivenInput _armsInput, _lookInput, _stabInput, _leanInput;
        /// <summary>0..1: how much of the sprint is in the body and in the hands in this frame.</summary>
        public float SprintShare => Mathf.Clamp01(_sprintGlide.x);

        /// <summary>The IK motion most recently linked for this soldier (equip, aim, stop, lean...) and when; read by QA traces.</summary>
        public string LastIkMotion { get; private set; } = "";
        public float LastIkMotionTime { get; private set; }

        /// <summary>FullBodyWeight as LR2 applies it (D57): the Animator curve, but only while sprinting, prone or sliding.</summary>
        public float FullBodyWeightEffective { get; private set; }
        /// <summary>ProneWeight as LR2 applies it (D57): the Animator curve, but only while prone or in a prone transition.</summary>
        public float ProneWeightEffective { get; private set; }
        private Transform _weaponBone;
        private SoldierInput _input = SoldierInput.Empty;
        private int _activeIndex;
        private bool _isAiming;
        private bool _firePressed;
        private bool _prevSprintInput;
        private bool _switching;
        private int _pendingIndex = -1;
        private enum MeleePhase { None, Draw, Stab, Return }
        private MeleePhase _melee;
        private int _meleeReturn;                       // the slot that comes back after the stab
        internal const float MeleeSwapSeconds = 0.13f;   // the gun goes down, and later the knife
        private float _switchAt;
        private float _lastSwitchTime = -10f;
        private float _sprintOutUntil;
        private float _yawAccum;
        private float _pitch;
        private float _lastLean;
        private Vector2 _flinch, _flinchVel;
        /// <summary>Share of the aim punch from a hit left for the player in live play (user 12-18 06:57).</summary>
        private const float PlayerAimPunch = 0.1f;
        private Vector2 _kick, _kickApplied;
        private int _sensIndex = -1;
        private bool _initialized;
        private float _nextHurtVoiceAt;
        private IkMotionLayerSettings _runtimeAimingMotion, _runtimeAimingMotionOut;
        // B136: Kinemation demo features
        private bool _editingAttachments;
        private bool _introInspecting;
        // B233 (12-15): the countdown pose is two clips, C_Rifle_InspectStart (1.9 s) and C_Rifle_InspectEnd (3.63 s, left at
        // 80 % with a 0.2 s blend). Both are played so that the gun is back at the hip when the match begins.
        public const float IntroInspectStartSeconds = 1.9f;
        public const float IntroInspectEndSeconds = 3.1f;
        private float _introTailUntil = -1f;   // the return clip is still playing until then
        private float _introSpeed = 1f;
        private bool _introSpeedOn;
        private bool _throwing, _grenadeReleased;
        private float _throwStart, _throwEnd, _throwRelease;
        private int _grenadesLeft;
        private GameObject _heldGrenade;
        private int _inspectLayer = -2;

        // death cam / weapon drop
        private Transform _camParent;
        private Vector3 _camLocalPos;
        private Quaternion _camLocalRot;
        private bool _hasCamBindPose;
        private Combatant _killer;
        private Vector3 _deathPos;
        // B272 (user 12-17 20:25: "it sholuld feel like my soldier is dying and on the floor. as the ragdol gets on the floor."):
        // the view of the dying soldier stays in the eyes and goes down with the body
        private Transform _deathHead;
        private Vector3 _deathEyeOffset;
        private Quaternion _deathEyeTurn;
        private float _deathHeadTop;
        private static bool? s_deathEyes;
        private static bool DeathEyes => s_deathEyes ??= (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2DeathVision")) && !LR2RunFlags.HasFlag("-lr2DeathCamOld");
        /// <summary>0..1: how far the head of the own dead soldier has come down to the floor. 0 while alive and with the old death camera.</summary>
        public float DeathFall { get; private set; }
        private GameObject _droppedWeapon;
        public GameObject DroppedWeapon => _droppedWeapon;

        private static readonly int FullBodyWeightHash = Animator.StringToHash("FullBodyWeight");
        private static readonly int SprintPoseWeightHash = Animator.StringToHash("SprintPoseWeight");
        // Default state of every Animator layer, for both Kinemation controllers (full paths, so each only matches its own
        // layer): humanoid driver = Base Layer, TurnInPlace, IK; B136 generic robot = Locomotion, TurnInPlace, InAir, IK, AdditiveIK.
        private static readonly int[] DefaultStateHashes =
        {
            Animator.StringToHash("Base Layer.Standing"), Animator.StringToHash("Locomotion.Standing"), Animator.StringToHash("TurnInPlace.Empty"),
            Animator.StringToHash("InAir.Empty"), Animator.StringToHash("IK.Standing"), Animator.StringToHash("AdditiveIK.Empty")
        };
        private static readonly int SlideHash = Animator.StringToHash("Sliding");
        private static readonly int StandingStateHash = Animator.StringToHash("Standing"), CrouchingStateHash = Animator.StringToHash("Crouching");
        private static readonly int CrouchingBoolHash = Animator.StringToHash("Crouching");
        private bool _wasSliding, _slideRose;
        private float _slideCap = 0.4f;
        private static readonly float SmoothSlideArms = LR2RunFlags.Number("-lr2SlideArms", 0f);     // the clip throws the arms back: a smooth slide holds the gun as a walk does
        private static float SlideIn => LR2RunFlags.Number("-lr2SlideIn", 0.14f);
        private static float SlideFrom => LR2RunFlags.Number("-lr2SlideFrom", 0.12f);
        private static readonly int ProneWeightHash = Animator.StringToHash("ProneWeight");
        private static readonly int InspectStartHash = Animator.StringToHash("AdditiveIK.InspectStart");
        private static readonly int InspectEndHash = Animator.StringToHash("AdditiveIK.InspectEnd");
        private static readonly int InspectEmptyHash = Animator.StringToHash("AdditiveIK.Empty");
        // prone tree / transitions of the humanoid driver and of the generic robot (B136)
        private static readonly int[] ProneMotionHashes =
        {
            Animator.StringToHash("Base Layer.ProneTree"), Animator.StringToHash("Base Layer.C_CrouchToProne_Humanoid"),
            Animator.StringToHash("Base Layer.C_ProneToCrouch_Humanoid"),
            Animator.StringToHash("Locomotion.Prone"), Animator.StringToHash("Locomotion.C_CrouchToProne"),
            Animator.StringToHash("Locomotion.C_ProneToCrouch")
        };
        /// <summary>Seconds for the FullBodyWeight / ProneWeight gates to open or close (D57).</summary>
        private const float CurveGateSeconds = 0.25f;
        private const float SlideBlendSeconds = 0.30f;   // B233: with a soft start; a straight ramp moved the gun 7 deg in its first 10 ms
        private const float SlideEaseSeconds = 0.22f; // B233: sprint carry to slide carry; in one frame it was a jump of 8 deg and 5 cm
        private const float ProneFullBodySeconds = 0.3f;

        // ------------------------------------------------------------------ lifecycle
        private void Awake()
        {
            Combatant = GetComponent<Combatant>();
            Health = GetComponent<Health>();
            Movement = GetComponent<SoldierMovement>();
            FPSAnimator = GetComponent<FPSAnimator>();
            Animator = GetComponent<Animator>();
            UserInput = GetComponent<UserInputController>();
            EnsureLR2Playables();
            Playables = GetComponent<IPlayablesController>();
            RecoilAnimation = GetComponent<RecoilAnimation>();
            RecoilPattern = GetComponent<RecoilPattern>();
            _controller = GetComponent<CharacterController>();
            _ragdoll = GetComponent<SoldierRagdoll>();
            _proxy = GetComponent<RetargetProxy>();
            CaptureRigRest();
            ViewCamera = GetComponentInChildren<Camera>(true);
            if (ViewCamera != null && ViewCamera.transform.parent != null)
            {
                _camParent = ViewCamera.transform.parent;
                _camLocalPos = ViewCamera.transform.localPosition;
                _camLocalRot = ViewCamera.transform.localRotation;
                _hasCamBindPose = true;
            }
            if (InputSource == null) InputSource = GetComponent<ISoldierInputSource>();

            if (Health != null)
            {
                Health.Damaged += OnDamaged;
                Health.Died += OnDied;
            }
            if (GetComponent<PainVoice>() == null) gameObject.AddComponent<PainVoice>();
            Stress = TryGetComponent(out LR2Stress stress) ? stress : gameObject.AddComponent<LR2Stress>();
            Suit = TryGetComponent(out LR2Suit suit) ? suit : gameObject.AddComponent<LR2Suit>();
        }

        // B422: after every Update, before anything that draws him (order 0 and later)
        private void LateUpdate()
        {
            if (_initialized) Stress.Advance(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (Health != null)
            {
                Health.Damaged -= OnDamaged;
                Health.Died -= OnDied;
            }
            LR2.FX.LR2Dismember.Restore(this);
            LR2Execution.OnSoldierReset(this);
            LR2Settings.Changed -= OnSettingsChanged;
            ClearHeldGrenade();
            if (_droppedWeapon != null) Destroy(_droppedWeapon);
            foreach (var shell in _shells.Values) DestroyShell(shell);
            _shells.Clear();
            if (_runtimeAimingMotion != null) Destroy(_runtimeAimingMotion);
            if (_runtimeAimingMotionOut != null) Destroy(_runtimeAimingMotionOut);
            if (_selectorMotion != null) Destroy(_selectorMotion);
            if (_throwMotion != null) Destroy(_throwMotion);
            foreach (var m in _ownMotions.Values) if (m != null) Destroy(m);
            foreach (var m in _quickMotions.Values) if (m != null) Destroy(m);
            _quickMotions.Clear();
            _ownMotions.Clear();
        }

        private void OnSettingsChanged()
        {
            if (!_initialized) return;
            if (ActiveItem != null) ActiveItem.UpdateFieldOfView(_isAiming);
        }

        // Animation event receiver for shared KINEMATION / FPS animator toss clips on bots & player
        public void SetActionActive(AnimationEvent _) { }

        private float ActiveViewportAspect =>
            Camera.main != null && Camera.main.aspect > 0.1f ? Camera.main.aspect
            : (ViewCamera != null && ViewCamera.aspect > 0.1f ? ViewCamera.aspect : 16f / 9f);

        private void Start()
        {
            ConfigureRole();
            if (ViewCamera != null) ViewCamera.fieldOfView = LR2Settings.VerticalFov(LR2Settings.FieldOfView, ActiveViewportAspect);
            if (FPSAnimator != null) FPSAnimator.Initialize();
            CameraController = ViewCamera != null && ViewCamera.gameObject.activeInHierarchy ? ViewCamera.GetComponent<FPSCameraController>() : null;
            if (CameraController != null)
            {
                // 12-26: its blend starts from an empty rotation (0,0,0,0) until the first camera motion has run; a tactical reload begins at speed
                // zero, so the first one of a match showed the soldier's own chest from above for one frame
                ClearCameraPlayback(CameraController);
                var fovField = typeof(FPSCameraController).GetField("fovSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fovField != null && fovField.FieldType == typeof(float))
                {
                    float cur = (float)fovField.GetValue(CameraController);
                    if (cur < 8f) fovField.SetValue(CameraController, 8f);
                }
            }
            if (GetComponent<WeaponAntiClip>() == null) gameObject.AddComponent<WeaponAntiClip>();
            LR2Settings.Changed += OnSettingsChanged;

            var rig = GetComponentInChildren<KRigComponent>();
            if (rig != null && settings != null) _weaponBone = rig.GetRigTransform(settings.weaponBone);
            if (_weaponBone == null) _weaponBone = transform;
            if (LR2BodyMotion.Enabled)
            {
                // the soldiers of the menu are copies of one that already had a body
                Body = TryGetComponent(out LR2BodyMotion body) ? body : gameObject.AddComponent<LR2BodyMotion>();
                Body.Configure(this, _weaponBone);
            }
            if (LR2Anim.Legs)
            {
                Legs = TryGetComponent(out LR2Legs legs) ? legs : gameObject.AddComponent<LR2Legs>();
                Legs.Configure(this);
            }
            if (LR2Anim.Falls)
            {
                Falls = TryGetComponent(out LR2Falls falls) ? falls : gameObject.AddComponent<LR2Falls>();
                Falls.Configure(this, _weaponBone);
            }
            if (LR2Anim.SmoothSlide)
            {
                var slide = TryGetComponent(out LR2SlidePose had) ? had : gameObject.AddComponent<LR2SlidePose>();
                slide.Configure(this, _weaponBone);
            }
            if (LR2Anim.EyeWall)
            {
                EyeWall = TryGetComponent(out LR2EyeWall eyeWall) ? eyeWall : gameObject.AddComponent<LR2EyeWall>();
                EyeWall.Configure(this);
            }
            if (LR2Anim.Bumps)
            {
                Contact = TryGetComponent(out LR2Contact contact) ? contact : gameObject.AddComponent<LR2Contact>();
                Contact.Configure(this);
            }
            // B136: LR2Bones also resolves the generic Kinemation robot (GetBoneTransform only works on humanoid avatars)
            if (eyeSocket == null)
            {
                var head = LR2Bones.Get(Animator, HumanBodyBones.Head);
                eyeSocket = head != null ? head : (ViewCamera != null ? ViewCamera.transform : transform);
            }
            if (Combatant != null && Combatant.EyePoint == null)
            {
                Transform head = LR2Bones.Get(Animator, HumanBodyBones.Head);
                Transform chest = LR2Bones.Get(Animator, HumanBodyBones.Chest);
                Combatant.SetAimPoints(ViewCamera != null && IsLocalPlayer ? ViewCamera.transform : eyeSocket, head, chest);
            }

            InitializeMovement();
            InitializeWeapons();
            _grenadesLeft = grenadesPerLife; // B136
            _sensIndex = UserInput != null ? UserInput.GetPropertyIndex("SensitivityMultiplier") : -1;
            _pitch = 0f;
            _yawAccum = transform.eulerAngles.y;
            EquipImmediate(0);
            LR2.FX.LR2Dismember.Prewarm(this);
            _initialized = true;
            if (_lateKind != LR2.Weapons.Special.SpecialWeaponKind.None) { GrantPickupWeapon(_lateKind, _lateAmmo); _lateKind = LR2.Weapons.Special.SpecialWeaponKind.None; }
            GameEvents.RaiseSpawned(Combatant);
        }

        /// <summary>Hides the head/helmet meshes (shadows stay) - used by the killcam when looking through this soldier's eyes.</summary>
        public void SetHeadHidden(bool hidden)
        {
            foreach (var r in firstPersonHidden)
                if (r != null) r.shadowCastingMode = hidden ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (TryGetComponent<LR2SpaceSuit>(out var space)) space.HeadHidden(hidden);   // B430: at once, not a frame later
        }

        /// <summary>First person (local player) vs third person (bots): keep ViewCamera GO active so Kinemation drives FP view on bots too (B186).</summary>
        private void ConfigureRole()
        {
            bool local = IsLocalPlayer;
            if (ViewCamera != null)
            {
                ViewCamera.gameObject.SetActive(true);
                ViewCamera.enabled = local;
                if (!local && ViewCamera.CompareTag("MainCamera")) ViewCamera.tag = "Untagged";
                ViewCamera.nearClipPlane = OwnNear;
                var listener = ViewCamera.GetComponent<AudioListener>();
                if (listener != null) listener.enabled = local;
                if (ViewCamera.GetComponent<BodycamRig>() == null) ViewCamera.gameObject.AddComponent<BodycamRig>();
            }

            SetHeadHidden(local || IsViewedFirstPerson);

            if (local)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void InitializeMovement()
        {
            // 12-22: a small step down (SoldierMovement.StepsDown) is no jump; its landing is felt through Landed, by body, camera and gun
            Movement.onJump = () => { if (!Movement.StepsDown) PlayTransitionMotion(settings != null ? settings.jumpingMotion : null); };
            // a graded landing has its own pose (LR2Falls): the jump motion of the gun would be a second dip
            Movement.onLanded = () => { if (!Movement.StepsDown && Movement.LandGrade == LandGrade.None && Movement.State != SoldierMoveState.Rolling) PlayTransitionMotion(settings != null ? settings.jumpingMotion : null); };
            Movement.LandedGraded += (grade, drop) =>
            {
                // another PC's soldier shows the reload the network says
                if (grade == LandGrade.Heavy && Movement.DriveMode != SoldierMovement.Drive.External && ActiveFirearm != null && ActiveFirearm.IsReloading)
                    ActiveFirearm.InterruptReload();
            };
            Movement.Rolled += () =>
            {
                if (Movement.DriveMode != SoldierMovement.Drive.External && ActiveFirearm != null && ActiveFirearm.IsReloading)
                    ActiveFirearm.InterruptReload();
            };
            Movement.onCrouch = () => PlayTransitionMotion(settings != null ? settings.crouchingMotion : null);
            Movement.onUncrouch = () => PlayTransitionMotion(settings != null ? settings.crouchingMotion : null);
            Movement.onProneStarted = () => PlayTransitionMotion(settings != null ? settings.crouchingMotion : null);
            Movement.onProneEnded = () => PlayTransitionMotion(settings != null ? settings.crouchingMotion : null);
            Movement._proneActionCondition = () => !_switching && !IsDead;
            Movement.onSprintStarted = OnSprintStarted;
            Movement.onSprintEnded = OnSprintEnded;
            Movement.onSlideStarted = () =>
            {
                // B233: 0.2 of the running clip was only 0.11 s, the gun swung 50 degrees in it. The smooth slide is at its peak speed after
                // 0.12 s, so there body and speed arrive together with 0.18 s.
                // Film 12-24: its first frames stand up straight, out of the forward lean of a sprint that was a hop of 17 cm before the
                // drop. The smooth slide goes in where the clip already goes down.
                if (Animator != null)
                {
                    if (Movement.SmoothSliding) Animator.CrossFadeInFixedTime(SlideHash, SlideIn, 0, SlideFrom);
                    else Animator.CrossFadeInFixedTime(SlideHash, 0.26f);
                }
                var s = LR2CommonSounds.Instance;
                if (s != null) LR2Audio.PlayAt(s.slide, transform.position);
            };
            // The stop lurch (a 1.2 s roll of up to 9 deg) is for a moving soldier at the hip. In ADS it replaced the aiming motion
            // and kept the sight 50-65 px off target for half a second after a sprint (11-27), so a soldier who is aiming skips it.
            Movement.onStopMoving = () => { if (!_isAiming) PlayTransitionMotion(settings != null ? settings.stopMotion : null); };
            Movement._sprintActionCondition = () => !_switching && !IsDead && (ActiveFirearm == null || ActiveFirearm.AllowsSprint);
            Movement._slideActionCondition = () => !_switching && !IsDead && (ActiveFirearm == null || ActiveFirearm.AllowsSprint);
            Movement.Jumped += () =>
            {
                var s = LR2CommonSounds.Instance;
                if (s != null) LR2Audio.PlayAt(s.jump, transform.position);
            };
            Movement.MantleStarted += () =>
            {
                var s = LR2CommonSounds.Instance;
                if (s != null) LR2Audio.PlayAt(s.mantle, transform.position);
            };
            Movement.Landed += speed =>
            {
                var s = LR2CommonSounds.Instance;
                if (s != null && speed > 4f) LR2Audio.PlayAt(s.land, transform.position, Mathf.Clamp01(speed / 12f));
                // B274: the body takes the landing now (LR2BodyMotion), for everybody
                if (Body == null && (IsLocalPlayer || IsViewedFirstPerson) && speed > 6f) AddViewKick(new Vector2(0f, Mathf.Min(speed * 0.25f, 3f)));
            };
        }

        /// <summary>B60e, picture runs: puts another rifle into this soldier's hands.</summary>
        internal void CheckGiveGun(int choice)
        {
            foreach (var item in _items) if (item != null) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
            foreach (var shell in _shells.Values) DestroyShell(shell);
            _shells.Clear();
            PrimaryWeaponOverride = choice;
            _activeIndex = 0;
            InitializeWeapons();
            EquipImmediate(0);
        }

        private void InitializeWeapons()
        {
            _items.Clear();
            if (settings == null || settings.weaponPrefabs == null) return;

            // Loadout slots: weaponPrefabs holds [0:Mk18, 1:Mk23, 2:AK12, 3:AK74N, 4:FAL, 5:Knife, 6:Torch, 7:SVD].
            // Slot 0 = the chosen primary rifle (default MK18), 1 = MK23 sidearm, 2 = knife (key 3) (B136). The torch (prefab 6) is
            // no longer carried (B334, user 12-19: "Remove the torch from the selection").
            var spawnList = new List<GameObject>(4);
            if (settings.weaponPrefabs.Count >= 2)
            {
                int[] rifleSlotMap = { 0, 2, 3, 4, 7 };
                int choice = PrimaryWeaponOverride ?? (IsLocalPlayer ? LR2.Game.LR2Session.SelectedPrimaryWeapon : 0);
                // offline some bots carry a roster gun, and with special weapons in the loadout some carry one of those
                // (over the network the lobby's ids decide)
                if (!PrimaryWeaponOverride.HasValue && !IsLocalPlayer && Combatant != null && Combatant.IsBot && LR2.Net.NetGame.Instance == null)
                {
                    if (LR2.Weapons.Roster.LR2RosterGuns.BotsMayCarry) choice = LR2.Weapons.Roster.LR2RosterGuns.NextBotChoice(choice);
                    if (LR2.Game.LR2Session.SpecialLoadoutEnabled) choice = LR2.Weapons.Special.LR2SpecialWeapons.NextBotChoice(choice);
                }
                // B354, checks: -lr2CheckGun n gives the player that gun without touching the saved choice
                if (IsLocalPlayer && LR2RunFlags.IsAutomatedRun && LR2RunFlags.HasFlag("-lr2CheckGun")) choice = (int)LR2RunFlags.Number("-lr2CheckGun", choice);
                // study sessions and Turing tests play with the pack's guns only, whatever was saved or recorded
                if (choice >= LR2.Game.LR2Session.ClassicWeaponCount && (LR2.Game.ExperimentSessionRunner.IsSessionActive || LR2.Game.TuringTestRunner.IsSessionActive)) choice = 1;
                var rosterGun = LR2.Weapons.Roster.LR2RosterGuns.FromPrimaryIndex(choice);
                var specialKind = LR2.Game.LR2Session.SpecialLoadoutEnabled
                    ? LR2.Weapons.Special.LR2SpecialWeapons.FromPrimaryIndex(choice)
                    : LR2.Weapons.Special.SpecialWeaponKind.None;
                if (specialKind != LR2.Weapons.Special.SpecialWeaponKind.None)
                {
                    int donorIdx = LR2.Weapons.Special.LR2SpecialWeapons.DonorPrefabIndex(specialKind);
                    if (donorIdx < settings.weaponPrefabs.Count && settings.weaponPrefabs[donorIdx] != null)
                    {
                        var specGun = LR2.Weapons.Special.LR2SpecialGunBuilder.BuildRuntimeGun(specialKind, settings.weaponPrefabs[donorIdx], _weaponBone, false);
                        if (specGun != null) _items.Add(specGun);
                    }
                }
                else if (rosterGun != LR2.Weapons.Roster.RosterGun.None)
                {
                    int donorIdx = LR2.Weapons.Roster.LR2RosterGuns.DonorPrefabIndex(rosterGun);
                    if (donorIdx < settings.weaponPrefabs.Count && settings.weaponPrefabs[donorIdx] != null)
                    {
                        var made = LR2.Weapons.Roster.LR2RosterBuilder.BuildRuntimeGun(rosterGun, settings.weaponPrefabs[donorIdx], _weaponBone);
                        if (made != null)
                        {
                            if (IsLocalPlayer || PrimaryScopeOverride.HasValue)
                                made.SetConfiguredScopeChoice(LR2.Weapons.Roster.LR2RosterBuilder.ScopeFor(rosterGun, PrimaryScopeOverride ?? LR2.Game.LR2Session.SelectedPrimaryScope));
                            else made.SetConfiguredScopeChoice(LR2.Weapons.Roster.LR2RosterBuilder.ScopeFor(rosterGun, 1));
                            _items.Add(made);
                        }
                    }
                }
                else
                {
                    int primaryIdx = choice >= 0 && choice < rifleSlotMap.Length && rifleSlotMap[choice] < settings.weaponPrefabs.Count
                        ? rifleSlotMap[choice]
                        : 0;
                    if (settings.weaponPrefabs[primaryIdx] != null) spawnList.Add(settings.weaponPrefabs[primaryIdx]);
                }
                if (settings.weaponPrefabs[1] != null) spawnList.Add(settings.weaponPrefabs[1]);
                for (int extra = 5; extra < settings.weaponPrefabs.Count && extra <= 5; extra++)
                    if (settings.weaponPrefabs[extra] != null) spawnList.Add(settings.weaponPrefabs[extra]);
            }
            else
            {
                foreach (var p in settings.weaponPrefabs)
                    if (p != null) spawnList.Add(p);
            }

            bool allowPrimaryScopeChoice = settings.weaponPrefabs.Count >= 2;
            for (int i = 0; i < spawnList.Count; i++)
            {
                var prefab = spawnList[i];
                if (prefab == null) continue;
                var go = Instantiate(prefab, transform.position, Quaternion.identity);
                var t = go.transform;
                t.SetParent(_weaponBone, false);
                t.localPosition = Vector3.zero;
                t.localRotation = Quaternion.identity;
                var item = go.GetComponent<LR2Item>();
                if (item == null)
                {
                    Debug.LogWarning($"[LR2] Weapon prefab {prefab.name} has no LR2Item component.");
                    Destroy(go);
                    continue;
                }
                int scopeChoice = PrimaryScopeOverride ?? LR2.Game.LR2Session.SelectedPrimaryScope;
                if (allowPrimaryScopeChoice && i == 0 && _items.Count == 0 && (IsLocalPlayer || PrimaryScopeOverride.HasValue) && item is LR2Firearm primaryGun)
                    primaryGun.SetConfiguredScopeChoice(scopeChoice);
                _items.Add(item);
                go.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ update
        /// <summary>
        /// B125 A/B switch: <c>-lr2NoItemReset</c> restores the old behaviour, where LR2's after-animation edits of the visible
        /// gun stay on its transform into the next frame and Kinemation reads them back (the bench then reproduces the bug).
        /// </summary>
        public static readonly bool ItemFeedbackReset = Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoItemReset") < 0;
        /// <summary>B125 telemetry: how far LR2's after-animation edits had moved the visible gun off its Kinemation pose (m), read before the reset.</summary>
        public float LastItemFeedbackOffset { get; private set; }
        /// <summary>B125 telemetry: the same edit as an angle (deg).</summary>
        public float LastItemFeedbackAngle { get; private set; }

        /// <summary>
        /// B125 (user 11-19: "ADSing going wild ... during ADS, when I hit other obstacles, and maybe death"). The visible gun is a
        /// child of the driver's IK WeaponBone, and LR2 edits it after Kinemation every frame (RetargetProxy: eye-plane push, flip
        /// guard, reload bridge, prone tuck). Those edits are for the rendered frame only, but they stayed on the transform until
        /// WeaponAntiClip's LateUpdate, and Kinemation's ADS layer reads the gun's aim point from the transforms in Update
        /// (AdsLayerJob.UpdatePlayableJobData -> GetLocalAimPoint) before that. So every edit came back one frame later as an aim
        /// point offset that ADS "corrected" by moving the weapon bone the other way, and the next edit grew to undo that: near
        /// an obstacle in ADS (wall tuck pulls the gun back, eye-plane push shoves it forward) the loop has a gain of 1 and runs away.
        /// Runs before FPSAnimator.Update (order 0), so Kinemation always sees the gun at its own pose.
        /// </summary>
        private void ResetItemBeforeKinemation()
        {
            var item = ActiveItem;
            if (item == null) { LastItemFeedbackOffset = LastItemFeedbackAngle = 0f; return; }
            var t = item.transform;
            LastItemFeedbackOffset = t.localPosition.magnitude;
            LastItemFeedbackAngle = Quaternion.Angle(Quaternion.identity, t.localRotation);
            if (!ItemFeedbackReset) return;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
        }

        /// <summary>A dead soldier turns nothing and presses nothing: the match log and the input display read these, and until 12-21
        /// they showed the last living frame until the respawn.</summary>
        private void ClearLastInput()
        {
            LastRawLookDelta = LastRecoilKickDelta = LastPatternRecoilDelta = LastViewKickDelta = LastFlinchDelta = LastMoveInput = Vector2.zero;
            LastLeanInput = 0f;
            LastFireInput = false;
        }

        private void Update()
        {
            if (!_initialized) return;
            if (Body != null) Body.TakeZoomOff();
            ResetItemBeforeKinemation();
            if (_rigAgain)
            {
                _rigAgain = false;
                if (!IsDead) RigToRest();
            }

            if (IsDead)
            {
                ClearLastInput();
                if (IsLocalPlayer) UpdateDeathCam();
                return;
            }

            if (ControlsEnabled && InputSource != null) InputSource.GetInput(this, ref _input);
            else
            {
                bool keepLook = InputSource != null && IsLocalPlayer;
                Vector2 look = Vector2.zero;
                if (keepLook)
                {
                    InputSource.GetInput(this, ref _input);
                    look = _input.look;
                }
                _input.ClearAll();
                _input.look = look;
            }
            if (LR2.Game.MatchManager.IsAimLabActive)
            {
                // Stationary shooting practice: no movement, no stance shifts, no grenades.
                _input.move = Vector2.zero;
                _input.sprint = false;
                _input.jump = false;
                _input.crouch = false;
                _input.crouchHold = false;
                _input.prone = false;
                _input.slide = false;
                _input.grenade = false;
                _input.melee = false;
                _grenadesLeft = 0;
            }

            if (_deferredMotion != null && Time.frameCount - _lifeStartFrame >= 2)
            {
                var motion = _deferredMotion;
                _deferredMotion = null;
                PlayTransitionMotion(motion);
            }
            if (LR2Execution.IsAttacker(this)) LR2Execution.TickAttackerInput(this, ref _input);
            UpdateLook();
            UpdateAim(); // before the gun ticks: a shot fired this frame must use this frame's look, not last frame's
            UpdateActions();
            UpdateWeaponSwitch();
            PrepareAhead();
            if (LR2Anim.StateFlow) StepSprint(Time.deltaTime);
            StepSlideRise();
            if (ActiveItem != null) ActiveItem.Tick(Time.deltaTime);

            UpdateBodyCurveGates();
            float fullBody = FullBodyWeightEffective;
            float playablesTarget = IsSprinting ? Mathf.Max(0.78f, 1f - fullBody * 0.22f) : (1f - fullBody);
            float ease = 1f - Mathf.Exp(-Time.deltaTime / SprintWeightTau);
            // 11-27: when a sprint ends the target drops from 0.78 to about 0 while the sprint pose fades, then climbs back to
            // 1. An exponential ease starts that drop at full speed, so the gun lurched 4 cm in the first frame of every sprint
            // stop. A critically damped spring follows the same target in about the same time but starts from rest.
            _playablesWeight = Mathf.SmoothDamp(_playablesWeight, playablesTarget, ref _playablesWeightVelocity, PlayablesSmoothTime);
            _lookWeight = Mathf.Lerp(_lookWeight, _lookTarget, ease);
            _stabWeight = Mathf.Lerp(_stabWeight, _stabTarget, ease);
            if (LR2Anim.StateFlow) FlowWeights(Time.deltaTime);
            else if (UserInput != null)
            {
                UserInput.SetValue(FPSANames.PlayablesWeight, _playablesWeight);
                UserInput.SetValue("LookLayerWeight", _lookWeight);
                UserInput.SetValue(FPSANames.StabilizationWeight, _stabWeight);
            }

            float adsTime = ActiveFirearm != null ? ActiveFirearm.AdsTransitionTime : 0.15f;
            AimBlend = Mathf.MoveTowards(AimBlend, _isAiming ? 1f : 0f, Time.deltaTime / adsTime);
            Movement.IsAimingSlowdown = _isAiming;

            LastMoveInput = _input.move;
            LastLeanInput = _input.lean;
            LastFireInput = _input.fire;
            InteractTriggeredFrame = _input.interact;
            InputConsumed?.Invoke(this, _input);
            _input.ResetOneShots();
        }

        /// <summary>B320: raised at the end of each update with the input that was used, also when controls are off (then
        /// it is empty). The network code turns it into the command for this frame.</summary>
        public event Action<SoldierController, SoldierInput> InputConsumed;
        internal GameObject GrenadePrefab => grenadePrefab;
        /// <summary>B320: true on a PC that does not decide for this soldier's grenades (a client): the throw plays, the
        /// server makes the grenade.</summary>
        public static bool NetGrenadesFromServer;
        /// <summary>B320: sets the frag count from the server.</summary>
        public void SetGrenadesLeft(int count) => _grenadesLeft = Mathf.Max(0, count);
        /// <summary>B320: a client's copy of a grenade that the server threw (it explodes for show; damage comes from the server).</summary>
        public LR2Grenade NetThrowGrenade(Vector3 spawn, Vector3 velocity) => LR2Grenade.Throw(grenadePrefab, Combatant, spawn, velocity);

        /// <summary>
        /// Shot ray for this frame: from the eye (the camera, as it was last rendered; in ADS that is the sight) along the
        /// look direction the camera will render this frame. Bullets therefore land on the screen centre, which is where
        /// Kinemation's ADS layer puts the sight.
        /// </summary>
        private void UpdateAim()
        {
            Quaternion view = Quaternion.Euler(_pitch, transform.eulerAngles.y, 0f);
            AimDirection = view * Vector3.forward;
            bool hasDrivenCam = ViewCamera != null && ViewCamera.gameObject.activeInHierarchy && CameraController != null;
            AimOrigin = (IsLocalPlayer || hasDrivenCam) && ViewCamera != null ? ViewCamera.transform.position : EyeTransform.position;
            // getting up at a wall the camera is still on its way back out of it (LR2EyeWall): the round leaves from where the eye belongs
            if (IsLocalPlayer && EyeWall != null) AimOrigin += EyeWall.Owed;
            if (IsLocalPlayer) AimOrigin += LR2Execution.EyeOwed(this);
            // SoldierMovement moves the body after this (default order), so the eye is still where last frame left it:
            // at a 5 m/s strafe that put the shot about 8 cm behind the rendered crosshair. Shoot from where it will be.
            if (Movement != null && !ReplayPoseBypass) AimOrigin += Movement.Velocity * Time.deltaTime;
            // Local player only. Applying it to a bot while a spectator watches it in Eye view (B186/Dec 7) changed that
            // bot's real shot direction by up to 3.5 deg only while it was watched, so spectating altered the match.
            if (IsLocalPlayer && AimBlend > 0.01f)
            {
                // B314 (hud60): the round leaves along the sight as the player last saw it, moved on only by the player's own turn
                // in this frame. The climb and recovery of the recoil that the look takes in the same frame come after the picture
                // the player fired at: carried along, they put quick SVD follow-ups 0.1 to 0.2 deg (10 to 20 cm at 55 m) below the
                // dot that was on the target when the trigger was pulled.
                Quaternion seen = ShotFromSeenSight
                    ? Quaternion.Euler(Mathf.Clamp(_pitch - LastRecoilKickDelta.y, minPitch, maxPitch), transform.eulerAngles.y - LastRecoilKickDelta.x, 0f)
                    : view;
                AimDirection = Body != null ? FollowDrawnSight(seen, AimDirection) : FollowSight(view, AimDirection);
            }
            if (Combatant != null) Combatant.ViewDirection = AimDirection;
        }

        /// <summary>B314: aimed rounds leave along the sight as last drawn plus the player's own turn (not the recoil's). Live play;
        /// <c>-lr2ShotSeen</c> in automated runs, <c>-lr2ShotLook</c> for the old way (the whole look change of the frame).</summary>
        private static bool ShotFromSeenSight => s_shotFromSeen ??= !LR2RunFlags.HasFlag("-lr2ShotLook") &&
                                                                     (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ShotSeen"));
        private static bool? s_shotFromSeen;

        private const float MaxDrawnSightDegrees = 8f;

        /// <summary>
        /// B274: while aiming, the round goes where the sight pointed in the picture the player fired at: along the mark, the front
        /// post or the cross as it was drawn, moved on by what the look has turned since then. Recoil, hits and the hands move the
        /// gun, and the gun decides; at the hip the round goes to the middle of the look.
        /// </summary>
        private Vector3 FollowDrawnSight(Quaternion view, Vector3 centre)
        {
            var gun = ActiveFirearm;
            if (gun == null || !Body.LookIsDrawn || !gun.TryGetDrawnSightLine(out Vector3 from, out Vector3 line, out bool lens)) return centre;
            gun.WithoutWeight(ref from, ref line);   // B354
            if (lens)
            {
                // the camera of a scope sits on the gun: aim at the point under its cross
                Vector3 target = from + line * 120f;
                float nearest = 200f;
                int count = Physics.RaycastNonAlloc(from, line, SightHits, 200f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = SightHits[i];
                    if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
                    if (hit.distance < nearest) { nearest = hit.distance; target = hit.point; }
                }
                Vector3 path = target - AimOrigin;
                if (path.sqrMagnitude > 0.04f) line = path.normalized;
            }
            Vector3 off = Quaternion.Inverse(Body.DrawnLook) * line;
            float angle = Vector3.Angle(Vector3.forward, off);
            if (angle > MaxDrawnSightDegrees) off = Vector3.Slerp(Vector3.forward, off, MaxDrawnSightDegrees / angle);
            float blend = AimBlend > 0.92f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.92f, AimBlend));
            return Vector3.Slerp(centre, view * off, blend).normalized;
        }

        private const float MaxSightFollowDegrees = 1.8f;
        private const float MaxOpticFollowDegrees = 3.5f;
        private static readonly RaycastHit[] SightHits = new RaycastHit[12];

        /// <summary>
        /// In ADS the shot converges onto the exact visible reticle dot / PiP scope crosshair across all attachments
        /// (HoloSight, RedDot, ACOG, 1P29, SniperScope, Iron Sights). Canted point-aiming aligns directly to screen center.
        /// </summary>
        private Vector3 FollowSight(Quaternion view, Vector3 centre)
        {
            var gun = ActiveFirearm;
            if (gun == null || gun.IsPointAiming) return centre;
            if (ViewCamera == null) return centre;

            if (gun.TryGetActiveSightRay(ViewCamera, out Vector3 sOrigin, out Vector3 sDir))
            {
                // Magnified PiP camera sits ahead on the receiver: converge bullet trajectory onto the exact world point under the crosshair.
                if (Vector3.Distance(sOrigin, ViewCamera.transform.position) > 0.025f)
                {
                    Vector3 targetPt = sOrigin + sDir * 120f;
                    float nearest = 200f;
                    int hitCount = Physics.RaycastNonAlloc(sOrigin, sDir, SightHits, 200f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < hitCount; i++)
                    {
                        var sh = SightHits[i];
                        if (sh.collider == null || sh.collider.transform.IsChildOf(transform)) continue;
                        if (sh.distance < nearest) { nearest = sh.distance; targetPt = sh.point; }
                    }
                    Vector3 converged = targetPt - AimOrigin;
                    if (converged.sqrMagnitude > 0.04f) sDir = converged.normalized;
                }

                Vector3 optOff = Quaternion.Inverse(ViewCamera.transform.rotation) * sDir;
                float optAng = Vector3.Angle(Vector3.forward, optOff);
                if (optAng > MaxOpticFollowDegrees) optOff = Vector3.Slerp(Vector3.forward, optOff, MaxOpticFollowDegrees / optAng);
                float blend = AimBlend > 0.92f ? 1f : Mathf.SmoothStep(0.12f, 0.92f, AimBlend);
                return Vector3.Slerp(centre, view * optOff, blend).normalized;
            }

            var sight = gun.ActiveAimPointTransform;
            var weaponBone = gun.transform.parent;
            if (sight == null || weaponBone == null) return centre;
            Quaternion undo = gun.KickUndo;   // B251: the kick of the last round is not where the gun is aimed
            Quaternion bone = undo * weaponBone.rotation;
            Vector3 sightDir = bone * Quaternion.Inverse(gun.RecoilKickRotation) * Quaternion.Inverse(bone) * (undo * sight.forward);
            Vector3 offset = Quaternion.Inverse(ViewCamera.transform.rotation) * sightDir;
            float angle = Vector3.Angle(Vector3.forward, offset);
            if (angle > MaxSightFollowDegrees) offset = Vector3.Slerp(Vector3.forward, offset, MaxSightFollowDegrees / angle);
            return Vector3.Slerp(centre, view * offset, Mathf.Clamp01(AimBlend)).normalized;
        }

        private void UpdateLook()
        {
            if (ReplayPoseBypass)
            {
                LastRawLookDelta = Vector2.zero;
                LastRecoilKickDelta = Vector2.zero;
                LastPatternRecoilDelta = Vector2.zero;
                LastViewKickDelta = Vector2.zero;
                LastFlinchDelta = Vector2.zero;
                if (UserInput != null)
                {
                    UserInput.SetValue(FPSANames.MouseDeltaInput, Vector4.zero);
                    UserInput.SetValue(FPSANames.MouseInput, new Vector4(_yawAccum, _pitch));
                }
                return;
            }
            float dt = Time.deltaTime;
            float deltaYaw, deltaPitch;
            if (_input.absoluteLook && _input.snapLook)
            {
                // B320: the look of a soldier that another PC plays. The angles already hold that player's recoil.
                float dYaw = Mathf.DeltaAngle(transform.eulerAngles.y, _input.aimYaw);
                float newPitch = Mathf.Clamp(_input.aimPitch, minPitch, maxPitch);
                float dPitch = newPitch - _pitch;
                LastRawLookDelta = new Vector2(dYaw, dPitch);
                LastRecoilKickDelta = Vector2.zero;
                _pitch = newPitch;
                _yawAccum += dYaw;
                transform.rotation = Quaternion.Euler(0f, _input.aimYaw, 0f);
                _flinch = Vector2.zero; _kick = Vector2.zero; _kickApplied = Vector2.zero;
                LastPatternRecoilDelta = Vector2.zero;
                LastViewKickDelta = Vector2.zero;
                LastFlinchDelta = Vector2.zero;
                if (RecoilPattern != null) RecoilPattern.GetRecoilDelta(); // keep the pattern's own state moving
                if (UserInput != null)
                {
                    UserInput.SetValue(FPSANames.MouseDeltaInput, new Vector4(dYaw, dPitch));
                    UserInput.SetValue(FPSANames.MouseInput, new Vector4(_yawAccum, _pitch));
                }
                return;
            }
            if (_input.absoluteLook)
            {
                float maxStep = maxBotTurnSpeed * dt;
                deltaYaw = Mathf.Clamp(Mathf.DeltaAngle(transform.eulerAngles.y, _input.aimYaw), -maxStep, maxStep);
                deltaPitch = Mathf.Clamp(Mathf.Clamp(_input.aimPitch, minPitch, maxPitch) - _pitch, -maxStep, maxStep);
            }
            else
            {
                deltaYaw = _input.look.x;
                deltaPitch = _input.look.y;
            }
            float rawYaw = deltaYaw, rawPitch = deltaPitch;

            // Kinemation recoil pattern (camera climb).
            float patYaw = 0f, patPitch = 0f;
            if (RecoilPattern != null)
            {
                Vector2 recoil = RecoilPattern.GetRecoilDelta();
                patYaw = recoil.x;
                patPitch = recoil.y;
            }

            // Flinch (aim punch) spring and per-shot view kick that recovers.
            _flinch = Vector2.SmoothDamp(_flinch, Vector2.zero, ref _flinchVel, 1f / Mathf.Max(0.1f, flinchRecovery));
            Vector2 kickTarget = _kick;
            _kick = Vector2.Lerp(_kick, Vector2.zero, LR2Math.Damp(kickRecovery, dt));
            Vector2 kickDelta = kickTarget - _kickApplied;
            _kickApplied = kickTarget;
            Vector2 flinchDelta = new Vector2(_flinch.x * dt * flinchRecovery, _flinch.y * dt * flinchRecovery);
            LastPatternRecoilDelta = new Vector2(patYaw, patPitch);
            LastViewKickDelta = kickDelta;
            LastFlinchDelta = flinchDelta;
            float recYaw = patYaw + kickDelta.x;
            float recPitch = patPitch + kickDelta.y;
            deltaYaw += recYaw + flinchDelta.x;
            deltaPitch += recPitch + flinchDelta.y;
            LastRawLookDelta = new Vector2(rawYaw, rawPitch);
            LastRecoilKickDelta = new Vector2(recYaw + flinchDelta.x, recPitch + flinchDelta.y);   // everything that is not the player's hand

            _pitch = Mathf.Clamp(_pitch + deltaPitch, minPitch, maxPitch);
            _yawAccum += deltaYaw;
            transform.rotation *= Quaternion.Euler(0f, deltaYaw, 0f);

            if (UserInput != null)
            {
                // Feed raw look delta so RecoilPattern recognizes pull-down compensation instead of post-recoil sum.
                UserInput.SetValue(FPSANames.MouseDeltaInput, new Vector4(rawYaw, rawPitch));
                UserInput.SetValue(FPSANames.MouseInput, new Vector4(_yawAccum, _pitch));
            }
        }

        private void UpdateActions()
        {
            var item = ActiveItem;
            bool busySwitch = _switching;

            // Firing or aiming cancels sprint, then a short sprint-out delay before the gun is up (CoD feel).
            if ((_input.fire || _input.aim) && IsSprinting)
            {
                Movement.StopSprint();
                float sprintOut = ActiveFirearm != null && ActiveFirearm.Definition != null ? ActiveFirearm.Definition.sprintToFireTime : 0.2f;
                _sprintOutUntil = Time.time + sprintOut;
            }

            Movement.SetMoveInput(_input.move);
            // B16/D40 (COD): the last press wins. Pressing sprint during a reload interrupts it (the player; bots finish
            // their reloads, as a human would); a reload started while sprinting drops the sprint until it is done.
            bool sprintPressed = _input.sprint && !_prevSprintInput;
            _prevSprintInput = _input.sprint;
            if (sprintPressed && IsReloading && IsLocalPlayer) ActiveFirearm.InterruptReload();
            Movement.SetSprintRequested(_input.sprint && !_input.fire && !_input.aim && !busySwitch && !IsReloading && _melee == MeleePhase.None);
            // a server gives these keys with the command they came in (NetGame.Server, StepCommands): judged here, before the commands of
            // this frame are stepped, a jump just after a heavy landing or out of a roll was refused that the player's PC had allowed
            bool ownKeys = Movement.DriveMode != SoldierMovement.Drive.Commands;
            if (ownKeys && _input.jump) Movement.RequestJump();
            // "Auto roll": the game presses crouch for the player just before the ground (the press is in his command, so the server's
            // rule is the same); in the air it does nothing else
            if (IsLocalPlayer && !_input.crouch && LR2Settings.AutoRoll && Movement.DriveMode == SoldierMovement.Drive.Frame &&
                Movement.LandingAhead(out float ti, out float drop) && ti < 0.25f && drop >= LR2FallCurves.RollFrom && Movement.RunsTheWayHeLooks)
                _input.crouch = true;
            if (ownKeys)
            {
                Movement.NoteCrouch(_input.crouch, _input.crouchHold);
                if (_input.crouch) Movement.RequestCrouchToggle();
                if (_input.prone) Movement.RequestProneToggle();
                // B90: hold X to crouch, tap X twice to slide (the second press crouches again, then the slide takes over)
                if (_input.crouchHold != Movement.CrouchHeld) Movement.SetCrouchHeld(_input.crouchHold);
                if (_input.slide) Movement.RequestSlide();
            }

            // Lean (Kinemation lean layer: +Z rotation = lean LEFT, so Q (-1) -> +leanAngle, E (+1) -> -leanAngle)
            if (UserInput != null && settings != null && !Mathf.Approximately(_input.lean, _lastLean))
            {
                if (!LR2Anim.StateFlow) UserInput.SetValue(FPSANames.LeanInput, -_input.lean * settings.leanAngle);
                PlayTransitionMotion(settings.leanMotion);
                _lastLean = _input.lean;
            }
            if (LR2Anim.StateFlow && UserInput != null && settings != null)
            {
                _leanGlide.Step(-_input.lean * settings.leanAngle, LeanTau, Time.deltaTime, 0.01f);
                SetNow(ref _leanInput, FPSANames.LeanInput, _leanGlide.x);
            }

            UpdateGrenadeThrow();
            if (item == null) return;
            _wallGate.Step(this, _input.lean);

            // B218: any player combat or swap input cancels countdown intro inspect immediately with zero delay.
            // B233: also while the return clip is still playing, and the pose is dropped (not played out for 3 s).
            if (_introInspecting || Time.time < _introTailUntil)
            {
                bool cancelIntro = IsSprinting || _input.fire || _input.aim || _input.reload || _input.grenade || _input.melee ||
                                   busySwitch || _input.weaponSlot >= 0 || _input.nextWeapon;
                if (cancelIntro) StopIntroInspect(0.12f);
            }
            else if (_introSpeedOn) RestoreIntroSpeed();

            // B136: attachment editing (Kinemation's inspect pose: I to enter, then 1 barrel / 2 grip / 3 sight)
            if (_input.inspect) SetAttachmentEditing(!_editingAttachments);
            if (_editingAttachments)
            {
                bool leave = IsSprinting || _input.fire || _input.aim || _input.reload || _input.grenade || _input.melee || busySwitch ||
                             _input.weaponSlot >= 0 || _input.nextWeapon || !item.HasEditableAttachments;
                if (leave) SetAttachmentEditing(false, _input.fire || _input.aim, _input.fire);
                else
                {
                    if (_input.attachmentSlot > 0) item.OnAttachmentChanged(_input.attachmentSlot);
                    ReleaseTrigger();
                    return;
                }
            }

            // B136: grenade throw (G); the hands are busy until the throw animation ends
            if (_input.grenade && ownKeys) TryThrowGrenade();
            if (_throwing)
            {
                ReleaseTrigger();
                if (_isAiming) SetAim(false);
                return;
            }

            // the quick knife (F). Nothing else is done with the hands meanwhile; a slot key chooses what comes up afterwards
            if (_input.melee && ownKeys) TryQuickMelee();
            if (_melee != MeleePhase.None)
            {
                if (_melee != MeleePhase.Return && _input.weaponSlot >= 0 && _input.weaponSlot < _items.Count) _meleeReturn = _input.weaponSlot;
                ReleaseTrigger();
                if (_isAiming) SetAim(false);
                return;
            }

            // B136: fire-mode switch (B) and sight-group cycling while aiming (V), as in Kinemation's demo
            if (_input.fireMode) item.OnChangeFireMode();
            if (_input.cycleScope && _isAiming)
            {
                item.OnCycleScope();
                PlayAimingMotion();
            }

            // Fire
            bool canFire = CanShootNow && !busySwitch;
            if (_input.fire && canFire)
            {
                if (!_firePressed)
                {
                    _firePressed = true;
                    item.OnFirePressed();
                }
            }
            else if (_firePressed)
            {
                _firePressed = false;
                item.OnFireReleased();
            }

            // B429: the aim key of a gun without sights pre-spins its barrels
            if (item is LR2Firearm heavy && heavy.Special != null) heavy.Special.SetAltHeld(_input.aim && !busySwitch);

            // Aim (ADS); the knife and the torch have no sight picture (B136)
            bool wantAim = _input.aim && !IsSprinting && !busySwitch && !IsReloading && item.SupportsAds && !WallBlocked && !Movement.SightBusy;
            if (wantAim && !_isAiming) SetAim(true);
            else if (!wantAim && _isAiming) SetAim(false);

            if (_input.reload) RequestReload();

            if (_input.weaponSlot >= 0) BeginWeaponSwitch(_input.weaponSlot);
            else if (_input.nextWeapon && _items.Count > 1) BeginWeaponSwitch((_activeIndex + 1) % _items.Count);
        }

        private static bool? s_grenadeAudio;
        private static bool GrenadeAudioEnabled => s_grenadeAudio ??= !LR2RunFlags.HasFlag("-lr2NoGrenadeAudio");
        private float _lastEmptyGrenadeAt = -10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_grenadeAudio = null;
        }

        private void SetAim(bool aim)
        {
            var item = ActiveItem;
            if (item == null) return;
            if (aim)
            {
                if (!item.OnAimPressed()) return;
                _isAiming = true;
            }
            else
            {
                item.OnAimReleased();
                _isAiming = false;
            }
            PlayAimingMotion();
            var s = LR2CommonSounds.Instance;
            if (s != null)
            {
                if (LR2Firearm.ReloadAudioFixEnabled && IsHeardFirstPerson)
                    LR2QolAudio.PlaySet(aim ? s.adsIn : s.adsOut, AimOrigin, 1f, 0f, true, 1f, 0.18f, 48);
                else
                    LR2Audio.PlayAt(aim ? s.adsIn : s.adsOut, transform.position, IsHeardFirstPerson ? 1f : 0.6f);
            }
        }

        // ADS settle (11-27). Kinemation's aiming motion tips and rolls the gun by up to 2.7 deg as it comes up. Played at the
        // old rate it ran 2.2x as long as the ADS itself, so the sight was still swinging 10-17 px on screen 0.2 s after
        // the gun had arrived. It now finishes within 1.5x the ADS time at 60 % of its size. Going out, its 6 cm push along
        // the barrel is cut to 25 %: with the faster ADS-out it carried the gun up to 3 cm past its hip pose. Going in the
        // push stays, because it settles the sight as it arrives (without it the AK-12's red dot overshot by 12 px).
        private const float AimingMotionAdsMultiple = 1.5f;
        private const float AimingMotionRotationScale = 0.6f;
        private const float AimingMotionTranslationScale = 0.6f;
        private const float AimingMotionOutTranslationScale = 0.25f;
        private const float AimingMotionBlendSeconds = 0.04f;

        /// <summary>Kinemation's aiming IK motion, sped up to settle with the gun's ADS time (see AimingMotionAdsMultiple).</summary>
        private void PlayAimingMotion()
        {
            if (settings == null || settings.aimingMotion == null) return;
            var ikSrc = settings.aimingMotion;
            if (_runtimeAimingMotion == null)
            {
                _runtimeAimingMotion = Instantiate(ikSrc);
                _runtimeAimingMotion.hideFlags = HideFlags.HideAndDontSave;
                ScaleMotion(_runtimeAimingMotion, AimingMotionRotationScale, AimingMotionTranslationScale);
                _runtimeAimingMotionOut = Instantiate(ikSrc);
                _runtimeAimingMotionOut.name = ikSrc.name + "_Out";
                _runtimeAimingMotionOut.hideFlags = HideFlags.HideAndDontSave;
                ScaleMotion(_runtimeAimingMotionOut, AimingMotionRotationScale, AimingMotionOutTranslationScale);
            }
            var motion = _isAiming ? _runtimeAimingMotion : _runtimeAimingMotionOut;
            float adsTime = ActiveFirearm != null ? ActiveFirearm.AdsTransitionTime : 0.15f;
            // the curves run over playback 0..1, so the motion lasts 1 / playRate seconds
            float targetRate = Mathf.Clamp(1f / (adsTime * AimingMotionAdsMultiple), 2f, 8f);
            motion.playRate = targetRate;
            // blendTime is in playback units too: blend from the previous motion over the same time at every rate. While the
            // equip motion is still raising the gun (up to 36 deg and 23 cm off), a 40 ms blend swung it into place in four
            // frames (ADS right after a weapon switch or a respawn, 11-27); blend over the ADS time then.
            float blendSeconds = Time.time < _raiseUntil ? Mathf.Max(AimingMotionBlendSeconds, adsTime) : AimingMotionBlendSeconds;
            motion.blendTime = Mathf.Clamp(blendSeconds * targetRate, 0.05f, 1f);
            PlayTransitionMotion(motion);
        }

        /// <summary>Scales a motion's rotation and translation curves (keys and tangents). For this soldier's own copy only.</summary>
        private static void ScaleMotion(IkMotionLayerSettings motion, float rotationScale, float translationScale)
        {
            ScaleCurves(rotationScale, motion.rotationCurves.x, motion.rotationCurves.y, motion.rotationCurves.z);
            ScaleCurves(translationScale, motion.translationCurves.x, motion.translationCurves.y, motion.translationCurves.z);
        }

        private static void ScaleCurves(float scale, params AnimationCurve[] curves)
        {
            foreach (var curve in curves)
            {
                if (curve == null) continue;
                var keys = curve.keys;
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i].value *= scale;
                    keys[i].inTangent *= scale;
                    keys[i].outTangent *= scale;
                }
                curve.keys = keys;
            }
        }

        private void ReleaseTrigger()
        {
            if (!_firePressed) return;
            _firePressed = false;
            if (ActiveItem != null) ActiveItem.OnFireReleased();
        }

        // ------------------------------------------------------------------ B136: attachment editing + grenades
        /// <summary>Picture runs (B298): Kinemation's inspect pose, in which the gun is held up sideways.</summary>
        internal void SetAttachmentEditingForChecks(bool on) => SetAttachmentEditing(on);

        /// <summary><c>-lr2NoFastInspectOut</c>: firing out of the inspect pose brings the gun back in 0.28 s, as before.</summary>
        private static readonly bool FastInspectOut = !LR2RunFlags.HasFlag("-lr2NoFastInspectOut");
        private static readonly bool FireSpread = !LR2RunFlags.HasFlag("-lr2NoFireSpread");

        private void SetAttachmentEditing(bool on, bool toFight = false, bool toFire = false)
        {
            if (on == _editingAttachments || Animator == null) return;
            var item = ActiveItem;
            if (on && (item == null || !item.HasEditableAttachments || IsReloading || _switching || IsSprinting || _throwing || IsDead)) return;
            if (_inspectLayer == -2) _inspectLayer = Animator.GetLayerIndex("AdditiveIK");
            int hash = on ? InspectStartHash : InspectEndHash;
            bool hasState = _inspectLayer >= 0 && Animator.HasState(_inspectLayer, hash);
            if (on && !hasState) return; // the humanoid driver's controller has no inspect pose
            _editingAttachments = on;
            InspectSound(on);
            if (on)
            {
                _introInspecting = false;
                _introTailUntil = -1f;
                RestoreIntroSpeed();
                if (_isAiming) SetAim(false);
                ReleaseTrigger();
            }
            // B233 (user 12-15: "the inspect anim lags a bit"; run b242_fx2: the gun first moved 0.152 s after the key, and
            // took 2.73 s to come back, turning up to 85 deg on the way while aiming and firing were already allowed).
            // Raise: a blend of 0.10 s in real seconds, starting 0.08 s into the clip, past its slow first frames.
            // Back: the gun is lowered straight to the ready pose in 0.28 s; the 3.6 s return clip with its flourish is
            // kept for the match countdown, where nothing waits for it.
            if (on) Animator.CrossFadeInFixedTime(InspectStartHash, 0.10f, _inspectLayer, 0.08f);
            // he fires or aims out of it: the first round left a rifle still turned 30 degrees aside. A third of the way at once, the rest
            // in 0.07 s; with the trigger pulled, where the flash covers it, over three frames (drawn only; the shot does not wait either way).
            // Six tenths at once and 0.05 s had it all in the frame of the first round: 34 degrees in one frame (-lr2NoFireSpread: as that was)
            else if (toFight && FastInspectOut && _inspectLayer >= 0 && Animator.HasState(_inspectLayer, InspectEmptyHash))
                Animator.CrossFadeInFixedTime(InspectEmptyHash, toFire ? (FireSpread ? 0.075f : 0.05f) : 0.08f, _inspectLayer, 0f,
                    toFire ? (FireSpread ? 0.38f : 0.6f) : 0.35f);
            else if (_inspectLayer >= 0 && Animator.HasState(_inspectLayer, InspectEmptyHash))
                Animator.CrossFadeInFixedTime(InspectEmptyHash, 0.28f, _inspectLayer);
            else if (hasState) Animator.CrossFade(hash, 0.3f, _inspectLayer);
        }

        /// <summary>31: the gun turned over in the hands, and back: cloth and the sling.</summary>
        private void InspectSound(bool on)
        {
            var fl = FoleyLibrary.Instance;
            if (fl == null || !IsHeardFirstPerson || !LR2.Core.LR2Tweaks.On("AttachSounds")) return;
            LR2QolAudio.PlaySet(fl.clothWalk, AimOrigin, 0.8f, 0f, true, on ? 1.1f : 0.92f, 0.2f, 56);
            LR2QolAudio.PlaySet(fl.weaponRattle, AimOrigin, 0.55f, on ? 0.12f : 0.05f, true, on ? 1.05f : 0.95f, 0.2f, 56);
            LR2.Core.LR2Tweaks.Log("AttachSounds", on ? "inspect in" : "inspect out");
        }

        /// <summary>
        /// B218: plays/ends Kinemation's inspect pose during the match countdown without gating ADS or firing.
        /// B233: <paramref name="speed"/> plays both clips faster, so the whole pose fits a short countdown (the animator's speed
        /// is raised until the pose is over; the soldier only stands during a countdown).
        /// </summary>
        public bool SetIntroInspect(bool on, float blendDuration = -1f, float speed = 1f)
        {
            if (Animator == null) return false;
            if (on)
            {
                if (_introInspecting || !_initialized || _editingAttachments || IsDead || _switching ||
                    _throwing || IsReloading || IsSprinting || ActiveItem == null)
                    return false;
                if (_inspectLayer == -2) _inspectLayer = Animator.GetLayerIndex("AdditiveIK");
                bool hasState = _inspectLayer >= 0 && Animator.HasState(_inspectLayer, InspectStartHash);
                if (!hasState) return false;
                _introInspecting = true;
                _introTailUntil = -1f;
                if (_isAiming) SetAim(false);
                ReleaseTrigger();
                _introSpeed = Mathf.Clamp(speed, 1f, 2f);
                if (_introSpeed > 1.001f)
                {
                    Animator.speed = _introSpeed;
                    _introSpeedOn = true;
                }
                Animator.CrossFade(InspectStartHash, blendDuration >= 0f ? blendDuration : 0.22f, _inspectLayer);
                return true;
            }

            if (!_introInspecting) return false;
            _introInspecting = false;
            if (!_editingAttachments)
            {
                if (_inspectLayer == -2) _inspectLayer = Animator.GetLayerIndex("AdditiveIK");
                if (_inspectLayer >= 0 && Animator.HasState(_inspectLayer, InspectEndHash))
                {
                    Animator.CrossFade(InspectEndHash, blendDuration >= 0f ? blendDuration : 0.25f, _inspectLayer);
                    _introTailUntil = Time.time + IntroInspectEndSeconds / _introSpeed + 0.15f;
                }
            }
            if (_introTailUntil < 0f) RestoreIntroSpeed();
            return true;
        }

        /// <summary>
        /// B233: ends the countdown pose at once (the player gave an input, switched weapon, or the match began). The layer blends
        /// to empty in <paramref name="blend"/> seconds. The return clip takes 3 s, and it used to keep playing on top of aiming
        /// and firing.
        /// </summary>
        public void StopIntroInspect(float blend = 0.12f)
        {
            bool tail = Time.time < _introTailUntil;
            bool was = _introInspecting || tail;
            _introInspecting = false;
            _introTailUntil = -1f;
            RestoreIntroSpeed();
            if (!was || _editingAttachments || Animator == null) return;
            if (_inspectLayer == -2) _inspectLayer = Animator.GetLayerIndex("AdditiveIK");
            if (_inspectLayer >= 0 && Animator.HasState(_inspectLayer, InspectEmptyHash))
                Animator.CrossFadeInFixedTime(InspectEmptyHash, Mathf.Max(0.02f, blend), _inspectLayer);
        }

        private void RestoreIntroSpeed()
        {
            if (!_introSpeedOn) return;
            _introSpeedOn = false;
            _introSpeed = 1f;
            if (Animator != null) Animator.speed = 1f;
        }

        /// <summary>A network server's copy of another PC's soldier: the grenade and knife keys of one command, judged with the movement as it was
        /// before that command, as that PC judged them. Judged once a frame instead, a press in the frame a heavy landing ended was shown there
        /// and refused here.</summary>
        internal void NetHandPresses(bool grenade, bool melee)
        {
            if (!_initialized || IsDead) return;
            if (grenade) TryThrowGrenade();
            if (melee && !_throwing) TryQuickMelee();
        }

        /// <summary>The reload and weapon keys of a server's copy that came with a grenade or knife press, or after it: they are judged
        /// after the press, as on the player's own PC.</summary>
        internal void NetHandLate(bool reload, int slot, bool next)
        {
            if (!_initialized || IsDead || _throwing) return;
            if (_melee != MeleePhase.None)
            {
                if (_melee != MeleePhase.Return && slot >= 0 && slot < _items.Count) _meleeReturn = slot;
                return;
            }
            if (reload) RequestReload();
            if (slot >= 0) BeginWeaponSwitch(slot);
            else if (next && _items.Count > 1) BeginWeaponSwitch((_activeIndex + 1) % _items.Count);
        }

        private void TryThrowGrenade()
        {
            var item = ActiveItem;
            if (GrenadeAudioEnabled && _grenadesLeft <= 0 && !_throwing && !_switching && !IsDead && item != null && !item.IsBusy && !Movement.GunBusy &&
                IsLocalPlayer && Time.unscaledTime - _lastEmptyGrenadeAt >= 0.35f)
            {
                _lastEmptyGrenadeAt = Time.unscaledTime;
                var flEmpty = FoleyLibrary.Instance;
                if (flEmpty != null && flEmpty.clothWalk != null && flEmpty.clothWalk.IsValid)
                    LR2QolAudio.Play2D(flEmpty.clothWalk, 0.35f, 0.92f);
                return;
            }
            if (_throwing || _switching || IsDead || _grenadesLeft <= 0 || item == null || item.IsBusy || Movement.GunBusy) return;
            if (IsSprinting) Movement.StopSprint();
            if (_isAiming) SetAim(false);
            ReleaseTrigger();
            if (!item.OnGrenadeThrow()) return;
            float dur = Mathf.Max(0.3f, item.GrenadeThrowDuration);
            _throwing = true;
            _grenadeReleased = false;
            _throwStart = Time.time;
            _throwEnd = _throwStart + dur;
            _throwRelease = _throwStart + Mathf.Clamp(item.GrenadeReleaseDelay(grenadeReleaseAt), 0.12f, dur * 0.85f);
            SpawnHeldGrenade();
            var cs = LR2CommonSounds.Instance;
            if (GrenadeAudioEnabled)
            {
                bool fp = IsHeardFirstPerson;
                Vector3 pos = fp ? AimOrigin : transform.position + Vector3.up * 1.35f;
                if (cs != null) LR2QolAudio.PlaySet(cs.weaponSwap, pos, fp ? 0.65f : 0.45f, 0f, fp, 1.35f, fp ? 0.18f : 1f, fp ? 48 : 120);
                var fl = FoleyLibrary.Instance;
                if (fl != null && fl.selector != null && fl.selector.IsValid)
                    LR2QolAudio.PlaySet(fl.selector, pos, fp ? 0.72f : 0.5f, 0.06f, fp, 1.18f, fp ? 0.18f : 1f, fp ? 44 : 115);
            }
            else if (cs != null && IsHeardFirstPerson) LR2Audio.PlayAt(cs.weaponSwap, transform.position, 0.65f, 0f, true, 1.35f);
        }

        /// <summary><c>-lr2NoThrowWeight</c>: the gun hand does not answer the throw.</summary>
        private static readonly bool ThrowHasWeight = !LR2RunFlags.HasFlag("-lr2NoThrowWeight");
        private IkMotionLayerSettings _throwMotion;

        /// <summary>The trunk goes through with the throw: the gun in the other hand is yanked down and back, rolls, and is caught. His
        /// own view only, and over before the gun can fire again.</summary>
        private void PlayThrowWeight()
        {
            if (!ThrowHasWeight || !IsViewedFirstPerson || settings == null || settings.stopMotion == null) return;
            if (_throwMotion == null)
            {
                _throwMotion = Instantiate(settings.stopMotion);
                _throwMotion.name = "ThrowWeight_" + name;
                _throwMotion.hideFlags = HideFlags.HideAndDontSave;
                _throwMotion.rotationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = Jab(11f), y = Jab(-6f), z = Jab(17f) };
                _throwMotion.translationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = Jab(0.028f), y = Jab(-0.065f), z = Jab(-0.08f) };
                _throwMotion.rotationScale = Vector3.one;
                _throwMotion.translationScale = Vector3.one;
                _throwMotion.playRate = 1f;
            }
            // linked as it is: no random variation, which would move the dice of everything after it
            if (FPSAnimator != null && !_switching) FPSAnimator.LinkAnimatorLayer(_throwMotion);
        }

        /// <summary>There in 0.06 s, a small way past rest on the return, at rest after 0.32 s.</summary>
        private static AnimationCurve Jab(float peak) => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.06f, peak, 0f, 0f), new Keyframe(0.18f, -0.18f * peak, 0f, 0f), new Keyframe(0.32f, 0f, 0f, 0f));

        private void SpawnHeldGrenade()
        {
            ClearHeldGrenade();
            if (grenadePrefab == null) return;
            Transform hand = null;
            var mirror = GetComponent<GenericBoneMirror>();
            if (mirror != null && mirror.VisualLeftHand != null) hand = mirror.VisualLeftHand;
            if (hand == null && Animator != null) hand = LR2Bones.Get(Animator, HumanBodyBones.LeftHand);
            if (hand == null) return;

            _heldGrenade = Instantiate(grenadePrefab, hand, false);
            _heldGrenade.name = "HeldGrenadeVisual";
            foreach (var g in _heldGrenade.GetComponentsInChildren<LR2Grenade>(true)) Destroy(g);
            foreach (var rb in _heldGrenade.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            foreach (var c in _heldGrenade.GetComponentsInChildren<Collider>(true)) Destroy(c);
            _heldGrenade.transform.localPosition = new Vector3(0f, 0.06f, 0.025f);
            _heldGrenade.transform.localRotation = Quaternion.Euler(15f, 0f, -20f);
        }

        private void ClearHeldGrenade()
        {
            if (_heldGrenade != null)
            {
                Destroy(_heldGrenade);
                _heldGrenade = null;
            }
        }

        private void UpdateGrenadeThrow()
        {
            if (!_throwing) return;
            if (!_grenadeReleased && Time.time >= _throwRelease)
            {
                _grenadeReleased = true;
                ReleaseGrenade();
                PlayThrowWeight();      // after the grenade has left the hand: where it starts is as it was
            }
            if (Time.time >= _throwEnd)
            {
                _throwing = false;
                ClearHeldGrenade();
            }
        }

        private void ReleaseGrenade()
        {
            if (_grenadesLeft <= 0) { ClearHeldGrenade(); return; }
            _grenadesLeft--;
            Vector3 eye = AimOrigin, dir = AimDirection;
            Vector3 spawn = eye + dir * 0.45f - transform.right * 0.16f - Vector3.up * 0.08f;
            if (_heldGrenade != null && (_heldGrenade.transform.position - eye).sqrMagnitude < 1.1f * 1.1f)
                spawn = _heldGrenade.transform.position;
            else
            {
                var mirror = GetComponent<GenericBoneMirror>();
                Transform hand = (mirror != null && mirror.VisualLeftHand != null)
                    ? mirror.VisualLeftHand
                    : LR2Bones.Get(Animator, HumanBodyBones.LeftHand);
                if (hand != null && (hand.position - eye).sqrMagnitude < 1.0f * 1.0f) spawn = hand.position;
            }
            ClearHeldGrenade();
            if (Physics.Linecast(eye, spawn, out var block, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                spawn = block.point - (spawn - eye).normalized * 0.12f;
            Vector3 velocity = (dir + Vector3.up * 0.12f).normalized * grenadeThrowSpeed + (Movement != null ? Movement.Velocity * 0.6f : Vector3.zero);
            if (NetGrenadesFromServer) return; // B320: the server throws the real one; it arrives with the snapshots
            LR2Grenade.Throw(grenadePrefab, Combatant, spawn, velocity);
            GameEvents.RaiseGrenadeThrown(new GrenadeThrownEvent
            {
                thrower = Combatant,
                origin = spawn,
                velocity = velocity,
                // Telemetry (GRENADE_THROW yaw/pitch/left) logged 0 for these until 12-10.
                yaw = Yaw,
                pitch = Pitch,
                grenadesRemaining = _grenadesLeft
            });
            if (GrenadeAudioEnabled)
            {
                bool fp = IsHeardFirstPerson;
                var fl = FoleyLibrary.Instance;
                SoundSet whoosh = fl != null && fl.mantle != null && fl.mantle.IsValid ? fl.mantle : (fl != null ? fl.clothWalk : null);
                if (whoosh != null && whoosh.IsValid)
                    LR2QolAudio.PlaySet(whoosh, spawn, 0.72f, 0f, fp, 1.22f, fp ? 0.25f : 1f, fp ? 48 : 110);
                if (fl != null && fl.breathJump != null && fl.breathJump.IsValid)
                    LR2QolAudio.PlaySet(fl.breathJump, AimOrigin, fp ? 0.42f : 0.30f, 0.02f, fp, 1.04f, fp ? 0.25f : 1f, fp ? 52 : 125);
            }
            else
            {
                var cs = LR2CommonSounds.Instance;
                if (cs != null) LR2Audio.PlayAt(cs.mantle, spawn, 0.72f, 0f, false, 1.3f);
            }
        }

        /// <summary><c>-lr2NoReloadKeepAim</c>: R with nothing to load bumps the sight out and back, as before.</summary>
        private static readonly bool AimStaysForRefusedReload = LR2RunFlags.HasFlag("-lr2NoReloadKeepAim");

        public bool RequestReload()
        {
            var item = ActiveItem;
            if (item == null || _switching || IsDead || _throwing || _editingAttachments || Movement.GunBusy) return false;
            if (_isAiming && (item.CanReload || AimStaysForRefusedReload)) SetAim(false);
            return item.OnReload();
        }

        // ------------------------------------------------------------------ weapons
        private void BeginWeaponSwitch(int index)
        {
            if (index == _activeIndex || index < 0 || index >= _items.Count || _switching || _throwing) return;
            if (Movement.State == SoldierMoveState.Rolling) return;          // the hands are busy until the roll is over
            if (Time.time - _lastSwitchTime < weaponSwapCooldown) return;
            StartSwitch(index, settings != null ? settings.equipDelay : 0.3f);
            var s = LR2CommonSounds.Instance;
            if (s != null)
            {
                if (LR2Firearm.ReloadAudioFixEnabled && IsHeardFirstPerson)
                    LR2QolAudio.PlaySet(s.weaponSwap, AimOrigin, 1f, 0f, true, 1f, 0.18f, 48);
                else
                    LR2Audio.PlayAt(s.weaponSwap, transform.position, IsHeardFirstPerson ? 1f : 0.6f);
            }
        }

        /// <summary>B429: the limited-ammo special weapon from a case (slot 4, key 4), or null.</summary>
        public LR2Item SpecialPickupItem { get; private set; }

        /// <summary>B429: puts a special weapon from a case into slot 4 and draws it. On a client only the host's word calls this.</summary>
        public bool GrantPickupWeapon(LR2.Weapons.Special.SpecialWeaponKind kind, int ammo)
        {
            if (IsDead || kind == LR2.Weapons.Special.SpecialWeaponKind.None || settings == null || settings.weaponPrefabs == null) return false;
            int donorIdx = LR2.Weapons.Special.LR2SpecialWeapons.DonorPrefabIndex(kind);
            if (donorIdx < 0 || donorIdx >= settings.weaponPrefabs.Count || settings.weaponPrefabs[donorIdx] == null) return false;

            // a player who joins late is told who holds a case weapon before that soldier has started: kept until then
            if (!_initialized) { _lateKind = kind; _lateAmmo = ammo; return true; }

            ClearPickupWeapon(false);
            var gun = LR2.Weapons.Special.LR2SpecialGunBuilder.BuildRuntimeGun(kind, settings.weaponPrefabs[donorIdx], _weaponBone, true);
            if (gun == null) return false;
            int mag = Mathf.Min(ammo, gun.MagazineSize);
            gun.NetSetAmmo(mag, Mathf.Max(0, ammo - mag));
            SpecialPickupItem = gun;
            _items.Add(gun);
            // who drives this gun (this PC, the other PC's report, a copy) is decided as for his other guns
            if (LR2.Net.NetGame.Instance != null) LR2.Net.NetGame.Instance.Reconfigure(this);
            if (_melee != MeleePhase.None) _meleeReturn = _items.Count - 1;
            else
            {
                if (_isAiming) SetAim(false);
                ReleaseTrigger();
                // the gun in hand is put away properly: a reload or a spin of it must not live on while it is out of sight
                if (!_switching && ActiveItem != null) ActiveItem.OnUnEquip();
                _switching = false;
                EquipImmediate(_items.Count - 1);
            }
            return true;
        }

        private LR2.Weapons.Special.SpecialWeaponKind _lateKind;
        private int _lateAmmo;

        /// <summary>B429: takes the case's weapon away (empty, or a new life).</summary>
        public void ClearPickupWeapon(bool equipPrimary)
        {
            if (SpecialPickupItem == null) return;
            var old = SpecialPickupItem;
            SpecialPickupItem = null;
            int idx = _items.IndexOf(old);
            if (idx < 0) return;
            bool wasActive = _activeIndex == idx;
            if (wasActive) { ReleaseTrigger(); if (_isAiming) SetAim(false); old.OnUnEquip(); }
            _items.RemoveAt(idx);
            // its ready-made dropped copy is a scene object of its own and would stay until the map ends
            if (_shells.TryGetValue(old, out var shell)) { DestroyShell(shell); _shells.Remove(old); }
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            if (_meleeReturn >= _items.Count) _meleeReturn = 0;
            if (_activeIndex >= _items.Count) _activeIndex = 0;
            if (wasActive) { _switching = false; if (equipPrimary && !IsDead && _items.Count > 0) EquipImmediate(0); }
        }

        /// <summary>
        /// User 12-24: "F to melee". The gun drops out of the way, the knife comes up stabbing (contact 0.28 s after the key) and the
        /// gun returns by itself. Works out of a sprint, breaks off a reload like in COD. With the knife in hand F is a plain stab.
        /// </summary>
        internal void TryQuickMelee()
        {
            if (_melee != MeleePhase.None || _switching || _throwing || IsDead || Movement.GunBusy || LR2Execution.IsAttacker(this)) return;
            // B429: the same key takes a weapon out of a case that is at hand (a person only; bots walk over it)
            if ((IsLocalPlayer || (Combatant != null && !Combatant.IsAiPiloted)) && LR2.Game.LR2WeaponPickup.TryConsumeInteract(this)) return;
            int slot = _items.FindIndex(i => i is LR2Melee);
            if (slot < 0) return;
            if (IsSprinting) Movement.StopSprint();
            if (slot == _activeIndex) { ActiveItem.OnFirePressed(); return; }
            _melee = MeleePhase.Draw;
            _meleeReturn = _activeIndex;
            StartSwitch(slot, MeleeSwapSeconds);
        }

        private void StartSwitch(int index, float seconds)
        {
            SetAttachmentEditing(false);
            StopIntroInspect(0.12f);
            _lastSwitchTime = Time.time;
            if (_isAiming) SetAim(false);
            if (_firePressed)
            {
                _firePressed = false;
                ActiveItem.OnFireReleased();
            }
            ActiveItem.OnUnEquip();
            _switching = true;
            _pendingIndex = index;
            _switchAt = Time.time + seconds;
            _switchSeconds = seconds;
        }

        private void UpdateWeaponSwitch()
        {
            if (!_switching)
            {
                if (_melee != MeleePhase.Stab || (ActiveItem != null && ActiveItem.IsBusy)) return;
                _melee = MeleePhase.None;
                if (_meleeReturn == _activeIndex) return;    // the knife was chosen meanwhile
                _melee = MeleePhase.Return;
                StartSwitch(_meleeReturn, MeleeSwapSeconds);
                return;
            }
            if (Time.time < _switchAt) return;
            _switching = false;
            if (_melee == MeleePhase.Return) _melee = MeleePhase.None;
            EquipImmediate(_pendingIndex);
            if (_melee == MeleePhase.Draw)
            {
                _melee = MeleePhase.Stab;
                if (ActiveItem is LR2Melee knife) knife.QuickStab();
            }
        }

        private int _execReturnSlot = -1;

        /// <summary>B442: ensures the knife is visibly equipped for an execution scene.</summary>
        internal void EnsureExecutionKnife()
        {
            if (IsDead || ActiveItem is LR2Melee) return;
            int slot = _items.FindIndex(i => i is LR2Melee);
            if (slot < 0) return;
            _execReturnSlot = _activeIndex;
            _switching = false;
            _melee = MeleePhase.None;
            EquipImmediate(slot);
        }

        /// <summary>The knife was only lent for an execution: the gun comes back after it.</summary>
        internal bool KnifeGoesBack => _execReturnSlot >= 0;

        /// <summary>B442: restores the weapon held before an execution if it was swapped in automatically.</summary>
        internal void EndExecutionKnife()
        {
            if (_execReturnSlot < 0) return;
            int back = _execReturnSlot;
            _execReturnSlot = -1;
            if (!IsDead && back >= 0 && back < _items.Count && back != _activeIndex && ActiveItem is LR2Melee)
                EquipImmediate(back);
        }

        /// <summary>A replay: this item is in his hands now, as the log has it (the quick knife comes and goes faster than a change of guns).</summary>
        internal void ReplayEquip(int slot)
        {
            if (IsDead || slot < 0 || slot >= _items.Count || slot == _activeIndex && !_switching) return;
            if (!_switching && ActiveItem != null) ActiveItem.OnUnEquip();
            _switching = false;
            _melee = MeleePhase.None;
            EquipImmediate(slot);
        }

        private void EquipImmediate(int index)
        {
            LR2.Core.LR2HitchLog.Mark("weapon equipped");
            if (_introInspecting || Time.time < _introTailUntil) StopIntroInspect(0.1f);
            if (_items.Count == 0) return;
            index = Mathf.Clamp(index, 0, _items.Count - 1);
            if (Body != null) Body.PutBack();      // the new gun's layers read the pose of the rig when they are linked
            for (int i = 0; i < _items.Count; i++)
                if (i != index && _items[i] != null)
                {
                    if (_items[i].gameObject.activeSelf) _items[i].PuttingAway();
                    _items[i].gameObject.SetActive(false);
                }
            _activeIndex = index;
            var item = _items[index];
            item.gameObject.SetActive(true);
            // prone, the new gun's controller and layers bind a body that lies: see RigToRest
            bool lies = LR2Item.KeepProne && RigOffRest();
            if (lies) RigToRest();
            item.OnEquip(this);
            _rigAgain = lies;       // most profiles link their layers a frame later
            ItemEquipped?.Invoke(item);
        }

        // ------------------------------------------------------------------ 12-28: the rig at rest while it is bound
        // Prone clips move and turn the top of the skeleton (1 m back, 81 degrees); standing clips do not write it, so the Animator writes what
        // it found there when it last bound the body. Bound while he lay (a change of guns, the quick knife) it kept the prone place as the
        // rest, and he got up 1 m behind himself. So the rig is laid as it was spawned when a controller or its layers come: the graph, which
        // runs after all Updates, writes the pose he is in over it again in the same frame.
        private Transform[] _rig;
        private Vector3[] _rigAt, _rigHeldAt;
        private Quaternion[] _rigTurn, _rigHeldTurn;
        private bool _rigAgain;
        private int _rigRestFrame = -1;

        private void CaptureRigRest()
        {
            var top = transform.Find("Skeleton");
            _rig = top == null ? new Transform[0] : Array.FindAll(top.GetComponentsInChildren<Transform>(true), t => t.GetComponentInParent<Camera>(true) == null);
            _rigAt = new Vector3[_rig.Length]; _rigHeldAt = new Vector3[_rig.Length];
            _rigTurn = new Quaternion[_rig.Length]; _rigHeldTurn = new Quaternion[_rig.Length];
            for (int i = 0; i < _rig.Length; i++) { _rigAt[i] = _rig[i].localPosition; _rigTurn[i] = _rig[i].localRotation; }
        }

        private bool RigOffRest() => _rig != null && _rig.Length > 0 && _rig[0] != null && Animator != null && Animator.isActiveAndEnabled &&
            ((_rig[0].localPosition - _rigAt[0]).sqrMagnitude > 1e-6f || Quaternion.Angle(_rig[0].localRotation, _rigTurn[0]) > 0.5f);

        /// <summary>LR2Item.SwapController, after it has had the graph run in the middle of the frame.</summary>
        internal void RigToRestAgain() => RigToRest();

        private void RigToRest()
        {
            _rigRestFrame = Time.frameCount;
            for (int i = 0; i < _rig.Length; i++)
            {
                if (_rig[i] == null) continue;
                _rigHeldAt[i] = _rig[i].localPosition; _rigHeldTurn[i] = _rig[i].localRotation;
                _rig[i].localPosition = _rigAt[i]; _rig[i].localRotation = _rigTurn[i];
            }
        }

        private void RigBack()
        {
            for (int i = 0; i < _rig.Length; i++)
                if (_rig[i] != null) { _rig[i].localPosition = _rigHeldAt[i]; _rig[i].localRotation = _rigHeldTurn[i]; }
        }

        public void RefillAmmo()
        {
            foreach (var item in _items) item.RefillAmmo();
            _grenadesLeft = grenadesPerLife; // B136
        }

        /// <summary>B331 grenade station: top frags up to the cap of this life; returns how many were added.</summary>
        public int TopUpGrenades()
        {
            if (IsDead || grenadesPerLife <= 0 || LR2.Game.MatchManager.IsAimLabActive) return 0;
            int add = grenadesPerLife - _grenadesLeft;
            if (add <= 0) return 0;
            _grenadesLeft = grenadesPerLife;
            return add;
        }

        public int GrenadesPerLife => grenadesPerLife;

        public int AddReserveAmmo(int rounds)
        {
            int accepted = 0;
            if (ActiveItem != null) accepted += ActiveItem.AddReserveAmmo(rounds);
            foreach (var item in _items)
                if (item != ActiveItem) accepted += item.AddReserveAmmo(rounds / 2);
            return accepted;
        }

        /// <summary>Adds a per-shot camera kick (x = yaw, y = pitch; negative pitch = up).</summary>
        public void AddViewKick(Vector2 kick) => _kick += kick;

        private void PlayTransitionMotion(FPSAnimatorLayerSettings layerSettings)
        {
            if (layerSettings == null || FPSAnimator == null) return;
            if (_switching && LR2Anim.StateFlow) return;     // 12-22: the gun is on its way down (LowerMotion); a stop or a crouch would bring it up again
            // 11-27: a motion linked blends from the result Kinemation's motion layer last read back from its job. In the first
            // two frames of a new life that is still the result from before death, so ADS held through a respawn swapped the
            // equip motion for the aiming motion with a 36 deg / 23 cm jump. Such a motion waits until the equip motion has
            // been drawn once (see Update).
            if (Time.frameCount - _lifeStartFrame < 2) { _deferredMotion = layerSettings; return; }
            FPSAnimator.LinkAnimatorLayer(layerSettings is IkMotionLayerSettings ik ? VaryMotion(ApplyMotionFeel(ik, OwnMotion(ik))) : layerSettings);
        }

        private IkMotionLayerSettings _selectorMotion;

        /// <summary>B249: the gun tips a little to the left and up while the thumb turns the fire selector. Not while aiming: the
        /// sight stays on the target.</summary>
        public void PlaySelectorMotion()
        {
            if (settings == null || settings.stopMotion == null || _isAiming || AimEased > 0.05f) return;
            if (_selectorMotion == null)
            {
                _selectorMotion = Instantiate(settings.stopMotion); // this soldier's own copy: same bone and rig, other curves
                _selectorMotion.name = "SelectorMotion_" + name;
                _selectorMotion.hideFlags = HideFlags.HideAndDontSave;
                _selectorMotion.rotationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = Bump(-1.6f), y = Bump(0.8f), z = Bump(5.5f) };
                _selectorMotion.translationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = Bump(-0.004f), y = Bump(0.003f), z = Bump(0f) };
                _selectorMotion.rotationScale = Vector3.one;
                _selectorMotion.translationScale = Vector3.one;
                _selectorMotion.playRate = 1f;
            }
            PlayTransitionMotion(_selectorMotion);
        }

        /// <summary>Up in 0.1 s, a small nudge back as the lever clicks, at rest after 0.34 s.</summary>
        private static AnimationCurve Bump(float peak) => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.10f, peak, 0f, 0f), new Keyframe(0.15f, peak * 0.72f, 0f, 0f),
            new Keyframe(0.20f, peak * 0.80f, 0f, 0f), new Keyframe(0.34f, 0f, 0f, 0f));

        private readonly HashSet<IkMotionLayerSettings> _feelScaled = new HashSet<IkMotionLayerSettings>();

        /// <summary>12-11: scales this soldier's own copy of a stance / stop / jump motion once (see stanceMotionScale).</summary>
        private IkMotionLayerSettings ApplyMotionFeel(IkMotionLayerSettings shared, IkMotionLayerSettings own)
        {
            if (own == null || settings == null || own == shared || _feelScaled.Contains(own)) return own; // shared assets are never edited
            _feelScaled.Add(own);
            float k = 1f;
            if (shared == settings.crouchingMotion) k = stanceMotionScale;
            else if (shared == settings.stopMotion) { k = stopMotionScale; own.playRate = stopMotionPlayRate; }
            else if (shared == settings.jumpingMotion)
            {
                // rotation curves: x = pitch, z = roll (measured 12-15: 6.13 and 9.3 deg peaks on the demo asset)
                ScaleCurves(jumpMotionPitchScale, own.rotationCurves.x);
                ScaleCurves(jumpMotionRollScale, own.rotationCurves.y, own.rotationCurves.z);
                ScaleCurves(jumpMotionTravelScale, own.translationCurves.x, own.translationCurves.y, own.translationCurves.z);
                own.playRate = jumpMotionPlayRate;
                return own;
            }
            if (k < 0.999f) ScaleMotion(own, k, k);
            return own;
        }

        private sealed class MotionBase { public Keyframe[][] keys; public float rate; }
        private readonly Dictionary<IkMotionLayerSettings, MotionBase> _motionBases = new Dictionary<IkMotionLayerSettings, MotionBase>();

        /// <summary>
        /// B265 (user 12-16: "overall make all anims be a bit more organic"): a stance, stop, jump, aim or equip motion plays a
        /// little faster or slower and a little larger or smaller each time, each direction on its own. Only on this soldier's own
        /// copy, and from its first keys every time, so nothing adds up.
        /// </summary>
        public IkMotionLayerSettings VaryMotion(IkMotionLayerSettings own)
        {
            if (own == null || own.hideFlags != HideFlags.HideAndDontSave || !LR2ShotVariety.Enabled) return own;   // shared assets are never edited
            var curves = new[] { own.rotationCurves.x, own.rotationCurves.y, own.rotationCurves.z, own.translationCurves.x, own.translationCurves.y, own.translationCurves.z };
            if (!_motionBases.TryGetValue(own, out var first))
            {
                first = new MotionBase { keys = new Keyframe[curves.Length][], rate = own.playRate };
                for (int i = 0; i < curves.Length; i++) first.keys[i] = curves[i]?.keys;
                _motionBases[own] = first;
            }
            float all = UnityEngine.Random.Range(0.90f, 1.10f);
            own.playRate = first.rate * UnityEngine.Random.Range(0.94f, 1.07f);
            for (int i = 0; i < curves.Length; i++)
            {
                if (curves[i] == null || first.keys[i] == null) continue;
                curves[i].keys = first.keys[i];
                ScaleCurves(all * UnityEngine.Random.Range(0.86f, 1.15f), curves[i]);
            }
            return own;
        }

        private int _lifeStartFrame = -10;
        private FPSAnimatorLayerSettings _deferredMotion;
        private float _raiseUntil;

        /// <summary>How long an IK motion plays (its curves run over playback 0..length at playRate per second).</summary>
        private static float MotionSeconds(IkMotionLayerSettings motion)
        {
            float length = Mathf.Max(motion.rotationCurves.GetCurveLength(), motion.translationCurves.GetCurveLength());
            return length / Mathf.Max(0.1f, motion.playRate);
        }

        /// <summary>
        /// B125 A/B switch: <c>-lr2SharedIkMotions</c> links the shared motion assets as before (the known-bad case).
        /// </summary>
        public static readonly bool PerSoldierIkMotions = Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2SharedIkMotions") < 0;
        private readonly Dictionary<IkMotionLayerSettings, IkMotionLayerSettings> _ownMotions = new Dictionary<IkMotionLayerSettings, IkMotionLayerSettings>();

        /// <summary>
        /// B125 root cause. Kinemation's IkMotionLayerJob evaluates the motion's AnimationCurves inside the animation job
        /// (IkMotionLayerJob.ProcessAnimation -> VectorCurve.GetValue -> AnimationCurve.Evaluate), and Unity evaluates different
        /// soldiers' animation jobs in parallel on worker threads. The stop, crouch, lean, jump, equip and unequip motions were
        /// shared assets, so two soldiers playing the same motion in the same frame evaluated the same curve on two threads at
        /// once. AnimationCurve caches the last segment it used and is not safe for that (Unity issue tracker: "you may evaluate a
        /// curve in a thread, but not the same curve in multiple threads"): now and then one of them read another segment's
        /// cubic and got a garbage angle, and the gun's IK WeaponBone turned 60-180 deg for that single frame. The black-box
        /// bench showed exactly that: the gun's rotation relative to the head jumping for one frame and back, mostly in combat.
        /// Each soldier now plays its own copy of every motion (own curve objects), so a curve is only ever read by one job.
        /// </summary>
        public IkMotionLayerSettings OwnMotion(IkMotionLayerSettings shared) => OwnMotion(shared, false);

        /// <summary>
        /// <paramref name="isRaise"/>: the equip motion that brings the gun up from below (items pass true when they are
        /// equipped). PlayAimingMotion blends more slowly while it is still playing.
        /// </summary>
        public IkMotionLayerSettings OwnMotion(IkMotionLayerSettings shared, bool isRaise)
        {
            if (shared != null)
            {
                LastIkMotion = shared.name;
                LastIkMotionTime = Time.time;
                _raiseUntil = isRaise ? Time.time + MotionSeconds(shared) : 0f;
                // a motion linked now (equip, unequip) is newer than one still waiting out the first frames of a life
                _deferredMotion = null;
            }
            if (shared == null || !PerSoldierIkMotions) return shared;
            if (_ownMotions.TryGetValue(shared, out var own) && own != null) return own;
            if (shared.hideFlags == HideFlags.HideAndDontSave) return shared; // already a runtime copy (the ADS-rate aiming motion)
            own = Instantiate(shared);
            own.name = shared.name + "_" + name;
            own.hideFlags = HideFlags.HideAndDontSave;
            _ownMotions[shared] = own;
            return own;
        }

        private readonly HashSet<IkMotionLayerSettings> _lowerings = new HashSet<IkMotionLayerSettings>();

        /// <summary>
        /// 12-22: the way down of a gun before another one comes up. Kinemation's motion waits a quarter of a second at the ready place and is out
        /// of sight after 0.75 s, but the guns change after equipDelay (0.3 s): the rifle turned into the pistol in full view. This is
        /// the way down cut out of the same motion, done when the guns change. The change itself takes as long as before.
        /// </summary>
        public IkMotionLayerSettings LowerMotion(IkMotionLayerSettings shared)
        {
            if (IsQuickMelee) return QuickMotion(shared, false);
            var own = OwnMotion(shared);
            if (own == null || own == shared || !LR2Anim.StateFlow) return VaryMotion(own);
            if (!_lowerings.Add(own)) return own;
            float seconds = 0.93f * (settings != null ? settings.equipDelay : 0.3f);
            // Kinemation blends into a motion along a straight line. Over the whole way down, and with the motion divided by that line, what is
            // left of the last motion dies out evenly and the way down begins softly.
            own.blendTime = seconds;
            own.playRate = 1f;
            var r = own.rotationCurves; var t = own.translationCurves;
            own.rotationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = WayDown(r.x, seconds), y = WayDown(r.y, seconds), z = WayDown(r.z, seconds) };
            own.translationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = WayDown(t.x, seconds), y = WayDown(t.y, seconds), z = WayDown(t.z, seconds) };
            return own;
        }

        private readonly Dictionary<(IkMotionLayerSettings, bool), IkMotionLayerSettings> _quickMotions = new Dictionary<(IkMotionLayerSettings, bool), IkMotionLayerSettings>();

        /// <summary>The motions of the quick knife (F): the way down within <see cref="MeleeSwapSeconds"/>, the way up at three times the pace.
        /// Copies of their own, so the ordinary swap keeps its timing.</summary>
        public IkMotionLayerSettings QuickMotion(IkMotionLayerSettings shared, bool raise)
        {
            if (shared == null) return null;
            if (!_quickMotions.TryGetValue((shared, raise), out var own) || own == null)
            {
                own = Instantiate(shared);
                own.name = shared.name + "_Quick_" + name;
                own.hideFlags = HideFlags.HideAndDontSave;
                if (raise)
                {
                    own.playRate *= 3f;
                    // This is the knife's own way up. From less far down (tried 12-28) the knife came no sooner, and the left upper arm
                    // swung through the camera with it: half the view for five frames.
                }
                else
                {
                    float seconds = 0.93f * MeleeSwapSeconds;
                    own.blendTime = seconds;
                    own.playRate = 1f;
                    var r = own.rotationCurves; var t = own.translationCurves;
                    own.rotationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = WayDown(r.x, seconds), y = WayDown(r.y, seconds), z = WayDown(r.z, seconds) };
                    own.translationCurves = new KINEMATION.Shared.KAnimationCore.Runtime.Core.VectorCurve { x = WayDown(t.x, seconds), y = WayDown(t.y, seconds), z = WayDown(t.z, seconds) };
                    // and not so far: out of the AK it was below the picture for three frames before the knife was there
                    // (0.72 of the way still had it out of the picture three frames before the change)
                    if (FullHandsKnife) ScaleMotion(own, 0.85f, LR2.Weapons.LR2KnifeWay.Seen ? 0.52f : 0.72f);
                }
                _quickMotions[(shared, raise)] = own;
            }
            LastIkMotion = shared.name;
            LastIkMotionTime = Time.time;
            _raiseUntil = raise ? Time.time + MotionSeconds(own) : 0f;
            _deferredMotion = null;
            return own;
        }

        /// <summary><c>-lr2NoKnifeDrive</c>: the gun leaves and comes back on the steep ways of before.</summary>
        private static readonly bool FullHandsKnife = !LR2RunFlags.HasFlag("-lr2NoKnifeDrive");

        private static AnimationCurve WayDown(AnimationCurve motion, float seconds)
        {
            if (motion == null || motion.length == 0) return motion;
            const float Leaves = 0.30f, Gone = 0.72f;                  // seconds of the motion
            float Haste = FullHandsKnife ? 0.8f : 2f;                  // how much of the way lies in its first half: the gun is seen longer
            const int n = 10;
            var keys = new Keyframe[n + 1];
            float start = motion.Evaluate(Leaves), whole = 1f - (1f + Haste) * Mathf.Exp(-Haste);
            for (int i = 1; i <= n; i++)
            {
                float u = i / (float)n, way = (1f - (1f + Haste * u) * Mathf.Exp(-Haste * u)) / whole;
                float value = motion.Evaluate(Mathf.Lerp(Leaves, Gone, way)) - start * (1f - Mathf.SmoothStep(0f, 1f, u));
                keys[i] = new Keyframe(u * seconds, value / u);
            }
            for (int i = 0; i <= n; i++)
            {
                int a = Mathf.Max(0, i - 1), b = Mathf.Min(n, i + 1);
                keys[i].inTangent = keys[i].outTangent = (keys[b].value - keys[a].value) / (keys[b].time - keys[a].time);
            }
            return new AnimationCurve(keys);
        }

        private void OnSprintStarted()
        {
            // B16/D40: sprint interrupts the reload (COD); before this the reload kept running hidden in the sprint carry.
            if (ActiveFirearm != null && ActiveFirearm.IsReloading) ActiveFirearm.InterruptReload();
            if (_firePressed && ActiveItem != null)
            {
                _firePressed = false;
                ActiveItem.OnFireReleased();
            }
            if (_isAiming) SetAim(false);
            // targets only: Update eases the Kinemation weights toward them (D64)
            _stabTarget = 0.78f;
            _lookTarget = 0.8f;
        }

        private void OnSprintEnded()
        {
            _stabTarget = 1f;
            _lookTarget = 1f;
        }

        // ------------------------------------------------------------------ damage / death / respawn
        /// <summary>B320, client: the frame in which the server's word arrived for a hit whose reaction this PC had shown already.</summary>
        [System.NonSerialized] public int NetReactionShownFrame = -1;

        /// <summary>B320, client: the body's answer to a hit this PC's own test found, shown before the server's word.</summary>
        public void NetShowHit(DamageInfo info)
        {
            if (IsDead) return;
            if (Body != null) { Body.Hit(info); return; }
            var hr = GetComponent<HitReactions>();
            if (hr != null) hr.Kick(info);
        }

        private void OnDamaged(DamageInfo info)
        {
            LR2.FX.LR2Dismember.NoteHit(this, info);       // blood in the cloth, the killing hit too
            if (IsDead) return;
            if (info.amount > 0f) LR2Execution.NotifyAttackerDamaged(this);
            if (NetReactionShownFrame == Time.frameCount) return; // B320: shown already from the shooter's own test
            float scale = Mathf.Clamp(info.amount / 25f, 0.3f, 2f) * flinchStrength * (_isAiming ? 0.7f : 1f);
            // User 12-18 06:57: "the flinching messes with the aim. make sure that is not the case. make it screenshake mostly."
            // The punch is added to the look itself and does not come back: each hit left the player's aim 1 to 3 degrees off.
            // For the player in live play a tenth of it is left; the shake of the camera (CameraShake) carries the hit instead.
            // Bots and scripted runs keep it as measured.
            if (IsLocalPlayer && LR2BodyMotion.Enabled) scale *= PlayerAimPunch;
            if (Body != null)
            {
                // B275 (user 12-16: "flich should originate from where they got hit"): the bullet pushes the body, and the aim goes the
                // way the body turns, about as far as it went in a random direction before
                Vector2 way = Body.Hit(info);
                _flinch += (way * 0.85f + new Vector2(UnityEngine.Random.Range(-0.25f, 0.25f), -UnityEngine.Random.Range(0.1f, 0.4f))) * scale;
                return;
            }
            _flinch += new Vector2(UnityEngine.Random.Range(-1f, 1f), -UnityEngine.Random.Range(0.4f, 1f)) * scale;

        }

        private void ForceResetAimState()
        {
            _wallGate.Clear();
            _wasSliding = false;
            _isAiming = false;
            AimBlend = 0f;
            if (ActiveItem != null) ActiveItem.OnAimReleased();
            if (UserInput != null)
            {
                UserInput.SetValue(FPSANames.IsAiming, false);
                UserInput.SetValue("AimingWeight", 0f);
            }
            if (RecoilAnimation != null)
            {
                RecoilAnimation.isAiming = false;
                RecoilAnimation.Stop();
            }
            if (ViewCamera != null && Movement != null)
                ViewCamera.fieldOfView = LR2Settings.VerticalFov(LR2Settings.FieldOfView, ActiveViewportAspect);
        }

        /// <summary>D57: put <see cref="LR2PlayablesController"/> (gated FullBodyWeight/ProneWeight) in place of Kinemation's
        /// stock controller before Kinemation initialises in Start. The stock one has no Awake and holds only a mask and
        /// editor-preview fields, which are copied over.</summary>
        private void EnsureLR2Playables()
        {
            _lr2Playables = GetComponent<LR2PlayablesController>();
            if (_lr2Playables != null) return;
            var stock = GetComponent<FPSPlayablesController>();
            if (stock == null) return;
            string fields = JsonUtility.ToJson(stock);
            DestroyImmediate(stock);
            _lr2Playables = gameObject.AddComponent<LR2PlayablesController>();
            JsonUtility.FromJsonOverwrite(fields, _lr2Playables);
        }

        private bool DriverInProneMotion()
        {
            if (Animator == null || !Animator.isActiveAndEnabled) return false;
            int cur = Animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (Array.IndexOf(ProneMotionHashes, cur) >= 0) return true;
            if (!Animator.IsInTransition(0)) return false;
            int next = Animator.GetNextAnimatorStateInfo(0).fullPathHash;
            return Array.IndexOf(ProneMotionHashes, next) >= 0;
        }

        /// <summary>B354 follow-on: a smooth slide comes up while it still moves; one that ends early (a wall, a climb) comes up then
        /// and does not play its clip to the end.</summary>
        private void StepSlideRise()
        {
            bool sliding = Movement != null && Movement.SmoothSliding;
            if (sliding && !_wasSliding) _slideRose = false;
            bool rise = !_slideRose && (sliding ? Movement.SlideRising : _wasSliding);
            _wasSliding = sliding;
            if (!rise) return;
            _slideRose = true;
            if (Animator == null || !Animator.isActiveAndEnabled || IsProning) return;
            bool stands = sliding ? Movement.SlideStandsUp : Movement.Stance == SoldierStance.Standing;
            if (stands) Animator.SetBool(CrouchingBoolHash, false);
            Animator.CrossFadeInFixedTime(stands ? StandingStateHash : CrouchingStateHash, 0.28f, 0);
        }

        /// <summary>D57: decide when the arms follow the body animation and hand Kinemation the gated curve values.</summary>
        private void UpdateBodyCurveGates()
        {
            float rawFullBody = Animator != null ? Animator.GetFloat(FullBodyWeightHash) : 0f;
            float rawProne = Animator != null ? Animator.GetFloat(ProneWeightHash) : 0f;
            bool proneMotion = IsProning || DriverInProneMotion();
            bool flow = LR2Anim.StateFlow, running = flow && Movement != null ? Movement.BodySprint : IsSprinting;
            bool armsFollowBody = running && !_wallInWay || proneMotion || (Movement != null && Movement.State == SoldierMoveState.Sliding);
            float step = Time.deltaTime / CurveGateSeconds;
            if (flow)
            {
                _gateGlide.Step(armsFollowBody ? 1f : 0f, armsFollowBody ? SoldierMovement.SprintInTau : LeaveTau, Time.deltaTime, 0.0005f);
                _fullBodyGate = Mathf.Clamp01(_gateGlide.x);
            }
            else _fullBodyGate = Mathf.MoveTowards(_fullBodyGate, armsFollowBody ? 1f : 0f, step);
            _proneGate = Mathf.MoveTowards(_proneGate, proneMotion ? 1f : 0f, step);
            float fullBody = Mathf.Clamp01(rawFullBody) * _fullBodyGate;
            // 12-11: a slide lets its clip carry the arms only slideFullBodyCap of the way (eased, so sprint -> slide does not snap)
            bool sliding = Movement != null && Movement.State == SoldierMoveState.Sliding;
            _slideCapGate = Mathf.MoveTowards(_slideCapGate, sliding ? 1f : 0f, Time.deltaTime / 0.15f);
            if (sliding) _slideCap = Movement.SmoothSliding ? SmoothSlideArms : slideFullBodyCap;
            fullBody = Mathf.Min(fullBody, Mathf.Lerp(1f, _slideCap, _slideCapGate));
            // 11-27: prone, the crawl clip takes FullBodyWeight from 0 to 1 in about 7 frames, which swung the gun from the aim
            // line into the crawl carry (77 deg) at 10 deg and 5.5 cm per frame. Prone changes ease over ProneFullBodySeconds.
            bool slideEase = sliding || _slideCapGate > 0f;
            if (!sliding) _slideClock = -1f;
            else if (_slideClock < 0f)
            {
                _slideClock = 0f;
                _slideFromBody = FullBodyWeightEffective;
                _slideFromSprint = _sprintPoseFade;
                _slideFromArms = _bodyArms;
            }
            else _slideClock += Time.deltaTime;
            float slideBlend = sliding ? Mathf.SmoothStep(0f, 1f, _slideClock / SlideBlendSeconds) : 1f;
            // 12-22: how much of the gun's hold pose the body takes: it goes over with the slide and does not fall to nothing first
            if (sliding) _bodyArms = Mathf.Lerp(_slideFromArms, 1f, slideBlend);
            else if (proneMotion) _bodyArms = Mathf.MoveTowards(_bodyArms, 1f, Time.deltaTime / ProneFullBodySeconds);
            else if (running || FullBodyWeightEffective < 0.01f) _bodyArms = Mathf.MoveTowards(_bodyArms, SprintArms, Time.deltaTime / 0.15f);
            FullBodyWeightEffective = proneMotion
                ? Mathf.MoveTowards(FullBodyWeightEffective, fullBody, Time.deltaTime / ProneFullBodySeconds)
                : slideBlend < 1f ? Mathf.Lerp(_slideFromBody, Mathf.Min(Mathf.Clamp01(rawFullBody), _slideCap), slideBlend)
                : slideEase ? Mathf.MoveTowards(FullBodyWeightEffective, fullBody, Time.deltaTime / SlideEaseSeconds) : fullBody;
            ProneWeightEffective = Mathf.Clamp01(rawProne) * _proneGate;
            if (_lr2Playables != null)
            {
                _lr2Playables.FullBodyOverride = FullBodyWeightEffective;
                _lr2Playables.ProneOverride = ProneWeightEffective;
                // Gate SprintPoseWeight to actual sprinting so walking's stride blend never masks TurnLayer.
                // A slide ends the sprint in one frame, so there the weight fades instead of switching off.
                if (flow && (running || (!sliding && !slideEase)))
                {
                    // 12-22: on the curve of the sprint. The clip's own value came in one frame at the start and was gone in one at the end, and with
                    // it the turn of the hips (Kinemation's turn layer).
                    _sprintPoseFade = Animator != null ? Mathf.Clamp01(Animator.GetFloat(SprintPoseWeightHash)) * SprintShare : 0f;
                    _lr2Playables.SprintPoseOverride = _sprintPoseFade;
                    return;
                }
                if (IsSprinting) _sprintPoseFade = Animator != null ? Mathf.Clamp01(Animator.GetFloat(SprintPoseWeightHash)) : 0f;
                else if (slideBlend < 1f) _sprintPoseFade = Mathf.Lerp(_slideFromSprint, 0f, slideBlend);
                else _sprintPoseFade = slideEase ? Mathf.MoveTowards(_sprintPoseFade, 0f, Time.deltaTime / SlideEaseSeconds) : 0f;
                _lr2Playables.SprintPoseOverride = IsSprinting ? -1f : _sprintPoseFade;
            }
        }

        // ------------------------------------------------------------------ 12-22: from one state to the next (LR2Anim.StateFlow)

        /// <summary>How fast the run leaves a body: sooner when the soldier wants to shoot or aim, later when he stops, where the way of the head is longer.</summary>
        private float LeaveTau => _input.fire || _input.aim || Time.time < _sprintOutUntil ? FightOutTau : Movement != null && !Movement.IsMoving ? StopTau : SprintOutTau;

        /// <summary><c>-lr2NoThrowOutOfSprint</c>: with sprint held the throw is drawn in the sprint carry, as before.</summary>
        private static readonly bool ThrowsOutOfCarry = !LR2RunFlags.HasFlag("-lr2NoThrowOutOfSprint");
        /// <summary>He throws while he holds sprint: trunk, legs and speed stay in the run (hit boxes, eye and the place a shot starts
        /// from are on them), only the arms leave the sprint carry so that the throw is seen. The last 0.15 s belong to the run again.</summary>
        private bool ThrowOutOfCarry => _throwing && ThrowsOutOfCarry && Time.time < _throwEnd - 0.15f;

        /// <summary>Moves the one curve of the sprint on by a frame, before the gun reads it.</summary>
        private void StepSprint(float dt)
        {
            if (Movement == null) return;
            float leave = LeaveTau;
            Movement.SprintOutTau = leave;
            _wallInWay = WallInWay();
            bool run = Movement.BodySprint && !_wallInWay;
            _sprintGlide.Step(run ? 1f : 0f, run ? SoldierMovement.SprintInTau : leave, dt, 0.0005f);
        }

        /// <summary>
        /// He sprints at a wall and is about to reach it: arms and gun come out of the run now, the legs go on. Before (film, 12-24) the gun hung
        /// low in the run until 0.17 s after the hit and was out of the picture for as long.
        /// </summary>
        private bool WallInWay()
        {
            if (!LR2Anim.ReadyPose || Movement.State != SoldierMoveState.Sprinting || ActiveItem is not LR2Firearm) return false;
            Vector3 way = Movement.Velocity;
            way.y = 0f;
            float speed = way.magnitude, reach = 0.4f + Mathf.Max(speed, 2f) * WallAheadSeconds;
            way = speed > 1.5f ? way / speed : Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward;     // stopped by it already
            if (_wallInWay) reach += 0.15f;
            if (!Physics.Raycast(transform.position + Vector3.up * 1.25f, way, out var wall, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ||
                Vector3.Dot(wall.normal, way) > -0.7f) return false;
            _wallInWayAt = wall.point;
            return true;
        }

        /// <summary>The wall he sprints at (see <see cref="WallInWay"/>): the gun, still low in the run, points past it and does not see it.</summary>
        public bool SprintsAtWall(out Vector3 at)
        {
            at = _wallInWayAt;
            return _wallInWay;
        }

        /// <summary>Hands the weights of a sprint, a slide or a prone soldier to Kinemation.</summary>
        private void FlowWeights(float dt)
        {
            bool carried = _slideClock >= 0f || _slideCapGate > 0f || _proneGate > 0f;       // these change on straight lines: round their corners
            _armsGlide.Step(1f - FullBodyWeightEffective * _bodyArms, carried ? 0.035f : 0.010f, dt, 0.0005f);
            if (UserInput == null) return;
            bool throws = ThrowOutOfCarry && Movement != null && Movement.BodySprint;
            _throwArms.Step(throws ? 1f : 0f, throws ? FightOutTau : SoldierMovement.SprintInTau, dt, 0.0005f);
            SetNow(ref _armsInput, FPSANames.PlayablesWeight, Mathf.Lerp(Mathf.Clamp01(_armsGlide.x), 1f, _throwArms.x));
            SetNow(ref _lookInput, "LookLayerWeight", 1f - 0.2f * SprintShare);
            SetNow(ref _stabInput, FPSANames.StabilizationWeight, 1f - 0.22f * SprintShare);
        }

        /// <summary>A number of Kinemation's input controller; most of them follow their target with an exponential of their own (7 a second).</summary>
        private struct DrivenInput { public int index; public float follow, target; public bool known; }

        /// <summary>
        /// Sets the target so that the number is <paramref name="want"/> in this very frame. The curves of LR2Glide start and end softly; behind a
        /// second exponential they would only come late. Does nothing while the number stands where it should.
        /// </summary>
        private void SetNow(ref DrivenInput input, string name, float want)
        {
            if (!input.known)
            {
                input.known = true;
                input.index = UserInput.GetPropertyIndex(name);
                input.target = float.NaN;
                var config = UserInput.GetConfig();
                if (config != null) foreach (var p in config.floatProperties) if (p.name == name) input.follow = p.interpolationSpeed;
            }
            if (input.index < 0) return;
            float now = UserInput.GetValue<float>(input.index);
            bool direct = input.follow <= 0f;
            if (now == want && (direct || input.target == want)) return;
            float share = 1f - Mathf.Exp(-input.follow * Time.deltaTime);
            input.target = direct || share < 1e-4f || Mathf.Abs(want - now) < 1e-5f ? want : now + (want - now) / share;
            UserInput.SetValue(input.index, input.target);
        }

        /// <summary>A new life, or none: every curve at rest, and no target that stood ahead of its number (<see cref="SetNow"/>) stays behind.</summary>
        private void ResetFlow()
        {
            _sprintGlide = _gateGlide = _leanGlide = _throwArms = default;
            _wallInWay = false;
            _armsGlide = new LR2Glide(1f);
            _bodyArms = SprintArms;
            _armsInput.target = _lookInput.target = _stabInput.target = _leanInput.target = float.NaN;
            if (UserInput == null || !LR2Anim.StateFlow) return;
            UserInput.SetValue("LookLayerWeight", 1f);
            UserInput.SetValue(FPSANames.StabilizationWeight, 1f);
            UserInput.SetValue(FPSANames.LeanInput, 0f);
        }

        /// <summary>
        /// D56: start a life from a clean animation state. Death disables the driver Animator in whatever state it was in
        /// (sprint blend, prone, crouch transition) and the Kinemation inputs keep their last values; re-enabling it at the
        /// spawn resumed all of that: dying prone replayed the prone-to-crouch-to-stand get-up for 3 s with the gun rolled
        /// 22 degrees, dying mid-sprint kept the sprint look/stabilisation weights for the whole next life (C17).
        /// </summary>
        private void ResetAnimationState()
        {
            _lookWeight = _lookTarget = _stabWeight = _stabTarget = _playablesWeight = 1f; // a new life starts settled
            _playablesWeightVelocity = 0f;
            _lastLean = 0f;
            ResetFlow();
            if (UserInput != null)
            {
                UserInput.SetValue(FPSANames.StabilizationWeight, 1f);
                UserInput.SetValue("LookLayerWeight", 1f);
                UserInput.SetValue(FPSANames.PlayablesWeight, 1f);
                UserInput.SetValue(FPSANames.LeanInput, 0f);
                UserInput.SetValue(FPSANames.MouseDeltaInput, Vector4.zero);
                UserInput.SetValue(FPSANames.MouseInput, new Vector4(_yawAccum, 0f, 0f, 0f));
                UserInput.SetValue(FPSANames.TurnOffset, 0f);
            }
            if (Movement != null) Movement.ResetAnimatorParams();
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null)
            {
                for (int layer = 0; layer < Animator.layerCount; layer++)
                    foreach (int h in DefaultStateHashes)
                        if (Animator.HasState(layer, h)) { Animator.Play(h, layer, 0f); break; }
                Animator.Update(0f);
            }
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i] == null) continue;
                _items[i].transform.localPosition = Vector3.zero;
                _items[i].transform.localRotation = Quaternion.identity;
            }
            _editingAttachments = false;
            _introInspecting = false;
            _throwing = false;
            ClearHeldGrenade();
            if (_proxy != null) _proxy.ResetTransientState();
            if (Playables != null) Playables.StopAnimation(0f);
            var skel = transform.Find("Skeleton");
            if (skel != null) skel.localRotation = Quaternion.identity;
            // the body-curve gates start closed: a stale prone/sprint curve must not reach the new life's first frame
            _fullBodyGate = _proneGate = 0f;
            FullBodyWeightEffective = ProneWeightEffective = 0f;
            if (_lr2Playables != null)
            {
                _lr2Playables.FullBodyOverride = _lr2Playables.ProneOverride = 0f;
                _lr2Playables.SprintPoseOverride = 0f;
            }
        }

        private void OnDied(DamageInfo info)
        {
            LR2Execution.NotifyAttackerDamaged(this);
            if (_rigRestFrame == Time.frameCount) RigBack();    // shot in the frame the rig lay at rest: the body falls from where it was
            _rigAgain = false;
            _killer = info.attacker;
            _deathPos = transform.position;
            _editingAttachments = false; // B136
            _introInspecting = false;
            _throwing = false;
            ClearHeldGrenade();
            if (_firePressed && ActiveItem != null) ActiveItem.OnFireReleased();
            _firePressed = false;
            if (ActiveItem != null) ActiveItem.CancelActions();
            ForceResetAimState();
            _switching = false;
            // killed in the middle of a quick knife: it is the gun he fights with that falls, not the knife
            if (_melee != MeleePhase.None && ActiveItem is LR2Melee && _meleeReturn >= 0 && _meleeReturn < _items.Count && _items[_meleeReturn] != null)
            {
                ActiveItem.gameObject.SetActive(false);
                _activeIndex = _meleeReturn;
                ActiveItem.gameObject.SetActive(true);
            }
            _melee = MeleePhase.None;
            _input.ClearAll();
            Movement.ResetState();
            Movement.enabled = false;
            _controller.enabled = false;
            ResetFlow();
            Stress.Clear();

            if (GetComponent<PainVoice>() == null)
            {
                var s = LR2CommonSounds.Instance;
                if (s != null) LR2Audio.PlayAt(s.bodyFall, transform.position, 1f, 0.45f);
            }

            if (CameraController != null) CameraController.enabled = false;
            SetHeadHidden(false);
            if (_ragdoll != null) _ragdoll.BackToDrawn();
            if (IsLocalPlayer)
                BeginDeathCam();
            if (FPSAnimator != null) FPSAnimator.enabled = false;
            long from = LR2.Core.LR2HitchLog.Begin;
            bool heldByExecution = LR2Execution.BeginOnVictimDied(this, info);
            if (heldByExecution)
            {
                if (_ragdoll != null) _ragdoll.HoldForExecution();
                else if (Animator != null) Animator.enabled = false;
            }
            else if (_ragdoll != null) _ragdoll.Activate(info);
            else if (Animator != null) Animator.enabled = false;
            LR2.Core.LR2HitchLog.Took("ragdoll start", from);

            from = LR2.Core.LR2HitchLog.Begin;
            DropWeapon(info);
            LR2.Core.LR2HitchLog.Took("gun dropped", from);
            LR2.FX.LR2Dismember.OnSoldierDied(this, info, _ragdoll, _droppedWeapon);
            Died?.Invoke(this, info);
        }

        private GenericBoneMirror _mirrorOfBody;
        private void DropWeapon(DamageInfo info)
        {
            var item = ActiveItem;
            if (item == null) return;
            // the gun falls from where it was seen: play holds it at the cheek, others saw it low, and it was up there for the first frame of the fall
            Vector3 heldAt = item.transform.localPosition;
            Quaternion heldTurn = item.transform.localRotation;
            var life = _mirrorOfBody != null ? _mirrorOfBody.Life : (_mirrorOfBody = GetComponent<GenericBoneMirror>()) != null ? _mirrorOfBody.Life : null;
            if (life != null && life.DrawnGun(item.transform, out Vector3 seenAt, out Quaternion seenTurn)) item.transform.SetLocalPositionAndRotation(seenAt, seenTurn);
            // B59b: Spawn slightly forward/right of chest & drop forward/downward so close-range attacker fire
            // never drives the dropped weapon backwards through the victim's torso.
            // D56: start from where the gun really is. A fixed standing chest height (1.12 m) made the gun jump up 0.4 m
            // when a crouched soldier died and 0.8 m when a prone one did ("dead while crouching puts the gun up").
            Vector3 fwd = transform.forward;
            Vector3 dropPos = item.transform.position;
            float ahead = Vector3.Dot(dropPos - transform.position, fwd);
            if (ahead < 0.28f) dropPos += fwd * (0.28f - ahead);
            float height = dropPos.y - transform.position.y;
            dropPos.y = transform.position.y + Mathf.Clamp(height, 0.25f, 1.45f);
            _droppedWeapon = s_wholeGunDrop ? WholeGunCopy(item.gameObject, dropPos) : s_shellAhead ? TakeShell(item, dropPos) : GunShell(item.transform, dropPos);
            SetLayerRecursive(_droppedWeapon.transform, LR2Layers.Debris);
            var bounds = new Bounds(_droppedWeapon.transform.position, Vector3.zero);
            foreach (var r in _droppedWeapon.GetComponentsInChildren<Renderer>())
            {
                // the laser beam (up to 100 m long) and its dot at the hit point would drag the collider centre far away
                if (r is LineRenderer || r is TrailRenderer || r is ParticleSystemRenderer || r.name == "LaserDot") continue;
                bounds.Encapsulate(r.bounds);
            }
            var box = _droppedWeapon.AddComponent<BoxCollider>();
            box.center = _droppedWeapon.transform.InverseTransformPoint(bounds.center);
            // in metres: the knife's model is scaled by 100, its box was 80 m long and the knife of a dead man hung in the air
            bool blade = item is LR2.Weapons.LR2Melee;
            Vector3 metres = blade ? new Vector3(0.04f, 0.28f, 0.03f) : new Vector3(0.08f, 0.2f, 0.8f), scaled = _droppedWeapon.transform.lossyScale;
            box.size = new Vector3(metres.x / Mathf.Max(1e-4f, Mathf.Abs(scaled.x)), metres.y / Mathf.Max(1e-4f, Mathf.Abs(scaled.y)), metres.z / Mathf.Max(1e-4f, Mathf.Abs(scaled.z)));
            var rb = _droppedWeapon.AddComponent<Rigidbody>();
            rb.mass = blade ? 0.3f : 3.5f;
            if (blade) rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;   // B290: physics runs 50 times a second; drawn smooth in between
            rb.linearVelocity = transform.forward * 0.9f + transform.right * 0.45f + Vector3.up * 0.25f;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 3.5f;
            if (SoldierRagdoll.RealFall && info.type != DamageType.Explosion && _ragdoll != null)
            {
                // it slips from his hands and falls with him; a box that starts inside his own body was thrown high into the air
                rb.linearVelocity = (Combatant != null ? Combatant.Velocity * 0.6f : Vector3.zero) + transform.forward * 0.35f + transform.right * 0.2f;
                rb.angularVelocity *= 0.3f;
                rb.maxDepenetrationVelocity = 1f;
                foreach (var b in _ragdoll.Bones) if (b != null && b.collider != null) Physics.IgnoreCollision(box, b.collider);
            }
            if (LR2DropAudio.Enabled) _droppedWeapon.AddComponent<LR2DroppedWeaponAudio>();
            Destroy(_droppedWeapon, droppedWeaponLifetime);
            item.transform.SetLocalPositionAndRotation(heldAt, heldTurn);
            item.gameObject.SetActive(false);
        }

        // ---- the dropped gun's shell and the other guns' dressing are made in quiet frames, not in the frame that needs them
        // -lr2NoShellAhead / -lr2NoDressAhead: the old way, all in the frame of the death / of the first change to the gun
        private static readonly bool s_shellAhead = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoShellAhead");
        private static readonly bool s_dressAhead = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoDressAhead");
        private const float AheadBudgetMs = 0.6f;      // of one frame, for all soldiers together

        private sealed class Shell
        {
            public GameObject root;
            public readonly List<Renderer> from = new List<Renderer>();
            public readonly List<GameObject> parts = new List<GameObject>();
            public readonly List<Mesh> baked = new List<Mesh>();   // a part that never was active does not destroy its own
            public Renderer[] todo;
            public int next, posed;
            public readonly List<Pose3> poses = new List<Pose3>();  // by part; null for a part with a plain mesh
        }

        /// <summary>A skinned part's mesh baked ahead, and where the gun's bones stood for it.</summary>
        private sealed class Pose3
        {
            public Mesh from;
            public Transform[] bones;
            public Vector3[] at;
            public Quaternion[] turn;
        }

        private readonly Dictionary<LR2Item, Shell> _shells = new Dictionary<LR2Item, Shell>();
        private static readonly List<Renderer> s_gunRenderers = new List<Renderer>(64);
        private static readonly HashSet<Renderer> s_known = new HashSet<Renderer>();
        private static int s_aheadFrame;
        private static float s_aheadMs;

        private void PrepareAhead()
        {
            if (Time.frameCount != s_aheadFrame) { s_aheadFrame = Time.frameCount; s_aheadMs = 0f; }
            if (s_aheadMs >= AheadBudgetMs || Time.frameCount - _lifeStartFrame < 10) return;
            float began = Time.realtimeSinceStartup;
            if (s_dressAhead)
                for (int i = 0; i < _items.Count; i++)
                    if (_items[i] is LR2Firearm gun && i != _activeIndex && !gun.Dressed)
                    {
                        gun.DressAhead();
                        s_aheadMs = AheadBudgetMs;       // one gun a frame
                        return;
                    }
            var item = ActiveItem;
            if (!s_shellAhead || s_wholeGunDrop || item == null || _switching) return;
            if (!_shells.TryGetValue(item, out var shell) || shell.root == null)
            {
                if (shell != null) DestroyShell(shell);
                _shells[item] = shell = NewShell(item.transform);
                shell.todo = item.GetComponentsInChildren<Renderer>(true);
            }
            while (shell.todo != null && s_aheadMs + (Time.realtimeSinceStartup - began) * 1000f < AheadBudgetMs)
            {
                if (shell.next >= shell.todo.Length) { shell.todo = null; break; }
                var r = shell.todo[shell.next++];
                if (r != null) AddPart(shell, r);
            }
            // then the skinned meshes, baked as the gun is held: the dear part of a death (about 5 ms)
            while (shell.todo == null && shell.posed < shell.parts.Count && s_aheadMs < AheadBudgetMs)
            {
                int i = shell.posed++;
                if (!(shell.from[i] is SkinnedMeshRenderer skin) || skin == null || skin.sharedMesh == null || !skin.gameObject.activeInHierarchy || !skin.enabled) continue;
                long baked = LR2.Core.LR2HitchLog.Begin;
                shell.poses[i] = Bake(item.transform, skin, shell.parts[i].GetComponent<LR2OwnMesh>().mesh);
                LR2.Core.LR2HitchLog.Took("dropped gun baked ahead", baked);
                s_aheadMs = AheadBudgetMs;
            }
            s_aheadMs += (Time.realtimeSinceStartup - began) * 1000f;
        }

        private static Shell NewShell(Transform gun)
        {
            var shell = new Shell { root = new GameObject(gun.name + " (dropped)") };
            shell.root.SetActive(false);
            return shell;
        }

        private static void DestroyShell(Shell shell)
        {
            foreach (var mesh in shell.baked) if (mesh != null) Destroy(mesh);
            if (shell.root != null) Destroy(shell.root);
        }

        private static void AddPart(Shell shell, Renderer r)
        {
            bool skin = r is SkinnedMeshRenderer;
            // the laser of a dead soldier goes out with them (user 11-18), and no glow or smoke lies on the floor
            // nor the live mesh of drops running on the gun (12-24): it is drawn anew for the gun in hand
            if (!(skin || r is MeshRenderer) || r.name == "LaserDot" || r.name == "LaserBeam" || r.name == "Barrel Heat Glow" || r.name == LR2.FX.GunBloodFX.RunoffName) return;
            var part = new GameObject(r.name);
            part.transform.SetParent(shell.root.transform, false);
            part.AddComponent<MeshFilter>();
            part.AddComponent<MeshRenderer>();
            if (skin)
            {
                var mesh = new Mesh();
                part.AddComponent<LR2OwnMesh>().mesh = mesh;
                shell.baked.Add(mesh);
            }
            shell.from.Add(r);
            shell.parts.Add(part);
            shell.poses.Add(null);
        }

        private static Pose3 Bake(Transform gun, SkinnedMeshRenderer skin, Mesh into)
        {
            into.name = skin.sharedMesh.name + " (dropped)";
            skin.BakeMesh(into, true);
            var bones = skin.bones;
            var pose = new Pose3 { from = skin.sharedMesh, bones = bones, at = new Vector3[bones.Length], turn = new Quaternion[bones.Length] };
            var back = Quaternion.Inverse(skin.transform.rotation);
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null)
                {
                    pose.at[i] = skin.transform.InverseTransformPoint(bones[i].position);
                    pose.turn[i] = back * bones[i].rotation;
                }
            return pose;
        }

        /// <summary>The baked mesh still shows the gun: no bone has moved by 4 mm or 3 degrees (a magazine out, a bolt back).</summary>
        private static bool Still(SkinnedMeshRenderer skin, Pose3 pose)
        {
            if (pose == null || pose.from != skin.sharedMesh) return false;
            var back = Quaternion.Inverse(skin.transform.rotation);
            float near = 0.004f / Mathf.Max(1e-4f, skin.transform.lossyScale.x);
            for (int i = 0; i < pose.bones.Length; i++)
            {
                var bone = pose.bones[i];
                if (bone == null) continue;
                if ((skin.transform.InverseTransformPoint(bone.position) - pose.at[i]).sqrMagnitude > near * near ||
                    Quaternion.Angle(back * bone.rotation, pose.turn[i]) > 3f) return false;
            }
            return true;
        }

        /// <summary>The shell as the gun looks now: poses, meshes and materials are read at this moment.</summary>
        private GameObject TakeShell(LR2Item item, Vector3 at)
        {
            var gun = item.transform;
            if (!_shells.TryGetValue(item, out var shell) || shell.root == null) shell = NewShell(gun);
            _shells.Remove(item);
            // parts fitted since it was made, and those a death came too early for
            s_known.Clear();
            foreach (var r in shell.from) s_known.Add(r);
            gun.GetComponentsInChildren(true, s_gunRenderers);
            foreach (var r in s_gunRenderers) if (!s_known.Contains(r)) AddPart(shell, r);
            s_known.Clear();
            s_gunRenderers.Clear();
            var root = shell.root.transform;
            root.SetPositionAndRotation(at, gun.rotation);
            root.localScale = gun.lossyScale;
            Matrix4x4 toGun = gun.worldToLocalMatrix;
            Vector3 of = gun.lossyScale;
            for (int i = 0; i < shell.parts.Count; i++)
            {
                var r = shell.from[i];
                var part = shell.parts[i];
                if (!FillPart(r, part, shell.poses[i]))
                {
                    if (part.TryGetComponent<LR2OwnMesh>(out var unused)) Destroy(unused.mesh);
                    part.SetActive(false);
                    Destroy(part);
                    continue;
                }
                var t = part.transform;
                Vector3 scale = r.transform.lossyScale;
                t.localPosition = toGun.MultiplyPoint3x4(r.transform.position);
                t.localRotation = Quaternion.Inverse(gun.rotation) * r.transform.rotation;
                t.localScale = new Vector3(scale.x / of.x, scale.y / of.y, scale.z / of.z);
            }
            shell.root.SetActive(true);
            return shell.root;
        }

        private static bool FillPart(Renderer r, GameObject part, Pose3 ready)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            Mesh mesh;
            var filter = part.GetComponent<MeshFilter>();
            if (r is SkinnedMeshRenderer skin)
            {
                if (skin.sharedMesh == null || !part.TryGetComponent<LR2OwnMesh>(out var own)) return false;
                mesh = own.mesh;
                if (!Still(skin, ready))
                {
                    long baked = LR2.Core.LR2HitchLog.Begin;
                    mesh.name = skin.sharedMesh.name + " (dropped)";
                    skin.BakeMesh(mesh, true);
                    LR2.Core.LR2HitchLog.Took("dropped gun baked at death", baked);
                }
            }
            else if (r.TryGetComponent<MeshFilter>(out var src) && src.sharedMesh != null) mesh = src.sharedMesh;
            else return false;
            filter.sharedMesh = mesh;
            var shown = part.GetComponent<MeshRenderer>();
            shown.sharedMaterials = r.sharedMaterials;
            shown.shadowCastingMode = r.shadowCastingMode;
            shown.receiveShadows = r.receiveShadows;
            shown.renderingLayerMask = r.renderingLayerMask;
            return true;
        }

        // -lr2WholeGunDrop: the way until 12-22, kept to compare the cost
        private static readonly bool s_wholeGunDrop = LR2.Core.LR2RunFlags.HasFlag("-lr2WholeGunDrop");

        /// <summary>
        /// B290: only what is seen of the gun, one plain object per shown part. A copy of the whole gun woke every script, animator
        /// and scope camera on it just to remove them again, in the very frame in which the ragdoll starts.
        /// </summary>
        private static GameObject GunShell(Transform gun, Vector3 at)
        {
            var shell = new GameObject(gun.name + " (dropped)");
            shell.transform.SetPositionAndRotation(at, gun.rotation);
            shell.transform.localScale = gun.lossyScale;
            Matrix4x4 toGun = gun.worldToLocalMatrix;
            foreach (var r in gun.GetComponentsInChildren<Renderer>(false))
            {
                // the laser of a dead soldier goes out with them (user 11-18), and no glow or smoke lies on the floor
                // nor the live mesh of drops running on the gun (12-24): it is drawn anew for the gun in hand
                if (!r.enabled || r.name == "LaserDot" || r.name == "LaserBeam" || r.name == "Barrel Heat Glow" || r.name == LR2.FX.GunBloodFX.RunoffName) continue;
                Mesh mesh;
                Vector3 scale = r.transform.lossyScale;
                if (r is SkinnedMeshRenderer skin)
                {
                    if (skin.sharedMesh == null) continue;
                    mesh = new Mesh { name = skin.sharedMesh.name + " (dropped)" };
                    skin.BakeMesh(mesh, true);
                }
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) mesh = filter.sharedMesh;
                else continue;
                var part = new GameObject(r.name);
                var t = part.transform;
                t.SetParent(shell.transform, false);
                t.localPosition = toGun.MultiplyPoint3x4(r.transform.position);
                t.localRotation = Quaternion.Inverse(gun.rotation) * r.transform.rotation;
                Vector3 of = gun.lossyScale;
                t.localScale = new Vector3(scale.x / of.x, scale.y / of.y, scale.z / of.z);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shown = part.AddComponent<MeshRenderer>();
                shown.sharedMaterials = r.sharedMaterials;
                shown.shadowCastingMode = r.shadowCastingMode;
                shown.receiveShadows = r.receiveShadows;
                shown.renderingLayerMask = r.renderingLayerMask;
                if (r is SkinnedMeshRenderer) part.AddComponent<LR2OwnMesh>().mesh = mesh;
            }
            return shell;
        }

        private GameObject WholeGunCopy(GameObject gun, Vector3 at)
        {
            _droppedWeapon = Instantiate(gun, at, gun.transform.rotation);
            foreach (var b in _droppedWeapon.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(b);
            foreach (var a in _droppedWeapon.GetComponentsInChildren<Animator>(true)) Destroy(a);
            foreach (var l in _droppedWeapon.GetComponentsInChildren<Light>(true)) Destroy(l);
            foreach (var p in _droppedWeapon.GetComponentsInChildren<ParticleSystem>(true)) Destroy(p.gameObject);
            // the MK18 carries four scope cameras (Camera is not a MonoBehaviour, so the strip above kept them): a dropped
            // copy must not render anything
            foreach (var cam in _droppedWeapon.GetComponentsInChildren<Camera>(true)) { cam.enabled = false; cam.targetTexture = null; }
            // the laser beam and dot are plain renderers (the WeaponLaser script itself is stripped above), so a dead soldier's
            // dropped gun kept a frozen beam (user 11-18: "turn off enemies laser once they die")
            foreach (var lr in _droppedWeapon.GetComponentsInChildren<LineRenderer>(true)) Destroy(lr);
            foreach (var t in _droppedWeapon.GetComponentsInChildren<Transform>(true))
                if (t != null && (t.name == "LaserDot" || t.name == "LaserBeam" || t.name == "Barrel Heat Glow")) Destroy(t.gameObject);
            return _droppedWeapon;
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }

        private const float OwnNear = 0.015f;

        private void BeginDeathCam()
        {
            if (ViewCamera == null) return;
            var cam = ViewCamera.transform;
            if (!_hasCamBindPose && cam.parent != null)
            {
                _camParent = cam.parent;
                _camLocalPos = cam.localPosition;
                _camLocalRot = cam.localRotation;
                _hasCamBindPose = true;
            }
            cam.SetParent(null, true);
            DeathFall = 0f;
            _deathHead = DeathEyes && Animator != null ? LR2Bones.Get(Animator, HumanBodyBones.Head) : null;
            if (_deathHead != null)
            {
                _deathEyeOffset = _deathHead.InverseTransformPoint(cam.position);
                _deathEyeTurn = Quaternion.Inverse(_deathHead.rotation) * cam.rotation;
                _deathHeadTop = _deathHead.position.y;
            }
            SetHeadHidden(true);        // the own head stays out of the own eyes
        }

        private void UpdateDeathCam()
        {
            if (ViewCamera == null || ViewCamera.transform.parent != null) return;
            var cam = ViewCamera.transform;
            if (_deathHead != null)
            {
                float dt = Time.deltaTime;
                Vector3 head = _deathHead.position;
                bool inExecution = LR2Execution.IsVictim(this);
                DeathFall = inExecution ? 0f : Mathf.Max(DeathFall, Mathf.Clamp01((_deathHeadTop - head.y) / Mathf.Max(0.3f, _deathHeadTop - (_deathPos.y + 0.2f))));
                Vector3 want = _deathHead.TransformPoint(_deathEyeOffset);
                // the eyes stay on this side of a wall and above the floor
                if (Physics.Linecast(head, want, out var wall, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    want = wall.point + wall.normal * 0.05f;
                if (Physics.Raycast(want + Vector3.up * 0.45f, Vector3.down, out var floor, 0.55f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && want.y < floor.point.y + 0.10f)
                    want.y = floor.point.y + 0.10f;
                cam.position = Vector3.Lerp(cam.position, want, LR2Math.Damp(inExecution ? 22f : 16f, dt));
                // dying at a run the body went on and the smoothed eye stayed a third of a metre behind it, inside his own vest
                if (!inExecution) cam.position = want + Vector3.ClampMagnitude(cam.position - want, 0.04f);
                Quaternion turn = _deathHead.rotation * _deathEyeTurn;
                if (!inExecution && DeathFall > 0.5f)
                {
                    // on the floor the eyes look along it, not into it and not into the sky: the pitch stays between 15 degrees down and 12 up
                    Vector3 f = turn * Vector3.forward, up = turn * Vector3.up;
                    Vector3 flat = new Vector3(f.x, 0f, f.z);
                    if (flat.sqrMagnitude < 0.01f) flat = new Vector3(up.x, 0f, up.z);
                    if (flat.sqrMagnitude < 0.0001f) flat = transform.forward;
                    float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg, -15f, 12f) * Mathf.Deg2Rad;
                    Vector3 held = flat.normalized * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
                    Quaternion level = Quaternion.LookRotation(held, Mathf.Abs(Vector3.Dot(held, up)) < 0.97f ? up : Vector3.up);
                    turn = Quaternion.Slerp(turn, level, Mathf.InverseLerp(0.5f, 0.85f, DeathFall));
                }
                // as he falls the collar and the straps of his own vest come right up to the eye: black rags across the picture for some frames
                ViewCamera.nearClipPlane = Mathf.Max(ViewCamera.nearClipPlane, Mathf.Lerp(OwnNear, 0.085f, Mathf.InverseLerp(0.3f, 0.7f, DeathFall)));      // the phone has it farther out from the start
                cam.rotation = Quaternion.Slerp(cam.rotation, turn, LR2Math.Damp(inExecution ? 22f : DeathFall < 0.9f ? 8f : 3.5f, dt));
                return;
            }
            Vector3 focus = _deathPos + Vector3.up * 0.6f;
            Vector3 lookTarget = _killer != null && _killer.IsAlive ? _killer.ChestPosition : focus;
            Vector3 away = (focus - lookTarget);
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            Vector3 desired = focus + away.normalized * deathCamDistance + Vector3.up * deathCamHeight;
            if (Physics.Linecast(focus, desired, out var block, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                desired = block.point + block.normal * 0.25f;
            cam.position = Vector3.Lerp(cam.position, desired, LR2Math.Damp(3f, Time.deltaTime));
            // it starts in his eyes: the helmet is drawn once it is outside of it (it showed the black inside of the helmet for a frame)
            if (IsHeadHidden && (cam.position - EyeTransform.position).sqrMagnitude > 0.35f * 0.35f) SetHeadHidden(false);
            Quaternion look = Quaternion.LookRotation((lookTarget - cam.position).normalized);
            cam.rotation = Quaternion.Slerp(cam.rotation, look, LR2Math.Damp(4f, Time.deltaTime));
        }

        private void EndDeathCam()
        {
            _deathHead = null;
            DeathFall = 0f;
            if (ViewCamera != null) ViewCamera.nearClipPlane = OwnNear;
            if (ViewCamera == null || !_hasCamBindPose || _camParent == null) return;
            var cam = ViewCamera.transform;
            cam.SetParent(_camParent, false);
            cam.localPosition = _camLocalPos;
            cam.localRotation = _camLocalRot;
            ClearCameraPlayback(CameraController);
            var bodycam = ViewCamera.GetComponent<BodycamRig>();
            if (bodycam != null) bodycam.ResetState();
        }

        private static FieldInfo[] _cameraPlaybackFields;

        /// <summary>
        /// FPSAnimator is disabled while dead, so a camera shake or reload camera animation that was playing at the moment
        /// of death freezes and would finish playing after respawn. Kinemation's FPSCameraController has no public reset,
        /// so its protected playback state is cleared here (the vendor code treats a null shake or animation as idle).
        /// </summary>
        private static void ClearCameraPlayback(FPSCameraController controller)
        {
            if (controller == null) return;
            if (_cameraPlaybackFields == null)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(FPSCameraController);
                _cameraPlaybackFields = new[]
                {
                    type.GetField("_activeShake", flags), type.GetField("_cameraShake", flags),
                    type.GetField("_cameraShakeTarget", flags), type.GetField("_cameraShakePlayback", flags),
                    type.GetField("_cameraAnimationAsset", flags), type.GetField("_activeCameraAnimation", flags),
                    type.GetField("_cachedCameraAnimation", flags), type.GetField("_animationPlayback", flags),
                    type.GetField("_animationLength", flags),
                };
            }
            foreach (var field in _cameraPlaybackFields)
            {
                if (field == null) continue;
                object idle = field.FieldType == typeof(KINEMATION.Shared.KAnimationCore.Runtime.Core.KTransform)
                    ? KINEMATION.Shared.KAnimationCore.Runtime.Core.KTransform.Identity
                    : field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null;
                field.SetValue(controller, idle);
            }
        }

        public void Teleport(Vector3 position, float yaw)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _yawAccum = yaw;
            _pitch = 0f;
            if (!_initialized)
            {
                bool solid = _controller != null && _controller.enabled;
                if (solid) _controller.enabled = false;
                transform.position = position;
                if (solid) _controller.enabled = true;
                return;
            }
            Movement.Teleport(position);
        }

        /// <summary>Synced 1:1 replay pose update without resetting Animator or ragdoll state.</summary>
        public void SyncPositionImmediate(Vector3 pos, float yaw, float pitch)
        {
            if ((transform.position - pos).sqrMagnitude > 0.0001f)
            {
                bool ccWasEnabled = _controller != null && _controller.enabled;
                if (ccWasEnabled) _controller.enabled = false;
                transform.position = pos;
                if (ccWasEnabled) _controller.enabled = true;
            }
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _yawAccum = yaw;
            _pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        /// <summary>
        /// B173 and the respawn pop (11-27). Kinemation's layer jobs stay frozen while the soldier is dead (FPSAnimator is
        /// disabled), and the respawn frame was drawn with the data they had at death: a soldier who died aiming came back at
        /// the sight (ADS weight 0.9) and dropped over 0.15 s, and the equip motion's lowered start pose appeared one frame
        /// late, a 36 deg / 23 cm jump. This snaps the ADS weight to the hip and updates every layer once, so the first frame
        /// of the new life already shows the equip motion from its start. If FPSAnimator's own Update also runs this frame,
        /// the layers simply advance one extra frame.
        /// </summary>
        private void RefreshKinemationForNewLife()
        {
            // Every gun, not only the one equipped now: a soldier who died aiming another slot (the pistol) comes back with
            // the rifle, and the respawn frame is still drawn by the old gun's layers, which the rifle's profile then blends
            // from. A gun's normal ADS speed is set again when it is next equipped.
            foreach (var item in _items)
                if (item is LR2Firearm gun) gun.SnapAdsToHip();
            var bones = GetComponent<FPSBoneController>();
            if (bones != null && FPSAnimator != null && FPSAnimator.isActiveAndEnabled) bones.UpdateController();
            _lifeStartFrame = Time.frameCount;
            _deferredMotion = null;
        }

        /// <summary>Revives the soldier at a spawn: health, ammo, pose, controls, camera.</summary>
        public void Respawn(Vector3 position, float yaw)
        {
            LR2.Core.LR2HitchLog.Mark("respawn");
            long all = LR2.Core.LR2HitchLog.Begin;
            if (IsLocalPlayer) LR2Audio.ClearExplosionMuffle();
            // A PC that joins late can read a soldier's spawn and his respawn before his first frame (NetGame.Client). He has
            // nothing to reset yet, and what Start has not set up must not be touched (the input controller threw here, and the
            // rest of the message was lost): he only takes the place. Start reads it from the transform.
            if (!_initialized)
            {
                // killed in those same few messages: stand him up again
                if (IsDead)
                {
                    LR2.FX.LR2Dismember.Restore(this);
                    if (_ragdoll != null) _ragdoll.Deactivate();
                    if (_droppedWeapon != null) Destroy(_droppedWeapon);
                    if (Animator != null) Animator.enabled = true;
                    if (FPSAnimator != null) FPSAnimator.enabled = true;
                    _controller.enabled = true;
                    Movement.enabled = true;
                    Health.Revive();
                }
                Teleport(position, yaw);
                _lateKind = LR2.Weapons.Special.SpecialWeaponKind.None;
                return;
            }
            if (_droppedWeapon != null) Destroy(_droppedWeapon);
            LR2.FX.LR2Dismember.Restore(this);
            LR2Execution.OnSoldierReset(this);
            LR2Execution.ClearAwareness(Combatant);
            _execReturnSlot = -1;
            bool wasDead = IsDead;
            // B136h: Restore bone rest transforms + rebind Animator BEFORE rebuilding Kinemation playables so
            // PoseSampler/BlendingLayer/AttachHandLayer never capture crumpled corpse angles into the next life.
            if (_ragdoll != null) _ragdoll.Deactivate();
            // Re-parent ViewCamera under Head BEFORE Animator.Rebind() and RebuildPlayables() so Kinemation binds Head/Camera stream handles cleanly.
            EndDeathCam();
            if (!IsLocalPlayer)
            {
                ClearCameraPlayback(CameraController);
                var bodycam = ViewCamera != null ? ViewCamera.GetComponent<BodycamRig>() : null;
                if (bodycam != null) bodycam.ResetState();
            }
            if (Animator != null)
            {
                Animator.enabled = true;
                long from = LR2.Core.LR2HitchLog.Begin;
                if (wasDead) Animator.Rebind();
                LR2.Core.LR2HitchLog.Took("animator bound", from);
            }
            if (CameraController != null) CameraController.enabled = true;

            _controller.enabled = true;
            Movement.enabled = true;
            Teleport(position, yaw);
            _flinch = _flinchVel = _kick = _kickApplied = Vector2.zero;
            ForceResetAimState();
            _firePressed = false;
            _switching = false;
            _melee = MeleePhase.None;
            _sprintOutUntil = 0f;
            _input.ClearAll();
            ResetAnimationState();

            if (FPSAnimator != null)
            {
                FPSAnimator.enabled = true;
                // Kinemation only rebuilds when it *sees* the Animator re-enable; force it after bone rest + Animator reset.
                if (wasDead)
                {
                    LR2.Core.LR2HitchLog.Mark("animation graph rebuilt");
                    long from = LR2.Core.LR2HitchLog.Begin;
                    FPSAnimator.RebuildPlayables();
                    LR2.Core.LR2HitchLog.Took("graph built", from);
                    // Force synchronous unlink so EquipImmediate(0) rebuilds every procedural layer (Turn/Collision/Sway/ADS)
                    // with fresh TransformStreamHandles after Animator.Rebind() instead of early-returning on the same profile.
                    if (ActiveFirearm != null) ActiveFirearm.UnlinkForRespawn();
                }
            }

            ClearPickupWeapon(false);
            if (Health != null) Health.Revive();
            RefillAmmo();
            foreach (var item in _items) // a new life starts with cold barrels (the gun in the hands at death kept its glow)
                if (item is LR2Firearm gun)
                {
                    gun.ClearBarrelHeat();
                    if (gun.TryGetComponent(out LR2.Weapons.Special.LR2SpecialWeaponController special)) special.ResetForNewLife();
                }
            long equip = LR2.Core.LR2HitchLog.Begin;
            EquipImmediate(0);
            LR2.Core.LR2HitchLog.Took("first gun", equip);
            ForceResetAimState();
            ResetAnimationState();
            RefreshKinemationForNewLife();
            if (Combatant != null) Combatant.SpawnTime = Time.time;
            ConfigureRole();
            Stress.Clear();
            Suit?.ResetForRespawn();
            long told = LR2.Core.LR2HitchLog.Begin;
            Respawned?.Invoke(this);
            GameEvents.RaiseSpawned(Combatant);
            LR2.Core.LR2HitchLog.Took("respawn told", told);
            LR2.Core.LR2HitchLog.Took("respawn in all", all);
        }
    }
}
