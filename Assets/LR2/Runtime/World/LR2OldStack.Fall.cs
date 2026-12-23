using System.Collections.Generic;
using System.Globalization;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// How the chimney comes down. 2.2 s of warning (it cracks and groans, sheds dust and leans), then about 3.6 s of fall: the shaft
    /// turns over its edge like a rod on a hinge (3g/2L sin a), the upper half breaks loose in the middle and lags behind, the foot of it
    /// slides off the slab, and all of it hits the ground within a tenth of a second. Sections 1 and 3 burst; 0 and 2 stay in one piece and
    /// are cover from then on. Worked out in fixed steps from the way and the seed alone, so that it is the same in a replay.
    /// </summary>
    internal sealed partial class LR2OldStack
    {
        public const float Warn = 2.2f;
        private const float Dt = 1f / 120f, Settle = 0.35f, Half = LR2StackShape.SectionHeight * 0.5f;
        private const float Hinge = LR2StackShape.FootRadius - 0.03f, Back = 0.8f;
        private static readonly float[] LiesAt = { 4.8f, 7.55f, 10.8f, 13.3f };      // from the foot
        private static readonly float[] Cracks = { 0f, 0.55f, 1.0f, 1.35f, 1.65f, 1.9f, 2.1f };
        private static readonly float[] StrikeAt = { 5.3f, 3.4f, 1.5f };              // heights on a building's wall

        private enum Part { Held, Settles, Lies, Burst }

        private float _began, _sim, _turn, _speed, _lag, _slideX, _slideY, _slideV, _nextTrail, _downAt;
        private int _way, _seed, _crack, _strike, _steps;
        private bool _loose, _replay, _quiet, _roofGone, _freed;
        private Combatant _by;
        private Vector3 _d, _axis;
        private readonly Part[] _part = new Part[LR2StackShape.Sections];
        private readonly float[] _touchAt = new float[LR2StackShape.Sections], _ground = new float[LR2StackShape.Sections];
        private readonly Pose[] _pose = new Pose[LR2StackShape.Sections], _from = new Pose[LR2StackShape.Sections], _rest = new Pose[LR2StackShape.Sections];
        private readonly List<GameObject> _after = new List<GameObject>();       // clips, floor cuts and cover of the lying sections
        private readonly List<GameObject> _coverOff = new List<GameObject>();
        private BoxCollider _hall;
        private static readonly RaycastHit[] s_down = new RaycastHit[24];
        private static readonly Collider[] s_under = new Collider[48];
        private static readonly HashSet<CellWall> s_struck = new HashSet<CellWall>();

        /// <summary>Seconds since the warning began; runs on after the fall (checks).</summary>
        public float Seconds => _phase == Phase.Stands ? 0f : Time.time - _began;
        /// <summary>Where the two sections that stay in one piece lie (checks).</summary>
        public Vector3 CoverAt(int which) => _rest[which * 2].position;

        internal static bool Read(string extra, out int way, out int seed)
        {
            way = seed = 0;
            return int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "way"), NumberStyles.Integer, CultureInfo.InvariantCulture, out way)
                && int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed);
        }

        internal bool Begin(int way, int seed, Combatant by, bool replay)
        {
            if (_phase != Phase.Stands || way < 0 || way >= _site.ways.Length) return false;
            _phase = Phase.Falls;
            _way = way;
            _seed = seed;
            _by = by;
            _replay = replay;
            _began = Time.time;
            _sim = _speed = _lag = _slideX = _slideY = _slideV = 0f;
            _turn = 0f;
            _crack = _strike = _steps = 0;
            _loose = _roofGone = _freed = false;
            _d = Flat(_site.ways[way].azimuth);
            _axis = Vector3.Cross(Vector3.up, _d);
            for (int k = 0; k < LR2StackShape.Sections; k++)
            {
                _part[k] = Part.Held;
                RestOf(k);
            }
            _hall = null;
            if (!replay)
            {
                var wall = _site.ways[way].wall;
                var t = wall != null ? transform.parent.Find(wall) : null;
                if (t != null) _hall = t.GetComponent<BoxCollider>();
                if (GameEvents.WorldLogWanted)
                    GameEvents.RaiseWorldLog(new WorldLogEvent
                    {
                        type = "BIG_FALL", actor = by, position = _foot, size = ShaftY + LR2StackShape.Height, item = WallBreach.PathOf(transform, true),
                        extra = System.FormattableString.Invariant($"way={way};seed={seed};yaw={_site.ways[way].azimuth:0};warn={Warn:0.0};press={Mathf.Min(Pressure, 99f):0.00}")
                    });
                GameEvents.RaiseNoise(by, _foot + Vector3.up * 2f, 40f, NoiseType.Impact, "stack");
                LR2Levolution.Falls++;
                LR2Levolution.Last = System.FormattableString.Invariant($"way {way} ({_site.ways[way].azimuth:0} deg), seed {seed}, pressure {Pressure:0.00}, {_carry.Count} of {_carryAll} columns left");
                Debug.Log("[LR2] Levolution: the old stack goes: " + LR2Levolution.Last);
            }
            if (!_quiet) LR2StackSounds.Groan(_foot + Vector3.up * 3f);
            return true;
        }

        private float R(int k, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(_seed, k, 919));

        private void RestOf(int k)
        {
            Vector3 way = Quaternion.AngleAxis(R(k * 8, -9f, 9f), Vector3.up) * _d;
            Vector3 at = _foot + _d * LiesAt[k] + _axis * R(k * 8 + 1, -0.25f, 0.25f);
            float r = LR2StackShape.RadiusOf(k), g = float.MinValue;
            for (int i = -1; i <= 1; i++) g = Mathf.Max(g, GroundAt(at + way * (i * Half * 0.8f)));
            _ground[k] = g;
            at.y = g + r - 0.07f;
            _rest[k] = new Pose(at, Quaternion.AngleAxis(90f + R(k * 8 + 2, -2.5f, 2.5f), Vector3.Cross(Vector3.up, way)) * Quaternion.AngleAxis(R(k * 8 + 3, -22f, 22f), Vector3.up));
        }

        /// <summary>The ground itself, under whatever stands on it.</summary>
        private float GroundAt(Vector3 at)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, _foot.y + 2.8f, at.z), Vector3.down, s_down, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            // something may lie under the ground too: the lowest thing at about this height, and only without one a deeper one (a trench)
            float low = float.MaxValue, deep = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                if (s_down[i].collider == null || s_down[i].collider.transform.IsChildOf(transform)) continue;
                float y = s_down[i].point.y;
                if (y > _foot.y - 0.35f) low = Mathf.Min(low, y); else deep = Mathf.Max(deep, y);
            }
            return low < float.MaxValue ? Mathf.Min(low, _foot.y + 1.2f) : deep > float.MinValue ? Mathf.Max(deep, _foot.y - 1.2f) : _foot.y;
        }

        // ------------------------------------------------------------------------------------------------ the fall itself

        private void Run(float t)
        {
            int steps = 0;
            while (_sim < t && _phase == Phase.Falls && steps++ < 1200) Step();
            if (_phase != Phase.Falls) return;
            Show();
            if (_quiet || !_loose || Time.time < _nextTrail) return;
            _nextTrail = Time.time + 0.05f;
            for (int k = 0; k < LR2StackShape.Sections; k++)
                if (_part[k] == Part.Held && _turn > 0.35f) LR2WallDust.Trail(LR2WallDust.Kind.Brick, _drawn[k].bounds, Vector3.Cross(_axis, _pose[k].position - _foot) * _speed);
        }

        private void Step()
        {
            _sim += Dt;
            _steps++;
            if (_sim < Warn)
            {
                float k = _sim / Warn;
                _turn = 1.2f * Mathf.Deg2Rad * k * k;
                while (_crack < Cracks.Length && _sim >= Cracks[_crack]) Crack(_crack++);
                Poses();
                return;
            }
            if (!_loose)
            {
                _loose = true;
                _speed = 0.06f;
                LetGo();
            }
            _speed += 1.5f * 9.81f / LR2StackShape.Height * Mathf.Sin(_turn) * Dt;
            _turn += _speed * Dt;
            float deg = _turn * Mathf.Rad2Deg;
            _lag = 14f * Mathf.Deg2Rad * Mathf.SmoothStep(0f, 1f, (deg - 25f) / 45f);
            if (deg > 58f)
            {
                _slideX += 2.3f * Dt;
                _slideV -= 7.8f * Dt;
                _slideY += _slideV * Dt;
            }
            Poses();
            Through();
            bool lies = true;
            for (int k = LR2StackShape.Sections - 1; k >= 0; k--)
            {
                if (_part[k] == Part.Held)
                {
                    float up = Mathf.Abs((_pose[k].rotation * Vector3.up).y), r = LR2StackShape.RadiusOf(k);
                    if (_pose[k].position.y - r * Mathf.Sqrt(Mathf.Max(0f, 1f - up * up)) - Half * up <= _ground[k] + 0.02f) Touch(k);
                }
                else if (_part[k] == Part.Settles && _sim - _touchAt[k] >= Settle) Lie(k);
                lies &= _part[k] == Part.Lies || _part[k] == Part.Burst;
            }
            if (!_replay && _steps % 6 == 0 && deg > 40f) Crush();
            if (lies) Finish();
        }

        /// <summary>Where each section is now.</summary>
        private void Poses()
        {
            Quaternion low = Quaternion.AngleAxis(_turn * Mathf.Rad2Deg, _axis), high = Quaternion.AngleAxis((_turn - _lag) * Mathf.Rad2Deg, _axis);
            const float h = LR2StackShape.SectionHeight;
            Vector3 pivot = _foot + _d * (Hinge + _slideX) + Vector3.up * (ShaftY + _slideY);
            Vector3 joint = pivot + low * (-_d * (Hinge + Back) + Vector3.up * (2f * h));
            for (int k = 0; k < LR2StackShape.Sections; k++)
            {
                if (_part[k] == Part.Held)
                    _pose[k] = k < 2 ? new Pose(pivot + low * (-_d * Hinge + Vector3.up * (h * (k + 0.5f))), low)
                                     : new Pose(joint + high * (_d * Back + Vector3.up * (h * (k - 1.5f))), high);
                else if (_part[k] == Part.Settles)
                {
                    float s = Mathf.Clamp01((_sim - _touchAt[k]) / Settle), slow = 1f - (1f - s) * (1f - s);
                    Vector3 p = Vector3.Lerp(_from[k].position, _rest[k].position, slow);
                    p.y = Mathf.Lerp(_from[k].position.y, _rest[k].position.y, s * s);
                    _pose[k] = new Pose(p, Quaternion.Slerp(_from[k].rotation, _rest[k].rotation, slow));
                }
            }
        }

        private void Show()
        {
            // it trembles while it cracks
            float shake = _sim < Warn ? 0.0011f * (_sim / Warn) : 0f;
            Quaternion q = shake > 0f ? Quaternion.AngleAxis(Mathf.Sin(_sim * 61f) * shake * Mathf.Rad2Deg, _d) : Quaternion.identity;
            Vector3 o = _foot + Vector3.up * ShaftY;
            for (int k = 0; k < LR2StackShape.Sections; k++)
                if (_part[k] != Part.Burst) _section[k].SetPositionAndRotation(shake > 0f ? o + q * (_pose[k].position - o) : _pose[k].position, q * _pose[k].rotation);
        }

        private void Crack(int n)
        {
            if (_quiet) return;
            float k = n / (float)(Cracks.Length - 1);
            Shed(ShaftY + 0.05f, 0.3f + 0.7f * k);
            if (n % 2 == 1) Shed(ShaftY + 2f * LR2StackShape.SectionHeight, 0.3f * k);
            Rumble(_foot, 0.05f + 0.09f * k, 30f);
            if (n == 3 && !_replay && _hall != null) CellWall.Strike(_hall, Vector3.zero, 0f, _by);      // only made breakable: here nobody sees the work it takes
        }

        /// <summary>The shaft leaves the foot.</summary>
        private void LetGo()
        {
            foreach (var c in _solid) c.enabled = false;      // nothing stands on it or hides behind it while it moves
            if (_quiet) { _cap.gameObject.SetActive(false); return; }
            LR2StackSounds.Crash(_foot + Vector3.up * 3f, 0.55f, 1.25f);
            Shed(ShaftY, 1f);
            var body = _cap.gameObject.AddComponent<Rigidbody>();
            _cap.gameObject.layer = LR2Layers.Debris;
            body.mass = 900f;
            body.maxDepenetrationVelocity = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = _d * 1.1f;
            body.angularVelocity = _axis * 0.5f;
            if (_replay) return;
            // the edge it turns over is crushed
            for (int i = 0; i < _walls.Length; i++)
            {
                Vector3 side = _walls[i].position - _foot;
                side.y = 0f;
                if (Vector3.Dot(side.normalized, _d) < 0.35f || !_walls[i].TryGetComponent(out BoxCollider box)) continue;
                CellWall.Strike(box, new Vector3(_walls[i].position.x, _foot.y + FootHeight - 0.35f, _walls[i].position.z) + side.normalized * FootThick * 0.5f, 1.1f, _by);
            }
        }

        /// <summary>Height of the shaft's lower side over a place so far from the foot, by the line of one section.</summary>
        private float Under(int k, float far)
        {
            Vector3 up = _pose[k].rotation * Vector3.up;
            float flat = Vector3.Dot(up, _d);
            return _pose[k].position.y + (far - Vector3.Dot(_pose[k].position - _foot, _d)) * up.y / Mathf.Max(0.2f, flat) - LR2StackShape.RadiusOf(k);
        }

        /// <summary>A building in the way: first its roof, then its wall from the top down.</summary>
        private void Through()
        {
            if (_turn < 0.8f) return;
            var w = _site.ways[_way];
            if (_roof != null && _roof.way == _way && !_roofGone && Under(2, w.roofAt) < _roof.top)
            {
                _roofGone = true;
                _speed *= 0.75f;
                RoofBreaks();
            }
            while (w.wall != null && _strike < StrikeAt.Length && Under(1, w.wallAt) < _foot.y + StrikeAt[_strike])
            {
                Vector3 at = _foot + _d * w.wallAt + Vector3.up * StrikeAt[_strike];
                _strike++;
                if (!_quiet) Rumble(at, 0.25f, 40f);
                if (_replay || _hall == null) continue;
                CellWall.Strike(_hall, FaceOf(_hall.transform, at), 1.5f, _by);
            }
        }

        /// <summary>The place on a wall's face, on the side of the stack, at the height of <paramref name="at"/>.</summary>
        private Vector3 FaceOf(Transform wall, Vector3 at)
        {
            Vector3 p = wall.InverseTransformPoint(at), from = wall.InverseTransformPoint(_foot), s = wall.lossyScale;
            for (int i = 0; i < 3; i++) p[i] = Mathf.Clamp(p[i], -0.5f, 0.5f);
            int thin = s.x < s.z ? 0 : 2;
            p[thin] = from[thin] < 0f ? -0.5f : 0.5f;
            return wall.TransformPoint(p);
        }

        private void RoofBreaks()
        {
            Bounds hole = new Bounds(_site.ways[_way].roofHole, new Vector3(6.5f, 0.4f, 6.5f));
            var mats = _roof.drawn.sharedMaterials;
            mats[0] = _roof.wasDrawn.sharedMaterial;          // the rain swaps it for a copy
            mats[1] = WeatherSystem.WetVersionOf(mats[1], hole);
            _roof.drawn.sharedMaterials = mats;
            _roof.rest.SetActive(true);
            _roof.wasSolid.enabled = false;
            _roof.wasDrawn.enabled = false;
            ImpactSystem.ClearDecalsUnder(null, hole);
            if (_quiet) return;
            LR2RainImpacts.Invalidate(hole);
            Material moves = CellWall.MovingVersionOf(mats[0]);
            for (int i = 0; i < _roof.pieces.Count; i++)
                Release(_roof.pieces[i], new Pose(_roof.pieces[i].at, Quaternion.identity), new[] { moves, mats[1] },
                    Vector3.down * R(200 + i, 2f, 5f) + _d * R(220 + i, 0.5f, 2.5f), 2.5f, i);
            if (LR2WallDust.Enabled)
            {
                LR2WallDust.Places.Clear();
                foreach (var p in _roof.pieces) LR2WallDust.Places.Add(p.at);
                LR2WallDust.Seam(LR2WallDust.Kind.Concrete, _d, 0.2f, 5f);
            }
            LR2BreakSounds.Crumble(hole.center, 3f, SurfaceType.Concrete);
            Rumble(hole.center, 0.3f, 40f);
        }

        // ------------------------------------------------------------------------------------------------ on the ground

        private void Touch(int k)
        {
            long from = LR2HitchLog.Begin;
            _touchAt[k] = _sim;
            _from[k] = _pose[k];
            ImpactSystem.ClearDecalsUnder(_section[k], new Bounds(_pose[k].position, Vector3.one * 0.1f));
            bool bursts = k == 1 || k == 3;
            if (bursts)
            {
                _part[k] = Part.Burst;
                _section[k].gameObject.SetActive(false);
                if (!_quiet)
                {
                    var mats = _drawn[k].sharedMaterials;
                    var list = _pieces[k];
                    for (int i = 0; i < list.Count; i++)
                    {
                        Vector3 out1 = _pose[k].rotation * (list[i].turn * Vector3.forward);
                        Vector3 v = _d * R(300 + i + k * 20, 0.6f, 2.6f) + new Vector3(out1.x, 0f, out1.z) * R(340 + i + k * 20, 0.5f, 2f) + Vector3.up * R(380 + i + k * 20, -1.5f, 1.6f);
                        Release(list[i], new Pose(_pose[k].position + _pose[k].rotation * list[i].at, _pose[k].rotation * list[i].turn), mats, v, 3f, i);
                    }
                }
            }
            else
            {
                _part[k] = Part.Settles;
                _filter[k].sharedMesh = _lies[_way, k / 2];
            }
            if (!_quiet)
            {
                var b = new Bounds(_rest[k].position, new Vector3(2.4f, 1.8f, 2.4f));
                b.min = new Vector3(b.min.x, _ground[k], b.min.z);
                for (int i = 0; i < 3; i++) LR2WallDust.Landed(LR2WallDust.Kind.Brick, b, 2f, 7f);
                if (k == 2 || k == 0) LR2StackSounds.Crash(_rest[k].position + Vector3.up * 0.5f, k == 2 ? 1f : 0.8f, k == 2 ? 0.94f : 1.06f);
                Rumble(_rest[k].position, 0.3f, 45f);
            }
            if (!_replay)
            {
                GameEvents.RaiseNoise(_by, _rest[k].position + Vector3.up * 0.4f, 60f, NoiseType.Explosion, "collapse");
                UnderIt(k);
            }
            LR2HitchLog.Took("a part of the old stack lands", from);
        }

        private void Lie(int k)
        {
            _part[k] = Part.Lies;
            _pose[k] = _rest[k];
        }

        private static void Release(Loose p, Pose at, Material[] mats, Vector3 velocity, float spin, int n)
        {
            if (p.go == null) return;
            p.go.transform.SetParent(null, true);
            p.go.transform.SetPositionAndRotation(at.position, at.rotation);
            p.drawn.sharedMaterials = mats;
            p.go.SetActive(true);
            p.body.linearVelocity = velocity;
            p.body.angularVelocity = new Vector3(LR2ShellMesh.Rnd(n, 1, 9) - 0.5f, LR2ShellMesh.Rnd(n, 2, 9) - 0.5f, LR2ShellMesh.Rnd(n, 3, 9) - 0.5f) * (2f * spin);
        }

        private void Finish()
        {
            _phase = Phase.Down;
            _downAt = Time.time;
            for (int k = 0; k < LR2StackShape.Sections; k += 2)
            {
                _section[k].SetPositionAndRotation(_rest[k].position, _rest[k].rotation);
                _solid[k].sharedMesh = _lies[_way, k / 2];
                _solid[k].enabled = true;
                AsCover(k);
            }
            Physics.SyncTransforms();
            Vector3 from = _foot + _d * 3f, to = _foot + _d * 14f;
            LR2RainImpacts.Invalidate(new Bounds((from + to) * 0.5f, new Vector3(Mathf.Abs(to.x - from.x) + 3f, 4f, Mathf.Abs(to.z - from.z) + 3f)));
            if (!_quiet) LR2LingerSmoke.Fallen(from, to, 2f, new Color(0.62f, 0.55f, 0.49f, 0.85f));
            if (_replay) return;
            Free();
            Debug.Log(System.FormattableString.Invariant($"[LR2] Levolution: the old stack is down after {_sim:0.00} s, roof {(_roofGone ? "broken" : "whole")}, {_strike} blows on a wall, cover at {_rest[0].position} and {_rest[2].position}"));
        }

        /// <summary>A lying section: closed to bodies, open to bullets through its ends, out of the bots' floor, and a place to hide behind.</summary>
        private void AsCover(int k)
        {
            float r = LR2StackShape.RadiusOf(k);
            var go = new GameObject("StackLies" + k) { layer = LR2Layers.PlayerClip };
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(_rest[k].position, _rest[k].rotation);
            var clip = go.AddComponent<CapsuleCollider>();
            clip.radius = r - 0.04f;
            clip.height = LR2StackShape.SectionHeight + 0.5f * r;
            _after.Add(go);
            if (_replay) return;
            var ob = go.AddComponent<NavMeshObstacle>();
            ob.shape = NavMeshObstacleShape.Box;
            ob.size = new Vector3(2f * r, LR2StackShape.SectionHeight, 2f * r);
            ob.carving = true;
            ob.carveOnlyStationary = false;
            // what it buried hides nobody any more
            for (int i = CoverPoint.All.Count - 1; i >= 0; i--)
            {
                var cp = CoverPoint.All[i];
                if (cp == null || Away(k, cp.transform.position) > r + 0.5f) continue;
                _coverOff.Add(cp.gameObject);
                cp.gameObject.SetActive(false);
            }
            Vector3 along = _rest[k].rotation * Vector3.up;
            along.y = 0f;
            along.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, along);
            for (int i = 0; i < 4; i++)
            {
                Vector3 to = (i & 1) == 0 ? side : -side;
                Vector3 at = _rest[k].position + along * ((i < 2 ? 1f : -1f) * (Half - 0.3f)) + to * (r + 0.5f);
                at.y = _ground[k];
                if (!NavMesh.SamplePosition(at, out var hit, 0.6f, NavMesh.AllAreas) || Physics.CheckSphere(hit.position + Vector3.up * 0.9f, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                var c = new GameObject("StackCover");
                c.SetActive(false);
                c.transform.SetParent(transform, false);
                c.transform.SetPositionAndRotation(hit.position, Quaternion.LookRotation(-to, Vector3.up));
                c.AddComponent<CoverPoint>().crouchCover = false;
                c.SetActive(true);
                _after.Add(c);
            }
        }

        /// <summary>Flat distance from a lying section's middle line.</summary>
        private float Away(int k, Vector3 p)
        {
            Vector3 along = _rest[k].rotation * Vector3.up, o = p - _rest[k].position;
            along.y = o.y = 0f;
            along.Normalize();
            float t = Mathf.Clamp(Vector3.Dot(o, along), -Half, Half);
            return (o - along * t).magnitude;
        }

        // ------------------------------------------------------------------------------------------------ what it hits (never in a replay)

        /// <summary>Soldiers under a section that comes down.</summary>
        private void Crush()
        {
            for (int k = 0; k < LR2StackShape.Sections; k++)
            {
                if (_part[k] == Part.Lies || _part[k] == Part.Burst) continue;
                float r = LR2StackShape.RadiusOf(k);
                if (_pose[k].position.y - Half - r > _foot.y + 2.4f) continue;
                Vector3 up = _pose[k].rotation * Vector3.up;
                for (int i = Combatant.All.Count - 1; i >= 0; i--)
                {
                    var c = Combatant.All[i];
                    if (c == null || !c.IsAlive) continue;
                    Vector3 p = c.Position;
                    for (int q = -2; q <= 2; q++)
                    {
                        Vector3 m = _pose[k].position + up * (q * Half * 0.5f);
                        float x = m.x - p.x, z = m.z - p.z;
                        if (x * x + z * z > (r + 0.2f) * (r + 0.2f) || m.y - r > p.y + 1.7f || m.y + r < p.y) continue;
                        Kill(c);
                        break;
                    }
                }
            }
        }

        private void Kill(Combatant c)
        {
            if (c.Health == null) return;
            Hurt(c, 1000f, _by);
            if (c.IsAlive) c.Health.Kill(DamageType.Environment);      // his own side set it off, or nobody is known
        }

        private void Hurt(Combatant c, float amount, Combatant by)
        {
            var info = new DamageInfo
            {
                amount = amount, type = DamageType.Environment, zone = HitZone.Generic, attacker = by, source = gameObject, weaponName = "CHIMNEY",
                point = c.Position + Vector3.up * 1.4f, normal = Vector3.up, direction = (Vector3.down + _d * 0.4f).normalized, force = 60f
            };
            c.Health.ApplyDamage(ref info);
        }

        /// <summary>Everything where this section lands: soldiers beside it are hit by pieces, props break, walls take the blow.</summary>
        private void UnderIt(int k)
        {
            float r = LR2StackShape.RadiusOf(k);
            for (int i = Combatant.All.Count - 1; i >= 0; i--)
            {
                var c = Combatant.All[i];
                if (c == null || !c.IsAlive || c.Health == null || c.Position.y > _ground[k] + 2.5f || c.Position.y < _ground[k] - 1f) continue;
                float far = Away(k, c.Position);
                if (far < r + 0.15f) { if (_part[k] != Part.Burst || far < r * 0.7f) Kill(c); else Hurt(c, 60f, _by); }
                else if (far < r + 2.2f && !Physics.Linecast(_rest[k].position + Vector3.up * 0.5f, c.Position + Vector3.up * 1.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    Hurt(c, Mathf.Lerp(45f, 8f, (far - r) / 2.2f), _by);
            }
            Vector3 along = _rest[k].rotation * Vector3.up * (Half - 0.2f);
            int n = Physics.OverlapCapsuleNonAlloc(_rest[k].position - along, _rest[k].position + along, r, s_under, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = s_under[i];
                s_under[i] = null;
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy || col.transform.IsChildOf(transform) || col == _hall) continue;
                var prop = col.GetComponentInParent<DestructibleProp>();
                if (prop != null && prop.CanBeDamaged)
                {
                    var info = new DamageInfo
                    {
                        amount = 1e5f, type = DamageType.Explosion, zone = HitZone.Generic, attacker = _by, source = gameObject, weaponName = "CHIMNEY",
                        point = col.bounds.center, normal = Vector3.up, direction = (_d + Vector3.down).normalized, force = 80f
                    };
                    prop.ApplyDamage(ref info);
                }
                else if (col is BoxCollider box && box.attachedRigidbody == null && box.GetComponent<MeshRenderer>() != null && CellWall.IsWallShape(box.transform, box, out _))
                    CellWall.Strike(box, FaceOf(box.transform, _rest[k].position), 1.2f, _by);
                else if (WallBreach.Owners.TryGetValue(col, out var wall) && wall != null && wall.transform != (_hall != null ? _hall.transform : null) && s_struck.Add(wall))
                    CellWall.Strike(wall.GetComponent<BoxCollider>(), FaceOf(wall.transform, _rest[k].position), 1.2f, _by);
            }
            s_struck.Clear();
        }

        /// <summary>Nobody stays inside: who is still in a lying section goes to the nearest free floor beside it.</summary>
        private void Free()
        {
            for (int i = Combatant.All.Count - 1; i >= 0; i--)
            {
                var c = Combatant.All[i];
                if (c == null || !c.IsAlive || !c.TryGetComponent(out SoldierController who)) continue;
                for (int k = 0; k < LR2StackShape.Sections; k += 2)
                {
                    float r = LR2StackShape.RadiusOf(k);
                    Vector3 p = c.Position;
                    if (p.y > _rest[k].position.y + r * 0.8f || p.y < _ground[k] - 1f || Away(k, p) > r + 0.1f) continue;
                    Vector3 along = _rest[k].rotation * Vector3.up;
                    along.y = 0f;
                    Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
                    if (Vector3.Dot(p - _rest[k].position, side) < 0f) side = -side;
                    Vector3 mid = _rest[k].position + along.normalized * Vector3.Dot(p - _rest[k].position, along.normalized);
                    for (int t = 0; t < 4; t++)
                    {
                        Vector3 want = mid + ((t & 1) == 0 ? side : -side) * (r + 0.6f + 0.5f * (t >> 1));
                        want.y = _ground[k];
                        if (!NavMesh.SamplePosition(want, out var hit, 0.5f, NavMesh.AllAreas) || Away(k, hit.position) < r + 0.35f) continue;
                        who.Teleport(hit.position + Vector3.up * 0.03f, who.Yaw);
                        Debug.Log($"[LR2] Levolution: {c.name} stood in the fallen stack and was put beside it");
                        break;
                    }
                }
            }
        }

        private void AfterDown()
        {
            if (_replay || _freed || Time.time - _downAt < 0.4f) return;
            _freed = true;
            Free();
        }

        private static void Rumble(Vector3 at, float amount, float reach)
        {
            float far = LR2ParticleLightSync.HasView ? Vector3.Distance(at, LR2ParticleLightSync.ViewNear(at)) : 0f;
            CameraShake.AddRumble(amount * Mathf.Clamp01(1f - far / reach));
        }

        // ------------------------------------------------------------------------------------------------ a replay goes to a moment

        /// <summary>As it was so many seconds after the row, at once and in silence; a null row: it stands.</summary>
        internal void ReplaySet(string extra, float since)
        {
            Whole();
            if (extra == null || !Read(extra, out int way, out int seed)) return;
            _quiet = true;
            try
            {
                if (!Begin(way, seed, null, replay: true)) return;
                _began = Time.time - since;
                Run(since);
            }
            finally { _quiet = false; }
        }

        /// <summary>Puts all of it back up (the foot's cells are not touched: they have rows of their own).</summary>
        private void Whole()
        {
            if (_phase == Phase.Stands) return;
            _phase = Phase.Stands;
            for (int k = 0; k < LR2StackShape.Sections; k++)
            {
                _part[k] = Part.Held;
                _section[k].gameObject.SetActive(true);
                _section[k].localPosition = Vector3.up * (ShaftY + (k + 0.5f) * LR2StackShape.SectionHeight);
                _section[k].localRotation = Quaternion.identity;
                _filter[k].sharedMesh = _whole[k];
                _solid[k].sharedMesh = _whole[k];
                _solid[k].enabled = true;
                if (_pieces[k] != null) foreach (var p in _pieces[k]) TakeBack(p);
            }
            if (_cap.TryGetComponent(out Rigidbody body)) DestroyImmediate(body);
            _cap.gameObject.layer = gameObject.layer;
            _cap.SetPositionAndRotation(_capHome.position, _capHome.rotation);
            _cap.gameObject.SetActive(true);
            if (_roof != null)
            {
                foreach (var p in _roof.pieces) TakeBack(p);
                _roof.wasDrawn.enabled = true;
                _roof.wasSolid.enabled = true;
                _roof.rest.SetActive(false);
            }
            foreach (var go in _after) if (go != null) Destroy(go);
            _after.Clear();
            foreach (var go in _coverOff) if (go != null) go.SetActive(true);
            _coverOff.Clear();
        }

        private void TakeBack(Loose p)
        {
            if (p.go == null) return;
            p.go.SetActive(false);
            p.go.transform.SetParent(transform, false);
        }
    }
}
