// The log of a network match. Every PC writes what it knows for certain into a folder of its own: the server what really happened
// (every bullet it traced, who stood where, who was hit), a client what its player did, what it showed and what it was told. The
// server makes the match id and sends it with the lobby, so the folders of two PCs can be laid side by side and joined:
//
//   Data/Logs/Multiplayer/<session>/match_03_host_p1      the server, which also plays
//   Data/Logs/Multiplayer/<session>/match_03_server       a server with no player of its own
//   Data/Logs/Multiplayer/<session>/match_03_client_p2    a client
//
// A player is named by the number the server gave it and by its name in the game, never by an address. What a PC cannot know
// stays empty, and a PC on which a blind test runs does not say who is a bot.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Net
{
    internal sealed class NetLog
    {
        public const string ShotsHeader =
            "session_id,run_id,match_index,condition_tag,match_time,server_time_s,frame,shooter_id,shooter,kind,shot_seq,lag_ms,incoming_delay_ms,view_time_s," +
            "asked_ms,rewind_ms,rule,view_extrapolated,bodies_posed,victim_id,zone,damage,killed,claimed_victim,agrees,answer_ms,settings_hash,count";
        public const string FramesHeader =
            "session_id,run_id,match_index,condition_tag,match_time,real_time_s,frame,player_id,server_time_s,view_time_s,view_extrapolated,command_seq,rtt_ms," +
            "interp_delay_ms,jitter_ms,server_delay_ms,delay_in_ms,delay_out_ms,queued_ms,starved,interacting,error_cm,corrections,snaps,loss_pct";

        /// <summary>A whole number that is not known: its cell stays empty.</summary>
        public const int None = int.MinValue;
        /// <summary>A server's match left earlier than this with no shot fired is not worth a folder.</summary>
        private const double ShortestMatch = 20.0;

        /// <summary>One bullet. On the server as it was traced, on a client as it was fired and what the server answered.</summary>
        public struct ShotRow
        {
            public double matchTime, serverTime, viewTime, answeredAt;
            public int frame, shooter, victim, claimed, agrees, extrapolated, posed, killed, count;
            public uint seq, hash;
            public string rule, zone;
            public float lagMs, delayInMs, askedMs, rewindMs, damage, answerMs;
        }

        /// <summary>The connection of one player in one frame.</summary>
        public struct FrameRow
        {
            public double matchTime, realTime, serverTime, viewTime;
            public int frame, player, corrections, snaps, extrapolated, starved, interacting;
            public uint command;
            public float rttMs, interpMs, jitterMs, delayMs, delayInMs, delayOutMs, queuedMs, errorCm, lossPct;
        }

        private sealed class Player
        {
            public int id, difficulty, team, weapon, scope, pingMs;
            public string name;
            public NetPlayerKind kind;
            public bool host, pilot, gone;
            public BotArchetype archetype;
            public HumanBotSubtype subtype;
            public byte role;
            public double joined = double.NaN, left = double.NaN;
            public NetCondition condition, atStart;     // as it is now, and as it was when play began or the player came
            public bool Ai => kind != NetPlayerKind.Human || pilot;
        }

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>The log of the network match that this PC is in, or null.</summary>
        public static NetLog Current { get; private set; }

        /// <summary>The same on every PC of the match: the server's session, the match in it, and both as one id.</summary>
        public readonly string session, match;
        public readonly int matchNo;
        /// <summary>This PC: "host" (the server, and it plays), "server" or "client", and the number of its player (0 for none).</summary>
        public readonly string role;
        public readonly int playerId;
        /// <summary>"host_p1", "server", "client_p2"; and the end of every file name.</summary>
        public readonly string who, tag;
        public readonly bool server;
        /// <summary>The match log of this PC (ExperimentTelemetryRecorder) belongs to it. Without it a server still keeps its shot log.</summary>
        public readonly bool full;

        private readonly NetSession _s;
        private readonly NetGame _game;
        private readonly uint _seed;
        private readonly bool _botClient, _turing, _blind;
        private readonly int _round, _rounds;
        private readonly string _lobby;
        private readonly DateTime _madeUtc = DateTime.UtcNow;

        /// <summary>When play began on this PC, on the game's clock and on the steady clock.</summary>
        public double MatchStart { get; private set; } = -1.0;
        public double RealStart { get; private set; }
        /// <summary>When play began on the server, on the server's clock. A client hears it; not a number until then.</summary>
        public double ServerStart { get; private set; } = double.NaN;
        public bool Started => MatchStart >= 0.0;

        /// <summary>The lobby hides who is a bot.</summary>
        public bool Blind => _blind;
        /// <summary>A server that somebody started to play on, with no player of its own. Nobody sits at it, so what it logs of a match that
        /// is left early counts, although its command line looks like that of a scripted run.</summary>
        public bool ServerAlone => server && playerId == 0 && !LR2RunFlags.HasFlag("-lr2NetTest") && !LR2RunFlags.HasFlag("-lr2NetAuto");

        private readonly List<Player> _players = new List<Player>();
        private NetSettings _settings, _settingsAtStart;
        private string _preset, _presetAtStart;
        private uint _hash;
        private readonly List<string> _settingChanges = new List<string>(), _conditionChanges = new List<string>();
        private readonly List<double> _offsets = new List<double>(4096);
        private double _nextOffsetAt;
        private readonly RowStore<ShotRow> _shots = new RowStore<ShotRow>(1024);
        private readonly RowStore<FrameRow> _frames = new RowStore<FrameRow>(8192);
        private uint _firstSeq;
        private bool _hidden, _taken;
        private string _dir;

        /// <summary>A name for all the matches of a server that has just opened: when, and four characters so that two never meet.</summary>
        public static string NewSession() =>
            DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv) + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);

        /// <summary>A match is about to load on this PC.</summary>
        public static NetLog Begin(NetSession s, NetGame game) => Current = new NetLog(s, game);

        private NetLog(NetSession s, NetGame game)
        {
            _s = s; _game = game;
            var L = s.Lobby;
            server = s.Role == NetRole.Host;
            playerId = s.Dedicated ? 0 : s.LocalId;
            role = !server ? "client" : s.Dedicated ? "server" : "host";
            who = playerId > 0 ? role + "_p" + playerId.ToString(Inv) : role;
            // the name came over the wire and becomes a folder here
            session = ExperimentPaths.SanitizeFileToken(L.logSession, "unknown", 40);
            matchNo = L.matchNo;
            match = session + "_m" + matchNo.ToString("00", Inv);
            tag = match + "_" + who;
            _seed = s.MatchSeed;
            _botClient = s.BotClient;
            _turing = L.turing;
            _blind = L.blind;
            _round = L.round; _rounds = L.rounds;
            _lobby = new Json().Text("map", NetSession.MapName(L.mapIndex)).Whole("mode", L.mode).Whole("scoreLimit", L.scoreLimit).Number("timeLimitSeconds", L.timeLimitSeconds)
                .Number("respawnDelay", L.respawnDelay).Number("countdownSeconds", L.countdownSeconds).Number("roundSeconds", L.roundSeconds).Flag("blind", L.blind)
                .Flag("turing", L.turing).ToString();
            // the copies of the game that play as bots run on the server's PC, whose log has them already
            full = ExperimentTelemetryRecorder.WantedForNetMatch(_botClient);
            _settings = L.settings.Clone();
            _settingsAtStart = _settings.Clone();
            _preset = _presetAtStart = L.preset;
            _hash = _settings.Hash();
            LobbyChanged();
        }

        // ================================================================ clocks
        /// <summary>Seconds since play began here, on the game's clock (match_time of every file) and on the steady clock (real_time_s).</summary>
        public double MatchNow => Started ? Time.timeAsDouble - MatchStart : double.NaN;
        public double RealNow => Started ? Time.realtimeSinceStartupAsDouble - RealStart : double.NaN;

        /// <summary>A moment on the server's clock as server_time_s: seconds since play began on the server.</summary>
        public double ServerTime(double at) => at > 0.0 ? at - ServerStart : double.NaN;

        /// <summary>Play began. The first word counts: who joins a running match can hear it while the map still starts, and once more after.</summary>
        public void PlayBegan()
        {
            if (Started) return;
            MatchStart = Time.timeAsDouble;
            RealStart = Time.realtimeSinceStartupAsDouble;
            if (server) ServerStart = NetTime.Now;
        }

        /// <summary>Client: the server said when play began there.</summary>
        public void ServerBegan(double at)
        {
            if (!server && at > 0.0) ServerStart = at;
        }

        /// <summary>Client: how far the server's clock is ahead of this PC's. It is an estimate from the round trip, so many are kept.</summary>
        public void ClockSeen(double serverNow)
        {
            if (server || !Started || _taken || double.IsNaN(ServerStart)) return;
            double real = RealNow;
            if (real < _nextOffsetAt) return;
            _nextOffsetAt = real + 0.25;
            _offsets.Add(ServerTime(serverNow) - real);
        }

        private double ServerNow => server ? ServerTime(NetTime.Now) : ServerTime(_game.FrameTime);

        // ================================================================ who plays
        /// <summary>A blind test runs and this PC is on the side that must not know: its files name no bot and no condition of a link.</summary>
        public bool Hidden
        {
            get
            {
                if (_hidden || server) return _hidden;
                var me = _s.LocalPlayer;
                bool runsIt = me != null && (_turing ? me.role == NetRoles.Proctor : me.admin);
                if (!runsIt && (_s.Lobby.blind || (_turing && me != null && me.role == NetRoles.Playtester))) _hidden = true;
                return _hidden;
            }
        }

        private Player Find(int id)
        {
            for (int i = _players.Count - 1; i >= 0; i--) if (_players[i].id == id) return _players[i];
            return null;
        }

        /// <summary>A player with this number is in the match, or was in it.</summary>
        public bool Met(int id) => Find(id) != null;

        /// <summary>Who plays a soldier: a person, or which kind of bot. False when this PC does not know it or must not say it.</summary>
        public bool DriverOf(int id, out bool ai, out BotArchetype archetype, out int difficulty)
        {
            var p = Find(id);
            ai = p != null && p.Ai;
            // a person has the same two values in the log of every match, and an adaptive bot (5) starts from the middle level
            archetype = ai ? p.archetype : BotArchetype.HumanLike;
            difficulty = !ai ? -1 : p.difficulty == 5 ? 2 : p.difficulty;
            return p != null && (id == playerId || !Hidden);
        }

        /// <summary>The lobby changed, or the match begins: who came and went, the settings and the conditions of the links.</summary>
        public void LobbyChanged()
        {
            if (_taken) return;
            var L = _s.Lobby;
            double now = ServerNow;
            _ = Hidden;
            foreach (var p in L.players)
            {
                var k = Find(p.id);
                if (k == null || k.gone)
                {
                    // who plays the soldier is set when it is made and stays: the lobby may change for the next match before this one is saved
                    k = new Player
                    {
                        id = p.id, name = p.name, kind = p.kind, host = p.isHost, pilot = p.pilot, role = p.role, joined = now,
                        difficulty = Mathf.Clamp(p.difficulty, 0, 5), archetype = NetGame.ArchetypeOf(p), subtype = (HumanBotSubtype)Mathf.Clamp(p.subtype, 0, 2),
                        condition = p.condition != null ? p.condition.Clone() : new NetCondition()
                    };
                    k.atStart = k.condition;
                    _players.Add(k);
                }
                k.team = p.team; k.weapon = p.weapon; k.scope = p.scope; k.pingMs = p.pingMs;
                if (p.condition != null && !Same(k.condition, p.condition))
                {
                    k.condition = p.condition.Clone();
                    if (Started) _conditionChanges.Add(new Json().Number("server_time_s", now).Whole("player", p.id).Raw("condition", ConditionJson(k.condition)).ToString());
                    else k.atStart = k.condition;
                }
            }
            foreach (var k in _players)
                if (!k.gone && L.Find(k.id) == null) { k.gone = true; k.left = now; }

            var changed = new Json();
            bool any = false;
            foreach (var o in NetSettings.Options)
                if (!Equals(o.Field.GetValue(L.settings), o.Field.GetValue(_settings))) { any = true; changed.Raw(o.Name, OptionJson(L.settings, o)); }
            if (!any && L.preset == _preset) return;
            _settings = L.settings.Clone();
            _preset = L.preset;
            _hash = _settings.Hash();
            if (Started)
                _settingChanges.Add(new Json().Number("server_time_s", now).Text("preset", _preset).Whole("hash", _hash).Raw("changed", changed.ToString()).ToString());
            else { _settingsAtStart = _settings.Clone(); _presetAtStart = _preset; }
        }

        // ================================================================ rows
        /// <summary>Server: a bullet that was traced, or reports that were refused.</summary>
        public ref ShotRow AddShot(int shooter, double at)
        {
            ref var r = ref _shots.Add();
            r.shooter = shooter;
            r.serverTime = ServerTime(at);
            r.matchTime = MatchNow;
            r.frame = Time.frameCount;
            r.viewTime = r.answeredAt = double.NaN;
            r.lagMs = r.delayInMs = r.askedMs = r.rewindMs = r.damage = r.answerMs = float.NaN;
            r.victim = r.claimed = r.agrees = r.extrapolated = r.posed = r.killed = None;
            r.hash = _hash;
            r.count = 1;
            return ref r;
        }

        /// <summary>Client: this PC reported a bullet to the server. The verdict is filled in when it comes.</summary>
        public void OwnShot(int shooter, uint seq, double viewTime, bool extrapolated, int claimed, float lagMs, double serverNow)
        {
            if (!full || !Started || _taken) return;
            if (_shots.Count == 0) _firstSeq = seq;
            ref var r = ref AddShot(shooter, serverNow);
            r.seq = seq;
            r.viewTime = ServerTime(viewTime);
            r.extrapolated = extrapolated ? 1 : 0;
            r.claimed = claimed;
            r.lagMs = lagMs;
            r.answeredAt = Time.realtimeSinceStartupAsDouble; // until the answer comes: when it was fired
        }

        /// <summary>Client: the server says whom one of the reported bullets hit. A bullet that hit nobody gets no word.</summary>
        public void Answer(uint seq, int victim, HitZone zone, float damage, bool killed)
        {
            if (seq == 0 || _taken || _shots.Count == 0) return;
            uint at = seq - _firstSeq;
            if (at >= (uint)_shots.Count) return;
            ref var r = ref _shots.At((int)at);
            if (r.seq != seq || r.victim != None) return; // a bullet that went through one soldier into another: the first one counts
            r.victim = victim;
            r.zone = zone.ToString();
            r.damage = damage;
            r.killed = killed ? 1 : 0;
            r.agrees = victim == r.claimed ? 1 : 0;
            r.answerMs = (float)((Time.realtimeSinceStartupAsDouble - r.answeredAt) * 1000.0);
        }

        /// <summary>The match log takes this frame: what the connection was like in it.</summary>
        public void Frame()
        {
            if (Started && !_taken) _game.LogFrame();
        }

        public ref FrameRow AddFrame(int player)
        {
            ref var r = ref _frames.Add();
            r.player = player;
            r.matchTime = MatchNow;
            r.realTime = RealNow;
            r.frame = Time.frameCount;
            r.serverTime = r.viewTime = double.NaN;
            r.corrections = r.snaps = r.extrapolated = r.starved = r.interacting = None;
            r.rttMs = r.interpMs = r.jitterMs = r.delayMs = r.delayInMs = r.delayOutMs = r.queuedMs = r.errorCm = r.lossPct = float.NaN;
            return ref r;
        }

        public bool Taken => _taken;

        // ================================================================ folders
        /// <summary>The folder of a session, not made yet. <paramref name="spare"/>: in the user's profile, for a game folder that cannot be written.</summary>
        public static string SessionDir(string session, bool spare)
        {
            string set = ExperimentTelemetryRecorder.CliOutputRoot; // a scripted run can name a folder of its own
            string logs = spare ? ExperimentPaths.SpareLogsRoot : !string.IsNullOrEmpty(set) ? set : ExperimentPaths.LogsRoot;
            return Path.Combine(logs, nameof(ExperimentLogCategory.Multiplayer), ExperimentPaths.SanitizeFileToken(session, "unknown", 40));
        }

        /// <summary>Where the files of this match are, or will be when it ends (a match that is left early gets "_unfinished" behind it).</summary>
        public string Folder
        {
            get
            {
                if (_dir != null) return _dir;
                try { return Path.Combine(SessionDir(session, false), FolderName); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return Path.Combine(SessionDir(session, true), FolderName); }
            }
        }

        private string FolderName => "match_" + matchNo.ToString("00", Inv) + "_" + who;

        /// <summary>A folder nobody has written yet: a player who left a running match and came back plays it twice.</summary>
        private string MatchDir(bool spare, bool completed)
        {
            string first = Path.Combine(SessionDir(session, spare), FolderName), dir = first;
            for (int n = 2; Directory.Exists(dir) || Directory.Exists(dir + "_unfinished"); n++) dir = first + "_" + n.ToString(Inv);
            return completed ? dir : dir + "_unfinished";
        }

        private static string s_infoWrittenFor;

        /// <summary>The PC and the settings of its player, once for each session. The file lies beside the match folders.</summary>
        public void WriteSessionInfo(string sessionDir)
        {
            string key = sessionDir + "|" + who;
            if (s_infoWrittenFor == key) return;
            s_infoWrittenFor = key;
            ExperimentPaths.WriteSessionInfoCsv(sessionDir, 0, session, "", ExperimentLogCategory.Multiplayer, session + "_" + who);
        }

        /// <summary>A path as other people may see it: from the logs folder on, without the folders of this PC's user.</summary>
        public static string Shown(string path)
        {
            string p = (path ?? "").Replace('\\', '/');
            int at = p.LastIndexOf("/Data/Logs/", StringComparison.OrdinalIgnoreCase);
            if (at >= 0) return p.Substring(at + 1);
            at = p.LastIndexOf("/" + nameof(ExperimentLogCategory.Multiplayer) + "/", StringComparison.Ordinal);
            return at >= 0 ? p.Substring(at + 1) : Path.GetFileName(p);
        }

        /// <summary>A file of the whole session with its first line, beside the match folders. Null when no folder can be written.</summary>
        public static string NewSessionFile(string session, string name, string firstLine)
        {
            for (int spare = 0; spare < 2; spare++)
            {
                try
                {
                    string dir = SessionDir(session, spare == 1);
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, name);
                    File.WriteAllText(path, firstLine, new UTF8Encoding(false));
                    return path;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning("[LR2] B320 net: " + name + " could not be written (" + e.GetType().Name + ")");
                }
            }
            return null;
        }

        /// <summary>Lines for a file of this match, whose tables are written already or are being written now.</summary>
        public void AppendToMatch(string kind, string firstLine, string lines)
        {
            if (_dir == null || string.IsNullOrEmpty(lines)) return;
            try
            {
                Directory.CreateDirectory(_dir);
                string path = Path.Combine(_dir, kind + "_" + tag + ".csv");
                if (!File.Exists(path)) lines = firstLine + lines;
                File.AppendAllText(path, lines, new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[LR2] B320 net: " + kind + " could not be written (" + e.GetType().Name + ")");
            }
        }

        // ================================================================ saving
        /// <summary>What a worker writes. Nothing in here belongs to Unity.</summary>
        public sealed class Job
        {
            public string session, tag, condition, dir, spareDir, sessionDir, json;
            public int matchNo;
            public bool moved;      // the folder of the game could not be written
            public bool completed;
            private readonly RowStore<ShotRow> _shots;
            private readonly RowStore<FrameRow> _frames;
            private readonly Dictionary<int, (string name, string kind)> _who;

            public Job(RowStore<ShotRow> shots, RowStore<FrameRow> frames, Dictionary<int, (string, string)> who)
            {
                _shots = shots; _frames = frames; _who = who;
            }

            public bool HasFrames => _frames.Count > 0;

            private static CsvFile Whole(CsvFile f, int v) => v == None ? f.Empty() : f.Whole(v);

            public void WriteShots(CsvFile f)
            {
                for (int b = 0; b < _shots.BlockCount; b++)
                {
                    var rows = _shots.Block(b, out int n);
                    for (int i = 0; i < n; i++)
                    {
                        ref var r = ref rows[i];
                        _who.TryGetValue(r.shooter, out var p);
                        f.Number(r.matchTime, 5).Number(r.serverTime, 4);
                        Whole(f, r.frame).Whole(r.shooter).Text(p.name).Text(p.kind);
                        if (r.seq == 0) f.Empty(); else f.Whole(r.seq);
                        f.Number(r.lagMs, 0).Number(r.delayInMs, 0).Number(r.viewTime, 4).Number(r.askedMs, 1).Number(r.rewindMs, 1).Text(r.rule);
                        Whole(f, r.extrapolated); Whole(f, r.posed); Whole(f, r.victim);
                        f.Text(r.zone).Number(r.damage, 1);
                        Whole(f, r.killed); Whole(f, r.claimed); Whole(f, r.agrees);
                        f.Number(r.answerMs, 1).Whole(r.hash).Whole(r.count).EndRow();
                    }
                }
            }

            public void WriteFrames(CsvFile f)
            {
                for (int b = 0; b < _frames.BlockCount; b++)
                {
                    var rows = _frames.Block(b, out int n);
                    for (int i = 0; i < n; i++)
                    {
                        ref var r = ref rows[i];
                        f.Number(r.matchTime, 5).Number(r.realTime, 5).Whole(r.frame).Whole(r.player).Number(r.serverTime, 5).Number(r.viewTime, 4);
                        Whole(f, r.extrapolated);
                        if (r.command == 0) f.Empty(); else f.Whole(r.command);
                        f.Number(r.rttMs, 2).Number(r.interpMs, 2).Number(r.jitterMs, 2).Number(r.delayMs, 1).Number(r.delayInMs, 1).Number(r.delayOutMs, 1).Number(r.queuedMs, 2);
                        Whole(f, r.starved); Whole(f, r.interacting);
                        f.Number(r.errorCm, 2);
                        Whole(f, r.corrections); Whole(f, r.snaps);
                        f.Number(r.lossPct, 2).EndRow();
                    }
                }
            }
        }

        /// <summary>Everything this log holds, for the one who writes it: the match log, or <see cref="Finish"/>. Null when it was taken before.</summary>
        public Job Take(bool completed)
        {
            if (_taken) return null;
            _game.LogAllRefusals();
            LobbyChanged();
            _taken = true;
            var names = new Dictionary<int, (string, string)>();
            foreach (var p in _players) names[p.id] = (p.name, Hidden && p.id != playerId ? null : p.kind.ToString());
            var job = new Job(_shots, _frames, names)
            {
                session = session, tag = tag, matchNo = matchNo, condition = "net_" + who, completed = completed, json = BuildJson()
            };
            job.spareDir = MatchDir(true, completed);
            try
            {
                job.sessionDir = SessionDir(session, false);
                Directory.CreateDirectory(job.sessionDir);
                job.dir = MatchDir(false, completed);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[LR2] B320 net: the log goes to the user's profile, the folder of the game cannot be written (" + e.GetType().Name + ")");
                job.moved = true;
                job.dir = job.spareDir;
                job.sessionDir = SessionDir(session, true);
            }
            _dir = job.dir;
            return job;
        }

        /// <summary>The worker found the first folder closed and took the other one.</summary>
        public void Placed(string dir) => _dir = dir;

        /// <summary>The match is over for this PC. A server without a match log keeps its shots, who played and with which settings.</summary>
        public void Finish(bool completed, string reason)
        {
            if (_taken || !server || !Started || (!_s.Lobby.settings.logShots && !_turing && !full)) return;
            if (_shots.Count == 0 && !_turing && MatchNow < ShortestMatch) return;
            double seconds = MatchNow;
            var job = Take(completed);
            try { WriteSessionInfo(job.sessionDir); }
            catch (Exception e) { Debug.LogException(e); }
            string head = Head(completed, reason, seconds);
            ExperimentTelemetryRecorder.TrackWrite(Task.Run(() => WriteAlone(job, head)));
        }

        public void Release()
        {
            if (Current == this) Current = null;
        }

        /// <summary>The members of the Meta file before the counts, for a match that has no other log.</summary>
        private string Head(bool completed, string reason, double seconds)
        {
            var mm = MatchManager.Instance;
            var o = new Json()
                .Whole("schemaVersion", ExperimentTelemetryRecorder.SchemaVersion)
                .Flag("completed", completed)
                .Text("endReason", reason)
                .Text("startedUtc", _madeUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", Inv))
                .Text("endedUtc", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", Inv))
                .Text("buildVersion", Application.version)
                .Text("unityVersion", Application.unityVersion)
                .Whole("sessionId", 0).Text("runId", session)
                .Text("logCategory", nameof(ExperimentLogCategory.Multiplayer))
                .Whole("matchIndex", matchNo).Text("conditionTag", "net_" + who)
                .Text("scene", SceneManager.GetActiveScene().name)
                .Text("mode", mm != null && mm.Settings != null ? mm.Settings.mode.ToString() : "Unknown")
                .Text("label", "MULTIPLAYER")
                .Number("durationSeconds", seconds, "0.00")
                .Raw("build", TelemetryMeta.BuildJson())
                .Raw("run", TelemetryMeta.RunJson(0))
                .Raw("commandLine", TelemetryMeta.CommandLineJson())
                .Raw("rules", TelemetryMeta.RulesJson())
                .Raw("result", TelemetryMeta.ResultJson(reason));
            string text = o.ToString();
            return text.Substring(0, text.Length - 1); // the worker adds the counts
        }

        private static void WriteAlone(Job j, string head)
        {
            var errors = new List<string>();
            if (j.moved) errors.Add("the folder of the game cannot be written, saved in the user profile");
            for (int k = 0; k < 2; k++)
            {
                string dir = k == 0 ? j.dir : j.spareDir;
                if (k == 1 && dir == j.dir) return;
                try
                {
                    Directory.CreateDirectory(dir);
                    int rows;
                    using (var f = new CsvFile(Path.Combine(dir, "NetShots_" + j.tag + ".csv"), ShotsHeader))
                    {
                        f.SetPrefix("0", j.session, j.matchNo.ToString(Inv), j.condition);
                        j.WriteShots(f);
                        f.Complete();
                        rows = f.Rows;
                    }
                    var meta = new StringBuilder(head);
                    meta.Append(", \"files\": {\"NetShots\": ").Append(rows).Append("}, \"saveErrors\": [");
                    for (int i = 0; i < errors.Count; i++) meta.Append(i > 0 ? ", " : "").Append('"').Append(TelemetryMeta.Escape(errors[i])).Append('"');
                    meta.Append("], \"net\": ").Append(j.json).Append("}\n");
                    string path = Path.Combine(dir, "NetMeta_" + j.tag + ".json");
                    File.WriteAllText(path + ".part", meta.ToString(), new UTF8Encoding(false));
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(path + ".part", path);
                    return;
                }
                catch (Exception e)
                {
                    errors.Add("moved to the user profile");
                    Debug.LogError("[LR2] B320 net: the log of the match could not be written: " + e);
                }
            }
        }

        // ================================================================ what goes into the Meta file
        private string BuildJson()
        {
            bool hidden = Hidden;
            var o = new Json()
                .Whole("protocol", NetMsg.Protocol)
                .Text("match", match).Text("session", session).Whole("matchNumber", matchNo)
                .Text("role", role).Whole("playerId", playerId)
                .Whole("matchSeed", _seed);

            _offsets.Sort();
            int n = _offsets.Count;
            double middle = server ? 0.0 : n > 0 ? _offsets[n / 2] : double.NaN;
            o.Raw("clock", new Json()
                .Text("rule", "server_time_s = real_time_s + offsetSeconds")
                .Number("offsetSeconds", middle, "0.00000")
                .Number("offsetLowest", server ? 0.0 : n > 0 ? _offsets[0] : double.NaN, "0.00000")
                .Number("offsetHighest", server ? 0.0 : n > 0 ? _offsets[n - 1] : double.NaN, "0.00000")
                .Whole("samples", n).ToString());

            o.Raw("lobby", _lobby);
            var me = Find(playerId);
            if (_turing)
            {
                // what the round really was stands in the server's file only
                string truth = null;
                if (server)
                    foreach (var p in _players)
                        if (p.role == NetRoles.Proctor) truth = p.Ai ? "bot" : "person";
                o.Raw("study", new Json().Whole("round", _round).Whole("rounds", _rounds)
                    .Text("ownRole", me != null ? RoleName(me.role) : null).Text("truth", truth).ToString());
            }

            var values = new Json();
            foreach (var option in NetSettings.Options) values.Raw(option.Name, OptionJson(_settingsAtStart, option));
            o.Raw("settings", new Json().Text("preset", _presetAtStart).Whole("hash", _settingsAtStart.Hash()).Raw("values", values.ToString()).ToString());
            o.Raw("settingsChanged", "[" + string.Join(", ", _settingChanges) + "]");

            var list = new List<string>();
            foreach (var p in _players)
            {
                bool known = !hidden || p.id == playerId;
                bool ai = p.Ai;
                list.Add(new Json()
                    .Whole("id", p.id).Text("name", p.name).Flag("thisPc", p.id == playerId)
                    .Text("kind", known ? p.kind.ToString() : null)
                    .Text("playedBy", known ? (ai ? "ai" : "person") : null)
                    .Text("archetype", known && ai ? p.archetype.ToString() : null)
                    // HumanLike always plays with the research profile, the other kinds but HumanFitted have none
                    .Text("subtype", known && ai ? (p.archetype == BotArchetype.HumanLike ? HumanBotSubtype.Research.ToString()
                        : p.archetype == BotArchetype.HumanFitted ? p.subtype.ToString() : null) : null)
                    .Raw("difficulty", known && ai ? p.difficulty.ToString(Inv) : null)
                    .Text("studyRole", _turing ? RoleName(p.role) : null)
                    .Whole("team", p.team)
                    // the lobby holds no choice for a bot of the server: an empty place beside the names of the others would mark it
                    .Text("weapon", known ? Name(LR2Session.AllPrimaryWeaponNames, p.weapon) : null).Text("sight", known ? Name(LR2Session.ScopeNames, p.scope) : null)
                    .Number("joined_s", p.joined).Number("left_s", p.left)
                    .Raw("pingMs", hidden || p.kind == NetPlayerKind.ServerBot ? null : p.pingMs.ToString(Inv))
                    .Raw("condition", hidden || p.kind == NetPlayerKind.ServerBot ? null : ConditionJson(p.atStart)).ToString());
            }
            o.Raw("players", "[" + string.Join(", ", list) + "]");
            o.Raw("conditionsChanged", hidden ? null : "[" + string.Join(", ", _conditionChanges) + "]");
            o.Raw("totals", _game.TotalsJson());
            return o.ToString();
        }

        private static string Name(string[] names, int i) => i >= 0 && i < names.Length ? names[i] : null; // below 0: the choice of the game

        private static string RoleName(byte role) => NetRoles.Names[Mathf.Clamp(role, 0, NetRoles.Names.Length - 1)].ToLowerInvariant();

        private static string OptionJson(NetSettings s, NetSettings.Option o)
        {
            object v = o.Field.GetValue(s);
            return v is bool b ? (b ? "true" : "false") : v is Enum ? "\"" + v + "\"" : s.GetText(o);
        }

        private static string ConditionJson(NetCondition c) =>
            new Json().Text("preset", c.preset).Number("inputDelayMs", c.inputDelayMs).Raw("up", LinkJson(c.up)).Raw("down", LinkJson(c.down)).ToString();

        private static readonly FieldInfo[] LinkFields = typeof(NetLink).GetFields(BindingFlags.Instance | BindingFlags.Public);

        private static string LinkJson(NetLink link)
        {
            var o = new Json();
            foreach (var f in LinkFields)
            {
                object v = f.GetValue(link);
                if (v is float number) o.Number(f.Name, number); else o.Text(f.Name, Convert.ToString(v, Inv));
            }
            return o.ToString();
        }

        private static bool Same(NetCondition a, NetCondition b) =>
            a.preset == b.preset && a.inputDelayMs == b.inputDelayMs && Same(a.up, b.up) && Same(a.down, b.down);

        private static bool Same(NetLink a, NetLink b)
        {
            foreach (var f in LinkFields) if (!Equals(f.GetValue(a), f.GetValue(b))) return false;
            return true;
        }

        /// <summary>A JSON object, member by member. A null or a number that is none becomes null.</summary>
        public sealed class Json
        {
            private readonly StringBuilder _text = new StringBuilder("{");

            public Json Raw(string name, string json)
            {
                if (_text.Length > 1) _text.Append(", ");
                _text.Append('"').Append(name).Append("\": ").Append(string.IsNullOrEmpty(json) ? "null" : json);
                return this;
            }

            public Json Text(string name, string value) => Raw(name, value == null ? null : "\"" + TelemetryMeta.Escape(value) + "\"");
            public Json Flag(string name, bool value) => Raw(name, value ? "true" : "false");
            public Json Whole(string name, long value) => Raw(name, value.ToString(Inv));
            public Json Number(string name, double value, string format = "0.###") =>
                Raw(name, double.IsNaN(value) || double.IsInfinity(value) ? null : value.ToString(format, Inv));
            public override string ToString() => _text + "}";
        }
    }
}
