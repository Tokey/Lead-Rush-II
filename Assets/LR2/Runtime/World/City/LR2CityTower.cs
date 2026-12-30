using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.City
{
    /// <summary>
    /// Lane D, event A: the top of the burning tower. It has leaned over the avenue since the match began. Lightning and the gas in its shafts end
    /// it: 14 s in which its floors settle one after the other and glass rains down, then it tips over its crushed edge, slowly, leaves
    /// the stump, breaks into three on the way and comes down along the avenue, the last piece on the crossing. Its dust runs through the
    /// streets; the lamps fail block after block. Afterwards three heaps split the avenue, a storey leans on the west deck as a way up, and a
    /// piece of its frame bridges the gap of the deck.
    /// <para>All of it is a function of the seconds since the bolt (<see cref="Track"/>), no rigid bodies: every PC and every replay shows the same.
    /// <see cref="LR2LevoStrike"/>, the BIG_STANDS and BIG_FALL rows and the network entry of the other maps' large things drive it unchanged.
    /// Who stands in a drawn footprint when its piece lands is dead, nobody else.</para>
    /// </summary>
    internal sealed partial class LR2CityTower : LR2BigThing
    {
        /// <summary>When it lets go of its foot, when it is free, and how long anything of it moves.</summary>
        internal const float LetsGo = 14f, Over = 28f;
        private static readonly float[] Jerks = { 1.6f, 4.4f, 6.9f, 9.0f, 10.7f, 12.0f, 13.0f };

        // ------------------------------------------------------------------------------------------------ where everything is, by time alone

        /// <summary>The fall as numbers: a rod that tips over an edge, then falls freely with the spin it has, then breaks. Real weight and
        /// real gravity: a top of 45 m needs four seconds for its first 25 degrees and under five from 105 m to the ground.</summary>
        internal static class Track
        {
            internal static readonly Vector3 Middle = LR2CityTower.BreakAt;
            private static readonly Vector3 Way = new Vector3(0.883f, 0f, -0.469f);        // over the south east corner
            private const float Edge = 7f, G = 9.81f, Lean0 = 3f, Lean1 = 5f, Rate = 0.57f, FreeAt = 26f;
            public static readonly float Free, LandsFirst;
            public static readonly float[] Lands = new float[3];
            private static readonly Vector3 s_from, s_speed, s_pull;
            private static readonly Quaternion s_q0, s_q1;
            private static readonly float s_turn, s_spin;
            // the three heaps: north, middle, crossing
            private static readonly Vector3[] Beds = { Bed("A1"), Bed("A2"), Bed("A3") };
            private static readonly Quaternion[] Lies =
            {
                Quaternion.Euler(0f, 4f, 0f) * Quaternion.AngleAxis(-90f, Vector3.right) * Quaternion.Euler(0f, -9f, 0f),
                Quaternion.Euler(0f, -6f, 0f) * Quaternion.AngleAxis(-93f, Vector3.right) * Quaternion.Euler(0f, 7f, 0f),
                Quaternion.Euler(0f, 9f, 0f) * Quaternion.AngleAxis(-88f, Vector3.right) * Quaternion.Euler(0f, -14f, 0f)
            };
            private static Vector3 Bed(string name) { var c = CityPlan.Event(name).Centre; return new Vector3(c.x, HalfZ, c.z); }

            static Track()
            {
                float x = FreeAt / Lean1;
                Free = LetsGo + Mathf.Log(x + Mathf.Sqrt(x * x - 1f)) / Rate;
                Tipping(Free, out s_from, out s_q0);
                Tipping(Free - 0.02f, out Vector3 before, out _);
                s_speed = (s_from - before) / 0.02f;
                s_q1 = Quaternion.AngleAxis(-70f, Vector3.right);
                // the lowest section reaches the ground: its middle is then 5.9 m up, that of the whole 5.1 m higher
                float drop = s_from.y - (HalfZ + 15f * Mathf.Cos(70f * Mathf.Deg2Rad));
                float t = (s_speed.y + Mathf.Sqrt(s_speed.y * s_speed.y + 2f * G * drop)) / G;
                LandsFirst = Free + t;
                Lands[0] = LandsFirst; Lands[1] = LandsFirst + 0.55f; Lands[2] = LandsFirst + 1.15f;
                Vector3 end = Beds[0] + s_q1 * Vector3.up * Part;
                s_pull = (end - s_from - s_speed * t) / (t * t);
                s_pull.y = 0f;
                s_turn = Quaternion.Angle(s_q0, s_q1);
                s_spin = (Angle(Free) - Angle(Free - 0.02f)) / 0.02f * t / s_turn;
            }

            private static float Angle(float t)
            {
                if (t >= LetsGo) { float x = Rate * (t - LetsGo); return Lean1 * 0.5f * (Mathf.Exp(x) + Mathf.Exp(-x)); }
                float lean = Lean0;
                for (int i = 0; i < Jerks.Length; i++)
                {
                    float u = t - Jerks[i];
                    if (u <= 0f) continue;
                    lean += (Lean1 - Lean0) / Jerks.Length * (1f - Mathf.Exp(-u / 0.12f) * Mathf.Cos(u * 21f));       // it drops and shivers
                }
                return lean;
            }

            /// <summary>The middle of the whole top while it still stands on its edge.</summary>
            private static void Tipping(float t, out Vector3 mid, out Quaternion turn)
            {
                turn = Quaternion.AngleAxis(Angle(t), Vector3.Cross(Vector3.up, Way));
                float k = Mathf.Clamp01((t - LetsGo) / 4.1f), sinks = 0.25f * Mathf.Clamp01(t / LetsGo) + 3.2f * k * k;
                mid = Middle + Way * Edge + Vector3.down * sinks + turn * (Vector3.up * (1.5f * Part) - Way * Edge);
            }

            private static void Rigid(float t, out Vector3 mid, out Quaternion turn)
            {
                if (t <= Free) { Tipping(t, out mid, out turn); return; }
                float u = t - Free, all = LandsFirst - Free, s = u / all;
                mid = s_from + s_speed * u + s_pull * (u * u) + Vector3.down * (0.5f * G * u * u);
                float f = s <= 1f ? s_spin * s + (1f - s_spin) * s * s : 1f + (2f - s_spin) * (s - 1f);
                turn = Quaternion.SlerpUnclamped(s_q0, s_q1, f);
            }

            /// <summary>One of the three sections (0: the lowest).</summary>
            public static void At(int part, float t, out Vector3 at, out Quaternion turn, out float crushed)
            {
                crushed = 1f;
                float lands = Lands[part];
                if (t >= lands)
                {
                    float u = t - lands;
                    crushed = 1f - 0.70f * (1f - Mathf.Exp(-u / 0.13f));
                    at = Beds[part];
                    at.y = HalfZ * crushed;
                    at.z -= 1.2f * (1f - Mathf.Exp(-u / 0.3f));
                    turn = Lies[part];
                    return;
                }
                Rigid(t, out Vector3 mid, out turn);
                at = mid + turn * Vector3.up * ((part - 1) * Part);
                float tears = Free + (part == 2 ? 0.7f : part == 1 ? 1.5f : 2.1f);
                if (t <= tears) return;
                Rigid(lands, out Vector3 m1, out Quaternion q1);
                Vector3 there = m1 + q1 * Vector3.up * ((part - 1) * Part);
                float s = (t - tears) / (lands - tears), k = s * s;
                at += (Beds[part] - there) * k;
                turn = Quaternion.Slerp(turn, Lies[part], s * s * (3f - 2f * s));
            }

            public static Vector3 Top => Middle + Vector3.up * 61f + Way * 3f;
        }

        // ------------------------------------------------------------------------------------------------ built

        private enum Phase { Stands, Falls, Down }
        private Phase _phase = Phase.Stands;
        private readonly GameObject[] _parts = new GameObject[3], _heaps = new GameObject[3];
        private GameObject _spire, _stump, _ramp, _girder;
        private readonly List<GameObject>[] _solid = { new List<GameObject>(), new List<GameObject>(), new List<GameObject>(), new List<GameObject>(), new List<GameObject>() };
        private readonly List<GameObject> _links = new List<GameObject>();
        private readonly List<LR2FireShow> _shows = new List<LR2FireShow>();
        private LR2FireShow[] _heapFires = new LR2FireShow[3];
        private LR2FireShow _wound;
        private readonly CityTimeline _line = new CityTimeline();
        private float _began, _nextLook;
        private int _seed;
        private bool _replay, _quiet;

        public override Vector3 Foot => new Vector3(-15f, 0f, 20f);
        public override Vector3 Top => Track.Top;
        protected override Vector3 TopNow { get { Track.At(2, Seconds, out Vector3 at, out Quaternion q, out _); return at + q * Vector3.up * 11.5f; } }
        public override int Ways => 1;
        public override bool Stands => _phase == Phase.Stands;
        public override bool IsDown => _phase == Phase.Down;
        public override float AzimuthOf(int way) => 180f;
        public override float Seconds => _phase == Phase.Stands ? 0f : Time.time - _began;
        public override Vector3 CoverAt(int which) => CityPlan.Event(which == 0 ? "A3" : "A2").Centre + Vector3.up;
        public override float[] Moments => s_moments;
        private static readonly float[] s_moments = { 8f, 15.5f, 18f, 20.5f, 22.5f, 23.4f, 24.5f, 28f, 40f, 70f };
        protected override void WallsOf(int way, List<BoxCollider> to) { }
        internal override void ShowInReplay(bool stood) { }      // it belongs to the picture of the city, whether the match let it fall or not

        internal static LR2CityTower Build(Transform home, System.Func<CityMat, Material> look)
        {
            var go = new GameObject("BigFall");
            go.transform.SetParent(home, false);
            var t = go.AddComponent<LR2CityTower>();
            t._look = look;
            // the top that stands there is the architecture's; the torn ends are shown when the pieces come apart
            var tops = Tops(home.root);
            for (int i = 0; i < 3; i++)
            {
                t._parts[i] = tops == null ? Section(i, new System.Random(4260 + i), true).Make("Tower top " + i, go.transform, look) : new GameObject("Tower top " + i);
                if (tops == null) continue;
                t._parts[i].transform.SetParent(go.transform, false);
                t._ends[i] = Section(i, new System.Random(4260 + i), false).Make("Torn ends " + i, t._parts[i].transform, look);
                t._ends[i].SetActive(false);
            }
            t._spire = Spire(new System.Random(4264)).Make("Tower mast", t._parts[2].transform, look);
            if (tops != null) t._spire.SetActive(false);        // the crown has its own broken mast
            t._spire.transform.localPosition = new Vector3(0f, Part * 0.5f + 0.7f + 3.4f, 0f);
            t._stump = Stump(new System.Random(4265)).Make("Tower stump", go.transform, look);
            t._stump.transform.position = BreakAt;
            t._stump.SetActive(false);
            for (int i = 0; i < 3; i++)
            {
                var hard = new List<Hard>();
                t._heaps[i] = Heap(CityPlan.Event("A" + (i + 1)), i == 2 ? 2.7f : i == 1 ? 3.2f : 3.0f, new System.Random(4270 + i), hard).Make("Wreck " + i, go.transform, look);
                t._heaps[i].SetActive(false);
                t.Harden(i, hard, SurfaceType.Concrete, true);
            }
            var ramp = new List<Hard>(); var girder = new List<Hard>();
            t._ramp = Ramp(new System.Random(4281), ramp).Make("Leaning storey", go.transform, look);
            t._girder = Girder(new System.Random(4282), girder).Make("Fallen frame", go.transform, look);
            t._ramp.SetActive(false); t._girder.SetActive(false);
            t.Harden(3, ramp, SurfaceType.Concrete, false);
            t.Harden(4, girder, SurfaceType.Concrete, false);
            // nobody walks under the low end of the ramp
            t.Block(t._solid[3], new Vector3(RampFoot.x, 0.9f, 7.6f), new Vector3(RampWide + 0.3f, 1.8f, 5.6f));
            for (int i = 0; i < 3; i++)
            {
                var f = CityPlan.Event("A" + (i + 1));
                t.Block(t._solid[i], f.Centre + Vector3.up * 1.2f, new Vector3(f.x1 - f.x0, 2.4f, f.z1 - f.z0));
            }
            t._links.Add(CityEventHost.Link(go.transform, RampFoot + new Vector3(0f, 0.05f, 0.5f), RampHead + new Vector3(0f, -0.06f, -0.7f), 0.9f));
            t._links.Add(CityEventHost.Link(go.transform, CityEventHost.OnFoot(new Vector3(-16.6f, 5f, 1.65f), Vector3.left), CityEventHost.OnFoot(new Vector3(16.6f, 5f, 1.65f), Vector3.right), 0.9f));
            t.Fires();
            t.MakeFires(1.7f);
            t.Pose(0f);
            if (tops != null)
            {
                for (int i = 0; i < 3; i++) tops[i].SetParent(t._parts[i].transform, true);
                try { t.BuildBreak(tops); }
                catch (System.Exception e) { Debug.LogException(e); t._falls[0] = null; }      // then it falls in its three sections
            }
            return t;
        }

        /// <summary>The middle of the tower where it breaks; it leans, so this is not straight over the lobby.</summary>
        internal static Vector3 BreakAt
        {
            get
            {
                var b = CityPlan.Block("T");
                float up = CityArchitecture.BreakY - CityPlan.Floor3;
                return new Vector3((b.x0 + b.x1) * 0.5f + CityArchitecture.TowerLean.x * up, CityArchitecture.BreakY, (b.z0 + b.z1) * 0.5f + CityArchitecture.TowerLean.y * up);
            }
        }

        /// <summary>The three pieces of the architecture (found by name: in the baked scene nobody has built them), or null.</summary>
        private static Transform[] Tops(Transform root)
        {
            var found = new Transform[3];
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.Length == 6 && t.name.StartsWith("T_Top", System.StringComparison.Ordinal) && t.name[5] >= '0' && t.name[5] <= '2') found[t.name[5] - '0'] = t;
            return found[0] != null && found[1] != null && found[2] != null ? found : null;
        }
        private readonly GameObject[] _ends = new GameObject[3];

        /// <summary>The boxes of a piece, off until it lies.</summary>
        private void Harden(int set, List<Hard> hard, SurfaceType s, bool climb)
        {
            foreach (var h in hard)
            {
                var go = new GameObject("Wreck") { layer = LR2Layers.Default };
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(h.at, h.turn);
                go.AddComponent<BoxCollider>().size = h.size;
                go.AddComponent<SurfaceIdentifier>().surface = s;
                go.SetActive(false);
                _solid[set].Add(go);
            }
        }

        private void Block(List<GameObject> to, Vector3 at, Vector3 size) => to.Add(CityEventHost.Block(transform, at, size));

        private void Fires()
        {
            if (!LR2FireKit.Ready()) return;
            // the wound it has had since before the match: it burns there, and the smoke stands over the street
            var w = new GameObject("Fire in the wound").transform;
            w.SetParent(_parts[0].transform, false);
            _wound = new LR2FireShow(w, 4291) { Scenery = true };
            var r = new System.Random(4291);
            for (int i = 0; i < 7; i++)
            {
                float a = i / 6f;
                Vector3 p = i < 4 ? new Vector3(HalfX - 0.9f, -7.3f + (i % 2) * Storey, Mathf.Lerp(-HalfZ + 0.8f, 1f, a * 1.6f)) : new Vector3(Mathf.Lerp(HalfX - 1f, 1f, (i - 3) / 3f), -7.3f + (i % 2) * Storey, -HalfZ + 0.9f);
                _wound.Tall(p, F(r, 3.2f, 5.2f), F(r, 2.2f, 3.4f), 1f, false, i);
            }
            for (int i = 0; i < 3; i++) _wound.Smoke.Stream(new Vector3(HalfX - 0.5f - i * 2.4f, -2f + i, -HalfZ + 0.4f), 16, 1.9f, 14f, 3.4f, 0.85f, 0.2f + 0.3f * i, 0);
            _wound.Lamp(new Vector3(HalfX + 1.5f, -4f, -HalfZ - 1.5f), 1.5f, 45000f, 75f, false);
            _wound.Build(new Bounds(Vector3.zero, Vector3.one * 24f), new Bounds(new Vector3(0f, 20f, 0f), new Vector3(90f, 90f, 90f)), 400f, false);
            _shows.Add(_wound);
            Far(w);
            for (int i = 0; i < 3; i++)
            {
                var f = CityPlan.Event("A" + (i + 1));
                var h = new GameObject("Fires").transform;
                h.SetParent(_heaps[i].transform, false);
                var show = new LR2FireShow(h, 4300 + i) { Scenery = true };
                Vector3 c = f.Centre;
                Vector3 one = c + new Vector3(-2.6f + i, 2.3f, 1.8f - i), two = c + new Vector3(3.1f, 1.6f, -2.2f), three = c + new Vector3(0.6f, 2.5f, 3.4f);
                show.Tall(one, 4.4f, 2.7f, 1f, false, 1);
                show.Row(two, 1.5f, 3.6f, 35f * i, 1f, 2);
                show.Tall(three, 2.8f, 1.9f, 1f, false, 3);
                show.Tall(c + new Vector3(-3f, 1.9f, -3.2f), 1.9f, 1.4f, 0.95f, false, 4);
                show.Smoke.Stream(one + Vector3.up * 3f, 16, 1.0f, 14f, 3.0f, 0.75f, 0.4f + 0.2f * i, 0);
                show.Smoke.Stream(three + Vector3.up * 1.3f, 10, 0.4f, 9f, 2f, 0.45f, 0.7f, 0, 0, 0.6f, 2);
                show.Lamp(one + Vector3.up * 2.4f, 0.9f, 21000f, 48f, false);
                show.Lamp(three + Vector3.up * 1.8f, 0.6f, 9000f, 34f, false, 2);
                show.Build(new Bounds(c + Vector3.up * 3f, new Vector3(16f, 10f, 16f)), new Bounds(c + Vector3.up * 12f, new Vector3(40f, 40f, 40f)), 90f, false);
                show.Sound(one, 0.7f, 3f, 22f);
                Far(h);
                _heapFires[i] = show;
            }
        }

        /// <summary>These fires light a street, not a room: seen from its other end too.</summary>
        private static void Far(Transform fires)
        {
            foreach (var l in fires.GetComponentsInChildren<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(true)) l.fadeDistance = 140f;
        }

        // ------------------------------------------------------------------------------------------------ it runs

        private void Update()
        {
            Work();
            _wound?.Tick();
            for (int i = 0; i < 3; i++) if (_heaps[i].activeSelf) _heapFires[i]?.Tick();
            if (_phase == Phase.Falls) { Run(Time.time - _began); return; }
            if (_phase != Phase.Stands || Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            if (Playing && LR2Levolution.Stacks.Contains(this)) LogStands(150f);
        }

        internal override bool Begin(int way, int seed, Combatant by, bool replay, bool lightning)
        {
            if (_phase != Phase.Stands) return false;
            _phase = Phase.Falls;
            _seed = seed;
            _by = by;
            _replay = replay;
            _began = Time.time;
            _line.Rewind();
            Plan();
            LR2DustSim.CityFall(_began);
            if (!replay)
            {
                LogFall(0, seed, 150f, LetsGo, 1f, lightning);
                LR2Levolution.Last = System.FormattableString.Invariant($"Manhattan tower, seed {seed}{(lightning ? ", by lightning" : "")}");
                Debug.Log("[LR2] Levolution: it goes: " + LR2Levolution.Last);
                if (_ago <= 0f)
                {
                    var a = CityPlan.Event("A1"); var c = CityPlan.Event("A3");
                    LR2LevoDanger.Set(new Vector3(-2f, 0f, a.z1), new Vector3(-3f, 0f, c.z0), 9f, Time.time + Track.Lands[2] + 1f);
                    if (CityEventHost.Stay) LR2LevoDanger.Clear();
                    else LR2LevoDanger.Also(new Vector3(RampPlace.Centre.x, 0f, RampPlace.z0), new Vector3(RampPlace.Centre.x, 0f, RampPlace.z1), 1.8f, Time.time + Track.Lands[2] + 2f);
                }
            }
            if (lightning && _ago <= 0f && !_quiet) Bolt(seed, LetsGo, new List<float>(Track.Lands), new Vector3(-2f, 0f, 10f), Track.Lands[2]);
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
                LR2DustSim.CityFall(_began);
                if (late) { Dust(ago); Run(ago); }
            }
            finally { _quiet = false; _ago = 0f; }
            return true;
        }

        internal override void ReplaySet(string extra, float since)
        {
            Whole();
            if (extra == null || !Read(extra, out int way, out int seed)) return;
            _quiet = true;
            try
            {
                if (!Begin(way, seed, null, replay: true, lightning: false)) return;
                _began = Time.time - since;
                LR2DustSim.CityFall(_began);
                Dust(since);
                Run(since);
            }
            finally { _quiet = false; }
        }

        private void Whole()
        {
            LR2CityDust.Clear();
            LR2Fallout.Clear();
            LR2DustSim.CityFall(CityEvent.Never);
            if (_phase == Phase.Stands) return;
            _phase = Phase.Stands;
            Calm();
            foreach (var h in _heaps) h.SetActive(false);
            foreach (var set in _solid) foreach (var go in set) go.SetActive(false);
            foreach (var l in _links) l.SetActive(false);
            _stump.SetActive(false); _ramp.SetActive(false); _girder.SetActive(false);
            foreach (var p in _parts) p.SetActive(true);
            Dark(false);
            CityEventHost.Power(-1f);
            CityEventHost.CrossingFlag(false);
            Pose(0f);
        }

        private static MaterialPropertyBlock _black;
        private static readonly int GlowId = Shader.PropertyToID("_EmissiveColor");
        private readonly Material[][] _lit = new Material[3][];
        /// <summary>The windows in which there was light.</summary>
        private void Dark(bool dark)
        {
            _black ??= new MaterialPropertyBlock();
            for (int i = 0; i < 3; i++)
            {
                _falls[i]?.bones?.Dark(dark);
                foreach (var w in _parts[i].GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!w.name.StartsWith("City_T_Top", System.StringComparison.Ordinal) || w.sharedMaterial == null || !w.sharedMaterial.HasProperty(GlowId) || w.sharedMaterial.GetColor(GlowId).maxColorComponent < 0.01f) continue;
                    _black.Clear();
                    _black.SetColor(GlowId, Color.black);
                    w.SetPropertyBlock(dark ? _black : null);
                }
                var r = _parts[i].GetComponent<MeshRenderer>();
                if (r == null) continue;
                _lit[i] ??= r.sharedMaterials;
                if (!dark) { r.sharedMaterials = _lit[i]; continue; }
                var m = (Material[])_lit[i].Clone();
                for (int k = 0; k < m.Length; k++) if (m[k] == _look(CityMat.GlassLit)) m[k] = _look(CityMat.Glass);
                r.sharedMaterials = m;
            }
        }
        private System.Func<CityMat, Material> _look;

        private void Run(float t)
        {
            Pose(Broken ? t : Mathf.Min(t, Over));
            FollowTop(t);
            _line.Run(t, !_quiet);
            if (t < 75f) return;
            _phase = Phase.Down;
        }

        private void Pose(float t)
        {
            for (int i = 0; i < 3; i++)
            {
                bool there = t < Track.Lands[i] + 0.9f;
                if (_parts[i].activeSelf != there) _parts[i].SetActive(there);
                if (!there) continue;
                if (_ends[i] != null && !Broken && _ends[i].activeSelf != t > LetsGo + 1.5f) _ends[i].SetActive(t > LetsGo + 1.5f);
                Track.At(i, t, out Vector3 at, out Quaternion q, out float crushed);
                _parts[i].transform.SetPositionAndRotation(at, q);
                // it lies on its side: what is up now was its front
                _parts[i].transform.localScale = new Vector3(1f + 0.10f * (1f - crushed), 1f, crushed);
            }
            if (Broken) PoseBreak(t);
            // the heaps are not there at once: they pile up out of the dust
            for (int i = 0; i < 3; i++)
            {
                float up = Mathf.Clamp01((t - Track.Lands[i]) / 0.45f);
                _heaps[i].transform.localPosition = Vector3.down * (3.4f * (1f - up) * (1f - up));
            }
            // the mast breaks at its foot when the top moves
            float m = Mathf.Clamp01((t - LetsGo - 1.2f) / 2.4f);
            _spire.transform.localRotation = Quaternion.AngleAxis(105f * m * m, new Vector3(-0.47f, 0f, -0.88f));
            if (t > Track.Lands[2] - 0.55f && _girder != null)
            {
                // the piece of frame comes down flat behind the last section
                float g = Mathf.Clamp01((t - Track.Lands[2] + 0.55f) / 1.15f), up = 46f * (1f - g * g);
                bool show = t > Track.Lands[2] - 0.5f;
                if (_girder.activeSelf != show) _girder.SetActive(show);
                _girder.transform.SetPositionAndRotation(new Vector3(-7f * (1f - g), up, 17f * (1f - g)), Quaternion.Euler(24f * (1f - g), 30f * (1f - g), 34f * (1f - g)));
            }
            if (t > Track.Lands[2])
            {
                float g = Mathf.Clamp01((t - Track.Lands[2]) / 0.95f), up = 34f * (1f - g * g);
                if (!_ramp.activeSelf) _ramp.SetActive(true);
                _ramp.transform.SetPositionAndRotation(new Vector3(0f, up, 9f * (1f - g)), Quaternion.Euler(-14f * (1f - g), 0f, 7f * (1f - g)));
            }
        }
    }
}
