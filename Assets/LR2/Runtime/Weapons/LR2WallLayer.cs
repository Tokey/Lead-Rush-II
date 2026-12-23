using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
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
        /// <summary>Weight of the layer in this frame: 0 at full aim and in a sprint.</summary>
        public float weight;

        public void Step(float dt) => tuck.Step(hit, free, normal, muzzle, LR2GunAtWall.Amount, dt);

        /// <summary>One ray along the bore as the gun would lie without the wall, so the tuck never moves its own probe.</summary>
        public void Probe()
        {
            if (!placed || gun == null) return;   // an animator that was not evaluated left an old pose
            placed = false;
            hit = false;
            if (weight < 0.01f) return;
            Vector3 tip = gun.transform.InverseTransformPoint(gun.Muzzle.position);
            muzzle = Mathf.Max(0.1f, tip.z);
            Vector3 from = boneAt + boneTurn * new Vector3(tip.x, tip.y, -LR2WallTuck.Behind);
            if (!Physics.Raycast(from, boneTurn * Vector3.forward, out var wall, LR2WallTuck.Behind + LR2WallTuck.Reach(muzzle),
                    LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
            hit = true;
            free = wall.distance - LR2WallTuck.Behind;
            normal = Quaternion.Inverse(boneTurn) * wall.normal;
        }

        public void Clear()
        {
            tuck.Clear();
            hit = placed = false;
            rotLocal = Quaternion.identity;
            posLocal = Vector3.zero;
        }
    }

    /// <summary>
    /// The gun at a wall (see <see cref="LR2GunAtWall"/>). It takes the place of Kinemation's collision layer in the runtime profile,
    /// with the same weights, but as the last layer before the arms are solved: the hands go with the gun.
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

            float w = _jobData.weight;
            if (_still || w <= 0f) return;
            // the hand on the grip stays where it is, the gun turns about its wrist
            Vector3 wrist = _wristBound ? Quaternion.Inverse(rot) * (_wristHandle.GetPosition(stream) - at) : new Vector3(0f, -0.05f, -0.13f);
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
                _still = link.tuck.Still;
                Vector3 turn = link.tuck.Turn;
                float swing = Mathf.Sqrt(turn.x * turn.x + turn.y * turn.y);
                _turn = Quaternion.AngleAxis(turn.z, Vector3.forward);
                if (swing > 1e-4f) _turn = Quaternion.AngleAxis(swing, new Vector3(-turn.x, turn.y, 0f)) * _turn;
                _shift = link.tuck.Shift;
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
