using System;
using System.Globalization;
using System.IO;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using LR2.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LR2.Weapons
{
    /// <summary>
    /// User 12-24 ("F to melee"): the stab of the pack happens below the picture; the player saw the blade for one frame. This is the way of the
    /// knife in the space of the eye: how it is held, and how it is drawn back and driven through the middle of the view. Metres and seconds,
    /// place of the handle (x right, y up, z ahead) and where the blade points. The contact is at <see cref="Contact"/>, where the strike is tested.
    /// </summary>
    public static class LR2KnifeWay
    {
        /// <summary><c>-lr2NoKnifeWay</c>: the knife stays where the animations of the pack hold it.</summary>
        public static readonly bool Enabled = !LR2RunFlags.HasFlag("-lr2NoKnifeWay");
        public const float Contact = 0.154f, Seconds = 0.46f;

        public static readonly Vector3 HeldAt = new Vector3(0.135f, -0.135f, 0.32f), HeldBlade = new Vector3(-0.65f, 0.65f, 0.40f);
        /// <summary>Degrees the hand turns on round the blade, after the wrist was made as straight as it goes.</summary>
        public const float HeldRoll = 0f;
        /// <summary>Where the animations of the pack hold the knife at rest; what they add to it (steps, sway, raising, sprint) is kept.</summary>
        public static readonly Vector3 PackAt = new Vector3(0.131f, -0.130f, 0.221f);
        /// <summary>The elbow a relaxed arm would have: the wrist is kept as straight as the grip allows.</summary>
        public static readonly Vector3 Elbow = new Vector3(0.27f, -0.30f, 0.06f);
        /// <summary>The side the elbow bends to: right and down. Left to the pack it turned up in front of the eye.</summary>
        public static readonly Vector3 ElbowSide = new Vector3(0.45f, -0.60f, 0.00f);
        // the knife sinks this far while it is put away after a stab. With the way down of the pack as well it was out of the picture for
        // four frames before the rifle came
        public static readonly Vector3 Away = LR2RunFlags.HasFlag("-lr2NoKnifeDrive") ? new Vector3(0.03f, -0.26f, -0.04f) : new Vector3(0.02f, -0.08f, -0.03f);

        // 12-28: a strike, not a knife held up: in the picture from its first frame, pulled further back, driven past the point of contact
        // with the whole arm, stopped there for a moment and torn out. Contact at the same time. -lr2NoKnifeDrive: the way before
        private static readonly bool Drives = !LR2RunFlags.HasFlag("-lr2NoKnifeDrive");
        // must stand before the ways: they are made in the order of this file
        internal static readonly bool Rage = Drives && !LR2RunFlags.HasFlag("-lr2NoKnifeRage");

        // (-lr2NoKnifeSeen: drawn back beside the shoulder, out of the picture, and the hands were empty for eight frames)
        internal static readonly bool Seen = !LR2RunFlags.HasFlag("-lr2NoKnifeSeen");
        /// <summary>Out of the lower right, drawn back beside the shoulder, through the middle, out to the lower left.</summary>
        private static readonly Way Stab = Drawn(Seen);
        /// <summary>Lying, the drawn knife starts beside the shoulder, as before <see cref="Seen"/>: from the higher place the right hand moved
        /// 23 cm in the frame it came out (13 cm from this one) and turned 8 degrees more against the gun.</summary>
        private static readonly Way StabLying = Drawn(false);
        // Owner 12-30: "The knife anim is also horrible, needs more intensity." Cocked high beside the ear, driven straight and deep with the whole
        // arm so that the forearm does not lie across the picture, twisted in the wound, torn out. Contact at the same time.
        // -lr2NoKnifeRage: the way of 12-28
        private static Way Drawn(bool seen) => Rage && seen
            ? new Way(
                0.000f, 0.165f, -0.020f, 0.360f, -0.45f, 0.72f, 0.52f, 0f,
                0.060f, 0.225f, 0.045f, 0.255f, -0.16f, 0.52f, 0.84f, -12f,
                0.108f, 0.165f, 0.010f, 0.330f, -0.10f, 0.30f, 0.95f, -6f,
                0.154f, 0.058f, -0.108f, 0.500f, -0.10f, 0.32f, 0.94f, 0f,
                0.182f, 0.030f, -0.128f, 0.550f, -0.12f, 0.26f, 0.96f, 22f,
                0.222f, 0.026f, -0.142f, 0.540f, -0.18f, 0.28f, 0.94f, 42f,
                0.280f, 0.105f, -0.095f, 0.330f, -0.42f, 0.42f, 0.80f, 10f,
                0.345f, 0.215f, -0.185f, 0.270f, -0.50f, 0.55f, 0.67f, 0f,
                0.460f, 0.150f, -0.235f, 0.290f, -0.50f, 0.42f, 0.76f, 0f)
            : Drives
            ? new Way(
                0.000f, seen ? 0.110f : 0.205f, seen ? 0.010f : -0.165f, seen ? 0.400f : 0.270f, -0.30f, 0.60f, 0.74f, 0f,
                0.062f, seen ? 0.180f : 0.245f, seen ? -0.020f : -0.090f, seen ? 0.320f : 0.205f, -0.14f, 0.66f, 0.74f, 0f,
                0.154f, 0.045f, -0.085f, 0.360f, 0.10f, 0.42f, 0.90f, 0f,
                0.188f, -0.012f, -0.100f, 0.392f, -0.14f, 0.32f, 0.94f, 0f,
                0.245f, -0.008f, -0.106f, 0.378f, -0.16f, 0.32f, 0.93f, 0f,
                0.335f, -0.085f, -0.170f, 0.320f, -0.55f, 0.35f, 0.76f, 0f,
                0.460f, -0.050f, -0.235f, 0.290f, -0.50f, 0.35f, 0.79f, 0f)
            : new Way(
                0.000f, 0.270f, -0.270f, 0.220f, -0.30f, 0.60f, 0.74f, 0f,
                0.070f, 0.225f, -0.115f, 0.230f, -0.20f, 0.62f, 0.76f, 0f,
                0.154f, 0.045f, -0.085f, 0.360f, 0.10f, 0.42f, 0.90f, 0f,
                0.205f, 0.005f, -0.100f, 0.370f, -0.12f, 0.36f, 0.93f, 0f,
                0.300f, -0.045f, -0.170f, 0.330f, -0.50f, 0.35f, 0.79f, 0f,
                0.430f, -0.020f, -0.300f, 0.280f, -0.50f, 0.35f, 0.79f, 0f);
        /// <summary>With the knife already in the hand the way begins and ends at the held place.</summary>
        private static readonly Way FromHeld = Rage
            ? new Way(
                0.000f, 0.135f, -0.135f, 0.320f, -0.65f, 0.65f, 0.40f, 0f,
                0.062f, 0.225f, 0.035f, 0.245f, -0.16f, 0.52f, 0.84f, -12f,
                0.108f, 0.165f, 0.005f, 0.330f, -0.10f, 0.30f, 0.95f, -6f,
                0.154f, 0.058f, -0.108f, 0.500f, -0.10f, 0.32f, 0.94f, 0f,
                0.182f, 0.030f, -0.128f, 0.550f, -0.12f, 0.26f, 0.96f, 22f,
                0.222f, 0.026f, -0.142f, 0.540f, -0.18f, 0.28f, 0.94f, 42f,
                0.280f, 0.105f, -0.095f, 0.330f, -0.42f, 0.42f, 0.80f, 10f,
                0.360f, 0.165f, -0.130f, 0.300f, -0.60f, 0.60f, 0.53f, 0f,
                0.460f, 0.135f, -0.135f, 0.320f, -0.65f, 0.65f, 0.40f, 0f)
            : Drives
            ? new Way(
                0.000f, 0.135f, -0.135f, 0.320f, -0.65f, 0.65f, 0.40f, 0f,
                0.066f, 0.245f, -0.090f, 0.205f, -0.14f, 0.66f, 0.74f, 0f,
                0.154f, 0.045f, -0.085f, 0.360f, 0.10f, 0.42f, 0.90f, 0f,
                0.188f, -0.012f, -0.100f, 0.392f, -0.14f, 0.32f, 0.94f, 0f,
                0.245f, -0.008f, -0.106f, 0.378f, -0.16f, 0.32f, 0.93f, 0f,
                0.330f, -0.020f, -0.165f, 0.330f, -0.50f, 0.42f, 0.76f, 0f,
                0.460f, 0.135f, -0.135f, 0.320f, -0.65f, 0.65f, 0.40f, 0f)
            : new Way(
                0.000f, 0.135f, -0.135f, 0.320f, -0.65f, 0.65f, 0.40f, 0f,
                0.075f, 0.225f, -0.115f, 0.230f, -0.20f, 0.62f, 0.76f, 0f,
                0.154f, 0.045f, -0.085f, 0.360f, 0.10f, 0.42f, 0.90f, 0f,
                0.205f, 0.005f, -0.100f, 0.370f, -0.12f, 0.36f, 0.93f, 0f,
                0.300f, 0.020f, -0.160f, 0.330f, -0.45f, 0.45f, 0.77f, 0f,
                0.460f, 0.135f, -0.135f, 0.320f, -0.65f, 0.65f, 0.40f, 0f);

        // The hand is rolled round the blade towards the line from an elbow to the knife. At the start of a drawn stab that line lies almost along
        // the blade from the elbow below, and the knife rolled 95 degrees in one frame as it appeared: there the roll is read from a point to its right
        private static readonly Vector3 FirstElbow = new Vector3(0.45f, -0.20f, 0.25f);
        public static Vector3 RollElbow(float t, bool drawn) => Drives && drawn ? Vector3.Lerp(FirstElbow, Elbow, Mathf.SmoothStep(0f, 1f, (t - 0.10f) / 0.08f)) : Elbow;

        public static void At(float t, bool drawn, bool lying, out Vector3 place, out Vector3 blade, out float roll) =>
            (s_tried ?? (drawn ? lying ? StabLying : Stab : FromHeld)).At(t, out place, out blade, out roll);

        public static void Held(out Vector3 place, out Vector3 blade, out float roll)
        {
            place = HeldAt; blade = HeldBlade; roll = HeldRoll;
            s_tried?.At(100f, out place, out blade, out roll);
        }

        // for trying ways out without a build: -lr2KnifePoses <file>, eight numbers a line; the last line is also how it is held
        private static readonly Way s_tried = Try();
        private static Way Try()
        {
            string file = LR2.World.LR2PresenterProbe.Arg("-lr2KnifePoses");
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            var words = File.ReadAllText(file).Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries);
            return new Way(Array.ConvertAll(words, w => float.Parse(w, CultureInfo.InvariantCulture)));
        }

        private sealed class Way
        {
            private readonly AnimationCurve[] _c = new AnimationCurve[7];

            public Way(params float[] numbers)
            {
                int n = numbers.Length / 8;
                for (int c = 0; c < 7; c++)
                {
                    float V(int i) => numbers[i * 8 + 1 + c];
                    float T(int i) => numbers[i * 8];
                    var keys = new Keyframe[n];
                    for (int i = 0; i < n; i++)
                    {
                        // no overshoot: a place where the way turns round is flat
                        float slope = 0f;
                        if (i > 0 && i < n - 1)
                        {
                            float a = (V(i) - V(i - 1)) / (T(i) - T(i - 1)), b = (V(i + 1) - V(i)) / (T(i + 1) - T(i));
                            if (a * b > 0f) slope = 2f * a * b / (a + b);
                        }
                        keys[i] = new Keyframe(T(i), V(i), slope, slope);
                    }
                    _c[c] = new AnimationCurve(keys);
                }
            }

            public void At(float t, out Vector3 place, out Vector3 blade, out float roll)
            {
                place = new Vector3(_c[0].Evaluate(t), _c[1].Evaluate(t), _c[2].Evaluate(t));
                blade = new Vector3(_c[3].Evaluate(t), _c[4].Evaluate(t), _c[5].Evaluate(t)).normalized;
                roll = _c[6].Evaluate(t);
            }
        }
    }

    /// <summary>What the knife and its layer share. Written by the knife before the animation graph runs.</summary>
    public sealed class LR2KnifeLink
    {
        public Vector3 place, blade = Vector3.forward;
        public Vector3 elbow = LR2KnifeWay.Elbow;       // the point the roll of the hand is read from
        public float roll;
        /// <summary>How much of what the animations of the pack add to their held place is kept (1 at rest, 0 in a stab).</summary>
        public float keep = 1f;
        /// <summary>Crawling, the driver's eye bone is tipped over with the body and the picture is not: by this much the way is laid into the
        /// picture, <see cref="view"/>, instead. 0 = the bone, as always.</summary>
        public float toView;
        public Quaternion view = Quaternion.identity;
        /// <summary>Where he looks. The driver's eye bone keeps the turn it had to the head when the Animator was last bound: on the first
        /// quick knife of a life that was the turn of the rifle's hold, 41 degrees aside, and fist and sleeve stood 12 cm too high and too big.</summary>
        public Quaternion look = Quaternion.identity;
        public bool looks;
        // ---- for checks
        public Vector3 wrist, shoulder, eyeOff;
        public float bend, stretch;
    }

    public class LR2KnifeSettings : FPSAnimatorLayerSettings
    {
        [NonSerialized] public LR2KnifeLink link;

        public override IAnimationLayerJob CreateAnimationJob()
        {
            return new LR2KnifeJob();
        }
    }

    /// <summary>The last layer before the arms are solved: puts the knife where <see cref="LR2KnifeWay"/> wants it. The left hand stays where it is.</summary>
    public struct LR2KnifeJob : IAnimationJob, IAnimationLayerJob
    {
        private JobRef<LR2KnifeSettings> _settingsRef;
        private LR2KnifeSettings _settings { get => _settingsRef.Value; set => _settingsRef = JobRef<LR2KnifeSettings>.Of(value); }
        private JobRef<LR2KnifeLink> _linkRef;
        private LR2KnifeLink _link { get => _linkRef.Value; set => _linkRef = JobRef<LR2KnifeLink>.Of(value); }
        private LayerJobData _jobData;
        private TransformStreamHandle _knife, _eye, _right, _left, _shoulder, _elbow;
        private Vector3 _alongHand;     // the way of the lower arm, in the space of the hand, when the wrist is straight
        private float _arm;
        private bool _bound;

        public void ProcessAnimation(AnimationStream stream)
        {
            var link = _link;
            float w = _jobData.weight;
            if (!_bound || link == null || w <= 0f) return;
            Vector3 kp = _knife.GetPosition(stream), ep = _eye.GetPosition(stream);
            Quaternion kr = _knife.GetRotation(stream), er = _eye.GetRotation(stream), toKnife = Quaternion.Inverse(kr);
            link.eyeOff = (Quaternion.Inverse(link.look) * er).eulerAngles;
            if (link.looks) er = link.look;
            Vector3 lp = _left.GetPosition(stream);
            Quaternion lr = _left.GetRotation(stream);
            Vector3 wristOn = toKnife * (_right.GetPosition(stream) - kp), handOn = toKnife * _right.GetRotation(stream) * _alongHand;

            Vector3 place = link.place + (Quaternion.Inverse(er) * (kp - ep) - LR2KnifeWay.PackAt) * link.keep;
            if (link.toView > 0f) er = Quaternion.Slerp(er, link.view, link.toView);
            // the blade is the up axis of the knife; round it the hand is turned until the wrist is as straight as this grip allows
            Vector3 lower = place - link.elbow, hand = Vector3.ProjectOnPlane(handOn, Vector3.up), arm = Vector3.ProjectOnPlane(lower, link.blade);
            if (hand.sqrMagnitude < 1e-6f || arm.sqrMagnitude < 1e-6f) return;
            Quaternion turn = Quaternion.AngleAxis(link.roll, link.blade) * Quaternion.LookRotation(arm, link.blade) * Quaternion.Inverse(Quaternion.LookRotation(hand, Vector3.up));

            Vector3 to = ep + er * place;
            turn = er * turn;
            // never farther than the arm reaches
            Vector3 joint = _shoulder.GetPosition(stream), wrist = to + turn * wristOn, reach = wrist - joint;
            float far = reach.magnitude, most = 0.97f * _arm;
            if (far > most && far > 1e-4f) to -= reach * (1f - most / far);

            _knife.SetPosition(stream, Vector3.Lerp(kp, to, w));
            _knife.SetRotation(stream, Quaternion.Slerp(kr, turn, w));
            _left.SetPosition(stream, lp);
            _left.SetRotation(stream, lr);
            _elbow.SetPosition(stream, Vector3.Lerp(_elbow.GetPosition(stream), ep + er * LR2KnifeWay.ElbowSide, w));

            link.stretch = far / Mathf.Max(0.01f, _arm);
            link.bend = Vector3.Angle(Quaternion.Inverse(er) * (turn * handOn), lower);
            link.wrist = Quaternion.Inverse(er) * (wrist - ep);
            link.shoulder = Quaternion.Inverse(er) * (joint - ep);
        }

        public void ProcessRootMotion(AnimationStream stream)
        {
        }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            _settings = (LR2KnifeSettings) settings;
            _link = _settings.link;
            _jobData = jobData;
            _bound = false;
            if (jobData.rigComponent == null || jobData.animator == null) return;
            Transform Of(string name) => jobData.rigComponent.GetRigTransform(new KRigElement(-1, name));
            Transform knife = Of(FPSANames.IkWeaponBone), eye = Of("Camera"), right = Of(FPSANames.IkRightHand), left = Of(FPSANames.IkLeftHand), side = Of(FPSANames.IkRightElbow);
            Transform hand = LR2.Characters.LR2Bones.Get(jobData.animator, HumanBodyBones.RightHand);
            if (knife == null || eye == null || right == null || left == null || side == null || hand == null || hand.parent == null || hand.parent.parent == null) return;
            Transform elbow = hand.parent, shoulder = elbow.parent;
            _arm = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, hand.position);
            _alongHand = hand.localPosition.normalized;
            _knife = jobData.animator.BindStreamTransform(knife);
            _eye = jobData.animator.BindStreamTransform(eye);
            _right = jobData.animator.BindStreamTransform(right);
            _left = jobData.animator.BindStreamTransform(left);
            _elbow = jobData.animator.BindStreamTransform(side);
            _shoulder = jobData.animator.BindStreamTransform(shoulder);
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

    /// <summary>F: the pelvis of the gun's hold pose stays under the spine as long as the spine is still the gun's.</summary>
    public class LR2KnifeHoldSettings : FPSAnimatorLayerSettings
    {
        /// <summary><c>-lr2NoKnifeHold</c>: the eye jumps at the draw of the quick knife, as before 12-26.</summary>
        public static readonly bool Enabled = !LR2RunFlags.HasFlag("-lr2NoKnifeHold");

        /// <summary>The hold pose the spine comes from; null = no layer.</summary>
        [NonSerialized] public AnimationClip from;
        public KRigElement pelvis, spine;

        public override IAnimationLayerJob CreateAnimationJob()
        {
            if (from == null) return null;
            return new LR2KnifeHoldJob();
        }
    }

    /// <summary>
    /// Right after Kinemation's pose sampler. That one sets the spine on the pelvis of the new hold pose at once, but the spine itself still has
    /// the old pose and goes over in 0.15 s: out of the MK18 and the FAL (pelvis 41 degrees aside, spine curled) the eye jumped 23 cm in one frame.
    /// </summary>
    public struct LR2KnifeHoldJob : IAnimationJob, IAnimationLayerJob
    {
        private JobRef<LR2KnifeHoldSettings> _settingsRef;
        private LayerJobData _jobData;
        private TransformStreamHandle _spine;
        private Quaternion _was;        // from the new pelvis to the old one, in the space of the soldier
        private float _new;             // how far the new hold pose has come in
        private bool _bound;

        public void ProcessAnimation(AnimationStream stream)
        {
            if (!_bound || _new >= 1f) return;
            Quaternion root = _jobData.rootHandle.GetRotation(stream);
            _spine.SetRotation(stream, root * Quaternion.Slerp(_was, Quaternion.identity, _new) * Quaternion.Inverse(root) * _spine.GetRotation(stream));
        }

        public void ProcessRootMotion(AnimationStream stream)
        {
        }

        public void Initialize(LayerJobData jobData, FPSAnimatorLayerSettings settings)
        {
            var own = (LR2KnifeHoldSettings) settings;
            _settingsRef = JobRef<LR2KnifeHoldSettings>.Of(own);
            _jobData = jobData;
            _bound = false;
            _new = 0f;
            Transform root = jobData.Owner, pelvis = jobData.rigComponent.GetRigTransform(own.pelvis), spine = jobData.rigComponent.GetRigTransform(own.spine);
            if (pelvis == null || spine == null) return;
            Quaternion now = Quaternion.Inverse(root.rotation) * pelvis.rotation;       // the pose sampler has just laid the rig into the new hold pose
            jobData.rigComponent.CacheHierarchyPose();
            own.from.SampleAnimation(root.gameObject, 0f);
            _was = Quaternion.Inverse(root.rotation) * pelvis.rotation * Quaternion.Inverse(now);
            jobData.rigComponent.ApplyHierarchyCachedPose();                            // the layers after this one read the rig in the new pose
            _spine = jobData.animator.BindStreamTransform(spine);
            _bound = true;
        }

        public AnimationScriptPlayable CreatePlayable(PlayableGraph graph)
        {
            return AnimationScriptPlayable.Create(graph, this);
        }

        public FPSAnimatorLayerSettings GetSettingAsset()
        {
            return _settingsRef.Value;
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
            // where a clip carries the whole body (a crawl) the pelvis of the hold pose is not the one drawn: turning the spine back by it
            // there moved the eye 41 cm in the frame of a quick knife
            _new = _jobData.playablesController is LR2.Characters.LR2PlayablesController poses
                ? Mathf.Lerp(poses.HoldPoseWeight, 1f, Mathf.Clamp01(poses.FullBodyOverride))
                : 1f;
            playable.SetJobData(this);
        }

        public void LateUpdate()
        {
        }

        public void Destroy()
        {
        }
    }
}
