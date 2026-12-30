using System;
using System.Collections.Generic;
using System.Globalization;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.City
{
    /// <summary>
    /// Lane D: the four events of the city. D: the display walls fall off the corner blocks (20 % of the match). C: the road breaks into the station
    /// (35 %). A: the tower comes down (50 to 60 %, <see cref="LR2CityTower"/>, driven by <see cref="LR2LevoStrike"/>). B: the jib of
    /// the crane falls and is a way to the roof of the diner (75 %). Whoever runs the match draws moments and seeds once; an event is a number, a
    /// seed and a beginning, everything else follows from the seconds since then: that is what the log rows (CITY_EVENT) and the network
    /// entry hold, and a replay can go to any moment.
    /// <para>In automated runs only with <c>-lr2Levolution</c> and <c>-lr2CityAt D=8,C=20,B=70</c> (seconds of the match; the tower: <c>-lr2LevoAt</c>).
    /// Without events the tower leans and burns all the same.</para>
    /// </summary>
    public static class LR2CityEvents
    {
        /// <summary>Trial and bake: only a place with the materials in it. The pieces are made while the map starts (<see cref="CityEventHost"/>).</summary>
        public static void Build(CityContext c)
        {
            var go = new GameObject("Events");
            go.transform.SetParent(c.Gameplay, false);
            var h = go.AddComponent<CityEventHost>();
            h.mesh = new Material[(int)CityMat.Count];
            for (int i = 0; i < h.mesh.Length; i++) h.mesh[i] = c.Mat((CityMat)i);
            h.lid = CityCore.RoadLid;
        }

        /// <summary>How far the evening is, for music and sky: 0 before anything, 1 after the display walls, 2 the road, 3 the tower tips, 4 it lies, 5 the crane.</summary>
        public static int Stage => CityEventHost.Instance != null ? CityEventHost.Instance.Stage : 0;
        /// <summary>The power of the streets is gone (the tower lies).</summary>
        public static bool Blackout => CityEventHost.PowerFails >= 0f && Time.time > CityEventHost.PowerFails;

        internal static void NetRead(float since, int id, int seed) => CityEventHost.Net(id, seed, since);
        internal static void ReplayPrepare() => CityEventHost.Instance?.ReplaySet(null);
        /// <summary>The world of a moment: these events (id, seed, seconds since) had begun.</summary>
        internal static void ReplaySet(List<(int id, int seed, float since)> begun) => CityEventHost.Instance?.ReplaySet(begun);
        internal static void ReplayBegin(int id, int seed) => CityEventHost.Instance?.Begin(id, seed, 0f, true);
        internal static bool Read(string extra, out int id, out int seed)
        {
            seed = 0;
            return int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                && int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed);
        }
        /// <summary>For a replay of a match with the tower: puts it on the list of the large things again.</summary>
        internal static bool Register() { var h = CityEventHost.Instance; if (h == null || h.Tower == null) return false; LR2Levolution.Register(h.Tower); return true; }
    }

    /// <summary>What happens when, in order. A step that was passed in one go (a jump, a late guest) is told that it is not happening now.</summary>
    internal sealed class CityTimeline
    {
        private readonly List<(float at, Action<bool> what)> _all = new List<(float, Action<bool>)>();
        private int _next;
        private bool _sorted;
        public void At(float at, Action<bool> what) { _all.Add((at, what)); _sorted = false; }
        public void Rewind() => _next = 0;
        public void Run(float t, bool live)
        {
            if (!_sorted)
            {
                _sorted = true;
                // stable: steps of one moment stay in the order they were given in
                for (int i = 1; i < _all.Count; i++) for (int k = i; k > 0 && _all[k].at < _all[k - 1].at; k--) (_all[k], _all[k - 1]) = (_all[k - 1], _all[k]);
            }
            while (_next < _all.Count && t >= _all[_next].at) _all[_next++].what(live);
        }
    }

    /// <summary>One of the three smaller events.</summary>
    internal abstract class CityEvent
    {
        public CityEventHost Host;
        /// <summary><see cref="Never"/>, or the <see cref="Time.time"/> it began. That is below zero for a player who joins a match in
        /// which it began longer ago than his game has been running, so the sign says nothing.</summary>
        public float Began = Never;
        public const float Never = float.MinValue;
        public bool Begun => Began != Never;
        public int Seed;
        public bool Replay;
        protected readonly CityTimeline Line = new CityTimeline();
        protected bool Kills(bool live) => live && !Replay;

        public abstract string Name { get; }
        /// <summary>Seconds from the first sign to the blow, and until nothing of it moves any more.</summary>
        public abstract float Warn { get; }
        public abstract float Over { get; }
        public abstract string Says { get; }
        public abstract Vector3 Place { get; }
        public abstract void Build();
        protected abstract void Pose(float t);
        protected virtual void Reset() { }
        /// <summary>Marks and clears the places.</summary>
        protected virtual void Danger(float until) { }
        /// <summary>Dust of it that still hangs after a jump.</summary>
        protected virtual void Dust(float since) { }

        public float Seconds => Begun ? Time.time - Began : -1f;

        public void Start(int seed, float ago, bool replay)
        {
            Seed = seed; Replay = replay;
            Began = Time.time - ago;
            Line.Rewind();
            if (ago > 1.5f) { Dust(ago); Pose(Mathf.Min(ago, Over)); Line.Run(ago, false); }
            else if (!replay && !CityEventHost.Stay) Danger(Began + Warn + 1.5f);
        }

        public void Tick()
        {
            if (!Begun) { Idle(); return; }
            float t = Time.time - Began;
            Pose(Mathf.Min(t, Over));
            Line.Run(t, true);
        }
        protected virtual void Idle() { }

        public void Whole()
        {
            if (!Begun) return;
            Began = Never;
            Line.Rewind();
            Reset();
            Pose(0f);
        }

        protected float R(int k, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(Seed, k, 4263));
    }

    /// <summary>Runs the events of the loaded city; a child of its Gameplay, made by the generator.</summary>
    public sealed class CityEventHost : MonoBehaviour
    {
        [SerializeField] internal Material[] mesh;
        [SerializeField] internal BoxCollider lid;

        internal static CityEventHost Instance { get; private set; }
        internal LR2CityTower Tower { get; private set; }
        private readonly CityEvent[] _events = new CityEvent[3];         // D, C, B
        private static readonly float[] s_share = { 0.20f, 0.35f, 0.75f };
        private readonly float[] _at = { -1f, -1f, -1f };
        private readonly int[] _seeds = new int[3];
        private bool _drawn, _forced, _wanted;
        private float _nextLook;
        private static readonly List<(int id, int seed, float since, float told)> s_early = new List<(int, int, float, float)>();

        internal Material Look(CityMat m) => mesh != null && (int)m < mesh.Length && mesh[(int)m] != null ? mesh[(int)m] : CityMaterials.Get(m);

        internal int Stage
        {
            get
            {
                if (_events[2] != null && _events[2].Seconds > _events[2].Warn) return 5;
                if (Tower != null && !Tower.Stands) return Tower.Seconds > LR2CityTower.Track.Lands[2] ? 4 : 3;
                if (_events[1] != null && _events[1].Seconds > _events[1].Warn) return 2;
                return _events[0] != null && _events[0].Seconds > _events[0].Warn ? 1 : 0;
            }
        }

        private void Awake() { Instance = this; PowerFails = -1f; s_dim.Clear(); s_dimmed = false; }
        private void OnDestroy() { if (Instance == this) { Instance = null; PowerFails = -1f; s_dim.Clear(); s_early.Clear(); } }

        private void Start()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var home = new GameObject("Things").transform;
            home.SetParent(transform, false);
            if (lid == null) foreach (var b in transform.root.GetComponentsInChildren<BoxCollider>(true)) if (b.name == "RoadLid") lid = b;
            LR2CityDust.Make(home);
            LR2StackSounds.Warm();
            LR2LevoSounds.Warm(true);
            LR2LevoSounds.WarmGust();
            CaptureTowerSounds.Get();
            LR2Fallout.Prepare(home, LR2Fallout.Kind.Concrete, null, Look(CityMat.Rubble), Look(CityMat.MetalRust), Look(CityMat.MetalDark));
            Tower = LR2CityTower.Build(home, Look);
            _events[0] = new CityScreens(); _events[1] = new CityBreach(); _events[2] = new CityCrane();
            for (int i = 0; i < 3; i++)
            {
                _events[i].Host = this;
                var h = new GameObject(_events[i].Name).transform;
                h.SetParent(home, false);
                _home = h;
                try { _events[i].Build(); }
                catch (Exception e) { Debug.LogException(e); _events[i] = null; }       // the others go on
            }
            if (LR2Levolution.Enabled) LR2Levolution.Register(Tower);
            gameObject.AddComponent<CityFilm>();
            gameObject.AddComponent<CityEventCheck>();
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2CityFrames")) gameObject.AddComponent<CityFrames>();
            Debug.Log(FormattableString.Invariant($"[LR2] CITY EVENTS made in {clock.ElapsedMilliseconds} ms, the tower lets go at {LR2CityTower.LetsGo:0.0} s, is free at {LR2CityTower.Track.Free:0.00}, lands at {LR2CityTower.Track.Lands[0]:0.00}, {LR2CityTower.Track.Lands[1]:0.00}, {LR2CityTower.Track.Lands[2]:0.00}; levolution {(LR2Levolution.Enabled ? "on" : "off")}"));
            _made = true;
            foreach (var e in s_early) Begin(e.id, e.seed, e.since + Time.time - e.told, false);
            s_early.Clear();
        }

        /// <summary>Checks only (<c>-lr2CityStay</c>): the bots are not told, so that somebody stands there when it lands.</summary>
        internal static bool Stay => LR2RunFlags.HasFlag("-lr2CityStay");
        private Transform _home;
        private bool _made;
        internal Transform Home => _home;

        // ------------------------------------------------------------------------------------------------ when

        private void Update()
        {
            CaptureTowerSounds.Get().Poll();
            foreach (var e in _events) e?.Tick();
            Lamps();
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            if (NetWorld.Shows || TelemetryMatchReplayer.IsPlaying || !LR2Levolution.Enabled) return;
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing || mm.IsAimLabMode) return;
            if (!_drawn) Draw();
            if (!_wanted) return;
            float elapsed = mm.ElapsedPlayingSeconds, limit = mm.Settings != null ? mm.Settings.timeLimitSeconds : 0f, lead = 0f;
            var who = mm.Participants;
            for (int i = 0; i < who.Count; i++) if (who[i] != null) lead = Mathf.Max(lead, mm.GetDisplayScore(who[i]));
            for (int i = 0; i < 3; i++)
            {
                var e = _events[i];
                if (e == null || e.Begun || _at[i] < 0f) continue;
                float at = _forced ? _at[i] : LR2LevoStrike.StrikesAt(_at[i], elapsed, limit, lead, mm.ScoreLimit);
                if (elapsed < at || !_forced && !Clear(i)) continue;
                Begin(i, _seeds[i], 0f, false);
                break;
            }
        }

        /// <summary>One thing at a time: nothing of the others is about to land, no bolt is near, and the crane waits until the dust of the tower is thin.</summary>
        private bool Clear(int i)
        {
            foreach (var e in _events) if (e != null && e.Begun && e.Seconds < e.Warn + 8f) return false;
            if (LR2LevoStrike.Left >= 0f && LR2LevoStrike.Left < _events[i].Warn + 6f) return false;
            if (Tower.Stands) return i != 2 || !LR2LevoStrike.Wanted;
            return Tower.Seconds > 50f;
        }

        private void Draw()
        {
            _drawn = true;
            string at = LR2RunFlags.Text("-lr2CityAt", "");
            _forced = at.Length > 0;
            _wanted = _forced || !LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople;
            var rng = new System.Random();
            for (int i = 0; i < 3; i++)
            {
                _seeds[i] = rng.Next(1, 0x10000);
                _at[i] = _forced ? -1f : s_share[i] + 0.04f * ((float)rng.NextDouble() - 0.5f);
            }
            foreach (string one in at.Split(','))
            {
                var kv = one.Split('=');
                int id = kv.Length == 2 ? "DCB".IndexOf(kv[0], StringComparison.Ordinal) : -1;
                if (id >= 0 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s)) { _at[id] = s; _seeds[id] = 4200 + id; }
            }
        }

        internal CityEvent Of(int id) => id >= 0 && id < 3 ? _events[id] : null;

        internal void Begin(int id, int seed, float ago, bool replay)
        {
            var e = Of(id);
            if (e == null || e.Begun) return;
            e.Start(seed, ago, replay);
            if (replay) return;
            NetWorld.CityEvent(id, seed);
            if (GameEvents.WorldLogWanted)
                NetWorld.Row(new WorldLogEvent { type = "CITY_EVENT", position = e.Place, item = e.Name, extra = FormattableString.Invariant($"id={id};seed={seed};warn={e.Warn:0.0}") }, ago);
            Debug.Log(FormattableString.Invariant($"[LR2] CITY EVENT {e.Name} begins, seed {seed}, {ago:0.0} s ago"));
            if (ago < 1.5f) Say(e.Says);
        }

        internal static void Net(int id, int seed, float since)
        {
            if (Instance == null || !Instance._made) { s_early.Add((id, seed, since, Time.time)); return; }
            Instance.Begin(id, seed, since, false);
        }

        internal void ReplaySet(List<(int id, int seed, float since)> begun)
        {
            // the tower has cleared the air already when it is on the list
            if (LR2Levolution.Stacks.Count == 0) { LR2CityDust.Clear(); LR2Fallout.Clear(); }
            foreach (var e in _events) e?.Whole();
            if (begun != null) foreach (var b in begun) Begin(b.id, b.seed, b.since, true);
        }

        // ------------------------------------------------------------------------------------------------ helpers of all of them

        /// <summary>A line of the civil warning system in the comms of the player.</summary>
        internal static void Say(string text) { if (!string.IsNullOrEmpty(text)) TacticalChatSystem.Instance?.PostNote(text); }

        /// <summary>The two tones of the capture tower, slowed down to a street siren, from the corners of the crossing in turn.</summary>
        internal static void Siren()
        {
            var clip = CaptureTowerSounds.Get().Alarm;
            if (clip == null) return;
            for (int i = 0; i < 2; i++)
                LR2.Audio.LR2Audio.PlayClip(clip, new Vector3(i == 0 ? -14f : 14f, 9f, i == 0 ? 11f : -11f), 0.5f, 0.42f, 12f, 150f, 1f, LR2.Audio.AudioCategory.Sfx, 60, 0f, null, true);
        }

        /// <summary>The ground of a footprint belongs to what lands there: who stands in it dies (server and offline only), nobody comes into the match
        /// there any more, no cover, no post for bots.</summary>
        internal static void Clear(CityPlan.Footprint f, float high, bool kills, Combatant by, float margin, float low = -0.4f)
        {
            if (Instance == null) return;
            Instance.ShutPlaces(f, margin, low, high);
            if (!kills || NetWorld.Shows || !LR2BigThing.Playing) return;
            int near = 0, there = 0;
            foreach (var c in Combatant.All) if (c != null && c.IsAlive) { there++; if (f.Holds(c.Position, 4f)) near++; }
            Debug.Log($"[LR2] CITY EVENT lands on {f.name}: {there} alive, {near} within 4 m of it");
            for (int i = Combatant.All.Count - 1; i >= 0; i--)
            {
                var c = Combatant.All[i];
                if (c == null || !c.IsAlive || c.Health == null || c.Position.y < low || c.Position.y > high || !f.Holds(c.Position, 0.15f)) continue;
                var info = new DamageInfo
                {
                    amount = 1000f, type = DamageType.Environment, zone = HitZone.Generic, attacker = by, source = Instance.gameObject, weaponName = LR2BigThing.Cause,
                    point = c.Position + Vector3.up * 1.4f, normal = Vector3.up, direction = Vector3.down, force = 60f
                };
                c.Health.ApplyDamage(ref info);
                if (c.IsAlive) c.Health.Kill(DamageType.Environment);
                Debug.Log($"[LR2] CITY EVENT killed {c.DisplayName} at {c.Position} in {f.name}");
            }
        }

        private readonly List<GameObject> _shut = new List<GameObject>();
        private void ShutPlaces(CityPlan.Footprint f, float margin, float low, float high)
        {
            void Off(Component c) { if (c != null && c.gameObject.activeSelf && c.transform.position.y > low - 0.3f && c.transform.position.y < high && f.Holds(c.transform.position, margin)) { _shut.Add(c.gameObject); c.gameObject.SetActive(false); } }
            for (int i = SpawnPoint.All.Count - 1; i >= 0; i--) if (i < SpawnPoint.All.Count) Off(SpawnPoint.All[i]);
            for (int i = CoverPoint.All.Count - 1; i >= 0; i--) if (i < CoverPoint.All.Count) Off(CoverPoint.All[i]);
            foreach (var t in transform.root.GetComponentsInChildren<TacticalPoint>()) Off(t);
        }
        /// <summary>All of them again (a replay went back).</summary>
        internal void OpenPlaces() { foreach (var g in _shut) if (g != null) g.SetActive(true); _shut.Clear(); }

        /// <summary>The nearest place with nav mesh from here on: what the dressing puts at the end of a way must not cut the way off.</summary>
        internal static Vector3 OnFoot(Vector3 at, Vector3 on)
        {
            Vector3 side = Vector3.Cross(Vector3.up, on);
            for (float far = 0f; far < 4f; far += 0.4f)
                foreach (float beside in new[] { 0f, -0.6f, 0.6f, -1.2f, 1.2f })
                    if (UnityEngine.AI.NavMesh.SamplePosition(at + on * far + side * beside, out var hit, 0.35f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - at.y) < 0.4f)
                    {
                        if (far + Mathf.Abs(beside) > 0.1f) Debug.Log(FormattableString.Invariant($"[LR2] CITY EVENTS: the way ends at {hit.position:0.0} and not at {at:0.0}"));
                        return hit.position;
                    }
            Debug.Log(FormattableString.Invariant($"[LR2] CITY EVENTS: no nav mesh near {at:0.0}"));
            return at;
        }

        internal static GameObject Link(Transform home, Vector3 a, Vector3 b, float wide)
        {
            var go = new GameObject("New way");
            go.SetActive(false);
            go.transform.SetParent(home, false);
            var l = go.AddComponent<NavMeshLink>();
            l.startPoint = a; l.endPoint = b;
            l.bidirectional = true;
            l.width = wide;
            return go;
        }

        /// <summary>Takes a box out of the nav mesh while it is on.</summary>
        internal static GameObject Block(Transform home, Vector3 at, Vector3 size, float yaw = 0f)
        {
            var go = new GameObject("No way");
            go.SetActive(false);
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            var o = go.AddComponent<NavMeshObstacle>();
            o.shape = NavMeshObstacleShape.Box;
            o.size = size;
            o.carving = true;
            o.carveOnlyStationary = false;
            return go;
        }

        internal static GameObject Solid(Transform home, Vector3 at, Vector3 size, Quaternion turn, SurfaceType s)
        {
            var go = new GameObject("Fallen") { layer = LR2Layers.Default };
            go.SetActive(false);
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(at, turn);
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<SurfaceIdentifier>().surface = s;
            return go;
        }

        internal static void Sparks(Vector3 at, float size, Vector3 way = default)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.packSparks != null) PackFx.Spawn(lib.packSparks, at, Quaternion.LookRotation(way == default ? Vector3.down + Vector3.forward * 0.2f : way), size, 2f);
        }

        internal static void Rumble(Vector3 at, float amount, float reach)
        {
            float far = LR2ParticleLightSync.HasView ? Vector3.Distance(at, LR2ParticleLightSync.ViewNear(at)) : 0f;
            LR2.Characters.CameraShake.AddRumble(amount * Mathf.Clamp01(1f - far / reach));
        }

        private FlagAnchor _crossing;
        private Vector3 _crossingWas;
        /// <summary>The heap covers the flag of the crossing: it stands on the free east half of the avenue from then on.</summary>
        internal static void CrossingFlag(bool moved)
        {
            var h = Instance;
            if (h == null) return;
            if (h._crossing == null)
            {
                foreach (var a in h.transform.root.GetComponentsInChildren<FlagAnchor>(true)) if (string.Equals(a.sectorName, "crossing", System.StringComparison.OrdinalIgnoreCase)) { h._crossing = a; h._crossingWas = a.transform.position; }
                if (h._crossing == null) return;
            }
            Vector3 to = moved ? new Vector3(9.5f, CityPlan.GroundY(9.5f, 0f), 0f) : h._crossingWas;
            if (h._crossing.transform.position == to) return;
            h._crossing.transform.position = to;
            Debug.Log($"[LR2] CITY EVENTS: the flag of the crossing stands at {to}");
            if (moved && FlagZoneController.Instance != null) FlagZoneController.Instance.AnchorMoved(h._crossing);
        }

        // ------------------------------------------------------------------------------------------------ the power fails

        /// <summary>When the streets lose their light (<see cref="Time.time"/>), -1: they have it.</summary>
        internal static float PowerFails { get; private set; } = -1f;
        private sealed class Dim { public Light light; public LR2Lamp lamp; public Renderer glow; public int slot; public float full, at; public bool dead, stays; }
        private static readonly List<Dim> s_dim = new List<Dim>();
        private static bool s_dimmed;
        private static MaterialPropertyBlock s_block;
        private static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor"), UnlitId = Shader.PropertyToID("_UnlitColor");
        private static readonly string[] s_glowing = { "GlassLit", "LampWarm", "Screen", "City_Window", "City_Shop", "Dress_Lamp" };

        internal static void Power(float failsAt)
        {
            if (failsAt < 0f)
            {
                foreach (var d in s_dim) Set(d, 1f);
                s_dim.Clear();
                PowerFails = -1f;
                Instance?.OpenPlaces();
                return;
            }
            if (PowerFails >= 0f || Instance == null) return;
            PowerFails = failsAt;
            Vector3 from = new Vector3(-4f, 0f, 20f);
            int n = 0;
            // the wave runs outwards, a block at a time; some lamps hang on batteries and stay
            float When(Vector3 p) { float far = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(from.x, from.z)); return 0.3f + Mathf.Floor(far / 14f) * 0.42f + 0.35f * LR2ShellMesh.Rnd(n, 3, 4269); }
            bool Stays() => LR2ShellMesh.Rnd(n, 5, 4269) < 0.13f;
            var byLamp = new HashSet<Light>();
            foreach (var l in LR2Lamp.Lamps)
            {
                if (l == null) continue;
                n++;
                foreach (var x in l.GetComponentsInChildren<Light>(true)) byLamp.Add(x);
                s_dim.Add(new Dim { lamp = l, at = When(l.transform.position), stays = Stays() });
            }
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>())
            {
                if (l.type == LightType.Directional || byLamp.Contains(l) || l.intensity <= 0f || l.name.Contains("ire") || l.name.Contains("Arc") || l.GetComponentInParent<Combatant>() != null || l.transform.IsChildOf(Instance.transform)) continue;
                if (l.color.r > 0.8f && l.color.g < 0.35f || l.transform.root != Instance.transform.root && l.name != "TrialLamp") continue;
                n++;
                s_dim.Add(new Dim { light = l, full = l.intensity, at = When(l.transform.position), stays = Stays() });
            }
            foreach (var r in Instance.transform.root.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.transform.IsChildOf(Instance.transform)) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || mats[i].name.Contains("LampRed") || !System.Array.Exists(s_glowing, g => mats[i].name.Contains(g)) || !(mats[i].HasProperty(UnlitId) || mats[i].HasProperty(EmissiveId) && mats[i].GetColor(EmissiveId).maxColorComponent > 0.01f)) continue;
                    if (r.bounds.size.magnitude > 260f) continue;        // the far city keeps its light
                    n++;
                    s_dim.Add(new Dim { glow = r, slot = i, at = When(r.bounds.center), stays = false });
                }
            }
            s_dimmed = false;
            Debug.Log($"[LR2] CITY EVENTS: the power fails for {s_dim.Count} lamps and lit fronts");
        }

        private static void Set(Dim d, float k)
        {
            if (d.lamp != null) d.lamp.Dip(k > 0.5f ? 0f : 1e6f);
            if (d.light != null)
            {
                // the lamps of the dressing are made stronger with the dark all the time: those are switched, not dimmed
                if (d.light.name == "StreetLight" || d.light.name == "StationLight") d.light.enabled = k > 0.3f;
                else d.light.intensity = d.full * k;
            }
            if (d.glow == null) return;
            s_block ??= new MaterialPropertyBlock();
            s_block.Clear();
            var m = d.glow.sharedMaterials;
            if (k < 0.999f && d.slot < m.Length && m[d.slot] != null && (m[d.slot].HasProperty(EmissiveId) || m[d.slot].HasProperty(UnlitId)))
            {
                int id = m[d.slot].HasProperty(UnlitId) ? UnlitId : EmissiveId;
                // a block does not know that _EmissiveColor is linear already: SetColor would raise 1000 nits to the power of 2.2
                if (id == EmissiveId) s_block.SetVector(id, (Vector4)m[d.slot].GetColor(id) * k); else s_block.SetColor(id, m[d.slot].GetColor(id) * k);
                d.glow.SetPropertyBlock(s_block, d.slot);
            }
            else d.glow.SetPropertyBlock(null, d.slot);
        }

        private void Lamps()
        {
            if (PowerFails < 0f || s_dimmed) return;
            float t = Time.time - PowerFails;
            bool all = true;
            for (int i = 0; i < s_dim.Count; i++)
            {
                var d = s_dim[i];
                if (d.dead) continue;
                float u = t - d.at;
                if (u < 0f) { all = false; continue; }
                // it sags, comes back twice, and is gone
                bool last = u > 1.1f;
                float k = last ? d.stays ? 1f : 0f : u < 0.12f ? 0.15f : u < 0.30f ? 1f : u < 0.38f ? 0.05f : u < 0.72f ? 0.6f : 0f;
                Set(d, k);
                if (last) d.dead = true; else all = false;
            }
            s_dimmed = all;
        }
    }
}
