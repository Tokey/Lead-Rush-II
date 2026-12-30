using System.Collections.Generic;
using System.Globalization;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// 12-22: what the large things of <see cref="LR2Levolution"/> have in common (the brick chimney <see cref="LR2OldStack"/>, the steel
    /// structures <see cref="LR2BigFall"/>): how a fall is asked for and logged, what it does to soldiers, props and walls, and the
    /// hole it makes in a roof.
    /// </summary>
    internal abstract class LR2BigThing : MonoBehaviour
    {
        /// <summary>The cause of death in the kill feed and the log: the one of falling and flying wreckage since B250, with its own sign.</summary>
        public const string Cause = "DEBRIS";

        public abstract Vector3 Foot { get; }
        /// <summary>Where lightning hits it.</summary>
        public abstract Vector3 Top { get; }
        public abstract int Ways { get; }
        public abstract bool Stands { get; }
        public abstract bool IsDown { get; }
        public abstract float AzimuthOf(int way);
        /// <summary>Seconds since the warning began; runs on after the fall (checks).</summary>
        public abstract float Seconds { get; }
        /// <summary>The first and the second large part that lie as cover (checks).</summary>
        public abstract Vector3 CoverAt(int which);
        /// <summary>Moments worth a picture, seconds after the strike.</summary>
        public abstract float[] Moments { get; }
        /// <summary><paramref name="by"/>: who brought it down; null after <paramref name="lightning"/>.</summary>
        internal abstract bool Begin(int way, int seed, Combatant by, bool replay, bool lightning);
        /// <summary>As it was so many seconds after the row, at once and in silence; a null row: it stands.</summary>
        internal abstract void ReplaySet(string extra, float since);
        /// <summary>A replay of a match that had it, or had not: then the map stands without it.</summary>
        internal virtual void ShowInReplay(bool stood) => gameObject.SetActive(stood);
        /// <summary>A client: the server's fall began <paramref name="ago"/> seconds ago. It runs from there; who came much later gets
        /// the wreck as it lies, without a sound, and nothing of the past happens anew here (no noise, no blows, no bolt).</summary>
        internal abstract bool NetBegin(int way, int seed, Combatant by, bool lightning, float ago);
        protected const float Late = 1.5f;

        protected Combatant _by;
        /// <summary>While <see cref="NetBegin"/> shows a fall from before this PC came in: how long ago it began. Else 0.</summary>
        protected float _ago;
        private bool _standsLogged;
        protected static readonly Collider[] s_under = new Collider[64];
        protected static readonly HashSet<CellWall> s_struck = new HashSet<CellWall>();
        private static readonly RaycastHit[] s_down = new RaycastHit[24];

        internal static Vector3 Flat(float azimuth) => new Vector3(Mathf.Sin(azimuth * Mathf.Deg2Rad), 0f, Mathf.Cos(azimuth * Mathf.Deg2Rad));

        internal static bool Read(string extra, out int way, out int seed)
        {
            way = seed = 0;
            return int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "way"), NumberStyles.Integer, CultureInfo.InvariantCulture, out way)
                && int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed);
        }

        internal static bool Playing { get { var match = MatchManager.Instance; return match == null || match.State == MatchState.Playing; } }

        /// <summary>The row that says it stands, once, when the match clock runs: before that the log drops the row, and a replay would take the
        /// thing away. The moment of the lightning is in it too.</summary>
        protected void LogStands(float height)
        {
            if (_standsLogged || LR2LevoStrike.Pending || !GameEvents.WorldLogWanted || ExperimentTelemetryRecorder.Instance == null || ExperimentTelemetryRecorder.Instance.MatchNow < 0) return;
            SayStands(height);
        }

        private void SayStands(float height)
        {
            if (_standsLogged || !GameEvents.WorldLogWanted) return;
            _standsLogged = true;
            string strike = LR2LevoStrike.Drawn;
            NetWorld.Row(new WorldLogEvent
            {
                type = "BIG_STANDS", position = Foot, size = height, item = WallBreach.PathOf(transform, true),
                extra = "ways=" + Ways.ToString(CultureInfo.InvariantCulture) + (strike.Length > 0 ? ";" + strike : "")
            });
        }

        protected void LogFall(int way, int seed, float height, float warn, float pressure, bool lightning)
        {
            NetWorld.BigFell(way, seed, lightning, _by);
            if (NetWorld.Shows) SayStands(height);      // a PC that came in after it stood has no such row yet
            if (GameEvents.WorldLogWanted)
                NetWorld.Row(new WorldLogEvent
                {
                    type = "BIG_FALL", actor = _by, position = Foot, size = height, item = WallBreach.PathOf(transform, true),
                    extra = System.FormattableString.Invariant($"way={way};seed={seed};yaw={AzimuthOf(way):0};warn={warn:0.0};press={Mathf.Min(pressure, 99f):0.00}") + (lightning ? ";by=lightning" : "")
                        + (lightning && LR2LevoStrike.Came > 0f ? System.FormattableString.Invariant($";came={LR2LevoStrike.Came:0.00}") : "")
                }, _ago);
            if (_ago <= 0f) GameEvents.RaiseNoise(_by, Foot + Vector3.up * 2f, 40f, NoiseType.Impact, "stack");
            LR2Levolution.Falls++;
        }

        /// <summary>The ground itself, under whatever stands on it.</summary>
        protected float GroundAt(Vector3 at, float most = 1.2f)
        {
            float foot = Foot.y;
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, foot + 2.8f, at.z), Vector3.down, s_down, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            // something may lie under the ground too: the lowest thing at about this height, and only without one a deeper one (a trench)
            float low = float.MaxValue, deep = float.MinValue, heap = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                if (s_down[i].collider == null || s_down[i].collider.transform.IsChildOf(transform)) continue;
                float y = s_down[i].point.y;
                if (s_down[i].collider is TerrainCollider) { heap = y; continue; }      // the heaps of Saltworks, over a flat floor
                if (y > foot - 0.35f) low = Mathf.Min(low, y); else deep = Mathf.Max(deep, y);
            }
            if (heap > foot - 0.35f && (low == float.MaxValue || heap > low)) low = heap;
            return low < float.MaxValue ? Mathf.Min(low, foot + most) : deep > float.MinValue ? Mathf.Max(deep, foot - 1.2f) : foot;
        }

        protected static void Rumble(Vector3 at, float amount, float reach)
        {
            float far = LR2ParticleLightSync.HasView ? Vector3.Distance(at, LR2ParticleLightSync.ViewNear(at)) : 0f;
            CameraShake.AddRumble(amount * Mathf.Clamp01(1f - far / reach));
        }

        // ------------------------------------------------------------------------------------------------ what it hits (never in a replay)

        protected void Kill(Combatant c, Vector3 push)
        {
            if (c.Health == null || !Playing || NetWorld.Shows) return;          // the server's to decide; the results are on the screen: nobody dies any more
            Hurt(c, 1000f, push);
            if (c.IsAlive) c.Health.Kill(DamageType.Environment);      // his own side set it off, or nobody is known
        }

        protected void Hurt(Combatant c, float amount, Vector3 push)
        {
            if (!Playing || NetWorld.Shows) return;
            var info = new DamageInfo
            {
                amount = amount, type = DamageType.Environment, zone = HitZone.Generic, attacker = _by, source = gameObject, weaponName = Cause,
                point = c.Position + Vector3.up * 1.4f, normal = Vector3.up, direction = (Vector3.down + push * 0.4f).normalized, force = 60f
            };
            c.Health.ApplyDamage(ref info);
        }

        /// <summary>The place on a wall's face, on the side of <paramref name="from"/>, at the height of <paramref name="at"/>.</summary>
        protected static Vector3 FaceOf(Transform wall, Vector3 at, Vector3 from)
        {
            Vector3 p = wall.InverseTransformPoint(at), f = wall.InverseTransformPoint(from), s = wall.lossyScale;
            for (int i = 0; i < 3; i++) p[i] = Mathf.Clamp(p[i], -0.5f, 0.5f);
            int thin = s.x < s.z ? 0 : 2;
            p[thin] = f[thin] < 0f ? -0.5f : 0.5f;
            return wall.TransformPoint(p);
        }

        /// <summary>Props in <see cref="s_under"/> break, walls take a blow. <paramref name="keep"/>: a wall with blows of its own.</summary>
        protected void BreakUnder(int n, Vector3 at, Vector3 push, float wallPower, Transform keep)
        {
            for (int i = 0; i < n; i++)
            {
                var col = s_under[i];
                s_under[i] = null;
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy || col.transform.IsChildOf(transform) || keep != null && col.transform == keep) continue;
                var prop = col.GetComponentInParent<DestructibleProp>();
                if (prop != null && prop.CanBeDamaged)
                {
                    var info = new DamageInfo
                    {
                        amount = 1e5f, type = DamageType.Explosion, zone = HitZone.Generic, attacker = _by, source = gameObject, weaponName = Cause,
                        point = col.bounds.center, normal = Vector3.up, direction = (push + Vector3.down).normalized, force = 80f
                    };
                    prop.ApplyDamage(ref info);
                }
                else if (wallPower <= 0f) { }
                else if (col is BoxCollider box && box.attachedRigidbody == null && box.GetComponent<MeshRenderer>() != null && CellWall.IsWallShape(box.transform, box, out _))
                    HitWall(box, FaceOf(box.transform, at, Foot), wallPower);
                else if (WallBreach.Owners.TryGetValue(col, out var wall) && wall != null && wall.transform != keep && s_struck.Add(wall))
                    HitWall(wall.GetComponent<BoxCollider>(), FaceOf(wall.transform, at, Foot), wallPower);
            }
            s_struck.Clear();
        }

        /// <summary>A place to hide beside something that lies there now; null when there is no free floor.</summary>
        protected GameObject Cover(Vector3 at, Vector3 away)
        {
            if (!NavMesh.SamplePosition(at, out var hit, 0.6f, NavMesh.AllAreas) || Physics.CheckSphere(hit.position + Vector3.up * 0.9f, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return null;
            var c = new GameObject("StackCover");
            c.SetActive(false);
            c.transform.SetParent(transform, false);
            c.transform.SetPositionAndRotation(hit.position, Quaternion.LookRotation(-away, Vector3.up));
            c.AddComponent<CoverPoint>().crouchCover = false;
            c.SetActive(true);
            return c;
        }

        // ------------------------------------------------------------------------------------------------ walls, one after the other

        private struct WallBlow { public BoxCollider box; public Vector3 at; public float power; }
        private readonly Queue<WallBlow> _blows = new Queue<WallBlow>();
        private readonly List<BoxCollider> _make = new List<BoxCollider>();
        private float _nextMake;
        private int _warm;

        /// <summary>The walls that this way will hit for certain.</summary>
        protected abstract void WallsOf(int way, List<BoxCollider> to);

        /// <summary>To make a wall breakable takes some ms (its mesh is cut into cells): the walls in the way are made one by one while the storm comes
        /// nearer, or while the thing still creaks if nothing announced it.</summary>
        internal void GetReady(int way)
        {
            _make.Clear();
            WallsOf(way, _make);
        }

        /// <summary>A wall takes a blow in one of the next frames; never two in the same one.</summary>
        protected void HitWall(BoxCollider box, Vector3 at, float power)
        {
            if (box != null) _blows.Enqueue(new WallBlow { box = box, at = at, power = power });
        }

        /// <summary>One piece of waiting work, first thing in every frame.</summary>
        protected void Work()
        {
            if (_warm >= 0 && Time.timeSinceLevelLoad > 1.5f && Stands) { if (!Warm(_warm++)) _warm = -1; return; }
            if (_blows.Count > 0)
            {
                long from = LR2LevoClock.Begin;
                var b = _blows.Peek();
                if (b.box != null && !b.box.TryGetComponent(out CellWall _))
                {
                    bool made = CellWall.Strike(b.box, b.at, 0f, _by);
                    LR2LevoClock.Took("a wall made breakable", from);
                    if (!made) _blows.Dequeue();
                    return;
                }
                _blows.Dequeue();
                if (b.box != null) CellWall.Strike(b.box, b.at, b.power, _by);
                LR2LevoClock.Took("a wall takes a blow", from);
                return;
            }
            if (_make.Count == 0 || Time.time < _nextMake) return;
            _nextMake = Time.time + 0.12f;
            var box = _make[_make.Count - 1];
            _make.RemoveAt(_make.Count - 1);
            if (box == null || box.TryGetComponent(out CellWall _)) return;
            long start = LR2LevoClock.Begin;
            CellWall.Strike(box, box.bounds.center, 0f, _by);
            LR2LevoClock.Took("a wall made breakable", start);
        }

        /// <summary>What is switched on for the first time in a fall is on for one frame each soon after the map was loaded, with nothing to
        /// see: its objects wake, its meshes and shaders are on the graphics card before they are needed.</summary>
        private bool Warm(int n)
        {
            long from = LR2LevoClock.Begin;
            bool more = true;
            if (n < 6)
            {
                var f = n < 2 ? _top : _cables[(n - 2) / 2];
                if (f != null) { if ((n & 1) == 0) f.Wake(); else f.Out(); }
            }
            else if (n == 6)
            {
                var lib = LR2FxLibrary.Instance;
                if (lib != null && lib.packSparks != null) PackFx.Spawn(lib.packSparks, Foot + Vector3.down * 40f, Quaternion.identity, 1f, 0.5f);
            }
            else more = LR2Fallout.Warm(n - 7);
            LR2LevoClock.Took("made ready at load", from);
            return more;
        }

        // ------------------------------------------------------------------------------------------------ what the bolt leaves: fire, sparks, a storm that goes on

        private LR2LevoFire _top;
        private readonly LR2LevoFire[] _cables = new LR2LevoFire[2];
        private float _topOut;

        /// <summary>The place that the bolt hit, wherever that is now.</summary>
        protected abstract Vector3 TopNow { get; }

        protected void MakeFires(float size)
        {
            _top = LR2LevoFire.Make(this, "Fire where it was hit", false, size);
            for (int i = 0; i < _cables.Length; i++) _cables[i] = LR2LevoFire.Make(this, "Torn cable", true, 0.35f);
        }

        /// <summary>Lightning did it: the storm flickers over the whole fall and the top burns. <paramref name="tips"/>, <paramref name="hits"/>:
        /// seconds after the bolt; <paramref name="topOut"/>: when the fire at the top goes out with a hiss.</summary>
        protected void Bolt(int seed, float tips, List<float> hits, Vector3 lands, float topOut)
        {
            LR2LevoFlicker.Begin(this, seed, tips, hits, lands);
            if (WeatherSystem.Instance != null) WeatherSystem.Instance.StormFx?.Quiet((hits.Count > 0 ? hits[hits.Count - 1] : 6f) + 7f);
            _topOut = topOut;
            if (_top != null) _top.Go(TopNow, 0f, seed, Vector3.forward);
        }

        protected void FollowTop(float t)
        {
            if (_top == null || !_top.Burns) return;
            if (t >= _topOut) { _top.Out(); return; }
            Vector3 p = TopNow;
            p.y = Mathf.Max(p.y, Foot.y + 0.06f);
            _top.At = p;
        }

        /// <summary>A cable of the thing, or of a lamp that it tore down, lies beside the wreck and shorts. <paramref name="clear"/>: so far from the
        /// middle it is out from under it. The second one looks for a place under the open sky.</summary>
        protected void Torn(int n, Vector3 at, Vector3 away, float clear, float from, int seed)
        {
            if (n < 0 || n >= _cables.Length || _cables[n] == null) return;
            int solid = LR2Layers.EnvironmentMask;
            for (int pass = n == 1 ? 0 : 1; pass < 2; pass++)
                for (int k = 0; k < 18; k++)
                {
                    float turn = ((k % 6 + 1) / 2) * ((k & 1) == 0 ? 22f : -22f);
                    Vector3 way = Quaternion.AngleAxis(turn, Vector3.up) * away, p = at + way * (clear + 0.7f * (k / 6));
                    p.y = GroundAt(p, 0.35f);
                    if (Physics.CheckSphere(p + Vector3.up * 0.4f, 0.26f, solid, QueryTriggerInteraction.Ignore)) continue;
                    if (pass == 0 ? Physics.Raycast(p + Vector3.up * 0.4f, Vector3.up, 30f, solid, QueryTriggerInteraction.Ignore)
                                  : Physics.Linecast(new Vector3(at.x, p.y + 1.2f, at.z), p + Vector3.up * 0.4f, solid, QueryTriggerInteraction.Ignore)) continue;
                    _cables[n].Go(p + Vector3.up * 0.03f, from, seed * 4 + n, way);
                    return;
                }
        }

        /// <summary>It stands again (a replay went back): nothing burns, no storm.</summary>
        protected void Calm()
        {
            LR2LevoFlicker.End();
            _blows.Clear();
            _make.Clear();
            if (_top != null) _top.Out();
            foreach (var c in _cables) if (c != null) c.Out();
        }

        /// <summary>For the picture runs.</summary>
        internal string Fires()
        {
            int n = _top != null && _top.Burns ? 1 : 0;
            foreach (var c in _cables) if (c != null && c.Burns) n++;
            return n + " fires burn";
        }

        internal static bool ByLightning(string extra) => TelemetryMatchReplayer.ExtraField(extra, "by") == "lightning";

        // ------------------------------------------------------------------------------------------------ a roof with a hole

        /// <summary>A piece that waits, switched off, for what it belongs to to break up.</summary>
        protected struct Loose { public GameObject go; public Rigidbody body; public MeshRenderer drawn; public Mesh mesh; public Vector3 at; public Quaternion turn; }

        protected sealed class Broken
        {
            public int way;
            public GameObject rest;
            public Mesh mesh;
            public MeshRenderer wasDrawn, drawn;
            public Collider wasSolid;
            public float top;
            public Vector3 hole;
            public readonly List<Loose> pieces = new List<Loose>();
        }

        protected Loose Piece(string name, LR2ShellMesh shape, Material[] mats, Vector3 at, Quaternion turn, float density)
        {
            var go = new GameObject(name) { layer = LR2Layers.Debris };
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var mesh = shape.ToMesh("LR2 " + name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = Vector3.Scale(mesh.bounds.size, new Vector3(0.72f, 0.72f, 0.8f));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(box.size.x * box.size.y * box.size.z * density, 15f, 600f);
            rb.maxDepenetrationVelocity = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            return new Loose { go = go, body = rb, drawn = mr, mesh = mesh, at = at, turn = turn };
        }

        protected Broken MakeRoof(int way, MeshRenderer roof, Vector3 hole, float azimuth, float holeLong, float holeWide, Material core)
        {
            if (roof == null || !roof.TryGetComponent(out Collider solid)) return null;
            var shape = new LR2StackShape.Roof(roof.bounds, hole, Flat(azimuth), holeLong, holeWide, 8);
            var b = new Broken { way = way, wasDrawn = roof, wasSolid = solid, top = roof.bounds.max.y, hole = hole };
            b.rest = new GameObject(roof.name + "Broken") { layer = roof.gameObject.layer };
            b.rest.SetActive(false);
            b.rest.transform.SetParent(roof.transform.parent, false);
            b.rest.transform.SetPositionAndRotation(roof.bounds.center, Quaternion.identity);
            var mesh = shape.Rest().ToMesh("LR2 roof with a hole");
            Physics.BakeMesh(mesh.GetEntityId(), false);
            b.mesh = mesh;
            b.rest.AddComponent<MeshFilter>().sharedMesh = mesh;
            b.drawn = b.rest.AddComponent<MeshRenderer>();
            b.drawn.sharedMaterials = new[] { roof.sharedMaterial, core != null ? core : roof.sharedMaterial };
            b.drawn.renderingLayerMask = roof.renderingLayerMask;
            b.rest.AddComponent<MeshCollider>().sharedMesh = mesh;
            b.rest.AddComponent<SurfaceIdentifier>().surface = SurfaceDetector.Detect(solid);
            Material moves = CellWall.MovingVersionOf(roof.sharedMaterial);
            for (int k = 0; k < shape.Pieces; k++)
            {
                var piece = shape.Piece(k, out Vector3 at);
                if (piece != null) b.pieces.Add(Piece("Stack roof piece", piece, new[] { moves, b.drawn.sharedMaterials[1] }, at, Quaternion.identity, 900f));
            }
            return b;
        }

        protected void BreakRoof(Broken roof, Vector3 d, int seed, bool quiet)
        {
            Bounds hole = new Bounds(roof.hole, new Vector3(6.5f, 0.4f, 6.5f));
            var mats = roof.drawn.sharedMaterials;
            mats[0] = roof.wasDrawn.sharedMaterial;          // the rain swaps it for a copy
            mats[1] = WeatherSystem.WetVersionOf(mats[1], hole);
            roof.drawn.sharedMaterials = mats;
            roof.rest.SetActive(true);
            roof.wasSolid.enabled = false;
            roof.wasDrawn.enabled = false;
            ImpactSystem.ClearDecalsUnder(null, hole);
            if (quiet) return;
            LR2RainImpacts.Invalidate(hole);
            Material moves = CellWall.MovingVersionOf(mats[0]);
            for (int i = 0; i < roof.pieces.Count; i++)
                Release(roof.pieces[i], new Pose(roof.pieces[i].at, Quaternion.identity), new[] { moves, mats[1] },
                    Vector3.down * Of(seed, 200 + i, 2f, 5f) + d * Of(seed, 220 + i, 0.5f, 2.5f), 2.5f, i);
            if (LR2WallDust.Enabled)
            {
                LR2WallDust.Places.Clear();
                foreach (var p in roof.pieces) LR2WallDust.Places.Add(p.at);
                LR2WallDust.Seam(LR2WallDust.Kind.Concrete, d, 0.2f, 5f);
            }
            LR2BreakSounds.Crumble(hole.center, 3f, SurfaceType.Concrete);
            Rumble(hole.center, 0.3f, 40f);
        }

        /// <summary>What a roof throws up when it goes: dust that rolls over its edge and rubble round it, seen from the whole map.</summary>
        protected void RoofDust(Broken roof, Vector3 d, LR2Fallout.Kind kind, int seed, float since, bool hurts) =>
            LR2Fallout.Drop(new LR2Fallout.Blow { at = new Vector3(roof.hole.x, roof.top + 0.02f, roof.hole.z), along = d * 1.2f, push = d, kind = kind, power = 0.6f, wide = 0.9f, seed = seed * 4 + 3 }, since, hurts, _by);

        protected void WholeRoof(Broken roof)
        {
            if (roof == null) return;
            foreach (var p in roof.pieces) TakeBack(p);
            roof.wasDrawn.enabled = true;
            roof.wasSolid.enabled = true;
            roof.rest.SetActive(false);
        }

        protected static float Of(int seed, int k, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(seed, k, 919));

        protected static void Release(Loose p, Pose at, Material[] mats, Vector3 velocity, float spin, int n)
        {
            if (p.go == null) return;
            p.go.transform.SetParent(null, true);
            p.go.transform.SetPositionAndRotation(at.position, at.rotation);
            p.drawn.sharedMaterials = mats;
            p.go.SetActive(true);
            p.body.linearVelocity = velocity;
            p.body.angularVelocity = new Vector3(LR2ShellMesh.Rnd(n, 1, 9) - 0.5f, LR2ShellMesh.Rnd(n, 2, 9) - 0.5f, LR2ShellMesh.Rnd(n, 3, 9) - 0.5f) * (2f * spin);
        }

        protected void TakeBack(Loose p)
        {
            if (p.go == null) return;
            p.go.SetActive(false);
            p.go.transform.SetParent(transform, false);
        }

        protected static void Drop(List<Loose> l)
        {
            if (l == null) return;
            foreach (var p in l)
            {
                if (p.mesh != null) Destroy(p.mesh);
                if (p.go != null) Destroy(p.go);
            }
        }

        protected static MeshRenderer Drawn(Transform parent, string path)
        {
            var t = path != null ? parent.Find(path) : null;
            return t != null ? t.GetComponent<MeshRenderer>() : null;
        }
    }
}
