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

        public int fallbackMapIndex = 0;
        public int fallbackModeIndex = 1; // FreeForAll
        public int fallbackBotCount = 5;

        public TuringTestConfig Clone() => new TuringTestConfig
        {
            configName = configName,
            sourceMatchDir = sourceMatchDir,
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
            fallbackBotCount = fallbackBotCount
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
        public static bool IsBlindActive => IsSessionActive && ActiveConfig != null && ActiveConfig.blindHideIdentity && !IsPracticeTrial;

        public static void ClearBanner() => JustCompletedSummary = "";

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

        public static List<TuringLogMatchInfo> ScanAvailableLogs(string customDir = null)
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
                    if (string.IsNullOrEmpty(dir) || !seenDirs.Add(dir)) continue;

                    string[] summaries = Directory.GetFiles(dir, "Summary_*.csv");
                    string[] ticks = Directory.GetFiles(dir, "Ticks_*.csv");
                    if (summaries.Length == 0 || ticks.Length == 0) continue;
                    string[] events = Directory.GetFiles(dir, "Events_*.csv");

                    var info = ParseLogMatchInfo(dir, metaPath, summaries[0], ticks[0], events.Length > 0 ? events[0] : "");
                    if (info != null) results.Add(info);
                }
            }

            results.Sort((a, b) =>
            {
                int aPref = a.sessionLabel.IndexOf("4_Tokey_3hjH", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
                int bPref = b.sessionLabel.IndexOf("4_Tokey_3hjH", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
                if (aPref != bPref) return bPref.CompareTo(aPref);
                int c = b.lastWriteUtcTicks.CompareTo(a.lastWriteUtcTicks);
                return c != 0 ? c : string.CompareOrdinal(a.matchDir, b.matchDir);
            });
            return results;
        }

        private static TuringLogMatchInfo ParseLogMatchInfo(string dir, string metaPath, string summaryPath, string ticksPath, string eventsPath)
        {
            try
            {
                var summaryLines = File.ReadAllLines(summaryPath);
                if (summaryLines.Length < 2) return null;
                var sumCols = summaryLines[0].Split(',');
                int idxId = Array.IndexOf(sumCols, "participant_id");
                int idxName = Array.IndexOf(sumCols, "display_name");
                int idxHuman = Array.IndexOf(sumCols, "is_human");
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
                        int.TryParse(vals[idxId].Trim(), out humanId);
                        if (idxName >= 0 && idxName < vals.Length) humanName = vals[idxName].Trim();
                    }
                }
                if (humanId < 0) return null;

                var meta = JsonUtility.FromJson<MetaJsonStub>(File.ReadAllText(metaPath)) ?? new MetaJsonStub();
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
                        for (int k = 0; k < 60 && !sr.EndOfStream; k++)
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
            return 1;
        }

        public static int MapScopeIndex(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 1;
            string s = raw.ToUpperInvariant();
            if (s.Contains("IRON")) return 0;
            if (s.Contains("HOLO") || s.Contains("EOTECH")) return 1;
            if (s.Contains("RED") || s.Contains("DOT")) return 2;
            if (s.Contains("ACOG")) return 3;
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
            _cachedTemplates.Clear();
            if (templateResolver != null)
            {
                foreach (GameModeType gm in new[] { GameModeType.Duel, GameModeType.FreeForAll, GameModeType.TeamDeathmatch, GameModeType.CaptureTheFlag })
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
            Queue = BuildQueue(ActiveConfig, logInfo);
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
            if (mode == GameModeType.AimLab) mode = GameModeType.FreeForAll;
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
            rc.timeLimitSeconds = Mathf.Max(15f, spec.durationSeconds);
            rc.respawnDelay = 1.5f;
            rc.spawnOrbs = false;
            LR2Session.SaveModeRules(spec.mode, rc);

            SkirmishSetup.Bots.Clear();
            if (spec.source != TuringTrialSource.HumanLogPlayback)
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

            LR2Session.PrepareConfiguredMatch(template);
            if (LR2Session.PendingSettings != null)
            {
                LR2Session.PendingSettings.mode = spec.mode;
                LR2Session.PendingSettings.countdownSeconds = 0f;
                LR2Session.PendingSettings.timeLimitSeconds = Mathf.Max(15f, spec.durationSeconds);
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
                sb.AppendLine("trial_index,blind_label,true_source,true_subtype,true_difficulty,true_llm_mode,guessed_human,correct,human_likeness_0_100,confidence_1_5,watched_seconds,cue_tags,notes");
                foreach (var r in Ratings)
                {
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},\"{1}\",{2},{3},{4},{5},{6},{7},{8:0.0},{9},{10:0.0},\"{11}\",\"{12}\"",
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
                        EscapeCsv(r.notes)));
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
                JustCompletedSummary = $"TURING TEST ENDED EARLY ({Ratings.Count} RATED)";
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
