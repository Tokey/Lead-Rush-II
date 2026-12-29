using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using LR2.Characters;
using LR2.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LR2.Weapons
{
    /// <summary>What the wall layer of a gun and its firearm share. All but the pose is main thread only.</summary>
    public sealed class LR2WallLink
    {
        public LR2Firearm gun;
        /// <summary>The weight of the gun is put on before the wall; the check of the round's line needs the pose before and after both.</summary>
        public SightPivotLink sight;

        // ---- written by the job in every evaluation of the graph
        /// <summary>What the wall did to the weapon bone, in the space the bone had before it (LR2Firearm.WithoutWeight takes it off again).</summary>
        public Quaternion rotLocal = Quaternion.identity;
        public Vector3 posLocal;
        /// <summary>The weapon bone before the wall moved it, world space.</summary>
        public Vector3 boneAt;
        public Quaternion boneTurn = Quaternion.identity;
        public bool placed;

        // ---- the last probe
        public bool hit;
        public float free;
        public Vector3 normal;
        public float muzzle = 0.5f;

        public LR2WallTuck tuck;
        /// <summary>Weight of the layer in this frame: with the old tuck 0 at full aim and in a sprint.</summary>
        public float weight;

        // ---- the ready pose (LR2Anim.ReadyPose)
        public LR2WallReady ready;
        /// <summary>The wrist on the grip in the axes of the gun, from the weapon bone (written by the job).</summary>
        public Vector3 wrist = new Vector3(0f, -0.05f, -0.13f);
        /// <summary>1 = the pose counts, 0 = he aims, fires or has his hands busy with something else.</summary>
        public float Share => _share.x;
        private LR2Glide _share;
        private bool _fresh = true, _person, _lowOnly, _lowHit;
        private Vector3 _tip, _normalWorld, _lowNormal, _lastAt;
        private float _lowFree;
        private int _frame;

        private static readonly RaycastHit[] Hits = new RaycastHit[8];
        private const float Aside = 0.06f;                       // the rays left and right of the bore: door edges and posts
        private const float LookAhead = 0.13f;                   // seconds: about what the pose takes to come in
        private const float SprintAhead = 0.26f;                 // the same from the low carry of a sprint
        private const float BelowBore = 0.55f;                   // the low ray, about waist high
        private const float ShareOutTau = 0.02f, BusyTau = 0.05f, ShareInTau = 0.06f;
        // a round: the gun is on its line within three frames of the first flash, not four to six, and not in one jump of 54 degrees
        // (-lr2NoWallSnap: as before)
        private const float FireOutTau = 0.011f;
        private static readonly bool Snaps = !LR2RunFlags.HasFlag("-lr2NoWallSnap");

        public void Step(float dt)
        {
            if (!LR2Anim.ReadyPose)
            {
                tuck.Step(hit, free, normal, muzzle, LR2GunAtWall.Amount, dt);
                return;
            }
            var owner = gun != null ? gun.Owner : null;
            if (owner == null) return;
            Vector3 at = owner.transform.position;
            // the dead, a respawn, a jump through the map, a gun that was away: nothing of the old place is left
            if (owner.IsDead || Time.frameCount - _frame > 1 || (at - _lastAt).sqrMagnitude > 1f)
            {
                ready.Clear();
                _fresh = true;
            }
            _frame = Time.frameCount;
            _lastAt = at;

            var move = owner.Movement;
            bool busy = owner.IsDead || owner.IsProning || owner.IsQuickMelee || owner.IsStabbing || owner.IsThrowingGrenade || owner.IsSwitchingWeapon ||
                        owner.IsEditingAttachments || owner.IsIntroInspecting || (owner.IsSprinting && !hit) ||      // a sprint into a wall: the gun comes in
                        (move != null && (move.State == SoldierMoveState.Sliding || move.State == SoldierMoveState.Mantling || move.State == SoldierMoveState.Rolling));
            // aimed or fired at a wall the gun is back on the line of the round: the shot itself never waits for it
            bool onLine = owner.IsAiming || gun.AdsEased > 0.5f || gun.FiringNow;
            float goal = busy || onLine ? 0f : 1f;
            // no pose in the gun yet: the share is there at once, or two soft starts one on the other made it late (12-24)
            if (_fresh || goal > 0f && ready.Weight < 0.01f) { _share = new LR2Glide(goal); _fresh = false; }
            else _share.Step(goal, goal > 0f ? ShareInTau : busy ? BusyTau : Snaps && gun.FiringNow ? FireOutTau : ShareOutTau, dt, 0.001f);

            ready.Step(hit, free, normal, _person, _lowOnly, _tip, wrist, LR2GunAtWall.Amount, dt);
        }

        /// <summary>One ray along the bore as the gun would lie without the wall, so the tuck never moves its own probe.</summary>
        public void Probe()
        {
            if (!placed || gun == null) return;   // an animator that was not evaluated left an old pose
            placed = false;
            hit = false;
            if (weight < 0.01f) return;
            Vector3 tip = gun.transform.InverseTransformPoint(gun.Muzzle.position);
            muzzle = Mathf.Max(0.1f, tip.z);
            if (LR2Anim.ReadyPose) { ProbeReady(tip); return; }
            Vector3 from = boneAt + boneTurn * new Vector3(tip.x, tip.y, -LR2WallTuck.Behind);
            if (!Physics.Raycast(from, boneTurn * Vector3.forward, out var wall, LR2WallTuck.Behind + LR2WallTuck.Reach(muzzle),
                    LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
            hit = true;
            free = wall.distance - LR2WallTuck.Behind;
            normal = Quaternion.Inverse(boneTurn) * wall.normal;
        }

        /// <summary>The bore and a ray on each side of it, and every third frame one lower down; the nearest wall or soldier counts.</summary>
        private void ProbeReady(Vector3 tip)
        {
            var owner = gun.Owner;
            if (owner == null) return;
            _tip = tip;
            _person = _lowOnly = false;
            // at a run the wall comes closer while the arms still move: look as far ahead as he gets in that time
            Vector3 pace = owner.Movement != null ? owner.Movement.Velocity : Vector3.zero;
            float reach = LR2WallReady.Reach(muzzle) + LookAhead * pace.magnitude, best = float.MaxValue;
            Vector3 from = boneAt + boneTurn * new Vector3(tip.x, tip.y, -LR2WallTuck.Behind);
            Vector3 ahead = boneTurn * Vector3.forward, side = boneTurn * Vector3.right;
            RaycastHit near = default;
            for (int ray = -1; ray <= 1; ray++)
                if (Nearest(owner.transform, from + side * (ray * Aside), ahead, LR2WallTuck.Behind + reach, LR2Layers.EnvironmentMask, out var found) &&
                    found.distance < best)
                {
                    best = found.distance;
                    near = found;
                }

            // soldiers by their own list, not by the physics (see LR2Contact)
            Vector3 normalNear = near.normal;
            if (LR2Contact.SoldierOn(owner, from, ahead, Mathf.Min(best, LR2WallTuck.Behind + reach), out float soldier, out Vector3 toward))
            {
                best = soldier;
                normalNear = toward;
                _person = true;
            }

            if ((Time.frameCount + gun.GetHashCode() & 0x7fffffff) % 3 == 0)
            {
                _lowHit = false;
                Vector3 flat = new Vector3(ahead.x, 0f, ahead.z);
                if (flat.sqrMagnitude > 0.04f)
                {
                    flat.Normalize();
                    Vector3 low = boneAt - flat * LR2WallTuck.Behind;
                    low.y = Mathf.Max(owner.transform.position.y + 0.35f, boneAt.y - BelowBore);
                    // a stair or a ramp is no wall
                    if (Nearest(owner.transform, low, flat, LR2WallTuck.Behind + reach, LR2Layers.EnvironmentMask, out var under) && Mathf.Abs(under.normal.y) < 0.5f)
                    {
                        _lowHit = true;
                        _lowFree = under.distance - LR2WallTuck.Behind;
                        _lowNormal = under.normal;
                    }
                }
            }

            if (best < float.MaxValue)
            {
                hit = true;
                free = best - LR2WallTuck.Behind;
                _normalWorld = normalNear;
            }
            else if (_lowHit)
            {
                hit = _lowOnly = true;
                free = _lowFree;
                _normalWorld = _lowNormal;
            }
            if (hit)
            {
                free -= LookAhead * Mathf.Max(0f, -Vector3.Dot(pace, _normalWorld));
                normal = Quaternion.Inverse(boneTurn) * _normalWorld;
            }

            // Sprinting at a wall the gun still points down to the left. It comes up and turns across in one move: with the turn begun only when
            // the bore saw the wall, the muzzle came up straight into it (28 cm deep, film 12-24).
            if (owner.SprintsAtWall(out Vector3 wallAt))
            {
                Vector3 to = wallAt - boneAt;
                to.y = 0f;
                float room = to.magnitude - SprintAhead * pace.magnitude;
                if (!hit || _lowOnly || room < free) free = room;
                hit = true;
                _lowOnly = _person = false;
                normal = Vector3.back;
            }
        }

        private static bool Nearest(Transform own, Vector3 from, Vector3 along, float length, int mask, out RaycastHit nearest)
        {
            nearest = default;
            float best = float.MaxValue;
            int count = Physics.RaycastNonAlloc(from, along, Hits, length, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Hits[i].distance < best && !Hits[i].collider.transform.IsChildOf(own))
                {
                    best = Hits[i].distance;
                    nearest = Hits[i];
                }
            return best < float.MaxValue;
        }

        public void Clear()
        {
            ready.Clear();
            _fresh = true;
            _lowHit = false;
            tuck.Clear();
            hit = placed = false;
            rotLocal = Quaternion.identity;
            posLocal = Vector3.zero;
        }
    }

    /// <summary>
    /// The gun at a wall (see <see cref="LR2GunAtWall"/>). It takes the place of Kinemation's collision layer in the runtime profile,
    /// with the same weights (the ready pose with none: the link decides), but as the last layer before the arms are solved: the hands go with the gun.
    /// </summary>
    public class LR2WallSettings : FPSAnimatorLayerSettings
    {
        [System.NonSerialized] public LR2WallLink link;
        public KRigElement weaponIkBone = new KRigElement(-1, FPSANames.IkWeaponBone);

        public override IAnimationLayerJob CreateAnimationJob()
        {
            return new LR2WallJob();
        }
    }

    public struct LR2WallJob : IAnimationJob, IAnimationLayerJob
    {
        private JobRef<LR2WallSettings> _settingsRef;
        private LR2WallSettings _settings { get => _settingsRef.Value; set => _settingsRef = JobRef<LR2WallSettings>.Of(value); }
        private JobRef<LR2WallLink> _linkRef;
        private LR2WallLink _link { get => _linkRef.Value; set => _linkRef = JobRef<LR2WallLink>.Of(value); }
        private LayerJobData _jobData;
        private TransformStreamHandle _weaponHandle, _wristHandle;
        private bool _bound, _wristBound, _still;
        private Quaternion _turn;
        private Vector3 _shift;

        public void ProcessAnimation(AnimationStream stream)
        {
            var link = _link;
            if (!_bound || link == null) return;
            Vector3 at = _weaponHandle.GetPosition(stream);
            Quaternion rot = _weaponHandle.GetRotation(stream);
            link.boneAt = at;
            link.boneTurn = rot;
            link.placed = true;
            link.rotLocal = Quaternion.identity;
            link.posLocal = Vector3.zero;
            // the hand on the grip stays where it is, the gun turns about its wrist
            Vector3 wrist = _wristBound ? Quaternion.Inverse(rot) * (_wristHandle.GetPosition(stream) - at) : new Vector3(0f, -0.05f, -0.13f);
            link.wrist = wrist;

            float w = _jobData.weight;
            if (_still || w <= 0f) return;
            Quaternion turn = Quaternion.Slerp(Quaternion.identity, _turn, w);
            Vector3 move = wrist - turn * wrist + _shift * w;
            _weaponHandle.SetPosition(stream, at + rot * move);
            _weaponHandle.SetRotation(stream, rot * turn);
            link.rotLocal = turn;
            link.posLocal = move;
            var sight = link.sight;
            if (sight == null) return;
            if (sight.weightRotLocal.Equals(Quaternion.identity) && sight.weightPosLocal.Equals(Vector3.zero)) sight.calmPose = new Pose(at, rot);
            sight.heavyPose = new Pose(at + rot * move, rot * turn);
        }

        public void ProcessRootMotion(AnimationStream stream)
        {
        }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            _settings = (LR2WallSettings) settings;
            _link = _settings.link;
            _jobData = jobData;
            _bound = _wristBound = false;
            _still = true;
            _turn = Quaternion.identity;
            _shift = Vector3.zero;
            _link?.Clear();
            if (jobData.rigComponent == null || jobData.animator == null) return;

            var weapon = jobData.rigComponent.GetRigTransform(_settings.weaponIkBone);
            if (weapon == null) return;
            _weaponHandle = jobData.animator.BindStreamTransform(weapon);
            _bound = true;
            var wrist = jobData.rigComponent.GetRigTransform(new KRigElement(-1, FPSANames.IkRightHand));
            if (wrist == null) return;
            _wristHandle = jobData.animator.BindStreamTransform(wrist);
            _wristBound = true;
        }

        public AnimationScriptPlayable CreatePlayable(PlayableGraph graph)
        {
            return AnimationScriptPlayable.Create(graph, this);
        }

        public FPSAnimatorLayerSettings GetSettingAsset()
        {
            return _settings;
        }

        public void OnLayerLinked(FPSAnimatorLayerSettings newSettings)
        {
        }

        public void UpdateEntity(FPSAnimatorEntity newEntity)
        {
        }

        public void OnPreGameThreadUpdate()
        {
        }

        public void UpdatePlayableJobData(AnimationScriptPlayable playable, float weight)
        {
            var link = _link;
            if (_bound && link != null)
            {
                link.weight = weight;
                link.Step(Time.deltaTime);
                if (LR2Anim.ReadyPose)
                {
                    _still = link.ready.Still;
                    _turn = link.ready.Turn;
                    _shift = link.ready.Shift;
                    weight *= link.Share;
                }
                else
                {
                    _still = link.tuck.Still;
                    Vector3 turn = link.tuck.Turn;
                    float swing = Mathf.Sqrt(turn.x * turn.x + turn.y * turn.y);
                    _turn = Quaternion.AngleAxis(turn.z, Vector3.forward);
                    if (swing > 1e-4f) _turn = Quaternion.AngleAxis(swing, new Vector3(-turn.x, turn.y, 0f)) * _turn;
                    _shift = link.tuck.Shift;
                }
            }
            _jobData.weight = weight;
            playable.SetJobData(this);
        }

        public void LateUpdate()
        {
            if (_bound) _link?.Probe();
        }

        public void Destroy()
        {
        }
    }
}
