// B320: stand-ins for the engine and the game, as small as the session code allows, and a network in memory with its own clock.
// NetTransport.cs of the game is not compiled here: its interfaces, LiteNetTransport and NetTime are the ones below.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using LR2.Net;

namespace UnityEngine
{
    public class Object { public string name; public static void DontDestroyOnLoad(Object o) { } public static void Destroy(Object o) { } }
    public class Component : Object { public GameObject gameObject; }
    public class Coroutine { }
    public class MonoBehaviour : Component
    {
        public Coroutine StartCoroutine(IEnumerator e) { if (e.MoveNext()) Sim.Pc.Current.routines.Add(e); return null; }
    }
    public class GameObject : Object
    {
        public GameObject(string n) { name = n; }
        public T AddComponent<T>() where T : Component, new() => new T { gameObject = this };
    }
    public static class Application
    {
        public static bool isEditor => true; // never starts a program
        public static bool runInBackground;
        public static string version => "test";
        public static string persistentDataPath => Sim.Pc.Current.dir;
        public static bool CanStreamedLevelBeLoaded(string s) => true;
    }
    public static class Debug
    {
        public static void Log(object o) => Sim.World.Log(o, 0);
        public static void LogWarning(object o) => Sim.World.Log(o, 1);
        public static void LogError(object o) => Sim.World.Log(o, 2);
    }
    public static class Mathf
    {
        public static float Abs(float v) => Math.Abs(v);
        public static int CeilToInt(float v) => (int)Math.Ceiling(v);
        public static float Clamp(float v, float a, float b) { if (v < a) v = a; else if (v > b) v = b; return v; }
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
    }
    public static class Time { public static float timeScale; public static float unscaledTime => (float)Sim.World.Now; }
    public enum CursorLockMode { None }
    public static class Cursor { public static CursorLockMode lockState; public static bool visible; }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)] public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { } }
    [AttributeUsage(AttributeTargets.Class)] public class DefaultExecutionOrderAttribute : Attribute { public DefaultExecutionOrderAttribute(int n) { } }
    public class AsyncOperation
    {
        // loads run one after the other: one that may not activate yet holds up the ones behind it
        public string scene; public double seconds, readyAt = double.MaxValue; public bool allowSceneActivation; private bool _done;
        public float progress => Sim.World.Now >= readyAt ? 0.9f : 0.3f;
        public bool isDone { get { return _done; } }
        public static void Step(Sim.Pc pc)
        {
            if (pc.loads.Count == 0) return;
            var op = pc.loads.Peek();
            if (op.readyAt == double.MaxValue) op.readyAt = Sim.World.Now + op.seconds;
            if (!op.allowSceneActivation || Sim.World.Now < op.readyAt) return;
            pc.loads.Dequeue(); op._done = true; pc.SceneIs(op.scene);
        }
    }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name; }
    public static class SceneManager
    {
        public static Scene GetActiveScene() => new Scene { name = Sim.Pc.Current.scene };
        public static AsyncOperation LoadSceneAsync(string s)
        {
            var pc = Sim.Pc.Current;
            var op = new AsyncOperation { scene = s, seconds = s == LR2.Core.LR2Session.MenuScene ? 0.3 : pc.loadSeconds };
            pc.loads.Enqueue(op);
            return op;
        }
    }
}

