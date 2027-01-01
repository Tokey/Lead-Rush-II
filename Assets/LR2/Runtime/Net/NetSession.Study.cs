// B320: the Turing test for two PCs, and the lobby edits of an admin who is not the server.
//
// The test: one person is the playtester and plays every round. The other person is the proctor. In a "person" round the
// proctor plays. In a "bot" round the AI plays the proctor's own soldier on the proctor's own PC, through the same
// connection, and the proctor's screen shows it playing. After each round the playtester says whether the opponent was
// a person or a bot. The server keeps the schedule and writes one row for each answer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.Net
{
    public enum NetStudyPhase : byte { Off, Playing, Asking, Break, Done }
    public enum NetStudyOrder : byte { PersonFirst, BotFirst, Random, Custom }

    public static class NetRoles
    {
        public const byte Player = 0, Playtester = 1, Proctor = 2;
        public static readonly string[] Names = { "PLAYER", "PLAYTESTER", "PROCTOR" };
    }

    /// <summary>What an admin who is not the server may ask the server to do.</summary>
    public enum NetLobbyAction : byte { Start, ReturnToLobby, AddServerBot, AddClientBot, Remove, FillBots, StudyNext }

    public sealed partial class NetSession
    {
        // ================================================================ who may edit
        /// <summary>This PC may change the lobby: it is the server, or the server made this player the admin (a server
        /// without a player of its own gives that to the first person who joins).</summary>
        public bool CanEdit => Role == NetRole.Host || (Role == NetRole.Client && LocalPlayer != null && LocalPlayer.admin);

        /// <summary>This PC may start the next round of a test by hand: who runs the lobby, and the proctor. The playtester can be
        /// the one who runs the lobby and never gets that button, so without the proctor nobody would have it.</summary>
        public bool CanStartRound => CanEdit || (LocalPlayer != null && Lobby.turing && LocalPlayer.role == NetRoles.Proctor);

        /// <summary>Server without a player of its own: exactly one person is the admin while anyone is there. In a Turing test
        /// someone who does not answer in it comes first.</summary>
        private void EnsureAdmin()
        {
            if (Role != NetRole.Host || !Dedicated) return;
            NetPlayer first = null;
            foreach (var p in Lobby.players)
            {
                if (p.kind != NetPlayerKind.Human) continue;
                if (p.admin) return;
                if (first == null || (ShouldScrubFor(first) && !ShouldScrubFor(p))) first = p;
            }
            if (first != null) first.admin = true;
        }

        private void SendEdit()
        {
            var w = Begin(NetMsg.LobbyEdit);
            Lobby.Write(w);
            SendToServer(w, true);
        }

        private void SendAction(NetLobbyAction action, int arg = 0)
        {
            var w = Begin(NetMsg.LobbyAction);
            w.Byte((byte)action); w.I32(arg);
            SendToServer(w, true);
        }

        /// <summary>Server: an admin's copy of the lobby arrived. Only what an admin may set is taken from it.</summary>
        private void ApplyEdit(NetPlayer from, ref NetReader r)
        {
            if (from == null || !from.admin) return;
            // a playtester's copy never held the order of the rounds, so it cannot give it back either
            bool knowsOrder = !ShouldScrubFor(from);
            var t = new NetLobby();
            t.Read(ref r);
            if (!r.Ok) return;
            var L = Lobby;
            if (!L.inMatch)
            {
                L.mapIndex = Mathf.Clamp(t.mapIndex, 0, LR2Session.MapScenes.Length - 1);
                L.mode = (byte)Mathf.Clamp(t.mode, 0, 2);
                L.scoreLimit = Mathf.Clamp(t.scoreLimit, 1, 999);
                L.timeLimitSeconds = Seconds(t.timeLimitSeconds, 30f, 7200f, L.timeLimitSeconds);
                L.respawnDelay = Seconds(t.respawnDelay, 0f, 30f, L.respawnDelay);
                L.countdownSeconds = Seconds(t.countdownSeconds, 0f, 30f, L.countdownSeconds);
                L.specialWeapons = (byte)Mathf.Clamp(t.specialWeapons, 0, 3);
                L.turing = t.turing && LR2Edition.Research;
                L.rounds = Mathf.Clamp(t.rounds, 1, 40);
                L.roundSeconds = Seconds(t.roundSeconds, 10f, 3600f, L.roundSeconds);
                if (knowsOrder)
                {
                    L.order = (byte)Mathf.Clamp(t.order, 0, 3);
                    L.orderText = Short(t.orderText, 40);
                }
            }
            L.breakSeconds = Seconds(t.breakSeconds, 0f, 600f, L.breakSeconds);
            L.manualNext = t.manualNext;
            L.askConfidence = t.askConfidence;
            L.reveal = t.reveal;
            L.answerSeconds = Seconds(t.answerSeconds, 0f, 600f, L.answerSeconds);
            L.preset = Short(t.preset, 32);
            L.settings.TakeLimited(t.settings);
            L.blind = t.blind;
            foreach (var tp in t.players)
            {
                var p = L.Find(tp.id);
                if (p == null) continue;
                p.team = tp.team <= 2 ? tp.team : (byte)0;
                if (!StudyRuns || p.kind != NetPlayerKind.Human) // the bot of a running test stays the one it began with
                {
                    p.difficulty = Mathf.Clamp(tp.difficulty, 0, 5);
                    p.archetype = (byte)Mathf.Clamp(tp.archetype, 0, 3);
                    p.subtype = (byte)Mathf.Clamp(tp.subtype, 0, 2);
                    if (!LR2Edition.Research && p.archetype == (byte)LR2.AI.BotArchetype.LlmEnhanced) // not in the public edition
                        p.archetype = (byte)LR2.AI.BotArchetype.HumanFitted;
                }
                tp.condition.Limit();
                p.condition = tp.condition;
                if (!L.inMatch) p.role = tp.role <= 2 ? tp.role : (byte)0;
            }
            MarkLobby();
        }

        /// <summary>A time from another PC: inside its range, or the old one when it is no number (Mathf.Clamp lets that through).</summary>
        private static float Seconds(float v, float min, float max, float old) => float.IsNaN(v) ? old : Mathf.Clamp(v, min, max);
        private static string Short(string s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length > max ? s.Substring(0, max) : s;

        private void ApplyAction(NetPlayer from, ref NetReader r)
        {
            if (from == null) return;
            var action = (NetLobbyAction)r.Byte();
            int arg = r.I32();
            if (!r.Ok || !(from.admin || (action == NetLobbyAction.StudyNext && IsProctor(from)))) return;
            switch (action)
            {
                case NetLobbyAction.Start: StartMatch(); break;
                case NetLobbyAction.ReturnToLobby: ReturnToLobby(); break;
                case NetLobbyAction.AddServerBot: AddServerBot(); break;
                case NetLobbyAction.AddClientBot: AddClientBot(); break;
                case NetLobbyAction.Remove: Remove(arg); break;
                case NetLobbyAction.FillBots: FillBots(); break;
                case NetLobbyAction.StudyNext: StudyNext(); break;
            }
        }

        /// <summary>Bots on the server until the lobby is full.</summary>
        public void FillBots()
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.FillBots); return; }
            for (int i = 0; i < NetLobby.MaxPlayers && Lobby.players.Count + BotsStarting() < NetLobby.MaxPlayers; i++)
                if (AddServerBot() == null) break;
        }

        // ================================================================ the fair host
        private bool _fairPending;
        private int _fairPort;
        private double _fairDeadline, _fairRetryAt;

        /// <summary>
        /// Starts a server program on this PC that has no player of its own, and joins it. The person who hosts then
        /// plays through the same path as everyone else (commands to the server, snapshots back), and the CONDITIONS
        /// page can give the host a network condition like any other player.
        /// </summary>
        public bool HostFair(int port)
        {
            if (NetCross.Phone) { Status = "A phone cannot start a second game."; return false; }
            if (Role != NetRole.Off) return false;
            if (Application.isEditor) { Status = "The fair host starts a second copy of the built game. The editor cannot do that."; return false; }
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                string logs = LR2.World.ExperimentTelemetryRecorder.CliOutputRoot; // a scripted run that names the folder of its logs
                logs = string.IsNullOrEmpty(logs) ? "" : " -lr2TelemetryOut \"" + logs.TrimEnd('\\') + "\"";
                // B329: that program looks like a scripted run to itself, so it is told what this game would do
                logs += LR2.World.NetWorld.Wanted ? " -lr2NetWalls" : " -lr2NoNetWalls";
                if (!LR2.World.LR2Levolution.Wanted) logs += " -lr2NoLevolution";
                foreach (string flag in new[] { "-lr2NoBricks", "-lr2OldBreaks", "-lr2NoWallChunks", "-lr2NoWallPaths", "-lr2NoCollapse", "-lr2NoDebrisDamage", "-lr2NoLintels", "-lr2NoRoofs", "-lr2NoRoofFall",
                    "-lr2NoSmoothSlide", "-lr2NoBumps", "-lr2NoStairs", "-lr2NoWallBlock", "-lr2NoFalls", "-lr2NoBodyAnim" })
                    if (LR2RunFlags.HasFlag(flag)) logs += " " + flag;
                if (LR2RunFlags.HasFlag("-lr2LevoAt")) logs += " -lr2LevoAt " + LR2RunFlags.Number("-lr2LevoAt", 30f).ToString(CultureInfo.InvariantCulture);
                if (LR2RunFlags.HasFlag("-lr2NetWallCheck") || LR2RunFlags.HasFlag("-lr2NetTest")) logs += " -lr2NetWallCheck";
                if (LR2RunFlags.HasFlag("-lr2NetWallShots")) logs += " -lr2NetWallShots " + LR2RunFlags.Number("-lr2NetWallShots", 4f).ToString("0", CultureInfo.InvariantCulture);
                var info = new System.Diagnostics.ProcessStartInfo(exe,
                    "-lr2Server -lr2ServerOwned -lr2BareMuzzle -lr2NetPort " + port.ToString(CultureInfo.InvariantCulture)
                    // a backslash before the closing quote would take the quote, and the flags after it, into the name
                    + " -lr2NetName \"" + LocalName.Replace("\"", "").TrimEnd('\\') + "\"" + logs + " -lr2Mute -screen-fullscreen 0 -screen-width 640 -screen-height 360")
                {
                    UseShellExecute = false
                };
                System.Diagnostics.Process.Start(info);
            }
            catch (Exception e)
            {
                Status = "Could not start the server: " + e.Message;
                return false;
            }
            StopBrowse();
            _fairPending = true;
            _fairPort = port;
            _fairDeadline = NetTime.Now + 60.0;
            _fairRetryAt = NetTime.Now + 5.0;
            Status = "Starting the server ...";
            return true;
        }

        public bool FairPending => _fairPending;

        /// <summary>Runs every frame, also with no connection open.</summary>
        private void FairUpdate(double now)
        {
            if (!_fairPending) return;
            if (Role == NetRole.Client && !Connecting && LocalId != 0) { _fairPending = false; return; } // in
            if (now > _fairDeadline)
            {
                _fairPending = false;
                if (Role == NetRole.Off) Status = "The server did not answer within 60 s.";
                return;
            }
            if (Role == NetRole.Off && now >= _fairRetryAt)
            {
                _fairRetryAt = now + 6.0;
                Join("127.0.0.1", _fairPort);
                Status = "Starting the server ...";
            }
        }

        // ================================================================ the Turing test for two PCs
        private readonly List<bool> _studyBot = new List<bool>();
        private readonly Dictionary<int, (byte guess, byte confidence, double seconds)> _studyAnswers = new Dictionary<int, (byte, byte, double)>();
        private readonly List<string> _studyLines = new List<string>();
        private readonly Dictionary<int, string> _studyStats = new Dictionary<int, string>();
        private double _studyPhaseAt, _studyPhaseUntil;
        private bool _studyStartPending;
        private string _studyPath, _studySession;
        private int _studyCorrect, _studyAnswered;
        // The bot of the bot rounds as it was set when the round began, and whether someone of the test was gone in it.
        private int _studyLevel;
        private string _studyArchetype = "", _studySubtype = "";
        private bool _studyCut;
        // Who lost the connection during this test, by name: the place is kept for them.
        private readonly Dictionary<string, Link> _studyGone = new Dictionary<string, Link>();
        private string _studyAdmin; // who ran the lobby when the test began (a server without a player of its own)

        /// <summary>Proctor's view of the results so far, one line for each round.</summary>
        public string StudySummary { get; private set; } = "";
        /// <summary>The round this PC's player has answered (a playtester's PC).</summary>
        public int StudyAnsweredRound { get; private set; }
        public string StudyLogPath => _studyPath;

        /// <summary>A test is on its way: from the first round until the results are shown.</summary>
        public bool StudyRuns => StudyOpen && (NetStudyPhase)Lobby.phase != NetStudyPhase.Done;
        /// <summary>From the first round until everyone is back in the lobby: who drops out in this time has a place to come back to.</summary>
        private bool StudyOpen => Lobby.turing && (NetStudyPhase)Lobby.phase != NetStudyPhase.Off;

        private static bool IsTester(NetPlayer p) => p.kind != NetPlayerKind.ServerBot && p.role == NetRoles.Playtester;
        private static bool IsProctor(NetPlayer p) => p.kind == NetPlayerKind.Human && p.role == NetRoles.Proctor;

        private bool HasTester()
        {
            foreach (var p in Lobby.players) if (IsTester(p) && Heard(p)) return true;
            return false;
        }

        /// <summary>The question is on a playtester's screen. Who has just joined again loads the map first.</summary>
        private bool TesterSeesQuestion()
        {
            foreach (var p in Lobby.players) if (IsTester(p) && (p.peer < 0 || p.loaded) && Heard(p)) return true;
            return false;
        }

        private bool HasProctor()
        {
            foreach (var p in Lobby.players) if (IsProctor(p) && Heard(p)) return true;
            return false;
        }

        /// <summary>Why the test cannot start, or null when it can.</summary>
        public string StudyProblem()
        {
            if (!HasTester()) return "The test needs a playtester: set one player's role to PLAYTESTER.";
            if (!HasProctor()) return "The test needs a proctor: set one person's role to PROCTOR.";
            return null;
        }

        /// <summary>After a round the test waits for someone who lost the connection: what the screens say, or null. The question
        /// needs a playtester, the next round needs both.</summary>
        public string StudyWaits()
        {
            if (!StudyRuns || (NetStudyPhase)Lobby.phase == NetStudyPhase.Playing) return null;
            string who = !HasTester() ? "playtester" : (NetStudyPhase)Lobby.phase == NetStudyPhase.Break && !HasProctor() ? "proctor" : null;
            return who == null ? null : "The " + who + " is not connected. The test waits until they join again under the same name.";
        }

        /// <summary>Server: a player is about to leave the lobby. Their part in a running test is kept.</summary>
        private void StudyLeft(Link link)
        {
            if (!StudyOpen) return;
            if (link.player.role != NetRoles.Player) _studyCut = true;
            _studyGone[link.player.name] = link;
        }

        /// <summary>Server: the name that a PC had when it lost the connection during this test, or null. Without this two PCs with
        /// the same name in their settings would get each other's place when they come back in another order.</summary>
        private string StudyName(string asked, IPEndPoint address)
        {
            if (!StudyOpen || address == null) return null;
            foreach (var kv in _studyGone)
            {
                if (kv.Value.asked != asked || !address.Address.Equals(kv.Value.from)) continue;
                bool taken = false;
                foreach (var p in Lobby.players) if (p.name == kv.Key) taken = true;
                if (!taken) return kv.Key;
            }
            return null;
        }

        /// <summary>
        /// Server: someone joins during a test. A person who lost the connection takes the old place again under the old name:
        /// role, team, bot, condition, an answer already given, and the lobby if they ran it. Without that the test would
        /// go on with a second playtester and no proctor.
        /// </summary>
        private void StudyReturn(NetPlayer p)
        {
            if (!StudyOpen || !_studyGone.TryGetValue(p.name, out var gone) || gone.player.kind != p.kind) return;
            var old = gone.player;
            _studyGone.Remove(p.name);
            p.role = old.role; p.team = old.team;
            // whether the AI plays for a proctor belongs to the round of now, not to the one in which they dropped out
            p.pilot = IsProctor(p) && Lobby.round >= 1 && Lobby.round <= _studyBot.Count ? _studyBot[Lobby.round - 1] : old.pilot;
            p.difficulty = old.difficulty; p.archetype = old.archetype; p.subtype = old.subtype;
            p.weapon = old.weapon; p.scope = old.scope;
            p.condition = old.condition;
            if (p.name == _studyAdmin)
            {
                foreach (var q in Lobby.players) q.admin = false; // whoever stood in for them
                p.admin = true;
            }
            if (_studyAnswers.TryGetValue(old.id, out var answer)) { _studyAnswers.Remove(old.id); _studyAnswers[p.id] = answer; }
            if (_studyStats.TryGetValue(old.id, out string stats)) _studyStats[p.id] = stats;
            Debug.Log("[LR2] B320 study: " + p.name + " is back as " + NetRoles.Names[Mathf.Clamp(p.role, 0, 2)]);
        }

        /// <summary>Roles for a test that was just switched on: whoever runs the lobby is the proctor, every other
        /// person or client bot is a playtester. Roles that are already set stay.</summary>
        public void StudyDefaultRoles()
        {
            bool any = false;
            foreach (var p in Lobby.players) if (p.role != NetRoles.Player) any = true;
            if (any) return;
            foreach (var p in Lobby.players)
            {
                if (p.kind == NetPlayerKind.ServerBot) continue;
                p.role = p.isHost || p.admin ? NetRoles.Proctor : NetRoles.Playtester;
            }
        }

        /// <summary>The order of the rounds: true where the AI plays the proctor's soldier.</summary>
        public static List<bool> StudySchedule(NetStudyOrder order, string text, int rounds, uint seed)
        {
            var list = new List<bool>();
            rounds = Mathf.Clamp(rounds, 1, 40);
            if (order == NetStudyOrder.Custom)
            {
                var marks = new List<bool>();
                foreach (char ch in (text ?? "").ToUpperInvariant())
                {
                    if (ch == 'B') marks.Add(true);
                    else if (ch == 'P' || ch == 'H') marks.Add(false);
                }
                if (marks.Count == 0) { marks.Add(false); marks.Add(true); }
                for (int i = 0; i < rounds; i++) list.Add(marks[i % marks.Count]);
                return list;
            }
            if (order == NetStudyOrder.Random)
            {
                // half of each, in a shuffled order; an odd round out is a coin toss
                var rng = new System.Random(unchecked((int)seed));
                for (int i = 0; i < rounds / 2; i++) { list.Add(false); list.Add(true); }
                if (list.Count < rounds) list.Add(rng.Next(2) == 1);
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (list[i], list[j]) = (list[j], list[i]);
                }
                return list;
            }
            for (int i = 0; i < rounds; i++) list.Add(((i & 1) == 1) == (order == NetStudyOrder.PersonFirst));
            return list;
        }

        /// <summary>Server: begins the test with round 1.</summary>
        public void StartStudy()
        {
            if (Role != NetRole.Host || Loading) return;
            string problem = StudyProblem();
            if (problem != null) { Status = problem; LobbyChanged?.Invoke(); return; }
            var L = Lobby;
            L.rounds = Mathf.Clamp(L.rounds, 1, 40);
            _studyBot.Clear();
            _studyBot.AddRange(StudySchedule((NetStudyOrder)L.order, L.orderText, L.rounds, Unforeseen()));
            _studyLines.Clear();
            _studyGone.Clear();
            _studyAdmin = null;
            foreach (var p in L.players) if (p.admin) _studyAdmin = p.name;
            _studyCorrect = 0; _studyAnswered = 0;
            StudySummary = "";
            foreach (var p in L.players) SendStudySummary(p); // the results of an earlier test leave the screens
            _studySession = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            _studyPath = NetLog.NewSessionFile(L.logSession, "study_" + _studySession + ".csv", StudyHeader);
            Debug.Log("[LR2] B320 study: " + L.rounds + " rounds of " + L.roundSeconds.ToString("0", CultureInfo.InvariantCulture) + " s, order "
                      + ScheduleText() + ", results in " + (_studyPath ?? "no file"));
            StudyBeginRound(1);
        }

        /// <summary>The columns of the results: one row for each playtester and round. match_id names the folders of that round (NetLog).</summary>
        private const string StudyHeader =
            "time,session,match_id,round,rounds,truth,playtester_id,playtester,guess,correct,confidence,answer_s,opponents,bot_level,round_s,map,mode,"
            + "profile,settings_hash,playtester_kills,playtester_deaths,opponent_kills,opponent_deaths,playtester_ping_ms,opponent_ping_ms,"
            + "playtester_condition,opponent_condition,bot_archetype,bot_subtype,interrupted\n";

        private string ScheduleText()
        {
            var sb = new StringBuilder();
            foreach (bool b in _studyBot) sb.Append(b ? 'B' : 'P');
            return sb.ToString();
        }

        private void StudyBeginRound(int round)
        {
            var L = Lobby;
            if (round < 1 || round > _studyBot.Count) return;
            L.round = round;
            bool bot = _studyBot[round - 1];
            _studyCut = false;
            foreach (var p in L.players)
            {
                if (!IsProctor(p)) continue;
                p.pilot = bot;
                _studyLevel = Mathf.Clamp(p.difficulty, 0, 5);
                var type = (LR2.AI.BotArchetype)Mathf.Clamp(p.archetype, 0, 3);
                _studyArchetype = type.ToString();
                // what the bot really gets: HumanLike always plays with the research profile (MatchManager.NetMakeAiPilot),
                // and the other kinds have no profile
                _studySubtype = type == LR2.AI.BotArchetype.HumanLike ? LR2.AI.HumanBotSubtype.Research.ToString()
                    : type == LR2.AI.BotArchetype.HumanFitted ? ((LR2.AI.HumanBotSubtype)Mathf.Clamp(p.subtype, 0, 2)).ToString() : "";
            }
            L.phase = (byte)NetStudyPhase.Playing;
            L.lastTruth = 0;
            L.phaseLeft = 0;
            _studyAnswers.Clear();
            _studyStats.Clear();
            if (Loading) { _studyStartPending = true; return; }
            _studyStartPending = false;
            StartMatchNow();
        }

        /// <summary>Server: the proctor starts the next round by hand.</summary>
        public void StudyNext()
        {
            if (Role == NetRole.Client) { if (CanStartRound) SendAction(NetLobbyAction.StudyNext); return; }
            if (Role != NetRole.Host || (NetStudyPhase)Lobby.phase != NetStudyPhase.Break) return;
            if (StudyWaits() != null) return;
            StudyBeginRound(Lobby.round + 1);
        }

        /// <summary>The playtester's answer: guess 1 a person, 2 a bot; confidence 1 to 5 (0 not asked).</summary>
        public void StudyAnswer(int guess, int confidence)
        {
            StudyAnsweredRound = Lobby.round;
            if (Role == NetRole.Host) { TakeAnswer(LocalPlayer, (byte)guess, (byte)confidence); return; }
            var w = Begin(NetMsg.Rating);
            w.Byte((byte)Lobby.round); w.Byte((byte)guess); w.Byte((byte)confidence);
            SendToServer(w, true);
        }

        private void StudyCheckAskingComplete()
        {
            if (Role != NetRole.Host || !Lobby.turing || (NetStudyPhase)Lobby.phase != NetStudyPhase.Asking) return;
            bool asked = false; // with nobody left to ask the question waits for the playtester to come back
            foreach (var p in Lobby.players)
            {
                if (!IsTester(p)) continue;
                if (!_studyAnswers.ContainsKey(p.id)) return;
                asked = true;
            }
            if (asked) StudyCloseRound();
        }

        private void TakeAnswer(NetPlayer from, byte guess, byte confidence)
        {
            if (from == null || Role != NetRole.Host || (NetStudyPhase)Lobby.phase != NetStudyPhase.Asking) return;
            if (from.role != NetRoles.Playtester || _studyAnswers.ContainsKey(from.id) || guess < 1 || guess > 2) return;
            _studyAnswers[from.id] = (guess, (byte)Mathf.Clamp(confidence, 0, 5), NetTime.Now - _studyPhaseAt);
            StudyCheckAskingComplete();
        }

        /// <summary>Server: the round's match ended. The playtesters are asked.</summary>
        internal void StudyMatchEnded(NetGame game)
        {
            if (Role != NetRole.Host || !Lobby.turing || (NetStudyPhase)Lobby.phase != NetStudyPhase.Playing) return;
            _studyStats.Clear();
            if (game != null)
                foreach (var e in game.Ents)
                    if (e.c != null) _studyStats[e.id] = e.c.stats.kills + "," + e.c.stats.deaths;
            Lobby.phase = (byte)NetStudyPhase.Asking;
            _studyPhaseAt = NetTime.Now;
            _studyPhaseUntil = Lobby.answerSeconds > 0f ? _studyPhaseAt + Lobby.answerSeconds : double.MaxValue;
            MarkLobby();
        }

        private void StudyCloseRound()
        {
            var L = Lobby;
            var ci = CultureInfo.InvariantCulture;
            bool bot = L.round >= 1 && L.round <= _studyBot.Count && _studyBot[L.round - 1];
            var opp = new StringBuilder();
            string oppStats = "0,0", oppCond = "";
            int oppPing = 0;
            var testers = new List<NetPlayer>();
            var proctors = new List<NetPlayer>();
            foreach (var p in L.players)
            {
                if (IsTester(p)) testers.Add(p);
                else if (IsProctor(p)) proctors.Add(p);
                else continue;
                if (!Heard(p)) _studyCut = true; // their game crashed near the end of the round
            }
            foreach (var gone in _studyGone.Values) // who has done their part and is not connected now
            {
                var p = gone.player;
                if (IsTester(p) && _studyAnswers.ContainsKey(p.id)) testers.Add(p);
                else if (IsProctor(p)) proctors.Add(p);
            }
            foreach (var p in proctors)
            {
                if (opp.Length > 0) opp.Append('|');
                opp.Append(p.name);
                if (_studyStats.TryGetValue(p.id, out string st)) oppStats = st;
                oppPing = p.pingMs;
                oppCond = p.condition != null ? p.condition.preset : "";
            }
            string map = LR2Session.MapDisplayNames[Mathf.Clamp(L.mapIndex, 0, LR2Session.MapDisplayNames.Length - 1)];
            var log = NetLog.Current;
            var rows = new StringBuilder();
            var line = new StringBuilder("Round " + L.round + ": " + (bot ? "BOT" : "PERSON"));
            foreach (var p in testers)
            {
                bool has = _studyAnswers.TryGetValue(p.id, out var a);
                bool correct = has && (a.guess == 2) == bot;
                if (has) { _studyAnswered++; if (correct) _studyCorrect++; }
                line.Append("   " + p.name + (has ? " said " + (a.guess == 2 ? "BOT" : "PERSON") + (a.confidence > 0 ? " (sure " + a.confidence + " of 5)" : "")
                                                    + (correct ? ", right" : ", wrong") : " gave no answer"));
                rows.Append(string.Join(",", new[]
                {
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", ci), _studySession, log != null ? log.match : "", L.round.ToString(ci), L.rounds.ToString(ci), bot ? "bot" : "person",
                    p.id.ToString(ci), Csv(p.name), has ? (a.guess == 2 ? "bot" : "person") : "", has ? (correct ? "1" : "0") : "",
                    has && a.confidence > 0 ? a.confidence.ToString(ci) : "", has ? a.seconds.ToString("F1", ci) : "", Csv(opp.ToString()),
                    _studyLevel.ToString(ci), L.roundSeconds.ToString("0", ci), Csv(map), L.mode.ToString(ci), Csv(L.preset), L.settings.Hash().ToString(ci),
                    _studyStats.TryGetValue(p.id, out string mine) ? mine : "0,0", oppStats, p.pingMs.ToString(ci), oppPing.ToString(ci),
                    Csv(p.condition != null ? p.condition.preset : ""), Csv(oppCond), _studyArchetype, _studySubtype, _studyCut ? "1" : "0"
                })).Append('\n');
            }
            if (_studyPath != null && rows.Length > 0)
            {
                try { File.AppendAllText(_studyPath, rows.ToString()); }
                catch (Exception e) { Debug.LogWarning("[LR2] B320 study: rows not written (" + e.Message + ")"); }
            }
            log?.AppendToMatch("Study", StudyHeader, rows.ToString()); // and beside the other files of this round
            if (_studyCut) line.Append("   (a player was not connected for a part of it)");
            _studyLines.Add(line.ToString());
            Debug.Log("[LR2] B320 study: " + line);
            if (L.reveal) L.lastTruth = (byte)(bot ? 2 : 1);
            bool last = L.round >= L.rounds;
            L.phase = (byte)(last ? NetStudyPhase.Done : NetStudyPhase.Break);
            _studyPhaseAt = NetTime.Now;
            _studyPhaseUntil = last || L.manualNext ? double.MaxValue : _studyPhaseAt + Mathf.Max(0f, L.breakSeconds);
            L.phaseLeft = (byte)(last || L.manualNext ? 0 : Mathf.Clamp(Mathf.CeilToInt(L.breakSeconds), 0, 255));
            var sum = new StringBuilder();
            foreach (string l in _studyLines) sum.AppendLine(l);
            if (_studyAnswered > 0) sum.AppendLine("Right so far: " + _studyCorrect + " of " + _studyAnswered + ".");
            if (last && _studyPath != null) sum.AppendLine("Results on the PC of the server: " + NetLog.Shown(_studyPath)); // the proctor's PC shows this too
            StudySummary = sum.ToString();
            foreach (var p in L.players) SendStudySummary(p);
            MarkLobby();
        }

        /// <summary>The results so far go to the people who run the test, never to a playtester's PC.</summary>
        private void SendStudySummary(NetPlayer p)
        {
            if (p.peer < 0 || p.kind != NetPlayerKind.Human || p.role == NetRoles.Playtester) return;
            if (p.role != NetRoles.Proctor && !p.admin) return;
            var w = Begin(NetMsg.Study);
            w.String(StudySummary);
            SendTo(p, w, true);
        }

        private static string Csv(string s)
        {
            s = s ?? "";
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        private void StudyUpdate(double now)
        {
            if (Role != NetRole.Host || !Lobby.turing) return;
            var phase = (NetStudyPhase)Lobby.phase;
            if (_studyStartPending && !Loading) { _studyStartPending = false; StartMatchNow(); return; }
            if (phase == NetStudyPhase.Asking && !TesterSeesQuestion())
            {
                // whoever comes back is asked from the start, with the whole time to answer
                _studyPhaseAt = now;
                _studyPhaseUntil = Lobby.answerSeconds > 0f ? now + Lobby.answerSeconds : double.MaxValue;
            }
            else if (phase == NetStudyPhase.Asking && now >= _studyPhaseUntil) StudyCloseRound();
            else if (phase == NetStudyPhase.Break)
            {
                // The way the rounds start can change during a pause: by hand there is no end, and back to seconds the pause begins.
                // A round without a playtester or a proctor says nothing: the pause begins again when they are back.
                bool byHand = Lobby.manualNext;
                if (byHand) _studyPhaseUntil = double.MaxValue;
                else if (_studyPhaseUntil == double.MaxValue || StudyWaits() != null) _studyPhaseUntil = now + Mathf.Max(3f, Lobby.breakSeconds);
                if (now >= _studyPhaseUntil) { StudyBeginRound(Lobby.round + 1); return; }
                byte left = byHand ? (byte)0 : (byte)Mathf.Clamp(Mathf.CeilToInt((float)(_studyPhaseUntil - now)), 0, 255);
                if (left != Lobby.phaseLeft) { Lobby.phaseLeft = left; MarkLobby(); }
            }
        }

        /// <summary>The test stops (the session went back to the lobby, or closed).</summary>
        private void StudyReset()
        {
            _studyStartPending = false;
            _studyAnswers.Clear();
            _studyGone.Clear();
            StudyAnsweredRound = 0;
            if (Lobby == null) return;
            Lobby.phase = (byte)NetStudyPhase.Off;
            Lobby.round = 0; Lobby.phaseLeft = 0; Lobby.lastTruth = 0;
            foreach (var p in Lobby.players)
                if (p.kind == NetPlayerKind.Human) p.pilot = false;
        }
    }
}
