using System;
using System.Collections.Generic;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Game
{
    [Serializable]
    public class ExperimentBotSlot
    {
        public BotArchetype archetype = BotArchetype.HumanFitted;
        public HumanBotSubtype humanSubtype = HumanBotSubtype.TokeyFit;
        public int difficulty = 1;
        public TeamId team = TeamId.Bravo;

        public int TopTypeIndex => (archetype == BotArchetype.HumanLike || archetype == BotArchetype.HumanFitted)
            ? 0 : (archetype == BotArchetype.DumbRobotic ? 1 : 2);

        public BotArchetype ResolvedArchetype => TopTypeIndex == 0
            ? (humanSubtype == HumanBotSubtype.Research ? BotArchetype.HumanLike : BotArchetype.HumanFitted)
            : archetype;

        public void SetTopType(int topIndex)
        {
            int ti = ((topIndex % 3) + 3) % 3;
            if (ti == 0) archetype = humanSubtype == HumanBotSubtype.Research ? BotArchetype.HumanLike : BotArchetype.HumanFitted;
            else if (ti == 1) archetype = BotArchetype.DumbRobotic;
            else archetype = BotArchetype.LlmEnhanced;
        }

        public ExperimentBotSlot Clone() => new ExperimentBotSlot
        {
            archetype = archetype,
            humanSubtype = humanSubtype,
            difficulty = difficulty,
            team = team
        };
    }

    [Serializable]
    public class ExperimentMatchSpec
    {
        public string label = "MATCH 01";
        public bool aiVsAi;
        public GameModeType mode = GameModeType.TeamDeathmatch;
        public int mapIndex;
        public int scoreLimit = 15;
        public float timeLimitSeconds = 180f;
        public float respawnDelay = 2.5f;
        public bool spawnOrbs;
        public int playerWeapon;
        public int playerScope = 1;
        public int playerMuzzle = -1;   // -1: the lobby's YOUR MUZZLE when the session starts
        public LlmIntegrationMode llmMode = LlmIntegrationMode.Person;
        public List<ExperimentBotSlot> bots = new List<ExperimentBotSlot>();

        public ExperimentMatchSpec Clone()
        {
            var c = new ExperimentMatchSpec
            {
                label = label,
                aiVsAi = aiVsAi,
                mode = mode,
                mapIndex = mapIndex,
                scoreLimit = scoreLimit,
                timeLimitSeconds = timeLimitSeconds,
                respawnDelay = respawnDelay,
                spawnOrbs = spawnOrbs,
                playerWeapon = playerWeapon,
                playerScope = playerScope,
                playerMuzzle = playerMuzzle,
                llmMode = llmMode,
                bots = new List<ExperimentBotSlot>(bots.Count)
            };
            foreach (var b in bots) if (b != null) c.bots.Add(b.Clone());
            return c;
        }
    }

    [Serializable]
    public class ExperimentSessionConfig
    {
        public string sessionName = "EXPERIMENT SESSION";
        public bool blindCondition;
        public bool randomizeOrder;
        public bool promptHumanRating = true;
        /// <summary>0 = uncapped 1:1 with Unity game updates (default in schema v5); >0 = fixed tick rate in Hz.</summary>
        public int telemetryHz = 0;
        /// <summary>12-24: the world of the bot benches, for matches that teach the bot: no big event, no dust that hides soldiers, no ray tracing.</summary>
        public bool plainWorld;
        public List<ExperimentMatchSpec> matches = new List<ExperimentMatchSpec>();

        public ExperimentSessionConfig Clone()
        {
            var c = new ExperimentSessionConfig
            {
                sessionName = sessionName,
                blindCondition = blindCondition,
                randomizeOrder = randomizeOrder,
                promptHumanRating = promptHumanRating,
                telemetryHz = telemetryHz,
                plainWorld = plainWorld,
                matches = new List<ExperimentMatchSpec>(matches.Count)
            };
            foreach (var m in matches) if (m != null) c.matches.Add(m.Clone());
            return c;
        }
    }

    [Serializable]
    public class ExperimentRatingEntry
    {
        public int queueIndex;
        public int matchIndex;
        public string label;
        public string conditionTag;
        public float humanLikenessRating01;
        public string note;
    }

    /// <summary>
    /// B153: Multi-match experimental session builder, template presets, PlayerPrefs/JSON preset persistence,
    /// and runtime cross-scene queue runner (supports mixed Human/Dumb/LLM/Fitted matches + AI vs AI spectator blocks).
    /// </summary>
    public static class ExperimentSessionRunner
    {
        public const string PrefKey = "LR2.v1.ExperimentSession";
        private const string UncappedTelemetryMigratedKey = "LR2.v5.TelemetryUncappedMigrated";
        private const string LlmPersonMigratedKey = "LR2.v21.LlmPersonDraft";

        public static readonly string[] TemplateNames =
        {
            "8-MATCH: 4 HUMAN VS 4 LLM",
            "6-MATCH: HUMAN VS DUMB VS LLM (1V1)",
            "4-MATCH: AI VS AI BENCH",
            "BLANK (1 MATCH)",
            "TEACH THE BOT: WARM-UP + 12 MATCHES"
        };

        /// <summary>A session whose matches are played in the plain world (<see cref="ExperimentSessionConfig.plainWorld"/>).</summary>
        public static bool PlainWorld => IsSessionActive && ActiveConfig != null && ActiveConfig.plainWorld;

        public static bool IsSessionActive { get; private set; }
        public static ExperimentSessionConfig ActiveConfig { get; private set; }
        public static int[] MatchOrder { get; private set; } = Array.Empty<int>();
        public static int CurrentQueueIndex { get; private set; }
        public static int SessionNumId { get; private set; }
        public static string RunId { get; private set; } = "";
        public static string SessionId { get; private set; } = "";
        public static string SessionDirPath { get; set; } = "";
        public static string SessionLogPath { get; private set; } = "";
        public static string JustCompletedSummary { get; set; } = "";
        public static readonly List<ExperimentRatingEntry> Ratings = new List<ExperimentRatingEntry>();

        private static Func<GameModeType, MatchSettings> _templateResolver;
        private static readonly Dictionary<GameModeType, MatchSettings> _cachedTemplates = new Dictionary<GameModeType, MatchSettings>();

        private static void ClearCachedTemplates()
        {
            foreach (var kv in _cachedTemplates)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            _cachedTemplates.Clear();
        }

        private static void CacheTemplates(Func<GameModeType, MatchSettings> resolver)
        {
            ClearCachedTemplates();
            if (resolver == null) return;
            GameModeType[] modes =
            {
                GameModeType.Duel,
                GameModeType.FreeForAll,
                GameModeType.TeamDeathmatch,
                GameModeType.CaptureTheFlag,
                GameModeType.AimLab
            };
            foreach (var mode in modes)
            {
                MatchSettings src = null;
                try { src = resolver(mode); } catch { src = null; }
                if (src == null) continue;
                var clone = UnityEngine.Object.Instantiate(src);
                clone.name = $"{src.name}_ExpTemplate";
                clone.mode = mode;
                clone.hideFlags = HideFlags.DontSave;
                _cachedTemplates[mode] = clone;
            }
        }

        public static string PresetsDirectory => ExperimentPaths.PresetsRoot;

        public static ExperimentMatchSpec CurrentMatchSpec =>
            IsSessionActive && ActiveConfig != null && CurrentQueueIndex >= 0 && CurrentQueueIndex < MatchOrder.Length
                ? ActiveConfig.matches[MatchOrder[CurrentQueueIndex]]
                : null;

        public static int TotalMatches => IsSessionActive && MatchOrder != null ? MatchOrder.Length : 0;

        public static string ConditionTagOf(ExperimentMatchSpec m)
        {
            if (m == null) return "unknown";
            int d = 0, h = 0, l = 0, f = 0;
            foreach (var b in m.bots)
            {
                if (b == null) continue;
                switch (b.archetype)
                {
                    case BotArchetype.DumbRobotic: d++; break;
                    case BotArchetype.LlmEnhanced: l++; break;
                    case BotArchetype.HumanFitted: f++; break;
                    default: h++; break;
                }
            }
            string role = m.aiVsAi ? "aivsai" : "player";
            return $"{role}_h{h}_d{d}_l{l}_f{f}";
        }

        private static void SanitizeDraftArchetypes(ExperimentSessionConfig cfg)
        {
            if (cfg == null || cfg.matches == null) return;
            foreach (var m in cfg.matches)
            {
                if (m?.bots == null) continue;
                foreach (var b in m.bots)
                {
                    if (b == null) continue;
                    if ((int)b.archetype < 0 || (int)b.archetype > 3)
                        b.archetype = BotArchetype.HumanLike;
                    if (!LR2Edition.Research && b.archetype == BotArchetype.LlmEnhanced)
                        b.archetype = BotArchetype.HumanFitted;
                }
            }
        }

        /// <summary>A preset from before 12-21 does not have the field. JsonUtility promises no value for a missing one, and 0 would be
        /// the bare muzzle: a choice nobody made.</summary>
        private static void MarkMissingMuzzle(ExperimentSessionConfig cfg, string json)
        {
            if (cfg?.matches == null || json.Contains("\"playerMuzzle\"")) return;
            foreach (var m in cfg.matches) if (m != null) m.playerMuzzle = -1;
        }

        // a session puts only the five classic guns in the participant's hands: a saved roster or special gun is not offered
        private static void ClassicGunsOnly(ExperimentSessionConfig cfg)
        {
            if (cfg == null || cfg.matches == null) return;
            foreach (var m in cfg.matches)
                if (m != null && (m.playerWeapon < 0 || m.playerWeapon >= LR2Session.ClassicWeaponCount)) m.playerWeapon = LR2Session.SelectedStandardWeapon;
        }

        public static ExperimentSessionConfig LoadDraft()
        {
            string json = PlayerPrefs.GetString(PrefKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var cfg = JsonUtility.FromJson<ExperimentSessionConfig>(json);
                    if (cfg != null && cfg.matches != null && cfg.matches.Count > 0)
                    {
                        SanitizeDraftArchetypes(cfg);
                        ClassicGunsOnly(cfg);
                        MarkMissingMuzzle(cfg, json);
                        if (PlayerPrefs.GetInt(UncappedTelemetryMigratedKey, 0) == 0)
                        {
                            PlayerPrefs.SetInt(UncappedTelemetryMigratedKey, 1);
                            if (cfg.telemetryHz == 20)
                            {
                                cfg.telemetryHz = 0;
                                SaveDraft(cfg);
                            }
                        }
                        // 12-22: Commander was what every new match got, so in a draft from before it is nobody's choice; once only, presets keep theirs
                        if (PlayerPrefs.GetInt(LlmPersonMigratedKey, 0) == 0)
                        {
                            PlayerPrefs.SetInt(LlmPersonMigratedKey, 1);
                            foreach (var m in cfg.matches) if (m != null && m.llmMode == LlmIntegrationMode.Commander) m.llmMode = LlmIntegrationMode.Person;
                            SaveDraft(cfg);
                        }
                        return cfg;
                    }
                }
                catch (Exception) { }
            }
            PlayerPrefs.SetInt(LlmPersonMigratedKey, 1);      // no draft from before: a Commander in the one made now is somebody's choice
            return BuildTemplate(0);
        }

        public static void SaveDraft(ExperimentSessionConfig cfg)
        {
            if (cfg == null) return;
            try
            {
                PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(cfg));
                PlayerPrefs.Save();
            }
            catch (Exception) { }
        }

        public static string SavePresetFile(ExperimentSessionConfig cfg, string fileSlug = "experiment_preset")
        {
            if (cfg == null) return "";
            try
            {
                System.IO.Directory.CreateDirectory(PresetsDirectory);
                string clean = CleanSlug(string.IsNullOrEmpty(cfg.sessionName) ? fileSlug : cfg.sessionName);
                string path = System.IO.Path.Combine(PresetsDirectory, clean + ".json");
                System.IO.File.WriteAllText(path, JsonUtility.ToJson(cfg, true));
                return path;
            }
            catch (Exception) { return ""; }
        }

        public static ExperimentSessionConfig LoadLatestPresetFile(out string loadedPath)
        {
            loadedPath = "";
            try
            {
                if (!System.IO.Directory.Exists(PresetsDirectory)) return null;
                var files = System.IO.Directory.GetFiles(PresetsDirectory, "*.json");
                if (files.Length == 0) return null;
                Array.Sort(files, (a, b) => System.IO.File.GetLastWriteTimeUtc(b).CompareTo(System.IO.File.GetLastWriteTimeUtc(a)));
                loadedPath = files[0];
                string json = System.IO.File.ReadAllText(files[0]);
                var loaded = JsonUtility.FromJson<ExperimentSessionConfig>(json);
                SanitizeDraftArchetypes(loaded);
                ClassicGunsOnly(loaded);
                MarkMissingMuzzle(loaded, json);
                return loaded;
            }
            catch (Exception) { return null; }
        }

        public static ExperimentSessionConfig BuildTemplate(int idx)
        {
            var cfg = new ExperimentSessionConfig();
            switch (idx)
            {
                case 0: // 8-MATCH: 4 NORMAL (HumanLike) vs 4 LLM
                    cfg.sessionName = "8-MATCH: 4 HUMAN vs 4 LLM";
                    cfg.blindCondition = false;
                    cfg.randomizeOrder = true;
                    cfg.promptHumanRating = true;
                    cfg.telemetryHz = 0;
                    int combatMaps = Mathf.Min(4, LR2Session.MapScenes.Length);
                    for (int i = 0; i < 4; i++)
                    {
                        var norm = MakeMatch($"NORMAL #{i + 1}", false, GameModeType.TeamDeathmatch, i % combatMaps, 15, 180f, LlmIntegrationMode.Off);
                        norm.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = i < 2 ? 1 : 3, team = TeamId.Alpha });
                        norm.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = i < 2 ? 1 : 3, team = TeamId.Bravo });
                        norm.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = i < 2 ? 1 : 3, team = TeamId.Bravo });
                        cfg.matches.Add(norm);

                        var llm = MakeMatch($"LLM #{i + 1}", false, GameModeType.TeamDeathmatch, i % combatMaps, 15, 180f, LlmIntegrationMode.Person);
                        llm.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.LlmEnhanced, difficulty = i < 2 ? 1 : 3, team = TeamId.Alpha });
                        llm.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.LlmEnhanced, difficulty = i < 2 ? 1 : 3, team = TeamId.Bravo });
                        llm.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.LlmEnhanced, difficulty = i < 2 ? 1 : 3, team = TeamId.Bravo });
                        cfg.matches.Add(llm);
                    }
                    return cfg;

                case 1: // 6-MATCH: 1v1 BLIND TURING TEST (HumanLike vs DumbRobotic vs LLM)
                    cfg.sessionName = "6-MATCH: 1V1 TURING BLIND";
                    cfg.blindCondition = true;
                    cfg.randomizeOrder = true;
                    cfg.promptHumanRating = true;
                    cfg.telemetryHz = 0;
                    BotArchetype[] archs = { BotArchetype.HumanLike, BotArchetype.HumanLike, BotArchetype.DumbRobotic, BotArchetype.DumbRobotic, BotArchetype.LlmEnhanced, BotArchetype.LlmEnhanced };
                    string[] tags = { "HUMAN A", "HUMAN B", "DUMB A", "DUMB B", "LLM A", "LLM B" };
                    for (int i = 0; i < archs.Length; i++)
                    {
                        var m = MakeMatch($"DUEL {tags[i]}", false, GameModeType.Duel, i % 2, 10, 150f, archs[i] == BotArchetype.LlmEnhanced ? LlmIntegrationMode.Person : LlmIntegrationMode.Off);
                        m.bots.Add(new ExperimentBotSlot { archetype = archs[i], difficulty = 1 + (i % 2) * 2, team = TeamId.None });
                        cfg.matches.Add(m);
                    }
                    return cfg;

                case 2: // 4-MATCH: AI VS AI SPECTATOR BENCH
                    cfg.sessionName = "4-MATCH: AI VS AI BENCH";
                    cfg.blindCondition = false;
                    cfg.randomizeOrder = false;
                    cfg.promptHumanRating = false;
                    cfg.telemetryHz = 0;
                    int benchMaps = Mathf.Min(4, LR2Session.MapScenes.Length);
                    for (int i = 0; i < 4; i++)
                    {
                        BotArchetype alphaArch = i >= 2 ? BotArchetype.LlmEnhanced : BotArchetype.DumbRobotic;
                        var m = MakeMatch(i >= 2 ? $"AIvsAI LLM #{i - 1}" : $"AIvsAI DUMB #{i + 1}", true, GameModeType.TeamDeathmatch, i % benchMaps, 25, 120f, i >= 2 ? LlmIntegrationMode.Person : LlmIntegrationMode.Off);
                        for (int k = 0; k < 4; k++)
                        {
                            m.bots.Add(new ExperimentBotSlot { archetype = alphaArch, difficulty = 1, team = TeamId.Alpha });
                            m.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = 1, team = TeamId.Bravo });
                        }
                        cfg.matches.Add(m);
                    }
                    return cfg;

                case 4: // the recording for TOKEY FIT: every match alike and like a bot bench, each map once in every four matches
                    cfg.sessionName = "TOKEY FIT RECORDING";
                    cfg.blindCondition = true;
                    cfg.randomizeOrder = false;
                    cfg.promptHumanRating = false;
                    cfg.telemetryHz = 0;
                    cfg.plainWorld = true;
                    // the first is the warm-up: the first match of a sitting is played differently, and the scoring leaves out what has not 360 s
                    int[] maps = { 3, 0, 1, 2, 3, 1, 2, 3, 0, 2, 3, 0, 1 };
                    for (int i = 0; i < maps.Length; i++)
                    {
                        // 360 s: three parts of 120 s for the score. 100 kills is the highest limit there is, so the clock ends the match.
                        var rec = MakeMatch(i == 0 ? "WARM-UP (NOT COUNTED)" : $"RECORDING {i:00}", false, GameModeType.FreeForAll, maps[i], 100, i == 0 ? 180f : 360f, LlmIntegrationMode.Off);
                        rec.playerWeapon = 0;
                        rec.playerScope = 1;
                        rec.playerMuzzle = 0;
                        for (int k = 0; k < 4; k++)
                            rec.bots.Add(new ExperimentBotSlot
                            {
                                archetype = k < 2 ? BotArchetype.HumanLike : BotArchetype.HumanFitted,
                                humanSubtype = k < 2 ? HumanBotSubtype.Research : HumanBotSubtype.TokeyFit, difficulty = 3, team = TeamId.None
                            });
                        cfg.matches.Add(rec);
                    }
                    return cfg;

                default: // BLANK
                    cfg.sessionName = "CUSTOM EXPERIMENT";
                    var solo = MakeMatch("MATCH 01", false, GameModeType.Duel, 0, 10, 180f, LlmIntegrationMode.Off);
                    solo.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = 1, team = TeamId.None });
                    cfg.matches.Add(solo);
                    return cfg;
            }
        }

        public static ExperimentMatchSpec MakeMatch(string label, bool aiVsAi, GameModeType mode, int mapIndex, int scoreLimit, float timeSec, LlmIntegrationMode llmMode)
        {
            return new ExperimentMatchSpec
            {
                label = label,
                aiVsAi = aiVsAi,
                mode = mode,
                mapIndex = Mathf.Clamp(mapIndex, 0, LR2Session.MapScenes.Length - 1),
                scoreLimit = scoreLimit,
                timeLimitSeconds = timeSec,
                respawnDelay = 2.0f,
                spawnOrbs = false,
                playerWeapon = LR2Session.SelectedPrimaryWeapon < LR2Session.ClassicWeaponCount ? LR2Session.SelectedPrimaryWeapon : LR2Session.SelectedStandardWeapon,
                playerScope = LR2Session.SelectedPrimaryScope,
                llmMode = llmMode,
                bots = new List<ExperimentBotSlot>()
            };
        }

        public static void StartSession(ExperimentSessionConfig cfg, Func<GameModeType, MatchSettings> templateResolver, Action<MatchSettings> launchScene)
        {
            if (cfg == null || cfg.matches == null || cfg.matches.Count == 0) return;
            if (!LR2.World.LR2ExpRun.Asked) SaveDraft(cfg);     // a check of a queue leaves the one in the tab alone
            _templateResolver = templateResolver;
            CacheTemplates(templateResolver);
            ActiveConfig = cfg.Clone();
            // one muzzle for the whole session: the key that fits a suppressor inside a match writes the lobby's choice too
            foreach (var m in ActiveConfig.matches) if (m.playerMuzzle < 0) m.playerMuzzle = LR2Session.SelectedMuzzle;
            Ratings.Clear();
            JustCompletedSummary = "";

            int n = ActiveConfig.matches.Count;
            MatchOrder = new int[n];
            for (int i = 0; i < n; i++) MatchOrder[i] = i;
            if (ActiveConfig.randomizeOrder && n > 1)
            {
                for (int i = n - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    (MatchOrder[i], MatchOrder[j]) = (MatchOrder[j], MatchOrder[i]);
                }
            }

            SessionNumId = ExperimentPaths.PeekNextSessionId();
            RunId = ExperimentPaths.NewRunId();
            string op = ExperimentPaths.OperatorFileTag;
            SessionId = $"{SessionNumId}_{op}_{RunId}";
            try { OpenSessionFolder(ExperimentPaths.SessionLogDir(SessionNumId, RunId, ExperimentLogCategory.Experiments, op)); }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                // the folder of the game cannot be written: the session goes into the user's profile, as the log of a single match does
                Debug.LogWarning($"[LR2] Experiment folder not writable ({ex.Message}); the session is saved in the user profile");
                OpenSessionFolder(System.IO.Path.Combine(Application.persistentDataPath, "Data", "Logs", ExperimentLogCategory.Experiments.ToString(), SessionId));
            }
            CurrentQueueIndex = 0;
            IsSessionActive = true;

            // no session without its first match: the plain world and the muzzle of the queue would follow the player
            try { PrepareCurrentAndLaunch(launchScene); }
            catch { ClearSessionState(); throw; }
        }

        /// <summary>The folder every match of the session is saved under. Throws when it cannot be written.</summary>
        private static void OpenSessionFolder(string dir)
        {
            SessionLogPath = ExperimentPaths.EnsureSessionLogFile(dir, SessionId);
            SessionDirPath = dir;
            ExperimentPaths.WriteSessionInfoCsv(dir, SessionNumId, RunId, JsonUtility.ToJson(ActiveConfig, false), ExperimentLogCategory.Experiments);
        }

        public static void RecordBlindRating(float rating01, string note = "")
        {
            var m = CurrentMatchSpec;
            if (m == null) return;
            int matchIdx = (MatchOrder != null && CurrentQueueIndex >= 0 && CurrentQueueIndex < MatchOrder.Length) ? MatchOrder[CurrentQueueIndex] : CurrentQueueIndex;
            float clamped = Mathf.Clamp01(rating01);
            ExperimentRatingEntry entry = null;
            for (int i = 0; i < Ratings.Count; i++)
            {
                if (Ratings[i] != null && Ratings[i].queueIndex == CurrentQueueIndex)
                {
                    entry = Ratings[i];
                    break;
                }
            }
            if (entry == null)
            {
                entry = new ExperimentRatingEntry { queueIndex = CurrentQueueIndex };
                Ratings.Add(entry);
            }
            entry.matchIndex = matchIdx;
            entry.label = m.label;
            entry.conditionTag = ConditionTagOf(m);
            entry.humanLikenessRating01 = clamped;
            entry.note = note ?? "";

            try
            {
                if (!string.IsNullOrEmpty(SessionDirPath))
                {
                    System.IO.Directory.CreateDirectory(SessionDirPath);
                    string p = System.IO.Path.Combine(SessionDirPath, $"Ratings_{SessionId}.csv");
                    var sb = new System.Text.StringBuilder();
                    sb.Append("session_id,run_id,queue_idx,match_idx,label,condition,rating_0_100,note\n");
                    foreach (var r in Ratings)
                    {
                        if (r == null) continue;
                        sb.Append($"{SessionNumId},{RunId},{r.queueIndex + 1},{r.matchIndex + 1},\"{(r.label ?? "").Replace('"', '\'')}\",{r.conditionTag},{Mathf.RoundToInt(r.humanLikenessRating01 * 100f)},\"{(r.note ?? "").Replace('"', '\'')}\"\n");
                    }
                    System.IO.File.WriteAllText(p, sb.ToString());
                }
            }
            catch (Exception) { }
        }

        internal static void StartQaTestSession(ExperimentSessionConfig cfg, Func<GameModeType, MatchSettings> templateResolver, string tempDir)
        {
            if (cfg == null || cfg.matches == null || cfg.matches.Count == 0) return;
            _templateResolver = templateResolver;
            CacheTemplates(templateResolver);
            ActiveConfig = cfg.Clone();
            Ratings.Clear();
            MatchOrder = new int[ActiveConfig.matches.Count];
            for (int i = 0; i < MatchOrder.Length; i++) MatchOrder[i] = i;
            SessionNumId = 9999;
            RunId = "qa_test";
            SessionId = "9999_qa_test";
            SessionDirPath = tempDir ?? "";
            SessionLogPath = string.IsNullOrEmpty(tempDir) ? "" : System.IO.Path.Combine(tempDir, "SessionLog_qa.csv");
            CurrentQueueIndex = 0;
            IsSessionActive = true;
        }

        internal static void ClearQaTestSession()
        {
            IsSessionActive = false;
            ActiveConfig = null;
            MatchOrder = Array.Empty<int>();
            CurrentQueueIndex = 0;
            Ratings.Clear();
            JustCompletedSummary = "";
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.Active = false;
            LLMCommanderConfig.ExperimentModeOverride = null;
            _templateResolver = null;
            ClearCachedTemplates();
            LR2Session.PendingSettings = null;
            LR2Session.ActiveSettings = null;
        }

        public static void AdvanceToNextMatch()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (!IsSessionActive || ActiveConfig == null)
            {
                MatchManager.Instance?.QuitToMenu();
                return;
            }
            CurrentQueueIndex++;
            if (CurrentQueueIndex >= MatchOrder.Length)
            {
                ExperimentPaths.AdvanceSessionId(SessionNumId);
                JustCompletedSummary = $"EXPERIMENT COMPLETE (SESSION #{SessionNumId}_{RunId})  ·  {MatchOrder.Length} MATCHES LOGGED  ·  {SessionDirPath}";
                FinishSessionAndReturnToMenu();
                return;
            }

            ApplyMatchSpecToRuntime(CurrentMatchSpec, out _);
            if (!LR2MemoryCensus.LoadMap(LR2Session.CurrentMapScene)) UnityEngine.SceneManagement.SceneManager.LoadScene(LR2Session.CurrentMapScene);
        }

        /// <summary>Quit an experiment from the pause menu: end the session and go back to the main menu.</summary>
        public static void AbortSession()
        {
            // The match that was quit goes into a folder of its own, marked as unfinished; one that had hardly begun leaves nothing.
            if (IsSessionActive)
            {
                // END SESSION is also a button of the end screen: then the match is finished and saved
                bool over = MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Ended;
                bool kept = !over && LR2.World.ExperimentTelemetryRecorder.WouldSaveUnfinished;
                LR2.World.ExperimentTelemetryRecorder.SaveUnfinished("session_aborted");
                JustCompletedSummary = $"EXPERIMENT ENDED EARLY ({CurrentQueueIndex + (over ? 1 : 0)}/{MatchOrder.Length})  ·  FINISHED MATCHES SAVED TO {SessionDirPath}" +
                                       (over ? "" : kept ? "  ·  THE QUIT MATCH IS KEPT AS UNFINISHED" : "  ·  THE QUIT MATCH WAS NOT RECORDED");
            }
            FinishSessionAndReturnToMenu();
        }

        /// <summary>
        /// Clears any session and its overrides without loading a scene. Skirmish START calls this: going through
        /// AbortSession there queued a main-menu reload in the same frame as the map load and the match never started.
        /// </summary>
        public static void ClearSessionState()
        {
            if (IsSessionActive) PlayerPicks.GiveBack();
            IsSessionActive = false;
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.Active = false;
            LLMCommanderConfig.ExperimentModeOverride = null;
            LR2Session.ActiveSettings = null;
            ClearCachedTemplates();
        }

        private static void FinishSessionAndReturnToMenu()
        {
            ClearSessionState();
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Application.CanStreamedLevelBeLoaded(LR2Session.MenuScene))
                UnityEngine.SceneManagement.SceneManager.LoadScene(LR2Session.MenuScene);
        }

        private static void PrepareCurrentAndLaunch(Action<MatchSettings> launchScene)
        {
            ApplyMatchSpecToRuntime(CurrentMatchSpec, out MatchSettings template);
            launchScene?.Invoke(template);
        }

        internal static MatchSettings ResolveTemplateForMode(GameModeType mode)
        {
            if (_cachedTemplates.TryGetValue(mode, out var cached) && cached != null)
                return cached;
            if (_templateResolver != null)
            {
                try
                {
                    var live = _templateResolver(mode);
                    if (live != null) return live;
                }
                catch { }
            }
            return MatchManager.Instance != null ? MatchManager.Instance.Settings : null;
        }

        private static void ApplyMatchSpecToRuntime(ExperimentMatchSpec m, out MatchSettings template)
        {
            template = m != null ? ResolveTemplateForMode(m.mode) : null;
            PlayerPicks.PutAside();     // the player's own come back when the session ends
            LR2Session.SelectedMapIndex = m.mapIndex;
            LR2Session.SelectedPrimaryWeapon = m.playerWeapon;
            LR2Session.SelectedPrimaryScope = m.playerScope;
            if (m.playerMuzzle >= 0) LR2Session.SelectedMuzzle = m.playerMuzzle;

            ModeRuleConfig rc = LR2Session.LoadModeRules(template);
            rc.scoreLimit = Mathf.Max(1, m.scoreLimit);
            rc.timeLimitSeconds = Mathf.Max(30f, m.timeLimitSeconds);
            rc.respawnDelay = Mathf.Clamp(m.respawnDelay, 0.5f, 15f);
            rc.spawnOrbs = m.mode == GameModeType.AimLab || m.spawnOrbs;
            if (m.mode == GameModeType.AimLab)
            {
                rc.maxOrbs = Mathf.Clamp(rc.maxOrbs > 0 ? rc.maxOrbs : 5, 1, 10);
                rc.orbSpawnInterval = Mathf.Clamp(rc.orbSpawnInterval > 0f ? rc.orbSpawnInterval : 0.25f, 0.15f, 2f);
            }
            rc.countdownSeconds = 3f;
            // the queue's rules go on this match's copy only, never into the saved rules: a quit or a crash in the middle of a
            // session leaves the player's own as they were (MainMenuController.Play does not prepare the match a second time)
            MatchSettings match = LR2Session.PrepareConfiguredMatch(template);
            match.mode = m.mode;
            rc.ApplyTo(match);

            SkirmishSetup.Mode = m.mode;
            SkirmishSetup.PlayerSpectates = m.aiVsAi;
            SkirmishSetup.BlindMode = ActiveConfig != null && ActiveConfig.blindCondition;
            SkirmishSetup.PlayerTeam = (m.mode == GameModeType.FreeForAll || m.mode == GameModeType.Duel || m.aiVsAi) ? TeamId.None : TeamId.Alpha;
            SkirmishSetup.Bots.Clear();
            foreach (var b in m.bots)
            {
                if (b == null) continue;
                var st = (HumanBotSubtype)Mathf.Clamp((int)b.humanSubtype, 0, SkirmishSetup.HumanSubtypeNames.Length - 1);
                // 12-22: PRO STYLE keeps its kind (before, it became TOKEY FIT here); only the old mark "fitted but research" means TOKEY FIT
                if (b.archetype == BotArchetype.HumanFitted && st == HumanBotSubtype.Research) st = HumanBotSubtype.TokeyFit;
                else if (b.archetype == BotArchetype.HumanLike && b.humanSubtype == HumanBotSubtype.TokeyFit) st = HumanBotSubtype.Research;
                SkirmishSetup.Bots.Add(new SkirmishBot
                {
                    archetype = b.ResolvedArchetype,
                    humanSubtype = st,
                    difficulty = Mathf.Clamp(b.difficulty, 0, SkirmishSetup.DifficultyNames.Length - 1),
                    team = b.team
                });
            }
            if (SkirmishSetup.Bots.Count == 0)
                SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = SkirmishSetup.PlayerTeam == TeamId.None ? TeamId.None : TeamId.Bravo });
            SkirmishSetup.Active = true;

            LLMCommanderConfig.ExperimentModeOverride = m.llmMode;
        }

        private static string CleanSlug(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "exp";
            var chars = new char[Mathf.Min(raw.Length, 28)];
            int len = 0;
            foreach (char ch in raw)
            {
                if (len >= chars.Length) break;
                chars[len++] = char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '_';
            }
            return new string(chars, 0, len).Trim('_');
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsSessionActive = false;
            ActiveConfig = null;
            MatchOrder = Array.Empty<int>();
            CurrentQueueIndex = 0;
            SessionNumId = 0;
            RunId = "";
            SessionId = "";
            SessionDirPath = "";
            SessionLogPath = "";
            JustCompletedSummary = "";
            Ratings.Clear();
            _templateResolver = null;
            _cachedTemplates.Clear();
        }
    }
}