namespace LR2.Core
{
    public static class LR2Edition { public static bool Research = true; }
    public static class LR2RunFlags { public static bool IsAutomatedRun => true; public static bool HasFlag(string f) => false; public static string Text(string f, string d) => d; public static float Number(string f, float d) => d; }
    public static class LR2Settings { public static string PlayerName => Sim.Pc.Current.callsign; }
    public static class LR2Session
    {
        public const string MenuScene = "Menu";
        public static readonly string[] MapScenes = { "MapA", "MapB", "MapC", "MapD" };
        public static readonly string[] MapDisplayNames = { "A  -  one", "B", "C", "D" };
        public static readonly string[] PrimaryWeaponNames = { "0", "1", "2", "3", "4", "5" };
        public static readonly string[] ScopeNames = { "0", "1", "2", "3" };
        public static int SelectedMapIndex, SelectedPrimaryWeapon, SelectedPrimaryScope;
    }
}
namespace LR2.Game { internal static class Nothing { } }
namespace LR2.AI
{
    public enum BotArchetype { HumanLike = 0, DumbRobotic = 1, LlmEnhanced = 2, HumanFitted = 3 }
    public enum HumanBotSubtype { Research = 0, TokeyFit = 1, ProAggressive = 2 }
}
namespace LR2.UI { public static class LR2LoadingIntro { public static void BeginSceneTransition(string n) { } public static void SetTransitionProgress(float p, string n) { } } }
namespace LR2.World { public static class MenuCinematic { public static void Release() { } } public static class NetWorld { public static bool Wanted => true; } public static class LR2Levolution { public static bool Wanted => true; } public static class LR2SiteGate { public static bool NetOpen { get; set; } public static bool OwnWish => false; } }

namespace LR2.Net
{
    public interface INetTransport
    {
        bool StartHost(int port, int maxPeers);
        bool StartClient();
        void Connect(string address, int port, byte[] hello, int helloLength);
        void Poll();
        void Stop();
        void Send(int peer, byte[] data, int length, bool reliable);
        void Disconnect(int peer, byte[] reason, int reasonLength);
        void SendUnconnected(IPEndPoint to, byte[] data, int length);
        void Broadcast(byte[] data, int length, int port);
        int LocalPort { get; }
        int TransportRtt(int peer);
        float SilentMs(int peer);
        INetTransportEvents Events { get; set; }
    }

    public interface INetTransportEvents
    {
        byte[] OnConnectRequest(byte[] hello, int offset, int length, IPEndPoint from);
        void OnConnected(int peer, IPEndPoint address);
        void OnDisconnected(int peer, string reason, byte[] data, int offset, int length);
        void OnData(int peer, byte[] data, int offset, int length, bool reliable);
        void OnUnconnected(IPEndPoint from, byte[] data, int offset, int length, bool broadcast);
    }

    public sealed class LiteNetTransport : Sim.FakeTransport { }
    public static class NetTime { public static double Now => Sim.World.Now; }

    /// <summary>The match, as far as the session knows it: who is in it, "loaded" and the end of the round.</summary>
    public sealed class NetGame
    {
        public sealed class Stats { public int kills, deaths; }
        public sealed class Body { public Stats stats = new Stats(); }
        public sealed class Ent { public int id; public Body c = new Body(); }

        public static NetGame Instance => Sim.Pc.Current.game;
        public float MeasuredLossPercent => 0f;
        public readonly List<Ent> Ents = new List<Ent>();
        public bool running, ended;
        private NetSession _s;
        private bool _server;
        private double _startedAt, _playUntil = -1;

        public static void Prepare(NetSession s) { Shutdown(); Sim.Pc.Current.game = new NetGame { _s = s, _server = s.Role == NetRole.Host }; }
        public static void Shutdown()
        {
            var g = Sim.Pc.Current.game;
            Sim.Pc.Current.game = null;
            if (g == null) return;
            g.running = false;
            if (g._server && g._s != null) { g._s.PlayerLeft -= g.OnLeft; g._s.PlayerJoined -= g.OnJoined; }
        }
        public void OnSettingsChanged() { }

        public void MatchStart()
        {
            _startedAt = Sim.World.Now;
            running = true;
            _s.AttachGame(OnMessage);
            if (_server)
            {
                foreach (var p in _s.Lobby.players) Spawn(p);
                _s.PlayerLeft += OnLeft; _s.PlayerJoined += OnJoined;
            }
            else { var w = _s.Begin(NetMsg.Loaded); _s.SendToServer(w, true); }
        }

