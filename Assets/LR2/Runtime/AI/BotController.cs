using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    /// <summary>
    /// Drives a SoldierController exactly like a human would: it produces SoldierInput (move stick, look angles,
    /// trigger, ADS, reload, crouch, jump). Perception -> brain (intent) -> motor (navigation) + aim + trigger discipline.
    /// </summary>
    [RequireComponent(typeof(SoldierController))]
    [DisallowMultipleComponent]
    public class BotController : MonoBehaviour, ISoldierInputSource
    {
        private const int SkillTierCount = 4;
        private static readonly float[] DumbFixedReactionSecByTier = { 0.50f, 0.36f, 0.28f, 0.24f };
        private static readonly float[] DumbAimConeDegByTier = { 3.45f, 2.55f, 2.20f, 1.95f };
        private static readonly float[] DumbSlewDegPerSecByTier = { 145f, 190f, 225f, 260f };
        private static readonly float[] TrackingLateralNoiseMetersByTier = { 0.50f, 0.46f, 0.42f, 0.38f };
        private static readonly float[] TrackingVerticalNoiseMetersByTier = { 0.40f, 0.37f, 0.33f, 0.30f };
        private static readonly float[] TrackingYawNoiseFloorDegByTier = { 1.20f, 1.05f, 0.92f, 0.80f };
        private static readonly float[] TrackingPitchNoiseFloorDegByTier = { 0.68f, 0.60f, 0.52f, 0.45f };
        private static readonly float[] TrackingYawNoiseErrorScaleByTier = { 0.22f, 0.20f, 0.18f, 0.16f };
        private static readonly float[] TrackingPitchNoiseErrorScaleByTier = { 0.14f, 0.13f, 0.11f, 0.10f };
        private static readonly float[] TrackingSpringFrequencyByTier = { 5.4f, 5.6f, 5.8f, 5.9f };
        private static readonly int[] DumbBurstSizeByTier = { 4, 5, 5, 6 };
        private static readonly float[] FitCapsuleRadiusMetersByTier = { 0.45f, 0.40f, 0.35f, 0.30f };
        private static readonly float[] DumbBurstPauseSecByTier = { 0.34f, 0.26f, 0.22f, 0.20f };

        [Header("Setup")]
        [SerializeField] private BotDifficulty difficulty;
        [Tooltip("Optional MonoBehaviour implementing IBotDirectiveProvider (e.g. a future LLM commander).")]
        [SerializeField] private MonoBehaviour directiveProvider;
        [SerializeField] private float directivePollInterval = 1.5f;
        [SerializeField] private float thinkInterval = 0.25f;

        [Header("Debug")]
        [SerializeField] private bool showDebugLabel;
        [SerializeField] private bool drawGizmos = true;

        [Header("Human Behavior Fit (B183)")]
        [Tooltip("HumanLike and HumanFitted share the developer fit; LlmEnhanced and DumbRobotic keep their own behavior.")]
        [SerializeField] private bool useHumanFitProfile = true;
        [Tooltip("Override HumanBehaviorProfileLoader.Current with the inline inspectorFitProfile below for fast tuning.")]
        [SerializeField] private bool useInspectorFitOverride;
        [SerializeField] private HumanBehaviorProfile inspectorFitProfile = new HumanBehaviorProfile();

        public BotDifficulty Difficulty { get => difficulty; set => difficulty = value; }
        public BotArchetype Archetype { get; set; } = BotArchetype.HumanLike;
        public int TierIndex { get; set; } = 1;
        public bool IsFlickingNow => _flickActive;
        public SoldierController Soldier { get; private set; }
        public Combatant Combatant { get; private set; }
        public NavMeshAgent Agent { get; private set; }
        public BotPerception Perception { get; private set; }
        public IBotBrain Brain { get; set; }
        public BotBlackboard Blackboard { get; } = new BotBlackboard();
        public BotIntent Intent => _intent;
        public Combatant CurrentTarget => Blackboard.target;
        public string CurrentGoalName => _intent.goal.ToString();

        // B181: strictly read-only debug telemetry surface for AIBotDebugHUD (zero side effects on AI ticks)
        public struct GoalHistoryEntry
        {
            public BotGoal goal;
            public float time;
            public string reason;
        }
        private readonly GoalHistoryEntry[] _goalHistory = new GoalHistoryEntry[8];
        private int _goalHistoryHead, _goalHistoryCount;
        private BotGoal _lastRecordedGoal;
        private bool _hasRecordedGoal;
        private Vector3 _debugLookPoint, _debugAimTargetPoint;
        private bool _debugHasLookPoint, _debugFiringInput, _debugAdsInput, _debugSprintInput;
        private float _debugAimErrorDeg, _debugReloadStart = -1f;
        private bool _debugWasReloading;

        public int GoalHistoryCount => _goalHistoryCount;
        public GoalHistoryEntry GetGoalHistory(int newestIndex)
        {
            if (newestIndex < 0 || newestIndex >= _goalHistoryCount) return default;
            int idx = (_goalHistoryHead - 1 - newestIndex + _goalHistory.Length * 2) % _goalHistory.Length;
            return _goalHistory[idx];
        }
        public string CurrentReason
        {
            get
            {
                if (_intent.goal == BotGoal.Resupply) return "Resupply (low ammo / armour broken)";
                return Brain is TacticalBotBrain tb && !string.IsNullOrEmpty(tb.CurrentReason) ? tb.CurrentReason : _intent.goal.ToString();
            }
        }
        public Vector3 DebugLookPoint => _debugLookPoint;
        public bool DebugHasLookPoint => _debugHasLookPoint;
        public Vector3 DebugAimTargetPoint => _debugAimTargetPoint;
        public float DebugAimErrorDeg => _debugAimErrorDeg;
        public bool DebugAimingAtHead => _useHead;
        public float CurrentAimSpreadError => _aimError;
        public float SprayHeat => _sprayHeat;
        public float CombatStress => _combatStress;
        public bool IsFlickActive => _flickActive;
        public bool IsFlickCasual => _flickCasual;
        public bool IsFlickOvershoot => _flickOvershoot;
        public bool IsFlickPreFire => _flickPreFire;
        public float FlickProgress => _flickProgress;
        public float FlickTimeLeft => _flickActive ? Mathf.Max(0f, (_flickStartTime + _flickDuration) - Time.time) : 0f;
        public float ReactionTimeLeft => Mathf.Max(0f, _reactionReadyAt - Time.time);
        public float BurstPauseLeft => Mathf.Max(0f, _burstPauseUntil - Time.time);
        public int BurstShotsLeft => Mathf.Max(0, _burstShotsLeft);
        public float ThinkTimeLeft => Mathf.Max(0f, _nextThink - Time.time);
        public float ThinkIntervalSeconds => thinkInterval;
        public float VisionTimeLeft => Perception != null ? Mathf.Max(0f, Perception.NextVisionTime - Time.time) : 0f;
        public float RecoilReactLeft => Mathf.Max(0f, _recoilReactAt - Time.time);
        public float NextFlickAllowedLeft => Mathf.Max(0f, _nextFlickAllowedAt - Time.time);
        public float LookHoldLeft => Mathf.Max(0f, _lookHoldUntil - Time.time);
        public float StrafeSwitchLeft => Mathf.Max(0f, _nextStrafeSwitch - Time.time);
        public float RepathLeft => Mathf.Max(0f, _nextRepath - Time.time);
        public float PreFireLeft => Mathf.Max(0f, _preFireUntil - Time.time);
        public float StuckTimer => _stuckTimer;
        public float DirectiveTimeLeft => Blackboard.hasDirective && Blackboard.directiveUntil < 1e20f ? Mathf.Max(0f, Blackboard.directiveUntil - Time.time) : 0f;
        public BotMicroActionKind ActiveMicroAction => TryPeekMicroStep(out var step, out _) ? step.kind : BotMicroActionKind.None;
        public float MicroStepTimeLeft => TryPeekMicroStep(out _, out float left) ? left : 0f;
        public float RetreatTimeLeft => Brain is TacticalBotBrain tb && tb.IsRetreating ? Mathf.Max(0f, tb.RetreatUntilTime - Time.time) : 0f;
        public float FlankTimeLeft => Brain is TacticalBotBrain tb ? Mathf.Max(0f, tb.FlankUntilTime - Time.time) : 0f;
        public float InvestigateTimeLeft => Blackboard.hasNoise ? Mathf.Max(0f, (Blackboard.noiseTime + 8f) - Time.time) : 0f;
        public float PatrolRepickLeft => Brain is TacticalBotBrain tb ? Mathf.Max(0f, tb.PatrolRepickAtTime - Time.time) : 0f;
        public bool LastInputFire => _debugFiringInput;
        public bool LastInputAim => _debugAdsInput;
        public bool LastInputSprint => _debugSprintInput;
        public float ReloadTimeLeft
        {
            get
            {
                var gun = Soldier != null ? Soldier.ActiveFirearm : null;
                if (gun == null || !gun.IsReloading) return 0f;
                float p = gun.ReloadDisplayProgress;
                if (p > 0.02f && _debugReloadStart >= 0f)
                {
                    float elapsed = Mathf.Max(0f, Time.time - _debugReloadStart);
                    return Mathf.Max(0f, elapsed * (1f - p) / p);
                }
                float fallback = gun.Definition != null ? (gun.IsEmpty ? gun.Definition.emptyReloadTime : gun.Definition.reloadTime) : 2.2f;
                return Mathf.Max(0f, (1f - p) * fallback);
            }
        }

        private bool TryPeekMicroStep(out BotMicroAction step, out float timeLeft)
        {
            step = default;
            timeLeft = 0f;
            var queue = Blackboard.directive.microQueue;
            float now = Time.time;
            if (!Blackboard.hasDirective || now >= Blackboard.directiveUntil || queue == null || queue.Length == 0 || _microIdx < 0 || _microIdx >= queue.Length)
                return false;
            step = queue[_microIdx];
            timeLeft = _microStepUntil > 0f ? Mathf.Max(0f, _microStepUntil - now) : Mathf.Max(0.4f, step.duration);
            return step.kind != BotMicroActionKind.None;
        }

        private void RecordGoalTransition(float now)
        {
            if (_hasRecordedGoal && _intent.goal == _lastRecordedGoal) return;
            _hasRecordedGoal = true;
            _lastRecordedGoal = _intent.goal;
            _goalHistory[_goalHistoryHead] = new GoalHistoryEntry
            {
                goal = _intent.goal,
                time = now,
                reason = CurrentReason
            };
            _goalHistoryHead = (_goalHistoryHead + 1) % _goalHistory.Length;
            _goalHistoryCount = Mathf.Min(_goalHistory.Length, _goalHistoryCount + 1);
        }

        private Combatant _leader;
        private BotIntent _intent;
        private float _nextThink;
        private float _lastThink;
        private float _nextDirectivePoll;

        private BotDifficulty _runtimeAdaptiveDiff;
        private bool _isAdaptiveMode;
        /// <summary>Skirmish lobby per-slot difficulty: true/false beats the global Adaptive setting; null follows it.</summary>
        public bool? AdaptiveOverride { get; set; }
        private float _nextAdaptiveRefresh;

        // B154 DumbRobotic state + B157 custom profile LUT
        private float _dumbNextErrorAt;
        private Vector2 _dumbErr;
        private float[] _fittedCdf;
        private float _fittedCdfA, _fittedCdfB;

        public bool IsAdaptiveMode => _isAdaptiveMode;
        public BotDifficulty ActiveDifficulty => _isAdaptiveMode && _runtimeAdaptiveDiff != null ? _runtimeAdaptiveDiff : difficulty;

        // aim, biomechanical mouse kinematics (Fitts's law / minimum-jerk / Meyer submovements / Harris-Wolpert SDN) & recoil pull-down
        private float _aimYaw, _aimPitch, _yawVel, _pitchVel;
        private float _aimError;
        private float _noiseSeed;
        private bool _useHead;
        private Combatant _lastTarget;
        private Vector3 _perceivedTargetVel;
        private bool _wasVisible;
        private float _lostSightTime;
        private float _reactionReadyAt;
        private float _recoilReactAt;
        private float _sprayHeat;
        private float _combatStress;
        private float _glanceOffsetYaw;

        // B183 Part E: still-hands deadzone, intermittent tracking, sparse impulses, stop-to-shoot, just-in-time ADS, post-burst reload, hurt flips & per-bot pitch traits
        private float _stillHoldUntil, _nextStillCheckAt;
        private float _nextTrackSampleAt;
        private bool _hasTrackSample;
        private Vector2 _sampledTrackDesired;
        private float _trackYawRate, _trackPitchRate;
        private float _nextImpulseAt, _impulseUntil;
        private Vector2 _impulseVel;
        private float _aimHeightBiasDeg, _offCombatPitchBiasDeg;
        private float _onTargetEnteredAt = -1f, _triggerDelayUntil;
        private bool _onTargetPreFire;
        private bool _burstStopRolled, _stopToShootThisBurst;
        private bool _burstAdsRolled, _burstWantsAds;
        private float _adsLeadSec = 0.15f;
        private bool _idleAdsRolled, _idleAdsActive;
        private float _idleAdsRollAt;
        private float _lastOwnShotAt = -999f;
        private float _lastShotFiredAt = -999f;
        private float _postBurstReloadReadyAt = -999f;
        private float _postBurstReloadRolledForShotAt = -999f;
        private bool _postBurstReloadAllowVisible;
        private float _lastHandledDamageTime = -999f;
        private float _hurtCrouchUntil, _dutyCrouchUntil, _nextDutyCrouchRollAt;
        private float _nextNoCombatSprintRollAt;
        private bool _noCombatSprintActive;
        private float _nextJumpAllowedAt = 12f;
        private float _lastNonZeroStrafeSign = 1f;
        private float _correctiveSubmoveLimit;

        // B118 (user 11-19: bots in AI vs AI "turn very roboticly ... look at human mouse moving data, fit a curve through it").
        // Fitted to the Balabit Mouse Dynamics Challenge raw logs (9 sessions, 4,636 movements; Tools-free fit in the commit):
        // speed peaks at 34 % of a movement (IQR 19-56 %) -> beta(2.0, 3.3) speed profile; duration T = 0.167 * A^0.198 with
        // A in px (0.13 deg per px: a median 258 px movement ~ a 34 deg glance in 0.5 s); the path bows a median 8 % of its
        // length (p90 25 %, either side); the primary movement covers a median 92 % and 71 % end with a correction after a
        // short dwell; pauses between movements are log-normal (mu -0.373, sigma 1.036: median 0.72 s).
        private const float HumanBetaA = 2.0f, HumanBetaB = 3.3f;
        /// <summary>A/B switch for QA (<c>-lr2LegacyAim</c>): the pre-B118 aim (minimum-jerk flicks, no bow, Fitts timing for every look).</summary>
        public static readonly bool LegacyAim = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lr2LegacyAim") >= 0;
        private static float[] _humanCdf;
        private float _flickCurve, _flickPerpYaw, _flickPerpPitch, _lookHoldUntil;
        private bool _flickCasual;

        private static float HumanProfile(float u)
        {
            if (_humanCdf == null)
            {
                const int n = 128;
                var c = new float[n + 1];
                float acc = 0f;
                for (int i = 1; i <= n; i++)
                {
                    float x = (i - 0.5f) / n;
                    acc += Mathf.Pow(x, HumanBetaA - 1f) * Mathf.Pow(1f - x, HumanBetaB - 1f);
                    c[i] = acc;
                }
                for (int i = 1; i <= n; i++) c[i] /= acc;
                _humanCdf = c;
            }
            float f = Mathf.Clamp01(u) * (_humanCdf.Length - 1);
            int k = Mathf.Min((int)f, _humanCdf.Length - 2);
            return Mathf.Lerp(_humanCdf[k], _humanCdf[k + 1], f - k);
        }

        private static float Gauss()
        {
            float u1 = Mathf.Max(1e-6f, Random.value), u2 = Random.value;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        }

        /// <summary>Pause before the next look-around, from the fitted log-normal (seconds).</summary>
        private static float HumanPause(float shift = 0f) => Mathf.Clamp(Mathf.Exp(-0.373f + shift + 1.036f * Gauss()), 0.15f, 3.5f);

        /// <summary>Duration of a casual look of <paramref name="deg"/> degrees: the fitted power law with its spread, a bit quicker for better aimers.</summary>
        private static float HumanLookDuration(float deg, float aimSpeed)
        {
            float t = 0.1669f * Mathf.Pow(Mathf.Max(1f, deg / 0.13f), 0.198f) * Mathf.Exp(0.22f * Gauss());
            t *= Mathf.Lerp(1.15f, 0.82f, Mathf.InverseLerp(4.2f, 10.5f, aimSpeed));
            return Mathf.Clamp(t, 0.22f, 1.1f);
        }

        /// <summary>Next scan offset: sweeps back and forth, mostly small steps, sometimes a wide check (half-normal, sigma 38 deg).</summary>
        private float NextScanOffset(float limit)
        {
            float step = Mathf.Clamp(Mathf.Abs(Gauss()) * 38f + 6f, 6f, limit * 1.6f);
            float sign = Random.value < 0.7f ? -Mathf.Sign(_glanceOffsetYaw == 0f ? (Random.value - 0.5f) : _glanceOffsetYaw) : Mathf.Sign(Random.value - 0.5f);
            return Mathf.Clamp(_glanceOffsetYaw + sign * step, -limit, limit);
        }
        private float _nextGlanceAt;

        // Primary ballistic saccade + secondary closed-loop correction state (Meyer 1988; Flash & Hogan 1985)
        private bool _flickActive;
        private float _flickStartTime;
        private float _flickDuration;
        private float _flickStartYaw, _flickStartPitch;
        private float _flickGoalYaw, _flickGoalPitch;
        private float _nextFlickAllowedAt;
        // B89 (user 11-19 00:13: "human players can sometimes overshoot, and some pros start pre shooting even, add those")
        private bool _flickOvershoot, _flickPreFire;
        private float _flickProgress;
        private bool _expectedSpotWasHidden;
        private float _preFireUntil;
        /// <summary>QA/docs: flicks started, overshoots, flick pre-fires and corner pre-fires since spawn.</summary>
        public Vector4 FlickStats => new Vector4(_statFlicks, _statOvershoots, _statFlickPreFires, _statCornerPreFires);
        private int _statFlicks, _statOvershoots, _statFlickPreFires, _statCornerPreFires;
        private float _sdnPhase;

        // trigger discipline
        private int _burstShotsLeft;
        private float _burstPauseUntil;
        private LR2Firearm _subscribedGun;

        // resupply (B74b: disengaged-only AmmoCrate seeking on broken armour or low reserve ammo)
        private Health _subscribedHealth;
        private bool _armorBroken;
        private AmmoCrate _resupplyCrate;
        private Vector3 _resupplyDestination;
        private float _nextCrateScanAt;

        public bool NeedsResupply => Blackboard.armorBroken || Blackboard.lowAmmo;
        public AmmoCrate TargetResupplyCrate => _resupplyCrate;

        // movement
        private Vector3 _lastDestination;
        private Vector3 _lastSteer;
        private float _nextRepath;
        private float _strafeDir;
        private float _nextStrafeSwitch;
        private float _stuckTimer;
        private float _lastCrouchToggle;
        private bool _slideUsed;
        private bool _slideFrame;
        private bool _peekStanding;
        private float _nextPeekToggle;
        // B151: Avatar Pilot micro-action chunk state & Tactical Micro modulation
        private int _microIdx;
        private float _microStepUntil;
        private bool _microStepActionFired;
        private float _lastProneToggle;

        private void Awake()
        {
            Soldier = GetComponent<SoldierController>();
            Combatant = GetComponent<Combatant>();
            Agent = GetComponent<NavMeshAgent>();
            if (Agent != null)
            {
                Agent.updatePosition = false;
                Agent.updateRotation = false;
                Agent.autoTraverseOffMeshLink = false;
            }
            Brain ??= new TacticalBotBrain();
            _noiseSeed = Random.value * 100f;
            InitHumanTraits();
        }

        private void InitHumanTraits()
        {
            var fit = ActiveFitProfile(false);
            float heightMean = fit != null ? fit.aimHeightOffsetDeg : 1.8f;
            float heightSd = fit != null ? fit.aimHeightOffsetSdDeg : 3.7f;
            _aimHeightBiasDeg = heightMean + Gauss() * heightSd;
            float oMean = fit != null ? fit.offCombatPitchDownDeg : 3.5f;
            float oSd = fit != null ? fit.offCombatPitchSdDeg : 4.0f;
            _offCombatPitchBiasDeg = Mathf.Clamp(oMean + Gauss() * oSd, -0.5f, 9.0f);
        }

        private float AppliedAimHeightBiasDeg(float distMeters)
        {
            float d = Mathf.Max(distMeters, 2.5f);
            float maxLowDeg = Mathf.Atan2(0.45f, d) * Mathf.Rad2Deg;
            float maxHighDeg = Mathf.Atan2(0.30f, d) * Mathf.Rad2Deg;
            return Mathf.Clamp(_aimHeightBiasDeg, -maxHighDeg, maxLowDeg);
        }

        private static float RayDistanceToSegment(Vector3 rayOrigin, Vector3 rayDir, Vector3 segA, Vector3 segB)
        {
            Vector3 v = segB - segA;
            float a = rayDir.sqrMagnitude;
            float c = v.sqrMagnitude;
            Vector3 w = rayOrigin - segA;
            if (a < 1e-6f)
                return c < 1e-6f ? w.magnitude : Vector3.Distance(rayOrigin, segA + v * Mathf.Clamp01(Vector3.Dot(w, v) / c));
            if (c < 1e-6f)
                return Vector3.Distance(rayOrigin + rayDir * Mathf.Max(0f, -Vector3.Dot(rayDir, w) / a), segA);

            float b = Vector3.Dot(rayDir, v);
            float d = Vector3.Dot(rayDir, w);
            float e = Vector3.Dot(v, w);
            float denom = a * c - b * b;
            if (denom > 1e-6f)
            {
                float t = (b * e - c * d) / denom;
                float s = (a * e - b * d) / denom;
                if (t >= 0f && s >= 0f && s <= 1f)
                    return (w + rayDir * t - v * s).magnitude;
            }
            float d0 = (w - v * Mathf.Clamp01(e / c)).sqrMagnitude;
            float d1 = (w + rayDir * Mathf.Max(0f, -d / a)).sqrMagnitude;
            float d2 = (w + rayDir * Mathf.Max(0f, (b - d) / a) - v).sqrMagnitude;
            return Mathf.Sqrt(Mathf.Min(d0, Mathf.Min(d1, d2)));
        }

        private HumanBehaviorProfile ActiveFitProfile(bool dumb)
        {
            bool humanArchetype = Archetype == BotArchetype.HumanLike || Archetype == BotArchetype.HumanFitted;
            if (dumb || !humanArchetype || !useHumanFitProfile) return null;
            if (useInspectorFitOverride && inspectorFitProfile != null) return inspectorFitProfile;
            return HumanBehaviorProfileLoader.Current;
        }
        private float FitSkillFor(HumanBehaviorProfile fit, int tierIndex) => fit != null ? fit.TierSkill(tierIndex) : 1f;

        private void RefreshAdaptiveProfile(float now)
        {
            _isAdaptiveMode = AdaptiveOverride ?? (LR2Settings.BotDifficulty == 4);
            if (!_isAdaptiveMode) return;
            if (_runtimeAdaptiveDiff == null)
            {
                _runtimeAdaptiveDiff = ScriptableObject.CreateInstance<BotDifficulty>();
                _runtimeAdaptiveDiff.hideFlags = HideFlags.HideAndDontSave;
            }
            if (now >= _nextAdaptiveRefresh)
            {
                _nextAdaptiveRefresh = now + 0.75f;
                AdaptiveDifficultyTracker.FillAdaptiveProfile(_runtimeAdaptiveDiff, difficulty);
            }
        }

        private void OnDestroy()
        {
            if (_runtimeAdaptiveDiff != null) Destroy(_runtimeAdaptiveDiff);
        }

        private void OnEnable()
        {
            _lastSteer = Vector3.zero;
            _stuckTimer = 0f;
            _slideFrame = false;
            if (Soldier != null) Soldier.InputSource = this;
            Perception ??= new BotPerception(this);
            Brain ??= new TacticalBotBrain();
            Brain.Initialize(this);
            EnsureHealthSubscription();
            if (Soldier != null) Soldier.Respawned += OnRespawned;
        }

        private void OnDisable()
        {
            if (Soldier != null) Soldier.Respawned -= OnRespawned;
            Perception?.Dispose();
            Perception = null;
            if (_subscribedGun != null) _subscribedGun.Fired -= OnGunFired;
            _subscribedGun = null;
            if (_subscribedHealth != null)
            {
                _subscribedHealth.ArmorBroken -= OnArmorBroken;
                _subscribedHealth.ArmorRestored -= OnArmorRestored;
            }
            _subscribedHealth = null;
            _resupplyCrate = null;
        }

        private void OnRespawned(SoldierController s)
        {
            Perception?.Clear();
            Brain?.Reset();
            _intent = default;
            _armorBroken = s != null && s.Health != null && s.Health.HasArmor && s.Health.Armor <= 0.001f;
            _resupplyCrate = null;
            _resupplyDestination = Vector3.zero;
            _nextCrateScanAt = 0f;
            _lastTarget = null;
            _perceivedTargetVel = Vector3.zero;
            _wasVisible = false;
            _aimYaw = s.Yaw;
            _aimPitch = 0f;
            _yawVel = _pitchVel = 0f;
            _flickActive = false;
            _nextFlickAllowedAt = 0f;
            _sprayHeat = 0f;
            _combatStress = 0f;
            _lastSteer = Vector3.zero;
            _stuckTimer = 0f;
            _slideUsed = false;
            _slideFrame = false;
            _stillHoldUntil = _nextStillCheckAt = 0f;
            _nextTrackSampleAt = 0f;
            _hasTrackSample = false;
            _trackYawRate = _trackPitchRate = 0f;
            _nextImpulseAt = _impulseUntil = 0f;
            _impulseVel = Vector2.zero;
            _onTargetEnteredAt = -1f;
            _triggerDelayUntil = 0f;
            _onTargetPreFire = false;
            _burstStopRolled = _stopToShootThisBurst = false;
            _burstAdsRolled = _burstWantsAds = false;
            _idleAdsRolled = _idleAdsActive = false;
            _idleAdsRollAt = 0f;
            _lastOwnShotAt = _lastShotFiredAt = -999f;
            _postBurstReloadReadyAt = _postBurstReloadRolledForShotAt = -999f;
            _postBurstReloadAllowVisible = false;
            _lastHandledDamageTime = -999f;
            _hurtCrouchUntil = _dutyCrouchUntil = _nextDutyCrouchRollAt = 0f;
            _nextNoCombatSprintRollAt = 0f;
            _noCombatSprintActive = false;
            _nextJumpAllowedAt = Time.time + Random.Range(10f, 30f);
            _correctiveSubmoveLimit = 10.5f;
            InitHumanTraits();
            _goalHistoryCount = 0;
            _goalHistoryHead = 0;
            _hasRecordedGoal = false;
            _debugHasLookPoint = false;
            _debugAimErrorDeg = 0f;
            _debugFiringInput = _debugAdsInput = _debugSprintInput = false;
            _debugWasReloading = false;
            _debugReloadStart = -1f;
            if (Agent != null && Agent.isActiveAndEnabled)
            {
                if (NavMesh.SamplePosition(transform.position, out var hit, 3f, NavMesh.AllAreas)) Agent.Warp(hit.position);
                if (Agent.isOnNavMesh) Agent.ResetPath();
            }
        }

        // ------------------------------------------------------------------ public API
        public void SetSquadLeader(Combatant leader) => _leader = leader;

        public void IssueDirective(BotDirective directive)
        {
            Blackboard.directive = directive;
            Blackboard.hasDirective = directive.order != BotOrder.None;
            Blackboard.directiveUntil = directive.duration > 0f ? Time.time + directive.duration : float.MaxValue;
            _microIdx = 0;
            _microStepUntil = 0f;
            _microStepActionFired = false;
            _nextThink = 0f;
        }

        private bool TryGetActiveMicroStep(float now, out BotMicroAction step)
        {
            step = default;
            var queue = Blackboard.directive.microQueue;
            if (!Blackboard.hasDirective || now >= Blackboard.directiveUntil || queue == null || queue.Length == 0)
                return false;
            if (_microIdx >= queue.Length) return false;
            if (_microStepUntil <= 0f)
            {
                _microStepUntil = now + Mathf.Max(0.4f, queue[_microIdx].duration);
                _microStepActionFired = false;
            }
            while (now >= _microStepUntil)
            {
                _microIdx++;
                if (_microIdx >= queue.Length) return false;
                _microStepUntil = now + Mathf.Max(0.4f, queue[_microIdx].duration);
                _microStepActionFired = false;
            }
            step = queue[_microIdx];
            return step.kind != BotMicroActionKind.None;
        }

        public string DescribeState()
        {
            var bb = Blackboard;
            string target = bb.target != null ? $"{bb.target.DisplayName} ({(bb.targetVisible ? "visible" : $"lost {bb.TimeSinceSeen:0.0}s")}, {bb.targetDistance:0}m)" : "none";
            return $"{(Combatant != null ? Combatant.DisplayName : name)} | goal {_intent.goal} | hp {bb.health01 * 100f:0} | ammo {bb.ammoInMagazine} | target {target}" +
                   (bb.hasDirective ? $" | order {bb.directive.order}" : "");
        }

        // ------------------------------------------------------------------ ISoldierInputSource
        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            input.ClearAll();
            if (soldier.IsDead || !soldier.ControlsEnabled || Perception == null)
            {
                _lastSteer = Vector3.zero;
                _slideFrame = false;
                return;
            }

            float dt = Time.deltaTime;
            float now = Time.time;
            RefreshAdaptiveProfile(now);
            EnsureGunSubscription();
            EnsureHealthSubscription();
            Perception.Tick(dt);
            UpdateBlackboard(now);
            PollDirective(now);

            // Abort resupply immediately on the same frame if combat resumes or the targeted crate goes on cooldown.
            if (_intent.goal == BotGoal.Resupply &&
                (Blackboard.targetVisible || Blackboard.underFire || Blackboard.recentlyDamaged ||
                 _resupplyCrate == null || !_resupplyCrate.isActiveAndEnabled || !_resupplyCrate.IsReady ||
                 (!Blackboard.armorBroken && !Blackboard.lowAmmo)))
            {
                _resupplyCrate = null;
                _nextThink = 0f;
            }

            if (now >= _nextThink)
            {
                _intent = Brain.Think(Blackboard, now - _lastThink);
                TryApplyDisengagedResupplyGoal(ref _intent, now);
                RecordGoalTransition(now);
                _lastThink = now;
                _nextThink = now + thinkInterval * Random.Range(0.85f, 1.15f);
            }
            bool reloadingNow = Soldier.IsReloading;
            if (reloadingNow && !_debugWasReloading) _debugReloadStart = now;
            else if (!reloadingNow) _debugReloadStart = -1f;
            _debugWasReloading = reloadingNow;

            _slideFrame = false;
            Vector3 worldMove = UpdateNavigation(now, dt);
            UpdateAim(ref input, worldMove, now, dt);
            UpdateCombatInputs(ref input, ref worldMove, now);

            Vector3 fwd = transform.forward, right = transform.right;
            input.move = Vector2.ClampMagnitude(new Vector2(Vector3.Dot(worldMove, right), Vector3.Dot(worldMove, fwd)), 1f);
            var fitMove = ActiveFitProfile(Archetype == BotArchetype.DumbRobotic);
            if (fitMove != null && fitMove.quantizeWasdInput)
            {
                float mag = input.move.magnitude;
                if (mag > 0.25f)
                {
                    float ang = Mathf.Atan2(input.move.y, input.move.x);
                    float snap = Mathf.Round(ang / (Mathf.PI * 0.25f)) * (Mathf.PI * 0.25f);
                    input.move = new Vector2(Mathf.Cos(snap), Mathf.Sin(snap));
                }
                else
                {
                    input.move = Vector2.zero;
                }
            }
            bool threatClose = (Blackboard.target != null && Blackboard.targetDistance < 16f) ||
                               (Blackboard.hasNoise && now - Blackboard.noiseTime < 3f && Vector3.Distance(transform.position, Blackboard.noisePosition) < 16f);
            bool microSprint = TryGetActiveMicroStep(now, out var sprintStep) && sprintStep.kind == BotMicroActionKind.SprintTo;
            bool noCombatSprintAllowed = _intent.allowSprint;
            if (fitMove != null)
            {
                if (now >= _nextNoCombatSprintRollAt)
                {
                    _nextNoCombatSprintRollAt = now + Random.Range(0.9f, 2.2f);
                    _noCombatSprintActive = Random.value < Mathf.Clamp01(fitMove.sprintShareNoCombat);
                }
                noCombatSprintAllowed = _noCombatSprintActive;
            }
            input.sprint = _slideFrame || ((noCombatSprintAllowed || microSprint) && !Blackboard.targetVisible && !threatClose && input.move.y > 0.70f && Mathf.Abs(input.move.x) < 0.75f);
            if (fitMove != null && fitMove.jumpRatePerMin > 0f && now >= _nextJumpAllowedAt && !input.crouch && !input.prone && Soldier.Movement != null && Soldier.Movement.IsGrounded)
            {
                float meanGap = 60f / Mathf.Max(0.2f, fitMove.jumpRatePerMin);
                _nextJumpAllowedAt = now + Random.Range(0.45f, 1.55f) * meanGap;
                if (input.move.sqrMagnitude > 0.25f && (!Blackboard.targetVisible || Random.value < 0.36f))
                    input.jump = true;
            }
            _debugFiringInput = input.fire;
            _debugAdsInput = input.aim;
            _debugSprintInput = input.sprint;
            UpdateStuck(ref input, now, dt);
        }

        // ------------------------------------------------------------------ blackboard / directives
        private void UpdateBlackboard(float now)
        {
            var bb = Blackboard;
            var gun = Soldier.ActiveFirearm;
            var health = Soldier.Health;
            bb.time = now;
            bb.position = transform.position;
            bb.yaw = Soldier.Yaw;
            bb.difficulty = ActiveDifficulty;
            bb.health01 = health != null ? health.Normalized : 1f;
            bool hasArmor = health != null && health.HasArmor;
            if (hasArmor && health.Armor > 0.001f) _armorBroken = false;
            else if (hasArmor && health.Armor <= 0.001f) _armorBroken = true;
            bb.hasArmor = hasArmor;
            bb.armor01 = health != null ? health.ArmorNormalized : 0f;
            bb.armorBroken = hasArmor && _armorBroken;
            bb.ammoInMagazine = gun != null ? gun.AmmoInMagazine : 0;
            bb.ammo01 = gun != null ? (float)gun.AmmoInMagazine / Mathf.Max(1, gun.MagazineSize) : 0f;
            bb.reserveAmmo = gun != null ? gun.ReserveAmmo : 0;
            int lowAmmoCutoff = gun != null ? Mathf.Max(12, gun.MagazineSize) : 0;
            int maxCarry = gun != null && gun.Definition != null ? gun.MagazineSize + gun.Definition.startingReserve : 0;
            bb.lowAmmo = gun != null && gun.ReserveAmmo <= lowAmmoCutoff && (gun.AmmoInMagazine + gun.ReserveAmmo < maxCarry);
            bb.isReloading = gun != null && gun.IsReloading;
            bb.effectiveRange = gun != null && gun.Definition != null ? gun.Definition.effectiveRange : 30f;
            bb.lastDamageTime = health != null ? health.LastDamageTime : -999f;
            bb.recentlyDamaged = now - bb.lastDamageTime < 1.5f;
            bb.lastDamageDirection = Perception.LastDamageDirection;
            bb.underFire = bb.recentlyDamaged || now - Perception.LastNearMissTime < 1.2f;
            bb.knownEnemies = Perception.KnownEnemyCount;
            bb.squadLeader = _leader;

            var best = Perception.BestThreat;
            if (best != null && best.combatant != null)
            {
                bb.target = best.combatant;
                bb.targetVisible = best.visible;
                bb.targetLastKnown = best.visible ? best.combatant.Position : best.lastKnownPosition;
                bb.targetLastSeenTime = best.visible ? now : best.LastInfoTime;
                bb.targetDistance = Vector3.Distance(transform.position, bb.targetLastKnown);
            }
            else
            {
                bb.target = null;
                bb.targetVisible = false;
            }

            bb.hasNoise = Perception.HasNoise;
            bb.noisePosition = Perception.NoisePosition;
            bb.noiseTime = Perception.NoiseTime;
            if (bb.hasDirective && now > bb.directiveUntil) bb.hasDirective = false;
        }

        private void PollDirective(float now)
        {
            if (directiveProvider == null || now < _nextDirectivePoll) return;
            _nextDirectivePoll = now + directivePollInterval;
            if (directiveProvider is IBotDirectiveProvider provider && provider.TryGetDirective(this, Blackboard, out var d))
                IssueDirective(d);
        }

        // ------------------------------------------------------------------ navigation
        private Vector3 UpdateNavigation(float now, float dt)
        {
            if (Agent == null || !Agent.isActiveAndEnabled) return Vector3.zero;

            if (!Agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out var hit, 6f, NavMesh.AllAreas))
                {
                    Vector3 toNav = hit.position - transform.position;
                    float vertDist = Mathf.Abs(toNav.y);
                    toNav.y = 0f;
                    if (Soldier.Movement.IsGrounded && toNav.magnitude < 0.35f && vertDist < 2.2f)
                    {
                        Agent.Warp(hit.position);
                        _lastSteer = Vector3.zero;
                        return Vector3.zero;
                    }
                    _lastSteer = toNav.sqrMagnitude > 0.001f ? toNav.normalized : Vector3.zero;
                    return _lastSteer;
                }
                _lastSteer = Vector3.zero;
                return Vector3.zero;
            }

            Agent.nextPosition = transform.position;
            if ((Agent.nextPosition - transform.position).sqrMagnitude > 1f) Agent.Warp(transform.position);

            bool hasDest = _intent.hasDestination;
            Vector3 navDest = _intent.destination;
            if (TryGetActiveMicroStep(now, out var mStep))
            {
                if (mStep.kind == BotMicroActionKind.SprintTo) { hasDest = true; navDest = mStep.targetPos; }
                else if (mStep.kind == BotMicroActionKind.HoldAngle || mStep.kind == BotMicroActionKind.ProneAmbush)
                {
                    if (Agent.hasPath) Agent.ResetPath();
                    _lastSteer = Vector3.zero;
                    return Vector3.zero;
                }
            }

            if (!hasDest)
            {
                if (Agent.hasPath) Agent.ResetPath();
                _lastSteer = Vector3.zero;
                return Vector3.zero;
            }

            if ((navDest - _lastDestination).sqrMagnitude > 1f || now >= _nextRepath)
            {
                _lastDestination = navDest;
                _nextRepath = now + 0.6f;
                if (NavMesh.SamplePosition(navDest, out var dest, 3f, NavMesh.AllAreas))
                    Agent.SetDestination(dest.position);
            }

            if (Agent.isOnOffMeshLink)
            {
                var link = Agent.currentOffMeshLinkData;
                Vector3 toEnd = link.endPos - transform.position;
                toEnd.y = 0f;
                if (toEnd.magnitude < 0.6f) Agent.CompleteOffMeshLink();
                _lastSteer = toEnd.sqrMagnitude > 0.001f ? toEnd.normalized : Vector3.zero;
                return _lastSteer;
            }

            if (Agent.pathPending) return _lastSteer;
            if (!Agent.hasPath || Agent.remainingDistance <= Mathf.Max(Agent.stoppingDistance, 0.6f))
            {
                _lastSteer = Vector3.zero;
                return Vector3.zero;
            }
            Vector3 steer = Agent.steeringTarget - transform.position;
            steer.y = 0f;
            _lastSteer = steer.sqrMagnitude > 0.001f ? steer.normalized : Vector3.zero;
            return _lastSteer;
        }

        private void UpdateStuck(ref SoldierInput input, float now, float dt)
        {
            bool wantsMove = input.move.sqrMagnitude > 0.25f;
            Vector3 vel = Soldier.Movement != null ? Soldier.Movement.Velocity : Vector3.zero;
            vel.y = 0f;
            float speed = vel.magnitude;
            if (wantsMove && speed < 0.4f && Soldier.Movement.IsGrounded) _stuckTimer += dt;
            else _stuckTimer = Mathf.Max(0f, _stuckTimer - dt * 2f);

            if (_stuckTimer > 1.1f && _stuckTimer < 1.2f) input.jump = true; // hop / mantle over the obstacle
            if (_stuckTimer > 2.4f)
            {
                _stuckTimer = 0f;
                _nextRepath = 0f;
                if (Agent != null && Agent.isOnNavMesh) Agent.ResetPath();
            }
        }

        private float HumanProfileFitted(float u, float a, float b)
        {
            if (Mathf.Approximately(a, HumanBetaA) && Mathf.Approximately(b, HumanBetaB)) return HumanProfile(u);
            if (_fittedCdf == null || !Mathf.Approximately(a, _fittedCdfA) || !Mathf.Approximately(b, _fittedCdfB))
            {
                _fittedCdfA = a; _fittedCdfB = b;
                const int n = 128;
                var c = new float[n + 1];
                float acc = 0f;
                for (int i = 1; i <= n; i++)
                {
                    float x = (i - 0.5f) / n;
                    acc += Mathf.Pow(x, Mathf.Max(1.05f, a) - 1f) * Mathf.Pow(1f - x, Mathf.Max(1.05f, b) - 1f);
                    c[i] = acc;
                }
                if (acc > 1e-6f) for (int i = 1; i <= n; i++) c[i] /= acc;
                _fittedCdf = c;
            }
            float f = Mathf.Clamp01(u) * (_fittedCdf.Length - 1);
            int k = Mathf.Min((int)f, _fittedCdf.Length - 2);
            return Mathf.Lerp(_fittedCdf[k], _fittedCdf[k + 1], f - k);
        }

        private void UpdateAimDumb(ref SoldierInput input, Vector3 worldMove, float now, float dt)
        {
            var bb = Blackboard;
            var d = ActiveDifficulty;
            Vector3 eye = Soldier.AimOrigin;
            Combatant target = _intent.target != null ? _intent.target : bb.target;
            bool engaging = _intent.goal == BotGoal.Engage || (bb.targetVisible && target != null && _intent.allowFire);
            int tier = Mathf.Clamp(TierIndex, 0, SkillTierCount - 1);

            // Fixed constant reaction timer (no peripheral eccentricity curve, no 125ms velocity lead)
            if (bb.targetVisible && target != null)
            {
                if (target != _lastTarget || (!_wasVisible && now - _lostSightTime > 1.5f))
                {
                    _reactionReadyAt = now + DumbFixedReactionSecByTier[tier];
                    _useHead = d != null && Random.value < d.headshotChance;
                    _lastTarget = target;
                    _dumbNextErrorAt = 0f;
                }
            }
            if (_wasVisible && !bb.targetVisible) _lostSightTime = now;
            _wasVisible = bb.targetVisible;

            Vector3 lookPoint;
            bool hasLook = true;
            if (engaging && target != null && bb.targetVisible)
                lookPoint = _useHead ? target.HeadPosition : target.ChestPosition;
            else if (_intent.hasLookPoint)
                lookPoint = new Vector3(_intent.lookPoint.x, eye.y - 0.1f, _intent.lookPoint.z);
            else if (Agent != null && Agent.hasPath && Agent.path != null && Agent.path.corners != null && Agent.path.corners.Length >= 2)
                lookPoint = new Vector3(Agent.path.corners[1].x, eye.y - 0.1f, Agent.path.corners[1].z);
            else if (worldMove.sqrMagnitude > 0.01f)
                lookPoint = eye + worldMove * 6f;
            else
            {
                lookPoint = eye + transform.forward * 6f;
                hasLook = false;
            }

            Vector2 desired = LR2Math.DirectionToYawPitch(lookPoint - eye);
            if (!hasLook) desired.y = 0f;

            // Rigid discrete cone jump every 0.62s calibrated per difficulty tier (no Perlin tremor, no wrist bow, no bell curve)
            if (now >= _dumbNextErrorAt)
            {
                _dumbNextErrorAt = now + 0.62f;
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Random.value) * DumbAimConeDegByTier[tier];
                _dumbErr = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
            }
            if (engaging && bb.targetVisible) desired += _dumbErr;

            float maxStep = DumbSlewDegPerSecByTier[tier] * dt;
            float dy = Mathf.Clamp(Mathf.DeltaAngle(Soldier.Yaw, desired.x), -maxStep, maxStep);
            float dp = Mathf.Clamp(desired.y - Soldier.Pitch, -maxStep, maxStep);
            _aimYaw = Soldier.Yaw;
            _aimPitch = Soldier.Pitch;
            _flickActive = false;
            _debugLookPoint = lookPoint;
            _debugHasLookPoint = hasLook;
            _debugAimTargetPoint = lookPoint;
            _debugAimErrorDeg = Vector3.Angle(Soldier.AimDirection, lookPoint - eye);
            input.absoluteLook = false;
            input.look = new Vector2(dy, dp);
        }

        // ------------------------------------------------------------------ aim (human mouse deltas + open-loop recoil + still hands)
        private void UpdateAim(ref SoldierInput input, Vector3 worldMove, float now, float dt)
        {
            if (Archetype == BotArchetype.DumbRobotic)
            {
                UpdateAimDumb(ref input, worldMove, now, dt);
                return;
            }

            var bb = Blackboard;
            var d = ActiveDifficulty;
            HumanBehaviorProfile fit = ActiveFitProfile(false);
            int tierIndex = Mathf.Clamp(TierIndex, 0, SkillTierCount - 1);
            float fitSkill = FitSkillFor(fit, tierIndex);

            Vector3 eye = Soldier.AimOrigin;
            Combatant target = _intent.target != null ? _intent.target : bb.target;
            bool engaging = _intent.goal == BotGoal.Engage || (bb.targetVisible && target != null && _intent.allowFire);

            // Decay burst fatigue and combat stress smoothly; rise when firing or under incoming bullets
            _sprayHeat = Mathf.MoveTowards(_sprayHeat, 0f, dt * 0.95f);
            float stressTarget = bb.recentlyDamaged ? 1f : (bb.underFire ? 0.65f : 0f);
            _combatStress = Mathf.MoveTowards(_combatStress, stressTarget, dt * (stressTarget > _combatStress ? 5.0f : 0.7f));

            // B183 E1/E2: visuomotor reaction latency (enforced >= 0.15s floor across HumanLike / LLM / HumanFitted) & 200ms target velocity lag
            float velLag = fit != null ? Mathf.Max(0.05f, fit.trackingLagSec) : 0.125f;
            if (bb.targetVisible && target != null)
            {
                if (target != _lastTarget || (!_wasVisible && now - _lostSightTime > 0.5f))
                {
                    float floorSec = fit != null ? fit.reactionFloorSec : 0.15f;
                    float baseReact = fit != null
                        ? Mathf.Clamp(Mathf.Exp(fit.reactMu + fit.reactSigma * Gauss()), floorSec, 0.95f)
                        : (d != null ? d.RandomReaction() : 0.4f);
                    float eccDeg = Vector3.Angle(Soldier.AimDirection, (target.ChestPosition - eye));
                    float eccFactor = Mathf.Lerp(0.85f, 1.28f, Mathf.Clamp01(eccDeg / 115f));
                    _reactionReadyAt = now + Mathf.Max(floorSec, baseReact * eccFactor);
                    _aimError = d != null ? d.initialAimError : 4f;
                    float hsProb = fit != null ? fit.headshotProb : (d != null ? d.headshotChance : 0.08f);
                    _useHead = Random.value < hsProb;
                    _flickActive = false;
                    _correctiveSubmoveLimit = 10.5f;
                    _hasTrackSample = false;
                    _nextTrackSampleAt = now;
                    _onTargetEnteredAt = -1f;
                    _triggerDelayUntil = 0f;
                    _onTargetPreFire = Random.value < (fit != null ? fit.preFireRate : 0.27f);
                    if (target != _lastTarget) _perceivedTargetVel = Vector3.zero;
                }
                _perceivedTargetVel = Vector3.Lerp(_perceivedTargetVel, target.Velocity, dt / (velLag + dt));
                _lastTarget = target;
            }
            else
            {
                _perceivedTargetVel = Vector3.Lerp(_perceivedTargetVel, Vector3.zero, dt / (velLag + dt));
                _hasTrackSample = false;
                _trackYawRate = _trackPitchRate = 0f;
                _onTargetEnteredAt = -1f;
            }
            if (_wasVisible && !bb.targetVisible) _lostSightTime = now;
            _wasVisible = bb.targetVisible;

            Vector3 lookPoint;
            bool hasLook = true;
            if (engaging && target != null && bb.targetVisible)
            {
                Vector3 aimPoint = _useHead ? target.HeadPosition : target.ChestPosition;
                aimPoint += _perceivedTargetVel * 0.055f; // human lagged velocity lead (trailing-edge misses on counter-strafe)
                lookPoint = aimPoint;
            }
            else if (_intent.hasLookPoint)
            {
                lookPoint = _intent.lookPoint;
                Vector3 flat = lookPoint - eye;
                flat.y = 0f;
                float horiz = flat.magnitude;
                if (!engaging && horiz < 3f)
                {
                    if (now >= _nextGlanceAt)
                    {
                        _nextGlanceAt = now + 0.45f + HumanPause();
                        _glanceOffsetYaw = NextScanOffset(78f);
                    }
                    Vector3 dir = horiz > 0.3f ? flat / horiz : transform.forward;
                    dir = Quaternion.AngleAxis(_glanceOffsetYaw, Vector3.up) * dir;
                    lookPoint = eye + dir * 8f;
                    lookPoint.y = eye.y - 0.12f;
                }
                else if (!engaging)
                {
                    float rise = Mathf.Min(horiz * 0.18f, 1.0f);
                    float drop = Mathf.Min(horiz * 0.45f, 2.8f);
                    lookPoint.y = Mathf.Clamp(lookPoint.y, eye.y - drop, eye.y + rise);
                }
            }
            else if (Agent != null && Agent.hasPath && Agent.path != null && Agent.path.corners != null && Agent.path.corners.Length >= 2)
            {
                if (now >= _nextGlanceAt)
                {
                    _nextGlanceAt = now + 0.6f + HumanPause(0.5f);
                    _glanceOffsetYaw = Random.value < 0.55f ? Mathf.Clamp(Gauss() * 16f, -32f, 32f) : 0f;
                }
                Vector3 corner = Agent.path.corners[1];
                Vector3 lookDir = corner - eye;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude < 0.25f && worldMove.sqrMagnitude > 0.01f) lookDir = worldMove;
                if (lookDir.sqrMagnitude > 0.01f)
                    lookDir = Quaternion.AngleAxis(_glanceOffsetYaw, Vector3.up) * lookDir.normalized;
                else
                    lookDir = transform.forward;
                lookPoint = eye + lookDir * 8f;
                lookPoint.y = eye.y - 0.12f;
            }
            else if (worldMove.sqrMagnitude > 0.01f)
            {
                lookPoint = eye + worldMove * 6f;
                lookPoint.y = eye.y - 0.10f;
            }
            else
            {
                lookPoint = eye + Soldier.AimDirection * 6f;
                hasLook = false;
            }

            Vector2 desired = LR2Math.DirectionToYawPitch(lookPoint - eye);
            if (fit != null)
            {
                if (engaging && target != null && bb.targetVisible && !_useHead)
                {
                    desired.y = Mathf.Clamp(desired.y + AppliedAimHeightBiasDeg(bb.targetDistance), -80f, 80f);
                }
                else if (!engaging)
                {
                    // B183 P2.7: natural downward pitch ~3.5 deg with ~4 deg terrain/attention wander instead of dead-flat horizon lock
                    float pitchWander = (Mathf.PerlinNoise(now * 0.42f, _noiseSeed + 17f) - 0.5f) * 2f * fit.offCombatPitchSdDeg;
                    float targetDown = Mathf.Clamp(_offCombatPitchBiasDeg + pitchWander, -4f, 16f);
                    desired.y = hasLook ? Mathf.Clamp(desired.y + targetDown * 0.55f, -45f, 45f) : targetDown;
                }
            }
            else if (!hasLook)
            {
                desired.y = Mathf.Lerp(Soldier.Pitch, 0f, 0.05f);
            }

            // Dynamic human accuracy & intermittent error modulation
            if (d != null)
            {
                var gun = Soldier.ActiveFirearm;
                float gunSpread = gun != null ? gun.CurrentSpread : 0.8f;
                float settle = d.settledAimError + _sprayHeat * 1.35f + Mathf.Max(0f, gunSpread - 0.8f) * 0.45f;
                if (target != null)
                {
                    Vector3 lateral = Vector3.ProjectOnPlane(_perceivedTargetVel, (lookPoint - eye).normalized);
                    float angRateScale = 1f + Mathf.Clamp(lateral.magnitude / Mathf.Max(4f, bb.targetDistance), 0f, 1.5f);
                    settle += Mathf.Clamp(lateral.magnitude * 0.28f * angRateScale, 0f, 2.8f) * (1f - 0.45f * d.composure);
                }
                settle += _combatStress * 1.15f * (1f - d.composure);
                if (Soldier.Movement != null && Soldier.Movement.Speed > 2f) settle += 0.45f * (1f - 0.5f * d.composure);
                if (Soldier.IsCrouching || Soldier.IsAiming) settle *= 0.80f;
                _aimError = Mathf.MoveTowards(_aimError, settle, d.errorDecay * dt);

                _sdnPhase += dt * (7.5f + _combatStress * 4f);
                if (fit == null)
                {
                    float swayFreq = 1.65f + _combatStress * 1.4f + _sprayHeat * 0.9f;
                    float t = now * swayFreq;
                    desired.x += (Mathf.PerlinNoise(t, _noiseSeed) - 0.5f) * 2f * _aimError * 1.15f;
                    desired.y += (Mathf.PerlinNoise(_noiseSeed, t * 1.13f) - 0.5f) * 2f * _aimError * 0.74f;
                    if (_sprayHeat > 0.25f)
                        desired.x += Mathf.Sin(_sdnPhase * 2.2f + _noiseSeed) * 0.65f * (_sprayHeat - 0.25f);
                }
            }
            else
            {
                _sdnPhase += dt * (7.5f + _combatStress * 4f);
            }

            // Human biomechanical aiming (pure input.look mouse deltas, NEVER absoluteLook teleport):
            _aimYaw = Soldier.Yaw;
            _aimPitch = Soldier.Pitch;
            float w = d != null ? d.aimSpeed : 6f;
            float instYawErr = Mathf.DeltaAngle(_aimYaw, desired.x);
            float instPitchErr = desired.y - _aimPitch;
            float angularDist = Mathf.Sqrt(instYawErr * instYawErr + instPitchErr * instPitchErr);

            // Intermittent visuomotor sample with velocity extrapolation (P1.2: breaks r=0.93 robotic velocity lock without losing moving targets)
            Vector2 trackTarget = desired;
            if (fit != null && engaging && bb.targetVisible && !_flickActive)
            {
                if (!_hasTrackSample || angularDist > 8.5f || now >= _nextTrackSampleAt)
                {
                    _hasTrackSample = true;
                    Vector3 toTgt = lookPoint - eye;
                    float tDist = Mathf.Max(2f, toTgt.magnitude);
                    Vector3 tFwd = toTgt / tDist;
                    Vector3 tRight = Vector3.Cross(Vector3.up, tFwd);
                    tRight = tRight.sqrMagnitude > 1e-4f ? tRight.normalized : transform.right;
                    Vector3 tUp = Vector3.Cross(tFwd, tRight);

                    float metricYawDeg = Mathf.Atan2(TrackingLateralNoiseMetersByTier[tierIndex], tDist) * Mathf.Rad2Deg;
                    float metricPitchDeg = Mathf.Atan2(TrackingVerticalNoiseMetersByTier[tierIndex], tDist) * Mathf.Rad2Deg;
                    float ySd = Mathf.Clamp(Mathf.Max(metricYawDeg, TrackingYawNoiseFloorDegByTier[tierIndex]) +
                                             _aimError * TrackingYawNoiseErrorScaleByTier[tierIndex], 0.65f, 6.2f);
                    float pSd = Mathf.Clamp(Mathf.Max(metricPitchDeg, TrackingPitchNoiseFloorDegByTier[tierIndex]) +
                                             _aimError * TrackingPitchNoiseErrorScaleByTier[tierIndex], 0.38f, 3.6f);
                    float yOff = Gauss() * ySd;
                    float pOff = Gauss() * pSd;
                    _sampledTrackDesired = new Vector2(desired.x + yOff, Mathf.Clamp(desired.y + pOff, -82f, 82f));

                    float skill01 = Mathf.InverseLerp(0.72f, 1.15f, fitSkill);
                    float velMatch = Mathf.Lerp(0.65f, 0.60f, skill01);
                    float vRight = Vector3.Dot(_perceivedTargetVel, tRight) * velMatch;
                    float vUp = Vector3.Dot(_perceivedTargetVel, tUp) * velMatch;
                    _trackYawRate = Mathf.Clamp(Mathf.Atan2(vRight, tDist) * Mathf.Rad2Deg, -90f, 90f);
                    _trackPitchRate = Mathf.Clamp(-Mathf.Atan2(vUp, tDist) * Mathf.Rad2Deg, -45f, 45f);

                    float reaimGap = Random.Range(fit.trackingReaimMinSec, fit.trackingReaimMaxSec);
                    _nextTrackSampleAt = now + reaimGap;
                }
                else
                {
                    _sampledTrackDesired.x += _trackYawRate * dt;
                    _sampledTrackDesired.y = Mathf.Clamp(_sampledTrackDesired.y + _trackPitchRate * dt, -82f, 82f);
                }
                trackTarget = _sampledTrackDesired;
            }
            float rawYawErr = Mathf.DeltaAngle(_aimYaw, trackTarget.x);
            float rawPitchErr = trackTarget.y - _aimPitch;

            // Start a ballistic primary submovement when snapping onto a distant angle (refractory cooldown 110-165ms prevents robot jitter)
            float flickTriggerDeg = _flickCasual ? 10.5f : _correctiveSubmoveLimit;
            if (!_flickActive && angularDist > flickTriggerDeg && now >= _nextFlickAllowedAt)
            {
                _correctiveSubmoveLimit = 10.5f;
                float targetDist = target != null ? Mathf.Max(1.5f, bb.targetDistance) : 12f;
                float halfWidthDeg = Mathf.Atan2(_useHead ? 0.16f : 0.34f, targetDist) * Mathf.Rad2Deg;
                float id = Mathf.Log(1f + angularDist / Mathf.Max(0.4f, halfWidthDeg), 2f); // Fitts's ID = log2(D/W + 1)
                float skillScale = Mathf.Clamp(7.5f / Mathf.Max(2.5f, w), 0.62f, 1.55f);
                _flickCasual = !LegacyAim && !(engaging && bb.targetVisible && target != null); // looking around, not acquiring someone
                _flickDuration = _flickCasual ? HumanLookDuration(angularDist, w)
                                              : (fit != null
                                                  ? Mathf.Clamp((fit.fittsA + fit.fittsB * id) / fitSkill, 0.065f, 0.42f)
                                                  : Mathf.Clamp((0.065f + 0.042f * id) * skillScale, 0.085f, 0.38f));
                _flickStartTime = now;
                _flickStartYaw = _aimYaw;
                _flickStartPitch = _aimPitch;

                // Meyer (1988) / van Beers (2004) / Aim Lab anisotropic flick endpoint ellipse aligned to flick direction (ux, uy)
                float invDist = 1f / Mathf.Max(0.001f, angularDist);
                float ux = instYawErr * invDist;
                float uy = instPitchErr * invDist;
                float nx = -uy;
                float ny = ux;
                float composure = d != null ? d.composure : 0.25f;
                float alongCoef = fit != null ? fit.sigmaAlongFactor / fitSkill : 0.045f * skillScale;
                float sdnSigma = Mathf.Clamp(angularDist * (alongCoef + 0.040f * _combatStress * (1f - composure)), 0.45f, 7.5f);
                // B183 E1: primary movement undershoots noticeably (~10-20% left over) unless overshooting
                float muAlong = (fit != null ? Mathf.Lerp(-0.15f, -0.05f, _combatStress) : Mathf.Lerp(-0.075f, 0.035f, _combatStress)) * angularDist;
                float overBase = fit != null ? fit.overshootRate : (d != null ? d.overshootChance : 0.16f);
                float overChance = overBase * Mathf.Lerp(1f, 1.35f, _combatStress);
                _flickOvershoot = angularDist > 12f && Random.value < overChance;
                if (_flickOvershoot)
                {
                    muAlong = Random.Range(0.06f, 0.20f) * Mathf.Lerp(1f, 1.25f, _combatStress) * angularDist;
                    _statOvershoots++;
                }
                _flickPreFire = engaging && bb.targetVisible && target != null && (fit != null ? Random.value < fit.preFireRate : (d != null && Random.value < d.preFireChance));
                _statFlicks++;
                float perpRatio = fit != null ? fit.sigmaPerpRatio : 0.44f;
                float epsAlong = muAlong + ((Random.value + Random.value) - 1f) * sdnSigma;
                float epsPerp = ((Random.value + Random.value) - 1f) * (perpRatio * sdnSigma);
                float endErrYaw = (ux * epsAlong + nx * epsPerp) * 1.08f;
                float endErrPitch = (uy * epsAlong + ny * epsPerp) * 0.70f;
                _flickGoalYaw = _aimYaw + instYawErr + endErrYaw;
                _flickGoalPitch = Mathf.Clamp(_aimPitch + instPitchErr + endErrPitch, -82f, 82f);
                if (_flickCasual)
                {
                    float cover = Mathf.Clamp(0.92f + 0.09f * Gauss(), 0.75f, 1.02f);
                    _flickGoalYaw = _aimYaw + instYawErr * cover + nx * 0.02f * angularDist * Gauss();
                    _flickGoalPitch = Mathf.Clamp(_aimPitch + instPitchErr * cover + ny * 0.02f * angularDist * Gauss(), -82f, 82f);
                    _flickOvershoot = false;
                    _flickPreFire = false;
                }
                _flickCurve = LegacyAim ? 0f : Mathf.Min(2f, angularDist * Mathf.Min(Mathf.Abs(Gauss()) * (_flickCasual ? 0.1f : 0.05f), _flickCasual ? 0.25f : 0.12f))
                              * (Random.value < 0.5f ? -1f : 1f);
                _flickPerpYaw = nx;
                _flickPerpPitch = ny;
                _flickActive = true;
                _nextFlickAllowedAt = now + _flickDuration + Random.Range(0.11f, 0.165f);
            }

            float yawStepDeg, pitchStepDeg;
            float sprayWindow = Mathf.Max(0.22f, dt * 1.6f);
            if (_flickActive && _flickCasual && engaging && bb.targetVisible && target != null) { _flickActive = false; _nextFlickAllowedAt = now; }
            if (engaging) _lookHoldUntil = 0f;
            if (_flickActive)
            {
                float u = Mathf.Clamp01((now - _flickStartTime) / Mathf.Max(0.05f, _flickDuration));
                float s = LegacyAim ? u * u * u * (10f + u * (-15f + 6f * u))
                        : (fit != null ? HumanProfileFitted(u, fit.betaA, fit.betaB) : HumanProfile(u));
                float bow = _flickCurve * Mathf.Sin(Mathf.PI * s);
                float subYaw = Mathf.LerpAngle(_flickStartYaw, _flickGoalYaw, s) + _flickPerpYaw * bow;
                float subPitch = Mathf.Lerp(_flickStartPitch, _flickGoalPitch, s) + _flickPerpPitch * bow * 0.35f;
                yawStepDeg = Mathf.DeltaAngle(_aimYaw, subYaw);
                pitchStepDeg = subPitch - _aimPitch;

                _yawVel = yawStepDeg / Mathf.Max(0.001f, dt);
                _pitchVel = pitchStepDeg / Mathf.Max(0.001f, dt);

                _flickProgress = u;
                if (u >= 1f || (!_flickOvershoot && angularDist < 2.2f))
                {
                    _flickActive = false;
                    if (_flickCasual && Random.value < 0.78f) _lookHoldUntil = now + Random.Range(0.20f, 0.55f);
                    else if (!_flickCasual && fit != null && Mathf.Sqrt((_flickGoalYaw - _flickStartYaw) * (_flickGoalYaw - _flickStartYaw) + (_flickGoalPitch - _flickStartPitch) * (_flickGoalPitch - _flickStartPitch)) > 10f
                             && Random.value < fit.correctiveSubmoveRate)
                    {
                        // B183 E2: 13% chance of a quick corrective secondary saccade ~0.10-0.22s later
                        _correctiveSubmoveLimit = 3.2f;
                        _nextFlickAllowedAt = Mathf.Min(_nextFlickAllowedAt, now + Random.Range(0.10f, 0.22f));
                    }
                }
            }
            else if (fit != null)
            {
                // B183 P1.1 Still hands & P1.2 sparse Poisson impulses + >3Hz tremor + open-loop recoil
                float errMag = Mathf.Sqrt(rawYawErr * rawYawErr + rawPitchErr * rawPitchErr);
                bool activeSpray = _lastShotFiredAt > 0f && (now - _lastShotFiredAt) < sprayWindow;
                bool activeRecoilPull = activeSpray && now >= _recoilReactAt;
                float stillZone = engaging ? fit.stillDeadzoneDeg : fit.offCombatDeadzoneDeg;
                float holdHystMult = engaging ? 2.0f : 2.2f;

                if (now < _stillHoldUntil && !activeSpray && errMag < stillZone * holdHystMult)
                {
                    yawStepDeg = 0f;
                    pitchStepDeg = 0f;
                    _yawVel = 0f;
                    _pitchVel = 0f;
                }
                else if (!activeSpray && errMag <= stillZone && now >= _nextStillCheckAt)
                {
                    float dur = engaging
                        ? Mathf.Clamp(fit.stillHoldMedianSec * Mathf.Exp(fit.stillHoldSigma * Gauss()), 0.04f, 0.35f)
                        : Mathf.Clamp(fit.offCombatStillHoldMedianSec * Mathf.Exp(0.55f * Gauss()), 0.10f, 0.95f);
                    _stillHoldUntil = now + dur;
                    _nextStillCheckAt = _stillHoldUntil + (engaging ? Random.Range(0.02f, 0.08f) : Random.Range(0.05f, 0.16f));
                    yawStepDeg = 0f;
                    pitchStepDeg = 0f;
                    _yawVel = 0f;
                    _pitchVel = 0f;
                }
                else
                {
                    float zeta = engaging ? 0.84f : 1.0f;
                    float yawErr = rawYawErr;
                    float pitchErr = rawPitchErr;
                    if (activeSpray)
                    {
                        // Keep small per-shot recoil bounce open-loop, but let closed-loop pull recover if burst climbs past +1.2 deg
                        if (pitchErr > 0.1f)
                            pitchErr *= Mathf.Lerp(0.32f, 1f, Mathf.Clamp01((pitchErr - 1.2f) / 1.8f));
                        else if (pitchErr < -0.1f && pitchErr > -2.0f)
                            pitchErr *= 0.35f;
                    }

                    // Sparse Poisson corrective impulses (~5 Hz, 0.2-1 deg over 30-60 ms) replacing continuous low-freq sines
                    if (now >= _nextImpulseAt)
                    {
                        float gap = -Mathf.Log(Mathf.Max(0.02f, Random.value)) / Mathf.Max(1f, fit.holdImpulseRateHz);
                        _nextImpulseAt = now + Mathf.Clamp(gap, 0.07f, 0.55f);
                        float impDur = Random.Range(0.03f, 0.06f);
                        _impulseUntil = now + impDur;
                        float impScale = engaging ? (activeSpray ? 0.35f : 0.45f + _combatStress * 0.35f) : 0.25f;
                        _impulseVel = new Vector2(Gauss() * (0.45f * impScale) / impDur, Gauss() * (0.28f * impScale) / impDur);
                    }
                    // Broadband high-frequency (>3 Hz) micro-tremor on active movement (dt-scaled, 1.5:1 yaw:pitch anisotropy)
                    float dtTremor = Mathf.Sqrt(Mathf.Max(dt, 0.001f) / 0.0166667f);
                    float hfAmp = fit.holdTremorDeg * dtTremor;
                    float hfYaw = Gauss() * hfAmp * 1.5f;
                    float hfPitch = Gauss() * hfAmp;

                    if (now < _lookHoldUntil && !engaging)
                    {
                        yawStepDeg = 0f;
                        pitchStepDeg = 0f;
                        _yawVel = 0f;
                        _pitchVel = 0f;
                    }
                    else
                    {
                        float effW = engaging ? TrackingSpringFrequencyByTier[tierIndex] : w * 0.75f;
                        float cDt = Mathf.Min(dt, 0.10f);
                        float f = 1f + 2f * zeta * effW * cDt;
                        float oo = effW * effW;
                        float hoo = cDt * oo;
                        float hhoo = cDt * hoo;
                        float detInv = 1f / (f + hhoo);
                        yawStepDeg = (cDt * _yawVel + hhoo * yawErr) * detInv + hfYaw;
                        _yawVel = Mathf.Clamp((_yawVel + hoo * yawErr) * detInv, -900f, 900f);
                        pitchStepDeg = (cDt * _pitchVel + hhoo * pitchErr) * detInv + hfPitch;
                        _pitchVel = Mathf.Clamp((_pitchVel + hoo * pitchErr) * detInv, -600f, 600f);
                        if (now < _impulseUntil)
                        {
                            yawStepDeg += _impulseVel.x * dt;
                            pitchStepDeg += _impulseVel.y * dt;
                        }
                        if (activeRecoilPull)
                        {
                            float kickRate = ExpectedGunKickDegPerSec(Soldier.ActiveFirearm);
                            float openGain = Mathf.Clamp(Soldier.IsAiming ? fit.recoilCompGain : fit.recoilCompGainHip, 0.25f, 1.15f);
                            float wander = 0.85f + 0.30f * Mathf.PerlinNoise(now * 2.1f, _noiseSeed + 31f);
                            pitchStepDeg += openGain * kickRate * wander * dt;
                            float sprayWeaveYaw = (Mathf.PerlinNoise(now * 5.2f, _noiseSeed + 73f) - 0.5f) * 2f * 3.6f * dt;
                            yawStepDeg += sprayWeaveYaw;
                        }
                    }
                }
            }
            else
            {
                // Fallback pre-B183 continuous spring tracking when useHumanFitProfile is disabled in Inspector
                float zeta = engaging ? 0.80f : 1f;
                float yawErr = rawYawErr;
                float pitchErr = rawPitchErr;
                if (pitchErr > 0.2f && pitchErr < 4.0f && now < _recoilReactAt) pitchErr *= 0.45f;
                float cmdMag = Mathf.Sqrt(yawErr * yawErr + pitchErr * pitchErr);
                float sdnAmp = Mathf.Min(1.6f, cmdMag * 0.032f * (0.55f + _combatStress * 0.65f));
                yawErr += Mathf.Sin(_sdnPhase * 1.37f + _noiseSeed) * sdnAmp * 1.15f;
                pitchErr += Mathf.Cos(_sdnPhase * 1.71f + _noiseSeed) * sdnAmp * 0.74f;
                if (now < _lookHoldUntil && !engaging) { yawErr = 0f; pitchErr = 0f; _yawVel = 0f; _pitchVel = 0f; }
                float cDt = Mathf.Min(dt, 0.10f);
                float f = 1f + 2f * zeta * w * cDt;
                float oo = w * w;
                float hoo = cDt * oo;
                float hhoo = cDt * hoo;
                float detInv = 1f / (f + hhoo);
                yawStepDeg = (cDt * _yawVel + hhoo * yawErr) * detInv;
                _yawVel = Mathf.Clamp((_yawVel + hoo * yawErr) * detInv, -900f, 900f);
                pitchStepDeg = (cDt * _pitchVel + hhoo * pitchErr) * detInv;
                _pitchVel = Mathf.Clamp((_pitchVel + hoo * pitchErr) * detInv, -600f, 600f);
            }

            float maxStep = Soldier.maxBotTurnSpeed * dt;
            if (fit != null && !(_lastShotFiredAt > 0f && (now - _lastShotFiredAt) < sprayWindow && now >= _recoilReactAt)
                && Mathf.Abs(yawStepDeg) < 0.025f && Mathf.Abs(pitchStepDeg) < 0.025f)
            {
                // 800-DPI 1-count mouse sensor quantization suppresses sub-threshold floating jitter
                yawStepDeg = 0f;
                pitchStepDeg = 0f;
            }
            _debugLookPoint = lookPoint;
            _debugHasLookPoint = hasLook;
            _debugAimTargetPoint = lookPoint;
            _debugAimErrorDeg = Vector3.Angle(Soldier.AimDirection, lookPoint - eye);
            input.absoluteLook = false;
            input.look = new Vector2(
                Mathf.Clamp(yawStepDeg, -maxStep, maxStep),
                Mathf.Clamp(pitchStepDeg, -maxStep, maxStep));
        }

        private static float ExpectedGunKickDegPerSec(LR2Firearm gun)
        {
            if (gun == null) return 3.2f;
            Vector2 v = gun.PatternVerticalPerShot;
            float shotInterval = gun.Definition != null ? Mathf.Max(0.05f, gun.Definition.SecondsBetweenShots) : 0.095f;
            float patternKick = Mathf.Max(0.18f, (Mathf.Abs(v.x) + Mathf.Abs(v.y)) * 0.5f);
            return patternKick / shotInterval;
        }

        // ------------------------------------------------------------------ trigger, ADS, stance
        private void UpdateCombatInputs(ref SoldierInput input, ref Vector3 worldMove, float now)
        {
            var bb = Blackboard;
            var d = ActiveDifficulty;
            var gun = Soldier.ActiveFirearm;
            Combatant target = bb.target;
            float dist = bb.targetDistance;
            bool visible = bb.targetVisible && target != null;
            bool dumb = Archetype == BotArchetype.DumbRobotic;
            HumanBehaviorProfile fit = ActiveFitProfile(dumb);
            int tier = Mathf.Clamp(TierIndex, 0, SkillTierCount - 1);

            if (dumb)
            {
                if (gun != null && !gun.IsReloading)
                {
                    if (gun.AmmoInMagazine <= 0 && gun.ReserveAmmo <= 0 && gun.Definition != null)
                    {
                        gun.AddReserveAmmo(gun.Definition.startingReserve);
                        input.reload = true;
                    }
                    else if (gun.AmmoInMagazine <= 0 && gun.ReserveAmmo > 0) input.reload = true;
                    else if (!visible && bb.ammo01 < 0.35f && bb.TimeSinceSeen > 1.5f && gun.ReserveAmmo > 0) input.reload = true;
                }
                if (_intent.forceReload && gun != null && !gun.IsReloading && gun.AmmoInMagazine < gun.MagazineSize && gun.ReserveAmmo > 0)
                    input.reload = true;
                bool dFire = false;
                if (visible && _intent.allowFire && gun != null && !gun.IsReloading && now >= _reactionReadyAt)
                {
                    Vector3 toTgt = (target.ChestPosition - Soldier.AimOrigin);
                    if (Vector3.Angle(Soldier.AimDirection, toTgt) <= 4.2f && now >= _burstPauseUntil)
                    {
                        if (_burstShotsLeft <= 0)
                        {
                            _burstShotsLeft = DumbBurstSizeByTier[tier];
                        }
                        dFire = true;
                    }
                }
                input.fire = dFire;
                _strafeDir = 0f;
                input.aim = visible && dist > 12f;
                return;
            }

            // B183 P1.4: roll soft distance-gated ADS decision + just-in-time ADS lead once per burst/engagement
            if (visible && (!_burstAdsRolled || _burstShotsLeft <= 0 && now >= _burstPauseUntil))
            {
                if (!_burstAdsRolled)
                {
                    _burstAdsRolled = true;
                    if (fit != null)
                    {
                        float pAds = fit.adsCeiling / (1f + Mathf.Exp(-fit.adsSlopePerM * (dist - fit.adsRangeMeters)));
                        _burstWantsAds = _intent.forceAds || Random.value < pAds;
                        _adsLeadSec = Mathf.Clamp(fit.adsLeadMedianSec * Mathf.Exp(fit.adsLeadSigma * Gauss()), 0.06f, 0.35f);
                    }
                    else
                    {
                        _burstWantsAds = _intent.forceAds || dist > 9f;
                    }
                }
            }
            if (!visible)
            {
                _burstAdsRolled = false;
                _burstStopRolled = false;
            }

            bool fire = false;
            bool aimWithinBrakeCone = false;
            bool intentToShoot = visible && _intent.allowFire && gun != null && !gun.IsReloading;
            if (intentToShoot && now >= _reactionReadyAt)
            {
                Vector3 rawAimSpot = (fit != null && _useHead) ? target.HeadPosition : target.ChestPosition;
                Vector3 toTarget = rawAimSpot - Soldier.AimOrigin;
                Vector3 gatedTargetDir = toTarget;
                if (fit != null && !_useHead)
                {
                    Vector2 tgtYp = LR2Math.DirectionToYawPitch(toTarget);
                    tgtYp.y = Mathf.Clamp(tgtYp.y + AppliedAimHeightBiasDeg(dist), -80f, 80f);
                    gatedTargetDir = Quaternion.Euler(tgtYp.y, tgtYp.x, 0f) * Vector3.forward;
                }
                float angle = Vector3.Angle(Soldier.AimDirection, gatedTargetDir);
                float tolerance = Mathf.Max(d != null ? d.fireTolerance : 3.5f, Mathf.Atan2(0.45f, Mathf.Max(dist, 0.5f)) * Mathf.Rad2Deg);

                float capR = 0.42f;
                float rayDist = 0f;
                Vector3 segA = Vector3.zero, segB = Vector3.zero;
                if (fit != null)
                {
                    capR = FitCapsuleRadiusMetersByTier[tier];
                    segA = new Vector3(target.ChestPosition.x, Mathf.Max(target.Position.y + 0.25f, target.ChestPosition.y - 0.42f), target.ChestPosition.z);
                    segB = _useHead ? (target.HeadPosition + Vector3.up * 0.06f) : (target.ChestPosition + Vector3.up * 0.16f);
                    rayDist = RayDistanceToSegment(Soldier.AimOrigin, Soldier.AimDirection, segA, segB);
                }

                float fitTol = fit != null ? Mathf.Clamp(Mathf.Atan2(capR * 1.15f, Mathf.Max(dist, 1.5f)) * Mathf.Rad2Deg, 3.2f, 10.0f) : tolerance;
                Vector3 flickGoalDir = Quaternion.Euler(_flickGoalPitch, _flickGoalYaw, 0f) * Vector3.forward;
                bool flickShot = _flickActive && _flickPreFire && _flickProgress >= 0.72f
                    && angle <= (fit != null ? fitTol * 1.5f : tolerance * 1.5f)
                    && Vector3.Angle(flickGoalDir, gatedTargetDir) <= (fit != null ? fitTol * 1.4f : tolerance * 1.5f)
                    && (fit == null || (rayDist <= capR * 1.35f && RayDistanceToSegment(Soldier.AimOrigin, flickGoalDir, segA, segB) <= capR * 1.25f));
                if (flickShot && _burstShotsLeft <= 0) _statFlickPreFires++;

                bool onTarget = fit != null ? (rayDist <= capR && angle <= Mathf.Max(fitTol * 1.35f, 5.2f)) : (angle <= tolerance);
                aimWithinBrakeCone = fit != null ? (rayDist <= capR * 1.55f && angle <= fitTol * 1.80f) : (angle <= tolerance * 2.0f);
                bool midSprayHold = fit != null && _burstShotsLeft > 0 && rayDist <= capR * 1.50f && angle <= fitTol * 1.50f;
                if (fit != null && _burstShotsLeft > 0 && (rayDist > capR * 2.00f || angle > fitTol * 2.00f)) EndBurstEarly(fit, now);

                if (onTarget || flickShot || midSprayHold)
                {
                    if (fit != null && _burstShotsLeft <= 0 && _onTargetEnteredAt < 0f)
                    {
                        _onTargetEnteredAt = now;
                        if (_onTargetPreFire) _triggerDelayUntil = now;
                        else _triggerDelayUntil = now + Mathf.Clamp(
                            fit.triggerDelayMedianSec * Mathf.Exp(fit.triggerDelaySigma * Gauss()), 0.04f, 1.5f);
                    }
                    bool triggerReady = fit == null || flickShot || _burstShotsLeft > 0 || now >= _triggerDelayUntil;
                    if (triggerReady && now >= _burstPauseUntil)
                    {
                        if (_burstShotsLeft <= 0)
                        {
                            float baseMean = fit != null
                                ? (dist < 8f ? fit.burstMeanClose : (_burstWantsAds ? fit.burstMean : fit.burstMeanHip))
                                : (d != null ? Random.Range(d.burstSize.x, d.burstSize.y + 1) : 4f);
                            if (fit != null)
                            {
                                int baseBurst = Mathf.Clamp(Mathf.RoundToInt(baseMean * Mathf.Exp(0.35f * Gauss())), 5, 26);
                                _burstShotsLeft = _intent.burstStyle == BotBurstStyle.Tap ? Mathf.Clamp(Mathf.RoundToInt(baseBurst * 0.50f), 4, 10)
                                                : _intent.burstStyle == BotBurstStyle.Burst ? Mathf.Clamp(Mathf.RoundToInt(baseBurst * 0.90f), 6, 22)
                                                : baseBurst;
                            }
                            else
                            {
                                int baseBurst = Mathf.RoundToInt(baseMean);
                                _burstShotsLeft = _intent.burstStyle == BotBurstStyle.Tap ? Mathf.Min(baseBurst, 5)
                                                : _intent.burstStyle == BotBurstStyle.Burst ? Mathf.Clamp(baseBurst, 3, 7)
                                                : baseBurst;
                            }
                        }
                        fire = true;
                    }
                }
                else if (fit != null ? (rayDist > capR * 2.2f || angle > fitTol * 2.2f) : (angle > tolerance * 2.4f))
                {
                    _onTargetEnteredAt = -1f;
                }
            }
            else if (fit != null && !visible && _burstShotsLeft > 0 && _intent.allowFire && target != null && gun != null && !gun.IsReloading &&
                     bb.TimeSinceSeen < 0.14f && now >= _burstPauseUntil &&
                     Vector3.Angle(Soldier.AimDirection, (bb.targetLastKnown + Vector3.up * 1.25f) - Soldier.AimOrigin) < 4.5f)
            {
                _burstShotsLeft = Mathf.Min(_burstShotsLeft, 2);
                fire = true;
            }
            else if (fit == null && !visible && _intent.allowFire && target != null && gun != null && !gun.IsReloading &&
                     bb.TimeSinceSeen < 0.85f && bb.ammo01 > 0.35f && d != null && d.aggression > 0.45f &&
                     now >= _burstPauseUntil && Vector3.Angle(Soldier.AimDirection, (bb.targetLastKnown + Vector3.up * 1.3f) - Soldier.AimOrigin) < 8f)
            {
                if (_burstShotsLeft <= 0) _burstShotsLeft = 3;
                fire = true;
            }
            else if (!visible && _intent.allowFire && gun != null && !gun.IsReloading && d != null && d.preFireChance > 0f
                     && bb.ammo01 > 0.3f && now >= _burstPauseUntil && PreFireExpectedSpot(bb, d, now))
            {
                if (_burstShotsLeft <= 0) _burstShotsLeft = fit != null ? 2 : Random.Range(2, 4);
                fire = true;
            }

            // Reload discipline: post-spray reloads (0.10-0.40s after burst when ammo < 45%, allowing 38% visible reloads) + empty reloads
            float reloadFrac = fit != null ? fit.reloadAmmoFrac : 0.35f;
            if (gun != null && !gun.IsReloading)
            {
                if (gun.AmmoInMagazine <= 0 && gun.ReserveAmmo <= 0 && gun.Definition != null)
                {
                    gun.AddReserveAmmo(gun.Definition.startingReserve);
                    input.reload = true;
                }
                else if (gun.AmmoInMagazine <= 0 && gun.ReserveAmmo > 0) input.reload = true;
                else if (fit != null && !fire && _burstShotsLeft <= 0 && bb.ammo01 < reloadFrac && gun.ReserveAmmo > 0)
                {
                    if (_lastOwnShotAt > 0f && _postBurstReloadRolledForShotAt < _lastOwnShotAt)
                    {
                        _postBurstReloadRolledForShotAt = _lastOwnShotAt;
                        _postBurstReloadReadyAt = _lastOwnShotAt + Random.Range(fit.postBurstReloadDelayMin, fit.postBurstReloadDelayMax);
                        _postBurstReloadAllowVisible = Random.value < fit.reloadWhileVisibleProb;
                    }
                    if (now >= _postBurstReloadReadyAt && (!visible || _postBurstReloadAllowVisible))
                        input.reload = true;
                }
                else if (fit == null && !visible && bb.ammo01 < reloadFrac && bb.TimeSinceSeen > 1.5f && gun.ReserveAmmo > 0)
                {
                    input.reload = true;
                }
            }
            if (_intent.throwGrenade) input.grenade = true;
            if (_intent.forceReload && gun != null && !gun.IsReloading && gun.AmmoInMagazine < gun.MagazineSize && gun.ReserveAmmo > 0)
                input.reload = true;
            if (input.reload) fire = false;
            input.fire = fire;

            // B183 P1.4: Just-in-time ADS (raise right before firing; rare 18% idle ADS when visible & not firing)
            bool wantAds;
            if (fit != null)
            {
                if (now >= _idleAdsRollAt)
                {
                    _idleAdsRollAt = now + Random.Range(0.45f, 1.15f);
                    _idleAdsActive = visible && Random.value < fit.adsHoldIdleProb;
                }
                float plannedFireAt = Mathf.Max(_reactionReadyAt, _triggerDelayUntil, _burstPauseUntil);
                bool preFireAdsWindow = intentToShoot && now >= plannedFireAt - _adsLeadSec;
                bool keepAdsAcrossPause = intentToShoot && _burstPauseUntil > now && (_burstPauseUntil - now) <= 0.45f;
                wantAds = _intent.forceAds || ((fire || preFireAdsWindow || keepAdsAcrossPause) && _burstWantsAds) || _idleAdsActive;
                if (input.reload) wantAds = false;
            }
            else
            {
                wantAds = _intent.forceAds ||
                          (visible && dist > 9f) ||
                          (_intent.goal == BotGoal.Hunt && dist < 25f && dist > 6f) ||
                          (!visible && target != null && bb.TimeSinceSeen < 1.8f && dist < 28f);
            }
            bool wantCrouch = _intent.crouch;
            bool wantProne = _intent.prone;

            // B183 P2.9: on incoming damage, flip strafe with hurtStrafeFlipProb and optional hurtCrouchProb
            if (bb.lastDamageTime > _lastHandledDamageTime)
            {
                _lastHandledDamageTime = bb.lastDamageTime;
                float flipProb = fit != null ? fit.hurtStrafeFlipProb : 0.73f;
                if (Random.value < flipProb)
                {
                    _lastNonZeroStrafeSign = -_lastNonZeroStrafeSign;
                    _strafeDir = _lastNonZeroStrafeSign;
                    _nextStrafeSwitch = now + Random.Range(0.55f, 1.05f);
                    _stopToShootThisBurst = false;
                }
                if (fit != null && fit.hurtCrouchProb > 0f && Random.value < fit.hurtCrouchProb)
                    _hurtCrouchUntil = now + Random.Range(0.35f, 0.75f);
            }

            if (fit != null && fit.crouchDuty > 0f && now >= _nextDutyCrouchRollAt)
            {
                _nextDutyCrouchRollAt = now + 1.5f;
                if (!wantProne && Random.value < Mathf.Clamp01(fit.crouchDuty / 0.40f))
                    _dutyCrouchUntil = now + Random.Range(0.45f, 0.75f);
            }

            // B183 P1.3: Stop to shoot (~55% of bursts zero move input ~0.25s before shot once aimed near target)
            if (fit != null && intentToShoot && !_burstStopRolled)
            {
                _burstStopRolled = true;
                _stopToShootThisBurst = Random.value < fit.stopToShootProb;
            }
            float stopLeadTime = fit != null ? fit.keyReleaseLeadSec : 0.25f;
            float plannedBrakeAt = Mathf.Max(_reactionReadyAt, _triggerDelayUntil, _burstPauseUntil);
            bool brakingForShot = fit != null && _stopToShootThisBurst && !bb.recentlyDamaged &&
                                  (fire || (intentToShoot && aimWithinBrakeCone && now >= plannedBrakeAt - stopLeadTime));

            // Combat strafing (ADAD ~0.52 Hz) and Tactical Micro peek styles
            if (brakingForShot)
            {
                worldMove = Vector3.zero;
            }
            else if (_intent.goal == BotGoal.Engage && visible)
            {
                if (_intent.peekStyle == BotPeekStyle.Jiggle)
                {
                    _strafeDir = Mathf.Sin(now * 3.2f) >= 0f ? 1f : -1f;
                    worldMove = worldMove * 0.45f + transform.right * _strafeDir * 0.95f;
                }
                else if (_intent.peekStyle == BotPeekStyle.HoldAngle)
                {
                    _strafeDir = 0f;
                    worldMove *= 0.15f;
                    wantAds = true;
                }
                else if (_intent.peekStyle == BotPeekStyle.WideSwing)
                {
                    _strafeDir = _intent.overrideStrafeDir != 0f ? Mathf.Sign(_intent.overrideStrafeDir) : (_strafeDir != 0f ? _strafeDir : 1f);
                    worldMove = worldMove * 0.70f + transform.right * _strafeDir * 1.05f;
                }
                else
                {
                    if (now >= _nextStrafeSwitch)
                    {
                        float moveProb = fit != null ? 0.75f : (d != null ? d.strafeChance : 0.4f);
                        if (Random.value < moveProb)
                        {
                            _lastNonZeroStrafeSign = -_lastNonZeroStrafeSign;
                            _strafeDir = _lastNonZeroStrafeSign;
                        }
                        else
                        {
                            _strafeDir = 0f;
                        }
                        float hz = fit != null ? Mathf.Max(0.25f, fit.strafeSwitchHz) : 1.0f;
                        float baseInterval = fit != null ? (0.62f / hz)
                                           : (d != null ? Random.Range(d.strafeInterval.x, d.strafeInterval.y) : 0.8f);
                        _nextStrafeSwitch = now + baseInterval * Random.Range(0.75f, 1.35f);
                    }
                    worldMove = worldMove * 0.60f + transform.right * _strafeDir * 1.00f;
                }

                // Rare sprint-slides into mid/close fights (~0.5/min) — only intentional crouch trigger (P2.8/P2.10)
                float slideChance = fit != null ? Mathf.Clamp01(fit.slideRatePerMin * 0.08f) : (d != null ? d.slideChance : 0.04f);
                if (!brakingForShot && !_slideUsed && dist < 14f && dist > 6f && Soldier.IsSprinting && Random.value < slideChance)
                {
                    input.crouch = true;
                    input.fire = false;
                    input.aim = false;
                    _slideFrame = true;
                    _slideUsed = true;
                }
            }
            else
            {
                _strafeDir = 0f;
                if (!visible) _slideUsed = false;
            }

            // B151 Avatar Pilot 60Hz Action-Chunk Executor (B183: HoldAngle no longer forces crouch spam)
            if (TryGetActiveMicroStep(now, out var step))
            {
                switch (step.kind)
                {
                    case BotMicroActionKind.StrafeFire:
                        if (!brakingForShot) worldMove = worldMove * 0.35f + transform.right * (step.strafeDir != 0f ? step.strafeDir : 1f) * 0.95f;
                        if (step.ads && (fire || !visible)) wantAds = true;
                        break;
                    case BotMicroActionKind.CrouchPeek:
                        if (fit == null) wantCrouch = Mathf.Sin(now * 3.8f) < 0.25f;
                        if (!brakingForShot) worldMove += transform.right * (step.strafeDir != 0f ? step.strafeDir : 1f) * 0.65f;
                        if (step.ads && (fire || !visible)) wantAds = true;
                        break;
                    case BotMicroActionKind.HoldAngle:
                        worldMove = Vector3.zero;
                        wantAds = fire || visible;
                        break;
                    case BotMicroActionKind.ProneAmbush:
                        wantProne = true;
                        worldMove = Vector3.zero;
                        wantAds = true;
                        break;
                    case BotMicroActionKind.ThrowFrag:
                        if (!_microStepActionFired) { _microStepActionFired = true; input.grenade = true; }
                        break;
                    case BotMicroActionKind.FallBackReload:
                        worldMove = -transform.forward * 0.85f;
                        if (gun != null && !gun.IsReloading && gun.AmmoInMagazine < gun.MagazineSize && gun.ReserveAmmo > 0)
                            input.reload = true;
                        break;
                }
            }

            input.aim = wantAds && !input.sprint;

            // Keep crouch near ~1% (only explicit directive HoldPosition crouch cover or sprint-slides)
            if (wantCrouch && visible && !TryGetActiveMicroStep(now, out _))
            {
                if (now >= _nextPeekToggle)
                {
                    _peekStanding = !_peekStanding;
                    _nextPeekToggle = now + (_peekStanding ? Random.Range(1.2f, 2.4f) : Random.Range(0.6f, 1.2f));
                }
                wantCrouch = !_peekStanding;
            }
            else if (fit == null && !wantCrouch && !wantProne && visible && d != null && dist > 15f && Random.value < d.crouchPeekChance * Time.deltaTime)
            {
                wantCrouch = true;
            }
            if (fit != null && !wantProne && (now < _hurtCrouchUntil || now < _dutyCrouchUntil))
                wantCrouch = true;
            if (wantProne != Soldier.IsProning && now - _lastProneToggle > 0.65f && !Soldier.IsSprinting && !input.prone)
            {
                input.prone = true;
                _lastProneToggle = now;
            }
            if (!wantProne && wantCrouch != Soldier.IsCrouching && now - _lastCrouchToggle > 0.45f && !Soldier.IsSprinting && !input.crouch)
            {
                input.crouch = true;
                _lastCrouchToggle = now;
            }
        }

        private void EnsureGunSubscription()
        {
            var gun = Soldier.ActiveFirearm;
            if (gun == _subscribedGun) return;
            if (_subscribedGun != null) _subscribedGun.Fired -= OnGunFired;
            _subscribedGun = gun;
            if (gun != null) gun.Fired += OnGunFired;
        }

        private void EnsureHealthSubscription()
        {
            var health = Soldier != null ? Soldier.Health : null;
            if (health == _subscribedHealth) return;
            if (_subscribedHealth != null)
            {
                _subscribedHealth.ArmorBroken -= OnArmorBroken;
                _subscribedHealth.ArmorRestored -= OnArmorRestored;
            }
            _subscribedHealth = health;
            if (health != null)
            {
                health.ArmorBroken += OnArmorBroken;
                health.ArmorRestored += OnArmorRestored;
                _armorBroken = health.HasArmor && health.Armor <= 0.001f;
            }
            else
            {
                _armorBroken = false;
            }
        }

        private void OnArmorBroken(DamageInfo _) => _armorBroken = true;

        private void OnArmorRestored(float _)
        {
            if (_subscribedHealth != null && _subscribedHealth.Armor > 0.001f)
                _armorBroken = false;
        }

        /// <summary>True only when the bot is completely out of combat and not handling an urgent objective.</summary>
        /// <summary>
        /// B89 corner pre-fire. A skilled player rounding a corner onto the spot where the enemy was last seen fires a short
        /// burst the moment that spot comes into view, before seeing anyone there. Rolled once per corner (when the line to the
        /// expected spot goes from blocked to clear), only when the bot is already pre-aimed there and the contact is fresh.
        /// </summary>
        private bool PreFireExpectedSpot(BotBlackboard bb, BotDifficulty d, float now)
        {
            if (now < _preFireUntil) return true;
            if (bb.target == null || bb.TimeSinceSeen > 5f || bb.TimeSinceSeen < 0.85f) { _expectedSpotWasHidden = false; return false; }
            Vector3 eye = Soldier.AimOrigin;
            Vector3 spot = bb.targetLastKnown + Vector3.up * 1.3f;
            float dist = Vector3.Distance(eye, spot);
            if (dist < 3f || dist > 30f) { _expectedSpotWasHidden = false; return false; }
            bool clear = !Physics.Linecast(eye, spot, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
            bool justOpened = clear && _expectedSpotWasHidden;
            _expectedSpotWasHidden = !clear;
            if (!justOpened) return false;
            if (Vector3.Angle(Soldier.AimDirection, spot - eye) > 4.5f) return false;
            if (Random.value >= d.preFireChance) return false;
            _preFireUntil = now + Random.Range(0.18f, 0.32f);
            _statCornerPreFires++;
            return true;
        }

        public static bool IsDisengagedForResupply(BotBlackboard bb, BotIntent brainIntent, Combatant self = null)
        {
            if (bb == null) return false;
            if (bb.targetVisible || bb.underFire || bb.recentlyDamaged) return false;
            if (bb.target != null && bb.TimeSinceSeen <= 2.5f) return false;
            if (bb.hasDirective && bb.directive.order != BotOrder.None && bb.directive.order != BotOrder.FreeRoam) return false;
            switch (brainIntent.goal)
            {
                case BotGoal.Idle:
                case BotGoal.Patrol:
                case BotGoal.FollowLeader:
                    return true;
                case BotGoal.MoveTo:
                    var flag = FlagZoneController.Instance;
                    if (flag != null && (flag.State == FlagZoneController.ZoneState.Contested ||
                        (self != null && flag.IsHostileCapturingOrContesting(self, out float urgency) && urgency >= 0.35f)))
                        return false;
                    return true;
                default:
                    return false;
            }
        }

        private void TryApplyDisengagedResupplyGoal(ref BotIntent intent, float now)
        {
            var bb = Blackboard;
            if ((!bb.armorBroken && !bb.lowAmmo) || !IsDisengagedForResupply(bb, intent, Combatant))
            {
                _resupplyCrate = null;
                return;
            }

            if (_resupplyCrate != null && (!_resupplyCrate.isActiveAndEnabled || !_resupplyCrate.IsReady))
                _resupplyCrate = null;

            if (_resupplyCrate == null && now >= _nextCrateScanAt)
            {
                _nextCrateScanAt = now + 0.8f;
                if (!TryPickReadyAmmoCrate(out _resupplyCrate, out _resupplyDestination))
                    return;
            }

            if (_resupplyCrate == null) return;

            intent.goal = BotGoal.Resupply;
            intent.hasDestination = true;
            intent.destination = _resupplyDestination;
            intent.allowSprint = Vector3.Distance(bb.position, _resupplyDestination) > 6f;
            intent.crouch = false;
            intent.allowFire = true;
            intent.target = null;
        }

        private bool TryPickReadyAmmoCrate(out AmmoCrate chosen, out Vector3 destination)
        {
            chosen = null;
            destination = Vector3.zero;
            float bestDist = 85f;
            Vector3 myPos = transform.position;

            for (int i = 0; i < AmmoCrate.All.Count; i++)
            {
                var crate = AmmoCrate.All[i];
                if (crate == null || !crate.isActiveAndEnabled || !crate.IsReady) continue;

                Vector3 cratePos = crate.transform.position;
                float dist = Vector3.Distance(myPos, cratePos);
                if (dist > bestDist) continue;

                Vector3 sampled = cratePos;
                if (NavMesh.SamplePosition(cratePos, out var centerHit, 0.85f, NavMesh.AllAreas))
                {
                    sampled = centerHit.position;
                }
                else
                {
                    Vector3 toBot = myPos - cratePos;
                    toBot.y = 0f;
                    Vector3 side = toBot.sqrMagnitude > 0.01f ? toBot.normalized * 0.6f : Vector3.forward * 0.6f;
                    if (!NavMesh.SamplePosition(cratePos + side, out var sideHit, 1.0f, NavMesh.AllAreas))
                        continue;
                    sampled = sideHit.position;
                }

                bestDist = dist;
                chosen = crate;
                destination = sampled;
            }

            return chosen != null;
        }

        private void OnGunFired()
        {
            var d = ActiveDifficulty;
            bool dumb = Archetype == BotArchetype.DumbRobotic;
            HumanBehaviorProfile fit = ActiveFitProfile(dumb);
            int tier = Mathf.Clamp(TierIndex, 0, SkillTierCount - 1);
            float now = Time.time;

            bool firstShotOfBurst = _sprayHeat < 0.08f || (now - _lastShotFiredAt) > 0.35f;
            _lastOwnShotAt = now;
            _lastShotFiredAt = now;
            _sprayHeat = Mathf.Clamp01(_sprayHeat + (Soldier.IsAiming ? 0.11f : 0.16f));
            if (firstShotOfBurst && !dumb)
            {
                float baseLag = fit != null ? fit.recoilLagSec : 0.095f;
                _recoilReactAt = now + baseLag * Random.Range(0.75f, 1.25f);
            }

            if (!dumb && fit == null && Blackboard.targetDistance < 13f && _sprayHeat < 0.72f) return;
            _burstShotsLeft--;
            if (_burstShotsLeft <= 0)
            {
                if (dumb)
                {
                    _burstPauseUntil = now + DumbBurstPauseSecByTier[tier];
                }
                else if (fit != null)
                {
                    float pause = Mathf.Clamp(fit.burstPauseSec * Mathf.Exp(fit.burstPauseSigma * Gauss()), 0.12f, 2.5f);
                    _burstPauseUntil = now + pause;
                    _burstStopRolled = false;
                    _stopToShootThisBurst = false;
                    _burstAdsRolled = false;
                    _onTargetEnteredAt = -1f;
                }
                else
                {
                    float pause = d != null ? Random.Range(d.burstPause.x, d.burstPause.y) : 0.3f;
                    _burstPauseUntil = now + pause;
                }
            }
        }

        /// <summary>
        /// B183 / D153: a human-fit spray that has walked off the target ends here, like a burst that ran out of shots, with a
        /// shorter pause (the bot is already re-aiming); the next burst needs the target again and a fresh trigger delay.
        /// </summary>
        private void EndBurstEarly(HumanBehaviorProfile fit, float now)
        {
            _burstShotsLeft = 0;
            _burstPauseUntil = now + Mathf.Clamp(fit.burstPauseSec * Mathf.Exp(fit.burstPauseSigma * Gauss()), 0.12f, 2.5f);
            _burstStopRolled = false;
            _stopToShootThisBurst = false;
            _burstAdsRolled = false;
            _onTargetEnteredAt = now;
            _triggerDelayUntil = now + 0.06f;
        }

        // ------------------------------------------------------------------ debug
        private void OnDrawGizmosSelected()
        {
            if (!drawGizmos) return;
            Vector3 eye = transform.position + Vector3.up * 1.6f;
            float half = (difficulty != null ? difficulty.fieldOfView : 110f) * 0.5f;
            float range = difficulty != null ? difficulty.visionRange : 70f;
            Vector3 fwd = Application.isPlaying && Combatant != null ? Combatant.ViewDirection : transform.forward;
            Gizmos.color = new Color(1f, 1f, 0f, 0.6f);
            Gizmos.DrawLine(eye, eye + Quaternion.AngleAxis(-half, Vector3.up) * fwd * Mathf.Min(range, 25f));
            Gizmos.DrawLine(eye, eye + Quaternion.AngleAxis(half, Vector3.up) * fwd * Mathf.Min(range, 25f));
            if (!Application.isPlaying) return;
            if (Blackboard.target != null)
            {
                Gizmos.color = Blackboard.targetVisible ? Color.red : new Color(1f, 0.5f, 0f);
                Gizmos.DrawWireSphere(Blackboard.targetLastKnown + Vector3.up, 0.5f);
                Gizmos.DrawLine(eye, Blackboard.targetLastKnown + Vector3.up);
            }
            if (Agent != null && Agent.hasPath)
            {
                Gizmos.color = Color.cyan;
                var corners = Agent.path.corners;
                for (int i = 1; i < corners.Length; i++) Gizmos.DrawLine(corners[i - 1], corners[i]);
            }
            if (_intent.hasDestination)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawWireCube(_intent.destination, Vector3.one * 0.4f);
            }
        }

        private void OnGUI()
        {
            if (!showDebugLabel) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.3f);
            if (sp.z < 0f) return;
            GUI.Label(new Rect(sp.x - 150f, Screen.height - sp.y - 20f, 300f, 40f), DescribeState());
        }
    }
}
