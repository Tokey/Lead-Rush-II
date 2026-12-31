using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.AI;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// 12-22: a steel structure that lightning brings down: the tower crane of Deadsector, the quay crane of Saltworks, the water tower of
    /// the test range (LR2BigFall.Sites.cs has their shapes and places). Drawn by its own weight: <see cref="LR2LevoSim"/> works the fall
    /// out for three strengths of its weakest joint while the map loads, off the main thread; the number of the way in the BIG_FALL row says
    /// which one, so a replay shows the same.
    /// <para>In time: strike, 2 s of creaking and sparks, then rope after rope and joint after joint gives way. What the falling parts
    /// touch dies or breaks; the large ones are cover afterwards. Nothing of it moves or costs anything before (6 to 12 draw calls).</para>
    /// </summary>
    internal sealed partial class LR2BigFall : LR2BigThing
    {
        private const float Runs = 10f, LooksEvery = 0.1f;

        private enum Phase { Stands, Falls, Down }

        private sealed class Section
        {
            public Transform at;
            public Vector3 home;                 // its middle when it stands, in the frame of the structure
            public Mesh mesh;
        }

        /// <summary>Something solid on a section, closed while it stands and when it lies, not while it moves.</summary>
        private sealed class Solid
        {
            public int section;
            public Collider hard;
            public Vector3 centre, half;         // in the section's frame
            public bool cover, kills;
            public NavMeshObstacle floor;
        }

        private sealed class Line
        {
            public int a, b;                     // sections; -1: the part that stays
            public Vector3 pa, pb;               // in the frame of the structure as it stands
            public float off, thick, length;
            public Transform at;
        }

        private struct Cue { public float t; public int what, part; public Vector3 at; }
        private const int Snap = 0, LetGo = 1, Slam = 2, RoofGoes = 3, Lands = 4;

        private Site _site;
        private Vector3 _foot, _d;
        private Quaternion _frame;               // x along the fall, y up
        private Phase _phase = Phase.Stands;
        private readonly List<Section> _sections = new List<Section>();
        private readonly List<Solid> _solids = new List<Solid>();
        private readonly List<Line> _lines = new List<Line>();
        private LR2LevoSim[] _sims;
        private Task _work;
        private List<Cue>[] _cues;
        private Broken _roof;
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private readonly List<GameObject> _after = new List<GameObject>(), _coverOff = new List<GameObject>();
        private float _began, _seen, _nextHit, _nextLook, _downAt, _nextSparks;
        private int _way, _seed, _cue, _blasts;
        private bool _replay, _quiet, _freed;

        public override Vector3 Foot => _foot;
        public override Vector3 Top => W(_site.strike);
        protected override Vector3 TopNow => On(_site.struck, _site.strike);
        public override int Ways => 3;
        public override bool Stands => _phase == Phase.Stands;
        public override bool IsDown => _phase == Phase.Down;
        public override float AzimuthOf(int way) => _site.azimuth;
        public override float Seconds => _phase == Phase.Stands ? 0f : Time.time - _began;
        public override float[] Moments => _site.moments;
        /// <summary>The middle of the place where it lands (checks).</summary>
        internal Vector3 LandsRound => W((_site.dangerFrom + _site.dangerTo) * 0.5f);
        public override Vector3 CoverAt(int which)
        {
            Built(true);
            foreach (var s in _solids) if (s.cover && which-- <= 0) return s.hard.bounds.center;
            return _foot + _d * 10f;
        }

        /// <summary>From the frame of the structure to the world.</summary>
        private Vector3 W(Vector3 p) => _foot + _frame * p;

        // ------------------------------------------------------------------------------------------------ built

        public static LR2BigFall Build(Site site, Scene scene)
        {
            Transform parent = null, old = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (parent == null) parent = root.transform.Find("Environment");
                if (old != null) continue;
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == site.crane) { old = t; break; }
            }
            var mark = System.Diagnostics.Stopwatch.StartNew();
            var marks = new System.Text.StringBuilder();
            void Took(string what) { marks.Append(' ').Append(what).Append(' ').Append(mark.Elapsed.TotalMilliseconds.ToString("0")); mark.Restart(); }
            MeshRenderer was = null;
            if (old != null)
                foreach (var r in old.GetComponentsInChildren<MeshRenderer>(true)) if (was == null || r.sharedMaterials.Length > was.sharedMaterials.Length) was = r;
            if (parent == null || was == null || was.sharedMaterials.Length <= site.dark) return null;
            var from = was.sharedMaterials;
            Material M(int i) => CellWall.MovingVersionOf(from[Mathf.Min(i, from.Length - 1)]);
            // the order of the parts of every shape: paint, dark metal, concrete, white sheet, glass, one of its own
            var mats = new[] { M(site.paint), M(site.dark), M(site.concrete), M(site.white), M(site.glass), M(site.extra) };

            var go = new GameObject("BigFall") { layer = 0 };
            go.transform.SetParent(parent, false);
            var f = go.AddComponent<LR2BigFall>();
            f._site = site;
            f._foot = site.foot;
            f._d = Flat(site.azimuth);
            f._frame = Quaternion.LookRotation(Vector3.Cross(f._d, Vector3.up), Vector3.up);
            go.transform.SetPositionAndRotation(site.foot, f._frame);
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;
            if (site.replaces) foreach (var r in old.GetComponentsInChildren<Renderer>(true)) if (r.enabled) { f._hidden.Add(r); r.enabled = false; }
            f._sims = new LR2LevoSim[3];
            f._cues = new List<Cue>[3];
            for (int i = 0; i < 3; i++) f._sims[i] = site.plan(0.9 + 0.1 * i);
            f._mats = mats;
            Took("plans");
            site.coats?.Invoke(f);      // materials: only the main thread can make them
            // the shapes are numbers: worked out beside the loading, made into things a step a frame (whoever needs them early waits)
            var bodies = f._sims[0].Bodies;
            f._homes = new Vector3[bodies.Count];
            f._names = new string[bodies.Count];
            for (int i = 0; i < bodies.Count; i++) { f._homes[i] = new Vector3((float)bodies[i].x, (float)bodies[i].y, 0f); f._names[i] = bodies[i].name; }
            f._shaping = Task.Run(() => site.shapes(f));
            Took("coats");
            // the falls themselves are worked out beside the loading; whoever needs one early waits for it
            var sims = f._sims;
            f._work = Task.Run(() => { foreach (var s in sims) s.Run(Runs); });
            if (site.roof != null)
            {
                Transform env = parent;
                var lib = LR2FxLibrary.Instance;
                f._roof = f.MakeRoof(0, Drawn(env, site.roof), f.W(site.roofHole), site.azimuth, site.holeLong, site.holeWide, lib != null ? lib.wallCoreGrey : null);
            }
            Took("roof");
            // what the fall throws and sounds like: in frames of their own, after the shapes
            var grey = LR2FxLibrary.Instance != null && LR2FxLibrary.Instance.wallCoreGrey != null ? LR2FxLibrary.Instance.wallCoreGrey : mats[2];
            f._then.Enqueue(() => LR2Fallout.Prepare(go.transform, site.kind, null, grey, mats[0], mats[1]));
            f._then.Enqueue(() => LR2LevoSounds.Warm(site.kind == LR2Fallout.Kind.Water));
            f.MakeFires(0.6f);
            Took("fires");
            Debug.Log("[LR2] big fall build, ms:" + marks);
            if (site.grenades) GameEvents.Noise += f.Heard;
            return f;
        }

        private Material[] _mats;

        // ------------------------------------------------------------------------------------------------ made a step a frame

        private readonly Queue<Action> _todo = new Queue<Action>();      // filled off the main thread, emptied after that on it
        private readonly Queue<Action> _then = new Queue<Action>();     // run after those of the shapes
        private Task _shaping;
        private Vector3[] _homes;
        private string[] _names;
        private int _shaped;
        private bool _built;

        /// <summary>A few steps of the building, or all of it (<paramref name="all"/>: it is needed now).</summary>
        private void Built(bool all)
        {
            if (_built || _shaping == null) return;
            if (!_shaping.IsCompleted)
            {
                if (!all) return;
                _shaping.Wait();
            }
            if (_shaping.IsFaulted) Debug.LogWarning("[LR2] big fall: its shapes failed: " + _shaping.Exception);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double longest = 0;
            while (_todo.Count > 0 || _then.Count > 0)
            {
                double from = clock.Elapsed.TotalMilliseconds;
                var queue = _todo.Count > 0 ? _todo : _then;
                string what = queue == _then ? "throws and sounds " + _then.Count : "shape " + _todo.Count;
                queue.Dequeue()();
                if (clock.Elapsed.TotalMilliseconds - from > 25) Debug.Log(FormattableString.Invariant($"[LR2] big fall: step {what}: {clock.Elapsed.TotalMilliseconds - from:0} ms"));
                longest = Math.Max(longest, clock.Elapsed.TotalMilliseconds - from);
                if (!all && clock.Elapsed.TotalMilliseconds > 4) break;
            }
            _stepLongest = Math.Max(_stepLongest, longest);
            _stepFrames++;
            if (_todo.Count > 0 || _then.Count > 0) return;
            _built = true;
            Debug.Log(FormattableString.Invariant($"[LR2] big fall made in {_stepFrames} steps, longest {_stepLongest:0} ms"));
        }

        private double _stepLongest;
        private int _stepFrames;

        /// <summary>The replay of a match from before: what stood there then is seen again.</summary>
        private void OnEnable() { foreach (var r in _hidden) if (r != null) r.enabled = false; }
        private void OnDisable() { foreach (var r in _hidden) if (r != null) r.enabled = true; }

        private void OnDestroy()
        {
            if (_site != null && _site.grenades) GameEvents.Noise -= Heard;
            LR2Levolution.Stacks.Remove(this);
            foreach (var s in _sections) if (s.mesh != null) Destroy(s.mesh);
            // meshes of the drums and the hook blocks are made here too
            foreach (var s in _solids) if (s.hard is MeshCollider drum && drum != null && drum.sharedMesh != null) Destroy(drum.sharedMesh);
            foreach (var h in _hooks) if (h != null && h.TryGetComponent(out MeshFilter f) && f.sharedMesh != null) Destroy(f.sharedMesh);
            if (_stayMesh != null) Destroy(_stayMesh);
            if (_dentMesh != null) Destroy(_dentMesh);
            if (_roof == null) return;
            Drop(_roof.pieces);
            if (_roof.mesh != null) Destroy(_roof.mesh);
        }

        private Mesh _stayMesh;

        /// <summary>The part that stays where it is.</summary>
        internal void Stay(LR2SteelShape s) => _todo.Enqueue(() => _stayMesh = Drawn(gameObject, s, Vector3.zero));

        private Mesh Drawn(GameObject go, LR2SteelShape s, Vector3 origin)
        {
            var used = new List<int>();
            var mesh = s.ToMesh("LR2 " + _site.scene + " " + go.name, origin, used);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mats = new Material[used.Count];
            for (int i = 0; i < mats.Length; i++) mats[i] = _mats[used[i]];
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return mesh;
        }

        /// <summary>The next section, in the order of the bodies of the plan.</summary>
        internal void Part(LR2SteelShape s)
        {
            int k = _shaped++;
            _todo.Enqueue(() => MakePart(s, k));
        }

        private void MakePart(LR2SteelShape s, int k)
        {
            var home = _homes[k];
            var go = new GameObject("BigFall " + _names[k]);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = home;
            _sections.Add(new Section { at = go.transform, home = home, mesh = Drawn(go, s, home) });
        }

        /// <summary>A solid box on a section (-1: on what stays), in the frame of the structure as it stands, turned by <paramref name="turn"/> degrees.</summary>
        internal void Block(int section, Vector3 centre, Vector3 size, float turn, bool cover, bool kills) =>
            _todo.Enqueue(() => MakeBlock(section, centre, size, turn, cover, kills));

        private void MakeBlock(int section, Vector3 centre, Vector3 size, float turn, bool cover, bool kills)
        {
            Transform on = section < 0 ? transform : _sections[section].at;
            var go = new GameObject("BigFallSolid") { layer = 0 };
            go.transform.SetParent(on, false);
            go.transform.localPosition = section < 0 ? centre : centre - _sections[section].home;
            go.transform.localRotation = Quaternion.AngleAxis(turn, Vector3.forward);
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            _solids.Add(new Solid { section = section, hard = box, half = size * 0.5f, cover = cover, kills = kills });
        }

        /// <summary>A round one, along y.</summary>
        internal void Drum(int section, Vector3 centre, float radius, float high) => _todo.Enqueue(() => MakeDrum(section, centre, radius, high));

        private void MakeDrum(int section, Vector3 centre, float radius, float high)
        {
            var s = new LR2SteelShape(1);
            s.Tube(0, Vector3.down * high * 0.5f, Vector3.up * high, radius, radius, 14, 1, true);
            var mesh = s.ToMesh("LR2 drum", Vector3.zero, new List<int>());
            Physics.BakeMesh(mesh.GetEntityId(), true);
            var go = new GameObject("BigFallSolid") { layer = 0 };
            go.transform.SetParent(_sections[section].at, false);
            go.transform.localPosition = centre - _sections[section].home;
            var col = go.AddComponent<MeshCollider>();
            col.convex = true;
            col.sharedMesh = mesh;
            _solids.Add(new Solid { section = section, hard = col, half = new Vector3(radius, high * 0.5f, radius), cover = true, kills = true });
        }

        /// <summary>The container as it looks after the blow; swapped in when it lands.</summary>
        internal void Dented(int section, Vector3 centre, float length, float high, float wide)
        {
            var s = New();
            s.Container(Extra, Dark, centre, Vector3.forward, Vector3.up, length, high, wide, 0.24f);
            _todo.Enqueue(() => MakeDented(s, section));
        }

        private void MakeDented(LR2SteelShape s, int section)
        {
            _dentMesh = s.ToMesh("LR2 dented container", _sections[section].home, new List<int>());
            _dentOf = section;
            _wholeMats = _sections[section].at.GetComponent<MeshRenderer>().sharedMaterials;
        }

        private Mesh _dentMesh;
        private int _dentOf = -1;

        private void Dent(bool on)
        {
            if (_dentOf < 0) return;
            var s = _sections[_dentOf];
            var r = s.at.GetComponent<MeshRenderer>();
            s.at.GetComponent<MeshFilter>().sharedMesh = on ? _dentMesh : s.mesh;
            r.sharedMaterials = on ? new[] { _mats[Dark], _mats[Extra] } : _wholeMats;
        }

        private Material[] _wholeMats;

        internal void Rope(int a, Vector3 pa, int b, Vector3 pb, float off, float thick) => _todo.Enqueue(() => MakeRope(a, pa, b, pb, off, thick));

        private void MakeRope(int a, Vector3 pa, int b, Vector3 pb, float off, float thick)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(go.GetComponent<Collider>());
            go.name = "BigFall rope";
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = _mats[1];
            var l = new Line { a = a, b = b, pa = pa, pb = pb, off = off, thick = thick, length = Vector3.Distance(pa, pb), at = go.transform };
            _lines.Add(l);
            Lay(l, W(pa), W(pb));
        }

        private static void Lay(Line l, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float long_ = d.magnitude;
            if (long_ < 0.02f) { l.at.localScale = Vector3.zero; return; }
            l.at.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.95f * long_ ? Vector3.forward : Vector3.up));
            l.at.localScale = new Vector3(l.thick, l.thick, long_);
        }

        // ------------------------------------------------------------------------------------------------ watched

        private void Update()
        {
            if (!_built) { Built(false); return; }
            Work();
            if (_phase == Phase.Falls) { Run(Time.time - _began); return; }
            if (_phase == Phase.Down)
            {
                if (_replay) return;
                if (_coverNext < _solids.Count) { NextCover(); return; }
                if (_freed || Time.time - _downAt < 0.4f) return;
                _freed = true;
                Free();
                return;
            }
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            if (Playing) LogStands(_site.high);
        }

        /// <summary>Only where the feet are of concrete: three grenades right at the feet on the side of the fall burst them.</summary>
        private void Heard(NoiseEvent e)
        {
            if (_phase != Phase.Stands || NetWorld.Shows || e.type != NoiseType.Explosion || !Playing || !isActiveAndEnabled || TelemetryMatchReplayer.IsPlaying) return;
            Vector3 p = Quaternion.Inverse(_frame) * (e.position - _foot);
            if (p.y > 2.5f || p.x < -0.4f || p.x > 3.6f || Mathf.Abs(p.z) > 3.4f || ++_blasts < 3) return;
            Begin(1, (int)(Mathf.Abs(e.position.x * 131f) + Mathf.Abs(e.position.z * 977f)) & 0xFFFF, e.source, replay: false, lightning: false);
        }

        internal override bool Begin(int way, int seed, Combatant by, bool replay, bool lightning)
        {
            if (_phase != Phase.Stands || way < 0 || way >= 3) return false;
            Built(true);
            Cues(way);
            _phase = Phase.Falls;
            _way = way;
            _seed = seed;
            _by = by;
            _replay = replay;
            _began = Time.time;
            _seen = -1f;
            _cue = 0;
            _freed = false;
            _nextHit = 0f;
            _nextSparks = 0.15f;
            _torn = 0;
            if (!replay)
            {
                LogFall(way, seed, _site.high, (float)LR2LevoPlans.Creak, 1f, lightning);
                LR2Levolution.Last = FormattableString.Invariant($"{_site.scene} {_site.name}, way {way}, seed {seed}{(lightning ? ", by lightning" : "")}");
                Debug.Log("[LR2] Levolution: it goes: " + LR2Levolution.Last);
                float last = 0f;
                foreach (var c in _cues[way]) if (c.what == Lands) last = Mathf.Max(last, c.t);
                LR2LevoDanger.Set(W(_site.dangerFrom), W(_site.dangerTo), _site.dangerWide, Time.time + last + 1f);
                if (_ago <= 0f) GetReady(way);
            }
            if (lightning && _ago <= 0f)
            {
                s_hits.Clear();
                foreach (var c in _cues[way]) if (c.what == Lands) s_hits.Add(c.t);
                Bolt(seed, _site.letsGo, s_hits, LandsRound, _site.kind == LR2Fallout.Kind.Water && s_hits.Count > 0 ? s_hits[0] : 1e9f);
            }
            if (!_quiet) LR2LevoSounds.Groan(W(new Vector3(0f, _site.high * 0.4f, 0f)), 1f);
            return true;
        }

        internal override bool NetBegin(int way, int seed, Combatant by, bool lightning, float ago)
        {
            bool late = ago > Late;
            _quiet = late;
            _ago = late ? ago : 0f;
            try
            {
                if (!Begin(way, seed, by, replay: false, lightning: lightning)) return false;
                _began -= ago;
                if (late)
                {
                    Run(ago);
                    LR2LevoDanger.Clear();
                }
            }
            finally { _quiet = false; _ago = 0f; }
            return true;
        }

        private static readonly List<float> s_hits = new List<float>(4);
        private int _torn, _coverNext;

        protected override void WallsOf(int way, List<BoxCollider> to)
        {
            foreach (var wall in _site.walls)
            {
                var w = transform.parent.Find(wall.path);
                if (w != null && w.TryGetComponent(out BoxCollider box)) to.Add(box);
            }
        }

        /// <summary>What happens when, read from the finished track.</summary>
        private void Cues(int way)
        {
            if (!_work.IsCompleted)
            {
                float from = Time.realtimeSinceStartup;
                _work.Wait();
                Debug.Log(FormattableString.Invariant($"[LR2] Levolution: waited {(Time.realtimeSinceStartup - from) * 1000f:0} ms for the fall"));
            }
            if (_cues[way] != null) return;
            var sim = _sims[way];
            var list = new List<Cue>();
            foreach (var l in _lines) if (l.off < 100f) list.Add(new Cue { t = l.off, what = Snap, at = l.pa });
            list.Add(new Cue { t = _site.letsGo, what = LetGo, at = _site.weakAt });
            foreach (var e in sim.Boxes) if (e.brokenAt >= 0) list.Add(new Cue { t = (float)e.brokenAt, what = RoofGoes, at = _site.roofHole });
            foreach (var b in _site.blows)
            {
                float t = LandsAt(sim, b.body, b.above);
                if (t < 0f) continue;
                sim.At(b.body, t, out float x, out float y, out float a);
                Vector3 at = b.at.x > 0f ? b.at : new Vector3(x, 0f, 0f);
                list.Add(new Cue { t = t, what = b.power > 0f ? Lands : Slam, part = Array.IndexOf(_site.blows, b), at = at });
            }
            list.Sort((p, q) => p.t.CompareTo(q.t));
            _cues[way] = list;
        }

        /// <summary>When a point of this body first is lower than so much above the ground, after it let go; -1 never.</summary>
        internal static float LandsAt(LR2LevoSim sim, int body, float above)
        {
            var b = sim.Bodies[body];
            for (int f = (int)(LR2LevoPlans.Creak * LR2LevoSim.Rate); f <= sim.Frames; f++)
            {
                float t = f / (float)LR2LevoSim.Rate;
                sim.At(body, t, out _, out float y, out float a);
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                for (int i = 0; i < b.px.Count; i++) if (y + s * (float)b.px[i] + c * (float)b.py[i] < above) return t;
            }
            return -1f;
        }

        // ------------------------------------------------------------------------------------------------ the fall

        private float Lean(float t) => Of(_seed, 3, -1f, 1f) * _site.lean * Mathf.SmoothStep(0f, 1f, (t - (float)LR2LevoPlans.Creak - 0.5f) / 3f);

        private void Pose(float t)
        {
            var sim = _sims[_way];
            // it stands and trembles while it creaks
            float creak = (float)LR2LevoPlans.Creak, shake = t < creak ? 0.05f * (t / creak) * Mathf.Sin(t * 47f) : 0f;
            // out of the plane of the fall, the same turn for all of it, round the line on the ground: no joint opens by it
            Quaternion roll = Quaternion.AngleAxis(Lean(t) + shake, Vector3.right);
            for (int k = 0; k < _sections.Count; k++)
            {
                sim.At(k, t, out float x, out float y, out float a);
                var s = _sections[k];
                float turn = (a - (float)Start(sim, k)) * Mathf.Rad2Deg;
                Quaternion own = Quaternion.identity;
                Vector3 p = new Vector3(x, y, 0f);
                bool alone = _site.swings == k;
                if (alone)
                {
                    // on the rope it hangs still; free, one end drops first, and it lies flat after the blow
                    float fall = Mathf.Clamp01((t - creak) / 1.3f), flat = Mathf.Clamp01((t - 3.5f) / 0.22f);
                    own = Quaternion.AngleAxis((fall * 7f * (1f - flat) + Mathf.Sin(flat * Mathf.PI) * 1.2f) * (Of(_seed, 5, 0f, 1f) < 0.5f ? -1f : 1f), Vector3.right)
                        * Quaternion.AngleAxis(Of(_seed, 6, -7f, 7f) * Mathf.SmoothStep(0f, 1f, fall), Vector3.up);
                }
                s.at.localPosition = alone ? p : roll * p;
                s.at.localRotation = (alone ? own : roll) * Quaternion.AngleAxis(turn, Vector3.forward);
            }
            foreach (var l in _lines) Hang(l, t);
        }

        private static double Start(LR2LevoSim sim, int k) { sim.At(k, 0f, out _, out _, out float a); return a; }

        private Vector3 On(int section, Vector3 p) => section < 0 || section >= _sections.Count ? W(p) : _sections[section].at.TransformPoint(p - _sections[section].home);

        private void Hang(Line l, float t)
        {
            Vector3 a = On(l.a, l.pa);
            if (t < l.off) { Lay(l, a, On(l.b, l.pb)); return; }
            // parted: it whips back and hangs from where it is still fast, swinging out
            float k = t - l.off, swing = Mathf.Exp(-k / 2.2f) * Mathf.Cos(k * 2.6f);
            Vector3 way = (On(l.b, l.pb) - a).normalized;
            Vector3 dir = Vector3.Slerp(Vector3.down, way, Mathf.Max(0f, swing) * 0.9f);
            if (swing < 0f) dir = (Vector3.down - new Vector3(way.x, 0f, way.z) * (0.4f * -swing)).normalized;
            float most = dir.y < -0.05f ? Mathf.Max(0f, (a.y - _foot.y - 0.05f) / -dir.y) : l.length;
            Lay(l, a, a + dir * Mathf.Min(l.length * 0.93f, most));
        }

        private void Run(float t)
        {
            bool first = _seen < 0f;
            _seen = t;
            if (first) foreach (var s in _solids) if (s.section >= 0 && t >= (float)LR2LevoPlans.Creak) s.hard.enabled = false;
            if (t >= (float)LR2LevoPlans.Creak) foreach (var s in _solids) if (s.section >= 0 && s.hard.enabled) s.hard.enabled = false;
            Pose(Mathf.Min(t, Runs));
            FollowTop(t);
            var cues = _cues[_way];
            while (_cue < cues.Count && t >= cues[_cue].t) Happens(cues[_cue++], t);
            if (!_replay && t >= _nextHit && t > (float)LR2LevoPlans.Creak) { _nextHit = t + 1f / 30f; Crush(t); }
            if (!_quiet && t < _site.letsGo && t >= _nextSparks)
            {
                // the joint that carries too much: flakes, single sparks, a knock
                _nextSparks = t + Of(_seed, 40 + (int)(t * 10f), 0.25f, 0.5f);
                Sparks(W(_site.weakAt), 0.7f);
            }
            if (t >= _site.over) Finish();
        }

        private static void Sparks(Vector3 at, float size)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.packSparks != null) PackFx.Spawn(lib.packSparks, at, Quaternion.LookRotation(Vector3.down + Vector3.forward * 0.2f), size, 2f);
        }

        private void Happens(in Cue c, float t)
        {
            long from = LR2LevoClock.Begin;
            bool now = !_quiet;
            switch (c.what)
            {
                case Snap:
                    if (!now) break;
                    LR2LevoSounds.Snap(W(c.at), 1f);
                    Sparks(W(c.at), 1.2f);
                    break;
                case LetGo:
                    if (!now) break;
                    LR2LevoSounds.Groan(W(c.at), 1.12f);
                    Sparks(W(c.at), 1.6f);
                    Rumble(W(c.at), 0.12f, 40f);
                    if (_site.kind == LR2Fallout.Kind.Water)
                    {
                        // the two feet burst
                        LR2LevoSounds.Crash(W(c.at), 0.6f, 1.3f);
                        LR2Fallout.Smoulder(W(c.at), new Color(0.6f, 0.58f, 0.55f), 0.45f, 10);
                    }
                    break;
                case RoofGoes:
                    if (_roof == null) break;
                    BreakRoof(_roof, _d, _seed, _quiet);
                    RoofDust(_roof, _d, _site.kind, _seed, _quiet ? Mathf.Max(0f, t - c.t) : 0f, !_replay);
                    if (!_replay && !_quiet) foreach (var wall in _site.walls)
                    {
                        var w = transform.parent.Find(wall.path);
                        if (w != null && w.TryGetComponent(out BoxCollider box)) HitWall(box, FaceOf(w, W(wall.at), _foot), wall.power);
                    }
                    if (now) LR2LevoSounds.Crash(W(c.at), 0.9f, 0.92f);
                    break;
                case Slam:
                    if (!now) break;
                    LR2LevoSounds.Crash(On(_site.blows[c.part].body, _sections[_site.blows[c.part].body].home), 0.75f, 1.12f);
                    Sparks(On(_site.blows[c.part].body, _sections[_site.blows[c.part].body].home), 2f);
                    Rumble(W(c.at), 0.15f, 45f);
                    break;
                case Lands:
                {
                    var b = _site.blows[c.part];
                    Vector3 at = W(c.at);
                    at.y = GroundAt(at, 2.7f);
                    if (b.body == _dentOf) Dent(true);
                    Torn(_torn, at, _frame * (_torn == 0 ? Vector3.forward : Vector3.back), Mathf.Abs(b.along.z) + b.wide + 0.9f, c.t, _seed);
                    _torn++;
                    LR2Fallout.Drop(new LR2Fallout.Blow { at = at, along = _frame * b.along, push = _d, kind = _site.kind, power = b.power, wide = b.wide, seed = _seed * 4 + c.part }, _quiet ? Mathf.Max(0f, t - c.t) : 0f, !_replay, _by);
                    if (now)
                    {
                        LR2LevoSounds.Crash(at + Vector3.up * 0.5f, Mathf.Lerp(0.7f, 1f, b.power), Mathf.Lerp(1.1f, 0.9f, b.power));
                        if (_site.kind == LR2Fallout.Kind.Water && b.power > 0.8f) LR2LevoSounds.Splash(at + Vector3.up);
                        Sparks(at + Vector3.up * 0.4f, 1.6f);
                        Rumble(at, 0.35f * b.power, 50f);
                    }
                    if (!_replay && !_quiet)
                    {
                        GameEvents.RaiseNoise(_by, at + Vector3.up * 0.4f, 60f, NoiseType.Explosion, "collapse");
                        Under(b.body);
                    }
                    break;
                }
            }
            LR2LevoClock.Took(s_whats[c.what], from);
        }

        private static readonly string[] s_whats = { "a rope parts", "it lets go", "a part slams down", "the roof goes", "a large part lands" };

        private void Finish()
        {
            long clock = LR2LevoClock.Begin;
            _phase = Phase.Down;
            _downAt = Time.time;
            Pose(Runs);
            foreach (var s in _solids)
            {
                s.hard.enabled = true;
                if (s.section < 0 || _replay) continue;
                Bounds b = Box(s);
                // a bot goes round whatever is lower than his head
                if (b.min.y < _foot.y + 1.9f)
                {
                    s.floor = s.hard.gameObject.AddComponent<NavMeshObstacle>();
                    s.floor.shape = NavMeshObstacleShape.Box;
                    s.floor.size = s.half * 2f;
                    s.floor.carving = true;
                    s.floor.carveOnlyStationary = false;
                }
            }
            Physics.SyncTransforms();
            _coverNext = 0;
            Vector3 from = W(_site.dangerFrom), to = W(_site.dangerTo);
            LR2RainImpacts.Invalidate(new Bounds((from + to) * 0.5f, new Vector3(Mathf.Abs(to.x - from.x) + 6f, 12f, Mathf.Abs(to.z - from.z) + 6f)));
            LR2LevoClock.Took("the wreck lies: solid", clock);
            clock = LR2LevoClock.Begin;
            if (!_quiet) LR2LingerSmoke.Fallen(W(_site.smokeFrom), W(_site.smokeTo), 2f, new Color(0.60f, 0.57f, 0.53f, 0.85f));
            LR2LevoClock.Took("the wreck lies: smoke", clock);
            if (_replay) return;
            Free();
            Debug.Log(FormattableString.Invariant($"[LR2] Levolution: {_site.name} is down, cover at {CoverAt(0)}, {LR2Fallout.Describe()}"));
        }

        /// <summary>The places to hide behind it, one part in a frame.</summary>
        private void NextCover()
        {
            while (_coverNext < _solids.Count)
            {
                var s = _solids[_coverNext++];
                if (!s.cover || s.section < 0) continue;
                long from = LR2LevoClock.Begin;
                AsCover(s);
                LR2LevoClock.Took("places to hide", from);
                return;
            }
        }

        private static Bounds Box(Solid s)
        {
            var t = s.hard.transform;
            var b = new Bounds(t.position, Vector3.zero);
            for (int i = 0; i < 8; i++) b.Encapsulate(t.TransformPoint(new Vector3((i & 1) == 0 ? -s.half.x : s.half.x, (i & 2) == 0 ? -s.half.y : s.half.y, (i & 4) == 0 ? -s.half.z : s.half.z)));
            return b;
        }

        private void AsCover(Solid s)
        {
            Bounds b = Box(s);
            if (b.min.y > _foot.y + 1f) return;
            for (int i = CoverPoint.All.Count - 1; i >= 0; i--)
            {
                var cp = CoverPoint.All[i];
                if (cp == null || !Inside(s, cp.transform.position + Vector3.up * 0.5f, 0.5f)) continue;
                _coverOff.Add(cp.gameObject);
                cp.gameObject.SetActive(false);
            }
            // beside each flat side, two places
            var t = s.hard.transform;
            for (int q = 0; q < 3; q++)
                for (int e = -1; e <= 1; e += 2)
                {
                    Vector3 n = Vector3.zero;
                    n[q] = e;
                    Vector3 way = t.TransformDirection(n);
                    if (Mathf.Abs(way.y) > 0.35f) continue;
                    way.y = 0f;
                    way.Normalize();
                    Vector3 side = Vector3.Cross(Vector3.up, way);
                    float wide = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(side.x), 0f, Mathf.Abs(side.z)))) * 0.6f;
                    for (int u = -1; u <= 1; u += 2)
                    {
                        Vector3 at = t.position + way * (s.half[q] + 0.55f) + side * (u * Mathf.Max(0.2f, wide - 0.4f));
                        at.y = _foot.y;
                        var c = Cover(at, way);
                        if (c != null) _after.Add(c);
                    }
                }
        }

        private static bool Inside(Solid s, Vector3 p, float margin)
        {
            Vector3 l = s.hard.transform.InverseTransformPoint(p);
            return Mathf.Abs(l.x) < s.half.x + margin && Mathf.Abs(l.y) < s.half.y + margin && Mathf.Abs(l.z) < s.half.z + margin;
        }

        // ------------------------------------------------------------------------------------------------ what it hits (never in a replay)

        private Vector3[] _was;

        /// <summary>Whoever is inside a large part that moves is dead.</summary>
        private void Crush(float t)
        {
            _was ??= new Vector3[_solids.Count];
            for (int q = 0; q < _solids.Count; q++)
            {
                var s = _solids[q];
                if (!s.kills || s.section < 0) continue;
                Vector3 at = s.hard.transform.position;
                float speed = _was[q] == default ? 0f : (at - _was[q]).magnitude * 30f;
                _was[q] = at;
                if (speed < 1.5f || at.y - s.half.magnitude > _foot.y + 2.2f) continue;
                for (int i = Combatant.All.Count - 1; i >= 0; i--)
                {
                    var c = Combatant.All[i];
                    if (c == null || !c.IsAlive) continue;
                    Vector3 p = c.Position;
                    float high = Mathf.Max(0.3f, c.HeadPosition.y - p.y);
                    if (Inside(s, p + Vector3.up * 0.15f, 0.12f) || Inside(s, p + Vector3.up * high * 0.55f, 0.12f) || Inside(s, p + Vector3.up * high, 0.08f)) Kill(c, _d);
                }
            }
        }

        /// <summary>Where this part comes down: props break, walls take the blow, and who is right under it dies.</summary>
        private void Under(int section)
        {
            foreach (var s in _solids)
            {
                if (s.section != section || !s.kills) continue;
                var t = s.hard.transform;
                int n = Physics.OverlapBoxNonAlloc(t.position + Vector3.down * 0.3f, s.half + Vector3.one * 0.05f, s_under, t.rotation, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                BreakUnder(n, t.position, _d, _site.wallPower, null);
                for (int i = Combatant.All.Count - 1; i >= 0; i--)
                {
                    var c = Combatant.All[i];
                    if (c != null && c.IsAlive && (Inside(s, c.Position + Vector3.up * 0.3f, 0.12f) || Inside(s, c.Position + Vector3.up * 0.9f, 0.12f))) Kill(c, _d);
                }
            }
        }

        /// <summary>Nobody stays inside a part that lies: to the nearest free floor beside it.</summary>
        private void Free()
        {
            if (NetWorld.Shows) return;       // where a soldier stands is the server's word
            for (int i = Combatant.All.Count - 1; i >= 0; i--)
            {
                var c = Combatant.All[i];
                if (c == null || !c.IsAlive || !c.TryGetComponent(out SoldierController who)) continue;
                foreach (var s in _solids)
                {
                    if (!s.cover || s.section < 0 || !Inside(s, c.Position + Vector3.up * 0.6f, 0.2f)) continue;
                    for (int k = 0; k < 24; k++)
                    {
                        Vector3 want = c.Position + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * (1.2f + 0.9f * (k >> 3));
                        if (!NavMesh.SamplePosition(want, out var hit, 0.6f, NavMesh.AllAreas) || Inside(s, hit.position + Vector3.up * 0.6f, 0.4f)) continue;
                        who.Teleport(hit.position + Vector3.up * 0.03f, who.Yaw);
                        Debug.Log($"[LR2] Levolution: {c.name} stood in the wreck and was put beside it");
                        break;
                    }
                    break;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ a replay goes to a moment

        internal override void ReplaySet(string extra, float since)
        {
            Whole();
            if (extra == null || !Read(extra, out int way, out int seed)) return;
            _quiet = true;
            try
            {
                if (!Begin(way, seed, null, replay: true, lightning: ByLightning(extra))) return;
                _began = Time.time - since;
                Run(since);
            }
            finally { _quiet = false; }
        }

        private void Whole()
        {
            if (_phase == Phase.Stands) return;
            _phase = Phase.Stands;
            Calm();
            foreach (var s in _sections) { s.at.localPosition = s.home; s.at.localRotation = Quaternion.identity; }
            foreach (var l in _lines) Lay(l, W(l.pa), W(l.pb));
            Dent(false);
            foreach (var s in _solids) { s.hard.enabled = true; if (s.floor != null) Destroy(s.floor); }
            WholeRoof(_roof);
            foreach (var go in _after) if (go != null) Destroy(go);
            _after.Clear();
            foreach (var go in _coverOff) if (go != null) go.SetActive(true);
            _coverOff.Clear();
            LR2Fallout.Clear();
        }
    }
}