        private void Spawn(NetPlayer p)
        {
            foreach (var e in Ents) if (e.id == p.id) return;
            bool own = p.id == _s.LocalId;
            if (own && _s.Dedicated) return;
            if (!own && p.kind != NetPlayerKind.ServerBot && p.peer < 0) return;
            Ents.Add(new Ent { id = p.id, c = new Body { stats = new Stats { kills = p.id, deaths = 1 } } });
        }
        private void OnLeft(NetPlayer p) { Ents.RemoveAll(e => e.id == p.id); }
        private void OnJoined(NetPlayer p) { if (p.kind == NetPlayerKind.ServerBot) Spawn(p); }

        private void OnMessage(NetPlayer from, byte msg, ref NetReader r)
        {
            if (_server && msg == NetMsg.Loaded && from != null) { _s.MarkLoaded(from); Spawn(from); }
        }

        public void Update()
        {
            if (!running || !_server || ended) return;
            double now = Sim.World.Now;
            if (_playUntil < 0)
            {
                bool hold = false;
                foreach (var p in _s.Lobby.players) if (p.peer >= 0 && !p.loaded) hold = true;
                if (hold && now - _startedAt < 15.0) return;
                _playUntil = now + _s.Lobby.countdownSeconds + _s.Lobby.roundSeconds;
            }
            if (now < _playUntil) return;
            ended = true;
            _s.StudyMatchEnded(this);
        }
    }
}

namespace Sim
{
    public sealed class World
    {
        [ThreadStatic] public static World Of;
        public static double Now => Of != null ? Of.now : 0.0;
        public double now = 1.0;
        public readonly List<Pc> pcs = new List<Pc>();
        public readonly Dictionary<int, FakeTransport> hosts = new Dictionary<int, FakeTransport>();
        public readonly List<string> log = new List<string>();
        public Random rng = new Random(1);
        public double latency = 0.02;
        public int errors;

        public static void Log(object o, int kind)
        {
            if (Of == null) return;
            string who = Pc.Current != null ? Pc.Current.tag : "?";
            Of.log.Add(Of.now.ToString("F2") + " " + who + (kind == 2 ? " ERROR " : kind == 1 ? " WARNING " : " ") + o);
            if (kind == 2) Of.errors++;
        }
    }

    /// <summary>One computer with one running game.</summary>
    public sealed class Pc
    {
        [ThreadStatic] public static Pc Current;
        public string tag, callsign, dir, scene = "Menu";
        public IPAddress address;
        public double loadSeconds = 1.0;
        public NetSession s;
        public NetGame game;
        public readonly Queue<UnityEngine.AsyncOperation> loads = new Queue<UnityEngine.AsyncOperation>();
        public readonly List<IEnumerator> routines = new List<IEnumerator>();
        public bool alive = true;
        public double cutUntil; // the cable is out
        public bool welcome;    // the server has said the number of this player
        public bool Cut => World.Now < cutUntil;
        public FakeTransport transport;
        private readonly Action _update, _late;

        public Pc(string tag, string callsign, string ip, string dir)
        {
            this.tag = tag; this.callsign = callsign; this.dir = dir; address = IPAddress.Parse(ip);
            Do(() => s = new NetSession());
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            _update = (Action)Delegate.CreateDelegate(typeof(Action), s, typeof(NetSession).GetMethod("Update", f));
            _late = (Action)Delegate.CreateDelegate(typeof(Action), s, typeof(NetSession).GetMethod("LateUpdate", f));
            s.Joined += () => welcome = true; s.Left += _ => welcome = false;
            World.Of.pcs.Add(this);
        }

        public void Do(Action a) { var was = Current; Current = this; try { a(); } finally { Current = was; } }

        public void SceneIs(string name)
        {
            scene = name;
            if (name != LR2.Core.LR2Session.MenuScene && game != null) game.MatchStart();
        }

        public void Frame()
        {
            if (!alive) return;
            Do(() =>
            {
                _update();
                UnityEngine.AsyncOperation.Step(this);
                for (int i = 0; i < routines.Count; i++) if (!routines[i].MoveNext()) routines.RemoveAt(i--);
                game?.Update();
                _late();
            });
        }

        /// <summary>The program is gone from one moment to the next: nothing is said to the other side.</summary>
        public void Crash()
        {
            alive = false;
            transport?.Die();
            World.Log("CRASH of " + tag, 0);
        }
    }

