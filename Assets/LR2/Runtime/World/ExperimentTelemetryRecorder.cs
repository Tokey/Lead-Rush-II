using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Net;
using LR2.UI;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B155: the match log for the player and every bot archetype. Everything of a match is kept in memory as plain rows (one per
    /// soldier and rendered frame, one per event, shot, flick and target) and written by a worker thread behind the saving screen
    /// when the match is over, so nothing touches the disk while someone plays. A match that is quit early is written too, into a
    /// folder of its own with "completed": false.
    /// <para>Schema 7 (12-21). Columns that existed in schema 5 mean what they meant there; schema 6 had changed several of them under
    /// the same names. The meaning of every column: Docs/LOGGING_AND_TELEMETRY.md.</para>
    /// <para>Network matches (12-22): every PC writes a folder of its own under Multiplayer, with the ids, the clock and the players of
    /// <see cref="NetLog"/>. A soldier whose hand is on another PC gets the columns of its body; the rest is in the log of that PC.</para>
    /// <para>Files: this one collects, .Save writes, .Input logs the hand of the local player, .Net has what is different in a network match.</para>
    /// </summary>
    [DefaultExecutionOrder(10030)] // LateUpdate: after the body's motion (130), the bodycam (1100) and the camera shake (10000), before the pose log (10040)
    public partial class ExperimentTelemetryRecorder : MonoBehaviour
    {
        public const int SchemaVersion = 7;
        public static ExperimentTelemetryRecorder Instance { get; private set; }
        public bool IsSaving => _isSaving;

        /// <summary>False from the end of a match until its files are written; the end screen waits for it. A network match goes on without
        /// this PC, so nothing waits there: its files are written beside whatever comes next.</summary>
        public static bool IsIdleOrSaveComplete
        {
            get
            {
                if (Instance == null) return true;
                var mm = MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Ended && !Instance._saveStarted)
                {
                    Instance._endRequested = true;   // LateUpdate of this frame starts the save
                    return Instance._net != null;
                }
                return !Instance._isSaving;
            }
        }
        public static string CliOutputRoot { get; set; } = "";

        // ------------------------------------------------------------------ rows
        private struct TickSample
        {
            public double matchTime, realTime;
            public int frame, actor;            // actor = index into the tracker list
            public float frameDtMs;
            public bool alive;
            public Vector3 pos, vel, eye;
            public float speed, yaw, pitch;
            public float rawLookDx, rawLookDy, recoilDx, recoilDy;
            public float angVelYaw, angVelPitch;
            public Vector2 move;
            public bool sprinting, crouching, proning, aiming, firing, reloading;
            public float aimBlend, lean;
            public int weapon, optic, plan;     // ids of the text table
            public int ammoMag;
            public float hp, armor;
            public bool visibleEnemy, los360, isFlicking, grounded, sliding;
            public float nearestDist, errYaw, errPitch, errTotal, enemyVelLat, nearCover;
            public int botGoal, botOrder;
            public int visibleCount, targetId;
            public float hitRelYaw, hitAge;
            public int virtualKeys;
            public float llmRtt;
            public int kills, deaths;
            public float rayDist, wallLeft, wallRight;
            // schema 6
            public float patDx, patDy, kickDx, kickDy, flinchDx, flinchDy, bodyPitch, bodyYaw, sightOffYaw, sightOffPitch;
            public float adsEased, spread, fov;
            public bool pointAiming, suppressed;
            public int magCap, fireMode, reloadKind, grenades, uiMask;
            // schema 7
            public int inputMask, gunMask, moveState, ammoReserve;
            public float reloadProgress, mouseDx, mouseDy, degPerCount;
            public int chestMask, headMask, screenMask;
            public int aimTargetId;
            public float aimErrYaw, aimErrPitch, aimHeadErr, aimTargetDist;
            public int crossTargetId, crossZone;
            public float scopeFov;
            public int botThreatId, botKnown;
            public float botDetection, botTier;
        }

        private struct TelemetryEvent
        {
            public double matchTime, realTime;
            public int frame;
            public string type;
            public int actorId, targetId;
            public Vector3 pos;
            public float yaw, pitch, distM, errDeg, damage;
            public HitZone zone;
            public string weapon, extra;
        }

        private struct FlickRecord
        {
            public int actor;
            public double startT, endT;
            public float startAngDeg, peakAngVel, timeToPeakFrac, pathLenDeg, straightnessRatio, overshootDeg, finalErrDeg, reactionLatencyS;
            public bool isCombat;
        }

        private enum PostEnd { NextShot, Time, Death, Reload, Switch, End }

        private struct RecoilShotRecord
        {
            public int actor, burstId, shotIdx;
            public string weapon, optic;
            public bool isAds, suppressed, pointAiming;
            public float dtSinceBurstStart;
            // the sums since the shot before this one, as schema 5 wrote them
            public float preKickPitch, preRawPitch, preYawWeave;
            public float errYaw, errPitch;
            public double matchTime;
            public float distM, dtSincePrevShot;
            public int fireMode;
            public float sightOffYaw, sightOffPitch;
            // the window after this shot
            public float postSeconds, postPatPitch, postKickPitch, postFlinchPitch, postKickYaw, postRawPitch, postRawYaw, postYawWeave;
            public PostEnd postEnd;
            public int targetId;
            public bool targetVisible;
            public int hitTargetId;
            public HitZone hitZone;
            public float hitDamage;
            public bool hit, hitKill, hitThroughCover;
            public float spread, aimErrYaw, aimErrPitch, aimYaw, aimPitch, roundYaw, roundPitch;
            public int pellets, sprayIdx, ammoAfter;
            public float patternPitch, patternYaw, punch, feelStrength, feelLean, feelSettle;
        }

        private struct TargetTickSample
        {
            public double matchTime;
            public int targetId;
            public bool rangeTarget;
            public Vector3 pos, vel;
            public float hp, maxHp, radiusM, ageS;
        }

        private sealed class Rows
        {
            public readonly RowStore<TickSample> ticks = new RowStore<TickSample>(4096);
            public readonly RowStore<TelemetryEvent> events = new RowStore<TelemetryEvent>(2048);
            public readonly RowStore<FlickRecord> flicks = new RowStore<FlickRecord>(512);
            public readonly RowStore<RecoilShotRecord> recoils = new RowStore<RecoilShotRecord>(512);
            public readonly RowStore<TargetTickSample> targets = new RowStore<TargetTickSample>(4096);
            public readonly RowStore<float> frameMs = new RowStore<float>(16384);
            public readonly RowStore<InputFrame> input = new RowStore<InputFrame>(4096);
            public readonly RowStore<KeyEdge> keys = new RowStore<KeyEdge>(1024);
            public readonly RowStore<MouseReport> mouse = new RowStore<MouseReport>(16384);
            public readonly List<string> llmCalls = new List<string>(256);
        }

        private class ActorTracker
        {
            public int index, id;
            public Combatant combatant;
            public SoldierController soldier;
            public BotController bot;
            public string displayName;
            public bool isHuman;
            public BotArchetype archetype;
            public int difficulty;
            public TeamId team;
            public CombatantStats stats;        // stays when the soldier is gone (a player left a network match)
            /// <summary>The hand of this soldier is on another PC of a network match: here is only its body.</summary>
            public bool remote;
            /// <summary>And nothing in the files says who plays it, because a blind test runs on this PC.</summary>
            public bool hidden;
            public Action<SoldierController, SoldierInput> onInput;

            // Object.name makes a new text on every read; it is read again only when the thing changes
            private Component _nameOf, _scopeOf;
            private string _itemName = "";
            public int weaponText, opticText;
            public Camera scopeCamera;
            private LR2Firearm _opticGun;
            private int _planKey = -1, _planText;

            public string ItemName(Component item, TextTable texts)
            {
                if (item != _nameOf)
                {
                    _nameOf = item;
                    _itemName = item != null ? item.name : "";
                    weaponText = texts.Id(_itemName);
                }
                return _itemName;
            }

            public void ReadOptic(LR2Firearm gun, TextTable texts)
            {
                Component scope = gun != null ? gun.ActiveScope : null;
                if (scope == _scopeOf && gun == _opticGun) return;
                _scopeOf = scope;
                _opticGun = gun;
                opticText = texts.Id(gun == null ? "" : scope != null ? scope.name : "Iron");
                scopeCamera = scope != null ? scope.GetComponentInChildren<Camera>(true) : null;
            }

            public int PlanText(TextTable texts)
            {
                if (bot == null) return 0;
                var goal = bot.Intent.goal;
                var action = bot.ActiveMicroAction;
                int key = ((int)goal << 8) | (int)action;
                if (key != _planKey) { _planKey = key; _planText = texts.Id(goal + "/" + action); }
                return _planText;
            }

            // where the body is this frame, read once for everybody who looks at it
            public bool alive;
            public Vector3 chest, head, velocity;

            // sums over the rendered frames of one sample
            public Vector2 accRawLook, accRecoil, accPattern, accKick, accFlinch, accMouse;
            public bool accFire;
            public int accInput, inputNow, inputFrame = -1;

            public float prevYaw, prevPitch;
            public bool prevAim, prevCrouch, prevSprint, prevReload, prevAlive = true, prevTargetVis, prevSwitching, prevInspect;
            public bool prevGrounded = true;
            public SoldierMoveState prevMove;
            public int reloadStartAmmo;
            public string prevWeapon = "";
            public double lastIncomingHitTime = -999;
            public float lastIncomingHitRelYaw;
            public Combatant prevTarget;
            public float prevTargetDist;
            public double targetAcquiredAt = -999;
            public bool loggedFirstShotForAcquire;

            // flick detector: a dwell under the low speed ends a flick, so the gaps between two mouse reports never cut one in half
            public bool inFlick, flickIsCombat;
            public double flickStartT, flickTimeAtPeak, flickLastFastT;
            public float flickStartYaw, flickStartPitch, flickGoalYaw, flickGoalPitch, flickPeakAngVel, flickPathDeg, flickMaxBeyondGoal, flickReactLat;
            public float flickLowVelTimer, flickLastFastYaw, flickLastFastPitch, flickLastFastErr;

            // recoil: the sums before a shot (schema 5) and the window after it
            public int burstId, burstShotIdx;
            public double lastShotTime = -999, burstStartTime = -999;
            public float preKickPitch, preRawPitch, preYawWeave;
            public int lastPostFrame = -1;
            public float postWindow = 0.12f;
            public bool hasPendingRecoil;
            public RecoilShotRecord pending;
            // the round's hit is reported before the shot itself, in the same frame
            public int hitFrame = -1, hitTargetId;
            public HitZone hitZone;
            public float hitDamage;
            public bool hitKill, hitThroughCover;
            public double lastGrenadeThrowAt = -999;

            // totals for the summary
            public int shots, hits, headshots, reloads, flickCount, reactCount, strafeFlips, sampleCount, crouchSamples, adsSamples, sprintSamples;
            public float damageDealt, damageTaken, flickDurSum, reactSum, strafeSignPrev;

            // read on the main thread for the save
            public bool snapHasCombatant;
            public int snapKills, snapDeaths, snapAssists, snapScore, snapLlmOrders;
        }

        private const float FlickLowVelDwellSec = 0.035f;
        private const float BurstGapSeconds = 0.36f;
        private const float LegacySightRange = 85f;   // has_visible_enemy and its family, as in schema 5
        private const float SightRange = 260f;        // the masks and the aim target
        private const float CrosshairRange = 100f;    // crosshair_ray_dist, as in schema 5
        private const float HeardStepRange = 40f;     // LR2Audio: farther steps of others are not played
        private const float ShortestSavedMatch = 20f; // a match left earlier than this is not worth a folder

        /// <summary>0 = every rendered frame; above 0 = samples per second.</summary>
        private int _sampleHz;
        private float _sampleInterval;
        private double _nextSampleAt, _lastSampleTime = -1;
        private double _matchStart = -1, _realStart;
        private DateTime _startedUtc;
        private float _mapMinX = -50f, _mapMaxX = 50f, _mapMinZ = -50f, _mapMaxZ = 50f;

        private Rows _rows = new Rows();
        private readonly TextTable _texts = new TextTable();
        private readonly Dictionary<Combatant, ActorTracker> _trackers = new Dictionary<Combatant, ActorTracker>(24);
        private readonly List<ActorTracker> _trackerList = new List<ActorTracker>(24);
        private readonly List<Combatant> _drones = new List<Combatant>(16);
        private readonly Dictionary<Combatant, int> _droneTargetIds = new Dictionary<Combatant, int>(32);
        private readonly Dictionary<int, double> _droneSpawnTimes = new Dictionary<int, double>(32);
        private readonly RaycastHit[] _rayHits = new RaycastHit[32];
        private Vector3[] _coverSpots = Array.Empty<Vector3>();
        private int _coverCount = -1;
        private int _nextDroneTargetId = 1001;
        private double _nextWorldAt, _nextZoneAt;

        private bool _isSaving, _saveStarted, _savedUnfinished, _endRequested;
        private bool _paused;
        private double _pauseStartedReal, _pausedSeconds;
        private int _pauseCount;
        private bool _settingsDirty;
        private Dictionary<string, string> _settingsStart, _settingsNow;
        private readonly List<string> _settingChanges = new List<string>();
        private string _actorsAtStart = "[]";
        private static int s_matchOrdinal;
        private TelemetryMeta.PresenterTally _present;

        private bool _matchDirResolved;
        private string _matchOutDir = "", _matchSessionLogPath = "", _matchIdTag = "", _matchRunId = "";
        private ExperimentLogCategory _matchCategory;
        private static readonly object LlmLogSync = new object();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOutputState()
        {
            Instance = null;
            CliOutputRoot = "";
            s_matchOrdinal = 0;
            Application.quitting -= WaitForPendingWrite;
            Application.quitting += WaitForPendingWrite;
            Application.wantsToQuit -= SaveBeforeQuit;
            Application.wantsToQuit += SaveBeforeQuit;
        }

        public static ExperimentLogCategory CurrentLogCategory =>
            MatchManager.NetRole != MatchManager.NetMatchRole.Off
                ? ExperimentLogCategory.Multiplayer
                : ExperimentSessionRunner.IsSessionActive
                ? ExperimentLogCategory.Experiments
                : (SkirmishSetup.Active && SkirmishSetup.PlayerSpectates ? ExperimentLogCategory.AIvsAI : ExperimentLogCategory.Skirmish);

        public static void AppendLlmCallLog(string jsonLine)
        {
            if (string.IsNullOrWhiteSpace(jsonLine)) return;
            // Queue all in-round LLM logs in RAM and flush to disk only after MatchState.Ended (zero mid-round file I/O).
            if (Instance != null && Instance._savedUnfinished) return;
            if (Instance != null && !Instance._saveStarted)
            {
                lock (LlmLogSync)
                    Instance._rows.llmCalls.Add(jsonLine);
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

        private static bool AskedOnCommandLine =>
            Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2RecordTelemetry") >= 0 || !string.IsNullOrEmpty(CliOutputRoot);

        public static void EnsureForMatch()
        {
            if (Instance != null) return;
            if (!ShouldRecordForMatch(LR2Settings.RecordTelemetry, ExperimentSessionRunner.IsSessionActive, AskedOnCommandLine)) return;
            var go = new GameObject("[LR2 Experiment Telemetry]");
            go.AddComponent<ExperimentTelemetryRecorder>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            s_matchOrdinal++;
            JoinNetMatch();
            if (!_noScreen) PoseRecorder.EnsureFor(this);   // B212: lossless full-body pose log next to the CSVs
            int cfgHz = _noScreen ? NoScreenHz : ExperimentSessionRunner.IsSessionActive && ExperimentSessionRunner.ActiveConfig != null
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
            // during the countdown, so the first frame of play does no extra work; twice, because reflection builds its fast path on the second read
            _settingsStart = TelemetryMeta.SettingsSnapshot();
            _settingsNow = TelemetryMeta.SettingsSnapshot();
            KeepMouseReports();

            GameEvents.ShotFired += OnShotFired;
            GameEvents.Hit += OnHit;
            GameEvents.Killed += OnKilled;
            GameEvents.GrenadeThrown += OnGrenadeThrown;
            GameEvents.Noise += OnNoise;
            GameEvents.NearMiss += OnNearMiss;
            GameEvents.ScoreAwarded += OnScore;
            GameEvents.MedalAwarded += OnMedal;
            GameEvents.DroneSpawned += OnDroneSpawned;
            GameEvents.AmmoResupplied += OnAmmoResupplied;
            GameEvents.AttachmentChanged += OnAttachmentChanged;
            GameEvents.WallDamaged += OnWallDamaged;
            GameEvents.WorldLogged += OnWorldLogged;
            GameEvents.MatchStateChanged += OnMatchStateChanged;
            SquadOrders.Called += OnOrderCalled;
            LR2Settings.Changed += OnSettingsChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                // a scene that went away without the usual way out: what was collected is still worth a file
                if (!_saveStarted) SaveUnfinishedNow("scene_unloaded");
                Instance = null;
            }
            UnhookInput();
            foreach (var tr in _trackerList)
                if (tr.soldier != null && tr.onInput != null) tr.soldier.InputConsumed -= tr.onInput;
            GameEvents.ShotFired -= OnShotFired;
            GameEvents.Hit -= OnHit;
            GameEvents.Killed -= OnKilled;
            GameEvents.GrenadeThrown -= OnGrenadeThrown;
            GameEvents.Noise -= OnNoise;
            GameEvents.NearMiss -= OnNearMiss;
            GameEvents.ScoreAwarded -= OnScore;
            GameEvents.MedalAwarded -= OnMedal;
            GameEvents.DroneSpawned -= OnDroneSpawned;
            GameEvents.AmmoResupplied -= OnAmmoResupplied;
            GameEvents.AttachmentChanged -= OnAttachmentChanged;
            GameEvents.WallDamaged -= OnWallDamaged;
            GameEvents.WorldLogged -= OnWorldLogged;
            GameEvents.MatchStateChanged -= OnMatchStateChanged;
            SquadOrders.Called -= OnOrderCalled;
            LR2Settings.Changed -= OnSettingsChanged;
        }

        // ------------------------------------------------------------------ clock
        /// <summary>B212: seconds since the match began on the game's clock, the match_time of every file; below 0 before that.</summary>
        public double MatchNow => _matchStart < 0 ? -1 : Time.timeAsDouble - _matchStart;
        /// <summary>Seconds since the match began on the clock of the PC, which goes on in a pause.</summary>
        private double RealNow => Time.realtimeSinceStartupAsDouble - _realStart;
        /// <summary>True while rows are taken.</summary>
        private bool Recording => _matchStart >= 0 && !_saveStarted;

        private void StartClock()
        {
            if (_net != null)
            {
                // the rows of the connection count from the same moment
                _net.PlayBegan();
                _matchStart = _net.MatchStart;
                _realStart = _net.RealStart;
            }
            else
            {
                _matchStart = Time.timeAsDouble;
                _realStart = Time.realtimeSinceStartupAsDouble;
            }
            _startedUtc = DateTime.UtcNow;
            _lastSampleTime = _matchStart;
            _nextSampleAt = _matchStart;
            RefreshParticipants();
            foreach (var tr in _trackerList)
            {
                // the soldiers are known since the countdown, in which the player may have looked around and pressed something
                if (tr.soldier == null) continue;
                tr.prevYaw = tr.soldier.Yaw;
                tr.prevPitch = tr.soldier.Pitch;
                tr.accInput = 0;
            }
            if (_settingsDirty)
            {
                // changed during the countdown: the match begins with the new value
                _settingsDirty = false;
                _settingsStart = _settingsNow = TelemetryMeta.SettingsSnapshot();
            }
            HookInput();
            _actorsAtStart = ActorsJson();
        }

        private void OnMatchStateChanged(MatchStateEvent e)
        {
            if (_saveStarted) return;
            if (e.current == MatchState.Playing && _matchStart < 0) StartClock();
            if (_matchStart >= 0)
                AddEvent("MATCH_STATE", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, 0f, HitZone.Generic, e.current.ToString(), "prev=" + e.previous);
            // The save must not start here: this runs inside the event of the winning kill, before this log has heard of the kill,
            // and until 12-21 the last SHOT, KILL and DEATH of every match that ended on score were lost that way.
            if (e.current == MatchState.Ended) _endRequested = true;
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
                bool remote = _net != null && !c.IsLocalPlayer && (_netClient || c.IsRemoteHuman);
                if (remote) bot = null;     // the one on this body is switched off
                var tr = new ActorTracker
                {
                    index = _trackerList.Count,
                    id = _net != null ? c.NetId : _trackerList.Count + 1,   // in a network match the same number on every PC
                    combatant = c,
                    stats = c.stats,
                    remote = remote,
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
                if (_net != null) ReadDriver(tr);
                if (sc != null && !remote)
                {
                    // one path for the player and the bots: the buttons their controller has just acted on
                    tr.onInput = (_, input) =>
                    {
                        tr.inputNow = InputMask(input);
                        tr.inputFrame = Time.frameCount;
                        tr.accInput |= tr.inputNow;
                    };
                    sc.InputConsumed += tr.onInput;
                }
                _trackers[c] = tr;
                _trackerList.Add(tr);
            }
        }

        private List<(int id, Combatant c)> ActorList(bool remote = true)
        {
            var list = new List<(int, Combatant)>(_trackerList.Count);
            foreach (var tr in _trackerList)
                if (remote || !tr.remote) list.Add((tr.id, tr.combatant));
            return list;
        }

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

        private void OnSettingsChanged() => _settingsDirty = true;

        private void LogSettingChanges()
        {
            _settingsDirty = false;
            var now = TelemetryMeta.SettingsSnapshot();
            foreach (var (name, from, to) in TelemetryMeta.SettingsDiff(_settingsNow, now))
            {
                AddEvent("SETTING_CHANGED", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, 0f, HitZone.Generic, name, $"from={from};to={to}");
                _settingChanges.Add(string.Format(CultureInfo.InvariantCulture, "{{\"matchTime\": {0:0.000}, \"name\": \"{1}\", \"from\": \"{2}\", \"to\": \"{3}\"}}",
                    MatchNow, TelemetryMeta.Escape(name), TelemetryMeta.Escape(from), TelemetryMeta.Escape(to)));
            }
            _settingsNow = now;
            _laserOn = LR2Settings.LaserEnabled;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (Recording) AddEvent(focused ? "FOCUS_GAINED" : "FOCUS_LOST", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, 0f, HitZone.Generic, "", "");
        }

        private void NotePause(bool stopped)
        {
            if (stopped == _paused) return;
            _paused = stopped;
            if (stopped)
            {
                _pauseStartedReal = RealNow;
                _pauseCount++;
                AddEvent("PAUSE", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, 0f, HitZone.Generic, "", "");
                return;
            }
            double seconds = RealNow - _pauseStartedReal;
            _pausedSeconds += seconds;
            AddEvent("RESUME", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, (float)seconds, HitZone.Generic, "", "");
        }

        private long _costTicks, _costMax;
        private int _costFrames;

        private void LateUpdate()
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordFrame();
            if (!Recording) return;
            // what the recorder itself costs is part of the log (Meta.recorderCost)
            long took = System.Diagnostics.Stopwatch.GetTimestamp() - from;
            _costTicks += took;
            if (_costFrames++ > 0 && took > _costMax) _costMax = took;
        }

        private void RecordFrame()
        {
            if (_isSaving) { UpdateOverlayVisuals(); return; }
            if (_saveStarted) return;
            var mm = MatchManager.Instance;
            bool playing = mm != null && mm.State == MatchState.Playing;
            if (playing && _matchStart < 0) StartClock();
            if (_matchStart < 0)
            {
                if (_endRequested) _saveStarted = true;   // ended without ever having begun: nothing to write
                else if (!_warm && mm != null && mm.State == MatchState.Countdown && mm.Participants.Count > 0)
                {
                    // the code behind the first rows is compiled now and not in the first frame of play
                    _warm = true;
                    RefreshParticipants();
                    ActorsJson();
                }
                return;
            }
            if (!playing && !_endRequested) return;

            // whatever goes wrong in one frame of the log, a match that ended is saved
            try { LogFrame(); }
            finally { if (_endRequested) StartSaving(); }
        }

        private void LogFrame()
        {
            StampPhysicsEvents();
            // the clock tells and not the time scale: the frame in which Esc is pressed was still played, the menu stops the game at its end
            bool stopped = Time.deltaTime <= 0f;
            NotePause(stopped);
            if (_settingsDirty) LogSettingChanges();
            if (_net != null) FollowPlayers();
            else if (_trackerList.Count == 0) RefreshParticipants();
            LogInputFrame(stopped);
            // in a pause too: a click on RESUME gives the view back in that same frame, before the clock runs again
            for (int i = 0; i < _trackerList.Count; i++) AccumulateFrame(_trackerList[i]);
            if (!stopped)
            {
                _rows.frameMs.Add() = Time.unscaledDeltaTime * 1000f;

                double now = Time.timeAsDouble;
                bool due = _sampleHz <= 0 || _endRequested || now >= _nextSampleAt;
                if (due)
                {
                    float interval = (float)Math.Max(0.0001, now > _lastSampleTime ? now - _lastSampleTime : Time.deltaTime);
                    _lastSampleTime = now;
                    if (_sampleHz > 0)
                    {
                        _nextSampleAt += _sampleInterval;
                        if (_nextSampleAt < now - _sampleInterval) _nextSampleAt = now + _sampleInterval;
                    }
                    SampleTick(now - _matchStart, interval);
                    _net?.Frame();
                }
                PollWorld(now - _matchStart);
            }
        }

        /// <summary>The deltas of one rendered frame of one soldier.</summary>
        private void AccumulateFrame(ActorTracker tr)
        {
            var sc = tr.soldier;
            if (tr.remote || sc == null || sc.IsDead) return;
            tr.accRawLook += sc.LastRawLookDelta;
            tr.accRecoil += sc.LastRecoilKickDelta;
            tr.accPattern += sc.LastPatternRecoilDelta;
            tr.accKick += sc.LastViewKickDelta;
            tr.accFlinch += sc.LastFlinchDelta;
            tr.accFire |= sc.LastFireInput;
            // as in schema 5: what the look did since the last shot, the frame of the shot included
            tr.preKickPitch += sc.LastRecoilKickDelta.y;
            tr.preRawPitch += sc.LastRawLookDelta.y;
            tr.preYawWeave += Mathf.Abs(sc.LastRawLookDelta.x);
            AccumulateAfterShot(tr);
            if (tr.hasPendingRecoil && Time.timeAsDouble - tr.lastShotTime >= tr.postWindow) CloseShot(tr, PostEnd.Time);
        }

        /// <summary>The window after a shot. The next shot asks for it before this frame's LateUpdate does, so it counts each frame once.</summary>
        private static void AccumulateAfterShot(ActorTracker tr)
        {
            if (!tr.hasPendingRecoil || tr.lastPostFrame == Time.frameCount) return;
            tr.lastPostFrame = Time.frameCount;
            var sc = tr.soldier;
            tr.pending.postPatPitch += sc.LastPatternRecoilDelta.y;
            tr.pending.postKickPitch += sc.LastViewKickDelta.y;
            tr.pending.postFlinchPitch += sc.LastFlinchDelta.y;
            tr.pending.postKickYaw += sc.LastPatternRecoilDelta.x + sc.LastViewKickDelta.x;
            tr.pending.postRawPitch += sc.LastRawLookDelta.y;
            tr.pending.postRawYaw += sc.LastRawLookDelta.x;
            tr.pending.postYawWeave += Mathf.Abs(sc.LastRawLookDelta.x);
        }

        private void CloseShot(ActorTracker tr, PostEnd end)
        {
            if (!tr.hasPendingRecoil) return;
            tr.pending.postEnd = end;
            tr.pending.postSeconds = (float)Math.Max(0, Time.timeAsDouble - tr.lastShotTime);
            _rows.recoils.Add() = tr.pending;
            tr.hasPendingRecoil = false;
        }

        // ------------------------------------------------------------------ one sample of everybody
        private struct View
        {
            public Vector3 origin, look, aim;
            public Quaternion toView;
            public float yaw, pitch, halfHoriz, halfVert, tanHoriz, tanVert;
            public bool byAngle;
        }

        private struct Sight
        {
            public Combatant inFov, los, any, aim;
            public float dFov, angFov, dLos, dAny, aimAngle;
            public int visible, chestMask, headMask, screenMask;
            public Vector3 aimChest, aimHead, pickChest;
        }

        private void SampleTick(double matchTime, float interval)
        {
            // the hit boxes follow the skeleton only with the physics step (50 Hz); the aim line has to meet them where they are drawn
            Physics.SyncTransforms();
            var all = Combatant.All;
            _drones.Clear();
            for (int i = 0; i < all.Count; i++)
            {
                var d = all[i];
                if (d == null || d.Team != TeamId.Hostile || !d.IsAlive) continue;
                _drones.Add(d);
                int did = EnsureDroneTargetId(d);
                var orb = d.GetComponent<OrbDrone>();
                ref var t = ref _rows.targets.Add();
                t.matchTime = matchTime;
                t.targetId = did;
                t.rangeTarget = orb != null && orb.IsRangeTarget;
                t.pos = d.ChestPosition;
                t.vel = d.Velocity;
                t.hp = d.Health != null ? d.Health.Current : 0f;
                t.maxHp = d.Health != null ? d.Health.Max : 0f;
                t.radiusM = orb != null ? orb.WorldRadius : 0.32f;
                t.ageS = (float)Math.Max(0, matchTime - (_droneSpawnTimes.TryGetValue(did, out double born) ? born : matchTime));
            }
            for (int i = 0; i < _trackerList.Count; i++)
            {
                var tr = _trackerList[i];
                var c = tr.combatant;
                tr.alive = c != null && c.IsAlive;
                if (!tr.alive) continue;
                tr.chest = c.ChestPosition;
                tr.head = c.HeadPosition;
                tr.velocity = c.Velocity;
            }
            ReadCover();
            double real = RealNow;
            float dtMs = Time.unscaledDeltaTime * 1000f;
            for (int i = 0; i < _trackerList.Count; i++)
            {
                if (_trackerList[i].remote) SampleBody(_trackerList[i], matchTime, real, dtMs);
                else SampleActor(_trackerList[i], matchTime, real, dtMs, interval);
            }
        }

        private void ReadCover()
        {
            var cover = CoverPoint.All;
            if (cover.Count == _coverCount) return;   // cover points do not move; one that is switched off changes the count
            _coverCount = cover.Count;
            _coverSpots = new Vector3[_coverCount];
            for (int i = 0; i < _coverCount; i++) _coverSpots[i] = cover[i] != null ? cover[i].transform.position : new Vector3(1e6f, 0f, 1e6f);
        }

        private void SampleActor(ActorTracker tr, double matchTime, double real, float dtMs, float interval)
        {
            var c = tr.combatant;
            var sc = tr.soldier;
            if (c == null || sc == null) return;
            bool alive = tr.alive;
            float yaw = sc.Yaw, pitch = sc.Pitch;
            if (alive && !tr.prevAlive)
            {
                AddEvent("RESPAWN", tr.id, 0, c.Position, yaw, pitch, 0f, 0f, 0f, HitZone.UpperTorso, "", "");
                tr.prevYaw = yaw;       // the turn from the dead view to the spawn view is not an aim movement
                tr.prevPitch = pitch;
            }
            if (!alive && tr.prevAlive)
            {
                CloseShot(tr, PostEnd.Death);
                if (tr.inFlick) EndFlick(tr, tr.flickLastFastT, tr.flickLastFastYaw, tr.flickLastFastPitch, tr.flickLastFastErr);
                tr.preKickPitch = tr.preRawPitch = tr.preYawWeave = 0f;
            }
            tr.prevAlive = alive;

            float angVelYaw = Mathf.DeltaAngle(tr.prevYaw, yaw) / interval;
            float angVelPitch = (pitch - tr.prevPitch) / interval;
            tr.prevYaw = yaw;
            tr.prevPitch = pitch;

            var gun = sc.ActiveFirearm;
            Vector3 eye = sc.AimOrigin;
            Vector2 aimYP = LR2Math.DirectionToYawPitch(sc.AimDirection);
            float liveFov = sc.ViewCamera != null ? sc.ViewCamera.fieldOfView : LR2Settings.VerticalFov(LR2Settings.FieldOfView, LR2Settings.FovReferenceAspect);
            var sight = new Sight { dFov = 999f, angFov = 999f, dLos = 999f, dAny = 999f, aimAngle = 999f };
            if (alive)
            {
                float aspect = Screen.height > 0 ? Screen.width / (float)Screen.height : LR2Settings.FovReferenceAspect;
                float hipFov = LR2Settings.VerticalFov(LR2Settings.FieldOfView, LR2Settings.FovReferenceAspect);
                Quaternion look = Quaternion.Euler(pitch, yaw, 0f);
                float tanVert = Mathf.Tan(Mathf.Clamp(liveFov, 1f, 170f) * 0.5f * Mathf.Deg2Rad);
                var view = new View
                {
                    origin = eye, look = look * Vector3.forward, aim = sc.AimDirection, toView = Quaternion.Inverse(look), yaw = yaw, pitch = pitch,
                    // has_visible_enemy and its family use the hip picture of the settings around the look for everyone, aiming or not, as in
                    // schema 5: the time an enemy is in view must not depend on how often somebody aims
                    halfHoriz = Mathf.Clamp(Camera.VerticalToHorizontalFieldOfView(hipFov, aspect) * 0.5f, 35f, 75f),
                    halfVert = Mathf.Clamp(hipFov * 0.5f, 22f, 45f),
                    tanVert = tanVert, tanHoriz = tanVert * aspect,
                    byAngle = MatchManager.IsAimLabActive
                };
                for (int j = 0; j < _trackerList.Count; j++)
                {
                    var o = _trackerList[j];
                    if (o == tr || !o.alive || !c.IsHostileTo(o.combatant)) continue;
                    Look(view, o.combatant, o.chest, o.head, o.id - 1, ref sight);
                }
                for (int j = 0; j < _drones.Count; j++)
                    if (_drones[j] != c && c.IsHostileTo(_drones[j])) Look(view, _drones[j], _drones[j].ChestPosition, _drones[j].HeadPosition, -1, ref sight);
            }

            Combatant nearest = sight.inFov ?? sight.los ?? sight.any;
            float minDist = sight.inFov != null ? sight.dFov : sight.los != null ? sight.dLos : sight.dAny;
            bool inView = sight.inFov != null;
            Vector3 vel = sc.Movement != null ? sc.Movement.Velocity : c.Velocity;
            float errYaw = 0f, errPitch = 0f, errTotal = 0f, enemyVelLat = 0f;
            if (nearest != null)
            {
                Vector3 dir = nearest.ChestPosition - eye;
                Vector2 to = LR2Math.DirectionToYawPitch(dir);
                // Pitch grows downward: errPitch > 0 means the middle of the view is above the chest; errYaw > 0 means right of it.
                errYaw = Mathf.DeltaAngle(to.x, yaw);
                errPitch = to.y - pitch;
                errTotal = Vector3.Angle(Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward, dir);
                Vector3 flat = new Vector3(dir.x, 0f, dir.z);
                if (flat.sqrMagnitude > 0.001f)
                    enemyVelLat = Vector3.Dot(nearest.Velocity - vel, Vector3.Cross(Vector3.up, flat.normalized).normalized);
            }

            NoteTarget(tr, c, nearest, inView, minDist, errTotal, yaw, pitch);
            string weapon = tr.ItemName(sc.ActiveItem, _texts);
            tr.ReadOptic(gun, _texts);
            int ammo = gun != null ? gun.AmmoInMagazine : 0;
            var moveState = sc.Movement != null ? sc.Movement.State : SoldierMoveState.Idle;
            bool grounded = sc.Movement == null || sc.Movement.IsGrounded;
            NoteTransitions(tr, sc, c, alive, weapon, ammo, moveState, grounded, vel, yaw, pitch);
            if (alive) UpdateFlickDetector(tr, matchTime, interval, yaw, pitch, angVelYaw, angVelPitch, errTotal, inView, nearest);

            float nearCover = -1f;
            if (alive)
            {
                float best = 12f * 12f;
                Vector3 p = c.Position;
                for (int i = 0; i < _coverSpots.Length; i++)
                {
                    float d = (_coverSpots[i] - p).sqrMagnitude;
                    if (d < best) best = d;
                }
                nearCover = Mathf.Sqrt(best);

                CountStance(tr, sc);
            }

            ref var s = ref _rows.ticks.Add();
            s.matchTime = matchTime;
            s.realTime = real;
            s.frame = Time.frameCount;
            s.frameDtMs = dtMs;
            s.actor = tr.index;
            s.alive = alive;
            s.pos = c.Position;
            s.vel = vel;
            s.eye = eye;
            s.speed = new Vector2(vel.x, vel.z).magnitude;
            s.yaw = yaw;
            s.pitch = pitch;
            s.angVelYaw = angVelYaw;
            s.angVelPitch = angVelPitch;
            s.sprinting = sc.IsSprinting;
            s.crouching = sc.IsCrouching;
            s.proning = sc.IsProning;
            s.aiming = sc.IsAiming;
            s.aimBlend = sc.AimBlend;
            s.reloading = sc.IsReloading;
            s.weapon = tr.weaponText;
            s.optic = tr.opticText;
            s.plan = tr.PlanText(_texts);
            s.ammoMag = ammo;
            s.hp = c.Health != null ? c.Health.Current : 0f;
            s.armor = c.Health != null ? c.Health.Armor : 0f;
            s.visibleEnemy = inView;
            s.los360 = sight.los != null;
            s.visibleCount = sight.visible;
            s.nearestDist = nearest != null ? minDist : -1f;
            s.targetId = TargetIdOf(nearest);
            s.errYaw = errYaw;
            s.errPitch = errPitch;
            s.errTotal = errTotal;
            s.enemyVelLat = enemyVelLat;
            s.nearCover = nearCover;
            s.isFlicking = alive && (tr.inFlick || (tr.bot != null && tr.bot.IsFlickingNow));   // a dead bot keeps the flag of its last moment
            s.grounded = grounded;
            s.sliding = moveState == SoldierMoveState.Sliding;
            s.hitRelYaw = tr.lastIncomingHitRelYaw;
            s.hitAge = tr.lastIncomingHitTime >= 0 ? (float)(Time.timeAsDouble - tr.lastIncomingHitTime) : -1f;
            s.kills = c.stats.kills;
            s.deaths = c.stats.deaths;
            s.wallLeft = s.wallRight = 15f;
            s.rayDist = -1f;
            s.bodyPitch = sc.Body != null ? sc.Body.ViewTurn.x : 0f;
            s.bodyYaw = sc.Body != null ? sc.Body.ViewTurn.y : 0f;
            s.adsEased = sc.AimEased;
            s.fov = liveFov;
            s.grenades = sc.GrenadesLeft;
            s.uiMask = UiMask(tr.isHuman, sc);
            s.moveState = (int)moveState;
            s.scopeFov = tr.scopeCamera != null && tr.scopeCamera.isActiveAndEnabled ? tr.scopeCamera.fieldOfView : float.NaN;
            bool hand = tr == _human && _hand != null;
            s.mouseDx = hand ? tr.accMouse.x : float.NaN;
            s.mouseDy = hand ? tr.accMouse.y : float.NaN;
            s.degPerCount = hand ? _hand.LastDegPerCount : float.NaN;
            if (gun != null)
            {
                s.pointAiming = alive && gun.IsPointAiming;
                s.spread = gun.CurrentSpread;
                s.magCap = gun.MagazineSize;
                s.suppressed = gun.IsSuppressed;
                s.fireMode = (int)gun.FireMode;
                s.reloadKind = sc.IsReloading ? (gun.IsTacticalReload ? 1 : 2) : 0;
                s.ammoReserve = gun.ReserveAmmo;
                s.reloadProgress = gun.ReloadProgress;
            }
            s.botDetection = s.botTier = float.NaN;
            if (tr.bot != null)
            {
                s.botGoal = (int)tr.bot.Intent.goal;
                s.botOrder = (int)(tr.bot.Blackboard.hasDirective ? tr.bot.Blackboard.directive.order : BotOrder.None);
                s.llmRtt = LastLlmRttFor(tr.bot);
                s.botTier = tr.bot.IsAdaptiveMode || !float.IsNaN(tr.bot.SoftLevel) ? tr.bot.DifficultyTier : tr.bot.TierIndex;
                var senses = alive ? tr.bot.Perception : null;   // of the dead it still holds what they saw last
                if (!alive) s.botDetection = 0f;
                if (senses != null)
                {
                    var threat = senses.BestThreat;
                    s.botThreatId = threat != null ? TargetIdOf(threat.combatant) : 0;
                    s.botDetection = threat != null ? threat.detection : 0f;
                    s.botKnown = senses.KnownEnemyCount;
                }
            }
            // On a row of a dead soldier everything that comes from the hands or the eyes stays 0: until schema 6 the last living
            // frame was repeated there.
            if (alive)
            {
                s.rawLookDx = tr.accRawLook.x;
                s.rawLookDy = tr.accRawLook.y;
                s.recoilDx = tr.accRecoil.x;
                s.recoilDy = tr.accRecoil.y;
                s.patDx = tr.accPattern.x;
                s.patDy = tr.accPattern.y;
                s.kickDx = tr.accKick.x;
                s.kickDy = tr.accKick.y;
                s.flinchDx = tr.accFlinch.x;
                s.flinchDy = tr.accFlinch.y;
                s.move = sc.LastMoveInput;
                s.lean = sc.LastLeanInput;
                s.firing = tr.accFire;
                s.inputMask = tr.accInput;
                s.gunMask = GunMask(sc, gun);
                s.virtualKeys = VirtualKeyMask(tr.bot, sc);
                s.sightOffYaw = Mathf.DeltaAngle(yaw, aimYP.x);
                s.sightOffPitch = aimYP.y - pitch;
                s.chestMask = sight.chestMask;
                s.headMask = sight.headMask;
                s.screenMask = sight.screenMask;
                if (sight.aim != null)
                {
                    Vector3 dir = sight.aimChest - eye;
                    Vector2 to = LR2Math.DirectionToYawPitch(dir);
                    s.aimTargetId = TargetIdOf(sight.aim);
                    s.aimErrYaw = Mathf.DeltaAngle(to.x, aimYP.x);
                    s.aimErrPitch = to.y - aimYP.y;
                    s.aimHeadErr = Vector3.Angle(sc.AimDirection, sight.aimHead - eye);
                    s.aimTargetDist = dir.magnitude;
                }
                else s.aimErrYaw = s.aimErrPitch = s.aimHeadErr = s.aimTargetDist = float.NaN;
                ProbeWorld(tr, sc, c, eye, ref s);
            }
            else s.aimErrYaw = s.aimErrPitch = s.aimHeadErr = s.aimTargetDist = float.NaN;

            tr.accRawLook = tr.accRecoil = tr.accPattern = tr.accKick = tr.accFlinch = tr.accMouse = Vector2.zero;
            tr.accFire = false;
            tr.accInput = 0;
        }

        /// <summary>For the Summary: how a living soldier stood in this sample.</summary>
        private static void CountStance(ActorTracker tr, SoldierController sc)
        {
            tr.sampleCount++;
            if (sc.IsCrouching) tr.crouchSamples++;
            if (sc.IsAiming) tr.adsSamples++;
            if (sc.IsSprinting) tr.sprintSamples++;
            float mx = sc.LastMoveInput.x;
            if (Mathf.Abs(mx) <= 0.35f) return;
            float sign = Mathf.Sign(mx);
            if (tr.strafeSignPrev != 0f && sign != tr.strafeSignPrev) tr.strafeFlips++;
            tr.strafeSignPrev = sign;
        }

        /// <summary>One soldier looks for one enemy: a clear line to the chest and to the head, and what follows from it.</summary>
        private static void Look(in View v, Combatant other, Vector3 chest, Vector3 head, int bit, ref Sight s)
        {
            Vector3 to = chest - v.origin;
            float d = to.magnitude;
            if (d < s.dAny) { s.dAny = d; s.any = other; }
            if (d >= SightRange) return;
            bool chestClear = !Physics.Linecast(v.origin, chest, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
            bool headClear = !Physics.Linecast(v.origin, head, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
            if (!chestClear && !headClear) return;

            if (bit >= 0 && bit < 31)
            {
                if (chestClear) s.chestMask |= 1 << bit;
                if (headClear) s.headMask |= 1 << bit;
                if ((chestClear && OnScreen(v, to)) || (headClear && OnScreen(v, head - v.origin))) s.screenMask |= 1 << bit;
            }
            float off = Vector3.Angle(v.aim, to);
            if (off < s.aimAngle) { s.aimAngle = off; s.aim = other; s.aimChest = chest; s.aimHead = head; }

            if (d >= LegacySightRange) return;
            if (d < s.dLos) { s.dLos = d; s.los = other; }
            Vector2 at = LR2Math.DirectionToYawPitch(to);
            if (Mathf.Abs(Mathf.DeltaAngle(v.yaw, at.x)) > v.halfHoriz || Mathf.Abs(at.y - v.pitch) > v.halfVert) return;
            s.visible++;
            if (v.byAngle)
            {
                // on the range every target is about as far away, so the one nearest to the middle of the view counts
                float ang = Vector3.Angle(v.look, to);
                if (ang < s.angFov) { s.angFov = ang; s.dFov = d; s.inFov = other; }
            }
            else if (d < s.dFov) { s.dFov = d; s.inFov = other; }
        }

        private static bool OnScreen(in View v, Vector3 to)
        {
            Vector3 p = v.toView * to;
            return p.z > 0.01f && Mathf.Abs(p.x) <= p.z * v.tanHoriz && Mathf.Abs(p.y) <= p.z * v.tanVert;
        }

        /// <summary>What the aim line meets, and how much room there is to the left and right.</summary>
        private void ProbeWorld(ActorTracker tr, SoldierController sc, Combatant c, Vector3 eye, ref TickSample s)
        {
            int mask = LR2Layers.EnvironmentMask | (1 << LR2Layers.Hitbox);
            int n = Physics.RaycastNonAlloc(eye, sc.AimDirection, _rayHits, SightRange, mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Collider first = null;
            for (int i = 0; i < n; i++)
            {
                var col = _rayHits[i].collider;
                if (col == null || _rayHits[i].distance >= best || col.transform.root == c.transform) continue;
                best = _rayHits[i].distance;
                first = col;
            }
            if (first != null)
            {
                if (best <= CrosshairRange) s.rayDist = best;
                var box = first.gameObject.layer == LR2Layers.Hitbox ? first.GetComponent<Hitbox>() : null;
                var met = box != null ? box.Combatant : _drones.Count > 0 ? first.GetComponentInParent<Combatant>() : null;
                if (met != null && met.IsAlive)
                {
                    s.crossTargetId = TargetIdOf(met);
                    s.crossZone = box != null ? (int)box.Zone : (int)HitZone.Generic;
                }
            }
            Vector3 chest = c.Position + Vector3.up * 1.15f, right = sc.transform.right;
            if (Physics.Raycast(chest, -right, out var left, 15f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) s.wallLeft = left.distance;
            if (Physics.Raycast(chest, right, out var side, 15f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) s.wallRight = side.distance;
        }

        private void NoteTarget(ActorTracker tr, Combatant c, Combatant nearest, bool inView, float dist, float errTotal, float yaw, float pitch)
        {
            if (inView)
            {
                if (!tr.prevTargetVis || tr.prevTarget != nearest)
                {
                    tr.targetAcquiredAt = Time.timeAsDouble;
                    tr.loggedFirstShotForAcquire = false;
                    AddEvent("TARGET_ACQUIRED", tr.id, TargetIdOf(nearest), c.Position, yaw, pitch, dist, errTotal, 0f, HitZone.UpperTorso, "", "");
                }
                tr.prevTarget = nearest;
            }
            if (nearest != null) tr.prevTargetDist = dist;
            tr.prevTargetVis = inView;
        }

        private void NoteTransitions(ActorTracker tr, SoldierController sc, Combatant c, bool alive, string weapon, int ammo,
            SoldierMoveState move, bool grounded, Vector3 vel, float yaw, float pitch)
        {
            if (alive && sc.IsSwitchingWeapon && !tr.prevSwitching) AddSoldierEvent("WEAPON_SWITCH_START", tr, c, yaw, pitch, weapon, "");
            tr.prevSwitching = sc.IsSwitchingWeapon;
            if (alive && weapon.Length > 0)
            {
                if (tr.prevWeapon.Length > 0 && weapon != tr.prevWeapon)
                {
                    CloseShot(tr, PostEnd.Switch);
                    AddSoldierEvent("WEAPON_SWITCH", tr, c, yaw, pitch, weapon, tr.prevWeapon);
                }
                tr.prevWeapon = weapon;
            }
            if (sc.IsAiming != tr.prevAim) { AddSoldierEvent(sc.IsAiming ? "ADS_IN" : "ADS_OUT", tr, c, yaw, pitch, "", ""); tr.prevAim = sc.IsAiming; }
            if (sc.IsCrouching != tr.prevCrouch) { AddSoldierEvent(sc.IsCrouching ? "CROUCH_IN" : "CROUCH_OUT", tr, c, yaw, pitch, "", ""); tr.prevCrouch = sc.IsCrouching; }
            if (sc.IsSprinting != tr.prevSprint) { AddSoldierEvent(sc.IsSprinting ? "SPRINT_IN" : "SPRINT_OUT", tr, c, yaw, pitch, "", ""); tr.prevSprint = sc.IsSprinting; }
            if (alive && tr.prevGrounded && !grounded && vel.y > 2.2f) AddSoldierEvent("JUMP", tr, c, yaw, pitch, weapon, "");
            tr.prevGrounded = grounded;
            if (alive && move != tr.prevMove)
            {
                if (move == SoldierMoveState.Sliding) AddSoldierEvent("SLIDE_IN", tr, c, yaw, pitch, weapon, "");
                else if (move == SoldierMoveState.Mantling) AddSoldierEvent("MANTLE", tr, c, yaw, pitch, weapon, "");
                else if (move == SoldierMoveState.Rolling) AddSoldierEvent("ROLL", tr, c, yaw, pitch, weapon, "");
            }
            tr.prevMove = move;
            bool inspect = alive && (sc.IsEditingAttachments || sc.IsIntroInspecting);
            if (inspect != tr.prevInspect) { AddSoldierEvent(inspect ? "INSPECT_IN" : "INSPECT_OUT", tr, c, yaw, pitch, weapon, ""); tr.prevInspect = inspect; }

            if (sc.IsReloading && !tr.prevReload)
            {
                CloseShot(tr, PostEnd.Reload);
                tr.reloadStartAmmo = ammo;
                AddSoldierEvent("RELOAD_START", tr, c, yaw, pitch, weapon, ammo.ToString(CultureInfo.InvariantCulture));
            }
            else if (!sc.IsReloading && tr.prevReload && alive)
            {
                bool done = ammo > tr.reloadStartAmmo;
                if (done) tr.reloads++;
                AddSoldierEvent(done ? "RELOAD_END" : "RELOAD_CANCEL", tr, c, yaw, pitch, weapon, ammo.ToString(CultureInfo.InvariantCulture));
            }
            tr.prevReload = sc.IsReloading;
        }

        // ------------------------------------------------------------------ flicks
        private void UpdateFlickDetector(ActorTracker tr, double matchTime, float dt, float yaw, float pitch, float velYaw, float velPitch, float errTotal, bool vis, Combatant nearest)
        {
            float vel = Mathf.Sqrt(velYaw * velYaw + velPitch * velPitch);
            float step = vel * dt;
            if (!tr.inFlick)
            {
                if (vel < 95f) return;
                tr.inFlick = true;
                tr.flickStartT = tr.flickTimeAtPeak = tr.flickLastFastT = matchTime;
                tr.flickStartYaw = tr.flickLastFastYaw = yaw;
                tr.flickStartPitch = tr.flickLastFastPitch = pitch;
                tr.flickPeakAngVel = vel;
                tr.flickPathDeg = step;
                tr.flickIsCombat = vis && nearest != null;
                tr.flickReactLat = tr.flickIsCombat && tr.targetAcquiredAt > 0 ? Mathf.Clamp((float)(Time.timeAsDouble - tr.targetAcquiredAt), 0f, 3f) : 0f;
                tr.flickMaxBeyondGoal = tr.flickLowVelTimer = 0f;
                tr.flickLastFastErr = errTotal;
                Vector2 goal = nearest != null ? LR2Math.DirectionToYawPitch(nearest.ChestPosition - tr.soldier.AimOrigin) : new Vector2(yaw, pitch);
                tr.flickGoalYaw = goal.x;
                tr.flickGoalPitch = goal.y;
                return;
            }
            tr.flickPathDeg += step;
            if (vel > tr.flickPeakAngVel) { tr.flickPeakAngVel = vel; tr.flickTimeAtPeak = matchTime; }
            if (vel >= 35f)
            {
                tr.flickLowVelTimer = 0f;
                tr.flickLastFastT = matchTime;
                tr.flickLastFastYaw = yaw;
                tr.flickLastFastPitch = pitch;
                tr.flickLastFastErr = errTotal;
            }
            else tr.flickLowVelTimer += dt;
            if (tr.flickIsCombat && nearest != null)
            {
                float goal = Turn(tr.flickStartYaw, tr.flickStartPitch, tr.flickGoalYaw, tr.flickGoalPitch);
                float now = Turn(tr.flickStartYaw, tr.flickStartPitch, yaw, pitch);
                if (now > goal) tr.flickMaxBeyondGoal = Mathf.Max(tr.flickMaxBeyondGoal, now - goal);
            }
            if (tr.flickLowVelTimer >= FlickLowVelDwellSec) EndFlick(tr, tr.flickLastFastT, tr.flickLastFastYaw, tr.flickLastFastPitch, tr.flickLastFastErr);
            else if (matchTime - tr.flickStartT > 0.75) EndFlick(tr, matchTime, yaw, pitch, errTotal);
        }

        private static float Turn(float yaw0, float pitch0, float yaw1, float pitch1)
        {
            float y = Mathf.DeltaAngle(yaw0, yaw1), p = pitch1 - pitch0;
            return Mathf.Sqrt(y * y + p * p);
        }

        private void EndFlick(ActorTracker tr, double endT, float endYaw, float endPitch, float endErr)
        {
            tr.inFlick = false;
            float elapsed = (float)Math.Max(0.001, endT - tr.flickStartT);
            float net = Turn(tr.flickStartYaw, tr.flickStartPitch, endYaw, endPitch);
            if (elapsed < 0.04f || net < 5.5f) return;
            tr.flickDurSum += elapsed;
            tr.flickCount++;
            ref var f = ref _rows.flicks.Add();
            f.actor = tr.index;
            f.startT = tr.flickStartT;
            f.endT = endT;
            f.startAngDeg = net;
            f.peakAngVel = tr.flickPeakAngVel;
            f.timeToPeakFrac = Mathf.Clamp01((float)(tr.flickTimeAtPeak - tr.flickStartT) / Mathf.Max(0.01f, elapsed));
            f.pathLenDeg = tr.flickPathDeg;
            f.straightnessRatio = tr.flickPathDeg > 0.01f ? Mathf.Clamp01(net / tr.flickPathDeg) : 1f;
            f.overshootDeg = tr.flickMaxBeyondGoal;
            f.finalErrDeg = endErr;
            f.reactionLatencyS = tr.flickReactLat;
            f.isCombat = tr.flickIsCombat;
        }

        // ------------------------------------------------------------------ what happens
        private int EnsureDroneTargetId(Combatant drone)
        {
            if (drone == null) return 0;
            if (_droneTargetIds.TryGetValue(drone, out int existing)) return existing;
            int id = _nextDroneTargetId++;
            _droneTargetIds[drone] = id;
            _droneSpawnTimes[id] = Math.Max(0, MatchNow);
            return id;
        }

        private int TargetIdOf(Combatant c)
        {
            if (c == null) return 0;
            if (_net != null) return c.NetId;
            if (_trackers.TryGetValue(c, out var tr)) return tr.id;
            return _droneTargetIds.TryGetValue(c, out int did) ? did : 0;
        }

        private void OnShotFired(ShotEvent e)
        {
            if (!Recording || e.shooter == null || !_trackers.TryGetValue(e.shooter, out var tr) || tr.soldier == null) return;
            if (_net != null && FiredElsewhere(tr)) { LogShotOnly(tr, e); return; }
            var sc = tr.soldier;
            double now = Time.timeAsDouble;
            float yaw = sc.Yaw, pitch = sc.Pitch;
            tr.shots++;
            if (tr.prevTargetVis && !tr.loggedFirstShotForAcquire && tr.targetAcquiredAt > 0)
            {
                tr.loggedFirstShotForAcquire = true;
                float react = (float)(now - tr.targetAcquiredAt);
                if (react >= 0.04f && react <= 2.5f) { tr.reactSum += react; tr.reactCount++; }
                float at = tr.prevTarget != null ? Vector3.Distance(sc.AimOrigin, tr.prevTarget.ChestPosition) : tr.prevTargetDist;
                AddEvent("FIRST_SHOT_ON_TARGET", tr.id, TargetIdOf(tr.prevTarget), e.origin, yaw, pitch, at, react, 0f, HitZone.UpperTorso, e.weaponName, "");
            }

            // the look of this frame came before the round left: it still answers the round before
            AccumulateAfterShot(tr);
            CloseShot(tr, PostEnd.NextShot);
            float sincePrev = tr.lastShotTime > 0 ? (float)(now - tr.lastShotTime) : float.NaN;
            if (!(sincePrev <= BurstGapSeconds))
            {
                tr.burstId++;
                tr.burstShotIdx = 1;
                tr.burstStartTime = now;
                tr.preKickPitch = tr.preRawPitch = tr.preYawWeave = 0f;
            }
            else tr.burstShotIdx++;
            tr.lastShotTime = now;

            var gun = sc.ActiveFirearm;
            tr.ReadOptic(gun, _texts);
            Vector2 aim = LR2Math.DirectionToYawPitch(sc.AimDirection);
            Vector2 round = e.roundDirection.sqrMagnitude > 0.5f ? LR2Math.DirectionToYawPitch(e.roundDirection) : aim;
            bool target = tr.prevTarget != null && tr.prevTarget.IsAlive;
            float errYaw = 0f, errPitch = 0f, aimErrYaw = float.NaN, aimErrPitch = float.NaN;
            float dist = e.hasEndPoint ? Vector3.Distance(e.origin, e.endPoint) : tr.prevTargetDist;
            if (target)
            {
                Vector3 dir = tr.prevTarget.ChestPosition - sc.AimOrigin;
                Vector2 to = LR2Math.DirectionToYawPitch(dir);
                errYaw = Mathf.DeltaAngle(to.x, yaw);
                errPitch = to.y - pitch;
                aimErrYaw = Mathf.DeltaAngle(to.x, aim.x);
                aimErrPitch = to.y - aim.y;
                dist = dir.magnitude;
            }
            float rpm = gun != null ? gun.Rpm : 600f;
            bool semi = gun != null && gun.FireMode == FireMode.Semi;
            tr.postWindow = semi ? 0.13f : Mathf.Clamp(60f / Mathf.Max(1f, rpm) * 1.15f, 0.09f, 0.13f);
            tr.lastPostFrame = Time.frameCount;   // the window begins with the next frame, the first one the kick can move
            bool hit = tr.hitFrame == Time.frameCount;
            var feel = gun != null ? gun.LastShotFeel : ShotFeel.Plain;
            tr.pending = new RecoilShotRecord
            {
                actor = tr.index,
                burstId = tr.burstId,
                shotIdx = tr.burstShotIdx,
                weapon = e.weaponName ?? "",
                optic = gun != null ? (gun.ActiveScope != null ? gun.ActiveScope.name : "Iron") : "",
                isAds = e.aiming,
                suppressed = e.suppressed,
                pointAiming = gun != null && gun.IsPointAiming,
                dtSinceBurstStart = (float)(now - tr.burstStartTime),
                preKickPitch = tr.preKickPitch,
                preRawPitch = tr.preRawPitch,
                preYawWeave = tr.preYawWeave,
                errYaw = errYaw,
                errPitch = errPitch,
                matchTime = MatchNow,
                distM = dist,
                dtSincePrevShot = sincePrev,
                fireMode = gun != null ? (int)gun.FireMode : 0,
                sightOffYaw = Mathf.DeltaAngle(yaw, aim.x),
                sightOffPitch = aim.y - pitch,
                targetId = TargetIdOf(tr.prevTarget),
                targetVisible = tr.prevTargetVis,
                hit = hit,
                hitTargetId = hit ? tr.hitTargetId : 0,
                hitZone = hit ? tr.hitZone : HitZone.Generic,
                hitDamage = hit ? tr.hitDamage : 0f,
                hitKill = hit && tr.hitKill,
                hitThroughCover = hit && tr.hitThroughCover,
                spread = e.spreadDeg,
                aimErrYaw = aimErrYaw,
                aimErrPitch = aimErrPitch,
                aimYaw = aim.x,
                aimPitch = aim.y,
                roundYaw = round.x,
                roundPitch = round.y,
                pellets = Mathf.Max(1, e.pellets),
                sprayIdx = gun != null ? gun.SprayIndex - 1 : 0,
                ammoAfter = gun != null ? gun.AmmoInMagazine : 0,
                patternPitch = gun != null ? gun.PatternVerticalPerShot.x : 0f,
                patternYaw = gun != null ? gun.PatternHorizontalPerShot.x : 0f,
                punch = gun != null ? gun.ShotPunch : 0f,
                feelStrength = feel.strength,
                feelLean = feel.lean,
                feelSettle = feel.settle
            };
            tr.hasPendingRecoil = true;
            tr.preKickPitch = tr.preRawPitch = tr.preYawWeave = 0f;

            var extra = Scratch();
            extra.Append(e.suppressed ? "supp" : "loud");
            if (e.hasEndPoint)
                extra.Append(";end=").Append(Num(e.endPoint.x, "0.00")).Append(';').Append(Num(e.endPoint.y, "0.00")).Append(';').Append(Num(e.endPoint.z, "0.00"));
            extra.Append(tr.prevTargetVis ? ";tv=1" : ";tv=0");
            if (hit) extra.Append(";hit=").Append(tr.hitTargetId);
            AddEvent("SHOT", tr.id, TargetIdOf(tr.prevTarget), e.origin, yaw, pitch, dist, Mathf.Sqrt(errYaw * errYaw + errPitch * errPitch), 0f,
                HitZone.UpperTorso, e.weaponName, extra.ToString());
            tr.hitFrame = -1;
        }

        private void OnHit(HitEvent e)
        {
            // a client also shows hits that the server has not confirmed; its word comes through NetHit
            if (!_netClient) LogHit(e, e.victim != null && e.victim.Health != null ? e.victim.Health.Current : 0f);
        }

        /// <param name="left">The victim's health after it.</param>
        private void LogHit(in HitEvent e, float left)
        {
            if (!Recording || e.victim == null) return;
            bool own = e.attacker == null || e.attacker == e.victim;
            float dist = own ? 0f : _netClient ? e.distance : Vector3.Distance(e.attacker.Position, e.victim.Position);
            if (e.victim.Team == TeamId.Hostile) EnsureDroneTargetId(e.victim);
            string gunName = e.weaponName ?? "";
            if (!own && _trackers.TryGetValue(e.attacker, out var tr))
            {
                float yaw = tr.soldier != null ? tr.soldier.Yaw : 0f, pitch = tr.soldier != null ? tr.soldier.Pitch : 0f;
                if (e.blockedBySpawnShield)
                {
                    // The shot reached a freshly spawned enemy but the spawn shield took it: no damage, so it is not a HIT and the
                    // victim took nothing. A row of its own, so shots that were on target can still be counted.
                    AddEvent("SHIELD_BLOCK", tr.id, TargetIdOf(e.victim), e.point, yaw, pitch, dist, 0f, 0f, e.zone, tr.prevWeapon, "spawn_shield");
                    return;
                }
                bool blast = e.type == DamageType.Explosion;
                bool frag = blast && (gunName.Length > 0 ? gunName == "Frag" : Time.timeAsDouble - tr.lastGrenadeThrowAt < 6);
                tr.damageDealt += Mathf.Max(0f, e.damage);
                if (e.type == DamageType.Bullet)
                {
                    tr.hits++;
                    if (e.zone == HitZone.Head) tr.headshots++;
                }
                if (e.type == DamageType.Bullet && !_netClient) // on a client the round left a while ago
                {
                    if (tr.hitFrame != Time.frameCount) { tr.hitFrame = Time.frameCount; tr.hitDamage = 0f; tr.hitKill = tr.hitThroughCover = false; }
                    tr.hitTargetId = TargetIdOf(e.victim);
                    tr.hitZone = e.zone;
                    tr.hitDamage += e.damage;
                    tr.hitKill |= e.killed;
                    tr.hitThroughCover |= e.penetrated;
                }
                float err = _netClient || tr.remote ? float.NaN      // the round was aimed earlier, or on another PC
                    : tr.soldier != null ? Vector3.Angle(tr.soldier.AimDirection, e.victim.ChestPosition - tr.soldier.AimOrigin) : 0f;
                var extra = Scratch();
                // the words older tools look for come first
                if (e.armorBroken) extra.Append("armor_break");
                if (e.killed) extra.Append(extra.Length > 0 ? ";lethal" : "lethal");
                if (blast) extra.Append(extra.Length > 0 ? ";blast" : "blast");
                if (e.armorDamage > 0f) extra.Append(";armor=1");
                if (e.armorBroken) extra.Append(";break=1");
                extra.Append(";arm=").Append(Num(e.armorDamage, "0.0")).Append(e.penetrated ? ";pen=1" : ";pen=0").Append(";type=").Append(e.type).Append(";gun=").Append(gunName);
                AddEvent("HIT", tr.id, TargetIdOf(e.victim), e.point, yaw, pitch, dist, err, e.damage, e.zone,
                    frag ? "FragGrenade" : blast ? "Explosion" : tr.prevWeapon, extra.ToString());
            }
            if (e.blockedBySpawnShield || !_trackers.TryGetValue(e.victim, out var hurt)) return;
            if (!own) hurt.damageTaken += Mathf.Max(0f, e.damage);     // Summary counts what others did, as it always has
            float vy = hurt.soldier != null ? hurt.soldier.Yaw : 0f, vp = hurt.soldier != null ? hurt.soldier.Pitch : 0f;
            float rel = 0f;
            if (!own)
            {
                rel = Mathf.DeltaAngle(vy, LR2Math.DirectionToYawPitch(e.attacker.Position - e.victim.Position).x);
                hurt.lastIncomingHitTime = Time.timeAsDouble;
                hurt.lastIncomingHitRelYaw = rel;
            }
            AddEvent("DAMAGE_TAKEN", hurt.id, TargetIdOf(e.attacker), e.victim.Position, vy, vp, dist, rel, e.damage, e.zone, "",
                Num(Mathf.Max(0f, left), "0") + ";arm=" + Num(e.armorDamage, "0.0") + ";type=" + e.type + ";gun=" + gunName);
        }

        private void OnKilled(KillEvent e)
        {
            if (!Recording) return;
            if (e.victim != null && e.victim.Team == TeamId.Hostile) EnsureDroneTargetId(e.victim);
            int aid = TargetIdOf(e.killer), vid = TargetIdOf(e.victim);
            float yaw = 0f, pitch = 0f;
            if (e.killer != null && _trackers.TryGetValue(e.killer, out var tr) && tr.soldier != null) { yaw = tr.soldier.Yaw; pitch = tr.soldier.Pitch; }
            string extra = e.headshot ? "hs" : "";
            if (e.victim != null && e.victim.Team == TeamId.Hostile && _droneSpawnTimes.TryGetValue(vid, out double born))
            {
                extra = "drone;life=" + Num((float)Math.Max(0, MatchNow - born), "0.000");
                _droneSpawnTimes.Remove(vid);
            }
            extra += (e.wallbang ? ";wb=1" : ";wb=0") + ";type=" + e.type;
            var zone = e.headshot ? HitZone.Head : HitZone.UpperTorso;
            AddEvent("KILL", aid, vid, e.victimPosition, yaw, pitch, e.distance, 0f, 0f, zone, e.weaponName, extra);
            if (vid > 0) AddEvent("DEATH", vid, aid, e.victimPosition, yaw, pitch, e.distance, 0f, 0f, zone, e.weaponName, extra);
        }

        private void OnGrenadeThrown(GrenadeThrownEvent e)
        {
            if (!Recording || e.thrower == null || !_trackers.TryGetValue(e.thrower, out var tr)) return;
            tr.lastGrenadeThrowAt = Time.timeAsDouble;
            AddEvent("GRENADE_THROW", tr.id, 0, e.origin, e.yaw, e.pitch, 0f, 0f, 0f, HitZone.UpperTorso, "FragGrenade",
                string.Format(CultureInfo.InvariantCulture, "left={0};spd={1:0.0};vel={2:0.000};{3:0.000};{4:0.000}",
                    e.grenadesRemaining, e.velocity.magnitude, e.velocity.x, e.velocity.y, e.velocity.z));
        }

        /// <summary>Explosions of everybody (12-11, full match recreation), and the steps and reloads the player could hear.</summary>
        private void OnNoise(NoiseEvent e)
        {
            if (!Recording || e.type == NoiseType.Gunshot) return;
            ActorTracker tr = null;
            if (e.source != null) _trackers.TryGetValue(e.source, out tr);
            int id = tr != null ? tr.id : TargetIdOf(e.source);
            if (e.type == NoiseType.Explosion)
            {
                bool frag = e.tag != null ? e.tag == "frag" : tr != null && Time.timeAsDouble - tr.lastGrenadeThrowAt < 6;
                AddEvent(frag ? "GRENADE_EXPLODE" : "EXPLOSION", id, 0, e.position, 0f, 0f, e.radius, 0f, 0f, HitZone.UpperTorso,
                    frag ? "FragGrenade" : "Explosion", "src=" + (e.tag ?? "unknown"));
                return;
            }
            if (e.type == NoiseType.Impact && e.tag == null) return;   // every round has its end point in its SHOT row
            // whoever may turn round because of it: the person (friend or foe made it), and every enemy of its source
            int person = 0, nearest = 0;
            float best = float.MaxValue;
            string ears = "";
            for (int i = 0; i < _trackerList.Count; i++)
            {
                var other = _trackerList[i];
                var c = other.combatant;
                if (c == null || !c.IsAlive || c == e.source) continue;
                float d = (e.position - c.Position).sqrMagnitude;
                if (d > HeardStepRange * HeardStepRange) continue;
                if (other == _human) person = other.id;
                if (e.source != null && !c.IsHostileTo(e.source)) continue;
                ears += (ears.Length > 0 ? "/" : "ears=") + other.id.ToString(CultureInfo.InvariantCulture);
                if (d < best) { best = d; nearest = other.id; }
            }
            if (person == 0 && nearest == 0) return;
            AddEvent("NOISE", id, person != 0 ? person : nearest, e.position, 0f, 0f, e.radius, 0f, 0f, HitZone.Generic, e.type.ToString(),
                e.tag == null ? ears : ears.Length == 0 ? "tag=" + e.tag : "tag=" + e.tag + ";" + ears);
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (!Recording || e.listener == null || !_trackers.TryGetValue(e.listener, out var tr) || tr.soldier == null) return;
            float off = e.shooter != null ? Vector3.Angle(Quaternion.Euler(tr.soldier.Pitch, tr.soldier.Yaw, 0f) * Vector3.forward, e.shooter.ChestPosition - tr.soldier.AimOrigin) : 0f;
            AddEvent("NEAR_MISS", tr.id, TargetIdOf(e.shooter), e.closestPoint, tr.soldier.Yaw, tr.soldier.Pitch, e.distance, off, 0f, HitZone.Generic, "", "");
        }

        private void OnScore(ScoreEvent e)
        {
            if (!Recording || e.combatant == null) return;
            AddEvent("SCORE", TargetIdOf(e.combatant), 0, e.combatant.Position, 0f, 0f, 0f, 0f, e.points, HitZone.Generic, e.reason, "");
        }

        private void OnMedal(MedalEvent e)
        {
            if (!Recording) return;
            AddEvent("MEDAL", TargetIdOf(e.combatant), 0, e.combatant != null ? e.combatant.Position : Vector3.zero, 0f, 0f, 0f, 0f, e.points, HitZone.Generic, e.id, e.title);
        }

        private void OnDroneSpawned(DroneSpawnedEvent e)
        {
            if (!Recording || e.drone == null) return;
            AddEvent("DRONE_SPAWN", 0, EnsureDroneTargetId(e.drone), e.position, 0f, 0f, e.radiusMeters, 0f, e.maxHealth, HitZone.UpperTorso,
                e.isRangeTarget ? "aimlab" : "seeker", string.Format(CultureInfo.InvariantCulture, "r={0:0.000};hp={1:0}", e.radiusMeters, e.maxHealth));
        }

        private void OnAmmoResupplied(AmmoResupplyEvent e)
        {
            if (!Recording || e.actor == null || !_trackers.TryGetValue(e.actor, out var tr)) return;
            AddEvent(e.isGrenadeStation ? "GRENADE_RECHARGE" : "AMMO_RESUPPLY", tr.id, 0, e.position, YawOf(tr), PitchOf(tr), 0f, 0f, e.amount,
                HitZone.UpperTorso, e.isGrenadeStation ? "FragGrenade" : "", "amt=" + e.amount.ToString(CultureInfo.InvariantCulture));
        }

        private void OnAttachmentChanged(AttachmentChangedEvent e)
        {
            if (!Recording || e.actor == null || !_trackers.TryGetValue(e.actor, out var tr)) return;
            AddEvent(e.kind ?? "ATTACHMENT_CHANGED", tr.id, 0, e.actor.Position, YawOf(tr), PitchOf(tr), 0f, 0f, 0f, HitZone.UpperTorso, tr.prevWeapon, e.value);
        }

        private void OnWallDamaged(WallDamagedEvent e)
        {
            if (Recording) AddEvent(e.kind ?? "WALL_DAMAGED", 0, 0, e.position, 0f, 0f, e.size, 0f, 0f, HitZone.UpperTorso, e.wallName, "");
        }

        private void OnWorldLogged(WorldLogEvent e)
        {
            if (!Recording || string.IsNullOrEmpty(e.type)) return;
            float yaw = 0f, pitch = 0f;
            if (e.actor != null && _trackers.TryGetValue(e.actor, out var tr)) { yaw = YawOf(tr); pitch = PitchOf(tr); }
            AddEvent(e.type, TargetIdOf(e.actor), TargetIdOf(e.target), e.position, yaw, pitch, e.size, 0f, e.amount, HitZone.Generic, e.item, e.extra);
        }

        private void OnOrderCalled(Combatant leader, SquadCall call, string ackName)
        {
            if (!Recording || leader == null || !_trackers.TryGetValue(leader, out var tr)) return;
            if (_net != null && _net.Hidden) ackName = null; // only a bot answers, so its name has no place on a PC that must not know (the chat leaves it out as well)
            AddEvent("ORDER_CALLED", tr.id, 0, leader.Position, YawOf(tr), PitchOf(tr), 0f, 0f, 0f, HitZone.UpperTorso, SquadOrders.Label(call), ackName);
        }

        /// <summary>What changes slowly: the weather once a second, the zone of a flag match four times.</summary>
        private void PollWorld(double t)
        {
            if (t >= _nextWorldAt)
            {
                _nextWorldAt = Math.Floor(t) + 1;
                var w = WeatherSystem.Instance;
                if (w != null)
                    AddEvent("WORLD", 0, 0, Vector3.zero, 0f, 0f, 0f, 0f, 0f, HitZone.Generic, w.CurrentName, string.Format(CultureInfo.InvariantCulture,
                        "dark={0:0.000};gold={1:0.000};storm={2:0.000};rain={3:0.000};night={4:0.000};flash={5:0.000};weather={6}",
                        w.Darkness, w.Gold, w.StormDeep, w.EffectiveRain, WeatherSystem.Night, w.LightningFlash, w.CurrentName));
                _present.Sample();
            }
            var zone = FlagZoneController.Instance;
            if (zone == null || t < _nextZoneAt) return;
            _nextZoneAt = t + 0.25;
            AddEvent("ZONE", TargetIdOf(zone.LeadingCombatant), 0, zone.ActiveFlagPosition, 0f, 0f, zone.ActiveRadius, 0f, zone.Progress, HitZone.Generic,
                zone.ActiveSectorName, "state=" + zone.State);
        }

        // ------------------------------------------------------------------ masks
        private static int InputMask(in SoldierInput i)
        {
            int m = 0;
            if (i.fire) m |= 1;
            if (i.aim) m |= 1 << 1;
            if (i.sprint) m |= 1 << 2;
            if (i.jump) m |= 1 << 3;
            if (i.crouch) m |= 1 << 4;
            if (i.crouchHold) m |= 1 << 5;
            if (i.slide) m |= 1 << 6;
            if (i.prone) m |= 1 << 7;
            if (i.reload) m |= 1 << 8;
            if (i.grenade) m |= 1 << 9;
            if (i.fireMode) m |= 1 << 10;
            if (i.cycleScope) m |= 1 << 11;
            if (i.inspect) m |= 1 << 12;
            if (i.interact) m |= 1 << 13;
            if (i.nextWeapon) m |= 1 << 14;
            if (i.weaponSlot >= 0) m |= 1 << 15;
            if (i.attachmentSlot > 0) m |= 1 << 16;
            if (i.move.y > 0.25f) m |= 1 << 17;
            if (i.move.y < -0.25f) m |= 1 << 18;
            if (i.move.x < -0.25f) m |= 1 << 19;
            if (i.move.x > 0.25f) m |= 1 << 20;
            if (i.lean < -0.15f) m |= 1 << 21;
            if (i.lean > 0.15f) m |= 1 << 22;
            if (i.melee) m |= 1 << 23;
            return m;
        }

        private static int GunMask(SoldierController sc, LR2Firearm gun)
        {
            int m = 0;
            if (sc.IsReloading) m |= 1;
            if (sc.IsSwitchingWeapon) m |= 1 << 1;
            if (gun != null && gun.IsBusy && !gun.IsReloading) m |= 1 << 2;
            if (sc.IsSprintOutBlocked) m |= 1 << 3;
            if (sc.IsSprinting) m |= 1 << 4;
            if (sc.IsThrowingGrenade) m |= 1 << 5;
            if (sc.IsEditingAttachments) m |= 1 << 6;
            if (sc.IsIntroInspecting) m |= 1 << 7;
            if (gun != null && gun.AmmoInMagazine <= 0) m |= 1 << 8;
            if (gun != null && gun.CanFire) m |= 1 << 9;
            return m;
        }

        private static HUDController s_hud;
        private static GameMenuController s_menu;
        private static float s_nextUiLookup;

        private int UiMask(bool isHuman, SoldierController sc)
        {
            int m = sc.IsSprintOutBlocked ? 8 : 0;
            if (!isHuman) return m;
            if ((s_hud == null || s_menu == null) && Time.unscaledTime >= s_nextUiLookup)
            {
                s_nextUiLookup = Time.unscaledTime + 1f;
                if (s_hud == null) s_hud = FindAnyObjectByType<HUDController>();
                if (s_menu == null) s_menu = FindAnyObjectByType<GameMenuController>();
            }
            if (OrderWheel.IsOpen) m |= 1;
            if (s_hud != null && s_hud.IsFullMapOpen) m |= 2;
            if (_laserOn) m |= 4;
            if (s_menu != null)
            {
                if (s_menu.scoreboardPanel != null && s_menu.scoreboardPanel.alpha > 0.5f) m |= 16;
                if (s_menu.IsPaused || (s_menu.settingsPanel != null && s_menu.settingsPanel.alpha > 0.5f)) m |= 32;
            }
            if (TacticalChatSystem.IsTyping) m |= 64;
            if (sc.IsEditingAttachments) m |= 128;
            if (Cursor.lockState != CursorLockMode.Locked) m |= 256;
            if (!Application.isFocused) m |= 512;
            if (KillcamDirector.IsPlaying) m |= 1024;
            return m;
        }

        private static int VirtualKeyMask(BotController bot, SoldierController soldier)
        {
            Vector2 move = soldier.LastMoveInput;
            var state = soldier.Movement != null ? soldier.Movement.State : SoldierMoveState.Idle;
            int mask = 0;
            if (move.y > 0.25f) mask |= 1 << 0;
            if (move.x < -0.25f) mask |= 1 << 1;
            if (move.y < -0.25f) mask |= 1 << 2;
            if (move.x > 0.25f) mask |= 1 << 3;
            if (soldier.LastLeanInput < -0.15f) mask |= 1 << 4;
            if (soldier.LastLeanInput > 0.15f) mask |= 1 << 5;
            if (soldier.IsSprinting) mask |= 1 << 6;
            if (soldier.IsCrouching) mask |= 1 << 7;
            if (soldier.IsProning) mask |= 1 << 8;
            if (state == SoldierMoveState.InAir) mask |= 1 << 9;
            if (state == SoldierMoveState.Sliding) mask |= 1 << 10;
            if (soldier.IsReloading) mask |= 1 << 11;
            if (soldier.IsThrowingGrenade) mask |= 1 << 12;
            if (soldier.IsAiming) mask |= 1 << 13;
            if (soldier.LastFireInput) mask |= 1 << 14;
            if (bot != null && bot.LastInputSprint) mask |= 1 << 6;
            if (bot != null && bot.LastInputAim) mask |= 1 << 13;
            if (bot != null && bot.LastInputFire) mask |= 1 << 14;
            return mask;
        }

        private static float LastLlmRttFor(BotController bot)
        {
            for (int i = 0; i < LLMCommander.All.Count; i++)
            {
                var commander = LLMCommander.All[i];
                if (commander != null && commander.Controls(bot)) return commander.LastRttSeconds;
            }
            return 0f;
        }

        // ------------------------------------------------------------------ helpers
        private static readonly StringBuilder s_scratch = new StringBuilder(160);
        private static StringBuilder Scratch() { s_scratch.Length = 0; return s_scratch; }
        private static string Num(float v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
        private static float YawOf(ActorTracker tr) => tr.soldier != null ? tr.soldier.Yaw : 0f;
        private static float PitchOf(ActorTracker tr) => tr.soldier != null ? tr.soldier.Pitch : 0f;

        private void AddSoldierEvent(string type, ActorTracker tr, Combatant c, float yaw, float pitch, string weapon, string extra) =>
            AddEvent(type, tr.id, 0, c.Position, yaw, pitch, 0f, 0f, 0f, HitZone.UpperTorso, weapon, extra);

        /// <summary>Inside a physics step the game's clock shows the time of the step; every row of one frame carries the time of the frame.</summary>
        private void StampPhysicsEvents()
        {
            if (_physicsEvent < 0) return;
            for (int i = _physicsEvent; i < _rows.events.Count; i++)
            {
                ref var e = ref _rows.events.At(i);
                if (e.frame == Time.frameCount) e.matchTime = MatchNow;
            }
            _physicsEvent = -1;
        }

        private bool _warm;
        private int _physicsEvent = -1;     // the first row since the last frame that was added inside a physics step

        private void AddEvent(string type, int actor, int target, Vector3 pos, float yaw, float pitch, float dist, float err, float dmg, HitZone zone, string weapon, string extra)
        {
            if (_physicsEvent < 0 && Time.inFixedTimeStep) _physicsEvent = _rows.events.Count;
            ref var e = ref _rows.events.Add();
            e.matchTime = MatchNow;
            e.realTime = RealNow;
            e.frame = Time.frameCount;
            e.type = type;
            e.actorId = actor;
            e.targetId = target;
            e.pos = pos;
            e.yaw = yaw;
            e.pitch = pitch;
            e.distM = dist;
            e.errDeg = err;
            e.damage = dmg;
            e.zone = zone;
            e.weapon = weapon ?? "";
            e.extra = extra ?? "";
        }
    }
}
