using System.Collections.Generic;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LR2.Weapons
{
    /// <summary>
    /// 12-22: puts <see cref="LR2ReloadReturn"/> on the skeleton. The layer lies right behind Kinemation's sampler and its support hand:
    /// there the gun and the hands stand as the clip or the ready pose has them, and everything that comes later (hip hold, sights, sway,
    /// recoil, look, collision, arms) works on the result as it always did. Kinemation's files are not touched; the gun adds
    /// the layer to its own copy of the profile (LR2Firearm.InsertReloadReturnLayer).
    /// </summary>
    public class LR2ReloadReturnSettings : FPSAnimatorLayerSettings
    {
        [System.NonSerialized] public LR2ReloadReturn link;
        public KRigElement weaponIkBone = new KRigElement(-1, FPSANames.IkWeaponBone);
        /// <summary>The arms of the profile: which bones are the hands, and which targets the arms are solved to.</summary>
        [System.NonSerialized] public IkLayerSettings arms;

        public override IAnimationLayerJob CreateAnimationJob()
        {
            return new LR2ReloadReturnJob();
        }
    }

    public struct LR2ReloadReturnJob : IAnimationJob, IAnimationLayerJob
    {
        private LR2.Core.JobRef<LR2ReloadReturnSettings> _settingsRef;
        private LR2ReloadReturnSettings _settings { get => _settingsRef.Value; set => _settingsRef = LR2.Core.JobRef<LR2ReloadReturnSettings>.Of(value); }
        private LR2.Core.JobRef<LR2ReloadReturn> _linkRef;
        private LR2ReloadReturn _link { get => _linkRef.Value; set => _linkRef = LR2.Core.JobRef<LR2ReloadReturn>.Of(value); }
        private LayerJobData _jobData;
        private TransformStreamHandle _gun, _left, _right, _elbowL, _elbowR;
        [ReadOnly] private NativeArray<TransformStreamHandle> _fingers;     // of the left hand, then of the right one
        private int _leftFingers;
        private bool _bound;

        public void ProcessAnimation(AnimationStream stream)
        {
            var link = _link;
            if (!_bound || link == null || !link.Busy) return;

            Vector3 rootAt = _jobData.rootHandle.GetPosition(stream), at = _gun.GetPosition(stream);
            Quaternion root = _jobData.rootHandle.GetRotation(stream), turned = _gun.GetRotation(stream);
            Quaternion ofRoot = Quaternion.Inverse(root), ofGun = Quaternion.Inverse(turned);
            var gun = new Pose(ofRoot * (at - rootAt), ofRoot * turned);
            var left = new Pose(ofGun * (_left.GetPosition(stream) - at), ofGun * _left.GetRotation(stream));
            var right = new Pose(ofGun * (_right.GetPosition(stream) - at), ofGun * _right.GetRotation(stream));
            Vector3 elbowL = ofGun * (_elbowL.GetPosition(stream) - at), elbowR = ofGun * (_elbowR.GetPosition(stream) - at);

            if (link.Step(stream.deltaTime, ref gun, ref left, ref right, ref elbowL, ref elbowR))
            {
                at = rootAt + root * gun.position;
                turned = root * gun.rotation;
                _gun.SetPosition(stream, at);           // the hands and elbows hang on the gun: it goes first
                _gun.SetRotation(stream, turned);
                _right.SetPosition(stream, at + turned * right.position);
                _right.SetRotation(stream, turned * right.rotation);
                _left.SetPosition(stream, at + turned * left.position);
                _left.SetRotation(stream, turned * left.rotation);
                _elbowR.SetPosition(stream, at + turned * elbowR);
                _elbowL.SetPosition(stream, at + turned * elbowL);
            }

            var kept = link.fingers;
            if (kept == null || kept.Length != _fingers.Length) return;
            for (int i = 0; i < kept.Length; i++)
            {
                float old = i < _leftFingers ? link.LeftFingers : link.RightFingers;
                if (old <= 0f && !link.live) continue;
                var finger = _fingers[i];
                // the knuckles move too between the clips: the visible palm is laid along them (GenericBoneMirror.AlignPalm), and the left
                // hand turned 11 degrees in the frame the clip went out
                Vector3 at0 = finger.GetLocalPosition(stream);
                if (old > 0f)
                {
                    at0 = Vector3.Lerp(at0, link.knuckles[i], old);
                    finger.SetLocalPosition(stream, at0);
                }
                if (link.live) link.knuckles[i] = at0;
                Quaternion bend = finger.GetLocalRotation(stream);
                if (old > 0f)
                {
                    bend = LR2ReloadReturn.Turn(bend, kept[i], old);
                    finger.SetLocalRotation(stream, bend);
                }
                if (link.live) kept[i] = bend;
            }
        }

        public void ProcessRootMotion(AnimationStream stream)
        {
        }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            _settings = (LR2ReloadReturnSettings) settings;
            _link = _settings.link;
            _jobData = jobData;
            _bound = false;
            var arms = _settings.arms;
            var rig = jobData.rigComponent;
            if (_settings.link == null || arms == null || rig == null || jobData.animator == null) return;
            _settings.link.Clear();         // the gun was put away in between: nothing goes on from there

            Transform gun = rig.GetRigTransform(_settings.weaponIkBone), left = rig.GetRigTransform(arms.leftHandIk), right = rig.GetRigTransform(arms.rightHandIk);
            Transform elbowL = rig.GetRigTransform(arms.leftHandHint), elbowR = rig.GetRigTransform(arms.rightHandHint);
            Transform handL = rig.GetRigTransform(arms.leftHand), handR = rig.GetRigTransform(arms.rightHand);
            if (gun == null || left == null || right == null || elbowL == null || elbowR == null || handL == null || handR == null) return;

            var animator = jobData.animator;
            _gun = animator.BindStreamTransform(gun);
            _left = animator.BindStreamTransform(left);
            _right = animator.BindStreamTransform(right);
            _elbowL = animator.BindStreamTransform(elbowL);
            _elbowR = animator.BindStreamTransform(elbowR);

            var bones = rig.GetRigTransforms();
            var fingers = new List<Transform>(40);
            foreach (var b in bones) if (IsFinger(b, handL)) fingers.Add(b);
            _leftFingers = fingers.Count;
            foreach (var b in bones) if (IsFinger(b, handR)) fingers.Add(b);
            if (_fingers.IsCreated) _fingers.Dispose();
            _fingers = new NativeArray<TransformStreamHandle>(fingers.Count, Allocator.Persistent);
            for (int i = 0; i < fingers.Count; i++) _fingers[i] = animator.BindStreamTransform(fingers[i]);
            if (_settings.link.fingers == null || _settings.link.fingers.Length != fingers.Count)
            {
                _settings.link.fingers = new Quaternion[fingers.Count];
                _settings.link.knuckles = new Vector3[fingers.Count];
            }
            _bound = true;
        }

        /// <summary>A joint of a finger of this hand; the targets Kinemation hangs on the hand and the tips do not bend.</summary>
        private static bool IsFinger(Transform bone, Transform hand)
        {
            if (bone == null || bone == hand || !bone.IsChildOf(hand)) return false;
            string name = bone.name;
            return !name.StartsWith("IK", System.StringComparison.Ordinal) && !name.EndsWith("End", System.StringComparison.Ordinal);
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
            _jobData.weight = weight;
            playable.SetJobData(this);
        }

        public void LateUpdate()
        {
        }

        public void Destroy()
        {
            if (_fingers.IsCreated) _fingers.Dispose();
        }
    }
}
