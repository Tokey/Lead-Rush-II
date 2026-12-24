using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using LR2.Core;
using LR2.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World.Detail
{
    /// <summary>
    /// 12-23 (user: "All the 3d models in the build, needs much more 3d detail", "Try to make them as detailed as possible without
    /// significant overhead", "Do proper LOD or its modern alternative"): draws the detail of a map while it loads. The families
    /// (<see cref="DetailRegistry"/>) make the triangles on worker threads; here they become meshes, each with four or five levels in one
    /// buffer (Unity's Mesh LOD), and are put on the things of the map. Scene files, colliders, names, paths and the ways of the bots stay
    /// as they are: detail lies in a root of its own or is the last child of a breakable thing.
    ///
    /// Live play only. <c>-lr2Detail</c> in scripted runs, <c>-lr2NoDetail</c> off, <c>-lr2DetailLodGroup</c> levels by LODGroup instead of
    /// Mesh LOD, <c>-lr2DetailLevel n</c> one level everywhere, <c>-lr2DetailStress n</c> n more triangles before the eye for measurements,
    /// <c>-lr2DetailOnly a,b</c> only these families, <c>-lr2DetailDump</c> writes the hosts of the map as the offline tools read them.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed partial class LR2Detail : MonoBehaviour
    {
        /// <summary>Goes up when the look of the detail changes: it is written in the match log.</summary>
        public const int Version = 1;
        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoDetail") && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Detail"));
        /// <summary>The version that is drawn on this map, 0 for none.</summary>
        public static int InForce => Enabled && Instance != null && Instance._state == State.Shown ? Version : 0;
        /// <summary>Everything is made, or there is nothing to make.</summary>
        public static bool Ready => Instance == null || Instance._state == State.Shown || Instance._state == State.Failed;
        public static LR2Detail Instance { get; private set; }
        /// <summary>What was made: triangles per level, renderers, draws, casters, memory and time, for each family.</summary>
        public static string Last { get; private set; } = "";

        private enum State { Waiting, Drawing, Sending, Shown, Failed }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_enabled = null;
            Instance = null;
            Last = "";
            s_hidden = false;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled || scene.name != "LR2_Saltworks" && scene.name != "LR2_Foundry" && scene.name != "LR2_Deadsector" && scene.name != "LR2_TestRange") return;
            var go = new GameObject("[LR2 Detail]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2Detail>();
        }

        // ------------------------------------------------------------------------------------------------ hidden

        private static bool s_hidden;
        /// <summary>Takes all detail away and gives the old look back, at once and in both directions (<c>-lr2CompareAB detail</c>).</summary>
        public static bool Hidden
        {
            get => s_hidden;
            set
            {
                if (s_hidden == value) return;
                s_hidden = value;
                if (Instance != null && Instance._state == State.Shown) Instance.Look();
            }
        }

        private int _level = -1;
        /// <summary>One level for all detail, or -1: by distance.</summary>
        public static int ForcedLevel
        {
            get => Instance != null ? Instance._level : -1;
            set { if (Instance != null) { Instance._level = value; foreach (var v in Instance._views) if (v.renderer != null && v.mesh.Only < 0) v.renderer.forceMeshLod = (short)value; } }
        }

        /// <summary>One renderer of the detail.</summary>
        private sealed class View
        {
            public MeshRenderer renderer;
            public DetailMesh mesh;
            /// <summary>The thing it is a child of, or null for a cell.</summary>
            public DetailHost host;
            public bool dropped;
        }

        /// <summary>A renderer of the map that only casts the shadow while its detail is seen.</summary>
        private struct Old { public Renderer renderer; public ShadowCastingMode mode; public bool back, off; }

        private State _state;
        private readonly List<View> _views = new List<View>();
        private readonly Dictionary<int, List<Old>> _old = new Dictionary<int, List<Old>>();
        private readonly List<Mesh> _made = new List<Mesh>();

        private void Look()
        {
            foreach (var v in _views) if (v.renderer != null) v.renderer.enabled = !s_hidden && !v.dropped;
            foreach (var l in _old.Values)
                foreach (var o in l)
                {
                    if (o.renderer == null || o.back) continue;
                    // neither seen nor a caster; the mode Off would still draw it, over the new model
                    if (o.off) o.renderer.forceRenderingOff = !s_hidden;
                    else o.renderer.shadowCastingMode = s_hidden ? o.mode : ShadowCastingMode.ShadowsOnly;
                }
            if (_stress != null) _stress.SetActive(!s_hidden);
        }

        // ------------------------------------------------------------------------------------------------ run

        private DetailMap _map;
        private List<IDetailFamily> _families;
        private List<DetailSource> _sources;
        private List<DetailRegistry.Drawing> _plan;
        private readonly Queue<DetailMesh> _ready = new Queue<DetailMesh>();
        private readonly object _lock = new object();
        private volatile bool _stop;
        private volatile bool _drawn;
        private volatile string _fault;
        private readonly List<string> _faults = new List<string>();
        private readonly Dictionary<string, Count> _counts = new Dictionary<string, Count>();
        private double _workMs, _collectMs, _sendMs, _sendWorst;
        private float _began;
        private int _toMake, _threads;
        private bool _groups;

        private sealed class Count
        {
            public int hosts, drawings, pieces, renderers, casters, draws;
            public double ms, megabytes;
            public readonly long[] triangles = new long[5];
        }

        private void Awake()
        {
            Instance = this;
            _groups = LR2RunFlags.HasFlag("-lr2DetailLodGroup");
            _level = (int)LR2RunFlags.Number("-lr2DetailLevel", -1f);
            Last = "";
        }

        /// <summary>Before the first Update of anything else: after this the rain swaps the materials of the map for copies.</summary>
        private void Start()
        {
            _began = Time.realtimeSinceStartup;
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                _sources = Collect(gameObject.scene);
                NoteMaterials(gameObject.scene);
                _families = new List<IDetailFamily>(DetailRegistry.All);
                string only = LR2RunFlags.Text("-lr2DetailOnly", null);
                if (!string.IsNullOrEmpty(only)) { var ids = only.ToLowerInvariant().Split(','); _families.RemoveAll(f => Array.IndexOf(ids, f.Id) < 0); }
                _collectMs = clock.Elapsed.TotalMilliseconds;
                if (LR2RunFlags.HasFlag("-lr2DetailDump")) Dump(gameObject.scene.name);
                MakeStress();
            }
            catch (Exception e) { Debug.LogWarning("[LR2] Detail: the map could not be read: " + e); _state = State.Failed; return; }
            if (_sources.Count == 0) { Debug.Log("[LR2] Detail: nothing to draw on"); _state = State.Failed; return; }
            _state = State.Drawing;
            string map = gameObject.scene.name.Replace("LR2_", "");
            var first = new Thread(() => Work(map)) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "LR2 detail" };
            first.Start();
        }

        /// <summary>The work of the other threads: the map, the drawings, the meshes.</summary>
        private void Work(string name)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                _map = DetailMap.Make(name, _sources);
                var plan = new List<DetailRegistry.Drawing>();
                foreach (var f in _families)
                {
                    // a family that fails leaves the others alone
                    try { plan.AddRange(DetailRegistry.Plan(_map, new[] { f })); }
                    catch (Exception e) { Fault(f.Id + ": " + e); }
                }
                _threads = Mathf.Clamp(Environment.ProcessorCount / 4, 2, 4);
                Each(plan.Count, i =>
                {
                    var d = plan[i];
                    long from = System.Diagnostics.Stopwatch.GetTimestamp();
                    try { DetailRegistry.Draw(d, _map); }
                    catch (Exception e) { d.Pieces = new List<DetailSink.Piece>(); Fault(d.Family.Id + " on " + d.Host.Path + ": " + e); }
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    lock (_lock)
                    {
                        var c = CountOf(d.Family.Id);
                        c.ms += ms; c.drawings++; c.hosts += d.Shown.Count; c.pieces += d.Pieces.Count;
                        foreach (var p in d.Pieces) for (int l = 0; l < 5; l++) c.triangles[l] += (long)p.Triangles(l) * d.Shown.Count;
                    }
                });
                if (_stop) return;
                var groups = DetailPack.Groups(plan);
                _toMake = groups.Count;
                Each(groups.Count, i =>
                {
                    var m = DetailPack.Make(groups[i]);
                    groups[i] = null;
                    lock (_lock) _ready.Enqueue(m);
                });
                foreach (var d in plan)
                {
                    d.Empty = d.Pieces.Count == 0;
                    d.Low = new Vector3(1e9f, 1e9f, 1e9f); d.High = -d.Low;
                    foreach (var p in d.Pieces) { d.Low = Vector3.Min(d.Low, p.Min); d.High = Vector3.Max(d.High, p.Max); }
                    d.Pieces = null;
                }
                _plan = plan;
                _workMs = clock.Elapsed.TotalMilliseconds;
                _drawn = true;
            }
            catch (Exception e) { _fault = e.ToString(); }
        }

        /// <summary>Does this for 0 to n - 1 on a few threads; back when all is done. An exception in one ends it all.</summary>
        private void Each(int n, Action<int> one)
        {
            int next = -1;
            Exception fault = null;
            void Run()
            {
                try { for (int i = Interlocked.Increment(ref next); i < n && !_stop && fault == null; i = Interlocked.Increment(ref next)) one(i); }
                catch (Exception e) { fault = e; }
            }
            var more = new Thread[Math.Min(_threads, n) > 1 ? Math.Min(_threads, n) - 1 : 0];
            for (int i = 0; i < more.Length; i++) { more[i] = new Thread(Run) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "LR2 detail " + i }; more[i].Start(); }
            Run();
            foreach (var t in more) t.Join();
            if (fault != null) throw new Exception("a worker of the detail failed", fault);
        }

        private void Fault(string text) { lock (_lock) _faults.Add(text); }
        private Count CountOf(string family) { if (!_counts.TryGetValue(family, out var c)) _counts[family] = c = new Count(); return c; }

        private void Update()
        {
            switch (_state)
            {
                case State.Drawing:
                case State.Sending:
                    if (_fault != null) { Debug.LogWarning("[LR2] Detail failed, the map keeps its old look: " + _fault); _state = State.Failed; return; }
                    Send();
                    break;
                case State.Shown:
                    Watch();
                    break;
            }
        }

        private void LateUpdate()
        {
            if (_state == State.Shown) { Holds(); Loose(); }
            if (_stress != null) FollowEye();
        }

        /// <summary>Meshes go to the graphics card a few at a time: while the loading picture covers the screen up to 8 ms in a frame, else 2.</summary>
        private void Send()
        {
            double budget = LR2LoadingIntro.IsCoveringScreen || LR2RunFlags.IsAutomatedRun ? 8.0 : 2.0;
            long mark = LR2HitchLog.Begin;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalMilliseconds < budget)
            {
                DetailMesh m;
                lock (_lock) m = _ready.Count > 0 ? _ready.Dequeue() : null;
                if (m == null)
                {
                    if (!_drawn) break;
                    lock (_lock) if (_ready.Count > 0) continue;
                    Finish();
                    break;
                }
                _state = State.Sending;
                try { Put(m); }
                catch (Exception e) { Fault("mesh " + m.Name + ": " + e); }
            }
            double ms = clock.Elapsed.TotalMilliseconds;
            _sendMs += ms;
            _sendWorst = Math.Max(_sendWorst, ms);
            LR2HitchLog.Took("detail to the graphics card", mark);
        }

        /// <summary>Where detail was drawn, for the picture run.</summary>
        internal struct Spot { public string family; public DetailHost host; public Vector3 low, high; }
        internal readonly List<Spot> Spots = new List<Spot>();

        private void Finish()
        {
            // the old look goes only where the new one is really there
            foreach (var d in _plan)
                if (!d.Empty && d.Family.Replaces(d.Host) && DetailRegistry.MayReplace(d.Host)) foreach (var h in d.Shown) ToShadow(h, d.Family.OwnShadow);
            HideFloatingBackdrop();
            Spots.Clear();
            foreach (var d in _plan)
                if (!d.Empty) foreach (var h in d.Shown) Spots.Add(new Spot { family = d.Family.Id, host = h, low = d.Low, high = d.High });
            _plan = null;
            foreach (var v in _views)
                if (v.host != null && v.host.Source is Transform t && t != null && t.TryGetComponent(out DestructibleProp prop)) prop.RefreshRenderers();
            StartHolds();
            _state = State.Shown;
            Look();
            if (_level >= 0) ForcedLevel = _level;
            Report();
            foreach (var f in _faults) Debug.LogWarning("[LR2] Detail: " + f);
        }

        private void ToShadow(DetailHost h, bool off)
        {
            if (_old.ContainsKey(h.Id) || !_drawnBy.TryGetValue(h.Id, out var renderers)) return;
            var l = new List<Old>();
            foreach (var r in renderers) if (r != null) l.Add(new Old { renderer = r, mode = r.shadowCastingMode, off = off });
            _old[h.Id] = l;
        }

        private void Report()
        {
            var text = new StringBuilder();
            long[] all = new long[5];
            int renderers = 0, casters = 0, draws = 0, cells = 0;
            double mb = 0;
            foreach (var v in _views)
            {
                renderers++;
                draws += v.mesh.Subs.Length;
                if (v.mesh.Shadow) casters++;
                if (v.host == null) cells++;
            }
            foreach (float b in _bytes) mb += b / 1048576.0;
            foreach (var kv in _counts)
            {
                if (kv.Value.drawings == 0) continue;
                var c = kv.Value;
                text.Append(FormattableString.Invariant($"\n  {kv.Key}: {c.hosts} things, {c.pieces} pieces, triangles {string.Join(" / ", c.triangles)}, own renderers {c.renderers} with {c.draws} draws, casters {c.casters}, {c.megabytes:0.0} MB, {c.ms:0} ms"));
                for (int l = 0; l < 5; l++) all[l] += c.triangles[l];
            }
            Last = FormattableString.Invariant($"{gameObject.scene.name}: triangles {string.Join(" / ", all)}, {renderers} renderers ({cells} cells), {draws} draws, {casters} casters, {_old.Count} things only cast their shadow, {mb:0.0} MB; read {_collectMs:0} ms, made {_workMs:0} ms on {_threads} threads, sent {_sendMs:0} ms (longest in one frame {_sendWorst:0.0}), there after {Time.realtimeSinceStartup - _began:0.0} s; {(_groups ? "LODGroup" : "Mesh LOD")}, {_holds.Out} pieces gone from the start");
            Debug.Log("[LR2] Detail: " + Last + text);
        }

        private void OnDestroy()
        {
            _stop = true;
            EndHolds();
            foreach (var m in _made) if (m != null) Destroy(m);
            if (Instance == this) Instance = null;
        }
    }
}
