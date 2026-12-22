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

        /// <summary>Server without a player of its own: exactly one person is the admin while anyone is there.</summary>
        private void EnsureAdmin()
        {
            if (Role != NetRole.Host || !Dedicated) return;
            NetPlayer first = null;
            foreach (var p in Lobby.players)
            {
                if (p.kind != NetPlayerKind.Human) continue;
                if (p.admin) return;
                if (first == null) first = p;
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
            var t = new NetLobby();
            t.Read(ref r);
            if (!r.Ok) return;
            var L = Lobby;
            if (!L.inMatch)
            {
                L.mapIndex = Mathf.Clamp(t.mapIndex, 0, LR2Session.MapScenes.Length - 1);
                L.mode = (byte)Mathf.Clamp(t.mode, 0, 2);
                L.scoreLimit = Mathf.Clamp(t.scoreLimit, 1, 999);
                L.timeLimitSeconds = Mathf.Clamp(t.timeLimitSeconds, 30f, 7200f);
                L.respawnDelay = Mathf.Clamp(t.respawnDelay, 0f, 30f);
                L.countdownSeconds = Mathf.Clamp(t.countdownSeconds, 0f, 30f);
                L.turing = t.turing && LR2Edition.Research;
                L.rounds = Mathf.Clamp(t.rounds, 1, 40);
                L.roundSeconds = Mathf.Clamp(t.roundSeconds, 10f, 3600f);
                L.order = t.order;
                L.orderText = t.orderText ?? "";
            }
            L.breakSeconds = Mathf.Clamp(t.breakSeconds, 0f, 600f);
            L.manualNext = t.manualNext;
            L.askConfidence = t.askConfidence;
            L.reveal = t.reveal;
            L.answerSeconds = Mathf.Clamp(t.answerSeconds, 0f, 600f);
            L.preset = t.preset;
            L.settings.Apply(t.settings.Serialize());
            L.blind = t.blind;
            foreach (var tp in t.players)
            {
                var p = L.Find(tp.id);
                if (p == null) continue;
                p.team = tp.team <= 2 ? tp.team : (byte)0;
                p.difficulty = Mathf.Clamp(tp.difficulty, 0, 5);
                p.archetype = tp.archetype; p.subtype = tp.subtype;
                p.condition = tp.condition;
                if (!L.inMatch) p.role = tp.role <= 2 ? tp.role : (byte)0;
            }
            MarkLobby();
        }

        private void ApplyAction(NetPlayer from, ref NetReader r)
        {
            if (from == null || !from.admin) return;
            var action = (NetLobbyAction)r.Byte();
            int arg = r.I32();
            if (!r.Ok) return;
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
            for (int i = 0; i < NetLobby.MaxPlayers && Lobby.players.Count < NetLobby.MaxPlayers; i++)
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
            if (Role != NetRole.Off) return false;
            if (Application.isEditor) { Status = "The fair host starts a second copy of the built game. The editor cannot do that."; return false; }
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                var info = new System.Diagnostics.ProcessStartInfo(exe,
                    "-lr2Server -lr2ServerOwned -lr2NetPort " + port.ToString(CultureInfo.InvariantCulture)
                    + " -lr2NetName \"" + LocalName.Replace("\"", "") + "\" -lr2Mute -screen-fullscreen 0 -screen-width 640 -screen-height 360")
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

        /// <summary>Proctor's view of the results so far, one line for each round.</summary>
        public string StudySummary { get; private set; } = "";
        /// <summary>The round this PC's player has answered (a playtester's PC).</summary>
        public int StudyAnsweredRound { get; private set; }
        public string StudyLogPath => _studyPath;

        /// <summary>Why the test cannot start, or null when it can.</summary>
        public string StudyProblem()
        {
            int testers = 0, proctors = 0;
            foreach (var p in Lobby.players)
            {
                if (p.kind == NetPlayerKind.ServerBot) continue;
                if (p.role == NetRoles.Playtester) testers++;
                else if (p.role == NetRoles.Proctor && p.kind == NetPlayerKind.Human) proctors++;
            }
            if (testers == 0) return "The test needs a playtester: set one player's role to PLAYTESTER.";
            if (proctors == 0) return "The test needs a proctor: set one person's role to PROCTOR.";
            return null;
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
                if (p.role == NetRoles.Proctor)
                {
                    p.archetype = (byte)LR2.AI.BotArchetype.HumanFitted;
                    p.subtype = (byte)LR2.AI.HumanBotSubtype.TokeyFit;
                }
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
            _studyBot.AddRange(StudySchedule((NetStudyOrder)L.order, L.orderText, L.rounds, (uint)(NextSeed() >> 32)));
            _studyLines.Clear();
            _studyCorrect = 0; _studyAnswered = 0;
            StudySummary = "";
            _studySession = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            _studyPath = null;
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "NetLogs");
                Directory.CreateDirectory(dir);
                _studyPath = Path.Combine(dir, "study_" + _studySession + ".csv");
                File.WriteAllText(_studyPath,
                    "time,session,round,rounds,truth,playtester_id,playtester,guess,correct,confidence,answer_s,opponents,bot_level,round_s,map,mode,"
                    + "profile,settings_hash,playtester_kills,playtester_deaths,opponent_kills,opponent_deaths,playtester_ping_ms,opponent_ping_ms,"
                    + "playtester_condition,opponent_condition\n");
            }
            catch (Exception e) { Debug.LogWarning("[LR2] B320 study: no result file (" + e.Message + ")"); _studyPath = null; }
            Debug.Log("[LR2] B320 study: " + L.rounds + " rounds of " + L.roundSeconds.ToString("0", CultureInfo.InvariantCulture) + " s, order "
                      + ScheduleText() + ", results in " + (_studyPath ?? "no file"));
            StudyBeginRound(1);
        }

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
            foreach (var p in L.players)
                if (p.kind == NetPlayerKind.Human && p.role == NetRoles.Proctor) p.pilot = bot;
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
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.StudyNext); return; }
            if (Role != NetRole.Host || (NetStudyPhase)Lobby.phase != NetStudyPhase.Break) return;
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
            foreach (var p in Lobby.players)
                if (p.kind != NetPlayerKind.ServerBot && p.role == NetRoles.Playtester && !_studyAnswers.ContainsKey(p.id)) return;
            StudyCloseRound();
        }

        private void TakeAnswer(NetPlayer from, byte guess, byte confidence)
        {
            if (from == null || Role != NetRole.Host || (NetStudyPhase)Lobby.phase != NetStudyPhase.Asking) return;
            if (from.role != NetRoles.Playtester || _studyAnswers.ContainsKey(from.id) || guess < 1 || guess > 2) return;
            _studyAnswers[from.id] = (guess, (byte)Mathf.Clamp(confidence, 0, 5), NetTime.Now - _studyPhaseAt);
            foreach (var p in Lobby.players)
                if (p.kind != NetPlayerKind.ServerBot && p.role == NetRoles.Playtester && !_studyAnswers.ContainsKey(p.id)) return;
            StudyCloseRound();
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
            int oppPing = 0, level = 0;
            foreach (var p in L.players)
            {
                if (p.kind != NetPlayerKind.Human || p.role != NetRoles.Proctor) continue;
                if (opp.Length > 0) opp.Append('|');
                opp.Append(p.name);
                if (_studyStats.TryGetValue(p.id, out string st)) oppStats = st;
                oppPing = p.pingMs; level = p.difficulty;
                oppCond = p.condition != null ? p.condition.preset : "";
            }
            string map = LR2Session.MapDisplayNames[Mathf.Clamp(L.mapIndex, 0, LR2Session.MapDisplayNames.Length - 1)];
            var line = new StringBuilder("Round " + L.round + ": " + (bot ? "BOT" : "PERSON"));
            foreach (var p in L.players)
            {
                if (p.kind == NetPlayerKind.ServerBot || p.role != NetRoles.Playtester) continue;
                bool has = _studyAnswers.TryGetValue(p.id, out var a);
                bool correct = has && (a.guess == 2) == bot;
                if (has) { _studyAnswered++; if (correct) _studyCorrect++; }
                line.Append("   " + p.name + (has ? " said " + (a.guess == 2 ? "BOT" : "PERSON") + (a.confidence > 0 ? " (sure " + a.confidence + " of 5)" : "")
                                                    + (correct ? ", right" : ", wrong") : " gave no answer"));
                if (_studyPath == null) continue;
                try
                {
                    File.AppendAllText(_studyPath, string.Join(",", new[]
                    {
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", ci), _studySession, L.round.ToString(ci), L.rounds.ToString(ci), bot ? "bot" : "person",
                        p.id.ToString(ci), Csv(p.name), has ? (a.guess == 2 ? "bot" : "person") : "", has ? (correct ? "1" : "0") : "",
                        has && a.confidence > 0 ? a.confidence.ToString(ci) : "", has ? a.seconds.ToString("F1", ci) : "", Csv(opp.ToString()),
                        level.ToString(ci), L.roundSeconds.ToString("0", ci), Csv(map), L.mode.ToString(ci), Csv(L.preset), L.settings.Hash().ToString(ci),
                        _studyStats.TryGetValue(p.id, out string mine) ? mine : "0,0", oppStats, p.pingMs.ToString(ci), oppPing.ToString(ci),
                        Csv(p.condition != null ? p.condition.preset : ""), Csv(oppCond)
                    }) + "\n");
                }
                catch (Exception e) { Debug.LogWarning("[LR2] B320 study: row not written (" + e.Message + ")"); }
            }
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
            if (last && _studyPath != null) sum.AppendLine("Results: " + _studyPath);
            StudySummary = sum.ToString();
            // the results go to the people who run the test, never to a playtester's PC
            foreach (var p in L.players)
            {
                if (p.peer < 0 || p.kind != NetPlayerKind.Human || p.role == NetRoles.Playtester) continue;
                if (p.role != NetRoles.Proctor && !p.admin) continue;
                var w = Begin(NetMsg.Study);
                w.String(StudySummary);
                SendTo(p, w, true);
            }
            MarkLobby();
        }

        private static string Csv(string s)
        {
            s = s ?? "";
            return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        private void StudyUpdate(double now)
        {
            if (Role != NetRole.Host || !Lobby.turing) return;
            var phase = (NetStudyPhase)Lobby.phase;
            if (_studyStartPending && !Loading) { _studyStartPending = false; StartMatchNow(); return; }
            if (phase == NetStudyPhase.Asking && now >= _studyPhaseUntil) StudyCloseRound();
            else if (phase == NetStudyPhase.Break && _studyPhaseUntil < double.MaxValue)
            {
                if (now >= _studyPhaseUntil) { StudyBeginRound(Lobby.round + 1); return; }
                byte left = (byte)Mathf.Clamp(Mathf.CeilToInt((float)(_studyPhaseUntil - now)), 0, 255);
                if (left != Lobby.phaseLeft) { Lobby.phaseLeft = left; MarkLobby(); }
            }
        }

        /// <summary>The test stops (the session went back to the lobby, or closed).</summary>
        private void StudyReset()
        {
            _studyStartPending = false;
            _studyAnswers.Clear();
            StudyAnsweredRound = 0;
            if (Lobby == null) return;
            Lobby.phase = (byte)NetStudyPhase.Off;
            Lobby.round = 0; Lobby.phaseLeft = 0; Lobby.lastTruth = 0;
            foreach (var p in Lobby.players)
                if (p.kind == NetPlayerKind.Human) p.pilot = false;
        }
    }
}
