using System.Collections.Generic;
using LR2.AI;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Game
{
    /// <summary>
    /// Runs a match: spawns the player + bots (+ seeker drones), countdown, scoring, medals, respawns with smart spawn
    /// selection, time/score limits, sudden death and the end screen state.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class MatchManager : MonoBehaviour
    {
        public static MatchManager Instance { get; private set; }

        [Header("Setup")]
        [SerializeField] private MatchSettings defaultSettings;
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private GameObject botPrefab;
        [SerializeField] private GameObject orbPrefab;
        internal GameObject OrbPrefab => orbPrefab;
        [Tooltip("Index = LR2Settings.BotDifficulty (Recruit, Regular, Hardened, Veteran).")]
        [SerializeField] private BotDifficulty[] difficulties;

        [Header("Scoring")]
        [SerializeField] private int killPoints = 100;
        [SerializeField] private int headshotBonus = 50;
        [SerializeField] private int assistPoints = 25;
        [SerializeField] private int dronePoints = 50;
        [SerializeField] private float assistWindow = 6f;
        [SerializeField] private float multiKillWindow = 4f;
        [SerializeField] private float longshotDistance = 30f;

        [Header("Flow")]
        [SerializeField] private float suddenDeathSeconds = 60f;
        private int _lastEndTick = -1;

        private static bool? s_hudScoreFix;
        private static bool HudScoreFixEnabled => s_hudScoreFix ??= !LR2RunFlags.HasFlag("-lr2NoHudScoreFix");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_hudScoreFix = null;
        }
        [SerializeField] private string[] botCallsigns =
        {
            "xX_NoScopeGrandma_Xx", "TaxFormTerror", "MomPulledThePlug", "WiFi_On_A_Potato",
            "CrouchSpammer99", "KneeSlapperKing", "ForgotToReload", "200PingWarrior",
            "TouchGrass_Later", "AimAssist_Enjoyer", "Campfire_CEO", "ControllerDisconnected",
            "BudgetActionHero", "LagSpike_Larry", "TacticalSnackBreak", "SentToLobby",
            "HipfireHero", "CheckMyKillcam", "FreeKD_Delivery", "SweatyPalms_TTV",
            "HDMI_Unplugged", "FriendlyFire_Enjoyer", "ProneInA_Bush", "OneMoreGameMom",
            "SkillIssue_Official", "MousepadRanOut", "AltTabTactician", "CheesyDustFingers",
            "LaggingOnPurpose", "MyCatWalkedOnWASD", "ReloadAfter1Bullet", "LootGoblin_77"
        };

        public MatchSettings Settings { get; private set; }
        public MatchState State { get; private set; } = MatchState.None;
        public float TimeRemaining { get; private set; }
        public float CountdownRemaining { get; private set; }
        public Combatant LocalPlayer { get; private set; }
        public IReadOnlyList<Combatant> Participants => _participants;
        public int ScoreLimit => Settings != null ? Settings.scoreLimit : 15;
        public bool IsTeamMode => NetRole != NetMatchRole.Off ? NetTeamMode
            : !IsAimLabMode && (SkirmishSetup.Active ? SkirmishSetup.IsTeamGame : Settings != null && Settings.IsTeamMode);

        // ------------------------------------------------------------------ B320: network matches
        /// <summary>Off: this PC runs the whole match (single player). Server: it runs the match for everyone. Client: it
        /// shows the match the server runs; nothing here spawns, scores, respawns or ends by itself.</summary>
        public enum NetMatchRole { Off, Server, Client }
        public static NetMatchRole NetRole;
        public static bool NetTeamMode;
        /// <summary>Called from Start in a network match, in place of the single-player spawner.</summary>
        public static System.Action<MatchManager> NetSpawnAll;
        /// <summary>Server: the countdown waits while this is true (players still loading the map).</summary>
        public static System.Func<bool> NetHoldCountdown;
        /// <summary>B320: a round of the two-PC Turing test ends when its time is up, tied or not.</summary>
        public static bool NetNoSuddenDeath;
        public static System.Action<Combatant, Vector3, float> NetRespawned;
        public static System.Action<Combatant, int, string> NetAwarded;
        public static System.Action<Combatant, string, string, int> NetMedalled;
        public static System.Action<MatchState> NetStateChanged;
        public static System.Action NetQuit, NetRestart;
        public GameObject PlayerPrefab => playerPrefab;
        public GameObject BotPrefab => botPrefab;

        /// <summary>A soldier of a network match. <paramref name="local"/>: this PC's own player (camera and controls).
        /// <paramref name="aiHere"/>: the bot AI runs on this PC (a server bot on the server).</summary>
        public Combatant SpawnNetParticipant(int netId, string displayName, TeamId team, bool local, bool aiHere, bool human,
            Vector3 position, float yaw, int difficulty, BotArchetype archetype, HumanBotSubtype subtype)
        {
            var prefab = local ? playerPrefab : botPrefab;
            if (prefab == null) return null;
            var c = SpawnAt(prefab, team, displayName, local, position, yaw, aiHere ? difficulty : -1, archetype, subtype);
            if (c == null) return null;
            c.NetId = netId;
            c.IsBot = !human;
            c.IsRemoteHuman = human && !local;
            c.gameObject.name = (local ? "Player_" : human ? "Remote_" : "Bot_") + displayName;
            var bot = c.GetComponent<BotController>();
            if (bot != null && !aiHere) bot.enabled = false;
            if (local) LocalPlayer = c;
            var s = c.GetComponent<SoldierController>();
            if (s != null) s.ControlsEnabled = State == MatchState.Playing;
            return c;
        }

        /// <summary>Hands this PC's own soldier to the bot AI (a bot that plays as a separate client, or a bot round of the
        /// two-PC Turing test). The same steps as the playtest robot.</summary>
        public BotController NetMakeAiPilot(Combatant c, int difficultyIndex, BotArchetype archetype, HumanBotSubtype subtype)
        {
            if (c == null) return null;
            var go = c.gameObject;
            var pis = go.GetComponent<PlayerInputSource>();
            if (pis != null) pis.enabled = false;
            var agent = go.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent == null)
            {
                agent = go.AddComponent<UnityEngine.AI.NavMeshAgent>();
                agent.radius = 0.35f; agent.height = 1.8f; agent.speed = 5f; agent.acceleration = 40f; agent.angularSpeed = 720f;
            }
            var bot = go.GetComponent<BotController>();
            if (bot == null) bot = go.AddComponent<BotController>();
            if (difficulties != null && difficulties.Length > 0)
            {
                bool isAdaptive = difficultyIndex == 5;
                int baseTier = isAdaptive ? 2 : Mathf.Clamp(difficultyIndex, 0, 4);
                bot.Difficulty = difficulties[Mathf.Clamp(baseTier, 0, difficulties.Length - 1)];
                bot.TierIndex = baseTier;
                bot.Archetype = archetype;
                bot.HumanSubtype = archetype == BotArchetype.HumanLike ? HumanBotSubtype.Research : subtype;
                bot.AdaptiveOverride = isAdaptive;
            }
            bot.enabled = true;
            c.IsAiPiloted = true;
            return bot;
        }

        /// <summary>Gives a piloted soldier back to the person at this PC.</summary>
        public void NetEndAiPilot(Combatant c)
        {
            if (c == null) return;
            var bot = c.GetComponent<BotController>();
            if (bot != null) bot.enabled = false;
            var agent = c.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            var pis = c.GetComponent<PlayerInputSource>();
            var sc = c.GetComponent<SoldierController>();
            if (pis != null) { pis.enabled = true; if (sc != null) sc.InputSource = pis; }
            c.IsAiPiloted = false;
        }

        public void NetRemoveParticipant(Combatant c)
        {
            if (c == null) return;
            _participants.Remove(c);
            _respawnAt.Remove(c);
            _damageLog.Remove(c);
            if (LocalPlayer == c) LocalPlayer = null;
            Destroy(c.gameObject);
        }

        /// <summary>A spawn place chosen by the same scoring as a respawn.</summary>
        public void NetPickSpawn(TeamId team, Combatant who, out Vector3 position, out float yaw)
        {
            var sp = PickSpawn(team, who);
            position = sp != null ? SpawnPoint.ClearPosition(sp.transform.position, who, sp.name) : Vector3.zero;
            yaw = sp != null ? sp.transform.eulerAngles.y : 0f;
            if (sp != null) sp.lastUsedTime = Time.time;
        }

        public void NetSetTeamScore(TeamId team, int score) { _teamScore[team] = score; if (team != TeamId.None) _teamsInPlay.Add(team); }
        public void NetSetRespawn(Combatant c, float seconds) { if (c != null) _respawnAt[c] = Time.time + seconds; }
        public void NetClearRespawn(Combatant c) { if (c != null) _respawnAt.Remove(c); }

        /// <summary>Client: the server's match state and clocks.</summary>
        public void NetApplyState(MatchState state, float countdown, float timeRemaining, float elapsed, bool suddenDeath)
        {
            if (suddenDeath && !IsSuddenDeath)
            {
                GameEvents.RaiseMedal(new MedalEvent { combatant = LocalPlayer, id = "sudden_death", title = "SUDDEN DEATH", points = 0 });
                if (HudScoreFixEnabled)
                {
                    var s = LR2CommonSounds.Instance;
                    if (s != null && s.matchStart != null && s.matchStart.IsValid) LR2QolAudio.Play2D(s.matchStart, 0.85f, 0.92f);
                }
            }
            IsSuddenDeath = suddenDeath;
            if (Mathf.Abs(CountdownRemaining - countdown) > 0.25f || state != MatchState.Countdown) CountdownRemaining = countdown;
            if (Mathf.Abs(TimeRemaining - timeRemaining) > 0.5f) TimeRemaining = timeRemaining;
            ElapsedPlayingSeconds = elapsed;
            if (state == State) return;
            if (state == MatchState.Playing) BeginPlaying();
            else if (state == MatchState.Ended) EndMatch();
            else SetState(state);
        }

        private void BeginPlaying()
        {
            CountdownRemaining = 0f;
            _lastEndTick = -1;
            if (_introInspectStarted)
            {
                // whatever is left of the pose is dropped when the match begins
                var sc = LocalPlayer != null ? LocalPlayer.GetComponent<SoldierController>() : null;
                if (sc != null) sc.StopIntroInspect(0.12f);
                _introInspectEnded = true;
            }
            SetControls(true);
            SetState(MatchState.Playing);
            var s = LR2CommonSounds.Instance;
            if (s != null) LR2Audio.Play2D(s.matchStart);
            var weather = LR2.World.WeatherSystem.Instance;
            if (!IsAimLabMode && NetRole == NetMatchRole.Off && weather != null && !weather.DryMap) weather.TriggerThunderRain(0.90f, 38f);
        }
        public bool IsAimLabMode => Settings != null && Settings.mode == GameModeType.AimLab;
        public static bool IsAimLabActive => Instance != null && Instance.IsAimLabMode;
        /// <summary>Bounded 3D target plane directly in front of the side-by-side AimLab firing booths.</summary>
        public static readonly Bounds AimLabTargetBounds = new Bounds(new Vector3(0f, 3.25f, 19.0f), new Vector3(18.5f, 3.6f, 2.2f));
        public static readonly Vector3 AimLabPlayerPos = new Vector3(-1.45f, 0.05f, -6.0f);
        public static readonly Vector3 AimLabBotPos = new Vector3(1.45f, 0.05f, -6.0f);
        public const string AimLabBestDronesKey = "LR2.AimLab.BestDrones";
        public const string AimLabBestDpmKey = "LR2.AimLab.BestDpm";
        public bool IsSuddenDeath { get; private set; }
        public Combatant WinnerCombatant { get; private set; }
        public TeamId WinnerTeam { get; private set; }
        public bool LocalPlayerWon { get; private set; }
        public bool IsDraw { get; private set; }
        public float ElapsedPlayingSeconds { get; private set; }
        public int AimLabPreviousBestDrones { get; private set; }
        public float AimLabPreviousBestDpm { get; private set; }
        public int AimLabPersonalBestDrones => PlayerPrefs.GetInt(AimLabBestDronesKey, 0);
        public float AimLabPersonalBestDpm => PlayerPrefs.GetFloat(AimLabBestDpmKey, 0f);
        public bool AimLabNewPersonalBest { get; private set; }

        public float GetAimLabDronesPerMinute(Combatant c)
        {
            if (c == null) return 0f;
            return c.stats.kills / (Mathf.Max(ElapsedPlayingSeconds, 1f) / 60f);
        }

        private readonly List<Combatant> _participants = new List<Combatant>();
        private readonly Dictionary<Combatant, float> _respawnAt = new Dictionary<Combatant, float>();
        private readonly Dictionary<Combatant, List<(Combatant attacker, float time)>> _damageLog = new Dictionary<Combatant, List<(Combatant, float)>>();
        private readonly Dictionary<Combatant, float> _lastKillTime = new Dictionary<Combatant, float>();
        private readonly Dictionary<Combatant, int> _multiKill = new Dictionary<Combatant, int>();
        private readonly Dictionary<Combatant, int> _deathStreak = new Dictionary<Combatant, int>();
        private readonly Dictionary<Combatant, Combatant> _lastKiller = new Dictionary<Combatant, Combatant>();
        private readonly Dictionary<TeamId, int> _teamScore = new Dictionary<TeamId, int>();
        private readonly HashSet<TeamId> _teamsInPlay = new HashSet<TeamId>();
        private readonly List<OrbDrone> _orbs = new List<OrbDrone>();
        private bool _firstBlood;
        private float _nextOrbSpawn;
        private float _lastTick = -1f;
        private int _nameIndex;
        private int _botsThisMatch = 1; // how many bots get names this match (friends only all-in when they all fit)
        private string[] _shuffledCallsigns;
        private bool _introInspectStarted;
        private bool _introInspectEnded;
        private float _introInspectSpeed = 1f;
        // B233 (12-15, user: "idle anim mismatched with 3..2 1 ... starts a bit late, breaks up"). The pose is 5 s of animation
        // (1.9 s up, 3.1 s back). It used to start at 3 s left and its return began 0.35 s before the match, so 2.7 s of it
        // played on into the match. Now the whole pose ends IntroFinishMargin before the match begins: it starts when 5 s are
        // left, or at once and faster when the countdown is shorter; a countdown too short for IntroMaxSpeed has no pose.
        private const float IntroFinishMargin = 0.08f;
        private const float IntroMaxSpeed = 1.75f;
        private bool ShouldPlayCountdownInspect()
        {
            // Review fix (12-14): the shared list also covers the QA bot, media captures and the other scripted runs.
            if (LR2RunFlags.IsAutomatedRun) return false;
            if (LocalPlayer == null || Settings == null || Settings.countdownSeconds < 1.2f) return false;
            if (ReplayStudio.IsActive || TuringTestRunner.IsSessionActive || LR2.World.TelemetryMatchReplayer.IsPlaying) return false;
            return true;
        }

        // ------------------------------------------------------------------ lifecycle
        private void Awake()
        {
            Instance = this;
            GameEvents.Killed += OnKilled;
            GameEvents.Hit += OnHit;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GameEvents.Killed -= OnKilled;
            GameEvents.Hit -= OnHit;
        }

        private void Start()
        {
            Settings = LR2Session.PendingSettings != null ? LR2Session.PendingSettings
                : LR2Session.ActiveSettings != null ? LR2Session.ActiveSettings : defaultSettings;
            if (Settings == null) Settings = ScriptableObject.CreateInstance<MatchSettings>();
            LR2Session.ActiveSettings = Settings;
            LR2Session.PendingSettings = null;
            LR2Settings.Apply();
            Time.timeScale = 1f;
            if (LR2.World.KillcamDirector.Instance == null)
                new GameObject("[LR2 Killcam]").AddComponent<LR2.World.KillcamDirector>();
            LR2.World.MapAmbientFx.Ensure();
            LR2.World.LR2GroundHaze.Ensure();
            LR2.World.LR2DustSim.Ensure();
            LR2.World.LR2Litter.Ensure();
            LR2.Audio.LR2Audio.Prewarm();
            LR2.World.SkyCloudMotion.Ensure();
            LR2.Weapons.LR2Grenade.WarmupAudio(); // first explosion no longer synthesizes its clips mid-match
            if (LR2Session.SpecialWeapons != SpecialWeaponMode.Off) LR2.Weapons.Special.LR2SpecialAudio.Warmup();
            LR2WeaponPickupManager.SetupForScene(this);
            // a replay (Turing trial or Replay Studio) must not record its puppets as a new telemetry log
            if (ReplayStudio.IsActive || LR2.World.LR2FilmStage.Active) { }     // neither a replay nor a directed film is a match
            else if (NetRole != NetMatchRole.Off)
                LR2.World.ExperimentTelemetryRecorder.EnsureForNetMatch();
            else if (!TuringTestRunner.IsSessionActive)
                LR2.World.ExperimentTelemetryRecorder.EnsureForMatch();
            else
                LR2.UI.TuringTestHUD.Ensure();

            _teamScore[TeamId.Alpha] = 0;
            _teamScore[TeamId.Bravo] = 0;
            _teamScore[TeamId.Charlie] = 0;
            _teamScore[TeamId.Delta] = 0;
            SpawnParticipants();
            SoftTier.Apply(this, difficulties);      // 12-23: easier Recruit and Regular in a match of one's own
            if (Settings.IsFlagMode && FlagZoneController.Instance == null)
                new GameObject("[LR2 FlagZone]").AddComponent<FlagZoneController>();
            TimeRemaining = Settings.timeLimitSeconds;
            CountdownRemaining = Settings.countdownSeconds;
            ElapsedPlayingSeconds = 0f;
            AimLabNewPersonalBest = false;
            _introInspectStarted = false;
            _introInspectEnded = false;
            _introInspectSpeed = 1f;
            SetControls(false);
            SetState(Settings.countdownSeconds > 0f ? MatchState.Countdown : MatchState.Playing);
            if (State == MatchState.Playing) SetControls(true);
            _nextOrbSpawn = IsAimLabMode ? Time.time + Settings.countdownSeconds : Time.time + Settings.countdownSeconds + Settings.orbSpawnInterval * 0.5f;
        }

        private void Update()
        {
            switch (State)
            {
                case MatchState.Countdown:
                    if (NetRole == NetMatchRole.Server && NetHoldCountdown != null && NetHoldCountdown()) break; // players still loading
                    CountdownRemaining -= Time.deltaTime;
                    if (!_introInspectStarted && !_introInspectEnded && ShouldPlayCountdownInspect())
                    {
                        float need = SoldierController.IntroInspectStartSeconds + SoldierController.IntroInspectEndSeconds;
                        float window = CountdownRemaining - IntroFinishMargin;
                        if (window < need / IntroMaxSpeed) _introInspectEnded = true; // too short to fit: no pose in this countdown
                        else if (window <= need)
                        {
                            var sc = LocalPlayer != null ? LocalPlayer.GetComponent<SoldierController>() : null;
                            float speed = Mathf.Clamp(need / window, 1f, IntroMaxSpeed);
                            if (sc != null && sc.IsInitialized && sc.SetIntroInspect(true, -1f, speed))
                            {
                                _introInspectStarted = true;
                                _introInspectSpeed = speed;
                            }
                        }
                    }
                    if (_introInspectStarted && !_introInspectEnded &&
                        CountdownRemaining <= SoldierController.IntroInspectEndSeconds / _introInspectSpeed + IntroFinishMargin)
                    {
                        var sc = LocalPlayer != null ? LocalPlayer.GetComponent<SoldierController>() : null;
                        if (sc != null) sc.SetIntroInspect(false, 0.25f);
                        _introInspectEnded = true;
                    }
                    int tick = Mathf.CeilToInt(CountdownRemaining);
                    if (tick != Mathf.CeilToInt(_lastTick) && tick > 0 && tick <= 3)
                    {
                        var s = LR2CommonSounds.Instance;
                        if (s != null) LR2Audio.Play2D(s.countdownTick);
                    }
                    _lastTick = CountdownRemaining;
                    if (CountdownRemaining <= 0f)
                    {
                        CountdownRemaining = 0f;
                        if (NetRole == NetMatchRole.Client) break; // the server says when the match begins
                        BeginPlaying();
                    }
                    break;

                case MatchState.Playing:
                    if (LR2.World.TelemetryMatchReplayer.IsHolding) break;     // a clip has not begun, nor has its time
                    ElapsedPlayingSeconds += Time.deltaTime;
                    TimeRemaining -= Time.deltaTime;
                    if (HudScoreFixEnabled && Settings != null && Settings.timeLimitSeconds > 15f && TimeRemaining > 0f && TimeRemaining <= 10f)
                    {
                        int sec = Mathf.CeilToInt(TimeRemaining);
                        if (sec != _lastEndTick)
                        {
                            _lastEndTick = sec;
                            var s = LR2CommonSounds.Instance;
                            if (s != null && s.countdownTick != null && s.countdownTick.IsValid)
                                LR2QolAudio.Play2D(s.countdownTick, sec <= 5 ? 0.72f : 0.38f, sec <= 5 ? Mathf.Lerp(1.12f, 1.00f, (sec - 1f) / 4f) : 0.94f);
                        }
                    }
                    if (NetRole == NetMatchRole.Client) { TimeRemaining = Mathf.Max(0f, TimeRemaining); break; } // the server runs the match
                    if (!LR2.World.TelemetryMatchReplayer.IsPlaying)
                    {
                        ProcessRespawns();
                        if (IsAimLabMode)
                        {
                            UpdateAimLabDrones();
                            KeepAimLabReserveAmmoFull();
                        }
                        else
                        {
                            UpdateOrbs();
                        }
                    }
                    if (TimeRemaining <= 0f) OnTimeUp();
                    break;
            }
        }

        // ------------------------------------------------------------------ spawning
        private void SpawnParticipants()
        {
            _shuffledCallsigns = null;
            _nameIndex = 0;
            if (playerPrefab == null || botPrefab == null)
            {
                Debug.LogError("[LR2] MatchManager is missing playerPrefab/botPrefab. Run LR2 > Build Everything.");
                CreateFallbackCamera();
                return;
            }

            if (NetRole != NetMatchRole.Off)
            {
                _botsThisMatch = 12;
                NetSpawnAll?.Invoke(this);
                if (LocalPlayer == null && Camera.main == null) CreateFallbackCamera();
                return;
            }

            if (ReplayStudio.IsActive && ReplayStudio.PendingSpec != null)
            {
                _botsThisMatch = ReplayStudio.PendingSpec.participantCount;
                LR2.World.TelemetryMatchReplayer.StartReplay(ReplayStudio.PendingSpec);
                return;
            }

            if (TuringTestRunner.IsSessionActive && TuringTestRunner.IsReplayTrial(TuringTestRunner.CurrentTrial))
            {
                _botsThisMatch = TuringTestRunner.CurrentTrial.participantCount;
                LR2.World.TelemetryMatchReplayer.StartReplay(TuringTestRunner.CurrentTrial);
                return;
            }

            if (IsAimLabMode)
            {
                SpawnAimLabParticipants();
                return;
            }

            if (SkirmishSetup.Active || SkirmishSetup.PlayerSpectates)
            {
                SkirmishSetup.Active = true;
                _botsThisMatch = SkirmishSetup.Bots.Count;
                SpawnSkirmish();
                return;
            }
            _botsThisMatch = Settings.mode == GameModeType.Duel ? 1 : Mathf.Max(1, Settings.enemyBots) + Mathf.Max(0, Settings.friendlyBots);

            BotTeamAlignment align = Settings.EffectiveBotTeamAlignment;
            bool team = align != BotTeamAlignment.FreeForAll && Settings.mode != GameModeType.Duel;
            TeamId playerTeam = team ? TeamId.Alpha : TeamId.None;
            LocalPlayer = Spawn(playerPrefab, playerTeam, LR2Settings.PlayerName, true);

            int enemies = Settings.mode == GameModeType.Duel ? 1 : Mathf.Max(1, Settings.enemyBots);
            if (align == BotTeamAlignment.FreeForAll)
            {
                for (int i = 0; i < enemies; i++) Spawn(botPrefab, TeamId.None, NextName(), false);
            }
            else if (align == BotTeamAlignment.AllBotsPlayerTeam)
            {
                int allies = Mathf.Max(1, Settings.friendlyBots + enemies);
                for (int i = 0; i < allies; i++)
                {
                    var bot = Spawn(botPrefab, TeamId.Alpha, NextName(), false);
                    var bc = bot != null ? bot.GetComponent<BotController>() : null;
                    if (bc != null && LocalPlayer != null) bc.SetSquadLeader(LocalPlayer);
                }
            }
            else if (align == BotTeamAlignment.BotsSameTeamVsPlayer)
            {
                for (int i = 0; i < enemies; i++) Spawn(botPrefab, TeamId.Bravo, NextName(), false);
            }
            else if (align == BotTeamAlignment.HalfAndHalf)
            {
                MatchSettings.SplitHalfAndHalf(enemies, out int halfAllies, out int halfEnemies);
                for (int i = 0; i < halfAllies; i++)
                {
                    var bot = Spawn(botPrefab, TeamId.Alpha, NextName(), false);
                    var bc = bot != null ? bot.GetComponent<BotController>() : null;
                    if (bc != null && LocalPlayer != null) bc.SetSquadLeader(LocalPlayer);
                }
                for (int i = 0; i < halfEnemies; i++) Spawn(botPrefab, TeamId.Bravo, NextName(), false);
            }
            else
            {
                int allies = Settings.IsFlagMode ? Mathf.Max(1, Settings.friendlyBots) : Settings.friendlyBots;
                for (int i = 0; i < allies; i++)
                {
                    var bot = Spawn(botPrefab, TeamId.Alpha, NextName(), false);
                    var bc = bot != null ? bot.GetComponent<BotController>() : null;
                    if (bc != null && LocalPlayer != null) bc.SetSquadLeader(LocalPlayer);
                }
                for (int i = 0; i < enemies; i++) Spawn(botPrefab, team ? TeamId.Bravo : TeamId.None, NextName(), false);
            }
        }

        private static readonly string[] DifficultyTags = { "REC", "REG", "HRD", "VET", "GOD", "ADP" };
        private static readonly string[] ArchetypeTags = { "RES", "DUMB", "LLM", "FIT" };

        private static string ResolveArchetypeTag(BotArchetype arch, HumanBotSubtype subtype, bool mixedOrSpectate)
        {
            if (arch == BotArchetype.HumanFitted)
                return subtype == HumanBotSubtype.ProAggressive ? "PRO" : "FIT";
            if (arch == BotArchetype.HumanLike)
                return mixedOrSpectate ? "RES" : "";
            int a = Mathf.Clamp((int)arch, 0, ArchetypeTags.Length - 1);
            return ArchetypeTags[a];
        }

        /// <summary>
        /// Skirmish &amp; Experiments lobby spawner: every slot has its own archetype, subtype, difficulty and team; AI vs AI spawns no
        /// player and hands the screen to <see cref="SpectatorCamera"/>. Blind Mode hides bot tags from the HUD/scoreboard.
        /// </summary>
        private void SpawnSkirmish()
        {
            bool teams = SkirmishSetup.IsTeamGame;
            bool mixed = false;
            for (int i = 1; i < SkirmishSetup.Bots.Count; i++)
                if (SkirmishSetup.Bots[i].difficulty != SkirmishSetup.Bots[0].difficulty ||
                    SkirmishSetup.Bots[i].ResolvedArchetype != SkirmishSetup.Bots[0].ResolvedArchetype ||
                    SkirmishSetup.Bots[i].humanSubtype != SkirmishSetup.Bots[0].humanSubtype) mixed = true;
            bool tag = !SkirmishSetup.BlindMode && (mixed || SkirmishSetup.PlayerSpectates);

            if (!SkirmishSetup.PlayerSpectates)
                LocalPlayer = Spawn(playerPrefab, teams ? TeamId.Alpha : TeamId.None, LR2Settings.PlayerName, true); // B116: you are always Alpha (blue)
            // Review G-F1 (Dec 10): blind Turing trials gave the source away. Replay actors are Subject_N and carry the logged
            // human's weapon and optic; live-bot trials showed random callsigns and the default MK18. Live trials now match both.
            var turingTrial = TuringTestRunner.IsSessionActive ? TuringTestRunner.CurrentTrial : null;
            bool turingBlind = TuringTestRunner.IsBlindActive;
            int subjectNo = 0;
            foreach (var slot in SkirmishSetup.Bots)
            {
                TeamId t = teams ? slot.team : TeamId.None;
                int d = Mathf.Clamp(slot.difficulty, 0, DifficultyTags.Length - 1);
                var arch = slot.ResolvedArchetype;
                string aTag = !SkirmishSetup.BlindMode ? ResolveArchetypeTag(arch, slot.humanSubtype, mixed || SkirmishSetup.PlayerSpectates) : "";
                string dTag = tag ? DifficultyTags[d] : "";
                string suffix = (!string.IsNullOrEmpty(aTag) && !string.IsNullOrEmpty(dTag)) ? $" [{aTag}·{dTag}]"
                              : !string.IsNullOrEmpty(aTag) ? $" [{aTag}]"
                              : !string.IsNullOrEmpty(dTag) ? $" [{dTag}]"
                              : "";
                string name = turingBlind ? $"Subject_{++subjectNo}" : NextName() + suffix;
                var bot = Spawn(botPrefab, t, name, false, d, arch, slot.humanSubtype);
                if (bot != null && turingTrial != null)
                {
                    var bsc = bot.GetComponent<SoldierController>();
                    if (bsc != null)
                    {
                        bsc.PrimaryWeaponOverride = turingTrial.weaponIndex; // read in Start, so setting it here is in time
                        bsc.PrimaryScopeOverride = turingTrial.scopeIndex;
                    }
                }
                var bc = bot != null ? bot.GetComponent<BotController>() : null;
                if (bc != null && LocalPlayer != null && t != TeamId.None && t == LocalPlayer.Team) bc.SetSquadLeader(LocalPlayer);
            }
            if (TuringTestRunner.IsSessionActive && TuringTestRunner.FocalSubject == null && _participants.Count > 0)
                TuringTestRunner.FocalSubject = _participants[0];
            if (SkirmishSetup.PlayerSpectates) SpectatorCamera.Ensure();
        }

        public Combatant SpawnReplayParticipant(string displayName, TeamId team, Vector3 pos, float yaw, int weaponChoice, int scopeChoice)
        {
            if (botPrefab == null) return null;
            if (team != TeamId.None) _teamsInPlay.Add(team);
            var go = Instantiate(botPrefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.name = "Replay_" + displayName;
            var sc = go.GetComponent<SoldierController>();
            if (sc != null)
            {
                sc.PrimaryWeaponOverride = weaponChoice;
                sc.PrimaryScopeOverride = scopeChoice;
                sc.ReplayPoseBypass = true;
            }
            var bot = go.GetComponent<BotController>();
            if (bot != null) bot.enabled = false;
            var c = go.GetComponent<Combatant>();
            if (c == null) return null;
            c.DisplayName = displayName;
            c.Team = team;
            c.IsLocalPlayer = false;
            c.IsBot = true;
            c.stats.Reset();
            _participants.Add(c);
            _deathStreak[c] = 0;
            return c;
        }

        /// <summary>
        /// AimLab stationary drone shootout: places the player and rival bot side-by-side facing +Z toward the same
        /// bounded target plane. Both share TeamId.Alpha (with IsTeamMode = false) so they cannot hurt or target each
        /// other while both shoot TeamId.Hostile target drones for individual kill score.
        /// </summary>
        private void SpawnAimLabParticipants()
        {
            bool spectate = SkirmishSetup.Active && SkirmishSetup.PlayerSpectates;
            int ruleDiff = Settings != null ? LR2Session.LoadModeRules(Settings).botDifficulty : -1;
            int rivalDiff = ruleDiff >= 0 ? ruleDiff : LR2Settings.BotDifficulty;
            BotArchetype rivalArch = BotArchetype.HumanFitted;
            HumanBotSubtype rivalSub = HumanBotSubtype.TokeyFit;
            if (SkirmishSetup.Active && SkirmishSetup.Bots.Count > 0)
            {
                rivalDiff = SkirmishSetup.Bots[0].difficulty;
                rivalArch = SkirmishSetup.Bots[0].ResolvedArchetype;
                rivalSub = SkirmishSetup.Bots[0].humanSubtype;
            }

            _botsThisMatch = spectate ? 2 : 1;
            if (!spectate)
            {
                LocalPlayer = SpawnAt(playerPrefab, TeamId.Alpha, LR2Settings.PlayerName, true, AimLabPlayerPos, 0f);
            }
            else
            {
                int leftDiff = SkirmishSetup.Bots.Count > 1 ? SkirmishSetup.Bots[1].difficulty : rivalDiff;
                BotArchetype leftArch = SkirmishSetup.Bots.Count > 1 ? SkirmishSetup.Bots[1].ResolvedArchetype : rivalArch;
                HumanBotSubtype leftSub = SkirmishSetup.Bots.Count > 1 ? SkirmishSetup.Bots[1].humanSubtype : rivalSub;
                int ld = Mathf.Clamp(leftDiff, 0, DifficultyTags.Length - 1);
                GiveAimLabLoadout(SpawnAt(botPrefab, TeamId.Alpha, FormatAimLabBotName(leftArch, leftSub, ld, true), false, AimLabPlayerPos, 0f, ld, leftArch, leftSub));
            }

            int d = Mathf.Clamp(rivalDiff, 0, DifficultyTags.Length - 1);
            GiveAimLabLoadout(SpawnAt(botPrefab, TeamId.Alpha, FormatAimLabBotName(rivalArch, rivalSub, d, spectate), false, AimLabBotPos, 0f, d, rivalArch, rivalSub));
            if (spectate) SpectatorCamera.Ensure();
        }

        private string FormatAimLabBotName(BotArchetype arch, HumanBotSubtype sub, int diffIdx, bool spectate)
        {
            string aTag = !SkirmishSetup.BlindMode ? ResolveArchetypeTag(arch, sub, spectate) : "";
            string dTag = !SkirmishSetup.BlindMode ? DifficultyTags[diffIdx] : "";
            string suffix = (!string.IsNullOrEmpty(aTag) && !string.IsNullOrEmpty(dTag)) ? $" [{aTag}·{dTag}]"
                          : !string.IsNullOrEmpty(aTag) ? $" [{aTag}]"
                          : !string.IsNullOrEmpty(dTag) ? $" [{dTag}]" : "";
            return NextName() + suffix;
        }

        /// <summary>B223 D2: the race is fair only with the same gun, so Aim Lab bots get the player's chosen rifle and scope
        /// (before used: MK18, default scope). SoldierController reads the overrides in Start, so setting them here is in time.</summary>
        private static void GiveAimLabLoadout(Combatant c)
        {
            var sc = c != null ? c.GetComponent<SoldierController>() : null;
            if (sc == null) return;
            sc.PrimaryWeaponOverride = LR2Session.SelectedPrimaryWeapon;
            sc.PrimaryScopeOverride = LR2Session.SelectedPrimaryScope;
        }

        private Combatant SpawnAt(GameObject prefab, TeamId team, string displayName, bool local, Vector3 pos, float yaw, int difficultyIndex = -1, BotArchetype archetype = BotArchetype.HumanLike, HumanBotSubtype humanSubtype = HumanBotSubtype.TokeyFit)
        {
            if (team != TeamId.None) _teamsInPlay.Add(team);
            var go = Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.name = (local ? "Player_" : "Bot_") + displayName;
            var c = go.GetComponent<Combatant>();
            if (c == null) return null;
            c.DisplayName = displayName;
            c.Team = team;
            c.IsLocalPlayer = local;
            c.IsBot = !local;
            c.stats.Reset();

            var bot = go.GetComponent<BotController>();
            if (bot != null)
            {
                if (local) bot.enabled = false;
                else if (difficulties != null && difficulties.Length > 0)
                {
                    int di = difficultyIndex >= 0 ? difficultyIndex : LR2Settings.BotDifficulty;
                    bool isAdaptive = di == 5;
                    int baseTier = isAdaptive ? 2 : Mathf.Clamp(di, 0, 4);
                    bot.Difficulty = difficulties[Mathf.Clamp(baseTier, 0, difficulties.Length - 1)];
                    bot.TierIndex = baseTier;
                    bot.Archetype = archetype;
                    bot.HumanSubtype = archetype == BotArchetype.HumanLike ? HumanBotSubtype.Research : humanSubtype;
                    if (difficultyIndex >= 0) bot.AdaptiveOverride = isAdaptive;
                }
            }
            _participants.Add(c);
            _deathStreak[c] = 0;
            return c;
        }

        private void UpdateAimLabDrones()
        {
            _orbs.RemoveAll(o => o == null || o.IsDead);
            if (orbPrefab == null || Time.time < _nextOrbSpawn) return;
            int targetCount = Settings != null && Settings.maxOrbs > 0 ? Mathf.Clamp(Settings.maxOrbs, 1, 10) : 5;
            if (_orbs.Count >= targetCount) return;

            int spawned = 0;
            while (_orbs.Count < targetCount && spawned < 2)
            {
                Vector3 pos = PickAimLabDronePosition();
                var go = Instantiate(orbPrefab, pos, Quaternion.identity);
                var orb = go.GetComponent<OrbDrone>();
                if (orb != null)
                {
                    orb.ConfigureRangeTarget(AimLabTargetBounds, Random.Range(2.1f, 3.6f), 35f);
                    _orbs.Add(orb);
                    var dc = orb.GetComponent<Combatant>();
                    if (dc != null)
                    {
                        GameEvents.RaiseDroneSpawned(new DroneSpawnedEvent
                        {
                            drone = dc,
                            position = pos,
                            maxHealth = 35f,
                            radiusMeters = orb.WorldRadius,
                            isRangeTarget = true
                        });
                    }
                }
                spawned++;
            }
            _nextOrbSpawn = Time.time + Mathf.Clamp(Settings != null ? Settings.orbSpawnInterval : 0.25f, 0.15f, 2f);
        }

        private Vector3 PickAimLabDronePosition()
        {
            Vector3 min = AimLabTargetBounds.min;
            Vector3 max = AimLabTargetBounds.max;
            Vector3 best = AimLabTargetBounds.center;
            float bestMinDist = -1f;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                Vector3 cand = new Vector3(Random.Range(min.x + 0.8f, max.x - 0.8f), Random.Range(min.y + 0.35f, max.y - 0.35f), Random.Range(min.z + 0.2f, max.z - 0.2f));
                float nearest = 999f;
                for (int i = 0; i < _orbs.Count; i++)
                {
                    if (_orbs[i] == null) continue;
                    nearest = Mathf.Min(nearest, Vector3.Distance(cand, _orbs[i].transform.position));
                }
                if (nearest >= 2.6f) return cand;
                if (nearest > bestMinDist) { bestMinDist = nearest; best = cand; }
            }
            return best;
        }

        private void KeepAimLabReserveAmmoFull()
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                var p = _participants[i];
                if (p == null || !p.IsAlive) continue;
                var sc = p.GetComponent<SoldierController>();
                var gun = sc != null ? sc.ActiveFirearm : null;
                if (gun != null && gun.ReserveAmmo < gun.MagazineSize * 2)
                    gun.AddReserveAmmo(gun.MagazineSize * 2);
            }
        }

        /// <summary>Overview camera so the screen is never black if the soldier prefabs are missing.</summary>
        private void CreateFallbackCamera()
        {
            if (Camera.main != null) return;
            var go = new GameObject("FallbackCamera");
            go.tag = "MainCamera";
            go.transform.SetPositionAndRotation(new Vector3(-30f, 22f, -30f), Quaternion.Euler(30f, 45f, 0f));
            go.AddComponent<Camera>().fieldOfView = 60f;
            go.AddComponent<AudioListener>();
        }

        private string NextName()
        {
            if (_shuffledCallsigns == null || _shuffledCallsigns.Length == 0)
            {
                string[] fallback =
                {
                    "xX_NoScopeGrandma_Xx", "TaxFormTerror", "MomPulledThePlug", "WiFi_On_A_Potato",
                    "CrouchSpammer99", "KneeSlapperKing", "ForgotToReload", "200PingWarrior",
                    "TouchGrass_Later", "AimAssist_Enjoyer", "Campfire_CEO", "ControllerDisconnected",
                    "BudgetActionHero", "LagSpike_Larry", "TacticalSnackBreak", "SentToLobby",
                    "HipfireHero", "CheckMyKillcam", "FreeKD_Delivery", "SweatyPalms_TTV",
                    "HDMI_Unplugged", "FriendlyFire_Enjoyer", "ProneInA_Bush", "OneMoreGameMom",
                    "SkillIssue_Official", "MousepadRanOut", "AltTabTactician", "CheesyDustFingers",
                    "LaggingOnPurpose", "MyCatWalkedOnWASD", "ReloadAfter1Bullet", "LootGoblin_77"
                };
                // the code list is the one source of names (the scenes carry an older serialized copy with edgier tags)
                string[] src = fallback;
                // Weighted shuffle without repeats (Efraimidis-Spirakis keys u^(1/w)): featured tags come up far more often,
                // every old tag stays in the pool, and no two bots share a name in one match.
                var pool = new List<(string name, float key)>(src.Length + FeaturedCallsigns.Length + FriendCallsigns.Length);
                var seen = new HashSet<string>();
                if (!string.IsNullOrWhiteSpace(LR2Settings.PlayerName)) seen.Add(LR2Settings.PlayerName); // never a bot with your name
                // user 11-19: friends all play when every one of them fits (any team), dealt first; in a 1v1 or a small match
                // they only turn up now and then (weight 0.35 against 1 for an ordinary tag)
                bool allFriends = _botsThisMatch >= FriendCallsigns.Length;
                foreach (string n in FriendCallsigns)
                    if (seen.Add(n)) pool.Add((n, allFriends ? 1f + Random.value : Mathf.Pow(Mathf.Max(1e-6f, Random.value), 1f / 0.35f)));
                foreach (string n in FeaturedCallsigns)
                    if (seen.Add(n)) pool.Add((n, Mathf.Pow(Mathf.Max(1e-6f, Random.value), 1f / FeaturedWeight)));
                foreach (string n in src)
                    if (!string.IsNullOrWhiteSpace(n) && seen.Add(n)) pool.Add((n, Mathf.Max(1e-6f, Random.value)));
                pool.Sort((a, b) => b.key.CompareTo(a.key));
                _shuffledCallsigns = new string[pool.Count];
                for (int i = 0; i < pool.Count; i++) _shuffledCallsigns[i] = pool[i].name;
            }
            return _shuffledCallsigns[_nameIndex++ % _shuffledCallsigns.Length];
        }

        // User 11-19: the developer's friends play under friendly, funny tags built on their names, and are dealt first
        // (in random order), so with six or more bots every one of them is in the match.
        private static readonly string[] FriendCallsigns =
        {
            "EnchantedP0tato", "AshleshaNeverMisses", "Xiaokun_ClutchKing", "ClaypoolPartyTime", "JackAttack", "HolyTokeyMoley"
        };
        // User 11-18 14:10: favourite tags, weighted 4x in the shuffle after the friends.
        private static readonly string[] FeaturedCallsigns =
        {
            "xX_NoScopeGrandma_Xx", "MyCatWalkedOnWASD"
        };
        private const float FeaturedWeight = 4f;

        private Combatant Spawn(GameObject prefab, TeamId team, string displayName, bool local, int difficultyIndex = -1, BotArchetype archetype = BotArchetype.HumanLike, HumanBotSubtype humanSubtype = HumanBotSubtype.TokeyFit)
        {
            if (team != TeamId.None) _teamsInPlay.Add(team);
            var sp = PickSpawn(team, null);
            Vector3 pos = sp != null ? SpawnPoint.ClearPosition(sp.transform.position, null, sp.name) : Vector3.zero;
            float yaw = sp != null ? sp.transform.eulerAngles.y : 0f;
            if (sp != null) sp.lastUsedTime = Time.time;

            var go = Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.name = (local ? "Player_" : "Bot_") + displayName;
            var c = go.GetComponent<Combatant>();
            if (c == null) return null;
            c.DisplayName = displayName;
            c.Team = team;
            c.IsLocalPlayer = local;
            c.IsBot = !local;
            c.stats.Reset();

            var bot = go.GetComponent<BotController>();
            if (bot != null)
            {
                if (local) bot.enabled = false;
                else if (difficulties != null && difficulties.Length > 0)
                {
                    int di = difficultyIndex >= 0 ? difficultyIndex : LR2Settings.BotDifficulty;
                    bool isAdaptive = di == 5;
                    int baseTier = isAdaptive ? 2 : Mathf.Clamp(di, 0, 4);
                    bot.Difficulty = difficulties[Mathf.Clamp(baseTier, 0, difficulties.Length - 1)];
                    bot.TierIndex = baseTier;
                    bot.Archetype = archetype;
                    bot.HumanSubtype = archetype == BotArchetype.HumanLike ? HumanBotSubtype.Research : humanSubtype;
                    if (difficultyIndex >= 0) bot.AdaptiveOverride = isAdaptive; // per-slot difficulty beats the global one
                }
            }
            _participants.Add(c);
            _deathStreak[c] = 0;
            return c;
        }

        /// <summary>Spawn scoring: far from living hostiles (sweet spot 18-40 m), never in their line of sight, not occupied.</summary>
        public SpawnPoint PickSpawn(TeamId team, Combatant forCombatant)
        {
            var candidates = new List<(SpawnPoint sp, float score)>();
            foreach (var sp in SpawnPoint.All)
            {
                if (sp == null) continue;
                // Charlie/Delta (3-way, 4-way skirmish) have no bases: they use the neutral and free-for-all spawns; the scoring
                // below still keeps them near their own team and away from every other one
                bool extraTeam = team == TeamId.Charlie || team == TeamId.Delta;
                bool teamOk = team == TeamId.None ? sp.allowFreeForAll
                    : extraTeam ? (sp.allowFreeForAll || sp.team == TeamId.None)
                    : (sp.team == team || sp.team == TeamId.None);
                if (!teamOk) continue;
                candidates.Add((sp, ScoreSpawn(sp, forCombatant, team)));
            }
            if (candidates.Count == 0)
                foreach (var sp in SpawnPoint.All)
                    if (sp != null) candidates.Add((sp, ScoreSpawn(sp, forCombatant, team)));
            if (candidates.Count == 0) return null;

            candidates.Sort((a, b) => b.score.CompareTo(a.score));
            int pick = Random.Range(0, Mathf.Min(3, candidates.Count));
            return candidates[pick].sp;
        }

        private float ScoreSpawn(SpawnPoint sp, Combatant who, TeamId team)
        {
            Vector3 p = sp.transform.position;
            Vector3 head = p + Vector3.up * 1.6f;
            float nearest = 999f;
            float score = 0f;
            foreach (var c in Combatant.All)
            {
                if (c == null || c == who || !c.IsAlive) continue;
                bool hostile = who != null ? TeamUtil.AreHostile(who, c) : TeamUtil.AreHostile(team, c.Team);
                float d = Vector3.Distance(p, c.Position);
                if (!hostile)
                {
                    if (team != TeamId.None && d < 25f) score += 6f; // spawn near teammates in TDM
                    continue;
                }
                nearest = Mathf.Min(nearest, d);
                if (!Physics.Linecast(c.EyePosition, head, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) score -= 120f;
            }
            if (nearest < 999f) score += nearest < 18f ? nearest * 2f - 40f : Mathf.Min(nearest, 40f);
            if (Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.6f, 0.4f, LR2Layers.CharacterMask, QueryTriggerInteraction.Ignore)) score -= 200f;
            if (Time.time - sp.lastUsedTime < 4f) score -= 30f;
            if (CloseMatch.On) score += CloseMatch.SpawnBonus(who, p, nearest);
            return score + Random.value * 6f;
        }

        private void ProcessRespawns()
        {
            if (_respawnAt.Count == 0) return;
            // one soldier per frame, the longest waiting first: each costs about 5 ms, and three at once were seen as a stutter
            while (true)
            {
                bool any = false;
                Combatant c = null;
                float due = Time.time;
                foreach (var kv in _respawnAt)
                    if (kv.Value <= due) { any = true; due = kv.Value; c = kv.Key; }
                if (!any) return;
                // the player never waits behind a bot: his killcam ends with his time, and a frame of the dead view would show
                var me = Combatant.FindLocalPlayer();
                if (me != null && _respawnAt.TryGetValue(me, out float mine) && mine <= Time.time) c = me;
                _respawnAt.Remove(c);
                if (c == null) continue;
                var soldier = c.GetComponent<SoldierController>();
                if (soldier == null) continue;
                var sp = PickSpawn(c.Team, c);
                if (sp != null) sp.lastUsedTime = Time.time;
                Vector3 at = sp != null ? SpawnPoint.ClearPosition(sp.transform.position, c, sp.name) : c.Position;
                soldier.Respawn(at, sp != null ? sp.transform.eulerAngles.y : 0f);
                soldier.ControlsEnabled = State == MatchState.Playing;
                NetRespawned?.Invoke(c, at, sp != null ? sp.transform.eulerAngles.y : 0f);
                return;
            }
        }

        public float GetRespawnRemaining(Combatant c)
        {
            return c != null && _respawnAt.TryGetValue(c, out float t) ? Mathf.Max(0f, t - Time.time) : 0f;
        }

        // ------------------------------------------------------------------ drones (legacy orb enemy)
        private void UpdateOrbs()
        {
            // Review (12-14): skirmish drones keep counting until destroyed, as before, so drone pacing on the HLI bench
            // does not change; only the Aim Lab range (above) replaces a drone as soon as it dies.
            _orbs.RemoveAll(o => o == null);
            if (NetRole != NetMatchRole.Off) return; // B320: drones are not sent over the network in this version
            if (!Settings.spawnOrbs || orbPrefab == null || Time.time < _nextOrbSpawn || _orbs.Count >= Settings.maxOrbs) return;
            _nextOrbSpawn = Time.time + Settings.orbSpawnInterval;

            SpawnPoint best = null;
            float bestScore = float.MinValue;
            foreach (var sp in SpawnPoint.All)
            {
                if (sp == null || !sp.allowDrones) continue;
                float nearest = 999f;
                foreach (var c in _participants)
                    if (c != null && c.IsAlive) nearest = Mathf.Min(nearest, Vector3.Distance(c.Position, sp.transform.position));
                float s = (nearest > 15f ? 50f : 0f) + Mathf.Min(nearest, 35f) + Random.value * 15f;
                if (s > bestScore)
                {
                    bestScore = s;
                    best = sp;
                }
            }
            if (best == null) return;
            var go = Instantiate(orbPrefab, best.transform.position + Vector3.up * 1.6f, Quaternion.identity);
            var orb = go.GetComponent<OrbDrone>();
            if (orb != null)
            {
                _orbs.Add(orb);
                var dc = orb.GetComponent<Combatant>();
                if (dc != null)
                {
                    GameEvents.RaiseDroneSpawned(new DroneSpawnedEvent
                    {
                        drone = dc,
                        position = go.transform.position,
                        maxHealth = dc.Health != null ? dc.Health.Max : 60f,
                        radiusMeters = orb.WorldRadius,
                        isRangeTarget = false
                    });
                }
            }
        }

        // ------------------------------------------------------------------ scoring
        private void OnHit(HitEvent e)
        {
            if (e.victim == null || e.attacker == null || e.attacker == e.victim) return;
            if (e.blockedBySpawnShield) return; // no damage landed, so no assist credit
            if (!_damageLog.TryGetValue(e.victim, out var list))
            {
                list = new List<(Combatant, float)>();
                _damageLog[e.victim] = list;
            }
            list.Add((e.attacker, Time.time));
        }

        private void OnKilled(KillEvent e)
        {
            var victim = e.victim;
            if (victim == null) return;
            bool victimIsDrone = victim.Team == TeamId.Hostile;
            var killer = e.killer;
            if (NetRole == NetMatchRole.Client)
            {
                // the server counts; here only the respawn clock for the HUD (the server's message does the respawn)
                if (!victimIsDrone && (State == MatchState.Playing || State == MatchState.Countdown))
                    _respawnAt[victim] = Time.time + (Settings != null ? Settings.respawnDelay : 3f) + LR2.World.KillcamDirector.ExtraRespawnDelay(in e, Settings != null ? Settings.respawnDelay : 3f);
                _damageLog.Remove(victim);
                return;
            }

            if (!victimIsDrone)
            {
                victim.stats.deaths++;
                victim.stats.currentStreak = 0;
                _deathStreak[victim] = (_deathStreak.TryGetValue(victim, out int ds) ? ds : 0) + 1;
                if (State == MatchState.Playing || State == MatchState.Countdown)
                    _respawnAt[victim] = Time.time + (Settings != null ? Settings.respawnDelay : 3f) + LR2.World.KillcamDirector.ExtraRespawnDelay(in e, Settings != null ? Settings.respawnDelay : 3f);
                if (killer != null && killer != victim) _lastKiller[victim] = killer;
            }

            if (killer == null || killer == victim || State != MatchState.Playing)
            {
                _damageLog.Remove(victim);
                return;
            }

            if (victimIsDrone)
            {
                if (IsAimLabMode)
                {
                    killer.stats.kills++;
                    killer.stats.currentStreak++;
                    killer.stats.bestStreak = Mathf.Max(killer.stats.bestStreak, killer.stats.currentStreak);
                    for (int i = 0; i < _participants.Count; i++)
                    {
                        var p = _participants[i];
                        if (p != null && p != killer) p.stats.currentStreak = 0;
                    }
                    Award(killer, killPoints, "DRONE KILL");
                    _nextOrbSpawn = Mathf.Min(_nextOrbSpawn, Time.time + 0.15f);
                    _damageLog.Remove(victim);
                    CheckScoreLimit(killer);
                    return;
                }
                Award(killer, dronePoints, "DRONE DESTROYED");
                _damageLog.Remove(victim);
                return;
            }
            if (killer.Team == TeamId.Hostile) // killed by a drone
            {
                _damageLog.Remove(victim);
                return;
            }

            // Kill credit
            killer.stats.kills++;
            killer.stats.currentStreak++;
            killer.stats.bestStreak = Mathf.Max(killer.stats.bestStreak, killer.stats.currentStreak);
            if (e.headshot) killer.stats.headshots++;
            if (IsTeamMode && killer.Team != TeamId.None) _teamScore[killer.Team] = TeamScore(killer.Team) + 1;
            Award(killer, killPoints, "KILL");

            // Medals
            if (!_firstBlood)
            {
                _firstBlood = true;
                Medal(killer, "first_blood", "FIRST BLOOD", 50);
            }
            if (e.headshot) Medal(killer, "headshot", "HEADSHOT", headshotBonus);
            if (e.wallbang) Medal(killer, "wallbang", "WALLBANG", 50);
            if (e.type == DamageType.Bullet)
            {
                if (e.distance >= longshotDistance) Medal(killer, "longshot", "LONGSHOT", 50);
                else if (e.distance > 0f && e.distance <= 3f) Medal(killer, "point_blank", "POINT BLANK", 25);
            }
            if (_lastKiller.TryGetValue(killer, out var nemesis) && nemesis == victim)
            {
                Medal(killer, "revenge", "REVENGE", 50);
                _lastKiller.Remove(killer);
            }
            if (_deathStreak.TryGetValue(killer, out int dstreak) && dstreak >= 3) Medal(killer, "comeback", "COMEBACK", 75);
            _deathStreak[killer] = 0;

            float last = _lastKillTime.TryGetValue(killer, out float lk) ? lk : -999f;
            int multi = Time.time - last <= multiKillWindow ? (_multiKill.TryGetValue(killer, out int m) ? m : 1) + 1 : 1;
            _multiKill[killer] = multi;
            _lastKillTime[killer] = Time.time;
            if (multi == 2) Medal(killer, "double_kill", "DOUBLE KILL", 50);
            else if (multi == 3) Medal(killer, "triple_kill", "TRIPLE KILL", 100);
            else if (multi >= 4) Medal(killer, "multi_kill", "MULTI KILL", 150);

            switch (killer.stats.currentStreak)
            {
                case 3: Medal(killer, "streak3", "RAMPAGE", 75); break;
                case 5: Medal(killer, "streak5", "UNSTOPPABLE", 125); break;
                case 7: Medal(killer, "streak7", "RELENTLESS", 175); break;
                case 10: Medal(killer, "streak10", "UNTOUCHABLE", 250); break;
            }

            // Assists
            if (_damageLog.TryGetValue(victim, out var log))
            {
                var credited = new HashSet<Combatant>();
                foreach (var (attacker, time) in log)
                {
                    if (attacker == null || attacker == killer || Time.time - time > assistWindow || credited.Contains(attacker)) continue;
                    if (attacker.Team == TeamId.Hostile) continue;
                    credited.Add(attacker);
                    attacker.stats.assists++;
                    Award(attacker, assistPoints, "ASSIST");
                }
                _damageLog.Remove(victim);
            }

            CheckScoreLimit(killer);
        }

        public void AwardFlagCapture(Combatant capturer, string sectorName)
        {
            if (capturer == null || State == MatchState.Ended) return;
            capturer.stats.kills += 3;
            if (IsTeamMode && capturer.Team != TeamId.None)
                _teamScore[capturer.Team] = TeamScore(capturer.Team) + 3;
            Award(capturer, 300, "TOWER CAPTURED");
            Medal(capturer, "flag_cap", $"TOWER SECURED · {sectorName} (+3)", 0);
            CheckScoreLimit(capturer);
        }

        private void Award(Combatant c, int points, string reason)
        {
            if (c == null || points == 0) return;
            c.stats.score += points;
            NetAwarded?.Invoke(c, points, reason);
            GameEvents.RaiseScore(new ScoreEvent { combatant = c, points = points, reason = reason });
            if (HudScoreFixEnabled && c.IsLocalPlayer && reason == "ASSIST")
            {
                var s = LR2CommonSounds.Instance;
                if (s != null && s.hitmarker != null && s.hitmarker.IsValid) LR2QolAudio.Play2D(s.hitmarker, 0.45f, 0.78f);
            }
        }

        private void Medal(Combatant c, string id, string title, int points)
        {
            c.stats.score += points;
            NetMedalled?.Invoke(c, id, title, points);
            GameEvents.RaiseMedal(new MedalEvent { combatant = c, id = id, title = title, points = points });
            if (c.IsLocalPlayer)
            {
                var s = LR2CommonSounds.Instance;
                if (s != null)
                {
                    if (HudScoreFixEnabled)
                    {
                        float pitch = id == "double" ? 1.06f
                            : id == "triple" ? 1.13f
                            : id == "multi" ? 1.20f
                            : id == "streak3" ? 1.04f
                            : id == "streak5" ? 1.09f
                            : id == "streak7" ? 1.14f
                            : id == "streak10" ? 1.19f
                            : 1f;
                        LR2QolAudio.Play2D(s.medal, 0.8f, pitch, 0.15f);
                    }
                    else LR2Audio.Play2D(s.medal, 0.8f, 0.15f);
                }
            }
        }

        public int GetTeamScore(TeamId team) => TeamScore(team);

        private int TeamScore(TeamId team) => _teamScore.TryGetValue(team, out int s) ? s : 0;

        /// <summary>Score shown on the HUD for a combatant (team score in TDM, kills otherwise).</summary>
        public int GetDisplayScore(Combatant c)
        {
            if (c == null) return 0;
            return IsTeamMode && c.Team != TeamId.None ? TeamScore(c.Team) : c.stats.kills;
        }

        /// <summary>Highest score among opponents of the given combatant.</summary>
        public int GetBestOpponentScore(Combatant c)
        {
            if (IsTeamMode && c != null && c.Team != TeamId.None) return TeamScore(BestOpponentTeam(c.Team));
            int best = 0;
            foreach (var p in _participants)
                if (p != null && p != c) best = Mathf.Max(best, p.stats.kills);
            return best;
        }

        /// <summary>The leading team other than <paramref name="team"/> (any number of teams).</summary>
        public TeamId BestOpponentTeam(TeamId team)
        {
            TeamId best = team == TeamId.Alpha ? TeamId.Bravo : TeamId.Alpha;
            int top = int.MinValue;
            foreach (var kv in _teamScore)
            {
                if (kv.Key == team || !_teamsInPlay.Contains(kv.Key)) continue;
                if (kv.Value > top) { top = kv.Value; best = kv.Key; }
            }
            return best;
        }

        /// <summary>Teams with at least one soldier this match.</summary>
        public IEnumerable<TeamId> TeamsInPlay => _teamsInPlay;

        private TeamId TopTeam()
        {
            TeamId best = TeamId.Alpha;
            int top = int.MinValue;
            foreach (var kv in _teamScore)
                if (_teamsInPlay.Contains(kv.Key) && kv.Value > top) { top = kv.Value; best = kv.Key; }
            return best;
        }

        private void CheckScoreLimit(Combatant killer)
        {
            int limit = ScoreLimit;
            if (IsTeamMode)
            {
                if (TeamScore(killer.Team) >= limit || IsSuddenDeath) EndMatch();
            }
            else if (killer.stats.kills >= limit || IsSuddenDeath) EndMatch();
        }

        private void OnTimeUp()
        {
            TimeRemaining = 0f;
            // B223 D7: a tie in the Aim Lab range is a draw; 60 s of sudden death in a drill surprised players.
            if (!IsSuddenDeath && !NetNoSuddenDeath && Settings != null && Settings.mode != GameModeType.FreeForAll && !IsAimLabMode && IsTied())
            {
                IsSuddenDeath = true;
                TimeRemaining = suddenDeathSeconds;
                GameEvents.RaiseMedal(new MedalEvent { combatant = LocalPlayer, id = "sudden_death", title = "SUDDEN DEATH", points = 0 });
                if (HudScoreFixEnabled)
                {
                    var s = LR2CommonSounds.Instance;
                    if (s != null && s.matchStart != null && s.matchStart.IsValid) LR2QolAudio.Play2D(s.matchStart, 0.85f, 0.92f);
                }
                return;
            }
            EndMatch();
        }

        private bool IsTied()
        {
            if (IsTeamMode)
            {
                int topScore = int.MinValue, leaders = 0;
                foreach (var kv in _teamScore)
                {
                    if (!_teamsInPlay.Contains(kv.Key)) continue;
                    if (kv.Value > topScore) { topScore = kv.Value; leaders = 1; }
                    else if (kv.Value == topScore) leaders++;
                }
                return leaders > 1;
            }
            int top = -1, count = 0;
            foreach (var p in _participants)
            {
                if (p == null) continue;
                if (p.stats.kills > top)
                {
                    top = p.stats.kills;
                    count = 1;
                }
                else if (p.stats.kills == top) count++;
            }
            return count > 1;
        }

        public void EndMatch()
        {
            if (State == MatchState.Ended) return;
            // B223 D9: range drones stop gliding behind the results screen.
            if (IsAimLabMode)
                foreach (var o in _orbs) if (o != null) o.enabled = false;
            IsDraw = IsTied();
            if (IsTeamMode)
            {
                WinnerTeam = TopTeam();
                LocalPlayerWon = !IsDraw && LocalPlayer != null && LocalPlayer.Team == WinnerTeam;
            }
            else
            {
                Combatant best = null;
                foreach (var p in _participants)
                    if (p != null && (best == null || p.stats.kills > best.stats.kills || (p.stats.kills == best.stats.kills && p.stats.score > best.stats.score)))
                        best = p;
                WinnerCombatant = best;
                LocalPlayerWon = !IsDraw && best != null && best == LocalPlayer;
            }

            if (IsAimLabMode && LocalPlayer != null)
            {
                AimLabPreviousBestDrones = PlayerPrefs.GetInt(AimLabBestDronesKey, 0);
                AimLabPreviousBestDpm = PlayerPrefs.GetFloat(AimLabBestDpmKey, 0f);
                int drones = LocalPlayer.stats.kills;
                float dpm = GetAimLabDronesPerMinute(LocalPlayer);
                bool beatDrones = drones > AimLabPreviousBestDrones;
                bool beatDpm = drones > 0 && dpm > AimLabPreviousBestDpm + 0.05f;
                AimLabNewPersonalBest = beatDrones || beatDpm;
                if (beatDrones) PlayerPrefs.SetInt(AimLabBestDronesKey, drones);
                if (beatDpm) PlayerPrefs.SetFloat(AimLabBestDpmKey, dpm);
                if (AimLabNewPersonalBest) PlayerPrefs.Save();
            }

            if (_introInspectStarted)
            {
                var sc = LocalPlayer != null ? LocalPlayer.GetComponent<SoldierController>() : null;
                if (sc != null) sc.StopIntroInspect(0.12f);
                _introInspectEnded = true;
            }
            SetControls(false);
            SetState(MatchState.Ended);
            var s = LR2CommonSounds.Instance;
            if (s != null) LR2Audio.Play2D(LocalPlayerWon ? s.victory : s.defeat);
            Invoke(nameof(UnlockCursor), 2f);
        }

        private void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void SetControls(bool enabled)
        {
            foreach (var c in _participants)
            {
                if (c == null) continue;
                var s = c.GetComponent<SoldierController>();
                if (s != null) s.ControlsEnabled = enabled;
            }
        }

        private void SetState(MatchState state)
        {
            var prev = State;
            State = state;
            NetStateChanged?.Invoke(state);
            CloseMatch.StateChanged(state);      // 12-23: does nothing but in a match that somebody plays for himself
            GameEvents.RaiseMatchState(new MatchStateEvent { previous = prev, current = state });
        }

        public void RestartMatch()
        {
            if (NetRole != NetMatchRole.Off) { NetRestart?.Invoke(); return; }
            if (SideBySideView.RestartShowcase()) return;
            LR2.World.ExperimentTelemetryRecorder.SaveUnfinished("restart");
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        public void QuitToMenu()
        {
            if (NetRole != NetMatchRole.Off) { Time.timeScale = 1f; NetQuit?.Invoke(); return; }
            if (ReplayStudio.IsActive)
            {
                ReplayStudio.ExitToMenu();
                return;
            }
            if (TuringTestRunner.IsSessionActive)
            {
                TuringTestRunner.AbortSession();
                return;
            }
            if (ExperimentSessionRunner.IsSessionActive)
            {
                ExperimentSessionRunner.AbortSession();
                return;
            }
            LR2.World.ExperimentTelemetryRecorder.SaveUnfinished("quit_to_menu");
            Time.timeScale = 1f;
            LR2Session.ActiveSettings = null;
            if (Application.CanStreamedLevelBeLoaded(LR2Session.MenuScene)) SceneManager.LoadScene(LR2Session.MenuScene);
            else SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }
}
