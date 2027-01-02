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
    public partial class BotController : MonoBehaviour, ISoldierInputSource
    {
        private const int SkillTierCount = 5;
        // 12-23: Recruit and Regular were weaker than the RESEARCH bots of the same level (kills to deaths 0.34 and 0.81 against 2.05 and 1.21): at Recruit
        // the error of his aim was often wider than the 4.2 deg at which he may fire, so he stood there without a shot (B367)
        private static readonly float[] DumbFixedReactionSecByTier = { 0.54f, 0.43f, 0.34f, 0.24f, 0.22f };
        private static readonly float[] DumbAimConeDegByTier = { 4.60f, 3.40f, 3.15f, 2.20f, 2.00f };   // 12-22: x 1.35 was a little too much against the player (12.9 hits per 100 rounds, K/D 0.86; the others 15.6 to 19.7 and 0.92 to 0.96), now x 1.19
        private static readonly float[] DumbSlewDegPerSecByTier = { 140f, 175f, 210f, 265f, 295f };
        private static readonly float[] TrackingLateralNoiseMetersByTier = { 0.85f, 0.42f, 0.22f, 0.14f, 0.045f };
        private static readonly float[] TrackingVerticalNoiseMetersByTier = { 0.64f, 0.30f, 0.16f, 0.10f, 0.035f };
        private static readonly float[] TrackingYawNoiseFloorDegByTier = { 2.40f, 1.15f, 0.62f, 0.46f, 0.14f };
        private static readonly float[] TrackingPitchNoiseFloorDegByTier = { 1.75f, 0.85f, 0.50f, 0.34f, 0.12f };
        private static readonly float[] TrackingYawNoiseErrorScaleByTier = { 0.34f, 0.22f, 0.14f, 0.09f, 0.045f };
        private static readonly float[] TrackingPitchNoiseErrorScaleByTier = { 0.22f, 0.15f, 0.09f, 0.06f, 0.03f };
        private static readonly float[] TrackingSpringFrequencyByTier = { 4.2f, 6.4f, 9.0f, 11.8f, 17.5f };
        private static readonly int[] DumbBurstSizeByTier = { 4, 4, 5, 6, 7 };
        private static readonly float[] FitCapsuleRadiusMetersByTier = { 0.72f, 0.48f, 0.36f, 0.28f, 0.16f };
        private static readonly float[] DumbAimReadSecByTier = { 0.37f, 0.33f, 0.28f, 0.22f, 0.16f };
        private static readonly float[] DumbBurstPauseSecByTier = { 0.36f, 0.30f, 0.24f, 0.19f, 0.16f };
        private static readonly float[] HumanReactMultByTier = { 2.35f, 1.42f, 1.10f, 1.00f, 0.44f };
        private static readonly float[] HumanHeadshotMultByTier = { 0.35f, 0.65f, 0.86f, 1.00f, 1.45f };
        private static readonly float[] HumanRecoilMultByTier = { 0.56f, 0.78f, 0.92f, 1.00f, 1.32f };
        private static readonly float[] HumanStrafeHzMultByTier = { 0.48f, 0.76f, 0.92f, 1.00f, 1.34f };
        private static readonly float[] HumanSprintMultByTier = { 0.44f, 0.76f, 0.92f, 1.00f, 1.18f };

        private static float SampleCurve(float[] arr, float tierF)
        {
            if (tierF < 0f) return SoftTier.Below(arr[0], arr[1], tierF);      // 12-23: only in a match of one's own
            float t = Mathf.Clamp(tierF, 0f, arr.Length - 1);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(t), 0, arr.Length - 1);
            int i1 = Mathf.Min(arr.Length - 1, i0 + 1);
            return Mathf.Lerp(arr[i0], arr[i1], t - i0);
        }

        private static int SampleCurveInt(int[] arr, float tierF)
        {
            if (tierF < 0f) return Mathf.RoundToInt(SoftTier.Below(arr[0], arr[1], tierF));
            float t = Mathf.Clamp(tierF, 0f, arr.Length - 1);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(t), 0, arr.Length - 1);
            int i1 = Mathf.Min(arr.Length - 1, i0 + 1);
            return Mathf.RoundToInt(Mathf.Lerp(arr[i0], arr[i1], t - i0));
        }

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
        [Tooltip("HumanLike has the published-studies profile, HumanFitted and LlmEnhanced the developer fit; DumbRobotic keeps its own behavior.")]
        [SerializeField] private bool useHumanFitProfile = true;
        [Tooltip("Override HumanBehaviorProfileLoader.Current with inspectorFitProfile, set by a test script.")]
        [SerializeField] private bool useInspectorFitOverride;
        // not stored in scenes and prefabs: a new knob in the profile would change the layout of every stored bot, and a player with
        // a newer game library than its scenes (the quick HLI benches) would read them wrongly
        [System.NonSerialized] private HumanBehaviorProfile inspectorFitProfile = new HumanBehaviorProfile();

        public BotDifficulty Difficulty { get => difficulty; set => difficulty = value; }
        public BotArchetype Archetype { get; set; } = BotArchetype.HumanFitted;
        public HumanBotSubtype HumanSubtype { get; set; } = HumanBotSubtype.TokeyFit;
        public int TierIndex { get; set; } = 1;
        public bool IsAdaptiveMode => _isAdaptiveMode;
        /// <summary>The same from the first moment of a match on.</summary>
        public bool PlaysAdaptive => AdaptiveOverride ?? (LR2Settings.BotDifficulty == 5);
        /// <summary>12-23: the level of an adaptive bot in a match with <see cref="CloseMatch"/>.</summary>
        public float CloseLevel { get; private set; } = 2f;
        /// <summary>12-23: the level at which this Recruit or Regular really plays (<see cref="SoftTier"/>), or NaN: the level of its tier.</summary>
        public float SoftLevel { get; private set; } = float.NaN;
        private BotDifficulty _softDiff;

        /// <summary>An easier Recruit or Regular, set by the match when the bot is made.</summary>
        public void PlaySofter(float level, BotDifficulty recruit, BotDifficulty regular)
        {
            if (float.IsNaN(level) || PlaysAdaptive || difficulty == null) return;
            var numbers = SoftTier.Numbers(level, recruit, regular, difficulty.displayName);
            if (numbers == null) return;
            SoftLevel = level;
            difficulty = _softDiff = numbers;
        }
        public float ContinuousTier => Archetype == BotArchetype.LlmEnhanced && PeopleOn ? 3f : DifficultyTier;   // BotController.Person.cs
        public HumanBehaviorProfile ActiveProfile => ActiveFitProfile(Archetype == BotArchetype.DumbRobotic);
        public bool IsFlickingNow => _flickActive;
        public float TimeSinceLastTargetAcquire => Time.time - _lastTargetAcquireAt;
        public float TimeSinceLastShot => Time.time - _lastShotFiredAt;
        public float LostSightNoFwdUntil => _lostNoFwdUntil;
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

        public BotDifficulty ActiveDifficulty => _isAdaptiveMode && _runtimeAdaptiveDiff != null ? _runtimeAdaptiveDiff : difficulty;

        // aim, biomechanical mouse kinematics (Fitts's law / minimum-jerk / Meyer submovements / Harris-Wolpert SDN) & recoil pull-down
        private float _aimYaw, _aimPitch, _yawVel, _pitchVel;
        private float _aimTurnLeftDeg, _aimTurnRateDps;   // v3i23: this frame's yaw still to turn and actual yaw speed
        private float _adsTurnLatchUntil;                 // v3i23 review: a turn-drop holds 0.15 s (no raise/drop flapping)
        private bool _farGateOnly;
        private float _adsRaiseSettleUntil;               // v3i29: no raise until the view has been slower than the limit this long
        private float _aimError;
        private float _noiseSeed;
        private bool _useHead;
        private Combatant _lastTarget;
        private Vector3 _perceivedTargetVel;
        private bool _wasVisible;
        private float _lostSightTime;

        // Review F13 (Dec 10): Agent.path returns a new NavMeshPath and .corners a new array on every access, and the aim code
        // read them up to 12 times per bot per frame. The corners are cached now: refreshed when the steering target moves
        // (the agent reached a corner or re-pathed to a new one) and at least every 0.2 s, so corner 1 is never stale.
        private readonly Vector3[] _cornerBuf = new Vector3[32];
        private int _cornerCount;
        private float _cornersRefreshAt = -1f;
        private Vector3 _cornersSteer;

        private int NavCorners()
        {
            if (Agent == null || !Agent.hasPath) { _cornerCount = 0; _cornersRefreshAt = -1f; return 0; }
            Vector3 steer = Agent.steeringTarget;
            float t = Time.time;
            if (t >= _cornersRefreshAt || (steer - _cornersSteer).sqrMagnitude > 1e-4f)
            {
                _cornersSteer = steer;
                _cornersRefreshAt = t + 0.2f;
                _cornerCount = Agent.path.GetCornersNonAlloc(_cornerBuf);
            }
            return _cornerCount;
        }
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
        // B206: roaming look-around ("scan") state, see HumanBehaviorProfile.scanLook
        private bool _scanActive, _scanMoving, _scanSplitPending;
        private float _scanMoveStart, _scanMoveDur, _scanFromYaw, _scanToYaw, _scanFromPitch, _scanToPitch, _scanMoveBow, _scanMoveSkew = 1f;
        private float _spawnLookHoldUntil, _spawnMoveHoldUntil;   // 12-14 spawn orientation holds (0 = none)
        private bool _spawnThreatFree, _spawnPanNow;
        private Combatant _lostTarget;   // the enemy the lost-sight settle was started for
        private float _sprintAfterShotDelay = 0.16f;                       // 12-14 sprint stays off this long after the last own shot
        private float _lostViewHoldUntil, _lostNoFwdUntil, _lostFireUntil, _postKillNoFwdUntil;  // 12-14 lost-sight settle (0 = none), see BeginLostSightSettle
        private Vector3 _lostViewHoldDir;
        private int _scanStyle = -1;          // 12-11 pan style (-1 = the old minimum-jerk bell)
        private float _scanU, _scanRateN, _scanWobbleAmp, _scanWobbleCycles, _scanWobblePhase;
        private float _scanAnchorYaw, _scanRestUntil, _scanNextPanAt, _scanNextBehindAt, _scanBehindHoldUntil, _scanLookPitch;
        private float _scanSplitYaw, _scanSplitPitch;
        private Vector3 _scanLookPoint;
        private float _emptyReloadForShotAt = -1f, _emptyReloadAt;   // v3i10: delayed reload on an empty magazine
        // v3i10: two overlapping sub-movements: weight of the first, its end and the second's start (fractions of the move)
        private bool _flickDual, _scanDual;
        private float _flickSubW1, _flickSubE1, _flickSubO2, _scanSubW1, _scanSubE1, _scanSubO2;
        private bool _heardEp, _heardSkip; private float _heardAcc;   // wf46 patch B: heard-only Engage look episodes
        private float _scanLastSprintAt = -99f;   // wf46: last time Soldier.IsSprinting was seen in ScanLookStep
        private float _scanAltPanAt = -1f;        // wf46: when the next pan would be due with the sprint gap (-1 = none pending)
        private bool _scanPriorPan;      // v3i09: the current pan's goal came from the offset table
        private float _scanPriorOff;     // v3i09: its offset from the run direction (signed, deg)
        private float _scanPriorAnchor;  // v3i09 r2: the run direction when it was picked
        private bool _scanPriorHadPath;  // v3i09 r2: it was picked while following a path
        private float _scanPriorLastAnchor; // v3i09 r3: last run direction seen while on a path
        private Vector2 _scanJit;
        private int _scanCorrPending, _corrChain;
        private bool _scanMoveIsPan, _scanSteerInit, _flickIsCorrection, _adsWantPrev;
        private float _scanSteerAnchor, _adsHoldUntil;
        private float _adsReRaiseAt, _adsLastWantAt = -99f;   // v3i19 ADS rhythm: refractory after a lower, debounce
        private bool _adsSightsPrev;
        private float _fightRollU;                   // v3i21: this strafe segment's draw against the forward-keep threshold
        private bool _fightForceStrip;               // v3i21: a blocked back-off turns into A/D only for the rest of the segment
        private bool _fightBack;                     // v3i21: this strafe segment backs off with S
        private bool _fightBackSide;                 // v3i21: ... with A/D as well
        private bool _deliberateBackFrame;           // v3i21: this frame backs off on purpose (fight back-off, fall back to reload)
        private float _backWantSince = -1f;          // v3i21: when the snapped move started wanting S
        private float _backLastWantAt = -99f;
        private bool _backRunAlone;
        private float _scanSteerDebt, _scanSteerStepDeg = 4f, _scanPanGoalYaw, _corrArmedUntil;
        private bool _corrArmedCasual, _adsHoldActive, _scanIsSprint, _lastSnapValid;
        private float _lastSnapAng;
        private bool _prevFireOut;
        private float _aimLowNoiseZ;
        private float _triggerReleaseAt = -1f;
        private float _pressReleaseAt = -1f;
        private float _latchOffAt = -1f;               // 12-22 B1: when the finger lifts after the enemy is gone (-1: it is not gone)
        private float _sprintCommitUntil, _sprintBentSince = -1f;   // 12-22 B2: drawn minimum end of this sprint; keys bent since
        private int _stringShots;                      // 12-22 B3: rounds fired in the current string
        private float _sprayRestDeg;                   // 12-22 B3: where this string's pitch rests, deg below the aim point
        private float _belowSince = -1f;               // 12-22 B3: the press has waited for the pitch since then
        private bool _reloadDrawYes;                   // 12-22 B4: the draw for the string that ended last
        private bool _pressIsTap, _pressPlannedRelease;
        private float _flickBetaA = 4.05f, _flickBetaB = 3.05f, _postFlickCleanUntil;
        private float _lastTargetAcquireAt = -999f;
        private bool _flickCasual;
        private bool _flickSplitSwipe;
        private bool _fastReactPreAim;
        private float _mouseLiftDwellUntil;
        private float _aimReactUntil;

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

        /// <summary>Duration of a casual look of <paramref name="deg"/> degrees: B195 calm scanning with natural shoulder speed.</summary>
        private static float HumanLookDuration(float deg, float aimSpeed)
        {
            float t = 0.145f * Mathf.Pow(Mathf.Max(1f, deg / 0.13f), 0.185f) * Mathf.Exp(0.18f * Gauss());
            t *= Mathf.Lerp(1.12f, 0.84f, Mathf.InverseLerp(4.2f, 10.5f, aimSpeed));
            return Mathf.Clamp(t, 0.18f, 0.46f);
        }

        /// <summary>v3i09: duration of a look-around flick of <paramref name="deg"/> degrees on the player's main sequence
        /// (peak = scanMainSeqK * size^scanMainSeqExp, the same curve as the scan pans).</summary>
        private float CasualMainSeqDuration(HumanBehaviorProfile fit, float deg)
        {
            float size = Mathf.Max(0.5f, deg);
            float pv = fit.scanMainSeqK * Mathf.Pow(size, fit.scanMainSeqExp) * Mathf.Exp(fit.scanPanPeakVelSigma * Gauss());
            pv = Mathf.Clamp(pv * (Soldier != null && Soldier.IsAiming ? 0.6f : 1f), 12f, 1300f);
            return Mathf.Clamp(1.875f * size / pv, 0.06f, 0.9f);
        }

        /// <summary>v3i10: shape of a two-part hand movement. The first sub-movement covers w1 of the distance and ends
        /// at e1; the second starts at o2 (after the first's speed peak) and ends with the move. w1/e1 is kept at 1.1 or
        /// less so the first peak stays near the single-movement peak (and under the turn cap).</summary>
        private static void RollDualSubmoves(out float w1, out float e1, out float o2)
        {
            e1 = Random.Range(0.5f, 0.7f);
            w1 = Random.Range(0.55f, Mathf.Min(0.8f, 1.1f * e1));
            o2 = e1 * Random.Range(0.55f, 0.85f);
        }

        // 12-11 pan styles (HumanBehaviorProfile.panStyleMix): the player's median normalised speed curve of each style,
        // 11 points over the pan, from 3211 roaming pans (Docs/Research/HLI_v3/HLI_V3_METHOD.md, "Pan shape").
        private static readonly float[][] PanStyleSpeed =
        {
            new[] { 0f, .15f, .37f, .64f, .82f, .86f, .81f, .62f, .37f, .15f, 0f },   // smooth
            new[] { 0f, .32f, .57f, .64f, .57f, .49f, .49f, .53f, .53f, .33f, 0f },   // corrective (a second sub-movement)
            new[] { 0f, .24f, .43f, .58f, .66f, .64f, .64f, .57f, .41f, .16f, 0f },   // abrupt
            new[] { 0f, .14f, .38f, .68f, .86f, .93f, .81f, .55f, .27f, .09f, 0f },   // snap
        };
        // the player's style shares by pan size (< 30, 30-90, > 90 deg): smooth, corrective, abrupt, snap
        private static readonly float[][] PanStyleShare =
        {
            new[] { .63f, .10f, .23f, .04f },
            new[] { .49f, .25f, .09f, .16f },
            new[] { .64f, .25f, .05f, .06f },
        };
        private const int PanCdfN = 100;
        private static float[][] _panStyleCdf;
        private static float[] _panStylePeak;   // peak speed / mean speed of each curve (1.875 for minimum jerk)

        private static void EnsurePanStyleTables()
        {
            if (_panStyleCdf != null) return;
            _panStyleCdf = new float[PanStyleSpeed.Length][];
            _panStylePeak = new float[PanStyleSpeed.Length];
            for (int k = 0; k < PanStyleSpeed.Length; k++)
            {
                var v = PanStyleSpeed[k];
                var cdf = new float[PanCdfN + 1];
                float acc = 0f, prev = 0f, peak = 0f;
                for (int i = 0; i <= PanCdfN; i++)
                {
                    float x = i * 10f / PanCdfN;
                    int j = Mathf.Min(9, (int)x);
                    float sp = Mathf.Lerp(v[j], v[j + 1], x - j);
                    peak = Mathf.Max(peak, sp);
                    if (i > 0) acc += 0.5f * (sp + prev) / PanCdfN;
                    cdf[i] = acc;
                    prev = sp;
                }
                for (int i = 0; i <= PanCdfN; i++) cdf[i] /= Mathf.Max(1e-6f, acc);
                _panStyleCdf[k] = cdf;
                _panStylePeak[k] = peak / Mathf.Max(1e-6f, acc);
            }
        }

        private static float PanStyleS(int style, float u)
        {
            var cdf = _panStyleCdf[style];
            float x = Mathf.Clamp01(u) * PanCdfN;
            int i = Mathf.Min(PanCdfN - 1, (int)x);
            return Mathf.Lerp(cdf[i], cdf[i + 1], x - i);
        }

        private static int RollPanStyle(float size, float corrBoost = 1f)
        {
            var sh = PanStyleShare[size < 30f ? 0 : size <= 90f ? 1 : 2];
            // v3i29: corrBoost scales only the corrective share (1); 1 keeps the table values bit for bit
            float boost = corrBoost != 1f ? Mathf.Clamp(corrBoost, 0f, 4f) : 1f;
            float sum = 0f;
            for (int k = 0; k < sh.Length; k++) sum += k == 1 ? sh[k] * boost : sh[k];
            float r = Random.value * sum, c = 0f;   // rows are rounded shares; scale so they always sum to 1
            for (int k = 0; k < sh.Length; k++) { c += k == 1 ? sh[k] * boost : sh[k]; if (r < c) return k; }
            return 0;
        }

        private static float MinJerk(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * x * (10f + x * (-15f + 6f * x));
        }

        /// <summary>v3i09 r2: peak of the normalised speed shape of a flick (max of the beta density used by
        /// HumanProfileFitted, same 1.05 floor on both shape parameters).</summary>
        private static float BetaPdfPeak(float a, float b)
        {
            a = Mathf.Max(1.05f, a); b = Mathf.Max(1.05f, b);
            const int n = 96;
            float acc = 0f, mx = 0f;
            for (int i = 1; i <= n; i++)
            {
                float x = (i - 0.5f) / n;
                float v = Mathf.Pow(x, a - 1f) * Mathf.Pow(1f - x, b - 1f);
                acc += v;
                if (v > mx) mx = v;
            }
            return acc > 1e-6f ? mx * n / acc : 1.875f;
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

        public bool NeedsResupply => Blackboard.armorBroken || Blackboard.lowAmmo || Blackboard.noGrenades;
        /// <summary>B331: does this bot still need what the given station hands out?</summary>
        private bool NeedsStation(AmmoCrate c) => c != null && (c.IsGrenadeStation ? Blackboard.noGrenades : (Blackboard.armorBroken || Blackboard.lowAmmo));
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
        private bool _fleeingDanger;       // the way leads out of a place where something comes down: recorded keys must not overrule it
        private bool _peekStanding;
        private float _nextPeekToggle;
        // B151: Avatar Pilot micro-action chunk state & Tactical Micro modulation
        private int _microIdx;
        private float _microStepUntil;
        private bool _microStepActionFired;
        private float _lastProneToggle;
        // Post-kill / post-fire combat grace (prevents instant gun-drop into sprint carry, reload, or downward pitch during Killcam tail)
        private float _postKillHoldUntil;
        private float _postKillLookHoldUntil;   // v3i16: the (possibly longer) post-kill AIM hold; reload / grace keep _postKillHoldUntil
        private float _grenadeStopUntil;   // v3i16: the player stands nearly still while throwing
        private float _postKillAdsUntil;
        private float _postKillFireUntil;
        private bool _postKillWasAds;
        private Vector3 _postKillLookDir;
        private bool _prevBbTargetVisible;
        private Combatant _prevBbTarget;
        private float _sprintExitCooldownUntil;
        private bool _wasSprintingInput;

        // B236 Step 4: shared per-frame viewer camera cache for distant off-screen bot throttling.
        private static int _throttleCamFrame = -1;
        private static bool _throttleCamValid;
        private static Vector3 _throttleCamPos;
        private static Vector3 _throttleCamFwd;
        private int _throttleEvalFrame = -1;
        private bool _throttleEvalCached;
        private Renderer[] _visualRenderers;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetThrottleCameraCache()
        {
            _throttleCamFrame = -1;
            _throttleCamValid = false;
        }

        /// <summary>
        /// True only for distant (>30 m), off-screen bots during normal play; strictly false in HLI benches,
        /// automated runs, AimLab, Turing, Replay Studio, Experiment sessions, and Killcam.
        /// </summary>
        public bool IsDistantOffscreenThrottled
        {
            get
            {
                int frame = Time.frameCount;
                if (_throttleEvalFrame == frame) return _throttleEvalCached;
                _throttleEvalFrame = frame;
                bool was = _throttleEvalCached;
                _throttleEvalCached = EvaluateDistantOffscreenThrottle(frame);
                if (was != _throttleEvalCached) LR2.Core.LR2HitchLog.Mark(_throttleEvalCached ? "far soldier put on low rate" : "far soldier back on full rate");
                return _throttleEvalCached;
            }
        }

        private bool EvaluateDistantOffscreenThrottle(int frame)
        {
            if (LR2RunFlags.IsAutomatedRun || LR2GraphicsCli.QualityIndex >= 0 || LR2GraphicsCli.LegacyLighting || LR2GraphicsCli.LightShots)
                return false;
            if (LR2.Game.MatchManager.IsAimLabActive || TuringTestRunner.IsSessionActive || ReplayStudio.IsActive
                || LR2.World.TelemetryMatchReplayer.IsPlaying || ExperimentSessionRunner.IsSessionActive || LR2.World.KillcamDirector.IsPlaying)
                return false;
            if (LR2.Net.NetCross.PhoneServesOthers) return false;
            // a recorded match is replayed next to a person's in the Turing test: the log must hold whole bots, not saved ones
            if (LR2Edition.Research && LR2.World.ExperimentTelemetryRecorder.Instance != null)
                return false;
            if (Soldier == null || Soldier.IsLocalPlayer || Soldier.IsViewedFirstPerson || Soldier.IsDead)
                return false;
            if (Blackboard.targetVisible || Blackboard.underFire || Blackboard.recentlyDamaged)
                return false;
            if (Combatant != null && Time.time - Combatant.SpawnTime < 1.0f)
                return false;

            if (_throttleCamFrame != frame)
            {
                _throttleCamFrame = frame;
                var spec = SpectatorCamera.Instance;
                Camera cam = spec != null && spec.Cam != null && spec.Cam.isActiveAndEnabled ? spec.Cam : Camera.main;
                if (cam != null && cam.isActiveAndEnabled)
                {
                    _throttleCamValid = true;
                    _throttleCamPos = cam.transform.position;
                    _throttleCamFwd = cam.transform.forward;
                }
                else
                {
                    _throttleCamValid = false;
                }
            }
            if (!_throttleCamValid) return false;

            Vector3 toBot = (transform.position + Vector3.up) - _throttleCamPos;
            float sqrDist = toBot.sqrMagnitude;
            if (sqrDist <= 900f) return false; // within 30 m: keep full rate

            float dist = Mathf.Sqrt(sqrDist);
            if (Vector3.Dot(_throttleCamFwd, toBot / dist) >= 0.25f) return false; // inside forward ~75 deg cone

            if (_visualRenderers == null) _visualRenderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                var r = _visualRenderers[i];
                if (r != null && r.enabled && r.isVisible) return false;
            }
            return true;
        }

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

        private float AppliedAimHeightBiasDeg(float distMeters, bool isAds = false)
        {
            float d = Mathf.Max(distMeters, 2.5f);
            float maxLowDeg = Mathf.Atan2(1.15f, d) * Mathf.Rad2Deg;
            float maxHighDeg = Mathf.Atan2(0.45f, d) * Mathf.Rad2Deg;
            var hfit = ActiveFitProfile(false);
            if (hfit != null && hfit.aimLowFarDeg >= 0f)
            {
                // B206 (user 12-10 18:20, "the bot shoots a bit below where I shoot"): the player's crosshair is on the chest up
                // close and settles below it with range: 2aiA first shots vs chest centre ~0 m under 15 m, -0.18 m at 15-25 m,
                // -0.32 m at 25-40 m, -0.65 m past 40 m: about 0.016 m lower per metre past ~10 m, i.e. aimLowFarDeg *
                // (1 - aimLowDistM / d) with 0.92 deg and 10 m, and it stays there through sprays.
                // The old per-bot bias (mean 2.35 deg low, sd 3 deg, at every range) put bots' hits 0.1-0.2 m under the player's.
                float farLow = hfit.aimLowBaseDeg + hfit.aimLowFarDeg * Mathf.Max(0f, 1f - Mathf.Max(0f, hfit.aimLowDistM) / Mathf.Max(distMeters, 0.5f));
                if (!isAds) farLow += hfit.aimLowHipExtraDeg * Mathf.Clamp01((distMeters - 5f) / 4f);   // v3i06: hip tracking sits lower
                // per-target vertical spread: degrees plus metres at the target (v3i05: the player's first-shot IQR is ~2x the bot's)
                float sdLow = hfit.aimLowSdDeg + Mathf.Atan2(Mathf.Max(0f, hfit.aimLowSdM), Mathf.Max(distMeters, 1.5f)) * Mathf.Rad2Deg;
                // never below the belt (~0.85 m under the chest): the player's lowest band median is -0.65 m past 40 m
                float maxLowFit = Mathf.Min(maxLowDeg, Mathf.Atan2(0.85f, d) * Mathf.Rad2Deg);
                return Mathf.Clamp(farLow + _aimLowNoiseZ * sdLow, -maxHighDeg, maxLowFit);
            }
            float scale = isAds ? (hfit != null ? hfit.aimHeightAdsScale : 0.14f) : 1.0f;
            return Mathf.Clamp((_aimHeightBiasDeg + 0.5f * MoodPitchDeg(Time.time)) * scale, -maxHighDeg, maxLowDeg);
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
            // 12-22 (user: "the llm bot currently doesnt look human enough", "Fine if it plays like me"): the model gives the orders of an LLM bot,
            // its hands, eyes and grenades are those of the fitted bot. Before, it ran on the oldest body, which no recording had shaped.
            bool humanArchetype = Archetype == BotArchetype.HumanLike || Archetype == BotArchetype.HumanFitted || Archetype == BotArchetype.LlmEnhanced;
            if (dumb || !humanArchetype || !useHumanFitProfile) return null;
            if (useInspectorFitOverride && inspectorFitProfile != null) return inspectorFitProfile;
            if (Archetype == BotArchetype.LlmEnhanced && PersonBody(Time.time) is HumanBehaviorProfile person) return person;   // one person of the population
            if (Archetype == BotArchetype.HumanLike) return HumanBehaviorProfileLoader.ResearchBaseline;
            if (HumanSubtype == HumanBotSubtype.ProAggressive) return HumanBehaviorProfileLoader.ProStyle;
            var current = HumanBehaviorProfileLoader.Current;
            return current != null && current.moodSec > 0f ? (_mood ??= new FitMood()).Of(current, Time.time) : current;
        }
        private FitMood _mood;      // 12-22: this bot's own copy of the profile, whose habits drift (moodSec > 0)
        private float MoodPitchDeg(float now) => _mood != null ? _mood.PitchDeg(now) : 0f;
        private float FitSkillFor(HumanBehaviorProfile fit, float tierF) => fit != null ? fit.TierSkillContinuous(tierF) : 1f;

        private void RefreshAdaptiveProfile(float now)
        {
            _isAdaptiveMode = AdaptiveOverride ?? (LR2Settings.BotDifficulty == 5);
            if (!_isAdaptiveMode) return;
            AdaptiveDifficultyTracker.TickSpectrum(now);
            if (CloseMatch.On && now >= _nextAdaptiveRefresh) CloseLevel = CloseMatch.LevelOf(this, now);
            if (_runtimeAdaptiveDiff == null)
            {
                _runtimeAdaptiveDiff = ScriptableObject.CreateInstance<BotDifficulty>();
                _runtimeAdaptiveDiff.hideFlags = HideFlags.HideAndDontSave;
            }
            if (now >= _nextAdaptiveRefresh)
            {
                _nextAdaptiveRefresh = now + 0.45f;
                AdaptiveDifficultyTracker.FillAdaptiveProfile(_runtimeAdaptiveDiff, difficulty, this);
            }
        }

        private void OnDestroy()
        {
            if (_runtimeAdaptiveDiff != null) Destroy(_runtimeAdaptiveDiff);
            if (_softDiff != null) Destroy(_softDiff);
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
            if (Soldier != null) Soldier.Died += OnOwnDeath;
            GameEvents.Killed += OnCombatantKilled;
        }

        private void OnDisable()
        {
            GameEvents.Killed -= OnCombatantKilled;
            if (Soldier != null) Soldier.Respawned -= OnRespawned;
            if (Soldier != null) Soldier.Died -= OnOwnDeath;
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

        private void OnCombatantKilled(KillEvent e)
        {
            if (Combatant == null || e.killer != Combatant || e.victim == null || e.victim == Combatant) return;
            // Ignore AimLab target drones so the bot can flick immediately to the next range drone.
            if (e.victim.Team == TeamId.Hostile) return;
            float now = Time.time;
            _postKillFireUntil = (_burstShotsLeft > 0 && now - _lastShotFiredAt < 0.25f) ? now + Random.Range(0.09f, 0.22f) : 0f;
            float killHold0 = Random.Range(0.42f, 0.68f);
            float killHold = killHold0;
            var kfit = ActiveFitProfile(false);
            // v3i16: with no new enemy in view the player keeps looking down the lane they just won for about a second
            RestAfterKill(kfit, e.victim, now);
            if (kfit != null && kfit.postKillHoldNoTargetMax > 0f)
            {
                var kbb = Blackboard;
                bool newEnemyInView = kbb != null && kbb.targetVisible && kbb.target != null && kbb.target != e.victim && kbb.target.IsAlive;
                if (!newEnemyInView) killHold = Random.Range(kfit.postKillHoldNoTargetMin, kfit.postKillHoldNoTargetMax);
                if (!newEnemyInView && kfit.postKillNoFwdProb > 0f && Random.value < kfit.postKillNoFwdProb)
                    _postKillNoFwdUntil = now + Random.Range(kfit.postKillNoFwdMinSec, Mathf.Max(kfit.postKillNoFwdMinSec, kfit.postKillNoFwdMaxSec));
            }
            _postKillHoldUntil = Mathf.Max(_postKillHoldUntil, now + killHold0);
            _postKillLookHoldUntil = Mathf.Max(_postKillLookHoldUntil, now + killHold);
            _postKillWasAds = Soldier != null && (Soldier.IsAiming || Soldier.AimBlend > 0.35f);
            _postKillAdsUntil = _postKillWasAds ? Mathf.Max(_postKillAdsUntil, now + Random.Range(0.22f, 0.36f)) : 0f;
            _postKillLookDir = Soldier != null && Soldier.AimDirection.sqrMagnitude > 0.01f ? Soldier.AimDirection.normalized : transform.forward;
        }

        private void OnOwnDeath(SoldierController s, DamageInfo info)
        {
            // only one bot at a time is let onto a link: a dead one must not keep a way through a wall occupied until he is back
            if (Agent != null && Agent.isActiveAndEnabled && Agent.isOnOffMeshLink) Agent.ResetPath();
        }

        /// <summary>Off the link: it is free for the next one. Warp, not ResetPath: after ResetPath the engine counts him on the floor behind the wall.</summary>
        private void LeaveLink()
        {
            Agent.Warp(transform.position);
            _nextRepath = 0f;
        }

        private void OnRespawned(SoldierController s)
        {
            Perception?.Clear();
            Brain?.Reset();
            _intent = default;
            // 12-14 spawn orientation: the player looks at the new place before turning (0.43 s) and stepping (0.70 s)
            _spawnLookHoldUntil = _spawnMoveHoldUntil = 0f;
            _lostViewHoldUntil = _lostNoFwdUntil = _lostFireUntil = _postKillNoFwdUntil = 0f;
            _sprintAfterShotDelay = 0.16f;
            _mood?.NewLife();
            ResetHabits();
            ResetFragments();
            var spawnFit = ActiveFitProfile(false);
            if (spawnFit != null && spawnFit.spawnLookDelayMean > 0f)
            {
                float lookHold = Mathf.Clamp(spawnFit.spawnLookDelayMean + Gauss() * spawnFit.spawnLookDelaySd, 0.2f, 1.2f);
                float moveAfter = Mathf.Clamp(spawnFit.spawnMoveAfterLookMean + Gauss() * spawnFit.spawnMoveAfterLookSd, 0f, 1.2f);
                _spawnLookHoldUntil = Time.time + lookHold;
                _spawnMoveHoldUntil = _spawnLookHoldUntil + moveAfter;
            }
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
            _burstShotsLeft = 0;
            _pressReleaseAt = _triggerReleaseAt = -1f;
            _prevFireOut = _pressPlannedRelease = false;
            _latchOffAt = _sprintBentSince = _belowSince = -1f;
            _sprintCommitUntil = _sprayRestDeg = 0f;
            _stringShots = 0;
            _reloadDrawYes = false;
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
            _postKillHoldUntil = _postKillAdsUntil = _postKillFireUntil = 0f;
            _postKillLookHoldUntil = 0f;
            _grenadeStopUntil = 0f;
            _routeAt[0] = _routeAt[1] = _occAt[0] = _occAt[1] = -1f;
            _routeOk[0] = _routeOk[1] = false;
            _postKillWasAds = false;
            _postKillLookDir = Vector3.zero;
            _prevBbTargetVisible = false;
            _prevBbTarget = null;
            _sprintExitCooldownUntil = 0f;
            _wasSprintingInput = false;
            _nextJumpAllowedAt = Time.time + Random.Range(10f, 30f);
            _correctiveSubmoveLimit = 5.2f;
            _corrChain = 0;
            _flickIsCorrection = false;
            _corrArmedCasual = false;
            _scanCorrPending = 0;
            _scanPriorPan = false;
            _emptyReloadForShotAt = -1f;
            _emptyReloadAt = 0f;
            _adsWantPrev = false;
            _adsHoldUntil = 0f;
            _adsHoldActive = false;
            _adsReRaiseAt = 0f;
            _adsLastWantAt = -99f;
            _adsSightsPrev = false;
            _adsTurnLatchUntil = 0f;
            _adsRaiseSettleUntil = 0f;
            _fightRollU = 0f;
            _fightForceStrip = false;
            _fightBack = false;
            _fightBackSide = false;
            _deliberateBackFrame = false;
            _backWantSince = -1f;
            _backLastWantAt = -99f;
            _backRunAlone = false;
            _lastSnapValid = false;
            _flickSplitSwipe = false;
            _fastReactPreAim = false;
            _mouseLiftDwellUntil = 0f;
            _aimReactUntil = 0f;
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
            bool visNow = Blackboard.targetVisible && Blackboard.target != null;
            bool decides = Mind != null && Mind.Step(now);   // an LLM bot with a mind thinks anew when he has decided something, not the moment somebody shows up
            if (decides || (visNow && (!_prevBbTargetVisible || Blackboard.target != _prevBbTarget) && (Mind == null || Mind.core == null)))
                _nextThink = 0f;
            _prevBbTargetVisible = visNow;
            _prevBbTarget = Blackboard.target;
            PollDirective(now);

            // Abort resupply immediately on the same frame if combat resumes or the targeted crate goes on cooldown.
            if (_intent.goal == BotGoal.Resupply &&
                (Blackboard.targetVisible || Blackboard.underFire || Blackboard.recentlyDamaged ||
                 _resupplyCrate == null || !_resupplyCrate.isActiveAndEnabled || !_resupplyCrate.IsReady ||
                 !NeedsStation(_resupplyCrate)))
            {
                _resupplyCrate = null;
                _nextThink = 0f;
            }

            if (now >= _nextThink)
            {
                _intent = Brain.Think(Blackboard, now - _lastThink);
                TryApplyDisengagedResupplyGoal(ref _intent, now);
                TryApplyNearbyPickupGoal(ref _intent, now);
                RecordGoalTransition(now);
                _lastThink = now;
                float thinkPeriod = IsDistantOffscreenThrottled ? thinkInterval * 2f : thinkInterval;
                _nextThink = now + thinkPeriod * Random.Range(0.85f, 1.15f);
            }
            bool reloadingNow = Soldier.IsReloading;
            if (reloadingNow && !_debugWasReloading) _debugReloadStart = now;
            else if (!reloadingNow) _debugReloadStart = -1f;
            _debugWasReloading = reloadingNow;

            _slideFrame = false;
            _deliberateBackFrame = false;
            bool aimLab = LR2.Game.MatchManager.IsAimLabActive;
            Vector3 worldMove = aimLab ? Vector3.zero : UpdateNavigation(now, dt);
            UpdateAim(ref input, worldMove, now, dt);
            UpdateCombatInputs(ref input, ref worldMove, now);
            if (aimLab)
            {
                _backWantSince = -1f;
                input.move = Vector2.zero;
                input.sprint = false;
                input.jump = false;
                input.crouch = false;
                input.crouchHold = false;
                input.prone = false;
                input.slide = false;
                input.grenade = false;
                _debugFiringInput = input.fire;
                _debugAdsInput = input.aim;
                _debugSprintInput = false;
                return;
            }

            Vector3 fwd = transform.forward, right = transform.right;
            input.move = Archetype == BotArchetype.DumbRobotic
                ? MachineWalk(worldMove)
                : Vector2.ClampMagnitude(new Vector2(Vector3.Dot(worldMove, right), Vector3.Dot(worldMove, fwd)), 1f);
            var fitMove = ActiveFitProfile(Archetype == BotArchetype.DumbRobotic);
            if (fitMove != null && fitMove.quantizeWasdInput)
            {
                float mag = input.move.magnitude;
                if (mag > 0.25f)
                {
                    float ang = Mathf.Atan2(input.move.y, input.move.x);
                    float snap = Mathf.Round(ang / (Mathf.PI * 0.25f)) * (Mathf.PI * 0.25f);
                    // v3i06: hysteresis, so a path that wobbles around a 22.5 deg boundary does not chatter the keys
                    bool nearCorner = Agent != null && Agent.hasPath && (Agent.steeringTarget - transform.position).sqrMagnitude < 6.25f;
                    if (fitMove.keyHysteresisDeg > 0f && _lastSnapValid && !nearCorner
                        && Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, _lastSnapAng * Mathf.Rad2Deg)) < 22.5f + Mathf.Min(fitMove.keyHysteresisDeg, 15f))
                        snap = _lastSnapAng;
                    _lastSnapAng = snap;
                    _lastSnapValid = true;
                    input.move = new Vector2(Mathf.Cos(snap), Mathf.Sin(snap));
                }
                else
                {
                    input.move = Vector2.zero;
                    _lastSnapValid = false;
                }
                // v3i21: short S taps are dropped and most S presses are S alone (the player backs off on purpose)
                if ((fitMove.backKeyMinSec > 0f || fitMove.backKeyAloneProb > 0f) && fitMove.fingers <= 0f && !_deliberateBackFrame &&
                    _intent.goal != BotGoal.Retreat && _intent.goal != BotGoal.Flank)
                {
                    if (input.move.y < -0.35f)
                    {
                        // review: a one-frame break in the wish does not restart the delay (0.1 s grace)
                        if (_backWantSince < 0f || now - _backLastWantAt > 0.1f)
                        {
                            _backWantSince = now;
                            _backRunAlone = fitMove.backKeyAloneProb > 0f && Random.value < fitMove.backKeyAloneProb;
                        }
                        _backLastWantAt = now;
                        if (now - _backWantSince < fitMove.backKeyMinSec)
                            input.move = Mathf.Abs(input.move.x) > 0.35f ? new Vector2(Mathf.Sign(input.move.x), 0f) : Vector2.zero;
                        else if (_backRunAlone && Mathf.Abs(input.move.x) > 0.35f)
                        {
                            // review: straight back only with room behind, else keep the diagonal the path asks for
                            Vector3 f = transform.forward; f.y = 0f;
                            if (f.sqrMagnitude > 1e-4f && !BackBlocked(f.normalized)) input.move = new Vector2(0f, -1f);
                        }
                    }
                }
            }
            bool highSprintProfile = fitMove != null && fitMove.fittedPlaystyle;
            // 12-14 lost-sight settle: no forward key until the player's push time; the strafe or a stand remains
            bool lostSettle = (now < _lostNoFwdUntil || now < _postKillNoFwdUntil) && !Blackboard.targetVisible && !(Soldier != null && Soldier.IsReloading)   // N: the player keeps moving through a reload
                              && (fitMove == null || fitMove.fingers <= 0f || fitMove.fightFeet <= 0f || _feetNow);   // his way goes on when the feet are not free (cover, retreat, an order)
            if (lostSettle && input.move.y > 0.35f)
                input.move = Mathf.Abs(input.move.x) > 0.35f ? new Vector2(Mathf.Sign(input.move.x), 0f) : Vector2.zero;
            if (fitMove != null && fitMove.fingers > 0f)
                input.move = Fingers(fitMove, input.move, Soldier.IsAiming || ((input.aim || input.fire) && now >= _sprintSightUntil), now, dt);
            bool fragKeys = FragmentKeys(fitMove, ref input, now, out bool fragSprint);
            float shotGrace = highSprintProfile ? (fitMove.sprintAfterShotMaxSec > 0f ? _sprintAfterShotDelay : 0.16f) : 0.75f;
            bool postCombatGrace = now < _postKillHoldUntil || (now - _lastOwnShotAt < shotGrace) || lostSettle;
            bool threatClose = fitMove != null
                ? (highSprintProfile
                    ? (Blackboard.target != null && Blackboard.targetVisible && Blackboard.targetDistance < 6.5f)
                    : ((Blackboard.target != null && Blackboard.TimeSinceSeen < 2.5f && Blackboard.targetDistance < 13.5f) ||
                       (Blackboard.hasNoise && now - Blackboard.noiseTime < 2.2f && Vector3.Distance(transform.position, Blackboard.noisePosition) < 12.5f)))
                : ((Blackboard.target != null && Blackboard.targetDistance < 16f) ||
                   (Blackboard.hasNoise && now - Blackboard.noiseTime < 3f && Vector3.Distance(transform.position, Blackboard.noisePosition) < 16f));
            bool microSprint = TryGetActiveMicroStep(now, out var sprintStep) && sprintStep.kind == BotMicroActionKind.SprintTo;
            bool urgentSprint = _intent.goal == BotGoal.Retreat || _intent.goal == BotGoal.Flank
                              || (_intent.goal == BotGoal.Hunt && highSprintProfile && Blackboard.targetDistance > 5.0f)
                              || (_intent.goal == BotGoal.Investigate && highSprintProfile && Agent != null && Agent.hasPath && Agent.remainingDistance > 4.5f && !Blackboard.targetVisible)
                              || (highSprintProfile && (_intent.goal == BotGoal.Patrol || _intent.goal == BotGoal.MoveTo) && Agent != null && Agent.hasPath && Agent.remainingDistance > 2.6f && !Blackboard.targetVisible);
            if (Mind != null && Mind.core != null && !_intent.allowSprint && _intent.goal != BotGoal.Retreat && _intent.goal != BotGoal.Flank) urgentSprint = false;   // his plan says walk
            bool noCombatSprintAllowed = _intent.allowSprint;
            // LR2_FPSAnimator_Generic only has straight-forward C_Rifle_Sprint_Fwd (no diagonal sprint clips), so
            // require forward-dominant input (prevents 45 deg diagonal sprint skating & 67.5 deg WASD chatter) and
            // block zero-speed sprint drops when pushed against a wall or during active combat / Killcam post-kill grace.
            bool forwardOnlyMove = highSprintProfile
                ? (input.move.y > 0.65f && Mathf.Abs(input.move.x) < 0.74f)
                : (input.move.y > 0.78f && Mathf.Abs(input.move.x) < 0.45f);
            bool stuckSlow = Soldier.Movement != null && Soldier.Movement.Speed < 1.15f && _stuckTimer > 0.25f;
            float engageSprintHold = fitMove != null && fitMove.sprintLostSightHoldSec >= 0f ? fitMove.sprintLostSightHoldSec : (highSprintProfile ? 0.75f : 2.0f);   // v3i29
            // review: the brain leaves Engage 0.7 s after sight is lost (Hunt takes over and sprints), so a set hold also covers Hunt
            bool holdGoal = _intent.goal == BotGoal.Engage || (fitMove != null && fitMove.sprintLostSightHoldSec >= 0f && _intent.goal == BotGoal.Hunt);
            bool inActiveEngage = holdGoal && Blackboard.target != null && Blackboard.TimeSinceSeen < engageSprintHold;
            bool wantSprint;
            if (fitMove != null)
            {
                if (now >= _nextNoCombatSprintRollAt)
                {
                    _nextNoCombatSprintRollAt = now + (highSprintProfile ? Random.Range(1.8f, 3.8f) : Random.Range(1.2f, 2.8f));
                    float sprintMult = SampleCurve(HumanSprintMultByTier, ContinuousTier);
                    float boost = highSprintProfile ? (_intent.allowSprint ? 5.6f : 3.8f) : (_intent.allowSprint ? 1.35f : 0.70f);
                    float p = Mathf.Clamp01(fitMove.sprintShareNoCombat * sprintMult * boost);
                    if (Mind != null) p = Mathf.Clamp01(p * Mind.SprintScale);
                    _noCombatSprintActive = Random.value < p;
                }
                noCombatSprintAllowed = urgentSprint || _noCombatSprintActive;
                bool canSprintNow = !Blackboard.targetVisible && !threatClose && !postCombatGrace && !inActiveEngage &&
                                    !stuckSlow && !input.aim && !input.fire && !input.reload && !input.crouch && !input.prone;
                bool canVisibleDash = highSprintProfile && Blackboard.targetVisible && !threatClose && !postCombatGrace &&
                                      !stuckSlow && !input.aim && !input.fire && !input.reload && !input.crouch && !input.prone &&
                                      (urgentSprint || (_noCombatSprintActive && Blackboard.targetDistance > 10.5f && now - _lastOwnShotAt > 0.45f && !_burstWantsAds));
                wantSprint = _slideFrame || ((((noCombatSprintAllowed || microSprint) && canSprintNow) || canVisibleDash) && forwardOnlyMove);
            }
            else
            {
                wantSprint = _slideFrame || ((noCombatSprintAllowed || microSprint) && !Blackboard.targetVisible && !threatClose &&
                                             !postCombatGrace && !inActiveEngage && !stuckSlow && forwardOnlyMove);
            }
            if (fitMove != null && !fragKeys && fitMove.sprintRunMedianSec > 0f)
                wantSprint = HoldDrawnSprint(fitMove, ref input, wantSprint, stuckSlow || lostSettle, now);
            if (fitMove != null && !fragKeys && fitMove.sprintSightTailMedianSec > 0f)
                wantSprint = SprintGoesOn(fitMove, ref input, wantSprint, stuckSlow, now);
            if (!_wasSprintingInput && wantSprint && !_slideFrame && now < _sprintExitCooldownUntil)
                wantSprint = false;
            if (fragKeys) wantSprint = fragSprint;
            if (_wasSprintingInput && !wantSprint)
                _sprintExitCooldownUntil = now + (highSprintProfile ? 0.15f : 0.40f);
            _wasSprintingInput = wantSprint;
            input.sprint = wantSprint;
            if (_adsHoldActive && !input.sprint && !_slideFrame && !input.reload) input.aim = true;   // v3i05 ADS min-hold
            if (fitMove != null && fitMove.jumpRatePerMin > 0f && now >= _nextJumpAllowedAt && !input.crouch && !input.prone && Soldier.Movement != null && Soldier.Movement.IsGrounded)
            {
                float meanGap = 60f / Mathf.Max(0.2f, fitMove.jumpRatePerMin) * LR2World.JumpHangScale;
                _nextJumpAllowedAt = now + Random.Range(0.45f, 1.55f) * meanGap;
                float combatJumpProb = LR2World.IsEarthDefault ? 0.36f : 0.36f * Mathf.Clamp01(LR2World.GravityScale + 0.15f);
                bool roomAbove = LR2World.IsEarthDefault || !Physics.Raycast(transform.position + Vector3.up * 1.8f, Vector3.up, 2.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                if (roomAbove && input.move.sqrMagnitude > 0.25f && (!Blackboard.targetVisible || Random.value < combatJumpProb))
                    input.jump = true;
            }
            // his gun is against a wall, so it neither fires nor aims, and his eyes are past the edge: a step back frees it, as for a player
            if (Soldier.WallBlocked && Blackboard.targetVisible && (input.fire || input.aim)) _wallBackUntil = now + 0.25f;
            if (now < _wallBackUntil)
            {
                Vector3 f = transform.forward; f.y = 0f;
                if (f.sqrMagnitude > 1e-4f) input.move = BackBlocked(f.normalized) ? new Vector2(input.move.x < 0f ? -1f : 1f, 0f) : new Vector2(0f, -1f);
                input.sprint = false;
            }
            // checks only (-lr2BotKnife <metres>): bots press F at an enemy this near, so that the knife stands in logs, replays and killcams
            if (KnifeWithin > 0f && LR2Edition.Research && Blackboard.targetVisible && Blackboard.targetDistance < KnifeWithin && now >= _nextKnifeTest)
            {
                input.melee = true;
                _nextKnifeTest = now + 2.5f;
            }
            if (LR2Execution.TestPress(Soldier, out float testYaw))
            {
                input = default;
                input.weaponSlot = -1;
                input.absoluteLook = input.snapLook = true;
                input.aimYaw = testYaw;
                input.melee = true;
            }
            // B442: during an execution the bot commits unless hit or another enemy is visible within 12 m (fair break-off).
            if (LR2Execution.IsAttacker(Soldier))
            {
                bool hit = Soldier.Health != null && now - Soldier.Health.LastDamageTime < 0.25f;
                var execVictim = LR2Execution.VictimOf(Soldier);
                bool otherThreat = Blackboard.target != null && Blackboard.target != execVictim && Blackboard.targetVisible && Blackboard.targetDistance < 12f;
                if (!hit && !otherThreat)
                {
                    input.move = Vector2.zero;
                    input.fire = false;
                    input.aim = false;
                    input.sprint = false;
                    input.reload = false;
                    input.grenade = false;
                    input.jump = false;
                    input.crouch = false;
                    input.prone = false;
                    input.slide = false;
                    input.melee = false;
                    _stuckTimer = 0f;
                }
            }
            _debugFiringInput = input.fire;
            _debugAdsInput = input.aim;
            _debugSprintInput = input.sprint;
            UpdateStuck(ref input, now, dt);
            if (now < _spawnMoveHoldUntil && _spawnThreatFree && !(fragKeys && fitMove.fragSpawnKeys))
            {
                // 12-14 spawn orientation: no keys until the player's first-step time; standing here is not being stuck
                input.move = Vector2.zero;
                input.sprint = false;
                input.jump = false;
                input.slide = false;
                _wasSprintingInput = false;
                _stuckTimer = 0f;
                _debugSprintInput = false;
            }
            DebounceKeys(fitMove, ref input, now);
            TryRollKey(ref input);
            _fragKeys = input.move;
        }

        private int _rollAsked = -1;

        /// <summary>Coming down from a height that would be a heavy landing, a bot presses crouch for a roll, the better ones more often.
        /// Once a fall; the choice is made from the fall's number, so the run of the other random numbers is as before.</summary>
        private void TryRollKey(ref SoldierInput input)
        {
            var move = Soldier != null ? Soldier.Movement : null;
            if (move == null || !LR2.Core.LR2MoveRules.Falls || move.State != SoldierMoveState.InAir || _rollAsked == move.LandCount) return;
            if (!move.LandingAhead(out float seconds, out float drop) || drop < LR2FallCurves.HeavyFrom || seconds >= 0.2f) return;
            _rollAsked = move.LandCount;
            uint hash = (uint)(GetHashCode() * 486187739 + move.LandCount * 1610612741);
            if (hash % 100u < (uint)Mathf.Clamp(20f + 18f * ContinuousTier, 0f, 90f)) input.crouch = true;
        }

        /// <summary>
        /// 12-22 B2: a sprint that has begun runs for at least its drawn time. Path corners (which turn the keys into a pure
        /// strafe for a moment) are sprinted through with the keys bent to the forward diagonal; a visible enemy does not end
        /// it before the first shot or the sights.
        /// </summary>
        private bool HoldDrawnSprint(HumanBehaviorProfile fit, ref SoldierInput input, bool wantSprint, bool blocked, float now)
        {
            if (!_wasSprintingInput)
            {
                if (wantSprint)
                {
                    _sprintCommitUntil = now + Mathf.Clamp(fit.sprintRunMedianSec * Mathf.Exp(fit.sprintRunSigma * Gauss()), 0.15f, 4f);
                    _sprintBentSince = -1f;
                }
                return wantSprint;
            }
            if (now >= _sprintCommitUntil) return wantSprint;
            if (blocked || input.fire || input.aim || input.reload || input.crouch || input.prone || _intent.throwGrenade ||
                input.move.sqrMagnitude < 0.25f || input.move.y < -0.35f)
            {
                _sprintCommitUntil = 0f;
                return wantSprint;
            }
            if (input.move.y > 0.65f && Mathf.Abs(input.move.x) < 0.74f)
            {
                _sprintBentSince = -1f;
                return true;
            }
            if (_sprintBentSince < 0f) _sprintBentSince = now;
            // review: in Engage the side keys are the fight strafe, not a path corner; and the bend must not lead off an edge
            if (_intent.goal == BotGoal.Engage || BentSprintBlocked(input.move.x) || now - _sprintBentSince > fit.sprintCornerMaxSec)
            {
                _sprintCommitUntil = 0f;
                return wantSprint;
            }
            input.move = Mathf.Abs(input.move.x) < 0.2f ? Vector2.up : new Vector2(Mathf.Sign(input.move.x) * 0.707f, 0.707f);
            return true;
        }

        /// <summary>Review 12-22: a navmesh edge (wall or drop) within 1.5 m, as in BackBlocked, on the forward diagonal of the bent keys.</summary>
        private bool BentSprintBlocked(float keyX)
        {
            Vector3 dir = transform.forward + transform.right * (Mathf.Abs(keyX) < 0.2f ? 0f : Mathf.Sign(keyX));
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f || !NavMesh.SamplePosition(transform.position, out var nh, 0.6f, NavMesh.AllAreas)) return false;
            return NavMesh.Raycast(nh.position, nh.position + dir.normalized * 1.5f, out _, NavMesh.AllAreas);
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
            bb.noGrenades = Archetype != BotArchetype.DumbRobotic && Soldier.GrenadesPerLife > 0 && Soldier.GrenadesLeft <= 0
                            && !LR2.Game.MatchManager.IsAimLabActive;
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
                bb.targetLastInfoTime = best.visible ? now : best.LastInfoTime;
                var senses = ActiveProfile;
                bb.targetLastSeenTime = !best.visible && senses != null && senses.heardIsNotSeen > 0f ? best.LastContactTime : bb.targetLastInfoTime;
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
            _fleeingDanger = false;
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
            if (LR2.World.LR2LevoDanger.Active && LR2.World.LR2LevoDanger.Leave(transform.position, ref hasDest, ref navDest)) _fleeingDanger = true;      // something large comes down there (12-22)
            else if (LR2.World.LR2BlastDanger.Active && LR2.World.LR2BlastDanger.Leave(transform.position, ref hasDest, ref navDest)) _fleeingDanger = true;      // B440: hissing barrel or burning tank
            else if (TryGetActiveMicroStep(now, out var mStep))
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
                if (Agent.isOnOffMeshLink)
                {
                    // not through the hole yet and the goal lies on this side: off the link, or he runs to its far end first
                    var here = Agent.currentOffMeshLinkData;
                    bool ThisSide(Vector3 p) => (p - here.startPos).sqrMagnitude < (p - here.endPos).sqrMagnitude;
                    if (here.valid && here.owner is LR2.World.CellWall && ThisSide(transform.position) && ThisSide(navDest)) LeaveLink();
                }
                _lastDestination = navDest;
                _nextRepath = now + 0.6f;
                if (NavMesh.SamplePosition(navDest, out var dest, 3f, NavMesh.AllAreas))
                    Agent.SetDestination(dest.position);
            }

            if (Agent.isOnOffMeshLink)
            {
                var link = Agent.currentOffMeshLinkData;
                Vector3 toEnd = link.endPos - transform.position, across = link.endPos - link.startPos;
                toEnd.y = across.y = 0f;
                // the wall took the link away under him (everything in it is zero then), or a fight has led him off it
                if (!link.valid || (link.owner is LR2.World.CellWall && toEnd.magnitude > across.magnitude + 1f))
                {
                    LeaveLink();
                    _lastSteer = Vector3.zero;
                    return Vector3.zero;
                }
                if (toEnd.magnitude < 0.6f)
                {
                    Agent.CompleteOffMeshLink();
                    LR2.World.CellWall.WalkedThrough(link.owner, name);
                }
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

        // 12-14 lost-sight settle, drawn once when the target leaves view (see the lostSight* knobs in HumanBehaviorProfile)
        private void BeginLostSightSettle(HumanBehaviorProfile fit, Combatant target, float now)
        {
            _lostViewHoldUntil = _lostNoFwdUntil = _lostFireUntil = 0f;
            if (fit == null || !fit.fittedPlaystyle || target == null || !target.IsAlive || Soldier == null || LR2.Game.MatchManager.IsAimLabActive) return;
            _lostTarget = target;
            bool fired = now - _lastShotFiredAt < 0.4f, firingAds = Soldier.IsAiming && (fired || fit.lostSightHoldAlways);
            if (firingAds && fit.lostSightAdsHoldMedianSec > 0f)
            {
                float hold = Mathf.Clamp(fit.lostSightAdsHoldMedianSec * Mathf.Exp(Gauss() * fit.lostSightAdsHoldSigma), 0.25f, 2.2f);
                _lostViewHoldUntil = now + hold;
                _lostViewHoldDir = Soldier.AimDirection;
                _flickActive = false;   // review F4: a flick under way would turn the view off the held direction
                _lostNoFwdUntil = _lostViewHoldUntil + Random.Range(fit.lostSightAdsFwdAfterMin, Mathf.Max(fit.lostSightAdsFwdAfterMin, fit.lostSightAdsFwdAfterMax));
                if (fit.lostSightAdsFireFrac > 0f)
                {
                    _lostFireUntil = now + Mathf.Clamp(hold * fit.lostSightAdsFireFrac, 0.24f, 1.3f);
                    // K: a timed press would end on its own schedule and cut the spray; the press lasts to the end of the lost-sight fire
                    if (fit.pressModel && _pressReleaseAt > 0f && _burstShotsLeft > 0) _pressReleaseAt = Mathf.Max(_pressReleaseAt, _lostFireUntil);
                }
            }
            else if ((!firingAds || (fit.lostSightFiringOnly && fit.lostSightAdsHoldMedianSec <= 0f)) && fit.lostSightSettleProb > 0f && (fired || !fit.lostSightFiringOnly)
                     && Random.value < fit.lostSightSettleProb)
            {
                _lostNoFwdUntil = now + Random.Range(fit.lostSightSettleMinSec, Mathf.Max(fit.lostSightSettleMinSec, fit.lostSightSettleMaxSec));
                _lostViewHoldDir = Soldier.AimDirection;
            }
            if (fit.fragLossFireSec > 0f) HoldTriggerAfterLoss(fit, now);
        }

        /// <summary>12-23, model claude-sonnet-5-6. The enemy goes out of sight while he fires: the finger stays down for a drawn time and the aim stays where the man was.
        /// Nothing about where he is now. The sights are not asked, unlike the hold above.</summary>
        private void HoldTriggerAfterLoss(HumanBehaviorProfile fit, float now)
        {
            if (!_prevFireOut || now - _lastShotFiredAt > 0.15f) return;
            float until = now + LogN(fit.fragLossFireSec, fit.fragLossFireSigma, 0.08f, 1.8f);
            if (until <= _lostFireUntil) return;          // the hold with the sights up lasts longer already
            _lostFireUntil = until;
            _lostViewHoldUntil = Mathf.Max(_lostViewHoldUntil, until);
            _lostNoFwdUntil = Mathf.Max(_lostNoFwdUntil, until);
            _lostViewHoldDir = Soldier.AimDirection;
            _flickActive = false;
            if (!fit.pressModel) return;
            _burstShotsLeft = 999;
            _pressReleaseAt = Mathf.Max(_pressReleaseAt, until);       // a timed press would end on its own schedule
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

        /// <summary>DUMB bots walk like a machine: turn on the spot to the heading of the path, then straight ahead; in a fight only straight at the target or not at all.</summary>
        private Vector2 MachineWalk(Vector3 worldMove)
        {
            worldMove.y = 0f;
            if (worldMove.sqrMagnitude <= 0.04f) return Vector2.zero;
            float goal = _machineHasHeading ? _machineHeading : Mathf.Atan2(worldMove.x, worldMove.z) * Mathf.Rad2Deg;
            float off = Mathf.Abs(Mathf.DeltaAngle(Soldier.Yaw, goal));
            return off <= (_machineHasHeading ? 1.5f : 30f) ? Vector2.up : Vector2.zero;
        }

        private const float MachineHeadingStepDeg = 9f;
        private float _machineHeading, _machineReadAt;
        private bool _machineHasHeading, _machineOnTarget;
        private Vector2 _machineAim;

        private void UpdateAimDumb(ref SoldierInput input, Vector3 worldMove, float now, float dt)
        {
            var bb = Blackboard;
            var d = ActiveDifficulty;
            Vector3 eye = Soldier.AimOrigin;
            Combatant target = _intent.target != null ? _intent.target : bb.target;
            bool engaging = _intent.goal == BotGoal.Engage || (bb.targetVisible && target != null && _intent.allowFire);
            float tierF = ContinuousTier;

            // Fixed constant reaction timer (no peripheral eccentricity curve, no 125ms velocity lead)
            if (bb.targetVisible && target != null)
            {
                if (target != _lastTarget || (!_wasVisible && now - _lostSightTime > 1.5f))
                {
                    _reactionReadyAt = now + SampleCurve(DumbFixedReactionSecByTier, tierF);
                    _useHead = d != null && Random.value < d.headshotChance;
                    _lastTarget = target;
                    _dumbNextErrorAt = 0f;
                }
            }
            if (_wasVisible && !bb.targetVisible) _lostSightTime = now;
            _wasVisible = bb.targetVisible;

            // 12-22 (user: "Make the dumb bot be even more robotic"): the view is a turret. In a fight the direction to the target is read
            // on a fixed clock and the view goes there at one constant rate and stops; on the way it holds the heading of the path, level.
            bool onTarget = engaging && target != null && bb.targetVisible;
            Vector3 flatMove = new Vector3(worldMove.x, 0f, worldMove.z);
            Vector3 lookPoint;
            bool hasLook = true;
            if (onTarget)
                lookPoint = _useHead ? target.HeadPosition : target.ChestPosition;
            else if (flatMove.sqrMagnitude > 0.04f)
            {
                float wish = Mathf.Atan2(flatMove.x, flatMove.z) * Mathf.Rad2Deg;
                if (!_machineHasHeading || Mathf.Abs(Mathf.DeltaAngle(_machineHeading, wish)) > MachineHeadingStepDeg) _machineHeading = wish;
                _machineHasHeading = true;
                lookPoint = eye + Quaternion.Euler(0f, _machineHeading, 0f) * Vector3.forward * 6f;
            }
            else if (_intent.hasLookPoint)
                lookPoint = new Vector3(_intent.lookPoint.x, eye.y, _intent.lookPoint.z);
            else
            {
                lookPoint = eye + transform.forward * 6f;
                hasLook = false;
            }
            if (onTarget || flatMove.sqrMagnitude <= 0.04f) _machineHasHeading = false;

            Vector2 desired = LR2Math.DirectionToYawPitch(lookPoint - eye);
            if (!onTarget) desired.y = 0f;

            // Rigid discrete cone jump every 0.62s calibrated per difficulty tier (no Perlin tremor, no wrist bow, no bell curve)
            if (now >= _dumbNextErrorAt)
            {
                _dumbNextErrorAt = now + 0.62f;
                float ang = Random.value * Mathf.PI * 2f;
                float rad = Mathf.Sqrt(Random.value) * SampleCurve(DumbAimConeDegByTier, tierF);
                _dumbErr = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
                _machineReadAt = 0f;
            }
            if (onTarget)
            {
                if (!_machineOnTarget || now >= _machineReadAt)
                {
                    _machineReadAt = now + SampleCurve(DumbAimReadSecByTier, tierF);
                    _machineAim = desired + _dumbErr;
                }
                desired = _machineAim;
            }
            _machineOnTarget = onTarget;

            float maxStep = SampleCurve(DumbSlewDegPerSecByTier, tierF) * dt;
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
        // wf46 patch B: true = skip the wide Engage look this frame (heard or teammate info only; see engageHeardLookSkipFrac)
        private bool SkipHeardOnlyLook(HumanBehaviorProfile fit, bool engaging, float now)
        {
            if (fit == null || fit.engageHeardLookSkipFrac <= 0f) return false;
            var best = Perception != null ? Perception.BestThreat : null;
            bool heardOnly = engaging && !Blackboard.targetVisible && best != null && now - best.lastSeenTime > fit.engageHeardLookOwnSeenSec;
            if (!heardOnly) { _heardEp = false; return false; }
            if (!_heardEp)
            {
                _heardEp = true;
                _heardAcc += Mathf.Clamp01(fit.engageHeardLookSkipFrac);
                _heardSkip = _heardAcc >= 1f;
                if (_heardSkip) _heardAcc -= 1f;
            }
            return _heardSkip;
        }

        private void UpdateAim(ref SoldierInput input, Vector3 worldMove, float now, float dt)
        {
            if (Archetype == BotArchetype.DumbRobotic)
            {
                UpdateAimDumb(ref input, worldMove, now, dt);
                return;
            }

            _aimTurnLeftDeg = 0f;
            _aimTurnRateDps = 0f;
            var bb = Blackboard;
            var d = ActiveDifficulty;
            HumanBehaviorProfile fit = ActiveFitProfile(false);
            float tierF = ContinuousTier;
            float fitSkill = FitSkillFor(fit, tierF);

            Vector3 eye = Soldier.AimOrigin;
            Combatant target = _intent.target != null ? _intent.target : bb.target;
            bool engaging = _intent.goal == BotGoal.Engage || (bb.targetVisible && target != null && _intent.allowFire);
            WatchView(now);

            // Decay burst fatigue and combat stress smoothly; rise when firing or under incoming bullets
            _sprayHeat = Mathf.MoveTowards(_sprayHeat, 0f, dt * 0.95f);
            float stressTarget = bb.recentlyDamaged ? 1f : (bb.underFire ? 0.65f : 0f);
            _combatStress = Mathf.MoveTowards(_combatStress, stressTarget, dt * (stressTarget > _combatStress ? 5.0f : 0.7f));

            // B183 E1/E2: visuomotor reaction latency with fast primed continuation & calibrated fresh acquisition floor
            float velLag = fit != null ? Mathf.Max(0.05f, fit.trackingLagSec) : 0.125f;
            if (bb.targetVisible && target != null)
            {
                bool reacquire = target != _lastTarget || !_wasVisible;
                if (target != _lastTarget || (!_wasVisible && now - _lostSightTime > 0.5f))
                {
                    float floorSec = fit != null ? fit.reactionFloorSec : 0.155f;
                    float reactScale = SampleCurve(HumanReactMultByTier, tierF);
                    float baseReact = fit != null
                        ? Mathf.Exp(fit.reactMu + fit.reactSigma * Gauss()) * reactScale
                        : (d != null ? d.RandomReaction() : 0.4f);
                    float eccDeg = Vector3.Angle(Soldier.AimDirection, (target.ChestPosition - eye));
                    float eccFactor = Mathf.Lerp(0.85f, 1.28f, Mathf.Clamp01(eccDeg / 115f));
                    bool highFit = fit != null && fit.fittedPlaystyle;
                    bool sameTargetQuickRepeek = highFit && target == _lastTarget && (now - _lostSightTime < 2.4f) && eccDeg < 42f;
                    bool midFightSwitch = highFit && (now - _lastOwnShotAt < 1.65f) && eccDeg < 34f;
                    bool primedContinuation = (sameTargetQuickRepeek || midFightSwitch) && tierF >= 2.2f;
                    // 12-23: with the new adaptive rule a small step over level 2.2 no longer brings these instant shots all at once
                    bool fastPreAim = highFit && tierF >= 2.2f && (!CloseMatch.On || Random.value < Mathf.Clamp01((tierF - 2.0f) / 1.2f)) && (primedContinuation || (eccDeg < 22f && Random.value < fit.unprimedFastPreAimProb));
                    if (fit != null && target == _lastTarget && now - _lostSightTime < 2.2f && eccDeg < 18f)
                        baseReact *= 0.68f;
                    bool primed = (now - _lastOwnShotAt < 1.0f) || eccDeg < 15f;
                    _lastTargetAcquireAt = now;
                    if (fit != null)
                        _burstPauseUntil = Mathf.Min(_burstPauseUntil, now + 0.02f);
                    if (fastPreAim)
                    {
                        _fastReactPreAim = true;
                        _aimReactUntil = now;
                        _reactionReadyAt = now + Random.Range(0.022f, 0.058f);
                    }
                    else
                    {
                        _fastReactPreAim = false;
                        _aimReactUntil = highFit
                            ? now + (eccDeg > 16f ? Random.Range(0.14f, 0.30f) : Random.Range(0.06f, 0.14f))
                            : now;
                        float minReact = fit != null ? Mathf.Max(0.175f, floorSec) : 0.145f;
                        float maxReact = highFit ? (primed ? 0.65f : 1.08f) : (primed ? 0.52f : 0.68f);
                        if (tierF < 0f) maxReact *= 1f - 0.4f * tierF;
                        float primedScale = (fit != null && primed) ? 0.82f : 1.00f;
                        _reactionReadyAt = now + Mathf.Clamp(baseReact * eccFactor * primedScale, minReact, maxReact);
                    }
                    if (fit != null && highFit) { NoticeLater(fit, target, now); AimOnset(fit, now); }
                    _reactionReadyAt = Mathf.Max(_reactionReadyAt, FirstRoundNotBefore(fit, bb.targetDistance, now));
                    _aimError = d != null ? d.initialAimError : 4f;
                    float hsProb = fit != null
                        ? Mathf.Clamp(fit.headshotProb * SampleCurve(HumanHeadshotMultByTier, tierF), 0.04f, 0.42f)
                        : (d != null ? d.headshotChance : 0.08f);
                    if (tierF < 0f) hsProb *= Mathf.Max(0f, 1f + 2f * tierF);      // no head shots by plan from level -0.5 down
                    _useHead = Random.value < hsProb;
                    _aimLowNoiseZ = fit == null ? 0f : (fit.aimLowSdM > 0f ? Mathf.Clamp(Gauss(), -2f, 2f) : Gauss());
                    _flickActive = false;
                    _stillHoldUntil = 0f;
                    _lookHoldUntil = 0f;
                    _correctiveSubmoveLimit = 5.2f;
                    _hasTrackSample = false;
                    _nextTrackSampleAt = now;
                    _onTargetEnteredAt = -1f;
                    _triggerDelayUntil = 0f;
                    _onTargetPreFire = fastPreAim || Random.value < (fit != null ? fit.preFireRate : 0.27f);
                    if (target != _lastTarget) _perceivedTargetVel = Vector3.zero;
                }
                else if (reacquire && fit != null)
                {
                    _lastTargetAcquireAt = now;
                    _burstPauseUntil = Mathf.Min(_burstPauseUntil, now + 0.02f);
                    bool highFit = fit.fittedPlaystyle && tierF >= 2.2f;
                    _fastReactPreAim = highFit && Random.value < 0.55f;
                    _aimReactUntil = now;
                    float reFloor = _fastReactPreAim ? Random.Range(0.055f, 0.110f) : Mathf.Max(0.165f, fit.reactionFloorSec);
                    _reactionReadyAt = Mathf.Max(_reactionReadyAt, now + reFloor);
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
            if (_wasVisible && !bb.targetVisible)
            {
                _lostSightTime = now;
                BeginLostSightSettle(fit, target, now);
            }
            else if (bb.targetVisible) _lostViewHoldUntil = _lostNoFwdUntil = _lostFireUntil = 0f;
            // review F4 (Gemini 12-14): the settle ends when that enemy dies or the bot's target changes
            else if (_lostNoFwdUntil > 0f && (_lostTarget == null || !_lostTarget.IsAlive || (bb.target != null && bb.target != _lostTarget)))
                _lostViewHoldUntil = _lostNoFwdUntil = _lostFireUntil = 0f;
            _wasVisible = bb.targetVisible;
            if (TurnWaitsForKill(fit, now)) engaging = false;   // he still looks at the man he has just hit
            bool lookGoesOn = LookGoesOn(fit, now);
            if (lookGoesOn) engaging = false;                   // he has not noticed him yet: the look on the way goes on
            bool looksForHim = fit != null && fit.scanAfterLossSec > 0f && now < _lostNoFwdUntil && !bb.targetVisible;
            if (looksForHim) engaging = false;                  // an enemy has just gone out of sight: he looks for him from where he is, not along the way to him

            Vector3 pathDir = Vector3.zero;
            int nCorners = NavCorners();
            if (nCorners >= 2)
            {
                Vector3 toC1 = _cornerBuf[1] - eye;
                toC1.y = 0f;
                if (fit != null && nCorners >= 3 && toC1.magnitude < 3.5f)
                {
                    Vector3 toC2 = _cornerBuf[2] - eye;
                    toC2.y = 0f;
                    if (toC2.sqrMagnitude > 0.25f && toC1.sqrMagnitude > 0.01f)
                        toC1 = Vector3.Lerp(toC1.normalized, toC2.normalized, 1f - Mathf.Clamp01(toC1.magnitude / 3.5f));
                }
                if (toC1.sqrMagnitude < 0.25f && worldMove.sqrMagnitude > 0.01f) toC1 = worldMove;
                if (toC1.sqrMagnitude > 0.01f) pathDir = toC1.normalized;
            }
            bool hasPathDir = pathDir.sqrMagnitude > 0.01f;
            bool rushingOffCombat = fit != null && !engaging && !looksForHim && !bb.targetVisible && _intent.goal != BotGoal.HoldPosition
                                    && (_noCombatSprintActive || _intent.allowSprint)
                                    && Agent != null && Agent.hasPath && Agent.remainingDistance > 2.0f;
            bool skipWideLookWhileSprinting = rushingOffCombat && _noCombatSprintActive && fit.fittedPlaystyle;
            if (!skipWideLookWhileSprinting && rushingOffCombat && _intent.hasLookPoint && hasPathDir)
            {
                Vector3 toIntent = _intent.lookPoint - eye;
                toIntent.y = 0f;
                if (toIntent.sqrMagnitude > 0.01f && Vector3.Angle(pathDir, toIntent) > 42f)
                    skipWideLookWhileSprinting = true;
            }

            Vector3 lookPoint;
            bool hasLook = true;
            // v3i16 (postKillHoldFix): only a NEW enemy in view ends the hold; a remembered or heard target used to cancel it at
            // once and swing the view through the wall toward that target's last known spot
            bool holdBlockedByEngage = fit != null && fit.postKillHoldFix > 0f ? (engaging && bb.targetVisible) : engaging;
            bool holdingPostKillAim = !holdBlockedByEngage && now < PostKillViewUntil(fit) && _postKillLookDir.sqrMagnitude > 0.01f;
            // 12-14: the aim stays where the enemy left view (BeginLostSightSettle); a throw's arc or an enemy in view ends it
            bool holdingLostAim = !holdingPostKillAim && (now < _lostViewHoldUntil || (looksForHim && now - _lastOwnShotAt <= fit.scanAfterShotSec)) && !bb.targetVisible && !_intent.throwGrenade && !Soldier.IsReloading
                                  && _lostViewHoldDir.sqrMagnitude > 0.01f;
            if (engaging && target != null && bb.targetVisible)
            {
                Vector3 aimPoint = _useHead ? target.HeadPosition : target.ChestPosition;
                float leadT = 0.055f;
                aimPoint += _perceivedTargetVel * leadT; // human lagged velocity lead (trailing-edge misses on counter-strafe)
                if (!LR2World.IsEarthDefault)
                {
                    // B430: compensate for ballistic drop and airborne low-g vertical arc using the same world rules.
                    if (Mathf.Abs(_perceivedTargetVel.y) > 0.8f)
                        aimPoint.y -= 0.5f * LR2World.ScaleSoldierGravity(17f) * leadT * leadT;
                    var gun = Soldier != null ? Soldier.ActiveFirearm : null;
                    if (gun != null && gun.Definition != null)
                    {
                        var path = BulletPath.For(gun.Definition, gun.IsSuppressed);
                        if (!path.Straight)
                        {
                            float dist = Vector3.Distance(eye, aimPoint);
                            aimPoint.y -= path.Rise(dist);
                        }
                    }
                }
                lookPoint = aimPoint;
            }
            else if (holdingPostKillAim)
            {
                // Natural human follow-through after a kill: hold the killing sightline briefly instead of snapping down.
                lookPoint = eye + _postKillLookDir * 12f;
            }
            else if (holdingLostAim)
            {
                lookPoint = eye + _lostViewHoldDir * 12f;
            }
            else if (_intent.hasLookPoint && !skipWideLookWhileSprinting && !SkipHeardOnlyLook(fit, engaging, now))
            {
                lookPoint = _intent.lookPoint;
                // v3i16 (occludedLookToRoute): a look point behind a wall (last known spot, noise, flank target) becomes the
                // last corner the bot can see on the nav route toward it, i.e. where that enemy would come out
                if (fit != null && fit.occludedLookToRoute > 0f && !(engaging && bb.targetVisible) && !_intent.throwGrenade
                    && LookPointOccluded(0, eye, _intent.lookPoint, now))
                {
                    if (RouteCornerToward(0, eye, _intent.lookPoint, now, out Vector3 corner)) lookPoint = corner;
                    else if (hasPathDir) { lookPoint = eye + pathDir * 8f; lookPoint.y = eye.y - 0.12f; }
                }
                Vector3 flat = lookPoint - eye;
                flat.y = 0f;
                float horiz = flat.magnitude;
                if (!engaging && horiz < 3f)
                {
                    if (now >= _nextGlanceAt)
                    {
                        _nextGlanceAt = now + (fit != null ? Random.Range(1.6f, 3.4f) + HumanPause(0.3f) : 0.45f + HumanPause());
                        _glanceOffsetYaw = NextScanOffset(fit != null ? 45f : 78f);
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
            else if (hasPathDir)
            {
                if (rushingOffCombat)
                {
                    _glanceOffsetYaw = 0f;
                }
                else if (now >= _nextGlanceAt)
                {
                    _nextGlanceAt = now + (fit != null ? Random.Range(1.8f, 3.8f) : 0.6f + HumanPause(0.5f));
                    float gProb = fit != null ? 0.35f : 0.55f;
                    float gMax = fit != null ? 26f : 32f;
                    _glanceOffsetYaw = Random.value < gProb ? Mathf.Clamp(Gauss() * 14f, -gMax, gMax) : 0f;
                }
                Vector3 lookDir = Quaternion.AngleAxis(_glanceOffsetYaw, Vector3.up) * pathDir;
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
            bool throwing = fit != null && now < _throwArcUntil;
            if (throwing) desired = new Vector2(_throwYaw, _throwPitch);
            else if (fit != null)
            {
                if (engaging && target != null && bb.targetVisible && !_useHead && target.Team != TeamId.Hostile)
                {
                    desired.y = Mathf.Clamp(desired.y + AppliedAimHeightBiasDeg(bb.targetDistance, Soldier != null && Soldier.IsAiming), -80f, 80f);
                }
                else if (!engaging && !holdingPostKillAim && !holdingLostAim && !LR2.Game.MatchManager.IsAimLabActive)
                {
                    // B183 P2.7: natural downward pitch ~3.5 deg with ~4 deg terrain/attention wander instead of dead-flat horizon lock
                    float pitchWander = (Mathf.PerlinNoise(now * 0.42f, _noiseSeed + 17f) - 0.5f) * 2f * fit.offCombatPitchSdDeg;
                    float targetDown = Mathf.Clamp(_offCombatPitchBiasDeg + pitchWander + MoodPitchDeg(now), -6f, 18f);
                    desired.y = hasLook ? Mathf.Clamp(desired.y + targetDown, -45f, 45f) : targetDown;
                }
                else if (engaging && !bb.targetVisible && !holdingPostKillAim && !holdingLostAim && fit.engageUnseenPitchFrac > 0f
                         && !_intent.throwGrenade && !LR2.Game.MatchManager.IsAimLabActive)   // a throw's arc is aimed on purpose
                {
                    // v3i24: hunting an enemy out of view, the player looks 2-3 deg lower than the bot (walking pitch p50 3.7-5.0
                    // vs 1.6-2.0 deg within 3 s of a sighting, 85 % of their walking time); the off-combat look-down, scaled
                    float pitchWander = (Mathf.PerlinNoise(now * 0.42f, _noiseSeed + 17f) - 0.5f) * 2f * fit.offCombatPitchSdDeg;
                    float targetDown = Mathf.Clamp(_offCombatPitchBiasDeg + pitchWander + MoodPitchDeg(now), -6f, 18f) * fit.engageUnseenPitchFrac;
                    desired.y = hasLook ? Mathf.Clamp(desired.y + targetDown, -45f, 45f) : targetDown;
                }
            }
            else if (!hasLook)
            {
                desired.y = Mathf.Lerp(Soldier.Pitch, 0f, 0.05f);
            }

            if (fit != null && fit.reloadLookAsideProb > 0f) desired.x += ReloadLookAside(fit, bb.targetVisible, now);

            // B206: the player's roaming look-around (fast pans with some dy, short holds, view well off the run direction)
            bool scanMode = fit != null && fit.scanLook && fit.fittedPlaystyle && !engaging && (!bb.targetVisible || lookGoesOn)
                            && !holdingPostKillAim && !holdingLostAim && !throwing && !LR2.Game.MatchManager.IsAimLabActive && now - _lastOwnShotAt > (now < _lookOnUntil ? 0.02f : fit.scanAfterShotSec);
            if (!scanMode) { _scanActive = false; _scanMoving = false; _scanSplitPending = false; }
            // 12-14 spawn orientation: with no threat the view rests until the hold ends; the scan restarts from the yaw it
            // has then, so its first pan is the orienting turn. A target, a shot or a fight ends scan mode and the hold with it.
            // review F2 (Gemini 12-14): a hit, a near miss or the end of scan mode ends both holds for this life
            if (_spawnMoveHoldUntil > 0f && (!scanMode || bb.underFire || bb.recentlyDamaged)) _spawnLookHoldUntil = _spawnMoveHoldUntil = 0f;
            bool spawnLookHold = scanMode && now < _spawnLookHoldUntil;
            _spawnThreatFree = scanMode;
            if (spawnLookHold) { _scanActive = false; _scanMoving = false; _scanSplitPending = false; }
            bool scanSprint = scanMode && rushingOffCombat && _noCombatSprintActive;
            float scanBasePitch = desired.y;
            bool fragLook = FragmentsStep(fit, throwing, lookGoesOn, now, dt, out float fragYaw, out float fragPitch);     // 12-22: played from the player's recordings (BotController.Fragments.cs); off: false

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
                // M (12-14): under trackNearNoiseM the player re-aims less often and lets the error grow (runs under 8 m, sights down: error p90 24 deg
                // against 16 for the bots, and half the 0.5-4 Hz yaw power share at 1-2 Hz); both knobs ease to the old values with range
                float nearT = Mathf.Clamp01((lookPoint - eye).magnitude / Mathf.Max(0.1f, fit.trackNearNoiseM));
                float resampleErrDeg = Mathf.Lerp(fit.trackNearResampleErrDeg, 8.5f, nearT);
                if (!_hasTrackSample || angularDist > resampleErrDeg || now >= _nextTrackSampleAt)
                {
                    _hasTrackSample = true;
                    Vector3 toTgt = lookPoint - eye;
                    float tDist = Mathf.Max(2f, toTgt.magnitude);
                    Vector3 tFwd = toTgt / tDist;
                    Vector3 tRight = Vector3.Cross(Vector3.up, tFwd);
                    tRight = tRight.sqrMagnitude > 1e-4f ? tRight.normalized : transform.right;
                    Vector3 tUp = Vector3.Cross(tFwd, tRight);

                    float metricYawDeg = Mathf.Atan2(SampleCurve(TrackingLateralNoiseMetersByTier, tierF), tDist) * Mathf.Rad2Deg;
                    float metricPitchDeg = Mathf.Atan2(SampleCurve(TrackingVerticalNoiseMetersByTier, tierF), tDist) * Mathf.Rad2Deg;
                    float ySd = Mathf.Clamp(Mathf.Max(metricYawDeg, SampleCurve(TrackingYawNoiseFloorDegByTier, tierF)) +
                                             _aimError * SampleCurve(TrackingYawNoiseErrorScaleByTier, tierF), 0.35f, 6.5f);
                    float pSd = Mathf.Clamp(Mathf.Max(metricPitchDeg, SampleCurve(TrackingPitchNoiseFloorDegByTier, tierF)) +
                                             _aimError * SampleCurve(TrackingPitchNoiseErrorScaleByTier, tierF), 0.22f, 3.8f);
                    // v3i29: hip (sights not up) scales the base noise; applied before the far term so the two do not compound
                    if (fit.hipFireTrackNoiseScale != 1f && Soldier != null && !Soldier.IsAiming)
                    {
                        ySd *= fit.hipFireTrackNoiseScale;
                        pSd *= fit.hipFireTrackNoiseScale;
                    }
                    // v3i29: noise grows with range past trackNoiseFarStartM (player far err50 is 2-3x the bot's); no extra Random draws
                    if (fit.trackNoiseFarGainDegPerM > 0f || fit.trackPitchFarGainDegPerM > 0f)
                    {
                        float farM = Mathf.Max(0f, tDist - fit.trackNoiseFarStartM);
                        if (farM > 0f)
                        {
                            if (fit.trackNoiseFarGainDegPerM > 0f) ySd = Mathf.Min(ySd + fit.trackNoiseFarGainDegPerM * farM, 12f);
                            if (fit.trackPitchFarGainDegPerM > 0f) pSd = Mathf.Min(pSd + fit.trackPitchFarGainDegPerM * farM, 6f);
                        }
                    }
                    // v3i33: close range step noise is smaller (no Random calls; 1 = old)
                    if (fit.trackNearNoiseScale != 1f && tDist < fit.trackNearNoiseM)
                    {
                        float nearF = Mathf.Lerp(fit.trackNearNoiseScale, 1f, Mathf.Clamp01(tDist / Mathf.Max(0.1f, fit.trackNearNoiseM)));
                        ySd *= nearF;
                        pSd *= nearF;
                    }
                    float yOff = Gauss() * ySd;
                    float pOff = Gauss() * pSd;
                    _sampledTrackDesired = new Vector2(desired.x + yOff, Mathf.Clamp(desired.y + pOff, -82f, 82f));

                    float velMatch = Mathf.Clamp(fit.trackingVelMatch * Mathf.Lerp(0.80f, 1.25f, Mathf.Clamp01(tierF / 4f)), 0.30f, Mathf.Max(0.30f, fit.trackingVelMatchMax));
                    if (fit.trackVelMatchFastGain > 0f)
                    {
                        float angSpdDegS = Mathf.Abs(Mathf.Atan2(Vector3.Dot(_perceivedTargetVel, tRight), tDist)) * Mathf.Rad2Deg;
                        velMatch = Mathf.Min(velMatch + fit.trackVelMatchFastGain * Mathf.Clamp01((angSpdDegS - 6f) / 8f),
                                             Mathf.Max(velMatch, fit.trackVelMatchFastMax));
                    }
                    if (fit.trackVelMatchSd > 0f) velMatch *= Mathf.Clamp(1f + fit.trackVelMatchSd * Gauss(), 0.3f, 1.7f);
                    float vRight = Vector3.Dot(_perceivedTargetVel, tRight) * velMatch;
                    float vUp = Vector3.Dot(_perceivedTargetVel, tUp) * velMatch;
                    _trackYawRate = Mathf.Clamp(Mathf.Atan2(vRight, tDist) * Mathf.Rad2Deg, -90f, 90f);
                    _trackPitchRate = Mathf.Clamp(-Mathf.Atan2(vUp, tDist) * Mathf.Rad2Deg, -45f, 45f);

                    float reaimGap = Random.Range(fit.trackingReaimMinSec, fit.trackingReaimMaxSec);
                    if (fit.trackNearReaimMult != 1f) reaimGap *= Mathf.Lerp(fit.trackNearReaimMult, 1f, nearT);
                    if (fit.sprayReaimSec > 0f && now - _lastShotFiredAt < 0.25f) reaimGap = LogN(fit.sprayReaimSec, 0.5f, 0.1f, 2f);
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
            bool sightsFirst = !_flickActive && TurnWaitsForSights(fit, scanMode ? 180f : angularDist, now);
            if (sightsFirst) rawYawErr = rawPitchErr = 0f;   // the hand rests until the sights are down
            // v3i23 review: in scan mode rawYawErr is the offset to the path, not a turn under way; use the pan in progress
            _aimTurnLeftDeg = scanMode ? (_scanMoving ? Mathf.Abs(Mathf.DeltaAngle(_aimYaw, _scanToYaw)) : 0f) : Mathf.Abs(rawYawErr);

            // Start a ballistic primary submovement when snapping onto a distant angle (B195: separate calm casual look threshold & cooldown)
            bool isCasualNow = !LegacyAim && !(engaging && bb.targetVisible && target != null);
            // v3i05 r2: an armed correction that was not needed expires (it used to stay armed for seconds and fire later
            // as a sudden mini-flick mid-spray)
            if (_correctiveSubmoveLimit < 5f && fit != null && fit.correctionMinGoalDeg < 10f && now > _corrArmedUntil)
                _correctiveSubmoveLimit = 5.2f;
            bool casualCorrArmed = _correctiveSubmoveLimit < 5f && _corrArmedCasual;
            float flickTriggerDeg = (fit != null && isCasualNow && !casualCorrArmed) ? 22.0f : _correctiveSubmoveLimit;
            // N (12-14): a target that crosses the view is followed with a lag of rate x trackingLagSec; with the fixed 5.2 deg limit that lag
            // set off a small flick every 0.17 s (stop, fall behind, flick). The limit grows with the pursuit rate.
            if (fit != null && fit.flickTrigPerDegS > 0f && !isCasualNow && _hasTrackSample)
                flickTriggerDeg += Mathf.Abs(_trackYawRate) * fit.flickTrigPerDegS;
            if (!scanMode && !fragLook && !sightsFirst && !_flickActive && angularDist > flickTriggerDeg && now >= _nextFlickAllowedAt && now >= _mouseLiftDwellUntil && (isCasualNow || now >= _aimReactUntil))
            {
                _flickIsCorrection = _correctiveSubmoveLimit < 5f;
                _correctiveSubmoveLimit = 5.2f;
                bool highFit = fit != null && fit.fittedPlaystyle;
                _flickCasual = isCasualNow; // looking around, not acquiring someone
                _flickSplitSwipe = highFit && !_flickCasual && angularDist > 112.0f;
                float plannedYawErr = instYawErr;
                float plannedPitchErr = instPitchErr;
                float plannedDist = angularDist;
                if (_flickSplitSwipe)
                {
                    float swipeFrac = Mathf.Clamp(Random.Range(66f, 84f) / Mathf.Max(1f, angularDist), 0.45f, 0.80f);
                    plannedYawErr *= swipeFrac;
                    plannedPitchErr *= swipeFrac;
                    plannedDist = Mathf.Sqrt(plannedYawErr * plannedYawErr + plannedPitchErr * plannedPitchErr);
                }
                _flickPart = highFit && fit.flickPartMinDeg > 0f && !_flickCasual && !_flickSplitSwipe && !_flickIsCorrection && angularDist > fit.flickPartMinDeg;
                if (_flickPart)
                {
                    float share = Random.Range(fit.flickPartMinFrac, fit.flickPartMaxFrac);
                    plannedYawErr *= share;
                    plannedPitchErr *= share;
                    plannedDist *= share;
                }
                float targetDist = target != null ? Mathf.Max(1.5f, bb.targetDistance) : 12f;
                float halfWidthDeg = Mathf.Atan2(_useHead ? 0.16f : 0.34f, targetDist) * Mathf.Rad2Deg;
                float id = Mathf.Log(1f + plannedDist / Mathf.Max(0.4f, halfWidthDeg), 2f); // Fitts's ID = log2(D/W + 1)
                float skillScale = Mathf.Clamp(7.5f / Mathf.Max(2.5f, w), 0.62f, 1.55f);
                float rawFitDur = fit != null ? (fit.fittsA + fit.fittsB * id) / fitSkill : 0.15f;
                if (highFit && !_flickCasual) rawFitDur *= Mathf.Exp(0.22f * Gauss());
                float fittsT = fit != null
                    ? Mathf.Clamp(rawFitDur, 0.058f, 0.44f)
                    : Mathf.Clamp((0.065f + 0.042f * id) * skillScale, 0.085f, 0.38f);
                _flickDuration = (_flickCasual && !_flickIsCorrection)
                    ? (fit != null && fit.casualFlickMainSeq > 0f ? CasualMainSeqDuration(fit, angularDist) : HumanLookDuration(angularDist, w))
                    : fittsT;   // corrections are ballistic
                _flickStartTime = now;
                _flickStartYaw = _aimYaw;
                _flickStartPitch = _aimPitch;

                // Meyer (1988) / van Beers (2004) / Aim Lab anisotropic flick endpoint ellipse aligned to flick direction (ux, uy)
                float invDist = 1f / Mathf.Max(0.001f, plannedDist);
                float ux = plannedYawErr * invDist;
                float uy = plannedPitchErr * invDist;
                float nx = -uy;
                float ny = ux;
                float composure = d != null ? d.composure : 0.25f;
                float alongCoef = fit != null ? fit.sigmaAlongFactor / fitSkill : 0.045f * skillScale;
                float sdnSigma = Mathf.Clamp(plannedDist * (alongCoef + 0.040f * _combatStress * (1f - composure)), 0.45f, 9.5f);
                // B183 E1 / B195 / iter17: baseline undershoot + amplitude-bucketed right-skewed overshoot whip envelope
                float muAlong = (highFit ? -0.020f : (fit != null ? Mathf.Lerp(-0.06f, -0.02f, _combatStress) : Mathf.Lerp(-0.075f, 0.035f, _combatStress))) * plannedDist;
                float overBase = fit != null ? fit.overshootRate : (d != null ? d.overshootChance : 0.16f);
                float overChance = (highFit && plannedDist > 38.0f) ? Mathf.Max(overBase, 0.84f) : overBase * Mathf.Lerp(1f, 1.35f, _combatStress);
                // Iter22 four-map telemetry underfit human overshoots at 10-45 degrees; keep tiny flicks near
                // reference frequency, raise the 10-30 degree bins, and leave long-whip probability unchanged.
                if (highFit && plannedDist <= 10.0f) overChance *= 0.80f;
                else if (highFit && plannedDist <= 18.0f) overChance *= 1.12f;
                else if (highFit && plannedDist <= 30.0f) overChance *= 1.45f;
                float overMin = fit != null ? Mathf.Clamp(fit.overshootMinDeg, 1f, 10f) : 5.0f;
                _flickOvershoot = !_flickCasual && !_flickSplitSwipe && !_flickPart && plannedDist > overMin && plannedDist <= (highFit ? 78.0f : 65.0f) && Random.value < overChance;
                if (_flickOvershoot)
                {
                    if (highFit)
                    {
                        if (plannedDist <= 18.0f)
                        {
                            // Human telemetry shows frequent but tiny 10-20 degree corrections; the old 14-48% envelope
                            // produced 4.57 degrees median overshoot here (iter21), vs 0.02 degrees in the reference.
                            muAlong = Random.Range(0.005f, Mathf.Clamp(fit.overshootSmallMaxFrac, 0.01f, 0.4f)) * plannedDist;
                        }
                        else if (plannedDist <= 38.0f)
                        {
                            bool wideWhip = Random.value < 0.36f;
                            muAlong = wideWhip
                                ? Mathf.Min(14.0f, Random.Range(0.22f, 0.42f) * plannedDist)
                                : Mathf.Min(8.0f, Random.Range(0.04f, 0.18f) * plannedDist);
                        }
                        else
                        {
                            bool bigWhip = Random.value < 0.76f;
                            float whip = fit.largeFlickWhipScale; // 1 = iter17 fit; see HumanBehaviorProfile (review F4)
                            muAlong = bigWhip
                                ? Mathf.Min(62.0f * whip, Random.Range(0.45f, 0.96f) * whip * plannedDist)
                                : Mathf.Min(22.0f, Random.Range(0.14f, 0.35f) * plannedDist);
                        }
                    }
                    else
                    {
                        muAlong = Mathf.Min(14.0f, Random.Range(0.11f, 0.30f) * Mathf.Lerp(1f, 1.12f, _combatStress) * plannedDist);
                    }
                    _statOvershoots++;
                }
                else if (_flickSplitSwipe || _flickPart)
                {
                    muAlong = 0f;
                }
                else if (!_flickCasual && highFit && plannedDist > 78.0f)
                {
                    muAlong = Random.Range(-0.04f, 0.15f) * plannedDist;
                }
                if (highFit)
                {
                    float rTtp = Random.value;
                    float ttpEarly = Mathf.Clamp01(fit.ttpEarlyShare), ttpLate = Mathf.Clamp(fit.ttpLateShare, 0f, 1f - ttpEarly);
                    if (rTtp < ttpEarly)
                    {
                        _flickBetaA = Mathf.Clamp(2.05f + Gauss() * 0.40f, 1.35f, 3.0f);
                        _flickBetaB = Mathf.Clamp(3.90f + Gauss() * 0.70f, 2.4f, 6.2f);
                    }
                    else if (rTtp < 1f - ttpLate)
                    {
                        _flickBetaA = Mathf.Clamp(fit.betaA + Gauss() * 0.85f, 2.4f, 5.8f);
                        _flickBetaB = Mathf.Clamp(fit.betaB + Gauss() * 0.85f, 1.8f, 5.0f);
                    }
                    else
                    {
                        _flickBetaA = Mathf.Clamp(5.80f + Gauss() * 0.85f, 4.0f, 7.2f);
                        _flickBetaB = Mathf.Clamp(1.65f + Gauss() * 0.35f, 1.10f, 2.5f);
                    }
                }
                else
                {
                    _flickBetaA = fit != null ? Mathf.Clamp(fit.betaA + Gauss() * 1.15f, 1.25f, 6.8f) : HumanBetaA;
                    _flickBetaB = fit != null ? Mathf.Clamp(fit.betaB + Gauss() * 1.15f, 1.25f, 6.4f) : HumanBetaB;
                }
                _flickPreFire = engaging && bb.targetVisible && target != null && !_flickSplitSwipe && (fit != null ? Random.value < fit.preFireRate : (d != null && Random.value < d.preFireChance));
                _statFlicks++;
                float perpRatio = fit != null ? fit.sigmaPerpRatio : 0.44f;
                float epsAlong = muAlong + ((Random.value + Random.value) - 1f) * sdnSigma;
                float epsPerp = ((Random.value + Random.value) - 1f) * (perpRatio * sdnSigma);
                float endErrYaw = (ux * epsAlong + nx * epsPerp) * 1.08f;
                float endErrPitch = (uy * epsAlong + ny * epsPerp) * 0.70f;
                _flickGoalYaw = _aimYaw + plannedYawErr + (_flickSplitSwipe ? 0f : endErrYaw);
                _flickGoalPitch = Mathf.Clamp(_aimPitch + plannedPitchErr + (_flickSplitSwipe ? 0f : endErrPitch), -82f, 82f);
                if (_flickCasual)
                {
                    float cover = Mathf.Clamp(0.92f + 0.09f * Gauss(), 0.75f, 1.02f);
                    _flickGoalYaw = _aimYaw + instYawErr * cover + nx * 0.02f * angularDist * Gauss();
                    _flickGoalPitch = Mathf.Clamp(_aimPitch + instPitchErr * cover + ny * 0.02f * angularDist * Gauss(), -82f, 82f);
                    _flickOvershoot = false;
                    _flickPreFire = false;
                }
                if (_flickCasual && !_flickIsCorrection && fit != null && fit.casualFlickMainSeq > 0f)
                {
                    // v3i09 r2: the main-sequence duration assumed a minimum-jerk shape (peak 1.875 x mean speed); rescale it
                    // to the beta shape just drawn so the real peak lands on the curve, and keep that peak under 80 % of the
                    // bot turn cap (it would otherwise flatten into a new plateau at 720 deg/s)
                    float peakK = BetaPdfPeak(_flickBetaA, _flickBetaB);
                    float maxTurn = Soldier != null ? Mathf.Max(90f, Soldier.maxBotTurnSpeed) : 720f;
                    _flickDuration = Mathf.Clamp(_flickDuration * peakK / 1.875f, 0.06f, 0.9f);
                    _flickDuration = Mathf.Max(_flickDuration, angularDist * peakK / (0.8f * maxTurn));
                }
                // r2: not when the expected peak (with up to 1.25x from the overlap) would come near the bot turn cap
                _flickDual = fit != null && fit.flickDualProb > 0f && !LegacyAim && !_flickIsCorrection && !_flickSplitSwipe
                             && Random.value < fit.flickDualProb * Mathf.Clamp01((angularDist - 4f) / 20f)
                             && angularDist * BetaPdfPeak(_flickBetaA, _flickBetaB) * 1.25f / Mathf.Max(0.05f, _flickDuration)
                                <= 0.85f * (Soldier != null ? Mathf.Max(90f, Soldier.maxBotTurnSpeed) : 720f);
                if (_flickDual) RollDualSubmoves(out _flickSubW1, out _flickSubE1, out _flickSubO2);
                _flickCurve = LegacyAim ? 0f : (_flickCasual ? Mathf.Min(1.6f, angularDist * Mathf.Min(Mathf.Abs(Gauss()) * 0.07f, 0.18f)) * (Random.value < 0.5f ? -1f : 1f) : 0f);
                _flickPerpYaw = nx;
                _flickPerpPitch = ny;
                _flickActive = true;
                _nextFlickAllowedAt = now + _flickDuration + (_flickCasual && fit != null ? Random.Range(0.45f, 0.95f) : (_flickSplitSwipe ? Random.Range(0.08f, 0.14f) : Random.Range(0.10f, 0.18f)));
            }

            float yawStepDeg, pitchStepDeg;
            float sprayWindow = Mathf.Max(0.22f, dt * 1.6f);
            if (_flickActive && _flickCasual && engaging && bb.targetVisible && target != null) { _flickActive = false; _nextFlickAllowedAt = now; }
            if (engaging) _lookHoldUntil = 0f;
            if (fragLook)
            {
                _flickActive = false;
                _scanActive = _scanMoving = _scanSplitPending = false;
                _aimTurnLeftDeg = 0f;
                yawStepDeg = fragYaw;
                pitchStepDeg = fragPitch;
                _yawVel = yawStepDeg / Mathf.Max(0.001f, dt);
                _pitchVel = pitchStepDeg / Mathf.Max(0.001f, dt);
            }
            else if (scanMode && spawnLookHold)
            {
                // review F1 (Gemini 12-14): the scan does not run during the spawn look hold (no random draws, no jitter)
                _flickActive = false;
                yawStepDeg = 0f; pitchStepDeg = 0f; _yawVel = 0f; _pitchVel = 0f;
                _spawnPanNow = true;
            }
            else if (scanMode && sightsFirst)
            {
                _flickActive = false;
                yawStepDeg = pitchStepDeg = _yawVel = _pitchVel = 0f;
            }
            else if (scanMode)
            {
                _flickActive = false;
                ScanLookStep(fit, pathDir, hasPathDir, eye, scanBasePitch, scanSprint, now, dt, out yawStepDeg, out pitchStepDeg);
                _yawVel = yawStepDeg / Mathf.Max(0.001f, dt);
                _pitchVel = pitchStepDeg / Mathf.Max(0.001f, dt);
            }
            else if (_flickActive)
            {
                float u = Mathf.Clamp01((now - _flickStartTime) / Mathf.Max(0.05f, _flickDuration));
                float s = LegacyAim ? u * u * u * (10f + u * (-15f + 6f * u))
                        : (fit != null ? HumanProfileFitted(u, _flickBetaA, _flickBetaB) : HumanProfile(u));
                if (_flickDual && fit != null && !LegacyAim)
                    s = _flickSubW1 * HumanProfileFitted(Mathf.Clamp01(u / _flickSubE1), _flickBetaA, _flickBetaB)
                      + (1f - _flickSubW1) * HumanProfileFitted(Mathf.Clamp01((u - _flickSubO2) / (1f - _flickSubO2)), _flickBetaA, _flickBetaB);
                float bow = _flickCurve * Mathf.Sin(Mathf.PI * s);
                float subYaw = Mathf.LerpAngle(_flickStartYaw, _flickGoalYaw, s) + _flickPerpYaw * bow;
                float subPitch = Mathf.Lerp(_flickStartPitch, _flickGoalPitch, s) + _flickPerpPitch * bow * 0.35f;
                yawStepDeg = Mathf.DeltaAngle(_aimYaw, subYaw);
                pitchStepDeg = subPitch - _aimPitch;
                if (_flickCasual && fit != null && fit.fittedPlaystyle && fit.casualFlickMainSeq <= 0f)
                {
                    float maxCasualStep = (angularDist > 92f ? 240f : 185f) * dt;
                    yawStepDeg = Mathf.Clamp(yawStepDeg, -maxCasualStep, maxCasualStep);
                    pitchStepDeg = Mathf.Clamp(pitchStepDeg, -maxCasualStep, maxCasualStep);
                }

                _yawVel = yawStepDeg / Mathf.Max(0.001f, dt);
                _pitchVel = pitchStepDeg / Mathf.Max(0.001f, dt);

                _flickProgress = u;
                if (u >= 1f)
                {
                    _flickActive = false;
                    _postFlickCleanUntil = now + 0.22f;
                    _yawVel = 0f;
                    _pitchVel = 0f;
                    if (_flickSplitSwipe)
                    {
                        _flickSplitSwipe = false;
                        float dwell = Random.Range(0.085f, 0.135f);
                        _stillHoldUntil = Mathf.Max(_stillHoldUntil, now + dwell);
                        _mouseLiftDwellUntil = now + dwell;
                        _nextFlickAllowedAt = now + dwell + 0.01f;
                    }
                    else
                    {
                        // N: after a catch-up flick on a moving target the pursuit goes on at the target's rate (no stop, no hold)
                        bool keepPursuit = fit != null && fit.postFlickKeepPursuit && !_flickCasual && engaging && bb.targetVisible && Mathf.Abs(_trackYawRate) > 8f;
                        if (keepPursuit) { _yawVel = _trackYawRate; _hasTrackSample = false; }
                        else if (fit != null && !_flickCasual && angularDist > 4.0f)
                            _stillHoldUntil = Mathf.Max(_stillHoldUntil, now + Random.Range(0.065f, 0.125f) * Mathf.Clamp(fit.postFlickStillScale, 0f, 1f));
                        else if (fit != null && angularDist < 4.5f)
                            _stillHoldUntil = Mathf.Max(_stillHoldUntil, now + Random.Range(0.28f, 0.78f) * Mathf.Clamp(fit.postFlickStillScale, 0f, 1f));
                        // B183 E2 / B195 / B206 v3i05: corrective secondary sub-movement(s). The player corrects after 84 % of
                        // flicks (small ones most), a second time after ~37 %, and after look-around flicks too.
                        float goalLen = Mathf.Sqrt((_flickGoalYaw - _flickStartYaw) * (_flickGoalYaw - _flickStartYaw) + (_flickGoalPitch - _flickStartPitch) * (_flickGoalPitch - _flickStartPitch));
                        bool wantCorr = false;
                        if (fit != null)
                        {
                            if (_flickIsCorrection && fit.secondCorrectionProb > 0f) wantCorr = _corrChain < 1 && Random.value < fit.secondCorrectionProb;
                            else if (_flickCasual) wantCorr = Random.value < fit.casualCorrectionProb;
                            else wantCorr = !_flickPart && goalLen > fit.correctionMinGoalDeg && Random.value < fit.correctiveSubmoveRate;
                        }
                        if (_flickPart)
                        {
                            _flickPart = false;
                            _nextFlickAllowedAt = now + Random.Range(0.04f, 0.10f);   // the rest of the way follows at once
                            _stillHoldUntil = Mathf.Min(_stillHoldUntil, _nextFlickAllowedAt);
                        }
                        if (wantCorr)
                        {
                            _corrChain = _flickIsCorrection ? _corrChain + 1 : 0;
                            _correctiveSubmoveLimit = Mathf.Max(0.3f, fit.correctionLimitDeg * (_flickIsCorrection ? 0.6f : 1f));
                            _nextFlickAllowedAt = Mathf.Min(_nextFlickAllowedAt, now + Random.Range(fit.correctionDelayMin, Mathf.Max(fit.correctionDelayMin, fit.correctionDelayMax)));
                            _corrArmedUntil = Mathf.Max(_nextFlickAllowedAt, now) + 0.2f;
                            _corrArmedCasual = _flickCasual;
                            if (_flickCasual) _lookHoldUntil = _nextFlickAllowedAt;   // hold still (no spring drift), then correct
                        }
                        else if (_flickCasual && Random.value < 0.85f) _lookHoldUntil = now + Random.Range(0.30f, 0.72f);
                    }
                }
            }
            else if (fit != null)
            {
                // B183 P1.1 Still hands & P1.2 sparse Poisson impulses + >3Hz tremor + open-loop recoil
                float errMag = Mathf.Sqrt(rawYawErr * rawYawErr + rawPitchErr * rawPitchErr);
                bool visualCombat = engaging || (bb.targetVisible && target != null);
                bool activeSpray = _lastShotFiredAt > 0f && (now - _lastShotFiredAt) < sprayWindow;
                bool activeRecoilPull = activeSpray && now >= _recoilReactAt;
                float stillZone = visualCombat ? fit.stillDeadzoneDeg : fit.offCombatDeadzoneDeg;
                float holdHystMult = visualCombat ? 1.85f : 2.35f;
                bool postFlickBallisticDwell = now < _postFlickCleanUntil && _stillHoldUntil > now && !activeSpray;
                bool breakHoldForVisible = bb.targetVisible && target != null && errMag > 2.15f * fit.stillDeadzoneDeg;

                if ((engaging && bb.targetVisible && now < _aimReactUntil)
                    || (!breakHoldForVisible && now < _stillHoldUntil && !activeSpray && errMag < stillZone * holdHystMult)
                    || (!breakHoldForVisible && postFlickBallisticDwell)
                    || now < _mouseLiftDwellUntil)
                {
                    yawStepDeg = 0f;
                    pitchStepDeg = 0f;
                    _yawVel = 0f;
                    _pitchVel = 0f;
                }
                else if (!activeSpray && errMag <= stillZone && now >= _nextStillCheckAt)
                {
                    float dur = visualCombat
                        ? Mathf.Clamp(fit.stillHoldMedianSec * Mathf.Exp(fit.stillHoldSigma * Gauss()), 0.05f, 0.45f)
                        : Mathf.Clamp(fit.offCombatStillHoldMedianSec * Mathf.Exp(0.50f * Gauss()), 0.12f, 0.95f);
                    _stillHoldUntil = now + dur;
                    _nextStillCheckAt = _stillHoldUntil + (visualCombat ? Random.Range(0.02f, 0.08f) : Random.Range(0.04f, 0.14f));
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
                    // 12-22 B3: later rounds of a string rest a little below the aim point (pitch is positive downward)
                    if (activeSpray && fit.recoilRestFromShot > 0 && _stringShots >= fit.recoilRestFromShot) pitchErr += _sprayRestDeg;
                    if (activeSpray)
                    {
                        // Damp closed-loop downward pull during active spray so feedforward pull settles cleanly near 0.62 gain
                        if (pitchErr > 0.1f)
                            pitchErr *= (!activeRecoilPull ? 0.28f : Mathf.Lerp(0.24f, 0.90f, Mathf.Clamp01((pitchErr - 1.8f) / 2.2f)));
                    }

                    // v3i33: far tremor/impulse multiplier (no Random calls; 1 = old)
                    float farTremorMul = 1f;
                    if (fit.holdTremorFarMult != 1f && visualCombat && target != null)
                        farTremorMul = Mathf.Lerp(1f, fit.holdTremorFarMult,
                            Mathf.Clamp01((bb.targetDistance - fit.holdTremorFarStartM) / Mathf.Max(0.1f, fit.holdTremorFarFullM - fit.holdTremorFarStartM)));
                    // Sparse Poisson corrective impulses (~5 Hz, 0.2-1 deg over 30-60 ms) replacing continuous low-freq sines
                    if (now >= _nextImpulseAt)
                    {
                        float gap = -Mathf.Log(Mathf.Max(0.02f, Random.value)) / Mathf.Max(1f, fit.holdImpulseRateHz);
                        _nextImpulseAt = now + Mathf.Clamp(gap, 0.07f, 0.55f);
                        float impDur = Random.Range(0.03f, 0.06f);
                        _impulseUntil = now + impDur;
                        float impScale = (engaging ? (activeSpray ? 0.35f : 0.45f + _combatStress * 0.35f) : 0.25f) * farTremorMul;
                        _impulseVel = new Vector2(Gauss() * (0.45f * impScale) / impDur, Gauss() * (0.28f * impScale) / impDur);
                    }
                    // Broadband high-frequency (>3 Hz) micro-tremor on active movement (dt-scaled, 1.5:1 yaw:pitch anisotropy)
                    bool calmOffCombat = (!visualCombat && errMag < stillZone * 1.35f)
                                         || (now < _postFlickCleanUntil && !(fit.tremorAfterFlicks && visualCombat));
                    float dtTremor = Mathf.Sqrt(Mathf.Max(dt, 0.001f) / 0.0166667f);
                    float hfAmp = calmOffCombat ? 0f : fit.holdTremorDeg * dtTremor * farTremorMul * (activeSpray ? fit.sprayTremorScale : 1f);
                    float hfYaw = Gauss() * hfAmp * 1.5f;
                    float hfPitch = Gauss() * hfAmp * 1.5f * fit.holdTremorPitchRatio;

                    if (now < _lookHoldUntil && !engaging)
                    {
                        yawStepDeg = 0f;
                        pitchStepDeg = 0f;
                        _yawVel = 0f;
                        _pitchVel = 0f;
                    }
                    else
                    {
                        float effW = engaging ? Mathf.Max(3.2f, SampleCurve(TrackingSpringFrequencyByTier, tierF)) : Mathf.Clamp(w * 0.82f, 4.8f, 7.0f);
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
                        if (now < _impulseUntil && !calmOffCombat)
                        {
                            yawStepDeg += _impulseVel.x * dt;
                            pitchStepDeg += _impulseVel.y * dt;
                        }
                        if (fit.recoilPullShare > 0f)
                        {
                            if (activeSpray) FiringHand(fit, rawPitchErr, now, dt, ref yawStepDeg, ref pitchStepDeg);
                        }
                        else if (activeRecoilPull)
                        {
                            float kickRate = ExpectedGunKickDegPerSec(Soldier.ActiveFirearm);
                            float recoilMult = SampleCurve(HumanRecoilMultByTier, tierF);
                            float openGain = Mathf.Clamp((Soldier.IsAiming ? fit.recoilCompGain : fit.recoilCompGainHip) * recoilMult, 0.08f, Mathf.Max(0.08f, fit.recoilCompMax));
                            float wander = 0.85f + 0.30f * Mathf.PerlinNoise(now * 2.1f, _noiseSeed + 31f);
                            float pullGain = fit.recoilCompMax > 0.96f ? Mathf.Min(openGain * wander, fit.recoilCompMax) : openGain * wander;
                            if (_stringShots >= 2 && _stringShots <= 4) pullGain *= fit.recoilEarlyPullGain;   // 12-22 B3: the pull of rounds 3 to 5
                            pitchStepDeg += pullGain * kickRate * dt;
                            float sprayWeaveYaw = (Mathf.PerlinNoise(now * 5.2f, _noiseSeed + 73f) - 0.5f) * 2f * 2.4f * dt;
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

            float maxStep = (fragLook ? 2400f : Soldier.maxBotTurnSpeed) * dt;
            if (fit != null && fit.sightsMaxTurnDps > 0f && !fragLook && Soldier.IsAiming) SlowWithSights(fit.sightsMaxTurnDps * dt, ref yawStepDeg, ref pitchStepDeg);
            if (fit != null && !fragLook && !(_lastShotFiredAt > 0f && (now - _lastShotFiredAt) < sprayWindow && now >= _recoilReactAt)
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
            if (spawnLookHold && !fragLook) { yawStepDeg = 0f; pitchStepDeg = 0f; }
            WholeCounts(fit, ref yawStepDeg, ref pitchStepDeg);
            input.absoluteLook = false;
            input.look = new Vector2(
                Mathf.Clamp(yawStepDeg, -maxStep, maxStep),
                Mathf.Clamp(pitchStepDeg, -maxStep, maxStep));
            _aimTurnRateDps = Mathf.Abs(input.look.x) / Mathf.Max(dt, 1e-4f);
            _viewRate = Mathf.Lerp(_viewRate, input.look.magnitude / Mathf.Max(dt, 1e-4f), 1f - Mathf.Exp(-dt / 0.04f));
        }

        // ------------------------------------------------------------------ B206 roaming look-around ("scan"), mouse-like (v2)
        // The view moves only in discrete hand movements (a pan to a new sightline, or a small correction) separated by short
        // rests; between movements it stays fixed in the world, as with a mouse. Pan targets come from ray-casting candidate
        // directions: long sightlines and the threat direction win, walls lose. (User 12-10 18:04 on v1: "randomly looks and
        // aims at walls", "looks like it's playing on a controller".) Player's roaming motion (2aiA): ~114 corrections/min
        // (median 2.7 deg, 0.1 s), ~64 pans/min (median 36 deg), rests median 0.075 s, crosshair on something < 1.5 m 5.9 %.
        private const int ScanCandidates = 16;
        private readonly float[] _scanCandYaw = new float[ScanCandidates + 2];
        private readonly float[] _pCandYaw = new float[9], _pCandD = new float[9], _pCandS = new float[9];   // 4 draws x 2 sides + threat
        private readonly float[] _scanCandScore = new float[ScanCandidates + 2];
        private readonly float[] _scanCandDist = new float[ScanCandidates + 2];

        private static float LaplaceSample(float b)
        {
            float u = Random.value - 0.5f;
            return -b * Mathf.Sign(u) * Mathf.Log(Mathf.Max(1e-6f, 1f - 2f * Mathf.Abs(u)));
        }

        private static float ScanBehindGap(HumanBehaviorProfile fit)
        {
            float rate = Mathf.Max(0.05f, fit.scanBehindRatePerMin) / 60f;
            return Mathf.Clamp(-Mathf.Log(Mathf.Max(0.02f, Random.value)) / rate, 1.5f, 90f);
        }

        private static float SightlineMeters(Vector3 eye, float yawDeg)
        {
            Vector3 dir = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
            return Physics.Raycast(eye + dir * 0.25f, dir, out RaycastHit hit, 40f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)
                ? hit.distance + 0.25f : 40f;
        }

        /// <summary>Yaw toward the most relevant threat: the target's last known spot, a recent noise, or the brain's look point.</summary>
        private bool TryScanThreatYaw(float now, out float yaw)
        {
            var bb = Blackboard;
            Vector3 p;
            if (bb.target != null && bb.TimeSinceInfo < 8f) p = bb.targetLastKnown;
            else if (bb.hasNoise && now - bb.noiseTime < 5f) p = bb.noisePosition;
            else if (_intent.hasLookPoint) p = _intent.lookPoint;
            else { yaw = 0f; return false; }
            Vector3 eye = Soldier.AimOrigin;
            var tfit = ActiveFitProfile(false);
            // v3i16: face the corner the enemy would come round, not the wall in the straight line to them
            if (tfit != null && tfit.threatViaRouteCorner > 0f && LookPointOccluded(1, eye, p, now) && RouteCornerToward(1, eye, p, now, out Vector3 corner))
            {
                // review r1: a corner under 3 m would drop the threat outright; then keep the straight line as before
                Vector3 fc = corner - eye;
                fc.y = 0f;
                if (fc.sqrMagnitude >= 9f) p = corner;
            }
            Vector3 f = p - eye;
            f.y = 0f;
            if (f.sqrMagnitude < 9f) { yaw = 0f; return false; }
            yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            if (tfit != null && tfit.scanMinThreatSightM > 0f && SightlineMeters(eye, yaw) < tfit.scanMinThreatSightM) { yaw = 0f; return false; }
            return true;
        }

        // ---- v3i16 route-corner look (cached per caller: 0 = the aim look point, 1 = the scan's threat direction; a NavMesh
        // path and a few linecasts at most twice a second per caller)
        private NavMeshPath _routePath;
        private readonly Vector3[] _routeBuf = new Vector3[24];
        private readonly Vector3[] _routeFor = new Vector3[2], _routeCorner = new Vector3[2], _occFor = new Vector3[2];
        private readonly float[] _routeAt = { -1f, -1f }, _occAt = { -1f, -1f };
        private readonly bool[] _routeOk = new bool[2], _occBlocked = new bool[2];

        private bool LookPointOccluded(int k, Vector3 eye, Vector3 p, float now)
        {
            if (now >= _occAt[k] || (p - _occFor[k]).sqrMagnitude > 1f)
            {
                _occAt[k] = now + 0.25f;
                _occFor[k] = p;
                // review r1: a floor-level point (last known feet, a noise) would hit the floor; test at chest height, and
                // stop 0.2 m short so a point on a surface does not count as blocked
                Vector3 q = p.y < eye.y - 0.9f ? p + Vector3.up * 1.2f : p;
                Vector3 d = q - eye;
                float len = d.magnitude;
                _occBlocked[k] = len > 0.3f && Physics.Raycast(eye, d / len, len - 0.2f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
            }
            return _occBlocked[k];
        }

        /// <summary>The last corner of the nav route from the bot toward <paramref name="p"/> that the bot can still see, at
        /// head height, nudged 0.6 m toward the next corner (the edge an enemy coming the other way would appear at).</summary>
        private bool RouteCornerToward(int k, Vector3 eye, Vector3 p, float now, out Vector3 corner)
        {
            if (now >= _routeAt[k] || (p - _routeFor[k]).sqrMagnitude > 4f)
            {
                _routeAt[k] = now + 0.5f;
                _routeFor[k] = p;
                _routeOk[k] = false;
                if (_routePath == null) _routePath = new NavMeshPath();
                float eyeH = eye.y - transform.position.y;
                if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(transform.position, out var from, 2f, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, _routePath)
                    && _routePath.status != NavMeshPathStatus.PathInvalid)
                {
                    int n = _routePath.GetCornersNonAlloc(_routeBuf);
                    for (int i = 1; i < n; i++)
                    {
                        Vector3 c = _routeBuf[i] + Vector3.up * eyeH;
                        if (Physics.Linecast(eye, c, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) break;
                        Vector3 flat = c - eye;
                        flat.y = 0f;
                        if (flat.sqrMagnitude < 4f) continue;
                        Vector3 aim = c;
                        if (i + 1 < n)
                        {
                            Vector3 nxt = _routeBuf[i + 1] + Vector3.up * eyeH;
                            Vector3 nudge = Vector3.ClampMagnitude(nxt - c, 0.6f);
                            if (!Physics.Linecast(eye, c + nudge, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) aim = c + nudge;
                        }
                        _routeCorner[k] = aim;
                        _routeOk[k] = true;
                    }
                }
            }
            corner = _routeCorner[k];
            return _routeOk[k];
        }

        private float _scanLastPanSide;     // side of the last look turn (1 right, -1 left, 0 none yet)

        /// <summary>Next pan's world yaw: 16 jittered directions around the run direction, the threat direction and straight
        /// ahead, scored by sightline length, offset from the run direction, turn size and threat, then softmax-sampled.
        /// A due look-behind restricts the choice to open directions behind.</summary>
        private float ChooseScanPanYaw(HumanBehaviorProfile fit, Vector3 eye, float curYaw, bool sprintScan, float now,
                                       out float sightM, out bool behind)
        {
            _scanPriorPan = false;
            int n = 0;
            float step = 360f / ScanCandidates;
            for (int i = 0; i < ScanCandidates; i++) _scanCandYaw[n++] = _scanAnchorYaw + i * step + Random.Range(-0.4f, 0.4f) * step;
            int threatIdx = -1;
            bool hasThreat = TryScanThreatYaw(now, out float threatYaw);
            if (hasThreat) { threatIdx = n; _scanCandYaw[n++] = threatYaw + Gauss() * 4f; }
            // v3i06: realise the player's time share of view offsets directly (the softmax let long sightlines along the
            // path win: bots looked within 15 deg of the run direction 61 % of sprint time vs the player's 40 %)
            float[] priorTab = sprintScan ? fit.scanOffsetPriorSprint : fit.scanOffsetPriorWalk;
            // only a fresh threat (seen < 3 s, noise < 2 s) keeps the softmax with its threat bonus; an intent look point
            // alone does not (review r2: TryScanThreatYaw is true almost all the time)
            bool freshThreat = ScanThreatFresh(fit, now);
            if (fit.scanOffsetPriorSample > 0f && (!freshThreat || Random.value < fit.scanPriorUnderThreatProb) && priorTab != null && priorTab.Length > 0
                && !(!sprintScan && now >= _scanNextBehindAt) && Random.value < fit.scanOffsetPriorSample)
            {
                float maxOffS = sprintScan ? Mathf.Max(5f, fit.scanSprintMaxOffsetDeg) : 180f;
                float minSight = Mathf.Max(fit.scanMinSightM, 6f);   // no corridor walls 2-6 m away
                float tempS = Mathf.Max(0.05f, fit.scanChoiceTemp);
                float tot = 0f;
                for (int b = 0; b < priorTab.Length; b++)
                    if (b * 15f < maxOffS) tot += Mathf.Max(0f, priorTab[b]) * Mathf.Clamp01((maxOffS - b * 15f) / 15f);
                bool wallsBefore = false;
                int draws = Mathf.Clamp(fit.scanPriorDraws, 1, 4);
                // v3i24: most of the player's pans step from where they look now (pan size p50 36 deg) instead of jumping to
                // a fresh offset; independent draws from the share table made bot pans 44 deg and +22 % deg/min
                float stepProbEff = sprintScan && fit.scanSprintPanStepProb >= 0f ? fit.scanSprintPanStepProb : fit.scanPanStepProb;
                bool stepPan = stepProbEff > 0f && Random.value < stepProbEff;
                for (int attempt = 0; attempt < 2 && tot > 0f; attempt++)
                {
                    int nc = 0;
                    if (stepPan && attempt == 0)
                    {
                        for (int k = 0; k < draws; k++)
                        {
                            bool sprStep = sprintScan && fit.scanSprintPanStepMedianDeg > 0f;   // v3i42
                            float stepSize = Mathf.Clamp(Mathf.Max(5f, sprStep ? fit.scanSprintPanStepMedianDeg : fit.scanPanStepMedianDeg) * Mathf.Exp((sprStep ? fit.scanSprintPanStepSigma : fit.scanPanStepSigma) * Gauss()), 12f, 175f);
                            for (int sd = 0; sd < 2; sd++)
                            {
                                float yC = curYaw + (sd == 0 ? stepSize : -stepSize);
                                float offC = Mathf.Abs(Mathf.DeltaAngle(_scanAnchorYaw, yC));
                                if (offC > maxOffS) continue;
                                float dC = SightlineMeters(eye, yC);
                                if (dC < minSight) continue;
                                // where it lands: openness and the player's time share of that offset
                                float sc = fit.scanOpenWeight * Mathf.Log(1f + dC) + fit.scanPanStepPriorWeight * Mathf.Log(ScanOffsetPrior(priorTab, offC));
                                if (draws > 1 && hasThreat && Mathf.Abs(Mathf.DeltaAngle(yC, threatYaw)) < 25f) sc += fit.scanThreatBonus;
                                if (fit.scanSameSideBonus != 0f && _scanLastPanSide * Mathf.DeltaAngle(curYaw, yC) > 0f) sc += fit.scanSameSideBonus;
                                _pCandYaw[nc] = yC; _pCandD[nc] = dC; _pCandS[nc] = sc; nc++;
                            }
                        }
                        // v3i25: with a fresh threat the step pans run too (scanPriorUnderThreatProb); where the enemy went stays a
                        // candidate, as in the threat-weighted choice, so the view can still go there in one pan
                        if (fit.scanStepPanThreatCandidate && freshThreat && hasThreat && draws > 1)
                        {
                            float offT = Mathf.Abs(Mathf.DeltaAngle(_scanAnchorYaw, threatYaw));
                            float dT = offT <= maxOffS ? SightlineMeters(eye, threatYaw) : 0f;
                            if (offT <= maxOffS && dT >= Mathf.Max(fit.scanMinThreatSightM, 0f) && Mathf.Abs(Mathf.DeltaAngle(curYaw, threatYaw)) >= 12f)
                            {
                                _pCandYaw[nc] = threatYaw; _pCandD[nc] = dT;
                                _pCandS[nc] = fit.scanOpenWeight * Mathf.Log(1f + dT) + fit.scanPanStepPriorWeight * Mathf.Log(ScanOffsetPrior(priorTab, offT)) + fit.scanThreatBonus;
                                nc++;
                            }
                        }
                        if (nc == 0) { wallsBefore = true; continue; }   // boxed in: a fresh, halved draw from the share table
                    }
                    else
                    {
                        for (int k = 0; k < draws; k++)
                        {
                            float r0 = Random.value * tot;
                            int bin = 0;
                            for (; bin < priorTab.Length - 1; bin++)
                            {
                                if (bin * 15f >= maxOffS) continue;
                                r0 -= Mathf.Max(0f, priorTab[bin]) * Mathf.Clamp01((maxOffS - bin * 15f) / 15f);
                                if (r0 <= 0f) break;
                            }
                            float lo = bin * 15f, hi = Mathf.Min(maxOffS, lo + 15f);
                            float offS = Random.Range(lo, Mathf.Max(lo, hi)) * (wallsBefore ? 0.5f : 1f);
                            for (int sd = 0; sd < 2; sd++)
                            {
                                float yC = _scanAnchorYaw + (sd == 0 ? offS : -offS);
                                float dC = SightlineMeters(eye, yC);
                                if (dC < minSight) continue;
                                float turnC = Mathf.Abs(Mathf.DeltaAngle(curYaw, yC));
                                // side by openness and turn size (no 150-180 deg flips for nothing); with 2+ draws also threat
                                float sc = fit.scanOpenWeight * Mathf.Log(1f + dC) - fit.scanTurnCost * turnC / 90f;
                                if (draws > 1 && hasThreat && Mathf.Abs(Mathf.DeltaAngle(yC, threatYaw)) < 25f) sc += fit.scanThreatBonus;
                                if (turnC < 12f) sc -= 1.5f;
                                if (fit.scanSameSideBonus != 0f && _scanLastPanSide * Mathf.DeltaAngle(curYaw, yC) > 0f) sc += fit.scanSameSideBonus;
                                _pCandYaw[nc] = yC; _pCandD[nc] = dC; _pCandS[nc] = sc; nc++;
                            }
                        }
                    }
                    if (nc == 0) { wallsBefore = true; continue; }
                    float bestS = float.NegativeInfinity;
                    for (int k = 0; k < nc; k++) bestS = Mathf.Max(bestS, _pCandS[k]);
                    float sumS = 0f;
                    for (int k = 0; k < nc; k++) sumS += Mathf.Exp((_pCandS[k] - bestS) / tempS);
                    float rr = Random.value * sumS;
                    int pk = nc - 1;
                    for (int k = 0; k < nc; k++)
                    {
                        rr -= Mathf.Exp((_pCandS[k] - bestS) / tempS);
                        if (rr <= 0f) { pk = k; break; }
                    }
                    float goalS = _pCandYaw[pk];
                    if (attempt == 0 && Mathf.Abs(Mathf.DeltaAngle(curYaw, goalS)) < 12f) continue;   // a correction, not a pan
                    sightM = _pCandD[pk];
                    behind = false;
                    _scanPriorPan = true;
                    _scanPriorOff = Mathf.DeltaAngle(_scanAnchorYaw, goalS);
                    _scanPriorAnchor = _scanAnchorYaw;
                    return goalS;
                }
            }
            behind = !sprintScan && now >= _scanNextBehindAt;
            if (behind) _scanNextBehindAt = now + ScanBehindGap(fit);
            float maxOff = sprintScan ? Mathf.Max(5f, fit.scanSprintMaxOffsetDeg) : 180f;
            float best = float.NegativeInfinity;
            int bestIdx = n - 1;
            for (int i = 0; i < n; i++)
            {
                float off = Mathf.Abs(Mathf.DeltaAngle(_scanAnchorYaw, _scanCandYaw[i]));
                float turn = Mathf.Abs(Mathf.DeltaAngle(curYaw, _scanCandYaw[i]));
                _scanCandDist[i] = 0f;
                if (off > maxOff || (behind && off < 110f)) { _scanCandScore[i] = float.NegativeInfinity; continue; }
                float d = SightlineMeters(eye, _scanCandYaw[i]);
                _scanCandDist[i] = d;
                float offTerm = fit.scanOffsetPriorWeight > 0f
                    ? fit.scanOffsetPriorWeight * Mathf.Log(ScanOffsetPrior(sprintScan ? fit.scanOffsetPriorSprint : fit.scanOffsetPriorWalk, off))
                    : -off / Mathf.Max(10f, fit.scanOffsetSpreadDeg);
                float s = fit.scanOpenWeight * Mathf.Log(1f + d)
                          + (behind ? 0f : offTerm)
                          - fit.scanTurnCost * turn / 90f;
                if (turn < 12f) s -= 1.5f;                  // that would be a correction, not a pan
                if (d < fit.scanMinSightM) s -= 4f;         // a wall
                if (i == threatIdx) s += fit.scanThreatBonus;
                _scanCandScore[i] = s;
                if (s > best) { best = s; bestIdx = i; }
            }
            if (float.IsNegativeInfinity(best))
            {
                behind = false;
                sightM = SightlineMeters(eye, _scanAnchorYaw);
                return _scanAnchorYaw;
            }
            float temp = Mathf.Max(0.05f, fit.scanChoiceTemp), sum = 0f;
            for (int i = 0; i < n; i++)
                if (!float.IsNegativeInfinity(_scanCandScore[i])) sum += Mathf.Exp((_scanCandScore[i] - best) / temp);
            float r = Random.value * sum;
            int pick = bestIdx;
            for (int i = 0; i < n; i++)
            {
                if (float.IsNegativeInfinity(_scanCandScore[i])) continue;
                r -= Mathf.Exp((_scanCandScore[i] - best) / temp);
                if (r <= 0f) { pick = i; break; }
            }
            sightM = _scanCandDist[pick];
            return _scanCandYaw[pick];
        }

        /// <summary>An enemy seen in the last 3 s or a noise in the last 2 s (scanNoiseFreshSec).</summary>
        private bool ScanThreatFresh(HumanBehaviorProfile fit, float now) =>
            (Blackboard.target != null && Blackboard.TimeSinceSeen < 3f) || (Blackboard.hasNoise && now - Blackboard.noiseTime < fit.scanNoiseFreshSec);

        /// <summary>Time share of a view offset from the run direction (15-degree bins), floored so no direction is ruled out.</summary>
        private static float ScanOffsetPrior(float[] prior, float offDeg)
        {
            if (prior == null || prior.Length == 0) return 1f;
            int bin = Mathf.Clamp((int)(offDeg / 15f), 0, prior.Length - 1);
            return Mathf.Max(0.01f, offDeg >= prior.Length * 15f ? 0f : prior[bin]);
        }

        private void BeginScanRest(HumanBehaviorProfile fit, float now)
        {
            float rest = Mathf.Clamp(fit.scanRestMedianSec * Mathf.Exp(fit.scanRestSigma * Gauss()), 0.02f, 1.5f);
            if (Random.value < fit.scanHoldProb) rest *= 3f;
            if (_scanIsSprint) rest *= Mathf.Clamp(fit.scanSprintRestScale, 0.2f, 2f);
            _scanRestUntil = now + rest;
        }

        /// <summary>One hand movement on a minimum-jerk path (time-warped so the speed peak lands early or late), peak speed
        /// on the player's main sequence; pans also bow slightly.</summary>
        private void StartScanMove(HumanBehaviorProfile fit, float now, float curYaw, float curPitch, float toYaw, float toPitch,
                                   bool isPan, bool sprintScan)
        {
            float dYaw = Mathf.DeltaAngle(curYaw, toYaw), dPit = toPitch - curPitch;
            float dist = Mathf.Max(0.05f, Mathf.Sqrt(dYaw * dYaw + dPit * dPit));
            // the player's main sequence, one curve from 2.7 deg corrections to 90 deg pans: peak = 22.4 * size^0.67 deg/s
            bool sprMs = sprintScan && fit.scanSprintMainSeqK > 0f;   // v3i42
            float pv = (sprMs ? fit.scanSprintMainSeqK : fit.scanMainSeqK) * Mathf.Pow(dist, sprMs ? fit.scanSprintMainSeqExp : fit.scanMainSeqExp) * Mathf.Exp((isPan ? fit.scanPanPeakVelSigma : 0.4f) * Gauss());
            pv = Mathf.Clamp(pv * (sprintScan ? Mathf.Clamp(fit.scanSprintPeakScale, 0.3f, 1.5f) : 1f) * (Soldier.IsAiming ? 0.6f : 1f), 12f, 1300f);   // v3i33 knob, 0.85 = old
            // 12-11: a pan takes one of the player's styles; its curve sets the duration that keeps the drawn peak speed
            _scanStyle = -1;
            _scanU = 0f;
            _scanRateN = 0f;
            _scanWobbleAmp = 0f;
            float peakK = 1.875f;
            if (isPan && fit.panStyleMix > 0f && Random.value < fit.panStyleMix)
            {
                EnsurePanStyleTables();
                _scanStyle = RollPanStyle(dist, fit.panCorrectiveBoost);
                peakK = _panStylePeak[_scanStyle];
                if (_scanStyle == 1) pv = Mathf.Max(12f, pv * fit.panCorrectiveSpeed);
                if (fit.panPitchWobbleFrac > 0f)
                {
                    _scanWobbleAmp = (Random.value < 0.5f ? -1f : 1f) * fit.panPitchWobbleFrac * dist * Mathf.Clamp(Mathf.Exp(0.5f * Gauss()), 0.3f, 3f);
                    _scanWobbleCycles = Random.Range(0.8f, 2f);
                    _scanWobblePhase = Random.Range(0f, 2f * Mathf.PI);
                }
            }
            _scanPointed = isPan ? Pointed(fit, dist) : 0f;
            _scanMoveDur = Mathf.Clamp(peakK * dist / pv, 0.04f, 0.9f) * (1f + _scanPointed);
            _scanDual = _scanStyle < 0 && isPan && fit.flickDualProb > 0f && dist >= 5f && Random.value < fit.flickDualProb * Mathf.Clamp01((dist - 4f) / 20f)
                        && pv * 1.25f <= 0.85f * (Soldier != null ? Mathf.Max(90f, Soldier.maxBotTurnSpeed) : 720f);
            if (_scanDual) RollDualSubmoves(out _scanSubW1, out _scanSubE1, out _scanSubO2);
            _scanMoveStart = now;
            _scanFromYaw = curYaw;
            _scanToYaw = curYaw + dYaw;
            _scanFromPitch = curPitch;
            _scanToPitch = toPitch;
            _scanMoveBow = isPan
                ? (Random.value < 0.5f ? -1f : 1f) * Mathf.Clamp(fit.scanPanBowMedian * Mathf.Exp(fit.scanPanBowSigma * Gauss()), 0f, 0.2f) * dist
                : 0f;
            _scanMoveSkew = Mathf.Clamp(Mathf.Exp(0.25f * Gauss()), 0.6f, 1.6f);
            _scanMoveIsPan = isPan;
            _scanMoving = true;
        }

        private void ScanLookStep(HumanBehaviorProfile fit, Vector3 pathDir, bool hasPathDir, Vector3 eye, float basePitch,
                                  bool sprintScan, float now, float dt, out float yawStep, out float pitchStep)
        {
            float curYaw = Soldier.Yaw, curPitch = Soldier.Pitch;
            if (hasPathDir)
            {
                _scanAnchorYaw = Mathf.Atan2(pathDir.x, pathDir.z) * Mathf.Rad2Deg;
                if (fit.scanAnchorLeadSec > 0f && WayAheadYaw(eye, fit.scanAnchorLeadSec, out float ahead)) _scanAnchorYaw = ahead;
            }
            else if (_intent.hasLookPoint)
            {
                Vector3 toLook = _intent.lookPoint - eye;
                toLook.y = 0f;
                if (toLook.sqrMagnitude > 0.04f) _scanAnchorYaw = Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg;
            }
            _scanIsSprint = sprintScan;
            if (Soldier.IsSprinting)   // wf46
            {
                _scanLastSprintAt = now;
                if (_scanAltPanAt > 0f)
                {
                    _scanNextPanAt = Mathf.Min(_scanNextPanAt, Mathf.Max(_scanAltPanAt, now));
                    _scanAltPanAt = -1f;
                }
            }
            if (!_scanActive)
            {
                _scanActive = true;
                _scanMoving = false;
                _scanSplitPending = false;
                if (!hasPathDir && !_intent.hasLookPoint) _scanAnchorYaw = curYaw;
                _scanPriorPan = false;
                _scanLookPoint = eye + Quaternion.Euler(0f, curYaw, 0f) * Vector3.forward * 12f;
                _scanLookPitch = curPitch;
                _scanRestUntil = now + Random.Range(0.03f, 0.15f);
                _scanNextPanAt = now + Random.Range(0.05f, 0.40f);
                if (now - _outOfViewSince < 1.5f && _outOfViewSince > _killAt + 0.4f)      // an enemy has gone out of sight: the view stays there for a moment
                {
                    if (fit.scanAfterLossSec > 0f) _scanNextPanAt = Mathf.Max(_scanNextPanAt, _outOfViewSince + LogN(fit.scanAfterLossSec, 1f, 0.05f, 2.5f));
                }
                else if (fit.postKillFireMedianSec > 0f && now - _killAt < 2f) _scanRestUntil = _scanNextPanAt = now;      // he is down and the hold of RestAfterKill is over: the look goes on
                _scanLastPanSide = 0f;
                if (_spawnPanNow) { _spawnPanNow = false; _scanNextPanAt = now; _scanRestUntil = now; }   // the orienting turn starts as the spawn hold ends
                _scanAltPanAt = -1f;   // wf46
                _scanJit = Vector2.zero;
                _scanCorrPending = 0;
                _scanSteerInit = _gliding = false;
                _scanSteerDebt = 0f;
                _scanSteerStepDeg = Random.Range(Mathf.Max(0.5f, fit.scanSteerStepMinDeg), Mathf.Max(fit.scanSteerStepMinDeg, fit.scanSteerStepMaxDeg));
                if (_scanNextBehindAt < now) _scanNextBehindAt = now + ScanBehindGap(fit);
            }
            // v3i05 r2: while sprinting the view follows part of the run-direction turn (player: corr 0.51, slope 0.40),
            // collected and sent as small mouse sub-movements of 2.5-6 deg, never as a smooth glide
            float steerGain = sprintScan ? fit.scanSprintSteerGain : fit.scanWalkFollow;
            if (steerGain > 0f && hasPathDir)
            {
                if (!_scanSteerInit) { _scanSteerAnchor = _scanAnchorYaw; _scanSteerInit = true; _scanSteerDebt = 0f; }
                float prevSteer = _scanSteerAnchor;
                _scanSteerAnchor = Mathf.LerpAngle(_scanSteerAnchor, _scanAnchorYaw, 1f - Mathf.Exp(-dt / 0.25f));
                float owedMax = fit.scanSteerGlide > 0f ? 120f : 40f;
                _scanSteerDebt = Mathf.Clamp(_scanSteerDebt + steerGain * Mathf.DeltaAngle(prevSteer, _scanSteerAnchor), -owedMax, owedMax);
            }
            else { _scanSteerInit = false; _scanSteerDebt = 0f; }
            yawStep = 0f;
            pitchStep = 0f;
            bool steerNow = !_scanMoving && !_scanSplitPending && _scanCorrPending == 0
                            && Mathf.Abs(_scanSteerDebt) > (now >= _scanRestUntil ? _scanSteerStepDeg : Mathf.Max(9f, _scanSteerStepDeg));
            if (fit.scanSteerGlide > 0f) yawStep = WayGlide(fit, steerNow, eye, now, dt);
            else if (steerNow)
            {
                float sy = Mathf.Clamp(_scanSteerDebt, -14f, 14f);
                _scanSteerDebt -= sy;
                _scanSteerStepDeg = Random.Range(Mathf.Max(0.5f, fit.scanSteerStepMinDeg), Mathf.Max(fit.scanSteerStepMinDeg, fit.scanSteerStepMaxDeg));
                _scanLookPoint = eye + Quaternion.Euler(0f, sy, 0f) * (_scanLookPoint - eye);
                _scanPanGoalYaw += sy;
                StartScanMove(fit, now, curYaw, curPitch, curYaw + sy * Mathf.Clamp(1f + 0.1f * Gauss(), 0.75f, 1.25f),
                              Mathf.Clamp(curPitch + Gauss() * 0.3f, -30f, 40f), false, sprintScan);
            }
            if (_gliding) { }                    // the view turns with the way
            else if (_scanMoving)
            {
                float u;
                if (_scanStyle >= 0 && fit.panRateNoise > 0f)
                {
                    // speed noise inside the pan: the pan's clock runs at an AR(1)-jittered rate, so it still lands where aimed
                    float rk = Mathf.Exp(-dt / Mathf.Max(0.01f, fit.panRateNoiseTauSec));
                    _scanRateN = rk * _scanRateN + Mathf.Sqrt(Mathf.Max(0f, 1f - rk * rk)) * fit.panRateNoise * Gauss();
                    _scanU += dt * Mathf.Clamp(1f + _scanRateN, 0.3f, 1.8f) / Mathf.Max(0.02f, _scanMoveDur);
                    u = Mathf.Clamp01(_scanU);
                }
                else u = Mathf.Clamp01((now - _scanMoveStart) / Mathf.Max(0.02f, _scanMoveDur));
                // the player's style curves already hold their own timing asymmetry, so they are not skewed again
                if (_scanPointed > 0f) u -= _scanPointed * Mathf.Sin(2f * Mathf.PI * u) / (2f * Mathf.PI);
                float uw = _scanStyle >= 0 ? u : Mathf.Pow(u, _scanMoveSkew);
                float s = _scanStyle >= 0 ? PanStyleS(_scanStyle, uw) : uw * uw * uw * (10f + uw * (-15f + 6f * uw));
                if (_scanDual)
                    s = _scanSubW1 * MinJerk(uw / _scanSubE1) + (1f - _scanSubW1) * MinJerk((uw - _scanSubO2) / (1f - _scanSubO2));
                float dYaw = _scanToYaw - _scanFromYaw, dPit = _scanToPitch - _scanFromPitch;
                float len = Mathf.Max(0.001f, Mathf.Sqrt(dYaw * dYaw + dPit * dPit));
                float bow = _scanMoveBow * Mathf.Sin(Mathf.PI * s);
                float wobble = _scanWobbleAmp != 0f
                    ? _scanWobbleAmp * Mathf.Sin(2f * Mathf.PI * _scanWobbleCycles * u + _scanWobblePhase) * Mathf.Sin(Mathf.PI * u)
                    : 0f;
                yawStep = Mathf.DeltaAngle(curYaw, _scanFromYaw + dYaw * s - dPit / len * bow);
                float pitchGoal = _scanFromPitch + dPit * s + dYaw / len * bow;
                if (wobble != 0f) pitchGoal = Mathf.Clamp(pitchGoal + wobble, -30f, 40f);
                pitchStep = pitchGoal - curPitch;
                if (u >= 1f)
                {
                    _scanMoving = false;
                    if (_scanSplitPending) _scanRestUntil = now + Random.Range(0.08f, 0.15f); // mouse lift between two swipes
                    else
                    {
                        // v3i05: a pan that landed off is corrected 50-120 ms later (player 0.64 secondary peaks per pan)
                        // a corrective-style pan already made its second sub-movement inside the pan
                        if (_scanMoveIsPan && _scanStyle != 1 && Random.value < fit.scanPostPanCorrProb)
                            _scanCorrPending = Random.value < fit.scanSecondCorrProb ? 2 : 1;
                        if (_scanCorrPending > 0) _scanRestUntil = now + Random.Range(0.05f, 0.12f);
                        else BeginScanRest(fit, now);
                    }
                }
            }
            else if (now >= _scanRestUntil)
            {
                Vector3 toPt = _scanLookPoint - eye;
                toPt.y = 0f;
                float lookYaw = toPt.sqrMagnitude > 0.04f ? Mathf.Atan2(toPt.x, toPt.z) * Mathf.Rad2Deg : curYaw;
                // v3i09: a table offset is held relative to the run direction (the player holds the key and the view, not
                // a world point); the re-pan check and the small corrections below then use that direction
                // r2: it follows a run-direction turn with the same gain as the sprint steer (1 when walking), so the
                // steer and this hold do not fight; only for offsets picked on a path
                // r3: walking has no steer, so there the yaw stays fixed (a path bend would otherwise force a re-pan at
                // every waypoint); the last on-path run direction is kept when the path drops out for a frame
                if (_scanPriorPan && fit.scanPriorBodyRelative > 0f && _scanPriorHadPath)
                {
                    if (hasPathDir) _scanPriorLastAnchor = _scanAnchorYaw;
                    float follow = Mathf.Clamp01(steerGain);
                    lookYaw = _scanPriorAnchor + _scanPriorOff + follow * Mathf.DeltaAngle(_scanPriorAnchor, _scanPriorLastAnchor);
                }
                float maxOff = sprintScan ? Mathf.Max(5f, fit.scanSprintMaxOffsetDeg) : 180f;
                float offNow = Mathf.Abs(Mathf.DeltaAngle(_scanAnchorYaw, curYaw));
                if (_scanSplitPending)
                {
                    _scanSplitPending = false;
                    StartScanMove(fit, now, curYaw, curPitch, _scanSplitYaw, _scanSplitPitch, true, sprintScan);
                }
                else if (_scanCorrPending > 0)
                {
                    // corrective sub-movement onto the chosen point: most of the error, never below ~0.6 deg
                    _scanCorrPending--;
                    float eYaw = Mathf.DeltaAngle(curYaw, _scanPanGoalYaw), ePit = _scanLookPitch - curPitch;
                    float g = Random.Range(0.7f, 1.0f);
                    float cx = eYaw * g + Gauss() * 0.25f, cy = ePit * g * 0.5f + Gauss() * 0.15f;
                    float cm = Mathf.Sqrt(cx * cx + cy * cy);
                    if (cm < 0.6f)
                    {
                        float ca = Random.value * 2f * Mathf.PI, camp = Mathf.Clamp(1.2f * Mathf.Exp(0.5f * Gauss()), 0.6f, 4f);
                        cx = Mathf.Cos(ca) * camp; cy = Mathf.Sin(ca) * camp * fit.scanMicroPitchRatio;
                    }
                    else if (cm > 12f) { cx *= 12f / cm; cy *= 12f / cm; }
                    StartScanMove(fit, now, curYaw, curPitch, curYaw + cx, Mathf.Clamp(curPitch + cy, -30f, 40f), false, sprintScan);
                }
                else if (now >= _scanNextPanAt || offNow > maxOff + 5f
                         || (offNow > 120f && now >= _scanBehindHoldUntil && fit.scanOffsetPriorWeight <= 0f) // the prior allows backing up
                         || Mathf.Abs(Mathf.DeltaAngle(curYaw, lookYaw)) > (sprintScan ? 15f : Mathf.Clamp(fit.scanWalkRepanDriftDeg, 5f, 90f)))
                {
                    float goalYaw = ChooseScanPanYaw(fit, eye, curYaw, sprintScan, now, out float sight, out bool behind);
                    _scanPriorHadPath = hasPathDir;
                    _scanPriorLastAnchor = _scanAnchorYaw;
                    if (_scanPriorPan && fit.scanPriorBodyRelative > 0f)
                    {
                        // r3: the new offset is measured from the current run direction, so steer still owed for the old
                        // one would be sent twice (2-3 re-pans after every sprint corner)
                        _scanSteerDebt = 0f;
                        _scanSteerAnchor = _scanAnchorYaw;
                    }
                    if (behind) _scanBehindHoldUntil = now + Random.Range(0.4f, 1.0f);
                    _scanLookPoint = eye + Quaternion.Euler(0f, goalYaw, 0f) * Vector3.forward * Mathf.Clamp(sight, fit.scanOffsetPriorSample > 0f ? 12f : 3f, 25f);
                    _scanLookPitch = Mathf.Clamp(LookPitch(fit, basePitch, sight) + Gauss() * fit.scanPitchSdDeg, -25f, 35f);
                    float turn = Mathf.DeltaAngle(curYaw, goalYaw);
                    float size = Mathf.Abs(turn);
                    if (size > 10f) _scanLastPanSide = Mathf.Sign(turn);
                    // the vertical part of a sideways pan (dy): ~sqrt(size), heavy-tailed, drifting down; corrections re-centre later
                    float dy = fit.scanPanDownBiasDeg * Mathf.Sqrt(size / 35f) + LaplaceSample(fit.scanPanDyScale * Mathf.Sqrt(size));
                    float pitchGoal = Mathf.Clamp(curPitch + dy + (_scanLookPitch - curPitch) * 0.3f, -30f, 40f);
                    // v3i05: the hand lands off along the pan (sd scanPanEndErrFrac x size); a correction follows
                    float landErr = fit.scanPanEndErrFrac > 0f ? Mathf.Sign(turn) * Mathf.Clamp(Gauss() * fit.scanPanEndErrFrac * size, -12f, 12f) : 0f;
                    _scanPanGoalYaw = curYaw + turn;
                    if (size > fit.scanSplitDeg)
                    {
                        float frac = Random.Range(0.55f, 0.75f);
                        _scanSplitPending = true;
                        _scanSplitYaw = curYaw + turn + landErr;
                        _scanSplitPitch = pitchGoal;
                        StartScanMove(fit, now, curYaw, curPitch, curYaw + turn * frac, curPitch + (pitchGoal - curPitch) * frac, true, sprintScan);
                    }
                    else
                    {
                        StartScanMove(fit, now, curYaw, curPitch, curYaw + turn + landErr, pitchGoal, true, sprintScan);
                    }
                    // v3i25: walking just after losing an enemy the player watches and pans less (49 a minute in the 1-3 s after a
                    // sighting vs 62 later; the bot panned 76 and 74)
                    // wf46: a bot that only intends to sprint (flag set, not sprinting) paces its pans like a walker
                    bool gapSprint = sprintScan && !(fit.scanGapNeedsActualSprint && now - _scanLastSprintAt > fit.scanSprintGraceSec);
                    float threatGap = gapSprint ? 1f : Mathf.Clamp(fit.scanWalkInterPanScale, 0.5f, 3f)
                        * (fit.scanThreatInterPanScale != 1f && ScanThreatFresh(fit, now) ? Mathf.Clamp(fit.scanThreatInterPanScale, 0.5f, 3f) : 1f);
                    float gapBase = fit.scanInterPanMedianSec * Mathf.Exp(fit.scanInterPanSigma * Gauss());
                    _scanNextPanAt = now + _scanMoveDur + Mathf.Clamp(gapBase
                                     * (gapSprint ? Mathf.Clamp(fit.scanSprintRestScale, 0.2f, 2f) : 1f) * threatGap, 0.1f, 4f);
                    _scanAltPanAt = fit.scanGapNeedsActualSprint && sprintScan && !gapSprint
                        ? now + _scanMoveDur + Mathf.Clamp(gapBase * Mathf.Clamp(fit.scanSprintRestScale, 0.2f, 2f), 0.1f, 4f)
                        : -1f;
                }
                else if (fit.scanMicroProb < 1f && Random.value >= fit.scanMicroProb) BeginScanRest(fit, now);
                else
                {
                    // a small correction: part of the error to the look point plus a random hand movement (more vertical than pans)
                    float eYaw = Mathf.DeltaAngle(curYaw, lookYaw), ePit = _scanLookPitch - curPitch;
                    float amp = Mathf.Clamp(fit.scanMicroAmpMedianDeg * Mathf.Exp(fit.scanMicroAmpSigma * Gauss())
                                            * (sprintScan ? Mathf.Clamp(fit.scanSprintMicroScale, 0.3f, 3f) : 1f), 0.3f, 14f);
                    float mx, my;
                    if (Random.value < fit.scanMicroCorrectProb && eYaw * eYaw + ePit * ePit > 0.25f)
                    {
                        float g = Random.Range(0.5f, 1.0f);
                        mx = eYaw * g + Gauss() * 0.3f * amp;
                        my = ePit * g + Gauss() * 0.3f * amp * fit.scanMicroPitchRatio;
                    }
                    else
                    {
                        float ang = Random.value * 2f * Mathf.PI;
                        mx = Mathf.Cos(ang) * amp;
                        my = Mathf.Sin(ang) * amp * fit.scanMicroPitchRatio;
                    }
                    float m = Mathf.Sqrt(mx * mx + my * my);
                    if (m > 14f) { mx *= 14f / m; my *= 14f / m; }
                    StartScanMove(fit, now, curYaw, curPitch, curYaw + mx, Mathf.Clamp(curPitch + my, -30f, 40f), false, sprintScan);
                }
            }
            // tiny AR(1) hand tremor (~30 ms), on top of everything
            float a = Mathf.Exp(-dt / 0.03f);
            float jsd = fit.scanJitterDeg * Mathf.Sqrt(Mathf.Max(0f, 1f - a * a));
            if (!_scanMoving)
            {
                float jScale = sprintScan ? fit.scanSprintJitterScale : fit.scanWalkJitterScale;
                if (jScale != 1f) jsd *= Mathf.Max(0f, jScale);   // v3i29: still hand between moves
            }
            Vector2 jit = new Vector2(_scanJit.x * a + Gauss() * jsd, _scanJit.y * a + Gauss() * jsd * 0.6f);
            yawStep += jit.x - _scanJit.x;
            pitchStep += jit.y - _scanJit.y;
            _scanJit = jit;
        }

        /// <summary>v3i21: any fight key-mix knob is on.</summary>
        private static bool FightKeyMixOn(HumanBehaviorProfile fit) =>
            fit.fightFwdKeepProb < 1f || fit.fightFwdKeepProbAds >= 0f || fit.fightBackProb > 0f ||
            (fit.fightKeyMixLostSight && fit.fightFwdKeepProbLost >= 0f);   // v3i29: the segment roll is drawn when only the lost-sight keep is set

        private float _wallBackUntil;
        private float _nextKnifeTest;
        private static readonly float KnifeWithin = LR2RunFlags.Number("-lr2BotKnife", 0f);

        /// <summary>v3i21: a wall, clip or navmesh edge within 1.5 m behind (no back-off into it).</summary>
        private bool BackBlocked(Vector3 fwdBody)
        {
            Vector3 back = -fwdBody;
            Vector3 o = transform.position + Vector3.up * 1.0f;
            if (Physics.Raycast(o, back, 1.5f, LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore))
                return true;
            // review: start the navmesh probe on the navmesh (an off-mesh start would always read as blocked)
            if (!NavMesh.SamplePosition(transform.position, out var nh, 0.6f, NavMesh.AllAreas)) return false;
            return NavMesh.Raycast(nh.position, nh.position + back * 1.5f, out _, NavMesh.AllAreas);
        }

        /// <summary>v3i09 r2: a wall or object within 0.9 m on that side of the body (chest height).</summary>
        private bool StrafeBlocked(float dir)
        {
            Vector3 side = transform.right * Mathf.Sign(dir);
            Vector3 o = transform.position + Vector3.up * 1.0f;
            if (Physics.Raycast(o, side, 0.9f, LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore))
                return true;
            // r3: a navmesh edge (ledge, drop, stair side) within 1 m on that side
            return NavMesh.Raycast(transform.position, transform.position + side * 1.0f, out _, NavMesh.AllAreas);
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
            _farGateOnly = false;   // v3i38: set when only the far-range fire gate widening let this frame fire
            bool visible = bb.targetVisible && target != null;
            bool dumb = Archetype == BotArchetype.DumbRobotic;
            HumanBehaviorProfile fit = ActiveFitProfile(dumb);
            float tierF = ContinuousTier;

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
                            _burstShotsLeft = SampleCurveInt(DumbBurstSizeByTier, tierF);
                        }
                        dFire = true;
                    }
                }
                input.fire = dFire;
                _strafeDir = 0f;
                input.aim = visible && dist > 12f;
                return;
            }

            // B206 press model: a timed press ends on schedule and the next follows after a short gap (a tap string or the
            // next spray). ADS, stop-to-shoot and the trigger delay stay as decided for the engagement.
            if (fit != null && fit.pressModel && _pressReleaseAt > 0f && now >= _pressReleaseAt)
            {
                _pressReleaseAt = -1f;
                if (_burstShotsLeft > 0)
                {
                    _burstShotsLeft = 0;
                    _pressPlannedRelease = true;
                    float gap = _pressIsTap
                        ? Mathf.Clamp(fit.tapGapSec * Mathf.Exp(fit.tapGapSigma * Gauss()), 0.02f, 0.5f)
                        : Mathf.Clamp(fit.sprayGapSec * Mathf.Exp(fit.sprayGapSigma * Gauss()), 0.03f, 1.5f);
                    if (tierF < 0f) gap = Mathf.Max(gap, -0.35f * tierF);          // and a breath between them
                    _burstPauseUntil = Mathf.Max(_burstPauseUntil, now + gap);
                    AfterString(fit, _pressIsTap, now);
                }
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
            if (FiresOnAfterKill(fit, gun, now))
            {
                fire = true;
                _burstShotsLeft = 999;
            }
            else if (intentToShoot && now >= _reactionReadyAt)
            {
                Vector3 rawAimSpot = (fit != null && _useHead) ? target.HeadPosition : target.ChestPosition;
                Vector3 toTarget = rawAimSpot - Soldier.AimOrigin;
                Vector3 gatedTargetDir = toTarget;
                if (fit != null && !_useHead)
                {
                    Vector2 tgtYp = LR2Math.DirectionToYawPitch(toTarget);
                    tgtYp.y = Mathf.Clamp(tgtYp.y + AppliedAimHeightBiasDeg(dist, Soldier != null && Soldier.IsAiming), -80f, 80f);
                    gatedTargetDir = Quaternion.Euler(tgtYp.y, tgtYp.x, 0f) * Vector3.forward;
                }
                float angle = Vector3.Angle(Soldier.AimDirection, gatedTargetDir);
                float tolerance = Mathf.Max(d != null ? d.fireTolerance : 3.5f, Mathf.Atan2(0.45f, Mathf.Max(dist, 0.5f)) * Mathf.Rad2Deg);

                float capR = 0.42f;
                float rayDist = 0f;
                Vector3 segA = Vector3.zero, segB = Vector3.zero;
                if (fit != null)
                {
                    capR = SampleCurve(FitCapsuleRadiusMetersByTier, tierF);
                    segA = new Vector3(target.ChestPosition.x, Mathf.Max(target.Position.y + 0.25f, target.ChestPosition.y - 0.42f), target.ChestPosition.z);
                    segB = _useHead ? (target.HeadPosition + Vector3.up * 0.06f) : (target.ChestPosition + Vector3.up * 0.16f);
                    rayDist = RayDistanceToSegment(Soldier.AimOrigin, Soldier.AimDirection, segA, segB);
                }

                float fitTol = fit != null ? Mathf.Clamp(Mathf.Atan2(capR * 1.15f, Mathf.Max(dist, 1.5f)) * Mathf.Rad2Deg, 3.2f, 10.0f) : tolerance;
                Vector3 flickGoalDir = Quaternion.Euler(_flickGoalPitch, _flickGoalYaw, 0f) * Vector3.forward;
                bool flickShot = _flickActive && (_flickPreFire || _fastReactPreAim)
                    && _flickProgress >= (_fastReactPreAim ? 0.48f : 0.84f)
                    && angle <= (fit != null ? fitTol * (_fastReactPreAim ? 2.10f : 1.5f) : tolerance * 1.5f)
                    && Vector3.Angle(flickGoalDir, gatedTargetDir) <= (fit != null ? fitTol * (_fastReactPreAim ? 1.95f : 1.4f) : tolerance * 1.5f)
                    && (fit == null || _fastReactPreAim || (rayDist <= capR * 1.35f && RayDistanceToSegment(Soldier.AimOrigin, flickGoalDir, segA, segB) <= capR * 1.25f));
                if (flickShot && _burstShotsLeft <= 0) _statFlickPreFires++;

                float delayedSlack = (fit != null && now - _lastTargetAcquireAt > 0.34f) ? 2.60f : 1.0f;
                float hipConeMult = (fit != null && (Soldier == null || !Soldier.IsAiming)) ? 1.28f : 1.0f;
                bool onTarget = fit != null ? (rayDist <= capR * delayedSlack * hipConeMult && angle <= Mathf.Max(fitTol * 1.50f * delayedSlack * hipConeMult, 5.8f)) : (angle <= tolerance);
                // v3i38 (wf_669db6e7-315: at 25 m+ sights up the player fires at 2-4 deg, the bot's metric gate is 1.1-1.8 deg): the
                // gate widens by fireGateFarGainMPerM per metre past fireGateFarStartM. 0 = old. Frames only this lets fire do not brake.
                bool farWidened = false;
                if (!onTarget && fit != null && fit.fireGateFarGainMPerM > 0f && dist > fit.fireGateFarStartM)
                {
                    float farExtraM = Mathf.Min(fit.fireGateFarGainMPerM * (dist - fit.fireGateFarStartM), capR * 4f);   // review: capped
                    onTarget = rayDist <= capR * delayedSlack * hipConeMult + farExtraM && angle <= Mathf.Max(fitTol * 1.50f * delayedSlack * hipConeMult, 5.8f);
                    farWidened = onTarget;
                }
                aimWithinBrakeCone = fit != null ? (rayDist <= capR * 1.55f && angle <= fitTol * 1.80f) : (angle <= tolerance * 2.0f);
                bool midSprayHold = fit != null && _burstShotsLeft > 0 && angle <= Mathf.Max(fitTol * 4.5f, 20.0f);
                if (fit != null && _burstShotsLeft > 0 && angle > Mathf.Max(fitTol * 5.2f, 25.0f) && !PressLatched(fit, now)) EndBurstEarly(fit, now);

                if (onTarget || flickShot || midSprayHold)
                {
                    if (fit != null && _burstShotsLeft <= 0 && _onTargetEnteredAt < 0f)
                    {
                        _onTargetEnteredAt = now;
                        if (_onTargetPreFire) _triggerDelayUntil = now;
                        else _triggerDelayUntil = now + Mathf.Clamp(
                            fit.triggerDelayMedianSec * Mathf.Exp(fit.triggerDelaySigma * Gauss()), 0.020f, 0.24f);
                    }
                    bool triggerReady = fit == null || flickShot || _burstShotsLeft > 0 || now >= _triggerDelayUntil;
                    if (triggerReady && now >= _burstPauseUntil
                        && !(fit != null && _burstShotsLeft <= 0 && StillClosingFromBelow(fit, gatedTargetDir, input.look.y, now))
                        && !PressWaits(fit, now))
                    {
                        if (_burstShotsLeft <= 0)
                        {
                            float baseMean = fit != null
                                ? (dist < 8f ? fit.burstMeanClose : (_burstWantsAds ? fit.burstMean : fit.burstMeanHip))
                                : (d != null ? Random.Range(d.burstSize.x, d.burstSize.y + 1) : 4f);
                            if (fit != null && fit.pressModel)
                            {
                                // B206 (user 12-10 18:30, "look at my tap firing by distance, how long I hold it down"): player
                                // 2aiA presses are taps (~0.11 s) or sprays (~1 s); taps 19 % at 0-8 m, 35 % at 8-25 m, 64 % at
                                // 25-40 m, 84 % past 40 m. The press ends on time; the gun's rate decides the rounds (1-2 a tap).
                                float pTap = Mathf.Clamp(fit.tapProbNear + (fit.tapProbFar - fit.tapProbNear)
                                    / (1f + Mathf.Exp(-(dist - fit.tapDistMid) / Mathf.Max(0.5f, fit.tapDistWidth))), 0.03f, 0.97f);
                                _pressIsTap = Random.value < pTap;
                                float hold = _pressIsTap
                                    ? Mathf.Clamp(fit.tapHoldSec * Mathf.Exp(fit.tapHoldSigma * Gauss()), 0.06f, 0.24f)
                                    : Mathf.Clamp(fit.sprayHoldSec * Mathf.Exp(fit.sprayHoldSigma * Gauss()), 0.26f, 3.5f);
                                if (tierF < 0f && !_pressIsTap) hold *= 1f + 0.45f * tierF;      // shorter bursts
                                _pressReleaseAt = now + hold;
                                _burstShotsLeft = 999;
                                _latchOffAt = -1f;
                            }
                            else if (fit != null)
                            {
                                int baseBurst = Mathf.Clamp(Mathf.RoundToInt(baseMean * Mathf.Exp(0.32f * Gauss())), 10, 28);
                                _burstShotsLeft = _intent.burstStyle == BotBurstStyle.Tap ? Mathf.Clamp(Mathf.RoundToInt(baseBurst * 0.78f), 8, 22)
                                                : _intent.burstStyle == BotBurstStyle.Burst ? Mathf.Clamp(Mathf.RoundToInt(baseBurst * 0.95f), 10, 26)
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
                        // review: only a burst started by the widened gate skips the brake (sprays and flick shots brake as before)
                        _farGateOnly = farWidened && !flickShot && !midSprayHold;
                    }
                }
                else if (fit != null ? (rayDist > capR * 2.2f || angle > fitTol * 2.2f) : (angle > tolerance * 2.4f))
                {
                    _onTargetEnteredAt = -1f;
                }
            }
            else if (fit != null && !visible && _burstShotsLeft > 0 && _intent.allowFire && gun != null && !gun.IsReloading &&
                     now >= _burstPauseUntil && (now - _lastShotFiredAt) < fit.lostSightFireSec &&
                     (now < _lostFireUntil     // 12-14: the held aim keeps firing at the spot the enemy left (sampled in BeginLostSightSettle)
                      || target == null || (bb.TimeSinceSeen < fit.lostSightFireSec && Vector3.Angle(Soldier.AimDirection, (bb.targetLastKnown + Vector3.up * 1.3f) - Soldier.AimOrigin) < 12f)))
            {
                if (now >= _lostFireUntil) _burstShotsLeft = Mathf.Min(_burstShotsLeft, 4);
                fire = true;
            }
            else if (fit != null && !visible && now < _postKillFireUntil && _burstShotsLeft > 0 && gun != null && !gun.IsReloading && now >= _burstPauseUntil)
            {
                _burstShotsLeft = Mathf.Min(_burstShotsLeft, 3);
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
                     && bb.ammo01 > 0.3f && now >= _reactionReadyAt && now >= _burstPauseUntil && PreFireExpectedSpot(bb, d, now))
            {
                if (_burstShotsLeft <= 0) _burstShotsLeft = fit != null ? Random.Range(4, 6) : Random.Range(2, 4);
                fire = true;
            }

            // 12-22 B1: the planned press is kept (before the reload rules, which run only while the trigger is up)
            if (fit != null && PressLatched(fit, now) && _intent.allowFire && !_intent.throwGrenade && !_intent.forceReload &&
                gun != null && !gun.IsReloading && gun.AmmoInMagazine > 0)
            {
                bool gone = !visible || target == null || !target.IsAlive ||
                            Vector3.Angle(Soldier.AimDirection, target.ChestPosition - Soldier.AimOrigin) > 25f;
                if (!gone) _latchOffAt = -1f;
                else if (_latchOffAt < 0f)
                    _latchOffAt = now + Mathf.Clamp(fit.pressLatchTailMedianSec * Mathf.Exp(fit.pressLatchTailSigma * Gauss()), 0.02f, 1.2f);
                if (!gone || now < Mathf.Max(_latchOffAt, _lostFireUntil))
                {
                    fire = true;
                    _burstShotsLeft = 999;
                }
                else
                {
                    fire = false;
                    _burstShotsLeft = 0;
                    _pressPlannedRelease = true;   // the tail is the release lag
                    _onTargetEnteredAt = -1f;
                    _burstPauseUntil = Mathf.Max(_burstPauseUntil, now + Mathf.Clamp(fit.sprayGapSec * Mathf.Exp(fit.sprayGapSigma * Gauss()), 0.03f, 1.5f));
                }
            }

            // Reload discipline: post-spray reloads + disengaged tactical top-offs around ~15-20 rounds remaining
            float reloadFrac = fit != null ? fit.reloadAmmoFrac : 0.35f;
            bool onEmpty = FingerStaysOnEmpty(fit, gun, now);
            if (gun != null && !gun.IsReloading)
            {
                if (gun.AmmoInMagazine <= 0 && gun.ReserveAmmo <= 0 && gun.Definition != null)
                {
                    gun.AddReserveAmmo(gun.Definition.startingReserve);
                    input.reload = true;
                }
                else if (gun.AmmoInMagazine <= 0 && gun.ReserveAmmo > 0)
                {
                    if (fit != null && fit.emptyReloadDelayMax > 0f)
                    {
                        // v3i10: let go of the trigger, a beat, then reload (holding it on empty would auto-reload at once)
                        if (_emptyReloadForShotAt != _lastOwnShotAt)
                        {
                            _emptyReloadForShotAt = _lastOwnShotAt;
                            _emptyReloadAt = _lastOwnShotAt + Random.Range(fit.emptyReloadDelayMin, Mathf.Max(fit.emptyReloadDelayMin, fit.emptyReloadDelayMax));
                        }
                        input.fire = false;
                        fire = false;
                        if (now >= _emptyReloadAt && !onEmpty) input.reload = true;
                    }
                    else input.reload = true;
                }
                else if (fit != null && fit.reloadProbByFill != null && fit.reloadProbByFill.Length > 0)
                {
                    // 12-22 B4: one draw per shot string by how full the magazine is, at the player's delay after the last round
                    if (!fire && (!visible || _burstShotsLeft <= 0) && _lastOwnShotAt > 0f && gun.ReserveAmmo > 0)
                    {
                        if (_postBurstReloadRolledForShotAt < _lastOwnShotAt)
                        {
                            _postBurstReloadRolledForShotAt = _lastOwnShotAt;
                            int bins = fit.reloadProbByFill.Length;
                            int bin = Mathf.Clamp((int)(gun.AmmoInMagazine / (float)Mathf.Max(1, gun.MagazineSize) * bins), 0, bins - 1);
                            _reloadDrawYes = gun.AmmoInMagazine < gun.MagazineSize && Random.value < fit.reloadProbByFill[bin];
                            _postBurstReloadReadyAt = _lastOwnShotAt + Mathf.Clamp(fit.reloadDrawDelayMedianSec * Mathf.Exp(fit.reloadDrawDelaySigma * Gauss()), 0.08f, 3f);
                            _postBurstReloadAllowVisible = Random.value < fit.reloadWhileVisibleProb;
                        }
                        // review: a full magazine ends the draw (the wish would stay on every frame and stop all sprints); with the
                        // enemy in view the string must be over (0.25 s without a round, as measured), not between two taps
                        if (_reloadDrawYes && gun.AmmoInMagazine < gun.MagazineSize && now >= _postBurstReloadReadyAt && now >= _postKillHoldUntil &&
                            (!visible || (_postBurstReloadAllowVisible && now - _lastOwnShotAt >= 0.25f)))
                            input.reload = true;
                    }
                }
                else if (fit != null && !fire && (!visible || _burstShotsLeft <= 0) && now >= _postKillHoldUntil &&
                         ((bb.ammo01 < reloadFrac) || (!visible && bb.TimeSinceSeen > 0.40f && bb.ammo01 < fit.reloadTopOffFrac)) && gun.ReserveAmmo > 0)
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
            if (gun != null && gun.IsReloading) _reloadDrawYes = false;   // review: the drawn reload has started
            if (_intent.throwGrenade && fit == null) input.grenade = true;
            if (fit != null && fit.grenadeStopProb >= 1f && fit.grenadeStopSec > 0f && _intent.throwGrenade && now >= _grenadeStopUntil) _grenadeStopUntil = now + fit.grenadeStopSec;
            if (fit != null) WatchThrow(fit, ref input, now);
            if (_intent.forceReload && gun != null && !gun.IsReloading && gun.AmmoInMagazine < gun.MagazineSize && gun.ReserveAmmo > 0)
                input.reload = true;
            if (input.reload) { fire = false; _burstShotsLeft = 0; }
            if (_burstShotsLeft <= 0) _pressReleaseAt = -1f; // a press cut short (reload, aim walked off) is over
            // B206: trigger release lag. A player's finger comes off ~0.1-0.3 s after the reason to stop (target down, out of
            // view, aim pulled off), so sprays end with a round or two more, some into empty space, and no burst is a single
            // shot (player 2aiA: 0 % single-shot bursts, 7-8 % of shots > 20 deg off any enemy; bots: 4 % and 1 %).
            if (fit != null && fit.triggerReleaseLagSec > 0f)
            {
                bool canHold = gun != null && !gun.IsReloading && gun.AmmoInMagazine > 0 && !input.reload;
                if (fire || !canHold || !_prevFireOut || _pressPlannedRelease) // a timed press already holds as long as the player
                {
                    _triggerReleaseAt = -1f;
                }
                else
                {
                    if (_triggerReleaseAt < 0f)
                        _triggerReleaseAt = now + Mathf.Clamp(fit.triggerReleaseLagSec * Mathf.Exp(0.35f * Gauss()), 0.05f, 0.40f);
                    if (now < _triggerReleaseAt) fire = true;
                    else _triggerReleaseAt = -1f;
                }
            }
            if (onEmpty && !input.reload) fire = true;
            _pressPlannedRelease = false;
            _prevFireOut = fire;
            var specBot = gun != null ? gun.Special : null;
            if (specBot != null && specBot.Kind == LR2.Weapons.Special.SpecialWeaponKind.Gatling)
            {
                // held through spin-up instead of short taps, but only after the reaction time and with the barrels near the man
                if (visible && _intent.allowFire && !input.reload && now >= _reactionReadyAt
                    && Vector3.Angle(Soldier.AimDirection, target.ChestPosition - Soldier.AimOrigin) <= (gun.TriggerHeld ? 18f : 9f))
                    fire = true;
            }
            else if (specBot != null && specBot.Kind == LR2.Weapons.Special.SpecialWeaponKind.RailRifle)
            {
                // the charge starts when the aim is near; near full charge (when letting go would no longer save the slug) it must be on the man
                float cone = specBot.RailCharge01 < 0.8f ? 12f : Mathf.Max(2.2f, Mathf.Atan2(0.5f, Mathf.Max(dist, 1f)) * Mathf.Rad2Deg);
                fire = visible && _intent.allowFire && !input.reload && now >= _reactionReadyAt && dist <= 120f
                       && Vector3.Angle(Soldier.AimDirection, target.ChestPosition - Soldier.AimOrigin) <= cone;
            }
            else if (specBot != null && visible && _intent.allowFire)
            {
                if (specBot.Kind == LR2.Weapons.Special.SpecialWeaponKind.LaserRifle && specBot.LaserHeat01 > 0.82f)
                    fire = false; // feather laser to avoid 2.1 s overheat
                else if (specBot.Kind == LR2.Weapons.Special.SpecialWeaponKind.ArcGun && dist > 14f)
                    fire = false; // never waste arc charges outside max range
            }
            // the single-shot guns of the bigger roster: the finger comes off after a round and presses again, only near the man
            if (fire && gun != null && gun.IsRosterGun && gun.Definition != null && !gun.Definition.allowAuto && gun.TriggerHeld
                && now - _lastOwnShotAt >= gun.Definition.SecondsBetweenShots * 1.15f + 0.04f)
                input.fire = false;
            else if (fire && gun != null && gun.IsRosterGun && gun.Definition != null && !gun.Definition.allowAuto && !gun.TriggerHeld && now - _lastOwnShotAt < 1.5f
                     && visible && Vector3.Angle(Soldier.AimDirection, target.ChestPosition - Soldier.AimOrigin) > Mathf.Max(3f, Mathf.Atan2(0.5f, Mathf.Max(dist, 1f)) * Mathf.Rad2Deg))
                input.fire = false;
            else input.fire = fire;

            // B183 P1.4: Just-in-time ADS (raise right before firing; rare 18% idle ADS when visible & not firing)
            bool wantAds;
            bool preFireAdsRaise = false;   // v3i29 review: a raise for an imminent shot is never held back by the settle rule
            if (fit != null)
            {
                if (now >= _idleAdsRollAt)
                {
                    _idleAdsRollAt = now + Random.Range(0.45f, 1.15f);
                    _idleAdsActive = visible && Random.value < fit.adsHoldIdleProb && (fit.idleAdsMinDistM <= 0f || dist > fit.idleAdsMinDistM);
                }
                float plannedFireAt = Mathf.Max(_reactionReadyAt, _triggerDelayUntil, _burstPauseUntil);
                bool preFireAdsWindow = intentToShoot && now >= plannedFireAt - _adsLeadSec;
                bool keepAdsAcrossPause = intentToShoot && _burstPauseUntil > now && (_burstPauseUntil - now) <= fit.adsKeepPauseSec;
                bool holdAdsBriefLoss = !visible && target != null && bb.TimeSinceSeen < 0.22f && _burstWantsAds;
                bool postKillAdsHold = _postKillWasAds && now < _postKillAdsUntil;
                bool idleAds = _idleAdsActive;
                if (fit.adsMaxAimErrDeg > 0f && !fire)
                {
                    // v3i10: sights go up once the crosshair is near the target, not during the flick to it
                    float adsErr = (visible && Soldier != null) ? Vector3.Angle(Soldier.AimDirection, (_useHead ? target.HeadPosition : target.ChestPosition) - Soldier.AimOrigin) : 180f;
                    // v3i19: sights already up tolerate a wider error (a flick to the next target or recoil kick does not drop them)
                    float errLimit = fit.adsErrKeepDeg > 0f && Soldier != null && Soldier.IsAiming ? Mathf.Max(fit.adsMaxAimErrDeg, fit.adsErrKeepDeg) : fit.adsMaxAimErrDeg;
                    if (adsErr > errLimit) { preFireAdsWindow = false; keepAdsAcrossPause = false; idleAds = false; }
                }
                wantAds = _intent.forceAds || postKillAdsHold || holdAdsBriefLoss || ((fire || preFireAdsWindow || keepAdsAcrossPause) && _burstWantsAds) || idleAds;
                preFireAdsRaise = preFireAdsWindow && _burstWantsAds;
                if (input.reload) wantAds = false;
            }
            else
            {
                bool postKillAdsHold = _postKillWasAds && now < _postKillAdsUntil;
                wantAds = _intent.forceAds || postKillAdsHold ||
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
                    _hurtFlip = true;
                    _fightBack = false;                // v3i21 review: a hit bot dodges sideways, it does not keep backing straight off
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
                float pStop = fit.stopToShootProb;
                if (fit.stopByRange)
                {
                    // v3i05: the player stops more the further the enemy (8 % at 0-8 m to 50 % past 40 m)
                    float xs = (Mathf.Log(Mathf.Max(dist, 1f)) - Mathf.Log(Mathf.Max(1f, fit.stopDistMid))) / Mathf.Max(0.1f, fit.stopDistWidthLn);
                    pStop = fit.stopProbNear + (fit.stopProbFar - fit.stopProbNear) / (1f + Mathf.Exp(-xs));
                }
                _stopToShootThisBurst = Random.value < pStop;
            }
            float stopLeadTime = fit != null ? fit.keyReleaseLeadSec : 0.25f;
            _feetNow = FeetAreFree(fit, visible || (target != null && target.IsAlive && bb.TimeSinceSeen < 0.3f), now);
            float plannedBrakeAt = Mathf.Max(_reactionReadyAt, _triggerDelayUntil, _burstPauseUntil);
            bool brakingForShot = fit != null && !_feetNow && _stopToShootThisBurst && !bb.recentlyDamaged &&
                                  ((fire && !_farGateOnly) || (intentToShoot && aimWithinBrakeCone && now >= plannedBrakeAt - stopLeadTime));

            // Combat strafing (ADAD ~0.52 Hz) and Tactical Micro peek styles
            bool fightPlainSeg = false;         // v3i21: the fight key mix only shapes the plain A/D strafe, not directed peeks
            if (brakingForShot)
            {
                worldMove = Vector3.zero;
            }
            else if (_feetNow)      // the fingers walk (BotController.Fit.cs)
            {
                worldMove = Vector3.zero;
                _strafeDir = 0f;
            }
            else if (_intent.goal == BotGoal.Engage && (visible
                     || (fit != null && fit.lostSightStrafeSec > 0f && !(fit.fingers > 0f && fit.fightFeet > 0f) && target != null && target.IsAlive && bb.TimeSinceSeen < fit.lostSightStrafeSec)))
            {
                bool lostSightStrafe = !visible;   // v3i09 r2: after losing sight only the plain ADAD strafe runs
                if (_intent.peekStyle == BotPeekStyle.Jiggle && !lostSightStrafe)
                {
                    _strafeDir = Mathf.Sin(now * 3.2f) >= 0f ? 1f : -1f;
                    worldMove = worldMove * 0.45f + transform.right * _strafeDir * 0.95f;
                }
                else if (_intent.peekStyle == BotPeekStyle.HoldAngle && !lostSightStrafe)
                {
                    _strafeDir = 0f;
                    worldMove *= 0.15f;
                    if (visible || fit == null || fit.adsHoldLostSightSec >= 1.5f) wantAds = true;
                }
                else if (_intent.peekStyle == BotPeekStyle.WideSwing && !lostSightStrafe)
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
                        if (fit != null && FightKeyMixOn(fit))
                        {
                            // v3i21: one draw per strafe segment, latched for the segment (review: no W/S flicker as the
                            // sights go up and down or a wall comes into range mid-segment)
                            Vector3 fwdFlat = transform.forward; fwdFlat.y = 0f;
                            if (fwdFlat.sqrMagnitude > 1e-4f) fwdFlat.Normalize();
                            _fightRollU = Random.value;
                            _fightForceStrip = false;
                            _fightBack = fit.fightBackProb > 0f && Random.value < fit.fightBackProb && !BackBlocked(fwdFlat);
                            _fightBackSide = _fightBack && Random.value < fit.fightBackSideProb;
                            // a segment that would have been W alone and is stripped (hip threshold): strafe instead of standing, sometimes
                            // v3i33: optionally against the threshold in force now (sights-up / lost-sight keep), else the hip one (old)
                            float stripKeep = fit.fightFwdKeepProb;
                            if (fit.fightStripStrafeAtCurrentKeep)
                            {
                                if (Soldier != null && Soldier.IsAiming && fit.fightFwdKeepProbAds >= 0f) stripKeep = fit.fightFwdKeepProbAds;
                                // review: the lost-sight keep only strips when the lost-sight key mix is on, else no matching strip (W+A/D)
                                if (!visible && fit.fightFwdKeepProbLost >= 0f && fit.fightKeyMixLostSight) stripKeep = fit.fightFwdKeepProbLost;
                            }
                            if (!_fightBack && _fightRollU >= stripKeep && _strafeDir == 0f && fit.fightStripStrafeProb > 0f &&
                                Vector3.Dot(worldMove, fwdFlat) > 0.3f && Random.value < fit.fightStripStrafeProb)
                            {
                                float side = -_lastNonZeroStrafeSign;
                                if (!StrafeBlocked(side)) { _lastNonZeroStrafeSign = side; _strafeDir = side; }
                            }
                        }
                        float hz = fit != null ? Mathf.Max(0.20f, fit.strafeSwitchHz * SampleCurve(HumanStrafeHzMultByTier, tierF)) : 1.0f;
                        float baseInterval = fit != null ? (1.05f / hz)
                                           : (d != null ? Random.Range(d.strafeInterval.x, d.strafeInterval.y) : 0.8f);
                        _nextStrafeSwitch = now + baseInterval * Random.Range(0.75f, 1.35f);
                    }
                    if (lostSightStrafe && _strafeDir != 0f && StrafeBlocked(_strafeDir))
                    {
                        // a wall on that side: strafe the other way, or not at all
                        float other = -Mathf.Sign(_strafeDir);
                        if (StrafeBlocked(other)) _strafeDir = 0f;
                        else { _lastNonZeroStrafeSign = other; _strafeDir = other; }
                    }
                    worldMove = worldMove * 0.60f + transform.right * _strafeDir * 1.00f;
                    fightPlainSeg = true;
                }

                // Rare sprint-slides into mid/close fights (~0.5/min) — only intentional crouch trigger (P2.8/P2.10)
                float slideChance = fit != null ? Mathf.Clamp01(fit.slideRatePerMin * 0.08f) : (d != null ? d.slideChance : 0.04f);
                if (visible && !brakingForShot && !_slideUsed && dist < 14f && dist > 6f && Soldier.IsSprinting && Random.value < slideChance)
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

            // v3i05: far fights are fought standing or strafing, not walking at the enemy (player W-only at press 5 % / 1 %
            // at 25-40 / 40+ m; bot v3i04 62 % / 70 %)
            if (fit != null && fit.noForwardFireBeyondM > 0f && visible && dist > fit.noForwardFireBeyondM && !brakingForShot
                && _intent.goal == BotGoal.Engage && (fire || (intentToShoot && now >= plannedBrakeAt - stopLeadTime)))
            {
                Vector3 fwdBody = transform.forward;   // the axis input.move is built on
                fwdBody.y = 0f;
                if (fwdBody.sqrMagnitude > 1e-4f)
                {
                    fwdBody.Normalize();
                    float fwdPart = Vector3.Dot(worldMove, fwdBody);
                    if (fwdPart > 0f) worldMove -= fwdBody * fwdPart;
                }
            }

            bool microAdsWhileHidden = false;   // v3i09 r2: a prone ambush waits with sights up
            bool microAdsPeek = false;          // v3i19 review: a peek step raises before the target shows, on purpose
            bool microActive = false;
            // B151 Avatar Pilot 60Hz Action-Chunk Executor (B183: HoldAngle no longer forces crouch spam)
            if (TryGetActiveMicroStep(now, out var step))
            {
                microActive = true;
                switch (step.kind)
                {
                    case BotMicroActionKind.StrafeFire:
                        if (!brakingForShot) worldMove = worldMove * 0.35f + transform.right * (step.strafeDir != 0f ? step.strafeDir : 1f) * 0.95f;
                        if (step.ads && (fire || !visible)) { wantAds = true; microAdsPeek = true; }
                        break;
                    case BotMicroActionKind.CrouchPeek:
                        if (fit == null) wantCrouch = Mathf.Sin(now * 3.8f) < 0.25f;
                        if (!brakingForShot) worldMove += transform.right * (step.strafeDir != 0f ? step.strafeDir : 1f) * 0.65f;
                        if (step.ads && (fire || !visible)) { wantAds = true; microAdsPeek = true; }
                        break;
                    case BotMicroActionKind.HoldAngle:
                        worldMove = Vector3.zero;
                        wantAds = fire || visible;
                        break;
                    case BotMicroActionKind.ProneAmbush:
                        wantProne = true;
                        worldMove = Vector3.zero;
                        wantAds = true;
                        microAdsWhileHidden = true;
                        break;
                    case BotMicroActionKind.ThrowFrag:
                        if (!_microStepActionFired) { _microStepActionFired = true; input.grenade = true; }
                        break;
                    case BotMicroActionKind.FallBackReload:
                        worldMove = -transform.forward * 0.85f;
                        _deliberateBackFrame = true;
                        if (gun != null && !gun.IsReloading && gun.AmmoInMagazine < gun.MagazineSize && gun.ReserveAmmo > 0)
                            input.reload = true;
                        break;
                }
            }

            // v3i21: the player's fight key mix, applied after the strafe blend and micro-steps so neither re-adds W.
            // Not while sprinting (a visible dash keeps its W) and not beyond the gun's effective range (the bot must close).
            if (fightPlainSeg && fit != null && FightKeyMixOn(fit) && _intent.goal == BotGoal.Engage && (visible || fit.fightKeyMixLostSight) && !brakingForShot &&
                !(Soldier != null && Soldier.IsSprinting) && dist <= bb.effectiveRange)
            {
                Vector3 fwdBody = transform.forward;   // the axis input.move is built on
                fwdBody.y = 0f;
                if (fwdBody.sqrMagnitude > 1e-4f)
                {
                    fwdBody.Normalize();
                    bool backing = false;
                    if (_fightBack && !microActive && visible)   // v3i29: no back-off while the target is out of sight (visible is always true here when the lost-sight knob is off)
                    {
                        if (BackBlocked(fwdBody)) { _fightBack = false; _fightForceStrip = true; }   // ends the back-off: A/D only, no W
                        else
                        {
                            worldMove = -fwdBody * 0.85f + (_fightBackSide ? transform.right * _strafeDir * 0.85f : Vector3.zero);
                            backing = true;
                            _deliberateBackFrame = true;
                        }
                    }
                    // the roll is per segment; the threshold follows the sights (the player lets go of W as the sights come up)
                    float keep = Soldier != null && Soldier.IsAiming && fit.fightFwdKeepProbAds >= 0f ? fit.fightFwdKeepProbAds : fit.fightFwdKeepProb;
                    if (!visible && fit.fightFwdKeepProbLost >= 0f) keep = fit.fightFwdKeepProbLost;   // v3i29 (visible is only false here when fightKeyMixLostSight is on)
                    if (!backing && (_fightForceStrip || _fightRollU >= keep))
                    {
                        float fwdPart = Vector3.Dot(worldMove, fwdBody);
                        if (fwdPart > 0f) worldMove -= fwdBody * fwdPart;
                    }
                }
            }

            // v3i09: sights come down soon after the target is lost (idle-ADS rolls, peek micro-steps and the min-hold
            // used to keep them up for 1-1.5 s)
            if (fit != null && fit.adsHoldLostSightSec < 1.5f && wantAds && !visible && !input.fire && !_intent.forceAds && !microAdsWhileHidden
                && !(_postKillWasAds && now < _postKillAdsUntil)
                && !(target != null && target.IsAlive && bb.TimeSinceSeen < Mathf.Max(0f, fit.adsHoldLostSightSec)))
                wantAds = false;
            bool adsRaiseBlocked = false;
            bool adsTurnDrop = false;
            if (fit != null && Soldier != null)
            {
                // v3i19 ADS rhythm (player: sights stay up through a target's flicker at cover; bot dropped and re-raised)
                bool sightsUp = Soldier.IsAiming;
                // review: only a lower the bot chose arms the refractory (not a reload, sprint or slide taking the sights down)
                bool forcedDown = input.reload || (gun != null && gun.IsReloading) || _slideFrame || Soldier.IsSprinting;
                if (_adsSightsPrev && !sightsUp && fit.adsReRaiseGapSec > 0f && !forcedDown)
                    _adsReRaiseAt = now + Mathf.Clamp(fit.adsReRaiseGapSec * Mathf.Exp(0.5f * Gauss()), 0.08f, 1.5f);
                _adsSightsPrev = sightsUp;
                // review: a live burst keeps its sights (fire or shots left), so a burst never goes to the hip with ADS sizes
                bool burstLive = fire || _burstShotsLeft > 0;
                if (!sightsUp && !_intent.forceAds && !microAdsWhileHidden && !microAdsPeek && !burstLive)
                {
                    if (fit.adsNoRaiseUnseen && !visible) adsRaiseBlocked = true;                     // no raise at a target out of sight
                    else if (fit.adsReRaiseGapSec > 0f && now < _adsReRaiseAt) adsRaiseBlocked = true; // refractory after a lower
                    if (adsRaiseBlocked) wantAds = false;
                }
                if (fit.adsLowerDebounceSec > 0f)
                {
                    // review: no debounce once the target is lost (the lost-sight cut decides), so sprint starts are not delayed
                    bool lostTarget = !visible && (target == null || !target.IsAlive || bb.TimeSinceSeen >= fit.adsHoldLostSightSec);
                    bool urgent = input.reload || (gun != null && gun.IsReloading) || _slideFrame || lostTarget
                                  || _intent.goal == BotGoal.Retreat || _intent.goal == BotGoal.Flank;
                    if (wantAds) _adsLastWantAt = now;
                    else if (sightsUp && !urgent && now - _adsLastWantAt < fit.adsLowerDebounceSec) wantAds = true;   // a blip is not a lower
                }
                // v3i23: a big or fast turn takes the sights down, and no raise starts mid-turn (the player drops the sights
                // for a big turn; their fast sights-up moments are tracking a visible enemy while firing)
                // review: tracking = a visible enemy within 10 deg, or firing at one within adsDropTurnDeg (the player keeps the
                // sights up through 10-45 deg of lag on a close strafing enemy: 46 % of their fast sights-up frames); a flick to
                // the next target mid-burst is a turn, not tracking
                bool trackingTarget = visible && (_aimTurnLeftDeg < 10f
                                      || (burstLive && _aimTurnLeftDeg < (fit.adsDropTurnDeg > 0f ? fit.adsDropTurnDeg : 45f)));
                if ((fit.adsDropTurnDeg > 0f || fit.adsTurnRateLimit > 0f) && !_intent.forceAds && !microAdsPeek && !trackingTarget)
                {
                    // review: the size gate also blocks a raise (sights down stay down while > adsDropTurnDeg is left), and
                    // a short latch stops raise / drop flapping as the speed crosses the limit on a pan's rise and fall
                    bool bigTurn = fit.adsDropTurnDeg > 0f && _aimTurnLeftDeg > fit.adsDropTurnDeg;
                    bool fastTurn = fit.adsTurnRateLimit > 0f && _aimTurnRateDps > fit.adsTurnRateLimit;
                    if (bigTurn || fastTurn) _adsTurnLatchUntil = now + 0.15f;
                    if (now < _adsTurnLatchUntil) { wantAds = false; adsTurnDrop = true; }
                }
                // v3i29: a raise waits for the view to settle (no trackingTarget exemption: the player raises after the flick,
                // not during it). Sights already up are never dropped here, and a live burst / forced / peek raise is exempt.
                if (fit.adsRaiseSettleRateDps > 0f)
                {
                    if (_aimTurnRateDps > fit.adsRaiseSettleRateDps) _adsRaiseSettleUntil = now + Mathf.Max(0f, fit.adsRaiseSettleSec);
                    if (!sightsUp && wantAds && now < _adsRaiseSettleUntil && !_intent.forceAds && !microAdsWhileHidden && !microAdsPeek && !burstLive && !preFireAdsRaise)
                    {
                        wantAds = false;
                        adsRaiseBlocked = true;   // the min-hold override must not re-raise past it
                    }
                }
            }
            if (fit != null && fit.adsMinHoldSec > 0f)
            {
                // v3i05: sights stay up once raised (player holds median 1.25 s; bot v3i04 flapped at 0.57 s, twice as often)
                // r2: applied in GetInput after the sprint decision (input.sprint is not known yet here), and cleared by
                // reloads, slides and urgent moves
                bool recentEnemy = visible || (target != null && bb.TimeSinceSeen < Mathf.Min(1.5f, fit.adsHoldLostSightSec));
                bool reloadingAny = input.reload || (gun != null && gun.IsReloading);
                if (reloadingAny || _slideFrame || _intent.goal == BotGoal.Retreat || _intent.goal == BotGoal.Flank) _adsHoldUntil = 0f;
                else if (wantAds && !_adsWantPrev) _adsHoldUntil = now + Mathf.Clamp(fit.adsMinHoldSec * Mathf.Exp(0.5f * Gauss()), 0.35f, 3.0f);
                // v3i19 review: the min-hold override must not re-raise past the unseen / refractory gates
                _adsHoldActive = !wantAds && now < _adsHoldUntil && recentEnemy && !adsRaiseBlocked && !adsTurnDrop
                                 && !(Soldier != null && !Soldier.IsAiming && fit.adsReRaiseGapSec > 0f && now < _adsReRaiseAt)
                                 && !(Soldier != null && !Soldier.IsAiming && fit.adsNoRaiseUnseen && !visible);
                _adsWantPrev = wantAds;
            }
            else _adsHoldActive = false;
            if (fit != null && fit.aimLowSdM > 0f && input.fire) _aimLowNoiseZ *= Mathf.Exp(-Time.deltaTime / 0.5f);
            if (fit != null) SightsHabits(fit, ref wantAds, visible, target, microAdsWhileHidden || microAdsPeek, now);
            input.aim = wantAds && !input.sprint && (gun == null || gun.SupportsAds);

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
            if (now < _grenadeStopUntil)
            {
                worldMove *= 0.12f;
                input.sprint = false;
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
            if ((!bb.armorBroken && !bb.lowAmmo && !bb.noGrenades) || !IsDisengagedForResupply(bb, intent, Combatant))
            {
                _resupplyCrate = null;
                return;
            }

            if (_resupplyCrate != null && (!_resupplyCrate.isActiveAndEnabled || !_resupplyCrate.IsReady || !NeedsStation(_resupplyCrate)))
                _resupplyCrate = null;

            if (_resupplyCrate == null && now >= _nextCrateScanAt)
            {
                _nextCrateScanAt = now + 0.8f;
                // Ammo and armour first (B74b); the grenade station only when nothing else is needed (B331).
                bool wantAmmo = bb.armorBroken || bb.lowAmmo;
                if (!(wantAmmo && TryPickReadyAmmoCrate(AmmoCrate.Kind.Ammo, out _resupplyCrate, out _resupplyDestination))
                    && !(bb.noGrenades && TryPickReadyAmmoCrate(AmmoCrate.Kind.Grenade, out _resupplyCrate, out _resupplyDestination)))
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

        internal bool HoldsShortRangeSpecial => Soldier != null && Soldier.ActiveItem is LR2.Weapons.LR2Firearm f
            && f.Special != null && f.Special.Kind == LR2.Weapons.Special.SpecialWeaponKind.ArcGun;

        private void TryApplyNearbyPickupGoal(ref BotIntent intent, float now)
        {
            if (Soldier == null || Soldier.SpecialPickupItem != null || _resupplyCrate != null) return;
            if (!IsDisengagedForResupply(Blackboard, intent, Combatant)) return;
            if (LR2WeaponPickup.All.Count == 0) return;
            LR2WeaponPickup best = null;
            float bestDist = 26f;
            Vector3 myPos = transform.position;
            for (int i = 0; i < LR2WeaponPickup.All.Count; i++)
            {
                var pk = LR2WeaponPickup.All[i];
                if (pk == null || !pk.isActiveAndEnabled || !pk.IsReady) continue;
                float d = Vector3.Distance(myPos, pk.transform.position);
                if (d < bestDist) { bestDist = d; best = pk; }
            }
            if (best == null) return;
            if (!NavMesh.SamplePosition(best.transform.position, out var hit, 1.5f, NavMesh.AllAreas)) return;
            intent.goal = BotGoal.Resupply;
            intent.hasDestination = true;
            intent.destination = hit.position;
            intent.allowSprint = bestDist > 6f;
            intent.crouch = false;
        }

        private bool TryPickReadyAmmoCrate(AmmoCrate.Kind kind, out AmmoCrate chosen, out Vector3 destination)
        {
            chosen = null;
            destination = Vector3.zero;
            float bestDist = 85f;
            Vector3 myPos = transform.position;

            for (int i = 0; i < AmmoCrate.All.Count; i++)
            {
                var crate = AmmoCrate.All[i];
                if (crate == null || !crate.isActiveAndEnabled || !crate.IsReady || crate.StationKind != kind) continue;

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
            float tierF = ContinuousTier;
            float now = Time.time;

            bool firstShotOfBurst = _sprayHeat < 0.08f || (now - _lastShotFiredAt) > 0.35f;
            if (firstShotOfBurst && fit != null && fit.sprintAfterShotMaxSec > 0f)
                _sprintAfterShotDelay = Random.Range(fit.sprintAfterShotMinSec, Mathf.Max(fit.sprintAfterShotMinSec, fit.sprintAfterShotMaxSec));
            WatchRound(firstShotOfBurst, now - _lastShotFiredAt, now);
            _lastOwnShotAt = now;
            _lastShotFiredAt = now;
            if (firstShotOfBurst)
            {
                _stringShots = 0;
                _sprayRestDeg = fit != null && fit.recoilRestFromShot > 0 ? fit.recoilRestBelowDeg + fit.recoilRestBelowSdDeg * Gauss() : 0f;
            }
            _stringShots++;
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
                    _burstPauseUntil = now + SampleCurve(DumbBurstPauseSecByTier, tierF);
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

        /// <summary>12-22 B1: a timed press is down and has not reached its drawn end.</summary>
        private bool PressLatched(HumanBehaviorProfile fit, float now) =>
            fit.pressModel && fit.pressLatchTailMedianSec > 0f && _prevFireOut && _burstShotsLeft > 0 && _pressReleaseAt > now;

        /// <summary>12-22 B3: the view is still under the aim point and rising, so a press now would open the string low.</summary>
        private bool StillClosingFromBelow(HumanBehaviorProfile fit, Vector3 goalDir, float lookPitchStep, float now)
        {
            if (fit.recoilPressBelowDeg <= 0f) return false;
            float below = LR2Math.DirectionToYawPitch(Soldier.AimDirection).y - LR2Math.DirectionToYawPitch(goalDir).y;
            if (below <= fit.recoilPressBelowDeg || lookPitchStep > -3f * Time.deltaTime)
            {
                _belowSince = -1f;
                return false;
            }
            if (_belowSince < 0f || now - _belowSince > 0.6f) _belowSince = now;   // older than that: left over from another fight
            return now - _belowSince < 0.25f;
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
