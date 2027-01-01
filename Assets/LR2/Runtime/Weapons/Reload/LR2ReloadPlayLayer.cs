using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LR2.Weapons.Reload
{
    /// <summary>What the gun tells the layer: the written reload that runs, or null.</summary>
    public sealed class LR2ReloadPlayLink { public LR2ReloadPlay play; }

    /// <summary>
    /// Puts a written reload (<see cref="LR2ReloadPlay"/>) on the skeleton, right behind Kinemation's sampler and support hand and right before
    /// <see cref="LR2ReloadReturnJob"/>: that one sees gun, hands and fingers of the script as if they were the clip's, remembers them and
    /// carries them on when the reload ends or is broken off. Sights, sway, recoil, wall and arms come later and work as always.
    /// </summary>
    public class LR2ReloadPlaySettings : FPSAnimatorLayerSettings
    {
        [System.NonSerialized] public LR2ReloadPlayLink link;
        public KRigElement weaponIkBone = new KRigElement(-1, FPSANames.IkWeaponBone);
        [System.NonSerialized] public IkLayerSettings arms;
        public override IAnimationLayerJob CreateAnimationJob() => new LR2ReloadPlayJob();
    }

    public struct LR2ReloadPlayJob : IAnimationJob, IAnimationLayerJob
    {
        private LR2.Core.JobRef<LR2ReloadPlaySettings> _settingsRef;
        private LR2ReloadPlaySettings _settings { get => _settingsRef.Value; set => _settingsRef = LR2.Core.JobRef<LR2ReloadPlaySettings>.Of(value); }
        private LR2.Core.JobRef<LR2ReloadPlayLink> _linkRef;
        private LR2ReloadPlayLink _link { get => _linkRef.Value; set => _linkRef = LR2.Core.JobRef<LR2ReloadPlayLink>.Of(value); }
        private LayerJobData _jobData;
        private TransformStreamHandle _gun, _left, _right, _elbowL, _elbowR;
        [ReadOnly] private NativeArray<TransformStreamHandle> _fingers;     // 15 of the left hand, 15 of the right
        private bool _bound;

        public void ProcessAnimation(AnimationStream stream)
        {
            var play = _link?.play;
            if (!_bound || play == null || !play.Running) return;
            Vector3 rootAt = _jobData.rootHandle.GetPosition(stream), at = _gun.GetPosition(stream);
            Quaternion root = _jobData.rootHandle.GetRotation(stream), turned = _gun.GetRotation(stream);
            Quaternion ofRoot = Quaternion.Inverse(root), ofGun = Quaternion.Inverse(turned);
            var gun = new Pose(ofRoot * (at - rootAt), ofRoot * turned);
            var left = new Pose(ofGun * (_left.GetPosition(stream) - at), ofGun * _left.GetRotation(stream));
            var right = new Pose(ofGun * (_right.GetPosition(stream) - at), ofGun * _right.GetRotation(stream));
            Vector3 elbowL = ofGun * (_elbowL.GetPosition(stream) - at), elbowR = ofGun * (_elbowR.GetPosition(stream) - at);

            play.Solve(ref gun, ref left, ref right, ref elbowL, ref elbowR, out var leftFingers, out var rightFingers);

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
            Fold(stream, leftFingers, 0);
            Fold(stream, rightFingers, LR2ReloadHand.Joints);
        }

        private void Fold(AnimationStream stream, in LR2ReloadPlay.Fingers f, int first)
        {
            if (f.from == null && f.to == null && f.opened <= 0f) return;
            for (int i = 0; i < LR2ReloadHand.Joints; i++)
            {
                var bone = _fingers[first + i];
                Quaternion own = bone.GetLocalRotation(stream);
                Quaternion bend = Quaternion.Slerp(f.from != null ? f.from[i] : own, f.to != null ? f.to[i] : own, f.share);
                if (f.opened > 0f && f.open != null) bend = Quaternion.Slerp(bend, f.open[i], f.opened);
                bone.SetLocalRotation(stream, bend);
            }
        }

        public void ProcessRootMotion(AnimationStream stream) { }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            _settings = (LR2ReloadPlaySettings) settings;
            _link = _settings.link;
            _jobData = jobData;
            _bound = false;
            var arms = _settings.arms;
            var rig = jobData.rigComponent;
            if (_settings.link == null || arms == null || rig == null || jobData.animator == null) return;
            Transform gun = rig.GetRigTransform(_settings.weaponIkBone), left = rig.GetRigTransform(arms.leftHandIk), right = rig.GetRigTransform(arms.rightHandIk);
            Transform elbowL = rig.GetRigTransform(arms.leftHandHint), elbowR = rig.GetRigTransform(arms.rightHandHint);
            if (gun == null || left == null || right == null || elbowL == null || elbowR == null) return;
            var animator = jobData.animator;
            _gun = animator.BindStreamTransform(gun);
            _left = animator.BindStreamTransform(left);
            _right = animator.BindStreamTransform(right);
            _elbowL = animator.BindStreamTransform(elbowL);
            _elbowR = animator.BindStreamTransform(elbowR);
            if (_fingers.IsCreated) _fingers.Dispose();
            _fingers = new NativeArray<TransformStreamHandle>(LR2ReloadHand.Joints * 2, Allocator.Persistent);
            for (int i = 0; i < _fingers.Length; i++)
            {
                int n = i % LR2ReloadHand.Joints;
                var bone = LR2ReloadHand.Bone(animator, i >= LR2ReloadHand.Joints, n / 3, n % 3);
                if (bone == null) return;
                _fingers[i] = animator.BindStreamTransform(bone);
            }
            _bound = true;
        }

        public AnimationScriptPlayable CreatePlayable(PlayableGraph graph) => AnimationScriptPlayable.Create(graph, this);
        public FPSAnimatorLayerSettings GetSettingAsset() => _settings;
        public void OnLayerLinked(FPSAnimatorLayerSettings newSettings) { }
        public void UpdateEntity(FPSAnimatorEntity newEntity) { }
        public void OnPreGameThreadUpdate() { }

        public void UpdatePlayableJobData(AnimationScriptPlayable playable, float weight)
        {
            _jobData.weight = weight;
            playable.SetJobData(this);
        }

        public void LateUpdate() { }
        public void Destroy() { if (_fingers.IsCreated) _fingers.Dispose(); }
    }
}
