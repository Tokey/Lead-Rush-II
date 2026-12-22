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
            public NetConditioner up, down;
        }

        private INetTransport _transport;
        private readonly Dictionary<int, Link> _links = new Dictionary<int, Link>();
        private readonly Dictionary<string, byte[]> _pendingHello = new Dictionary<string, byte[]>();
        private readonly List<(NetCondition condition, double at)> _botConditions = new List<(NetCondition, double)>();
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

        private void OnApplicationQuit() => Close();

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
                _transport = null;
                return false;
            }
            Role = NetRole.Host;
            LastLeaveReason = "";
            Dedicated = dedicated;
            Lobby = new NetLobby { serverName = LocalName + "'s game" };
            Lobby.mapIndex = Mathf.Clamp(LR2Session.SelectedMapIndex, 0, 3);
            _nextId = 1;
            LocalId = 0;
            if (!dedicated)
            {
                var me = new NetPlayer { id = NewId(), kind = NetPlayerKind.Human, name = LocalName, isHost = true, ready = true };
                Lobby.players.Add(me);
                LocalId = me.id;
            }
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
            _hello.Byte((byte)(botClient ? 1 : 0));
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
            _game = null;
            StudyReset();
            StudySummary = "";
            bool was = Role != NetRole.Off;
            Role = NetRole.Off;
            Connecting = false;
            Dedicated = false;
            BotClient = false;
            Loading = false;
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
            byte[] q = Encoding.ASCII.GetBytes(NetMsg.DiscoveryMagic);
            for (int i = 0; i < NetMsg.PortTries; i++) _transport.Broadcast(q, q.Length, NetMsg.DefaultPort + i);
            // a game on another port is found when that port is the one typed on the screen
            if (BrowsePort > 0 && (BrowsePort < NetMsg.DefaultPort || BrowsePort >= NetMsg.DefaultPort + NetMsg.PortTries))
                _transport.Broadcast(q, q.Length, BrowsePort);
            Servers.RemoveAll(s => now - s.lastSeen > 4.0);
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
            StudyUpdate(now);
            if (Role == NetRole.Host && _lobbyDirty && now >= _nextLobbySend)
            {
                _lobbyDirty = false;
                _nextLobbySend = now + 0.1;
                foreach (var p in Lobby.players)
                    if (p.peer >= 0) SendLobbyStateTo(p);
            }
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

        private bool ShouldScrubFor(NetPlayer p) =>
            p != null && Lobby.turing && p.role == NetRoles.Playtester && !p.admin && !p.isHost;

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
            r.String();
            r.Byte();
            if (!r.Ok || protocol != NetMsg.Protocol) return Encoding.UTF8.GetBytes("The server runs a different network version.");
            if (version != Application.version) return Encoding.UTF8.GetBytes("The server runs game version " + Application.version + "; this game is " + version + ".");
            if (Lobby.Humans >= Mathf.Min(NetLobby.MaxPlayers, Lobby.maxHumans) || Lobby.players.Count >= NetLobby.MaxPlayers)
                return Encoding.UTF8.GetBytes("The game is full.");
            // the hello is read again in OnConnected through this copy
            _pendingHello[from.ToString()] = Copy(hello, offset, length);
            return null;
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
            bool bot = false;
            string key = address != null ? address.ToString() : "";
            if (_pendingHello.TryGetValue(key, out var hello))
            {
                _pendingHello.Remove(key);
                var r = new NetReader(hello, 0, hello.Length);
                r.I32(); r.String();
                name = r.String();
                bot = (r.Byte() & 1) != 0;
            }
            if (Lobby.players.Count >= NetLobby.MaxPlayers || (!bot && Lobby.Humans >= Mathf.Min(NetLobby.MaxPlayers, Lobby.maxHumans)))
            {
                byte[] full = Encoding.UTF8.GetBytes("The game is full.");
                _transport.Disconnect(peer, full, full.Length);
                return;
            }
            var p = new NetPlayer
            {
                id = NewId(), kind = bot ? NetPlayerKind.ClientBot : NetPlayerKind.Human, name = UniqueName(name), peer = peer,
                pilot = bot, ready = bot
            };
            // a condition that the host prepared for the next client bot
            _botConditions.RemoveAll(c => NetTime.Now - c.at > 90.0); // a bot that never arrived
            if (bot && _botConditions.Count > 0) { p.condition = _botConditions[0].condition; _botConditions.RemoveAt(0); }
            if (Lobby.turing) p.role = NetRoles.Playtester;
            Lobby.players.Add(p);
            EnsureAdmin();
            _links[peer] = new Link
            {
                player = p, peer = peer,
                up = new NetConditioner(NextSeed()), down = new NetConditioner(NextSeed())
            };
            Debug.Log("[LR2] B320 net: " + p.name + " joined as player " + p.id + (bot ? " (client bot)" : ""));

            var w = Begin(NetMsg.Welcome);
            w.I32(p.id);
            w.F64(NetTime.Now);
            SendTo(p, w, true);
            SendLobbyStateTo(p);
            if (Lobby.inMatch && _matchStart != null) SendLoadMatchTo(p);
            MarkLobby();
            PlayerJoined?.Invoke(p);
        }

        /// <summary>The next player id: 1 to 250, never one that is in use (the wire holds one byte, 255 is "nobody").</summary>
        private int NewId()
        {
            for (int tries = 0; tries < 250; tries++)
            {
                int id = _nextId;
                _nextId = _nextId >= 250 ? 1 : _nextId + 1;
                if (Lobby.Find(id) == null) return id;
            }
            return 250;
        }

        private ulong NextSeed()
        {
            _seedSource = _seedSource * 6364136223846793005UL + 1442695040888963407UL;
            return _seedSource;
        }

        private string UniqueName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Operator";
            if (name.Length > 24) name = name.Substring(0, 24);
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
            _links.Remove(peer);
            Lobby.players.Remove(link.player);
            EnsureAdmin();
            StudyCheckAskingComplete();
            Debug.Log("[LR2] B320 net: " + link.player.name + " left (" + reason + ")");
            PlayerLeft?.Invoke(link.player);
            MarkLobby();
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
            if (length < 7) return;
            string text = Encoding.ASCII.GetString(data, offset, 7);
            if (Role == NetRole.Host && text == NetMsg.DiscoveryMagic)
            {
                var w = new NetWriter(128);
                w.Bytes(Encoding.ASCII.GetBytes(NetMsg.DiscoveryAnswer), 0, 7);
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
            else if (_browsing && text == NetMsg.DiscoveryAnswer)
            {
                var r = new NetReader(data, offset + 7, length - 7);
                if (r.I32() != NetMsg.Protocol) return;
                var info = new NetServerInfo { version = r.String(), name = r.String(), map = r.String(), players = r.Byte(), maxPlayers = r.Byte(), inMatch = r.Bool(), port = r.U16() };
                if (!r.Ok) return;
                info.address = from.Address.ToString();
                info.lastSeen = NetTime.Now;
                Servers.RemoveAll(s => s.address == info.address && s.port == info.port);
                Servers.Add(info);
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
                    Rtt.Add(NetTime.Now - sent);
                    return;
                }
                case NetMsg.Status when Role == NetRole.Host:
                {
                    int ping = r.U16();
                    float loss = r.F32();
                    if (from != null && (Mathf.Abs(from.pingMs - ping) > 3 || Mathf.Abs(from.lossPercent - loss) > 0.5f))
                    {
                        from.pingMs = ping; from.lossPercent = loss;
                        Lobby.version++;
                        _lobbyDirty = true;
                        _nextLobbySend = Math.Max(_nextLobbySend, NetTime.Now + 0.5);
                        LobbyChanged?.Invoke();
                    }
                    return;
                }
                case NetMsg.Welcome when Role == NetRole.Client:
                    LocalId = r.I32();
                    Status = "In the lobby.";
                    Joined?.Invoke();
                    return;
                case NetMsg.LobbyState when Role == NetRole.Client:
                    Lobby.Read(ref r);
                    LobbyChanged?.Invoke();
                    NetGame.Instance?.OnSettingsChanged();
                    return;
                case NetMsg.LobbyRequest when Role == NetRole.Host:
                    if (from != null)
                    {
                        from.ready = r.Bool();
                        byte team = r.Byte();
                        if (team <= 2) from.team = team;
                        from.weapon = r.SByte(); from.scope = r.SByte();
                        MarkLobby();
                    }
                    return;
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
            Lobby.version++;
            _lobbyDirty = true;
            LobbyChanged?.Invoke();
            NetGame.Instance?.OnSettingsChanged();
        }

        /// <summary>Tells the host this player's own choices (the host applies its own at once).</summary>
        public void RequestLobby(bool ready, byte team, int weapon, int scope)
        {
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
        }

        public NetPlayer AddServerBot(int difficulty = 2, byte team = 0)
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.AddServerBot); return null; }
            if (Role != NetRole.Host || Lobby.players.Count >= NetLobby.MaxPlayers) return null;
            var p = new NetPlayer
            {
                id = NewId(), kind = NetPlayerKind.ServerBot, ready = true, team = team, difficulty = difficulty,
                archetype = (byte)LR2.AI.BotArchetype.HumanLike, subtype = 0
            };
            p.name = "Bot " + p.id;
            Lobby.players.Add(p);
            MarkLobby();
            PlayerJoined?.Invoke(p);
            return p;
        }

        /// <summary>Host: starts another copy of the game on this PC that joins as a client and lets the AI play. The bot
        /// then plays through a real connection, under whatever condition its row in the lobby sets.</summary>
        public bool AddClientBot(NetCondition condition = null)
        {
            if (Role == NetRole.Client) { if (CanEdit) SendAction(NetLobbyAction.AddClientBot); return CanEdit; }
            if (Role != NetRole.Host || Lobby.players.Count >= NetLobby.MaxPlayers) return false;
            if (Application.isEditor)
            {
                Status = "A client bot is a second copy of the built game. The editor cannot start one.";
                LobbyChanged?.Invoke();
                return false;
            }
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                int n = 1;
                foreach (var p in Lobby.players) if (p.kind == NetPlayerKind.ClientBot) n++;
                var info = new System.Diagnostics.ProcessStartInfo(exe,
                    "-lr2NetJoin 127.0.0.1:" + Port + " -lr2NetBot -lr2NetName \"Bot client " + n + "\" -lr2Mute -screen-fullscreen 0 -screen-width 640 -screen-height 360")
                {
                    UseShellExecute = false
                };
                System.Diagnostics.Process.Start(info);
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
            MatchSeed = (uint)(NextSeed() >> 32) | 1u;
            Lobby.inMatch = true;
            Lobby.version++;
            var w = Begin(NetMsg.LoadMatch);
            w.U32(MatchSeed);
            Lobby.Write(w);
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
            Loading = true;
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
            Loading = false;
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
