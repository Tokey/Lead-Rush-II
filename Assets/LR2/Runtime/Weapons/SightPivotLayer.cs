using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.AdditiveLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.AdsLayer;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LR2.Weapons
{
    /// <summary>
    /// B233: state shared by the two halves of the sight pivot and the firearm that owns them.
    ///
    /// Kinemation's ADS layer puts the eye point of the active sight on the Camera bone, but the layers that run after it
    /// (IK motions, sway, recoil and walk bob in the additive layer) rotate and move the gun about the weapon bone, which
    /// sits near the grip. The sight is 10 to 60 cm away from that origin, so every such motion swung the sight off the
    /// centre of the screen. These two layers keep the motion and change its pivot: <see cref="SightPivotCacheJob"/> runs
    /// right after the ADS layer and notes where the sight centre is, <see cref="SightPivotApplyJob"/> runs last on the
    /// weapon bone (before the arms are solved) and moves the gun so the sight centre is back on that spot, so the gun
    /// body turns, rolls and kicks around a sight that stays where the player is looking.
    ///
    /// The rotation those layers added is split in two: the roll about the aim axis (kept: every point of the sight line
    /// stays where it is) and the swing of the aim axis itself (pitch and yaw). How much swing is kept depends on the sight
    /// (<see cref="swingKeep"/>): a reflex dot sits on the pivot, so the gun can swing about it; with iron sights the rear
    /// sight is a few cm from the eye and a swing of 1 degree throws the two sights far apart on screen (user 12-15: "iron
    /// sight looks weird"); a scope draws its picture along the gun, so a swing moves the picture off the aim.
    /// </summary>
    public sealed class SightPivotLink
    {
        // ---- written by the firearm on the main thread, in Update, before the animation graph runs
        /// <summary>Eye point of the active sight (rigid with the gun).</summary>
        public Transform aimPoint;
        /// <summary>Metres from the eye point to the centre of the sight (reticle window, ocular lens or front post) along the aim axis.</summary>
        public float pivotDistance = 0.15f;
        /// <summary>0 turns the correction off (soldiers nobody looks through).</summary>
        public float strength = 1f;
        /// <summary>Share of the motion along the bore that is left alone (1 = kick-back toward the eye stays).</summary>
        public float axialKeep = 1f;
        /// <summary>Share of the swing (pitch and yaw of the aim axis) added after the ADS layer that is kept; the roll is always kept.</summary>
        public float swingKeep = 1f;
        /// <summary>The runtime ADS settings of the same gun: the apply job uses its ease curve so both blend together.</summary>
        public AdsLayerSettings ads;
        /// <summary>
        /// B321: where the support hand goes on the handguard, metres along the bore (x, forward) and along the sight's up axis
        /// (y), for a gun whose hand stood in its own iron sight. Zero leaves the hand where the animation puts it.
        /// </summary>
        public Vector2 supportShift;
        /// <summary>B321: 0 to 1, eased by the firearm (0 while the hand leaves the gun to reload).</summary>
        public float supportWeight;

        // ---- B274: the recoil of Kinemation passes the pivot untouched, see SightPivotApplyJob
        /// <summary>The recoil of the soldier who holds the gun; null = the pivot takes the recoil out of the sight like every other motion.</summary>
        public RecoilAnimation recoil;
        /// <summary>The layer that puts this recoil on the gun; its weight scales the recoil.</summary>
        public AdditiveLayerSettings additive;
        /// <summary>The recoil that is in the pose of this frame, in the weapon bone's own space.</summary>
        public Quaternion recoilRot = Quaternion.identity;
        public Vector3 recoilPos;

        // ---- written by the layers on the main thread (weapon-bone space)
        public Vector3 pivotLocal;
        public Vector3 axisLocal = Vector3.forward;
        public Vector3 upLocal = Vector3.up;   // B321: the sight's up axis
        public bool hasPivot;

        // ---- written by the cache job and read by the apply job inside one evaluation of the graph (Camera-bone space)
        public Vector3 pivotRel;
        public Vector3 axisRel = Vector3.forward;
        public Quaternion rotRel = Quaternion.identity;
        public bool cached;

        // ---- B251, written by the firearm in Update: the kick of the last shots, added after the pivot has put the sight back
        public bool kickOn;
        /// <summary>Frame the firearm wrote the kick in; an older kick is not applied.</summary>
        public int kickFrame = -10;
        /// <summary>Degrees the sight moves on the screen: x to the right, y up.</summary>
        public Vector2 kickAngles;
        /// <summary>Metres along the bore toward the shooter.</summary>
        public float kickBack;
        /// <summary>Degrees the gun turns about the sight (from the hip: about the shoulder): x muzzle up, y to the right, z roll.</summary>
        public Vector3 kickTurn;
        /// <summary>The turn the kick gave the gun in the last evaluation, in world space.</summary>
        public Quaternion kickTurnWorld = Quaternion.identity;

        // ---- B354, the weight of the gun at the hip (LR2GunWeight): goes on after everything else and can be taken off exactly
        /// <summary>Metres in the view: to the right, up, ahead.</summary>
        public Vector3 weightMove;
        /// <summary>Degrees the gun turns about the shoulder: x muzzle up, y to the right, z roll.</summary>
        public Vector3 weightTurn;
        /// <summary>0..1: the gun is carried in front of its owner's chest in a sprint (LR2GunWeight.CarryPlace).</summary>
        public float weightCarry;
        /// <summary>The look of the owner. The Camera bone tips some 40 degrees forward in a sprint, so it cannot say where up is on the screen.</summary>
        public Quaternion weightLook = Quaternion.identity;
        /// <summary>What the weight did to the gun in the last evaluation, in the weapon bone's own space.</summary>
        public Quaternion weightRotLocal = Quaternion.identity;
        public Vector3 weightPosLocal;
        /// <summary>The weapon bone before the weight and after it, world space (checks).</summary>
        public Pose calmPose = Pose.identity, heavyPose = Pose.identity;

        // ---- the hand work of a roster gun (bolt, cylinder, feed cover), written by LR2RosterMotion for the soldier looked through
        /// <summary>Frame the script wrote this in; older values are not applied.</summary>
        public int scriptFrame = -10;
        /// <summary>Degrees the gun turns about a point just behind the grip: x muzzle up, z roll (positive tips its top to the left).</summary>
        public Vector3 scriptTurn;
        /// <summary>Metres in the gun's own frame the gun is moved while it is worked on.</summary>
        public Vector3 scriptMove;
        /// <summary>Metres in the gun's own frame (right, up, ahead) added to where the hands go.</summary>
        public Vector3 scriptLeft, scriptRight;

        // ---- diagnostics (the aim audit reads them)
        /// <summary>Last correction in metres, world space, before the weight.</summary>
        public Vector3 lastCorrection;
        public float lastWeight;
        /// <summary>Swing the later layers added this frame, degrees, before it was scaled.</summary>
        public float lastSwingDeg;
        /// <summary>Roll about the aim axis the later layers added this frame, degrees (kept).</summary>
        public float lastTwistDeg;
    }

    /// <summary>First half: placed right after the ADS layer in the runtime profile.</summary>
    public class SightPivotCacheSettings : FPSAnimatorLayerSettings
    {
        [System.NonSerialized] public SightPivotLink link;
        public KRigElement weaponIkBone = new KRigElement(-1, FPSANames.IkWeaponBone);
        public KRigElement aimTargetBone = new KRigElement(-1, "Camera");

        public override IAnimationLayerJob CreateAnimationJob()
        {
            return new SightPivotCacheJob();
        }
    }

    /// <summary>Second half: placed before the IK layer in the runtime profile.</summary>
    public class SightPivotApplySettings : FPSAnimatorLayerSettings
    {
        [System.NonSerialized] public SightPivotLink link;
        public KRigElement weaponIkBone = new KRigElement(-1, FPSANames.IkWeaponBone);
        public KRigElement aimTargetBone = new KRigElement(-1, "Camera");

        public override IAnimationLayerJob CreateAnimationJob()
        {
            return new SightPivotApplyJob();
        }
    }

    public struct SightPivotCacheJob : IAnimationJob, IAnimationLayerJob
    {
        private LR2.Core.JobRef<SightPivotCacheSettings> _settingsRef;
        private SightPivotCacheSettings _settings { get => _settingsRef.Value; set => _settingsRef = LR2.Core.JobRef<SightPivotCacheSettings>.Of(value); }
        private LR2.Core.JobRef<SightPivotLink> _linkRef;
        private SightPivotLink _link { get => _linkRef.Value; set => _linkRef = LR2.Core.JobRef<SightPivotLink>.Of(value); }
        private LayerJobData _jobData;
        private LR2.Core.JobRef<Transform> _weaponIkBoneRef;
        private Transform _weaponIkBone { get => _weaponIkBoneRef.Value; set => _weaponIkBoneRef = LR2.Core.JobRef<Transform>.Of(value); }
        private TransformStreamHandle _weaponHandle;
        private TransformStreamHandle _aimHandle;
        private bool _bound;

        public void ProcessAnimation(AnimationStream stream)
        {
            var link = _link;
            if (!_bound || link == null) return;
            link.cached = false;
            if (!link.hasPivot || link.strength <= 0f) return;

            Vector3 wp = _weaponHandle.GetPosition(stream);
            Quaternion wr = _weaponHandle.GetRotation(stream);
            Vector3 cp = _aimHandle.GetPosition(stream);
            Quaternion inv = Quaternion.Inverse(_aimHandle.GetRotation(stream));

            link.pivotRel = inv * (wp + wr * link.pivotLocal - cp);
            link.axisRel = inv * (wr * link.axisLocal);
            link.rotRel = inv * wr;
            link.cached = true;
        }

        public void ProcessRootMotion(AnimationStream stream)
        {
        }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            _settings = (SightPivotCacheSettings) settings;
            _link = _settings.link;
            _jobData = jobData;
            _bound = false;
            if (jobData.rigComponent == null || jobData.animator == null) return;

            _weaponIkBone = jobData.rigComponent.GetRigTransform(_settings.weaponIkBone);
            var aimTarget = jobData.rigComponent.GetRigTransform(_settings.aimTargetBone);
            if (_weaponIkBone == null || aimTarget == null) return;

            _weaponHandle = jobData.animator.BindStreamTransform(_weaponIkBone);
            _aimHandle = jobData.animator.BindStreamTransform(aimTarget);
            _bound = true;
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
            // Main thread. The gun is rigid with the weapon IK bone, so the sight centre has one fixed place in that
            // bone's space; it is read again every frame because the active sight can change (sight swap, canted aim).
            var link = _link;
            if (link != null)
            {
                var ap = link.aimPoint;
                if (_bound && ap != null && _weaponIkBone != null)
                {
                    Quaternion inv = Quaternion.Inverse(_weaponIkBone.rotation);
                    Vector3 fwd = ap.forward;
                    link.pivotLocal = inv * (ap.position + fwd * link.pivotDistance - _weaponIkBone.position);
                    link.axisLocal = inv * fwd;
                    link.upLocal = inv * ap.up;
                    link.hasPivot = true;
                }
                else
                {
                    link.hasPivot = false;
                }
            }

            _jobData.weight = weight;
            playable.SetJobData(this);
        }

        public void LateUpdate()
        {
        }

        public void Destroy()
        {
        }
    }

    public struct SightPivotApplyJob : IAnimationJob, IAnimationLayerJob
    {
        private LR2.Core.JobRef<SightPivotApplySettings> _settingsRef;
        private SightPivotApplySettings _settings { get => _settingsRef.Value; set => _settingsRef = LR2.Core.JobRef<SightPivotApplySettings>.Of(value); }
        private LR2.Core.JobRef<SightPivotLink> _linkRef;
        private SightPivotLink _link { get => _linkRef.Value; set => _linkRef = LR2.Core.JobRef<SightPivotLink>.Of(value); }
        private LayerJobData _jobData;
        private TransformStreamHandle _weaponHandle;
        private TransformStreamHandle _aimHandle;
        private TransformStreamHandle _leftHandHandle;   // B321
        private bool _leftBound;
        private TransformStreamHandle _rightHandHandle;
        private bool _rightBound, _scriptOn;
        private TransformStreamHandle _collarHandle, _shoulderHandle;  // B354: left collar bone and the joint of the upper arm
        private bool _shoulderBound;
        private int _aimingWeightIndex;
        private float _easedWeight;
        private bool _bound;
        private bool _keepRecoil;
        private Quaternion _recoilRot;
        private Vector3 _recoilPos;

        private const float ButtBehindGrip = 0.18f;   // the shoulder end of the stock, metres behind the weapon bone
        private const float HipReach = 0.35f;         // distance at which the kick's screen angles are measured at the hip

        public void ProcessAnimation(AnimationStream stream)
        {
            if (!_bound || _link == null) return;
            // B274: the jump of the gun under a round is what the user wants to see ("the player's one feels fake, i think the
            // current one deviates too much from kinemation"), so it is taken off before the pivot puts the sight back in front of
            // the eye and goes on again after that. Everybody's gun then jumps the same way, through his own eyes and in the killcam.
            if (_keepRecoil)
            {
                Quaternion calm = _weaponHandle.GetRotation(stream) * Quaternion.Inverse(_recoilRot);
                _weaponHandle.SetPosition(stream, _weaponHandle.GetPosition(stream) - calm * _recoilPos);
                _weaponHandle.SetRotation(stream, calm);
            }
            HoldSight(stream);
            Kick(stream);
            if (_keepRecoil)
            {
                Quaternion calm = _weaponHandle.GetRotation(stream);
                _weaponHandle.SetPosition(stream, _weaponHandle.GetPosition(stream) + calm * _recoilPos);
                _weaponHandle.SetRotation(stream, calm * _recoilRot);
            }
            Weigh(stream);
            SupportHand(stream);
            Script(stream);
        }

        /// <summary>B354: the sprint clip swings the left shoulder forward and up beside the eye, where the sleeve would cover a quarter of the
        /// screen. While the gun is carried in view the collar bone keeps the joint under and behind the eye; the arm is solved after this.</summary>
        private void LowerShoulder(AnimationStream stream, Quaternion look, Vector3 eye, float weight)
        {
            Vector3 collar = _collarHandle.GetPosition(stream), joint = _shoulderHandle.GetPosition(stream);
            Vector3 rel = Quaternion.Inverse(look) * (joint - eye), want = LR2GunWeight.ShoulderLimit;
            rel.y = Mathf.Min(rel.y, want.y);
            rel.z = Mathf.Min(rel.z, want.z);
            Quaternion turn = Quaternion.FromToRotation(joint - collar, eye + look * rel - collar);
            turn.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle < 0.05f || float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return;
            turn = Quaternion.AngleAxis(Mathf.Min(angle, LR2GunWeight.ShoulderTurn) * weight, axis);
            _collarHandle.SetRotation(stream, turn * _collarHandle.GetRotation(stream));
        }

        /// <summary>B354: the last thing done to the gun. Kept in the space of the weapon bone, because the body springs still move the bone
        /// after this layer, and the line of the round has to be read without the weight (LR2Firearm.WithoutWeight).</summary>
        private void Weigh(AnimationStream stream)
        {
            var link = _link;
            link.weightRotLocal = Quaternion.identity;
            link.weightPosLocal = Vector3.zero;
            if (!link.kickOn || (link.weightMove == Vector3.zero && link.weightTurn == Vector3.zero && link.weightCarry <= 0f)) return;
            Vector3 wp = _weaponHandle.GetPosition(stream);
            Quaternion wr = _weaponHandle.GetRotation(stream), cr = link.weightLook;
            Vector3 bore = link.hasPivot ? wr * link.axisLocal : cr * Vector3.forward;
            Vector3 pivot = wp - bore * ButtBehindGrip;
            Quaternion turn = cr * Quaternion.Euler(-link.weightTurn.x, link.weightTurn.y, link.weightTurn.z) * Quaternion.Inverse(cr);
            Vector3 to = pivot + turn * (wp - pivot);
            if (link.weightCarry > 0f)
            {
                Vector3 cp = _aimHandle.GetPosition(stream), rel = Quaternion.Inverse(cr) * (to - cp);
                Vector3 swing = Vector3.ClampMagnitude(rel - LR2GunWeight.ClipPlace, 0.15f) * LR2GunWeight.CarrySwing;
                to = cp + cr * Vector3.Lerp(rel, LR2GunWeight.CarryPlace + swing, link.weightCarry);
                if (_shoulderBound) LowerShoulder(stream, cr, cp, link.weightCarry);
            }
            to += cr * link.weightMove;
            _weaponHandle.SetPosition(stream, to);
            _weaponHandle.SetRotation(stream, turn * wr);
            Quaternion inv = Quaternion.Inverse(wr);
            link.weightRotLocal = inv * turn * wr;
            link.weightPosLocal = inv * (to - wp);
            link.calmPose = new Pose(wp, wr);
            link.heavyPose = new Pose(to, turn * wr);
        }

        /// <summary>
        /// B321 (user 12-18 07:24: "the svd iron sights may have some issues too"): on the SVD the thumb of the hand on the
        /// handguard stood in the lower left of the rear ring (hud32 and hud44 pictures, `sights` part). The target of the left
        /// hand (IK LeftHand, a child of the weapon bone) slides along the handguard before the arms are solved, so the hand
        /// holds the gun further forward and lower. The gun itself does not move.
        /// </summary>
        private void SupportHand(AnimationStream stream)
        {
            var link = _link;
            if (!_leftBound || !link.hasPivot || link.supportWeight <= 0f || link.supportShift == Vector2.zero) return;
            float w = Mathf.Clamp01(link.supportWeight * _jobData.weight);
            Quaternion wr = _weaponHandle.GetRotation(stream);
            Vector3 fwd = (wr * link.axisLocal).normalized;
            Vector3 up = Vector3.ProjectOnPlane(wr * link.upLocal, fwd).normalized;
            Vector3 p = _leftHandHandle.GetPosition(stream);
            _leftHandHandle.SetPosition(stream, p + (fwd * link.supportShift.x + up * link.supportShift.y) * w);
        }

        /// <summary>The scripted hand work: the gun tilts toward the working hand and the hands move along their curve.</summary>
        private void Script(AnimationStream stream)
        {
            var link = _link;
            if (!_scriptOn || !link.hasPivot) return;
            Vector3 wp = _weaponHandle.GetPosition(stream);
            Quaternion wr = _weaponHandle.GetRotation(stream);
            Vector3 fwd = (wr * link.axisLocal).normalized;
            Vector3 up = Vector3.ProjectOnPlane(wr * link.upLocal, fwd).normalized;
            Vector3 right = Vector3.Cross(up, fwd);
            Quaternion turn = Quaternion.AngleAxis(link.scriptTurn.z, fwd) * Quaternion.AngleAxis(-link.scriptTurn.x, right);
            Vector3 pivot = wp - fwd * 0.05f;
            Vector3 m = link.scriptMove;
            _weaponHandle.SetPosition(stream, pivot + turn * (wp - pivot) + right * m.x + up * m.y + fwd * m.z);
            _weaponHandle.SetRotation(stream, turn * wr);
            Vector3 f2 = turn * fwd, u2 = turn * up, r2 = turn * right;
            Vector3 l = link.scriptLeft, r = link.scriptRight;
            if (_leftBound && l != Vector3.zero)
                _leftHandHandle.SetPosition(stream, _leftHandHandle.GetPosition(stream) + r2 * l.x + u2 * l.y + f2 * l.z);
            if (_rightBound && r != Vector3.zero)
                _rightHandHandle.SetPosition(stream, _rightHandHandle.GetPosition(stream) + r2 * r.x + u2 * r.y + f2 * r.z);
        }

        /// <summary>
        /// B251: the kick of the gun. It comes after <see cref="HoldSight"/>, which takes nearly every other motion out of the
        /// sight, and moves the sight on purpose: up and back with each round. While aiming the gun turns about the sight
        /// centre, from the hip about the shoulder. The arms are solved after this layer, so the hands go with the gun.
        /// </summary>
        private void Kick(AnimationStream stream)
        {
            var link = _link;
            link.kickTurnWorld = Quaternion.identity;
            if (!link.kickOn) return;
            Vector3 wp = _weaponHandle.GetPosition(stream);
            Quaternion wr = _weaponHandle.GetRotation(stream);
            Vector3 cp = _aimHandle.GetPosition(stream);
            Quaternion cr = _aimHandle.GetRotation(stream);

            float ads = link.hasPivot ? Mathf.Clamp01(_easedWeight * _jobData.weight) : 0f;
            Vector3 bore = link.hasPivot ? wr * link.axisLocal : cr * Vector3.forward;
            Vector3 pivot = wp - bore * ButtBehindGrip;
            float reach = HipReach;
            if (link.hasPivot)
            {
                Vector3 sight = wp + wr * link.pivotLocal;
                float sightReach = Mathf.Max(0.06f, (Quaternion.Inverse(cr) * (sight - cp)).z);
                pivot = Vector3.Lerp(pivot, sight, ads);
                reach = Mathf.Lerp(HipReach, sightReach, ads);
            }

            Quaternion turn = cr * Quaternion.Euler(-link.kickTurn.x, link.kickTurn.y, link.kickTurn.z) * Quaternion.Inverse(cr);
            Vector3 move = cr * new Vector3(
                Mathf.Tan(link.kickAngles.x * Mathf.Deg2Rad) * reach,
                Mathf.Tan(link.kickAngles.y * Mathf.Deg2Rad) * reach, 0f) - bore * link.kickBack;
            _weaponHandle.SetPosition(stream, pivot + turn * (wp - pivot) + move);
            _weaponHandle.SetRotation(stream, turn * wr);
            link.kickTurnWorld = turn;
        }

        private void HoldSight(AnimationStream stream)
        {
            var link = _link;
            if (!link.cached)
            {
                link.lastWeight = 0f;
                return;
            }

            float w = Mathf.Clamp01(_easedWeight * _jobData.weight * link.strength);
            if (w <= 0.0005f)
            {
                link.lastWeight = 0f;
                return;
            }

            Vector3 wp = _weaponHandle.GetPosition(stream);
            Quaternion wr = _weaponHandle.GetRotation(stream);
            Vector3 cp = _aimHandle.GetPosition(stream);
            Quaternion cr = _aimHandle.GetRotation(stream);

            // The rotation the later layers added, in Camera-bone space (a turn that moved the camera and the gun together
            // is not in it), split into the roll about the aim axis and the swing of that axis.
            float swingKeep = Mathf.Clamp01(link.swingKeep);
            Vector3 axisCam = link.axisRel;
            float axisLen = axisCam.magnitude;
            if (swingKeep < 0.999f && axisLen > 1e-5f)
            {
                axisCam /= axisLen;
                Quaternion relNow = Quaternion.Inverse(cr) * wr;
                Quaternion added = relNow * Quaternion.Inverse(link.rotRel);
                if (added.w < 0f) added = new Quaternion(-added.x, -added.y, -added.z, -added.w);
                float along = added.x * axisCam.x + added.y * axisCam.y + added.z * axisCam.z;
                var twist = new Quaternion(axisCam.x * along, axisCam.y * along, axisCam.z * along, added.w);
                float twistLen = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
                if (twistLen > 1e-6f)
                {
                    float k = 1f / twistLen;
                    twist = new Quaternion(twist.x * k, twist.y * k, twist.z * k, twist.w * k);
                    Quaternion swing = added * Quaternion.Inverse(twist);
                    link.lastSwingDeg = Quaternion.Angle(Quaternion.identity, swing);
                    link.lastTwistDeg = Quaternion.Angle(Quaternion.identity, twist);
                    Quaternion kept = Quaternion.Slerp(Quaternion.identity, swing, swingKeep) * twist;
                    Quaternion target = cr * (kept * link.rotRel);
                    wr = Quaternion.Slerp(wr, target, w);
                    _weaponHandle.SetRotation(stream, wr);
                }
            }
            else
            {
                // nothing is taken out of the swing in this frame: the trace must not keep the last frame's numbers
                // (Gemini's review of 929d9d3, finding 5)
                link.lastSwingDeg = 0f;
                link.lastTwistDeg = 0f;
            }

            Vector3 now = wp + wr * link.pivotLocal;
            Vector3 want = cp + cr * link.pivotRel;
            Vector3 d = want - now;

            // Motion along the bore does not move the sight off the line of sight: leave it (the kick toward the eye).
            Vector3 axis = cr * link.axisRel;
            float len = axis.magnitude;
            if (len > 1e-5f)
            {
                axis /= len;
                d -= axis * (Vector3.Dot(d, axis) * Mathf.Clamp01(link.axialKeep));
            }

            _weaponHandle.SetPosition(stream, wp + d * w);
            link.lastCorrection = d;
            link.lastWeight = w;
        }

        public void ProcessRootMotion(AnimationStream stream)
        {
        }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            _settings = (SightPivotApplySettings) settings;
            _link = _settings.link;
            _jobData = jobData;
            _bound = false;
            _easedWeight = 0f;
            if (jobData.rigComponent == null || jobData.animator == null || jobData.inputController == null) return;

            var weaponIkBone = jobData.rigComponent.GetRigTransform(_settings.weaponIkBone);
            var aimTarget = jobData.rigComponent.GetRigTransform(_settings.aimTargetBone);
            if (weaponIkBone == null || aimTarget == null) return;

            _weaponHandle = jobData.animator.BindStreamTransform(weaponIkBone);
            _aimHandle = jobData.animator.BindStreamTransform(aimTarget);
            _aimingWeightIndex = jobData.inputController.GetPropertyIndex(FPSANames.AimingWeight);
            _leftBound = false;
            var leftIk = jobData.rigComponent.GetRigTransform(new KRigElement(-1, FPSANames.IkLeftHand));
            if (leftIk != null)
            {
                _leftHandHandle = jobData.animator.BindStreamTransform(leftIk);
                _leftBound = true;
            }
            _rightBound = false;
            var rightIk = jobData.rigComponent.GetRigTransform(new KRigElement(-1, FPSANames.IkRightHand));
            if (rightIk != null)
            {
                _rightHandHandle = jobData.animator.BindStreamTransform(rightIk);
                _rightBound = true;
            }
            _shoulderBound = false;
            var collar = LR2.Characters.LR2Bones.Get(jobData.animator, HumanBodyBones.LeftShoulder);
            var joint = LR2.Characters.LR2Bones.Get(jobData.animator, HumanBodyBones.LeftUpperArm);
            if (collar != null && joint != null)
            {
                _collarHandle = jobData.animator.BindStreamTransform(collar);
                _shoulderHandle = jobData.animator.BindStreamTransform(joint);
                _shoulderBound = true;
            }
            _bound = true;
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
            // Main thread, after the ADS layer of the same pass wrote this frame's AimingWeight (layers update in list order).
            float eased = 0f;
            if (_bound)
            {
                float aw = Mathf.Clamp01(_jobData.inputController.GetValue<float>(_aimingWeightIndex));
                var ads = _link != null ? _link.ads : null;
                eased = ads != null ? KCurves.Ease(0f, 1f, aw, ads.aimingEaseMode) : aw;
            }

            if (_link != null && _link.kickOn && Time.frameCount - _link.kickFrame > 1) _link.kickOn = false;
            ReadRecoil();
            _scriptOn = _link != null && Time.frameCount - _link.scriptFrame <= 1;
            _easedWeight = eased;
            _jobData.weight = weight;
            playable.SetJobData(this);
        }

        /// <summary>The recoil the additive layer of this same pass has just been given (it comes earlier in the list), times its weight.</summary>
        private void ReadRecoil()
        {
            _keepRecoil = false;
            var link = _link;
            if (link == null) return;
            link.recoilRot = Quaternion.identity;
            link.recoilPos = Vector3.zero;
            if (!_bound || link.recoil == null || link.recoil.RecoilData == null || link.additive == null) return;
            float weight = link.additive.alpha;
            foreach (var blend in link.additive.curveBlending)
                weight *= Mathf.Lerp(blend.clampMin, 1f, blend.ComputeBlendValue(_jobData.inputController, _jobData.playablesController));
            weight = Mathf.Clamp01(weight);
            link.recoilRot = _recoilRot = Quaternion.Slerp(Quaternion.identity, link.recoil.OutRot, weight);
            link.recoilPos = _recoilPos = link.recoil.OutLoc * weight;
            _keepRecoil = weight > 0f;
        }

        public void LateUpdate()
        {
        }

        public void Destroy()
        {
        }
    }
}
