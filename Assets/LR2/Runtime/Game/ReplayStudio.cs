using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.AI.LLM;
using LR2.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Game
{
    public enum ReplayStudioMode { None = 0, Viewer = 1, SideBySide = 2 }
    public enum SbsReveal { AtEnd = 0, AfterEach = 1 }
    public enum SbsSides { Random = 0, HumanLeft = 1, HumanRight = 2 }
    public enum SbsView { Eye = 0, Chase = 1 }
    public enum SbsLongClips { CutAtMatchEnd = 0, ContinueInNextMatch = 1 }

    /// <summary>
    /// Every Replay Studio setting (Turing tab, 12-11; user: "make everything configurable"). Saved in PlayerPrefs and
    /// editable in the tab's REPLAY STUDIO dialog.
    /// </summary>
    [Serializable]
    public class SideBySideConfig
    {
        // ---- what the side-by-side study shows
        public int pairCount = 18;                // showcases per session, 1-30
        public float pairSeconds = 120f;          // footage per showcase, 15 s - 30 min (18 x 2 min ~ 40 min with the picks; user 12-22: "the view needs to be longer for turing")
        public SbsLongClips longClips = SbsLongClips.CutAtMatchEnd;  // a showcase longer than its match: stop, or carry on in the next
        public bool includeHumanLike = true;
        public bool includeLlm = true;
        public bool includeDumb = true;
        public string sessionFilter = "";         // "" = every session folder; else one session label (e.g. 6_Tokey_nda4)
        public TuringClipStartMode clipStart = TuringClipStartMode.AutoAction;   // superseded by moments (kept for old saves)
        public TuringMomentMode moments = TuringMomentMode.AllInTurn;            // gunfight / intense / calm / all in turn ...
        public bool bothSameMoment = true;        // both soldiers in that kind of moment at once (else either)
        public bool showMoment = true;            // name the kind of moment on screen
        public int maxPairsPerMatch = 3;          // 0 = no limit; 3: six matches with equal guns fill a study of 18
        // ---- how it is shown
        public SbsView view = SbsView.Eye;
        public SbsSides sides = SbsSides.Random;
        public bool crosshair = true;
        public bool hitMarkers = false;           // per-pane hit / kill marks for both sides
        public bool namesHidden = true;           // soldiers' name tags read Subject_N
        public int audioPane = 0;                 // 0 left, 1 right (1 / 2 switch while watching)
        public float playbackSpeed = 1f;          // 0.5 - 2
        // ---- judging
        public SbsReveal reveal = SbsReveal.AtEnd;
        public bool askConfidence = true;
        public float decisionSeconds = 0f;        // 0 = no limit; on time-out the showcase counts as unanswered
        public bool loopUntilPicked = true;       // the clip ends: replay the same window until a pick (false: freeze on its last frame)
        public bool freezeOnDecision = true;      // F8 (decide early): freeze the clip, or keep it playing behind the panel
        // ---- full-match viewer
        public int viewerStartView = 1;           // SpectatorCamera.ViewMode: 0 chase, 1 eye, 2 free
        public bool viewerFollowHuman = true;     // false: start with the auto director
        public float viewerSpeed = 1f;
        public bool viewerHitMarkers = true;
        public string customLogsDir = "";
        public int saved = 0;                     // 1: settings saved since 12-22 (before that 90 s was the usual length)
        // B212: play the recorded full-body poses (Pose_*.lr2p) when a match has them; off = re-simulate from the Ticks CSV
        public bool usePoseLogs = true;
    }

    /// <summary>A stretch of one recorded match: the human and one bot of it.</summary>
    [Serializable]
    public class SideBySideSegment
    {
        public string matchDir = "", sessionLabel = "", matchLabel = "", sceneName = "", modeName = "";
        public string ticksCsvPath = "", eventsCsvPath = "", summaryCsvPath = "", metaJsonPath = "";
        public int humanId, botId;
        public string botName = "";
        public float seconds;
        public float startT = -1f;                // match time the clip starts at, fixed on first play so loops replay it
        public int weaponIndex = 1, scopeIndex = 1, participantCount = 5;
        public int schema;                        // of the match log, and the build that wrote it
        public string build = "";
    }

    /// <summary>One showcase: the recorded human and a recorded bot of the same match (more matches if it runs long).</summary>
    [Serializable]
    public class SideBySidePair
    {
        public int index;
        public string botArchetype = "";
        public bool humanOnLeft;
        public float seconds;
        public TuringMoment moment = TuringMoment.Busiest;
        public List<SideBySideSegment> segments = new List<SideBySideSegment>();
        public string MatchLabel => segments.Count == 0 ? "" : segments[0].sessionLabel + "/" + segments[0].matchLabel + (segments.Count > 1 ? $" +{segments.Count - 1}" : "");
    }

    [Serializable]
    public class SideBySideResult
    {
        public int pairIndex;
        public string matchLabel = "";
        public string botArchetype = "";
        public bool humanOnLeft;
        public bool answered;
        public bool pickedLeft;
        public int confidence1to5 = 3;
        public bool correct;
        public float clipStartT;
        public float watchedSeconds;
        public float decideSeconds;
        public int loops;                          // times the showcase was replayed before the pick
        public string moment = "";
        // what was shown: the two soldiers, every part as match|human|bot|start|seconds, and how it was replayed
        public int humanId, botId;
        public string parts = "";
        public bool fromPoseLog;
        public string recordingBuild = "";
        public int recordingSchema;
    }

    /// <summary>
    /// 12-11 (user: "make sure the turing test system can play through my matches and i can spectate freely ... a side by
    /// side spectate mode ... then user will select which is human and which is bot, and it will show the answer at the end").
    /// Viewer: one recorded match, start to end, with the normal spectator (free cam, follow anyone, eye / chase view) plus
    /// pause, speed and seek. SideBySide: the human and one bot from the same recorded match, each in its own half of the
    /// screen, for a set time; the judge picks the human; the answers come after the last pair (or after each, if set).
    /// Both panes are log replays of one match, so the two sides cannot be told apart by replay-vs-live artefacts.
    /// </summary>
    public static class ReplayStudio
    {
        public static ReplayStudioMode Mode { get; private set; }
        public static bool IsActive => Mode != ReplayStudioMode.None;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Mode = ReplayStudioMode.None;
            PendingSpec = null;
            Config = new SideBySideConfig();
            Pairs.Clear();
            Results.Clear();
            PairIndex = 0;
            SegmentIndex = 0;
            WatchedBeforeSegment = 0f;
            FirstSegmentStartT = -1f;
            ShownMoment = "";
            LoopPass = 0;
            LoopPick = -1;
            LoopConfidence = 3;
            LoopDecideElapsed = 0f;
            LoopVerdictOpen = false;
            RevealReady = false;
            ExportedCsvPath = "";
            LastError = "";
            _templateResolver = null;
            _launchScene = null;
        }
        public static TuringTrialSpec PendingSpec { get; private set; }
        public static SideBySideConfig Config { get; private set; } = new SideBySideConfig();
        public static readonly List<SideBySidePair> Pairs = new List<SideBySidePair>();
        public static readonly List<SideBySideResult> Results = new List<SideBySideResult>();
        public static int PairIndex { get; private set; }
        public static int SegmentIndex { get; private set; }
        /// <summary>Seconds of the current showcase already watched in its earlier segments.</summary>
        public static float WatchedBeforeSegment { get; private set; }
        public static float FirstSegmentStartT { get; private set; } = -1f;
        /// <summary>Review: the moment the pair's first clip really showed (set on its first play, kept across loops).</summary>
        public static string ShownMoment = "";
        /// <summary>Loop pass of the current showcase (0 = first play). Carried with the pick state across scene loads.</summary>
        public static int LoopPass { get; private set; }
        public static int LoopPick = -1, LoopConfidence = 3;
        public static float LoopDecideElapsed;
        public static bool LoopVerdictOpen;
        public static bool RevealReady { get; private set; }
        public static void ClearReveal() => RevealReady = false;
        public static string ExportedCsvPath { get; private set; } = "";
        public static string LastError { get; private set; } = "";
        public static SideBySidePair CurrentPair => PairIndex >= 0 && PairIndex < Pairs.Count ? Pairs[PairIndex] : null;
        public static bool HasNextSegment => CurrentPair != null && SegmentIndex + 1 < CurrentPair.segments.Count;

        private static Func<GameModeType, MatchSettings> _templateResolver;
        private static Action<MatchSettings> _launchScene;
        private const string ConfigPrefKey = "LR2.SideBySideConfig.v1";

        public static SideBySideConfig LoadConfig()
        {
            try
            {
                string json = PlayerPrefs.GetString(ConfigPrefKey, "");
                if (!string.IsNullOrEmpty(json))
                {
                    var c = JsonUtility.FromJson<SideBySideConfig>(json);
                    // review: a save from before moments existed keeps its clip-start choice
                    if (c != null && json.IndexOf("\"moments\"", StringComparison.Ordinal) < 0)
                        c.moments = c.clipStart == TuringClipStartMode.Beginning ? TuringMomentMode.MatchStart
                                  : c.clipStart == TuringClipStartMode.Random ? TuringMomentMode.Random : TuringMomentMode.AllInTurn;
                    return Sanitize(c);
                }
            }
            catch { }
            return new SideBySideConfig();
        }

        public static void SaveConfig(SideBySideConfig cfg)
        {
            if (cfg == null) return;
            PlayerPrefs.SetString(ConfigPrefKey, JsonUtility.ToJson(Sanitize(cfg)));
            PlayerPrefs.Save();
        }

        public static SideBySideConfig Sanitize(SideBySideConfig c)
        {
            c ??= new SideBySideConfig();
            if (c.saved < 1)
            {
                if (Mathf.Approximately(c.pairSeconds, 90f)) c.pairSeconds = 120f;
                c.saved = 1;
            }
            c.pairCount = Mathf.Clamp(c.pairCount, 1, 30);
            c.pairSeconds = Mathf.Clamp(c.pairSeconds, 15f, 1800f);
            c.maxPairsPerMatch = Mathf.Clamp(c.maxPairsPerMatch, 0, 6);
            c.audioPane = Mathf.Clamp(c.audioPane, 0, 1);
            c.playbackSpeed = Mathf.Clamp(c.playbackSpeed, 0.5f, 2f);
            c.decisionSeconds = Mathf.Clamp(c.decisionSeconds, 0f, 120f);
            c.viewerStartView = Mathf.Clamp(c.viewerStartView, 0, 2);
            c.viewerSpeed = Mathf.Clamp(c.viewerSpeed, 0.25f, 4f);
            if (!Enum.IsDefined(typeof(TuringMomentMode), c.moments)) c.moments = TuringMomentMode.AllInTurn;
            c.sessionFilter ??= "";
            c.customLogsDir ??= "";
            if (!c.includeHumanLike && !c.includeLlm && !c.includeDumb) c.includeHumanLike = true;
            return c;
        }

        // ------------------------------------------------------------------ viewer
        public static bool StartViewer(TuringLogMatchInfo info, Func<GameModeType, MatchSettings> templateResolver, Action<MatchSettings> launch)
        {
            LastError = "";
            if (info == null || !File.Exists(info.ticksCsvPath) || !File.Exists(info.summaryCsvPath)) { LastError = "NO LOG SELECTED"; return false; }
            Reset();
            Config = LoadConfig();
            Mode = ReplayStudioMode.Viewer;
            _templateResolver = templateResolver;
            _launchScene = launch;
            var spec = SpecFromLog(info.matchDir, info.ticksCsvPath, info.eventsCsvPath, info.summaryCsvPath, info.metaJsonPath,
                                   info.sceneName, info.modeName, info.humanActorId, info.primaryWeaponIndex, info.opticIndex, info.participantCount);
            spec.fullMatchViewer = true;
            spec.isPractice = true;     // real names, nothing hidden
            spec.clipStartMode = TuringClipStartMode.Beginning;
            spec.durationSeconds = Mathf.Max(30f, info.durationSeconds + 2f);
            spec.blindLabel = $"REPLAY · {info.sessionLabel} / {info.matchLabel}";
            Launch(spec);
            return true;
        }

        // ------------------------------------------------------------------ side by side
        /// <summary>Session folder labels that hold at least one human match (for the SESSIONS setting).</summary>
        public static List<string> SessionLabels(IEnumerable<TuringLogMatchInfo> logs)
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            if (logs != null) foreach (var l in logs) if (!string.IsNullOrEmpty(l.sessionLabel)) set.Add(l.sessionLabel);
            return new List<string>(set);
        }

        public static bool StartSideBySide(SideBySideConfig cfg, Func<GameModeType, MatchSettings> templateResolver, Action<MatchSettings> launch)
        {
            LastError = "";
            cfg = Sanitize(cfg);
            var pairs = BuildPairs(cfg);
            if (pairs.Count == 0)
            {
                LastError = string.IsNullOrEmpty(cfg.sessionFilter) ? "NO HUMAN MATCH LOGS WITH THOSE BOTS FOUND" : $"NO HUMAN MATCHES WITH THOSE BOTS IN {cfg.sessionFilter}";
                return false;
            }
            return Begin(cfg, pairs, templateResolver, launch);
        }

        /// <summary>Starts with showcases that are chosen already (StartSideBySide, and the check: LR2.World.SideBySideCheck).</summary>
        internal static bool Begin(SideBySideConfig cfg, List<SideBySidePair> pairs, Func<GameModeType, MatchSettings> templateResolver, Action<MatchSettings> launch)
        {
            if (pairs.Count == 0) return false;
            Reset();
            LR2.World.TelemetryMatchReplayer.ForgetShownClips();
            Mode = ReplayStudioMode.SideBySide;
            Config = cfg;
            Pairs.AddRange(pairs);
            _templateResolver = templateResolver;
            _launchScene = launch;
            PairIndex = 0;
            Application.quitting -= ExportUnfinished;
            Application.quitting += ExportUnfinished;    // QUIT in the pause menu or a closed window: the picks so far are kept
            ExportedCsvPath = "";
            s_stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            LaunchSegment();
            return true;
        }

        /// <summary>For the check: what a study with these settings would show.</summary>
        internal static List<SideBySidePair> Plan(SideBySideConfig cfg) => BuildPairs(Sanitize(cfg));

        /// <summary>For the check: every person recorded under a folder with every bot of his match. The first round has each match once,
        /// the next one has other bots; the sides take turns.</summary>
        internal static List<SideBySidePair> PairsUnder(string folder, SideBySideConfig cfg)
        {
            string under = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var cands = Candidates(cfg, TuringTestRunner.ScanAvailableLogs(folder));
            cands.RemoveAll(c => !(Path.GetFullPath(c.info.matchDir) + Path.DirectorySeparatorChar).StartsWith(under, StringComparison.OrdinalIgnoreCase));
            cands.Sort((a, b) => string.CompareOrdinal(a.info.matchDir, b.info.matchDir));
            var pairs = new List<SideBySidePair>();
            for (int round = 0, before = -1; pairs.Count > before; round++)
            {
                before = pairs.Count;
                for (int i = 0; i < cands.Count; i++)
                {
                    var c = cands[i];
                    if (round >= c.bots.Count) continue;
                    var bot = c.bots[(round + i) % c.bots.Count];
                    var pair = new SideBySidePair { index = pairs.Count, botArchetype = bot.arch, humanOnLeft = (pairs.Count + round) % 2 == 0, moment = TuringMoment.Gunfight };
                    pair.seconds = AddSegment(pair, c, bot, cfg.pairSeconds, false);
                    pairs.Add(pair);
                }
            }
            return pairs;
        }

        /// <summary>Leaving before the last showcase: what was rated is written.</summary>
        private static void ExportUnfinished()
        {
            if (Mode == ReplayStudioMode.SideBySide && !RevealReady && Results.Count > 0) Export();
        }

        private class LogCandidate
        {
            public TuringLogMatchInfo info;
            public int family;    // TuringTestRunner.RecordingFamily
            public int humanId;
            public readonly List<(int id, string name, string arch)> bots = new List<(int, string, string)>();
        }

        private static string ArchKey(string arch) =>
            arch.IndexOf("Dumb", StringComparison.OrdinalIgnoreCase) >= 0 ? "Dumb"
            : arch.IndexOf("Llm", StringComparison.OrdinalIgnoreCase) >= 0 ? "LLM" : "HumanLike";

        private static List<LogCandidate> Candidates(SideBySideConfig cfg, IEnumerable<TuringLogMatchInfo> logs)
        {
            var cands = new List<LogCandidate>();
            foreach (var info in logs)
            {
                if (!string.IsNullOrEmpty(cfg.sessionFilter) && !string.Equals(info.sessionLabel, cfg.sessionFilter, StringComparison.OrdinalIgnoreCase)) continue;
                var c = ReadSummary(info, cfg);
                if (c != null && c.humanId > 0 && c.bots.Count > 0) cands.Add(c);
            }
            return cands;
        }

        private static List<SideBySidePair> BuildPairs(SideBySideConfig cfg)
        {
            var all = Candidates(cfg, TuringTestRunner.ScanAvailableLogs(cfg.customLogsDir));
            var pairs = new List<SideBySidePair>();
            // the new recordings first; older ones only when those do not fill the study (SetupNote says so on the settings page).
            // Of each kind the matches come first in which the person had the gun of the bots: another gun tells who he is.
            for (int family = 2; family >= 0 && pairs.Count < cfg.pairCount; family--)
            {
                AddPairs(cfg, all.FindAll(c => c.family == family && !c.info.GunGivesAway), pairs);
                AddPairs(cfg, all.FindAll(c => c.family == family && c.info.GunGivesAway), pairs);
            }
            Shuffle(pairs);
            for (int i = 0; i < pairs.Count; i++)
            {
                pairs[i].index = i;
                pairs[i].moment = TuringMoments.ForIndex(cfg.moments, i);
            }
            return pairs;
        }

        /// <summary>What the settings page has to say about the recordings of the study: too few new ones, too few at all, or a person
        /// with another gun than the bots. Else empty.</summary>
        public static string SetupNote(SideBySideConfig cfg, IEnumerable<TuringLogMatchInfo> logs)
        {
            if (cfg == null || logs == null) return "";
            var cands = Candidates(cfg, logs);
            // without a limit AddPairs takes one from a match in each of its eight rounds
            int perMatch = cfg.maxPairsPerMatch > 0 ? cfg.maxPairsPerMatch : 8, left = cfg.pairCount;
            var from = new int[3];
            for (int family = 2; family >= 0; family--)
            {
                from[family] = Mathf.Min(left, perMatch * cands.FindAll(c => c.family == family).Count);
                left -= from[family];
            }
            var notes = new List<string>();
            int gun = cands.FindAll(c => c.info.GunGivesAway).Count;
            if (gun > 0)
            {
                // BuildPairs begins with the new matches with equal guns: how many of each fill the study alone
                int alike = cands.FindAll(c => c.family == 2 && !c.info.GunGivesAway).Count;
                int need = alike > 0 ? Mathf.CeilToInt(cfg.pairCount / (float)alike) : int.MaxValue;
                notes.Add($"IN {gun} OF {cands.Count} MATCHES THE PERSON HAS ANOTHER GUN OR SIGHT THAN THE BOTS: "
                          + (need <= perMatch ? "THEY ARE LEFT OUT." : "THAT GIVES HIM AWAY." + (need <= 6 ? $" MAX PER MATCH {need} LEAVES THEM OUT." : "")));
            }
            if (left > 0) notes.Add($"THE MATCHES HOLD ONLY {cfg.pairCount - left} OF {cfg.pairCount} SHOWCASES.");
            if (from[1] + from[0] > 0)
                notes.Add($"SHOWCASES FROM NEW RECORDINGS: {from[2]}, FROM OLDER ONES: {from[1]}" + (from[0] > 0 ? $", WITHOUT RECORDED POSES: {from[0]}" : "") + ".");
            return string.Join(" ", notes);
        }

        private static void AddPairs(SideBySideConfig cfg, List<LogCandidate> cands, List<SideBySidePair> pairs)
        {
            if (cands.Count == 0) return;
            // Spread the pairs over the matches: walk a shuffled list of matches, a random bot from each, repeat if short.
            Shuffle(cands);
            var usedBot = new HashSet<string>();
            var perMatch = new Dictionary<string, int>();
            for (int round = 0; pairs.Count < cfg.pairCount && round < 8; round++)
            {
                foreach (var c in cands)
                {
                    if (pairs.Count >= cfg.pairCount) break;
                    perMatch.TryGetValue(c.info.matchDir, out int used);
                    if (cfg.maxPairsPerMatch > 0 && used >= cfg.maxPairsPerMatch) continue;
                    var unseen = c.bots.FindAll(b => !usedBot.Contains(c.info.matchDir + "#" + b.id));
                    if (unseen.Count == 0) unseen = c.bots;          // every bot of the match was shown: again, at another moment
                    var bot = unseen[UnityEngine.Random.Range(0, unseen.Count)];
                    usedBot.Add(c.info.matchDir + "#" + bot.id);
                    perMatch[c.info.matchDir] = used + 1;
                    bool left = cfg.sides == SbsSides.HumanLeft || (cfg.sides == SbsSides.Random && UnityEngine.Random.value < 0.5f);
                    var pair = new SideBySidePair { index = pairs.Count, botArchetype = bot.arch, humanOnLeft = left, seconds = cfg.pairSeconds };
                    bool goesOn = cfg.longClips == SbsLongClips.ContinueInNextMatch;
                    float got = AddSegment(pair, c, bot, cfg.pairSeconds, goesOn);
                    // a long showcase carries on in other matches with a bot of the same kind (the human is the same player)
                    if (goesOn)
                    {
                        var pool = cands.FindAll(o => o != c && o.bots.Exists(b => ArchKey(b.arch) == ArchKey(bot.arch)));
                        Shuffle(pool);
                        int pi = 0;
                        while (got < cfg.pairSeconds - 5f && pi < pool.Count && pair.segments.Count < 24)
                        {
                            var o = pool[pi++];
                            var ob = o.bots.FindAll(b => ArchKey(b.arch) == ArchKey(bot.arch));
                            got += AddSegment(pair, o, ob[UnityEngine.Random.Range(0, ob.Count)], cfg.pairSeconds - got, goesOn);
                        }
                    }
                    pair.seconds = got;
                    pairs.Add(pair);
                }
            }
        }

        private static float AddSegment(SideBySidePair pair, LogCandidate c, (int id, string name, string arch) bot, float want, bool goesOn)
        {
            // a segment never asks for more than its match holds. A clip leaves out the time after a death, about half of a match;
            // a showcase that goes on in the next match counts with that, one that stops with its match takes what there is.
            float holds = goesOn ? c.info.durationSeconds * 0.55f : c.info.durationSeconds - 2f;
            float secs = Mathf.Min(want, Mathf.Max(15f, holds));
            pair.segments.Add(new SideBySideSegment
            {
                matchDir = c.info.matchDir,
                sessionLabel = c.info.sessionLabel,
                matchLabel = c.info.matchLabel,
                sceneName = c.info.sceneName,
                modeName = c.info.modeName,
                ticksCsvPath = c.info.ticksCsvPath,
                eventsCsvPath = c.info.eventsCsvPath,
                summaryCsvPath = c.info.summaryCsvPath,
                metaJsonPath = c.info.metaJsonPath,
                humanId = c.humanId,
                botId = bot.id,
                botName = bot.name,
                seconds = secs,
                weaponIndex = c.info.primaryWeaponIndex,
                scopeIndex = c.info.opticIndex,
                participantCount = c.info.participantCount,
                schema = c.info.schema,
                build = c.info.build
            });
            return secs;
        }

        private static LogCandidate ReadSummary(TuringLogMatchInfo info, SideBySideConfig cfg)
        {
            try
            {
                string[] lines = File.ReadAllLines(info.summaryCsvPath);
                if (lines.Length < 2) return null;
                var h = lines[0].Split(',');
                int cId = Array.IndexOf(h, "participant_id"), cName = Array.IndexOf(h, "display_name");
                int cHum = Array.IndexOf(h, "is_human"), cArch = Array.IndexOf(h, "archetype");
                if (cId < 0 || cHum < 0) return null;
                var c = new LogCandidate { info = info, family = TuringTestRunner.RecordingFamily(info.schema, info.hasPose) };
                for (int i = 1; i < lines.Length; i++)
                {
                    var cols = lines[i].Split(',');
                    if (cols.Length <= Mathf.Max(cId, cHum) || !int.TryParse(cols[cId].Trim(), out int pid)) continue;
                    if (cols[cHum].Trim() == "1") { if (c.humanId <= 0) c.humanId = pid; continue; }
                    string arch = cArch >= 0 && cArch < cols.Length ? cols[cArch].Trim() : "";
                    string k = ArchKey(arch);
                    bool ok = k == "Dumb" ? cfg.includeDumb : k == "LLM" ? cfg.includeLlm : cfg.includeHumanLike;
                    if (ok) c.bots.Add((pid, cName >= 0 && cName < cols.Length ? cols[cName].Trim() : $"Bot_{pid}", arch));
                }
                return c;
            }
            catch { return null; }
        }

        private static void LaunchSegment()
        {
            var p = CurrentPair;
            if (p == null || SegmentIndex >= p.segments.Count) return;
            var g = p.segments[SegmentIndex];
            var spec = SpecFromLog(g.matchDir, g.ticksCsvPath, g.eventsCsvPath, g.summaryCsvPath, g.metaJsonPath,
                                   g.sceneName, g.modeName, g.humanId, g.weaponIndex, g.scopeIndex, g.participantCount);
            spec.sideBySide = true;
            spec.isPractice = !Config.namesHidden;   // isPractice = real names on the soldiers
            spec.pairLeftActorId = p.humanOnLeft ? g.humanId : g.botId;
            spec.pairRightActorId = p.humanOnLeft ? g.botId : g.humanId;
            spec.durationSeconds = g.seconds;
            spec.clipStartMode = TuringMoments.StartMode(Config.moments);
            spec.moment = p.moment;
            spec.bothSameMoment = Config.bothSameMoment;
            spec.fixedClipStartT = g.startT;
            spec.blindLabel = $"SHOWCASE {p.index + 1}/{Pairs.Count}";
            Launch(spec);
        }

        /// <summary>Remembers where the current segment's clip starts, so a loop replays the same window.</summary>
        public static void NoteSegmentStart(float startT)
        {
            var p = CurrentPair;
            if (p == null || SegmentIndex >= p.segments.Count) return;
            if (p.segments[SegmentIndex].startT < 0f) p.segments[SegmentIndex].startT = startT;
            if (SegmentIndex == 0 && FirstSegmentStartT < 0f) FirstSegmentStartT = startT;
        }

        /// <summary>Loop a showcase that spans several matches: back to its first segment (same windows).</summary>
        public static void RestartPair(float watchedThisSegment)
        {
            if (CurrentPair == null) return;
            WatchedBeforeSegment += watchedThisSegment;
            SegmentIndex = 0;
            LoopPass++;
            LaunchSegment();
        }

        /// <summary>A single-match showcase was rewound in place.</summary>
        public static void NoteInPlaceLoop() => LoopPass++;

        /// <summary>The current segment ended and the showcase goes on in another match.</summary>
        public static void NextSegment(float watchedThisSegment, float segmentStartT)
        {
            if (!HasNextSegment) return;
            if (SegmentIndex == 0 && FirstSegmentStartT < 0f) FirstSegmentStartT = segmentStartT;
            WatchedBeforeSegment += watchedThisSegment;
            SegmentIndex++;
            LaunchSegment();
        }

        /// <summary>Records the judge's pick for the current pair (pick -1 = no answer in time) and moves on. Returns true when
        /// every pair is done (reveal now).</summary>
        public static bool RecordVerdict(int pick, int confidence, float clipStartT, float watchedSeconds, float decideSeconds)
        {
            var p = CurrentPair;
            if (p == null) return true;
            var parts = new List<string>();
            foreach (var g in p.segments)
                parts.Add(string.Join("|", TuringTestRunner.ShortMatchDir(g.matchDir), g.humanId.ToString(CultureInfo.InvariantCulture),
                    g.botId.ToString(CultureInfo.InvariantCulture), g.startT < 0f ? "not shown" : g.startT.ToString("0.0", CultureInfo.InvariantCulture),
                    g.seconds.ToString("0.0", CultureInfo.InvariantCulture)));
            var first = p.segments.Count > 0 ? p.segments[0] : new SideBySideSegment();
            var replay = LR2.World.TelemetryMatchReplayer.Instance;
            Results.Add(new SideBySideResult
            {
                pairIndex = p.index,
                matchLabel = p.MatchLabel,
                botArchetype = p.botArchetype,
                humanOnLeft = p.humanOnLeft,
                answered = pick >= 0,
                pickedLeft = pick == 0,
                confidence1to5 = Mathf.Clamp(confidence, 1, 5),
                correct = pick >= 0 && (pick == 0) == p.humanOnLeft,
                clipStartT = FirstSegmentStartT >= 0f ? FirstSegmentStartT : clipStartT,
                watchedSeconds = WatchedBeforeSegment + watchedSeconds,
                decideSeconds = decideSeconds,
                loops = LoopPass,
                moment = string.IsNullOrEmpty(ShownMoment) ? MomentLabel(p) : ShownMoment,
                humanId = first.humanId,
                botId = first.botId,
                parts = string.Join(";", parts),
                fromPoseLog = replay != null && replay.UsingPoseLog,
                recordingBuild = first.build,
                recordingSchema = first.schema
            });
            PairIndex++;
            SegmentIndex = 0;
            WatchedBeforeSegment = 0f;
            FirstSegmentStartT = -1f;
            ClearLoopState();
            Export();         // after every answer, into the same file: a crash in the next showcase takes none of them
            if (PairIndex >= Pairs.Count)
            {
                RevealReady = true;
                return true;
            }
            LaunchSegment();
            return false;
        }

        /// <summary>What the showcase shows: GUNFIGHT, CALM ... (or MATCH START / RANDOM).</summary>
        public static string MomentLabel(SideBySidePair p)
        {
            if (p == null) return "";
            var m = Config.moments;
            return m == TuringMomentMode.MatchStart || m == TuringMomentMode.Random ? TuringMoments.Label(m) : TuringMoments.Label(p.moment);
        }

        /// <summary>The check writes its made-up answers here, and none among those of the study.</summary>
        internal static string ExportTo;
        private static string s_stamp = "";      // the study's start, in the name of its file

        public static void Export()
        {
            if (Export(() => ExportTo ?? Path.Combine(TuringTestRunner.TuringLogsRoot, "SideBySide")) || ExportTo != null) return;
            Export(() => Path.Combine(ExperimentPaths.SpareLogsRoot, "TuringTests", "SideBySide"));     // the game's folder cannot be written
        }

        private static bool Export(Func<string> folder)
        {
            try
            {
                string dir = folder();
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, $"SideBySide_{s_stamp}.csv");
                var sb = new StringBuilder();
                sb.AppendLine("pair,match,bot_archetype,human_side,picked_side,answered,correct,confidence,clip_start_s,watched_s,decide_s,pair_seconds,segments,loops,moment," +
                              "human_id,bot_id,parts,from_pose_log,rec_build,rec_schema,test_build");
                foreach (var r in Results)
                {
                    var p = r.pairIndex < Pairs.Count ? Pairs[r.pairIndex] : null;
                    sb.AppendLine(string.Join(",", (r.pairIndex + 1).ToString(CultureInfo.InvariantCulture), r.matchLabel, r.botArchetype,
                        r.humanOnLeft ? "L" : "R", !r.answered ? "-" : r.pickedLeft ? "L" : "R", r.answered ? "1" : "0", r.correct ? "1" : "0",
                        r.confidence1to5.ToString(CultureInfo.InvariantCulture),
                        r.clipStartT.ToString("0.0", CultureInfo.InvariantCulture), r.watchedSeconds.ToString("0.0", CultureInfo.InvariantCulture),
                        r.decideSeconds.ToString("0.0", CultureInfo.InvariantCulture),
                        (p != null ? p.seconds : 0f).ToString("0", CultureInfo.InvariantCulture),
                        (p != null ? p.segments.Count : 0).ToString(CultureInfo.InvariantCulture),
                        r.loops.ToString(CultureInfo.InvariantCulture), r.moment,
                        r.humanId.ToString(CultureInfo.InvariantCulture), r.botId.ToString(CultureInfo.InvariantCulture), "\"" + r.parts + "\"",
                        r.fromPoseLog ? "1" : "0", r.recordingBuild, r.recordingSchema.ToString(CultureInfo.InvariantCulture), TuringTestRunner.RunningBuild));
                }
                File.WriteAllText(path, sb.ToString());
                File.WriteAllText(Path.ChangeExtension(path, ".config.json"), JsonUtility.ToJson(Config, true));
                ExportedCsvPath = path;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LR2 SideBySide] export failed: " + e.Message);
                return false;
            }
        }

        public static void ExitToMenu()
        {
            ExportUnfinished();
            Reset();
            PlayerPicks.GiveBack();
            LLMCommanderConfig.ExperimentModeOverride = null;   // review r1: normal matches must get their LLM mode back
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.Active = false;
            SkirmishSetup.BlindMode = false;
            LR2Session.ActiveSettings = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Application.CanStreamedLevelBeLoaded(LR2Session.MenuScene)) SceneManager.LoadScene(LR2Session.MenuScene);
        }

        public static void Reset()
        {
            Mode = ReplayStudioMode.None;
            PendingSpec = null;
            Pairs.Clear();
            Results.Clear();
            PairIndex = 0;
            SegmentIndex = 0;
            WatchedBeforeSegment = 0f;
            FirstSegmentStartT = -1f;
            RevealReady = false;
            ClearLoopState();
        }

        private static void ClearLoopState()
        {
            ShownMoment = "";
            LoopPass = 0;
            LoopPick = -1;
            LoopConfidence = 3;
            LoopDecideElapsed = 0f;
            LoopVerdictOpen = false;
        }

        // ------------------------------------------------------------------ helpers
        private static TuringTrialSpec SpecFromLog(string dir, string ticks, string events, string summary, string meta, string scene,
                                                   string modeName, int humanId, int weaponIdx, int scopeIdx, int participants)
        {
            GameModeType mode = TuringTestRunner.ResolveGameMode(modeName);
            return new TuringTrialSpec
            {
                source = TuringTrialSource.HumanLogPlayback,
                logMatchDir = dir,
                ticksCsvPath = ticks,
                eventsCsvPath = events,
                summaryCsvPath = summary,
                metaJsonPath = meta,
                humanActorId = humanId,
                sceneName = scene,
                mapIndex = TuringTestRunner.ResolveMapIndex(scene),
                mode = mode,
                participantCount = Mathf.Clamp(participants, 2, 12),
                weaponIndex = weaponIdx,
                scopeIndex = scopeIdx
            };
        }

        private static void Launch(TuringTrialSpec spec)
        {
            PendingSpec = spec;
            MatchSettings template = null;
            try { template = _templateResolver != null ? _templateResolver(spec.mode) : null; } catch { }
            if (template == null && MatchManager.Instance != null) template = MatchManager.Instance.Settings;

            PlayerPicks.PutAside();
            LR2Session.SelectedMapIndex = spec.mapIndex;
            LR2Session.SelectedPrimaryWeapon = spec.weaponIndex;
            LR2Session.SelectedPrimaryScope = spec.scopeIndex;
            // the studio drives the clock; the match must neither end nor count down on its own
            float limit = 36000f;
            ModeRuleConfig rc = LR2Session.LoadModeRules(template);
            rc.scoreLimit = 9999;
            rc.timeLimitSeconds = limit;
            rc.respawnDelay = 1.5f;
            rc.spawnOrbs = false;

            SkirmishSetup.Bots.Clear();
            LLMCommanderConfig.ExperimentModeOverride = LlmIntegrationMode.Off;
            SkirmishSetup.Mode = spec.mode;
            SkirmishSetup.PlayerSpectates = true;
            SkirmishSetup.PlayerTeam = TeamId.None;
            SkirmishSetup.BlindMode = Mode == ReplayStudioMode.SideBySide && Config.namesHidden;
            SkirmishSetup.Active = true;

            LR2Session.PrepareMatchWithTemporaryRules(template, spec.mode, rc);   // review: never kept as the player's rules
            if (LR2Session.PendingSettings != null)
            {
                LR2Session.PendingSettings.mode = spec.mode;
                LR2Session.PendingSettings.countdownSeconds = 0f;
                LR2Session.PendingSettings.timeLimitSeconds = limit;
                LR2Session.PendingSettings.scoreLimit = 9999;
            }

            if (_launchScene != null)
            {
                var launch = _launchScene;
                _launchScene = null; // later pairs load the scene directly
                launch(template);
            }
            else
            {
                if (SideBySideView.Instance != null) SideBySideView.Instance.enabled = false;   // its showcase is over: no key, no clock, no second load
                LR2.UI.LR2LoadingIntro.LoadMap(LR2Session.CurrentMapScene, LR2Session.MapDisplayNames[LR2Session.SelectedMapIndex]);
            }
        }

        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