    /// <summary>Stands for LiteNetTransport: the same order of events, a delay, no sockets. A living game is heard twice a second
    /// (the library's own thread), a dead one is noticed after 20 s.</summary>
    public class FakeTransport : INetTransport
    {
        public sealed class Conn
        {
            public FakeTransport client, host;
            public int id;                       // at the host
            public IPEndPoint clientEnd;
            public bool openAtHost, openAtClient;
            public double hostHeard, clientHeard;
        }
        private const double Timeout = 20.0;
        public INetTransportEvents Events { get; set; }
        private readonly World _w = World.Of;
        private readonly Pc _pc = Pc.Current;
        private readonly List<(double at, int order, Action what)> _inbox = new List<(double, int, Action)>();
        private int _order;
        private double _lastReliable;
        private bool _host, _running, _dead;
        private int _port;
        public readonly Dictionary<int, Conn> conns = new Dictionary<int, Conn>(); // by the id of the peer on this side
        private static int _ephemeral = 50000;

        public FakeTransport() { _pc.transport = this; }
        public bool Dead => _dead || !_running;
        private bool Reach(FakeTransport other) => !other.Dead && !_pc.Cut && !other._pc.Cut;
        private readonly List<(FakeTransport to, Action what)> _waiting = new List<(FakeTransport, Action)>(); // reliable packets, sent again until they get through
        public int LocalPort => _port;
        public bool StartHost(int port, int maxPeers)
        {
            if (_w.hosts.TryGetValue(port, out var h) && !h.Dead) return false;
            _host = true; _running = true; _port = port; _w.hosts[port] = this; return true;
        }
        public bool StartClient() { _host = false; _running = true; _port = 50000 + System.Threading.Interlocked.Increment(ref _ephemeral) % 15000; return true; }

        private void Post(double at, Action what) { _inbox.Add((at, _order++, what)); }

        public void Connect(string address, int port, byte[] hello, int length)
        {
            var copy = new byte[length]; Buffer.BlockCopy(hello, 0, copy, 0, length);
            var me = new IPEndPoint(_pc.address, _port);
            if (!_w.hosts.TryGetValue(port, out var h) || !Reach(h))
            {
                Post(_w.now + 5.0, () => Events.OnDisconnected(0, "ConnectionFailed", null, 0, 0));
                return;
            }
            h.Post(_w.now + _w.latency, () =>
            {
                byte[] no = h.Events.OnConnectRequest(copy, 0, copy.Length, me);
                if (no != null) { Post(_w.now + _w.latency, () => Events.OnDisconnected(0, "ConnectionRejected", no, 0, no.Length)); return; }
                int id = 0; while (h.conns.ContainsKey(id)) id++;
                var c = new Conn { client = this, host = h, id = id, clientEnd = me, openAtHost = true, hostHeard = _w.now, clientHeard = _w.now };
                h.conns[id] = c;
                h.Post(_w.now, () => { if (c.openAtHost) h.Events.OnConnected(id, me); });
                Post(_w.now + _w.latency, () => { if (!_running) return; c.openAtClient = true; conns[0] = c; Events.OnConnected(0, new IPEndPoint(IPAddress.Loopback, port)); });
            });
        }

        public void Poll()
        {
            // living programs hear each other twice a second whatever their main thread does
            foreach (var c in new List<Conn>(conns.Values))
            {
                var other = _host ? c.client : c.host;
                if (Reach(other)) { if (_host) c.hostHeard = _w.now; else c.clientHeard = _w.now; }
                double heard = _host ? c.hostHeard : c.clientHeard;
                if (_w.now - heard > Timeout) Lose(c, "Timeout");
            }
            if (_waiting.Count > 0 && Reach(_waiting[0].to))
            {
                foreach (var m in _waiting) { double at = _lastReliable = Math.Max(_w.now + _w.latency, _lastReliable); m.to.Post(at, m.what); }
                _waiting.Clear();
            }
            else if (_waiting.Count > 0 && _host)
                for (int i = 0; i < _waiting.Count; i++) if (Reach(_waiting[i].to)) { double at = _lastReliable = Math.Max(_w.now + _w.latency, _lastReliable); _waiting[i].to.Post(at, _waiting[i].what); _waiting.RemoveAt(i--); }
            // events that a callback adds with a time of now are taken in the same poll, as the library does
            while (_running)
            {
                int best = -1;
                for (int i = 0; i < _inbox.Count; i++)
                    if (_inbox[i].at <= _w.now && (best < 0 || _inbox[i].at < _inbox[best].at || (_inbox[i].at == _inbox[best].at && _inbox[i].order < _inbox[best].order))) best = i;
                if (best < 0) break;
                var what = _inbox[best].what;
                _inbox.RemoveAt(best);
                what();
            }
        }

