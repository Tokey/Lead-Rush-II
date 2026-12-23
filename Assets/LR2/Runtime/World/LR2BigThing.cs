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

        protected Combatant _by;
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

        protected static bool Playing { get { var match = MatchManager.Instance; return match == null || match.State == MatchState.Playing; } }

        /// <summary>The row that says it stands, once, when the match clock runs: before that the log drops the row, and a replay would take the
        /// thing away. The moment of the lightning is in it too.</summary>
        protected void LogStands(float height)
        {
            if (_standsLogged || LR2LevoStrike.Pending || !GameEvents.WorldLogWanted || ExperimentTelemetryRecorder.Instance == null || ExperimentTelemetryRecorder.Instance.MatchNow < 0) return;
            _standsLogged = true;
            string strike = LR2LevoStrike.Drawn;
            GameEvents.RaiseWorldLog(new WorldLogEvent
            {
                type = "BIG_STANDS", position = Foot, size = height, item = WallBreach.PathOf(transform, true),
                extra = "ways=" + Ways.ToString(CultureInfo.InvariantCulture) + (strike.Length > 0 ? ";" + strike : "")
            });
        }

        protected void LogFall(int way, int seed, float height, float warn, float pressure, bool lightning)
        {
            if (GameEvents.WorldLogWanted)
                GameEvents.RaiseWorldLog(new WorldLogEvent
                {
                    type = "BIG_FALL", actor = _by, position = Foot, size = height, item = WallBreach.PathOf(transform, true),
                    extra = System.FormattableString.Invariant($"way={way};seed={seed};yaw={AzimuthOf(way):0};warn={warn:0.0};press={Mathf.Min(pressure, 99f):0.00}") + (lightning ? ";by=lightning" : "")
                });
            GameEvents.RaiseNoise(_by, Foot + Vector3.up * 2f, 40f, NoiseType.Impact, "stack");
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
            if (c.Health == null) return;
            Hurt(c, 1000f, push);
            if (c.IsAlive) c.Health.Kill(DamageType.Environment);      // his own side set it off, or nobody is known
        }

        protected void Hurt(Combatant c, float amount, Vector3 push)
        {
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
                    CellWall.Strike(box, FaceOf(box.transform, at, Foot), wallPower, _by);
                else if (WallBreach.Owners.TryGetValue(col, out var wall) && wall != null && wall.transform != keep && s_struck.Add(wall))
                    CellWall.Strike(wall.GetComponent<BoxCollider>(), FaceOf(wall.transform, at, Foot), wallPower, _by);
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
