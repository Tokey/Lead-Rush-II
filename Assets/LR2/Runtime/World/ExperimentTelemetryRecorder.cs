using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LR2.World
{
    /// <summary>
    /// B155: Zero-stutter in-RAM gameplay telemetry recorder for human players and every bot archetype
    /// (<see cref="BotArchetype.HumanLike"/>, <see cref="BotArchetype.DumbRobotic"/>, <see cref="BotArchetype.LlmEnhanced"/>,
    /// <see cref="BotArchetype.HumanFitted"/>). Collects pre-allocated value structs at 20-60 Hz plus lossless frame-accumulated
    /// raw mouse vs recoil deltas, then serializes CSVs & JSON asynchronously off the main thread behind a full-screen Saving overlay
    /// at round end.
    /// </summary>
    public class ExperimentTelemetryRecorder : MonoBehaviour
    {
        public static ExperimentTelemetryRecorder Instance { get; private set; }
        public bool IsSaving => _isSaving;
        public static bool IsIdleOrSaveComplete
        {
            get
            {
                if (Instance == null) return true;
                var mm = MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Ended && !Instance._saveStarted)
                {
                    Instance._saveStarted = true;
                    Instance.StartSavingAsync();
                }
                return !Instance._isSaving;
            }
        }
        public static string CliOutputRoot { get; set; } = "";

        private struct TickSample
        {
            public float matchTime;
            public int id;
            public string name;
            public bool isHuman;
            public BotArchetype archetype;
            public int difficulty;
            public TeamId team;
            public bool alive;
            public Vector3 pos;
            public Vector3 vel;
            public float speed;
            public float yaw;
            public float pitch;
            public float rawLookDx;
            public float rawLookDy;
            public float recoilDx;
            public float recoilDy;
            public float angVelYaw;
            public float angVelPitch;
            public Vector2 moveInput;
            public bool sprinting;
            public bool crouching;
            public bool proning;
            public bool aiming;
            public float aimBlend;
            public float lean;
            public bool firing;
            public bool reloading;
            public string weapon;
            public int ammoMag;
            public float hp;
            public float armor;
            public bool hasVisibleEnemy;
            public float nearestEnemyDist;
            public float errYawDeg;
            public float errPitchDeg;
            public float errTotalDeg;
            public float enemyVelLat;
            public float nearCoverDist;
            public BotGoal botGoal;
            public BotOrder botOrder;
            public bool isFlicking;
            // B183 Part E3 P1 appended columns (52-61)
            public bool hasLos360;
            public int visibleEnemyCount;
            public int targetId;
            public bool targetInFov;
            public bool isGrounded;
            public bool isSliding;
            public Vector2 rawWasd;
            public float incomingHitRelYaw;
            public float incomingHitAgeS;
            public string optic;
            public int virtualKeyMask;
            public string botPlannedAction;
            public string llmMode;
            public float llmLastRttS;
            public int kills;
            public int deaths;
            // Schema v5 clone & spatial awareness columns (68-70)
            public float crosshairRayDist;
            public float wallClearLeft;
            public float wallClearRight;
            // Schema v6 new-gunplay, recoil/flinch split, sight offset, and UI overlay columns (71-90)
            public float recoilPatDx, recoilPatDy;
            public float viewKickDx, viewKickDy;
            public float flinchDx, flinchDy;
            public float bodyViewPitch, bodyViewYaw;
            public float sightOffYawDeg, sightOffPitchDeg;
            public float adsEased;
            public bool isPointAiming;
            public float spreadDeg;
            public float fovDeg;
            public int magCap;
            public bool isSuppressed;
            public int fireMode;
            public int reloadKind;
            public int grenadesLeft;
            public int uiOverlayMask;
        }

        private struct TelemetryEvent
        {
            public float matchTime;
            public string type;
            public int actorId;
            public int targetId;
            public Vector3 pos;
            public float yaw;
            public float pitch;
            public float distM;
            public float errDeg;
            public float damage;
            public HitZone zone;
            public string weapon;
            public string extra;
        }

        private struct FlickRecord
        {
            public int actorId;
            public bool isHuman;
            public BotArchetype archetype;
            public int difficulty;
            public float startT;
            public float endT;
            public float durationS;
            public float startAngDeg;
            public float peakAngVel;
            public float timeToPeakFrac;
            public float pathLenDeg;
            public float straightnessRatio;
            public float overshootDeg;
            public float finalErrDeg;
            public float reactionLatencyS;
            public bool isCombat;
        }

        private struct RecoilShotRecord
        {
            public int actorId;
            public bool isHuman;
            public BotArchetype archetype;
            public int difficulty;
            public int burstId;
            public int shotIdx;
            public string weapon;
            public bool isAds;
            public float dtSinceBurstStart;
            public float recoilKickPitch;
            public float rawPulldownPitch;
            public float netPitchDrift;
            public float yawWeave;
            public float errYawDeg;
            public float errPitchDeg;
            public bool hitTarget;
            // Schema v6 recoil attribution & context columns (20-29)
            public float matchTime;
            public float distM;
            public float dtSincePrevShot;
            public bool isSuppressed;
            public int fireMode;
            public string optic;
            public float recoilPatPitch;
            public float viewKickPitch;
            public float flinchPitch;
            public float sightOffPitchDeg;
        }

        private struct TargetTickSample
        {
            public float matchTime;
            public int targetId;
            public string targetType;
            public bool alive;
            public Vector3 pos;
            public Vector3 vel;
            public float speed;
            public float hp;
            public float maxHp;
            public float radiusM;
            public float ageS;
        }

        private struct TelemetryLogQueueBuffer
        {
            public Queue<TickSample> Ticks;
            public Queue<TelemetryEvent> Events;
            public Queue<FlickRecord> Flicks;
            public Queue<RecoilShotRecord> Recoils;
            public Queue<TargetTickSample> Targets;
            public Queue<float> FrameMs;
            public Queue<string> LlmCalls;

            public static TelemetryLogQueueBuffer Create() => new TelemetryLogQueueBuffer
            {
                Ticks = new Queue<TickSample>(65536),
                Events = new Queue<TelemetryEvent>(4096),
                Flicks = new Queue<FlickRecord>(1024),
                Recoils = new Queue<RecoilShotRecord>(2048),
                Targets = new Queue<TargetTickSample>(32768),
                FrameMs = new Queue<float>(32768),
                LlmCalls = new Queue<string>(256)
            };
        }

        private class ActorTracker
        {
            public int id;
            public Combatant combatant;
            public SoldierController soldier;
            public BotController bot;
            public string displayName;
            public bool isHuman;
            public BotArchetype archetype;
            public int difficulty;
            public TeamId team;

            // Object.name allocates a new string on every read; read it again only when the held item changes.
            private Component _nameOf;
            private string _itemName = "";
            public string ItemName(Component item)
            {
                if (item != _nameOf) { _nameOf = item; _itemName = item != null ? item.name : ""; }
                return _itemName;
            }

            // Per-frame lossless delta accumulators flushed each telemetry sample
            public Vector2 accRawLook;
            public Vector2 accRecoil;
            public Vector2 accRecoilPat;
            public Vector2 accViewKick;
            public Vector2 accFlinch;
            public bool accFire;

            public float prevYaw, prevPitch;
            public bool prevAim, prevCrouch, prevSprint, prevReload, prevAlive = true, prevTargetVis;
            public bool prevGrounded = true, prevSliding;
            public int reloadStartAmmo;
            public string prevWeapon = "";
            public float lastIncomingHitTime = -999f;
            public float lastIncomingHitRelYaw;
            public Combatant prevTarget;
            public float prevTargetDist;
            public float targetAcquiredAt = -999f;
            public bool loggedFirstShotForAcquire;

            // Flick detector (high-FPS dwell hysteresis so 120-240 Hz mouse poll gaps never slice a swipe in half)
            public bool inFlick;
            public float flickStartT;
            public float flickStartYaw, flickStartPitch;
            public float flickGoalYaw, flickGoalPitch;
            public float flickPeakAngVel, flickTimeAtPeak, flickPathDeg, flickMaxBeyondGoal;
            public float flickStartErrDeg, flickReactLat;
            public bool flickIsCombat;
            public float flickLowVelTimer;
            public float flickLastFastT, flickLastFastYaw, flickLastFastPitch, flickLastFastErr;

            // Recoil burst tracker (pending record held until next shot, burst timeout, state break, or end-of-round flush)
            public int burstId;
            public int burstShotIdx;
            public float lastShotTime = -999f;
            public float burstStartTime = -999f;
            public int lastAccFrame = -1;
            public float recoilFlushWindow = 0.12f;
            public float pendingBurstGap = 0.36f;
            public float shotAccPatPitch, shotAccKickPitch, shotAccFlinchPitch, shotAccRawPitch, shotAccYawWeave;
            public bool hasPendingRecoil;
            public RecoilShotRecord pendingRecoil;
            public float shotFiredAt = -999f;
            public float lastGrenadeThrowAt = -999f;   // 12-11: tells this soldier's frag blasts from barrels / drones

            // Match aggregates
            public int shots;
            public int hits;
            public int headshots;
            public float damageDealt;
            public float damageTaken;
            public int reloads;
            public float flickDurSum;
            public int flickCount;
            public float reactSum;
            public int reactCount;
            public float strafeSignPrev;
            public int strafeFlips;
            public int sampleCount;
            public int crouchSamples;
            public int adsSamples;
            public int sprintSamples;

            // Main-thread snapshots consumed by background Summary & Meta serialization (D157)
            public bool snapHasCombatant;
            public int snapKills;
            public int snapDeaths;
            public int snapAssists;
            public int snapScore;
            public int snapLlmOrders;
        }

        private const float FlickLowVelDwellSec = 0.035f;

        /// <summary>0 = uncapped 1:1 with every Unity game update; >0 = fixed sample rate in Hz.</summary>
        private int _sampleHz = 0;
        private float _sampleInterval = 0f;
        private float _nextSampleAt;
        private float _lastSampleTime = -1f;
        private float _matchStartTime = -1f;
        private float _mapMinX = -50f, _mapMaxX = 50f, _mapMinZ = -50f, _mapMaxZ = 50f;
        private Vector2 _lastGoalErr;

        private TelemetryLogQueueBuffer _queues = TelemetryLogQueueBuffer.Create();
        private readonly Dictionary<Combatant, ActorTracker> _trackers = new Dictionary<Combatant, ActorTracker>(24);
        private readonly List<ActorTracker> _trackerList = new List<ActorTracker>(24);
        private readonly Dictionary<Combatant, int> _droneTargetIds = new Dictionary<Combatant, int>(32);
        private readonly Dictionary<int, float> _droneSpawnMatchTimes = new Dictionary<int, float>(32);
        private readonly RaycastHit[] _rayHitsBuf = new RaycastHit[8];
        private int _nextDroneTargetId = 1001;

        private bool _isSaving;
        private bool _saveStarted;
        private volatile float _saveProgress;
        private volatile string _saveStage = "PREPARING BUFFERS...";
        private GameObject _overlayGo;
        private Image _overlayBarFill;
        private TMP_Text _overlayStatusText;
        private TMP_Text _overlaySubText;
        private float _overlayShownAt;
        private static readonly object LlmLogSync = new object();
        private bool _matchDirResolved;
        private string _matchOutDir = "";
        private string _matchSessionLogPath = "";
        private string _matchIdTag = "";
        private string _matchRunId = "";
        private ExperimentLogCategory _matchCategory;

        // The background save that is writing (or last wrote) the CSVs. Quitting waits for it: the process exit kills the worker
        // thread, which left cut-off files when someone closed the game on the "SAVING TELEMETRY" screen (review F11, Dec 10).
        // A match quit before MatchState.Ended is still not recorded, by design (no mid-round file I/O; AbortSession tells the
        // participant "THE QUIT MATCH WAS NOT RECORDED").
        private static Task s_pendingWrite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOutputState()
        {
            CliOutputRoot = "";
            Application.quitting -= WaitForPendingWrite;
            Application.quitting += WaitForPendingWrite;
        }

        private static void WaitForPendingWrite()
        {
            var t = s_pendingWrite;
            if (t == null || t.IsCompleted) return;
            try
            {
                if (!t.Wait(TimeSpan.FromSeconds(30)))
                    Debug.LogWarning("[LR2] Telemetry save still running 30 s after quit was requested; its files may be incomplete.");
            }
            catch (AggregateException ex)
            {
                Debug.LogError($"[LR2] Telemetry save failed while quitting: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        public static ExperimentLogCategory CurrentLogCategory =>
            ExperimentSessionRunner.IsSessionActive
                ? ExperimentLogCategory.Experiments
                : (SkirmishSetup.Active && SkirmishSetup.PlayerSpectates ? ExperimentLogCategory.AIvsAI : ExperimentLogCategory.Skirmish);

        public static void AppendLlmCallLog(string jsonLine)
        {
            if (string.IsNullOrWhiteSpace(jsonLine)) return;
            // Queue all in-round LLM logs in RAM and flush to disk only after MatchState.Ended (zero mid-round file I/O).
            if (Instance != null && !Instance._saveStarted)
            {
                lock (LlmLogSync)
                    Instance._queues.LlmCalls.Enqueue(jsonLine);
                return;
            }
            // D157: Do not create orphan adhoc directories when telemetry recording is disabled.
            if (Instance == null && !ExperimentSessionRunner.IsSessionActive && string.IsNullOrEmpty(CliOutputRoot))
                return;
            try
            {
                string idTag;
                string outputDir = Instance != null
                    ? Instance.EnsureMatchOutputDir(out _, out idTag, out _, out _)
                    : ResolveCurrentMatchOutputDir(out _, out idTag, out _, out _);
                Directory.CreateDirectory(outputDir);
                string path = Path.Combine(outputDir, $"LlmCalls_{idTag}.jsonl");
                lock (LlmLogSync)
                    File.AppendAllText(path, jsonLine + "\n", new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[LR2] Could not append co-located LLM call log: {ex.Message}");
            }
        }

        public static bool ShouldRecordForMatch(bool recordTelemetry, bool isExperiment, bool cliOn) =>
            isExperiment || recordTelemetry || cliOn;

        public static void EnsureForMatch()
        {
            if (Instance != null) return;
            bool cliOn = Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2RecordTelemetry") >= 0 || !string.IsNullOrEmpty(CliOutputRoot);
            if (!ShouldRecordForMatch(LR2Settings.RecordTelemetry, ExperimentSessionRunner.IsSessionActive, cliOn)) return;
            var go = new GameObject("[LR2 Experiment Telemetry]");
            go.AddComponent<ExperimentTelemetryRecorder>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            _queues = TelemetryLogQueueBuffer.Create();
            PoseRecorder.EnsureFor(this);   // B212: lossless full-body pose log next to the CSVs
            int cfgHz = ExperimentSessionRunner.IsSessionActive && ExperimentSessionRunner.ActiveConfig != null
                ? ExperimentSessionRunner.ActiveConfig.telemetryHz
                : 0;
            _sampleHz = cfgHz <= 0 ? 0 : Mathf.Clamp(cfgHz, 10, 240);
            _sampleInterval = _sampleHz > 0 ? 1f / _sampleHz : 0f;

            var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
            if (tri.vertices != null && tri.vertices.Length > 0)
            {
                _mapMinX = _mapMinZ = float.MaxValue;
                _mapMaxX = _mapMaxZ = float.MinValue;
                foreach (var v in tri.vertices)
                {
                    if (v.x < _mapMinX) _mapMinX = v.x;
                    if (v.x > _mapMaxX) _mapMaxX = v.x;
                    if (v.z < _mapMinZ) _mapMinZ = v.z;
                    if (v.z > _mapMaxZ) _mapMaxZ = v.z;
                }
            }

            GameEvents.ShotFired += OnShotFired;
            GameEvents.Hit += OnHit;
            GameEvents.Killed += OnKilled;
            GameEvents.GrenadeThrown += OnGrenadeThrown;
            GameEvents.Noise += OnNoiseForReplay;
            GameEvents.DroneSpawned += OnDroneSpawned;
            GameEvents.AmmoResupplied += OnAmmoResupplied;
            GameEvents.AttachmentChanged += OnAttachmentChanged;
            GameEvents.WallDamaged += OnWallDamaged;
            SquadOrders.Called += OnOrderCalled;
            GameEvents.MatchStateChanged += OnMatchStateChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GameEvents.ShotFired -= OnShotFired;
            GameEvents.Hit -= OnHit;
            GameEvents.Killed -= OnKilled;
            GameEvents.GrenadeThrown -= OnGrenadeThrown;
            GameEvents.Noise -= OnNoiseForReplay;
            GameEvents.DroneSpawned -= OnDroneSpawned;
            GameEvents.AmmoResupplied -= OnAmmoResupplied;
            GameEvents.AttachmentChanged -= OnAttachmentChanged;
            GameEvents.WallDamaged -= OnWallDamaged;
            SquadOrders.Called -= OnOrderCalled;
            GameEvents.MatchStateChanged -= OnMatchStateChanged;
        }

        private void OnMatchStateChanged(MatchStateEvent e)
        {
            if (e.current == MatchState.Playing && _matchStartTime < 0f)
            {
                _matchStartTime = Time.time;
                _lastSampleTime = Time.time;
                _nextSampleAt = Time.time;
                RefreshParticipants();
            }
            else if (e.current == MatchState.Ended && !_saveStarted)
            {
                _saveStarted = true;
                StartSavingAsync();
            }
        }

        private void RefreshParticipants()
        {
            var mm = MatchManager.Instance;
            IReadOnlyList<Combatant> all = mm != null ? mm.Participants : Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c.Team == TeamId.Hostile || _trackers.ContainsKey(c)) continue;
                var sc = c.GetComponent<SoldierController>();
                var bot = c.GetComponent<BotController>();
                var tr = new ActorTracker
                {
                    id = _trackerList.Count + 1,
                    combatant = c,
                    soldier = sc,
                    bot = bot,
                    displayName = c.DisplayName,
                    isHuman = c.IsLocalPlayer && bot == null,
                    archetype = bot != null ? bot.Archetype : BotArchetype.HumanLike,
                    difficulty = bot != null ? bot.TierIndex : -1,
                    team = c.Team,
                    prevYaw = sc != null ? sc.Yaw : c.transform.eulerAngles.y,
                    prevPitch = sc != null ? sc.Pitch : 0f,
                    prevAlive = c.IsAlive
                };
                _trackers[c] = tr;
                _trackerList.Add(tr);
            }
        }

        /// <summary>B212: match clock origin (Time.time at Playing; -1 before), shared with <see cref="PoseRecorder"/>.</summary>
        public float MatchStartTime => _matchStartTime;
        public int ActorCount => _trackerList.Count;

        /// <summary>B212: the i-th tracked soldier with its participant_id (the Ticks/Events actor id).</summary>
        public bool GetActor(int i, out int id, out SoldierController sc, out string name)
        {
            id = 0; sc = null; name = null;
            if (i < 0 || i >= _trackerList.Count) return false;
            var tr = _trackerList[i];
            id = tr.id; sc = tr.soldier; name = tr.displayName;
            return true;
        }

        private void LateUpdate()
        {
            if (_isSaving)
            {
                UpdateOverlayVisuals();
                return;
            }
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing) return;
            if (Time.timeScale <= 0f || Time.deltaTime <= 0f) return;
            if (_matchStartTime < 0f) { _matchStartTime = Time.time; _lastSampleTime = Time.time; _nextSampleAt = Time.time; }
            _queues.FrameMs.Enqueue(Time.unscaledDeltaTime * 1000f);
            if (_trackerList.Count == 0) RefreshParticipants();

            // Accumulate every rendered frame cleanly into pre-allocated fields (zero allocations!)
            for (int i = 0; i < _trackerList.Count; i++)
            {
                var tr = _trackerList[i];
                if (tr.soldier == null) continue;
                AccumulateFrameLook(tr);
                if (tr.hasPendingRecoil && Time.time - tr.lastShotTime >= tr.recoilFlushWindow)
                    FlushPendingRecoil(tr);
            }

            if (_sampleHz <= 0)
            {
                // Uncapped 1:1 with every Unity game update frame
                float prevT = _lastSampleTime >= 0f ? _lastSampleTime : _matchStartTime;
                float interval = Mathf.Max(0.0001f, Time.time > prevT ? Time.time - prevT : Time.deltaTime);
                _lastSampleTime = Time.time;
                SampleTick(Time.time - _matchStartTime, interval);
            }
            else if (Time.time >= _nextSampleAt)
            {
                float prevT = _lastSampleTime >= 0f ? _lastSampleTime : _matchStartTime;
                float interval = Mathf.Max(0.001f, Time.time - prevT);
                _lastSampleTime = Time.time;
                _nextSampleAt += _sampleInterval;
                if (_nextSampleAt < Time.time - _sampleInterval)
                    _nextSampleAt = Time.time + _sampleInterval;
                SampleTick(Time.time - _matchStartTime, interval);
            }
        }

        private void SampleTick(float matchTime, float intervalDt)
        {
            bool isAimLab = MatchManager.IsAimLabActive;
            var allCombatants = Combatant.All;

            // Record every active hostile target drone's full 3D trajectory 1:1 synchronized with participant ticks
            for (int dIdx = 0; dIdx < allCombatants.Count; dIdx++)
            {
                var d = allCombatants[dIdx];
                if (d == null || d.Team != TeamId.Hostile || !d.IsAlive) continue;
                int did = EnsureDroneTargetId(d, matchTime);
                var orb = d.GetComponent<OrbDrone>();
                Vector3 dv = d.Velocity;
                float spawnMt = _droneSpawnMatchTimes.TryGetValue(did, out float smt) ? smt : matchTime;
                _queues.Targets.Enqueue(new TargetTickSample
                {
                    matchTime = matchTime,
                    targetId = did,
                    targetType = orb != null && orb.IsRangeTarget ? "aimlab_drone" : "seeker_drone",
                    alive = true,
                    pos = d.ChestPosition,
                    vel = dv,
                    speed = dv.magnitude,
                    hp = d.Health != null ? d.Health.Current : 0f,
                    maxHp = d.Health != null ? d.Health.Max : 0f,
                    radiusM = orb != null ? orb.WorldRadius : 0.32f,
                    ageS = Mathf.Max(0f, matchTime - spawnMt)
                });
            }

            for (int i = 0; i < _trackerList.Count; i++)
            {
                var tr = _trackerList[i];
                var c = tr.combatant;
                var sc = tr.soldier;
                if (c == null || sc == null) continue;

                bool alive = c.IsAlive;
                if (alive && !tr.prevAlive)
                    AddEvent(matchTime, "RESPAWN", tr.id, 0, c.Position, sc.Yaw, sc.Pitch, 0f, 0f, 0f, HitZone.UpperTorso, "", "");
                if (!alive && tr.prevAlive && tr.hasPendingRecoil)
                    FlushPendingRecoil(tr);
                tr.prevAlive = alive;

                float curYaw = sc.Yaw;
                float curPitch = sc.Pitch;
                float angVelYaw = Mathf.DeltaAngle(tr.prevYaw, curYaw) / intervalDt;
                float angVelPitch = (curPitch - tr.prevPitch) / intervalDt;
                float rawVelYaw = tr.accRawLook.x / intervalDt;
                float rawVelPitch = tr.accRawLook.y / intervalDt;
                tr.prevYaw = curYaw;
                tr.prevPitch = curPitch;

                Vector2 aimYP = LR2Math.DirectionToYawPitch(sc.AimDirection);
                float sightOffYaw = alive ? Mathf.DeltaAngle(curYaw, aimYP.x) : 0f;
                float sightOffPitch = alive ? aimYP.y - curPitch : 0f;

                // Find nearest hostile with active-FOV gating + 360-deg LOS + visible count (B183 E3 P1).
                // In AimLab all targets sit at similar range on the plane, so pick the drone closest to the crosshair angle.
                Combatant nearestInFov = null, nearestLos = null, nearestAny = null;
                float distFov = 999f, bestAngleFov = 999f, distLos = 999f, distAny = 999f;
                int visibleCount = 0;
                float activeVertFov = sc.ViewCamera != null ? sc.ViewCamera.fieldOfView : LR2Settings.VerticalFov(LR2Settings.FieldOfView, LR2Settings.FovReferenceAspect);
                float aspect = Screen.height > 0 ? Screen.width / (float)Screen.height : LR2Settings.FovReferenceAspect;
                float fovHalfHoriz = Mathf.Clamp(Camera.VerticalToHorizontalFieldOfView(activeVertFov, aspect) * 0.5f, 10f, 75f);
                float fovHalfVert = Mathf.Clamp(activeVertFov * 0.5f, 6f, 45f);
                Vector3 aimFwd = sc.AimDirection.sqrMagnitude > 1e-4f ? sc.AimDirection.normalized : Quaternion.Euler(curPitch, curYaw, 0f) * Vector3.forward;

                if (alive)
                {
                    for (int j = 0; j < _trackerList.Count; j++)
                    {
                        if (j == i) continue;
                        var other = _trackerList[j].combatant;
                        if (other == null || !other.IsAlive || !c.IsHostileTo(other)) continue;
                        EvaluateHostileCandidate(sc, aimYP.x, aimYP.y, aimFwd, fovHalfHoriz, fovHalfVert, isAimLab, other,
                            ref nearestInFov, ref distFov, ref bestAngleFov, ref nearestLos, ref distLos, ref nearestAny, ref distAny, ref visibleCount);
                    }

                    // Also evaluate hostile target drones (TeamId.Hostile, e.g. AimLab or Skirmish orbs)
                    for (int j = 0; j < allCombatants.Count; j++)
                    {
                        var other = allCombatants[j];
                        if (other == null || other == c || other.Team != TeamId.Hostile || !other.IsAlive || !c.IsHostileTo(other)) continue;
                        EnsureDroneTargetId(other, matchTime);
                        EvaluateHostileCandidate(sc, aimYP.x, aimYP.y, aimFwd, fovHalfHoriz, fovHalfVert, isAimLab, other,
                            ref nearestInFov, ref distFov, ref bestAngleFov, ref nearestLos, ref distLos, ref nearestAny, ref distAny, ref visibleCount);
                    }
                }

                bool hasLos360 = nearestLos != null;
                Combatant nearest = nearestInFov ?? nearestLos ?? nearestAny;
                float minDist = nearestInFov != null ? distFov : (nearestLos != null ? distLos : distAny);
                bool targetInFov = nearestInFov != null;
                bool anyVis = nearestInFov != null;

                float errYaw = 0f, errPitch = 0f, errTotal = 0f, enemyLatVel = 0f;
                Vector3 vel = sc.Movement != null ? sc.Movement.Velocity : c.Velocity;
                if (alive && nearest != null)
                {
                    Vector3 aimPt = nearest.ChestPosition;
                    Vector3 dir = aimPt - sc.AimOrigin;
                    Vector2 targetYawPitch = LR2Math.DirectionToYawPitch(dir);
                    // Pitch grows downward, so errPitch > 0 means the drawn sight line is above the target's chest; errYaw > 0 means right of it.
                    errYaw = Mathf.DeltaAngle(targetYawPitch.x, aimYP.x);
                    errPitch = targetYawPitch.y - aimYP.y;
                    errTotal = Vector3.Angle(aimFwd, dir);
                    // Fix B183: signed lateral screen-plane target velocity relative to shooter velocity
                    Vector3 hDir = new Vector3(dir.x, 0f, dir.z);
                    if (hDir.sqrMagnitude > 0.001f)
                    {
                        Vector3 screenRight = Vector3.Cross(Vector3.up, hDir.normalized).normalized;
                        enemyLatVel = Vector3.Dot(nearest.Velocity - vel, screenRight);
                    }
                }

                if (anyVis && nearest != null)
                {
                    if (!tr.prevTargetVis || tr.prevTarget != nearest)
                    {
                        tr.targetAcquiredAt = Time.time;
                        tr.loggedFirstShotForAcquire = false;
                        tr.prevTarget = nearest;
                        tr.prevTargetDist = minDist;
                        AddEvent(matchTime, "TARGET_ACQUIRED", tr.id, TargetIdOf(nearest), c.Position, curYaw, curPitch, minDist, errTotal, 0f, HitZone.UpperTorso, "", "");
                    }
                    else
                    {
                        tr.prevTarget = nearest;
                        tr.prevTargetDist = minDist;
                    }
                }
                else if (nearest != null)
                {
                    tr.prevTargetDist = minDist;
                }
                tr.prevTargetVis = anyVis;

                // Transitions (incl. RELOAD_END / RELOAD_CANCEL / WEAPON_SWITCH / JUMP / SLIDE_IN)
                bool grounded = sc.Movement == null || sc.Movement.IsGrounded;
                bool sliding = sc.Movement != null && sc.Movement.State == SoldierMoveState.Sliding;
                string curWeapon = tr.ItemName(sc.ActiveItem);
                if (alive && !string.IsNullOrEmpty(curWeapon))
                {
                    if (!string.IsNullOrEmpty(tr.prevWeapon) && curWeapon != tr.prevWeapon)
                    {
                        if (tr.hasPendingRecoil) FlushPendingRecoil(tr);
                        AddEvent(matchTime, "WEAPON_SWITCH", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, curWeapon, tr.prevWeapon);
                    }
                    tr.prevWeapon = curWeapon;
                }
                if (sc.IsAiming != tr.prevAim) { AddEvent(matchTime, sc.IsAiming ? "ADS_IN" : "ADS_OUT", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, "", ""); tr.prevAim = sc.IsAiming; }
                if (sc.IsCrouching != tr.prevCrouch) { AddEvent(matchTime, sc.IsCrouching ? "CROUCH_IN" : "CROUCH_OUT", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, "", ""); tr.prevCrouch = sc.IsCrouching; }
                if (sc.IsSprinting != tr.prevSprint) { AddEvent(matchTime, sc.IsSprinting ? "SPRINT_IN" : "SPRINT_OUT", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, "", ""); tr.prevSprint = sc.IsSprinting; }
                if (alive && tr.prevGrounded && !grounded && vel.y > 2.2f)
                    AddEvent(matchTime, "JUMP", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, curWeapon, "");
                tr.prevGrounded = grounded;
                if (alive && !tr.prevSliding && sliding)
                    AddEvent(matchTime, "SLIDE_IN", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, curWeapon, "");
                tr.prevSliding = sliding;

                int ammoNow = sc.ActiveFirearm != null ? sc.ActiveFirearm.AmmoInMagazine : 0;
                if (sc.IsReloading && !tr.prevReload)
                {
                    if (tr.hasPendingRecoil) FlushPendingRecoil(tr);
                    tr.reloadStartAmmo = ammoNow;
                    AddEvent(matchTime, "RELOAD_START", tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, curWeapon, $"{ammoNow}");
                }
                else if (!sc.IsReloading && tr.prevReload && alive)
                {
                    string rEv = ammoNow > tr.reloadStartAmmo ? "RELOAD_END" : "RELOAD_CANCEL";
                    if (rEv == "RELOAD_END") tr.reloads++;
                    AddEvent(matchTime, rEv, tr.id, 0, c.Position, curYaw, curPitch, 0f, 0f, 0f, HitZone.UpperTorso, curWeapon, $"{ammoNow}");
                }
                tr.prevReload = sc.IsReloading;

                // Online Flick Segmentation (driven by voluntary raw look velocity so recoil/flinch do not trigger fake flicks)
                UpdateFlickDetector(tr, matchTime, intervalDt, curYaw, curPitch, rawVelYaw, rawVelPitch, errTotal, anyVis, nearest);

                // Near cover probe (skip while dead)
                float nearCover = alive ? 12f : -1f;
                if (alive)
                {
                    for (int cIdx = 0; cIdx < CoverPoint.All.Count; cIdx++)
                    {
                        var cp = CoverPoint.All[cIdx];
                        if (cp == null) continue;
                        float dc = Vector3.Distance(c.Position, cp.transform.position);
                        if (dc < nearCover) nearCover = dc;
                    }
                }

                float spd = new Vector2(vel.x, vel.z).magnitude;
                Vector2 rawWasd = sc.LastMoveInput;
                float leanVal = sc.LastLeanInput;
                float hitAge = tr.lastIncomingHitTime >= 0f ? (Time.time - tr.lastIncomingHitTime) : -1f;

                if (alive)
                {
                    tr.sampleCount++;
                    if (sc.IsCrouching) tr.crouchSamples++;
                    if (sc.IsAiming) tr.adsSamples++;
                    if (sc.IsSprinting) tr.sprintSamples++;
                    float mx = sc.LastMoveInput.x;
                    if (Mathf.Abs(mx) > 0.35f)
                    {
                        float sgn = Mathf.Sign(mx);
                        if (tr.strafeSignPrev != 0f && sgn != tr.strafeSignPrev) tr.strafeFlips++;
                        tr.strafeSignPrev = sgn;
                    }
                }

                // Schema v5 spatial awareness probes (crosshair distance to target/world + left/right wall clearance)
                float crosshairRayDist = -1f;
                float wallClearLeft = 15f;
                float wallClearRight = 15f;
                if (alive)
                {
                    int hitMask = LR2Layers.EnvironmentMask | (1 << LR2Layers.Hitbox);
                    int nHits = Physics.RaycastNonAlloc(sc.AimOrigin, sc.AimDirection, _rayHitsBuf, 100f, hitMask, QueryTriggerInteraction.Ignore);
                    float bestD = float.MaxValue;
                    for (int h = 0; h < nHits; h++)
                    {
                        var col = _rayHitsBuf[h].collider;
                        if (col == null || col.transform.root == c.transform) continue;
                        if (_rayHitsBuf[h].distance < bestD) bestD = _rayHitsBuf[h].distance;
                    }
                    if (bestD < float.MaxValue) crosshairRayDist = bestD;
                    Vector3 chestProbe = c.Position + Vector3.up * 1.15f;
                    Vector3 rightAxis = sc.transform.right;
                    if (Physics.Raycast(chestProbe, -rightAxis, out var lHit, 15f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        wallClearLeft = lHit.distance;
                    if (Physics.Raycast(chestProbe, rightAxis, out var rHit, 15f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        wallClearRight = rHit.distance;
                }

                _queues.Ticks.Enqueue(new TickSample
                {
                    matchTime = matchTime,
                    id = tr.id,
                    name = tr.displayName,
                    isHuman = tr.isHuman,
                    archetype = tr.archetype,
                    difficulty = tr.difficulty,
                    team = tr.team,
                    alive = alive,
                    pos = c.Position,
                    vel = vel,
                    speed = spd,
                    yaw = curYaw,
                    pitch = curPitch,
                    rawLookDx = tr.accRawLook.x,
                    rawLookDy = tr.accRawLook.y,
                    recoilDx = tr.accRecoil.x,
                    recoilDy = tr.accRecoil.y,
                    angVelYaw = angVelYaw,
                    angVelPitch = angVelPitch,
                    moveInput = sc.LastMoveInput,
                    sprinting = sc.IsSprinting,
                    crouching = sc.IsCrouching,
                    proning = sc.IsProning,
                    aiming = sc.IsAiming,
                    aimBlend = sc.AimBlend,
                    lean = leanVal,
                    firing = tr.accFire,
                    reloading = sc.IsReloading,
                    weapon = curWeapon,
                    ammoMag = ammoNow,
                    hp = c.Health != null ? c.Health.Current : 0f,
                    armor = c.Health != null ? c.Health.Armor : 0f,
                    hasVisibleEnemy = anyVis,
                    nearestEnemyDist = nearest != null ? minDist : -1f,
                    errYawDeg = errYaw,
                    errPitchDeg = errPitch,
                    errTotalDeg = errTotal,
                    enemyVelLat = enemyLatVel,
                    nearCoverDist = nearCover,
                    botGoal = tr.bot != null ? tr.bot.Intent.goal : BotGoal.Idle,
                    botOrder = tr.bot != null && tr.bot.Blackboard.hasDirective ? tr.bot.Blackboard.directive.order : BotOrder.None,
                    isFlicking = tr.inFlick || (tr.bot != null && tr.bot.IsFlickingNow),
                    hasLos360 = hasLos360,
                    visibleEnemyCount = visibleCount,
                    targetId = TargetIdOf(nearest),
                    targetInFov = targetInFov,
                    isGrounded = grounded,
                    isSliding = sliding,
                    rawWasd = rawWasd,
                    incomingHitRelYaw = tr.lastIncomingHitRelYaw,
                    incomingHitAgeS = hitAge,
                    optic = sc.ActiveFirearm != null
                        ? (sc.ActiveFirearm.ActiveScope != null ? sc.ActiveFirearm.ActiveScope.name : "Iron")
                        : "",
                    virtualKeyMask = VirtualKeyMask(tr.bot, sc),
                    botPlannedAction = tr.bot != null
                        ? (tr.bot.Intent.goal + "/" + tr.bot.ActiveMicroAction)
                        : "",
                    llmMode = LLMCommanderConfig.Mode().ToString(),
                    llmLastRttS = LastLlmRttFor(tr.bot),
                    kills = c.stats.kills,
                    deaths = c.stats.deaths,
                    crosshairRayDist = crosshairRayDist,
                    wallClearLeft = wallClearLeft,
                    wallClearRight = wallClearRight,
                    recoilPatDx = tr.accRecoilPat.x,
                    recoilPatDy = tr.accRecoilPat.y,
                    viewKickDx = tr.accViewKick.x,
                    viewKickDy = tr.accViewKick.y,
                    flinchDx = tr.accFlinch.x,
                    flinchDy = tr.accFlinch.y,
                    bodyViewPitch = sc.Body != null ? sc.Body.ViewTurn.x : 0f,
                    bodyViewYaw = sc.Body != null ? sc.Body.ViewTurn.y : 0f,
                    sightOffYawDeg = sightOffYaw,
                    sightOffPitchDeg = sightOffPitch,
                    adsEased = sc.AimEased,
                    isPointAiming = sc.ActiveFirearm != null && sc.ActiveFirearm.IsPointAiming,
                    spreadDeg = sc.ActiveFirearm != null ? sc.ActiveFirearm.CurrentSpread : 0f,
                    fovDeg = activeVertFov,
                    magCap = sc.ActiveFirearm != null ? sc.ActiveFirearm.MagazineSize : 0,
                    isSuppressed = sc.ActiveFirearm != null && sc.ActiveFirearm.IsSuppressed,
                    fireMode = sc.ActiveFirearm != null ? (int)sc.ActiveFirearm.FireMode : 0,
                    reloadKind = sc.ActiveFirearm != null && sc.IsReloading ? (sc.ActiveFirearm.IsTacticalReload ? 1 : 2) : 0,
                    grenadesLeft = sc.GrenadesLeft,
                    uiOverlayMask = UiOverlayMask(tr.isHuman, sc)
                });

                tr.accRawLook = Vector2.zero;
                tr.accRecoil = Vector2.zero;
                tr.accRecoilPat = Vector2.zero;
                tr.accViewKick = Vector2.zero;
                tr.accFlinch = Vector2.zero;
                tr.accFire = false;
            }
        }

        private static void EvaluateHostileCandidate(
            SoldierController sc, float curYaw, float curPitch, Vector3 aimFwd, float fovHalfHoriz, float fovHalfVert, bool preferCrosshairAngle, Combatant other,
            ref Combatant nearestInFov, ref float distFov, ref float bestAngleFov, ref Combatant nearestLos, ref float distLos,
            ref Combatant nearestAny, ref float distAny, ref int visibleCount)
        {
            Vector3 toTarget = other.ChestPosition - sc.AimOrigin;
            float d = toTarget.magnitude;
            if (d < distAny) { distAny = d; nearestAny = other; }
            if (d >= 260f) return;

            bool los = !Physics.Linecast(sc.AimOrigin, other.ChestPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)
                    || !Physics.Linecast(sc.AimOrigin, other.HeadPosition, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
            if (!los) return;

            if (d < distLos) { distLos = d; nearestLos = other; }
            Vector2 typ = LR2Math.DirectionToYawPitch(toTarget);
            bool inFov = Mathf.Abs(Mathf.DeltaAngle(curYaw, typ.x)) <= fovHalfHoriz && Mathf.Abs(typ.y - curPitch) <= fovHalfVert;
            if (inFov)
            {
                visibleCount++;
                if (preferCrosshairAngle)
                {
                    float ang = Vector3.Angle(aimFwd, toTarget);
                    if (ang < bestAngleFov) { bestAngleFov = ang; distFov = d; nearestInFov = other; }
                }
                else if (d < distFov)
                {
                    distFov = d; nearestInFov = other;
                }
            }
        }

        private int EnsureDroneTargetId(Combatant drone, float matchTime = -1f)
        {
            if (drone == null) return 0;
            if (_droneTargetIds.TryGetValue(drone, out int existing)) return existing;
            int id = _nextDroneTargetId++;
            _droneTargetIds[drone] = id;
            float mt = matchTime >= 0f ? matchTime : (_matchStartTime >= 0f ? Time.time - _matchStartTime : 0f);
            _droneSpawnMatchTimes[id] = mt;
            return id;
        }

        private void OnDroneSpawned(DroneSpawnedEvent e)
        {
            if (_isSaving || e.drone == null) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            int did = EnsureDroneTargetId(e.drone, matchTime);
            string kind = e.isRangeTarget ? "aimlab" : "seeker";
            AddEvent(matchTime, "DRONE_SPAWN", 0, did, e.position, 0f, 0f, e.radiusMeters, 0f, e.maxHealth, HitZone.UpperTorso, kind,
                string.Format(CultureInfo.InvariantCulture, "r={0:0.000};hp={1:0}", e.radiusMeters, e.maxHealth));
        }

        private void UpdateFlickDetector(ActorTracker tr, float matchTime, float dt, float curYaw, float curPitch, float angVelYaw, float angVelPitch, float errTotal, bool vis, Combatant nearest)
        {
            float angVel = Mathf.Sqrt(angVelYaw * angVelYaw + angVelPitch * angVelPitch);
            float stepAng = angVel * dt;
            if (!tr.inFlick)
            {
                if (angVel >= 95f)
                {
                    tr.inFlick = true;
                    tr.flickStartT = matchTime;
                    tr.flickStartYaw = curYaw;
                    tr.flickStartPitch = curPitch;
                    tr.flickPeakAngVel = angVel;
                    tr.flickTimeAtPeak = matchTime;
                    tr.flickPathDeg = stepAng;
                    tr.flickStartErrDeg = errTotal;
                    tr.flickIsCombat = vis && nearest != null;
                    tr.flickReactLat = tr.flickIsCombat && tr.targetAcquiredAt > 0f ? Mathf.Clamp(Time.time - tr.targetAcquiredAt, 0f, 3f) : 0f;
                    tr.flickMaxBeyondGoal = 0f;
                    tr.flickLowVelTimer = 0f;
                    tr.flickLastFastT = matchTime;
                    tr.flickLastFastYaw = curYaw;
                    tr.flickLastFastPitch = curPitch;
                    tr.flickLastFastErr = errTotal;
                    if (nearest != null)
                    {
                        Vector2 g = LR2Math.DirectionToYawPitch(nearest.ChestPosition - tr.soldier.AimOrigin);
                        tr.flickGoalYaw = g.x; tr.flickGoalPitch = g.y;
                    }
                    else
                    {
                        tr.flickGoalYaw = curYaw; tr.flickGoalPitch = curPitch;
                    }
                }
            }
            else
            {
                tr.flickPathDeg += stepAng;
                if (angVel > tr.flickPeakAngVel) { tr.flickPeakAngVel = angVel; tr.flickTimeAtPeak = matchTime; }
                if (angVel >= 35f)
                {
                    tr.flickLowVelTimer = 0f;
                    tr.flickLastFastT = matchTime;
                    tr.flickLastFastYaw = curYaw;
                    tr.flickLastFastPitch = curPitch;
                    tr.flickLastFastErr = errTotal;
                }
                else
                {
                    tr.flickLowVelTimer += dt;
                }
                float elapsedNow = matchTime - tr.flickStartT;
                if (tr.flickIsCombat && nearest != null)
                {
                    float netGoal = Mathf.Sqrt(Mathf.Pow(Mathf.DeltaAngle(tr.flickStartYaw, tr.flickGoalYaw), 2f) + Mathf.Pow(tr.flickGoalPitch - tr.flickStartPitch, 2f));
                    float netCur = Mathf.Sqrt(Mathf.Pow(Mathf.DeltaAngle(tr.flickStartYaw, curYaw), 2f) + Mathf.Pow(curPitch - tr.flickStartPitch, 2f));
                    if (netCur > netGoal) tr.flickMaxBeyondGoal = Mathf.Max(tr.flickMaxBeyondGoal, netCur - netGoal);
                }

                bool dwellEnded = tr.flickLowVelTimer >= FlickLowVelDwellSec;
                if (dwellEnded || elapsedNow > 0.75f)
                {
                    tr.inFlick = false;
                    float endT = dwellEnded ? tr.flickLastFastT : matchTime;
                    float endYaw = dwellEnded ? tr.flickLastFastYaw : curYaw;
                    float endPitch = dwellEnded ? tr.flickLastFastPitch : curPitch;
                    float endErr = dwellEnded ? tr.flickLastFastErr : errTotal;
                    float elapsed = Mathf.Max(0.001f, endT - tr.flickStartT);
                    float netDisp = Mathf.Sqrt(Mathf.Pow(Mathf.DeltaAngle(tr.flickStartYaw, endYaw), 2f) + Mathf.Pow(endPitch - tr.flickStartPitch, 2f));
                    if (elapsed >= 0.04f && netDisp >= 5.5f)
                    {
                        float peakFrac = Mathf.Clamp01((tr.flickTimeAtPeak - tr.flickStartT) / Mathf.Max(0.01f, elapsed));
                        float straight = tr.flickPathDeg > 0.01f ? Mathf.Clamp01(netDisp / tr.flickPathDeg) : 1f;
                        tr.flickDurSum += elapsed;
                        tr.flickCount++;
                        _queues.Flicks.Enqueue(new FlickRecord
                        {
                            actorId = tr.id,
                            isHuman = tr.isHuman,
                            archetype = tr.archetype,
                            difficulty = tr.difficulty,
                            startT = tr.flickStartT,
                            endT = endT,
                            durationS = elapsed,
                            startAngDeg = netDisp,
                            peakAngVel = tr.flickPeakAngVel,
                            timeToPeakFrac = peakFrac,
                            pathLenDeg = tr.flickPathDeg,
                            straightnessRatio = straight,
                            overshootDeg = tr.flickMaxBeyondGoal,
                            finalErrDeg = endErr,
                            reactionLatencyS = tr.flickReactLat,
                            isCombat = tr.flickIsCombat
                        });
                    }
                }
            }
        }

        private static void AccumulateFrameLook(ActorTracker tr)
        {
            if (tr == null || tr.soldier == null || tr.lastAccFrame == Time.frameCount) return;
            tr.lastAccFrame = Time.frameCount;
            tr.accRawLook += tr.soldier.LastRawLookDelta;
            tr.accRecoil += tr.soldier.LastRecoilKickDelta;
            tr.accRecoilPat += tr.soldier.LastPatternRecoilDelta;
            tr.accViewKick += tr.soldier.LastViewKickDelta;
            tr.accFlinch += tr.soldier.LastFlinchDelta;
            tr.accFire |= tr.soldier.LastFireInput;
            if (tr.hasPendingRecoil)
            {
                tr.shotAccPatPitch += tr.soldier.LastPatternRecoilDelta.y;
                tr.shotAccKickPitch += tr.soldier.LastViewKickDelta.y;
                tr.shotAccFlinchPitch += tr.soldier.LastFlinchDelta.y;
                tr.shotAccRawPitch += tr.soldier.LastRawLookDelta.y;
                tr.shotAccYawWeave += Mathf.Abs(tr.soldier.LastRawLookDelta.x);
            }
        }

        private void FlushPendingRecoil(ActorTracker tr)
        {
            if (tr == null || !tr.hasPendingRecoil) return;
            var r = tr.pendingRecoil;
            float pureKick = tr.shotAccPatPitch + tr.shotAccKickPitch;
            r.recoilKickPitch = pureKick;
            r.recoilPatPitch = tr.shotAccPatPitch;
            r.viewKickPitch = tr.shotAccKickPitch;
            r.flinchPitch = tr.shotAccFlinchPitch;
            r.rawPulldownPitch = tr.shotAccRawPitch;
            r.netPitchDrift = pureKick + tr.shotAccRawPitch;
            r.yawWeave = tr.shotAccYawWeave;
            _queues.Recoils.Enqueue(r);
            tr.hasPendingRecoil = false;
            tr.shotAccPatPitch = 0f;
            tr.shotAccKickPitch = 0f;
            tr.shotAccFlinchPitch = 0f;
            tr.shotAccRawPitch = 0f;
            tr.shotAccYawWeave = 0f;
        }

        private static HUDController s_hud;
        private static float s_hudNextLookup;

        private static int UiOverlayMask(bool isHuman, SoldierController sc)
        {
            int mask = 0;
            if (isHuman && OrderWheel.IsOpen) mask |= 1;
            if (isHuman)
            {
                if (s_hud == null && Time.unscaledTime >= s_hudNextLookup)
                {
                    s_hud = FindAnyObjectByType<HUDController>();
                    s_hudNextLookup = Time.unscaledTime + 1f;
                }
                if (s_hud != null && s_hud.IsFullMapOpen) mask |= 2;
            }
            if (isHuman && LR2Settings.LaserEnabled) mask |= 4;
            if (sc != null && sc.IsSprintOutBlocked) mask |= 8;
            return mask;
        }

        private void OnAmmoResupplied(AmmoResupplyEvent e)
        {
            if (_isSaving || e.actor == null || !_trackers.TryGetValue(e.actor, out var tr)) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            AddEvent(matchTime, e.isGrenadeStation ? "GRENADE_RECHARGE" : "AMMO_RESUPPLY", tr.id, 0, e.position,
                tr.soldier != null ? tr.soldier.Yaw : 0f, tr.soldier != null ? tr.soldier.Pitch : 0f, 0f, 0f, e.amount,
                HitZone.UpperTorso, e.isGrenadeStation ? "FragGrenade" : "", $"amt={e.amount}");
        }

        private void OnAttachmentChanged(AttachmentChangedEvent e)
        {
            if (_isSaving || e.actor == null || !_trackers.TryGetValue(e.actor, out var tr)) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            AddEvent(matchTime, e.kind ?? "ATTACHMENT_CHANGED", tr.id, 0, e.actor.Position,
                tr.soldier != null ? tr.soldier.Yaw : 0f, tr.soldier != null ? tr.soldier.Pitch : 0f, 0f, 0f, 0f,
                HitZone.UpperTorso, tr.prevWeapon ?? "", e.value ?? "");
        }

        private void OnWallDamaged(WallDamagedEvent e)
        {
            if (_isSaving) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            AddEvent(matchTime, e.kind ?? "WALL_DAMAGED", 0, 0, e.position, 0f, 0f, e.size, 0f, 0f,
                HitZone.UpperTorso, e.wallName ?? "", "");
        }

        private void OnOrderCalled(Combatant leader, SquadCall call, string ackName)
        {
            if (_isSaving || leader == null || !_trackers.TryGetValue(leader, out var tr)) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            AddEvent(matchTime, "ORDER_CALLED", tr.id, 0, leader.Position,
                tr.soldier != null ? tr.soldier.Yaw : 0f, tr.soldier != null ? tr.soldier.Pitch : 0f, 0f, 0f, 0f,
                HitZone.UpperTorso, SquadOrders.Label(call), ackName ?? "");
        }

        private void OnShotFired(ShotEvent e)
        {
            if (_isSaving || e.shooter == null || !_trackers.TryGetValue(e.shooter, out var tr)) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            tr.shots++;
            if (tr.prevTargetVis && !tr.loggedFirstShotForAcquire && tr.targetAcquiredAt > 0f)
            {
                tr.loggedFirstShotForAcquire = true;
                float rLat = Time.time - tr.targetAcquiredAt;
                if (rLat >= 0.04f && rLat <= 2.5f) { tr.reactSum += rLat; tr.reactCount++; }
                float fstDist = tr.prevTarget != null && tr.soldier != null ? Vector3.Distance(tr.soldier.AimOrigin, tr.prevTarget.ChestPosition) : tr.prevTargetDist;
                AddEvent(matchTime, "FIRST_SHOT_ON_TARGET", tr.id, TargetIdOf(tr.prevTarget), e.origin, tr.soldier != null ? tr.soldier.Yaw : 0f, tr.soldier != null ? tr.soldier.Pitch : 0f, fstDist, rLat, 0f, HitZone.UpperTorso, e.weaponName ?? "", "");
            }

            // Credit the firing frame's look/recoil deltas to the previous shot before closing its window.
            AccumulateFrameLook(tr);
            // Close and flush the previous shot's post-shot recoil/pulldown window before opening this shot.
            float dtSincePrev = tr.lastShotTime > -100f ? Mathf.Max(0f, Time.time - tr.lastShotTime) : -1f;
            if (tr.hasPendingRecoil) FlushPendingRecoil(tr);
            else
            {
                tr.shotAccPatPitch = 0f;
                tr.shotAccKickPitch = 0f;
                tr.shotAccFlinchPitch = 0f;
                tr.shotAccRawPitch = 0f;
                tr.shotAccYawWeave = 0f;
            }

            var gun = tr.soldier != null ? tr.soldier.ActiveFirearm : null;
            int fireMode = gun != null ? (int)gun.FireMode : 0;
            bool isSemi = fireMode == 0;
            float burstGap = isSemi ? 0.55f : 0.36f;
            if (dtSincePrev < 0f || dtSincePrev > burstGap)
            {
                tr.burstId++;
                tr.burstShotIdx = 1;
                tr.burstStartTime = Time.time;
            }
            else
            {
                tr.burstShotIdx++;
            }
            tr.lastShotTime = Time.time;
            tr.pendingBurstGap = burstGap;
            float rpm = gun != null && gun.Definition != null && gun.Definition.rpm > 1f ? gun.Definition.rpm : 600f;
            tr.recoilFlushWindow = isSemi ? 0.13f : Mathf.Clamp(60f / rpm * 1.15f, 0.09f, 0.13f);

            float errY = 0f, errP = 0f, sightOffP = 0f;
            if (tr.soldier != null)
            {
                Vector2 aimYP = LR2Math.DirectionToYawPitch(tr.soldier.AimDirection);
                sightOffP = aimYP.y - tr.soldier.Pitch;
                if (tr.prevTarget != null && tr.prevTarget.IsAlive)
                {
                    Vector2 g = LR2Math.DirectionToYawPitch(tr.prevTarget.ChestPosition - tr.soldier.AimOrigin);
                    errY = Mathf.DeltaAngle(g.x, aimYP.x);
                    errP = g.y - aimYP.y;
                }
            }
            float shotDist = tr.prevTarget != null && tr.prevTarget.IsAlive && tr.soldier != null
                ? Vector3.Distance(tr.soldier.AimOrigin, tr.prevTarget.ChestPosition)
                : (e.hasEndPoint ? Vector3.Distance(e.origin, e.endPoint) : tr.prevTargetDist);
            string opticName = gun != null ? (gun.ActiveScope != null ? gun.ActiveScope.name : "Iron") : "";
            tr.pendingRecoil = new RecoilShotRecord
            {
                actorId = tr.id,
                isHuman = tr.isHuman,
                archetype = tr.archetype,
                difficulty = tr.difficulty,
                burstId = tr.burstId,
                shotIdx = tr.burstShotIdx,
                weapon = e.weaponName ?? "",
                isAds = e.aiming,
                dtSinceBurstStart = Time.time - tr.burstStartTime,
                errYawDeg = errY,
                errPitchDeg = errP,
                hitTarget = false,
                matchTime = matchTime,
                distM = shotDist,
                dtSincePrevShot = dtSincePrev,
                isSuppressed = e.suppressed,
                fireMode = fireMode,
                optic = opticName,
                sightOffPitchDeg = sightOffP
            };
            tr.hasPendingRecoil = true;
            tr.shotFiredAt = Time.time;

            AddEvent(matchTime, "SHOT", tr.id, TargetIdOf(tr.prevTarget), e.origin, tr.soldier != null ? tr.soldier.Yaw : 0f, tr.soldier != null ? tr.soldier.Pitch : 0f, shotDist, Mathf.Sqrt(errY * errY + errP * errP), 0f, HitZone.UpperTorso, e.weaponName ?? "",
                (e.suppressed ? "supp" : "loud") + (e.hasEndPoint
                    ? string.Format(CultureInfo.InvariantCulture, ";end={0:0.00};{1:0.00};{2:0.00}", e.endPoint.x, e.endPoint.y, e.endPoint.z) : ""));
        }

        private void OnHit(HitEvent e)
        {
            if (_isSaving || e.attacker == null || e.victim == e.attacker) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            float dist = Vector3.Distance(e.attacker.Position, e.victim != null ? e.victim.Position : e.point);
            if (e.blockedBySpawnShield)
            {
                // The shot reached a freshly spawned enemy but the spawn shield took it: no damage, so it is not a
                // HIT (hits, damage and accuracy stay damage-based) and the victim took nothing. Logged on its own
                // so analyses can still count on-target shots into shields.
                if (_trackers.TryGetValue(e.attacker, out var str))
                    AddEvent(matchTime, "SHIELD_BLOCK", str.id, TargetIdOf(e.victim), e.point, str.soldier != null ? str.soldier.Yaw : 0f, str.soldier != null ? str.soldier.Pitch : 0f, dist, 0f, 0f, e.zone, str.prevWeapon ?? "", "spawn_shield");
                return;
            }
            if (_trackers.TryGetValue(e.attacker, out var tr))
            {
                bool blast = e.type == DamageType.Explosion;
                bool frag = blast && Time.time - tr.lastGrenadeThrowAt < 6f;
                tr.damageDealt += Mathf.Max(0f, e.damage);
                // Only gun hits count toward bullet accuracy (avoids grenades inflating acc_pct past 100%).
                if (!blast)
                {
                    tr.hits++;
                    if (e.zone == HitZone.Head) tr.headshots++;
                    if (tr.hasPendingRecoil && Time.time - tr.shotFiredAt < 0.35f)
                        tr.pendingRecoil.hitTarget = true;
                }
                if (e.victim != null && e.victim.Team == TeamId.Hostile) EnsureDroneTargetId(e.victim, matchTime);
                float hitErrDeg = 0f;
                if (tr.soldier != null && e.victim != null)
                    hitErrDeg = Vector3.Angle(tr.soldier.AimDirection, e.victim.ChestPosition - tr.soldier.AimOrigin);
                // 12-11: grenade damage is tagged (it used to carry the thrower's gun name, so blast damage was invisible)
                // (a blast within 6 s of this soldier's own throw is its frag; barrels and drones are "Explosion")
                string hitExtra = e.armorBroken ? "armor_break" : (e.killed ? "lethal" : "");
                if (blast) hitExtra = string.IsNullOrEmpty(hitExtra) ? "blast" : hitExtra + ";blast";
                AddEvent(matchTime, "HIT", tr.id, TargetIdOf(e.victim), e.point, tr.soldier != null ? tr.soldier.Yaw : 0f, tr.soldier != null ? tr.soldier.Pitch : 0f, dist, hitErrDeg, e.damage, e.zone,
                    frag ? "FragGrenade" : blast ? "Explosion" : (tr.prevWeapon ?? ""), hitExtra);
            }
            if (e.victim != null && _trackers.TryGetValue(e.victim, out var vtr))
            {
                vtr.damageTaken += Mathf.Max(0f, e.damage);
                float vy = vtr.soldier != null ? vtr.soldier.Yaw : 0f;
                float vp = vtr.soldier != null ? vtr.soldier.Pitch : 0f;
                float attYaw = LR2Math.DirectionToYawPitch(e.attacker.Position - e.victim.Position).x;
                float relYaw = Mathf.DeltaAngle(vy, attYaw);
                vtr.lastIncomingHitTime = Time.time;
                vtr.lastIncomingHitRelYaw = relYaw;
                float hpLeft = e.victim.Health != null ? Mathf.Max(0f, e.victim.Health.Current) : 0f;
                AddEvent(matchTime, "DAMAGE_TAKEN", vtr.id, TargetIdOf(e.attacker), e.victim.Position, vy, vp, dist, relYaw, e.damage, e.zone, "", $"{hpLeft:0}");
            }
        }

        private void OnKilled(KillEvent e)
        {
            if (_isSaving) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            if (e.victim != null && e.victim.Team == TeamId.Hostile) EnsureDroneTargetId(e.victim, matchTime);
            int aid = TargetIdOf(e.killer), vid = TargetIdOf(e.victim);
            float kYaw = 0f, kPitch = 0f;
            if (e.killer != null && _trackers.TryGetValue(e.killer, out var ktr) && ktr.soldier != null)
            {
                kYaw = ktr.soldier.Yaw;
                kPitch = ktr.soldier.Pitch;
            }
            string killExtra = e.headshot ? "hs" : "";
            if (e.victim != null && e.victim.Team == TeamId.Hostile && _droneSpawnMatchTimes.TryGetValue(vid, out float smt))
            {
                float lifeS = Mathf.Max(0f, matchTime - smt);
                killExtra = string.Format(CultureInfo.InvariantCulture, "drone;life={0:0.000}", lifeS);
                _droneSpawnMatchTimes.Remove(vid);
            }
            AddEvent(matchTime, "KILL", aid, vid, e.victimPosition, kYaw, kPitch, e.distance, 0f, 0f, e.headshot ? HitZone.Head : HitZone.UpperTorso, e.weaponName ?? "", killExtra);
            if (vid > 0)
                AddEvent(matchTime, "DEATH", vid, aid, e.victimPosition, kYaw, kPitch, e.distance, 0f, 0f, e.headshot ? HitZone.Head : HitZone.UpperTorso, e.weaponName ?? "", killExtra);
        }

        private void OnGrenadeThrown(GrenadeThrownEvent e)
        {
            if (_isSaving || e.thrower == null || !_trackers.TryGetValue(e.thrower, out var tr)) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            tr.lastGrenadeThrowAt = Time.time;
            AddEvent(matchTime, "GRENADE_THROW", tr.id, 0, e.origin, e.yaw, e.pitch, 0f, 0f, 0f, HitZone.UpperTorso, "FragGrenade",
                string.Format(CultureInfo.InvariantCulture, "left={0};spd={1:0.0};vel={2:0.00};{3:0.00};{4:0.00}",
                    e.grenadesRemaining, e.velocity.magnitude, e.velocity.x, e.velocity.y, e.velocity.z));
        }

        /// <summary>12-11 (full match recreation): where and when each frag went off, and whose it was.</summary>
        private void OnNoiseForReplay(NoiseEvent e)
        {
            if (_isSaving || e.type != NoiseType.Explosion || e.source == null || !_trackers.TryGetValue(e.source, out var tr)) return;
            float matchTime = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            bool frag = Time.time - tr.lastGrenadeThrowAt < 6f;
            AddEvent(matchTime, frag ? "GRENADE_EXPLODE" : "EXPLOSION", tr.id, 0, e.position, 0f, 0f, e.radius, 0f, 0f, HitZone.UpperTorso,
                frag ? "FragGrenade" : "Explosion", "");
        }

        private int TargetIdOf(Combatant c)
        {
            if (c == null) return 0;
            if (_trackers.TryGetValue(c, out var tr)) return tr.id;
            return _droneTargetIds.TryGetValue(c, out int did) ? did : 0;
        }

        private static int VirtualKeyMask(BotController bot, SoldierController soldier)
        {
            Vector2 move = soldier != null ? soldier.LastMoveInput : Vector2.zero;
            int mask = 0;
            if (soldier != null)
            {
                if (move.y > 0.25f) mask |= 1 << 0;
                if (move.x < -0.25f) mask |= 1 << 1;
                if (move.y < -0.25f) mask |= 1 << 2;
                if (move.x > 0.25f) mask |= 1 << 3;
                if (soldier.LastLeanInput < -0.15f) mask |= 1 << 4;
                if (soldier.LastLeanInput > 0.15f) mask |= 1 << 5;
                if (soldier.IsSprinting) mask |= 1 << 6;
                if (soldier.IsCrouching) mask |= 1 << 7;
                if (soldier.IsProning) mask |= 1 << 8;
                if (soldier.Movement != null && soldier.Movement.State == SoldierMoveState.InAir) mask |= 1 << 9;
                if (soldier.Movement != null && soldier.Movement.State == SoldierMoveState.Sliding) mask |= 1 << 10;
                if (soldier.IsReloading) mask |= 1 << 11;
                if (soldier.IsThrowingGrenade) mask |= 1 << 12;
                if (soldier.IsAiming) mask |= 1 << 13;
                if (soldier.LastFireInput) mask |= 1 << 14;
            }
            if (bot != null && bot.LastInputSprint) mask |= 1 << 6;
            if (bot != null && bot.LastInputAim) mask |= 1 << 13;
            if (bot != null && bot.LastInputFire) mask |= 1 << 14;
            return mask;
        }

        private static float LastLlmRttFor(BotController bot)
        {
            if (bot == null) return 0f;
            for (int i = 0; i < LLMCommander.All.Count; i++)
            {
                var commander = LLMCommander.All[i];
                if (commander != null && commander.Controls(bot)) return commander.LastRttSeconds;
            }
            return 0f;
        }

        private void AddEvent(float t, string type, int actor, int target, Vector3 pos, float yaw, float pitch, float dist, float err, float dmg, HitZone zone, string weapon, string extra)
        {
            _queues.Events.Enqueue(new TelemetryEvent
            {
                matchTime = t,
                type = type,
                actorId = actor,
                targetId = target,
                pos = pos,
                yaw = yaw,
                pitch = pitch,
                distM = dist,
                errDeg = err,
                damage = dmg,
                zone = zone,
                weapon = weapon ?? "",
                extra = extra ?? ""
            });
        }

        // ------------------------------------------------------------------ end-of-round async save & saving screen
        private void StartSavingAsync()
        {
            _isSaving = true;
            _asyncDoneFlag = false;
            _saveProgress = 0.05f;
            _saveStage = $"FLUSHING {_queues.Ticks.Count:N0} QUEUED TICKS · PREPARING FILES...";
            _overlayShownAt = Time.unscaledTime;
            EnsureSavingOverlay();
            try
            {
                BeginSave();
            }
            catch (Exception ex)
            {
                // The end-of-match screen waits for the save; never leave it waiting on a save that never started.
                Debug.LogError($"[LR2] Telemetry save could not start: {ex}");
                _asyncDoneFlag = true;
            }
        }

        private void BeginSave()
        {
            // Flush any pending per-actor recoil record into the queue before swapping buffers
            for (int i = 0; i < _trackerList.Count; i++)
            {
                var tr = _trackerList[i];
                if (tr.hasPendingRecoil)
                    FlushPendingRecoil(tr);
            }

            // Resolve session identity & InvasionFramerate-style Data/ output directory (only now, after round end!)
            bool isSess = ExperimentSessionRunner.IsSessionActive;
            int sessNumId = isSess ? ExperimentSessionRunner.SessionNumId : 0;
            int matchIdx = isSess ? (ExperimentSessionRunner.CurrentQueueIndex + 1) : 1;
            var expSpec = ExperimentSessionRunner.CurrentMatchSpec;
            var mm = MatchManager.Instance;
            string mapName = SceneManager.GetActiveScene().name;
            string modeName = mm != null && mm.Settings != null ? mm.Settings.mode.ToString() : "Unknown";
            bool isAimLab = mm != null && mm.Settings != null && mm.Settings.mode == GameModeType.AimLab;
            string condTag = expSpec != null
                ? ExperimentSessionRunner.ConditionTagOf(expSpec)
                : (isAimLab ? "aimlab" : (SkirmishSetup.Active ? (SkirmishSetup.PlayerSpectates ? "aivsai" : "skirmish") : "quickplay"));
            string operatorRaw = LR2Settings.PlayerName;
            string operatorTag = ExperimentPaths.SanitizeFileToken(operatorRaw, "Operator");

            string outDir, sessionLogPath, idTag, runId;
            ExperimentLogCategory logCategory;
            try
            {
                outDir = EnsureMatchOutputDir(out sessionLogPath, out idTag, out runId, out logCategory);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Read-only install folder or a full disk: keep the data in the user's profile instead.
                runId = ExperimentPaths.NewRunId();
                logCategory = CurrentLogCategory;
                idTag = $"{sessNumId}_{operatorTag}_{runId}_m{matchIdx:00}";
                outDir = Path.Combine(Application.persistentDataPath, "Data", "Logs", logCategory.ToString(), $"adhoc_{operatorTag}_{runId}", "match_01_adhoc");
                sessionLogPath = "";
                Debug.LogWarning($"[LR2] Telemetry folder not writable ({ex.Message}); saving to {outDir}");
            }
            var inv = CultureInfo.InvariantCulture;

            // Flush every actor's final pending recoil shot before swapping queues.
            for (int i = 0; i < _trackerList.Count; i++)
                if (_trackerList[i].hasPendingRecoil) FlushPendingRecoil(_trackerList[i]);

            // O(1) swap of the queue struct for zero-copy background flushing
            TelemetryLogQueueBuffer flushQueues;
            lock (LlmLogSync)
            {
                flushQueues = _queues;
                _queues = TelemetryLogQueueBuffer.Create();
            }
            var actorsSnap = new List<ActorTracker>(_trackerList);

            // D157: Snapshot Unity objects & PlayerPrefs on the main thread before Task.Run.
            for (int i = 0; i < actorsSnap.Count; i++)
            {
                var tr = actorsSnap[i];
                tr.snapHasCombatant = tr.combatant != null;
                if (tr.snapHasCombatant)
                {
                    var st = tr.combatant.stats;
                    tr.snapKills = st.kills;
                    tr.snapDeaths = st.deaths;
                    tr.snapAssists = st.assists;
                    tr.snapScore = st.score;
                }
                tr.snapLlmOrders = LlmOrdersReceived(tr.bot);
            }

            string buildVersionSnap = Application.version;
            string unityVersionSnap = Application.unityVersion;
            string graphicsJsonSnap = string.Format(inv,
                "{{\"preset\": \"{0}\", \"upscaler\": \"{1}\", \"upscalerScalePct\": {2:0.#}, \"rayTracing\": {3}, \"frameGen\": {4}, \"frameWarp\": {5}, \"reflexMode\": {6}, \"hdrActive\": {7}, \"neuralLook\": {8}, \"dlss5Mod\": {9}}}",
                SafeJson(QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : ""),
                SafeJson(UpscalerBackend.ActiveUpscalerLabel()),
                UpscalerBackend.CurrentScalePercent,
                LR2RayTracingController.DxrActive ? "true" : "false",
                LR2FramePresenter.IsShowing ? LR2Settings.FrameGeneration : 1,
                LR2Settings.FrameWarp && LR2FramePresenter.IsShowing ? "true" : "false",
                LR2Latency.ActiveMode,
                LR2HdrOutput.Active ? "true" : "false",
                LR2NeuralLook.Instance != null && LR2NeuralLook.Enabled ? "true" : "false",
                LR2NeuralRendering.Enabled && LR2NeuralRendering.Available ? "true" : "false");
            string gunplayJsonSnap = string.Format(inv,
                "{{\"recoilV2\": {0}, \"bodyMotion\": {1}, \"shotVariety\": {2}, \"shotFromSeenSight\": {3}, \"bulletDrop\": {4}, \"wallBreach\": {5}, \"wallCollapse\": {6}, \"breakHull\": {7}, \"grenadeProps\": {8}}}",
                LR2RecoilKickMotion.Enabled ? "true" : "false",
                LR2BodyMotion.Enabled ? "true" : "false",
                LR2ShotVariety.Enabled ? "true" : "false",
                !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ShotSeen") ? "true" : "false",
                BulletPath.Enabled ? "true" : "false",
                WallBreach.Enabled ? "true" : "false",
                CellWall.CollapseOn ? "true" : "false",
                LR2.FX.LR2BreakHull.Enabled ? "true" : "false",
                !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2GrenadeProps") ? "true" : "false");

            string matchLabel = expSpec != null
                ? expSpec.label
                : (isAimLab ? "AIM LAB" : (SkirmishSetup.Active ? (SkirmishSetup.PlayerSpectates ? "AI VS AI" : "SKIRMISH") : "QUICKPLAY"));
            string llmModeStr = LLMCommanderConfig.Mode().ToString();
            bool blind = SkirmishSetup.BlindMode;
            float durationS = _matchStartTime >= 0f ? Time.time - _matchStartTime : 0f;
            float minX = _mapMinX, maxX = _mapMaxX, minZ = _mapMinZ, maxZ = _mapMaxZ;
            float setMouseSens = LR2Settings.MouseSensitivity;
            float setAdsMult = LR2Settings.AdsSensitivityMultiplier;
            float setFov = LR2Settings.FieldOfView;
            bool setInvertY = LR2Settings.InvertY;
            int setBotDebugHudMode = LR2Settings.BotDebugHudMode;
            int setSpectatorViewMode = LR2Settings.SpectatorViewMode;
            bool setRecordTelemetry = LR2Settings.RecordTelemetry;
            int tickCountSnap = flushQueues.Ticks.Count;
            int eventCountSnap = flushQueues.Events.Count;
            int flickCountSnap = flushQueues.Flicks.Count;
            int recoilCountSnap = flushQueues.Recoils.Count;
            int targetCountSnap = flushQueues.Targets != null ? flushQueues.Targets.Count : 0;
            float measuredHz = durationS > 0.25f && actorsSnap.Count > 0 ? (tickCountSnap / (float)actorsSnap.Count) / durationS : _sampleHz;
            float avgCpuMs = 0f, avgGpuMs = 0f, p99GpuMs = 0f;
            var pft = FindAnyObjectByType<PerformanceFrameTelemetry>();
            if (pft != null && pft.TryGetSummary(out _, out _, out _, out _, out float cAvg, out float gAvg, out float gP99, out _))
            {
                avgCpuMs = cAvg;
                avgGpuMs = gAvg;
                p99GpuMs = gP99;
            }
            var poseSnap = PoseRecorder.Instance != null ? PoseRecorder.Instance.FinishForSave() : null;   // B212

            s_pendingWrite = Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(outDir);
                    string pTicks = ExperimentPaths.UniqueFile(outDir, "Ticks", idTag, ".csv");
                    string matchTag = Path.GetFileNameWithoutExtension(pTicks).Substring("Ticks_".Length);
                    string pEvents = Path.Combine(outDir, $"Events_{matchTag}.csv");
                    string pFlicks = Path.Combine(outDir, $"Flicks_{matchTag}.csv");
                    string pRecoil = Path.Combine(outDir, $"Recoil_{matchTag}.csv");
                    string pSum = Path.Combine(outDir, $"Summary_{matchTag}.csv");
                    string pMeta = Path.Combine(outDir, $"Meta_{matchTag}.json");
                    string pPoseName = "";

                    _saveStage = $"WRITING {Path.GetFileName(pTicks)} ({tickCountSnap:N0} ROWS)...";
                    _saveProgress = 0.18f;
                    WriteTicksCsv(pTicks, flushQueues.Ticks, sessNumId, runId, matchIdx, condTag, inv);

                    _saveStage = $"WRITING {Path.GetFileName(pEvents)} ({eventCountSnap:N0} EVENTS)...";
                    _saveProgress = 0.42f;
                    WriteEventsCsv(pEvents, flushQueues.Events, sessNumId, runId, matchIdx, condTag, inv);

                    _saveStage = $"WRITING {Path.GetFileName(pFlicks)} ({flickCountSnap:N0} FLICKS)...";
                    _saveProgress = 0.60f;
                    WriteFlicksCsv(pFlicks, flushQueues.Flicks, sessNumId, runId, matchIdx, condTag, inv);

                    _saveStage = $"WRITING {Path.GetFileName(pRecoil)} ({recoilCountSnap:N0} SHOTS)...";
                    _saveProgress = 0.75f;
                    WriteRecoilsCsv(pRecoil, flushQueues.Recoils, sessNumId, runId, matchIdx, condTag, inv);

                    if (targetCountSnap > 0)
                    {
                        string pTargets = Path.Combine(outDir, $"Targets_{matchTag}.csv");
                        _saveStage = $"WRITING {Path.GetFileName(pTargets)} ({targetCountSnap:N0} TARGET TICKS)...";
                        _saveProgress = 0.85f;
                        WriteTargetsCsv(pTargets, flushQueues.Targets, sessNumId, runId, matchIdx, condTag, inv);
                    }

                    if (poseSnap != null && poseSnap.ActorCount > 0)
                    {
                        // B212: every soldier's full transform tree, lossless (LR2PoseFormat); matched to the shared matchTag.
                        pPoseName = $"Pose_{matchTag}.lr2p";
                        string pPose = Path.Combine(outDir, pPoseName);
                        _saveStage = $"WRITING {pPoseName} (FULL-BODY POSES)...";
                        _saveProgress = 0.88f;
                        try { poseSnap.WriteTo(pPose, Path.GetFileName(pTicks)); }
                        catch (Exception pex) { pPoseName = ""; Debug.LogError($"[LR2] Pose log save failed: {pex}"); }
                    }

                    if (flushQueues.LlmCalls != null && flushQueues.LlmCalls.Count > 0)
                    {
                        string pLlm = Path.Combine(outDir, $"LlmCalls_{matchTag}.jsonl");
                        // AppendLlmCallLog writes late lines to this same file from the main thread under LlmLogSync;
                        // without the lock here its append hit a sharing violation and the line was dropped.
                        lock (LlmLogSync)
                        {
                            using var lw = new StreamWriter(pLlm, true, new UTF8Encoding(false), 16384);
                            while (flushQueues.LlmCalls.Count > 0)
                                lw.WriteLine(flushQueues.LlmCalls.Dequeue());
                        }
                    }

                    _saveStage = $"WRITING {Path.GetFileName(pSum)} & {Path.GetFileName(pMeta)}...";
                    _saveProgress = 0.94f;
                    ComputeFrameStats(flushQueues.FrameMs, out int fCount, out float fAvg, out float fP95, out float fP99, out int slow33);
                    WriteSummaryAndMeta(pSum, pMeta, actorsSnap, tickCountSnap, eventCountSnap, flickCountSnap, recoilCountSnap, targetCountSnap,
                                        sessNumId, runId, matchIdx, condTag, mapName, modeName, matchLabel, isAimLab, llmModeStr, blind, durationS,
                                        measuredHz, setMouseSens, setAdsMult, setFov, setInvertY,
                                        setBotDebugHudMode, setSpectatorViewMode, setRecordTelemetry,
                                        minX, maxX, minZ, maxZ, fCount, fAvg, fP95, fP99, slow33, avgCpuMs, avgGpuMs, p99GpuMs, sessionLogPath,
                                        logCategory.ToString(), operatorRaw,
                                        buildVersionSnap, unityVersionSnap, Path.GetFileName(pTicks), pPoseName, graphicsJsonSnap, gunplayJsonSnap, inv);

                    _saveProgress = 1f;
                    _saveStage = "COMPLETE";
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[LR2] ExperimentTelemetryRecorder async save failed: {ex}");
                    _saveProgress = 1f;
                }
                finally
                {
                    _asyncDoneFlag = true; // this runs on a worker thread; Update() hides the overlay on the main thread
                }
            });
        }

        private volatile bool _asyncDoneFlag;

        private void Update()
        {
            if (_isSaving && _asyncDoneFlag && Time.unscaledTime - _overlayShownAt >= 0.55f)
            {
                _isSaving = false;
                if (_overlayGo != null) _overlayGo.SetActive(false);
            }
        }

        private string EnsureMatchOutputDir(out string sessionLogPath, out string idTag,
                                            out string runId, out ExperimentLogCategory category)
        {
            if (!_matchDirResolved)
            {
                _matchOutDir = ResolveCurrentMatchOutputDir(out _matchSessionLogPath, out _matchIdTag, out _matchRunId, out _matchCategory);
                _matchDirResolved = true;
            }
            sessionLogPath = _matchSessionLogPath;
            idTag = _matchIdTag;
            runId = _matchRunId;
            category = _matchCategory;
            return _matchOutDir;
        }

        private static string ResolveCurrentMatchOutputDir(out string sessionLogPath, out string idTag,
                                                            out string runId, out ExperimentLogCategory category)
        {
            sessionLogPath = "";
            string op = ExperimentPaths.OperatorFileTag;
            if (!string.IsNullOrEmpty(CliOutputRoot))
            {
                category = CurrentLogCategory;
                runId = "cli";
                int cliMatchIndex = ExperimentSessionRunner.IsSessionActive ? ExperimentSessionRunner.CurrentQueueIndex + 1 : 1;
                idTag = $"cli_{op}_m{cliMatchIndex:00}";
                string parent = Path.GetDirectoryName(CliOutputRoot.TrimEnd('\\', '/'));
                if (!string.IsNullOrEmpty(parent))
                {
                    if (Directory.GetFiles(parent, "SessionInfo_*.csv").Length == 0)
                        ExperimentPaths.WriteSessionInfoCsv(parent, 0, runId, "", category);
                    sessionLogPath = ExperimentPaths.EnsureSessionLogFile(parent, $"cli_{op}");
                }
                Directory.CreateDirectory(CliOutputRoot);
                return CliOutputRoot;
            }
            if (ExperimentSessionRunner.IsSessionActive && !string.IsNullOrEmpty(ExperimentSessionRunner.SessionDirPath))
            {
                int num = ExperimentSessionRunner.CurrentQueueIndex + 1;
                string tag = ExperimentSessionRunner.ConditionTagOf(ExperimentSessionRunner.CurrentMatchSpec);
                sessionLogPath = ExperimentSessionRunner.SessionLogPath;
                runId = ExperimentSessionRunner.RunId;
                idTag = $"{ExperimentSessionRunner.SessionId}_m{num:00}";
                category = ExperimentLogCategory.Experiments;
                return Path.Combine(ExperimentSessionRunner.SessionDirPath, $"match_{num:00}_{tag}");
            }

            category = CurrentLogCategory;
            runId = ExperimentPaths.NewRunId();
            string adHocDir = ExperimentPaths.AdHocLogDir(runId, category, op);
            ExperimentPaths.WriteSessionInfoCsv(adHocDir, 0, runId, "", category);
            sessionLogPath = ExperimentPaths.EnsureSessionLogFile(adHocDir, $"0_{op}_{runId}");
            idTag = $"0_{op}_{runId}_m01";
            return Path.Combine(adHocDir, "match_01_adhoc");
        }

        private static void ComputeFrameStats(Queue<float> msQueue, out int count, out float avgMs, out float p95Ms, out float p99Ms, out int slow33)
        {
            count = msQueue != null ? msQueue.Count : 0;
            if (count == 0) { avgMs = p95Ms = p99Ms = 0f; slow33 = 0; return; }
            var sorted = new float[count];
            double sum = 0.0;
            slow33 = 0;
            int idx = 0;
            while (msQueue.Count > 0)
            {
                float v = msQueue.Dequeue();
                sorted[idx++] = v;
                sum += v;
                if (v > 33.333f) slow33++;
            }
            avgMs = (float)(sum / count);
            Array.Sort(sorted);
            p95Ms = sorted[Mathf.Clamp((int)(count * 0.95f), 0, count - 1)];
            p99Ms = sorted[Mathf.Clamp((int)(count * 0.99f), 0, count - 1)];
        }

        private static void WriteTicksCsv(string path, Queue<TickSample> rows, int sessId, string runId, int matchIdx, string condTag, CultureInfo inv)
        {
            string sCond = SafeCsv(condTag);
            string sRun = SafeCsv(runId);
            using var w = new StreamWriter(path, false, new UTF8Encoding(false), 65536);
            w.WriteLine("session_id,run_id,match_index,condition_tag,match_time,participant_id,display_name,is_human,archetype,difficulty,team,alive,pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,yaw,pitch,raw_look_dx,raw_look_dy,recoil_dx,recoil_dy,ang_vel_yaw,ang_vel_pitch,move_x,move_y,is_sprinting,is_crouching,is_proning,is_aiming,aim_blend,lean,is_firing,is_reloading,weapon,ammo_mag,hp,armor,has_visible_enemy,nearest_enemy_dist,err_yaw_deg,err_pitch_deg,err_total_deg,enemy_vel_lat,near_cover_dist,bot_goal,bot_order,is_flicking,has_los_360,visible_enemy_count,target_id,target_in_fov,is_grounded,is_sliding,raw_wasd_x,raw_wasd_y,incoming_hit_rel_yaw,incoming_hit_age_s,optic,virtual_keymask,bot_planned_action,llm_mode,llm_last_rtt_s,kills,deaths,crosshair_ray_dist,wall_clear_left,wall_clear_right,recoil_pat_dx,recoil_pat_dy,view_kick_dx,view_kick_dy,flinch_dx,flinch_dy,body_view_pitch,body_view_yaw,sight_off_yaw_deg,sight_off_pitch_deg,ads_eased,is_point_aiming,spread_deg,fov_deg,mag_cap,is_suppressed,fire_mode,reload_kind,grenades_left,ui_overlay_mask");
            while (rows.Count > 0)
            {
                var r = rows.Dequeue();
                w.Write(string.Format(inv,
                    "{0},{1},{2},{3},{4:0.000},{5},{6},{7},{8},{9},{10},{11},{12:0.000},{13:0.000},{14:0.000},{15:0.000},{16:0.000},{17:0.000},{18:0.000},{19:0.00},{20:0.00},{21:0.0000},{22:0.0000},{23:0.0000},{24:0.0000},{25:0.00},{26:0.00},{27:0.000},{28:0.000},{29},{30},{31},{32},{33:0.000},{34:0.00},{35},{36},{37},{38},{39:0.0},{40:0.0},{41},{42:0.00},{43:0.00},{44:0.00},{45:0.00},{46:0.00},{47:0.00},{48},{49},{50},{51},{52},{53},{54},{55},{56},{57:0.00},{58:0.00},{59:0.0},{60:0.000},{61},{62},{63},{64},{65:0.000},{66},{67},{68:0.00},{69:0.00},{70:0.00}",
                    sessId, sRun, matchIdx, sCond,
                    r.matchTime, r.id, SafeCsv(r.name), r.isHuman ? 1 : 0, r.archetype, r.difficulty, r.team, r.alive ? 1 : 0,
                    r.pos.x, r.pos.y, r.pos.z, r.vel.x, r.vel.y, r.vel.z, r.speed, r.yaw, r.pitch,
                    r.rawLookDx, r.rawLookDy, r.recoilDx, r.recoilDy, r.angVelYaw, r.angVelPitch,
                    r.moveInput.x, r.moveInput.y, r.sprinting ? 1 : 0, r.crouching ? 1 : 0, r.proning ? 1 : 0,
                    r.aiming ? 1 : 0, r.aimBlend, r.lean, r.firing ? 1 : 0, r.reloading ? 1 : 0, SafeCsv(r.weapon),
                    r.ammoMag, r.hp, r.armor, r.hasVisibleEnemy ? 1 : 0, r.nearestEnemyDist, r.errYawDeg, r.errPitchDeg,
                    r.errTotalDeg, r.enemyVelLat, r.nearCoverDist, r.botGoal, r.botOrder, r.isFlicking ? 1 : 0,
                    r.hasLos360 ? 1 : 0, r.visibleEnemyCount, r.targetId, r.targetInFov ? 1 : 0,
                    r.isGrounded ? 1 : 0, r.isSliding ? 1 : 0, r.rawWasd.x, r.rawWasd.y, r.incomingHitRelYaw, r.incomingHitAgeS,
                    SafeCsv(r.optic), r.virtualKeyMask, SafeCsv(r.botPlannedAction), r.llmMode, r.llmLastRttS, r.kills, r.deaths,
                    r.crosshairRayDist, r.wallClearLeft, r.wallClearRight));
                w.WriteLine(string.Format(inv,
                    ",{0:0.0000},{1:0.0000},{2:0.0000},{3:0.0000},{4:0.0000},{5:0.0000},{6:0.00},{7:0.00},{8:0.00},{9:0.00},{10:0.000},{11},{12:0.000},{13:0.0},{14},{15},{16},{17},{18},{19}",
                    r.recoilPatDx, r.recoilPatDy, r.viewKickDx, r.viewKickDy, r.flinchDx, r.flinchDy,
                    r.bodyViewPitch, r.bodyViewYaw, r.sightOffYawDeg, r.sightOffPitchDeg,
                    r.adsEased, r.isPointAiming ? 1 : 0, r.spreadDeg, r.fovDeg, r.magCap,
                    r.isSuppressed ? 1 : 0, r.fireMode, r.reloadKind, r.grenadesLeft, r.uiOverlayMask));
            }
        }

        private static void WriteEventsCsv(string path, Queue<TelemetryEvent> rows, int sessId, string runId, int matchIdx, string condTag, CultureInfo inv)
        {
            string sCond = SafeCsv(condTag);
            string sRun = SafeCsv(runId);
            using var w = new StreamWriter(path, false, new UTF8Encoding(false), 32768);
            w.WriteLine("session_id,run_id,match_index,condition_tag,match_time,event_type,actor_id,target_id,pos_x,pos_y,pos_z,yaw,pitch,dist_m,err_deg,damage,zone,weapon,extra");
            while (rows.Count > 0)
            {
                var r = rows.Dequeue();
                w.WriteLine(string.Format(inv,
                    "{0},{1},{2},{3},{4:0.000},{5},{6},{7},{8:0.000},{9:0.000},{10:0.000},{11:0.00},{12:0.00},{13:0.00},{14:0.00},{15:0.0},{16},{17},{18}",
                    sessId, sRun, matchIdx, sCond,
                    r.matchTime, r.type, r.actorId, r.targetId, r.pos.x, r.pos.y, r.pos.z, r.yaw, r.pitch, r.distM, r.errDeg, r.damage, r.zone, SafeCsv(r.weapon), SafeCsv(r.extra)));
            }
        }

        private static void WriteFlicksCsv(string path, Queue<FlickRecord> rows, int sessId, string runId, int matchIdx, string condTag, CultureInfo inv)
        {
            string sCond = SafeCsv(condTag);
            string sRun = SafeCsv(runId);
            using var w = new StreamWriter(path, false, new UTF8Encoding(false), 32768);
            w.WriteLine("session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,start_t,end_t,duration_s,start_ang_deg,peak_ang_vel,time_to_peak_frac,path_len_deg,straightness_ratio,overshoot_deg,final_err_deg,reaction_latency_s,is_combat");
            while (rows.Count > 0)
            {
                var r = rows.Dequeue();
                w.WriteLine(string.Format(inv,
                    "{0},{1},{2},{3},{4},{5},{6},{7},{8:0.000},{9:0.000},{10:0.000},{11:0.00},{12:0.00},{13:0.000},{14:0.00},{15:0.000},{16:0.00},{17:0.00},{18:0.000},{19}",
                    sessId, sRun, matchIdx, sCond,
                    r.actorId, r.isHuman ? 1 : 0, r.archetype, r.difficulty, r.startT, r.endT, r.durationS, r.startAngDeg,
                    r.peakAngVel, r.timeToPeakFrac, r.pathLenDeg, r.straightnessRatio, r.overshootDeg, r.finalErrDeg, r.reactionLatencyS, r.isCombat ? 1 : 0));
            }
        }

        private static void WriteRecoilsCsv(string path, Queue<RecoilShotRecord> rows, int sessId, string runId, int matchIdx, string condTag, CultureInfo inv)
        {
            string sCond = SafeCsv(condTag);
            string sRun = SafeCsv(runId);
            using var w = new StreamWriter(path, false, new UTF8Encoding(false), 32768);
            w.WriteLine("session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,burst_id,shot_idx,weapon,is_ads,dt_since_burst_start,recoil_kick_pitch,raw_pulldown_pitch,net_pitch_drift,yaw_weave,err_yaw_deg,err_pitch_deg,hit_target,match_time,dist_m,dt_since_prev_shot,is_suppressed,fire_mode,optic,recoil_pat_pitch,view_kick_pitch,flinch_pitch,sight_off_pitch_deg");
            while (rows.Count > 0)
            {
                var r = rows.Dequeue();
                w.WriteLine(string.Format(inv,
                    "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12:0.000},{13:0.0000},{14:0.0000},{15:0.0000},{16:0.0000},{17:0.00},{18:0.00},{19},{20:0.000},{21:0.00},{22:0.000},{23},{24},{25},{26:0.0000},{27:0.0000},{28:0.0000},{29:0.00}",
                    sessId, sRun, matchIdx, sCond,
                    r.actorId, r.isHuman ? 1 : 0, r.archetype, r.difficulty, r.burstId, r.shotIdx, SafeCsv(r.weapon), r.isAds ? 1 : 0,
                    r.dtSinceBurstStart, r.recoilKickPitch, r.rawPulldownPitch, r.netPitchDrift, r.yawWeave, r.errYawDeg, r.errPitchDeg, r.hitTarget ? 1 : 0,
                    r.matchTime, r.distM, r.dtSincePrevShot, r.isSuppressed ? 1 : 0, r.fireMode, SafeCsv(r.optic),
                    r.recoilPatPitch, r.viewKickPitch, r.flinchPitch, r.sightOffPitchDeg));
            }
        }

        private static void WriteTargetsCsv(string path, Queue<TargetTickSample> rows, int sessId, string runId, int matchIdx, string condTag, CultureInfo inv)
        {
            string sCond = SafeCsv(condTag);
            string sRun = SafeCsv(runId);
            using var w = new StreamWriter(path, false, new UTF8Encoding(false), 65536);
            w.WriteLine("session_id,run_id,match_index,condition_tag,match_time,target_id,target_type,alive,pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,hp,max_hp,radius_m,age_s");
            while (rows.Count > 0)
            {
                var r = rows.Dequeue();
                w.WriteLine(string.Format(inv,
                    "{0},{1},{2},{3},{4:0.000},{5},{6},{7},{8:0.000},{9:0.000},{10:0.000},{11:0.000},{12:0.000},{13:0.000},{14:0.000},{15:0.0},{16:0.0},{17:0.000},{18:0.000}",
                    sessId, sRun, matchIdx, sCond,
                    r.matchTime, r.targetId, SafeCsv(r.targetType), r.alive ? 1 : 0,
                    r.pos.x, r.pos.y, r.pos.z, r.vel.x, r.vel.y, r.vel.z, r.speed,
                    r.hp, r.maxHp, r.radiusM, r.ageS));
            }
        }

        private void WriteSummaryAndMeta(string summaryPath, string metaPath, List<ActorTracker> actors,
                                         int nTicks, int nEvents, int nFlicks, int nRecoils, int nTargets,
                                         int sessId, string runId, int matchIdx, string condTag,
                                         string mapName, string modeName, string matchLabel, bool isAimLab, string llmMode, bool blind, float durationS,
                                         float measuredHz, float mouseSens, float adsSensMult, float fovDeg, bool invertY,
                                         int botDebugHudMode, int spectatorViewMode, bool recordTelemetry,
                                         float minX, float maxX, float minZ, float maxZ,
                                         int fCount, float fAvg, float fP95, float fP99, int slow33,
                                         float avgCpuMs, float avgGpuMs, float p99GpuMs, string sessionLogPath,
                                         string logCategory, string operatorName,
                                         string buildVersion, string unityVersion, string ticksFile, string poseFile, string graphicsJson, string gunplayFlagsJson, CultureInfo inv)
        {
            int alphaKills = 0, bravoKills = 0, hKills = 0, hDeaths = 0, hShots = 0, hHits = 0, hHs = 0;
            string sCond = SafeCsv(condTag);
            string sRun = SafeCsv(runId);
            using (var w = new StreamWriter(summaryPath, false, new UTF8Encoding(false)))
            {
                w.WriteLine("session_id,run_id,match_index,condition_tag,participant_id,display_name,is_human,archetype,difficulty,team,kills,deaths,assists,score,kd,shots,hits,acc_pct,headshots,hs_pct,avg_flick_s,avg_react_s,strafe_flips,crouch_duty,ads_duty,sprint_duty,damage_dealt,damage_taken,reloads,llm_orders_received,log_category");
                foreach (var tr in actors)
                {
                    if (!tr.snapHasCombatant) continue;
                    int kills = tr.snapKills, deaths = tr.snapDeaths, assists = tr.snapAssists, score = tr.snapScore;
                    if (isAimLab)
                    {
                        if (tr.isHuman) alphaKills += kills;
                        else bravoKills += kills;
                    }
                    else if (tr.team == TeamId.Alpha) alphaKills += kills;
                    else if (tr.team == TeamId.Bravo) bravoKills += kills;
                    if (tr.isHuman) { hKills += kills; hDeaths += deaths; hShots += tr.shots; hHits += tr.hits; hHs += tr.headshots; }

                    float kd = (float)kills / Mathf.Max(1, deaths);
                    float acc = tr.shots > 0 ? 100f * tr.hits / tr.shots : 0f;
                    float hs = tr.hits > 0 ? 100f * tr.headshots / tr.hits : 0f;
                    float avgFlick = tr.flickCount > 0 ? tr.flickDurSum / tr.flickCount : 0f;
                    float avgReact = tr.reactCount > 0 ? tr.reactSum / tr.reactCount : 0f;
                    float n = Mathf.Max(1, tr.sampleCount);
                    w.WriteLine(string.Format(inv,
                        "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14:0.00},{15},{16},{17:0.00},{18},{19:0.00},{20:0.000},{21:0.000},{22},{23:0.000},{24:0.000},{25:0.000},{26:0.0},{27:0.0},{28},{29},{30}",
                        sessId, sRun, matchIdx, sCond,
                        tr.id, SafeCsv(tr.displayName), tr.isHuman ? 1 : 0, tr.archetype, tr.difficulty, tr.team,
                        kills, deaths, assists, score, kd, tr.shots, tr.hits, acc, tr.headshots, hs,
                        avgFlick, avgReact, tr.strafeFlips, tr.crouchSamples / n, tr.adsSamples / n, tr.sprintSamples / n,
                        tr.damageDealt, tr.damageTaken, tr.reloads, tr.snapLlmOrders, SafeCsv(logCategory)));
                }
            }

            string sampleMode = _sampleHz <= 0 ? "uncapped_1to1" : "fixed_hz";
            string aimLabJson = isAimLab
                ? string.Format(inv,
                    "  \"aimLab\": {{\"planeCenter\": [{0:0.00}, {1:0.00}, {2:0.00}], \"planeSize\": [{3:0.00}, {4:0.00}, {5:0.00}], \"playerPos\": [{6:0.00}, {7:0.00}, {8:0.00}], \"botPos\": [{9:0.00}, {10:0.00}, {11:0.00}]}},\n",
                    MatchManager.AimLabTargetBounds.center.x, MatchManager.AimLabTargetBounds.center.y, MatchManager.AimLabTargetBounds.center.z,
                    MatchManager.AimLabTargetBounds.size.x, MatchManager.AimLabTargetBounds.size.y, MatchManager.AimLabTargetBounds.size.z,
                    MatchManager.AimLabPlayerPos.x, MatchManager.AimLabPlayerPos.y, MatchManager.AimLabPlayerPos.z,
                    MatchManager.AimLabBotPos.x, MatchManager.AimLabBotPos.y, MatchManager.AimLabBotPos.z)
                : "";
            string meta = "{\n" +
                $"  \"schemaVersion\": 6,\n" +
                $"  \"buildVersion\": \"{SafeJson(buildVersion)}\",\n" +
                $"  \"unityVersion\": \"{SafeJson(unityVersion)}\",\n" +
                $"  \"ticksFile\": \"{SafeJson(ticksFile)}\",\n" +
                $"  \"poseFile\": \"{SafeJson(poseFile)}\",\n" +
                $"  \"sessionId\": {sessId},\n" +
                $"  \"runId\": \"{SafeJson(runId)}\",\n" +
                $"  \"operatorName\": \"{SafeJson(operatorName)}\",\n" +
                $"  \"logCategory\": \"{SafeJson(logCategory)}\",\n" +
                $"  \"debugHudSettings\": {{\"botDebugHudMode\": {botDebugHudMode}, \"spectatorViewMode\": {spectatorViewMode}, \"recordTelemetry\": {(recordTelemetry ? "true" : "false")}}},\n" +
                $"  \"matchIndex\": {matchIdx},\n" +
                $"  \"conditionTag\": \"{SafeJson(condTag)}\",\n" +
                $"  \"scene\": \"{SafeJson(mapName)}\",\n" +
                $"  \"mode\": \"{SafeJson(modeName)}\",\n" +
                $"  \"label\": \"{SafeJson(matchLabel)}\",\n" +
                $"  \"llmMode\": \"{SafeJson(llmMode)}\",\n" +
                $"  \"blind\": {(blind ? "true" : "false")},\n" +
                $"  \"durationSeconds\": {durationS.ToString("0.00", inv)},\n" +
                $"  \"sampleHz\": {_sampleHz},\n" +
                $"  \"sampleMode\": \"{sampleMode}\",\n" +
                $"  \"queueBacked\": true,\n" +
                $"  \"measuredSampleHz\": {measuredHz.ToString("0.00", inv)},\n" +
                $"  \"inputSettings\": {{\"mouseSensitivity\": {mouseSens.ToString("0.###", inv)}, \"adsSensitivityMult\": {adsSensMult.ToString("0.###", inv)}, \"fov\": {fovDeg.ToString("0.#", inv)}, \"invertY\": {(invertY ? "true" : "false")}}},\n" +
                $"  \"graphics\": {graphicsJson},\n" +
                $"  \"gunplayFlags\": {gunplayFlagsJson},\n" +
                $"  \"bounds\": {{\"minX\": {minX.ToString("0.0", inv)}, \"maxX\": {maxX.ToString("0.0", inv)}, \"minZ\": {minZ.ToString("0.0", inv)}, \"maxZ\": {maxZ.ToString("0.0", inv)}}},\n" +
                aimLabJson +
                $"  \"frameDelivery\": {{\"frameCount\": {fCount}, \"avgFrameMs\": {fAvg.ToString("0.000", inv)}, \"p95FrameMs\": {fP95.ToString("0.000", inv)}, \"p99FrameMs\": {fP99.ToString("0.000", inv)}, \"slowFrames33ms\": {slow33}, \"avgCpuMs\": {avgCpuMs.ToString("0.000", inv)}, \"avgGpuMs\": {avgGpuMs.ToString("0.000", inv)}, \"p99GpuMs\": {p99GpuMs.ToString("0.000", inv)}}},\n" +
                $"  \"counts\": {{\"ticks\": {nTicks}, \"events\": {nEvents}, \"flicks\": {nFlicks}, \"recoilShots\": {nRecoils}, \"targetTicks\": {nTargets}}}\n" +
                "}";
            File.WriteAllText(metaPath, meta, new UTF8Encoding(false));

            float hAccPct = hShots > 0 ? 100f * hHits / hShots : 0f;
            float hHsPct = hHits > 0 ? 100f * hHs / hHits : 0f;
            ExperimentPaths.AppendSessionLogRow(sessionLogPath, sessId, runId, matchIdx, condTag, matchLabel, mapName, modeName,
                blind, durationS, alphaKills, bravoKills, hKills, hDeaths, hAccPct, hHsPct, fCount, fAvg, fP95, fP99, slow33);
        }

        private static int LlmOrdersReceived(BotController bot)
        {
            if (bot == null) return 0;
            int count = 0;
            for (int i = 0; i < LLMCommander.All.Count; i++)
            {
                var commander = LLMCommander.All[i];
                if (commander != null && commander.Controls(bot)) count += commander.OrdersReceivedBy(bot);
            }
            return count;
        }

        private void EnsureSavingOverlay()
        {
            if (_overlayGo != null) { _overlayGo.SetActive(true); return; }
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            _overlayGo = new GameObject("LR2 Saving Telemetry Overlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = _overlayGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;
            var scaler = _overlayGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var bgGo = new GameObject("BG", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_overlayGo.transform, false);
            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one; bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.025f, 0.03f, 0.04f, 0.96f);

            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(_overlayGo.transform, false);
            var title = titleGo.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.headingFont != null) title.font = theme.headingFont;
            title.text = "SAVING EXPERIMENT TELEMETRY";
            title.fontSize = 48f;
            title.color = Color.white;
            title.characterSpacing = 4f;
            title.alignment = TextAlignmentOptions.Center;
            var trt = title.rectTransform;
            trt.anchorMin = new Vector2(0.15f, 0.54f); trt.anchorMax = new Vector2(0.85f, 0.64f); trt.offsetMin = trt.offsetMax = Vector2.zero;

            var barBg = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(_overlayGo.transform, false);
            var bbrt = (RectTransform)barBg.transform;
            bbrt.anchorMin = new Vector2(0.32f, 0.485f); bbrt.anchorMax = new Vector2(0.68f, 0.505f); bbrt.offsetMin = bbrt.offsetMax = Vector2.zero;
            barBg.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.12f);

            var barFill = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            barFill.transform.SetParent(barBg.transform, false);
            _overlayBarFill = barFill.GetComponent<Image>();
            _overlayBarFill.color = theme != null ? theme.accent : new Color(1f, 0.71f, 0.28f);
            _overlayBarFill.type = Image.Type.Filled;
            _overlayBarFill.fillMethod = Image.FillMethod.Horizontal;
            _overlayBarFill.fillAmount = 0.05f;
            var bfrt = _overlayBarFill.rectTransform;
            bfrt.anchorMin = Vector2.zero; bfrt.anchorMax = Vector2.one; bfrt.offsetMin = bfrt.offsetMax = Vector2.zero;

            var stGo = new GameObject("Stage", typeof(RectTransform));
            stGo.transform.SetParent(_overlayGo.transform, false);
            _overlayStatusText = stGo.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.bodyFont != null) _overlayStatusText.font = theme.bodyFont;
            _overlayStatusText.fontSize = 20f;
            _overlayStatusText.color = new Color(1f, 1f, 1f, 0.78f);
            _overlayStatusText.alignment = TextAlignmentOptions.Center;
            var srt = _overlayStatusText.rectTransform;
            srt.anchorMin = new Vector2(0.15f, 0.40f); srt.anchorMax = new Vector2(0.85f, 0.47f); srt.offsetMin = srt.offsetMax = Vector2.zero;

            var subGo = new GameObject("Sub", typeof(RectTransform));
            subGo.transform.SetParent(_overlayGo.transform, false);
            _overlaySubText = subGo.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.bodyFont != null) _overlaySubText.font = theme.bodyFont;
            _overlaySubText.text = "WRITING BACKGROUND CSV FILES TO PREVENT IN-MATCH STUTTER";
            _overlaySubText.fontSize = 15f;
            _overlaySubText.color = new Color(1f, 1f, 1f, 0.42f);
            _overlaySubText.alignment = TextAlignmentOptions.Center;
            var surt = _overlaySubText.rectTransform;
            surt.anchorMin = new Vector2(0.15f, 0.34f); surt.anchorMax = new Vector2(0.85f, 0.39f); surt.offsetMin = surt.offsetMax = Vector2.zero;
        }

        private void UpdateOverlayVisuals()
        {
            if (_overlayBarFill != null) _overlayBarFill.fillAmount = Mathf.Clamp01(_saveProgress);
            if (_overlayStatusText != null) _overlayStatusText.text = _saveStage;
        }

        private static string SafeCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0) return "\"" + s.Replace('"', '\'') + "\"";
            return s;
        }

        private static string SafeJson(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "/").Replace("\"", "'");
    }
}
