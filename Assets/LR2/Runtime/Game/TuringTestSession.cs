using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Game
{
    public enum TuringTrialSource
    {
        HumanLogPlayback = 0,
        HumanBot = 1,
        LlmBot = 2,
        DumbBot = 3
    }

    public enum TuringClipStartMode
    {
        AutoAction = 0,
        Beginning = 1,
        Random = 2
    }

    /// <summary>12-11 (user: "pick meaningful moments ... gunfight, intense moments, slow moments ... or all one by one"):
    /// the kind of moment a replayed clip shows. Busiest is the old choice (most of the subject's own actions).</summary>
    public enum TuringMoment { Busiest = 0, Gunfight = 1, Intense = 2, Calm = 3 }

    /// <summary>The moments setting: one kind for every clip, every kind in turn, or the old match-start / random windows.</summary>
    public enum TuringMomentMode { AllInTurn = 0, Gunfight = 1, Intense = 2, Calm = 3, Busiest = 4, MatchStart = 5, Random = 6 }

    /// <summary>Blind study bot trials: played live, or replayed from recorded matches (then every trial is a replay, so
    /// clips can loop and be picked by moment, and replay-vs-live gives nothing away).</summary>
    public enum TuringBotTrialSource { Live = 0, Recorded = 1 }

    public static class TuringMoments
    {
        /// <summary>The order "all, one by one" walks through.</summary>
        public static readonly TuringMoment[] Cycle = { TuringMoment.Gunfight, TuringMoment.Calm, TuringMoment.Intense };

        public static TuringMoment ForIndex(TuringMomentMode m, int i)
        {
            switch (m)
            {
                case TuringMomentMode.Gunfight: return TuringMoment.Gunfight;
                case TuringMomentMode.Intense: return TuringMoment.Intense;
                case TuringMomentMode.Calm: return TuringMoment.Calm;
                case TuringMomentMode.AllInTurn: return Cycle[((i % Cycle.Length) + Cycle.Length) % Cycle.Length];
                default: return TuringMoment.Busiest;
            }
        }

        public static TuringClipStartMode StartMode(TuringMomentMode m) =>
            m == TuringMomentMode.MatchStart ? TuringClipStartMode.Beginning
            : m == TuringMomentMode.Random ? TuringClipStartMode.Random : TuringClipStartMode.AutoAction;

        public static string Label(TuringMoment m) =>
            m == TuringMoment.Gunfight ? "GUNFIGHT" : m == TuringMoment.Intense ? "INTENSE" : m == TuringMoment.Calm ? "CALM" : "BUSIEST";

        /// <summary>What a clip really showed (review): the asked kind, CLOSEST when it fits only one side or nothing fit,
        /// or BUSIEST when no window of that kind existed at all.</summary>
        public static string Shown(TuringMoment asked, LR2.World.TelemetryMatchReplayer r)
        {
            if (r == null) return Label(asked);
            if (r.ChosenMoment != asked) return Label(r.ChosenMoment) + " (NO " + Label(asked) + " FOUND)";
            return r.MomentFits ? Label(asked) : Label(asked) + " (CLOSEST)";
        }

        public static string Label(TuringMomentMode m)
        {
            switch (m)
            {
                case TuringMomentMode.AllInTurn: return "ALL, ONE BY ONE";
                case TuringMomentMode.Gunfight: return "GUNFIGHTS";
                case TuringMomentMode.Intense: return "INTENSE";
                case TuringMomentMode.Calm: return "CALM / SLOW";
                case TuringMomentMode.Busiest: return "BUSIEST";
                case TuringMomentMode.MatchStart: return "MATCH START";
                default: return "RANDOM";
            }
        }
    }

    public enum TuringCameraLockMode
    {
        FirstPersonEye = 0,
        ChaseThirdPerson = 1,
        AllowSwitch = 2
    }

    [Serializable]
    public class TuringLogMatchInfo
    {
        public string matchDir = "";
        public string sessionLabel = "";
        public string matchLabel = "";
        public string sceneName = "LR2_Saltworks";
        public string modeName = "FreeForAll";
        public float durationSeconds = 120f;
        public int humanActorId = 1;
        public string humanDisplayName = "Tokey";
        public string primaryWeaponName = "AK-12";
        public int primaryWeaponIndex = 1;
        public string opticName = "HOLO (EOTECH)";
        public int opticIndex = 1;
        public int participantCount = 5;
        public string ticksCsvPath = "";
        public string eventsCsvPath = "";
        public string summaryCsvPath = "";
        public string metaJsonPath = "";
        public long lastWriteUtcTicks;

        public string ShortSummary =>
            $"{sessionLabel}/{matchLabel} · {sceneName.Replace("LR2_", "")} · {modeName} · {durationSeconds:0}s · {humanDisplayName} ({primaryWeaponName}/{opticName})";
    }

    [Serializable]
    public class TuringTestConfig
    {
        public string configName = "TURING BLIND STUDY";
        public string sourceMatchDir = "";
        public bool sourcePicked;       // named by a person; drafts of older versions hold the automatic choice
        public string customLogsDir = "";
        public TuringClipStartMode clipStartMode = TuringClipStartMode.AutoAction;
        public bool syncSettingsFromLog = true;

        public bool practiceEnabled = true;
        public float practiceHumanSeconds = 60f;
        public float practiceDumbSeconds = 60f;

        public float mainTrialSeconds = 60f;
        public int humanPlaybackTrials = 2;
        public int humanBotTrials = 2;
        public int llmBotTrials = 1;
        public int dumbBotTrials = 1;

        public HumanBotSubtype humanBotSubtype = HumanBotSubtype.TokeyFit;
        public int humanBotDifficulty = 3;
        public LlmIntegrationMode llmMode = LlmIntegrationMode.Commander;
        public int llmDifficulty = 3;
        public int dumbBotDifficulty = 3;

        public TuringCameraLockMode cameraLock = TuringCameraLockMode.FirstPersonEye;
        public bool randomizeMainOrder = true;
        public bool blindHideIdentity = true;
        // 12-11 (user: loop the clip until rated; pick meaningful, comparable moments; all configurable)
        public TuringBotTrialSource botTrials = TuringBotTrialSource.Recorded;
        public TuringMomentMode moments = TuringMomentMode.AllInTurn;   // replayed sessions only
        public bool loopUntilRated = true;                              // replayed sessions only
        public bool showMoment = true;                                  // name the kind of moment on screen
        public string botRecordingsDir = "";

        public int fallbackMapIndex = 0;
        public int fallbackModeIndex = 1; // FreeForAll
        public int fallbackBotCount = 5;

        public TuringTestConfig Clone() => new TuringTestConfig
        {
            configName = configName,
            sourceMatchDir = sourceMatchDir,
            sourcePicked = sourcePicked,
            customLogsDir = customLogsDir,
            clipStartMode = clipStartMode,
            syncSettingsFromLog = syncSettingsFromLog,
            practiceEnabled = practiceEnabled,
            practiceHumanSeconds = practiceHumanSeconds,
            practiceDumbSeconds = practiceDumbSeconds,
            mainTrialSeconds = mainTrialSeconds,
            humanPlaybackTrials = humanPlaybackTrials,
            humanBotTrials = humanBotTrials,
            llmBotTrials = llmBotTrials,
            dumbBotTrials = dumbBotTrials,
            humanBotSubtype = humanBotSubtype,
            humanBotDifficulty = humanBotDifficulty,
            llmMode = llmMode,
            llmDifficulty = llmDifficulty,
            dumbBotDifficulty = dumbBotDifficulty,
            cameraLock = cameraLock,
            randomizeMainOrder = randomizeMainOrder,
            blindHideIdentity = blindHideIdentity,
            fallbackMapIndex = fallbackMapIndex,
            fallbackModeIndex = fallbackModeIndex,
            fallbackBotCount = fallbackBotCount,
            botTrials = botTrials,
            moments = moments,
            loopUntilRated = loopUntilRated,
            showMoment = showMoment,
            botRecordingsDir = botRecordingsDir
        };
    }

    [Serializable]
    public class TuringTrialSpec
    {
        public int trialIndex;
        public int mainOrdinal; // 0 for practice, 1..N for blind main trials
        public string blindLabel = "SUBJECT A";
        public bool isPractice;
        public TuringTrialSource source;
        public string logMatchDir = "";
        public string ticksCsvPath = "";
        public string eventsCsvPath = "";
        public string summaryCsvPath = "";
        public string metaJsonPath = "";
        public int humanActorId = 1;
        public string sceneName = "LR2_Saltworks";
        public int mapIndex;
        public GameModeType mode = GameModeType.FreeForAll;
        public float durationSeconds = 60f;
        public int participantCount = 5;
        public HumanBotSubtype humanSubtype = HumanBotSubtype.TokeyFit;
        public int difficulty = 3;
        public LlmIntegrationMode llmMode = LlmIntegrationMode.Commander;
        public int weaponIndex = 1;
        public int scopeIndex = 1;
        public TuringClipStartMode clipStartMode = TuringClipStartMode.AutoAction;
        // 12-11 Replay Studio (see ReplayStudio): play the whole match with free spectating, or two actors side by side
        public bool fullMatchViewer;
        public bool sideBySide;
        public int pairLeftActorId = -1;
        public int pairRightActorId = -1;
        // 12-11 loops: >= 0 replays exactly this clip window (match time) instead of choosing one
        public float fixedClipStartT = -1f;
        // 12-11 moments: which kind of window AutoAction picks; side by side, both pair actors must fit when bothSameMoment
        public TuringMoment moment = TuringMoment.Busiest;
        public bool bothSameMoment = true;
        // 12-11 recorded bot trial: a bot replayed from a logged match (humanActorId = that bot); source stays the truth
        public bool fromRecording;
        public string recordedArchetype = "";
    }

    [Serializable]
    public class TuringTrialRating
    {
        public int trialIndex;
        public string blindLabel = "";
        public bool isPractice;
        public TuringTrialSource trueSource;
        public HumanBotSubtype trueSubtype;
        public int trueDifficulty;
        public LlmIntegrationMode trueLlmMode;
        public bool guessedHuman;
        public float humanLikeness0to100 = 50f;
        public int confidence1to5 = 3;
        public string cueTags = "";
        public string notes = "";
        public float watchedSeconds;
        public bool correct;
        public int loopPasses;
        public string moment = "";
        public bool fromRecording;
    }

    [Serializable]
    public class TuringScorecardSummary
    {
        public int mainTrialCount;
        public int correctCount;
        public float overallAccuracyPct;
        public int humanTotal;
        public int humanRecalled;
        public float humanRecallPct;
        public int botTotal;
        public int botDetected;
        public float botDetectionPct;
        public int humanBotTotal;
        public int humanBotFooled;
        public float humanBotFoolRatePct;
        public int llmBotTotal;
        public int llmBotFooled;
        public float llmBotFoolRatePct;
        public int dumbBotTotal;
        public int dumbBotFooled;
        public float dumbBotFoolRatePct;
        public float meanLikenessHuman;
        public float meanLikenessHumanBot;
        public float meanLikenessLlmBot;
        public float meanLikenessDumbBot;
    }

    public static class TuringTestRunner
    {
        private const string DraftPrefKey = "LR2.TuringTestDraft.v1";

        [Serializable]
        private class MetaJsonStub
        {
            public string scene = "";
            public string mode = "";
            public string label = "";
            public float durationSeconds = 120f;
        }

        [Serializable]
        private class TuringSummaryExport
        {
            public int sessionId;
            public string runId = "";
            public string completedUtc = "";
            public TuringTestConfig config;
            public TuringScorecardSummary scorecard;
            public List<TuringTrialRating> ratings = new List<TuringTrialRating>();
        }

        public static bool IsSessionActive { get; private set; }
        public static bool IsScorecardReady { get; private set; }
        public static TuringTestConfig ActiveConfig { get; private set; }
        public static TuringTrialSpec[] Queue { get; private set; } = Array.Empty<TuringTrialSpec>();
        public static int CurrentTrialIndex { get; private set; }
        public static List<TuringTrialRating> Ratings { get; } = new List<TuringTrialRating>();
        public static string SessionDirPath { get; private set; } = "";
        public static string ExportedCsvPath { get; private set; } = "";
        public static string ExportedJsonPath { get; private set; } = "";
        public static int SessionNumId { get; private set; }
        public static string RunId { get; private set; } = "";
        public static string JustCompletedSummary { get; private set; } = "";
        public static Combatant FocalSubject { get; set; }

        private static Func<GameModeType, MatchSettings> _templateResolver;
        private static Action<MatchSettings> _launchScene;
        private static readonly Dictionary<GameModeType, MatchSettings> _cachedTemplates = new Dictionary<GameModeType, MatchSettings>();

        public static TuringTrialSpec CurrentTrial =>
            Queue != null && CurrentTrialIndex >= 0 && CurrentTrialIndex < Queue.Length ? Queue[CurrentTrialIndex] : null;

        public static bool IsPracticeTrial => CurrentTrial != null && CurrentTrial.isPractice;
        /// <summary>The trial plays from a log (the human's, or a recorded bot's) rather than live bots.</summary>
        public static bool IsReplayTrial(TuringTrialSpec s) => s != null && (s.source == TuringTrialSource.HumanLogPlayback || s.fromRecording);
        /// <summary>Every main trial of this session is a replay (moments and loops apply only then, so trials stay alike).</summary>
        public static bool SessionAllReplay { get; private set; }
        /// <summary>The current trial's clip replays until the judge rates it.</summary>
        private static bool _replayMissing;   // review: a replay whose files are gone plays on the normal clock, never loops
        public static bool LoopActive => IsSessionActive && SessionAllReplay && !_replayMissing && ActiveConfig != null && ActiveConfig.loopUntilRated
                                         && CurrentTrial != null && !CurrentTrial.isPractice && IsReplayTrial(CurrentTrial);
        public static bool IsBlindActive => IsSessionActive && ActiveConfig != null && ActiveConfig.blindHideIdentity && !IsPracticeTrial;

        public static void ClearBanner() => JustCompletedSummary = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsSessionActive = false;
            IsScorecardReady = false;
            SessionAllReplay = false;
            _replayMissing = false;
            ActiveConfig = null;
            Queue = Array.Empty<TuringTrialSpec>();
            CurrentTrialIndex = 0;
            Ratings.Clear();
            SessionDirPath = "";
            ExportedCsvPath = "";
            ExportedJsonPath = "";
            SessionNumId = 0;
            RunId = "";
            JustCompletedSummary = "";
            FocalSubject = null;
            _templateResolver = null;
            _launchScene = null;
            _cachedTemplates.Clear();
        }

        public static string PresetsDirectory
        {
            get
            {
                Directory.CreateDirectory(ExperimentPaths.PresetsRoot);
                return ExperimentPaths.PresetsRoot;
            }
        }

        public static string TuringLogsRoot
        {
            get
            {
                string d = Path.Combine(ExperimentPaths.LogsRoot, "TuringTests");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static TuringTestConfig LoadDraft()
        {
            string json = PlayerPrefs.GetString(DraftPrefKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var cfg = JsonUtility.FromJson<TuringTestConfig>(json);
                    if (cfg != null)
                    {
                        SanitizeConfig(cfg);
                        return cfg;
                    }
                }
                catch { }
            }
            var def = new TuringTestConfig();
            SanitizeConfig(def);
            return def;
        }

        public static void SaveDraft(TuringTestConfig cfg)
        {
            if (cfg == null) return;
            SanitizeConfig(cfg);
            try
            {
                PlayerPrefs.SetString(DraftPrefKey, JsonUtility.ToJson(cfg));
                PlayerPrefs.Save();
            }
            catch { }
        }

        public static string SavePresetFile(TuringTestConfig cfg, string slug = "turing_test_preset")
        {
            if (cfg == null) return "";
            SanitizeConfig(cfg);
            try
            {
                Directory.CreateDirectory(PresetsDirectory);
                string clean = CleanSlug(string.IsNullOrEmpty(cfg.configName) ? slug : cfg.configName);
                string path = Path.Combine(PresetsDirectory, "TuringTest_" + clean + ".json");
                File.WriteAllText(path, JsonUtility.ToJson(cfg, true));
                return path;
            }
            catch { return ""; }
        }

        public static TuringTestConfig LoadLatestPresetFile(out string loadedPath)
        {
            loadedPath = "";
            try
            {
                if (!Directory.Exists(PresetsDirectory)) return null;
                var files = Directory.GetFiles(PresetsDirectory, "TuringTest_*.json");
                if (files.Length == 0) return null;
                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                loadedPath = files[0];
                var cfg = JsonUtility.FromJson<TuringTestConfig>(File.ReadAllText(files[0]));
                if (cfg != null) SanitizeConfig(cfg);
                return cfg;
            }
            catch { return null; }
        }

        public static void SanitizeConfig(TuringTestConfig cfg)
        {
            if (cfg == null) return;
            cfg.practiceHumanSeconds = Mathf.Clamp(cfg.practiceHumanSeconds, 15f, 300f);
            cfg.practiceDumbSeconds = Mathf.Clamp(cfg.practiceDumbSeconds, 15f, 300f);
            cfg.mainTrialSeconds = Mathf.Clamp(cfg.mainTrialSeconds, 15f, 300f);
            cfg.humanPlaybackTrials = Mathf.Clamp(cfg.humanPlaybackTrials, 0, 6);
            cfg.humanBotTrials = Mathf.Clamp(cfg.humanBotTrials, 0, 6);
            cfg.llmBotTrials = Mathf.Clamp(cfg.llmBotTrials, 0, 6);
            cfg.dumbBotTrials = Mathf.Clamp(cfg.dumbBotTrials, 0, 6);
            if (cfg.humanPlaybackTrials + cfg.humanBotTrials + cfg.llmBotTrials + cfg.dumbBotTrials <= 0)
                cfg.humanBotTrials = 1;
            cfg.humanBotDifficulty = Mathf.Clamp(cfg.humanBotDifficulty, 0, 5);
            cfg.llmDifficulty = Mathf.Clamp(cfg.llmDifficulty, 0, 5);
            cfg.dumbBotDifficulty = Mathf.Clamp(cfg.dumbBotDifficulty, 0, 4);
            cfg.fallbackMapIndex = Mathf.Clamp(cfg.fallbackMapIndex, 0, Mathf.Max(0, LR2Session.MapScenes.Length - 2));
            cfg.fallbackModeIndex = Mathf.Clamp(cfg.fallbackModeIndex, 0, 3);
            cfg.fallbackBotCount = Mathf.Clamp(cfg.fallbackBotCount, 1, 10);
        }

        public static List<TuringLogMatchInfo> ScanAvailableLogs(string customDir = null, bool anySeat = false)
        {
            var results = new List<TuringLogMatchInfo>();
            var roots = new List<string>();
            void AddRoot(string r)
            {
                if (string.IsNullOrWhiteSpace(r)) return;
                try
                {
                    string full = Path.GetFullPath(r);
                    if (Directory.Exists(full) && !roots.Contains(full)) roots.Add(full);
                }
                catch { }
            }

            if (!string.IsNullOrWhiteSpace(customDir)) AddRoot(customDir);
            AddRoot(ExperimentPaths.LogsRoot);
#if UNITY_EDITOR
            // The developer machine's build folders (review G-F7, Dec 10: these were compiled into player builds, where they
            // never exist). A player build finds logs through ExperimentPaths.LogsRoot or the custom folder above.
            AddRoot(@"H:\Unity Projects\Builds\Lead Rush 2\Data\Logs");
            AddRoot(@"H:\Unity Projects\Builds\Lead Rush II\Data\Logs");
#endif

            var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                string[] metas;
                try { metas = Directory.GetFiles(root, "Meta_*.json", SearchOption.AllDirectories); }
                catch { continue; }

                foreach (string metaPath in metas)
                {
                    string dir = Path.GetDirectoryName(metaPath);
                    if (string.IsNullOrEmpty(dir) || !seenDirs.Add(dir) || IsUnfinished(dir)) continue;
                    // bench runs keep an idle local player in the match: a soldier that never moves is no person to judge
                    if (!anySeat && dir.IndexOf("BotRecordings", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    string[] summaries = Directory.GetFiles(dir, "Summary_*.csv");
                    string[] ticks = Directory.GetFiles(dir, "Ticks_*.csv");
                    if (summaries.Length == 0 || ticks.Length == 0) continue;
                    string[] events = Directory.GetFiles(dir, "Events_*.csv");

                    var info = ParseLogMatchInfo(dir, metaPath, summaries[0], ticks[0], events.Length > 0 ? events[0] : "", anySeat);
                    if (info != null) results.Add(info);
                }
            }

            results.Sort((a, b) =>
            {
                // newest first: old recordings were played with older guns
                int c = b.lastWriteUtcTicks.CompareTo(a.lastWriteUtcTicks);
                return c != 0 ? c : string.CompareOrdinal(a.matchDir, b.matchDir);
            });
            return results;
        }

        /// <summary>A match that was quit early keeps its log in a folder of its own; it is no material for a study.</summary>
        private static bool IsUnfinished(string dir) => dir.TrimEnd('\\', '/').EndsWith("_unfinished", StringComparison.OrdinalIgnoreCase);

        private static TuringLogMatchInfo ParseLogMatchInfo(string dir, string metaPath, string summaryPath, string ticksPath, string eventsPath, bool anySeat)
        {
            try
            {
                var summaryLines = File.ReadAllLines(summaryPath);
                if (summaryLines.Length < 2) return null;
                var sumCols = summaryLines[0].Split(',');
                int idxId = Array.IndexOf(sumCols, "participant_id");
                int idxName = Array.IndexOf(sumCols, "display_name");
                int idxHuman = Array.IndexOf(sumCols, "is_human");
                int idxShots = Array.IndexOf(sumCols, "shots");
                if (idxId < 0 || idxHuman < 0) return null;

                int humanId = -1;
                string humanName = "Operator";
                int participantCount = 0;
                for (int i = 1; i < summaryLines.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(summaryLines[i])) continue;
                    var vals = summaryLines[i].Split(',');
                    if (vals.Length <= Mathf.Max(idxId, idxHuman)) continue;
                    participantCount++;
                    if (vals[idxHuman].Trim() == "1" && humanId < 0)
                    {
                        // a seat nobody played in (scripted runs) is not a person
                        if (!anySeat && idxShots >= 0 && idxShots < vals.Length && vals[idxShots].Trim() == "0") return null;
                        int.TryParse(vals[idxId].Trim(), out humanId);
                        if (idxName >= 0 && idxName < vals.Length) humanName = vals[idxName].Trim();
                    }
                }
                if (humanId < 0) return null;

                var meta = JsonUtility.FromJson<MetaJsonStub>(File.ReadAllText(metaPath)) ?? new MetaJsonStub();
                // a drill on the target range is no match a person can be recognised in
                if (!anySeat && string.Equals(meta.mode, "AimLab", StringComparison.OrdinalIgnoreCase)) return null;
                int weaponIdx = 1;
                string weaponName = LR2Session.PrimaryWeaponNames[weaponIdx];
                int scopeIdx = 1;
                string opticName = LR2Session.ScopeNames[scopeIdx];

                using (var sr = new StreamReader(ticksPath))
                {
                    string hdr = sr.ReadLine();
                    if (!string.IsNullOrEmpty(hdr))
                    {
                        var tCols = hdr.Split(',');
                        int tPid = Array.IndexOf(tCols, "participant_id");
                        int tWep = Array.IndexOf(tCols, "weapon");
                        int tOpt = Array.IndexOf(tCols, "optic");
                        for (int k = 0; k < 600 && !sr.EndOfStream; k++)
                        {
                            string line = sr.ReadLine();
                            if (string.IsNullOrEmpty(line)) continue;
                            var vals = line.Split(',');
                            if (tPid >= 0 && vals.Length > tPid && int.TryParse(vals[tPid], out int pid) && pid == humanId)
                            {
                                if (tWep >= 0 && tWep < vals.Length && !string.IsNullOrWhiteSpace(vals[tWep]))
                                {
                                    weaponIdx = MapWeaponIndex(vals[tWep]);
                                    weaponName = LR2Session.PrimaryWeaponNames[weaponIdx];
                                }
                                if (tOpt >= 0 && tOpt < vals.Length && !string.IsNullOrWhiteSpace(vals[tOpt]))
                                {
                                    scopeIdx = MapScopeIndex(vals[tOpt]);
                                    opticName = LR2Session.ScopeNames[scopeIdx];
                                }
                                break;
                            }
                        }
                    }
                }

                string matchFolder = new DirectoryInfo(dir).Name;
                string sessionFolder = Directory.GetParent(dir) != null ? Directory.GetParent(dir).Name : "Logs";
                return new TuringLogMatchInfo
                {
                    matchDir = dir,
                    sessionLabel = sessionFolder,
                    matchLabel = matchFolder,
                    sceneName = string.IsNullOrEmpty(meta.scene) ? "LR2_Saltworks" : meta.scene,
                    modeName = string.IsNullOrEmpty(meta.mode) ? "FreeForAll" : meta.mode,
                    durationSeconds = meta.durationSeconds > 1f ? meta.durationSeconds : 120f,
                    humanActorId = humanId,
                    humanDisplayName = string.IsNullOrEmpty(humanName) ? "Human" : humanName,
                    primaryWeaponName = weaponName,
                    primaryWeaponIndex = weaponIdx,
                    opticName = opticName,
                    opticIndex = scopeIdx,
                    participantCount = Mathf.Clamp(participantCount, 2, 12),
                    ticksCsvPath = ticksPath,
                    eventsCsvPath = eventsPath,
                    summaryCsvPath = summaryPath,
                    metaJsonPath = metaPath,
                    lastWriteUtcTicks = File.GetLastWriteTimeUtc(metaPath).Ticks
                };
            }
            catch
            {
                return null;
            }
        }

        public static int MapWeaponIndex(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 1;
            string s = raw.ToUpperInvariant();
            if (s.Contains("MK18")) return 0;
            if (s.Contains("AK12") || s.Contains("AK-12")) return 1;
            if (s.Contains("AK74") || s.Contains("AK-74")) return 2;
            if (s.Contains("FAL")) return 3;
            if (s.Contains("SVD") || s.Contains("DRAGUNOV")) return 4;
            return 1;
        }

        public static int MapScopeIndex(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 1;
            string s = raw.ToUpperInvariant();
            if (s.Contains("IRON")) return 0;
            if (s.Contains("HOLO") || s.Contains("EOTECH")) return 1;
            if (s.Contains("RED") || s.Contains("DOT") || s.Contains("AIMPOINT")) return 2;
            if (s.Contains("ACOG") || s.Contains("TRIJICON")) return 3;
            if (s.Contains("1P29")) return 4;
            if (s.Contains("SNIPER") || s.Contains("8X")) return 5;
            return 1;
        }

        public static int ResolveMapIndex(string sceneName)
        {
            for (int i = 0; i < LR2Session.MapScenes.Length; i++)
                if (string.Equals(LR2Session.MapScenes[i], sceneName, StringComparison.OrdinalIgnoreCase))
                    return i;
            return 0;
        }

        public static GameModeType ResolveGameMode(string modeName)
        {
            if (Enum.TryParse<GameModeType>(modeName, true, out var parsed)) return parsed;
            return GameModeType.FreeForAll;
        }

        public static void StartSession(
            TuringTestConfig cfg,
            Func<GameModeType, MatchSettings> templateResolver,
            Action<MatchSettings> launchScene)
        {
            if (cfg == null) cfg = new TuringTestConfig();
            SanitizeConfig(cfg);
            SaveDraft(cfg);

            ExperimentSessionRunner.ClearSessionState();

            _templateResolver = templateResolver;
            _launchScene = launchScene;
            if (templateResolver != null)
            {
                _cachedTemplates.Clear();
                foreach (GameModeType gm in new[] { GameModeType.Duel, GameModeType.FreeForAll, GameModeType.TeamDeathmatch, GameModeType.CaptureTheFlag, GameModeType.AimLab })
                {
                    try
                    {
                        var ms = templateResolver(gm);
                        if (ms != null) _cachedTemplates[gm] = ms;
                    }
                    catch { }
                }
            }

            ActiveConfig = cfg.Clone();
            Ratings.Clear();
            IsScorecardReady = false;
            FocalSubject = null;
            ExportedCsvPath = "";
            ExportedJsonPath = "";

            TuringLogMatchInfo logInfo = ResolveSourceMatchInfo(cfg);
            if (logInfo != null) ActiveConfig.sourceMatchDir = logInfo.matchDir;   // the results say whose match it was, picked by hand or not
            Queue = BuildQueue(ActiveConfig, logInfo);
            SessionAllReplay = true;
            foreach (var q in Queue) if (!q.isPractice && !IsReplayTrial(q)) SessionAllReplay = false;
            if (Queue.Length == 0)
            {
                Debug.LogWarning("[LR2 Turing] No trials configured.");
                return;
            }

            SessionNumId = ExperimentPaths.PeekNextSessionId();
            RunId = ExperimentPaths.NewRunId();
            SessionDirPath = Path.Combine(TuringLogsRoot, $"{SessionNumId}_Turing_{RunId}");
            Directory.CreateDirectory(SessionDirPath);

            CurrentTrialIndex = 0;
            IsSessionActive = true;
            JustCompletedSummary = "";

            LaunchCurrentTrial();
        }

        public static TuringLogMatchInfo ResolveSourceMatchInfo(TuringTestConfig cfg)
        {
            var all = ScanAvailableLogs(cfg != null ? cfg.customLogsDir : null);
            if (cfg != null && !string.IsNullOrEmpty(cfg.sourceMatchDir))
            {
                foreach (var item in all)
                    if (string.Equals(item.matchDir, cfg.sourceMatchDir, StringComparison.OrdinalIgnoreCase))
                        return item;
            }
            return all.Count > 0 ? all[0] : null;
        }

        private static TuringTrialSpec[] BuildQueue(TuringTestConfig cfg, TuringLogMatchInfo logInfo)
        {
            var list = new List<TuringTrialSpec>();
            bool hasLog = logInfo != null && File.Exists(logInfo.ticksCsvPath) && File.Exists(logInfo.summaryCsvPath);

            int mapIdx = (cfg.syncSettingsFromLog && hasLog) ? ResolveMapIndex(logInfo.sceneName) : cfg.fallbackMapIndex;
            string sceneName = LR2Session.MapScenes[Mathf.Clamp(mapIdx, 0, LR2Session.MapScenes.Length - 1)];
            GameModeType mode = (cfg.syncSettingsFromLog && hasLog) ? ResolveGameMode(logInfo.modeName) : (GameModeType)Mathf.Clamp(cfg.fallbackModeIndex, 0, 3);
            int participants = (cfg.syncSettingsFromLog && hasLog) ? logInfo.participantCount : cfg.fallbackBotCount;
            if (!hasLog)
                Debug.LogWarning("[LR2 Turing] No human telemetry log found: every \"human playback\" trial runs a human-fitted bot instead, " +
                                 "so this session has no real human to detect. Point the Turing tab at a folder with Ticks/Summary CSVs.");
            int wepIdx = hasLog ? logInfo.primaryWeaponIndex : LR2Session.SelectedPrimaryWeapon;
            int scpIdx = hasLog ? logInfo.opticIndex : LR2Session.SelectedPrimaryScope;

            TuringTrialSpec MakeSpec(TuringTrialSource src, bool isPractice, float dur, int diff) => new TuringTrialSpec
            {
                isPractice = isPractice,
                source = src == TuringTrialSource.HumanLogPlayback && !hasLog ? TuringTrialSource.HumanBot : src,
                logMatchDir = hasLog ? logInfo.matchDir : "",
                ticksCsvPath = hasLog ? logInfo.ticksCsvPath : "",
                eventsCsvPath = hasLog ? logInfo.eventsCsvPath : "",
                summaryCsvPath = hasLog ? logInfo.summaryCsvPath : "",
                metaJsonPath = hasLog ? logInfo.metaJsonPath : "",
                humanActorId = hasLog ? logInfo.humanActorId : 1,
                sceneName = sceneName,
                mapIndex = mapIdx,
                mode = mode,
                durationSeconds = dur,
                participantCount = Mathf.Clamp(participants, 2, 12),
                humanSubtype = cfg.humanBotSubtype,
                difficulty = diff,
                llmMode = cfg.llmMode,
                weaponIndex = wepIdx,
                scopeIndex = scpIdx,
                clipStartMode = cfg.clipStartMode
            };

            if (cfg.practiceEnabled)
            {
                var p1 = MakeSpec(hasLog ? TuringTrialSource.HumanLogPlayback : TuringTrialSource.HumanBot, true, cfg.practiceHumanSeconds, cfg.humanBotDifficulty);
                // Review G-F7: without a log p1 is a bot, so calling it real human taught the wrong calibration.
                p1.blindLabel = hasLog ? "PRACTICE 1/2 · REAL HUMAN PLAYBACK (LABELED)" : "PRACTICE 1/2 · HUMAN-FITTED BOT (NO HUMAN LOG FOUND)";
                list.Add(p1);

                var p2 = MakeSpec(TuringTrialSource.DumbBot, true, cfg.practiceDumbSeconds, cfg.dumbBotDifficulty);
                p2.blindLabel = "PRACTICE 2/2 · DUMB BOT BASELINE (LABELED)";
                list.Add(p2);
            }

            var mains = new List<TuringTrialSpec>();
            for (int i = 0; i < cfg.humanPlaybackTrials; i++)
                mains.Add(MakeSpec(hasLog ? TuringTrialSource.HumanLogPlayback : TuringTrialSource.HumanBot, false, cfg.mainTrialSeconds, cfg.humanBotDifficulty));
            for (int i = 0; i < cfg.humanBotTrials; i++)
                mains.Add(MakeSpec(TuringTrialSource.HumanBot, false, cfg.mainTrialSeconds, cfg.humanBotDifficulty));
            for (int i = 0; i < cfg.llmBotTrials; i++)
                mains.Add(MakeSpec(TuringTrialSource.LlmBot, false, cfg.mainTrialSeconds, cfg.llmDifficulty));
            for (int i = 0; i < cfg.dumbBotTrials; i++)
                mains.Add(MakeSpec(TuringTrialSource.DumbBot, false, cfg.mainTrialSeconds, cfg.dumbBotDifficulty));

            if (mains.Count == 0)
                mains.Add(MakeSpec(TuringTrialSource.HumanBot, false, cfg.mainTrialSeconds, cfg.humanBotDifficulty));

            // 12-11: bot trials from recorded matches, so every trial is a replay (loops, moments, nothing live vs replayed)
            if (cfg.botTrials == TuringBotTrialSource.Recorded)
            {
                var recs = ScanBotRecordings(cfg);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var sp in mains)
                    if (sp.source != TuringTrialSource.HumanLogPlayback) UseRecording(sp, recs, used, hasLog ? logInfo.sceneName : "", mode);
                for (int i = 0; i < list.Count; i++)
                    if (list[i].source != TuringTrialSource.HumanLogPlayback) UseRecording(list[i], recs, used, hasLog ? logInfo.sceneName : "", mode);
            }
            bool allReplay = true;
            foreach (var sp in mains) if (!IsReplayTrial(sp)) allReplay = false;
            if (allReplay)
            {
                // the same kinds of moment for every source: each source group walks the cycle from one shared offset
                int offset = UnityEngine.Random.Range(0, TuringMoments.Cycle.Length);
                var perGroup = new Dictionary<string, int>();
                foreach (var sp in mains)
                {
                    string g = sp.source + "/" + sp.humanSubtype;
                    perGroup.TryGetValue(g, out int k);
                    perGroup[g] = k + 1;
                    sp.moment = TuringMoments.ForIndex(cfg.moments, k + offset);
                    sp.clipStartMode = TuringMoments.StartMode(cfg.moments);
                }
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].moment = TuringMoments.ForIndex(cfg.moments, offset);
                    list[i].clipStartMode = TuringMoments.StartMode(cfg.moments);
                }
            }
            else if (cfg.botTrials == TuringBotTrialSource.Recorded)
            {
                Debug.LogWarning("[LR2 Turing] Some bot types have no recorded match, so they play live: moments and loops are off " +
                                 "for this session (every trial must be shown the same way).");
            }

            if (cfg.randomizeMainOrder && mains.Count > 1)
            {
                for (int i = mains.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    (mains[i], mains[j]) = (mains[j], mains[i]);
                }
            }

            for (int i = 0; i < mains.Count; i++)
            {
                mains[i].mainOrdinal = i + 1;
                string alphaTag = i < 26 ? ((char)('A' + i)).ToString() : $"S{i + 1}";
                mains[i].blindLabel = cfg.blindHideIdentity
                    ? $"BLIND TRIAL {i + 1}/{mains.Count} · SUBJECT {alphaTag}"
                    : $"TRIAL {i + 1}/{mains.Count} · {DescribeSource(mains[i])}";
                list.Add(mains[i]);
            }

            for (int i = 0; i < list.Count; i++) list[i].trialIndex = i;
            return list.ToArray();
        }

        /// <summary>A recorded bot from a logged match (bench runs or the player's own matches).</summary>
        public class BotRecording
        {
            public string matchDir, ticksCsvPath, eventsCsvPath, summaryCsvPath, metaJsonPath, sceneName, modeName, archetype;
            public int botId, participantCount;
            public float durationSeconds;
            public bool fromBench;   // under a BotRecordings folder: a bench run of the current fit, copied with the build
        }

        /// <summary>HumanLike and HumanFitted run the same developer fit, so one stands in for the other when a kind has no recording.</summary>
        private static bool IsHumanFamily(string archetype) =>
            string.Equals(archetype, "HumanLike", StringComparison.OrdinalIgnoreCase)
            || string.Equals(archetype, "HumanFitted", StringComparison.OrdinalIgnoreCase);

        private static string ArchetypeFor(TuringTrialSpec s) =>
            s.source == TuringTrialSource.DumbBot ? "DumbRobotic"
            : s.source == TuringTrialSource.LlmBot ? "LlmEnhanced"
            : s.humanSubtype == HumanBotSubtype.Research ? "HumanLike" : "HumanFitted";

        /// <summary>Recorded bots in every log folder: the bot-recordings folder (bench runs copied with the build), the
        /// custom folder and the logs root (the player's own matches hold HumanLike, LLM and Dumb opponents).</summary>
        public static List<BotRecording> ScanBotRecordings(TuringTestConfig cfg)
        {
            var list = new List<BotRecording>();
            var roots = new List<string>();
            void AddRoot(string r)
            {
                if (string.IsNullOrWhiteSpace(r)) return;
                try { string f = Path.GetFullPath(r); if (Directory.Exists(f) && !roots.Contains(f)) roots.Add(f); } catch { }
            }
            string benchRoot = null;
            try { if (cfg != null && !string.IsNullOrWhiteSpace(cfg.botRecordingsDir)) benchRoot = Path.GetFullPath(cfg.botRecordingsDir); } catch { }
            AddRoot(cfg != null ? cfg.botRecordingsDir : null);
            AddRoot(cfg != null ? cfg.customLogsDir : null);
            AddRoot(ExperimentPaths.LogsRoot);
#if UNITY_EDITOR
            AddRoot(@"H:\Unity Projects\Builds\Lead Rush 2\Data\Logs");
#endif
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                string[] metas;
                try { metas = Directory.GetFiles(root, "Meta_*.json", SearchOption.AllDirectories); } catch { continue; }
                foreach (string metaPath in metas)
                {
                    string dir = Path.GetDirectoryName(metaPath);
                    if (string.IsNullOrEmpty(dir) || !seen.Add(dir) || IsUnfinished(dir)) continue;
                    if (dir.IndexOf("TuringTests", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    try
                    {
                        string[] sums = Directory.GetFiles(dir, "Summary_*.csv"), ticks = Directory.GetFiles(dir, "Ticks_*.csv");
                        if (sums.Length == 0 || ticks.Length == 0) continue;
                        string[] evs = Directory.GetFiles(dir, "Events_*.csv");
                        var lines = File.ReadAllLines(sums[0]);
                        if (lines.Length < 2) continue;
                        var h = lines[0].Split(',');
                        int cId = Array.IndexOf(h, "participant_id"), cHum = Array.IndexOf(h, "is_human"), cArch = Array.IndexOf(h, "archetype");
                        if (cId < 0 || cHum < 0 || cArch < 0) continue;
                        var meta = JsonUtility.FromJson<MetaJsonStub>(File.ReadAllText(metaPath)) ?? new MetaJsonStub();
                        int n = 0;
                        for (int i = 1; i < lines.Length; i++) if (!string.IsNullOrWhiteSpace(lines[i])) n++;
                        for (int i = 1; i < lines.Length; i++)
                        {
                            var c = lines[i].Split(',');
                            if (c.Length <= Mathf.Max(cId, Mathf.Max(cHum, cArch)) || c[cHum].Trim() == "1") continue;
                            if (!int.TryParse(c[cId].Trim(), out int pid)) continue;
                            list.Add(new BotRecording
                            {
                                matchDir = dir, ticksCsvPath = ticks[0], eventsCsvPath = evs.Length > 0 ? evs[0] : "", summaryCsvPath = sums[0],
                                metaJsonPath = metaPath, sceneName = string.IsNullOrEmpty(meta.scene) ? "LR2_Saltworks" : meta.scene,
                                modeName = string.IsNullOrEmpty(meta.mode) ? "FreeForAll" : meta.mode, archetype = c[cArch].Trim(),
                                botId = pid, participantCount = Mathf.Clamp(n, 2, 12),
                                durationSeconds = meta.durationSeconds > 1f ? meta.durationSeconds : 120f,
                                fromBench = dir.IndexOf("BotRecordings", StringComparison.OrdinalIgnoreCase) >= 0
                                            || (benchRoot != null && dir.StartsWith(benchRoot, StringComparison.OrdinalIgnoreCase))
                            });
                        }
                    }
                    catch { }
                }
            }
            return list;
        }

        /// <summary>Turns a bot trial into the replay of a recorded bot of that kind: same map and mode as the human log if
        /// one exists, else same mode, else any; a bot is not reused while others are left.</summary>
        private static void UseRecording(TuringTrialSpec sp, List<BotRecording> recs, HashSet<string> used, string scene, GameModeType mode)
        {
            string arch = ArchetypeFor(sp);
            bool human = IsHumanFamily(arch);
            // The exact kind first (bench runs log TOKEY FIT bots as HumanFitted, the player's own matches log HumanLike);
            // TOKEY FIT trials prefer the bench recordings of the current fit, Research trials the player's own matches.
            // Then the other human-like kind, as both run the same developer fit.
            bool wantBench = human && sp.humanSubtype != HumanBotSubtype.Research;
            BotRecording pick = null;
            for (int pref = 0; pref < 4 && pick == null; pref++)
            for (int pass = 0; pass < 6 && pick == null; pass++)
            {
                bool exactOnly = pref < 2 || !human;
                var pool = recs.FindAll(r => (exactOnly ? string.Equals(r.archetype, arch, StringComparison.OrdinalIgnoreCase) : IsHumanFamily(r.archetype))
                    && (pref % 2 == 1 || !human || r.fromBench == wantBench)
                    && (pass >= 3 || !used.Contains(r.matchDir + "#" + r.botId))
                    && (pass % 3 == 2 || ResolveGameMode(r.modeName) == mode)
                    && (pass % 3 != 0 || string.IsNullOrEmpty(scene) || string.Equals(r.sceneName, scene, StringComparison.OrdinalIgnoreCase)));
                if (pool.Count > 0) pick = pool[UnityEngine.Random.Range(0, pool.Count)];
            }
            if (pick == null) { Debug.LogWarning($"[LR2 Turing] No recorded {arch} bot found; that trial plays live."); return; }
            used.Add(pick.matchDir + "#" + pick.botId);
            sp.fromRecording = true;
            sp.recordedArchetype = arch;
            sp.logMatchDir = pick.matchDir;
            sp.ticksCsvPath = pick.ticksCsvPath;
            sp.eventsCsvPath = pick.eventsCsvPath;
            sp.summaryCsvPath = pick.summaryCsvPath;
            sp.metaJsonPath = pick.metaJsonPath;
            sp.humanActorId = pick.botId;
            sp.sceneName = pick.sceneName;
            sp.mapIndex = ResolveMapIndex(pick.sceneName);
            var m = ResolveGameMode(pick.modeName);
            sp.mode = m;
            sp.participantCount = pick.participantCount;
        }

        public static string DescribeSource(TuringTrialSpec spec)
        {
            if (spec == null) return "UNKNOWN";
            switch (spec.source)
            {
                case TuringTrialSource.HumanLogPlayback:
                    return "REAL HUMAN (LOG PLAYBACK)";
                case TuringTrialSource.HumanBot:
                    string sub = spec.humanSubtype == HumanBotSubtype.Research ? "RESEARCH"
                        : spec.humanSubtype == HumanBotSubtype.ProAggressive ? "PRO STYLE" : "TOKEY FIT";
                    return $"HUMAN BOT ({sub} · D{spec.difficulty})";
                case TuringTrialSource.LlmBot:
                    return $"LLM BOT ({spec.llmMode} · D{spec.difficulty})";
                default:
                    return $"DUMB BOT (D{spec.difficulty})";
            }
        }

        public static void LaunchCurrentTrial()
        {
            var spec = CurrentTrial;
            if (spec == null) return;
            FocalSubject = null;

            MatchSettings template = ResolveTemplateForMode(spec.mode);
            LR2Session.SelectedMapIndex = spec.mapIndex;
            LR2Session.SelectedPrimaryWeapon = spec.weaponIndex;
            LR2Session.SelectedPrimaryScope = spec.scopeIndex;

            ModeRuleConfig rc = LR2Session.LoadModeRules(template);
            rc.scoreLimit = 999;
            _replayMissing = IsReplayTrial(spec) && (string.IsNullOrEmpty(spec.ticksCsvPath) || !File.Exists(spec.ticksCsvPath));
            if (_replayMissing) Debug.LogWarning($"[LR2 Turing] Replay files missing for trial {spec.trialIndex}: {spec.ticksCsvPath}");
            // a looping trial ends when it is rated, not on the match clock
            float limit = LoopActive ? spec.durationSeconds + 3600f : Mathf.Max(15f, spec.durationSeconds);
            rc.timeLimitSeconds = limit;
            rc.respawnDelay = 1.5f;
            rc.spawnOrbs = false;

            SkirmishSetup.Bots.Clear();
            if (!IsReplayTrial(spec))
            {
                int totalBots = Mathf.Clamp(spec.participantCount, 2, 12);
                bool teams = spec.mode == GameModeType.TeamDeathmatch || spec.mode == GameModeType.CaptureTheFlag;
                BotArchetype arch = spec.source == TuringTrialSource.DumbBot ? BotArchetype.DumbRobotic
                    : spec.source == TuringTrialSource.LlmBot ? BotArchetype.LlmEnhanced
                    : (spec.humanSubtype == HumanBotSubtype.Research ? BotArchetype.HumanLike : BotArchetype.HumanFitted);

                for (int i = 0; i < totalBots; i++)
                {
                    TeamId t = !teams ? TeamId.None : (i % 2 == 0 ? TeamId.Alpha : TeamId.Bravo);
                    SkirmishSetup.Bots.Add(new SkirmishBot
                    {
                        archetype = arch,
                        humanSubtype = spec.humanSubtype,
                        difficulty = spec.difficulty,
                        team = t
                    });
                }
                LLMCommanderConfig.ExperimentModeOverride = spec.source == TuringTrialSource.LlmBot ? spec.llmMode : LlmIntegrationMode.Off;
            }
            else
            {
                LLMCommanderConfig.ExperimentModeOverride = LlmIntegrationMode.Off;
            }

            SkirmishSetup.Mode = spec.mode;
            SkirmishSetup.PlayerSpectates = true;
            SkirmishSetup.PlayerTeam = TeamId.None;
            SkirmishSetup.BlindMode = !spec.isPractice && ActiveConfig != null && ActiveConfig.blindHideIdentity;
            SkirmishSetup.Active = true;

            // review: the trial's rules (loop clock, score 999) are used for this match only, never kept as the player's
            LR2Session.PrepareMatchWithTemporaryRules(template, spec.mode, rc);
            if (LR2Session.PendingSettings != null)
            {
                LR2Session.PendingSettings.mode = spec.mode;
                LR2Session.PendingSettings.countdownSeconds = 0f;
                LR2Session.PendingSettings.timeLimitSeconds = limit;
                LR2Session.PendingSettings.scoreLimit = 999;
            }

            if (_launchScene != null)
            {
                _launchScene(template);
                _launchScene = null; // subsequent trials load directly
            }
            else
            {
                SceneManager.LoadScene(LR2Session.CurrentMapScene);
            }
        }

        private static MatchSettings ResolveTemplateForMode(GameModeType mode)
        {
            if (_cachedTemplates.TryGetValue(mode, out var c) && c != null) return c;
            if (_templateResolver != null)
            {
                try
                {
                    var live = _templateResolver(mode);
                    if (live != null) { _cachedTemplates[mode] = live; return live; }
                }
                catch { }
            }
            return MatchManager.Instance != null ? MatchManager.Instance.Settings : null;
        }

        /// <summary>Records rating and advances. Returns true if the Final Reveal Scorecard should now display instead of loading another match.</summary>
        public static bool RecordRatingAndAdvance(TuringTrialRating rating)
        {
            var spec = CurrentTrial;
            if (spec != null && rating != null && !spec.isPractice)
            {
                bool truthIsHuman = spec.source == TuringTrialSource.HumanLogPlayback;
                rating.trialIndex = spec.trialIndex;
                rating.blindLabel = spec.blindLabel;
                rating.isPractice = false;
                rating.trueSource = spec.source;
                rating.trueSubtype = spec.humanSubtype;
                rating.trueDifficulty = spec.difficulty;
                rating.trueLlmMode = spec.llmMode;
                rating.correct = rating.guessedHuman == truthIsHuman;
                rating.fromRecording = spec.fromRecording;
                if (string.IsNullOrEmpty(rating.moment))
                    rating.moment = !SessionAllReplay ? spec.clipStartMode.ToString()
                        : spec.clipStartMode == TuringClipStartMode.Beginning ? "MATCH START"
                        : spec.clipStartMode == TuringClipStartMode.Random ? "RANDOM"
                        : TuringMoments.Shown(spec.moment, LR2.World.TelemetryMatchReplayer.Instance);
                Ratings.Add(rating);
            }

            CurrentTrialIndex++;
            if (CurrentTrialIndex >= Queue.Length)
            {
                ExportResults();
                IsScorecardReady = true;
                return true;
            }

            LaunchCurrentTrial();
            return false;
        }

        public static TuringScorecardSummary ComputeScorecard()
        {
            var s = new TuringScorecardSummary();
            float sumH = 0f, sumHB = 0f, sumLB = 0f, sumDB = 0f;
            int cntH = 0, cntHB = 0, cntLB = 0, cntDB = 0;

            foreach (var r in Ratings)
            {
                if (r.isPractice) continue;
                s.mainTrialCount++;
                if (r.correct) s.correctCount++;
                if (r.trueSource == TuringTrialSource.HumanLogPlayback)
                {
                    s.humanTotal++;
                    if (r.guessedHuman) s.humanRecalled++;
                    sumH += r.humanLikeness0to100;
                    cntH++;
                }
                else
                {
                    s.botTotal++;
                    if (!r.guessedHuman) s.botDetected++;
                    switch (r.trueSource)
                    {
                        case TuringTrialSource.HumanBot:
                            s.humanBotTotal++;
                            if (r.guessedHuman) s.humanBotFooled++;
                            sumHB += r.humanLikeness0to100;
                            cntHB++;
                            break;
                        case TuringTrialSource.LlmBot:
                            s.llmBotTotal++;
                            if (r.guessedHuman) s.llmBotFooled++;
                            sumLB += r.humanLikeness0to100;
                            cntLB++;
                            break;
                        case TuringTrialSource.DumbBot:
                            s.dumbBotTotal++;
                            if (r.guessedHuman) s.dumbBotFooled++;
                            sumDB += r.humanLikeness0to100;
                            cntDB++;
                            break;
                    }
                }
            }

            if (s.mainTrialCount > 0) s.overallAccuracyPct = 100f * s.correctCount / s.mainTrialCount;
            if (s.humanTotal > 0) s.humanRecallPct = 100f * s.humanRecalled / s.humanTotal;
            if (s.botTotal > 0) s.botDetectionPct = 100f * s.botDetected / s.botTotal;
            if (s.humanBotTotal > 0) s.humanBotFoolRatePct = 100f * s.humanBotFooled / s.humanBotTotal;
            if (s.llmBotTotal > 0) s.llmBotFoolRatePct = 100f * s.llmBotFooled / s.llmBotTotal;
            if (s.dumbBotTotal > 0) s.dumbBotFoolRatePct = 100f * s.dumbBotFooled / s.dumbBotTotal;
            if (cntH > 0) s.meanLikenessHuman = sumH / cntH;
            if (cntHB > 0) s.meanLikenessHumanBot = sumHB / cntHB;
            if (cntLB > 0) s.meanLikenessLlmBot = sumLB / cntLB;
            if (cntDB > 0) s.meanLikenessDumbBot = sumDB / cntDB;
            return s;
        }

        private static void ExportResults()
        {
            try
            {
                Directory.CreateDirectory(SessionDirPath);
                string tag = $"{SessionNumId}_{RunId}";
                ExportedCsvPath = Path.Combine(SessionDirPath, $"TuringRatings_{tag}.csv");
                ExportedJsonPath = Path.Combine(SessionDirPath, $"TuringSummary_{tag}.json");

                var sb = new StringBuilder();
                sb.AppendLine("trial_index,blind_label,true_source,true_subtype,true_difficulty,true_llm_mode,guessed_human,correct,human_likeness_0_100,confidence_1_5,watched_seconds,cue_tags,notes,loop_passes,moment,from_recording");
                foreach (var r in Ratings)
                {
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},\"{1}\",{2},{3},{4},{5},{6},{7},{8:0.0},{9},{10:0.0},\"{11}\",\"{12}\",{13},{14},{15}",
                        r.trialIndex,
                        EscapeCsv(r.blindLabel),
                        r.trueSource,
                        r.trueSubtype,
                        r.trueDifficulty,
                        r.trueLlmMode,
                        r.guessedHuman ? 1 : 0,
                        r.correct ? 1 : 0,
                        r.humanLikeness0to100,
                        r.confidence1to5,
                        r.watchedSeconds,
                        EscapeCsv(r.cueTags),
                        EscapeCsv(r.notes),
                        r.loopPasses,
                        r.moment,
                        r.fromRecording ? 1 : 0));
                }
                File.WriteAllText(ExportedCsvPath, sb.ToString(), new UTF8Encoding(true));

                var sc = ComputeScorecard();
                var summary = new TuringSummaryExport
                {
                    sessionId = SessionNumId,
                    runId = RunId,
                    completedUtc = DateTime.UtcNow.ToString("o"),
                    config = ActiveConfig,
                    scorecard = sc,
                    ratings = new List<TuringTrialRating>(Ratings)
                };
                File.WriteAllText(ExportedJsonPath, JsonUtility.ToJson(summary, true), Encoding.UTF8);
                ExperimentPaths.AdvanceSessionId(SessionNumId);
                JustCompletedSummary = $"TURING TEST COMPLETE (#{SessionNumId}_{RunId}) · ACC {sc.overallAccuracyPct:0}% · HUMAN-BOT FOOL RATE {sc.humanBotFoolRatePct:0}% · {ExportedCsvPath}";
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LR2 Turing] Export failed: {ex.Message}");
            }
        }

        public static void RestartSession()
        {
            if (ActiveConfig == null) { AbortSession(); return; }
            var cfg = ActiveConfig.Clone();
            StartSession(cfg, _templateResolver, null);
        }

        public static void ReturnToMenu()
        {
            ClearSessionState();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Application.CanStreamedLevelBeLoaded(LR2Session.MenuScene))
                SceneManager.LoadScene(LR2Session.MenuScene);
        }

        public static void AbortSession()
        {
            if (IsSessionActive && !IsScorecardReady && Ratings.Count > 0)
                ExportResults();
            else if (IsSessionActive && !IsScorecardReady)
            {
                JustCompletedSummary = $"TURING TEST ENDED EARLY ({Ratings.Count} RATED)";
                try
                {
                    if (!string.IsNullOrEmpty(SessionDirPath) && Directory.Exists(SessionDirPath)
                        && Directory.GetFileSystemEntries(SessionDirPath).Length == 0)
                        Directory.Delete(SessionDirPath, false);
                }
                catch { }
            }
            ReturnToMenu();
        }

        public static void ClearSessionState()
        {
            IsSessionActive = false;
            IsScorecardReady = false;
            FocalSubject = null;
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.Active = false;
            LLMCommanderConfig.ExperimentModeOverride = null;
            LR2Session.ActiveSettings = null;
            Queue = Array.Empty<TuringTrialSpec>();
            CurrentTrialIndex = 0;
        }

        private static string EscapeCsv(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("\"", "\"\"");

        private static string CleanSlug(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s.Trim())
                sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            return sb.Length > 0 ? sb.ToString() : "preset";
        }
    }
}
