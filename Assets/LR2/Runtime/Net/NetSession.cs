using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Text;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Net
{
    public enum NetRole { Off, Host, Client }

    public delegate void NetGameHandler(NetPlayer from, byte message, ref NetReader reader);

    /// <summary>
    /// B320: the network session. One object lives from "host" or "join" until "leave", across the menu and the maps. It owns
    /// the transport, the lobby, each player's simulated network condition, the ping, the LAN search and the map loads.
    /// The host is the server (a listen server); <c>-lr2Server</c> runs the same code with no player of its own.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed partial class NetSession : MonoBehaviour, INetTransportEvents
    {
        public static NetSession Instance { get; private set; }
        /// <summary>A session is open (host or client), in the lobby or in a match.</summary>
        public static bool Active => Instance != null && Instance.Role != NetRole.Off;
        public static bool IsServer => Instance != null && Instance.Role == NetRole.Host;
        public static bool IsClient => Instance != null && Instance.Role == NetRole.Client;

        public NetRole Role { get; private set; }
        public NetLobby Lobby { get; private set; } = new NetLobby();
        public int LocalId { get; private set; }
        public NetPlayer LocalPlayer => Lobby.Find(LocalId);
        /// <summary>The server has no player of its own (the dedicated server, and the fair host for studies).</summary>
        public bool Dedicated { get; private set; }
        /// <summary>This client's soldier is played by the AI.</summary>
        public bool BotClient { get; private set; }
        public string Status { get; private set; } = "";
        public string LastLeaveReason { get; private set; } = "";
        public bool Connecting { get; private set; }
        public int Port { get; private set; }
        /// <summary>Host: the addresses of this device, looked up once when the game opens.</summary>
        public string OwnAddresses { get; private set; } = "";
        public uint MatchSeed { get; private set; }
        public bool Loading { get; private set; }
        public readonly RttEstimator Rtt = new RttEstimator();
        public readonly List<NetServerInfo> Servers = new List<NetServerInfo>();

        public event Action LobbyChanged;
        public event Action<string> Left;
        public event Action Joined;
        /// <summary>Host: a player has gone. The game removes its soldier.</summary>
        public event Action<NetPlayer> PlayerLeft;
        /// <summary>Host: a player has connected (in the lobby or during a match).</summary>
        public event Action<NetPlayer> PlayerJoined;

        // traffic counters for the net graph
        public int BytesIn, BytesOut, PacketsIn, PacketsOut;

        private sealed class Link
        {
            public NetPlayer player;
            public int peer;
            /// <summary>The name this PC asked for and its address: a PC that joins again has both again.</summary>
            public string asked;
            public IPAddress from;
            public NetConditioner up, down;

            // The server times each client itself. A question carries a random number and the time of asking stays here, so an
            // answer can come late but never early, and no client can name its own ping.
            private const int Kept = 64; // 12.8 s of questions: longer than the worst simulated round trip
            private readonly uint[] _asked = new uint[Kept];
            private readonly double[] _askedAt = new double[Kept];
            private int _next;
            public readonly RttEstimator rtt = new RttEstimator();
            public double answeredAt = -1000.0;

            public void Asked(uint number, double now)
            {
                _asked[_next] = number; _askedAt[_next] = now;
                _next = (_next + 1) % Kept;
            }

            public void Answered(uint number, double now)
            {
                for (int i = 0; i < Kept; i++)
                {
                    if (_asked[i] != number || _askedAt[i] <= 0.0) continue;
                    rtt.Offer(now - _askedAt[i]);
                    _askedAt[i] = 0.0; // each question counts once
                    answeredAt = now;
                    return;
                }
            }
        }

        private INetTransport _transport;
        private readonly Dictionary<int, Link> _links = new Dictionary<int, Link>();
        // what each PC said when it asked to connect, until its connection stands (the next frame); one that never comes is forgotten
        private readonly Dictionary<string, (byte[] data, double at)> _pendingHello = new Dictionary<string, (byte[], double)>();
        private const int MaxPendingHellos = 32;
        private const double HelloSeconds = 15.0;
        private readonly List<(NetCondition condition, double at)> _botConditions = new List<(NetCondition, double)>();
        // client bots whose program was started and that have not joined yet: they count as taken places
        private readonly List<(string name, double at)> _botsStarting = new List<(string, double)>();
        private const double BotStartSeconds = 90.0;
        private readonly NetWriter _w = new NetWriter(1400);
        private readonly NetWriter _hello = new NetWriter(128);
        private NetGameHandler _game;
        private readonly List<(int player, byte[] data)> _held = new List<(int, byte[])>();
        private int _nextId = 1;
        private bool _lobbyDirty;
        private double _nextPing, _nextStatus, _nextLobbySend, _nextBrowse;
        private bool _browsing;
        public bool Browsing => _browsing;
        /// <summary>One more port the LAN search asks, besides the usual ones.</summary>
        public int BrowsePort { get; set; }
        private bool _wasBackground;
        private byte[] _matchStart;
        private ulong _seedSource = 0x51ED270B9F3C1A77UL;

        public static string LocalName
        {
            get
            {
                string flag = LR2RunFlags.Text("-lr2NetName", null);
                string n = !string.IsNullOrEmpty(flag) ? flag : LR2Settings.PlayerName;
                if (string.IsNullOrWhiteSpace(n)) n = "Operator";
                return n.Length > 24 ? n.Substring(0, 24) : n;
            }
        }

        public static NetSession Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[LR2 Net]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<NetSession>();
            return Instance;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Close();
                Instance = null;
            }
        }

        private void OnApplicationQuit()
        {
            Close();
            LR2.World.ExperimentTelemetryRecorder.WaitForPendingWrite(); // the log of the match that this ended
        }

        // ================================================================ open and close
        /// <summary>Starts a server on this PC. The first free port from <paramref name="port"/> on is used.</summary>
        public bool Host(int port, bool dedicated = false)
        {
            Close();
            _transport = new LiteNetTransport { Events = this };
            bool ok = false;
            for (int i = 0; i < NetMsg.PortTries && !ok; i++)
            {
                ok = _transport.StartHost(port + i, NetLobby.MaxPlayers + 4);
                if (ok) Port = port + i;
            }
            if (!ok)
            {
                Status = "Could not open a port from " + port + " to " + (port + NetMsg.PortTries - 1) + ".";
                _transport.Stop();
                _transport = null;
                return false;
            }
            Role = NetRole.Host;
            LastLeaveReason = "";
            Dedicated = dedicated;
            Lobby = new NetLobby { serverName = LocalName + "'s game", logSession = NetLog.NewSession(), hostMaps = NetCross.OwnMaps };
            Lobby.specialWeapons = (byte)LR2.Game.LR2Session.SpecialWeapons;      // B429: the host's own setting; the console changes it
            OwnAddresses = NetCross.Addresses();
            // no network match on the Aim Lab: a host who has it selected gets the map before it, as before
            Lobby.mapIndex = LR2Session.IsCombatMap(LR2Session.SelectedMapIndex) ? LR2Session.SelectedMapIndex : LR2Session.AimLabIndex - 1;
            _nextId = 1;
            LocalId = 0;
            if (!dedicated)
            {
                var me = new NetPlayer
                {
                    id = NewId(), kind = NetPlayerKind.Human, name = LocalName, isHost = true, ready = true,
                    weapon = OwnWeapon, scope = LR2Session.SelectedPrimaryScope, phone = NetCross.Phone, maps = NetCross.OwnMaps
                };
                DefaultPilot(me);
                Lobby.players.Add(me);
                LocalId = me.id;
            }
            NetCross.FitMap(Lobby);
            KeepRunning(true);
            Status = "Hosting on port " + Port + ".";
            Debug.Log("[LR2] B320 net: hosting on port " + Port + (dedicated ? " (no local player)" : ""));
            MarkLobby();
            Joined?.Invoke();
            return true;
        }

        /// <summary>Connects to a server. The answer arrives later: <see cref="Joined"/> or <see cref="Left"/>.</summary>
        public bool Join(string address, int port, bool botClient = false)
        {
            if (Role != NetRole.Off) Close();
            StopBrowse();
            _transport = new LiteNetTransport { Events = this };
            if (!_transport.StartClient())
            {
                Status = "Could not open a socket.";
                _transport = null;
                return false;
            }
            BotClient = botClient;
            LastLeaveReason = "";
            _hello.Reset();
            _hello.I32(NetMsg.Protocol);
            _hello.String(Application.version);
            _hello.String(LocalName);
            _hello.Byte((byte)((botClient ? 1 : 0) | (NetCross.Phone ? 2 : 0)));
            _hello.I32(NetCross.OwnMaps);
            _transport.Connect(address, port, _hello.Data, _hello.Length);
            Role = NetRole.Client;
            Connecting = true;
            Port = port;
            Rtt.Reset();
            KeepRunning(true);
            Status = "Connecting to " + address + ":" + port + " ...";
            Debug.Log("[LR2] B320 net: joining " + address + ":" + port);
            return true;
        }

        public void Leave(string reason = "You left the game.")
        {
            if (Role == NetRole.Off) return;
            bool inMap = Loading || SceneManager.GetActiveScene().name != LR2Session.MenuScene;
            Close();
            LastLeaveReason = reason;
            Status = reason;
            Left?.Invoke(reason);
            if (inMap) LoadMenu();
        }

        private void Close()
        {
            if (_transport != null) _transport.Stop();
            _transport = null;
            _links.Clear();
            _held.Clear();
            _pendingHello.Clear();
            _botsStarting.Clear();
            _loadoutSaid = false;
            _game = null;
            StudyReset();
            StudySummary = "";
            bool was = Role != NetRole.Off;
            Role = NetRole.Off;
            Connecting = false;
            Dedicated = false;
            BotClient = false;
            _browsing = false;
            NetGame.Shutdown();
            if (was) KeepRunning(false);
        }

        // The project pauses when its window loses focus. A server or a client must keep running, or everyone else stalls.
        private void KeepRunning(bool on)
        {
#if !UNITY_EDITOR
            if (on) { _wasBackground = Application.runInBackground; Application.runInBackground = true; }
            else if (!LR2RunFlags.IsAutomatedRun) Application.runInBackground = _wasBackground;
#endif
        }

        // ================================================================ LAN search
        public void StartBrowse()
        {
            if (Role != NetRole.Off) return;
            if (_transport == null)
            {
                _transport = new LiteNetTransport { Events = this };
                if (!_transport.StartClient()) { _transport = null; return; }
            }
            _browsing = true;
            _nextBrowse = 0.0;
            _subnets = NetCross.Broadcasts(); // once for this search
            Servers.Clear();
        }

        public void StopBrowse()
        {
            if (!_browsing) return;
            _browsing = false;
            if (Role == NetRole.Off && _transport != null) { _transport.Stop(); _transport = null; }
        }

        private void Browse(double now)
        {
            if (!_browsing || _transport == null || now < _nextBrowse) return;
            _nextBrowse = now + 1.0;
            byte[] q = Question;
            for (int i = 0; i < NetMsg.PortTries; i++) _transport.Broadcast(q, q.Length, NetMsg.DefaultPort + i);
            // a game on another port is found when that port is the one typed on the screen
            if (BrowsePort > 0 && (BrowsePort < NetMsg.DefaultPort || BrowsePort >= NetMsg.DefaultPort + NetMsg.PortTries))
                _transport.Broadcast(q, q.Length, BrowsePort);
            for (int n = 0; n < _subnets.Count; n++)
            {
                for (int i = 0; i < NetMsg.PortTries; i++) AskSubnet(n, i, q);
                if (BrowsePort > 0 && (BrowsePort < NetMsg.DefaultPort || BrowsePort >= NetMsg.DefaultPort + NetMsg.PortTries))
                    _transport.SendUnconnected(new IPEndPoint(_subnets[n], BrowsePort), q, q.Length);
            }
            for (int i = Servers.Count - 1; i >= 0; i--)
                if (now - Servers[i].lastSeen > 4.0) Servers.RemoveAt(i);
        }

        private List<IPAddress> _subnets = new List<IPAddress>();
        private readonly Dictionary<int, IPEndPoint> _subnetEnds = new Dictionary<int, IPEndPoint>();

        private void AskSubnet(int net, int port, byte[] q)
        {
            int key = net * NetMsg.PortTries + port;
            if (!_subnetEnds.TryGetValue(key, out var to) || !to.Address.Equals(_subnets[net]))
                _subnetEnds[key] = to = new IPEndPoint(_subnets[net], NetMsg.DefaultPort + port);
            _transport.SendUnconnected(to, q, q.Length);
        }

        private static readonly byte[] Question = Encoding.ASCII.GetBytes(NetMsg.DiscoveryMagic);
        private static readonly byte[] Answer = Encoding.ASCII.GetBytes(NetMsg.DiscoveryAnswer);
        /// <summary>The list of LAN games holds no more than this, whoever answers.</summary>
        private const int MaxServers = 64;

        private static bool Begins(byte[] data, int offset, int length, byte[] with)
        {
            if (length < with.Length) return false;
            for (int i = 0; i < with.Length; i++) if (data[offset + i] != with[i]) return false;
            return true;
        }

        // ================================================================ per frame
        private void Update()
        {
            double now = NetTime.Now;
            FairUpdate(now);
            if (_transport == null) return;
            _transport.Poll();
            if (_transport == null) return; // a disconnect during the poll closed the session
            if (Role == NetRole.Off) { Browse(now); return; }
            Pump(now);

            if (Role == NetRole.Client && !Connecting)
            {
                Rtt.Take();
                if (now >= _nextPing)
                {
                    _nextPing = now + 0.2;
                    var w = Begin(NetMsg.Ping);
                    w.F64(now);
                    SendToServer(w, false);
                }
                if (now >= _nextStatus)
                {
                    _nextStatus = now + 1.0;
                    var w = Begin(NetMsg.Status);
                    w.U16((ushort)Mathf.Clamp((float)(Rtt.Rtt * 1000.0), 0f, 65535f));
                    w.F32(NetGame.Instance != null ? NetGame.Instance.MeasuredLossPercent : 0f);
                    SendToServer(w, false);
                }
            }
            if (Role == NetRole.Host) MeasurePings(now);
            StudyUpdate(now);
            if (Role == NetRole.Host && _lobbyDirty && now >= _nextLobbySend)
            {
                _lobbyDirty = false;
                _nextLobbySend = now + 0.1;
                foreach (var p in Lobby.players)
                    if (p.peer >= 0) SendLobbyStateTo(p);
            }
        }

        /// <summary>
        /// Host: times every client five times a second, and once a second gives the lobby the new pings. The question and the
        /// answer take the way of every other packet: through the player's simulated link and through a frame of each game.
        /// </summary>
        private void MeasurePings(double now)
        {
            foreach (var kv in _links) kv.Value.rtt.Take();
            if (now >= _nextPing)
            {
                _nextPing = now + 0.2;
                foreach (var kv in _links)
                {
                    uint number = Unforeseen();
                    kv.Value.Asked(number, now);
                    var w = Begin(NetMsg.Ping);
                    w.U32(number);
                    SendTo(kv.Value.player, w, false);
                }
            }
            if (now < _nextStatus) return;
            _nextStatus = now + 1.0;
            ForgetOldHellos(now);
            bool changed = false;
            foreach (var kv in _links)
            {
                var link = kv.Value;
                var p = link.player;
                double ms = link.rtt.Rtt * 1000.0;
                // no answer for a while (the PC loads a map, or never answers): the transport's own round trip, which another
                // thread keeps up, and the delay of the simulated link
                if (now - link.answeredAt > 3.0 && p.condition != null)
                    ms = _transport.TransportRtt(link.peer) + p.condition.up.delayMs + p.condition.down.delayMs;
                int ping = (int)Math.Round(Math.Max(0.0, Math.Min(65535.0, ms)));
                if (Math.Abs(p.pingMs - ping) <= 3) continue;
                p.pingMs = ping;
                changed = true;
            }
            if (changed) ConnectionNumbersChanged();
        }

        /// <summary>Host: the newest round trip of a client in seconds, not smoothed (0 before the first answer).</summary>
        public double LastTrip(NetPlayer p) => p != null && _links.TryGetValue(p.peer, out var link) ? link.rtt.Last : 0.0;

        /// <summary>Host: a ping or a loss moved. Everyone hears about it, but not at once and not more than twice a second.</summary>
        private void ConnectionNumbersChanged()
        {
            Lobby.version++;
            _lobbyDirty = true;
            _nextLobbySend = Math.Max(_nextLobbySend, NetTime.Now + 0.5);
            LobbyChanged?.Invoke();
        }

        private void LateUpdate()
        {
            if (_transport == null || Role == NetRole.Off) return;
            Pump(NetTime.Now);
        }

        private readonly List<Link> _pumpList = new List<Link>();

        /// <summary>Host: moves packets through each player's simulated link.</summary>
        private void Pump(double now)
        {
            if (Role != NetRole.Host) return;
            _pumpList.Clear();
            foreach (var kv in _links) _pumpList.Add(kv.Value); // a message can remove a link, so walk a copy
            foreach (var link in _pumpList)
            {
                while (link.up.TryReceive(now, out var p)) Dispatch(link.player, p.data, 0, p.length, p.reliable);
                while (_transport != null && link.down.TryReceive(now, out var p)) Raw(link.peer, p.data, p.length, p.reliable);
            }
        }

        private void Raw(int peer, byte[] data, int length, bool reliable)
        {
            BytesOut += length; PacketsOut++;
            _transport.Send(peer, data, length, reliable);
        }

        // ================================================================ sending
        /// <summary>Starts a message. The writer is shared: finish and send it before the next Begin.</summary>
        public NetWriter Begin(byte message)
        {
            _w.Reset();
            _w.Byte(message);
            return _w;
        }

        public void SendToServer(NetWriter w, bool reliable)
        {
            if (Role != NetRole.Client || _transport == null || Connecting) return;
            Raw(0, w.Data, w.Length, reliable);
        }

        /// <summary>The order of the rounds, and who the AI plays now, are kept from everyone who answers in the test, also from
        /// a playtester who runs the lobby.</summary>
        internal bool ShouldScrubFor(NetPlayer p) => p != null && Lobby.turing && p.role == NetRoles.Playtester;

        private void SendLobbyStateTo(NetPlayer p)
        {
            var w = Begin(NetMsg.LobbyState);
            Lobby.Write(w, ShouldScrubFor(p));
            SendTo(p, w, true);
        }

        private void SendLoadMatchTo(NetPlayer p)
        {
            var w = Begin(NetMsg.LoadMatch);
            w.U32(MatchSeed);
            Lobby.Write(w, ShouldScrubFor(p));
            w.Byte((byte)(LR2.World.LR2SiteGate.NetOpen ? 1 : 0));
            SendTo(p, w, true);
        }

        public void SendTo(NetPlayer player, NetWriter w, bool reliable) => SendTo(player, w.Data, w.Length, reliable);

        public void SendTo(NetPlayer player, byte[] data, int length, bool reliable)
        {
            if (Role != NetRole.Host || player == null || player.peer < 0 || _transport == null) return;
            if (!_links.TryGetValue(player.peer, out var link)) return;
            link.down.Link = player.condition.down;
            if (link.down.Queued == 0 && player.condition.down.IsClean) Raw(link.peer, data, length, reliable);
            else link.down.Send(NetTime.Now, data, 0, length, reliable);
        }

        public void SendAll(NetWriter w, bool reliable, int exceptId = -1)
        {
            if (Role != NetRole.Host) return;
            // the writer is shared, so send from a copy of its bytes when a link holds them
            foreach (var p in Lobby.players)
                if (p.peer >= 0 && p.id != exceptId) SendTo(p, w.Data, w.Length, reliable);
        }

        /// <summary>The game code registers here. Messages that arrived while a map was loading are handed over at once.</summary>
        public void AttachGame(NetGameHandler handler)
        {
            _game = handler;
            if (handler == null) return;
            var held = new List<(int player, byte[] data)>(_held);
            _held.Clear();
            foreach (var h in held)
            {
                var p = Role == NetRole.Host ? Lobby.Find(h.player) : null;
                if (Role == NetRole.Host && p == null) continue;
                var r = new NetReader(h.data, 1, h.data.Length - 1);
                handler(p, h.data[0], ref r);
            }
        }

        // ================================================================ transport events
        private static byte[] Copy(byte[] src, int offset, int length)
        {
            var a = new byte[length];
            Buffer.BlockCopy(src, offset, a, 0, length);
            return a;
        }

        byte[] INetTransportEvents.OnConnectRequest(byte[] hello, int offset, int length, IPEndPoint from)
        {
            var r = new NetReader(hello, offset, length);
            int protocol = r.I32();
            string version = r.String();
            string name = r.String();
            bool bot = (r.Byte() & 1) != 0;
            if (protocol != NetMsg.Protocol)
                return Encoding.UTF8.GetBytes("The server runs a different network version (" + NetMsg.Protocol + ", this game has " + protocol + ").");
            int maps = r.I32();
            if (!r.Ok) return Encoding.UTF8.GetBytes("The server runs a different network version.");
            if (version != Application.version) return Encoding.UTF8.GetBytes("The server runs game version " + Application.version + "; this game is " + version + ".");
            bool full = Lobby.Humans >= Mathf.Min(NetLobby.MaxPlayers, Lobby.maxHumans) || Lobby.players.Count >= NetLobby.MaxPlayers;
            if (full && (bot || LostLink(name, from) == null)) return Encoding.UTF8.GetBytes("The game is full.");
            // a running match cannot change its map for a newcomer
            if (Lobby.inMatch && !NetCross.Has(maps, Lobby.mapIndex))
                return Encoding.UTF8.GetBytes("The match runs on " + MapName(Lobby.mapIndex) + ", which this game does not have. Join when the host is back in the lobby.");
            // the hello is read again in OnConnected through this copy
            double now = NetTime.Now;
            string key = from.ToString();
            if (_pendingHello.Count >= MaxPendingHellos) ForgetOldHellos(now);
            if (_pendingHello.Count >= MaxPendingHellos && !_pendingHello.ContainsKey(key))
                return Encoding.UTF8.GetBytes("The server is busy. Try again in a few seconds.");
            _pendingHello[key] = (Copy(hello, offset, length), now);
            return null;
        }

        private readonly List<string> _oldHellos = new List<string>();

        private void ForgetOldHellos(double now)
        {
            if (_pendingHello.Count == 0) return;
            _oldHellos.Clear();
            foreach (var kv in _pendingHello) if (now - kv.Value.at > HelloSeconds) _oldHellos.Add(kv.Key);
            foreach (string key in _oldHellos) _pendingHello.Remove(key);
        }

        void INetTransportEvents.OnConnected(int peer, IPEndPoint address)
        {
            if (Role == NetRole.Client)
            {
                Connecting = false;
                Status = "Connected. Waiting for the lobby ...";
                return;
            }
            if (Role != NetRole.Host) return;
            string name = "Operator";
            bool bot = false, phone = false;
            int maps = -1;
            string key = address != null ? address.ToString() : "";
            if (_pendingHello.TryGetValue(key, out var hello))
            {
                _pendingHello.Remove(key);
                var r = new NetReader(hello.data, 0, hello.data.Length);
                r.I32(); r.String();
                name = r.String();
                byte flags = r.Byte();
                bot = (flags & 1) != 0; phone = (flags & 2) != 0;
                maps = r.I32();
            }
            var lost = bot ? null : LostLink(name, address);
            if (lost != null)
            {
                byte[] why = Encoding.UTF8.GetBytes("You joined again from this PC.");
                _transport.Disconnect(lost.peer, why, why.Length);
                Gone(lost, "joined again");
            }
            if (Lobby.players.Count >= NetLobby.MaxPlayers || (!bot && Lobby.Humans >= Mathf.Min(NetLobby.MaxPlayers, Lobby.maxHumans)))
            {
                byte[] full = Encoding.UTF8.GetBytes("The game is full.");
                _transport.Disconnect(peer, full, full.Length);
                return;
            }
            var p = new NetPlayer
            {
                id = NewId(), kind = bot ? NetPlayerKind.ClientBot : NetPlayerKind.Human, name = StudyName(name, address) ?? UniqueName(name), peer = peer,
                pilot = bot, ready = bot, phone = phone, maps = maps
            };
            if (!bot) DefaultPilot(p);
            // a condition that the host prepared for the next client bot
            _botConditions.RemoveAll(c => NetTime.Now - c.at > BotStartSeconds); // a bot that never arrived
            if (bot && _botConditions.Count > 0) { p.condition = _botConditions[0].condition; _botConditions.RemoveAt(0); }
            for (int i = 0; bot && i < _botsStarting.Count; i++)
                if (_botsStarting[i].name == name) { _botsStarting.RemoveAt(i); break; }
            if (Lobby.turing) p.role = NetRoles.Playtester;
            StudyReturn(p);
            Lobby.players.Add(p);
            EnsureAdmin();
            _links[peer] = new Link
            {
                player = p, peer = peer, asked = name, from = address != null ? address.Address : null,
                up = new NetConditioner(NextSeed()), down = new NetConditioner(NextSeed())
            };
            Debug.Log("[LR2] B320 net: " + p.name + " joined as player " + p.id + (bot ? " (client bot)" : ""));

            var w = Begin(NetMsg.Welcome);
            w.I32(p.id);
            w.F64(NetTime.Now);
            SendTo(p, w, true);
            SendLobbyStateTo(p);
            if (StudyOpen) SendStudySummary(p);
            if (Lobby.inMatch && _matchStart != null) SendLoadMatchTo(p);
            MarkLobby();
            PlayerJoined?.Invoke(p);
            StudyCheckAskingComplete(); // someone who had answered, lost the connection and is back
        }

        /// <summary>The AI that plays a person's soldier in the bot rounds of the Turing test, until the lobby sets another: every
        /// way into a test (the page, a run flag, a change of roles) starts from the same one.</summary>
        internal static void DefaultPilot(NetPlayer p)
        {
            p.archetype = (byte)LR2.AI.BotArchetype.HumanFitted;
            p.subtype = (byte)LR2.AI.HumanBotSubtype.TokeyFit;
        }

        /// <summary>The highest player id. The match log keeps whom a soldier sees as one bit for each id, and it has 31 of them (the wire
        /// holds one byte, 255 is "nobody").</summary>
        private const int LastId = 31;

        /// <summary>The next player id: never one that is in use, and one that was in the running match only when no other is free, because its
        /// log would then mean two players by one number.</summary>
        private int NewId()
        {
            int met = 0;
            for (int tries = 0; tries < LastId; tries++)
            {
                int id = _nextId;
                _nextId = _nextId >= LastId ? 1 : _nextId + 1;
                if (Lobby.Find(id) != null) continue;
                if (NetLog.Current == null || !NetLog.Current.Met(id)) return id;
                if (met == 0) met = id;
            }
            return met;
        }

        private ulong NextSeed()
        {
            _seedSource = _seedSource * 6364136223846793005UL + 1442695040888963407UL;
            return _seedSource;
        }

        /// <summary>A number nobody can know before it is drawn. NextSeed gives the same row of numbers after every start of the
        /// program: right for a simulated link that a test repeats, wrong for the order of rounds and for a ping question.</summary>
        private static uint Unforeseen() => unchecked((uint)Guid.NewGuid().GetHashCode());

        private string UniqueName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Operator";
            if (name.Length > 24) name = name.Substring(0, 24);
            foreach (char ch in name) if (char.IsControl(ch)) name = name.Replace(ch, ' '); // a line break would split a row of the logs
            string candidate = name;
            for (int n = 2; n < 40; n++)
            {
                bool taken = false;
                foreach (var p in Lobby.players) if (p.name == candidate) taken = true;
                if (!taken) return candidate;
                candidate = name + " " + n;
            }
            return candidate;
        }

        void INetTransportEvents.OnDisconnected(int peer, string reason, byte[] data, int offset, int length)
        {
            if (Role == NetRole.Client)
            {
                string text = length > 0 ? Encoding.UTF8.GetString(data, offset, length)
                    : reason == "ConnectionFailed" ? "No server answered at that address."
                    : reason == "Timeout" ? "The connection to the server was lost."
                    : reason == "RemoteConnectionClose" ? "The host closed the game."
                    : "Disconnected (" + reason + ").";
                Debug.Log("[LR2] B320 net: disconnected: " + text);
                Leave(text);
                return;
            }
            if (Role != NetRole.Host || !_links.TryGetValue(peer, out var link)) return;
            Gone(link, reason);
            StudyCheckAskingComplete();
        }

        /// <summary>Host: this connection is over, and its player leaves the lobby and the match.</summary>
        private void Gone(Link link, string reason)
        {
            _links.Remove(link.peer);
            StudyLeft(link);
            Lobby.players.Remove(link.player);
            EnsureAdmin();
            Debug.Log("[LR2] B320 net: " + link.player.name + " left (" + reason + ")");
            PlayerLeft?.Invoke(link.player);
            MarkLobby();
        }

        private const float LostMs = 3000f;

        /// <summary>Host: this player's PC is there. One whose game crashed stays in the list until its connection times out (20 s),
        /// but nothing is heard of it any more.</summary>
        private bool Heard(NetPlayer p) => p.peer < 0 || _transport.SilentMs(p.peer) < LostMs;

        /// <summary>
        /// Host: a PC whose game crashed or whose cable was out joins again before its old connection has timed out (20 s): that old
        /// connection, or null. It ends when the new one stands. Otherwise the player would be in the lobby twice, the living one
        /// under another name, and a running test would not know them again.
        /// </summary>
        private Link LostLink(string name, IPEndPoint address)
        {
            if (address == null) return null;
            foreach (var link in _links.Values)
            {
                if (link.player.kind != NetPlayerKind.Human || link.asked != name || !address.Address.Equals(link.from)) continue;
                if (_transport.SilentMs(link.peer) > LostMs) return link; // else a second copy of the game on that PC: the first one lives
            }
            return null;
        }

        void INetTransportEvents.OnData(int peer, byte[] data, int offset, int length, bool reliable)
        {
            if (length < 1) return;
            BytesIn += length; PacketsIn++;
            if (Role == NetRole.Client) { Dispatch(null, data, offset, length, reliable); return; }
            if (Role != NetRole.Host || !_links.TryGetValue(peer, out var link)) return;
            link.up.Link = link.player.condition.up;
            if (link.up.Queued == 0 && link.player.condition.up.IsClean) Dispatch(link.player, data, offset, length, reliable);
            else link.up.Send(NetTime.Now, data, offset, length, reliable);
        }

        void INetTransportEvents.OnUnconnected(IPEndPoint from, byte[] data, int offset, int length, bool broadcast)
        {
            if (Role == NetRole.Host && Begins(data, offset, length, Question))
            {
                var w = new NetWriter(128);
                w.Bytes(Answer, 0, Answer.Length);
                w.I32(NetMsg.Protocol);
                w.String(Application.version);
                w.String(Lobby.serverName);
                w.String(MapName(Lobby.mapIndex));
                w.Byte((byte)Lobby.players.Count);
                w.Byte((byte)Mathf.Min(NetLobby.MaxPlayers, Lobby.maxHumans));
                w.Bool(Lobby.inMatch);
                w.U16((ushort)Port);
                _transport.SendUnconnected(from, w.Data, w.Length);
            }
            else if (_browsing && Begins(data, offset, length, Answer))
            {
                var r = new NetReader(data, offset + Answer.Length, length - Answer.Length);
                int protocol = r.I32();
                var info = new NetServerInfo { version = r.String(), name = r.String(), map = r.String(), players = r.Byte(), maxPlayers = r.Byte(), inMatch = r.Bool(), port = r.U16() };
                if (!r.Ok) return;
                // a game that cannot be joined is listed all the same: an empty list would give no reason
                info.problem = protocol != NetMsg.Protocol || info.version != Application.version ? "different version" : null;
                info.address = from.Address.ToString();
                info.lastSeen = NetTime.Now;
                for (int i = Servers.Count - 1; i >= 0; i--)
                    if (Servers[i].address == info.address && Servers[i].port == info.port) Servers.RemoveAt(i);
                if (Servers.Count < MaxServers) Servers.Add(info);
            }
        }

        public static string MapName(int index)
        {
            var names = LR2Session.MapDisplayNames;
            if (index < 0 || index >= names.Length) return "?";
            string n = names[index];
            int cut = n.IndexOf("  -  ", StringComparison.Ordinal);
            return cut > 0 ? n.Substring(0, cut) : n;
        }

        // ================================================================ messages
        private void Dispatch(NetPlayer from, byte[] data, int offset, int length, bool reliable)
        {
            byte msg = data[offset];
            var r = new NetReader(data, offset + 1, length - 1);
            switch (msg)
            {
                case NetMsg.Ping when Role == NetRole.Host:
                {
                    double t = r.F64();
                    var w = Begin(NetMsg.Pong);
                    w.F64(t);
                    w.F64(NetTime.Now);
                    SendTo(from, w, false);
                    return;
                }
                case NetMsg.Pong when Role == NetRole.Client:
                {
                    double sent = r.F64();
                    Rtt.Offer(NetTime.Now - sent);
                    return;
                }
                case NetMsg.Ping when Role == NetRole.Client: // the server times this PC: the answer goes back at once
                {
                    uint number = r.U32();
                    if (!r.Ok) return;
                    var w = Begin(NetMsg.Pong);
                    w.U32(number);
                    SendToServer(w, false);
                    return;
                }
                case NetMsg.Pong when Role == NetRole.Host:
                {
                    uint number = r.U32();
                    if (r.Ok && from != null && _links.TryGetValue(from.peer, out var link)) link.Answered(number, NetTime.Now);
                    return;
                }
                case NetMsg.Status when Role == NetRole.Host:
                {
                    r.U16(); // the ping as the client sees it; the server goes by its own measure (MeasurePings)
                    float loss = r.F32();
                    if (from == null || !r.Ok || float.IsNaN(loss)) return;
                    loss = Mathf.Clamp(loss, 0f, 100f);
                    if (Mathf.Abs(from.lossPercent - loss) <= 0.5f) return;
                    from.lossPercent = loss;
                    ConnectionNumbersChanged();
                    return;
                }
                case NetMsg.Welcome when Role == NetRole.Client:
                    LocalId = r.I32();
                    Status = "In the lobby.";
                    Joined?.Invoke();
                    return;
                case NetMsg.LobbyState when Role == NetRole.Client:
                    Lobby.Read(ref r);
                    SayLoadout();
                    LobbyChanged?.Invoke();
                    NetGame.Instance?.OnSettingsChanged();
                    return;
                case NetMsg.LobbyRequest when Role == NetRole.Host:
                {
                    bool ready = r.Bool();
                    byte team = r.Byte();
                    int weapon = r.SByte(), scope = r.SByte();
                    if (from == null || !r.Ok) return;
                    from.ready = ready;
                    if (team <= 2) from.team = team;
                    // a gun this lobby does not allow becomes the standard default, not the nearest number in the list
                    from.weapon = weapon > LR2Session.WeaponMaxIndexFor(Lobby.SpecialMode) ? 1 : Mathf.Max(weapon, -1);
                    from.scope = Mathf.Clamp(scope, -1, LR2Session.ScopeNames.Length - 1);
                    MarkLobby();
                    return;
                }
                case NetMsg.LobbyEdit when Role == NetRole.Host:
                    ApplyEdit(from, ref r);
                    return;
                case NetMsg.LobbyAction when Role == NetRole.Host:
                    ApplyAction(from, ref r);
                    return;
                case NetMsg.Rating when Role == NetRole.Host:
                {
                    int round = r.Byte();
                    byte guess = r.Byte(), confidence = r.Byte();
                    if (r.Ok && round == Lobby.round) TakeAnswer(from, guess, confidence);
                    return;
                }
                case NetMsg.Study when Role == NetRole.Client:
                    StudySummary = r.String();
                    LobbyChanged?.Invoke();
                    return;
                case NetMsg.LoadMatch when Role == NetRole.Client:
                {
                    MatchSeed = r.U32();
                    Lobby.Read(ref r);
                    LR2.World.LR2SiteGate.NetOpen = r.Remaining > 0 && r.Byte() != 0;
                    LobbyChanged?.Invoke();
                    BeginLoad();
                    return;
                }
                case NetMsg.ReturnToLobby when Role == NetRole.Client:
                    Lobby.inMatch = false;
                    LoadMenu();
                    return;
            }
            if (_game != null) _game(from, msg, ref r);
            else if (reliable && _held.Count < 512) _held.Add((from != null ? from.id : 0, Copy(data, offset, length)));
        }

        // ================================================================ lobby
        /// <summary>Host: call after any change to <see cref="Lobby"/>. Everyone gets the new state.</summary>
        public void MarkLobby()
        {
            if (Role == NetRole.Client)
            {
                // an admin who is not the server: the server gets this PC's copy and sends everyone the result
                if (CanEdit) SendEdit();
                LobbyChanged?.Invoke();
                return;
            }
            NetCross.FitMap(Lobby);
            Lobby.version++;
            _lobbyDirty = true;
            LobbyChanged?.Invoke();
            NetGame.Instance?.OnSettingsChanged();
        }

        private bool _loadoutSaid;

        /// <summary>A client's own soldier carries the weapon saved on this PC. The server and the other PCs must build the same
        /// one, so it is named as soon as the lobby is known, whether or not the lobby page is ever opened.</summary>
        private void SayLoadout()
        {
            var me = LocalPlayer;
            if (_loadoutSaid || me == null) return;
            _loadoutSaid = true;
            if (me.weapon < 0 || me.scope < 0) RequestLobby(me.ready, me.team, me.weapon, me.scope);
        }

        /// <summary>The gun this PC asks for: the saved choice; a scripted check may name another (-lr2NetWeapon n).</summary>
        private static int OwnWeapon => LR2RunFlags.IsAutomatedRun
            ? Mathf.Clamp((int)LR2RunFlags.Number("-lr2NetWeapon", LR2Session.SelectedPrimaryWeapon), 0, LR2Session.SelectablePrimaryCount - 1)
            : LR2Session.SelectedPrimaryWeapon;

        /// <summary>Tells the host this player's own choices (the host applies its own at once). A weapon or sight below 0 stands
        /// for the choice saved on this PC.</summary>
        public void RequestLobby(bool ready, byte team, int weapon, int scope)
        {
            if (weapon < 0) weapon = OwnWeapon;
            if (weapon > LR2Session.WeaponMaxIndexFor(Lobby.SpecialMode)) weapon = LR2Session.SelectedStandardWeapon;
            if (scope < 0) scope = LR2Session.SelectedPrimaryScope;
            if (Role == NetRole.Host)
            {
                var me = LocalPlayer;
                if (me == null) return;
                me.ready = ready; me.team = team; me.weapon = weapon; me.scope = scope;
                MarkLobby();
                return;
            }
            var w = Begin(NetMsg.LobbyRequest);
            w.Bool(ready); w.Byte(team); w.SByte((sbyte)weapon); w.SByte((sbyte)scope);
            SendToServer(w, true);
            if (!Connecting) _loadoutSaid = true;
        }

        public NetPlayer AddServerBot(int difficulty = 2, byte team = 0)
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.AddServerBot); return null; }
            if (Role != NetRole.Host || Lobby.players.Count >= NetLobby.MaxPlayers) return null;
            var p = new NetPlayer
            {
                id = NewId(), kind = NetPlayerKind.ServerBot, ready = true, team = team, difficulty = difficulty,
                archetype = (byte)LR2.AI.BotArchetype.HumanLike, subtype = 0, name = FreeCallsign()
            };
            Lobby.players.Add(p);
            MarkLobby();
            PlayerJoined?.Invoke(p);
            return p;
        }

        // Bots carry callsigns like people do: a lobby that hides who is a bot must not give it away by the name. The lobby page
        // of whoever runs the game says which are bots.
        private static readonly string[] Callsigns =
        {
            "Ridge", "Maddox", "Corvid", "Sable", "Halden", "Brisk", "Marlow", "Tern", "Orson", "Pike", "Lark", "Dane",
            "Wren", "Cutter", "Holt", "Vesper", "Nash", "Quill", "Rowan", "Slate", "Teague", "Birch", "Keaton", "Ames"
        };

        private string FreeCallsign()
        {
            int first = (int)(Unforeseen() % (uint)Callsigns.Length);
            for (int i = 0; i < Callsigns.Length; i++)
            {
                string name = Callsigns[(first + i) % Callsigns.Length];
                bool taken = false;
                foreach (var p in Lobby.players) if (p.name == name) taken = true;
                foreach (var b in _botsStarting) if (b.name == name) taken = true;
                if (!taken) return name;
            }
            return UniqueName(Callsigns[first]);
        }

        /// <summary>Host: starts another copy of the game on this PC that joins as a client and lets the AI play. The bot
        /// then plays through a real connection, under whatever condition its row in the lobby sets.</summary>
        public bool AddClientBot(NetCondition condition = null)
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.AddClientBot); return CanEdit; }
            if (Role != NetRole.Host || Lobby.players.Count >= NetLobby.MaxPlayers) return false;
            if (NetCross.Phone)
            {
                Status = "A phone cannot start a second game. Add a server bot.";
                LobbyChanged?.Invoke();
                return false;
            }
            if (Application.isEditor)
            {
                Status = "A client bot is a second copy of the built game. The editor cannot start one.";
                LobbyChanged?.Invoke();
                return false;
            }
            // each one is a whole game: never more on the way than there are places left
            if (Lobby.players.Count + BotsStarting() >= NetLobby.MaxPlayers)
            {
                Status = "The lobby is full: the client bots that are still starting have the last places.";
                LobbyChanged?.Invoke();
                return false;
            }
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                string name = FreeCallsign();
                var info = new System.Diagnostics.ProcessStartInfo(exe,
                    "-lr2NetJoin 127.0.0.1:" + Port + " -lr2NetBot -lr2BareMuzzle -lr2NetName \"" + name + "\" -lr2Mute -screen-fullscreen 0 -screen-width 640 -screen-height 360")
                {
                    UseShellExecute = false
                };
                System.Diagnostics.Process.Start(info);
                _botsStarting.Add((name, NetTime.Now));
                if (condition != null) _botConditions.Add((condition, NetTime.Now));
                Status = "Starting a client bot ...";
                LobbyChanged?.Invoke();
                return true;
            }
            catch (Exception e)
            {
                Status = "Could not start a client bot: " + e.Message;
                LobbyChanged?.Invoke();
                return false;
            }
        }

        /// <summary>Client bots on their way into the lobby. One that did not arrive in time is given up.</summary>
        private int BotsStarting()
        {
            for (int i = _botsStarting.Count - 1; i >= 0; i--)
                if (NetTime.Now - _botsStarting[i].at > BotStartSeconds) _botsStarting.RemoveAt(i);
            return _botsStarting.Count;
        }

        public void Remove(int playerId)
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.Remove, playerId); return; }
            if (Role != NetRole.Host) return;
            var p = Lobby.Find(playerId);
            if (p == null || p.isHost) return;
            if (p.peer >= 0)
            {
                byte[] why = Encoding.UTF8.GetBytes("The host removed you from the game.");
                _transport.Disconnect(p.peer, why, why.Length);
                return; // the disconnect event removes the player
            }
            Lobby.players.Remove(p);
            PlayerLeft?.Invoke(p);
            MarkLobby();
        }

        // ================================================================ match start and end
        /// <summary>Host: puts players without a team on the smaller side, then tells everyone to load the map.</summary>
        public void StartMatch()
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.Start); return; }
            if (Role != NetRole.Host || Loading) return;
            if (Lobby.turing) StartStudy(); // the test runs its rounds by its own schedule
            else StartMatchNow();
        }

        private void StartMatchNow()
        {
            if (Role != NetRole.Host || Loading) return;
            if (Lobby.IsTeamMode)
            {
                int a = 0, b = 0;
                foreach (var p in Lobby.players) { if (p.team == 1) a++; else if (p.team == 2) b++; }
                foreach (var p in Lobby.players)
                    if (p.team == 0) { if (a <= b) { p.team = 1; a++; } else { p.team = 2; b++; } }
            }
            foreach (var p in Lobby.players) p.loaded = false;
            NetCross.FitMap(Lobby);
            NetCross.DropFitNotice(Lobby); // said in the lobby: not for the screen of the running match
            MatchSeed = (uint)(NextSeed() >> 32) | 1u;
            Lobby.inMatch = true;
            Lobby.walls = LR2.World.NetWorld.Wanted;
            Lobby.bigThings = Lobby.walls && LR2.World.LR2Levolution.Wanted;
            Lobby.matchNo++;
            Lobby.version++;
            LR2.World.LR2SiteGate.NetOpen = LR2.World.LR2SiteGate.OwnWish;      // the host decides for everybody
            var w = Begin(NetMsg.LoadMatch);
            w.U32(MatchSeed);
            Lobby.Write(w);
            w.Byte((byte)(LR2.World.LR2SiteGate.NetOpen ? 1 : 0));
            _matchStart = w.ToArray();
            foreach (var p in Lobby.players)
                if (p.peer >= 0) SendLoadMatchTo(p);
            _lobbyDirty = false;
            LobbyChanged?.Invoke();
            BeginLoad();
        }

        /// <summary>Host: ends the match for everyone and goes back to the lobby.</summary>
        public void ReturnToLobby()
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.ReturnToLobby); return; }
            if (Role != NetRole.Host) return;
            StudyReset();
            Lobby.inMatch = false;
            _matchStart = null;
            foreach (var p in Lobby.players) { p.loaded = false; if (!p.isHost && p.kind == NetPlayerKind.Human) p.ready = false; }
            var w = Begin(NetMsg.ReturnToLobby);
            SendAll(w, true);
            MarkLobby();
            LoadMenu();
        }

        private void BeginLoad()
        {
            StudyAnsweredRound = 0; // a round begins; the last test can have ended after a round of the same number
            int map = Mathf.Clamp(Lobby.mapIndex, 0, LR2Session.MapScenes.Length - 1);
            string scene = LR2Session.MapScenes[map];
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError("[LR2] B320 net: map '" + scene + "' is not in this build.");
                if (Role == NetRole.Client) Leave("This game does not have the map " + scene + ".");
                return;
            }
            WantScene(scene, LR2Session.MapDisplayNames[map], true);
        }

        private string _wantScene, _wantName;
        private bool _wantMatch;

        /// <summary>Where this PC should be. Loads run one at a time; a wish made during a load is carried out after it,
        /// so a match start that arrives while the menu loads is not lost, and a session that closed while the map
        /// loaded ends in the menu.</summary>
        private void WantScene(string scene, string niceName, bool match)
        {
            _wantScene = scene; _wantName = niceName; _wantMatch = match;
            if (!Loading) StartCoroutine(LoadRoutine());
        }

        private void LoadMenu()
        {
            AttachGame(null);
            NetGame.Shutdown();
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Loading || SceneManager.GetActiveScene().name != LR2Session.MenuScene)
                WantScene(LR2Session.MenuScene, null, false);
            else _wantScene = null;
        }

        private IEnumerator LoadRoutine()
        {
            // only this routine says when a load is over: a session that closes in the middle of one still has the way to the menu before it
            Loading = true;
            try
            {
                while (_wantScene != null)
                {
                    string scene = _wantScene, niceName = _wantName;
                    bool match = _wantMatch;
                    _wantScene = null;
                    if (match)
                    {
                        if (Role == NetRole.Off) continue; // the session closed before the map load began
                        AttachGame(null);
                        NetGame.Prepare(this);
                        LR2.World.MenuCinematic.Release();
                    }
                    else if (SceneManager.GetActiveScene().name == scene) continue;
                    bool curtain = niceName != null && !LR2RunFlags.IsAutomatedRun;
                    if (curtain)
                    {
                        LR2.UI.LR2LoadingIntro.BeginSceneTransition(niceName);
                        LR2.UI.LR2LoadingIntro.SetTransitionProgress(0.05f, niceName);
                    }
                    var op = SceneManager.LoadSceneAsync(scene);
                    if (op == null) break;
                    op.allowSceneActivation = false;
                    float start = Time.unscaledTime;
                    while (!op.isDone)
                    {
                        float elapsed = Time.unscaledTime - start;
                        float pct = Mathf.Min(Mathf.Clamp01(op.progress / 0.9f), Mathf.Clamp01(elapsed / 0.65f));
                        if (curtain) LR2.UI.LR2LoadingIntro.SetTransitionProgress(pct, niceName);
                        if (op.progress >= 0.9f && (elapsed >= 0.65f || _wantScene != null))
                        {
                            if (curtain) LR2.UI.LR2LoadingIntro.SetTransitionProgress(1f, niceName);
                            op.allowSceneActivation = true;
                        }
                        yield return null;
                    }
                }
            }
            finally { Loading = false; }
        }

        /// <summary>Host: a client reported that its map is loaded.</summary>
        public void MarkLoaded(NetPlayer p)
        {
            if (p == null || p.loaded) return;
            p.loaded = true;
            MarkLobby();
        }

        /// <summary>Host: a line of text for everyone (shown in the lobby and on the HUD).</summary>
        public void Notice(string text)
        {
            Lobby.notice = text ?? "";
            MarkLobby();
        }
    }
}