        private void Lose(Conn c, string reason)
        {
            if (_host) { conns.Remove(c.id); c.openAtHost = false; Post(_w.now, () => Events.OnDisconnected(c.id, reason, null, 0, 0)); }
            else { conns.Remove(0); c.openAtClient = false; Post(_w.now, () => Events.OnDisconnected(0, reason, null, 0, 0)); }
        }

        public void Stop()
        {
            if (!_running) return;
            foreach (var c in new List<Conn>(conns.Values)) Tell(c, null, 0);
            conns.Clear(); _inbox.Clear(); _running = false;
        }

        public void Die() { _dead = true; _running = false; }

        // the other side hears that this one has closed the connection
        private void Tell(Conn c, byte[] why, int length)
        {
            var other = _host ? c.client : c.host;
            if (_host) c.openAtHost = false; else c.openAtClient = false;
            if (!Reach(other)) return; // the other side finds out by its time limit
            other.Post(Math.Max(_w.now + _w.latency, _lastReliable), () =>
            {
                if (other._host) { if (!c.openAtHost) return; c.openAtHost = false; other.conns.Remove(c.id); other.Events.OnDisconnected(c.id, "RemoteConnectionClose", why, 0, length); }
                else { if (!c.openAtClient) return; c.openAtClient = false; other.conns.Remove(0); other.Events.OnDisconnected(0, "RemoteConnectionClose", why, 0, length); }
            });
        }

        public void Send(int peer, byte[] data, int length, bool reliable)
        {
            if (!_running || !conns.TryGetValue(peer, out var c)) return;
            var other = _host ? c.client : c.host;
            if (other.Dead) return;
            var copy = new byte[length]; Buffer.BlockCopy(data, 0, copy, 0, length);
            double at = _w.now + _w.latency;
            bool reach = Reach(other);
            if (reliable) { if (reach) at = _lastReliable = Math.Max(at, _lastReliable); }
            else if (!reach || _w.rng.NextDouble() < 0.02) return;
            Action arrive = () =>
            {
                if (other._host) { if (c.openAtHost) other.Events.OnData(c.id, copy, 0, copy.Length, reliable); }
                else if (c.openAtClient) other.Events.OnData(0, copy, 0, copy.Length, reliable);
            };
            if (reliable && (!reach || _waiting.Any(m => m.to == other))) _waiting.Add((other, arrive)); else other.Post(at, arrive);
        }

        public void Disconnect(int peer, byte[] reason, int length)
        {
            if (!conns.TryGetValue(peer, out var c)) return;
            conns.Remove(peer);
            var copy = new byte[length]; if (reason != null) Buffer.BlockCopy(reason, 0, copy, 0, length);
            Tell(c, copy, length);
            Post(_w.now, () => Events.OnDisconnected(peer, "DisconnectPeerCalled", null, 0, 0));
        }

        public void SendUnconnected(IPEndPoint to, byte[] data, int length) { }
        public void Broadcast(byte[] data, int length, int port) { }
        public int TransportRtt(int peer) => conns.ContainsKey(peer) ? (int)(2000 * _w.latency) : 0;
        public float SilentMs(int peer) => conns.TryGetValue(peer, out var c) ? (float)((_w.now - (_host ? c.hostHeard : c.clientHeard)) * 1000.0) : float.MaxValue;
    }
}
