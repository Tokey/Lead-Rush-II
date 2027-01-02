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
        public int schema;            // of the match log; 0 = before it was written down
        public string build = "";     // the build that recorded it
        public bool hasPose;          // recorded with full-body poses
        public string gun = "", botGun = "";     // what the person and the bots of that match carried, as they are seen
        /// <summary>The bots of a match all have the same gun, so a person with another gun or sight is known by it in every clip.</summary>
        public bool GunGivesAway => botGun.Length > 0 && gun != botGun;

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
        public LlmIntegrationMode llmMode = LlmIntegrationMode.Person;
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
        public LlmIntegrationMode llmMode = LlmIntegrationMode.Person;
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
        // the recording this trial plays
        public float matchSeconds;
        public int recordingSchema;
        public string recordingBuild = "";
        public bool recordingHasPose;
        // the clip shows the weather and the light of its match (else those a match begins with)
        public bool matchWeather;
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
        // which clip was judged: match folder (below the logs folder), participant_id, match time it starts at, how it was replayed
        public string matchDir = "";
        public int actorId = -1;
        public float clipStartSeconds = -1f;
        public float clipSeconds;
        public bool fromPoseLog;
        public string recordingBuild = "";
        public int recordingSchema;
        public string testBuild = "";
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
        /// <summary>A live trial never spawns fewer than two.</summary>
        public const int MinParticipants = 2, MaxFallbackParticipants = 10;

        [Serializable]
        private class MetaJsonStub
        {
            public string scene = "";
            public string mode = "";
            public string label = "";
            public float durationSeconds = 120f;
            public int schemaVersion = 0;               // filled by JsonUtility
            public int specialWeapons = 0;              // B429: not in older recordings, which had none
            public string buildVersion = "";
            public BuildStub build = new BuildStub();   // from schema 7 on

            public string BuildName => build == null || string.IsNullOrEmpty(build.commit) ? buildVersion : build.Name;
        }

        [Serializable]
        private class BuildStub
        {
            public string commit = "";
            public bool dirty = false;
            public string diffHash = "";

            /// <summary>The commit, and after a + the change on top of it.</summary>
            public string Name => string.IsNullOrEmpty(commit) ? ""
                : Short(commit, 10) + (dirty ? "+" + Short(diffHash, 6) : "");
            private static string Short(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length > n ? s.Substring(0, n) : s;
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
            MatchManager.NetNoSuddenDeath = false;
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
                        // 12-22: Commander was the default, so in a draft from before it is nobody's choice; once only, presets keep theirs
                        if (PlayerPrefs.GetInt("LR2.v21.LlmPersonTuringDraft", 0) == 0)
                        {
                            PlayerPrefs.SetInt("LR2.v21.LlmPersonTuringDraft", 1);
                            if (cfg.llmMode == LlmIntegrationMode.Commander) { cfg.llmMode = LlmIntegrationMode.Person; SaveDraft(cfg); }
                        }
                        return cfg;
                    }
                }
                catch { }
            }
            PlayerPrefs.SetInt("LR2.v21.LlmPersonTuringDraft", 1);      // no draft from before: a Commander in the one made now is somebody's choice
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
            cfg.fallbackMapIndex = Mathf.Clamp(cfg.fallbackMapIndex, 0, LR2Session.MapScenes.Length - 1);
            if (!LR2Session.IsCombatMap(cfg.fallbackMapIndex)) cfg.fallbackMapIndex = 0;
            cfg.fallbackModeIndex = Mathf.Clamp(cfg.fallbackModeIndex, 0, 3);
            cfg.fallbackBotCount = Mathf.Clamp(cfg.fallbackBotCount, MinParticipants, MaxFallbackParticipants);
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
            try { AddRoot(ExperimentPaths.LogsRoot); } catch (Exception) { }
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
                string weaponName = LR2Session.WeaponName(weaponIdx);
                int scopeIdx = 1;
                string opticName = LR2Session.ScopeNames[scopeIdx];
                bool suppressed = false, found = false;
                string botGun = "";
                // the study's bots and replay know the standard guns only
                bool specialGuns = meta.specialWeapons != 0 && UsedSpecialGun(eventsPath);
                if (specialGuns && !anySeat) return null;

                using (var sr = new StreamReader(ticksPath))
                {
                    string hdr = sr.ReadLine();
                    if (!string.IsNullOrEmpty(hdr))
                    {
                        var tCols = hdr.Split(',');
                        int tPid = Array.IndexOf(tCols, "participant_id");
                        int tWep = Array.IndexOf(tCols, "weapon");
                        int tOpt = Array.IndexOf(tCols, "optic");
                        int tSup = Array.IndexOf(tCols, "is_suppressed");
                        for (int k = 0; k < 600 && !sr.EndOfStream; k++)
                        {
                            string line = sr.ReadLine();
                            if (string.IsNullOrEmpty(line)) continue;
                            var vals = line.Split(',');
                            if (tPid < 0 || vals.Length <= tPid || !int.TryParse(vals[tPid], out int pid)) continue;
                            if (pid != humanId)
                            {
                                if (botGun.Length == 0 && tWep >= 0 && tWep < vals.Length && !string.IsNullOrWhiteSpace(vals[tWep]))
                                    botGun = GunName(MapWeaponIndex(vals[tWep]), MapScopeIndex(tOpt >= 0 && tOpt < vals.Length ? vals[tOpt] : ""), false);
                            }
                            else if (!found)
                            {
                                found = true;
                                if (tWep >= 0 && tWep < vals.Length && !string.IsNullOrWhiteSpace(vals[tWep]))
                                {
                                    weaponIdx = MapWeaponIndex(vals[tWep]);
                                    weaponName = LR2Session.WeaponName(weaponIdx);
                                }
                                if (tOpt >= 0 && tOpt < vals.Length && !string.IsNullOrWhiteSpace(vals[tOpt]))
                                {
                                    scopeIdx = MapScopeIndex(vals[tOpt]);
                                    opticName = LR2Session.ScopeNames[scopeIdx];
                                }
                                suppressed = tSup >= 0 && tSup < vals.Length && vals[tSup].Trim() == "1";
                            }
                            if (found && botGun.Length > 0) break;
                        }
                    }
                }

                // nor the roster's: a session puts an AK-12 in the hands instead
                if (weaponIdx >= LR2Session.ClassicWeaponCount)
                {
                    if (!anySeat) return null;
                    specialGuns = true;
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
                    lastWriteUtcTicks = File.GetLastWriteTimeUtc(metaPath).Ticks,
                    schema = meta.schemaVersion,
                    build = meta.BuildName,
                    hasPose = LR2.World.PoseReplayDriver.PosePathFor(ticksPath) != null,
                    gun = GunName(weaponIdx, scopeIdx, suppressed) + (specialGuns ? " (SPECIAL GUNS: REPLAY NOT SUPPORTED)" : ""),
                    botGun = botGun
                };
            }
            catch
            {
                return null;
            }
        }

        private static bool UsedSpecialGun(string eventsPath)
        {
            if (string.IsNullOrEmpty(eventsPath) || !File.Exists(eventsPath)) return false;
            foreach (string line in File.ReadLines(eventsPath))
            {
                if (line.IndexOf("LR2_Special_", StringComparison.Ordinal) >= 0) return true;     // the object's name (a weapon switch)
                foreach (string name in LR2.Weapons.Special.LR2SpecialWeapons.ShortNames)
                    if (line.IndexOf(name, StringComparison.Ordinal) >= 0) return true;           // the short name (a hit)
            }
            return false;
        }

        private static string GunName(int weapon, int scope, bool suppressed) =>
            $"{LR2Session.WeaponName(weapon)} + {LR2Session.ScopeNames[scope]}" + (suppressed ? " + SUPPRESSOR" : "");

        public static int MapWeaponIndex(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 1;
            string s = raw.ToUpperInvariant();
            for (int i = 0; i < LR2.Weapons.Special.LR2SpecialWeapons.ShortNames.Length; i++)
                if (s.Contains(LR2.Weapons.Special.LR2SpecialWeapons.ShortNames[i])
                    || s.Contains("SPECIAL_" + ((LR2.Weapons.Special.SpecialWeaponKind)(i + 1)).ToString().ToUpperInvariant()))
                    return LR2.Weapons.Special.LR2SpecialWeapons.FirstPrimaryIndex + i;
            for (int i = 0; i < LR2.Weapons.Roster.LR2RosterGuns.Count; i++)
                if (s.Contains(LR2.Weapons.Roster.LR2RosterGuns.Names[i])) return LR2.Weapons.Roster.LR2RosterGuns.FirstPrimaryIndex + i;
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
            // a recording of a match in the run-time trial of Manhattan carries LR2_AimLab and replays only with -lr2City
            Debug.LogWarning($"[LR2] No map named '{sceneName}' in this build: {LR2Session.MapScenes[0]} is loaded instead");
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

            // RUN AGAIN has no scene launcher: a second round prefers clips the first one did not show
            if (launchScene != null) LR2.World.TelemetryMatchReplayer.ForgetShownClips();
            ActiveConfig = cfg.Clone();
            Ratings.Clear();
            IsScorecardReady = false;
            FocalSubject = null;
            ExportedCsvPath = "";
            ExportedJsonPath = "";

            TuringLogMatchInfo logInfo = ResolveSourceMatchInfo(cfg);
            if (logInfo != null) ActiveConfig.sourceMatchDir = logInfo.matchDir;   // the results say whose match it was, picked by hand or not
            Queue = BuildQueue(ActiveConfig, logInfo, ActiveConfig.botTrials == TuringBotTrialSource.Recorded ? ScanBotRecordings(ActiveConfig) : null);
            SessionAllReplay = true;
            foreach (var q in Queue) if (!q.isPractice && !IsReplayTrial(q)) SessionAllReplay = false;
            if (Queue.Length == 0)
            {
                Debug.LogWarning("[LR2 Turing] No trials configured.");
                return;
            }

            SessionNumId = ExperimentPaths.PeekNextSessionId();
            RunId = ExperimentPaths.NewRunId();
            string folder = $"{SessionNumId}_Turing_{RunId}";
            try { SessionDirPath = Path.Combine(TuringLogsRoot, folder); Directory.CreateDirectory(SessionDirPath); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // the folder of the game cannot be written: the answers go into the user's profile, as the log of a match does
                SessionDirPath = Path.Combine(Application.persistentDataPath, "Data", "Logs", "TuringTests", folder);
                Directory.CreateDirectory(SessionDirPath);
            }

            CurrentTrialIndex = 0;
            IsSessionActive = true;
            JustCompletedSummary = "";
            Application.quitting -= ExportUnfinished;
            Application.quitting += ExportUnfinished;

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

        /// <summary>The trials of a session. <paramref name="recs"/>: the recorded bots; null = bots play live.
        /// <paramref name="preview"/>: only asked what they would be (the setup page), so nothing goes to the log.</summary>
        private static TuringTrialSpec[] BuildQueue(TuringTestConfig cfg, TuringLogMatchInfo logInfo, List<BotRecording> recs, bool preview = false)
        {
            var list = new List<TuringTrialSpec>();
            bool hasLog = logInfo != null && File.Exists(logInfo.ticksCsvPath) && File.Exists(logInfo.summaryCsvPath);

            int mapIdx = (cfg.syncSettingsFromLog && hasLog) ? ResolveMapIndex(logInfo.sceneName) : cfg.fallbackMapIndex;
            string sceneName = LR2Session.MapScenes[Mathf.Clamp(mapIdx, 0, LR2Session.MapScenes.Length - 1)];
            GameModeType mode = (cfg.syncSettingsFromLog && hasLog) ? ResolveGameMode(logInfo.modeName) : (GameModeType)Mathf.Clamp(cfg.fallbackModeIndex, 0, 3);
            int participants = (cfg.syncSettingsFromLog && hasLog) ? logInfo.participantCount : cfg.fallbackBotCount;
            if (!hasLog && !preview)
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
                clipStartMode = cfg.clipStartMode,
                matchSeconds = hasLog ? logInfo.durationSeconds : 0f,
                recordingSchema = hasLog ? logInfo.schema : 0,
                recordingBuild = hasLog ? logInfo.build : "",
                recordingHasPose = hasLog && logInfo.hasPose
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
            if (recs != null)
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var person = hasLog ? logInfo : null;
                foreach (var sp in mains)
                    if (sp.source != TuringTrialSource.HumanLogPlayback) UseRecording(sp, recs, used, person, mode, preview);
                for (int i = 0; i < list.Count; i++)
                    if (list[i].source != TuringTrialSource.HumanLogPlayback) UseRecording(list[i], recs, used, person, mode, preview);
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
                // one length for all: a clip cut short by its match would stand out
                float fits = cfg.mainTrialSeconds;
                foreach (var sp in mains)
                    if (sp.matchSeconds > 1f) fits = Mathf.Min(fits, Mathf.Max(15f, Mathf.Floor(sp.matchSeconds * ClipShareOfMatch / 5f) * 5f));
                foreach (var sp in mains) sp.durationSeconds = fits;
            }
            else if (recs != null && !preview)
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
            public string matchDir, ticksCsvPath, eventsCsvPath, summaryCsvPath, metaJsonPath, sceneName, modeName, archetype, build;
            public int botId, participantCount, schema;
            public float durationSeconds;
            public bool fromBench;   // under a BotRecordings folder: a bench run of the current fit, copied with the build
            public bool hasPose;
        }

        /// <summary>
        /// Recordings that look alike when clips of them follow each other: 2 = with poses and from schema 7 on (every mark, wall
        /// and lamp is logged), 1 = older ones with poses (other guns, whole walls), 0 = without poses, moved again by the game.
        /// </summary>
        public static int RecordingFamily(int schema, bool hasPose) => !hasPose ? 0 : schema >= 7 ? 2 : 1;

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
            try { AddRoot(ExperimentPaths.LogsRoot); } catch (Exception) { }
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
                        bool hasPose = LR2.World.PoseReplayDriver.PosePathFor(ticks[0]) != null;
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
                                            || (benchRoot != null && dir.StartsWith(benchRoot, StringComparison.OrdinalIgnoreCase)),
                                schema = meta.schemaVersion, build = meta.BuildName, hasPose = hasPose
                            });
                        }
                    }
                    catch { }
                }
            }
            return list;
        }

        /// <summary>Turns a bot trial into the replay of a recorded bot of that kind: a bot of the person's own match, else one of a
        /// recording that looks like it, else any. In those: same map and mode as the human log if one exists, else same mode, else
        /// any; a bot is not reused while others are left.</summary>
        private static void UseRecording(TuringTrialSpec sp, List<BotRecording> recs, HashSet<string> used, TuringLogMatchInfo person,
                                         GameModeType mode, bool preview)
        {
            string arch = ArchetypeFor(sp);
            bool human = IsHumanFamily(arch);
            string scene = person != null ? person.sceneName : "";
            int family = person != null ? RecordingFamily(person.schema, person.hasPose) : -1;
            // The exact kind first (bench runs log TOKEY FIT bots as HumanFitted, the player's own matches log HumanLike);
            // TOKEY FIT trials prefer the bench recordings of the current fit, Research trials the player's own matches.
            // Then the other human-like kind, as both run the same developer fit.
            bool wantBench = human && sp.humanSubtype != HumanBotSubtype.Research;
            // The person's own match comes before all: there the map, the weather, the broken walls and the build are the same, so
            // nothing around the soldier tells who he is.
            BotRecording pick = person == null ? null : OneOf(recs.FindAll(r => string.Equals(r.archetype, arch, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.matchDir, person.matchDir, StringComparison.OrdinalIgnoreCase) && !used.Contains(r.matchDir + "#" + r.botId)), person, sp.durationSeconds);
            for (int look = family >= 0 ? 0 : 1; look < 2 && pick == null; look++)
            for (int pref = 0; pref < 4 && pick == null; pref++)
            for (int pass = 0; pass < 6 && pick == null; pass++)
            {
                bool exactOnly = pref < 2 || !human;
                var pool = recs.FindAll(r => (exactOnly ? string.Equals(r.archetype, arch, StringComparison.OrdinalIgnoreCase) : IsHumanFamily(r.archetype))
                    && (look == 1 || RecordingFamily(r.schema, r.hasPose) == family)
                    && (pref % 2 == 1 || !human || r.fromBench == wantBench)
                    && (pass >= 3 || !used.Contains(r.matchDir + "#" + r.botId))
                    && (pass % 3 == 2 || ResolveGameMode(r.modeName) == mode)
                    && (pass % 3 != 0 || string.IsNullOrEmpty(scene) || string.Equals(r.sceneName, scene, StringComparison.OrdinalIgnoreCase))
                    // B426: Manhattan and the later maps are no part of the study; their recordings are drawn only for a trial that asks for that map
                    && (Array.IndexOf(LR2Session.MapScenes, r.sceneName) < LR2Session.ManhattanIndex || r.sceneName == scene));
                pick = OneOf(pool, person, sp.durationSeconds);
            }
            if (pick == null)
            {
                if (!preview) Debug.LogWarning($"[LR2 Turing] No recorded {arch} bot found; that trial plays live.");
                return;
            }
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
            sp.matchSeconds = pick.durationSeconds;
            sp.recordingSchema = pick.schema;
            sp.recordingBuild = pick.build;
            sp.recordingHasPose = pick.hasPose;
        }

        /// <summary>A random one of them; if there are any, one recorded like the person's match, long enough for the clip, by the same build.</summary>
        private static BotRecording OneOf(List<BotRecording> pool, TuringLogMatchInfo person, float seconds)
        {
            void Prefer(Predicate<BotRecording> which)
            {
                var some = pool.FindAll(which);
                if (some.Count > 0) pool = some;
            }
            if (pool.Count == 0) return null;
            if (person != null) Prefer(r => r.hasPose == person.hasPose && r.schema == person.schema);
            Prefer(r => r.durationSeconds * ClipShareOfMatch >= seconds);
            if (person != null) Prefer(r => string.Equals(r.build, person.build, StringComparison.Ordinal));
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        /// <summary>How much of its match a clip may last. It leaves out the wait after each death, so it needs more of the log than that.</summary>
        private const float ClipShareOfMatch = 0.7f;

        /// <summary>What the setup page has to say about the clips of this session: where it falls back to something else than one
        /// match with every kind of bot in it. Empty when it does not.</summary>
        public static string SetupNote(TuringTestConfig cfg, TuringLogMatchInfo person, List<BotRecording> recs)
        {
            if (cfg == null || person == null) return "";   // the page says so itself
            if (cfg.botTrials != TuringBotTrialSource.Recorded || recs == null)
                return "THE BOTS PLAY LIVE AND THE PERSON IS REPLAYED: ONE CAN TELL THEM APART BY THAT.";
            int bots = 0, elsewhere = 0, unlike = 0, live = 0;
            float seconds = cfg.mainTrialSeconds;
            int family = RecordingFamily(person.schema, person.hasPose);
            var lives = new List<string>();
            foreach (var sp in BuildQueue(cfg, person, recs, preview: true))
            {
                if (sp.isPractice) continue;
                seconds = Mathf.Min(seconds, sp.durationSeconds);
                if (sp.source == TuringTrialSource.HumanLogPlayback) continue;
                bots++;
                if (!sp.fromRecording)
                {
                    live++;
                    string kind = sp.source == TuringTrialSource.DumbBot ? "DUMB" : sp.source == TuringTrialSource.LlmBot ? "LLM" : "HUMAN-LIKE";
                    if (!lives.Contains(kind)) lives.Add(kind);
                    continue;
                }
                if (RecordingFamily(sp.recordingSchema, sp.recordingHasPose) != family) unlike++;
                else if (!string.Equals(sp.logMatchDir, person.matchDir, StringComparison.OrdinalIgnoreCase)) elsewhere++;
            }
            var notes = new List<string>();
            if (person.GunGivesAway) notes.Add($"THE PERSON CARRIES {person.gun}, THE BOTS {person.botGun}: THAT GIVES HIM AWAY.");
            if (live > 0) notes.Add($"NO RECORDED {string.Join(" OR ", lives)} BOT: {live} OF {bots} BOT TRIALS PLAY LIVE, SO NO CLIP LOOPS AND NO MOMENT IS CHOSEN.");
            if (unlike > 0) notes.Add($"{unlike} OF {bots} BOT CLIPS COME FROM {(family == 2 ? "OLDER" : "OLDER OR NEWER")} RECORDINGS AND CAN LOOK DIFFERENT.");
            if (elsewhere > 0) notes.Add($"{elsewhere} OF {bots} BOT CLIPS COME FROM ANOTHER MATCH.");
            if (live + unlike + elsewhere > 0 || person.GunGivesAway)
                notes.Add($"BEST: ONE NEW MATCH WITH A PERSON AND EVERY KIND OF BOT IN IT{(person.GunGivesAway ? ", PLAYED WITH THE GUN AND SIGHT OF THE BOTS" : "")}.");
            else if (family < 2) notes.Add("THIS MATCH IS FROM AN OLDER BUILD: BROKEN WALLS, LAMPS AND WEATHER ARE NOT IN ITS LOG.");
            if (seconds < cfg.mainTrialSeconds - 0.5f) notes.Add($"CLIPS LAST {seconds:0} SEC: THE SHORTEST MATCH HOLDS NO MORE.");
            return string.Join(" ", notes);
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
            // all clips of a session or none, live trials included: they begin a match each and have the weather of its start
            spec.matchWeather = Array.TrueForAll(Queue, s => IsReplayTrial(s) && LR2.World.TelemetryMatchReplayer.LogsWeather(s.metaJsonPath));

            MatchSettings template = ResolveTemplateForMode(spec.mode);
            PlayerPicks.PutAside();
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
            rc.respawnDelay = LR2.World.TelemetryMatchReplayer.DeadViewSeconds;   // replayed clips show a dead soldier for the same time
            rc.spawnOrbs = false;
            MatchManager.NetNoSuddenDeath = true;      // a trial ends when its time is up, level scores or not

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
                NoteClip(rating, spec);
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

        /// <summary>Which clip the judge has seen, so that his answer can be set against the log it came from.</summary>
        private static void NoteClip(TuringTrialRating rating, TuringTrialSpec spec)
        {
            rating.testBuild = RunningBuild;
            var replay = LR2.World.TelemetryMatchReplayer.Instance;
            if (!IsReplayTrial(spec) || replay == null) return;
            rating.matchDir = ShortMatchDir(spec.logMatchDir);
            rating.actorId = replay.FocalActorId;
            rating.clipStartSeconds = replay.ClipStartT;
            rating.clipSeconds = replay.ClipDuration;
            rating.fromPoseLog = replay.UsingPoseLog;
            rating.recordingBuild = spec.recordingBuild;
            rating.recordingSchema = spec.recordingSchema;
        }

        /// <summary>The build that runs now, named like the builds of the recordings.</summary>
        public static string RunningBuild
        {
            get
            {
                if (Application.isEditor) return "editor";
                try
                {
                    string name = JsonUtility.FromJson<BuildStub>(LR2.World.TelemetryMeta.BuildJson())?.Name;
                    if (!string.IsNullOrEmpty(name)) return name;
                }
                catch { }
                return Application.version;
            }
        }

        /// <summary>A match folder as the results name it: below the logs folder, or its last two folders. A full path would name the
        /// user of the machine.</summary>
        public static string ShortMatchDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return "";
            string full = dir.Replace('\\', '/').TrimEnd('/');
            string root = ExperimentPaths.LogsRoot.Replace('\\', '/').TrimEnd('/') + "/";
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return full.Substring(root.Length);
            int cut = full.LastIndexOf('/');
            if (cut > 0) cut = full.LastIndexOf('/', cut - 1);
            return cut >= 0 ? full.Substring(cut + 1) : full;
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
                sb.AppendLine("trial_index,blind_label,true_source,true_subtype,true_difficulty,true_llm_mode,guessed_human,correct,human_likeness_0_100,confidence_1_5,watched_seconds,cue_tags,notes,loop_passes,moment,from_recording," +
                              "match_dir,actor_id,clip_start_s,clip_len_s,from_pose_log,rec_build,rec_schema,test_build");
                foreach (var r in Ratings)
                {
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},\"{1}\",{2},{3},{4},{5},{6},{7},{8:0.0},{9},{10:0.0},\"{11}\",\"{12}\",{13},{14},{15},\"{16}\",{17},{18:0.0},{19:0.0},{20},{21},{22},{23}",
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
                        r.fromRecording ? 1 : 0,
                        EscapeCsv(r.matchDir),
                        r.actorId,
                        r.clipStartSeconds,
                        r.clipSeconds,
                        r.fromPoseLog ? 1 : 0,
                        r.recordingBuild,
                        r.recordingSchema,
                        r.testBuild));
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

        /// <summary>QUIT in the pause menu or a closed window: what was rated so far is kept.</summary>
        private static void ExportUnfinished()
        {
            if (IsSessionActive && !IsScorecardReady && Ratings.Count > 0) ExportResults();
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
            MatchManager.NetNoSuddenDeath = false;
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.Active = false;
            LLMCommanderConfig.ExperimentModeOverride = null;
            LR2Session.ActiveSettings = null;
            Queue = Array.Empty<TuringTrialSpec>();
            CurrentTrialIndex = 0;
            PlayerPicks.GiveBack();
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

    /// <summary>
    /// The map, gun, sight and muzzle the player has picked for his own matches. A Turing trial or a studio replay sets them to those
    /// of its recording; they are put aside before the first one and given back after the last. A copy lies in PlayerPrefs, so a game
    /// that was closed in the middle gives them back at its next start.
    /// </summary>
    public static class PlayerPicks
    {
        private const string Key = "LR2.PicksPutAside.v1";

        [Serializable]
        private class Picks { public int map, weapon, scope, muzzle; public int standard = -1; }

        private static Picks s_kept;

        public static void PutAside()
        {
            if (s_kept != null) return;   // the second trial would keep the picks of the first
            s_kept = new Picks
            {
                // the saved values, not SelectedPrimaryWeapon: a session is already on here, and it would give the last classic gun
                map = LR2Session.SelectedMapIndex, weapon = LR2Session.SavedPrimaryWeapon, standard = LR2Session.SelectedStandardWeapon,
                scope = LR2Session.SelectedPrimaryScope, muzzle = LR2Session.SelectedMuzzle
            };
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(s_kept));
            PlayerPrefs.Save();
        }

        public static void GiveBack()
        {
            var k = s_kept;
            s_kept = null;
            string left = PlayerPrefs.GetString(Key, "");
            if (string.IsNullOrEmpty(left) && k == null) return;
            if (k == null)
            {
                try { k = JsonUtility.FromJson<Picks>(left); }
                catch { }
            }
            if (k != null)
            {
                LR2Session.SelectedMapIndex = k.map;
                if (k.standard >= 0) LR2Session.SelectedPrimaryWeapon = k.standard;
                LR2Session.SelectedPrimaryWeapon = k.weapon;
                LR2Session.SelectedPrimaryScope = k.scope;
                LR2Session.SelectedMuzzle = k.muzzle;
            }
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AtStart()
        {
            s_kept = null;
            GiveBack();
        }
    }
}
