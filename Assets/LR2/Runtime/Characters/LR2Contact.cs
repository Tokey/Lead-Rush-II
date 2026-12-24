using System.Diagnostics;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using Unity.Profiling;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B354 follow-on: notices when a soldier runs into a wall, a thing or another soldier and knocks his body (LR2BodyMotion). It
    /// works from the transform alone, so it is the same for the player, bots, the server and the soldiers of other players. A
    /// bump is a speed that falls at once with something right in front; a shoulder that catches a post or a door frame is found
    /// by two rays beside the body. Every PC senses for itself, nothing goes over the network. The capsules are not pushed.
    /// </summary>
    [DefaultExecutionOrder(129)]    // LateUpdate: after the legs (125), just before the body springs (130)
    [DisallowMultipleComponent]
    public sealed class LR2Contact : MonoBehaviour
    {
        // the speed before is smoothed this long; a stop from a walk loses about 1.1 m/s against it, a wall all of it
        private const float BeforeSeconds = 0.05f;
        private const float Fall = 1.2f;                    // m/s lost along the way before
        // the cast has to reach a slanted wall and the round body of a soldier too; what counts is how near the face is to the middle.
        // The capsule touches a wall at about 0.42 m and stands 0.80 m from the middle of a soldier
        private const float CastRadius = 0.2f, CastReach = 0.45f, TouchWall = 0.48f, TouchSoldier = 0.85f;
        private const float SideOffset = 0.30f, SideReach = 0.45f, ClearReach = 0.75f, SideSpeed = 2f;
        private const float Cooldown = 0.35f, Radius = 0.38f, Least = 1f, HardSpeed = 4.5f, LoudSpeed = 2.5f, LoudRadius = 4f;

        private static readonly RaycastHit[] Hits = new RaycastHit[12];
        private static readonly ProfilerMarker Marker = new ProfilerMarker("LR2.Contact");
        private static long s_ticks, s_frames;

        private SoldierController _soldier;
        private BotController _bot;
        private SoldierFoley _foley;
        private Vector3 _at, _before;
        private bool _fresh = true;
        private float _next;

        /// <summary>Checks: knocks so far, and of the last one the speed into the thing (m/s), the side (-1, 0, 1) and whether it was a soldier.</summary>
        public int Count { get; private set; }
        public float LastSpeed { get; private set; }
        public int LastSide { get; private set; }
        public bool LastSoldier { get; private set; }
        /// <summary>Checks: the mean cost of one soldier's frame.</summary>
        public static double MeanMicroseconds => s_frames > 0 ? s_ticks * 1e6 / Stopwatch.Frequency / s_frames : 0.0;

        public void Configure(SoldierController soldier)
        {
            _soldier = soldier;
            _bot = GetComponent<BotController>();
            _fresh = true;
        }

        private static readonly System.Collections.Generic.List<LR2Contact> All = new System.Collections.Generic.List<LR2Contact>();

        private void OnEnable() => All.Add(this);

        private void OnDisable()
        {
            All.Remove(this);
            _fresh = true;
        }

        /// <summary>Alive, on his feet, moved by the game (not a replay) and near enough to be worth the work.</summary>
        private bool Senses
        {
            get
            {
                if (_soldier == null || _soldier.IsDead || _soldier.ReplayPoseBypass || _soldier.IsProning || _soldier.IsStabbing) return false;
                if (_bot != null && _bot.IsDistantOffscreenThrottled) return false;
                if (KillcamDirector.IsPlaying || TelemetryMatchReplayer.IsPlaying) return false;
                var movement = _soldier.Movement;
                return movement != null && movement.State is not (SoldierMoveState.Sliding or SoldierMoveState.Mantling or SoldierMoveState.InAir or SoldierMoveState.Rolling);
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!Senses) { _fresh = true; return; }
            using (Marker.Auto())
            {
                long start = Stopwatch.GetTimestamp();
                Sense(dt);
                s_ticks += Stopwatch.GetTimestamp() - start;
                s_frames++;
            }
        }

        private void Sense(float dt)
        {
            Vector3 at = transform.position;
            if (_fresh || (at - _at).sqrMagnitude > 1f)             // a new life or a big correction
            {
                _at = at; _before = Vector3.zero; _fresh = false;
                return;
            }
            var movement = _soldier.Movement;
            if (movement.CorrectedFrame == Time.frameCount) { _at = at; return; }       // the network moved him, not his legs
            // a server steps a remote player once for each command, so in one frame he moves twice and in the next not at all
            Vector3 now = movement.DriveMode == SoldierMovement.Drive.Commands ? movement.Velocity : (at - _at) / dt;
            now.y = 0f;
            _at = at;
            Vector3 before = _before;
            _before += (now - _before) * (1f - Mathf.Exp(-dt / BeforeSeconds));
            float was = before.magnitude;
            if (was < Least || Time.time < _next) return;
            Vector3 way = before / was;

            bool stopped = was - Vector3.Dot(now, way) > Fall;
            if (stopped && Met(at, way) is { } met)
            {
                Vector3 to = Vector3.ProjectOnPlane(met.transform.position - at, Vector3.up).normalized;
                float hard = Vector3.Dot(before, to);
                if (hard >= Least) Knock(at + Vector3.up * 1.1f + to * 0.4f, way, hard, 0, null, met._soldier);
                return;
            }
            if (stopped && Ahead(way, CastReach, out RaycastHit hit))
            {
                if (!Touches(way, hit)) return;
                Vector3 normal = hit.distance > 0f ? hit.normal : -way;
                Vector3 point = hit.distance > 0f ? hit.point : at + Vector3.up * 1.1f + way * CastRadius;
                normal.y = 0f;
                float into = normal.sqrMagnitude > 1e-4f ? Vector3.Dot(before, -normal.normalized) : 0f;
                if (into >= Least) Knock(point, way, into, 0, hit.collider, hit.collider.TryGetComponent(out SoldierController him) ? him : null);
                return;
            }

            // a shoulder: one of the two rays meets something and nothing is in the middle. Only going ahead or back, where the
            // rays run beside the shoulders.
            if (was <= SideSpeed || ((Time.frameCount + GetHashCode()) & 1) != 0 || Mathf.Abs(Vector3.Dot(way, transform.forward)) < 0.6f) return;
            Vector3 chest = at + Vector3.up * (_soldier.IsCrouching ? 0.95f : 1.4f), across = new Vector3(way.z, 0f, -way.x) * SideOffset;
            bool right = Beside(chest + across, way, out RaycastHit onRight), left = Beside(chest - across, way, out RaycastHit onLeft);
            if (right == left) return;
            if (Ahead(way, ClearReach, out _)) return;
            RaycastHit caught = right ? onRight : onLeft;
            // a soldier who goes the same way is not caught on: only what he really closes on him counts
            float closing = was;
            if (caught.collider.TryGetComponent(out SoldierController beside) && beside.Movement != null) closing -= Vector3.Dot(beside.Movement.Velocity, way);
            if (closing <= SideSpeed) return;
            int side = Vector3.Dot(caught.point - at, transform.right) >= 0f ? 1 : -1;
            Knock(caught.point, way, 0.5f * closing, side, caught.collider, beside);
        }

        private static bool Touches(Vector3 way, RaycastHit hit)
        {
            if (hit.distance <= 0f) return true;
            Vector3 face = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            return CastRadius - hit.distance * Vector3.Dot(way, face) < TouchWall;
        }

        /// <summary>The soldier he has run into. Not asked of the physics: the cast never found one (12-24, no knock in all the films), and
        /// the soldiers of other players in a network match have no capsule at all.</summary>
        private LR2Contact Met(Vector3 at, Vector3 way)
        {
            LR2Contact met = null;
            float best = TouchSoldier;
            foreach (var other in All)
            {
                if (other == this || other._soldier == null || other._soldier.IsDead || other._soldier.IsProning) continue;
                Vector3 to = other.transform.position - at;
                if (Mathf.Abs(to.y) > 1.2f) continue;
                to.y = 0f;
                float far = to.magnitude;
                if (far >= best || Vector3.Dot(to, way) < 0.7f * far) continue;
                best = far;
                met = other;
            }
            return met;
        }

        /// <summary>The nearest thing or soldier in front of the body, from the waist to the chest, so that a crate counts.</summary>
        private bool Ahead(Vector3 way, float reach, out RaycastHit nearest)
        {
            bool low = _soldier.IsCrouching;
            Vector3 foot = transform.position;
            int n = Physics.CapsuleCastNonAlloc(foot + Vector3.up * (low ? 0.5f : 0.6f), foot + Vector3.up * (low ? 0.8f : 1.2f), CastRadius, way, Hits, reach,
                LR2Layers.EnvironmentMask | LR2Layers.CharacterMask, QueryTriggerInteraction.Ignore);
            return Nearest(n, way, out nearest);
        }

        private bool Beside(Vector3 from, Vector3 way, out RaycastHit nearest) =>
            Nearest(Physics.RaycastNonAlloc(from, way, Hits, SideReach, LR2Layers.EnvironmentMask | LR2Layers.CharacterMask, QueryTriggerInteraction.Ignore), way, out nearest);

        private bool Nearest(int count, Vector3 way, out RaycastHit nearest)
        {
            nearest = default;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.collider == null || hit.distance >= best || hit.collider.transform.IsChildOf(transform)) continue;
                // a floor or a slope that is walked on is nothing to run into; a cast that starts inside a thing has no normal
                if (hit.distance > 0f && hit.normal.y > 0.5f) continue;
                // what overlaps at the start counts only when it lies ahead
                if (hit.distance <= 0f && Vector3.Dot(hit.collider.bounds.center - transform.position, way) <= 0f) continue;
                best = hit.distance;
                nearest = hit;
            }
            return best < float.MaxValue;
        }

        /// <summary>The nearest other soldier who stands in the way of a ray: a post of 0.38 m from his feet to his height.</summary>
        public static bool SoldierOn(SoldierController own, Vector3 from, Vector3 along, float length, out float distance, out Vector3 normal)
        {
            distance = length;
            normal = default;
            bool found = false;
            float flat = along.x * along.x + along.z * along.z;
            if (flat < 0.04f) return false;
            foreach (var other in All)
            {
                var him = other._soldier;
                if (him == null || him == own || him.IsDead || him.IsProning) continue;
                Vector3 to = other.transform.position - from;
                if (to.x * to.x + to.z * to.z > 9f) continue;
                float middle = (to.x * along.x + to.z * along.z) / flat;
                float aside = to.x * to.x + to.z * to.z - middle * middle * flat, room = Radius * Radius - aside;
                if (room <= 0f) continue;
                float at = middle - Mathf.Sqrt(room / flat), y = along.y * at - to.y;
                if (at <= 0f || at >= distance || y < 0f || y > (him.IsCrouching ? 1.25f : 1.8f)) continue;
                distance = at;
                normal = new Vector3(along.x * at - to.x, 0f, along.z * at - to.z).normalized;
                found = true;
            }
            return found;
        }

        private void Knock(Vector3 point, Vector3 way, float into, int side, Collider struck, SoldierController other)
        {
            _next = Time.time + Cooldown;
            Take(point, way, into, side, other != null ? null : struck, false);
            LastSoldier = other != null;
            if (into > LoudSpeed && LR2MoveRules.Blocked) GameEvents.RaiseNoise(_soldier.Combatant, transform.position, LoudRadius, NoiseType.Footstep, "bump");
            if (other == null || other.Contact == null) return;
            Combatant mine = _soldier.Combatant, his = other.Combatant;
            bool friends = mine != null && his != null && mine.Team == his.Team && mine.Team != TeamId.None;
            other.Contact.Shoved(point, way, into * (friends ? 0.4f : 0.6f));
        }

        /// <summary>Somebody walks into this soldier: <paramref name="way"/> is the walker's way.</summary>
        private void Shoved(Vector3 point, Vector3 way, float into)
        {
            if (!isActiveAndEnabled || !Senses || Time.time < _next) return;
            _next = Time.time + Cooldown;
            float x = transform.InverseTransformPoint(point).x;
            LastSoldier = true;
            Take(point, way, into, Mathf.Abs(x) > 0.2f ? (x > 0f ? 1 : -1) : 0, null, true);
        }

        private void Take(Vector3 point, Vector3 way, float into, int side, Collider thing, bool shoved)
        {
            Count++;
            LastSpeed = into;
            LastSide = side;
            if (_soldier.Body != null) _soldier.Body.Bump(point, way, into, side, shoved);
            if (_foley == null) TryGetComponent(out _foley);
            if (_foley != null) _foley.Bump(Mathf.Clamp01((into - 1f) / 5f), point, thing, into > HardSpeed);
        }
    }
}
